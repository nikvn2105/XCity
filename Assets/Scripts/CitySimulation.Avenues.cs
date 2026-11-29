using System;
using System.Collections.Generic;

namespace XCity
{
    public sealed partial class CitySimulation
    {
        private bool TryBuildWideAvenue(IEnumerable<(int X, int Z)> path)
        {
            var footprint = new HashSet<(int X, int Z)>();
            if (!GetAvenueFootprint(path, footprint) || IsBankrupt) return false;
            int cost = 0;
            foreach (var (x, z) in footprint)
            {
                if (!TryQuoteAvenueTile(x, z, out int tileCost)) return false;
                cost += tileCost;
            }
            if (cost > Money) return false;
            return TryBuildSingleWidthRoad(footprint, RoadType.Avenue);
        }

        internal bool GetAvenueFootprint(IEnumerable<(int X, int Z)> path, HashSet<(int X, int Z)> footprint)
        {
            footprint.Clear();
            using var points = path.GetEnumerator();
            if (!points.MoveNext() || !IsInBounds(points.Current.X, points.Current.Z)) return false;
            var previous = points.Current;
            footprint.Add(previous);
            RoadConnections previousAxis = AvenueSeam(previous.X, previous.Z) switch
            {
                RoadConnections.North => BridgeAlongX,
                RoadConnections.East => BridgeAlongZ,
                _ => RoadConnections.None
            };
            while (points.MoveNext())
            {
                var next = points.Current;
                if (next == previous) continue;
                if (!IsInBounds(next.X, next.Z)) return false;
                int dx = next.X - previous.X, dz = next.Z - previous.Z;
                if (Math.Abs(dx) + Math.Abs(dz) != 1) return false;
                RoadConnections axis = dx == 0 ? BridgeAlongZ : BridgeAlongX;
                int sideX = dx == 0 ? 1 : 0, sideZ = dx == 0 ? 0 : 1;
                footprint.Add(next);
                footprint.Add((previous.X + sideX, previous.Z + sideZ));
                footprint.Add((next.X + sideX, next.Z + sideZ));
                if (previousAxis != RoadConnections.None && axis != previousAxis)
                    footprint.Add((previous.X + 1, previous.Z + 1));
                previous = next;
                previousAxis = axis;
            }
            return true;
        }

        internal bool TryQuoteAvenueTile(int x, int z, out int cost)
        {
            cost = 0;
            if (!IsInBounds(x, z) || !WorldTerrain.IsLand(x, z)) return false;
            CityCell cell = _cells[x, z];
            // Slopes are fine (like any road); sloped tiles just draw as single avenues (IsFlatAvenue).
            if (cell.IsBridge || (cell.Type != CellType.Empty && cell.Type != CellType.Road)) return false;
            if (cell.Type == CellType.Road && cell.RoadType == RoadType.Avenue) return true;
            return TryQuoteCell(x, z, CellType.Road, BuildingModel.Default, out cost, out _, roadType: RoadType.Avenue);
        }

        // Infer a seam from parallel neighbours so existing saves need no new fields.
        internal RoadConnections AvenueSeam(int x, int z)
        {
            var (dx, dz) = BestAvenuePartner(x, z);
            if (dx == 0 && dz == 0 || BestAvenuePartner(x + dx, z + dz) != (-dx, -dz))
                return RoadConnections.None;
            return RoadCatalog.Direction(dx, dz);
        }

        /// <summary>
        /// The side of this Avenue tile that joins its parallel twin (the median), on flat ground or slopes.
        /// Same pairing as the flat seam, but sloped tiles count too.
        /// </summary>
        internal RoadConnections AvenueTwin(int x, int z)
        {
            var (dx, dz) = BestAvenuePartner(x, z, anyGround: true);
            if (dx == 0 && dz == 0 || BestAvenuePartner(x + dx, z + dz, anyGround: true) != (-dx, -dz))
                return RoadConnections.None;
            return RoadCatalog.Direction(dx, dz);
        }

        private (int X, int Z) BestAvenuePartner(int x, int z, bool anyGround = false)
        {
            bool Avenue(int ax, int az) => anyGround
                ? IsInBounds(ax, az) && _cells[ax, az].Type == CellType.Road && _cells[ax, az].RoadType == RoadType.Avenue &&
                    !_cells[ax, az].IsBridge && SegmentAt(ax, az) == 0
                : IsFlatAvenue(ax, az);
            if (!Avenue(x, z)) return default;
            int best = 0;
            (int X, int Z) partner = default;
            Check(0, -1);
            Check(0, 1);
            Check(-1, 0);
            Check(1, 0);
            return partner;

            void Check(int dx, int dz)
            {
                int otherX = x + dx, otherZ = z + dz;
                if (!Avenue(otherX, otherZ)) return;
                int parallel = Run(dz, dx) + Run(-dz, -dx);
                if (parallel <= best) return;
                best = parallel;
                partner = (dx, dz);

                int Run(int stepX, int stepZ)
                {
                    int length = 0;
                    for (int step = 1; step <= 2; step++)
                    {
                        int offsetX = stepX * step, offsetZ = stepZ * step;
                        if (!Avenue(x + offsetX, z + offsetZ) ||
                            !Avenue(otherX + offsetX, otherZ + offsetZ)) break;
                        length++;
                    }
                    return length;
                }
            }
        }

        private bool IsFlatAvenue(int x, int z) =>
            IsInBounds(x, z) && _cells[x, z].Type == CellType.Road && _cells[x, z].RoadType == RoadType.Avenue &&
            !_cells[x, z].IsBridge && SegmentAt(x, z) == 0 && !WorldTerrain.IsSlope(x, z);
    }
}
