using System;
using System.Collections.Generic;

namespace XCity
{
    internal sealed class HighwayGeometry
    {
        internal const float HalfWidth = 1.5f;
        internal const float ShoulderStart = 1.02f;
        internal const float LaneDivider = .57f;
        internal const float MinimumRadius = 8f;
        private const float RoutingOffset = .88f;

        internal readonly struct Slice
        {
            internal readonly HighwayGeometry Geometry;
            internal readonly int First, Last;
            internal Slice(HighwayGeometry geometry, int first, int last)
            { Geometry = geometry; First = first; Last = last; }
        }

        internal readonly struct LaneCell
        {
            internal readonly HighwayGeometry Geometry;
            internal readonly RoadConnections Entry, Exit;
            internal readonly float Start, End;
            internal readonly int Side;

            internal LaneCell(HighwayGeometry geometry, RoadConnections entry, RoadConnections exit, float start, float end, int side)
            { Geometry = geometry; Entry = entry; Exit = exit; Start = start; End = end; Side = side; }

            internal RoadPoint Position(float progress, bool outer, out RoadPoint tangent)
            {
                float t = Start + (End - Start) * progress;
                RoadPoint p = Geometry.Offset(t, Side * (outer ? .8f : .34f), out tangent);
                tangent *= Side;
                return p;
            }
        }

        private RoadArc _arc;
        internal RoadArc Arc => _arc ??= new RoadArc(Segment);
        internal RoadSegment Segment { get; }
        internal int Steps { get; }
        internal readonly Dictionary<int, Slice> Tiles = new Dictionary<int, Slice>();
        internal readonly Dictionary<int, LaneCell> Lanes = new Dictionary<int, LaneCell>();

        private HighwayGeometry(RoadSegment segment)
        {
            Segment = segment;
            float length = Segment.starterCubic
                ? (Start - Control).Length + (Control - Control2).Length + (Control2 - End).Length
                : (Start - Control).Length + (Control - End).Length;
            Steps = Math.Max(8, (int)Math.Ceiling(length * 8f));
        }

        private RoadPoint Start => new RoadPoint(Segment.ax, Segment.az);
        private RoadPoint Control => new RoadPoint(Segment.cx, Segment.cz);
        private RoadPoint Control2 => new RoadPoint(Segment.c2x, Segment.c2z);
        private RoadPoint End => new RoadPoint(Segment.bx, Segment.bz);

        internal static bool TryCreate(RoadSegment segment, out HighwayGeometry geometry)
        {
            geometry = null;
            if (segment.type != RoadType.Highway ||
                !ValidPoint(segment.ax, segment.az) || !ValidPoint(segment.cx, segment.cz) || !ValidPoint(segment.bx, segment.bz))
                return false;

            if (segment.starterCubic && !ValidPoint(segment.c2x, segment.c2z)) return false;
            var shape = new HighwayGeometry(segment);
            var a = shape.Control - shape.Start;
            var b = shape.End - shape.Control;
            var acceleration = b - a;
            float closest = acceleration.LengthSquared <= 1e-8f ? 0f :
                Math.Max(0f, Math.Min(1f, -RoadPoint.Dot(a, acceleration) / acceleration.LengthSquared));
            float speed = (a + acceleration * closest).Length;
            double determinant = Math.Abs((double)a.X * b.Z - (double)a.Z * b.X);
            bool validCurve = segment.starterCubic ? shape.IsStarterCurve() : speed >= 1e-4f &&
                (determinant <= 1e-7 || 2.0 * speed * speed * speed >= MinimumRadius * determinant);
            if ((shape.End - shape.Start).Length < 1f || !validCurve ||
                shape.Steps > CitySimulation.MaxSegmentCells * 8)
                return false;
            if (!shape.BuildTiles() || !shape.BuildLane(1) || !shape.BuildLane(-1)) return false;
            geometry = shape;
            return true;

            static bool ValidPoint(float x, float z) => x >= 0f && x <= CitySimulation.GridSize &&
                z >= 0f && z <= CitySimulation.GridSize;
        }

        internal const float AvenueHalfWidth = .98f;

