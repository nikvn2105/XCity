using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private XCityAudioSystem _audio;

        private float _simSpeed = 1f;
        private RectTransform _rciResFill;
        private RectTransform _rciComFill;
        private RectTransform _rciIndFill;
        private RectTransform _rciOfficeFill;

        private Button _lightButton;
        private Button _followButton;
        private Button _audioButton;

        private V2.EntityId _followVehicle;
        private int _followCursor, _followFleetRevision;
        private bool _driverView;
        private float _driverLookYaw;
        private Quaternion _driverHeading;

        private void SetupUXToolbar(Transform buttons)
        {
            _lightButton = CreateIconButton(buttons, UiIcon.LightAuto, "Btn_Light", UiTheme.BodySize);
            _lightButton.image.color = Color.clear;
            _lightButton.onClick.AddListener(CycleLightingMode);

            _followButton = CreateIconButton(buttons, UiIcon.Eye, "Btn_Follow", UiTheme.BodySize);
            _followButton.onClick.AddListener(CycleFollowView);

            _audioButton = CreateIconButton(buttons, UiIcon.VolumeOn, "Btn_Audio", UiTheme.BodySize);
            _audioButton.image.color = Color.clear;
            _audioButton.onClick.AddListener(ToggleAudioMute);

            Button settingsButton = CreateIconButton(buttons, UiIcon.Settings, "Btn_Settings", UiTheme.BodySize);
            settingsButton.image.color = UiTheme.HudInset;
            settingsButton.onClick.AddListener(ToggleSettings);

            RefreshUXButtons();
            RefreshRciBars();
        }

        private void ApplyDriverCamera(Vector3 roadPosition, Vector3 eye)
        {
            _camTarget = roadPosition;
            _cam.transform.SetPositionAndRotation(eye,
                _driverHeading * Quaternion.Euler(0f, _driverLookYaw, 0f) * Quaternion.Euler(DriverViewPitch, 0f, 0f));
            UpdateAtmosphereRanges();
        }

        private static RectTransform CreateDemandBar(Transform parent, Font font, string code, Color barColor)
        {
            var slot = CreatePanel(parent, "Demand_" + code, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                UiTheme.Inset);

            var fillGo = CreatePanel(slot.transform, "Fill", new Vector2(0f, 0f), new Vector2(1f, 0.5f),
                new Vector2(2f, 2f), new Vector2(-2f, -2f), barColor);
            var fillRt = fillGo.GetComponent<RectTransform>();

            var txtObj = new GameObject("Code");
            txtObj.transform.SetParent(slot.transform, false);
            var tr = txtObj.AddComponent<RectTransform>();
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = Vector2.zero;
            tr.offsetMax = Vector2.zero;
            var txt = txtObj.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = 13;
            txt.text = code;
            txt.color = Color.white;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.raycastTarget = false;

            return fillRt;
        }

        private static Button CreateCompactButton(Transform parent, Font font, string label, string name)
        {
            Button btn = CreateHudButton(parent, font, label, name);
            Text txt = btn.GetComponentInChildren<Text>();
            if (txt != null) txt.fontSize = UiTheme.SmallSize;
            return btn;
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
            if (_lightButton != null && _dayNight != null)
            {
                _lightButton.GetComponentInChildren<Text>().text = _dayNight.Mode switch
                {
                    LightingMode.Day => UiIcon.Day,
                    LightingMode.Sunset => UiIcon.Sunset,
                    LightingMode.Night => UiIcon.Night,
                    _ => UiIcon.LightAuto
                };
            }

            if (_followButton != null)
            {
                bool canEnterDriverView = _followVehicle.IsValid && !_driverView;
                _followButton.GetComponentInChildren<Text>().text = !_followVehicle.IsValid || canEnterDriverView
                    ? UiIcon.Eye : UiIcon.Close;
                _followButton.image.color = !_followVehicle.IsValid ? Color.clear : UiTheme.HudAccent;
            }

            if (_cameraHeightStick != null) _cameraHeightStick.gameObject.SetActive(!_driverView);
            if (_cameraZoomStick != null) _cameraZoomStick.gameObject.SetActive(!_driverView);

            if (_audioButton != null && _audio != null)
            {
                _audioButton.GetComponentInChildren<Text>().text = _audio.Muted ? UiIcon.VolumeOff : UiIcon.VolumeOn;
            }
        }

        private void RefreshRciBars()
        {
            if (_rciResFill == null) return;
            // Bars show the simulation's own demand (-100..100) as a 0..1 fill.
            var economy = _worldV2.City.Economy;
            float r = (economy.ResidentialDemand + 100) / 200f;
            float c = (economy.CommercialDemand + 100) / 200f;
            float ind = (economy.IndustrialDemand + 100) / 200f;
            _rciResFill.anchorMax = new Vector2(1f, r);
            _rciComFill.anchorMax = new Vector2(1f, c);
            _rciIndFill.anchorMax = new Vector2(1f, ind);
            var office = _rciOfficeFill.parent.gameObject;
            if (!office.activeSelf) office.SetActive(true);
            _rciOfficeFill.anchorMax = new Vector2(1f, Mathf.Clamp01(economy.OfficeDemand / 100f));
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
