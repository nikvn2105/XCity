using System;
using System.Collections.Generic;

namespace XCity
{
    /// <summary>
    /// Phase 4b: a road drawn as one quadratic curve (start, control, end in cell units, cell centres at .5).
    /// The curve is laid onto the grid as ordinary road cells, so access, utilities, traffic and pathing are
    /// unchanged; the curve itself is only for drawing and vehicles (phase 4d).
    /// </summary>
    [Serializable]
    public struct RoadSegment
    {
        public float ax, az, cx, cz, bx, bz;
        public RoadType type;
        public bool starterCubic;
        public bool wideAvenue;
        public bool diagonalBridge;
        public float bridgeChannel;
        public float c2x, c2z;

        public RoadSegment(float ax, float az, float cx, float cz, float bx, float bz, RoadType type)
        {
            this.ax = ax; this.az = az; this.cx = cx; this.cz = cz; this.bx = bx; this.bz = bz; this.type = type;
            starterCubic = wideAvenue = diagonalBridge = false; c2x = c2z = bridgeChannel = 0f;
        }

        internal static RoadPoint RoundPlacementEnd(RoadPoint start, RoadPoint end)
        {
            RoadPoint delta = end - start;
            float length = delta.Length;
            if (length == 0f) return start;
            float meters = MathF.Round(length * CitySimulation.MetersPerCell, MidpointRounding.AwayFromZero);
            return start + delta * (meters / (length * CitySimulation.MetersPerCell));
        }

        internal const float MaxSliderBend = 16f;

        internal static RoadSegment FromBend(int x, int z, int endX, int endZ, RoadType type, float bend)
            => FromBend(new RoadPoint(x + .5f, z + .5f), new RoadPoint(endX + .5f, endZ + .5f), type, bend);

        internal static RoadSegment FromBend(RoadPoint start, RoadPoint end, RoadType type, float bend)
        {
            RoadPoint chord = end - start;
            RoadPoint control = (start + end) * .5f + chord.Right.Unit * (chord.LengthSquared > 0f ? bend : 0f);
            // Positive is to the right when looking from the start towards the end.
            return new RoadSegment(start.X, start.Z, control.X, control.Z, end.X, end.Z, type)
                { wideAvenue = type == RoadType.Avenue };
        }

        internal float SliderMinimumRadius => type == RoadType.Highway ? HighwayGeometry.MinimumRadius :
            wideAvenue ? 3f : 1.5f;

        // The control point moves perpendicular to the chord, so the midpoint
        // has the smallest radius. Samples near the ends may still be valid.
        internal bool SliderRadiusFits() => SliderRadiusFitsAt(.5f);

        internal bool SliderRadiusFitsAt(float t)
        {
            double ax = cx - this.ax, az = cz - this.az;
            double bx = this.bx - cx, bz = this.bz - cz;
            double speedX = ax + (bx - ax) * t, speedZ = az + (bz - az) * t;
            double speedSquared = speedX * speedX + speedZ * speedZ;
            return speedSquared > 1e-8 &&
                2.0 * speedSquared * Math.Sqrt(speedSquared) >= Math.Abs(ax * bz - az * bx) * SliderMinimumRadius;
        }

        internal static RoadSegment HighwayS(float ax, float az, float bx, float bz, bool alongX)
        {
            float distance = alongX ? (bx - ax) / 3f : (bz - az) / 3f;
            return new RoadSegment(ax, az, ax + (alongX ? distance : 0f),
                az + (alongX ? 0f : distance), bx, bz, RoadType.Highway)
            {
                starterCubic = true,
                c2x = bx - (alongX ? distance : 0f),
                c2z = bz - (alongX ? 0f : distance)
            };
        }

        public (float X, float Z) At(float t)
        {
            if (starterCubic)
            {
                float reverse = 1f - t, v = 3f * reverse * reverse * t, w = 3f * reverse * t * t, end = t * t * t;
                return (ax + (cx - ax) * v + (c2x - ax) * w + (bx - ax) * end,
                    az + (cz - az) * v + (c2z - az) * w + (bz - az) * end);
            }
            float u = 1f - t;
            return (u * u * ax + 2f * u * t * cx + t * t * bx, u * u * az + 2f * u * t * cz + t * t * bz);
        }
    }

