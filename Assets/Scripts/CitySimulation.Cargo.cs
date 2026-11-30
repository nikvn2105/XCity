using System;
using System.Collections.Generic;

namespace XCity
{
    public sealed partial class CitySimulation
    {
        public const int CargoExportIncome = 2;
        internal const int CargoMaxRoadTiles = MaxCommuteCost / RoadStepCost;
        private const int CargoTaxWithShortage = 75;
        private const int TruckCarEquivalent = 2;
        private const int HarborImportCapacity = 8;

        public bool NeedsCargoDelivery(int x, int z) => CargoShortageAt(x, z, CellType.Commercial);
        public bool CannotShipCargo(int x, int z) => CargoShortageAt(x, z, CellType.Industrial);
        public int CargoExports => (_trafficResult?.CargoExports ?? 0) + _portExportsBySea;

        private bool CargoShortageAt(int x, int z, CellType type) =>
            _trafficResult != null && IsInBounds(x, z) && _cells[x, z].Type == type && _cells[x, z].Level > 0 &&
            _trafficResult.CargoStatus[CellIndex(x, z)] == CargoUnserved;

        internal int CargoTaxPercent(int x, int z) =>
            NeedsCargoDelivery(x, z) || CannotShipCargo(x, z) ? CargoTaxWithShortage : 100;

        internal int GetCargoTraffic(int x, int z) =>
            _trafficResult != null && IsInBounds(x, z) && _cells[x, z].Type == CellType.Road &&
            _trafficResult.CargoRoads.TryGetValue(CellIndex(x, z), out CargoRoad road) ? road.Trips : 0;

        internal RoadConnections GetCargoExits(int x, int z, out int vehicleShare)
        {
            vehicleShare = 0;
            if (_trafficResult == null || !IsInBounds(x, z) || _cells[x, z].Type != CellType.Road ||
                !_trafficResult.CargoRoads.TryGetValue(CellIndex(x, z), out CargoRoad road)) return RoadConnections.None;
            vehicleShare = road.VehicleShare;
            return road.Exits & Roads.GetVehicleExits(x, z);
        }

        private const byte CargoUnserved = 1;
        private const byte CargoServed = 2;

        private struct CargoRoad
        {
            internal int Trips, VehicleShare;
            internal RoadConnections Exits;
        }

        private sealed partial class TrafficCalculation
        {
            private sealed class CargoSource
            {
                internal readonly int Road, PerLot, ManagedPort;
                internal readonly List<(int Lot, int Road)> Lots = new List<(int, int)>();
                internal int Count, Remaining, Cursor;

                internal CargoSource(int road, int perLot, int managedPort)
                {
                    Road = road;
                    PerLot = perLot;
                    ManagedPort = managedPort;
                }
            }

            private readonly List<CargoSource> _factories = new List<CargoSource>();
            private readonly List<CargoSource> _ports = new List<CargoSource>();
            private readonly Dictionary<(int Road, bool Port, int Managed), CargoSource> _cargoBySource =
                new Dictionary<(int, bool, int), CargoSource>();
            private readonly Dictionary<int, List<int>> _cargoShops = new Dictionary<int, List<int>>();
            private readonly HashSet<int> _cargoHarbors = new HashSet<int>();
            private readonly Dictionary<int, List<int>> _managedPortRoads = new Dictionary<int, List<int>>();
            private readonly Dictionary<int, int> _portExports = new Dictionary<int, int>();
            private readonly Dictionary<int, (int Imports, int Space)> _portInventories = new Dictionary<int, (int, int)>();
            private readonly List<(int State, int Port)> _exportOptions = new List<(int, int)>();
            private readonly HashSet<int> _seenExportPorts = new HashSet<int>();
            private readonly Dictionary<int, int> _waitingShops = new Dictionary<int, int>();
            private readonly HashSet<int> _filledShops = new HashSet<int>();
            private int _cargoSourceIndex, _shopCount, _shopsLeft, _exportRoad;
            private bool _cargoStage, _imports;
            private CargoSource _cargoSource;

            private bool HasCargo => (_factories.Count != 0 && (_shopCount != 0 || _ports.Count != 0)) ||
                (_ports.Count != 0 && _shopCount != 0);
            private int CargoClusterCount => _cargoBySource.Count;

            private void ResetCargo()
            {
                _cargoStage = _imports = false;
                _cargoSource = null;
                _cargoSourceIndex = _shopCount = _shopsLeft = 0;
                _factories.Clear();
                _ports.Clear();
                _cargoBySource.Clear();
                _cargoShops.Clear();
                _cargoHarbors.Clear();
                _managedPortRoads.Clear();
                _portExports.Clear();
                _portInventories.Clear();
                _filledShops.Clear();
                _waitingShops.Clear();
                _cargoAssigned.Clear();
            }

