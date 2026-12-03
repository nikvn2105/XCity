using System;
using System.Collections.Generic;

namespace XCity
{
    internal readonly struct RoadPoint
    {
        internal readonly float X, Z;
        internal RoadPoint(float x, float z) { X = x; Z = z; }
        internal float LengthSquared => X * X + Z * Z;
        internal float Length => (float)Math.Sqrt(LengthSquared);
        internal RoadPoint Unit => LengthSquared > 1e-10f ? this / Length : new RoadPoint(1f, 0f);
        internal RoadPoint Right => new RoadPoint(Z, -X);
        internal static float Dot(RoadPoint a, RoadPoint b) => a.X * b.X + a.Z * b.Z;
        public static RoadPoint operator +(RoadPoint a, RoadPoint b) => new RoadPoint(a.X + b.X, a.Z + b.Z);
        public static RoadPoint operator -(RoadPoint a, RoadPoint b) => new RoadPoint(a.X - b.X, a.Z - b.Z);
        public static RoadPoint operator *(RoadPoint a, float b) => new RoadPoint(a.X * b, a.Z * b);
        public static RoadPoint operator /(RoadPoint a, float b) => a * (1f / b);
    }

    internal readonly struct RoadSnapCandidate
    {
        internal readonly RoadPoint Point, Heading;
        internal readonly RoadArc Arc;
        internal readonly int Segment, Cell;
        internal readonly bool Endpoint;

        internal RoadSnapCandidate(RoadPoint point, RoadPoint heading, RoadArc arc, int segment, int cell, bool endpoint)
        {
            Point = point;
            Heading = heading;
            Arc = arc;
            Segment = segment;
            Cell = cell;
            Endpoint = endpoint;
        }

        internal bool SameRoad(RoadSnapCandidate other) => Segment != 0 ? Segment == other.Segment :
            other.Segment == 0 && Cell == other.Cell;

        internal bool TryPerpendicular(RoadPoint anchor, float reach, out RoadSnapCandidate snapped)
        {
            snapped = default;
            if (Endpoint || Heading.LengthSquared == 0f) return false;
            RoadPoint point, heading;
            RoadArc arc = Arc;
            if (arc == null)
            {
                float shift = RoadPoint.Dot(anchor - Point, Heading);
                if (Math.Abs(shift) > reach) return false;
                point = Point + Heading * shift;
                if (Math.Floor(point.X) != Math.Floor(Point.X) || Math.Floor(point.Z) != Math.Floor(Point.Z)) return false;
                heading = Heading;
            }
            else
            {
                float center = arc.ClosestDistance(Point);
                float left = Math.Max(0f, center - reach), right = Math.Min(arc.Length, center + reach);
                float leftSlope = Along(left), rightSlope = Along(right);
                if (leftSlope * rightSlope > 0f) return false;

                for (int i = 0; i < 16; i++)
                {
                    float middle = (left + right) * .5f;
                    float slope = Along(middle);
                    if (slope * leftSlope > 0f) { left = middle; leftSlope = slope; }
                    else right = middle;
                }
                point = arc.Sample((left + right) * .5f, out heading);
            }
            snapped = new RoadSnapCandidate(point, heading, Arc, Segment, Cell, false);
            return true;

            float Along(float distance)
            {
                var pointOnArc = arc.Sample(distance, out var tangent);
                return RoadPoint.Dot(pointOnArc - anchor, tangent);
            }
        }
    }

    internal readonly struct RoadBend
    {
        internal readonly RoadPoint First, Second, Center;
        internal readonly float FirstLength, SecondLength, Radius;

        internal RoadBend(RoadPoint tile, RoadPoint intersection, RoadPoint first, RoadPoint second)
        {
            First = first;
            Second = second;
            FirstLength = .5f - RoadPoint.Dot(intersection - tile, first);
            SecondLength = .5f - RoadPoint.Dot(intersection - tile, second);
            Radius = Math.Min(FirstLength, SecondLength);
            Center = intersection + (first + second) * Radius;
        }

        internal RoadPoint Point(float sin, float cos, float firstRadius, float secondRadius) =>
            Center - First * (sin * secondRadius) - Second * (cos * firstRadius);

        internal static RoadPoint CapPoint(RoadPoint center, RoadPoint outward, float sin, float cos,
            float halfWidth, float depth) => center + outward.Right * (cos * halfWidth) + outward * (sin * depth);

        internal static float CapInset(float length) => Math.Min(.26f, length * .38f);
    }

    internal sealed class StreetCorner
    {
        internal readonly RoadPoint Point, Split, FirstOutside, SecondOutside;
        internal readonly float BendRadius;
        internal readonly int X, Z, Radius;
        internal readonly (RoadArc Arc, RoadPoint Direction, bool StartsHere) First, Second;
        private readonly RoadPoint _bendCenterOffset, _bendTangent;
        private readonly float _bendSetback, _bendSweep;

        internal StreetCorner(RoadPoint point, (RoadArc Arc, RoadPoint Direction, bool StartsHere) first,
            (RoadArc Arc, RoadPoint Direction, bool StartsHere) second)
        {
            Point = point;
            First = first;
            Second = second;
            X = (int)point.X;
            Z = (int)point.Z;
            Split = (first.Direction - second.Direction).Unit;
            float side = RoadPoint.Dot(first.Direction.Right, second.Direction) < 0f ? 1f : -1f;
            FirstOutside = first.Direction.Right * side;
            SecondOutside = second.Direction.Right * -side;
            float cosine = RoadPoint.Dot(first.Direction, second.Direction);
            float setbackPerRadius = MathF.Sqrt((1f + cosine) / (1f - cosine));
            Radius = 1 + (int)Math.Ceiling(RoadCatalog.StreetShoulder * setbackPerRadius);

            // Keep the original outside arc and round the inside of a near-square turn separately.
            BendRadius = Math.Abs(cosine) <= .01f ? RoadCatalog.StreetShoulder + .075f : 0f;
            _bendSetback = BendRadius * setbackPerRadius;
            _bendCenterOffset = first.Direction * _bendSetback - FirstOutside * BendRadius;
            _bendSweep = MathF.Acos(-cosine);
            _bendTangent = FirstOutside.Right *
                MathF.Sign(RoadPoint.Dot(FirstOutside.Right, SecondOutside));
        }

