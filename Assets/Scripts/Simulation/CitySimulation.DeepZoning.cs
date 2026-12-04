using System;
using System.Collections.Generic;

namespace XCity
{
    internal readonly struct ZonedPlot
    {
        internal readonly int X, Z;
        internal readonly BuildingLot Lot;
        internal readonly Density Density;
        internal readonly RoadsideStation Frontage;

        internal ZonedPlot(int x, int z, BuildingLot lot, Density density, RoadsideStation frontage = default)
        {
            X = x;
            Z = z;
            Lot = lot;
            Density = density;
            Frontage = frontage;
        }
    }

    public sealed partial class CitySimulation
    {
        private const int DeepZoningSchemaVersion = 34;
        internal const int MaxZoneBrushSide = 16;
        internal const int MaxZoneBrushDepth = 4;
        internal const int ZoneConstructionDuration = BuildingRules.ZoneConstructionDuration;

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

        internal int PlanFrontageZone(int startX, int startZ, int endX, int endZ, CellType type, int depth,
            Density? density, List<ZonedPlot> plan, Dictionary<int, ResidentialBrushIssue> issues = null,
            bool checkBudget = true)
        {
            plan.Clear();
            issues?.Clear();
            if (!IsZoneBuildingType(type) || !IsInBounds(startX, startZ) || !IsInBounds(endX, endZ) ||
                depth < 1 || depth > MaxZoneBrushDepth) return 0;
            int left = Math.Min(startX, endX), right = Math.Max(startX, endX);
            int bottom = Math.Min(startZ, endZ), top = Math.Max(startZ, endZ);
            if (right - left >= MaxZoneBrushSide || top - bottom >= MaxZoneBrushSide) return 0;

            int cost = 0;
            for (int size = Math.Min(depth, Math.Min(right - left + 2, top - bottom + 2)); size > 0; size--)
            {
                var dimensions = new BuildingFootprint(size, size);
                int price = size * size * ZoneCost;
                for (int x = left; x <= right; x++)
                for (int z = bottom; z <= top; z++)
                {
                    if (!IsOpenZoneTile(x, z)) continue;
                    var pointer = new RoadPoint(x + .5f, z + .5f);
                    var issue = FindFrontage(pointer, dimensions, default, out var pose, out var bounds, type);
                    Density selected = Density.Low;
                    if (issue == LotIssue.None)
                    {
                        // A candidate has to cover the painted point and be served from the road.
                        RoadPoint offset = pointer - pose.Center;
                        float reach = pose.Length * .5f + .48f;
                        if (Math.Abs(RoadPoint.Dot(offset, pose.Facing)) > reach ||
                            Math.Abs(RoadPoint.Dot(offset, pose.Facing.Right)) > reach ||
                            pose.x < left || pose.x >= right + 1 || pose.z < bottom || pose.z >= top + 1 ||
                            size > 1 && (bounds.MinX < left || bounds.MaxX > right ||
                                bounds.MinZ < bottom || bounds.MaxZ > top) ||
                            Used(pose))
                            issue = LotIssue.Leftover;
                        else if (type == CellType.Residential)
                            issue = ChooseResidentialDensity(size, size, density, (pose.anchorPlusOne - 1) / GridSize,
                                (pose.anchorPlusOne - 1) % GridSize, out selected);
                        else if (density.HasValue && size > 1 && !IsZoneLotSize(type, density.Value, size))
                            issue = LotIssue.Density;
                        else selected = size > 1 && density.HasValue ? density.Value : PlotDensity(type, size, bounds.MinX, bounds.MaxZ);
                    }
                    if (issue == LotIssue.None && checkBudget && (IsBankrupt || price > Money - cost))
                        issue = LotIssue.Funds;
                    if (issue != LotIssue.None)
                    {
                        if (size == 1 && issues != null) issues[CellIndex(x, z)] = new ResidentialBrushIssue(issue);
                        continue;
                    }
                    plan.Add(new ZonedPlot((pose.anchorPlusOne - 1) / GridSize, (pose.anchorPlusOne - 1) % GridSize, bounds, selected, pose));
                    cost += price;
                }
            }
            return cost;

            bool Used(RoadsideStation pose)
            {
                foreach (var plot in plan)
                    if (plot.Frontage.anchorPlusOne == pose.anchorPlusOne || pose.Overlaps(plot.Frontage))
                        return true;
                return false;
            }
        }

        internal bool TryPaintFrontageZone(int startX, int startZ, int endX, int endZ, CellType type, int depth,
            Density? density, List<ZonedPlot> plan, Dictionary<int, ResidentialBrushIssue> issues, byte style = 0) =>
            CommitPlannedZone(type, plan, PlanFrontageZone(startX, startZ, endX, endZ, type, depth, density, plan, issues), style);

        private bool CommitPlannedZone(CellType type, List<ZonedPlot> plan, int cost, byte style = 0)
        {
            if (cost == 0 || cost > Money) return false;
            var changed = new List<(int X, int Z, CityCell Cell)>(cost / ZoneCost);
            foreach (ZonedPlot plot in plan)
            {
                BuildingLot lot = plot.Lot;
                var cell = new CityCell { Type = type, PlannedZoneDensity = (byte)((int)plot.Density + 1) };
                if (plot.Frontage.Exists)
                {
                    cell.LotWidth = plot.Frontage.width;
                    cell.LotDepth = plot.Frontage.depth;
                    cell.Style = BuildingStyleCatalog.NormalizeStyle(cell, style);
                    if (cell.Style == 0 && type == CellType.Industrial && plot.Frontage.width > 1)
                        cell.Style = PickIndustrialLotStyle(plot.X, plot.Z, plot.Frontage.width);
                    PlaceFrontageLot(plot.Frontage, cell, changed);
                    continue;
                }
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
