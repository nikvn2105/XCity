using System;

namespace XCity
{
    [Serializable]
    internal struct LogisticsTotals
    {
        public long roadDeliveries, railDeliveries, farmUnits, truckLegs, roadTileTrips;
        public long exports, exportIncome, freightRailCost, cargoPortCost;

        internal void Add(LogisticsTotals sample, int sign)
        {
            roadDeliveries += sample.roadDeliveries * sign;
            railDeliveries += sample.railDeliveries * sign;
            farmUnits += sample.farmUnits * sign;
            truckLegs += sample.truckLegs * sign;
            roadTileTrips += sample.roadTileTrips * sign;
            exports += sample.exports * sign;
            exportIncome += sample.exportIncome * sign;
            freightRailCost += sample.freightRailCost * sign;
            cargoPortCost += sample.cargoPortCost * sign;
        }

        internal bool IsValidSample => Valid(roadDeliveries) && Valid(railDeliveries) && Valid(farmUnits) &&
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

    public sealed partial class CitySimulation
    {
        internal const int LogisticsReportSchemaVersion = GrowthDemandSchemaVersion + 1;
        internal const int LogisticsWindow = 80;
        private readonly LogisticsTotals[] _logisticsSamples = new LogisticsTotals[LogisticsWindow];
        private int _logisticsStart, _logisticsCount;
        private LogisticsTotals _logisticsTotals;
        private int _railDeliveriesAwaitingTick, _portRoadDeliveries;

        internal LogisticsReport RecentLogistics => new LogisticsReport(_logisticsTotals, _logisticsCount);

        private void RecordLogisticsTick(BudgetReport budget)
        {
            var traffic = _trafficResult;
            AddLogisticsSample(new LogisticsTotals
            {
                roadDeliveries = (traffic?.DirectRoadDeliveries ?? 0) + _portRoadDeliveries,
                railDeliveries = (traffic?.DirectRailDeliveries ?? 0) + _railDeliveriesAwaitingTick,
                farmUnits = budget.FarmIncome / FarmUnitIncome,
                truckLegs = traffic?.FreightTruckLegs ?? 0,
                roadTileTrips = traffic?.FreightRoadTileTrips ?? 0,
                exports = CargoExports,
                exportIncome = budget.CargoExportIncome,
                freightRailCost = budget.FreightRailOperations,
                cargoPortCost = budget.CargoPortUpkeep
            });
            _railDeliveriesAwaitingTick = 0;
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
