using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;

namespace XCity
{
    // Road edit section docked in the right-hand inspector: one edge, the whole route, or a dragged span.
    public partial class XCityBootstrap
    {
        private enum RoadEditScopeV2 : byte { Edge, Route, Span }

        private static readonly RoadKind[] EditKindsV2 =
            { RoadKind.Street, RoadKind.OneWay, RoadKind.Avenue, RoadKind.Boulevard, RoadKind.Pedestrian };
        private V2.EntityId _editEdgeV2;
        private RoadKind _editKindV2;
        private byte _editLaneFlagsV2;
        private RoadEditFlags _editFlagsV2;
        private ToolReview _roadEditV2;
        private RoadEditScopeV2 _roadEditScopeV2;
        private List<V2.EntityId> _editRouteV2 = new List<V2.EntityId>();
        private float _spanStartDistV2 = -1f, _spanEndDistV2 = -1f;
        private bool _spanDraggingV2, _spanMovedV2;

        private Button _roadEditKindButtonV2, _roadEditLanesButtonV2, _roadEditTreesButtonV2;
        private Button _roadEditScopeEdgeV2, _roadEditScopeRouteV2, _roadEditScopeSpanV2;
        private Button _reverseLaneV2, _roadEditMedianButtonV2;
        private Button _roadEditNoParkingV2, _roadEditBusLaneV2, _roadEditBikeLaneV2, _roadEditTramTrackV2, _roadEditBusBayV2, _roadEditSolidV2;
        private Button _roadEditStopSignV2, _roadEditYieldV2, _roadEditNoCrosswalkV2, _roadEditOverpassV2, _roadEditNoLeftV2, _roadEditKeepCornerV2;
        private VisualElement _roadEditJunctionGroupV2, _roadEditTurnGroupV2;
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

        private const RoadEditFlags StopSignEndsV2 = RoadEditFlags.StopSignStart | RoadEditFlags.StopSignEnd;
        private const RoadEditFlags YieldEndsV2 = RoadEditFlags.YieldStart | RoadEditFlags.YieldEnd;
        private const RoadEditFlags CrosswalkEndsV2 = RoadEditFlags.NoCrosswalkStart | RoadEditFlags.NoCrosswalkEnd;
        private const RoadEditFlags OverpassEndsV2 = RoadEditFlags.PedestrianOverpassStart | RoadEditFlags.PedestrianOverpassEnd;
        private const RoadEditFlags NoLeftEndsV2 = RoadEditFlags.NoLeftTurnStart | RoadEditFlags.NoLeftTurnEnd;
        private const RoadEditFlags KeepCornerEndsV2 = RoadEditFlags.ForceTrafficLightStart | RoadEditFlags.ForceTrafficLightEnd;
        private const RoadEditFlags BusBaySidesV2 = RoadEditFlags.BusBayRight | RoadEditFlags.BusBayLeft;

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

        private static float NextSignalGreenPresetV2(float current)
        {
            for (int i = 0; i < SignalGreenPresetsV2.Length; i++)
                if (SignalGreenPresetsV2[i] > current + 0.25f) return SignalGreenPresetsV2[i];
            return SignalGreenPresetsV2[0];
        }

        // Off -> both -> first only -> second only -> off.
        private static RoadEditFlags NextFlagPairV2(RoadEditFlags flags, RoadEditFlags first, RoadEditFlags second)
        {
            var both = first | second;
            var current = flags & both;
            var next = current == 0 ? both : current == both ? first : current == first ? second : RoadEditFlags.None;
            return (flags & ~both) | next;
        }

