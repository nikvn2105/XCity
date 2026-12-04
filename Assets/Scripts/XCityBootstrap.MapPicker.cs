using UnityEngine;
using UnityEngine.UI;
using XCity.V2;

namespace XCity
{
    // Map choice inside the "new city" dialog: 6 map archetypes in 2 rows, seed with random button,
    // hillshaded terrain preview with start area marker, and quick buildable-land summary stats.
    public partial class XCityBootstrap
    {
        private const int PreviewSize = 128;
        private static readonly MapStyle[] PickerStyles =
        {
            MapStyle.RiverDelta, MapStyle.CoastalBay, MapStyle.HighlandValley,
            MapStyle.Continent, MapStyle.Islands, MapStyle.Classic
        };

        private MapStyle _newMapStyle = MapStyle.RiverDelta;
        private int _newMapSeed;
        private RawImage _mapPreview;
        private Texture2D _mapPreviewTexture;
        private Text _mapSeedText;
        private Text _mapStatsText;
        private readonly Button[] _mapStyleButtons = new Button[6];

        private MapSpec NewMapSpec => new MapSpec(_newMapStyle, _newMapSeed, wideBeaches: true);

        private void AddMapPicker(Transform dialog)
        {
            if (_newMapSeed == 0) _newMapSeed = Random.Range(1, 1000000);
            GameObject row = AddMenuGroup(dialog, "MapPicker", horizontal: true);
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            var rowSize = row.AddComponent<LayoutElement>();
            rowSize.minHeight = rowSize.preferredHeight = 204f;
            rowSize.flexibleHeight = 0f;

            var previewCol = new GameObject("PreviewColumn", typeof(RectTransform));
            previewCol.transform.SetParent(row.transform, false);
            var previewColSize = previewCol.AddComponent<LayoutElement>();
            previewColSize.minWidth = previewColSize.preferredWidth = 156f;
            AddMenuColumn(previewCol.transform, 0, 4);

            var frame = new GameObject("Preview", typeof(RectTransform));
            frame.transform.SetParent(previewCol.transform, false);
            var frameSize = frame.AddComponent<LayoutElement>();
            frameSize.minWidth = frameSize.preferredWidth = 156f;
            frameSize.minHeight = frameSize.preferredHeight = 156f;
            _mapPreview = frame.AddComponent<RawImage>();
            _mapPreview.raycastTarget = false;

            _mapStatsText = AddMenuLabel(previewCol.transform, "", UiTheme.TinySize - 1, 36f, UiTheme.TextSoft);
            _mapStatsText.alignment = TextAnchor.MiddleCenter;

            var controls = new GameObject("Controls", typeof(RectTransform));
            controls.transform.SetParent(row.transform, false);
            controls.AddComponent<LayoutElement>().flexibleWidth = 1f;
            AddMenuColumn(controls.transform, 0, 6);
            AddMenuLabel(controls.transform, UiText.MapLabel, UiTheme.SmallSize, 20f, UiTheme.TextMuted);

            GameObject stylesRow1 = AddMenuActionRow(controls.transform, "Styles1");
            GameObject stylesRow2 = AddMenuActionRow(controls.transform, "Styles2");
            for (int i = 0; i < PickerStyles.Length; i++)
            {
                MapStyle style = PickerStyles[i];
                Transform targetRow = i < 3 ? stylesRow1.transform : stylesRow2.transform;
                _mapStyleButtons[i] = AddMenuButton(targetRow, UiText.MapStyleName((int)style), UiIcon.Map, () =>
                {
                    _newMapStyle = style;
                    RefreshMapPicker();
                }, UiTheme.Button);
            }

            GameObject seedRow = AddMenuActionRow(controls.transform, "Seed");
            _mapSeedText = AddMenuLabel(seedRow.transform, "", UiTheme.SmallSize, UiTheme.MinTouch, UiTheme.TextSoft);
            AddMenuButton(seedRow.transform, UiText.RandomMap, UiIcon.Recycling, () =>
            {
                _newMapSeed = Random.Range(1, 1000000);
                RefreshMapPicker();
            }, UiTheme.Button);

            RefreshMapPicker();
        }

