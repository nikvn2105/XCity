using System;
using System.Collections.Generic;
using System.Text;

namespace XCity
{
    public sealed partial class CitySimulation
    {
        internal int BusRiders(int routeId) =>
            _trafficResult != null && _trafficResult.BusRiders.TryGetValue(routeId, out int riders) ? riders : 0;

        internal int TransferRiders(bool metro, int routeId) =>
            _trafficResult != null ? _trafficResult.TransferRiders.GetValueOrDefault((metro, routeId)) : 0;

        private void AddBusBudget(ref BudgetReport budget)
        {
            foreach (var route in BusRoutes)
            {
                if (!route.Active) continue;
                budget.BusFares += BusRiders(route.Id) * BusFare;
                budget.BusOperations += BusUpkeep;
            }
        }

        private sealed partial class TrafficCalculation
        {
            private const int BusWalkCost = 8;
            private const int BusTravelCost = 7;
            private const int BusWaitCost = 14;
            private const int BusStopCostInTravelTime = 4;
            private const int MetroTravelCost = 3;
            private const int MetroWaitCost = 20;
            private const int MetroStopCostInTravelTime = 6;
            private const int TransferWalkLimit = 3;

            private sealed class TransitLine
            {
                internal readonly int Id;
                internal readonly IReadOnlyList<int> Stops;
                internal readonly BusPath BusPath;
                internal readonly MetroPath MetroPath;
                internal readonly RailPath RailPath;
                internal readonly int[] CostAtStop;
                internal int RoundTripCost;
                internal int Riders;
                internal bool IsMetro => MetroPath != null;
                internal bool IsRail => RailPath != null;
                internal bool IsRailBased => IsMetro || IsRail;
                internal readonly int RailCapacity;
                internal int Capacity => IsRail ? RailCapacity : IsMetro ? MetroCapacity : BusCapacity;

                internal TransitLine(BusRoute route)
                {
                    Id = route.Id;
                    Stops = route.Stops;
                    BusPath = route.Path;
                    CostAtStop = new int[Stops.Count];
                }

                internal TransitLine(MetroRoute route)
                {
                    Id = route.Id;
                    Stops = route.Stations;
                    MetroPath = route.Path;
                    CostAtStop = new int[Stops.Count];
                }

                internal TransitLine(RailRoute route)
                {
                    Id = route.Id;
                    Stops = route.Stations;
                    RailPath = route.Path;
                    RailCapacity = route.Capacity;
                    CostAtStop = new int[Stops.Count];
                }
            }

            private readonly struct TransitOffer
            {
                internal readonly int Destination, Line, Cost, Board, Exit;
                internal readonly int Connection, ConnectionBoard, ConnectionExit;

                internal TransitOffer(int destination, int line, int cost, int board, int exit,
                    int connection = -1, int connectionBoard = -1, int connectionExit = -1)
                {
                    Destination = destination;
                    Line = line;
                    Cost = cost;
                    Board = board;
                    Exit = exit;
                    Connection = connection;
                    ConnectionBoard = connectionBoard;
                    ConnectionExit = connectionExit;
                }
            }

            private readonly List<TransitLine> _transit = new List<TransitLine>();
            private readonly Dictionary<int, List<(int Stop, int Distance)>> _transitCatchment =
                new Dictionary<int, List<(int, int)>>();
            private readonly Dictionary<string, int> _transitAccessIds = new Dictionary<string, int>(StringComparer.Ordinal);
            private readonly List<List<(int Stop, int Distance)>> _transitAccess = new List<List<(int, int)>>();
            private readonly Dictionary<(int Road, int Access, bool Parking), int> _trafficGroups = new Dictionary<(int, int, bool), int>();
            private readonly Dictionary<int, List<(int Line, int Board)>> _boarding = new Dictionary<int, List<(int, int)>>();
            private readonly Dictionary<int, List<(int Group, int Distance)>> _transitJobs = new Dictionary<int, List<(int, int)>>();
            private readonly Dictionary<(int Destination, int Line, int Connection), TransitOffer> _offerCosts =
                new Dictionary<(int, int, int), TransitOffer>();
            private readonly List<TransitOffer> _transitOffers = new List<TransitOffer>();
            private readonly StringBuilder _accessKey = new StringBuilder();
            private int _transitOffer, _transitPass;

