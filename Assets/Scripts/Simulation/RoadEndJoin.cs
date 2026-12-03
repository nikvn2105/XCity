using System;
using System.Collections.Generic;

namespace XCity
{
    // Distances use the same coordinates as RoadArc. Both arms point away from their shared end.
    internal sealed class RoadEndJoin
    {
        internal readonly RoadArc A, B;
        internal readonly bool StartA, StartB, WideA, WideB;
        internal readonly float TrimA, TrimB;
        private readonly RoadPoint _origin, _p1, _p2, _p3, _p4, _p5;
        internal readonly int Steps;
        // Cumulative curve length at evenly spaced Bezier parameters. Stations inside the join are
        // spread by length, so paint dashes and vehicles advance evenly through the bend.
        private readonly float[] _arc;
        internal float CurveLength => _arc[_arc.Length - 1];

        internal readonly struct CrossSection
        {
            internal readonly RoadPoint Center, Forward;
            internal readonly float Wide;
            internal CrossSection(RoadPoint center, RoadPoint forward, float wide)
            { Center = center; Forward = forward; Wide = wide; }
            internal RoadPoint At(float side) => Center + Forward.Right * side;
            internal float Asphalt => RoadCatalog.StreetHalfWidth + (.86f - RoadCatalog.StreetHalfWidth) * Wide;
            internal float Shoulder => RoadCatalog.StreetShoulder + (HighwayGeometry.AvenueHalfWidth - RoadCatalog.StreetShoulder) * Wide;
            internal float Lane(bool outer) => .17f + ((outer ? .65f : .245f) - .17f) * Wide;
        }

        private RoadEndJoin(RoadArc a, bool startA, bool wideA, float trimA, RoadArc b, bool startB, bool wideB, float trimB)
        {
            A = a; StartA = startA; WideA = wideA; TrimA = trimA;
            B = b; StartB = startB; WideB = wideB; TrimB = trimB;
            _origin = EndSample(a, startA, trimA, out var awayA);
            _p5 = EndSample(b, startB, trimB, out var awayB) - _origin;
            // Endpoint derivatives of a quintic Bezier fix position, tangent and normal acceleration.
            // Use local coordinates to retain precision when the join is far from the map origin.
            float speed = Math.Max(_p5.Length, (trimA + trimB) * .72f);
            _p1 = awayA * (-speed / 5f);
            _p2 = _p1 * 2f + Curvature(a, startA, trimA) * (speed * speed / 20f);
            _p4 = _p5 - awayB * (speed / 5f);
            _p3 = _p4 * 2f - _p5 + Curvature(b, startB, trimB) * (speed * speed / 20f);
            Steps = Math.Max(16, (int)Math.Ceiling((trimA + trimB) * 12f));
            _arc = new float[Steps * 4 + 1];
            var last = Section(0f).Center;
            for (int i = 1; i < _arc.Length; i++)
            {
                var next = Section(i / (float)(_arc.Length - 1)).Center;
                _arc[i] = _arc[i - 1] + (next - last).Length;
                last = next;
            }
        }

        // Bezier parameter at a fraction of the curve length.
        internal float ParameterAt(float fraction)
        {
            fraction = Math.Clamp(fraction, 0f, 1f);
            float target = fraction * CurveLength;
            int low = 0, high = _arc.Length - 1;
            while (high - low > 1)
            {
                int mid = (low + high) >> 1;
                if (_arc[mid] < target) low = mid; else high = mid;
            }
            float span = _arc[high] - _arc[low];
            float local = span > 1e-7f ? (target - _arc[low]) / span : 0f;
            return (low + local) / (_arc.Length - 1);
        }

        internal static RoadPoint EndSample(RoadArc arc, bool start, float fromEnd, out RoadPoint away)
        {
            var p = arc.Sample(start ? fromEnd : arc.Length - fromEnd, out away);
            if (!start) away *= -1f;
            return p;
        }

        private static RoadPoint Curvature(RoadArc arc, bool start, float distance)
        {
            float low = Math.Max(0f, distance - .02f), high = Math.Min(arc.Length, distance + .02f);
            EndSample(arc, start, low, out var before);
            EndSample(arc, start, high, out var after);
            return (after - before) / Math.Max(.00001f, high - low);
        }

        internal CrossSection Section(float t)
        {
            float u = 1f - t, u2 = u * u, t2 = t * t;
            RoadPoint p = _p1 * (5f*u2*u2*t) + _p2 * (10f*u2*u*t2) + _p3 * (10f*u2*t2*t) +
                _p4 * (5f*u*t2*t2) + _p5 * (t2*t2*t);
            RoadPoint d = _p1 * (u2*u2) + (_p2-_p1) * (4f*u2*u*t) + (_p3-_p2) * (6f*u2*t2) +
                (_p4-_p3) * (4f*u*t2*t) + (_p5-_p4) * (t2*t2);
            float blend = t2 * t * (10f + t * (-15f + 6f * t));
            return new CrossSection(_origin + p, d.Unit, WideA == WideB ? (WideA ? 1f : 0f) : WideA ? 1f-blend : blend);
        }

