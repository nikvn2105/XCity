using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2RequiredRoadTests
    {
        private const int Budget = 1000000;
        private static readonly Vec2 Site = new Vec2(128, 110);

        private static (RoadNetworkV2 roads, BuildingManagerV2 buildings, CityEconomyV2 economy) City(int funds = Budget)
        {
            var map = new ContinuousHeightmap(129, 4);
            for (int i = 0; i < map.VertexResolution * map.VertexResolution; i++) map.SetHeight(i, 1);
            var roads = new RoadNetworkV2(map.WorldSize);
            var buildings = new BuildingManagerV2(roads, map, funds);
            return (roads, buildings, new CityEconomyV2(buildings));
        }

        private static EntityId Road(RoadNetworkV2 roads, float z = 100, RoadKind kind = RoadKind.Street,
            RoadElevationMode elevation = RoadElevationMode.Ground)
        {
            var a = new Vec3(32, 1, z);
            var b = new Vec3(480, 1, z);
            return roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), kind, elevation);
        }

        [Fact]
        public void RoadExemptionsMatchTheEntireCatalog()
        {
            var exempt = new HashSet<BuildingModel>
            {
                BuildingModel.WindPlant, BuildingModel.WaterPump, BuildingModel.LargeWaterPump,
                BuildingModel.SewagePlant, BuildingModel.WastewaterWorks
            };
            var all = Enum.GetValues<BuildingModel>();
            Assert.Equal(101, all.Length);
            var (roads, buildings, economy) = City();
            foreach (var model in all)
            {
                bool required = !exempt.Contains(model);
                Assert.Equal(required, BuildingManagerV2.NeedsRoad(model));
                if (required)
                {
                    Assert.False(buildings.TryQuoteManualPlacement(model, Site, 0, 1, out _), model.ToString());
                    Assert.False(buildings.TryPlaceManual(model, Site, 0, 1, out _), model.ToString());
                    Assert.False(economy.QuoteDetachedBuilding(model, Site, false, out _, out _), model.ToString());
                    Assert.False(economy.TryBuildDetachedBuilding(model, Site, false, out _, out _), model.ToString());
                }
                else if (BuildingManagerV2.NeedsShore(model))
                    Assert.False(buildings.TryPlaceManual(model, Site, 0, 1, out _), model.ToString());
                else
                {
                    Assert.True(buildings.TryPlaceManual(model, Site, .5f, 1, out var placed), model.ToString());
                    Assert.False(buildings.GetSimulationRef(placed.BuildingId).Access.IsValid);
                    Assert.True(placed.Undo());
                }
            }
            AssertUnchanged(roads, buildings, Budget, 0);
        }

        [Theory]
        [InlineData(BuildingModel.SmallPark)]
        [InlineData(BuildingModel.Plaza)]
        [InlineData(BuildingModel.LargePark)]
        [InlineData(BuildingModel.BotanicalGarden)]
        [InlineData(BuildingModel.ClockTower)]
        [InlineData(BuildingModel.CityTheatre)]
        [InlineData(BuildingModel.HistoryMuseum)]
        [InlineData(BuildingModel.RiceFarm)]
        [InlineData(BuildingModel.VegetableFarm)]
        public void ParksLandmarksAndFarmsNeedARealStreet(BuildingModel model)
        {
            var (roads, buildings, _) = City();
            Assert.False(buildings.TryQuoteManualPlacement(model, Site, 0, 1, out _, out var issue));
            Assert.Equal(BuildingPlacementFailure.NeedsRoad, issue);
            Assert.False(buildings.TryPlaceManual(model, Site, 0, 1, out _));
            AssertUnchanged(roads, buildings, Budget, 0);
            var edge = Road(roads);
            Assert.True(buildings.TryQuoteManualPlacement(model, Site, 0, 1, out var preview));
            Assert.Equal(edge, preview.Access.EdgeId);
            Assert.True(buildings.TryPlaceManual(model, Site, 0, 1, out var placement));
            Assert.Equal(preview.Access, buildings.GetSimulationRef(placement.BuildingId).Access);
            Assert.Equal(Budget - BuildingCatalog.Get(model).Cost, buildings.Money);
            Assert.True(placement.Undo());
            AssertUnchanged(roads, buildings, Budget, 1);
        }

        [Theory]
        [InlineData(BuildingModel.FestivalStage, true)]
        [InlineData(BuildingModel.Harbor, true)]
        [InlineData(BuildingModel.CargoPort, true)]
        [InlineData(BuildingModel.FerryTerminal, true)]
        [InlineData(BuildingModel.Marina, true)]
        [InlineData(BuildingModel.WaterPump, false)]
        [InlineData(BuildingModel.LargeWaterPump, false)]
        [InlineData(BuildingModel.SewagePlant, false)]
        [InlineData(BuildingModel.WastewaterWorks, false)]
        public void ShoreByItselfOnlySufficesForWaterUtilities(BuildingModel model, bool needsRoad)
        {
            var map = new ContinuousHeightmap(97, 2);
            for (int z = 0; z < 97; z++)
                for (int x = 0; x < 97; x++) map.SetHeight(x * 97 + z, (160 - z * 2) * .03f);
            var roads = new RoadNetworkV2(map.WorldSize);
            var buildings = new BuildingManagerV2(roads, map, Budget);
            var economy = new CityEconomyV2(buildings);
            float depth = BuildingManagerV2.ManualDimensions(model).Depth;
            var site = new Vec2(90, 159 - depth / 2);
            if (!needsRoad)
            {
                Assert.True(buildings.TryPlaceManual(model, site, MathF.PI, 1, out var cmd));
                Assert.False(buildings.GetSimulationRef(cmd.BuildingId).Access.IsValid);
                Assert.Equal(Budget - BuildingCatalog.Get(model).Cost, buildings.Money);
                Assert.True(cmd.Undo());
                AssertUnchanged(roads, buildings, Budget, 0);
                return;
            }

            Assert.False(buildings.TryQuoteManualPlacement(model, site, MathF.PI, 1, out _, out var issue));
            Assert.Equal(BuildingPlacementFailure.NeedsRoad, issue);
            Assert.False(buildings.TryPlaceManual(model, site, MathF.PI, 1, out _));
            Assert.False(buildings.TryPlaceFixedShoreBuilding(model, site, MathF.PI, out _));
            Assert.False(economy.TryBuildDetachedBuilding(model, site, false, out _, out _));
            AssertUnchanged(roads, buildings, Budget, 0);
            float streetZ = 159.5f - depth - RoadProfile.Get(RoadKind.Street).HalfWidth - 1;
            var a = new Vec3(20, 1, streetZ);
            var b = new Vec3(160, 1, streetZ);
            var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            Assert.True(buildings.TryPlaceManual(model, site, 0, 1, out var placed));
            Assert.Equal(edge, buildings.GetSimulationRef(placed.BuildingId).Access.EdgeId);
            Assert.True(placed.Undo());
            AssertUnchanged(roads, buildings, Budget, 1);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void HandDrawnAreasRequireStreetFrontage(bool plaza)
        {
            var (roads, buildings, _) = City();
            float z = 101 + RoadProfile.Get(RoadKind.Street).HalfWidth;
            var ring = new[] { new Vec2(120, z), new Vec2(160, z), new Vec2(160, z + 30), new Vec2(120, z + 30) };
            bool Place(out BuildingPlacementUndo cmd) => plaza ? buildings.TryPlaceCustomPlaza(ring, out cmd)
                : buildings.TryPlaceCustomPark(ring, out cmd);
            Assert.False(Place(out _));
            AssertUnchanged(roads, buildings, Budget, 0);
            var edge = Road(roads);
            Assert.True(Place(out var placement));
            Assert.Equal(edge, buildings.GetSimulationRef(placement.BuildingId).Access.EdgeId);
            Assert.True(placement.Undo());
            AssertUnchanged(roads, buildings, Budget, 1);
            Assert.True(roads.RemoveEdge(edge));
            Assert.False(Place(out _));
            AssertUnchanged(roads, buildings, Budget, 0);
        }

        [Theory]
        [InlineData(BuildingModel.TubeHouse)]
        [InlineData(BuildingModel.Market)]
        [InlineData(BuildingModel.PolicePost)]
        [InlineData(BuildingModel.DieselPlant)]
        public void OrdinaryBuildingsRejectForcedDetachedAndFixedShorePaths(BuildingModel model)
        {
            var (roads, buildings, economy) = City();
            Road(roads, 350);
            Assert.False(buildings.TryQuoteManualPlacement(model, Site, 0, 1, out _, out var reason));
            Assert.Equal(BuildingPlacementFailure.NeedsRoad, reason);
            Assert.False(economy.TryBuildDetachedBuilding(model, Site, false, out var undo, out var redo));
            Assert.Null(undo);
            Assert.Null(redo);
            Assert.False(buildings.TryPlaceFixedShoreBuilding(model, Site, 0, out _));
            AssertUnchanged(roads, buildings, Budget, 1);
        }

        [Theory]
        [InlineData(BuildingModel.TubeHouse)]
        [InlineData(BuildingModel.Market)]
        [InlineData(BuildingModel.PolicePost)]
        [InlineData(BuildingModel.DieselPlant)]
        public void RecheckAccessAndChargeOnlyTheCatalogPrice(BuildingModel model)
        {
            int cost = BuildingCatalog.Get(model).Cost;
            var (roads, buildings, economy) = City(cost - 1);
            var edge = Road(roads);
            Assert.False(buildings.TryPlaceManual(model, Site, 0, 1, out _));
            AssertUnchanged(roads, buildings, cost - 1, 1);
            buildings.ApplyOperatingResult(1);
            Assert.True(buildings.TryQuoteManualPlacement(model, Site, 0, 1, out var preview));
            Assert.Equal(edge, preview.Access.EdgeId);
            Assert.True(roads.RemoveEdge(edge));
            Assert.False(buildings.TryPlaceManual(model, Site, 0, 1, out _));
            Assert.False(economy.TryBuildDetachedBuilding(model, Site, false, out _, out _));
            AssertUnchanged(roads, buildings, cost, 0);

            edge = Road(roads);
            Assert.True(buildings.TryPlaceManual(model, Site, 0, 1, out var placement));
            Assert.False(buildings.TryPlaceManual(model, Site, 0, 1, out _));
            Assert.Equal(0, buildings.Money);
            Assert.Equal(1, roads.EdgeCount);
            Assert.Equal(2, roads.NodeCount);
            Assert.True(placement.Undo());
            AssertUnchanged(roads, buildings, cost, 1);
            Assert.True(placement.Redo());
            Assert.Equal(0, buildings.Money);
            economy.Utilities.RefreshUtilities(12);
            Assert.True(buildings.TryGet(placement.BuildingId, out var current));
            Assert.Equal(edge, current.Access.EdgeId);
            Assert.Equal(preview.Footprint, current.Footprint);
            Assert.NotEqual(0, current.NetworkId);
            Assert.True(roads.RemoveEdge(edge));
            economy.Utilities.RefreshUtilities(12);
            Assert.True(buildings.TryGet(placement.BuildingId, out current));
            Assert.False(current.Access.IsValid);
            Assert.Equal(0, current.NetworkId);
            edge = Road(roads);
            economy.Utilities.RefreshUtilities(12);
            Assert.True(buildings.TryGet(placement.BuildingId, out current));
            Assert.Equal(edge, current.Access.EdgeId);
            Assert.NotEqual(0, current.NetworkId);
        }

        [Theory]
        [InlineData(RoadKind.Highway, RoadElevationMode.Ground)]
        [InlineData(RoadKind.Street, RoadElevationMode.Elevated)]
        public void NearbyInaccessibleRoadDoesNotAllowPlacement(RoadKind kind, RoadElevationMode elevation)
        {
            var (roads, buildings, economy) = City();
            Road(roads, 100, kind, elevation);
            Assert.False(buildings.TryPlaceManual(BuildingModel.TubeHouse, Site, 0, 1, out _));
            Assert.False(economy.TryBuildDetachedBuilding(BuildingModel.Market, new Vec2(128, 123), false, out _, out _));
            AssertUnchanged(roads, buildings, Budget, 1);
        }

        [Fact]
        public void FailedTransfersAndStaleParcelCannotChangeHistory()
        {
            var (roads, buildings, _) = City();
            var edge = Road(roads);
            Assert.True(buildings.TryPlaceManual(BuildingModel.TubeHouse, Site, 0, 1, out var placement));
            var id = placement.BuildingId;
            int cash = buildings.Money;
            var target = new Vec2(240, 110);
            Assert.True(buildings.TryQuoteDuplicate(id, target, 0, out _));
            Assert.True(buildings.TryQuoteMove(id, target, 0, out _));
            Assert.True(roads.RemoveEdge(edge));
            Assert.False(buildings.TryMove(id, target, 0, out _));
            Assert.False(buildings.TryDuplicate(id, target, 0, out _));
            Assert.False(buildings.TryPlaceOnParcel(edge, 1, 20, 1, 1, BuildingModel.RowHouse, out _));
            Assert.Equal(cash, buildings.Money);
            Assert.True(buildings.TryGet(id, out _));
            Assert.True(placement.Undo());
            Assert.False(placement.Redo());
            AssertUnchanged(roads, buildings, Budget, 0);
        }

        [Theory]
        [InlineData(14.1f)]
        [InlineData(17f)]
        [InlineData(19.9f)]
        public void AParallelStreetCannotSupplyAHomeAfterItsStreetIsRemoved(float gap)
        {
            var (roads, buildings, economy) = City();
            var street = Road(roads);
            Assert.True(buildings.TryPlaceManual(BuildingModel.TubeHouse, Site, 0, 1, out var placement));
            var home = buildings.GetSimulationRef(placement.BuildingId);
            float curbZ = home.Position.Z - home.Depth / 2;
            Assert.True(roads.RemoveEdge(street));
            Road(roads, curbZ - gap - RoadProfile.Get(RoadKind.Street).HalfWidth);
            economy.Utilities.RefreshUtilities(12);
            Assert.True(buildings.TryGet(placement.BuildingId, out var disconnected));
            Assert.False(disconnected.Access.IsValid);
            Assert.Equal(0, disconnected.NetworkId);
            Assert.False(disconnected.Powered || disconnected.Watered || disconnected.Sewered);
        }

        [Fact]
        public void AnObstacleInTheEntranceGapBlocksTheQuoteAndCommit()
        {
            var (roads, buildings, _) = City();
            Road(roads);
            var point = new Vec2(Site.X, 100 + RoadProfile.Get(RoadKind.Street).HalfWidth + .5f);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(1, 1), Model = BuildingModel.SmallPark, Type = CellType.CivicService,
                Position = new Vec3(point.X, 1, point.Z), Width = 4, Depth = .5f, Height = 1, Level = 1,
                Footprint = new Obb2D(point, 2, .25f, 1, 0)
            });
            Assert.False(buildings.TryQuoteManualPlacement(BuildingModel.TubeHouse, Site, 0, 1, out _));
            Assert.False(buildings.TryPlaceManual(BuildingModel.TubeHouse, Site, 0, 1, out _));
            Assert.Equal(Budget, buildings.Money);
            Assert.Equal(1, roads.EdgeCount);
            Assert.Equal(2, roads.NodeCount);
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            Assert.Single(ids);
        }

        private static void AssertUnchanged(RoadNetworkV2 roads, BuildingManagerV2 buildings, int cash, int edges)
        {
            Assert.Equal(cash, buildings.Money);
            Assert.Equal(edges, roads.EdgeCount);
            Assert.Equal(2 * edges, roads.NodeCount);
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            Assert.Empty(ids);
        }
    }
}
