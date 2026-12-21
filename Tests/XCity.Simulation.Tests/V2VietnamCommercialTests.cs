using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2VietnamCommercialTests
    {
        private const int Budget = 1000000;
        private static readonly JsonSerializerOptions JsonFields = new JsonSerializerOptions { IncludeFields = true };

        private static ContinuousHeightmap FlatMap(int res = 129, float spacing = 4f, float height = 4f)
        {
            var map = new ContinuousHeightmap(res, spacing);
            for (int i = 0; i < res * res; i++) map.SetHeight(i, height);
            return map;
        }

        private static ContinuousHeightmap GentleHillside(int res = 129, float spacing = 4f)
        {
            var map = new ContinuousHeightmap(res, spacing);
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                    map.SetHeight(x * res + z, 2f + z * spacing * 0.015f);
            return map;
        }

        private static int[] HeightBits(ContinuousHeightmap map)
        {
            var bits = new int[map.VertexResolution * map.VertexResolution];
            for (int i = 0; i < bits.Length; i++) bits[i] = BitConverter.SingleToInt32Bits(map.Height(i));
            return bits;
        }

        public static IEnumerable<object[]> MarketLevels()
        {
            foreach (var model in new[] { BuildingModel.Market, BuildingModel.NightMarket, BuildingModel.VnWholesaleMarket })
            for (byte level = 1; level <= 3; level++)
            {
                yield return new object[] { model, level, false };
                if (model != BuildingModel.VnWholesaleMarket) yield return new object[] { model, level, true };
            }
        }

        [Theory]
        [MemberData(nameof(MarketLevels))]
        public void MarketUpgradesAndLegacySavesKeepOneStorey(BuildingModel model, byte level, bool compact)
        {
            float height = model == BuildingModel.VnWholesaleMarket ? 11.5f : 5.75f;
            var map = FlatMap();
            var roads = new RoadNetworkV2(map.WorldSize);
            var start = new Vec3(40, 4, 160);
            var end = new Vec3(470, 4, 160);
            roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, map, Budget, new ZoneStripSystem(roads, map));
            Assert.True(buildings.TryPlaceManual(model, new Vec2(256, 174), 0f, 1f, out var cmd));
            var snapshot = CitySnapshotV2.Capture(new CityEconomyV2(buildings, seed: 314), MapSpec.Classic);
            var original = Assert.Single(snapshot.Buildings);
            Assert.Equal(height, original.Height);

            var legacy = original;
            if (compact)
            {
                snapshot.BuildingScaleVersion = 0;
                legacy.Width = legacy.Depth = 4;
                var lot = legacy.Footprint.Value;
                legacy.Footprint = new SavedFootprint(new Obb2D(lot.Center, 2, 2, lot.Cos, lot.Sin));
                legacy.Height = BuildingCatalog.Get(model).Height;
            }
            else if (model != BuildingModel.VnWholesaleMarket)
            {
                legacy.Width = 16;
                legacy.Depth = 20;
                var lot = legacy.Footprint.Value;
                legacy.Footprint = new SavedFootprint(new Obb2D(lot.Center, 8, 10, lot.Cos, lot.Sin));
            }
            legacy.Level = level;
            legacy.Height += (level - 1) * BuildingManagerV2.CommercialStorey;
            snapshot.Buildings[0] = legacy;
            var decoded = JsonSerializer.Deserialize<CitySnapshotV2>(JsonSerializer.Serialize(snapshot, JsonFields), JsonFields);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var city));
            ref var market = ref city.Buildings.GetSimulationRef(cmd.BuildingId);
            Assert.Equal(height, market.Height);
            Assert.Equal(level, market.Level);
            Assert.Equal(model, market.Model);
            Assert.Equal(original.Access.Value, market.Access);
            Assert.Equal(legacy.Footprint.Value, market.Footprint);
            int jobs = ServiceCatalog.Jobs(UtilitiesV2.Facts(market));
            Assert.True(jobs > 0);
            city.Buildings.Upgrade(ref market);
            Assert.Equal(Math.Min(3, (int)level + 1), market.Level);
            Assert.Equal(model, market.Model);
            Assert.Equal(height, market.Height);
            Assert.True(ServiceCatalog.Jobs(UtilitiesV2.Facts(market)) >= jobs);
            Assert.Equal(height, Assert.Single(CitySnapshotV2.Capture(city).Buildings).Height);
        }

        [Theory]
        [InlineData(BuildingModel.Market, true)]
        [InlineData(BuildingModel.NightMarket, true)]
        [InlineData(BuildingModel.VnWholesaleMarket, true)]
        [InlineData(BuildingModel.HighStreet, false)]
        public void OfficePressurePreservesMarketsButCanConvertOtherShops(BuildingModel model, bool staysMarket)
        {
            var map = FlatMap();
            var roads = new RoadNetworkV2(map.WorldSize);
            var a = new Vec3(40, 4, 160);
            var b = new Vec3(470, 4, 160);
            var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, map);
            var buildings = new BuildingManagerV2(roads, map, Budget, zones);
            zones.SyncWithRoadNetwork();
            Assert.True(zones.TryGetSlot(edge, 1, 20, 0, out var front));
            var selection = new HashSet<EntityId>();
            zones.CollectCommercialPaintSlots(front.Footprint.Center, ZoneDensity.Low, true, selection);
            foreach (var id in selection)
                Assert.True(zones.TryAssignZone(id, ZoneCategory.Commercial, ZoneDensity.Low));
            Assert.True(zones.TryGetSlot(edge, 1, 20, 0, out front));
            Assert.True(buildings.TryDevelopCommercialModel(front, model, out var placement));
            var economy = new CityEconomyV2(buildings, seed: 314);
            var snapshot = CitySnapshotV2.Capture(economy, MapSpec.Classic);
            snapshot.Statistics.OfficeDemand = 100;
            snapshot.Statistics.CommercialDemand = 0;
            snapshot.Statistics.UniversityResidents = 1;
            economy.RestoreState(snapshot);

            // Isolate the growth pass from utility and demand recomputation during a whole tick.
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Array.Fill((float[])typeof(ScalarFieldsV2).GetField("_land", flags).GetValue(economy.Fields), 80f);
            typeof(CityEconomyV2).GetMethod("EnsureSortedIds", flags).Invoke(economy, null);
            var grow = typeof(CityEconomyV2).GetMethod("Grow", flags);
            ref var lot = ref buildings.GetSimulationRef(placement.BuildingId);
            lot.NetworkId = 1;
            lot.Powered = lot.Watered = lot.Sewered = true;
            lot.Coverage = CoverageV2.Health;
            float initialHeight = lot.Height;
            Assert.True(lot.OwnerParcel.IsValid);
            Assert.True(economy.EffectiveLandValue(lot) >= 62);
            Assert.Equal(100, economy.OfficeDemand);
            Assert.Equal(1, economy.UniversityResidents);
            var direct = lot;
            for (int level = 2; level <= 3; level++)
            {
                for (int attempt = 0; attempt < 200 && lot.Level < level; attempt++) grow.Invoke(economy, null);
                Assert.Equal(level, lot.Level);
                Assert.Equal(staysMarket ? model : BuildingModel.Office, lot.Model);
                if (staysMarket) Assert.Equal(initialHeight, lot.Height);
                else Assert.True(lot.Height > initialHeight);
            }
            Assert.Equal(SnapshotLoadResult.Success,
                CitySnapshotV2.Restore(CitySnapshotV2.Capture(economy, MapSpec.Classic), out var restored));
            Assert.True(restored.Buildings.TryGet(placement.BuildingId, out var loaded));
            Assert.Equal(lot.Model, loaded.Model);
            Assert.Equal(lot.Height, loaded.Height, 3);
            buildings.UpgradeCommercialToOffice(ref direct, BuildingModel.Office);
            Assert.Equal(2, direct.Level);
            Assert.Equal(staysMarket ? model : BuildingModel.Office, direct.Model);
            if (staysMarket) Assert.Equal(initialHeight, direct.Height);
        }

        [Theory]
        [InlineData(BuildingModel.VnWholesaleMarket, 12, 9, 48f, 36f, 85)]
        [InlineData(BuildingModel.VnSupermarket, 12, 8, 48f, 32f, 75)]
        [InlineData(BuildingModel.VnShophouseRow, 16, 8, 64f, 32f, 96)]
        [InlineData(BuildingModel.VnShoppingPlaza, 24, 16, 96f, 64f, 220)]
        [InlineData(BuildingModel.VnMegaMall, 32, 20, 128f, 80f, 360)]
        [InlineData(BuildingModel.VnGradeATower, 20, 16, 80f, 64f, 480)]
        public void CatalogAndManualPlacementMatchRealWorldScaleWithGradingAndUndoRedo(
            BuildingModel model, int cellsW, int cellsD, float widthM, float depthM, int expectedJobs)
        {
            Assert.True(BuildingRules.IsVietnamCommercial(model));
            var fp = BuildingCatalog.Footprint(model);
            Assert.Equal(cellsW, fp.Width);
            Assert.Equal(cellsD, fp.Depth);

            var info = BuildingCatalog.Get(model);
            Assert.Equal(CellType.Commercial, info.Type);
            Assert.False(string.IsNullOrWhiteSpace(info.Name));
            Assert.True(info.Cost >= 2400);

            var facts = new BuildingFacts
            {
                Type = CellType.Commercial,
                Model = model,
                Level = 1,
                LotWidth = (byte)cellsW,
                LotDepth = (byte)cellsD
            };
            Assert.Equal(expectedJobs, ServiceCatalog.Jobs(facts));
            Assert.InRange(UtilityCatalog.PowerDemandKw(facts, 12), 80, 1000);
            Assert.InRange(UtilityCatalog.WaterDemandM3h(facts, 12), 10, 100);

            var map = GentleHillside(129, 4f); // 512m x 512m hillside
            var roads = new RoadNetworkV2(map.WorldSize);
            var start = new Vec3(40, map.SampleHeight(40, 160), 160);
            var end = new Vec3(470, map.SampleHeight(470, 160), 160);
            var edge = roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, map);
            var buildings = new BuildingManagerV2(roads, map, Budget, zones);
            int[] before = HeightBits(map);

            var target = new Vec2(256, 174);
            Assert.True(buildings.TryPlaceManual(model, target, 0f, 1f, out var cmd));
            Assert.True(buildings.TryGet(cmd.BuildingId, out var b));
            Assert.Equal(model, b.Model);
            Assert.Equal(CellType.Commercial, b.Type);
            Assert.Equal(edge, b.Access.EdgeId);
            Assert.Equal(widthM, b.Width);
            Assert.Equal(depthM, b.Depth);
            Assert.Equal(widthM * 0.5f, b.Footprint.HalfWidth);
            Assert.Equal(depthM * 0.5f, b.Footprint.HalfDepth);
            Assert.Equal(Budget - info.Cost, buildings.Money);

            // Verify terrain cut-and-fill graded interior vertices to building elevation.
            int gradedCount = 0;
            for (int x = 0; x < map.VertexResolution; x++)
                for (int z = 0; z < map.VertexResolution; z++)
                {
                    if (!b.Footprint.ContainsPoint(new Vec2(x * 4f, z * 4f))) continue;
                    Assert.Equal(b.Position.Y, map.Height(x * map.VertexResolution + z));
                    gradedCount++;
                }
            Assert.True(gradedCount > 80);

            // Verify exact Undo and Redo round-trip of terrain and budget.
            int[] after = HeightBits(map);
            Assert.True(cmd.Undo());
            Assert.Equal(Budget, buildings.Money);
            Assert.Equal(before, HeightBits(map));
            Assert.False(buildings.TryGet(cmd.BuildingId, out _));

            Assert.True(cmd.Redo());
            Assert.Equal(Budget - info.Cost, buildings.Money);
            Assert.Equal(after, HeightBits(map));
            Assert.True(buildings.TryGet(cmd.BuildingId, out var redone));
            Assert.Equal(model, redone.Model);
        }

        [Fact]
        public void GradeATowerContributesToOfficeJobsAndCommercialZonePaintingStillWorks()
        {
            var map = new ContinuousHeightmap(129, 4f);
            for (int x = 0; x < 129; x++)
                for (int z = 0; z < 129; z++)
                {
                    float wz = z * 4f;
                    // The inlet and outlet reach water directly from their roadside lots.
                    float bank = 160 - RoadProfile.Get(RoadKind.Street).HalfWidth - 2 - (x * 4 < 86 ? 12 : 16);
                    float h = Math.Clamp((wz - bank) * 0.12f, -3f, 4f);
                    map.SetHeight(x * 129 + z, h);
                }

            var roads = new RoadNetworkV2(map.WorldSize);
            var start = new Vec3(40, 4, 160);
            var end = new Vec3(360, 4, 160);
            var edge = roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, map);
            var buildings = new BuildingManagerV2(roads, map, Budget, zones) { BypassPollutionSeparation = true };
            var economy = new CityEconomyV2(buildings, seed: 42);

            // Supply power, water, and sewage adjacent to the road so the Grade-A Tower is operational.
            Assert.True(buildings.TryPlaceManual(BuildingModel.GasPlant, new Vec2(70, 174), 0f, 1f, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.WaterPump, new Vec2(70, 144.5f), 0f, 1f, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.SewagePlant, new Vec2(100, 142.5f), 0f, 1f, out _));

            // Place a Grade-A Tower and verify OfficeJobs increases by 480.
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnGradeATower, new Vec2(220, 174), 0f, 1f, out var cmd));
            Assert.True(buildings.TryGet(cmd.BuildingId, out var tower));
            Assert.Equal(BuildingModel.VnGradeATower, tower.Model);
            economy.Tick();
            Assert.Equal(480, economy.OfficeJobs);
            Assert.Equal(0, economy.Budget.CommercialTax);
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnMiniApartment, new Vec2(316, 174), 0, 1, out var home));
            buildings.GetSimulationRef(home.BuildingId).ResidentCount = 50;
            economy.Tick();
            Assert.True(economy.Budget.CommercialTax > 0);

            // Verify painting ZoneCategory.Commercial along the street still works (design 1A).
            zones.FillEdgeSide(edge, -1, ZoneCategory.Commercial, ZoneDensity.Low);
            var slotIds = new List<EntityId>();
            zones.CopySlotIds(slotIds);
            int commercialSlots = 0;
            for (int i = 0; i < slotIds.Count; i++)
                if (zones.TryGetSlot(slotIds[i], out var slot) && slot.Category == ZoneCategory.Commercial)
                    commercialSlots++;
            Assert.True(commercialSlots > 0);
        }

        [Theory]
        [InlineData(BuildingModel.VnRuralHome)]
        [InlineData(BuildingModel.VnTownhouseRow)]
        [InlineData(BuildingModel.VnMiniApartment)]
        [InlineData(BuildingModel.VnVillaCompound)]
        [InlineData(BuildingModel.VnSocialHousing)]
        [InlineData(BuildingModel.VnMidriseCondo)]
        [InlineData(BuildingModel.VnLuxuryCondo)]
        [InlineData(BuildingModel.VnMegaUrban)]
        [InlineData(BuildingModel.VnWholesaleMarket)]
        [InlineData(BuildingModel.VnSupermarket)]
        [InlineData(BuildingModel.VnShophouseRow)]
        [InlineData(BuildingModel.VnShoppingPlaza)]
        [InlineData(BuildingModel.VnMegaMall)]
        [InlineData(BuildingModel.VnGradeATower)]
        [InlineData(BuildingModel.VnMechanicalPlant)]
        [InlineData(BuildingModel.VnGarmentFactory)]
        [InlineData(BuildingModel.VnLogisticsCenter)]
        [InlineData(BuildingModel.VnFoodFactory)]
        [InlineData(BuildingModel.VnElectronicsPlant)]
        [InlineData(BuildingModel.VnIndustrialComplex)]
        public void IntegratedParkingUsesDistinctFullSizeBaysInsideTheFrontage(BuildingModel model)
        {
            var footprint = BuildingCatalog.Footprint(model);
            float width = footprint.Width * 4f, depth = footprint.Depth * 4f;
            Assert.True(IntegratedParkingLayout.TryCreate(model, width, depth, out var layout));
            Assert.InRange(layout.GateIn.Z, depth / 2 - .03f, depth / 2);
            Assert.InRange(layout.GateOut.Z, depth / 2 - .03f, depth / 2);
            for (int index = 0; index < layout.Capacity; index++)
            {
                var bay = layout.BayPosition(index);
                var aisle = layout.BayAisle(index);
                Assert.Equal(bay.X, aisle.X);
                Assert.Equal(layout.EntryAisle.Z, aisle.Z);
                Assert.Equal(layout.ExitAisle.Z, aisle.Z);
                Assert.InRange(bay.X - IntegratedParkingLayout.BayWidth / 2, -width / 2, width / 2);
                Assert.InRange(bay.X + IntegratedParkingLayout.BayWidth / 2, -width / 2, width / 2);
                Assert.InRange(bay.Z - IntegratedParkingLayout.BayLength / 2, -depth / 2, depth / 2);
                Assert.Equal((IntegratedParkingLayout.BayLength + IntegratedParkingLayout.AisleWidth) / 2,
                    aisle.Z - bay.Z, 4);
                if (index > 0) Assert.Equal(IntegratedParkingLayout.BayWidth,
                    bay.X - layout.BayPosition(index - 1).X, 4);
            }
        }

        [Fact]
        public void CustomerCarsDriveIntoVietnamCommercialParkingBays()
        {
            var map = FlatMap(129, 4f, 2f);
            var roads = new RoadNetworkV2(512f, 16f);
            var gate = roads.AddNode(new Vec3(32, 2, 160), isMapGate: true);
            var mid = roads.AddNode(new Vec3(180, 2, 160));
            var end = roads.AddNode(new Vec3(380, 2, 160));
            roads.AddEdge(gate, mid, CubicBezier3D.Line(new Vec3(32, 2, 160), new Vec3(180, 2, 160)), RoadKind.Street);
            roads.AddEdge(mid, end, CubicBezier3D.Line(new Vec3(180, 2, 160), new Vec3(380, 2, 160)), RoadKind.Street);

            // Parking requires a legal approach on the destination's curb side.
            var east = roads.AddNode(new Vec3(440, 2, 160));
            var southeast = roads.AddNode(new Vec3(440, 2, 104));
            var south = roads.AddNode(new Vec3(380, 2, 104));
            roads.AddEdge(end, east, CubicBezier3D.Line(new Vec3(380, 2, 160), new Vec3(440, 2, 160)), RoadKind.Street);
            roads.AddEdge(east, southeast, CubicBezier3D.Line(new Vec3(440, 2, 160), new Vec3(440, 2, 104)), RoadKind.Street);
            roads.AddEdge(southeast, south, CubicBezier3D.Line(new Vec3(440, 2, 104), new Vec3(380, 2, 104)), RoadKind.Street);
            roads.AddEdge(south, end, CubicBezier3D.Line(new Vec3(380, 2, 104), new Vec3(380, 2, 160)), RoadKind.Street);

            var zones = new ZoneStripSystem(roads, map);
            zones.SyncWithRoadNetwork();
            var buildings = new BuildingManagerV2(roads, map, Budget, zones);

            // Place residential home and ONLY a Vietnam Shopping Plaza as destination.
            Assert.True(buildings.TryPlaceManual(BuildingModel.RowHouse, new Vec2(140, 146), 0f, 1f, out var homeCmd));
            buildings.GetSimulationRef(homeCmd.BuildingId).ResidentCount = 24;
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnShoppingPlaza, new Vec2(280, 174), 0f, 1f, out var plazaCmd));
            Assert.True(buildings.TryGet(plazaCmd.BuildingId, out var plaza));

            // Verify all parking bays lie inside the plaza's OBB footprint.
            Assert.True(IntegratedParkingLayout.TryCreate(plaza.Model, plaza.Width, plaza.Depth, out var layout));
            for (int b = 0; b < layout.Capacity; b++)
            {
                VietnamCommercialLayout.ComputeParkingManeuver(plaza, b, out var gatePos, out var aislePos, out var bayPos, out _);
                Assert.True(plaza.Footprint.ContainsPoint(new Vec2(gatePos.X, gatePos.Z)));
                Assert.True(plaza.Footprint.ContainsPoint(new Vec2(aislePos.X, aislePos.Z)));
                Assert.True(plaza.Footprint.ContainsPoint(new Vec2(bayPos.X, bayPos.Z)));
            }

            var lanes = new LaneGraph();
            lanes.Build(roads, map);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 2);

            bool parkedInsidePlaza = false;
            for (int step = 0; step < 1600; step++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                traffic.Step(0.1f);
                if (traffic.LotParkedCount > 0)
                {
                    for (int v = 0; v < fleet.Count; v++)
                    {
                        var agent = fleet.GetVehicle(v);
                        if (!agent.Parked) continue;
                        fleet.SampleVehiclePose(agent.Id, out var pos, out _, out _);
                        if (plaza.Footprint.ContainsPoint(new Vec2(pos.X, pos.Z)))
                        {
                            parkedInsidePlaza = true;
                            break;
                        }
                    }
                }
                if (parkedInsidePlaza) break;
            }
            Assert.True(parkedInsidePlaza, "Customer car should drive into and park inside the Vietnam Shopping Plaza parking lot.");
        }

        [Fact]
        public void FreightAndFarmDeliveryTrucksUnloadAtRearDeliveryYard()
        {
            var map = FlatMap(129, 4f, 2f);
            var roads = new RoadNetworkV2(512f);
            var a = roads.AddNode(new Vec3(32, 2, 160));
            var b = roads.AddNode(new Vec3(460, 2, 160));
            roads.AddEdge(a, b, CubicBezier3D.Line(new Vec3(32, 2, 160), new Vec3(460, 2, 160)), RoadKind.Street);

            var zones = new ZoneStripSystem(roads, map);
            var buildings = new BuildingManagerV2(roads, map, Budget, zones);

            Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(80, 174), 0f, 1f, out var factoryCmd));
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnSupermarket, new Vec2(280, 174), 0f, 1f, out var marketCmd));
            Assert.True(buildings.TryGet(marketCmd.BuildingId, out var market));

            // Verify rear delivery dock pose lies strictly inside the commercial footprint.
            VietnamCommercialLayout.ComputeDeliveryDockPose(market, out var gatePos, out var dockPos, out _);
            Assert.True(market.Footprint.ContainsPoint(new Vec2(gatePos.X, gatePos.Z)));
            Assert.True(market.Footprint.ContainsPoint(new Vec2(dockPos.X, dockPos.Z)));

            var lanes = new LaneGraph();
            lanes.Build(roads, map);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            var rail = new RailNetworkV2(512f);
            var freight = new FreightLogisticsV2(buildings, lanes, fleet, rail);

            var job = freight.DeliverToCommercial(factoryCmd.BuildingId, marketCmd.BuildingId, 20);
            Assert.NotNull(job);
            Assert.True(job.IsCommercialDelivery);

            bool sawRearYardDocking = false;
            for (int step = 0; step < 2200 && freight.Active.Count > 0; step++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                freight.Step(0.1f);
                if (job.IsDockingAtCommercial)
                {
                    fleet.SampleVehiclePose(job.Truck, out var pos, out _, out _);
                    if (market.Footprint.ContainsPoint(new Vec2(pos.X, pos.Z)))
                        sawRearYardDocking = true;
                }
            }
            Assert.True(sawRearYardDocking, "Freight delivery truck should dock inside the supermarket rear delivery yard.");
            Assert.Equal(20, freight.DeliveredCommercialUnits);
            Assert.Empty(freight.Active);

            // Also verify FarmLogisticsV2 delivers to VnWholesaleMarket and docks in the rear yard.
            Assert.True(buildings.TryPlaceManual(BuildingModel.RiceFarm, new Vec2(80, 144), 0f, 1f, out var farmCmd));
            Assert.True(buildings.TryPlaceManual(BuildingModel.FarmWarehouse, new Vec2(160, 144), 0f, 1f, out var whCmd));
            Assert.True(buildings.TryPlaceManual(BuildingModel.RiceMill, new Vec2(240, 144), 0f, 1f, out var millCmd));
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnWholesaleMarket, new Vec2(360, 144), 0f, 1f, out var wholesaleCmd));
            Assert.True(buildings.TryGet(wholesaleCmd.BuildingId, out var wholesale));

            var farmLog = new FarmLogisticsV2(buildings, lanes, fleet);
            var shipment = farmLog.Ship(farmCmd.BuildingId, whCmd.BuildingId, millCmd.BuildingId, wholesaleCmd.BuildingId, 10);
            Assert.NotNull(shipment);

            bool sawFarmRearDocking = false;
            for (int step = 0; step < 3200 && farmLog.PendingCount > 0; step++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                farmLog.Step(0.1f);
                if (shipment.IsDockingAtCommercial)
                {
                    fleet.SampleVehiclePose(shipment.Truck, out var pos, out _, out _);
                    if (wholesale.Footprint.ContainsPoint(new Vec2(pos.X, pos.Z)))
                        sawFarmRearDocking = true;
                }
            }
            Assert.True(sawFarmRearDocking, "Farm delivery truck should unload inside the wholesale market rear yard.");
            Assert.Equal(1, farmLog.DeliveredShipments);
            Assert.Equal(10, farmLog.DeliveredUnits);
        }

        [Fact]
        public void AllSixVietnamCommercialModelsSurviveSnapshotSaveAndLoadRoundTrip()
        {
            var map = FlatMap(129, 4f, 4f);
            var roads = new RoadNetworkV2(map.WorldSize);

            var n0 = roads.AddNode(new Vec3(24, 4, 150));
            var n1 = roads.AddNode(new Vec3(490, 4, 150));
            roads.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(24, 4, 150), new Vec3(490, 4, 150)), RoadKind.Street);

            var n2 = roads.AddNode(new Vec3(24, 4, 340));
            var n3 = roads.AddNode(new Vec3(490, 4, 340));
            roads.AddEdge(n2, n3, CubicBezier3D.Line(new Vec3(24, 4, 340), new Vec3(490, 4, 340)), RoadKind.Street);

            var zones = new ZoneStripSystem(roads, map);
            var buildings = new BuildingManagerV2(roads, map, Budget, zones);

            var placements = new (BuildingModel Model, Vec2 Target)[]
            {
                (BuildingModel.VnWholesaleMarket, new Vec2(76, 136)),
                (BuildingModel.VnSupermarket, new Vec2(150, 136)),
                (BuildingModel.VnShophouseRow, new Vec2(240, 136)),
                (BuildingModel.VnShoppingPlaza, new Vec2(360, 136)),
                (BuildingModel.VnMegaMall, new Vec2(120, 354)),
                (BuildingModel.VnGradeATower, new Vec2(310, 354))
            };

            var placedIds = new EntityId[placements.Length];
            for (int i = 0; i < placements.Length; i++)
            {
                Assert.True(buildings.TryPlaceManual(placements[i].Model, placements[i].Target, 0f, 1f, out var cmd),
                    placements[i].Model.ToString());
                placedIds[i] = cmd.BuildingId;
            }

            var economy = new CityEconomyV2(buildings, seed: 2026);
            var city = new RestoredCityV2(economy, MapSpec.Classic, new RailNetworkV2(roads.WorldSize),
                Array.Empty<SavedBusStop>(), Array.Empty<SavedTransitRoute>(), default);
            var snapshot = CitySnapshotV2.Capture(city);
            string json = JsonSerializer.Serialize(snapshot, typeof(CitySnapshotV2), JsonFields);
            var decoded = (CitySnapshotV2)JsonSerializer.Deserialize(json, typeof(CitySnapshotV2), JsonFields);
            UnityJsonSaveTests.LikeJsonUtility(decoded);

            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var restored));

            for (int i = 0; i < placements.Length; i++)
            {
                Assert.True(buildings.TryGet(placedIds[i], out var original));
                Assert.True(restored.Buildings.TryGet(placedIds[i], out var loaded));
                Assert.Equal(original.Model, loaded.Model);
                Assert.Equal(original.Type, loaded.Type);
                Assert.Equal(original.Width, loaded.Width);
                Assert.Equal(original.Depth, loaded.Depth);
                Assert.Equal(original.Position.X, loaded.Position.X, 3);
                Assert.Equal(original.Position.Y, loaded.Position.Y, 3);
                Assert.Equal(original.Position.Z, loaded.Position.Z, 3);
                Assert.Equal(original.Access.EdgeId, loaded.Access.EdgeId);
            }
        }
    }
}
