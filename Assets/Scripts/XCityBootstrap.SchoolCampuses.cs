using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Button _confirmSchoolWing;
        private GameObject _schoolWingPanel;
        private Text _schoolWingHint;
        private Vector2Int? _schoolWingOwner, _schoolWingSite;
        private LineRenderer _schoolWingOutline, _schoolWingFront;

        private void CancelSchoolWingPlacement()
        {
            if (!_schoolWingOwner.HasValue) return;
            _schoolWingOwner = _schoolWingSite = null;
            _schoolWingPanel.SetActive(false);
            _schoolWingOutline.enabled = _schoolWingFront.enabled = false;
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
