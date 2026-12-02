#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureCurveSliderPreview()
        {
            Application.runInBackground = true;
            _simSpeed = 0f;
            yield return null;
            int money = _city.Money;
            RoadSegment curve;
            Vector2Int start, end;
            try
            {
                var site = PrepareReviewSite(width: 22, depth: 12);
                _camTarget = new Vector3((site.x + 10.5f) * CellSize, WorldTerrain.SurfaceY(site.x, site.y),
                    (site.y + 4f) * CellSize);
                _camDistance = 86f;
                _camPitch = 67f;
                UpdateCameraTransform();
                CheckReview(_activeTool == BuildTool.Pan && !_roadCurvaturePanel.gameObject.activeInHierarchy,
                    "road modes visible before selecting a road");
                SelectTool(BuildTool.Rail);
                CheckReview(!_roadCurvaturePanel.gameObject.activeInHierarchy && _railCurveToggle.gameObject.activeInHierarchy,
                    "rail tool showed the road controls");
                _railCurveToggle.onClick.Invoke();
                CheckReview(_curveRails && !_roadCurvaturePanel.gameObject.activeInHierarchy, "rail curve mode changed the road mode");
                _railCurveToggle.onClick.Invoke();
                SelectTool(BuildTool.Residential);
                CheckReview(!_roadCurvaturePanel.gameObject.activeInHierarchy && !_railCurvePanel.gameObject.activeInHierarchy,
                    "road or rail controls visible for buildings");

                _activeRoadType = RoadType.Avenue;
                SelectTool(BuildTool.Road);
                OpenBuildPicker(_buildGroups[1].Categories[0]);
                CheckReview(!_roadCurvaturePanel.gameObject.activeInHierarchy, "road modes visible while browsing another tool");
                CloseBuildPicker();
                Canvas.ForceUpdateCanvases();
                FitBuildBar();
                CheckReview(!_roadCurvaturePanel.gameObject.activeInHierarchy && _safeAreaRoot.Find("RoadMode") == null,
                    "road mode buttons or slider visible before staging a segment");
                start = site + new Vector2Int(2, 3);
                end = site + new Vector2Int(18, 3);
                Tap(start);
                Tap(end);
                CheckReview(_pendingBuild == PendingBuild.Curve && _confirmBuild.interactable &&
                    _roadBendSlider.gameObject.activeInHierarchy && _city.Money == money &&
                    _city.GetCell(start.x, start.y).Type == CellType.Empty, "two taps did not stage the curve");
                RoadSegment straight = RoadCurve(start, end);
                CheckReview(_roadBendSlider.value == 0f && _roadBendSlider.normalizedValue == .5f &&
                    _roadBendSlider.transform.Find("Zero") != null && Mathf.Abs(straight.At(.5f).Z - straight.az) < .001f,
                    "new road did not start straight");
                _roadBendSlider.value = 5f;
                CheckReview(RoadCurve(start, end).At(.5f).Z < straight.az && _confirmBuild.interactable,
                    "positive slider did not curve to the right");
                _roadBendSlider.value = -10f;
                curve = RoadCurve(start, end);
                CheckReview(curve.At(.5f).Z > straight.az && (curve.ax, curve.az, curve.bx, curve.bz) ==
                    (straight.ax, straight.az, straight.bx, straight.bz) && _confirmBuild.interactable &&
                    _roadAnchor == start && _curvePreviewEnd == end && _city.Money == money, "slider moved an endpoint");
                ToggleBuildView();
                CheckReview(!_roadCurvaturePanel.gameObject.activeInHierarchy && _pendingBuild == PendingBuild.Curve,
                    "view mode showed road controls or lost the draft");
                ToggleBuildView();
                CheckReview(_roadCurvaturePanel.gameObject.activeInHierarchy && _roadBendSlider.value == -10f &&
                    _pendingBuild == PendingBuild.Curve, "resuming construction did not restore road controls");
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
                WriteUiKitPreviewFrame("curve-avenue.png");
                _confirmBuild.onClick.Invoke();
                CheckReview(_city.Money < money && _city.SegmentAt(start.x, start.y) != 0 &&
                    _city.SegmentAt(end.x, end.y) != 0, "avenue did not build");
                CheckReview(_city.TryUndoBuild() && _city.Money == money && _city.SegmentAt(end.x, end.y) == 0,
                    "curve did not undo");
                ClearRoadAnchor();

                var blocker = new Vector2Int(start.x + 8, start.y + 5);
                CheckReview(_city.TrySetCell(blocker.x, blocker.y, CellType.Residential), "could not create blocker");
                money = _city.Money;
                Tap(start);
                Tap(end);
                CheckReview(_roadBendSlider.value == 0f, "previous bend carried into the next road");
                _roadBendSlider.value = -10f;
                CheckReview(!_confirmBuild.interactable && _blockedRoadTiles.Count == 1 &&
                    _blockedRoadTiles.Contains(CitySimulation.CellIndex(blocker.x, blocker.y)), "obstruction did not isolate its tile");
                CheckReview(_city.Money == money && _city.SegmentAt(end.x, end.y) == 0, "preview altered the city");
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }

            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("curve-blocked.png");
            CancelBuildReview();
            CheckReview(_city.Money == money && _pendingBuild == PendingBuild.None, "cancel altered the city");
            Debug.Log($"XCITY_CURVE_SLIDER {Screen.width}x{Screen.height} twoTaps=ok endpoints=fixed obstruction=local undo=ok roadContext=pass");
            Application.Quit();

            void Tap(Vector2Int cell)
            {
                Vector2 position = ReviewScreen(cell);
                CheckReview(!IsPointerOverUI(position), "curve endpoint hidden by HUD");
                BeginGesture(position);
                EndGesture(position);
            }
        }
    }
}
#endif
