using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class Wave2TransitAndBikeTests
    {
        private static (RestoredCityV2 city, TrafficSignalSystemV2 signals, VehicleSimulationV2 fleet,
            FreightLogisticsV2 freight, CitizenSimulationV2 walkers, TransitOperationsV2 ops,
            SavedId busStopA, SavedId busStopB, SavedId busRoute,
            SavedId metroA, SavedId metroB, SavedId metroRoute) BuildHubTestCity(float metroOffsetMeters)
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
            var mainEdge = roads.AddEdge(na, nb, CubicBezier3D.Line(pA, pB), RoadKind.Street);
            roads.AddEdge(nb, nc, CubicBezier3D.Line(pB, pC), RoadKind.Street);
            roads.AddEdge(nc, nd, CubicBezier3D.Line(pC, pD), RoadKind.Street);
            roads.AddEdge(nd, na, CubicBezier3D.Line(pD, pA), RoadKind.Street);

            RoadAccessPoint Access(float x, float direction = -1) => new RoadAccessPoint
            {
                EdgeId = mainEdge,
                Distance = x - 20,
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

            float metroZ = 90f + metroOffsetMeters;
            var railFrom = new Vec3(105, 0, metroZ);
            var railTo = new Vec3(305, 0, metroZ);
            Assert.True(rail.AddEdge(rail.AddNode(railFrom), rail.AddNode(railTo), CubicBezier3D.Line(railFrom, railTo)).IsValid);

            // When metroOffsetMeters > 80m, give stations no road access on mainEdge so their WaitAnchor stays at Position (metroZ).
            bool nearMainRoad = MathF.Abs(metroOffsetMeters) < 40f;
            var metroA = AddBuilding(CellType.CivicService, BuildingModel.MetroStation, 105, metroZ, validAccess: nearMainRoad);
            var metroB = AddBuilding(CellType.CivicService, BuildingModel.MetroStation, 305, metroZ, validAccess: nearMainRoad);

            // Homes and workplaces around bus stops so bus riders board and alight.
            foreach (float x in new[] { 95f, 115f, 295f, 315f })
            {
                AddBuilding(CellType.Residential, BuildingModel.Default, x, 76, 60);
                AddBuilding(CellType.Commercial, BuildingModel.Default, x, 106);
            }

            var economy = new CityEconomyV2(buildings);
            var city = new RestoredCityV2(economy, MapSpec.Classic, rail, null, null, default);
            var busStopA = city.Transit.FindOrAddStop(mainEdge, 85, 1, out _);
            var busStopB = city.Transit.FindOrAddStop(mainEdge, 285, 1, out _);
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Bus, new[] { busStopA, busStopB }, "Bus Hub Line", out var busRoute));
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Metro, new[] { metroA, metroB }, "Metro Hub Line", out var metroRoute));

            var signals = new TrafficSignalSystemV2(roads, city.Lanes);
            var fleet = new VehicleSimulationV2(roads, city.Lanes, signals);
            var freight = new FreightLogisticsV2(buildings, city.Lanes, fleet, rail);
            var walkers = new CitizenSimulationV2(city.Lanes, signals);
            var ops = new TransitOperationsV2(city);
            ops.BindFleet(fleet, freight);
            ops.BindWalkers(walkers);

            return (city, signals, fleet, freight, walkers, ops, busStopA, busStopB, busRoute, metroA, metroB, metroRoute);
        }

        [Fact]
        public void MultimodalHubTransfersRidersWithin80mAndSkipsStopsBeyond80m()
        {
            // Case 1: Bus stop and Metro station < 80m apart (25m) -> hub links created & riders transfer.
            var near = BuildHubTestCity(metroOffsetMeters: -25f);
            for (int i = 0; i < 1200; i++)
            {
                near.signals.Step(0.1f);
                near.walkers.Step(0.1f);
                near.fleet.Step(0.1f);
                near.city.Rails.StepTrains(0.1f);
                near.freight.Step(0.1f);
                near.ops.Step(0.1f);
            }

            Assert.True(near.ops.HasHubTransferLink(near.busStopA.Value, near.metroA.Value),
                "Expected hub transfer link between bus stop and metro station < 80m apart.");
            Assert.True(near.ops.HasHubTransferLink(near.metroA.Value, near.busStopA.Value),
                "Expected bidirectional hub transfer link between nearby stops of distinct routes.");
            Assert.True(near.ops.ActiveHubStopCount >= 2);
            Assert.True(near.ops.TotalHubTransfers > 0, "Expected alighting riders to transfer into linked hub stops.");

            // Case 2: Bus stop and Metro station > 80m apart (120m) -> no hub link, zero hub transfers.
            var far = BuildHubTestCity(metroOffsetMeters: 120f);
            for (int i = 0; i < 600; i++)
            {
                far.signals.Step(0.1f);
                far.walkers.Step(0.1f);
                far.fleet.Step(0.1f);
                far.city.Rails.StepTrains(0.1f);
                far.freight.Step(0.1f);
                far.ops.Step(0.1f);
            }

            Assert.False(far.ops.HasHubTransferLink(far.busStopA.Value, far.metroA.Value),
                "Stops > 80m apart must NOT form a hub transfer link.");
            Assert.Equal(0, far.ops.ActiveHubStopCount);
            Assert.Equal(0, far.ops.TotalHubTransfers);
        }

        [Fact]
        public void AmbientTrafficReducesCarDemandWithTransitHubsAndPreservesDefaultWhenInactive()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000);

            var pA = new Vec3(40, 0, 120);
            var pB = new Vec3(240, 0, 120);
            var edge = roads.AddEdge(roads.AddNode(pA), roads.AddNode(pB), CubicBezier3D.Line(pA, pB), RoadKind.Street);

            for (int i = 0; i < 6; i++)
            {
                float x = 70f + i * 25f;
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = new EntityId(10 + i, 1), Type = CellType.Residential, Model = BuildingModel.Default,
                    Level = 2, Height = 6, Width = 10, Depth = 10, Position = new Vec3(x, 0, 106), ResidentCount = 40,
                    Access = new RoadAccessPoint { EdgeId = edge, Distance = x - 40f, Side = -1, RoadPoint = new Vec3(x, 0, 120), OutwardNormal = new Vec3(0, 0, -1) },
                    Footprint = Obb2D.FromAngle(new Vec2(x, 106), 5, 5, 0)
                });
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = new EntityId(30 + i, 1), Type = CellType.Commercial, Model = BuildingModel.Default,
                    Level = 2, Height = 6, Width = 10, Depth = 10, Position = new Vec3(x, 0, 134), ResidentCount = 0,
                    Access = new RoadAccessPoint { EdgeId = edge, Distance = x - 40f, Side = 1, RoadPoint = new Vec3(x, 0, 120), OutwardNormal = new Vec3(0, 0, 1) },
                    Footprint = Obb2D.FromAngle(new Vec2(x, 134), 5, 5, 0)
                });
            }

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet);

            Assert.Equal(1f, AmbientTrafficV2.ComputeTransitModeShiftMultiplier(0, 0));
            int baselineDesired = traffic.DesiredVehicleCount;
            Assert.True(baselineDesired > 20);

            traffic.ActiveTransitHubCount = 4;
            traffic.ActiveTransitRidership = 150;
            int hubDesired = traffic.DesiredVehicleCount;
            Assert.True(hubDesired < baselineDesired,
                $"Expected active transit hubs/ridership to reduce desired cars ({hubDesired} < {baselineDesired}).");

            traffic.ActiveTransitHubCount = 0;
            traffic.ActiveTransitRidership = 0;
            Assert.Equal(baselineDesired, traffic.DesiredVehicleCount);
        }

        [Fact]
        public void LoopRouteCyclesStopsContinuouslyWithoutReversingAndTicketPriceAffectsRevenue()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var rail = new RailNetworkV2(512);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000);

            // Build a 3-station triangular metro loop so 0 -> 1 -> 2 -> 0 is directly connected.
            var p0 = new Vec3(100, 0, 100);
            var p1 = new Vec3(220, 0, 100);
            var p2 = new Vec3(160, 0, 200);
            var r0 = rail.AddNode(p0);
            var r1 = rail.AddNode(p1);
            var r2 = rail.AddNode(p2);
            Assert.True(rail.AddEdge(r0, r1, CubicBezier3D.Line(p0, p1)).IsValid);
            Assert.True(rail.AddEdge(r1, r2, CubicBezier3D.Line(p1, p2)).IsValid);
            Assert.True(rail.AddEdge(r2, r0, CubicBezier3D.Line(p2, p0)).IsValid);

            // Road near each station for residential/commercial demand.
            var roadEdge = roads.AddEdge(roads.AddNode(new Vec3(60, 0, 80)), roads.AddNode(new Vec3(260, 0, 80)),
                CubicBezier3D.Line(new Vec3(60, 0, 80), new Vec3(260, 0, 80)), RoadKind.Street);

            SavedId AddStation(int idNum, Vec3 pos)
            {
                var id = new EntityId(idNum, 1);
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = id, Type = CellType.CivicService, Model = BuildingModel.MetroStation,
                    Level = 1, Height = 6, Width = 12, Depth = 12, Position = pos,
                    Access = new RoadAccessPoint { EdgeId = roadEdge, Distance = 40, Side = 1, RoadPoint = new Vec3(100, 0, 80), OutwardNormal = new Vec3(0, 0, 1) },
                    Footprint = Obb2D.FromAngle(new Vec2(pos.X, pos.Z), 6, 6, 0)
                });
                return new SavedId(id);
            }

            var s0 = AddStation(1, p0);
            var s1 = AddStation(2, p1);
            var s2 = AddStation(3, p2);

            // Add homes and workplaces around all 3 stations.
            Vec3[] anchors = { p0, p1, p2 };
            for (int i = 0; i < anchors.Length; i++)
            {
                var a = anchors[i];
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = new EntityId(20 + i, 1), Type = CellType.Residential, Model = BuildingModel.Default,
                    Level = 2, Height = 6, Width = 10, Depth = 10, Position = a + new Vec3(-12, 0, 0), ResidentCount = 50,
                    Access = new RoadAccessPoint { EdgeId = roadEdge, Distance = 40, Side = 1, RoadPoint = new Vec3(100, 0, 80), OutwardNormal = new Vec3(0, 0, 1) },
                    Footprint = Obb2D.FromAngle(new Vec2(a.X - 12, a.Z), 5, 5, 0)
                });
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = new EntityId(30 + i, 1), Type = CellType.Commercial, Model = BuildingModel.Default,
                    Level = 2, Height = 6, Width = 10, Depth = 10, Position = a + new Vec3(12, 0, 0), ResidentCount = 0,
                    Access = new RoadAccessPoint { EdgeId = roadEdge, Distance = 40, Side = 1, RoadPoint = new Vec3(100, 0, 80), OutwardNormal = new Vec3(0, 0, 1) },
                    Footprint = Obb2D.FromAngle(new Vec2(a.X + 12, a.Z), 5, 5, 0)
                });
            }

            var city = new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic, rail, null, null, default);
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.Metro, new[] { s0, s1, s2 }, "Loop Metro", out var routeId));
            Assert.False(city.Transit.IsRouteLoop(routeId.Value));
            Assert.Equal(TransitSystemV2.DefaultTicketPrice(TransitModeV2.Metro), city.Transit.GetRouteTicketPrice(routeId.Value));

            // Enable Loop mode and set custom TicketPrice = $8 (2x default Metro fare of $4).
            Assert.True(city.Transit.TrySetRouteLoop(routeId.Value, true));
            Assert.True(city.Transit.IsRouteLoop(routeId.Value));
            Assert.True(city.Transit.TrySetRouteTicketPrice(routeId.Value, 8));
            Assert.Equal(8, city.Transit.GetRouteTicketPrice(routeId.Value));

            var ops = new TransitOperationsV2(city);
            var visitedStops = new List<int>();
            int lastStop = -1;

            for (int step = 0; step < 1200; step++)
            {
                city.Rails.StepTrains(0.1f);
                ops.Step(0.1f);
                int currentStop = ops.ServiceStopIndex(routeId.Value, 0);
                if (currentStop >= 0 && currentStop != lastStop)
                {
                    visitedStops.Add(currentStop);
                    lastStop = currentStop;
                }
            }

            // Must visit 0 -> 1 -> 2 -> 0 -> 1 without reversing (never 2 -> 1).
            Assert.True(visitedStops.Count >= 5, $"Expected at least 5 stop visits, got {visitedStops.Count}.");
            for (int i = 0; i < 5; i++)
                Assert.Equal(i % 3, visitedStops[i]);

            int delivered = ops.Delivered(TransitModeV2.Metro);
            Assert.True(delivered > 0);
            Assert.True(city.Transit.TryGetRoute(routeId.Value, out var stats));
            Assert.Equal(delivered, stats.LastRidership);
            Assert.Equal(delivered * 8, stats.LastRevenue);

            // Verify ticket price elasticity direction: free > default > high.
            float freeElasticity = TransitOperationsV2.ComputeTicketPriceElasticity(TransitModeV2.Bus, 0);
            float defaultElasticity = TransitOperationsV2.ComputeTicketPriceElasticity(TransitModeV2.Bus, 2);
            float highElasticity = TransitOperationsV2.ComputeTicketPriceElasticity(TransitModeV2.Bus, 10);
            Assert.Equal(1f, defaultElasticity);
            Assert.True(freeElasticity > defaultElasticity);
            Assert.True(highElasticity < defaultElasticity);
        }

        [Fact]
        public void BikeLanesExposeBicycleAgentReduceCarDemandAndSpawnUrbanBicycles()
        {
            // 1. Verify RoadProfile exposes RoadLaneAgents.Bicycle when RoadEditFlags.BikeLane is set.
            var normalProfile = RoadProfile.Get(RoadKind.Street, 0, RoadEditFlags.None);
            var bikeProfile = RoadProfile.Get(RoadKind.Street, 0, RoadEditFlags.BikeLane);
            Assert.False(normalProfile.HasBikeLane);
            Assert.True(bikeProfile.HasBikeLane);

            bool normalHasBike = false;
            for (int i = 0; i < normalProfile.Lanes.Length; i++)
                if (AmbientTrafficV2.IsBikeLane(normalProfile.Lanes[i])) normalHasBike = true;
            Assert.False(normalHasBike);

            bool bikeHasBike = false;
            for (int i = 0; i < bikeProfile.Lanes.Length; i++)
                if (AmbientTrafficV2.IsBikeLane(bikeProfile.Lanes[i])) bikeHasBike = true;
            Assert.True(bikeHasBike);

            // 2. Compare two identical urban loops: one without BikeLane, one with BikeLane.
            static (AmbientTrafficV2 traffic, VehicleSimulationV2 fleet, TrafficSignalSystemV2 signals, RoadAccessPoint homeAccess, RoadAccessPoint workAccess)
                BuildCorridor(RoadEditFlags editFlags)
            {
                var terrain = new ContinuousHeightmap(129, 4);
                var roads = new RoadNetworkV2(512);
                var buildings = new BuildingManagerV2(roads, terrain, 2000000);

                var pA = new Vec3(40, 0, 100);
                var pB = new Vec3(240, 0, 100);
                var pC = new Vec3(240, 0, 220);
                var pD = new Vec3(40, 0, 220);
                var na = roads.AddNode(pA);
                var nb = roads.AddNode(pB);
                var nc = roads.AddNode(pC);
                var nd = roads.AddNode(pD);
                var e1 = roads.AddEdge(na, nb, CubicBezier3D.Line(pA, pB), RoadKind.Street, editFlags: editFlags);
                roads.AddEdge(nb, nc, CubicBezier3D.Line(pB, pC), RoadKind.Street, editFlags: editFlags);
                roads.AddEdge(nc, nd, CubicBezier3D.Line(pC, pD), RoadKind.Street, editFlags: editFlags);
                roads.AddEdge(nd, na, CubicBezier3D.Line(pD, pA), RoadKind.Street, editFlags: editFlags);

                RoadAccessPoint homeAccess = default;
                RoadAccessPoint workAccess = default;

                for (int i = 0; i < 4; i++)
                {
                    float hx = 70f + i * 20f;
                    var hAccess = new RoadAccessPoint { EdgeId = e1, Distance = hx - 40f, Side = -1, RoadPoint = new Vec3(hx, 0, 100), OutwardNormal = new Vec3(0, 0, -1) };
                    if (i == 0) homeAccess = hAccess;
                    buildings.RestoreBuilding(new BuildingEntity
                    {
                        Id = new EntityId(10 + i, 1), Type = CellType.Residential, Model = BuildingModel.Default,
                        Level = 2, Height = 6, Width = 10, Depth = 10, Position = new Vec3(hx, 0, 86), ResidentCount = 30,
                        Access = hAccess,
                        Footprint = Obb2D.FromAngle(new Vec2(hx, 86), 5, 5, 0)
                    });

                    float wx = 150f + i * 20f;
                    var wAccess = new RoadAccessPoint { EdgeId = e1, Distance = wx - 40f, Side = 1, RoadPoint = new Vec3(wx, 0, 100), OutwardNormal = new Vec3(0, 0, 1) };
                    if (i == 0) workAccess = wAccess;
                    buildings.RestoreBuilding(new BuildingEntity
                    {
                        Id = new EntityId(30 + i, 1), Type = CellType.Commercial, Model = BuildingModel.Default,
                        Level = 2, Height = 6, Width = 10, Depth = 10, Position = new Vec3(wx, 0, 114), ResidentCount = 0,
                        Access = wAccess,
                        Footprint = Obb2D.FromAngle(new Vec2(wx, 114), 5, 5, 0)
                    });
                }

                var lanes = new LaneGraph();
                lanes.Build(roads, terrain);
                var signals = new TrafficSignalSystemV2(roads, lanes);
                var fleet = new VehicleSimulationV2(roads, lanes, signals);
                var traffic = new AmbientTrafficV2(buildings, lanes, fleet);
                return (traffic, fleet, signals, homeAccess, workAccess);
            }

            var noBike = BuildCorridor(RoadEditFlags.None);
            var withBike = BuildCorridor(RoadEditFlags.BikeLane);

            Assert.Equal(0, noBike.traffic.BikeLaneCount);
            Assert.True(withBike.traffic.BikeLaneCount > 0);
            Assert.False(noBike.traffic.ShouldSpawnBicycle(noBike.homeAccess, noBike.workAccess, 80f));
            Assert.True(withBike.traffic.ShouldSpawnBicycle(withBike.homeAccess, withBike.workAccess, 80f));
            Assert.False(withBike.traffic.ShouldSpawnBicycle(withBike.homeAccess, withBike.workAccess, AmbientTrafficV2.ShortBikeTripMaxDistanceMeters + 50f));

            // Bike lanes reduce desired private car volume.
            Assert.True(withBike.traffic.DesiredVehicleCount < noBike.traffic.DesiredVehicleCount,
                $"Expected BikeLane corridor to reduce desired vehicle count ({withBike.traffic.DesiredVehicleCount} < {noBike.traffic.DesiredVehicleCount}).");

            // Stepping the BikeLane corridor spawns urban bicycle trips and records avoided short car trips.
            for (int step = 0; step < 80; step++)
            {
                withBike.signals.Step(0.1f);
                withBike.fleet.Step(0.1f);
                withBike.traffic.Step(0.1f);
            }

            Assert.True(withBike.traffic.ActiveBicycleCount > 0, "Expected urban bicycles to spawn along BikeLane corridor.");
            Assert.True(withBike.traffic.ShortCarTripsAvoidedByBikeLanes > 0, "Expected short car trips to be shifted to bicycles.");
        }
    }
}