        internal RoadPoint BendOutsideAt(float fraction)
        {
            if (fraction == 0f) return FirstOutside;
            if (fraction == 1f) return SecondOutside;
            float angle = fraction * _bendSweep;
            return FirstOutside * MathF.Cos(angle) + _bendTangent * MathF.Sin(angle);
        }

        internal RoadPoint BendPoint(float offset, RoadPoint outside)
        {
            float blend = BendBlend(offset);
            return Point + _bendCenterOffset * blend + outside * (offset + BendRadius * blend);
        }

        internal float BendStart(float offset) => _bendSetback * BendBlend(offset);

        private static float BendBlend(float offset)
        {
            const float half = RoadCatalog.StreetHalfWidth;
            return Math.Clamp((half - offset) / (2f * half), 0f, 1f);
        }

        internal bool Contains(RoadArc arc) => arc == First.Arc || arc == Second.Arc;
        internal float Reach => (Radius + 1f) * 1.42f;
    }

    // Distances are in cell units. The table is shared by meshes, walkers and all traffic lanes.
    internal sealed class RoadArc
    {
        private readonly RoadSegment _segment;
        private readonly float[] _distances;
        private readonly RoadPoint[] _samples;
        private readonly RoadPoint _streetAxis;
        internal float Length => _distances[_distances.Length - 1];
        internal bool IsStraightStreet => _streetAxis.LengthSquared != 0f;

        internal RoadArc(RoadSegment segment)
        {
            _segment = segment;
            var a = new RoadPoint(segment.ax, segment.az);
            var b = new RoadPoint(segment.bx, segment.bz);
            var c = new RoadPoint(segment.cx, segment.cz);
            if (segment.type == RoadType.Street && !segment.starterCubic)
            {
                const float tolerance = 0.001f;
                if (Math.Abs(a.Z - b.Z) < tolerance && Math.Abs(a.Z - c.Z) < tolerance)
                    _streetAxis = new RoadPoint(1f, 0f);
                else if (Math.Abs(a.X - b.X) < tolerance && Math.Abs(a.X - c.X) < tolerance)
                    _streetAxis = new RoadPoint(0f, 1f);
            }
            int steps = Math.Max(16, (int)Math.Ceiling(8f * ((a - c).Length + (c - b).Length)));
            _distances = new float[steps + 1];
            _samples = new RoadPoint[steps + 1];
            _samples[0] = a;
            var previous = a;
            for (int i = 1; i <= steps; i++)
            {
                RoadPoint point = At(i / (float)steps);
                _distances[i] = _distances[i - 1] + (point - previous).Length;
                _samples[i] = point;
                previous = point;
            }
        }

        private RoadPoint At(float t)
        {
            var (x, z) = _segment.At(t);
            return new RoadPoint(x, z);
        }

        internal RoadPoint Sample(float distance, out RoadPoint forward) => Sample(distance, out forward, out _);

        internal RoadPoint Sample(float distance, out RoadPoint forward, out float parameter)
        {
            distance = Math.Max(0f, Math.Min(Length, distance));
            int index = Array.BinarySearch(_distances, distance);
            if (index < 0) index = ~index;
            index = Math.Max(1, index);
            float from = _distances[index - 1], to = _distances[index];
            float t = (index - 1 + (to > from ? (distance - from) / (to - from) : 0f)) / (_distances.Length - 1);
            parameter = t;
            if (_segment.starterCubic)
            {
                float u = 1f - t;
                forward = (new RoadPoint(_segment.cx - _segment.ax, _segment.cz - _segment.az) * (u * u) +
                    new RoadPoint(_segment.c2x - _segment.cx, _segment.c2z - _segment.cz) * (2f * u * t) +
                    new RoadPoint(_segment.bx - _segment.c2x, _segment.bz - _segment.c2z) * (t * t)).Unit;
                return At(t);
            }
            forward = (new RoadPoint(_segment.cx - _segment.ax, _segment.cz - _segment.az) * (1f - t) +
                new RoadPoint(_segment.bx - _segment.cx, _segment.bz - _segment.cz) * t).Unit;
            return At(t);
        }

        internal float ClosestDistance(RoadPoint point) => ClosestDistance(point, 0f, Length);

        internal float ClosestDistance(RoadPoint point, float from, float to)
        {
            int first = Array.BinarySearch(_distances, from), last = Array.BinarySearch(_distances, to);
            first = first < 0 ? ~first - 1 : first;
            last = last < 0 ? ~last : last;
            float best = float.PositiveInfinity, distance = from;
            for (int i = first + 1; i <= last; i++)
            {
                RoadPoint a = _samples[i - 1], b = _samples[i];
                RoadPoint ab = b - a;
                float length = _distances[i] - _distances[i - 1];
                if (length <= 1e-7f) continue;
                float t = ab.LengthSquared > 0f
                    ? Math.Clamp(RoadPoint.Dot(point - a, ab) / ab.LengthSquared,
                        Math.Max(0f, (from - _distances[i - 1]) / length),
                        Math.Min(1f, (to - _distances[i - 1]) / length)) : 0f;
                float error = (a + ab * t - point).LengthSquared;
                if (error < best)
                {
                    best = error;
                    distance = _distances[i - 1] + t * length;
                }
            }
            return distance;
        }

        // Both adjoining cells use the same mouth, on their shared edge.
        internal static RoadPoint Edge(RoadPoint a, RoadPoint b) => (a + b) * 0.5f;

        internal RoadPoint JunctionShift(RoadPoint a, RoadPoint b)
        {
            if (Math.Abs(RoadPoint.Dot(b - a, _streetAxis)) != 1f) return default;
            RoadPoint across = _streetAxis.Right;
            float offset = RoadPoint.Dot(new RoadPoint(_segment.ax, _segment.az) - Edge(a, b), across);
            // Keep the entire asphalt width inside the junction edge.
            const float limit = 0.5f - RoadCatalog.StreetHalfWidth;
            return across * Math.Clamp(offset, -limit, limit);
        }

        internal RoadPoint Facing(RoadPoint lot, out float distanceSquared)
        {
            RoadPoint point = Sample(ClosestDistance(lot), out RoadPoint tangent);
            RoadPoint toRoad = point - lot;
            distanceSquared = toRoad.LengthSquared;
            RoadPoint normal = tangent.Right;
            return RoadPoint.Dot(normal, toRoad) >= 0f ? normal : normal * -1f;
        }
    }

