using System;

namespace XCity.V2
{
    public readonly struct CubicBezier3D
    {
        public readonly Vec3 P0, P1, P2, P3;
        private const int Steps = 64;
        private readonly double[] _distance;

        public CubicBezier3D(Vec3 p0, Vec3 p1, Vec3 p2, Vec3 p3)
        {
            P0 = p0; P1 = p1; P2 = p2; P3 = p3;
            _distance = new double[Steps + 1];
            for (int i = 1; i <= Steps; i++)
                _distance[i] = _distance[i - 1] + Integrate((i - 1f) / Steps, i / (float)Steps);
        }

        public static CubicBezier3D Line(Vec3 start, Vec3 end) =>
            new CubicBezier3D(start, Vec3.Lerp(start, end, 1f / 3), Vec3.Lerp(start, end, 2f / 3), end);
        public Vec3 Evaluate(float t)
        {
            var a = Vec3.Lerp(P0, P1, t);
            var b = Vec3.Lerp(P1, P2, t);
            var c = Vec3.Lerp(P2, P3, t);
            return Vec3.Lerp(Vec3.Lerp(a, b, t), Vec3.Lerp(b, c, t), t);
        }
        public Vec3 Derivative(float t) => Vec3.Lerp(Vec3.Lerp(P1 - P0, P2 - P1, t),
            Vec3.Lerp(P2 - P1, P3 - P2, t), t) * 3;
        public Vec3 SecondDerivative(float t) =>
            Vec3.Lerp((P2 - P1) - (P1 - P0), (P3 - P2) - (P2 - P1), t) * 6;
        public Vec3 Tangent(float t)
        {
            var d = Derivative(t);
            if (d.LengthSq > 0) return d.Normalized;
            var second = SecondDerivative(t);
            if (second.LengthSq > 0) return second.Normalized * (t == 1 ? -1 : 1);
            return ((P3 - P2) - (P2 - P1) * 2 + (P1 - P0)).Normalized;
        }
        public void Split(float t, out CubicBezier3D left, out CubicBezier3D right)
        {
            var a = Vec3.Lerp(P0, P1, t);
            var b = Vec3.Lerp(P1, P2, t);
            var c = Vec3.Lerp(P2, P3, t);
            var d = Vec3.Lerp(a, b, t);
            var e = Vec3.Lerp(b, c, t);
            var split = Vec3.Lerp(d, e, t);
            left = new CubicBezier3D(P0, a, d, split);
            right = new CubicBezier3D(split, e, c, P3);
        }
        public CubicBezier3D Reversed() => new CubicBezier3D(P3, P2, P1, P0);
        public float Length => _distance == null ? 0 : (float)_distance[Steps];

        private double Integrate(float a, float b)
        {
            // Gauss-Legendre quadrature within one LUT interval.
            float half = (b - a) * .5f, mid = a + half, delta = half * .7745966692f;
            return half * (5d * Derivative(mid - delta).Length + 8d * Derivative(mid).Length +
                5d * Derivative(mid + delta).Length) / 9d;
        }
        internal float ParameterAtDistance(float s, bool stopAtFloatLimit = false)
        {
            if (s <= 0 || Length == 0) return 0;
            if (s >= Length) return 1;
            int lo = 0, hi = Steps;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (_distance[mid] <= s) lo = mid; else hi = mid;
            }
            float a = lo / (float)Steps, b = hi / (float)Steps;
            float t = a + (b - a) * (float)((s - _distance[lo]) / (_distance[hi] - _distance[lo]));
            float lower = a, upper = b;
            for (int i = 0; i < 8; i++)
            {
                double error = _distance[lo] + Integrate(a, t) - s;
                if (Math.Abs(error) < 1e-7) break;
                if (error > 0) upper = t; else lower = t;
                float next = t - (float)(error / Derivative(t).Length);
                if (stopAtFloatLimit && next == t) break;
                t = next > lower && next < upper ? next : (lower + upper) * .5f;
            }
            return t;
        }
        public void SampleAtDistance(float s, out Vec3 pos, out Vec3 tangent)
        {
            float t = ParameterAtDistance(s);
            pos = Evaluate(t); tangent = Tangent(t);
        }

        // Zoning relies on adjacent samples staying one full parcel unit apart.
        internal void SampleParcelAtDistance(float s, out Vec3 position, out Vec3 tangent)
        {
            float t = ParameterAtDistance(s, stopAtFloatLimit: true);
            position = Evaluate(t);
            tangent = Tangent(t);
        }

