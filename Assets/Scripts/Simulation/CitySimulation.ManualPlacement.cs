using System;
using System.Collections.Generic;

namespace XCity
{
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
                                FirstLotRoad(candidate, BuildingFronts[turn], vehicleRoad: model == BuildingModel.FarmWarehouse) >= 0;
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
    }
}
