using System.Collections.Generic;

namespace XCity
{
    internal sealed partial class RoadCurveGeometry
    {
        // The same pass as TryEndPass, checked against the route on both sides. before is the direction
        // the route entered the previous tile by and after the direction it leaves the next tile by
        // (-1 when unknown). A neighbour of the same join only shares the tile edge when the route also
        // crosses that neighbour on the join surface. A tile the route merely clips at a corner has no
        // join pass and falls back to the ordinary lane, so the edge it shares is native: the car meets
        // the ordinary lane there instead of jumping between the join lane and the lane next door.
        internal bool TryEndPass(int x, int z, int incoming, int outgoing, bool outer, int before, int after,
            out RoadEndPass pass)
        {
            if (!TryEndPass(x, z, incoming, outgoing, outer, out pass)) return false;
            bool nativeEnter = pass.NativeEnter, nativeExit = pass.NativeExit;
            var back = Step(incoming);
            var ahead = Step(outgoing);
            if (!nativeEnter && before >= 0 && !Carries(x - (int)back.X, z - (int)back.Z, before, incoming, pass.Join))
                nativeEnter = true;
            if (!nativeExit && after >= 0 && !Carries(x + (int)ahead.X, z + (int)ahead.Z, outgoing, after, pass.Join))
                nativeExit = true;
            if (nativeEnter != pass.NativeEnter || nativeExit != pass.NativeExit)
                pass = new RoadEndPass(pass.Join, pass.From, pass.To, pass.Outer, nativeEnter, nativeExit);
            return true;

            bool Carries(int nx, int nz, int enter, int leave, RoadEndJoin join) =>
                TryEndPass(nx, nz, enter, leave, outer, out var neighbour) && neighbour.Join == join;
        }

        // The point where the ordinary lane of a tile meets one of its edges, with the same rules the
        // vehicle motion uses for a tile that is not on a join surface. False when the tile has no
        // ordinary lane for this move (a grid junction, or a step the span does not follow).
        internal bool TryLaneEdge(int x, int z, int incoming, int outgoing, float side, float enterSide, float exitSide,
            IReadOnlyList<int> route, int routeIndex, bool atEnd, out RoadPoint point)
        {
            point = default;
            if (_city.SegmentAt(x, z) == 0 || !TryGet(x, z, out var span)) return false;
            float t = atEnd ? 1f : 0f;
            if (HasStreetSurface(x, z))
            {
                var cached = default(RoutedStreetLane);
                if (TryThroughLane(x, z, incoming, outgoing, route, routeIndex, ref cached, out var pass) ||
                    TryStreetPass(x, z, incoming, outgoing, out pass))
                {
                    point = pass.Sample(t, side);
                    return true;
                }
            }
            else if (IsJunction(x, z)) return false;

            RoadPoint comeFrom = span.Center - Step(incoming);
            RoadPoint goTo = span.Center + Step(outgoing);
            bool forward = Matches(comeFrom, span.Previous, span.HasPrevious) && Matches(goTo, span.Next, span.HasNext);
            bool reverse = Matches(comeFrom, span.Next, span.HasNext) && Matches(goTo, span.Previous, span.HasPrevious);
            if (!forward && !reverse) return false;
            point = span.Sample(reverse ? 1f - t : t, reverse ? -side : side,
                JoinsGrid(span, span.Previous, span.HasPrevious), JoinsGrid(span, span.Next, span.HasNext),
                reverse ? -exitSide : enterSide, reverse ? -enterSide : exitSide);
            return true;

            static bool Matches(RoadPoint expected, RoadPoint other, bool exists) =>
                !exists || (expected - other).LengthSquared == 0f;
        }

        // A road-end tile with no ordinary lane of its own (it sits on a grid junction) still has to meet
        // the ordinary lane of the tile next door where the route leaves the join. The join surface ends
        // on the centreline crossing of the tile edge, which at an angle is not where the neighbour's
        // lane starts, so the native ends take the neighbour's own edge point.
        internal RoadEndPass MatchNeighbourEnds(RoadEndPass pass, int x, int z, int incoming, int outgoing, float side,
            float enterSide, float exitSide, IReadOnlyList<int> route, int routeIndex,
            RoadPoint? legacyBack = null, RoadPoint? legacyAhead = null)
        {
            if (route == null || routeIndex < 1 || routeIndex >= route.Count ||
                route[routeIndex - 1] != incoming || route[routeIndex] != outgoing) return pass;
            RoadPoint enter = default, exit = default;
            bool fixEnter = false, fixExit = false;
            if (pass.NativeEnter && routeIndex >= 2)
            {
                var back = Step(incoming);
                fixEnter = TryLaneEdge(x - (int)back.X, z - (int)back.Z, route[routeIndex - 2], incoming, side, side,
                    enterSide, route, routeIndex - 1, true, out enter);
                // An old grid road next door has no span; it hands over at its plain lane edge.
                if (!fixEnter && legacyBack.HasValue) { enter = legacyBack.Value; fixEnter = true; }
            }
            if (pass.NativeExit && routeIndex + 1 < route.Count)
            {
                var ahead = Step(outgoing);
                fixExit = TryLaneEdge(x + (int)ahead.X, z + (int)ahead.Z, outgoing, route[routeIndex + 1], side, exitSide,
                    side, route, routeIndex + 1, false, out exit);
                if (!fixExit && legacyAhead.HasValue) { exit = legacyAhead.Value; fixExit = true; }
            }
            return fixEnter || fixExit ? pass.WithEnds(enter, exit, fixEnter, fixExit) : pass;
        }
    }
}
