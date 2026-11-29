using System.Linq;
using System.Text.Json;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public class Phase7BuildingTests
    {
        [Theory]
        [InlineData(BuildingModel.BotanicalGarden, 1000, 2000)]
        [InlineData(BuildingModel.ClockTower, 5000, 4000)]
        [InlineData(BuildingModel.CityTheatre, 8000, 6000)]
        [InlineData(BuildingModel.HistoryMuseum, 8000, 5000)]
        [InlineData(BuildingModel.WindPlant, 3000, 4500)]
        [InlineData(BuildingModel.RecyclingCentre, 5000, 4000)]
        [InlineData(BuildingModel.NightMarket, 3000, 60)]
        public void BuildingUnlocksAtPeakAndChargesItsPrice(BuildingModel model, int peak, int cost)
        {
            var (x, z) = WorldTerrain.Start;
            CellType type = BuildingCatalog.Get(model).Type;
            CitySimulation locked = CityAtPeak(peak - 1);
            Assert.False(locked.TrySetCell(x, z, type, model));
            Assert.Equal(CellType.Empty, locked.GetCell(x, z).Type);

            CitySimulation unlocked = CityAtPeak(peak);
            int money = unlocked.Money;
            Assert.True(unlocked.TrySetCell(x, z, type, model));
            Assert.Equal(money - cost, unlocked.Money);
            Assert.Equal(model, unlocked.GetCell(x, z).Model);
        }

        [Theory]
        [InlineData(BuildingModel.ClockTower)]
        [InlineData(BuildingModel.CityTheatre)]
        [InlineData(BuildingModel.HistoryMuseum)]
        public void LandmarkIsUniqueThroughBatchPlacementBulldozeUndoAndLoad(BuildingModel model)
        {
            CitySimulation city = CityAtPeak(8000);
            var (x, z) = FindLand(2, 1);
            Assert.True(city.TryApplyBuild(new[] { (x, z), (x + 1, z) }, CellType.CivicService, model));
            Assert.True(city.IsLandmarkBuilt(model));
            Assert.Equal(CellType.Empty, city.GetCell(x + 1, z).Type);
            int money = city.Money;
            Assert.False(city.TrySetCell(x + 1, z, CellType.CivicService, model));
            Assert.Equal(money, city.Money);
            Assert.True(city.TrySetCell(x, z, CellType.Empty));
            Assert.False(city.IsLandmarkBuilt(model));
            Assert.True(city.TryUndoBuild());
            Assert.True(city.IsLandmarkBuilt(model));
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var restored));
            Assert.True(restored.IsLandmarkBuilt(model));
            Assert.False(restored.TrySetCell(x + 1, z, CellType.CivicService, model));
        }

        [Fact]
        public void MuseumAddsEducationAndParkBonusAndBillsOther()
        {
            CitySimulation city = CityAtPeak(8000);
            var (x, z) = FindLand(11, 1);
            Assert.True(city.TrySetCell(x + 8, z, CellType.Residential));
            Assert.Equal(ServiceCoverage.None, city.GetCoverage(x + 8, z));
            Assert.True(city.TrySetCell(x, z, CellType.CivicService, BuildingModel.HistoryMuseum));
            Assert.Equal(ServiceCoverage.Education, city.GetCoverage(x + 8, z));
            Assert.Equal(ServiceCoverage.None, city.GetCoverage(x + 9, z));
            Assert.Equal(8, city.ParkBonusAt(x + 8, z));
            city.Tick();
            Assert.Equal(30, city.LastBudget.Other);
            Assert.Equal(0, city.LastBudget.Education);
        }

        [Fact]
        public void WindPowers120LotsAndDoesNotPollute()
        {
            CitySimulation city = CityAtPeak(3000);
            var (x, z) = FindLand(14, 15);
            var lots = Enumerable.Range(2, 12).SelectMany(dx =>
                Enumerable.Range(0, 15).Where(dz => dz % 3 != 1).Select(dz => (x + dx, z + dz)))
                .Append((x, z + 1)).ToArray();
            var roads = Enumerable.Range(0, 15).Select(dz => (x + 1, z + dz)).Concat(
                Enumerable.Range(2, 12).SelectMany(dx => Enumerable.Range(0, 5).Select(row => (x + dx, z + row * 3 + 1))));
            Assert.True(city.TryApplyBuild(roads, CellType.Road));
            Assert.True(city.TryApplyBuild(lots, CellType.Residential));
            var plant = (X: x, Z: z + 2);
            int land = city.GetLandValue(x, z + 1);
            Assert.True(city.TrySetCell(plant.X, plant.Z, CellType.PowerPlant, BuildingModel.WindPlant));
            Assert.Equal(120, lots.Count(p => city.GetZoneStatus(p.Item1, p.Item2) == ZoneStatus.WaitingForDevelopment));
            Assert.False(CitySimulation.EmitsIndustrialPollution(city.GetCell(plant.X, plant.Z)));
            Assert.Equal(land, city.GetLandValue(x, z + 1));
            city.Tick();
            Assert.Equal(120, city.LastBudget.Power);
        }

        [Fact]
        public void RecyclingCollectsGarbageAndHasHalfIncineratorLandPenalty()
        {
            CitySimulation city = CityAtPeak(5000);
            var (x, z) = FindLand(9, 3);
            int land = city.GetLandValue(x + 3, z + 2);
            Assert.True(city.TrySetCell(x + 3, z + 1, CellType.CivicService, BuildingModel.RecyclingCentre));
            Assert.Equal(land - 5, city.GetLandValue(x + 3, z + 2));
            Assert.Equal(GarbageCatalog.Get(BuildingModel.Incinerator).Capacity,
                city.GarbageFacilityAt(x + 3, z + 1).Capacity);
            Assert.True(city.TryApplyBuild(Enumerable.Range(0, 8).Select(dx => (x + dx, z)), CellType.Road));
            Assert.True(city.TrySetCell(x, z + 1, CellType.PowerPlant, BuildingModel.WindPlant));
            Assert.True(city.TrySetCell(x + 4, z + 1, CellType.Residential));
            for (int i = 0; i < 100 && city.Population == 0; i++) city.Tick();
            Assert.True(city.Population > 0);
            Assert.True(city.HasGarbageService(x + 4, z + 1));
            Assert.True(city.GarbageFacilityAt(x + 3, z + 1).Used > 0);
            Assert.Equal(70, city.LastBudget.Garbage);
        }

        [Fact]
        public void Save20RoundTripsAllModelsAndSave19StillLoads()
        {
            CitySimulation city = CityAtPeak(8000);
            var (x, z) = FindLand(8, 1);
            for (int i = 0; i < 7; i++)
            {
                var model = (BuildingModel)((int)BuildingModel.BotanicalGarden + i);
                Assert.True(city.TrySetCell(x + i, z, BuildingCatalog.Get(model).Type, model));
            }
            var options = new JsonSerializerOptions { IncludeFields = true };
            var saved = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), options), options);
            Assert.Equal(CitySimulation.CurrentSchemaVersion, saved.schemaVersion);
            Assert.True(CitySimulation.TryRestore(saved, out var restored));
            Assert.Equal(saved.cells.Select(cell => cell.Model), restored.CreateSnapshot().cells.Select(cell => cell.Model));
            saved.schemaVersion = 19;
            Assert.False(CitySimulation.TryRestore(saved, out _));

            CitySimulation oldCity = CityAtPeak(8000);
            Assert.True(oldCity.TrySetCell(x, z, CellType.Commercial, BuildingModel.Market));
            var old = oldCity.CreateSnapshot();
            old.schemaVersion = 19;
            Assert.True(CitySimulation.TryRestore(old, out var migrated));
            Assert.Equal(BuildingModel.Market, migrated.GetCell(x, z).Model);
        }

        private static CitySimulation CityAtPeak(int peak)
        {
            var snapshot = new CitySimulation().CreateSnapshot();
            snapshot.peakPopulation = peak;
            snapshot.money = 100000;
            Assert.True(CitySimulation.TryRestore(snapshot, out var city));
            return city;
        }

        private static (int X, int Z) FindLand(int width, int depth)
        {
            var (startX, startZ) = WorldTerrain.Start;
            return (from x in Enumerable.Range(startX - 24, 48)
                    from z in Enumerable.Range(startZ - 24, 48)
                    where Enumerable.Range(x, width).All(px =>
                        Enumerable.Range(z, depth).All(pz => WorldTerrain.IsLand(px, pz) && !WorldTerrain.IsSlope(px, pz)))
                    select (x, z)).First();
        }
    }
}
