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
            _roadSnapToggle = BuildButton(_safeAreaRoot, "RoadSnapToggle", Vector2.zero, Vector2.zero,
                new Vector2(12f, BuildBarTop + 16f), new Vector2(152f, BuildBarTop + 16f + UiTheme.MinTouch));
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

        private RoadSnapResult SnapRoadV2(Vec3 pointer, Vec3? start = null, Vec2? direction = null) =>
            _roadSnapEnabled || _activeTool == BuildTool.UnifiedRamp
                ? _snapV2.Snap(_worldV2.City.Roads, CityWorldV2.Flat(pointer), start, direction)
                : new RoadSnapResult(RoadSnapKind.None, pointer);
    }
}
