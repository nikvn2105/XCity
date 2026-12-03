using System.Collections.Generic;
using Xunit;

namespace XCity.Tests
{
    // A routed car crossing a road-end join must never jump where one tile hands over to the next.
    // A tile the route only clips at a corner has no join pass of its own, so the edge it shares with a
    // join tile has to be treated as native (matched to the ordinary lane) rather than as a shared edge.
    [Collection("WorldMap")]
    public class RoadEndRouteSeamTests
    {
        [Theory]
        [InlineData(35f, false)]
        [InlineData(35f, true)]
        [InlineData(0f, false)]
        [InlineData(0f, true)]
        [InlineData(-47f, false)]
        [InlineData(20f, true)]
        public void RoutedPassesAgreeOnEverySharedEdge(float degrees, bool widening)
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(26, 16);
            var knot = new RoadPoint(x + 12.5f, z + 7.5f);
            Assert.True(city.TryBuildSliderRoad(HighwayGeometry.AvenueCenterline(
                RoadSegment.FromBend(knot - new RoadPoint(10, 0), knot, RoadType.Avenue, 0f), true)));
            float r = degrees * (float)System.Math.PI / 180f;
            var dir = new RoadPoint((float)System.Math.Cos(r), (float)System.Math.Sin(r));
            Assert.True(city.TryBuildSliderRoad(RoadSegment.FromBend(knot, knot + dir * 9f, RoadType.Street, 0f)));

            var avenue = knot - new RoadPoint(7.5f, 0f);
            var street = knot + dir * 7.5f;
            var from = widening ? street : avenue;
            var to = widening ? avenue : street;
            var route = new List<int>();
            Assert.True(city.Roads.TryFindPath((int)from.X, (int)from.Z, (int)to.X, (int)to.Z, route));

            int cx = (int)from.X, cz = (int)from.Z, joinTiles = 0, shared = 0;
            var cells = new List<(int X, int Z)>();
            for (int i = 0; i < route.Count; i++)
            {
                var step = RoadCurveGeometry.Step(route[i]);
                cx += (int)step.X;
                cz += (int)step.Z;
                cells.Add((cx, cz));
            }
            // cells[k] is entered by route[k] and left by route[k + 1].
            foreach (bool outer in new[] { false, true })
            for (int k = 0; k + 1 < route.Count; k++)
            {
                bool here = Pass(k, outer, out var pass);
                if (here) joinTiles++;
                if (k + 2 >= route.Count) continue;
                bool next = Pass(k + 1, outer, out var following);
                if (here && !pass.NativeExit)
                {
                    Assert.True(next, $"tile {cells[k]} hands over to {cells[k + 1]}, which has no join pass");
                    Assert.False(following.NativeEnter);
                    Assert.Same(pass.Join, following.Join);
                    Assert.InRange((following.Sample(0f, out _) - pass.Sample(1f, out _)).Length, 0f, .0005f);
                    shared++;
                }
                if (here && next && following.Join == pass.Join)
                {
                    // Two consecutive tiles of the same join must hand over on the join surface itself.
                    Assert.False(pass.NativeExit, $"tiles {cells[k]} and {cells[k + 1]} share a join but not an edge");
                    Assert.False(following.NativeEnter);
                }
                if (next && !following.NativeEnter)
                    Assert.True(here && !pass.NativeExit, $"tile {cells[k + 1]} expects a shared edge with {cells[k]}");
            }
            Assert.True(joinTiles > 0, "The route never crossed the join surface");
            Assert.True(shared > 0 || joinTiles <= 2, $"{joinTiles} join tiles on the route but no shared edge");

            bool Pass(int k, bool outer, out RoadEndPass pass)
            {
                int before = k >= 1 ? route[k - 1] : -1;
                int after = k + 2 < route.Count ? route[k + 2] : -1;
                return city.RoadCurves.TryEndPass(cells[k].X, cells[k].Z, route[k], route[k + 1], outer, before, after, out pass);
            }
        }
    }
}
