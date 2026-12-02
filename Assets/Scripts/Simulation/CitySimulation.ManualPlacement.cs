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

        internal const float HalfWidth = 3.7f / 8f;
        internal const int MaxSetbackSteps = 14;
        internal float Setback => .98f + .1f * setbackSteps;
        internal bool Exists => roadPlusOne != 0;
        internal RoadPoint Center => new RoadPoint(x, z);
        internal RoadPoint Facing => new RoadPoint((float)Math.Sin(angle), (float)Math.Cos(angle));

        internal BuildingLot Lot()
        {
            RoadPoint front = Facing;
            float radius = HalfWidth * (Math.Abs(front.X) + Math.Abs(front.Z));
            int minX = (int)Math.Floor(x - radius), maxX = (int)Math.Floor(x + radius);
            int minZ = (int)Math.Floor(z - radius), maxZ = (int)Math.Floor(z + radius);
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

        private bool RestoreRoadsideStations(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < RoadsideStationSchemaVersion || snapshot.roadsideStations == null) return true;
            int previous = -1;
            foreach (var entry in snapshot.roadsideStations)
            {
                var pose = entry.pose;
                if (entry.index <= previous || entry.index >= GridSize * GridSize ||
                    pose.roadPlusOne < 1 || pose.roadPlusOne > GridSize * GridSize ||
                    pose.setbackSteps > RoadsideStation.MaxSetbackSteps ||
                    !(pose.x >= 0f && pose.x < GridSize && pose.z >= 0f && pose.z < GridSize &&
                        Math.Abs(pose.angle) <= (float)Math.PI)) return false;
                previous = entry.index;
                int x = entry.index / GridSize, z = entry.index % GridSize;
                ref CityCell cell = ref _cells[x, z];
                if (cell.Type == CellType.Empty) continue; // A lot that no longer fits terrain was already dropped.
                var lot = pose.Lot();
                if (cell.Model != BuildingModel.FireStationSmall || cell.LotTurns != 0 ||
                    lot.MinX != x || lot.MaxZ != z || lot.Width != cell.LotWidth || lot.Depth != cell.LotDepth)
                    return false;
                cell.Roadside = pose;
            }
            return true;
        }
    }
}
