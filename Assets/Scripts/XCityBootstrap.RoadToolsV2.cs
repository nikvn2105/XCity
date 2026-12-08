using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;

namespace XCity
{
    // V2 road tools: sidewalks, per-edge road edits and road undo.
    public partial class XCityBootstrap
    {
        private static readonly RoadKind[] EditKindsV2 =
            { RoadKind.Street, RoadKind.OneWay, RoadKind.Avenue, RoadKind.Boulevard, RoadKind.Pedestrian };
        private V2.EntityId _editEdgeV2;
        private RoadKind _editKindV2;
        private byte _editLaneFlagsV2;
        private RoadEditFlags _editFlagsV2;
        private ToolReview _roadEditV2;
        private Button _roadEditKindButtonV2, _roadEditLanesButtonV2, _roadEditTreesButtonV2;
        private float _roundaboutRadiusV2 = RoadBuilderV2.RoundaboutMediumRadius;
        private V2.EntityId _roundaboutNodeV2;
        private ToolReview _roundaboutReviewV2;
        private Button _roundaboutSizeBtnV2;
        private V2.Vec2 _waterSourceCenterV2;
        private float _waterSourceElevationV2 = 2f;
        private float _waterSourceRadiusV2 = 32f;
        private ToolReview _waterSourceReviewV2;
        private Button _waterSourceRadiusBtnV2;
        private V2.Vec2 _interchangeCenterV2;
        private float _interchangeYawDegV2;
        private bool _interchangeSnappedToRoadV2;
        private ToolReview _interchangeReviewV2;

        private static readonly float[] ParallelRoadSpacingsV2 = { 8f, 12f, 16f, 24f, 32f };
        private bool _parallelRoadModeV2;
        private float _parallelRoadSpacingV2 = RoadBuilderV2.DefaultParallelSpacing;
        private bool _parallelRoadOppositeV2 = true;
        private ParallelRoadBuildPlan _parallelRoadPlanV2;
        private Button _parallelModeBtnV2, _parallelSpacingBtnV2, _parallelDirBtnV2;

        private void EnsureParallelRoadControlsV2(ToolReview review)
        {
            if (review == null || _parallelModeBtnV2 != null) return;
            var row = review.AddOptionRow();
            _parallelModeBtnV2 = XUi.Button("Song song: Tắt", ToggleParallelRoadModeV2, ButtonKind.Secondary);
            _parallelSpacingBtnV2 = XUi.Button("12m", CycleParallelRoadSpacingV2, ButtonKind.Secondary);
            _parallelDirBtnV2 = XUi.Button("Ngược chiều", ToggleParallelRoadDirectionV2, ButtonKind.Secondary);
            row.Add(_parallelModeBtnV2);
            row.Add(_parallelSpacingBtnV2);
            row.Add(_parallelDirBtnV2);
            RefreshParallelRoadControlsV2();
        }

        private void ToggleParallelRoadModeV2()
        {
            _parallelRoadModeV2 = !_parallelRoadModeV2;
            RefreshParallelRoadControlsV2();
            if (_endV2.HasValue) RequoteRoadV2();
            ShowRoadReviewV2();
        }

        private void CycleParallelRoadSpacingV2()
        {
            int nextIdx = 0;
            for (int i = 0; i < ParallelRoadSpacingsV2.Length; i++)
            {
                if (ParallelRoadSpacingsV2[i] > _parallelRoadSpacingV2 + 0.25f)
                {
                    nextIdx = i;
                    break;
                }
            }
            _parallelRoadSpacingV2 = ParallelRoadSpacingsV2[nextIdx];
            RefreshParallelRoadControlsV2();
            if (_parallelRoadModeV2 && _endV2.HasValue) RequoteRoadV2();
            ShowRoadReviewV2();
        }

        private void ToggleParallelRoadDirectionV2()
        {
            _parallelRoadOppositeV2 = !_parallelRoadOppositeV2;
            RefreshParallelRoadControlsV2();
            if (_parallelRoadModeV2 && _endV2.HasValue) RequoteRoadV2();
            ShowRoadReviewV2();
        }

        private void RefreshParallelRoadControlsV2()
        {
            if (_parallelModeBtnV2 == null) return;
            _parallelModeBtnV2.text = _parallelRoadModeV2 ? "Song song: Bật" : "Song song: Tắt";
            _parallelModeBtnV2.EnableInClassList("x-button--active", _parallelRoadModeV2);
            _parallelSpacingBtnV2.text = $"{Mathf.RoundToInt(_parallelRoadSpacingV2)}m";
            SetShown(_parallelSpacingBtnV2, _parallelRoadModeV2);
            _parallelDirBtnV2.text = _parallelRoadOppositeV2 ? "Ngược chiều" : "Cùng chiều";
            _parallelDirBtnV2.EnableInClassList("x-button--active", _parallelRoadOppositeV2);
            SetShown(_parallelDirBtnV2, _parallelRoadModeV2);
        }

        private Glass _roadQuickToolbarV2;
        private Button _rqBendBtnV2, _rqElevDownBtnV2, _rqElevUpBtnV2, _rqSnapBtnV2, _rqLanesBtnV2;
        private Label _rqElevLabelV2;
        private float _rqCachedBend = float.NaN;
        private float _rqCachedLift = float.NaN;
        private bool _rqCachedSnap;
        private int _rqCachedLanes = -1;
        private bool _rqCachedWidePed;
        private int _rqCachedRoadType = -1;

        private bool RoadQuickToolbarVisibleV2 => RoadToolV2 && !ViewingMap && ToolControlsVisible &&
            !BuildActionPanelOpen && !MainMenuOpen && !SettingsOpen && !BudgetOpen && !TrainBuilderOpen && !WorldMapOpen &&
            !GrowthOutlookOpen && !_infoOpen && _reviewV2?.Open != true;

        private void SyncRoadQuickToolbarVisibilityV2()
        {
            bool visible = RoadQuickToolbarVisibleV2;
            if (!visible)
            {
                if (_roadQuickToolbarV2 != null && Shown(_roadQuickToolbarV2))
                    SetShown(_roadQuickToolbarV2, false);
                return;
            }
            if (_roadQuickToolbarV2 == null) CreateRoadQuickToolbarV2();
            if (!Shown(_roadQuickToolbarV2)) SetShown(_roadQuickToolbarV2, true);
            RefreshRoadQuickToolbarV2();
        }

        private void CreateRoadQuickToolbarV2()
        {
            _roadQuickToolbarV2 = XUi.Panel();
            _roadQuickToolbarV2.AddToClassList("x-zone-tools");
            var row = AddZoneRow(_roadQuickToolbarV2);
            _rqBendBtnV2 = AddZoneChoice(row, "Thẳng", ToggleQuickRoadBendV2);
            _rqElevDownBtnV2 = AddZoneChoice(row, "−2m", () => AdjustV2Elevation(-2));
            _rqElevLabelV2 = HudText("0m", XUi.Caption, "x-zone-tools__title");
            row.Add(_rqElevLabelV2);
            _rqElevUpBtnV2 = AddZoneChoice(row, "+2m", () => AdjustV2Elevation(2));
            _rqSnapBtnV2 = AddZoneChoice(row, UiText.RoadSnapOn, ToggleRoadSnap);
            _rqLanesBtnV2 = AddZoneChoice(row, UiText.RoadLanesButton(2), CycleQuickRoadLanesV2);
            _hud.Add(_roadQuickToolbarV2);
        }

        private void ToggleQuickRoadBendV2()
        {
            _bendV2 = Mathf.Abs(_bendV2) > 0.01f ? 0f : 0.22f;
            _bendWasCenteredV2 = Mathf.Abs(_bendV2) <= 0.01f;
            if (_endV2.HasValue) RequoteRoadV2();
            RefreshRoadQuickToolbarV2();
        }

        private void CycleQuickRoadLanesV2()
        {
            CycleBuildRoadLanesV2();
            // Keep review closed if user was only pre-configuring before dragging.
            if (!_startV2.HasValue && _reviewV2?.Open == true) _reviewV2.Hide();
            RefreshRoadQuickToolbarV2();
        }

