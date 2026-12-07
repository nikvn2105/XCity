using System.Collections.Generic;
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
            _cam.transform.SetPositionAndRotation(eye,
                _driverHeading * Quaternion.Euler(0f, _driverLookYaw, 0f) * Quaternion.Euler(pitchDeg, 0f, 0f));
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
            float dt = Time.unscaledDeltaTime;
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
    }
}
