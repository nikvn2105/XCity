using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public static class TerrainCutAndFill
    {
        private static void Range(ContinuousHeightmap map, Bounds2D box, out int x0, out int z0, out int x1, out int z1)
        {
            float s = map.VertexSpacing;
            x0 = (int)MathF.Ceiling(Math.Clamp(box.MinX, 0, map.WorldSize) / s);
            z0 = (int)MathF.Ceiling(Math.Clamp(box.MinZ, 0, map.WorldSize) / s);
            x1 = (int)MathF.Floor(Math.Clamp(box.MaxX, 0, map.WorldSize) / s);
            z1 = (int)MathF.Floor(Math.Clamp(box.MaxZ, 0, map.WorldSize) / s);
        }

        public static void ApplyRoadGrading(ContinuousHeightmap terrain, ReadOnlySpan<Vec3> centerline,
            float halfWidth, float embankmentWidth, List<HeightEdit> outEdits, bool apply = true)
        {
            if (!(halfWidth >= 0)) throw new ArgumentOutOfRangeException(nameof(halfWidth));
            if (!(embankmentWidth >= 0)) throw new ArgumentOutOfRangeException(nameof(embankmentWidth));
            outEdits.Clear();
            if (centerline.Length < 2) return;
            var start = centerline[0];
            var bounds = new Bounds2D(start.X, start.Z, start.X, start.Z);
            foreach (var p in centerline) bounds = bounds.Encapsulate(new Vec2(p.X, p.Z));
            Range(terrain, bounds.Expand(halfWidth + embankmentWidth), out int x0, out int z0, out int x1, out int z1);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    var point = new Vec2(x * terrain.VertexSpacing, z * terrain.VertexSpacing);
                    float closest = float.PositiveInfinity, target = 0;
                    for (int j = 1; j < centerline.Length; j++)
                    {
                        var a = centerline[j - 1];
                        var b = centerline[j];
                        var delta = new Vec2(b.X - a.X, b.Z - a.Z);
                        var offset = point - new Vec2(a.X, a.Z);
                        float t = delta.LengthSq == 0 ? 0 : Math.Clamp(Vec2.Dot(offset, delta) / delta.LengthSq, 0, 1);
                        float d = (offset - delta * t).LengthSq;
                        if (d >= closest) continue;
                        closest = d;
                        target = a.Y + (b.Y - a.Y) * t;
                    }
                    Grade(terrain, x, z, target, MathF.Sqrt(closest) - halfWidth, embankmentWidth, outEdits, apply);
                }
        }

        public static void ApplyParcelGrading(ContinuousHeightmap terrain, in Obb2D parcel, float targetY,
            float blendMargin, List<HeightEdit> outEdits, Vec2[] boundary = null)
        {
            if (!(blendMargin >= 0)) throw new ArgumentOutOfRangeException(nameof(blendMargin));
            outEdits.Clear();
            Range(terrain, parcel.GetBounds().Expand(blendMargin), out int x0, out int z0, out int x1, out int z1);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    var point = new Vec2(x * terrain.VertexSpacing, z * terrain.VertexSpacing);
                    if (boundary != null && !Geometry2D.PointInPolygon(point, boundary)) continue;
                    var v = point - parcel.Center;
                    float dx = Math.Max(0, MathF.Abs(Vec2.Dot(v, parcel.Axis)) - parcel.HalfWidth);
                    float dz = Math.Max(0, MathF.Abs(Vec2.Dot(v, parcel.Axis.PerpLeft)) - parcel.HalfDepth);
                    Grade(terrain, x, z, targetY, MathF.Sqrt(dx * dx + dz * dz), blendMargin, outEdits);
                }
        }

        private static void Grade(ContinuousHeightmap map, int x, int z, float target, float outside, float margin, List<HeightEdit> edits, bool apply = true)
        {
            int i = x * map.VertexResolution + z;
            float old = map.Height(i);
            if (map.VertexWaterKind(i) != WaterKind.Land || old < 0) return;
            if (outside > 0)
            {
                if (outside >= margin) return;
                float t = outside / margin;
                target += (old - target) * t * t * (3 - 2 * t);
            }
            if (old == target) return;
            edits.Add(new HeightEdit(i, old, target));
            if (apply) map.SetHeight(i, target);
        }

        public static float ComputeEarthworkVolumeM3(ContinuousHeightmap terrain, ReadOnlySpan<HeightEdit> edits)
        {
            double total = 0;
            foreach (var edit in edits) total += Math.Abs((double)edit.NewHeight - edit.OldHeight);
            return (float)(total * terrain.VertexSpacing * terrain.VertexSpacing);
        }

        public static float QuoteGradingCost(ContinuousHeightmap terrain, ReadOnlySpan<HeightEdit> edits, float costPerCubicMeter = 1)
            => ComputeEarthworkVolumeM3(terrain, edits) * costPerCubicMeter;
    }
}
