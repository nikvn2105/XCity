using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private enum FollowKind
        {
            None,
            Vehicle,
            Helicopter,
            Vessel,
            Freight
        }

        private CityEmergencySystem _emergencies;
        private CityOverlaySystem _overlays;
        private CityOverlaySystem _dirtyWater;
        private XCityAudioSystem _audio;

        private float _simSpeed = 1f;
        private float _rciRefreshTimer;
        private RectTransform _rciResFill;
        private RectTransform _rciComFill;
        private RectTransform _rciIndFill;
        private RectTransform _rciOfficeFill;

        private Button _lightButton;
        private Button _followButton;
        private Button _audioButton;

        private FollowKind _followKind;
        private int _followIndex = -1;
        private int _followCursor;
        private string _followLabel;
        private bool _driverView;
        private bool FollowingRoadVehicle => _followKind is FollowKind.Vehicle or FollowKind.Freight;
        private float _driverLookYaw;
        private Quaternion _driverHeading;

        private void SetupUXSystems()
        {
            _emergencies = new CityEmergencySystem(_city, CellSize, _vertexColorMat, transform);
            _emergencies.SetPreviewMode(_previewOutput != null);
            _vehicles.SetEmergencySystem(_emergencies);
            _helicopters.SetEmergencySystem(_emergencies);
            var overlayShader = Resources.Load<Shader>("XCityOverlay");
            _overlays = new CityOverlaySystem(_city, CellSize,
                overlayShader != null ? new Material(overlayShader) : _vertexColorMat, _legacyWorldRoot);
            Shader.SetGlobalFloat("_XCityInfoView", 0f);
            // Translucent tint so the water shader still shows under polluted water.
            var tintShader = Resources.Load<Shader>("XCityWaterTint");
            _dirtyWater = new CityOverlaySystem(_city, CellSize,
                tintShader != null ? new Material(tintShader) : _vertexColorMat, _legacyWorldRoot);
            _dirtyWater.SetMode(CityOverlayMode.PollutedWater);
            _audio = new XCityAudioSystem(transform, _previewOutput != null);
            if (_audio.Enabled) _vehicles.BusStopped += PlayBusStop;
            _emergencies.OnFireStarted += () =>
            {
                ShowToast(UiText.FireStarted, UiTheme.Danger, UiIcon.Fire, _emergencies.FireWorldPos);
                RefreshHUD();
            };
        }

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

        private bool TryEnterDriverView()
        {
            if (!TryGetFollowedDriverPose(out var roadPosition, out var eye, out var heading, out var driverCabin))
                return false;
            CancelGesture();
            StopCameraInertia();
            _driverView = true;
            SetCameraPitchControlsVisible(false);
            _driverLookYaw = 0f;
            _driverHeading = heading;
            _vehicles.SetDriverViewVehicle(_followIndex);
            ShowDriverCabin(driverCabin);
            ApplyDriverCamera(roadPosition, eye);
            RefreshUXButtons();
            RefreshHUD();
            return true;
        }

        private bool TryGetFollowedDriverPose(out Vector3 roadPosition, out Vector3 eye, out Quaternion heading,
            out DriverCabinKind cabin) => _followKind == FollowKind.Freight
            ? _vehicles.TryGetFreightDriverPose(_followIndex, out roadPosition, out eye, out heading, out cabin)
            : _vehicles.TryGetDriverPose(_followIndex, out roadPosition, out eye, out heading, out cabin);

        private void ExitDriverView()
        {
            if (!_driverView) return;
            _driverView = false;
            SetCameraPitchControlsVisible(true);
            _vehicles.SetDriverViewVehicle(0);
            ShowDriverCabin(DriverCabinKind.None);
            StopCameraInertia();
            UpdateCameraTransform();
        }

        private void ApplyDriverCamera(Vector3 roadPosition, Vector3 eye)
        {
            _camTarget = roadPosition;
            _cam.transform.SetPositionAndRotation(eye,
                _driverHeading * Quaternion.Euler(0f, _driverLookYaw, 0f) * Quaternion.Euler(DriverViewPitch, 0f, 0f));
            if (_driverCabin != null && _driverCabin.gameObject.activeSelf)
                _driverCabin.SetPositionAndRotation(eye, _driverHeading);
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
                bool canEnterDriverView = FollowingRoadVehicle && !_driverView;
                _followButton.GetComponentInChildren<Text>().text = _followKind == FollowKind.None || canEnterDriverView
                    ? UiIcon.Eye : UiIcon.Close;
                _followButton.image.color = _followKind == FollowKind.None ? Color.clear : UiTheme.HudAccent;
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
            var economy = _worldV2?.City.Economy;
            float r = ((economy?.ResidentialDemand ?? _city.ResidentialDemand) + 100) / 200f;
            float c = ((economy?.CommercialDemand ?? _city.CommercialDemand) + 100) / 200f;
            float ind = ((economy?.IndustrialDemand ?? _city.IndustrialDemand) + 100) / 200f;
            _rciResFill.anchorMax = new Vector2(1f, r);
            _rciComFill.anchorMax = new Vector2(1f, c);
            _rciIndFill.anchorMax = new Vector2(1f, ind);
            var office = _rciOfficeFill.parent.gameObject;
            if (office.activeSelf != (economy == null)) office.SetActive(economy == null);
            if (economy == null) _rciOfficeFill.anchorMax = new Vector2(1f, _city.OfficeDemand / 100f);
            RefreshGrowthOutlook();
        }

        private bool TryBeginFollowFromPointer(Vector2 position)
        {
            if (_cam == null) return false;
            Ray ray = _cam.ScreenPointToRay(position);
            float bestDist = float.PositiveInfinity;
            FollowKind bestKind = FollowKind.None;
            int bestIndex = -1;

            if (_helicopters != null && _helicopters.TryPickHelicopter(ray, out int hIdx, out float hDist) && hDist < bestDist)
            {
                bestDist = hDist;
                bestKind = FollowKind.Helicopter;
                bestIndex = hIdx;
            }
            if (_watercraft != null && _watercraft.TryPickVessel(ray, out int sIdx, out float sDist) && sDist < bestDist)
            {
                bestDist = sDist;
                bestKind = FollowKind.Vessel;
                bestIndex = sIdx;
            }
            if (_vehicles != null && _vehicles.TryPickVehicle(ray, out int vIdx, out float vDist) && vDist < bestDist)
            {
                bestDist = vDist;
                bestKind = FollowKind.Vehicle;
                bestIndex = vIdx;
            }

            if (_vehicles != null && _vehicles.TryPickFreightTruck(ray, out int truckId, out float truckDist) && truckDist < bestDist)
            {
                bestKind = FollowKind.Freight;
                bestIndex = truckId;
            }
            if (bestKind == FollowKind.None) return false;
            SetFollowTarget(bestKind, bestIndex);
            return true;
        }

        private void CycleFollowView()
        {
            if (_followKind == FollowKind.None) BeginNextFollow();
            else if (_driverView || !FollowingRoadVehicle || !TryEnterDriverView()) ClearFollow();
        }

        private void BeginNextFollow()
        {
            int vehicles = _vehicles?.ActiveCount ?? 0;
            int freight = _vehicles?.FreightTruckCount ?? 0;
            if (vehicles + freight > 0)
            {
                int nextRoad = _followCursor++ % (vehicles + freight);
                if (nextRoad < vehicles) SetFollowTarget(FollowKind.Vehicle, nextRoad);
                else SetFollowTarget(FollowKind.Freight, _vehicles.FreightTruckIdAt(nextRoad - vehicles));
                return;
            }

            int helicopters = _helicopters?.ActiveCount ?? 0;
            int vessels = _watercraft?.ActiveCount ?? 0;
            if (helicopters + vessels == 0) return;
            int nextOther = _followCursor++ % (helicopters + vessels);
            if (nextOther < helicopters) SetFollowTarget(FollowKind.Helicopter, nextOther);
            else SetFollowTarget(FollowKind.Vessel, nextOther - helicopters);
        }

        private void SetFollowTarget(FollowKind kind, int index)
        {
            ExitDriverView();
            _cameraHeightOffset = 0f;
            _followKind = kind;
            // Vehicles despawn and shift list positions, so follow them by a stable id instead.
            _followIndex = kind == FollowKind.Vehicle && _vehicles != null ? _vehicles.VehicleIdAt(index)
                : kind == FollowKind.Vessel && _watercraft != null ? _watercraft.VesselIdAt(index) : index;
            _vehicles?.SetFollowedVehicle(FollowingRoadVehicle ? _followIndex : 0);
            _inspectedCell = null;
            if (!ViewingMap) SelectTool(BuildTool.Pan);
            _camDistance = Mathf.Min(_camDistance, 26f);
            UpdateFollowFocusLabel();
            _audio?.PlayBuild();
            RefreshUXButtons();
            RefreshHUD();
        }

        private void ClearFollow()
        {
            if (_followKind == FollowKind.None) return;
            ExitDriverView();
            _vehicles?.SetFollowedVehicle(0);
            _followKind = FollowKind.None;
            _followIndex = -1;
            _followLabel = null;
            RefreshUXButtons();
            RefreshHUD();
        }

        private void UpdateFollowFocusLabel()
        {
            if (!TryReadFollowFocus(out _, out _followLabel))
            {
                _vehicles?.SetFollowedVehicle(0);
                _followKind = FollowKind.None;
                _followIndex = -1;
                _followLabel = null;
            }
        }

        private bool TryReadFollowFocus(out Vector3 pos, out string label)
        {
            switch (_followKind)
            {
                case FollowKind.Helicopter:
                    if (_helicopters != null && _helicopters.TryGetHelicopterFocus(_followIndex, out pos, out label))
                        return true;
                    break;
                case FollowKind.Vessel:
                    if (_watercraft != null && _watercraft.TryGetVesselFocus(_followIndex, out pos, out label))
                        return true;
                    break;
                case FollowKind.Freight:
                    if (_vehicles != null && _vehicles.TryGetFreightFocus(_followIndex, out pos, out label))
                        return true;
                    break;
                case FollowKind.Vehicle:
                    if (_vehicles != null && _vehicles.TryGetVehicleFocus(_followIndex, out pos, out label))
                        return true;
                    break;
            }
            pos = default;
            label = null;
            return false;
        }

        private void UpdateUXInView(WorldView view)
        {
            _overlays?.SetView(view);
            _dirtyWater?.SetView(view);
        }

        private void LateUpdateUX()
        {
            _vehicles?.RefreshFreightVisibility();
            _overlays?.Update();
            UpdateDistrictLabels();
            _dirtyWater?.Update();

            _rciRefreshTimer += Time.unscaledDeltaTime;
            if (_rciRefreshTimer >= 1.2f)
            {
                _rciRefreshTimer = 0f;
                RefreshRciBars();
            }

            if (_driverView)
            {
                if (TryGetFollowedDriverPose(out var roadPosition, out var eye, out var heading, out _))
                {
                    _driverHeading = Quaternion.Slerp(_driverHeading, heading, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
                    ApplyDriverCamera(roadPosition, eye);
                }
                else ClearFollow();
            }
            else if (_followKind != FollowKind.None)
            {
                if (TryReadFollowFocus(out Vector3 focus, out string label))
                {
                    _followLabel = label;
                    float alpha = 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime);
                    _camTarget = Vector3.Lerp(_camTarget, focus, alpha);
                    UpdateCameraTransform();
                }
                else
                {
                    ClearFollow();
                }
            }
        }

        private string GetUXStatusPrefix()
        {
            if (_driverView) return UiText.DriverViewStatus(_followLabel);
            if (_followKind != FollowKind.None && !string.IsNullOrEmpty(_followLabel))
                return UiText.FollowViewStatus(_followLabel, FollowingRoadVehicle);
            if (_emergencies != null && !string.IsNullOrEmpty(_emergencies.StatusBanner))
                return _emergencies.StatusBanner;
            return null;
        }

        private void DisposeUXSystems()
        {
            _emergencies?.Dispose();
            _overlays?.Dispose();
            _dirtyWater?.Dispose();
            _audio?.Dispose();
            DisposeDriverCabins();
        }
    }
}
