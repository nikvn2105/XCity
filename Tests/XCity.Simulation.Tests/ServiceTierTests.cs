using System;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace XCity.Tests
{
    public class ServiceTierTests
    {
        private static readonly (BuildingModel Small, BuildingModel Big, ServiceCoverage Coverage)[] Families =
        {
            (BuildingModel.PolicePost, BuildingModel.PoliceStation, ServiceCoverage.Police),
            (BuildingModel.Clinic, BuildingModel.Hospital, ServiceCoverage.Health),
            (BuildingModel.FireStationSmall, BuildingModel.FireStation, ServiceCoverage.Fire)
        };

        private static (int X, int Z) FindLand(int width, int depth)
        {
            int center = CitySimulation.GridSize / 2;
            for (int x = center - 60; x < CitySimulation.GridSize - width; x++)
            for (int z = center - 60; z < CitySimulation.GridSize - depth; z++)
            {
                bool fits = true;
                for (int dx = 0; dx < width && fits; dx++)
                for (int dz = 0; dz < depth && fits; dz++)
                    fits = CitySimulation.IsBuildable(x + dx, z + dz);
                if (fits) return (x, z);
            }
            throw new InvalidOperationException("No land found");
        }

        [Fact]
        public void SmallServices_AreOpenFromTheStartWhileBigOnesStayLocked()
        {
            var (x, z) = FindLand(2, 6);
            var city = new CitySimulation();
            for (int i = 0; i < Families.Length; i++)
            {
                var (small, big, _) = Families[i];
                Assert.Equal(0, BuildingCatalog.UnlockPopulation(small));
                Assert.True(BuildingCatalog.UnlockPopulation(big) > 0);
                Assert.True(city.TrySetCell(x, z + i, CellType.CivicService, small), $"{small} should be placeable at 0 population");
                Assert.False(city.TrySetCell(x + 1, z + i, CellType.CivicService, big), $"{big} should still be locked");
            }
        }

        [Fact]
        public void SmallServices_AreCheaperAndReachLessThanTheirBigVersion()
        {
            foreach (var (small, big, coverage) in Families)
            {
                Assert.Equal(coverage, ServiceCatalog.Get(small).Coverage);
                Assert.Equal(coverage, ServiceCatalog.Get(big).Coverage);
                Assert.True(ServiceCatalog.Get(small).Radius < ServiceCatalog.Get(big).Radius);
                Assert.True(BuildingCatalog.Get(small).Cost < BuildingCatalog.Get(big).Cost);
                Assert.True(BuildingCatalog.ServiceUpkeep(small) < BuildingCatalog.ServiceUpkeep(big));
            }
        }

        [Fact]
        public void PolicePost_CoversItsRadiusOnceItHasRoadAndPower()
        {
            var (x, z) = FindLand(3, 4);
            var city = new CitySimulation();
            Assert.True(city.TryApplyBuild(Enumerable.Range(z, 4).Select(dz => (x, dz)), CellType.Road));
            Assert.True(city.TrySetCell(x + 1, z, CellType.PowerPlant));
            Assert.True(city.TrySetCell(x + 1, z + 1, CellType.CivicService, BuildingModel.PolicePost));

            int radius = ServiceCatalog.Get(BuildingModel.PolicePost).Radius;
            Assert.Equal(ServiceCoverage.Police, city.GetCoverage(x + 1 + radius, z + 1));
            Assert.Equal(ServiceCoverage.None, city.GetCoverage(x + 2 + radius, z + 1));
        }

        [Fact]
        public void Saves_RoundTripSmallServicesAndOlderSchemasCannotContainThem()
        {
            var (x, z) = FindLand(1, 1);
            var city = new CitySimulation();
            Assert.True(city.TrySetCell(x, z, CellType.CivicService, BuildingModel.Clinic));

            CitySnapshot snapshot = city.CreateSnapshot();
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            Assert.Equal(BuildingModel.Clinic, restored.GetCell(x, z).Model);

            snapshot.schemaVersion = 9;
            Assert.False(CitySimulation.TryRestore(snapshot, out _));
        }

        [Theory]
        [InlineData(BuildingModel.PoliceStation, BuildingModel.ProvincialPolice, ServiceCoverage.Police, 24)]
        [InlineData(BuildingModel.Hospital, BuildingModel.ProvincialHospital, ServiceCoverage.Health, 28)]
        [InlineData(BuildingModel.FireStation, BuildingModel.ProvincialFireStation, ServiceCoverage.Fire, 24)]
        public void DistrictAndProvincialFacilitiesUseTheirLotsAndKeepTheirCoverage(
            BuildingModel district, BuildingModel provincial, ServiceCoverage coverage, int radius)
        {
            var (x, z) = FindLand(4, 12);
            CitySnapshot starter = new CitySimulation().CreateSnapshot();
            starter.peakPopulation = 7999;
            Assert.True(CitySimulation.TryRestore(starter, out var locked));
            Assert.True(locked.TrySetCell(x, z + 2, CellType.Road));
            Assert.False(locked.TrySetCell(x + 1, z + 2, CellType.CivicService, provincial));
            Assert.Equal(8000, BuildingCatalog.UnlockPopulation(provincial));

            starter.peakPopulation = 8000;
            Assert.True(CitySimulation.TryRestore(starter, out var city));
            Assert.True(city.TryApplyBuild(Enumerable.Range(z, 12).Select(dz => (x, dz)), CellType.Road));
            Assert.True(city.TrySetCell(x + 1, z, CellType.PowerPlant));
            Assert.True(city.TrySetCell(x + 1, z + 7, CellType.CivicService, district));
            Assert.Equal(2, city.GetCell(x + 1, z + 7).LotWidth);
            Assert.Equal(2, city.GetCell(x + 1, z + 7).LotDepth);
            Assert.True(city.TrySetCell(x + 2, z + 4, CellType.Residential));
            Assert.False(city.TrySetCell(x + 1, z + 2, CellType.CivicService, provincial));
            Assert.True(city.TrySetCell(x + 2, z + 4, CellType.Empty));
            int money = city.Money;
            Assert.True(city.TrySetCell(x + 1, z + 2, CellType.CivicService, provincial));
            Assert.Equal(BuildingCatalog.Get(provincial).Cost, money - city.Money);
            var lot = city.GetBuildingLot(x + 2, z + 4);
            Assert.Equal((2, 3, 3), (lot.Width, lot.Depth, lot.QuarterTurns));
            Assert.Equal(coverage, city.GetCoverage(x + 1 + radius, z + 2));
            Assert.Equal(ServiceCoverage.None, city.GetCoverage(x + 2 + radius, z + 2));

            var options = new JsonSerializerOptions { IncludeFields = true };
            var saved = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), options), options);
            Assert.True(CitySimulation.TryRestore(saved, out var loaded));
            Assert.Equal(provincial, loaded.GetCell(x + 1, z + 2).Model);
            Assert.True(loaded.TrySetCell(x + 2, z + 4, CellType.Empty));
            Assert.Equal(CellType.Empty, loaded.GetCell(x + 1, z + 2).Type);
            Assert.True(loaded.TryUndoBuild());
            Assert.Equal(coverage, loaded.GetCoverage(x + 1 + radius, z + 2));
            saved.schemaVersion = CitySimulation.CivicServiceTierSchemaVersion - 1;
            Assert.False(CitySimulation.TryRestore(saved, out _));
        }

        [Fact]
        public void LegacyDistrictFacilityKeepsItsSingleTileAfterResaving()
        {
            var (x, z) = FindLand(3, 4);
            var city = UnlockTests.UnlockedCity();
            Assert.True(city.TryPlaceLegacyCivicServiceForEconomy(x, z, BuildingModel.Hospital));
            Assert.True(city.TrySetCell(x + 1, z, CellType.Residential));
            CitySnapshot old = city.CreateSnapshot();
            old.schemaVersion = CitySimulation.CivicServiceTierSchemaVersion - 1;
            Assert.True(CitySimulation.TryRestore(old, out var loaded));
            Assert.True(CitySimulation.TryRestore(loaded.CreateSnapshot(), out var roundTrip));
            Assert.Equal(1, roundTrip.GetBuildingLot(x, z).Width);
            Assert.Equal(1, roundTrip.GetBuildingLot(x, z).Depth);
            Assert.Equal(CellType.Residential, roundTrip.GetCell(x + 1, z).Type);
        }

        [Fact]
        public void FireDispatchChoosesTheNearestPoweredDistrictOrProvincialHelipad()
        {
            var (x, z) = FindLand(5, 26);
            var city = new CitySimulation { Sandbox = true };
            Assert.True(city.TryApplyBuild(Enumerable.Range(z, 26).Select(dz => (x, dz)), CellType.Road));
            Assert.True(city.TrySetCell(x + 1, z, CellType.PowerPlant));
            Assert.True(city.TrySetCell(x + 1, z + 3, CellType.CivicService, BuildingModel.FireStationSmall));
            Assert.True(city.TrySetCell(x + 1, z + 5, CellType.CivicService, BuildingModel.Hospital));
            Assert.True(city.TrySetCell(x + 1, z + 8, CellType.CivicService, BuildingModel.ProvincialPolice));
            Assert.False(ServiceCatalog.HasHelipad(BuildingModel.FireStationSmall));
            Assert.False(ServiceCatalog.HasHelipad(BuildingModel.PolicePost));
            Assert.False(ServiceCatalog.HasHelipad(BuildingModel.Clinic));
            Assert.True(ServiceCatalog.HasHelipad(BuildingModel.Hospital));
            Assert.True(ServiceCatalog.HasHelipad(BuildingModel.ProvincialPolice));
            Assert.Equal(-1, city.FindFireHelipad(x + 2, z + 4));

            Assert.True(city.TrySetCell(x + 1, z + 13, CellType.CivicService, BuildingModel.FireStation));
            Assert.True(city.TrySetCell(x + 1, z + 21, CellType.CivicService, BuildingModel.ProvincialFireStation));
            int district = CitySimulation.CellIndex(x + 1, z + 13);
            int provincial = CitySimulation.CellIndex(x + 1, z + 21);
            Assert.Equal(district, city.FindFireHelipad(x + 2, z + 4));
            Assert.Equal(provincial, city.FindFireHelipad(x + 2, z + 25));

            Assert.True(city.TrySetCell(x, z + 19, CellType.Empty));
            Assert.Equal(district, city.FindFireHelipad(x + 2, z + 25));
            Assert.True(city.TrySetCell(x + 2, z + 14, CellType.Empty));
            Assert.Equal(-1, city.FindFireHelipad(x + 2, z + 25));
        }
    }
}
