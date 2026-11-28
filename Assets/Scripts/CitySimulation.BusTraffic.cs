using System;
using System.Collections.Generic;
using System.Text;

namespace XCity
{
    public sealed partial class CitySimulation
    {
        internal int BusRiders(int routeId) =>
            _trafficResult != null && _trafficResult.BusRiders.TryGetValue(routeId, out int riders) ? riders : 0;

        private void AddBusBudget(ref BudgetReport budget)
        {
            foreach (var route in BusRoutes)
            {
                if (route.Path == null) continue;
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

            private sealed class TransitLine
            {
                internal readonly int Id;
                internal readonly IReadOnlyList<int> Stops;
                internal readonly BusPath Path;
                internal readonly int[] CostAtStop;
                internal int RoundTripCost;
                internal int Riders;

                internal TransitLine(BusRoute route)
                {
                    Id = route.Id;
                    Stops = route.Stops;
                    Path = route.Path;
                    CostAtStop = new int[Stops.Count];
                }
            }

            private readonly List<TransitLine> _transit = new List<TransitLine>();
            private readonly Dictionary<int, List<(int Stop, int Distance)>> _busCatchment =
                new Dictionary<int, List<(int, int)>>();
            private readonly Dictionary<string, int> _busAccessIds = new Dictionary<string, int>(StringComparer.Ordinal);
            private readonly List<List<(int Stop, int Distance)>> _busAccess = new List<List<(int, int)>>();
            private readonly Dictionary<(int Road, int Access), int> _trafficGroups = new Dictionary<(int, int), int>();
            private readonly Dictionary<int, List<(int Line, int Board)>> _boarding = new Dictionary<int, List<(int, int)>>();
            private readonly Dictionary<int, List<(int Group, int Distance)>> _busJobs = new Dictionary<int, List<(int, int)>>();
            private readonly Dictionary<(int Destination, int Line), int> _offerCosts = new Dictionary<(int, int), int>();
            private readonly List<(int Destination, int Line, int Cost)> _busOffers = new List<(int, int, int)>();
            private readonly StringBuilder _accessKey = new StringBuilder();
            private int _busOffer, _busPass;

            private bool HasActiveBuses => _transit.Count != 0;
            private bool HasBusOffer => _busOffer < _busOffers.Count;
            private int NextBusOfferCost => _busOffers[_busOffer].Cost;

            private void PrepareBusCatchments()
            {
                _transit.Clear();
                _busCatchment.Clear();
                _busAccessIds.Clear();
                _busAccess.Clear();
                _busAccess.Add(null);
                _trafficGroups.Clear();
                _boarding.Clear();
                _busJobs.Clear();
                _busOffers.Clear();
                _busOffer = 0;
                _busPass = -1;

                foreach (var route in _city.BusRoutes)
                {
                    if (route.Path == null) continue;
                    int line = _transit.Count;
                    _transit.Add(new TransitLine(route));
                    for (int board = 0; board < route.Stops.Count; board++)
                    {
                        int stop = route.Stops[board];
                        if (!_boarding.TryGetValue(stop, out var lines))
                        {
                            lines = new List<(int, int)>();
                            _boarding.Add(stop, lines);
                            IndexBusCatchment(stop);
                        }
                        lines.Add((line, board));
                    }
                }
            }

            private void IndexBusCatchment(int stop)
            {
                int sx = stop / GridSize, sz = stop % GridSize;
                for (int x = Math.Max(0, sx - BusCatchment); x < GridSize && x <= sx + BusCatchment; x++)
                {
                    int remaining = BusCatchment - Math.Abs(x - sx);
                    for (int z = Math.Max(0, sz - remaining); z < GridSize && z <= sz + remaining; z++)
                    {
                        int index = CellIndex(x, z);
                        if (!_busCatchment.TryGetValue(index, out var stops))
                        {
                            stops = new List<(int, int)>();
                            _busCatchment.Add(index, stops);
                        }
                        stops.Add((stop, Math.Abs(x - sx) + Math.Abs(z - sz)));
                    }
                }
            }

            private int GetTrafficCluster(int road, int lot)
            {
                int accessId = 0;
                bool existing = _clusterByRoad.TryGetValue(road, out int previous);
                if (!HasActiveBuses)
                {
                    if (existing) return previous;
                }
                else
                {
                    if (_busCatchment.TryGetValue(lot, out var stops))
                    {
                        _accessKey.Clear();
                        foreach (var (stop, distance) in stops) _accessKey.Append(stop).Append('/').Append(distance).Append(';');
                        string key = _accessKey.ToString();
                        if (!_busAccessIds.TryGetValue(key, out accessId))
                        {
                            accessId = _busAccess.Count;
                            _busAccessIds.Add(key, accessId);
                            _busAccess.Add(stops);
                        }
                    }
                    if (_trafficGroups.TryGetValue((road, accessId), out int group)) return group;
                    _trafficGroups.Add((road, accessId), _clusters.Count);
                }
                int id = _clusters.Count;
                _clusterByRoad[road] = id;
                _clusters.Add(new Cluster { Road = road, NextAtRoad = existing ? previous : -1, BusAccess = accessId });
                return id;
            }

            private void StartBusPass()
            {
                if (!HasActiveBuses || _busPass == _pass || _pass >= 2) return;
                _busPass = _pass;
                _busOffers.Clear();
                _busOffer = 0;
                for (int group = 0; group < _clusters.Count; group++)
                {
                    Cluster cluster = _clusters[group];
                    if (_pass > 0)
                    {
                        cluster.BusBoarded = cluster.BusHired = 0;
                        _clusters[group] = cluster;
                    }
                    else if (cluster.Jobs != 0 && cluster.BusAccess != 0)
                    {
                        foreach (var access in _busAccess[cluster.BusAccess])
                        {
                            if (!_busJobs.TryGetValue(access.Stop, out var groups))
                            {
                                groups = new List<(int, int)>();
                                _busJobs.Add(access.Stop, groups);
                            }
                            groups.Add((group, access.Distance));
                        }
                    }
                }
                foreach (var line in _transit)
                {
                    int time = 0, stop = 0;
                    line.Riders = 0;
                    for (int step = 0; step < line.Path.Roads.Length; step++)
                    {
                        if (stop < line.Stops.Count && line.Path.StopSteps[stop] == step)
                        {
                            line.CostAtStop[stop++] = time;
                            time += BusStopCostInTravelTime;
                        }
                        int road = line.Path.Roads[step];
                        time += BusTravelCost + TravelCost(road) - RoadStepCost;
                        // A bus uses one road slot per departure wave, regardless of its passenger count.
                        AddFlow(road, CommuteWaves);
                        if (_pass == 1)
                        {
                            _result.BusRoadLoad.TryGetValue(road, out int busFlow);
                            _result.BusRoadLoad[road] = busFlow + CommuteWaves;
                        }
                    }
                    line.RoundTripCost = time;
                }
            }

            private void StartBusSearch(int source)
            {
                _busOffers.Clear();
                _busOffer = 0;
                Cluster cluster = _clusters[source];
                if (cluster.Workers == 0 || cluster.BusAccess == 0) return;
                _offerCosts.Clear();
                foreach (var (stop, startWalk) in _busAccess[cluster.BusAccess])
                foreach (var (lineIndex, board) in _boarding[stop])
                {
                    TransitLine line = _transit[lineIndex];
                    if (line.Riders >= BusCapacity) continue;
                    for (int exit = 0; exit < line.Stops.Count; exit++)
                    {
                        if (exit == board || !_busJobs.TryGetValue(line.Stops[exit], out var jobs)) continue;
                        int ride = line.CostAtStop[exit] - line.CostAtStop[board];
                        if (ride <= 0) ride += line.RoundTripCost;
                        int costBeforeArrival = BusWaitCost + Math.Min(24, line.RoundTripCost / 30) + startWalk * BusWalkCost + ride;
                        foreach (var (destination, endWalk) in jobs)
                        {
                            int cost = costBeforeArrival + endWalk * BusWalkCost;
                            if (cost > MaxCommuteCost || UnfilledJobs(_clusters[destination]) == 0) continue;
                            var key = (destination, lineIndex);
                            if (!_offerCosts.TryGetValue(key, out int previous) || cost < previous)
                                _offerCosts[key] = cost;
                        }
                    }
                }
                foreach (var offer in _offerCosts)
                    _busOffers.Add((offer.Key.Destination, offer.Key.Line, offer.Value));
                _busOffers.Sort((a, b) =>
                {
                    int cost = a.Cost.CompareTo(b.Cost);
                    if (cost != 0) return cost;
                    int job = a.Destination.CompareTo(b.Destination);
                    return job != 0 ? job : a.Line.CompareTo(b.Line);
                });
            }

            private void VisitBusOffer()
            {
                var (destination, lineIndex, cost) = _busOffers[_busOffer++];
                TransitLine line = _transit[lineIndex];
                int count = Math.Min(_workers, Math.Min(BusCapacity - line.Riders, UnfilledJobs(_clusters[destination])));
                if (count == 0) return;
                AssignCommuters(destination, count, cost, bus: true);
                line.Riders += count;
                if (_pass == 1) _result.BusRiders[line.Id] = line.Riders;
            }
        }
    }
}
