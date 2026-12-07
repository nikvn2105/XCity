using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2Ports1to1Tests
    {
        // The river follows the map centre; bank coordinates were measured on a 512-cell map.
        private const int RiverShift = (MapGenerator.Size - 512) * 2;

        private static ContinuousHeightmap CoastalMap()
        {
            var map = ContinuousHeightmap.FromMapSpec(new MapSpec(MapStyle.HighlandValley, 295));
            return map;
        }

        private static ContinuousHeightmap FlatCoastMap(int resolution = 129, float spacing = 4f, int seaStartZ = 70)
        {
            var map = new ContinuousHeightmap(resolution, spacing);
            for (int x = 0; x < resolution; x++)
            {
                for (int z = 0; z < resolution; z++)
                {
                    float h = z < seaStartZ ? 1.8f + (seaStartZ - z) * 0.02f : -6.0f;
                    map.SetHeight(x * resolution + z, h);
                }
            }
            return map;
        }

        private static int[] SnapshotHeights(ContinuousHeightmap map)
        {
            int count = map.VertexResolution * map.VertexResolution;
            var bits = new int[count];
            for (int i = 0; i < count; i++) bits[i] = BitConverter.SingleToInt32Bits(map.Height(i));
            return bits;
        }

        [Theory]
        [InlineData(BuildingModel.CargoPort, 128f, 64f, 32, 16)]
        [InlineData(BuildingModel.FerryTerminal, 64f, 40f, 16, 10)]
        [InlineData(BuildingModel.Marina, 64f, 48f, 16, 12)]
        public void MarinePortsPlaceAt1To1ScaleGradeTerrainAndRoundTripUndoRedoAndSaveLoad(
            BuildingModel model, float expectedWidth, float expectedDepth, byte expectedCellsW, byte expectedCellsD)
        {
            var map = FlatCoastMap();
            var roads = new RoadNetworkV2(map.WorldSize);
            float shoreZ = 70f * map.VertexSpacing - 0.5f; // 279.5m
            float streetZ = shoreZ - expectedDepth - RoadProfile.Get(RoadKind.Street).HalfWidth - 1f;
            var a = new Vec3(60f, 2f, streetZ);
            var b = new Vec3(452f, 2f, streetZ);
            var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);

            var zones = new ZoneStripSystem(roads, map);
            var districts = new DistrictManagerV2(map.WorldSize);
            const int budget = 500000;
            var buildings = new BuildingManagerV2(roads, map, budget, zones, districts);
            var target = new Vec2(256f, shoreZ - expectedDepth * 0.5f);

            int[] beforeHeights = SnapshotHeights(map);
            Assert.True(buildings.TryQuoteManualPlacement(model, target, 0f, 1f, out var quote));
            Assert.Equal(expectedWidth, quote.Width);
            Assert.Equal(expectedDepth, quote.Depth);

            Assert.True(buildings.TryPlaceManual(model, target, 0f, 1f, out var placed));
            Assert.True(buildings.TryGet(placed.BuildingId, out var entity));
            Assert.Equal(expectedWidth, entity.Width);
            Assert.Equal(expectedDepth, entity.Depth);
            Assert.Equal(expectedCellsW, entity.RuleLotWidth);
            Assert.Equal(expectedCellsD, entity.RuleLotDepth);
            Assert.Equal(edge, entity.Access.EdgeId);
            Assert.True(entity.Access.IsValid);

            // Verify land pad graded flat to entity.Position.Y
            int gradedCount = 0;
            for (int x = 0; x < map.VertexResolution; x++)
            {
                for (int z = 0; z < 70; z++)
                {
                    var pt = new Vec2(x * map.VertexSpacing, z * map.VertexSpacing);
                    if (!entity.Footprint.ContainsPoint(pt)) continue;
                    Assert.Equal(entity.Position.Y, map.Height(x * map.VertexResolution + z));
                    gradedCount++;
                }
            }
            Assert.True(gradedCount > 0);
            int[] afterHeights = SnapshotHeights(map);

            // Undo & Redo round-trip
            Assert.True(placed.Undo());
            Assert.Equal(budget, buildings.Money);
            Assert.Equal(beforeHeights, SnapshotHeights(map));
            Assert.False(buildings.TryGet(placed.BuildingId, out _));

            Assert.True(placed.Redo());
            Assert.True(buildings.TryGet(placed.BuildingId, out _));
            Assert.Equal(afterHeights, SnapshotHeights(map));

            // Save / Load round-trip via CitySnapshotV2
            var economy = new CityEconomyV2(buildings);
            var rails = new RailNetworkV2(map.WorldSize);
            var snapshot = CitySnapshotV2.Capture(economy, MapSpec.Classic,
                rails, new SavedGameClock(), Array.Empty<SavedBusStop>(), Array.Empty<SavedTransitRoute>());
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.True(restored.Buildings.TryGet(placed.BuildingId, out var loaded));
            Assert.Equal(model, loaded.Model);
            Assert.Equal(expectedWidth, loaded.Width);
            Assert.Equal(expectedDepth, loaded.Depth);
            Assert.Equal(entity.Position.X, loaded.Position.X, 3);
            Assert.Equal(entity.Position.Z, loaded.Position.Z, 3);
            Assert.Equal(entity.YawRadians, loaded.YawRadians, 3);
        }

        [Fact]
        public void CargoShipContainerTransfersMatchLoad100PercentAndDepartFullCourseToMapEdge()
        {
            var terrain = CoastalMap();
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 1000000);

            var cargo = PlaceOnRiverBank(terrain, roads, buildings, BuildingModel.CargoPort, 930f, 1);
            Assert.Equal(128f, cargo.Width);
            Assert.Equal(64f, cargo.Depth);

            Assert.True(roads.TryGetEdge(cargo.Access.EdgeId, out var frontage));
            var factoryCenter = new Vec2(frontage.Curve.P0.X + 14f, cargo.Position.Z + 26f);
            Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, factoryCenter, 0f, 1f, out var factoryPlaced));

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var vehicles = new VehicleSimulationV2(roads, lanes, new TrafficSignalSystemV2(roads, lanes));
            var freight = new FreightLogisticsV2(buildings, lanes, vehicles, new RailNetworkV2(terrain.WorldSize));

            var dock = HarborDockV2.FromTerminal(buildings, cargo.Id);
            Assert.NotNull(dock);
            Assert.Equal(cargo.Id, dock.TerminalId);
            Assert.NotNull(dock.ExportCourse);
            Assert.True(dock.ExportCourse.Length >= 3);
            Assert.True(dock.ExportGate.X == 0f || dock.ExportGate.X == terrain.WorldSize ||
                dock.ExportGate.Z == 0f || dock.ExportGate.Z == terrain.WorldSize);

            const int loadUnits = 8;
            var voyage = freight.Ship(factoryPlaced.BuildingId, dock, loadUnits);
            Assert.NotNull(voyage);
            Assert.Equal(VesselVoyagePhase.Approaching, voyage.Phase);
            Assert.Equal(0, voyage.DeckContainers);
            Assert.Equal(0, voyage.TransferredContainers);
            Assert.Equal(dock.Offshore, voyage.VesselPosition);

            bool sawDocking = false;
            bool sawLoading = false;
            bool sawUndocking = false;
            bool sawDepartingNearPortFullFade = false;
            bool sawHorizonFadeOutsideGate = false;
            int lastDeck = 0;
            float maxDepartDistFromBerth = 0f;

            for (int tick = 0; tick < 6000 && !voyage.Exported; tick++)
            {
                vehicles.Step(0.1f);
                freight.Step(0.1f);

                if (voyage.Phase == VesselVoyagePhase.Docking) sawDocking = true;
                if (voyage.Phase == VesselVoyagePhase.Loading)
                {
                    sawLoading = true;
                    // Ship must remain locked at berth and aligned parallel to quay while loading
                    Assert.Equal(dock.Berth, voyage.VesselPosition);
                    Assert.True(MathF.Abs(Vec3.Dot(voyage.VesselForward.Normalized, dock.QuayForward.Normalized)) > 0.99f);
                    // Deck container count must match TransferredContainers 1-to-1 and never exceed Units
                    Assert.Equal(voyage.TransferredContainers, voyage.DeckContainers);
                    Assert.True(voyage.DeckContainers >= lastDeck);
                    Assert.InRange(voyage.DeckContainers, 0, loadUnits);
                    lastDeck = voyage.DeckContainers;
                }
                if (voyage.Phase == VesselVoyagePhase.Undocking)
                {
                    sawUndocking = true;
                    // Ship must NEVER undock before 100% of containers are transferred
                    Assert.Equal(loadUnits, voyage.TransferredContainers);
                    Assert.Equal(loadUnits, voyage.DeckContainers);
                }
                if (voyage.Phase == VesselVoyagePhase.Departing)
                {
                    Assert.Equal(loadUnits, voyage.TransferredContainers);
                    Assert.Equal(loadUnits, voyage.DeckContainers);
                    float distFromBerth = Vec3.Distance(voyage.VesselPosition, dock.Berth);
                    if (distFromBerth > maxDepartDistFromBerth) maxDepartDistFromBerth = distFromBerth;
                    if (distFromBerth < 80f)
                    {
                        Assert.Equal(1f, voyage.HorizonFade);
                        sawDepartingNearPortFullFade = true;
                    }
                    if (Vec3.Distance(voyage.VesselPosition, dock.Offshore) < 40f)
                    {
                        Assert.True(voyage.HorizonFade < 1f);
                        sawHorizonFadeOutsideGate = true;
                    }
                }
            }

            Assert.True(sawDocking, "Ship should smoothly align parallel to quay during Docking.");
            Assert.True(sawLoading, "Ship should pause at berth during Loading.");
            Assert.True(sawUndocking, "Ship should smoothly pull away during Undocking.");
            Assert.True(sawDepartingNearPortFullFade, "Departing ship must remain fully visible near the port.");
            Assert.True(sawHorizonFadeOutsideGate, "Departing ship must only fade at the outer horizon.");
            Assert.True(voyage.Exported);
            Assert.Equal(VesselVoyagePhase.Completed, voyage.Phase);
            Assert.Equal(loadUnits, voyage.TransferredContainers);
            Assert.Equal(loadUnits, voyage.DeckContainers);
            Assert.Equal(dock.Offshore, voyage.VesselPosition);
            Assert.True(maxDepartDistFromBerth >= Vec3.Distance(dock.Berth, dock.ExportGate),
                "Ship must sail all the way past the playable map boundary before completing.");
        }

        [Fact]
        public void ImportShipUnloadsExactContainerCountDownToZeroBeforeUndocking()
        {
            var map = FlatCoastMap();
            var roads = new RoadNetworkV2(map.WorldSize);
            var start = new Vec3(40f, 2f, 210.5f);
            var end = new Vec3(440f, 2f, 210.5f);
            roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, map, 500000);
            Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(100f, 195f), 0f, 1f, out var factoryPlaced));
            Assert.True(buildings.TryPlaceManual(BuildingModel.CargoPort, new Vec2(280f, 247f), 0f, 1f, out var portPlaced));
            Assert.True(buildings.TryGet(portPlaced.BuildingId, out var port));

            var lanes = new LaneGraph();
            lanes.Build(roads, map);
            var vehicles = new VehicleSimulationV2(roads, lanes, new TrafficSignalSystemV2(roads, lanes));
            var freight = new FreightLogisticsV2(buildings, lanes, vehicles, new RailNetworkV2(map.WorldSize));

            var dock = HarborDockV2.Place(map, port.Access, new Vec2(280f, 250f), new Vec2(280f, 300f), new Vec2(280f, 500f));
            Assert.NotNull(dock);

            const int importUnits = 6;
            var voyage = freight.Ship(factoryPlaced.BuildingId, dock, importUnits, isImport: true);
            Assert.NotNull(voyage);
            Assert.True(voyage.IsImport);
            Assert.Equal(importUnits, voyage.DeckContainers);

            int minDeckDuringLoading = importUnits;
            bool undockedWithZero = false;
            for (int i = 0; i < 1200 && !voyage.Exported; i++)
            {
                vehicles.Step(0.1f);
                freight.Step(0.1f);
                if (voyage.Phase == VesselVoyagePhase.Loading)
                {
                    Assert.Equal(importUnits - voyage.TransferredContainers, voyage.DeckContainers);
                    if (voyage.DeckContainers < minDeckDuringLoading) minDeckDuringLoading = voyage.DeckContainers;
                }
                if (voyage.Phase == VesselVoyagePhase.Undocking)
                {
                    Assert.Equal(importUnits, voyage.TransferredContainers);
                    Assert.Equal(0, voyage.DeckContainers);
                    undockedWithZero = true;
                }
            }

            Assert.True(undockedWithZero);
            Assert.True(voyage.Exported);
            Assert.Equal(0, voyage.DeckContainers);
            Assert.Equal(importUnits, voyage.TransferredContainers);
            Assert.Equal(dock.Offshore, voyage.VesselPosition);
        }

        private static BuildingEntity PlaceOnRiverBank(ContinuousHeightmap terrain, RoadNetworkV2 roads,
            BuildingManagerV2 buildings, BuildingModel model, float z, int side)
        {
            float bank = 0f;
            for (int x = 850 + RiverShift; x <= 1200 + RiverShift; x += 2)
                if (terrain.WaterDepth(x, z) >= 3.5f && (bank == 0f || side > 0)) bank = x;
            Assert.True(bank > 0f);
            for (int d = 22; d <= 56; d += 2)
            {
                float x = bank + side * d;
                var a = new Vec3(x, terrain.SampleHeight(x, z - 18f), z - 18f);
                var b = new Vec3(x, terrain.SampleHeight(x, z + 41f), z + 41f);
                var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
                if (buildings.TryPlaceManual(model, new Vec2(x - side * 11f, z), 0f, 1f, out var receipt) &&
                    buildings.TryGet(receipt.BuildingId, out var building) && building.Access.EdgeId == edge) return building;
                if (receipt != null) receipt.Undo();
                roads.RemoveEdge(edge);
            }
            throw new InvalidOperationException($"No bank frontage for {model} at {z}, side {side}.");
        }
    }
}
