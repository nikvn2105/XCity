using System;

namespace XCity
{
    internal static partial class MapGenerator
    {
        internal const float TerraceStep = 2f;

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
            float a = InterpolateNoise(Hash(sx, sz), Hash(sx + 1, sz), tx);
            float b = InterpolateNoise(Hash(sx, sz + 1), Hash(sx + 1, sz + 1), tx);
            return InterpolateNoise(a, b, tz);
        }

        private static float InterpolateNoise(float a, float b, float t) => a + (b - a) * t;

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
