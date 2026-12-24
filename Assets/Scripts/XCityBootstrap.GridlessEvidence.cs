#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static void SubmitToolPreview(UnityEngine.UIElements.VisualElement control)
        {
            using var submit = UnityEngine.UIElements.NavigationSubmitEvent.GetPooled();
            submit.target = control;
            control.SendEvent(submit);
        }

        private IEnumerator CaptureToolReviewPreview(string screen)
        {
            Application.runInBackground = true;
            Application.logMessageReceived += StopOnException;
            var scene = RestoredCityV2.Create(MapSpec.Classic, sandbox: true);
            var origin = scene.Terrain.StartPosition;
            var from = Point(-28, 52);
            var to = Point(28, 52);
            var edgeId = scene.Roads.AddEdge(scene.Roads.AddNode(from), scene.Roads.AddNode(to),
                CubicBezier3D.Line(from, to), RoadKind.Street);
            TryEnterV2(scene, 0, "Tool review", false);
            _simSpeed = 0f;
            _camTarget = RoadRibbonRenderer.Vector((from + to) * .5f);
            _camDistance = 140f;
            _camPitch = 68f;
            _camYaw = 0f;
            _dayNight.SetMode(LightingMode.Day);
            UpdateCameraTransform();
            DrawWorldV2();
            yield return new WaitForEndOfFrame();

            ToolReview review;
            if (screen == "road")
            {
                SelectTool(BuildTool.Road);
                _activeRoadType = RoadType.Street;
                // Keep the second tap on the open side of the bottom-right review.
                Tap(Point(25, 30));
                if (!_waitingForEndV2 || !_reviewV2.Open || _reviewV2.Confirm.enabledSelf)
                    throw new InvalidOperationException("Picking a road anchor did not show the height controls.");
                yield return null;
                yield return new WaitForEndOfFrame();
                if (Shown(_cameraCluster))
                    throw new InvalidOperationException("The road anchor left the camera controls visible.");
                Tap(Point(-25, 30));
                review = _reviewV2;
            }
            else if (screen == "road-edit")
            {
                if (!scene.Roads.TryGetEdge(edgeId, out var edge))
                    throw new InvalidOperationException("The road edit fixture has no road.");
                InspectV2(CityWorldV2.Flat((from + to) * .5f));
                SubmitToolPreview(_infoTabButtons[1]);
                OpenRoadEditV2(edge);
                review = _roadEditV2;
                CycleRoadEditKindV2();
            }
            else if (screen == "route")
            {
                SelectTool(BuildTool.BusRoute);
                Tap(Point(-17, 52));
                if (_routeStopsV2.Count != 1 || _routeReviewV2.Confirm.enabledSelf)
                    throw new InvalidOperationException($"First bus stop did not leave the route awaiting another: count={_routeStopsV2.Count}.");
                Tap(Point(17, 52));
                if (_routeStopsV2.Count != 2)
                    throw new InvalidOperationException($"Second bus stop did not extend the route: count={_routeStopsV2.Count}.");
                review = _routeReviewV2;
            }
            else
            {
                SelectTool(BuildTool.WaterPipe);
                Tap(Point(-18, 52));
                if (!_waitingForEndV2 || !Shown(_cancelAnchorV2))
                    throw new InvalidOperationException("The pipe tool did not keep the first anchor.");
                yield return null;
                yield return new WaitForEndOfFrame();
                if (Shown(_cameraCluster))
                    throw new InvalidOperationException("The pipe anchor left the camera controls visible.");
                Tap(Point(18, 52));
                review = _siteReviewV2;
            }

            yield return null;
            yield return new WaitForEndOfFrame();
            if (review == null || !review.Open || !review.Confirm.enabledSelf)
                throw new InvalidOperationException($"The {screen} quote cannot be confirmed.");
            if (Shown(_cameraCluster))
                throw new InvalidOperationException($"The {screen} review left the camera controls visible.");
            Rect bounds = review.Root.worldBound;
            if (screen == "road-edit")
            {
                // Docked in the inspector's scroll view: it may run past the screen, so only check its parent and footer.
                Rect footer = review.ActionsRow.worldBound;
                if (!_infoOpen || !Shown(_infoPanel) || !_infoPanel.Contains(review.Root) ||
                    bounds.width <= 0f || bounds.height <= 0f ||
                    footer.yMin < bounds.yMin || footer.yMax > bounds.yMax + .5f)
                    throw new InvalidOperationException($"Road edit {bounds}, footer {footer} is not docked in the inspector.");
            }
            else
            {
                if (bounds.width <= 0f || bounds.height <= 0f || !Shown(_dockRow) ||
                    bounds.Overlaps(_dockRow[0].worldBound))
                    throw new InvalidOperationException($"The {screen} panel {bounds} covers the dock {_dockRow[0].worldBound}.");
                Rect safe = _ui.Safe.worldBound;
                if (bounds.xMin < safe.xMin || bounds.yMin < safe.yMin || bounds.xMax > safe.xMax || bounds.yMax > safe.yMax)
                    throw new InvalidOperationException($"The {screen} panel leaves the safe area.");
            }
            WriteUiKitPreviewFrame(screen + "-review.png");
            SubmitToolPreview(review.Cancel);
            if (screen == "road-edit")
            {
                // The docked panel stays with the inspector; Cancel only reverts the pending edit.
                if (!review.Open || !scene.Roads.TryGetEdge(edgeId, out var kept) || _editKindV2 != kept.Kind)
                    throw new InvalidOperationException("Cancelling the road edit did not revert its pending kind.");
            }
            else if (review.Open || _startV2.HasValue || _routeStopsV2.Count != 0)
                throw new InvalidOperationException($"Cancelling the {screen} quote kept its selection.");

            yield return null;
            yield return new WaitForEndOfFrame();
            if (screen != "road-edit" && !Shown(_cameraCluster))
                throw new InvalidOperationException($"Closing the {screen} review did not restore the camera controls.");
            if (screen == "pipe")
            {
                SelectTool(BuildTool.WaterSource);
                ReviewWaterSourceV2(CityWorldV2.Flat(Point(-18, 35)));
                yield return null;
                yield return new WaitForEndOfFrame();
                if (!_waterSourceReviewV2.Open || Shown(_cameraCluster))
                    throw new InvalidOperationException("The water source review did not hide the camera controls.");
                SelectTool(BuildTool.Pan);
                yield return null;
                yield return new WaitForEndOfFrame();
                if (_waterSourceReviewV2.Open || !Shown(_cameraCluster))
                    throw new InvalidOperationException("Changing tools did not close the water source review and restore the camera controls.");
            }
            Application.logMessageReceived -= StopOnException;
            Application.Quit();

            Vec3 Point(float dx, float dz)
            {
                float x = origin.X + dx, z = origin.Z + dz;
                return new Vec3(x, scene.Terrain.SampleHeight(x, z), z);
            }

            void Tap(Vec3 point)
            {
                Vector2 position = _cam.WorldToScreenPoint(RoadRibbonRenderer.Vector(point));
                if (IsPointerOverUI(position))
                    throw new InvalidOperationException($"The {screen} fixture point {position} falls on the HUD.");
                BeginWorldGestureV2(position);
                EndWorldGestureV2(position);
            }

            void StopOnException(string message, string stack, LogType type)
            {
                if (type == LogType.Exception) Application.Quit(1);
            }
        }

        private IEnumerator CaptureGridlessCity()
        {
            Application.runInBackground = true;
            bool saveEvidence = HasTerrainArg("-xcityGridlessSaveEvidence");
            if (HasTerrainArg("-xcityCampuses"))
            {
                Application.logMessageReceived += QuitOnCaptureException;
                yield return CampusEvidence();
                Application.logMessageReceived -= QuitOnCaptureException;
                Debug.Log("XCITY_CAMPUS_EVIDENCE pass");
                Application.Quit();
                yield break;
            }
            if (HasTerrainArg("-xcityClimateEvidence"))
            {
                Application.logMessageReceived += QuitOnCaptureException;
                yield return ClimateEvidence();
                Application.logMessageReceived -= QuitOnCaptureException;
                Debug.Log("XCITY_CLIMATE_EVIDENCE pass");
                Application.Quit();
                yield break;
            }
            if (HasTerrainArg("-xcityMap5kBorders"))
            {
                Application.logMessageReceived += QuitOnCaptureException;
                CheckBackdropWithAlternatingShore();
                yield return Map5kBorderEvidence();
                Application.logMessageReceived -= QuitOnCaptureException;
                Debug.Log("XCITY_MAP_5K_EVIDENCE pass");
                Application.Quit();
                yield break;
            }
            bool backdropOnly = HasTerrainArg("-xcityBackdropOnly");
            if (backdropOnly || HasTerrainArg("-xcityMapsAndRivers"))
            {
                Application.logMessageReceived += QuitOnCaptureException;
                yield return MapBackdropEvidence();
                if (!backdropOnly) yield return MapFeatureEvidence();
                Application.logMessageReceived -= QuitOnCaptureException;
                Debug.Log(backdropOnly ? "XCITY_BACKDROP_EVIDENCE pass" : "XCITY_MAP_EVIDENCE pass");
                Application.Quit();
                yield break;
            }
            if (HasTerrainArg("-xcityStreamlinedTools"))
            {
                Application.logMessageReceived += QuitOnCaptureException;
                yield return StreamlinedTools();
                Application.logMessageReceived -= QuitOnCaptureException;
                Application.Quit();
                yield break;
            }
            if (HasTerrainArg("-xcityDeviceFeedback"))
            {
                yield return DeviceEvidence();
                Application.Quit();
                yield break;
            }
            Application.logMessageReceived += QuitOnCaptureException;
            var asset = Resources.Load<TextAsset>("XCityDemoCityV2");
            var snapshot = JsonUtility.FromJson<CitySnapshotV2>(asset.text);
            var load = CitySnapshotV2.Restore(snapshot, out var city);
            if (load != SnapshotLoadResult.Success)
                throw new InvalidOperationException($"Unity JsonUtility could not restore the V2 demo: {load}.");
            // Match the population bounds used by the Lăng Cô V7 generator and acceptance tests.
            if (city.Economy.Population < 10_491 || city.Economy.Population > 13_113 || city.Terrain.TerrainTileId != "lang-co")
                throw new InvalidOperationException($"Unexpected V2 demo: population {city.Economy.Population}, terrain {city.Terrain.TerrainTileId}.");
            var canonical = JsonUtility.ToJson(CitySnapshotV2.Capture(city));
            if (CitySnapshotV2.Restore(JsonUtility.FromJson<CitySnapshotV2>(canonical), out var clone) != SnapshotLoadResult.Success ||
                canonical != JsonUtility.ToJson(CitySnapshotV2.Capture(clone)))
                throw new InvalidOperationException("Unity snapshot round trip changed the city.");
            TryEnterV2(city, 0, "V2 preview", false);
            _simSpeed = 0;
            yield return CaptureSize(1280, 590, "v2-phone");
            yield return CaptureSize(1120, 840, "v2-tablet");
            ToggleBudget();
            yield return CaptureSize(1120, 840, "v2-budget");
            ShowBudgetTab(policies: true);
            if (_policyIds.Count > 0)
            {
                var manager = city.Districts;
                manager.TryGetSummary(_selectedPolicyDistrict, out var districtBefore);
                TogglePolicy(0);
                if (!manager.TryGetSummary(_selectedPolicyDistrict, out var changed) ||
                    changed.PolicyFlags != (districtBefore.PolicyFlags ^ (uint)Policies[0]))
                    throw new InvalidOperationException("The district policy toggle did not update V2.");
                TogglePolicy(0);
            }
            yield return CaptureSize(1120, 840, "v2-district-policies");
            ShowStatisticsTab();
            yield return CaptureSize(1120, 840, "v2-statistics");
            ToggleBudget();

            foreach (var group in _buildGroups)
            {
                foreach (var category in group.Categories)
                    CheckCardsVisible(category);
            }
            CheckCardsVisible(_overlayCategory);
            yield return CaptureSize(1280, 590, "v2-overlay-tools-phone");
            yield return CaptureSize(1120, 840, "v2-overlay-tools-tablet");

            int checkedOverlays = 0;
            bool checkedOreSurvey = false;
            for (int i = 0; i < _overlayCategory.Options.Length; i++)
            {
                var option = _overlayCategory.Options[i];
                if (option.WorldMap || option.Overlay == CityOverlayMode.None) continue;
                if (option.Overlay == CityOverlayMode.OreSurvey)
                {
                    if (!_overlayCategory.Cards[i].Button.enabledSelf)
                        throw new InvalidOperationException("The real-terrain demo disabled the ore survey.");
                    checkedOreSurvey = true;
                }
                PickBuildOption(_overlayCategory, option);
                if (_worldV2.Overlay != option.Overlay)
                    throw new InvalidOperationException($"Could not select V2 overlay {option.Name}.");
                yield return null;
                checkedOverlays++;
            }
            if (checkedOverlays != 15 || !checkedOreSurvey)
                throw new InvalidOperationException($"Expected 15 selectable overlays including the ore survey, saw {checkedOverlays} and {checkedOreSurvey}.");
            SetBuildBarOverlay(CityOverlayMode.None);
            var railMenu = _buildGroups[0].Categories[2];
            OpenBuildPicker(railMenu);
            yield return CaptureSize(1280, 590, "v2-transport-tools-phone");
            yield return CaptureSize(1120, 840, "v2-transport-tools");
            CloseBuildPicker();

            OpenWorldMap();
            if (!WorldMapOpen || _worldMapTexture == null)
                throw new InvalidOperationException("V2 regional map did not open.");
            yield return CaptureSize(1120, 840, "v2-regional-map");
            CloseWorldMap();

            // The construction and undo fixtures use their own site so their results do not depend on the demo's layout.
            var workTerrain = new ContinuousHeightmap(641, 8);
            var workRoads = new RoadNetworkV2(workTerrain.WorldSize);
            var workDistricts = new DistrictManagerV2(workTerrain.WorldSize);
            var workBuildings = new BuildingManagerV2(workRoads, workTerrain, 120_000, districts: workDistricts);
            city = new RestoredCityV2(new CityEconomyV2(workBuildings), MapSpec.Classic,
                new RailNetworkV2(workTerrain.WorldSize), null, null, default);
            TryEnterV2(city, 0, "V2 construction evidence", false);
            _simSpeed = 0;
            Vec2 Site(float x, float z) => new Vec2(x, z);
            Vec3 GroundAtSite(float x, float z)
            {
                var point = Site(x, z);
                return new Vec3(point.X, city.Terrain.SampleHeight(point.X, point.Z), point.Z);
            }

            var start = GroundAtSite(810, 1290);
            var end = GroundAtSite(965, 1310);
            SelectTool(BuildTool.Road);
            _gestureToolV2 = _activeTool;
            _activeRoadType = RoadType.Street;
            ToggleRoadSnap();
            var freePoint = SnapRoadV2(start);
            if (freePoint.Kind != RoadSnapKind.None || Vec3.DistanceSq(freePoint.Position, start) != 0)
                throw new InvalidOperationException("Disabling road snap changed the cursor position.");
            ToggleRoadSnap();
            _startV2 = start;
            _endV2 = end;
            _bendV2 = .13f;
            RequoteRoadV2();
            if (_roadPlanV2?.IsValid != true) throw new InvalidOperationException($"V2 road quote failed: {_roadPlanV2?.Failure}");
            ShowRoadReviewV2();
            _camTarget = RoadRibbonRenderer.Vector(GroundAtSite(890, 1320));
            _camDistance = 80;
            UpdateCameraTransform();
            yield return CaptureSize(1280, 590, "v2-road-review-phone");
            yield return CaptureSize(1120, 840, "v2-road-review");
            var roadMiddle = CityWorldV2.Flat(_roadPlanV2.NewEdges[0].Evaluate(.5f));
            int before = city.Roads.EdgeCount;
            int cash = city.Economy.Money;
            SelectTool(BuildTool.Pan);
            if (_ghostV2 != null || _roadPlanV2 != null || _reviewV2.Open ||
                city.Roads.EdgeCount != before || city.Economy.Money != cash)
                throw new InvalidOperationException("Changing tools did not discard the road preview.");
            SelectTool(BuildTool.Road);
            _gestureToolV2 = BuildTool.Road;
            _startV2 = start;
            _endV2 = end;
            _bendV2 = .13f;
            RequoteRoadV2();
            ShowRoadReviewV2();
            int roadCost = _roadPlanV2.EstimatedCost;
            SubmitToolPreview(_reviewV2.Confirm);
            if (city.Roads.EdgeCount <= before || city.Economy.Money != cash - roadCost)
                throw new InvalidOperationException("V2 build review did not commit at the quoted price.");
            yield return CaptureSize(1280, 590, "v2-road-built-phone");
            yield return CaptureSize(1120, 840, "v2-road-built-tablet");
            UndoBuild();
            if (city.Roads.EdgeCount != before || city.Economy.Money != cash)
                throw new InvalidOperationException("V2 road undo did not restore the road network and balance.");
            yield return CaptureSize(1280, 590, "v2-road-undo-phone");
            yield return CaptureSize(1120, 840, "v2-road-undo-tablet");
            if (!_worldV2.RedoBuild() || city.Roads.EdgeCount <= before || city.Economy.Money != cash - roadCost)
                throw new InvalidOperationException("V2 road redo did not restore the road network and price.");
            yield return CaptureSize(1120, 840, "v2-road-redo");
            SelectTool(BuildTool.Rail);
            _gestureToolV2 = BuildTool.Rail;
            _startV2 = GroundAtSite(810, 1370);
            _endV2 = GroundAtSite(965, 1370);
            int trackCount = city.Rails.Edges.Count, trackCash = city.Economy.Money;
            ShowRailReviewV2();
            if (!_railReviewV2.Confirm.enabledSelf || city.Rails.Edges.Count != trackCount || city.Economy.Money != trackCash)
                throw new InvalidOperationException("Rail preview changed the network or balance.");
            yield return CaptureSize(1120, 840, "v2-rail-review");
            SubmitToolPreview(_railReviewV2.Confirm);
            int railCharge = RailNetworkV2.TrackCost(155);
            if (city.Rails.Edges.Count != trackCount + 1 || city.Economy.Money != trackCash - railCharge ||
                !_worldV2.UndoTerrain() || city.Rails.Edges.Count != trackCount || city.Economy.Money != trackCash ||
                !_worldV2.RedoBuild() || city.Rails.Edges.Count != trackCount + 1 || city.Economy.Money != trackCash - railCharge)
                throw new InvalidOperationException("Rail confirm, undo or redo did not reconcile track and money.");
            SelectTool(BuildTool.Pan);
            var point = Site(970, 1320);
            var previous = city.Terrain.SampleHeight(point.X, point.Z);
            int terrainCash = city.Economy.Money;
            var terrainPreview = new TerrainTerraformPreviewBuffer();
            terrainPreview.ComputePreview(city.Terrain, new[] { point }, 14, TerrainTerraformMode.Raise, 0);
            int terrainCharge = city.Economy.TerraformPrice(terrainPreview);
            if (!_worldV2.Terraform(terrainPreview) || city.Economy.Money != terrainCash - terrainCharge)
                throw new InvalidOperationException("V2 continuous terrain did not charge the quoted price.");
            float raised = city.Terrain.SampleHeight(point.X, point.Z);
            if (raised <= previous || !_worldV2.UndoTerrain() ||
                city.Terrain.SampleHeight(point.X, point.Z) != previous || city.Economy.Money != terrainCash ||
                !_worldV2.RedoBuild() || city.Terrain.SampleHeight(point.X, point.Z) != raised ||
                city.Economy.Money != terrainCash - terrainCharge || !_worldV2.UndoTerrain() || city.Economy.Money != terrainCash)
                throw new InvalidOperationException("V2 continuous terrain undo/redo changed the field or funds.");
            SelectTool(BuildTool.CivicService);
            _gestureToolV2 = _activeTool;
            _activeBuildingModel = BuildingModel.SmallPark;
            var parkPoint = GroundAtSite(roadMiddle.X, roadMiddle.Z + 12);
            int buildingCash = city.Economy.Money;
            _camTarget = RoadRibbonRenderer.Vector(parkPoint);
            UpdateCameraTransform();
            var parkScreen = (Vector2)_cam.WorldToScreenPoint(_camTarget);
            BeginWorldGestureV2(parkScreen);
            EndWorldGestureV2(parkScreen);
            if (!_buildPlacementV2.Open) throw new InvalidOperationException("Building panel did not open.");
            if (!_buildPlacementV2.Confirm.enabledSelf || !_buildingGhostV2.activeSelf || city.Economy.Money != buildingCash)
                throw new InvalidOperationException("V2 building preview mutated the city.");
            yield return CaptureSize(1280, 590, "v2-building-preview-phone");
            yield return CaptureSize(1120, 840, "v2-building-preview");
            SubmitToolPreview(_buildPlacementV2.Confirm);
            int parkPrice = BuildingCatalog.Get(BuildingModel.SmallPark).Cost;
            if (_buildingGhostV2.activeSelf || city.Economy.Money != buildingCash - parkPrice ||
                !_worldV2.UndoTerrain() || city.Economy.Money != buildingCash ||
                !_worldV2.RedoBuild() || city.Economy.Money != buildingCash - parkPrice || !_worldV2.UndoTerrain())
                throw new InvalidOperationException("V2 building confirm and undo/redo did not reconcile the price.");
            var placement = city.Buildings.TryPlaceManual(BuildingModel.SmallPark, CityWorldV2.Flat(parkPoint), .23f, 1, out var park);
            if (!placement || !city.Buildings.TryGet(park.BuildingId, out var builtPark) ||
                !_worldV2.FindBuilding(CityWorldV2.Flat(builtPark.Position), out var picked) || picked.Id != park.BuildingId)
                throw new InvalidOperationException("V2 spatial building selection failed.");
            _activeTool = BuildTool.Pan;
            _gestureToolV2 = _activeTool;
            InspectV2(CityWorldV2.Flat(builtPark.Position));
            if (!_infoOpen) throw new InvalidOperationException("V2 inspector did not open for the selected entity.");
            yield return CaptureSize(1120, 840, "inspector-building");
            SubmitToolPreview(_pinControlV2);
            InspectV2(roadMiddle);
            SubmitToolPreview(_pinControlV2);
            if (_inspectBuildingV2 != park.BuildingId) throw new InvalidOperationException("The pinned building was not restored.");
            CloseInfoView();
            InspectV2(roadMiddle);
            if (!city.Roads.TryGetEdge(_inspectRoadV2, out var inspectedRoad) || !_infoOpen ||
                _infoTitle.text != UiText.InspectorRoadTitle(inspectedRoad))
                throw new InvalidOperationException("Road inspector selection failed.");
            yield return CaptureSize(1120, 840, "inspector-road");
            CloseInfoView();
            _activeTool = _gestureToolV2 = BuildTool.Road;
            _startV2 = builtPark.Position;
            _endV2 = builtPark.Position + new Vec3(52, 0, 0);
            _bendV2 = 0;
            RequoteRoadV2();
            ShowRoadReviewV2();
            if (_roadPlanV2?.Failure != RoadBuildFailure.ObstacleBlocked || _reviewV2.Confirm.enabledSelf)
                throw new InvalidOperationException("Expected an obstructed road at the park.");
            yield return CaptureSize(1120, 840, "road-obstructed");
            CancelWorldGestureV2();
            InspectV2(CityWorldV2.Flat(builtPark.Position));
            SubmitToolPreview(_infoMore);
            SubmitToolPreview(_infoRemove);
            if (!Shown(_inspectorDemolitionV2) || !city.Buildings.TryGet(park.BuildingId, out _))
                throw new InvalidOperationException("Demolition skipped confirmation.");
            yield return CaptureSize(1280, 590, "demolition-phone");
            yield return CaptureSize(1120, 840, "demolition-tablet");
            ConfirmInspectorDemolitionV2();
            if (city.Buildings.TryGet(park.BuildingId, out _)) throw new InvalidOperationException("Confirmed demolition did not remove the park.");
            var slots = new System.Collections.Generic.List<V2.EntityId>();
            city.Zones.QuerySlots(new Bounds2D(820, 1290, 985, 1340), slots);
            bool painted = false;
            foreach (var id in slots)
            {
                if (!city.Zones.TryGetSlot(id, out var zone) || zone.Blocked) continue;
                _activeTool = BuildTool.Residential;
                _zoneFillByToolV2[0] = true;
                var categoryBefore = zone.Category;
                if (categoryBefore == ZoneCategory.Residential) continue;
                int zoneCash = city.Economy.Money;
                PaintZoneV2(zone.Footprint.Center);
                CommitZoneStrokeV2();
                city.Zones.TryGetSlot(id, out zone);
                painted = zone.Category == ZoneCategory.Residential;
                if (painted && (!_worldV2.UndoTerrain() || !city.Zones.TryGetSlot(id, out var undone) ||
                    undone.Category != categoryBefore || !_worldV2.RedoBuild() || !city.Zones.TryGetSlot(id, out var redone) ||
                    redone.Category != ZoneCategory.Residential || city.Economy.Money != zoneCash))
                    throw new InvalidOperationException("V2 zoning undo/redo changed the wrong designation or balance.");
                if (painted) break;
            }
            if (!painted) throw new InvalidOperationException("V2 zone brush could not fill a road strip.");
            SelectTool(BuildTool.District);
            _gestureToolV2 = _activeTool;
            _districtPointsV2.AddRange(new[] { Site(805, 1280), Site(984, 1298),
                Site(984, 1370), Site(877, 1350), Site(810, 1360) });
            _camTarget = RoadRibbonRenderer.Vector(GroundAtSite(900, 1328));
            UpdateCameraTransform();
            UpdateDistrictGuideV2();
            ShowSiteReviewV2(UiText.DistrictHint, true, ConfirmPolygonV2);
            yield return CaptureSize(1280, 590, "district-review-phone");
            yield return CaptureSize(1120, 840, "district-review-tablet");
            var at = Site(900, 1328);
            int districtCash = city.Economy.Money;
            ConfirmPolygonV2();
            if (!city.Districts.TryFindDistrictAt(at, out var selected) || !_worldV2.UndoTerrain() ||
                city.Districts.TryGetSummary(selected, out _) || !_worldV2.RedoBuild() ||
                !city.Districts.TryGetSummary(selected, out _) || city.Economy.Money != districtCash)
                throw new InvalidOperationException("V2 polygon confirm and undo/redo failed.");
            Directory.CreateDirectory(SlotDirectory);
            File.WriteAllText(Path.Combine(SlotDirectory, "slot-1.json"), "{");
            ShowMainMenu();
            ShowSlots(false);
            ChooseSaveSlot(1);
            if (_menuDialog == null) throw new InvalidOperationException("Missing legacy slot confirmation.");
            yield return CaptureSize(1120, 840, "legacy-slot");
            PreviewClick(_menuDialogPanel, UiText.DeleteCity);
            if (LegacyStore(1).Exists) throw new InvalidOperationException("Legacy deletion failed.");

            _newMapStyle = MapStyle.Classic;
            _newMapSeed = 0;
            StartNewCity(2, "Kiểm định V2");
            var fresh = _worldV2.City;
            if (ReferenceEquals(city, fresh) || !StoreV2(2).Exists)
                throw new InvalidOperationException("New city was not created in its selected slot.");
            _simSpeed = 0;
            var origin = fresh.Terrain.StartPosition;
            bool built = false;
            for (int step = 0; step < 24 && !built; step++)
            {
                float z = origin.Z + (step % 2 == 0 ? step : -step) * 8;
                Vec3 Ground(float x) => new Vec3(x, fresh.Terrain.SampleHeight(x, z), z);
                var a = Ground(origin.X - 20);
                var b = Ground(origin.X + 20);
                var req = new RoadBuildRequest { Curve = CubicBezier3D.Line(a, b), Kind = RoadKind.Street, Budget = fresh.Economy.Money };
                if (!RoadBuilderV2.QuoteRoad(fresh.Roads, fresh.Terrain, req, out var plan) || !fresh.Economy.TryBuildRoad(plan)) continue;
                _camTarget = new Vector3(origin.X, a.Y, z);
                _camDistance = 45;
                UpdateCameraTransform();
                fresh.Zones.SyncWithRoadNetwork();
                fresh.Zones.QuerySlots(new Bounds2D(origin.X - 30, z - 24, origin.X + 30, z + 24), slots);
                ZoneSlot frontage = default;
                foreach (var id in slots)
                    if (fresh.Zones.TryGetSlot(id, out var lot) && lot.Row == 0 && !lot.Blocked &&
                        lot.Col > 2 && lot.OccupyingBuilding == default)
                    { frontage = lot; break; }
                if (!frontage.Id.IsValid) continue;

                foreach (var category in _buildCategories)
                    foreach (var option in category.Options)
                        if (option.Tool == BuildTool.Residential && option.DeepZoning &&
                            option.PresetZoneDensity == Density.Low)
                            PickBuildOption(category, option);
                if (!UsingDeepZoning || !Shown(_zoneDepthRow))
                    throw new InvalidOperationException("The residential zoning card did not show the auto-zoning controls.");
                _gestureToolV2 = _activeTool;
                _zoneFillByToolV2[0] = false;
                var frontagePoint = frontage.Footprint.Center;
                var towardCamera = Quaternion.Euler(0, _camYaw, 0) * Vector3.back;
                _camTarget = new Vector3(frontagePoint.X, a.Y, frontagePoint.Z) + towardCamera * 12f;
                _camPitch = 66f;
                UpdateCameraTransform();
                PaintZoneV2(frontagePoint);
                if (_zoneSelectionV2.Count != ZoneStripSystem.MaxDepth)
                    throw new InvalidOperationException("The auto-zoning brush did not select the full column.");
                FinishZoneStrokeV2();
                if (!_zoneReviewV2.Confirm.enabledSelf || !fresh.Zones.TryGetSlot(frontage.Id, out var unchanged) ||
                    unchanged.Category != ZoneCategory.None)
                    throw new InvalidOperationException("A zone preview changed live state before confirmation.");
                yield return CaptureSize(1280, 590, "zone-preview-phone");
                yield return CaptureSize(1120, 840, "zone-preview-tablet");
                CancelWorldGestureV2();
                if (!fresh.Zones.TryGetSlot(frontage.Id, out unchanged) || unchanged.Category != ZoneCategory.None)
                    throw new InvalidOperationException("Cancelling a zone preview painted the map.");
                PaintZoneV2(frontagePoint);
                FinishZoneStrokeV2();
                SubmitToolPreview(_zoneReviewV2.Confirm);
                if (!fresh.Zones.TryGetSlot(frontage.Id, out var paintedLot) ||
                    paintedLot.Category != ZoneCategory.Residential || paintedLot.Density != ZoneDensity.Low ||
                    !AlertShown(_powerAlert) || fresh.Economy.Utilities.UnpoweredZones != 0 ||
                    fresh.Economy.WaitingZones(ZoneGrowthReason.NoPower) != 1)
                    throw new InvalidOperationException("Zone confirm failed to warn about the empty frontage.");
                yield return CaptureSize(1280, 590, "zone-brush-and-warning-phone");
                yield return CaptureSize(1120, 840, "zone-brush-and-warning-tablet");
                if (!_worldV2.UndoTerrain() || !fresh.Zones.TryGetSlot(frontage.Id, out unchanged) ||
                    unchanged.Category != ZoneCategory.None)
                    throw new InvalidOperationException("Undo failed to restore an empty zone.");
                _quickBuildV2 = true;
                PaintZoneV2(frontagePoint);
                FinishZoneStrokeV2();
                _quickBuildV2 = false;
                if ((_zoneReviewV2?.Open == true) || !fresh.Zones.TryGetSlot(frontage.Id, out paintedLot) ||
                    paintedLot.Category != ZoneCategory.Residential)
                    throw new InvalidOperationException("Quick build did not apply the same zone preview.");
                SelectTool(BuildTool.Pan);
                _gestureToolV2 = _activeTool;
                InspectV2(frontagePoint);
                if (!_infoOpen || !_infoBody.text.Contains(UiText.ZoneGrowth(ZoneGrowthReason.NoPower, ZoneCategory.Residential)))
                    throw new InvalidOperationException("Zone inspector did not report the power blocker.");
                yield return CaptureSize(1280, 590, "zone-diagnosis-phone");
                yield return CaptureSize(1120, 840, "zone-diagnosis-tablet");
                ShowAlertOverlay(_powerAlert.Mode);
                if (SelectedOverlay != CityOverlayMode.Power)
                    throw new InvalidOperationException("The empty-zone warning did not open the power overlay.");
                CloseInfoView();
                for (int side = -1; side <= 1 && !built; side += 2)
                    built = fresh.Buildings.TryPlaceManual(BuildingModel.RowHouse, new Vec2(origin.X, z + side * 10), 0, 1, out _);
                if (built)
                {
                    _camTarget = new Vector3(origin.X, a.Y, z);
                    _camDistance = 36;
                    UpdateCameraTransform();
                }
            }
            if (!built) throw new InvalidOperationException("Fresh city road and house fixture failed.");
            yield return CaptureSize(1120, 840, "new-city-road-house");
            if (!WriteV2(StoreV2(2), fresh, _activeCityName)) throw new InvalidOperationException("Saving the new city failed.");
            ShowMainMenu();
            ShowSlots(false);
            ChooseSaveSlot(2);
            if (ReferenceEquals(fresh, _worldV2.City) || fresh.Roads.EdgeCount != _worldV2.City.Roads.EdgeCount ||
                fresh.Economy.Money != _worldV2.City.Economy.Money || _activeCityName != "Kiểm định V2")
                throw new InvalidOperationException("Reopening the newly built city failed.");
            var testCity = _worldV2.City;
            _simSpeed = 0;
            var stationA = AddPassengerStation(8100, origin.X + 100);
            var stationB = AddPassengerStation(8101, origin.X + 220);
            SelectTool(BuildTool.DoubleRail);
            _gestureToolV2 = _activeTool;
            _startV2 = stationA.Position;
            _endV2 = stationB.Position;
            _camTarget = RoadRibbonRenderer.Vector((stationA.Position + stationB.Position) * .5f);
            _camPitch = 67;
            _camDistance = 105;
            UpdateCameraTransform();
            int trackBefore = testCity.Rails.Edges.Count;
            int railCash = testCity.Economy.Money;
            int pairCost = _worldV2.QuoteTrack(stationA.Position, stationB.Position, true, out _, out _);
            ShowRailReviewV2();
            if (!_railReviewV2.Confirm.enabledSelf || testCity.Rails.Edges.Count != trackBefore)
                throw new InvalidOperationException("Double track preview changed live rails.");
            yield return CaptureSize(1280, 590, "double-track-phone");
            yield return CaptureSize(1120, 840, "double-track-tablet");
            SubmitToolPreview(_railReviewV2.Confirm);
            if (testCity.Rails.Edges.Count != trackBefore + 2 || testCity.Economy.Money != railCash - pairCost ||
                !_worldV2.UndoTerrain() || testCity.Rails.Edges.Count != trackBefore || testCity.Economy.Money != railCash ||
                !_worldV2.RedoBuild() || testCity.Rails.Edges.Count != trackBefore + 2 || testCity.Economy.Money != railCash - pairCost)
                throw new InvalidOperationException("Double track confirm and history did not reconcile.");
            snapshot.TickCount = GameClock.FirstMidnightTick - 3;
            if (CitySnapshotV2.Restore(snapshot, out var trafficCity) != SnapshotLoadResult.Success ||
                !TryEnterV2(trafficCity, 0, "Traffic evidence", false))
                throw new InvalidOperationException("Could not load the traffic fixture before midnight.");
            _simSpeed = 0;
            for (int i = 0; i < 3; i++)
            {
                trafficCity.Economy.Tick();
                RecordStatisticsV2();
            }
            var history = trafficCity.Economy.DailyHistory;
            if (history.Count == 0 || history.Latest.Day != GameClock.DayAt(snapshot.TickCount))
                throw new InvalidOperationException("The traffic chart did not receive a completed day of flow data.");
            ToggleBudget();
            ShowStatisticsTab();
            ShowStatisticsView(StatisticsView.Traffic);
            yield return CaptureSize(1280, 590, "traffic-statistics-phone");
            yield return CaptureSize(1120, 840, "traffic-statistics-tablet");
            ToggleBudget();

            var sandbox = RestoredCityV2.Create(MapSpec.Classic, 0, sandbox: true);
            TryEnterV2(sandbox, 0, "Sandbox evidence", false);
            _simSpeed = 0;
            var center = sandbox.Terrain.StartPosition;
            if (center.LengthSq == 0) center = new Vec2(650, 650);
            _camTarget = new Vector3(center.X, sandbox.Terrain.SampleHeight(center.X, center.Z), center.Z);
            _camDistance = 82;
            _camPitch = 58;
            UpdateCameraTransform();
            RefreshTopBarV2();
            if (BuildUnlockPopulation != int.MaxValue || _moneyValue.text != UiText.SandboxMoney)
                throw new InvalidOperationException("Sandbox did not unlock the build menu and identify the HUD.");
            var sandboxRoadMenu = _buildGroups[0].Categories[0];
            OpenBuildPicker(sandboxRoadMenu);
            bool unlockedHighway = false;
            for (int i = 0; i < sandboxRoadMenu.Options.Length; i++)
                if (sandboxRoadMenu.Options[i].RoadType == RoadType.Highway &&
                    sandboxRoadMenu.Options[i].UnlockPopulation > 0 && sandboxRoadMenu.Cards[i].Button.enabledSelf)
                    unlockedHighway = true;
            if (!unlockedHighway) throw new InvalidOperationException("The highway card remained locked in Sandbox.");
            yield return CaptureSize(1280, 590, "sandbox-phone");
            yield return CaptureSize(1120, 840, "sandbox-tablet");
            CloseBuildPicker();

            var junctionPoint = new Vec3(center.X, _camTarget.y, center.Z);
            var junction = sandbox.Roads.AddNode(junctionPoint);
            foreach (var offset in new[] { new Vec3(40, 0, 0), new Vec3(-40, 0, 0), new Vec3(0, 0, 42) })
            {
                var target = junctionPoint + offset;
                sandbox.Roads.AddEdge(junction, sandbox.Roads.AddNode(target),
                    CubicBezier3D.Line(junctionPoint, target), RoadKind.Street);
            }
            SelectTool(BuildTool.TrafficLight);
            _gestureToolV2 = _activeTool;
            ReviewTrafficLightV2(center);
            if (!_siteReviewV2.Confirm.enabledSelf || !sandbox.Roads.TryGetNode(junction, out var beforeLight) || beforeLight.HasTrafficLight)
                throw new InvalidOperationException("The traffic light preview changed live topology.");
            yield return CaptureSize(1280, 590, "traffic-light-phone");
            yield return CaptureSize(1120, 840, "traffic-light-tablet");
            SubmitToolPreview(_siteReviewV2.Confirm);
            if (!sandbox.Roads.TryGetNode(junction, out var newLight) || !newLight.HasTrafficLight)
                throw new InvalidOperationException("Traffic light confirmation did not install the light.");
            SelectTool(BuildTool.Pan);
            _gestureToolV2 = _activeTool;

            SelectTool(BuildTool.RaiseTerrain);
            _gestureToolV2 = _activeTool;
            _terrainPointsV2.Add(center);
            RequoteTerrainStrokeV2();
            ShowTerrainReviewV2();
            yield return CaptureSize(1280, 590, "terrain-review-phone");
            yield return CaptureSize(1120, 840, "terrain-review-tablet");
            SelectTool(BuildTool.Pan);
            var terrain = sandbox.Terrain;
            int lakeX = Mathf.RoundToInt((center.X + 66) / terrain.VertexSpacing);
            int lakeZ = Mathf.RoundToInt((center.Z + 20) / terrain.VertexSpacing);
            for (int x = lakeX; x <= lakeX + 20; x++)
            for (int z = lakeZ; z <= lakeZ + 12; z++)
                terrain.SetHeight(x * terrain.VertexResolution + z, -3);
            var shore = new Vec2((lakeX - 1) * terrain.VertexSpacing, (lakeZ + 5) * terrain.VertexSpacing);
            sandbox.Buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new V2.EntityId(8102, 1), Model = BuildingModel.SewagePlant, Level = 1, Width = 8, Depth = 8,
                Position = new Vec3(shore.X, terrain.SampleHeight(shore.X, shore.Z), shore.Z),
                Footprint = Obb2D.FromAngle(shore, 4, 4, 0)
            });
            sandbox.Economy.Fields.RefreshPollution(sandbox.Roads, sandbox.Buildings);
            if (sandbox.Economy.Fields.SampleWaterPollution(shore + new Vec2(12, 0)) <= 0)
                throw new InvalidOperationException("The polluted-water fixture lacked a pollution source.");
            SetBuildBarOverlay(CityOverlayMode.PollutedWater);
            _camTarget = new Vector3(shore.X + 40, 0, shore.Z);
            _camPitch = 62;
            _camDistance = 107;
            UpdateCameraTransform();
            yield return CaptureSize(1280, 590, "polluted-water-phone");
            yield return CaptureSize(1120, 840, "polluted-water-tablet");
            Application.logMessageReceived -= QuitOnCaptureException;
            Debug.Log("XCITY_GRIDLESS_SAVE_EVIDENCE pass");

            BuildingEntity AddPassengerStation(int index, float x)
            {
                float z = origin.Z + 90;
                var building = new BuildingEntity { Id = new V2.EntityId(index, 1), Model = BuildingModel.RailStation,
                    Width = 12, Depth = 8, Position = new Vec3(x, testCity.Terrain.SampleHeight(x, z), z),
                    Footprint = Obb2D.FromAngle(new Vec2(x, z), 6, 4, 0) };
                testCity.Buildings.RestoreBuilding(building);
                return building;
            }
            Application.Quit();

            void CheckCardsVisible(BuildCategory category)
            {
                OpenBuildPicker(category);
                for (int i = 0; i < category.Options.Length; i++)
                    if (category.Cards[i].Root.panel == null)
                        throw new InvalidOperationException($"Missing V2 build card: {category.Options[i].Name}.");
            }

            IEnumerator CampusEvidence()
            {
                var demo = XCityPreviewCityV2.BuildDemoCity();
                TryEnterV2(demo, 0, "Campus benchmark", false);
                _simSpeed = 0;
                using (var calls = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count", 1))
                using (var vertices = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Vertices Count", 1))
                {
                    yield return CaptureSize(1280, 590, "demo");
                    Debug.Log($"XCITY_CAMPUS_DEMO draws={calls.LastValue} vertices={vertices.LastValue}");
                }
#if XCITY_CAMPUS_BASELINE
                yield break;
#else
                var terrain = new ContinuousHeightmap(257, 4);
                var roads = new RoadNetworkV2(terrain.WorldSize);
                var manager = new BuildingManagerV2(roads, terrain, 1000000,
                    districts: new DistrictManagerV2(terrain.WorldSize), sandbox: true) { BypassPollutionSeparation = true };
                var scene = new RestoredCityV2(new CityEconomyV2(manager, manager.Districts), MapSpec.Classic,
                    new RailNetworkV2(terrain.WorldSize), null, null, default);
                var samples = new System.Collections.Generic.List<BuildingEntity>();
                foreach (BuildingModel model in Enum.GetValues(typeof(BuildingModel)))
                {
                    if (!CampusCatalog.TryGet(model, out var spec)) continue;
                    int n = samples.Count;
                    float x = 150 + 155 * (n % 5), z = 160 + 164 * (n / 5);
                    var start = new Vec3(x - 65, 0, z);
                    var end = new Vec3(x + 65, 0, z);
                    roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start,end), RoadKind.Street);
                    if (model == BuildingModel.CargoPort)
                    {
                        // The dedicated quay fixture has a strip of water behind the truck yard.
                        for (int gx = (int)(x-40)/4; gx < (int)(x+40)/4; gx++)
                            for (int gz = (int)(z+32)/4+1; gz < (int)(z+70)/4; gz++)
                                terrain.SetHeight(gx * 257 + gz, -5);
                    }
                    if (!manager.TryPlaceManual(model, new Vec2(x,z+8),0,1,out var placed, model == BuildingModel.RailStation) ||
                        !manager.TryGet(placed.BuildingId,out var sample)) throw new InvalidOperationException("Campus fixture: " + model);
                    samples.Add(sample);
                }
                TryEnterV2(scene,0,"Campuses",false);
                _simSpeed = 0;
                for (int stage = 0; stage < 2; stage++)
                {
                    foreach (var sample in samples)
                    {
                        CampusCatalog.TryGet(sample.Model,out var campus);
                        _camTarget = RoadRibbonRenderer.Vector(sample.Position);
                        _camPitch = 59;
                        _camDistance = 66;
                        UpdateCameraTransform();
                        string key = sample.Model + (stage == 0 ? "-base" : "-full");
                        yield return CaptureSize(1280,590,key + "-phone");
                        yield return CaptureSize(1120,840,key + "-tablet");
                    }
                    if (stage == 1) break;
                    foreach (var sample in samples)
                        if (sample.Model == BuildingModel.FireStation)
                        {
                            _camTarget = RoadRibbonRenderer.Vector(sample.Position);
                            UpdateCameraTransform();
                            InspectV2(sample.Footprint.Center);
                            SubmitToolPreview(_infoTabButtons[1]);
                            yield return CaptureSize(1280,590,"inspector-phone");
                            yield return CaptureSize(1120,840,"inspector-tablet");
                            CloseInfoView();
                            _actionOwnerV2 = sample.Id;
                            _campusKind = BuildingExtensionKind.Garage;
                            CampusCatalog.TryGet(sample.Model,out var spec);
                            PickCampusSlotV2(spec.Slots[0].Footprint(sample.Footprint).Center);
                            yield return CaptureSize(1280,590,"selection-phone");
                            yield return CaptureSize(1120,840,"selection-tablet");
                            CancelWorldGestureV2();
                            break;
                        }
                    foreach (var sample in samples)
                    {
                        CampusCatalog.TryGet(sample.Model,out var campus);
                        for (int j = 0; j < campus.Slots.Length; j++)
                        {
                            var slot = campus.Slots[j];
                            if (!manager.TryAttachExtension(sample.Id,slot.Name,slot.Kind,out _))
                                throw new InvalidOperationException($"Blocked sample slot {sample.Model}/{slot.Name}");
                        }
                        if (campus.RoofUpgrade != CampusRoof.None && !manager.TryUpgradeRoof(sample.Id,out _,out _))
                            throw new InvalidOperationException("Roof: " + sample.Model);
                    }
                    // Enter the completed fixture as a loaded city so construction animation cannot hide a model.
                    TryEnterV2(scene,0,"Campuses",false);
                    _simSpeed = 0;
                }
#endif
            }

            IEnumerator StreamlinedTools()
            {
                var scene = RestoredCityV2.Create(MapSpec.Classic, sandbox: true);
                TryEnterV2(scene, 0, "Build tools", false);
                _simSpeed = 0;
                var origin = scene.Terrain.StartPosition;
                // Keep the street and camera independent of the starter highway layout.
                var a = new Vec3(origin.X - 34, scene.Terrain.SampleHeight(origin.X - 34, origin.Z + 52), origin.Z + 52);
                var b = new Vec3(origin.X + 34, scene.Terrain.SampleHeight(origin.X + 34, origin.Z + 52), origin.Z + 52);
                var junction = scene.Roads.AddNode(b);
                var street = scene.Roads.AddEdge(scene.Roads.AddNode(a), junction, CubicBezier3D.Line(a, b), RoadKind.Street);
                _camTarget = RoadRibbonRenderer.Vector((a + b) * .5f);
                _camPitch = 62;
                _camDistance = 82;
                UpdateCameraTransform();
                var roads = _buildGroups[0].Categories[0];
                var brushes = _buildGroups[1].Categories[0];
                var water = _buildGroups[2].Categories[1];
                var rail = _buildGroups[0].Categories[2];
#if XCITY_DEVICE_BASELINE
                var manual = brushes;
#else
                var manual = _buildGroups[1].Categories[1];
                if (roads.Options.Length != 7 || brushes.Options.Length != 3 || manual.Options.Length != 13 ||
                    water.Options.Length != 4 || _buildGroups[4].Categories[0].Options.Length != 7)
                    throw new InvalidOperationException("Unexpected build-card inventory.");
#endif
                foreach (var item in new[] { (roads, "roads"), (brushes, "zones"), (manual, "manual"), (water, "water"), (rail, "rail") })
                {
                    OpenBuildPicker(item.Item1);
                    yield return Pair(item.Item2);
                    CloseBuildPicker();
                }
                scene.Zones.SyncWithRoadNetwork();
                var frontage = new System.Collections.Generic.List<V2.EntityId>();
                scene.Zones.CopySlotIds(frontage);
                foreach (var id in frontage)
                    if (scene.Zones.TryGetSlot(id, out var slot) && slot.EdgeId == street && slot.Side > 0 && slot.Row < 3)
                    {
                        int band = (slot.Col / 3) % 4;
                        if (band < 3) scene.Zones.TryAssignZone(id, (ZoneCategory)(band + 1), (ZoneDensity)band);
                    }
                PickBuildOption(brushes, brushes.Options[0]);
                yield return Pair("zone-overlay");
                foreach (var option in manual.Options)
                    if (option.Model == BuildingModel.VnRuralHome || option.Model == BuildingModel.RowHouse) PickBuildOption(manual, option);
                yield return Pair("house-overlay");
                PickBuildOption(rail, rail.Options[0]);
                _gestureToolV2 = _activeTool;
                _startV2 = a;
                _endV2 = b;
                ShowRailReviewV2();
#if !XCITY_DEVICE_BASELINE
                SubmitToolPreview(_railModeV2);
                if (_activeTool != BuildTool.DoubleRail || _startV2.Value.X != a.X || _endV2.Value.X != b.X ||
                    !_railReviewV2.Confirm.enabledSelf) throw new InvalidOperationException("Double-track toggle lost the quote.");
#endif
                yield return Pair("rail-review");
#if !XCITY_DEVICE_BASELINE
                int tracks = scene.Rails.Edges.Count;
                SubmitToolPreview(_railReviewV2.Confirm);
                if (scene.Rails.Edges.Count != tracks + 2 || !UndoWorldV2() || scene.Rails.Edges.Count != tracks)
                    throw new InvalidOperationException("The rail card did not place and undo both tracks.");

                SelectTool(BuildTool.Pan);
                InspectV2(CityWorldV2.Flat((a + b) * .5f));
                SubmitToolPreview(_infoTabButtons[1]);
                if (!_roadEditV2.Open || _editEdgeV2 != street)
                    throw new InvalidOperationException("Road inspector did not edit the selected street.");
                SubmitToolPreview(_roadEditKindButtonV2);
                SubmitToolPreview(_reverseLaneV2);
                SubmitToolPreview(_roadEditV2.Confirm);
                if (!scene.Roads.TryGetEdge(street, out var changed) || changed.Kind != RoadKind.OneWay ||
                    (changed.EditFlags & RoadEditFlags.ReverseOneWay) == 0 || !UndoWorldV2())
                    throw new InvalidOperationException("Reversing the street from inspection or undo failed.");
                foreach (var offset in new[] { new Vec3(24, 0, 0), new Vec3(0, 0, 24) })
                    scene.Roads.AddEdge(junction, scene.Roads.AddNode(b + offset), CubicBezier3D.Line(b, b + offset), RoadKind.Street);
                InspectV2(CityWorldV2.Flat(b));
                if (!Shown(_signalControlV2)) throw new InvalidOperationException("Missing junction signal action.");
                SubmitToolPreview(_signalControlV2);
                if (!_siteReviewV2.Confirm.enabledSelf || !scene.Roads.TryGetNode(junction, out var node) || node.HasTrafficLight)
                    throw new InvalidOperationException("Unexpected signal state before confirmation.");
                SubmitToolPreview(_siteReviewV2.Confirm);
                if (!scene.Roads.TryGetNode(junction, out node) || !node.HasTrafficLight ||
                    !UndoWorldV2() || !scene.Roads.TryGetNode(junction, out node) || node.HasTrafficLight)
                    throw new InvalidOperationException("Signal installation or undo failed.");
                CloseInfoView();
                foreach (var model in new[] { BuildingModel.RailStation, BuildingModel.CargoPort })
                {
                    var at = new Vec2(a.X, a.Z + (model == BuildingModel.CargoPort ? 70 : 90));
                    var id = new V2.EntityId(model == BuildingModel.CargoPort ? 8110 : 8111, 1);
                    scene.Buildings.RestoreBuilding(new BuildingEntity { Id = id, Model = model, FreightStation = model == BuildingModel.RailStation, Type = CellType.CivicService,
                        Position = new Vec3(at.X, scene.Terrain.SampleHeight(at.X, at.Z), at.Z), Width = 12, Depth = 12,
                        Footprint = Obb2D.FromAngle(at, 6, 6, 0) });
                    InspectV2(at);
                    SubmitToolPreview(_infoTabButtons[1]);
                    Button addYard = null;
                    foreach (var row in _inspectorUpgradesV2.Children())
                    {
                        var label = row.Q<Label>(className: "x-inspector__upgrade-name");
                        if (label?.text == UiText.CampusKind(BuildingExtensionKind.ContainerYard))
                        {
                            addYard = row.Q<Button>(className: "x-inspector__upgrade-button");
                            break;
                        }
                    }
                    if (!Shown(_inspectorUpgradesV2) || addYard?.enabledSelf != true)
                        throw new InvalidOperationException("Missing buildable yard upgrade row.");
                    SubmitToolPreview(addYard);
                    if (_gestureToolV2 != BuildTool.CampusExtensionV2 || _actionOwnerV2 != id ||
                        _campusKind != BuildingExtensionKind.ContainerYard)
                        throw new InvalidOperationException("Yard upgrade did not start placement.");
                    CancelWorldGestureV2();
                    if (!scene.Buildings.TryAttachExtension(id, "T", BuildingExtensionKind.ContainerYard, out _) &&
                        !scene.Buildings.TryAttachExtension(id, "P", BuildingExtensionKind.ContainerYard, out _))
                        throw new InvalidOperationException("No buildable container slot.");
                    if (scene.Transit.YardCount(id) != 1) throw new InvalidOperationException("Wrong yard owner.");
                }
                CloseInfoView();
                // Exercise the two gestures through each shared card on a buildable site.
                var parks = _buildGroups[4].Categories[0];
                for (int i = 0; i < 2; i++)
                {
                    var option = parks.Options[i];
                    PickBuildOption(parks, option);
                    bool found = false;
                    Vec2 at = default;
                    for (int dx = -40; dx <= 40 && !found; dx += 8)
                        for (int dz = 20; dz <= 68 && !found; dz += 8)
                        {
                            at = new Vec2(a.X + dx, a.Z + dz);
                            found = scene.Buildings.TryQuoteManualPlacement(option.Model, at, 0, 1, out _);
                        }
                    if (!found) throw new InvalidOperationException("Missing buildable park fixture.");
                    _camTarget = new Vector3(at.X, scene.Terrain.SampleHeight(at.X, at.Z), at.Z);
                    UpdateCameraTransform();
                    Tap(at);
                    if (!_buildPlacementV2.Confirm.enabledSelf) throw new InvalidOperationException("Standard park unavailable.");
                    SubmitToolPreview(_buildPlacementV2.Confirm);
                    if (!_worldV2.FindBuilding(at, out var standard) || standard.Model != option.Model ||
                        standard.CustomPolygon != null || !UndoWorldV2()) throw new InvalidOperationException("Standard park placement failed.");
                    Tap(at + new Vec2(-2, -2));
                    Tap(at + new Vec2(2, -2));
                    Tap(at + new Vec2(0, 2));
                    if (!_siteReviewV2.Open || !_siteReviewV2.Confirm.enabledSelf) throw new InvalidOperationException("No polygon review.");
                    SubmitToolPreview(_siteReviewV2.Confirm);
                    if (!_worldV2.FindBuilding(at, out var polygon) || polygon.Model != option.Model ||
                        polygon.CustomPolygon?.Length != 3 || !UndoWorldV2()) throw new InvalidOperationException("Polygon park placement failed.");
                }

                void Tap(Vec2 at)
                {
                    var screen = (Vector2)_cam.WorldToScreenPoint(new Vector3(at.X, scene.Terrain.SampleHeight(at.X, at.Z), at.Z));
                    BeginWorldGestureV2(screen);
                    EndWorldGestureV2(screen);
                }
#endif
                yield return RoadGradePair();
                Debug.Log("XCITY_BUILD_TOOLS pass");
                IEnumerator Pair(string key)
                {
                    yield return CaptureSize(2000, 923, key + "-phone");
                    yield return CaptureSize(1120, 840, key + "-tablet");
                }
            }

            IEnumerator Map5kBorderEvidence()
            {
                const int samples = 120;
                const int phoneWidth = 2000, phoneHeight = 923;
                const int tabletWidth = 1120, tabletHeight = 840;
                if (GraphicsLabels.Length != 4)
                    throw new InvalidOperationException("Expected four graphics presets for the 5 km capture.");
                var spec = new MapSpec(MapStyle.HighlandValley, 295);
                var timer = System.Diagnostics.Stopwatch.StartNew();
                var scene = RestoredCityV2.Create(spec, sandbox: true);
                timer.Stop();
                double creationMs = timer.Elapsed.TotalMilliseconds;
                if (scene.Terrain.WorldSize != 5120 || !TryEnterV2(scene, 0, "5 km evidence", false))
                    throw new InvalidOperationException("Expected a 5,120 m playable map.");

                _simSpeed = 0;
                float size = scene.Terrain.WorldSize;
                var gateIds = new System.Collections.Generic.List<EntityId>();
                scene.Roads.CopyNodeIds(gateIds);
                RoadNode gate = default;
                float closestBorder = float.PositiveInfinity;
                foreach (var id in gateIds)
                {
                    if (!scene.Roads.TryGetNode(id, out var node) || !node.IsMapGate) continue;
                    var p = node.Position;
                    float edgeDistance = Mathf.Min(Mathf.Min(p.X, size - p.X), Mathf.Min(p.Z, size - p.Z));
                    if (edgeDistance >= closestBorder) continue;
                    closestBorder = edgeDistance;
                    gate = node;
                }
                if (!gate.Id.IsValid || closestBorder > 24)
                    throw new InvalidOperationException("The map has no highway gate at its boundary.");

                var roadPoint = RoadRibbonRenderer.Vector(gate.Position);
                Vector3 inward = roadPoint.x == closestBorder ? Vector3.right :
                    size - roadPoint.x == closestBorder ? Vector3.left :
                    roadPoint.z == closestBorder ? Vector3.forward : Vector3.back;
                var riverPoint = FindBoundaryWater(scene.Terrain, out var riverInward);
                var metricsPath = Path.Combine(_previewOutput, "map5k-metrics.tsv");
                using var draws = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count", 1);
                using var vertices = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Vertices Count", 1);
                var frameTimes = new float[samples];
                File.WriteAllText(metricsPath, "platform\tview\tquality\tmap_m\tcreation_ms\twidth\theight\tfps_cap\tmean_fps\tp95_frame_ms\tunity_allocated_bytes\tdraw_calls\tvertices\n");
                yield return Record("highway-border", roadPoint, inward);
                yield return Record("river-border", riverPoint, riverInward);

                IEnumerator Record(string key, Vector3 border, Vector3 towardsMap)
                {
                    // The preceding view ends in tablet format. Benchmark both views in the same resolution.
                    Screen.SetResolution(phoneWidth, phoneHeight, FullScreenMode.Windowed);
                    _camTarget = border + towardsMap * 110;
                    _camPitch = 29;
                    _camYaw = Mathf.Atan2(-towardsMap.x, -towardsMap.z) * Mathf.Rad2Deg;
                    _camDistance = 430;
                    UpdateCameraTransform();
                    for (int quality = 0; quality < GraphicsLabels.Length; quality++)
                    {
                        _graphicsLevel = quality;
                        ApplyDisplaySettings();
                        for (int i = 0; i < 45; i++) yield return null;
                        CheckBackdropBudget(_worldV2.BackdropVertices, _worldV2.BackdropSubmeshes);
                        if (Screen.width != phoneWidth || Screen.height != phoneHeight)
                            throw new InvalidOperationException($"Unexpected metrics resolution {Screen.width} × {Screen.height}.");
                        double sum = 0;
                        long totalDraws = 0, totalVertices = 0;
                        for (int i = 0; i < samples; i++)
                        {
                            yield return null;
                            frameTimes[i] = Time.unscaledDeltaTime * 1000;
                            sum += frameTimes[i];
                            totalDraws += draws.LastValue;
                            totalVertices += vertices.LastValue;
                        }
                        Array.Sort(frameTimes);
                        float p95 = frameTimes[(samples * 95 + 99) / 100 - 1];
                        long allocated = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
                        File.AppendAllText(metricsPath, FormattableString.Invariant(
                            $"{Application.platform}\t{key}\t{quality}\t{size:F0}\t{creationMs:F2}\t{Screen.width}\t{Screen.height}\t{Application.targetFrameRate}\t{1000 * samples / sum:F2}\t{p95:F2}\t{allocated}\t{totalDraws / (double)samples:F2}\t{totalVertices / (double)samples:F2}\n"));
                    }
                    yield return CaptureSize(phoneWidth, phoneHeight, key + "-phone");
                    yield return CaptureSize(tabletWidth, tabletHeight, key + "-tablet");
                }
            }

            IEnumerator ClimateEvidence()
            {
                var metrics = Path.Combine(_previewOutput, "climate-metrics.tsv");
                File.WriteAllText(metrics, "climate\tseed\tdraw_calls\tvertices\n");
                using var draws = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count", 1);
                using var vertices = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Vertices Count", 1);
                foreach (var (seed, climate, name) in new[]
                {
                    (4, TerrainClimate.Tropical, "tropical"),     // Lăng Cô
                    (27, TerrainClimate.Temperate, "temperate"), // Kotor
                    (8, TerrainClimate.Dry, "dry"),              // Sandwich Harbour
                    (25, TerrainClimate.Cold, "cold")            // Aurlandsfjord
                })
                {
                    var spec = new MapSpec(MapStyle.CoastalBay, seed, generatorVersion: RealTerrainCatalog.Revision);
                    var city = RestoredCityV2.Create(spec, sandbox: true);
                    var map = city.Terrain;
                    if (map.Climate != climate)
                        throw new InvalidOperationException($"Climate evidence seed {seed}: expected {climate}, got {map.Climate}.");
                    TryEnterV2(city, 0, "Climate evidence", false);
                    _simSpeed = 0;
                    _dayNight.SetMode(LightingMode.Day);
                    SetGraphicsLevel(1);

                    var start = map.StartPosition;
                    var land = start;
                    float best = float.NegativeInfinity;
                    // Frame a representative patch beyond the starter clearing. Looking at a single
                    // point can pick a cliff or a narrow strip with almost no visible vegetation.
                    for (int dx = -9; dx <= 9; dx++)
                    for (int dz = -9; dz <= 9; dz++)
                    {
                        var p = start + new Vec2(dx * 56, dz * 56);
                        float distance = (p - start).Length;
                        if (distance < 210 || p.X < 112 || p.Z < 112 ||
                            p.X > map.WorldSize - 112 || p.Z > map.WorldSize - 112) continue;
                        float height = map.SampleHeight(p.X, p.Z);
                        if (height <= 2) continue;
                        float score = 0, steepest = 0;
                        for (int sx = -1; sx <= 1; sx++)
                        for (int sz = -1; sz <= 1; sz++)
                        {
                            var q = p + new Vec2(sx * 36, sz * 36);
                            float sampleHeight = map.SampleHeight(q.X, q.Z);
                            if (sampleHeight <= 0) { score -= .6f; continue; }
                            map.SampleSurfaceCover(q, out float plants, out float snow);
                            float grade = map.SampleSlope(q.X, q.Z);
                            steepest = Mathf.Max(steepest, grade);
                            score += climate switch
                            {
                                TerrainClimate.Dry => 1 - plants,
                                TerrainClimate.Cold => Mathf.InverseLerp(20, 62, sampleHeight) +
                                    snow * .35f + plants * .30f,
                                _ => plants
                            };
                        }
                        score -= steepest * 4 + distance / 2000;
                        if (score <= best) continue;
                        best = score;
                        land = p;
                    }
                    Vec2 facing = (land - start).Normalized;
                    if (facing.LengthSq == 0) facing = new Vec2(.4f, .92f);
                    _camYaw = Mathf.Atan2(facing.X, facing.Z) * Mathf.Rad2Deg;
                    _camTarget = new Vector3(land.X, map.SampleHeight(land.X, land.Z), land.Z);
                    _camPitch = 49;
                    _camDistance = 139;
                    UpdateCameraTransform();
                    for (int i = 0; i < 50; i++) yield return null;
                    yield return CaptureSize(2000, 923, "climate-" + name);
                    File.AppendAllText(metrics, $"{name}\t{seed}\t{draws.LastValue}\t{vertices.LastValue}\n");
                }
            }

            static Vector3 FindBoundaryWater(ContinuousHeightmap terrain, out Vector3 inward)
            {
                float size = terrain.WorldSize;
                var best = Vector3.zero;
                inward = Vector3.zero;
                float bestScore = float.NegativeInfinity;
                for (int side = 0; side < 4; side++)
                for (float along = 32; along < size - 32; along += 4)
                {
                    var point = side switch
                    {
                        0 => new Vector3(along, 0, size),
                        1 => new Vector3(size, 0, along),
                        2 => new Vector3(along, 0, 0),
                        _ => new Vector3(0, 0, along)
                    };
                    float depth = terrain.WaterDepth(point.x, point.z);
                    if (depth < HarborDockV2.NavigationDepth) continue;
                    terrain.SampleSurroundings(point.x, point.z, out var water, out _);
                    float score = (water == WaterKind.River ? 20 : 0) + Math.Min(8, depth) -
                        Math.Abs(along - size * .5f) / size;
                    if (score <= bestScore) continue;
                    bestScore = score;
                    best = point;
                    inward = side switch { 0 => Vector3.back, 1 => Vector3.left, 2 => Vector3.forward, _ => Vector3.right };
                }
                if (float.IsNegativeInfinity(bestScore))
                    throw new InvalidOperationException("No navigable water meets the map boundary.");
                return best;
            }

            IEnumerator MapBackdropEvidence()
            {
                CheckBackdropWithAlternatingShore();
                using var draws = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count", 1);
                using var vertices = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Vertices Count", 1);
                bool realBackdrop = HasTerrainArg("-xcityRealTerrainBackdrop");
                if (realBackdrop && RealTerrainCatalog.Installed == null)
                    throw new InvalidOperationException("The real terrain catalog is missing from the player.");
                int revision = realBackdrop ? RealTerrainCatalog.Revision : 0;
                foreach (var spec in new[]
                {
                    new MapSpec(MapStyle.HighlandValley, 295), new MapSpec(MapStyle.Continent, 7),
                    new MapSpec(MapStyle.CoastalBay, 91324, generatorVersion: revision)
                })
                {
                    if (spec.Style == MapStyle.CoastalBay && spec.GeneratorVersion == 0) continue;
                    var mapCity = RestoredCityV2.Create(spec, CityBuildRules.StartingMoney, sandbox: true);
                    TryEnterV2(mapCity, 0, "Map evidence", false);
                    _simSpeed = 0;
                    _graphicsLevel = 0;
                    ApplyDisplaySettings();
                    float size = mapCity.Terrain.WorldSize;
                    _camTarget = FindBoundaryWater(mapCity.Terrain, out var waterInward) + waterInward * 105;
                    _camPitch = 30;
                    _camYaw = Mathf.Atan2(-waterInward.x, -waterInward.z) * Mathf.Rad2Deg;
                    _camDistance = 460;
                    UpdateCameraTransform();
                    string key = spec.Style switch
                    {
                        MapStyle.Continent => "continent-backdrop",
                        MapStyle.CoastalBay => "real-coast-backdrop",
                        _ => "highland-backdrop"
                    };
                    for (int i = 0; i < 40; i++) yield return null;
                    CheckBackdropBudget(_worldV2.BackdropVertices, _worldV2.BackdropSubmeshes);
                    yield return CaptureSize(2000, 923, key + "-phone");
                    yield return CaptureSize(1120, 840, key + "-tablet");
                    File.AppendAllText(Path.Combine(_previewOutput, "backdrop-metrics.tsv"),
                        $"{key}\t{_worldV2.BackdropVertices}\t{_worldV2.BackdropSubmeshes}\t{draws.LastValue}\t{vertices.LastValue}\n");
                    if (spec.Style == MapStyle.HighlandValley && HasTerrainArg("-xcityBackdropGate"))
                    {
                        var nodes = new System.Collections.Generic.List<EntityId>();
                        mapCity.Roads.CopyNodeIds(nodes);
                        RoadNode gate = default;
                        foreach (EntityId id in nodes)
                            if (mapCity.Roads.TryGetNode(id, out var node) && node.IsMapGate)
                            {
                                gate = node;
                                break;
                            }
                        if (!gate.Id.IsValid) throw new InvalidOperationException("Missing exterior highway gate.");
                        Vector3 point = RoadRibbonRenderer.Vector(gate.Position);
                        float edge = Mathf.Min(point.x, size - point.x, point.z, size - point.z);
                        Vector3 inward = point.x == edge ? Vector3.right : size - point.x == edge ? Vector3.left :
                            point.z == edge ? Vector3.forward : Vector3.back;
                        _camTarget = point;
                        _camYaw = Mathf.Atan2(-inward.x, -inward.z) * Mathf.Rad2Deg;
                        _camPitch = 58;
                        _camDistance = 95;
                        UpdateCameraTransform();
                        yield return CaptureSize(2000, 923, "highway-gate-phone");
                        yield return CaptureSize(1120, 840, "highway-gate-tablet");
                    }
                    if (HasTerrainArg("-xcityBackdropGate"))
                    {
                        var roads = mapCity.Roads;
                        var edges = new System.Collections.Generic.List<EntityId>();
                        roads.CopyEdgeIds(edges);
                        foreach (var id in edges)
                        {
                            if (!roads.TryGetEdge(id, out var deck) || deck.Kind != RoadKind.Street ||
                                deck.Elevation != RoadElevationMode.Elevated ||
                                (deck.LaneFlags & RoadNetworkV2.StarterRoadFlag) == 0 || deck.Curve.MaxGrade() > .001f)
                                continue;
                            _camTarget = RoadRibbonRenderer.Vector(deck.Curve.Evaluate(.5f));
                            _camPitch = 68;
                            _camYaw = 35;
                            _camDistance = 410;
                            UpdateCameraTransform();
                            yield return CaptureSize(2000, 923, key + "-starter-diamond");
                            break;
                        }
                    }

                }
            }

            void CheckBackdropWithAlternatingShore()
            {
                int side = MapGenerator.Size;
                int resolution = side + 1;
                var terrain = new ContinuousHeightmap(resolution);
                for (int i = 0; i <= side; i++)
                {
                    float height = (i & 1) == 0 ? -2f : 3f;
                    terrain.SetHeight(i, height);
                    terrain.SetHeight(side * resolution + i, height);
                    terrain.SetHeight(i * resolution, height);
                    terrain.SetHeight(i * resolution + side, height);
                }

                var material = new Material(Resources.Load<Shader>("XCityVertexColor"));
                try
                {
                    using var skirt = new TerrainChunkRendererV2.OutsideWorldSkirt(terrain, transform, material);
                    skirt.Refresh(false);
                    CheckBackdropBudget(skirt.VertexCount, skirt.SubmeshCount);
                    int before = skirt.SeamCrossings;
                    if (before != side * 4) throw new InvalidOperationException("Alternating shore lost crossings.");
                    // Rebuilding after a boundary edit must preserve the new seam and remove both obsolete crossings.
                    terrain.SetHeight(1, -2f);
                    skirt.Refresh(false);
                    CheckBackdropBudget(skirt.VertexCount, skirt.SubmeshCount);
                    if (skirt.SeamCrossings != before - 2)
                        throw new InvalidOperationException("An edited border did not remove its two shoreline crossings.");
                }
                finally { Destroy(material); }
            }

            static void CheckBackdropBudget(int vertices, int submeshes)
            {
                if (vertices < 10000 || vertices > TerrainChunkRendererV2.OutsideWorldSkirt.MaxVertices || submeshes != 1)
                    throw new InvalidOperationException($"Outside mesh budget: {vertices} vertices, {submeshes} submeshes.");
            }

            IEnumerator MapFeatureEvidence()
            {
                var inland = new MapSpec(MapStyle.HighlandValley, 295);
                var terrain = ContinuousHeightmap.FromMapSpec(inland);
                var roads = new RoadNetworkV2(terrain.WorldSize);
                var zones = new ZoneStripSystem(roads, terrain);
                var districts = new DistrictManagerV2(terrain.WorldSize);
                var buildings = new BuildingManagerV2(roads, terrain, 1000000, zones, districts, true);
                var city = new RestoredCityV2(new CityEconomyV2(buildings), inland,
                    new RailNetworkV2(terrain.WorldSize), Array.Empty<SavedBusStop>(),
                    Array.Empty<SavedTransitRoute>(), new SavedGameClock());
                var cargo = PlaceBank(BuildingModel.CargoPort, 930);
                var ferry = PlaceBank(BuildingModel.FerryTerminal, 1040);
                if (HarborDockV2.FromTerminal(buildings, cargo.Id) == null || HarborDockV2.FromTerminal(buildings, ferry.Id) == null)
                    throw new InvalidOperationException("The placed river ports have no navigable berth.");
                TryEnterV2(city, 0, "River evidence", false);
                _simSpeed = 0;
                _graphicsLevel = 2;
                ApplyDisplaySettings();
                _camTarget = new Vector3((cargo.Position.X + ferry.Position.X) * .5f - 22, 1, 983);
                _camPitch = 47;
                _camYaw = 285;
                _camDistance = 142;
                UpdateCameraTransform();
                yield return Pair("river-ports");

                var request = new RoadBuildRequest
                {
                    Curve = CubicBezier3D.Line(Ground(858, 994), Ground(1202, 994)),
                    Kind = RoadKind.Street
                };
                if (!RoadBuilderV2.QuoteRoad(roads, terrain, request, out var bridge) ||
                    bridge.Elevation != RoadElevationMode.Bridge ||
                    !RoadBuilderV2.CommitRoad(roads, terrain, bridge, out _))
                    throw new InvalidOperationException($"Could not build the recorded river bridge: {bridge.Failure}.");
                _camTarget = RoadRibbonRenderer.Vector(request.Curve.Evaluate(.5f));
                _camPitch = 18;
                _camYaw = 15;
                _camDistance = 172;
                UpdateCameraTransform();
                yield return Pair("cable-arch-bridge");

                // Use the Overview/Full boundary for the forest. Far LOD deliberately omits trees.
                _camTarget = new Vector3(1336, terrain.SampleHeight(1336, 984), 984);
                _camYaw = 68;
                _camPitch = 53;
                _camDistance = 162;
                UpdateCameraTransform();
                yield return Pair("highland-forest");

                var coast = RestoredCityV2.Create(new MapSpec(MapStyle.CoastalBay, 611068, wideBeaches: true), sandbox: true);
                TryEnterV2(coast, 0, "Biome evidence", false);
                _simSpeed = 0;
                _camTarget = new Vector3(1050, 0, 913);
                _camYaw = 226;
                _camPitch = 47;
                _camDistance = 510;
                UpdateCameraTransform();
                yield return Pair("coastal-biomes");

                ShowMainMenu();
                _creatingCity = true;
                _newMapSeed = 295;
                _newMapStyle = MapStyle.HighlandValley;
                ChooseSaveSlot(4);
                if (_renderedPreviewMap?.Style != MapStyle.HighlandValley || _mapPreview.style.backgroundImage.value.texture == null)
                    throw new InvalidOperationException("The new-city dialog did not display the chosen terrain.");
                var seed = _newMapSeed;
                PreviewClick(_mapRandomButton);
                if (_newMapSeed == seed || _renderedPreviewMap?.Seed != _newMapSeed)
                    throw new InvalidOperationException("The map preview did not follow a seed change.");
                PreviewClick(_mapStyleButtons[1]);
                if (_renderedPreviewMap?.Style != MapStyle.CoastalBay)
                    throw new InvalidOperationException("The map preview did not follow a style change.");
                _newMapSeed = 295;
                PreviewClick(_mapStyleButtons[2]);
                yield return Pair("seed-minimap");

                IEnumerator Pair(string key)
                {
                    yield return CaptureSize(2000, 923, key + "-phone");
                    yield return CaptureSize(1120, 840, key + "-tablet");
                }

                Vec3 Ground(float x, float z) => new Vec3(x, terrain.SampleHeight(x, z), z);

                BuildingEntity PlaceBank(BuildingModel model, float z)
                {
                    float bank = 0;
                    for (int x = 850; x <= 1200; x += 2)
                        if (terrain.WaterDepth(x, z) >= 3.5f) bank = x;
                    for (int d = 22; d <= 56; d += 2)
                    {
                        float x = bank + d;
                        var a = Ground(x, z - 18);
                        var b = Ground(x, z + 41);
                        var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
                        if (buildings.TryPlaceManual(model, new Vec2(x - 11, z), 0, 1, out var receipt) &&
                            buildings.TryGet(receipt.BuildingId, out var building) && building.Access.EdgeId == edge) return building;
                        if (receipt != null) receipt.Undo();
                        roads.RemoveEdge(edge);
                    }
                    throw new InvalidOperationException($"No river frontage for {model}.");
                }
            }

            void QuitOnCaptureException(string message, string stackTrace, LogType type)
            {
                if (type == LogType.Exception) Application.Quit(1);
            }

            IEnumerator RoadGradePair()
            {
                var terrain = new ContinuousHeightmap();
                var network = new RoadNetworkV2(terrain.WorldSize);
                var districts = new DistrictManagerV2(terrain.WorldSize);
                var zones = new ZoneStripSystem(network, terrain);
                var buildings = new BuildingManagerV2(network, terrain, CityBuildRules.StartingMoney, zones, districts, true);
                var scene = new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic,
                    new RailNetworkV2(terrain.WorldSize), Array.Empty<SavedBusStop>(), Array.Empty<SavedTransitRoute>(),
                    new SavedGameClock());
                GroundRoad(540);
                GroundRoad(755);
                TryEnterV2(scene, 0, "Road grades", false);
                _simSpeed = 0;
                _camTarget = new Vector3(600, 0, 648);
                _camPitch = 62;
                _camDistance = 178;
                UpdateCameraTransform();
                SelectTool(BuildTool.Road);
                _activeRoadType = RoadType.Street;
                _liftV2 = _bendV2 = 0;

                Tap(0, 540);
