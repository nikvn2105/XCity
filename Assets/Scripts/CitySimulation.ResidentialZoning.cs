using System;
using System.Collections.Generic;

namespace XCity
{
    internal readonly struct ResidentialBrushIssue : IEquatable<ResidentialBrushIssue>
    {
        internal readonly LotIssue Reason;
        internal readonly int Width, Depth;

        internal ResidentialBrushIssue(LotIssue reason, int width = 0, int depth = 0)
        {
            Reason = reason;
            Width = width;
            Depth = depth;
        }

        public bool Equals(ResidentialBrushIssue other) =>
            Reason == other.Reason && Width == other.Width && Depth == other.Depth;

        public override bool Equals(object obj) => obj is ResidentialBrushIssue other && Equals(other);
        public override int GetHashCode() => ((int)Reason * 31 + Width) * 31 + Depth;
    }

    public sealed partial class CitySimulation
    {
        internal const int ResidentialBrushSchemaVersion = 50;

        internal int PlanResidentialZone(int startX, int startZ, int endX, int endZ, Density? requestedDensity,
            List<ZonedPlot> plan, Dictionary<int, ResidentialBrushIssue> issues)
        {
            plan.Clear();
            issues.Clear();
            if (!IsInBounds(startX, startZ) || !IsInBounds(endX, endZ)) return 0;
            int minX = Math.Min(startX, endX), minZ = Math.Min(startZ, endZ);
            int maxX = Math.Max(startX, endX), maxZ = Math.Max(startZ, endZ);
            int width = maxX - minX + 1, depth = maxZ - minZ + 1;
            if (width > MaxZoneBrushSide || depth > MaxZoneBrushSide) return 0;

            // Local space keeps the planner small regardless of map size.
            var available = new bool[width * depth];
            bool hasPaintedFrontage = false;
            for (int x = minX; x <= maxX; x++)
            for (int z = minZ; z <= maxZ; z++)
            {
                LotIssue reason = ZoneGroundIssue(x, z);
                if (reason == LotIssue.None && ResidentialBuildDistance(x, z, checkPlotSlope: false) == 0)
                    reason = LotIssue.Road;
                if (reason == LotIssue.None)
                {
                    available[BrushIndex(x, z)] = true;
                    hasPaintedFrontage |= HasZoneRoadAccess(x, z);
                }
                else
                    issues[CellIndex(x, z)] = new ResidentialBrushIssue(reason);
            }

            RoadConnections stripSides = width == 1 && depth == 1 ? RoadConnections.All :
                width == 1 ? RoadConnections.East | RoadConnections.West :
                depth == 1 ? RoadConnections.North | RoadConnections.South : RoadConnections.None;
            int cost = 0;
            if (stripSides != RoadConnections.None)
                ReservePlots(1, 1, stripSides);
            for (int size = Math.Min(MaxZoneBrushDepth, Math.Min(width, depth)); size >= 2; size--)
                ReservePlots(size, size, RoadConnections.All);
            ReservePlots(1, 2, RoadConnections.All);

            for (int x = minX; x <= maxX; x++)
            for (int z = minZ; z <= maxZ; z++)
                if (available[BrushIndex(x, z)] && !issues.ContainsKey(CellIndex(x, z)))
                    issues.Add(CellIndex(x, z), new ResidentialBrushIssue(
                        hasPaintedFrontage ? LotIssue.Leftover : LotIssue.Road));
            return cost;

            int BrushIndex(int x, int z) => (x - minX) * depth + z - minZ;

            void ReservePlots(int lotWidth, int lotDepth, RoadConnections sides)
            {
                var footprint = new BuildingFootprint(lotWidth, lotDepth);
                int price = lotWidth * lotDepth * ZoneCost;
                for (int x = minX; x <= maxX; x++)
                for (int z = minZ; z <= maxZ; z++)
                {
                    if (!available[BrushIndex(x, z)]) continue;
                    for (int turns = 0; turns < BuildingFronts.Length; turns++)
                    {
                        RoadConnections side = BuildingFronts[turns];
                        if ((sides & side) == 0) continue;
                        var lot = new BuildingLot(x, z, footprint, turns);
                        if (lot.MinX < minX || lot.MaxX > maxX || lot.MinZ < minZ || lot.MaxZ > maxZ) continue;

                        bool fits = true;
                        for (int tx = lot.MinX; tx <= lot.MaxX && fits; tx++)
                        for (int tz = lot.MinZ; tz <= lot.MaxZ && fits; tz++)
                            fits = available[BrushIndex(tx, tz)];
                        if (!fits || FirstLotRoad(lot, side) < 0) continue;

                        LotIssue reason = CheckLotGround(lot, false);
                        Density density = Density.Low;
                        if (reason == LotIssue.None)
                            reason = ChooseResidentialDensity(lotWidth, lotDepth, requestedDensity, x, z, out density);
                        if (reason == LotIssue.None && (IsBankrupt || price > Money - cost)) reason = LotIssue.Funds;

                        for (int tx = lot.MinX; tx <= lot.MaxX; tx++)
                        for (int tz = lot.MinZ; tz <= lot.MaxZ; tz++)
                        {
                            int index = CellIndex(tx, tz);
                            if (reason == LotIssue.None)
                            {
                                available[BrushIndex(tx, tz)] = false;
                                issues.Remove(index);
                            }
                            else
                            {
                                int issueWidth = reason == LotIssue.Locked || reason == LotIssue.Density ? lotWidth : 0;
                                int issueDepth = issueWidth > 0 ? lotDepth : 0;
                                if (!issues.TryGetValue(index, out var previous) ||
                                    previous.Reason == LotIssue.Density && reason != LotIssue.Density)
                                    issues[index] = new ResidentialBrushIssue(reason, issueWidth, issueDepth);
                            }
                        }
                        if (reason != LotIssue.None) continue;
                        plan.Add(new ZonedPlot(x, z, lot, density));
                        cost += price;
                        break;
                    }
                }
            }
        }

