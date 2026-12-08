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

        private Button _roadEditKindButtonV2, _roadEditTreesButtonV2;
        private readonly Button[] _roadEditLaneChoicesV2 = new Button[3];
        private Button _roadEditScopeEdgeV2, _roadEditScopeRouteV2, _roadEditScopeSpanV2;
        private Button _reverseLaneV2, _roadEditMedianButtonV2;
        private Button _roadEditNoParkingV2, _roadEditBusLaneV2, _roadEditBikeLaneV2, _roadEditTramTrackV2, _roadEditBusBayV2, _roadEditSolidV2;
        private Button _roadEditStopSignV2, _roadEditYieldV2, _roadEditNoCrosswalkV2, _roadEditOverpassV2, _roadEditNoLeftV2, _roadEditKeepCornerV2;
        private VisualElement _roadEditScopeGroupV2, _roadEditTurnGroupV2;
        private Label _roadEditScopeHintV2;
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

        private void SetupRoadEditV2(VisualElement content, VisualElement scopeContent = null)
        {
            _roadEditV2 = new ToolReview(content, UiText.UiKitApply, ConfirmRoadEditV2, ResetRoadEditV2, boundToHud: false);
            _roadEditV2.Root.AddToClassList("x-road-edit");
            _roadEditV2.Root.AddToClassList("x-road-edit--docked");
            _roadEditV2.ActionsRow.AddToClassList("x-road-edit__footer");

            var controls = HudBox("x-road-edit__controls");
            _roadEditV2.Root.Insert(0, controls);
            _roadEditScopeGroupV2 = HudBox("x-road-edit__group");
            (scopeContent ?? controls).Insert(0, _roadEditScopeGroupV2);
            _roadEditScopeGroupV2.Add(HudText(UiText.RoadEditGroupScope, XUi.Caption, "x-road-edit__group-label", "x-road-edit__group-label--first"));
            var scopeRow = HudBox("x-road-edit__segment");
            scopeRow.name = "road-edit-scope";
            _roadEditScopeGroupV2.Add(scopeRow);
            _roadEditScopeEdgeV2 = AddSegment(scopeRow, UiText.RoadEditScopeEdge, () => SetRoadEditScopeV2(RoadEditScopeV2.Edge));
            _roadEditScopeRouteV2 = AddSegment(scopeRow, UiText.RoadEditScopeRoute, () => SetRoadEditScopeV2(RoadEditScopeV2.Route));
            _roadEditScopeSpanV2 = AddSegment(scopeRow, UiText.RoadEditScopeSpan, () => SetRoadEditScopeV2(RoadEditScopeV2.Span));
            _roadEditScopeHintV2 = HudText("", XUi.Secondary, "x-inspector__wrap");
            _roadEditScopeGroupV2.Add(_roadEditScopeHintV2);
            SetShown(_roadEditScopeGroupV2, false);

            controls.Add(HudText(UiText.RoadEditKindButton, XUi.Caption, "x-road-edit__group-label", "x-road-edit__group-label--first"));
            var lanes = HudBox("x-road-edit__segment");
            lanes.name = "road-edit-lane-count";
            controls.Add(lanes);
            for (int i = 0; i < _roadEditLaneChoicesV2.Length; i++)
            {
                int choice = i;
                _roadEditLaneChoicesV2[i] = AddSegment(lanes, "", () => SetRoadEditLaneChoiceV2(choice));
            }

            var options = HudBox("x-road-edit__options");
            controls.Add(options);
            _roadEditNoParkingV2 = AddOption(options, UiText.InspectorRoadParking, UiIcon.Map, () => ToggleRoadEditV2(RoadEditFlags.NoCurbParking));
            _roadEditBusLaneV2 = AddOption(options, UiText.RoadEditBusLane, UiIcon.Road, () => ToggleRoadEditV2(RoadEditFlags.BusLane));
            _roadEditBusBayV2 = AddOption(options, UiText.InspectorRoadBusBay, UiIcon.Cottage,
                () => CycleRoadEditPairV2(RoadEditFlags.BusBayRight, RoadEditFlags.BusBayLeft));
            _roadEditMedianButtonV2 = AddOption(options, UiText.InspectorRoadMedian, UiIcon.ExpandMore, () => ToggleRoadEditV2(RoadEditFlags.OpenMedian));
            _roadEditNoLeftV2 = AddPair(options, UiText.RoadEditLeft, UiIcon.ArrowBack, NoLeftEndsV2);
            _roadEditKeepCornerV2 = AddPair(options, UiText.TrafficLight, UiIcon.Bolt, KeepCornerEndsV2);
            _roadEditTreesButtonV2 = AddOption(options, UiText.InspectorRoadTrees, UiIcon.Park, ToggleRoadEditTreesV2);
            var streetlights = AddOption(options, UiText.InspectorRoadStreetlights, UiIcon.Bolt, null);
            SetRoadEditOptionStateV2(streetlights, false, UiText.InspectorRoadStreetlightsAuto);
            streetlights.SetEnabled(false);
            _roadEditSolidV2 = AddOption(options, UiText.RoadEditSolid, UiIcon.Layers, () => ToggleRoadEditV2(RoadEditFlags.SolidCenterLine));
            _reverseLaneV2 = AddOption(options, UiText.ReverseLane, UiIcon.RotateLeft, () => ToggleRoadEditV2(RoadEditFlags.ReverseOneWay));
            _roadEditBikeLaneV2 = AddOption(options, UiText.RoadEditBikeLane, UiIcon.Pointer, () => ToggleRoadEditV2(RoadEditFlags.BikeLane));
            _roadEditTramTrackV2 = AddOption(options, UiText.RoadEditTramTrack, UiIcon.Shuffle, () => ToggleRoadEditV2(RoadEditFlags.TramTrack));
            _roadEditStopSignV2 = AddPair(options, UiText.RoadEditStopSign, UiIcon.Shield, StopSignEndsV2);
            _roadEditYieldV2 = AddPair(options, UiText.RoadEditYield, UiIcon.Warning, YieldEndsV2);
            _roadEditNoCrosswalkV2 = AddPair(options, UiText.RoadEditNoCrosswalk, UiIcon.Close, CrosswalkEndsV2);
            _roadEditOverpassV2 = AddPair(options, UiText.RoadEditPedestrianOverpass, UiIcon.Layers, OverpassEndsV2);

            var kind = HudBox("x-road-edit__segment");
            controls.Add(kind);
            _roadEditKindButtonV2 = AddSegment(kind, UiText.RoadEditKindButton, CycleRoadEditKindV2);

            _roadEditTurnGroupV2 = HudBox("x-road-edit__group");
            controls.Add(_roadEditTurnGroupV2);
            _roadEditTurnGroupV2.Add(HudText(UiText.RoadEditGroupTurns, XUi.Caption, "x-road-edit__group-label"));
            var turnRow = HudBox("x-road-edit__segment");
            turnRow.AddToClassList("x-road-edit__segment--wrap");
            _roadEditTurnGroupV2.Add(turnRow);
            for (int i = 0; i < MaxEditableLanesV2; i++)
            {
                int laneIdx = i;
                _roadEditLaneArrowsV2[i] = AddSegment(turnRow, FormatLaneTurnMaskV2(laneIdx, LaneTurnMask.All), () => CycleRoadEditLaneMaskV2(laneIdx));
            }
            var signalRow = HudBox("x-road-edit__segment");
            _roadEditTurnGroupV2.Add(signalRow);
            _roadEditSignalModeV2 = AddSegment(signalRow, UiText.SignalPhaseModeLabel(SignalPhaseMode.Auto), CycleRoadEditSignalModeV2);
            _roadEditSignalGreenAV2 = AddSegment(signalRow, UiText.SignalGreenLabel("A", 7), CycleRoadEditSignalGreenAV2);
            _roadEditSignalGreenBV2 = AddSegment(signalRow, UiText.SignalGreenLabel("B", 7), CycleRoadEditSignalGreenBV2);

            static Button AddSegment(VisualElement row, string label, Action clicked)
            {
                var button = XUi.Styled(new Button(clicked), "x-road-edit__segment-button");
                var face = HudText(label, XUi.Caption, "x-road-edit__segment-face");
                face.pickingMode = PickingMode.Ignore;
                button.Add(face);
                button.tooltip = label;
                row.Add(button);
                return button;
            }

            static Button AddOption(VisualElement row, string label, string glyph, Action clicked)
            {
                var button = XUi.Styled(new Button(clicked), "x-road-edit__option-button");
                var face = HudBox("x-road-edit__option-face");
                var icon = XUi.Icon(glyph);
                icon.AddToClassList("x-road-edit__option-icon");
                var title = HudText(label, XUi.Caption, "x-road-edit__option-label");
                var detail = HudText("", XUi.Caption, "x-road-edit__option-detail");
                face.pickingMode = icon.pickingMode = title.pickingMode = detail.pickingMode = PickingMode.Ignore;
                face.Add(icon);
                face.Add(title);
                face.Add(detail);
                SetShown(detail, false);
                button.Add(face);
                button.tooltip = label;
                row.Add(button);
                return button;
            }

            Button AddPair(VisualElement row, string label, string glyph, RoadEditFlags ends)
            {
                var first = ends & ~(ends - 1);
                return AddOption(row, label, glyph, () => CycleRoadEditPairV2(first, ends & ~first));
            }
        }

        private static void SetRoadEditSegmentLabelV2(Button button, string text)
        {
            ((Label)button[0]).text = text;
            button.tooltip = text;
        }

        private static void SetRoadEditOptionStateV2(Button button, bool active, string detail = null, string title = null)
        {
            var face = button[0];
            var titleLabel = (Label)face[1];
            if (title != null) titleLabel.text = title;
            var detailLabel = (Label)face[2];
            detailLabel.text = detail ?? string.Empty;
            SetShown(detailLabel, !string.IsNullOrEmpty(detail));
            button.tooltip = detail == null ? titleLabel.text : UiText.RoadEditPairValue(titleLabel.text, detail);
            button.EnableInClassList("x-button--active", active);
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

        private int RoadEditLaneChoiceCountV2() => _editKindV2 switch
        {
            RoadKind.Pedestrian or RoadKind.HighwayRamp => 2,
            RoadKind.Highway when !RoadProfile.IsOneWayHighway(_editKindV2, _editLaneFlagsV2) => 2,
            _ => 3
        };

        private int RoadEditLaneCountV2(int choice) => _editKindV2 switch
        {
            RoadKind.Pedestrian => 2,
            RoadKind.Highway when RoadProfile.IsOneWayHighway(_editKindV2, _editLaneFlagsV2) => choice + 2,
            RoadKind.Highway => (choice + 2) * 2,
            RoadKind.OneWay or RoadKind.HighwayRamp => choice + 1,
            _ => (choice + 1) * 2
        };

        private bool IsRoadEditLaneChoiceSelectedV2(int choice) => _editKindV2 == RoadKind.Pedestrian
            ? RoadProfile.IsWidePedestrian(_editKindV2, _editLaneFlagsV2) == (choice == 1)
            : RoadProfile.LaneCountOf(_editKindV2, _editLaneFlagsV2) == RoadEditLaneCountV2(choice);

        private void SetRoadEditLaneChoiceV2(int choice)
        {
            if ((uint)choice >= (uint)RoadEditLaneChoiceCountV2() || IsRoadEditLaneChoiceSelectedV2(choice)) return;
            int laneCount = RoadEditLaneCountV2(choice);
            if (RoadProfile.IsOneWayHighway(_editKindV2, _editLaneFlagsV2))
                _editLaneFlagsV2 = RoadProfile.EncodeOneWayHighwayFlags(laneCount, _editLaneFlagsV2);
            else
            {
                bool trees = _editKindV2 != RoadKind.Highway && RoadProfile.HasTrees(_editKindV2, _editLaneFlagsV2);
                bool widePedestrian = _editKindV2 == RoadKind.Pedestrian && choice == 1;
                _editLaneFlagsV2 = RoadProfile.EncodeLaneFlags(_editLaneFlagsV2, laneCount, trees, widePedestrian);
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

            SetShown(_roadEditScopeGroupV2, true);
            SetRoadEditSegmentLabelV2(_roadEditKindButtonV2, UiText.RoadEditKindValue(UiText.RoadKind(_editKindV2)));
            _roadEditKindButtonV2.SetEnabled(Array.IndexOf(EditKindsV2, edge.Kind) >= 0);
            _roadEditKindButtonV2.EnableInClassList("x-button--active", _editKindV2 != edge.Kind);

            int laneChoices = RoadEditLaneChoiceCountV2();
            for (int i = 0; i < _roadEditLaneChoicesV2.Length; i++)
            {
                var button = _roadEditLaneChoicesV2[i];
                SetShown(button, i < laneChoices);
                if (i >= laneChoices) continue;
                SetRoadEditSegmentLabelV2(button, _editKindV2 == RoadKind.Pedestrian
                    ? UiText.RoadPedSizeButton(i == 1) : UiText.RoadLanesButton(RoadEditLaneCountV2(i)));
                button.EnableInClassList("x-button--active", IsRoadEditLaneChoiceSelectedV2(i));
            }

            // A reversed piece of a one-way road would face the traffic around it, so only whole edges flip.
            SetShown(_reverseLaneV2, single && _editKindV2 == RoadKind.OneWay);
            _reverseLaneV2.EnableInClassList("x-button--active", reversed);

            SetShown(_roadEditTreesButtonV2, _editKindV2 != RoadKind.Highway && _editKindV2 != RoadKind.HighwayRamp && _editKindV2 != RoadKind.Pedestrian);
            SetRoadEditOptionStateV2(_roadEditTreesButtonV2, hasTrees);

            SetShown(_roadEditMedianButtonV2, hasMedian);
            SetRoadEditOptionStateV2(_roadEditMedianButtonV2, openMedian);

            SetShown(_roadEditNoParkingV2, supportsParking);
            SetRoadEditOptionStateV2(_roadEditNoParkingV2, supportsParking && !noParking);
            _roadEditBusLaneV2.EnableInClassList("x-button--active", busLane);
            bool supportsBikeLane = RoadProfile.SupportsBikeLane(_editKindV2);
            SetShown(_roadEditBikeLaneV2, supportsBikeLane);
            _roadEditBikeLaneV2.EnableInClassList("x-button--active", supportsBikeLane && (_editFlagsV2 & RoadEditFlags.BikeLane) != 0);
            bool supportsTram = RoadProfile.SupportsTramTrack(_editKindV2);
            SetShown(_roadEditTramTrackV2, supportsTram);
            _roadEditTramTrackV2.EnableInClassList("x-button--active", supportsTram && (_editFlagsV2 & RoadEditFlags.TramTrack) != 0);
            SetRoadEditOptionStateV2(_roadEditBusBayV2, busBay, busBay ? FlagPairStateV2(_editFlagsV2,
                RoadEditFlags.BusBayRight, RoadEditFlags.BusBayLeft, UiText.RoadEditSideBoth, UiText.RoadEditSideRight, UiText.RoadEditSideLeft) : null);
            SetRoadEditOptionStateV2(_roadEditSolidV2, solid, title: solid ? UiText.RoadEditSolid : UiText.RoadEditDashed);

            ShowPair(_roadEditStopSignV2, StopSignEndsV2, single);
            ShowPair(_roadEditYieldV2, YieldEndsV2, single);
            ShowPair(_roadEditNoCrosswalkV2, CrosswalkEndsV2, single);
            ShowPair(_roadEditOverpassV2, OverpassEndsV2, single &&
                previewProfile.SidewalkWidth > 0f && _editKindV2 != RoadKind.Pedestrian);
            ShowPair(_roadEditNoLeftV2, NoLeftEndsV2, single);
            ShowPair(_roadEditKeepCornerV2, KeepCornerEndsV2, single);

            int laneBtnCount = _editKindV2 == RoadKind.Pedestrian ? 0 : Math.Min(MaxEditableLanesV2, previewProfile.Lanes.Length);
            bool laneMasksChanged = false;
            for (int i = 0; i < MaxEditableLanesV2; i++)
            {
                bool showLane = i < laneBtnCount;
                SetShown(_roadEditLaneArrowsV2[i], showLane);
                if (!showLane) continue;
                var m = _editLaneMasksV2[i];
                SetRoadEditSegmentLabelV2(_roadEditLaneArrowsV2[i], FormatLaneTurnMaskV2(i, m));
                _roadEditLaneArrowsV2[i].EnableInClassList("x-button--active", m != LaneTurnMask.All);
                if (m != roads.GetLaneTurnMask(edge.Id, i)) laneMasksChanged = true;
            }

            _editSignalNodeV2 = ResolveEditSignalNodeV2(edge);
            bool hasSignalNode = _editSignalNodeV2.IsValid;
            SetShown(_roadEditTurnGroupV2, single && (laneBtnCount > 0 || hasSignalNode));
            SetShown(_roadEditSignalModeV2.parent, hasSignalNode);
            SetShown(_roadEditSignalModeV2, hasSignalNode);
            SetShown(_roadEditSignalGreenAV2, hasSignalNode);
            SetShown(_roadEditSignalGreenBV2, hasSignalNode);
            bool signalChanged = false;
            if (hasSignalNode)
            {
                var origSig = roads.GetJunctionSignalConfig(_editSignalNodeV2);
                SetRoadEditSegmentLabelV2(_roadEditSignalModeV2, UiText.SignalPhaseModeLabel(_editSignalModeV2));
                _roadEditSignalModeV2.EnableInClassList("x-button--active", _editSignalModeV2 != SignalPhaseMode.Auto);
                SetRoadEditSegmentLabelV2(_roadEditSignalGreenAV2, UiText.SignalGreenLabel("A", (int)MathF.Round(_editSignalGreenAV2)));
                _roadEditSignalGreenAV2.EnableInClassList("x-button--active", MathF.Abs(_editSignalGreenAV2 - 7f) > 0.25f);
                SetRoadEditSegmentLabelV2(_roadEditSignalGreenBV2, UiText.SignalGreenLabel("B", (int)MathF.Round(_editSignalGreenBV2)));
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
            _roadEditScopeHintV2.text = scopeText ?? string.Empty;
            SetShown(_roadEditScopeHintV2, scopeText != null);
            if (scopeText != null) quote = scopeText + " · " + quote;
            _roadEditV2.Confirm.text = UiText.RoadEditApply(price);
            bool canConfirm = changed && price <= economy.AvailableFunds;
            if (_roadEditV2.Open) _roadEditV2.UpdateContent(quote, canConfirm);
            else _roadEditV2.Show(quote, canConfirm);

            void ShowPair(Button button, RoadEditFlags ends, bool supported)
            {
                SetShown(button, supported);
                if (!supported) return;
                var start = ends & ~(ends - 1);
                bool active = (_editFlagsV2 & ends) != 0;
                var state = active ? FlagPairStateV2(_editFlagsV2, start, ends & ~start,
                    UiText.RoadEditEndsBoth, UiText.RoadEditEndA, UiText.RoadEditEndB) : null;
                SetRoadEditOptionStateV2(button, active, state);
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
            if (_roadEditScopeGroupV2 != null) SetShown(_roadEditScopeGroupV2, false);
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
            if (!_infoOpen || _roadEditScopeV2 != RoadEditScopeV2.Span || _roadEditV2?.Open != true ||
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