    internal sealed class RoadCurveCell
    {
        internal readonly RoadArc Arc;
        internal readonly RoadPoint Center, Previous, Next;
        internal readonly float Start, End;
        internal readonly bool HasPrevious, HasNext;

        internal RoadCurveCell(RoadArc arc, RoadPoint center, RoadPoint previous, RoadPoint next,
            bool hasPrevious, bool hasNext, float start, float end)
        {
            Arc = arc; Center = center; Previous = previous; Next = next;
            HasPrevious = hasPrevious; HasNext = hasNext; Start = start; End = end;
        }

        internal int RibbonSteps(bool joined)
        {
            Arc.Sample(Start, out RoadPoint entry);
            Arc.Sample(End, out RoadPoint exit);
            float turn = (float)Math.Acos(Math.Max(-1f, Math.Min(1f, RoadPoint.Dot(entry, exit))));
            // The seam correction can bend more sharply than the underlying Bézier in this slice.
            return Math.Max(joined ? 12 : 2, Math.Max((int)Math.Ceiling((End - Start) * 2f), (int)Math.Ceiling(turn * 6f)));
        }

        internal bool DashAt(int step, int steps) =>
            (Start + (End - Start) * (step + 0.5f) / steps) % 1.10f < 0.55f;

        internal RoadPoint Sample(float progress, float side, bool joinStart, bool joinEnd,
            float? startSide = null, float? endSide = null)
        {
            float length = End - Start;
            float distance = progress == 1f ? End : Start + length * progress;
            // Use up to one cell of arc to leave a junction. When both ends join,
            // reserve half of that range for each so their corrections cannot overlap.
            float blendRange = Math.Min(1f, length) * (joinStart && joinEnd ? 0.5f : 1f);
            if (joinStart && progress == 0f) return Mouth(Previous, Center, startSide ?? side);
            if (joinEnd && progress == 1f) return Mouth(Center, Next, endSide ?? side);

            RoadPoint point = Rail(distance);
            if (blendRange <= 1e-5f) return point;
            if (joinStart && distance - Start < blendRange)
                point += Correction(Start, Previous, Center, startSide ?? side, distance - Start, 1f);
            if (joinEnd && End - distance < blendRange)
                point += Correction(End, Center, Next, endSide ?? side, End - distance, -1f);
            return point;

            RoadPoint Rail(float at)
            {
                RoadPoint onArc = Arc.Sample(at, out RoadPoint direction);
                return onArc + direction.Right * side;
            }

            RoadPoint Mouth(RoadPoint a, RoadPoint b, float mouthSide)
            {
                RoadPoint across = (b - a).Right;
                // The outer sidewalk still fills the junction edge.
                if (Math.Abs(mouthSide) < 0.5f)
                {
                    float shift = RoadPoint.Dot(Arc.JunctionShift(a, b), across);
                    if (shift != 0f) mouthSide = Math.Clamp(mouthSide + shift, -0.5f, 0.5f);
                }
                return RoadArc.Edge(a, b) + across * mouthSide;
            }

            RoadPoint Correction(float at, RoadPoint a, RoadPoint b, float mouthSide, float fromEdge, float sign)
            {
                RoadPoint rail = Rail(at);
                float delta = Math.Min(0.01f, blendRange);
                RoadPoint towardCurve = (Rail(at + delta * sign) - rail) / delta;
                float u = fromEdge / blendRange, weight = 1f - u;
                // Hermite correction: match the grid approach direction at the seam,
                // then merge back into the Bézier with continuous direction.
                return (Mouth(a, b, mouthSide) - rail) * (weight * weight * (1f + 2f * u)) +
                    ((b - a) * sign - towardCurve) * (blendRange * u * weight * weight);
            }
        }
    }

    internal static class RoadRibbonClip
    {
        internal static int Rectangle(ReadOnlySpan<RoadPoint> polygon, Span<RoadPoint> result,
            float left, float bottom, float right, float top)
        {
            Span<RoadPoint> buffer = stackalloc RoadPoint[polygon.Length + 4];
            int n = HalfPlane(polygon, buffer, true, left, true);
            if (n < 3) return 0;
            n = HalfPlane(buffer.Slice(0, n), result, true, right, false);
            if (n < 3) return 0;
            n = HalfPlane(result.Slice(0, n), buffer, false, bottom, true);
            return n < 3 ? 0 : HalfPlane(buffer.Slice(0, n), result, false, top, false);
        }

        internal static void DrapeOverTile(ReadOnlySpan<RoadPoint> polygon, TerrainPatch patch, int x, int z,
            int divisions, Action<RoadPoint, RoadPoint, RoadPoint, float, float, float> emit)
        {
            int capacity = polygon.Length + 5;
            Span<RoadPoint> west = stackalloc RoadPoint[capacity];
            Span<RoadPoint> column = stackalloc RoadPoint[capacity];
            Span<RoadPoint> south = stackalloc RoadPoint[capacity];
            Span<RoadPoint> square = stackalloc RoadPoint[capacity];
            Span<RoadPoint> face = stackalloc RoadPoint[capacity];
            float step = 1f / divisions;
            for (int u = 0; u < divisions; u++)
            {
                float left = x + u * step, right = left + step;
                int n = HalfPlane(polygon, west, true, left, true);
                if (n < 3) continue;
                n = HalfPlane(west.Slice(0, n), column, true, right, false);
                if (n < 3) continue;
                for (int v = 0; v < divisions; v++)
                {
                    float bottom = z + v * step, top = bottom + step;
                    int m = HalfPlane(column.Slice(0, n), south, false, bottom, true);
                    if (m < 3) continue;
                    m = HalfPlane(south.Slice(0, m), square, false, top, false);
                    if (m < 3) continue;

                    // Match the ground mesh's SW–NE diagonal and interpolate on each face.
                    var origin = new RoadPoint(left, bottom);
                    float sw = patch.Sample(left - x, bottom - z);
                    float ne = patch.Sample(right - x, top - z);
                    float se = patch.Sample(right - x, bottom - z);
                    float nw = patch.Sample(left - x, top - z);
                    EmitFace(face.Slice(0, HalfPlane(square.Slice(0, m), face, origin, new RoadPoint(1f, -1f))),
                        origin, sw, se - sw, ne - se);
                    EmitFace(face.Slice(0, HalfPlane(square.Slice(0, m), face, origin, new RoadPoint(-1f, 1f))),
                        origin, sw, ne - nw, nw - sw);
                }
            }

            void EmitFace(ReadOnlySpan<RoadPoint> points, RoadPoint origin, float sw, float dx, float dz)
            {
                if (points.Length < 3) return;
                RoadPoint a = points[0];
                float ay = Height(a);
                for (int i = 2; i < points.Length; i++)
                {
                    RoadPoint b = points[i - 1], c = points[i];
                    RoadPoint ab = b - a, ac = c - a;
                    if (Math.Abs(ab.X * ac.Z - ab.Z * ac.X) < 1e-7f) continue;
                    emit(a, b, c, ay, Height(b), Height(c));
                }

                float Height(RoadPoint p) => sw + (dx * (p.X - origin.X) + dz * (p.Z - origin.Z)) / step;
            }
        }

