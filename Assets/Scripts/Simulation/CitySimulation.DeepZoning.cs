using System;
using System.Collections.Generic;

namespace XCity
{
    internal readonly struct ZonedPlot
    {
        internal readonly int X, Z;
        internal readonly BuildingLot Lot;
        internal readonly Density Density;

        internal ZonedPlot(int x, int z, BuildingLot lot, Density density)
        {
            X = x;
            Z = z;
            Lot = lot;
            Density = density;
        }
    }

    public sealed partial class CitySimulation
    {
        private const int DeepZoningSchemaVersion = 34;
        internal const int MaxZoneBrushSide = 16;
        internal const int MaxZoneBrushDepth = 4;
        internal const int ZoneConstructionDuration = 3;

        internal int PlanDeepZone(int startX, int startZ, int endX, int endZ, CellType type, int depth,
            List<ZonedPlot> plan)
        {
            plan.Clear();
            if (!IsZoneBuildingType(type) || !IsInBounds(startX, startZ) || !IsInBounds(endX, endZ) ||
                depth < 1 || depth > MaxZoneBrushDepth) return 0;
            int minX = Math.Min(startX, endX), minZ = Math.Min(startZ, endZ);
            int maxX = Math.Max(startX, endX), maxZ = Math.Max(startZ, endZ);
            int width = maxX - minX + 1, length = maxZ - minZ + 1;
            if (width > MaxZoneBrushSide || length > MaxZoneBrushSide) return 0;

            Span<bool> available = stackalloc bool[width * length];
            for (int x = minX; x <= maxX; x++)
            for (int z = minZ; z <= maxZ; z++)
                available[(x - minX) * length + z - minZ] = IsOpenZoneTile(x, z);

            int tiles = 0;
            // Reserve the largest plots first. Every plot starts at a painted road frontage.
            for (int size = depth; size >= 1; size--)
            {
                var footprint = new BuildingFootprint(size, size);
                for (int x = minX; x <= maxX; x++)
                for (int z = minZ; z <= maxZ; z++)
                {
                    if (!available[(x - minX) * length + z - minZ]) continue;
                    RoadConnections access = Roads.GetFrontageAccess(x, z);
                    for (int turns = 0; turns < BuildingFronts.Length; turns++)
                    {
                        if ((access & BuildingFronts[turns]) == 0) continue;
                        var lot = new BuildingLot(x, z, footprint, turns);
                        if (lot.MinX < minX || lot.MaxX > maxX || lot.MinZ < minZ || lot.MaxZ > maxZ) continue;
                        bool fits = true;
                        for (int tx = lot.MinX; tx <= lot.MaxX && fits; tx++)
                        for (int tz = lot.MinZ; tz <= lot.MaxZ && fits; tz++)
                            fits = available[(tx - minX) * length + tz - minZ];
                        if (!fits || CheckLotGround(lot, false) != LotIssue.None) continue;

                        for (int tx = lot.MinX; tx <= lot.MaxX; tx++)
                        for (int tz = lot.MinZ; tz <= lot.MaxZ; tz++)
                            available[(tx - minX) * length + tz - minZ] = false;
                        plan.Add(new ZonedPlot(x, z, lot, PlotDensity(type, size, x, z)));
                        tiles += size * size;
                        break;
                    }
                }
            }
            return tiles * ZoneCost;
        }

        private Density PlotDensity(CellType type, int size, int x, int z)
        {
            if (size == 1) return Density.Low;
            int first = (int)(ZoneLotHash(0, x, z, Map.Seed) % 3);
            for (int offset = 0; offset < 3; offset++)
            {
                var density = (Density)((first + offset) % 3);
                if (IsZoneLotSize(type, density, size)) return density;
            }
            return Density.Low;
        }

