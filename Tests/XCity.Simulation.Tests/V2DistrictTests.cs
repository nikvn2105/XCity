using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2DistrictTests
    {
        private static Vec2[] Box(float x, float z) => new[] {
            new Vec2(x,z), new Vec2(x+10,z), new Vec2(x+10,z+10), new Vec2(x,z+10) };
        private static Vec2[] U() => new[] {
            new Vec2(0,0), new Vec2(10,0), new Vec2(10,10), new Vec2(8,10),
            new Vec2(8,2),new Vec2(2,2),new Vec2(2,10),new Vec2(0,10) };

        [Fact]
        public void ThinArmsStillPlaceLabelInsideTheBase()
        {
            // At this magnitude the midpoint of either one-metre arm rounds to its edge.
            const float x = 10000000;
            var ring = new[] { new Vec2(x,0), new Vec2(x+8,0), new Vec2(x+8,20), new Vec2(x+7,20),
                new Vec2(x+7,3), new Vec2(x+1,3), new Vec2(x+1,20), new Vec2(x,20) };
            var manager = new DistrictManagerV2();
            var id = manager.CreateDistrict("U", 0, ring);
            Assert.True(manager.TryGetSnapshot(id, out var snapshot));
            Assert.True(snapshot.LabelAnchor.Z > 0 && snapshot.LabelAnchor.Z < 3);
            Assert.True(snapshot.LabelAnchor.X > x && snapshot.LabelAnchor.X < x + 8);
        }

        [Fact]
        public void EditsRestoreAndDeletionKeepIndexAndVersionInSync()
        {
            var manager = new DistrictManagerV2();
            var input = Box(0, 0);
            var id = manager.CreateDistrict("  Bờ sông  ", 2, input, 16);
            Assert.True(id.IsValid);
            Assert.Equal(1, manager.Version);
            input[0] = new Vec2(-20, -20);
            Assert.True(manager.TryGetSnapshot(id, out var original));
            Assert.Equal("Bờ sông", original.Name);
            Assert.Equal(0, original.Bounds.MinX);
            Assert.Equal(0, original.Vertices[0].X);
            Assert.True(manager.UpdateMetadata(id, "Cảng", 4, 32));
            Assert.Equal(1, manager.Version);
            Assert.True(manager.UpdateBoundary(id, Box(64, 90)));
            Assert.Equal(2, manager.Version);
            Assert.False(manager.TryFindDistrictAt(new Vec2(2, 2), out _));
            Assert.True(manager.TryFindDistrictAt(new Vec2(65, 91), out var found));
            Assert.Equal(id, found);
            Assert.True(manager.TryGetSnapshot(id, out var moved));
            Assert.Equal("Cảng", moved.Name);
            Assert.Equal(4, moved.ColorIndex);
            Assert.Equal(32u, moved.PolicyFlags);
            manager.RestoreAt(original);
            Assert.Equal(3, manager.Version);
            Assert.False(manager.TryFindDistrictAt(new Vec2(65, 91), out _));
            Assert.True(manager.RemoveDistrict(id));
            Assert.Equal(4, manager.Version);
            Assert.False(manager.RemoveDistrict(id));
            manager.RestoreAt(moved);
            Assert.Equal(5, manager.Version);
            moved.Vertices[0] = default;
            Assert.True(manager.TryFindDistrictAt(new Vec2(65, 91), out found));
            Assert.Equal(id, found);
            Assert.True(manager.TryGetSnapshot(id, out var restored));
            Assert.Equal(64f, restored.Vertices[0].X);
            manager.RemoveDistrict(id);
            var next = manager.CreateDistrict("Next", 3, input);
            Assert.Equal(id.Index, next.Index);
            Assert.NotEqual(id, next);
            Assert.Throws<InvalidOperationException>(() => manager.RestoreAt(original));
            Assert.False(manager.TryGetSnapshot(id, out _));
        }

        [Fact]
        public void ConcaveAndConvexMembershipAgreesWithPolygonIncludingEdges()
        {
            Vec2[][] shapes = {Box(0,0),U(), new[] {new Vec2(0,0),new Vec2(9,0),new Vec2(9,2),
                new Vec2(2,2),new Vec2(2,9),new Vec2(0,9),new Vec2(0,0)}};
            foreach (var shape in shapes)
            {
                var manager = new DistrictManagerV2();
                var id = manager.CreateDistrict("Test", 0, shape);
                Assert.True(manager.TryGetSnapshot(id, out var d));
                Assert.True(Geometry2D.PointInPolygon(d.LabelAnchor, d.Vertices));
                Assert.Equal(shape.Length == 8 ? 52f : shape.Length == 7 ? 32f : 100f, d.Area);
                for (int x = -2; x < 24; x++)
                    for (int z = -2; z < 24; z++)
                    {
                        var p = new Vec2(x * .5f, z * .5f);
                        bool expected = Geometry2D.PointInPolygon(p, d.Vertices);
                        Assert.Equal(expected, manager.TryFindDistrictAt(p, out var found));
                        Assert.Equal(expected ? id : EntityId.Invalid, found);
                    }
            }
        }

        [Fact]
        public void SnapshotRestoresAnExactIdIntoAFreshManagerAndRebuildsGeometry()
        {
            var saved = new DistrictPolygon
            {
                Id = new EntityId(72, 3),
                Name = "Cảng",
                ColorIndex = 8,
                PolicyFlags = 3,
                Vertices = Box(25, 35)
            };
            var manager = new DistrictManagerV2();
            manager.RestoreAt(saved);

            var ids = new List<EntityId>();
            manager.CopyDistrictIds(ids);
            Assert.Equal(saved.Id, Assert.Single(ids));
            Assert.True(manager.TryGetSnapshot(saved.Id, out var restored));
            Assert.Equal(100f, restored.Area);
            Assert.Equal(25f, restored.Bounds.MinX);
            Assert.Equal(new Vec2(30, 40), restored.LabelAnchor);
            Assert.Equal(saved.PolicyFlags, restored.PolicyFlags);
            Assert.True(manager.TryFindDistrictAt(restored.LabelAnchor, out var found));
            Assert.Equal(saved.Id, found);
            Assert.Equal(1, manager.Version);
        }

        [Theory]
        [InlineData(float.NaN, 5)]
        [InlineData(5, float.PositiveInfinity)]
        public void NonFinitePointIsOutsideAnyDistrict(float x, float z)
        {
            var manager = new DistrictManagerV2();
            manager.CreateDistrict("Live", 1, Box(0, 0));
            Assert.False(manager.TryFindDistrictAt(new Vec2(x, z), out var found));
            Assert.Equal(EntityId.Invalid, found);
        }

        [Fact]
        public void InvalidEditsAreAtomicAndDoNotInvalidateMembershipCache()
        {
            var manager = new DistrictManagerV2();
            var id = manager.CreateDistrict("Live", 1, Box(0, 0));
            Vec2[][] invalid ={new[]{default(Vec2),new Vec2(1,1)},new[]{default(Vec2),new Vec2(1,1),new Vec2(2,2)},
                new[]{default(Vec2),new Vec2(5,4),new Vec2(0,3),new Vec2(3,0)},
                new[]{default(Vec2),new Vec2(3,0),new Vec2(1,0),new Vec2(2,4)}};
            foreach (var points in invalid)
            {
                Assert.False(manager.CreateDistrict("Bad", 0, points).IsValid);
                Assert.False(manager.UpdateBoundary(id, points));
                Assert.Equal(1, manager.Version);
                Assert.True(manager.TryFindDistrictAt(new Vec2(5, 5), out _));
            }
        }

        [Fact]
        public void OverlapUsesPolygonAndSelectionIsStableWithoutAllocations()
        {
            var manager = new DistrictManagerV2();
            var u = manager.CreateDistrict("U", 0, U());
            var b = manager.CreateDistrict("B", 1, Box(0, 0));
            var results = new List<EntityId>();
            manager.QueryDistrictsOverlapping(Obb2D.FromAngle(new Vec2(5, 7), 1, .5f, .66f), results);
            Assert.Equal(b, Assert.Single(results));
            manager.QueryDistrictsOverlapping(Obb2D.FromAngle(new Vec2(2, 6), 1, .5f, .66f), results);
            Assert.Equal(2, results.Count);
            Assert.Contains(u, results);
            var point = new Vec2(2, 6);
            for (int i = 0; i < 100; i++) manager.TryFindDistrictAt(point, out _);
            var found = EntityId.Invalid;
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2000; i++) manager.TryFindDistrictAt(point, out found);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.Equal(b, found);
            Assert.Equal(0, bytes);
        }
    }
}