        internal static bool TryCreateAvenue(RoadSegment segment, out HighwayGeometry geometry)
        {
            geometry = null;
            if (!segment.wideAvenue || segment.type != RoadType.Avenue || segment.starterCubic ||
                !float.IsFinite(segment.cx) || !float.IsFinite(segment.cz) || !segment.SliderRadiusFits() ||
                !CitySimulation.IsInBounds((int)Math.Floor(segment.ax), (int)Math.Floor(segment.az)) ||
                !CitySimulation.IsInBounds((int)Math.Floor(segment.bx), (int)Math.Floor(segment.bz))) return false;
            segment = AvenueCenterline(segment);
            var shape = new HighwayGeometry(segment);
            if (shape.Steps > CitySimulation.MaxSegmentCells * 8 || !shape.BuildTiles(AvenueHalfWidth)) return false;
            geometry = shape;
            return true;
        }

        internal static RoadSegment AvenueCenterline(RoadSegment segment, bool toStored = false)
        {
            if (!segment.wideAvenue) return segment;
            float shift = toStored ? -.5f : .5f;
            // Match the positive-side companion row of the straight avenue tool.
            if (Math.Abs(segment.bx - segment.ax) >= Math.Abs(segment.bz - segment.az))
            {
                segment.az += shift; segment.cz += shift; segment.bz += shift;
            }
            else
            {
                segment.ax += shift; segment.cx += shift; segment.bx += shift;
            }
            return segment;
        }

        private bool IsStarterCurve()
        {
            // A starter curve has two parallel end tangents and linear distance along
            // the primary axis. Its transverse second derivative is largest at the ends.
            var delta = End - Start;
            bool alongX = Math.Abs(delta.X) >= Math.Abs(delta.Z);
            float longitudinal = alongX ? delta.X : delta.Z;
            float across = alongX ? delta.Z : delta.X;
            if (longitudinal <= 0f || Math.Abs(across) * (6f * MinimumRadius) > longitudinal * longitudinal) return false;
            var a = Control - Start;
            var b = End - Control2;
            return (a - b).LengthSquared < .0001f &&
                Math.Abs((alongX ? a.X : a.Z) - longitudinal / 3f) < .01f &&
                Math.Abs(alongX ? a.Z : a.X) < .001f;
        }

        internal RoadPoint Offset(float t, float offset, out RoadPoint tangent)
        {
            if (Segment.starterCubic)
            {
                float reverse = 1f - t;
                tangent = ((Control - Start) * (reverse * reverse) + (Control2 - Control) * (2f * reverse * t) +
                    (End - Control2) * (t * t)).Unit;
                var (x, z) = Segment.At(t);
                return new RoadPoint(x, z) + tangent.Right * offset;
            }
            float u = 1f - t;
            tangent = ((Control - Start) * u + (End - Control) * t).Unit;
            return Start + (Control - Start) * (2f * u * t) + (End - Start) * (t * t) + tangent.Right * offset;
        }

        internal void Quad(int step, float left, float right, Span<RoadPoint> result, int interval = 1)
        {
            float a = (float)step / Steps, b = (float)Math.Min(Steps, step + interval) / Steps;
            result[0] = Offset(a, left, out _);
            result[1] = Offset(b, left, out _);
            result[2] = Offset(b, right, out _);
            result[3] = Offset(a, right, out _);
        }

        private bool BuildTiles(float halfWidth = HalfWidth)
        {
            Span<RoadPoint> quad = stackalloc RoadPoint[4];
            Span<RoadPoint> clipped = stackalloc RoadPoint[8];
            for (int i = 0; i < Steps; i++)
            {
                Quad(i, -halfWidth, halfWidth, quad);
                float minX = quad[0].X, maxX = minX, minZ = quad[0].Z, maxZ = minZ;
                foreach (var p in quad)
                {
                    minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
                    minZ = Math.Min(minZ, p.Z); maxZ = Math.Max(maxZ, p.Z);
                }
                for (int x = (int)Math.Floor(minX); x < (int)Math.Ceiling(maxX); x++)
                for (int z = (int)Math.Floor(minZ); z < (int)Math.Ceiling(maxZ); z++)
                {
                    int n = ClipToTile(quad, x, z, clipped);
                    if (n < 3) continue;
                    float area = 0f;
                    for (int j = 2; j < n; j++)
                    {
                        var a = clipped[j - 1] - clipped[0];
                        var b = clipped[j] - clipped[0];
                        area += a.X * b.Z - a.Z * b.X;
                    }
                    if (Math.Abs(area) < 1e-6f) continue;
                    if (!CitySimulation.IsInBounds(x, z)) return false;
                    int key = CitySimulation.CellIndex(x, z);
                    int first = Tiles.TryGetValue(key, out var previous) ? previous.First : i;
                    Tiles[key] = new Slice(this, first, i);
                }
            }
            return Tiles.Count > 0;
        }

