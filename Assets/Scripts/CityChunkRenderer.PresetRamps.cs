using System;
using UnityEngine;

namespace XCity
{
    internal sealed partial class CityChunkRenderer
    {
        private HighwayRamp RampLanding(int x, int z)
        {
            var ramp = _city.PresetRampAt(x, z);
            if (ramp == null || _city.GetCell(x, z).Type != CellType.Road ||
                _city.GetCell(x, z).RoadType == RoadType.Highway) return null;
            int road = ramp.Saved.road;
            if (ramp.Heading < 2 ? z != road % CitySimulation.GridSize : x != road / CitySimulation.GridSize)
                return null;
            var span = ramp.Tiles[CitySimulation.CellIndex(x, z)];
            return ramp.Length * (span.Last + 1) / ramp.Steps >= ramp.FlatEnd ? ramp : null;
        }

        private void AddSurfaceOutsideRamp(MeshBuilder mesh, HighwayRamp ramp, int x, int z, Vector3 center,
            float lift, Color32 color, ReadOnlySpan<RoadPoint> rectangle, RoadPoint curbNormal = default,
            DiamondInterchange diamond = null)
        {
            var cuts = RampCuts(ramp, diamond, x, z);
            var curb = new RoadPoint(x + .5f, z + .5f) + curbNormal * RoadHalfWidthRatio(_city.GetCell(x, z).RoadType);
            Emit(rectangle, 0);

            void Emit(ReadOnlySpan<RoadPoint> polygon, int step)
            {
                if (polygon.Length < 3) return;
                Span<RoadPoint> ribbon = stackalloc RoadPoint[4];
                Span<RoadPoint> remaining = stackalloc RoadPoint[polygon.Length + 4];
                Span<RoadPoint> clipped = stackalloc RoadPoint[remaining.Length];
                for (; step < cuts.Count; step++)
                {
                    cuts.Quad(step, ribbon);
                    // Keep the street edge stripe where the branch is already entirely on the street.
                    if (curbNormal.LengthSquared > 0f &&
                        RoadPoint.Dot(ribbon[0] - curb, curbNormal) <= 0f && RoadPoint.Dot(ribbon[1] - curb, curbNormal) <= 0f &&
                        RoadPoint.Dot(ribbon[2] - curb, curbNormal) <= 0f && RoadPoint.Dot(ribbon[3] - curb, curbNormal) <= 0f)
                        continue;
                    polygon.CopyTo(remaining);
                    int count = polygon.Length;
                    for (int edge = 0; edge < 4 && count >= 3; edge++)
                    {
                        RoadPoint a = ribbon[edge], b = ribbon[(edge + 1) % 4];
                        count = RoadRibbonClip.HalfPlane(remaining.Slice(0, count), clipped, a, (a - b).Right);
                        clipped.Slice(0, count).CopyTo(remaining);
                    }
                    if (count < 3) continue;

                    polygon.CopyTo(remaining);
                    count = polygon.Length;
                    for (int edge = 0; edge < 4 && count >= 3; edge++)
                    {
                        RoadPoint a = ribbon[edge], b = ribbon[(edge + 1) % 4];
                        var part = remaining.Slice(0, count);
                        int outside = RoadRibbonClip.HalfPlane(part, clipped, a, (b - a).Right);
                        Emit(clipped.Slice(0, outside), step + 1);
                        count = RoadRibbonClip.HalfPlane(part, clipped, a, (a - b).Right);
                        clipped.Slice(0, count).CopyTo(remaining);
                    }
                    return;
                }

                Vector3 start = LocalRibbonPoint(polygon[0], x, z, center, lift);
                for (int i = 2; i < polygon.Length; i++)
                {
                    RoadPoint edge = polygon[i - 1] - polygon[0];
                    if (Math.Abs(RoadPoint.Dot(polygon[i] - polygon[0], edge.Right)) < 1e-7f) continue;
                    mesh.AddTriangle(start, LocalRibbonPoint(polygon[i - 1], x, z, center, lift),
                        LocalRibbonPoint(polygon[i], x, z, center, lift), Vector3.up, color);
                }
            }
        }

        private RampCutPolygons RampCuts(HighwayRamp ramp, DiamondInterchange diamond, int x, int z)
        {
            int tile = CitySimulation.CellIndex(x, z);
            if (ramp != null)
            {
                var span = ramp.Tiles[tile];
                int first = Math.Max(span.First, (int)(ramp.FlatEnd / ramp.Length * ramp.Steps));
                return new RampCutPolygons(RampVisual(ramp), first, span.Last - first + 1);
            }
            return diamond != null && diamond.RampTiles.TryGetValue(tile, out var slices)
                ? new RampCutPolygons(slices) : default;
        }

