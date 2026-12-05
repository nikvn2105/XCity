using System;

namespace XCity.V2
{
    public readonly struct Vec2
    {
        public readonly float X, Z;
        public Vec2(float x, float z) => (X, Z) = (x, z);
        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Z + b.Z);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Z - b.Z);
        public static Vec2 operator *(Vec2 a, float b) => new Vec2(a.X * b, a.Z * b);
        public static Vec2 operator /(Vec2 a, float b) => new Vec2(a.X / b, a.Z / b);
        public static float Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Z * b.Z;
        public float LengthSq => Dot(this, this);
        public float Length => MathF.Sqrt(LengthSq);
        public Vec2 Normalized => LengthSq == 0 ? default : this / Length;
        public static float DistanceSq(Vec2 a, Vec2 b) => (a - b).LengthSq;
        public static float Distance(Vec2 a, Vec2 b) => (a - b).Length;
        public static Vec2 Lerp(Vec2 a, Vec2 b, float t) => a + (b - a) * t;
        public static float Cross(Vec2 a, Vec2 b) => a.X * b.Z - a.Z * b.X;
        public Vec2 PerpLeft => new Vec2(-Z, X);
        public Vec2 PerpRight => new Vec2(Z, -X);
    }

    public readonly struct Vec3
    {
        public readonly float X, Y, Z;
        public Vec3(float x, float y, float z) => (X, Y, Z) = (x, y, z);
        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator *(Vec3 a, float b) => new Vec3(a.X * b, a.Y * b, a.Z * b);
        public static Vec3 operator /(Vec3 a, float b) => new Vec3(a.X / b, a.Y / b, a.Z / b);
        public static float Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        public float LengthSq => Dot(this, this);
        public float Length => MathF.Sqrt(LengthSq);
        public Vec3 Normalized => LengthSq == 0 ? default : this / Length;
        public static float DistanceSq(Vec3 a, Vec3 b) => (a - b).LengthSq;
        public static float Distance(Vec3 a, Vec3 b) => (a - b).Length;
        public static Vec3 Lerp(Vec3 a, Vec3 b, float t) => a + (b - a) * t;
        public static Vec3 Cross(Vec3 a, Vec3 b) => new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    }

    public readonly struct Bounds2D
    {
        public readonly float MinX, MinZ, MaxX, MaxZ;
        public Bounds2D(float minX, float minZ, float maxX, float maxZ) =>
            (MinX, MinZ, MaxX, MaxZ) = (minX, minZ, maxX, maxZ);
        public float Width => MaxX - MinX;
        public float Depth => MaxZ - MinZ;
        public Vec2 Center => new Vec2(MinX + Width * .5f, MinZ + Depth * .5f);
        public static Bounds2D FromCenterExtents(Vec2 c, Vec2 e) => new Bounds2D(c.X - e.X, c.Z - e.Z, c.X + e.X, c.Z + e.Z);
        public bool Intersects(Bounds2D b) => MinX <= b.MaxX && b.MinX <= MaxX && MinZ <= b.MaxZ && b.MinZ <= MaxZ;
        public bool Contains(Vec2 p) => p.X >= MinX && p.X <= MaxX && p.Z >= MinZ && p.Z <= MaxZ;
        public Bounds2D Expand(float m) => new Bounds2D(MinX - m, MinZ - m, MaxX + m, MaxZ + m);
        public Bounds2D Encapsulate(Bounds2D b) => new Bounds2D(MathF.Min(MinX, b.MinX), MathF.Min(MinZ, b.MinZ), MathF.Max(MaxX, b.MaxX), MathF.Max(MaxZ, b.MaxZ));
        public Bounds2D Encapsulate(Vec2 p) => Encapsulate(new Bounds2D(p.X, p.Z, p.X, p.Z));
    }

    public readonly struct Obb2D
    {
        public readonly Vec2 Center;
        public readonly float HalfWidth, HalfDepth, Cos, Sin;
        internal Obb2D(Vec2 center, float width, float depth, float cos, float sin) =>
            (Center, HalfWidth, HalfDepth, Cos, Sin) = (center, width, depth, cos, sin);
        public static Obb2D FromAngle(Vec2 center, float halfWidth, float halfDepth, float radians) =>
            new Obb2D(center, halfWidth, halfDepth, MathF.Cos(radians), MathF.Sin(radians));
        internal Vec2 Axis => new Vec2(Cos, Sin);
        public Bounds2D GetBounds() => Bounds2D.FromCenterExtents(Center, new Vec2(
            MathF.Abs(Cos) * HalfWidth + MathF.Abs(Sin) * HalfDepth, MathF.Abs(Sin) * HalfWidth + MathF.Abs(Cos) * HalfDepth));
        public void GetCorners(Span<Vec2> corners)
        {
            Vec2 x = Axis * HalfWidth, z = Axis.PerpLeft * HalfDepth;
            corners[0] = Center - x - z;
            corners[1] = Center + x - z;
            corners[2] = Center + x + z;
            corners[3] = Center - x + z;
        }
        public bool ContainsPoint(Vec2 p) => MathF.Abs(Vec2.Dot(p - Center, Axis)) <= HalfWidth + Geometry2D.Tolerance &&
            MathF.Abs(Vec2.Dot(p - Center, Axis.PerpLeft)) <= HalfDepth + Geometry2D.Tolerance;
        public float DistanceSqToPoint(Vec2 p)
        {
            Vec2 d = p - Center;
            float ex = MathF.Max(0f, MathF.Abs(Vec2.Dot(d, Axis)) - HalfWidth);
            float ez = MathF.Max(0f, MathF.Abs(Vec2.Dot(d, Axis.PerpLeft)) - HalfDepth);
            return ex * ex + ez * ez;
        }
    }

    public static class Geometry2D
    {
        internal static bool PolygonsOverlap(ReadOnlySpan<Vec2> a, ReadOnlySpan<Vec2> b)
        {
            for (int i=0;i<a.Length;i++)
            for (int j=0;j<b.Length;j++)
                if (Geometry2D.SegmentsIntersect(a[i],a[(i+1)%a.Length],b[j],b[(j+1)%b.Length],out _,out _,out _)) return true;
            return Geometry2D.PointInPolygon(a[0],b) || Geometry2D.PointInPolygon(b[0],a);
        }


        internal const float Tolerance = 1e-6f;
        private static float Radius(in Obb2D box, Vec2 axis) =>
            box.HalfWidth * MathF.Abs(Vec2.Dot(box.Axis, axis)) + box.HalfDepth * MathF.Abs(Vec2.Dot(box.Axis.PerpLeft, axis));
        private static bool AxisOverlaps(in Obb2D a, in Obb2D b, Vec2 axis) =>
            MathF.Abs(Vec2.Dot(b.Center - a.Center, axis)) <= Radius(a, axis) + Radius(b, axis) + Tolerance;
        public static bool Overlaps(in Obb2D a, in Obb2D b) =>
            AxisOverlaps(a, b, a.Axis) && AxisOverlaps(a, b, a.Axis.PerpLeft) && AxisOverlaps(a, b, b.Axis) && AxisOverlaps(a, b, b.Axis.PerpLeft);

        // Use double intermediates for orientation and parameters; overlapping segments report
        // the first point shared along A, including a zero-length segment.
        public static bool SegmentsIntersect(Vec2 a0, Vec2 a1, Vec2 b0, Vec2 b1, out Vec2 intersection, out float tA, out float tB)
        {
            intersection = default;
            tA = tB = 0;
            double ax = (double)a1.X - a0.X, az = (double)a1.Z - a0.Z, bx = (double)b1.X - b0.X, bz = (double)b1.Z - b0.Z;
            double dx = (double)b0.X - a0.X, dz = (double)b0.Z - a0.Z;
            double det = ax * bz - az * bx;
            double a, b;
            if (det != 0)
            {
                a = (dx * bz - dz * bx) / det;
                b = (dx * az - dz * ax) / det;
                if (a < 0 || a > 1 || b < 0 || b > 1) return false;
            }
            else
            {
                double aa = ax * ax + az * az, bb = bx * bx + bz * bz;
                if (dx * az != dz * ax || dx * bz != dz * bx) return false;
                if (aa == 0 && bb == 0 && (dx != 0 || dz != 0)) return false;
                double start = aa == 0 ? 0 : (dx * ax + dz * az) / aa;
                double end = aa == 0 ? 0 : start + (bx * ax + bz * az) / aa;
                a = Math.Max(0, Math.Min(start, end));
                if (a > Math.Min(1, Math.Max(start, end))) return false;
                b = bb == 0 ? 0 : ((a * ax - dx) * bx + (a * az - dz) * bz) / bb;
                if (aa == 0 && (b < 0 || b > 1)) return false;
            }
            tA = (float)a;
            tB = (float)b;
            intersection = new Vec2((float)(a0.X + a * ax), (float)(a0.Z + a * az));
            return true;
        }

        public static bool PointInPolygon(Vec2 p, ReadOnlySpan<Vec2> polygon)
        {
            if (polygon.Length < 3) return false;
            bool inside = false;
            Vec2 prev = polygon[polygon.Length - 1];
            foreach (var next in polygon)
            {
                if (SegmentsIntersect(prev, next, p, p, out _, out _, out _)) return true;
                if ((prev.Z > p.Z) != (next.Z > p.Z) && p.X < prev.X + ((double)p.Z - prev.Z) * (next.X - prev.X) / (next.Z - prev.Z))
                    inside = !inside;
                prev = next;
            }
            return inside;
        }

        public static bool OverlapsSegment(in Obb2D box, Vec2 start, Vec2 end)
        {
            if (box.ContainsPoint(start) || box.ContainsPoint(end)) return true;
            Span<Vec2> corners = stackalloc Vec2[4];
            box.GetCorners(corners);
            for (int i = 0; i < 4; i++)
                if (SegmentsIntersect(start, end, corners[i], corners[(i + 1) % 4], out _, out _, out _)) return true;
            return false;
        }

        public static bool OverlapsPolygon(in Obb2D box, ReadOnlySpan<Vec2> polygon)
        {
            if (polygon.Length < 3) return false;
            Vec2 prev = polygon[polygon.Length - 1];
            foreach (var next in polygon)
            {
                if (OverlapsSegment(box, prev, next)) return true;
                prev = next;
            }
            return PointInPolygon(box.Center, polygon);
        }
    }
}
