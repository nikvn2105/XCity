using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2RoadSnapEndpointRegressionTests
    {
        [Theory]
        [InlineData(100)]
        [InlineData(104)]
        public void OverlappingAvenueCapsPickTheTappedTerminal(float x)
        {
            var network = new RoadNetworkV2();
            var west = new Vec3(100, 0, 100);
            var east = new Vec3(104, 0, 100);
            var a = new Vec3(20, 0, 100);
            var b = new Vec3(180, 0, 100);
            var left = network.AddNode(west);
            var right = network.AddNode(east);
            network.AddEdge(network.AddNode(a), left, CubicBezier3D.Line(a, west), RoadKind.Avenue);
            network.AddEdge(right, network.AddNode(b), CubicBezier3D.Line(east, b), RoadKind.Avenue);
            var snap = new RoadSnapEngine();
            Assert.True(snap.TryPickRoad(network, new Vec3(x, 20, 100), new Vec3(0, -1, 0), 21, out var hit));
            Assert.Equal(RoadSnapKind.Node, hit.Kind);
            Assert.Equal(x == west.X ? left : right, hit.TargetNode);
        }

        [Theory]
        [InlineData(103f, false)]
        [InlineData(105f, false)]
        [InlineData(103f, true)]
        [InlineData(105f, true)]
        public void ShortStreetSnapsToTheNearerEnd(float x, bool reverse)
        {
            var network = new RoadNetworkV2();
            var west = new Vec3(100, 0, 100);
            var east = new Vec3(108, 0, 100);
            var westNode = network.AddNode(west);
            var eastNode = network.AddNode(east);
            var edge = reverse
                ? network.AddEdge(eastNode, westNode, CubicBezier3D.Line(east, west), RoadKind.Street)
                : network.AddEdge(westNode, eastNode, CubicBezier3D.Line(west, east), RoadKind.Street);
            var snap = new RoadSnapEngine();

            Assert.True(snap.TryPickRoad(network, new Vec3(x, 20, 100), new Vec3(0, -1, 0), 21, out var hit));

            bool westIsNearer = x < 104;
            Assert.Equal(RoadSnapKind.Node, hit.Kind);
            Assert.Equal(edge, hit.TargetEdge);
            Assert.Equal(westIsNearer ? westNode : eastNode, hit.TargetNode);
            Assert.Equal(westIsNearer == reverse ? 1f : 0f, hit.EdgeT);
        }
    }
}