        private static string FlagPairStateV2(RoadEditFlags flags, RoadEditFlags first, RoadEditFlags second,
            string bothName, string firstName, string secondName)
        {
            var current = flags & (first | second);
            return current == 0 ? UiText.RoadEditPairOff : current == (first | second) ? bothName : current == first ? firstName : secondName;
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

        private void SetupRoadEditV2(VisualElement content)
        {
            _roadEditV2 = new ToolReview(content, UiText.UiKitApply, ConfirmRoadEditV2, ResetRoadEditV2, boundToHud: false);
            _roadEditV2.Root.AddToClassList("x-road-edit");
            _roadEditV2.Root.AddToClassList("x-road-edit--docked");
            _roadEditV2.ActionsRow.AddToClassList("x-road-edit__footer");

            var scopeRow = _roadEditV2.AddOptionGroup(UiText.RoadEditGroupScope, first: true);
            _roadEditScopeEdgeV2 = AddButton(scopeRow, UiText.RoadEditScopeEdge, () => SetRoadEditScopeV2(RoadEditScopeV2.Edge));
            _roadEditScopeRouteV2 = AddButton(scopeRow, UiText.RoadEditScopeRoute, () => SetRoadEditScopeV2(RoadEditScopeV2.Route));
            _roadEditScopeSpanV2 = AddButton(scopeRow, UiText.RoadEditScopeSpan, () => SetRoadEditScopeV2(RoadEditScopeV2.Span));

            var configRow = _roadEditV2.AddOptionGroup(UiText.RoadEditGroupConfig);
            _roadEditKindButtonV2 = AddButton(configRow, UiText.RoadEditKindButton, CycleRoadEditKindV2);
            _roadEditLanesButtonV2 = AddButton(configRow, UiText.RoadLanesButton(2), CycleRoadEditLanesV2);
            _reverseLaneV2 = AddButton(configRow, UiText.ReverseLane, () => ToggleRoadEditV2(RoadEditFlags.ReverseOneWay));
            _roadEditTreesButtonV2 = AddButton(configRow, UiText.RoadEditTreesOff, ToggleRoadEditTreesV2);
            _roadEditMedianButtonV2 = AddButton(configRow, UiText.RoadEditMedianClosed, () => ToggleRoadEditV2(RoadEditFlags.OpenMedian));

            var laneRow = _roadEditV2.AddOptionGroup(UiText.RoadEditGroupLanes);
            _roadEditNoParkingV2 = AddButton(laneRow, UiText.RoadEditNoParking, () => ToggleRoadEditV2(RoadEditFlags.NoCurbParking));
            _roadEditBusLaneV2 = AddButton(laneRow, UiText.RoadEditBusLane, () => ToggleRoadEditV2(RoadEditFlags.BusLane));
            _roadEditBikeLaneV2 = AddButton(laneRow, UiText.RoadEditBikeLane, () => ToggleRoadEditV2(RoadEditFlags.BikeLane));
            _roadEditTramTrackV2 = AddButton(laneRow, UiText.RoadEditTramTrack, () => ToggleRoadEditV2(RoadEditFlags.TramTrack));
            _roadEditBusBayV2 = AddButton(laneRow, UiText.RoadEditBusBay, () => CycleRoadEditPairV2(RoadEditFlags.BusBayRight, RoadEditFlags.BusBayLeft));
            _roadEditSolidV2 = AddButton(laneRow, UiText.RoadEditSolid, () => ToggleRoadEditV2(RoadEditFlags.SolidCenterLine));

            var junctionRow = _roadEditV2.AddOptionGroup(UiText.RoadEditGroupJunction);
            _roadEditJunctionGroupV2 = junctionRow.parent;
            _roadEditStopSignV2 = AddPair(junctionRow, StopSignEndsV2);
            _roadEditYieldV2 = AddPair(junctionRow, YieldEndsV2);
            _roadEditNoCrosswalkV2 = AddPair(junctionRow, CrosswalkEndsV2);
            _roadEditOverpassV2 = AddPair(junctionRow, OverpassEndsV2);
            _roadEditNoLeftV2 = AddPair(junctionRow, NoLeftEndsV2);
            _roadEditKeepCornerV2 = AddPair(junctionRow, KeepCornerEndsV2);

            var turnRow = _roadEditV2.AddOptionGroup(UiText.RoadEditGroupTurns);
            _roadEditTurnGroupV2 = turnRow.parent;
            for (int i = 0; i < MaxEditableLanesV2; i++)
            {
                int laneIdx = i;
                _roadEditLaneArrowsV2[i] = AddButton(turnRow, FormatLaneTurnMaskV2(laneIdx, LaneTurnMask.All), () => CycleRoadEditLaneMaskV2(laneIdx));
            }
            _roadEditSignalModeV2 = AddButton(turnRow, UiText.SignalPhaseModeLabel(SignalPhaseMode.Auto), CycleRoadEditSignalModeV2);
            _roadEditSignalGreenAV2 = AddButton(turnRow, UiText.SignalGreenLabel("A", 7), CycleRoadEditSignalGreenAV2);
            _roadEditSignalGreenBV2 = AddButton(turnRow, UiText.SignalGreenLabel("B", 7), CycleRoadEditSignalGreenBV2);

            static Button AddButton(VisualElement row, string label, Action clicked)
            {
                var button = XUi.Button(label, clicked, ButtonKind.Secondary);
                row.Add(button);
                return button;
            }

            Button AddPair(VisualElement row, RoadEditFlags ends)
            {
                var start = ends & ~(ends - 1); // lowest bit is the Start flag
                return AddButton(row, "", () => CycleRoadEditPairV2(start, ends & ~start));
            }
        }

        // Keeps the docked section on the inspected road; pending edits survive refreshes of the same road.
        private void SyncRoadEditWithInspectorV2()
        {
            if (_roadEditV2 == null) return;
            if (_inspectRoadV2.IsValid && _worldV2.City.Roads.TryGetEdge(_inspectRoadV2, out var road))
            {
                if (_editEdgeV2 != road.Id || !_roadEditV2.Open) OpenRoadEditV2(road);
            }
            else if (_roadEditV2.Open) CloseRoadEditV2();
        }

        private void OpenRoadEditV2(RoadEdge edge)
        {
            if (_roadEditV2 == null) return;
            if (_editEdgeV2 != edge.Id) _roadEditScopeV2 = RoadEditScopeV2.Edge;
            LoadRoadEditV2(edge);
            RefreshRoadEditV2();
        }

        private void LoadRoadEditV2(in RoadEdge edge)
        {
            _editEdgeV2 = edge.Id;
            _editKindV2 = edge.Kind;
            _editLaneFlagsV2 = edge.LaneFlags;
            _editFlagsV2 = edge.EditFlags & ~RoadEditFlags.OpenMedianFull;
            _spanStartDistV2 = _spanEndDistV2 = -1f;
            _spanDraggingV2 = false;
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
            _editRouteV2 = RoadBuilderV2.TraceRoadRoute(roads, edge.Id);
        }

        private void ResetRoadEditV2()
        {
            if (_roadEditV2 != null && _worldV2.City.Roads.TryGetEdge(_editEdgeV2, out var edge))
            {
                LoadRoadEditV2(edge);
                RefreshRoadEditV2();
            }
            else CloseRoadEditV2();
        }

        private void SetRoadEditScopeV2(RoadEditScopeV2 scope)
        {
            _roadEditScopeV2 = scope;
            _spanStartDistV2 = _spanEndDistV2 = -1f;
            // Route and span edits never flip direction, so drop a pending reverse.
            if (scope != RoadEditScopeV2.Edge)
                _editFlagsV2 = (_editFlagsV2 & ~RoadEditFlags.ReverseOneWay) | (CurrentEditEdgeFlagsV2() & RoadEditFlags.ReverseOneWay);
            RefreshRoadEditV2();
        }

        private RoadEditFlags CurrentEditEdgeFlagsV2() =>
            _worldV2.City.Roads.TryGetEdge(_editEdgeV2, out var edge) ? edge.EditFlags : RoadEditFlags.None;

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

        private void CycleRoadEditPairV2(RoadEditFlags first, RoadEditFlags second)
        {
            _editFlagsV2 = NextFlagPairV2(_editFlagsV2, first, second);
            RefreshRoadEditV2();
        }

        private bool TryGetEditSpanV2(in RoadEdge edge, out float start, out float end)
        {
            start = end = 0f;
            if (_spanStartDistV2 < 0f || _spanEndDistV2 < 0f) return false;
            RoadBuilderV2.ResolvePartialBulldozeSpan(edge.Length, _spanStartDistV2, _spanEndDistV2, out start, out end);
            return end - start >= 1f;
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
            var scope = _roadEditScopeV2;
            bool single = scope == RoadEditScopeV2.Edge;
            var previewProfile = RoadProfile.Get(_editKindV2, _editLaneFlagsV2, _editFlagsV2);
            if (previewProfile.MedianHalfWidth <= 0f)
                _editFlagsV2 &= ~RoadEditFlags.OpenMedian;
            bool hasMedian = previewProfile.MedianHalfWidth > 0f;
            bool openMedian = hasMedian && (_editFlagsV2 & RoadEditFlags.OpenMedian) != 0;
            bool hasTrees = RoadProfile.HasTrees(_editKindV2, _editLaneFlagsV2);
            bool reversed = _editKindV2 == RoadKind.OneWay && (_editFlagsV2 & RoadEditFlags.ReverseOneWay) != 0;
            bool solid = (_editFlagsV2 & RoadEditFlags.SolidCenterLine) != 0;
            bool supportsParking = RoadProfile.SupportsCurbParking(_editKindV2);
            bool noParking = supportsParking && !previewProfile.CurbParkingAllowed;
            bool busLane = (_editFlagsV2 & RoadEditFlags.BusLane) != 0;
            bool busBay = (_editFlagsV2 & BusBaySidesV2) != 0;
            bool noLeft = (_editFlagsV2 & NoLeftEndsV2) != 0;
            bool keepCorner = (_editFlagsV2 & KeepCornerEndsV2) != 0;

            _roadEditScopeEdgeV2.EnableInClassList("x-button--active", scope == RoadEditScopeV2.Edge);
            _roadEditScopeRouteV2.EnableInClassList("x-button--active", scope == RoadEditScopeV2.Route);
            _roadEditScopeSpanV2.EnableInClassList("x-button--active", scope == RoadEditScopeV2.Span);
            _roadEditScopeRouteV2.SetEnabled(_editRouteV2.Count > 1);

            _roadEditKindButtonV2.text = UiText.RoadEditKindValue(UiText.RoadKind(_editKindV2));
            _roadEditKindButtonV2.SetEnabled(Array.IndexOf(EditKindsV2, edge.Kind) >= 0);
            _roadEditKindButtonV2.EnableInClassList("x-button--active", _editKindV2 != edge.Kind);

            int curLanes = RoadProfile.LaneCountOf(_editKindV2, _editLaneFlagsV2);
            _roadEditLanesButtonV2.text = _editKindV2 == RoadKind.Pedestrian
                ? UiText.RoadPedSizeButton(RoadProfile.IsWidePedestrian(_editKindV2, _editLaneFlagsV2))
                : UiText.RoadLanesButton(curLanes);
            _roadEditLanesButtonV2.EnableInClassList("x-button--active", curLanes != RoadProfile.LaneCountOf(edge.Kind, edge.LaneFlags));

            // A reversed piece of a one-way road would face the traffic around it, so only whole edges flip.
            SetShown(_reverseLaneV2, single && _editKindV2 == RoadKind.OneWay);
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
            SetShown(_roadEditBikeLaneV2, supportsBikeLane);
            _roadEditBikeLaneV2.EnableInClassList("x-button--active", supportsBikeLane && (_editFlagsV2 & RoadEditFlags.BikeLane) != 0);
            bool supportsTram = RoadProfile.SupportsTramTrack(_editKindV2);
            SetShown(_roadEditTramTrackV2, supportsTram);
            _roadEditTramTrackV2.EnableInClassList("x-button--active", supportsTram && (_editFlagsV2 & RoadEditFlags.TramTrack) != 0);
            _roadEditBusBayV2.text = UiText.RoadEditPairValue(UiText.RoadEditBusBay, FlagPairStateV2(_editFlagsV2,
                RoadEditFlags.BusBayRight, RoadEditFlags.BusBayLeft, UiText.RoadEditSideBoth, UiText.RoadEditSideRight, UiText.RoadEditSideLeft));
            _roadEditBusBayV2.EnableInClassList("x-button--active", busBay);
            _roadEditSolidV2.text = solid ? UiText.RoadEditSolid : UiText.RoadEditDashed;
            _roadEditSolidV2.EnableInClassList("x-button--active", solid);

            SetShown(_roadEditJunctionGroupV2, single);
            ShowPair(_roadEditStopSignV2, UiText.RoadEditStopSign, StopSignEndsV2, true);
            ShowPair(_roadEditYieldV2, UiText.RoadEditYield, YieldEndsV2, true);
            ShowPair(_roadEditNoCrosswalkV2, UiText.RoadEditNoCrosswalk, CrosswalkEndsV2, true);
            ShowPair(_roadEditOverpassV2, UiText.RoadEditPedestrianOverpass, OverpassEndsV2,
                previewProfile.SidewalkWidth > 0f && _editKindV2 != RoadKind.Pedestrian);
            ShowPair(_roadEditNoLeftV2, UiText.RoadEditLeft, NoLeftEndsV2, true);
            ShowPair(_roadEditKeepCornerV2, UiText.KeepCorner, KeepCornerEndsV2, true);

            SetShown(_roadEditTurnGroupV2, single);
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
                _roadEditSignalModeV2.text = UiText.SignalPhaseModeLabel(_editSignalModeV2);
                _roadEditSignalModeV2.EnableInClassList("x-button--active", _editSignalModeV2 != SignalPhaseMode.Auto);
                _roadEditSignalGreenAV2.text = UiText.SignalGreenLabel("A", (int)MathF.Round(_editSignalGreenAV2));
                _roadEditSignalGreenAV2.EnableInClassList("x-button--active", MathF.Abs(_editSignalGreenAV2 - 7f) > 0.25f);
                _roadEditSignalGreenBV2.text = UiText.SignalGreenLabel("B", (int)MathF.Round(_editSignalGreenBV2));
                _roadEditSignalGreenBV2.EnableInClassList("x-button--active", MathF.Abs(_editSignalGreenBV2 - 7f) > 0.25f);
                var editedSig = JunctionSignalConfig.Sanitize(_editSignalModeV2, _editSignalGreenAV2, _editSignalGreenBV2);
                signalChanged = !editedSig.Equals(origSig);
            }

            bool bodyChanged = _editKindV2 != edge.Kind || _editLaneFlagsV2 != edge.LaneFlags ||
                ((_editFlagsV2 ^ edge.EditFlags) & RoadProfile.CorridorFlags & ~RoadEditFlags.OpenMedianFull) != 0;
            bool changed;
            int price;
            string scopeText;
            if (scope == RoadEditScopeV2.Route)
            {
                price = economy.QuoteRoadRouteEdit(_editRouteV2, _editKindV2, _editLaneFlagsV2);
                float length = 0f;
                foreach (var id in _editRouteV2)
                    if (roads.TryGetEdge(id, out var part)) length += part.Length;
                // A longer route applies this edge's settings to the rest even when nothing was toggled.
                changed = bodyChanged || _editRouteV2.Count > 1;
                scopeText = UiText.RoadEditRouteSummary(_editRouteV2.Count, length);
                ShowRoadEditSelectionV2(_editRouteV2, edge, -1f, -1f);
            }
            else if (scope == RoadEditScopeV2.Span)
            {
                bool hasSpan = TryGetEditSpanV2(edge, out float s0, out float s1);
                int edgePrice = economy.QuoteRoadEdit(_editEdgeV2, _editKindV2, _editLaneFlagsV2);
                price = hasSpan && edge.Length > 0f ? Mathf.CeilToInt(edgePrice * (s1 - s0) / edge.Length) : 0;
                changed = hasSpan && bodyChanged;
                scopeText = hasSpan ? UiText.RoadEditSpanSummary(s1 - s0) : UiText.RoadEditSpanHint;
                ShowRoadEditSelectionV2(null, edge, hasSpan ? s0 : -1f, hasSpan ? s1 : -1f);
            }
            else
            {
                bool roadChanged = bodyChanged || _editFlagsV2 != (edge.EditFlags & ~RoadEditFlags.OpenMedianFull);
                price = roadChanged ? economy.QuoteRoadEdit(_editEdgeV2, _editKindV2, _editLaneFlagsV2) : 0;
                changed = roadChanged || laneMasksChanged || signalChanged;
                scopeText = null;
                ShowRoadEditSelectionV2(null, edge, -1f, -1f);
            }

            string quote = UiText.RoadEditSummaryV2(UiText.RoadKind(_editKindV2),
                solid, noLeft && single, busBay, keepCorner && single, price, _editKindV2 == RoadKind.OneWay, reversed, openMedian);
            if (scopeText != null) quote = scopeText + " · " + quote;
            _roadEditV2.Confirm.text = UiText.RoadEditApply(price);
            bool canConfirm = changed && price <= economy.AvailableFunds;
            if (_roadEditV2.Open) _roadEditV2.UpdateContent(quote, canConfirm);
            else _roadEditV2.Show(quote, canConfirm);

            void ShowPair(Button button, string name, RoadEditFlags ends, bool supported)
            {
                SetShown(button, supported);
                if (!supported) return;
                var start = ends & ~(ends - 1);
                var state = FlagPairStateV2(_editFlagsV2, start, ends & ~start,
                    UiText.RoadEditEndsBoth, UiText.RoadEditEndA, UiText.RoadEditEndB);
                button.text = UiText.RoadEditPairValue(name, state);
                button.EnableInClassList("x-button--active", (_editFlagsV2 & ends) != 0);
            }
        }

