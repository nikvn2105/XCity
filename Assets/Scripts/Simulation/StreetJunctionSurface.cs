using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum StreetLayer { Asphalt, Curb, Dash, DoubleLine }

    internal sealed class StreetFace
    {
        internal readonly int Road;
        internal readonly StreetLayer Layer;
        internal readonly RoadPoint[] Points;
        private readonly float _left, _right, _bottom, _top;

        internal StreetFace(int road, StreetLayer layer, RoadPoint[] points)
        {
            Road = road;
            Layer = layer;
            Points = points;
            _left = _right = points[0].X;
            _bottom = _top = points[0].Z;
            foreach (var p in points)
            {
                _left = Math.Min(_left, p.X); _right = Math.Max(_right, p.X);
                _bottom = Math.Min(_bottom, p.Z); _top = Math.Max(_top, p.Z);
            }
        }

        // Faces are convex. Keep asphalt before sidewalks, and a single owner for equal materials.
        // Paint stops where the other street enters. The same polygons are used for drawing and clipping.
        internal void Subtract(StreetFace other, List<StreetFace> result)
        {
            if (Road == other.Road || other.Layer > StreetLayer.Curb || Layer < other.Layer ||
                Layer == other.Layer && Road < other.Road || _left >= other._right || _right <= other._left ||
                _bottom >= other._top || _top <= other._bottom || Separated(Points, other.Points) ||
                Separated(other.Points, Points))
            {
                result.Add(this);
                return;
            }

            ReadOnlySpan<RoadPoint> remaining = Points;
            for (int i = 0; i < other.Points.Length; i++)
            {
                var origin = other.Points[i];
                var inward = (other.Points[(i + 1) % other.Points.Length] - origin).Right;
                if (inward.LengthSquared == 0f) continue;
                var outside = new RoadPoint[remaining.Length * 2];
                int n = RoadRibbonClip.HalfPlane(remaining, outside, origin, inward * -1f);
                if (HasArea(outside.AsSpan(0, n)))
                {
                    Array.Resize(ref outside, n);
                    result.Add(new StreetFace(Road, Layer, outside));
                }
                var inside = new RoadPoint[remaining.Length * 2];
                n = RoadRibbonClip.HalfPlane(remaining, inside, origin, inward);
                if (!HasArea(inside.AsSpan(0, n))) break;
                remaining = inside.AsSpan(0, n);
            }
        }

        private static bool HasArea(ReadOnlySpan<RoadPoint> points)
        {
            float area = 0f;
            for (int i = 2; i < points.Length; i++)
                area += RoadPoint.Dot((points[i - 1] - points[0]).Right, points[i] - points[0]);
            return Math.Abs(area) > 1e-7f;
        }

        private static bool Separated(RoadPoint[] a, RoadPoint[] b)
        {
            for (int i = 0; i < a.Length; i++)
            {
                var origin = a[i];
                var inward = (a[(i + 1) % a.Length] - origin).Right;
                if (inward.LengthSquared == 0f) continue;
                bool outside = true;
                foreach (var p in b)
                    if (RoadPoint.Dot(p - origin, inward) > 0f) { outside = false; break; }
                if (outside) return true;
            }
            return false;
        }
    }

    internal sealed partial class RoadCurveGeometry
    {
        private readonly Dictionary<int, List<(int Id, RoadCurveCell Span)>> _overlappingStreets =
            new Dictionary<int, List<(int, RoadCurveCell)>>();
        private readonly Dictionary<int, List<StreetFace>> _streetSurfaces = new Dictionary<int, List<StreetFace>>();
        private readonly HashSet<int> _splineJunctions = new HashSet<int>();

        // A topology edit invalidates the polygons. Only clip slices actually requested by a renderer or parcel.
        private readonly Dictionary<int, List<StreetFace>> _streetSources = new Dictionary<int, List<StreetFace>>();

        internal bool HasStreetSurface(int x, int z)
        {
            if (_overlappingStreets.Count == 0 || !CitySimulation.IsInBounds(x, z)) return false;
            if (_cornerTopology != _city.Roads.TopologyVersion) RebuildStreetCorners();
            return _streetSources.ContainsKey(CitySimulation.CellIndex(x, z));
        }

        internal bool TryGetStreetSurface(int x, int z, out List<StreetFace> faces)
        {
            faces = null;
            if (!HasStreetSurface(x, z)) return false;
            int key = CitySimulation.CellIndex(x, z);
            if (_streetSurfaces.TryGetValue(key, out faces)) return true;
            faces = new List<StreetFace>(Source(key));
            var next = new List<StreetFace>();
            foreach (int near in Neighborhood(x, z, 3))
            {
                if (!_streetSources.ContainsKey(near)) continue;
                if (!_overlappingStreets.ContainsKey(near) && !_overlappingStreets.ContainsKey(key) &&
                    _city.SegmentAt(near / CitySimulation.GridSize, near % CitySimulation.GridSize) == _city.SegmentAt(x, z))
                    continue;
                foreach (var mask in Source(near))
                {
                    if (mask.Layer > StreetLayer.Curb) continue;
                    next.Clear();
                    foreach (var piece in faces) piece.Subtract(mask, next);
                    (faces, next) = (next, faces);
                }
            }
            _streetSurfaces.Add(key, faces);
            return true;
        }

        private List<StreetFace> Source(int key)
        {
            var faces = _streetSources[key];
            if (faces != null) return faces;
            int x = key / CitySimulation.GridSize, z = key % CitySimulation.GridSize;
            faces = new List<StreetFace>();
            AddSpan(faces, _city.SegmentAt(x, z), _cells[key]);
            if (_overlappingStreets.TryGetValue(key, out var extras))
            {
                foreach (var extra in extras) AddSpan(faces, extra.Id, extra.Span);
                if (_splineJunctions.Contains(key))
                    foreach (var extra in extras)
                    {
                        AddStreetMouth(faces, extra.Span, _cells[key].Arc);
                        AddStreetMouth(faces, _cells[key], extra.Span.Arc);
                    }
            }
            return _streetSources[key] = faces;
        }

        private static void AddStreetMouth(List<StreetFace> faces, RoadCurveCell branch, RoadArc through)
        {
            if (!branch.HasPrevious) Connect(branch.Start, 1f);
            if (!branch.HasNext) Connect(branch.End, -1f);

            void Connect(float end, float sign)
            {
                RoadPoint junction = branch.Arc.Sample(end, out var tangent);
                RoadPoint sideArm = tangent * sign;
                float along = through.ClosestDistance(junction);
                RoadPoint center = through.Sample(along, out var throughArm);
                if ((center - junction).LengthSquared > .0004f || along < .35f || through.Length - along < .35f)
                    return;
                RoundArm(throughArm, through.Length - along);
                RoundArm(throughArm * -1f, along);

                void RoundArm(RoadPoint arm, float available)
                {
                    float cross = RoadPoint.Dot(arm, sideArm.Right);
                    if (Math.Abs(cross) < .30f || RoadPoint.Dot(arm, sideArm) > .76f) return;
                    float side = Math.Sign(cross);
                    RoadPoint mainNormal = arm.Right * -side, branchNormal = sideArm.Right * side;
                    Fill(RoadCatalog.StreetHalfWidth, StreetLayer.Asphalt, -2);
                    Fill(RoadCatalog.StreetShoulder, StreetLayer.Curb, -1);

                    void Fill(float width, StreetLayer layer, int id)
                    {
                        RoadPoint firstEdge = center + mainNormal * width;
                        RoadPoint secondEdge = junction + branchNormal * width;
                        float firstLength = RoadPoint.Dot(secondEdge - firstEdge, sideArm.Right) / cross;
                        float secondLength = RoadPoint.Dot(firstEdge - secondEdge, arm.Right) / -cross;
                        float reach = Math.Min(.28f, Math.Min(available - firstLength, branch.Arc.Length - secondLength));
                        if (firstLength < 0f || secondLength < 0f || reach < .05f) return;
                        RoadPoint corner = firstEdge + arm * firstLength;
                        RoadPoint a = corner + arm * reach;
                        RoadPoint b = corner + sideArm * reach;
                        if (RoadPoint.Dot((a - corner).Right, b - corner) < 0f) (a, b) = (b, a);
                        RoadPoint previous = a;
                        for (int i = 1; i <= 6; i++)
                        {
                            float t = i / 6f, u = 1f - t;
                            RoadPoint next = a * (u * u) + corner * (2f * t * u) + b * (t * t);
                            faces.Add(new StreetFace(id, layer, new[] { corner, previous, next }));
                            previous = next;
                        }
                    }
                }
            }
        }

        internal bool JoinsGrid(RoadCurveCell span, RoadPoint neighbor, bool exists)
        {
            if (!Join(neighbor, exists)) return false;
            int x = (int)neighbor.X, z = (int)neighbor.Z;
            return !HasStreetSurface(x, z) &&
                (!TryGetStreetCorner(x, z, out var corner) || !corner.Contains(span.Arc));
        }

        private void RebuildStreetSurfaces()
        {
            _streetPasses.Clear();
            _streetSurfaces.Clear();
            _splineJunctions.Clear();
            _streetSources.Clear();
            // Rasterized diagonals can touch for several cells beyond their first shared cell.
            // Follow that cluster until the streets separate or meet a grid road.
            var pending = new Queue<int>();
            foreach (int key in _overlappingStreets.Keys) Enqueue(key);
            while (pending.Count > 0)
            {
                int key = pending.Dequeue();
                foreach (int near in Neighborhood(key / CitySimulation.GridSize, key % CitySimulation.GridSize, 1))
                    Enqueue(near);
            }

            void Enqueue(int key)
            {
                if (_splineJunctions.Contains(key)) return;
                int x = key / CitySimulation.GridSize, z = key % CitySimulation.GridSize;
                if (IsJunction(x, z) && SplineNeighborhood(x, z))
                {
                    _splineJunctions.Add(key);
                    pending.Enqueue(key);
                }
            }

            foreach (int key in _splineJunctions)
            foreach (int near in Neighborhood(key / CitySimulation.GridSize, key % CitySimulation.GridSize, 2))
            {
                if (_streetSources.ContainsKey(near) || _streetCorners.ContainsKey(near)) continue;
                int x = near / CitySimulation.GridSize, z = near % CitySimulation.GridSize;
                if (!Street(x, z) || !_cells.ContainsKey(near) || IsJunction(x, z) && !_splineJunctions.Contains(near)) continue;
                _streetSources.Add(near, null);
            }

            bool Street(int x, int z)
            {
                int id = _city.SegmentAt(x, z);
                return id != 0 && _city.GetCell(x, z).RoadType == RoadType.Street &&
                    _city.RoadSegments[id].type == RoadType.Street;
            }

            bool SplineNeighborhood(int x, int z)
            {
                int key = CitySimulation.CellIndex(x, z);
                if (!Street(x, z) || _streetCorners.ContainsKey(key)) return false;
                if (_memberships[key] > 1 && (!_overlappingStreets.TryGetValue(key, out var extras) ||
                    extras.Count + 1 != _memberships[key])) return false;
                int links = (int)_city.Roads.SurfaceConnections(x, z);
                for (int d = 0; d < 4; d++)
                {
                    RoadPoint step = Step(d);
                    if ((links & (1 << d)) != 0 && !Street(x + (int)step.X, z + (int)step.Z)) return false;
                }
                return true;
            }
        }

        private static IEnumerable<int> Neighborhood(int x, int z, int radius)
        {
            for (int i = Math.Max(0, x - radius); i <= Math.Min(CitySimulation.GridSize - 1, x + radius); i++)
            for (int j = Math.Max(0, z - radius); j <= Math.Min(CitySimulation.GridSize - 1, z + radius); j++)
                yield return CitySimulation.CellIndex(i, j);
        }

        private void AddSpan(List<StreetFace> faces, int id, RoadCurveCell span)
        {
            const float half = RoadCatalog.StreetHalfWidth, shoulder = RoadCatalog.StreetShoulder;
            bool joinStart = Grid(span.Previous, span.HasPrevious), joinEnd = Grid(span.Next, span.HasNext);
            float length = span.End - span.Start;
            if (length <= 0f) return;
            bool connectedEnd = _overlappingStreets.ContainsKey(CitySimulation.CellIndex((int)span.Center.X, (int)span.Center.Z));
            float inset = connectedEnd ? 0f : RoadBend.CapInset(length);
            float start = span.HasPrevious ? 0f : inset / length, end = span.HasNext ? 1f : 1f - inset / length;
            int steps = span.RibbonSteps(joinStart || joinEnd);
            for (int i = 0; i < steps; i++)
            {
                float a = start + (end - start) * i / steps, b = start + (end - start) * (i + 1) / steps;
                Strip(a, b, -half, half, StreetLayer.Asphalt);
                Strip(a, b, -shoulder, -half, StreetLayer.Curb, -.5f);
                Strip(a, b, half, shoulder, StreetLayer.Curb, rightMouth: .5f);
                if (span.DashAt(i, steps)) Strip(a, b, -.010f, .010f, StreetLayer.Dash);
                Strip(a, b, -.027f, -.014f, StreetLayer.DoubleLine);
                Strip(a, b, .014f, .027f, StreetLayer.DoubleLine);
            }
            if (!span.HasPrevious) Cap(start, -1f);
            if (!span.HasNext) Cap(end, 1f);

            bool Grid(RoadPoint p, bool exists) => Join(p, exists) &&
                !_splineJunctions.Contains(CitySimulation.CellIndex((int)p.X, (int)p.Z)) &&
                (!_streetCorners.TryGetValue(CitySimulation.CellIndex((int)p.X, (int)p.Z), out var c) || !c.Contains(span.Arc));

            void Strip(float a, float b, float left, float right, StreetLayer layer, float? leftMouth = null, float? rightMouth = null)
            {
                var p = span.Sample(a, left, joinStart, joinEnd, leftMouth, leftMouth);
                var q = span.Sample(b, left, joinStart, joinEnd, leftMouth, leftMouth);
                var r = span.Sample(b, right, joinStart, joinEnd, rightMouth, rightMouth);
                var s = span.Sample(a, right, joinStart, joinEnd, rightMouth, rightMouth);
                faces.Add(new StreetFace(id, layer, new[] { p, q, r, s }));
            }

            void Cap(float t, float sign)
            {
                var center = span.Arc.Sample(span.Start + t * length, out var tangent);
                var outward = tangent * sign;
                float depth = connectedEnd ? shoulder : inset;
                var outer = center + outward.Right * shoulder;
                var inner = center + outward.Right * half;
                for (int i = 1; i <= 12; i++)
                {
                    float angle = i * (MathF.PI / 12f);
                    var nextOuter = RoadBend.CapPoint(center, outward, MathF.Sin(angle), MathF.Cos(angle), shoulder, depth);
                    var nextInner = RoadBend.CapPoint(center, outward, MathF.Sin(angle), MathF.Cos(angle), half, depth * half / shoulder);
                    faces.Add(new StreetFace(id, StreetLayer.Asphalt, new[] { center, nextInner, inner }));
                    faces.Add(new StreetFace(id, StreetLayer.Curb, new[] { inner, nextInner, nextOuter, outer }));
                    inner = nextInner;
                    outer = nextOuter;
                }
            }
        }
    }
}