            private void CollectCargo(int lot, CityCell cell, int road)
            {
                if (cell.Level == 0) return;
                bool shop = cell.Type == CellType.Commercial;
                bool factory = cell.Type == CellType.Industrial;
                bool managed = cell.Model == BuildingModel.CargoPort;
                bool port = managed || cell.Model == BuildingModel.Harbor;
                if (!shop && !factory && !port) return;

                if (!port) _result.CargoStatus[lot] = CargoUnserved;
                bool hasYard = managed && _city.HasPortYards(lot);
                if (road < 0 || managed && !hasYard && !_city.TryPortApproach(lot / GridSize, lot % GridSize,
                    cell.Model, cell.LotTurns, false, out _, out _)) return;
                if (shop)
                {
                    if (!_cargoShops.TryGetValue(road, out var shops))
                        _cargoShops.Add(road, shops = new List<int>());
                    shops.Add(lot);
                    _shopCount++;
                    return;
                }

                int representative = Representative(road);
                int perLot = managed ? CargoPortRate : port ? HarborImportCapacity : 1;
                var key = (representative, port, managed ? lot : -1);
                if (!_cargoBySource.TryGetValue(key, out CargoSource source))
                {
                    source = new CargoSource(representative, perLot, key.Item3);
                    _cargoBySource.Add(key, source);
                    (port ? _ports : _factories).Add(source);
                }

                source.Lots.Add((lot, road));
                source.Count += perLot;
                if (managed)
                {
                    if (hasYard)
                    {
                        var (imports, exports, capacity) = _city.PortYardInventory(lot);
                        _portInventories.Add(lot, (imports - _city.ReservedPortRailImports(lot), capacity - imports - exports));
                    }
                    if (!_managedPortRoads.TryGetValue(road, out var ports))
                        _managedPortRoads.Add(road, ports = new List<int>());
                    ports.Add(lot);
                }
                else if (port) _cargoHarbors.Add(road);
            }

            private void StartCargoPass()
            {
                ResetRailFreightPass();
                _cargoStage = true;
                _imports = false;
                _cargoSource = null;
                _cargoSourceIndex = 0;
                _shopsLeft = _shopCount;
                _filledShops.Clear();
                _waitingShops.Clear();
                _cargoAssigned.Clear();
                _portExports.Clear();
                _frontier.Clear();
            }

            // One visit (or source change) per budget step. The frontier, congestion costs
            // and road snapshot are exactly those used by commuters, but buses never enter this stage.
            private bool AdvanceCargo(ref int searches)
            {
                if (_freightTerminalIndex < _freightTerminals.Count && (_factories.Count != 0 || _portInventories.Count != 0) && _shopsLeft != 0)
                    return AdvanceFreightTerminal(ref searches);
                if (_cargoSource != null && _cargoSource.Remaining > 0 && _shopsLeft > 0 && _freightOffers.Count > 0 &&
                    (_frontier.Count == 0 || _freightOffers.Min.Cost < _frontier[0].Cost))
                {
                    VisitRailFreight();
                    return true;
                }
                if (_cargoSource != null && (_cargoSource.Remaining > 0 || WatchingImportDemand) && _frontier.Count != 0 &&
                    (_shopsLeft > 0 || !_imports && (_managedPortRoads.Count > 0 || _cargoHarbors.Count > 0 && _exportRoad < 0)))
                {
                    VisitCargoRoad();
                    return true;
                }

                if (_cargoSource != null)
                {
                    if (!_imports && _cargoSource.Remaining > 0)
                    {
                        if (_managedPortRoads.Count > 0) ExportToPorts();
                        else if (_exportRoad >= 0)
                            DispatchCargo(_exportRoad, _distance[_exportRoad], _cargoSource.Remaining, export: true);
                    }
                    _cargoSource = null;
                    _frontier.Clear();
                    _freightOffers.Clear();
                    return true;
                }

                List<CargoSource> sources = _imports ? _ports : _factories;
                bool hasTargets = _shopsLeft > 0 || !_imports && (_cargoHarbors.Count > 0 || _managedPortRoads.Count > 0);
                if (_cargoSourceIndex >= sources.Count || !hasTargets)
                {
                    if (!_imports)
                    {
                        _imports = true;
                        _cargoSourceIndex = 0;
                        return true;
                    }
                    foreach (var (shop, waitingPort) in _waitingShops)
                    {
                        if (_filledShops.Contains(shop) || _portRailShops.Contains(shop)) continue;
                        AddWaitingCargo(waitingPort, 1);
                        if (_portInventories.ContainsKey(waitingPort))
                            _result.HarborImportWaiting[waitingPort] = _result.HarborImportWaiting.GetValueOrDefault(waitingPort) + 1;
                    }
                    _cargoStage = false;
                    return true;
                }

                if (searches == TrafficSearchesPerBatch) return false;
                searches++;
                _cargoSource = sources[_cargoSourceIndex++];
                _cargoSource.Remaining = _cargoSource.Count;
                int port = _cargoSource.ManagedPort;
                if (port >= 0)
                {
                    _cargoSource.Remaining -= _portExports.GetValueOrDefault(port);
                    if (_portInventories.TryGetValue(port, out var inventory))
                        _cargoSource.Remaining = Math.Min(_cargoSource.Remaining, inventory.Imports);
                }
                _exportOptions.Clear();
                _seenExportPorts.Clear();
                _cargoSource.Cursor = 0;
                _exportRoad = -1;
                BeginRoadSearch(_cargoSource.Road);
                return true;
            }

