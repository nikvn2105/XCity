#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureTerrainLandscape()
        {
            Application.runInBackground = true;
            _simSpeed = 0f;
            _weatherPreview = WeatherKind.Sunny;
            _dayNight.SetMode(LightingMode.Day);
            SyncWeatherAndClock();
            _safeAreaRoot.GetComponentInParent<Canvas>().enabled = false;
            _graphicsLevel = 1;
            ApplyDisplaySettings();

            const int x = 394, z = 247;
            _camTarget = new Vector3(x * CellSize, WorldTerrain.CornerY(x, z), z * CellSize);
            var views = new (string Name, float Pitch, float Yaw, float Distance)[]
            {
                ("slope-low.png", 19f, 52f, 46f),
                ("slope-overview.png", 54f, 52f, 55f)
            };
            foreach (var view in views)
            {
                _camPitch = view.Pitch;
                _camYaw = view.Yaw;
                _camDistance = view.Distance;
                UpdateCameraTransform();
                RefreshSceneDetail(int.MaxValue);
                _cityRenderer.RebuildDirtyChunks(int.MaxValue);
                _buildingRenderer.RebuildDirtyChunks(int.MaxValue);
                for (int i = 0; i < 30; i++) yield return null;
                yield return new WaitForEndOfFrame();
                WriteUiKitPreviewFrame(view.Name);
            }
            Debug.Log("XCITY_TERRAIN_LANDSCAPE Continent seed=1 views=2");
            Application.Quit();
        }

        private IEnumerator CaptureTerrainPreview()
        {
            Application.runInBackground = true;
            _simSpeed = 0f;
            yield return null;
            Vector2Int first, last;
            int money = _city.Money;
            float raisedCenter;
            try
            {
                var site = PrepareReviewSite();
                first = site + Vector2Int.one;
                last = site + new Vector2Int(5, 3);
                _camTarget = new Vector3((site.x + 3.5f) * CellSize, WorldTerrain.SurfaceY(first.x, first.y),
                    (site.y + 2.5f) * CellSize);
                _camPitch = 56f;
                UpdateCameraTransform();
                Canvas.ForceUpdateCanvases();
                FitBuildBar();
                SelectTool(BuildTool.RaiseTerrain);

                byte startTier = WorldTerrain.Tier(first.x, first.y);
                StageTerrainDrag(first, last);
                CheckReview(_terrainPlan.Tiers.Count > 0 && _confirmBuild.interactable &&
                    _city.Money == money && WorldTerrain.Tier(first.x, first.y) == startTier, "terrain mutated during preview");
                int firstPrice = _terrainPlan.Cost;
                StepTerrainTarget(1);
                CheckReview(_terrainPlan.Cost > firstPrice && _city.Money == money, "terrain preview did not update with tier");
                CancelBuildReview();
                CheckReview(!_terrainGhostRenderer.enabled && _city.Money == money &&
                    WorldTerrain.Tier(first.x, first.y) == startTier, "cancel left terrain changes");

                StageTerrainDrag(first, last);
                StepTerrainTarget(1);
                var center = first + new Vector2Int(2, 1);
                raisedCenter = _terrainPlan.SurfaceAt(center.x, center.y).Sample(.5f, .5f);
                CheckReview(_terrainDelta.gameObject.activeSelf, "terrain height label is hidden");
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }

            yield return new WaitForEndOfFrame();
            try
            {
                WriteUiKitPreviewFrame("terrain-raise.png");
                var center = first + new Vector2Int(2, 1);
                int cost = _terrainPlan.Cost;
                _confirmBuild.onClick.Invoke();
                CheckReview(_pendingBuild == PendingBuild.None && !_terrainGhostRenderer.enabled &&
                    _city.Money == money - cost && Mathf.Approximately(WorldTerrain.SurfaceY(center.x, center.y), raisedCenter),
                    "applied terrain did not match its preview");

                SelectTool(BuildTool.LowerTerrain);
                StageTerrainDrag(first, last);
                CheckReview(_confirmBuild.interactable && _terrainPlan.SurfaceAt(center.x, center.y).Sample(.5f, .5f) < raisedCenter,
                    "lower terrain was not previewed");
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }

            yield return null;
            yield return new WaitForEndOfFrame();
            try
            {
                WriteUiKitPreviewFrame("terrain-lower.png");
                CancelBuildReview();
                CheckReview(_city.TryUndoBuild() && _city.Money == money, "terrain did not undo in one step");
                Debug.Log($"XCITY_TERRAIN_PREVIEW {Screen.width}x{Screen.height} resize=ok tiers=ok cancel=ok apply=match undo=ok");
                Application.Quit();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
            }
        }

        private void StageTerrainDrag(Vector2Int first, Vector2Int last)
        {
            Vector2 from = ReviewScreen(first), to = ReviewScreen(last);
            CheckReview(!IsPointerOverUI(from) && !IsPointerOverUI(to), "terrain endpoints hidden by HUD");
            BeginGesture(from);
            ContinueGesture(to);
            EndGesture(to);
            CheckReview(_pendingBuild == PendingBuild.Terrain && _terrainGhostRenderer.enabled &&
                _terrainSelection.Count == (last.x - first.x + 1) * (last.y - first.y + 1),
                "terrain rectangle was not staged");
        }
    }
}
#endif
