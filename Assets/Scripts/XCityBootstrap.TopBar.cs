using System;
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
        private const int CityFeedCapacity = 20;
        private const int MaxAlertHotspots = 64;

        private static readonly string[] AlertCountTexts = BuildAlertCountTexts();

        private static string[] BuildAlertCountTexts()
        {
            var texts = new string[101];
            for (int i = 0; i < 100; i++) texts[i] = i.ToString();
            texts[100] = "99+";
            return texts;
        }

        private static string FormatAlertCount(int count) =>
            count <= 0 ? "" : count >= 100 ? AlertCountTexts[100] : AlertCountTexts[count];

        private sealed class Toast
        {
            public VisualElement Root;
            public float Until;
            public bool Leaving;
        }

        private sealed class HudAlert
        {
            public Button Button;
            public Label CountLabel;
            public CityOverlayMode Mode;
            public readonly List<Vector3> Hotspots = new List<Vector3>(16);
            public int CycleIndex;
            public int ShownCount = -1;
            public int UncoveredHomes;
            public int MissingSchools, ShownMissingSchools;
            public Label Title;
            public V2.CoverageV2 Service;
        }

        private struct CityFeedEntry
        {
            public string ClockText;
            public string Icon;
            public string Message;
            public ChipKind Accent;
            public Vector3? Focus;
            public CityOverlayMode Overlay;
        }

        private Label _moneyValue, _moneyNet, _peopleValue, _peopleHappiness;
        private Label _clockDay, _clockTime, _clockPeriod;
        private Segmented _speed;
        private static readonly float[] SpeedSteps = { 0f, 1f, 3f };
        private long _shownClockDay = -1;
        private int _shownClockSlot = -1;
        private V2.DayPeriod _shownClockPeriod = (V2.DayPeriod)255;
        private Button _undoButton, _redoBuildButton, _hudOverlayButton, _cityFeedButton;
        private VisualElement _alerts;
        private HudAlert _powerAlert, _waterAlert, _sewageAlert, _trafficAlert, _wasteAlert, _deathcareAlert;
        private HudAlert[] _residentialServiceAlerts, _incidentAlerts;
        private VisualElement _toastRoot;
        private readonly List<Toast> _toasts = new List<Toast>(MaxToasts);

        // Chirper-style 20-entry City Feed ring buffer and popover.
        private readonly CityFeedEntry[] _cityFeed = new CityFeedEntry[CityFeedCapacity];
        private int _cityFeedHead;
        private int _cityFeedCount;
        private int _cityFeedUnread;
        private int _cityFeedVersion;
        private int _cityFeedRenderedVersion = -1;
        private VisualElement _cityFeedPopover;
        private Label _cityFeedEmpty;
        private readonly Button[] _feedRows = new Button[CityFeedCapacity];
        private readonly Label[] _feedIcons = new Label[CityFeedCapacity];
        private readonly Label[] _feedClocks = new Label[CityFeedCapacity];
        private readonly Label[] _feedMessages = new Label[CityFeedCapacity];
        private readonly Label[] _feedChevrons = new Label[CityFeedCapacity];
        private readonly int[] _feedRowRingIndex = new int[CityFeedCapacity];

        private bool CityFeedOpen => PopoverOpen(_cityFeedPopover);

        // Game time in days since the city was founded; the integer part is the day, the rest the clock.
        private long DisplayTick => _worldV2?.City.Economy.TickCount ?? 0;
        private float DisplayRemainder => _worldV2 != null ? _worldV2.TickRemainder : _simulationTimer.Remainder;
        private double GameDays => GameClock.TimeAt(DisplayTick, DisplayRemainder);
        private double DisplayClockCycle
        {
            get
            {
#if XCITY_CAPTURE_PREVIEW
                if (_demoTrailerStep > 0f) return _demoTrailerCycle;
#endif
                return GameClock.CycleAt(DisplayTick, DisplayRemainder);
            }
        }

        private Button _statisticsHudButton;

        private void SetupTopBar()
        {
            var bar = HudBox("x-topbar");
            _hud.Add(bar);

            // Left: money | people | demand. Money opens the budget, people and demand the growth outlook.
            var left = XUi.Island();
            left.AddToClassList("x-topbar__stats");
            bar.Add(left);
            left.Add(CreateStat(UiIcon.Wallet, "x-stat__value--money", ToggleBudget, out _moneyValue, out _moneyNet));
            left.Add(HudBox("x-divider"));
            left.Add(CreateStat(UiIcon.People, "x-stat__value--people", ToggleGrowthOutlook,
                out _peopleValue, out _peopleHappiness));
            left.Add(HudBox("x-divider"));
            left.Add(CreateDemandBars());
            _statisticsHudButton = XUi.Button(UiText.StatsOverview, OpenStatisticsOverview, ButtonKind.Secondary);
            _statisticsHudButton.AddToClassList("x-topbar__overview");
            left.Add(_statisticsHudButton);

            bar.Add(HudBox("x-topbar__spacer"));

            // Right 1: day and time, weather, speed.
            var time = XUi.Island();
            time.AddToClassList("x-topbar__island--right");
            bar.Add(time);
            var clock = HudBox("x-clock");
            _clockDay = HudText("", "x-clock__day");
            _clockTime = HudText("", "x-clock__time");
            _clockPeriod = HudText("", "x-clock__period");
            // Reserve the longest rush label even while the period is hidden.
            clock.style.width = 82;
            clock.style.flexShrink = 0;
            _clockPeriod.style.whiteSpace = WhiteSpace.NoWrap;
            _clockPeriod.AddToClassList("x-hidden");
            clock.Add(_clockDay);
            clock.Add(_clockTime);
            clock.Add(_clockPeriod);
            time.Add(clock);
            time.Add(CreateWeatherIcon());
            _speed = new Segmented(new[] { UiIcon.Pause, UiText.Speed1, UiText.Speed3 }, i => SetSimSpeed(SpeedSteps[i]));
            time.Add(_speed);

            // Right 2: undo (redo beside it when available), overlays, city feed, settings, more.
            var actions = XUi.Island();
            actions.AddToClassList("x-topbar__island--right");
            bar.Add(actions);
            _undoButton = XUi.IconButton(UiIcon.Undo, UndoBuild);
            _redoBuildButton = XUi.IconButton(UiIcon.Redo, RedoWorldV2);
            _redoBuildButton.AddToClassList("x-hidden");
            _hudOverlayButton = XUi.IconButton(UiIcon.Layers, () => ToggleBuildPicker(_overlayCategory));
            _cityFeedButton = XUi.IconButton(UiIcon.Info, ToggleCityFeed);
            _cityFeedButton.tooltip = UiText.CityFeedTitle;
            actions.Add(_undoButton);
            actions.Add(_redoBuildButton);
            actions.Add(_hudOverlayButton);
            actions.Add(_cityFeedButton);
            actions.Add(XUi.IconButton(UiIcon.Settings, ToggleSettings));
            actions.Add(XUi.IconButton(UiIcon.More, ToggleMoreMenu));

            _alerts = HudBox("x-alerts");
            _hud.Add(_alerts);
            _followTargetChip = CreateChip(UiIcon.Road, "", ActivateFollowTarget, out _followTargetIcon, out _followTargetLabel);
            _followTargetChip.AddToClassList("x-alert--on");
            _followJourneyLabel = HudText("", "x-alert__text");
            _followJourneyLabel.style.marginLeft = 6f;
            _followJourneyLabel.style.fontSize = 11f;
            _followJourneyLabel.style.opacity = 0.85f;
            _followTargetChip.Add(_followJourneyLabel);
            SetShown(_followTargetChip, false);
            _alerts.Add(_followTargetChip);
            _followNextChip = CreateChip(UiIcon.ChevronRight, "Tiếp", FollowNextAgentV2, out _);
            SetShown(_followNextChip, false);
            _alerts.Add(_followNextChip);
            _followModeChip = CreateChip(UiIcon.Eye, UiText.FollowFirstPerson, ToggleFollowPerspective, out _followModeLabel);
            SetShown(_followModeChip, false);
            _alerts.Add(_followModeChip);
            _stopFollowChip = CreateChip(UiIcon.Close, UiText.StopFollowing, ClearFollow, out _);
            SetShown(_stopFollowChip, false);
            _alerts.Add(_stopFollowChip);
            _radioChip = CreateChip(UiIcon.VolumeOn, UiText.AudioNextStation, () => _audio?.SkipMusicTrack(), out _);
            SetShown(_radioChip, false);
            _alerts.Add(_radioChip);
            _powerAlert = CreateAlert(UiIcon.Bolt, UiText.HudPowerWarning, CityOverlayMode.Power);
            _waterAlert = CreateAlert(UiIcon.Water, UiText.HudWaterWarning, CityOverlayMode.Water);
            _sewageAlert = CreateAlert(UiIcon.Water, UiText.HudSewageWarning, CityOverlayMode.Sewage);
            _trafficAlert = CreateAlert(UiIcon.Road, UiText.HudTrafficWarning, CityOverlayMode.Traffic);
            _wasteAlert = CreateAlert(UiIcon.Recycling, UiText.HudWasteWarning, CityOverlayMode.Garbage);
            _deathcareAlert = CreateAlert(UiIcon.Hospital, UiText.HudDeathcareWarning, CityOverlayMode.Services);
            _incidentAlerts = new[]
            {
                CreateAlert(UiIcon.Fire, UiText.ActiveBuildingFire, CityOverlayMode.Services),
                CreateAlert(UiIcon.Warning, UiText.CollapsedBuilding, CityOverlayMode.Services),
                CreateAlert(UiIcon.Hospital, UiText.SevereIllnessAlert, CityOverlayMode.Services),
                CreateAlert(UiIcon.Police, UiText.CrimeHotspotAlert, CityOverlayMode.Services)
            };
            _residentialServiceAlerts = new[]
            {
                CreateAlert(UiIcon.School, UiText.HudEducationWarning, CityOverlayMode.Education, V2.CoverageV2.Education),
                CreateAlert(UiIcon.Hospital, UiText.HudHealthcareWarning, CityOverlayMode.Services, V2.CoverageV2.Health),
                CreateAlert(UiIcon.Police, UiText.HudPoliceWarning, CityOverlayMode.Services, V2.CoverageV2.Police),
                CreateAlert(UiIcon.Fire, UiText.HudFireWarning, CityOverlayMode.Services, V2.CoverageV2.Fire)
            };
            foreach (var alert in _residentialServiceAlerts) alert.Button.tooltip = UiText.HudResidentialServiceTooltip;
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

        private HudAlert CreateAlert(string icon, string text, CityOverlayMode mode, V2.CoverageV2 service = V2.CoverageV2.None)
        {
            var alert = new HudAlert { Mode = mode, Service = service };
            alert.Button = CreateChip(icon, text, () => OnAlertClicked(alert), out alert.Title);
            alert.Button.AddToClassList("x-alert--warning");
            var badge = HudText("", "x-alert__text");
            badge.style.marginLeft = 5f;
            badge.style.paddingLeft = 5f;
            badge.style.paddingRight = 5f;
            badge.style.paddingTop = 1f;
            badge.style.paddingBottom = 1f;
            badge.style.borderTopLeftRadius = 8f;
            badge.style.borderTopRightRadius = 8f;
            badge.style.borderBottomLeftRadius = 8f;
            badge.style.borderBottomRightRadius = 8f;
            badge.style.backgroundColor = new Color(1f, 0.82f, 0.36f, 0.22f);
            badge.style.fontSize = 11f;
            SetShown(badge, false);
            alert.Button.Add(badge);
            alert.CountLabel = badge;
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

        private void OnAlertClicked(HudAlert alert)
        {
            CloseBuildPicker();
            if (alert.Hotspots.Count > 0)
            {
                if (SelectedOverlay != alert.Mode) SetBuildBarOverlay(alert.Mode);
                if (alert.CycleIndex >= alert.Hotspots.Count) alert.CycleIndex = 0;
                Vector3 target = alert.Hotspots[alert.CycleIndex];
                alert.CycleIndex = (alert.CycleIndex + 1) % alert.Hotspots.Count;
                FocusCamera(target);
            }
            else
            {
                SetBuildBarOverlay(SelectedOverlay == alert.Mode ? CityOverlayMode.None : alert.Mode);
            }
            _audio?.PlayBuild();
        }

        private void ShowAlertOverlay(CityOverlayMode mode)
        {
            CloseBuildPicker();
            SetBuildBarOverlay(SelectedOverlay == mode ? CityOverlayMode.None : mode);
            _audio?.PlayBuild();
        }

        private static bool AlertShown(HudAlert alert) => Shown(alert.Button);

        // The HUD preview pins every warning on so it can measure them; the per-frame refresh leaves them alone then.
        private bool _hudWarningsPinned;

        private void SetHudWarning(HudAlert alert, bool visible)
        {
            if (!_hudWarningsPinned) SetShown(alert.Button, visible);
        }

        private void SetHudWarning(HudAlert alert, int count)
        {
            if (alert == null) return;
            if (alert.MissingSchools != alert.ShownMissingSchools)
            {
                alert.ShownMissingSchools = alert.MissingSchools;
                alert.Title.text = UiText.MissingSchoolNames(alert.MissingSchools);
            }
            if (alert.ShownCount != count)
            {
                alert.ShownCount = count;
                if (alert.CountLabel != null)
                {
                    bool hasBadge = count > 0;
                    if (hasBadge) alert.CountLabel.text = FormatAlertCount(count);
                    SetShown(alert.CountLabel, hasBadge);
                }
            }
            if (!_hudWarningsPinned) SetShown(alert.Button, count > 0);
        }

        private void RefreshHudOverlayButton()
        {
            if (_hudOverlayButton == null) return;
            bool selected = _openBuildCategory == _overlayCategory || SelectedOverlay != CityOverlayMode.None;
            _hudOverlayButton.EnableInClassList("x-icon-button--on", selected);
        }

        private void RefreshCityFeedButton()
        {
            if (_cityFeedButton == null) return;
            _cityFeedButton.EnableInClassList("x-icon-button--on", CityFeedOpen || _cityFeedUnread > 0);
        }

        private void ClearCityFeed()
        {
            Array.Clear(_cityFeed, 0, CityFeedCapacity);
            _cityFeedHead = 0;
            _cityFeedCount = 0;
            _cityFeedUnread = 0;
            _cityFeedVersion++;
            _cityFeedRenderedVersion = -1;
            RefreshCityFeedButton();
            if (CityFeedOpen) RefreshCityFeedPopover();
        }

        private void RecordCityFeed(string message, ChipKind accent, string icon, Vector3? focus, CityOverlayMode overlay)
        {
            if (string.IsNullOrEmpty(message)) return;
            double days = GameDays;
            long day = (long)days;
            int minutes = (int)GameClock.ClockMinutes(GameClock.CycleAt(DisplayTick, DisplayRemainder));
            string clockText = HudFormat.Day(UiText.Day, day) + " · " + HudFormat.Clock(minutes);

            _cityFeed[_cityFeedHead] = new CityFeedEntry
            {
                ClockText = clockText,
                Icon = icon,
                Message = message,
                Accent = accent,
                Focus = focus,
                Overlay = overlay
            };
            _cityFeedHead = (_cityFeedHead + 1) % CityFeedCapacity;
            if (_cityFeedCount < CityFeedCapacity) _cityFeedCount++;
            _cityFeedVersion++;
            if (CityFeedOpen)
                RefreshCityFeedPopover();
            else
                _cityFeedUnread++;
            RefreshCityFeedButton();
        }

        private void ToggleCityFeed()
        {
            if (MainMenuOpen || BudgetOpen || SettingsOpen || TrainBuilderOpen) return;
            if (CityFeedOpen)
            {
                ClosePopover();
                RefreshCityFeedButton();
                _audio?.PlayPanel(false);
                return;
            }
            if (_cityFeedPopover == null) BuildCityFeedPopover();
            CloseBuildPicker();
            OpenPopover(_cityFeedPopover);
            _cityFeedUnread = 0;
            RefreshCityFeedPopover();
            RefreshCityFeedButton();
            _audio?.PlayPanel(true);
        }

        private void BuildCityFeedPopover()
        {
            _cityFeedPopover = XUi.Panel();
            _cityFeedPopover.AddToClassList("x-popover");
            _cityFeedPopover.AddToClassList("x-popover--right");
            _cityFeedPopover.style.width = 304f;
            _cityFeedPopover.style.maxWidth = Length.Percent(92f);

            var title = HudText(UiText.CityFeedTitle, XUi.Title, "x-popover__title");
            _cityFeedPopover.Add(title);

            var scroll = CreatePopoverScroll(_cityFeedPopover);
            _cityFeedEmpty = HudText(UiText.CityFeedEmpty, XUi.Secondary);
            _cityFeedEmpty.style.paddingTop = 6f;
            _cityFeedEmpty.style.paddingBottom = 6f;
            scroll.Add(_cityFeedEmpty);

            for (int i = 0; i < CityFeedCapacity; i++)
            {
                int slot = i;
                var row = XUi.Styled(new Button(() => OnCityFeedItemClicked(slot)), "x-button", "x-button--secondary");
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.justifyContent = Justify.FlexStart;
                row.style.height = StyleKeyword.Auto;
                row.style.minHeight = 36f;
                row.style.paddingLeft = 8f;
                row.style.paddingRight = 8f;
                row.style.paddingTop = 6f;
                row.style.paddingBottom = 6f;
                row.style.marginBottom = 4f;

                var icon = HudIcon(UiIcon.Info, "x-toast__glyph");
                icon.style.marginRight = 8f;
                icon.style.flexShrink = 0f;
                row.Add(icon);

                var col = new VisualElement { pickingMode = PickingMode.Ignore };
                col.style.flexDirection = FlexDirection.Column;
                col.style.flexGrow = 1f;
                col.style.flexShrink = 1f;
                col.style.alignItems = Align.FlexStart;

                var clock = HudText("", XUi.Caption);
                clock.style.paddingLeft = 0f;
                clock.style.paddingRight = 0f;
                clock.style.paddingTop = 0f;
                clock.style.paddingBottom = 0f;
                clock.style.marginBottom = 1f;
                col.Add(clock);

                var msg = HudText("", XUi.Secondary);
                msg.style.whiteSpace = WhiteSpace.Normal;
                msg.style.paddingLeft = 0f;
                msg.style.paddingRight = 0f;
                msg.style.paddingTop = 0f;
                msg.style.paddingBottom = 0f;
                msg.style.unityTextAlign = TextAnchor.MiddleLeft;
                col.Add(msg);

                row.Add(col);

                var chevron = HudIcon(UiIcon.ChevronRight, "x-toast__chevron");
                chevron.style.flexShrink = 0f;
                row.Add(chevron);

                SetShown(row, false);
                scroll.Add(row);

                _feedRows[i] = row;
                _feedIcons[i] = icon;
                _feedClocks[i] = clock;
                _feedMessages[i] = msg;
                _feedChevrons[i] = chevron;
            }
        }

        private void RefreshCityFeedPopover()
        {
            if (_cityFeedPopover == null) return;
            if (_cityFeedRenderedVersion == _cityFeedVersion) return;
            _cityFeedRenderedVersion = _cityFeedVersion;

            SetShown(_cityFeedEmpty, _cityFeedCount == 0);
            for (int i = 0; i < _cityFeedCount; i++)
            {
                int ringIndex = (_cityFeedHead - 1 - i + CityFeedCapacity) % CityFeedCapacity;
                _feedRowRingIndex[i] = ringIndex;
                var entry = _cityFeed[ringIndex];

                _feedIcons[i].text = entry.Icon;
                _feedIcons[i].EnableInClassList("x-growth__score--good", entry.Accent == ChipKind.Good);
                _feedIcons[i].EnableInClassList("x-growth__score--danger", entry.Accent == ChipKind.Danger);
                _feedIcons[i].style.color = entry.Accent == ChipKind.Warning
                    ? new StyleColor(new Color(1f, 0.82f, 0.36f, 1f))
                    : new StyleColor(StyleKeyword.Null);

                _feedClocks[i].text = entry.ClockText;
                _feedMessages[i].text = entry.Message;
                bool actionable = entry.Focus.HasValue || entry.Overlay != CityOverlayMode.None;
                SetShown(_feedChevrons[i], actionable);
                SetShown(_feedRows[i], true);
            }
            for (int i = _cityFeedCount; i < CityFeedCapacity; i++)
                SetShown(_feedRows[i], false);
        }

        private void OnCityFeedItemClicked(int rowSlot)
        {
            if (rowSlot < 0 || rowSlot >= _cityFeedCount) return;
            var entry = _cityFeed[_feedRowRingIndex[rowSlot]];
            if (!entry.Focus.HasValue && entry.Overlay == CityOverlayMode.None) return;
            ClosePopover();
            RefreshCityFeedButton();
            if (entry.Overlay != CityOverlayMode.None) SetBuildBarOverlay(entry.Overlay);
            if (entry.Focus.HasValue) FocusCamera(entry.Focus.Value);
            _audio?.PlayBuild();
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
            float clockMinutes = GameClock.ClockMinutes(DisplayClockCycle);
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

        // A toast with a focus point flies the camera there when tapped, and every toast logs to the City Feed.
        private void ShowToast(string message, ChipKind accent, string icon, Vector3? focus = null,
            CityOverlayMode overlay = CityOverlayMode.None)
        {
            RecordCityFeed(message, accent, icon, focus, overlay);
            if (accent == ChipKind.Warning || accent == ChipKind.Danger)
            {
                _audio?.PlayAlert();
                XCityHaptics.Alert();
            }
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
            if (focus.HasValue || overlay != CityOverlayMode.None) root.Add(HudIcon(UiIcon.ChevronRight, "x-toast__chevron"));
            root.RegisterCallback<ClickEvent>(_ =>
            {
                if (overlay != CityOverlayMode.None) SetBuildBarOverlay(overlay);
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
