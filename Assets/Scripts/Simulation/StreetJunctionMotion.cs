using System;
using System.Collections.Generic;

namespace XCity
{
    internal readonly struct StreetPass
    {
        internal readonly RoadArc First;
        private readonly RoadArc _last;
        private readonly float _from, _to, _firstJoin, _lastJoin;
        private readonly int _inSign, _outSign;
        internal float Length => Math.Abs(_firstJoin - _from) + Math.Abs(_to - _lastJoin);

        private StreetPass((RoadArc Arc, float Distance, int Sign) entry, (RoadArc Arc, float Distance, int Sign) exit,
            float firstJoin, float lastJoin)
        {
            First = entry.Arc;
            _last = exit.Arc;
            _from = entry.Distance;
            _to = exit.Distance;
            _inSign = -entry.Sign;
            _outSign = exit.Sign;
            _firstJoin = firstJoin;
            _lastJoin = lastJoin;
        }

        internal static StreetPass Connect((RoadArc Arc, float Distance, int Sign) entry,
            (RoadArc Arc, float Distance, int Sign) exit, RoadPoint center)
        {
            if (entry.Arc == null || exit.Arc == null) return default;
            if (entry.Arc == exit.Arc) return new StreetPass(entry, exit, exit.Distance, exit.Distance);

            // Intersect the local tangents, clamping to the authored ends (including T junctions).
            float a = entry.Arc.ClosestDistance(center), b = exit.Arc.ClosestDistance(center);
            for (int i = 0; i < 12; i++)
            {
                var first = entry.Arc.Sample(a, out var u);
                var gap = exit.Arc.Sample(b, out var v) - first;
                if (gap.LengthSquared < 1e-8f) break;
                float cross = RoadPoint.Dot(u, v.Right);
                if (Math.Abs(cross) < 1e-5f) break;
                a = Math.Clamp(a + RoadPoint.Dot(gap, v.Right) / cross, 0f, entry.Arc.Length);
                b = Math.Clamp(b + RoadPoint.Dot(gap, u.Right) / cross, 0f, exit.Arc.Length);
            }
            if ((entry.Arc.Sample(a, out _) - exit.Arc.Sample(b, out _)).LengthSquared > .001f) return default;
            return new StreetPass(entry, exit, a, b);
        }

        internal RoadPoint Sample(float t, float side)
        {
            if (First == _last)
                return Lane(First, _from + (_to - _from) * t, side * (_inSign + (_outSign - _inSign) * t));

            float firstLength = Math.Abs(_firstJoin - _from), lastLength = Math.Abs(_to - _lastJoin);
            float at = t * (firstLength + lastLength);
            // Round the switch of centerlines inside the paved intersection.
            float lead = Math.Min(.45f, firstLength), tail = Math.Min(.45f, lastLength);
            float start = firstLength - lead, end = firstLength + tail;
            if (at < start) return Lane(First, _from + Math.Sign(_firstJoin - _from) * at, side * _inSign);
            if (at > end) return Lane(_last, _lastJoin + Math.Sign(_to - _lastJoin) * (at - firstLength), side * _outSign);
            var p = Lane(First, _firstJoin - Math.Sign(_firstJoin - _from) * lead, side * _inSign);
            var q = Lane(_last, _lastJoin + Math.Sign(_to - _lastJoin) * tail, side * _outSign);
            var corner = (Lane(First, _firstJoin, side * _inSign) + Lane(_last, _lastJoin, side * _outSign)) * .5f;
            float u = end > start ? (at - start) / (end - start) : t, v = 1f - u;
            return p * (v * v) + corner * (2f * v * u) + q * (u * u);
        }

        private static RoadPoint Lane(RoadArc arc, float at, float offset) =>
            arc.Sample(at, out var tangent) + tangent.Right * offset;
    }

    internal sealed partial class RoadCurveGeometry
    {
        private readonly Dictionary<(int Cell, int In, int Out), StreetPass> _streetPasses =
            new Dictionary<(int, int, int), StreetPass>();

        // Adjacent raster cells can exchange traffic even when the authored centerlines meet several
        // cells away. Both actors use the same physical lane at each shared edge.
        internal bool TryStreetPass(int x, int z, int incoming, int outgoing, out StreetPass pass)
        {
            pass = default;
            if (outgoing == (incoming ^ 1) || !HasStreetSurface(x, z) || !_splineJunctions.Contains(CitySimulation.CellIndex(x, z))) return false;
            var key = (CitySimulation.CellIndex(x, z), incoming, outgoing);
            if (!_streetPasses.TryGetValue(key, out pass))
            {
                var entry = Port(x, z, incoming ^ 1);
                var exit = Port(x, z, outgoing);
                pass = StreetPass.Connect(entry, exit, new RoadPoint(x + .5f, z + .5f));
                _streetPasses[key] = pass;
            }
            return pass.First != null;
        }

        private (RoadArc Arc, float Distance, int Sign) Port(int x, int z, int direction)
        {
            var center = new RoadPoint(x + .5f, z + .5f);
            var step = Step(direction);
            var neighbor = center + step;
            var middle = center + step * .5f;
            int nx = (int)neighbor.X, nz = (int)neighbor.Z;
            if (!TryGet(x, z, out var here) || !TryGet(nx, nz, out var there)) return default;

            // Prefer a real spline seam. The same tie break applies from either side of an edge.
            RoadArc arc = null;
            int owner = int.MaxValue, sign = 0;
            float distance = 0f, best = float.PositiveInfinity;
            Inspect(x, z, here, neighbor, 1);
            Inspect(nx, nz, there, center, -1);
            return (arc, distance, sign);

            void Inspect(int sx, int sz, RoadCurveCell span, RoadPoint other, int outward)
            {
                Consider(_city.SegmentAt(sx, sz), span, other, outward);
                if (_overlappingStreets.TryGetValue(CitySimulation.CellIndex(sx, sz), out var extras))
                    foreach (var extra in extras) Consider(extra.Id, extra.Span, other, outward);
            }

            void Consider(int id, RoadCurveCell span, RoadPoint other, int outward)
            {
                bool before = span.HasPrevious && (span.Previous - other).LengthSquared == 0f;
                bool after = span.HasNext && (span.Next - other).LengthSquared == 0f;
                float at, rank;
                int travel;
                if (before || after)
                {
                    at = before ? span.Start : span.End;
                    rank = -1f;
                    travel = before ? -outward : outward;
                }
                else
                {
                    if (best < 0f) return;
                    at = span.Arc.ClosestDistance(middle, span.Start, span.End);
                    var p = span.Arc.Sample(at, out var tangent);
                    rank = (p - middle).LengthSquared;
                    float along = RoadPoint.Dot(tangent, step);
                    travel = along == 0f ? ((direction & 1) == 0 ? -1 : 1) : Math.Sign(along);
                }
                if (rank > best || rank == best && (id > owner || id == owner && at >= distance)) return;
                best = rank;
                owner = id;
                arc = span.Arc;
                distance = at;
                sign = travel;
            }
        }
    }
}
