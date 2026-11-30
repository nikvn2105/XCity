using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private readonly FarmDeliveryInspection _farmDeliveryInspection = new FarmDeliveryInspection();
        private readonly List<(Button Button, Text Label)> _farmDeliveryButtons = new List<(Button, Text)>();
        private readonly List<int> _farmDeliveryRoads = new List<int>();
        private Button _infoFarmDelivery;
        private RectTransform _farmDeliveryContent;
        private Text _farmDeliveryTotal, _farmDeliveryStatus, _farmDeliveryDirection;
        private LineRenderer _farmDeliveryLine, _farmWarehouseOutline, _farmMarketOutline;
        private Mesh _farmDeliveryArrowMesh;
        private MeshRenderer _farmDeliveryArrows;
        private MeshBuilder _farmDeliveryArrowBuilder;
        private IReadOnlyList<int> _shownFarmDeliveryPath;
        private int _shownFarmWarehouse = -1, _shownFarmMarket = -1, _shownFarmDeliveryTerrain = -1;

        private void SetupFarmDeliveryAction()
        {
            float bottom = InfoActionMargin + UiTheme.MinTouch + 6f;
            _infoFarmDelivery = AddInspectorButton(_infoPanel, "InspectFarmDelivery", OpenFarmDeliveryInspector, out var label);
            label.text = UiText.ViewFarmDelivery;
            label.alignment = TextAnchor.MiddleCenter;
            var rect = (RectTransform)_infoFarmDelivery.transform;
            rect.anchorMax = new Vector2(1f, 0f);
            rect.offsetMin = new Vector2(InfoActionMargin, bottom);
            rect.offsetMax = new Vector2(-InfoActionMargin, bottom + UiTheme.MinTouch);
        }

        private void OpenFarmDeliveryInspector()
        {
            if (!TryGetInfoActionCell(out var cell) ||
                !_farmDeliveryInspection.Open(_city, _city.BuildingAnchorIndex(cell.x, cell.y))) return;
            ClearTrafficRoad();
            ClearFollow();
            ResetInfoDemolition();
            if (_farmDeliveryContent == null)
            {
                _farmDeliveryContent = CreateInspectorContent("FarmDeliveryInspector");
                _farmDeliveryTotal = AddInspectorText(_farmDeliveryContent);
                _farmDeliveryStatus = AddInspectorText(_farmDeliveryContent);
                _farmDeliveryDirection = AddInspectorText(_farmDeliveryContent);
                AddInspectorButton(_farmDeliveryContent, "BackFromFarmDelivery", CloseInfoView, out var back);
                back.text = UiText.FarmDeliveryBack;
            }

            _infoBody.gameObject.SetActive(false);
            _infoActions.SetActive(false);
            _infoFarmDelivery.gameObject.SetActive(false);
            RefreshInfoPolicies(null);
            _infoViewport.offsetMin = new Vector2(14f, 12f);
            _farmDeliveryContent.gameObject.SetActive(true);
            _infoScroll.content = _farmDeliveryContent;
            _infoScroll.StopMovement();
            _farmDeliveryContent.anchoredPosition = Vector2.zero;
            _infoTitle.text = UiText.FarmDeliveryTitle;
            _infoSubtitle.text = FarmDeliveryStopName(_farmDeliveryInspection.Anchor);
            _infoGlyph.text = UiIcon.Road;
            _infoGlyph.color = UiTheme.MapTeal;
            _infoBadge.color = new Color(UiTheme.MapTeal.r, UiTheme.MapTeal.g, UiTheme.MapTeal.b, .16f);
            RefreshFarmDeliveryRows();
        }

        private void CloseFarmDeliveryInspector()
        {
            _farmDeliveryInspection.Close();
            _farmDeliveryContent.gameObject.SetActive(false);
            _infoBody.gameObject.SetActive(true);
            _infoScroll.content = _infoBody.rectTransform;
            _infoScroll.StopMovement();
            _infoCell = null;
            DrawFarmDeliveryRoute();
        }

        private bool RefreshFarmDeliveryInspector()
        {
            bool changed = _farmDeliveryInspection.Refresh(_city);
            if (!_farmDeliveryInspection.IsOpen)
            {
                _inspectedCell = null;
                CloseFarmDeliveryInspector();
                return false;
            }

            if (changed) RefreshFarmDeliveryRows();
            else if (_shownFarmDeliveryTerrain != _city.TerrainVersion) DrawFarmDeliveryRoute();
            return true;
        }

        private string FarmDeliveryStopName(int index)
        {
            int x = index / GridSize, z = index % GridSize;
            return UiText.FarmDeliveryStop(_city.GetCell(x, z).Model, x, z);
        }

        private void RefreshFarmDeliveryRows()
        {
            var view = _farmDeliveryInspection;
            var rows = view.Rows;
            var selected = view.Selected;
            bool published = view.Status is not (FarmDeliveryStatus.Updating or FarmDeliveryStatus.NoResult);
            _farmDeliveryTotal.gameObject.SetActive(published || !view.Warehouse);
            if (_farmDeliveryTotal.gameObject.activeSelf)
                _farmDeliveryTotal.text = published ? UiText.FarmDeliveryTotal(view.Warehouse, view.Units) : UiText.FarmDeliveryDemand;
            _farmDeliveryStatus.text = UiText.FarmDeliveryState(view.Status, view.Warehouse);
            _farmDeliveryStatus.gameObject.SetActive(_farmDeliveryStatus.text.Length > 0);
            _farmDeliveryDirection.gameObject.SetActive(selected.HasValue);
            if (selected.HasValue)
                _farmDeliveryDirection.text = selected.Value.Directions.Count == 0 ? UiText.FarmDeliverySameRoad : UiText.FarmDeliveryDirection;

            while (_farmDeliveryButtons.Count < rows.Count)
            {
                int row = _farmDeliveryButtons.Count;
                var button = AddInspectorButton(_farmDeliveryContent, "FarmDeliveryRow", () => SelectFarmDeliveryRow(row), out var label);
                button.GetComponent<LayoutElement>().minHeight = UiTheme.MinTouch * 1.28f;
                _farmDeliveryButtons.Add((button, label));
            }
            for (int i = 0; i < _farmDeliveryButtons.Count; i++)
            {
                var (button, label) = _farmDeliveryButtons[i];
                button.gameObject.SetActive(i < rows.Count);
                if (i >= rows.Count) continue;
                int endpoint = view.OtherEndpoint(rows[i]);
                label.text = UiText.FarmDeliveryRow(FarmDeliveryStopName(endpoint), rows[i].Units);
                button.image.color = selected.HasValue && endpoint == view.OtherEndpoint(selected.Value) ? UiTheme.Active : UiTheme.Button;
            }
            DrawFarmDeliveryRoute();
        }

        private void SelectFarmDeliveryRow(int row)
        {
            _farmDeliveryInspection.Select(row);
            RefreshFarmDeliveryRows();
        }

        private void DrawFarmDeliveryRoute()
        {
            var view = _farmDeliveryInspection;
            var route = view.IsOpen ? view.Selected : null;
            int warehouse = route?.Warehouse ?? (view.IsOpen && view.Warehouse ? view.Anchor : -1);
            int market = route?.Market ?? (view.IsOpen && !view.Warehouse ? view.Anchor : -1);
            var path = route?.Directions;
            if (_shownFarmDeliveryPath == path && _shownFarmWarehouse == warehouse && _shownFarmMarket == market &&
                _shownFarmDeliveryTerrain == _city.TerrainVersion) return;
            _shownFarmDeliveryPath = path;
            _shownFarmWarehouse = warehouse;
            _shownFarmMarket = market;
            _shownFarmDeliveryTerrain = _city.TerrainVersion;

            DrawFarmDeliveryLot(ref _farmWarehouseOutline, warehouse, "FarmDeliveryWarehouse", UiTheme.Gold);
            DrawFarmDeliveryLot(ref _farmMarketOutline, market, "FarmDeliveryMarket", UiTheme.MapTeal);
            if (!route.HasValue || path.Count == 0)
            {
                if (_farmDeliveryLine != null) _farmDeliveryLine.enabled = false;
                if (_farmDeliveryArrows != null) _farmDeliveryArrows.enabled = false;
                return;
            }

            if (_farmDeliveryLine == null)
            {
                _farmDeliveryLine = CreateMapLine("FarmDeliveryRoute", UiTheme.MapTeal, .65f);
                var go = new GameObject("FarmDeliveryArrows");
                go.transform.SetParent(transform, false);
                _farmDeliveryArrowMesh = new Mesh { name = "FarmDeliveryArrows" };
                _farmDeliveryArrowMesh.MarkDynamic();
                go.AddComponent<MeshFilter>().sharedMesh = _farmDeliveryArrowMesh;
                _farmDeliveryArrows = go.AddComponent<MeshRenderer>();
                _farmDeliveryArrows.sharedMaterial = BusPreviewMaterial();
                _farmDeliveryArrows.sortingOrder = 1;
                _farmDeliveryArrows.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _farmDeliveryArrowBuilder = new MeshBuilder();
            }

            route.Value.CopyRoadsTo(_farmDeliveryRoads);
            _farmDeliveryLine.positionCount = _farmDeliveryRoads.Count;
            _farmDeliveryArrowBuilder.Clear();
            Vector3 previous = RoutePoint(_farmDeliveryRoads[0]);
            _farmDeliveryLine.SetPosition(0, previous);
            for (int i = 1; i < _farmDeliveryRoads.Count; i++)
            {
                Vector3 point = RoutePoint(_farmDeliveryRoads[i]);
                _farmDeliveryLine.SetPosition(i, point);
                if (i % 4 == 1)
                {
                    Vector3 side = Vector3.Cross(Vector3.up, point - previous).normalized * .74f;
                    Vector3 tail = Vector3.Lerp(previous, point, .30f) + Vector3.up * .25f;
                    Vector3 tip = Vector3.Lerp(previous, point, .75f) + Vector3.up * .25f;
                    _farmDeliveryArrowBuilder.AddTriangle(tail - side, tip, tail + side, Vector3.up, UiTheme.Gold);
                }
                previous = point;
            }
            _farmDeliveryArrowBuilder.ApplyTo(_farmDeliveryArrowMesh);
            _farmDeliveryArrows.enabled = _farmDeliveryLine.enabled = true;
        }

        private void DrawFarmDeliveryLot(ref LineRenderer outline, int index, string name, Color color)
        {
            if (index < 0)
            {
                if (outline != null) outline.enabled = false;
                return;
            }
            if (outline == null)
            {
                outline = CreateMapLine(name, color, .4f);
                outline.loop = true;
                outline.positionCount = 4;
            }
            var lot = _city.GetBuildingLot(index / GridSize, index % GridSize);
            float left = (lot.MinX + .08f) * CellSize, right = (lot.MaxX + .92f) * CellSize;
            float bottom = (lot.MinZ + .08f) * CellSize, top = (lot.MaxZ + .92f) * CellSize;
            float height = lot.SurfaceTop() + .3f;
            outline.SetPosition(0, new Vector3(left, height, bottom));
            outline.SetPosition(1, new Vector3(right, height, bottom));
            outline.SetPosition(2, new Vector3(right, height, top));
            outline.SetPosition(3, new Vector3(left, height, top));
            outline.enabled = true;
        }
    }
}
