using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private readonly List<int> _metroDraft = new List<int>();
        private GameObject _metroPanel;
        private Text _metroTitle, _metroDetails, _metroDeleteLabel;
        private Button _metroBuild, _metroClear, _metroPrevious, _metroNext, _metroDelete;
        private Button _metroToRail;
        private MetroOverlayLayer _metroOverlay;
        private MetroPath _metroPreview;
        private int _metroSelection, _metroDeleteConfirmation, _metroDraftRoads = -1, _metroDraftVersion = -1;

        private void SetupMetroPanel()
        {
            _metroPanel = CreatePanel(_safeAreaRoot, "MetroRoutes", Vector2.one, Vector2.one,
                new Vector2(-336, -360), new Vector2(-14, -112), UiTheme.Panel);
            Transform panel = _metroPanel.transform;
            _metroTitle = BuildLabel(panel, UiText.MetroRoutes, UiTheme.BodySize, Vector2.zero, Vector2.one,
                new Vector2(12, 204), new Vector2(-59, -9), TextAnchor.MiddleLeft);
            _metroDetails = BuildLabel(panel, "", UiTheme.SmallSize, Vector2.zero, Vector2.one,
                new Vector2(12, 104), new Vector2(-12, -50), TextAnchor.UpperLeft);
            _metroBuild = AddButton(UiText.BusConfirmRoute, 12, 153, 56, ConfirmMetroDraft);
            _metroClear = AddButton(UiText.BusClearDraft, 163, 310, 56, ResetMetroDraft);
            _metroToRail = AddButton(UiText.RailTransit, 163, 310, 56, () => ShowRailOverview(true));
            _metroPrevious = AddButton("‹", 12, 56, 8, () => MoveMetroSelection(-1));
            _metroNext = AddButton("›", 64, 108, 8, () => MoveMetroSelection(1));
            _metroDelete = AddButton(UiText.BusDeleteRoute, 120, 310, 8, RemoveSelectedMetro);
            _metroDeleteLabel = _metroDelete.GetComponentInChildren<Text>();
            AddButton("×", 266, 310, 198, CloseMetroPanel);
            _metroPanel.SetActive(false);

            Button AddButton(string label, float left, float right, float bottom, UnityAction onClick)
            {
                var button = BuildButton(panel, label, Vector2.zero, Vector2.zero,
                    new Vector2(left, bottom), new Vector2(right, bottom + UiTheme.MinTouch));
                BuildLabel(button.transform, label, UiTheme.TinySize + 1, Vector2.zero, Vector2.one,
                    new Vector2(3, 0), new Vector2(-3, 0));
                button.onClick.AddListener(onClick);
                return button;
            }
        }

        private void PickMetroStation(Vector2Int point)
        {
            int station = CitySimulation.CellIndex(point.x, point.y);
            if (!_city.HasMetroAccess(station) || _metroDraft.Contains(station) ||
                _metroDraft.Count >= CitySimulation.MaxMetroStationsPerRoute)
            {
                ShowToast(UiText.MetroInvalidStation, UiTheme.Warning, UiIcon.Info);
                return;
            }
            _metroDraft.Add(station);
            _metroDeleteConfirmation = 0;
            UpdateMetroPreview();
            RefreshMetroPanel();
        }

        private void UpdateMetroPreview()
        {
            _metroDraftRoads = _city.Roads.Version;
            _metroDraftVersion = _city.MetroRouteVersion;
            _city.TryPlanMetroPath(_metroDraft, out _metroPreview);
        }

        private void ClearMetroDraft()
        {
            _metroDraft.Clear();
            _metroPreview = null;
            _metroDeleteConfirmation = 0;
        }

        private void ResetMetroDraft()
        {
            ClearMetroDraft();
            RefreshMetroPanel();
        }

        private void ConfirmMetroDraft()
        {
            if (!_city.TryCreateMetroRoute(_metroDraft)) return;
            _metroSelection = _city.MetroRoutes.Count - 1;
            _cityDirty = true;
            _audio?.PlayBuild();
            ResetMetroDraft();
            RefreshHUD();
        }

        private void MoveMetroSelection(int offset)
        {
            _metroSelection += offset;
            _metroDeleteConfirmation = 0;
            RefreshMetroPanel();
        }

        private void RemoveSelectedMetro()
        {
            var routes = _city.MetroRoutes;
            if (_metroSelection < 0 || _metroSelection >= routes.Count) return;
            int id = routes[_metroSelection].Id;
            if (id != _metroDeleteConfirmation) _metroDeleteConfirmation = id;
            else if (_city.TryRemoveMetroRoute(id))
            {
                _metroDeleteConfirmation = 0;
                _cityDirty = true;
                RefreshHUD();
                return;
            }
            RefreshMetroPanel();
        }

        private void CloseMetroPanel()
        {
            if (_activeTool == BuildTool.MetroRoute) SelectTool(BuildTool.Pan);
            if (_overlays.Mode == CityOverlayMode.PublicTransit) SetBuildBarOverlay(CityOverlayMode.None);
        }

        private void RefreshMetroPanel()
        {
            if (_metroPanel == null) return;
            bool editing = _activeTool == BuildTool.MetroRoute;
            bool all = _overlays.Mode == CityOverlayMode.PublicTransit && !_railOverview && !IsRailRouteTool;
            bool visible = (editing || all) && !BudgetOpen;
            if (_metroPanel.activeSelf != visible) _metroPanel.SetActive(visible);
            if (!visible)
            {
                _metroOverlay?.Hide();
                return;
            }

            var routes = _city.MetroRoutes;
            bool drafting = editing && _metroDraft.Count > 0;
            if (drafting && (_metroDraftRoads != _city.Roads.Version ||
                _metroDraftVersion != _city.MetroRouteVersion)) UpdateMetroPreview();
            _metroSelection = Mathf.Clamp(_metroSelection, 0, Mathf.Max(0, routes.Count - 1));
            var selected = routes.Count == 0 || drafting ? null : routes[_metroSelection];
            int busiest = BusiestMetroStation(routes);
            _metroTitle.text = editing ? UiText.MetroRoutes : UiText.PublicTransit;
            _metroBuild.gameObject.SetActive(editing);
            _metroClear.gameObject.SetActive(editing);
            _metroToRail.gameObject.SetActive(all && !editing);
            _metroDelete.gameObject.SetActive(editing);
            int cost = (_metroPreview?.Length ?? 0) * CitySimulation.MetroTunnelCost;
            _metroBuild.interactable = drafting && _metroPreview != null && _city.CanAddMetroRoute && _city.Money >= cost;
            _metroClear.interactable = drafting;
            _metroPrevious.interactable = !drafting && _metroSelection > 0;
            _metroNext.interactable = !drafting && _metroSelection + 1 < routes.Count;
            _metroDelete.interactable = selected != null && !_city.IsBankrupt;
            _metroDeleteLabel.text = selected != null && selected.Id == _metroDeleteConfirmation
                ? UiText.BusConfirmDelete : UiText.BusDeleteRoute;
            _metroDetails.text = drafting ? DescribeMetroDraft(cost) : DescribeMetroRoute(selected, routes.Count, busiest);

            if (_metroOverlay == null) _metroOverlay = new MetroOverlayLayer(_city, CellSize, transform, _vertexColorMat.shader);
            _metroOverlay.Show(all, selected, drafting ? _metroPreview : null, drafting ? _metroDraft : null, busiest);
        }

        private int BusiestMetroStation(IReadOnlyList<MetroRoute> routes)
        {
            int busiest = -1, most = 0;
            foreach (var route in routes)
            {
                if (!route.Active) continue;
                foreach (int station in route.Stations)
                {
                    int count = _city.MetroStationUsage(station);
                    if (count < most || count == 0 || count == most && station >= busiest) continue;
                    busiest = station;
                    most = count;
                }
            }
            return busiest;
        }

        private string DescribeMetroDraft(int cost)
        {
            string detail = UiText.MetroStationCount(_metroDraft.Count);
            if (_metroDraft.Count < 2) return detail + "\n" + UiText.MetroRouteHint;
            if (_metroPreview == null) return detail + "\n" + UiText.MetroInvalidPath;
            detail += "\n" + UiText.MetroTunnelQuote(_metroPreview.Length, cost);
            if (!_city.CanAddMetroRoute) return detail + "\n" + UiText.MetroRouteUnavailable;
            return _city.Money < cost ? detail + "\n" + UiText.MetroCannotAfford : detail;
        }

        private string DescribeMetroRoute(MetroRoute route, int routeCount, int busiest)
        {
            if (route == null) return UiText.MetroNoRoutes + "\n" + UiText.MetroRouteHint;
            int riders = route.Active ? _city.MetroRiders(route.Id) : 0;
            string name = $"{UiText.BusRouteName(route.Id)} · {_metroSelection + 1}/{routeCount} · " +
                (route.Active ? UiText.BusRouteActive : UiText.BusRouteInterrupted);
            string text = name + "\n" + UiText.BusRoutePassengers(riders, CitySimulation.MetroCapacity) +
                "\n" + UiText.BusRouteBudget(riders * CitySimulation.MetroFare, CitySimulation.MetroOperations(route));
            return text + "\n" + (busiest < 0 ? UiText.MetroNoBoardings :
                UiText.MetroBusiest(busiest / GridSize, busiest % GridSize, _city.MetroStationUsage(busiest)));
        }
    }
}