        internal static bool TryCreate(RoadArc a, bool startA, bool wideA, RoadArc b, bool startB, bool wideB,
            out RoadEndJoin join, out float missing)
        {
            join = null;
            var end = EndSample(a, startA, 0f, out var awayA);
            var other = EndSample(b, startB, 0f, out var awayB);
            missing = 0f;
            if ((end - other).LengthSquared > .000001f) return false;
            float cosine = Math.Clamp(-RoadPoint.Dot(awayA, awayB), -1f, 1f);
            float tanHalf = MathF.Sqrt((1f - cosine) / Math.Max(.00001f, 1f + cosine));
            float radius = wideA || wideB ? 2.25f : 1.25f;
            float bend = radius * tanHalf;
            // A collinear lane drop lies wholly on the wide arm. Both arms contribute on a turn.
            float trimA = Math.Max(bend, wideA && !wideB ? 3f : wideA == wideB ? .45f : 0f);
            float trimB = Math.Max(bend, wideB && !wideA ? 3f : wideA == wideB ? .45f : 0f);
            for (;;)
            {
                missing = Math.Max(trimA - a.Length, trimB - b.Length);
                if (missing > .0001f) return false;
                var candidate = new RoadEndJoin(a, startA, wideA, trimA, b, startB, wideB, trimB);
                if (candidate.CurbsFit())
                {
                    join = candidate;
                    missing = 0;
                    return true;
                }
                trimA = Math.Max(.25f, trimA * 1.4f);
                trimB = Math.Max(.25f, trimB * 1.4f);
            }
        }

        // Signed chainage runs from arm A to arm B, in their original road coordinates.
        internal CrossSection Sample(float station)
        {
            if (station < -TrimA)
            {
                var center = EndSample(A, StartA, -station, out var away);
                return new CrossSection(center, away * -1f, WideA ? 1f : 0f);
            }
            if (station > TrimB)
            {
                var center = EndSample(B, StartB, station, out var away);
                return new CrossSection(center, away, WideB ? 1f : 0f);
            }
            return Section(ParameterAt((station + TrimA) / (TrimA + TrimB)));
        }

        // Station of the closest point on the joined centreline: the untouched part of each arm and
        // the curve between them. Beyond the trims it equals the arm's own closest distance, which
        // is how RoadCurveGeometry cuts cell spans, so tiles outside the join meet it exactly.
        internal float Project(RoadPoint point)
        {
            float best = float.MaxValue, station = 0f;
            float da = A.ClosestDistance(point), sa = -(StartA ? da : A.Length - da);
            if (sa <= -TrimA) Consider(sa, A.Sample(da, out _));
            float db = B.ClosestDistance(point), sb = StartB ? db : B.Length - db;
            if (sb >= TrimB) Consider(sb, B.Sample(db, out _));
            float span = TrimA + TrimB;
            int count = Steps * 2;
            var prev = Sample(-TrimA).Center;
            for (int i = 1; i <= count; i++)
            {
                float s0 = -TrimA + span * (i - 1) / count, s1 = -TrimA + span * i / count;
                var next = Sample(s1).Center;
                var d = next - prev;
                float u = d.LengthSquared > 1e-12f ? Math.Clamp(RoadPoint.Dot(point - prev, d) / d.LengthSquared, 0f, 1f) : 0f;
                Consider(s0 + (s1 - s0) * u, prev + d * u);
                prev = next;
            }
            return station;

            void Consider(float s, RoadPoint p)
            {
                float distance = (p - point).LengthSquared;
                if (distance < best - 1e-9f) { best = distance; station = s; }
            }
        }

        // A lane drop exists only between a wide and a narrow arm. Its lanes meet at the narrow end.
        internal bool DropsLane => WideA != WideB;
        internal float NarrowStation => WideA ? TrimB : -TrimA;
        internal bool TowardNarrow(bool forward) => WideA == forward;

        internal readonly struct Strip
        {
            internal readonly CrossSection From, To;
            internal readonly bool Dash;
            internal readonly bool MergeArrow;
            internal Strip(CrossSection from, CrossSection to, bool dash, bool arrow)
            { From = from; To = to; Dash = dash; MergeArrow = arrow; }
        }

        internal sealed class Tile
        {
            internal readonly RoadEndJoin Join;
            internal readonly List<Strip> Strips = new List<Strip>();
            internal readonly float[] Edges = new float[4];
            internal Tile(RoadEndJoin join, int x, int z)
            {
                Join = join;
                var center = new RoadPoint(x + .5f, z + .5f);
                for (int i = 0; i < Edges.Length; i++)
                    Edges[i] = join.Project(center + RoadCurveGeometry.Step(i) * .5f);
            }
        }

