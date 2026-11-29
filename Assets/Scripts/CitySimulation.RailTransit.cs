using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal sealed class RailRouteData
    {
        public int id;
        public bool freight;
        public int[] stations;
    }

    internal sealed class RailPath
    {
        internal readonly int[] Cells, StationSteps;
        internal readonly float[] StopPositions;
        internal int Length => Cells.Length - 1;

        internal RailPath(int[] cells, int[] steps, float[] stops)
        {
            Cells = cells;
            StationSteps = steps;
            StopPositions = stops;
        }
    }

    internal sealed class RailRoute
    {
        internal readonly int Id;
        internal readonly bool Freight;
        internal readonly IReadOnlyList<int> Stations;
        internal RailPath Path;

        internal RailRoute(int id, bool freight, int[] stations)
        {
            Id = id;
            Freight = freight;
            Stations = Array.AsReadOnly(stations);
        }
    }

    public sealed partial class CitySimulation
    {
        internal const int RailSchemaVersion = 27;
        internal const int RailTileCost = 55;
        internal const int RailStationCost = 1600;
        internal const int RailCatchment = 8;
        internal const int RailPassengerCapacity = 160, RailFreightCapacity = 12, RailFare = 1;
        internal const int MaxRailRoutes = 12, MaxRailStations = 12;
        private const int MaxRailLength = 512;
        private readonly List<RailRoute> _railRoutes = new List<RailRoute>();
        private readonly HashSet<int> _reservedRail = new HashSet<int>();
        private int _nextRailId = 1, _railRouteVersion;
        private bool _railDirty;
        internal int RailRouteVersion { get { RefreshRailRoutes(); return _railRouteVersion; } }
        internal IReadOnlyList<RailRoute> RailRoutes { get { RefreshRailRoutes(); return _railRoutes; } }
        internal bool CanAddRailRoute => !IsBankrupt && _railRoutes.Count < MaxRailRoutes && _nextRailId < int.MaxValue;

        internal bool IsRailStation(int index) => (uint)index < GridSize * GridSize &&
            _cells[index / GridSize, index % GridSize].Model == BuildingModel.RailStation;

        internal int RailStationRoad(int station)
        {
            if (!IsRailStation(station)) return -1;
            int x = station / GridSize, z = station % GridSize;
            var access = Roads.GetAccess(x, z);
            for (int d = 0; d < 4; d++)
                if (((int)access & (1 << d)) != 0) return station + RailGraph.Step(d, GridSize);
            return -1;
        }

        internal int RailStationTrack(int station) => IsRailStation(station)
            ? AdjacentRail(station / GridSize, station % GridSize) : -1;

        private int AdjacentRail(int x, int z)
        {
            for (int d = 0; d < 4; d++)
            {
                int nx = x + (d == 0 ? -1 : d == 1 ? 1 : 0), nz = z + (d == 2 ? -1 : d == 3 ? 1 : 0);
                if (IsInBounds(nx, nz) && _cells[nx, nz].Type == CellType.Rail) return CellIndex(nx, nz);
            }
            return -1;
        }

        internal RoadConnections RailExits(int cell)
        {
            int x = cell / GridSize, z = cell % GridSize;
            CityCell current = _cells[x, z];
            if (current.Type != CellType.Rail) return RoadConnections.None;
            RoadConnections exits = RoadConnections.None;
            for (int d = 0; d < 4; d++)
            {
                var side = (RoadConnections)(1 << d);
                if ((current.RailLinks & side) == 0) continue;
                int nx = x + (d == 0 ? -1 : d == 1 ? 1 : 0), nz = z + (d == 2 ? -1 : d == 3 ? 1 : 0);
                if (IsInBounds(nx, nz) && _cells[nx, nz].Type == CellType.Rail &&
                    (_cells[nx, nz].RailLinks & RailGraph.Opposite(side)) != 0)
                    exits |= side;
            }
            return exits;
        }

        private void TrackRailAccess(CellType type, CityCell previous, CityCell current)
        {
            if (type == CellType.Rail || previous.Type == CellType.Rail ||
                current.Model == BuildingModel.RailStation || previous.Model == BuildingModel.RailStation ||
                _railRoutes.Count != 0 && (type == CellType.Road || previous.Type == CellType.Road))
                _railDirty = true;
        }

        internal bool TryQuoteRail(IReadOnlyList<(int X, int Z)> points, out int cost)
        {
            cost = 0;
            if (IsBankrupt || points == null || points.Count < 2 || points.Count > MaxRailLength) return false;
            var unique = new HashSet<int>();
            for (int i = 0; i < points.Count; i++)
            {
                var (x, z) = points[i];
                if (!IsInBounds(x, z) || !IsBuildable(x, z, CellType.Rail) ||
                    !unique.Add(CellIndex(x, z)) || _cells[x, z].Type is not (CellType.Empty or CellType.Rail)) return false;
                if (_cells[x, z].Type == CellType.Empty) cost += RailTileCost;
                if (i == 0) continue;
                var (px, pz) = points[i - 1];
                if (RailGraph.Direction(x - px, z - pz) == RoadConnections.None ||
                    WorldTerrain.SurfaceY(x, z) != WorldTerrain.SurfaceY(px, pz)) return false;
            }
            return true;
        }

        internal bool TryBuildRail(IReadOnlyList<(int X, int Z)> points)
        {
            if (!TryQuoteRail(points, out int cost) || cost > Money) return false;
            int before = Money;
            var changed = new List<(int X, int Z, CityCell Cell)>();
            for (int i = 0; i < points.Count; i++)
            {
                var (x, z) = points[i];
                CityCell previous = _cells[x, z];
                var links = previous.RailLinks;
                if (i > 0) links |= RailGraph.Direction(points[i - 1].X - x, points[i - 1].Z - z);
                if (i + 1 < points.Count) links |= RailGraph.Direction(points[i + 1].X - x, points[i + 1].Z - z);
                if (previous.Type == CellType.Rail && previous.RailLinks == links) continue;
                changed.Add((x, z, previous));
                _cells[x, z] = new CityCell { Type = CellType.Rail, RailLinks = links };
                TrackCell(x, z, CellType.Rail, previous);
            }
            if (changed.Count == 0) return false;
            Money -= cost;
            PushUndo(changed, before - Money);
            foreach (var (x, z, _) in changed) CellChanged?.Invoke(x, z);
            return true;
        }

        internal bool TryPlanRailRoute(IReadOnlyList<int> stations, out RailPath path)
        {
            RefreshRailRoutes();
            return TryPlanRailPath(stations, _reservedRail, out path);
        }

        private bool TryPlanRailPath(IReadOnlyList<int> stations, HashSet<int> reserved, out RailPath path)
        {
            path = null;
            if (stations == null || stations.Count < 2 || stations.Count > MaxRailStations) return false;
            var unavailable = new HashSet<int>(reserved);
            var steps = new int[stations.Count];
            var cells = new List<int>();
            int previous = -1;
            for (int i = 0; i < stations.Count; i++)
            {
                int station = stations[i], rail = RailStationTrack(station);
                if (RailStationRoad(station) < 0 || rail < 0 || unavailable.Contains(rail)) return false;
                if (i == 0) cells.Add(rail);
                else
                {
                    int start = cells.Count;
                    if (!RailGraph.TryAppendPath(previous, rail, GridSize, RailExits, unavailable, cells, MaxRailLength + 1))
                        return false;
                    for (int j = start - 1; j < cells.Count - 1; j++) unavailable.Add(cells[j]);
                }
                steps[i] = cells.Count - 1;
                previous = rail;
            }
            var positions = new float[steps.Length];
            for (int i = 0; i < steps.Length; i++)
            {
                int step = steps[i];
                bool platform(int a, int b, int c) => cells[b] - cells[a] == cells[c] - cells[b] &&
                    !IsRailJunction(cells[a]) && !IsRailJunction(cells[b]) && !IsRailJunction(cells[c]);
                if (step > 0 && step + 1 < cells.Count && platform(step - 1, step, step + 1))
                    positions[i] = step;
                else if (step + 2 < cells.Count && platform(step, step + 1, step + 2))
                    positions[i] = step + RailGraph.PlatformOffset;
                else if (step >= 2 && platform(step - 2, step - 1, step))
                    positions[i] = step - RailGraph.PlatformOffset;
                else return false;
                if (i > 0 && positions[i] <= positions[i - 1]) return false;
            }
            path = new RailPath(cells.ToArray(), steps, positions);
            return true;
        }

        private bool IsRailJunction(int tile)
        {
            int exits = (int)RailExits(tile);
            exits &= exits - 1;
            return (exits & (exits - 1)) != 0;
        }

        private void RefreshRailRoutes()
        {
            if (!_railDirty) return;
            _railDirty = false;
            _reservedRail.Clear();
            foreach (var route in _railRoutes)
            {
                TryPlanRailPath(route.Stations, _reservedRail, out var path);
                if (path != null) foreach (int tile in path.Cells) _reservedRail.Add(tile);
                if (path == null || route.Path == null || !path.Cells.AsSpan().SequenceEqual(route.Path.Cells) ||
                    !path.StationSteps.AsSpan().SequenceEqual(route.Path.StationSteps) ||
                    !path.StopPositions.AsSpan().SequenceEqual(route.Path.StopPositions)) route.Path = path;
            }
            _railRouteVersion++;
        }

        internal bool TryCreateRailRoute(IReadOnlyList<int> stations, bool freight)
        {
            if (!CanAddRailRoute || !TryPlanRailRoute(stations, out var path)) return false;
            var copy = new int[stations.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = stations[i];
            var route = new RailRoute(_nextRailId++, freight, copy) { Path = path };
            _railRoutes.Add(route);
            TrackRouteEdit(route, removed: false);
            return true;
        }

        internal bool TryRemoveRailRoute(int id)
        {
            int index = _railRoutes.FindIndex(route => route.Id == id);
            if (index < 0 || IsBankrupt) return false;
            var route = _railRoutes[index];
            _railRoutes.RemoveAt(index);
            TrackRouteEdit(route, removed: true);
            return true;
        }

        private void TrackRouteEdit(RailRoute route, bool removed)
        {
            if (_undoSteps.Count == MaxUndoSteps) _undoSteps.RemoveAt(0);
            _undoSteps.Add(new UndoStep { RailRoute = route, RemovedRailRoute = removed });
            _railDirty = true;
            InvalidateTraffic();
        }

        private bool UndoRailRoute(UndoStep step)
        {
            if (step.RemovedRailRoute)
            {
                int index = _railRoutes.FindIndex(route => route.Id > step.RailRoute.Id);
                _railRoutes.Insert(index < 0 ? _railRoutes.Count : index, step.RailRoute);
            }
            else _railRoutes.Remove(step.RailRoute);
            _railDirty = true;
            InvalidateTraffic();
            return true;
        }

        private void WriteRailRoutes(CitySnapshot snapshot)
        {
            snapshot.nextRailRouteId = _nextRailId;
            if (_railRoutes.Count == 0) return;
            snapshot.railRoutes = new RailRouteData[_railRoutes.Count];
            for (int i = 0; i < _railRoutes.Count; i++)
            {
                var route = _railRoutes[i];
                var stations = new int[route.Stations.Count];
                for (int j = 0; j < stations.Length; j++) stations[j] = route.Stations[j];
                snapshot.railRoutes[i] = new RailRouteData { id = route.Id, freight = route.Freight, stations = stations };
            }
        }

        private bool RestoreRailRoutes(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < RailSchemaVersion) return true;
            _nextRailId = snapshot.nextRailRouteId == 0 ? 1 : snapshot.nextRailRouteId;
            if (_nextRailId < 1 || snapshot.railRoutes?.Length > MaxRailRoutes) return false;
            if (snapshot.railRoutes == null) return true;
            int previous = 0;
            foreach (var route in snapshot.railRoutes)
            {
                if (route == null || route.id <= previous || route.id >= _nextRailId ||
                    route.stations == null || route.stations.Length < 2 || route.stations.Length > MaxRailStations)
                    return false;
                var unique = new HashSet<int>();
                foreach (int station in route.stations)
                    if ((uint)station >= GridSize * GridSize || !unique.Add(station)) return false;
                _railRoutes.Add(new RailRoute(route.id, route.freight, (int[])route.stations.Clone()));
                previous = route.id;
            }
            _railDirty = true;
            return true;
        }
    }
}