        internal static bool Contains(ReadOnlySpan<RoadPoint> polygon, RoadPoint point)
        {
            bool left = false, right = false;
            for (int i = 0; i < polygon.Length; i++)
            {
                RoadPoint edge = polygon[(i + 1) % polygon.Length] - polygon[i];
                float side = RoadPoint.Dot(point - polygon[i], edge.Right);
                left |= side < -1e-6f;
                right |= side > 1e-6f;
                if (left && right) return false;
            }
            return left || right;
        }

        internal static int HalfPlane(ReadOnlySpan<RoadPoint> input, Span<RoadPoint> output,
            RoadPoint origin, RoadPoint normal)
        {
            int count = 0;
            RoadPoint previous = input[input.Length - 1];
            float a = RoadPoint.Dot(previous - origin, normal);
            foreach (RoadPoint point in input)
            {
                float b = RoadPoint.Dot(point - origin, normal);
                if (a < 0f && b > 0f || a > 0f && b < 0f)
                    output[count++] = previous + (point - previous) * (a / (a - b));
                if (b >= 0f) output[count++] = point;
                previous = point;
                a = b;
            }
            return count;
        }

        // The clip polygon is counter-clockwise in XZ, as used by ramp quads.
        internal static bool ClipSegment(ReadOnlySpan<RoadPoint> polygon, RoadPoint a, RoadPoint b,
            ref float first, ref float last)
        {
            for (int i = 0; i < polygon.Length; i++)
            {
                RoadPoint origin = polygon[i], normal = (origin - polygon[(i + 1) % polygon.Length]).Right;
                float start = RoadPoint.Dot(a - origin, normal), end = RoadPoint.Dot(b - origin, normal);
                if (start < 0f && end < 0f) return false;
                if (start < 0f) first = Math.Max(first, start / (start - end));
                else if (end < 0f) last = Math.Min(last, start / (start - end));
                if (first >= last) return false;
            }
            return true;
        }

        internal static int HalfPlane(ReadOnlySpan<RoadPoint> input, Span<RoadPoint> output,
            bool useX, float boundary, bool positive)
        {
            int count = 0;
            RoadPoint previous = input[input.Length - 1];
            float a = Coordinate(previous) - boundary;
            foreach (RoadPoint point in input)
            {
                float b = Coordinate(point) - boundary;
                if ((a < 0f && b > 0f) || (a > 0f && b < 0f))
                {
                    RoadPoint crossing = previous + (point - previous) * (a / (a - b));
                    output[count++] = useX ? new RoadPoint(boundary, crossing.Z) : new RoadPoint(crossing.X, boundary);
                }
                if (positive ? b >= 0f : b <= 0f) output[count++] = point;
                previous = point;
                a = b;
            }
            return count;

            float Coordinate(RoadPoint p) => useX ? p.X : p.Z;
        }
    }

    internal sealed partial class RoadCurveGeometry
    {
        private readonly CitySimulation _city;
        private readonly Dictionary<int, RoadCurveCell> _cells = new Dictionary<int, RoadCurveCell>();
        private readonly Dictionary<int, RoadArc> _arcs = new Dictionary<int, RoadArc>();
        private readonly Dictionary<int, int> _memberships = new Dictionary<int, int>();
        private readonly Dictionary<int, List<(int X, int Z)>> _paths = new Dictionary<int, List<(int X, int Z)>>();
        private readonly Dictionary<int, StreetCorner> _streetCorners = new Dictionary<int, StreetCorner>();
        private readonly Dictionary<RoadPoint, List<(int Id, bool Start)>> _roadEnds = new Dictionary<RoadPoint, List<(int, bool)>>();
        private readonly Dictionary<int, RoadEndJoin.Tile> _endTiles = new Dictionary<int, RoadEndJoin.Tile>();
        private int _endTopology = -1;
        private int _cornerTopology = -1;

        internal RoadCurveGeometry(CitySimulation city)
        {
            _city = city;
            foreach (var entry in city.RoadSegments) Add(entry.Key, entry.Value);
            city.RoadSegmentChanged += Changed;
        }

        private readonly Dictionary<int, HighwayGeometry> _wideAvenues = new Dictionary<int, HighwayGeometry>();

        internal bool TryGetWideAvenue(int x, int z, out HighwayGeometry.Slice slice)
        {
            slice = default;
            return _wideAvenues.TryGetValue(_city.SegmentAt(x, z), out var geometry) &&
                geometry.Tiles.TryGetValue(CitySimulation.CellIndex(x, z), out slice);
        }

        private void Changed(int id, RoadSegment segment, bool added)
        {
            _endTopology = _cornerTopology = -1;
            if (added) { Add(id, segment); return; }
            foreach (var (x, z) in _paths[id])
            {
                int index = CitySimulation.CellIndex(x, z);
                if (_cells.TryGetValue(index, out var span) && span.Arc == _arcs[id]) _cells.Remove(index);
                if (_overlappingStreets.TryGetValue(index, out var extra))
                {
                    extra.RemoveAll(entry => entry.Id == id);
                    if (extra.Count == 0) _overlappingStreets.Remove(index);
                }
                if (_memberships[index] == 1) _memberships.Remove(index);
                else _memberships[index]--;
            }
            IndexEnds(id, segment, _arcs[id], false);
            _wideAvenues.Remove(id);
            _paths.Remove(id);
            _arcs.Remove(id);
        }

