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
}
