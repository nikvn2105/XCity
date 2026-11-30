using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal struct SavedBuildingStyle
    {
        public int index;
        public byte style;
    }

    public sealed partial class CitySimulation
    {
        private const int BuildingStyleSchemaVersion = 32;

        internal static bool IsZoneBuildingType(CellType type) =>
            type is CellType.Residential or CellType.Commercial or CellType.Industrial;

        internal bool IsOpenZoneTile(int x, int z) => ZoneGroundIssue(x, z) == LotIssue.None;

        private LotIssue ZoneGroundIssue(int x, int z)
        {
            if (!IsInBounds(x, z)) return LotIssue.OutsideMap;
            if (_cells[x, z].Type != CellType.Empty || !CanBuildUnderHighway(x, z, CellType.Residential))
                return LotIssue.Occupied;
            if (!WorldTerrain.IsLand(x, z)) return LotIssue.Water;
            return IsBuildable(x, z, CellType.Residential) ? LotIssue.None : LotIssue.Slope;
        }

        internal bool HasZoneRoadAccess(int x, int z) => IsInBounds(x, z) && BuildingAccessRoad(x, z) >= 0;

        internal bool TryQuoteZoneBuilding(int x, int z, CellType type, BuildingModel model, out int cost)
        {
            cost = 0;
            return IsZoneBuildingType(type) && IsOpenZoneTile(x, z) && HasZoneRoadAccess(x, z) &&
                TryQuoteCell(x, z, type, model, out cost, out _);
        }

        internal bool TryBuildZoneStroke(IEnumerable<(int X, int Z)> points, CellType type, BuildingModel model, byte style)
        {
            if (!IsZoneBuildingType(type) || IsBankrupt) return false;
            var candidate = new CityCell { Type = type, Model = model };
            if (BuildingStyleCatalog.NormalizeStyle(candidate, style) != style) return false;

            int moneyBefore = Money;
            var changed = new List<(int X, int Z, CityCell Cell)>();
            BuildingFootprint size = BuildingCatalog.Footprint(model);
            foreach (var (x, z) in points)
            {
                if (size.IsMultiTile)
                {
                    // QuoteBuildingLot checks frontage for the whole footprint.
                    if (QuoteBuildingLot(x, z, type, model, size, out var lot, out _) != LotIssue.None) continue;
                    bool flat = true;
                    for (int tx = lot.MinX; tx <= lot.MaxX && flat; tx++)
                    for (int tz = lot.MinZ; tz <= lot.MaxZ && flat; tz++)
                        flat = IsOpenZoneTile(tx, tz);
                    if (flat) TryBuildLot(x, z, type, model, size, changed, style);
                }
                else if (TryQuoteZoneBuilding(x, z, type, model, out int cost) && cost <= Money)
                    TrySetCell(x, z, type, model, changed, style: style);
            }

            if (changed.Count == 0) return false;
            PushUndo(changed, moneyBefore - Money);
            return true;
        }

        private bool RestoreBuildingStyles(CitySnapshot snapshot)
        {
            if (snapshot.buildingStyles == null || snapshot.buildingStyles.Length == 0) return true;
            if (snapshot.schemaVersion < BuildingStyleSchemaVersion || snapshot.buildingStyles.Length > snapshot.cells.Length)
                return false;

            int previous = -1;
            foreach (var record in snapshot.buildingStyles)
            {
                if (record.index <= previous || record.index >= GridSize * GridSize || record.style == 0) return false;
                previous = record.index;
                int source = Array.BinarySearch(snapshot.cellIndices, record.index);
                if (source < 0 || BuildingStyleCatalog.NormalizeStyle(snapshot.cells[source], record.style) != record.style)
                    return false;
                ref CityCell cell = ref _cells[record.index / GridSize, record.index % GridSize];
                if (cell.Type != CellType.Empty) cell.Style = record.style;
            }
            return true;
        }
    }
}
