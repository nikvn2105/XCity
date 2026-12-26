using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2VietnamUpgradesTests
    {
        private static (RoadNetworkV2 Roads, ContinuousHeightmap Terrain, BuildingManagerV2 Buildings, CityEconomyV2 Economy, EntityId MainRoad)
            CreateFlatCity(int budget = 500000)
        {
            var terrain = new ContinuousHeightmap(257, 8);
            for (int i = 0; i < terrain.VertexResolution * terrain.VertexResolution; i++)
                terrain.SetHeight(i, 1.0f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            EntityId mainRoad = default;
            roads.Execute(net =>
            {
                var n0 = net.AddNode(new Vec3(120, 1, 500));
                var n1 = net.AddNode(new Vec3(920, 1, 500));
                mainRoad = net.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(120, 1, 500), new Vec3(920, 1, 500)), RoadKind.Street);
            });
            var zones = new ZoneStripSystem(roads, terrain);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, budget, zones, districts) { BypassPollutionSeparation = true };
            zones.SyncWithRoadNetwork();
            var economy = new CityEconomyV2(buildings, districts, seed: 42);
            return (roads, terrain, buildings, economy, mainRoad);
        }

        private static void PlaceFullUtilities(BuildingManagerV2 buildings, float roadZ = 500f)
        {
            Assert.True(buildings.TryPlaceManual(BuildingModel.FusionPlant, new Vec2(180, roadZ - 16), 0, 1, out _));
            // Water pump and sewage need shore in normal maps; on flat inland test maps, restore them directly on the road network.
            var access = buildings.FindNearbyRoadAccess(new Vec2(230, roadZ - 14), 32);
            Assert.True(access.IsValid);
            var pumpCenter = new Vec2(230, roadZ - 20);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(9001, 1),
                Type = CellType.CivicService,
                Model = BuildingModel.LargeWaterPump,
                Level = 1,
                Width = 8,
                Depth = 8,
                Height = 4,
                Position = new Vec3(pumpCenter.X, 0, pumpCenter.Z),
                Footprint = Obb2D.FromAngle(pumpCenter, 4, 4, 0),
                Access = access
            });
            var sewCenter = new Vec2(250, roadZ - 20);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(9002, 1),
                Type = CellType.CivicService,
                Model = BuildingModel.WastewaterWorks,
                Level = 1,
                Width = 8,
                Depth = 8,
                Height = 4,
                Position = new Vec3(sewCenter.X, 0, sewCenter.Z),
                Footprint = Obb2D.FromAngle(sewCenter, 4, 4, 0),
                Access = buildings.FindNearbyRoadAccess(new Vec2(250, roadZ - 14), 32)
            });
        }

        [Fact]
        public void InPlaceUpgrades_SupportedSmallBuildings_ImpactUndoRedoAndSaveLoad()
        {
            BuildingModel[] smallModels =
            {
                BuildingModel.TubeHouse, BuildingModel.VnRuralHome, BuildingModel.VnTownhouseRow,
                BuildingModel.VnMiniApartment, BuildingModel.VnVillaCompound,
                BuildingModel.VnWholesaleMarket, BuildingModel.VnSupermarket, BuildingModel.VnShophouseRow
            };
            foreach (var m in smallModels)
                Assert.True(BuildingManagerV2.SupportsInPlaceUpgrades(m), $"{m} should support in-place upgrades");

            Assert.False(BuildingManagerV2.SupportsInPlaceUpgrades(BuildingModel.VnMegaMall));
            Assert.False(BuildingManagerV2.SupportsInPlaceUpgrades(BuildingModel.VnIndustrialComplex));

            var (_, _, buildings, economy, _) = CreateFlatCity();
            PlaceFullUtilities(buildings);

            Assert.True(buildings.TryPlaceManual(BuildingModel.VnMiniApartment, new Vec2(520, 482), 0, 1, out var home));
            buildings.GetSimulationRef(home.BuildingId).ResidentCount = 50;
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnSupermarket, new Vec2(420, 520), 0, 1, out var marketCmd));
            var marketId = marketCmd.BuildingId;
            Assert.True(buildings.TryGet(marketId, out var before));
            float origW = before.Width, origD = before.Depth;

            economy.Tick();
            int powerBefore = UtilityCatalog.PowerDemandKw(UtilitiesV2.Facts(before), 12);
            int taxBefore = economy.Budget.CommercialTax;
            int parkingBefore = VietnamCommercialLayout.EffectiveParkingBayCount(before);

            // 1. Apply SolarRoof -> reduces power by ~35%, keeps footprint unchanged, supports Undo/Redo
            int solarCost = BuildingManagerV2.InPlaceUpgradeCost(BuildingModel.VnSupermarket, BuildingUpgradeFlags.SolarRoof);
            int moneyBeforeSolar = economy.Money;
            Assert.True(economy.TryApplyInPlaceUpgrade(marketId, BuildingUpgradeFlags.SolarRoof, solarCost, out var undoSolar, out var redoSolar));
            Assert.Equal(moneyBeforeSolar - solarCost, economy.Money);
            Assert.False(economy.TryApplyInPlaceUpgrade(marketId, BuildingUpgradeFlags.SolarRoof, solarCost, out _));

            Assert.True(buildings.TryGet(marketId, out var afterSolar));
            Assert.Equal(origW, afterSolar.Width);
            Assert.Equal(origD, afterSolar.Depth);
            int powerAfterSolar = UtilityCatalog.PowerDemandKw(UtilitiesV2.Facts(afterSolar), 12);
            Assert.True(powerAfterSolar < powerBefore * 0.70f && powerAfterSolar > powerBefore * 0.60f,
                $"Expected 30-40% power reduction: before={powerBefore}, after={powerAfterSolar}");

            // Undo & Redo SolarRoof
            Assert.True(undoSolar());
            Assert.Equal(moneyBeforeSolar, economy.Money);
            Assert.True(buildings.TryGet(marketId, out var undoneSolar));
            Assert.Equal(BuildingUpgradeFlags.None, undoneSolar.UpgradeFlags);
            Assert.True(redoSolar());
            Assert.True(buildings.TryGet(marketId, out var redoneSolar));
            Assert.True((redoneSolar.UpgradeFlags & BuildingUpgradeFlags.SolarRoof) != 0);

            // 2. Apply ParkingOrDockBoost -> +50% parking bays
            int parkCost = BuildingManagerV2.InPlaceUpgradeCost(BuildingModel.VnSupermarket, BuildingUpgradeFlags.ParkingOrDockBoost);
            Assert.True(economy.TryApplyInPlaceUpgrade(marketId, BuildingUpgradeFlags.ParkingOrDockBoost, parkCost, out _));
            Assert.True(buildings.TryGet(marketId, out var afterPark));
            int parkingAfter = VietnamCommercialLayout.EffectiveParkingBayCount(afterPark);
            Assert.Equal(parkingBefore + (parkingBefore + 1) / 2, parkingAfter);

            // 3. Apply EfficiencyOrGlow -> +20% tax & +land value
            float landBefore = economy.Fields.SampleLandValue(afterPark.Footprint.Center);
            int glowCost = BuildingManagerV2.InPlaceUpgradeCost(BuildingModel.VnSupermarket, BuildingUpgradeFlags.EfficiencyOrGlow);
            Assert.True(economy.TryApplyInPlaceUpgrade(marketId, BuildingUpgradeFlags.EfficiencyOrGlow, glowCost, out _));
            economy.Tick();
            int taxAfter = economy.Budget.CommercialTax;
            float landAfter = economy.Fields.SampleLandValue(afterPark.Footprint.Center);
            Assert.True(taxAfter > taxBefore, $"Expected higher commercial tax: before={taxBefore}, after={taxAfter}");
            Assert.True(landAfter > landBefore, $"Expected higher land value: before={landBefore}, after={landAfter}");

            // 4. Save / Load round-trip preserves UpgradeFlags
            var snap = CitySnapshotV2.Capture(economy, new MapSpec(MapStyle.RiverDelta, 1));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snap, out var restored));
            Assert.True(restored.Buildings.TryGet(marketId, out var loaded));
            Assert.Equal(
                BuildingUpgradeFlags.SolarRoof | BuildingUpgradeFlags.ParkingOrDockBoost | BuildingUpgradeFlags.EfficiencyOrGlow,
                loaded.UpgradeFlags);
        }

        [Fact]
        public void CampusCatalog_RegistersAll15LargeBuildingsWithValidSlots()
        {
            BuildingModel[] largeModels =
            {
                // 6 KCN
                BuildingModel.VnMechanicalPlant, BuildingModel.VnGarmentFactory, BuildingModel.VnLogisticsCenter,
                BuildingModel.VnFoodFactory, BuildingModel.VnElectronicsPlant, BuildingModel.VnIndustrialComplex,
                // 3 Commercial
                BuildingModel.VnShoppingPlaza, BuildingModel.VnMegaMall, BuildingModel.VnGradeATower,
                // 4 Residential
                BuildingModel.VnSocialHousing, BuildingModel.VnMidriseCondo, BuildingModel.VnLuxuryCondo, BuildingModel.VnMegaUrban,
                // 2 Marine ports
                BuildingModel.FerryTerminal, BuildingModel.Marina
            };

            foreach (var model in largeModels)
            {
                Assert.True(CampusCatalog.TryLayout(model, out var layout), $"{model} must be registered in CampusCatalog");
                Assert.True(layout.Slots.Length >= 2, $"{model} should have at least 2 campus expansion slots");
                foreach (var slot in layout.Slots)
                {
                    Assert.InRange(slot.WidthM, 24, 32);
                    Assert.InRange(slot.DepthM, 20, 24);
                    Assert.True(CampusCatalog.ExtensionCost(slot.Kind, model) > 0);
                }
            }
        }

        [Fact]
        public void LargeBuildingExtensions_IndustrialCommercialResidential_EffectsUndoRedoAndSaveLoad()
        {
            var (_, _, buildings, economy, _) = CreateFlatCity();
            PlaceFullUtilities(buildings);

            Assert.True(buildings.TryPlaceManual(BuildingModel.VnMidriseCondo, new Vec2(850, 482), 0, 1, out var workforce));
            buildings.GetSimulationRef(workforce.BuildingId).ResidentCount = 215;

            // 1. Industrial: VnMechanicalPlant + FactoryAnnex (+30% job capacity) + EcoTreatmentWing (-40% pollution)
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnMechanicalPlant, new Vec2(360, 516), 0, 1, out var plantCmd));
            var plantId = plantCmd.BuildingId;
            economy.Tick();
            int indTaxBase = economy.Budget.IndustrialTax;
            Assert.True(buildings.TryGet(plantId, out var plant));
            float airBase = economy.Fields.SampleAirPollution(plant.Footprint.Center);

            Assert.True(buildings.TryAttachExtension(plantId, "T", BuildingExtensionKind.FactoryAnnex, out var annexCmd));
            Assert.Equal(1, buildings.CountExtensions(plantId, BuildingExtensionKind.FactoryAnnex));
            economy.Tick();
            int indTaxBoosted = economy.Budget.IndustrialTax;
            Assert.True(indTaxBoosted > indTaxBase, $"FactoryAnnex should raise industrial tax: {indTaxBase} -> {indTaxBoosted}");

            // Undo & Redo extension
            Assert.True(annexCmd.Undo());
            Assert.Equal(0, buildings.CountExtensions(plantId, BuildingExtensionKind.FactoryAnnex));
            Assert.True(annexCmd.Redo());
            Assert.Equal(1, buildings.CountExtensions(plantId, BuildingExtensionKind.FactoryAnnex));

            Assert.True(buildings.TryAttachExtension(plantId, "S", BuildingExtensionKind.EcoTreatmentWing, out _));
            economy.Tick();
            float airAfterEco = economy.Fields.SampleAirPollution(plant.Footprint.Center);
            Assert.True(airAfterEco < airBase * 0.72f, $"EcoTreatmentWing should reduce air pollution by ~40%: {airBase} -> {airAfterEco}");

            // 2. Commercial: VnShoppingPlaza + RetailAnnex (+25% job capacity & +land value)
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnShoppingPlaza, new Vec2(560, 516), 0, 1, out var plazaCmd));
            var plazaId = plazaCmd.BuildingId;
            economy.Tick();
            int comTaxBase = economy.Budget.CommercialTax;
            Assert.True(buildings.TryGet(plazaId, out var plaza));
            float plazaLandBase = economy.Fields.SampleLandValue(plaza.Footprint.Center);

            Assert.True(buildings.TryAttachExtension(plazaId, "P", BuildingExtensionKind.RetailAnnex, out _));
            economy.Tick();
            int comTaxAfter = economy.Budget.CommercialTax;
            float plazaLandAfter = economy.Fields.SampleLandValue(plaza.Footprint.Center);
            Assert.True(comTaxAfter > comTaxBase, $"RetailAnnex should raise commercial tax: {comTaxBase} -> {comTaxAfter}");
            Assert.True(plazaLandAfter > plazaLandBase, $"RetailAnnex should raise land value: {plazaLandBase} -> {plazaLandAfter}");

            // 3. Residential: VnSocialHousing + ResidentialTowerAnnex (+35% cap) + CommunityAmenityWing (Education + Health!)
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnSocialHousing, new Vec2(760, 516), 0, 1, out var resCmd));
            var resId = resCmd.BuildingId;
            economy.Tick();
            Assert.True(buildings.TryGet(resId, out var resBefore));
            int baseCap = HousingRules.Capacity(UtilitiesV2.Facts(resBefore));
            Assert.Equal(CoverageV2.None, resBefore.Coverage & (CoverageV2.Education | CoverageV2.Health));

            Assert.True(buildings.TryAttachExtension(resId, "T", BuildingExtensionKind.ResidentialTowerAnnex, out _));
            Assert.True(buildings.TryAttachExtension(resId, "P", BuildingExtensionKind.CommunityAmenityWing, out _));
            for (int i = 0; i < 40; i++) economy.Tick();

            Assert.True(buildings.TryGet(resId, out var resAfter));
            Assert.True(resAfter.HasUnservedPupils(economy.UnlockPopulation));
            Assert.Equal(CoverageV2.None, resAfter.Coverage & CoverageV2.Education);
            // The wing provides school access before unlock, but cannot substitute for a pupil's seat.
            economy.Services.Refresh(buildings, unlockPopulation: 0);
            Assert.True((buildings.GetSimulationRef(resId).Coverage & CoverageV2.Education) != 0);
            economy.Services.Refresh(buildings, unlockPopulation: economy.UnlockPopulation);
            Assert.True((resAfter.Coverage & CoverageV2.Health) != 0, "CommunityAmenityWing must grant Health coverage");
            Assert.True(resAfter.ResidentCount > baseCap,
                $"ResidentialTowerAnnex (+35%) should allow population above base cap {baseCap}, got {resAfter.ResidentCount}");

            // 4. Save / Load round-trip preserves all extensions and O(1) counts
            var snap = CitySnapshotV2.Capture(economy, new MapSpec(MapStyle.RiverDelta, 1));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snap, out var restored));
            Assert.Equal(1, restored.Buildings.CountExtensions(plantId, BuildingExtensionKind.FactoryAnnex));
            Assert.Equal(1, restored.Buildings.CountExtensions(plantId, BuildingExtensionKind.EcoTreatmentWing));
            Assert.Equal(1, restored.Buildings.CountExtensions(plazaId, BuildingExtensionKind.RetailAnnex));
            Assert.Equal(1, restored.Buildings.CountExtensions(resId, BuildingExtensionKind.ResidentialTowerAnnex));
            Assert.Equal(1, restored.Buildings.CountExtensions(resId, BuildingExtensionKind.CommunityAmenityWing));
        }

        [Fact]
        public void ZonedBuildings_VnRuralHomeTubeHouseCommercial_AutoLevelUpToLevel2And3()
        {
            // Fund the oversize utilities and civic services for the full upgrade timeline.
            var (roads, _, buildings, economy, mainRoad) = CreateFlatCity(budget: 5_000_000);
            PlaceFullUtilities(buildings);

            // Keep the original land-value layout using gardens from a legacy city.
            RestoreLegacyGarden(422, 518);
            RestoreLegacyGarden(492, 518);
            RestoreLegacyGarden(422, 482);
            RestoreLegacyGarden(486, 482);
            Assert.True(buildings.TryPlaceManual(BuildingModel.University, new Vec2(352, 482), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.ProvincialHospital, new Vec2(550, 482), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.ProvincialPolice, new Vec2(360, 518), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.ProvincialFireStation, new Vec2(550, 518), 0, 1, out _));

            // Add employment outside the test neighborhoods to sustain demand through the second upgrade.
            for (int x = 660; x <= 840; x += 30)
                Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(x, 510), 0, 1, out _));

            // Paint only the exact slots for our 3 test parcels so uncontrolled sprawl does not exhaust utilities/jobs
            var zones = buildings.Zones;
            for (ushort col = 80; col < 84; col++)
                for (byte row = 0; row < 4; row++)
                    Assert.True(zones.TryGetSlot(mainRoad, -1, col, row, out var sl) &&
                        zones.TryAssignZone(sl.Id, ZoneCategory.Residential, ZoneDensity.Low));
            for (byte row = 0; row < 4; row++)
                Assert.True(zones.TryGetSlot(mainRoad, -1, 88, row, out var sl) &&
                    zones.TryAssignZone(sl.Id, ZoneCategory.Residential, ZoneDensity.Medium));
            for (ushort col = 80; col < 84; col++)
                for (byte row = 0; row < 4; row++)
                    Assert.True(zones.TryGetSlot(mainRoad, 1, col, row, out var sl) &&
                        zones.TryAssignZone(sl.Id, ZoneCategory.Commercial, ZoneDensity.Medium));

            // Place VnRuralHome, TubeHouse on +Z (side -1), and Commercial zoned building on -Z (side 1) around x = 440..520
            Assert.True(buildings.TryPlaceOnParcel(mainRoad, -1, 80, 4, 4, BuildingModel.VnRuralHome, out var ruralCmd));
            Assert.True(buildings.TryPlaceOnParcel(mainRoad, -1, 88, 1, 4, BuildingModel.TubeHouse, out var tubeCmd));
            Assert.True(buildings.TryPlaceOnParcel(mainRoad, 1, 80, 4, 4, BuildingModel.Default, out var comCmd));

            var ruralId = ruralCmd.BuildingId;
            var tubeId = tubeCmd.BuildingId;
            var comId = comCmd.BuildingId;

            Assert.True(buildings.TryGet(ruralId, out var r0));
            Assert.True(buildings.TryGet(tubeId, out var t0));
            Assert.True(buildings.TryGet(comId, out var c0));
            Assert.Equal(1, r0.Level);
            Assert.Equal(1, t0.Level);
            Assert.Equal(1, c0.Level);

            bool ruralHitL2 = false, tubeHitL2 = false, comHitL2 = false;
            for (int tick = 0; tick < 4 * GameClock.TicksPerDay; tick++)
            {
                economy.Tick();
                buildings.TryGet(ruralId, out var r);
                buildings.TryGet(tubeId, out var t);
                buildings.TryGet(comId, out var c);
                if (r.Level == 2) ruralHitL2 = true;
                if (t.Level == 2) tubeHitL2 = true;
                if (c.Level == 2) comHitL2 = true;
                if (r.Level >= 3 && t.Level >= 3 && c.Level >= 3) break;
            }

            Assert.True(buildings.TryGet(ruralId, out var rFinal));
            Assert.True(buildings.TryGet(tubeId, out var tFinal));
            Assert.True(buildings.TryGet(comId, out var cFinal));

            Assert.False(economy.IsBankrupt);
            Assert.True(ruralHitL2, $"VnRuralHome should progress through Level 2 (final={rFinal.Level}, powered={rFinal.Powered}, watered={rFinal.Watered}, sewered={rFinal.Sewered}, dirty={rFinal.DirtyWater}, happy={economy.Happiness}, demand={economy.ResidentialDemand}, occupied={rFinal.ResidentCount}, lv={economy.Fields.SampleLandValue(rFinal.Footprint.Center)})");
            Assert.True(tubeHitL2, $"Tube house level={tFinal.Level}, happy={economy.HomeHappiness(tFinal)}, demand={economy.ResidentialDemand}, occupied={tFinal.ResidentCount}, access={tFinal.Access.IsValid}, powered={tFinal.Powered}, watered={tFinal.Watered}, sewered={tFinal.Sewered}, dirty={tFinal.DirtyWater}, headroom={economy.Utilities.HasResidentialHeadroom(tFinal, upgrade: true)}");
            Assert.True(comHitL2, $"Commercial zoned building should progress through Level 2 (final={cFinal.Level}, happy={economy.Happiness}, lv={economy.Fields.SampleLandValue(cFinal.Footprint.Center)})");
            Assert.True(rFinal.Level == 3, $"Expected level 3, got {rFinal.Level}; demand={economy.ResidentialDemand}, occupied={rFinal.ResidentCount}, happy={economy.HomeHappiness(rFinal)}");
            Assert.Equal(3, tFinal.Level);
            Assert.Equal(3, cFinal.Level);
            Assert.True(rFinal.Height > r0.Height);
            Assert.True(tFinal.Height > t0.Height);
            Assert.True(cFinal.Height > c0.Height);

            void RestoreLegacyGarden(float x, float z)
            {
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = buildings.NextBuildingId, Type = CellType.CivicService, Model = BuildingModel.BotanicalGarden,
                    Level = 1, Width = 4, Depth = 4, Height = 1.5f, RuleLotWidth = 1, RuleLotDepth = 1,
                    Position = new Vec3(x, 1, z), Footprint = Obb2D.FromAngle(new Vec2(x, z), 2, 2, 0)
                });
            }
        }

        [Fact]
        public void MarinePortExtensions_FerryStagingLotAndMarinaPierWing_BoostCoastalLandValue()
        {
            // Flat coastal strip: z <= 500 is land (height 2m), z > 500 is water (height -4m)
            var terrain = new ContinuousHeightmap(257, 8);
            var edits = new List<HeightEdit>();
            for (int vx = 0; vx < terrain.VertexResolution; vx++)
                for (int vz = 0; vz < terrain.VertexResolution; vz++)
                {
                    float z = vz * terrain.VertexSpacing;
                    terrain.SetHeight(vx * terrain.VertexResolution + vz, z <= 500f ? 2.0f : -4.0f);
                }

            var roads = new RoadNetworkV2(terrain.WorldSize);
            roads.Execute(net =>
            {
                var n0 = net.AddNode(new Vec3(160, 2, 460));
                var n1 = net.AddNode(new Vec3(760, 2, 460));
                net.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(160, 2, 460), new Vec3(760, 2, 460)), RoadKind.Street);
            });
            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            var economy = new CityEconomyV2(buildings);

            // Restore FerryTerminal & Marina along the shoreline (yaw = 0 -> +Z is seaward? Wait: outward = Axis.PerpRight = (0,-1) for yaw=0, so yaw=PI faces +Z seaward)
            var ferryCenter = new Vec2(320, 494);
            var ferryId = new EntityId(101, 1);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = ferryId,
                Type = CellType.CivicService,
                Model = BuildingModel.FerryTerminal,
                Level = 1,
                Width = 64,
                Depth = 40,
                Height = 7.5f,
                YawRadians = MathF.PI,
                Position = new Vec3(ferryCenter.X, 2f, ferryCenter.Z),
                Footprint = Obb2D.FromAngle(ferryCenter, 32, 20, -MathF.PI),
                Access = buildings.FindNearbyRoadAccess(new Vec2(320, 465), 32)
            });

            var marinaCenter = new Vec2(560, 494);
            var marinaId = new EntityId(102, 1);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = marinaId,
                Type = CellType.CivicService,
                Model = BuildingModel.Marina,
                Level = 1,
                Width = 64,
                Depth = 48,
                Height = 6.8f,
                YawRadians = MathF.PI,
                Position = new Vec3(marinaCenter.X, 2f, marinaCenter.Z),
                Footprint = Obb2D.FromAngle(marinaCenter, 32, 24, -MathF.PI),
                Access = buildings.FindNearbyRoadAccess(new Vec2(560, 465), 32)
            });

            economy.Tick();
            float ferryLandBefore = economy.Fields.SampleLandValue(new Vec2(320, 470));
            float marinaLandBefore = economy.Fields.SampleLandValue(new Vec2(560, 470));

            Assert.True(buildings.TryAttachExtension(ferryId, "T", BuildingExtensionKind.FerryStagingLot, out _));
            Assert.True(buildings.TryAttachExtension(marinaId, "P", BuildingExtensionKind.MarinaPierWing, out _));
            Assert.Equal(1, buildings.CountExtensions(ferryId, BuildingExtensionKind.FerryStagingLot));
            Assert.Equal(1, buildings.CountExtensions(marinaId, BuildingExtensionKind.MarinaPierWing));

            economy.Tick();
            float ferryLandAfter = economy.Fields.SampleLandValue(new Vec2(320, 470));
            float marinaLandAfter = economy.Fields.SampleLandValue(new Vec2(560, 470));
            Assert.True(ferryLandAfter > ferryLandBefore, $"FerryStagingLot should boost coastal land value: {ferryLandBefore} -> {ferryLandAfter}");
            Assert.True(marinaLandAfter > marinaLandBefore, $"MarinaPierWing should boost coastal land value: {marinaLandBefore} -> {marinaLandAfter}");
        }

        [Fact]
        public void HasRemainingInPlaceUpgrades_FalseWhenAllFlagsInstalled()
        {
            const BuildingModel model = BuildingModel.VnSupermarket;
            Assert.True(BuildingManagerV2.HasRemainingInPlaceUpgrades(model, BuildingUpgradeFlags.None));
            Assert.True(BuildingManagerV2.HasRemainingInPlaceUpgrades(model, BuildingUpgradeFlags.SolarRoof));
            Assert.True(BuildingManagerV2.HasRemainingInPlaceUpgrades(model,
                BuildingUpgradeFlags.SolarRoof | BuildingUpgradeFlags.ParkingOrDockBoost));
            Assert.False(BuildingManagerV2.HasRemainingInPlaceUpgrades(model, BuildingManagerV2.AllInPlaceUpgrades));
            Assert.False(BuildingManagerV2.HasRemainingInPlaceUpgrades(BuildingModel.VnMegaMall, BuildingUpgradeFlags.None));
        }

        [Fact]
        public void HasRemainingCampusUpgrades_HidesOccupiedSlotsRoofAndUtilityModule()
        {
            var (_, _, buildings, _, _) = CreateFlatCity();

            // 1. Small service with RoofUpgrade only (Clinic -> ExtraVehicle)
            Assert.True(buildings.TryPlaceManual(BuildingModel.Clinic, new Vec2(320, 520), 0, 1, out var clinicCmd));
            Assert.True(buildings.TryGet(clinicCmd.BuildingId, out var clinic));
            Assert.True(buildings.HasRemainingCampusUpgrades(clinic));
            Assert.True(buildings.TryUpgradeRoof(clinic.Id, out _, out _));
            Assert.True(buildings.TryGet(clinicCmd.BuildingId, out clinic));
            Assert.False(buildings.HasRemainingCampusUpgrades(clinic));

            // 2. Water works with PumpModule slot (LargeWaterPump -> HasUtilityModule)
            var access = buildings.FindNearbyRoadAccess(new Vec2(230, 486), 32);
            var pumpCenter = new Vec2(230, 480);
            var pumpId = new EntityId(9101, 1);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = pumpId,
                Type = CellType.CivicService,
                Model = BuildingModel.LargeWaterPump,
                Level = 1,
                Width = 8,
                Depth = 8,
                Height = 4,
                Position = new Vec3(pumpCenter.X, 1, pumpCenter.Z),
                Footprint = Obb2D.FromAngle(pumpCenter, 4, 4, 0),
                Access = access
            });
            Assert.True(buildings.TryGet(pumpId, out var pump));
            Assert.False(buildings.IsSlotOccupied(pumpId, "P"));
            Assert.True(buildings.HasRemainingCampusUpgrades(pump));

            Assert.True(buildings.TryAttachExtension(pumpId, "P", BuildingExtensionKind.PumpModule, out _));
            Assert.True(buildings.TryGet(pumpId, out pump));
            Assert.True(pump.HasUtilityModule);
            Assert.True(buildings.IsSlotOccupied(pumpId, "P"));
            Assert.False(buildings.HasRemainingCampusUpgrades(pump));
        }
    }
}
