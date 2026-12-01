using System.Collections.Generic;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class TrafficInspectionTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PublishedTrafficKeepsOppositeDirectionsAndVehicleTypesSeparate(bool oneWay)
        {
            CitySimulation city = Sample(oneWay, out int x, out int z);
            int road = CitySimulation.CellIndex(x + 1, z + 12);
            city.InspectTrafficRoad(road);
            var snapshot = Finish(city, road);
            var north = snapshot.Flow(3);
            var south = snapshot.Flow(2);

            Assert.Equal(oneWay ? RoadConnections.North : RoadConnections.North | RoadConnections.South,
                snapshot.Directions);
            Assert.Equal(1, north.TruckTrips);
            Assert.Equal(2 * snapshot.UnitsPerCar, north.TruckLoad);
            Assert.Equal(city.GetCargoTraffic(x + 1, z + 12), north.TruckTrips + south.TruckTrips);
            var truck = Assert.Single(north.Trucks);
            Assert.Equal(CitySimulation.CellIndex(x, z + 2), truck.Origin);
            Assert.Equal(CitySimulation.CellIndex(x, z + 22), truck.Destination);
            AssertCrosses(truck.Route, road, 1);
            Assert.Empty(north.Commuters);
            Assert.Empty(south.Trucks);
            if (oneWay)
                Assert.Equal(0, south.TotalLoad);
            else
            {
                Assert.True(south.CarTrips > 0);
                Assert.Equal(south.CarTrips * snapshot.UnitsPerCar, south.CarLoad);
                AssertCrosses(Assert.Single(south.Commuters).Route, road, -1);
            }
        }

        [Fact]
        public void RanksPairTripsAndCountsRouteVariantsWithStableTies()
        {
            int road = CitySimulation.CellIndex(15, 15);
            var traffic = new TrafficFlowSnapshot(road, RoadConnections.North | RoadConnections.South, 100);
            var direct = new List<int> { road - 1, road, road + 1 };
            var detour = new List<int> { road - CitySimulation.GridSize - 1, road - 1, road, road + 1 };
            traffic.AddRoute(direct, 40, 42, 5, 500, truck: false);
            traffic.AddRoute(detour, 40, 42, 3, 225, truck: false);
            traffic.AddRoute(detour, 40, 42, 3, 225, truck: false);
            traffic.AddRoute(direct, 60, 65, 3, 300, truck: false);
            traffic.AddRoute(direct, 30, 34, 3, 300, truck: false);
            traffic.AddRoute(direct, 30, 33, 3, 300, truck: false);
            traffic.AddRoute(direct, 10, 11, 2, 400, truck: true);
            traffic.AddBus(3, 300);
            traffic.AddLocal(road - 1, road + 1, 2, 200);
            traffic.Publish();

            var north = traffic.Flow(3);
            Assert.Collection(north.Commuters, row =>
            {
                Assert.Equal(11, row.Trips);
                Assert.Equal(detour.ToArray(), row.Route);
                AssertCrosses(row.Route, road, 1);
            }, row => Assert.Equal((30, 33), (row.Origin, row.Destination)),
                row => Assert.Equal((30, 34), (row.Origin, row.Destination)));
            Assert.Equal(22, north.CarTrips);
            Assert.Equal(2, north.UnpairedCarTrips);
            Assert.Equal(2, Assert.Single(north.Trucks).Trips);
            Assert.Equal(1850 + 200 + 400 + 300, north.TotalLoad);
            Assert.Equal(100d * 400 / north.TotalLoad, north.TruckLoadShare, 8);
        }

        [Fact]
        public void EditsPublishFreshDataAndDemolishingTheSelectedRoadInvalidatesIt()
        {
            CitySimulation city = Sample(false, out int x, out int z);
            int road = CitySimulation.CellIndex(x + 1, z + 12);
            Assert.Equal(TrafficInspectionStatus.Unavailable, city.TrafficInspection(road, out _));
            city.InspectTrafficRoad(road);
            Assert.Equal(TrafficInspectionStatus.Updating, city.TrafficInspection(road, out _));
            var connected = Finish(city, road);
            int version = city.TrafficVersion;
            Assert.True(connected.Flow(3).TruckTrips > 0);

            Assert.True(city.TrySetCell(x + 1, z + 8, CellType.Empty));
            Assert.Equal(TrafficInspectionStatus.Updating, city.TrafficInspection(road, out var pending));
            Assert.Null(pending);
            var disconnected = Finish(city, road);
            Assert.Equal(version + 1, city.TrafficVersion);
            Assert.NotSame(connected, disconnected);
            Assert.Equal(0, disconnected.Flow(3).TotalLoad);
            Assert.Empty(disconnected.Flow(3).Trucks);

            Assert.True(city.TryUndoBuild());
            Assert.True(Finish(city, road).Flow(3).TruckTrips > 0);
            Assert.True(city.TrySetCell(x + 1, z + 12, CellType.Empty));
            Assert.Equal(TrafficInspectionStatus.Unavailable, city.TrafficInspection(road, out _));
        }

        [Fact]
        public void AddingABusRouteUpdatesBothDirectionsWithoutChangingSelection()
        {
            var (x, z) = FindLand(196, 4, 26);
            var cells = new Dictionary<(int, int), CityCell>();
            for (int dz = 0; dz < 26; dz++) cells[(x + 1, z + dz)] = Road;
            var stop = new CityCell { Type = CellType.CivicService, Model = BuildingModel.BusStop, Level = 1,
                Height = BuildingCatalog.Get(BuildingModel.BusStop).Height };
            cells[(x, z + 2)] = stop;
            cells[(x, z + 22)] = stop;
            var city = City(cells, deferTraffic: true);
            int road = CitySimulation.CellIndex(x + 1, z + 12);
            city.InspectTrafficRoad(road);
            Assert.Equal(0, Finish(city, road).Flow(3).TotalLoad);
            Assert.True(city.TrySetCell(x, z + 10, CellType.CivicService, BuildingModel.BusDepot));
            Assert.True(city.TryCreateBusRoute(new[]
            {
                CitySimulation.CellIndex(x, z + 2), CitySimulation.CellIndex(x, z + 22)
            }));
            Assert.Equal(TrafficInspectionStatus.Updating, city.TrafficInspection(road, out _));
            var result = Finish(city, road);
            Assert.Equal(3 * result.UnitsPerCar, result.Flow(3).BusLoad);
            Assert.Equal(3 * result.UnitsPerCar, result.Flow(2).BusLoad);
            Assert.Empty(result.Flow(3).Commuters);
            Assert.Empty(result.Flow(2).Trucks);
        }

        [Fact]
        public void InspectingSeveralRoadsDoesNotRepublishDispatchOrAdvanceTheTick()
        {
            var city = Sample(false, out int x, out int z);
            while (!city.AdvanceTraffic()) { }
            int version = city.TrafficVersion;
            int money = city.Money;
            int load = city.GetTrafficLoad(x + 1, z + 12);
            long tick = city.TickCount;
            for (int i = 8; i < 14; i++)
            {
                int road = CitySimulation.CellIndex(x + 1, z + i);
                city.InspectTrafficRoad(road);
                Assert.Equal(tick, Finish(city, road).Tick);
                Assert.Equal(version, city.TrafficVersion);
                Assert.Equal(load, city.GetTrafficLoad(x + 1, z + 12));
                Assert.Equal(money, city.Money);
            }
        }

        [Fact]
        public void FrameCanAdvanceWhileInspectionHasNoResultYet()
        {
            var city = Sample(false, out int x, out int z);
            while (!city.AdvanceTraffic()) { }
            int road = CitySimulation.CellIndex(x + 1, z + 12);
            city.InspectTrafficRoad(road);
            Assert.True(city.AdvanceTrafficFrame());
            Assert.Equal(city.TickCount, Finish(city, road).Tick);
        }

        private static CitySimulation Sample(bool oneWay, out int x, out int z)
        {
            (x, z) = FindLand(196, 4, 26);
            var cells = new Dictionary<(int, int), CityCell>();
            var tile = oneWay
                ? new CityCell { Type = CellType.Road, RoadType = RoadType.OneWay, OneWayExit = RoadConnections.North }
                : Road;
            for (int dz = 0; dz < 26; dz++) cells[(x + 1, z + dz)] = tile;
            cells[(x, z + 2)] = Factory();
            cells[(x + 2, z + 2)] = Plant;
            cells[(x, z + 22)] = new CityCell { Type = CellType.Commercial, Model = BuildingModel.Market, Level = 1, Height = 4f };
            cells[(x + 2, z + 23)] = Apartment(3);
            cells[(x, z + 24)] = Plant;
            return City(cells, deferTraffic: true);
        }

        private static TrafficFlowSnapshot Finish(CitySimulation city, int road)
        {
            int steps = 0;
            while (!city.AdvanceTraffic(32)) Assert.True(++steps < 10000);
            Assert.Equal(TrafficInspectionStatus.Ready, city.TrafficInspection(road, out var snapshot));
            return snapshot;
        }

        private static void AssertCrosses(int[] route, int road, int step)
        {
            bool crossed = false;
            for (int i = 0; i + 1 < route.Length; i++)
                if (route[i] == road && route[i + 1] == road + step) crossed = true;
            Assert.True(crossed);
        }
    }
}