        private void RefreshRoadQuickToolbarV2()
        {
            if (_roadQuickToolbarV2 == null) return;
            var kind = CurrentSelectedRoadKindV2();
            int displayLanes = _roadLanesV2 > 0
                ? RoadProfile.LaneCountOf(kind, (byte)_roadLanesV2)
                : RoadProfile.DefaultLaneCount(kind);
            bool curved = Mathf.Abs(_bendV2) > 0.01f;
            bool snap = RoadSnapEnabledV2;
            if (_rqCachedBend == _bendV2 && _rqCachedLift == _liftV2 && _rqCachedSnap == snap &&
                _rqCachedLanes == displayLanes && _rqCachedWidePed == _roadWidePedV2 && _rqCachedRoadType == (int)_activeRoadType)
                return;
            _rqCachedBend = _bendV2;
            _rqCachedLift = _liftV2;
            _rqCachedSnap = snap;
            _rqCachedLanes = displayLanes;
            _rqCachedWidePed = _roadWidePedV2;
            _rqCachedRoadType = (int)_activeRoadType;

            _rqBendBtnV2.text = curved ? "Cong" : "Thẳng";
            SelectZoneChoice(_rqBendBtnV2, curved);
            int liftM = Mathf.RoundToInt(_liftV2);
            _rqElevLabelV2.text = liftM > 0 ? $"+{liftM}m" : $"{liftM}m";
            _rqSnapBtnV2.text = snap ? UiText.RoadSnapOn : UiText.RoadSnapOff;
            SelectZoneChoice(_rqSnapBtnV2, snap);
            _rqLanesBtnV2.text = kind == RoadKind.Pedestrian
                ? UiText.RoadPedSizeButton(_roadWidePedV2)
                : UiText.RoadLanesButton(displayLanes);
        }

        private static string FormatCityEventStartedV2(CityEventKind kind) => kind switch
        {
            CityEventKind.Heatwave => "Nắng nóng kéo dài: nhu cầu điện & nước tăng +25%.",
            CityEventKind.Storm => "Mưa bão: năng lực lưu thông giao thông giảm.",
            CityEventKind.Festival => "Lễ hội thành phố: doanh thu thương mại +20%, phố đi bộ nhộn nhịp!",
            _ => ""
        };

        private static string FormatCityEventEndedV2(CityEventKind kind) => kind switch
        {
            CityEventKind.Heatwave => "Đợt nắng nóng đã kết thúc, điện nước trở lại bình thường.",
            CityEventKind.Storm => "Mưa bão đã tan, giao thông lưu thông trở lại.",
            CityEventKind.Festival => "Lễ hội thành phố đã khép lại.",
            _ => ""
        };

        private static string FormatDisasterStartedV2(CityDisasterKind kind) => kind switch
        {
            CityDisasterKind.FlashFlood => UiText.DisasterFlashFloodStarted,
            CityDisasterKind.IndustrialWildfire => UiText.DisasterWildfireStarted,
            _ => ""
        };

        private static string FormatDisasterEndedV2(CityDisasterKind kind) => kind switch
        {
            CityDisasterKind.FlashFlood => UiText.DisasterFlashFloodEnded,
            CityDisasterKind.IndustrialWildfire => UiText.DisasterWildfireEnded,
            _ => ""
        };

        private bool QuoteParallelRoadV2(in RoadBuildRequest request)
        {
            var city = _worldV2.City;
            bool ok = RoadBuilderV2.QuoteParallelRoad(city.Roads, city.Terrain, request,
                _parallelRoadSpacingV2, _parallelRoadOppositeV2, out _parallelRoadPlanV2);
            if (ok && _parallelRoadPlanV2.Primary.NewEdges.Count > 0 && _parallelRoadPlanV2.Secondary.NewEdges.Count > 0)
            {
                _doubleRailGuideV2[0] = _parallelRoadPlanV2.Primary.NewEdges[0];
                _doubleRailGuideV2[1] = _parallelRoadPlanV2.Secondary.NewEdges[0];
                ShowRoadGuidesV2(_doubleRailGuideV2);
            }
            return ok;
        }

        private bool TryCommitParallelRoadV2()
        {
            if (_parallelRoadPlanV2?.IsValid != true) return false;
            var city = _worldV2.City;
            int cost = _parallelRoadPlanV2.EstimatedCost;
            if (cost > city.Economy.AvailableFunds) return false;
            if (!RoadBuilderV2.CommitParallelRoad(city.Roads, city.Terrain, _parallelRoadPlanV2, out var record)) return false;
            _worldV2.RememberChange(record.Undo, record.Redo);
            city.Zones.SyncWithRoadNetwork();
            _parallelRoadPlanV2 = null;
            _cityDirty = true;
            _audio?.PlayBuild(BuildMaterialKind.RoadAsphalt);
            XCityHaptics.Build();
            CancelWorldGestureV2();
            return true;
        }

        private bool CanUndoV2 => _worldV2?.CanUndo == true;

        private bool UndoWorldV2() => _worldV2.UndoTerrain();

        private void RedoWorldV2()
        {
            CancelWorldGestureV2();
            if (_worldV2.RedoBuild()) _audio?.PlayBuild(BuildMaterialKind.Default);
        }

        private RoadKind ToolRoadKindV2(RoadKind fallback) => _activeTool switch
        {
            BuildTool.Sidewalk => RoadKind.Pedestrian,
            _ => fallback
        };

        private readonly List<LineRenderer> _roadGuidesV2 = new List<LineRenderer>();
        private readonly List<LaneId> _trafficRouteLanesV2 = new List<LaneId>(64);
        private readonly List<Vector3> _trafficRoutePointsV2 = new List<Vector3>(128);
        private bool _trafficRoutesActiveV2;
        private V2.EntityId _trafficRoutesEdgeV2;
        private const int MaxRenderedTrafficRoutesV2 = 32;

        private static readonly Color RouteColorCarV2 = new Color(0.24f, 0.68f, 1.0f, 0.95f);
        private static readonly Color RouteColorScooterV2 = new Color(0.20f, 0.92f, 0.78f, 0.95f);
        private static readonly Color RouteColorFreightV2 = new Color(1.0f, 0.62f, 0.16f, 0.95f);
        private static readonly Color RouteColorBusV2 = new Color(0.24f, 0.88f, 0.42f, 0.95f);
        private static readonly Color RouteColorEmergencyV2 = new Color(1.0f, 0.25f, 0.25f, 0.95f);
        private static readonly Color RouteColorPedestrianV2 = new Color(0.86f, 0.42f, 1.0f, 0.95f);

        private static Color RouteColorForVehicleV2(in VehicleAgent agent) => agent.Role switch
        {
            VehicleRole.Bus => RouteColorBusV2,
            VehicleRole.Freight or VehicleRole.Garbage or VehicleRole.Hearse => RouteColorFreightV2,
            VehicleRole.Emergency => RouteColorEmergencyV2,
            VehicleRole.Car when VehicleScaleCatalog.IsResidentScooterVariant(agent.VisualVariant) => RouteColorScooterV2,
            _ => RouteColorCarV2
        };

        private LineRenderer AcquireRoadGuideV2(int index, float width)
        {
            while (_roadGuidesV2.Count <= index)
            {
                var guide = new GameObject("V2 road guide").AddComponent<LineRenderer>();
                guide.transform.SetParent(transform, false);
                guide.sharedMaterial = _roadMat;
                guide.widthMultiplier = width;
                _roadGuidesV2.Add(guide);
            }
            var lr = _roadGuidesV2[index];
            lr.widthMultiplier = width;
            return lr;
        }

        private void ClearTrafficRoutesV2()
        {
            _trafficRoutesActiveV2 = false;
            _trafficRoutesEdgeV2 = default;
            for (int i = 0; i < _roadGuidesV2.Count; i++)
                _roadGuidesV2[i].positionCount = 0;
        }