        // Return distance along the 3D curve; minimize distance to p in XZ.
        public float ClosestPoint(Vec2 p, out float t, out float distSq)
        {
            t = 0;
            distSq = DistanceSq(p, 0);
            for (int i = 0; i < Steps; i++)
            {
                float lo = i / (float)Steps, hi = (i + 1f) / Steps;
                var a = Evaluate(lo); var b = Evaluate(hi);
                var chord = new Vec2(b.X - a.X, b.Z - a.Z);
                var delta = p - new Vec2(a.X, a.Z);
                float fraction = chord.LengthSq > 0 ? Math.Clamp(Vec2.Dot(delta, chord) / chord.LengthSq, 0, 1) : .5f;
                float candidate = lo + fraction * (hi - lo);
                for (int j = 0; j < 5; j++)
                {
                    var c = Evaluate(candidate); var d = Derivative(candidate); var dd = SecondDerivative(candidate);
                    var dx = c.X - p.X; var dz = c.Z - p.Z;
                    float denom = d.X * d.X + d.Z * d.Z + dx * dd.X + dz * dd.Z;
                    if (denom <= 0) break;
                    float next = Math.Clamp(candidate - (dx * d.X + dz * d.Z) / denom, lo, hi);
                    if (next == candidate) break;
                    candidate = next;
                }
                float error = DistanceSq(p, candidate);
                if (error < distSq) { distSq = error; t = candidate; }
            }
            float last = DistanceSq(p, 1);
            if (last < distSq) { distSq = last; t = 1; }
            return DistanceAtParameter(t);
        }

        internal float DistanceAtParameter(float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            int index = Math.Min(Steps - 1, (int)(t * Steps));
            return _distance == null ? 0 : (float)(_distance[index] + Integrate(index / (float)Steps, t));
        }
        private float DistanceSq(Vec2 p, float t)
        {
            var point = Evaluate(t);
            return Vec2.DistanceSq(p, new Vec2(point.X, point.Z));
        }

        public float HorizontalCurvature(float t) => Metric(t, true);
        public float HorizontalCurvatureAtDistance(float s) => Metric(ParameterAtDistance(s), true);
        public float MinHorizontalRadius() => Extremum(true);
        public float MaxGrade() => Extremum(false);
        private float Extremum(bool radius)
        {
            float best = Metric(0, radius), prev = best;
            float mid = Metric(1f / Steps, radius);
            for (int i = 1; i < Steps; i++)
            {
                float next = Metric((i + 1f) / Steps, radius);
                // A peak in an endpoint interval need not produce an interior LUT maximum.
                bool firstPeak = i == 1 && prev > mid;
                bool lastPeak = i == Steps - 1 && next > mid;
                if (firstPeak || lastPeak || (mid > prev && mid >= next))
                {
                    float a = (lastPeak ? i : i - 1f) / Steps;
                    float b = (firstPeak ? i : i + 1f) / Steps;
                    for (int j = 0; j < 24; j++)
                    {
                        float l = a + (b - a) / 3, r = b - (b - a) / 3;
                        if (Metric(l, radius) < Metric(r, radius)) a = l; else b = r;
                    }
                    best = Math.Max(best, Metric((a + b) * .5f, radius));
                }
                best = Math.Max(best, Math.Max(mid, next));
                prev = mid; mid = next;
            }
            return radius ? 1f / best : best;
        }
        private float Metric(float t, bool curvature)
        {
            var d = Derivative(t); var a = SecondDerivative(t);
            float horizontal = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
            if (horizontal == 0) return curvature ? 0 : d.Y == 0 ? 0 : float.PositiveInfinity;
            return curvature ? Math.Abs(d.X * a.Z - d.Z * a.X) / (horizontal * horizontal * horizontal) : Math.Abs(d.Y) / horizontal;
        }

        public Bounds2D ComputeBounds2D(float expandHalfWidth = 0) => SectionBounds(0, 1, expandHalfWidth);
        internal Bounds2D SectionBounds(float a, float b, float width)
        {
            var p = Evaluate(a); var q = Evaluate(b);
            var bounds = new Bounds2D(Math.Min(p.X, q.X), Math.Min(p.Z, q.Z), Math.Max(p.X, q.X), Math.Max(p.Z, q.Z));
            Span<float> roots = stackalloc float[4];
            int count = Stationary(P0.X, P1.X, P2.X, P3.X, roots);
            count += Stationary(P0.Z, P1.Z, P2.Z, P3.Z, roots.Slice(count));
            for (int i = 0; i < count; i++)
            {
                float t = roots[i];
                if (t <= a || t >= b) continue;
                var point = Evaluate(t);
                bounds = bounds.Encapsulate(new Vec2(point.X, point.Z));
            }
            return bounds.Expand(width);
        }

        private static int Stationary(double p0, double p1, double p2, double p3, Span<float> roots)
        {
            double a = (p3 - p2) - 2 * (p2 - p1) + (p1 - p0);
            double b = 2 * ((p2 - p1) - (p1 - p0));
            double c = p1 - p0;
            if (a == 0)
            {
                if (b == 0) return 0;
                roots[0] = (float)(-c / b);
                return 1;
            }
            double disc = b * b - 4 * a * c;
            if (disc < 0) return 0;
            double q = -.5 * (b + (b >= 0 ? 1 : -1) * Math.Sqrt(disc));
            roots[0] = (float)(q / a);
            if (q == 0 || disc == 0) return 1;
            roots[1] = (float)(c / q);
            return 2;
        }
    }
}