        // Replace only tiles touched by the two trimmed ribbons or the new surface.
        internal Dictionary<int, Tile> MakeTiles()
        {
            var tiles = new Dictionary<int, Tile>();
            AddOld(A, StartA, TrimA, WideA);
            AddOld(B, StartB, TrimB, WideB);
            Sweep(-TrimA, TrimB, Steps, true);
            // The cut may split a tile. Re-emit the remaining part of its original arm.
            float reach = TrimA + TrimB + 4f;
            float a = Math.Min(A.Length, reach), b = Math.Min(B.Length, reach);
            Sweep(-a, -TrimA, Math.Max(1,(int)Math.Ceiling((a-TrimA)*12)), false);
            Sweep(TrimB, b, Math.Max(1,(int)Math.Ceiling((b-TrimB)*12)), false);
            return tiles;

            void Sweep(float from, float to, int count, bool create)
            {
                if (to <= from) return;
                var prev = Sample(from);
                for (int i = 1; i <= count; i++)
                {
                    float station = from + (to - from) * i / count;
                    var next = Sample(station);
                    bool arrow = create && WideA != WideB && i == (WideA ? count / 3 : 2 * count / 3);
                    Visit(new Strip(prev, next, ((int)MathF.Floor(station * 2f) & 1) == 0, arrow), create, true);
                    prev = next;
                }
            }

            void AddOld(RoadArc arc, bool start, float trim, bool wide)
            {
                float reach = Math.Min(arc.Length, Math.Max(trim, .85f));
                int count = Math.Max(1, (int)Math.Ceiling(reach * 8));
                CrossSection prev = default;
                for (int i = 0; i <= count; i++)
                {
                    var p = EndSample(arc, start, reach * i / count, out var away);
                    var next = new CrossSection(p, away, wide ? 1f : 0f);
                    if (i > 0) Visit(new Strip(prev, next, false, false), true, false);
                    prev = next;
                }
            }

            void Visit(Strip strip, bool create, bool draw)
            {
                Span<RoadPoint> quad = stackalloc RoadPoint[4];
                Span<RoadPoint> tile = stackalloc RoadPoint[8];
                quad[0] = strip.From.At(-strip.From.Shoulder); quad[1] = strip.To.At(-strip.To.Shoulder);
                quad[2] = strip.To.At(strip.To.Shoulder); quad[3] = strip.From.At(strip.From.Shoulder);
                float left = quad[0].X, right = left, bottom = quad[0].Z, top = bottom;
                foreach (var p in quad)
                {
                    left = Math.Min(left,p.X); right = Math.Max(right,p.X);
                    bottom = Math.Min(bottom,p.Z); top = Math.Max(top,p.Z);
                }
                for (int x = (int)MathF.Floor(left); x < (int)MathF.Ceiling(right); x++)
                for (int z = (int)MathF.Floor(bottom); z < (int)MathF.Ceiling(top); z++)
                {
                    if (!CitySimulation.IsInBounds(x,z) || HighwayGeometry.ClipToTile(quad,x,z,tile) < 3) continue;
                    int key = CitySimulation.CellIndex(x,z);
                    if (!tiles.TryGetValue(key,out var entry))
                    {
                        if (!create) continue;
                        tiles.Add(key, entry = new Tile(this,x,z));
                    }
                    if (draw) entry.Strips.Add(strip);
                }
            }
        }

        private bool CurbsFit()
        {
            var prev = Section(0);
            for (int i = 1; i <= Steps; i++)
            {
                var next = Section(i / (float)Steps);
                var forward = prev.Forward + next.Forward;
                if (RoadPoint.Dot(next.At(next.Shoulder) - prev.At(prev.Shoulder), forward) <= 0f ||
                    RoadPoint.Dot(next.At(-next.Shoulder) - prev.At(-prev.Shoulder), forward) <= 0f) return false;
                prev = next;
            }
            return !CurbsCross();
        }

        // Every short step can move forward while sections far apart on the same bend still fold
        // back over each other. Compare the whole sampled curb lines, including a short stretch of
        // each untouched arm, and reject any crossing that is not between neighbouring samples.
        internal bool CurbsCross()
        {
            float from = -TrimA - Math.Max(0f, Math.Min(1.5f, A.Length - TrimA));
            float to = TrimB + Math.Max(0f, Math.Min(1.5f, B.Length - TrimB));
            // Four samples a tile keep the pair test cheap for long joins; folds span more than that.
            int count = Math.Max(24, (int)Math.Ceiling((to - from) * 4f));
            var left = new RoadPoint[count + 1];
            var right = new RoadPoint[count + 1];
            for (int i = 0; i <= count; i++)
            {
                var s = Sample(from + (to - from) * i / count);
                left[i] = s.At(-s.Shoulder);
                right[i] = s.At(s.Shoulder);
            }
            return PolylinesCross(left, left, true) || PolylinesCross(right, right, true) ||
                PolylinesCross(left, right, false);
        }

