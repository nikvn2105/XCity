using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private GameObject _buildingStylePicker;
        private RectTransform _buildingStyleRow, _zoneDepthRow, _residentialDensityRow;
        private RectTransform _extraBuildingStyleRow;
        private Text _buildingPickerLabel;
        private readonly Button[] _zoneDepthButtons = new Button[CitySimulation.MaxZoneBrushDepth];
        private readonly Button[] _residentialDensityButtons = new Button[4];
        private Density? _residentialDensity;
        private Button _zoneFillV2;
        private int _zoneDepth = CitySimulation.MaxZoneBrushDepth;
        private readonly List<(Button Button, Text Label)> _buildingStyleButtons = new List<(Button, Text)>(4);
        private byte _activeBuildingStyle;
        private int _activeZoneLotSize = 1;
        private Density _activeZoneLotDensity;
        private RectTransform _zoneLotOptions;
        private readonly Button[] _zoneLotSizes = new Button[4];
        private readonly Button[] _zoneLotDensities = new Button[3];

        private bool UsingResidentialBrush => _activeTool == BuildTool.Residential;
        private bool UsingDeepZoning => IsZoneBuildTool(_activeTool) && _activeBuildingModel == BuildingModel.Default;
        private bool IsGrowableZoneTool => UsingDeepZoning && !UsingResidentialBrush && !_activeDeepZoning;
        private int ZoneBrushDepth => UsingResidentialBrush ? CitySimulation.MaxZoneBrushDepth :
            _activeDeepZoning ? _zoneDepth : _activeZoneLotSize;

        private static bool IsZoneBuildTool(BuildTool tool) =>
            tool is BuildTool.Residential or BuildTool.Commercial or BuildTool.Industrial;

        private void RefreshBuildingStylePicker()
        {
            bool visible = IsZoneBuildTool(_activeTool) && ToolControlsVisible &&
                (!UsingDeepZoning || _pendingBuild == PendingBuild.None);
            if (!visible)
            {
                if (_buildingStylePicker != null) _buildingStylePicker.SetActive(false);
                return;
            }

            if (_buildingStylePicker == null) CreateBuildingStylePicker();
            CellType type = StrokeType;
            RefreshLotOptions(type);
            bool depthPicker = UsingDeepZoning && !UsingResidentialBrush && _activeDeepZoning;
            _buildingPickerLabel.text = UsingResidentialBrush ? UiText.ResidentialBrushDensity :
                depthPicker ? UiText.ZoneBrushDepth : UiText.BuildingStylePicker;
            _buildingStyleRow.gameObject.SetActive(!UsingResidentialBrush && !depthPicker);
            _zoneDepthRow.gameObject.SetActive(depthPicker);
            _zoneFillV2.gameObject.SetActive(_worldV2 != null);
            _residentialDensityRow.gameObject.SetActive(UsingResidentialBrush);
            if (UsingResidentialBrush)
            {
                for (int i = 0; i < _residentialDensityButtons.Length; i++)
                    _residentialDensityButtons[i].image.color =
                        i == ((int?)_residentialDensity ?? -1) + 1 ? UiTheme.Active : UiTheme.Button;
                _buildingStylePicker.SetActive(true);
                return;
            }
            if (depthPicker)
            {
                for (int i = 0; i < _zoneDepthButtons.Length; i++)
                    _zoneDepthButtons[i].image.color = i + 1 == _zoneDepth ? UiTheme.Active : UiTheme.Button;
                _buildingStylePicker.SetActive(true);
                return;
            }

            bool large = IsGrowableZoneTool && _activeZoneLotSize > 1;
            Density density = large ? _activeZoneLotDensity :
                BuildingStyleCatalog.ChoiceDensity(new CityCell { Type = type, Model = _activeBuildingModel });
            int count = large ? BuildingStyleCatalog.ZoneLotStyleCount(type, _activeZoneLotSize) :
                BuildingStyleCatalog.Count(type, _activeBuildingModel, density);
            bool extraRow = large && type == CellType.Industrial;
            _extraBuildingStyleRow.gameObject.SetActive(extraRow);
            while (_buildingStyleButtons.Count <= count)
            {
                byte index = (byte)_buildingStyleButtons.Count;
                var button = DistrictButton(_buildingStyleRow, "", () => PickBuildingStyle(index));
                Text label = button.GetComponentInChildren<Text>();
                label.fontSize = UiTheme.SmallSize;
                _buildingStyleButtons.Add((button, label));
            }
            int activeChoice = large
                ? BuildingStyleCatalog.ZoneLotChoice(type, _activeZoneLotSize, _activeBuildingStyle) : _activeBuildingStyle;
            if (activeChoice > count)
            {
                _activeBuildingStyle = 0;
                activeChoice = 0;
            }
            for (int i = 0; i < _buildingStyleButtons.Count; i++)
            {
                var (button, label) = _buildingStyleButtons[i];
                button.gameObject.SetActive(i <= count);
                if (i > count) continue;
                var row = extraRow && i > BuildingStyleCatalog.LegacyZoneLotStyleCount
                    ? _extraBuildingStyleRow : _buildingStyleRow;
                if (button.transform.parent != row) button.transform.SetParent(row, false);
                label.text = i == 0 ? UiText.BuildingStyleAuto : large ? UiText.ZoneLotStyle(type, density, _activeZoneLotSize, i - 1) :
                    BuildingStyleCatalog.Name(type, _activeBuildingModel, density, i - 1);
                button.image.color = i == activeChoice ? UiTheme.Active : UiTheme.Button;
            }
            _buildingStylePicker.SetActive(true);
        }

        private void CreateBuildingStylePicker()
        {
            _buildingStylePicker = CreatePanel(_safeAreaRoot, "BuildingStylePicker",
                new Vector2(.10f, 0), new Vector2(1f, 0), new Vector2(0, BuildBarTop),
                new Vector2(-BuildPanelRightInset, BuildBarTop + UiTheme.MinTouch + 12f), UiTheme.PanelSolid);
            UiTheme.Round(_buildingStylePicker.GetComponent<Image>(), 12f);
            float rowHeight = UiTheme.MinTouch + 12f;
            _buildingPickerLabel = BuildLabel(_buildingStylePicker.transform, UiText.BuildingStylePicker, UiTheme.TinySize,
                Vector2.zero, new Vector2(.15f, 0), new Vector2(6, 0), new Vector2(-2, rowHeight));
            _buildingStyleRow = BuildRect(_buildingStylePicker.transform, "Styles", new Vector2(.15f, 0),
                new Vector2(1, 0), new Vector2(0, 6), new Vector2(-6, rowHeight - 6));
            AddPickerLayout(_buildingStyleRow);
            _extraBuildingStyleRow = BuildRect(_buildingStylePicker.transform, "MoreStyles", new Vector2(.15f, 0),
                new Vector2(1, 0), new Vector2(0, rowHeight + 6f), new Vector2(-6, rowHeight * 2f - 6f));
            AddPickerLayout(_extraBuildingStyleRow);
            _zoneDepthRow = BuildRect(_buildingStylePicker.transform, "Depths", new Vector2(.15f, 0),
                new Vector2(1, 0), new Vector2(0, 6), new Vector2(-6, rowHeight - 6));
            AddPickerLayout(_zoneDepthRow);
            _zoneFillV2 = DistrictButton(_zoneDepthRow, "Cả dải", () =>
            {
                if (_worldV2 == null) return;
                _fillStripV2 = !_fillStripV2;
                _zoneFillV2.image.color = _fillStripV2 ? UiTheme.Active : UiTheme.Button;
            });
            _zoneFillV2.gameObject.SetActive(false);
            for (int i = 0; i < _zoneDepthButtons.Length; i++)
            {
                int depth = i + 1;
                _zoneDepthButtons[i] = DistrictButton(_zoneDepthRow, UiText.ZoneBrushDepthOption(depth), () =>
                {
                    _zoneDepth = depth;
                    RefreshLotSelection();
                });
            }
            _residentialDensityRow = BuildRect(_buildingStylePicker.transform, "ResidentialDensity", new Vector2(.15f, 0),
                new Vector2(1, 0), new Vector2(0, 6), new Vector2(-6, rowHeight - 6));
            AddPickerLayout(_residentialDensityRow);
            for (int i = 0; i < _residentialDensityButtons.Length; i++)
            {
                Density? density = i == 0 ? (Density?)null : (Density)(i - 1);
                string label = i == 0 ? UiText.BuildingStyleAuto : UiText.ZoneLotDensities[i - 1];
                var button = DistrictButton(_residentialDensityRow, label, () =>
                {
                    if (_residentialDensity == density) return;
                    _residentialDensity = density;
                    RefreshLotSelection();
                });
                button.GetComponentInChildren<Text>().fontSize = UiTheme.SmallSize;
                _residentialDensityButtons[i] = button;
            }
            _zoneLotOptions = BuildRect(_buildingStylePicker.transform, "Lots", Vector2.zero, new Vector2(1, 0),
                new Vector2(6, rowHeight), new Vector2(-6, rowHeight * 2f - 6f));
            var sizes = BuildRect(_zoneLotOptions, "Sizes", Vector2.zero, new Vector2(.52f, 1),
                Vector2.zero, new Vector2(-3, 0));
            var densities = BuildRect(_zoneLotOptions, "Density", new Vector2(.52f, 0), Vector2.one,
                new Vector2(3, 0), Vector2.zero);
            AddPickerLayout(sizes);
            AddPickerLayout(densities);
            for (int i = 0; i < _zoneLotSizes.Length; i++)
            {
                int size = i + 1;
                _zoneLotSizes[i] = DistrictButton(sizes, UiText.ZoneLotSize(size), () => PickLotSize(size));
                _zoneLotSizes[i].GetComponentInChildren<Text>().fontSize = UiTheme.SmallSize;
            }
            for (int i = 0; i < _zoneLotDensities.Length; i++)
            {
                Density density = (Density)i;
                _zoneLotDensities[i] = DistrictButton(densities, UiText.ZoneLotDensities[i], () => PickLotDensity(density));
                _zoneLotDensities[i].GetComponentInChildren<Text>().fontSize = UiTheme.SmallSize;
            }
        }

        private static void AddPickerLayout(RectTransform row)
        {
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 6f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
        }

        private void RefreshLotOptions(CellType type)
        {
            bool visible = IsGrowableZoneTool;
            bool extraRow = visible && type == CellType.Industrial && _activeZoneLotSize > 1;
            _extraBuildingStyleRow.gameObject.SetActive(false);
            _zoneLotOptions.gameObject.SetActive(visible);
            var panel = (RectTransform)_buildingStylePicker.transform;
            float rowHeight = UiTheme.MinTouch + 12f;
            panel.offsetMax = new Vector2(panel.offsetMax.x, BuildBarTop + rowHeight * (extraRow ? 3f : visible ? 2f : 1f));
            if (!visible) return;
            float optionsY = rowHeight * (extraRow ? 2f : 1f);
            _zoneLotOptions.offsetMin = new Vector2(6f, optionsY);
            _zoneLotOptions.offsetMax = new Vector2(-6f, optionsY + rowHeight - 6f);
            for (int i = 0; i < _zoneLotSizes.Length; i++)
            {
                _zoneLotSizes[i].interactable = i == 0 || CitySimulation.IsZoneLotSize(type, Density.Low, i + 1) ||
                    CitySimulation.IsZoneLotSize(type, Density.Medium, i + 1) || CitySimulation.IsZoneLotSize(type, Density.High, i + 1);
                _zoneLotSizes[i].image.color = _activeZoneLotSize == i + 1 ? UiTheme.Active : UiTheme.Button;
            }
            for (int i = 0; i < _zoneLotDensities.Length; i++)
            {
                _zoneLotDensities[i].interactable = _activeZoneLotSize > 1 &&
                    CitySimulation.IsZoneLotSize(type, (Density)i, _activeZoneLotSize);
                _zoneLotDensities[i].image.color = _activeZoneLotSize > 1 && _activeZoneLotDensity == (Density)i
                    ? UiTheme.Active : UiTheme.Button;
            }
        }

        private void PickLotSize(int size)
        {
            if (_activeZoneLotSize == size) return;
            _activeZoneLotSize = size;
            if (size > 1 && !CitySimulation.IsZoneLotSize(StrokeType, _activeZoneLotDensity, size))
                for (int i = 0; i < _zoneLotDensities.Length; i++)
                    if (CitySimulation.IsZoneLotSize(StrokeType, (Density)i, size))
                    {
                        _activeZoneLotDensity = (Density)i;
                        break;
                    }
            RefreshLotSelection();
        }

        private void PickLotDensity(Density density)
        {
            if (_activeZoneLotDensity == density || !CitySimulation.IsZoneLotSize(StrokeType, density, _activeZoneLotSize)) return;
            _activeZoneLotDensity = density;
            RefreshLotSelection();
        }

        private void RefreshLotSelection()
        {
            CancelGesture();
            _activeBuildingStyle = 0;
            RefreshBuildingStylePicker();
            ConfigureZoneBuildOverlay();
            RefreshHUD();
        }

        private void PickBuildingStyle(byte choice)
        {
            byte style = IsGrowableZoneTool && _activeZoneLotSize > 1
                ? BuildingStyleCatalog.ZoneLotStyleId(StrokeType, _activeZoneLotSize, choice) : choice;
            if (!IsZoneBuildTool(_activeTool) || style == _activeBuildingStyle) return;
            CancelGesture();
            _activeBuildingStyle = style;
            RefreshBuildingStylePicker();
        }

        private void ConfigureZoneBuildOverlay()
        {
            if (_worldV2 != null || !UsingDeepZoning || !ToolControlsVisible)
            {
                _overlays?.HideZoneBuild();
                return;
            }
            Color tint = _activeTool == BuildTool.Residential ? UiTheme.Residential :
                _activeTool == BuildTool.Commercial ? UiTheme.Commercial : UiTheme.Industrial;
            _overlays.ShowZoneBuild(StrokeType, ZoneBrushDepth, tint, UsingResidentialBrush ? _residentialDensity :
                IsGrowableZoneTool && _activeZoneLotSize > 1 ? _activeZoneLotDensity : (Density?)null);
        }
    }
}
