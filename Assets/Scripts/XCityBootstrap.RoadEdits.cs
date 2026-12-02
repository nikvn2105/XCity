using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private RectTransform _roadEditPanel;
        private ScrollRect _roadEditScroll;
        private Text _roadEditCount, _roadEditNotice, _roadEditMarkingReason, _roadUpgradeNote;
        private Button _roadUpgradeStreet, _roadUpgradeBoulevard;
        private RoadType _roadUpgradeType;
        private int _shownRoadUpgradeVersion;
        private readonly RectTransform[] _roadEditApproachRows = new RectTransform[4];
        private RoadEditToggle _roadEditBusBay, _roadEditCrosswalk, _roadEditWidenSidewalk;
        private readonly Button[] _roadEditMarkings = new Button[3], _roadEditSplits = new Button[3];
        private readonly RoadEditToggle[] _roadEditLeft = new RoadEditToggle[4], _roadEditUTurn = new RoadEditToggle[4];
        private RectTransform _roadEditSignalRow;
        private Text _roadEditSignalReason;
        private CitySimulation _roadEditCity;
        private int _roadEditVersion = -1, _roadEditBusStopVersion, _roadEditLightVersion, _shownRoadSplit;
        private readonly RoadEditOptionState[] _roadEditOptions = new RoadEditOptionState[RoadEditRules.DisableBusBay + 1];
        private RoadEditSelection _roadEditSelection = new RoadEditSelection(), _roadEditStroke = new RoadEditSelection();
        private bool _roadEditSweeping;
        private int _roadEditHighlightTopology = -1, _roadEditHighlightTerrain = -1;
        private Mesh _roadEditHighlight;
        private MeshRenderer _roadEditHighlightRenderer;
        private readonly MeshBuilder _roadEditHighlightBuilder = new MeshBuilder();

        private readonly struct RoadEditToggle
        {
            internal readonly RectTransform Root;
            internal readonly Button Button;
            internal readonly Text Label, Note;

            internal RoadEditToggle(RectTransform root, Button button, Text label, Text note)
            {
                Root = root;
                Button = button;
                Label = label;
                Note = note;
            }
        }

        private bool BeginRoadEditSweep(Vector2 pointer)
        {
            if (!TryGetCell(pointer, out var cell) || _city.GetCell(cell.x, cell.y).Type != CellType.Road) return false;
            if (_pickedOverpassUpper && !_city.GetCell(cell.x, cell.y).IsBridge)
            {
                CloseRoadEdit();
                ShowToast(UiText.OverpassTopEditing, UiTheme.Warning, UiIcon.Road);
                _isDragging = false;
                return false;
            }
            _roadEditStroke.Clear();
            _roadEditStroke.Visit(_city, CitySimulation.CellIndex(cell.x, cell.y));
            _roadEditSweeping = true;
            if (_roadEditPanel != null) _roadEditPanel.gameObject.SetActive(false);
            DrawRoadEditSelection(_roadEditStroke);
            return true;
        }

        private void ContinueRoadEditSweep(Vector2 pointer)
        {
            int before = _roadEditStroke.Targets.Count;
            float step = Mathf.Max(2f, Screen.height * (5f / 720f));
            int samples = Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(pointer, _lastPointerPos) / step), 1, 128);
            for (int i = 1; i <= samples; i++)
            {
                Vector2 sample = Vector2.Lerp(_lastPointerPos, pointer, i / (float)samples);
                bool hit = TryGetCell(sample, out var cell);
                if (hit && _pickedOverpassUpper && !_city.GetCell(cell.x, cell.y).IsBridge) hit = false;
                _roadEditStroke.Visit(_city, hit ? CitySimulation.CellIndex(cell.x, cell.y) : -1);
            }
            if (before != _roadEditStroke.Targets.Count) DrawRoadEditSelection(_roadEditStroke);
        }

        private void EndRoadEditSweep()
        {
            _roadEditSweeping = false;
            (_roadEditSelection, _roadEditStroke) = (_roadEditStroke, _roadEditSelection);
            _roadEditStroke.Clear();
            if (_roadEditPanel == null) CreateRoadEditPanel();
            _roadEditCity = _city;
            _roadEditVersion = -1;
            _roadEditPanel.gameObject.SetActive(true);
            RefreshRoadEdit();
            _roadEditScroll.StopMovement();
            _roadEditScroll.content.anchoredPosition = Vector2.zero;
        }

        private void CancelRoadEditSweep()
        {
            if (!_roadEditSweeping) return;
            _roadEditSweeping = false;
            _roadEditStroke.Clear();
            if (_roadEditCity == _city) _roadEditPanel.gameObject.SetActive(true);
            DrawRoadEditSelection(_roadEditSelection);
        }

        private void CloseRoadEdit()
        {
            _infoRoadEditReturn = null;
            _roadEditSweeping = false;
            _roadEditStroke.Clear();
            _roadEditSelection.Clear();
            if (_roadEditPanel != null) _roadEditPanel.gameObject.SetActive(false);
            if (_roadEditHighlightRenderer != null) _roadEditHighlightRenderer.enabled = false;
            _roadEditCity = null;
        }

        private void DrawRoadEditSelection(RoadEditSelection selection)
        {
            _roadEditHighlightTerrain = _city.TerrainVersion;
            _roadEditHighlightTopology = _city.Roads.TopologyVersion;
            if (selection.Targets.Count == 0)
            {
                if (_roadEditHighlightRenderer != null) _roadEditHighlightRenderer.enabled = false;
                return;
            }

            if (_roadEditHighlight == null)
            {
                var go = new GameObject("RoadEditSelection");
                go.transform.SetParent(transform, false);
                _roadEditHighlight = new Mesh { name = "RoadEditSelection" };
                _roadEditHighlight.MarkDynamic();
                go.AddComponent<MeshFilter>().sharedMesh = _roadEditHighlight;
                _roadEditHighlightRenderer = go.AddComponent<MeshRenderer>();
                _roadEditHighlightRenderer.sharedMaterial = BusPreviewMaterial();
                _roadEditHighlightRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            _roadEditHighlightBuilder.Clear();
            Color32 color = UiTheme.MapTeal;
            foreach (var target in selection.Targets)
            {
                int x = target.Index / GridSize, z = target.Index % GridSize;
                if (_city.GetCell(x, z).Type != CellType.Road) continue;
                var tile = new Vector2Int(x, z);
                _roadEditHighlightBuilder.AddQuad(Corner(.11f, .11f), Corner(.11f, .89f),
                    Corner(.89f, .89f), Corner(.89f, .11f), Vector3.up, color);

                Vector3 Corner(float u, float v)
                {
                    var point = new Vector3((x + u) * CellSize, .32f, (z + v) * CellSize);
                    var tangent = Vector3.forward;
                    CityChunkRenderer.ApplyRoadGrade(_city, tile, CellSize, ref point, ref tangent);
                    return point;
                }
            }
            _roadEditHighlightBuilder.ApplyTo(_roadEditHighlight);
            _roadEditHighlightRenderer.enabled = true;
        }

        private void CreateRoadEditPanel()
        {
            _roadEditPanel = BuildRect(_safeAreaRoot, "RoadEdit", new Vector2(1f, 0f), Vector2.one,
                new Vector2(-372f, 100f), new Vector2(-12f, -82f));
            _roadEditPanel.SetAsLastSibling();
            var image = _roadEditPanel.gameObject.AddComponent<Image>();
            image.color = UiTheme.PanelSolid;
            UiTheme.Float(image);

            var header = Row(_roadEditPanel, "Header");
            PlaceHeader(header, -10f);
            AddLabel(header, UiText.RoadEdit, UiTheme.BodySize);
            Control(header, UiText.Close, CloseRoadEditPanel);
            var selection = Row(_roadEditPanel, "Selection");
            PlaceHeader(selection, -10f - UiTheme.MinTouch - 4f);
            _roadEditCount = AddLabel(selection, "", UiTheme.SmallSize);
            Control(selection, UiText.RoadEditClear, CloseRoadEdit);
            float noteTop = -10f - 2 * (UiTheme.MinTouch + 4f);
            _roadEditNotice = AddNote(_roadEditPanel);
            var notice = _roadEditNotice.rectTransform;
            notice.anchorMin = new Vector2(0, 1);
            notice.anchorMax = Vector2.one;
            notice.offsetMin = new Vector2(12f, noteTop - 22f);
            notice.offsetMax = new Vector2(-12f, noteTop);

            var viewport = BuildRect(_roadEditPanel, "RoadEditViewport", Vector2.zero, Vector2.one,
                new Vector2(12f, 10f), new Vector2(-12f, noteTop - 24f));
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            _roadEditScroll = viewport.gameObject.AddComponent<ScrollRect>();
            _roadEditScroll.viewport = viewport;
            _roadEditScroll.horizontal = false;
            _roadEditScroll.movementType = ScrollRect.MovementType.Clamped;
            var content = CreateInspectorContent(viewport, "RoadEditOptions");
            _roadEditScroll.content = content;

            AddLabel(content, UiText.RoadUpgradeTitle, UiTheme.SmallSize);
            var upgrade = Row(content, "RoadUpgrade");
            _roadUpgradeStreet = Control(upgrade, UiText.RoadName(RoadType.Street), () => PreviewRoadUpgrade(RoadType.Street));
            _roadUpgradeBoulevard = Control(upgrade, UiText.RoadName(RoadType.Boulevard), () => PreviewRoadUpgrade(RoadType.Boulevard));
            _roadUpgradeNote = AddNote(content);
            AddLabel(content, UiText.RoadEditMarking, UiTheme.SmallSize);
            var markings = Row(content, "Markings");
            _roadEditMarkings[0] = Control(markings, UiText.RoadEditAuto, () => ApplyRoadEdit(RoadEditRules.MarkingMask, 0));
            _roadEditMarkings[1] = Control(markings, UiText.RoadEditSolid, () => ApplyRoadEdit(RoadEditRules.MarkingMask, RoadEditRules.Solid));
            _roadEditMarkings[2] = Control(markings, UiText.RoadEditDashed, () => ApplyRoadEdit(RoadEditRules.MarkingMask, RoadEditRules.Dashed));
            _roadEditMarkingReason = AddNote(content);
            _roadEditBusBay = ToggleControl(content, "BusBay", UiText.RoadEditBusBayOn, RoadEditRules.DisableBusBay);
            _roadEditCrosswalk = ToggleControl(content, "Crosswalk", UiText.RoadEditCrosswalk, RoadEditRules.Crosswalk);
            _roadEditWidenSidewalk = NotedControl(content, "WidenSidewalk", UiText.SidewalkWiden, BeginSidewalkWidening);
            for (int heading = 0; heading < 4; heading++)
            {
                var row = _roadEditApproachRows[heading] = Row(content, "Approach");
                AddLabel(row, UiText.RoadEditApproaches[heading], UiTheme.TinySize);
                _roadEditLeft[heading] = ToggleControl(row, "LeftTurn", UiText.RoadEditLeft, RoadEditRules.LeftBan(heading));
                _roadEditUTurn[heading] = ToggleControl(row, "UTurn", UiText.RoadEditUTurn, RoadEditRules.UTurnBan(heading));
            }

            _roadEditSignalRow = Row(content, "Signal");
            AddLabel(_roadEditSignalRow, UiText.RoadEditSignalSplit, UiTheme.TinySize);
            for (int i = 0; i < _roadEditSplits.Length; i++)
            {
                int split = i;
                _roadEditSplits[i] = Control(_roadEditSignalRow, UiText.RoadEditSplits[i], () => ApplyRoadEdit(CitySimulation.SignalRoadEdit, split));
            }
            _roadEditSignalReason = AddNote(content);

            static void PlaceHeader(RectTransform row, float top)
            {
                row.anchorMin = new Vector2(0, 1);
                row.anchorMax = Vector2.one;
                row.offsetMin = new Vector2(12f, top - UiTheme.MinTouch);
                row.offsetMax = new Vector2(-12f, top);
            }

            static RectTransform Row(Transform parent, string name)
            {
                var row = BuildRect(parent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                var horizontal = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                horizontal.spacing = 4f;
                horizontal.childControlWidth = horizontal.childControlHeight = true;
                horizontal.childForceExpandWidth = horizontal.childForceExpandHeight = true;
                row.gameObject.AddComponent<LayoutElement>().minHeight = UiTheme.MinTouch;
                return row;
            }

            static Text AddLabel(Transform row, string value, int size)
            {
                var label = BuildLabel(row, value, size, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                label.gameObject.AddComponent<LayoutElement>().minWidth = 74f;
                return label;
            }

            static Text AddNote(Transform parent)
            {
                var label = BuildLabel(parent, "", UiTheme.TinySize - 2, Vector2.zero, Vector2.one,
                    Vector2.zero, Vector2.zero, TextAnchor.UpperLeft);
                label.resizeTextForBestFit = false;
                label.color = UiTheme.TextSoft;
                return label;
            }

            RoadEditToggle ToggleControl(Transform row, string name, string label, int option) =>
                NotedControl(row, name, label, () => ApplyRoadEdit(option, _roadEditOptions[option].Value ^ option));

            static RoadEditToggle NotedControl(Transform row, string name, string label, UnityEngine.Events.UnityAction click)
            {
                var root = BuildRect(row, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                var stack = root.gameObject.AddComponent<VerticalLayoutGroup>();
                stack.spacing = 3f;
                stack.childControlWidth = stack.childControlHeight = stack.childForceExpandWidth = true;
                stack.childForceExpandHeight = false;
                var width = root.gameObject.AddComponent<LayoutElement>();
                width.minWidth = UiTheme.MinTouch;
                width.preferredWidth = UiTheme.MinTouch;
                var button = Control(root, label, click);
                var note = AddNote(root);
                note.alignment = TextAnchor.UpperCenter;
                return new RoadEditToggle(root, button, button.GetComponentInChildren<Text>(), note);
            }

            static Button Control(Transform row, string label, UnityEngine.Events.UnityAction handler)
            {
                var button = BuildButton(row, "Choice", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                var size = button.gameObject.AddComponent<LayoutElement>();
                size.minWidth = UiTheme.MinTouch;
                size.minHeight = size.preferredHeight = UiTheme.MinTouch;
                UiTheme.Round(button.image, outline: false);
                BuildLabel(button.transform, label, UiTheme.TinySize, Vector2.zero, Vector2.one,
                    new Vector2(4f, 0f), new Vector2(-4f, 0f));
                button.onClick.AddListener(handler);
                return button;
            }
        }

        private void PreviewRoadUpgrade(RoadType type)
        {
            if (_roadEditCity != _city) return;
            _roadUpgradeType = type;
            StageBuild(PendingBuild.RoadUpgrade);
        }

        private bool ApplyReviewedRoadUpgrade(int cost)
        {
            var targets = _roadEditSelection.Targets;
            if (!_city.TryApplyRoadUpgrade(targets, _roadUpgradeType, cost)) return false;
            _roadEditSelection.RefreshTargets(_city);
            _roadEditVersion = -1;
            return true;
        }

        private void ApplyRoadEdit(int option, int value)
        {
            if (_roadEditCity != _city) return;
            bool applied = _city.TryApplyRoadEdit(_roadEditSelection.Targets, option, value, _roadEditOptions[option], out var status);
            _roadEditVersion = -1;
            if (applied)
            {
                _cityDirty = true;
                _audio?.PlayBuild();
                RefreshHUD();
            }
            else
            {
                RefreshRoadEdit();
                if (status == RoadEditStatus.Changed)
                    SetRoadEditNote(_roadEditNotice, UiText.RoadEditSelectionChanged);
            }
        }

        private void RefreshRoadEdit()
        {
            if (_roadEditPanel == null || !_roadEditPanel.gameObject.activeSelf) return;
            if (_roadEditCity != _city)
            {
                CloseRoadEdit();
                return;
            }
            if (_roadEditHighlightTopology != _city.Roads.TopologyVersion || _roadEditHighlightTerrain != _city.TerrainVersion)
                DrawRoadEditSelection(_roadEditSelection);

            var targets = _roadEditSelection.Targets;
            int first = targets[0].Index;
            int anchor = _city.TrafficLightAnchor(first / GridSize, first % GridSize);
            int split = anchor < 0 ? -1 : _city.GetSignalSplit(anchor);
            int lights = _city.TrafficLightVersion;
            if (_roadEditVersion == _city.Roads.Version && _roadEditBusStopVersion == _city.BusStopVersion &&
                _roadEditLightVersion == lights && _shownRoadSplit == split &&
                _shownRoadUpgradeVersion == _city.RoadUpgradeVersion) return;
            _roadEditVersion = _city.Roads.Version;
            _roadEditBusStopVersion = _city.BusStopVersion;
            _roadEditLightVersion = lights;
            _shownRoadSplit = split;
            _shownRoadUpgradeVersion = _city.RoadUpgradeVersion;

            bool batch = targets.Count > 1, current = _city.RoadEditTargetsCurrent(targets);
            _roadEditCount.text = UiText.RoadEditCount(targets.Count);
            SetRoadEditNote(_roadEditNotice, current ? "" : UiText.RoadEditSelectionChanged);
            RoadUpgradeIssue street = _city.QuoteRoadUpgrade(targets, RoadType.Street, out _);
            RoadUpgradeIssue boulevard = _city.QuoteRoadUpgrade(targets, RoadType.Boulevard, out _);
            Paint(_roadUpgradeStreet, UpgradeStyle(street), false);
            Paint(_roadUpgradeBoulevard, UpgradeStyle(boulevard), false);
            SetRoadEditNote(_roadUpgradeNote, street == RoadUpgradeIssue.Unsupported ? UiText.RoadUpgradeMessage(street) : "");
            var marking = Inspect(RoadEditRules.MarkingMask);
            for (int i = 0; i < _roadEditMarkings.Length; i++) Paint(_roadEditMarkings[i], marking, i == marking.Value);
            SetRoadEditNote(_roadEditMarkingReason, UiText.RoadEditReason(marking.Status, marking: true));

            var bay = Inspect(RoadEditRules.DisableBusBay);
            bool bayEnabled = bay.Value == 0;
            string bayLabel = bay.Status != RoadEditStatus.Ready ? UiText.RoadEditBusBay :
                bayEnabled ? UiText.RoadEditBusBayOn : UiText.RoadEditBusBayOff;
            ShowToggle(_roadEditBusBay, bay, bayLabel, bayEnabled);
            _roadEditBusBay.Root.gameObject.SetActive(batch || bay.Status == RoadEditStatus.Ready);
            var crosswalk = Inspect(RoadEditRules.Crosswalk);
            ShowToggle(_roadEditCrosswalk, crosswalk, UiText.RoadEditCrosswalk, crosswalk.Value != 0);
            _roadEditCrosswalk.Root.gameObject.SetActive(batch || crosswalk.Status == RoadEditStatus.Ready);

            bool canWiden = !batch && current && _city.CanWidenSidewalk(first / GridSize, first % GridSize);
            _roadEditWidenSidewalk.Root.gameObject.SetActive(batch || canWiden);
            Paint(_roadEditWidenSidewalk.Button,
                new RoadEditOptionState(canWiden ? RoadEditStatus.Ready : RoadEditStatus.Unsupported), false);
            SetRoadEditNote(_roadEditWidenSidewalk.Note, batch ? UiText.SidewalkWidenSingle : "");

            for (int heading = 0; heading < 4; heading++)
            {
                var left = Inspect(RoadEditRules.LeftBan(heading));
                var uturn = Inspect(RoadEditRules.UTurnBan(heading));
                _roadEditApproachRows[heading].gameObject.SetActive(batch || left.Status == RoadEditStatus.Ready);
                ShowToggle(_roadEditLeft[heading], left, UiText.RoadEditLeft, left.Value != 0);
                ShowToggle(_roadEditUTurn[heading], uturn, UiText.RoadEditUTurn, uturn.Value != 0);
            }

            var signal = Inspect(CitySimulation.SignalRoadEdit);
            _roadEditSignalRow.gameObject.SetActive(batch || signal.Status == RoadEditStatus.Ready);
            for (int i = 0; i < _roadEditSplits.Length; i++) Paint(_roadEditSplits[i], signal, i == signal.Value);
            SetRoadEditNote(_roadEditSignalReason, signal.Status == RoadEditStatus.Ready
                ? UiText.SignalApproachCosts(TrafficLightRules.WaitDecitiles(anchor / GridSize, anchor % GridSize), split)
                : batch ? UiText.RoadEditReason(signal.Status) : "");
            LayoutRebuilder.ForceRebuildLayoutImmediate(_roadEditScroll.content);

            RoadEditOptionState Inspect(int option)
            {
                var state = current ? _city.InspectCurrentRoadEdit(targets, option) : new RoadEditOptionState(RoadEditStatus.Changed);
                _roadEditOptions[option] = state;
                return state;
            }
        }

        private static RoadEditOptionState UpgradeStyle(RoadUpgradeIssue issue) =>
            new RoadEditOptionState(issue is RoadUpgradeIssue.None or RoadUpgradeIssue.Funds
                ? RoadEditStatus.Ready : RoadEditStatus.Unsupported);

        private static void SetRoadEditNote(Text label, string text)
        {
            label.text = text;
            label.gameObject.SetActive(text.Length != 0);
        }

        private static void ShowToggle(RoadEditToggle toggle, RoadEditOptionState state, string label, bool active)
        {
            Paint(toggle.Button, state, active);
            toggle.Label.text = label;
            SetRoadEditNote(toggle.Note, UiText.RoadEditReason(state.Status));
        }

        private static void Paint(Button button, RoadEditOptionState state, bool active)
        {
            bool enabled = state.Status == RoadEditStatus.Ready;
            button.interactable = enabled;
            button.targetGraphic.color = !enabled ? UiTheme.ButtonLocked : active ? UiTheme.Active : UiTheme.Button;
        }
    }
}
