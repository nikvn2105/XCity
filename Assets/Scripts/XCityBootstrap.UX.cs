using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private enum FollowKind : byte { None, Vehicle, Citizen }

        private const float CitizenLookYawLimit = 85f;
        private const float CitizenFpvPitch = 2f;
        private const float CitizenSidewalkOffset = 0.18f;
        private const float CitizenEyeHeight = 1.62f;

        private XCityAudioSystem _audio;

        private float _simSpeed = 1f;
        private readonly VisualElement[] _demandFills = new VisualElement[4];
        private VisualElement _moreMenu;
        private Label _lightIcon, _lightLabel, _followIcon, _followLabel, _audioIcon, _audioLabel;
        private Button _followTargetChip, _followNextChip, _followModeChip, _stopFollowChip;
        private Label _followTargetIcon, _followTargetLabel, _followJourneyLabel, _followModeLabel;
        private float _followJourneyRefreshTimer;
        private readonly List<V2.EntityId> _followNearbyBuildings = new List<V2.EntityId>(16);

        private FollowKind _followKind;
        private V2.EntityId _followTarget;
        private int _followCursor, _followFleetRevision;
        private bool _driverView;
        private float _driverLookYaw;
        private Quaternion _driverHeading = Quaternion.identity;
        private float _followHeadingYaw;
        private bool _followHeadingInitialized;
        private Vector3 _citizenFpvForward = Vector3.forward;
        private bool _citizenFpvInitialized;
        private float _citizenLastPhase;
        private float _citizenBobWeight;

        private bool IsFollowing => _followKind != FollowKind.None && _followTarget.IsValid;
        private float FirstPersonLookYawLimit => _followKind == FollowKind.Citizen ? CitizenLookYawLimit : DriverLookYawLimit;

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
                var scroll = CreatePopoverScroll(_moreMenu);
                scroll.Add(CreateMenuRow(CycleLightingMode, out _lightIcon, out _lightLabel));
                scroll.Add(CreateMenuRow(() =>
                {
                    CycleFollowView();
                    ClosePopover();
                }, out _followIcon, out _followLabel));
                scroll.Add(CreateMenuRow(ToggleAudioMute, out _audioIcon, out _audioLabel));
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

        private void ApplyDriverCamera(Vector3 focusPosition, Vector3 eye, float pitchDeg)
        {
            _camTarget = focusPosition;
            Quaternion rotation = _driverHeading * Quaternion.Euler(0f, _driverLookYaw, 0f) * Quaternion.Euler(pitchDeg, 0f, 0f);
#if XCITY_CAPTURE_PREVIEW
            if (_demoTrailerStep > 0f) BlendTrailerDriverPose(ref eye, ref rotation);
#endif
            _cam.transform.SetPositionAndRotation(eye, rotation);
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

        private string DescribeRouteEndpointV2(V2.LaneId laneId, bool isOrigin)
        {
            if (!laneId.IsValid || _worldV2 == null) return "";
            var city = _worldV2.City;
            var lanes = city.Lanes;
            if (lanes == null) return "";
            V2.EdgeLane edgeLane;
            if (!laneId.IsConnector)
            {
                if ((uint)laneId.Index >= (uint)lanes.EdgeLanes.Count) return "";
                edgeLane = lanes.EdgeLanes[laneId.Index];
            }
            else
            {
                if ((uint)laneId.Index >= (uint)lanes.Connectors.Count) return "";
                var conn = lanes.Connectors[laneId.Index];
                var refLane = isOrigin ? conn.Incoming : conn.Outgoing;
                if ((uint)refLane.Index >= (uint)lanes.EdgeLanes.Count) return "";
                edgeLane = lanes.EdgeLanes[refLane.Index];
            }

            var endpointNodeId = isOrigin ? edgeLane.FromNode : edgeLane.ToNode;
            if (city.Roads.TryGetNode(endpointNodeId, out var node) && node.IsMapGate)
                return "Cửa ngõ";

            var samplePos = isOrigin ? edgeLane.StartPos : edgeLane.EndPos;
            var bounds = new V2.Bounds2D(samplePos.X - 24f, samplePos.Z - 24f, samplePos.X + 24f, samplePos.Z + 24f);
            city.Buildings.QueryBuildings(bounds, _followNearbyBuildings);
            float bestDistSq = float.PositiveInfinity;
            string bestName = null;
            for (int i = 0; i < _followNearbyBuildings.Count; i++)
            {
                if (!city.Buildings.TryGet(_followNearbyBuildings[i], out var b)) continue;
                bool sameRoad = b.Access.EdgeId == edgeLane.EdgeId;
                float dx = b.Position.X - samplePos.X;
                float dz = b.Position.Z - samplePos.Z;
                float dSq = dx * dx + dz * dz;
                if (sameRoad) dSq *= 0.25f;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestName = !string.IsNullOrEmpty(b.SlotName) ? b.SlotName : UiText.InspectorBuildingType(b.Type);
                }
            }
            if (!string.IsNullOrEmpty(bestName)) return bestName;
            if (city.Roads.TryGetEdge(edgeLane.EdgeId, out var road))
                return UiText.RoadKind(road.Kind);
            return "";
        }

        private string BuildFollowJourneyTextV2()
        {
            if (!IsFollowing || _worldV2 == null) return "";
            if (_followKind == FollowKind.Vehicle)
            {
                var fleet = _worldV2.City.Roads.ActiveFleet;
                if (fleet == null || !fleet.TryGetVehicle(_followTarget, out var agent)) return "";
                string routeText = "";
                if (fleet.TryGetVehicleEndpoints(_followTarget, out var originLane, out var destLane))
                {
                    string origin = DescribeRouteEndpointV2(originLane, isOrigin: true);
                    string dest = DescribeRouteEndpointV2(destLane, isOrigin: false);
                    if (origin.Length > 0 && dest.Length > 0)
                        routeText = $"{origin} → {dest}";
                    else if (dest.Length > 0)
                        routeText = dest;
                    else if (origin.Length > 0)
                        routeText = origin;
                }
                string payloadText = "";
                if (agent.Role == V2.VehicleRole.Bus)
                {
                    int onboard = _worldV2.TransitOperations != null
                        ? System.Math.Min(V2.TransitOperationsV2.BusCapacity, _worldV2.TransitOperations.TotalOnboardRiders)
                        : 0;
                    payloadText = onboard > 0 ? $"{onboard}/{V2.TransitOperationsV2.BusCapacity} HK" : $"0/{V2.TransitOperationsV2.BusCapacity} HK";
                }
                else if (agent.Role == V2.VehicleRole.Freight)
                {
                    payloadText = (agent.VisualVariant & 1) != 0 ? "18t hàng" : "8t hàng";
                }
                else if (agent.Role == V2.VehicleRole.Garbage)
                {
                    payloadText = "Thu gom rác";
                }
                if (routeText.Length > 0 && payloadText.Length > 0) return $"{routeText} · {payloadText}";
                return routeText.Length > 0 ? routeText : payloadText;
            }

            if (_worldV2.TryCitizenPose(_followTarget, out var cPos, out _, out _))
            {
                var bounds = new V2.Bounds2D(cPos.x - 20f, cPos.z - 20f, cPos.x + 20f, cPos.z + 20f);
                _worldV2.City.Buildings.QueryBuildings(bounds, _followNearbyBuildings);
                for (int i = 0; i < _followNearbyBuildings.Count; i++)
                {
                    if (_worldV2.City.Buildings.TryGet(_followNearbyBuildings[i], out var b))
                        return !string.IsNullOrEmpty(b.SlotName) ? b.SlotName : UiText.InspectorBuildingType(b.Type);
                }
            }
            return "";
        }

        private void FollowNextAgentV2()
        {
            if (_worldV2 == null) return;
            if (_worldV2.TryNextVehicle(ref _followCursor, out var vehicleId))
                StartFollowingVehicle(vehicleId);
        }

        private string CurrentFollowTargetLabel()
        {
            if (_followKind == FollowKind.Citizen) return UiText.FollowPedestrian;
            if (_followKind == FollowKind.Vehicle && _worldV2 != null &&
                _worldV2.TryGetVehicle(_followTarget, out var agent))
                return UiText.FollowVehicleLabel(agent.Role, agent.VisualVariant);
            return UiText.FollowVehicle;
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

            bool following = IsFollowing;
            // The menu row names what a tap does next: follow a vehicle, enter first-person, then stop.
            if (_followIcon != null)
            {
                _followIcon.text = _driverView ? UiIcon.Close : UiIcon.Eye;
                _followLabel.text = _driverView ? UiText.StopFollowing :
                    following ? UiText.FollowFirstPerson : UiText.FollowVehicle;
            }
            if (_followTargetIcon != null)
                _followTargetIcon.text = _followKind == FollowKind.Citizen ? UiIcon.People : UiIcon.Road;
            if (_followTargetLabel != null)
                _followTargetLabel.text = following ? CurrentFollowTargetLabel() : "";
            if (_followJourneyLabel != null)
            {
                string journey = following ? BuildFollowJourneyTextV2() : "";
                _followJourneyLabel.text = journey;
                SetShown(_followJourneyLabel, journey.Length > 0);
            }
            if (_followModeLabel != null)
                _followModeLabel.text = _driverView ? UiText.FollowOutsideView : UiText.FollowFirstPerson;

            SetShown(_followTargetChip, following);
            SetShown(_followNextChip, following);
            SetShown(_followModeChip, following);
            SetShown(_stopFollowChip, following);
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

        private bool TryTapFollowAgentV2(Vector2 screenPosition)
        {
            if (_worldV2 == null || _cam == null) return false;
            var ray = _cam.ScreenPointToRay(screenPosition);
            bool hitVehicle = _worldV2.TryPickVehicle(ray, out var vehicleId, out float vScore, out float vDist);
            bool hitCitizen = _worldV2.TryPickCitizen(ray, out var citizenId, out float cScore, out float cDist);
            if (!hitVehicle && !hitCitizen) return false;
            bool pickCitizen = hitCitizen && (!hitVehicle ||
                cScore < vScore - 0.08f || (Mathf.Abs(cScore - vScore) <= 0.08f && cDist < vDist));
            if (pickCitizen) StartFollowingCitizen(citizenId);
            else StartFollowingVehicle(vehicleId);
            return true;
        }

        private void StartFollowingVehicle(V2.EntityId vehicleId)
        {
            if (_worldV2 == null || !vehicleId.IsValid) return;
            if (!ViewingMap) SelectTool(BuildTool.Pan);
            if (_infoOpen) CloseInfoView();
            CancelGesture();
            StopCameraInertia();
            _followKind = FollowKind.Vehicle;
            _followTarget = vehicleId;
            _followFleetRevision = _worldV2.FleetRevision;
            _driverView = false;
            _driverLookYaw = 0f;
            _worldV2.SetDriverVehicle(default, null);
            _worldV2.SetHiddenCitizen(default);
            SetCameraPitchControlsVisible(true);
            _cameraHeightOffset = 0f;
            _camDistance = Mathf.Clamp(_camDistance, MinCamDistance, 26f);
            _followHeadingInitialized = false;
            if (_worldV2.TryVehiclePose(vehicleId, out var pos, out var forward))
            {
                InitFollowHeading(forward);
                _camTarget = pos + Vector3.up * 0.9f;
            }
            _audio?.PlayBuild();
            RefreshUXButtons();
            UpdateCameraTransform();
        }

        private void StartFollowingCitizen(V2.EntityId citizenId)
        {
            if (_worldV2 == null || !citizenId.IsValid) return;
            if (!ViewingMap) SelectTool(BuildTool.Pan);
            if (_infoOpen) CloseInfoView();
            CancelGesture();
            StopCameraInertia();
            _followKind = FollowKind.Citizen;
            _followTarget = citizenId;
            _followFleetRevision = _worldV2.FleetRevision;
            _driverView = false;
            _driverLookYaw = 0f;
            _worldV2.SetDriverVehicle(default, null);
            _worldV2.SetHiddenCitizen(default);
            SetCameraPitchControlsVisible(true);
            _cameraHeightOffset = 0f;
            _camDistance = Mathf.Clamp(_camDistance, MinCamDistance, 12f);
            _followHeadingInitialized = false;
            _citizenFpvInitialized = false;
            _citizenBobWeight = 0f;
            if (_worldV2.TryCitizenPose(citizenId, out var pos, out var forward, out float phase))
            {
                InitFollowHeading(forward);
                _camTarget = pos + Vector3.up * 1.15f;
                _citizenLastPhase = phase;
            }
            _audio?.PlayBuild();
            RefreshUXButtons();
            UpdateCameraTransform();
        }

        private void ToggleFollowPerspective()
        {
            if (!IsFollowing || _worldV2 == null) return;
            CancelGesture();
            StopCameraInertia();
            if (_driverView)
            {
                _driverView = false;
                _driverLookYaw = 0f;
                _worldV2.SetDriverVehicle(default, null);
                _worldV2.SetHiddenCitizen(default);
                SetCameraPitchControlsVisible(true);
                _followHeadingInitialized = false;
                UpdateCameraTransform();
            }
            else
            {
                _driverView = true;
                _driverLookYaw = 0f;
                SetCameraPitchControlsVisible(false);
                if (_followKind == FollowKind.Vehicle)
                {
                    _worldV2.SetHiddenCitizen(default);
                    _worldV2.SetDriverVehicle(_followTarget, _cam.transform);
                }
                else
                {
                    _worldV2.SetDriverVehicle(default, null);
                    _worldV2.SetHiddenCitizen(_followTarget);
                    _citizenFpvInitialized = false;
                    _citizenBobWeight = 0f;
                }
            }
            _audio?.PlayBuild();
            RefreshUXButtons();
        }

        private void CycleFollowView()
        {
            if (_driverView) ClearFollow();
            else if (IsFollowing) ToggleFollowPerspective();
            else if (_worldV2 != null && _worldV2.TryNextVehicle(ref _followCursor, out var vehicleId))
                StartFollowingVehicle(vehicleId);
        }

        private void ClearFollow()
        {
            if (!IsFollowing && !_driverView) return;
            _followKind = FollowKind.None;
            _followTarget = default;
            _followHeadingInitialized = false;
            _citizenFpvInitialized = false;
            _citizenBobWeight = 0f;
            _worldV2?.SetHiddenCitizen(default);
            if (_driverView)
            {
                _driverView = false;
                _driverLookYaw = 0f;
                _worldV2?.SetDriverVehicle(default, null);
                SetCameraPitchControlsVisible(true);
                StopCameraInertia();
                UpdateCameraTransform();
            }
            RefreshUXButtons();
        }

        private void InitFollowHeading(Vector3 forward)
        {
            if (TryHorizontalYaw(forward, out float yaw))
            {
                _followHeadingYaw = yaw;
                _camYaw = yaw;
                _followHeadingInitialized = true;
            }
        }

        private void TrackFollowHeading(Vector3 forward, float dt)
        {
            if (!TryHorizontalYaw(forward, out float targetYaw)) return;
            if (!_followHeadingInitialized)
            {
                _followHeadingYaw = targetYaw;
                _followHeadingInitialized = true;
                return;
            }
            float delta = Mathf.DeltaAngle(_followHeadingYaw, targetYaw);
            float step = delta * (1f - Mathf.Exp(-5f * dt));
            _followHeadingYaw += step;
            _camYaw += step;
        }

        private static bool TryHorizontalYaw(Vector3 forward, out float yawDeg)
        {
            float flatSq = forward.x * forward.x + forward.z * forward.z;
            if (flatSq <= 1e-5f || !float.IsFinite(flatSq))
            {
                yawDeg = 0f;
                return false;
            }
            yawDeg = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            return true;
        }

        private static bool IsFiniteVector(Vector3 v) => float.IsFinite(v.x + v.y + v.z);

        private void UpdateAgentFollowV2()
        {
            if (_trafficRoutesActiveV2 && (_worldV2 == null || _worldV2.Overlay != CityOverlayMode.TrafficRoutes))
                ClearTrafficRoutesV2();
            if (!IsFollowing || _worldV2 == null) return;
            if (_followFleetRevision != _worldV2.FleetRevision)
            {
                ClearFollow();
                return;
            }
#if XCITY_CAPTURE_PREVIEW
            float dt = DemoTrailerUnscaledStep;
#else
            float dt = Time.unscaledDeltaTime;
#endif
            _followJourneyRefreshTimer += dt;
            if (_followJourneyRefreshTimer >= 1f)
            {
                _followJourneyRefreshTimer = 0f;
                if (_followJourneyLabel != null)
                {
                    string journey = BuildFollowJourneyTextV2();
                    if (_followJourneyLabel.text != journey)
                    {
                        _followJourneyLabel.text = journey;
                        SetShown(_followJourneyLabel, journey.Length > 0);
                    }
                }
            }
            if (_followKind == FollowKind.Vehicle)
            {
                if (!_worldV2.TryVehiclePose(_followTarget, out var position, out var forward) ||
                    !IsFiniteVector(position) || !IsFiniteVector(forward))
                {
                    ClearFollow();
                    return;
                }
                if (_driverView)
                {
                    if (forward.sqrMagnitude > 1e-5f)
                        _driverHeading = Quaternion.LookRotation(forward, Vector3.up);
                    float eyeHeight = 1.35f;
                    if (_worldV2.TryGetVehicle(_followTarget, out var agent) &&
                        agent.Role is V2.VehicleRole.Bus or V2.VehicleRole.Freight or V2.VehicleRole.Garbage or V2.VehicleRole.Emergency or V2.VehicleRole.Hearse)
                        eyeHeight = 1.95f;
                    ApplyDriverCamera(position, position + forward * 0.8f + Vector3.up * eyeHeight, DriverViewPitch);
                }
                else
                {
                    Vector3 desired = position + Vector3.up * 0.9f;
                    _camTarget = Vector3.Lerp(_camTarget, desired, 1f - Mathf.Exp(-10f * dt));
                    TrackFollowHeading(forward, dt);
                    UpdateCameraTransform();
                }
                return;
            }

            // Pedestrian / citizen follow
            if (!_worldV2.TryCitizenPose(_followTarget, out var citizenPos, out var citizenFwd, out float walkPhase) ||
                !IsFiniteVector(citizenPos) || !IsFiniteVector(citizenFwd))
            {
                ClearFollow();
                return;
            }
            if (_driverView)
            {
                var flatFwd = new Vector3(citizenFwd.x, 0f, citizenFwd.z);
                if (flatFwd.sqrMagnitude > 1e-5f)
                {
                    flatFwd.Normalize();
                    if (!_citizenFpvInitialized)
                    {
                        _citizenFpvForward = flatFwd;
                        _citizenFpvInitialized = true;
                    }
                    else
                    {
                        _citizenFpvForward = Vector3.Slerp(_citizenFpvForward, flatFwd, 1f - Mathf.Exp(-8f * dt));
                        if (_citizenFpvForward.sqrMagnitude > 1e-5f) _citizenFpvForward.Normalize();
                        else _citizenFpvForward = flatFwd;
                    }
                }
                bool walking = _simSpeed > 0f && Mathf.Abs(walkPhase - _citizenLastPhase) > 1e-4f;
                _citizenLastPhase = walkPhase;
                _citizenBobWeight = Mathf.Lerp(_citizenBobWeight, walking ? 1f : 0f, 1f - Mathf.Exp(-10f * dt));
                float bobY = Mathf.Sin(walkPhase * 2f) * 0.035f * _citizenBobWeight;
                float bobX = Mathf.Cos(walkPhase) * 0.015f * _citizenBobWeight;
                _driverHeading = Quaternion.LookRotation(_citizenFpvForward, Vector3.up);
                Vector3 right = _driverHeading * Vector3.right;
                Vector3 eye = citizenPos + Vector3.up * (CitizenSidewalkOffset + CitizenEyeHeight + bobY) + right * bobX;
                ApplyDriverCamera(citizenPos + Vector3.up * 1.15f, eye, CitizenFpvPitch);
            }
            else
            {
                _citizenLastPhase = walkPhase;
                Vector3 desired = citizenPos + Vector3.up * 1.15f;
                _camTarget = Vector3.Lerp(_camTarget, desired, 1f - Mathf.Exp(-10f * dt));
                TrackFollowHeading(citizenFwd, dt);
                UpdateCameraTransform();
            }
        }

        // --- Wave 5B: Cinematic Photo Mode & City Time-lapse ---
        private CityTimelapseSystem _timelapse;
        private VisualElement _photoTopRow;
        private Button _photoToggleButton;
        private Glass _photoBar;
        private XSlider _photoHourSlider;
        private Label _photoHourValue;
        private Segmented _photoWeatherChoices;
        private XSlider _photoFovSlider;
        private Label _photoFovValue;
        private XSlider _photoCloudSlider;
        private Label _photoCloudValue;
        private Button _photoPinButton;
        private Button _photoWatchButton;
        private Segmented _photoIntervalChoices;
        private Glass _timelapseOverlay;
        private Image _timelapseImage;
        private Label _timelapseCaption;
        private XSlider _timelapseScrubber;
        private Button _timelapsePlayButton;
        private Segmented _timelapseFpsChoices;

        private bool _photoBarCollapsed;
        private bool _photoCapturing;
        private bool _timelapsePlayerOpen;
        private float _photoOriginalFov = V2.PhotoModeRulesV2.DefaultFov;
        private long _lastTimelapseCheckedDay = -1;

        private void SetupPhotoModeUi()
        {
            _photoTopRow = HudBox("x-photo-top");
            _photoToggleButton = XUi.Styled(
                new Button(TogglePhotoBarCollapsed) { text = UiIcon.ExpandMore + "  " + UiText.PhotoHideControls },
                "x-photo-toggle");
            _photoTopRow.Add(_photoToggleButton);
            _photoTopRow.Add(_photoExitButton);
            SetShown(_photoTopRow, false);
            _ui.TopSafe.Add(_photoTopRow);

            _photoBar = XUi.Panel();
            _photoBar.AddToClassList("x-photo-bar");

            // Sun hour / sun angle (0h–24h temporary override)
            var hourRow = HudBox("x-photo-row");
            hourRow.Add(HudText(UiText.PhotoSunHour, "x-photo-row__label"));
            _photoHourValue = HudText("10:19", "x-photo-row__value");
            _photoHourSlider = new XSlider(0f, 24f, GameClock.StartTime * 24f, whole: false, OnPhotoHourChanged);
            _photoHourSlider.AddToClassList("x-photo-row__slider");
            hourRow.Add(_photoHourSlider);
            hourRow.Add(_photoHourValue);
            _photoBar.Add(hourRow);

            // Instant weather quick selector
            var weatherRow = HudBox("x-photo-row");
            weatherRow.Add(HudText(UiText.PhotoWeather, "x-photo-row__label"));
            string[] weatherLabels =
            {
                UiText.WeatherName(WeatherKind.Sunny),
                UiText.WeatherName(WeatherKind.Cloudy),
                UiText.WeatherName(WeatherKind.Rain),
                UiText.WeatherName(WeatherKind.MorningMist)
            };
            _photoWeatherChoices = PanelKit.Choices(weatherLabels, OnPhotoWeatherSelected, "x-photo-weather");
            weatherRow.Add(_photoWeatherChoices);
            _photoBar.Add(weatherRow);

            // Field of View (35°–65°)
            var fovRow = HudBox("x-photo-row");
            fovRow.Add(HudText(UiText.PhotoFov, "x-photo-row__label"));
            _photoFovValue = HudText("60°", "x-photo-row__value");
            _photoFovSlider = new XSlider(V2.PhotoModeRulesV2.MinFov, V2.PhotoModeRulesV2.MaxFov,
                V2.PhotoModeRulesV2.DefaultFov, whole: true, OnPhotoFovChanged);
            _photoFovSlider.AddToClassList("x-photo-row__slider");
            fovRow.Add(_photoFovSlider);
            fovRow.Add(_photoFovValue);
            _photoBar.Add(fovRow);

            // Cloud altitude scale (0.5x–2.0x)
            var cloudRow = HudBox("x-photo-row");
            cloudRow.Add(HudText(UiText.PhotoCloudHeight, "x-photo-row__label"));
            _photoCloudValue = HudText("1.0x", "x-photo-row__value");
            _photoCloudSlider = new XSlider(V2.PhotoModeRulesV2.MinCloudScale, V2.PhotoModeRulesV2.MaxCloudScale,
                V2.PhotoModeRulesV2.DefaultCloudScale, whole: false, OnPhotoCloudScaleChanged);
            _photoCloudSlider.AddToClassList("x-photo-row__slider");
            cloudRow.Add(_photoCloudSlider);
            cloudRow.Add(_photoCloudValue);
            _photoBar.Add(cloudRow);

            // Capture PNG & Pin Time-lapse camera
            var actionRow = HudBox("x-photo-actions");
            actionRow.Add(XUi.Button(UiText.PhotoCapture, CapturePhotoPng, ButtonKind.Primary));
            _photoPinButton = XUi.Button(UiText.TimelapsePinCamera, PinTimelapseCameraFromPhotoMode, ButtonKind.Secondary);
            _photoPinButton.AddToClassList("x-photo-pin");
            actionRow.Add(_photoPinButton);
            _photoBar.Add(actionRow);

            // Time-lapse interval & player trigger
            var tlRow = HudBox("x-timelapse-row");
            string[] intervalLabels = { UiText.TimelapseInterval3d, UiText.TimelapseInterval10d };
            _photoIntervalChoices = PanelKit.Choices(intervalLabels, OnTimelapseIntervalSelected, "x-timelapse-interval");
            _photoIntervalChoices.Selected = 0;
            tlRow.Add(_photoIntervalChoices);
            _photoWatchButton = XUi.Button(UiText.TimelapseWatch, OpenTimelapsePlayer, ButtonKind.Secondary);
            _photoWatchButton.style.flexGrow = 1;
            tlRow.Add(_photoWatchButton);
            _photoBar.Add(tlRow);

            SetShown(_photoBar, false);
            _ui.TopSafe.Add(_photoBar);

            // Time-lapse Playback Overlay
            _timelapseOverlay = XUi.Panel();
            _timelapseOverlay.AddToClassList("x-timelapse-overlay");

            var tlHeader = HudBox("x-timelapse-header");
            tlHeader.Add(HudText(UiText.TimelapseTitle, XUi.Title));
            var tlClose = XUi.IconButton(UiIcon.Close, CloseTimelapsePlayer);
            tlHeader.Add(tlClose);
            _timelapseOverlay.Add(tlHeader);

            var previewBox = HudBox("x-timelapse-preview");
            _timelapseImage = new Image { scaleMode = ScaleMode.ScaleToFit };
            _timelapseImage.AddToClassList("x-timelapse-image");
            previewBox.Add(_timelapseImage);
            _timelapseOverlay.Add(previewBox);

            _timelapseCaption = HudText("", "x-timelapse-caption");
            _timelapseOverlay.Add(_timelapseCaption);

            _timelapseScrubber = new XSlider(0f, 1f, 0f, whole: false, OnTimelapseScrub);
            _timelapseScrubber.style.marginTop = 6;
            _timelapseOverlay.Add(_timelapseScrubber);

            var tlControls = HudBox("x-timelapse-controls");
            _timelapsePlayButton = XUi.Button(UiText.TimelapsePlay, ToggleTimelapsePlayback, ButtonKind.Primary);
            tlControls.Add(_timelapsePlayButton);

            string[] fpsLabels = { "2 fps", "4 fps", "8 fps" };
            _timelapseFpsChoices = PanelKit.Choices(fpsLabels, OnTimelapseFpsSelected, "x-timelapse-fps");
            _timelapseFpsChoices.Selected = 1; // 4 fps default
            tlControls.Add(_timelapseFpsChoices);

            tlControls.Add(XUi.Button(UiText.TimelapseRepinCamera, PinTimelapseCameraFromPhotoMode, ButtonKind.Secondary));
            tlControls.Add(XUi.Button(UiText.TimelapseClear, ClearTimelapseFrames, ButtonKind.Danger));
            _timelapseOverlay.Add(tlControls);

            SetShown(_timelapseOverlay, false);
            _ui.TopSafe.Add(_timelapseOverlay);
        }

        private void OnPhotoModeChanged(bool active)
        {
            if (active)
            {
                _photoBarCollapsed = false;
                _photoOriginalFov = _cam != null ? _cam.fieldOfView : V2.PhotoModeRulesV2.DefaultFov;
                float currentHour = _dayNight != null ? _dayNight.ClockMinutes / 60f : GameClock.StartTime * 24f;
                if (_photoHourSlider != null) _photoHourSlider.Value = currentHour;
                if (_photoHourValue != null) _photoHourValue.text = V2.PhotoModeRulesV2.FormatHour(currentHour);
                if (_photoWeatherChoices != null && _weather != null)
                    _photoWeatherChoices.Selected = (int)_weather.Kind;
                float clampedFov = V2.PhotoModeRulesV2.ClampFov(_photoOriginalFov);
                if (_photoFovSlider != null) _photoFovSlider.Value = clampedFov;
                if (_photoFovValue != null) _photoFovValue.text = $"{Mathf.RoundToInt(clampedFov)}°";
                if (_photoCloudSlider != null) _photoCloudSlider.Value = V2.PhotoModeRulesV2.DefaultCloudScale;
                if (_photoCloudValue != null) _photoCloudValue.text = "1.0x";
                SetPhotoModePostProcessing(true);
                RefreshPhotoModeControls();
            }
            else
            {
                CloseTimelapsePlayer();
                _dayNight?.ClearPhotoTimeOverride();
                _weather?.ClearPhotoWeatherOverride();
                _weather?.SetPhotoCloudScale(null);
                if (_cam != null) _cam.fieldOfView = _photoOriginalFov;
                SetPhotoModePostProcessing(false);
                SyncWeatherAndClock();
            }
        }

        private void SyncPhotoModeUiVisibility(bool menuOpen)
        {
            bool visible = _photoMode && !menuOpen && !_photoCapturing;
            SetShown(_photoTopRow, visible);
            SetShown(_photoExitButton, visible);
            SetShown(_photoToggleButton, visible);
            SetShown(_photoBar, visible && !_photoBarCollapsed && !_timelapsePlayerOpen);
            SetShown(_timelapseOverlay, visible && _timelapsePlayerOpen);
        }

        private void TogglePhotoBarCollapsed()
        {
            _photoBarCollapsed = !_photoBarCollapsed;
            if (_photoBarCollapsed) CloseTimelapsePlayer();
            RefreshPhotoModeControls();
            SyncPhotoModeUiVisibility(MainMenuOpen || WorldMapOpen);
        }

        private void RefreshPhotoModeControls()
        {
            if (_photoToggleButton != null)
            {
                _photoToggleButton.text = _photoBarCollapsed
                    ? UiIcon.ExpandLess + "  " + UiText.PhotoShowControls
                    : UiIcon.ExpandMore + "  " + UiText.PhotoHideControls;
            }
            if (_timelapse != null)
            {
                if (_photoPinButton != null)
                    _photoPinButton.text = _timelapse.Schedule.HasPinnedCamera
                        ? UiText.TimelapseRepinCamera
                        : UiText.TimelapsePinCamera;
                if (_photoIntervalChoices != null)
                    _photoIntervalChoices.Selected = _timelapse.Schedule.IntervalDays >= 10 ? 1 : 0;
                if (_photoWatchButton != null)
                {
                    int frames = _timelapse.FrameCount;
                    _photoWatchButton.text = frames > 0
                        ? $"{UiText.TimelapseWatch} ({frames})"
                        : UiText.TimelapseWatch;
                }
            }
        }

        private void OnPhotoHourChanged(float hour)
        {
            if (!_photoMode) return;
            _dayNight?.SetPhotoTimeOverride(hour);
            if (_photoHourValue != null) _photoHourValue.text = V2.PhotoModeRulesV2.FormatHour(hour);
        }

        private void OnPhotoWeatherSelected(int index)
        {
            if (!_photoMode || _weather == null) return;
            var kind = (WeatherKind)Mathf.Clamp(index, 0, 3);
            _weather.SetPhotoWeatherOverride(kind, _graphicsLevel);
            SyncWeatherAndClock();
        }

        private void OnPhotoFovChanged(float fov)
        {
            if (!_photoMode || _cam == null) return;
            float clamped = V2.PhotoModeRulesV2.ClampFov(fov);
            _cam.fieldOfView = clamped;
            if (_photoFovValue != null) _photoFovValue.text = $"{Mathf.RoundToInt(clamped)}°";
        }

        private void OnPhotoCloudScaleChanged(float scale)
        {
            if (!_photoMode || _weather == null) return;
            float clamped = V2.PhotoModeRulesV2.ClampCloudScale(scale);
            _weather.SetPhotoCloudScale(clamped);
            if (_photoCloudValue != null) _photoCloudValue.text = $"{clamped:0.0}x";
        }

        private void CapturePhotoPng()
        {
            if (_photoCapturing) return;
            StartCoroutine(CapturePhotoPngCoroutine());
        }

        private IEnumerator CapturePhotoPngCoroutine()
        {
            _photoCapturing = true;
            SyncPhotoModeUiVisibility(MainMenuOpen || WorldMapOpen);
            yield return new WaitForEndOfFrame();

            string savedFile = null;
            Texture2D tex = null;
            try
            {
                tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex != null)
                {
                    string dir = Path.Combine(Application.persistentDataPath, "Photos");
                    Directory.CreateDirectory(dir);
                    string fileName = $"XCity_{DateTime.Now:yyyyMMdd_HHmmss}.png";
                    string fullPath = Path.Combine(dir, fileName);
                    File.WriteAllBytes(fullPath, tex.EncodeToPNG());
                    savedFile = fileName;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"XCity photo capture failed: {ex.Message}");
            }
            finally
            {
                if (tex != null) Destroy(tex);
                _photoCapturing = false;
                SyncPhotoModeUiVisibility(MainMenuOpen || WorldMapOpen);
            }

            if (!string.IsNullOrEmpty(savedFile))
            {
                _audio?.PlayClick();
                ShowToast(UiText.PhotoSavedToast + savedFile, ChipKind.Good, UiIcon.Check);
            }
            else
            {
                ShowToast(UiText.PhotoSaveFailed, ChipKind.Warning, UiIcon.Warning);
            }
        }

        private void PinTimelapseCameraFromPhotoMode()
        {
            if (_timelapse == null || _worldV2 == null) return;
            var cam = CaptureSavedCamera();
            if (!cam.Valid) return;
            _timelapse.PinCamera(cam, enableAutoCapture: true);
            long currentDay = (long)GameDays;
            if (currentDay < 1) currentDay = 1;
            if (_timelapse.FrameCount == 0)
                _timelapse.CaptureNow(_cam, _worldV2.City, currentDay);
            _timelapse.SyncToCity(_worldV2.City);
            RefreshPhotoModeControls();
            if (_timelapsePlayerOpen) RefreshTimelapsePlayerUi();
            ShowToast(UiText.TimelapsePinnedToast, ChipKind.Good, UiIcon.Check);
        }

        private void OnTimelapseIntervalSelected(int index)
        {
            if (_timelapse == null) return;
            int days = index == 1 ? 10 : 3;
            _timelapse.SetIntervalDays(days);
            if (_worldV2 != null) _timelapse.SyncToCity(_worldV2.City);
        }

        private void OpenTimelapsePlayer()
        {
            if (_timelapse == null || !_timelapse.HasFrames)
            {
                ShowToast(UiText.TimelapseNoFrames, ChipKind.Neutral, UiIcon.Info);
                return;
            }
            _timelapsePlayerOpen = true;
            _timelapse.SetPlaying(true);
            RefreshTimelapsePlayerUi();
            SyncPhotoModeUiVisibility(MainMenuOpen || WorldMapOpen);
        }

        private void CloseTimelapsePlayer()
        {
            _timelapsePlayerOpen = false;
            _timelapse?.SetPlaying(false);
            SyncPhotoModeUiVisibility(MainMenuOpen || WorldMapOpen);
        }

        private void ToggleTimelapsePlayback()
        {
            if (_timelapse == null) return;
            _timelapse.TogglePlayback();
            RefreshTimelapsePlayerUi();
        }

        private void OnTimelapseFpsSelected(int index)
        {
            if (_timelapse == null) return;
            int fps = index == 0 ? 2 : index == 2 ? 8 : 4;
            _timelapse.SetPlaybackFps(fps);
        }

        private void OnTimelapseScrub(float normalized)
        {
            if (_timelapse == null || _timelapse.FrameCount <= 1) return;
            _timelapse.SetPlaying(false);
            int idx = Mathf.RoundToInt(Mathf.Clamp01(normalized) * (_timelapse.FrameCount - 1));
            _timelapse.SeekFrame(idx);
            RefreshTimelapsePlayerUi();
        }

        private void ClearTimelapseFrames()
        {
            if (_timelapse == null) return;
            _timelapse.ClearFrames();
            if (_worldV2 != null) _timelapse.SyncToCity(_worldV2.City);
            CloseTimelapsePlayer();
            RefreshPhotoModeControls();
            ShowToast(UiText.TimelapseClearedToast, ChipKind.Neutral, UiIcon.Info);
        }

        private void RefreshTimelapsePlayerUi()
        {
            if (_timelapse == null || !_timelapse.HasFrames) return;
            if (_timelapseImage != null)
                _timelapseImage.image = _timelapse.CurrentTexture;
            var meta = _timelapse.CurrentMeta;
            if (_timelapseCaption != null)
                _timelapseCaption.text = UiText.TimelapseFrameCaption(
                    meta.Day, meta.Population, _timelapse.CurrentFrameIndex, _timelapse.FrameCount);
            if (_timelapseScrubber != null)
            {
                float denom = Mathf.Max(1, _timelapse.FrameCount - 1);
                _timelapseScrubber.Value = _timelapse.CurrentFrameIndex / denom;
            }
            if (_timelapsePlayButton != null)
                _timelapsePlayButton.text = _timelapse.IsPlaying ? UiText.TimelapsePause : UiText.TimelapsePlay;
        }

        private void TickTimelapseV2()
        {
            if (_timelapse == null || _worldV2 == null) return;
            if (_photoMode && _timelapsePlayerOpen)
            {
                if (_timelapse.StepPlayback(Time.unscaledDeltaTime))
                    RefreshTimelapsePlayerUi();
                return;
            }

            if (_photoMode || MainMenuOpen || _previewOutput != null || !_timelapse.Schedule.Enabled)
                return;

            long day = (long)GameDays;
            if (day == _lastTimelapseCheckedDay) return;
            _lastTimelapseCheckedDay = day;
            if (_timelapse.TryAutoCapture(_cam, _worldV2.City, day))
                _timelapse.SyncToCity(_worldV2.City);
        }
    }
}
