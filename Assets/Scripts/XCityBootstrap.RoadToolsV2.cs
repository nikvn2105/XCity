using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using XCity.V2;

namespace XCity
{
    // V2 road tools: highway ramps, diamond interchanges, sidewalks, per-edge road edits and road undo.
    public partial class XCityBootstrap
    {
        private const int RoadUndoDepthV2 = 32;
        private static readonly RoadKind[] EditKindsV2 =
            { RoadKind.Street, RoadKind.OneWay, RoadKind.Avenue, RoadKind.Boulevard, RoadKind.Pedestrian };
        private readonly List<Func<bool>> _roadUndoV2 = new List<Func<bool>>();
        private readonly List<V2.EntityId> _rampScratchV2 = new List<V2.EntityId>();
        private bool _rampAnchorMissingV2;
        private V2.EntityId _editEdgeV2;
        private RoadKind _editKindV2;
        private RoadEditFlags _editFlagsV2;
        private GameObject _roadEditV2;
        private Button _roadEditConfirmV2, _roadEditKindButtonV2;
        private Text _roadEditLabelV2;

        private bool CanUndoV2 => _worldV2 != null && (_worldV2.CanUndoTerrain || _roadUndoV2.Count > 0);

        private bool UndoWorldV2()
        {
            while (_roadUndoV2.Count > 0)
            {
                var undo = _roadUndoV2[_roadUndoV2.Count - 1];
                _roadUndoV2.RemoveAt(_roadUndoV2.Count - 1);
                if (!undo()) continue;
                _worldV2.City.Zones.SyncWithRoadNetwork();
                return true;
            }
            return _worldV2.UndoTerrain();
        }

        private void PushRoadUndoV2(Func<bool> undo)
        {
            if (undo == null) return;
            if (_roadUndoV2.Count >= RoadUndoDepthV2) _roadUndoV2.RemoveAt(0);
            _roadUndoV2.Add(undo);
        }

        private RoadKind ToolRoadKindV2(RoadKind fallback) => _activeTool switch
        {
            BuildTool.UnifiedRamp => RoadKind.HighwayRamp,
            BuildTool.Sidewalk => RoadKind.Pedestrian,
            _ => fallback
        };

        private void CheckRampAnchorV2(RoadSnapResult end)
        {
            _rampAnchorMissingV2 = false;
            if (_activeTool != BuildTool.UnifiedRamp || _roadPlanV2?.IsValid != true) return;
            var roads = _worldV2.City.Roads;
            _rampAnchorMissingV2 =
                !RoadBuilderV2.TouchesHighway(roads, _startSnapV2.TargetNode, _startSnapV2.TargetEdge, _rampScratchV2) &&
                !RoadBuilderV2.TouchesHighway(roads, end.TargetNode, end.TargetEdge, _rampScratchV2);
        }

        private void PlaceDiamondV2(Vec2 point)
        {
            var city = _worldV2.City;
            var snap = _snapV2.Snap(city.Roads, point);
            if (!city.Roads.TryGetEdge(snap.TargetEdge, out var edge) || edge.Kind != RoadKind.Highway)
            {
                ShowToast(UiText.DiamondNeedsHighway, UiTheme.Warning, UiIcon.Info);
                return;
            }
            float t = Mathf.Clamp(snap.EdgeT, .15f, .85f);
            if (city.Economy.TryPlaceDiamond(edge.Id, t, RoadKind.Street, out var undo, out var failure))
            {
                PushRoadUndoV2(undo);
                city.Zones.SyncWithRoadNetwork();
                ShowToast(UiText.DiamondBuilt, UiTheme.Positive, UiIcon.Info);
            }
            else ShowToast(UiText.RoadFailure(failure), UiTheme.Warning, UiIcon.Info);
        }

        private bool TryBulldozeRoadV2(V2.EntityId edge)
        {
            var city = _worldV2.City;
            if (RoadBuilderV2.IsMapGateEdge(city.Roads, edge))
            {
                ShowToast(UiText.MapGateProtected, UiTheme.Warning, UiIcon.Info);
                return false;
            }
            city.Roads.RemoveEdge(edge);
            city.Zones.SyncWithRoadNetwork();
            return true;
        }

