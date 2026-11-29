using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class TransportLotTests : IDisposable
    {
        public TransportLotTests() => WorldTerrain.Use(MapSpec.Classic);
        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Fact]
        public void DepotLimitsServiceAndPicksTheNearestWithSpace()
        {
            var (x, z) = WorldTerrain.Start;
            var city = BusStreet(x, z);
            BusRoute unserved = Assert.Single(city.BusRoutes);
            Assert.True(unserved.NeedsDepot);
            city.Tick();
            Assert.Equal(0, city.LastBudget.BusFares);
            Assert.Equal(0, city.LastBudget.BusOperations);
            Assert.Equal(0, city.GetTrafficLoad(x, z + 5));

            Assert.True(city.TryBuildRoad(new[] { (x + 6, z + 1), (x + 6, z + 2) }, RoadType.Street));
            Assert.True(city.TrySetCell(x + 5, z + 1, CellType.CivicService, BuildingModel.BusDepot));
            Assert.True(Assert.Single(city.BusRoutes).NeedsDepot);

            PlaceDepot(city, x, z + 1);
            for (int i = 1; i <= CitySimulation.BusDepotRouteCapacity; i++)
                Assert.True(city.TryCreateBusRoute(unserved.Stops));
            Assert.Equal(CitySimulation.BusDepotRouteCapacity, city.BusRoutes.Count(route => route.Active));
            Assert.True(city.BusRoutes.Last().NeedsDepot);
            city.Tick();
            Assert.Equal(CitySimulation.BusDepotRouteCapacity * CitySimulation.BusUpkeep, city.LastBudget.BusOperations);
            Assert.Equal(2 * CitySimulation.BusDepotUpkeep, city.LastBudget.Other);

            PlaceDepot(city, x, z + 18);
            Assert.All(city.BusRoutes.Take(CitySimulation.BusDepotRouteCapacity), route =>
                Assert.Equal(CitySimulation.CellIndex(x + 1, z + 1), route.Depot.Depot));
            Assert.Equal(CitySimulation.CellIndex(x + 1, z + 18), city.BusRoutes.Last().Depot.Depot);
            BusDepotConnection departure = city.BusRoutes[0].Depot;
            int gate = departure.Gate;
            int heading = departure.Departure[0];
            var (dx, dz) = RoadGraph.Offset((RoadConnections)(1 << heading));
            int next = gate + dx * CitySimulation.GridSize + dz;
            Assert.True(city.TryReturnBus(departure.Depot, gate, next, heading, out int returnGate, out var returnDirections));
            Assert.Equal(gate, returnGate);
            Assert.NotEmpty(returnDirections);

            Assert.True(CitySimulation.TryRestore(RoundTrip(city), out var loaded));
            Assert.All(loaded.BusRoutes, route => Assert.True(route.Active));
            Assert.Equal(city.BusRoutes.Select(r => r.Depot.Depot), loaded.BusRoutes.Select(r => r.Depot.Depot));
            Assert.True(loaded.TrySetCell(x + 2, z + 2, CellType.Empty));
            Assert.Equal(CitySimulation.BusDepotRouteCapacity, loaded.BusRoutes.Count(route => route.Active));
            Assert.True(loaded.TryUndoBuild());
            Assert.All(loaded.BusRoutes, route => Assert.True(route.Active));
        }

        [Fact]
        public void VirtualDepotAppliesOnlyToImportedRoutesUntilTheFirstDepotIsBuilt()
        {
            var (x, z) = WorldTerrain.Start;
            var city = BusStreet(x, z);
            CitySnapshot legacy = city.CreateSnapshot();
            Assert.Equal(CitySimulation.CurrentSchemaVersion, legacy.schemaVersion);
            legacy.schemaVersion = CitySimulation.BuildingLotSchemaVersion;
            Assert.True(CitySimulation.TryRestore(legacy, out var imported));
            Assert.True(Assert.Single(imported.BusRoutes).Active);
            imported.Tick();
            Assert.Equal(CitySimulation.BusUpkeep, imported.LastBudget.BusOperations);
            Assert.True(imported.TryCreateBusRoute(imported.BusRoutes[0].Stops));
            Assert.True(imported.BusRoutes[1].NeedsDepot);

            Assert.True(CitySimulation.TryRestore(RoundTrip(imported), out var restored));
            Assert.True(restored.BusRoutes[0].Active);
            Assert.True(restored.BusRoutes[1].NeedsDepot);
            PlaceDepot(restored, x, z + 1);
            Assert.All(restored.BusRoutes, route => Assert.NotNull(route.Depot));
            Assert.True(restored.TrySetCell(x + 1, z + 1, CellType.Empty));
            Assert.True(CitySimulation.TryRestore(RoundTrip(restored), out var removedDepot));
            Assert.All(removedDepot.BusRoutes, route => Assert.True(route.NeedsDepot));
        }

        [Fact]
        public void ParkingDiscountsCoveredCommutesAndTaxBonusDoesNotStack()
        {
            var (x, z) = WorldTerrain.Start;
            var cells = new Dictionary<(int, int), CityCell>();
            for (int step = 0; step < 25; step++) cells[(x, z + step)] = Road;
            for (int step = 1; step <= 5; step++) cells[(x - 1, z + step)] = Apartment(3);
            for (int step = 18; step <= 22; step++)
                cells[(x - 1, z + step)] = new CityCell { Type = CellType.Commercial, Model = BuildingModel.Office, Height = 4.2f, Level = 1 };
            cells[(x + 1, z)] = Plant;
            // The new education model requires university graduates for office jobs.
            var workers = City(cells).CreateSnapshot();
            workers.homeEducation = Enumerable.Range(1, 5).Select(step =>
                new HomeEducationData { index = CitySimulation.CellIndex(x - 1, z + step), level = 2 }).ToArray();
            Assert.True(CitySimulation.TryRestore(workers, out var baseline));
            Assert.True(CitySimulation.TryRestore(workers, out var one));
            Assert.True(CitySimulation.TryRestore(workers, out var two));
            int before = one.Money;
            Assert.True(one.TrySetCell(x + 1, z + 18, CellType.CivicService, BuildingModel.ParkingLot));
            Assert.Equal(before - CitySimulation.ParkingLotCost, one.Money);
            Assert.True(two.TrySetCell(x + 1, z + 18, CellType.CivicService, BuildingModel.ParkingLot));
            Assert.True(two.TrySetCell(x + 1, z + 21, CellType.CivicService, BuildingModel.ParkingLot));
            Assert.True(one.HasParking(x - 1, z + 23));
            Assert.False(one.HasParking(x - 1, z + 24));

            baseline.Tick();
            one.Tick();
            two.Tick();
            int beforeTraffic = baseline.GetTrafficLoad(x, z + 12);
            int parkingTraffic = one.GetTrafficLoad(x, z + 12);
            Assert.InRange(parkingTraffic * 100, (beforeTraffic - 1) * 85, (beforeTraffic + 1) * 85 + 100);
            Assert.True(parkingTraffic < beforeTraffic);
            Assert.Equal(parkingTraffic, two.GetTrafficLoad(x, z + 12));
            Assert.Equal(baseline.EmploymentPercent, one.EmploymentPercent);
            Assert.True(one.ParkingEmployment(x + 1, z + 18) > 0);
            Assert.InRange(one.LastBudget.CommercialTax, baseline.LastBudget.CommercialTax * 105 / 100,
                (baseline.LastBudget.CommercialTax + 1) * 105 / 100);
            Assert.True(one.LastBudget.CommercialTax > baseline.LastBudget.CommercialTax, $"baseline={baseline.LastBudget.CommercialTax}, parking={one.LastBudget.CommercialTax}");
            Assert.Equal(one.LastBudget.CommercialTax, two.LastBudget.CommercialTax);
            Assert.Equal(CitySimulation.ParkingLotUpkeep, one.LastBudget.Other);
            Assert.Equal(2 * CitySimulation.ParkingLotUpkeep, two.LastBudget.Other);

            Assert.True(CitySimulation.TryRestore(RoundTrip(two), out var loaded));
            Assert.Equal(parkingTraffic, loaded.GetTrafficLoad(x, z + 12));
            Assert.True(loaded.TrySetCell(x + 2, z + 22, CellType.Empty));
            Assert.True(loaded.HasParking(x - 1, z + 19));
        }

        private static CitySimulation BusStreet(int x, int z)
        {
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 22).Select(i => (x, z + i)), RoadType.Street));
            Assert.True(city.TrySetCell(x - 1, z + 4, CellType.CivicService, BuildingModel.BusStop));
            Assert.True(city.TrySetCell(x - 1, z + 15, CellType.CivicService, BuildingModel.BusStop));
            Assert.True(city.TryCreateBusRoute(new[] { CitySimulation.CellIndex(x - 1, z + 4), CitySimulation.CellIndex(x - 1, z + 15) }));
            return city;
        }

        private static void PlaceDepot(CitySimulation city, int x, int z) =>
            Assert.True(city.TrySetCell(x + 1, z, CellType.CivicService, BuildingModel.BusDepot));

        private static CitySnapshot RoundTrip(CitySimulation city)
        {
            var options = new JsonSerializerOptions { IncludeFields = true };
            return JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), options), options);
        }
    }
}