        // Proper crossings only; segments that merely touch at a shared sample do not count.
        internal static bool PolylinesCross(RoadPoint[] a, RoadPoint[] b, bool same)
        {
            for (int i = 0; i + 1 < a.Length; i++)
            for (int j = same ? i + 2 : 0; j + 1 < b.Length; j++)
                if (SegmentsCross(a[i], a[i + 1], b[j], b[j + 1])) return true;
            return false;
        }

        private static bool SegmentsCross(RoadPoint p, RoadPoint q, RoadPoint r, RoadPoint s)
        {
            const float eps = 1e-7f;
            float d1 = Cross(q - p, r - p), d2 = Cross(q - p, s - p);
            if (!(d1 > eps && d2 < -eps || d1 < -eps && d2 > eps)) return false;
            float d3 = Cross(s - r, p - r), d4 = Cross(s - r, q - r);
            return d3 > eps && d4 < -eps || d3 < -eps && d4 > eps;
        }

        private static float Cross(RoadPoint u, RoadPoint v) => u.X * v.Z - u.Z * v.X;
    }

    // One vehicle pass across a road-end tile. Stations come from the tile edges, so neighbouring
    // tiles of the same join share their endpoints exactly. An end that touches a tile outside the
    // join takes the point where the ordinary motion meets that edge, so the car never jumps.
    internal readonly struct RoadEndPass
    {
        internal const float StreetLane = .17f;
        internal readonly RoadEndJoin Join;
        internal readonly float From, To;
        internal readonly bool Outer, NativeEnter, NativeExit;
        private readonly RoadPoint _enterFix, _exitFix;

        internal RoadEndPass(RoadEndJoin join, float from, float to, bool outer, bool nativeEnter, bool nativeExit)
            : this(join, from, to, outer, nativeEnter, nativeExit, default, default) { }

        private RoadEndPass(RoadEndJoin join, float from, float to, bool outer, bool nativeEnter, bool nativeExit,
            RoadPoint enterFix, RoadPoint exitFix)
        {
            Join = join; From = from; To = to; Outer = outer;
            NativeEnter = nativeEnter; NativeExit = nativeExit; _enterFix = enterFix; _exitFix = exitFix;
        }

        // Match the ordinary motion of the neighbouring tiles at the native ends.
        internal RoadEndPass WithEnds(RoadPoint enter, RoadPoint exit) => WithEnds(enter, exit, true, true);

        // Only the ends flagged here are moved; the other keeps the fix it already has.
        internal RoadEndPass WithEnds(RoadPoint enter, RoadPoint exit, bool fixEnter, bool fixExit) =>
            new RoadEndPass(Join, From, To, Outer, NativeEnter, NativeExit,
                NativeEnter && fixEnter ? enter - Raw(0f, out _) : _enterFix,
                NativeExit && fixExit ? exit - Raw(1f, out _) : _exitFix);

        internal bool Forward => To >= From;
        internal bool Merging => Join.DropsLane && Join.TowardNarrow(Forward);
        internal bool Widening => Join.DropsLane && !Join.TowardNarrow(Forward);
        internal float Station(float t) => From + (To - From) * Math.Clamp(t, 0f, 1f);

        // Distance still to travel to the narrow end; negative once the vehicle has passed it.
        internal float Remaining(float t) => (Join.NarrowStation - Station(t)) * (Forward ? 1f : -1f);

        // The outer lane has room beside the inner lane only while the cross section is still wide.
        internal bool Committed(float t) => Join.Sample(Station(t)).Wide < RoadEndMergeRules.CommitWidth;

        // Both avenue lanes close onto the single street lane as the surface narrows.
        internal float Lateral(float t)
        {
            var section = Join.Sample(Station(t));
            return StreetLane + (section.Lane(Outer) - StreetLane) * section.Wide;
        }

        internal float Length
        {
            get
            {
                float length = 0f;
                var last = Sample(0f, out _);
                for (int i = 1; i <= 8; i++)
                {
                    var next = Sample(i / 8f, out _);
                    length += (next - last).Length;
                    last = next;
                }
                return Math.Max(.05f, length);
            }
        }

        internal RoadPoint Sample(float t, out RoadPoint forward)
        {
            t = Math.Clamp(t, 0f, 1f);
            var point = Raw(t, out forward);
            float s = t * t * (3f - 2f * t);
            return point + _enterFix * (1f - s) + _exitFix * s;
        }

        private RoadPoint Raw(float t, out RoadPoint forward)
        {
            var section = Join.Sample(Station(t));
            float sign = Forward ? 1f : -1f;
            forward = section.Forward * sign;
            return section.At(sign * Lateral(t));
        }
    }