        private readonly struct RampCutPolygons
        {
            private readonly RampSurfaceProfile _profile;
            private readonly int _first;
            private readonly System.Collections.Generic.List<(DiamondRamp Ramp, int Step)> _slices;
            internal readonly int Count;

            internal RampCutPolygons(RampSurfaceProfile profile, int first, int count)
            { _profile = profile; _first = first; _slices = null; Count = count; }

            internal RampCutPolygons(System.Collections.Generic.List<(DiamondRamp Ramp, int Step)> slices)
            { _profile = default; _first = 0; _slices = slices; Count = slices.Count; }

            internal void Quad(int step, Span<RoadPoint> quad)
            {
                if (_slices == null) _profile.Quad(_first + step, quad);
                else
                {
                    var (ramp, at) = _slices[step];
                    DiamondVisualQuad(ramp, at, quad);
                }
            }
        }

        private RampSurfaceProfile RampVisual(HighwayRamp ramp)
        {
            int x = ramp.Saved.road / CitySimulation.GridSize, z = ramp.Saved.road % CitySimulation.GridSize;
            var links = _city.Roads.SurfaceConnections(x, z);
            bool terminal = links is RoadConnections.North or RoadConnections.South or RoadConnections.East or RoadConnections.West;
            var end = ramp.SampleOutward(ramp.Length, out var heading, out _, out _);
            float alignment = terminal ? RoadPoint.Dot(new RoadPoint(x + .5f, z + .5f) - end, heading.Right) : 0f;
            float street = RoadHalfWidthRatio(_city.GetCell(x, z).RoadType);
            return new RampSurfaceProfile(ramp, terminal ? street : street - HighwayRamp.StreetLane - .01f, alignment, terminal);
        }

        private readonly struct RampSurfaceProfile
        {
            private readonly HighwayRamp _ramp;
            private readonly float _endWidth, _alignment;
            private readonly bool _terminal;

            internal RampSurfaceProfile(HighwayRamp ramp, float endWidth, float alignment, bool terminal)
            {
                _ramp = ramp;
                _endWidth = endWidth;
                _alignment = alignment;
                _terminal = terminal;
            }

            internal float EdgeMark(float distance) => Mathf.Lerp(.937f, _terminal ? .26f / _endWidth : .937f, Approach(distance));

            private float Approach(float distance)
            {
                float finish = _ramp.Length - ElevatedHighway.TileSize;
                float start = Math.Max(_ramp.TaperLength, finish - 4f * ElevatedHighway.TileSize);
                return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, finish, distance));
            }

            internal RoadPoint Section(float distance, out RoadPoint bearing, out float width, out float grade)
            {
                // Align the rendered mouth before the last section reaches the receiving road.
                float t = Approach(distance);
                var point = _ramp.SampleOutward(distance, out bearing, out _, out grade);
                width = Mathf.Lerp(HighwayRamp.HalfWidth, _endWidth, t);
                return point + bearing.Right * (_alignment * t);
            }

            internal void Quad(int step, Span<RoadPoint> quad)
            {
                var a = Section(_ramp.Length * step / _ramp.Steps, out var first, out var aw, out _);
                var b = Section(_ramp.Length * (step + 1) / _ramp.Steps, out var last, out var bw, out _);
                Quad(a, first.Right, aw, b, last.Right, bw, -1f, 1f, quad);
            }