#if XCITY_DEVICE_BASELINE
                AdjustV2Elevation(2);
                AdjustV2Elevation(2);
                AdjustV2Elevation(2);
#else
                if (!_waitingForEndV2 || !_reviewV2.Open || _startSnapV2.Kind != RoadSnapKind.Edge)
                    throw new InvalidOperationException("First tap did not show height controls with the ground edge anchored.");
                for (int i = 0; i < 3; i++) SubmitToolPreview(_raiseRoadV2);
                int initialCash = scene.Economy.Money;
                Tap(0, 555);
                if (_roadPlanV2?.Failure != RoadBuildFailure.SlopeTooSteep || _reviewV2.Confirm.enabledSelf ||
                    scene.Economy.Money != initialCash || network.EdgeCount != 2)
                    throw new InvalidOperationException($"Short grade was not rejected cleanly: {_roadPlanV2?.Failure}.");
                CancelWorldGestureV2();
                Tap(0, 540);
#endif
                // Give screen picking room above the exact 60 m grade boundary covered by the simulation test.
                const float crest = 606;
                Tap(0, crest);
#if !XCITY_DEVICE_BASELINE
                CheckQuote(0, 6, RoadElevationMode.Elevated);
                if (_roadPlanV2.SplitEdges.Count != 1) throw new InvalidOperationException("Ascent lost the original edge.");
