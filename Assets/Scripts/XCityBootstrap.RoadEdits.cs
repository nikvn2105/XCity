using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private RectTransform _roadEditPanel;
        private Vector2Int _roadEditCell;
        private readonly RectTransform[] _roadEditApproachRows = new RectTransform[4];
        private Button _roadEditBusBay;
        private Text _roadEditBusBayLabel;
        private int _roadEditBusStopVersion = -1;
        private readonly Button[] _roadEditMarkings = new Button[3], _roadEditSplits = new Button[3];
        private readonly Button[] _roadEditLeft = new Button[4], _roadEditUTurn = new Button[4];
        private Button _roadEditCrosswalk, _roadEditWidenSidewalk;
        private RectTransform _roadEditSignalRow;
        private CitySimulation _roadEditCity;
        private int _roadEditVersion, _shownRoadSplit;

        private void OpenRoadEdit(Vector2Int cell)
        {
            var tile = _city.GetCell(cell.x, cell.y);
            if (tile.Type != CellType.Road)
            {
                CloseRoadEdit();
                ShowToast(UiText.RoadEditUnsupported, UiTheme.Warning, UiIcon.Road);
                return;
            }
            if (_roadEditPanel == null) CreateRoadEditPanel();
            _roadEditCity = _city;
            _roadEditCell = cell;
            _roadEditVersion = -1;
            _roadEditPanel.gameObject.SetActive(true);
            RefreshRoadEdit();
        }

        private void CloseRoadEdit()
        {
            if (_roadEditPanel != null) _roadEditPanel.gameObject.SetActive(false);
            _roadEditCity = null;
        }

        private void CreateRoadEditPanel()
        {
            _roadEditPanel = BuildRect(_safeAreaRoot, "RoadEdit", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-352f, -208f), new Vector2(-12f, 208f));
            _roadEditPanel.SetAsLastSibling();
            var image = _roadEditPanel.gameObject.AddComponent<Image>();
            image.color = UiTheme.PanelSolid;
            UiTheme.Float(image);

            var layout = _roadEditPanel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 10, 10);
            layout.spacing = 4f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.childAlignment = TextAnchor.UpperCenter;

            var header = Row("Header");
            AddLabel(header, UiText.RoadEdit, UiTheme.BodySize);
            Control(header, UiText.Close, CloseRoadEdit);
            var markings = Row("Markings");
            _roadEditMarkings[0] = Control(markings, UiText.RoadEditAuto, () => ChooseMarking(0));
            _roadEditMarkings[1] = Control(markings, UiText.RoadEditSolid, () => ChooseMarking(RoadEditRules.Solid));
            _roadEditMarkings[2] = Control(markings, UiText.RoadEditDashed, () => ChooseMarking(RoadEditRules.Dashed));
            _roadEditBusBay = Control(Row("BusBay"), UiText.RoadEditBusBayOn, () => ToggleRoadEdit(RoadEditRules.DisableBusBay));
            _roadEditBusBayLabel = _roadEditBusBay.GetComponentInChildren<Text>();
            _roadEditCrosswalk = Control(Row("Crosswalk"), UiText.RoadEditCrosswalk, () => ToggleRoadEdit(RoadEditRules.Crosswalk));
            _roadEditWidenSidewalk = Control(Row("WidenSidewalk"), UiText.SidewalkWiden, BeginSidewalkWidening);
            for (int heading = 0; heading < 4; heading++)
            {
                int left = RoadEditRules.LeftBan(heading), uturn = RoadEditRules.UTurnBan(heading);
                var row = _roadEditApproachRows[heading] = Row("Approach");
                AddLabel(row, UiText.RoadEditApproaches[heading], UiTheme.TinySize);
                _roadEditLeft[heading] = Control(row, UiText.RoadEditLeft, () => ToggleRoadEdit(left));
                _roadEditUTurn[heading] = Control(row, UiText.RoadEditUTurn, () => ToggleRoadEdit(uturn));
            }
            _roadEditSignalRow = Row("Signal");
            AddLabel(_roadEditSignalRow, UiText.RoadEditSignalSplit, UiTheme.TinySize);
            for (int i = 0; i < _roadEditSplits.Length; i++)
            {
                int split = i;
                _roadEditSplits[i] = Control(_roadEditSignalRow, UiText.RoadEditSplits[i], () =>
                {
                    if (_roadEditCity == _city && _city.TrySetSignalSplit(_roadEditCell.x, _roadEditCell.y, split))
                        FinishRoadEdit();
                });
            }

            RectTransform Row(string name)
            {
                var row = BuildRect(_roadEditPanel, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                var horizontal = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                horizontal.spacing = 4f;
                horizontal.childForceExpandWidth = true;
                horizontal.childForceExpandHeight = true;
                var element = row.gameObject.AddComponent<LayoutElement>();
                element.minHeight = UiTheme.MinTouch;
                return row;
            }

            void AddLabel(Transform row, string value, int size)
            {
                var label = BuildLabel(row, value, size, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                var element = label.gameObject.AddComponent<LayoutElement>();
                element.minWidth = 92f;
            }

            Button Control(Transform row, string label, UnityEngine.Events.UnityAction handler)
            {
                var button = BuildButton(row, "Choice", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                button.gameObject.AddComponent<LayoutElement>().minWidth = UiTheme.MinTouch;
                UiTheme.Round((Image)button.targetGraphic, outline: false);
                BuildLabel(button.transform, label, UiTheme.TinySize, Vector2.zero, Vector2.one,
                    new Vector2(4f, 0f), new Vector2(-4f, 0f));
                button.onClick.AddListener(handler);
                return button;
            }
        }

        private void ChooseMarking(int marking)
        {
            if (_roadEditCity != _city) return;
            var (x, z) = (_roadEditCell.x, _roadEditCell.y);
            if (_city.TrySetRoadMarking(x, z, marking)) FinishRoadEdit();
        }

        private void ToggleRoadEdit(int flag)
        {
            if (_roadEditCity != _city) return;
            var (x, z) = (_roadEditCell.x, _roadEditCell.y);
            if (_city.TrySetRoadEdit(x, z, _city.Roads.GetEdit(x, z) ^ flag)) FinishRoadEdit();
        }

        private void FinishRoadEdit()
        {
            _cityDirty = true;
            _audio?.PlayBuild();
            RefreshHUD();
        }

        private void RefreshRoadEdit()
        {
            if (_roadEditPanel == null || !_roadEditPanel.gameObject.activeSelf) return;
            var (x, z) = (_roadEditCell.x, _roadEditCell.y);
            if (_roadEditCity != _city || _city.GetCell(x, z).Type != CellType.Road)
            {
                CloseRoadEdit();
                return;
            }
            int anchor = _city.TrafficLightAnchor(x, z);
            int split = anchor < 0 ? -1 : _city.GetSignalSplit(anchor);
            if (_roadEditVersion == _city.Roads.Version && _shownRoadSplit == split &&
                _roadEditBusStopVersion == _city.BusStopVersion) return;
            _roadEditBusStopVersion = _city.BusStopVersion;
            _roadEditVersion = _city.Roads.Version;
            _shownRoadSplit = split;
            int flags = _city.Roads.GetEdit(x, z);
            int marking = _city.RoadMarkingAt(x, z);
            for (int i = 0; i < _roadEditMarkings.Length; i++) Paint(_roadEditMarkings[i], i == marking);
            _roadEditCrosswalk.transform.parent.gameObject.SetActive(_city.CanMarkCrosswalk(x, z));
            bool bayEnabled = (flags & RoadEditRules.DisableBusBay) == 0;
            _roadEditBusBay.transform.parent.gameObject.SetActive(
                _city.BusBaySide(x, z, ignoreDisabled: true) != RoadConnections.None);
            _roadEditBusBayLabel.text = bayEnabled ? UiText.RoadEditBusBayOn : UiText.RoadEditBusBayOff;
            Paint(_roadEditBusBay, bayEnabled);
            Paint(_roadEditCrosswalk, (flags & RoadEditRules.Crosswalk) != 0);
            _roadEditWidenSidewalk.transform.parent.gameObject.SetActive(_city.CanWidenSidewalk(x, z));
            bool junction = _city.Roads.IsJunction(x, z);
            for (int heading = 0; heading < 4; heading++)
            {
                _roadEditApproachRows[heading].gameObject.SetActive(junction && _city.Roads.HasVehicleApproach(x, z, heading));
                Paint(_roadEditLeft[heading], (flags & RoadEditRules.LeftBan(heading)) != 0);
                Paint(_roadEditUTurn[heading], (flags & RoadEditRules.UTurnBan(heading)) != 0);
            }
            _roadEditSignalRow.gameObject.SetActive(anchor >= 0);
            if (anchor >= 0)
                for (int i = 0; i < _roadEditSplits.Length; i++) Paint(_roadEditSplits[i], i == split);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_roadEditPanel);
            var size = _roadEditPanel.sizeDelta;
            size.y = LayoutUtility.GetPreferredHeight(_roadEditPanel);
            _roadEditPanel.sizeDelta = size;

            static void Paint(Button button, bool active) => button.targetGraphic.color = active ? UiTheme.Active : UiTheme.Button;
        }
    }
}
