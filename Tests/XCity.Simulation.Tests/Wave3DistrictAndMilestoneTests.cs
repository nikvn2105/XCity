using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class Wave3DistrictAndMilestoneTests
    {
        private static (ContinuousHeightmap Terrain, RoadNetworkV2 Roads, DistrictManagerV2 Districts, ZoneStripSystem Zones, BuildingManagerV2 Buildings, CityEconomyV2 Economy, EntityId RoadEdge)
            CreateFlatTestCity(float worldSize = 512f, int budget = 500_000, bool sandbox = false)
        {
            int verts = (int)(worldSize / 4f) + 1;
            var terrain = new ContinuousHeightmap(verts, 4f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, budget, zones, districts, sandbox) { BypassPollutionSeparation = true };

            var start = new Vec3(64f, 0f, 128f);
            var end = new Vec3(384f, 0f, 128f);
            var req = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(start, end),
                Kind = RoadKind.Avenue,
                Budget = budget
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, terrain, req, out var plan));
            Assert.True(RoadBuilderV2.CommitRoad(roads, terrain, plan, out var record));
            zones.SyncWithRoadNetwork();

            var economy = new CityEconomyV2(buildings, districts, seed: 42);
            return (terrain, roads, districts, zones, buildings, economy, record.FirstNewEdge);
        }

        private static EntityId PlaceBuilding(BuildingManagerV2 buildings, BuildingModel model, Vec2 pos)
        {
            Assert.True(buildings.TryPlaceManual(model, pos, 0f, 0f, out var placement), $"Failed to place {model} at ({pos.X}, {pos.Z})");
            return placement.BuildingId;
        }

        private static void PlaceCoreUtilities(ContinuousHeightmap terrain, BuildingManagerV2 buildings)
        {
            // Small water basin for WaterPump & SewagePlant intake/discharge, far from the z=102 test buildings.
            int n = terrain.VertexResolution;
            float curb = 128 + RoadProfile.Get(RoadKind.Avenue).HalfWidth;
            for (int vx = 34; vx <= 49; vx++)
                for (int vz = 37; vz <= 45; vz++)
                    terrain.SetHeight(vx * n + vz, (curb + (vx < 41 ? 13 : 17) - vz * 4) * .03f);
            PlaceBuilding(buildings, BuildingModel.FusionPlant, new Vec2(80f, 152f));
            PlaceBuilding(buildings, BuildingModel.WaterPump, new Vec2(144f, 152f));
            PlaceBuilding(buildings, BuildingModel.SewagePlant, new Vec2(184f, 152f));
            PlaceBuilding(buildings, BuildingModel.Incinerator, new Vec2(224f, 152f));
        }

        private static Vec2[] SquarePolygon(float minX, float minZ, float maxX, float maxZ) => new[]
        {
            new Vec2(minX, minZ),
            new Vec2(maxX, minZ),
            new Vec2(maxX, maxZ),
            new Vec2(minX, maxZ)
        };

        [Fact]
        public void GlobalPolicies_AppliesCityWide_MergesWithDistrictOverrides_AndPersistsInSnapshot()
        {
            var (terrain, _, districts, _, buildings, economy, _) = CreateFlatTestCity(sandbox: true);
            PlaceCoreUtilities(terrain, buildings);
            var home = PlaceBuilding(buildings, BuildingModel.VnSocialHousing, new Vec2(153f, 107f));
            buildings.GetSimulationRef(home).ResidentCount = 160;
            var shopId = PlaceBuilding(buildings, BuildingModel.VnShophouseRow, new Vec2(260f, 112f));

            // Baseline without global policies or districts.
            economy.Tick();
            int baseCommercialTax = economy.Budget.CommercialTax;
            float baseLandValue = economy.EffectiveLandValue(new Vec2(260f, 112f));
            int baseGarbage = economy.Services.GarbageProduced;
            Assert.True(baseCommercialTax > 0);

            // Global policies apply city-wide without any painted district.
            economy.GlobalPolicies = CityPolicy.HighTechFocus | CityPolicy.SmallBusinessBoost | CityPolicy.Recycling;
            Assert.Equal(economy.GlobalPolicies, economy.EffectivePoliciesAt(EntityId.Invalid));
            economy.Tick();

            Assert.True(economy.Budget.CommercialTax > baseCommercialTax,
                $"Expected SmallBusinessBoost global policy to raise commercial tax ({economy.Budget.CommercialTax} vs {baseCommercialTax})");
            Assert.True(economy.EffectiveLandValue(new Vec2(260f, 112f)) > baseLandValue,
                "Expected HighTechFocus global policy to raise effective land value");
            Assert.True(economy.Services.GarbageProduced <= baseGarbage,
                "Expected Recycling global policy to reduce or maintain garbage produced");

            // Per-district override merges with GlobalPolicies (OR bitmask).
            var districtId = districts.CreateDistrict("Quận 1", 0, SquarePolygon(220f, 70f, 320f, 140f),
                (uint)CityPolicy.FreePublicTransit);
            Assert.True(districtId.IsValid);
            var effective = economy.EffectivePoliciesAt(districtId);
            Assert.True((effective & CityPolicy.HighTechFocus) != 0);
            Assert.True((effective & CityPolicy.SmallBusinessBoost) != 0);
            Assert.True((effective & CityPolicy.FreePublicTransit) != 0);

            // Snapshot save/load round-trip preserves GlobalPolicies.
            var snapshot = CitySnapshotV2.Capture(economy, MapSpec.Classic);
            Assert.Equal((int)economy.GlobalPolicies, snapshot.GlobalPolicies);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Equal(economy.GlobalPolicies, restored.Economy.GlobalPolicies);

            // Legacy snapshot with GlobalPolicies == 0 loads cleanly as CityPolicy.None.
            snapshot.GlobalPolicies = 0;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var legacy));
            Assert.Equal(CityPolicy.None, legacy.Economy.GlobalPolicies);
        }

        [Fact]
        public void DistrictSpecialization_AndFertility_BoostsAgricultureFarmOutput()
        {
            // 1) Baseline flat dry terrain with no specialization.
            var (dryTerrain, _, _, _, dryBuildings, dryEconomy, _) = CreateFlatTestCity(sandbox: true);
            PlaceCoreUtilities(dryTerrain, dryBuildings);
            PlaceBuilding(dryBuildings, BuildingModel.RiceFarm, new Vec2(290f, 110f));
            dryEconomy.Tick();
            Assert.Equal(0f, dryEconomy.Fields.SampleFertility(new Vec2(290f, 102f)));
            int baseRaw = dryEconomy.SupplyChain.RawProduced;
            Assert.True(baseRaw > 0);

            // 2) Fertile alluvial land near fresh water + Agriculture district specialization.
            var (terrain, _, districts, _, fertileBuildings, fertileEconomy, _) = CreateFlatTestCity(sandbox: true);
            // Dig a fresh-water channel right next to z=82 so land at z=102 is fertile alluvial bank.
            int n = terrain.VertexResolution;
            for (int vx = 64; vx <= 85; vx++)
                for (int vz = 16; vz <= 21; vz++)
                    terrain.SetHeight(vx * n + vz, -2f);

            PlaceCoreUtilities(terrain, fertileBuildings);
            PlaceBuilding(fertileBuildings, BuildingModel.RiceFarm, new Vec2(290f, 110f));
            var agriId = districts.CreateDistrict("Vùng Lúa", 2, SquarePolygon(250f, 60f, 340f, 140f),
                specialization: DistrictSpecialization.Agriculture);
            Assert.True(agriId.IsValid);

            fertileEconomy.Tick();
            float fertility = fertileEconomy.Fields.SampleFertility(new Vec2(290f, 102f));
            Assert.True(fertility > 0.2f, $"Expected alluvial bank fertility > 0.2, got {fertility}");
            Assert.True(fertileEconomy.SupplyChain.RawProduced > baseRaw,
                $"Expected fertile Agriculture farm output ({fertileEconomy.SupplyChain.RawProduced}) > baseline ({baseRaw})");

            // Round-trip specialization in snapshot.
            var snapshot = CitySnapshotV2.Capture(fertileEconomy, MapSpec.Classic);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Equal(DistrictSpecialization.Agriculture, restored.Districts.SpecializationAt(agriId));
        }

        [Fact]
        public void DistrictSpecialization_HighTechIndustry_BoostsElectronicsTaxAndLowersPollution()
        {
            var (terrain, _, districts, _, buildings, economy, _) = CreateFlatTestCity(sandbox: true);
            PlaceCoreUtilities(terrain, buildings);
            var home = PlaceBuilding(buildings, BuildingModel.VnSocialHousing, new Vec2(153f, 107f));
            buildings.GetSimulationRef(home).ResidentCount = 160;
            var plantPos = new Vec2(290f, 106f);
            PlaceBuilding(buildings, BuildingModel.VnElectronicsPlant, plantPos);

            var districtId = districts.CreateDistrict("Khu CNC", 4, SquarePolygon(240f, 60f, 350f, 145f),
                specialization: DistrictSpecialization.None);
            Assert.True(districtId.IsValid);

            economy.Tick();
            int baseTax = economy.Budget.IndustrialTax;
            float baseAir = economy.Fields.SampleAirPollution(plantPos);
            Assert.True(baseTax > 0);
            Assert.True(baseAir > 0f);

            Assert.True(districts.SetSpecialization(districtId, DistrictSpecialization.HighTechIndustry));
            // Advance to next periodic refresh so pollution field recalculates.
            for (int i = 0; i < CityEconomyV2.GrowthInterval; i++)
                economy.Tick();

            int highTechTax = economy.Budget.IndustrialTax;
            float highTechAir = economy.Fields.SampleAirPollution(plantPos);
            Assert.True(highTechTax > baseTax, $"Expected HighTechIndustry tax ({highTechTax}) > baseline ({baseTax})");
            Assert.True(highTechAir < baseAir, $"Expected HighTechIndustry air pollution ({highTechAir}) < baseline ({baseAir})");
        }

        [Fact]
        public void DistrictSpecialization_TourismLeisure_BoostsNightMarketAndShophouseRevenue()
        {
            var (terrain, _, districts, _, buildings, economy, _) = CreateFlatTestCity(sandbox: true);
            PlaceCoreUtilities(terrain, buildings);
            var home = PlaceBuilding(buildings, BuildingModel.VnSocialHousing, new Vec2(153f, 107f));
            buildings.GetSimulationRef(home).ResidentCount = 160;
            PlaceBuilding(buildings, BuildingModel.NightMarket, new Vec2(256f, 112f));
            PlaceBuilding(buildings, BuildingModel.VnShophouseRow, new Vec2(304f, 112f));

            var districtId = districts.CreateDistrict("Phố Du Lịch", 1, SquarePolygon(220f, 60f, 350f, 145f),
                specialization: DistrictSpecialization.None);
            Assert.True(districtId.IsValid);

            economy.Tick();
            int baseCommercialTax = economy.Budget.CommercialTax;
            Assert.True(baseCommercialTax > 0);

            Assert.True(districts.SetSpecialization(districtId, DistrictSpecialization.TourismLeisure));
            economy.Tick();

            int tourismTax = economy.Budget.CommercialTax;
            Assert.True(tourismTax > baseCommercialTax,
                $"Expected TourismLeisure commercial tax ({tourismTax}) > baseline ({baseCommercialTax})");
        }

        [Fact]
        public void DistrictSpecialization_EcoUrban_BoostsHappinessAndLowersPollution()
        {
            var (terrain, _, districts, _, buildings, economy, _) = CreateFlatTestCity(sandbox: true);
            PlaceCoreUtilities(terrain, buildings);
            var homeId = PlaceBuilding(buildings, BuildingModel.VnTownhouseRow, new Vec2(260f, 112f));
            var indPos = new Vec2(310f, 108f);
            PlaceBuilding(buildings, BuildingModel.VnGarmentFactory, indPos);

            var districtId = districts.CreateDistrict("Khu Sinh Thái", 2, SquarePolygon(220f, 60f, 360f, 145f),
                specialization: DistrictSpecialization.None);
            Assert.True(districtId.IsValid);

            economy.Tick();
            buildings.TryGet(homeId, out var homeBefore);
            int baseHappiness = economy.HomeHappiness(homeBefore);
            float baseAir = economy.Fields.SampleAirPollution(indPos);

            Assert.True(districts.SetSpecialization(districtId, DistrictSpecialization.EcoUrban));
            for (int i = 0; i < CityEconomyV2.GrowthInterval; i++)
                economy.Tick();

            buildings.TryGet(homeId, out var homeAfter);
            int ecoHappiness = economy.HomeHappiness(homeAfter);
            float ecoAir = economy.Fields.SampleAirPollution(indPos);
            Assert.True(ecoHappiness > baseHappiness, $"Expected EcoUrban happiness ({ecoHappiness}) > baseline ({baseHappiness})");
            Assert.True(ecoAir < baseAir, $"Expected EcoUrban air pollution ({ecoAir}) < baseline ({baseAir})");
        }

        [Fact]
        public void Milestones_TileUnlockCount_MapTilePurchase_AndLegacyAutoUnlock()
        {
            // Verify progressive TileUnlockCount across all 7 milestone tiers.
            int prevTiles = 0;
            for (int tier = 0; tier < CityMilestoneV2.TierCount; tier++)
            {
                var info = CityMilestoneV2.GetTier(tier);
                Assert.True(info.TileUnlockCount > prevTiles, $"Tier {tier} TileUnlockCount should increase strictly");
                prevTiles = info.TileUnlockCount;
            }
            Assert.Equal(CityMilestoneV2.TotalMapTiles, CityMilestoneV2.GetTier(CityMilestoneV2.MaxTier).TileUnlockCount);

            // Start a fresh city: Tier 0 starts with 1 unlocked tile and MaxUnlockedTiles == 1.
            var (_, _, _, _, buildings, economy, _) = CreateFlatTestCity(worldSize: 512f, budget: 200_000);
            Assert.Equal(1, economy.UnlockedTileCount);
            Assert.Equal(1, economy.MaxUnlockedTiles);
            Assert.True(economy.IsTileUnlocked(CityEconomyV2.StarterTileIndex));
            Assert.False(economy.CanBuyTile(5)); // Quota full at Tier 0.

            // Simulate reaching Tier 2 (1,500 pop -> 3 tiles allowed) via snapshot restore.
            var snap = CitySnapshotV2.Capture(economy, MapSpec.Classic);
            snap.HighestMilestoneReached = 2;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snap, out var promoted));
            var eco = promoted.Economy;
            Assert.Equal(3, eco.MaxUnlockedTiles);
            Assert.Equal(1, eco.UnlockedTileCount);

            // Corner tile 0 is NOT orthogonally adjacent to center tile 4.
            Assert.False(eco.CanBuyTile(0));
            // Adjacent tile 5 (East of center 4) IS purchasable.
            Assert.True(eco.CanBuyTile(5));
            int price5 = eco.TilePrice(5);
            int moneyBefore = eco.Money;
            Assert.True(eco.TryBuyTile(5));
            Assert.True(eco.IsTileUnlocked(5));
            Assert.Equal(2, eco.UnlockedTileCount);
            Assert.Equal(moneyBefore - price5, eco.Money);
            Assert.False(eco.TryBuyTile(5)); // Already unlocked.

            // Buy one more adjacent tile (tile 1, South of center 4) to reach quota 3/3.
            Assert.True(eco.TryBuyTile(1));
            Assert.Equal(3, eco.UnlockedTileCount);
            Assert.False(eco.CanBuyTile(3)); // Quota reached (3/3).

            // Snapshot preserves UnlockedTileMask.
            var savedWithTiles = CitySnapshotV2.Capture(promoted);
            Assert.Equal(eco.UnlockedTileMask, savedWithTiles.UnlockedTileMask);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(savedWithTiles, out var reloaded));
            Assert.Equal(eco.UnlockedTileMask, reloaded.Economy.UnlockedTileMask);

            // Legacy save compatibility: UnlockedTileMask == 0 auto-unlocks starter tile + tiles with existing buildings/roads.
            var (legacyTerrain, legacyRoads, legacyDistricts, legacyZones, legacyBuildings, legacyEco, _) =
                CreateFlatTestCity(worldSize: 512f, budget: 200_000);
            // Road runs at z=128 (tile row 0) from x=64 (col 0) to x=384 (col 2) -> tiles 0, 1, 2!
            var windId = PlaceBuilding(legacyBuildings, BuildingModel.WindPlant, new Vec2(96f, 152f));
            var fusionId = PlaceBuilding(legacyBuildings, BuildingModel.FusionPlant, new Vec2(360f, 152f));
            Assert.True(legacyBuildings.TryGet(windId, out var windB));
            Assert.True(legacyBuildings.TryGet(fusionId, out var fusionB));
            var legacySnap = CitySnapshotV2.Capture(legacyEco, MapSpec.Classic);
            legacySnap.UnlockedTileMask = 0; // Simulate pre-Wave-3 save.
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(legacySnap, out var legacyRestored));
            Assert.True(legacyRestored.Economy.IsTileUnlocked(CityEconomyV2.StarterTileIndex));
            Assert.True(legacyRestored.Economy.IsTileUnlocked(legacyRestored.Economy.TileIndexAt(windB.Footprint.Center)));
            Assert.True(legacyRestored.Economy.IsTileUnlocked(legacyRestored.Economy.TileIndexAt(fusionB.Footprint.Center)));
        }
    }
}
