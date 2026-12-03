using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public readonly struct CurveIntersection
    {
        public readonly float TA, TB, VerticalGap, CrossingAngleDeg;
        public readonly Vec3 PointA, PointB;
        internal CurveIntersection(float ta, float tb, Vec3 a, Vec3 b, Vec2 da, Vec2 db)
        {
            TA = ta; TB = tb; PointA = a; PointB = b;
            VerticalGap = Math.Abs(a.Y - b.Y);
            CrossingAngleDeg = MathF.Atan2(Math.Abs(Vec2.Cross(da, db)), Math.Abs(Vec2.Dot(da, db))) * (180f / MathF.PI);
        }
    }

    public static class RoadIntersectionMath
    {
        public const float MinVerticalClearance = 2.5f, MinIntersectionAngleDeg = 25f;
        internal static Vec2 XZ(Vec3 p) => new Vec2(p.X, p.Z);

        // Subdivide the control hull directly: creating a full road spline here would build a length LUT for every child.
        private readonly struct Hull
        {
            internal readonly Vec2 A, B, C, D;
            internal Hull(Vec2 a, Vec2 b, Vec2 c, Vec2 d) { A = a; B = b; C = c; D = d; }
            internal Hull(CubicBezier3D c, Vec2 origin) : this(XZ(c.P0) - origin, XZ(c.P1) - origin,
                XZ(c.P2) - origin, XZ(c.P3) - origin)
            { }
            internal Vec2 Evaluate(float t)
            {
                var ab = Vec2.Lerp(A, B, t); var bc = Vec2.Lerp(B, C, t); var cd = Vec2.Lerp(C, D, t);
                return Vec2.Lerp(Vec2.Lerp(ab, bc, t), Vec2.Lerp(bc, cd, t), t);
            }
            internal Bounds2D Box => new Bounds2D(A.X, A.Z, A.X, A.Z).Encapsulate(B).Encapsulate(C).Encapsulate(D);
            internal bool Flat
            {
                get
                {
                    var chord = D - A;
                    float length = chord.Length;
                    if (length == 0) return (B - A).Length + (C - A).Length < .00002f;
                    return Math.Abs(Vec2.Cross(B - A, chord)) + Math.Abs(Vec2.Cross(C - A, chord)) < length * .00002f &&
                        Vec2.Dot(B - A, chord) >= 0 && Vec2.Dot(C - B, chord) >= 0 && Vec2.Dot(D - C, chord) >= 0;
                }
            }
            internal void Split(out Hull left, out Hull right)
            {
                Vec2 ab = (A + B) * .5f, bc = (B + C) * .5f, cd = (C + D) * .5f;
                Vec2 l = (ab + bc) * .5f, r = (bc + cd) * .5f, m = (l + r) * .5f;
                left = new Hull(A, ab, l, m); right = new Hull(m, r, cd, D);
            }
        }

        public static void FindIntersectionsXZ(in CubicBezier3D a, in CubicBezier3D b, List<CurveIntersection> results)
        {
            results.Clear();
            var first = a; var second = b;
            var origin = XZ(a.P0);
            var ha = new Hull(a, origin); var hb = new Hull(b, origin);
            bool same = Equal(ha.A, hb.A) && Equal(ha.B, hb.B) && Equal(ha.C, hb.C) && Equal(ha.D, hb.D);
            bool reversed = Equal(ha.A, hb.D) && Equal(ha.B, hb.C) && Equal(ha.C, hb.B) && Equal(ha.D, hb.A);
            // Coincident spans have infinitely many roots. Report both ends and an interior
            // representative so the builder distinguishes an overlap from an endpoint continuation.
            if (same || reversed)
            {
                for (int i = 0; i <= 2; i++)
                {
                    float t = i * .5f, u = reversed ? 1 - t : t;
                    results.Add(new CurveIntersection(t, u, first.Evaluate(t), second.Evaluate(u),
                        XZ(first.Tangent(t)), XZ(second.Tangent(u))));
                }
                return;
            }
            Visit(ha, 0, 1, hb, 0, 1, 0);
            static bool Equal(Vec2 p, Vec2 q) => p.X == q.X && p.Z == q.Z;
            results.Sort((x, y) => x.TA.CompareTo(y.TA));

            void Visit(Hull h, float t0, float t1, Hull k, float u0, float u1, int depth)
            {
                if (!h.Box.Intersects(k.Box)) return;
                bool flat = h.Flat, otherFlat = k.Flat;
                if ((flat && otherFlat) || depth >= 40)
                {
                    bool crosses = Geometry2D.SegmentsIntersect(h.A, h.D, k.A, k.D, out _, out float f, out float g);
                    float t = crosses ? t0 + (t1 - t0) * f : (t0 + t1) * .5f;
                    float u = crosses ? u0 + (u1 - u0) * g : (u0 + u1) * .5f;
                    for (int i = 0; i < 18; i++)
                    {
                        Vec2 delta = hb.Evaluate(u) - ha.Evaluate(t);
                        Vec2 v = XZ(first.Derivative(t)), w = XZ(second.Derivative(u));
                        float det = Vec2.Cross(v, w);
                        if (det == 0) break;
                        float nt = Math.Clamp(t + Vec2.Cross(delta, w) / det, t0, t1);
                        float nu = Math.Clamp(u + Vec2.Cross(delta, v) / det, u0, u1);
                        if (nt == t && nu == u) break;
                        t = nt; u = nu;
                    }
                    var localA = ha.Evaluate(t); var localB = hb.Evaluate(u);
                    if ((localA - localB).Length >= .0001f) return;
                    var xz = origin + (localA + localB) * .5f;
                    var p = new Vec3(xz.X, first.Evaluate(t).Y, xz.Z);
                    var q = new Vec3(xz.X, second.Evaluate(u).Y, xz.Z);
                    foreach (var hit in results)
                        if (Math.Abs(t - hit.TA) < .00001f && Math.Abs(u - hit.TB) < .00001f) return;
                    results.Add(new CurveIntersection(t, u, p, q, XZ(first.Tangent(t)), XZ(second.Tangent(u))));
                    return;
                }
                if (!flat && (otherFlat || t1 - t0 >= u1 - u0))
                {
                    h.Split(out var l, out var r); float m = (t0 + t1) * .5f;
                    Visit(l, t0, m, k, u0, u1, depth + 1); Visit(r, m, t1, k, u0, u1, depth + 1);
                }
                else
                {
                    k.Split(out var l, out var r); float m = (u0 + u1) * .5f;
                    Visit(h, t0, t1, l, u0, m, depth + 1); Visit(h, t0, t1, r, m, u1, depth + 1);
                }
            }
        }
    }
}
