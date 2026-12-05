using Xunit;

namespace XCity.Tests
{
    public class RoundedRectMeshTests
    {
        [Fact]
        public void PerimeterStaysInsideTheRect()
        {
            int n = RoundedRectMesh.PerimeterCount(6);
            var xs = new float[n];
            var ys = new float[n];
            RoundedRectMesh.Perimeter(10, 20, 100, 40, 14, 6, xs, ys);
            Assert.Equal(28, n);
            Assert.All(xs, x => Assert.InRange(x, 10f, 110f));
            Assert.All(ys, y => Assert.InRange(y, 20f, 60f));
            Assert.Equal((10f, 34f), (xs[0], ys[0]));
            Assert.Equal(24f, xs[6], 3);
            Assert.Equal(20f, ys[6], 3);
        }

        [Fact]
        public void RadiusIsClampedToHalfTheShortSide()
        {
            var xs = new float[28];
            var ys = new float[28];
            RoundedRectMesh.Perimeter(0, 0, 100, 20, 30, 6, xs, ys);
            Assert.Equal((0f, 10f), (xs[0], ys[0]));
            Assert.Equal(10f, xs[6], 3);
        }

        [Fact]
        public void FanAndRingIndicesStayInRange()
        {
            var fan = new ushort[28 * 3];
            RoundedRectMesh.Fan(28, fan);
            Assert.All(fan, i => Assert.InRange(i, 0, 28));
            Assert.Equal(new ushort[] { 0, 28, 1 }, fan[^3..]);
            var ring = new ushort[28 * 6];
            RoundedRectMesh.Ring(28, ring);
            Assert.All(ring, i => Assert.InRange(i, 0, 55));
        }
    }
}
