using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private readonly List<int> _farmSelection = new List<int>(CitySimulation.MaxFarmFields);
        private Vector2Int? _farmOwner, _farmStart, _farmEnd;
        private GameObject _farmPanel;
        private Text _farmHint;
        private Button _infoFarmFields, _farmConfirm;
        private LineRenderer _farmOutline;

        private void BeginFarmPlacement()
        {
            if (!TryGetInfoActionCell(out Vector2Int point)) return;
            int anchor = _city.BuildingAnchorIndex(point.x, point.y);
            point = new Vector2Int(anchor / GridSize, anchor % GridSize);
            if (!CitySimulation.IsFarm(_city.GetCell(point.x, point.y).Model)) return;
            CancelGesture();
            ResetInfoDemolition();
            ClearFollow();
            _farmOwner = point;
            _inspectedCell = null;
            if (_farmPanel == null) CreateFarmPanel();
            _farmPanel.SetActive(true);
            RefreshFarmPreview();
            RefreshHUD();
        }

        private void CreateFarmPanel()
        {
            float bottom = BuildBarTop + 6f;
            _farmPanel = CreatePanel(_safeAreaRoot, "FarmPlacement", new Vector2(.12f, 0), new Vector2(1f, 0),
                new Vector2(0, bottom), new Vector2(-BuildPanelRightInset, bottom + 108f), UiTheme.PanelSolid);
            UiTheme.Round(_farmPanel.GetComponent<Image>(), 10f);
            _farmHint = BuildLabel(_farmPanel.transform, "", UiTheme.SmallSize, new Vector2(0, .45f), Vector2.one,
                new Vector2(10, 2), new Vector2(-10, -3));
            var row = BuildRect(_farmPanel.transform, "Buttons", Vector2.zero, new Vector2(1, .45f),
                new Vector2(8, 4), new Vector2(-8, -2));
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
            DistrictButton(row, UiText.SchoolWingCancel, ReturnToFarm);
            _farmConfirm = DistrictButton(row, UiText.FarmConfirm, ConfirmFarmPlacement);

            var outline = new GameObject("FarmOutline");
            outline.transform.SetParent(transform, false);
            _farmOutline = outline.AddComponent<LineRenderer>();
            _farmOutline.sharedMaterial = _roadPreviewMat;
            _farmOutline.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _farmOutline.widthMultiplier = .15f;
            _farmOutline.positionCount = 4;
            _farmOutline.loop = true;
            _farmOutline.enabled = false;
        }

        private void CancelFarmPlacement()
        {
            if (!_farmOwner.HasValue) return;
            _farmOwner = _farmStart = _farmEnd = null;
            _farmPanel.SetActive(false);
            _farmOutline.enabled = false;
        }

        private void ReturnToFarm()
        {
            _inspectedCell = _farmOwner;
            CancelFarmPlacement();
            RefreshHUD();
        }

        private void ConfirmFarmPlacement()
        {
            if (!_farmOwner.HasValue || !_farmStart.HasValue || !_farmEnd.HasValue) return;
            Vector2Int owner = _farmOwner.Value, start = _farmStart.Value, end = _farmEnd.Value;
            if (!_city.TryAddFarmFields(CitySimulation.CellIndex(owner.x, owner.y), start.x, start.y, end.x, end.y, _farmSelection))
            {
                RefreshFarmPreview();
                return;
            }
            _cityDirty = true;
            _audio?.PlayBuild();
            ReturnToFarm();
        }

        private void SampleFarmField(Vector2 position)
        {
            if (!_farmStart.HasValue || !TryGetCell(position, out var site, allowWater: true) || _farmEnd == site) return;
            _farmEnd = site;
            RefreshFarmPreview();
        }

        private void RefreshFarmPreview()
        {
            Vector2Int owner = _farmOwner.Value;
            int anchor = CitySimulation.CellIndex(owner.x, owner.y);
            _farmConfirm.interactable = _farmOutline.enabled = false;
            string area = UiText.FarmArea(_city.FarmFieldsAt(anchor).Count);
            if (!_farmStart.HasValue || !_farmEnd.HasValue)
            {
                _farmHint.text = area + "\n" + UiText.FarmSelect;
                return;
            }

            Vector2Int start = _farmStart.Value, end = _farmEnd.Value;
            LotIssue issue = _city.QuoteFarmFields(anchor, start.x, start.y, end.x, end.y, _farmSelection);
            _farmConfirm.interactable = issue == LotIssue.None;
            _farmHint.text = area + " · " + (issue == LotIssue.None ? UiText.FarmQuote(_farmSelection.Count) : UiText.BuildingLotIssue(issue));
            int minX = Mathf.Min(start.x, end.x), maxX = Mathf.Max(start.x, end.x);
            int minZ = Mathf.Min(start.y, end.y), maxZ = Mathf.Max(start.y, end.y);
            _farmOutline.SetPosition(0, Corner(minX, minZ, .03f, .03f));
            _farmOutline.SetPosition(1, Corner(maxX, minZ, .97f, .03f));
            _farmOutline.SetPosition(2, Corner(maxX, maxZ, .97f, .97f));
            _farmOutline.SetPosition(3, Corner(minX, maxZ, .03f, .97f));
            _farmOutline.sharedMaterial = issue == LotIssue.None ? _roadPreviewMat : _invalidPreviewMat;
            _farmOutline.enabled = true;
        }

        private static Vector3 Corner(int x, int z, float u, float v) =>
            new Vector3((x + u) * CellSize, WorldTerrain.GetSurface(x, z).Sample(u, v) + .25f, (z + v) * CellSize);
    }
}