        internal int ResidentialBuildDistance(int x, int z, bool checkPlotSlope = true)
        {
            if (!IsOpenZoneTile(x, z)) return 0;
            if (HasZoneRoadAccess(x, z)) return 1;

            // An entrance anywhere on a lot's front edge can serve the full lot, including beside a bend.
            foreach (RoadConnections side in BuildingFronts)
            {
                var (dx, dz) = RoadGraph.Offset(side);
                for (int forward = 0; forward < MaxZoneBrushDepth; forward++)
                {
                    int frontX = x + dx * forward, frontZ = z + dz * forward;
                    if (!IsOpenZoneTile(frontX, frontZ)) break;
                    if ((Roads.GetFrontageAccess(frontX, frontZ) & side) != 0 && FitsSlope(frontX, frontZ))
                        return Math.Max(2, forward + 1);
                    for (int lateral = -1; lateral <= 1; lateral += 2)
                    for (int across = 1; across < MaxZoneBrushDepth; across++)
                    {
                        int tx = frontX + dz * lateral * across, tz = frontZ + dx * lateral * across;
                        bool open = true;
                        for (int row = 0; row <= forward && open; row++)
                            open = IsOpenZoneTile(tx - dx * row, tz - dz * row);
                        if (!open) break;
                        if ((Roads.GetFrontageAccess(tx, tz) & side) != 0 && FitsSlope(tx, tz))
                            return Math.Max(2, Math.Max(forward, across) + 1);
                    }
                }
            }
            return 0;

            bool FitsSlope(int farX, int farZ)
            {
                if (!checkPlotSlope) return true;
                var footprint = new BuildingFootprint(Math.Abs(x - farX) + 1, Math.Abs(z - farZ) + 1);
                var area = new BuildingLot(Math.Min(x, farX), Math.Max(z, farZ), footprint, 0);
                return CheckLotGround(area, false) == LotIssue.None;
            }
        }

        internal bool TryPaintResidentialZone(int startX, int startZ, int endX, int endZ, Density? density,
            List<ZonedPlot> plan, Dictionary<int, ResidentialBrushIssue> issues) =>
            CommitPlannedZone(CellType.Residential, plan,
                PlanResidentialZone(startX, startZ, endX, endZ, density, plan, issues));

        private static bool SupportsResidentialFootprint(int width, int depth, Density density) =>
            width == 1 ? depth == 1 || depth == 2 && density is Density.Low or Density.Medium :
                IsZoneLotSize(CellType.Residential, density, width);

        internal static BuildingModel ResidentialDensityModel(Density density) => density switch
        {
            Density.High => BuildingModel.Apartment,
            Density.Medium => BuildingModel.RowHouse,
            _ => BuildingModel.Villa
        };

        private LotIssue ChooseResidentialDensity(int width, int depth, Density? requested, int x, int z, out Density result)
        {
            result = Density.Low;
            int first = requested.HasValue ? (int)requested.Value :
                Math.Min((int)Density.High, (ResidentialDemand + (int)(ZoneLotHash(0, x, z, Map.Seed) % 33)) / 45);
            bool compatible = false;
            int count = requested.HasValue ? 1 : 3;
            for (int offset = 0; offset < count; offset++)
            {
                var density = (Density)((first + offset) % 3);
                if (!SupportsResidentialFootprint(width, depth, density)) continue;
                compatible = true;
                BuildingModel model = ResidentialDensityModel(density);
                if (PeakPopulation < BuildingCatalog.UnlockPopulation(model)) continue;
                result = density;
                return LotIssue.None;
            }
            return compatible ? LotIssue.Locked : LotIssue.Density;
        }
    }
}
