using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private int _pendingHighwayDemolition;
        private float _highwayDemolitionTimeout;

        private bool ConfirmGroundHighwayStroke()
        {
            Vector2Int? selected = null;
            foreach (var tile in _stroke)
            {
                if (!_city.IsProtectedGateAt(tile.x, tile.y, 0) && !_city.IsStarterHighwayAt(tile.x, tile.y, 0)) continue;
                selected = tile;
                break;
            }
            if (!selected.HasValue) return true;
            if (_stroke.Count == 1) return ConfirmMapHighwayDemolition(selected.Value, 0);
            ShowToast(UiText.StarterBulldozeTap, UiTheme.Warning, UiIcon.Info);
            return false;
        }

        private bool ConfirmMapHighwayDemolition(Vector2Int cell, int deck)
        {
            if (_city.IsProtectedGateAt(cell.x, cell.y, deck))
            {
                ShowToast(UiText.MapGateProtected, UiTheme.Warning, UiIcon.Info);
                return false;
            }
            if (!_city.IsStarterHighwayAt(cell.x, cell.y, deck)) return true;

            int target = deck != 0 ? -deck : _city.GroundHighwayAt(cell.x, cell.y);
            if (_pendingHighwayDemolition == target && Time.unscaledTime <= _highwayDemolitionTimeout)
            {
                _pendingHighwayDemolition = 0;
                return true;
            }
            _pendingHighwayDemolition = target;
            _highwayDemolitionTimeout = Time.unscaledTime + 5f;
            ShowToast(UiText.ConfirmStarterHighwayDemolition, UiTheme.Warning, UiIcon.Info);
            return false;
        }
    }
}
