using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    // City status, simulation controls and actions: three glass islands across the top, alerts under the left one.
    public partial class XCityBootstrap
    {
        private const int MaxToasts = 3;
        private const float ToastSeconds = 5f;
        private const float FocusToastSeconds = 8f;
        // Matches the 200 ms opacity transition in XCityHud.uss.
        private const float ToastFadeSeconds = 0.2f;

        private sealed class Toast
        {
            public VisualElement Root;
            public float Until;
            public bool Leaving;
        }

        private sealed class HudAlert
        {
            public Button Button;
            public CityOverlayMode Mode;
        }

        private Label _moneyValue, _moneyNet, _peopleValue, _peopleHappiness;
        private Label _clockDay, _clockTime, _clockPeriod;
        private Segmented _speed;
        private static readonly float[] SpeedSteps = { 0f, 1f, 3f };
        private long _shownClockDay = -1;
        private int _shownClockSlot = -1;
        private V2.DayPeriod _shownClockPeriod = (V2.DayPeriod)255;
        private Button _undoButton, _redoBuildButton, _hudOverlayButton;
        private VisualElement _alerts;
        private HudAlert _powerAlert, _waterAlert, _sewageAlert, _trafficAlert;
        private VisualElement _toastRoot;
        private readonly List<Toast> _toasts = new List<Toast>(MaxToasts);

        // Game time in days since the city was founded; the integer part is the day, the rest the clock.
        private long DisplayTick => _worldV2?.City.Economy.TickCount ?? 0;
        private float DisplayRemainder => _worldV2 != null ? _worldV2.TickRemainder : _simulationTimer.Remainder;
        private double GameDays => GameClock.TimeAt(DisplayTick, DisplayRemainder);

        private void SetupTopBar()
        {
            var bar = HudBox("x-topbar");
            _hud.Add(bar);

            // Left: money | people | demand. Money opens the budget, people and demand the growth outlook.
            var left = XUi.Island();
            bar.Add(left);
            left.Add(CreateStat(UiIcon.Wallet, "x-stat__value--money", ToggleBudget, out _moneyValue, out _moneyNet));
            left.Add(HudBox("x-divider"));
            left.Add(CreateStat(UiIcon.People, "x-stat__value--people", ToggleGrowthOutlook,
                out _peopleValue, out _peopleHappiness));
            left.Add(HudBox("x-divider"));
            left.Add(CreateDemandBars());

            bar.Add(HudBox("x-topbar__spacer"));

            // Right 1: day and time, weather, speed.
            var time = XUi.Island();
            time.AddToClassList("x-topbar__island--right");
            bar.Add(time);
            var clock = HudBox("x-clock");
            _clockDay = HudText("", "x-clock__day");
            _clockTime = HudText("", "x-clock__time");
            _clockPeriod = HudText("", "x-clock__period");
            _clockPeriod.AddToClassList("x-hidden");
            clock.Add(_clockDay);
            clock.Add(_clockTime);
            clock.Add(_clockPeriod);
            time.Add(clock);
            time.Add(CreateWeatherIcon());
            _speed = new Segmented(new[] { UiIcon.Pause, UiText.Speed1, UiText.Speed3 }, i => SetSimSpeed(SpeedSteps[i]));
            time.Add(_speed);

            // Right 2: undo (redo beside it when available), overlays, settings, more.
            var actions = XUi.Island();
            actions.AddToClassList("x-topbar__island--right");
            bar.Add(actions);
            _undoButton = XUi.IconButton(UiIcon.Undo, UndoBuild);
            _redoBuildButton = XUi.IconButton(UiIcon.Redo, RedoWorldV2);
            _redoBuildButton.AddToClassList("x-hidden");
            _hudOverlayButton = XUi.IconButton(UiIcon.Layers, () =>
            {
                if (_openBuildCategory == _overlayCategory) CloseBuildPicker();
                else if (SelectedOverlay != CityOverlayMode.None) SetBuildBarOverlay(CityOverlayMode.None);
                else OpenBuildPicker(_overlayCategory);
            });
            actions.Add(_undoButton);
            actions.Add(_redoBuildButton);
            actions.Add(_hudOverlayButton);
            actions.Add(XUi.IconButton(UiIcon.Settings, ToggleSettings));
            actions.Add(XUi.IconButton(UiIcon.More, ToggleMoreMenu));

            _alerts = HudBox("x-alerts");
            _hud.Add(_alerts);
            _followTargetChip = CreateChip(UiIcon.Road, "", ToggleFollowPerspective, out _followTargetIcon, out _followTargetLabel);
            _followTargetChip.AddToClassList("x-alert--on");
            SetShown(_followTargetChip, false);
            _alerts.Add(_followTargetChip);
            _followModeChip = CreateChip(UiIcon.Eye, UiText.FollowFirstPerson, ToggleFollowPerspective, out _followModeLabel);
            SetShown(_followModeChip, false);
            _alerts.Add(_followModeChip);
            _stopFollowChip = CreateChip(UiIcon.Close, UiText.StopFollowing, ClearFollow, out _);
            SetShown(_stopFollowChip, false);
            _alerts.Add(_stopFollowChip);
            _powerAlert = CreateAlert(UiIcon.Bolt, UiText.HudPowerWarning, CityOverlayMode.Power);
            _waterAlert = CreateAlert(UiIcon.Water, UiText.HudWaterWarning, CityOverlayMode.Water);
            _sewageAlert = CreateAlert(UiIcon.Water, UiText.HudSewageWarning, CityOverlayMode.Sewage);
            _trafficAlert = CreateAlert(UiIcon.Road, UiText.HudTrafficWarning, CityOverlayMode.Traffic);
        }

        private static Button CreateStat(string icon, string valueStyle, System.Action action, out Label value, out Label sub)
        {
            var stat = XUi.Styled(new Button(action), "x-stat");
            stat.Add(HudIcon(icon, "x-stat__icon"));
            var column = new VisualElement { pickingMode = PickingMode.Ignore };
            value = HudText("", XUi.Number, "x-stat__value", valueStyle);
            sub = HudText("", "x-stat__sub");
            column.Add(value);
            column.Add(sub);
            stat.Add(column);
            return stat;
        }

        private HudAlert CreateAlert(string icon, string text, CityOverlayMode mode)
        {
            var alert = new HudAlert { Mode = mode };
            alert.Button = CreateChip(icon, text, () => ShowAlertOverlay(mode), out _);
            alert.Button.AddToClassList("x-alert--warning");
            SetShown(alert.Button, false);
            _alerts.Add(alert.Button);
            return alert;
        }

        // A tappable chip in the alert row: an icon and a short label.
        private static Button CreateChip(string icon, string text, System.Action action, out Label label) =>
            CreateChip(icon, text, action, out _, out label);

        private static Button CreateChip(string icon, string text, System.Action action, out Label iconLabel, out Label label)
        {
            var chip = XUi.Styled(new Button(action), "x-alert");
            iconLabel = HudIcon(icon, "x-alert__icon");
            chip.Add(iconLabel);
            label = HudText(text, "x-alert__text");
            chip.Add(label);
            return chip;
        }

        private void ShowAlertOverlay(CityOverlayMode mode)
        {
            CloseBuildPicker();
            SetBuildBarOverlay(SelectedOverlay == mode ? CityOverlayMode.None : mode);
        }

        private static bool AlertShown(HudAlert alert) => Shown(alert.Button);

        // The HUD preview pins every warning on so it can measure them; the per-frame refresh leaves them alone then.
        private bool _hudWarningsPinned;

        private void SetHudWarning(HudAlert alert, bool visible)
        {
            if (!_hudWarningsPinned) SetShown(alert.Button, visible);
        }

        private void RefreshHudOverlayButton()
        {
            if (_hudOverlayButton == null) return;
            bool selected = _openBuildCategory == _overlayCategory || SelectedOverlay != CityOverlayMode.None;
            _hudOverlayButton.EnableInClassList("x-icon-button--on", selected);
        }

        private void RefreshUndoButtons()
        {
            if (_undoButton == null) return;
            bool undo = CanUndoV2;
            if (_undoButton.enabledSelf != undo) _undoButton.SetEnabled(undo);
            _redoBuildButton.EnableInClassList("x-hidden", !_worldV2.CanRedo);
        }

        private void SetSimSpeed(float speed)
        {
            _simSpeed = speed;
            _audio?.PlayBuild();
            RefreshHUD();
        }

        private void RefreshSpeedButtons()
        {
            int selected = -1;
            for (int i = 0; i < SpeedSteps.Length; i++)
                if (Mathf.Approximately(_simSpeed, SpeedSteps[i])) selected = i;
            if (_speed.Selected != selected) _speed.Selected = selected;
        }

        private void RefreshTopBar()
        {
            if (_worldV2 != null) RefreshTopBarV2();
        }

        private void RefreshClock()
        {
            double days = GameDays;
            long day = (long)days;
            float clockMinutes = GameClock.ClockMinutes(GameClock.CycleAt(DisplayTick, DisplayRemainder));
            int minutes = (int)clockMinutes;
            int slot = minutes / 10;
            if (day == _shownClockDay && slot == _shownClockSlot) return;
            if (day != _shownClockDay) _clockDay.text = HudFormat.Day(UiText.Day, day);
            _shownClockDay = day;
            _shownClockSlot = slot;
            _clockTime.text = HudFormat.Clock(minutes);
            V2.DayPeriod period = V2.DayRhythmV2.PeriodAt(clockMinutes / 60f);
            if (period != _shownClockPeriod && _clockPeriod != null)
            {
                _shownClockPeriod = period;
                string tag = UiText.DayPeriodIndicator(period);
                bool visible = tag.Length > 0;
                _clockPeriod.text = tag;
                _clockPeriod.tooltip = visible ? UiText.DayPeriodIndicatorEn(period) : "";
                _clockPeriod.EnableInClassList("x-hidden", !visible);
                _clockPeriod.EnableInClassList("x-clock__period--rush", period == V2.DayPeriod.MorningRush || period == V2.DayPeriod.EveningRush);
                _clockPeriod.EnableInClassList("x-clock__period--night", period == V2.DayPeriod.QuietNight);
            }
        }

        private void UpdateToasts()
        {
            for (int i = _toasts.Count - 1; i >= 0; i--)
            {
                Toast toast = _toasts[i];
                float left = toast.Until - Time.unscaledTime;
                if (left <= 0f) DismissToast(toast);
                else if (!toast.Leaving && left <= ToastFadeSeconds)
                {
                    toast.Leaving = true;
                    toast.Root.AddToClassList("x-toast--entering");
                }
            }
        }

#if XCITY_CAPTURE_PREVIEW
        private bool _captureToasts;
#endif

        // A toast with a focus point flies the camera there when tapped.
        private void ShowToast(string message, ChipKind accent, string icon, Vector3? focus = null)
        {
            if (accent == ChipKind.Warning || accent == ChipKind.Danger) _audio?.PlayAlert();
            if (_toastRoot == null) return;
#if XCITY_CAPTURE_PREVIEW
            if (_previewOutput != null && !_captureToasts) return;
#endif
            if (_toasts.Count >= MaxToasts) DismissToast(_toasts[0]);

            var toast = new Toast { Until = Time.unscaledTime + (focus.HasValue ? FocusToastSeconds : ToastSeconds) };
            var root = XUi.Island();
            root.AddToClassList("x-toast");
            root.AddToClassList(accent == ChipKind.Danger ? "x-toast--danger" :
                accent == ChipKind.Warning ? "x-toast--warning" :
                accent == ChipKind.Good ? "x-toast--good" : "x-toast--accent");
            root.AddToClassList("x-toast--entering");
            var badge = HudBox("x-toast__badge");
            badge.Add(HudIcon(icon, "x-toast__glyph"));
            root.Add(badge);
            root.Add(HudText(message, "x-toast__text"));
            if (focus.HasValue) root.Add(HudIcon(UiIcon.ChevronRight, "x-toast__chevron"));
            root.RegisterCallback<ClickEvent>(_ =>
            {
                if (focus.HasValue) FocusCamera(focus.Value);
                DismissToast(toast);
            });
            toast.Root = root;
            _toastRoot.Add(root);
            // Newer screens on the top layer must not hide a toast.
            _toastRoot.BringToFront();
            root.schedule.Execute(() => root.RemoveFromClassList("x-toast--entering"));
            _toasts.Add(toast);
        }

        private void FocusCamera(Vector3 point)
        {
            CancelGesture();
            ClearFollow();
            StopCameraInertia();
            _cameraHeightOffset = 0f;
            _camTarget = new Vector3(point.x, FocusSurfaceY(point.x, point.z), point.z);
            UpdateCameraTransform();
        }

        private float FocusSurfaceY(float worldX, float worldZ)
        {
            if (_worldV2 != null) return _worldV2.City.Terrain.SampleHeight(worldX, worldZ);
            return 0f;
        }

        private void DismissToast(Toast toast)
        {
            if (!_toasts.Remove(toast)) return;
            toast.Root.RemoveFromHierarchy();
        }
    }
}
