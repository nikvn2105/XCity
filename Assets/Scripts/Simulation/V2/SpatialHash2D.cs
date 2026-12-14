using System;
using System.Collections.Generic;

namespace XCity.V2
{
    // One index per entity pool. Node zero terminates bucket and per-item lists.
    public sealed class SpatialHash2D
    {
        private struct Node
        {
            public int Index, Bucket, Next, Previous, NextInItem;
        }
        private struct ItemRecord
        {
            public EntityId Id;
            public Bounds2D Bounds;
            public int First, MinX, MaxX, MinZ, MaxZ;
        }

        public float BucketSize { get; }
        private readonly int _width;
        private readonly int[] _bucketHead;
        private Node[] _nodes = new Node[64];
        private ItemRecord[] _items = new ItemRecord[64];
        private int[] _visitStamp = new int[64];
        private int _freeHead, _used, _stampCounter;

        public SpatialHash2D(float worldSize = MapGenerator.Size * 4f, float bucketSize = 16f)
        {
            if (!(worldSize > 0) || float.IsInfinity(worldSize)) throw new ArgumentOutOfRangeException(nameof(worldSize));
            if (!(bucketSize > 0) || float.IsInfinity(bucketSize)) throw new ArgumentOutOfRangeException(nameof(bucketSize));
            BucketSize = bucketSize;
            _width = Math.Max(1, checked((int)Math.Ceiling((double)worldSize / bucketSize)));
            _bucketHead = new int[checked(_width * _width)];
        }

        private int Bucket(float coordinate) => (int)Math.Clamp(coordinate / BucketSize, 0, _width - 1);
        private bool Has(EntityId id) => id.IsValid && id.Index < _items.Length && _items[id.Index].Id == id;

        public void Insert(EntityId id, Bounds2D bounds)
        {
            if (!id.IsValid) throw new ArgumentException("Invalid entity ID.", nameof(id));
            if (id.Index >= _items.Length)
            {
                int size = Math.Max(checked(id.Index + 1), checked(_items.Length * 2));
                Array.Resize(ref _items, size);
                Array.Resize(ref _visitStamp, size);
            }
            if (_items[id.Index].Id.IsValid) throw new InvalidOperationException("Entity slot is already indexed.");
            Link(id, bounds);
        }

        private void Link(EntityId id, Bounds2D bounds)
        {
            ref var item = ref _items[id.Index];
            item.Id = id;
            item.Bounds = bounds;
            item.MinX = Bucket(bounds.MinX);
            item.MaxX = Bucket(bounds.MaxX);
            item.MinZ = Bucket(bounds.MinZ);
            item.MaxZ = Bucket(bounds.MaxZ);
            for (int z = item.MinZ; z <= item.MaxZ; z++)
                for (int x = item.MinX; x <= item.MaxX; x++)
                {
                    int bucket = z * _width + x;
                    int n = _freeHead;
                    if (n != 0) _freeHead = _nodes[n].Next;
                    else
                    {
                        n = ++_used;
                        if (n == _nodes.Length) Array.Resize(ref _nodes, checked(n * 2));
                    }
                    int head = _bucketHead[bucket];
                    _nodes[n] = new Node { Bucket = bucket, Index = id.Index, Next = head, NextInItem = item.First };
                    if (head != 0) _nodes[head].Previous = n;
                    item.First = _bucketHead[bucket] = n;
                }
        }

        public bool Remove(EntityId id)
        {
            if (!Has(id)) return false;
            for (int n = _items[id.Index].First; n != 0; n = _nodes[n].NextInItem)
            {
                ref var node = ref _nodes[n];
                if (node.Previous == 0) _bucketHead[node.Bucket] = node.Next;
                else _nodes[node.Previous].Next = node.Next;
                if (node.Next != 0) _nodes[node.Next].Previous = node.Previous;
                node.Next = _freeHead;
                _freeHead = n;
            }
            _items[id.Index] = default;
            return true;
        }

