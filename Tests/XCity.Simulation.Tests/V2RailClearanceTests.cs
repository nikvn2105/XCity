using System;
using XCity.V2;
using Xunit;

namespace XCity.Simulation.Tests
{
    public sealed class V2RailClearanceTests
    {
        private const BuildingExtensionKind Shed = BuildingExtensionKind.FreightPlatformWing;

        private static RestoredCityV2 FlatCity()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(20, 0, 200);
            var b = new Vec3(490, 0, 200);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            return new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);
        }

        private static BuildingEntity Place(RestoredCityV2 city, BuildingModel model, Vec2 point)
        {
            Assert.True(city.Buildings.TryPlaceManual(model, point, 0, 1, out var command));
            Assert.True(city.Buildings.TryGet(command.BuildingId, out var station));
            Assert.True(station.Access.IsValid);
            return station;
        }

        [Theory]
        [InlineData(BuildingModel.RailStation, false, false, false)]
        [InlineData(BuildingModel.RailStation, true, true, false)]
        [InlineData(BuildingModel.LargeRailStation, false, true, false)]
        [InlineData(BuildingModel.LargeRailStation, true, false, false)]
        [InlineData(BuildingModel.RailStation, false, true, true)]
        [InlineData(BuildingModel.LargeRailStation, true, false, true)]
        public void AcceptedWingMustClearBothMovingBodies(BuildingModel model, bool railsFirst, bool reverse, bool curved)
        {
            var city = FlatCity();
            var point = new Vec2(250, model == BuildingModel.RailStation ? 208 : 212);
            var buildings = city.Buildings;
            Assert.True(buildings.TryQuoteManualPlacement(model, point, 0, 1, out var site));
            var station = railsFirst ? default : Place(city, model, point);
            var rail = city.Rails;
            float z = site.Position.Z;
            // A shallow bend crosses the station obliquely. The other case uses two straight edges.
            var a = new Vec3(50, 0, z + (curved ? -8 : 2));
            var b = new Vec3(450, 0, z + (curved ? 24 : 2));
            var from = rail.AddNode(a);
            var to = rail.AddNode(b);
            var curve = curved
                ? new CubicBezier3D(a, new Vec3(185, 0, z - 6), new Vec3(315, 0, z + 6), b)
                : CubicBezier3D.Line(a, b);
            rail.AddEdge(from, to, curve);
            if (!curved)
            {
                var delta = new Vec3(0, 0, TransportRules.ParallelRailSpacing);
                rail.AddEdge(rail.AddNode(a - delta), rail.AddNode(b - delta), CubicBezier3D.Line(a - delta, b - delta));
            }
            if (railsFirst) station = Place(city, model, point);
            Assert.True(city.StationNode(station.Id).IsValid);
            int money = buildings.Money;
            bool quoted = buildings.TryQuoteExtension(station.Id, "P", Shed, out var quote, out var issue);
            bool attached = buildings.TryAttachExtension(station.Id, "P", Shed, out var purchase);
            Assert.Equal(quoted, attached);
            if (!attached)
            {
                Assert.NotEqual(CampusIssue.None, issue);
                Assert.Equal(money, buildings.Money);
                Assert.Equal(0, buildings.CountExtensions(station.Id));
                return;
            }

            Assert.True(buildings.TryGet(purchase.BuildingId, out var wing));
            Assert.Equal(quote.Position, wing.Position);
            var train = rail.DispatchTrain(reverse ? to : from, reverse ? from : to,
                RailStockId.LocomotiveDiesel, new[] { RailStockId.PassengerHardSeat }, 14f);
            Assert.True(train.IsValid);
            int engineHits = 0, coachHits = 0;
            for (int step = 0; step < 1800 && !rail.HasArrived(train); step++)
            {
                rail.StepTrains(.05f);
                if (IntersectsShed(rail, train, 0, wing)) engineHits++;
                if (IntersectsShed(rail, train, 1, wing)) coachHits++;
            }
            Assert.True(rail.HasArrived(train), "Train did not complete the run.");
            Assert.True(engineHits + coachHits == 0,
                $"Train arrived. Shed intersections at 50 ms intervals: diesel={engineHits}, coach={coachHits}.");
        }

        private static bool IntersectsShed(RailNetworkV2 rail, EntityId train, int car, BuildingEntity wing)
        {
            // Solid core only, from BuildFreightPlatformWing and RailStockMeshes.Shell.
            // Trim both tapered ends and test a common body slice 2 m above the rail head.
            Assert.True(rail.SampleCar(train, car, out var front, out var rear, out _, out _));
            var mid = (front + rear) * .5f;
            float slice = mid.Y + .36f + 2f - wing.Position.Y;
            if (slice <= .82f || slice >= 5.42f) return false;
            var spec = RailStockCatalog.Get(car == 0 ? RailStockId.LocomotiveDiesel : RailStockId.PassengerHardSeat);
            var body = Obb2D.FromAngle(new Vec2(mid.X, mid.Z), spec.Length * .5f - 1.5f,
                spec.Width * .5f - .1f, MathF.Atan2(front.Z - rear.Z, front.X - rear.X));
            var center = wing.Footprint.Center - wing.Footprint.Axis.PerpLeft * (.20f * wing.Depth);
            var shed = Obb2D.FromAngle(center, .435f * wing.Width, .24f * wing.Depth, -wing.YawRadians);
            return Geometry2D.Overlaps(body, shed);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void OnlySecondTrackClipsShed_PreviewAndPurchaseRejectTogether(bool generated)
        {
            var city = FlatCity();
            var station = Place(city, BuildingModel.RailStation, new Vec2(250, 208));
            var buildings = city.Buildings;
            Assert.True(buildings.TryQuoteExtension(station.Id, "P", Shed, out var original, out _));
            var rail = city.Rails;
            // On the original 8 m deep wing even the second centre line misses the lot
            // by .30 m. Its train side reaches the shed wall at +3.52 m.
            float z = original.Position.Z + 8.3f;
            void Track(float atZ, bool pair)
            {
                var a = new Vec3(50, 0, atZ);
                var b = new Vec3(450, 0, atZ);
                var id = rail.AddEdge(rail.AddNode(a), rail.AddNode(b), CubicBezier3D.Line(a, b), isDoubleTrack: pair);
                Assert.True(rail.TryGetEdge(id, out var edge));
                if (pair) Assert.Equal(-TransportRules.ParallelRailSpacing, rail.ParallelTrackOffset(edge, true).Z, 3);
            }
            Track(z, generated);
            if (!generated)
            {
                Assert.True(buildings.TryQuoteExtension(station.Id, "P", Shed, out _, out _));
                Track(z - TransportRules.ParallelRailSpacing, false);
            }
            int money = buildings.Money;
            bool quoted = buildings.TryQuoteExtension(station.Id, "P", Shed, out _, out var issue);
            bool attached = buildings.TryAttachExtension(station.Id, "P", Shed, out _);
            Assert.False(quoted || attached, $"quoted={quoted}, attached={attached}");
            Assert.NotEqual(CampusIssue.None, issue);
            Assert.Equal(money, buildings.Money);
            Assert.Equal(0, buildings.CountExtensions(station.Id));
        }

        [Theory]
        [InlineData(RailNetworkV2.UndergroundDepthMeters, true)]
        [InlineData(12f, false)]
        public void DifferentLevelAllowsPaidWingAndUndoRedo(float height, bool underground)
        {
            var city = FlatCity();
            var station = Place(city, BuildingModel.RailStation, new Vec2(250, 208));
            var rail = city.Rails;
            var a = new Vec3(50, height, station.Position.Z);
            var b = new Vec3(450, height, station.Position.Z);
            var edge = rail.AddEdge(rail.AddNode(a, isUnderground: underground), rail.AddNode(b, isUnderground: underground),
                CubicBezier3D.Line(a, b), isDoubleTrack: true, isUnderground: underground);
            Assert.True(edge.IsValid);
            Assert.False(city.StationNode(station.Id).IsValid);
            var buildings = city.Buildings;
            int before = buildings.Money;
            Assert.True(buildings.TryQuoteExtension(station.Id, "P", Shed, out var quote, out _));
            Assert.True(buildings.TryAttachExtension(station.Id, "P", Shed, out var purchase));
            int paid = buildings.Money;
            Assert.True(paid < before);
            Assert.True(purchase.Undo());
            Assert.Equal(before, buildings.Money);
            Assert.Equal(0, buildings.CountExtensions(station.Id));
            Assert.True(purchase.Redo());
            Assert.Equal(paid, buildings.Money);
            Assert.True(buildings.TryGet(purchase.BuildingId, out var restored));
            Assert.Equal(quote.Position, restored.Position);
            Assert.Equal(Shed, restored.ExtensionKind);
            Assert.True(rail.TryGetEdge(edge, out _));
        }

        [Fact]
        public void UpgradeWithoutBuyingBlockedSlotsPreservesStopRoadRouteAndMoneyThroughUndoRedo()
        {
            var city = FlatCity();
            var station = Place(city, BuildingModel.RailStation, new Vec2(160, 208));
            var far = Place(city, BuildingModel.LargeRailStation, new Vec2(360, 212));
            var a = new Vec3(20, 0, station.Position.Z);
            var b = new Vec3(490, 0, station.Position.Z);
            var rail = city.Rails;
            rail.AddEdge(rail.AddNode(a), rail.AddNode(b), CubicBezier3D.Line(a, b));
            var stop = city.StationNode(station.Id);
            Assert.True(rail.TryGetNode(stop, out var node));
            Assert.True(city.StationNode(far.Id).IsValid);
            var stops = new[] { new SavedId(station.Id), new SavedId(far.Id) };
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.RailPassenger, stops, "A-B", out var route));
            var economy = city.Economy;
            Assert.True(economy.TryBuyTrainConsist(city.Transit, route.Value, RailStockId.LocomotiveDiesel,
                new[] { RailStockId.PassengerHardSeat }, out var train, out _, out _));
            int money = economy.AvailableFunds;
            Assert.True(economy.TryDryRunUpgradeRailStation(station.Id, out var center, out var issue), issue.ToString());
            Assert.Equal(money, economy.AvailableFunds);
            Assert.True(economy.TryUpgradeRailStation(station.Id, out var undo, out var redo, out issue), issue.ToString());
            Check(BuildingModel.LargeRailStation, center, money - BuildingManagerV2.RailStationUpgradeCost);
            Assert.True(undo());
            Check(BuildingModel.RailStation, station.Footprint.Center, money);
            Assert.True(redo());
            Check(BuildingModel.LargeRailStation, center, money - BuildingManagerV2.RailStationUpgradeCost);

            void Check(BuildingModel expected, Vec2 expectedCenter, int funds)
            {
                Assert.True(city.Buildings.TryGet(station.Id, out var current));
                Assert.Equal(expected, current.Model);
                Assert.Equal(expectedCenter, current.Footprint.Center);
                Assert.Equal(0f, Vec2.Dot(current.Footprint.Center - station.Footprint.Center, station.Footprint.Axis), 3);
                Assert.Equal(station.Access.EdgeId, current.Access.EdgeId);
                Assert.True(current.Access.IsValid);
                Assert.Equal(stop, city.StationNode(station.Id));
                Assert.True(rail.TryGetNode(stop, out var actual));
                Assert.Equal(node.Position, actual.Position);
                Assert.True(city.Transit.TryGetRoute(route.Value, out var line));
                Assert.Equal(stops, line.Stops);
                Assert.True(city.Transit.TryGetConsist(train, out var consist));
                Assert.Equal(route, consist.RouteId);
                Assert.Equal(funds, economy.AvailableFunds);
            }
        }
    }
}
