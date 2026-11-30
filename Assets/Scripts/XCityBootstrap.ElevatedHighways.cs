using System;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private int _pickedElevatedHighway;

        private bool TryPickElevatedHighway(Ray ray, float limit, out int id, out Vector2Int cell)
        {
            id = 0;
            cell = default;
            if (_city.ElevatedHighways.Count == 0) return false;
            int nearest = 0;
            Vector2Int selected = default;
            Span<RoadPoint> quad = stackalloc RoadPoint[4];
            foreach (var entry in _city.ElevatedHighways)
            {
                ElevatedHighway deck = entry.Value;
                HighwayGeometry geometry = deck.Geometry;
                RoadSegment shape = geometry.Segment;
                float margin = HighwayGeometry.HalfWidth;
                float minX = (Math.Min(shape.ax, Math.Min(shape.cx, shape.bx)) - margin) * CellSize;
                float maxX = (Math.Max(shape.ax, Math.Max(shape.cx, shape.bx)) + margin) * CellSize;
                float minZ = (Math.Min(shape.az, Math.Min(shape.cz, shape.bz)) - margin) * CellSize;
                float maxZ = (Math.Max(shape.az, Math.Max(shape.cz, shape.bz)) + margin) * CellSize;
                float low = Math.Min(deck.Height(0f), deck.Height(1f)) - .05f;
                float high = Math.Max(deck.Height(0f), deck.Height(1f)) + deck.Level * ElevatedHighway.LevelRise + .05f;
                var bounds = new Bounds((new Vector3(minX, low, minZ) + new Vector3(maxX, high, maxZ)) * .5f,
                    new Vector3(maxX - minX, high - low, maxZ - minZ));
                if (!bounds.IntersectRay(ray, out float entrance) || entrance >= limit) continue;
                for (int step = 0; step < geometry.Steps; step += 2)
                {
                    geometry.Quad(step, -HighwayGeometry.HalfWidth, HighwayGeometry.HalfWidth, quad, 2);
                    float a = deck.Height(step / (float)geometry.Steps);
                    float b = deck.Height(Math.Min(step + 2, geometry.Steps) / (float)geometry.Steps);
                    Vector3 p = ToWorld(quad[0], a), q = ToWorld(quad[1], b);
                    Vector3 r = ToWorld(quad[2], b), s = ToWorld(quad[3], a);
                    Check(p, q, r);
                    Check(p, r, s);

                    void Check(Vector3 first, Vector3 second, Vector3 third)
                    {
                        if (!HitsTriangle(ray, first, second, third, out float hit) || hit >= limit) return;
                        limit = hit;
                        nearest = entry.Key;
                        Vector3 point = ray.GetPoint(hit);
                        selected = new Vector2Int(Mathf.FloorToInt(point.x / CellSize), Mathf.FloorToInt(point.z / CellSize));
                    }
                }
            }
            id = nearest;
            cell = selected;
            return id != 0;

            Vector3 ToWorld(RoadPoint p, float y) => new Vector3(p.X * CellSize, y + .03f, p.Z * CellSize);
        }

        private static bool HitsTriangle(Ray ray, Vector3 a, Vector3 b, Vector3 c, out float distance)
        {
            distance = 0f;
            Vector3 ab = b - a, ac = c - a;
            Vector3 p = Vector3.Cross(ray.direction, ac);
            float determinant = Vector3.Dot(ab, p);
            if (Math.Abs(determinant) < 1e-6f) return false;
            float inverse = 1f / determinant;
            Vector3 from = ray.origin - a;
            float u = Vector3.Dot(from, p) * inverse;
            if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(from, ab);
            float v = Vector3.Dot(ray.direction, q) * inverse;
            if (v < 0f || u + v > 1f) return false;
            distance = Vector3.Dot(ac, q) * inverse;
            return distance > 0f;
        }
    }
}
