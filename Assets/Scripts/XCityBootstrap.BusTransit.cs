using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private readonly List<int> _busDraft = new List<int>();
        private GameObject _busPanel;
        private Text _busPanelText;
        private Text _deleteBusLabel;
        private Button _confirmBus, _cancelBus, _previousBus, _nextBus, _deleteBus;
        private int _busSelection, _busDeleteConfirmation;
        private BusPath _busDraftPath;
        private bool _busDraftClosed;
        private int _busDraftVersion = -1;
        private BusPath _shownBusPath;
        private int _busTerrainVersion = -1;
        private LineRenderer _busLine;
        private Material _busLineMaterial;

        private void SetupBusPanel()
        {
            var anchor = new Vector2(1, 1);
            _busPanel = CreatePanel(_safeAreaRoot, "BusRoutes", anchor, anchor,
                new Vector2(-304, -330), new Vector2(-14, -112), UiTheme.Panel);
            Transform panel = _busPanel.transform;
            BuildLabel(panel, UiText.BusRoutes, UiTheme.BodySize, Vector2.zero, Vector2.one,
                new Vector2(12, 175), new Vector2(-59, -9), TextAnchor.MiddleLeft);
            _busPanelText = BuildLabel(panel, "", UiTheme.BodySize, Vector2.zero, Vector2.one,
                new Vector2(12, 99), new Vector2(-12, -49), TextAnchor.MiddleLeft);
            _confirmBus = AddButton(UiText.BusConfirmRoute, 12, 139, 54, ConfirmBusDraft);
            _cancelBus = AddButton(UiText.BusClearDraft, 146, 278, 54, ResetBusDraft);
            _previousBus = AddButton("‹", 12, 56, 8, () => SelectBusRoute(-1));
            _nextBus = AddButton("›", 64, 108, 8, () => SelectBusRoute(1));
            _deleteBus = AddButton(UiText.BusDeleteRoute, 120, 278, 8, ConfirmRemoveBusRoute);
            _deleteBusLabel = _deleteBus.GetComponentInChildren<Text>();
            AddButton("×", 235, 278, 175, () => SelectTool(BuildTool.Pan));
            _busPanel.SetActive(false);

            Button AddButton(string label, float left, float right, float bottom, UnityEngine.Events.UnityAction onClick)
            {
                Button button = BuildButton(panel, label, Vector2.zero, Vector2.zero,
                    new Vector2(left, bottom), new Vector2(right, bottom + UiTheme.MinTouch));
                BuildLabel(button.transform, label, UiTheme.TinySize + 1, Vector2.zero, Vector2.one,
                    new Vector2(3, 0), new Vector2(-3, 0));
                button.onClick.AddListener(onClick);
                return button;
            }
        }

        private void PickBusStop(Vector2Int cell)
        {
            int index = CitySimulation.CellIndex(cell.x, cell.y);
            if (!_city.IsBusStop(index) || _busDraft.Contains(index) || _busDraft.Count >= CitySimulation.MaxBusStopsPerRoute)
            {
                ShowToast(UiText.BusInvalidStop, UiTheme.Warning, UiIcon.Info);
                return;
            }
            _busDraft.Add(index);
            _busDraftVersion = -1;
            RefreshBusPanel();
            if (_busDraft.Count > 1 && _busDraftPath == null)
            {
                _busDraft.RemoveAt(_busDraft.Count - 1);
                _busDraftVersion = -1;
                ShowToast(UiText.BusInvalidStop, UiTheme.Warning, UiIcon.Info);
                RefreshBusPanel();
            }
        }

        private void ConfirmBusDraft()
        {
            if (!_city.TryCreateBusRoute(_busDraft)) return;
            _busSelection = _city.BusRoutes.Count - 1;
            _cityDirty = true;
            _audio?.PlayBuild();
            ResetBusDraft();
        }

        private void ResetBusDraft()
        {
            ClearBusDraft();
            RefreshBusPanel();
        }

        private void ClearBusDraft()
        {
            _busDraft.Clear();
            _busDraftPath = null;
            _busDraftClosed = false;
            _busDraftVersion = -1;
            _busDeleteConfirmation = 0;
            if (_busLine != null) _busLine.enabled = false;
            _shownBusPath = null;
        }

        private void SelectBusRoute(int offset)
        {
            _busSelection = Mathf.Clamp(_busSelection + offset, 0, _city.BusRoutes.Count - 1);
            ResetBusDraft();
        }

        private void ConfirmRemoveBusRoute()
        {
            var routes = _city.BusRoutes;
            if (_busSelection < 0 || _busSelection >= routes.Count) return;
            int id = routes[_busSelection].Id;
            if (_busDeleteConfirmation != id) _busDeleteConfirmation = id;
            else if (_city.TryRemoveBusRoute(id))
            {
                _cityDirty = true;
                ResetBusDraft();
            }
            RefreshBusPanel();
        }

        private void RefreshBusPanel()
        {
            if (_busPanel == null) return;
            bool open = _activeTool == BuildTool.BusRoute;
            if (_busPanel.activeSelf != open) _busPanel.SetActive(open);
            if (!open) return;
            var routes = _city.BusRoutes;
            if (_busDraftVersion != _city.BusRouteVersion)
            {
                _busDraftVersion = _city.BusRouteVersion;
                _busDraftClosed = _city.TryPlanBusPath(_busDraft, closed: true, out _busDraftPath);
                if (!_busDraftClosed) _city.TryPlanBusPath(_busDraft, closed: false, out _busDraftPath);
            }

            _busSelection = Mathf.Clamp(_busSelection, 0, Mathf.Max(0, routes.Count - 1));
            var selected = routes.Count == 0 ? null : routes[_busSelection];
            bool drafting = _busDraft.Count != 0;
            _confirmBus.interactable = _busDraftClosed && _city.CanAddBusRoute;
            _cancelBus.interactable = drafting;
            _previousBus.interactable = !drafting && _busSelection > 0;
            _nextBus.interactable = !drafting && _busSelection + 1 < routes.Count;
            _deleteBus.interactable = !drafting && selected != null;
            _deleteBusLabel.text = _busDeleteConfirmation == 0 ? UiText.BusDeleteRoute : UiText.BusConfirmDelete;
            _busPanelText.text = drafting
                ? UiText.BusStopCount(_busDraft.Count) + "\n" + (_busDraft.Count > 1 && !_busDraftClosed ? UiText.BusRouteNeedsLoop : UiText.BusRouteHint)
                : selected == null ? UiText.BusNoRoutes + "\n" + UiText.BusRouteHint : DescribeBusRoute(selected);
            ShowBusPath(drafting ? _busDraftPath : selected?.Path, drafting && !_busDraftClosed);
        }

        private string DescribeBusRoute(BusRoute route)
        {
            bool active = route.Path != null;
            int riders = active ? _city.BusRiders(route.Id) : 0;
            return $"{UiText.BusRouteName(route.Id)} · {_busSelection + 1}/{_city.BusRoutes.Count}\n" +
                $"{UiText.BusStopCount(route.Stops.Count)} · {(active ? UiText.BusRouteActive : UiText.BusRouteInterrupted)}\n" +
                UiText.BusRoutePassengers(riders, CitySimulation.BusCapacity) + "\n" +
                UiText.BusRouteBudget(riders * CitySimulation.BusFare, active ? CitySimulation.BusUpkeep : 0);
        }

        private void ShowBusPath(BusPath path, bool openLeg)
        {
            if (path == null)
            {
                if (_busLine != null) _busLine.enabled = false;
                _shownBusPath = null;
                return;
            }
            if (_busLine == null)
            {
                var shader = Resources.Load<Shader>("XCityOverlay");
                _busLine = new GameObject("BusRoutePreview").AddComponent<LineRenderer>();
                _busLine.transform.SetParent(transform, false);
                _busLine.useWorldSpace = true;
                _busLine.widthMultiplier = 0.38f;
                _busLine.startColor = _busLine.endColor = UiTheme.MapTeal;
                if (shader != null) _busLineMaterial = new Material(shader);
                _busLine.sharedMaterial = _busLineMaterial != null ? _busLineMaterial : _vertexColorMat;
            }
            _busLine.enabled = true;
            if (_shownBusPath == path && _busTerrainVersion == _city.TerrainVersion) return;
            _shownBusPath = path;
            _busTerrainVersion = _city.TerrainVersion;
            _busLine.loop = !openLeg;
            _busLine.positionCount = path.Roads.Length + (openLeg ? 1 : 0);
            for (int i = 0; i < path.Roads.Length; i++) _busLine.SetPosition(i, RoutePoint(path.Roads[i]));
            if (openLeg)
            {
                int last = path.Roads.Length - 1;
                int next = path.Directions[last] switch { 0 => -GridSize, 1 => GridSize, 2 => -1, _ => 1 };
                _busLine.SetPosition(last + 1, RoutePoint(path.Roads[last] + next));
            }
        }

        private Vector3 RoutePoint(int index)
        {
            int x = index / GridSize, z = index % GridSize;
            var cell = new Vector2Int(x, z);
            var point = new Vector3((x + 0.5f) * CellSize, 0.24f, (z + 0.5f) * CellSize);
            var tangent = Vector3.forward;
            CityChunkRenderer.ApplyRoadGrade(_city, cell, CellSize, ref point, ref tangent);
            return point;
        }
    }
}
