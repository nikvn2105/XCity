using System.Linq;
using System.Text.Json;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class GrowthDemandTests
    {
        [Fact]
        public void OutlookShowsOnlyTheThreeStrongestReasons()
        {
            var outlook = new GrowthOutlook();
            outlook.Add(GrowthReason.GoodsShortage, -8);
            outlook.Add(GrowthReason.Tax, -6);
            outlook.Add(GrowthReason.Customers, 4);
            outlook.Add(GrowthReason.RetailGap, 20);
            outlook.Add(GrowthReason.LocalSuppliers, 0);

            Assert.Equal(GrowthReason.RetailGap, outlook.First.Reason);
            Assert.Equal(GrowthReason.GoodsShortage, outlook.Second.Reason);
            Assert.Equal(GrowthReason.Tax, outlook.Third.Reason);
        }

        [Fact]
        public void PressureSamplesAgeOutAndSurviveJsonRoundTrip()
        {
            int window = CitySimulation.GrowthWindow;
            var snapshot = new CitySimulation().CreateSnapshot();
            snapshot.growthPressure = Enumerable.Repeat(new GrowthPressure
                { shopShortage = 80, blockedFreight = 50, vacantIndustry = 60, vacantOffice = 40 }, window).ToArray();
            Assert.True(CitySimulation.TryRestore(snapshot, out CitySimulation city));
            city.Tick();
            var options = new JsonSerializerOptions { IncludeFields = true };
            string json = JsonSerializer.Serialize(city.CreateSnapshot(), options);
            Assert.True(CitySimulation.TryRestore(JsonSerializer.Deserialize<CitySnapshot>(json, options), out CitySimulation loaded));

            GrowthPressure[] samples = loaded.CreateSnapshot().growthPressure;
            Assert.Equal(window, samples.Length);
            Assert.Equal(80, samples[0].shopShortage);
            Assert.Equal(0, samples[window - 1].shopShortage);
            for (int i = 0; i < window - 1; i++) loaded.Tick();
            Assert.All(loaded.CreateSnapshot().growthPressure, sample =>
                Assert.Equal((0, 0, 0, 0), (sample.shopShortage, sample.blockedFreight, sample.vacantIndustry, sample.vacantOffice)));
        }

        [Fact]
        public void BudgetSavesLoadWithoutGrowthHistoryAndNewSavesRejectBadSamples()
        {
            var snapshot = new CitySimulation().CreateSnapshot();
            snapshot.growthPressure = new[] { new GrowthPressure { shopShortage = 101 } };
            Assert.False(CitySimulation.TryRestore(snapshot, out _));
            snapshot.schemaVersion = CitySimulation.BudgetLedgerSchemaVersion;
            snapshot.growthPressure = null;
            Assert.True(CitySimulation.TryRestore(snapshot, out CitySimulation city));
            Assert.Null(city.CreateSnapshot().growthPressure);
            Assert.Equal(0, city.OfficeDemand);
            Assert.Equal(GrowthReason.Graduates, city.GrowthDemand(GrowthSector.Office).First.Reason);
        }
    }
}
