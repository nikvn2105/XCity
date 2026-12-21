using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2StarterWastewaterTests
    {
        [Fact]
        public void ExactStarterBudgetBuysOnlyTheTreatmentPlant()
        {
            var terrain = new ContinuousHeightmap(65, 4);
            for (int x = 0; x < 65; x++)
                for (int z = 0; z < 65; z++)
                    terrain.SetHeight(x * 65 + z, (4 * z - 40) * .03f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 1000);
            var economy = new CityEconomyV2(buildings);
            const BuildingModel model = BuildingModel.SewagePlant;
            var center = new Vec2(128, 47);
            Assert.True(economy.QuoteDetachedBuilding(model, center, false, out var preview, out int cost, starterSewage: true));
            Assert.Equal(1000, cost);
            Assert.Equal((16f, 12f), (preview.Width, preview.Depth));
            Assert.True(economy.TryBuildDetachedBuilding(model, center, false, out var undo, out var redo, starterSewage: true));
            var ids = new System.Collections.Generic.List<EntityId>();
            buildings.CopyIds(ids);
            var owner = Assert.Single(ids);
            Assert.False(buildings.TryQuoteExtension(owner, "P", BuildingExtensionKind.PumpModule, out _, out var issue));
            Assert.Equal(CampusIssue.Funds, issue);
            Assert.False(buildings.GetSimulationRef(owner).HasUtilityModule);
            Assert.Equal(0, buildings.Money);
            Assert.True(undo());
            Assert.Equal(1000, buildings.Money);
            Assert.True(redo());
            Assert.Equal(0, buildings.Money);
            Assert.Equal(0, roads.EdgeCount);
        }

        [Theory]
        [InlineData(BuildingModel.WaterPump)]
        [InlineData(BuildingModel.SewagePlant)]
        [InlineData(BuildingModel.LargeWaterPump)]
        [InlineData(BuildingModel.WastewaterWorks)]
        public void LegacyShoreYardIsNotExpandedByScaleMigration(BuildingModel model)
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var buildings = new BuildingManagerV2(new RoadNetworkV2(terrain.WorldSize), terrain, 10000);
            var id = new EntityId(1, 1);
            var box = Obb2D.FromAngle(new Vec2(128, 128), 4, 4, 0);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = id, Model = model, Type = CellType.CivicService, Level = 1,
                Width = 8, Depth = 8, Height = 3, Footprint = box, Position = new Vec3(128, 0, 128)
            });
            buildings.MigrateBuildingScale(id);
            Assert.True(buildings.TryGet(id, out var station));
            Assert.Equal(box, station.Footprint);
            Assert.Equal((8f, 8f, 3f), (station.Width, station.Depth, station.Height));
            Assert.True(CampusCatalog.TryLayout(station, out var campus));
            Assert.Equal((8, 8), (campus.WidthM, campus.DepthM));
            Assert.Equal(8f, campus.Slots[0].Offset.X);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(37)]
        [InlineData(90)]
        [InlineData(180)]
        [InlineData(270)]
        public void RotatedShoreKeepsBothOutfallsAndTheOptionalSlot(int degrees)
        {
            float yaw = degrees * System.MathF.PI / 180;
            var inland = new Vec2(System.MathF.Sin(yaw), System.MathF.Cos(yaw));
            var center = new Vec2(128, 128);
            var terrain = new ContinuousHeightmap(129, 2);
            for (int x = 0; x < 129; x++)
                for (int z = 0; z < 129; z++)
                    terrain.SetHeight(x * 129 + z, (Vec2.Dot(new Vec2(2 * x, 2 * z) - center, inland) + 7) * .03f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 1600);
            const BuildingModel model = BuildingModel.SewagePlant;
            Assert.False(buildings.TryPlaceManual(model, center + inland * 60, yaw, 1, out _, starterSewage: true));
            Assert.True(buildings.TryQuoteManualPlacement(model, center, yaw, 1, out var quote, out _, starterSewage: true));
            Assert.Equal(1600, buildings.Money);
            Assert.True(buildings.TryPlaceManual(model, center, yaw, 1, out var receipt, starterSewage: true));
            Assert.True(buildings.TryGet(receipt.BuildingId, out var station));
            Assert.Equal(quote.Footprint, station.Footprint);
            Assert.Equal((16f, 12f), (station.Width, station.Depth));
            Assert.Equal(1f, Vec2.Dot(station.Footprint.Axis.PerpLeft, inland), 4);
            Assert.Equal(600, buildings.Money);
            Assert.False(station.HasUtilityModule);
            Assert.True(buildings.InstallUtilityModule(station.Id));
            Assert.Equal(0, buildings.Money);
            Assert.Equal(0, roads.EdgeCount);
            for (int i = 0; i < 2; i++)
            {
                var end = center - inland * 11 + station.Footprint.Axis * BuildingCatalog.UtilityPipeOffset(model, i);
                Assert.True(terrain.WaterDepth(end.X, end.Z) > 0);
            }
        }

        [Fact]
        public void RemoteTreatmentNeedsBothLinesAndPollutesMoreWithoutPower()
        {
            var terrain = new ContinuousHeightmap(257, 2);
            for (int x = 0; x < 257; x++)
                for (int z = 0; z < 257; z++)
                    terrain.SetHeight(x * 257 + z, (2 * z - 40) * .015f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(30, .9f, 100);
            var b = new Vec3(320, .9f, 100);
            var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 500_000);
            var city = new CityEconomyV2(buildings);
            Assert.True(buildings.TryPlaceManual(BuildingModel.GasPlant, new Vec2(260, 112), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.RowHouse, new Vec2(125, 108), 0, 1, out var home));
            buildings.GetSimulationRef(home.BuildingId).ResidentCount = 6;
            Assert.True(buildings.TryPlaceManual(BuildingModel.WaterPump, new Vec2(60, 47), 0, 1, out var pump));
            Assert.True(buildings.TryPlaceManual(BuildingModel.SewagePlant, new Vec2(430, 47), 0, 1,
                out var plant, starterSewage: true));
            var id = plant.BuildingId;
            Assert.False(buildings.GetSimulationRef(id).Access.IsValid);
            Connect(pump.BuildingId, UtilityLineKind.PowerLine, 60);
            Connect(pump.BuildingId, UtilityLineKind.WaterPipe, 60);
            int pipe = Connect(id, UtilityLineKind.WaterPipe, 300);
            city.Utilities.RefreshUtilities(12);
            Assert.Equal(0, city.Utilities.SewageCapacityM3h);
            Assert.False(buildings.GetSimulationRef(home.BuildingId).Sewered);
            int wire = Connect(id, UtilityLineKind.PowerLine, 290);
            city.Utilities.RefreshUtilities(12);
            Assert.True(buildings.GetSimulationRef(id).Powered);
            Assert.Equal(900, city.Utilities.SewageCapacityM3h);
            Assert.True(buildings.GetSimulationRef(home.BuildingId).Watered);
            Assert.True(buildings.GetSimulationRef(home.BuildingId).Sewered);
            Assert.True(city.Utilities.ServedSewageM3h > 0);
            Assert.Equal(0, city.Utilities.ExportedSewageM3h);
            Assert.True(buildings.InstallUtilityModule(id));
            city.Utilities.RefreshUtilities(12);
            Assert.Equal(1350, city.Utilities.SewageCapacityM3h);
            Assert.True(city.TryRemoveUtilityLine(pipe, out var restorePipe, out _));
            city.Utilities.RefreshUtilities(12);
            Assert.Equal(0, city.Utilities.SewageCapacityM3h);
            Assert.True(restorePipe());
            city.Utilities.RefreshUtilities(12);
            Assert.Equal(1350, city.Utilities.SewageCapacityM3h);
            var sample = buildings.GetSimulationRef(id).Footprint.Center;
            city.Fields.RefreshPollution(roads, buildings);
            float treated = city.Fields.SampleWaterPollution(sample);
            Assert.True(city.TryRemoveUtilityLine(wire, out var restoreWire, out _));
            city.Utilities.RefreshUtilities(12);
            city.Fields.RefreshPollution(roads, buildings);
            Assert.False(buildings.GetSimulationRef(id).Powered);
            Assert.True(city.Fields.SampleWaterPollution(sample) > treated);
            Assert.True(restoreWire());
            city.Utilities.RefreshUtilities(12);
            Assert.Equal(1350, city.Utilities.SewageCapacityM3h);
            Assert.Equal(1, roads.EdgeCount);

            int Connect(EntityId facility, UtilityLineKind kind, float x)
            {
                var start = new UtilityAnchor(UtilityAnchorKind.Building, facility);
                var end = new UtilityAnchor(UtilityAnchorKind.RoadEdge, edge);
                var path = new[] { buildings.GetSimulationRef(facility).Position, new Vec3(x, .9f, 100) };
                Assert.True(city.TryBuildUtilityLine(kind, start, end, path, out int line, out _, out _));
                return line;
            }
        }

        [Fact]
        public void DuplicatingAStarterKeepsItsLotAndBothOutfallsThroughTwoLoads()
        {
            var terrain = new ContinuousHeightmap(65, 4);
            for (int x = 0; x < 65; x++)
                for (int z = 0; z < 65; z++)
                    terrain.SetHeight(x * 65 + z, (4 * z - 40) * .03f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 100_000);
            var source = new EntityId(1, 1);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = source, Model = BuildingModel.SewagePlant, Type = CellType.CivicService, Level = 1,
                Width = 16, Depth = 12, Height = 5, RuleLotWidth = 4, RuleLotDepth = 3,
                Position = new Vec3(48, .21f, 47), Footprint = Obb2D.FromAngle(new Vec2(48, 47), 8, 6, 0)
            });
            var tap = new Vec2(144, 47);
            Assert.True(BuildingManagerV2.NeedsShore(BuildingModel.SewagePlant));
            Assert.False(BuildingManagerV2.NeedsRoad(BuildingModel.SewagePlant));
            Assert.False(buildings.TryDuplicate(source, new Vec2(144, 140), 0, out _));
            Assert.Equal(100_000, buildings.Money);
            Assert.Equal(0, roads.EdgeCount);
            Assert.True(buildings.TryQuoteDuplicate(source, tap, 0, out var quote), quote.Failure.ToString());
            Assert.Equal((16f, 12f), (quote.Building.Width, quote.Building.Depth));
            Assert.Equal(1000, quote.Cost);
            Assert.False(quote.Building.Access.IsValid);
            Assert.True(buildings.TryDuplicate(source, tap, 0, out var copy));
            Assert.Equal(99_000, buildings.Money);
            Assert.Equal(0, roads.EdgeCount);
            Assert.True(buildings.TryMove(copy.BuildingId, new Vec2(200, 47), 0, out var move));
            Assert.Equal(98_800, buildings.Money);
            Assert.Equal(0, roads.EdgeCount);
            Assert.True(move.Undo());
            Assert.Equal(99_000, buildings.Money);
            Assert.True(move.Redo());
            Assert.Equal(98_800, buildings.Money);
            var map = new MapSpec(MapStyle.Continent, 813);
            var city = new RestoredCityV2(new CityEconomyV2(buildings, residentSeed: (uint)map.Seed), map,
                new RailNetworkV2(terrain.WorldSize), null, null, new SavedGameClock());
            var json = new JsonSerializerOptions { IncludeFields = true, IgnoreReadOnlyProperties = true };
            for (int pass = 0; pass < 2; pass++)
            {
                var snapshot = CitySnapshotV2.Capture(city);
                Assert.Equal(5, snapshot.FormatVersion);
                var persisted = JsonSerializer.Deserialize<CitySnapshotV2>(JsonSerializer.Serialize(snapshot, json), json);
                Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(persisted, out city));
                Assert.Equal(0, city.Roads.EdgeCount);
                Assert.Equal(98_800, city.Buildings.Money);
                Assert.True(city.Buildings.TryGet(copy.BuildingId, out var station));
                Assert.False(station.Access.IsValid);
                Assert.Equal(BuildingModel.SewagePlant, station.Model);
                Assert.Equal((16f, 12f), (station.Width, station.Depth));
                Assert.Equal(4, station.RuleLotWidth);
                Assert.Equal(3, station.RuleLotDepth);
                Assert.False(station.HasUtilityModule);
                var box = station.Footprint;
                Assert.Equal(200f, box.Center.X, 2);
                Assert.Equal((8f, 6f), (box.HalfWidth, box.HalfDepth));
                for (int i = 0; i < 2; i++)
                {
                    var end = box.Center + box.Axis.PerpRight * (box.HalfDepth + BuildingCatalog.UtilityPipeReach)
                        + box.Axis * BuildingCatalog.UtilityPipeOffset(station.Model, i);
                    Assert.True(city.Terrain.WaterDepth(end.X, end.Z) > 0);
                }
            }
        }

        [Fact]
        public void StarterUsesExistingSewageServiceWithoutChangingDefaultLot()
        {
            const BuildingModel model = BuildingModel.SewagePlant;
            var starter = new BuildingEntity
            {
                Model = model, Type = CellType.CivicService, Level = 1,
                Width = 16, Depth = 12, RuleLotWidth = 4, RuleLotDepth = 3,
                Footprint = Obb2D.FromAngle(new Vec2(80, 80), 8, 6, 0)
            };
            Assert.Equal((24f, 16f), BuildingManagerV2.ManualDimensions(model));
            Assert.Equal((48f, 36f), BuildingManagerV2.ManualDimensions(BuildingModel.WastewaterWorks));
            Assert.Equal(1000, BuildingCatalog.Get(model).Cost);
            Assert.Equal(15, BuildingCatalog.ServiceUpkeep(model));
            Assert.Equal(0, BuildingCatalog.UnlockPopulation(model));
            Assert.Equal(2400, BuildingCatalog.Get(BuildingModel.WastewaterWorks).Cost);
            Assert.Equal(0, BuildingCatalog.UnlockPopulation(BuildingModel.WastewaterWorks));
            var facts = UtilitiesV2.Facts(starter);
            Assert.Equal(UtilityKind.Sewage, UtilityCatalog.Kind(facts));
            Assert.Equal(900, UtilityCatalog.Capacity(facts));
            Assert.Equal(25, UtilityCatalog.PowerDemandKw(facts, 12));
            Assert.True(CampusCatalog.TryLayout(starter, out var layout));
            Assert.Equal(16, layout.WidthM);
            Assert.Equal(12, layout.DepthM);
        }
    }
}
