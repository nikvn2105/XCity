using System.Linq;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class LogisticsReportTests
    {
        [Fact]
        public void RollingReportEvictsOldSamplesAndSurvivesSaveReload()
        {
            var snapshot = new CitySimulation().CreateSnapshot();
            int size = CitySimulation.LogisticsWindow;
            snapshot.logisticsSamples = Enumerable.Range(1, size).Select(i => new LogisticsTotals
            {
                roadDeliveries = i, truckLegs = i, roadTileTrips = 2 * i
            }).ToArray();
            UnityJsonSaveTests.LikeJsonUtility(snapshot);
            Assert.True(CitySimulation.TryRestore(snapshot, out var city));
            Assert.Equal(size, city.RecentLogistics.Ticks);
            city.Tick();
            Assert.Equal(Enumerable.Range(2, size - 1).Sum(), city.RecentLogistics.Totals.roadDeliveries);
            Assert.Equal(city.RecentLogistics.Totals.truckLegs * 2, city.RecentLogistics.Totals.roadTileTrips);
        }

        [Fact]
        public void SaveFromGrowthBranchStartsAnEmptyReport()
        {
            var snapshot = new CitySimulation().CreateSnapshot();
            snapshot.logisticsSamples = new[] { new LogisticsTotals { exports = -1 } };
            Assert.False(CitySimulation.TryRestore(snapshot, out _));
            snapshot.schemaVersion = CitySimulation.GrowthDemandSchemaVersion;
            snapshot.logisticsSamples = null;
            Assert.True(CitySimulation.TryRestore(snapshot, out var city));
            Assert.Equal(0, city.RecentLogistics.Ticks);
            city.Tick();
            Assert.Equal(1, city.RecentLogistics.Ticks);
            Assert.Equal(0, city.RecentLogistics.Totals.exportIncome);
        }
    }
}
