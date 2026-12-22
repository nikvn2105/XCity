using System;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class Wave4TourismLandmarksTests
    {
        private static (ContinuousHeightmap Terrain, RoadNetworkV2 Roads, DistrictManagerV2 Districts, ZoneStripSystem Zones, BuildingManagerV2 Buildings, CityEconomyV2 Economy, EntityId RoadEdge)
            CreateFlatTestCity(float worldSize = 512f, int budget = 1_000_000, bool sandbox = true)
        {
            int verts = (int)(worldSize / 4f) + 1;
            var terrain = new ContinuousHeightmap(verts, 4f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, budget, zones, districts, sandbox) { BypassPollutionSeparation = true };

            var start = new Vec3(48f, 0f, 160f);
            var end = new Vec3(448f, 0f, 160f);
            var req = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(start, end),
                Kind = RoadKind.Avenue,
                Budget = budget
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, terrain, req, out var plan));
            Assert.True(RoadBuilderV2.CommitRoad(roads, terrain, plan, out var record));
            zones.SyncWithRoadNetwork();

            var economy = new CityEconomyV2(buildings, districts, seed: 77);
            return (terrain, roads, districts, zones, buildings, economy, record.FirstNewEdge);
        }

        private static EntityId PlaceBuilding(BuildingManagerV2 buildings, BuildingModel model, Vec2 pos)
        {
            Assert.True(buildings.TryPlaceManual(model, pos, 0f, 0f, out var placement), $"Failed to place {model} at ({pos.X}, {pos.Z})");
            return placement.BuildingId;
        }

        private static void PlaceCoreUtilities(ContinuousHeightmap terrain, BuildingManagerV2 buildings)
        {
            int n = terrain.VertexResolution;
            float curb = 160 + RoadProfile.Get(RoadKind.Avenue).HalfWidth;
            for (int vx = 30; vx <= 48; vx++)
                for (int vz = 45; vz <= 58; vz++)
                    terrain.SetHeight(vx * n + vz, (curb + (vx < 39 ? 13 : 17) - vz * 4) * .03f);
            PlaceBuilding(buildings, BuildingModel.FusionPlant, new Vec2(72f, 192f));
            PlaceBuilding(buildings, BuildingModel.WaterPump, new Vec2(136f, 180f));
            PlaceBuilding(buildings, BuildingModel.SewagePlant, new Vec2(176f, 180f));
            PlaceBuilding(buildings, BuildingModel.Incinerator, new Vec2(224f, 184f));
        }

        private static Vec2[] SquarePolygon(float minX, float minZ, float maxX, float maxZ) => new[]
        {
            new Vec2(minX, minZ),
            new Vec2(maxX, minZ),
            new Vec2(maxX, maxZ),
            new Vec2(minX, maxZ)
        };

        [Fact]
        public void UniqueLandmarks_PreserveEnumOrder_AndExposeCatalogMetadata()
        {
            Assert.True((int)BuildingModel.ObservationTower > (int)BuildingModel.LargeRailStation);
            Assert.Equal((int)BuildingModel.ObservationTower + 1, (int)BuildingModel.CityMuseum);
            Assert.Equal((int)BuildingModel.CityMuseum + 1, (int)BuildingModel.GrandOperaHouse);
            Assert.Equal((int)BuildingModel.GrandOperaHouse + 1, (int)BuildingModel.HeritageSquare);

            BuildingModel[] landmarks =
            {
                BuildingModel.HeritageSquare,
                BuildingModel.CityMuseum,
                BuildingModel.GrandOperaHouse,
                BuildingModel.ObservationTower
            };

            foreach (var model in landmarks)
            {
                Assert.True(BuildingRules.IsUniqueLandmark(model));
                Assert.True(BuildingCatalog.IsUnique(model));
                var info = BuildingCatalog.Get(model);
                Assert.Equal(CellType.CivicService, info.Type);
                Assert.False(string.IsNullOrWhiteSpace(info.Name));
                Assert.True(info.Cost > 0);
                Assert.True(info.Height > 10f);
                Assert.True(BuildingCatalog.ServiceUpkeep(model) > 0);
                Assert.True(BuildingCatalog.UnlockPopulation(model) >= 1500);
                var spec = BuildingCatalog.Landmark(model);
                Assert.True(spec.IsUnique);
                Assert.True(spec.Attractiveness >= 24);
                Assert.True(spec.LandValueRadius >= 160f);
                Assert.True(spec.LandValueBoost >= 20f);
                Assert.True(ServiceCatalog.Jobs(new BuildingFacts { Type = CellType.CivicService, Model = model, Level = 1 }) > 0);
            }
        }

        [Fact]
        public void UniqueLandmark_CanOnlyBeBuiltOnce_UntilRemoved()
        {
            var (terrain, _, _, _, buildings, _, _) = CreateFlatTestCity();
            PlaceCoreUtilities(terrain, buildings);

            Assert.True(buildings.TryPlaceManual(BuildingModel.ObservationTower, new Vec2(280f, 136f), 0f, 0f, out var first));
            Assert.True(buildings.HasBuildingOfModel(BuildingModel.ObservationTower));

            Assert.False(buildings.TryQuoteManualPlacement(BuildingModel.ObservationTower, new Vec2(350f, 136f), 0f, 0f, out _, out var failure));
            Assert.Equal(BuildingPlacementFailure.AlreadyBuilt, failure);
            Assert.False(buildings.TryPlaceManual(BuildingModel.ObservationTower, new Vec2(350f, 136f), 0f, 0f, out _));

            // Undo removes the unique landmark and unlocks rebuilding it elsewhere.
            Assert.True(first.Undo());
            Assert.False(buildings.HasBuildingOfModel(BuildingModel.ObservationTower));
            Assert.True(buildings.TryPlaceManual(BuildingModel.ObservationTower, new Vec2(350f, 136f), 0f, 0f, out _));
        }

        [Fact]
        public void PlacingLandmark_BoostsAttractiveness_Tourists_TourismIncome_AndNearbyLandValue()
        {
            var (terrain, _, districts, _, buildings, economy, _) = CreateFlatTestCity();
            PlaceCoreUtilities(terrain, buildings);

            economy.Tick();
            Assert.Equal(0, economy.TouristAttractiveness);
            Assert.Equal(0, economy.DailyTourists);
            Assert.Equal(0, economy.Budget.TourismIncome);
            float baseLandValue = economy.EffectiveLandValue(new Vec2(320f, 130f));

            // Place a Unique Landmark (GrandOperaHouse)
            PlaceBuilding(buildings, BuildingModel.GrandOperaHouse, new Vec2(300f, 136f));
            economy.Tick();

            int afterLandmarkAttr = economy.TouristAttractiveness;
            int afterLandmarkTourists = economy.DailyTourists;
            int afterLandmarkIncome = economy.Budget.TourismIncome;
            float afterLandmarkLandValue = economy.EffectiveLandValue(new Vec2(320f, 130f));

            Assert.True(afterLandmarkAttr >= BuildingCatalog.Landmark(BuildingModel.GrandOperaHouse).Attractiveness);
            Assert.True(afterLandmarkTourists > 0);
            Assert.True(afterLandmarkIncome > 0);
            Assert.Equal(1, economy.ActiveLandmarkCount);
            Assert.True(afterLandmarkLandValue > baseLandValue + 10f,
                $"Expected landmark to raise nearby land value ({afterLandmarkLandValue} vs {baseLandValue})");

            // Adding a TourismLeisure district with commercial activity + a park + a regional rail hub boosts tourism further.
            var districtId = districts.CreateDistrict("Phố Du Lịch", 0, SquarePolygon(350f, 80f, 440f, 200f),
                0u, DistrictSpecialization.TourismLeisure);
            Assert.True(districtId.IsValid);
            PlaceBuilding(buildings, BuildingModel.VnShophouseRow, new Vec2(380f, 136f));
            PlaceBuilding(buildings, BuildingModel.LargePark, new Vec2(430f, 140f));
            PlaceBuilding(buildings, BuildingModel.LargeRailStation, new Vec2(280f, 180f));
            economy.Tick();

            Assert.True(economy.TouristAttractiveness > afterLandmarkAttr);
            Assert.True(economy.TourismOutsideConnections >= 1);
            Assert.True(economy.DailyTourists > afterLandmarkTourists);
            Assert.True(economy.Budget.TourismIncome > afterLandmarkIncome);
        }

        [Fact]
        public void CitySnapshotV2_RoundTripsTourismAndLandmarks_AndRemainsBackwardCompatible()
        {
            var (terrain, _, _, _, buildings, economy, _) = CreateFlatTestCity();
            PlaceCoreUtilities(terrain, buildings);
            PlaceBuilding(buildings, BuildingModel.HeritageSquare, new Vec2(280f, 136f));
            PlaceBuilding(buildings, BuildingModel.CityMuseum, new Vec2(356f, 136f));
            economy.Tick();

            Assert.Equal(2, economy.ActiveLandmarkCount);
            Assert.True(economy.TouristAttractiveness > 0);
            Assert.True(economy.DailyTourists > 0);
            Assert.True(economy.Budget.TourismIncome > 0);

            var snapshot = CitySnapshotV2.Capture(economy, MapSpec.Classic);
            Assert.Equal(economy.TouristAttractiveness, snapshot.Statistics.TouristAttractiveness);
            Assert.Equal(economy.DailyTourists, snapshot.Statistics.DailyTourists);
            Assert.Equal(economy.Budget.TourismIncome, snapshot.Statistics.Budget.TourismIncome);

            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Equal(economy.TouristAttractiveness, restored.Economy.TouristAttractiveness);
            Assert.Equal(economy.DailyTourists, restored.Economy.DailyTourists);
            Assert.Equal(economy.Budget.TourismIncome, restored.Economy.Budget.TourismIncome);
            Assert.Equal(2, restored.Economy.ActiveLandmarkCount);
            Assert.True(restored.Buildings.HasBuildingOfModel(BuildingModel.HeritageSquare));
            Assert.True(restored.Buildings.HasBuildingOfModel(BuildingModel.CityMuseum));

            // Simulate a legacy save that predates Wave 4D tourism fields (all zeroed).
            snapshot.Statistics.TouristAttractiveness = 0;
            snapshot.Statistics.DailyTourists = 0;
            snapshot.Statistics.Budget.TourismIncome = 0;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var legacy));
            Assert.Equal(0, legacy.Economy.TouristAttractiveness);
            Assert.Equal(0, legacy.Economy.DailyTourists);
            Assert.Equal(0, legacy.Economy.Budget.TourismIncome);
            legacy.Economy.Tick();
            Assert.True(legacy.Economy.TouristAttractiveness > 0);
            Assert.True(legacy.Economy.DailyTourists > 0);
            Assert.True(legacy.Economy.Budget.TourismIncome > 0);
        }
    }
}