        private void ConfirmRoadEditV2()
        {
            var city = _worldV2.City;
            if (!city.Roads.TryGetEdge(_editEdgeV2, out var edge))
            {
                CloseRoadEditV2();
                return;
            }
            Func<bool> undo = null, redo = null;
            var failure = RoadBuildFailure.None;
            var nextEdge = edge.Id;
            bool ok = true;
            if (_roadEditScopeV2 == RoadEditScopeV2.Route)
            {
                ok = city.Economy.TryEditRoadRoute(_editRouteV2, _editKindV2, _editLaneFlagsV2, _editFlagsV2, out undo, out redo, out failure);
            }
            else if (_roadEditScopeV2 == RoadEditScopeV2.Span)
            {
                ok = TryGetEditSpanV2(edge, out float s0, out float s1) &&
                    city.Economy.TryEditRoadSpan(edge.Id, s0, s1, _editKindV2, _editLaneFlagsV2, _editFlagsV2,
                        out undo, out redo, out nextEdge, out failure);
            }
            else
            {
                var flags = _editFlagsV2 | (edge.EditFlags & RoadEditFlags.OpenMedianFull);
                bool roadChanged = _editKindV2 != edge.Kind || _editLaneFlagsV2 != edge.LaneFlags || flags != edge.EditFlags;
                if (roadChanged)
                    ok = city.Economy.TryEditRoad(_editEdgeV2, _editKindV2, _editLaneFlagsV2, flags, out undo, out redo, out failure);
                if (ok)
                {
                    int laneCount = _editKindV2 == RoadKind.Pedestrian ? 0 : Math.Min(MaxEditableLanesV2, RoadProfile.LaneCountOf(_editKindV2, _editLaneFlagsV2));
                    for (int i = 0; i < laneCount; i++)
                        city.Roads.SetLaneTurnMask(_editEdgeV2, i, _editLaneMasksV2[i]);
                    if (_editSignalNodeV2.IsValid)
                        city.Roads.SetJunctionSignalConfig(_editSignalNodeV2, _editSignalModeV2, _editSignalGreenAV2, _editSignalGreenBV2);
                }
            }
            if (!ok)
            {
                ShowToast(UiText.RoadFailure(failure), ChipKind.Warning, UiIcon.Info);
                return;
            }
            if (undo != null)
            {
                _worldV2.RememberChange(undo, redo);
                city.Zones.SyncWithRoadNetwork();
            }
            _cityDirty = true;
            _audio?.PlayUpgrade();
            XCityHaptics.Build();
            // A span edit leaves the new piece selected so it can be tuned further.
            _inspectRoadV2 = nextEdge;
            _editEdgeV2 = default;
            RefreshInspectorV2();
        }

