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
            float halfWidth, float embankmentWidth, List<HeightEdit> outEdits, bool apply = true, bool clearEdits = true,
            bool cutOnly = false, Func<Vec2, bool> protect = null)
        {
            if (!(halfWidth >= 0)) throw new ArgumentOutOfRangeException(nameof(halfWidth));
            if (!(embankmentWidth >= 0)) throw new ArgumentOutOfRangeException(nameof(embankmentWidth));
            if (clearEdits) outEdits.Clear();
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
                    if (cutOnly && terrain.Height(x * terrain.VertexResolution + z) <= target) continue;
                    float outside = MathF.Sqrt(closest) - halfWidth;
                    if (outside > 0 && outside >= embankmentWidth || protect?.Invoke(point) == true) continue;
                    Grade(terrain, x, z, target, outside, embankmentWidth, outEdits, apply);
                }
        }

        public static void ApplyPolygonGrading(ContinuousHeightmap terrain, ReadOnlySpan<Vec3> polygon,
            float margin, float embankmentWidth, List<HeightEdit> outEdits, bool apply = true, bool clearEdits = true)
        {
            if (!(margin >= 0)) throw new ArgumentOutOfRangeException(nameof(margin));
            if (!(embankmentWidth >= 0)) throw new ArgumentOutOfRangeException(nameof(embankmentWidth));
            if (clearEdits) outEdits.Clear();
            int count = polygon.Length;
            if (count < 3) return;
            var poly2D = new Vec2[count];
            var first = polygon[0];
            var bounds = new Bounds2D(first.X, first.Z, first.X, first.Z);
            for (int i = 0; i < count; i++)
            {
                var p = new Vec2(polygon[i].X, polygon[i].Z);
                poly2D[i] = p;
                bounds = bounds.Encapsulate(p);
            }
            Range(terrain, bounds.Expand(margin + embankmentWidth), out int x0, out int z0, out int x1, out int z1);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    var point = new Vec2(x * terrain.VertexSpacing, z * terrain.VertexSpacing);
                    float closest = float.PositiveInfinity, target = first.Y;
                    for (int j = 0; j < count; j++)
                    {
                        var a = polygon[j];
                        var b = polygon[(j + 1) % count];
                        var delta = new Vec2(b.X - a.X, b.Z - a.Z);
                        var offset = point - new Vec2(a.X, a.Z);
                        float t = delta.LengthSq == 0 ? 0 : Math.Clamp(Vec2.Dot(offset, delta) / delta.LengthSq, 0, 1);
                        float d = (offset - delta * t).LengthSq;
                        if (d >= closest) continue;
                        closest = d;
                        target = a.Y + (b.Y - a.Y) * t;
                    }
                    bool inside = Geometry2D.PointInPolygon(point, poly2D);
                    float outside = inside ? 0f : Math.Max(0f, MathF.Sqrt(closest) - margin);
                    float cutTarget = target - 0.14f;
                    int vIdx = x * terrain.VertexResolution + z;
                    if (terrain.Height(vIdx) <= cutTarget) continue;
                    Grade(terrain, x, z, cutTarget, outside, embankmentWidth, outEdits, apply);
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

        public static void ApplyQuayBackfill(ContinuousHeightmap terrain, Vec2 start, Vec2 end, float deckY,
            float promenadeWidth, sbyte waterSide, float blendMargin, List<HeightEdit> outEdits, bool apply = true)
        {
            if (!(promenadeWidth >= 0)) throw new ArgumentOutOfRangeException(nameof(promenadeWidth));
            if (!(blendMargin >= 0)) throw new ArgumentOutOfRangeException(nameof(blendMargin));
            outEdits.Clear();
            var delta = end - start;
            float lenSq = delta.LengthSq;
            if (lenSq < 1e-4f) return;
            float len = MathF.Sqrt(lenSq);
            var forward = delta / len;
            var right = forward.PerpRight;
            float waterSign = waterSide >= 0 ? 1f : -1f;
            var landNormal = right * (-waterSign);

            var bounds = new Bounds2D(start.X, start.Z, start.X, start.Z).Encapsulate(end);
            Range(terrain, bounds.Expand(promenadeWidth + blendMargin + 1f), out int x0, out int z0, out int x1, out int z1);

            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    var point = new Vec2(x * terrain.VertexSpacing, z * terrain.VertexSpacing);
                    var offset = point - start;
                    float along = Vec2.Dot(offset, forward);
                    float endOvershoot = along < 0f ? -along : (along > len ? along - len : 0f);
                    if (blendMargin > 0f ? endOvershoot >= blendMargin : endOvershoot > 0f) continue;

                    float landDist = Vec2.Dot(offset, landNormal);
                    if (landDist < -0.5f) continue;

                    float lateralOutside = landDist > promenadeWidth ? landDist - promenadeWidth : 0f;
                    float outside = MathF.Sqrt(lateralOutside * lateralOutside + endOvershoot * endOvershoot);
                    if (outside >= blendMargin && blendMargin > 0f) continue;
                    if (outside > 0f && blendMargin <= 0f) continue;

                    int idx = x * terrain.VertexResolution + z;
                    float old = terrain.Height(idx);
                    float target = deckY;
                    if (outside > 0f)
                    {
                        float t = outside / blendMargin;
                        target += (old - target) * t * t * (3f - 2f * t);
                    }
                    // On the shallow water margin directly behind the quay wall, backfill up to deckY.
                    if (terrain.VertexWaterKind(idx) != WaterKind.Land && target <= old) continue;
                    if (MathF.Abs(old - target) < 1e-4f) continue;
                    outEdits.Add(new HeightEdit(idx, old, target));
                    if (apply) terrain.SetHeight(idx, target);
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

    public enum BrushedPropKind : byte
    {
        OakTree = 0,
        SpruceTree = 1,
        BirchTree = 2,
        PoplarTree = 3,
        Shrub = 4,
        Boulder = 5
    }

    [Serializable]
    public struct SavedPropInstance
    {
        public byte Kind;
        public float X, Y, Z;
        public float Yaw;
        public float Scale;
    }

    [Serializable]
    public struct SavedPropChunk
    {
        public int ChunkX, ChunkZ;
        public SavedPropInstance[] Props;
    }

    [Serializable]
    public struct SavedStandaloneQuay
    {
        public SavedPoint Start, End;
        public float DeckY;
        public float Width;
        public sbyte WaterSide;
    }
}