        private int ShowTrafficRoutesForEdgeV2(V2.EntityId targetEdgeId)
        {
            _trafficRoutesEdgeV2 = targetEdgeId;
            _trafficRoutesActiveV2 = targetEdgeId.IsValid;
            if (!targetEdgeId.IsValid || _worldV2 == null)
            {
                ClearTrafficRoutesV2();
                return 0;
            }
            var roads = _worldV2.City.Roads;
            var lanes = _worldV2.City.Lanes;
            var fleet = roads.ActiveFleet;
            if (fleet == null || lanes == null)
            {
                for (int i = 0; i < _roadGuidesV2.Count; i++) _roadGuidesV2[i].positionCount = 0;
                return 0;
            }

            var edgeLanes = lanes.EdgeLanes;
            var connectors = lanes.Connectors;
            int drawn = 0;
            int vehicleCount = fleet.Count;
            for (int i = 0; i < vehicleCount && drawn < MaxRenderedTrafficRoutesV2; i++)
            {
                var agent = fleet.GetVehicle(i);
                if (!agent.Active || agent.Parked) continue;
                if (!fleet.TryCopyVehicleRoute(agent.Id, _trafficRouteLanesV2) || _trafficRouteLanesV2.Count == 0) continue;

                bool passesTarget = false;
                for (int k = 0; k < _trafficRouteLanesV2.Count; k++)
                {
                    var lid = _trafficRouteLanesV2[k];
                    if (!lid.IsValid) continue;
                    if (!lid.IsConnector)
                    {
                        if ((uint)lid.Index < (uint)edgeLanes.Count && edgeLanes[lid.Index].EdgeId == targetEdgeId)
                        {
                            passesTarget = true;
                            break;
                        }
                    }
                    else if ((uint)lid.Index < (uint)connectors.Count)
                    {
                        var conn = connectors[lid.Index];
                        if ((uint)conn.Incoming.Index < (uint)edgeLanes.Count && edgeLanes[conn.Incoming.Index].EdgeId == targetEdgeId)
                        {
                            passesTarget = true;
                            break;
                        }
                    }
                }
                if (!passesTarget) continue;

                _trafficRoutePointsV2.Clear();
                float yLift = 0.35f + (drawn % 5) * 0.04f;
                for (int k = 0; k < _trafficRouteLanesV2.Count; k++)
                {
                    var lid = _trafficRouteLanesV2[k];
                    if (!lid.IsValid) continue;
                    if (!lid.IsConnector && (uint)lid.Index < (uint)edgeLanes.Count)
                    {
                        var el = edgeLanes[lid.Index];
                        if (_trafficRoutePointsV2.Count == 0)
                            _trafficRoutePointsV2.Add(RoadRibbonRenderer.Vector(el.StartPos) + Vector3.up * yLift);
                        if (el.Length > 12f)
                        {
                            lanes.SampleLane(lid, el.Length * 0.5f, out var mid, out _);
                            _trafficRoutePointsV2.Add(RoadRibbonRenderer.Vector(mid) + Vector3.up * yLift);
                        }
                        _trafficRoutePointsV2.Add(RoadRibbonRenderer.Vector(el.EndPos) + Vector3.up * yLift);
                    }
                    else if (lid.IsConnector && (uint)lid.Index < (uint)connectors.Count)
                    {
                        var conn = connectors[lid.Index];
                        lanes.SampleLane(lid, conn.Length * 0.5f, out var mid, out _);
                        _trafficRoutePointsV2.Add(RoadRibbonRenderer.Vector(mid) + Vector3.up * yLift);
                    }
                }
                if (_trafficRoutePointsV2.Count < 2) continue;

                var guide = AcquireRoadGuideV2(drawn, 0.55f);
                var tint = RouteColorForVehicleV2(agent);
                guide.startColor = guide.endColor = tint;
                guide.positionCount = _trafficRoutePointsV2.Count;
                for (int p = 0; p < _trafficRoutePointsV2.Count; p++)
                    guide.SetPosition(p, _trafficRoutePointsV2[p]);
                drawn++;
            }

            // Also draw pedestrian crosswalk/sidewalk indicator along the target road when sidewalk exists.
            if (drawn < MaxRenderedTrafficRoutesV2 && roads.TryGetEdge(targetEdgeId, out var targetEdge))
            {
                var profile = RoadProfile.Get(targetEdge);
                if (profile.SidewalkWidth > 0f && lanes.Sidewalks != null)
                {
                    var swEdges = lanes.Sidewalks.Edges;
                    for (int s = 0; s < swEdges.Count && drawn < MaxRenderedTrafficRoutesV2; s++)
                    {
                        var sw = swEdges[s];
                        if (sw.RoadEdgeId != targetEdgeId || sw.IsCrosswalk || sw.Points == null || sw.Points.Count < 2) continue;
                        var guide = AcquireRoadGuideV2(drawn, 0.25f);
                        guide.startColor = guide.endColor = RouteColorPedestrianV2;
                        guide.positionCount = sw.Points.Count;
                        for (int p = 0; p < sw.Points.Count; p++)
                            guide.SetPosition(p, RoadRibbonRenderer.Vector(sw.Points[p]) + Vector3.up * 0.28f);
                        drawn++;
                    }
                }
            }

            for (int i = drawn; i < _roadGuidesV2.Count; i++)
                _roadGuidesV2[i].positionCount = 0;
            return drawn;
        }

        private void ShowRoadGuidesV2(CubicBezier3D[] curves)
        {
            _trafficRoutesActiveV2 = false;
            for (int i = curves.Length; i < _roadGuidesV2.Count; i++) _roadGuidesV2[i].positionCount = 0;
            for (int i = 0; i < curves.Length; i++)
            {
                var guide = AcquireRoadGuideV2(i, .45f);
                guide.startColor = guide.endColor = Color.white;
                guide.positionCount = 2;
                guide.SetPosition(0, RoadRibbonRenderer.Vector(curves[i].P0) + Vector3.up * .25f);
                guide.SetPosition(1, RoadRibbonRenderer.Vector(curves[i].P3) + Vector3.up * .25f);
            }
        }

        private bool TryBulldozeRoadV2(V2.EntityId edge)
        {
            var city = _worldV2.City;
            if (RoadBuilderV2.IsMapGateEdge(city.Roads, edge))
            {
                ShowToast(UiText.MapGateProtected, ChipKind.Warning, UiIcon.Info);
                return false;
            }
            return _worldV2.RemoveRoad(edge);
        }

        private V2.EntityId _bulldozeEdgeV2;
        private float _bulldozeStartDistV2, _bulldozeEndDistV2;
        private bool _bulldozeDraggingRoadV2;

        private bool TryBulldozeRoadSegmentV2(V2.EntityId edge, float distA, float distB)
        {
            var city = _worldV2.City;
            if (RoadBuilderV2.IsMapGateEdge(city.Roads, edge))
            {
                ShowToast(UiText.MapGateProtected, ChipKind.Warning, UiIcon.Info);
                return false;
            }
            return _worldV2.RemoveRoadSegment(edge, distA, distB);
        }

        private void ClearBulldozeRoadDragV2()
        {
            _bulldozeEdgeV2 = default;
            _bulldozeStartDistV2 = _bulldozeEndDistV2 = 0f;
            _bulldozeDraggingRoadV2 = false;
        }

        private void BeginBulldozeRoadDragV2(Vec2 point)
        {
            ClearBulldozeRoadDragV2();
            if (!_worldV2.FindRoad(point, out var road)) return;
            if (RoadBuilderV2.IsMapGateEdge(_worldV2.City.Roads, road.Id)) return;
            _bulldozeEdgeV2 = road.Id;
            _bulldozeStartDistV2 = _bulldozeEndDistV2 = road.Curve.ClosestPoint(point, out _, out _);
        }

        private void UpdateBulldozeRoadDragV2(Vec2 point)
        {
            if (!_bulldozeEdgeV2.IsValid || !_worldV2.City.Roads.TryGetEdge(_bulldozeEdgeV2, out var road)) return;
            _bulldozeDraggingRoadV2 = true;
            _bulldozeEndDistV2 = road.Curve.ClosestPoint(point, out _, out _);
            RoadBuilderV2.ResolvePartialBulldozeSpan(road.Length, _bulldozeStartDistV2, _bulldozeEndDistV2, out float s0, out float s1);
            if (s1 - s0 < 1f) return;
            var sub = RoadBuilderV2.ExtractSubCurve(road.Curve, road.Length, s0, s1);
            ShowRemovalCurveV2(sub, Mathf.Max(0.8f, RoadProfile.Get(road).RoadwayHalfWidth * 0.55f));
        }

        private void FinishBulldozeRoadDragV2(Vec2 point)
        {
            var edgeId = _bulldozeEdgeV2;
            float startDist = _bulldozeStartDistV2;
            ClearBulldozeRoadDragV2();
            if (!edgeId.IsValid || !_worldV2.City.Roads.TryGetEdge(edgeId, out var road))
            {
                PickDemolitionV2(point);
                return;
            }
            float endDist = road.Curve.ClosestPoint(point, out _, out _);
            ReviewPartialRoadRemovalV2(road, startDist, endDist);
        }

        private void ReviewRoundaboutV2(Vec2 point)
        {
            CloseRoadEditV2();
            var city = _worldV2.City;
            if (!RoadBuilderV2.FindNearestRoundaboutJunction(city.Roads, point, RoadBuilderV2.RoundaboutTouchSnapRadius, out var nodeId) ||
                !city.Roads.TryGetNode(nodeId, out _))
            {
                _roundaboutNodeV2 = default;
                _roundaboutReviewV2?.Hide();
                ShowSiteReviewV2(UiText.RoundaboutNoJunctionNearby, false, null, UiText.ZoneConfirm);
                return;
            }
            _siteReviewV2?.Hide();
            _roundaboutNodeV2 = nodeId;
            if (_roundaboutReviewV2 == null)
            {
                _roundaboutReviewV2 = new ToolReview(_hud, UiText.ZoneConfirm, ConfirmRoundaboutV2, CancelWorldGestureV2);
                _roundaboutSizeBtnV2 = _roundaboutReviewV2.AddAction(UiText.RoundaboutSizeButton(_roundaboutRadiusV2), () =>
                {
                    _roundaboutRadiusV2 = _roundaboutRadiusV2 <= RoadBuilderV2.RoundaboutSmallRadius + 1f
                        ? RoadBuilderV2.RoundaboutMediumRadius
                        : _roundaboutRadiusV2 <= RoadBuilderV2.RoundaboutMediumRadius + 1f
                            ? RoadBuilderV2.RoundaboutLargeRadius
                            : RoadBuilderV2.RoundaboutSmallRadius;
                    RefreshRoundaboutReviewV2();
                });
            }
            RefreshRoundaboutReviewV2();
        }

