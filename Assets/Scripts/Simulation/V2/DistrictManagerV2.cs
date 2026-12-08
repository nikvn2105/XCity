using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum DistrictSpecialization : byte
    {
        None = 0,
        Agriculture = 1,
        HighTechIndustry = 2,
        TourismLeisure = 3,
        EcoUrban = 4
    }

    // Snapshot values own their vertex arrays. The manager never exposes its live boundary.
    public struct DistrictPolygon
    {
        public EntityId Id;
        public string Name;
        public byte ColorIndex;
        public uint PolicyFlags;
        public DistrictSpecialization Specialization;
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
        public bool HasDistricts => _districts.Count > 0;

        public DistrictManagerV2(float worldSize = MapGenerator.Size * 4f, float bucketSize = 16f) =>
            _index = new SpatialHash2D(worldSize, bucketSize);

        public EntityId CreateDistrict(string name, byte colorIndex, ReadOnlySpan<Vec2> vertices, uint policyFlags = 0,
            DistrictSpecialization specialization = DistrictSpecialization.None)
        {
            var polygon = new DistrictPolygon
            {
                Name = CleanName(name),
                ColorIndex = colorIndex,
                PolicyFlags = policyFlags,
                Specialization = specialization
            };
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

        public bool UpdateMetadata(EntityId id, string name, byte colorIndex, uint policyFlags, DistrictSpecialization specialization)
        {
            if (!_districts.IsAlive(id) || (name = CleanName(name)) == null) return false;
            ref var polygon = ref _districts.GetRef(id);
            polygon.Name = name;
            polygon.ColorIndex = colorIndex;
            polygon.PolicyFlags = policyFlags;
            polygon.Specialization = specialization;
            return true;
        }

        public bool SetSpecialization(EntityId id, DistrictSpecialization specialization)
        {
            if (!_districts.IsAlive(id)) return false;
            ref var polygon = ref _districts.GetRef(id);
            polygon.Specialization = specialization;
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
            districtId = EntityId.Invalid;
            if (!IsFinite(point)) return false;
            _index.QueryBounds(new Bounds2D(point.X, point.Z, point.X, point.Z), _candidates);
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

        internal uint PolicyFlagsAt(EntityId id) => _districts.IsAlive(id) ? _districts.GetRef(id).PolicyFlags : 0;

        /// <summary>Zero-allocation lookup of district specialization by entity ID.</summary>
        public DistrictSpecialization SpecializationAt(EntityId id) =>
            _districts.IsAlive(id) ? _districts.GetRef(id).Specialization : DistrictSpecialization.None;

        /// <summary>Zero-allocation lookup of district specialization at <paramref name="pos"/>.</summary>
        public DistrictSpecialization GetSpecializationAt(Vec2 pos)
        {
            if (_districts.Count == 0 || !TryFindDistrictAt(pos, out var id)) return DistrictSpecialization.None;
            return _districts.GetRef(id).Specialization;
        }

        /// <summary>Zero-allocation lookup of the district summary (Vertices omitted) containing <paramref name="pos"/>.</summary>
        public bool TryGetDistrictAt(Vec2 pos, out DistrictPolygon district)
        {
            if (_districts.Count == 0 || !TryFindDistrictAt(pos, out var id))
            {
                district = default;
                return false;
            }
            return TryGetSummary(id, out district);
        }

        /// <summary>Zero-allocation lookup of active per-district policy flags at <paramref name="pos"/>.</summary>
        public DistrictPolicyFlags GetPolicyFlagsAt(Vec2 pos)
        {
            if (_districts.Count == 0 || !TryFindDistrictAt(pos, out var id)) return DistrictPolicyFlags.None;
            return (DistrictPolicyFlags)_districts.GetRef(id).PolicyFlags;
        }

        internal bool TryGetSummary(EntityId id, out DistrictPolygon summary)
        {
            bool found = _districts.TryGet(id, out summary);
            summary.Vertices = null;
            return found;
        }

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

        internal bool TryRemoveDistrict(EntityId id, out Func<bool> undo, out Func<bool> redo)
        {
            undo = redo = null;
            if (!TryGetSnapshot(id, out var district) || !RemoveDistrict(id)) return false;
            undo = () =>
            {
                if (_districts.IsIndexOccupied(id.Index)) return false;
                RestoreAt(district);
                return true;
            };
            redo = () => RemoveDistrict(id);
            return true;
        }

        private void IndexNew(in DistrictPolygon polygon)
        {
            if (_candidates.Capacity < _districts.Count) _candidates.Capacity = _districts.Capacity;
            _index.Insert(polygon.Id, polygon.Bounds);
        }

        private static bool Same(Vec2 a, Vec2 b) => a.X == b.X && a.Z == b.Z;
        private static bool IsFinite(Vec2 point) => float.IsFinite(point.X) && float.IsFinite(point.Z);
        private static bool OnSegment(Vec2 point, Vec2 a, Vec2 b) =>
            Geometry2D.SegmentsIntersect(a, b, point, point, out _, out _, out _);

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
                if (!IsFinite(a) || Same(a, b)) return false;
                // Adjacent edges may share their endpoint but may not double back along one another.
                if (OnSegment(b, prev, a) || OnSegment(prev, a, b)) return false;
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
            if (!(area > Geometry2D.Tolerance) || float.IsInfinity(area)) return false;
            var center = new Vec2((float)(origin.X + momentX / (3 * twiceArea)), (float)(origin.Z + momentZ / (3 * twiceArea)));
            if (!StrictlyInside(center, vertices) && !TryInteriorPoint(vertices, bounds, out center)) return false;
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
                if (OnSegment(point, prev, vertex)) return false;
                prev = vertex;
            }
            return true;
        }

        // A horizontal line cuts a simple polygon into alternating inside/outside intervals.
        private static bool TryInteriorPoint(ReadOnlySpan<Vec2> ring, Bounds2D bounds, out Vec2 anchor)
        {
            var crossings = new double[ring.Length];
            float bottom = bounds.MinZ;
            while (bottom < bounds.MaxZ)
            {
                float top = bounds.MaxZ;
                foreach (var p in ring)
                    if (p.Z > bottom && p.Z < top) top = p.Z;
                float z = (float)(((double)bottom + top) * .5);
                bottom = top;
                int count = 0;
                for (int i = 0; i < ring.Length; i++)
                {
                    Vec2 a = ring[i], b = ring[(i + 1) % ring.Length];
                    if ((a.Z > z) != (b.Z > z))
                        crossings[count++] = a.X + ((double)z - a.Z) * ((double)b.X - a.X) / ((double)b.Z - a.Z);
                }
                Array.Sort(crossings, 0, count);
                for (int i = 1; i < count; i += 2)
                {
                    anchor = new Vec2((float)((crossings[i - 1] + crossings[i]) * .5), z);
                    if (StrictlyInside(anchor, ring)) return true;
                }
            }
            anchor = default;
            return false;
        }
    }
}