        public bool Update(EntityId id, Bounds2D newBounds)
        {
            if (!Has(id)) return false;
            ref var item = ref _items[id.Index];
            if (item.MinX == Bucket(newBounds.MinX) && item.MaxX == Bucket(newBounds.MaxX) &&
                item.MinZ == Bucket(newBounds.MinZ) && item.MaxZ == Bucket(newBounds.MaxZ))
                item.Bounds = newBounds;
            else
            {
                Remove(id);
                Link(id, newBounds);
            }
            return true;
        }

        private enum Shape { Bounds, Circle, Box }

        internal interface IQueryVisitor
        {
            void Visit(EntityId id);
        }

        private readonly struct ListVisitor : IQueryVisitor
        {
            private readonly List<EntityId> _items;
            internal ListVisitor(List<EntityId> items) => _items = items;
            public void Visit(EntityId id) => _items.Add(id);
        }

        public void QueryBounds(Bounds2D bounds, List<EntityId> results) =>
            Query(bounds, Shape.Bounds, default, default, 0, results);
        public void QueryObb(in Obb2D obb, List<EntityId> results) =>
            Query(obb.GetBounds().Expand(Geometry2D.Tolerance), Shape.Box, obb, default, 0, results);
        public void QueryRadius(Vec2 center, float radius, List<EntityId> results)
        {
            if (!(radius >= 0)) throw new ArgumentOutOfRangeException(nameof(radius));
            Query(Bounds2D.FromCenterExtents(center, new Vec2(radius, radius)), Shape.Circle, default, center, radius * radius, results);
        }

        internal void VisitRadius<TVisitor>(Vec2 center, float radius, ref TVisitor visitor) where TVisitor : struct, IQueryVisitor
        {
            if (!(radius >= 0)) throw new ArgumentOutOfRangeException(nameof(radius));
            Query(Bounds2D.FromCenterExtents(center, new Vec2(radius, radius)), Shape.Circle, default, center, radius * radius, ref visitor);
        }

        private void Query(Bounds2D search, Shape shape, in Obb2D box, Vec2 center, float radiusSq, List<EntityId> results)
        {
            results.Clear();
            var visitor = new ListVisitor(results);
            Query(search, shape, in box, center, radiusSq, ref visitor);
        }

        private void Query<TVisitor>(Bounds2D search, Shape shape, in Obb2D box, Vec2 center, float radiusSq,
            ref TVisitor visitor) where TVisitor : struct, IQueryVisitor
        {
            if (_stampCounter == int.MaxValue)
            {
                Array.Clear(_visitStamp, 0, _visitStamp.Length);
                _stampCounter = 0;
            }
            ++_stampCounter;
            int minX = Bucket(search.MinX), maxX = Bucket(search.MaxX);
            int minZ = Bucket(search.MinZ), maxZ = Bucket(search.MaxZ);
            for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                    for (int n = _bucketHead[z * _width + x]; n != 0; n = _nodes[n].Next)
                    {
                        int index = _nodes[n].Index;
                        if (_visitStamp[index] == _stampCounter) continue;
                        _visitStamp[index] = _stampCounter;
                        ref var item = ref _items[index];
                        var b = item.Bounds;
                        if (!b.Intersects(search)) continue;
                        if (shape == Shape.Circle)
                        {
                            var closest = new Vec2(Math.Clamp(center.X, b.MinX, b.MaxX), Math.Clamp(center.Z, b.MinZ, b.MaxZ));
                            if (Vec2.DistanceSq(center, closest) > radiusSq) continue;
                        }
                        if (shape == Shape.Box && !Geometry2D.Overlaps(box, new Obb2D(b.Center, b.Width * .5f, b.Depth * .5f, 1, 0))) continue;
                        visitor.Visit(item.Id);
                    }
        }

        public void Clear()
        {
            Array.Clear(_bucketHead, 0, _bucketHead.Length);
            Array.Clear(_items, 0, _items.Length);
            _freeHead = _used = 0;
        }
    }
}