        private void RefreshRoundaboutReviewV2()
        {
            if (_roundaboutReviewV2 == null || _worldV2 == null) return;
            var city = _worldV2.City;
            if (!_roundaboutNodeV2.IsValid || !city.Roads.TryGetNode(_roundaboutNodeV2, out var node))
            {
                _roundaboutReviewV2.Hide();
                return;
            }
            _roundaboutSizeBtnV2.text = UiText.RoundaboutSizeButton(_roundaboutRadiusV2);
            bool valid = RoadBuilderV2.CanConvertJunctionToRoundabout(city.Roads, _roundaboutNodeV2, _roundaboutRadiusV2, out var failure);
            int price = RoadBuilderV2.QuoteRoundaboutCost(_roundaboutRadiusV2);
            bool affordable = price <= city.Economy.AvailableFunds;
            bool allowed = valid && affordable;

            var line = ReviewGuideV2(allowed ? MapPresentationColors.Selected : new Color(1f, .32f, .32f));
            line.loop = true;
            line.positionCount = 32;
            var center = RoadRibbonRenderer.Vector(node.Position) + Vector3.up * .42f;
            for (int i = 0; i < line.positionCount; i++)
            {
                float angle = i * Mathf.PI * 2 / line.positionCount;
                line.SetPosition(i, center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * _roundaboutRadiusV2);
            }
            _roundaboutReviewV2.Show(UiText.RoundaboutReview(_roundaboutRadiusV2, price, affordable, valid ? RoadBuildFailure.None : failure), allowed);
        }

        private void ConfirmRoundaboutV2()
        {
            if (_worldV2 == null || !_roundaboutNodeV2.IsValid) return;
            var city = _worldV2.City;
            if (city.Economy.TryBuildRoundabout(_roundaboutNodeV2, _roundaboutRadiusV2, out var undo, out var redo, out var failure))
            {
                _worldV2.RememberChange(undo, redo);
                city.Zones.SyncWithRoadNetwork();
                _cityDirty = true;
                _audio?.PlayBuild(BuildMaterialKind.RoadAsphalt);
                XCityHaptics.Build();
                CancelWorldGestureV2();
            }
            else
            {
                ShowToast(UiText.RoadFailure(failure), ChipKind.Warning, UiIcon.Info);
                RefreshRoundaboutReviewV2();
            }
        }

        private void ReviewTrafficLightV2(Vec2 point)
        {
            var city = _worldV2.City;
            var snap = _snapV2.Snap(city.Roads, point);
            ReviewSignalNodeV2(snap.TargetNode);
        }

        private void ReviewSignalNodeV2(V2.EntityId id)
        {
            var city = _worldV2.City;
            if (!city.Economy.QuoteTrafficLight(id, out int price) ||
                !city.Roads.TryGetNode(id, out var node))
            {
                ShowSiteReviewV2(UiText.InvalidTrafficLightJunction, false, null, UiText.ZoneConfirm);
                return;
            }
            var line = ReviewGuideV2(MapPresentationColors.Warning);
            line.loop = true;
            line.positionCount = 24;
            var center = RoadRibbonRenderer.Vector(node.Position) + Vector3.up * .42f;
            for (int i = 0; i < line.positionCount; i++)
            {
                float angle = i * Mathf.PI * 2 / line.positionCount;
                line.SetPosition(i, center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 4);
            }
            bool affordable = price == 0 || price <= city.Economy.AvailableFunds;
            ShowSiteReviewV2(UiText.TrafficLightReview(node.HasTrafficLight, price, affordable), affordable, () =>
            {
                if (city.Economy.TryToggleTrafficLight(node.Id, out var undo, out var redo))
                {
                    _worldV2.RememberChange(undo, redo);
                    _audio?.PlayBuild(BuildMaterialKind.RoadAsphalt);
                    XCityHaptics.Build();
                    CancelWorldGestureV2();
                }
                else ReviewSignalNodeV2(id);
            }, UiText.ZoneConfirm);
        }

        private void OpenRoadEditV2(Vec2 point)
        {
            if (!_worldV2.FindRoad(point, out var edge))
            {
                ShowToast(UiText.RoadEditUnsupported, ChipKind.Warning, UiIcon.Info);
                return;
            }
            OpenRoadEditV2(edge);
        }

        private Button _reverseLaneV2, _roadEditMedianButtonV2;
        private Button _roadEditNoParkingV2, _roadEditBusLaneV2, _roadEditBikeLaneV2, _roadEditTramTrackV2, _roadEditBusBayV2, _roadEditSolidV2;
        private Button _roadEditStopSignV2, _roadEditYieldStartV2, _roadEditYieldEndV2, _roadEditNoCrosswalkV2, _roadEditOverpassV2, _roadEditNoLeftV2, _roadEditKeepCornerV2;
        private const int MaxEditableLanesV2 = 6;
        private readonly Button[] _roadEditLaneArrowsV2 = new Button[MaxEditableLanesV2];
        private readonly LaneTurnMask[] _editLaneMasksV2 = new LaneTurnMask[MaxEditableLanesV2];
        private Button _roadEditSignalModeV2, _roadEditSignalGreenAV2, _roadEditSignalGreenBV2;
        private V2.EntityId _editSignalNodeV2;
        private SignalPhaseMode _editSignalModeV2;
        private float _editSignalGreenAV2 = 7f, _editSignalGreenBV2 = 7f;
        private static readonly LaneTurnMask[] LaneTurnMaskCycleV2 =
        {
            LaneTurnMask.All,
            LaneTurnMask.Straight,
            LaneTurnMask.Left,
            LaneTurnMask.Right,
            LaneTurnMask.Straight | LaneTurnMask.Left,
            LaneTurnMask.Straight | LaneTurnMask.Right
        };
        private static readonly float[] SignalGreenPresetsV2 = { 5f, 7f, 10f, 14f, 20f };

        private static string FormatLaneTurnMaskV2(int laneIndex, LaneTurnMask mask)
        {
            string arrows = mask switch
            {
                LaneTurnMask.All => "↑←→",
                LaneTurnMask.Straight => "↑",
                LaneTurnMask.Left => "←",
                LaneTurnMask.Right => "→",
                LaneTurnMask.Straight | LaneTurnMask.Left => "↑←",
                LaneTurnMask.Straight | LaneTurnMask.Right => "↑→",
                LaneTurnMask.Left | LaneTurnMask.Right => "←→",
                _ => "✕"
            };
            return $"L{laneIndex + 1} {arrows}";
        }

        private static string FormatSignalPhaseModeV2(SignalPhaseMode mode) => mode switch
        {
            SignalPhaseMode.SplitLeftTurn => "Đèn: Tách rẽ trái",
            SignalPhaseMode.PriorityMainAxis => "Đèn: Ưu tiên trục chính",
            _ => "Đèn: Tự động"
        };

        private static float NextSignalGreenPresetV2(float current)
        {
            for (int i = 0; i < SignalGreenPresetsV2.Length; i++)
                if (SignalGreenPresetsV2[i] > current + 0.25f) return SignalGreenPresetsV2[i];
            return SignalGreenPresetsV2[0];
        }

        private V2.EntityId ResolveEditSignalNodeV2(in RoadEdge edge)
        {
            var roads = _worldV2.City.Roads;
            if (roads.TryGetNode(edge.EndNode, out var endNode) &&
                (endNode.HasTrafficLight || (_editFlagsV2 & RoadEditFlags.ForceTrafficLightEnd) != 0))
                return edge.EndNode;
            if (roads.TryGetNode(edge.StartNode, out var startNode) &&
                (startNode.HasTrafficLight || (_editFlagsV2 & RoadEditFlags.ForceTrafficLightStart) != 0))
                return edge.StartNode;
            return default;
        }