    // Priority at a lane drop. The order is total, so of any two vehicles exactly one gives way.
    internal static class RoadEndMergeRules
    {
        internal const float CommitWidth = .5f;
        internal const float TieTolerance = .02f;

        // Distances are in tiles still to travel to the narrow end.
        internal static bool Leads(float remaining, bool outer, bool committed, int id,
            float otherRemaining, bool otherOuter, bool otherCommitted, int otherId)
        {
            // A vehicle already squeezing into the single lane cannot stop beside the other one.
            if (committed != otherCommitted) return committed;
            if (Math.Abs(remaining - otherRemaining) > TieTolerance) return remaining < otherRemaining;
            if (outer != otherOuter) return !outer;
            return id < otherId;
        }

        internal static bool Yields(float remaining, bool outer, bool committed, int id,
            float otherRemaining, bool otherOuter, bool otherCommitted, int otherId, float clearance)
        {
            if (otherRemaining < -clearance || Math.Abs(remaining - otherRemaining) >= clearance) return false;
            return !Leads(remaining, outer, committed, id, otherRemaining, otherOuter, otherCommitted, otherId);
        }
    }

    internal sealed partial class RoadCurveGeometry
    {
        // Vehicles crossing a road-end tile follow the shared join surface instead of the trimmed arcs.
        internal bool TryEndPass(int x, int z, int incoming, int outgoing, bool outer, out RoadEndPass pass)
        {
            pass = default;
            if (outgoing == (incoming ^ 1) || !TryEndTile(x, z, out var tile) ||
                _city.GetCell(x, z).Type != CellType.Road) return false;
            int owner = _city.SegmentAt(x, z);
            if (owner == 0 ? !_legacyEndCells.Contains(CitySimulation.CellIndex(x, z)) :
                !_arcs.TryGetValue(owner, out var arc) || arc != tile.Join.A && arc != tile.Join.B)
                return false;
            var back = Step(incoming);
            var ahead = Step(outgoing);
            bool nativeEnter = !SameJoin(x - (int)back.X, z - (int)back.Z);
            bool nativeExit = !SameJoin(x + (int)ahead.X, z + (int)ahead.Z);
            float from = tile.Edges[incoming ^ 1], to = tile.Edges[outgoing];
            // Only moves along the centreline: a grid step across the road has no lane to follow.
            float sign = to >= from ? 1f : -1f;
            if (Math.Abs(to - from) < .05f ||
                RoadPoint.Dot(back, tile.Join.Sample(from).Forward) * sign <= 0f ||
                RoadPoint.Dot(ahead, tile.Join.Sample(to).Forward) * sign <= 0f) return false;
            pass = new RoadEndPass(tile.Join, from, to, outer, nativeEnter, nativeExit);
            return true;

            bool SameJoin(int nx, int nz) => TryEndTile(nx, nz, out var other) && other.Join == tile.Join &&
                _city.GetCell(nx, nz).Type == CellType.Road &&
                (_city.SegmentAt(nx, nz) != 0 || _legacyEndCells.Contains(CitySimulation.CellIndex(nx, nz)));
        }

        private static bool Joinable(RoadSegment segment) => !segment.diagonalBridge &&
            (segment.type == RoadType.Street || segment.wideAvenue);

        private void IndexEnds(int id, RoadSegment segment, RoadArc arc, bool add)
        {
            if (!Joinable(segment)) return;
            Index(true);
            Index(false);
            void Index(bool start)
            {
                var point = RoadEndJoin.EndSample(arc, start, 0f, out _);
                if (add)
                {
                    if (!_roadEnds.TryGetValue(point, out var ends)) _roadEnds.Add(point, ends = new List<(int, bool)>(2));
                    ends.Add((id, start));
                }
                else if (_roadEnds.TryGetValue(point, out var ends))
                {
                    ends.Remove((id, start));
                    if (ends.Count == 0) _roadEnds.Remove(point);
                }
            }
        }

        internal bool TryEndTile(int x, int z, out RoadEndJoin.Tile tile)
        {
            tile = null;
            if (_roadEnds.Count == 0 || !CitySimulation.IsInBounds(x,z)) return false;
            if (_endTopology != _city.Roads.TopologyVersion || _endRules != RulesStamp) RebuildEndTiles();
            return _endTiles.TryGetValue(CitySimulation.CellIndex(x,z), out tile);
        }

