using System.Collections.Generic;
using System.Linq;
using static XCity.Tests.NetworkTests;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class LogisticsReportTests
    {
        [Fact]
        public void RoadAllocationIsReportedSeparatelyFromArrivals()
        {
            var (x, z) = FindLand(196, 4, 18);
            var cells = new Dictionary<(int, int), CityCell>
            {
                [(x + 3, z + 2)] = Factory(),
                [(x + 3, z + 15)] = new CityCell
                {
                    Type = CellType.Commercial, Model = BuildingModel.Market, Level = 1, Height = 4f
                }
            };
            var city = City(cells);
            var path = new List<(int, int)>();
            for (int dz = 0; dz < 18; dz++) path.Add((x + 1, z + dz));
            Assert.True(city.TryBuildRoad(path, RoadType.Pedestrian));
            city.Tick();
            Assert.Equal(1, city.RecentLogistics.Totals.roadAllocated);
            Assert.Equal(0, city.RecentLogistics.Totals.railReceived);
            Assert.Equal(0, city.RecentLogistics.Totals.portRoadHandoffs);
            Assert.False(city.NeedsCargoDelivery(x + 3, z + 15));
            Assert.Equal(1, city.FreightMissions.PendingCount);
            Assert.Equal(0, city.FreightMissions.ActiveCount);
        }

        [Fact]
        public void RollingReportEvictsOldSamplesAndSurvivesSaveReload()
        {
            var snapshot = new CitySimulation().CreateSnapshot();
            int size = CitySimulation.LogisticsWindow;
            snapshot.logisticsSamples = Enumerable.Range(1, size).Select(i => new LogisticsTotals
            {
                roadAllocated = i, railReceived = 3 * i, truckLegs = i, roadTileTrips = 2 * i
            }).ToArray();
            UnityJsonSaveTests.LikeJsonUtility(snapshot);
            Assert.True(CitySimulation.TryRestore(snapshot, out var city));
            Assert.Equal(size, city.RecentLogistics.Ticks);
            city.Tick();
            Assert.Equal(Enumerable.Range(2, size - 1).Sum(), city.RecentLogistics.Totals.roadAllocated);
            Assert.Equal(3 * Enumerable.Range(2, size - 1).Sum(), city.RecentLogistics.Totals.railReceived);
            Assert.Equal(city.RecentLogistics.Totals.truckLegs * 2, city.RecentLogistics.Totals.roadTileTrips);
        }

        [Fact]
        public void OldCombinedHistoryStartsFreshButPreservesPendingArrival()
        {
            var snapshot = new CitySimulation().CreateSnapshot();
            snapshot.schemaVersion = CitySimulation.LogisticsReportSchemaVersion;
            snapshot.logisticsSamples = new[] { new LogisticsTotals() };
            snapshot.logisticsPendingRail = 2;
            UnityJsonSaveTests.LikeJsonUtility(snapshot);

            Assert.True(CitySimulation.TryRestore(snapshot, out var city));
            Assert.Equal(0, city.RecentLogistics.Ticks);
            city.Tick();
            Assert.Equal(2, city.RecentLogistics.Totals.railReceived);
            Assert.Equal(0, city.RecentLogistics.Totals.railAllocated);
            city.Tick();
            Assert.Equal(2, city.RecentLogistics.Totals.railReceived);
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
