using System;
using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2MetricLotTests
    {
        private const int Budget = 100000;

        [Fact]
        public void NoFixedParentDefaultsToASingleFourMetreSquare()
        {
            foreach (BuildingModel model in Enum.GetValues(typeof(BuildingModel)))
            {
                var size = BuildingManagerV2.ManualDimensions(model);
                Assert.True(size.Width > 4 || size.Depth > 4, model.ToString());
                if (!CampusCatalog.TryLayout(model, out var campus)) continue;
                foreach (var slot in campus.Slots)
                    if (slot.WidthM == 4 && slot.DepthM == 4)
                        Assert.Equal(BuildingExtensionKind.PumpModule, slot.Kind);
            }
        }

        [Theory]
        [InlineData(BuildingModel.Office, 24, 28)]
        [InlineData(BuildingModel.CityTheatre, 32, 24)]
        [InlineData(BuildingModel.HistoryMuseum, 28, 24)]
        [InlineData(BuildingModel.LargePark, 24, 24)]
        [InlineData(BuildingModel.BotanicalGarden, 36, 28)]
        [InlineData(BuildingModel.TubeHouse, 4, 20)]
        [InlineData(BuildingModel.WindPlant, 16, 16)]
        public void ExistingMetricFrontagesStayInMetres(BuildingModel model, float width, float depth)
        {
            Assert.Equal((width, depth), BuildingManagerV2.ManualDimensions(model));
        }

        [Theory]
        [InlineData(BuildingModel.BusStop, 8, 4, 150, 0)]
        [InlineData(BuildingModel.MetroStation, 16, 12, 1200, 16)]
        [InlineData(BuildingModel.Harbor, 32, 24, 1450, 28)]
        [InlineData(BuildingModel.RiceFarm, 24, 20, 450, 8)]
        [InlineData(BuildingModel.VegetableFarm, 24, 20, 450, 8)]
        [InlineData(BuildingModel.ClockTower, 12, 12, 4000, 0)]
        [InlineData(BuildingModel.Plaza, 32, 32, 600, 0)]
        [InlineData(BuildingModel.SmallPark, 16, 16, 250, 0)]
        public void RotatedSiteReservesFrontageWithoutChangingStaffOrPrice(
            BuildingModel model, float width, float depth, int cost, int jobs)
        {
            var terrain = new ContinuousHeightmap(97, 2);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            if (model == BuildingModel.Harbor)
                for (int x = 0; x < 97; x++)
                    for (int z = 0; z < 97; z++)
                        terrain.SetHeight(x * 97 + z, (160 - x * 2) * .03f);

            float streetX = 159.5f - depth - RoadProfile.Get(RoadKind.Street).HalfWidth - 1;
            var start = new Vec3(streetX, 1, 16);
            var end = new Vec3(streetX, 1, 176);
            var edge = roads.AddEdge(roads.AddNode(start), roads.AddNode(end),
                CubicBezier3D.Line(start, end), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, Budget);
            var target = new Vec2(streetX + 8, 96);
            float yaw = 0;
            Assert.True(buildings.TryQuoteManualPlacement(model, target, yaw, 1, out var quote));
            Assert.Equal(Budget, buildings.AvailableFunds);
            Assert.True(buildings.TryPlaceManual(model, target, yaw, 1, out var command));
            Assert.True(buildings.TryGet(command.BuildingId, out var placed));
            Assert.Equal(quote.Footprint, placed.Footprint);
            Assert.Equal((width, depth), (placed.Width, placed.Depth));
            var bounds = placed.Footprint.GetBounds();
            Assert.Equal(depth, bounds.MaxX - bounds.MinX, 3);
            Assert.Equal(width, bounds.MaxZ - bounds.MinZ, 3);
            Assert.Equal(1, placed.RuleLotWidth);
            Assert.Equal(1, placed.RuleLotDepth);
            Assert.Equal(jobs, ServiceCatalog.Jobs(UtilitiesV2.Facts(placed)));
            Assert.False(buildings.Zones.IntersectsRoad(placed.Footprint, null));
            Assert.Equal(edge, placed.Access.EdgeId);
            Assert.Equal(1f, bounds.MinX - placed.Access.RoadPoint.X, 3);
            if (model == BuildingModel.Harbor)
            {
                Assert.True(terrain.IsLand(bounds.MaxX, 96));
                Assert.False(terrain.IsLand(bounds.MaxX + 2, 96));
            }

            // A narrow polygon just inside the new frontage misses the old 4 m square.
            var strip = Ring(bounds.MinX + 1, bounds.MaxZ - 1, 2, 4);
            Assert.False(buildings.TryPlaceCustomPark(strip, out _));
            Assert.True(buildings.TryPlaceCustomPark(Ring(bounds.MinX + 1, bounds.MaxZ + 1, 2, 4), out var clear));
            Assert.True(clear.Undo());
            Assert.Equal(Budget - cost, buildings.AvailableFunds);
            Assert.True(buildings.TryMove(placed.Id, new Vec2(streetX + 8, 48), 0, out var move));
            Assert.True(buildings.TryGet(placed.Id, out var shifted));
            Assert.Equal((width, depth), (shifted.Width, shifted.Depth));
            Assert.Equal(edge, shifted.Access.EdgeId);
            Assert.Equal(48f, shifted.Footprint.Center.Z, 2);
            Assert.True(move.Undo());
            Assert.True(buildings.TryGet(placed.Id, out var restored));
            Assert.Equal(placed.Footprint, restored.Footprint);
            Assert.Equal(1, roads.EdgeCount);
            Assert.Equal(Budget - cost, buildings.AvailableFunds);
        }

        private static Vec2[] Ring(float x, float z, float width, float depth) => new[]
        {
            new Vec2(x, z), new Vec2(x + width, z),
            new Vec2(x + width, z + depth), new Vec2(x, z + depth)
        };

        [Theory]
        [InlineData(BuildingModel.RiceFarm)]
        [InlineData(BuildingModel.VegetableFarm)]
        public void RearFieldRemainsASeparateAssetAfterReload(BuildingModel model)
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(32, 0, 146);
            var b = new Vec3(224, 0, 146);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, Budget);
            Assert.True(buildings.TryPlaceManual(model, new Vec2(128, 138), 0, 1, out var farm));
            Assert.False(buildings.TryAttachFarmField(farm.BuildingId, Ring(116, 88, 24, 32), out _));
            var ring = Ring(116, 84, 24, 32);
            Assert.True(buildings.TryAttachFarmField(farm.BuildingId, ring, out var field));
            Assert.True(buildings.TryMove(farm.BuildingId, new Vec2(176, 138), 0, out var moved));
            Assert.True(buildings.TryGet(field.BuildingId, out var relocated));
            Assert.Equal(farm.BuildingId, relocated.ParentBuildingId);
            Assert.Equal(164f, relocated.CustomPolygon[0].X, 2);
            Assert.True(moved.Undo());
            var city = Reload(CitySnapshotV2.Capture(new CityEconomyV2(buildings), MapSpec.Classic));
            Assert.True(city.Buildings.TryGet(field.BuildingId, out var land));
            Assert.Equal(farm.BuildingId, land.ParentBuildingId);
            Assert.Equal(CellType.FarmField, land.Type);
            Assert.Equal(ring, land.CustomPolygon);
            Assert.Equal(0, ServiceCatalog.Jobs(UtilitiesV2.Facts(land)));
        }

        [Fact]
        public void MetroKeepsItsUndergroundPlatformWhenTheEntranceGrows()
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var start = new Vec3(32, 0, 96);
            var end = new Vec3(224, 0, 96);
            roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, Budget);
            Assert.True(buildings.TryPlaceManual(BuildingModel.MetroStation, new Vec2(128, 88), 0, 1, out var station));
            var rails = new RailNetworkV2(terrain.WorldSize);
            // The old platform centre is 4 m closer to the curb than the new entrance centre.
            var node = rails.AddNode(new Vec3(128, -8, 86.3f), isUnderground: true);
            var city = Reload(CitySnapshotV2.Capture(new CityEconomyV2(buildings), MapSpec.Classic, rails));
            Assert.Equal(node, city.StationNode(station.BuildingId));
        }

        private static RestoredCityV2 Reload(CitySnapshotV2 snapshot)
        {
            var fields = new JsonSerializerOptions { IncludeFields = true };
            var json = JsonSerializer.Serialize(snapshot, fields);
            var decoded = JsonSerializer.Deserialize<CitySnapshotV2>(json, fields);
            UnityJsonSaveTests.LikeJsonUtility(decoded);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var city));
            return city;
        }

        [Theory]
        [InlineData(BuildingModel.BusStop)]
        [InlineData(BuildingModel.MetroStation)]
        [InlineData(BuildingModel.Harbor)]
        [InlineData(BuildingModel.RiceFarm)]
        [InlineData(BuildingModel.VegetableFarm)]
        [InlineData(BuildingModel.ClockTower)]
        [InlineData(BuildingModel.Plaza)]
        [InlineData(BuildingModel.SmallPark)]
        public void LegacyLotKeepsItsNeighbourAndCurbAcrossTwoLoads(BuildingModel model)
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var start = new Vec3(32, 0, 96);
            var end = new Vec3(224, 0, 96);
            var edge = roads.AddEdge(roads.AddNode(start), roads.AddNode(end),
                CubicBezier3D.Line(start, end), RoadKind.Street);
            CheckLot(1);
            CheckLot(2);

            void CheckLot(int count)
            {
                var buildings = new BuildingManagerV2(roads, terrain, Budget);
                for (int i = 0; i < count; i++)
                {
                    var center = new Vec2(128 + 4 * i, 86.3f);
                    buildings.RestoreBuilding(new BuildingEntity
                    {
                        Id = new EntityId(i, 1), Type = CellType.CivicService, Level = 1,
                        Model = i == 0 ? model : BuildingModel.SmallPark, Style = 2,
                        Width = 4, Depth = 4, Height = 3, RuleLotWidth = 1, RuleLotDepth = 1,
                        Position = new Vec3(center.X, 0, center.Z), Footprint = Obb2D.FromAngle(center, 2, 2, 0),
                        Access = buildings.FindNearbyRoadAccess(center, 24)
                    });
                }
                var transit = new TransitSystemV2(null, null);
                var stop = transit.FindOrAddStop(edge, 96, 1, out _);
                var snapshot = CitySnapshotV2.Capture(new CityEconomyV2(buildings), MapSpec.Classic,
                    stops: transit.StopArray());
                foreach (int scale in new[] { 0, 1 })
                {
                    snapshot.BuildingScaleVersion = scale;
                    var city = Reload(CitySnapshotV2.Capture(Reload(snapshot)));
                    Assert.True(city.Transit.TryGetStop(stop, out var savedStop));
                    Assert.Equal(edge, savedStop.EdgeId.Value);
                    city.Lanes.Build(city.Buildings.Roads, city.Terrain);
                    Assert.True(city.Lanes.TryFindBusStopLane(savedStop, out _, out _));
                    Assert.Equal(96f, savedStop.Distance);
                    Assert.Equal(1, savedStop.Side);
                    Assert.Equal(Budget, city.Buildings.AvailableFunds);
                    foreach (var saved in snapshot.Buildings)
                    {
                        var before = saved.Value;
                        Assert.True(city.Buildings.TryGet(before.Id, out var after));
                        Assert.Equal(before.Model, after.Model);
                        Assert.Equal(before.Style, after.Style);
                        Assert.Equal(before.Position, after.Position);
                        Assert.Equal(before.Footprint, after.Footprint);
                        Assert.Equal(before.Access, after.Access);
                        Assert.Equal((4f, 4f), (after.Width, after.Depth));
                    }
                }
            }
        }
    }
}
