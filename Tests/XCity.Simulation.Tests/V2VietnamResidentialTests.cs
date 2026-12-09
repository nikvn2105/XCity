using System;
using System.Collections.Generic;
using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2VietnamResidentialTests
    {
        private const int Budget = 5_000_000;
        private static readonly JsonSerializerOptions JsonFields = new JsonSerializerOptions { IncludeFields = true };

        private static ContinuousHeightmap FlatMap(int resolution = 129, float spacing = 4f, float height = 4f)
        {
            var map = new ContinuousHeightmap(resolution, spacing);
            for (int i = 0; i < resolution * resolution; i++)
                map.SetHeight(i, height);
            return map;
        }

        private static (ContinuousHeightmap Map, RoadNetworkV2 Roads, ZoneStripSystem Zones,
            BuildingManagerV2 Buildings, EntityId Street) CreateZoningCorridor(float length = 220f)
        {
            var map = new ContinuousHeightmap(129, 4f);
            for (int x = 0; x < map.VertexResolution; x++)
            {
                float h = x <= 10 ? (x * 4f - 40f) * 0.05f : 0.2f;
                for (int z = 0; z < map.VertexResolution; z++)
                    map.SetHeight(x * map.VertexResolution + z, h);
            }
            var roads = new RoadNetworkV2(map.WorldSize);
            var zones = new ZoneStripSystem(roads, map);
            var buildings = new BuildingManagerV2(roads, map, Budget, zones) { BypassPollutionSeparation = true };

            var uStart = new Vec3(67, 0.2f, 200);
            var sStart = new Vec3(200, 0.2f, 200);
            var sEnd = new Vec3(200 + length, 0.2f, 200);
            var n0 = roads.AddNode(uStart);
            var n1 = roads.AddNode(sStart);
            var n2 = roads.AddNode(sEnd);
            roads.AddEdge(n0, n1, CubicBezier3D.Line(uStart, sStart), RoadKind.Street);
            var street = roads.AddEdge(n1, n2, CubicBezier3D.Line(sStart, sEnd), RoadKind.Street);
            zones.SyncWithRoadNetwork();

            Assert.True(buildings.TryPlaceManual(BuildingModel.FusionPlant, new Vec2(109, 185), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.LargeWaterPump, new Vec2(53, 174), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.WastewaterWorks, new Vec2(59, 234), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(158, 190), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(180, 190), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Market, new Vec2(125, 210), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Market, new Vec2(160, 210), 0, 1, out _));
            return (map, roads, zones, buildings, street);
        }

        [Fact]
        public void SeparatedResidentialZoneBrushesGrowTubeHousesAndRuralHomesWithVariants()
        {
            var (_, _, zones, buildings, street) = CreateZoningCorridor(220f);
            // Side +1: TubeHouse brush (Residential + Medium)
            Assert.True(zones.FillEdgeSide(street, 1, ZoneCategory.Residential, ZoneDensity.Medium) > 0);
            // Side -1: RuralHome brush (Residential + Low)
            Assert.True(zones.FillEdgeSide(street, -1, ZoneCategory.Residential, ZoneDensity.Low) > 0);

            var economy = new CityEconomyV2(buildings, seed: 2026);
            for (int tick = 0; tick < 2000; tick++) economy.Tick();

            var ids = new List<EntityId>();
            buildings.CopyIds(ids);

            int tubeCount = 0;
            int ruralCount = 0;
            var tubeStyles = new HashSet<byte>();
            var ruralStyles = new HashSet<byte>();

            foreach (var id in ids)
            {
                Assert.True(buildings.TryGet(id, out var b));
                if (!b.OwnerParcel.IsValid || b.Access.EdgeId != street) continue;

                if (b.Access.Side == 1)
                {
                    Assert.Equal(BuildingModel.TubeHouse, b.Model);
                    Assert.InRange(b.Width, 4f, 5f);
                    Assert.InRange(b.Depth, 16f, 20f);
                    int storeys = (int)MathF.Round(b.Height / BuildingManagerV2.ResidentialStorey);
                    Assert.InRange(storeys, 3, 5);
                    tubeStyles.Add(b.VisualVariant);
                    tubeCount++;
                }
                else if (b.Access.Side == -1)
                {
                    Assert.Equal(BuildingModel.VnRuralHome, b.Model);
                    Assert.InRange(b.Width, 16f, 24f);
                    Assert.InRange(b.Depth, 16f, 20f);
                    ruralStyles.Add(b.VisualVariant);
                    ruralCount++;
                }
            }

            Assert.True(tubeCount >= 6, $"Expected tube houses on Medium zone, got {tubeCount}");
            Assert.True(ruralCount >= 3, $"Expected rural homes on Low zone, got {ruralCount}");
            Assert.True(tubeStyles.Count >= 3, $"Expected diverse tube house facade variants, got {tubeStyles.Count}");
            Assert.True(ruralStyles.Count >= 2, $"Expected diverse rural home architecture variants, got {ruralStyles.Count}");
        }

        [Theory]
        [InlineData(BuildingModel.VnRuralHome, 24f, 20f, 6)]
        [InlineData(BuildingModel.VnTownhouseRow, 32f, 20f, 56)]
        [InlineData(BuildingModel.VnMiniApartment, 24f, 24f, 64)]
        [InlineData(BuildingModel.VnSocialHousing, 64f, 48f, 180)]
        [InlineData(BuildingModel.VnVillaCompound, 48f, 36f, 28)]
        [InlineData(BuildingModel.VnMidriseCondo, 64f, 48f, 320)]
        [InlineData(BuildingModel.VnLuxuryCondo, 96f, 64f, 560)]
        [InlineData(BuildingModel.VnMegaUrban, 160f, 120f, 1200)]
        public void AllEightVietnamResidentialModelsPlaceWithExactMetreDimensionsLevelTerrainAndUndoRedo(
            BuildingModel model, float expectedWidth, float expectedDepth, int expectedResidents)
        {
            var map = new ContinuousHeightmap(129, 4f);
            // Gentle slope along X so terrain leveling is exercised across the footprint.
            for (int x = 0; x < map.VertexResolution; x++)
                for (int z = 0; z < map.VertexResolution; z++)
                    map.SetHeight(x * map.VertexResolution + z, 4f + x * 0.03f);

            var roads = new RoadNetworkV2(map.WorldSize);
            var n0 = roads.AddNode(new Vec3(40, map.SampleHeight(40, 200), 200));
            var n1 = roads.AddNode(new Vec3(470, map.SampleHeight(470, 200), 200));
            roads.AddEdge(n0, n1, CubicBezier3D.Line(n0 == default ? default : new Vec3(40, map.SampleHeight(40, 200), 200),
                new Vec3(470, map.SampleHeight(470, 200), 200)), RoadKind.Street);

            var zones = new ZoneStripSystem(roads, map);
            var buildings = new BuildingManagerV2(roads, map, Budget, zones);
            int beforeMoney = buildings.Money;
            int expectedCost = BuildingCatalog.Get(model).Cost;

            Assert.True(BuildingRules.IsVietnamResidential(model));
            Assert.True(buildings.TryPlaceManual(model, new Vec2(250, 212), 0f, 1f, out var cmd),
                $"Failed to place {model}");
            Assert.Equal(beforeMoney - expectedCost, buildings.Money);

            Assert.True(buildings.TryGet(cmd.BuildingId, out var b));
            Assert.Equal(model, b.Model);
            Assert.Equal(CellType.Residential, b.Type);
            Assert.Equal(expectedWidth, b.Width, 2);
            Assert.Equal(expectedDepth, b.Depth, 2);
            Assert.Equal(expectedResidents, BuildingCatalog.Residents(UtilitiesV2.Facts(b)));

            // Verify terrain is leveled inside the building footprint.
            float centerH = map.SampleHeight(b.Footprint.Center.X, b.Footprint.Center.Z);
            Assert.InRange(MathF.Abs(centerH - b.Position.Y), 0f, 0.25f);

            // Verify Undo and Redo restore budget & entity cleanly.
            Assert.True(cmd.Undo());
            Assert.Equal(beforeMoney, buildings.Money);
            Assert.False(buildings.TryGet(cmd.BuildingId, out _));

            Assert.True(cmd.Redo());
            Assert.Equal(beforeMoney - expectedCost, buildings.Money);
            Assert.True(buildings.TryGet(cmd.BuildingId, out var redone));
            Assert.Equal(model, redone.Model);
            Assert.Equal(expectedWidth, redone.Width, 2);
            Assert.Equal(expectedDepth, redone.Depth, 2);
        }

        [Fact]
        public void AdjacentManualPlacementsCycleDistinctArchitecturalVariants()
        {
            var map = FlatMap(129, 4f, 4f);
            var roads = new RoadNetworkV2(map.WorldSize);
            var n0 = roads.AddNode(new Vec3(30, 4, 200));
            var n1 = roads.AddNode(new Vec3(480, 4, 200));
            roads.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(30, 4, 200), new Vec3(480, 4, 200)), RoadKind.Street);

            var zones = new ZoneStripSystem(roads, map);
            var buildings = new BuildingManagerV2(roads, map, Budget, zones);

            var ruralStyles = new HashSet<byte>();
            for (int i = 0; i < 4; i++)
            {
                Assert.True(buildings.TryPlaceManual(BuildingModel.VnRuralHome, new Vec2(80 + i * 32, 210), 0f, 1f, out var cmd));
                Assert.True(buildings.TryGet(cmd.BuildingId, out var b));
                ruralStyles.Add(b.VisualVariant);
            }
            Assert.Equal(4, ruralStyles.Count);

            var condoStyles = new HashSet<byte>();
            for (int i = 0; i < 3; i++)
            {
                Assert.True(buildings.TryPlaceManual(BuildingModel.VnMidriseCondo, new Vec2(95 + i * 74, 185), 0f, 1f, out var cmd));
                Assert.True(buildings.TryGet(cmd.BuildingId, out var b));
                condoStyles.Add(b.VisualVariant);
            }
            Assert.Equal(3, condoStyles.Count);
        }

        [Fact]
        public void VnMegaUrbanGrantsInternalParkCoverageAndBoostsLandValueAndHappiness()
        {
            var map = FlatMap(129, 4f, 4f);
            var roads = new RoadNetworkV2(map.WorldSize);
            var n0 = roads.AddNode(new Vec3(40, 4, 200));
            var n1 = roads.AddNode(new Vec3(470, 4, 200));
            roads.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(40, 4, 200), new Vec3(470, 4, 200)), RoadKind.Street);

            var zones = new ZoneStripSystem(roads, map);
            var buildings = new BuildingManagerV2(roads, map, Budget, zones);

            Assert.True(buildings.TryPlaceManual(BuildingModel.VnRuralHome, new Vec2(240, 186), 0f, 1f, out var neighborCmd));
            var economy = new CityEconomyV2(buildings, seed: 42);
            economy.Tick();
            float landBefore = economy.Fields.SampleLandValue(new Vec2(240, 175));
            Assert.True(buildings.TryGet(neighborCmd.BuildingId, out var neighborBefore));
            Assert.Equal(CoverageV2.None, neighborBefore.Coverage & CoverageV2.Park);

            Assert.True(buildings.TryPlaceManual(BuildingModel.VnMegaUrban, new Vec2(240, 212), 0f, 1f, out var megaCmd));
            economy.Tick();

            Assert.True(buildings.TryGet(megaCmd.BuildingId, out var mega));
            Assert.True(buildings.TryGet(neighborCmd.BuildingId, out var neighborAfter));
            Assert.True((mega.Coverage & CoverageV2.Park) != 0, "VnMegaUrban should receive internal park coverage.");
            Assert.True((neighborAfter.Coverage & CoverageV2.Park) != 0, "Nearby home should receive park coverage from VnMegaUrban.");
            float landAtNeighbor = economy.Fields.SampleLandValue(new Vec2(240, 175));
            float landAtMega = economy.Fields.SampleLandValue(mega.Footprint.Center);
            Assert.True(landAtNeighbor > landBefore + 4f, $"Expected VnMegaUrban to raise neighbor land value (before={landBefore}, after={landAtNeighbor}).");
            Assert.True(landAtMega > landBefore + 12f, $"Expected VnMegaUrban internal park to raise land value (before={landBefore}, after={landAtMega}).");
        }

        [Fact]
        public void ResidentCarsDriveIntoCompoundGaragesAndBasementRamps()
        {
            var map = FlatMap(129, 4f, 2f);
            var roads = new RoadNetworkV2(map.WorldSize);
            var n0 = roads.AddNode(new Vec3(40, 2, 200), isMapGate: true);
            var n1 = roads.AddNode(new Vec3(460, 2, 200));
            roads.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(40, 2, 200), new Vec3(460, 2, 200)), RoadKind.Street);

            var zones = new ZoneStripSystem(roads, map);
            var buildings = new BuildingManagerV2(roads, map, Budget, zones);
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnLuxuryCondo, new Vec2(160, 212), 0f, 1f, out var condoCmd));
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnVillaCompound, new Vec2(310, 212), 0f, 1f, out var villaCmd));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Market, new Vec2(380, 188), 0f, 1f, out _));

            // Populate residents so AmbientTrafficV2 spawns commuters for both compounds.
            ref var condoRef = ref buildings.GetSimulationRef(condoCmd.BuildingId);
            condoRef.ResidentCount = 400;
            ref var villaRef = ref buildings.GetSimulationRef(villaCmd.BuildingId);
            villaRef.ResidentCount = 40;

            // Verify every layout maneuver point lies strictly inside the building footprint.
            Assert.True(IntegratedParkingLayout.TryCreate(condoRef.Model, condoRef.Width, condoRef.Depth, out var layout));
            for (int bay = 0; bay < layout.Capacity; bay++)
            {
                VietnamResidentialLayout.ComputeParkingManeuver(condoRef, bay, out var gate, out var aisle, out var spot, out _);
                Assert.True(condoRef.Footprint.ContainsPoint(new Vec2(gate.X, gate.Z)), $"Condo gate bay {bay} outside footprint");
                Assert.True(condoRef.Footprint.ContainsPoint(new Vec2(aisle.X, aisle.Z)), $"Condo aisle bay {bay} outside footprint");
                Assert.True(condoRef.Footprint.ContainsPoint(new Vec2(spot.X, spot.Z)), $"Condo bay {bay} outside footprint");
            }

            var lanes = new LaneGraph();
            lanes.Build(roads, map);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            var ambient = new AmbientTrafficV2(buildings, lanes, fleet);

            bool sawParkedInCompound = false;
            for (int step = 0; step < 3000 && !sawParkedInCompound; step++)
            {
                signals.Step(0.1f);
                fleet.Step(0.1f);
                ambient.Step(0.1f);

                for (int v = 0; v < fleet.Count; v++)
                {
                    var veh = fleet.GetVehicle(v);
                    if (!veh.Parked) continue;
                    fleet.SampleVehiclePose(veh.Id, out var pos, out _, out _);
                    var p2 = new Vec2(pos.X, pos.Z);
                    if (condoRef.Footprint.ContainsPoint(p2) || villaRef.Footprint.ContainsPoint(p2))
                    {
                        sawParkedInCompound = true;
                        break;
                    }
                }
            }

            Assert.True(sawParkedInCompound, "Expected resident cars to drive into Vietnam residential compound parking/basement ramp.");
        }

        [Fact]
        public void AllEightVietnamResidentialModelsAndLegacyModelsSurviveSnapshotSaveAndReload()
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
                (BuildingModel.VnRuralHome, new Vec2(56, 138)),
                (BuildingModel.VnTownhouseRow, new Vec2(104, 138)),
                (BuildingModel.VnMiniApartment, new Vec2(150, 138)),
                (BuildingModel.VnVillaCompound, new Vec2(210, 138)),
                (BuildingModel.VnSocialHousing, new Vec2(290, 138)),
                (BuildingModel.VnMidriseCondo, new Vec2(380, 138)),
                (BuildingModel.VnLuxuryCondo, new Vec2(110, 354)),
                (BuildingModel.VnMegaUrban, new Vec2(320, 354)),
                // Legacy models kept for backward save compatibility
                (BuildingModel.RowHouse, new Vec2(450, 138)),
                (BuildingModel.Villa, new Vec2(465, 138)),
                (BuildingModel.Apartment, new Vec2(480, 138)),
            };

            var placedIds = new EntityId[placements.Length];
            for (int i = 0; i < placements.Length; i++)
            {
                Assert.True(buildings.TryPlaceManual(placements[i].Model, placements[i].Target, 0f, 1f, out var cmd),
                    $"Placement failed for {placements[i].Model}");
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
                Assert.Equal(original.VisualVariant, loaded.VisualVariant);
                Assert.Equal(original.Width, loaded.Width, 2);
                Assert.Equal(original.Depth, loaded.Depth, 2);
                Assert.Equal(original.Height, loaded.Height, 2);
                Assert.Equal(original.Position.X, loaded.Position.X, 3);
                Assert.Equal(original.Position.Y, loaded.Position.Y, 3);
                Assert.Equal(original.Position.Z, loaded.Position.Z, 3);
                Assert.Equal(original.Access.EdgeId, loaded.Access.EdgeId);
            }
        }
    }
}
