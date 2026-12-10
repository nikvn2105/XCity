using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace XCity.V2
{
    internal enum TerrainClimate : byte { Legacy, Tropical, Temperate, Dry, Cold }

    [Serializable]
    internal sealed class RealTerrainManifest
    {
        public int version, sizeM, samples;
        public RealTerrainEntry[] tiles;
    }

    [Serializable]
    internal sealed class RealTerrainEntry
    {
        public string id, style, climate, sha256;
        public int bytes;
        public int[] starterSample;
    }

    internal sealed class RealTerrainCatalog
    {
        internal const int Revision = 2;
        internal const int TileSize = 8000, Samples = 267;
        private const int Plane = Samples * Samples, HeaderSize = 10;
        private const float SampleSpacing = TileSize / (float)Samples;
        private const float WorldSize = MapGenerator.Size * 4f;
        private readonly RealTerrainEntry[][] _entries = new RealTerrainEntry[6][];
        private readonly Func<string, byte[]> _load;
        internal static RealTerrainCatalog Installed { get; set; }

        internal RealTerrainCatalog(RealTerrainManifest manifest, Func<string, byte[]> load)
        {
            _load = load ?? throw new ArgumentNullException(nameof(load));
            if (manifest == null || manifest.version != 1 || manifest.sizeM != TileSize ||
                manifest.samples != Samples || manifest.tiles == null)
                throw new ArgumentException("Unknown real terrain catalog format.");
            var ids = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            var groups = new System.Collections.Generic.List<RealTerrainEntry>[6];
            for (int i = 1; i < groups.Length; i++) groups[i] = new System.Collections.Generic.List<RealTerrainEntry>();
            foreach (var entry in manifest.tiles)
            {
                if (entry == null || string.IsNullOrEmpty(entry.id) || !ids.Add(entry.id) ||
                    !Enum.TryParse(entry.style, false, out MapStyle style) || style.ToString() != entry.style ||
                    (uint)style == 0 || (uint)style >= groups.Length || entry.bytes <= 0 ||
                    entry.starterSample == null || entry.starterSample.Length != 2 ||
                    (uint)entry.starterSample[0] >= Samples || (uint)entry.starterSample[1] >= Samples ||
                    entry.sha256 == null || entry.sha256.Length != 64)
                    throw new ArgumentException("Invalid real terrain catalog entry.");
                groups[(int)style].Add(entry);
            }
            for (int i = 1; i < groups.Length; i++)
            {
                if (groups[i].Count == 0) throw new ArgumentException("Missing map style in real terrain catalog.");
                _entries[i] = groups[i].ToArray();
            }
        }

        internal Placement Select(MapSpec spec)
        {
            if ((uint)spec.Style == 0 || (uint)spec.Style >= _entries.Length)
                throw new ArgumentOutOfRangeException(nameof(spec));
            var entries = _entries[(int)spec.Style];
            uint random = Mix(unchecked((uint)spec.Seed) ^ ((uint)spec.Style * 0x9e3779b9u));
            int first = (int)(random % (uint)entries.Length);
            int rotation = (int)(Next(ref random) & 3);
            bool mirror = (Next(ref random) & 1) != 0;
            float offsetX = (Next(ref random) >> 8) / 16777216f;
            float offsetZ = (Next(ref random) >> 8) / 16777216f;

            for (int attempt = 0; attempt < entries.Length; attempt++)
            {
                var entry = entries[(first + attempt) % entries.Length];
                var tile = ReadTile(entry);
                if (!FindStarter(tile, entry.starterSample[0], entry.starterSample[1], out var original)) continue;
                var anchor = Rotate(new Vec2(mirror ? TileSize - original.X : original.X, original.Z), rotation);
                var crop = new Vec2(CropOrigin(anchor.X, offsetX), CropOrigin(anchor.Z, offsetZ));
                var start = anchor - crop;
                start = new Vec2(MathF.Round(start.X / 4) * 4, MathF.Round(start.Z / 4) * 4);
                var climate = entry.climate switch
                {
                    "Tropical" => TerrainClimate.Tropical,
                    "Temperate" => TerrainClimate.Temperate,
                    "Dry" => TerrainClimate.Dry,
                    "Cold" => TerrainClimate.Cold,
                    _ => TerrainClimate.Legacy
                };
                return new Placement(tile, crop, start, rotation, mirror, spec.Seed, climate, entry.id);
            }
            throw new InvalidOperationException("No valid starter area in terrain catalog.");
        }

        private static float CropOrigin(float anchor, float fraction)
        {
            // Leave room for the starter square and the nearby shore in every rotated crop.
            const float margin = 400;
            float min = Math.Max(0, anchor - WorldSize + margin);
            float max = Math.Min(TileSize - WorldSize, anchor - margin);
            return min + (max - min) * fraction;
        }

        private byte[] ReadTile(RealTerrainEntry entry)
        {
            byte[] bytes = _load(entry.id);
            if (bytes == null || bytes.Length != entry.bytes) throw new InvalidDataException("Missing or truncated terrain tile.");
            using (var sha = SHA256.Create())
            {
                string checksum = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
                if (!string.Equals(checksum, entry.sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Terrain tile checksum changed.");
            }
            using var input = new MemoryStream(bytes, writable: false);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            var tile = new byte[HeaderSize + Plane * 4];
            for (int filled = 0; filled < tile.Length;)
            {
                int count = gzip.Read(tile, filled, tile.Length - filled);
                if (count == 0) throw new InvalidDataException("Truncated terrain payload.");
                filled += count;
            }
            if (gzip.ReadByte() != -1 || tile[0] != 'X' || tile[1] != 'C' || tile[2] != 'T' ||
                tile[3] != 'M' || ReadInt16(tile, 4) != 1 || ReadInt16(tile, 6) != Samples ||
                ReadInt16(tile, 8) != TileSize)
                throw new InvalidDataException("Unknown terrain tile format.");
            return tile;
        }

        private static short ReadInt16(byte[] tile, int offset) => unchecked((short)(tile[offset] | tile[offset + 1] << 8));
        private static short Height(byte[] tile, int index) => ReadInt16(tile, HeaderSize + index * 2);

        private static bool FindStarter(byte[] tile, int preferredX, int preferredRow, out Vec2 start)
        {
            // Inspect a slightly larger square than the 160 m lot so snapping to a
            // 4 m vertex and the resampling filter cannot pull water into its edge.
            for (int radius = 0; radius <= 32; radius++)
                for (int row = preferredRow - radius; row <= preferredRow + radius; row++)
                    for (int x = preferredX - radius; x <= preferredX + radius; x++)
                    {
                        if (Math.Max(Math.Abs(x - preferredX), Math.Abs(row - preferredRow)) != radius ||
                            !StarterFits(tile, x, row)) continue;
                        start = new Vec2((x + .5f) * SampleSpacing, TileSize - (row + .5f) * SampleSpacing);
                        return true;
                    }
            start = default;
            return false;
        }

        private static bool StarterFits(byte[] tile, int x, int row)
        {
            const int coastReach = 9, coastInset = 14;
            if (x < coastInset || row < coastInset || x >= Samples - coastInset || row >= Samples - coastInset)
                return false;
            const float maxSlope = .30f;
            float maxGradeSq = maxSlope * maxSlope * SampleSpacing * SampleSpacing * 100f;
            for (int i = row - 4; i <= row + 4; i++)
                for (int j = x - 4; j <= x + 4; j++)
                {
                    int index = i * Samples + j;
                    int a = Height(tile, index), b = Height(tile, index + 1);
                    int c = Height(tile, index + Samples), d = Height(tile, index + Samples + 1);
                    if (a <= 0 || b <= 0 || c <= 0 || d <= 0 ||
                        tile[HeaderSize + 3 * Plane + index] == 70) return false;
                    int dx = Math.Max(Math.Abs(b - a), Math.Abs(d - c));
                    int dz = Math.Max(Math.Abs(c - a), Math.Abs(d - b));
                    if (dx * dx + dz * dz > maxGradeSq) return false;
                }

            for (int dz = -coastReach; dz <= coastReach; dz++)
                for (int dx = -coastReach; dx <= coastReach; dx++)
                    if (dx * dx + dz * dz <= coastReach * coastReach &&
                        Height(tile, (row + dz) * Samples + x + dx) < 0)
                        return true;
            return false;
        }

        private static Vec2 Rotate(Vec2 p, int turns) => turns switch
        {
            1 => new Vec2(TileSize - p.Z, p.X),
            2 => new Vec2(TileSize - p.X, TileSize - p.Z),
            3 => new Vec2(p.Z, TileSize - p.X),
            _ => p
        };

        private static uint Next(ref uint state) => state = Mix(unchecked(state + 0x9e3779b9u));

        private static uint Mix(uint value)
        {
            unchecked
            {
                value = (value ^ (value >> 16)) * 0x7feb352du;
                value = (value ^ (value >> 15)) * 0x846ca68bu;
                return value ^ (value >> 16);
            }
        }

        internal readonly struct Placement
        {
            private readonly byte[] _tile;
            private readonly Vec2 _crop;
            private readonly int _rotation, _seed;
            private readonly bool _mirror;
            internal readonly Vec2 Start;
            internal readonly TerrainClimate Climate;
            internal readonly string TileId;

            internal Placement(byte[] tile, Vec2 crop, Vec2 start, int rotation, bool mirror, int seed,
                TerrainClimate climate, string tileId = null) =>
                (_tile, _crop, Start, _rotation, _mirror, _seed, Climate, TileId) =
                    (tile, crop, start, rotation, mirror, seed, climate, tileId);

            internal float Sample(int x, int z, out WaterKind kind) =>
                Sample(new Vec2(x * 4f, z * 4f), out kind, out _);

            private Vec2 SourceGrid(Vec2 world, out bool inSource)
            {
                var source = Rotate(world + _crop, (4 - _rotation) & 3);
                inSource = source.X >= 0 && source.Z >= 0 && source.X <= TileSize && source.Z <= TileSize;
                return new Vec2(
                    Math.Clamp((_mirror ? TileSize - source.X : source.X) / SampleSpacing - .5f, 0, Samples - 1),
                    Math.Clamp((TileSize - source.Z) / SampleSpacing - .5f, 0, Samples - 1));
            }

            // WorldCover is categorical. Blend vegetation/snow weights rather than category codes.
            internal void SurfaceCover(Vec2 world, out float vegetation, out float snow)
            {
                var grid = SourceGrid(world, out _);
                int x = Math.Min((int)grid.X, Samples - 2), z = Math.Min((int)grid.Z, Samples - 2);
                int i = HeaderSize + 3 * Plane + z * Samples + x;
                byte a = _tile[i], b = _tile[i + 1], c = _tile[i + Samples], d = _tile[i + Samples + 1];
                float u = grid.X - x, v = grid.Z - z;
                float near = Vegetation(a) * (1 - u) + Vegetation(b) * u;
                float far = Vegetation(c) * (1 - u) + Vegetation(d) * u;
                vegetation = near * (1 - v) + far * v;
                snow = (a == 70 ? (1 - u) * (1 - v) : 0) + (b == 70 ? u * (1 - v) : 0) +
                    (c == 70 ? (1 - u) * v : 0) + (d == 70 ? u * v : 0);
            }

            internal byte LandCover(Vec2 world)
            {
                var grid = SourceGrid(world, out _);
                return _tile[HeaderSize + 3 * Plane + (int)MathF.Round(grid.Z) * Samples + (int)MathF.Round(grid.X)];
            }

            private static float Vegetation(byte cover) => cover switch
            {
                10 or 95 => 1f,     // Tree cover, mangroves
                20 or 90 => .65f,  // Shrubland, herbaceous wetland
                30 or 40 => .5f,   // Grassland, cropland
                100 => .25f,       // Moss and lichen
                _ => 0
            };

            internal float Sample(Vec2 world, out WaterKind kind, out bool inSource)
            {
                var grid = SourceGrid(world, out inSource);
                float sampleX = grid.X, sampleRow = grid.Z;
                int col = Math.Min((int)sampleX, Samples - 2), row = Math.Min((int)sampleRow, Samples - 2);
                int i = row * Samples + col;
                float u = sampleX - col, v = sampleRow - row;
                int a = Height(_tile, i), b = Height(_tile, i + 1);
                int c = Height(_tile, i + Samples), d = Height(_tile, i + Samples + 1);
                float near = a + (b - a) * u, far = c + (d - c) * u;
                float height = (near + (far - near) * v) * .1f;
                kind = WaterKind.Land;
                if (height <= 0)
                {
                    // Classify by nearest submerged corner. An interpolated shore
                    // can lie on the dry side of the nearest coarse sample.
                    float best = float.PositiveInfinity;
                    Consider(a, i, u * u + v * v, ref best, ref kind);
                    Consider(b, i + 1, (1 - u) * (1 - u) + v * v, ref best, ref kind);
                    Consider(c, i + Samples, u * u + (1 - v) * (1 - v), ref best, ref kind);
                    Consider(d, i + Samples + 1, (1 - u) * (1 - u) + (1 - v) * (1 - v), ref best, ref kind);
                }
                else if (Math.Min(Math.Min(a, b), Math.Min(c, d)) > 0 &&
                    Math.Abs(world.X - Start.X) + Math.Abs(world.Z - Start.Z) > 190f &&
                    (Math.Abs(far - near) > 40f || Math.Abs(b - a + (d - c - b + a) * v) > 40f))
                {
                    int x = (int)MathF.Floor(world.X / 4), z = (int)MathF.Floor(world.Z / 4);
                    uint noise = Mix(unchecked((uint)_seed ^ ((uint)x * 0x85ebca6bu) ^ ((uint)z * 0xc2b2ae35u)));
                    height = Math.Max(.01f, height + ((noise >> 16) / 65535f - .5f) * .32f);
                }
                return height;
            }

            private void Consider(int elevation, int index, float distance, ref float best, ref WaterKind kind)
            {
                if (elevation >= 0 || distance >= best) return;
                best = distance;
                kind = (WaterKind)_tile[HeaderSize + Plane * 2 + index];
            }
        }
    }
}
