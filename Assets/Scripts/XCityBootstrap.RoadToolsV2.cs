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

        private void ShowRoadGuidesV2(CubicBezier3D[] curves)
        {
            while (_roadGuidesV2.Count < curves.Length)
            {
                var guide = new GameObject("V2 road guide").AddComponent<LineRenderer>();
                guide.transform.SetParent(transform, false);
                guide.sharedMaterial = _roadMat;
                guide.widthMultiplier = .45f;
                _roadGuidesV2.Add(guide);
            }
            for (int i = curves.Length; i < _roadGuidesV2.Count; i++) _roadGuidesV2[i].positionCount = 0;
            for (int i = 0; i < curves.Length; i++)
            {
                var guide = _roadGuidesV2[i];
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
        private Button _roadEditNoParkingV2, _roadEditBusLaneV2, _roadEditBusBayV2, _roadEditSolidV2;
        private Button _roadEditStopSignV2, _roadEditNoCrosswalkV2, _roadEditNoLeftV2, _roadEditKeepCornerV2;
        private void OpenRoadEditV2(RoadEdge edge)
        {
            _editEdgeV2 = edge.Id;
            _editKindV2 = edge.Kind;
            _editLaneFlagsV2 = edge.LaneFlags;
            _editFlagsV2 = edge.EditFlags;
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
                _roadEditBusBayV2 = AddToggle(laneRow, UiText.RoadEditBusBay, RoadEditFlags.BusBayRight);
                _roadEditSolidV2 = AddToggle(laneRow, UiText.RoadEditSolid, RoadEditFlags.SolidCenterLine);

                // Row 3: Nút giao
                var junctionRow = _roadEditV2.AddOptionGroup(UiText.RoadEditGroupJunction);
                _roadEditStopSignV2 = AddToggle(junctionRow, UiText.RoadEditStopSign, RoadEditFlags.StopSignStart | RoadEditFlags.StopSignEnd);
                _roadEditNoCrosswalkV2 = AddToggle(junctionRow, UiText.RoadEditNoCrosswalk, RoadEditFlags.NoCrosswalkStart | RoadEditFlags.NoCrosswalkEnd);
                _roadEditNoLeftV2 = AddToggle(junctionRow, UiText.RoadEditLeft, RoadEditFlags.NoLeftTurnStart | RoadEditFlags.NoLeftTurnEnd);
                _roadEditKeepCornerV2 = AddToggle(junctionRow, UiText.KeepCorner, RoadEditFlags.ForceTrafficLightStart | RoadEditFlags.ForceTrafficLightEnd);

                Button AddToggle(VisualElement row, string label, RoadEditFlags flags)
                {
                    var btn = XUi.Button(label, () => ToggleRoadEditV2(flags), ButtonKind.Secondary);
                    row.Add(btn);
                    return btn;
                }
            }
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
                _editLaneFlagsV2 = RoadProfile.EncodeLaneFlags(_editLaneFlagsV2, cur >= 6 ? 4 : 6, false);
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
            _roadEditBusBayV2.EnableInClassList("x-button--active", busBay);
            _roadEditSolidV2.text = solid ? UiText.RoadEditSolid : UiText.RoadEditDashed;
            _roadEditSolidV2.EnableInClassList("x-button--active", solid);

            _roadEditStopSignV2.EnableInClassList("x-button--active", stopSign);
            _roadEditNoCrosswalkV2.EnableInClassList("x-button--active", noCrosswalk);
            _roadEditNoLeftV2.EnableInClassList("x-button--active", noLeft);
            _roadEditKeepCornerV2.EnableInClassList("x-button--active", keepCorner);

            bool changed = _editKindV2 != edge.Kind || _editLaneFlagsV2 != edge.LaneFlags || _editFlagsV2 != edge.EditFlags;
            string quote = UiText.RoadEditSummaryV2(UiText.RoadKind(_editKindV2),
                solid, noLeft, busBay, keepCorner, price, _editKindV2 == RoadKind.OneWay, reversed, openMedian);
            _roadEditV2.Confirm.text = UiText.RoadEditApply(price);
            bool canConfirm = changed && price <= economy.AvailableFunds;
            if (_roadEditV2.Open) _roadEditV2.UpdateContent(quote, canConfirm);
            else _roadEditV2.Show(quote, canConfirm);
        }

        private void ConfirmRoadEditV2()
        {
            var city = _worldV2.City;
            if (city.Economy.TryEditRoad(_editEdgeV2, _editKindV2, _editLaneFlagsV2, _editFlagsV2, out var undo, out var redo, out var failure))
            {
                _worldV2.RememberChange(undo, redo);
                city.Zones.SyncWithRoadNetwork();
                _audio?.PlayUpgrade();
                XCityHaptics.Build();
                CloseRoadEditV2();
            }
            else ShowToast(UiText.RoadFailure(failure), ChipKind.Warning, UiIcon.Info);
        }

        private ToolReview _railReviewV2;
        private Button _railModeV2;

        private bool RailToolV2 => _activeTool is BuildTool.Rail or BuildTool.DoubleRail;
        private readonly CubicBezier3D[] _singleRailGuideV2 = new CubicBezier3D[1];
        private readonly CubicBezier3D[] _doubleRailGuideV2 = new CubicBezier3D[2];

        private void ShowTrackGuidesV2(Vec3 from, Vec3 to, out int price, out float length)
        {
            bool paired = _activeTool == BuildTool.DoubleRail;
            price = _worldV2.QuoteTrack(from, to, paired, out var first, out var second);
            length = first.Length;
            if (price < 0)
            {
                foreach (var guide in _roadGuidesV2) guide.positionCount = 0;
                return;
            }
            var guides = paired ? _doubleRailGuideV2 : _singleRailGuideV2;
            guides[0] = first;
            if (paired) guides[1] = second;
            ShowRoadGuidesV2(guides);
        }

        private void ShowRailReviewV2()
        {
            var start = _startV2.Value;
            var end = _endV2.Value;
            ShowTrackGuidesV2(start, end, out int price, out float length);
            string title = _activeTool == BuildTool.DoubleRail ? UiText.DoubleRailTrack : UiText.BuildRail;
            if (_railReviewV2 == null)
            {
                _railReviewV2 = new ToolReview(_hud, UiText.BuildRail, ConfirmRailV2, CancelWorldGestureV2);
                _railModeV2 = _railReviewV2.AddAction(UiText.RailModeDouble, () =>
                {
                    _activeTool = _gestureToolV2 = _activeTool == BuildTool.DoubleRail ? BuildTool.Rail : BuildTool.DoubleRail;
                    ShowRailReviewV2();
                });
            }
            _railModeV2.text = _activeTool == BuildTool.DoubleRail ? UiText.RailModeSingle : UiText.RailModeDouble;
            _railReviewV2.Confirm.text = title;
            string quote = price < 0 ? UiText.InvalidRailTrack : UiText.RoadReviewV2(price, length, 0, RoadSnapKind.None);
            _railReviewV2.Show(quote, price >= 0 && price <= _worldV2.City.Economy.AvailableFunds);
        }

        private void ConfirmRailV2()
        {
            if (!_startV2.HasValue || !_endV2.HasValue) return;
            if (!_worldV2.TryBuildTrack(_startV2.Value, _endV2.Value, _activeTool == BuildTool.DoubleRail)) return;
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