#endif
                yield return CaptureSize(2000, 923, "grade-preview-phone");
                yield return CaptureSize(1120, 840, "grade-preview-tablet");
                SubmitToolPreview(_reviewV2.Confirm);
#if !XCITY_DEVICE_BASELINE
                if (network.EdgeCount != 4) throw new InvalidOperationException("The ascent quote did not commit.");
                Tap(6, crest + 1);
                if (!_startSnapV2.IsDeck || !_startV2.HasValue || Mathf.Abs(_startV2.Value.Y - 6) > .001f)
                    throw new InvalidOperationException($"Tap on the ascent cap missed the deck: {_startSnapV2.Kind} at {_startV2?.Y}.");
                Tap(0, 655);
                CheckQuote(6, 6, RoadElevationMode.Elevated);
                SubmitToolPreview(_reviewV2.Confirm);
                Tap(6, 656);
                if (!_startSnapV2.IsDeck) throw new InvalidOperationException("Tap on the far cap missed the deck.");
                Tap(0, 755);
                CheckQuote(6, 0, RoadElevationMode.Elevated);
                if (_roadPlanV2.SplitEdges.Count != 1) throw new InvalidOperationException("Descent missed the far ground street.");
                SubmitToolPreview(_reviewV2.Confirm);
#endif
                yield return CaptureSize(2000, 923, "grade-built-phone");
                yield return CaptureSize(1120, 840, "grade-built-tablet");