        internal static int ClipToTile(ReadOnlySpan<RoadPoint> quad, int x, int z, Span<RoadPoint> result)
        {
            Span<RoadPoint> buffer = stackalloc RoadPoint[8];
            int n = RoadRibbonClip.HalfPlane(quad, buffer, true, x, true);
            if (n < 3) return 0;
            n = RoadRibbonClip.HalfPlane(buffer.Slice(0, n), result, true, x + 1, false);
            if (n < 3) return 0;
            n = RoadRibbonClip.HalfPlane(result.Slice(0, n), buffer, false, z, true);
            return n < 3 ? 0 : RoadRibbonClip.HalfPlane(buffer.Slice(0, n), result, false, z + 1, false);
        }

        private bool BuildLane(int side)
        {
            var path = new List<(int X, int Z, float Boundary)>();
            int samples = Steps * 4;
            for (int i = 0; i <= samples; i++)
            {
                float t = side > 0 ? (float)i / samples : 1f - (float)i / samples;
                float sampleT = Segment.starterCubic ? Math.Max(1e-4f, Math.Min(1f - 1e-4f, t)) : t;
                RoadPoint p = Offset(sampleT, side * RoutingOffset, out _);
                int x = (int)Math.Floor(p.X), z = (int)Math.Floor(p.Z);
                if (i == 0) { path.Add((x, z, t)); continue; }
                var previous = path[path.Count - 1];
                if (x == previous.X && z == previous.Z) continue;
                float boundary = t - side * .5f / samples;
                if (x != previous.X && z != previous.Z)
                {
                    // A sampled diagonal crosses one of two shared edges first.
                    // Choose the first cell intersected by the physical lane.
                    RoadPoint mid = Offset(boundary, side * RoutingOffset, out _);
                    bool xFirst = (int)Math.Floor(mid.X) == x || !Contains(previous.X, z);
                    path.Add(xFirst ? (x, previous.Z, boundary) : (previous.X, z, boundary));
                }
                path.Add((x, z, boundary));
            }

            if (path.Count < 2) return false;
            for (int i = 0; i < path.Count; i++)
            {
                var (x, z, start) = path[i];
                if (!Contains(x, z)) return false;
                RoadConnections entry = i == 0 ? RoadConnections.None : RoadCatalog.Direction(path[i - 1].X - x, path[i - 1].Z - z);
                RoadConnections exit = i == path.Count - 1 ? RoadConnections.None : RoadCatalog.Direction(path[i + 1].X - x, path[i + 1].Z - z);
                if (i != 0 && entry == RoadConnections.None || i != path.Count - 1 && exit == RoadConnections.None)
                    return false;
                int key = CitySimulation.CellIndex(x, z);
                if (Lanes.ContainsKey(key)) return false;
                float end = i + 1 < path.Count ? path[i + 1].Boundary : side > 0 ? 1f : 0f;
                Lanes.Add(key, new LaneCell(this, entry, exit, start, end, side));
            }
            return true;

            bool Contains(int x, int z) => CitySimulation.IsInBounds(x, z) && Tiles.ContainsKey(CitySimulation.CellIndex(x, z));
        }

        internal bool SharesEndpoint(HighwayGeometry other, int tile)
        {
            if (!Tiles.TryGetValue(tile, out var here) || !other.Tiles.TryGetValue(tile, out var there)) return false;
            return Match(0f, 0f) || Match(0f, 1f) || Match(1f, 0f) || Match(1f, 1f);

            bool Match(float first, float second)
            {
                if ((first == 0f ? here.First != 0 : here.Last != Steps - 1) ||
                    (second == 0f ? there.First != 0 : there.Last != other.Steps - 1)) return false;
                var p = Offset(first, 0f, out RoadPoint a);
                var q = other.Offset(second, 0f, out RoadPoint b);
                return (p - q).LengthSquared < 1e-6f &&
                    RoadPoint.Dot(a, b) * (first == second ? -1f : 1f) > .9999f;
            }
        }
    }
}