            private bool HasActiveTransit => _transit.Count != 0;
            private bool HasTransitOffer => _transitOffer < _transitOffers.Count;
            private int NextTransitOfferCost => _transitOffers[_transitOffer].Cost;

            private void PrepareTransitCatchments()
            {
                _transit.Clear();
                _transitCatchment.Clear();
                _transitAccessIds.Clear();
                _transitAccess.Clear();
                _transitAccess.Add(null);
                _trafficGroups.Clear();
                _boarding.Clear();
                _transitJobs.Clear();
                _transitOffers.Clear();
                _transitOffer = 0;
                _transitPass = -1;

                foreach (var route in _city.BusRoutes)
                    if (route.Active) IndexTransitLine(new TransitLine(route), BusCatchment);
                foreach (var route in _city.MetroRoutes)
                    if (route.Active) IndexTransitLine(new TransitLine(route), MetroCatchment);
                foreach (var route in _city.RailRoutes)
                    if (route.Active && !route.Freight) IndexTransitLine(new TransitLine(route), RailCatchment);
            }

            private void IndexTransitLine(TransitLine route, int radius)
            {
                int line = _transit.Count;
                _transit.Add(route);
                for (int board = 0; board < route.Stops.Count; board++)
                {
                    int stop = route.Stops[board];
                    if (!_boarding.TryGetValue(stop, out var lines))
                    {
                        lines = new List<(int, int)>();
                        _boarding.Add(stop, lines);
                        IndexTransitCatchment(stop, radius);
                    }
                    lines.Add((line, board));
                }
            }

            private void IndexTransitCatchment(int stop, int radius)
            {
                int sx = stop / GridSize, sz = stop % GridSize;
                for (int x = Math.Max(0, sx - radius); x < GridSize && x <= sx + radius; x++)
                {
                    int remaining = radius - Math.Abs(x - sx);
                    for (int z = Math.Max(0, sz - remaining); z < GridSize && z <= sz + remaining; z++)
                    {
                        int index = CellIndex(x, z);
                        if (!_transitCatchment.TryGetValue(index, out var stops))
                        {
                            stops = new List<(int, int)>();
                            _transitCatchment.Add(index, stops);
                        }
                        stops.Add((stop, Math.Abs(x - sx) + Math.Abs(z - sz)));
                    }
                }
            }

            private int GetTrafficCluster(int road, int lot, bool parking)
            {
                int accessId = 0;
                bool existing = _clusterByRoad.TryGetValue(road, out int previous);
                if (!HasActiveTransit && _trafficScale == 1)
                {
                    if (existing) return previous;
                }
                else
                {
                    if (_transitCatchment.TryGetValue(lot, out var stops))
                    {
                        _accessKey.Clear();
                        foreach (var (stop, distance) in stops) _accessKey.Append(stop).Append('/').Append(distance).Append(';');
                        string key = _accessKey.ToString();
                        if (!_transitAccessIds.TryGetValue(key, out accessId))
                        {
                            accessId = _transitAccess.Count;
                            _transitAccessIds.Add(key, accessId);
                            _transitAccess.Add(stops);
                        }
                    }
                    if (_trafficGroups.TryGetValue((road, accessId, parking), out int group)) return group;
                    _trafficGroups.Add((road, accessId, parking), _clusters.Count);
                }
                int id = _clusters.Count;
                _clusterByRoad[road] = id;
                _clusters.Add(new Cluster { Road = road, NextAtRoad = existing ? previous : -1, TransitAccess = accessId, Parking = parking });
                return id;
            }