        private void OpenRoadEditV2(RoadEdge edge)
        {
            _editEdgeV2 = edge.Id;
            _editKindV2 = edge.Kind;
            _editLaneFlagsV2 = edge.LaneFlags;
            _editFlagsV2 = edge.EditFlags;
            var roads = _worldV2.City.Roads;
            for (int i = 0; i < MaxEditableLanesV2; i++)
                _editLaneMasksV2[i] = roads.GetLaneTurnMask(edge.Id, i);
            _editSignalNodeV2 = ResolveEditSignalNodeV2(edge);
            var sigCfg = _editSignalNodeV2.IsValid
                ? roads.GetJunctionSignalConfig(_editSignalNodeV2)
                : JunctionSignalConfig.Default();
            _editSignalModeV2 = sigCfg.Mode;
            _editSignalGreenAV2 = sigCfg.GreenA;
            _editSignalGreenBV2 = sigCfg.GreenB;

            if (_roadEditV2 == null)
            {
                _roadEditV2 = new ToolReview(_hud, UiText.UiKitApply, ConfirmRoadEditV2, CloseRoadEditV2);
                _roadEditV2.Root.AddToClassList("x-road-edit");
                _roadEditV2.ActionsRow.AddToClassList("x-road-edit__footer");

                // Row 1: Cấu hình đường
                var configRow = _roadEditV2.AddOptionGroup(UiText.RoadEditGroupConfig, first: true);
                _roadEditKindButtonV2 = XUi.Button(UiText.RoadEditKindButton, CycleRoadEditKindV2, ButtonKind.Secondary);
                _roadEditLanesButtonV2 = XUi.Button(UiText.RoadLanesButton(2), CycleRoadEditLanesV2, ButtonKind.Secondary);
                _reverseLaneV2 = XUi.Button(UiText.ReverseLane, () => ToggleRoadEditV2(RoadEditFlags.ReverseOneWay), ButtonKind.Secondary);
                _roadEditTreesButtonV2 = XUi.Button(UiText.RoadEditTreesOff, ToggleRoadEditTreesV2, ButtonKind.Secondary);
                _roadEditMedianButtonV2 = XUi.Button(UiText.RoadEditMedianClosed, () => ToggleRoadEditV2(RoadEditFlags.OpenMedian), ButtonKind.Secondary);
                configRow.Add(_roadEditKindButtonV2);
                configRow.Add(_roadEditLanesButtonV2);
                configRow.Add(_reverseLaneV2);
                configRow.Add(_roadEditTreesButtonV2);
                configRow.Add(_roadEditMedianButtonV2);

                // Row 2: Làn & Đỗ xe
                var laneRow = _roadEditV2.AddOptionGroup(UiText.RoadEditGroupLanes);
                _roadEditNoParkingV2 = AddToggle(laneRow, UiText.RoadEditNoParking, RoadEditFlags.NoCurbParking);
                _roadEditBusLaneV2 = AddToggle(laneRow, UiText.RoadEditBusLane, RoadEditFlags.BusLane);
                _roadEditBikeLaneV2 = AddToggle(laneRow, "Làn xe đạp", RoadEditFlags.BikeLane);
                _roadEditTramTrackV2 = AddToggle(laneRow, UiText.RoadEditTramTrack, RoadEditFlags.TramTrack);
                _roadEditBusBayV2 = AddToggle(laneRow, UiText.RoadEditBusBay, RoadEditFlags.BusBayRight);
                _roadEditSolidV2 = AddToggle(laneRow, UiText.RoadEditSolid, RoadEditFlags.SolidCenterLine);

                // Row 3: Nút giao
                var junctionRow = _roadEditV2.AddOptionGroup(UiText.RoadEditGroupJunction);
                _roadEditStopSignV2 = AddToggle(junctionRow, UiText.RoadEditStopSign, RoadEditFlags.StopSignStart | RoadEditFlags.StopSignEnd);
                _roadEditYieldStartV2 = AddToggle(junctionRow, "Nhường đầu A", RoadEditFlags.YieldStart);
                _roadEditYieldEndV2 = AddToggle(junctionRow, "Nhường đầu B", RoadEditFlags.YieldEnd);
                _roadEditNoCrosswalkV2 = AddToggle(junctionRow, UiText.RoadEditNoCrosswalk, RoadEditFlags.NoCrosswalkStart | RoadEditFlags.NoCrosswalkEnd);
                _roadEditOverpassV2 = AddToggle(junctionRow, UiText.RoadEditPedestrianOverpass, RoadEditFlags.PedestrianOverpassStart | RoadEditFlags.PedestrianOverpassEnd);
                _roadEditNoLeftV2 = AddToggle(junctionRow, UiText.RoadEditLeft, RoadEditFlags.NoLeftTurnStart | RoadEditFlags.NoLeftTurnEnd);
                _roadEditKeepCornerV2 = AddToggle(junctionRow, UiText.KeepCorner, RoadEditFlags.ForceTrafficLightStart | RoadEditFlags.ForceTrafficLightEnd);

                // Row 4: Điều hướng làn & Pha đèn (TM:PE Lite)
                var tmpeRow = _roadEditV2.AddOptionGroup("Làn rẽ & Pha đèn");
                for (int i = 0; i < MaxEditableLanesV2; i++)
                {
                    int laneIdx = i;
                    var laneBtn = XUi.Button(FormatLaneTurnMaskV2(laneIdx, LaneTurnMask.All), () => CycleRoadEditLaneMaskV2(laneIdx), ButtonKind.Secondary);
                    tmpeRow.Add(laneBtn);
                    _roadEditLaneArrowsV2[i] = laneBtn;
                }
                _roadEditSignalModeV2 = XUi.Button(FormatSignalPhaseModeV2(SignalPhaseMode.Auto), CycleRoadEditSignalModeV2, ButtonKind.Secondary);
                _roadEditSignalGreenAV2 = XUi.Button("Pha A: 7s", CycleRoadEditSignalGreenAV2, ButtonKind.Secondary);
                _roadEditSignalGreenBV2 = XUi.Button("Pha B: 7s", CycleRoadEditSignalGreenBV2, ButtonKind.Secondary);
                tmpeRow.Add(_roadEditSignalModeV2);
                tmpeRow.Add(_roadEditSignalGreenAV2);
                tmpeRow.Add(_roadEditSignalGreenBV2);

                Button AddToggle(VisualElement row, string label, RoadEditFlags flags)
                {
                    var btn = XUi.Button(label, () => ToggleRoadEditV2(flags), ButtonKind.Secondary);
                    row.Add(btn);
                    return btn;
                }
            }
            RefreshRoadEditV2();
        }

        private void CycleRoadEditLaneMaskV2(int laneIndex)
        {
            if ((uint)laneIndex >= MaxEditableLanesV2) return;
            var cur = _editLaneMasksV2[laneIndex];
            int idx = Array.IndexOf(LaneTurnMaskCycleV2, cur);
            _editLaneMasksV2[laneIndex] = LaneTurnMaskCycleV2[(idx + 1) % LaneTurnMaskCycleV2.Length];
            RefreshRoadEditV2();
        }

        private void CycleRoadEditSignalModeV2()
        {
            _editSignalModeV2 = (SignalPhaseMode)(((int)_editSignalModeV2 + 1) % 3);
            RefreshRoadEditV2();
        }

        private void CycleRoadEditSignalGreenAV2()
        {
            _editSignalGreenAV2 = NextSignalGreenPresetV2(_editSignalGreenAV2);
            RefreshRoadEditV2();
        }

        private void CycleRoadEditSignalGreenBV2()
        {
            _editSignalGreenBV2 = NextSignalGreenPresetV2(_editSignalGreenBV2);
            RefreshRoadEditV2();
        }

        private void CycleRoadEditLanesV2()
        {
            int cur = RoadProfile.LaneCountOf(_editKindV2, _editLaneFlagsV2);
            bool trees = RoadProfile.HasTrees(_editKindV2, _editLaneFlagsV2);
            if (_editKindV2 == RoadKind.Pedestrian)
            {
                _editLaneFlagsV2 = RoadProfile.EncodeLaneFlags(_editLaneFlagsV2, 2, false, !RoadProfile.IsWidePedestrian(_editKindV2, _editLaneFlagsV2));
            }
            else if (_editKindV2 == RoadKind.Highway)
            {
                if (RoadProfile.IsOneWayHighway(_editKindV2, _editLaneFlagsV2))
                {
                    int next = cur >= 4 ? 2 : cur + 1;
                    _editLaneFlagsV2 = RoadProfile.EncodeOneWayHighwayFlags(next, _editLaneFlagsV2);
                }
                else
                {
                    _editLaneFlagsV2 = RoadProfile.EncodeLaneFlags(_editLaneFlagsV2, cur >= 6 ? 4 : 6, false);
                }
            }
            else if (_editKindV2 == RoadKind.OneWay)
            {
                int next = cur == 1 ? 2 : cur == 2 ? 3 : 1;
                _editLaneFlagsV2 = RoadProfile.EncodeLaneFlags(_editLaneFlagsV2, next, trees);
            }
            else
            {
                int next = cur == 2 ? 4 : cur == 4 ? 6 : 2;
                _editLaneFlagsV2 = RoadProfile.EncodeLaneFlags(_editLaneFlagsV2, next, trees);
            }
            RefreshRoadEditV2();
        }

