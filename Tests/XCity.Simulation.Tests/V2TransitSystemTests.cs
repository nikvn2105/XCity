using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2TransitSystemTests
    {
        private static SavedId Id(int index) => new SavedId(new EntityId(index, 1));

        [Fact]
        public void StopsAreReusedAndRoutesValidated()
        {
            var transit = new TransitSystemV2(null, null);
            var edge = new EntityId(3, 1);
            var a = transit.FindOrAddStop(edge, 10, 1, out bool created);
            Assert.True(created);
            var again = transit.FindOrAddStop(edge, 18, 1, out created);
            Assert.False(created);
            Assert.Equal(a.Index, again.Index);
            var b = transit.FindOrAddStop(edge, 60, -1, out created);
            Assert.True(created);
            Assert.Equal(2, transit.Stops.Count);

            Assert.False(transit.CanCreateRoute(TransitModeV2.Bus, new[] { a }));
            Assert.False(transit.CanCreateRoute(TransitModeV2.Bus, new[] { a, a }));
            Assert.False(transit.CanCreateRoute(TransitModeV2.Bus, new[] { a, Id(77) }));
            int version = transit.Version;
            Assert.True(transit.TryCreateRoute(TransitModeV2.Bus, new List<SavedId> { a, b }, "Tuyến buýt 1", out var route));
            Assert.True(transit.Version > version);
            Assert.Equal(1, transit.CountRoutes(TransitModeV2.Bus));
            Assert.True(transit.TryCreateRoute(TransitModeV2.Metro, new[] { Id(5), Id(6) }, "Tuyến metro 1", out _));
            Assert.True(transit.RemoveRoute(route));
            Assert.Equal(0, transit.CountRoutes(TransitModeV2.Bus));
            Assert.Single(transit.Routes);
        }

        [Fact]
        public void YardsAreCappedAndLengthenFreightTrains()
        {
            var transit = new TransitSystemV2(null, null);
            var station = new EntityId(9, 1);
            var port = new EntityId(10, 1);
            Assert.Equal(4, transit.FreightCars(station, port));
            for (int i = 0; i < TransitSystemV2.MaxYardsPerOwner; i++) Assert.True(transit.AddYard(station));
            Assert.False(transit.AddYard(station));
            Assert.True(transit.AddYard(port));
            Assert.Equal(12, transit.FreightCars(station, port));
            Assert.True(transit.RemoveYard(port));
            Assert.Equal(0, transit.YardCount(port));
        }

        [Fact]
        public void BuildingAndUndoingTransitRouteReconcilesBalanceAndCapitalSpending()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, 5000);
            var stops = new[] { Id(1), Id(2) };
            int price = TransitSystemV2.RouteCost(TransitModeV2.Ferry, stops.Length);
            Assert.False(city.Economy.TryBuildTransitRoute(city.Transit, TransitModeV2.Metro, stops, "", out _));
            Assert.Empty(city.Transit.Routes);
            Assert.Equal(5000, city.Economy.Money);

            Assert.True(city.Economy.TryBuildTransitRoute(city.Transit, TransitModeV2.Ferry, stops, "Tuyến phà", out var undo));
            Assert.Single(city.Transit.Routes);
            Assert.Equal(5000 - price, city.Economy.Money);
            Assert.Equal(price, city.Economy.CumulativeCapex);
            Assert.True(undo());
            Assert.False(undo());
            Assert.Empty(city.Transit.Routes);
            Assert.Equal(5000, city.Economy.Money);
            Assert.Equal(0, city.Economy.CumulativeCapex);
        }

        [Fact]
        public void RoutesAndYardsSurviveSnapshotAndOldSavesLoad()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic);
            var stop = city.Transit.FindOrAddStop(new EntityId(1, 1), 5, 1, out _);
            var stop2 = city.Transit.FindOrAddStop(new EntityId(1, 1), 40, 1, out _);
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Bus, new[] { stop, stop2 }, "Tuyến buýt 1", out _));
            Assert.True(city.Transit.AddYard(new EntityId(4, 1)));
            var snapshot = CitySnapshotV2.Capture(city);
            Assert.Equal(2, snapshot.FormatVersion);
            Assert.Single(snapshot.Yards);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Single(restored.Transit.Routes);
            Assert.Equal(2, restored.Transit.Stops.Count);
            Assert.Equal(1, restored.Transit.YardCount(new EntityId(4, 1)));

            snapshot.Yards = null;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var legacy));
            Assert.Empty(legacy.Transit.Yards);
        }
    }
}
