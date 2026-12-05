using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private byte _highwayLevel;
        private bool _roadSnapEnabled = true;
        private Button _roadSnapToggle;
        private Label _roadSnapCaption;

        // A chip at the front of the alert row while the road tool is active.
        private void SetupCurvatureControls()
        {
            _roadSnapToggle = CreateChip(UiIcon.Road, UiText.RoadSnapOn, ToggleRoadSnap, out _roadSnapCaption);
            SetShown(_roadSnapToggle, false);
            _alerts.Insert(0, _roadSnapToggle);
        }

        private void ToggleRoadSnap()
        {
            _roadSnapEnabled = !_roadSnapEnabled;
            _snapV2.Reset();
            if (_startV2.HasValue && _endV2.HasValue)
            {
                RequoteRoadV2();
                if (_reviewV2 != null && _reviewV2.activeSelf) ShowRoadReviewV2();
            }
            RefreshCurvatureControls();
        }

        private void RefreshCurvatureControls()
        {
            if (_roadSnapToggle == null) return;
            SetShown(_roadSnapToggle, ToolControlsVisible && !_buildViewOnly && _activeTool == BuildTool.Road);
            string caption = _roadSnapEnabled ? UiText.RoadSnapOn : UiText.RoadSnapOff;
            if (_roadSnapCaption.text != caption) _roadSnapCaption.text = caption;
            _roadSnapToggle.EnableInClassList("x-alert--on", _roadSnapEnabled);
        }

        private bool RoadSnapEnabledV2 => _roadSnapEnabled;
        private bool OneWayRoadToolV2 => _activeTool == BuildTool.Road && _activeRoadType == RoadType.OneWay;

        private RoadSnapResult SnapRoadV2(Vec3 pointer, Vec3? start = null, Vec2? direction = null, bool groundOnly = false) =>
            RoadSnapEnabledV2
                ? _snapV2.Snap(_worldV2.City.Roads, CityWorldV2.Flat(pointer), start, direction, groundOnly: groundOnly)
                : new RoadSnapResult(RoadSnapKind.None, pointer);
    }
}
