using System;

namespace XCity
{
    // Visual shoreline only. Each edge shares the same land/water samples with its neighboring tile.
    internal readonly struct FreshWaterOutline
    {
        private readonly int _x, _z;
        private readonly byte _dry;
        private readonly bool _subdivide;
        private readonly byte _splitEdges;
        internal const int MaxPolygonPoints = 6;

        internal FreshWaterOutline(byte dry, bool subdivide = false, byte splitEdges = 0, int x = 0, int z = 0)
        {
            _splitEdges = splitEdges;
            _dry = dry;
            _subdivide = subdivide || dry != 0;
            _x = x;
            _z = z;
        }

        internal int PatchCount => _subdivide ? 8 : _splitEdges != 0 ? 2 : 1;

        internal static FreshWaterOutline SurfaceAt(int x, int z, FreshWaterPatch water)
        {
            FreshWaterOutline outline = At(x, z, water.IsSlope);
            if (outline._subdivide) return outline;

            byte edges = 0;
            if (NeedsMidpoint(x - 1, z)) edges |= 2;
            if (NeedsMidpoint(x, z + 1)) edges |= 8;
            if (NeedsMidpoint(x + 1, z)) edges |= 32;
            if (NeedsMidpoint(x, z - 1)) edges |= 128;
            return new FreshWaterOutline(0, splitEdges: edges);

            static bool NeedsMidpoint(int nx, int nz) =>
                WorldTerrain.IsFreshWater(nx, nz) &&
                (At(nx, nz)._subdivide ||
                    (WorldTerrain.WaterKind(nx, nz) == WaterKind.River && FreshWaterProfile.At(nx, nz).IsSlope));
        }

        internal readonly struct Point
        {
            internal readonly float U, V;
            internal readonly bool Waterline;
            internal Point(float u, float v, bool waterline = false) { U = u; V = v; Waterline = waterline; }
        }

        private static readonly Point[] Rim =
        {
            new Point(0f, 0f), new Point(0f, 0.5f), new Point(0f, 1f), new Point(0.5f, 1f),
            new Point(1f, 1f), new Point(1f, 0.5f), new Point(1f, 0f), new Point(0.5f, 0f),
            new Point(0.5f, 0.5f)
        };

        internal static FreshWaterOutline At(int x, int z, bool subdivide = false)
        {
            bool west = WorldTerrain.IsLand(x - 1, z), east = WorldTerrain.IsLand(x + 1, z);
            bool south = WorldTerrain.IsLand(x, z - 1), north = WorldTerrain.IsLand(x, z + 1);
            byte dry = 0;
            if (west || south || WorldTerrain.IsLand(x - 1, z - 1)) dry |= 1;
            if (west) dry |= 2;
            if (west || north || WorldTerrain.IsLand(x - 1, z + 1)) dry |= 4;
            if (north) dry |= 8;
            if (east || north || WorldTerrain.IsLand(x + 1, z + 1)) dry |= 16;
            if (east) dry |= 32;
            if (east || south || WorldTerrain.IsLand(x + 1, z - 1)) dry |= 64;
            if (south) dry |= 128;
            return new FreshWaterOutline(dry, subdivide, x: x, z: z);
        }

        internal void Patch(int patch, Span<Point> wet, Span<Point> bank, out int wetCount, out int bankCount)
        {
            bankCount = 0;
            if (!_subdivide)
            {
                if (_splitEdges != 0)
                {
                    // Split the square along its diagonal. Anchor each fan at an inserted
                    // midpoint if present, so every shared vertex belongs to a real triangle.
                    int start = patch * 4;
                    wetCount = 0;
                    int anchor = 0;
                    for (int j = 0; j <= 4; j++)
                    {
                        int rim = (start + j) & 7;
                        if ((j & 1) != 0)
                        {
                            if ((_splitEdges & (1 << rim)) == 0) continue;
                            anchor = wetCount;
                        }
                        wet[wetCount++] = Rim[rim];
                    }
                    Rotate(wet, wetCount, anchor);
                    return;
                }
                wet[0] = Rim[0]; wet[1] = Rim[2]; wet[2] = Rim[4]; wet[3] = Rim[6];
                wetCount = 4;
                return;
            }

            // Each quadrant uses a diagonal between its edge midpoints. That diagonal clips
            // convex corners and joins both shoulders across concave or diagonal land corners.
            int corner = (patch / 2) * 2;
            int a = (corner + 7) & 7, b = (corner + 1) & 7;
            if ((patch & 1) == 0) Clip(corner, b, a, wet, bank, out wetCount, out bankCount);
            else Clip(8, a, b, wet, bank, out wetCount, out bankCount);
        }

        private void Clip(int a, int b, int c, Span<Point> wet, Span<Point> bank, out int wetCount, out int bankCount)
        {
            wetCount = bankCount = 0;
            int previous = c;
            for (int i = 0; i < 3; i++)
            {
                int current = i == 0 ? a : i == 1 ? b : c;
                bool dry = (_dry & (1 << current)) != 0;
                bool wasDry = (_dry & (1 << previous)) != 0;
                if (wasDry != dry)
                {
                    Point upper = Rim[dry ? current : previous];
                    Point lower = Rim[dry ? previous : current];
                    // A shared segment has the same endpoints in both tiles.
                    float wave = WorldTerrain.Noise(_x + (upper.U + lower.U) * 0.5f,
                        _z + (upper.V + lower.V) * 0.5f, 3);
                    float t = 0.28f + wave * 0.38f;
                    var edge = new Point(upper.U + (lower.U - upper.U) * t, upper.V + (lower.V - upper.V) * t, true);
                    wet[wetCount++] = edge;
                    bank[bankCount++] = edge;
                }
                if (dry) bank[bankCount++] = Rim[current];
                else wet[wetCount++] = Rim[current];
                previous = current;
            }

            if (wetCount == 0 || bankCount == 0) return;
            // Use the rim vertex as the fan anchor on both sides of the cut.
            RoundCut(wet, ref wetCount, bank, ref bankCount);
        }

        private static void RoundCut(Span<Point> wet, ref int wetCount, Span<Point> bank, ref int bankCount)
        {
            int wetAnchor = SampleIndex(wet, wetCount), bankAnchor = SampleIndex(bank, bankCount);
            Rotate(wet, wetCount, wetAnchor);
            Rotate(bank, bankCount, bankAnchor);

            int cut = CutIndex(wet);
            Point a = wet[cut], b = wet[cut + 1];
            // Changing bank width along a straight reach must not turn every triangle into a bend.
            if (Math.Abs(a.U - b.U) < 0.10f || Math.Abs(a.V - b.V) < 0.10f) return;

            // Sample the same quadratic on both sides of the cut, in opposite winding order.
            Point tip = wetCount == 3 ? wet[0] : bank[0];
            float controlU = (a.U + b.U) * 0.20f + tip.U * 0.60f;
            float controlV = (a.V + b.V) * 0.20f + tip.V * 0.60f;
            var first = new Point((4f * a.U + 4f * controlU + b.U) / 9f,
                (4f * a.V + 4f * controlV + b.V) / 9f, true);
            var second = new Point((a.U + 4f * controlU + 4f * b.U) / 9f,
                (a.V + 4f * controlV + 4f * b.V) / 9f, true);
            Insert(wet, ref wetCount, cut + 1, first, second);
            Insert(bank, ref bankCount, CutIndex(bank) + 1, second, first);

            static int SampleIndex(Span<Point> points, int count)
            {
                // Prefer the sample following the cut so the two shoreline vertices are consecutive.
                for (int i = 0; i < count; i++)
                    if (!points[i].Waterline && points[(i + count - 1) % count].Waterline) return i;
                return 0;
            }

            static int CutIndex(Span<Point> points) => points[1].Waterline ? 1 : 2;

            static void Insert(Span<Point> points, ref int count, int index, Point first, Point second)
            {
                for (int i = count - 1; i >= index; i--) points[i + 2] = points[i];
                points[index] = first;
                points[index + 1] = second;
                count += 2;
            }
        }

        private static void Rotate(Span<Point> points, int count, int anchor)
        {
            if (anchor == 0) return;
            Span<Point> copy = stackalloc Point[MaxPolygonPoints];
            points.Slice(0, count).CopyTo(copy);
            for (int i = 0; i < count; i++) points[i] = copy[(i + anchor) % count];
        }
    }

