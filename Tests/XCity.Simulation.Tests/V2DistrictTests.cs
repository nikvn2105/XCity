using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2DistrictTests
    {
        private static Vec2[] Box(float x, float z) => new[] {
            new Vec2(x,z), new Vec2(x+10,z), new Vec2(x+10,z+10), new Vec2(x,z+10) };
        private static Vec2[] U() => new[] {
            new Vec2(0,0), new Vec2(10,0), new Vec2(10,10), new Vec2(8,10),
            new Vec2(8,2),new Vec2(2,2),new Vec2(2,10),new Vec2(0,10) };

        [Fact]
        public void ThinArmsStillPlaceLabelInsideTheBase()
        {
            // At this magnitude the midpoint of either one-metre arm rounds to its edge.
            const float x = 10000000;
            var ring = new[] { new Vec2(x,0), new Vec2(x+8,0), new Vec2(x+8,20), new Vec2(x+7,20),
                new Vec2(x+7,3), new Vec2(x+1,3), new Vec2(x+1,20), new Vec2(x,20) };
            var manager = new DistrictManagerV2();
            var id = manager.CreateDistrict("U", 0, ring);
            Assert.True(manager.TryGetSnapshot(id, out var snapshot));
            Assert.True(snapshot.LabelAnchor.Z > 0 && snapshot.LabelAnchor.Z < 3);
            Assert.True(snapshot.LabelAnchor.X > x && snapshot.LabelAnchor.X < x + 8);
        }

        [Fact]
        public void EditsRestoreAndDeletionKeepIndexAndVersionInSync()
        {
            var manager = new DistrictManagerV2();
            var input = Box(0, 0);
            var id = manager.CreateDistrict("  Bờ sông  ", 2, input, 16);
            Assert.True(id.IsValid);
            Assert.Equal(1, manager.Version);
            input[0] = new Vec2(-20, -20);
            Assert.True(manager.TryGetSnapshot(id, out var original));
            Assert.Equal("Bờ sông", original.Name);
            Assert.Equal(0, original.Bounds.MinX);
            Assert.Equal(0, original.Vertices[0].X);
            Assert.True(manager.UpdateMetadata(id, "Cảng", 4, 32));
            Assert.Equal(1, manager.Version);
            Assert.True(manager.UpdateBoundary(id, Box(64, 90)));
            Assert.Equal(2, manager.Version);
            Assert.False(manager.TryFindDistrictAt(new Vec2(2, 2), out _));
            Assert.True(manager.TryFindDistrictAt(new Vec2(65, 91), out var found));
            Assert.Equal(id, found);
            Assert.True(manager.TryGetSnapshot(id, out var moved));
            Assert.Equal("Cảng", moved.Name);
            Assert.Equal(4, moved.ColorIndex);
            Assert.Equal(32u, moved.PolicyFlags);
            manager.RestoreAt(original);
            Assert.Equal(3, manager.Version);
            Assert.False(manager.TryFindDistrictAt(new Vec2(65, 91), out _));
            Assert.True(manager.RemoveDistrict(id));
            Assert.Equal(4, manager.Version);
            Assert.False(manager.RemoveDistrict(id));
            manager.RestoreAt(moved);
            Assert.Equal(5, manager.Version);
            moved.Vertices[0] = default;
            Assert.True(manager.TryFindDistrictAt(new Vec2(65, 91), out found));
            Assert.Equal(id, found);
            Assert.True(manager.TryGetSnapshot(id, out var restored));
            Assert.Equal(64f, restored.Vertices[0].X);
            manager.RemoveDistrict(id);
            var next = manager.CreateDistrict("Next", 3, input);
            Assert.Equal(id.Index, next.Index);
            Assert.NotEqual(id, next);
            Assert.Throws<InvalidOperationException>(() => manager.RestoreAt(original));
            Assert.False(manager.TryGetSnapshot(id, out _));
        }

        [Fact]
        public void ConcaveAndConvexMembershipAgreesWithPolygonIncludingEdges()
        {
            Vec2[][] shapes = {Box(0,0),U(), new[] {new Vec2(0,0),new Vec2(9,0),new Vec2(9,2),
                new Vec2(2,2),new Vec2(2,9),new Vec2(0,9),new Vec2(0,0)}};
            foreach (var shape in shapes)
            {
                var manager = new DistrictManagerV2();
                var id = manager.CreateDistrict("Test", 0, shape);
                Assert.True(manager.TryGetSnapshot(id, out var d));
                Assert.True(Geometry2D.PointInPolygon(d.LabelAnchor, d.Vertices));
                Assert.Equal(shape.Length == 8 ? 52f : shape.Length == 7 ? 32f : 100f, d.Area);
                for (int x = -2; x < 24; x++)
                    for (int z = -2; z < 24; z++)
                    {
                        var p = new Vec2(x * .5f, z * .5f);
                        bool expected = Geometry2D.PointInPolygon(p, d.Vertices);
                        Assert.Equal(expected, manager.TryFindDistrictAt(p, out var found));
                        Assert.Equal(expected ? id : EntityId.Invalid, found);
                    }
            }
        }

        [Fact]
        public void SnapshotRestoresAnExactIdIntoAFreshManagerAndRebuildsGeometry()
        {
            var saved = new DistrictPolygon
            {
                Id = new EntityId(72, 3),
                Name = "Cảng",
                ColorIndex = 8,
                PolicyFlags = 3,
                Vertices = Box(25, 35)
            };
            var manager = new DistrictManagerV2();
            manager.RestoreAt(saved);

            var ids = new List<EntityId>();
            manager.CopyDistrictIds(ids);
            Assert.Equal(saved.Id, Assert.Single(ids));
            Assert.True(manager.TryGetSnapshot(saved.Id, out var restored));
            Assert.Equal(100f, restored.Area);
            Assert.Equal(25f, restored.Bounds.MinX);
            Assert.Equal(new Vec2(30, 40), restored.LabelAnchor);
            Assert.Equal(saved.PolicyFlags, restored.PolicyFlags);
            Assert.True(manager.TryFindDistrictAt(restored.LabelAnchor, out var found));
            Assert.Equal(saved.Id, found);
            Assert.Equal(1, manager.Version);
        }

        [Theory]
        [InlineData(float.NaN, 5)]
        [InlineData(5, float.PositiveInfinity)]
        public void NonFinitePointIsOutsideAnyDistrict(float x, float z)
        {
            var manager = new DistrictManagerV2();
            manager.CreateDistrict("Live", 1, Box(0, 0));
            Assert.False(manager.TryFindDistrictAt(new Vec2(x, z), out var found));
            Assert.Equal(EntityId.Invalid, found);
        }

        [Fact]
        public void InvalidEditsAreAtomicAndDoNotInvalidateMembershipCache()
        {
            var manager = new DistrictManagerV2();
            var id = manager.CreateDistrict("Live", 1, Box(0, 0));
            Vec2[][] invalid ={new[]{default(Vec2),new Vec2(1,1)},new[]{default(Vec2),new Vec2(1,1),new Vec2(2,2)},
                new[]{default(Vec2),new Vec2(5,4),new Vec2(0,3),new Vec2(3,0)},
                new[]{default(Vec2),new Vec2(3,0),new Vec2(1,0),new Vec2(2,4)}};
            foreach (var points in invalid)
            {
                Assert.False(manager.CreateDistrict("Bad", 0, points).IsValid);
                Assert.False(manager.UpdateBoundary(id, points));
                Assert.Equal(1, manager.Version);
                Assert.True(manager.TryFindDistrictAt(new Vec2(5, 5), out _));
            }
        }

        [Fact]
        public void OverlapUsesPolygonAndSelectionIsStableWithoutAllocations()
        {
            var manager = new DistrictManagerV2();
            var u = manager.CreateDistrict("U", 0, U());
            var b = manager.CreateDistrict("B", 1, Box(0, 0));
            var results = new List<EntityId>();
            manager.QueryDistrictsOverlapping(Obb2D.FromAngle(new Vec2(5, 7), 1, .5f, .66f), results);
            Assert.Equal(b, Assert.Single(results));
            manager.QueryDistrictsOverlapping(Obb2D.FromAngle(new Vec2(2, 6), 1, .5f, .66f), results);
            Assert.Equal(2, results.Count);
            Assert.Contains(u, results);
            var point = new Vec2(2, 6);
            for (int i = 0; i < 100; i++) manager.TryFindDistrictAt(point, out _);
            var found = EntityId.Invalid;
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2000; i++) manager.TryFindDistrictAt(point, out found);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.Equal(b, found);
            Assert.Equal(0, bytes);
        }

        [Fact]
        public void NewDistrictPoliciesAffectHappinessTaxesLandValueAndPolicyCosts()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var districts = new DistrictManagerV2(512);
            var dId = districts.CreateDistrict("Khu Công Nghệ", 1, new[]
            {
                new Vec2(40, 40), new Vec2(240, 40), new Vec2(240, 240), new Vec2(40, 240)
            });
            var a = new Vec3(60, 0, 120);
            var b = new Vec3(220, 0, 120);
            var road = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Avenue);
            // Add a highway nearby to create noise pollution for NoHeavyTraffic verification
            roads.AddEdge(roads.AddNode(new Vec3(60, 0, 95)), roads.AddNode(new Vec3(220, 0, 95)),
                CubicBezier3D.Line(new Vec3(60, 0, 95), new Vec3(220, 0, 95)), RoadKind.Highway);

            var buildings = new BuildingManagerV2(roads, terrain, 500000, districts: districts);
            RoadAccessPoint Access(float x) => new RoadAccessPoint
            {
                EdgeId = road, Distance = x - 60, Side = 1,
                RoadPoint = new Vec3(x, 0, 120), OutwardNormal = new Vec3(0, 0, 1)
            };
            var homeId = new EntityId(1, 1);
            var officeId = new EntityId(2, 1);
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
                Id = officeId, Type = CellType.Commercial, Model = BuildingModel.Office, Level = 2,
                Height = 14, Width = 12, Depth = 12, Position = new Vec3(140, 0, 132),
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
            // Utilities so all buildings stay powered/watered/sewered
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
            int baseHappiness = economy.Happiness;
            int baseCommercialTax = economy.Budget.CommercialTax;
            int baseIndustrialTax = economy.Budget.IndustrialTax;
            int basePoliciesCost = economy.Budget.Policies;
            float baseLand = economy.EffectiveLandValue(new Vec2(140, 132));
            Assert.Equal(0, basePoliciesCost);

            // 1. NoHeavyTraffic reduces residential pollution impact -> higher happiness
            Assert.True(districts.UpdateMetadata(dId, "Khu Công Nghệ", 1, (uint)CityPolicy.NoHeavyTraffic));
            economy.StepTick();
            Assert.True(economy.Happiness >= baseHappiness);
            Assert.True(buildings.TryGet(homeId, out var home));
            int happyNoHeavy = economy.HomeHappiness(home);

            // 2. A district without passenger service receives no bonus and pays no subsidy.
            Assert.True(districts.UpdateMetadata(dId, "Khu Công Nghệ", 1, (uint)CityPolicy.FreePublicTransit));
            economy.StepTick();
            Assert.Equal(baseHappiness, economy.HomeHappiness(home));
            Assert.Equal(0, economy.Budget.Policies);

            // 3. HighTechFocus adds +10 land value, +15% office/industrial tax, and policy upkeep cost
            Assert.True(districts.UpdateMetadata(dId, "Khu Công Nghệ", 1, (uint)CityPolicy.HighTechFocus));
            economy.StepTick();
            Assert.Equal(Math.Min(100f, baseLand + 10f), economy.EffectiveLandValue(new Vec2(140, 132)), 3);
            Assert.True(economy.Budget.CommercialTax > baseCommercialTax);
            Assert.True(economy.Budget.IndustrialTax > baseIndustrialTax);
            Assert.True(economy.Budget.Policies > 0);
            Assert.True(happyNoHeavy >= baseHappiness);
        }

        [Fact]
        public void NoHeavyTrafficReroutesThroughFreightTrucksButAllowsLocalDeliveries()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var districts = new DistrictManagerV2(512);

            // Direct corridor through center (z=100) and longer bypass corridor to the north (z=220)
            var nW = roads.AddNode(new Vec3(40, 0, 100));
            var nE = roads.AddNode(new Vec3(260, 0, 100));
            var nWN = roads.AddNode(new Vec3(40, 0, 220));
            var nEN = roads.AddNode(new Vec3(260, 0, 220));
            var nFarW = roads.AddNode(new Vec3(10, 0, 100));
            var nFarE = roads.AddNode(new Vec3(290, 0, 100));

            var startEdge = roads.AddEdge(nFarW, nW, CubicBezier3D.Line(new Vec3(10, 0, 100), new Vec3(40, 0, 100)), RoadKind.Street);
            var centerEdge = roads.AddEdge(nW, nE, CubicBezier3D.Line(new Vec3(40, 0, 100), new Vec3(260, 0, 100)), RoadKind.Street);
            var endEdge = roads.AddEdge(nE, nFarE, CubicBezier3D.Line(new Vec3(260, 0, 100), new Vec3(290, 0, 100)), RoadKind.Street);
            roads.AddEdge(nW, nWN, CubicBezier3D.Line(new Vec3(40, 0, 100), new Vec3(40, 0, 220)), RoadKind.Street);
            var bypassEdge = roads.AddEdge(nWN, nEN, CubicBezier3D.Line(new Vec3(40, 0, 220), new Vec3(260, 0, 220)), RoadKind.Street);
            roads.AddEdge(nEN, nE, CubicBezier3D.Line(new Vec3(260, 0, 220), new Vec3(260, 0, 100)), RoadKind.Street);

            // District covering ONLY the center direct edge (x in [80, 220], z in [60, 140])
            var restricted = districts.CreateDistrict("Khu Dân Cư", 2, new[]
            {
                new Vec2(80, 60), new Vec2(220, 60), new Vec2(220, 140), new Vec2(80, 140)
            }, (uint)CityPolicy.NoHeavyTraffic);
            Assert.True(restricted.IsValid);

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var vehicles = new VehicleSimulationV2(roads, lanes, signals);
            var trips = new AccessTrips(lanes, vehicles, districts);

            var fromOutside = new RoadAccessPoint { EdgeId = startEdge, Distance = 15, Side = 1, RoadPoint = new Vec3(25, 0, 100), OutwardNormal = new Vec3(0, 0, 1) };
            var toOutside = new RoadAccessPoint { EdgeId = endEdge, Distance = 15, Side = 1, RoadPoint = new Vec3(275, 0, 100), OutwardNormal = new Vec3(0, 0, 1) };
            var toInside = new RoadAccessPoint { EdgeId = centerEdge, Distance = 110, Side = 1, RoadPoint = new Vec3(150, 0, 100), OutwardNormal = new Vec3(0, 0, 1) };

            // Through-traffic freight avoids centerEdge and takes bypassEdge
            Assert.True(float.IsFinite(trips.Plan(fromOutside, toOutside, VehicleRole.Freight, out _, out _)));
            bool usedBypass = false, usedCenter = false;
            for (int i = 0; i < trips.Route.Count; i++)
            {
                var lid = trips.Route[i];
                if (lid.IsConnector) continue;
                var eid = lanes.EdgeLanes[lid.Index].EdgeId;
                if (eid == bypassEdge) usedBypass = true;
                if (eid == centerEdge) usedCenter = true;
            }
            Assert.True(usedBypass);
            Assert.False(usedCenter);

            // Local delivery whose destination IS inside the restricted district is still allowed directly on centerEdge
            Assert.True(float.IsFinite(trips.Plan(fromOutside, toInside, VehicleRole.Freight, out _, out _)));
            bool reachedCenter = false;
            for (int i = 0; i < trips.Route.Count; i++)
            {
                var lid = trips.Route[i];
                if (!lid.IsConnector && lanes.EdgeLanes[lid.Index].EdgeId == centerEdge) reachedCenter = true;
            }
            Assert.True(reachedCenter);
        }
    }
}