            private bool WatchingImportDemand => _pass != 0 && _imports && _cargoSource.ManagedPort >= 0;
            private void AddWaitingCargo(int port, int quantity) =>
                _result.HarborWaiting[port] = _result.HarborWaiting.GetValueOrDefault(port) + quantity;

            private void VisitCargoRoad()
            {
                var (state, cost) = Pop();
                if (cost != _distance[state]) return;
                int road = StateRoad(state);
                QueueRailFreight(state, cost);
                if (!_imports)
                {
                    if (_exportRoad < 0 && _cargoHarbors.Contains(road))
                    {
                        _exportRoad = state;
                        if (_managedPortRoads.Count > 0) _exportOptions.Add((state, -1));
                    }
                    if (_managedPortRoads.TryGetValue(road, out var ports))
                        foreach (int port in ports)
                            if (_seenExportPorts.Add(port))
                                _exportOptions.Add((state, port));
                }
                if (_shopsLeft != 0 && _cargoShops.TryGetValue(road, out var shops))
                {
                    foreach (int lot in shops)
                    {
                        if (_filledShops.Contains(lot) || _portRailShops.Contains(lot)) continue;
                        if (_cargoSource.Remaining == 0)
                        {
                            if (WatchingImportDemand && cost + TravelCost(road) + ImportBranchCost() <= MaxCommuteCost)
                                _waitingShops.TryAdd(lot, _cargoSource.ManagedPort);
                            continue;
                        }
                        if (DispatchCargo(state, cost, 1, export: false, destinationLot: lot) == 0) continue;
                        _filledShops.Add(lot);
                        _shopsLeft--;
                        if (_pass != 0) _result.CargoStatus[lot] = CargoServed;
                        if (_cargoSource.Remaining == 0 && !WatchingImportDemand) return;
                    }
                }
                QueueRoadNeighbors(state, cost);
            }

            private int ImportBranchCost()
            {
                int cost = 0;
                for (int road = _cargoSource.Lots[0].Road; road != _cargoSource.Road; road = _localParent[road])
                    cost += TravelCost(road);
                return cost;
            }

            private void ExportToPorts()
            {
                int waitingPort = -1, waitingState = -1;
                foreach (var (state, port) in _exportOptions)
                {
                    if (_cargoSource.Remaining == 0) break;
                    int capacity = port < 0 ? _cargoSource.Remaining : CargoPortRate - _portExports.GetValueOrDefault(port);
                    bool hasYard = _portInventories.TryGetValue(port, out var inventory);
                    if (hasYard) capacity = Math.Min(capacity, inventory.Space - _portExports.GetValueOrDefault(port));
                    int sent = capacity <= 0 ? 0 : DispatchCargo(state, _distance[state],
                        Math.Min(_cargoSource.Remaining, capacity), export: true, destinationLot: port, stagedExport: hasYard);
                    if (port >= 0 && sent == capacity && waitingPort < 0)
                    {
                        waitingPort = port;
                        waitingState = state;
                    }
                    if (port < 0 || sent == 0) continue;
                    _portExports[port] = _portExports.GetValueOrDefault(port) + sent;
                    if (_pass != 0) _result.HarborTrades[port] = new HarborTrade(0, _portExports[port]);
                }
                if (_pass != 0 && _cargoSource.Remaining > 0 && waitingPort >= 0)
                {
                    int waiting = 0;
                    _cargoJoins.Clear();
                    for (int i = waitingState; i >= 0; i = _parent[i]) _cargoJoins[StateRoad(i)] = (i, 0);
                    for (int i = _cargoSource.Cursor / _cargoSource.PerLot; i < _cargoSource.Lots.Count; i++)
                    {
                        var (lot, road) = _cargoSource.Lots[i];
                        if (_cargoAssigned.GetValueOrDefault(lot) == 0 &&
                            TryCargoJoin(road, _distance[waitingState], out _, out _)) waiting++;
                    }
                    if (waiting > 0) AddWaitingCargo(waitingPort, waiting);
                }
            }

