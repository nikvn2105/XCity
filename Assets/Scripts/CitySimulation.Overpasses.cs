using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum OverpassQuote { Ready, Endpoints, Ground, Obstructed, Crossing, Funds, Avenue }

    public sealed partial class CitySimulation
    {
        private const int OverpassSchemaVersion = 41;
        internal const int OverpassLength = 10;
        internal const int OverpassTileCost = 220;
        internal const float OverpassRise = 3.4f;

        internal OverpassQuote QuoteOverpass(int x, int z, int endX, int endZ, out int cost)
        {
            cost = 0;
            if (!IsInBounds(x, z) || !IsInBounds(endX, endZ) || (x != endX && z != endZ) ||
                Math.Abs(endX - x) + Math.Abs(endZ - z) != OverpassLength) return OverpassQuote.Endpoints;
            int dx = Math.Sign(endX - x), dz = Math.Sign(endZ - z);
            var axis = dx != 0 ? BridgeAlongX : BridgeAlongZ;
            RoadConnections lower = RoadConnections.All & ~axis;
            float elevation = WorldTerrain.SurfaceY(x, z);
            for (int i = 0; i <= OverpassLength; i++)
            {
                int tx = x + i * dx, tz = z + i * dz;
                CityCell tile = _cells[tx, tz];
                if (!WorldTerrain.IsLand(tx, tz) || WorldTerrain.IsSlope(tx, tz) ||
                    WorldTerrain.SurfaceY(tx, tz) != elevation) return OverpassQuote.Ground;
                if (DiamondAt(tx, tz) != null || PresetRampAt(tx, tz) != null || tile.OverpassAxis != RoadConnections.None || tile.IsBridge || SegmentAt(tx, tz) != 0)
                    return OverpassQuote.Obstructed;
                if (i == OverpassLength / 2)
                {
                    if (tile.Type != CellType.Road || tile.RoadType != RoadType.Street ||
                        (Roads.GetConnections(tx, tz) & lower) != lower) return OverpassQuote.Crossing;
                }
                else if (tile.Type != CellType.Empty && (tile.Type != CellType.Road || tile.RoadType != RoadType.Street ||
                    (i > 0 && i < OverpassLength && (Roads.GetConnections(tx, tz) & lower) != 0)))
                    return OverpassQuote.Obstructed;
                cost += i == 0 || i == OverpassLength
                    ? tile.Type == CellType.Empty ? RoadCatalog.Cost(RoadType.Street) : 0
                    : OverpassTileCost;
            }
            return !IsBankrupt && Money >= cost ? OverpassQuote.Ready : OverpassQuote.Funds;
        }

        internal bool TryBuildOverpass(int x, int z, int endX, int endZ)
        {
            if (QuoteOverpass(x, z, endX, endZ, out int cost) != OverpassQuote.Ready) return false;
            int dx = Math.Sign(endX - x), dz = Math.Sign(endZ - z);
            var axis = dx != 0 ? BridgeAlongX : BridgeAlongZ;
            var changed = new List<(int X, int Z, CityCell Cell)>(OverpassLength + 1);
            for (int i = 0; i <= OverpassLength; i++)
            {
                int tx = x + i * dx, tz = z + i * dz;
                CityCell previous = _cells[tx, tz];
                bool bank = i == 0 || i == OverpassLength;
                if (bank && previous.Type == CellType.Road) continue;
                SetOverpassCell(tx, tz, new CityCell
                {
                    Type = CellType.Road,
                    OverpassAxis = bank ? RoadConnections.None : axis,
                    BridgeAxis = bank || i == OverpassLength / 2 ? RoadConnections.None : axis
                }, changed);
            }
            FinishOverpassChange(changed, cost);
            return true;
        }

        private const int AvenueOverpassSchemaVersion = 42;
        private const int AvenueOverpassCost = OverpassTileCost * (OverpassLength - 1);

        internal OverpassQuote QuoteAvenueOverpass(int x, int z, int endX, int endZ, out int cost,
            out RoadConnections median)
        {
            cost = 0;
            median = RoadConnections.None;
            if (!IsInBounds(x, z) || !IsInBounds(endX, endZ) || (x != endX && z != endZ) ||
                Math.Abs(endX - x) + Math.Abs(endZ - z) != OverpassLength) return OverpassQuote.Endpoints;
            int dx = Math.Sign(endX - x), dz = Math.Sign(endZ - z);
            var axis = dx != 0 ? BridgeAlongX : BridgeAlongZ;
            median = AvenueSeam(x, z);
            if (median == RoadConnections.None || (median & axis) != 0) return OverpassQuote.Avenue;
            var (mx, mz) = RoadGraph.Offset(median);
            var opposite = RoadGraph.Opposite(median);
            float elevation = WorldTerrain.SurfaceY(x, z);
            for (int i = 0; i <= OverpassLength; i++)
            {
                int tx = x + i * dx, tz = z + i * dz;
                if (!Check(tx, tz, median) || !Check(tx + mx, tz + mz, opposite)) return OverpassQuote.Avenue;
                if (WorldTerrain.SurfaceY(tx, tz) != elevation || WorldTerrain.SurfaceY(tx + mx, tz + mz) != elevation)
                    return OverpassQuote.Ground;
                bool here = (Roads.GetConnections(tx, tz) & opposite) != 0;
                bool twin = (Roads.GetConnections(tx + mx, tz + mz) & median) != 0;
                if (i == OverpassLength / 2)
                {
                    if (!here || !twin) return OverpassQuote.Crossing;
                }
                else if (i > 0 && i < OverpassLength && (here || twin))
                    return OverpassQuote.Obstructed;
            }
            cost = AvenueOverpassCost;
            return !IsBankrupt && Money >= cost ? OverpassQuote.Ready : OverpassQuote.Funds;

            bool Check(int tx, int tz, RoadConnections seam) =>
                IsInBounds(tx, tz) && _cells[tx, tz].Type == CellType.Road &&
                _cells[tx, tz].RoadType == RoadType.Avenue && !_cells[tx, tz].IsBridge &&
                _cells[tx, tz].OverpassAxis == RoadConnections.None && _cells[tx, tz].AvenueOverpassStep == 0 &&
                AvenueSeam(tx, tz) == seam;
        }

        internal bool TryBuildAvenueOverpass(int x, int z, int endX, int endZ)
        {
            if (QuoteAvenueOverpass(x, z, endX, endZ, out int cost, out var median) != OverpassQuote.Ready) return false;
            var (mx, mz) = RoadGraph.Offset(median);
            int dx = x != endX ? 1 : 0, dz = 1 - dx;
            x = Math.Min(x, endX);
            z = Math.Min(z, endZ);
            var changed = new List<(int X, int Z, CityCell Cell)>((OverpassLength + 1) * 2);
            for (int i = 0; i <= OverpassLength; i++)
            {
                int tx = x + i * dx, tz = z + i * dz;
                Set(tx, tz, median, i);
                Set(tx + mx, tz + mz, RoadGraph.Opposite(median), i);
            }
            FinishOverpassChange(changed, cost);
            return true;

            void Set(int tx, int tz, RoadConnections seam, int i)
            {
                CityCell cell = _cells[tx, tz];
                cell.AvenueOverpassMedian = seam;
                cell.AvenueOverpassStep = (byte)(i + 1);
                SetOverpassCell(tx, tz, cell, changed);
            }
        }

        internal bool QuoteAvenueOverpassRemoval(int x, int z, out int cost)
        {
            cost = 0;
            if (IsBankrupt || !TryGetAvenueOverpassProfile(x, z, out _)) return false;
            cost = AffordableDemolition(OverpassLength - 1);
            return true;
        }

        internal bool TryRemoveAvenueOverpass(int x, int z)
        {
            if (!QuoteAvenueOverpassRemoval(x, z, out int cost)) return false;
            CityCell cell = _cells[x, z];
            var (mx, mz) = RoadGraph.Offset(cell.AvenueOverpassMedian);
            int dx = mz != 0 ? 1 : 0, dz = 1 - dx;
            x -= (cell.AvenueOverpassStep - 1) * dx;
            z -= (cell.AvenueOverpassStep - 1) * dz;
            var changed = new List<(int X, int Z, CityCell Cell)>((OverpassLength + 1) * 2);
            for (int i = 0; i <= OverpassLength; i++)
            {
                int tx = x + i * dx, tz = z + i * dz;
                Clear(tx, tz);
                Clear(tx + mx, tz + mz);
            }
            FinishOverpassChange(changed, cost);
            return true;

            void Clear(int tx, int tz)
            {
                CityCell old = _cells[tx, tz];
                old.AvenueOverpassStep = 0;
                old.AvenueOverpassMedian = RoadConnections.None;
                SetOverpassCell(tx, tz, old, changed);
            }
        }

        internal bool TryGetAvenueOverpassProfile(int x, int z, out BridgeProfile profile)
        {
            profile = default;
            if (!IsInBounds(x, z)) return false;
            CityCell cell = _cells[x, z];
            int index = cell.AvenueOverpassStep - 2;
            if ((uint)index >= OverpassLength - 1) return false;
            var axis = (cell.AvenueOverpassMedian & BridgeAlongZ) != 0 ? BridgeAlongX : BridgeAlongZ;
            float elevation = WorldTerrain.SurfaceY(x, z);
            profile = new BridgeProfile(axis, index, OverpassLength - 1, elevation, elevation, overpass: true);
            return true;
        }

        internal static bool AvenueOverpassApproach(CityCell cell, int heading)
        {
            if (cell.AvenueOverpassStep != 1 && cell.AvenueOverpassStep != OverpassLength + 1) return false;
            var forward = RoadGraph.AvenueForward(cell.AvenueOverpassMedian);
            return (int)forward == (1 << heading) &&
                ((heading & 1) == 1 ? cell.AvenueOverpassStep == 1 : cell.AvenueOverpassStep == OverpassLength + 1);
        }

        internal static bool FollowsAvenueOverpass(IReadOnlyList<int> directions, int step, int heading)
        {
            if (step < 0 || directions.Count - step < OverpassLength) return false;
            for (int i = 0; i < OverpassLength; i++)
                if (directions[step + i] != heading) return false;
            return true;
        }

        private bool ValidateSavedAvenueOverpasses()
        {
            foreach (int position in _occupied)
            {
                int x = position / GridSize, z = position % GridSize;
                CityCell cell = _cells[x, z];
                if (cell.AvenueOverpassStep == 0) continue;
                var (mx, mz) = RoadGraph.Offset(cell.AvenueOverpassMedian);
                int dx = mz != 0 ? 1 : 0, dz = 1 - dx;
                float elevation = WorldTerrain.SurfaceY(x, z);
                if (!WorldTerrain.IsLand(x, z) || WorldTerrain.IsSlope(x, z) ||
                    !Matches(x + mx, z + mz, RoadGraph.Opposite(cell.AvenueOverpassMedian), cell.AvenueOverpassStep) ||
                    (cell.AvenueOverpassStep > 1 &&
                        !Matches(x - dx, z - dz, cell.AvenueOverpassMedian, cell.AvenueOverpassStep - 1)) ||
                    (cell.AvenueOverpassStep <= OverpassLength &&
                        !Matches(x + dx, z + dz, cell.AvenueOverpassMedian, cell.AvenueOverpassStep + 1))) return false;

                bool Matches(int tx, int tz, RoadConnections seam, int step) =>
                    IsInBounds(tx, tz) && _cells[tx, tz].AvenueOverpassStep == step &&
                    _cells[tx, tz].AvenueOverpassMedian == seam && WorldTerrain.SurfaceY(tx, tz) == elevation;
            }
            return true;
        }

        internal bool QuoteOverpassRemoval(int x, int z, bool upper, out int cost)
        {
            cost = 0;
            if (IsBankrupt || !IsInBounds(x, z) || DiamondAt(x, z) != null || !TryGetOverpassProfile(x, z, out var profile) ||
                (!upper && _cells[x, z].IsBridge)) return false;
            cost = AffordableDemolition(upper ? profile.Count : 1);
            return true;
        }

        internal bool TryRemoveOverpass(int x, int z, bool upper)
        {
            if (!QuoteOverpassRemoval(x, z, upper, out int cost) || !TryGetOverpassProfile(x, z, out var profile)) return false;
            var changed = new List<(int X, int Z, CityCell Cell)>(profile.Count);
            if (!upper)
            {
                CityCell tile = _cells[x, z];
                tile.BridgeAxis = tile.OverpassAxis;
                SetOverpassCell(x, z, tile, changed);
            }
            else
            {
                int dx = profile.Axis == BridgeAlongX ? 1 : 0, dz = 1 - dx;
                x -= profile.Index * dx;
                z -= profile.Index * dz;
                for (int i = 0; i < profile.Count; i++)
                {
                    int tx = x + i * dx, tz = z + i * dz;
                    CityCell tile = _cells[tx, tz];
                    if (tile.IsBridge) tile = default;
                    else tile.OverpassAxis = RoadConnections.None;
                    SetOverpassCell(tx, tz, tile, changed);
                }
            }
            FinishOverpassChange(changed, cost);
            return true;
        }

        private void SetOverpassCell(int x, int z, CityCell tile, List<(int X, int Z, CityCell Cell)> changed)
        {
            CityCell previous = _cells[x, z];
            changed.Add((x, z, previous));
            _cells[x, z] = tile;
            TrackCell(x, z, tile.Type, previous);
        }

        private void FinishOverpassChange(List<(int X, int Z, CityCell Cell)> changed, int cost)
        {
            Money -= cost;
            _powerDirty = true;
            PushUndo(changed, cost);
            foreach (var tile in changed) CellChanged?.Invoke(tile.X, tile.Z);
        }

        internal bool TryGetOverpassProfile(int x, int z, out BridgeProfile profile)
        {
            var diamond = DiamondAt(x, z);
            if (diamond != null && diamond.TryBridgeProfile(x, z, out profile)) return true;
            profile = default;
            RoadConnections axis = _cells[x, z].OverpassAxis;
            if (axis == RoadConnections.None) return false;
            int dx = axis == BridgeAlongX ? 1 : 0, dz = 1 - dx;
            int i = 0;
            while (IsInBounds(x - dx, z - dz) && _cells[x - dx, z - dz].OverpassAxis == axis)
            {
                x -= dx;
                z -= dz;
                i++;
            }
            profile = new BridgeProfile(axis, i, OverpassLength - 1, WorldTerrain.SurfaceY(x, z),
                WorldTerrain.SurfaceY(x, z), overpass: true);
            return true;
        }

        private bool ValidateSavedOverpasses()
        {
            foreach (int tileIndex in _occupied)
            {
                int x = tileIndex / GridSize, z = tileIndex % GridSize;
                if (!TryGetOverpassProfile(x, z, out var profile)) continue;
                if (profile.Index >= profile.Count || (!_cells[x, z].IsBridge && profile.Index != profile.Count / 2))
                    return false;
                if (profile.Index > 0) continue;
                int dx = profile.Axis == BridgeAlongX ? 1 : 0, dz = 1 - dx;
                float elevation = WorldTerrain.SurfaceY(x, z);
                for (int i = 0; i < profile.Count; i++)
                {
                    int tx = x + i * dx, tz = z + i * dz;
                    if (!IsInBounds(tx, tz) || _cells[tx, tz].OverpassAxis != profile.Axis ||
                        !WorldTerrain.IsLand(tx, tz) || WorldTerrain.IsSlope(tx, tz) ||
                        WorldTerrain.SurfaceY(tx, tz) != elevation) return false;
                }
            }
            return true;
        }
    }
}