        private void RebuildEndTiles()
        {
            _endTiles.Clear();
            _legacyEndCells.Clear();
            _endTopology = _city.Roads.TopologyVersion;
            _endRules = RulesStamp;
            foreach (var pair in _roadEnds)
            {
                if (pair.Value.Count == 1)
                {
                    var e = pair.Value[0];
                    if (TryLegacyJoin(pair.Key, _arcs[e.Id], e.Start, _wideAvenues.ContainsKey(e.Id), e.Id,
                        out var legacy, out var cells))
                    {
                        foreach (var entry in legacy.MakeTiles()) _endTiles.Add(entry.Key, entry.Value);
                        _legacyEndCells.UnionWith(cells);
                    }
                    continue;
                }
                if (pair.Value.Count != 2) continue;
                var a = pair.Value[0];
                var b = pair.Value[1];
                if (a.Id == b.Id || !RoadEndJoin.TryCreate(_arcs[a.Id], a.Start, _wideAvenues.ContainsKey(a.Id),
                    _arcs[b.Id], b.Start, _wideAvenues.ContainsKey(b.Id), out var join, out _)) continue;
                var tiles = join.MakeTiles();
                if (!ClearJoin(tiles, a.Id, b.Id)) continue;
                foreach (var entry in tiles) _endTiles.Add(entry.Key, entry.Value);
            }
        }

        // The tile that made the last ClearJoin call fail, or -1. The preview marks it as blocked.
        private int _blockedKey = -1;

        private bool ClearJoin(Dictionary<int,RoadEndJoin.Tile> tiles, int a, int b, HashSet<int> legacy = null)
        {
            _blockedKey = -1;
            foreach (int key in tiles.Keys)
            {
                int x = key / CitySimulation.GridSize, z = key % CitySimulation.GridSize;
                var cell = _city.GetCell(x,z);
                int owner = _city.SegmentAt(x,z);
                if (_endTiles.ContainsKey(key) || !WorldTerrain.IsLand(x,z) || cell.IsBridge ||
                    cell.OverpassAxis != RoadConnections.None || cell.AvenueOverpassStep != 0 ||
                    cell.Type != CellType.Empty && (cell.Type != CellType.Road || !Member(owner, key)))
                    return Blocked(key);
                if (cell.Type != CellType.Road) continue;
                if (legacy != null && !KeepsGridRules(x, z)) return Blocked(key);
                // A grid arm entering from outside the patch turns an end join into a junction.
                var links = _city.Roads.SurfaceConnections(x,z);
                for (int d = 0; d < 4; d++)
                {
                    if (((int)links & (1 << d)) == 0) continue;
                    var step = Step(d);
                    int nx = x + (int)step.X, nz = z + (int)step.Z;
                    if (!Member(_city.SegmentAt(nx, nz), CitySimulation.CellIndex(nx, nz)))
                        return Blocked(CitySimulation.IsInBounds(nx, nz) ? CitySimulation.CellIndex(nx, nz) : key);
                }
            }
            return true;

            bool Blocked(int at)
            {
                _blockedKey = at;
                return false;
            }

            bool Member(int owner, int key) => owner == 0 ? legacy != null && legacy.Contains(key) : owner == a || owner == b;
        }

        internal bool QuoteEndJoins(RoadSegment segment, out RoadEndJoin first, out RoadEndJoin last,
            out float missing, out RoadPoint issuePoint)
        {
            first = last = null;
            missing = 0f;
            issuePoint = default;
            if (!Joinable(segment)) return true;
            var physical = HighwayGeometry.AvenueCenterline(segment);
            var pa = new RoadPoint(physical.ax, physical.az);
            var pb = new RoadPoint(physical.bx, physical.bz);
            if (_endTopology != _city.Roads.TopologyVersion || _endRules != RulesStamp) RebuildEndTiles();
            var arc = new RoadArc(physical);
            // The point the preview marks: the occupied tile when one blocks the surface, else the end.
            int blocked = -1;
            issuePoint = pa;
            if (!Check(pa, true, out first, out missing))
            {
                if (blocked >= 0) issuePoint = TileCenter(blocked);
                return false;
            }
            issuePoint = pb;
            if (!Check(pb, false, out last, out missing))
            {
                if (blocked >= 0) issuePoint = TileCenter(blocked);
                return false;
            }
            if (first != null && last != null)
            {
                // Two joins on one short road would both rebuild the same tile.
                var a = first.MakeTiles();
                foreach (int key in last.MakeTiles().Keys)
                    if (a.ContainsKey(key))
                    {
                        issuePoint = TileCenter(key);
                        return false;
                    }
            }
            return true;

            static RoadPoint TileCenter(int key) =>
                new RoadPoint(key / CitySimulation.GridSize + .5f, key % CitySimulation.GridSize + .5f);

            bool Check(RoadPoint p, bool start, out RoadEndJoin join, out float shortage)
            {
                join = null;
                shortage = 0f;
                if (!_roadEnds.TryGetValue(p, out var ends) || ends.Count == 0)
                {
                    // An old straight road never blocks the build: it either joins cleanly or stays grid.
                    if (TryLegacyJoin(p, arc, start, segment.wideAvenue, -1, out var legacy, out _)) join = legacy;
                    return true;
                }
                if (ends.Count != 1) return true;
                var target = ends[0];
                var other = _arcs[target.Id];
                // Drawing back along an existing arm uses the regular overlap/upgrade quote.
                RoadEndJoin.EndSample(other,target.Start,0f,out var oldDir);
                RoadEndJoin.EndSample(arc,start,0f,out var newDir);
                if (RoadPoint.Dot(oldDir,newDir) > .99999f &&
                    (other.Sample(other.ClosestDistance(start ? pb : pa),out _) - (start ? pb : pa)).LengthSquared < .001f) return true;
                if (!RoadEndJoin.TryCreate(other, target.Start, _wideAvenues.ContainsKey(target.Id), arc, start,
                        segment.wideAvenue, out join, out shortage)) return false;
                if (ClearJoin(join.MakeTiles(),target.Id,-1)) return true;
                blocked = _blockedKey;
                return false;
            }
        }

