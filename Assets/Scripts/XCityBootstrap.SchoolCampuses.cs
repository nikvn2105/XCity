using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Button _infoSchoolWing, _confirmSchoolWing;
        private GameObject _schoolWingPanel;
        private Text _schoolWingHint;
        private Vector2Int? _schoolWingOwner, _schoolWingSite;
        private LineRenderer _schoolWingOutline, _schoolWingFront;

        private void BeginSchoolWingPlacement()
        {
            if (!TryGetInfoActionCell(out Vector2Int point)) return;
            CityCell school = _city.GetCell(point.x, point.y);
            if (school.Type != CellType.School || school.HasSchoolWing) return;
            CancelGesture();
            ResetInfoDemolition();
            ClearFollow();
            _schoolWingOwner = point;
            _schoolWingSite = null;
            _inspectedCell = null;
            if (_schoolWingPanel == null) CreateSchoolWingPanel();
            _schoolWingPanel.SetActive(true);
            RefreshSchoolWingPreview();
            RefreshHUD();
        }

        private void CreateSchoolWingPanel()
        {
            const float height = 108f;
            _schoolWingPanel = CreatePanel(_safeAreaRoot, "SchoolWingPlacement", new Vector2(.12f, 0), new Vector2(1f, 0),
                new Vector2(0, BuildBarTop + 6f), new Vector2(-BuildPanelRightInset, BuildBarTop + 6f + height), UiTheme.PanelSolid);
            UiTheme.Round(_schoolWingPanel.GetComponent<Image>(), 10f);
            _schoolWingHint = BuildLabel(_schoolWingPanel.transform, "", UiTheme.SmallSize, new Vector2(0, .45f), Vector2.one,
                new Vector2(10, 2), new Vector2(-10, -3));
            var row = BuildRect(_schoolWingPanel.transform, "Buttons", Vector2.zero, new Vector2(1, .45f),
                new Vector2(8, 4), new Vector2(-8, -2));
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
            DistrictButton(row, UiText.SchoolWingCancel, () =>
            {
                _inspectedCell = _schoolWingOwner;
                CancelSchoolWingPlacement();
                RefreshHUD();
            });
            _confirmSchoolWing = DistrictButton(row, UiText.SchoolWingConfirm, ConfirmSchoolWingPlacement);
            _schoolWingOutline = Line("SchoolWingOutline", 4, true);
            _schoolWingFront = Line("SchoolWingFront", 3, false);

            LineRenderer Line(string name, int points, bool loop)
            {
                var obj = new GameObject(name);
                obj.transform.SetParent(transform, false);
                var line = obj.AddComponent<LineRenderer>();
                line.sharedMaterial = _roadPreviewMat;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.widthMultiplier = .15f;
                line.positionCount = points;
                line.loop = loop;
                line.enabled = false;
                return line;
            }
        }

        private void CancelSchoolWingPlacement()
        {
            if (!_schoolWingOwner.HasValue) return;
            _schoolWingOwner = _schoolWingSite = null;
            _schoolWingPanel.SetActive(false);
            _schoolWingOutline.enabled = _schoolWingFront.enabled = false;
        }

        private void ConfirmSchoolWingPlacement()
        {
            if (!_schoolWingOwner.HasValue || !_schoolWingSite.HasValue) return;
            Vector2Int owner = _schoolWingOwner.Value, site = _schoolWingSite.Value;
            if (!_city.TryExtendSchool(owner.x, owner.y, site.x, site.y))
            {
                RefreshSchoolWingPreview();
                return;
            }

            CancelSchoolWingPlacement();
            _cityDirty = true;
            _audio?.PlayBuild();
            _inspectedCell = owner;
            RefreshHUD();
        }

        private void RefreshSchoolWingPreview()
        {
            if (!_schoolWingOwner.HasValue) return;
            Vector2Int owner = _schoolWingOwner.Value;
            CityCell cell = _city.GetCell(owner.x, owner.y);
            if (cell.Type != CellType.School || cell.HasSchoolWing)
            {
                CancelSchoolWingPlacement();
                return;
            }
            SchoolWingSpec spec = CitySimulation.SchoolWing(cell.Model);
            _confirmSchoolWing.interactable = false;
            _schoolWingOutline.enabled = _schoolWingFront.enabled = false;
            string cost = UiText.SchoolWingQuote(spec, CitySimulation.SchoolSeats(cell) + spec.Seats);
            if (!_schoolWingSite.HasValue)
            {
                _schoolWingHint.text = UiText.SchoolWingPick + "\n" + cost;
                return;
            }

            Vector2Int site = _schoolWingSite.Value;
            LotIssue issue = _city.QuoteSchoolWing(owner.x, owner.y, site.x, site.y, out BuildingLot wing, out _);
            _confirmSchoolWing.interactable = issue == LotIssue.None;
            _schoolWingHint.text = issue == LotIssue.None ? cost : UiText.BuildingLotIssue(issue) + "\n" + cost;
            if (wing.Width == 0 || issue == LotIssue.OutsideMap)
                wing = new BuildingLot(site.x, site.y, new BuildingFootprint(1, 1), 0);
            float left = wing.MinX * CellSize + .10f, right = (wing.MaxX + 1) * CellSize - .10f;
            float back = wing.MinZ * CellSize + .10f, front = (wing.MaxZ + 1) * CellSize - .10f;
            float y = wing.SurfaceTop() + .20f;
            Material material = issue == LotIssue.None ? _roadPreviewMat : _invalidPreviewMat;
            _schoolWingOutline.sharedMaterial = _schoolWingFront.sharedMaterial = material;
            _schoolWingOutline.SetPosition(0, new Vector3(left, y, back));
            _schoolWingOutline.SetPosition(1, new Vector3(right, y, back));
            _schoolWingOutline.SetPosition(2, new Vector3(right, y, front));
            _schoolWingOutline.SetPosition(3, new Vector3(left, y, front));
            _schoolWingOutline.enabled = true;

            Vector3 direction = _city.SchoolFacing(owner.x, owner.y, cell) switch
            {
                1 => Vector3.right,
                2 => Vector3.back,
                3 => Vector3.left,
                _ => Vector3.forward
            };
            var tip = new Vector3((left + right) * .5f, y, (back + front) * .5f) + direction * .8f;
            var across = Vector3.Cross(Vector3.up, direction) * .5f;
            _schoolWingFront.SetPosition(0, tip - direction * .55f + across);
            _schoolWingFront.SetPosition(1, tip);
            _schoolWingFront.SetPosition(2, tip - direction * .55f - across);
            _schoolWingFront.enabled = issue is LotIssue.None or LotIssue.Funds;
        }
    }
}
