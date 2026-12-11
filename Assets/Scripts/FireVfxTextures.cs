using UnityEngine;

namespace XCity
{
    internal static class FireVfxTextures
    {
        internal const int FlameTiles = 4;
        private const int TileSize = 64;
        private static Texture2D _flames, _puff;

        internal static Texture2D Flames => _flames != null ? _flames : (_flames = CreateFlames());
        internal static Texture2D Puff => _puff != null ? _puff : (_puff = CreatePuff());

        // Keep a copy while worlds are replaced, then let Unity reclaim the sprites on shutdown.
        private static Texture2D CreateFlames()
        {
            const int size = TileSize * FlameTiles;
            var pixels = new Color32[size * size];
            for (int frame = 0; frame < FlameTiles * FlameTiles; frame++)
            {
                int left = frame % FlameTiles * TileSize;
                int bottom = (FlameTiles - 1 - frame / FlameTiles) * TileSize;
                float phase = frame * (Mathf.PI * 2f / (FlameTiles * FlameTiles));
                for (int y = 1; y < TileSize - 1; y++)
                {
                    float v = y / (TileSize - 1f);
                    float envelope = Mathf.SmoothStep(0f, 1f, v / .15f) *
                        (1f - Mathf.SmoothStep(0f, 1f, (v - .55f) / .43f));
                    for (int x = 1; x < TileSize - 1; x++)
                    {
                        float u = x / (TileSize - 1f) * 2f - 1f;
                        float sway = (.23f * Mathf.Sin(v * 9f - phase) + .11f * Mathf.Sin(v * 19f + phase)) * v;
                        float noise = Mathf.PerlinNoise(u * 2.5f + 8f + Mathf.Cos(phase) * .6f,
                            v * 4.5f + 5f + Mathf.Sin(phase) * .6f);
                        float width = (.65f - .37f * v) * (noise + .48f);
                        float tongue = Mathf.Clamp01(1f - Mathf.Abs(u - sway) / width);
                        float lobe = Mathf.Clamp01(1f - Mathf.Abs(u + .27f + .08f * Mathf.Sin(phase)) / .32f)
                            * Mathf.Clamp01(1f - v * 1.65f);
                        float flame = Mathf.Max(tongue, lobe * .65f);
                        byte heat = (byte)Mathf.Lerp(155f, 255f, flame);
                        byte alpha = (byte)(255f * Mathf.SmoothStep(0f, 1f, flame) * envelope);
                        pixels[(bottom + y) * size + left + x] = new Color32(heat, heat, heat, alpha);
                    }
                }
            }
            return Upload("Procedural flame sheet", size, pixels);
        }

        private static Texture2D CreatePuff()
        {
            var pixels = new Color32[TileSize * TileSize];
            for (int y = 1; y < TileSize - 1; y++)
            for (int x = 1; x < TileSize - 1; x++)
            {
                float u = x / (TileSize - 1f);
                float v = y / (TileSize - 1f);
                float radius = new Vector2(2f * u - 1f, 2f * v - 1f).magnitude;
                float noise = .7f * Mathf.PerlinNoise(u * 4.3f + 3f, v * 4.3f + 7f) +
                    .3f * Mathf.PerlinNoise(u * 11f + 13f, v * 11f + 2f);
                float density = Mathf.Clamp01(1.27f - radius * 1.5f + (noise - .5f) * .74f);
                float edge = Mathf.Clamp01((1f - radius) * 5.5f);
                pixels[y * TileSize + x] = new Color32(255, 255, 255, (byte)(255f * density * edge));
            }
            return Upload("Procedural fire plume", TileSize, pixels);
        }

        private static Texture2D Upload(string name, int size, Color32[] pixels)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
