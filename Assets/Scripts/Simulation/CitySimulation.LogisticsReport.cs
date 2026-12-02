using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal struct LogisticsTotals
    {
        public long roadAllocated, railAllocated, railReceived, portRoadHandoffs;
        public long railWaiting, railMoving, farmUnits, milledRiceUnits, truckLegs, roadTileTrips;
        public long exports, exportIncome, freightRailCost, cargoPortCost;

        internal long roadDeliveries => roadAllocated + portRoadHandoffs;
        internal long railDeliveries => railAllocated + railReceived;

        internal void Add(LogisticsTotals sample, int sign)
        {
            roadAllocated += sample.roadAllocated * sign;
            railAllocated += sample.railAllocated * sign;
            railReceived += sample.railReceived * sign;
            portRoadHandoffs += sample.portRoadHandoffs * sign;
            railWaiting += sample.railWaiting * sign;
            railMoving += sample.railMoving * sign;
            farmUnits += sample.farmUnits * sign;
            milledRiceUnits += sample.milledRiceUnits * sign;
            truckLegs += sample.truckLegs * sign;
            roadTileTrips += sample.roadTileTrips * sign;
            exports += sample.exports * sign;
            exportIncome += sample.exportIncome * sign;
            freightRailCost += sample.freightRailCost * sign;
            cargoPortCost += sample.cargoPortCost * sign;
        }

        internal bool IsValidSample => Valid(roadAllocated) && Valid(railAllocated) &&
            Valid(railReceived) && Valid(portRoadHandoffs) && Valid(railWaiting) && Valid(railMoving) && Valid(farmUnits) &&
            Valid(milledRiceUnits) && milledRiceUnits <= farmUnits &&
            Valid(truckLegs) && roadTileTrips >= 0 && roadTileTrips <= (long)int.MaxValue * CitySimulation.GridSize &&
            Valid(exports) && Valid(exportIncome) && Valid(freightRailCost) && Valid(cargoPortCost);

        private static bool Valid(long value) => value is >= 0 and <= int.MaxValue;
    }

    internal readonly struct LogisticsReport
    {
        internal readonly LogisticsTotals Totals;
        internal readonly int Ticks;

        internal LogisticsReport(LogisticsTotals totals, int ticks)
        {
            Totals = totals;
            Ticks = ticks;
        }
    }

    internal enum LogisticsIssue { None, Full, NoMarketRoute, MarketShortage, MillNoPower }

    internal struct RailDispatchReport
    {
        internal int Offered, Waiting, Moving, Delivered;
    }

    public sealed partial class CitySimulation
    {
        internal const int LogisticsReportSchemaVersion = GrowthDemandSchemaVersion + 1;
        internal const int LogisticsStagesSchemaVersion = LogisticsReportSchemaVersion + 1;
        internal const int LogisticsWindow = 80;
        private readonly LogisticsTotals[] _logisticsSamples = new LogisticsTotals[LogisticsWindow];
        private int _logisticsStart, _logisticsCount;
        private LogisticsTotals _logisticsTotals;
        private int _railDeliveriesAwaitingTick, _portRoadDeliveries;

        internal LogisticsReport RecentLogistics => new LogisticsReport(_logisticsTotals, _logisticsCount);

        private Dictionary<int, int> _railDeliveredThisTick = new Dictionary<int, int>();
        private Dictionary<int, int> _railDeliveredLastTick = new Dictionary<int, int>();

        internal RailDispatchReport ReadRailDispatch(int anchor)
        {
            var report = new RailDispatchReport { Delivered = _railDeliveredLastTick.GetValueOrDefault(anchor) };
            if (!_trafficDirty && _trafficResult != null)
                foreach (var shipment in _trafficResult.RailFreightOffers)
                    if (Touches(shipment, anchor)) report.Offered++;
            foreach (var shipment in _railShipments)
            {
                if (!Touches(shipment, anchor)) continue;
                if (shipment.phase is RailShipmentPhase.Waiting or RailShipmentPhase.AtDestination) report.Waiting++;
                else report.Moving++;
            }
            return report;

            static bool Touches(RailShipment shipment, int anchor) =>
                shipment.origin == anchor || shipment.destination == anchor || shipment.factory == anchor || shipment.shop == anchor;
        }

        private void RecordCompletedRailShipment(RailShipment shipment)
        {
            Add(shipment.origin);
            if (shipment.destination != shipment.origin) Add(shipment.destination);
            if (shipment.factory != shipment.origin && shipment.factory != shipment.destination) Add(shipment.factory);
            if (shipment.shop != shipment.origin && shipment.shop != shipment.destination && shipment.shop != shipment.factory)
                Add(shipment.shop);

            void Add(int index) => _railDeliveredThisTick[index] = _railDeliveredThisTick.GetValueOrDefault(index) + 1;
        }

        internal bool TryFindLogisticsIssue(out int anchor, out LogisticsIssue issue)
        {
            int best = -1;
            LogisticsIssue found = LogisticsIssue.None;
            bool currentFarm = _farmDispatchRoadVersion == Roads.Version &&
                _farmDispatchEndpointVersion == _farmDeliveryEndpointVersion;
            if (_farmWarehouses != null)
                foreach (var (warehouse, stock) in _farmWarehouses)
                {
                    if (currentFarm && stock.Stock > 0 && stock.Routes.Count == 0 &&
                        (stock.Stock > stock.Rice || !HasMillRoute(stock)))
                        Consider(warehouse, LogisticsIssue.NoMarketRoute);
                    else if (stock.Stock >= FarmStockCapacity) Consider(warehouse, LogisticsIssue.Full);
                }
            if (_riceMills != null)
                foreach (var (mill, stock) in _riceMills)
                {
                    if (currentFarm && stock.Stock > 0 && stock.Routes.Count == 0)
                        Consider(mill, LogisticsIssue.NoMarketRoute);
                    else if (stock.Stock > 0 && !HasPowerSupply(mill / GridSize, mill % GridSize))
                        Consider(mill, LogisticsIssue.MillNoPower);
                    else if (stock.Stock >= RiceMillCapacity) Consider(mill, LogisticsIssue.Full);
                }
            foreach (int port in _portYards.Keys)
            {
                var inventory = PortYardInventory(port);
                if (inventory.Capacity > 0 && inventory.Imports + inventory.Exports >= inventory.Capacity)
                    Consider(port, LogisticsIssue.Full);
            }
            foreach (int station in _railYards.Keys)
            {
                var inventory = RailYardInventory(station);
                if (inventory.Capacity > 0 && inventory.Stock >= inventory.Capacity)
                    Consider(station, LogisticsIssue.Full);
            }
            if (currentFarm && _farmWarehouses?.Count > 0 && _produceMarkets != null)
                foreach (var (market, supply) in _produceMarkets)
                    if (supply.Received < FarmMarketDemand) Consider(market, LogisticsIssue.MarketShortage);
            anchor = best;
            issue = found;
            return best >= 0;

            void Consider(int index, LogisticsIssue candidate)
            {
                int priority = Rank(candidate), previous = Rank(found);
                if (priority < previous || priority == previous && index >= best) return;
                best = index;
                found = candidate;
            }

            static int Rank(LogisticsIssue value) => value switch
            {
                LogisticsIssue.NoMarketRoute or LogisticsIssue.MillNoPower => 3,
                LogisticsIssue.Full => 2,
                LogisticsIssue.MarketShortage => 1,
                _ => 0
            };
        }

        private void RecordLogisticsTick(BudgetReport budget)
        {
            var traffic = _trafficResult;
            int waiting = 0;
            foreach (var shipment in _railShipments)
                if (shipment.phase is RailShipmentPhase.Waiting or RailShipmentPhase.AtDestination) waiting++;
            AddLogisticsSample(new LogisticsTotals
            {
                roadAllocated = traffic?.DirectRoadDeliveries ?? 0,
                railAllocated = traffic?.DirectRailDeliveries ?? 0,
                railReceived = _railDeliveriesAwaitingTick,
                portRoadHandoffs = _portRoadDeliveries,
                railWaiting = waiting,
                railMoving = _railShipments.Count - waiting,
                farmUnits = _farmDeliveredUnits,
                milledRiceUnits = _milledRiceDelivered,
                truckLegs = traffic?.FreightTruckLegs ?? 0,
                roadTileTrips = traffic?.FreightRoadTileTrips ?? 0,
                exports = CargoExports,
                exportIncome = budget.CargoExportIncome,
                freightRailCost = budget.FreightRailOperations,
                cargoPortCost = budget.CargoPortUpkeep
            });
            _railDeliveriesAwaitingTick = 0;
            (_railDeliveredThisTick, _railDeliveredLastTick) = (_railDeliveredLastTick, _railDeliveredThisTick);
            _railDeliveredThisTick.Clear();
        }

        private void AddLogisticsSample(LogisticsTotals sample)
        {
            int index = (_logisticsStart + _logisticsCount) % LogisticsWindow;
            if (_logisticsCount == LogisticsWindow)
            {
                _logisticsTotals.Add(_logisticsSamples[index], -1);
                _logisticsStart = (_logisticsStart + 1) % LogisticsWindow;
            }
            else _logisticsCount++;
            _logisticsSamples[index] = sample;
            _logisticsTotals.Add(sample, 1);
        }

        private void WriteLogisticsReport(CitySnapshot snapshot)
        {
            snapshot.logisticsPendingRail = _railDeliveriesAwaitingTick;
            if (_logisticsCount == 0) return;
            snapshot.logisticsSamples = new LogisticsTotals[_logisticsCount];
            for (int i = 0; i < _logisticsCount; i++)
                snapshot.logisticsSamples[i] = _logisticsSamples[(_logisticsStart + i) % LogisticsWindow];
        }

        private bool RestoreLogisticsReport(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < LogisticsReportSchemaVersion) return true;
            if (snapshot.logisticsPendingRail < 0 || snapshot.logisticsSamples?.Length > LogisticsWindow) return false;
            _railDeliveriesAwaitingTick = snapshot.logisticsPendingRail;
            // Older samples combine distinct stages, so their historical split cannot be recovered.
            if (snapshot.schemaVersion < LogisticsStagesSchemaVersion) return true;
            if (snapshot.logisticsSamples != null)
                foreach (LogisticsTotals sample in snapshot.logisticsSamples)
                {
                    if (!sample.IsValidSample) return false;
                    AddLogisticsSample(sample);
                }
            return true;
        }
    }
}
