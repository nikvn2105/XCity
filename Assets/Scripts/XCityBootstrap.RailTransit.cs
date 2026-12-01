using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private readonly List<int> _railDraft = new List<int>();
        private readonly List<(int X, int Z)> _railStroke = new List<(int, int)>();
        private readonly List<(int X, int Z)> _parallelRailPreview = new List<(int, int)>();
        private readonly List<RailRoute> _visibleRailRoutes = new List<RailRoute>();
        private TrainSystem _trains;
        private MetroOverlayLayer _railOverlay;
        private GameObject _railPanel;
        private Text _railTitle, _railDetails, _railDeleteLabel;
        private Button _railConfirm, _railClear, _railPrevious, _railNext, _railDelete, _railToMetro;
        private RailPath _railPreview;
        private int _railSelection, _railDeleteId, _draftRailVersion = -1, _draftRoadVersion = -1;
        private bool _railOverview;
        private bool IsRailRouteTool => _activeTool is BuildTool.RailPassengerRoute or BuildTool.RailFreightRoute;
        private bool IsFreightTool => _activeTool == BuildTool.RailFreightRoute;
        private bool IsRailBuildTool => _activeTool == BuildTool.Rail;

        private void SetupRailPanel()
        {
            _railPanel = CreatePanel(_safeAreaRoot, "SurfaceRail", Vector2.one, Vector2.one,
                new Vector2(-336, -360), new Vector2(-14, -112), UiTheme.Panel);
            Transform panel = _railPanel.transform;
            _railTitle = BuildLabel(panel, UiText.RailTransit, UiTheme.BodySize, Vector2.zero, Vector2.one,
                new Vector2(12, 204), new Vector2(-59, -9), TextAnchor.MiddleLeft);
            _railDetails = BuildLabel(panel, "", UiTheme.SmallSize, Vector2.zero, Vector2.one,
                new Vector2(12, 104), new Vector2(-12, -50), TextAnchor.UpperLeft);
            _railConfirm = AddButton(UiText.BusConfirmRoute, 12, 153, 56, ConfirmRailRoute);
            _railClear = AddButton(UiText.BusClearDraft, 163, 310, 56, ResetRailDraft);
            _railToMetro = AddButton(UiText.MetroRoutes, 163, 310, 56, () => ShowRailOverview(false));
            _railPrevious = AddButton("‹", 12, 56, 8, () => MoveRailSelection(-1));
            _railNext = AddButton("›", 64, 108, 8, () => MoveRailSelection(1));
            _railDelete = AddButton(UiText.BusDeleteRoute, 120, 310, 8, RemoveRailRoute);
            _railDeleteLabel = _railDelete.GetComponentInChildren<Text>();
            AddButton("×", 266, 310, 198, CloseRailPanel);
            _railPanel.SetActive(false);

            Button AddButton(string label, float left, float right, float bottom, UnityAction action)
            {
                var button = BuildButton(panel, label, Vector2.zero, Vector2.zero,
                    new Vector2(left, bottom), new Vector2(right, bottom + UiTheme.MinTouch));
                BuildLabel(button.transform, label, UiTheme.TinySize + 1, Vector2.zero, Vector2.one,
                    new Vector2(3, 0), new Vector2(-3, 0));
                button.onClick.AddListener(action);
                return button;
            }
        }

        private void RefreshRailStroke()
        {
            HideStreetPreview();
            _railStroke.Clear();
            foreach (var point in _stroke) _railStroke.Add((point.x, point.y));
            bool valid = _city.TryQuoteRail(_railStroke, out _strokeCost);
            _strokeOverBudget = _strokeCost > _city.Money;
            if (!valid) _strokeCost = 0;
            var material = valid && !_strokeOverBudget ? _roadPreviewMat : _invalidPreviewMat;
            foreach (var cell in _stroke)
                ShowStreetPreview(_avenuePreviewCount++, cell, material, PreviewRise(cell));

        }

        private void RefreshRailStationPreview(Vector2Int anchor)
        {
            HideStreetPreview();
            bool fits = _city.TryQuoteThroughRailStation(anchor.x, anchor.y, out var facing);
            _strokeCost = fits ? CitySimulation.RailStationCost : 0;
            _strokeOverBudget = _strokeCost > _city.Money;
            if (!fits)
            {
                ShowStreetPreview(_avenuePreviewCount++, anchor, _invalidPreviewMat, PreviewRise(anchor));
                return;
            }
            for (int i = 0; i < 6; i++)
            {
                var (x, z) = CitySimulation.RailStationTile(anchor.x, anchor.y, facing, i);
                var tile = new Vector2Int(x, z);
                ShowStreetPreview(_avenuePreviewCount++, tile, _strokeOverBudget ? _invalidPreviewMat : _roadPreviewMat,
                    PreviewRise(tile));
            }
        }

        private readonly List<int> _containerYardOwners = new List<int>();
        private Vector2Int? _containerYardDraft;
        private int _containerYardOwnerChoice;
        private GameObject _containerYardChoicePanel;
        private Text _containerYardChoiceLabel;

        private bool UsingContainerYard => _activeTool is BuildTool.RailYard or BuildTool.PortYard;
        private bool UsingPortYard => _activeTool == BuildTool.PortYard;
        private int ContainerYardCost => UsingPortYard ? CitySimulation.PortYardCost : CitySimulation.RailYardCost;

        private void FindContainerYardOwners(Vector2Int anchor)
        {
            if (UsingPortYard) _city.PortYardOwners(anchor.x, anchor.y, _containerYardOwners);
            else _city.RailYardOwners(anchor.x, anchor.y, _containerYardOwners);
        }

        private void PreviewContainerYard(Vector2Int anchor, bool showOwner = false)
        {
            HideStreetPreview();
            FindContainerYardOwners(anchor);
            _strokeCost = _containerYardOwners.Count > 0 ? ContainerYardCost : 0;
            _strokeOverBudget = _strokeCost > _city.Money;
            var material = _containerYardOwners.Count > 0 && !_strokeOverBudget ? _roadPreviewMat : _invalidPreviewMat;
            int size = UsingPortYard ? CitySimulation.PortYardSize : 2;
            for (int dx = 0; dx < size; dx++)
            for (int dz = 0; dz < size; dz++)
            {
                var tile = anchor + new Vector2Int(dx, dz);
                if (CitySimulation.IsInBounds(tile.x, tile.y))
                    ShowStreetPreview(_avenuePreviewCount++, tile, material, PreviewRise(tile));
            }
            if (!showOwner || _containerYardOwners.Count == 0) return;
            _containerYardOwnerChoice %= _containerYardOwners.Count;
            int station = _containerYardOwners[_containerYardOwnerChoice], x = station / GridSize, z = station % GridSize;
            _containerYardChoiceLabel.text = UiText.ContainerYardOwner(UsingPortYard, x, z,
                _containerYardOwnerChoice + 1, _containerYardOwners.Count);
            if (UsingPortYard)
            {
                BuildingLot lot = _city.GetBuildingLot(x, z);
                for (int tx = lot.MinX; tx < lot.MinX + lot.Width; tx++)
                for (int tz = lot.MinZ; tz < lot.MinZ + lot.Depth; tz++)
                {
                    var tile = new Vector2Int(tx, tz);
                    ShowStreetPreview(_avenuePreviewCount++, tile, _roadPreviewMat, PreviewRise(tile));
                }
                return;
            }
            var facing = _city.GetCell(x, z).RailStationFacing;
            for (int i = 0; i < 6; i++)
            {
                var (tx, tz) = CitySimulation.RailStationTile(x, z, facing, i);
                var tile = new Vector2Int(tx, tz);
                ShowStreetPreview(_avenuePreviewCount++, tile, _roadPreviewMat, PreviewRise(tile));
            }
        }

        private void PlaceContainerYard(Vector2Int anchor)
        {
            FindContainerYardOwners(anchor);
            if (_containerYardOwners.Count == 0 || _city.Money < ContainerYardCost)
            {
                ShowToast(_containerYardOwners.Count == 0
                        ? UsingPortYard ? UiText.PortYardHint : UiText.RailYardHint : UiText.MetroCannotAfford,
                    UiTheme.Warning, UiIcon.Info);
                return;
            }
            if (_containerYardOwners.Count == 1)
            {
                FinishContainerYard(anchor, _containerYardOwners[0]);
                return;
            }
            _containerYardDraft = anchor;
            _containerYardOwnerChoice = 0;
            EnsureContainerYardPicker();
            _containerYardChoicePanel.SetActive(true);
            PreviewContainerYard(anchor, showOwner: true);
        }

        private void EnsureContainerYardPicker()
        {
            if (_containerYardChoicePanel != null) return;
            _containerYardChoicePanel = CreatePanel(_safeAreaRoot, "ContainerYardOwner", Vector2.one, Vector2.one,
                new Vector2(-340, -248), new Vector2(-14, -112), UiTheme.Panel);
            Transform panel = _containerYardChoicePanel.transform;
            _containerYardChoiceLabel = BuildLabel(panel, "", UiTheme.SmallSize, Vector2.zero, Vector2.one,
                new Vector2(12, 72), new Vector2(-12, -12));
            Add(UiText.ChangeYardOwner, 12, 116, () =>
            {
                if (!_containerYardDraft.HasValue) return;
                _containerYardOwnerChoice++;
                PreviewContainerYard(_containerYardDraft.Value, showOwner: true);
            });
            Add("Xây bãi", 122, 224, () =>
            {
                if (!_containerYardDraft.HasValue || _containerYardOwners.Count == 0) return;
                FinishContainerYard(_containerYardDraft.Value, _containerYardOwners[_containerYardOwnerChoice % _containerYardOwners.Count]);
                CancelContainerYardChoice();
            });
            Add("Hủy", 230, 313, CancelContainerYardChoice);

            void Add(string label, int left, int right, UnityAction action)
            {
                var button = BuildButton(panel, label, Vector2.zero, Vector2.zero,
                    new Vector2(left, 12), new Vector2(right, 12 + UiTheme.MinTouch));
                BuildLabel(button.transform, label, UiTheme.TinySize + 1, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                button.onClick.AddListener(action);
            }
        }

        private void FinishContainerYard(Vector2Int anchor, int owner)
        {
            bool placed = UsingPortYard ? _city.TryBuildPortYard(anchor.x, anchor.y, owner) :
                _city.TryBuildRailYard(anchor.x, anchor.y, owner);
            if (!placed) return;
            _cityDirty = true;
            _audio?.PlayBuild();
            RefreshHUD();
        }

        private void CancelContainerYardChoice()
        {
            if (!_containerYardDraft.HasValue) return;
            _containerYardDraft = null;
            if (_containerYardChoicePanel != null) _containerYardChoicePanel.SetActive(false);
            HideStreetPreview();
        }

        private bool BuildRailStroke()
        {
            if (_city.TryBuildRail(_railStroke)) return true;
            ShowToast(UiText.RailTrackBlocked, UiTheme.Warning, UiIcon.Info);
            return false;
        }

        private void ShowRailOverview(bool rail)
        {
            _railOverview = rail;
            RefreshHUD();
        }

        private void ClearRailDraft()
        {
            _railDraft.Clear();
            _railPreview = null;
            _railDeleteId = 0;
        }

        private void ResetRailDraft()
        {
            ClearRailDraft();
            RefreshRailPanel();
        }

        private void PickRailStation(Vector2Int point)
        {
            int station = _city.ResolveRailStation(CitySimulation.CellIndex(point.x, point.y));
            if (!_city.RailStationAcceptsRoute(station, IsFreightTool) ||
                _city.RailStationRoad(station) < 0 || _city.RailStationTrack(station) < 0 ||
                _railDraft.Contains(station) || _railDraft.Count >= CitySimulation.MaxRailStations)
            {
                ShowToast(UiText.RailInvalidStation, UiTheme.Warning, UiIcon.Info);
                return;
            }
            _railDraft.Add(station);
            _railDeleteId = 0;
            UpdateRailPreview();
            RefreshRailPanel();
        }

        private void UpdateRailPreview()
        {
            _draftRailVersion = _city.RailRouteVersion;
            _draftRoadVersion = _city.Roads.Version;
            _city.TryPlanRailRoute(_railDraft, out _railPreview);
        }

        private void ConfirmRailRoute()
        {
            if (!_city.TryCreateRailRoute(_railDraft, IsFreightTool)) return;
            _railSelection = CitySimulation.MaxRailRoutes;
            _cityDirty = true;
            _audio?.PlayBuild();
            ClearRailDraft();
            RefreshHUD();
        }

        private void MoveRailSelection(int offset)
        {
            _railSelection += offset;
            _railDeleteId = 0;
            RefreshRailPanel();
        }

        private void RemoveRailRoute()
        {
            if (_railSelection >= _visibleRailRoutes.Count) return;
            int id = _visibleRailRoutes[_railSelection].Id;
            if (_railDeleteId == id && _city.TryRemoveRailRoute(id))
            {
                _railDeleteId = 0;
                _cityDirty = true;
                RefreshHUD();
                return;
            }
            _railDeleteId = id;
            RefreshRailPanel();
        }

        private void CloseRailPanel()
        {
            if (IsRailRouteTool) SelectTool(BuildTool.Pan);
            if (_overlays.Mode == CityOverlayMode.PublicTransit) SetBuildBarOverlay(CityOverlayMode.None);
        }

        private void RefreshRailPanel()
        {
            if (_railPanel == null) return;
            bool editing = IsRailRouteTool;
            bool overview = _overlays.Mode == CityOverlayMode.PublicTransit && _railOverview && _activeTool != BuildTool.MetroRoute;
            bool visible = (editing || overview) && !BudgetOpen;
            if (_railPanel.activeSelf != visible) _railPanel.SetActive(visible);
            if (!visible)
            {
                _railOverlay?.Hide();
                return;
            }
            _visibleRailRoutes.Clear();
            foreach (var route in _city.RailRoutes)
                if (!editing || route.Freight == IsFreightTool) _visibleRailRoutes.Add(route);
            _railSelection = Mathf.Clamp(_railSelection, 0, Mathf.Max(0, _visibleRailRoutes.Count - 1));
            bool drafting = editing && _railDraft.Count > 0;
            if (drafting && (_draftRailVersion != _city.RailRouteVersion || _draftRoadVersion != _city.Roads.Version))
                UpdateRailPreview();
            var selected = drafting || _visibleRailRoutes.Count == 0 ? null : _visibleRailRoutes[_railSelection];
            _railTitle.text = editing ? (IsFreightTool ? UiText.FreightTrain : UiText.PassengerTrain) : UiText.RailTransit;
            _railConfirm.gameObject.SetActive(editing);
            _railClear.gameObject.SetActive(editing);
            _railDelete.gameObject.SetActive(editing);
            _railToMetro.gameObject.SetActive(overview && !editing);
            _railConfirm.interactable = drafting && _railPreview != null && _city.CanAddRailRoute;
            _railClear.interactable = drafting;
            _railDelete.interactable = selected != null && !_city.IsBankrupt;
            _railDeleteLabel.text = selected != null && selected.Id == _railDeleteId
                ? UiText.BusConfirmDelete : UiText.BusDeleteRoute;
            _railPrevious.interactable = !drafting && _railSelection > 0;
            _railNext.interactable = !drafting && _railSelection + 1 < _visibleRailRoutes.Count;
            _railDetails.text = drafting
                ? UiText.MetroStationCount(_railDraft.Count) + "\n" +
                    (_railDraft.Count < 2 ? UiText.RailRouteHint : _railPreview == null ? UiText.RailInvalidRoute : UiText.RailLength(_railPreview.Length)) +
                    (_city.CanAddRailRoute ? "" : "\n" + UiText.MetroRouteUnavailable)
                : DescribeRailRoute(selected);
            _railOverlay ??= new MetroOverlayLayer(_city, CellSize, transform, _vertexColorMat.shader);
            _railOverlay.ShowRail(overview, selected, drafting ? _railPreview : null, drafting ? _railDraft : null);
        }

        private string DescribeRailRoute(RailRoute route)
        {
            if (route == null) return UiText.RailNoRoutes + "\n" + UiText.RailRouteHint;
            string title = $"{UiText.BusRouteName(route.Id)} · {(route.Freight ? UiText.FreightTrain : UiText.PassengerTrain)}";
            if (route.Path == null) return title + "\n" + UiText.RailInterrupted;
            if (!route.Active) return title + "\n" + UiText.RailWaitingForTrain;
            int count = route.Freight ? _city.RailDeliveries(route.Id) : _city.RailRiders(route.Id);
            string use = route.Freight ? UiText.RailCargoCount(count, route.Capacity) :
                UiText.BusRoutePassengers(count, route.Capacity);
            return title + "\n" + UiText.RailLength(route.Path.Length) + "\n" +
                (route.Engine == RailEngine.Legacy ? "" : $"{UiText.RailEngineName(route.Engine)} · {route.Wagons} toa\n") +
                (route.HasSecond ? UiText.RailSecondConsist(route.SecondEngine, route.SecondWagons, route.SecondActive) + "\n" : "") +
                use + "\n" + UiText.BusRouteBudget(route.Freight ? 0 : count * CitySimulation.RailFare, CitySimulation.RailOperations(route));
        }
    }
}