        private void ToggleRoadEditTreesV2()
        {
            int cur = RoadProfile.LaneCountOf(_editKindV2, _editLaneFlagsV2);
            bool nextTrees = !RoadProfile.HasTrees(_editKindV2, _editLaneFlagsV2);
            _editLaneFlagsV2 = RoadProfile.EncodeLaneFlags(_editLaneFlagsV2, cur, nextTrees);
            RefreshRoadEditV2();
        }

        private void CycleRoadEditKindV2()
        {
            int index = Array.IndexOf(EditKindsV2, _editKindV2);
            if (index < 0) return;
            _editKindV2 = EditKindsV2[(index + 1) % EditKindsV2.Length];
            if (_editKindV2 != RoadKind.OneWay) _editFlagsV2 &= ~RoadEditFlags.ReverseOneWay;
            if (!RoadProfile.SupportsTramTrack(_editKindV2)) _editFlagsV2 &= ~RoadEditFlags.TramTrack;
            RefreshRoadEditV2();
        }

        private void ToggleRoadEditV2(RoadEditFlags flag)
        {
            _editFlagsV2 = (_editFlagsV2 & flag) != 0 ? _editFlagsV2 & ~flag : _editFlagsV2 | flag;
            RefreshRoadEditV2();
        }

        private void RefreshRoadEditV2()
        {
            if (_roadEditV2 == null || !_worldV2.City.Roads.TryGetEdge(_editEdgeV2, out var edge))
            {
                CloseRoadEditV2();
                return;
            }
            var roads = _worldV2.City.Roads;
            var economy = _worldV2.City.Economy;
            var previewProfile = RoadProfile.Get(_editKindV2, _editLaneFlagsV2, _editFlagsV2);
            if (previewProfile.MedianHalfWidth <= 0f)
                _editFlagsV2 &= ~RoadEditFlags.OpenMedian;
            int price = economy.QuoteRoadEdit(_editEdgeV2, _editKindV2, _editLaneFlagsV2);
            bool hasMedian = previewProfile.MedianHalfWidth > 0f;
            bool openMedian = hasMedian && (_editFlagsV2 & RoadEditFlags.OpenMedian) != 0;
            bool hasTrees = RoadProfile.HasTrees(_editKindV2, _editLaneFlagsV2);
            bool reversed = _editKindV2 == RoadKind.OneWay && (_editFlagsV2 & RoadEditFlags.ReverseOneWay) != 0;
            bool solid = (_editFlagsV2 & RoadEditFlags.SolidCenterLine) != 0;
            bool supportsParking = RoadProfile.SupportsCurbParking(_editKindV2);
            bool noParking = supportsParking && !previewProfile.CurbParkingAllowed;
            bool busLane = (_editFlagsV2 & RoadEditFlags.BusLane) != 0;
            bool busBay = (_editFlagsV2 & RoadEditFlags.BusBayRight) != 0;
            bool stopSign = (_editFlagsV2 & (RoadEditFlags.StopSignStart | RoadEditFlags.StopSignEnd)) != 0;
            bool yieldStart = (_editFlagsV2 & RoadEditFlags.YieldStart) != 0;
            bool yieldEnd = (_editFlagsV2 & RoadEditFlags.YieldEnd) != 0;
            bool noCrosswalk = (_editFlagsV2 & (RoadEditFlags.NoCrosswalkStart | RoadEditFlags.NoCrosswalkEnd)) != 0;
            bool noLeft = (_editFlagsV2 & (RoadEditFlags.NoLeftTurnStart | RoadEditFlags.NoLeftTurnEnd)) != 0;
            bool keepCorner = (_editFlagsV2 & (RoadEditFlags.ForceTrafficLightStart | RoadEditFlags.ForceTrafficLightEnd)) != 0;

            _roadEditKindButtonV2.text = UiText.RoadEditKindValue(UiText.RoadKind(_editKindV2));
            _roadEditKindButtonV2.SetEnabled(Array.IndexOf(EditKindsV2, edge.Kind) >= 0);
            _roadEditKindButtonV2.EnableInClassList("x-button--active", _editKindV2 != edge.Kind);

            int curLanes = RoadProfile.LaneCountOf(_editKindV2, _editLaneFlagsV2);
            _roadEditLanesButtonV2.text = _editKindV2 == RoadKind.Pedestrian
                ? UiText.RoadPedSizeButton(RoadProfile.IsWidePedestrian(_editKindV2, _editLaneFlagsV2))
                : UiText.RoadLanesButton(curLanes);
            _roadEditLanesButtonV2.EnableInClassList("x-button--active", curLanes != RoadProfile.LaneCountOf(edge.Kind, edge.LaneFlags));

            SetShown(_reverseLaneV2, _editKindV2 == RoadKind.OneWay);
            _reverseLaneV2.EnableInClassList("x-button--active", reversed);

            SetShown(_roadEditTreesButtonV2, _editKindV2 != RoadKind.Highway && _editKindV2 != RoadKind.HighwayRamp && _editKindV2 != RoadKind.Pedestrian);
            _roadEditTreesButtonV2.text = hasTrees ? UiText.RoadEditTreesOn : UiText.RoadEditTreesOff;
            _roadEditTreesButtonV2.EnableInClassList("x-button--active", hasTrees);

            SetShown(_roadEditMedianButtonV2, hasMedian);
            _roadEditMedianButtonV2.text = openMedian ? UiText.RoadEditMedianOpen : UiText.RoadEditMedianClosed;
            _roadEditMedianButtonV2.EnableInClassList("x-button--active", openMedian);

            SetShown(_roadEditNoParkingV2, supportsParking);
            _roadEditNoParkingV2.EnableInClassList("x-button--active", noParking);
            _roadEditBusLaneV2.EnableInClassList("x-button--active", busLane);
            bool supportsBikeLane = RoadProfile.SupportsBikeLane(_editKindV2);
            bool bikeLane = supportsBikeLane && (_editFlagsV2 & RoadEditFlags.BikeLane) != 0;
            SetShown(_roadEditBikeLaneV2, supportsBikeLane);
            _roadEditBikeLaneV2.EnableInClassList("x-button--active", bikeLane);
            bool supportsTram = RoadProfile.SupportsTramTrack(_editKindV2);
            bool tramTrack = supportsTram && (_editFlagsV2 & RoadEditFlags.TramTrack) != 0;
            SetShown(_roadEditTramTrackV2, supportsTram);
            _roadEditTramTrackV2.EnableInClassList("x-button--active", tramTrack);
            _roadEditBusBayV2.EnableInClassList("x-button--active", busBay);
            _roadEditSolidV2.text = solid ? UiText.RoadEditSolid : UiText.RoadEditDashed;
            _roadEditSolidV2.EnableInClassList("x-button--active", solid);

            _roadEditStopSignV2.EnableInClassList("x-button--active", stopSign);
            _roadEditYieldStartV2.EnableInClassList("x-button--active", yieldStart);
            _roadEditYieldEndV2.EnableInClassList("x-button--active", yieldEnd);
            _roadEditNoCrosswalkV2.EnableInClassList("x-button--active", noCrosswalk);
            bool supportsOverpass = previewProfile.SidewalkWidth > 0f && _editKindV2 != RoadKind.Pedestrian;
            bool overpass = supportsOverpass && (_editFlagsV2 & (RoadEditFlags.PedestrianOverpassStart | RoadEditFlags.PedestrianOverpassEnd)) != 0;
            SetShown(_roadEditOverpassV2, supportsOverpass);
            _roadEditOverpassV2.EnableInClassList("x-button--active", overpass);
            _roadEditNoLeftV2.EnableInClassList("x-button--active", noLeft);
            _roadEditKeepCornerV2.EnableInClassList("x-button--active", keepCorner);

            int laneBtnCount = _editKindV2 == RoadKind.Pedestrian ? 0 : Math.Min(MaxEditableLanesV2, previewProfile.Lanes.Length);
            bool laneMasksChanged = false;
            for (int i = 0; i < MaxEditableLanesV2; i++)
            {
                bool showLane = i < laneBtnCount;
                SetShown(_roadEditLaneArrowsV2[i], showLane);
                if (!showLane) continue;
                var m = _editLaneMasksV2[i];
                _roadEditLaneArrowsV2[i].text = FormatLaneTurnMaskV2(i, m);
                _roadEditLaneArrowsV2[i].EnableInClassList("x-button--active", m != LaneTurnMask.All);
                if (m != roads.GetLaneTurnMask(edge.Id, i)) laneMasksChanged = true;
            }

            _editSignalNodeV2 = ResolveEditSignalNodeV2(edge);
            bool hasSignalNode = _editSignalNodeV2.IsValid;
            SetShown(_roadEditSignalModeV2, hasSignalNode);
            SetShown(_roadEditSignalGreenAV2, hasSignalNode);
            SetShown(_roadEditSignalGreenBV2, hasSignalNode);
            bool signalChanged = false;
            if (hasSignalNode)
            {
                var origSig = roads.GetJunctionSignalConfig(_editSignalNodeV2);
                _roadEditSignalModeV2.text = FormatSignalPhaseModeV2(_editSignalModeV2);
                _roadEditSignalModeV2.EnableInClassList("x-button--active", _editSignalModeV2 != SignalPhaseMode.Auto);
                _roadEditSignalGreenAV2.text = $"Pha A: {(int)MathF.Round(_editSignalGreenAV2)}s";
                _roadEditSignalGreenAV2.EnableInClassList("x-button--active", MathF.Abs(_editSignalGreenAV2 - 7f) > 0.25f);
                _roadEditSignalGreenBV2.text = $"Pha B: {(int)MathF.Round(_editSignalGreenBV2)}s";
                _roadEditSignalGreenBV2.EnableInClassList("x-button--active", MathF.Abs(_editSignalGreenBV2 - 7f) > 0.25f);
                var editedSig = JunctionSignalConfig.Sanitize(_editSignalModeV2, _editSignalGreenAV2, _editSignalGreenBV2);
                signalChanged = !editedSig.Equals(origSig);
            }

            bool roadChanged = _editKindV2 != edge.Kind || _editLaneFlagsV2 != edge.LaneFlags || _editFlagsV2 != edge.EditFlags;
            bool changed = roadChanged || laneMasksChanged || signalChanged;
            int effectivePrice = roadChanged ? price : 0;
            string quote = UiText.RoadEditSummaryV2(UiText.RoadKind(_editKindV2),
                solid, noLeft, busBay, keepCorner, effectivePrice, _editKindV2 == RoadKind.OneWay, reversed, openMedian);
            _roadEditV2.Confirm.text = UiText.RoadEditApply(effectivePrice);
            bool canConfirm = changed && effectivePrice <= economy.AvailableFunds;
            if (_roadEditV2.Open) _roadEditV2.UpdateContent(quote, canConfirm);
            else _roadEditV2.Show(quote, canConfirm);
        }

