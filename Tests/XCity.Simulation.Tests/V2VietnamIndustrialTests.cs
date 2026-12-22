using System;
using System.Collections.Generic;
using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2VietnamIndustrialTests
    {
        private const int Budget = 1000000;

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

        [Theory]
        [InlineData(BuildingModel.VnMechanicalPlant, 16, 12, 64f, 48f, 90)]
        [InlineData(BuildingModel.VnGarmentFactory, 16, 12, 64f, 48f, 140)]
        [InlineData(BuildingModel.VnLogisticsCenter, 24, 16, 96f, 64f, 110)]
        [InlineData(BuildingModel.VnFoodFactory, 24, 16, 96f, 64f, 150)]
        [InlineData(BuildingModel.VnElectronicsPlant, 32, 20, 128f, 80f, 320)]
        [InlineData(BuildingModel.VnIndustrialComplex, 40, 25, 160f, 100f, 520)]
        public void CatalogAndManualPlacementMatchRealWorldScaleWithGradingAndUndoRedo(
            BuildingModel model, int cellsW, int cellsD, float widthM, float depthM, int expectedJobs)
        {
            Assert.True(BuildingRules.IsVietnamIndustrial(model));
            var fp = BuildingCatalog.Footprint(model);
            Assert.Equal(cellsW, fp.Width);
            Assert.Equal(cellsD, fp.Depth);

            var info = BuildingCatalog.Get(model);
            Assert.Equal(CellType.Industrial, info.Type);
            Assert.False(string.IsNullOrWhiteSpace(info.Name));
            Assert.True(info.Cost >= 3000);

            var facts = new BuildingFacts
            {
                Type = CellType.Industrial,
                Model = model,
                Level = 1,
                LotWidth = (byte)cellsW,
                LotDepth = (byte)cellsD
            };
            Assert.Equal(expectedJobs, ServiceCatalog.Jobs(facts));
            Assert.InRange(UtilityCatalog.PowerDemandKw(facts, 12), 120, 1000);
            Assert.InRange(UtilityCatalog.WaterDemandM3h(facts, 12), 12, 100);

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
            Assert.Equal(CellType.Industrial, b.Type);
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
            Assert.True(gradedCount > 100);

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
        public void EconomyGrowAutoSpawnsIndustrialLotsForPaintedZones()
        {
            var map = new ContinuousHeightmap(257, 2f);
            for (int x = 0; x < 257; x++)
                for (int z = 0; z < 257; z++)
                    map.SetHeight(x * 257 + z, (80 + RoadProfile.Get(RoadKind.Street).HalfWidth +
                        2 + (x * 2 < 165 ? 24 : 36) - z * 2f) * .015f);
            var roads = new RoadNetworkV2(map.WorldSize);
            var start = new Vec3(40, map.SampleHeight(40, 80), 80);
            var end = new Vec3(360, map.SampleHeight(360, 80), 80);
            var edge = roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, map);
            var buildings = new BuildingManagerV2(roads, map, Budget, zones) { BypassPollutionSeparation = true };

            // Supply power, water, sewage, and residential homes to create industrial demand.
            Assert.True(buildings.TryPlaceManual(BuildingModel.DieselPlant, new Vec2(60, 62), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.LargeWaterPump, new Vec2(145, 100), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.WastewaterWorks, new Vec2(195, 109.9f), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnMidriseCondo, new Vec2(140, 56), 0, 1, out var h1));
            buildings.GetSimulationRef(h1.BuildingId).ResidentCount = 240;
            zones.FillEdgeSide(edge, 1, ZoneCategory.Industrial, ZoneDensity.Low);
            zones.FillEdgeSide(edge, -1, ZoneCategory.Industrial, ZoneDensity.Low);

            var economy = new CityEconomyV2(buildings, seed: 42);
            for (int tick = 0; tick < 120; tick++) economy.Tick();

            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            bool spawnedIndustrialParcel = false;
            for (int i = 0; i < ids.Count; i++)
            {
                Assert.True(buildings.TryGet(ids[i], out var b));
                if (b.Type == CellType.Industrial && b.OwnerParcel.IsValid)
                    spawnedIndustrialParcel = true;
            }
            Assert.True(spawnedIndustrialParcel,
                "CityEconomyV2.Grow should auto-spawn industrial buildings on painted industrial zones.");
        }

        [Fact]
        public void CommuterCarsDriveIntoVietnamIndustrialCompanyParkingBays()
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
            var buildings = new BuildingManagerV2(roads, map, Budget, zones) { BypassPollutionSeparation = true };

            // Place one residential home and ONLY a Vietnam Industrial Park factory as destination.
            Assert.True(buildings.TryPlaceManual(BuildingModel.RowHouse, new Vec2(140, 146), 0, 1, out var homeCmd));
            buildings.GetSimulationRef(homeCmd.BuildingId).ResidentCount = 24;
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnElectronicsPlant, new Vec2(280, 174), 0, 1, out var plantCmd));
            Assert.True(buildings.TryGet(plantCmd.BuildingId, out var plant));

            // Verify all computed parking bays lie inside the factory OBB footprint.
            Assert.True(IntegratedParkingLayout.TryCreate(plant.Model, plant.Width, plant.Depth, out var layout));
            for (int b = 0; b < layout.Capacity; b++)
            {
                VietnamIndustrialLayout.ComputeParkingManeuver(plant, b, out var gatePos, out var aislePos, out var bayPos, out _);
                Assert.True(plant.Footprint.ContainsPoint(new Vec2(gatePos.X, gatePos.Z)));
                Assert.True(plant.Footprint.ContainsPoint(new Vec2(aislePos.X, aislePos.Z)));
                Assert.True(plant.Footprint.ContainsPoint(new Vec2(bayPos.X, bayPos.Z)));
            }

            var lanes = new LaneGraph();
            lanes.Build(roads, map);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 2);

            bool parkedInsideFactory = false;
            for (int step = 0; step < 1200; step++)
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
                        if (plant.Footprint.ContainsPoint(new Vec2(pos.X, pos.Z)))
                        {
                            parkedInsideFactory = true;
                            break;
                        }
                    }
                }
                if (parkedInsideFactory) break;
            }
            Assert.True(parkedInsideFactory, "Employee commuter car should drive into and park inside the factory's company parking lot.");
        }

        [Fact]
        public void FreightTruckExportsFromVietnamIndustrialPlantAndDocksInsideCompound()
        {
            var map = FlatMap(129, 4f, 2f);
            var roads = new RoadNetworkV2(512f);
            var a = roads.AddNode(new Vec3(32, 2, 160));
            var b = roads.AddNode(new Vec3(440, 2, 160));
            roads.AddEdge(a, b, CubicBezier3D.Line(new Vec3(32, 2, 160), new Vec3(440, 2, 160)), RoadKind.Street);

            var zones = new ZoneStripSystem(roads, map);
            var buildings = new BuildingManagerV2(roads, map, Budget, zones);
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnLogisticsCenter, new Vec2(120, 174), 0, 1, out var plantCmd));
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(320, 145), 0, 1, out var stationCmd, freightStation: true));
            Assert.True(buildings.TryGet(plantCmd.BuildingId, out var plant));
            Assert.True(buildings.TryGet(stationCmd.BuildingId, out var station));

            VietnamIndustrialLayout.ComputeDockPose(plant, out var gatePos, out var dockPos, out _);
            Assert.True(plant.Footprint.ContainsPoint(new Vec2(gatePos.X, gatePos.Z)));
            Assert.True(plant.Footprint.ContainsPoint(new Vec2(dockPos.X, dockPos.Z)));

            var lanes = new LaneGraph();
            lanes.Build(roads, map);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var vehicles = new VehicleSimulationV2(roads, lanes, signals);

            var rail = new RailNetworkV2(512f);
            var railStart = rail.AddNode(new Vec3(320, 2, 120));
            var railExit = rail.AddNode(new Vec3(510, 2, 120));
            rail.AddEdge(railStart, railExit, CubicBezier3D.Line(new Vec3(320, 2, 120), new Vec3(510, 2, 120)));

            var freight = new FreightLogisticsV2(buildings, lanes, vehicles, rail)
            {
                StationNode = id => id == station.Id ? railStart : default
            };

            Assert.Equal(1, freight.DispatchCargo());
            var job = Assert.Single(freight.Active);
            bool sawDockingInCompound = false;

            for (int step = 0; step < 2500 && freight.Active.Count > 0; step++)
            {
                signals.Step(0.1f);
                vehicles.Step(0.1f);
                rail.StepTrains(0.1f);
                freight.Step(0.1f);

                if (job.IsDockingAtFactory)
                {
                    for (int v = 0; v < vehicles.Count; v++)
                    {
                        var veh = vehicles.GetVehicle(v);
                        if (veh.Role != VehicleRole.Freight || !veh.Parked) continue;
                        vehicles.SampleVehiclePose(veh.Id, out var pos, out _, out _);
                        if (plant.Footprint.ContainsPoint(new Vec2(pos.X, pos.Z)))
                            sawDockingInCompound = true;
                    }
                }
            }

            Assert.True(sawDockingInCompound, "Freight truck should park inside the factory's container dock yard on return.");
            Assert.True(job.Loaded && job.Exported);
            Assert.Equal(24, freight.ExportedUnits);
            Assert.Empty(freight.Active);
        }

        private static readonly JsonSerializerOptions JsonFields = new JsonSerializerOptions { IncludeFields = true };

        [Fact]
        public void AllSixVietnamIndustrialModelsSurviveSnapshotSaveAndLoadRoundTrip()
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
                (BuildingModel.VnMechanicalPlant, new Vec2(80, 136)),
                (BuildingModel.VnGarmentFactory, new Vec2(160, 136)),
                (BuildingModel.VnLogisticsCenter, new Vec2(260, 136)),
                (BuildingModel.VnFoodFactory, new Vec2(380, 136)),
                (BuildingModel.VnElectronicsPlant, new Vec2(110, 354)),
                (BuildingModel.VnIndustrialComplex, new Vec2(290, 354))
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
