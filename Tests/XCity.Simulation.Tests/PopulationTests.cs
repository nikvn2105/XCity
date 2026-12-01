using System;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class PopulationTests
    {
        [Theory]
        [InlineData(BuildingModel.Default, 1, 12)]
        [InlineData(BuildingModel.Default, 2, 24)]
        [InlineData(BuildingModel.Default, 3, 36)]
        [InlineData(BuildingModel.RowHouse, 3, 36)]
        [InlineData(BuildingModel.Villa, 3, 24)]
        [InlineData(BuildingModel.Apartment, 3, 60)]
        public void NamedAndLegacyHousesKeepCapacity(BuildingModel model, int level, int expected)
        {
            var home = new CityCell { Type = CellType.Residential, Model = model, Level = level };
            Assert.Equal(expected, CitySimulation.HousingCapacity(home));
        }

        [Fact]
        public void HousesFillInBatchesAndContinueAfterUnityStyleSave()
        {
            var city = Street(out int x, out int z);
            int home = CitySimulation.CellIndex(x + 1, z + 2);
            Assert.True(city.TrySetCell(x + 1, z + 2, CellType.Residential));
            Assert.Equal(0, city.PendingMoveIns);
            while (city.GetCell(x + 1, z + 2).Level == 0 && city.TickCount < 50) city.Tick();
            Assert.Equal((0, 12), city.HousingAt(x + 1, z + 2));
            Assert.Equal(0, city.Population);

            var empty = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(empty);
            Assert.True(CitySimulation.TryRestore(empty, out var restored));
            Assert.Equal((0, 12), restored.HousingAt(x + 1, z + 2));
            while (city.Population == 0 && city.TickCount < 80)
            {
                city.Tick();
                restored.Tick();
            }
            Assert.InRange(city.Population, 1, 11);
            Assert.Equal(city.Population, restored.Population);
            Assert.Equal(city.Population, city.HousingMigrationToday(0).arrived);
            Assert.True(city.TryDispatchMoveIn(_ => true, out int destination));
            Assert.Equal(home, destination);
            int arrived = city.Population;
            city.FinishMoveIn(home, arrived: true);
            Assert.Equal(arrived, city.Population);
            for (int i = 0; i < 70; i++) { city.Tick(); restored.Tick(); }
            Assert.Equal(city.HousingAt(x + 1, z + 2), restored.HousingAt(x + 1, z + 2));
            Assert.Equal(city.Money, restored.Money);
        }

        [Fact]
        public void LegacySaveKeepsPopulationAndOutageHasGraceAndDistrictReason()
        {
            var city = Street(out int x, out int z);
            int home = CitySimulation.CellIndex(x + 1, z + 2);
            Assert.True(city.TrySetCell(x + 1, z + 2, CellType.Residential));
            int district = city.CreateDistrict();
            Assert.True(city.TryPaintDistrict(new[] { home }, district));
            var save = city.CreateSnapshot();
            save.schemaVersion = CitySimulation.PopulationSchemaVersion - 1;
            int position = Array.IndexOf(save.cellIndices, home);
            save.cells[position].Level = 2;
            save.cells[position].Height = 4f;
            Assert.True(CitySimulation.TryRestore(save, out city));
            Assert.Equal(24, city.Population);
            Assert.Equal(24, city.PeakPopulation);
            Assert.Equal((24, 24), city.HousingAt(x + 1, z + 2));

            Assert.True(city.TrySetCell(x - 1, z, CellType.Empty));
            Tick(city, CitySimulation.HousingInterval * 2);
            Assert.Equal(24, city.Population);
            Assert.Equal(0, city.HousingMigrationToday(district).Departed);
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var resumed));
            Tick(city, CitySimulation.HousingInterval);
            Tick(resumed, CitySimulation.HousingInterval);
            Assert.Equal(city.Population, resumed.Population);
            Assert.Equal(22, city.Population);
            Assert.Equal(2, city.HousingMigrationToday(district).ByCause(HousingIssue.Power));
            Assert.Equal((2, home), city.HousingBlocker(district, HousingIssue.Power));
            Assert.Equal(0, city.HousingInDistrict(district).ReadyVacancies);

            Assert.True(city.TryPaintDistrict(new[] { home }, 0));
            Assert.Equal(0, city.HousingInDistrict(district).Residents);
            Assert.Equal(22, city.HousingInDistrict(0).Residents);
            Assert.Equal(2, city.HousingMigrationToday(district).Departed);
            Assert.True(city.DeleteDistrict(district));
            Assert.Equal(2, city.HousingMigrationToday(0).Departed);
            Assert.True(city.TrySetCell(x + 1, z + 2, CellType.Empty));
            Assert.Equal(22, city.HousingMigrationToday(0).displaced);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(0, city.HousingMigrationToday(0).displaced);
            Assert.Equal(22, city.Population);
        }

        [Fact]
        public void AvailableHousingReducesBuildDemandAndDisconnectedHousingDoesNot()
        {
            var city = Street(out int x, out int z);
            int home = CitySimulation.CellIndex(x + 1, z + 2);
            Assert.True(city.TrySetCell(x + 1, z + 2, CellType.Residential));
            var save = city.CreateSnapshot();
            int offset = Array.IndexOf(save.cellIndices, home);
            save.cells[offset].Level = 3;
            save.cells[offset].Height = 5f;
            save.housing = new[] { new HousingState { index = home, residents = 0 } };
            Assert.True(CitySimulation.TryRestore(save, out city));
            Tick(city, CitySimulation.HousingInterval);
            Assert.True(city.HousingInDistrict(0).ReadyVacancies > 0);
            Assert.True(city.ResidentialDemand < HousingDemandWithSamePopulation(city));
            GrowthOutlook outlook = city.GrowthDemand(GrowthSector.Housing);
            Assert.Contains(GrowthReason.ReadyHomes, new[] { outlook.First.Reason, outlook.Second.Reason, outlook.Third.Reason });
            Assert.True(city.TrySetCell(x - 1, z, CellType.Empty));
            Assert.Equal(0, city.HousingInDistrict(0).ReadyVacancies);
            var blocked = city.HousingBlocker(0, HousingIssue.Power);
            Assert.True(blocked.Vacancies > 0);
            Assert.Equal(home, blocked.Example);
        }

        [Fact]
        public void SaveRejectsMorePeopleThanAHouseCanHold()
        {
            var city = Street(out int x, out int z);
            int home = CitySimulation.CellIndex(x + 1, z + 2);
            Assert.True(city.TrySetCell(x + 1, z + 2, CellType.Residential));
            var save = city.CreateSnapshot();
            int offset = Array.IndexOf(save.cellIndices, home);
            save.cells[offset].Level = 1;
            save.cells[offset].Height = 3f;
            save.housing = new[] { new HousingState { index = home, residents = 13 } };
            Assert.False(CitySimulation.TryRestore(save, out _));
        }

        private static int HousingDemandWithSamePopulation(CitySimulation city)
        {
            var snapshot = city.CreateSnapshot();
            snapshot.housingReadyForDemand = 0;
            Assert.True(CitySimulation.TryRestore(snapshot, out var noVacancyPressure));
            Assert.Equal(city.Population, noVacancyPressure.Population);
            return noVacancyPressure.ResidentialDemand;
        }

        private static CitySimulation Street(out int x, out int z)
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (sx, sz) = EconomyTests.FindLand(3, 10);
            x = sx;
            z = sz;
            var city = new CitySimulation(7);
            Assert.True(city.TryApplyBuild(Enumerable.Range(z, 10).Select(row => (sx, row)), CellType.Road));
            Assert.True(city.TrySetCell(x - 1, z, CellType.PowerPlant));
            for (int i = 1; i <= 5; i++) Assert.True(city.TrySetCell(x - 1, z + i, CellType.Industrial));
            return city;
        }

        private static void Tick(CitySimulation city, int count)
        {
            for (int i = 0; i < count; i++) city.Tick();
        }
    }
}
