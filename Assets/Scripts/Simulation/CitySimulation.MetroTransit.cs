using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal sealed class MetroRouteData
    {
        public int id;
        public int[] stations;
    }

    internal sealed class MetroPath
    {
        internal readonly int[] Cells, StationDistances;
        internal int Length => Cells.Length - 1;

        internal MetroPath(int[] cells, int[] stationDistances)
        {
            Cells = cells;
            StationDistances = stationDistances;
        }
    }

    internal sealed class MetroRoute
    {
        internal readonly int Id;
        internal readonly IReadOnlyList<int> Stations;
        internal readonly MetroPath Path;
        internal bool Active;

        internal MetroRoute(int id, int[] stations, MetroPath path)
        {
            Id = id;
            Stations = Array.AsReadOnly(stations);
            Path = path;
        }
    }

    public sealed partial class CitySimulation
    {
        internal const int MetroStationCost = 1200;
        internal const int MetroTunnelCost = 40;
        internal const int MetroCatchment = 8;
        internal const int MetroCapacity = 120;
        internal const int MetroFare = 1;
        internal const int MaxMetroRoutes = 12;
        internal const int MaxMetroStationsPerRoute = 12;
        private const int MaxMetroRouteLength = 512;
        // Local 5d builds wrote metro data with schema 25 before pedestrian streets reached main.
        private const int MetroSchemaVersion = 25;
        private readonly List<MetroRoute> _metroRoutes = new List<MetroRoute>();
        private int _nextMetroRouteId = 1, _metroRouteVersion;
        private bool _metroAccessDirty;

        internal int MetroRouteVersion
        {
            get { RefreshMetroAccess(); return _metroRouteVersion; }
        }

        internal IReadOnlyList<MetroRoute> MetroRoutes
        {
            get { RefreshMetroAccess(); return _metroRoutes; }
        }

        internal bool CanAddMetroRoute => !IsBankrupt && _metroRoutes.Count < MaxMetroRoutes &&
            _nextMetroRouteId < int.MaxValue - 1;

        internal static bool IsTransitStop(BuildingModel model) =>
            model is BuildingModel.BusStop or BuildingModel.MetroStation or BuildingModel.RailStation;

        internal bool IsMetroStation(int index) => index >= 0 && index < GridSize * GridSize &&
            _cells[index / GridSize, index % GridSize].Model == BuildingModel.MetroStation;

        internal bool HasMetroAccess(int index) =>
            IsMetroStation(index) && Roads.HasRoadAccess(index / GridSize, index % GridSize);

        private void TrackMetroAccess(CellType type, CityCell previous, CityCell current)
        {
            bool stationChanged = previous.Model != current.Model &&
                (previous.Model == BuildingModel.MetroStation || current.Model == BuildingModel.MetroStation);
            if (stationChanged) _metroRouteVersion++;
            if (stationChanged || type == CellType.Road || previous.Type == CellType.Road)
                _metroAccessDirty = true;
        }

        internal static int MetroOperations(MetroRoute route) => route.Active ? 120 + 2 * route.Path.Length : 0;

        internal bool TryPlanMetroPath(IReadOnlyList<int> stations, out MetroPath path) =>
            TryBuildMetroPath(stations, requireAccess: true, out path);

        private bool TryBuildMetroPath(IReadOnlyList<int> stations, bool requireAccess, out MetroPath path)
        {
            path = null;
            if (stations == null || stations.Count < 2 || stations.Count > MaxMetroStationsPerRoute) return false;
            var distances = new int[stations.Count];
            for (int i = 0; i < stations.Count; i++)
            {
                int station = stations[i];
                if (station < 0 || station >= GridSize * GridSize || (requireAccess && !HasMetroAccess(station)))
                    return false;
                for (int j = 0; j < i; j++)
                    if (stations[j] == station) return false;
                if (i == 0) continue;
                int previous = stations[i - 1];
                distances[i] = distances[i - 1] + Math.Abs(station / GridSize - previous / GridSize) +
                    Math.Abs(station % GridSize - previous % GridSize);
                if (distances[i] > MaxMetroRouteLength) return false;
            }

            // Each leg uses the same bend in either direction. Surface cells are independent.
            var cells = new int[distances[distances.Length - 1] + 1];
            for (int i = 1; i < stations.Count; i++)
            {
                int a = stations[i - 1], b = stations[i];
                bool reverse = a > b;
                int start = Math.Min(a, b), end = Math.Max(a, b);
                int x = start / GridSize, z = start % GridSize;
                int endX = end / GridSize, endZ = end % GridSize;
                int offset = reverse ? distances[i] : distances[i - 1], step = reverse ? -1 : 1;
                cells[offset] = start;
                while (x != endX)
                {
                    x++;
                    offset += step;
                    cells[offset] = CellIndex(x, z);
                }
                while (z != endZ)
                {
                    z += Math.Sign(endZ - z);
                    offset += step;
                    cells[offset] = CellIndex(x, z);
                }
            }
            path = new MetroPath(cells, distances);
            return true;
        }

        internal bool TryCreateMetroRoute(IReadOnlyList<int> stations)
        {
            if (!CanAddMetroRoute || !TryPlanMetroPath(stations, out var path)) return false;
            int cost = path.Length * MetroTunnelCost;
            if (Money < cost) return false;
            var copy = new int[stations.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = stations[i];
            var route = new MetroRoute(_nextMetroRouteId++, copy, path) { Active = true };
            _metroRoutes.Add(route);
            int before = Money;
            Money -= cost;
            PushMetroUndo(route, removed: false, spent: before - Money);
            MetroRoutesChanged();
            return true;
        }

        internal bool TryRemoveMetroRoute(int id)
        {
            int index = _metroRoutes.FindIndex(route => route.Id == id);
            if (index < 0 || IsBankrupt) return false;
            MetroRoute route = _metroRoutes[index];
            _metroRoutes.RemoveAt(index);
            PushMetroUndo(route, removed: true, spent: 0);
            MetroRoutesChanged();
            return true;
        }

        private void PushMetroUndo(MetroRoute route, bool removed, int spent)
        {
            if (_undoSteps.Count == MaxUndoSteps) _undoSteps.RemoveAt(0);
            _undoSteps.Add(new UndoStep { MetroRoute = route, RemovedMetroRoute = removed, Spent = spent });
        }

        private bool UndoMetroRoute(UndoStep step)
        {
            if (step.RemovedMetroRoute)
            {
                int index = _metroRoutes.FindIndex(route => route.Id > step.MetroRoute.Id);
                _metroRoutes.Insert(index < 0 ? _metroRoutes.Count : index, step.MetroRoute);
                _metroAccessDirty = true;
            }
            else _metroRoutes.Remove(step.MetroRoute);
            Money += step.Spent;
            MetroRoutesChanged();
            return true;
        }

        private void MetroRoutesChanged()
        {
            _metroRouteVersion++;
            InvalidateTraffic();
        }

        private void RefreshMetroAccess()
        {
            if (!_metroAccessDirty) return;
            _metroAccessDirty = false;
            bool changed = false;
            foreach (var route in _metroRoutes)
            {
                bool available = true;
                foreach (int station in route.Stations)
                    if (!HasMetroAccess(station))
                    {
                        available = false;
                        break;
                    }
                if (route.Active == available) continue;
                route.Active = available;
                changed = true;
            }
            // TrackCell already invalidated traffic before this refresh.
            if (changed) _metroRouteVersion++;
        }

        private void WriteMetroRoutes(CitySnapshot snapshot)
        {
            snapshot.nextMetroRouteId = _nextMetroRouteId;
            if (_metroRoutes.Count == 0) return;
            snapshot.metroRoutes = new MetroRouteData[_metroRoutes.Count];
            for (int i = 0; i < _metroRoutes.Count; i++)
            {
                var route = _metroRoutes[i];
                var stations = new int[route.Stations.Count];
                for (int j = 0; j < stations.Length; j++) stations[j] = route.Stations[j];
                snapshot.metroRoutes[i] = new MetroRouteData { id = route.Id, stations = stations };
            }
        }

        private bool RestoreMetroRoutes(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < MetroSchemaVersion) return true;
            int next = snapshot.nextMetroRouteId == 0 ? 1 : snapshot.nextMetroRouteId;
            if (next < 1 || next == int.MaxValue || snapshot.metroRoutes?.Length > MaxMetroRoutes) return false;
            if (snapshot.metroRoutes != null)
            {
                int lastId = 0;
                foreach (var route in snapshot.metroRoutes)
                {
                    if (route == null || route.id <= lastId || route.id >= next ||
                        !TryBuildMetroPath(route.stations, requireAccess: false, out var path)) return false;
                    _metroRoutes.Add(new MetroRoute(route.id, (int[])route.stations.Clone(), path));
                    lastId = route.id;
                }
            }
            _nextMetroRouteId = next;
            _metroAccessDirty = true;
            return true;
        }
    }
}
