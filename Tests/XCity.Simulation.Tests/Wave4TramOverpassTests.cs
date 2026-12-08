using System;
using System.Collections.Generic;
using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class Wave4TramOverpassTests
    {
        [Fact]
        public void TramTrackFlagAndProfileSupportBoulevardAndAvenueOnlyAndPreserveSnapshotCompatibility()
        {
            // Verify new RoadEditFlags bits do not overlap with existing flags.
            const RoadEditFlags existingMask =
                RoadEditFlags.SolidCenterLine | RoadEditFlags.NoLeftTurnStart | RoadEditFlags.NoLeftTurnEnd |
                RoadEditFlags.BusBayLeft | RoadEditFlags.BusBayRight | RoadEditFlags.ForceTrafficLightStart |
                RoadEditFlags.ForceTrafficLightEnd | RoadEditFlags.ReverseOneWay | RoadEditFlags.NoCurbParking |
                RoadEditFlags.BusLane | RoadEditFlags.NoCrosswalkStart | RoadEditFlags.NoCrosswalkEnd |
                RoadEditFlags.StopSignStart | RoadEditFlags.StopSignEnd | RoadEditFlags.OpenMedian |
                RoadEditFlags.DetachedAccess | RoadEditFlags.YieldStart | RoadEditFlags.YieldEnd |
                RoadEditFlags.BikeLane;

            Assert.Equal(RoadEditFlags.None, existingMask & RoadEditFlags.TramTrack);
            Assert.Equal(RoadEditFlags.None, existingMask & RoadEditFlags.PedestrianOverpassStart);
            Assert.Equal(RoadEditFlags.None, existingMask & RoadEditFlags.PedestrianOverpassEnd);
            Assert.Equal(RoadEditFlags.None, RoadEditFlags.TramTrack & RoadEditFlags.PedestrianOverpassStart);
            Assert.Equal(RoadEditFlags.None, RoadEditFlags.TramTrack & RoadEditFlags.PedestrianOverpassEnd);
            Assert.Equal(RoadEditFlags.None, RoadEditFlags.PedestrianOverpassStart & RoadEditFlags.PedestrianOverpassEnd);

            // SupportsTramTrack only on Boulevard and Avenue.
            Assert.True(RoadProfile.SupportsTramTrack(RoadKind.Boulevard));
            Assert.True(RoadProfile.SupportsTramTrack(RoadKind.Avenue));
            Assert.False(RoadProfile.SupportsTramTrack(RoadKind.Street));
            Assert.False(RoadProfile.SupportsTramTrack(RoadKind.OneWay));
            Assert.False(RoadProfile.SupportsTramTrack(RoadKind.Pedestrian));
            Assert.False(RoadProfile.SupportsTramTrack(RoadKind.Highway));
            Assert.False(RoadProfile.SupportsTramTrack(RoadKind.HighwayRamp));

            // 4-lane Avenue with TramTrack exposes RoadLaneAgents.Tram strictly on the two center inner lanes.
            var avenueTram = RoadProfile.Get(RoadKind.Avenue, 0, RoadEditFlags.TramTrack);
            Assert.True(avenueTram.HasTramTrack);
            Assert.Equal(4, avenueTram.Lanes.Length);
            Assert.False(RoadProfile.IsTramLane(avenueTram.Lanes[0]));
            Assert.True(RoadProfile.IsTramLane(avenueTram.Lanes[1]));
            Assert.True(RoadProfile.IsTramLane(avenueTram.Lanes[2]));
            Assert.False(RoadProfile.IsTramLane(avenueTram.Lanes[3]));

            // 2-lane Boulevard with TramTrack exposes RoadLaneAgents.Tram on both center lanes.
            var boulevardTram = RoadProfile.Get(RoadKind.Boulevard, 0, RoadEditFlags.TramTrack);
            Assert.True(boulevardTram.HasTramTrack);
            Assert.Equal(2, boulevardTram.Lanes.Length);
            Assert.True(RoadProfile.IsTramLane(boulevardTram.Lanes[0]));
            Assert.True(RoadProfile.IsTramLane(boulevardTram.Lanes[1]));

            // Street ignores TramTrack flag.
            var streetAttempt = RoadProfile.Get(RoadKind.Street, 0, RoadEditFlags.TramTrack);
            Assert.False(streetAttempt.HasTramTrack);
            for (int i = 0; i < streetAttempt.Lanes.Length; i++)
                Assert.False(RoadProfile.IsTramLane(streetAttempt.Lanes[i]));

            // RoadBuilderV2.TryEditEdge keeps TramTrack on Boulevard/Avenue and strips it on Street.
            var roads = new RoadNetworkV2(512);
            var n0 = roads.AddNode(new Vec3(40, 0, 100));
            var n1 = roads.AddNode(new Vec3(240, 0, 100));
            var edgeId = roads.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(40, 0, 100), new Vec3(240, 0, 100)), RoadKind.Avenue);

            Assert.True(RoadBuilderV2.TryEditEdge(roads, edgeId, RoadKind.Avenue,
                RoadEditFlags.TramTrack | RoadEditFlags.PedestrianOverpassStart, out _, out var failure));
            Assert.Equal(RoadBuildFailure.None, failure);
            Assert.True(roads.TryGetEdge(edgeId, out var upgraded));
            Assert.True(upgraded.HasTramTrack);
            Assert.True(upgraded.HasPedestrianOverpassStart);

            // CitySnapshotV2 round-trip preserves flags and Tram routes cleanly.
            var terrain = new ContinuousHeightmap(129, 4);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000);
            var economy = new CityEconomyV2(buildings);
            var rail = new RailNetworkV2(512);
            var city = new RestoredCityV2(economy, MapSpec.Classic, rail, null, null, default);
            var stopA = city.Transit.FindOrAddStop(edgeId, 45f, 1, out _);
            var stopB = city.Transit.FindOrAddStop(edgeId, 155f, 1, out _);
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Tram, new[] { stopA, stopB }, "Tram 1", out var tramRoute));

            var snapshot = CitySnapshotV2.Capture(city);
            var jsonOpts = new JsonSerializerOptions { IncludeFields = true };
            string json = JsonSerializer.Serialize(snapshot, jsonOpts);
            var decoded = JsonSerializer.Deserialize<CitySnapshotV2>(json, jsonOpts);
            UnityJsonSaveTests.LikeJsonUtility(decoded);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var restored));

            Assert.True(restored.Roads.TryGetEdge(edgeId, out var restoredEdge));
            Assert.True(restoredEdge.HasTramTrack);
            Assert.True(restoredEdge.HasPedestrianOverpassStart);
            Assert.True(restored.Transit.TryGetRoute(tramRoute.Value, out var restoredRoute));
            Assert.Equal((int)TransitModeV2.Tram, restoredRoute.Mode);
            Assert.Equal(2, restoredRoute.Stops.Length);

            // Downgrading Avenue to Street strips TramTrack.
            Assert.True(RoadBuilderV2.TryEditEdge(roads, edgeId, RoadKind.Street, RoadEditFlags.TramTrack, out _, out _));
            Assert.True(roads.TryGetEdge(edgeId, out var downgraded));
            Assert.False(downgraded.HasTramTrack);
            Assert.Equal(RoadEditFlags.None, downgraded.EditFlags & RoadEditFlags.TramTrack);
        }

        [Fact]
        public void TramRouteOperatesAlongTramTracksTransfersAtMultimodalHubAndReducesPrivateCars()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var rail = new RailNetworkV2(512);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000);

            var pA = new Vec3(20, 0, 90);
            var pB = new Vec3(420, 0, 90);
            var pC = new Vec3(420, 0, 290);
            var pD = new Vec3(20, 0, 290);
            var na = roads.AddNode(pA);
            var nb = roads.AddNode(pB);
            var nc = roads.AddNode(pC);
            var nd = roads.AddNode(pD);

            // Avenue loop upgraded with TramTrack so trams run continuously on embedded tracks.
            var mainEdge = roads.AddEdge(na, nb, CubicBezier3D.Line(pA, pB), RoadKind.Avenue, editFlags: RoadEditFlags.TramTrack);
            roads.AddEdge(nb, nc, CubicBezier3D.Line(pB, pC), RoadKind.Avenue, editFlags: RoadEditFlags.TramTrack);
            roads.AddEdge(nc, nd, CubicBezier3D.Line(pC, pD), RoadKind.Avenue, editFlags: RoadEditFlags.TramTrack);
            roads.AddEdge(nd, na, CubicBezier3D.Line(pD, pA), RoadKind.Avenue, editFlags: RoadEditFlags.TramTrack);

            RoadAccessPoint Access(float x, float direction = -1) => new RoadAccessPoint
            {
                EdgeId = mainEdge,
                Distance = x - 20f,
                Side = (sbyte)direction,
                RoadPoint = new Vec3(x, 0, 90),
                OutwardNormal = new Vec3(0, 0, direction)
            };

            int nextId = 1;
            SavedId AddBuilding(CellType type, BuildingModel model, float x, float z, int residents = 0, bool validAccess = true)
            {
                var id = new EntityId(nextId++, 1);
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = id,
                    Type = type,
                    Model = model,
                    Level = 2,
                    Height = 6,
                    Width = 10,
                    Depth = 10,
                    Position = new Vec3(x, 0, z),
                    Access = validAccess ? Access(x, z < 90 ? -1 : 1) : default,
                    ResidentCount = (ushort)residents,
                    Footprint = Obb2D.FromAngle(new Vec2(x, z), 5, 5, 0)
                });
                return new SavedId(id);
            }

            // Metro line within 25m of Tram stop A for multimodal hub transfers.
            var railFrom = new Vec3(105, 0, 65);
            var railTo = new Vec3(305, 0, 65);
            Assert.True(rail.AddEdge(rail.AddNode(railFrom), rail.AddNode(railTo), CubicBezier3D.Line(railFrom, railTo)).IsValid);
            var metroA = AddBuilding(CellType.CivicService, BuildingModel.MetroStation, 105, 65, validAccess: true);
            var metroB = AddBuilding(CellType.CivicService, BuildingModel.MetroStation, 305, 65, validAccess: true);

            foreach (float x in new[] { 95f, 115f, 295f, 315f })
            {
                AddBuilding(CellType.Residential, BuildingModel.Default, x, 72, 60);
                AddBuilding(CellType.Commercial, BuildingModel.Default, x, 108);
            }

            var economy = new CityEconomyV2(buildings);
            var city = new RestoredCityV2(economy, MapSpec.Classic, rail, null, null, default);
            var tramStopA = city.Transit.FindOrAddStop(mainEdge, 85f, 1, out _);
            var tramStopB = city.Transit.FindOrAddStop(mainEdge, 285f, 1, out _);
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Tram, new[] { tramStopA, tramStopB }, "Tuyến xe điện 1", out var tramRoute));
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Metro, new[] { metroA, metroB }, "Tuyến metro 1", out var metroRoute));

            var signals = new TrafficSignalSystemV2(roads, city.Lanes);
            var fleet = new VehicleSimulationV2(roads, city.Lanes, signals);
            var freight = new FreightLogisticsV2(buildings, city.Lanes, fleet, rail);
            var walkers = new CitizenSimulationV2(city.Lanes, signals);
            var ops = new TransitOperationsV2(city);
            ops.BindFleet(fleet, freight);
            ops.BindWalkers(walkers);

            var ambient = new AmbientTrafficV2(buildings, city.Lanes, fleet);
            int baselineDesiredCars = ambient.DesiredVehicleCount;
            Assert.True(baselineDesiredCars > 10);

            bool sawTramVehicleOnTramLane = false;
            for (int i = 0; i < 1200; i++)
            {
                signals.Step(0.1f);
                walkers.Step(0.1f);
                fleet.Step(0.1f);
                city.Rails.StepTrains(0.1f);
                freight.Step(0.1f);
                ops.Step(0.1f);

                if (!sawTramVehicleOnTramLane)
                {
                    for (int v = 0; v < fleet.Count; v++)
                    {
                        var agent = fleet.GetVehicle(v);
                        if (agent.Role != VehicleRole.Tram || !agent.CurrentLane.IsValid) continue;
                        var allowed = agent.CurrentLane.IsConnector
                            ? city.Lanes.Connectors[agent.CurrentLane.Index].AllowedAgents
                            : city.Lanes.EdgeLanes[agent.CurrentLane.Index].AllowedAgents;
                        Assert.True((allowed & RoadLaneAgents.Tram) != 0,
                            "Tram vehicle must stay strictly on RoadLaneAgents.Tram lanes.");
                        sawTramVehicleOnTramLane = true;
                    }
                }
            }

            Assert.True(sawTramVehicleOnTramLane, "Expected Tram vehicle to spawn and travel along TramTrack lanes.");
            Assert.True(ops.Delivered(TransitModeV2.Tram) > 0, "Expected Tram route to deliver passengers.");
            Assert.True(city.Transit.TryGetRoute(tramRoute.Value, out var tramStats));
            Assert.Equal(ops.Delivered(TransitModeV2.Tram), tramStats.LastRidership);
            Assert.True(tramStats.LastRevenue > 0, "Expected Tram route to earn fare revenue.");

            // Multimodal hub transfer between Tram and Metro within 80m.
            Assert.True(ops.HasHubTransferLink(tramStopA.Value, metroA.Value),
                "Expected hub transfer link from Tram stop to nearby Metro station.");
            Assert.True(ops.HasHubTransferLink(metroA.Value, tramStopA.Value),
                "Expected hub transfer link from Metro station to nearby Tram stop.");
            Assert.True(ops.TotalHubTransfers > 0, "Expected riders to transfer between Tram and Metro at multimodal hub.");

            // Syncing active Tram + Hub demand reduces desired private cars in AmbientTrafficV2.
            ambient.SyncTransitDemand(ops);
            ambient.Step(0.1f);
            Assert.True(ambient.TramLaneCount > 0);
            Assert.True(ambient.DesiredVehicleCount < baselineDesiredCars,
                $"Expected active Tram & multimodal hub to reduce private car demand ({ambient.DesiredVehicleCount} < {baselineDesiredCars}).");
        }

        [Fact]
        public void CrosswalkPedestrianOverpassEliminatesVehicleTurnConflictWhileKeepingPedestrianCrossing()
        {
            static (RoadNetworkV2 roads, EntityId centerNode, EntityId eastEdge) BuildFourWayJunction(RoadEditFlags eastFlags)
            {
                var roads = new RoadNetworkV2(512);
                var c = roads.AddNode(new Vec3(150, 0, 150), hasTrafficLight: true);
                var w = roads.AddNode(new Vec3(50, 0, 150));
                var e = roads.AddNode(new Vec3(250, 0, 150));
                var s = roads.AddNode(new Vec3(150, 0, 50));
                var n = roads.AddNode(new Vec3(150, 0, 250));

                roads.AddEdge(w, c, CubicBezier3D.Line(new Vec3(50, 0, 150), new Vec3(150, 0, 150)), RoadKind.Street);
                var eastEdge = roads.AddEdge(c, e, CubicBezier3D.Line(new Vec3(150, 0, 150), new Vec3(250, 0, 150)), RoadKind.Street, editFlags: eastFlags);
                roads.AddEdge(s, c, CubicBezier3D.Line(new Vec3(150, 0, 50), new Vec3(150, 0, 150)), RoadKind.Street);
                roads.AddEdge(c, n, CubicBezier3D.Line(new Vec3(150, 0, 150), new Vec3(150, 0, 250)), RoadKind.Street);
                return (roads, c, eastEdge);
            }

            // 1. Baseline: normal ground crosswalk creates pedestrian conflict for turning vehicles.
            var baseline = BuildFourWayJunction(RoadEditFlags.None);
            var baseLanes = new LaneGraph();
            baseLanes.Build(baseline.roads);
            var baseSignals = new TrafficSignalSystemV2(baseline.roads, baseLanes);

            Assert.True(baseSignals.HasPedestrianConflict(baseline.centerNode, baseline.eastEdge),
                "Normal ground crosswalk should register pedestrian conflict for vehicles.");
            baseSignals.ChangePedestrians(baseline.centerNode, baseline.eastEdge, 1);
            bool anyBlockedBaseline = false;
            for (int i = 0; i < baseLanes.Connectors.Count; i++)
                if (baseSignals.PedestriansOccupy(i)) { anyBlockedBaseline = true; break; }
            Assert.True(anyBlockedBaseline, "Pedestrian on ground crosswalk should block conflicting turning connectors.");

            // 2. Upgraded with PedestrianOverpassStart on east arm: conflict disappears, crossing remains usable.
            var overpass = BuildFourWayJunction(RoadEditFlags.PedestrianOverpassStart);
            var overLanes = new LaneGraph();
            overLanes.Build(overpass.roads);
            var overSignals = new TrafficSignalSystemV2(overpass.roads, overLanes);

            var geom = JunctionSolver.Solve(overpass.roads, overpass.centerNode);
            bool foundOverpassSpec = false;
            for (int i = 0; i < geom.Crosswalks.Length; i++)
            {
                if (geom.Crosswalks[i].EdgeId == overpass.eastEdge)
                {
                    Assert.True(geom.Crosswalks[i].IsOverpass);
                    Assert.True(geom.Crosswalks[i].HasBuiltInBridge);
                    foundOverpassSpec = true;
                }
            }
            Assert.True(foundOverpassSpec, "Expected CrosswalkSpec for upgraded arm to be marked as overpass.");

            // SidewalkGraph has elevated overpass edge (IsOverpass = true, IsCrosswalk = false) connecting both sidewalks.
            SidewalkEdge overpassEdge = null;
            for (int i = 0; i < overLanes.Sidewalks.Edges.Count; i++)
            {
                var se = overLanes.Sidewalks.Edges[i];
                if (se.RoadEdgeId == overpass.eastEdge && se.JunctionNodeId == overpass.centerNode)
                {
                    overpassEdge = se;
                    break;
                }
            }
            Assert.NotNull(overpassEdge);
            Assert.True(overpassEdge.IsOverpass);
            Assert.False(overpassEdge.IsCrosswalk);
            bool hasElevatedDeckPoint = false;
            for (int i = 0; i < overpassEdge.Points.Count; i++)
                if (overpassEdge.Points[i].Y >= JunctionSolver.PedestrianOverpassClearance - 0.1f)
                    hasElevatedDeckPoint = true;
            Assert.True(hasElevatedDeckPoint, "Overpass sidewalk edge should elevate pedestrians above the roadway.");

            var pedPath = new List<int>();
            Assert.True(overLanes.FindPedestrianPath(overpassEdge.From, overpassEdge.To, pedPath));

            // TrafficSignalSystemV2 has zero pedestrian conflict on the overpass arm.
            Assert.False(overSignals.HasPedestrianConflict(overpass.centerNode, overpass.eastEdge),
                "Pedestrian overpass must not register ground crosswalk conflict.");
            overSignals.ChangePedestrians(overpass.centerNode, overpass.eastEdge, 1);
            for (int i = 0; i < overLanes.Connectors.Count; i++)
                Assert.False(overSignals.PedestriansOccupy(i),
                    "Turning vehicles must never be blocked by pedestrians using an overpass.");
        }

        [Fact]
        public void ElevatedPedestrianBridgeAutoConnectsStairsAndRemovesGroundCrosswalkConflict()
        {
            var roads = new RoadNetworkV2(512);
            var c = roads.AddNode(new Vec3(150, 0, 150), hasTrafficLight: true);
            var w = roads.AddNode(new Vec3(50, 0, 150));
            var e = roads.AddNode(new Vec3(250, 0, 150));
            var s = roads.AddNode(new Vec3(150, 0, 50));
            var n = roads.AddNode(new Vec3(150, 0, 250));

            roads.AddEdge(w, c, CubicBezier3D.Line(new Vec3(50, 0, 150), new Vec3(150, 0, 150)), RoadKind.Street);
            roads.AddEdge(c, e, CubicBezier3D.Line(new Vec3(150, 0, 150), new Vec3(250, 0, 150)), RoadKind.Street);
            roads.AddEdge(s, c, CubicBezier3D.Line(new Vec3(150, 0, 50), new Vec3(150, 0, 150)), RoadKind.Street);
            roads.AddEdge(c, n, CubicBezier3D.Line(new Vec3(150, 0, 150), new Vec3(150, 0, 250)), RoadKind.Street);

            // Drag an elevated pedestrian bridge spanning over the 4-way junction at Y = 5m.
            var pStart = new Vec3(138, 5f, 138);
            var pEnd = new Vec3(162, 5f, 162);
            var pn0 = roads.AddNode(pStart);
            var pn1 = roads.AddNode(pEnd);
            var pedBridge = roads.AddEdge(pn0, pn1, CubicBezier3D.Line(pStart, pEnd),
                RoadKind.Pedestrian, RoadElevationMode.Elevated);

            var lanes = new LaneGraph();
            lanes.Build(roads);
            var signals = new TrafficSignalSystemV2(roads, lanes);

            // Elevated pedestrian bridge auto-connects staircases down to ground sidewalks.
            int stairCount = 0;
            int firstStairGroundNode = -1;
            int lastStairGroundNode = -1;
            for (int i = 0; i < lanes.Sidewalks.Edges.Count; i++)
            {
                var se = lanes.Sidewalks.Edges[i];
                if (se.RoadEdgeId == pedBridge && se.IsStaircase)
                {
                    Assert.True(se.IsOverpass);
                    Assert.False(se.IsCrosswalk);
                    stairCount++;
                    int groundEnd = lanes.Sidewalks.Nodes[se.From].Position.Y < lanes.Sidewalks.Nodes[se.To].Position.Y
                        ? se.From : se.To;
                    if (firstStairGroundNode < 0) firstStairGroundNode = groundEnd;
                    lastStairGroundNode = groundEnd;
                }
            }
            Assert.True(stairCount >= 2, $"Expected elevated pedestrian bridge to generate staircases at both ends, got {stairCount}.");

            // Pedestrians can still walk between ground sidewalks on opposite sides of the junction via the elevated bridge.
            var path = new List<int>();
            Assert.True(lanes.FindPedestrianPath(firstStairGroundNode, lastStairGroundNode, path));
            Assert.True(path.Count > 0);
            for (int i = 0; i < path.Count; i++)
                Assert.False(lanes.Sidewalks.Edges[path[i]].IsCrosswalk,
                    "Pedestrian route over elevated bridge should not use ground crosswalks.");

            // Ground junction has zero pedestrian conflicts blocking turning vehicles.
            Assert.False(signals.HasAnyPedestrianConflictAtJunction(c),
                "Elevated pedestrian bridge over junction should eliminate ground pedestrian conflicts for turning vehicles.");
        }

        [Fact]
        public void ConsecutivePedestrianBridgeSegmentsOnlyHaveStairsAtOuterEnds()
        {
            var roads = new RoadNetworkV2(512);
            var first = new Vec3(126, 5, 150);
            var middle = new Vec3(150, 5, 150);
            var last = new Vec3(174, 5, 150);
            var a = roads.AddNode(first);
            var b = roads.AddNode(middle);
            var c = roads.AddNode(last);
            var left = roads.AddEdge(a, b, CubicBezier3D.Line(first, middle), RoadKind.Pedestrian, RoadElevationMode.Elevated);
            var right = roads.AddEdge(b, c, CubicBezier3D.Line(middle, last), RoadKind.Pedestrian, RoadElevationMode.Bridge);

            var groundFirst = new Vec3(126, 0, 162);
            var groundMiddle = new Vec3(150, 0, 162);
            var groundLast = new Vec3(174, 0, 162);
            var ga = roads.AddNode(groundFirst);
            var gb = roads.AddNode(groundMiddle);
            var gc = roads.AddNode(groundLast);
            roads.AddEdge(ga, gb, CubicBezier3D.Line(groundFirst, groundMiddle), RoadKind.Street);
            roads.AddEdge(gb, gc, CubicBezier3D.Line(groundMiddle, groundLast), RoadKind.Street);

            var lanes = new LaneGraph();
            lanes.Build(roads);
            bool foundLeft = false, foundRight = false;
            foreach (var stair in lanes.Sidewalks.Edges)
            {
                if (!stair.IsStaircase) continue;
                var from = lanes.Sidewalks.Nodes[stair.From].Position;
                var to = lanes.Sidewalks.Nodes[stair.To].Position;
                float topX = from.Y > to.Y ? from.X : to.X;
                if (stair.RoadEdgeId == left)
                {
                    Assert.InRange(topX, first.X - 3, first.X + 3);
                    foundLeft = true;
                }
                if (stair.RoadEdgeId == right)
                {
                    Assert.InRange(topX, last.X - 3, last.X + 3);
                    foundRight = true;
                }
            }
            Assert.True(foundLeft && foundRight);
        }
    }
}
