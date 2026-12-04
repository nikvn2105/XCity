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
        private static readonly RoadKind[] EditKindsV2 =
            { RoadKind.Street, RoadKind.OneWay, RoadKind.Avenue, RoadKind.Boulevard, RoadKind.Pedestrian };
        private readonly List<V2.EntityId> _rampScratchV2 = new List<V2.EntityId>();
        private bool _rampAnchorMissingV2;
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

        private V2.EntityId _diamondEdgeV2;
        private float _diamondParameterV2;

        private void ReviewDiamondV2(Vec2 point)
        {
            var city = _worldV2.City;
            var snap = _snapV2.Snap(city.Roads, point);
            _diamondEdgeV2 = snap.TargetEdge;
            _diamondParameterV2 = Mathf.Clamp(snap.EdgeT, .15f, .85f);
            if (!RoadBuilderV2.QuoteDiamondInterchange(city.Roads, city.Terrain, _diamondEdgeV2,
                _diamondParameterV2, out var curves, out var failure))
            {
                ShowToast(UiText.RoadFailure(failure), UiTheme.Warning, UiIcon.Info);
                CancelWorldGestureV2();
                return;
            }
            EnsureDiamondGuides(curves);
            int price = RoadBuilderV2.DiamondInterchangeCost;
            ShowSiteReviewV2(UiText.Price(price, false), price <= city.Economy.AvailableFunds, ConfirmDiamondV2);
        }

        private readonly List<LineRenderer> _diamondGuidesV2 = new List<LineRenderer>();

        private void EnsureDiamondGuides(CubicBezier3D[] curves)
        {
            while (_diamondGuidesV2.Count < curves.Length)
            {
                var guide = new GameObject("V2 interchange preview").AddComponent<LineRenderer>();
                guide.transform.SetParent(transform, false);
                guide.sharedMaterial = _roadMat;
                guide.widthMultiplier = .45f;
                _diamondGuidesV2.Add(guide);
            }
            for (int i = 0; i < curves.Length; i++)
            {
                var guide = _diamondGuidesV2[i];
                guide.positionCount = 2;
                guide.SetPosition(0, RoadRibbonRenderer.Vector(curves[i].P0) + Vector3.up * .25f);
                guide.SetPosition(1, RoadRibbonRenderer.Vector(curves[i].P3) + Vector3.up * .25f);
            }
        }

        private void ConfirmDiamondV2()
        {
            var city = _worldV2.City;
            if (city.Economy.TryPlaceDiamond(_diamondEdgeV2, _diamondParameterV2, RoadKind.Street,
                out var undo, out var redo, out var failure))
            {
                _worldV2.RememberChange(undo, redo);
                city.Zones.SyncWithRoadNetwork();
                CancelWorldGestureV2();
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
            return _worldV2.RemoveRoad(edge);
        }

        private void ReviewTrafficLightV2(Vec2 point)
        {
            var city = _worldV2.City;
            var snap = _snapV2.Snap(city.Roads, point);
            if (!city.Economy.QuoteTrafficLight(snap.TargetNode, out int price) ||
                !city.Roads.TryGetNode(snap.TargetNode, out var node))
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
                else ReviewTrafficLightV2(point);
            }, UiText.ZoneConfirm);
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
                var rect = (RectTransform)_roadEditV2.transform;
                var row = BuildRect(rect, "Options", Vector2.zero, Vector2.right,
                    new Vector2(4, UiTheme.MinTouch + 8), new Vector2(-4, 2 * UiTheme.MinTouch + 8));
                var options = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                options.spacing = 4;
                options.childControlWidth = options.childControlHeight = true;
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
            _roadEditConfirmV2.interactable = (_editKindV2 != edge.Kind || _editFlagsV2 != edge.EditFlags) && price <= economy.AvailableFunds;
            _roadEditLabelV2.text = UiText.RoadEditSummaryV2(UiText.RoadKind(_editKindV2),
                (_editFlagsV2 & RoadEditFlags.SolidCenterLine) != 0,
                (_editFlagsV2 & (RoadEditFlags.NoLeftTurnStart | RoadEditFlags.NoLeftTurnEnd)) != 0,
                (_editFlagsV2 & RoadEditFlags.BusBayRight) != 0,
                (_editFlagsV2 & (RoadEditFlags.ForceTrafficLightStart | RoadEditFlags.ForceTrafficLightEnd)) != 0, price);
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
        private Button _railConfirmV2;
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
                foreach (var guide in _diamondGuidesV2) guide.positionCount = 0;
                return;
            }
            var guides = paired ? _doubleRailGuideV2 : _singleRailGuideV2;
            guides[0] = first;
            if (paired) guides[1] = second;
            EnsureDiamondGuides(guides);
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
                var rect = (RectTransform)_railReviewV2.transform;
                rect.offsetMax += Vector2.up * 30f;
                _railQuoteV2 = BuildLabel(rect, "", UiTheme.SmallSize, Vector2.up, Vector2.one,
                    new Vector2(8, -28), new Vector2(-8, -4));
            }
            _railReviewV2.SetActive(true);
            _railReviewV2.transform.SetAsLastSibling();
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