        private void ConfirmRoadEditV2()
        {
            var city = _worldV2.City;
            if (!city.Roads.TryGetEdge(_editEdgeV2, out var edge))
            {
                CloseRoadEditV2();
                return;
            }
            bool roadChanged = _editKindV2 != edge.Kind || _editLaneFlagsV2 != edge.LaneFlags || _editFlagsV2 != edge.EditFlags;
            if (roadChanged)
            {
                if (city.Economy.TryEditRoad(_editEdgeV2, _editKindV2, _editLaneFlagsV2, _editFlagsV2, out var undo, out var redo, out var failure))
                {
                    _worldV2.RememberChange(undo, redo);
                    city.Zones.SyncWithRoadNetwork();
                }
                else
                {
                    ShowToast(UiText.RoadFailure(failure), ChipKind.Warning, UiIcon.Info);
                    return;
                }
            }

            int laneCount = _editKindV2 == RoadKind.Pedestrian ? 0 : Math.Min(MaxEditableLanesV2, RoadProfile.LaneCountOf(_editKindV2, _editLaneFlagsV2));
            for (int i = 0; i < laneCount; i++)
                city.Roads.SetLaneTurnMask(_editEdgeV2, i, _editLaneMasksV2[i]);

            if (_editSignalNodeV2.IsValid)
                city.Roads.SetJunctionSignalConfig(_editSignalNodeV2, _editSignalModeV2, _editSignalGreenAV2, _editSignalGreenBV2);

            _cityDirty = true;
            _audio?.PlayUpgrade();
            XCityHaptics.Build();
            CloseRoadEditV2();
        }

        private ToolReview _railReviewV2;
        private Button _railModeV2;

        private bool RailToolV2 => _activeTool is BuildTool.Rail or BuildTool.DoubleRail or BuildTool.MetroTunnel;
        private readonly CubicBezier3D[] _singleRailGuideV2 = new CubicBezier3D[1];
        private readonly CubicBezier3D[] _doubleRailGuideV2 = new CubicBezier3D[2];

        private void ShowTrackGuidesV2(Vec3 from, Vec3 to, out int price, out float length)
        {
            bool underground = _activeTool == BuildTool.MetroTunnel;
            bool paired = _activeTool == BuildTool.DoubleRail;
            price = _worldV2.QuoteTrack(from, to, paired, out var first, out var second, underground);
            length = first.Length;
            if (price < 0)
            {
                foreach (var guide in _roadGuidesV2) guide.positionCount = 0;
                return;
            }
            var guides = paired ? _doubleRailGuideV2 : _singleRailGuideV2;
            if (underground)
            {
                var terrain = _worldV2.City.Terrain;
                var p0 = new Vec3(first.P0.X, terrain.SampleHeight(first.P0.X, first.P0.Z) + 0.55f, first.P0.Z);
                var p3 = new Vec3(first.P3.X, terrain.SampleHeight(first.P3.X, first.P3.Z) + 0.55f, first.P3.Z);
                guides[0] = CubicBezier3D.Line(p0, p3);
            }
            else
            {
                guides[0] = first;
            }
            if (paired) guides[1] = second;
            ShowRoadGuidesV2(guides);
        }

        private void ShowRailReviewV2()
        {
            var start = _startV2.Value;
            var end = _endV2.Value;
            ShowTrackGuidesV2(start, end, out int price, out float length);
            bool underground = _activeTool == BuildTool.MetroTunnel;
            string title = underground ? UiText.MetroTunnel :
                _activeTool == BuildTool.DoubleRail ? UiText.DoubleRailTrack : UiText.BuildRail;
            if (_railReviewV2 == null)
            {
                _railReviewV2 = new ToolReview(_hud, UiText.BuildRail, ConfirmRailV2, CancelWorldGestureV2);
                _railModeV2 = _railReviewV2.AddAction(UiText.RailModeDouble, () =>
                {
                    _activeTool = _gestureToolV2 = _activeTool == BuildTool.DoubleRail ? BuildTool.Rail : BuildTool.DoubleRail;
                    ShowRailReviewV2();
                });
            }
            SetShown(_railModeV2, !underground);
            _railModeV2.text = _activeTool == BuildTool.DoubleRail ? UiText.RailModeSingle : UiText.RailModeDouble;
            _railReviewV2.Confirm.text = title;
            string quote = price < 0 ? UiText.InvalidRailTrack : UiText.RoadReviewV2(price, length, 0, RoadSnapKind.None);
            _railReviewV2.Show(quote, price >= 0 && price <= _worldV2.City.Economy.AvailableFunds);
        }

        private void ConfirmRailV2()
        {
            if (!_startV2.HasValue || !_endV2.HasValue) return;
            bool underground = _activeTool == BuildTool.MetroTunnel;
            if (!_worldV2.TryBuildTrack(_startV2.Value, _endV2.Value, _activeTool == BuildTool.DoubleRail || underground, underground)) return;
            _audio?.PlayBuild(BuildMaterialKind.SteelIndustrial);
            XCityHaptics.Build();
            CancelWorldGestureV2();
        }

        private void CloseRoadEditV2()
        {
            _editEdgeV2 = default;
            _roadEditV2?.Hide();
        }

        private void ReviewWaterSourceV2(V2.Vec2 point)
        {
            CloseRoadEditV2();
            _waterSourceCenterV2 = point;
            float ground = _worldV2.City.Terrain.SampleHeight(point.X, point.Z);
            _waterSourceElevationV2 = Mathf.Max(0.5f, Mathf.Round((ground + 0.5f) * 2f) * 0.5f);
            if (_waterSourceReviewV2 == null)
            {
                _waterSourceReviewV2 = new ToolReview(_hud, UiText.ZoneConfirm, ConfirmWaterSourceV2, CloseWaterSourceReviewV2);
                _waterSourceReviewV2.AddAction("−1 m", () =>
                {
                    _waterSourceElevationV2 = Mathf.Max(0.5f, _waterSourceElevationV2 - 1f);
                    RefreshWaterSourceReviewV2();
                });
                _waterSourceReviewV2.AddAction("+1 m", () =>
                {
                    _waterSourceElevationV2 = Mathf.Min(80f, _waterSourceElevationV2 + 1f);
                    RefreshWaterSourceReviewV2();
                });
                _waterSourceRadiusBtnV2 = _waterSourceReviewV2.AddAction(UiText.WaterSourceRadius(_waterSourceRadiusV2), () =>
                {
                    _waterSourceRadiusV2 = _waterSourceRadiusV2 < 30f ? 40f : _waterSourceRadiusV2 < 56f ? 64f : 24f;
                    RefreshWaterSourceReviewV2();
                });
                _waterSourceReviewV2.AddAction(UiText.WaterSourceRemove, () =>
                {
                    if (_worldV2.RemoveNearestWaterSource(_waterSourceCenterV2, Math.Max(32f, _waterSourceRadiusV2)))
                    {
                        _audio?.PlayBulldoze();
                        XCityHaptics.Bulldoze();
                    }
                    CloseWaterSourceReviewV2();
                });
            }
            RefreshWaterSourceReviewV2();
        }