        private void OpenRoadEditV2(Vec2 point)
        {
            if (!_worldV2.FindRoad(point, out var edge))
            {
                ShowToast(UiText.RoadEditUnsupported, UiTheme.Warning, UiIcon.Info);
                return;
            }
            _editEdgeV2 = edge.Id;
            _editKindV2 = edge.Kind;
            _editFlagsV2 = edge.EditFlags;
            if (_roadEditV2 == null)
            {
                (_roadEditV2, _roadEditConfirmV2) = CreateUiActionArea(_safeAreaRoot, UiText.UiKitApply, ConfirmRoadEditV2, CloseRoadEditV2);
                var row = _roadEditV2.transform.Find("Actions");
                _roadEditKindButtonV2 = CreateUiSecondaryButton(row, UiText.RoadEditKindButton, CycleRoadEditKindV2);
                CreateUiSecondaryButton(row, UiText.RoadEditSolid, () => ToggleRoadEditV2(RoadEditFlags.SolidCenterLine));
                CreateUiSecondaryButton(row, UiText.RoadEditLeft, () =>
                    ToggleRoadEditV2(RoadEditFlags.NoLeftTurnStart | RoadEditFlags.NoLeftTurnEnd));
                CreateUiSecondaryButton(row, UiText.RoadEditBusBay, () => ToggleRoadEditV2(RoadEditFlags.BusBayRight));
                CreateUiSecondaryButton(row, UiText.TrafficLight, () =>
                    ToggleRoadEditV2(RoadEditFlags.ForceTrafficLightStart | RoadEditFlags.ForceTrafficLightEnd));
                var rect = (RectTransform)_roadEditV2.transform;
                rect.offsetMax += Vector2.up * 30f;
                _roadEditLabelV2 = BuildLabel(rect, "", UiTheme.SmallSize, Vector2.up, Vector2.one, new Vector2(8, -28), new Vector2(-8, -4));
            }
            _roadEditV2.SetActive(true);
            _roadEditV2.transform.SetAsLastSibling();
            RefreshRoadEditV2();
        }

        private void CycleRoadEditKindV2()
        {
            int index = Array.IndexOf(EditKindsV2, _editKindV2);
            if (index < 0) return;
            _editKindV2 = EditKindsV2[(index + 1) % EditKindsV2.Length];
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
            int price = economy.QuoteRoadEdit(_editEdgeV2, _editKindV2);
            _roadEditKindButtonV2.interactable = Array.IndexOf(EditKindsV2, edge.Kind) >= 0;
            _roadEditConfirmV2.interactable = (_editKindV2 != edge.Kind || _editFlagsV2 != edge.EditFlags) && price <= economy.Money;
            _roadEditLabelV2.text = UiText.RoadEditSummaryV2(UiText.RoadKind(_editKindV2),
                (_editFlagsV2 & RoadEditFlags.SolidCenterLine) != 0,
                (_editFlagsV2 & (RoadEditFlags.NoLeftTurnStart | RoadEditFlags.NoLeftTurnEnd)) != 0,
                (_editFlagsV2 & RoadEditFlags.BusBayRight) != 0,
                (_editFlagsV2 & (RoadEditFlags.ForceTrafficLightStart | RoadEditFlags.ForceTrafficLightEnd)) != 0, price);
        }

        private void ConfirmRoadEditV2()
        {
            var city = _worldV2.City;
            if (city.Economy.TryEditRoad(_editEdgeV2, _editKindV2, _editFlagsV2, out var undo, out var failure))
            {
                PushRoadUndoV2(undo);
                city.Zones.SyncWithRoadNetwork();
                CloseRoadEditV2();
            }
            else ShowToast(UiText.RoadFailure(failure), UiTheme.Warning, UiIcon.Info);
        }

        private void CloseRoadEditV2()
        {
            _editEdgeV2 = default;
            if (_roadEditV2 != null) _roadEditV2.SetActive(false);
        }
    }
}
