using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private GameObject _buildingStylePicker;
        private RectTransform _buildingStyleRow;
        private readonly List<(Button Button, Text Label)> _buildingStyleButtons = new List<(Button, Text)>(4);
        private byte _activeBuildingStyle;

        private static bool IsZoneBuildTool(BuildTool tool) =>
            tool is BuildTool.Residential or BuildTool.Commercial or BuildTool.Industrial;

        private void RefreshBuildingStylePicker()
        {
            bool visible = IsZoneBuildTool(_activeTool) && _openBuildCategory == null;
            if (!visible)
            {
                if (_buildingStylePicker != null) _buildingStylePicker.SetActive(false);
                return;
            }

            if (_buildingStylePicker == null) CreateBuildingStylePicker();
            CellType type = StrokeType;
            Density density = BuildingStyleCatalog.ChoiceDensity(new CityCell { Type = type, Model = _activeBuildingModel });
            int count = BuildingStyleCatalog.Count(type, _activeBuildingModel, density);
            while (_buildingStyleButtons.Count <= count)
            {
                byte index = (byte)_buildingStyleButtons.Count;
                var button = DistrictButton(_buildingStyleRow, "", () => PickBuildingStyle(index));
                Text label = button.GetComponentInChildren<Text>();
                label.fontSize = UiTheme.SmallSize;
                _buildingStyleButtons.Add((button, label));
            }
            if (_activeBuildingStyle > count) _activeBuildingStyle = 0;
            for (int i = 0; i < _buildingStyleButtons.Count; i++)
            {
                var (button, label) = _buildingStyleButtons[i];
                button.gameObject.SetActive(i <= count);
                if (i > count) continue;
                label.text = i == 0 ? UiText.BuildingStyleAuto : BuildingStyleCatalog.Name(type, _activeBuildingModel, density, i - 1);
                button.image.color = i == _activeBuildingStyle ? UiTheme.Active : UiTheme.Button;
            }
            _buildingStylePicker.SetActive(true);
        }

        private void CreateBuildingStylePicker()
        {
            _buildingStylePicker = CreatePanel(_safeAreaRoot, "BuildingStylePicker",
                new Vector2(.10f, 0), new Vector2(.90f, 0), new Vector2(0, BuildBarTop),
                new Vector2(0, BuildBarTop + UiTheme.MinTouch + 12f), UiTheme.PanelSolid);
            UiTheme.Round(_buildingStylePicker.GetComponent<Image>(), 12f);
            BuildLabel(_buildingStylePicker.transform, UiText.BuildingStylePicker, UiTheme.TinySize,
                Vector2.zero, new Vector2(.15f, 1), new Vector2(6, 0), new Vector2(-2, 0));
            _buildingStyleRow = BuildRect(_buildingStylePicker.transform, "Styles", new Vector2(.15f, 0),
                Vector2.one, new Vector2(0, 6), new Vector2(-6, -6));
            var layout = _buildingStyleRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 6;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
        }

        private void PickBuildingStyle(byte style)
        {
            if (!IsZoneBuildTool(_activeTool) || style == _activeBuildingStyle) return;
            CancelGesture();
            _activeBuildingStyle = style;
            RefreshBuildingStylePicker();
        }

        private void ConfigureZoneBuildOverlay()
        {
            if (!IsZoneBuildTool(_activeTool))
            {
                _overlays.HideZoneBuild();
                return;
            }
            BuildingFootprint size = ActiveFootprint;
            Color tint = _activeTool == BuildTool.Residential ? UiTheme.Residential :
                _activeTool == BuildTool.Commercial ? UiTheme.Commercial : UiTheme.Industrial;
            _overlays.ShowZoneBuild(StrokeType, Mathf.Max(size.Width, size.Depth), tint);
        }
    }
}
