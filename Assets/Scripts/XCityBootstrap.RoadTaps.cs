using UnityEngine;
using UnityEngine.UI;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private byte _highwayLevel;
        private bool _roadSnapEnabled = true;
        private Button _roadSnapToggle;
        private Text _roadSnapCaption;

        private void SetupCurvatureControls()
        {
            _roadSnapToggle = BuildButton(_safeAreaRoot, "RoadSnapToggle", Vector2.up, Vector2.up,
                new Vector2(12, -HudSecondaryTop - UiTheme.MinTouch), new Vector2(146, -HudSecondaryTop));
            _roadSnapCaption = BuildLabel(_roadSnapToggle.transform, UiText.RoadSnapOn, UiTheme.SmallSize,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _roadSnapToggle.onClick.AddListener(() =>
            {
                _roadSnapEnabled = !_roadSnapEnabled;
                _snapV2.Reset();
                if (_startV2.HasValue && _endV2.HasValue)
                {
                    RequoteRoadV2();
                    if (_reviewV2 != null && _reviewV2.activeSelf) ShowRoadReviewV2();
                }
                RefreshCurvatureControls();
            });
        }

        private void RefreshCurvatureControls()
        {
            if (_roadSnapToggle == null) return;
            _roadSnapToggle.gameObject.SetActive(ToolControlsVisible && !_buildViewOnly && _activeTool == BuildTool.Road);
            _roadSnapCaption.text = _roadSnapEnabled ? UiText.RoadSnapOn : UiText.RoadSnapOff;
        }

        private bool RoadSnapEnabledV2 => _roadSnapEnabled;
        private bool OneWayRoadToolV2 => _activeTool == BuildTool.Road && _activeRoadType == RoadType.OneWay;

        private RoadSnapResult SnapRoadV2(Vec3 pointer, Vec3? start = null, Vec2? direction = null, bool groundOnly = false) =>
            RoadSnapEnabledV2
                ? _snapV2.Snap(_worldV2.City.Roads, CityWorldV2.Flat(pointer), start, direction, groundOnly: groundOnly)
                : new RoadSnapResult(RoadSnapKind.None, pointer);
    }
}
