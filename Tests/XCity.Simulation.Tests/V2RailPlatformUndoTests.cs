using XCity.V2;
using Xunit;

namespace XCity.Simulation.Tests
{
    public sealed class V2RailPlatformUndoTests
    {
        private static Vec3 P(float x, float z) => new Vec3(x, 0, z);

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void UndoPlatformSplit_RemovesOnlyTrainsUsingTheRemovedPlatform(bool platformIsOrigin, bool reverse)
        {
            var rail = new RailNetworkV2(512);
            var near = rail.AddNode(P(20, 100));
            var a = rail.AddNode(P(120, 100));
            var b = rail.AddNode(P(320, 100));
            var far = rail.AddNode(P(420, 100));
            rail.AddEdge(near, a, CubicBezier3D.Line(P(20, 100), P(120, 100)), isDoubleTrack: true);
            var track = rail.AddEdge(a, b, CubicBezier3D.Line(P(120, 100), P(320, 100)), isDoubleTrack: true);
            rail.AddEdge(b, far, CubicBezier3D.Line(P(320, 100), P(420, 100)), isDoubleTrack: true);
            Assert.True(rail.TryGetEdge(track, out var original));
            var platform = rail.SplitPlatform(original, .5f);
            var through = rail.DispatchTrain(reverse ? far : near, reverse ? near : far, 2, 20f);
            var terminal = platformIsOrigin ? (reverse ? near : far) : (reverse ? far : near);
            var local = platformIsOrigin
                ? rail.DispatchTrain(platform, terminal, 2, 20f)
                : rail.DispatchTrain(terminal, platform, 2, 20f);
            Assert.True(through.IsValid);
            Assert.True(local.IsValid);

            rail.UndoPlatformSplit(platform);

            Assert.False(rail.TryGetNode(platform, out _));
            Assert.False(rail.HasTrain(local));
            Assert.Equal(through, Assert.Single(rail.Trains));
            Assert.Equal(3, rail.Edges.Count);
            Assert.True(rail.TryGetEdge(track, out var merged));
            Assert.Equal(a, merged.Start);
            Assert.Equal(b, merged.End);
            Assert.Equal(400f, rail.RouteLength(reverse ? far : near, reverse ? near : far), 2);
            rail.StepTrains(30f);
            Assert.True(rail.HasArrived(through));
            Assert.True(rail.SampleCar(through, 0, out _, out _, out var front, out _));
            Assert.Equal(reverse ? 20f : 420f, front.X, 2);
        }
    }
}