        private void Add(int id, RoadSegment segment)
        {
            HighwayGeometry avenue = null;
            if (segment.wideAvenue && HighwayGeometry.TryCreateAvenue(segment, out avenue))
                _wideAvenues[id] = avenue;
            var arc = avenue != null ? avenue.Arc : new RoadArc(segment);
            var path = CitySimulation.RasterizeSegment(segment);
            _arcs[id] = arc;
            IndexEnds(id, segment, arc, true);
            _paths[id] = path;
            if (avenue != null)
            {
                _paths[id] = new List<(int X, int Z)>(avenue.Tiles.Count);
                foreach (int tile in avenue.Tiles.Keys)
                    _paths[id].Add((tile / CitySimulation.GridSize, tile % CitySimulation.GridSize));
            }
            foreach (var (x, z) in _paths[id])
            {
                int index = CitySimulation.CellIndex(x, z);
                _memberships.TryGetValue(index, out int count);
                _memberships[index] = count + 1;
            }
            var cuts = new float[path.Count + 1];
            cuts[path.Count] = arc.Length;
            float minimum = arc.Length / (path.Count * 32f);
            for (int i = 1; i < path.Count; i++)
            {
                float nearEdge = arc.ClosestDistance(RoadArc.Edge(Center(path[i - 1]), Center(path[i])));
                cuts[i] = Math.Max(cuts[i - 1] + minimum, Math.Min(arc.Length - (path.Count - i) * minimum, nearEdge));
            }
            for (int i = 0; i < path.Count; i++)
            {
                var (x, z) = path[i];
                int index = CitySimulation.CellIndex(x, z);
                bool owner = _city.SegmentAt(x, z) == id && !_cells.ContainsKey(index);
                if (!owner && segment.type != RoadType.Street) continue;
                bool before = i > 0, after = i + 1 < path.Count;
                var span = new RoadCurveCell(arc, Center(path[i]), before ? Center(path[i - 1]) : default,
                    after ? Center(path[i + 1]) : default, before, after, cuts[i], cuts[i + 1]);
                if (owner) _cells[index] = span;
                else
                {
                    if (!_overlappingStreets.TryGetValue(index, out var extra))
                        _overlappingStreets[index] = extra = new List<(int, RoadCurveCell)>();
                    extra.Add((id, span));
                }
            }

            static RoadPoint Center((int X, int Z) p) => new RoadPoint(p.X + 0.5f, p.Z + 0.5f);
        }

        internal bool TryGet(int x, int z, out RoadCurveCell cell)
        {
            cell = null;
            return (uint)x < CitySimulation.GridSize && (uint)z < CitySimulation.GridSize &&
                _cells.TryGetValue(CitySimulation.CellIndex(x, z), out cell);
        }

        internal bool TryGetStreetCorner(int x, int z, out StreetCorner corner)
        {
            corner = null;
            if (!CitySimulation.IsInBounds(x, z) || _arcs.Count < 2) return false;
            if (_cornerTopology != _city.Roads.TopologyVersion) RebuildStreetCorners();
            return _streetCorners.TryGetValue(CitySimulation.CellIndex(x, z), out corner);
        }

        private void RebuildStreetCorners()
        {
            _cornerTopology = _city.Roads.TopologyVersion;
            _streetCorners.Clear();
            var endpoints = new Dictionary<RoadPoint, List<(int Id, RoadPoint Direction, bool StartsHere)>>();
            foreach (var pair in _city.RoadSegments)
            {
                RoadSegment segment = pair.Value;
                if (segment.type != RoadType.Street || segment.starterCubic) continue;
                var first = new RoadPoint(segment.ax, segment.az);
                var last = new RoadPoint(segment.bx, segment.bz);
                var control = new RoadPoint(segment.cx, segment.cz);
                if ((control - RoadArc.Edge(first, last)).LengthSquared > 1e-6f) continue;
                RoadPoint direction = (last - first).Unit;
                AddEndpoint(first, pair.Key, direction, true);
                AddEndpoint(last, pair.Key, direction * -1f, false);
            }

            foreach (var pair in endpoints)
            {
                if (pair.Value.Count != 2) continue;
                var a = pair.Value[0];
                var b = pair.Value[1];
                float cosine = RoadPoint.Dot(a.Direction, b.Direction);
                if (cosine < -.01f || cosine >= .95f) continue;
                var corner = new StreetCorner(pair.Key, (_arcs[a.Id], a.Direction, a.StartsHere),
                    (_arcs[b.Id], b.Direction, b.StartsHere));
                if (corner.First.Arc.Length <= corner.Reach || corner.Second.Arc.Length <= corner.Reach ||
                    !CanRender(corner, a.Id, b.Id)) continue;
                for (int x = corner.X - corner.Radius; x <= corner.X + corner.Radius; x++)
                for (int z = corner.Z - corner.Radius; z <= corner.Z + corner.Radius; z++)
                    _streetCorners.Add(CitySimulation.CellIndex(x, z), corner);
            }

            RebuildStreetSurfaces();

            void AddEndpoint(RoadPoint point, int id, RoadPoint direction, bool startsHere)
            {
                if (!endpoints.TryGetValue(point, out var ends))
                    endpoints.Add(point, ends = new List<(int, RoadPoint, bool)>());
                ends.Add((id, direction, startsHere));
            }

            bool CanRender(StreetCorner corner, int first, int second)
            {
                for (int x = corner.X - corner.Radius; x <= corner.X + corner.Radius; x++)
                for (int z = corner.Z - corner.Radius; z <= corner.Z + corner.Radius; z++)
                {
                    if (!CitySimulation.IsInBounds(x, z) || !WorldTerrain.IsLand(x, z) ||
                        _streetCorners.ContainsKey(CitySimulation.CellIndex(x, z))) return false;
                    if (_city.GetCell(x, z).Type != CellType.Road) continue;
                    int owner = _city.SegmentAt(x, z);
                    if (owner != first && owner != second ||
                        _city.GetCell(x, z).RoadType != RoadType.Street || _city.BusBaySide(x, z) != RoadConnections.None ||
                        _memberships.TryGetValue(CitySimulation.CellIndex(x, z), out int count) && count > 2)
                        return false;
                    var links = _city.Roads.SurfaceConnections(x, z);
                    for (int direction = 0; direction < 4; direction++)
                    {
                        if (((int)links & (1 << direction)) == 0) continue;
                        RoadPoint step = Step(direction);
                        int neighbor = _city.SegmentAt(x + (int)step.X, z + (int)step.Z);
                        if (neighbor != first && neighbor != second) return false;
                    }
                }
                return true;
            }
        }

