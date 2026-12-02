using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal struct SavedFarmStock
    {
        public int warehouse, stock, rice;
    }

    internal readonly struct FarmWarehouseReport
    {
        internal readonly int Stock, Received, Delivered, Rice, SentToMill, ExportedPort, ExportedGate;
        internal readonly bool HasMarketRoute, MarketDemandMet, HasMillRoute;

        internal FarmWarehouseReport(int stock, int received, int delivered, bool hasMarketRoute, bool marketDemandMet,
            int rice = 0, int sentToMill = 0, bool hasMillRoute = false, int exportedPort = 0, int exportedGate = 0)
        {
            Stock = stock;
            Received = received;
            Delivered = delivered;
            HasMarketRoute = hasMarketRoute;
            MarketDemandMet = marketDemandMet;
            Rice = rice;
            SentToMill = sentToMill;
            HasMillRoute = hasMillRoute;
            ExportedPort = exportedPort;
            ExportedGate = exportedGate;
        }
    }

    internal readonly struct FarmShipment
    {
        internal readonly int Warehouse, Market, Road, Units;
        internal readonly bool Simulated, InTransit;
        internal readonly List<int> Directions;

        internal void CopyRoadsTo(List<int> roads)
        {
            roads.Clear();
            int road = Road;
            roads.Add(road);
            foreach (int direction in Directions)
            {
                road += direction switch { 0 => -CitySimulation.GridSize, 1 => CitySimulation.GridSize, 2 => -1, _ => 1 };
                roads.Add(road);
            }
        }

        internal FarmShipment(int warehouse, int market, int road, int units, List<int> directions, bool simulated = false, bool inTransit = false)
        {
            Warehouse = warehouse;
            Market = market;
            Road = road;
            Units = units;
            Directions = directions;
            Simulated = simulated;
            InTransit = inTransit;
        }
    }

    public sealed partial class CitySimulation
    {
        private const int FarmDeliverySchemaVersion = 38;
        internal const int FarmStockCapacity = 192;
        internal const int FarmMarketDemand = 32;
        internal const int RiceMillSchemaVersion = LogisticsStagesSchemaVersion + 1;
        internal const int RiceMillCapacity = 48;
        internal const int RiceMillRate = 24;
        internal const int MilledRiceIncome = 2;
        internal const int FarmPortExportRate = 24;
        internal const int FarmGateExportRate = 16;
        internal const int FarmPortBonus = 1;
        private int _farmPortExportUnits, _farmGateExportUnits;
        public int FarmPortExports => _farmPortExportUnits;
        public int FarmGateExports => _farmGateExportUnits;

        internal static bool IsFarmFreightBuilding(BuildingModel model) =>
            model is BuildingModel.FarmWarehouse or BuildingModel.RiceMill;

        private sealed class FarmWarehouse
        {
            internal readonly List<MarketRoute> Routes = new List<MarketRoute>();
            internal List<MarketRoute> MillRoutes;
            internal int Stock, Rice, Received, Delivered, SentToMill, ExportedPort, ExportedGate;
            internal bool MarketDemandMet;
        }

        private sealed class ProduceMarket
        {
            internal readonly int[] Roads = new int[8];
            internal int RoadCount, Received, RiceReceived, Reserved;
            internal bool HasWarehouseRoute;
        }

        private sealed class MarketRoute
        {
            internal int Market, Source, Destination, Distance;
            internal List<int> Path;
            internal long LastDelivery;
        }

        private SortedDictionary<int, ProduceMarket> _produceMarkets;
        private SortedDictionary<int, FarmWarehouse> _riceMills;
        private int _farmDeliveredUnits, _milledRiceDelivered;

        private void TrackRiceMill(int index, CityCell previous, CityCell current)
        {
            if (previous.Model == current.Model ||
                previous.Model != BuildingModel.RiceMill && current.Model != BuildingModel.RiceMill) return;
            _riceMills ??= new SortedDictionary<int, FarmWarehouse>();
            if (previous.Model == BuildingModel.RiceMill)
            {
                var mill = _riceMills[index];
                if (_riceTrucks?.Remove(index, out var trip) == true)
                {
                    mill.Stock += trip.State.units;
                    if (trip.GoingToMarket && _produceMarkets?.TryGetValue(trip.State.market, out var market) == true)
                        market.Reserved -= trip.State.units;
                }
                RememberRemovedFarmStock(index, mill);
                _riceMills.Remove(index);
            }
            else _riceMills.Add(index, new FarmWarehouse());
            _marketRoutesDirty = true;
            _farmDeliveryEndpointVersion++;
        }

        private FarmWarehouse FarmFreightStock(int index) =>
            _farmWarehouses?.GetValueOrDefault(index) ?? _riceMills?.GetValueOrDefault(index);

        private void RememberRemovedFarmStock(int index, FarmWarehouse storage)
        {
            if (storage.Stock > 0)
                (_removedFarmStock ??= new List<SavedFarmStock>()).Add(
                    new SavedFarmStock { warehouse = index, stock = storage.Stock, rice = storage.Rice });
        }
        private List<SavedFarmStock> _removedFarmStock;
        private List<FarmShipment> _farmShipments;
        private List<MarketRoute> _usedMarketRoutes;
        private Func<int, bool> _canDriveFarmRoad;
        private int _marketRoadVersion = -1;
        private bool _marketRoutesDirty;

        internal int FarmShipmentRoadVersion { get; private set; } = -1;
        internal IReadOnlyList<FarmShipment> FarmShipments => _farmShipments;

        internal static bool IsProduceMarket(CityCell cell) => cell.Type == CellType.Commercial && cell.Level > 0 &&
            cell.Model is BuildingModel.Market or BuildingModel.NightMarket;

        private void TrackProduceMarket(int index, CityCell previous, CityCell current)
        {
            bool oldMarket = IsProduceMarket(previous), newMarket = IsProduceMarket(current);
            if (oldMarket == newMarket) return;
            _produceMarkets ??= new SortedDictionary<int, ProduceMarket>();
            if (newMarket) _produceMarkets.Add(index, new ProduceMarket());
            else
            {
                _produceMarkets.Remove(index);
                if (_riceTrucks != null)
                    foreach (var trip in _riceTrucks.Values)
                        if (trip.GoingToMarket && trip.State.market == index) trip.State.market = -1;
            }
            _marketRoutesDirty = true;
            _farmDeliveryEndpointVersion++;
        }

        internal bool FarmShipmentEndpointsExist(int warehouse, int market) =>
            FarmFreightStock(warehouse) != null &&
            (_produceMarkets?.ContainsKey(market) == true || _riceMills?.ContainsKey(market) == true);

        private bool TryFindFarmPath(int start, int end, List<int> path, int arrival = -1)
        {
            path.Clear();
            if (_cells[start / GridSize, start % GridSize].Type != CellType.Road || !IsFarmRoad(start)) return false;
            if (start == end) return true;
            if (_roadComponent[start] != _roadComponent[end]) return false;
            return Roads.TryFindPath(start / GridSize, start % GridSize, end / GridSize, end % GridSize, path,
                RoadConnections.All, RoadConnections.All, GridSize * GridSize * RoadEditRules.NoHeading + 1,
                canDrive: _canDriveFarmRoad ??= IsFarmRoad, startArrival: arrival);
        }

        private void RefreshMarketRoutes()
        {
            if (_farmWarehouses == null && _riceMills == null ||
                !_marketRoutesDirty && _marketRoadVersion == Roads.Version) return;
            _marketRoadVersion = Roads.Version;
            _marketRoutesDirty = false;
            if (_produceMarkets != null)
                foreach (var pair in _produceMarkets)
                {
                    pair.Value.RoadCount = CollectFarmRoads(pair.Key, pair.Value.Roads, frontageOnly: true);
                    pair.Value.HasWarehouseRoute = false;
                }

            _farmRouteScratch ??= new List<int>();
            Span<int> starts = stackalloc int[8], millRoads = stackalloc int[8];
            if (_farmWarehouses != null)
                foreach (var pair in _farmWarehouses)
                {
                    int count = CollectFarmRoads(pair.Key, starts, frontageOnly: true);
                    SetFarmMarketRoutes(pair.Value, starts[..count]);
                    pair.Value.MillRoutes?.Clear();
                    if (_riceMills == null) continue;
                    foreach (int mill in _riceMills.Keys)
                    {
                        int roadCount = CollectFarmRoads(mill, millRoads, frontageOnly: true);
                        var route = FindFarmDeliveryRoute(mill, starts[..count], millRoads[..roadCount]);
                        if (route != null) (pair.Value.MillRoutes ??= new List<MarketRoute>()).Add(route);
                    }
                    pair.Value.MillRoutes?.Sort(CompareMarketRoutes);
                }
            if (_riceMills != null)
                foreach (var pair in _riceMills)
                {
                    int count = CollectFarmRoads(pair.Key, starts, frontageOnly: true);
                    SetFarmMarketRoutes(pair.Value, starts[..count], roundTrip: true);
                }
        }

        private void SetFarmMarketRoutes(FarmWarehouse source, ReadOnlySpan<int> starts, bool roundTrip = false)
        {
            source.Routes.Clear();
            source.MarketDemandMet = false;
            if (_produceMarkets == null) return;
            foreach (var market in _produceMarkets)
            {
                var route = FindFarmDeliveryRoute(market.Key, starts, market.Value.Roads.AsSpan(0, market.Value.RoadCount), roundTrip);
                if (route == null) continue;
                market.Value.HasWarehouseRoute = true;
                source.Routes.Add(route);
            }
            source.Routes.Sort(CompareMarketRoutes);
        }

        private MarketRoute FindFarmDeliveryRoute(int target, ReadOnlySpan<int> starts, ReadOnlySpan<int> destinations, bool roundTrip = false)
        {
            int bestStart = -1, bestDestination = -1, distance = int.MaxValue;
            foreach (int start in starts)
            foreach (int end in destinations)
            {
                if (!TryFindFarmPath(start, end, _farmRouteScratch)) continue;
                int length = _farmRouteScratch.Count;
                if (length > distance || length == distance &&
                    (start > bestStart || start == bestStart && end >= bestDestination)) continue;
                if (roundTrip)
                {
                    _riceTruckProbe ??= new List<int>();
                    bool returnable = false;
                    foreach (int home in starts)
                        if (TryFindFarmPath(end, home, _riceTruckProbe)) { returnable = true; break; }
                    if (!returnable) continue;
                }
                bestStart = start;
                bestDestination = end;
                distance = length;
            }
            return bestStart < 0 ? null :
                new MarketRoute { Market = target, Source = bestStart, Destination = bestDestination, Distance = distance };
        }

        private static int CompareMarketRoutes(MarketRoute a, MarketRoute b) =>
            a.Distance == b.Distance ? a.Market.CompareTo(b.Market) : a.Distance.CompareTo(b.Distance);

        private int ShipFarmProduce()
        {
            _farmShipments?.Clear();
            _farmDeliveredUnits = _milledRiceDelivered = _farmPortExportUnits = _farmGateExportUnits = 0;
            _farmDispatchRoadVersion = Roads.Version;
            _farmDispatchEndpointVersion = _farmDeliveryEndpointVersion;
            if (_produceMarkets != null)
                foreach (var market in _produceMarkets.Values) market.Received = market.RiceReceived = market.Reserved = 0;
            if (_farmWarehouses?.Count is null or 0 && _farms != null)
                foreach (var farm in _farms.Values)
                {
                    farm.Accepted = 0;
                    farm.IntakeIssue = FarmDeliveryIssue.None;
                }
            if (_farmWarehouses?.Count is null or 0 && _riceMills?.Count is null or 0)
            {
                _usedMarketRoutes?.Clear();
                return 0;
            }

            RefreshPower();
            RefreshFarmRoutes();
            RefreshMarketRoutes();
            FarmShipmentRoadVersion = Roads.Version;
            if (_farmWarehouses != null)
                foreach (var warehouse in _farmWarehouses.Values)
                    warehouse.Received = warehouse.Delivered = warehouse.SentToMill = warehouse.ExportedPort = warehouse.ExportedGate = 0;
            if (_riceMills != null)
                foreach (var mill in _riceMills.Values)
                    mill.Received = mill.Delivered = mill.ExportedPort = mill.ExportedGate = 0;
            // Intake is limited by stock at the start of this tick. Deliveries later in
            // the tick free space for the next harvest, and may include today's intake.
            if (_farmWarehouses?.Count > 0 && _farms != null)
                foreach (var pair in _farms)
                    ReceiveHarvest(pair.Key, pair.Value);

            _milledRiceDelivered = AdvanceRiceTrucks();
            DispatchRiceTrucks();
            _farmDeliveredUnits = _milledRiceDelivered;
            if (_farmWarehouses != null)
                foreach (var pair in _farmWarehouses)
                {
                    SendRiceToMills(pair.Key, pair.Value);
                    _farmDeliveredUnits += DispatchHarvest(pair.Key, pair.Value);
                }

            if (_usedMarketRoutes != null)
                for (int i = _usedMarketRoutes.Count - 1; i >= 0; i--)
                {
                    var route = _usedMarketRoutes[i];
                    if (route.LastDelivery == TickCount) continue;
                    route.Path = null;
                    _usedMarketRoutes.RemoveAt(i);
                }
            int farmExportIncome = 0;
            if (_riceMills != null)
                foreach (var pair in _riceMills)
                    if (_powered[pair.Key]) farmExportIncome += ExportFarmSurplus(pair.Key, pair.Value, milled: true);
            if (_farmWarehouses != null)
                foreach (var pair in _farmWarehouses)
                    farmExportIncome += ExportFarmSurplus(pair.Key, pair.Value, milled: false);

            return (_farmDeliveredUnits - _milledRiceDelivered) * FarmUnitIncome +
                _milledRiceDelivered * MilledRiceIncome + farmExportIncome;
        }

        private int ExportFarmSurplus(int index, FarmWarehouse storage, bool milled)
        {
            if (storage.Stock <= 0) return 0;
            int accessRoad = BuildingAccessRoad(index / GridSize, index % GridSize);
            if (accessRoad < 0) return 0;

            int income = 0;
            int baseUnitIncome = milled ? MilledRiceIncome : FarmUnitIncome;

            // Priority 1: Export surplus via an open CargoPort (earns port bonus).
            if (_marinePorts.Count > 0 && HasReachableOpenPort(accessRoad))
            {
                int portUnits = Math.Min(storage.Stock, FarmPortExportRate);
                if (portUnits > 0)
                {
                    storage.Rice -= Math.Max(0, portUnits - (storage.Stock - storage.Rice));
                    storage.Stock -= portUnits;
                    storage.ExportedPort += portUnits;
                    _farmPortExportUnits += portUnits;
                    income += portUnits * (baseUnitIncome + FarmPortBonus);
                }
            }

            // Priority 2: Export remaining surplus via highway Map Gate.
            if (storage.Stock > 0 && _mapGates.Count > 0 && (_diamonds.Count > 0 || _presetRamps.Count > 0) &&
                TryFindOutsideRoute(accessRoad, export: true, _exportGateRouteScratch))
            {
                int gateUnits = Math.Min(storage.Stock, FarmGateExportRate);
                if (gateUnits > 0)
                {
                    storage.Rice -= Math.Max(0, gateUnits - (storage.Stock - storage.Rice));
                    storage.Stock -= gateUnits;
                    storage.ExportedGate += gateUnits;
                    _farmGateExportUnits += gateUnits;
                    income += gateUnits * baseUnitIncome;
                }
            }

            return income;
        }

        private bool HasReachableOpenPort(int startRoad)
        {
            foreach (int anchor in _marinePorts)
            {
                int px = anchor / GridSize, pz = anchor % GridSize;
                CityCell cell = _cells[px, pz];
                if (cell.Model != BuildingModel.CargoPort) continue;
                if (!TryPortApproach(px, pz, cell.Model, cell.LotTurns, false, out _, out _)) continue;
                int portRoad = BuildingAccessRoad(px, pz);
                if (portRoad >= 0 && (portRoad == startRoad || TryFindFarmPath(startRoad, portRoad, _farmRouteScratch)))
                    return true;
            }
            return false;
        }

        private void ReceiveHarvest(int owner, Farm farm)
        {
            FarmReport report = ReadFarmReport(owner, farm);
            farm.Accepted = 0;
            farm.IntakeIssue = FarmDeliveryIssue.None;
            if (report.Produced == 0 || farm.Warehouses.Count == 0) return;
            bool intakeLimited = false;
            foreach (var route in farm.Warehouses)
            {
                FarmWarehouse warehouse = _farmWarehouses[route.Warehouse];
                int room = FarmStockCapacity - warehouse.Stock;
                int intake = FarmWarehouseCapacity - warehouse.Received;
                int amount = Math.Min(report.Produced - farm.Accepted, Math.Min(room, intake));
                warehouse.Stock += amount;
                if (_cells[owner / GridSize, owner % GridSize].Model == BuildingModel.RiceFarm) warehouse.Rice += amount;
                warehouse.Received += amount;
                farm.Accepted += amount;
                if (farm.Accepted == report.Produced) return;
                intakeLimited |= intake <= room && warehouse.Stock < FarmStockCapacity;
            }
            farm.IntakeIssue = intakeLimited ? FarmDeliveryIssue.IntakeLimit : FarmDeliveryIssue.WarehouseFull;
        }

        private void SendRiceToMills(int index, FarmWarehouse warehouse)
        {
            if (warehouse.MillRoutes == null) return;
            foreach (var route in warehouse.MillRoutes)
            {
                if (warehouse.Rice == 0) break;
                var mill = _riceMills[route.Market];
                if (!MillCanSupplyMarket(route.Market, mill)) continue;
                int amount = Math.Min(warehouse.Rice, Math.Min(RiceMillRate - mill.Received, RiceMillCapacity - mill.Stock - ReservedReturnSpace(route.Market)));
                if (amount <= 0 || !RecordFarmShipment(index, route, amount)) continue;
                warehouse.Rice -= amount;
                warehouse.Stock -= amount;
                warehouse.SentToMill += amount;
                mill.Stock += amount;
                mill.Received += amount;
            }
        }

        private bool MillCanSupplyMarket(int index, FarmWarehouse mill) => _powered[index] && mill.Routes.Count > 0;

        private bool HasMillRoute(FarmWarehouse warehouse)
        {
            if (warehouse.MillRoutes != null)
                foreach (var route in warehouse.MillRoutes)
                    if (MillCanSupplyMarket(route.Market, _riceMills[route.Market])) return true;
            return false;
        }

        private int DispatchHarvest(int index, FarmWarehouse warehouse)
        {
            foreach (MarketRoute route in warehouse.Routes)
            {
                if (warehouse.Stock == 0) break;
                ProduceMarket market = _produceMarkets[route.Market];
                int amount = Math.Min(warehouse.Stock, FreeMarketDemand(market));
                if (amount <= 0) continue;

                if (!RecordFarmShipment(index, route, amount)) continue;
                warehouse.Rice -= Math.Max(0, amount - (warehouse.Stock - warehouse.Rice));
                warehouse.Stock -= amount;
                warehouse.Delivered += amount;
                market.Received += amount;
            }
            warehouse.MarketDemandMet = warehouse.Stock > 0 && warehouse.Routes.Count > 0;
            return warehouse.Delivered;
        }

        private bool RecordFarmShipment(int index, MarketRoute route, int amount)
        {
            if (route.Path == null)
            {
                if (!TryFindFarmPath(route.Source, route.Destination, _farmRouteScratch)) return false;
                route.Path = new List<int>(_farmRouteScratch);
                (_usedMarketRoutes ??= new List<MarketRoute>()).Add(route);
            }
            route.LastDelivery = TickCount;
            (_farmShipments ??= new List<FarmShipment>()).Add(
                new FarmShipment(index, route.Market, route.Source, amount, route.Path));
            return true;
        }

        internal (int RawStock, int MilledStock, int Received, int Demand, bool HasDispatch) FarmSupplyTotals()
        {
            int raw = 0, milled = 0, received = 0;
            if (_farmWarehouses != null)
                foreach (var stock in _farmWarehouses.Values) raw += stock.Stock;
            if (_riceMills != null)
                foreach (var stock in _riceMills.Values) milled += stock.Stock;
            if (_produceMarkets != null)
                foreach (var market in _produceMarkets.Values) received += market.Received;
            bool current = _farmDispatchRoadVersion == Roads.Version &&
                _farmDispatchEndpointVersion == _farmDeliveryEndpointVersion;
            return (raw, milled, received, (_produceMarkets?.Count ?? 0) * FarmMarketDemand, current);
        }

        internal int ProduceMarketRiceReceived(int index) =>
            _produceMarkets?.GetValueOrDefault(index)?.RiceReceived ?? 0;

        internal FarmWarehouseReport GetFarmWarehouseReport(int index)
        {
            var warehouse = FarmFreightStock(index);
            if (warehouse == null) return default;
            RefreshPower();
            RefreshMarketRoutes();
            return new FarmWarehouseReport(warehouse.Stock, warehouse.Received, warehouse.Delivered,
                warehouse.Routes.Count > 0, warehouse.MarketDemandMet, warehouse.Rice, warehouse.SentToMill, HasMillRoute(warehouse),
                warehouse.ExportedPort, warehouse.ExportedGate);
        }

        internal int ProduceMarketReceived(int index) =>
            _produceMarkets != null && _produceMarkets.TryGetValue(index, out var market) ? market.Received : 0;

        private List<SavedFarmStock> TakeRemovedFarmStock()
        {
            var removed = _removedFarmStock;
            _removedFarmStock = null;
            return removed;
        }

        private void RestoreRemovedFarmStock(List<SavedFarmStock> removed)
        {
            _removedFarmStock = null;
            if (removed == null) return;
            foreach (var entry in removed)
            {
                var storage = FarmFreightStock(entry.warehouse);
                storage.Stock = entry.stock;
                storage.Rice = entry.rice;
            }
        }

        private void SaveFarmStock(CitySnapshot snapshot)
        {
            List<SavedFarmStock> stock = null;
            Add(_farmWarehouses);
            Add(_riceMills);
            if (stock == null) return;
            stock.Sort((a, b) => a.warehouse.CompareTo(b.warehouse));
            snapshot.farmStock = stock.ToArray();

            void Add(SortedDictionary<int, FarmWarehouse> sources)
            {
                if (sources == null) return;
                foreach (var pair in sources)
                    if (pair.Value.Stock > 0)
                        (stock ??= new List<SavedFarmStock>()).Add(
                            new SavedFarmStock { warehouse = pair.Key, stock = pair.Value.Stock, rice = pair.Value.Rice });
            }
        }

        private bool RestoreFarmStock(CitySnapshot snapshot)
        {
            if (snapshot.farmStock == null || snapshot.farmStock.Length == 0) return true;
            if (snapshot.schemaVersion < FarmDeliverySchemaVersion ||
                snapshot.farmStock.Length > (_farmWarehouses?.Count ?? 0) + (_riceMills?.Count ?? 0)) return false;
            int previous = -1;
            foreach (var entry in snapshot.farmStock)
            {
                var storage = FarmFreightStock(entry.warehouse);
                bool mill = _riceMills?.ContainsKey(entry.warehouse) == true;
                bool old = snapshot.schemaVersion < RiceMillSchemaVersion;
                if (entry.warehouse <= previous || storage == null || entry.stock <= 0 ||
                    entry.stock > (mill ? RiceMillCapacity : FarmStockCapacity) || entry.rice < 0 ||
                    entry.rice > entry.stock || (mill || old) && entry.rice != 0) return false;
                previous = entry.warehouse;
                storage.Stock = entry.stock;
                storage.Rice = entry.rice;
            }
            return true;
        }
    }
}
