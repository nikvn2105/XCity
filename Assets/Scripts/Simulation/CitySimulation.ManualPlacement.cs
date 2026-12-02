using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal struct RoadsideStation
    {
        public float x, z, angle;
        public int roadPlusOne;
        public byte setbackSteps;
        public byte width, depth;
        public float roadEdge;
        public int anchorPlusOne;

        internal const float HalfWidth = 3.7f / 8f;
        internal const int MaxSetbackSteps = 14;
        internal bool HasFrontage => width != 0;
        internal float Span => 2f * HalfWidth * Math.Max(1, (int)width);
        internal float Length => 2f * HalfWidth * Math.Max(1, (int)depth);
        internal float Setback => (HasFrontage ? Length * .5f + roadEdge + .08f : .98f) + .1f * setbackSteps;
        internal bool Exists => roadPlusOne != 0;
        internal RoadPoint Center => new RoadPoint(x, z);
        internal RoadPoint Facing => new RoadPoint((float)Math.Sin(angle), (float)Math.Cos(angle));
        internal int QuarterTurns => ((int)Math.Round(angle / (Math.PI * .5))) & 3;

        internal bool Overlaps(RoadsideStation other)
        {
            var first = this;
            RoadPoint a = Facing, b = other.Facing, delta = other.Center - Center;
            return Meets(a) && Meets(a.Right) && Meets(b) && Meets(b.Right);

            bool Meets(RoadPoint axis) => Math.Abs(RoadPoint.Dot(delta, axis)) <
                first.ProjectRadius(axis, a) + other.ProjectRadius(axis, b) - .001f;
        }

        internal bool OverlapsCell(int x, int z)
        {
            RoadPoint facing = Facing;
            RoadPoint delta = new RoadPoint(x + .5f, z + .5f) - Center;
            const float tolerance = .001f;
            return Math.Abs(delta.X) < ProjectRadius(new RoadPoint(1f, 0f), facing) + .5f - tolerance &&
                Math.Abs(delta.Z) < ProjectRadius(new RoadPoint(0f, 1f), facing) + .5f - tolerance &&
                Math.Abs(RoadPoint.Dot(delta, facing)) < Length * .5f + (Math.Abs(facing.X) + Math.Abs(facing.Z)) * .5f - tolerance &&
                Math.Abs(RoadPoint.Dot(delta, facing.Right)) < Span * .5f + (Math.Abs(facing.X) + Math.Abs(facing.Z)) * .5f - tolerance;
        }

        private float ProjectRadius(RoadPoint axis, RoadPoint front) =>
            (Length * Math.Abs(RoadPoint.Dot(axis, front)) + Span * Math.Abs(RoadPoint.Dot(axis, front.Right))) * .5f;

        internal bool OverlapsPolygon(ReadOnlySpan<RoadPoint> polygon)
        {
            RoadPoint facing = Facing, center = Center;
            if (!Meets(polygon, center, facing, Length * .5f) ||
                !Meets(polygon, center, facing.Right, Span * .5f)) return false;
            for (int i = 0; i < polygon.Length; i++)
            {
                RoadPoint edge = polygon[(i + 1) % polygon.Length] - polygon[i];
                if (edge.LengthSquared < 1e-8f) continue;
                RoadPoint axis = edge.Unit.Right;
                if (!Meets(polygon, center, axis, ProjectRadius(axis, facing))) return false;
            }
            return true;

            static bool Meets(ReadOnlySpan<RoadPoint> points, RoadPoint center, RoadPoint axis, float radius)
            {
                float low = float.PositiveInfinity, high = float.NegativeInfinity;
                foreach (RoadPoint point in points)
                {
                    float d = RoadPoint.Dot(point - center, axis);
                    low = Math.Min(low, d);
                    high = Math.Max(high, d);
                }
                return low < radius - .001f && high > -radius + .001f;
            }
        }

        internal BuildingLot Lot()
        {
            RoadPoint front = Facing;
            float radiusX = (Span * Math.Abs(front.Z) + Length * Math.Abs(front.X)) * .5f;
            float radiusZ = (Span * Math.Abs(front.X) + Length * Math.Abs(front.Z)) * .5f;
            int minX = (int)Math.Floor(x - radiusX), maxX = (int)Math.Floor(x + radiusX);
            int minZ = (int)Math.Floor(z - radiusZ), maxZ = (int)Math.Floor(z + radiusZ);
            return new BuildingLot(minX, maxZ, new BuildingFootprint(maxX - minX + 1, maxZ - minZ + 1), 0);
        }
    }

    [Serializable]
    internal struct SavedRoadsideStation
    {
        public int index;
        public RoadsideStation pose;
    }

    public sealed partial class CitySimulation
    {
        internal const int PlacementFacingSchemaVersion = PopulationSchemaVersion + 1;
        private readonly SortedSet<int> _frontageAnchors = new SortedSet<int>();

        internal static bool HasManualFacing(CityCell cell) =>
            cell.LotWidth == 1 && cell.LotDepth == 1;

        internal static bool CanStoreManualFacing(CellType type, BuildingModel model) =>
            (type is CellType.PowerPlant or CellType.School or CellType.CivicService || IsZoneBuildingType(type)) &&
            model != BuildingModel.Default && BuildingCatalog.Get(model).Type == type &&
            !BuildingCatalog.NeedsShore(model) && model != BuildingModel.RailStation &&
            !IsFarm(model);

        internal LotIssue QuoteManualPlacement(int x, int z, CellType type, BuildingModel model, int desiredTurns,
            out BuildingLot lot, out int cost, out int facings)
        {
            var size = BuildingCatalog.Footprint(model);
            facings = 0;
            if (size.IsMultiTile)
            {
                LotIssue issue = QuoteBuildingLot(x, z, type, model, size, out lot, out cost);
                if (issue is not (LotIssue.None or LotIssue.Funds)) return issue;
                for (int turn = 0; turn < BuildingFronts.Length; turn++)
                {
                    var candidate = new BuildingLot(x, z, size, turn);
                    bool valid = IsMarinePort(model)
                        ? QuoteMarinePort(x, z, model, size, out candidate, cost, turn) is LotIssue.None or LotIssue.Funds
                        : model == BuildingModel.LargeWaterPump
                            ? QuoteLargeWaterPump(x, z, size, out candidate, cost, turn) is LotIssue.None or LotIssue.Funds
                            : CheckLotGround(candidate, true) == LotIssue.None &&
                                FirstLotRoad(candidate, BuildingFronts[turn], vehicleRoad: IsFarmFreightBuilding(model)) >= 0;
                    if (!valid) continue;
                    facings |= 1 << turn;
                    if (turn == desiredTurns) lot = candidate;
                }
                return issue;
            }

            int facing = IsInBounds(x, z) ? FindAdjacentBuildingFacing(x, z) : -1;
            int turns = facing < 0 ? 0 : facing;
            if (model == BuildingModel.Harbor && TryHarborFacing(x, z, out int towardWater, out _, out _))
                turns = towardWater;
            if (CanStoreManualFacing(type, model))
            {
                if ((IsTransitStop(model) || IsZoneBuildingType(type)) && IsInBounds(x, z))
                {
                    RoadConnections access = IsTransitStop(model) ? Roads.GetAccess(x, z) : Roads.GetFrontageAccess(x, z);
                    for (int turn = 0; turn < BuildingFronts.Length; turn++)
                        if ((access & BuildingFronts[turn]) != 0) facings |= 1 << turn;
                    if (facings != 0 && (facings & (1 << turns)) == 0)
                        while ((facings & (1 << turns)) == 0) turns = (turns + 1) & 3;
                }
                else facings = 15;
                if ((uint)desiredTurns < 4 && (facings & (1 << desiredTurns)) != 0) turns = desiredTurns;
            }
            lot = model == BuildingModel.RailStation ? ThroughStationPlacementLot(x, z, turns) :
                new BuildingLot(x, z, size, turns);
            cost = 0;
            if (!IsInBounds(x, z)) return LotIssue.OutsideMap;
            if (!WorldTerrain.IsLand(x, z)) return LotIssue.Water;
            if (_cells[x, z].Type != CellType.Empty || !CanBuildUnderHighway(x, z, type, model))
                return LotIssue.Occupied;
            if (!IsBuildable(x, z, type)) return LotIssue.Slope;
            if (IsZoneBuildingType(type) && !HasZoneRoadAccess(x, z)) return LotIssue.Road;
            if (model == BuildingModel.RailStation)
            {
                if (!TryQuoteThroughRailStation(x, z, out var front)) return LotIssue.Disconnected;
                for (int turn = 0; turn < BuildingFronts.Length; turn++)
                    if (TryQuoteThroughRailStation(x, z, out _, BuildingFronts[turn])) facings |= 1 << turn;
                if ((uint)desiredTurns < 4 && (facings & (1 << desiredTurns)) != 0) front = BuildingFronts[desiredTurns];
                lot = ThroughStationPlacementLot(x, z, Array.IndexOf(BuildingFronts, front));
                cost = RailStationCost;
            }
            else if (!TryQuoteCell(x, z, type, model, out cost, out _))
                return BuildingCatalog.NeedsShore(model) ? LotIssue.Water :
                    IsTransitStop(model) ? LotIssue.Road : LotIssue.Unavailable;
            return Money < cost || IsBankrupt ? LotIssue.Funds : LotIssue.None;
        }

        internal static RoadConnections ThroughStationFront(int turns) => BuildingFronts[turns];

        private static BuildingLot ThroughStationPlacementLot(int x, int z, int turns)
        {
            RoadConnections front = ThroughStationFront(turns);
            var (ax, az) = RailStationTile(x, z, front, 0);
            var (bx, bz) = RailStationTile(x, z, front, 5);
            int left = Math.Min(ax, bx), right = Math.Max(ax, bx);
            int bottom = Math.Min(az, bz), top = Math.Max(az, bz);
            return new BuildingLot(turns is 1 or 2 ? right : left, turns is 0 or 1 ? top : bottom,
                new BuildingFootprint(3, 2), turns);
        }

        internal bool TryPlaceManualBuilding(int x, int z, CellType type, BuildingModel model, int turns, bool freight,
            byte style = 0)
        {
            if (QuoteManualPlacement(x, z, type, model, turns, out var lot, out _, out _) != LotIssue.None) return false;
            if (IsZoneBuildingType(type) &&
                BuildingStyleCatalog.NormalizeStyle(new CityCell { Type = type, Model = model }, style) != style) return false;
            var size = BuildingCatalog.Footprint(model);
            if (model == BuildingModel.RailStation) return TryBuildThroughRailStation(x, z, freight, ThroughStationFront(lot.QuarterTurns));
            var changed = new List<(int X, int Z, CityCell Cell)>();
            int before = Money;
            bool built = size.IsMultiTile
                ? TryBuildLot(x, z, type, model, size, changed, style, facing: lot.QuarterTurns)
                : TrySetCell(x, z, type, model, changed, style: style, placementFacing: CanStoreManualFacing(type, model)
                    ? (byte)(lot.QuarterTurns + 1) : (byte)0);
            if (!built) return false;
            PushUndo(changed, before - Money);
            return true;
        }

        internal LotIssue QuoteRoadsideStation(RoadPoint pointer, out RoadsideStation pose, out BuildingLot lot, out int cost)
        {
            pose = default;
            lot = default;
            const BuildingModel model = BuildingModel.FireStationSmall;
            cost = BuildingCatalog.Get(model).Cost;
            if (BuildingCatalog.UnlockPopulation(model) > PeakPopulation) return LotIssue.Locked;
            if (!RoadCurves.TryProjectStreet(pointer, 2.4f, out var road, out var tangent, out int roadCell))
                return LotIssue.Road;

            RoadPoint front = tangent.Right;
            if (RoadPoint.Dot(front, road - pointer) < 0f) front = front * -1f;
            var issue = LotIssue.Occupied;
            // Reserve the cells touched by the rotated lot for the existing grid-based tools.
            // Move the station back enough to clear those cells while keeping its frontage.
            for (byte step = 0; step <= RoadsideStation.MaxSetbackSteps; step++)
            {
                var candidate = new RoadsideStation { angle = (float)Math.Atan2(front.X, front.Z),
                    roadPlusOne = roadCell + 1, setbackSteps = step };
                RoadPoint center = road - front * candidate.Setback;
                candidate.x = center.X;
                candidate.z = center.Z;
                var bounds = candidate.Lot();
                if (!pose.Exists) { pose = candidate; lot = bounds; }
                issue = CheckLotGround(bounds, true);
                if (issue != LotIssue.None)
                {
                    if (issue != LotIssue.Occupied || !OnlyStreetsOverlap(bounds)) break;
                    continue;
                }
                pose = candidate;
                lot = bounds;
                return IsBankrupt || cost > Money ? LotIssue.Funds : LotIssue.None;
            }
            return issue;

            bool OnlyStreetsOverlap(BuildingLot bounds)
            {
                bool containsStreet = false;
                for (int x = bounds.MinX; x <= bounds.MaxX; x++)
                for (int z = bounds.MinZ; z <= bounds.MaxZ; z++)
                {
                    CityCell cell = _cells[x, z];
                    if (cell.Type == CellType.Empty) continue;
                    if (cell.Type != CellType.Road || cell.RoadType != RoadType.Street || SegmentAt(x, z) == 0)
                        return false;
                    containsStreet = true;
                }
                return containsStreet;
            }
        }

        internal bool TryPlaceRoadsideStation(RoadPoint pointer)
        {
            if (QuoteRoadsideStation(pointer, out var pose, out var lot, out int cost) != LotIssue.None) return false;
            const BuildingModel model = BuildingModel.FireStationSmall;
            var cell = MakeBuildingCell(CellType.CivicService, model, BuildingCatalog.Get(model).Height);
            cell.LotWidth = (byte)lot.Width;
            cell.LotDepth = (byte)lot.Depth;
            cell.Roadside = pose;
            var changed = new List<(int X, int Z, CityCell Cell)>();
            Money -= cost;
            SetBuildingLot(lot.MinX, lot.MaxZ, cell, lot, changed);
            PushUndo(changed, cost);
            return true;
        }

        internal static bool UsesRoadFrontage(CellType type, BuildingModel model) =>
            CanStoreManualFacing(type, model) && !IsTransitStop(model) && !IsMarinePort(model) &&
            !IsTransportLot(model) && !IsFarmFreightBuilding(model) && model != BuildingModel.LargeWaterPump;

        internal LotIssue QuoteFrontageBuilding(RoadPoint pointer, CellType type, BuildingModel model, RoadPoint preferredFacing,
            out RoadsideStation pose, out RoadsideStation alternate, out int cost)
        {
            pose = alternate = default;
            var option = BuildingCatalog.Get(model);
            cost = option.Cost;
            if (!UsesRoadFrontage(type, model) || IsLandmarkBuilt(model)) return LotIssue.Unavailable;
            if (BuildingCatalog.UnlockPopulation(model) > PeakPopulation) return LotIssue.Locked;
            var size = BuildingCatalog.Footprint(model);
            LotIssue issue = FindFrontage(pointer, size, default, out pose, out _, type, model);
            if (pose.Exists && FindFrontage(pointer, size, pose.Facing, out var other, out _, type, model) == LotIssue.None)
            {
                if (issue != LotIssue.None)
                {
                    pose = other;
                    issue = LotIssue.None;
                }
                else
                {
                    alternate = other;
                    if (RoadPoint.Dot(preferredFacing, alternate.Facing) > RoadPoint.Dot(preferredFacing, pose.Facing))
                        (pose, alternate) = (alternate, pose);
                }
            }
            return issue == LotIssue.None && (IsBankrupt || cost > Money) ? LotIssue.Funds : issue;
        }

        private LotIssue FindFrontage(RoadPoint pointer, BuildingFootprint size, RoadPoint excludeFacing,
            out RoadsideStation pose, out BuildingLot lot, CellType buildingType, BuildingModel model = BuildingModel.Default)
        {
            pose = default;
            lot = default;
            if (!IsInBounds((int)Math.Floor(pointer.X), (int)Math.Floor(pointer.Z))) return LotIssue.OutsideMap;
            if (!RoadCurves.TryProjectFrontage(pointer, size.Depth * .5f + 2.35f, excludeFacing,
                out var road, out var front, out int roadCell)) return LotIssue.Road;
            int rx = roadCell / GridSize, rz = roadCell % GridSize;
            RoadType type = _cells[rx, rz].RoadType;
            float edge = type == RoadType.Avenue ?
                (Roads.GetAvenueMedian(rx, rz) != RoadConnections.None || RoadCurves.TryGetWideAvenue(rx, rz, out _) ? .98f : .5f) :
                type == RoadType.Pedestrian ? .30f : .445f;
            var candidate = new RoadsideStation { angle = (float)Math.Atan2(front.X, front.Z),
                roadPlusOne = roadCell + 1, width = (byte)size.Width, depth = (byte)size.Depth, roadEdge = edge };
            LotIssue issue = LotIssue.Occupied;
            for (byte step = 0; step <= RoadsideStation.MaxSetbackSteps; step++)
            {
                candidate.setbackSteps = step;
                RoadPoint center = road - front * candidate.Setback;
                candidate.x = center.X;
                candidate.z = center.Z;
                var bounds = candidate.Lot();
                if (!pose.Exists) { pose = candidate; lot = bounds; }
                issue = CheckLotGround(bounds, false);
                if (issue != LotIssue.None) break;
                issue = CheckFrontageOccupation(candidate, bounds, buildingType, model, out bool roadOnly);
                if (issue == LotIssue.None)
                {
                    int anchor = FindFrontageAnchor(candidate, bounds);
                    if (anchor < 0) return LotIssue.Occupied;
                    candidate.anchorPlusOne = anchor + 1;
                    pose = candidate;
                    lot = bounds;
                    break;
                }
                if (!roadOnly) break;
            }
            return issue;
        }

        private int FindFrontageAnchor(RoadsideStation pose, BuildingLot lot)
        {
            int best = -1;
            float distance = float.PositiveInfinity;
            for (int x = lot.MinX; x <= lot.MaxX; x++)
            for (int z = lot.MinZ; z <= lot.MaxZ; z++)
            {
                if (_cells[x, z].Type != CellType.Empty || !pose.OverlapsCell(x, z)) continue;
                float next = (new RoadPoint(x + .5f, z + .5f) - pose.Center).LengthSquared;
                if (next >= distance) continue;
                distance = next;
                best = CellIndex(x, z);
            }
            return best;
        }

        private LotIssue CheckFrontageOccupation(RoadsideStation pose, BuildingLot lot, CellType type, BuildingModel model,
            out bool roadOnly)
        {
            roadOnly = false;
            // Anchor cells are an index. The oriented parcels, including ones that share cells, own the geometry.
            const int search = MaxZoneBrushDepth + 2;
            if (_frontageAnchors.Count != 0)
            {
                for (int x = Math.Max(0, lot.MinX - search); x <= Math.Min(GridSize - 1, lot.MaxX + search); x++)
                for (int z = Math.Max(0, lot.MinZ - search); z <= Math.Min(GridSize - 1, lot.MaxZ + search); z++)
                {
                    var other = _cells[x, z].Roadside;
                    if (other.HasFrontage && other.anchorPlusOne != pose.anchorPlusOne && pose.Overlaps(other))
                        return LotIssue.Occupied;
                }
            }

            bool road = false;
            for (int x = lot.MinX; x <= lot.MaxX; x++)
            for (int z = lot.MinZ; z <= lot.MaxZ; z++)
            {
                if (!pose.OverlapsCell(x, z)) continue;
                CityCell cell = _cells[x, z];
                if (!CanBuildUnderHighway(x, z, type, model)) return LotIssue.Occupied;
                if (cell.Type == CellType.Empty || cell.Roadside.HasFrontage ||
                    cell.IsBuildingPart && _cells[cell.LotAnchor / GridSize, cell.LotAnchor % GridSize].Roadside.HasFrontage)
                    continue;
                if (cell.Type == CellType.Sidewalk) road = true;
                else if (!RoadCurveGeometry.HasFrontage(cell)) return LotIssue.Occupied;
            }
            for (int x = Math.Max(0, lot.MinX - 1); x <= Math.Min(GridSize - 1, lot.MaxX + 1); x++)
            for (int z = Math.Max(0, lot.MinZ - 1); z <= Math.Min(GridSize - 1, lot.MaxZ + 1); z++)
                if (RoadCurveGeometry.HasFrontage(_cells[x, z]) && RoadCurves.FrontageSurfaceOverlaps(pose, x, z))
                    road = true;
            roadOnly = road;
            return road ? LotIssue.Occupied : LotIssue.None;
        }

        internal bool TryPlaceFrontageBuilding(RoadPoint pointer, CellType type, BuildingModel model,
            RoadPoint preferredFacing, byte style)
        {
            if (QuoteFrontageBuilding(pointer, type, model, preferredFacing, out var pose, out _, out int cost)
                != LotIssue.None) return false;
            var cell = MakeBuildingCell(type, model, BuildingCatalog.Get(model).Height);
            cell.Style = style;
            if (BuildingStyleCatalog.NormalizeStyle(cell, style) != style) return false;
            var changed = new List<(int X, int Z, CityCell Cell)>();
            PlaceFrontageLot(pose, cell, changed);
            Money -= cost;
            PushUndo(changed, cost);
            return true;
        }

        private void PlaceFrontageLot(RoadsideStation pose, CityCell cell, List<(int X, int Z, CityCell Cell)> changed)
        {
            BuildingLot lot = pose.Lot();
            cell.Roadside = pose;
            cell.LotWidth = pose.width;
            cell.LotDepth = pose.depth;
            cell.LotTurns = (byte)pose.QuarterTurns;
            int index = pose.anchorPlusOne - 1;
            SetBuildingLot(index / GridSize, index % GridSize, cell, lot, changed);
        }

        private static bool ReadRoadsideStations(CitySnapshot snapshot, out Dictionary<int, RoadsideStation> stations)
        {
            stations = null;
            if (snapshot.schemaVersion < RoadsideStationSchemaVersion || snapshot.roadsideStations == null) return true;
            stations = new Dictionary<int, RoadsideStation>(snapshot.roadsideStations.Length);
            int previous = -1;
            foreach (var entry in snapshot.roadsideStations)
            {
                var pose = entry.pose;
                if (entry.index <= previous || entry.index >= GridSize * GridSize ||
                    pose.roadPlusOne < 1 || pose.roadPlusOne > GridSize * GridSize ||
                    pose.setbackSteps > RoadsideStation.MaxSetbackSteps ||
                    !(pose.x >= 0f && pose.x < GridSize && pose.z >= 0f && pose.z < GridSize &&
                        Math.Abs(pose.angle) <= (float)Math.PI) ||
                    (pose.HasFrontage ? snapshot.schemaVersion < RoadFrontageSchemaVersion ||
                        pose.width > MaxZoneBrushDepth || pose.depth < 1 || pose.depth > MaxZoneBrushDepth ||
                        !(pose.roadEdge >= .25f && pose.roadEdge <= 1f) || pose.anchorPlusOne != entry.index + 1 :
                        pose.depth != 0 || pose.roadEdge != 0f || pose.anchorPlusOne != 0))
                    return false;
                previous = entry.index;
                stations.Add(entry.index, pose);
            }
            return true;
        }

        private static bool ValidSavedRoadside(CityCell cell, int x, int z)
        {
            var pose = cell.Roadside;
            var lot = pose.Lot();
            if (!pose.HasFrontage)
                return lot.MinX == x && lot.MaxZ == z && cell.Model == BuildingModel.FireStationSmall && cell.LotTurns == 0 &&
                    lot.Width == cell.LotWidth && lot.Depth == cell.LotDepth;
            if (!pose.OverlapsCell(x, z) || cell.LotWidth != pose.width || cell.LotDepth != pose.depth ||
                cell.LotTurns != pose.QuarterTurns)
                return false;
            if (cell.IsPlannedZone) return IsZoneBuildingType(cell.Type) && cell.Model == BuildingModel.Default;
            var size = BuildingCatalog.Footprint(cell.Model);
            return UsesRoadFrontage(cell.Type, cell.Model) && pose.width == size.Width && pose.depth == size.Depth;
        }

        private bool RestoreFrontageClaims()
        {
            foreach (int index in _frontageAnchors)
            {
                int x = index / GridSize, z = index % GridSize;
                CityCell cell = _cells[x, z];
                var lot = cell.Roadside.Lot();
                if (CheckFrontageOccupation(cell.Roadside, lot, cell.Type, cell.Model, out _) != LotIssue.None) return false;
                SetBuildingLot(x, z, cell, lot, null);
            }
            return true;
        }
    }
}
