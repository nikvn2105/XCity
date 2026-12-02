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
            foreach (var (origin, inward) in Edges(other.Points))
            {
                var outside = new RoadPoint[remaining.Length + 1];
                int n = RoadRibbonClip.HalfPlane(remaining, outside, origin, inward * -1f);
                if (n >= 3)
                {
                    Array.Resize(ref outside, n);
                    result.Add(new StreetFace(Road, Layer, outside));
                }
                var inside = new RoadPoint[remaining.Length + 1];
                n = RoadRibbonClip.HalfPlane(remaining, inside, origin, inward);
                if (n < 3) break;
                remaining = inside.AsSpan(0, n);
            }
        }

        private static bool Separated(RoadPoint[] a, RoadPoint[] b)
        {
            foreach (var (origin, inward) in Edges(a))
            {
                bool outside = true;
                foreach (var p in b)
                    if (RoadPoint.Dot(p - origin, inward) > 0f) { outside = false; break; }
                if (outside) return true;
            }
            return false;
        }

        private static IEnumerable<(RoadPoint Origin, RoadPoint Inward)> Edges(RoadPoint[] polygon)
        {
            // The ribbon and cap polygons are clockwise in XZ.
            for (int i = 0; i < polygon.Length; i++)
            {
                var p = polygon[i];
                var edge = polygon[(i + 1) % polygon.Length] - p;
                if (edge.LengthSquared > 0f) yield return (p, edge.Right);
            }
        }
    }

    internal sealed partial class RoadCurveGeometry
    {
        private readonly Dictionary<int, List<(int Id, RoadCurveCell Span)>> _overlappingStreets =
            new Dictionary<int, List<(int, RoadCurveCell)>>();
        private readonly Dictionary<int, List<StreetFace>> _streetSurfaces = new Dictionary<int, List<StreetFace>>();
        private readonly HashSet<int> _splineJunctions = new HashSet<int>();

        internal bool TryGetStreetSurface(int x, int z, out List<StreetFace> faces)
        {
            faces = null;
            if (_overlappingStreets.Count == 0 || !CitySimulation.IsInBounds(x, z)) return false;
            if (_cornerTopology != _city.Roads.TopologyVersion) RebuildStreetCorners();
            return _streetSurfaces.TryGetValue(CitySimulation.CellIndex(x, z), out faces);
        }

        internal bool JoinsGrid(RoadCurveCell span, RoadPoint neighbor, bool exists)
        {
            if (!Join(neighbor, exists)) return false;
            int x = (int)neighbor.X, z = (int)neighbor.Z;
            return !TryGetStreetSurface(x, z, out _) &&
                (!TryGetStreetCorner(x, z, out var corner) || !corner.Contains(span.Arc));
        }

        private void RebuildStreetSurfaces()
        {
            _streetSurfaces.Clear();
            _splineJunctions.Clear();
            var raw = new Dictionary<int, List<StreetFace>>();
            foreach (int key in _overlappingStreets.Keys)
            {
                int x = key / CitySimulation.GridSize, z = key % CitySimulation.GridSize;
                if (!SplineNeighborhood(x, z)) continue;
                foreach (int near in Neighborhood(x, z, 1))
                {
                    int nx = near / CitySimulation.GridSize, nz = near % CitySimulation.GridSize;
                    if (SplineNeighborhood(nx, nz) && IsJunction(nx, nz)) _splineJunctions.Add(near);
                }
            }

            foreach (int key in _splineJunctions)
            foreach (int near in Neighborhood(key / CitySimulation.GridSize, key % CitySimulation.GridSize, 2))
            {
                if (raw.ContainsKey(near) || _streetCorners.ContainsKey(near)) continue;
                int x = near / CitySimulation.GridSize, z = near % CitySimulation.GridSize;
                if (!Street(x, z) || !TryGet(x, z, out var span) || IsJunction(x, z) && !_splineJunctions.Contains(near)) continue;
                var faces = new List<StreetFace>();
                raw.Add(near, faces);
                AddSpan(faces, _city.SegmentAt(x, z), span);
                if (_overlappingStreets.TryGetValue(near, out var extras))
                    foreach (var extra in extras) AddSpan(faces, extra.Id, extra.Span);
            }

            // Only compare local slices. Untouched streets continue using the ordinary ribbon mesh.
            foreach (var entry in raw)
            {
                var pieces = new List<StreetFace>(entry.Value);
                var next = new List<StreetFace>();
                foreach (int key in Neighborhood(entry.Key / CitySimulation.GridSize, entry.Key % CitySimulation.GridSize, 3))
                {
                    if (!raw.TryGetValue(key, out var neighbors)) continue;
                    foreach (var mask in neighbors)
                    {
                        if (mask.Layer > StreetLayer.Curb) continue;
                        next.Clear();
                        foreach (var piece in pieces) piece.Subtract(mask, next);
                        (pieces, next) = (next, pieces);
                    }
                }
                _streetSurfaces.Add(entry.Key, pieces);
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
            float inset = connectedEnd ? 0f : Math.Min(.26f, length * .38f);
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