        // ---- Straight roads and two-half avenues from old saves ----
        // They are grid cells with no segment. A dead end of one that an authored end meets head on
        // gets a straight virtual arm, so both share the same tapered surface as two authored ends.
        private readonly HashSet<int> _legacyEndCells = new HashSet<int>();
        private int _endRules = int.MinValue;
        private const int LegacyReach = 8;

        private int RulesStamp => unchecked(_city.Roads.Version * 397 ^ _city.BusStopVersion);

        private bool TryLegacyJoin(RoadPoint point, RoadArc authored, bool start, bool authoredWide, int authoredId,
            out RoadEndJoin join, out HashSet<int> cells)
        {
            join = null;
            RoadEndJoin.EndSample(authored, start, 0f, out var away);
            if (!TryLegacyArm(point, away, out var arm, out bool wide, out cells) ||
                !RoadEndJoin.TryCreate(arm, true, wide, authored, start, authoredWide, out join, out _)) return false;
            if (ClearJoin(join.MakeTiles(), authoredId, -1, cells)) return true;
            join = null;
            return false;
        }

        internal bool TryLegacyArm(RoadPoint point, RoadPoint away, out RoadArc arm, out bool wide, out HashSet<int> cells)
        {
            arm = null;
            wide = false;
            cells = null;
            int cx = (int)Math.Floor(point.X), cz = (int)Math.Floor(point.Z);
            if (!CitySimulation.IsInBounds(cx, cz)) return false;
            int found = -1;
            for (int d = 0; d < 4; d++)
            {
                var step = Step(d);
                // Straight on along the authored road is its own arm (or an overlap), not an old road.
                if (RoadPoint.Dot(step, away) > .99999f) continue;
                if (!LegacyColumn(cx + (int)step.X, cz + (int)step.Z, d, point, out bool w, out _)) continue;
                if (found >= 0) return false; // old road on both sides: a junction, not an end
                found = d;
                wide = w;
            }
            if (found < 0) return false;
            var dir = Step(found);
            int axis = (1 << found) | (1 << (found ^ 1));
            // The end cell itself must lead into the old road (and must not already branch sideways).
            var endCell = _city.GetCell(cx, cz);
            if (endCell.Type == CellType.Road &&
                ((int)_city.Roads.SurfaceConnections(cx, cz) & (1 << found)) == 0) return false;
            cells = new HashSet<int>();
            if (endCell.Type == CellType.Road && _city.SegmentAt(cx, cz) == 0)
            {
                if (((int)_city.Roads.SurfaceConnections(cx, cz) & ~axis & ~TwinBits(cx, cz)) != 0) return false;
                cells.Add(CitySimulation.CellIndex(cx, cz));
            }
            int columns = 0;
            for (int i = 1; i <= LegacyReach; i++)
            {
                int x = cx + (int)dir.X * i, z = cz + (int)dir.Z * i;
                if (!LegacyColumn(x, z, found, point, out bool w, out var twin) || w != wide) break;
                int links = (int)_city.Roads.SurfaceConnections(x, z) & ~TwinBits(x, z);
                if ((links & ~axis) != 0) break; // a side branch: stop short of that junction
                if (twin.HasValue)
                {
                    var (tx, tz) = twin.Value;
                    if (((int)_city.Roads.SurfaceConnections(tx, tz) & ~TwinBits(tx, tz) & ~axis) != 0) break;
                    cells.Add(CitySimulation.CellIndex(tx, tz));
                    if (i == 1) AddEndTwin(cells, tx - (int)dir.X, tz - (int)dir.Z);
                }
                cells.Add(CitySimulation.CellIndex(x, z));
                columns = i;
                if ((links & (1 << found)) == 0) break; // far dead end of the old road
            }
            if (columns == 0) return false;
            arm = new RoadArc(RoadSegment.FromBend(point, point + dir * columns, RoadType.Street, 0f));
            return true;

            void AddEndTwin(HashSet<int> into, int x, int z)
            {
                if (CitySimulation.IsInBounds(x, z) && _city.GetCell(x, z).Type == CellType.Road &&
                    _city.SegmentAt(x, z) == 0) into.Add(CitySimulation.CellIndex(x, z));
            }
        }