            private void StartTransitPass()
            {
                if (!HasActiveTransit || _transitPass == _pass || _pass >= 2) return;
                _transitPass = _pass;
                _transitOffers.Clear();
                _transitOffer = 0;
                for (int group = 0; group < _clusters.Count; group++)
                {
                    Cluster cluster = _clusters[group];
                    if (_pass > 0)
                    {
                        cluster.TransitBoarded = cluster.TransitHired = 0;
                        _clusters[group] = cluster;
                    }
                    else if (cluster.Jobs != 0 && cluster.TransitAccess != 0)
                    {
                        foreach (var access in _transitAccess[cluster.TransitAccess])
                        {
                            if (!_transitJobs.TryGetValue(access.Stop, out var groups))
                            {
                                groups = new List<(int, int)>();
                                _transitJobs.Add(access.Stop, groups);
                            }
                            groups.Add((group, access.Distance));
                        }
                    }
                }
                foreach (var line in _transit)
                {
                    line.Riders = 0;
                    if (line.IsRailBased)
                    {
                        for (int i = 0; i < line.Stops.Count; i++)
                            line.CostAtStop[i] = line.IsRail
                                ? line.RailPath.StationSteps[i] * 3 + i * 7
                                : line.MetroPath.StationDistances[i] * MetroTravelCost + i * MetroStopCostInTravelTime;
                        line.RoundTripCost = 2 * line.CostAtStop[line.Stops.Count - 1];
                        continue;
                    }
                    int time = 0, stop = 0;
                    for (int step = 0; step < line.BusPath.Roads.Length; step++)
                    {
                        if (stop < line.Stops.Count && line.BusPath.StopSteps[stop] == step)
                        {
                            line.CostAtStop[stop++] = time;
                            time += BusStopCostInTravelTime;
                        }
                        int road = line.BusPath.Roads[step];
                        int heading = step == 0 ? RoadEditRules.NoHeading : line.BusPath.Directions[step - 1];
                        time += BusTravelCost + TravelCost(road, heading) - RoadStepCost;
                        // A bus uses one road slot per departure wave, regardless of its passenger count.
                        AddFlow(road, CommuteWaves);
                        if (_pass == 1)
                        {
                            _result.BusRoadLoad.TryGetValue(road, out int busFlow);
                            _result.BusRoadLoad[road] = busFlow + CommuteWaves;
                            var inspection = Inspection;
                            if (inspection != null && road == inspection.Road)
                                inspection.AddBus(line.BusPath.Directions[step], CommuteWaves * _trafficScale);
                        }
                    }
                    line.RoundTripCost = time;
                }
            }

            private void StartTransitSearch(int source)
            {
                _transitOffers.Clear();
                _transitOffer = 0;
                Cluster cluster = _clusters[source];
                if (cluster.Workers == 0 || cluster.TransitAccess == 0) return;
                _offerCosts.Clear();
                foreach (var (stop, startWalk) in _transitAccess[cluster.TransitAccess])
                foreach (var (lineIndex, board) in _boarding[stop])
                {
                    TransitLine line = _transit[lineIndex];
                    if (line.Riders >= line.Capacity) continue;
                    for (int exit = 0; exit < line.Stops.Count; exit++)
                    {
                        if (exit == board) continue;
                        int costToStop = TransitLegCost(line, board, exit) + startWalk * BusWalkCost;
                        int station = line.Stops[exit];
                        AddTransitDestinations(station, costToStop, lineIndex, board, exit);
                        if (line.IsRail || costToStop >= MaxCommuteCost ||
                            !_transitCatchment.TryGetValue(station, out var nearbyStops)) continue;
                        foreach (var (otherStop, walk) in nearbyStops)
                        {
                            if (walk > TransferWalkLimit) continue;
                            foreach (var (otherIndex, otherBoard) in _boarding[otherStop])
                            {
                                TransitLine other = _transit[otherIndex];
                                if (other.IsRail || line.IsMetro == other.IsMetro || other.Riders >= other.Capacity) continue;
                                for (int otherExit = 0; otherExit < other.Stops.Count; otherExit++)
                                {
                                    if (otherExit == otherBoard) continue;
                                    int cost = costToStop + walk * BusWalkCost + TransitLegCost(other, otherBoard, otherExit);
                                    AddTransitDestinations(other.Stops[otherExit], cost, lineIndex, board, exit,
                                        otherIndex, otherBoard, otherExit);
                                }
                            }
                        }
                    }
                }
                foreach (var offer in _offerCosts.Values)
                    _transitOffers.Add(offer);
                _transitOffers.Sort((a, b) =>
                {
                    int cost = a.Cost.CompareTo(b.Cost);
                    if (cost != 0) return cost;
                    int job = a.Destination.CompareTo(b.Destination);
                    if (job != 0) return job;
                    int transfers = (a.Connection >= 0).CompareTo(b.Connection >= 0);
                    if (transfers != 0) return transfers;
                    int first = a.Line.CompareTo(b.Line);
                    return first != 0 ? first : a.Connection.CompareTo(b.Connection);
                });
            }