        internal bool TryPaintDeepZone(int startX, int startZ, int endX, int endZ, CellType type, int depth,
            List<ZonedPlot> plan)
        {
            if (IsBankrupt) return false;
            int cost = PlanDeepZone(startX, startZ, endX, endZ, type, depth, plan);
            return CommitPlannedZone(type, plan, cost);
        }

        private bool CommitPlannedZone(CellType type, List<ZonedPlot> plan, int cost)
        {
            if (cost == 0 || cost > Money) return false;
            var changed = new List<(int X, int Z, CityCell Cell)>(cost / ZoneCost);
            foreach (ZonedPlot plot in plan)
            {
                BuildingLot lot = plot.Lot;
                var cell = new CityCell { Type = type, PlannedZoneDensity = (byte)((int)plot.Density + 1) };
                if (lot.Width > 1 || lot.Depth > 1)
                {
                    bool rotated = (lot.QuarterTurns & 1) != 0;
                    cell.LotWidth = (byte)(rotated ? lot.Depth : lot.Width);
                    cell.LotDepth = (byte)(rotated ? lot.Width : lot.Depth);
                    cell.LotTurns = (byte)lot.QuarterTurns;
                    if (type == CellType.Industrial)
                        cell.Style = PickIndustrialLotStyle(plot.X, plot.Z, cell.LotWidth);
                }
                SetBuildingLot(plot.X, plot.Z, cell, lot, changed);
            }
            Money -= cost;
            PushUndo(changed, cost);
            return true;
        }

        private static bool IsValidPlannedZone(CityCell cell, int version)
        {
            if (!cell.IsPlannedZone) return cell.ZoneConstruction == 0;
            return version >= DeepZoningSchemaVersion && IsZoneBuildingType(cell.Type) &&
                cell.Model == BuildingModel.Default && cell.PlannedZoneDensity <= (int)Density.High + 1 &&
                cell.ZoneConstruction <= ZoneConstructionDuration && (cell.Level == 0 || cell.ZoneConstruction == 0) &&
                (cell.HasBuildingLot ? cell.Level == 0 || cell.Level == ZoneMaxLevel(cell.Type, ZoneLotDensity(cell)) :
                    cell.PlannedZoneDensity == 1 ||
                    version >= ResidentialBrushSchemaVersion && cell.Type == CellType.Residential &&
                    (cell.Level == 0 || cell.Level >= ZoneMaxLevel(cell.Type, ZoneLotDensity(cell))));
        }

        internal static CityCell PlannedZoneTarget(CityCell cell) => ZoneLotModel(cell.Type, ZoneLotDensity(cell));

        private ZoneStatus AdvancePlannedZone(int index, int x, int z, ref CityCell cell, ZoneStatus status)
        {
            if (status == ZoneStatus.WaitingForDevelopment)
            {
                float chance = DevelopmentChance(cell, IncentiveDemandBonus(x, z, cell.Type));
                // Keep zone applications out of the random stream used by existing one-tile growth.
                if ((ZoneLotHash(TickCount, x, z, Map.Seed) >> 8) * (1f / 16777216f) >= chance) return status;
                cell.ZoneConstruction = 1;
                CellChanged?.Invoke(x, z);
                return ZoneStatus.UnderConstruction;
            }
            if (status != ZoneStatus.UnderConstruction) return status;
            if (cell.ZoneConstruction < ZoneConstructionDuration)
            {
                cell.ZoneConstruction++;
                CellChanged?.Invoke(x, z);
                return status;
            }

            CityCell target = PlannedZoneTarget(cell);
            cell.Level = target.Level;
            cell.Height = target.Height;
            cell.ZoneConstruction = 0;
            if (cell.Type == CellType.Residential)
            {
                SetResidentCount(ref cell, 0);
                _housingReportTick = -1;
                _coverageChangedByGrowth = true;
                _peopleDirty = true;
            }
            TrackGarbageDemand(index, cell);
            InvalidateTraffic();
            CellChanged?.Invoke(x, z);
            return ZoneStatus.Developed;
        }
    }
}
