using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    public class NetworkTests
    {
        internal static readonly CityCell Road = new CityCell { Type = CellType.Road };
        internal static readonly CityCell Plant = new CityCell { Type = CellType.PowerPlant, Level = 1, Height = CitySimulation.PowerPlantHeight };
        internal static CityCell Apartment(int level) => new CityCell { Type = CellType.Residential, Model = BuildingModel.Apartment, Level = level, Height = 5f };
        internal static CityCell Factory() => new CityCell { Type = CellType.Industrial, Model = BuildingModel.Factory, Level = 1, Height = 3.8f };
        private static CityCell Service(BuildingModel model) =>
            new CityCell { Type = BuildingCatalog.Get(model).Type, Model = model, Level = 1, Height = BuildingCatalog.Get(model).Height };

        internal static (int X, int Z) FindLand(int minX, int width, int depth)
        {
            for (int x = minX; x < CitySimulation.GridSize - width; x++)
            for (int z = CitySimulation.GridSize / 2 - 60; z < CitySimulation.GridSize - depth; z++)
            {
                bool fits = true;
                for (int dx = 0; dx < width && fits; dx++)
                for (int dz = 0; dz < depth && fits; dz++)
                    fits = CitySimulation.IsBuildable(x + dx, z + dz);
                if (fits) return (x, z);
            }
            throw new InvalidOperationException("No land found");
        }

        // Builds a city straight from developed cells, so tests do not depend on random growth.
        internal static CitySimulation City(Dictionary<(int X, int Z), CityCell> cells, bool deferTraffic = false)
        {
            var sorted = cells.Select(kv => (Index: CitySimulation.CellIndex(kv.Key.X, kv.Key.Z), Cell: kv.Value))
                .OrderBy(e => e.Index).ToList();
            var snapshot = new CitySnapshot
            {
                schemaVersion = CitySimulation.CurrentSchemaVersion,
                money = 50000,
                randomState = 1,
                cellIndices = sorted.Select(e => e.Index).ToArray(),
                cells = sorted.Select(e => e.Cell).ToArray()
            };
            Assert.True(CitySimulation.TryRestore(snapshot, out var city, deferTraffic));
            Assert.Equal(0, city.DroppedCellsOnLoad);
            return city;
        }

        [Fact]
        public void School_ServesNearestHomesUntilSeatsRunOut()
        {
            // More homes in range than seats. Every home in this fixture has the same child count.
            var (x, z) = FindLand(CitySimulation.GridSize / 2 - 60, 3, 22);
            var cells = new Dictionary<(int, int), CityCell>();
            for (int dz = 0; dz < 22; dz++) cells[(x + 1, z + dz)] = Road;
            cells[(x + 2, z)] = Plant;
            cells[(x + 2, z + 1)] = Plant;
            cells[(x, z)] = Service(BuildingModel.Preschool);
            for (int dz = 1; dz < 22; dz++) cells[(x, z + dz)] = Apartment(3);
            for (int dz = 2; dz <= 5; dz++) cells[(x + 2, z + dz)] = Apartment(3);
            var city = City(cells);

            int students = city.HomeAges(x, z + 1).Children;
            int seats = BuildingCatalog.Get(BuildingModel.Preschool).Seats;
            int enrolledHomes = seats / students;
            Assert.Equal(enrolledHomes * students, city.GetSchoolStudents(x, z));
            int radius = ServiceCatalog.Get(BuildingModel.Preschool).Radius;
            var homes = cells.Where(pair => pair.Value.Type == CellType.Residential)
                .Select(pair => (Point: pair.Key, Distance: (pair.Key.Item1 - x) * (pair.Key.Item1 - x) +
                    (pair.Key.Item2 - z) * (pair.Key.Item2 - z)))
                .Where(home => home.Distance <= radius * radius)
                .OrderBy(home => home.Distance).ThenBy(home => CitySimulation.CellIndex(home.Point.Item1, home.Point.Item2)).ToArray();
            Assert.True(homes.Length > enrolledHomes);
            for (int i = 0; i < homes.Length; i++)
                Assert.Equal(i < enrolledHomes, (city.GetCoverage(homes[i].Point.Item1, homes[i].Point.Item2) & ServiceCoverage.Education) != 0);
            // Roads and other non-home cells in reach still count as covered.
            Assert.True((city.GetCoverage(x + 1, z + 5) & ServiceCoverage.Education) != 0);
        }

        [Fact]
        public void Jobs_OnlyHireWorkersOnTheSameRoadNetwork()
        {
            var (x, z) = FindLand(CitySimulation.GridSize / 2 - 60, 3, 25);
            var cells = new Dictionary<(int, int), CityCell>();
            // Network A, rows 0-9: homes and a factory. Network B, rows 15-24: a factory with no homes.
            for (int dz = 0; dz < 10; dz++) cells[(x + 1, z + dz)] = Road;
            for (int dz = 15; dz < 25; dz++) cells[(x + 1, z + dz)] = Road;
            cells[(x + 2, z)] = Plant;
            cells[(x + 2, z + 15)] = Plant;
            for (int dz = 1; dz < 9; dz++) cells[(x, z + dz)] = Apartment(1);
            cells[(x + 2, z + 1)] = Factory();
            cells[(x + 2, z + 16)] = Factory();
            var city = City(cells);

            Assert.Equal(100, city.EmploymentAt(x + 2, z + 1));
            Assert.Equal(0, city.EmploymentAt(x + 2, z + 16));
        }

        [Fact]
        public void Traffic_JamsWhenTooFewRoadsCarryTheCommute()
        {
            // Two road tiles carry 20 commuters; level-3 apartments (60 residents, 36 workers) and two factories (40 jobs) overload them.
            var (x, z) = FindLand(CitySimulation.GridSize / 2 - 60, 3, 2);
            var cells = new Dictionary<(int, int), CityCell>
            {
                [(x + 1, z)] = Road,
                [(x + 1, z + 1)] = Road,
                [(x, z)] = Apartment(3),
                [(x, z + 1)] = Plant,
                [(x + 2, z)] = Factory(),
                [(x + 2, z + 1)] = Factory()
            };
            var city = City(cells);

            int load = city.GetTrafficLoad(x + 1, z);
            Assert.True(load > 100, $"load {load}");
            Assert.Equal(load, city.GetTrafficLoad(x, z));
            Assert.Equal(CitySimulation.BaseHappiness - 2 * CitySimulation.MissingUtilityPenalty - CitySimulation.CongestionPenalty -
                CitySimulation.MissingSchoolPenalty - CitySimulation.MissingHealthcarePenalty,
                city.GetHappiness(x, z));
        }

        [Fact]
        public void WaterShortageCountsConnectedZonesUntilTheyHaveWater()
        {
            var (x, z) = (from cx in Enumerable.Range(35, CitySimulation.GridSize - 40)
                          from cz in Enumerable.Range(2, CitySimulation.GridSize - 5)
                          where !WorldTerrain.IsLand(cx + 2, cz - 1) &&
                              Enumerable.Range(0, 4).All(dx => Enumerable.Range(0, 3)
                                  .All(dz => CitySimulation.IsBuildable(cx + dx, cz + dz)))
                          select (cx, cz)).First();
            var cells = new Dictionary<(int, int), CityCell>
            {
                [(x + 1, z)] = Road,
                [(x + 1, z + 1)] = Road,
                [(x, z)] = Apartment(1),
                [(x + 3, z + 2)] = Apartment(1),
                [(x, z + 1)] = Plant
            };
            Assert.Equal(1, City(cells).UnwateredZones);
            cells[(x + 2, z)] = Service(BuildingModel.WaterPump);
            Assert.Equal(0, City(cells).UnwateredZones);
        }

        [Fact]
        public void Traffic_LeavesUnusedRoadInTheSameNetworkClear()
        {
            var (x, z) = FindLand(CitySimulation.GridSize / 2 - 60, 3, 20);
            var cells = new Dictionary<(int, int), CityCell>();
            for (int dz = 0; dz < 20; dz++) cells[(x + 1, z + dz)] = Road;
            cells[(x, z)] = Apartment(3);
            cells[(x, z + 1)] = Plant;
            cells[(x + 2, z)] = Factory();
            cells[(x + 2, z + 1)] = Factory();
            var city = City(cells);

            int bottleneck = city.GetTrafficLoad(x + 1, z);
            Assert.True(bottleneck > CitySimulation.JammedRoadLoad);
            Assert.True(city.HasTrafficJam);
            Assert.Equal(0, city.GetTrafficLoad(x + 1, z + 10));
            Assert.Equal(0, city.GetTrafficLoad(x, z + 10));

            Assert.True(city.TryBuildRoad(new[] { (x + 1, z) }, RoadType.Avenue));
            while (!city.AdvanceTraffic()) { }
            Assert.Equal(bottleneck / 2, city.GetTrafficLoad(x + 1, z));
            Assert.False(city.HasTrafficJam);
            Assert.True(city.TryUndoBuild());
            while (!city.AdvanceTraffic()) { }
            Assert.Equal(bottleneck, city.GetTrafficLoad(x + 1, z));
            Assert.True(city.HasTrafficJam);
        }
    }
}
