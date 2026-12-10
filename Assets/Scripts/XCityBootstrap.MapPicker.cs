using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;

namespace XCity
{
    // Map choice inside the "new city" dialog: 6 map archetypes in 2 rows, seed with random button,
    // hillshaded terrain preview with start area marker, and quick buildable-land summary stats.
    public partial class XCityBootstrap
    {
        private const int PreviewSize = 256;
        private static readonly MapStyle[] PickerStyles =
        {
            MapStyle.RiverDelta, MapStyle.CoastalBay, MapStyle.HighlandValley,
            MapStyle.Continent, MapStyle.Islands, MapStyle.Classic
        };

        private MapStyle _newMapStyle = MapStyle.RiverDelta;
        private int _newMapSeed;
        private VisualElement _mapPreview;
        private Texture2D _mapPreviewTexture;
        private Label _mapSeedText;
        private Label _mapStatsText;
        private Button _mapRandomButton, _mapCreditsButton;
        private MapSpec? _renderedPreviewMap;
        private string _renderedPreviewStats;
        private readonly Color32[] _mapPreviewPixels = new Color32[PreviewSize * PreviewSize];
        private readonly Button[] _mapStyleButtons = new Button[6];

        private MapSpec NewMapSpec => new MapSpec(_newMapStyle, _newMapSeed,
            wideBeaches: RealTerrainCatalog.Installed == null || _newMapStyle == MapStyle.Classic,
            generatorVersion: RealTerrainCatalog.Installed == null ? 0 : RealTerrainCatalog.Revision);

        private static void InstallRealTerrainCatalog()
        {
            try
            {
                var manifest = Resources.Load<TextAsset>("Terrain/catalog");
                RealTerrainCatalog.Installed = new RealTerrainCatalog(
                    manifest == null ? null : JsonUtility.FromJson<RealTerrainManifest>(manifest.text),
                    id => Resources.Load<TextAsset>("Terrain/" + id)?.bytes);
            }
            catch (System.ArgumentException exception)
            {
                RealTerrainCatalog.Installed = null;
                Debug.LogError(exception.Message);
            }
        }

        // The preview column goes into row; the map choices and seed into options.
        private VisualElement AddMapPicker(VisualElement row, VisualElement options)
        {
            if (_newMapSeed == 0) _newMapSeed = Random.Range(1, 1000000);
            VisualElement column = Box("x-new-city__preview");
            row.Add(column);
            _mapPreview = Box("x-map-preview");
            column.Add(_mapPreview);
            _mapStatsText = AddText(column, "", XUi.Secondary, "x-map-preview__stats");
            _mapCreditsButton = XUi.Button(UiText.MapTerrainCredits, ShowMapTerrainCredits, ButtonKind.Secondary);
            _mapCreditsButton.AddToClassList("x-map-preview__credits");
            column.Add(_mapCreditsButton);

            options.Add(XUi.Text(UiText.MapLabel, XUi.Caption));
            VisualElement choices = null;
            for (int i = 0; i < PickerStyles.Length; i++)
            {
                if (i % 3 == 0) options.Add(choices = Box("x-menu-choices"));
                MapStyle style = PickerStyles[i];
                _mapStyleButtons[i] = XUi.Button(UiText.MapStyleName((int)style), () =>
                {
                    _newMapStyle = style;
                    RefreshMapPicker();
                }, ButtonKind.Secondary);
                _mapStyleButtons[i].AddToClassList("x-menu-choice");
                choices.Add(_mapStyleButtons[i]);
            }

            VisualElement seed = Box("x-new-city__seed");
            options.Add(seed);
            _mapSeedText = AddText(seed, "", XUi.Secondary, "x-new-city__seed-text");
            _mapRandomButton = IconTextButton(UiIcon.Shuffle, UiText.RandomMap, () =>
            {
                int next = Random.Range(1, 1000000);
                _newMapSeed = next != _newMapSeed ? next : next % 999999 + 1;
                RefreshMapPicker();
            }, ButtonKind.Secondary);
            seed.Add(_mapRandomButton);

            RefreshMapPicker();
            return seed;
        }

        private void ShowMapTerrainCredits()
        {
            var panel = MenuModal(out var scrim, UiText.MapTerrainCreditsTitle, large: true);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexShrink = 1;
            scroll.style.minHeight = 0;
            var notice = XUi.Text(UiText.MapTerrainCreditsBody, XUi.Secondary);
            notice.style.whiteSpace = WhiteSpace.Normal;
            scroll.Add(notice);
            panel.Add(scroll);
            var picker = _menuDialogPanel;
            picker.RegisterCallback<DetachFromPanelEvent>(CloseWithPicker);
            DialogActions(panel).Add(XUi.Button(UiText.Close, CloseCredits, ButtonKind.Secondary));

            void CloseWithPicker(DetachFromPanelEvent _) => CloseCredits();
            void CloseCredits()
            {
                picker.UnregisterCallback<DetachFromPanelEvent>(CloseWithPicker);
                scrim.RemoveFromHierarchy();
            }
        }

