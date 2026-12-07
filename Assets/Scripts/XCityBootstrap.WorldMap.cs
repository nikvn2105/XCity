using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const int MapResolution = 320;
        private VisualElement _worldMapPanel, _worldMapImage;
        private Texture2D _worldMapTexture;
        private Color32[] _worldMapPixels;
        private V2.RegionalMapPixel[] _regionalMapV2;
        private readonly System.Collections.Generic.List<V2.EntityId> _regionalMapScratch = new System.Collections.Generic.List<V2.EntityId>();
        private float WorldMapSpan => _worldV2.City.Buildings.Terrain.WorldSize;
        private bool WorldMapOpen => _worldMapPanel != null;

        private void OpenWorldMap()
        {
            CancelGesture();
            CloseBuildPicker();
            CloseWorldMap();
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
            _worldMapImage.RegisterCallback<ClickEvent>(evt => GoToWorldMapPoint(evt.localPosition));
            panel.Add(_worldMapImage);
            VisualElement side = Box("x-world-map__side");
            panel.Add(side);
            VisualElement header = Box("x-world-map__header");
            side.Add(header);
            header.Add(XUi.Text(UiText.RegionalMapTitle, XUi.DialogTitle));
            header.Add(XUi.IconButton(UiIcon.Close, CloseWorldMap));
            AddText(side, UiText.MapDimensions(WorldMapSpan), XUi.Secondary, "x-world-map__hint");
            AddText(side, UiText.WorldMapHint, XUi.Secondary, "x-world-map__hint");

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
        }

        // A point on the map image in its own points, y down; the texture's row 0 is the map's south edge.
        private void GoToWorldMapPoint(Vector2 local)
        {
            Rect rect = _worldMapImage.contentRect;
            if (rect.width <= 0 || rect.height <= 0) return;
            float u = Mathf.Clamp01((local.x - rect.xMin) / rect.width);
            float v = Mathf.Clamp01(1f - (local.y - rect.yMin) / rect.height);
            float span = WorldMapSpan;
            StopCameraInertia();
            _camTarget = new Vector3(u * span, _worldV2.City.Buildings.Terrain.SampleHeight(u * span, v * span), v * span);
            UpdateCameraTransform();
            CloseWorldMap();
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
