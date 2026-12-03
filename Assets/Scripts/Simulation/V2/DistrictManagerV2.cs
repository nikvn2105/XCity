using System;
using System.Collections.Generic;

namespace XCity.V2
{
    // Snapshot values own their vertex arrays. The manager never exposes its live boundary.
    public struct DistrictPolygon
    {
        public EntityId Id;
        public string Name;
        public byte ColorIndex;
        public uint PolicyFlags;
        public Vec2[] Vertices;
        public Bounds2D Bounds;
        public float Area;
        public Vec2 LabelAnchor;
    }

    public sealed class DistrictManagerV2
    {
        private readonly EntityPool<DistrictPolygon> _districts = new EntityPool<DistrictPolygon>();
        private readonly SpatialHash2D _index;
        private readonly List<EntityId> _candidates = new List<EntityId>();
        public int Version { get; private set; }

        public DistrictManagerV2(float worldSize = 2048f, float bucketSize = 16f) =>
            _index = new SpatialHash2D(worldSize, bucketSize);

        public EntityId CreateDistrict(string name, byte colorIndex, ReadOnlySpan<Vec2> vertices, uint policyFlags = 0)
        {
            var polygon = new DistrictPolygon { Name = CleanName(name), ColorIndex = colorIndex, PolicyFlags = policyFlags };
            if (polygon.Name == null || !SetBoundary(ref polygon, vertices)) return EntityId.Invalid;
            polygon.Id = _districts.Allocate();
            _districts.GetRef(polygon.Id) = polygon;
            IndexNew(polygon);
            Version++;
            return polygon.Id;
        }

        private static string CleanName(string name)
        {
            name = name?.Trim();
            return string.IsNullOrEmpty(name) || name.Length > 36 ||
                name.IndexOf('\n') >= 0 || name.IndexOf('\r') >= 0 ? null : name;
        }

        public bool UpdateBoundary(EntityId id, ReadOnlySpan<Vec2> newVertices)
        {
            if (!_districts.IsAlive(id)) return false;
            ref var polygon = ref _districts.GetRef(id);
            if (!SetBoundary(ref polygon, newVertices)) return false;
            _index.Update(id, polygon.Bounds);
            Version++;
            return true;
        }

        // Version invalidates spatial membership caches. Metadata does not change membership.
        public bool UpdateMetadata(EntityId id, string name, byte colorIndex, uint policyFlags)
        {
            if (!_districts.IsAlive(id) || (name = CleanName(name)) == null) return false;
            ref var polygon = ref _districts.GetRef(id);
            polygon.Name = name;
            polygon.ColorIndex = colorIndex;
            polygon.PolicyFlags = policyFlags;
            return true;
        }

        public bool RemoveDistrict(EntityId id)
        {
            if (!_districts.Release(id)) return false;
            _index.Remove(id);
            Version++;
            return true;
        }

        public bool TryFindDistrictAt(Vec2 point, out EntityId districtId)
        {
            _index.QueryBounds(new Bounds2D(point.X, point.Z, point.X, point.Z), _candidates);
            districtId = EntityId.Invalid;
            foreach (var id in _candidates)
                if ((!districtId.IsValid || id.CompareTo(districtId) > 0) &&
                    Geometry2D.PointInPolygon(point, _districts.GetRef(id).Vertices))
                    districtId = id;
            return districtId.IsValid;
        }

        public void QueryDistrictsOverlapping(in Obb2D obb, List<EntityId> results)
        {
            _index.QueryObb(obb, _candidates);
            results.Clear();
            foreach (var id in _candidates)
                if (Geometry2D.OverlapsPolygon(obb, _districts.GetRef(id).Vertices)) results.Add(id);
        }

        public void CopyDistrictIds(List<EntityId> results) => _districts.CopyAliveIds(results);

        public bool TryGetSnapshot(EntityId id, out DistrictPolygon snapshot)
        {
            if (!_districts.TryGet(id, out snapshot)) return false;
            snapshot.Vertices = (Vec2[])snapshot.Vertices.Clone();
            return true;
        }

        public void RestoreAt(in DistrictPolygon snapshot)
        {
            var restored = snapshot;
            restored.Name = CleanName(restored.Name);
            if (restored.Name == null || !restored.Id.IsValid || !SetBoundary(ref restored, snapshot.Vertices))
                throw new ArgumentException("Invalid district snapshot.", nameof(snapshot));
            bool existed = _districts.IsAlive(restored.Id);
            _districts.RestoreAt(restored.Id, restored);
            if (existed) _index.Update(restored.Id, restored.Bounds);
            else IndexNew(restored);
            Version++;
        }

