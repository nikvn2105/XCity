using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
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
        private RoadEditFlags _editFlagsV2;
        private GameObject _roadEditV2;
        private Button _roadEditConfirmV2, _roadEditKindButtonV2;
        private Text _roadEditLabelV2;

        private bool CanUndoV2 => _worldV2?.CanUndo == true;

        private bool UndoWorldV2() => _worldV2.UndoTerrain();

        private void RedoWorldV2()
        {
            CancelWorldGestureV2();
            if (_worldV2.RedoBuild()) _audio?.PlayBuild();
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
                ShowToast(UiText.MapGateProtected, UiTheme.Warning, UiIcon.Info);
                return false;
            }
            return _worldV2.RemoveRoad(edge);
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
            var line = ReviewGuideV2(UiTheme.Warning);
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
                    CancelWorldGestureV2();
                }
                else ReviewSignalNodeV2(id);
            }, UiText.ZoneConfirm);
        }

        private void OpenRoadEditV2(Vec2 point)
        {
            if (!_worldV2.FindRoad(point, out var edge))
            {
                ShowToast(UiText.RoadEditUnsupported, UiTheme.Warning, UiIcon.Info);
                return;
            }
            OpenRoadEditV2(edge);
        }

        private Button _reverseLaneV2;
        private void OpenRoadEditV2(RoadEdge edge)
        {
            _editEdgeV2 = edge.Id;
            _editKindV2 = edge.Kind;
            _editFlagsV2 = edge.EditFlags;
            if (_roadEditV2 == null)
            {
                (_roadEditV2, _roadEditConfirmV2) = CreateUiActionArea(_safeAreaRoot, UiText.UiKitApply, ConfirmRoadEditV2, CloseRoadEditV2);
                var rect = (RectTransform)_roadEditV2.transform;
                var row = BuildRect(rect, "Options", Vector2.zero, Vector2.right,
                    new Vector2(4, UiTheme.MinTouch + 8), new Vector2(-4, 2 * UiTheme.MinTouch + 8));
                var options = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                options.spacing = 4;
                options.childControlWidth = options.childControlHeight = true;
                _reverseLaneV2 = CreateUiSecondaryButton(rect.Find("Actions"), UiText.ReverseLane,
                    () => ToggleRoadEditV2(RoadEditFlags.ReverseOneWay));
                _roadEditKindButtonV2 = CreateUiSecondaryButton(row, UiText.RoadEditKindButton, CycleRoadEditKindV2);
                CreateUiSecondaryButton(row, UiText.RoadEditSolid, () => ToggleRoadEditV2(RoadEditFlags.SolidCenterLine));
                CreateUiSecondaryButton(row, UiText.RoadEditLeft, () =>
                    ToggleRoadEditV2(RoadEditFlags.NoLeftTurnStart | RoadEditFlags.NoLeftTurnEnd));
                CreateUiSecondaryButton(row, UiText.RoadEditBusBay, () => ToggleRoadEditV2(RoadEditFlags.BusBayRight));
                CreateUiSecondaryButton(row, UiText.TrafficLight, () =>
                    ToggleRoadEditV2(RoadEditFlags.ForceTrafficLightStart | RoadEditFlags.ForceTrafficLightEnd));
                rect.offsetMax += new Vector2(64, UiTheme.MinTouch + 34);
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
            int price = economy.QuoteRoadEdit(_editEdgeV2, _editKindV2);
            _reverseLaneV2.gameObject.SetActive(_editKindV2 == RoadKind.OneWay);
            _roadEditKindButtonV2.interactable = Array.IndexOf(EditKindsV2, edge.Kind) >= 0;
            _roadEditConfirmV2.interactable = (_editKindV2 != edge.Kind || _editFlagsV2 != edge.EditFlags) && price <= economy.AvailableFunds;
            _roadEditLabelV2.text = UiText.RoadEditSummaryV2(UiText.RoadKind(_editKindV2),
                (_editFlagsV2 & RoadEditFlags.SolidCenterLine) != 0,
                (_editFlagsV2 & (RoadEditFlags.NoLeftTurnStart | RoadEditFlags.NoLeftTurnEnd)) != 0,
                (_editFlagsV2 & RoadEditFlags.BusBayRight) != 0,
                (_editFlagsV2 & (RoadEditFlags.ForceTrafficLightStart | RoadEditFlags.ForceTrafficLightEnd)) != 0, price) +
                (_editKindV2 == RoadKind.OneWay ? ((_editFlagsV2 & RoadEditFlags.ReverseOneWay) == 0 ? " →" : " ←") : "");
        }

        private void ConfirmRoadEditV2()
        {
            var city = _worldV2.City;
            if (city.Economy.TryEditRoad(_editEdgeV2, _editKindV2, _editFlagsV2, out var undo, out var redo, out var failure))
            {
                _worldV2.RememberChange(undo, redo);
                city.Zones.SyncWithRoadNetwork();
                CloseRoadEditV2();
            }
            else ShowToast(UiText.RoadFailure(failure), UiTheme.Warning, UiIcon.Info);
        }

        private GameObject _railReviewV2;
        private Button _railConfirmV2, _railModeV2;
        private Text _railQuoteV2;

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
                (_railReviewV2, _railConfirmV2) = CreateUiActionArea(_safeAreaRoot,
                    UiText.BuildRail, ConfirmRailV2, CancelWorldGestureV2);
                _railModeV2 = CreateUiSecondaryButton(_railReviewV2.transform.Find("Actions"), UiText.RailModeDouble, () =>
                {
                    _activeTool = _gestureToolV2 = _activeTool == BuildTool.DoubleRail ? BuildTool.Rail : BuildTool.DoubleRail;
                    ShowRailReviewV2();
                });
                var rect = (RectTransform)_railReviewV2.transform;
                rect.offsetMax += Vector2.up * 30f;
                _railQuoteV2 = BuildLabel(rect, "", UiTheme.SmallSize, Vector2.up, Vector2.one,
                    new Vector2(8, -28), new Vector2(-8, -4));
            }
            _railReviewV2.SetActive(true);
            _railReviewV2.transform.SetAsLastSibling();
            UiButtonCaption(_railModeV2).text = _activeTool == BuildTool.DoubleRail ? UiText.RailModeSingle : UiText.RailModeDouble;
            UiButtonCaption(_railConfirmV2).text = title;
            _railConfirmV2.interactable = price >= 0 && price <= _worldV2.City.Economy.AvailableFunds;
            _railQuoteV2.text = price < 0 ? UiText.InvalidRailTrack : UiText.RoadReviewV2(price, length, 0, RoadSnapKind.None);
        }

        private void ConfirmRailV2()
        {
            if (!_startV2.HasValue || !_endV2.HasValue) return;
            if (!_worldV2.TryBuildTrack(_startV2.Value, _endV2.Value, _activeTool == BuildTool.DoubleRail)) return;
            CancelWorldGestureV2();
        }

        private void CloseRoadEditV2()
        {
            _editEdgeV2 = default;
            if (_roadEditV2 != null) _roadEditV2.SetActive(false);
        }
    }
}
