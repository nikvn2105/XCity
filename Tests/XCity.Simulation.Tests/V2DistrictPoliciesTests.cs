using System;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2DistrictPoliciesTests
    {
        private static Vec2[] Rect(float minX, float minZ, float maxX, float maxZ) => new[]
        {
            new Vec2(minX, minZ),
            new Vec2(maxX, minZ),
            new Vec2(maxX, maxZ),
            new Vec2(minX, maxZ)
        };

        [Fact]
        public void GetPolicyFlagsAtAndTryGetDistrictAtReturnExpectedFlagsWithZeroAllocations()
        {
            var manager = new DistrictManagerV2(512f);
            Assert.False(manager.HasDistricts);
            Assert.Equal(DistrictPolicyFlags.None, manager.GetPolicyFlagsAt(new Vec2(100, 100)));
            Assert.False(manager.TryGetDistrictAt(new Vec2(100, 100), out _));

            var expected = DistrictPolicyFlags.BanHeavyTrucks | DistrictPolicyFlags.GreenConservation | DistrictPolicyFlags.HighRiseBan;
            var id = manager.CreateDistrict("Quận Xanh", 2, Rect(40, 40, 200, 200), (uint)expected);
            Assert.True(id.IsValid);
            Assert.True(manager.HasDistricts);

            var inside = new Vec2(120, 120);
            var outside = new Vec2(320, 320);

            Assert.Equal(expected, manager.GetPolicyFlagsAt(inside));
            Assert.Equal(DistrictPolicyFlags.None, manager.GetPolicyFlagsAt(outside));
            Assert.True(manager.TryGetDistrictAt(inside, out var district));
            Assert.Equal(id, district.Id);
            Assert.Equal("Quận Xanh", district.Name);
            Assert.Equal((uint)expected, district.PolicyFlags);
            Assert.Null(district.Vertices);
            Assert.False(manager.TryGetDistrictAt(outside, out _));

            // Warm up then assert strictly 0 bytes allocated across 2,000 hot lookups
            for (int i = 0; i < 64; i++)
            {
                manager.GetPolicyFlagsAt(inside);
                manager.GetPolicyFlagsAt(outside);
                manager.TryGetDistrictAt(inside, out _);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            DistrictPolicyFlags seen = DistrictPolicyFlags.None;
            for (int i = 0; i < 2000; i++)
            {
                seen |= manager.GetPolicyFlagsAt(inside);
                seen |= manager.GetPolicyFlagsAt(outside);
                manager.TryGetDistrictAt(inside, out _);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(expected, seen);
            Assert.Equal(0L, allocated);
        }

        [Fact]
        public void GreenConservationReducesPowerAndWaterDemandInsideDistrictOnly()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var districts = new DistrictManagerV2(512);

            // District covers only the western half (x in [40, 180])
            var dId = districts.CreateDistrict("Quận Sinh Thái", 3, Rect(40, 40, 180, 220));
            var a = new Vec3(50, 0, 120);
            var b = new Vec3(360, 0, 120);
            var road = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Avenue);
            var buildings = new BuildingManagerV2(roads, terrain, 500000, districts: districts);

            RoadAccessPoint Access(float x) => new RoadAccessPoint
            {
                EdgeId = road, Distance = x - 50, Side = 1,
                RoadPoint = new Vec3(x, 0, 120), OutwardNormal = new Vec3(0, 0, 1)
            };

            // Identical residential apartment + high-demand commercial plaza inside district (x=100/130) and outside (x=280/310)
            var insideId = new EntityId(1, 1);
            var outsideId = new EntityId(2, 1);
            var insidePlazaId = new EntityId(3, 1);
            var outsidePlazaId = new EntityId(4, 1);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = insideId, Type = CellType.Residential, Model = BuildingModel.Apartment, Level = 2,
                Height = 10, Width = 12, Depth = 12, Position = new Vec3(100, 0, 132), ResidentCount = 40,
                Footprint = Obb2D.FromAngle(new Vec2(100, 132), 6, 6, 0), Access = Access(100),
                Powered = true, Watered = true, Sewered = true, NetworkId = 1
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = outsideId, Type = CellType.Residential, Model = BuildingModel.Apartment, Level = 2,
                Height = 10, Width = 12, Depth = 12, Position = new Vec3(280, 0, 132), ResidentCount = 40,
                Footprint = Obb2D.FromAngle(new Vec2(280, 132), 6, 6, 0), Access = Access(280),
                Powered = true, Watered = true, Sewered = true, NetworkId = 1
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = insidePlazaId, Type = CellType.Commercial, Model = BuildingModel.VnShoppingPlaza, Level = 2,
                Height = 16, Width = 16, Depth = 16, Position = new Vec3(130, 0, 132),
                Footprint = Obb2D.FromAngle(new Vec2(130, 132), 8, 8, 0), Access = Access(130),
                Powered = true, Watered = true, Sewered = true, NetworkId = 1
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = outsidePlazaId, Type = CellType.Commercial, Model = BuildingModel.VnShoppingPlaza, Level = 2,
                Height = 16, Width = 16, Depth = 16, Position = new Vec3(310, 0, 132),
                Footprint = Obb2D.FromAngle(new Vec2(310, 132), 8, 8, 0), Access = Access(310),
                Powered = true, Watered = true, Sewered = true, NetworkId = 1
            });
            // Utility plants outside district
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(10, 1), Type = CellType.PowerPlant, Model = BuildingModel.WindPlant, Level = 1,
                Height = 12, Width = 8, Depth = 8, Position = new Vec3(340, 0, 132),
                Footprint = Obb2D.FromAngle(new Vec2(340, 132), 4, 4, 0), Access = Access(340), NetworkId = 1
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(11, 1), Type = CellType.CivicService, Model = BuildingModel.WaterPump, Level = 1,
                Height = 10, Width = 8, Depth = 8, Position = new Vec3(350, 0, 132),
                Footprint = Obb2D.FromAngle(new Vec2(350, 132), 4, 4, 0), Access = Access(350), NetworkId = 1
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(12, 1), Type = CellType.CivicService, Model = BuildingModel.SewagePlant, Level = 1,
                Height = 8, Width = 8, Depth = 8, Position = new Vec3(355, 0, 132),
                Footprint = Obb2D.FromAngle(new Vec2(355, 132), 4, 4, 0), Access = Access(355), NetworkId = 1
            });

            var economy = new CityEconomyV2(buildings, districts);
            economy.StepTick();
            int hour = economy.Hour;
            long basePower = economy.Utilities.PowerDemandKw;
            long baseWater = economy.Utilities.WaterDemandM3h;
            Assert.True(buildings.TryGet(insideId, out var insideHome));
            Assert.True(buildings.TryGet(outsideId, out var outsideHome));
            int baseInsideHappy = economy.HomeHappiness(insideHome);
            int baseOutsideHappy = economy.HomeHappiness(outsideHome);
            float baseInsideLand = economy.EffectiveLandValue(new Vec2(100, 132));
            float baseOutsideLand = economy.EffectiveLandValue(new Vec2(280, 132));

            Assert.True(buildings.TryGet(insidePlazaId, out var insidePlaza));
            int homePower = UtilityCatalog.PowerDemandKw(UtilitiesV2.Facts(insideHome), hour);
            int homeWater = UtilityCatalog.WaterDemandM3h(UtilitiesV2.Facts(insideHome), hour);
            int plazaPower = UtilityCatalog.PowerDemandKw(UtilitiesV2.Facts(insidePlaza), hour);
            int plazaWater = UtilityCatalog.WaterDemandM3h(UtilitiesV2.Facts(insidePlaza), hour);
            Assert.True(plazaPower > 0 && plazaWater > 0);

            // Enable GreenConservation on the district
            Assert.True(districts.UpdateMetadata(dId, "Quận Sinh Thái", 3, (uint)DistrictPolicyFlags.GreenConservation));
            economy.StepTick();

            // Verify inside buildings dropped by 15% while outside buildings are untouched
            economy.Utilities.RefreshUtilities(hour);
            int expectedPowerDrop = (homePower - (homePower * 85 + 50) / 100) + (plazaPower - (plazaPower * 85 + 50) / 100);
            int expectedWaterDrop = (homeWater - (homeWater * 85 + 50) / 100) + (plazaWater - (plazaWater * 85 + 50) / 100);
            Assert.True(expectedPowerDrop > 0 && expectedWaterDrop > 0);
            Assert.Equal(basePower - expectedPowerDrop, economy.Utilities.PowerDemandKw);
            Assert.Equal(baseWater - expectedWaterDrop, economy.Utilities.WaterDemandM3h);

            // Inside gets +5 land value, +5 happiness, and policy upkeep; outside is unaffected
            Assert.Equal(Math.Min(100f, baseInsideLand + 5f), economy.EffectiveLandValue(new Vec2(100, 132)), 3);
            Assert.Equal(baseOutsideLand, economy.EffectiveLandValue(new Vec2(280, 132)), 3);
            Assert.True(economy.HomeHappiness(insideHome) >= baseInsideHappy + 5);
            Assert.Equal(baseOutsideHappy, economy.HomeHappiness(outsideHome));
            Assert.True(economy.Budget.Policies > 0);
        }

        [Fact]
        public void HighRiseBanCapsInsideBuildingsAtLevel2WhileAllowingOutsideToReachLevel3()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var districts = new DistrictManagerV2(512);

            // District covers only western side (x in [40, 180]) with HighRiseBan enabled
            var dId = districts.CreateDistrict("Phố Cổ", 1, Rect(40, 40, 180, 220), (uint)DistrictPolicyFlags.HighRiseBan);
            Assert.True(dId.IsValid);

            var a = new Vec3(50, 0, 120);
            var b = new Vec3(380, 0, 120);
            var road = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Avenue);
            var zones = new ZoneStripSystem(roads, terrain);
            zones.SyncWithRoadNetwork();
            var buildings = new BuildingManagerV2(roads, terrain, 1000000, zones: zones, districts: districts);

            RoadAccessPoint Access(float x) => new RoadAccessPoint
            {
                EdgeId = road, Distance = x - 50, Side = 1,
                RoadPoint = new Vec3(x, 0, 120), OutwardNormal = new Vec3(0, 0, 1)
            };

            // Commercial Level 2 inside HighRiseBan district vs Commercial Level 2 outside district
            var comInsideId = new EntityId(1, 1);
            var comOutsideId = new EntityId(2, 1);
            var fakeParcel = new EntityId(99, 1);

            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = comInsideId, Type = CellType.Commercial, Model = BuildingModel.Office, Level = 2,
                Density = Density.High, OwnerParcel = fakeParcel,
                Height = 10, Width = 12, Depth = 12, Position = new Vec3(100, 0, 132),
                Footprint = Obb2D.FromAngle(new Vec2(100, 132), 6, 6, 0), Access = Access(100),
                Coverage = CoverageV2.Park | CoverageV2.Health | CoverageV2.Education | CoverageV2.Police | CoverageV2.Fire,
                Powered = true, Watered = true, Sewered = true, NetworkId = 1
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = comOutsideId, Type = CellType.Commercial, Model = BuildingModel.Office, Level = 2,
                Density = Density.High, OwnerParcel = fakeParcel,
                Height = 10, Width = 12, Depth = 12, Position = new Vec3(260, 0, 132),
                Footprint = Obb2D.FromAngle(new Vec2(260, 132), 6, 6, 0), Access = Access(260),
                Coverage = CoverageV2.Park | CoverageV2.Health | CoverageV2.Education | CoverageV2.Police | CoverageV2.Fire,
                Powered = true, Watered = true, Sewered = true, NetworkId = 1
            });

            // Parks near both buildings so land value >= 62 (required for Level 2 -> 3 upgrade)
            for (int i = 0; i < 3; i++)
            {
                float pxIn = 92 + i * 8;
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = new EntityId(20 + i, 1), Type = CellType.CivicService, Model = BuildingModel.SmallPark, Level = 1,
                    Height = 2, Width = 8, Depth = 8, Position = new Vec3(pxIn, 0, 108),
                    Footprint = Obb2D.FromAngle(new Vec2(pxIn, 108), 4, 4, 0), Access = Access(pxIn), NetworkId = 1
                });
                float pxOut = 252 + i * 8;
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = new EntityId(30 + i, 1), Type = CellType.CivicService, Model = BuildingModel.SmallPark, Level = 1,
                    Height = 2, Width = 8, Depth = 8, Position = new Vec3(pxOut, 0, 108),
                    Footprint = Obb2D.FromAngle(new Vec2(pxOut, 108), 4, 4, 0), Access = Access(pxOut), NetworkId = 1
                });
            }

            // Utilities so all buildings stay powered/watered/sewered
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(40, 1), Type = CellType.PowerPlant, Model = BuildingModel.WindPlant, Level = 1,
                Height = 12, Width = 8, Depth = 8, Position = new Vec3(340, 0, 132),
                Footprint = Obb2D.FromAngle(new Vec2(340, 132), 4, 4, 0), Access = Access(340), NetworkId = 1
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(41, 1), Type = CellType.CivicService, Model = BuildingModel.WaterPump, Level = 1,
                Height = 10, Width = 8, Depth = 8, Position = new Vec3(350, 0, 132),
                Footprint = Obb2D.FromAngle(new Vec2(350, 132), 4, 4, 0), Access = Access(350), NetworkId = 1
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(42, 1), Type = CellType.CivicService, Model = BuildingModel.SewagePlant, Level = 1,
                Height = 8, Width = 8, Depth = 8, Position = new Vec3(360, 0, 132),
                Footprint = Obb2D.FromAngle(new Vec2(360, 132), 4, 4, 0), Access = Access(360), NetworkId = 1
            });

            var economy = new CityEconomyV2(buildings, districts, seed: 4242);
            // Step enough ticks for multiple GrowthInterval passes (every 6 ticks, 12% per growth -> ~30 growth passes)
            for (int t = 0; t < 240; t++) economy.StepTick();

            Assert.True(buildings.TryGet(comInsideId, out var insideAfter));
            Assert.True(buildings.TryGet(comOutsideId, out var outsideAfter));

            Assert.Equal((byte)2, insideAfter.Level);
            Assert.Equal((byte)3, outsideAfter.Level);
        }

        [Fact]
        public void SmallBusinessBoostFreeTransitAndBanHeavyTrucksApplyExpectedModifiers()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var districts = new DistrictManagerV2(512);
            var dId = districts.CreateDistrict("Quận Trung Tâm", 4, Rect(40, 40, 240, 240));

            var a = new Vec3(60, 0, 120);
            var b = new Vec3(220, 0, 120);
            var road = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Avenue);
            // Nearby highway for road noise
            roads.AddEdge(roads.AddNode(new Vec3(60, 0, 95)), roads.AddNode(new Vec3(220, 0, 95)),
                CubicBezier3D.Line(new Vec3(60, 0, 95), new Vec3(220, 0, 95)), RoadKind.Highway);

            var buildings = new BuildingManagerV2(roads, terrain, 500000, districts: districts);
            RoadAccessPoint Access(float x) => new RoadAccessPoint
            {
                EdgeId = road, Distance = x - 60, Side = 1,
                RoadPoint = new Vec3(x, 0, 120), OutwardNormal = new Vec3(0, 0, 1)
            };

            var homeId = new EntityId(1, 1);
            var shopId = new EntityId(2, 1);
            var factoryId = new EntityId(3, 1);

            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = homeId, Type = CellType.Residential, Model = BuildingModel.Apartment, Level = 2,
                Height = 10, Width = 12, Depth = 12, Position = new Vec3(100, 0, 132), ResidentCount = 40,
                Footprint = Obb2D.FromAngle(new Vec2(100, 132), 6, 6, 0), Access = Access(100),
                Powered = true, Watered = true, Sewered = true, NetworkId = 1
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = shopId, Type = CellType.Commercial, Model = BuildingModel.Office, Level = 2,
                Height = 10, Width = 12, Depth = 12, Position = new Vec3(140, 0, 132),
                Footprint = Obb2D.FromAngle(new Vec2(140, 132), 6, 6, 0), Access = Access(140),
                Powered = true, Watered = true, Sewered = true, NetworkId = 1
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = factoryId, Type = CellType.Industrial, Model = BuildingModel.Factory, Level = 2,
                Height = 8, Width = 12, Depth = 12, Position = new Vec3(180, 0, 132),
                Footprint = Obb2D.FromAngle(new Vec2(180, 132), 6, 6, 0), Access = Access(180),
                Powered = true, Watered = true, Sewered = true, NetworkId = 1
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(10, 1), Type = CellType.PowerPlant, Model = BuildingModel.WindPlant, Level = 1,
                Height = 12, Width = 8, Depth = 8, Position = new Vec3(320, 0, 320),
                Footprint = Obb2D.FromAngle(new Vec2(320, 320), 4, 4, 0), Access = Access(100), NetworkId = 1
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(11, 1), Type = CellType.CivicService, Model = BuildingModel.WaterPump, Level = 1,
                Height = 10, Width = 8, Depth = 8, Position = new Vec3(340, 0, 320),
                Footprint = Obb2D.FromAngle(new Vec2(340, 320), 4, 4, 0), Access = Access(100), NetworkId = 1
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(12, 1), Type = CellType.CivicService, Model = BuildingModel.SewagePlant, Level = 1,
                Height = 8, Width = 8, Depth = 8, Position = new Vec3(360, 0, 320),
                Footprint = Obb2D.FromAngle(new Vec2(360, 320), 4, 4, 0), Access = Access(100), NetworkId = 1
            });

            var economy = new CityEconomyV2(buildings, districts);
            economy.StepTick();
            Assert.True(buildings.TryGet(homeId, out var home));
            int baseHappy = economy.HomeHappiness(home);
            int baseComTax = economy.Budget.CommercialTax;
            int baseIndTax = economy.Budget.IndustrialTax;
            float baseLand = economy.EffectiveLandValue(new Vec2(100, 132));
            Assert.Equal(0, economy.Budget.Policies);
            Assert.True(baseComTax > 0 && baseIndTax > 0);

            // 1. SmallBusinessBoost: +15% Commercial tax revenue & modest subsidy
            Assert.True(districts.UpdateMetadata(dId, "Quận Trung Tâm", 4, (uint)DistrictPolicyFlags.SmallBusinessBoost));
            economy.StepTick();
            Assert.Equal((baseComTax * 115 + 50) / 100, economy.Budget.CommercialTax);
            Assert.Equal(baseIndTax, economy.Budget.IndustrialTax);
            Assert.Equal(3, economy.Budget.Policies);

            // 2. A district without passenger service receives no bonus and pays no subsidy.
            Assert.True(districts.UpdateMetadata(dId, "Quận Trung Tâm", 4, (uint)DistrictPolicyFlags.FreePublicTransit));
            economy.StepTick();
            Assert.Equal(baseHappy, economy.HomeHappiness(home));
            Assert.Equal(0, economy.Budget.Policies);

            // 3. BanHeavyTrucks: +4 land value, higher/equal residential happiness, -8% industrial tax trade-off
            Assert.True(districts.UpdateMetadata(dId, "Quận Trung Tâm", 4, (uint)DistrictPolicyFlags.BanHeavyTrucks));
            economy.StepTick();
            Assert.Equal(Math.Min(100f, baseLand + 4f), economy.EffectiveLandValue(new Vec2(100, 132)), 3);
            Assert.True(economy.HomeHappiness(home) >= baseHappy);
            Assert.Equal((baseIndTax * 92 + 50) / 100, economy.Budget.IndustrialTax);
        }

        [Fact]
        public void CitySnapshotRoundTripPreservesAllDistrictPolicyFlagsVerbatim()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic);
            var allFlags =
                DistrictPolicyFlags.BanHeavyTrucks |
                DistrictPolicyFlags.FreePublicTransit |
                DistrictPolicyFlags.GreenConservation |
                DistrictPolicyFlags.HighRiseBan |
                DistrictPolicyFlags.SmallBusinessBoost;

            var d1 = city.Districts.CreateDistrict("Quận Hoàn Kiếm", 1, Rect(60, 60, 160, 160), (uint)allFlags);
            var d2 = city.Districts.CreateDistrict("Quận Ba Đình", 2, Rect(200, 60, 300, 160),
                (uint)(DistrictPolicyFlags.HighRiseBan | DistrictPolicyFlags.SmallBusinessBoost));
            Assert.True(d1.IsValid && d2.IsValid);

            var snapshot = CitySnapshotV2.Capture(city);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));

            Assert.Equal(allFlags, restored.Districts.GetPolicyFlagsAt(new Vec2(110, 110)));
            Assert.Equal(DistrictPolicyFlags.HighRiseBan | DistrictPolicyFlags.SmallBusinessBoost,
                restored.Districts.GetPolicyFlagsAt(new Vec2(250, 110)));
            Assert.Equal(DistrictPolicyFlags.None, restored.Districts.GetPolicyFlagsAt(new Vec2(420, 420)));

            Assert.True(restored.Districts.TryGetSnapshot(d1, out var s1));
            Assert.True(restored.Districts.TryGetSnapshot(d2, out var s2));
            Assert.Equal((uint)allFlags, s1.PolicyFlags);
            Assert.Equal((uint)(DistrictPolicyFlags.HighRiseBan | DistrictPolicyFlags.SmallBusinessBoost), s2.PolicyFlags);
        }
    }
}
