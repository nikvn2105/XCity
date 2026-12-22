using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2BuildingTransferTests
    {
        [Fact]
        public void MoveKeepsIdentityAndUndoRestoresPoseAndMoney()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var buildings = new BuildingManagerV2(new RoadNetworkV2(terrain.WorldSize), terrain, 10000);
            var roads = buildings.Roads;
            var a = new Vec3(20, 0, 42);
            var b = new Vec3(180, 0, 136);
            var street = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            Assert.True(buildings.TryPlaceManual(BuildingModel.SmallPark, new Vec2(64, 64), 0, 1, out var placed));
            var id = placed.BuildingId;
            int money = buildings.Money;
            Assert.True(buildings.TryGet(id, out var original));
            Assert.False(buildings.TryMove(id, new Vec2(-12, -12), 0, out _));
            Assert.Equal(money, buildings.Money);
            Assert.True(buildings.TryMove(id, new Vec2(120, 120), .5f, out var moved));
            Assert.Equal(id, moved.BuildingId);
            Assert.True(buildings.TryGet(id, out var result));
            Assert.Equal(original.Level, result.Level);
            Assert.Equal(street, result.Access.EdgeId);
            Assert.Equal(System.MathF.Atan2(-result.Access.OutwardNormal.X, -result.Access.OutwardNormal.Z), result.YawRadians);
            Assert.Equal(money - BuildingCatalog.Get(original.Model).Cost / 5, buildings.Money);
            Assert.True(moved.Undo());
            Assert.True(buildings.TryGet(id, out result));
            Assert.Equal(original.Position, result.Position);
            Assert.Equal(original.YawRadians, result.YawRadians);
            Assert.Equal(money, buildings.Money);
            Assert.True(moved.Redo());
        }

        [Fact]
        public void DuplicateStartsFreshWithSameModelAndOutput()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var buildings = new BuildingManagerV2(new RoadNetworkV2(terrain.WorldSize), terrain, 10000);
            var roads = buildings.Roads;
            var a = new Vec3(20, 0, 42);
            var b = new Vec3(180, 0, 136);
            var street = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            Assert.True(buildings.TryPlaceManual(BuildingModel.SmallPark, new Vec2(64, 64), 0, 1, out var placed));
            ref var source = ref buildings.GetSimulationRef(placed.BuildingId);
            source.Level = 3;
            source.UtilityOutput = 75;
            int money = buildings.Money;
            Assert.True(buildings.TryDuplicate(placed.BuildingId, new Vec2(120, 120), .5f, out var copied));
            Assert.NotEqual(placed.BuildingId, copied.BuildingId);
            Assert.True(buildings.TryGet(copied.BuildingId, out var result));
            Assert.Equal(street, result.Access.EdgeId);
            Assert.Equal(BuildingModel.SmallPark, result.Model);
            Assert.Equal(1, result.Level);
            Assert.Equal(75, result.UtilityOutput);
            Assert.Equal(money - BuildingCatalog.Get(result.Model).Cost, buildings.Money);
            Assert.True(copied.Undo());
            Assert.False(buildings.TryGet(copied.BuildingId, out _));
            Assert.Equal(money, buildings.Money);
            Assert.True(copied.Redo());
        }

        [Fact]
        public void CampusTransfersAtomicallyAcrossRoadWithWingAndRoundTripsTheSave()
        {
            var city = CityOnRoad();
            var buildings = city.Buildings;
            var source = Place(buildings, BuildingModel.Preschool, 100, 238);
            Assert.True(CampusCatalog.TryLayout(source, out var layout));
            Assert.True(buildings.TryAttachExtension(source.Id, layout.Slots[0].Name, BuildingExtensionKind.SchoolWing, out var wing));
            Assert.True(buildings.TryGet(wing.BuildingId, out var originalWing));
            ref var original = ref buildings.GetSimulationRef(source.Id);
            original.Level = 3;
            original.UtilityOutput = 65;
            original.RoofUpgraded = true;
            original.DailyProcessed = 8;
            int money = buildings.Money;
            int buildCost = BuildingCatalog.Get(source.Model).Cost + BuildingRules.SchoolWing(source.Model).Cost;

            Assert.True(buildings.TryQuoteMove(source.Id, new Vec2(220, 202), 0, out var quote));
            Assert.Equal(buildCost / 5, quote.Cost);
            Assert.True(buildings.TryMove(source.Id, new Vec2(220, 202), 0, out var move));
            Assert.True(buildings.TryGet(source.Id, out var moved));
            Assert.True(buildings.TryGet(wing.BuildingId, out var movedWing));
            Assert.Equal(source.Id, movedWing.ParentBuildingId);
            Assert.Equal((byte)3, moved.Level);
            Assert.Equal((byte)65, moved.UtilityOutput);
            Assert.Equal((ushort)8, moved.DailyProcessed);
            Assert.True(moved.RoofUpgraded);
            Assert.NotEqual(source.Access.Side, moved.Access.Side);
            Assert.Equal(originalWing.Position.X - source.Position.X, moved.Position.X - movedWing.Position.X, 3);
            Assert.Equal(originalWing.Position.Z - source.Position.Z, moved.Position.Z - movedWing.Position.Z, 3);
            Assert.Equal(money - quote.Cost, buildings.Money);
            Assert.True(move.Undo());
            Assert.True(buildings.TryGet(wing.BuildingId, out var returnedWing));
            Assert.Equal(originalWing.Position, returnedWing.Position);
            Assert.Equal(money, buildings.Money);
            Assert.True(move.Redo());
            AssertSaved(city, moved, movedWing);

            Assert.True(buildings.TryQuoteDuplicate(source.Id, new Vec2(361, 237), 0, out quote));
            Assert.Equal(buildCost, quote.Cost);
            Assert.True(buildings.TryDuplicate(source.Id, new Vec2(361, 237), 0, out var duplicate));
            Assert.True(buildings.TryGet(duplicate.BuildingId, out var copy));
            Assert.Equal((byte)1, copy.Level);
            Assert.Equal((byte)65, copy.UtilityOutput);
            Assert.Equal((ushort)0, copy.DailyProcessed);
            Assert.False(copy.RoofUpgraded);
            Assert.Equal(money - buildCost / 5 - buildCost, buildings.Money);
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            var copyChildId = Assert.Single(ids, id => buildings.TryGet(id, out var b) && b.ParentBuildingId == copy.Id);
            Assert.True(buildings.TryGet(copyChildId, out var copyChild));
            Assert.Equal(movedWing.SlotName, copyChild.SlotName);
            AssertSaved(city, copy, copyChild);
            Assert.True(duplicate.Undo());
            Assert.False(buildings.TryGet(copyChildId, out _));
            Assert.True(duplicate.Redo());
            AssertSaved(city, copy, copyChild);
            Assert.False(buildings.TryQuoteMove(copyChildId, new Vec2(400, 230), 0, out quote));
            Assert.Equal(BuildingPlacementFailure.Unsupported, quote.Failure);
        }

        [Fact]
        public void InvalidSitesAndExcludedBuildingsDoNotSpendOrMutate()
        {
            var city = CityOnRoad();
            var buildings = city.Buildings;
            var source = Place(buildings, BuildingModel.PolicePost, 100, 225);
            Place(buildings, BuildingModel.PolicePost, 160, 225);
            Assert.True(buildings.TryPlaceCustomPark(new[]
            {
                new Vec2(260, 202), new Vec2(270, 202), new Vec2(270, 212), new Vec2(260, 212)
            }, out var freeform));
            var ids = new List<EntityId>();
            city.Roads.CopyEdgeIds(ids);
            var edge = Assert.Single(ids);
            buildings.Zones.FillEdgeSide(edge, 1, ZoneCategory.Residential, ZoneDensity.Low);
            Assert.True(buildings.TryPlaceOnParcel(edge, 1, 12, 1, 1, BuildingModel.Default, out var zoned));
            Assert.False(buildings.TryQuoteMove(zoned.BuildingId, new Vec2(300, 220), 0, out var excluded));
            Assert.Equal(BuildingPlacementFailure.Unsupported, excluded.Failure);
            Assert.False(buildings.TryDuplicate(zoned.BuildingId, new Vec2(300, 220), 0, out _));
            int money = buildings.Money;
            int version = buildings.Version;
            Assert.False(buildings.TryMove(source.Id, new Vec2(160, 225), 0, out _));
            Assert.False(buildings.TryMove(source.Id, new Vec2(340, 80), 0, out _));
            Assert.False(buildings.TryDuplicate(freeform.BuildingId, new Vec2(300, 80), .5f, out _));
            Assert.Equal(version, buildings.Version);
            Assert.Equal(money, buildings.Money);
            Assert.True(buildings.TryGet(source.Id, out var unchanged));
            Assert.Equal(source.Position, unchanged.Position);
            buildings.ApplyOperatingResult(-money);
            Assert.False(buildings.TryQuoteDuplicate(source.Id, new Vec2(300, 225), 0, out var quote));
            Assert.Equal(BuildingPlacementFailure.InsufficientFunds, quote.Failure);
        }

        private static RestoredCityV2 CityOnRoad()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var start = new Vec3(24, 0, 220);
            var end = new Vec3(490, 0, 220);
            roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            return new RestoredCityV2(new CityEconomyV2(new BuildingManagerV2(roads, terrain, 10000)), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);
        }

        private static BuildingEntity Place(BuildingManagerV2 buildings, BuildingModel model, float x, float z)
        {
            Assert.True(buildings.TryPlaceManual(model, new Vec2(x, z), 0, 1, out var command));
            Assert.True(buildings.TryGet(command.BuildingId, out var building));
            return building;
        }

        private static void AssertSaved(RestoredCityV2 city, BuildingEntity expected, BuildingEntity child)
        {
            var snapshot = CitySnapshotV2.Capture(city);
            UnityJsonSaveTests.LikeJsonUtility(snapshot);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.True(restored.Buildings.TryGet(expected.Id, out var parent));
            Assert.True(restored.Buildings.TryGet(child.Id, out var extension));
            Assert.Equal(new SavedPoint(expected.Position).Value, parent.Position);
            Assert.Equal(new SavedBuildingEntity(expected).YawRadians, parent.YawRadians);
            Assert.Equal(expected.UtilityOutput, parent.UtilityOutput);
            Assert.Equal(expected.Level, parent.Level);
            Assert.Equal(parent.Id, extension.ParentBuildingId);
            Assert.Equal(new SavedPoint(child.Position).Value, extension.Position);
            Assert.Equal(new SavedBuildingEntity(child).YawRadians, extension.YawRadians);
            Assert.Equal(city.Buildings.Money, restored.Buildings.Money);
        }
    }
}
