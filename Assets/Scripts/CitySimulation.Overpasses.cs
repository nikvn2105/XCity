using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum OverpassQuote { Ready, Endpoints, Ground, Obstructed, Crossing, Funds }

    public sealed partial class CitySimulation
    {
        private const int OverpassSchemaVersion = 40;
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
                if (tile.OverpassAxis != RoadConnections.None || tile.IsBridge || SegmentAt(tx, tz) != 0)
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

        internal bool QuoteOverpassRemoval(int x, int z, bool upper, out int cost)
        {
            cost = 0;
            if (IsBankrupt || !IsInBounds(x, z) || !TryGetOverpassProfile(x, z, out var profile) ||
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
