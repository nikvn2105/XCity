using System;
using System.Collections.Generic;

namespace XCity
{
    public sealed partial class CitySimulation
    {
        private bool TryBuildWideRoad(IEnumerable<(int X, int Z)> path, RoadType type)
        {
            var footprint = new HashSet<(int X, int Z)>();
            if (!GetAvenueFootprint(path, footprint, out RoadConnections firstAxis, type) || IsBankrupt) return false;

            int minX = GridSize, maxX = -1, minZ = GridSize, maxZ = -1;
            int cost = 0;
            foreach (var (x, z) in footprint)
            {
                if (!TryQuoteAvenueTile(x, z, out int tileCost, type, footprint)) return false;
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                minZ = Math.Min(minZ, z); maxZ = Math.Max(maxZ, z);
                cost += tileCost;
            }
            if (cost > Money) return false;
            RoadConnections axis = RoadConnections.None;
            if (type == RoadType.Pedestrian)
                axis = firstAxis == BridgeAlongX && maxZ - minZ == 1 ? BridgeAlongX :
                    firstAxis == BridgeAlongZ && maxX - minX == 1 ? BridgeAlongZ : RoadConnections.None;
            return TryBuildSingleWidthRoad(footprint, type, axis, axis == BridgeAlongX ? minZ : minX);
        }

        internal bool GetAvenueFootprint(IEnumerable<(int X, int Z)> path, HashSet<(int X, int Z)> footprint,
            RoadType type = RoadType.Avenue) => GetAvenueFootprint(path, footprint, out _, type);

        private bool GetAvenueFootprint(IEnumerable<(int X, int Z)> path, HashSet<(int X, int Z)> footprint,
            out RoadConnections firstAxis, RoadType type)
        {
            firstAxis = RoadConnections.None;
            footprint.Clear();
            using var points = path.GetEnumerator();
            if (!points.MoveNext() || !IsInBounds(points.Current.X, points.Current.Z)) return false;
            var previous = points.Current;
            footprint.Add(previous);
            bool includesPedestrian = type == RoadType.Pedestrian ||
                _cells[previous.X, previous.Z].RoadType == RoadType.Pedestrian;
            RoadConnections startSeam = includesPedestrian
                ? AvenueTwin(previous.X, previous.Z) : AvenueSeam(previous.X, previous.Z);
            RoadConnections previousAxis = startSeam switch
            {
                RoadConnections.North => BridgeAlongX,
                RoadConnections.East => BridgeAlongZ,
                _ => RoadConnections.None
            };
            int side = 1;
            while (points.MoveNext())
            {
                var next = points.Current;
                if (next == previous) continue;
                if (!IsInBounds(next.X, next.Z)) return false;
                int dx = next.X - previous.X, dz = next.Z - previous.Z;
                if (Math.Abs(dx) + Math.Abs(dz) != 1) return false;
                RoadConnections axis = dx == 0 ? BridgeAlongZ : BridgeAlongX;
                if (firstAxis == RoadConnections.None) firstAxis = axis;
                if (axis != previousAxis) side = 1;
                if (includesPedestrian)
                {
                    RoadConnections twin = AvenueTwin(previous.X, previous.Z);
                    if (dx == 0 && twin is (RoadConnections.West or RoadConnections.East))
                        side = twin == RoadConnections.West ? -1 : 1;
                    if (dz == 0 && twin is (RoadConnections.South or RoadConnections.North))
                        side = twin == RoadConnections.South ? -1 : 1;
                }
                int sideX = dx == 0 ? side : 0, sideZ = dx == 0 ? 0 : side;
                footprint.Add(next);
                footprint.Add((previous.X + sideX, previous.Z + sideZ));
                footprint.Add((next.X + sideX, next.Z + sideZ));
                if (previousAxis != RoadConnections.None && axis != previousAxis)
                    footprint.Add((previous.X + 1, previous.Z + 1));
                previous = next;
                previousAxis = axis;
            }
            if (firstAxis == RoadConnections.None && includesPedestrian)
            {
                if (startSeam == RoadConnections.None) return false;
                var (dx, dz) = RoadGraph.Offset(startSeam);
                footprint.Add((previous.X + dx, previous.Z + dz));
                firstAxis = dx == 0 ? BridgeAlongX : BridgeAlongZ;
            }
            return true;
        }

        internal bool TryQuoteAvenueTile(int x, int z, out int cost, RoadType type = RoadType.Avenue,
            HashSet<(int X, int Z)> footprint = null)
        {
            cost = 0;
            if (!IsInBounds(x, z) || !WorldTerrain.IsLand(x, z)) return false;
            CityCell cell = _cells[x, z];
            if (cell.IsBridge || (cell.Type != CellType.Empty && cell.Type != CellType.Road)) return false;
            if (cell.Type == CellType.Road && (type == RoadType.Pedestrian || cell.RoadType == RoadType.Pedestrian))
            {
                if (SegmentAt(x, z) != 0) return false;
                if (cell.RoadType != type && RoadCatalog.IsPaired(cell.RoadType))
                {
                    var twin = AvenueTwin(x, z);
                    if (twin != RoadConnections.None)
                    {
                        var (dx, dz) = RoadGraph.Offset(twin);
                        if (footprint == null || !footprint.Contains((x + dx, z + dz))) return false;
                    }
                }
            }
            if (cell.Type == CellType.Road && cell.RoadType == type) return true;
            return TryQuoteCell(x, z, CellType.Road, BuildingModel.Default, out cost, out _, roadType: type);
        }

        // Infer a seam from parallel neighbours so existing saves need no new fields.
        internal RoadConnections AvenueSeam(int x, int z)
        {
            if (IsInBounds(x, z) && _cells[x, z].AvenueOverpassStep != 0)
                return _cells[x, z].AvenueOverpassMedian;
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
            if (IsInBounds(x, z) && _cells[x, z].RoadType == RoadType.Pedestrian &&
                _cells[x, z].PedestrianTwin != RoadConnections.None)
            {
                var twin = _cells[x, z].PedestrianTwin;
                var (tx, tz) = RoadGraph.Offset(twin);
                return IsInBounds(x + tx, z + tz) && _cells[x + tx, z + tz].RoadType == RoadType.Pedestrian &&
                    _cells[x + tx, z + tz].PedestrianTwin == RoadGraph.Opposite(twin) ? twin : RoadConnections.None;
            }
            if (IsInBounds(x, z) && _cells[x, z].AvenueOverpassStep != 0)
                return _cells[x, z].AvenueOverpassMedian;
            var (dx, dz) = BestAvenuePartner(x, z, anyGround: true);
            if (dx == 0 && dz == 0 || BestAvenuePartner(x + dx, z + dz, anyGround: true) != (-dx, -dz))
                return RoadConnections.None;
            return RoadCatalog.Direction(dx, dz);
        }

        private (int X, int Z) BestAvenuePartner(int x, int z, bool anyGround = false)
        {
            if (!IsInBounds(x, z) || !RoadCatalog.IsPaired(_cells[x, z].RoadType) ||
                _cells[x, z].RoadType == RoadType.Highway) return default;
            RoadType type = _cells[x, z].RoadType;
            bool Avenue(int ax, int az) => IsInBounds(ax, az) && _cells[ax, az].Type == CellType.Road &&
                _cells[ax, az].RoadType == type && !_cells[ax, az].IsBridge && SegmentAt(ax, az) == 0 &&
                (anyGround || !WorldTerrain.IsSlope(ax, az));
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
                if (!Avenue(otherX, otherZ) || _cells[otherX, otherZ].AvenueOverpassStep != 0) return;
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

    }
}
