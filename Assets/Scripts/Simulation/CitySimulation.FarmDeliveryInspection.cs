using System.Collections.Generic;

namespace XCity
{
    internal enum FarmDeliveryStatus
    {
        NoResult, Updating, Delivered, WarehouseEmpty, MarketFull, NoRoute, NoDeliveries, InTransit
    }

    internal sealed class FarmDeliveryInspection
    {
        private readonly List<FarmShipment> _rows = new List<FarmShipment>();
        private long _tick = -1;
        private int _roadVersion, _endpointVersion;
        private int _selected = -1;

        internal int Anchor { get; private set; } = -1;
        internal bool IsOpen => Anchor >= 0;
        internal bool Warehouse { get; private set; }
        internal FarmDeliveryStatus Status { get; private set; }
        internal int Units { get; private set; }
        internal IReadOnlyList<FarmShipment> Rows => _rows;
        internal FarmShipment? Selected
        {
            get
            {
                foreach (var shipment in _rows)
                    if (OtherEndpoint(shipment) == _selected) return shipment;
                return null;
            }
        }

        internal bool Open(CitySimulation city, int anchor)
        {
            if (!city.TryGetFarmDeliveryEndpoint(anchor, out bool warehouse)) return false;
            Anchor = anchor;
            Warehouse = warehouse;
            _tick = -1;
            _selected = -1;
            Refresh(city);
            return true;
        }

        internal void Close()
        {
            Anchor = -1;
            _rows.Clear();
        }

        internal int OtherEndpoint(FarmShipment shipment) => Warehouse ? shipment.Market : shipment.Warehouse;

        internal void Select(int row)
        {
            if ((uint)row < _rows.Count) _selected = OtherEndpoint(_rows[row]);
        }

        internal bool Refresh(CitySimulation city)
        {
            if (!IsOpen) return false;
            if (!city.TryGetFarmDeliveryEndpoint(Anchor, out bool warehouse) || warehouse != Warehouse)
            {
                Close();
                return true;
            }

            int roadVersion = city.Roads.Version, endpointVersion = city.FarmDeliveryEndpointVersion;
            if (_tick == city.TickCount && _roadVersion == roadVersion && _endpointVersion == endpointVersion) return false;
            _tick = city.TickCount;
            _roadVersion = roadVersion;
            _endpointVersion = endpointVersion;

            _rows.Clear();
            Status = city.ReadFarmDelivery(Anchor, Warehouse, _rows, out int units);
            Units = units;
            if (Status is FarmDeliveryStatus.Updating or FarmDeliveryStatus.NoResult) return true;
            _rows.Sort(CompareShipments);
            if (Selected == null) _selected = _rows.Count > 0 ? OtherEndpoint(_rows[0]) : -1;
            return true;
        }

        private static int CompareShipments(FarmShipment a, FarmShipment b)
        {
            int units = b.Units.CompareTo(a.Units);
            if (units != 0) return units;
            int warehouse = a.Warehouse.CompareTo(b.Warehouse);
            return warehouse != 0 ? warehouse : a.Market.CompareTo(b.Market);
        }
    }

    public sealed partial class CitySimulation
    {
        private int _farmDeliveryEndpointVersion;
        private int _farmDispatchEndpointVersion, _farmDispatchRoadVersion = -1;

        internal int FarmDeliveryEndpointVersion => _farmDeliveryEndpointVersion;

        internal bool TryGetFarmDeliveryEndpoint(int index, out bool warehouse)
        {
            warehouse = false;
            if ((uint)index >= GridSize * GridSize) return false;
            CityCell cell = GetCell(index / GridSize, index % GridSize);
            warehouse = cell.Type == CellType.CivicService && IsFarmFreightBuilding(cell.Model);
            return warehouse || cell.Type == CellType.Commercial && cell.Model is BuildingModel.Market or BuildingModel.NightMarket;
        }

        internal FarmDeliveryStatus ReadFarmDelivery(int anchor, bool warehouse, List<FarmShipment> rows, out int units)
        {
            units = 0;
            if (_farmDispatchRoadVersion < 0) return FarmDeliveryStatus.NoResult;
            if (_farmDispatchRoadVersion != Roads.Version || _farmDispatchEndpointVersion != _farmDeliveryEndpointVersion)
                return FarmDeliveryStatus.Updating;

            if (rows != null && _farmShipments != null)
                foreach (var shipment in _farmShipments)
                    if ((warehouse ? shipment.Warehouse : shipment.Market) == anchor)
                        rows.Add(shipment);

            bool inTransit = false;
            if (_riceTrucks != null)
                foreach (var trip in _riceTrucks.Values)
                {
                    var state = trip.State;
                    if (!trip.GoingToMarket || state.market < 0 || (warehouse ? state.origin : state.market) != anchor) continue;
                    inTransit = true;
                    if (!trip.Waiting && trip.PathVersion == Roads.Version)
                        rows?.Add(new FarmShipment(state.origin, state.market, trip.PathStart, state.units, trip.Path,
                            simulated: true, inTransit: true));
                }

            if (warehouse)
            {
                var source = FarmFreightStock(anchor);
                units = source.Delivered + source.SentToMill;
                if (inTransit) return FarmDeliveryStatus.InTransit;
                if (source.SentToMill > 0) return FarmDeliveryStatus.Delivered;
                if (source.Stock == 0) return FarmDeliveryStatus.WarehouseEmpty;
                if (source.Routes.Count == 0 && (source.Stock > source.Rice || !HasMillRoute(source)))
                    return FarmDeliveryStatus.NoRoute;
                if (source.MarketDemandMet) return FarmDeliveryStatus.MarketFull;
            }
            else
            {
                if (_produceMarkets == null || !_produceMarkets.TryGetValue(anchor, out var market))
                    return FarmDeliveryStatus.NoResult;
                units = market.Received;
                if (inTransit) return FarmDeliveryStatus.InTransit;
                if (units == FarmMarketDemand) return FarmDeliveryStatus.MarketFull;
                if (units == 0 && (_farmWarehouses?.Count > 0 || _riceMills?.Count > 0) && !market.HasWarehouseRoute)
                    return FarmDeliveryStatus.NoRoute;
            }

            return units > 0 ? FarmDeliveryStatus.Delivered : FarmDeliveryStatus.NoDeliveries;
        }
    }
}
