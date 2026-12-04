using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const float DistrictLabelDistance = 280f;
        private List<int> _districtStroke;
        private bool[] _districtStrokeMask;
        private Vector2Int? _districtLastSample;
        private bool _districtStrokeActive, _districtEraser;
        private int _districtSelection, _districtBrush = 1, _districtStrokeTarget;
        private int _districtPolicyRevision = -1;
        private int _districtPanelRevision = -1, _districtLabelRevision = -1, _districtLabelTerrain = -1;
        private RectTransform _districtPanel, _districtDialog, _districtLabelLayer;
        private readonly Button[] _districtRows = new Button[CitySimulation.MaxDistricts + 1];
        private readonly Image[] _districtSwatches = new Image[CitySimulation.MaxDistricts + 1];
        private readonly Text[,] _districtPolicyBadges = new Text[CitySimulation.MaxDistricts + 1, 2];
        private readonly Text[] _districtRowNames = new Text[CitySimulation.MaxDistricts + 1];
        private readonly Text[] _districtLabels = new Text[CitySimulation.MaxDistricts + 1];
        private readonly Vector3[] _districtLabelPositions = new Vector3[CitySimulation.MaxDistricts + 1];
        private readonly bool[] _districtHasLabel = new bool[CitySimulation.MaxDistricts + 1];
        private readonly Button[] _districtBrushButtons = new Button[3];
        private readonly Button[] _districtEditButtons = new Button[3];
        private Button _districtNewButton, _districtPaintButton, _districtEraseButton;
        private InputField _districtNameInput;
        private Text _districtDialogTitle;
        private RectTransform _districtRenameRow, _districtDeleteRow, _districtColorGrid;
        private int _districtDialogId;

        private void OpenDistrictTool()
        {
            if (_worldV2 != null)
            {
                ShowToast("Kéo theo ranh giới quận rồi thả để khép đa giác.", UiTheme.Active, UiIcon.Info);
                return;
            }
            if (_districtPanel == null)
            {
                _districtStroke = new List<int>(GridSize * GridSize);
                _districtStrokeMask = new bool[GridSize * GridSize];
                SetupDistrictPanel();
            }
            _districtPanel.gameObject.SetActive(true);
            _districtPanelRevision = -1;
            RefreshDistrictPanel();
            SetBuildBarOverlay(CityOverlayMode.District);
        }

        private void CloseDistrictTool()
        {
            if (_districtPanel != null) _districtPanel.gameObject.SetActive(false);
            // Closing the paint panel hides the district colours too; Bản đồ > Quận shows them again.
            if (_activeTool == BuildTool.District && SelectedOverlay == CityOverlayMode.District)
                ApplyMapOverlay(CityOverlayMode.None);
        }

        private void SetupDistrictPanel()
        {
            var low = new Vector2(0f, 0f);
            var high = new Vector2(0f, 1f);
            var panel = CreatePanel(_safeAreaRoot, "DistrictPanel", low, high,
                new Vector2(12f, BuildBarTop + 12f), new Vector2(336f, -72f), UiTheme.PanelSolid).GetComponent<Image>();
            _districtPanel = panel.rectTransform;
            UiTheme.Float(panel);
            var layout = _districtPanel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(10, 10, 10, 10);
            layout.spacing = 4f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandHeight = false;

            var title = DistrictRow(_districtPanel);
            DistrictLabel(title, UiText.District, 0f, UiTheme.BodySize);
            DistrictButton(title, UiText.Close, () => SelectTool(BuildTool.Pan));

            Transform content = CreateDistrictList(_districtPanel, out var scroll);
            for (int id = 1; id <= CitySimulation.MaxDistricts; id++)
            {
                int target = id;
                var row = DistrictRow(content);
                row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                _districtRows[id] = AddDistrictChoice(row, () =>
                {
                    _districtSelection = target;
                    _districtEraser = false;
                    RefreshDistrictSelection();
                }, out _districtSwatches[id], out _districtRowNames[id]);
                _districtPolicyBadges[id, 0] = AddDistrictPolicyBadge(row, UiIcon.Wallet, UiTheme.Gold);
                _districtPolicyBadges[id, 1] = AddDistrictPolicyBadge(row, UiIcon.Recycling, UiTheme.Positive);
                var policies = DistrictButton(row, UiText.Policies, () => OpenDistrictPolicies(target));
                var size = policies.GetComponent<LayoutElement>();
                size.minWidth = size.preferredWidth = 78f;
                size.flexibleWidth = 0f;
            }

            var manage = DistrictRow(_districtPanel);
            _districtNewButton = DistrictButton(manage, UiText.DistrictNew, () =>
            {
                int id = _city.CreateDistrict();
                if (id == 0) return;
                _districtSelection = id;
                _districtEraser = false;
                DistrictEdited();
                Canvas.ForceUpdateCanvases();
                scroll.verticalNormalizedPosition = 0f;
            });
            _districtEditButtons[0] = DistrictButton(manage, UiText.DistrictRename, () => OpenDistrictDialog(0));
            _districtEditButtons[1] = DistrictButton(manage, UiText.DistrictChangeColor, () => OpenDistrictDialog(1));
            _districtEditButtons[2] = DistrictButton(manage, UiText.DistrictDelete, () => OpenDistrictDialog(2));
            _districtEditButtons[2].image.color = UiTheme.Danger;

            var action = DistrictRow(_districtPanel);
            _districtPaintButton = DistrictButton(action, UiText.DistrictPaint, () =>
            {
                _districtEraser = false;
                RefreshDistrictSelection();
            });
            _districtEraseButton = DistrictButton(action, UiText.DistrictEraser, () =>
            {
                _districtEraser = true;
                RefreshDistrictSelection();
            });
            var brush = DistrictRow(_districtPanel);
            DistrictLabel(brush, UiText.DistrictBrush, 60f, UiTheme.SmallSize);
            for (int i = 0; i < _districtBrushButtons.Length; i++)
            {
                int size = i * 2 + 1;
                _districtBrushButtons[i] = DistrictButton(brush, UiText.DistrictBrushSize(size), () =>
                {
                    _districtBrush = size;
                    RefreshDistrictSelection();
                });
            }
        }

        private static Transform CreateDistrictList(Transform parent, out ScrollRect scroll)
        {
            var list = BuildRect(parent, "DistrictList", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            list.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;
            list.gameObject.AddComponent<Image>().color = UiTheme.Inset;
            list.gameObject.AddComponent<RectMask2D>();
            scroll = list.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.viewport = list;
            var content = BuildRect(list, "DistrictRows", new Vector2(0f, 1f), Vector2.one, Vector2.zero, Vector2.zero);
            content.pivot = new Vector2(0.5f, 1f);
            scroll.content = content;
            var rows = content.gameObject.AddComponent<VerticalLayoutGroup>();
            rows.spacing = 3f;
            rows.childControlWidth = rows.childControlHeight = true;
            rows.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            return content;
        }

        private static Button AddDistrictChoice(Transform parent, UnityEngine.Events.UnityAction select,
            out Image swatch, out Text name)
        {
            var button = DistrictButton(parent, "", select);
            swatch = BuildRect(button.transform, "Swatch", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(10f, -11f), new Vector2(32f, 11f)).gameObject.AddComponent<Image>();
            swatch.raycastTarget = false;
            name = BuildLabel(button.transform, "", UiTheme.SmallSize, Vector2.zero, Vector2.one,
                new Vector2(40f, 0f), new Vector2(-8f, 0f), TextAnchor.MiddleLeft);
            name.supportRichText = false;
            return button;
        }

        private static Text AddDistrictPolicyBadge(Transform parent, string icon, Color color)
        {
            Text label = BuildLabel(parent, icon, UiTheme.SmallSize, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero);
            label.font = UiTheme.IconFont;
            label.color = color;
            label.gameObject.AddComponent<LayoutElement>().minWidth = 20f;
            return label;
        }

        private void RefreshDistrictPanel()
        {
            if (_districtPanel == null) return;
            bool visible = _activeTool == BuildTool.District && ToolControlsVisible;
            if (_districtPanel.gameObject.activeSelf != visible) _districtPanel.gameObject.SetActive(visible);
            if (!visible ||
                (_districtPanelRevision == _city.DistrictVersion && _districtPolicyRevision == _city.PolicyVersion)) return;
            _districtPolicyRevision = _city.PolicyVersion;
            _districtPanelRevision = _city.DistrictVersion;
            int first = 0, count = 0;
            for (int id = 1; id <= CitySimulation.MaxDistricts; id++)
            {
                DistrictData district = _city.GetDistrict(id);
                bool exists = district.id != 0;
                _districtRows[id].transform.parent.gameObject.SetActive(exists);
                if (!exists) continue;
                if (first == 0) first = id;
                count++;
                _districtPolicyBadges[id, 0].gameObject.SetActive(_city.HasPolicy(0, CityPolicy.TaxIncentive) ||
                    _city.HasPolicy(id, CityPolicy.TaxIncentive));
                _districtPolicyBadges[id, 1].gameObject.SetActive(_city.HasPolicy(0, CityPolicy.Recycling) ||
                    _city.HasPolicy(id, CityPolicy.Recycling));
                _districtSwatches[id].color = DistrictOverlayLayer.DistrictColor(district.color);
                _districtRowNames[id].text = district.name + "  ·  " + UiText.DistrictLandCells(_city.DistrictLandCount(id));
            }
            if (_city.GetDistrict(_districtSelection).id == 0) _districtSelection = first;
            _districtNewButton.interactable = count < CitySimulation.MaxDistricts;
            RefreshDistrictSelection();
        }

        private void RefreshDistrictSelection()
        {
            bool selected = _districtSelection != 0;
            foreach (var button in _districtEditButtons) button.interactable = selected;
            for (int id = 1; id <= CitySimulation.MaxDistricts; id++)
                _districtRows[id].image.color = id == _districtSelection ? UiTheme.Active : UiTheme.Button;
            _districtPaintButton.interactable = selected;
            _districtPaintButton.image.color = !_districtEraser && selected ? UiTheme.Active : UiTheme.Button;
            _districtEraseButton.image.color = _districtEraser ? UiTheme.Active : UiTheme.Button;
            for (int i = 0; i < _districtBrushButtons.Length; i++)
                _districtBrushButtons[i].image.color = _districtBrush == i * 2 + 1 ? UiTheme.Active : UiTheme.Button;
        }

        private void OpenDistrictDialog(int action)
        {
            var district = _city.GetDistrict(_districtSelection);
            if (district.id == 0) return;
            if (_districtDialog == null) SetupDistrictDialog();
            _districtDialogId = district.id;
            _districtDialogTitle.text = action == 0 ? UiText.DistrictRename : action == 1 ?
                UiText.DistrictChangeColor : UiText.DistrictDeleteConfirm(district.name);
            _districtRenameRow.gameObject.SetActive(action == 0);
            _districtNameInput.gameObject.SetActive(action == 0);
            _districtColorGrid.gameObject.SetActive(action == 1);
            _districtDeleteRow.gameObject.SetActive(action == 2);
            _districtDialog.gameObject.SetActive(true);
            _districtDialog.SetAsLastSibling();
            if (action == 0) _districtNameInput.text = district.name;
        }

        private void CloseDistrictDialog()
        {
            if (_districtDialog != null) _districtDialog.gameObject.SetActive(false);
        }

        private void SetupDistrictDialog()
        {
            var backdrop = CreatePanel(_safeAreaRoot, "DistrictDialog", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, UiTheme.Panel).GetComponent<Image>();
            _districtDialog = backdrop.rectTransform;
            var panel = CreatePanel(_districtDialog, "DistrictDialogBody", new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(-190f, -176f), new Vector2(190f, 176f), UiTheme.PanelSolid).GetComponent<Image>();
            UiTheme.Float(panel);
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 10, 10);
            layout.spacing = 5f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandHeight = false;

            _districtDialogTitle = DistrictLabel(panel.transform, "", 0f, UiTheme.BodySize);
            _districtDialogTitle.supportRichText = false;
            _districtNameInput = AddCityNameField(panel.transform, 1);
            _districtNameInput.characterLimit = CitySimulation.DistrictNameLimit;
            _districtRenameRow = DistrictRow(panel.transform);
            DistrictButton(_districtRenameRow, UiText.DistrictSaveName, () =>
            {
                var name = _districtNameInput.text.Trim();
                if (_city.GetDistrict(_districtDialogId).name == name) { CloseDistrictDialog(); return; }
                if (_city.RenameDistrict(_districtDialogId, name))
                {
                    CloseDistrictDialog();
                    DistrictEdited();
                }
                else ShowToast(UiText.DistrictNameInvalid, UiTheme.Warning, UiIcon.Info);
            });

            _districtColorGrid = BuildRect(panel.transform, "DistrictPalette", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _districtColorGrid.gameObject.AddComponent<LayoutElement>().minHeight = 192f;
            var grid = _districtColorGrid.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(72f, UiTheme.MinTouch);
            grid.spacing = new Vector2(6f, 4f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 4;
            grid.childAlignment = TextAnchor.MiddleCenter;
            for (int i = 0; i < CitySimulation.MaxDistricts; i++)
            {
                int color = i;
                var swatch = DistrictButton(_districtColorGrid, UiText.DistrictColorIndex(i + 1), () =>
                {
                    if (_city.SetDistrictColor(_districtDialogId, color)) DistrictEdited();
                    CloseDistrictDialog();
                });
                swatch.image.color = DistrictOverlayLayer.DistrictColor(i);
                swatch.GetComponentInChildren<Text>().color = UiTheme.PanelSolid;
            }

            _districtDeleteRow = DistrictRow(panel.transform);
            DistrictButton(_districtDeleteRow, UiText.DistrictDelete, () =>
            {
                if (_city.DeleteDistrict(_districtDialogId)) DistrictEdited();
                CloseDistrictDialog();
            }).image.color = UiTheme.Danger;
            DistrictButton(panel.transform, UiText.Close, CloseDistrictDialog);
        }

        private static RectTransform DistrictRow(Transform parent)
        {
            var row = BuildRect(parent, "DistrictRow", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            row.gameObject.AddComponent<LayoutElement>().minHeight = UiTheme.MinTouch;
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 4f;
            layout.childControlWidth = layout.childControlHeight = true;
            return row;
        }

        private static Text DistrictLabel(Transform parent, string value, float width, int fontSize)
        {
            var label = BuildLabel(parent, value, fontSize, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var element = label.gameObject.AddComponent<LayoutElement>();
            element.minHeight = UiTheme.MinTouch;
            element.minWidth = width;
            element.flexibleWidth = 1f;
            return label;
        }

        private static Button DistrictButton(Transform parent, string value, UnityEngine.Events.UnityAction onClick)
        {
            var button = BuildButton(parent, "DistrictControl", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UiTheme.Round(button.image, outline: false);
            var element = button.gameObject.AddComponent<LayoutElement>();
            element.minHeight = element.minWidth = UiTheme.MinTouch;
            element.flexibleWidth = 1f;
            BuildLabel(button.transform, value, UiTheme.TinySize, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            button.onClick.AddListener(onClick);
            return button;
        }

        private void BeginDistrictStroke(Vector2 position)
        {
            if (!_districtEraser && _districtSelection == 0) return;
            _districtStrokeTarget = _districtEraser ? 0 : _districtSelection;
            _districtStrokeActive = true;
            _overlays.DistrictLayer.BeginPreview(_districtStrokeMask, _districtStrokeTarget);
            SampleDistrictStroke(position);
        }

        private void SampleDistrictStroke(Vector2 position)
        {
            if (!_districtStrokeActive) return;
            if (!TryGetCell(position, out var cell))
            {
                _districtLastSample = null;
                return;
            }

            Vector2Int previous = _districtLastSample ?? cell;
            if (_districtLastSample.HasValue && previous == cell) return;
            _districtLastSample = cell;
            int dx = Mathf.Abs(cell.x - previous.x), dz = Mathf.Abs(cell.y - previous.y);
            int stepX = previous.x < cell.x ? 1 : -1, stepZ = previous.y < cell.y ? 1 : -1;
            int traveledX = 0, traveledZ = 0;
            Stamp(previous);
            while (traveledX < dx || traveledZ < dz)
            {
                if (traveledZ == dz || (traveledX < dx && (2 * traveledX + 1) * dz <= (2 * traveledZ + 1) * dx))
                {
                    previous.x += stepX;
                    traveledX++;
                }
                else
                {
                    previous.y += stepZ;
                    traveledZ++;
                }
                Stamp(previous);
            }
        }

        private void Stamp(Vector2Int center)
        {
            int radius = _districtBrush / 2;
            for (int x = Mathf.Max(0, center.x - radius); x <= Mathf.Min(GridSize - 1, center.x + radius); x++)
            for (int z = Mathf.Max(0, center.y - radius); z <= Mathf.Min(GridSize - 1, center.y + radius); z++)
            {
                if (_city.DistrictAt(x, z) == _districtStrokeTarget) continue;
                int index = CitySimulation.CellIndex(x, z);
                if (_districtStrokeMask[index]) continue;
                _districtStrokeMask[index] = true;
                _districtStroke.Add(index);
                _overlays.DistrictLayer.MarkTile(x, z);
            }
        }

        private void FinishDistrictStroke(Vector2 position)
        {
            if (!_districtStrokeActive) return;
            if (!IsPointerOverUI(position)) SampleDistrictStroke(position);
            if (_city.TryPaintDistrict(_districtStroke, _districtStrokeTarget)) DistrictEdited();
        }

        private void CancelDistrictStroke()
        {
            if (!_districtStrokeActive) return;
            _districtStrokeActive = false;
            _districtLastSample = null;
            _overlays.DistrictLayer.EndPreview(_districtStroke);
            foreach (int index in _districtStroke) _districtStrokeMask[index] = false;
            _districtStroke.Clear();
        }

        private void DistrictEdited()
        {
            _cityDirty = true;
            RefreshHUD();
        }

        private void UpdateDistrictLabels()
        {
            bool visible = SelectedOverlay == CityOverlayMode.District && _camDistance <= DistrictLabelDistance && !MainMenuOpen;
            if (!visible)
            {
                if (_districtLabelLayer != null && _districtLabelLayer.gameObject.activeSelf)
                    _districtLabelLayer.gameObject.SetActive(false);
                return;
            }
            if (_districtLabelLayer == null)
            {
                _districtLabelLayer = BuildRect(_safeAreaRoot.parent, "DistrictLabels", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                _districtLabelLayer.SetAsFirstSibling();
                for (int id = 1; id <= CitySimulation.MaxDistricts; id++)
                {
                    var label = _districtLabels[id] = BuildLabel(_districtLabelLayer, "", UiTheme.SmallSize,
                        Vector2.zero, Vector2.zero, new Vector2(-110f, -16f), new Vector2(110f, 16f));
                    label.supportRichText = false;
                    var outline = label.gameObject.AddComponent<Outline>();
                    outline.effectColor = UiTheme.PanelSolid;
                    outline.effectDistance = new Vector2(1.5f, -1.5f);
                }
            }
            if (!_districtLabelLayer.gameObject.activeSelf) _districtLabelLayer.gameObject.SetActive(true);
            if (_districtLabelRevision != _city.DistrictVersion || _districtLabelTerrain != _city.TerrainVersion)
            {
                _districtLabelRevision = _city.DistrictVersion;
                _districtLabelTerrain = _city.TerrainVersion;
                for (int id = 1; id <= CitySimulation.MaxDistricts; id++)
                {
                    int cell = _city.DistrictCenter(id);
                    _districtHasLabel[id] = cell >= 0;
                    if (cell < 0) continue;
                    int x = cell / GridSize, z = cell % GridSize;
                    var district = _city.GetDistrict(id);
                    _districtLabels[id].text = district.name;
                    _districtLabels[id].color = Color.Lerp(DistrictOverlayLayer.DistrictColor(district.color), UiTheme.Text, 0.6f);
                    _districtLabelPositions[id] = new Vector3((x + 0.5f) * CellSize,
                        DistrictOverlayLayer.LabelSurface(x, z) + 1.2f, (z + 0.5f) * CellSize);
                }
            }

            for (int id = 1; id <= CitySimulation.MaxDistricts; id++)
            {
                Text label = _districtLabels[id];
                bool show = false;
                if (_districtHasLabel[id])
                {
                    Vector3 view = _cam.WorldToViewportPoint(_districtLabelPositions[id]);
                    show = view.z > 0f && view.x >= 0f && view.x <= 1f && view.y >= 0f && view.y <= 1f;
                    if (show)
                    {
                        var rect = label.rectTransform;
                        var anchor = new Vector2(view.x, view.y);
                        if (rect.anchorMin != anchor) rect.anchorMin = rect.anchorMax = anchor;
                    }
                }
                if (label.gameObject.activeSelf != show) label.gameObject.SetActive(show);
            }
        }
    }
}
