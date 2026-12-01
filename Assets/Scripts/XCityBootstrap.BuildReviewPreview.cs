using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureBuildReviewPreview()
        {
            Application.runInBackground = true;
            _simSpeed = 0f;
            yield return null;
            Vector2Int site;
            int money = _city.Money;
            try
            {
                site = PrepareReviewSite();
                Canvas.ForceUpdateCanvases();
                FitBuildBar();
                SelectTool(BuildTool.Road);
                DragRoad(site, site + 5 * Vector2Int.right);
                CheckReview(_pendingBuild == PendingBuild.Stroke && _confirmBuild.interactable &&
                    _city.Money == money && _city.GetCell(site.x, site.y).Type == CellType.Empty, "road not staged");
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
                WriteUiKitPreviewFrame("confirm-road.png");
                CancelBuildReview();
                CheckReview(_city.Money == money && _city.GetCell(site.x, site.y).Type == CellType.Empty, "cancel built a road");
                DragRoad(site, site + 5 * Vector2Int.right);
                _confirmBuild.onClick.Invoke();
                CheckReview(_city.GetCell(site.x + 5, site.y).Type == CellType.Road && _city.Money < money, "confirm did not build road");
                CheckReview(_city.TryUndoBuild() && _city.Money == money, "road did not undo in one step");

                _quickBuild = true;
                DragRoad(site, site + 5 * Vector2Int.right);
                CheckReview(_pendingBuild == PendingBuild.None && _city.GetCell(site.x + 5, site.y).Type == CellType.Road,
                    "quick build did not accept a straight stroke");
                CheckReview(_city.TryUndoBuild() && _city.Money == money, "quick road did not undo");
                Vector2 start = ReviewScreen(site);
                Vector2 corner = ReviewScreen(site + 5 * Vector2Int.right);
                Vector2 end = ReviewScreen(site + 5 * Vector2Int.right + 2 * Vector2Int.up);
                BeginGesture(start);
                ContinueGesture(corner);
                ContinueGesture(end);
                EndGesture(end);
                CheckReview(_pendingBuild == PendingBuild.Stroke && _city.Money == money, "quick build accepted a turn");
                CancelBuildReview();
                _quickBuild = false;

                SelectTool(BuildTool.PowerPlant);
                _activeBuildingModel = BuildingModel.DieselPlant;
                Vector2 spot = ReviewScreen(site + 2 * Vector2Int.right);
                BeginGesture(spot);
                EndGesture(spot);
                CheckReview(_pendingBuild == PendingBuild.Building && _confirmBuild.interactable &&
                    _constructionGhostRenderer.enabled && _city.Money == money, "building not staged");
                int previous = _quotedTurns;
                _adjustBuild.onClick.Invoke();
                CheckReview(_quotedTurns == ((previous + 1) & 3) && _city.Money == money, "rotation did not update the quote");
                _camTarget = new Vector3((site.x + 2.5f) * CellSize, WorldTerrain.SurfaceY(site.x, site.y),
                    (site.y + .5f) * CellSize);
                _camPitch = 52f;
                _camDistance = 32f;
                UpdateCameraTransform();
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
                WriteUiKitPreviewFrame("confirm-building.png");
                int turns = _quotedTurns;
                _confirmBuild.onClick.Invoke();
                var cell = _city.GetCell(site.x + 2, site.y);
                CheckReview(cell.Model == BuildingModel.DieselPlant && cell.LotTurns == turns && _city.Money < money,
                    "confirmed building did not match its preview");
                CheckReview(_city.TryUndoBuild() && _city.Money == money, "building did not undo in one step");
                Debug.Log($"XCITY_BUILD_REVIEW {Screen.width}x{Screen.height} cancel=ok confirm=ok undo=ok quick=straight rotation=ok");
                Application.Quit();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
            }
        }

        private Vector2Int PrepareReviewSite(int width = 8, int depth = 5)
        {
            for (int x = 170; x < GridSize - width; x++)
            for (int z = 180; z < GridSize - depth; z++)
            {
                bool clear = true;
                for (int dx = 0; dx < width && clear; dx++)
                for (int dz = 0; dz < depth && clear; dz++)
                    clear = _city.GetCell(x + dx, z + dz).Type == CellType.Empty &&
                        WorldTerrain.IsLand(x + dx, z + dz) && !WorldTerrain.IsSlope(x + dx, z + dz);
                if (!clear) continue;
                _camTarget = new Vector3((x + 3f) * CellSize, WorldTerrain.SurfaceY(x, z), (z + .5f) * CellSize);
                _camPitch = 64f;
                _camDistance = 52f;
                _camYaw = 0f;
                _weatherPreview = WeatherKind.Sunny;
                _dayNight.SetMode(LightingMode.Day);
                UpdateCameraTransform();
                RefreshSceneDetail(int.MaxValue);
                return new Vector2Int(x, z);
            }
            throw new InvalidOperationException("No construction preview site.");
        }

        private void DragRoad(Vector2Int first, Vector2Int last)
        {
            Vector2 begin = ReviewScreen(first), end = ReviewScreen(last);
            CheckReview(!IsPointerOverUI(begin) && !IsPointerOverUI(end), "road endpoints hidden by HUD");
            BeginGesture(begin);
            ContinueGesture(end);
            EndGesture(end);
        }

        private Vector2 ReviewScreen(Vector2Int cell) =>
            _cam.WorldToScreenPoint(new Vector3((cell.x + .5f) * CellSize, WorldTerrain.SurfaceY(cell.x, cell.y),
                (cell.y + .5f) * CellSize));

        private static void CheckReview(bool condition, string issue)
        {
            if (!condition) throw new InvalidOperationException($"Construction preview: {issue}.");
        }
    }
}
