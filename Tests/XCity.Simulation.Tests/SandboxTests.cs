using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public class SandboxTests
    {
        [Fact]
        public void Sandbox_NeverRunsOutOfMoney_UnlocksEverything_AndSurvivesSave()
        {
            var (x, z) = EconomyTests.FindLand(3, 12);
            var city = new CitySimulation { Sandbox = true };
            Assert.Equal(CitySimulation.SandboxMoney, city.Money);
            Assert.True(city.TrySetCell(x, z + 1, CellType.Road));
            Assert.True(city.TrySetCell(x, z, CellType.CivicService, BuildingModel.Hospital)); // Normally locked until 2,000 people.
            Assert.Equal(CitySimulation.SandboxMoney, city.Money);
            for (int i = 0; i < 50; i++) city.Tick();
            Assert.False(city.IsBankrupt);

            CitySnapshot snapshot = city.CreateSnapshot();
            Assert.True(snapshot.sandbox);
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            Assert.True(restored.Sandbox);
            Assert.Equal(CitySimulation.SandboxMoney, restored.Money);
        }

        [Fact]
        public void NormalCity_IsNotSandbox()
        {
            var city = new CitySimulation();
            Assert.False(city.Sandbox);
            Assert.Equal(50000, city.Money);
        }
    
        [Fact]
        public void BundledSampleCity_LoadsAsASandboxWithTenThousandPeople()
        {
            string path = System.IO.Path.Combine(System.AppContext.BaseDirectory, "../../../../../Assets/Resources/XCityDemoCityLegacy.json");
            var snapshot = System.Text.Json.JsonSerializer.Deserialize<CitySnapshot>(System.IO.File.ReadAllText(path),
                new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
            try
            {
                Assert.True(CitySimulation.TryRestore(snapshot, out var city));
                Assert.True(city.Sandbox);
                Assert.Equal(MapStyle.Continent, city.Map.Style);
                Assert.True(city.Population >= 10000);
                Assert.Equal(0, city.DroppedCellsOnLoad);
            }
            finally { WorldTerrain.Use(MapSpec.Classic); } // restore switches the shared map

        }
    }
}