        internal bool IsJunction(int x, int z)
        {
            if ((uint)x >= CitySimulation.GridSize || (uint)z >= CitySimulation.GridSize || _city.GetCell(x, z).Type != CellType.Road) return false;
            int owner = _city.SegmentAt(x, z);
            _memberships.TryGetValue(CitySimulation.CellIndex(x, z), out int count);
            if (count > 1 || (count > 0 && owner == 0)) return true;
            if (owner == 0) return false;

            if (_wideAvenues.ContainsKey(owner))
            {
                int connections = (int)_city.Roads.GetConnections(x, z);
                for (int dir = 0; dir < 4; dir++)
                {
                    if ((connections & (1 << dir)) == 0) continue;
                    RoadPoint step = Step(dir);
                    if (_city.SegmentAt(x + (int)step.X, z + (int)step.Z) != owner) return true;
                }
                return false;
            }

            if (!TryGet(x, z, out RoadCurveCell span)) return false;
            int links = (int)_city.Roads.GetConnections(x, z), degree = 0;
            for (int dir = 0; dir < 4; dir++)
            {
                if ((links & (1 << dir)) == 0) continue;
                degree++;
                RoadPoint step = Step(dir);
                RoadPoint neighbor = span.Center + step;
                int nx = x + (int)step.X, nz = z + (int)step.Z;
                if (_city.GetCell(nx, nz).RoadType != _city.GetCell(x, z).RoadType ||
                    !FollowsSpan(span, neighbor)) return true;
                if (_city.SegmentAt(nx, nz) != owner &&
                    // The shared cell already renders the junction for a rounded road approach.
                    !(RoadCatalog.HasRoundedEnds(_city.GetCell(x, z).RoadType) &&
                      _memberships.TryGetValue(CitySimulation.CellIndex(nx, nz), out int shared) &&
                      shared > 1)) return true;
            }
            return degree >= 3;
        }

        internal bool Join(RoadPoint neighbor, bool hasNeighbor) =>
            hasNeighbor && IsJunction((int)neighbor.X, (int)neighbor.Z);

        internal RoadPoint JunctionApproachShift(int x, int z, int dx, int dz)
        {
            var center = new RoadPoint(x + 0.5f, z + 0.5f);
            return TryGet(x + dx, z + dz, out var span) && span.Arc.IsStraightStreet && FollowsSpan(span, center) &&
                !IsJunction(x + dx, z + dz)
                ? span.Arc.JunctionShift(span.Center, center) : default;
        }

        private static bool FollowsSpan(RoadCurveCell span, RoadPoint neighbor) =>
            span.HasPrevious && (span.Previous - neighbor).LengthSquared == 0f ||
            span.HasNext && (span.Next - neighbor).LengthSquared == 0f;

        internal bool TryFacing(int x, int z, out RoadPoint facing)
        {
            facing = default;
            float best = float.PositiveInfinity;
            for (int dir = 0; dir < 4; dir++)
            {
                RoadPoint step = Step(dir);
                int owner = _city.SegmentAt(x + (int)step.X, z + (int)step.Z);
                if (owner == 0 || !_arcs.TryGetValue(owner, out RoadArc arc)) continue;
                RoadPoint normal = arc.Facing(new RoadPoint(x + 0.5f, z + 0.5f), out float distance);
                if (distance >= best) continue;
                facing = normal;
                best = distance;
            }
            return best < float.PositiveInfinity;
        }

        internal bool TryProjectStreet(RoadPoint point, float radius, out RoadPoint onRoad,
            out RoadPoint forward, out int roadCell) =>
            TryProjectCenter(point, radius, out onRoad, out forward, out roadCell, streetOnly: true);

        internal bool TryProjectFrontage(RoadPoint point, float radius, RoadPoint excludeFacing,
            out RoadPoint onRoad, out RoadPoint facing, out int roadCell) =>
            TryProjectCenter(point, radius, out onRoad, out facing, out roadCell,
                frontage: true, excludeFacing: excludeFacing);

        internal bool TryProjectRoadCenter(RoadPoint point, float radius, RoadType buildingType, bool elevated,
            out RoadPoint onRoad, out RoadPoint forward) =>
            TryProjectCenter(point, radius, out onRoad, out forward, out _, buildingType == RoadType.Highway, elevated,
                preferStreetEndpoint: buildingType is RoadType.Street or RoadType.Avenue);

        internal void CollectStreetSnapCandidates(RoadPoint point, float radius, List<RoadSnapCandidate> candidates)
        {
            candidates.Clear();
            TryProjectCenter(point, radius, out _, out _, out _, preferStreetEndpoint: true, snapCandidates: candidates);
        }

