using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum RampQuote
    {
        Ready, Highway, Level, Road, Direction, Length, Obstructed, Supports, Funds, Guide, Curvature, Grade,
        Side, TooFar, TargetHeight, RoadBlocked, BuildingBlocked, TerrainBlocked, RampBlocked
    }

    [Serializable]
    public struct SavedHighwayRamp
    {
        public int attachment, road, guidePlusOne;
        public bool elevated, entrance, forward;
    }

    internal sealed class HighwayRamp
    {
        internal const float HalfWidth = .35f;
        internal const float MaximumGrade = .22f;
        internal const float MinimumRadius = 4f;
        internal const float StreetLane = .17f;
        internal const float ShoulderLane = 1.27f;
        internal readonly SavedHighwayRamp Saved;
        internal readonly int Parent, Heading;
        internal readonly float HighwayDistance, FlatStart, FlatEnd;
        internal readonly Dictionary<int, (int First, int Last)> Tiles = new Dictionary<int, (int, int)>();
        internal readonly Dictionary<int, float> Piers = new Dictionary<int, float>();
        internal readonly int Steps;

        private readonly RoadArc _taper, _curve, _tail;
        private readonly float _branchLength;
        internal int MinX = int.MaxValue, MinZ = int.MaxValue, MaxX = int.MinValue, MaxZ = int.MinValue;
        internal float BadCurveStart, BadCurveEnd;
        internal int BlockedStart = -1, BlockedEnd = -1;
        private readonly float _high, _low;
        internal float Length => (_taper.Length + _branchLength) * ElevatedHighway.TileSize;
        internal float TaperLength => _taper.Length * ElevatedHighway.TileSize;
        internal bool FitsGrade => FlatEnd > FlatStart &&
            1.5f * Math.Abs(_low - _high) <= (FlatEnd - FlatStart) * MaximumGrade;

        internal HighwayRamp(SavedHighwayRamp saved, int parent, int heading, float highwayDistance,
            RoadArc taper, RoadArc curve, float high, float low, RoadArc tail = null)
        {
            Saved = saved; Parent = parent; Heading = heading; HighwayDistance = highwayDistance;
            _taper = taper; _curve = curve; _tail = tail; _high = high; _low = low;
            _branchLength = curve.Length + (tail?.Length ?? 0f);
            float branch = _branchLength * ElevatedHighway.TileSize;
            FlatStart = TaperLength + Math.Max(4f, branch * .26f);
            FlatEnd = Length - Math.Max(8f, branch * .30f);
            Steps = Math.Max(24, (int)Math.Ceiling(Length * 2f));
        }

        internal RoadPoint Sample(float travel, out RoadPoint bearing, out float height, out float grade)
        {
            float outward = Saved.entrance ? Length - travel : travel;
            var point = SampleOutward(outward, out bearing, out height, out grade);
            if (Saved.entrance) { bearing *= -1f; grade = -grade; }
            return point;
        }

        internal RoadPoint SampleOutward(float distance, out RoadPoint bearing, out float height, out float grade)
        {
            float s = distance / ElevatedHighway.TileSize;
            RoadPoint point;
            if (s <= _taper.Length) point = _taper.Sample(s, out bearing);
            else if (_tail == null || s <= _taper.Length + _curve.Length)
                point = _curve.Sample(s - _taper.Length, out bearing);
            else point = _tail.Sample(s - _taper.Length - _curve.Length, out bearing);
            float t = GradeProgress(distance);
            height = HeightAtProgress(t);
            grade = (_low - _high) / Math.Max(.001f, FlatEnd - FlatStart) * 6f * t * (1f - t);
            return point;
        }

        internal float Height(float distance) => HeightAtProgress(GradeProgress(distance));

        internal float PeakGrade(float from, float to)
        {
            float a = GradeProgress(Saved.entrance ? Length - to : from);
            float b = GradeProgress(Saved.entrance ? Length - from : to);
            float t = Math.Clamp(.5f, a, b);
            return Math.Abs(_low - _high) / Math.Max(.001f, FlatEnd - FlatStart) * 6f * t * (1f - t);
        }

        private float GradeProgress(float distance) =>
            Math.Clamp((distance - FlatStart) / Math.Max(.001f, FlatEnd - FlatStart), 0f, 1f);

        private float HeightAtProgress(float t) => _high + (_low - _high) * t * t * (3f - 2f * t);

        internal void Quad(int step, float halfWidth, float offset, Span<RoadPoint> quad)
        {
            var a = SampleOutward(Length * step / Steps, out var first, out _, out _);
            var b = SampleOutward(Length * (step + 1) / Steps, out var last, out _, out _);
            quad[0] = a + first.Right * (offset - halfWidth);
            quad[1] = a + first.Right * (offset + halfWidth);
            quad[2] = b + last.Right * (offset + halfWidth);
            quad[3] = b + last.Right * (offset - halfWidth);
        }

        internal bool CoversBarrier(int tile, RoadPoint point)
        {
            if (!Tiles.TryGetValue(tile, out var span)) return false;
            RoadPoint a = SampleOutward(Length * span.First / Steps, out _, out _, out _);
            for (int i = span.First; i <= span.Last; i++)
            {
                RoadPoint b = SampleOutward(Length * (i + 1) / Steps, out _, out _, out _);
                RoadPoint line = b - a;
                float t = Math.Clamp(RoadPoint.Dot(point - a, line) / Math.Max(.00001f, line.LengthSquared), 0f, 1f);
                if ((point - (a + line * t)).LengthSquared <= (HalfWidth + .045f) * (HalfWidth + .045f)) return true;
                a = b;
            }
            return false;
        }

        internal bool CoversSurface(int tile, RoadPoint point, float from, float to)
        {
            if (!Tiles.TryGetValue(tile, out var span)) return false;
            Span<RoadPoint> quad = stackalloc RoadPoint[4];
            float step = Length / Steps;
            int first = Math.Max(span.First, (int)(from / step));
            int last = Math.Min(span.Last, (int)(to / step));
            for (int i = first; i <= last; i++)
            {
                Quad(i, HalfWidth, 0f, quad);
                if (RoadRibbonClip.Contains(quad, point)) return true;
            }
            return false;
        }

        internal static RoadArc Curve(RoadPoint a, RoadPoint from, RoadPoint b, RoadPoint to, float handle)
        {
            RoadPoint c = a + from * handle, d = b - to * handle;
            return new RoadArc(new RoadSegment(a.X, a.Z, c.X, c.Z, b.X, b.Z, RoadType.OneWay)
                { starterCubic = true, c2x = d.X, c2z = d.Z });
        }

        internal static bool HasGentleCurve(RoadArc curve)
        {
            RoadPoint prior = curve.Sample(0f, out var before);
            for (float s = .125f; s < curve.Length + .125f; s += .125f)
            {
                var point = curve.Sample(Math.Min(s, curve.Length), out var direction);
                float length = (point - prior).Length;
                // A degenerate final interval is possible at an exact eighth of a cell.
                if (length > .0001f && (direction - before).Length > length / MinimumRadius + .0005f) return false;
                prior = point; before = direction;
            }
            return true;
        }
    }
}
