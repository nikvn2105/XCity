using System;
using System.Collections.Generic;

namespace XCity
{
    public sealed partial class CitySimulation
    {
        internal int RailRiders(int route) => _trafficResult != null &&
            _trafficResult.RailRiders.TryGetValue(route, out int count) ? count : 0;

        internal int RailDeliveries(int route) => _trafficResult != null &&
            _trafficResult.RailDeliveries.TryGetValue(route, out int count) ? count : 0;

        internal static int RailOperations(RailRoute route) => !route.Active ? 0 :
            RailTrainOperations(route.Engine, route.Wagons, route.Freight, route.Path.Length) +
            (route.SecondActive ? RailTrainOperations(route.SecondEngine, route.SecondWagons, route.Freight,
                route.SecondPath.Length) : 0);

        private void AddRailBudget(ref BudgetReport budget)
        {
            foreach (var route in RailRoutes)
            {
                if (!route.Active) continue;
                if (!route.Freight) budget.RailFares += RailRiders(route.Id) * RailFare;
                int operating = RailOperations(route);
                budget.RailOperations += operating;
                if (route.Freight) budget.FreightRailOperations += operating;
            }
        }

        private sealed partial class TrafficCalculation
        {
            private const int RailTruckLegCost = 240, FreightHandlingCost = 28, FreightRailStepCost = 3;

            private sealed class FreightLine
            {
                internal readonly int Id;
                internal readonly int[] Roads, Distances;
                internal readonly IReadOnlyList<int> Stations;
                internal readonly bool Managed;
                internal readonly int Capacity;
                internal int Remaining;

                internal FreightLine(RailRoute route, bool managed)
                {
                    Id = route.Id;
                    Managed = managed;
                    Capacity = route.Capacity;
                    Stations = route.Stations;
                    Distances = route.Path.StationSteps;
                    Roads = new int[route.Stations.Count];
                }
            }

            private readonly struct FreightOffer
            {
                internal readonly FreightLine Line;
                internal readonly int Shop, Cost, IngressCost, Order, Board, Exit;
                internal readonly int[] Ingress, Egress;

                internal FreightOffer(FreightLine line, int shop, int cost, int ingressCost, int order, int[] ingress, int[] egress, int board, int exit)
                {
                    Line = line;
                    Shop = shop;
                    Cost = cost;
                    IngressCost = ingressCost;
                    Order = order;
                    Ingress = ingress;
                    Egress = egress;
                    Board = board;
                    Exit = exit;
                }
            }

            private readonly List<FreightLine> _freightLines = new List<FreightLine>();
            private readonly List<int> _freightTerminals = new List<int>();
            private readonly Dictionary<int, List<(FreightLine Line, int Stop)>> _freightBoards =
                new Dictionary<int, List<(FreightLine, int)>>();
            private readonly Dictionary<int, List<(int Shop, int Cost, int[] Roads)>> _freightExits =
                new Dictionary<int, List<(int, int, int[])>>();
            private readonly HashSet<int> _freightExitLots = new HashSet<int>();
            private readonly HashSet<int> _portRailShops = new HashSet<int>();
            private readonly SortedSet<FreightOffer> _freightOffers = new SortedSet<FreightOffer>(
                Comparer<FreightOffer>.Create((a, b) =>
                {
                    int cost = a.Cost.CompareTo(b.Cost);
                    return cost != 0 ? cost : a.Order.CompareTo(b.Order);
                }));
            private int _freightTerminalIndex, _freightOfferOrder;
            private bool _freightTerminalSearching;