        private bool TryProjectCenter(RoadPoint point, float radius, out RoadPoint onRoad,
            out RoadPoint forward, out int roadCell, bool highway = false, bool elevated = false, bool streetOnly = false,
            bool frontage = false, RoadPoint excludeFacing = default, bool preferStreetEndpoint = false,
            List<RoadSnapCandidate> snapCandidates = null)
        {
            RoadPoint nearest = default, heading = default;
            int selected = -1;
            float best = radius * radius;
            bool snappedToEndpoint = false;
            float endpointRange = Math.Min(radius, snapCandidates != null ? .4f : .24f);
            int reach = (int)Math.Ceiling(radius) + 1;
            int cx = (int)Math.Floor(point.X), cz = (int)Math.Floor(point.Z);
            Span<int> examined = stackalloc int[(2 * reach + 1) * (2 * reach + 1)];
            int count = 0;
            for (int x = Math.Max(0, cx - reach); x <= Math.Min(CitySimulation.GridSize - 1, cx + reach); x++)
            for (int z = Math.Max(0, cz - reach); z <= Math.Min(CitySimulation.GridSize - 1, cz + reach); z++)
            {
                if (highway)
                {
                    int id = elevated ? _city.ElevatedHighwayAt(x, z) : _city.GroundHighwayAt(x, z);
                    if (id == 0 || examined.Slice(0, count).IndexOf(id) >= 0) continue;
                    examined[count++] = id;
                    HighwayGeometry geometry = elevated ? _city.ElevatedHighways[id].Geometry : _city.Highways[id];
                    // Highways can join at endpoints. A midspan tap must go through the ramp tool.
                    Consider(geometry.Arc.Sample(0f, out var first), first);
                    Consider(geometry.Arc.Sample(geometry.Arc.Length, out var last), last);
                    continue;
                }

                CityCell cell = _city.GetCell(x, z);
                if (cell.Type != CellType.Road || cell.RoadType == RoadType.Highway ||
                    frontage && !HasFrontage(cell) ||
                    streetOnly && cell.RoadType != RoadType.Street || cell.IsBridge ||
                    cell.OverpassAxis != RoadConnections.None || cell.AvenueOverpassStep != 0) continue;
                int owner = _city.SegmentAt(x, z);
                if (frontage && (owner == 0 || IsJunction(x, z)) &&
                    TryFrontageBend(x, z, cell.RoadType, out var bend, out var intersection))
                {
                    RoadPoint radial = bend.Center - point;
                    float a = RoadPoint.Dot(radial, bend.First), b = RoadPoint.Dot(radial, bend.Second);
                    double angle = a <= 0f && b <= 0f ? (a > b ? Math.PI * .5 : 0d) :
                        Math.Clamp(Math.Atan2(a, b), 0d, Math.PI * .5);
                    float sin = (float)Math.Sin(angle), cos = (float)Math.Cos(angle);
                    Consider(bend.Point(sin, cos, bend.Radius, bend.Radius), bend.Second * sin - bend.First * cos);
                    Consider(Arm(bend.First, bend.FirstLength), bend.First);
                    Consider(Arm(bend.Second, bend.SecondLength), bend.Second);
                    continue;

                    RoadPoint Arm(RoadPoint axis, float length) => intersection + axis *
                        Math.Clamp(RoadPoint.Dot(point - intersection, axis), bend.Radius, length);
                }
                if (owner != 0)
                {
                    if (frontage && TryGet(x, z, out var span) && !TryGetWideAvenue(x, z, out _))
                    {
                        Consider(span.Arc.Sample(span.Arc.ClosestDistance(point, span.Start, span.End), out var headingAtRoad),
                            headingAtRoad);
                        continue;
                    }
                    if (examined.Slice(0, count).IndexOf(owner) >= 0 || !_arcs.TryGetValue(owner, out RoadArc arc))
                        continue;
                    examined[count++] = owner;
                    if (streetOnly && _city.RoadSegments[owner].type != RoadType.Street) continue;
                    if (preferStreetEndpoint && Joinable(_city.RoadSegments[owner]))
                    {
                        Consider(arc.Sample(0f, out var startHeading), startHeading, endpoint: true, arc, owner);
                        Consider(arc.Sample(arc.Length, out var endHeading), endHeading, endpoint: true, arc, owner);
                    }
                    Consider(arc.Sample(arc.ClosestDistance(point), out var tangent), tangent, arc: arc, segment: owner);
                    continue;
                }
                if (streetOnly) continue;

                // Legacy roads have no spline. Use the half-segments from the tile center
                // to its shared edges, or the median for two-tile roads.
                var center = new RoadPoint(x + .5f, z + .5f);
                RoadConnections twin = _city.AvenueTwin(x, z);
                if (twin != RoadConnections.None)
                {
                    var (dx, dz) = RoadGraph.Offset(twin);
                    center += new RoadPoint(dx, dz) * .5f;
                }
                RoadConnections links = _city.Roads.SurfaceConnections(x, z) & ~twin;
                for (int dir = 0; dir < 4; dir++)
                {
                    if (((int)links & (1 << dir)) == 0) continue;
                    RoadPoint direction = Step(dir);
                    float d = Math.Clamp(RoadPoint.Dot(point - center, direction), 0f, .5f);
                    Consider(center + direction * d, direction, sourceCell: CitySimulation.CellIndex(x, z));
                }
                if (links == RoadConnections.None) Consider(center, default, sourceCell: CitySimulation.CellIndex(x, z));
            }

            onRoad = nearest;
            forward = heading;
            roadCell = selected;
            return selected >= 0;

            void Consider(RoadPoint projected, RoadPoint tangent, bool endpoint = false, RoadArc arc = null,
                int segment = 0, int sourceCell = -1)
            {
                float distance = (projected - point).LengthSquared;
                int x = (int)Math.Floor(projected.X), z = (int)Math.Floor(projected.Z);
                if (!CitySimulation.IsInBounds(x, z) ||
                    endpoint && distance >= endpointRange * endpointRange) return;
                if (snapCandidates == null && (!endpoint && snappedToEndpoint ||
                    endpoint == snappedToEndpoint && distance >= best)) return;
                CityCell cell = _city.GetCell(x, z);
                if (!highway && (cell.Type != CellType.Road || cell.RoadType == RoadType.Highway ||
                    streetOnly && cell.RoadType != RoadType.Street || frontage && !HasFrontage(cell))) return;
                if (snapCandidates != null)
                {
                    if (distance < radius * radius && HasFrontage(cell))
                        snapCandidates.Add(new RoadSnapCandidate(projected, tangent, arc, segment,
                            sourceCell >= 0 ? sourceCell : CitySimulation.CellIndex(x, z), endpoint));
                    return;
                }
                if (frontage)
                {
                    tangent = tangent.LengthSquared > 0f ? tangent.Right : (projected - point).Unit;
                    if (RoadPoint.Dot(tangent, projected - point) < 0f) tangent *= -1f;
                    if (RoadPoint.Dot(tangent, excludeFacing) > .75f) return;
                }
                snappedToEndpoint = endpoint;
                best = distance;
                nearest = projected;
                heading = tangent;
                selected = CitySimulation.CellIndex(x, z);
            }
        }

        internal static bool HasFrontage(CityCell cell) => cell.Type == CellType.Road &&
            cell.RoadType != RoadType.Highway && !cell.IsBridge && cell.OverpassAxis == RoadConnections.None &&
            cell.AvenueOverpassStep == 0;

