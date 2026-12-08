using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2RoadRouteAndSpanEditTests
    {
        private static (RoadNetworkV2 Roads, CityEconomyV2 Economy) MakeCity()
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, 1_000_000, zones, districts, sandbox: false);
            return (roads, new CityEconomyV2(buildings, districts, seed: 7));
        }

        private static EntityId Edge(RoadNetworkV2 roads, EntityId a, EntityId b, RoadKind kind = RoadKind.Avenue)
        {
            roads.TryGetNode(a, out var na);
            roads.TryGetNode(b, out var nb);
            return roads.AddEdge(a, b, CubicBezier3D.Line(na.Position, nb.Position), kind, RoadElevationMode.Ground, 0);
        }

        [Fact]
        public void TraceRoadRoute_FollowsStraightSameKindEdges_AndStopsAtSharpTurnsOrKindChange()
        {
            var (roads, _) = MakeCity();
            var n0 = roads.AddNode(new Vec3(100, 0, 200));
            var n1 = roads.AddNode(new Vec3(160, 0, 200));
            var n2 = roads.AddNode(new Vec3(220, 0, 210)); // ~9.5° bend: still the same route
            var n3 = roads.AddNode(new Vec3(280, 0, 210));
            var side = roads.AddNode(new Vec3(160, 0, 260)); // 90° cross street at n1
            var tail = roads.AddNode(new Vec3(340, 0, 210)); // kind change after n3
            var e0 = Edge(roads, n0, n1);
            var e1 = Edge(roads, n2, n1); // reversed orientation must not break the walk
            var e2 = Edge(roads, n2, n3);
            var cross = Edge(roads, n1, side);
            var street = Edge(roads, n3, tail, RoadKind.Street);

            var route = RoadBuilderV2.TraceRoadRoute(roads, e1);
            // Ordered end to end; the direction follows the start edge's own orientation.
            if (route[0] != e0) route.Reverse();
            Assert.Equal(new[] { e0, e1, e2 }, route);
            Assert.DoesNotContain(cross, route);
            Assert.DoesNotContain(street, route);
            Assert.Equal(new[] { cross }, RoadBuilderV2.TraceRoadRoute(roads, cross));
        }

        [Fact]
        public void TryEditRoadRoute_CopiesOnlyCorridorFlags_AndUndoesAsOneStep()
        {
            var (roads, economy) = MakeCity();
            var n0 = roads.AddNode(new Vec3(100, 0, 200));
            var n1 = roads.AddNode(new Vec3(160, 0, 200));
            var n2 = roads.AddNode(new Vec3(220, 0, 200));
            var e0 = Edge(roads, n0, n1);
            var e1 = Edge(roads, n1, n2);
            Assert.True(roads.TryGetEdge(e1, out var before));
            before.EditFlags = RoadEditFlags.StopSignEnd;
            roads.UpdateEdge(before);

            var route = RoadBuilderV2.TraceRoadRoute(roads, e0);
            var wanted = RoadEditFlags.BusLane | RoadEditFlags.SolidCenterLine | RoadEditFlags.NoLeftTurnStart;
            Assert.True(economy.TryEditRoadRoute(route, RoadKind.Avenue, 0, wanted, out var undo, out var redo, out var failure), failure.ToString());

            Assert.True(roads.TryGetEdge(e0, out var a));
            Assert.True(roads.TryGetEdge(e1, out var b));
            Assert.Equal(RoadEditFlags.BusLane | RoadEditFlags.SolidCenterLine, a.EditFlags); // junction-end flag not copied
            Assert.Equal(RoadEditFlags.BusLane | RoadEditFlags.SolidCenterLine | RoadEditFlags.StopSignEnd, b.EditFlags);

            Assert.True(undo());
            Assert.True(roads.TryGetEdge(e0, out a));
            Assert.True(roads.TryGetEdge(e1, out b));
            Assert.Equal(RoadEditFlags.None, a.EditFlags);
            Assert.Equal(RoadEditFlags.StopSignEnd, b.EditFlags);
            Assert.True(redo());
            Assert.True(roads.TryGetEdge(e0, out a));
            Assert.Equal(RoadEditFlags.BusLane | RoadEditFlags.SolidCenterLine, a.EditFlags);
        }

        [Fact]
        public void TryEditRoadSpan_SplitsMiddlePiece_OpensMedianAlongWholePiece_AndUndoes()
        {
            var (roads, economy) = MakeCity();
            var n0 = roads.AddNode(new Vec3(100, 0, 200));
            var n1 = roads.AddNode(new Vec3(220, 0, 200));
            var avenue = Edge(roads, n0, n1);
            Assert.True(roads.TryGetEdge(avenue, out var original));
            original.EditFlags = RoadEditFlags.StopSignStart | RoadEditFlags.StopSignEnd;
            roads.UpdateEdge(original);
            int edgesBefore = roads.EdgeCount;

            Assert.True(economy.TryEditRoadSpan(avenue, 30f, 70f, RoadKind.Avenue, 0, RoadEditFlags.OpenMedian,
                out var undo, out var redo, out var piece, out var failure), failure.ToString());
            Assert.Equal(edgesBefore + 2, roads.EdgeCount);
            Assert.True(roads.TryGetEdge(piece, out var mid));
            Assert.Equal(40f, mid.Length, 1);
            Assert.Equal(RoadEditFlags.OpenMedian | RoadEditFlags.OpenMedianFull, mid.EditFlags); // no stop signs mid-road
            Assert.True(RoadProfile.TryGetMedianOpeningSpan(mid, 0f, 0f, out float cutStart, out float cutEnd));
            Assert.Equal(0f, cutStart, 3);
            Assert.Equal(mid.Length, cutEnd, 3);

            Assert.True(undo());
            Assert.Equal(edgesBefore, roads.EdgeCount);
            Assert.True(roads.TryGetEdge(avenue, out var restored));
            Assert.Equal(RoadEditFlags.StopSignStart | RoadEditFlags.StopSignEnd, restored.EditFlags);
            Assert.True(redo());
            Assert.Equal(edgesBefore + 2, roads.EdgeCount);
        }

        [Fact]
        public void TrySplitEdgeSpan_SnapsNearEndsAndReturnsWholeEdgeWithoutRecord()
        {
            var (roads, _) = MakeCity();
            var n0 = roads.AddNode(new Vec3(100, 0, 200));
            var n1 = roads.AddNode(new Vec3(200, 0, 200));
            var e = Edge(roads, n0, n1);
            Assert.True(RoadBuilderV2.TrySplitEdgeSpan(roads, e, 3f, 96f, out var whole, out var none));
            Assert.Equal(e, whole);
            Assert.Null(none);
            Assert.True(RoadBuilderV2.TrySplitEdgeSpan(roads, e, 2f, 50f, out var head, out var record));
            Assert.NotNull(record);
            Assert.True(roads.TryGetEdge(head, out var piece));
            Assert.Equal(50f, piece.Length, 1);
            Assert.Equal(n0, piece.StartNode);
        }

        [Fact]
        public void ClosingOrDowngradingClearsFullMedianOpening()
        {
            var (roads, _) = MakeCity();
            var n0 = roads.AddNode(new Vec3(100, 0, 200));
            var n1 = roads.AddNode(new Vec3(200, 0, 200));
            var e = Edge(roads, n0, n1);
            Assert.True(roads.TryGetEdge(e, out var edge));
            edge.EditFlags = RoadEditFlags.OpenMedian | RoadEditFlags.OpenMedianFull;
            roads.UpdateEdge(edge);
            Assert.True(roads.TrySetMedianOpen(e, false));
            Assert.True(roads.TryGetEdge(e, out edge));
            Assert.Equal(RoadEditFlags.None, edge.EditFlags);

            edge.EditFlags = RoadEditFlags.OpenMedian | RoadEditFlags.OpenMedianFull;
            roads.UpdateEdge(edge);
            Assert.True(RoadBuilderV2.TryEditEdge(roads, e, RoadKind.Street, edge.EditFlags, out _, out var failure), failure.ToString());
            Assert.True(roads.TryGetEdge(e, out edge));
            Assert.Equal(RoadEditFlags.None, edge.EditFlags & (RoadEditFlags.OpenMedian | RoadEditFlags.OpenMedianFull));
        }
    }
}