            private void PrepareRailFreight()
            {
                _freightLines.Clear();
                _freightTerminals.Clear();
                _freightBoards.Clear();
                _portRailShops.Clear();
                foreach (var shipment in _city.RailShipments)
                    if (shipment.portOrigin) _portRailShops.Add(shipment.shop);
                foreach (var route in _city.RailRoutes)
                {
                    if (!route.Freight || !route.Active) continue;
                    var line = new FreightLine(route, _city.UsesManagedRailFreight(route));
                    _freightLines.Add(line);
                    for (int i = 0; i < route.Stations.Count; i++)
                    {
                        if (line.Managed && !_city.CanPlanManagedFreight(route.Stations[i]))
                        {
                            line.Roads[i] = -1;
                            continue;
                        }
                        int road = _city.RailStationRoad(route.Stations[i]);
                        line.Roads[i] = road;
                        if (road < 0) continue;
                        if (!_freightBoards.TryGetValue(road, out var boards))
                        {
                            _freightTerminals.Add(road);
                            _freightBoards.Add(road, boards = new List<(FreightLine, int)>());
                        }
                        boards.Add((line, i));
                    }
                }
            }

            private void ResetRailFreightPass()
            {
                _freightTerminalIndex = _freightOfferOrder = 0;
                _freightTerminalSearching = false;
                _freightExits.Clear();
                _freightOffers.Clear();
                foreach (var line in _freightLines) line.Remaining = line.Capacity;
            }

            // Snapshot the directed last-mile truck legs within the existing traffic step budget.
            private bool AdvanceFreightTerminal(ref int searches)
            {
                if (!_freightTerminalSearching)
                {
                    if (searches == TrafficSearchesPerBatch) return false;
                    int terminal = _freightTerminals[_freightTerminalIndex];
                    _freightExits.Add(terminal, new List<(int, int, int[])>());
                    _freightExitLots.Clear();
                    BeginRoadSearch(terminal);
                    _freightTerminalSearching = true;
                    searches++;
                }
                if (_frontier.Count == 0 || _frontier[0].Cost > RailTruckLegCost)
                {
                    _frontier.Clear();
                    _freightTerminalSearching = false;
                    _freightTerminalIndex++;
                    return true;
                }
                var (state, cost) = Pop();
                if (cost != _distance[state]) return true;
                if (_cargoShops.TryGetValue(StateRoad(state), out var shops))
                {
                    int[] path = null;
                    foreach (int shop in shops)
                        if (_freightExitLots.Add(shop))
                            _freightExits[_freightTerminals[_freightTerminalIndex]].Add((shop, cost, path ??= CaptureTruckLeg(state)));
                }
                QueueRoadNeighbors(state, cost);
                return true;
            }

            private int[] CaptureTruckLeg(int state)
            {
                int length = 0;
                for (int cursor = state; cursor >= 0; cursor = _parent[cursor]) length++;
                var path = new int[length];
                for (int cursor = state; cursor >= 0; cursor = _parent[cursor]) path[--length] = StateRoad(cursor);
                return path;
            }

            private void QueueRailFreight(int state, int cost)
            {
                int port = _cargoSource.ManagedPort;
                if ((_imports && !_portInventories.ContainsKey(port)) || cost > RailTruckLegCost ||
                    !_freightBoards.TryGetValue(StateRoad(state), out var boards)) return;
                int[] ingress = null;
                foreach (var (line, board) in boards)
                {
                    if (line.Remaining == 0 || _imports && !line.Managed) continue;
                    for (int exit = 0; exit < line.Roads.Length; exit++)
                    {
                        if (exit == board || !_freightExits.TryGetValue(line.Roads[exit], out var shops)) continue;
                        int beforeDelivery = cost + FreightHandlingCost +
                            Math.Abs(line.Distances[exit] - line.Distances[board]) * FreightRailStepCost;
                        foreach (var (shop, delivery, road) in shops)
                        {
                            int total = beforeDelivery + delivery;
                            if (total > MaxCommuteCost || !CanTargetShop(shop)) continue;
                            if (Discovering)
                            {
                                if (_eligibleImportShops.Contains(shop)) continue;
                                ingress ??= CaptureTruckLeg(state);
                                foreach (var sourceLot in _cargoSource.Lots)
                                {
                                    if (!TryRailIngress(sourceLot.Road, ingress, cost, total, out _)) continue;
                                    _eligibleImportShops.Add(shop);
                                    break;
                                }
                                continue;
                            }
                            if (_imports && WatchingImportDemand)
                            {
                                ingress ??= CaptureTruckLeg(state);
                                if (TryRailIngress(_cargoSource.Lots[0].Road, ingress, cost, total, out _))
                                    _waitingShops.TryAdd(shop, port);
                            }
                            if (_cargoSource.Remaining == 0) continue;
                            _freightOffers.Add(new FreightOffer(line, shop, total, cost, _freightOfferOrder++,
                                ingress ??= CaptureTruckLeg(state), road, board, exit));
                        }
                    }
                }
            }