        private void IndexNew(in DistrictPolygon polygon)
        {
            if (_candidates.Capacity < _districts.Count) _candidates.Capacity = _districts.Capacity;
            _index.Insert(polygon.Id, polygon.Bounds);
        }

        private static bool Same(Vec2 a, Vec2 b) => a.X == b.X && a.Z == b.Z;

        private static bool SetBoundary(ref DistrictPolygon polygon, ReadOnlySpan<Vec2> vertices)
        {
            int n = vertices.Length;
            if (n > 1 && Same(vertices[0], vertices[n - 1])) vertices = vertices.Slice(0, --n);
            if (n < 3) return false;
            Vec2 origin = vertices[0];
            var bounds = new Bounds2D(origin.X, origin.Z, origin.X, origin.Z);
            double twiceArea = 0, momentX = 0, momentZ = 0;
            for (int i = 0; i < n; i++)
            {
                var a = vertices[i];
                var b = vertices[(i + 1) % n];
                var prev = vertices[(i + n - 1) % n];
                if (float.IsInfinity(a.X) || float.IsInfinity(a.Z) || float.IsNaN(a.X) || float.IsNaN(a.Z) || Same(a, b)) return false;
                // Adjacent edges may share their endpoint but may not double back along one another.
                if (Geometry2D.SegmentsIntersect(prev, a, a, b, out _, out float t, out _) && t < 1) return false;
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue;
                    if (Geometry2D.SegmentsIntersect(a, b, vertices[j], vertices[(j + 1) % n], out _, out _, out _)) return false;
                }
                bounds = bounds.Encapsulate(a);
                double ax = (double)a.X - origin.X, az = (double)a.Z - origin.Z;
                double bx = (double)b.X - origin.X, bz = (double)b.Z - origin.Z;
                double cross = ax * bz - bx * az;
                twiceArea += cross;
                momentX += (ax + bx) * cross;
                momentZ += (az + bz) * cross;
            }
            float area = (float)(Math.Abs(twiceArea) * .5);
            if (!(area > 1e-6f) || float.IsInfinity(area)) return false;
            var center = new Vec2((float)(origin.X + momentX / (3 * twiceArea)), (float)(origin.Z + momentZ / (3 * twiceArea)));
            if (!StrictlyInside(center, vertices)) center = InteriorPoint(vertices);
            polygon.Vertices = vertices.ToArray();
            polygon.Bounds = bounds;
            polygon.Area = area;
            polygon.LabelAnchor = center;
            return true;
        }

        private static bool StrictlyInside(Vec2 point, ReadOnlySpan<Vec2> vertices)
        {
            if (!Geometry2D.PointInPolygon(point, vertices)) return false;
            var prev = vertices[vertices.Length - 1];
            foreach (var vertex in vertices)
            {
                if (Geometry2D.SegmentsIntersect(prev, vertex, point, point, out _, out _, out _)) return false;
                prev = vertex;
            }
            return true;
        }

        // A horizontal line cuts a simple polygon into alternating inside/outside intervals.
        private static Vec2 InteriorPoint(ReadOnlySpan<Vec2> vertices)
        {
            var crossings = new double[vertices.Length];
            for (int i = 0; i < vertices.Length; i++) crossings[i] = vertices[i].Z;
            Array.Sort(crossings);
            // Choose a scanline between vertex rows to avoid grazing a horizontal boundary.
            double gap = 0;
            float z = vertices[0].Z;
            for (int i = 1; i < crossings.Length; i++)
            {
                double dz = crossings[i] - crossings[i - 1];
                if (dz <= gap) continue;
                gap = dz;
                z = (float)(crossings[i - 1] + dz * .5);
            }
            int count = 0;
            var a = vertices[vertices.Length - 1];
            foreach (var b in vertices)
            {
                if ((a.Z > z) != (b.Z > z))
                    crossings[count++] = a.X + ((double)z - a.Z) * ((double)b.X - a.X) / ((double)b.Z - a.Z);
                a = b;
            }
            Array.Sort(crossings, 0, count);
            double width = -1;
            Vec2 best = vertices[0];
            for (int i = 0; i + 1 < count; i += 2)
            {
                double span = crossings[i + 1] - crossings[i];
                if (span <= width) continue;
                var candidate = new Vec2((float)(crossings[i] + span * .5), z);
                if (!Geometry2D.PointInPolygon(candidate, vertices)) continue;
                width = span;
                best = candidate;
            }
            return best;
        }
    }
}
