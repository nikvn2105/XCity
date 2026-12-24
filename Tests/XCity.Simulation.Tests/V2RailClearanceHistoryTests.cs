using System;
using System.IO;
using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Simulation.Tests
{
    public sealed class V2RailClearanceHistoryTests
    {
        private const BuildingExtensionKind Shed = BuildingExtensionKind.FreightPlatformWing;

        private static RestoredCityV2 Setup(out EntityId station)
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(20, 0, 200);
            var b = new Vec3(490, 0, 200);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            var city = new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(250, 208), 0, 1, out var placed));
            station = placed.BuildingId;
            return city;
        }

        private static EntityId Line(RailNetworkV2 rail, float x, float z)
        {
            var a = new Vec3(x - 45, 0, z);
            var b = new Vec3(x + 45, 0, z);
            return rail.AddEdge(rail.AddNode(a), rail.AddNode(b), CubicBezier3D.Line(a, b));
        }

        [Fact]
        public void RoadsideStation_CannotCurveThroughTheStraightBoardingStrip()
        {
            var city = Setup(out var id);
            Assert.True(city.Buildings.TryGet(id, out var station));
            float z = station.Position.Z;
            // Cross the platform near its east end while clearing the entrance building.
            var a = new Vec3(250, 0, z);
            var c = new Vec3(310, 0, z - 4);
            var bend = new CubicBezier3D(a, new Vec3(275, 0, z), new Vec3(296, 0, z), c);
            Assert.False(city.Rails.CanPlaceTrack(bend, false));
            Assert.True(city.Rails.CanPlaceTrack(CubicBezier3D.Line(a, new Vec3(310, 0, z)), false));
        }

        [Fact]
        public void RoadsideStation_CurvedTrackAndBadTerrainCannotConsumeMoney()
        {
            var city = Setup(out var id);
            var b = city.Buildings;
            Assert.True(b.TryGet(id, out var station));
            float z = station.Position.Z;
            var curve = new CubicBezier3D(new Vec3(160, 0, z), new Vec3(220, 0, z - 13),
                new Vec3(280, 0, z - 13), new Vec3(340, 0, z));
            Assert.False(city.Rails.CanPlaceTrack(curve, false));
            int cash = b.Money;
            Assert.True(b.TryQuoteExtension(id, "P", Shed, out var quote, out _));
            int x = (int)MathF.Round(quote.Position.X / 4);
            int row = (int)MathF.Round(quote.Position.Z / 4);
            b.Terrain.SetHeight(x * 129 + row, 20);
            Assert.False(b.TryAttachExtension(id, "P", Shed, out _));
            Assert.Equal(cash, b.Money);
            Assert.Equal(0, b.CountExtensions(id));
        }

        [Fact]
        public void RoadsideStation_OppositeSideFreightAccessSurvivesUpgradeAndReload()
        {
            var city = Setup(out _);
            var b = city.Buildings;
            Assert.True(b.TryPlaceManual(BuildingModel.RailStation, new Vec2(260, 192), 0, 1, out var placed));
            Assert.True(b.TryGet(placed.BuildingId, out var station));
            Assert.True(b.TryAttachExtension(station.Id, "P", Shed, out var buy));
            Assert.True(b.TryGet(buy.BuildingId, out var part));
            Assert.True(part.Position.Z > station.Position.Z && part.Position.Z < part.Access.RoadPoint.Z);
            Assert.True(part.Access.RoadPoint.X > station.Position.X + 20);
            Assert.True(b.TryUpgradeRailStation(station.Id, out var issue), issue.ToString());
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(CitySnapshotV2.Capture(city), out var restored));
            Assert.True(restored.Buildings.TryGet(part.Id, out var load));
            Assert.Equal(new SavedPoint(part.Position).Value, load.Position);
            Assert.Equal(part.Access.RoadPoint.X, load.Access.RoadPoint.X, 2);
            Assert.Equal(station.Id, load.ParentBuildingId);
        }

        [Fact]
        public void RoadsideStation_ShortStreetCannotServeFreightGate()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(229, 0, 200);
            var b = new Vec3(320, 0, 200);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var manager = new BuildingManagerV2(roads, terrain, 500000);
            Assert.True(manager.TryPlaceManual(BuildingModel.RailStation, new Vec2(250, 208), 0, 1, out var placed));
            int cash = manager.Money;
            Assert.False(manager.TryQuoteExtension(placed.BuildingId, "P", Shed, out _, out var issue));
            Assert.Equal(CampusIssue.Road, issue);
            Assert.False(manager.TryAttachExtension(placed.BuildingId, "P", Shed, out _));
            Assert.Equal(cash, manager.Money);
        }

        [Fact]
        public void RoadsideStation_KeepsFreightOnTheStreetAndRejectsClippedFrontage()
        {
            var city = Setup(out var id);
            var b = city.Buildings;
            Assert.True(b.TryGet(id, out var station));
            Assert.True(b.TryQuoteExtension(id, "P", Shed, out var wing, out _));
            var forward = station.Footprint.Axis.PerpLeft;
            var offset = wing.Footprint.Center - station.Footprint.Center;
            Assert.Equal(station.Depth * .5f, Vec2.Dot(offset, forward) + wing.Depth * .5f, 3);
            Assert.Equal((station.Width + wing.Width) * .5f, Vec2.Dot(offset, station.Footprint.Axis), 3);
            Assert.True(Vec2.Dot(offset, forward) - wing.Depth * .5f > 4.62f);
            int money = b.Money;
            Assert.False(b.TryPlaceManual(BuildingModel.RailStation, new Vec2(360, 208), 0, 9, out _));
            Assert.False(b.TryPlaceManual(BuildingModel.RailStation, new Vec2(250, 410), 0, 1, out _));
            Assert.Equal(money, b.Money);
        }

        [Fact]
        public void RoadsideStation_HallRejectsRailInEitherOrderBeforePayment()
        {
            var city = Setup(out var id);
            var b = city.Buildings;
            Assert.True(b.TryGet(id, out var station));
            float z = station.Position.Z - 9;
            var line = CubicBezier3D.Line(new Vec3(50, 0, z), new Vec3(450, 0, z));
            Assert.False(city.Rails.CanPlaceTrack(line, false));
            Assert.True(b.RemoveBuilding(id));
            Line(city.Rails, station.Position.X, z);
            int money = b.Money;
            Assert.False(b.TryQuoteManualPlacement(BuildingModel.RailStation, new Vec2(250, 208), 0, 1, out _));
            Assert.False(b.TryPlaceManual(BuildingModel.RailStation, new Vec2(250, 208), 0, 1, out _));
            Assert.Equal(money, b.Money);
        }

        [Fact]
        public void RedoAfterNewRailRechecksPaidWing()
        {
            var city = Setup(out var id);
            var b = city.Buildings;
            Assert.True(b.TryAttachExtension(id, "P", Shed, out var buy));
            Assert.True(b.TryGet(buy.BuildingId, out var wing));
            Assert.True(buy.Undo());
            var cash = b.Money;
            Line(city.Rails, wing.Position.X, wing.Position.Z);
            Assert.False(buy.Redo());
            Assert.Equal(cash, b.Money);
            Assert.Equal(0, b.CountExtensions(id));
        }

        [Fact]
        public void SecondaryTrackUpgradeRechecksPaidWing()
        {
            var city = Setup(out var id);
            var b = city.Buildings;
            Assert.True(b.TryAttachExtension(id, "P", Shed, out var buy));
            Assert.True(b.TryGet(buy.BuildingId, out var wing));
            var edge = Line(city.Rails, wing.Position.X, wing.Position.Z + 7);
            int cash = b.Money;
            Assert.False(city.Rails.TryUpgradeEdgeToDoubleTrack(edge));
            Assert.True(city.Rails.TryGetEdge(edge, out var track));
            Assert.False(track.IsDoubleTrack);
            Assert.Equal(cash, b.Money);
        }

        [Fact]
        public void RemovalUndoMustRecheckChildrenBeforeRestoringParent()
        {
            var city = Setup(out var id);
            var b = city.Buildings;
            Assert.True(b.TryAttachExtension(id, "P", Shed, out var buy));
            Assert.True(b.TryGet(buy.BuildingId, out var wing));
            Assert.True(b.TryRemoveBuilding(id, out var restore, out _));
            var rail = city.Rails;
            var track = Line(rail, wing.Position.X, wing.Position.Z);
            Assert.False(restore());
            Assert.False(b.TryGet(id, out _));
            Assert.True(rail.RemoveEdge(track));
            Assert.True(restore());
            Assert.True(b.TryGet(wing.Id, out _));
        }

        [Fact]
        public void DoubleUpgradeFollowsReversedNeighbourWhenChoosingTrackSide()
        {
            var city = Setup(out var id);
            Assert.True(city.Buildings.TryAttachExtension(id, "P", Shed, out var buy));
            Assert.True(city.Buildings.TryGet(buy.BuildingId, out var wing));
            var a = wing.Position + new Vec3(-90, 0, 7);
            var b = wing.Position + new Vec3(-45, 0, 7);
            var c = wing.Position + new Vec3(45, 0, 7);
            var rail = city.Rails;
            var joint = rail.AddNode(b);
            rail.AddEdge(rail.AddNode(a), joint, CubicBezier3D.Line(a, b), isDoubleTrack: true);
            var next = rail.AddEdge(rail.AddNode(c), joint, CubicBezier3D.Line(c, b));
            Assert.Equal(0, rail.UpgradeToDoubleTrackCost(next));
            Assert.False(rail.TryUpgradeEdgeToDoubleTrack(next));
        }

        [Fact]
        public void GroundRoadRejectsCrossingButNotAnElevatedSpan()
        {
            var city = Setup(out _);
            foreach (int height in new[] { 0, 12 })
            {
                var curve = CubicBezier3D.Line(new Vec3(70, height, 100), new Vec3(70, height, 300));
                Assert.Equal(height == 12, city.Rails.CanPlaceTrack(curve, false, roads: city.Roads));
            }
        }

        [Fact]
        public void MoveDoesNotCarryShedIntoRail()
        {
            var city = Setup(out var id);
            var b = city.Buildings;
            Assert.True(b.TryAttachExtension(id, "P", Shed, out var buy));
            Assert.True(b.TryGet(buy.BuildingId, out var wing));
            var target = new Vec2(380, 208);
            Assert.True(b.TryQuoteMove(id, target, 0, out _));
            Line(city.Rails, wing.Position.X + 130, wing.Position.Z);
            int cash = b.Money;
            Assert.False(b.TryQuoteMove(id, target, 0, out _));
            Assert.False(b.TryMove(id, target, 0, out _));
            Assert.True(b.TryGet(wing.Id, out var current));
            Assert.Equal(wing.Position, current.Position);
            Assert.Equal(cash, b.Money);
        }

        [Fact]
        public void UpgradeKeepsPurchasedModuleEvenWhenLargeSlotHasDifferentKinds()
        {
            var city = Setup(out var id);
            var b = city.Buildings;
            Assert.True(b.TryAttachExtension(id, "T2", BuildingExtensionKind.TractorGarage, out var buy));
            Assert.True(b.TryGet(buy.BuildingId, out var wing));
            Assert.True(b.TryUpgradeRailStation(id, out var undo, out var redo, out var issue), issue.ToString());
            Check();
            Assert.True(undo());
            Check();
            Assert.True(redo());
            Check();

            void Check()
            {
                Assert.True(b.TryGet(wing.Id, out var current));
                Assert.Equal(wing.Position, current.Position);
                Assert.Equal(wing.Footprint, current.Footprint);
                Assert.Equal(wing.ExtensionKind, current.ExtensionKind);
                Assert.Equal(wing.ParentBuildingId, current.ParentBuildingId);
                Assert.False(b.TryAttachExtension(id, "T2", BuildingExtensionKind.ContainerYard, out _));
            }
        }

        [Fact]
        public void InsufficientFundsCannotConsumeUpgrade()
        {
            var city = Setup(out var id);
            var b = city.Buildings;
            b.ApplyOperatingResult(BuildingManagerV2.RailStationUpgradeCost - 1 - b.Money);
            int cash = b.Money;
            Assert.False(b.TryUpgradeRailStation(id, out var issue));
            Assert.Equal(RailStationUpgradeIssue.InsufficientFunds, issue);
            Assert.Equal(cash, b.Money);
        }

        [Fact]
        public void UpgradedStationRemembersOriginalSideOfPhysicalPairOnReload()
        {
            var city = Setup(out var id);
            Assert.True(city.Buildings.TryGet(id, out var small));
            Line(city.Rails, small.Position.X, small.Position.Z - 2);
            var original = city.StationNode(id);
            Assert.True(original.IsValid);
            Line(city.Rails, small.Position.X, small.Position.Z + 2);
            Assert.True(city.Buildings.TryUpgradeRailStation(id, out var issue), issue.ToString());
            Assert.Equal(original, city.StationNode(id));
            var snapshot = CitySnapshotV2.Capture(city);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Equal(original, restored.StationNode(id));
        }

        [Fact]
        public void LegacySampleKeepsPurchasedYardsRoutesConsistsAndMoneyAcrossTwoLoads()
        {
            var options = new JsonSerializerOptions { IncludeFields = true };
            var path = Path.Combine(AppContext.BaseDirectory, "../../../../../Assets/Resources/XCityDemoCityV2.json");
            var original = JsonSerializer.Deserialize<CitySnapshotV2>(File.ReadAllText(path), options);
            Assert.Equal(2, Array.FindAll(original.Buildings, b => b.ExtensionKind == BuildingExtensionKind.ContainerYard).Length);
            Assert.Equal(2, Array.FindAll(original.Buildings, b => b.ExtensionKind == BuildingExtensionKind.FreightPlatformWing).Length);
            var data = original;
            for (int i = 0; i < 2; i++)
            {
                Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(data, out var city));
                foreach (var part in original.Buildings)
                {
                    if (part.ExtensionKind is not (BuildingExtensionKind.FreightPlatformWing or
                        BuildingExtensionKind.ContainerYard)) continue;
                    Assert.True(city.Buildings.TryGet(part.Id.Value, out var current));
                    Assert.Equal(part.ParentBuildingId.Value, current.ParentBuildingId);
                    Assert.Equal(part.ExtensionKind, current.ExtensionKind);
                    Assert.Equal(part.SlotName, current.SlotName);
                    Assert.Equal(part.Position.Value, current.Position);
                    Assert.False(city.Buildings.TryAttachExtension(current.ParentBuildingId,
                        part.SlotName, current.ExtensionKind, out _));
                }
                data = CitySnapshotV2.Capture(city);
                Assert.Equal(original.Money, data.Money);
                Assert.Equal(original.TransitRoutes.Length, data.TransitRoutes.Length);
                Assert.Equal(original.TrainConsists.Length, data.TrainConsists.Length);
                data = JsonSerializer.Deserialize<CitySnapshotV2>(JsonSerializer.Serialize(data, options), options);
            }
        }
    }
}
