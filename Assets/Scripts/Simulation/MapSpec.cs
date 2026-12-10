using System;

namespace XCity
{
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
        public readonly int GeneratorVersion;

        public MapSpec(MapStyle style, int seed, bool coastalProfiles = false, bool wideBeaches = false,
            int generatorVersion = 0)
        {
            Style = style;
            Seed = style == MapStyle.Classic ? 0 : seed;
            CoastalProfiles = style != MapStyle.Classic && (coastalProfiles || wideBeaches);
            WideBeaches = wideBeaches;
            GeneratorVersion = style == MapStyle.Classic ? 0 : generatorVersion;
        }

        public static MapSpec Classic => new MapSpec(MapStyle.Classic, 0);
        public bool Equals(MapSpec other) => Style == other.Style && Seed == other.Seed &&
            CoastalProfiles == other.CoastalProfiles && WideBeaches == other.WideBeaches && GeneratorVersion == other.GeneratorVersion;
        public override bool Equals(object obj) => obj is MapSpec other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Style, Seed, CoastalProfiles, WideBeaches, GeneratorVersion);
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
}
