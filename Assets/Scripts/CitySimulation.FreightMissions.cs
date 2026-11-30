using System.Collections.Generic;

namespace XCity
{
    public sealed partial class CitySimulation
    {
        private readonly Dictionary<int, (int Imports, int Exports)> _freightPortHandoffs =
            new Dictionary<int, (int, int)>();
        private readonly HashSet<int> _marketsWithProduce = new HashSet<int>();
        private readonly FreightMissionQueue _freightMissions = new FreightMissionQueue();

        internal FreightMissionQueue FreightMissions => _freightMissions;

        private void PublishFreightMissions()
        {
            if (_trafficResult == null) return;
            _marketsWithProduce.Clear();
            if (_farmShipments != null)
                foreach (var shipment in _farmShipments) _marketsWithProduce.Add(shipment.Market);

            foreach (var (order, units) in _trafficResult.FreightAllocations)
            {
                if (!FreightEndpointsExist(order)) continue;
                if (!order.IsContainer)
                {
                    // The existing produce trip already represents this market's preferred warehouse delivery.
                    if (!_marketsWithProduce.Contains(order.Destination))
                        _freightMissions.EnqueueShop(order, needsDelivery: false, assigned: true);
                    continue;
                }

                int port = order.PortExport ? order.Destination : order.Origin;
                if (!_freightPortHandoffs.TryGetValue(port, out var accepted)) continue;
                if (order.PortExport)
                {
                    int count = System.Math.Min(units, accepted.Exports);
                    _freightMissions.EnqueueContainer(order, count);
                    _freightPortHandoffs[port] = (accepted.Imports, accepted.Exports - count);
                }
                else
                {
                    int count = System.Math.Min(units, accepted.Imports);
                    _freightMissions.EnqueueContainer(order, count);
                    _freightPortHandoffs[port] = (accepted.Imports - count, accepted.Exports);
                }
            }
        }

        internal bool FreightEndpointsExist(FreightOrder order) =>
            FreightEndpointExists(order, origin: true) && FreightEndpointExists(order, origin: false);

        internal bool FreightEndpointExists(FreightOrder order, bool origin)
        {
            int lot = origin ? order.Origin : order.Destination;
            if ((uint)lot >= GridSize * GridSize) return false;
            CityCell cell = _cells[lot / GridSize, lot % GridSize];
            if (origin && order.Source == FreightSource.PortYard || !origin && order.PortExport)
                return cell.Model == BuildingModel.CargoPort && HasPortYards(lot);
            return cell.Level > 0 && cell.Type == (origin ? CellType.Industrial : CellType.Commercial);
        }

        internal int FreightAccessRoad(FreightOrder order, bool origin)
        {
            if (!FreightEndpointExists(order, origin)) return -1;
            int lot = origin ? order.Origin : order.Destination;
            if (origin && order.Source == FreightSource.PortYard || !origin && order.PortExport)
                return PortYardRoad(lot, network: 0);
            return BuildingAccessRoad(lot / GridSize, lot % GridSize);
        }
    }
}
