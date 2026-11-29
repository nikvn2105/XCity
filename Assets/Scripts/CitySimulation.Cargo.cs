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
        public int CargoExports => _trafficResult?.CargoExports ?? 0;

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
                internal readonly int Road;
                internal readonly List<(int Lot, int Road)> Lots = new List<(int, int)>();
                internal int Count, Remaining, Cursor;

                internal CargoSource(int road) => Road = road;
            }

            private readonly List<CargoSource> _factories = new List<CargoSource>();
            private readonly List<CargoSource> _ports = new List<CargoSource>();
            private readonly Dictionary<(int Road, bool Port), CargoSource> _cargoBySource =
                new Dictionary<(int, bool), CargoSource>();
            private readonly Dictionary<int, List<int>> _cargoShops = new Dictionary<int, List<int>>();
            private readonly HashSet<int> _cargoHarbors = new HashSet<int>();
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
                _filledShops.Clear();
                _cargoAssigned.Clear();
            }

            private void CollectCargo(int lot, CityCell cell, int road)
            {
                if (cell.Level == 0) return;
                bool shop = cell.Type == CellType.Commercial;
                bool factory = cell.Type == CellType.Industrial;
                bool port = cell.Model == BuildingModel.Harbor;
                if (!shop && !factory && !port) return;

                if (!port) _result.CargoStatus[lot] = CargoUnserved;
                if (road < 0) return;
                if (shop)
                {
                    if (!_cargoShops.TryGetValue(road, out var shops))
                        _cargoShops.Add(road, shops = new List<int>());
                    shops.Add(lot);
                    _shopCount++;
                    return;
                }

                int representative = Representative(road);
                if (!_cargoBySource.TryGetValue((representative, port), out CargoSource source))
                {
                    source = new CargoSource(representative);
                    _cargoBySource.Add((representative, port), source);
                    (port ? _ports : _factories).Add(source);
                }

                source.Lots.Add((lot, road));
                source.Count += port ? HarborImportCapacity : 1;
                if (port) _cargoHarbors.Add(road);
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
                _cargoAssigned.Clear();
                _frontier.Clear();
            }

            // One visit (or source change) per budget step. The frontier, congestion costs
            // and road snapshot are exactly those used by commuters, but buses never enter this stage.
            private bool AdvanceCargo(ref int searches)
            {
                if (_freightTerminalIndex < _freightTerminals.Count && _factories.Count != 0 && _shopsLeft != 0)
                    return AdvanceFreightTerminal(ref searches);
                if (_cargoSource != null && _cargoSource.Remaining > 0 && _shopsLeft > 0 && _freightOffers.Count > 0 &&
                    (_frontier.Count == 0 || _freightOffers.Min.Cost < _frontier[0].Cost))
                {
                    VisitRailFreight();
                    return true;
                }
                if (_cargoSource != null && _cargoSource.Remaining > 0 && _frontier.Count != 0 &&
                    (_shopsLeft > 0 || !_imports && _cargoHarbors.Count > 0 && _exportRoad < 0))
                {
                    VisitCargoRoad();
                    return true;
                }

                if (_cargoSource != null)
                {
                    if (!_imports && _exportRoad >= 0 && _cargoSource.Remaining > 0)
                        DispatchCargo(_exportRoad, _distance[_exportRoad], _cargoSource.Remaining, export: true);
                    _cargoSource = null;
                    _frontier.Clear();
                    _freightOffers.Clear();
                    return true;
                }

                List<CargoSource> sources = _imports ? _ports : _factories;
                bool hasTargets = _shopsLeft > 0 || !_imports && _cargoHarbors.Count > 0;
                if (_cargoSourceIndex >= sources.Count || !hasTargets)
                {
                    if (!_imports)
                    {
                        _imports = true;
                        _cargoSourceIndex = 0;
                        return true;
                    }
                    _cargoStage = false;
                    return true;
                }

                if (searches == TrafficSearchesPerBatch) return false;
                searches++;
                _cargoSource = sources[_cargoSourceIndex++];
                _cargoSource.Remaining = _cargoSource.Count;
                _cargoSource.Cursor = 0;
                _exportRoad = -1;
                BeginRoadSearch(_cargoSource.Road);
                return true;
            }

            private void VisitCargoRoad()
            {
                var (state, cost) = Pop();
                if (cost != _distance[state]) return;
                int road = StateRoad(state);
                QueueRailFreight(state, cost);
                if (!_imports && _exportRoad < 0 && _cargoHarbors.Contains(road)) _exportRoad = state;
                if (_shopsLeft != 0 && _cargoShops.TryGetValue(road, out var shops))
                {
                    foreach (int lot in shops)
                    {
                        if (_filledShops.Contains(lot) || DispatchCargo(state, cost, 1, export: false, destinationLot: lot) == 0) continue;
                        _filledShops.Add(lot);
                        _shopsLeft--;
                        if (_pass != 0) _result.CargoStatus[lot] = CargoServed;
                        if (_cargoSource.Remaining == 0) return;
                    }
                }
                QueueRoadNeighbors(state, cost);
            }

            private int DispatchCargo(int destination, int cost, int requested, bool export, int destinationLot = -1)
            {
                CargoSource source = _cargoSource;
                int perLot = _imports ? HarborImportCapacity : 1;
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
                    int join = road, access = 0;
                    while (!_cargoJoins.ContainsKey(join))
                    {
                        access += TravelCost(join);
                        join = _localParent[join];
                    }
                    // If a local branch already lies along the trunk, join there and
                    // avoid counting a trip out to the representative and back again.
                    var junction = _cargoJoins[join];
                    if (access + cost - _distance[junction.State] + TravelCost(join) > MaxCommuteCost) continue;
                    _cargoJoins[join] = (junction.State, junction.Trips + trips);

                    _cargoAssigned[lot] = alreadySent + trips;
                    while (source.Cursor < source.Count &&
                        _cargoAssigned.TryGetValue(source.Lots[source.Cursor / perLot].Lot, out int used) && used == perLot)
                        source.Cursor = (source.Cursor / perLot + 1) * perLot;
                    sent += trips;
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
                if (export && _pass != 0) _result.CargoExports += sent;
                return sent;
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
