using System;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2PumpModuleTests
    {
        private const BuildingExtensionKind Pump = BuildingExtensionKind.PumpModule;
        private static readonly EntityId Owner = new EntityId(1, 1);

        [Theory]
        [InlineData(BuildingModel.WaterPump, 16, 12, 700, 900, 450)]
        [InlineData(BuildingModel.LargeWaterPump, 32, 24, 1600, 2400, 800)]
        [InlineData(BuildingModel.SewagePlant, 24, 16, 600, 900, 450)]
        [InlineData(BuildingModel.WastewaterWorks, 48, 36, 1150, 2400, 800)]
        [InlineData(BuildingModel.SewagePlant, 16, 12, 600, 900, 450)]
        public void RightSlotRotatesWithOwnerAndOnlyChargesOnce(BuildingModel model, int width, int depth,
            int price, int capacity, int bonus)
        {
            var buildings = Site(model, width, depth, 37 * MathF.PI / 180);
            Assert.True(buildings.TryGet(Owner, out var owner));
            Assert.False(owner.HasUtilityModule);
            Assert.Equal(capacity, UtilityCatalog.Capacity(UtilitiesV2.Facts(owner)));
            Assert.True(buildings.TryQuoteExtension(Owner, "P", Pump, out var quote, out var issue), issue.ToString());
            Assert.Equal((8f, 8f), (quote.Width, quote.Depth));
            var delta = quote.Footprint.Center - owner.Footprint.Center;
            Assert.Equal(width * .5f + 4, Vec2.Dot(delta, owner.Footprint.Axis), 3);
            Assert.Equal(depth * .5f - 4, Vec2.Dot(delta, owner.Footprint.Axis.PerpLeft), 3);
            Assert.True(buildings.TryAttachExtension(Owner, "P", Pump, out var command));
            Assert.Equal(price, command.Cost);
            Assert.Equal(100_000 - price, buildings.Money);
            Assert.Equal(0, buildings.Roads.EdgeCount);
            Assert.True(buildings.TryGet(command.BuildingId, out var child));
            Assert.Equal(Owner, child.ParentBuildingId);
            Assert.Equal(Pump, child.ExtensionKind);
            Assert.Equal(UtilityKind.None, UtilityCatalog.Kind(UtilitiesV2.Facts(child)));
            Assert.Equal(quote.Footprint, child.Footprint);
            Assert.False(buildings.TryAttachExtension(Owner, "P", Pump, out _));
            Assert.False(buildings.TryAttachExtension(child.Id, "P", Pump, out _));
            Assert.True(buildings.TryGet(Owner, out var upgraded));
            Assert.True(upgraded.HasUtilityModule);
            Assert.Equal(capacity + bonus, UtilityCatalog.Capacity(UtilitiesV2.Facts(upgraded)));
            Assert.Equal(100_000 - price, buildings.Money);
            Assert.Equal(25, UtilityCatalog.Upkeep(UtilitiesV2.Facts(upgraded), 0));
            Assert.True(command.Undo());
            Assert.Equal(100_000, buildings.Money);
            Assert.False(buildings.TryGet(child.Id, out _));
            Assert.False(buildings.GetSimulationRef(Owner).HasUtilityModule);
        }

        [Fact]
        public void LegacyOwnerFlagAlonePreventsDoublePurchase()
        {
            var buildings = Site(BuildingModel.SewagePlant, 24, 16, 0);
            buildings.GetSimulationRef(Owner).HasUtilityModule = true;
            Assert.False(buildings.TryQuoteExtension(Owner, "P", Pump, out _, out _));
            Assert.False(buildings.InstallUtilityModule(Owner));
            Assert.Equal(100_000, buildings.Money);
            Assert.True(buildings.GetSimulationRef(Owner).HasUtilityModule);
        }

        [Fact]
        public void RoadInOuterHalfCannotBeCoveredByModule()
        {
            var buildings = Site(BuildingModel.WaterPump, 16, 12, 0);
            var roads = buildings.Roads;
            float x = 94 + RoadProfile.Get(RoadKind.Street).HalfWidth;
            var a = new Vec3(x, 1, 30);
            var b = new Vec3(x, 1, 130);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            buildings.Zones.SyncWithRoadNetwork();
            Assert.False(buildings.TryQuoteExtension(Owner, "P", Pump, out _, out var issue));
            Assert.Equal(CampusIssue.Road, issue);
            Assert.False(buildings.TryAttachExtension(Owner, "P", Pump, out _));
        }

        [Fact]
        public void FloodedOuterEdgeCannotBeCoveredByModule()
        {
            var buildings = Site(BuildingModel.WaterPump, 16, 12, 0);
            // Gentle cross-slope, dry at x=92 and submerged at x=96.
            for (int x = 0; x < 65; x++)
                for (int z = 0; z < 65; z++)
                    buildings.Terrain.SetHeight(x * 65 + z, (94 - 4 * x) * .04f);
            Assert.False(buildings.TryQuoteExtension(Owner, "P", Pump, out _, out var issue));
            Assert.Equal(CampusIssue.Water, issue);
            Assert.False(buildings.TryAttachExtension(Owner, "P", Pump, out _));
        }

        [Fact]
        public void ObstacleInOuterHalfBlocksOnlyTheOptionalModule()
        {
            var buildings = Site(BuildingModel.WaterPump, 16, 12, 0);
            // The former 4 m slot ended at x=92. The new slot must also check x=92..96.
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(2, 1), Type = CellType.CivicService, Model = BuildingModel.Clinic,
                Position = new Vec3(94, 1, 82), Width = 2, Depth = 2, Height = 3, Level = 1,
                Footprint = Obb2D.FromAngle(new Vec2(94, 82), 1, 1, 0)
            });
            Assert.False(buildings.TryQuoteExtension(Owner, "P", Pump, out _, out var issue));
            Assert.Equal(CampusIssue.Blocked, issue);
            Assert.False(buildings.TryAttachExtension(Owner, "P", Pump, out _));
            Assert.False(buildings.GetSimulationRef(Owner).HasUtilityModule);
        }

        [Theory]
        [InlineData(4)]
        [InlineData(8)]
        public void TwoV5LoadsKeepInstalledSizeAndRemovalCanBeUndone(int size)
        {
            var buildings = Site(BuildingModel.SewagePlant, 24, 16, 0);
            buildings.GetSimulationRef(Owner).HasUtilityModule = true;
            var id = new EntityId(2, 1);
            var center = new Vec2(92 + size * .5f, 88 - size * .5f);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = id, ParentBuildingId = Owner, Model = BuildingModel.SewagePlant, Type = CellType.BuildingPart,
                ExtensionKind = Pump, SlotName = "P", Level = 1, Width = size, Depth = size, Height = 4,
                Position = new Vec3(center.X, 1, center.Z),
                Footprint = Obb2D.FromAngle(center, size * .5f, size * .5f, 0)
            });
            var map = new MapSpec(MapStyle.Continent, 813);
            var city = new RestoredCityV2(new CityEconomyV2(buildings, residentSeed: (uint)map.Seed), map,
                new RailNetworkV2(256), null, null, new SavedGameClock());
            for (int pass = 0; pass < 2; pass++)
            {
                var snapshot = CitySnapshotV2.Capture(city);
                Assert.Equal(5, snapshot.FormatVersion);
                Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out city));
                buildings = city.Buildings;
                Assert.True(buildings.TryGet(Owner, out var parent));
                Assert.Equal((24f, 16f), (parent.Width, parent.Depth));
                Assert.True(parent.HasUtilityModule);
                Assert.True(buildings.TryGet(id, out var child));
                Assert.Equal(Owner, child.ParentBuildingId);
                Assert.Equal("P", child.SlotName);
                Assert.Equal(Pump, child.ExtensionKind);
                Assert.Equal(((float)size, (float)size), (child.Width, child.Depth));
                Assert.Equal(center, child.Footprint.Center);
                Assert.Equal(size * .5f, child.Footprint.HalfWidth);
                Assert.Equal(size * .5f, child.Footprint.HalfDepth);
                Assert.False(buildings.TryAttachExtension(Owner, "P", Pump, out _));
            }
            Assert.True(buildings.TryRemoveBuilding(id, out var undo, out var redo));
            Assert.False(buildings.GetSimulationRef(Owner).HasUtilityModule);
            Assert.True(undo());
            Assert.True(buildings.GetSimulationRef(Owner).HasUtilityModule);
            Assert.Equal((float)size, buildings.GetSimulationRef(id).Width);
            Assert.True(redo());
            Assert.False(buildings.GetSimulationRef(Owner).HasUtilityModule);
            Assert.True(buildings.TryQuoteExtension(Owner, "P", Pump, out var replacement, out _));
            Assert.Equal((8f, 8f), (replacement.Width, replacement.Depth));
        }

        private static BuildingManagerV2 Site(BuildingModel model, int width, int depth, float angle)
        {
            var terrain = new ContinuousHeightmap(65, 4);
            for (int i = 0; i < 65 * 65; i++) terrain.SetHeight(i, 1);
            var buildings = new BuildingManagerV2(new RoadNetworkV2(terrain.WorldSize), terrain, 100_000);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = Owner, Model = model, Type = CellType.CivicService, Level = 1,
                Position = new Vec3(80, 1, 80), Width = width, Depth = depth, Height = BuildingCatalog.MetricUtilityHeight(model),
                YawRadians = -angle, Footprint = Obb2D.FromAngle(new Vec2(80, 80), width * .5f, depth * .5f, angle)
            });
            return buildings;
        }
    }
}
