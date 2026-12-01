using System;
using UnityEngine;

namespace XCity
{
    internal sealed partial class CityChunkRenderer
    {
        private RoadConnections PresetRampMouth(int x, int z)
        {
            var ramp = _city.PresetRampAt(x, z);
            if (ramp == null) return RoadConnections.None;
            int road = ramp.Saved.road;
            return ramp.Heading switch
            {
                0 when z == road % CitySimulation.GridSize => RoadConnections.South,
                1 when z == road % CitySimulation.GridSize => RoadConnections.North,
                2 when x == road / CitySimulation.GridSize => RoadConnections.East,
                3 when x == road / CitySimulation.GridSize => RoadConnections.West,
                _ => RoadConnections.None
            };
        }

        private void AddPresetRamp(MeshBuilder mesh, int x, int z, Vector3 center, bool near)
        {
            var ramp = _city.PresetRampAt(x, z);
            if (ramp == null) return;
            int key = CitySimulation.CellIndex(x, z);
            var span = ramp.Tiles[key];
            mesh.SetFrame(center, 0);
            mesh.WetSurface = true;
            var asphalt = new Color32(65, 73, 80, 255);
            var edge = new Color32(126, 141, 146, 255);
            var concrete = new Color32(136, 140, 138, 255);
            for (int step = span.First; step <= span.Last; step++)
            {
                float from = ramp.Length * step / ramp.Steps;
                float to = ramp.Length * (step + 1) / ramp.Steps;
                RoadPoint a = ramp.SampleOutward(from, out var heading, out _, out float grade);
                RoadPoint b = ramp.SampleOutward(to, out var ahead, out _, out _);
                DrawStrip(step, HighwayRamp.HalfWidth, 0f, RoadY + .015f, asphalt,
                    new Vector3(-heading.X * grade, 1f, -heading.Z * grade).normalized);
                if (near && !_infoView)
                    for (int side = -1; side <= 1; side += 2)
                        DrawStrip(step, .009f, side * .328f, PaintY + .018f, Paint, Vector3.up);

                if (ramp.Height((from + to) * .5f) - center.y < .42f || from < ramp.TaperLength) continue;
                DrawStrip(step, HighwayRamp.HalfWidth, 0f, -ElevatedHighway.DeckThickness, concrete, Vector3.down);
                for (int side = -1; side <= 1; side += 2)
                {
                    float offset = side * HighwayRamp.HalfWidth;
                    RoadPoint left = a + heading.Right * offset, right = b + ahead.Right * offset;
                    var facing = heading.Right * side;
                    DrawWall(left, right, from, to, -ElevatedHighway.DeckThickness, RoadY, facing, concrete);
                    if (from > ramp.TaperLength + 5f)
                        DrawWall(left, right, from, to, RoadY, RoadY + .27f, facing, edge);
                }

                void DrawStrip(int at, float width, float offset, float lift, Color32 color, Vector3 normal)
                {
                    Span<RoadPoint> quad = stackalloc RoadPoint[4];
                    Span<RoadPoint> clipped = stackalloc RoadPoint[8];
                    ramp.Quad(at, width, offset, quad);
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