            private void VisitRailFreight()
            {
                FreightOffer offer = _freightOffers.Min;
                _freightOffers.Remove(offer);
                if (offer.Line.Remaining == 0 || !CanTargetShop(offer.Shop) ||
                    offer.Line.Managed && _pass != 0 && _result.RailFreightOffers.Count >= MaxRailShipments) return;
                CargoSource source = _cargoSource;
                int perLot = source.PerLot;
                for (int i = source.Cursor / perLot; i < source.Lots.Count; i++)
                {
                    var (lot, road) = source.Lots[i];
                    int assigned = _cargoAssigned.GetValueOrDefault(lot);
                    if (assigned >= perLot) continue;
                    if (!TryRailIngress(road, offer.Ingress, offer.IngressCost, offer.Cost, out int joinIndex)) continue;
                    int join = offer.Ingress[joinIndex];

                    // Assign one unit of the source's supply, train capacity and a store destination.
                    _cargoAssigned[lot] = assigned + 1;
                    while (source.Cursor < source.Count &&
                        _cargoAssigned.GetValueOrDefault(source.Lots[source.Cursor / perLot].Lot) == perLot)
                        source.Cursor += perLot;
                    source.Remaining--;
                    source.Used++;
                    CountReservedPortUse(source.ManagedPort, 1);
                    offer.Line.Remaining--;
                    FillCargoShop(offer.Shop);
                    for (int index = road; index != join; index = _localParent[index])
                        AddCargoFlow(index, 1, _localParent[index]);
                    AddTruckLeg(offer.Ingress, joinIndex);
                    AddTruckLeg(offer.Egress, 0);
                    ObserveTruckLeg(lot, offer.Shop, offer.Ingress, joinIndex, road);
                    ObserveTruckLeg(lot, offer.Shop, offer.Egress, 0);
                    if (_pass != 0)
                    {
                        _result.FreightTruckLegs += (road != offer.Ingress[offer.Ingress.Length - 1] ? 1 : 0) +
                            (offer.Egress.Length > 1 ? 1 : 0);
                        if (offer.Line.Managed)
                        {
                            _result.RailFreightOffers.Add(new RailShipment
                            {
                                route = offer.Line.Id, factory = lot, shop = offer.Shop,
                                portOrigin = _imports,
                                origin = offer.Line.Stations[offer.Board], destination = offer.Line.Stations[offer.Exit],
                                firstRoad = road, lastRoad = offer.Egress[offer.Egress.Length - 1]
                            });
                        }
                        else
                        {
                            _result.CargoStatus[lot] = _result.CargoStatus[offer.Shop] = CargoServed;
                            _result.DirectRailDeliveries++;
                            _result.RailDeliveries[offer.Line.Id] = offer.Line.Capacity - offer.Line.Remaining;
                        }
                    }
                    return;
                }
            }

            private bool TryRailIngress(int road, int[] ingress, int ingressCost, int totalCost, out int joinIndex)
            {
                int join = road, cost = 0;
                while ((joinIndex = Array.IndexOf(ingress, join)) < 0)
                {
                    cost += TravelCost(join);
                    join = _localParent[join];
                }
                for (int i = 0; i < joinIndex; i++) cost -= TravelCost(ingress[i]);
                return totalCost + cost <= MaxCommuteCost && ingressCost + cost <= RailTruckLegCost;
            }

            private void AddTruckLeg(int[] roads, int start)
            {
                for (int i = start; i < roads.Length; i++)
                    AddCargoFlow(roads[i], 1, i + 1 < roads.Length ? roads[i + 1] : -1);
            }
        }
    }
}
