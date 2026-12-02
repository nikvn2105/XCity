using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class OutsideTrafficTests
    {
        [Fact]
        public void FirstArrivalsWaitThenJoinTheGateRampAndLocalRoad()
        {
            var city = StarterCity();
            var street = BuildInterchange(city, out var home);
            int lot = CitySimulation.CellIndex(home.X, home.Z);
            Assert.True(city.TrySetCell(home.X, home.Z, CellType.Residential));
            Assert.Equal(0, city.PendingMoveIns);
            Assert.True(city.TryBuildRoad(street.Skip(2), RoadType.Street));
            var last = street[^1];
            var previous = street[^2];
            Assert.True(city.TrySetCell(home.X + last.X - previous.X, home.Z + last.Z - previous.Z, CellType.PowerPlant));
            for (int i = 0; i < 100 && city.PendingMoveIns == 0; i++) city.Tick();
            Assert.Equal(1, city.PendingMoveIns);
            var route = new OutsideRoute();
            bool Ready(int target) => city.TryFindOutsideRoute(
                city.BuildingAccessRoad(target / CitySimulation.GridSize, target % CitySimulation.GridSize), false, route);
            Assert.False(city.TryDispatchMoveIn(Ready, out _));
            Assert.Equal(1, city.PendingMoveIns);
            Assert.True(city.TryBuildRoad(street.Take(2), RoadType.Street));
            Assert.True(city.TryDispatchMoveIn(Ready, out int dispatched));
            Assert.Equal(lot, dispatched);
            Assert.Equal(1, city.ActiveMoveIns);
            Assert.Equal(0, city.PendingMoveIns);
            Assert.True(city.MapGates.ContainsKey(route.Gate));
            Assert.NotNull(route.Highway.Last().Ramp);
            Assert.False(route.Highway.Last().Ramp.Entrance);
            Assert.NotEmpty(route.Streets);
            Assert.True(city.IsOutsideStreetRouteValid(route.Road, route.BankHeading, route.Streets, 0));
            Assert.Equal(city.BuildingAccessRoad(home.X, home.Z), FollowStreet(route.Road, route.Streets));

            var save = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(save);
            Assert.True(CitySimulation.TryRestore(save, out var restored));
            Assert.Equal(1, restored.PendingMoveIns);
            save.schemaVersion = CitySimulation.OutsideTrafficSchemaVersion - 1;
            Assert.True(CitySimulation.TryRestore(save, out var legacy));
            Assert.Equal(0, legacy.PendingMoveIns);
            city.FinishMoveIn(lot, arrived: true);
            Assert.Equal(0, city.ActiveMoveIns);
            Assert.Equal(0, city.PendingMoveIns);
        }

        [Fact]
        public void MoveInLimitIsSixAndRemovingAFoundationDropsItsTrip()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var city = new CitySimulation { Sandbox = true };
            var (x, z) = NetworkTests.FindLand(248, 9, 2);
            for (int i = 0; i < 8; i++)
            {
                Assert.True(city.TrySetCell(x + i, z, CellType.Residential));
                city.QueueMoveIn(CitySimulation.CellIndex(x + i, z));
            }
            Assert.Equal(8, city.PendingMoveIns);
            Assert.True(city.TrySetCell(x + 7, z, CellType.Empty));
            for (int i = 0; i < 6; i++) Assert.True(city.TryDispatchMoveIn(_ => true, out _));
            Assert.False(city.TryDispatchMoveIn(_ => true, out _));
            Assert.Equal(1, city.PendingMoveIns);
            Assert.True(city.TrySetCell(x, z, CellType.Empty));
            Assert.True(city.TryDispatchMoveIn(_ => true, out _));
            Assert.Equal(6, city.ActiveMoveIns);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MissingLocalSupplyUsesOutsideFreightWithoutChangingCargoAccounting(bool localFactory)
        {
            var city = StarterCity();
            var street = BuildInterchange(city, out var shop);
            Assert.True(city.TryBuildRoad(street, RoadType.Street));
            Assert.True(city.TrySetCell(shop.X, shop.Z, CellType.Commercial));
            var next = street[^1];
            var (fx, fz) = (next.X + shop.X - street[^2].X, next.Z + shop.Z - street[^2].Z);
            if (localFactory) Assert.True(city.TrySetCell(fx, fz, CellType.Industrial));
            var snapshot = city.CreateSnapshot();
            for (int i = 0; i < snapshot.cells.Length; i++)
                if (snapshot.cells[i].Type is CellType.Commercial or CellType.Industrial)
                {
                    snapshot.cells[i].Level = 1;
                    snapshot.cells[i].Height = 3f;
                }
            Assert.True(CitySimulation.TryRestore(snapshot, out city));
            city.Tick();

            int target = CitySimulation.CellIndex(shop.X, shop.Z);
            Assert.True(city.FreightMissions.TryDispatch(order => order.Destination == target, out var delivery));
            Assert.Equal(localFactory ? FreightSource.Industry : FreightSource.OffMap, delivery.Source);
            Assert.Equal(!localFactory, city.NeedsCargoDelivery(shop.X, shop.Z));
            Assert.Equal(0, city.CargoExports);
        }

        [Fact]
        public void SurplusIndustryCanExportVisuallyOnTheEntranceRamp()
        {
            var city = StarterCity();
            var street = BuildInterchange(city, out var factory);
            Assert.True(city.TryBuildRoad(street, RoadType.Street));
            Assert.True(city.TrySetCell(factory.X, factory.Z, CellType.Industrial));
            var snapshot = city.CreateSnapshot();
            int industry = CitySimulation.CellIndex(factory.X, factory.Z);
            int at = System.Array.IndexOf(snapshot.cellIndices, industry);
            snapshot.cells[at].Level = 1;
            snapshot.cells[at].Height = 3f;
            Assert.True(CitySimulation.TryRestore(snapshot, out city));
            city.Tick();
            Assert.True(city.FreightMissions.TryDispatch(order => order.IsOutsideExport, out var export));
            Assert.Equal(industry, export.Origin);
            var route = new OutsideRoute();
            Assert.True(city.TryFindOutsideRoute(city.BuildingAccessRoad(factory.X, factory.Z), export: true, route));
            Assert.True(route.Highway[0].Ramp.Entrance);
            Assert.Equal(route.Highway[0].Ramp.Bank, FollowStreet(route.Road, route.Streets));
            Assert.Equal(1, city.IndustrialGateExports);
            Assert.Equal(1, city.CargoExports);
            Assert.Equal(CitySimulation.GateExportIncome, city.LastBudget.CargoExportIncome);
        }

        [Fact]
        public void OutsideAndLocalFreightShareOneDispatchLimit()
        {
            var queue = new FreightMissionQueue();
            for (int i = 0; i < 12; i++)
                queue.EnqueueContainer(new FreightOrder(FreightSource.PortYard, 3, i), 1);
            for (int i = 12; i < 18; i++)
                queue.EnqueueShop(new FreightOrder(FreightSource.OffMap, -1, i), needsDelivery: true, assigned: false);
            for (int i = 0; i < FreightMissionQueue.ActiveLimit; i++)
                Assert.True(queue.TryDispatch(_ => true, out _));
            Assert.False(queue.TryDispatch(_ => true, out _));
            Assert.Equal(2, queue.PendingCount);
        }

        private static CitySimulation StarterCity()
        {
            WorldTerrain.Use(new MapSpec(MapStyle.Continent, 9));
            var city = new CitySimulation { Sandbox = true };
            Assert.True(city.TryGenerateStarterHighway());
            return city;
        }

        private static (int X, int Z)[] BuildInterchange(CitySimulation city, out (int X, int Z) home)
        {
            foreach (var road in city.Highways.Values)
            foreach (int cell in road.Tiles.Keys)
            {
                if (city.QuoteDiamond(cell / CitySimulation.GridSize, cell % CitySimulation.GridSize, out var plan) != DiamondQuote.Ready)
                    continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    var street = Enumerable.Range(6, 5).Select(offset => plan.CrossSection(side * offset)).ToArray();
                    var site = street[^2];
                    home = (site.X + plan.Dx, site.Z + plan.Dz);
                    var second = (street[^1].X + plan.Dx, street[^1].Z + plan.Dz);
                    if (!street.All(Free) || !Free(home) || !Free(second)) continue;
                    Assert.True(city.TryBuildDiamond(plan.Saved.x, plan.Saved.z));
                    return street;
                }
            }
            throw new System.InvalidOperationException("Fixture requires a diamond with room for a local approach.");

            bool Free((int X, int Z) p) => CitySimulation.IsBuildable(p.X, p.Z) &&
                city.GetCell(p.X, p.Z).Type == CellType.Empty && city.ElevatedHighwayAt(p.X, p.Z) == 0;
        }

        private static int FollowStreet(int start, IEnumerable<int> route)
        {
            foreach (int direction in route)
                start += direction == 0 ? -CitySimulation.GridSize : direction == 1 ? CitySimulation.GridSize : direction == 2 ? -1 : 1;
            return start;
        }
    }
}
