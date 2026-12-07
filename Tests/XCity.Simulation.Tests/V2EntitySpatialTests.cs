using System;
using System.Collections.Generic;
using System.Diagnostics;
using XCity.V2;
using Xunit;
using Xunit.Abstractions;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public class V2EntitySpatialTests
    {
        private readonly ITestOutputHelper _output;
        public V2EntitySpatialTests(ITestOutputHelper output) => _output = output;

        [Fact]
        public void FilteredIdCopyKeepsMatchingSlotsInAscendingOrder()
        {
            var pool = new EntityPool<int>(0);
            var ids = new List<EntityId>();
            for (int i = 0; i < 6; i++) ids.Add(pool.Allocate(i));
            pool.Release(ids[2]);
            var reused = pool.Allocate(8);
            var results = new List<EntityId> { ids[5] };
            pool.CopyAliveIds(results, (in int v) => v % 2 == 0);
            Assert.Equal(new[] { ids[0], reused, ids[4] }, results);
        }

        [Fact]
        public void PoolRejectsStaleHandlesAndRestoresSparseSlots()
        {
            var pool = new EntityPool<int>(0);
            var old = pool.Allocate(17);
            pool.GetRef(old) = 42;
            Assert.True(pool.TryGet(old, out int value));
            Assert.Equal(42, value);
            Assert.True(pool.Release(old));
            var next = pool.Allocate();
            Assert.Equal(old.Index, next.Index);
            Assert.Equal(old.Generation + 1, next.Generation);
            Assert.False(pool.IsAlive(old));
            Assert.False(pool.TryGet(old, out _));
            Assert.Throws<InvalidOperationException>(() => pool.GetRef(old));
            Assert.False(pool.Release(old));
            Assert.True(pool.Release(next));
            pool.RestoreAt(old, 42);
            var sparse = new EntityId(128, ushort.MaxValue);
            pool.RestoreAt(sparse, 11);
            var ids = new HashSet<EntityId> { old, sparse };
            for (int i = 1; i < 128; i++) Assert.True(ids.Add(pool.Allocate()));
            Assert.Equal(42, pool.GetRef(old));
            Assert.Equal(11, pool.GetRef(sparse));
            pool.Release(sparse);
            Assert.Equal(new EntityId(128, 1), pool.Allocate());
            var live = new List<EntityId>();
            pool.CopyAliveIds(live);
            Assert.Equal(129, live.Count);
            pool.Clear();
            Assert.False(pool.IsAlive(old));
            Assert.NotEqual(old, pool.Allocate());
        }

        [Fact]
        public void RotatedBoxesIncludeContactAndRejectGaps()
        {
            for (int angle = 0; angle <= 360; angle++)
            {
                float r = angle * MathF.PI / 180;
                var axis = new Vec2(MathF.Cos(r), MathF.Sin(r));
                var a = Obb2D.FromAngle(default, 2, 1, r);
                Assert.True(Geometry2D.Overlaps(a, a));
                Assert.True(Geometry2D.Overlaps(a, Obb2D.FromAngle(axis * 4, 2, 1, r)));
                Assert.False(Geometry2D.Overlaps(a, Obb2D.FromAngle(axis * 4.001f, 2, 1, r)));
            }
            var square = Obb2D.FromAngle(default, 1, 1, 0);
            Assert.True(Geometry2D.Overlaps(square, Obb2D.FromAngle(new Vec2(2.3f, 1), 1, 1, MathF.PI / 4)));
            Assert.True(Geometry2D.OverlapsSegment(square, new Vec2(-3, 1), new Vec2(3, 1)));
            Assert.False(Geometry2D.OverlapsSegment(square, new Vec2(-3, 1.001f), new Vec2(3, 1.001f)));
            Vec2[] concave = { new Vec2(0, 0), new Vec2(4, 0), new Vec2(4, 1), new Vec2(1, 1), new Vec2(1, 4), new Vec2(0, 4) };
            Assert.True(Geometry2D.PointInPolygon(new Vec2(1, 2), concave));
            Assert.False(Geometry2D.PointInPolygon(new Vec2(2, 2), concave));
            Assert.True(Geometry2D.OverlapsPolygon(square, concave));
            Assert.False(Geometry2D.OverlapsPolygon(Obb2D.FromAngle(new Vec2(3, 3), .5f, .5f, 1), concave));
            Span<Vec2> corners = stackalloc Vec2[4];
            square.GetCorners(corners);
            Assert.True(Geometry2D.PointInPolygon(default, corners));
            Assert.True(Geometry2D.SegmentsIntersect(default, new Vec2(4, 0), new Vec2(3, 0), new Vec2(2, 0),
                out var hit, out float ta, out float tb));
            Assert.Equal(2f, hit.X);
            Assert.Equal(.5f, ta);
            Assert.Equal(1f, tb);
        }

        [Fact]
        public void IndexSurvivesStampRolloverClearAndGenerationReuse()
        {
            var index = new SpatialHash2D(35, 8);
            var old = new EntityId(9, 1);
            var current = new EntityId(9, 2);
            var edge = new Bounds2D(32, 32, 35, 35);
            var results = new List<EntityId>();
            index.Insert(old, edge);
            index.QueryBounds(edge, results);
            Assert.Equal(old, Assert.Single(results));
            typeof(SpatialHash2D).GetField("_stampCounter",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(index, int.MaxValue);
            index.QueryRadius(new Vec2(35, 35), 0, results);
            Assert.Equal(old, Assert.Single(results));
            index.Clear();
            index.Insert(current, edge);
            Assert.False(index.Remove(old));
            Assert.False(index.Update(old, default));
            index.QueryBounds(edge, results);
            Assert.Equal(current, Assert.Single(results));
        }

        [Fact]
        public void FiftyThousandEntitiesMatchFullScanBeforeAndAfterEdits()
        {
            const int count = 50000;
            var index = new SpatialHash2D();
            var bounds = new Bounds2D[count];
            var random = new Random(611068);
            var results = new List<EntityId>(count);
            var expected = new List<EntityId>();
            for (int i = 0; i < count; i++)
            {
                bounds[i] = RandomBounds();
                index.Insert(Id(i), bounds[i]);
            }
            CheckAll(count);
            for (int i = 0; i < count; i++)
            {
                bounds[i] = i == 0 ? new Bounds2D(0, 0, 2048, 2048) : RandomBounds();
                Assert.True(index.Update(Id(i), bounds[i]));
            }
            CheckAll(count);
            for (int i = count - 1; i >= count / 2; i--) Assert.True(index.Remove(Id(i)));
            CheckAll(count / 2);
            for (int i = 0; i < count / 2; i++) Assert.True(index.Remove(Id(i)));
            index.QueryBounds(new Bounds2D(0, 0, 2048, 2048), results);
            Assert.Empty(results);

            void CheckAll(int alive)
            {
                for (int q = 0; q < 24; q++)
                {
                    var center = q == 0 ? default : q == 1 ? new Vec2(2048, 2048) : RandomBounds().Center;
                    var area = Bounds2D.FromCenterExtents(center, new Vec2(23, 11));
                    var box = Obb2D.FromAngle(center, 21, 8, q * .37f);
                    for (int shape = 0; shape < 3; shape++)
                    {
                        if (shape == 0) index.QueryBounds(area, results);
                        if (shape == 1) index.QueryRadius(center, 18, results);
                        if (shape == 2) index.QueryObb(box, results);
                        expected.Clear();
                        for (int i = 0; i < alive; i++)
                        {
                            var b = bounds[i];
                            float dx = Math.Max(0, Math.Max(b.MinX - center.X, center.X - b.MaxX));
                            float dz = Math.Max(0, Math.Max(b.MinZ - center.Z, center.Z - b.MaxZ));
                            if (shape == 0 ? b.Intersects(area) : shape == 1 ? dx * dx + dz * dz <= 324 : BoxHits(box, b))
                                expected.Add(Id(i));
                        }
                        results.Sort();
                        Assert.Equal(expected.ToArray(), results.ToArray());
                    }
                }
            }
            Bounds2D RandomBounds()
            {
                float x = random.Next(2049), z = random.Next(2049);
                return new Bounds2D(x, z, x + random.Next(8), z + random.Next(8));
            }
        }

        private static EntityId Id(int index) => new EntityId(index, 1);

        private static bool BoxHits(Obb2D box, Bounds2D b)
        {
            if (!box.GetBounds().Intersects(b)) return false;
            Span<Vec2> corners = stackalloc Vec2[4] {
                new Vec2(b.MinX,b.MinZ), new Vec2(b.MinX,b.MaxZ), new Vec2(b.MaxX,b.MaxZ), new Vec2(b.MaxX,b.MinZ) };
            return Geometry2D.OverlapsPolygon(box, corners);
        }

        [Fact]
        public void WarmLocalQueriesAndMutationsAllocateNothing()
        {
            var index = new SpatialHash2D();
            var pool = new EntityPool<int>(50001);
            for (int i = 0; i < 50000; i++)
            {
                int x = (i * 47) % 2048, z = (i / 32 * 67) % 2048;
                index.Insert(pool.Allocate(i), new Bounds2D(x, z, x + 5, z + 5));
            }
            var results = new List<EntityId>(50001);
            var center = new Vec2(1024, 1024);
            var box = Obb2D.FromAngle(center, 20, 12, .48f);
            var area = box.GetBounds();
            // Warm the same query and mutation paths before sampling allocations under tiered JIT.
            for (int i = 0; i < 4096; i++) Cycle();
            var timer = Stopwatch.StartNew();
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 3000; i++) Cycle();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            timer.Stop();
            double ms = timer.Elapsed.TotalMilliseconds / 9000;
            _output.WriteLine($"Local query mean including mutation cost: {ms:F5} ms, allocated {bytes} bytes.");
            Assert.Equal(0, bytes);
            Assert.True(ms < .2, $"Average query time {ms} ms");

            void Cycle()
            {
                var id = pool.Allocate(1);
                index.Insert(id, area);
                pool.GetRef(id)++;
                pool.TryGet(id, out _);
                index.Update(id, area);
                index.Update(id, new Bounds2D(33, 44, 37, 49));
                index.QueryBounds(area, results);
                index.QueryRadius(center, 22, results);
                index.QueryObb(box, results);
                index.Remove(id);
                pool.Release(id);
            }
        }
    }
}
