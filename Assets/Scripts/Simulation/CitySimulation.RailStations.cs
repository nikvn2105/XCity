using System;
using System.Collections.Generic;

namespace XCity
{
    public sealed partial class CitySimulation
    {
        private const int RailStationSchemaVersion = 28;
        private const int StationDemolitionOffset = GridSize * GridSize;

        private static void RestoreLegacyRailCell(ref CityCell cell, int version)
        {
            // Saves from the original rail branch used IDs later assigned to building parts and bus depots.
            if (version < RailSchemaVersion || version >= TransportLotsSchemaVersion) return;
            if (cell.Type == CellType.BuildingPart && cell.RailLinks != RoadConnections.None)
                cell.Type = CellType.Rail;
            else if (cell.Type == CellType.Rail && cell.RailStationOwner > 0)
                cell.Type = CellType.RailPlatform;
            if (cell.Model == BuildingModel.BusDepot && cell.Type == CellType.CivicService && !cell.HasBuildingLot)
                cell.Model = BuildingModel.RailStation;
        }

        // The picked cell is the middle of the rail-side row. The direction points toward the road.
        internal bool TryQuoteRailStation(int x, int z, out RoadConnections facing)
        {
            facing = RoadConnections.None;
            if (!IsInBounds(x, z) || !IsBuildable(x, z, CellType.CivicService)) return false;
            float elevation = WorldTerrain.SurfaceY(x, z);
            for (int d = 0; d < 4; d++)
            {
                var side = (RoadConnections)(1 << d);
                if (StationAccess(x, z, side, rail: true) < 0 || StationAccess(x, z, side, rail: false) < 0) continue;
                bool clear = true;
                for (int i = 0; i < 6; i++)
                {
                    var (tx, tz) = RailStationTile(x, z, side, i);
                    if (!IsInBounds(tx, tz) || _cells[tx, tz].Type != CellType.Empty ||
                        !IsBuildable(tx, tz, CellType.CivicService) || !CanBuildUnderHighway(tx, tz, CellType.CivicService) ||
                        !CanSupportLot(Math.Abs(WorldTerrain.SurfaceY(tx, tz) - elevation)))
                    {
                        clear = false;
                        break;
                    }
                }
                if (!clear) continue;
                facing = side;
                return true;
            }
            return false;
        }

        private const int ThroughRailSchemaVersion = 43;

        internal bool TryQuoteThroughRailStation(int x, int z, out RoadConnections facing,
            RoadConnections preferred = RoadConnections.None)
        {
            facing = RoadConnections.None;
            if (!IsInBounds(x, z) || !WorldTerrain.IsLand(x, z) || WorldTerrain.IsSlope(x, z)) return false;
            float elevation = WorldTerrain.SurfaceY(x, z);
            for (int d = 0; d < 4; d++)
            {
                var side = (RoadConnections)(1 << d);
                if (preferred != RoadConnections.None && side != preferred) continue;
                if (StationAccess(x, z, side, rail: false) < 0) continue;
                bool clear = true;
                for (int i = 0; i < 6 && clear; i++)
                {
                    var (tx, tz) = RailStationTile(x, z, side, i);
                    clear = IsInBounds(tx, tz) && _cells[tx, tz].Type == CellType.Empty &&
                        WorldTerrain.IsLand(tx, tz) && !WorldTerrain.IsSlope(tx, tz) && WorldTerrain.SurfaceY(tx, tz) == elevation &&
                        CanBuildUnderHighway(tx, tz, CellType.CivicService);
                }
                if (!clear) continue;
                facing = side;
                return true;
            }
            return false;
        }

        internal bool TryBuildThroughRailStation(int x, int z, bool freight,
            RoadConnections preferred = RoadConnections.None)
        {
            if (IsBankrupt || Money < RailStationCost || !TryQuoteThroughRailStation(x, z, out var facing, preferred)) return false;
            var changed = new List<(int X, int Z, CityCell Cell)>(6);
            BuildRailStation(x, z, facing, RailStationCost, changed, freight ? (byte)2 : (byte)1);
            PushUndo(changed, RailStationCost);
            return true;
        }

        internal RoadConnections ThroughStationTrack(int x, int z)
        {
            if (!IsInBounds(x, z) || (_cells[x, z].Type != CellType.RailPlatform &&
                _cells[x, z].Model != BuildingModel.RailStation)) return RoadConnections.None;
            int station = ResolveRailStation(CellIndex(x, z));
            if (station < 0) return RoadConnections.None;
            CityCell owner = _cells[station / GridSize, station % GridSize];
            if (owner.RailStationLayout == 0) return RoadConnections.None;
            return owner.RailStationFacing is RoadConnections.North or RoadConnections.South ? BridgeAlongX : BridgeAlongZ;
        }