        private void CloseRoadEditV2()
        {
            _editEdgeV2 = default;
            _spanDraggingV2 = false;
            _roadEditV2?.Hide();
            ClearRoadEditSelectionV2();
        }

        private bool _roadEditSelectionShownV2;

        private void ShowRoadEditSelectionV2(List<V2.EntityId> route, in RoadEdge edge, float spanStart, float spanEnd)
        {
            var roads = _worldV2.City.Roads;
            int drawn = 0;
            if (route != null)
            {
                foreach (var id in route)
                    if (roads.TryGetEdge(id, out var part)) Draw(part, 0f, part.Length);
            }
            else if (spanStart >= 0f && spanEnd > spanStart)
                Draw(edge, spanStart, spanEnd);
            else Draw(edge, 0f, edge.Length);
            for (int i = drawn; i < _roadGuidesV2.Count; i++) _roadGuidesV2[i].positionCount = 0;
            _roadEditSelectionShownV2 = true;

            void Draw(in RoadEdge owner, float from, float to)
            {
                float offset = RoadProfile.Get(owner).RoadwayHalfWidth;
                const float width = .38f;
                int points = Mathf.Clamp(Mathf.CeilToInt((to - from) / 2f) + 1, 2, 128);
                var left = AcquireRoadGuideV2(drawn++, width, ReviewGuideMaterialV2);
                var right = AcquireRoadGuideV2(drawn++, width, ReviewGuideMaterialV2);
                left.startColor = left.endColor = right.startColor = right.endColor = MapPresentationColors.MapTeal;
                left.positionCount = right.positionCount = points;
                var terrain = _worldV2.City.Terrain;
                for (int i = 0; i < points; i++)
                {
                    owner.Curve.SampleAtDistance(Mathf.Lerp(from, to, i / (float)(points - 1)), out var point, out var tangent);
                    var side = new Vector3(tangent.Z, 0f, -tangent.X).normalized * offset;
                    var center = RoadRibbonRenderer.Vector(point);
                    left.SetPosition(i, Raise(center - side, owner.Elevation));
                    right.SetPosition(i, Raise(center + side, owner.Elevation));
                }

                Vector3 Raise(Vector3 p, RoadElevationMode elevation)
                {
                    if (elevation == RoadElevationMode.Ground)
                        p.y = Mathf.Max(p.y, terrain.SampleHeight(p.x, p.z));
                    return p + Vector3.up * .35f;
                }
            }
        }

