using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    public sealed class RailTransitTests
    {
        [Fact]
        public void TrackBuildIsAtomicAndAdjacentParallelTracksDoNotLink()
        {
            var (x, z) = FindLand(196, 8, 12);
            var city = City(new Dictionary<(int, int), CityCell> { [(x + 3, z + 3)] = Road });
            int cash = city.Money;
            Assert.False(city.TryBuildRail(new[] { (x + 3, z + 2), (x + 3, z + 3), (x + 3, z + 4) }));
            Assert.Equal(cash, city.Money);
            Assert.Equal(CellType.Empty, city.GetCell(x + 3, z + 2).Type);
            Assert.True(city.TryBuildRail(Enumerable.Range(0, 10).Select(i => (x, z + i)).ToArray()));
            Assert.True(city.TryBuildRail(Enumerable.Range(0, 10).Select(i => (x + 1, z + i)).ToArray()));
            Assert.Equal(RoadConnections.South | RoadConnections.North, city.RailExits(CitySimulation.CellIndex(x, z + 4)));
            Assert.False(city.TrySetCell(x, z + 4, CellType.Road));
            Assert.False(city.TrySetCell(x, z + 4, CellType.Residential));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(CellType.Empty, city.GetCell(x + 1, z + 4).Type);
            Assert.Equal(cash - 10 * CitySimulation.RailTileCost, city.Money);
        }

        [Fact]
        public void ARouteNeedsBothKindsOfAccessAPlatformAndItsOwnTrack()
        {
            var city = Corridor(24, out int x, out int z);
            Assert.False(city.TrySetCell(x + 5, z + 3, CellType.CivicService, BuildingModel.RailStation));
            Assert.False(city.TrySetCell(x + 1, z + 3, CellType.CivicService, BuildingModel.RailStation));
            int a = Station(city, x, z + 3), b = Station(city, x, z + 20);
            int tooClose = Station(city, x, z + 4);
            Assert.False(city.TryCreateRailRoute(new[] { a, a }, false));
            Assert.False(city.TryCreateRailRoute(new[] { a, tooClose }, false));
            Assert.True(city.TryCreateRailRoute(new[] { a, b }, false));
            Assert.False(city.TryCreateRailRoute(new[] { b, a }, true));
            var route = Assert.Single(city.RailRoutes);
            Assert.Equal(0.75f, route.Path.StopPositions[0]);
            Assert.Equal(route.Path.Length - 0.75f, route.Path.StopPositions[1]);
            Assert.True(city.TrySetCell(x + 2, z + 10, CellType.Empty));
            Assert.Null(Assert.Single(city.RailRoutes).Path);
            Assert.True(city.TryUndoBuild());
            Assert.NotNull(Assert.Single(city.RailRoutes).Path);
            Assert.True(city.TryRemoveRailRoute(route.Id));
            Assert.Empty(city.RailRoutes);
            Assert.True(city.TryUndoBuild());
            Assert.Same(route, Assert.Single(city.RailRoutes));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PassengerTrainCarriesCommutersInEitherDirectionAndReducesCarLoad(bool reverse)
        {
            var city = Corridor(34, out int x, out int z, freight: false, populated: true);
            int noRail = city.GetPrivateTrafficLoad(x + 4, z + 17);
            int a = Station(city, x, z + 4), b = Station(city, x, z + 29);
            Assert.True(city.TryCreateRailRoute(reverse ? new[] { b, a } : new[] { a, b }, false));
            int cash = city.Money;
            city.Tick();
            var route = Assert.Single(city.RailRoutes);
            Assert.Equal(CitySimulation.RailPassengerCapacity, city.RailRiders(route.Id));
            Assert.InRange(city.GetPrivateTrafficLoad(x + 4, z + 17), 0, noRail - 1);
            Assert.Equal(CitySimulation.RailPassengerCapacity * CitySimulation.RailFare, city.LastBudget.RailFares);
            Assert.Equal(CitySimulation.RailOperations(route), city.LastBudget.RailOperations);
            Assert.Equal(city.LastBudget.Income - city.LastBudget.Spending, city.Money - cash);
        }

        [Fact]
        public void MetroAndSurfaceRailShareTheSameWorkersAndJobs()
        {
            var city = Corridor(34, out int x, out int z, populated: true);
            int a = Station(city, x, z + 4), b = Station(city, x, z + 29);
            Assert.True(city.TryCreateRailRoute(new[] { a, b }, false));
            Assert.True(city.TrySetCell(x + 3, z + 2, CellType.CivicService, BuildingModel.MetroStation));
            Assert.True(city.TrySetCell(x + 3, z + 31, CellType.CivicService, BuildingModel.MetroStation));
            Assert.True(city.TryCreateMetroRoute(new[] { CitySimulation.CellIndex(x + 3, z + 2), CitySimulation.CellIndex(x + 3, z + 31) }));
            city.Tick();
            int rail = city.RailRiders(Assert.Single(city.RailRoutes).Id);
            int metro = city.MetroRiders(Assert.Single(city.MetroRoutes).Id);
            Assert.InRange(rail, 1, CitySimulation.RailPassengerCapacity);
            Assert.InRange(metro, 1, CitySimulation.MetroCapacity);
            Assert.InRange(rail + metro, 1, Math.Min(city.Workers, city.Jobs));
        }

        [Fact]
        public void FreightUsesBothTruckLegsReplacesLongHaulAndFallsBackAfterTrackCut()
        {
            var city = Corridor(54, out int x, out int z, freight: true, populated: true);
            int without = city.GetCargoTraffic(x + 4, z + 27);
            Assert.Equal(14, without);
            int a = Station(city, x, z + 4), b = Station(city, x, z + 49);
            Assert.True(city.TryCreateRailRoute(new[] { b, a }, freight: true));
            city.Tick();
            var route = Assert.Single(city.RailRoutes);
            int shifted = city.RailDeliveries(route.Id);
            Assert.InRange(shifted, 1, CitySimulation.RailFreightCapacity);
            Assert.Equal(without - shifted, city.GetCargoTraffic(x + 4, z + 27));
            Assert.True(city.GetCargoTraffic(x + 4, z + 4) > 0);
            Assert.True(city.GetCargoTraffic(x + 4, z + 49) > 0);
            Assert.Equal(0, city.RailRiders(route.Id));
            Assert.Equal(0, city.LastBudget.RailFares);
            for (int i = 1; i <= 14; i++) Assert.False(city.NeedsCargoDelivery(x + 5, z + 53 - i));

            Assert.True(city.TrySetCell(x + 2, z + 27, CellType.Empty));
            city.Tick();
            Assert.Equal(0, city.RailDeliveries(route.Id));
            Assert.Equal(0, city.LastBudget.RailOperations);
            Assert.Equal(without, city.GetCargoTraffic(x + 4, z + 27));
        }

        [Fact]
        public void FreightCannotDeliverWithoutTheLastMileAndCanBridgeDisconnectedTruckNetworks()
        {
            var city = Corridor(54, out int x, out int z, freight: true, populated: true);
            int a = Station(city, x, z + 4), b = Station(city, x, z + 49);
            Assert.True(city.TryCreateRailRoute(new[] { a, b }, freight: true));
            Assert.True(city.TrySetCell(x + 4, z + 27, CellType.Empty));
            city.Tick();
            var route = Assert.Single(city.RailRoutes);
            Assert.Equal(CitySimulation.RailFreightCapacity, city.RailDeliveries(route.Id));
            Assert.True(city.TrySetCell(x + 4, z + 49, CellType.Empty));
            city.Tick();
            Assert.Equal(0, city.RailDeliveries(route.Id));
            Assert.Null(Assert.Single(city.RailRoutes).Path);
        }

        [Fact]
        public void RouteUsesExplicitTrackThroughABend()
        {
            var (x, z) = FindLand(196, 12, 12);
            var city = City(new Dictionary<(int, int), CityCell> { [(x + 4, z + 1)] = Road, [(x + 10, z + 10)] = Road });
            var track = Enumerable.Range(1, 8).Select(i => (x + 2, z + i))
                .Concat(Enumerable.Range(3, 8).Select(i => (x + i, z + 8))).ToArray();
            Assert.True(city.TryBuildRail(track));
            Assert.True(city.TrySetCell(x + 3, z + 1, CellType.CivicService, BuildingModel.RailStation));
            Assert.True(city.TrySetCell(x + 10, z + 9, CellType.CivicService, BuildingModel.RailStation));
            Assert.True(city.TryCreateRailRoute(new[] { CitySimulation.CellIndex(x + 3, z + 1),
                CitySimulation.CellIndex(x + 10, z + 9) }, false));
            var path = Assert.Single(city.RailRoutes).Path;
            Assert.Equal(track.Select(tile => CitySimulation.CellIndex(tile.Item1, tile.Item2)), path.Cells);
        }

        [Fact]
        public void SavePreservesTrackLinksAndAnInterruptedFreightRoute()
        {
            var city = Corridor(24, out int x, out int z);
            int a = Station(city, x, z + 3), b = Station(city, x, z + 20);
            Assert.True(city.TryCreateRailRoute(new[] { a, b }, true));
            Assert.True(city.TrySetCell(x + 2, z + 10, CellType.Empty));
            var options = new JsonSerializerOptions { IncludeFields = true };
            var snapshot = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), options), options);
            Assert.Equal(CitySimulation.CurrentSchemaVersion, snapshot.schemaVersion);
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            var route = Assert.Single(loaded.RailRoutes);
            Assert.True(route.Freight);
            Assert.Null(route.Path);
            Assert.Equal(new[] { a, b }, route.Stations);
            Assert.True(loaded.TryBuildRail(new[] { (x + 2, z + 9), (x + 2, z + 10), (x + 2, z + 11) }));
            Assert.NotNull(Assert.Single(loaded.RailRoutes).Path);
            snapshot.schemaVersion = 26;
            Assert.False(CitySimulation.TryRestore(snapshot, out _));

            var oldSave = new CitySimulation().CreateSnapshot();
            oldSave.schemaVersion = 26;
            Assert.True(CitySimulation.TryRestore(oldSave, out var old));
            Assert.Empty(old.RailRoutes);
        }

        private static CitySimulation Corridor(int length, out int x, out int z, bool freight = false, bool populated = false)
        {
            (x, z) = FindLand(196, 8, length);
            int railX = x + 2, start = z;
            var cells = new Dictionary<(int, int), CityCell>();
            for (int i = 0; i < length; i++) cells[(x + 4, z + i)] = Road;
            if (populated)
            {
                cells[(x + 5, z)] = Plant;
                for (int i = 1; i <= (freight ? 14 : 8); i++)
                {
                    cells[(x + 5, z + i)] = freight ? Factory() : Apartment(3);
                    cells[(x + 5, z + length - 1 - i)] = freight
                        ? new CityCell { Type = CellType.Commercial, Model = BuildingModel.Market, Level = 1, Height = 3.4f }
                        : Factory();
                }
            }
            var city = City(cells);
            Assert.True(city.TryBuildRail(Enumerable.Range(0, length).Select(i => (railX, start + i)).ToArray()));
            return city;
        }

        private static int Station(CitySimulation city, int x, int z)
        {
            Assert.True(city.TrySetCell(x + 3, z, CellType.CivicService, BuildingModel.RailStation));
            return CitySimulation.CellIndex(x + 3, z);
        }
    }
}