            internal static void Quad(RoadPoint a, RoadPoint acrossA, float aw, RoadPoint b, RoadPoint acrossB, float bw,
                float left, float right, Span<RoadPoint> quad)
            {
                quad[0] = a + acrossA * (left * aw);
                quad[1] = a + acrossA * (right * aw);
                quad[2] = b + acrossB * (right * bw);
                quad[3] = b + acrossB * (left * bw);
            }
        }

        private void AddPresetRamp(MeshBuilder mesh, int x, int z, Vector3 center, bool near)
        {
            var ramp = _city.PresetRampAt(x, z);
            if (ramp == null) return;
            int key = CitySimulation.CellIndex(x, z);
            var span = ramp.Tiles[key];
            mesh.SetFrame(center, 0);
            mesh.WetSurface = true;
            var cell = _city.GetCell(x, z);
            bool landing = RampLanding(x, z) != null;
            var deck = ramp.Saved.elevated ? _city.ElevatedHighways[ramp.Parent] : null;
            var highway = deck?.Geometry ?? _city.Highways[ramp.Parent];
            var visual = RampVisual(ramp);
            int road = ramp.Saved.road;
            var roadColor = GetRoadColor(road / CitySimulation.GridSize, road % CitySimulation.GridSize);
            RoadConnections links = landing ? _city.Roads.SurfaceConnections(x, z) : RoadConnections.None;
            float roadHalfWidth = RoadHalfWidthRatio(cell.RoadType);
            var edge = new Color32(126, 141, 146, 255);
            var concrete = new Color32(136, 140, 138, 255);
            for (int step = span.First; step <= span.Last; step++)
            {
                float from = ramp.Length * step / ramp.Steps;
                float to = ramp.Length * (step + 1) / ramp.Steps;
                RoadPoint a = visual.Section(from, out var heading, out float startWidth, out float grade);
                RoadPoint b = visual.Section(to, out var ahead, out float endWidth, out _);
                float transition = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ramp.FlatStart, ramp.FlatEnd, (from + to) * .5f));
                var asphalt = deck == null ? roadColor : Color32.Lerp(HighwayDeckAsphalt, roadColor, transition);
                // The existing pavement owns the overlap so there is no rectangular cap over its shoulder.
                DrawStrip(-1f, 1f, RoadY - .006f, asphalt,
                    new Vector3(-heading.X * grade, 1f, -heading.Z * grade).normalized);
                if (near && !_infoView)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float offset = side * visual.EdgeMark(from), nextOffset = side * visual.EdgeMark(to);
                        var point = (a + heading.Right * (offset * startWidth) + b + ahead.Right * (nextOffset * endWidth)) * .5f;
                        if (HighwayRibbonContains(highway, point) || PointIsOnStreet(point)) continue;
                        DrawStrip(offset - .026f, offset + .026f, PaintY + .003f, Paint, Vector3.up, nextOffset - offset);
                    }

                if (ramp.Height((from + to) * .5f) - center.y < .42f || from < ramp.TaperLength) continue;
                DrawStrip(-1f, 1f, -ElevatedHighway.DeckThickness, concrete, Vector3.down);
                for (int side = -1; side <= 1; side += 2)
                {
                    RoadPoint left = a + heading.Right * (side * startWidth), right = b + ahead.Right * (side * endWidth);
                    var facing = heading.Right * side;
                    DrawWall(left, right, from, to, -ElevatedHighway.DeckThickness, RoadY, facing, concrete);
                    if (from > ramp.FlatStart)
                        DrawWall(left, right, from, to, RoadY, RoadY + .27f, facing, edge);
                }

                void DrawStrip(float left, float right, float lift, Color32 color, Vector3 normal, float shift = 0f)
                {
                    Span<RoadPoint> quad = stackalloc RoadPoint[4];
                    Span<RoadPoint> clipped = stackalloc RoadPoint[8];
                    RampSurfaceProfile.Quad(a, heading.Right, startWidth, b + ahead.Right * (shift * endWidth),
                        ahead.Right, endWidth, left, right, quad);
                    int count = HighwayGeometry.ClipToTile(quad, x, z, clipped);
                    if (count < 3) return;
                    Vector3 start = Point(clipped[0], Offset(clipped[0]), lift);
                    for (int i = 2; i < count; i++)
                        mesh.AddTriangle(start, Point(clipped[i - 1], Offset(clipped[i - 1]), lift),
                            Point(clipped[i], Offset(clipped[i]), lift), normal, color);

                    float Offset(RoadPoint p)
                    {
                        float after = Math.Max(0f, RoadPoint.Dot(p - a, heading));
                        float before = Math.Max(0f, RoadPoint.Dot(b - p, ahead));
                        return from + (to - from) * after / Math.Max(.00001f, after + before);
                    }
                }
            }
            mesh.WetSurface = false;
            if (ramp.Piers.TryGetValue(key, out float support))
            {
                RoadPoint p = ramp.SampleOutward(support, out _, out _, out _);
                float height = ramp.Height(support) - center.y - ElevatedHighway.DeckThickness;
                Vector3 column = Point(p, support, -ElevatedHighway.DeckThickness) - Vector3.up * (height * .5f);
                mesh.AddBox(column, new Vector3(.78f, height, .78f), concrete, concrete);
            }

            bool PointIsOnStreet(RoadPoint point)
            {
                if (!landing) return false;
                float u = point.X - x - .5f, v = point.Z - z - .5f;
                if (Math.Abs(u) <= roadHalfWidth)
                {
                    if (Math.Abs(v) <= roadHalfWidth) return true;
                    return (links & (v > 0f ? RoadConnections.North : RoadConnections.South)) != 0;
                }
                return Math.Abs(v) <= roadHalfWidth &&
                    (links & (u > 0f ? RoadConnections.East : RoadConnections.West)) != 0;
            }

            Vector3 Point(RoadPoint p, float distance, float lift) =>
                new Vector3((p.X - x - .5f) * _cellSize, ramp.Height(distance) - center.y + lift,
                    (p.Z - z - .5f) * _cellSize);

            void DrawWall(RoadPoint a, RoadPoint b, float from, float to, float bottom, float top, RoadPoint face, Color32 color)
            {
                float first = 0f, last = 1f;
                var delta = b - a;
                if (!Clip(a.X, delta.X, x, ref first, ref last) || !Clip(a.Z, delta.Z, z, ref first, ref last)) return;
                RoadPoint left = a + delta * first, right = a + delta * last;
                float leftS = from + (to - from) * first, rightS = from + (to - from) * last;
                Vector3 normal = new Vector3(face.X, 0f, face.Z);
                mesh.AddQuad(Point(left, leftS, bottom), Point(right, rightS, bottom),
                    Point(right, rightS, top), Point(left, leftS, top), normal, color);
            }

            static bool Clip(float point, float delta, int tile, ref float first, ref float last)
            {
                if (Math.Abs(delta) < .00001f) return point >= tile && point <= tile + 1f;
                float a = (tile - point) / delta, b = (tile + 1f - point) / delta;
                first = Math.Max(first, Math.Min(a, b)); last = Math.Min(last, Math.Max(a, b));
                return first < last;
            }
        }
    }
}
