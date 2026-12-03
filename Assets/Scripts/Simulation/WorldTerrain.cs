using System;
using System.Collections.Generic;

namespace XCity
{
    internal readonly struct WorldView
    {
        private const int Step = 8;
        private const int Radius = 17;
        private readonly int _anchorX;
        private readonly int _anchorZ;

        public WorldView(int x, int z)
        {
            _anchorX = x / Step * Step;
            _anchorZ = z / Step * Step;
        }

        public int MinX => Math.Max(0, _anchorX - Radius);
        public int MaxX => Math.Min(CitySimulation.GridSize - 1, _anchorX + Step + Radius);
        public int MinZ => Math.Max(0, _anchorZ - Radius);
        public int MaxZ => Math.Min(CitySimulation.GridSize - 1, _anchorZ + Step + Radius);

        public bool Contains(int x, int z) => x >= MinX && x <= MaxX && z >= MinZ && z <= MaxZ;
        public bool SameAnchor(WorldView other) => _anchorX == other._anchorX && _anchorZ == other._anchorZ;
    }

    public enum MapStyle
    {
        Classic,   // the original archipelago; every save before schema 14 uses it
        Continent,
        Islands,
        RiverDelta,
        CoastalBay,
        HighlandValley
    }

    public readonly struct MapSpec : IEquatable<MapSpec>
    {
        public readonly MapStyle Style;
        public readonly int Seed;
        public readonly bool CoastalProfiles;
        public readonly bool WideBeaches;

        public MapSpec(MapStyle style, int seed, bool coastalProfiles = false, bool wideBeaches = false)
        {
            Style = style;
            Seed = style == MapStyle.Classic ? 0 : seed;
            CoastalProfiles = style != MapStyle.Classic && (coastalProfiles || wideBeaches);
            WideBeaches = CoastalProfiles && wideBeaches;
        }

        public static MapSpec Classic => new MapSpec(MapStyle.Classic, 0);
        public bool Equals(MapSpec other) => Style == other.Style && Seed == other.Seed &&
            CoastalProfiles == other.CoastalProfiles && WideBeaches == other.WideBeaches;
        public override bool Equals(object obj) => obj is MapSpec other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Style, Seed, CoastalProfiles, WideBeaches);
        public static bool operator ==(MapSpec a, MapSpec b) => a.Equals(b);
        public static bool operator !=(MapSpec a, MapSpec b) => !a.Equals(b);
    }

    public enum WaterKind : byte { Land, Sea, River, Lake }

    internal readonly struct TerrainPatch
    {
        internal const int GroundSubdivisions = 4;
        private readonly float _sw, _se, _nw, _ne;
        private readonly float _swX, _seX, _nwX, _neX;
        private readonly float _swZ, _seZ, _nwZ, _neZ;
        private readonly bool _rounded;

        public TerrainPatch(float sw, float se, float nw, float ne)
            : this()
        {
            _sw = sw;
            _se = se;
            _nw = nw;
            _ne = ne;
        }

        internal TerrainPatch(TerrainPatch corners, (float X, float Z) sw, (float X, float Z) se,
            (float X, float Z) nw, (float X, float Z) ne)
            : this(corners._sw, corners._se, corners._nw, corners._ne)
        {
            _swX = sw.X - (_se - _sw);
            _seX = se.X - (_se - _sw);
            _nwX = nw.X - (_ne - _nw);
            _neX = ne.X - (_ne - _nw);
            _swZ = sw.Z - (_nw - _sw);
            _nwZ = nw.Z - (_nw - _sw);
            _seZ = se.Z - (_ne - _se);
            _neZ = ne.Z - (_ne - _se);
            _rounded = true;
        }

        internal float MaxY => Math.Max(Math.Max(_sw, _se), Math.Max(_nw, _ne));
        internal float MinY => Math.Min(Math.Min(_sw, _se), Math.Min(_nw, _ne));
        internal float Rise => MaxY - MinY;

        public bool IsSlope => _sw != _se || _sw != _nw || _sw != _ne;

        public float Sample(float u, float v)
        {
            float height = Lerp(Lerp(_sw, _se, u), Lerp(_nw, _ne, u), v);
            if (!_rounded || u <= 0f || u >= 1f || v <= 0f || v >= 1f) return height;

            // Fade the Hermite corrections toward the perpendicular edges. The perimeter
            // stays linear so ground, paving and banks can meet with different tessellation.
            float alongX = Correction(u, Lerp(_swX, _nwX, v), Lerp(_seX, _neX, v));
            float alongZ = Correction(v, Lerp(_swZ, _seZ, u), Lerp(_nwZ, _neZ, u));
            float uFade = 4f * u * (1f - u), vFade = 4f * v * (1f - v);
            return Math.Clamp(height + alongX * vFade * vFade + alongZ * uFade * uFade, MinY, MaxY);
        }

        internal (float X, float Z) SlopeAt(float u, float v)
        {
            if (!_rounded) return (DeltaX(v), DeltaZ(u));
            const float step = 1f / 128f;
            float west = Math.Max(0f, u - step), east = Math.Min(1f, u + step);
            float south = Math.Max(0f, v - step), north = Math.Min(1f, v + step);
            return ((Sample(east, v) - Sample(west, v)) / (east - west),
                (Sample(u, north) - Sample(u, south)) / (north - south));
        }

        public float DeltaX(float v) => Lerp(_se - _sw, _ne - _nw, v);
        public float DeltaZ(float u) => Lerp(_nw - _sw, _ne - _se, u);

        private static float Correction(float t, float start, float end) =>
            t * (1f - t) * ((1f - t) * start - t * end);

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }

    internal static class WorldTerrain
    {
        internal const int MetersPerCell = 4;
        private const int Size = CitySimulation.GridSize;
        // Signed land height per cell (>= 0 is land), computed once per map.
        private static WaterKind[] _water;
        private static int[] _downstream;
        private static byte[] _tiers;
        private static byte[] _sand;
        private static float[] _corners = new float[(Size + 1) * (Size + 1)];
        private static float[] _height = MapGenerator.Generate(MapSpec.Classic, out _start, out _water, out _downstream, out _tiers);
        private static (int X, int Z) _start;
        private static readonly Dictionary<int, byte> OriginalTiers = new Dictionary<int, byte>();
        private static readonly object Gate = new object();

        public static MapSpec Current { get; private set; } = MapSpec.Classic;
        internal static bool HasTerraces => Current.Style != MapStyle.Classic || OriginalTiers.Count != 0;

        /// <summary>Centre of the guaranteed buildable start area (for the first camera position).</summary>
        public static (int X, int Z) Start => _start;

        /// <summary>
        /// Activates a map and its city-specific terrain edits before building a scene or restoring a city.
        /// </summary>
        public static void Use(MapSpec spec, IReadOnlyDictionary<int, byte> edits = null)
        {
            lock (Gate)
            {
                if (spec == Current)
                {
                    foreach (var item in OriginalTiers) _tiers[item.Key] = item.Value;
                    foreach (var item in OriginalTiers) RefreshEditedCorners(item.Key / Size, item.Key % Size);
                }
                else
                {
                    _height = MapGenerator.Generate(spec, out _start, out _water, out _downstream, out _tiers, out _sand);
                    _corners = spec.Style == MapStyle.Classic ? new float[(Size + 1) * (Size + 1)] :
                        MapGenerator.BuildSurfaceCorners(_tiers, _water, spec.CoastalProfiles ? _height : null);
                    Current = spec;
                }
                OriginalTiers.Clear();
                if (edits == null) return;
                foreach (var item in edits) SetTier(item.Key / Size, item.Key % Size, item.Value);
            }
        }

        internal static Dictionary<int, byte> CopyEdits()
        {
            if (OriginalTiers.Count == 0) return null;
            var edits = new Dictionary<int, byte>(OriginalTiers.Count);
            foreach (int index in OriginalTiers.Keys) edits.Add(index, _tiers[index]);
            return edits;
        }

        internal static byte SetTier(int x, int z, byte tier)
        {
            int index = x * Size + z;
            if (!OriginalTiers.TryGetValue(index, out byte original)) original = _tiers[index];
            if (tier == original) OriginalTiers.Remove(index);
            else OriginalTiers[index] = original;
            _tiers[index] = tier;
            RefreshEditedCorners(x, z);
            return original;
        }

        // The corner kernel samples the inclusive offsets [-2, 0] in both axes.
        // Only these nine corners and their touching land tiles can change.
        private static void RefreshEditedCorners(int x, int z)
        {
            for (int cx = x; cx <= Math.Min(Size, x + 2); cx++)
            for (int cz = z; cz <= Math.Min(Size, z + 2); cz++)
                _corners[cx * (Size + 1) + cz] = MapGenerator.SurfaceCorner(_tiers, _water, cx, cz,
                    coastalHeight: Current.CoastalProfiles ? _height : null);
        }

        internal static TerrainPatch SurfaceAfterEdit(int x, int z, int changedIndex, byte tier, IReadOnlyDictionary<int, byte> planned) =>
            LandSurface(x, z, preview: true, changedIndex, tier, planned);

        public static bool IsLand(int x, int z) =>
            x >= 0 && z >= 0 && x < Size && z < Size && _height[x * Size + z] >= 0f;

        internal const float TerraceStep = 2f;
        internal const float MaxSurfaceY = 3 * TerraceStep;

        public static byte Tier(int x, int z) =>
            (uint)x < Size && (uint)z < Size ? _tiers[x * Size + z] : (byte)0;

        public static float CornerY(int cx, int cz) =>
            (uint)cx <= Size && (uint)cz <= Size ? _corners[cx * (Size + 1) + cz] : 0f;

        internal static TerrainPatch GetSurface(int x, int z)
        {
            if ((uint)x >= Size || (uint)z >= Size) return default;
            if (!IsLand(x, z))
            {
                // Water has a level per tile; the terrain lattice describes land, not waterfalls.
                float level = Tier(x, z) * TerraceStep;
                return new TerrainPatch(level, level, level, level);
            }
            return LandSurface(x, z);
        }

        private static TerrainPatch LandSurface(int x, int z, bool preview = false, int changedIndex = -1,
            byte tier = 0, IReadOnlyDictionary<int, byte> planned = null)
        {
            float sw = Corner(x, z), se = Corner(x + 1, z), nw = Corner(x, z + 1), ne = Corner(x + 1, z + 1);
            var patch = new TerrainPatch(sw, se, nw, ne);
            if (!patch.IsSlope) return patch;

            return new TerrainPatch(patch,
                (Tangent(sw - Corner(x - 1, z), se - sw), Tangent(sw - Corner(x, z - 1), nw - sw)),
                (Tangent(se - sw, Corner(x + 2, z) - se), Tangent(se - Corner(x + 1, z - 1), ne - se)),
                (Tangent(nw - Corner(x - 1, z + 1), ne - nw), Tangent(nw - sw, Corner(x, z + 2) - nw)),
                (Tangent(ne - nw, Corner(x + 2, z + 1) - ne), Tangent(ne - se, Corner(x + 1, z + 2) - ne)));

            float Corner(int cx, int cz)
            {
                cx = Math.Clamp(cx, 0, Size);
                cz = Math.Clamp(cz, 0, Size);
                return preview ? MapGenerator.SurfaceCorner(_tiers, _water, cx, cz, changedIndex, tier, planned,
                        Current.CoastalProfiles ? _height : null)
                    : _corners[cx * (Size + 1) + cz];
            }

            // A flat run or reversal has zero tangent. Otherwise limit the shared tangent
            // to the smaller rise so the rounded profile does not overshoot either corner.
            static float Tangent(float before, float after) => before > 0f && after > 0f ? Math.Min(before, after) :
                before < 0f && after < 0f ? Math.Max(before, after) : 0f;
        }

        public static float SurfaceY(int x, int z) => GetSurface(x, z).Sample(0.5f, 0.5f);

        public static float SurfaceY(float worldX, float worldZ, float cellSize)
        {
            float u = worldX / cellSize, v = worldZ / cellSize;
            int x = (int)Math.Floor(u), z = (int)Math.Floor(v);
            return GetSurface(x, z).Sample(u - x, v - z);
        }

        internal static (float X, float Z) GroundGradient(int x, int z, float u, float v)
        {
            var sw = Gradient(x, z);
            var se = Gradient(x + 1, z);
            var nw = Gradient(x, z + 1);
            var ne = Gradient(x + 1, z + 1);
            return (Lerp(Lerp(sw.X, se.X, u), Lerp(nw.X, ne.X, u), v),
                Lerp(Lerp(sw.Z, se.Z, u), Lerp(nw.Z, ne.Z, u), v));

        }

        internal static (float X, float Z) Gradient(int cx, int cz) =>
            ((CornerY(cx + 1, cz) - CornerY(cx - 1, cz)) * 0.5f,
                (CornerY(cx, cz + 1) - CornerY(cx, cz - 1)) * 0.5f);

        internal static (float X, float Z, float Chance) ScenerySite(int x, int z, int layer)
        {
            // Use the map seed independently of the simulation random stream.
            int sx = unchecked(x + Current.Seed * 17 + layer * 137);
            int sz = unchecked(z + Current.Seed * 31 - layer * 47);
            return (0.16f + Hash(sx, sz) * 0.68f, 0.16f + Hash(sz, sx + 53) * 0.68f, Hash(sx - 71, sz + 59));
        }

        public static float SlopeRise(int x, int z) => GetSurface(x, z).Rise;

        public static bool IsSlope(int x, int z) => GetSurface(x, z).IsSlope;

        public static float LandHeight(int x, int z) =>
            x >= 0 && z >= 0 && x < Size && z < Size ? _height[x * Size + z] : -1f;

        internal static byte SandCoverage(int x, int z) =>
            _sand != null && (uint)x < Size && (uint)z < Size ? _sand[x * Size + z] : (byte)0;

        public static WaterKind WaterKind(int x, int z) =>
            x >= 0 && z >= 0 && x < Size && z < Size ? _water[x * Size + z] : XCity.WaterKind.Sea;

        public static bool IsFreshWater(int x, int z) =>
            WaterKind(x, z) is XCity.WaterKind.River or XCity.WaterKind.Lake;

        internal static float SeaDepth(int x, int z) =>
            (uint)x < Size && (uint)z < Size ? Math.Max(0f, -_height[x * Size + z]) : 8f;

        internal static bool HasPortDepth(int x, int z) =>
            !Current.CoastalProfiles || SeaDepth(x, z) >= MapGenerator.MinimumPortDepth;

        // The next river cell, packed as x * GridSize + z; -1 at the mouth or off the river.
        public static int Downstream(int x, int z) =>
            WaterKind(x, z) == XCity.WaterKind.River ? _downstream[x * Size + z] : -1;

        // The original archipelago formula, kept exact so seed-less saves load unchanged.
        internal static float ClassicHeight(int x, int z)
        {
            float nx = (x + 0.5f) / Size;
            float nz = (z + 0.5f) / Size;
            float mainland = Island(nx, nz, 0.49f, 0.54f, 0.34f, 0.37f);
            float west = Island(nx, nz, 0.30f, 0.40f, 0.22f, 0.18f);
            float south = Island(nx, nz, 0.58f, 0.27f, 0.20f, 0.19f);
            float east = Island(nx, nz, 0.87f, 0.50f, 0.10f, 0.20f);
            float northwest = Island(nx, nz, 0.15f, 0.76f, 0.10f, 0.13f);
            float southeast = Island(nx, nz, 0.82f, 0.17f, 0.11f, 0.093f);
            float land = Math.Max(Math.Max(Math.Max(mainland, west), south), Math.Max(east, Math.Max(northwest, southeast)));
            float shape = 0.36f * (Noise(x, z, 51) - 0.5f) + 0.16f * (Noise(x + 27, z + 63, 15) - 0.5f);
            float outerWest = Island(nx, nz, 0.097f, 0.18f, 0.052f, 0.066f);
            float outerEast = Island(nx, nz, 0.89f, 0.81f, 0.057f, 0.076f);
            float offshore = Math.Max(outerWest, outerEast) + shape * 1.4f;
            return Math.Min(Math.Max(land + shape, offshore), EdgeLimit(nx, nz));
        }

        // Keeps a ring of sea around every map.
        internal static float EdgeLimit(float nx, float nz) =>
            (Math.Min(Math.Min(nx, 1f - nx), Math.Min(nz, 1f - nz)) - 0.022f) * 12f;

        public static float Vegetation(int x, int z) =>
            0.66f * Noise(x + 41, z + 17, 48) + 0.34f * Noise(x + 75, z + 12, 11);

        internal static float Island(float x, float z, float cx, float cz, float rx, float rz)
        {
            float dx = (x - cx) / rx;
            float dz = (z - cz) / rz;
            return 1f - dx * dx - dz * dz;
        }

        internal static float Noise(int x, int z, int span) => Noise(x, z, span, x / span, z / span);

        internal static float Noise(float x, float z, int span) =>
            Noise(x, z, span, (int)Math.Floor(x / span), (int)Math.Floor(z / span));

        private static float Noise(float x, float z, int span, int sx, int sz)
        {
            float tx = (x - sx * span) / (float)span;
            float tz = (z - sz * span) / (float)span;
            tx = tx * tx * (3f - 2f * tx);
            tz = tz * tz * (3f - 2f * tz);
            float a = Lerp(Hash(sx, sz), Hash(sx + 1, sz), tx);
            float b = Lerp(Hash(sx, sz + 1), Hash(sx + 1, sz + 1), tx);
            return Lerp(a, b, tz);
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;

        internal static float Hash(int x, int z)
        {
            unchecked
            {
                uint value = (uint)x * 0x8DA6B343u ^ (uint)z * 0xD8163841u;
                value ^= value >> 16;
                value *= 0x7FEB352Du;
                value ^= value >> 15;
                return (value & 65535u) / 65535f;
            }
        }
    }
}