            private static int TransitLegCost(TransitLine line, int board, int exit)
            {
                int ride = line.CostAtStop[exit] - line.CostAtStop[board];
                if (line.IsRailBased) ride = Math.Abs(ride);
                else if (ride <= 0) ride += line.RoundTripCost;
                int wait = line.IsRail ? 30 : line.IsMetro ? MetroWaitCost : BusWaitCost;
                return wait + Math.Min(24, line.RoundTripCost / 30) + ride;
            }

            private void AddTransitDestinations(int stop, int costToStop, int line, int board, int exit,
                int connection = -1, int connectionBoard = -1, int connectionExit = -1)
            {
                if (costToStop > MaxCommuteCost || !_transitJobs.TryGetValue(stop, out var jobs)) return;
                foreach (var (destination, endWalk) in jobs)
                {
                    int cost = costToStop + endWalk * BusWalkCost;
                    if (cost > MaxCommuteCost || UnfilledJobs(_clusters[destination]) == 0) continue;
                    var key = (destination, line, connection);
                    if (!_offerCosts.TryGetValue(key, out var previous) || cost < previous.Cost)
                        _offerCosts[key] = new TransitOffer(destination, line, cost, board, exit,
                            connection, connectionBoard, connectionExit);
                }
            }

            private void VisitTransitOffer()
            {
                var offer = _transitOffers[_transitOffer++];
                TransitLine line = _transit[offer.Line];
                TransitLine connection = offer.Connection >= 0 ? _transit[offer.Connection] : null;
                int count = Math.Min(_workers, Math.Min(line.Capacity - line.Riders, UnfilledJobs(_clusters[offer.Destination])));
                if (connection != null) count = Math.Min(count, connection.Capacity - connection.Riders);
                if (count == 0) return;
                AssignCommuters(offer.Destination, count, offer.Cost, transit: true);
                AddTransitBoarding(line, offer.Board, offer.Exit, count, connection != null);
                if (connection != null)
                    AddTransitBoarding(connection, offer.ConnectionBoard, offer.ConnectionExit, count, transfer: true);
            }

            private void AddTransitBoarding(TransitLine line, int board, int exit, int count, bool transfer)
            {
                line.Riders += count;
                if (_pass != 1) return;
                if (transfer)
                {
                    var key = (line.IsMetro, line.Id);
                    _result.TransferRiders[key] = _result.TransferRiders.GetValueOrDefault(key) + count;
                }
                if (line.IsRail) _result.RailRiders[line.Id] = line.Riders;
                else if (line.IsMetro)
                {
                    _result.MetroRiders[line.Id] = line.Riders;
                    AddMetroStationUsage(line.Stops[board], count);
                    AddMetroStationUsage(line.Stops[exit], count);
                }
                else _result.BusRiders[line.Id] = line.Riders;
            }

            private void AddMetroStationUsage(int station, int count)
            {
                _result.MetroStationUsage.TryGetValue(station, out int usage);
                _result.MetroStationUsage[station] = usage + count;
            }
        }
    }
}