        private void RefreshMapPicker()
        {
            for (int i = 0; i < PickerStyles.Length; i++)
                StyleUiButton(_mapStyleButtons[i], PickerStyles[i] == _newMapStyle ? UiTheme.Selected : UiTheme.Button);
            _mapSeedText.text = _newMapStyle == MapStyle.Classic ? UiText.ClassicMapNote : UiText.MapSeed(_newMapSeed);

            MapSpec map = NewMapSpec;
            var terrain = ContinuousHeightmap.FromMapSpec(map);
            int stride = terrain.VertexResolution;
            int startX = (int)(terrain.StartPosition.X / terrain.VertexSpacing);
            int startZ = (int)(terrain.StartPosition.Z / terrain.VertexSpacing);
            if (_mapPreviewTexture == null)
                _mapPreviewTexture = new Texture2D(PreviewSize, PreviewSize, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            int scale = (stride - 1) / PreviewSize;
            var pixels = new Color32[PreviewSize * PreviewSize];
            var seaDeep = new Color32(20, 56, 82, 255);
            var seaShallow = new Color32(36, 94, 122, 255);
            var fresh = new Color32(69, 168, 208, 255);
            var sand = new Color32(194, 178, 134, 255);
            var low = new Color32(76, 136, 74, 255);
            var mid = new Color32(124, 164, 92, 255);
            var high = new Color32(158, 168, 128, 255);
            var mark = new Color32(245, 196, 81, 255);
            int half = MapGenerator.StartArea / 2;

            int landSamples = 0, flatSamples = 0;
            bool anyFresh = false;
            for (int px = 0; px < PreviewSize; px++)
            for (int pz = 0; pz < PreviewSize; pz++)
            {
                int x = px * scale, z = pz * scale;
                int index = x * stride + z;
                float h = terrain.Height(index);
                bool startEdge = (Mathf.Abs(x - startX) == half || Mathf.Abs(z - startZ) == half) &&
                    Mathf.Abs(x - startX) <= half && Mathf.Abs(z - startZ) <= half;
                bool hasFreshWater = false;
                for (int dx = 0; dx < scale && !hasFreshWater; dx++)
                for (int dz = 0; dz < scale && !hasFreshWater; dz++)
                    hasFreshWater = terrain.VertexWaterKind(index + dx * stride + dz) is WaterKind.River or WaterKind.Lake;
                if (hasFreshWater) anyFresh = true;

                if (startEdge)
                {
                    pixels[pz * PreviewSize + px] = mark;
                    continue;
                }
                if (hasFreshWater)
                {
                    pixels[pz * PreviewSize + px] = fresh;
                    continue;
                }
                if (h < 0f)
                {
                    float shallow = Mathf.Clamp01(1f + h * (map.CoastalProfiles ? .2f : 3.5f));
                    pixels[pz * PreviewSize + px] = Color32.Lerp(seaDeep, seaShallow, shallow);
                    continue;
                }

                landSamples++;
                if (terrain.SampleSlope(x * terrain.VertexSpacing, z * terrain.VertexSpacing) <= ZoneStripSystem.MaxSlope)
                    flatSamples++;

                // Subtle hillshade from NW sunlight using neighboring elevation samples.
                int xPrev = Mathf.Max(0, x - scale);
                int zPrev = Mathf.Max(0, z - scale);
                float slope = (h - terrain.Height(xPrev * stride + z)) +
                    (h - terrain.Height(x * stride + zPrev));
                float shade = Mathf.Clamp(1f + slope * 1.8f, 0.78f, 1.20f);

                Color32 baseCol = h >= 2 ? Color32.Lerp(mid, high, Mathf.InverseLerp(2, 6, h))
                    : Color32.Lerp(low, mid, Mathf.Clamp01(h * .5f));
                float beach = terrain.VertexSandCoverage(index) / 255f;
                baseCol = Color32.Lerp(baseCol, sand, beach);
                pixels[pz * PreviewSize + px] = new Color32(
                    (byte)Mathf.Clamp(baseCol.r * shade, 0f, 255f),
                    (byte)Mathf.Clamp(baseCol.g * shade, 0f, 255f),
                    (byte)Mathf.Clamp(baseCol.b * shade, 0f, 255f), 255);
            }

            int total = PreviewSize * PreviewSize;
            int landPct = landSamples * 100 / total;
            int flatPct = landSamples > 0 ? flatSamples * 100 / landSamples : 0;
            if (_mapStatsText != null)
                _mapStatsText.text = UiText.MapPreviewStats(landPct, flatPct, anyFresh);

            _mapPreviewTexture.SetPixels32(pixels);
            _mapPreviewTexture.Apply(false);
            _mapPreview.texture = _mapPreviewTexture;
        }
    }
}