    // The eight triangles use the same corner/edge/center stencil as the shoreline.
    internal readonly struct FreshWaterPatch
    {
        private readonly float _sw, _se, _nw, _ne, _west, _east, _south, _north, _center;

        internal FreshWaterPatch(float y) : this(y, y, y, y, y, y, y, y, y) { }

        internal FreshWaterPatch(float sw, float se, float nw, float ne, float west, float east,
            float south, float north, float center)
        {
            _sw = sw; _se = se; _nw = nw; _ne = ne;
            _west = west; _east = east; _south = south; _north = north; _center = center;
        }

        internal bool IsSlope => _sw != _center || _se != _center || _nw != _center || _ne != _center ||
            _west != _center || _east != _center || _south != _center || _north != _center;

        internal float Sample(float u, float v)
        {
            if (u == 0f) return EdgeSample(_sw, _west, _nw, v);
            if (u == 1f) return EdgeSample(_se, _east, _ne, v);
            if (v == 0f) return EdgeSample(_sw, _south, _se, u);
            if (v == 1f) return EdgeSample(_nw, _north, _ne, u);

            bool east = u > 0.5f, north = v > 0.5f;
            float du = 2f * (east ? 1f - u : u), dv = 2f * (north ? 1f - v : v);
            float corner = east ? (north ? _ne : _se) : (north ? _nw : _sw);
            float edgeX = north ? _north : _south;
            float edgeZ = east ? _east : _west;
            if (du + dv <= 1f) return corner + (edgeX - corner) * du + (edgeZ - corner) * dv;
            return _center + (edgeZ - _center) * (1f - du) + (edgeX - _center) * (1f - dv);
        }

        private static float EdgeSample(float start, float middle, float end, float t)
        {
            if (t == 1f) return end;
            return t < 0.5f ? start + (middle - start) * (2f * t) :
                middle + (end - middle) * (2f * t - 1f);
        }

        internal float Grade(float u, float v)
        {
            const float delta = 0.04f;
            float u0 = Math.Max(0f, u - delta), u1 = Math.Min(1f, u + delta);
            float v0 = Math.Max(0f, v - delta), v1 = Math.Min(1f, v + delta);
            return Math.Abs(Sample(u1, v) - Sample(u0, v)) / (u1 - u0) +
                Math.Abs(Sample(u, v1) - Sample(u, v0)) / (v1 - v0);
        }
    }

