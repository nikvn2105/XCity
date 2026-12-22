using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Glass _buildingStylePicker;
        private VisualElement _buildingStyleHeader;
        private VisualElement _buildingStyleRow, _zoneDepthRow, _residentialDensityRow;
        private VisualElement _extraBuildingStyleRow;
        private Label _buildingPickerLabel;
        private readonly Button[] _residentialDensityButtons = new Button[4];
        private readonly Density?[] _zoneDensityV2 = new Density?[3];
        private readonly bool[] _zoneFillByToolV2 = new bool[3];
        private Density? _residentialDensity => _zoneDensityV2[0];

        private int ZoneToolIndexV2 => _activeTool == BuildTool.Commercial ? 1 : _activeTool == BuildTool.Industrial ? 2 : 0;
        private static string ZoneOptionKey(int index, string option) => $"xcity.zone.{index}.{option}";
        private bool FillZoneSideV2 => _zoneFillByToolV2[ZoneToolIndexV2];
        private Button _zoneFillV2;
        private readonly List<Button> _buildingStyleButtons = new List<Button>(4);
        private byte _activeBuildingStyle;
        private int _activeZoneLotSize = 1;
        private Density _activeZoneLotDensity;
        private VisualElement _zoneLotOptions;
        private readonly Button[] _zoneLotSizes = new Button[4];
        private readonly Button[] _zoneLotDensities = new Button[3];

        private bool UsingResidentialBrush => _activeTool == BuildTool.Residential;
        private bool UsingDeepZoning => IsZoneBuildTool(_activeTool) && _activeBuildingModel == BuildingModel.Default;
        private bool IsGrowableZoneTool => UsingDeepZoning && !UsingResidentialBrush && !_activeDeepZoning;

        private static bool IsZoneBuildTool(BuildTool tool) =>
            tool is BuildTool.Residential or BuildTool.Commercial or BuildTool.Industrial;

        private bool _starterSewage;
        private VisualElement _sewageSizeRow;
        private Button _sewageSmall, _sewageStandard;
        private bool UsingSewageTool => _activeTool == BuildTool.CivicService && _activeBuildingModel == BuildingModel.SewagePlant;

        private void PickSewageSize(bool starter)
        {
            if (!UsingSewageTool || _starterSewage == starter) return;
            CancelWorldGestureV2();
            _starterSewage = starter;
            RefreshBuildingStylePicker();
        }

        private bool BuildingStylePickerVisible => (IsZoneBuildTool(_activeTool) || UsingSewageTool) && !ViewingMap && ToolControlsVisible &&
            !BuildActionPanelOpen && !MainMenuOpen && !SettingsOpen && !BudgetOpen && !TrainBuilderOpen && !WorldMapOpen &&
            !GrowthOutlookOpen &&
            !_infoOpen;

        private void SyncBuildingStylePickerVisibility()
        {
            // Panels can open or close without changing the selected tool.
            if (BuildingStylePickerVisible != Shown(_buildingStylePicker)) RefreshBuildingStylePicker();
        }

        private void SetBuildingStylePickerShown(bool shown)
        {
            SetShown(_buildingStylePicker, shown);
            RefreshToolExitChipV2();
        }

        private void RefreshBuildingStylePicker()
        {
            if (!BuildingStylePickerVisible)
            {
                SetBuildingStylePickerShown(false);
                return;
            }

            if (_buildingStylePicker == null) CreateBuildingStylePicker();
            SetShown(_sewageSizeRow, UsingSewageTool);
            if (UsingSewageTool)
            {
                _buildingPickerLabel.text = UiText.SewageStation;
                SetShown(_buildingStyleRow, false);
                SetShown(_extraBuildingStyleRow, false);
                SetShown(_zoneDepthRow, false);
                SetShown(_zoneLotOptions, false);
                SetShown(_residentialDensityRow, false);
                SelectZoneChoice(_sewageSmall, _starterSewage);
                SelectZoneChoice(_sewageStandard, !_starterSewage);
                SetBuildingStylePickerShown(true);
                return;
            }
            CellType type = StrokeType;
            RefreshLotOptions(type);
            bool brush = UsingDeepZoning;
            _buildingPickerLabel.text = brush ? UiText.ZoneBrushControls : UiText.BuildingStylePicker;
            SetShown(_buildingStyleRow, !brush);
            SetShown(_zoneDepthRow, brush);
            SelectZoneChoice(_zoneFillV2, FillZoneSideV2);
            SetShown(_residentialDensityRow, false);
            if (brush)
            {
                SetShown(_zoneLotOptions, false);
                SetShown(_extraBuildingStyleRow, false);
                SetBuildingStylePickerShown(true);
                return;
            }

            bool large = IsGrowableZoneTool && _activeZoneLotSize > 1;
            Density density = large ? _activeZoneLotDensity :
                BuildingStyleCatalog.ChoiceDensity(new BuildingVisual { Type = type, Model = _activeBuildingModel });
            int count = large ? BuildingStyleCatalog.ZoneLotStyleCount(type, _activeZoneLotSize) :
                BuildingStyleCatalog.Count(type, _activeBuildingModel, density);
            bool extraRow = large && type == CellType.Industrial;
            SetShown(_extraBuildingStyleRow, extraRow);
            while (_buildingStyleButtons.Count <= count)
            {
                byte index = (byte)_buildingStyleButtons.Count;
                _buildingStyleButtons.Add(AddZoneChoice(_buildingStyleRow, "", () => PickBuildingStyle(index)));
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
                var button = _buildingStyleButtons[i];
                SetShown(button, i <= count);
                if (i > count) continue;
                var row = extraRow && i > BuildingStyleCatalog.LegacyZoneLotStyleCount
                    ? _extraBuildingStyleRow : _buildingStyleRow;
                if (button.parent != row) row.Add(button);
                button.text = i == 0 ? UiText.BuildingStyleAuto : large ? UiText.ZoneLotStyle(type, density, _activeZoneLotSize, i - 1) :
                    BuildingStyleCatalog.Name(type, _activeBuildingModel, density, i - 1);
                SelectZoneChoice(button, i == activeChoice);
            }
            SetBuildingStylePickerShown(true);
        }

        private void CreateBuildingStylePicker()
        {
            _buildingStylePicker = XUi.Panel();
            _buildingStylePicker.AddToClassList("x-zone-tools");
            _buildingStyleHeader = HudBox("x-zone-tools__header");
            _buildingPickerLabel = HudText(UiText.BuildingStylePicker, XUi.Caption, "x-zone-tools__title");
            _buildingStyleHeader.Add(_buildingPickerLabel);
            _buildingStylePicker.Add(_buildingStyleHeader);
            _sewageSizeRow = AddZoneRow(_buildingStylePicker);
            _sewageSmall = AddZoneChoice(_sewageSizeRow, UiText.StarterSewageSize, () => PickSewageSize(true));
            _sewageStandard = AddZoneChoice(_sewageSizeRow, UiText.StandardSewageSize, () => PickSewageSize(false));
            _buildingStyleRow = AddZoneRow(_buildingStylePicker);
            _extraBuildingStyleRow = AddZoneRow(_buildingStylePicker);
            _zoneDepthRow = AddZoneRow(_buildingStylePicker);
            _residentialDensityRow = AddZoneRow(_buildingStylePicker);
            _hud.Add(_buildingStylePicker);
            for (int i = 0; i < _zoneFillByToolV2.Length; i++)
            {
                _zoneFillByToolV2[i] = PlayerPrefs.GetInt(ZoneOptionKey(i, "fill"), 0) == 1;
                int density = PlayerPrefs.GetInt(ZoneOptionKey(i, "density"), -1);
                _zoneDensityV2[i] = density is >= 0 and <= 2 ? (Density?)density : null;
            }
            _zoneFillV2 = AddZoneChoice(_zoneDepthRow, UiText.ZoneFillSide, () =>
            {
                int index = ZoneToolIndexV2;
                _zoneFillByToolV2[index] = !FillZoneSideV2;
                SaveZoneOption(index, "fill", FillZoneSideV2 ? 1 : 0);
            });
            for (int i = 0; i < _residentialDensityButtons.Length; i++)
            {
                Density? density = i == 0 ? (Density?)null : (Density)(i - 1);
                string label = i == 0 ? UiText.BuildingStyleAuto : UiText.ZoneLotDensities[i - 1];
                var button = AddZoneChoice(_residentialDensityRow, label, () =>
                {
                    int index = ZoneToolIndexV2;
                    if (_zoneDensityV2[index] == density) return;
                    _zoneDensityV2[index] = density;
                    SaveZoneOption(index, "density", (int?)density ?? -1);
                });
                _residentialDensityButtons[i] = button;
            }
            _zoneLotOptions = AddZoneRow(_buildingStylePicker);
            var sizes = AddZoneRow(_zoneLotOptions);
            var densities = AddZoneRow(_zoneLotOptions);
            for (int i = 0; i < _zoneLotSizes.Length; i++)
            {
                int size = i + 1;
                _zoneLotSizes[i] = AddZoneChoice(sizes, UiText.ZoneLotSize(size), () => PickLotSize(size));
            }
            for (int i = 0; i < _zoneLotDensities.Length; i++)
            {
                Density density = (Density)i;
                _zoneLotDensities[i] = AddZoneChoice(densities, UiText.ZoneLotDensities[i], () => PickLotDensity(density));
            }
        }

        private static VisualElement AddZoneRow(VisualElement parent)
        {
            var row = HudBox("x-zone-tools__row");
            parent.Add(row);
            return row;
        }

        private static Button AddZoneChoice(VisualElement row, string label, System.Action choose)
        {
            var button = XUi.Button(label, choose, ButtonKind.Secondary);
            row.Add(button);
            return button;
        }

        private static void SelectZoneChoice(Button button, bool selected) =>
            button.EnableInClassList("x-zone-tools__choice--selected", selected);

        private void RefreshLotOptions(CellType type)
        {
            bool visible = IsGrowableZoneTool;
            SetShown(_zoneLotOptions, visible);
            if (!visible) return;
            for (int i = 0; i < _zoneLotSizes.Length; i++)
            {
                _zoneLotSizes[i].SetEnabled(i == 0 || CityBuildRules.IsZoneLotSize(type, Density.Low, i + 1) ||
                    CityBuildRules.IsZoneLotSize(type, Density.Medium, i + 1) || CityBuildRules.IsZoneLotSize(type, Density.High, i + 1));
                SelectZoneChoice(_zoneLotSizes[i], _activeZoneLotSize == i + 1);
            }
            for (int i = 0; i < _zoneLotDensities.Length; i++)
            {
                _zoneLotDensities[i].SetEnabled(_activeZoneLotSize > 1 &&
                    CityBuildRules.IsZoneLotSize(type, (Density)i, _activeZoneLotSize));
                SelectZoneChoice(_zoneLotDensities[i], _activeZoneLotSize > 1 && _activeZoneLotDensity == (Density)i);
            }
        }

        private void PickLotSize(int size)
        {
            if (_activeZoneLotSize == size) return;
            _activeZoneLotSize = size;
            if (size > 1 && !CityBuildRules.IsZoneLotSize(StrokeType, _activeZoneLotDensity, size))
                for (int i = 0; i < _zoneLotDensities.Length; i++)
                    if (CityBuildRules.IsZoneLotSize(StrokeType, (Density)i, size))
                    {
                        _activeZoneLotDensity = (Density)i;
                        break;
                    }
            RefreshLotSelection();
        }

        private void PickLotDensity(Density density)
        {
            if (_activeZoneLotDensity == density || !CityBuildRules.IsZoneLotSize(StrokeType, density, _activeZoneLotSize)) return;
            _activeZoneLotDensity = density;
            RefreshLotSelection();
        }

        private void RefreshLotSelection()
        {
            CancelGesture();
            _activeBuildingStyle = 0;
            RefreshBuildingStylePicker();
            RefreshHUD();
        }

        private void SaveZoneOption(int index, string option, int value)
        {
            if (_previewOutput == null)
            {
                PlayerPrefs.SetInt(ZoneOptionKey(index, option), value);
                PlayerPrefs.Save();
            }
            RefreshLotSelection();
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
    }
}
