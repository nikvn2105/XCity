using UnityEngine;
using UnityEngine.UIElements;
using Button = UnityEngine.UIElements.Button;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const int MapResolution = 320;
        private VisualElement _worldMapPanel, _worldMapImage;
        private Label _worldMapTilesSummary, _worldMapTileDetail;
        private Button _worldMapBuyTileButton;
        private int _selectedWorldMapTile = -1;
        private Texture2D _worldMapTexture;
        private Color32[] _worldMapPixels;
        private V2.RegionalMapPixel[] _regionalMapV2;
        private readonly System.Collections.Generic.List<V2.EntityId> _regionalMapScratch = new System.Collections.Generic.List<V2.EntityId>();
        private float WorldMapSpan => _worldV2.City.Buildings.Terrain.WorldSize;
        private bool WorldMapOpen => _worldMapPanel != null;

        private static readonly string[] WorldMapTileNames =
        {
            "Tây Nam", "Nam", "Đông Nam",
            "Tây", "Trung tâm", "Đông",
            "Tây Bắc", "Bắc", "Đông Bắc"
        };

        private void OpenWorldMap()
        {
            CancelGesture();
            CloseBuildPicker();
            CloseWorldMap();
            _selectedWorldMapTile = -1;
            _worldMapTexture ??= new Texture2D(MapResolution, MapResolution, TextureFormat.RGBA32, false)
            {
                name = "XCity terrain map",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            RefreshRegionalMapV2();

            Glass panel = XUi.Panel();
            panel.AddToClassList("x-world-map");
            _worldMapImage = XUi.Styled(new VisualElement(), "x-world-map__image");
            _worldMapImage.style.backgroundImage = new StyleBackground(_worldMapTexture);
            // Square, as tall as the panel allows.
            _worldMapImage.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                float side = evt.newRect.height;
                if (!Mathf.Approximately(_worldMapImage.resolvedStyle.width, side)) _worldMapImage.style.width = side;
            });
            _worldMapImage.RegisterCallback<ClickEvent>(evt => HandleWorldMapClick(evt.localPosition));
            panel.Add(_worldMapImage);
            VisualElement side = Box("x-world-map__side");
            panel.Add(side);
            VisualElement header = Box("x-world-map__header");
            side.Add(header);
            header.Add(XUi.Text(UiText.RegionalMapTitle, XUi.DialogTitle));
            header.Add(XUi.IconButton(UiIcon.Close, CloseWorldMap));
            AddText(side, UiText.MapDimensions(WorldMapSpan), XUi.Secondary, "x-world-map__hint");
            AddText(side, UiText.WorldMapHint, XUi.Secondary, "x-world-map__hint");

            var tileBox = PanelKit.Box("x-card");
            tileBox.style.marginTop = 8f;
            _worldMapTilesSummary = XUi.Text("", XUi.Body);
            tileBox.Add(_worldMapTilesSummary);
            _worldMapTileDetail = XUi.Text("", XUi.Secondary);
            _worldMapTileDetail.style.marginTop = 4f;
            _worldMapTileDetail.style.whiteSpace = WhiteSpace.Normal;
            tileBox.Add(_worldMapTileDetail);
            _worldMapBuyTileButton = XUi.Button("Mua ô bản đồ", BuySelectedWorldMapTile, ButtonKind.Primary);
            _worldMapBuyTileButton.style.marginTop = 8f;
            tileBox.Add(_worldMapBuyTileButton);
            side.Add(tileBox);
            RefreshWorldMapTilePanel();

            _worldMapPanel = XUi.Styled(new VisualElement(), "x-scrim", "x-menu-modal", "x-scrim--hidden");
            _worldMapPanel.RegisterCallback<GeometryChangedEvent>(RevealModal);
            _worldMapPanel.Add(panel);
            _ui.Top.Add(_worldMapPanel);
        }

        private void CloseWorldMap()
        {
            if (_worldMapPanel == null) return;
            _worldMapPanel.RemoveFromHierarchy();
            _worldMapPanel = _worldMapImage = null;
            _worldMapTilesSummary = _worldMapTileDetail = null;
            _worldMapBuyTileButton = null;
            _selectedWorldMapTile = -1;
        }

        // A point on the map image in its own points, y down; the texture's row 0 is the map's south edge.
        private void HandleWorldMapClick(Vector2 local)
        {
            Rect rect = _worldMapImage.contentRect;
            if (rect.width <= 0 || rect.height <= 0) return;
            float u = Mathf.Clamp01((local.x - rect.xMin) / rect.width);
            float v = Mathf.Clamp01(1f - (local.y - rect.yMin) / rect.height);
            float span = WorldMapSpan;
            var economy = _worldV2.City.Economy;
            int tileIndex = economy.TileIndexAt(new V2.Vec2(u * span, v * span));
            if (!economy.IsTileUnlocked(tileIndex))
            {
                _selectedWorldMapTile = tileIndex;
                RefreshRegionalMapV2();
                RefreshWorldMapTilePanel();
                _audio?.PlayBuild();
                return;
            }
            StopCameraInertia();
            _camTarget = new Vector3(u * span, _worldV2.City.Buildings.Terrain.SampleHeight(u * span, v * span), v * span);
            UpdateCameraTransform();
            CloseWorldMap();
        }

        private void GoToWorldMapPoint(Vector2 local)
        {
            Rect rect = _worldMapImage.contentRect;
            if (rect.width <= 0 || rect.height <= 0) return;
            float u = Mathf.Clamp01((local.x - rect.xMin) / rect.width);
            float v = 1 - Mathf.Clamp01((local.y - rect.yMin) / rect.height);
            float span = WorldMapSpan;
            StopCameraInertia();
            _camTarget = new Vector3(u * span, _worldV2.City.Buildings.Terrain.SampleHeight(u * span, v * span), v * span);
            UpdateCameraTransform();
            CloseWorldMap();
        }

        private void BuySelectedWorldMapTile()
        {
            var economy = _worldV2?.City.Economy;
            if (economy == null || _selectedWorldMapTile < 0) return;
            int tile = _selectedWorldMapTile;
            if (!economy.TryBuyTile(tile))
            {
                RefreshWorldMapTilePanel();
                return;
            }
            string tileName = (uint)tile < (uint)WorldMapTileNames.Length ? WorldMapTileNames[tile] : $"#{tile + 1}";
            _selectedWorldMapTile = -1;
            _cityDirty = true;
            _audio?.PlayUpgrade();
            XCityHaptics.Build();
            RefreshRegionalMapV2();
            RefreshWorldMapTilePanel();
            RefreshTopBarV2();
            RefreshHUD();
            ShowToast($"Đã mở rộng ô bản đồ {tileName}!", ChipKind.Good, UiIcon.Map);
        }

        private void RefreshWorldMapTilePanel()
        {
            if (_worldMapTilesSummary == null || _worldV2 == null) return;
            var economy = _worldV2.City.Economy;
            int unlocked = economy.UnlockedTileCount;
            int maxUnlocked = economy.MaxUnlockedTiles;
            int total = V2.CityEconomyV2.MapTileCount;
            int available = System.Math.Max(0, maxUnlocked - unlocked);
            _worldMapTilesSummary.text = $"Ô bản đồ: {unlocked}/{total} · Có thể mua thêm: {available}";

            if (_selectedWorldMapTile < 0 || economy.IsTileUnlocked(_selectedWorldMapTile))
            {
                _worldMapTileDetail.text = available > 0
                    ? "Chạm vào ô bản đồ bị khóa (giáp vùng đã mở) để chọn và mua mở rộng."
                    : (unlocked >= total
                        ? "Đã mở khóa toàn bộ bản đồ."
                        : "Đạt cấp đô thị tiếp theo để mở thêm quyền mua ô bản đồ.");
                PanelKit.Show(_worldMapBuyTileButton, false);
                return;
            }

            string tileName = (uint)_selectedWorldMapTile < (uint)WorldMapTileNames.Length
                ? WorldMapTileNames[_selectedWorldMapTile]
                : $"#{_selectedWorldMapTile + 1}";
            int price = economy.TilePrice(_selectedWorldMapTile);
            bool adjacent = economy.IsAdjacentToUnlockedTile(_selectedWorldMapTile);
            bool hasQuota = unlocked < maxUnlocked;
            bool canBuy = economy.CanBuyTile(_selectedWorldMapTile);

            string reason = !adjacent ? "Cần giáp với ô bản đồ đã mở."
                : !hasQuota ? "Chưa đủ quyền mở ô — hãy đạt mốc cấp đô thị tiếp theo."
                : !canBuy ? $"Không đủ ngân sách (cần ${price:N0})."
                : $"Sẵn sàng mua mở rộng · Giá: ${(economy.Sandbox ? 0 : price):N0}";

            _worldMapTileDetail.text = $"Ô {tileName}: {reason}";
            _worldMapBuyTileButton.text = economy.Sandbox ? $"Mở khóa ô {tileName}" : $"Mua ô {tileName} (${price:N0})";
            PanelKit.Show(_worldMapBuyTileButton, true);
            _worldMapBuyTileButton.SetEnabled(canBuy);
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
                    V2.RegionalMapPixel.River => new Color32(79, 157, 172, 255),
                    V2.RegionalMapPixel.Road => new Color32(96, 100, 98, 255),
                    V2.RegionalMapPixel.ElevatedRoad => new Color32(130, 138, 144, 255),
                    V2.RegionalMapPixel.Building => new Color32(238, 193, 115, 255),
                    V2.RegionalMapPixel.MapGate => new Color32(93, 240, 205, 255),
                    _ => new Color32(121, 157, 107, 255)
                };
            DrawWorldMapTileOverlay(city.Economy);
            DrawWorldMapMarker(WorldMapSpan);
        }

        private void DrawWorldMapTileOverlay(V2.CityEconomyV2 economy)
        {
            int grid = V2.CityEconomyV2.MapTileGridSize;
            for (int z = 0; z < MapResolution; z++)
            {
                int tz = Mathf.Clamp(z * grid / MapResolution, 0, grid - 1);
                int tileZ0 = tz * MapResolution / grid;
                int tileZ1 = (tz + 1) * MapResolution / grid - 1;
                bool zEdge = z == tileZ0 || z == tileZ1;
                bool zInnerEdge = z == tileZ0 + 1 || z == tileZ1 - 1;
                int rowOffset = z * MapResolution;
                for (int x = 0; x < MapResolution; x++)
                {
                    int tx = Mathf.Clamp(x * grid / MapResolution, 0, grid - 1);
                    int tileX0 = tx * MapResolution / grid;
                    int tileX1 = (tx + 1) * MapResolution / grid - 1;
                    bool xEdge = x == tileX0 || x == tileX1;
                    bool xInnerEdge = x == tileX0 + 1 || x == tileX1 - 1;
                    int tileIdx = tz * grid + tx;
                    int idx = rowOffset + x;
                    bool unlocked = economy.IsTileUnlocked(tileIdx);

                    if (!unlocked)
                    {
                        var c = _worldMapPixels[idx];
                        _worldMapPixels[idx] = new Color32(
                            (byte)((c.r * 45 + 20 * 55) / 100),
                            (byte)((c.g * 45 + 26 * 55) / 100),
                            (byte)((c.b * 45 + 34 * 55) / 100),
                            255);
                    }

                    if (tileIdx == _selectedWorldMapTile && (xEdge || zEdge || xInnerEdge || zInnerEdge))
                    {
                        _worldMapPixels[idx] = new Color32(250, 204, 68, 255);
                    }
                    else if (xEdge || zEdge)
                    {
                        if (!unlocked && economy.CanBuyTile(tileIdx))
                            _worldMapPixels[idx] = new Color32(93, 224, 185, 255);
                        else
                            _worldMapPixels[idx] = new Color32(220, 232, 240, 255);
                    }
                }
            }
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
