using System;
using System.Collections.Generic;
using Xunit;
using XCity.V2;

namespace XCity.Simulation.Tests
{
    public sealed class V2EasyInterchangePlacementTests
    {
        [Fact]
        public void SnapInterchangePlacement_SnapsAndWeldsTrumpetToOpenHighwayStub()
        {
            var terrain = new ContinuousHeightmap(257, 4); // 1024m x 1024m flat land
            var network = new RoadNetworkV2(terrain.WorldSize);

            // Build an existing E-W highway ending at an open stub (360, 512).
            EntityId stubNode = default;
            EntityId startNode = default;
            network.Execute(n =>
            {
                startNode = n.AddNode(new Vec3(160f, 0f, 512f));
                stubNode = n.AddNode(new Vec3(360f, 0f, 512f));
                n.AddEdge(startNode, stubNode, CubicBezier3D.Line(new Vec3(160f, 0f, 512f), new Vec3(360f, 0f, 512f)),
                    RoadKind.Highway, RoadElevationMode.Ground);
            });

            // Tap 18m away from the stub (simulating phone touch).
            var tapPoint = new Vec2(375f, 522f);
            RoadBuilderV2.SnapInterchangePlacement(network, terrain, isCloverleaf: false,
                tapPoint, currentYawRad: 0.2f, out var snappedCenter, out float snappedYaw, out bool snappedToRoad);

            Assert.True(snappedToRoad);
            Assert.True(RoadBuilderV2.TryPlaceTrumpetInterchange(network, terrain, snappedCenter, snappedYaw,
                quoteOnly: false, out var plan, out var undo), plan.Failure.ToString());
            Assert.NotNull(undo);

            // Stub node must be reused (welded) rather than duplicated: original 2 nodes + 7 new = 9 total.
            Assert.Equal(9, network.NodeCount);
            Assert.Equal(11, network.EdgeCount);

            var connected = new List<EntityId>();
            network.GetConnectedEdges(stubNode, connected);
            Assert.Equal(2, connected.Count);

            // Undo must cleanly remove the interchange while keeping the original highway stub intact.
            Assert.True(undo.Undo());
            Assert.Equal(2, network.NodeCount);
            Assert.Equal(1, network.EdgeCount);
            Assert.True(network.TryGetNode(stubNode, out _));
        }

        [Fact]
        public void SnapInterchangePlacement_SnapsAndWeldsCloverleafToDiagonalHighwayStub()
        {
            var terrain = new ContinuousHeightmap(385, 4); // 1536m x 1536m flat land
            var network = new RoadNetworkV2(terrain.WorldSize);

            // Diagonal highway at 30 degrees ending at (500, 500).
            float angle = 30f * MathF.PI / 180f;
            float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
            var startPos = new Vec3(500f - 200f * cos, 0f, 500f - 200f * sin);
            var stubPos = new Vec3(500f, 0f, 500f);
            EntityId stubNode = default;
            network.Execute(n =>
            {
                var a = n.AddNode(startPos);
                stubNode = n.AddNode(stubPos);
                n.AddEdge(a, stubNode, CubicBezier3D.Line(startPos, stubPos), RoadKind.Highway, RoadElevationMode.Ground);
            });

            // Tap 20m near the diagonal stub.
            var tapPoint = new Vec2(512f, 516f);
            RoadBuilderV2.SnapInterchangePlacement(network, terrain, isCloverleaf: true,
                tapPoint, currentYawRad: 0f, out var snappedCenter, out float snappedYaw, out bool snappedToRoad);

            Assert.True(snappedToRoad);
            Assert.True(RoadBuilderV2.TryPlaceCloverleafInterchange(network, terrain, snappedCenter, snappedYaw,
                quoteOnly: false, out var plan, out var undo), plan.Failure.ToString());
            Assert.NotNull(undo);

            // Original 2 nodes + 15 new (1 welded) = 17 total; 1 + 22 = 23 edges.
            Assert.Equal(17, network.NodeCount);
            Assert.Equal(23, network.EdgeCount);

            var connected = new List<EntityId>();
            network.GetConnectedEdges(stubNode, connected);
            Assert.Equal(2, connected.Count);
        }

        [Fact]
        public void SnapInterchangePlacement_AlignsYawToNearbyHighwayAxisInOpenLand()
        {
            var terrain = new ContinuousHeightmap(257, 4);
            var network = new RoadNetworkV2(terrain.WorldSize);

            // Highway angled at 25 degrees passing near (500, 500), with endpoints far away (> 200m).
            float highwayAngle = 25f * MathF.PI / 180f;
            float cos = MathF.Cos(highwayAngle), sin = MathF.Sin(highwayAngle);
            var p0 = new Vec3(500f - 300f * cos, 0f, 500f - 300f * sin);
            var p1 = new Vec3(500f + 300f * cos, 0f, 500f + 300f * sin);
            network.Execute(n =>
            {
                var a = n.AddNode(p0);
                var b = n.AddNode(p1);
                n.AddEdge(a, b, CubicBezier3D.Line(p0, p1), RoadKind.Highway, RoadElevationMode.Ground);
            });

            // Tap 55m perpendicular to the highway (within 70m axis-align radius, far from any stub).
            var rawCenter = new Vec2(500f - 55f * sin, 500f + 55f * cos);
            RoadBuilderV2.SnapInterchangePlacement(network, terrain, isCloverleaf: false,
                rawCenter, currentYawRad: 0f, out var snappedCenter, out float snappedYaw, out bool snappedToRoad);

            Assert.False(snappedToRoad);
            Assert.Equal(rawCenter.X, snappedCenter.X, 3);
            Assert.Equal(rawCenter.Z, snappedCenter.Z, 3);

            // Should align parallel to highwayAngle (25 deg).
            float diff = MathF.Abs(MathF.Sin(snappedYaw - highwayAngle));
            Assert.True(diff < 0.01f, $"Expected yaw aligned with {highwayAngle:0.###}, got {snappedYaw:0.###}");

            // With currentYawRad near 115 deg (highwayAngle + 90 deg), should snap to the perpendicular 90 deg increment.
            float nearPerp = highwayAngle + MathF.PI * 0.5f + 0.12f;
            RoadBuilderV2.SnapInterchangePlacement(network, terrain, isCloverleaf: false,
                rawCenter, currentYawRad: nearPerp, out _, out float snappedPerpYaw, out bool snappedPerpRoad);
            Assert.False(snappedPerpRoad);
            float perpDiff = MathF.Abs(MathF.Sin(snappedPerpYaw - (highwayAngle + MathF.PI * 0.5f)));
            Assert.True(perpDiff < 0.01f, $"Expected 90-deg increment alignment, got {snappedPerpYaw:0.###}");
        }

