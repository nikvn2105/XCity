using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal struct SavedFarmStock
    {
        public int warehouse, stock;
    }

    internal readonly struct FarmWarehouseReport
    {
        internal readonly int Stock, Received, Delivered;
        internal readonly bool HasMarketRoute, MarketDemandMet;

        internal FarmWarehouseReport(int stock, int received, int delivered, bool hasMarketRoute, bool marketDemandMet)
        {
            Stock = stock;
            Received = received;
            Delivered = delivered;
            HasMarketRoute = hasMarketRoute;
            MarketDemandMet = marketDemandMet;
        }
    }

    internal readonly struct FarmShipment
    {
        internal readonly int Warehouse, Market, Road, Units;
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

        internal FarmShipment(int warehouse, int market, int road, int units, List<int> directions)
        {
            Warehouse = warehouse;
            Market = market;
            Road = road;
            Units = units;
            Directions = directions;
        }
    }

    public sealed partial class CitySimulation
    {
        private const int FarmDeliverySchemaVersion = 38;
        internal const int FarmStockCapacity = 192;
        internal const int FarmMarketDemand = 32;

        private sealed class FarmWarehouse
        {
            internal readonly List<MarketRoute> Routes = new List<MarketRoute>();
            internal int Stock, Received, Delivered;
            internal bool MarketDemandMet;
        }

        private sealed class ProduceMarket
        {
            internal readonly int[] Roads = new int[8];
            internal int RoadCount, Received;
            internal bool HasWarehouseRoute;
        }

        private sealed class MarketRoute
        {
            internal int Market, Source, Destination, Distance;
            internal List<int> Path;
            internal long LastDelivery;
        }

        private SortedDictionary<int, ProduceMarket> _produceMarkets;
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
            else _produceMarkets.Remove(index);
            _marketRoutesDirty = true;
            _farmDeliveryEndpointVersion++;
        }

        internal bool FarmShipmentEndpointsExist(int warehouse, int market) =>
            _farmWarehouses != null && _farmWarehouses.ContainsKey(warehouse) &&
            _produceMarkets != null && _produceMarkets.ContainsKey(market);

        private bool TryFindFarmPath(int start, int end, List<int> path)
        {
            path.Clear();
            if (start == end) return true;
            if (_roadComponent[start] != _roadComponent[end]) return false;
            return Roads.TryFindPath(start / GridSize, start % GridSize, end / GridSize, end % GridSize, path,
                RoadConnections.All, RoadConnections.All, GridSize * GridSize * RoadEditRules.NoHeading + 1,
                canDrive: _canDriveFarmRoad ??= IsFarmRoad);
        }

        private void RefreshMarketRoutes()
        {
            if (_farmWarehouses == null || _farmWarehouses.Count == 0 ||
                !_marketRoutesDirty && _marketRoadVersion == Roads.Version) return;
            _marketRoadVersion = Roads.Version;
            _marketRoutesDirty = false;
            foreach (var warehouse in _farmWarehouses.Values)
            {
                warehouse.Routes.Clear();
                warehouse.MarketDemandMet = false;
            }
            if (_produceMarkets == null || _produceMarkets.Count == 0) return;

            foreach (var pair in _produceMarkets)
            {
                pair.Value.RoadCount = CollectFarmRoads(pair.Key, pair.Value.Roads, frontageOnly: true);
                pair.Value.HasWarehouseRoute = false;
            }
            _farmRouteScratch ??= new List<int>();
            Span<int> starts = stackalloc int[8];
            foreach (var pair in _farmWarehouses)
            {
                int count = CollectFarmRoads(pair.Key, starts, frontageOnly: true);
                if (count == 0) continue;
                var routes = pair.Value.Routes;
                foreach (var market in _produceMarkets)
                {
                    int bestStart = -1, bestDestination = -1, distance = int.MaxValue;
                    for (int s = 0; s < count; s++)
                    for (int d = 0; d < market.Value.RoadCount; d++)
                    {
                        int start = starts[s], end = market.Value.Roads[d];
                        if (!TryFindFarmPath(start, end, _farmRouteScratch)) continue;
                        int length = _farmRouteScratch.Count;
                        if (length > distance || length == distance &&
                            (start > bestStart || start == bestStart && end >= bestDestination)) continue;
                        bestStart = start;
                        bestDestination = end;
                        distance = length;
                    }
                    if (bestStart >= 0)
                    {
                        market.Value.HasWarehouseRoute = true;
                        routes.Add(new MarketRoute { Market = market.Key, Source = bestStart,
                            Destination = bestDestination, Distance = distance });
                    }
                }
                routes.Sort(CompareMarketRoutes);
            }
        }

        private static int CompareMarketRoutes(MarketRoute a, MarketRoute b) =>
            a.Distance == b.Distance ? a.Market.CompareTo(b.Market) : a.Distance.CompareTo(b.Distance);

        private int ShipFarmProduce()
        {
            _farmShipments?.Clear();
            _farmDispatchRoadVersion = Roads.Version;
            _farmDispatchEndpointVersion = _farmDeliveryEndpointVersion;
            if (_produceMarkets != null)
                foreach (var market in _produceMarkets.Values) market.Received = 0;
            if (_farmWarehouses == null) return 0;
            if (_farmWarehouses.Count == 0)
            {
                if (_farms != null)
                    foreach (var farm in _farms.Values)
                    {
                        farm.Accepted = 0;
                        farm.IntakeIssue = FarmDeliveryIssue.None;
                    }
                _usedMarketRoutes?.Clear();
                return 0;
            }

            RefreshPower();
            RefreshFarmRoutes();
            RefreshMarketRoutes();
            FarmShipmentRoadVersion = Roads.Version;
            foreach (var warehouse in _farmWarehouses.Values)
                warehouse.Received = warehouse.Delivered = 0;
            // Intake is limited by stock at the start of this tick. Deliveries later in
            // the tick free space for the next harvest, and may include today's intake.
            if (_farms != null)
                foreach (var pair in _farms)
                    ReceiveHarvest(pair.Key, pair.Value);

            int delivered = 0;
            foreach (var pair in _farmWarehouses)
                delivered += DispatchHarvest(pair.Key, pair.Value);

            if (_usedMarketRoutes != null)
                for (int i = _usedMarketRoutes.Count - 1; i >= 0; i--)
                {
                    var route = _usedMarketRoutes[i];
                    if (route.LastDelivery == TickCount) continue;
                    route.Path = null;
                    _usedMarketRoutes.RemoveAt(i);
                }
            return delivered * FarmUnitIncome;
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
                warehouse.Received += amount;
                farm.Accepted += amount;
                if (farm.Accepted == report.Produced) return;
                intakeLimited |= intake <= room && warehouse.Stock < FarmStockCapacity;
            }
            farm.IntakeIssue = intakeLimited ? FarmDeliveryIssue.IntakeLimit : FarmDeliveryIssue.WarehouseFull;
        }

        private int DispatchHarvest(int index, FarmWarehouse warehouse)
        {
            foreach (MarketRoute route in warehouse.Routes)
            {
                if (warehouse.Stock == 0) break;
                ProduceMarket market = _produceMarkets[route.Market];
                int amount = Math.Min(warehouse.Stock, FarmMarketDemand - market.Received);
                if (amount == 0) continue;

                if (route.Path == null)
                {
                    _farmRouteScratch ??= new List<int>();
                    if (!TryFindFarmPath(route.Source, route.Destination, _farmRouteScratch)) continue;
                    route.Path = new List<int>(_farmRouteScratch);
                    (_usedMarketRoutes ??= new List<MarketRoute>()).Add(route);
                }
                warehouse.Stock -= amount;
                warehouse.Delivered += amount;
                market.Received += amount;
                route.LastDelivery = TickCount;
                (_farmShipments ??= new List<FarmShipment>()).Add(
                    new FarmShipment(index, route.Market, route.Source, amount, route.Path));
            }
            warehouse.MarketDemandMet = warehouse.Stock > 0 && warehouse.Routes.Count > 0;
            return warehouse.Delivered;
        }

        internal FarmWarehouseReport GetFarmWarehouseReport(int index)
        {
            if (_farmWarehouses == null || !_farmWarehouses.TryGetValue(index, out var warehouse)) return default;
            RefreshPower();
            RefreshMarketRoutes();
            return new FarmWarehouseReport(warehouse.Stock, warehouse.Received, warehouse.Delivered,
                warehouse.Routes.Count > 0, warehouse.MarketDemandMet);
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
                _farmWarehouses[entry.warehouse].Stock = entry.stock;
        }

        private void SaveFarmStock(CitySnapshot snapshot)
        {
            if (_farmWarehouses == null) return;
            List<SavedFarmStock> stock = null;
            foreach (var pair in _farmWarehouses)
                if (pair.Value.Stock > 0)
                    (stock ??= new List<SavedFarmStock>()).Add(new SavedFarmStock { warehouse = pair.Key, stock = pair.Value.Stock });
            snapshot.farmStock = stock?.ToArray();
        }

        private bool RestoreFarmStock(CitySnapshot snapshot)
        {
            if (snapshot.farmStock == null || snapshot.farmStock.Length == 0) return true;
            if (snapshot.schemaVersion < FarmDeliverySchemaVersion || _farmWarehouses == null ||
                snapshot.farmStock.Length > _farmWarehouses.Count) return false;
            int previous = -1;
            foreach (var entry in snapshot.farmStock)
            {
                if (entry.warehouse <= previous || entry.stock <= 0 || entry.stock > FarmStockCapacity ||
                    !_farmWarehouses.TryGetValue(entry.warehouse, out var warehouse)) return false;
                previous = entry.warehouse;
                warehouse.Stock = entry.stock;
            }
            return true;
        }
    }
}