            private int DispatchCargo(int destination, int cost, int requested, bool export, int destinationLot = -1, bool stagedExport = false)
            {
                CargoSource source = _cargoSource;
                int perLot = source.PerLot;
                int sent = 0;
                _cargoJoins.Clear();
                for (int i = destination; i >= 0; i = _parent[i])
                    _cargoJoins[StateRoad(i)] = (i, 0);
                // Prefer stable lot order within a cluster. A lot whose access branch pushes it
                // over the limit can still take a shorter harbor route at the end of the search.
                for (int i = source.Cursor / perLot; i < source.Lots.Count && sent < requested; i++)
                {
                    var (lot, road) = source.Lots[i];
                    int alreadySent = _cargoAssigned.TryGetValue(lot, out int current) ? current : 0;
                    int trips = Math.Min(requested - sent, perLot - alreadySent);
                    if (trips == 0) continue;
                    if (!TryCargoJoin(road, cost, out int join, out var junction)) continue;
                    _cargoJoins[join] = (junction.State, junction.Trips + trips);

                    _cargoAssigned[lot] = alreadySent + trips;
                    while (source.Cursor < source.Count &&
                        _cargoAssigned.TryGetValue(source.Lots[source.Cursor / perLot].Lot, out int used) && used == perLot)
                        source.Cursor = (source.Cursor / perLot + 1) * perLot;
                    sent += trips;
                    if (_pass != 0)
                    {
                        if (stagedExport)
                            _result.FreightAllocations.Add((new FreightOrder(FreightSource.Industry, lot, destinationLot, portExport: true), trips));
                        else if (!export && !_imports)
                            _result.FreightAllocations.Add((new FreightOrder(FreightSource.Industry, lot, destinationLot), trips));
                        else if (!export && _portInventories.ContainsKey(source.ManagedPort))
                            _result.FreightAllocations.Add((new FreightOrder(FreightSource.PortYard, source.ManagedPort, destinationLot), trips));
                    }
                    if (!_imports && _pass != 0) _result.CargoStatus[lot] = CargoServed;
                    bool localHit = false;
                    var inspection = Inspection;
                    for (int index = road; index != join; index = _localParent[index])
                    {
                        AddCargoFlow(index, trips, _localParent[index]);
                        if (inspection != null && index == inspection.Road) localHit = true;
                    }
                    if (inspection != null)
                        ObserveCargo(lot, export ? StateRoad(destination) : destinationLot, road, join, destination,
                            junction.State, trips, localHit);
                }
                if (sent == 0) return 0;

                int trunkTrips = sent;
                for (int state = destination, next = -1; state >= 0 && trunkTrips > 0; state = _parent[state])
                {
                    int road = StateRoad(state);
                    AddCargoFlow(road, trunkTrips, next);
                    var junction = _cargoJoins[road];
                    if (junction.State == state) trunkTrips -= junction.Trips;
                    next = road;
                }
                source.Remaining -= sent;
                if (_pass != 0)
                {
                    if (export && !stagedExport) _result.CargoExports += sent;
                    if (_imports && source.ManagedPort >= 0)
                    {
                        int port = source.ManagedPort;
                        HarborTrade trade = _result.HarborTrades.GetValueOrDefault(port);
                        _result.HarborTrades[port] = new HarborTrade(trade.Imported + sent, trade.Exported);
                    }
                }
                return sent;
            }

            private bool TryCargoJoin(int road, int cost, out int join, out (int State, int Trips) junction)
            {
                // Reuse a local branch already on the trunk instead of counting a trip to the representative and back.
                int access = 0;
                join = road;
                while (!_cargoJoins.TryGetValue(join, out junction))
                {
                    access += TravelCost(join);
                    join = _localParent[join];
                }
                return access + cost - _distance[junction.State] + TravelCost(join) <= MaxCommuteCost;
            }

            private readonly Dictionary<int, int> _cargoAssigned = new Dictionary<int, int>();
            private readonly Dictionary<int, (int State, int Trips)> _cargoJoins = new Dictionary<int, (int, int)>();
            private void AddCargoFlow(int road, int trips, int next)
            {
                AddFlow(road, trips * TruckCarEquivalent);
                if (_pass == 0) return;
                _result.CargoRoads.TryGetValue(road, out CargoRoad entry);
                entry.Trips += trips;
                if (next >= 0)
                {
                    int step = next - road;
                    entry.Exits |= step == -GridSize ? RoadConnections.West : step == GridSize ? RoadConnections.East :
                        step == -1 ? RoadConnections.South : RoadConnections.North;
                }
                _result.CargoRoads[road] = entry;
            }
        }
    }
}