        private void ClearRoadEditSelectionV2()
        {
            if (!_roadEditSelectionShownV2) return;
            _roadEditSelectionShownV2 = false;
            for (int i = 0; i < _roadGuidesV2.Count; i++) _roadGuidesV2[i].positionCount = 0;
        }

        // Span scope: a drag that starts on the edited road marks the span instead of panning the map.
        private bool TryBeginRoadSpanDragV2(Vector2 screen)
        {
            _spanDraggingV2 = false;
            if (_roadEditScopeV2 != RoadEditScopeV2.Span || _roadEditV2?.Open != true ||
                !_worldV2.City.Roads.TryGetEdge(_editEdgeV2, out var edge) ||
                !_worldV2.PickGround(_cam.ScreenPointToRay(screen), out var hit)) return false;
            var point = CityWorldV2.Flat(hit);
            if (!_worldV2.FindRoad(point, out var picked) || picked.Id != edge.Id) return false;
            _spanStartDistV2 = _spanEndDistV2 = edge.Curve.ClosestPoint(point, out _, out _);
            _spanDraggingV2 = true;
            _spanMovedV2 = false;
            return true;
        }

        private void UpdateRoadSpanDragV2(Vector2 screen)
        {
            if (!_worldV2.City.Roads.TryGetEdge(_editEdgeV2, out var edge) ||
                !_worldV2.PickGround(_cam.ScreenPointToRay(screen), out var hit)) return;
            _spanEndDistV2 = edge.Curve.ClosestPoint(CityWorldV2.Flat(hit), out _, out _);
            _spanMovedV2 |= IsPanMovement(screen);
            RefreshRoadEditV2();
        }

        // False for a plain tap, which then falls through to normal inspection.
        private bool FinishRoadSpanDragV2(Vector2 screen)
        {
            _spanDraggingV2 = false;
            if (!_spanMovedV2) return false;
            UpdateRoadSpanDragV2(screen);
            return true;
        }
    }
}