    public sealed partial class CitySimulation
    {
        internal const int MaxSegmentCells = 256;

        private readonly Dictionary<int, RoadSegment> _segments = new Dictionary<int, RoadSegment>();
        private readonly Dictionary<int, List<int>> _segmentCells = new Dictionary<int, List<int>>();
        private readonly int[] _cellSegment = new int[GridSize * GridSize];
        private int _nextSegmentId = 1;

        internal event Action<int, RoadSegment, bool> RoadSegmentChanged;

        public IReadOnlyDictionary<int, RoadSegment> RoadSegments => _segments;

        /// <summary>Segment drawn through this road cell, 0 for plain grid roads.</summary>
        public int SegmentAt(int x, int z) => IsInBounds(x, z) ? _cellSegment[CellIndex(x, z)] : 0;

        /// <summary>
        /// Grid cells along the curve as a 4-connected path from start to end (a diagonal step gets the
        /// cell on the x side first). Empty when an endpoint is off the map or the path is too long.
        /// </summary>
        internal static List<(int X, int Z)> RasterizeSegment(RoadSegment segment)
        {
            var cells = new List<(int X, int Z)>();
            float length = Distance(segment.ax, segment.az, segment.cx, segment.cz) +
                Distance(segment.cx, segment.cz, segment.bx, segment.bz);
            int samples = Math.Max(1, (int)Math.Ceiling(length * 4f));
            for (int i = 0; i <= samples; i++)
            {
                var (fx, fz) = segment.At(i / (float)samples);
                int x = (int)Math.Floor(fx), z = (int)Math.Floor(fz);
                if (!IsInBounds(x, z)) return new List<(int X, int Z)>();
                if (cells.Count > 0)
                {
                    var (px, pz) = cells[cells.Count - 1];
                    if (px == x && pz == z) continue;
                    // Keep every step to a shared edge so the cells form one connected road.
                    while (Math.Abs(x - px) + Math.Abs(z - pz) > 1)
                    {
                        if (x != px) px += Math.Sign(x - px);
                        else pz += Math.Sign(z - pz);
                        cells.Add((px, pz));
                    }
                }
                cells.Add((x, z));
                if (cells.Count > MaxSegmentCells) return new List<(int X, int Z)>();
            }
            return cells;
        }

        internal static List<(int X, int Z)> SegmentFootprint(RoadSegment segment)
        {
            if (!segment.wideAvenue) return RasterizeSegment(segment);
            if (!HighwayGeometry.TryCreateAvenue(segment, out var geometry)) return new List<(int X, int Z)>();
            var cells = new List<(int X, int Z)>(geometry.Tiles.Count);
            foreach (int key in geometry.Tiles.Keys) cells.Add((key / GridSize, key % GridSize));
            return cells;
        }

        internal LotIssue QuoteSliderRoadTile(int x, int z, RoadType type, RoadConnections exit, out int cost)
        {
            cost = 0;
            if (!IsInBounds(x, z)) return LotIssue.OutsideMap;
            if (!WorldTerrain.IsLand(x, z)) return LotIssue.Water;
            CityCell cell = _cells[x, z];
            if (cell.Type is not (CellType.Empty or CellType.Road) || cell.IsBridge ||
                cell.OverpassAxis != RoadConnections.None || cell.AvenueOverpassStep != 0 ||
                cell.RoadType == RoadType.Highway || DiamondAt(x, z) != null || PresetRampAt(x, z) != null ||
                !CanBuildUnderHighway(x, z, CellType.Road) ||
                (cell.RoadType == RoadType.Pedestrian && type != RoadType.Pedestrian) ||
                (type == RoadType.Pedestrian && (cell.RoadType == RoadType.Avenue ||
                    (cell.RoadType != RoadType.Pedestrian && SegmentAt(x, z) != 0) ||
                    AvenueTwin(x, z) != RoadConnections.None)))
                return LotIssue.Occupied;
            if (cell.Type == CellType.Road && cell.RoadType == type &&
                (type != RoadType.OneWay || cell.OneWayExit == exit)) return LotIssue.None;
            if (TryQuoteCell(x, z, CellType.Road, BuildingModel.Default, out cost, out _,
                budget: int.MaxValue, roadType: type, exit: exit)) return LotIssue.None;
            return LotIssue.Occupied;
        }

