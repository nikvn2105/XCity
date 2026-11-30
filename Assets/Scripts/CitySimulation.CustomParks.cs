using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal struct SavedCustomPark
    {
        public int gate;
        public RoadConnections gateSide;
        public BuildingModel model;
        public int[] tiles;
    }

    internal enum CustomParkIssue { None, Empty, Size, Water, Slope, Occupied, Disconnected, Road, Funds, Unavailable }

    internal readonly struct CustomParkQuote
    {
        internal readonly int Area, Cost, Upkeep, Gate;
        internal readonly RoadConnections GateSide;
        internal readonly CustomParkIssue Issue;

        internal CustomParkQuote(int area, BuildingModel model, CustomParkIssue issue, int gate = -1,
            RoadConnections gateSide = RoadConnections.None)
        {
            var kind = ParkCatalog.Get(model);
            Area = area;
            Cost = area * kind.Cost;
            Upkeep = area * kind.Upkeep;
            Gate = gate;
            GateSide = gateSide;
            Issue = issue;
        }
    }

    internal sealed class CustomPark
    {
        internal readonly int Gate;
        internal readonly RoadConnections GateSide;
        internal readonly BuildingModel Model;
        internal readonly int[] Tiles;
        internal readonly RoadConnections[] Paths;
        internal readonly int FeatureTile;
        internal int Upkeep => Tiles.Length * ParkCatalog.Get(Model).Upkeep;

        internal CustomPark(int gate, RoadConnections side, BuildingModel model, int[] tiles)
        {
            Gate = gate;
            GateSide = side;
            Model = model;
            Tiles = tiles;
            Paths = new RoadConnections[tiles.Length];
            Span<int> order = stackalloc int[CitySimulation.MaxCustomParkArea];
            int gateIndex = Array.BinarySearch(tiles, gate);
            int count = Visit(tiles, gateIndex, order, Paths);
            Paths[gateIndex] |= side;

            // Keep a plaza's central cell open. Put a small play area in a wide park
            // only if a two-by-two section gives it enough room away from the entrance.
            FeatureTile = -1;
            if (model == BuildingModel.Plaza)
            {
                int sx = 0, sz = 0, best = int.MaxValue;
                foreach (int index in tiles)
                {
                    sx += index / CitySimulation.GridSize;
                    sz += index % CitySimulation.GridSize;
                }
                foreach (int index in tiles)
                {
                    int dx = index / CitySimulation.GridSize * count - sx;
                    int dz = index % CitySimulation.GridSize * count - sz;
                    int distance = dx * dx + dz * dz;
                    if (distance >= best) continue;
                    best = distance;
                    FeatureTile = index;
                }
            }
            else
            {
                foreach (int index in tiles)
                {
                    int east = Neighbor(index, RoadConnections.East);
                    int north = Neighbor(index, RoadConnections.North);
                    if (index == gate || east < 0 || north < 0 || Array.BinarySearch(tiles, east) < 0 ||
                        Array.BinarySearch(tiles, north) < 0 || Array.BinarySearch(tiles, north + CitySimulation.GridSize) < 0)
                        continue;
                    FeatureTile = index;
                    break;
                }
            }
        }

        internal static bool Connected(ReadOnlySpan<int> sorted)
        {
            Span<int> order = stackalloc int[CitySimulation.MaxCustomParkArea];
            return Visit(sorted, 0, order, default) == sorted.Length;
        }

        private static int Visit(ReadOnlySpan<int> sorted, int start, Span<int> order, Span<RoadConnections> paths)
        {
            order[0] = start;
            uint visited = 1u << start;
            int count = 1;
            for (int head = 0; head < count; head++)
            {
                int from = order[head];
                for (int i = 0; i < 4; i++)
                {
                    var side = (RoadConnections)(1 << i);
                    int to = sorted.BinarySearch(Neighbor(sorted[from], side));
                    if (to < 0 || (visited & (1u << to)) != 0) continue;
                    visited |= 1u << to;
                    order[count++] = to;
                    if (paths.IsEmpty) continue;
                    paths[from] |= side;
                    paths[to] |= (RoadConnections)(1 << (i ^ 1));
                }
            }
            return count;
        }

        internal static int Neighbor(int index, RoadConnections side)
        {
            var (dx, dz) = RoadGraph.Offset(side);
            int x = index / CitySimulation.GridSize + dx;
            int z = index % CitySimulation.GridSize + dz;
            return (uint)x < CitySimulation.GridSize && (uint)z < CitySimulation.GridSize ? CitySimulation.CellIndex(x, z) : -1;
        }
    }

    public sealed partial class CitySimulation
    {
        private const int CustomParkSchemaVersion = 36;
        internal const int MaxCustomParkArea = 16;
        private readonly Dictionary<int, CustomPark> _customParks = new Dictionary<int, CustomPark>();
        private List<(int Gate, CustomPark Previous)> _customParkChanges;

        internal CustomPark CustomParkAt(int x, int z) => IsInBounds(x, z) &&
            _customParks.TryGetValue(BuildingAnchorIndex(x, z), out var park) ? park : null;

        internal CustomParkQuote QuoteCustomPark(IReadOnlyList<int> tiles, BuildingModel model)
        {
            if (tiles.Count < 1 || tiles.Count > MaxCustomParkArea)
                return new CustomParkQuote(tiles.Count, model, tiles.Count == 0 ? CustomParkIssue.Empty : CustomParkIssue.Size);
            Span<int> sorted = stackalloc int[tiles.Count];
            return QuoteCustomPark(tiles, model, sorted);
        }

        private CustomParkQuote QuoteCustomPark(IReadOnlyList<int> tiles, BuildingModel model, Span<int> sorted)
        {
            if (IsBankrupt || !IsCustomParkModel(model) || BuildingCatalog.UnlockPopulation(model) > PeakPopulation)
                return new CustomParkQuote(tiles.Count, model, CustomParkIssue.Unavailable);

            // Insertion sort avoids work outside the 16 painted tiles and fixes gate order.
            for (int i = 0; i < tiles.Count; i++)
            {
                int tile = tiles[i], j = i;
                while (j > 0 && sorted[j - 1] > tile)
                {
                    sorted[j] = sorted[j - 1];
                    j--;
                }
                sorted[j] = tile;
            }

            CustomParkIssue issue = CheckParkGround(sorted, gate: -1);
            if (issue != CustomParkIssue.None) return new CustomParkQuote(tiles.Count, model, issue);
            foreach (int tile in sorted)
            {
                for (int i = 0; i < 4; i++)
                {
                    var side = (RoadConnections)(1 << i);
                    int neighbor = CustomPark.Neighbor(tile, side);
                    if (neighbor < 0 || _cells[neighbor / GridSize, neighbor % GridSize].Type != CellType.Road)
                        continue;
                    var quote = new CustomParkQuote(tiles.Count, model, CustomParkIssue.None, tile, side);
                    return Money >= quote.Cost ? quote :
                        new CustomParkQuote(tiles.Count, model, CustomParkIssue.Funds, tile, side);
                }
            }
            return new CustomParkQuote(tiles.Count, model, CustomParkIssue.Road);
        }

        private CustomParkIssue CheckParkGround(ReadOnlySpan<int> sorted, int gate)
        {
            int previous = -1;
            float grade = 0f;
            for (int i = 0; i < sorted.Length; i++)
            {
                int tile = sorted[i];
                if ((uint)tile >= GridSize * GridSize) return CustomParkIssue.Water;
                if (tile <= previous) return CustomParkIssue.Disconnected;
                previous = tile;
                int x = tile / GridSize, z = tile % GridSize;
                if (!WorldTerrain.IsLand(x, z)) return CustomParkIssue.Water;
                float height = WorldTerrain.SurfaceY(x, z);
                if (WorldTerrain.IsSlope(x, z) || (i > 0 && height != grade)) return CustomParkIssue.Slope;
                grade = height;
                if (tile != gate && _cells[x, z].Type != CellType.Empty) return CustomParkIssue.Occupied;
            }
            return CustomPark.Connected(sorted) ? CustomParkIssue.None : CustomParkIssue.Disconnected;
        }

        private static bool IsCustomParkModel(BuildingModel model) => model is BuildingModel.SmallPark or BuildingModel.Plaza;

        internal bool TryBuildCustomPark(IReadOnlyList<int> tiles, BuildingModel model)
        {
            if (tiles.Count < 1 || tiles.Count > MaxCustomParkArea) return false;
            Span<int> sorted = stackalloc int[tiles.Count];
            CustomParkQuote quote = QuoteCustomPark(tiles, model, sorted);
            if (quote.Issue != CustomParkIssue.None) return false;
            var park = new CustomPark(quote.Gate, quote.GateSide, model, sorted.ToArray());
            List<(int X, int Z, CityCell Cell)> changed = new List<(int, int, CityCell)>(tiles.Count);
            RecordParkChange(park.Gate, null);
            _customParks.Add(park.Gate, park);
            SetCustomParkCells(park, build: true, changed);
            Money -= quote.Cost;
            PushUndo(changed, quote.Cost);
            return true;
        }

        private bool RemoveCustomPark(CustomPark park, int cost, List<(int X, int Z, CityCell Cell)> changed)
        {
            RecordParkChange(park.Gate, park);
            _customParks.Remove(park.Gate);
            SetCustomParkCells(park, build: false, changed);
            Money -= cost;
            return true;
        }

        private void SetCustomParkCells(CustomPark park, bool build, List<(int X, int Z, CityCell Cell)> changed)
        {
            foreach (int tile in park.Tiles)
            {
                int x = tile / GridSize, z = tile % GridSize;
                CityCell previous = _cells[x, z];
                changed.Add((x, z, previous));
                CityCell next = !build ? default : tile == park.Gate
                    ? MakeBuildingCell(CellType.CivicService, park.Model, BuildingCatalog.Get(park.Model).Height)
                    : new CityCell { Type = CellType.BuildingPart, LotAnchor = park.Gate };
                _cells[x, z] = next;
                TrackCell(x, z, next.Type, previous);
            }
            foreach (int tile in park.Tiles) CellChanged?.Invoke(tile / GridSize, tile % GridSize);
        }

        private void RecordParkChange(int gate, CustomPark previous) =>
            (_customParkChanges ??= new List<(int, CustomPark)>()).Add((gate, previous));

        private List<(int Gate, CustomPark Previous)> TakeCustomParkChanges()
        {
            var changes = _customParkChanges;
            _customParkChanges = null;
            return changes;
        }

        private void UndoCustomParks(List<(int Gate, CustomPark Previous)> changes)
        {
            if (changes == null) return;
            for (int i = changes.Count - 1; i >= 0; i--)
            {
                var (gate, previous) = changes[i];
                if (previous == null) _customParks.Remove(gate);
                else _customParks[gate] = previous;
            }
        }

        private void WriteCustomParks(CitySnapshot snapshot)
        {
            if (_customParks.Count == 0) return;
            var saved = new SavedCustomPark[_customParks.Count];
            int i = 0;
            foreach (var park in _customParks.Values)
                saved[i++] = new SavedCustomPark { gate = park.Gate, gateSide = park.GateSide, model = park.Model, tiles = (int[])park.Tiles.Clone() };
            Array.Sort(saved, (a, b) => a.gate.CompareTo(b.gate));
            snapshot.customParks = saved;
        }

        private bool RestoreCustomParks(CitySnapshot snapshot)
        {
            if (snapshot.customParks == null || snapshot.customParks.Length == 0) return true;
            if (snapshot.schemaVersion < CustomParkSchemaVersion || snapshot.customParks.Length > _occupied.Count) return false;
            foreach (var saved in snapshot.customParks)
            {
                if ((uint)saved.gate >= GridSize * GridSize || !IsCustomParkModel(saved.model) ||
                    saved.gateSide is not (RoadConnections.West or RoadConnections.East or RoadConnections.South or RoadConnections.North) ||
                    (saved.tiles?.Length ?? 0) < 1 || saved.tiles.Length > MaxCustomParkArea || _customParks.ContainsKey(saved.gate) ||
                    Array.BinarySearch(saved.tiles, saved.gate) < 0) return false;
                int outside = CustomPark.Neighbor(saved.gate, saved.gateSide);
                if (outside < 0 || Array.BinarySearch(saved.tiles, outside) >= 0) return false;
                CityCell anchor = _cells[saved.gate / GridSize, saved.gate % GridSize];
                if (anchor.Type != CellType.CivicService || anchor.Model != saved.model || anchor.HasBuildingLot ||
                    CheckParkGround(saved.tiles, saved.gate) != CustomParkIssue.None) return false;
                var park = new CustomPark(saved.gate, saved.gateSide, saved.model, (int[])saved.tiles.Clone());
                _customParks.Add(park.Gate, park);
                foreach (int tile in park.Tiles)
                {
                    if (tile == park.Gate) continue;
                    int x = tile / GridSize, z = tile % GridSize;
                    _cells[x, z] = new CityCell { Type = CellType.BuildingPart, LotAnchor = park.Gate };
                    TrackCell(x, z, CellType.BuildingPart);
                }
            }
            return true;
        }
    }
}