    internal static class FreshWaterVertexData
    {
        internal static (byte X, byte Z) FlowAt(int x, int z)
        {
            int next = WorldTerrain.Downstream(x, z);
            if (next < 0) return (128, 128);
            int size = CitySimulation.GridSize;
            int after = WorldTerrain.Downstream(next / size, next % size);
            int target = after >= 0 ? after : next;
            int dx = target / size - x, dz = target % size - z;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            return length == 0f ? ((byte)128, (byte)128) :
                ((byte)Math.Round(128f + dx / length * 127f), (byte)Math.Round(128f + dz / length * 127f));
        }

        internal static (byte Edge, byte Rapid, byte X, byte Z) Pack(FreshWaterPatch water,
            FreshWaterOutline.Point point, float cellSize, (byte X, byte Z) flow)
        {
            float grade = water.IsSlope ? water.Grade(point.U, point.V) : 0f;
            float rapid = Math.Max(0f, Math.Min(1f, (grade / cellSize - 0.04f) * 3.4f));
            return (point.Waterline ? (byte)255 : (byte)0, (byte)Math.Round(rapid * 255f), flow.X, flow.Z);
        }
    }

    // Render elevation is derived from the water tiers without changing rules, saves, or bridge clearance data.
    internal static class FreshWaterProfile
    {
        internal const float Lift = 0.015f; // separates tier-zero fresh water from the ocean plane