        private static float Distance(float ax, float az, float bx, float bz) =>
            (float)Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));

        /// <summary>Builds the curve as road cells (one undo step) and records it over the cells it now owns.</summary>
        public bool TryBuildSegment(RoadSegment segment, out int id)
        {
            if (segment.type == RoadType.Highway) return TryBuildHighway(segment, out id);
            if (segment.wideAvenue) return TryBuildWideAvenueCurve(segment, out id);
            id = 0;
            List<(int X, int Z)> cells = RasterizeSegment(segment);
            if (cells.Count < 2) return false;
            // Curves stay on land for now (bridges remain straight spans), so nothing is half-built.
            int cost = 0;
            bool pedestrian = segment.type == RoadType.Pedestrian;
            foreach (var (x, z) in cells)
            {
                CityCell cell = _cells[x, z];
                if (DiamondAt(x, z) != null || PresetRampAt(x, z) != null || cell.RoadType == RoadType.Highway || cell.AvenueOverpassStep != 0 || (!IsBuildable(x, z) && cell.Type != CellType.Road) ||
                    (cell.RoadType == RoadType.Pedestrian && (!pedestrian || AvenueTwin(x, z) != RoadConnections.None)))
                    return false;
                if (!pedestrian) continue;
                if (cell.IsBridge || cell.Type is not (CellType.Empty or CellType.Road) ||
                    cell.RoadType == RoadType.Avenue ||
                    (cell.RoadType != RoadType.Pedestrian && SegmentAt(x, z) != 0)) return false;
                if (cell.Type == CellType.Road && cell.RoadType == RoadType.Pedestrian) continue;
                if (!TryQuoteCell(x, z, CellType.Road, BuildingModel.Default, out int tileCost, out _,
                    roadType: segment.type)) return false;
                cost += tileCost;
            }
            if (cost > Money) return false;
            // Paired road types use a single tile width in the curve tool.
            if (!TryBuildSingleWidthRoad(cells, segment.type)) return false;
            id = AttachSegment(segment, cells);
            if (id == 0) return false;
            _undoSteps[_undoSteps.Count - 1].RoadSegmentAdded = id;
            ClearEditsOnNewRibbon(_segmentCells[id]);
            return true;
        }

        internal bool TryBuildSliderRoad(RoadSegment segment)
        {
            if (SliderCoversFrontage(segment) || !RoadCurves.QuoteEndJoins(segment, out _, out _, out _, out _)) return false;
            if (segment.type == RoadType.Highway) return TryBuildSegment(segment, out _);
            if (!segment.SliderRadiusFits() || IsBankrupt) return false;

            var cells = SegmentFootprint(segment);
            if (cells.Count < 2) return false;
            var quoted = new HashSet<(int X, int Z)>();
            var exit = RoadConnections.None;
            for (int i = 0; i < cells.Count; i++)
            {
                var (x, z) = cells[i];
                if (!segment.wideAvenue && i + 1 < cells.Count)
                {
                    var (nextX, nextZ) = cells[i + 1];
                    exit = RoadCatalog.ExitForStep(segment.type, nextX - x, nextZ - z, exit);
                }
                if (!quoted.Add((x, z))) continue;
                if (QuoteSliderRoadTile(x, z, segment.type, exit, out _) != LotIssue.None) return false;
            }
            int cost = QuoteRoadLength(segment);
            if (!TryBuildSingleWidthRoad(cells, segment.type, segmentCost: cost)) return false;
            int id = AttachSegment(segment, cells);
            _undoSteps[_undoSteps.Count - 1].RoadSegmentAdded = id;
            ClearEditsOnNewRibbon(_segmentCells[id]);
            return true;
        }

        internal int QuoteRoadLength(RoadSegment segment, RoadArc arc = null)
        {
            arc ??= new RoadArc(segment);
            int rate = RoadCatalog.Cost(segment.type) * (segment.wideAvenue ? 2 : 1);
            int samples = Math.Max(1, (int)Math.Ceiling(arc.Length * 16f));
            float step = arc.Length / samples;
            double total = 0;
            for (int i = 0; i < samples; i++)
            {
                var point = arc.Sample((i + .5f) * step, out var tangent);
                const float centerTolerance = .025f;
                if (IsInBounds((int)point.X, (int)point.Z) && _cells[(int)point.X, (int)point.Z].Type == CellType.Road &&
                    RoadCurves.TryProjectRoadCenter(point, centerTolerance, segment.type, elevated: false,
                        out var onRoad, out var roadHeading) &&
                    Math.Abs(RoadPoint.Dot(roadHeading, tangent)) >= .999f &&
                    Math.Abs(RoadPoint.Dot(onRoad - point, tangent)) < .005f)
                {
                    int x = (int)Math.Floor(onRoad.X), z = (int)Math.Floor(onRoad.Z);
                    var cell = _cells[x, z];
                    int previousRate = RoadCatalog.Cost(cell.RoadType) *
                        (AvenueTwin(x, z) != RoadConnections.None || RoadCurves.TryGetWideAvenue(x, z, out _) ? 2 : 1);
                    total += Math.Max(0, rate - previousRate) * step;
                }
                else total += rate * step;
            }
            return (int)Math.Round(total, MidpointRounding.AwayFromZero);
        }

        internal bool SliderCoversFrontage(RoadSegment segment)
        {
            if (_frontageAnchors.Count == 0) return false;
            float left = Math.Min(segment.ax, Math.Min(segment.bx, segment.cx)) - 2f;
            float right = Math.Max(segment.ax, Math.Max(segment.bx, segment.cx)) + 2f;
            float bottom = Math.Min(segment.az, Math.Min(segment.bz, segment.cz)) - 2f;
            float top = Math.Max(segment.az, Math.Max(segment.bz, segment.cz)) + 2f;
            RoadArc arc = null;
            float half = segment.wideAvenue ? HighwayGeometry.AvenueHalfWidth :
                segment.type == RoadType.Highway ? HighwayGeometry.HalfWidth : .445f;
            Span<RoadPoint> polygon = stackalloc RoadPoint[4];
            foreach (int index in _frontageAnchors)
            {
                var pose = _cells[index / GridSize, index % GridSize].Roadside;
                var lot = pose.Lot();
                if (lot.MinX > right || lot.MaxX + 1 < left || lot.MinZ > top || lot.MaxZ + 1 < bottom) continue;
                arc ??= new RoadArc(segment);
                int steps = Math.Max(1, (int)Math.Ceiling(arc.Length * 4f));
                RoadPoint a = arc.Sample(0f, out var direction);
                polygon[0] = a - direction.Right * half;
                polygon[3] = a + direction.Right * half;
                for (int i = 1; i <= steps; i++)
                {
                    RoadPoint b = arc.Sample(arc.Length * i / steps, out direction);
                    polygon[1] = b - direction.Right * half;
                    polygon[2] = b + direction.Right * half;
                    if (pose.OverlapsPolygon(polygon)) return true;
                    polygon[0] = polygon[1];
                    polygon[3] = polygon[2];
                }
            }
            return false;
        }

        private bool TryBuildWideAvenueCurve(RoadSegment segment, out int id)
        {
            id = 0;
            if (IsBankrupt) return false;
            var cells = SegmentFootprint(segment);
            if (cells.Count < 2) return false;
            int cost = 0;
            foreach (var (x, z) in cells)
            {
                if (QuoteSliderRoadTile(x, z, segment.type, RoadConnections.None, out int tileCost) != LotIssue.None)
                    return false;
                cost += tileCost;
            }
            if (cost > Money || !TryBuildSingleWidthRoad(cells, segment.type)) return false;
            id = AttachSegment(segment, cells);
            if (id == 0) return false;
            _undoSteps[_undoSteps.Count - 1].RoadSegmentAdded = id;
            ClearEditsOnNewRibbon(_segmentCells[id]);
            return true;
        }

        // Junction cells already owned by an earlier curve keep that owner.
        private int AttachSegment(RoadSegment segment, List<(int X, int Z)> cells, int id = 0)
        {
            foreach (var (x, z) in cells)
                if (_cells[x, z].Type != CellType.Road || _cells[x, z].RoadType == RoadType.Highway) return 0;
            if (id == 0) id = _nextSegmentId++;
            _segments[id] = segment;
            var owned = new List<int>(cells.Count);
            foreach (var (x, z) in cells)
            {
                int index = CellIndex(x, z);
                if (_cellSegment[index] != 0) continue;
                _cellSegment[index] = id;
                owned.Add(index);
            }
            _segmentCells[id] = owned;
            // Attaching a single-width spline changes whether its stored Avenue tiles may pair.
            if (RoadCatalog.IsPaired(segment.type)) Roads.InvalidateAvenuePairing();
            RoadSegmentChanged?.Invoke(id, segment, true);
            return id;
        }

        // Called from TrackCell: a curve that loses any of its road cells falls back to plain grid road.
        // The dropped curve is kept for the next undo step, so undoing the bulldoze brings the curve back.
        private void TrackSegmentCell(int index, CellType type)
        {
            int id = _cellSegment[index];
            if (id == 0 || type == CellType.Road) return;
            _droppedSegments.Add((id, _segments[id]));
            DetachSegment(id);
        }

        private void DetachSegment(int id)
        {
            if (!_segments.Remove(id, out var segment)) return;
            foreach (int cell in _segmentCells[id]) _cellSegment[cell] = 0;
            _segmentCells.Remove(id);
            if (RoadCatalog.IsPaired(segment.type)) Roads.InvalidateAvenuePairing();
            RoadSegmentChanged?.Invoke(id, segment, false);
        }

        private readonly List<(int Id, RoadSegment Segment)> _droppedSegments = new List<(int Id, RoadSegment Segment)>();

        private List<(int Id, RoadSegment Segment)> TakeDroppedSegments()
        {
            if (_droppedSegments.Count == 0) return null;
            var taken = new List<(int Id, RoadSegment Segment)>(_droppedSegments);
            _droppedSegments.Clear();
            return taken;
        }

        private void RestoreDroppedSegments(List<(int Id, RoadSegment Segment)> segments)
        {
            _droppedSegments.Clear();
            if (segments == null) return;
            foreach (var (id, segment) in segments)
            {
                List<(int X, int Z)> cells = SegmentFootprint(segment);
                if (cells.Count >= 2) AttachSegment(segment, cells, id);
            }
        }

        private void WriteRoadSegments(CitySnapshot snapshot)
        {
            if (_segments.Count == 0) return;
            var ids = new List<int>(_segments.Keys);
            ids.Sort();
            snapshot.roadSegments = new RoadSegment[ids.Count];
            for (int i = 0; i < ids.Count; i++) snapshot.roadSegments[i] = _segments[ids[i]];
        }

        // Saved curves are re-laid on the restored grid; one whose cells are no longer all road is dropped.
        private void RestoreRoadSegments(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < 18 || snapshot.roadSegments == null) return;
            foreach (RoadSegment segment in snapshot.roadSegments)
            {
                if (segment.starterCubic || segment.type > RoadType.Pedestrian ||
                    segment.diagonalBridge && snapshot.schemaVersion < DiagonalBridgeSchemaVersion ||
                    segment.wideAvenue && snapshot.schemaVersion < WideAvenueCurveSchemaVersion ||
                    (snapshot.schemaVersion < 25 && segment.type == RoadType.Pedestrian)) continue;
                List<(int X, int Z)> cells = SegmentFootprint(segment);
                if (cells.Count >= 2) AttachSegment(segment, cells);
            }
        }
    }
}
