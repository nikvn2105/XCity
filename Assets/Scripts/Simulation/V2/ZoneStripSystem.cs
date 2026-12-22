using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum ZoneCategory : byte { None, Residential, Commercial, Industrial }
    public enum ZoneDensity : byte { Low, Medium, High, AutomaticResidential }

    public struct ZoneSlot
    {
        public EntityId Id, EdgeId;
        public sbyte Side;
        public ushort Col;
        public byte Row;
        public Obb2D Footprint;
        public float GroundY;
        public ZoneCategory Category;
        public ZoneDensity Density;
        public bool Blocked;
        public EntityId OccupyingBuilding;
    }

    public struct ZoneParcel
    {
        public EntityId Id, EdgeId;
        public sbyte Side;
        public ushort StartCol;
        public byte WidthCols, DepthRows;
        public Obb2D Footprint;
        public float FrontageDistance, YawRadians;
        public ZoneCategory Category;
        public ZoneDensity Density;
        public EntityId[] SlotIds;
    }

    public sealed class ZoneStripSystem
    {
        public const float ZoneUnit = 4f;
        public const int MaxDepth = 8;
        public const int AutoPaintDepth = MaxDepth;
        internal const int MaxResidentialDepth = 30;
        private const int MaxResidentialWidth = 40;
        internal const int MinimumDevelopmentDepth = 5;
        internal const int MinWorkshopCells = 2, MaxWorkshopCells = 4;

        internal static bool UsesSmallIndustrialLots(ZoneCategory category, ZoneDensity density) =>
            category == ZoneCategory.Industrial && density == ZoneDensity.Low;
        public const float MaxZoningSlopeDeg = 22f;
        private const float HalfUnit = ZoneUnit * .5f;
        private const float JunctionMargin = .25f;
        // SAT includes touching edges. Keep the 4 m pitch and parcel size while giving slots a small gap.
        private const float SlotInset = .01f;
        private const float SplitTolerance = .05f;
        internal static readonly float MaxSlope = MathF.Tan(MaxZoningSlopeDeg * MathF.PI / 180f);

        private sealed class Strip
        {
            internal readonly RoadEdge Edge;
            internal readonly float Start;
            internal readonly int Columns;
            internal readonly EntityId[] Slots;
            internal readonly Dictionary<int, EntityId> DeepSlots = new Dictionary<int, EntityId>();

            internal Strip(RoadEdge edge, float start, int columns)
            {
                Edge = edge;
                Start = start;
                Columns = columns;
                Slots = new EntityId[2 * columns * MaxDepth];
            }

            internal float CenterDistance(int col) => Start + (col + .5f) * ZoneUnit;
            private int ColumnKey(int side, int col) => side < 0 ? col : col + Columns;

            internal EntityId At(int side, int col, int row)
            {
                int column = ColumnKey(side, col);
                return row < MaxDepth ? Slots[column * MaxDepth + row] :
                    DeepSlots.TryGetValue(column * MaxResidentialDepth + row, out var id) ? id : default;
            }

            internal void Set(int side, int col, int row, EntityId id)
            {
                int column = ColumnKey(side, col);
                if (row < MaxDepth) Slots[column * MaxDepth + row] = id;
                else DeepSlots[column * MaxResidentialDepth + row] = id;
            }
        }

        private readonly RoadNetworkV2 _network;
        public ContinuousHeightmap Terrain { get; }
        private readonly Func<Obb2D, bool> _isObstacle;
        private readonly EntityPool<ZoneSlot> _slots = new EntityPool<ZoneSlot>();
        private readonly EntityPool<ZoneParcel> _parcels = new EntityPool<ZoneParcel>();
        private readonly Dictionary<EntityId, Strip> _strips = new Dictionary<EntityId, Strip>();
        private readonly SpatialHash2D _slotIndex, _parcelIndex, _surfaceIndex;
        private readonly List<Vec2[]> _surfaces = new List<Vec2[]>();
        private readonly List<EntityId> _edges = new List<EntityId>();
        private readonly List<EntityId> _ordered = new List<EntityId>();
        private readonly List<EntityId> _hits = new List<EntityId>();
        private readonly List<EntityId> _parcelIds = new List<EntityId>();
        private int _roadVersion = -1;

        public int Version { get; private set; }
        public int SlotCount => _slots.Count;
        public int ParcelCount => _parcels.Count;

        public ZoneStripSystem(RoadNetworkV2 network, ContinuousHeightmap terrain = null, Func<Obb2D, bool> isObstacle = null)
        {
            _network = network ?? throw new ArgumentNullException(nameof(network));
            Terrain = terrain;
            _isObstacle = isObstacle;
            _slotIndex = new SpatialHash2D(network.WorldSize);
            _parcelIndex = new SpatialHash2D(network.WorldSize);
            _surfaceIndex = new SpatialHash2D(network.WorldSize);
        }

        public bool TryGetSlot(EntityId id, out ZoneSlot slot) => _slots.TryGet(id, out slot);
        public void CopySlotIds(List<EntityId> results) => _slots.CopyAliveIds(results);
        public void CopySlotIds(List<EntityId> results, InPredicate<ZoneSlot> keep) => _slots.CopyAliveIds(results, keep);
        public void QuerySlots(Bounds2D bounds, List<EntityId> results) => _slotIndex.QueryBounds(bounds, results);

        internal void RestoreSlots(SavedZoneStripSlot[] records)
        {
            var slots = new List<ZoneSlot>(_slots.Count);
            var byAddress = new Dictionary<(EntityId, sbyte, ushort, byte), SavedZoneStripSlot>();
            foreach (var record in records)
            {
                if (record.Row >= MaxDepth) EnsureDeepSlot(record.EdgeId.Value, record.Side, record.Col, record.Row);
                byAddress.Add((record.EdgeId.Value, record.Side, record.Col, record.Row), record);
            }
            ResolveSlotOverlaps();
            _slots.CopyAliveIds(_ordered);
            foreach (var id in _ordered) slots.Add(_slots.GetRef(id));
            _slots.Clear();
            _slotIndex.Clear();
            foreach (var slot in slots)
            {
                if (!byAddress.Remove((slot.EdgeId, slot.Side, slot.Col, slot.Row), out var saved)) continue;
                var restored = slot;
                restored.Id = saved.Id.Value;
                if (_slots.IsIndexOccupied(restored.Id.Index)) throw new ArgumentException("Duplicate slot ID.");
                restored.Category = saved.Category;
                restored.Density = saved.Density;
                restored.OccupyingBuilding = saved.OccupyingBuilding.Value;
                _slots.RestoreAt(restored.Id, restored);
                _slotIndex.Insert(restored.Id, restored.Footprint.GetBounds());
                _strips[slot.EdgeId].Set(slot.Side, slot.Col, slot.Row, restored.Id);
            }
            if (byAddress.Count != 0) throw new ArgumentException("Zone address no longer belongs to a road.");
            var restoredAddresses = new HashSet<(EntityId, sbyte, ushort, byte)>();
            foreach (var r in records) restoredAddresses.Add((r.EdgeId.Value, r.Side, r.Col, r.Row));
            foreach (var slot in slots)
            {
                if (restoredAddresses.Contains((slot.EdgeId, slot.Side, slot.Col, slot.Row))) continue;
                var generated = slot;
                generated.Id = _slots.Allocate();
                _slots.GetRef(generated.Id) = generated;
                _slotIndex.Insert(generated.Id, generated.Footprint.GetBounds());
                _strips[slot.EdgeId].Set(slot.Side, slot.Col, slot.Row, generated.Id);
            }
            Version++;
        }

        internal void RestoreParcel(ZoneParcel parcel)
        {
            if (!parcel.Id.IsValid || !CanRestoreParcel(parcel.Id)) throw new ArgumentException("Duplicate parcel ID.");
            _parcels.RestoreAt(parcel.Id, parcel);
            _parcelIndex.Insert(parcel.Id, parcel.Footprint.GetBounds());
        }

        internal void ExtendLegacyZoning()
        {
            foreach (var strip in _strips.Values)
            for (int col = 0; col < strip.Columns; col++)
            for (sbyte side = -1; side <= 1; side += 2)
            {
                var outer = _slots.GetRef(strip.At(side, col, 3));
                if (outer.Category == ZoneCategory.None) continue;
                for (int row = 4; row < MaxDepth; row++)
                    AssignZone(strip.At(side, col, row), outer.Category, outer.Density);
            }
        }

        public bool TryGetSlot(EntityId edgeId, sbyte side, ushort col, byte row, out ZoneSlot slot)
        {
            slot = default;
            return (side == -1 || side == 1) && row < MaxResidentialDepth &&
                _strips.TryGetValue(edgeId, out var strip) && col < strip.Columns &&
                _slots.TryGet(strip.At(side, col, row), out slot);
        }

        internal List<ZoneSlot> CaptureEdgePaint(EntityId edge)
        {
            SyncWithRoadNetwork();
            var paint = new List<ZoneSlot>();
            if (_strips.TryGetValue(edge, out var strip))
            {
                foreach (var id in strip.Slots)
                    if (_slots.TryGet(id, out var slot) && slot.Category != ZoneCategory.None) paint.Add(slot);
                foreach (var id in strip.DeepSlots.Values)
                    if (_slots.TryGet(id, out var slot) && slot.Category != ZoneCategory.None) paint.Add(slot);
            }
            return paint;
        }

        internal void RestoreEdgePaint(List<ZoneSlot> paint)
        {
            foreach (var saved in paint)
            {
                if (saved.Row >= MaxDepth) EnsureDeepSlot(saved.EdgeId, saved.Side, saved.Col, saved.Row);
                if (!TryGetSlot(saved.EdgeId, saved.Side, saved.Col, saved.Row, out var current)) continue;
                ref var slot = ref _slots.GetRef(current.Id);
                slot.Category = saved.Category;
                slot.Density = saved.Density;
            }
            if (paint.Count > 0) ResolveSlotOverlaps();
        }

        // Call once after a road command; unchanged strips retain their slot IDs and painted zones.
        public void SyncWithRoadNetwork()
        {
            if (_roadVersion == _network.Version) return;
            _network.QueryEdgesInBounds(new Bounds2D(-float.MaxValue, -float.MaxValue, float.MaxValue, float.MaxValue), _edges);
            _edges.Sort();
            var retired = new Dictionary<EntityId, Strip>(_strips);
            var created = new List<Strip>();
            var nodes = new HashSet<EntityId>();
            _surfaceIndex.Clear();
            _surfaces.Clear();
            foreach (var id in _edges)
            {
                _network.TryGetEdge(id, out var edge);
                if (edge.Elevation != RoadElevationMode.Ground) continue;

                var profile = RoadProfile.Get(edge);
                JunctionSolver.GetEdgeMouths(_network, edge, out var startMouth, out var endMouth);
                AddRoadSurface(edge, startMouth.TrimDistance, edge.Length - endMouth.TrimDistance, profile.HalfWidth);
                nodes.Add(edge.StartNode);
                nodes.Add(edge.EndNode);
                if (!profile.AllowsZoning) continue;

                // Keep existing zone addresses and saved paint anchored to the original road edges.
                float start = startMouth.ZoneTrimDistance > 0 ? startMouth.ZoneTrimDistance + JunctionMargin : 0;
                float end = edge.Length - (endMouth.ZoneTrimDistance > 0 ? endMouth.ZoneTrimDistance + JunctionMargin : 0);
                int columns = (int)Math.Clamp(MathF.Floor((end - start + .001f) / ZoneUnit), 0, ushort.MaxValue + 1);
                if (columns == 0) continue;
                if (_strips.TryGetValue(id, out var old) && old.Start == start && old.Columns == columns &&
                    old.Edge.Kind == edge.Kind && SameCurve(old.Edge.Curve, edge.Curve))
                {
                    retired.Remove(id);
                    continue;
                }
                created.Add(new Strip(edge, start, columns));
            }

            foreach (var node in nodes)
            {
                var junction = JunctionSolver.Solve(_network, node, Terrain);
                if (junction.Kind == JunctionKind.Bend && junction.Fillets.Length >= 2)
                {
                    var left = junction.Fillets[0].OuterPoints;
                    var right = junction.Fillets[1].OuterPoints;
                    for (int i = 1, j = right.Length - 1; i < left.Length; i++, j--)
                        AddSurface(new[] { Xz(left[i - 1]), Xz(right[j]), Xz(right[j - 1]), Xz(left[i]) });
                    continue;
                }
                Vec3[] outer = junction.OuterPolygon;
                if (outer.Length < 3) continue;
                var polygon = new Vec2[outer.Length];
                for (int i = 0; i < outer.Length; i++) polygon[i] = Xz(outer[i]);
                AddSurface(polygon);
            }

            // Keep old slot records available until replacement edges have inherited their paint.
            foreach (var entry in retired)
            {
                _strips.Remove(entry.Key);
                foreach (var id in entry.Value.Slots) _slotIndex.Remove(id);
                foreach (var id in entry.Value.DeepSlots.Values) _slotIndex.Remove(id);
            }
            foreach (var strip in created)
            {
                _strips.Add(strip.Edge.Id, strip);
                BuildStrip(strip, retired);
            }
            foreach (var strip in retired.Values)
            {
                foreach (var id in strip.Slots) _slots.Release(id);
                foreach (var id in strip.DeepSlots.Values) _slots.Release(id);
            }

            _roadVersion = _network.Version;
            ResolveSlotOverlaps();
        }

        // Recheck existing slots after a terrain or external obstacle edit.
        public void ResolveOverlaps()
        {
            if (_roadVersion != _network.Version) SyncWithRoadNetwork();
            else ResolveSlotOverlaps();
        }

        private static bool SameCurve(in CubicBezier3D a, in CubicBezier3D b) =>
            Vec3.DistanceSq(a.P0, b.P0) == 0 && Vec3.DistanceSq(a.P1, b.P1) == 0 &&
            Vec3.DistanceSq(a.P2, b.P2) == 0 && Vec3.DistanceSq(a.P3, b.P3) == 0;

        private void BuildStrip(Strip strip, Dictionary<EntityId, Strip> retired)
        {
            var sources = new List<Strip>();
            Bounds2D bounds = strip.Edge.Curve.ComputeBounds2D(SplitTolerance);
            foreach (var old in retired.Values)
                if (old.Edge.Id == strip.Edge.Id ||
                    (old.Edge.Curve.ComputeBounds2D().Intersects(bounds) &&
                    (FollowsCurve(strip.Edge.Curve, old.Edge.Curve) || FollowsCurve(old.Edge.Curve, strip.Edge.Curve))))
                    sources.Add(old);

            float width = RoadProfile.Get(strip.Edge).HalfWidth;
            for (int col = 0; col < strip.Columns; col++)
            {
                strip.Edge.Curve.SampleParcelAtDistance(strip.CenterDistance(col), out var pos, out var tangent);
                var heading = Xz(tangent).Normalized;
                var right = heading.PerpRight;
                var source = NearestColumn(sources, pos, heading, out int oldCol, out int sideSign);
                for (sbyte side = -1; side <= 1; side += 2)
                for (byte row = 0; row < (source != null && source.DeepSlots.Count > 0 ? MaxResidentialDepth : MaxDepth); row++)
                {
                    var oldId = source == null ? default : source.At(side * sideSign, oldCol, row);
                    if (row >= MaxDepth && !_slots.IsAlive(oldId)) continue;
                    Vec2 center = Xz(pos) + right * (side * (width + (row + .5f) * ZoneUnit));
                    var footprint = new Obb2D(center, HalfUnit - SlotInset, HalfUnit - SlotInset, heading.X, heading.Z);
                    var slot = new ZoneSlot
                    {
                        Id = _slots.Allocate(), EdgeId = strip.Edge.Id, Side = side, Col = (ushort)col, Row = row,
                        Footprint = footprint, GroundY = pos.Y
                    };
                    if (_slots.TryGet(oldId, out var old))
                    {
                        slot.Category = old.Category;
                        slot.Density = old.Density;
                    }
                    strip.Set(side, col, row, slot.Id);
                    _slots.GetRef(slot.Id) = slot;
                    _slotIndex.Insert(slot.Id, footprint.GetBounds());
                }
            }
        }

        private bool EnsureDeepSlot(EntityId edge, sbyte side, ushort col, byte row)
        {
            if (row < MaxDepth || row >= MaxResidentialDepth || (side != -1 && side != 1) ||
                !_strips.TryGetValue(edge, out var strip) || col >= strip.Columns ||
                strip.At(side, col, row).IsValid) return false;

            strip.Edge.Curve.SampleParcelAtDistance(strip.CenterDistance(col), out var position, out var tangent);
            var heading = Xz(tangent).Normalized;
            float offset = RoadProfile.Get(strip.Edge).HalfWidth + (row + .5f) * ZoneUnit;
            var center = Xz(position) + heading.PerpRight * (side * offset);
            var box = new Obb2D(center, HalfUnit - SlotInset, HalfUnit - SlotInset, heading.X, heading.Z);
            var id = _slots.Allocate();
            _slots.GetRef(id) = new ZoneSlot
            {
                Id = id, EdgeId = edge, Side = side, Col = col, Row = row, Footprint = box, GroundY = position.Y,
                Blocked = true
            };
            strip.Set(side, col, row, id);
            _slotIndex.Insert(id, box.GetBounds());
            return true;
        }

        private static bool FollowsCurve(in CubicBezier3D child, in CubicBezier3D parent)
        {
            // A crossing road may share an endpoint with a split piece. Require the whole piece to follow the old road.
            for (int i = 0; i <= 4; i++)
            {
                Vec3 point = child.Evaluate(i * .25f);
                parent.ClosestPoint(Xz(point), out float t, out float distanceSq);
                if (distanceSq > SplitTolerance * SplitTolerance ||
                    MathF.Abs(parent.Evaluate(t).Y - point.Y) > SplitTolerance) return false;
            }
            return true;
        }

        private static Strip NearestColumn(List<Strip> sources, Vec3 pos, Vec2 heading, out int column, out int sideSign)
        {
            Strip best = null;
            column = 0;
            sideSign = 1;
            float nearest = ZoneUnit * ZoneUnit * 2.25f;
            foreach (var old in sources)
            {
                float s = old.Edge.Curve.ClosestPoint(Xz(pos), out float t, out float distanceSq);
                int col = Math.Clamp((int)MathF.Round((s - old.CenterDistance(0)) / ZoneUnit), 0, old.Columns - 1);
                float delta = s - old.CenterDistance(col);
                float score = delta * delta + distanceSq;
                if (score > nearest || (score == nearest && best != null && old.Edge.Id.CompareTo(best.Edge.Id) > 0)) continue;
                best = old;
                nearest = score;
                column = col;
                sideSign = Vec2.Dot(heading, Xz(old.Edge.Curve.Tangent(t))) >= 0 ? 1 : -1;
            }
            return best;
        }

        private void AddRoadSurface(in RoadEdge edge, float from, float to, float width)
        {
            if (to <= from + 1e-4f) return;
            int steps = Math.Max(1, (int)MathF.Ceiling((to - from) / .5f));
            var curve = edge.Curve;
            Section(from, out var left, out var right);
            for (int i = 1; i <= steps; i++)
            {
                Section(i == steps ? to : from + (to - from) * i / steps, out var nextLeft, out var nextRight);
                AddSurface(new[] { left, right, nextRight, nextLeft });
                left = nextLeft;
                right = nextRight;
            }

            void Section(float distance, out Vec2 a, out Vec2 b)
            {
                curve.SampleAtDistance(distance, out var p, out var t);
                Vec2 side = Xz(t).Normalized.PerpRight * width;
                a = Xz(p) - side;
                b = Xz(p) + side;
            }
        }

        private void AddSurface(Vec2[] polygon)
        {
            Vec2 first = polygon[0];
            var bounds = new Bounds2D(first.X, first.Z, first.X, first.Z);
            foreach (var p in polygon) bounds = bounds.Encapsulate(p);
            _surfaceIndex.Insert(new EntityId(_surfaces.Count, 1), bounds);
            _surfaces.Add(polygon);
        }

        private static Vec2 Xz(Vec3 point) => new Vec2(point.X, point.Z);

        private void ResolveSlotOverlaps()
        {
            _slots.CopyAliveIds(_ordered);
            _ordered.Sort(CompareSlots);
            foreach (var id in _ordered) _slots.GetRef(id).Blocked = true;
            foreach (var id in _ordered)
            {
                ref var slot = ref _slots.GetRef(id);
                Vec2 center = slot.Footprint.Center;
                if (Terrain != null) slot.GroundY = Terrain.SampleHeight(center.X, center.Z);
                if (IsObstructed(slot.Footprint)) continue;

                _slotIndex.QueryBounds(slot.Footprint.GetBounds().Expand(SlotInset), _hits);
                bool overlaps = false;
                foreach (var otherId in _hits)
                {
                    ref var other = ref _slots.GetRef(otherId);
                    if (other.Blocked || !Geometry2D.Overlaps(slot.Footprint, other.Footprint)) continue;
                    overlaps = true;
                    break;
                }
                slot.Blocked = overlaps;
            }
            RemoveInvalidParcels();
            Version++;
        }

        private int CompareSlots(EntityId a, EntityId b)
        {
            ref var first = ref _slots.GetRef(a);
            ref var second = ref _slots.GetRef(b);
            int row = first.Row.CompareTo(second.Row);
            if (row != 0) return row;
            int edge = first.EdgeId.CompareTo(second.EdgeId);
            if (edge != 0) return edge;
            int side = first.Side.CompareTo(second.Side);
            return side != 0 ? side : first.Col.CompareTo(second.Col);
        }

        private bool IsObstructed(in Obb2D box)
        {
            if (box.Cos == 0 && box.Sin == 0) return true;
            Span<Vec2> corners = stackalloc Vec2[4];
            box.GetCorners(corners);
            float worldSize = Math.Min(_network.WorldSize, Terrain?.WorldSize ?? _network.WorldSize);
            foreach (var corner in corners)
                if (corner.X < 0 || corner.X > worldSize || corner.Z < 0 || corner.Z > worldSize ||
                    IsUnsuitableTerrain(corner)) return true;
            if (IsUnsuitableTerrain(box.Center) || _isObstacle?.Invoke(box) == true) return true;

            _surfaceIndex.QueryBounds(box.GetBounds().Expand(SlotInset), _hits);
            foreach (var id in _hits)
                if (Geometry2D.OverlapsPolygon(box, _surfaces[id.Index])) return true;
            return false;
        }

        internal bool IntersectsRoad(in Obb2D box, Vec2[] polygon)
        {
            SyncWithRoadNetwork();
            _surfaceIndex.QueryBounds(box.GetBounds(), _hits);
            foreach (var id in _hits)
            {
                var road = _surfaces[id.Index];
                if (polygon == null ? Geometry2D.OverlapsPolygon(box, road) :
                    Geometry2D.PolygonsOverlap(polygon, road)) return true;
            }
            return false;
        }

        private bool IsUnsuitableTerrain(Vec2 p) =>
            Terrain != null && (!Terrain.IsLand(p.X, p.Z) || Terrain.SampleSlope(p.X, p.Z) > MaxSlope);

        public bool TryAssignZone(EntityId id, ZoneCategory category, ZoneDensity density)
        {
            ValidateZone(category, density);
            SyncWithRoadNetwork();
            if (!AssignZone(id, category, density)) return false;
            Version++;
            return true;
        }

        private static void ValidateZone(ZoneCategory category, ZoneDensity density)
        {
            if ((byte)category > (byte)ZoneCategory.Industrial) throw new ArgumentOutOfRangeException(nameof(category));
            if ((byte)density > (byte)ZoneDensity.AutomaticResidential ||
                density == ZoneDensity.AutomaticResidential && category != ZoneCategory.Residential)
                throw new ArgumentOutOfRangeException(nameof(density));
        }

        internal BuildingManagerV2 PollutionBuildings { get; set; }

        private bool AssignZone(EntityId id, ZoneCategory category, ZoneDensity density, Dictionary<EntityId, ZoneSlot> before = null)
        {
            if (!_slots.IsAlive(id)) return false;
            ref var slot = ref _slots.GetRef(id);
            if (slot.Blocked || slot.OccupyingBuilding.IsValid || (slot.Category == category && slot.Density == density)) return false;
            if (category == ZoneCategory.Residential && PollutionBuildings != null &&
                PollutionSeparationRules.FindNearestViolation(slot.Footprint.Center,
                    PollutionSeparationRules.FootprintRadius(slot.Footprint), BuildingModel.Default, CellType.Residential,
                    PollutionBuildings, PollutionBuildings.Districts, out _, out _, out _)) return false;
            before?.TryAdd(id, slot);
            slot.Category = category;
            slot.Density = density;
            return true;
        }

        public int AssignZoneInBrush(Vec2 center, float radius, ZoneCategory category, ZoneDensity density) =>
            AssignZoneInBrush(center, radius, category, density, null);

        internal int AssignZoneInBrush(Vec2 center, float radius, ZoneCategory category, ZoneDensity density,
            Dictionary<EntityId, ZoneSlot> before)
        {
            ValidateZone(category, density);
            if (!float.IsFinite(radius) || radius < 0) throw new ArgumentOutOfRangeException(nameof(radius));
            if (!float.IsFinite(center.X) || !float.IsFinite(center.Z)) throw new ArgumentOutOfRangeException(nameof(center));
            SyncWithRoadNetwork();
            _slotIndex.QueryRadius(center, radius, _hits);
            int changed = 0;
            foreach (var id in _hits)
            {
                var box = _slots.GetRef(id).Footprint;
                Vec2 offset = center - box.Center;
                Vec2 axis = new Vec2(box.Cos, box.Sin);
                float x = Math.Max(0, MathF.Abs(Vec2.Dot(offset, axis)) - box.HalfWidth);
                float z = Math.Max(0, MathF.Abs(Vec2.Dot(offset, axis.PerpLeft)) - box.HalfDepth);
                if (x * x + z * z <= radius * radius && AssignZone(id, category, density, before)) changed++;
            }
            if (changed > 0) Version++;
            return changed;
        }

        public int AssignZoneInObb(in Obb2D box, ZoneCategory category, ZoneDensity density)
        {
            ValidateZone(category, density);
            SyncWithRoadNetwork();
            _slotIndex.QueryObb(box, _hits);
            int changed = 0;
            foreach (var id in _hits)
                if (Geometry2D.Overlaps(box, _slots.GetRef(id).Footprint) && AssignZone(id, category, density)) changed++;
            if (changed > 0) Version++;
            return changed;
        }

        public int FillEdgeSide(EntityId edgeId, sbyte side, ZoneCategory category, ZoneDensity density) =>
            FillEdgeSide(edgeId, side, category, density, null);

        internal int FillEdgeSide(EntityId edgeId, sbyte side, ZoneCategory category, ZoneDensity density,
            Dictionary<EntityId, ZoneSlot> before)
        {
            ValidateZone(category, density);
            SyncWithRoadNetwork();
            if ((side != -1 && side != 1) || !_strips.TryGetValue(edgeId, out var strip)) return 0;
            int changed = 0;
            for (int col = 0; col < strip.Columns; col++)
            for (int row = 0; row < MaxDepth; row++)
                if (AssignZone(strip.At(side, col, row), category, density, before)) changed++;
            if (changed > 0) Version++;
            return changed;
        }

        internal bool TryPickSlot(Vec2 point, float reach, bool includeBlocked, out ZoneSlot nearest)
        {
            SyncWithRoadNetwork();
            _slotIndex.QueryRadius(point, reach, _hits);
            nearest = default;
            float bestCenter = float.PositiveInfinity;
            float best = reach * reach;
            foreach (var id in _hits)
            {
                ref var slot = ref _slots.GetRef(id);
                if (!includeBlocked && slot.Blocked) continue;
                var box = slot.Footprint;
                Vec2 offset = point - box.Center;
                var axis = new Vec2(box.Cos, box.Sin);
                float x = Math.Max(0, MathF.Abs(Vec2.Dot(offset, axis)) - box.HalfWidth);
                float z = Math.Max(0, MathF.Abs(Vec2.Dot(offset, axis.PerpLeft)) - box.HalfDepth);
                float distance = x * x + z * z;
                if (distance > best) continue;
                float center = offset.LengthSq;
                if (distance == best && nearest.Id.IsValid)
                {
                    if (slot.Blocked != nearest.Blocked)
                    {
                        if (slot.Blocked) continue;
                    }
                    else if (center > bestCenter || (center == bestCenter && id.CompareTo(nearest.Id) >= 0)) continue;
                }
                bestCenter = center;
                nearest = slot;
                best = distance;
            }
            return nearest.Id.IsValid;
        }

        internal void CollectPaintSlots(Vec2 point, bool wholeSide, HashSet<EntityId> selection) =>
            CollectPaintSlots(point, AutoPaintDepth, wholeSide, selection);

        internal void CollectPaintSlots(Vec2 point, int depth, bool wholeSide, HashSet<EntityId> selection) =>
            CollectPaintColumns(point, wholeSide ? MaxDepth : Math.Clamp(depth, 1, MaxDepth), wholeSide, selection);

        internal void CollectWorkshopPaintSlots(Vec2 point, bool wholeSide, HashSet<EntityId> selection) =>
            CollectPaintColumns(point, MaxWorkshopCells, wholeSide, selection);

        internal void CollectIndustrialPaintSlots(Vec2 point, ZoneDensity density, bool wholeSide, HashSet<EntityId> selection)
        {
            var largest = BuildingCatalog.Footprint(density == ZoneDensity.High
                ? BuildingModel.VnIndustrialComplex : BuildingModel.VnLogisticsCenter);
            CollectPaintColumns(point, largest.Depth, wholeSide, selection);
        }

        internal void CollectUrbanApartmentSlots(Vec2 point, bool wholeSide, HashSet<EntityId> selection) =>
            CollectPaintColumns(point, MaxResidentialDepth, wholeSide, selection);

        internal void CollectCommercialPaintSlots(Vec2 point, ZoneDensity density, bool wholeSide, HashSet<EntityId> selection)
        {
            int depth = density == ZoneDensity.Low
                ? Math.Max(BuildingCatalog.Footprint(BuildingModel.NightMarket).Depth,
                    BuildingCatalog.Footprint(BuildingModel.VnWholesaleMarket).Depth)
                : BuildingCatalog.Footprint(BuildingModel.VnMegaMall).Depth;
            CollectPaintColumns(point, depth, wholeSide, selection);
        }

        private void CollectPaintColumns(Vec2 point, int depth, bool wholeSide, HashSet<EntityId> selection)
        {
            if (!TryPickSlot(point, ZoneUnit, true, out var nearest) ||
                !_strips.TryGetValue(nearest.EdgeId, out var strip)) return;
            int first = wholeSide ? 0 : nearest.Col;
            int last = wholeSide ? strip.Columns : nearest.Col + 1;
            if (!wholeSide && depth > MaxDepth && selection.Contains(strip.At(nearest.Side, nearest.Col, depth - 1))) return;
            bool created = false;
            for (int col = first; col < last; col++)
            for (byte row = 0; row < depth; row++)
            {
                if (row >= MaxDepth) created |= EnsureDeepSlot(nearest.EdgeId, nearest.Side, (ushort)col, row);
                var id = strip.At(nearest.Side, col, row);
                if (id.IsValid) selection.Add(id);
            }
            if (created) ResolveSlotOverlaps();
        }

        internal void CollectAutomaticResidentialSlots(Vec2 point, bool wholeSide, HashSet<EntityId> selection)
        {
            if (!wholeSide)
            {
                CollectPaintSlots(point, false, selection);
                return;
            }
            if (!TryPickSlot(point, ZoneUnit, true, out var nearest) ||
                !_strips.TryGetValue(nearest.EdgeId, out var strip)) return;
            bool created = false;
            for (int col = 0; col < strip.Columns; col++)
            for (byte row = 0; row < MaxResidentialDepth; row++)
            {
                if (row >= MaxDepth) created |= EnsureDeepSlot(nearest.EdgeId, nearest.Side, (ushort)col, row);
                selection.Add(strip.At(nearest.Side, col, row));
            }
            if (created) ResolveSlotOverlaps();
        }

        internal static bool CanPaint(in ZoneSlot slot, ZoneCategory category, ZoneDensity density) =>
            !slot.Blocked && !slot.OccupyingBuilding.IsValid && (slot.Category != category || slot.Density != density);

        internal bool ApplyPaintHistory(IReadOnlyDictionary<EntityId, ZoneSlot> expected, IReadOnlyDictionary<EntityId, ZoneSlot> target, bool requireBuildable = false)
        {
            SyncWithRoadNetwork();
            foreach (var pair in expected)
            {
                if (!_slots.TryGet(pair.Key, out var slot) || slot.OccupyingBuilding.IsValid || requireBuildable && slot.Blocked ||
                    slot.Category != pair.Value.Category || slot.Density != pair.Value.Density) return false;
            }
            foreach (var pair in target)
            {
                ref var slot = ref _slots.GetRef(pair.Key);
                slot.Category = pair.Value.Category;
                slot.Density = pair.Value.Density;
            }
            Version++;
            return true;
        }

        // The building ID is supplied by the caller. Row zero must belong to every selected column.
        public bool TryAllocateParcel(EntityId edgeId, sbyte side, ushort startCol, byte widthCols, byte depthRows,
            EntityId buildingId, out ZoneParcel parcel)
        {
            parcel = default;
            if (!buildingId.IsValid || !TryPlanParcel(edgeId, side, startCol, widthCols, depthRows, out var plan)) return false;
            ClaimParcel(ref plan, buildingId);
            return TryGetParcel(plan.Id, out parcel);
        }

        internal bool TryPlanParcel(EntityId edgeId, sbyte side, ushort startCol, byte widthCols, byte depthRows,
            out ZoneParcel parcel, EntityId replacingParcel = default, EntityId owner = default)
        {
            parcel = default;
            SyncWithRoadNetwork();
            if ((side != -1 && side != 1) ||
                widthCols < 1 || widthCols > MaxResidentialWidth || depthRows < 1 || depthRows > MaxResidentialDepth ||
                !_strips.TryGetValue(edgeId, out var strip) || startCol + widthCols > strip.Columns) return false;

            ref var frontage = ref _slots.GetRef(strip.At(side, startCol, 0));
            bool permitsLargeParcel = frontage.Category == ZoneCategory.Commercial ||
                frontage.Category == ZoneCategory.Residential &&
                frontage.Density is ZoneDensity.High or ZoneDensity.AutomaticResidential ||
                frontage.Category == ZoneCategory.Industrial && frontage.Density is ZoneDensity.Medium or ZoneDensity.High;
            if (frontage.Category == ZoneCategory.None ||
                (widthCols > MaxDepth || depthRows > MaxDepth) && !permitsLargeParcel) return false;
            for (int col = startCol; col < startCol + widthCols; col++)
            for (int row = 0; row < depthRows; row++)
            {
                var id = strip.At(side, col, row);
                if (!_slots.TryGet(id, out var slot) || slot.Blocked || (slot.OccupyingBuilding.IsValid && slot.OccupyingBuilding != owner) ||
                    slot.Category != frontage.Category || slot.Density != frontage.Density) return false;
            }

            float s = strip.CenterDistance(startCol) + (widthCols - 1) * HalfUnit;
            strip.Edge.Curve.SampleParcelAtDistance(s, out var point, out var tangent);
            Vec2 heading = Xz(tangent).Normalized;
            Vec2 facing = heading.PerpRight * -side;
            float halfWidth = widthCols * HalfUnit, halfDepth = depthRows * HalfUnit;
            Vec2 center = Xz(point) - facing * (RoadProfile.Get(strip.Edge).HalfWidth + halfDepth);
            var footprint = new Obb2D(center, halfWidth, halfDepth, heading.X, heading.Z);
            if (IsObstructed(Inset(footprint))) return false;
            _parcelIndex.QueryBounds(footprint.GetBounds().Expand(SlotInset), _hits);
            foreach (var id in _hits)
                if (id != replacingParcel && Geometry2D.Overlaps(Inset(footprint), Inset(_parcels.GetRef(id).Footprint))) return false;

            parcel = new ZoneParcel
            {
                EdgeId = edgeId, Side = side, StartCol = startCol,
                WidthCols = widthCols, DepthRows = depthRows, Footprint = footprint, FrontageDistance = s,
                YawRadians = MathF.Atan2(facing.X, facing.Z), Category = frontage.Category, Density = frontage.Density
            };
            return true;
        }

        // A plan is consumed synchronously by the simulation thread.
        internal void ClaimParcel(ref ZoneParcel plan, EntityId building)
        {
            var strip = _strips[plan.EdgeId];
            var slots = new EntityId[plan.WidthCols * plan.DepthRows];
            int index = 0;
            for (int col = plan.StartCol; col < plan.StartCol + plan.WidthCols; col++)
            for (int row = 0; row < plan.DepthRows; row++) slots[index++] = strip.At(plan.Side, col, row);
            plan.SlotIds = slots;
            if (!plan.Id.IsValid) plan.Id = _parcels.Allocate();
            _parcels.RestoreAt(plan.Id, plan);
            foreach (var id in plan.SlotIds) _slots.GetRef(id).OccupyingBuilding = building;
            _parcelIndex.Insert(plan.Id, plan.Footprint.GetBounds());
            Version++;
        }

        internal bool CanRestoreParcel(EntityId id) => !_parcels.IsIndexOccupied(id.Index);

        private static Obb2D Inset(in Obb2D box) =>
            new Obb2D(box.Center, box.HalfWidth - SlotInset, box.HalfDepth - SlotInset, box.Cos, box.Sin);

        public bool TryGetParcel(EntityId id, out ZoneParcel parcel)
        {
            if (!_parcels.TryGet(id, out parcel)) return false;
            parcel.SlotIds = (EntityId[])parcel.SlotIds.Clone();
            return true;
        }

        public bool ReleaseParcel(EntityId id)
        {
            if (!_parcels.TryGet(id, out var parcel)) return false;
            foreach (var slot in parcel.SlotIds)
                if (_slots.IsAlive(slot)) _slots.GetRef(slot).OccupyingBuilding = EntityId.Invalid;
            _parcelIndex.Remove(id);
            _parcels.Release(id);
            Version++;
            return true;
        }

        private void RemoveInvalidParcels()
        {
            _parcels.CopyAliveIds(_parcelIds);
            foreach (var id in _parcelIds)
            {
                ref var parcel = ref _parcels.GetRef(id);
                bool invalid = false;
                foreach (var slot in parcel.SlotIds)
                {
                    if (_slots.IsAlive(slot) && !_slots.GetRef(slot).Blocked) continue;
                    invalid = true;
                    break;
                }
                if (invalid || IsObstructed(Inset(parcel.Footprint))) ReleaseParcel(id);
            }
        }
    }
}
