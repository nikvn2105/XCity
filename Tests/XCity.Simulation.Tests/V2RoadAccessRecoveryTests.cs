using System;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2RoadAccessRecoveryTests
    {
        private static (ContinuousHeightmap Terrain, RoadNetworkV2 Roads, ZoneStripSystem Zones, BuildingManagerV2 Buildings, CityEconomyV2 Economy)
            CreateCoastalCity(float waterMinZ = 0f, float waterMaxZ = 280f)
        {
            var terrain = new ContinuousHeightmap(257, 4f); // 1024m x 1024m
            for (int x = 0; x < 257; x++)
            {
                for (int z = 0; z < 257; z++)
                {
                    float wz = z * 4f;
                    bool inWater = wz >= waterMinZ && wz <= waterMaxZ;
                    terrain.SetHeight(x * 257 + z, inWater ? -3f : 2f);
                }
            }
            var roads = new RoadNetworkV2(1024f);
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, 10_000_000, zones) { BypassPollutionSeparation = true };
            var economy = new CityEconomyV2(buildings);
            return (terrain, roads, zones, buildings, economy);
        }

        private static EntityId AddStreet(RoadNetworkV2 roads, Vec3 a, Vec3 b)
        {
            var n0 = roads.AddNode(a);
            var n1 = roads.AddNode(b);
            return roads.AddEdge(n0, n1, CubicBezier3D.Line(a, b), RoadKind.Street);
        }

        private static void PlacePowerAndWater(BuildingManagerV2 buildings, float xPower, float xWater, float zRoad, float zWaterPump)
        {
            Assert.True(buildings.TryPlaceManual(BuildingModel.CoalPlant, new Vec2(xPower, zRoad + 10f), 0f, 1f, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.LargeWaterPump, new Vec2(xWater, zWaterPump), 0f, 1f, out _));
        }

        [Fact]
        public void SplittingRoadInFrontOfVnRuralHomeReattachesAccessAndKeepsUtilities()
        {
            var (terrain, roads, _, buildings, economy) = CreateCoastalCity(0f, 264f);
            var mainEdge = AddStreet(roads, new Vec3(100f, 2f, 300f), new Vec3(500f, 2f, 300f));
            PlacePowerAndWater(buildings, 140f, 200f, 300f, 278f);

            // Place VnRuralHome on the south side (+Z) of the street around x = 300.
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnRuralHome, new Vec2(300f, 310f), 0f, 1f, out var placed));
            var homeId = placed.BuildingId;
            Assert.Equal(mainEdge, buildings.GetSimulationRef(homeId).Access.EdgeId);

            economy.Utilities.RefreshUtilities(12);
            ref var before = ref buildings.GetSimulationRef(homeId);
            Assert.NotEqual(0, before.NetworkId);
            Assert.True(before.Powered);
            Assert.True(before.Watered);

            // Split mainEdge right in front of VnRuralHome by building a T-junction going south (+Z) at x = 360
            // or north/south along the street right in front of the home.
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(new Vec3(300f, 2f, 300f), new Vec3(300f, 2f, 286f)),
                Kind = RoadKind.Street,
                StartSplitEdge = mainEdge,
                Budget = economy.Money
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, terrain, request, out var plan), plan.Failure.ToString());
            Assert.True(economy.TryBuildRoad(plan));
            Assert.False(roads.TryGetEdge(mainEdge, out _)); // Original edge was replaced by split edges.

            // Refresh utilities and verify automatic reattachment & utility continuity.
            economy.Utilities.RefreshUtilities(12);
            ref var after = ref buildings.GetSimulationRef(homeId);
            Assert.True(after.Access.IsValid);
            Assert.NotEqual(mainEdge, after.Access.EdgeId);
            Assert.True(roads.TryGetEdge(after.Access.EdgeId, out _));
            Assert.NotEqual(0, after.NetworkId);
            Assert.True(after.Powered);
            Assert.True(after.Watered);
        }

        [Fact]
        public void BulldozingAndRebuildingRoadReconnectsBuildingAccessAndUtilities()
        {
            var (_, roads, _, buildings, economy) = CreateCoastalCity(0f, 264f);
            // Build utility feeder segment + separate frontage segment joined at a shared node.
            var n0 = roads.AddNode(new Vec3(100f, 2f, 300f));
            var n1 = roads.AddNode(new Vec3(260f, 2f, 300f));
            var n2 = roads.AddNode(new Vec3(460f, 2f, 300f));
            roads.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(100f, 2f, 300f), new Vec3(260f, 2f, 300f)), RoadKind.Street);
            var frontage = roads.AddEdge(n1, n2, CubicBezier3D.Line(new Vec3(260f, 2f, 300f), new Vec3(460f, 2f, 300f)), RoadKind.Street);
            PlacePowerAndWater(buildings, 140f, 200f, 300f, 278f);

            Assert.True(buildings.TryPlaceManual(BuildingModel.VnRuralHome, new Vec2(350f, 310f), 0f, 1f, out var placed));
            var homeId = placed.BuildingId;
            economy.Utilities.RefreshUtilities(12);
            Assert.NotEqual(0, buildings.GetSimulationRef(homeId).NetworkId);
            Assert.True(buildings.GetSimulationRef(homeId).Powered);
            Assert.True(buildings.GetSimulationRef(homeId).Watered);

            // Bulldoze the frontage road in front of the home.
            Assert.True(roads.RemoveEdge(frontage, pruneOrphanNodes: false));
            economy.Utilities.RefreshUtilities(12);
            ref var disconnected = ref buildings.GetSimulationRef(homeId);
            Assert.False(disconnected.Access.IsValid);
            Assert.Equal(0, disconnected.NetworkId);
            Assert.False(disconnected.Powered);
            Assert.False(disconnected.Watered);

            // Rebuild the road along the same corridor connected to n1.
            var rebuilt = roads.AddEdge(n1, n2, CubicBezier3D.Line(new Vec3(260f, 2f, 300f), new Vec3(460f, 2f, 300f)), RoadKind.Street);
            economy.Utilities.RefreshUtilities(12);
            ref var reconnected = ref buildings.GetSimulationRef(homeId);
            Assert.True(reconnected.Access.IsValid);
            Assert.Equal(rebuilt, reconnected.Access.EdgeId);
            Assert.NotEqual(0, reconnected.NetworkId);
            Assert.True(reconnected.Powered);
            Assert.True(reconnected.Watered);
        }

        [Theory]
        [InlineData(BuildingModel.VnIndustrialComplex)]
        [InlineData(BuildingModel.VnMegaUrban)]
        public void LargeBuildingsConnectToUtilitiesEvenWhenCenterExceeds24mFromRoad(BuildingModel model)
        {
            var (_, roads, _, buildings, economy) = CreateCoastalCity(0f, 264f);
            AddStreet(roads, new Vec3(60f, 2f, 300f), new Vec3(760f, 2f, 300f));
            PlacePowerAndWater(buildings, 100f, 180f, 300f, 278f);

            Assert.True(buildings.TryPlaceManual(model, new Vec2(450f, 310f), 0f, 1f, out var placed));
            var id = placed.BuildingId;

            // Verify center is genuinely > 24m from road centerline (z = 300).
            ref var entity = ref buildings.GetSimulationRef(id);
            Assert.True(MathF.Abs(entity.Footprint.Center.Z - 300f) > 24f);

            // Simulate stale/cleared Access (e.g., after road replacement or before reattach).
            entity.Access = default;
            var nExtra = roads.AddNode(new Vec3(800f, 2f, 300f));
            Assert.True(nExtra.IsValid);

            economy.Utilities.RefreshUtilities(12);
            ref var refreshed = ref buildings.GetSimulationRef(id);
            Assert.True(refreshed.Access.IsValid);
            Assert.NotEqual(0, refreshed.NetworkId);
            Assert.True(refreshed.Powered);
            Assert.True(refreshed.Watered);
        }

        [Fact]
        public void CargoPortAdjacentToRoadConnectsToUtilitiesBeyond24mCenterDistance()
        {
            var (_, roads, _, buildings, economy) = CreateCoastalCity(560f, 1024f);
            // Road parallel to the shoreline at z = 492; river starts at z >= 560.
            // CargoPort is 128m wide x 64m deep (HalfDepth = 32m > 24m).
            var nWest = roads.AddNode(new Vec3(100f, 2f, 492f));
            var nMain = roads.AddNode(new Vec3(220f, 2f, 492f));
            var nEast = roads.AddNode(new Vec3(700f, 2f, 492f));
            var nShore = roads.AddNode(new Vec3(220f, 2f, 542f));
            roads.AddEdge(nWest, nMain, CubicBezier3D.Line(new Vec3(100f, 2f, 492f), new Vec3(220f, 2f, 492f)), RoadKind.Street);
            roads.AddEdge(nMain, nEast, CubicBezier3D.Line(new Vec3(220f, 2f, 492f), new Vec3(700f, 2f, 492f)), RoadKind.Street);
            roads.AddEdge(nMain, nShore, CubicBezier3D.Line(new Vec3(220f, 2f, 492f), new Vec3(220f, 2f, 542f)), RoadKind.Street);
            Assert.True(buildings.TryPlaceManual(BuildingModel.CoalPlant, new Vec2(140f, 480f), 0f, 1f, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.LargeWaterPump, new Vec2(252f, 544f), 0f, 1f, out _));

            // Restore a CargoPort sitting right against the road curb (center at z = 530 => 38m from road centerline, > 24m).
            var portId = new EntityId(99, 1);
            var center = new Vec2(450f, 530f);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = portId,
                Model = BuildingModel.CargoPort,
                Type = CellType.CivicService,
                Position = new Vec3(center.X, 2f, center.Z),
                Width = 128f,
                Depth = 64f,
                Height = 14f,
                Level = 1,
                Footprint = Obb2D.FromAngle(center, 64f, 32f, 0f),
                Access = default // No road access attached yet.
            });

            Assert.True(MathF.Abs(center.Z - 492f) > 24f);
            economy.Utilities.RefreshUtilities(12);

            ref var port = ref buildings.GetSimulationRef(portId);
            Assert.NotEqual(0, port.NetworkId);
            Assert.True(port.Powered);
            Assert.True(port.Watered);
        }

        [Fact]
        public void BuildingFarFromRoadRemainsDisconnectedWithNoFalsePositive()
        {
            var (_, roads, _, buildings, economy) = CreateCoastalCity(0f, 264f);
            AddStreet(roads, new Vec3(100f, 2f, 300f), new Vec3(500f, 2f, 300f));
            PlacePowerAndWater(buildings, 140f, 200f, 300f, 278f);

            // Place a building whose footprint edge is > 30m away from the road (road at z=300, halfWidth ~4-6m;
            // building center at z=360, HalfDepth=12m => front edge at z=348, > 40m from curb).
            var remoteId = new EntityId(101, 1);
            var center = new Vec2(320f, 360f);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = remoteId,
                Model = BuildingModel.VnRuralHome,
                Type = CellType.Residential,
                Position = new Vec3(center.X, 2f, center.Z),
                Width = 24f,
                Depth = 24f,
                Height = 6f,
                Level = 1,
                Footprint = Obb2D.FromAngle(center, 12f, 12f, 0f),
                Access = default
            });

            economy.Utilities.RefreshUtilities(12);
            ref var remote = ref buildings.GetSimulationRef(remoteId);
            Assert.False(remote.Access.IsValid);
            Assert.Equal(0, remote.NetworkId);
            Assert.False(remote.Powered);
            Assert.False(remote.Watered);
        }
    }
}
