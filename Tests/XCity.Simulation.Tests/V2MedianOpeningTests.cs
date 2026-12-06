using System;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2MedianOpeningTests
    {
        private static (RoadNetworkV2 Net, EntityId EdgeId) MakeStraightRoad(float length, RoadKind kind, byte laneFlags = 0)
        {
            var net = new RoadNetworkV2(512f, 16f);
            var a = net.AddNode(new Vec3(100f, 0f, 100f));
            var b = net.AddNode(new Vec3(100f + length, 0f, 100f));
            var edge = net.AddEdge(a, b, CubicBezier3D.Line(new Vec3(100f, 0f, 100f), new Vec3(100f + length, 0f, 100f)),
                kind, RoadElevationMode.Ground, laneFlags);
            return (net, edge);
        }

        [Fact]
        public void OpenMedianOn120mAvenueCreatesCentered16mCutoutWithUndoRedoAndUTurnLanes()
        {
            var (net, avenue) = MakeStraightRoad(120f, RoadKind.Avenue);

            Assert.True(net.TryGetEdge(avenue, out var before));
            Assert.False(before.OpenMedian);
            Assert.False(RoadProfile.TryGetMedianOpeningSpan(before, 0f, 0f, out _, out _));

            // Default closed median has no U-turn connectors on an isolated segment.
            var closedGraph = new LaneGraph();
            closedGraph.Build(net);
            Assert.Empty(closedGraph.Connectors);

            // Open median U-turn bay.
            Assert.True(net.TrySetMedianOpen(avenue, true));
            Assert.True(net.TryGetEdge(avenue, out var opened));
            Assert.True(opened.OpenMedian);

            // Exact 16m cutout centered at 60m on the 120m segment -> [52m .. 68m].
            Assert.True(RoadProfile.TryGetMedianOpeningSpan(opened, 0f, 0f, out float cutStart, out float cutEnd));
            Assert.Equal(52f, cutStart, 3);
            Assert.Equal(68f, cutEnd, 3);
            Assert.Equal(RoadProfile.MedianOpeningLength, cutEnd - cutStart, 3);

            // LaneGraph emits 2 valid U-turn connectors (both directions) centered on the 16m opening.
            var openGraph = new LaneGraph();
            openGraph.Build(net);
            Assert.Equal(2, openGraph.Connectors.Count);

            bool hasFwdToRev = false, hasRevToFwd = false;
            foreach (var conn in openGraph.Connectors)
            {
                Assert.True(float.IsFinite(conn.Length) && conn.Length > 1f);
                var fromLane = openGraph.EdgeLanes[conn.Incoming.Index];
                var toLane = openGraph.EdgeLanes[conn.Outgoing.Index];
                Assert.Equal(avenue, fromLane.EdgeId);
                Assert.Equal(avenue, toLane.EdgeId);
                Assert.NotEqual(fromLane.Forward, toLane.Forward);

                openGraph.SampleLane(conn.Id, conn.Length * 0.5f, out var midPos, out var midTan);
                Assert.True(float.IsFinite(midPos.X) && float.IsFinite(midPos.Y) && float.IsFinite(midPos.Z));
                Assert.True(float.IsFinite(midTan.X) && float.IsFinite(midTan.Y) && float.IsFinite(midTan.Z));
                // Apex stays well within the 16m opening bay [152 .. 168] along X.
                Assert.InRange(midPos.X, 152f, 168f);

                if (fromLane.Forward && !toLane.Forward) hasFwdToRev = true;
                if (!fromLane.Forward && toLane.Forward) hasRevToFwd = true;
            }
            Assert.True(hasFwdToRev);
            Assert.True(hasRevToFwd);

            // Undo & Redo cleanly restore and re-apply OpenMedian.
            Assert.True(net.Undo());
            Assert.True(net.TryGetEdge(avenue, out var undone));
            Assert.False(undone.OpenMedian);

            Assert.True(net.Redo());
            Assert.True(net.TryGetEdge(avenue, out var redone));
            Assert.True(redone.OpenMedian);
        }

        [Fact]
        public void ShortDividedSegmentOpensFullUsableSpan()
        {
            var (net, avenue) = MakeStraightRoad(18f, RoadKind.Avenue);
            Assert.True(net.TrySetMedianOpen(avenue, true));
            Assert.True(net.TryGetEdge(avenue, out var edge));
            Assert.True(RoadProfile.TryGetMedianOpeningSpan(edge, 1f, 1f, out float cutStart, out float cutEnd));
            Assert.Equal(1f, cutStart, 3);
            Assert.Equal(17f, cutEnd, 3);
        }

        [Theory]
        [InlineData(RoadKind.Street)]
        [InlineData(RoadKind.Boulevard)]
        [InlineData(RoadKind.OneWay)]
        [InlineData(RoadKind.Pedestrian)]
        public void OpenMedianIsRejectedOnUndividedRoads(RoadKind kind)
        {
            var (net, edgeId) = MakeStraightRoad(80f, kind);
            Assert.False(net.TrySetMedianOpen(edgeId, true));
            Assert.True(net.TryGetEdge(edgeId, out var edge));
            Assert.False(edge.OpenMedian);
        }

        [Fact]
        public void OpenMedianPersistsThroughCitySnapshotV2AndClearsWhenDowngradedToStreet()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic);
            var a = city.Roads.AddNode(new Vec3(100f, 0f, 100f));
            var b = city.Roads.AddNode(new Vec3(220f, 0f, 100f));
            var avenue = city.Roads.AddEdge(a, b, CubicBezier3D.Line(new Vec3(100f, 0f, 100f), new Vec3(220f, 0f, 100f)),
                RoadKind.Avenue);

            Assert.True(city.Roads.TrySetMedianOpen(avenue, true));

            var snapshot = CitySnapshotV2.Capture(city);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));

            Assert.True(restored.Roads.TryGetEdge(avenue, out var loaded));
            Assert.True(loaded.OpenMedian);
            Assert.True((loaded.EditFlags & RoadEditFlags.OpenMedian) != 0);

            // Downgrading Avenue to undivided 2-lane Street automatically strips OpenMedian.
            Assert.True(RoadBuilderV2.TryEditEdge(restored.Roads, avenue, RoadKind.Street, 0, loaded.EditFlags, out _, out _));
            Assert.True(restored.Roads.TryGetEdge(avenue, out var downgraded));
            Assert.False(downgraded.OpenMedian);
        }
    }
}