        private const float BaseY = BridgeProfile.WaterSurface + Lift;

        internal static FreshWaterPatch ShoreWaterAt(int x, int z) =>
            WorldTerrain.IsFreshWater(x, z) ? At(x, z) : new FreshWaterPatch(BridgeProfile.WaterSurface);

        internal static FreshWaterPatch At(int x, int z)
        {
            if (WorldTerrain.WaterKind(x, z) == WaterKind.Lake)
                return new FreshWaterPatch(WorldTerrain.SurfaceY(x, z) + BaseY);

            float center = StreamLevel(x, z) + BaseY;
            float sw = Corner(x, z), se = Corner(x + 1, z);
            float nw = Corner(x, z + 1), ne = Corner(x + 1, z + 1);
            // The route crosses a shared edge midpoint between the two filtered cell centers.
            // This keeps that center-to-center path descending even beside a higher tributary.
            return new FreshWaterPatch(sw, se, nw, ne,
                Edge(x - 1, z, sw, nw), Edge(x + 1, z, se, ne),
                Edge(x, z - 1, sw, se), Edge(x, z + 1, nw, ne), center);

            float Edge(int nx, int nz, float a, float b) => WorldTerrain.WaterKind(nx, nz) switch
            {
                WaterKind.River => (center + (StreamLevel(nx, nz) + BaseY)) * 0.5f,
                WaterKind.Lake => WorldTerrain.SurfaceY(nx, nz) + BaseY,
                WaterKind.Sea => BridgeProfile.WaterSurface,
                _ => (a + b) * 0.5f
            };
        }

        internal static TerrainPatch LandLipAt(int x, int z) =>
            new TerrainPatch(WorldTerrain.CornerY(x, z), WorldTerrain.CornerY(x + 1, z),
                WorldTerrain.CornerY(x, z + 1), WorldTerrain.CornerY(x + 1, z + 1));

        internal static float BankY(FreshWaterPatch water, TerrainPatch land, FreshWaterOutline.Point point) =>
            point.Waterline ? water.Sample(point.U, point.V) : land.Sample(point.U, point.V) + 0.007f;

        internal static float Filter(float current, float next, float second) =>
            (3f * current + 2f * next + second) / 6f;

        private static float StreamLevel(int x, int z)
        {
            float current = WorldTerrain.SurfaceY(x, z);
            int downstream = WorldTerrain.Downstream(x, z);
            if (downstream < 0) return current;
            int nx = downstream / CitySimulation.GridSize, nz = downstream % CitySimulation.GridSize;
            float next = WorldTerrain.SurfaceY(nx, nz);
            int after = WorldTerrain.Downstream(nx, nz);
            float second = after < 0 ? next :
                WorldTerrain.SurfaceY(after / CitySimulation.GridSize, after % CitySimulation.GridSize);
            return Filter(current, next, second);
        }

        private static float Corner(int x, int z)
        {
            float total = 0f;
            int count = 0;
            bool sea = false;
            for (int dx = -1; dx <= 0; dx++)
            for (int dz = -1; dz <= 0; dz++)
            {
                int tx = x + dx, tz = z + dz;
                switch (WorldTerrain.WaterKind(tx, tz))
                {
                    // River corners at a lake outlet share the lake's fixed plane.
                    case WaterKind.Lake: return WorldTerrain.SurfaceY(tx, tz) + BaseY;
                    case WaterKind.Sea: sea = true; break;
                    case WaterKind.River: total += StreamLevel(tx, tz); count++; break;
                }
            }
            if (sea) return BridgeProfile.WaterSurface;
            return count == 0 ? BaseY : total / count + BaseY;
        }
    }
}
