#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureFreeStreetPreview()
        {
            Application.runInBackground = true;
            _simSpeed = 0f;
            _city.Sandbox = true;
            yield return null;
            RoadPoint junction, branch, start, end;
            try
            {
                Vector2Int site = PrepareReviewSite(width: 30, depth: 20);
                _camTarget = new Vector3((site.x + 12f) * CellSize, WorldTerrain.SurfaceY(site.x, site.y),
                    (site.y + 9f) * CellSize);
                _camDistance = 135f;
                _camPitch = 62f;
                UpdateCameraTransform();
                Canvas.ForceUpdateCanvases();
                FitBuildBar();
                _activeRoadType = RoadType.Street;
                SelectTool(BuildTool.Road);
                start = new RoadPoint(site.x + 2.2f, site.y + 4.7f);
                end = new RoadPoint(site.x + 24.8f, site.y + 12.1f);
                Tap(start);
                BeginGesture(ScreenPoint(new RoadPoint(start.X + 3f, start.Z + 2f)));
                var aligned = new RoadPoint(start.X + 5f, start.Z + .18f);
                ContinueGesture(ScreenPoint(aligned));
                CheckReview(_roadSnap == RoadSnap.EastWest && _streetEnd.HasValue &&
                    Mathf.Abs(_streetEnd.Value.Z - start.Z) < .015f, "nearby straight alignment did not catch");
                var detached = new RoadPoint(aligned.X, start.Z + .72f);
                ContinueGesture(ScreenPoint(detached));
                CheckReview(_roadSnap == RoadSnap.None && _streetEnd.HasValue &&
                    (_streetEnd.Value - RoadSegment.RoundPlacementEnd(start, detached)).LengthSquared < .001f && _constructionGhostRenderer.enabled,
                    "distant swipe caught or lost the preview");
                ContinueGesture(ScreenPoint(end));
                EndGesture(ScreenPoint(end));
                CheckReview(_pendingBuild == PendingBuild.Curve && _confirmBuild.interactable &&
                    _streetAnchor.HasValue && (_streetAnchor.Value - start).LengthSquared < .001f &&
                    _streetEnd.HasValue && (_streetEnd.Value - RoadSegment.RoundPlacementEnd(start, end)).LengthSquared < .001f,
                    "the anchored swipe did not place the endpoint at a whole-meter length");
                var street = RoadCurve(_roadAnchor.Value, _curvePreviewEnd.Value);
                _confirmBuild.onClick.Invoke();
                ClearRoadAnchor();
                var arc = new RoadArc(street);
                junction = arc.Sample(arc.Length * .61f, out var tangent);
                branch = new RoadPoint(site.x + 23.2f, site.y + 17.3f);
                Tap(branch);
                var nearJunction = ScreenPoint(junction - tangent.Right * .24f);
                BeginGesture(ScreenPoint(junction - tangent.Right * .8f));
                ContinueGesture(nearJunction);
                CheckReview(_roadSnap == RoadSnap.Centerline, "swipe did not snap to an existing road center");
                EndGesture(nearJunction);
                _roadBendSlider.value = 1f;
                CheckReview(_confirmBuild.interactable && _streetEnd.HasValue &&
                    (_streetEnd.Value - junction).LengthSquared < .001f, "free branch did not snap to the street");
                _confirmBuild.onClick.Invoke();
                CheckReview(_city.RoadCurves.IsJunction((int)junction.X, (int)junction.Z), "free street junction did not connect");

                SelectTool(BuildTool.CivicService);
                _activeBuildingModel = BuildingModel.FireStationSmall;
                RoadPoint frontage = arc.Sample(arc.Length * .30f, out tangent);
                var startBuilding = ScreenPoint(frontage + tangent.Right * 1.4f);
                BeginGesture(startBuilding);
                Vector3 initial = _constructionGhostMesh.bounds.center;
                frontage = arc.Sample(arc.Length * .36f, out tangent);
                var movedBuilding = ScreenPoint(frontage + tangent.Right * 1.4f);
                ContinueGesture(movedBuilding);
                CheckReview(_trackedFrontage.Exists && (_constructionGhostMesh.bounds.center - initial).sqrMagnitude > 1f,
                    "the 3D building ghost did not follow the one-finger drag");
                EndGesture(movedBuilding);
                CheckReview(_pendingBuild == PendingBuild.RoadsideStation && _confirmBuild.interactable &&
                    _constructionGhostRenderer.enabled, "roadside station was not staged");
                var materials = _constructionGhostRenderer.sharedMaterials;
                var material = materials[1];
                CheckReview(materials[0].GetFloat("_OverlayColorMask") == 0f && material.shader == _buildingMaterial.shader &&
                    material.GetFloat("_XCityOpacity") == .84f &&
                    material.GetFloat("_XCityInvalidPlacement") == 0f, "valid preview does not use the finished building shader");

                Vector2 ScreenPoint(RoadPoint point)
                {
                    float x = point.X * CellSize, z = point.Z * CellSize;
                    var screen = _cam.WorldToScreenPoint(new Vector3(x, WorldTerrain.SurfaceY(x, z, CellSize), z));
                    CheckReview(!IsPointerOverUI(screen), "free street test point is behind the HUD");
                    return screen;
                }

                void Tap(RoadPoint point)
                {
                    Vector2 screen = ScreenPoint(point);
                    BeginGesture(screen);
                    EndGesture(screen);
                }
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }

            Vector3 streetCamera = _camTarget;
            RoadsideStation pose = _quotedStation;
            _camTarget = new Vector3(pose.x * CellSize, pose.Lot().SurfaceTop(), pose.z * CellSize);
            _camDistance = 32f;
            _camPitch = 47f;
            UpdateCameraTransform();
            RefreshSceneDetail(int.MaxValue);
            _cityRenderer.RebuildDirtyChunks(int.MaxValue);
            _buildingRenderer.RebuildDirtyChunks(int.MaxValue);
            for (int i = 0; i < 8; i++) yield return null;
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("free-street-station-preview.png");
            _confirmBuild.onClick.Invoke();
            int anchor = pose.anchorPlusOne - 1;
            CheckReview(_city.GetCell(anchor / GridSize, anchor % GridSize).Roadside.Equals(pose), "confirmed station moved");
            RefreshSceneDetail(int.MaxValue);
            _cityRenderer.RebuildDirtyChunks(int.MaxValue);
            _buildingRenderer.RebuildDirtyChunks(int.MaxValue);
            yield return null;
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("free-street-station-built.png");

            _roadsidePointer = pose.Center - pose.Facing * 4.25f;
            _camTarget = new Vector3(_roadsidePointer.X * CellSize,
                WorldTerrain.SurfaceY(_roadsidePointer.X * CellSize, _roadsidePointer.Z * CellSize, CellSize),
                _roadsidePointer.Z * CellSize);
            UpdateCameraTransform();
            StageBuild(PendingBuild.RoadsideStation);
            CheckReview(!_confirmBuild.interactable && _constructionGhostRenderer.enabled &&
                _constructionGhostRenderer.sharedMaterials[1].GetFloat("_XCityInvalidPlacement") == 1f,
                "invalid placement did not tint the model red");
            RefreshSceneDetail(int.MaxValue);
            _cityRenderer.RebuildDirtyChunks(int.MaxValue);
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("frontage-building-invalid.png");
            CancelBuildReview();

            _activeBuildingModel = BuildingModel.Default;
            SelectTool(BuildTool.Residential);
            _camTarget = streetCamera;
            _camPitch = 62f;
            _camDistance = 91f;
            UpdateCameraTransform();
            RefreshSceneDetail(int.MaxValue);
            _cityRenderer.RebuildDirtyChunks(int.MaxValue);
            _buildingRenderer.RebuildDirtyChunks(int.MaxValue);
            for (int i = 0; i < 32; i++) _overlays.UpdateZoneBuild();
            yield return null;
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("frontage-zoning-available.png");
            RoadPoint firstPlot = pose.Center - pose.Facing.Right * 3f - pose.Facing * 2f;
            RoadPoint lastPlot = pose.Center + pose.Facing.Right * 4f;
            SampleDeepZone(new Vector2Int((int)firstPlot.X, (int)firstPlot.Z));
            SampleDeepZone(new Vector2Int((int)lastPlot.X, (int)lastPlot.Z));
            StageBuild(PendingBuild.Stroke);
            CheckReview(_confirmBuild.interactable && _zoneBrushPlan.Count > 0 && _constructionGhostRenderer.enabled,
                "zone brush did not stage road-aligned parcels");
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("frontage-zoning-paint.png");
            var placed = _zoneBrushPlan[0];
            _confirmBuild.onClick.Invoke();
            CheckReview(_city.GetCell(placed.X, placed.Z).IsPlannedZone &&
                _city.GetCell(placed.X, placed.Z).Roadside.Equals(placed.Frontage),
                "zoning changed the parcel shown in the brush preview");
            SelectTool(BuildTool.Pan);
            foreach (bool reverse in new[] { false, true })
            {
                var motion = CaptureJunctionMotion(junction, branch, start, end, reverse);
                while (true)
                {
                    try { if (!motion.MoveNext()) break; }
                    catch (Exception error) { Debug.LogException(error); Application.Quit(1); yield break; }
                    yield return motion.Current;
                }
            }
            for (int i = 0; i < 3; i++)
            {
                var snapping = CaptureRoadSnapTargets(i);
                while (true)
                {
                    try { if (!snapping.MoveNext()) break; }
                    catch (Exception error) { Debug.LogException(error); Application.Quit(1); yield break; }
                    yield return snapping.Current;
                }
            }
            MeasureDenseJunctions();
            var roadEnds = CaptureRoadEndEvidence();
            while (true)
            {
                try { if (!roadEnds.MoveNext()) break; }
                catch (Exception error) { Debug.LogException(error); Application.Quit(1); yield break; }
                yield return roadEnds.Current;
            }
            try
            {
                Vector2Int site = PrepareReviewSite();
                Vector2Int first = site + Vector2Int.one;
                Vector2Int last = site + new Vector2Int(5, 3);
                _camTarget = new Vector3((site.x + 3.5f) * CellSize, WorldTerrain.SurfaceY(first.x, first.y),
                    (site.y + 1.5f) * CellSize);
                UpdateCameraTransform();
                SelectTool(WorldTerrain.Tier(first.x, first.y) == 3 ? BuildTool.LowerTerrain : BuildTool.RaiseTerrain);
                _terrainBrushCircle = false;
                AddTerraformRectangle(first, last);
                BeginTerrainSelection();
                RefreshTerrainSelection();
                CheckReview(_confirmBuild.interactable && _terrainLabel.text.EndsWith(" m", StringComparison.Ordinal) &&
                    _terrainDeltaText.text.EndsWith(" m", StringComparison.Ordinal), "terrain heights did not use meters");
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("terrain-metric.png");
            CancelBuildReview();
            Debug.Log("XCITY_FRONTAGE_BUILD brush=pass drag=pass keepPose=pass material=pass");
            Debug.Log("XCITY_FREE_STREET offGrid=pass junction=pass roadside=pass liveSnap=pass");
            Application.Quit();
        }

        private IEnumerator CaptureRoadSnapTargets(int zoom)
        {
            Vector2Int site = PrepareReviewSite(22, 18);
            var center = new RoadPoint(site.x + 12.5f, site.y + 8.56f);
            var along = new RoadPoint(1f, .19f).Unit;
            var across = along.Right * -1f;
            var offset = across * (zoom == 1 ? 2.25f : 1.65f);
            var near = RoadSegment.FromBend(center - along * 8f, center + along * 8f, RoadType.Street, 0f);
            var far = RoadSegment.FromBend(center + offset - along * 8f, center + offset + along * 8f, RoadType.Street, 0f);
            CheckReview(_city.TryBuildSliderRoad(near), "first parallel street placement failed");
            CheckReview(_city.TrySetCell(site.x + 12, site.y + 7, CellType.CivicService, BuildingModel.FireStationSmall), "road snap station placement failed");
            CheckReview(_city.TryBuildSliderRoad(far), "second parallel street placement failed");
            int nearId = _city.SegmentAt((int)center.X, (int)center.Z);
            RoadPoint farPoint = center + offset;
            int farId = _city.SegmentAt((int)farPoint.X, (int)farPoint.Z);
            CheckReview(nearId != 0 && farId != 0 && nearId != farId, "road snap fixture needs two distinct segments");
            _camTarget = new Vector3((center.X + .25f) * CellSize, WorldTerrain.SurfaceY(site.x, site.y),
                (center.Z + .6f) * CellSize);
            _camDistance = 54f + 26f * zoom;
            _camPitch = 72f;
            UpdateCameraTransform();
            RefreshSceneDetail(int.MaxValue);
            _cityRenderer.RebuildDirtyChunks(int.MaxValue);
            _buildingRenderer.RebuildDirtyChunks(int.MaxValue);
            _activeRoadType = RoadType.Street;
            SelectTool(BuildTool.Road);
            Canvas.ForceUpdateCanvases();
            FitBuildBar();
            var start = center + across * 4.7f;
            CheckReview(_city.TrySnapBuildingEntrance(center, start, .75f, out _),
                "road snap fixture needs a competing driveway");
            var branchOrigin = ScreenPoint(start);
            BeginGesture(branchOrigin);
            EndGesture(branchOrigin);
            BeginGesture(ScreenPoint(start - across * .35f));
            ContinueGesture(ScreenPoint(center + across * .03f));
            CheckTarget(nearId, "road should beat its nearby driveway");
            CheckReview(_roadJoinDegrees == 90, "perpendicular streets did not show a right angle");
            CheckReview(_roadMeasurements.text.Contains(" m ·") &&
                _roadMeasurements.text.Contains("Dốc"), "the road preview did not use metric length");
            ContinueGesture(ScreenPoint(center + along * .10f + across * .03f));
            CheckReview(_roadRightAngleHeld && _roadJoinDegrees == 90 && _streetEnd.HasValue &&
                (_streetEnd.Value - center).LengthSquared < .0001f, "the join did not hold 90 degrees when dragged nearby");
            if (zoom == 1)
            {
                yield return new WaitForEndOfFrame();
                WriteUiKitPreviewFrame("street-snap-90.png");
            }
            RoadPoint shifted = center + along * .65f;
            ContinueGesture(ScreenPoint(shifted + across * .05f));
            CheckTarget(nearId, "sliding lost the selected street");
            CheckReview(!_roadRightAngleHeld && _roadJoinDegrees < 90 &&
                _streetEnd.HasValue && (_streetEnd.Value - shifted).LengthSquared < .001f,
                "moving deliberately did not release the right angle and slide along the street");
            // At close zoom the two streets can be farther apart than the release radius.
            Vector2 snappedScreen = ScreenPoint(shifted);
            RoadPoint between = offset * .5f;
            while ((ScreenPoint(shifted + between) - snappedScreen).magnitude > 18f * Screen.height / 720f)
                between *= .8f;
            ContinueGesture(ScreenPoint(shifted + between));
            CheckTarget(nearId, "snap flickered while dragging toward the other street");
            ContinueGesture(ScreenPoint(shifted + offset - across * .03f));
            CheckTarget(farId, "drag did not deliberately switch to the other street");
            if (zoom == 1)
            {
                yield return new WaitForEndOfFrame();
                WriteUiKitPreviewFrame("street-snap-far.png");
            }
            ContinueGesture(ScreenPoint(shifted + across * .05f));
            CheckTarget(nearId, "drag did not switch back to the first street");
            if (zoom == 1)
            {
                yield return new WaitForEndOfFrame();
                WriteUiKitPreviewFrame("street-snap-near.png");
            }
            var previewEnd = _streetEnd;
            EndGesture(ScreenPoint(shifted + across * .05f));
            CheckTarget(nearId, "release changed the selected street");
            CheckReview(_pendingBuild == PendingBuild.Curve && _confirmBuild.interactable && _streetEnd.Equals(previewEnd),
                "release changed or invalidated the shown join");
            int straightAngle = _roadJoinDegrees;
            _roadBendSlider.value = 1f;
            var bent = new RoadArc(RoadCurve(_roadAnchor.Value, _curvePreviewEnd.Value));
            bent.Sample(bent.Length, out var approach);
            int expected = Mathf.RoundToInt(Mathf.Acos(Mathf.Clamp01(Mathf.Abs(RoadPoint.Dot(approach, along)))) * Mathf.Rad2Deg);
            CheckReview(_roadJoinDegrees == expected && _roadJoinDegrees != straightAngle && _streetEnd.Equals(previewEnd),
                "curving the branch did not update its tangent angle at the same join");
            _roadBendSlider.value = 0f;
            CheckReview(_roadJoinDegrees == straightAngle, "resetting curvature did not restore the original angle");
            int segments = _city.RoadSegments.Count;
            _confirmBuild.onClick.Invoke();
            CheckReview(_city.RoadSegments.Count == segments + 1 && !_roadSnapHighlight.gameObject.activeSelf &&
                !_roadJoinAngle.gameObject.activeSelf, "confirm did not build the shown road and clear its guides");
            var anchor = RoadPlacementCell(start);
            var destination = RoadPlacementCell(center - along * 5f);
            var route = new System.Collections.Generic.List<int>();
            CheckReview(_city.Roads.TryFindPath(anchor.x, anchor.y, destination.x, destination.y, route),
                "built branch has no driving route to the selected street");
            ClearRoadAnchor();
            Debug.Log($"XCITY_STREET_SNAP zoom={zoom} driveway=pass slide=pass hold=pass switch=pass release=pass route=pass angle=pass rightAngle=pass");

            Vector2 ScreenPoint(RoadPoint p)
            {
                CheckReview(TryRoadSnapScreenPoint(p, out var screen) && !IsPointerOverUI(screen), "road snap point is behind the HUD");
                return screen;
            }

            void CheckTarget(int id, string issue) => CheckReview(_roadSnap == RoadSnap.Centerline &&
                _roadSnapTarget.Segment == id && _roadSnapHighlight != null && _roadSnapHighlight.gameObject.activeSelf &&
                _roadJoinAngle != null && _roadJoinAngle.gameObject.activeSelf,
                $"{issue} at zoom {zoom} (snap={_roadSnap}, segment={_roadSnapTarget.Segment}, expected={id})");
        }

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
                Vector2 start = ReviewScreen(site);
                BeginGesture(start);
                EndGesture(start);
                BeginGesture(start);
                EndGesture(start);
                CheckReview(!_streetAnchor.HasValue, "tapping the anchor did not end the road chain");
                BeginGesture(start);
                EndGesture(start);
                var anchor = _streetAnchor;
                BeginGesture(ReviewScreen(site + Vector2Int.up));
                ContinueGesture(ReviewScreen(site + 5 * Vector2Int.right));
                CheckReview(anchor.HasValue && _streetAnchor.Equals(anchor) &&
                    _pendingBuild == PendingBuild.None && _constructionGhostRenderer.enabled && _city.Money == money,
                    "swipe moved the anchor or built the preview");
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
                WriteUiKitPreviewFrame("swipe-road.png");
                EndGesture(ReviewScreen(site + 5 * Vector2Int.right));
                CheckReview(_pendingBuild == PendingBuild.Curve && _confirmBuild.interactable &&
                    _roadBendSlider.gameObject.activeInHierarchy && _roadBendSlider.value == 0f &&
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

                ClearRoadAnchor();
                for (int i = 0; i <= 6; i++)
                    CheckReview(_city.TrySetCell(site.x + i, site.y, CellType.Road), "could not place the south street");
                for (int i = 1; i <= 4; i++)
                    CheckReview(_city.TrySetCell(site.x + 4, site.y + i, CellType.Road), "could not place the east street");
                money = _city.Money;
                SelectTool(BuildTool.PowerPlant);
                _activeBuildingModel = BuildingModel.DieselPlant;
                Vector2 spot = ReviewScreen(site + new Vector2Int(2, 1));
                BeginGesture(spot);
                EndGesture(spot);
                CheckReview(_pendingBuild == PendingBuild.RoadsideStation && _confirmBuild.interactable &&
                    _constructionGhostRenderer.enabled && _city.Money == money, "building not staged");
                var alternate = _alternateFrontage;
                CheckReview(alternate.Exists && _adjustBuild.gameObject.activeSelf, "second street frontage not offered");
                _adjustBuild.onClick.Invoke();
                CheckReview(_quotedStation.Equals(alternate) && _city.Money == money, "rotation did not select the alternate road");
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
                var pose = _quotedStation;
                _confirmBuild.onClick.Invoke();
                int anchor = pose.anchorPlusOne - 1;
                var cell = _city.GetCell(anchor / GridSize, anchor % GridSize);
                CheckReview(cell.Model == BuildingModel.DieselPlant && cell.Roadside.Equals(pose) && _city.Money < money,
                    "confirmed building did not match its preview");
                CheckReview(_city.TryUndoBuild() && _city.Money == money, "building did not undo in one step");
                Debug.Log($"XCITY_BUILD_REVIEW {Screen.width}x{Screen.height} cancel=ok confirm=ok undo=ok swipe=preview rotation=ok");
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }

            IEnumerator logistics = CaptureLogisticsBuildReview();
            while (true)
            {
                try
                {
                    if (!logistics.MoveNext()) break;
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    Application.Quit(1);
                    yield break;
                }
                yield return logistics.Current;
            }
            Application.Quit();
        }

        private IEnumerator CaptureLogisticsBuildReview()
        {
            Vector2Int site = PrepareReviewSite(width: 14, depth: 10) + new Vector2Int(2, 2);
            Vector2Int station = site + 3 * Vector2Int.right;
            Vector2Int road = station + 2 * Vector2Int.up;
            CheckReview(_city.TrySetCell(road.x, road.y, CellType.Road), "station access road failed");
            int money = _city.Money;
            FocusLogisticsReview(station, 36f, 24f);
            yield return null;

            StageLogisticsReview(BuildTool.CivicService, BuildingModel.RailStation, station);
            CheckReview(_pendingBuild == PendingBuild.Building && _confirmBuild.interactable &&
                _constructionGhostMesh.bounds.size.x >= 3 * CellSize && _constructionGhostMesh.bounds.size.y > 2f &&
                _city.Money == money && _city.GetCell(station.x, station.y).Type == CellType.Empty, "passenger station ghost");
            int passengerVertices = _constructionGhostMesh.vertexCount;
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("confirm-passenger-station.png");
            CancelBuildReview();
            CheckReview(!_constructionGhostRenderer.enabled && _city.Money == money, "station cancel left a ghost or charged money");
            StageLogisticsReview(BuildTool.CivicService, BuildingModel.RailStation, station);
            _confirmBuild.onClick.Invoke();
            CheckReview(_city.GetCell(station.x, station.y).RailStationLayout == 1 && _city.TryUndoBuild() &&
                _city.Money == money, "passenger station confirm/undo");

            StageLogisticsReview(BuildTool.RailFreightStation, BuildingModel.RailStation, station);
            CheckReview(_confirmBuild.interactable && _constructionGhostMesh.vertexCount > passengerVertices &&
                _city.Money == money, "freight station needs its own model");
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("confirm-freight-station.png");
            _confirmBuild.onClick.Invoke();
            CheckReview(_city.GetCell(station.x, station.y).RailStationLayout == 2, "freight station confirmation");
            int freightMoney = _city.Money;
            FocusLogisticsReview(site + Vector2Int.right, 43f, 22f);
            yield return null;

            StageLogisticsReview(BuildTool.RailYard, BuildingModel.Default, site);
            VerifyYardGhost(site, 2, freightMoney);
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("confirm-rail-yard.png");
            CancelBuildReview();
            CheckReview(!_constructionGhostRenderer.enabled && _city.Money == freightMoney, "rail yard cancel left a ghost");
            StageLogisticsReview(BuildTool.RailYard, BuildingModel.Default, site);
            _confirmBuild.onClick.Invoke();
            CheckReview(_city.GetCell(site.x, site.y).Type == CellType.RailYard && _city.TryUndoBuild() &&
                _city.Money == freightMoney, "rail yard confirm/undo");

            var port = BuildMarinePreview(BuildingModel.CargoPort, freight: true);
            int px = port.Anchor / GridSize, pz = port.Anchor % GridSize;
            var lot = _city.GetBuildingLot(px, pz);
            Vector2Int? portYard = null;
            for (int x = lot.MinX - CitySimulation.PortYardSize; x <= lot.MaxX + 1 && !portYard.HasValue; x++)
            for (int z = lot.MinZ - CitySimulation.PortYardSize; z <= lot.MaxZ + 1 && !portYard.HasValue; z++)
            {
                _city.PortYardOwners(x, z, _containerYardOwners);
                if (_containerYardOwners.Contains(port.Anchor)) portYard = new Vector2Int(x, z);
            }
            CheckReview(portYard.HasValue, "no port yard preview site");
            site = portYard.Value;
            money = _city.Money;
            FocusLogisticsReview(site + Vector2Int.one, 57f, port.Yaw);
            yield return null;

            StageLogisticsReview(BuildTool.PortYard, BuildingModel.Default, site);
            VerifyYardGhost(site, CitySimulation.PortYardSize, money);
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("confirm-port-yard.png");
            _confirmBuild.onClick.Invoke();
            CheckReview(_city.GetCell(site.x, site.y).Type == CellType.PortYard && _city.TryUndoBuild() &&
                _city.Money == money && !_constructionGhostRenderer.enabled, "port yard confirm/undo");

            Debug.Log($"XCITY_LOGISTICS_BUILD_REVIEW {Screen.width}x{Screen.height} passenger=ok freight=ok railYard=ok portYard=ok cancel=ok undo=ok");
        }

        private void StageLogisticsReview(BuildTool tool, BuildingModel model, Vector2Int anchor)
        {
            SelectTool(tool);
            _activeBuildingModel = model;
            Vector2 spot = ReviewScreen(anchor);
            CheckReview(!IsPointerOverUI(spot), "logistics tool point hidden by HUD");
            BeginGesture(spot);
            EndGesture(spot);
        }

        private void VerifyYardGhost(Vector2Int anchor, int size, int money)
        {
            Vector3 bounds = _constructionGhostMesh.bounds.size;
            CheckReview(_pendingBuild == PendingBuild.Yard && _confirmBuild.interactable &&
                _constructionGhostRenderer.enabled && Mathf.Abs(bounds.x - size * CellSize) < .01f &&
                Mathf.Abs(bounds.z - size * CellSize) < .01f && bounds.y > .1f &&
                _city.GetCell(anchor.x, anchor.y).Type == CellType.Empty && _city.Money == money, "yard ghost or staged quote");
        }

        private void FocusLogisticsReview(Vector2Int anchor, float distance, float yaw)
        {
            _camTarget = new Vector3((anchor.x + .5f) * CellSize, WorldTerrain.SurfaceY(anchor.x, anchor.y),
                (anchor.y + .5f) * CellSize);
            _camPitch = 61f;
            _camDistance = distance;
            _camYaw = yaw;
            UpdateCameraTransform();
            RefreshSceneDetail(int.MaxValue);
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
#endif
