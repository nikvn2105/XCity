using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal sealed class BusRouteData
    {
        public int id;
        public int[] stops;
        public bool legacyDepot;
    }

    internal sealed class BusRoute
    {
        internal readonly int Id;
        internal readonly IReadOnlyList<int> Stops;
        internal BusPath Path { get; set; }
        internal bool LegacyDepot { get; set; }
        internal BusDepotConnection Depot { get; set; }
        internal bool Active => Path != null && (LegacyDepot || Depot != null);
        internal bool NeedsDepot => Path != null && !Active;
        internal int InterruptedLeg { get; set; } = -1;

        internal BusRoute(int id, int[] stops)
        {
            Id = id;
            Stops = Array.AsReadOnly(stops);
        }
    }

    internal sealed class BusPath
    {
        // One road cell and its outgoing direction per step. The last step returns to the first cell.
        internal readonly int[] Roads;
        internal readonly int[] Directions;
        internal readonly int[] StopSteps;
        // -1 ends the trip; a departure prefix is only traversed once.
        internal readonly int LoopStart;

        internal BusPath(int[] roads, int[] directions, int[] stopSteps, int loopStart = 0)
        {
            Roads = roads;
            Directions = directions;
            StopSteps = stopSteps;
            LoopStart = loopStart;
        }
    }

    public sealed partial class CitySimulation
    {
        internal const int BusStopCost = 150;
        internal const int MaxBusRoutes = 24;
        internal const int MaxBusStopsPerRoute = 12;
        internal const int BusCapacity = 24;
        internal const int BusFare = 1;
        internal const int BusUpkeep = 36;
        internal const int BusCatchment = 5;
        private const int MaxBusRouteSteps = 1024;
        private const int MaxBusTurnDetour = 24;
        private readonly List<BusRoute> _busRoutes = new List<BusRoute>();
        private readonly List<int> _busPathScratch = new List<int>();
        private bool _busPathsDirty = true;
        private int _nextBusRouteId = 1;

        private int _busStopCount;
        internal int BusStopVersion { get; private set; }
        internal int BusRouteVersion { get; private set; }
        internal IReadOnlyList<BusRoute> BusRoutes
        {
            get
            {
                RefreshBusPaths();
                return _busRoutes;
            }
        }

        internal bool CanAddBusRoute => !IsBankrupt && _busRoutes.Count < MaxBusRoutes && _nextBusRouteId < int.MaxValue - 1;

        internal bool IsBusStop(int index) => index >= 0 && index < GridSize * GridSize &&
            _cells[index / GridSize, index % GridSize].Model == BuildingModel.BusStop;

        internal bool TryCreateBusRoute(IReadOnlyList<int> stops)
        {
            if (!CanAddBusRoute || !TryPlanBusPath(stops, closed: true, out var path)) return false;
            var copy = new int[stops.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = stops[i];
            _busRoutes.Add(new BusRoute(_nextBusRouteId++, copy) { Path = path });
            _busPathsDirty = true;
            InvalidateTraffic();
            return true;
        }

        internal bool TryRemoveBusRoute(int id)
        {
            for (int i = 0; i < _busRoutes.Count; i++)
            {
                if (_busRoutes[i].Id != id) continue;
                _busRoutes.RemoveAt(i);
                _busPathsDirty = true;
                InvalidateTraffic();
                return true;
            }
            return false;
        }

        private void TrackBusAccess(int x, int z, CellType type, CityCell previous, CityCell current)
        {
            if (type == CellType.Road || previous.Type == CellType.Road ||
                previous.Model == BuildingModel.BusStop || current.Model == BuildingModel.BusStop)
                _busPathsDirty = true;
            if ((previous.Model == BuildingModel.BusStop) == (current.Model == BuildingModel.BusStop)) return;
            _busStopCount += current.Model == BuildingModel.BusStop ? 1 : -1;
            BusStopVersion++;
            // The stop tile and its boarding tile may belong to different chunks.
            if (FindBusBoarding(CellIndex(x, z), out int road, out _))
                RoadEditChanged?.Invoke(road / GridSize, road % GridSize);
        }

        private void RefreshBusPaths()
        {
            if (!_busPathsDirty) return;
            _busPathsDirty = false;
            var routesPerDepot = _busDepots.Count == 0 ? null : new Dictionary<int, int>();
            foreach (var route in _busRoutes)
            {
                TryPlanBusPath(route.Stops, closed: true, out var path, out int leg);
                route.InterruptedLeg = leg;
                if (route.Path == null || path == null ||
                    !route.Path.Roads.AsSpan().SequenceEqual(path.Roads) ||
                    !route.Path.Directions.AsSpan().SequenceEqual(path.Directions) ||
                    !route.Path.StopSteps.AsSpan().SequenceEqual(path.StopSteps))
                    route.Path = path;
                var depot = path == null || routesPerDepot == null ? null : FindDepot(path, routesPerDepot);
                if (depot != null)
                {
                    routesPerDepot.TryGetValue(depot.Depot, out int count);
                    routesPerDepot[depot.Depot] = count + 1;
                    if (route.Depot != null && route.Depot.Depot == depot.Depot && route.Depot.Gate == depot.Gate &&
                        route.Depot.ReturnGate == depot.ReturnGate &&
                        route.Depot.Departure.AsSpan().SequenceEqual(depot.Departure))
                        continue;
                }
                route.Depot = depot;
            }
            BusRouteVersion++;
        }

        internal bool TryPlanBusPath(IReadOnlyList<int> stops, bool closed, out BusPath path) =>
            TryPlanBusPath(stops, closed, out path, out _);

        internal bool TryPlanBusPath(IReadOnlyList<int> stops, bool closed, out BusPath path, out int interruptedLeg)
        {
            path = null;
            interruptedLeg = -1;
            if (stops == null || stops.Count < 2 || stops.Count > MaxBusStopsPerRoute) return false;
            var access = new int[stops.Count];
            var headings = new RoadConnections[stops.Count];
            for (int i = 0; i < stops.Count; i++)
            {
                if (!TryGetBusBoarding(stops[i], out access[i], out headings[i]))
                {
                    interruptedLeg = Math.Max(0, i - 1);
                    return false;
                }
                for (int j = 0; j < i; j++)
                    if (stops[j] == stops[i] || access[j] == access[i])
                    {
                        interruptedLeg = i - 1;
                        return false;
                    }
            }

            int legs = closed ? stops.Count : stops.Count - 1;
            var legSteps = new int[legs][];
            int length = 0;
            for (int i = 0; i < legs; i++)
            {
                if (!FindLeg(i, RoadConnections.All, RoadConnections.All) || length + _busPathScratch.Count > MaxBusRouteSteps)
                {
                    interruptedLeg = i;
                    return false;
                }
                legSteps[i] = _busPathScratch.ToArray();
                length += legSteps[i].Length;
            }

            if (closed)
            {
                for (int i = 0; i < legs; i++)
                {
                    int[] previous = legSteps[(i + legs - 1) % legs];
                    int[] next = legSteps[(i + 1) % legs];
                    int[] current = legSteps[i];
                    int returnDirection = previous[previous.Length - 1] ^ 1;
                    if (current[0] != returnDirection) continue;

                    var departures = RoadConnections.All & ~(RoadConnections)(1 << returnDirection);
                    var arrivals = RoadConnections.All & ~(RoadConnections)(1 << (next[0] ^ 1));
                    if (!FindLeg(i, departures, arrivals)) continue;
                    int extra = _busPathScratch.Count - current.Length;
                    if (extra > MaxBusTurnDetour || length + extra > MaxBusRouteSteps) continue;
                    legSteps[i] = _busPathScratch.ToArray();
                    length += extra;
                }
            }

            if (Roads.UsesDirectedRoads)
                for (int i = closed ? 0 : 1; i < legs; i++)
                {
                    int from = access[i], to = access[(i + 1) % stops.Count];
                    int previousLeg = (i + legs - 1) % legs;
                    int[] previous = legSteps[previousLeg];
                    int approach = previous[previous.Length - 1];
                    int beforeStop = from - BusRoadStep(approach);
                    int beforeHeading = previous.Length >= 2 ? previous[previous.Length - 2] :
                        (closed || previousLeg > 0 ? LastHeading((previousLeg + legs - 1) % legs) : -1);
                    int arrival = Roads.NextArrival(beforeStop / GridSize, beforeStop % GridSize, beforeHeading, approach);
                    var exits = Roads.GetVehicleTurns(from / GridSize, from % GridSize, arrival);
                    if (((int)exits & (1 << legSteps[i][0])) != 0) continue;
                    // A restriction at a boarding tile also applies between two consecutive legs.
                    var arrivals = RoadConnections.All;
                    if (closed || i + 1 < legs)
                    {
                        int nextExit = legSteps[(i + 1) % legs][0];
                        for (int d = 0; d < 4; d++)
                            if (((int)Roads.GetVehicleTurns(to / GridSize, to % GridSize, d) & (1 << nextExit)) == 0)
                                arrivals &= ~(RoadConnections)(1 << d);
                    }
                    if (!FindLeg(i, exits, arrivals) || length + _busPathScratch.Count - legSteps[i].Length > MaxBusRouteSteps)
                    {
                        interruptedLeg = i;
                        return false;
                    }
                    length += _busPathScratch.Count - legSteps[i].Length;
                    legSteps[i] = _busPathScratch.ToArray();
                }

            var cells = new int[length];
            var directions = new int[length];
            var offsets = new int[stops.Count];
            int step = 0;
            for (int i = 0; i < legs; i++)
            {
                int road = access[i];
                offsets[i] = step;
                foreach (int direction in legSteps[i])
                {
                    cells[step] = road;
                    directions[step++] = direction;
                    road += BusRoadStep(direction);
                }
            }
            if (!closed) offsets[stops.Count - 1] = step;
            path = new BusPath(cells, directions, offsets);
            return true;

            int LastHeading(int leg) => legSteps[leg][legSteps[leg].Length - 1];

            bool FindLeg(int leg, RoadConnections departures, RoadConnections arrivals)
            {
                int next = (leg + 1) % stops.Count;
                int from = access[leg], to = access[next];
                return Roads.TryFindPath(from / GridSize, from % GridSize, to / GridSize, to % GridSize,
                    _busPathScratch, departures & headings[leg], arrivals & headings[next]) && _busPathScratch.Count != 0;
            }
        }

        // Re-derived on road changes and on load. Ties use the same W/E/S/N order as other access rules.
        internal bool TryGetBusBoarding(int stop, out int boardingRoad, out RoadConnections headings)
        {
            if (IsBusStop(stop)) return FindBusBoarding(stop, out boardingRoad, out headings);
            boardingRoad = -1;
            headings = RoadConnections.None;
            return false;
        }

        private bool FindBusBoarding(int stop, out int boardingRoad, out RoadConnections headings)
        {
            boardingRoad = -1;
            headings = RoadConnections.None;
            var access = Roads.GetAccess(stop / GridSize, stop % GridSize);
            int bestScore = 0;
            for (int dir = 0; dir < 4; dir++)
            {
                var side = (RoadConnections)(1 << dir);
                if ((access & side) == 0) continue;
                int road = stop + BusRoadStep(dir);
                int x = road / GridSize, z = road % GridSize;
                RoadConnections links = Roads.GetConnections(x, z);
                if (links == RoadConnections.None) continue;
                RoadConnections median = Roads.GetAvenueMedian(x, z);
                // From the stop, the access step heads toward the median. The other side is not a curb.
                if (median != RoadConnections.None && side != median) continue;
                RoadConnections longitudinal = links & ~median;
                bool straight = longitudinal == BridgeAlongX || longitudinal == BridgeAlongZ;
                bool intersection = median != RoadConnections.None && Roads.IsAvenueCrossing(x, z);
                int score = straight && !intersection ? 2 : 1;
                if (score <= bestScore) continue;
                bestScore = score;
                boardingRoad = road;
                headings = median == RoadConnections.None ? RoadConnections.All : RoadGraph.AvenueForward(median);
            }
            return boardingRoad >= 0;
        }

        // A paired avenue has a separate passing lane. The grid bay needs a straight
        // curb with room for the two tapers, away from crossings and slopes.
        internal RoadConnections BusBaySide(int x, int z, bool ignoreDisabled = false)
        {
            if (!IsInBounds(x, z) || _busStopCount == 0) return RoadConnections.None;
            CityCell road = _cells[x, z];
            if (road.Type != CellType.Road || road.IsBridge || road.OverpassAxis != RoadConnections.None ||
                road.RoadType is not (RoadType.Street or RoadType.OneWay or RoadType.Boulevard) ||
                !Roads.IsStraight(x, z) || SegmentAt(x, z) != 0 || WorldTerrain.IsSlope(x, z) || HasCrosswalk(x, z) ||
                (!ignoreDisabled && (Roads.GetEdit(x, z) & RoadEditRules.DisableBusBay) != 0)) return RoadConnections.None;

            int index = CellIndex(x, z);
            var links = Roads.GetConnections(x, z);
            for (int dir = 0; dir < 4; dir++)
            {
                var side = (RoadConnections)(1 << dir);
                if ((links & side) != 0) continue;
                if (road.RoadType == RoadType.OneWay && road.OneWayExit != (RoadConnections)(1 << (VehicleLaneRules.RightOf(dir) ^ 1)))
                    continue;
                var (dx, dz) = SignalOffset(side);
                if (IsInBounds(x + dx, z + dz) &&
                    TryGetBusBoarding(index + BusRoadStep(dir), out int boarding, out _) && boarding == index)
                    return side;
            }
            return RoadConnections.None;
        }

        internal bool CanBoardInBusBay(int x, int z, int heading) =>
            VehicleLaneRules.IsBusBayOnRight(BusBaySide(x, z), heading);

        private static int BusRoadStep(int direction) =>
            direction switch { 0 => -GridSize, 1 => GridSize, 2 => -1, _ => 1 };

        private void WriteBusRoutes(CitySnapshot snapshot)
        {
            snapshot.nextBusRouteId = _nextBusRouteId;
            if (_busRoutes.Count == 0) return;
            snapshot.busRoutes = new BusRouteData[_busRoutes.Count];
            for (int i = 0; i < _busRoutes.Count; i++)
            {
                var route = _busRoutes[i];
                var stops = new int[route.Stops.Count];
                for (int j = 0; j < stops.Length; j++) stops[j] = route.Stops[j];
                snapshot.busRoutes[i] = new BusRouteData { id = route.Id, stops = stops, legacyDepot = route.LegacyDepot };
            }
        }

        private bool RestoreBusRoutes(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < 19 || snapshot.busRoutes == null || snapshot.busRoutes.Length == 0)
            {
                if (snapshot.schemaVersion >= 19) _nextBusRouteId = Math.Max(1, snapshot.nextBusRouteId);
                return _nextBusRouteId < int.MaxValue;
            }
            if (snapshot.busRoutes.Length > MaxBusRoutes || snapshot.nextBusRouteId >= int.MaxValue) return false;
            int lastId = 0;
            foreach (var route in snapshot.busRoutes)
            {
                if (route == null || route.id <= lastId || route.id >= snapshot.nextBusRouteId ||
                    route.stops == null || route.stops.Length < 2 || route.stops.Length > MaxBusStopsPerRoute)
                    return false;
                var seen = new HashSet<int>();
                foreach (int stop in route.stops)
                    if (stop < 0 || stop >= GridSize * GridSize || !seen.Add(stop)) return false;
                _busRoutes.Add(new BusRoute(route.id, (int[])route.stops.Clone())
                {
                    LegacyDepot = _busDepots.Count == 0 && (snapshot.schemaVersion < TransportLotsSchemaVersion || route.legacyDepot)
                });
                lastId = route.id;
            }
            _nextBusRouteId = snapshot.nextBusRouteId;
            return true;
        }
    }
}
