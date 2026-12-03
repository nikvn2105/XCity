using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private GameObject _ferryPanel;
        private Button _ferryConfirm, _ferryClear, _ferryPrevious, _ferryNext, _ferryDelete;
        private Text _ferryDetails, _ferryDeleteText;
        private LineRenderer _ferryLine;
        private int _ferryA = -1, _ferryB = -1, _ferrySelection;
        private int[] _ferryPreview, _drawnFerryPath;
        private int _draftFerryVersion = -1;
        private FerryRoute _ferryDeleteCandidate;

        private bool IsFerryRouteTool => _activeTool == BuildTool.FerryRoute;

        private void SetupFerryPanel()
        {
            _ferryPanel = CreateUiRoutePanel("FerryRoutes", UiText.FerryRoute, 240f, () => SelectTool(BuildTool.Pan),
                BuildTool.FerryRoute, out _, out _ferryDetails);
            Transform root = _ferryPanel.transform;
            _ferryClear = AddUiRouteButton(root, UiText.BusClearDraft, 12f, 155f, true, () => { ClearFerryDraft(); RefreshHUD(); });
            _ferryConfirm = AddUiRouteButton(root, UiText.BusConfirmRoute, 163f, 310f, true, ConfirmFerryRoute, primary: true);
            _ferryPrevious = AddUiRouteButton(root, UiText.RoutePrevious, 12f, 56f, false, () => MoveFerrySelection(-1));
            _ferryNext = AddUiRouteButton(root, UiText.RouteNext, 62f, 106f, false, () => MoveFerrySelection(1));
            _ferryDelete = AddUiRouteButton(root, UiText.BusDeleteRoute, 118f, 310f, false, RemoveFerryRoute);
            _ferryDeleteText = UiButtonCaption(_ferryDelete);
        }


        private void PickFerryTerminal(Vector2Int cell)
        {
            int anchor = _city.BuildingAnchorIndex(cell.x, cell.y);
            if (!_city.IsFerryTerminal(anchor)) return;
            _ferryDeleteCandidate = null;
            if (_ferryA < 0) _ferryA = anchor;
            else if (_ferryA != anchor) _ferryB = anchor;
            _draftFerryVersion = -1;
            RefreshHUD();
        }

        private void ClearFerryDraft()
        {
            _ferryA = _ferryB = -1;
            _ferryPreview = null;
            _draftFerryVersion = -1;
            _ferryDeleteCandidate = null;
        }

        private void ConfirmFerryRoute()
        {
            if (!_city.TryCreateFerryRoute(_ferryA, _ferryB)) return;
            _cityDirty = true;
            _ferrySelection = _city.FerryRoutes.Count - 1;
            ClearFerryDraft();
            RefreshHUD();
        }

        private void MoveFerrySelection(int offset)
        {
            _ferrySelection += offset;
            _ferryDeleteCandidate = null;
            RefreshHUD();
        }

        private void RemoveFerryRoute()
        {
            var routes = _city.FerryRoutes;
            if ((uint)_ferrySelection >= routes.Count) return;
            FerryRoute line = routes[_ferrySelection];
            if (_ferryDeleteCandidate == line) _cityDirty |= _city.TryRemoveFerryRoute(line);
            else _ferryDeleteCandidate = line;
            RefreshHUD();
        }

        private void RefreshFerryPanel()
        {
            if (_ferryPanel == null) return;
            bool visible = IsFerryRouteTool && ToolControlsVisible && !BudgetOpen;
            if (_ferryPanel.activeSelf != visible) _ferryPanel.SetActive(visible);
            if (!visible) { ShowFerryPath(null); return; }
            var routes = _city.FerryRoutes;
            int version = _city.FerryRouteVersion;
            if (_ferryB >= 0 && _draftFerryVersion != version)
            {
                _city.TryPlanFerryRoute(_ferryA, _ferryB, out _ferryPreview);
                _draftFerryVersion = version;
            }

            bool drafting = _ferryA >= 0;
            _ferrySelection = Mathf.Clamp(_ferrySelection, 0, Mathf.Max(0, routes.Count - 1));
            FerryRoute selected = !drafting && routes.Count != 0 ? routes[_ferrySelection] : null;
            _ferryClear.interactable = drafting;
            _ferryConfirm.interactable = _ferryPreview != null && !_city.IsBankrupt && routes.Count < CitySimulation.MaxFerryRoutes;
            if (_ferryConfirm.interactable)
                foreach (FerryRoute route in routes)
                    if (route.A == _ferryA && route.B == _ferryB || route.B == _ferryA && route.A == _ferryB)
                        _ferryConfirm.interactable = false;
            _ferryPrevious.interactable = !drafting && _ferrySelection > 0;
            _ferryNext.interactable = !drafting && _ferrySelection + 1 < routes.Count;
            _ferryDelete.interactable = selected != null;
            _ferryDeleteText.text = selected != null && selected == _ferryDeleteCandidate ? UiText.BusConfirmDelete : UiText.BusDeleteRoute;
            _ferryDetails.text = drafting
                ? _ferryB < 0 ? UiText.FerrySecondTerminal : _ferryPreview == null ? UiText.FerryUnavailable : UiText.FerryLength(_ferryPreview.Length - 1)
                : selected == null ? UiText.FerryNone + "\n" + UiText.FerryHint
                    : UiText.FerryLine(_ferrySelection + 1, selected) + "\n" + UiText.FerryHint;
            ShowFerryPath(drafting ? _ferryPreview : selected?.Path);
        }

        private void ShowFerryPath(int[] path)
        {
            if (ReferenceEquals(_drawnFerryPath, path)) return;
            _drawnFerryPath = path;
            if (_ferryLine == null)
            {
                var go = new GameObject("FerryLine");
                go.transform.SetParent(transform, false);
                _ferryLine = go.AddComponent<LineRenderer>();
                _ferryLine.sharedMaterial = MakeMat(_roadMat.shader, UiTheme.MapTeal);
                _ferryLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _ferryLine.startWidth = _ferryLine.endWidth = 0.28f;
            }
            _ferryLine.enabled = path != null;
            _ferryLine.positionCount = path?.Length ?? 0;
            for (int i = 0; i < _ferryLine.positionCount; i++)
                _ferryLine.SetPosition(i, new Vector3((path[i] / GridSize + 0.5f) * CellSize,
                    BridgeProfile.WaterSurface + 0.14f, (path[i] % GridSize + 0.5f) * CellSize));
        }
    }
}
