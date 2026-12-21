using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    // The play-screen HUD and tool reviews.
    public partial class XCityBootstrap
    {
        private const float HintSeconds = 4f;

        private VisualElement _hud, _hintRow, _cameraCluster, _dockRow, _toolExitHostV2;
        private Label _hint, _buildInfo;
        private string _shownHint;
        private float _hintHideAt;
        private VisualElement _dismissLayer, _openPopover;
        private Button _photoExitButton;
        private bool _photoMode;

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
            _hud.RegisterCallback<GeometryChangedEvent>(evt =>
                _hud.EnableInClassList("x-hud--narrow", evt.newRect.width < UiScale.MinWidth));
            _ui.Safe.Add(_hud);
            SetupTopBar();
            _toolExitHostV2 = HudBox("x-tool-exit-row");
            _hud.Add(_toolExitHostV2);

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
            _photoExitButton = XUi.Styled(new Button(TogglePhotoMode) { text = UiIcon.Close + "  " + UiText.ExitPhotoMode }, "x-photo-exit");
            SetShown(_photoExitButton, false);
            SetupPhotoModeUi();
        }

        private void TogglePhotoMode()
        {
            CancelGesture();
            _photoMode = !_photoMode;
            if (_photoMode) CloseBuildPicker();
            OnPhotoModeChanged(_photoMode);
            SyncHud();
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
            bool menu = MainMenuOpen || WorldMapOpen;
            bool hidden = menu || _photoMode;
            _hud.EnableInClassList("x-hud--hidden", hidden);
            SyncPhotoModeUiVisibility(menu);
            if (hidden)
            {
                ReleaseCameraPads();
                UpdateInspectedOutline(false, default);
                return;
            }
            SetShown(_radioChip, _audio?.Enabled == true && _simSpeed > 0f && IsFollowing &&
                _followKind == FollowKind.Vehicle && _driverView);
            bool cameraVisible = !ToolReviewOpen && !Shown(_cancelAnchorV2) &&
                !(_infoOpen && !_infoCollapsed && _infoTab == 1 && _roadEditV2?.Open == true);
            if (cameraVisible != Shown(_cameraCluster))
            {
                if (!cameraVisible) ReleaseCameraPads();
                SetShown(_cameraCluster, cameraVisible);
            }
            SyncInspectedOutlineWidth();
            // The open picker and the zone controls fill the space above the dock and carry their own titles.
            bool clear = _openBuildCategory == null && !BuildingStylePickerVisible && !BuildActionPanelOpen;
            SetShown(_hintRow, clear);
            bool hint = clear && Time.unscaledTime < _hintHideAt;
            _hint.EnableInClassList("x-hint--hidden", !hint);
            SyncInfoHandleVisibility();
#if XCITY_CAPTURE_PREVIEW
            float dt = Mathf.Min(DemoTrailerUnscaledStep, .05f);
#else
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
#endif
            UpdateCanvasFocus(dt);
            TickCameraPads(dt);
        }

        // --- Auto-focus canvas: secondary HUD fades away while a finger paints on the map ---

        private const float CanvasFocusMinOpacity = .1f;
        private const float CanvasFocusFadeOutSeconds = .12f;
        private const float CanvasFocusFadeInSeconds = .3f;

        private bool _isCanvasDragging;
        private float _canvasFocusFade = 1f;
        private float _canvasFocusApplied = 1f;
        private bool _canvasFocusPicksSuppressed;
        private readonly System.Collections.Generic.List<(VisualElement Element, PickingMode Mode)> _canvasFocusPicks =
            new System.Collections.Generic.List<(VisualElement, PickingMode)>(32);

        private void ForEachCanvasFocusElement(bool apply, float opacity)
        {
            ApplyCanvasFocus(_questCard, apply, opacity);
            ApplyCanvasFocus(_scenarioCard, apply, opacity);
            ApplyCanvasFocus(_alerts, apply, opacity);
            ApplyCanvasFocus(_cameraCluster, apply, opacity);
        }

        private static void ApplyCanvasFocus(VisualElement element, bool apply, float opacity)
        {
            if (element == null) return;
            if (apply) element.style.opacity = opacity;
            else element.style.opacity = StyleKeyword.Null;
        }

        private void UpdateCanvasFocus(float deltaTime)
        {
            _isCanvasDragging = CanvasDragActive();
            bool drawingRoad = _isCanvasDragging && RoadToolV2;
            _hud.EnableInClassList("x-hud--drawing-road", drawingRoad);
            bool painting = _isCanvasDragging && !drawingRoad;
            if (!painting && _canvasFocusFade >= 1f && !_canvasFocusPicksSuppressed) return;

            float target = painting ? 0f : 1f;
            float seconds = target < _canvasFocusFade ? CanvasFocusFadeOutSeconds : CanvasFocusFadeInSeconds;
            _canvasFocusFade = Mathf.MoveTowards(_canvasFocusFade, target, deltaTime / seconds);
            if (!Mathf.Approximately(_canvasFocusFade, _canvasFocusApplied))
            {
                _canvasFocusApplied = _canvasFocusFade;
                if (_canvasFocusFade >= 1f) ForEachCanvasFocusElement(false, 1f);
                else ForEachCanvasFocusElement(true, Mathf.Lerp(CanvasFocusMinOpacity, 1f, _canvasFocusFade));
            }

            if (painting && !_canvasFocusPicksSuppressed)
            {
                _canvasFocusPicksSuppressed = true;
                SuppressCanvasFocusPicks(_questCard);
                SuppressCanvasFocusPicks(_scenarioCard);
                SuppressCanvasFocusPicks(_alerts);
                SuppressCanvasFocusPicks(_cameraCluster);
            }
            else if (!painting && _canvasFocusPicksSuppressed && _canvasFocusFade > .35f)
            {
                _canvasFocusPicksSuppressed = false;
                for (int i = 0; i < _canvasFocusPicks.Count; i++)
                    _canvasFocusPicks[i].Element.pickingMode = _canvasFocusPicks[i].Mode;
                _canvasFocusPicks.Clear();
            }
        }

        private void SuppressCanvasFocusPicks(VisualElement root)
        {
            if (root == null) return;
            if (root.pickingMode != PickingMode.Ignore)
            {
                _canvasFocusPicks.Add((root, root.pickingMode));
                root.pickingMode = PickingMode.Ignore;
            }
            int count = root.hierarchy.childCount;
            for (int i = 0; i < count; i++) SuppressCanvasFocusPicks(root.hierarchy[i]);
        }

        private static ScrollView CreateHudVerticalScroll(string style)
        {
            var scroll = new ScrollView(ScrollViewMode.Vertical)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                verticalScrollerVisibility = ScrollerVisibility.Auto,
                touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped
            };
            scroll.AddToClassList(style);
            return scroll;
        }

        private static void BoundHudPanel(VisualElement panel, VisualElement parent, float preferredHeight = 0f)
        {
            Apply(parent.layout.height);
            parent.RegisterCallback<GeometryChangedEvent>(evt => Apply(evt.newRect.height));

            void Apply(float height)
            {
                if (!float.IsFinite(height) || height <= 0) return;
                float limit = BuildPickerLayout.HudPanelHeight(height, preferredHeight);
                panel.style.maxHeight = limit;
                if (preferredHeight > 0) panel.style.height = limit;
            }
        }

        private ScrollView CreatePopoverScroll(VisualElement popover)
        {
            var scroll = CreateHudVerticalScroll("x-popover__scroll");
            popover.Add(scroll);
            BoundHudPanel(popover, _hud);
            return scroll;
        }

        private sealed class ToolReview
        {
            internal readonly Glass Root = XUi.Panel();
            internal readonly Button Confirm;
            internal readonly Button Cancel;
            private readonly Label _quote = HudText("", XUi.Body, "x-tool-review__quote");
            private readonly VisualElement _actions = HudBox("x-tool-review__row");
            private readonly VisualElement _options = HudBox("x-tool-review__row");
            private readonly VisualElement _body;
            private readonly ScrollView _scroll;

            internal ToolReview(VisualElement parent, string confirmText, Action confirm, Action cancel,
                bool boundToHud = true, float preferredHeight = 0f)
            {
                Root.AddToClassList("x-tool-review");
                if (boundToHud)
                {
                    _scroll = CreateHudVerticalScroll("x-tool-review__scroll");
                    _body = _scroll.contentContainer;
                    Root.Add(_scroll);
                }
                else
                {
                    // The docked road editor already lives in the inspector's scroll view.
                    _body = HudBox("x-tool-review__body");
                    Root.Add(_body);
                }
                _body.Add(_quote);
                _body.Add(_options);
                SetShown(_options, false);
                _actions.AddToClassList("x-tool-review__footer");
                Cancel = XUi.Button(UiText.Cancel, cancel, ButtonKind.Secondary);
                Confirm = XUi.Button(confirmText, confirm, ButtonKind.Primary);
                _actions.Add(Cancel);
                _actions.Add(Confirm);
                Root.Add(_actions);
                Hide();
                parent.Add(Root);
                if (boundToHud) BoundHudPanel(Root, parent, preferredHeight);
            }

            internal bool Open => Shown(Root);

            internal string Quote
            {
                get => _quote.text;
                set
                {
                    _quote.text = value;
                    SetShown(_quote, value.Length > 0);
                }
            }

            internal Button AddAction(string text, Action action)
            {
                var button = XUi.Button(text, action, ButtonKind.Secondary);
                _options.Add(button);
                SetShown(_options, true);
                return button;
            }

            internal VisualElement ActionsRow => _actions;

            internal VisualElement AddOptionRow()
            {
                var row = HudBox("x-tool-review__row");
                _body.Insert(_body.childCount - 1, row);
                return row;
            }

            internal VisualElement AddOptionGroup(string title, bool first = false)
            {
                var label = first
                    ? HudText(title, XUi.Caption, "x-road-edit__group-label", "x-road-edit__group-label--first")
                    : HudText(title, XUi.Caption, "x-road-edit__group-label");
                var group = HudBox("x-road-edit__group");
                group.Add(label);
                var row = HudBox("x-road-edit__grid");
                group.Add(row);
                _body.Insert(_body.childCount - 1, group);
                return row;
            }

            internal void Show(string quote, bool canConfirm)
            {
                bool opening = !Open;
                UpdateContent(quote, canConfirm);
                SetShown(Root, true);
                if (opening && _scroll != null) _scroll.scrollOffset = Vector2.zero;
            }

            internal void UpdateContent(string quote, bool canConfirm)
            {
                Quote = quote;
                Confirm.SetEnabled(canConfirm);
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