#if !XCITY_DEVICE_BASELINE
                for (int i = 0; i < 3; i++)
                    if (!UndoWorldV2()) throw new InvalidOperationException("Road grade undo failed.");
                if (network.EdgeCount != 2 || scene.Economy.Money != initialCash)
                    throw new InvalidOperationException("Road grade undo did not restore streets and funds.");
#endif

                void GroundRoad(float z)
                {
                    var a = new Vec3(554, 0, z);
                    var b = new Vec3(646, 0, z);
                    network.AddEdge(network.AddNode(a), network.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
                }

                void Tap(float y, float z)
                {
                    var screen = (Vector2)_cam.WorldToScreenPoint(new Vector3(600, y, z));
                    BeginWorldGestureV2(screen);
                    EndWorldGestureV2(screen);
                }

#if !XCITY_DEVICE_BASELINE
                void CheckQuote(float startY, float endY, RoadElevationMode mode)
                {
                    if (_roadPlanV2?.IsValid != true || !_reviewV2.Confirm.enabledSelf)
                        throw new InvalidOperationException($"Grade quote failed: {_roadPlanV2?.Failure} ({startY} → {endY}, " +
                            $"minimum run {_roadPlanV2?.MinimumGradeLength}, start {_startV2?.X}/{_startV2?.Z}, end {_endV2?.X}/{_endV2?.Z}, lift {_liftV2}).");
                    var curves = _roadPlanV2.NewEdges;
                    if (Mathf.Abs(curves[0].P0.Y - startY) > .001f ||
                        Mathf.Abs(curves[curves.Count - 1].P3.Y - endY) > .001f || _roadPlanV2.NewEdgeElevations[0] != mode)
                        throw new InvalidOperationException($"Incorrect grade: {curves[0].P0.Y} → {curves[curves.Count - 1].P3.Y}.");
                }
#endif
            }

            IEnumerator DeviceEvidence()
            {
                using var draws = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count", 1);
                using var vertices = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Vertices Count", 1);
                foreach (var style in new[] { MapStyle.Classic, MapStyle.Islands })
                {
                    var scene = RestoredCityV2.Create(new MapSpec(style, 731), 0, sandbox: true);
                    // Isolate the road joint from terrain intersections in both comparison builds.
                    if (style == MapStyle.Classic)
                    {
                        var map = scene.Terrain;
                        var at = map.StartPosition;
                        int cx = Mathf.RoundToInt(at.X / map.VertexSpacing);
                        int cz = Mathf.RoundToInt(at.Z / map.VertexSpacing);
                        float height = map.SampleHeight(at.X, at.Z);
                        for (int x = cx - 18; x <= cx + 18; x++)
                            for (int z = cz - 18; z <= cz + 18; z++)
                                map.SetHeight(x * map.VertexResolution + z, height);
                    }
                    TryEnterV2(scene, 0, "Device evidence", false);
                    _simSpeed = 0;
                    SetGraphicsLevel(0);
                    var terrain = scene.Terrain;
                    var start = terrain.StartPosition;
                    var c = new Vec3(start.X, terrain.SampleHeight(start.X, start.Z), start.Z);
                    _camYaw = 20;
                    _camPitch = 62;
                    _camTarget = RoadRibbonRenderer.Vector(c);
                    if (style == MapStyle.Classic)
                    {
                        _camDistance = 80;
                        UpdateCameraTransform();
                        SelectTool(BuildTool.Road);
                        _gestureToolV2 = _activeTool;
                        _activeRoadType = RoadType.Street;
                        _startV2 = c - new Vec3(28, 0, 0);
                        _endV2 = c + new Vec3(28, 0, 0);
                        RequoteRoadV2();
                        ShowRoadReviewV2();
                        yield return Picture("action", true);
                        CancelWorldGestureV2();
#if !XCITY_DEVICE_BASELINE
                        Vector2 a = new Vector2(Screen.width * .46f, Screen.height * .5f);
                        Vector2 b = new Vector2(Screen.width * .63f, Screen.height * .52f);
                        if (!GroundV2(a, out var groundA) || !GroundV2(b, out var groundB))
                            throw new InvalidOperationException("Gesture fixture missed terrain.");
                        BeginWorldGestureV2(a);
                        EndWorldGestureV2(a);
                        if (!_waitingForEndV2 || !_startV2.HasValue || _roadPlanV2 != null)
                            throw new InvalidOperationException("First tap lost its anchor.");
                        var anchor = _startV2.Value;
                        BeginWorldGestureV2(b);
                        EndWorldGestureV2(b);
                        if (!_reviewV2.Open || _roadPlanV2?.IsValid != true || !_startV2.HasValue ||
                            Vec3.DistanceSq(anchor, _startV2.Value) > .001f)
                            throw new InvalidOperationException("Second tap moved the anchor or failed to quote.");
                        CancelWorldGestureV2();
                        BeginWorldGestureV2(a);
                        EndWorldGestureV2(a);
                        SubmitToolPreview(_reviewV2.Cancel);
                        if (_startV2.HasValue || _waitingForEndV2) throw new InvalidOperationException("Cancel retained an anchor.");
                        BeginWorldGestureV2(a);
                        ContinueWorldGestureV2(b);
                        EndWorldGestureV2(b);
                        if (!_reviewV2.Open || _roadPlanV2?.IsValid != true)
                            throw new InvalidOperationException("Drag failed to quote.");
                        CancelWorldGestureV2();
#endif
                        SelectTool(BuildTool.Pan);
                        var node = scene.Roads.AddNode(c);
                        Arm(-54, 0, RoadKind.Avenue);
                        Arm(54, 0, RoadKind.Street);
                        yield return Picture("taper", false);
                        Arm(0, 48, RoadKind.Street);
                        yield return Picture("avenue-t", false);
                        void Arm(float x, float z, RoadKind kind)
                        {
                            var end = c + new Vec3(x, 0, z);
                            scene.Roads.AddEdge(node, scene.Roads.AddNode(end), CubicBezier3D.Line(c, end), kind);
                        }
                    }
                    else
                    {
                        bool found = false;
                        for (int z = 96; !found && z < terrain.WorldSize - 64; z += 32)
                        for (int x = 96; !found && x < terrain.WorldSize - 64; x += 4)
                        {
                            float h = terrain.SampleHeight(x, z), next = terrain.SampleHeight(x + 4, z);
                            if (h >= 0 || next <= 0) continue;
                            _camTarget = new Vector3(x - 4 * h / (next - h), 0, z);
                            found = true;
                        }
                        if (!found) throw new InvalidOperationException("No coastline in evidence map.");
                        _camDistance = 54;
                        _camPitch = 46;
                        UpdateCameraTransform();
                        yield return Picture("shore-low", false);
                        SetGraphicsLevel(2);
                        yield return Picture("shore-high", false);
                        SetGraphicsLevel(0);
                    }
                    _camTarget = new Vector3(terrain.WorldSize * .5f, 0, terrain.WorldSize * .5f);
                    _camDistance = MaxCamDistance;
                    _camPitch = 50;
                    UpdateCameraTransform();
                    for (int frame = 0; frame < 80; frame++) yield return null;
                    yield return Picture("far-" + style, false);
                }
                Debug.Log("XCITY_DEVICE_EVIDENCE pass");

                IEnumerator Picture(string name, bool layout)
                {
                    foreach (var size in new[] { new Vector2Int(2000, 923), new Vector2Int(1120, 840) })
                    {
                        string key = name + "-" + size.x;
                        yield return CaptureSize(size.x, size.y, key);
                        float area = layout ? ScreenArea(_reviewV2.Root.worldBound) + DockScreenArea() : 0;
                        File.AppendAllText(Path.Combine(_previewOutput, "metrics.tsv"),
                            FormattableString.Invariant($"{key}\t{area:F0}\t{draws.LastValue}\t{vertices.LastValue}\n"));
                    }
                }
                float ScreenArea(Rect rect) => rect.width * rect.height * _ui.PixelsPerUnit * _ui.PixelsPerUnit;
            }

            IEnumerator CaptureSize(int width, int height, string name)
            {
                Screen.SetResolution(width, height, FullScreenMode.Windowed);
                int renderInterval = OnDemandRendering.renderFrameInterval;
                try
                {
                    // Keep the scene updates but skip most intermediate software renders.
                    if (saveEvidence) OnDemandRendering.renderFrameInterval = 4;
                    for (int i = 0; i < 18; i++) yield return null;
                    if (saveEvidence) OnDemandRendering.renderFrameInterval = 1;
                    // Let the resized UI lay out at full rate before reading the framebuffer.
                    yield return null;
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    WriteUiKitPreviewFrame(name + ".png");
                }
                finally { if (saveEvidence) OnDemandRendering.renderFrameInterval = renderInterval; }
            }
        }
    }
}
#endif
