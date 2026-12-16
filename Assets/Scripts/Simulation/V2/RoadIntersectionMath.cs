using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public readonly struct CurveIntersection
    {
        public readonly float TA, TB, VerticalGap, CrossingAngleDeg;
        public readonly Vec3 PointA, PointB;
        internal readonly bool IsOverlap;
        internal CurveIntersection(float ta, float tb, Vec3 a, Vec3 b, Vec2 da, Vec2 db, bool isOverlap = false)
        {
            TA = ta; TB = tb; PointA = a; PointB = b;
            IsOverlap = isOverlap;
            VerticalGap = Math.Abs(a.Y - b.Y);
            CrossingAngleDeg = MathF.Atan2(Math.Abs(Vec2.Cross(da, db)), Math.Abs(Vec2.Dot(da, db))) * (180f / MathF.PI);
        }
    }

    public static class RoadIntersectionMath
    {
        public const float MinVerticalClearance = 2.5f, MinIntersectionAngleDeg = 25f;
        internal static Vec2 XZ(Vec3 p) => new Vec2(p.X, p.Z);

        internal static bool HasFootprintConflict(CubicBezier3D curve, CubicBezier3D other, float width, float spacing,
            Func<float, float, Vec3, float> clearance = null)
        {
            float limit = width - .001f;
            var bounds = other.ComputeBounds2D(limit);
            if (!curve.ComputeBounds2D().Intersects(bounds)) return false;

            int steps = Math.Max(1, (int)Math.Ceiling(curve.Length / spacing));
            float start = 0;
            var left = Measure(start);
            if (left.Margin < 0) return true;
            for (int i = 1; i <= steps; i++)
            {
                float end = curve.Length * i / steps;
                var right = Measure(end);
                if (right.Margin < 0 || Inspect(start, end, left, right, 4)) return true;
                start = end;
                left = right;
            }
            return false;

            (float Lateral, float Margin) Measure(float distance)
            {
                float t = curve.ParameterAtDistance(distance);
                var p = curve.Evaluate(t);
                float outside = Math.Max(Math.Max(bounds.MinX - p.X, p.X - bounds.MaxX),
                    Math.Max(bounds.MinZ - p.Z, p.Z - bounds.MaxZ));
                if (outside > 0) return (outside, outside);

                other.ClosestPoint(XZ(p), out float u, out float distanceSq);
                float lateral = MathF.Sqrt(distanceSq) - limit;
                float margin = clearance == null ? lateral : Math.Max(lateral, clearance(t, u, other.Evaluate(u) - p));
                return (lateral, margin);
            }

            bool Inspect(float startDistance, float endDistance, (float Lateral, float Margin) a,
                (float Lateral, float Margin) b, int remaining)
            {
                // Every point is within half this arc length of one endpoint.
                if (Math.Min(a.Lateral, b.Lateral) >= (endDistance - startDistance) * .5f) return false;
                float midDistance = (startDistance + endDistance) * .5f;
                var m = Measure(midDistance);
                if (m.Margin < 0) return true;
                if (remaining == 1) return false;

                // shortcut: refine only while measured variation can reach the threshold, use swept strips for a continuous guarantee.
                float low = Math.Min(m.Margin, Math.Min(a.Margin, b.Margin));
                float high = Math.Max(m.Margin, Math.Max(a.Margin, b.Margin));
                if (low >= high - low) return false;
                return Inspect(startDistance, midDistance, a, m, remaining - 1) ||
                    Inspect(midDistance, endDistance, m, b, remaining - 1);
            }
        }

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
            internal bool Flat => IsFlat(.00002f);
            internal bool IsFlat(float tolerance)
            {
                var chord = D - A;
                float length = chord.Length;
                if (length == 0) return (B - A).Length + (C - A).Length < tolerance;
                return Math.Abs(Vec2.Cross(B - A, chord)) + Math.Abs(Vec2.Cross(C - A, chord)) < length * tolerance &&
                    Vec2.Dot(B - A, chord) >= 0 && Vec2.Dot(C - B, chord) >= 0 && Vec2.Dot(D - C, chord) >= 0;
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
                    AddHit(t, u, isOverlap: true);
                }
                return;
            }
            if (TryAddCollinearHits()) return;
            Visit(ha, 0, 1, hb, 0, 1, 0);
            static bool Equal(Vec2 p, Vec2 q) => p.X == q.X && p.Z == q.Z;
            results.Sort((x, y) => x.TA.CompareTo(y.TA));

            bool TryAddCollinearHits()
            {
                const float tolerance = .001f;
                if (!ha.IsFlat(tolerance) || !hb.IsFlat(tolerance)) return false;
                Vec2 chord = ha.D - ha.A;
                float length = chord.Length;
                if (length == 0 || (hb.D - hb.A).LengthSq == 0) return false;
                Vec2 axis = chord / length;
                if (Math.Abs(Vec2.Cross(axis, hb.A - ha.A)) > tolerance ||
                    Math.Abs(Vec2.Cross(axis, hb.D - ha.A)) > tolerance) return false;

                float aEnd = Vec2.Dot(chord, axis);
                float bStart = Vec2.Dot(hb.A - ha.A, axis), bEnd = Vec2.Dot(hb.D - ha.A, axis);
                float start = Math.Max(0, Math.Min(bStart, bEnd)), end = Math.Min(aEnd, Math.Max(bStart, bEnd));
                if (start > end) return false;
                bool overlap = end - start > tolerance;
                AddAt(start);
                if (overlap)
                {
                    AddAt((start + end) * .5f);
                    AddAt(end);
                }
                return true;

                void AddAt(float along)
                {
                    var t = ParameterAtProjection(ha, axis, 0, aEnd, along);
                    var u = ParameterAtProjection(hb, axis, bStart, bEnd, along);
                    AddHit(t, u, overlap);
                }
            }

            void AddHit(float t, float u, bool isOverlap)
            {
                var p = first.Evaluate(t); var q = second.Evaluate(u);
                var xz = origin + (ha.Evaluate(t) + hb.Evaluate(u)) * .5f;
                results.Add(new CurveIntersection(t, u,
                    new Vec3(xz.X, p.Y, xz.Z), new Vec3(xz.X, q.Y, xz.Z),
                    XZ(first.Tangent(t)), XZ(second.Tangent(u)), isOverlap));
            }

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
                    foreach (var hit in results)
                        if (Math.Abs(t - hit.TA) < .00001f && Math.Abs(u - hit.TB) < .00001f) return;
                    AddHit(t, u, isOverlap: false);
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

        private static float ParameterAtProjection(Hull hull, Vec2 axis, float start, float end, float distance)
        {
            if (distance == start) return 0;
            if (distance == end) return 1;
            bool forward = end > start;
            float low = 0, high = 1;
            // Flat curves can traverse their chord at a nonuniform rate.
            for (int i = 0; i < 25; i++)
            {
                float mid = (low + high) * .5f;
                float projection = start + Vec2.Dot(hull.Evaluate(mid) - hull.A, axis);
                if ((projection < distance) == forward) low = mid; else high = mid;
            }
            return (low + high) * .5f;
        }
    }
}