        internal RoadPoint FrontagePavingEdge(RoadsideStation pose, float lateral)
        {
            RoadPoint facing = pose.Facing;
            RoadPoint centerline = pose.Center + facing * pose.Setback;
            RoadPoint target = centerline - facing * (pose.HasFrontage ? pose.roadEdge : .42f) + facing.Right * lateral;
            int index = pose.roadPlusOne - 1;
            int x = index / CitySimulation.GridSize, z = index % CitySimulation.GridSize;
            if (CitySimulation.IsInBounds(x, z) && !HasFrontage(_city.GetCell(x, z)) &&
                _city.TryDrivewayRoad(pose, out int replacement))
            {
                x = replacement / CitySimulation.GridSize;
                z = replacement % CitySimulation.GridSize;
                target = CitySimulation.DrivewayTarget(pose) + facing.Right * lateral;
            }
            if (!CitySimulation.IsInBounds(x, z) || !RoadCatalog.HasRoundedEnds(_city.GetCell(x, z).RoadType) ||
                !TryGet(x, z, out var span) || span.HasPrevious && span.HasNext || IsJunction(x, z)) return target;

            float inset = RoadBend.CapInset(span.End - span.Start);
            if (inset <= 0f) return target;
            if (!span.HasPrevious && TryCap(span.Start + inset, -1, out var cap)) return cap;
            return !span.HasNext && TryCap(span.End - inset, 1, out cap) ? cap : target;

            bool TryCap(float at, int sign, out RoadPoint near)
            {
                near = target;
                RoadPoint origin = span.Arc.Sample(at, out var tangent);
                RoadPoint outward = tangent * sign;
                if (RoadPoint.Dot(target - origin, outward) < 0f) return false;
                const float width = RoadCatalog.StreetShoulder;
                RoadPoint previous = origin + outward.Right * width;
                float best = float.PositiveInfinity;
                for (int i = 1; i <= 12; i++)
                {
                    float angle = MathF.PI * i / 12f;
                    RoadPoint next = RoadBend.CapPoint(origin, outward, MathF.Sin(angle), MathF.Cos(angle), width, inset);
                    RoadPoint edge = next - previous;
                    float t = Math.Clamp(RoadPoint.Dot(target - previous, edge) / edge.LengthSquared, 0f, 1f);
                    RoadPoint candidate = previous + edge * t;
                    float distance = (candidate - target).LengthSquared;
                    if (distance < best && RoadPoint.Dot(candidate - origin, facing) <= .01f)
                    {
                        best = distance;
                        near = candidate;
                    }
                    previous = next;
                }
                return best < float.PositiveInfinity;
            }
        }

        private bool TryFrontageBend(int x, int z, RoadType type, out RoadBend bend, out RoadPoint intersection)
        {
            bend = default;
            intersection = new RoadPoint(x + .5f, z + .5f);
            if (!RoadCatalog.HasRoundedEnds(type) || _city.HasCrosswalk(x, z) ||
                _city.BusBaySide(x, z) != RoadConnections.None || _city.DiamondAt(x, z) != null || _city.PresetRampAt(x, z) != null)
                return false;
            int links = (int)_city.Roads.SurfaceConnections(x, z);
            int horizontal = links & 3, vertical = (links >> 2) & 3;
            if (horizontal is not (1 or 2) || vertical is not (1 or 2)) return false;
            RoadPoint a = Step(horizontal - 1), b = Step(vertical + 1);
            if (!RoadCatalog.HasRoundedEnds(_city.GetCell(x + (int)a.X, z + (int)a.Z).RoadType) ||
                !RoadCatalog.HasRoundedEnds(_city.GetCell(x + (int)b.X, z + (int)b.Z).RoadType)) return false;
            RoadPoint center = intersection;
            intersection += JunctionApproachShift(x, z, (int)a.X, (int)a.Z) +
                JunctionApproachShift(x, z, (int)b.X, (int)b.Z);
            bend = new RoadBend(center, intersection, a, b);
            return true;
        }

        internal bool FrontageSurfaceOverlaps(RoadsideStation parcel, int x, int z)
        {
            Span<RoadPoint> polygon = stackalloc RoadPoint[4];
            if (TryGetStreetSurface(x, z, out var faces))
            {
                foreach (var face in faces)
                    if (face.Layer <= StreetLayer.Curb && parcel.OverlapsPolygon(face.Points)) return true;
                return false;
            }
            if (IsJunction(x, z)) return parcel.OverlapsCell(x, z);
            if (TryGetWideAvenue(x, z, out var wide))
            {
                for (int i = wide.First; i <= wide.Last; i++)
                {
                    wide.Geometry.Quad(i, -HighwayGeometry.AvenueHalfWidth, HighwayGeometry.AvenueHalfWidth, polygon);
                    if (parcel.OverlapsPolygon(polygon)) return true;
                }
                return false;
            }
            if (!TryGet(x, z, out var span)) return parcel.OverlapsCell(x, z);
            bool joinStart = JoinsGrid(span, span.Previous, span.HasPrevious), joinEnd = JoinsGrid(span, span.Next, span.HasNext);
            float side = RoadCatalog.IsPaired(_city.GetCell(x, z).RoadType) ? .49f : .445f;
            int steps = span.RibbonSteps(joinStart || joinEnd);
            polygon[0] = span.Sample(0f, -side, joinStart, joinEnd, -.5f, -.5f);
            polygon[3] = span.Sample(0f, side, joinStart, joinEnd, .5f, .5f);
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                polygon[1] = span.Sample(t, -side, joinStart, joinEnd, -.5f, -.5f);
                polygon[2] = span.Sample(t, side, joinStart, joinEnd, .5f, .5f);
                if (parcel.OverlapsPolygon(polygon)) return true;
                polygon[0] = polygon[1];
                polygon[3] = polygon[2];
            }
            return false;
        }

        internal static RoadPoint Step(int dir) => dir switch
        {
            0 => new RoadPoint(-1f, 0f), 1 => new RoadPoint(1f, 0f),
            2 => new RoadPoint(0f, -1f), _ => new RoadPoint(0f, 1f)
        };
    }

    public sealed partial class CitySimulation
    {
        private RoadCurveGeometry _roadCurves;
        internal RoadCurveGeometry RoadCurves => _roadCurves ??= new RoadCurveGeometry(this);
    }
}
