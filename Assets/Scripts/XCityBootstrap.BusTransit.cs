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
        private int _busDraftInterruptedLeg;
        private Mesh _busArrowMesh;
        private MeshRenderer _busArrowRenderer;
        private readonly MeshBuilder _busArrows = new MeshBuilder();
        private IReadOnlyList<int> _shownArrowStops;
        private BusPath _shownArrowPath;
        private int _shownArrowCount, _arrowRouteVersion = -1, _arrowTerrainVersion = -1;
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
            if (_busArrowRenderer != null) _busArrowRenderer.enabled = false;
            _shownBusPath = null;
            _shownArrowStops = null;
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
            if (!open)
            {
                if (_busArrowRenderer != null) _busArrowRenderer.enabled = false;
                return;
            }
            var routes = _city.BusRoutes;
            if (_busDraftVersion != _city.BusRouteVersion)
            {
                _busDraftVersion = _city.BusRouteVersion;
                _busDraftClosed = _city.TryPlanBusPath(_busDraft, closed: true, out _busDraftPath, out _busDraftInterruptedLeg);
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
                ? UiText.BusStopCount(_busDraft.Count) + "\n" + (_busDraftInterruptedLeg >= 0
                    ? UiText.BusInterruptedLeg(_busDraftInterruptedLeg, _busDraft.Count) : UiText.BusRouteHint)
                : selected == null ? UiText.BusNoRoutes + "\n" + UiText.BusRouteHint : DescribeBusRoute(selected);
            BusPath path = drafting ? _busDraftPath : selected?.Path;
            bool openLeg = drafting && !_busDraftClosed;
            ShowBusPath(path, openLeg);
            ShowBusStopArrows(drafting ? _busDraft : selected?.Stops, path, openLeg);
        }

        private string DescribeBusRoute(BusRoute route)
        {
            bool active = route.Active;
            int riders = active ? _city.BusRiders(route.Id) : 0;
            string status = active ? UiText.BusRouteActive : route.NeedsDepot ? UiText.BusRouteNeedsDepot : UiText.BusRouteInterrupted;
            string title = $"{UiText.BusRouteName(route.Id)} · {_busSelection + 1}/{_city.BusRoutes.Count}\n" +
                $"{UiText.BusStopCount(route.Stops.Count)} · {status}\n";
            if (!active && route.InterruptedLeg >= 0)
                return title + UiText.BusInterruptedLeg(route.InterruptedLeg, route.Stops.Count);
            return title + UiText.BusRoutePassengers(riders, CitySimulation.BusCapacity) + "\n" +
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
                _busLine = new GameObject("BusRoutePreview").AddComponent<LineRenderer>();
                _busLine.transform.SetParent(transform, false);
                _busLine.useWorldSpace = true;
                _busLine.widthMultiplier = 0.38f;
                _busLine.startColor = _busLine.endColor = UiTheme.MapTeal;
                _busLine.sharedMaterial = BusPreviewMaterial();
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

        private Material BusPreviewMaterial()
        {
            if (_busLineMaterial == null)
            {
                var shader = Resources.Load<Shader>("XCityOverlay");
                if (shader != null) _busLineMaterial = new Material(shader);
            }
            return _busLineMaterial != null ? _busLineMaterial : _vertexColorMat;
        }

        private void ShowBusStopArrows(IReadOnlyList<int> stops, BusPath path, bool openLeg)
        {
            if (stops == null || stops.Count == 0)
            {
                if (_busArrowRenderer != null) _busArrowRenderer.enabled = false;
                _shownArrowStops = null;
                return;
            }
            if (_busArrowMesh == null)
            {
                var arrows = new GameObject("BusStopArrows");
                arrows.transform.SetParent(transform, false);
                _busArrowMesh = new Mesh { name = "BusStopArrows" };
                arrows.AddComponent<MeshFilter>().sharedMesh = _busArrowMesh;
                _busArrowRenderer = arrows.AddComponent<MeshRenderer>();
                _busArrowRenderer.sharedMaterial = BusPreviewMaterial();
                _busArrowRenderer.sortingOrder = 1;
                _busArrowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            _busArrowRenderer.enabled = true;
            if (_shownArrowStops == stops && _shownArrowPath == path && _shownArrowCount == stops.Count &&
                _arrowRouteVersion == _city.BusRouteVersion && _arrowTerrainVersion == _city.TerrainVersion) return;
            _shownArrowStops = stops;
            _shownArrowPath = path;
            _shownArrowCount = stops.Count;
            _arrowRouteVersion = _city.BusRouteVersion;
            _arrowTerrainVersion = _city.TerrainVersion;

            _busArrows.Clear();
            for (int i = 0; i < stops.Count; i++)
            {
                if (!_city.TryGetBusBoarding(stops[i], out int road, out RoadConnections headings)) continue;
                int dir = 0;
                if (path != null)
                {
                    int step = path.StopSteps[i];
                    dir = step == 0 && openLeg ? path.Directions[0] :
                        path.Directions[(step + path.Directions.Length - 1) % path.Directions.Length];
                }
                else
                {
                    if (headings == RoadConnections.All)
                        headings = _city.Roads.GetVehicleExits(road / GridSize, road % GridSize);
                    if (headings == RoadConnections.None) continue;
                    while (((int)headings & (1 << dir)) == 0) dir++;
                }
                Vector3 forward = dir switch { 0 => Vector3.left, 1 => Vector3.right, 2 => Vector3.back, _ => Vector3.forward };
                Vector3 right = new Vector3(forward.z, 0f, -forward.x);
                Vector3 center = RoutePoint(road) + Vector3.up * 0.16f;
                Vector3 tail = center - forward * 0.86f, neck = center + forward * 0.24f;
                Color32 color = UiTheme.Gold;
                _busArrows.AddQuad(tail - right * 0.10f, neck - right * 0.10f,
                    neck + right * 0.10f, tail + right * 0.10f, Vector3.up, color);
                _busArrows.AddTriangle(neck - right * 0.36f, center + forward * 0.83f,
                    neck + right * 0.36f, Vector3.up, color);
            }
            _busArrows.ApplyTo(_busArrowMesh);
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