        private void RefreshWaterSourceReviewV2()
        {
            if (_waterSourceReviewV2 == null) return;
            _waterSourceRadiusBtnV2.text = UiText.WaterSourceRadius(_waterSourceRadiusV2);
            var line = ReviewGuideV2(MapPresentationColors.MapTeal);
            line.loop = true;
            line.positionCount = 32;
            var center = new Vector3(_waterSourceCenterV2.X, _waterSourceElevationV2 + .35f, _waterSourceCenterV2.Z);
            for (int i = 0; i < line.positionCount; i++)
            {
                float angle = i * Mathf.PI * 2 / line.positionCount;
                line.SetPosition(i, center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * _waterSourceRadiusV2);
            }
            _waterSourceReviewV2.Show(UiText.WaterSourceReview(_waterSourceElevationV2, _waterSourceRadiusV2), true);
            RefreshHUD();
        }

        private void ConfirmWaterSourceV2()
        {
            _worldV2.PlaceWaterSource(_waterSourceCenterV2, _waterSourceElevationV2, _waterSourceRadiusV2);
            _audio?.PlayBuild(BuildMaterialKind.Nature);
            XCityHaptics.Build();
            CloseWaterSourceReviewV2();
        }

        private void CloseWaterSourceReviewV2()
        {
            _waterSourceReviewV2?.Hide();
            CancelWorldGestureV2();
            RefreshHUD();
        }

        private void ReviewInterchangeV2(Vec2 point)
        {
            CloseRoadEditV2();
            var city = _worldV2.City;
            bool isCloverleaf = _activeTool == BuildTool.CloverleafInterchange;
            RoadBuilderV2.SnapInterchangePlacement(city.Roads, city.Terrain, isCloverleaf, point,
                _interchangeYawDegV2 * Mathf.Deg2Rad, out _interchangeCenterV2, out float snappedYawRad, out _interchangeSnappedToRoadV2);
            _interchangeYawDegV2 = ((snappedYawRad * Mathf.Rad2Deg) % 360f + 360f) % 360f;
            if (_interchangeReviewV2 == null)
            {
                _interchangeReviewV2 = new ToolReview(_hud, UiText.ZoneConfirm, ConfirmInterchangeV2, CancelWorldGestureV2);
                _interchangeReviewV2.AddAction(UiText.InterchangeRotateLeft, () =>
                {
                    _interchangeYawDegV2 = (_interchangeYawDegV2 - 15f + 360f) % 360f;
                    _interchangeSnappedToRoadV2 = false;
                    RefreshInterchangeReviewV2();
                });
                _interchangeReviewV2.AddAction(UiText.InterchangeRotateRight, () =>
                {
                    _interchangeYawDegV2 = (_interchangeYawDegV2 + 15f) % 360f;
                    _interchangeSnappedToRoadV2 = false;
                    RefreshInterchangeReviewV2();
                });
                _interchangeReviewV2.AddAction(UiText.InterchangeRotate90, () =>
                {
                    _interchangeYawDegV2 = (_interchangeYawDegV2 + 90f) % 360f;
                    _interchangeSnappedToRoadV2 = false;
                    RefreshInterchangeReviewV2();
                });
            }
            RefreshInterchangeReviewV2();
        }

        private void RefreshInterchangeReviewV2()
        {
            if (_interchangeReviewV2 == null || _worldV2 == null) return;
            bool isCloverleaf = _activeTool == BuildTool.CloverleafInterchange;
            float yawRad = _interchangeYawDegV2 * Mathf.Deg2Rad;
            var city = _worldV2.City;
            bool valid = isCloverleaf
                ? RoadBuilderV2.TryPlaceCloverleafInterchange(city.Roads, city.Terrain, _interchangeCenterV2, yawRad, true, out var plan)
                : RoadBuilderV2.TryPlaceTrumpetInterchange(city.Roads, city.Terrain, _interchangeCenterV2, yawRad, true, out plan);
            int cost = isCloverleaf ? RoadBuilderV2.CloverleafInterchangeCost : RoadBuilderV2.TrumpetInterchangeCost;
            bool affordable = cost <= city.Economy.AvailableFunds;
            bool allowed = valid && affordable;
            DrawInterchangeGhostV2(plan, isCloverleaf, yawRad, allowed);
            string name = isCloverleaf ? UiText.CloverleafInterchange : UiText.TrumpetInterchange;
            _interchangeReviewV2.Show(UiText.InterchangeReview(name, cost, _interchangeYawDegV2, affordable, plan.Failure, _interchangeSnappedToRoadV2), allowed);
        }

        private void DrawInterchangeGhostV2(RoadBuildPlan plan, bool isCloverleaf, float yawRad, bool allowed)
        {
            ClearRoadGhostV2();
            var city = _worldV2.City;
            RoadBuildPlan shapePlan = plan;
            float extraY = 0f;
            if (shapePlan == null || shapePlan.Pieces.Count == 0)
            {
                var empty = new RoadNetworkV2(city.Roads.WorldSize);
                if (isCloverleaf)
                    RoadBuilderV2.TryPlaceCloverleafInterchange(empty, null, _interchangeCenterV2, yawRad, true, out shapePlan);
                else
                    RoadBuilderV2.TryPlaceTrumpetInterchange(empty, null, _interchangeCenterV2, yawRad, true, out shapePlan);
                extraY = city.Terrain.SampleHeight(_interchangeCenterV2.X, _interchangeCenterV2.Z);
            }
            if (shapePlan == null || shapePlan.Pieces.Count == 0) return;

            var preview = new RoadNetworkV2(city.Roads.WorldSize);
            int highwayLegCount = isCloverleaf ? 10 : 5;
            for (int i = 0; i < shapePlan.Pieces.Count; i++)
            {
                var curve = shapePlan.Pieces[i];
                var a = preview.AddNode(curve.P0);
                var b = preview.AddNode(curve.P3);
                var kind = i < highwayLegCount ? RoadKind.Highway : RoadKind.HighwayRamp;
                var mode = i < shapePlan.PieceElevations.Count ? shapePlan.PieceElevations[i] : RoadElevationMode.Ground;
                preview.AddEdge(a, b, curve, kind, mode);
            }
            _ghostRootV2 = new GameObject("V2 interchange quote").transform;
            _ghostRootV2.SetParent(transform, false);
            _ghostRootV2.localPosition = Vector3.up * (extraY + .07f);
            _ghostMaterialV2 ??= new Material(_vertexColorMat);
            _ghostMaterialV2.color = allowed ? new Color(.62f, .84f, 1f) : new Color(1f, .32f, .32f);
            _ghostV2 = new RoadRibbonRenderer(_ghostRootV2, preview, city.Terrain, _ghostMaterialV2, _ghostMaterialV2,
                _waterMat, _waterMat, roadsOnly: true);
        }

        private void ConfirmInterchangeV2()
        {
            if (_worldV2 == null) return;
            bool isCloverleaf = _activeTool == BuildTool.CloverleafInterchange;
            float yawRad = _interchangeYawDegV2 * Mathf.Deg2Rad;
            var city = _worldV2.City;
            bool built = isCloverleaf
                ? city.Economy.TryPlaceCloverleaf(_interchangeCenterV2, yawRad, out var undo, out var redo, out var failure)
                : city.Economy.TryPlaceTrumpet(_interchangeCenterV2, yawRad, out undo, out redo, out failure);
            if (built)
            {
                _worldV2.RememberChange(undo, redo);
                city.Zones.SyncWithRoadNetwork();
                _cityDirty = true;
                _audio?.PlayBuild(BuildMaterialKind.RoadAsphalt);
                XCityHaptics.Build();
                CancelWorldGestureV2();
            }
            else
            {
                ShowToast(UiText.RoadFailure(failure), ChipKind.Warning, UiIcon.Info);
                RefreshInterchangeReviewV2();
            }
        }
    }
}
