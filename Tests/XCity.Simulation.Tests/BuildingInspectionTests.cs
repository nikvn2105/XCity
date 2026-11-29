using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class BuildingInspectionTests : IDisposable
    {
        public BuildingInspectionTests() => WorldTerrain.Use(MapSpec.Classic);
        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Fact]
        public void DevelopmentReflectsPhysicalAccessAndOfficeDemand()
        {
            var (x, z) = WorldTerrain.Start;
            var cells = new Dictionary<(int, int), CityCell>
            {
                [(x, z)] = new CityCell { Type = CellType.Commercial, Model = BuildingModel.Office }
            };
            CitySimulation city = NetworkTests.City(cells);
            Assert.Equal(GrowthBlocker.Road, city.InspectBuilding(x, z).Blocker);
            Assert.True(city.TrySetCell(x - 1, z, CellType.Road));
            Assert.Equal(GrowthBlocker.Power, city.InspectBuilding(x, z).Blocker);
            Assert.True(city.TrySetCell(x - 2, z, CellType.PowerPlant));

            BuildingInspection facts = city.InspectBuilding(x, z);
            Assert.Equal(BuildingGrowth.Development, facts.Growth);
            Assert.Equal(GrowthBlocker.Qualifications, facts.Blocker);
            Assert.Equal(BuildingGrowth.None, city.InspectBuilding(-1, z).Growth);
        }

        [Fact]
        public void ResidentialUpgradeAndConstructionUseTheirOwnRequirements()
        {
            var (x, z) = WorldTerrain.Start;
            var cells = new Dictionary<(int, int), CityCell>
            {
                [(x - 1, z)] = NetworkTests.Road,
                [(x - 1, z + 1)] = NetworkTests.Road,
                [(x - 2, z)] = NetworkTests.Plant,
                [(x - 2, z + 1)] = NetworkTests.Factory(),
                [(x, z)] = new CityCell { Type = CellType.Residential, Level = 1, Height = 2.8f }
            };
            CitySimulation city = NetworkTests.City(cells);
            BuildingInspection home = city.InspectBuilding(x, z);
            Assert.Equal(BuildingGrowth.Upgrade, home.Growth);
            Assert.Equal(GrowthBlocker.Water, home.Blocker);

            var plots = new List<ZonedPlot>();
            Assert.True(city.TryPaintDeepZone(x, z + 1, x + 1, z + 2, CellType.Residential, 1, plots));
            CitySnapshot snapshot = city.CreateSnapshot();
            int plot = Array.BinarySearch(snapshot.cellIndices, CitySimulation.CellIndex(x, z + 1));
            snapshot.cells[plot].ZoneConstruction = 2;
            Assert.True(CitySimulation.TryRestore(snapshot, out city));
            BuildingInspection site = city.InspectBuilding(x, z + 1);
            Assert.Equal(BuildingGrowth.Construction, site.Growth);
            Assert.Equal(GrowthBlocker.Water, site.Blocker);
            Assert.Equal(2, site.ConstructionStep);
        }

        [Fact]
        public void StaffingSeparatesUnmatchedCommutesFromMissingQualifications()
        {
            var (x, z) = WorldTerrain.Start;
            var cells = new Dictionary<(int, int), CityCell>();
            for (int dz = 0; dz < 4; dz++)
            {
                cells[(x, z + dz)] = NetworkTests.Road;
                cells[(x + 4, z + dz)] = NetworkTests.Road;
            }
            cells[(x - 1, z)] = cells[(x + 5, z)] = NetworkTests.Plant;
            cells[(x + 1, z + 1)] = NetworkTests.Apartment(3);
            CityCell office = new CityCell { Type = CellType.Commercial, Model = BuildingModel.Office, Level = 1, Height = 4.2f };
            cells[(x - 1, z + 2)] = cells[(x + 5, z + 2)] = office;
            CitySimulation city = NetworkTests.City(cells);

            BuildingInspection connected = city.InspectBuilding(x - 1, z + 2);
            Assert.False(connected.StaffingPending);
            Assert.Equal(InspectionEducation.University, connected.Education);
            Assert.Equal(12, connected.JobCapacity);
            Assert.Equal(12, connected.MatchedJobs);
            Assert.Equal(0, connected.EstimatedStaff);

            BuildingInspection disconnected = city.InspectBuilding(x + 5, z + 2);
            Assert.Equal(12, disconnected.JobCapacity);
            Assert.Equal(0, disconnected.MatchedJobs);
            Assert.Equal(0, disconnected.EstimatedStaff);

            CitySnapshot before = city.CreateSnapshot();
            int home = CitySimulation.CellIndex(x + 1, z + 1);
            before.homeEducation = new[] { new HomeEducationData { index = home, level = 2 } };
            Assert.True(CitySimulation.TryRestore(before, out city));
            Assert.Equal(12, city.InspectBuilding(x - 1, z + 2).EstimatedStaff);
            Assert.Equal(before.randomState, city.CreateSnapshot().randomState);
            Assert.Equal(before.tick, city.TickCount);

            Assert.True(city.TrySetCell(x + 4, z + 3, CellType.Empty));
            Assert.True(city.InspectBuilding(x - 1, z + 2).StaffingPending);
        }

        [Fact]
        public void NearbyStopOnlyCountsAsServedWithAnActiveRoute()
        {
            var (x, z) = WorldTerrain.Start;
            CitySimulation city = NetworkTests.City(new Dictionary<(int, int), CityCell>
            {
                [(x + 1, z + 2)] = NetworkTests.Apartment(1)
            });
            Assert.True(city.TryApplyBuild(Enumerable.Range(0, 15).Select(dz => (x, z + dz)), CellType.Road));
            Assert.True(city.TrySetCell(x - 1, z + 2, CellType.CivicService, BuildingModel.BusStop));
            Assert.True(city.TrySetCell(x - 1, z + 12, CellType.CivicService, BuildingModel.BusStop));
            int[] stops = { CitySimulation.CellIndex(x - 1, z + 2), CitySimulation.CellIndex(x - 1, z + 12) };
            Assert.True(city.TryCreateBusRoute(stops));
            Assert.Equal(NearbyTransit.Bus, city.InspectBuilding(x + 1, z + 2).Stops);
            Assert.Equal(NearbyTransit.None, city.InspectBuilding(x + 1, z + 2).ActiveService);

            var snapshot = city.CreateSnapshot();
            snapshot.busRoutes[0].legacyDepot = true;
            Assert.True(CitySimulation.TryRestore(snapshot, out city));
            Assert.Equal(NearbyTransit.Bus, city.InspectBuilding(x + 1, z + 2).ActiveService);
            Assert.Equal(NearbyTransit.None, city.InspectBuilding(x + 1, z + 2).DirectServiceToJobs);

            Assert.True(city.TrySetCell(x + 1, z + 13, CellType.PowerPlant));
            Assert.True(city.TrySetCell(x + 1, z + 12, CellType.Industrial));
            snapshot = city.CreateSnapshot();
            int workplace = Array.BinarySearch(snapshot.cellIndices, CitySimulation.CellIndex(x + 1, z + 12));
            snapshot.cells[workplace].Level = 1;
            snapshot.cells[workplace].Height = 3f;
            Assert.True(CitySimulation.TryRestore(snapshot, out city));
            Assert.Equal(NearbyTransit.Bus, city.InspectBuilding(x + 1, z + 2).DirectServiceToJobs);

            Assert.True(city.TryRemoveBusRoute(Assert.Single(city.BusRoutes).Id));
            Assert.Equal(NearbyTransit.Bus, city.InspectBuilding(x + 1, z + 2).Stops);
            Assert.Equal(NearbyTransit.None, city.InspectBuilding(x + 1, z + 2).ActiveService);
        }
    }
}
