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

        // The car's own lane must be continuous over the whole route: wherever one tile hands over to
        // the next, the point it leaves by is the point the next tile is entered at, whichever kind of
        // motion (ordinary lane or join surface) each side uses. Mirrors CurvedRoadMotion.TryCreate.
        [Theory]
        [InlineData(35f, false, .17f)]
        [InlineData(35f, true, .17f)]
        [InlineData(35f, false, .29f)]
        [InlineData(35f, true, .29f)]
        [InlineData(35f, false, .10f)]
        [InlineData(35f, true, .10f)]
        [InlineData(0f, false, .17f)]
        [InlineData(0f, true, .29f)]
        [InlineData(20f, false, .17f)]
        [InlineData(20f, true, .17f)]
        [InlineData(-47f, false, .17f)]
        [InlineData(-47f, true, .29f)]
        [InlineData(60f, false, .17f)]
        [InlineData(60f, true, .17f)]
        public void CarLaneIsContinuousAcrossEveryHandover(float degrees, bool widening, float side)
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

            var geometry = city.RoadCurves;
            int cx = (int)from.X, cz = (int)from.Z;
            var cells = new List<(int X, int Z)>();
            for (int i = 0; i < route.Count; i++)
            {
                var step = RoadCurveGeometry.Step(route[i]);
                cx += (int)step.X;
                cz += (int)step.Z;
                cells.Add((cx, cz));
            }
            // cells[k] is entered by route[k] and left by route[k + 1]; the route index is k + 1.
            var enters = new RoadPoint?[route.Count - 1];
            var exits = new RoadPoint?[route.Count - 1];
            var kinds = new string[route.Count - 1];
            for (int k = 0; k + 1 < route.Count; k++)
            {
                var (tx, tz) = cells[k];
                int index = k + 1;
                RoadPoint o0 = default, o1 = default;
                bool ordinary = geometry.TryLaneEdge(tx, tz, route[k], route[k + 1], side, side, side, route, index, false, out o0) &&
                    geometry.TryLaneEdge(tx, tz, route[k], route[k + 1], side, side, side, route, index, true, out o1);
                int before = k >= 1 ? route[k - 1] : -1;
                int after = k + 2 < route.Count ? route[k + 2] : -1;
                if (geometry.TryEndPass(tx, tz, route[k], route[k + 1], side > RoadEndPass.StreetLane + .05f, before, after, out var pass))
                {
                    pass = ordinary ? pass.WithEnds(o0, o1) :
                        geometry.MatchNeighbourEnds(pass, tx, tz, route[k], route[k + 1], side, side, side, route, index);
                    enters[k] = pass.Sample(0f, out _);
                    exits[k] = pass.Sample(1f, out _);
                    kinds[k] = "end";
                }
                else if (ordinary)
                {
                    enters[k] = o0;
                    exits[k] = o1;
                    kinds[k] = "lane";
                }
            }
            int checkedSeams = 0, crossKinds = 0;
            for (int k = 0; k + 2 < route.Count; k++)
            {
                if (!exits[k].HasValue || !enters[k + 1].HasValue) continue;
                float gap = (exits[k].Value - enters[k + 1].Value).Length;
                Assert.True(gap < .015f,
                    $"{cells[k]} ({kinds[k]}) hands over to {cells[k + 1]} ({kinds[k + 1]}) with a {gap} cell jump");
                checkedSeams++;
                if (kinds[k] != kinds[k + 1]) crossKinds++;
            }
            Assert.True(checkedSeams > 4, "the route has too few tiles with a resolvable lane");
            Assert.True(crossKinds > 0, "no handover between the two kinds of motion was checked");
        }
    }
}
