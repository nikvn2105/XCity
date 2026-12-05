using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private XCityAudioSystem _audio;

        private float _simSpeed = 1f;
        private readonly VisualElement[] _demandFills = new VisualElement[4];
        private VisualElement _moreMenu;
        private Label _lightIcon, _lightLabel, _followIcon, _followLabel, _audioIcon, _audioLabel;
        private Button _stopFollowChip;

        private V2.EntityId _followVehicle;
        private int _followCursor, _followFleetRevision;
        private bool _driverView;
        private float _driverLookYaw;
        private Quaternion _driverHeading;

        // Residential, commercial, industrial and office demand as four thin bars, coloured by zone.
        private Button CreateDemandBars()
        {
            var bars = XUi.Styled(new Button(ToggleGrowthOutlook), "x-demand");
            string[] zones = { "--zone-residential", "--zone-commercial", "--zone-industrial", "--zone-office" };
            for (int i = 0; i < _demandFills.Length; i++)
            {
                var bar = HudBox("x-demand__bar");
                _demandFills[i] = HudBox("x-demand__fill");
                _demandFills[i].AddToClassList("x-demand__fill" + zones[i]);
                bar.Add(_demandFills[i]);
                bars.Add(bar);
            }
            return bars;
        }

        private void ToggleMoreMenu()
        {
            if (PopoverOpen(_moreMenu))
            {
                ClosePopover();
                return;
            }
            if (_moreMenu == null)
            {
                _moreMenu = XUi.Panel();
                _moreMenu.AddToClassList("x-popover");
                _moreMenu.AddToClassList("x-popover--right");
                _moreMenu.Add(CreateMenuRow(CycleLightingMode, out _lightIcon, out _lightLabel));
                _moreMenu.Add(CreateMenuRow(() =>
                {
                    CycleFollowView();
                    ClosePopover();
                }, out _followIcon, out _followLabel));
                _moreMenu.Add(CreateMenuRow(ToggleAudioMute, out _audioIcon, out _audioLabel));
            }
            RefreshUXButtons();
            OpenPopover(_moreMenu);
        }

        private static Button CreateMenuRow(System.Action action, out Label icon, out Label label)
        {
            var row = XUi.Styled(new Button(action), "x-menu__row");
            icon = HudIcon("", "x-menu__icon");
            label = HudText("", XUi.Body, "x-menu__label");
            row.Add(icon);
            row.Add(label);
            return row;
        }

        private void ApplyDriverCamera(Vector3 roadPosition, Vector3 eye)
        {
            _camTarget = roadPosition;
            _cam.transform.SetPositionAndRotation(eye,
                _driverHeading * Quaternion.Euler(0f, _driverLookYaw, 0f) * Quaternion.Euler(DriverViewPitch, 0f, 0f));
            UpdateAtmosphereRanges();
        }

        private void CycleLightingMode()
        {
            _dayNight?.CycleMode();
            _audio?.PlayBuild();
            RefreshUXButtons();
        }

        private void ToggleAudioMute()
        {
            _audio?.ToggleMute();
            RefreshUXButtons();
        }

        private void RefreshUXButtons()
        {
            if (_lightIcon != null && _dayNight != null)
            {
                var mode = _dayNight.Mode;
                _lightIcon.text = mode switch
                {
                    LightingMode.Day => UiIcon.Day,
                    LightingMode.Sunset => UiIcon.Sunset,
                    LightingMode.Night => UiIcon.Night,
                    _ => UiIcon.LightAuto
                };
                _lightLabel.text = mode switch
                {
                    LightingMode.Day => UiText.LightDay,
                    LightingMode.Sunset => UiText.LightSunset,
                    LightingMode.Night => UiText.LightNight,
                    _ => UiText.LightAuto
                };
            }

            // The row names what a tap does next: follow a car, ride along, then stop.
            if (_followIcon != null)
            {
                _followIcon.text = _driverView ? UiIcon.Close : UiIcon.Eye;
                _followLabel.text = _driverView ? UiText.StopFollowing :
                    _followVehicle.IsValid ? UiText.DriverView : UiText.FollowVehicle;
            }
            SetShown(_stopFollowChip, _followVehicle.IsValid);
            SetShown(_cameraHeightSlider, !_driverView);
            SetShown(_cameraZoomSlider, !_driverView);

            if (_audioIcon != null && _audio != null)
            {
                _audioIcon.text = _audio.Muted ? UiIcon.VolumeOff : UiIcon.VolumeOn;
                _audioLabel.text = _audio.Muted ? UiText.AudioOff : UiText.AudioOn;
            }
        }

        private void RefreshRciBars()
        {
            if (_demandFills[0] == null) return;
            var economy = _worldV2.City.Economy;
            _demandFills[0].style.height = Length.Percent(HudFormat.DemandFill(economy.ResidentialDemand) * 100f);
            _demandFills[1].style.height = Length.Percent(HudFormat.DemandFill(economy.CommercialDemand) * 100f);
            _demandFills[2].style.height = Length.Percent(HudFormat.DemandFill(economy.IndustrialDemand) * 100f);
            _demandFills[3].style.height = Length.Percent(HudFormat.OfficeFill(economy.OfficeDemand) * 100f);
            RefreshGrowthOutlook();
        }

        private void CycleFollowView()
        {
            if (_driverView) ClearFollow();
            else if (_followVehicle.IsValid)
            {
                CancelGesture();
                StopCameraInertia();
                _driverView = true;
                _driverLookYaw = 0;
                SetCameraPitchControlsVisible(false);
                _worldV2.SetDriverVehicle(_followVehicle, _cam.transform);
                RefreshUXButtons();
            }
            else
            {
                if (!ViewingMap) SelectTool(BuildTool.Pan);
                if (!_worldV2.TryNextVehicle(ref _followCursor, out _followVehicle)) return;
                _followFleetRevision = _worldV2.FleetRevision;
                _cameraHeightOffset = 0;
                _camDistance = Mathf.Min(_camDistance, 26);
                _audio?.PlayBuild();
                RefreshUXButtons();
            }
        }

        private void ClearFollow()
        {
            if (!_followVehicle.IsValid) return;
            _followVehicle = default;
            if (_driverView)
            {
                _driverView = false;
                _worldV2.SetDriverVehicle(default, null);
                SetCameraPitchControlsVisible(true);
                StopCameraInertia();
                UpdateCameraTransform();
            }
            RefreshUXButtons();
        }

        private void UpdateVehicleFollowV2()
        {
            if (!_followVehicle.IsValid) return;
            if (_followFleetRevision != _worldV2.FleetRevision || !_worldV2.TryVehiclePose(_followVehicle, out var position, out var forward))
            {
                ClearFollow();
                return;
            }
            if (_driverView)
            {
                _driverHeading = Quaternion.LookRotation(forward, Vector3.up);
                ApplyDriverCamera(position, position + forward * .8f + Vector3.up * 1.35f);
            }
            else
            {
                _camTarget = Vector3.Lerp(_camTarget, position, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
                UpdateCameraTransform();
            }
        }
    }
}
