using System;

namespace XCity
{
    // Visual shoreline only. Each edge shares the same land/water samples with its neighboring tile.
    internal readonly struct FreshWaterOutline
    {
        internal const float BankWidth = 0.22f; // proportion of a cell
        private readonly byte _dry;
        private readonly bool _subdivide;

        internal FreshWaterOutline(byte dry, bool subdivide = false)
        {
            _dry = dry;
            _subdivide = subdivide || dry != 0;
        }

        internal int PatchCount => _subdivide ? 8 : 1;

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
            return new FreshWaterOutline(dry, subdivide);
        }

        internal void Patch(int patch, Span<Point> wet, Span<Point> bank, out int wetCount, out int bankCount)
        {
            bankCount = 0;
            if (!_subdivide)
            {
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
                    float t = BankWidth * 2f; // from the dry sample toward the wet sample
                    var edge = new Point(upper.U + (lower.U - upper.U) * t, upper.V + (lower.V - upper.V) * t, true);
                    wet[wetCount++] = edge;
                    bank[bankCount++] = edge;
                }
                if (dry) bank[bankCount++] = Rim[current];
                else wet[wetCount++] = Rim[current];
                previous = current;
            }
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
            bool east = u > 0.5f, north = v > 0.5f;
            float du = 2f * (east ? 1f - u : u), dv = 2f * (north ? 1f - v : v);
            float corner = east ? (north ? _ne : _se) : (north ? _nw : _sw);
            float edgeX = north ? _north : _south;
            float edgeZ = east ? _east : _west;
            if (du + dv <= 1f) return corner + (edgeX - corner) * du + (edgeZ - corner) * dv;
            return _center + (edgeZ - _center) * (1f - du) + (edgeX - _center) * (1f - dv);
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

    // Render elevation is derived from the water tiers without changing rules, saves, or bridge clearance data.
    internal static class FreshWaterProfile
    {
        internal const float Lift = 0.015f; // separates tier-zero fresh water from the ocean plane

        private const float BaseY = BridgeProfile.WaterSurface + Lift;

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
                WaterKind.Sea => BaseY,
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
            return sea || count == 0 ? BaseY : total / count + BaseY;
        }
    }
}
