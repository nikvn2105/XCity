using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const int MapResolution = 192;
        private GameObject _worldMapPanel;
        private Texture2D _worldMapTexture;
        private Color32[] _worldMapTerrain;
        private Color32[] _worldMapPixels;
        private V2.RegionalMapPixel[] _regionalMapV2;
        private readonly System.Collections.Generic.List<V2.EntityId> _regionalMapScratch = new System.Collections.Generic.List<V2.EntityId>();
        private Text _worldMapTitle;
        private float WorldMapSpan => _worldV2 != null ? _worldV2.City.Buildings.Terrain.WorldSize : GridSize * CellSize;

        private void SetupWorldMap()
        {
            var frame = CreatePanel(_safeAreaRoot, "WorldMap", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, UiTheme.Panel);
            _worldMapPanel = frame;
            var body = CreatePanel(frame.transform, "MapPanel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-235, -244), new Vector2(235, 244), UiTheme.PanelSolid);

            Button close = BuildButton(body.transform, "CloseWorldMap", Vector2.one, Vector2.one,
                new Vector2(-88, -UiTheme.MinTouch - 8), new Vector2(-12, -8));
            BuildLabel(close.transform, UiText.Close, UiTheme.SmallSize, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero);
            close.onClick.AddListener(() => frame.SetActive(false));

            var title = new GameObject("MapTitle", typeof(RectTransform));
            title.transform.SetParent(body.transform, false);
            var titleRect = (RectTransform)title.transform;
            titleRect.anchorMin = new Vector2(0, 1);
            titleRect.anchorMax = Vector2.one;
            titleRect.offsetMin = new Vector2(18, -48);
            titleRect.offsetMax = new Vector2(-100, -10);
            Text label = title.AddComponent<Text>();
            label.font = UiTheme.Font;
            label.fontSize = UiTheme.BodySize;
            label.color = UiTheme.Text;
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;
            label.text = UiText.WorldMapTitle(GridSize);
            _worldMapTitle = label;

            var picture = new GameObject("WorldMapImage", typeof(RectTransform));
            picture.transform.SetParent(body.transform, false);
            var rect = (RectTransform)picture.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(-208, -219);
            rect.offsetMax = new Vector2(208, 197);
            var image = picture.AddComponent<RawImage>();
            _worldMapTexture = new Texture2D(MapResolution, MapResolution, TextureFormat.RGBA32, false)
            {
                name = "XCity terrain map",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            image.texture = _worldMapTexture;
            var trigger = picture.AddComponent<EventTrigger>();
            var select = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
            select.callback.AddListener(eventData =>
            {
                if (!(eventData is PointerEventData pointer) ||
                    !RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, pointer.position, null, out Vector2 position))
                    return;
                float u = Mathf.InverseLerp(rect.rect.xMin, rect.rect.xMax, position.x);
                float v = Mathf.InverseLerp(rect.rect.yMin, rect.rect.yMax, position.y);
                float span = WorldMapSpan;
                float y = _worldV2 != null ? _worldV2.City.Buildings.Terrain.SampleHeight(u * span, v * span) :
                    WorldTerrain.SurfaceY(u * span, v * span, CellSize);
                _camTarget = new Vector3(u * span, y, v * span);
                UpdateCameraTransform();
                frame.SetActive(false);
            });
            trigger.triggers.Add(select);
            frame.SetActive(false);
        }

        private void OpenWorldMap()
        {
            CancelGesture();
            CloseBuildPicker();
            RefreshWorldMap();
            _worldMapPanel.transform.SetAsLastSibling();
            _worldMapPanel.SetActive(true);
        }

        private void RefreshWorldMap()
        {
            if (_worldV2 != null)
            {
                RefreshRegionalMapV2();
                return;
            }
            if (_worldMapTerrain == null)
            {
                _worldMapTerrain = new Color32[MapResolution * MapResolution];
                _worldMapPixels = new Color32[_worldMapTerrain.Length];
                var fresh = new Color32(89, 169, 199, 255);
                var water = new Color32(59, 103, 129, 255);
                var sand = new Color32(167, 153, 104, 255);
                var grass = new Color32(121, 157, 107, 255);
                var trees = new Color32(67, 113, 84, 255);
                for (int py = 0; py < MapResolution; py++)
                {
                    int z = py * GridSize / MapResolution;
                    for (int px = 0; px < MapResolution; px++)
                    {
                        int x = px * GridSize / MapResolution;
                        float level = WorldTerrain.LandHeight(x, z);
                        float beach = WorldTerrain.Current.WideBeaches ? WorldTerrain.SandCoverage(x, z) / 255f :
                            level < 0.075f ? 1f : 0f;
                        var ground = Color32.Lerp(grass, trees, WorldTerrain.Vegetation(x, z));
                        _worldMapTerrain[py * MapResolution + px] = level < 0f ? water : Color32.Lerp(ground, sand, beach);
                    }
                }
                if (WorldTerrain.Current.Style != MapStyle.Classic)
                {
                    // Sample every fresh-water cell so narrow rivers remain visible when downscaled.
                    for (int x = 0; x < GridSize; x++)
                    for (int z = 0; z < GridSize; z++)
                    {
                        if (!WorldTerrain.IsFreshWater(x, z)) continue;
                        int px = x * MapResolution / GridSize, py = z * MapResolution / GridSize;
                        _worldMapTerrain[py * MapResolution + px] = fresh;
                    }
                }
            }

            System.Array.Copy(_worldMapTerrain, _worldMapPixels, _worldMapTerrain.Length);
            var road = new Color32(96, 100, 98, 255);
            var build = new Color32(238, 193, 115, 255);
            foreach (int index in _city.OccupiedIndices)
            {
                int x = index / GridSize;
                int z = index % GridSize;
                int px = x * MapResolution / GridSize;
                int py = z * MapResolution / GridSize;
                int pixel = py * MapResolution + px;
                if (_city.GetCell(x, z).Type != CellType.Road) _worldMapPixels[pixel] = build;
                else if (!_worldMapPixels[pixel].Equals(build)) _worldMapPixels[pixel] = road;
            }
            var elevatedRoad = new Color32(130, 138, 144, 255);
            foreach (var deck in _city.ElevatedHighways.Values)
            foreach (int tile in deck.Geometry.Tiles.Keys)
            {
                int px = (tile / GridSize) * MapResolution / GridSize;
                int py = (tile % GridSize) * MapResolution / GridSize;
                int pixel = py * MapResolution + px;
                if (!_worldMapPixels[pixel].Equals(build)) _worldMapPixels[pixel] = elevatedRoad;
            }

            var gateColor = new Color32(93, 240, 205, 255);
            foreach (int key in _city.MapGates.Keys)
            {
                int x = key / GridSize * MapResolution / GridSize;
                int z = key % GridSize * MapResolution / GridSize;
                for (int dz = -2; dz <= 2; dz++)
                for (int dx = -2; dx <= 2; dx++)
                    if ((uint)(x + dx) < MapResolution && (uint)(z + dz) < MapResolution)
                        _worldMapPixels[(z + dz) * MapResolution + x + dx] = gateColor;
            }

            DrawWorldMapMarker(GridSize * CellSize);
        }

        private void RefreshRegionalMapV2()
        {
            int count = MapResolution * MapResolution;
            if (_regionalMapV2 == null) _regionalMapV2 = new V2.RegionalMapPixel[count];
            if (_worldMapPixels == null) _worldMapPixels = new Color32[count];
            var city = _worldV2.City;
            V2.RegionalMapV2.Rasterize(city.Buildings.Terrain, city.Roads, city.Buildings, MapResolution, _regionalMapV2, _regionalMapScratch);
            for (int i = 0; i < count; i++)
                _worldMapPixels[i] = _regionalMapV2[i] switch
                {
                    V2.RegionalMapPixel.Water => new Color32(59, 103, 129, 255),
                    V2.RegionalMapPixel.Road => new Color32(96, 100, 98, 255),
                    V2.RegionalMapPixel.ElevatedRoad => new Color32(130, 138, 144, 255),
                    V2.RegionalMapPixel.Building => new Color32(238, 193, 115, 255),
                    V2.RegionalMapPixel.MapGate => new Color32(93, 240, 205, 255),
                    _ => new Color32(121, 157, 107, 255)
                };
            if (_worldMapTitle != null) _worldMapTitle.text = UiText.RegionalMapTitle;
            DrawWorldMapMarker(WorldMapSpan);
        }

        private void DrawWorldMapMarker(float span)
        {
            int markerX = Mathf.Clamp(Mathf.FloorToInt(_camTarget.x / span * MapResolution), 0, MapResolution - 1);
            int markerZ = Mathf.Clamp(Mathf.FloorToInt(_camTarget.z / span * MapResolution), 0, MapResolution - 1);
            var marker = new Color32(249, 250, 236, 255);
            for (int dz = -2; dz <= 2; dz++)
                for (int dx = -2; dx <= 2; dx++)
                    if ((dx == 0 || dz == 0) && markerX + dx >= 0 && markerX + dx < MapResolution &&
                        markerZ + dz >= 0 && markerZ + dz < MapResolution)
                        _worldMapPixels[(markerZ + dz) * MapResolution + markerX + dx] = marker;

            _worldMapTexture.SetPixels32(_worldMapPixels);
            _worldMapTexture.Apply(false);
        }
    }
}
