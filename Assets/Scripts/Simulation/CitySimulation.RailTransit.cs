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
        public byte engine, wagons, secondEngine, secondWagons;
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
        internal RailPath Path, SecondPath, SecondQuote;
        internal int SecondQuoteVersion = -1;
        internal RailEngine Engine, SecondEngine;
        internal byte Wagons, SecondWagons;
        internal bool Active => Path != null && Engine != RailEngine.None;
        internal bool SecondActive => Active && SecondPath != null && HasSecond;
        internal bool HasSecond => SecondEngine != RailEngine.None;
        internal int Capacity => CitySimulation.RailTrainCapacity(Engine, Wagons, Freight) +
            (SecondActive ? CitySimulation.RailTrainCapacity(SecondEngine, SecondWagons, Freight) : 0);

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
        private readonly Dictionary<int, RoadConnections> _reservedRailEdges = new Dictionary<int, RoadConnections>();
        private readonly HashSet<int> _reservedRailStops = new HashSet<int>();
        private readonly HashSet<int> _railCrossings = new HashSet<int>();
        private int _nextRailId = 1, _railRouteVersion;
        private bool _railDirty;
        internal int RailRouteVersion { get { RefreshRailRoutes(); return _railRouteVersion; } }
        internal IReadOnlyList<RailRoute> RailRoutes { get { RefreshRailRoutes(); return _railRoutes; } }
        internal bool IsSharedRailCrossing(int tile) { RefreshRailRoutes(); return _railCrossings.Contains(tile); }
        internal bool CanAddRailRoute => !IsBankrupt && _railRoutes.Count < MaxRailRoutes && _nextRailId < int.MaxValue;

        internal bool IsRailStation(int index) => (uint)index < GridSize * GridSize &&
            _cells[index / GridSize, index % GridSize].Model == BuildingModel.RailStation;

        internal int RailStationRoad(int station)
        {
            if (!IsRailStation(station)) return -1;
            int x = station / GridSize, z = station % GridSize;
            var facing = _cells[x, z].RailStationFacing;
            if (facing != RoadConnections.None)
            {
                int road = StationAccess(x, z, facing, rail: false);
                return road >= 0 ? road : RailYardRoad(station);
            }
            var access = Roads.GetAccess(x, z);
            for (int d = 0; d < 4; d++)
                if (((int)access & (1 << d)) != 0) return station + RailGraph.Step(d, GridSize);
            return -1;
        }

        internal int RailStationTrack(int station)
        {
            if (!IsRailStation(station)) return -1;
            int x = station / GridSize, z = station % GridSize;
            var facing = _cells[x, z].RailStationFacing;
            if (_cells[x, z].RailStationLayout == 0)
                return facing == RoadConnections.None ? AdjacentRail(x, z) : StationAccess(x, z, facing, rail: true);
            int first = ConnectedThroughTrack(x, z, facing, 0);
            return first >= 0 ? first : ConnectedThroughTrack(x, z, facing, 1);
        }

        private int ConnectedThroughTrack(int x, int z, RoadConnections facing, int track)
        {
            var a = RailStationTile(x, z, facing, track * 3);
            var b = RailStationTile(x, z, facing, track * 3 + 2);
            var first = RailGraph.Direction(Math.Sign(a.X - b.X), Math.Sign(a.Z - b.Z));
            if ((RailExits(CellIndex(a.X, a.Z)) & first) == 0 &&
                (RailExits(CellIndex(b.X, b.Z)) & RailGraph.Opposite(first)) == 0) return -1;
            var middle = RailStationTile(x, z, facing, track * 3 + 1);
            return CellIndex(middle.X, middle.Z);
        }

        private (int First, int Second) RailStationTracks(int station)
        {
            if (!IsRailStation(station)) return (-1, -1);
            int x = station / GridSize, z = station % GridSize;
            CityCell cell = _cells[x, z];
            return cell.RailStationLayout == 0 ? (RailStationTrack(station), -1) :
                (ConnectedThroughTrack(x, z, cell.RailStationFacing, 0),
                    ConnectedThroughTrack(x, z, cell.RailStationFacing, 1));
        }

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
            var links = TrackLinks(x, z);
            if (links == RoadConnections.None) return RoadConnections.None;
            RoadConnections exits = RoadConnections.None;
            for (int d = 0; d < 4; d++)
            {
                var side = (RoadConnections)(1 << d);
                if ((links & side) == 0) continue;
                int nx = x + (d == 0 ? -1 : d == 1 ? 1 : 0), nz = z + (d == 2 ? -1 : d == 3 ? 1 : 0);
                if ((TrackLinks(nx, nz) & RailGraph.Opposite(side)) != 0)
                    exits |= side;
            }
            return exits;
        }

        private RoadConnections TrackLinks(int x, int z) =>
            !IsInBounds(x, z) ? RoadConnections.None : _cells[x, z].Type == CellType.Rail ?
                _cells[x, z].RailLinks : ThroughStationTrack(x, z);

        private void TrackRailAccess(CellType type, CityCell previous, CityCell current)
        {
            if (type is CellType.Rail or CellType.RailPlatform || previous.Type is CellType.Rail or CellType.RailPlatform ||
                current.Model == BuildingModel.RailStation || previous.Model == BuildingModel.RailStation ||
                _railRoutes.Count != 0 && (type == CellType.Road || previous.Type == CellType.Road))
                _railDirty = true;
        }

        internal bool TryQuoteRail(IReadOnlyList<(int X, int Z)> points, out int cost, bool paired = false) =>
            TryPrepareRail(points, paired, out _, out cost);

        private bool TryPrepareRail(IReadOnlyList<(int X, int Z)> points, bool paired,
            out Dictionary<int, RoadConnections> tiles, out int cost)
        {
            cost = 0;
            tiles = null;
            if (IsBankrupt) return false;
            var proposed = new Dictionary<int, RoadConnections>();
            if (!AddPath(points)) return false;
            if (paired)
            {
                var parallel = new List<(int, int)>();
                if (!RailGraph.TryParallel(points, parallel) || !AddPath(parallel)) return false;
            }
            foreach (int tile in proposed.Keys)
                if (_cells[tile / GridSize, tile % GridSize].Type == CellType.Empty) cost += RailTileCost;
            tiles = proposed;
            return true;

            bool AddPath(IReadOnlyList<(int X, int Z)> path)
            {
                if (path == null || path.Count < 2 || path.Count > MaxRailLength) return false;
                for (int i = 0; i < path.Count; i++)
                {
                    var (x, z) = path[i];
                    if (!IsInBounds(x, z) || !IsBuildable(x, z, CellType.Rail) ||
                        !CanBuildUnderHighway(x, z, CellType.Rail)) return false;
                    CityCell cell = _cells[x, z];
                    var links = RoadConnections.None;
                    if (i > 0)
                    {
                        links = RailGraph.Direction(path[i - 1].X - x, path[i - 1].Z - z);
                        if (links == RoadConnections.None) return false;
                    }
                    if (i + 1 < path.Count)
                        links |= RailGraph.Direction(path[i + 1].X - x, path[i + 1].Z - z);
                    if (cell.Type is not (CellType.Empty or CellType.Rail))
                    {
                        if ((i != 0 && i != path.Count - 1) || (ThroughStationTrack(x, z) & links) != links)
                            return false;
                        var outside = i == 0 ? path[1] : path[i - 1];
                        if (ResolveRailStation(CellIndex(x, z)) == ResolveRailStation(CellIndex(outside.X, outside.Z)))
                            return false;
                    }
                    if (!cell.RailCurve.IsDefault && cell.RailCurve.entry != 0 && cell.RailCurve.exit != 0 &&
                        (links & ~cell.RailLinks) != 0) return false;
                    if (!proposed.TryAdd(CellIndex(x, z), links)) return false;
                }
                return true;
            }
        }

        internal bool TryBuildRail(IReadOnlyList<(int X, int Z)> points, bool paired = false)
        {
            if (!TryPrepareRail(points, paired, out var tiles, out int cost) || cost > Money) return false;
            return CommitRail(tiles, cost);
        }

        internal bool TryQuoteRailCurve(RoadSegment curve, out List<(int X, int Z)> path, out int cost) =>
            TryPrepareRailCurve(curve, out path, out _, out _, out cost);

        private bool TryPrepareRailCurve(RoadSegment curve, out List<(int X, int Z)> path, out RailCurveSpan[] spans,
            out Dictionary<int, RoadConnections> tiles, out int cost)
        {
            tiles = null;
            cost = 0;
            if (!RailGraph.TryCurve(curve, GridSize, out path, out spans) ||
                !TryPrepareRail(path, paired: false, out tiles, out cost)) return false;
            for (int i = 0; i < path.Count; i++)
            {
                var (x, z) = path[i];
                CityCell existing = _cells[x, z];
                if (existing.Type is not (CellType.Empty or CellType.Rail) ||
                    (i > 0 && i + 1 < path.Count && (existing.RailLinks & ~spans[i].Links) != 0)) return false;
                if (existing.RailCurve.IsDefault) continue;
                if (!RailGraph.TryJoinCurves(existing.RailCurve, spans[i], out var joined) ||
                    (existing.RailLinks & ~joined.Links) != 0) return false;
                spans[i] = joined;
            }
            return true;
        }

        internal bool TryBuildRailCurve(RoadSegment curve)
        {
            if (!TryPrepareRailCurve(curve, out var path, out var spans, out var tiles, out int cost) || cost > Money)
                return false;
            var geometry = new Dictionary<int, RailCurveSpan>(path.Count);
            for (int i = 0; i < path.Count; i++)
                geometry.Add(CellIndex(path[i].X, path[i].Z), spans[i]);
            return CommitRail(tiles, cost, geometry);
        }

        private bool CommitRail(Dictionary<int, RoadConnections> tiles, int cost, Dictionary<int, RailCurveSpan> geometry = null)
        {
            int before = Money;
            var changed = new List<(int X, int Z, CityCell Cell)>();
            foreach (var tile in tiles)
            {
                int x = tile.Key / GridSize, z = tile.Key % GridSize;
                CityCell previous = _cells[x, z];
                if (previous.Type is not (CellType.Empty or CellType.Rail)) continue;
                var links = previous.RailLinks | tile.Value;
                var span = geometry != null && geometry.TryGetValue(tile.Key, out var shape) ? shape : previous.RailCurve;
                if (previous.Type == CellType.Rail && previous.RailLinks == links && geometry == null) continue;
                changed.Add((x, z, previous));
                _cells[x, z] = new CityCell { Type = CellType.Rail, RailLinks = links, RailCurve = span };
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
            return TryPlanRailPath(stations, out path);
        }

        private bool TryPlanRailPath(IReadOnlyList<int> stations, out RailPath path, RailPath separateFrom = null)
        {
            path = null;
            if (stations == null || stations.Count < 2 || stations.Count > MaxRailStations) return false;
            var unavailable = new HashSet<int>(_reservedRailStops);
            if (separateFrom != null) unavailable.UnionWith(separateFrom.Cells);
            var steps = new int[stations.Count];
            var cells = new List<int>();
            var candidates = new (int First, int Second)[stations.Count];
            for (int i = 0; i < stations.Count; i++)
            {
                if (RailStationRoad(stations[i]) < 0) return false;
                candidates[i] = RailStationTracks(stations[i]);
                if (candidates[i].First < 0 && candidates[i].Second < 0) return false;
            }
            int attempts = 0;
            var positions = new float[steps.Length];
            if (!Select(0, -1)) return false;

            bool Select(int stationIndex, int previous)
            {
                if (stationIndex == candidates.Length) return CheckStops();
                if (++attempts > 64) return false;
                var (first, second) = candidates[stationIndex];
                return Connect(first) || Connect(second);

                bool Connect(int rail)
                {
                    if (rail < 0 || unavailable.Contains(rail)) return false;
                    int start = cells.Count;
                    bool connected = stationIndex == 0 || RailGraph.TryAppendPath(previous, rail, GridSize,
                        AvailableRailExits, unavailable, cells, MaxRailLength + 1);
                    if (stationIndex == 0) cells.Add(rail);
                    var reserved = new List<int>();
                    if (connected)
                    {
                        for (int j = Math.Max(0, start - 1); j < cells.Count - 1; j++)
                            if (unavailable.Add(cells[j])) reserved.Add(cells[j]);
                        steps[stationIndex] = cells.Count - 1;
                        if (Select(stationIndex + 1, rail)) return true;
                    }
                    foreach (int tile in reserved) unavailable.Remove(tile);
                    cells.RemoveRange(start, cells.Count - start);
                    return false;
                }
            }
            bool CheckStops()
            {
                int last = cells.Count - 1;
                if (last <= 2 * RailGraph.PlatformOffset) return false;
                for (int i = 0; i < steps.Length; i++)
                {
                    int station = stations[i];
                    positions[i] = _cells[station / GridSize, station % GridSize].RailStationLayout != 0 ? steps[i] :
                        Math.Max(RailGraph.PlatformOffset, Math.Min(last - RailGraph.PlatformOffset, steps[i]));
                    if (i > 0 && positions[i] <= positions[i - 1]) return false;
                    for (int j = RailGraph.FirstCrossingStep(positions[i]); j <= RailGraph.LastCrossingStep(positions[i]); j++)
                        if ((uint)j < cells.Count && _reservedRailEdges.ContainsKey(cells[j])) return false;
                }
                return true;
            }

            path = new RailPath(cells.ToArray(), steps, positions);
            return true;
        }

        private RoadConnections AvailableRailExits(int tile)
        {
            _reservedRailEdges.TryGetValue(tile, out var reserved);
            return RailExits(tile) & ~reserved;
        }

        private void RefreshRailRoutes()
        {
            if (!_railDirty) return;
            _railDirty = false;
            _reservedRailEdges.Clear();
            _reservedRailStops.Clear();
            _railCrossings.Clear();
            foreach (var route in _railRoutes)
            {
                TryPlanRailPath(route.Stations, out var path);
                if (path != null) ReserveRail(path);
                if (!SameRailPath(path, route.Path)) route.Path = path;
            }
            foreach (var route in _railRoutes)
            {
                RailPath path = null;
                if (route.HasSecond && route.Active && TryPlanRailPath(route.Stations, out path, route.Path)) ReserveRail(path);
                if (!SameRailPath(path, route.SecondPath)) route.SecondPath = path;
            }
            _railRouteVersion++;
        }

        private static bool SameRailPath(RailPath a, RailPath b) => a == b || a != null && b != null &&
            a.Cells.AsSpan().SequenceEqual(b.Cells) && a.StationSteps.AsSpan().SequenceEqual(b.StationSteps) &&
            a.StopPositions.AsSpan().SequenceEqual(b.StopPositions);

        private void ReserveRail(RailPath path)
        {
            for (int i = 0; i < path.Cells.Length; i++)
            {
                int tile = path.Cells[i];
                if (_reservedRailEdges.TryGetValue(tile, out var edges)) _railCrossings.Add(tile);
                if (i > 0) edges |= RailGraph.Direction(tile, path.Cells[i - 1], GridSize);
                if (i < path.Length) edges |= RailGraph.Direction(tile, path.Cells[i + 1], GridSize);
                _reservedRailEdges[tile] = edges;
            }
            foreach (float stop in path.StopPositions)
                for (int i = RailGraph.FirstCrossingStep(stop); i <= RailGraph.LastCrossingStep(stop); i++)
                    if ((uint)i < path.Cells.Length) _reservedRailStops.Add(path.Cells[i]);
        }

        internal bool RailStationAcceptsRoute(int station, bool freight)
        {
            if (!IsRailStation(station)) return false;
            byte layout = _cells[station / GridSize, station % GridSize].RailStationLayout;
            return layout == 0 || layout == (freight ? 2 : 1);
        }

        internal bool TryCreateRailRoute(IReadOnlyList<int> stations, bool freight)
        {
            if (!CanAddRailRoute || !TryPlanRailRoute(stations, out var path)) return false;
            foreach (int station in stations)
                if (!RailStationAcceptsRoute(station, freight)) return false;
            var copy = new int[stations.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = stations[i];
            var route = new RailRoute(_nextRailId++, freight, copy) { Path = path, Engine = InitialRailEngine(copy) };
            _railRoutes.Add(route);
            TrackRouteEdit(route, removed: false);
            return true;
        }

        internal bool TryRemoveRailRoute(int id)
        {
            int index = _railRoutes.FindIndex(route => route.Id == id);
            if (index < 0 || IsBankrupt || HasRailShipments(id)) return false;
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
                snapshot.railRoutes[i] = new RailRouteData
                {
                    id = route.Id, freight = route.Freight, stations = stations, engine = (byte)route.Engine, wagons = route.Wagons,
                    secondEngine = (byte)route.SecondEngine, secondWagons = route.SecondWagons
                };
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
                var engine = snapshot.schemaVersion < RailStockSchemaVersion ? RailEngine.Legacy : (RailEngine)route.engine;
                byte wagons = snapshot.schemaVersion < RailStockSchemaVersion ? (byte)0 : route.wagons;
                if (engine > RailEngine.Heavy || (engine is RailEngine.None or RailEngine.Legacy
                    ? wagons != 0 : wagons < 1 || wagons > RailWagonLimit(engine))) return false;
                var second = (RailEngine)route.secondEngine;
                if (second == RailEngine.None ? route.secondWagons != 0 :
                    snapshot.schemaVersion < RailSecondConsistSchemaVersion || engine == RailEngine.None ||
                    route.secondWagons < 1 || route.secondWagons > RailWagonLimit(second)) return false;
                _railRoutes.Add(new RailRoute(route.id, route.freight, (int[])route.stations.Clone())
                {
                    Engine = engine,
                    Wagons = wagons,
                    SecondEngine = second,
                    SecondWagons = route.secondWagons
                });
                previous = route.id;
            }
            _railDirty = true;
            return true;
        }
    }
}