        private void RefreshMapPicker()
        {
            for (int i = 0; i < PickerStyles.Length; i++)
                _mapStyleButtons[i].EnableInClassList("x-menu-choice--selected", PickerStyles[i] == _newMapStyle);
            _mapSeedText.text = _newMapStyle == MapStyle.Classic ? UiText.ClassicMapNote : UiText.MapSeed(_newMapSeed);

            _mapRandomButton.SetEnabled(_newMapStyle != MapStyle.Classic);
            MapSpec map = NewMapSpec;
            _mapCreditsButton.style.display = map.GeneratorVersion == RealTerrainCatalog.Revision
                ? DisplayStyle.Flex : DisplayStyle.None;
            if (_renderedPreviewMap == map && _mapPreviewTexture != null)
            {
                _mapPreview.style.backgroundImage = new StyleBackground(_mapPreviewTexture);
                _mapStatsText.text = _renderedPreviewStats;
                return;
            }
            var terrain = ContinuousHeightmap.FromMapSpec(map);
            int stride = terrain.VertexResolution;
            float startX = terrain.StartPosition.X / terrain.VertexSpacing;
            float startZ = terrain.StartPosition.Z / terrain.VertexSpacing;
            if (_mapPreviewTexture == null)
                _mapPreviewTexture = new Texture2D(PreviewSize, PreviewSize, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float scale = (stride - 1f) / PreviewSize;
            var seaDeep = new Color32(20, 56, 82, 255);
            var seaShallow = new Color32(47, 126, 141, 255);
            var fresh = new Color32(65, 155, 171, 255);
            var fertile = new Color32(158, 143, 89, 255);
            var mark = new Color32(245, 196, 81, 255);
            float half = MapGenerator.StartArea * .5f;
            int startLeft = Mathf.Clamp(Mathf.FloorToInt((startX - half) / scale), 0, PreviewSize - 1);
            int startRight = Mathf.Clamp(Mathf.FloorToInt((startX + half) / scale), 0, PreviewSize - 1);
            int startBottom = Mathf.Clamp(Mathf.FloorToInt((startZ - half) / scale), 0, PreviewSize - 1);
            int startTop = Mathf.Clamp(Mathf.FloorToInt((startZ + half) / scale), 0, PreviewSize - 1);

            int landSamples = 0, flatSamples = 0, farmSamples = 0, windySamples = 0;
            bool hasRiver = false, hasSea = false;
            for (int px = 0; px < PreviewSize; px++)
            for (int pz = 0; pz < PreviewSize; pz++)
            {
                int x = Mathf.FloorToInt((px + .5f) * scale), z = Mathf.FloorToInt((pz + .5f) * scale);
                int index = x * stride + z;
                float h = terrain.Height(index);
                float worldX = x * terrain.VertexSpacing, worldZ = z * terrain.VertexSpacing;
                float waterDepth = terrain.SampleWaterElevation(worldX, worldZ) - h;
                bool startEdge = ((px == startLeft || px == startRight) && pz >= startBottom && pz <= startTop) ||
                    ((pz == startBottom || pz == startTop) && px >= startLeft && px <= startRight);
                float grade = 0;
                float farmland = 0;
                if (waterDepth <= 0f)
                {
                    landSamples++;
                    grade = terrain.SampleSlope(worldX, worldZ);
                    farmland = terrain.FarmlandSuitability(index, h, grade);
                    if (grade <= ZoneStripSystem.MaxSlope) flatSamples++;
                    if (farmland >= .48f) farmSamples++;
                    if (h > 19f) windySamples++;
                }
                else if (waterDepth >= HarborDockV2.NavigationDepth)
                {
                    var kind = terrain.VertexWaterKind(index);
                    hasRiver |= kind == WaterKind.River;
                    hasSea |= kind == WaterKind.Sea;
                }

                if (startEdge)
                {
                    _mapPreviewPixels[pz * PreviewSize + px] = mark;
                    continue;
                }
                if (waterDepth > 0f)
                {
                    float shallow = Mathf.Clamp01(1f - waterDepth / 6f);
                    bool river = terrain.VertexWaterKind(index) == WaterKind.River;
                    _mapPreviewPixels[pz * PreviewSize + px] = Color32.Lerp(seaDeep, river ? fresh : seaShallow,
                        river ? .55f + shallow * .45f : shallow);
                    continue;
                }

                // Subtle hillshade from NW sunlight using neighboring elevation samples.
                int xPrev = Mathf.Max(0, x - 1);
                int zPrev = Mathf.Max(0, z - 1);
                float slope = (h - terrain.Height(xPrev * stride + z)) +
                    (h - terrain.Height(x * stride + zPrev));
                float shade = Mathf.Clamp(1f + slope * 1.8f, 0.78f, 1.20f);

                Color32 baseCol = TerrainChunkRendererV2.SampleGroundColor(terrain, index, h, grade);
                if (terrain.Climate == TerrainClimate.Legacy) baseCol = Color32.Lerp(baseCol, fertile, farmland * .46f);
                _mapPreviewPixels[pz * PreviewSize + px] = new Color32(
                    (byte)Mathf.Clamp(baseCol.r * shade, 0f, 255f),
                    (byte)Mathf.Clamp(baseCol.g * shade, 0f, 255f),
                    (byte)Mathf.Clamp(baseCol.b * shade, 0f, 255f), 255);
            }

            int total = PreviewSize * PreviewSize;
            int windShare = landSamples > 0 ? windySamples * 100 / landSamples : 0;
            _renderedPreviewStats = UiText.MapDimensions(terrain.WorldSize) + "\n" + UiText.MapPreviewStats(flatSamples * 100 / total, farmSamples * 100 / total,
                windShare, hasRiver, hasSea);
            _renderedPreviewMap = map;
            _mapStatsText.text = _renderedPreviewStats;
            _mapPreviewTexture.SetPixels32(_mapPreviewPixels);
            _mapPreviewTexture.Apply(false);
            _mapPreview.style.backgroundImage = new StyleBackground(_mapPreviewTexture);
            _mapPreview.MarkDirtyRepaint();
        }
    }
}