        [Fact]
        public void ElevatedInterchangeRampsMayCrossWaterWhileGroundLegsStillRequireLand()
        {
            var terrain = new ContinuousHeightmap(257, 4); // 1024m x 1024m
            var center = new Vec2(512f, 512f);

            // Carve a water channel strictly under the elevated Trumpet south loop (z around 450..480, x around 530..570)
            // while keeping the ground E-W highway (z == 512) completely on dry land.
            int res = terrain.VertexResolution;
            for (int x = 132; x <= 145; x++)
            {
                for (int z = 112; z <= 120; z++)
                {
                    terrain.SetHeight(x * res + z, -3f);
                }
            }

            var network = new RoadNetworkV2(terrain.WorldSize);
            Assert.True(RoadBuilderV2.TryPlaceTrumpetInterchange(network, terrain, center, 0f, true, out var quote),
                quote.Failure.ToString());
            Assert.True(quote.IsValid);

            // Now carve water directly under the ground E-W highway (z == 512 -> vertex z == 128) -> must be rejected.
            for (int x = 125; x <= 132; x++)
            {
                for (int z = 126; z <= 130; z++)
                {
                    terrain.SetHeight(x * res + z, -3f);
                }
            }

            Assert.False(RoadBuilderV2.TryPlaceTrumpetInterchange(network, terrain, center, 0f, true, out var blocked));
            Assert.Equal(RoadBuildFailure.ObstacleBlocked, blocked.Failure);
        }

        [Fact]
        public void FindNearestRoundaboutJunction_SnapsGenerouslyAndPreValidates()
        {
            var network = new RoadNetworkV2(1024f);
            EntityId junction = default;
            EntityId deg2Node = default;
            network.Execute(n =>
            {
                junction = n.AddNode(new Vec3(500f, 0f, 500f));
                var north = n.AddNode(new Vec3(500f, 0f, 560f));
                var east = n.AddNode(new Vec3(560f, 0f, 500f));
                var west = n.AddNode(new Vec3(440f, 0f, 500f));
                deg2Node = n.AddNode(new Vec3(508f, 0f, 500f)); // closer to tap point, but only degree 2
                var farEast = n.AddNode(new Vec3(590f, 0f, 500f));

                n.AddEdge(junction, north, CubicBezier3D.Line(new Vec3(500f, 0f, 500f), new Vec3(500f, 0f, 560f)), RoadKind.Street, RoadElevationMode.Ground);
                n.AddEdge(junction, west, CubicBezier3D.Line(new Vec3(500f, 0f, 500f), new Vec3(440f, 0f, 500f)), RoadKind.Street, RoadElevationMode.Ground);
                n.AddEdge(junction, east, CubicBezier3D.Line(new Vec3(500f, 0f, 500f), new Vec3(560f, 0f, 500f)), RoadKind.Street, RoadElevationMode.Ground);
                n.AddEdge(deg2Node, farEast, CubicBezier3D.Line(new Vec3(508f, 0f, 500f), new Vec3(590f, 0f, 500f)), RoadKind.Street, RoadElevationMode.Ground);
                var south2 = n.AddNode(new Vec3(508f, 0f, 450f));
                n.AddEdge(deg2Node, south2, CubicBezier3D.Line(new Vec3(508f, 0f, 500f), new Vec3(508f, 0f, 450f)), RoadKind.Street, RoadElevationMode.Ground);
            });

            // Tap 18m away (closer to deg2Node than junction), should prefer the degree-3 junction!
            var tap = new Vec2(515f, 510f);
            Assert.True(RoadBuilderV2.FindNearestRoundaboutJunction(network, tap, RoadBuilderV2.RoundaboutTouchSnapRadius, out var found));
            Assert.Equal(junction, found);

            // Pre-validation succeeds for Small (14m), Medium (20m), and Large (28m) on 60m arms.
            Assert.True(RoadBuilderV2.CanConvertJunctionToRoundabout(network, junction, RoadBuilderV2.RoundaboutSmallRadius, out var f1), f1.ToString());
            Assert.True(RoadBuilderV2.CanConvertJunctionToRoundabout(network, junction, RoadBuilderV2.RoundaboutMediumRadius, out var f2), f2.ToString());
            Assert.True(RoadBuilderV2.CanConvertJunctionToRoundabout(network, junction, RoadBuilderV2.RoundaboutLargeRadius, out var f3), f3.ToString());

            // Degree-2 node fails pre-validation cleanly.
            Assert.False(RoadBuilderV2.CanConvertJunctionToRoundabout(network, deg2Node, RoadBuilderV2.RoundaboutSmallRadius, out var fDeg2));
            Assert.Equal(RoadBuildFailure.InvalidTarget, fDeg2);
        }
    }
}