        private int TwinBits(int x, int z) => (int)_city.AvenueTwin(x, z);

        // One cross-section of an old road: a plain street cell, or one half of a two-cell avenue
        // whose seam runs along the road. Its centreline must pass through the authored end.
        private bool LegacyColumn(int x, int z, int dir, RoadPoint through, out bool wide, out (int X, int Z)? twin)
        {
            wide = false;
            twin = null;
            if (!CitySimulation.IsInBounds(x, z) || _city.SegmentAt(x, z) != 0) return false;
            var cell = _city.GetCell(x, z);
            if (cell.Type != CellType.Road || cell.IsBridge || cell.OverpassAxis != RoadConnections.None ||
                cell.AvenueOverpassStep != 0 || _city.Roads.IsSidewalk(x, z)) return false;
            var step = Step(dir);
            var center = new RoadPoint(x + .5f, z + .5f);
            var side = _city.AvenueTwin(x, z);
            if (side != RoadConnections.None)
            {
                if (cell.RoadType != RoadType.Avenue) return false;
                var (ox, oz) = RoadGraph.Offset(side);
                if ((ox != 0) == (step.X != 0)) return false; // twin lies along the road: not a seam
                int tx = x + ox, tz = z + oz;
                if (!CitySimulation.IsInBounds(tx, tz) || _city.SegmentAt(tx, tz) != 0 ||
                    _city.GetCell(tx, tz).Type != CellType.Road) return false;
                wide = true;
                twin = (tx, tz);
                center = center + new RoadPoint(ox, oz) * .5f;
            }
            else if (cell.RoadType != RoadType.Street) return false;
            return Math.Abs(RoadPoint.Dot(through - center, step.Right)) < .001f;
        }

        // Rules the grid road carries stay on the grid: such a patch keeps its old look and lanes.
        private bool KeepsGridRules(int x, int z)
        {
            var cell = _city.GetCell(x, z);
            if (cell.RoadType == RoadType.OneWay || cell.OneWayExit != RoadConnections.None ||
                _city.Roads.GetEdit(x, z) != 0 || _city.HasCrosswalk(x, z) ||
                _city.BusBaySide(x, z, true) != RoadConnections.None) return false;
            for (int d = 0; d < 4; d++)
            {
                var step = Step(d);
                int nx = x + (int)step.X, nz = z + (int)step.Z;
                if (CitySimulation.IsInBounds(nx, nz) && _city.IsBusStop(CitySimulation.CellIndex(nx, nz))) return false;
            }
            return true;
        }

        // Compares the current end tiles with what a renderer last drew and lists every tile that
        // appeared, vanished or changed shape, then records the current state in <drawn>.
        internal void ChangedEndTiles(Dictionary<int, int> drawn, List<int> changed)
        {
            changed.Clear();
            if (_roadEnds.Count == 0 && drawn.Count == 0) return;
            if (_roadEnds.Count != 0 &&
                (_endTopology != _city.Roads.TopologyVersion || _endRules != RulesStamp)) RebuildEndTiles();
            if (_roadEnds.Count == 0) _endTiles.Clear();
            foreach (var pair in drawn)
                if (!_endTiles.TryGetValue(pair.Key, out var tile) || Signature(tile) != pair.Value) changed.Add(pair.Key);
            foreach (var pair in _endTiles)
                if (!drawn.ContainsKey(pair.Key)) changed.Add(pair.Key);
            if (changed.Count == 0) return;
            drawn.Clear();
            foreach (var pair in _endTiles) drawn.Add(pair.Key, Signature(pair.Value));

            static int Signature(RoadEndJoin.Tile tile)
            {
                var hash = new HashCode();
                var join = tile.Join;
                hash.Add(join.TrimA); hash.Add(join.TrimB); hash.Add(join.WideA); hash.Add(join.WideB);
                foreach (float t in new[] { 0f, .5f, 1f })
                {
                    var s = join.Section(t);
                    hash.Add(s.Center.X); hash.Add(s.Center.Z); hash.Add(s.Shoulder);
                }
                foreach (float edge in tile.Edges) hash.Add(edge);
                hash.Add(tile.Strips.Count);
                return hash.ToHashCode();
            }
        }
    }
}
