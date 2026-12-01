using System;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Vector2Int _freeRampScene;

        private Vector3 BuildPresetRampPreview(bool elevated, out HighwayRamp ramp, bool free = false)
        {
            bool sandbox = _city.Sandbox;
            _city.Sandbox = true;
            const int width = 107, depth = 12;
            try
            {
                for (int x = 128; x < GridSize - width - 2; x += 2)
                for (int z = free ? 330 : elevated ? 286 : 239; z < GridSize - depth - 2; z += 2)
                {
                    bool clear = true;
                    float height = WorldTerrain.SurfaceY(x, z);
                    for (int dx = 0; dx < width && clear; dx++)
                    for (int dz = 0; dz < depth && clear; dz++)
                    {
                        int xx = x + dx, zz = z + dz;
                        clear = WorldTerrain.IsLand(xx, zz) && !WorldTerrain.IsSlope(xx, zz) &&
                            WorldTerrain.SurfaceY(xx, zz) == height && _city.GetCell(xx, zz).Type == CellType.Empty &&
                            _city.ElevatedHighwayAt(xx, zz) == 0 && _city.DiamondAt(xx, zz) == null &&
                            _city.PresetRampAt(xx, zz) == null;
                    }
                    if (!clear) continue;

                    int center = z + 9;
                    var highway = new RoadSegment(x + 1.5f, center + .5f, x + 43.5f, center + .5f,
                        x + 85.5f, center + .5f, RoadType.Highway);
                    int streetStart = free ? x + 77 : x + 1;
                    var street = new (int, int)[free ? 27 : 104];
                    for (int i = 0; i < street.Length; i++) street[i] = (streetStart + i, z + 2);
                    bool placed = elevated ? _city.TryBuildElevatedHighway(highway, 2, out _) :
                        _city.TryBuildSegment(highway, out _);
                    if (!placed || !_city.TryBuildRoad(street, RoadType.OneWay))
                        throw new InvalidOperationException("Could not build the highway ramp preview corridor.");
                    int rx = x + 43, rz = center - 1;
                    if (free)
                    {
                        _freeRampScene = new Vector2Int(rx, rz);
                        RampQuote quote = _city.QuoteAutomaticFreeRamp(rx, rz, true, false, rx + 34, rz - 6,
                            out ramp, out _);
                        if (quote != RampQuote.Ready)
                            throw new InvalidOperationException($"Free ramp preview fixture was rejected: {quote}.");
                    }
                    else
                    {
                        if (!_city.TryBuildPresetRamp(rx, rz, elevated, entrance: !elevated))
                            throw new InvalidOperationException("Could not build the preset highway ramp preview.");
                        ramp = _city.PresetRampAt(rx, rz);
                    }
                    return RampPreviewFocus(ramp);
                }
            }
            finally { _city.Sandbox = sandbox; }
            throw new InvalidOperationException("No clear corridor for highway ramp preview.");
        }

        private static Vector3 RampPreviewFocus(HighwayRamp ramp)
        {
            var point = ramp.SampleOutward(ramp.Length * .55f, out _, out float y, out _);
            float offset = CitySimulation.LegacyOffset;
            return new Vector3((point.X - offset) * CellSize, y, (point.Z - offset) * CellSize);
        }

        private void CaptureUnifiedRampPreview()
        {
            var target = BuildPresetRampPreview(elevated: true, out _, free: true);
            _city.Sandbox = true;
            float offset = CitySimulation.LegacyOffset * CellSize;
            _camTarget = target + new Vector3(offset, 0f, offset);
            _camDistance = 140f;
            _camPitch = 60f;
            _camYaw = 0f;
            _weatherPreview = WeatherKind.Sunny;
            _dayNight.SetMode(LightingMode.Day);
            UpdateCameraTransform();
            RefreshSceneDetail(int.MaxValue);
            int width = Screen.width, height = Screen.height;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                _cam.targetTexture = rt;
                RenderFreeRampReview();
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(_previewOutput, "unified-ramp.png"), image.EncodeToPNG());

                ConfirmFreeRamp();
                var ramp = _city.PresetRampAt(_freeRampScene.x, _freeRampScene.y);
                if (ramp == null || ramp.Saved.entrance ||
                    !_city.TryFindPresetRampRoute(ramp, _city.ElevatedHighways[ramp.Parent].Geometry.Offset(0f, 0f, out _),
                        new System.Collections.Generic.List<HighwayLeg>()))
                    throw new InvalidOperationException("The reviewed route did not carry traffic into the dead end.");
                Debug.Log($"XCITY_UNIFIED_RAMP {width}x{height} dead-end reviewed and built");
            }
            finally
            {
                _cam.targetTexture = null;
                RenderTexture.active = previous;
                Destroy(rt);
                Destroy(image);
            }
        }

        private void RenderFreeRampReview()
        {
            SelectTool(BuildTool.UnifiedRamp);
            int x = _freeRampScene.x, z = _freeRampScene.y;
            var canvas = _safeAreaRoot.GetComponentInParent<Canvas>();
            var previous = canvas.renderMode;
            var camera = canvas.worldCamera;
            float plane = canvas.planeDistance;
            try
            {
                int opening = _city.Money;
                int ramps = _city.HighwayRamps.Count;
                Tap(x, z, WorldTerrain.SurfaceY(x, z) + 2f * ElevatedHighway.LevelRise);
                if (_freeRampPanel.activeSelf)
                    throw new InvalidOperationException("The review panel covered the destination before it was selected.");
                CancelGesture(preserveFreeRamp: true);
                if (!_freeRampStart.HasValue || _freeRampEnd.HasValue)
                    throw new InvalidOperationException("A cancelled camera touch cleared the ramp's first point.");
                // Tap just past the edge on the land side of the road end.
                Tap(x + 34, z - 6, WorldTerrain.SurfaceY(x + 34, z - 6), xOffset: -.56f);
                if (_freeRampEnd != new Vector2Int(x + 34, z - 6) || !_freeRampConfirm.interactable)
                    throw new InvalidOperationException($"Could not select the free ramp's two points. {_freeRampSummary?.text}");

                if (_freeRampAutomatic == null || _freeRampAutomatic.Saved.entrance ||
                    _city.Money != opening || _city.HighwayRamps.Count != ramps)
                    throw new InvalidOperationException("Preview changed the city before confirmation.");
                var original = _freeRampAutomatic.Saved;
                _freeRampCurve.value = 1f;
                QuoteFreeRamp(out var curved, out _);
                if (curved != null && (curved.Saved.attachment != original.attachment || curved.Saved.road != original.road ||
                    curved.Heading != _freeRampAutomatic.Heading))
                    throw new InvalidOperationException("Adjusting curvature moved a ramp endpoint.");
                ResetFreeRampCurve();
                RefreshFreeRampPreview();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = _cam;
                canvas.planeDistance = 1f;
                Canvas.ForceUpdateCanvases();
                _cam.Render();
                Debug.Log("XCITY_FREE_RAMP_PREVIEW connected a one-way dead end without hiding the selected points");
            }
            finally
            {
                canvas.renderMode = previous;
                canvas.worldCamera = camera;
                canvas.planeDistance = plane;
            }

            void Tap(int cx, int cz, float height, float xOffset = 0f)
            {
                Vector2 screen = _cam.WorldToScreenPoint(new Vector3((cx + .5f + xOffset) * CellSize,
                    height, (cz + .5f) * CellSize));
                BeginGesture(screen);
                EndGesture(screen);
            }
        }
    }
}
