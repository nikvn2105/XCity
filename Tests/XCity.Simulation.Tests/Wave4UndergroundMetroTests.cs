using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class Wave4UndergroundMetroTests
    {
        [Fact]
        public void UndergroundMetroTracksBypassRoadsWaterAndSurfaceRailWithoutCollision()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            // Carve a north-south river channel around x = 200m so surface rail cannot cross it.
            for (int gx = 48; gx <= 52; gx++)
            {
                for (int gz = 0; gz < terrain.VertexResolution; gz++)
                    terrain.SetHeight(gx * terrain.VertexResolution + gz, -3.5f);
            }
            Assert.False(terrain.IsLand(200f, 140f));

            var roads = new RoadNetworkV2(512);
            var roadA = roads.AddNode(new Vec3(160f, 0f, 60f));
            var roadB = roads.AddNode(new Vec3(160f, 0f, 240f));
            roads.AddEdge(roadA, roadB, CubicBezier3D.Line(new Vec3(160f, 0f, 60f), new Vec3(160f, 0f, 240f)), RoadKind.Avenue);

            var rails = new RailNetworkV2(512);
            var surfA = rails.AddNode(new Vec3(240f, 0f, 60f));
            var surfB = rails.AddNode(new Vec3(240f, 0f, 240f));
            var surfaceEdge = rails.AddEdge(surfA, surfB, CubicBezier3D.Line(new Vec3(240f, 0f, 60f), new Vec3(240f, 0f, 240f)));
            Assert.True(surfaceEdge.IsValid);
            Assert.Equal(0, rails.UndergroundEdgeCount);

            // Surface rail crossing road, river, and existing surface rail must be rejected.
            var surfaceCrossCurve = CubicBezier3D.Line(new Vec3(100f, 0f, 140f), new Vec3(300f, 0f, 140f));
            Assert.False(rails.CanPlaceTrack(surfaceCrossCurve, isUnderground: false, terrain, roads));

            // Underground Metro tunnel at -8m crosses road, river, and surface rail with zero collision.
            var underStart = RailNetworkV2.ToUndergroundPosition(new Vec3(100f, 0f, 140f), terrain);
            var underEnd = RailNetworkV2.ToUndergroundPosition(new Vec3(300f, 0f, 140f), terrain);
            Assert.Equal(RailNetworkV2.UndergroundDepthMeters, underStart.Y, 3);
            Assert.Equal(RailNetworkV2.UndergroundDepthMeters, underEnd.Y, 3);

            var undergroundCurve = CubicBezier3D.Line(underStart, underEnd);
            Assert.True(rails.CanPlaceTrack(undergroundCurve, isUnderground: true, terrain, roads));

            var metroA = rails.AddNode(underStart, isUnderground: true);
            var metroB = rails.AddNode(underEnd, isUnderground: true);
            var metroEdgeId = rails.AddEdge(metroA, metroB, undergroundCurve, isDoubleTrack: true, isUnderground: true);

            Assert.True(metroEdgeId.IsValid);
            Assert.True(rails.TryGetEdge(metroEdgeId, out var metroEdge));
            Assert.True(metroEdge.IsUnderground);
            Assert.True(metroEdge.IsDoubleTrack);
            Assert.Equal(1, rails.UndergroundEdgeCount);
            Assert.True(rails.HasUndergroundEdges);

            // Surface and underground networks must remain strictly separated.
            Assert.Throws<ArgumentException>(() =>
                rails.AddEdge(surfA, metroB, CubicBezier3D.Line(new Vec3(240f, 0f, 60f), underEnd)));

            // Underground tunnels must not generate surface block signal posts.
            for (int i = 0; i < rails.BlockSignals.Count; i++)
                Assert.NotEqual(metroEdgeId, rails.BlockSignals[i].EdgeId);

            // Removing the underground edge decrements UndergroundEdgeCount cleanly.
            Assert.True(rails.RemoveEdge(metroEdgeId));
            Assert.Equal(0, rails.UndergroundEdgeCount);
            Assert.False(rails.HasUndergroundEdges);
        }

        [Fact]
        public void UndergroundMetroRouteOperatesTrainsAndTransfersWithSurfaceBusHub()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var rail = new RailNetworkV2(512);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000);

            // Surface bus loop road at z = 90.
            var pA = new Vec3(20f, 0f, 90f);
            var pB = new Vec3(420f, 0f, 90f);
            var pC = new Vec3(420f, 0f, 290f);
            var pD = new Vec3(20f, 0f, 290f);
            var na = roads.AddNode(pA);
            var nb = roads.AddNode(pB);
            var nc = roads.AddNode(pC);
            var nd = roads.AddNode(pD);
            var mainEdge = roads.AddEdge(na, nb, CubicBezier3D.Line(pA, pB), RoadKind.Street);
            roads.AddEdge(nb, nc, CubicBezier3D.Line(pB, pC), RoadKind.Street);
            roads.AddEdge(nc, nd, CubicBezier3D.Line(pC, pD), RoadKind.Street);
            roads.AddEdge(nd, na, CubicBezier3D.Line(pD, pA), RoadKind.Street);

            RoadAccessPoint Access(float x, float direction = -1f) => new RoadAccessPoint
            {
                EdgeId = mainEdge,
                Distance = x - 20f,
                Side = (sbyte)direction,
                RoadPoint = new Vec3(x, 0f, 90f),
                OutwardNormal = new Vec3(0f, 0f, direction)
            };

            int nextId = 1;
            SavedId AddBuilding(CellType type, BuildingModel model, float x, float z, int residents = 0)
            {
                var id = new EntityId(nextId++, 1);
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = id,
                    Type = type,
                    Model = model,
                    Level = 2,
                    Height = 6f,
                    Width = 10f,
                    Depth = 10f,
                    Position = new Vec3(x, 0f, z),
                    Access = Access(x, z < 90f ? -1f : 1f),
                    ResidentCount = (ushort)residents,
                    Footprint = Obb2D.FromAngle(new Vec2(x, z), 5f, 5f, 0f)
                });
                return new SavedId(id);
            }

            // Underground Metro tunnel at -8m connecting 3 MetroStations at x = 105, 205, 305 (z = 65, 25m from bus road).
            float metroZ = 65f;
            float underY = RailNetworkV2.UndergroundDepthMeters;
            var u0 = new Vec3(105f, underY, metroZ);
            var u1 = new Vec3(205f, underY, metroZ);
            var u2 = new Vec3(305f, underY, metroZ);
            var un0 = rail.AddNode(u0, isUnderground: true);
            var un1 = rail.AddNode(u1, isUnderground: true);
            var un2 = rail.AddNode(u2, isUnderground: true);
            Assert.True(rail.AddEdge(un0, un1, CubicBezier3D.Line(u0, u1), isDoubleTrack: true, isUnderground: true).IsValid);
            Assert.True(rail.AddEdge(un1, un2, CubicBezier3D.Line(u1, u2), isDoubleTrack: true, isUnderground: true).IsValid);

            // Place a surface RailStation directly above the corridor with its own surface track to verify layer isolation.
            var srA = rail.AddNode(new Vec3(180f, 0f, 115f));
            var srB = rail.AddNode(new Vec3(230f, 0f, 115f));
            Assert.True(rail.AddEdge(srA, srB, CubicBezier3D.Line(new Vec3(180f, 0f, 115f), new Vec3(230f, 0f, 115f))).IsValid);
            var surfaceRailStation = AddBuilding(CellType.CivicService, BuildingModel.RailStation, 205f, 115f);

            var metroA = AddBuilding(CellType.CivicService, BuildingModel.MetroStation, 105f, metroZ);
            var metroMid = AddBuilding(CellType.CivicService, BuildingModel.MetroStation, 205f, metroZ);
            var metroB = AddBuilding(CellType.CivicService, BuildingModel.MetroStation, 305f, metroZ);

            foreach (float x in new[] { 95f, 115f, 195f, 215f, 295f, 315f })
            {
                AddBuilding(CellType.Residential, BuildingModel.Default, x, 76f, residents: 60);
                AddBuilding(CellType.Commercial, BuildingModel.Default, x, 106f);
            }

            var city = new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic, rail, null, null, default);

            // MetroStations bind to underground -8m nodes; surface RailStation binds only to surface node.
            var boundMetroA = city.StationNode(metroA.Value);
            Assert.True(boundMetroA.IsValid);
            Assert.True(rail.TryGetNode(boundMetroA, out var boundMetroANode));
            Assert.True(boundMetroANode.IsUnderground);
            Assert.Equal(underY, boundMetroANode.Position.Y, 3);

            var boundSurfaceRail = city.StationNode(surfaceRailStation.Value);
            Assert.True(boundSurfaceRail.IsValid);
            Assert.True(rail.TryGetNode(boundSurfaceRail, out var boundSurfaceRailNode));
            Assert.False(boundSurfaceRailNode.IsUnderground);

            // Plan Metro route from metroA to metroB and verify metroMid is auto-included as intermediate stop.
            var resolvedStops = new List<SavedId>();
            var previewPoints = new List<Vec3>();
            bool planned = city.TryBuildRailRouteWithIntermediates(
                new[] { metroA.Value, metroB.Value },
                TransitModeV2.Metro,
                resolvedStops,
                previewPoints,
                out var issue);
            Assert.True(planned);
            Assert.Equal(RailRoutePlanIssue.None, issue);
            Assert.Equal(3, resolvedStops.Count);
            Assert.Equal(metroMid.Value, resolvedStops[1].Value);
            Assert.True(previewPoints.Count >= 2);
            Assert.Equal(underY, previewPoints[0].Y, 3);

            // Create surface Bus route and underground Metro route.
            var busStopA = city.Transit.FindOrAddStop(mainEdge, 85f, 1, out _);
            var busStopB = city.Transit.FindOrAddStop(mainEdge, 285f, 1, out _);
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Bus, new[] { busStopA, busStopB }, "Bus Hub", out _));
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Metro, resolvedStops, "Metro Line 1", out _));

            var signals = new TrafficSignalSystemV2(roads, city.Lanes);
            var fleet = new VehicleSimulationV2(roads, city.Lanes, signals);
            var freight = new FreightLogisticsV2(buildings, city.Lanes, fleet, rail);
            var walkers = new CitizenSimulationV2(city.Lanes, signals);
            var ops = new TransitOperationsV2(city);
            ops.BindFleet(fleet, freight);
            ops.BindWalkers(walkers);

            bool sawUndergroundMetroTrain = false;
            for (int i = 0; i < 1200; i++)
            {
                signals.Step(0.1f);
                walkers.Step(0.1f);
                fleet.Step(0.1f);
                city.Rails.StepTrains(0.1f);
                freight.Step(0.1f);
                ops.Step(0.1f);

                if (!sawUndergroundMetroTrain)
                {
                    for (int t = 0; t < city.Rails.Trains.Count; t++)
                    {
                        var trainId = city.Rails.Trains[t];
                        if (city.Rails.IsMetro(trainId) && city.Rails.IsTrainUnderground(trainId))
                        {
                            sawUndergroundMetroTrain = true;
                            break;
                        }
                    }
                }
            }

            Assert.True(sawUndergroundMetroTrain, "Expected an underground Metro train to run on the -8m tunnel network.");
            Assert.True(ops.Delivered(TransitModeV2.Metro) > 0, "Expected underground Metro route to deliver passengers.");
            Assert.True(ops.HasHubTransferLink(busStopA.Value, metroA.Value),
                "Expected surface Bus stop and underground Metro station (< 80m) to form a hub transfer link.");
            Assert.True(ops.HasHubTransferLink(metroA.Value, busStopA.Value));
            Assert.True(ops.TotalHubTransfers > 0, "Expected riders to transfer between underground Metro and surface Bus hub.");
        }

        [Fact]
        public void CitySnapshotV2PreservesUndergroundMetroStateAndRemainsBackwardsCompatible()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var rail = new RailNetworkV2(512);
            var buildings = new BuildingManagerV2(roads, terrain, 500000);

            // One surface rail edge + one underground Metro edge.
            var s0 = new Vec3(60f, 0f, 60f);
            var s1 = new Vec3(160f, 0f, 60f);
            var surfEdgeId = rail.AddEdge(rail.AddNode(s0), rail.AddNode(s1), CubicBezier3D.Line(s0, s1));

            var u0 = new Vec3(60f, RailNetworkV2.UndergroundDepthMeters, 120f);
            var u1 = new Vec3(200f, RailNetworkV2.UndergroundDepthMeters, 120f);
            var underEdgeId = rail.AddEdge(
                rail.AddNode(u0, isUnderground: true),
                rail.AddNode(u1, isUnderground: true),
                CubicBezier3D.Line(u0, u1),
                isDoubleTrack: true,
                isUnderground: true);

            var city = new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic, rail, null, null, default);
            var snapshot = CitySnapshotV2.Capture(city);

            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Equal(1, restored.Rails.UndergroundEdgeCount);
            Assert.True(restored.Rails.TryGetEdge(surfEdgeId, out var restoredSurface));
            Assert.False(restoredSurface.IsUnderground);
            Assert.True(restored.Rails.TryGetEdge(underEdgeId, out var restoredUnder));
            Assert.True(restoredUnder.IsUnderground);
            Assert.True(restoredUnder.IsDoubleTrack);
            Assert.Equal(RailNetworkV2.UndergroundDepthMeters, restoredUnder.Curve.P0.Y, 3);
            Assert.True(restored.Rails.TryGetNode(restoredUnder.Start, out var restoredUnderNode));
            Assert.True(restoredUnderNode.IsUnderground);

            // Backwards compatibility: simulate a legacy save where IsUnderground was omitted (defaults to false).
            var legacySnapshot = CitySnapshotV2.Capture(city);
            for (int i = 0; i < legacySnapshot.RailNodes.Length; i++)
                legacySnapshot.RailNodes[i].IsUnderground = false;
            for (int i = 0; i < legacySnapshot.RailEdges.Length; i++)
                legacySnapshot.RailEdges[i].IsUnderground = false;

            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(legacySnapshot, out var legacyRestored));
            Assert.Equal(0, legacyRestored.Rails.UndergroundEdgeCount);
            for (int i = 0; i < legacyRestored.Rails.Edges.Count; i++)
            {
                Assert.True(legacyRestored.Rails.TryGetEdge(legacyRestored.Rails.Edges[i], out var e));
                Assert.False(e.IsUnderground);
            }
        }
    }
}
