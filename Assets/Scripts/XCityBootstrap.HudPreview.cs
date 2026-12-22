#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureHudPreview()
        {
            Application.runInBackground = true;
            _simSpeed = 0f;
            yield return null;
            var start = _worldV2.City.Terrain.StartPosition;
            _camTarget = new Vector3(start.X, _worldV2.City.Terrain.SampleHeight(start.X, start.Z), start.Z);
            _camDistance = 65f;
            _camPitch = 62f;
            _camYaw = 35f;
            _dayNight.SetMode(LightingMode.Day);
            UpdateCameraTransform();
            DrawWorldV2();

            HudAlert[] warnings = { _powerAlert, _waterAlert, _trafficAlert };
            try { VerifyHudPreview(warnings); }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }

            foreach (HudAlert warning in warnings) SetHudWarning(warning, false);
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("hud.png");
            foreach (HudAlert warning in warnings) SetHudWarning(warning, true);
            _hudWarningsPinned = true;
            SetHint(UiText.PanHintV2);
            yield return null;
            yield return new WaitForEndOfFrame();
            try { VerifyHudLayout(warnings); }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }
            WriteUiKitPreviewFrame("hud-warnings.png");
            _hudWarningsPinned = false;

            SelectTool(BuildTool.Bulldoze);
            yield return null;
            yield return new WaitForEndOfFrame();
            try
            {
                if (!Shown(_bulldozePanelV2) || !Shown(_cameraCluster) ||
                    _bulldozePanelV2.worldBound.Overlaps(_cameraCluster.worldBound))
                    throw new InvalidOperationException("The expanded demolition panel overlaps or hides the camera controls.");
                CheckCameraControlHit(_bulldozePanelV2, new Vector2(.47f, 0f));
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }
            WriteUiKitPreviewFrame("hud-bulldoze.png");

            // Exercise both font weights and the largest badge after the reference shots.
            ExitActiveToolV2();
            var zones = Array.Find(_buildGroups, group => group.Name == UiText.BuildingZones);
            foreach (var tab in zones.Categories)
            {
                OpenBuildPicker(tab);
                yield return null;
                SetHudWarning(_powerAlert, 1);
                SetHudWarning(_waterAlert, 10);
                SetHudWarning(_sewageAlert, 100);
                _peopleHappiness.text = UiText.TopBarPeopleSub(100, 3);
                yield return new WaitForEndOfFrame();
                if (!PreviewStep(VerifyHudLabels)) yield break;
                if (tab.Manual == null) continue;
                PreviewClick(_buildManualButton);
                yield return new WaitForEndOfFrame();
                if (!PreviewStep(VerifyHudLabels)) yield break;
            }

            Debug.Log($"XCITY_HUD {Screen.width}x{Screen.height} budget=pass growth=pass overlays=pass warnings=pass layout=pass");
            Application.Quit();
        }

        private IEnumerator CaptureRoadHudEvidence()
        {
            Application.runInBackground = true;
            bool baseline = HasTerrainArg("-xcityRoadHudBaseline");
            var scene = RestoredCityV2.Create(MapSpec.Classic, sandbox: true);
            var origin = scene.Terrain.StartPosition;
            Vec3 Point(float x, float z) => new Vec3(origin.X + x,
                scene.Terrain.SampleHeight(origin.X + x, origin.Z + z), origin.Z + z);
            var a = Point(-34, 48);
            var b = Point(34, 48);
            var id = scene.Roads.AddEdge(scene.Roads.AddNode(a), scene.Roads.AddNode(b),
                CubicBezier3D.Line(a, b), RoadKind.Avenue);
            TryEnterV2(scene, 0, "Road HUD evidence", false);
            _simSpeed = 0f;
            _camTarget = RoadRibbonRenderer.Vector((a + b) * .5f);
            _camDistance = 117f;
            _camPitch = 66f;
            _camYaw = 0f;
            _dayNight.SetMode(LightingMode.Day);
            UpdateCameraTransform();
            DrawWorldV2();
            SelectTool(BuildTool.Road);
            _activeRoadType = RoadType.Street;
            SetFpsCounter(true);
            SyncRoadQuickToolbarVisibilityV2();
            var top = _hud.Q(className: "x-topbar");
            yield return new WaitForSecondsRealtime(.6f);
            yield return new WaitForEndOfFrame();
            if (!PreviewStep(() =>
            {
                bool sharedRow = _toolExitChipV2.parent == _rqBendBtnV2.parent;
                bool overlaps = _toolExitChipV2.worldBound.Overlaps(_rqBendBtnV2.worldBound);
                bool fpsOnly = System.Text.RegularExpressions.Regex.IsMatch(_fpsText.text, @"^\d+ FPS$");
                Expect(Shown(_roadQuickToolbarV2) && Shown(_toolExitChipV2), "Road controls did not open.");
                Expect(sharedRow != baseline && fpsOnly != baseline, "Road controls or FPS do not match this revision.");
                Debug.Log($"XCITY_ROAD_HUD baseline={baseline} sharedRow={sharedRow} exitOverlapsStraight={overlaps} fpsOnly={fpsOnly}");
                if (!baseline)
                {
                    var straight = _rqBendBtnV2.worldBound;
                    var exit = _toolExitChipV2.worldBound;
                    Expect(!overlaps && Mathf.Abs(straight.center.y - exit.center.y) <= 1f,
                        $"Road controls do not share a row: {straight} and {exit}.");
                    foreach (var child in _rqBendBtnV2.parent.Children())
                        if (child is Button button)
                        {
                            var bounds = button.worldBound;
                            Expect(bounds.width >= 44f && bounds.height >= 44f,
                                $"The {button.text} touch target is smaller than 44 pt: {bounds}.");
                        }
                    Expect(!_fpsText.worldBound.Overlaps(_dockRow[0].worldBound) &&
                        !_fpsText.worldBound.Overlaps(_roadQuickToolbarV2.worldBound) &&
                        !_fpsText.worldBound.Overlaps(_toolExitChipV2.worldBound) &&
                        !_fpsText.worldBound.Overlaps(_buildInfo.worldBound), "The FPS label overlaps another HUD element.");
                }
                WriteUiKitPreviewFrame("road-tools.png");
            })) yield break;

            Vector2 start = _cam.WorldToScreenPoint(RoadRibbonRenderer.Vector(Point(-23, 37)));
            Vector2 end = _cam.WorldToScreenPoint(RoadRibbonRenderer.Vector(Point(24, 35)));
            BeginWorldGestureV2(start);
            ContinueWorldGestureV2(end);
            yield return null;
            yield return new WaitForEndOfFrame();
            if (!PreviewStep(() =>
            {
                Expect(_isCanvasDragging && Shown(_roadLiveMeasureV2) &&
                    _roadLiveMeasureV2.resolvedStyle.visibility == Visibility.Visible,
                    "The fixture did not keep the measurement visible while dragging.");
                var expected = baseline ? Visibility.Visible : Visibility.Hidden;
                Expect(top.resolvedStyle.visibility == expected && _dockRow.resolvedStyle.visibility == expected &&
                    _roadQuickToolbarV2.resolvedStyle.visibility == expected && _fpsText.resolvedStyle.visibility == expected,
                    "HUD visibility does not match this revision while dragging.");
                WriteUiKitPreviewFrame("road-drag.png");
                EndWorldGestureV2(end);
            })) yield break;
            yield return null;
            yield return new WaitForEndOfFrame();
            if (!PreviewStep(() =>
            {
                Expect(!_isCanvasDragging && top.resolvedStyle.visibility == Visibility.Visible &&
                    _dockRow.resolvedStyle.visibility == Visibility.Visible,
                    "The HUD did not restore after release.");
                WriteUiKitPreviewFrame("road-release.png");
                ExitActiveToolV2();
                _camTarget = RoadRibbonRenderer.Vector((a + b) * .5f) - Vector3.right * 18f;
                _camDistance = 85f;
                UpdateCameraTransform();
                DrawWorldV2();
            })) yield break;
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("median-unselected.png");
            if (!PreviewStep(() =>
            {
                Expect(scene.Roads.TryGetEdge(id, out var road) && RoadProfile.Get(road).MedianHalfWidth > 0,
                    "The fixture has no divided road.");
                InspectV2(CityWorldV2.Flat((a + b) * .5f));
                OpenRoadEditV2(road);
                SubmitToolPreview(_infoTabButtons[1]);
                int lines = 0;
                foreach (var guide in _roadGuidesV2)
                {
                    if (guide.positionCount == 0) continue;
                    lines++;
                    if (!baseline)
                    {
                        var midpoint = guide.GetPosition(guide.positionCount / 2);
                        var center = road.Curve.Evaluate(.5f);
                        Expect(Mathf.Abs(midpoint.z - center.Z) - guide.widthMultiplier * .5f > RoadProfile.Get(road).MedianHalfWidth,
                            "The selection guide covers the median.");
                    }
                }
                Expect(lines == (baseline ? 1 : 2), "The selection uses the wrong number of guide lines.");
            })) yield break;
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("median-selected.png");
            Application.Quit();
        }

        private IEnumerator CaptureRoundaboutEvidence()
        {
            Application.runInBackground = true;
            bool baseline = HasTerrainArg("-xcityRoundaboutBaseline");
            bool sixLane = HasTerrainArg("-xcitySixLaneRoundabout");
            bool compact = HasTerrainArg("-xcityCompactRoundabout");
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var center = new Vec3(240, 0, 240);
            var split = new Vec3(252, 0, 240);
            var junction = roads.AddNode(center);
            V2.EntityId intermediate = default, gap = default;
            if (compact)
            {
                byte lanes = sixLane ? (byte)6 : (byte)4;
                AddRadialArm(0, lanes);
                AddRadialArm(90, lanes);
                AddRadialArm(180, lanes);
                AddRadialArm(270, lanes);
            }
            else if (sixLane)
            {
                AddRadialArm(0, 6);
                AddRadialArm(70, 2);
                AddRadialArm(173, 2);
                AddRadialArm(274, 2);
            }
            else
            {
                intermediate = roads.AddNode(split);
                var gapStart = new Vec3(265, 0, 240);
                var gapEnd = new Vec3(281, 0, 240);
                var gapStartNode = roads.AddNode(gapStart);
                var gapEndNode = roads.AddNode(gapEnd);
                roads.AddEdge(junction, intermediate, CubicBezier3D.Line(center, split), RoadKind.Avenue);
                roads.AddEdge(intermediate, gapStartNode, CubicBezier3D.Line(split, gapStart), RoadKind.Avenue);
                gap = roads.AddEdge(gapStartNode, gapEndNode, CubicBezier3D.Line(gapStart, gapEnd), RoadKind.Avenue,
                    RoadElevationMode.Ground, 0, RoadEditFlags.OpenMedian | RoadEditFlags.OpenMedianFull);
                AddArm(gapEndNode, gapEnd, new Vec3(375, 0, 240), RoadKind.Avenue);
                AddArm(junction, center, new Vec3(115, 0, 240), RoadKind.Avenue);
                AddArm(junction, center, new Vec3(240, 0, 115), RoadKind.Street);
            }
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 2_000_000, districts: districts, sandbox: true);
            var city = new RestoredCityV2(new CityEconomyV2(buildings, districts), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);

            if (!PreviewStep(() =>
            {
                TryEnterV2(city, 0, "Roundabout evidence", false);
                _simSpeed = 0;
                _camTarget = compact ? RoadRibbonRenderer.Vector(center) : sixLane ? new Vector3(245, 0, 240) : new Vector3(240, 0, 224);
                _camDistance = compact ? 92f : 132f;
                _camPitch = compact ? 84f : 65f;
                _camYaw = !compact && sixLane ? 270f : 0f;
                _dayNight.SetMode(LightingMode.Day);
                UpdateCameraTransform();
                SelectTool(BuildTool.Roundabout);
                _roundaboutRadiusV2 = compact ? RoadBuilderV2.RoundaboutSmallRadius : RoadBuilderV2.RoundaboutMediumRadius;
                ReviewRoundaboutV2(new Vec2(center.X, center.Z));
                Expect(_roundaboutReviewV2 != null && _roundaboutReviewV2.Open &&
                    _roundaboutReviewV2.Confirm.enabledSelf != baseline, "Wrong roundabout confirmation state.");
                if (baseline)
                    Expect(_roundaboutReviewV2.Quote.Contains(UiText.RoadFailure(RoadBuildFailure.TooShort)),
                        "The baseline did not reject the short first edge.");
                Debug.Log($"XCITY_ROUNDABOUT_EVIDENCE baseline={baseline} preview={_roundaboutReviewV2.Quote}");
                DrawWorldV2();
            })) yield break;
            yield return null;
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("roundabout-review.png");

            if (!baseline)
            {
                if (!PreviewStep(() =>
                {
                    ConfirmRoundaboutV2();
                    Expect(!roads.TryGetNode(junction, out _), "The roundabout did not replace the original junction.");
                    if (!compact && !sixLane)
                        Expect(!roads.TryGetNode(intermediate, out _) && roads.EdgeCount == 9 &&
                            roads.TryGetEdge(gap, out var opening) && opening.OpenMedian,
                            "The roundabout did not preserve the median opening.");
                    DrawWorldV2();
                })) yield break;
                yield return null;
                yield return new WaitForEndOfFrame();
                WriteUiKitPreviewFrame("roundabout-built.png");
                if (sixLane && !compact)
                {
                    if (!PreviewStep(() =>
                    {
                        const float bearing = 121.5f;
                        var direction = new Vec3(Mathf.Cos(bearing * Mathf.Deg2Rad), 0, Mathf.Sin(bearing * Mathf.Deg2Rad));
                        var end = center + direction * RoadBuilderV2.RoundaboutMediumRadius;
                        var anchors = new System.Collections.Generic.List<EntityId>();
                        roads.QueryNodesInRadius(new Vec2(end.X, end.Z), .05f, anchors);
                        Expect(anchors.Count == 1, "The preview needs a node on the roundabout.");
                        var request = new RoadBuildRequest
                        {
                            Curve = CubicBezier3D.Line(center + direction * 100f, end),
                            Kind = RoadKind.Street, LaneFlags = 6, EndNode = anchors[0]
                        };
                        Expect(RoadBuilderV2.QuoteRoad(roads, terrain, request, out var plan), "Could not quote the six-lane preview.");
                        _camYaw = 270f - bearing;
                        _camTarget = RoadRibbonRenderer.Vector(end);
                        UpdateCameraTransform();
                        DrawRoadGhostV2(0f, plan);
                        DrawWorldV2();
                    })) yield break;
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    WriteUiKitPreviewFrame("roundabout-six-lane-ghost.png");
                }
            }
            Application.Quit();

            void AddArm(EntityId startNode, Vec3 start, Vec3 end, RoadKind kind) =>
                roads.AddEdge(startNode, roads.AddNode(end), CubicBezier3D.Line(start, end), kind);

            void AddRadialArm(float degrees, byte lanes)
            {
                float angle = degrees * Mathf.Deg2Rad;
                var end = center + new Vec3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 100;
                roads.AddEdge(junction, roads.AddNode(end), CubicBezier3D.Line(center, end), RoadKind.Street, laneFlags: lanes);
            }
        }

        private IEnumerator CaptureWasteEvidence()
        {
            Application.runInBackground = true;
            bool baseline = HasTerrainArg("-xcityWasteBaseline");
            var terrain = new ContinuousHeightmap(513, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(20, 0, 90);
            var b = new Vec3(460, 0, 90);
            var c = new Vec3(1900, 0, 90);
            var join = roads.AddNode(b);
            roads.AddEdge(roads.AddNode(a), join, CubicBezier3D.Line(a, b), RoadKind.Street);
            roads.AddEdge(join, roads.AddNode(c), CubicBezier3D.Line(b, c), RoadKind.Street);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 2_000_000, districts: districts, sandbox: true);
            var city = new RestoredCityV2(new CityEconomyV2(buildings, districts), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);
            BuildingEntity depot = default, near = default, far = default;
            if (!PreviewStep(() =>
            {
                Place(BuildingModel.DieselPlant, 55, 106);
                depot = Place(BuildingModel.Landfill, 148, 105);
                float gate = depot.Access.RoadPoint.X;
                near = Place(BuildingModel.RowHouse, gate + 700, 75);
                far = Place(BuildingModel.RowHouse, gate + 1550, 75);
                buildings.GetSimulationRef(near.Id).ResidentCount = 12;
                buildings.GetSimulationRef(far.Id).ResidentCount = 12;
                city.Economy.Utilities.RefreshUtilities(12);
                city.Economy.Services.Refresh(buildings);
                TryEnterV2(city, 0, "Waste coverage evidence", false);
                _simSpeed = 0;
                _camTarget = new Vector3(164, 0, 95);
                _camDistance = 162f;
                _camPitch = 63f;
                _camYaw = 0f;
                _dayNight.SetMode(LightingMode.Day);
                UpdateCameraTransform();
                RefreshTopBarV2();
                int alerts = _wasteAlertCount;
                Expect(alerts == (baseline ? 2 : 1), $"Expected missing collection for {(baseline ? 2 : 1)} homes, saw {alerts}.");
                _hudWarningsPinned = true;
                SetBuildBarOverlay(CityOverlayMode.Garbage);
                InspectV2(depot.Footprint.Center);
                DrawWorldV2();
            })) yield break;
            yield return null;
            yield return new WaitForEndOfFrame();
            if (!PreviewStep(() =>
            {
                Expect(_inspectBuildingV2 == depot.Id && Shown(_infoServices) &&
                    _infoWarnings[3] == (baseline ? UiText.InspectorMissingGarbage : null),
                    $"Landfill collection status is {_infoWarnings[3]}.");
                WriteUiKitPreviewFrame("waste-landfill.png");
                _camTarget = new Vector3(near.Position.X, 0, 95);
                UpdateCameraTransform();
                DrawWorldV2();
                InspectV2(near.Footprint.Center);
            })) yield break;
            yield return new WaitForEndOfFrame();
            if (!PreviewStep(() =>
            {
                Expect(_inspectBuildingV2 == near.Id &&
                    _infoWarnings[3] == (baseline ? UiText.InspectorMissingGarbage : null),
                    $"Near home collection status is {_infoWarnings[3]}.");
                WriteUiKitPreviewFrame("waste-near-home.png");
                _camTarget = new Vector3(far.Position.X, 0, 95);
                UpdateCameraTransform();
                DrawWorldV2();
                InspectV2(far.Footprint.Center);
            })) yield break;
            yield return new WaitForEndOfFrame();
            if (!PreviewStep(() =>
            {
                Expect(_inspectBuildingV2 == far.Id && _infoWarnings[3] == UiText.InspectorMissingGarbage,
                    $"Far home collection status is {_infoWarnings[3]}.");
                WriteUiKitPreviewFrame("waste-far-home.png");
                CloseInfoView();
                _camTarget = new Vector3(164, 0, 95);
                UpdateCameraTransform();
                for (int frame = 0; frame < 8; frame++) _worldV2.Step(.1f);
                int cursor = 0, trucks = 0;
                for (int i = 0; i < _worldV2.VehicleCount; i++)
                {
                    if (!_worldV2.TryNextVehicle(ref cursor, out var id)) break;
                    if (_worldV2.TryGetVehicle(id, out var vehicle) && vehicle.Role == VehicleRole.Garbage && !vehicle.Parked)
                        trucks++;
                }
                int homes = ((buildings.GetSimulationRef(near.Id).Coverage & CoverageV2.Garbage) != 0 ? 1 : 0) +
                    ((buildings.GetSimulationRef(far.Id).Coverage & CoverageV2.Garbage) != 0 ? 1 : 0);
                Expect((trucks > 0) != baseline, $"Waste truck count is {trucks}.");
                Debug.Log($"XCITY_WASTE_EVIDENCE baseline={baseline} servedHomes={homes}/2 wasteAlerts={_wasteAlertCount} movingTrucks={trucks}");
                DrawWorldV2();
            })) yield break;
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("waste-dispatch.png");
            Application.Quit();

            BuildingEntity Place(BuildingModel model, float x, float z)
            {
                Expect(buildings.TryPlaceManual(model, new Vec2(x, z), 0, 1, out var placement),
                    $"Could not place {model}.");
                Expect(buildings.TryGet(placement.BuildingId, out var result), $"Missing {model}.");
                return result;
            }
        }

        // UI Toolkit buttons take no synthetic clicks here, so this calls what each button is wired to.
        private void VerifyHudPreview(HudAlert[] warnings)
        {
            ToggleBudget();
            if (!BudgetOpen) throw new InvalidOperationException("The money stat did not open the budget.");
            ToggleBudget();
            ToggleGrowthOutlook();
            if (!GrowthOutlookOpen) throw new InvalidOperationException("The population stat did not open the growth outlook.");
            ToggleGrowthOutlook();
            if (GrowthOutlookOpen) throw new InvalidOperationException("The growth outlook did not close.");

            ToggleBuildPicker(_overlayCategory);
            if (_openBuildCategory != _overlayCategory || !Shown(_buildPicker))
                throw new InvalidOperationException("The HUD overlay button did not open the overlay picker.");
            ToggleBuildPicker(_overlayCategory);
            SetBuildBarOverlay(CityOverlayMode.Power);
            ToggleBuildPicker(_overlayCategory);
            int powerCard = Array.FindIndex(_overlayCategory.Options, option => option.Overlay == CityOverlayMode.Power);
            if (SelectedOverlay != CityOverlayMode.Power || !Shown(_overlayOffButton) || !_overlayOffButton.enabledSelf ||
                powerCard < 0 || !_overlayCategory.Cards[powerCard].Root.ClassListContains("x-build-card--selected"))
                throw new InvalidOperationException("Reopening the picker lost the selected overlay or its off control.");
            TurnOverlayOff();
            if (SelectedOverlay != CityOverlayMode.None || _overlayOffButton.enabledSelf)
                throw new InvalidOperationException("The overlay off control did not clear the overlay.");

            var economy = _worldV2.City.Economy;
            bool[] expected =
            {
                economy.Utilities.UnpoweredZones > 0 || economy.WaitingZones(ZoneGrowthReason.NoPower) > 0,
                economy.Utilities.UnwateredZones > 0 || economy.WaitingZones(ZoneGrowthReason.NoWater) > 0,
                economy.Traffic.HasTrafficJam
            };
            for (int i = 0; i < warnings.Length; i++) SetHudWarning(warnings[i], !expected[i]);
            RefreshTopBar();
            for (int i = 0; i < warnings.Length; i++)
                if (AlertShown(warnings[i]) != expected[i])
                    throw new InvalidOperationException($"The HUD warning for {warnings[i].Mode} disagrees with the city.");

            foreach (HudAlert warning in warnings)
            {
                SetHudWarning(warning, true);
                ShowAlertOverlay(warning.Mode);
                if (SelectedOverlay != warning.Mode || _openBuildCategory != null)
                    throw new InvalidOperationException($"The HUD warning for {warning.Mode} did not activate its overlay.");
            }
            SetBuildBarOverlay(CityOverlayMode.None);

            SelectTool(BuildTool.Bulldoze);
            if (!Shown(_bulldozePanelV2) || _bulldozeChipsV2.Length != 5 || Shown(_bulldozeExpandHandleV2) || Shown(_infoExpandHandle))
                throw new InvalidOperationException("Demolition did not open with five filters and its own right-edge control.");
            SetBulldozePanelCollapsedV2(true);
            if (Shown(_bulldozePanelV2) || !Shown(_bulldozeExpandHandleV2) || Shown(_infoExpandHandle))
                throw new InvalidOperationException("The collapsed demolition panel did not show its expand tab alone.");
            SetBulldozePanelCollapsedV2(false);
            SetBuildBarOverlay(CityOverlayMode.Power);
            SelectBulldozeFilterV2(BulldozeFilterMode.UtilitiesAndUnderground);
            if (SelectedOverlay != CityOverlayMode.Underground || BulldozeAllows(BulldozeFilterMode.Roads) ||
                _bulldozeSubtitleV2.text != UiText.BulldozeFilterUtilities)
                throw new InvalidOperationException("The underground demolition filter did not switch targets and overlay.");
            SelectBulldozeFilterV2(BulldozeFilterMode.All);
            if (SelectedOverlay != CityOverlayMode.Power)
                throw new InvalidOperationException("Switching demolition filters did not restore the prior overlay.");

            SelectTool(BuildTool.Residential);
            if (Shown(_bulldozePanelV2) || Shown(_bulldozeExpandHandleV2))
                throw new InvalidOperationException("Demolition controls stayed visible after switching tools.");
            if (!Shown(_buildingStylePicker) || !Shown(_toolExitChipV2) || _toolExitChipV2.parent != _buildingStyleHeader)
                throw new InvalidOperationException("The exit button did not move inside the zoning panel.");
            ExitActiveToolV2();
        }

        private void VerifyHudLabels()
        {
            CheckLine(_peopleHappiness);
            foreach (var alert in new[] { _powerAlert, _waterAlert, _sewageAlert })
            {
                if (!AlertShown(alert)) continue;
                CheckLine(alert.Button.Q<Label>(className: "x-alert__text"));
                if (Shown(alert.CountLabel)) CheckLine(alert.CountLabel);
            }
            foreach (var tab in _openBuildCategory.Group.Categories)
            {
                CheckLine(tab.Tab.Q<Label>(className: "x-picker__tab-label"));
                Expect(Inside(tab.Tab.worldBound, tab.Group.Tabs.worldBound),
                    $"Clipped zoning tab: {tab.Name}");
            }
            if (Shown(_buildModeSwitch))
            {
                CheckLine(_buildAutoButton);
                CheckLine(_buildManualButton);
            }

            void CheckLine(TextElement label)
            {
                var size = MeasurePreviewText(label, label.contentRect.width, false);
                var button = label as Button ?? label.GetFirstAncestorOfType<Button>();
                Expect(label.resolvedStyle.whiteSpace == WhiteSpace.NoWrap &&
                    Inside(label.worldBound, button.worldBound) &&
                    label.contentRect.width + 1f >= size.x && label.contentRect.height + 1f >= size.y,
                    $"HUD label '{label.text}' needs one line {size}, got {label.contentRect}.");
            }
        }

        // Every HUD part stays inside the safe area, and no two overlap.
        private void VerifyHudLayout(HudAlert[] warnings)
        {
            Rect safe = _ui.Safe.worldBound;
            var parts = new System.Collections.Generic.List<(string Name, Rect Bounds)>();
            foreach (VisualElement island in _hud.Q(className: "x-topbar").Children())
                if (!island.ClassListContains("x-topbar__spacer")) parts.Add(("top bar", island.worldBound));
            foreach (HudAlert warning in warnings) parts.Add(($"{warning.Mode} alert", warning.Button.worldBound));
            parts.Add(("hint", _hint.worldBound));
            parts.Add(("dock", _dockRow[0].worldBound));
            parts.Add(("camera", _cameraCluster.worldBound));
            for (int i = 0; i < parts.Count; i++)
            {
                Rect a = parts[i].Bounds;
                if (a.width <= 0f || a.height <= 0f)
                    throw new InvalidOperationException($"The HUD {parts[i].Name} has no size.");
                if (a.xMin < safe.xMin - .5f || a.xMax > safe.xMax + .5f || a.yMin < safe.yMin - .5f || a.yMax > safe.yMax + .5f)
                    throw new InvalidOperationException($"The HUD {parts[i].Name} leaves the safe area: {a} outside {safe}.");
                for (int j = i + 1; j < parts.Count; j++)
                    if (a.Overlaps(parts[j].Bounds))
                        throw new InvalidOperationException($"The HUD {parts[i].Name} overlaps the {parts[j].Name}.");
            }
        }
    }
}
#endif
