using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum SidewalkIssue { None, Empty, Outside, Ground, Occupied, Funds, Road, Limit, AlreadyBuilt }

    [Flags]
    internal enum SidewalkSides { Left = 1, Right = 2, Both = Left | Right }

    public sealed partial class CitySimulation
    {
        private const int SidewalkSchemaVersion = 39;
        internal const int SidewalkCost = 15;
        internal const int MaxSidewalkStroke = 64;

        internal SidewalkIssue QuoteSidewalks(IReadOnlyList<(int X, int Z)> cells, out int cost)
        {
            cost = 0;
            if (cells.Count == 0) return SidewalkIssue.Empty;
            if (cells.Count > MaxSidewalkStroke) return SidewalkIssue.Limit;
            for (int i = 0; i < cells.Count; i++)
            {
                var (x, z) = cells[i];
                SidewalkIssue issue = SidewalkTileIssue(x, z);
                if (issue == SidewalkIssue.AlreadyBuilt) continue;
                if (issue != SidewalkIssue.None) return issue;
                bool first = true;
                for (int j = 0; j < i && first; j++) first = cells[j] != cells[i];
                if (first) cost += SidewalkCost;
            }
            if (cost == 0) return SidewalkIssue.AlreadyBuilt;
            return IsBankrupt || Money < cost ? SidewalkIssue.Funds : SidewalkIssue.None;
        }

        internal SidewalkIssue SidewalkTileIssue(int x, int z)
        {
            if (!IsInBounds(x, z)) return SidewalkIssue.Outside;
            CityCell cell = _cells[x, z];
            if (cell.Type == CellType.Sidewalk) return SidewalkIssue.AlreadyBuilt;
            bool vacantZone = IsZoneBuildingType(cell.Type) && cell.Model == BuildingModel.Default && cell.Level == 0 &&
                cell.ZoneConstruction == 0 && !cell.HasBuildingLot;
            if (cell.Type != CellType.Empty && !vacantZone || !CanBuildUnderHighway(x, z, CellType.Sidewalk))
                return SidewalkIssue.Occupied;
            return IsBuildable(x, z, CellType.Sidewalk) ? SidewalkIssue.None : SidewalkIssue.Ground;
        }

        internal bool TryBuildSidewalks(IReadOnlyList<(int X, int Z)> cells)
        {
            if (QuoteSidewalks(cells, out int cost) != SidewalkIssue.None) return false;
            var changed = new List<(int X, int Z, CityCell Cell)>(cost / SidewalkCost);
            foreach (var (x, z) in cells)
            {
                CityCell previous = _cells[x, z];
                if (previous.Type == CellType.Sidewalk) continue;
                changed.Add((x, z, previous));
                _cells[x, z] = new CityCell { Type = CellType.Sidewalk };
                TrackCell(x, z, CellType.Sidewalk, previous);
            }
            Money -= cost;
            PushUndo(changed, cost);
            foreach (var (x, z, _) in changed) NotifySidewalkChange(x, z);
            return true;
        }

        private void NotifySidewalkChange(int x, int z)
        {
            CellChanged?.Invoke(x, z);
            foreach (RoadConnections side in BuildingFronts)
            {
                var (dx, dz) = RoadGraph.Offset(side);
                int nx = x + dx, nz = z + dz;
                if (!IsInBounds(nx, nz) || _cells[nx, nz].Type == CellType.Empty) continue;
                int anchor = BuildingAnchorIndex(nx, nz);
                CellChanged?.Invoke(anchor / GridSize, anchor % GridSize);
            }
        }

        internal bool CanWidenSidewalk(int x, int z) => IsInBounds(x, z) &&
            _cells[x, z].Type == CellType.Road && _cells[x, z].RoadType != RoadType.Pedestrian &&
            !_cells[x, z].IsBridge && _cells[x, z].OverpassAxis == RoadConnections.None && SegmentAt(x, z) == 0;

        internal bool SidewalkRoadRunsAlongX(int x, int z)
        {
            RoadConnections twin = AvenueTwin(x, z);
            if (twin != RoadConnections.None) return twin is RoadConnections.North or RoadConnections.South;
            RoadConnections links = Roads.GetConnections(x, z);
            bool acrossX = (links & (RoadConnections.West | RoadConnections.East)) != 0;
            bool acrossZ = (links & (RoadConnections.South | RoadConnections.North)) != 0;
            return acrossX || !acrossZ;
        }

        internal SidewalkIssue PlanSidewalkWidening(int x, int z, int end, bool alongX, SidewalkSides sides,
            List<(int X, int Z)> cells)
        {
            cells.Clear();
            int start = alongX ? x : z;
            if (Math.Abs(end - start) >= MaxSidewalkStroke) return SidewalkIssue.Limit;
            RoadConnections left = alongX ? RoadConnections.North : RoadConnections.West;
            var (dx, dz) = RoadGraph.Offset(left);
            RoadType type = IsInBounds(x, z) ? _cells[x, z].RoadType : RoadType.Street;
            for (int step = Math.Min(start, end); step <= Math.Max(start, end); step++)
            {
                int rx = alongX ? step : x, rz = alongX ? z : step;
                if (!CanWidenSidewalk(rx, rz) || _cells[rx, rz].RoadType != type) return SidewalkIssue.Road;
                RoadConnections twin = AvenueTwin(rx, rz);
                int leftOffset = twin == left ? 2 : 1, rightOffset = twin == RoadGraph.Opposite(left) ? 2 : 1;
                if (twin != RoadConnections.None && twin != left && twin != RoadGraph.Opposite(left))
                    return SidewalkIssue.Road;
                if ((sides & SidewalkSides.Left) != 0) cells.Add((rx + dx * leftOffset, rz + dz * leftOffset));
                if ((sides & SidewalkSides.Right) != 0) cells.Add((rx - dx * rightOffset, rz - dz * rightOffset));
            }
            return cells.Count > MaxSidewalkStroke ? SidewalkIssue.Limit : SidewalkIssue.None;
        }
    }
}
