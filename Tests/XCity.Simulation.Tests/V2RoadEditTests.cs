using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2RoadEditTests
    {
        private static Vec3 P(float x, float z) => new Vec3(x, 0, z);

        private static EntityId Edge(RoadNetworkV2 n, float x, float z, float u, float v, RoadKind kind = RoadKind.Street,
            bool gate = false)
        {
            var c = CubicBezier3D.Line(P(x, z), P(u, v));
            return n.AddEdge(n.AddNode(c.P0, false, gate), n.AddNode(c.P3), c, kind, RoadElevationMode.Ground);
        }

        [Fact]
        public void EditChangesKindAndFlagsAndUndoRestoresBoth()
        {
            var n = new RoadNetworkV2();
            var id = Edge(n, 20, 40, 180, 40);
            var flags = RoadEditFlags.SolidCenterLine | RoadEditFlags.NoLeftTurnEnd;
            Assert.True(RoadBuilderV2.TryEditEdge(n, id, RoadKind.Avenue, flags, out var undo, out var failure), failure.ToString());
            Assert.NotNull(undo);
            Assert.True(n.TryGetEdge(id, out var edited));
            Assert.Equal(RoadKind.Avenue, edited.Kind);
            Assert.Equal(flags, edited.EditFlags);
            Assert.True(undo.Undo());
            Assert.True(n.TryGetEdge(id, out var restored));
            Assert.Equal(RoadKind.Street, restored.Kind);
            Assert.Equal(RoadEditFlags.None, restored.EditFlags);
        }

        [Fact]
        public void UnchangedEditIsNoOpAndHighwayKindCannotBeSwapped()
        {
            var n = new RoadNetworkV2();
            var street = Edge(n, 20, 40, 180, 40);
            Assert.True(RoadBuilderV2.TryEditEdge(n, street, RoadKind.Street, RoadEditFlags.None, out var undo, out _));
            Assert.Null(undo);
            Assert.False(RoadBuilderV2.TryEditEdge(n, street, RoadKind.Highway, RoadEditFlags.None, out _, out var failure));
            Assert.Equal(RoadBuildFailure.InvalidUpgrade, failure);
            var highway = Edge(n, 20, 300, 400, 300, RoadKind.Highway);
            Assert.False(RoadBuilderV2.TryEditEdge(n, highway, RoadKind.Avenue, RoadEditFlags.None, out _, out _));
            Assert.True(RoadBuilderV2.TryEditEdge(n, highway, RoadKind.Highway, RoadEditFlags.SolidCenterLine, out undo, out _));
            Assert.NotNull(undo);
        }

        [Fact]
        public void MapGateAndHighwayAnchorsAreRecognised()
        {
            var n = new RoadNetworkV2();
            var gate = Edge(n, 0, 100, 120, 100, RoadKind.Street, true);
            var inner = Edge(n, 200, 200, 320, 200);
            var highway = Edge(n, 20, 400, 500, 400, RoadKind.Highway);
            Assert.True(RoadBuilderV2.IsMapGateEdge(n, gate));
            Assert.False(RoadBuilderV2.IsMapGateEdge(n, inner));
            var scratch = new List<EntityId>();
            Assert.True(RoadBuilderV2.TouchesHighway(n, default, highway, scratch));
            Assert.False(RoadBuilderV2.TouchesHighway(n, default, inner, scratch));
            n.TryGetEdge(highway, out var h);
            Assert.True(RoadBuilderV2.TouchesHighway(n, h.StartNode, default, scratch));
        }
    }
}