        internal static (int X, int Z) RailStationTile(int x, int z, RoadConnections facing, int index)
        {
            var (dx, dz) = RailStationVector(facing);
            int cross = index % 3 - 1, depth = index / 3;
            return (x + dx * depth - dz * cross, z + dz * depth + dx * cross);
        }

        private static (int X, int Z) RailStationVector(RoadConnections facing) => facing switch
        {
            RoadConnections.West => (-1, 0), RoadConnections.East => (1, 0),
            RoadConnections.South => (0, -1), _ => (0, 1)
        };

        private int StationAccess(int x, int z, RoadConnections facing, bool rail)
        {
            var (dx, dz) = RailStationVector(facing);
            int depth = rail ? -1 : 2;
            for (int i = 0; i < 3; i++)
            {
                int offset = i == 0 ? 0 : i == 1 ? -1 : 1;
                int tx = x + dx * depth - dz * offset, tz = z + dz * depth + dx * offset;
                if (IsInBounds(tx, tz) && _cells[tx, tz].Type == (rail ? CellType.Rail : CellType.Road))
                {
                    if (!rail)
                    {
                        int entryX = tx - dx, entryZ = tz - dz;
                        if ((Roads.GetAccess(entryX, entryZ) & facing) == RoadConnections.None) continue;
                    }
                    return CellIndex(tx, tz);
                }
            }
            return -1;
        }

        internal int ResolveRailStation(int index)
        {
            if ((uint)index >= GridSize * GridSize) return -1;
            CityCell cell = _cells[index / GridSize, index % GridSize];
            if (cell.Model == BuildingModel.RailStation) return index;
            int owner = cell.RailStationOwner - 1;
            return cell.Type == CellType.RailPlatform && IsRailStation(owner) ? owner : -1;
        }

        private bool PlaceRailStation(int x, int z, int cost, List<(int X, int Z, CityCell Cell)> changed)
        {
            if (!TryQuoteRailStation(x, z, out var facing)) return false;
            BuildRailStation(x, z, facing, cost, changed, layout: 0);
            return true;
        }

        private void BuildRailStation(int x, int z, RoadConnections facing, int cost,
            List<(int X, int Z, CityCell Cell)> changed, byte layout)
        {
            int anchor = CellIndex(x, z);
            float height = BuildingCatalog.Get(BuildingModel.RailStation).Height;
            Money -= cost;
            for (int i = 0; i < 6; i++)
            {
                var (tx, tz) = RailStationTile(x, z, facing, i);
                var cell = i == 1
                    ? new CityCell { Type = CellType.CivicService, Model = BuildingModel.RailStation,
                        Level = 1, Height = height, RailStationFacing = facing, RailStationLayout = layout }
                    : new CityCell { Type = CellType.RailPlatform, RailStationOwner = anchor + 1 };
                SetRailStationCell(tx, tz, cell, changed);
            }
            NotifyRailStation(x, z, facing);
        }

        private bool RemoveRailStation(int station, int cost, List<(int X, int Z, CityCell Cell)> changed)
        {
            int x = station / GridSize, z = station % GridSize;
            RoadConnections facing = _cells[x, z].RailStationFacing;
            Money -= cost;
            for (int i = 0; i < 6; i++)
            {
                var (tx, tz) = RailStationTile(x, z, facing, i);
                SetRailStationCell(tx, tz, default, changed);
            }
            NotifyRailStation(x, z, facing);
            return true;
        }

        private void SetRailStationCell(int x, int z, CityCell cell, List<(int X, int Z, CityCell Cell)> changed)
        {
            CityCell previous = _cells[x, z];
            changed.Add((x, z, previous));
            _cells[x, z] = cell;
            TrackCell(x, z, cell.Type, previous);
        }

        private void NotifyRailStation(int x, int z, RoadConnections facing)
        {
            for (int i = 0; i < 6; i++)
            {
                var (tx, tz) = RailStationTile(x, z, facing, i);
                CellChanged?.Invoke(tx, tz);
            }
        }

        private bool ValidateRailStationFootprints()
        {
            var platforms = new HashSet<int>();
            int savedPlatforms = 0;
            foreach (int index in _occupied)
            {
                int x = index / GridSize, z = index % GridSize;
                CityCell station = _cells[x, z];
                if (station.Type == CellType.RailPlatform) savedPlatforms++;
                if (station.Model != BuildingModel.RailStation || station.RailStationFacing == RoadConnections.None) continue;
                for (int i = 0; i < 6; i++)
                {
                    if (i == 1) continue;
                    var (tx, tz) = RailStationTile(x, z, station.RailStationFacing, i);
                    if (!IsInBounds(tx, tz)) return false;
                    CityCell tile = _cells[tx, tz];
                    if (tile.Type != CellType.RailPlatform || tile.RailStationOwner != index + 1 ||
                        !platforms.Add(CellIndex(tx, tz))) return false;
                }
            }
            return savedPlatforms == platforms.Count;
        }
    }
}
