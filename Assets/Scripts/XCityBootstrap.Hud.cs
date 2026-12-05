using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    // The play-screen HUD in UI Toolkit, and where it meets the uGUI panels that have not moved yet.
    public partial class XCityBootstrap
    {
        // Layout in points (docs/design-v2-ui-toolkit.md, section 6): the dock is 62 high, 12 from the bottom; the top
        // bar is 44 high, 8 from the top, with a 28-high alert row under it; the camera cluster (height slider,
        // ring, zoom slider) is 148 wide.
        private const float DockTopPoints = 12f + 62f;
        private const float HudSecondaryTopPoints = 58f + 28f + 8f;
        private const float CameraClusterPoints = 8f + 28f + 8f + 76f + 8f + 28f;
        private const float HintSeconds = 4f;

        private VisualElement _hud, _hintRow, _cameraCluster, _dockRow;
        private Label _hint, _buildInfo;
        private string _shownHint;
        private float _hintHideAt;
        private VisualElement _dismissLayer, _openPopover;

        // uGUI panels are placed in canvas units (HudReferenceWidth wide); these convert the HUD's points.
        private float HudUnits(float points) =>
            _ui == null ? points : HudFormat.CanvasUnits(points, _ui.PixelsPerUnit, Screen.width, HudReferenceWidth);
        private float BuildBarTop => HudUnits(DockTopPoints + 8f);
        private float BuildPickerBottom => HudUnits(DockTopPoints + 8f);
        private float BuildPanelRightInset => HudUnits(CameraClusterPoints + 8f);
        private float HudSecondaryTop => HudUnits(HudSecondaryTopPoints);

        private static VisualElement HudBox(string style)
        {
            var box = XUi.Styled(new VisualElement(), style);
            box.pickingMode = PickingMode.Ignore;
            return box;
        }

        private static Label HudText(string text, params string[] styles)
        {
            var label = XUi.Styled(new Label(text), styles);
            label.pickingMode = PickingMode.Ignore;
            return label;
        }

        private static Label HudIcon(string glyph, string style)
        {
            var icon = XUi.Icon(glyph);
            icon.AddToClassList(style);
            icon.pickingMode = PickingMode.Ignore;
            return icon;
        }

        private static void SetShown(VisualElement element, bool shown)
        {
            if (element == null) return;
            var display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display.value != display || element.style.display.keyword != StyleKeyword.Undefined)
                element.style.display = display;
        }

        private static bool Shown(VisualElement element) =>
            element != null && element.style.display.value != DisplayStyle.None;

        private void SetupHudLayer()
        {
            _hud = HudBox("x-hud");
            _hud.name = "Hud";
            _ui.Safe.Add(_hud);
            SetupTopBar();

            _hintRow = HudBox("x-hint-row");
            _hint = HudText("", "x-hint", "x-hint--hidden");
            _hintRow.Add(_hint);
            _hud.Add(_hintRow);

            // Build and map in a corner, so every screenshot says what it runs.
            var build = Resources.Load<TextAsset>("XCityBuild");
            var map = _worldV2?.City.Map ?? MapSpec.Classic;
            _buildInfo = HudText($"{(build != null ? build.text.Trim() : "dev")} · " +
                $"{UiText.MapStyleName((int)map.Style)} #{map.Seed}", "x-build-info");
            _hud.Add(_buildInfo);

            _toastRoot = HudBox("x-toasts");
            _ui.TopSafe.Add(_toastRoot);
        }

        private void SetHint(string hint)
        {
            if (_hint == null || _shownHint == hint) return;
            _shownHint = hint;
            _hint.text = hint;
            _hint.RemoveFromClassList("x-hint--hidden");
            _hintHideAt = Time.unscaledTime + HintSeconds;
        }

        // Called every frame: the uGUI panels still open over the HUD decide which HUD parts give way.
        private void SyncHud()
        {
            if (_hud == null) return;
            bool menu = MainMenuOpen;
            _hud.EnableInClassList("x-hud--hidden", menu);
            if (menu)
            {
                ReleaseCameraPads();
                return;
            }
            // The remaining uGUI action panels still occupy the dock's space.
            SetShown(_dockRow, !LegacyBuildActionPanelOpen);
            bool cluster = !_infoOpen;
            if (!cluster && Shown(_cameraCluster)) ReleaseCameraPads();
            SetShown(_cameraCluster, cluster);
            // The open picker and the zone controls fill the space above the dock and carry their own titles.
            bool hint = _openBuildCategory == null && !BuildingStylePickerVisible && !ToolReviewOpen &&
                Time.unscaledTime < _hintHideAt;
            _hint.EnableInClassList("x-hint--hidden", !hint);
            TickCameraPads(Mathf.Min(Time.unscaledDeltaTime, .05f));
        }

        private sealed class ToolReview
        {
            internal readonly Glass Root = XUi.Panel();
            internal readonly Button Confirm;
            internal readonly Button Cancel;
            private readonly Label _quote = HudText("", XUi.Body, "x-tool-review__quote");
            private readonly VisualElement _actions = HudBox("x-tool-review__row");

            internal ToolReview(VisualElement parent, string confirmText, Action confirm, Action cancel)
            {
                Root.AddToClassList("x-tool-review");
                Root.Add(_quote);
                Cancel = XUi.Button(UiText.Cancel, cancel, ButtonKind.Secondary);
                Confirm = XUi.Button(confirmText, confirm, ButtonKind.Primary);
                _actions.Add(Cancel);
                _actions.Add(Confirm);
                Root.Add(_actions);
                Hide();
                parent.Add(Root);
            }

            internal bool Open => Shown(Root);

            internal Button AddAction(string text, Action action)
            {
                var button = XUi.Button(text, action, ButtonKind.Secondary);
                _actions.Insert(_actions.childCount - 1, button);
                return button;
            }

            internal VisualElement AddOptionRow()
            {
                var row = HudBox("x-tool-review__row");
                Root.Insert(Root.childCount - 1, row);
                return row;
            }

            internal void Show(string quote, bool canConfirm)
            {
                _quote.text = quote;
                Confirm.SetEnabled(canConfirm);
                SetShown(Root, true);
            }

            internal void Hide() => SetShown(Root, false);
        }

        // A popover closes when the player taps anywhere outside it.
        private void OpenPopover(VisualElement popover)
        {
            ClosePopover();
            if (_dismissLayer == null)
            {
                _dismissLayer = XUi.Styled(new VisualElement(), "x-dismiss");
                _dismissLayer.RegisterCallback<PointerDownEvent>(evt =>
                {
                    if (evt.target == _dismissLayer) ClosePopover();
                });
            }
            _dismissLayer.Add(popover);
            _hud.Add(_dismissLayer);
            _openPopover = popover;
        }

        private void ClosePopover()
        {
            if (_openPopover == null) return;
            _openPopover.RemoveFromHierarchy();
            _dismissLayer.RemoveFromHierarchy();
            _openPopover = null;
        }

        private bool PopoverOpen(VisualElement popover) => popover != null && _openPopover == popover;
    }
}
