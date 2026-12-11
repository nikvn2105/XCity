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
}
