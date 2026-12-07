using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    // Two-finger Google-Maps-style pan and anchor-locked pinch zoom (simultaneous, no mode lock),
    // paired with a camera ring in the bottom-right cluster for yaw, pitch, and 45° edge taps.
    public partial class XCityBootstrap
    {
        // Free look: from looking up at the sky to straight down. Below OrbitFloorPitch the camera stops
        // circling and only tilts its head up, so pan, zoom and follow keep a ground target.
        private const float MinCamPitch = -60f;
        private const float MaxCamPitch = 89f;
        private const float OrbitFloorPitch = 10f;
        private const float DriverLookYawLimit = 45f;
        private const float DriverViewPitch = 8f;
        private const float InertiaDamping = 6f;

        // Ring geometry in points (XCityHud.uss).
        private const float CameraRingSize = 76f;
        private const float CameraKnobSize = 26f;

        private Vector2 _twoFingerPrevMid;
        private float _twoFingerPrevSpan;
        private float _twoFingerAnchorY;
        private Vector2 _panVelocity;
        private float _yawVelocity;
        private float _pitchVelocity;
        private float _zoomVelocity;
        private bool _cameraSlowMotion;
        private CameraRing _cameraRing;
        private Button _cameraSlowButton;
        private float CameraStepScale => CameraLookSpeed.StepScale(_cameraSensitivity, _cameraSlowMotion, _driverView);

        // Inertia glides v / InertiaDamping degrees, giving SloMo 45° yaw and 20° pitch taps.
        private const float RotateStepSpeed = 45f * InertiaDamping;
        private const float PitchStepSpeed = 20f * InertiaDamping;

        // SloMo reference speeds for the edge glide and the accelerated hold.
        private const float HoldDelay = 0.35f;
        private const float CinematicDegreesPerSecond = 14f;
        private const float JoystickDeadzone = 0.15f;
        private const float JoystickSoftRampSeconds = 0.5f;
        private const float JoystickDragThreshold = 7f;
        private const float JoystickEdgeTapMinX = 0.38f;

        private void SetupCameraCluster()
        {
            _cameraCluster = HudBox("x-camera");
            _cameraHeightSlider = new CameraSlider(this, UiIcon.ExpandLess, UiIcon.ExpandMore, MoveCameraHeight);
            _cameraCluster.Add(_cameraHeightSlider);
            var column = HudBox("x-camera__column");
            _cameraSlowButton = XUi.Styled(new Button(ToggleCameraSlowMotion) { text = UiText.CameraSlow }, "x-camera__slow");
            column.Add(_cameraSlowButton);
            _cameraRing = new CameraRing(this);
            column.Add(_cameraRing);
            _cameraCluster.Add(column);
            var zoomColumn = HudBox("x-camera__column");
            zoomColumn.AddToClassList("x-camera__zoom-column");
            var photoButton = XUi.IconButton(UiIcon.Eye, TogglePhotoMode);
            photoButton.tooltip = UiText.PhotoMode;
            photoButton.AddToClassList("x-camera__photo");
            zoomColumn.Add(photoButton);
            _cameraZoomSlider = new CameraSlider(this, UiIcon.Add, UiIcon.Remove, MoveCameraZoom);
            _cameraZoomSlider.AddToClassList("x-slider--zoom");
            zoomColumn.Add(_cameraZoomSlider);
            _cameraCluster.Add(zoomColumn);
            _hud.Add(_cameraCluster);
        }

        private void ToggleCameraSlowMotion()
        {
            _cameraSlowMotion = !_cameraSlowMotion;
            _cameraSlowButton.EnableInClassList("x-camera__slow--on", _cameraSlowMotion);
        }

        private void SetCameraPitchControlsVisible(bool visible)
        {
            if (_cameraRing == null) return;
            SetShown(_cameraRing.PitchUp, visible);
            SetShown(_cameraRing.PitchDown, visible);
        }

        private void ReleaseCameraPads()
        {
            _cameraRing?.Release();
            _cameraHeightSlider?.Release();
            _cameraZoomSlider?.Release();
        }

        private void TickCameraPads(float dt)
        {
            _cameraRing?.Tick(dt);
            _cameraHeightSlider?.Tick(dt);
            _cameraZoomSlider?.Tick(dt);
        }

        // UI Toolkit numbers touch pointers from touchPointerIdBase by finger; HandleTouch skips that finger.
        private static int FingerOf(IPointerEvent evt) =>
            evt.pointerType == UnityEngine.UIElements.PointerType.touch ? evt.pointerId - PointerId.touchPointerIdBase : int.MinValue;

        private static Label PadGlyph(string icon, string position)
        {
            var glyph = HudIcon(icon, "x-pad__glyph");
            glyph.AddToClassList(position);
            return glyph;
        }

        // A quick tap near an edge turns 45° (or tilts); holding or dragging turns continuously.
        private sealed class CameraRing : VisualElement
        {
            private readonly XCityBootstrap _owner;
            private readonly VisualElement _knob;
            internal readonly Label PitchUp, PitchDown;

            private int _pointerId = PointerId.invalidPointerId;
            private float _downTime, _activeDuration, _maxDragSqr;
            // Centred on the ring, y up, in points.
            private Vector2 _downLocal, _currentLocal, _knobOffset;
            private bool _continuousActive;

            internal bool IsHeld => _pointerId != PointerId.invalidPointerId;
            internal int FingerId { get; private set; } = int.MinValue;

            internal CameraRing(XCityBootstrap owner)
            {
                _owner = owner;
                AddToClassList("x-ring");
                Add(PadGlyph(UiIcon.RotateLeft, "x-ring__glyph--left"));
                Add(PadGlyph(UiIcon.RotateRight, "x-ring__glyph--right"));
                PitchUp = PadGlyph(UiIcon.ExpandLess, "x-ring__glyph--up");
                PitchDown = PadGlyph(UiIcon.ExpandMore, "x-ring__glyph--down");
                Add(PitchUp);
                Add(PitchDown);
                _knob = HudBox("x-ring__knob");
                Add(_knob);
                RegisterCallback<PointerDownEvent>(OnDown);
                RegisterCallback<PointerMoveEvent>(OnMove);
                RegisterCallback<PointerUpEvent>(OnUp);
                RegisterCallback<PointerCaptureOutEvent>(_ => Release());
            }

            private Vector2 Centered(Vector2 panelPosition)
            {
                Vector2 local = this.WorldToLocal(panelPosition);
                return new Vector2(local.x - layout.width * .5f, layout.height * .5f - local.y);
            }

            private void OnDown(PointerDownEvent evt)
            {
                if (IsHeld || evt.button != 0) return;
                _pointerId = evt.pointerId;
                FingerId = FingerOf(evt);
                this.CapturePointer(evt.pointerId);
                _downTime = Time.unscaledTime;
                _activeDuration = 0f;
                _downLocal = _currentLocal = Centered(evt.position);
                _maxDragSqr = 0f;
                _continuousActive = false;
                AddToClassList("x-pad--held");
                _owner.StopCameraInertia();
                MoveKnob(_currentLocal);
                evt.StopPropagation();
            }

            private void OnMove(PointerMoveEvent evt)
            {
                if (evt.pointerId != _pointerId) return;
                _currentLocal = Centered(evt.position);
                float dragSqr = (_currentLocal - _downLocal).sqrMagnitude;
                if (dragSqr > _maxDragSqr) _maxDragSqr = dragSqr;
                if (_maxDragSqr > JoystickDragThreshold * JoystickDragThreshold) _continuousActive = true;
                MoveKnob(_currentLocal);
                evt.StopPropagation();
            }

            private void OnUp(PointerUpEvent evt)
            {
                if (evt.pointerId != _pointerId) return;
                bool dragged = _maxDragSqr > JoystickDragThreshold * JoystickDragThreshold;
                if (!dragged && Time.unscaledTime - _downTime < HoldDelay)
                {
                    float half = CameraRingSize * .5f;
                    float nx = _downLocal.x / half;
                    float ny = _owner._driverView ? 0f : _downLocal.y / half;
                    if (Mathf.Abs(nx) >= JoystickEdgeTapMinX && Mathf.Abs(nx) >= Mathf.Abs(ny) * .75f)
                        _owner.RotateStep(nx < 0f ? -1f : 1f);
                    else if (Mathf.Abs(ny) >= JoystickEdgeTapMinX)
                        _owner.PitchStep(ny > 0f ? -1f : 1f); // top edge looks up, bottom edge looks down
                }
                Release();
                evt.StopPropagation();
            }

            internal void Release()
            {
                int id = _pointerId;
                _pointerId = PointerId.invalidPointerId;
                FingerId = int.MinValue;
                _continuousActive = false;
                _activeDuration = 0f;
                RemoveFromClassList("x-pad--held");
                if (id != PointerId.invalidPointerId && this.HasPointerCapture(id)) this.ReleasePointer(id);
            }

            internal void Tick(float dt)
            {
                if (dt <= 0f) return;
                if (!IsHeld)
                {
                    if (_knobOffset == Vector2.zero) return;
                    Vector2 next = Vector2.Lerp(_knobOffset, Vector2.zero, 1f - Mathf.Exp(-18f * dt));
                    SetKnob(next.sqrMagnitude < .01f ? Vector2.zero : next);
                    return;
                }
                if (!_continuousActive && Time.unscaledTime - _downTime >= HoldDelay) _continuousActive = true;
                if (!_continuousActive) return;

                float inputRadius = CameraRingSize * .42f;
                Vector2 input = _currentLocal;
                if (_owner._driverView) input.y = 0f;
                Vector2 clamped = Vector2.ClampMagnitude(input / inputRadius, 1f);
                float mag = clamped.magnitude;
                if (mag <= JoystickDeadzone)
                {
                    _activeDuration = 0f;
                    _owner.DampJoystickVelocity(dt);
                    return;
                }
                float scaled = (mag - JoystickDeadzone) / (1f - JoystickDeadzone);
                _activeDuration += dt;
                float accel = Mathf.SmoothStep(0f, 1f, _activeDuration / JoystickSoftRampSeconds);
                _owner.ApplyJoystickTurn(clamped * (scaled / mag), accel, dt);
            }

            private void MoveKnob(Vector2 local)
            {
                float maxTravel = CameraRingSize * .5f - CameraKnobSize * .5f - 4f;
                if (_owner._driverView) local.y = 0f;
                SetKnob(Vector2.ClampMagnitude(local / (CameraRingSize * .42f), 1f) * maxTravel);
            }

            private void SetKnob(Vector2 offset)
            {
                if (offset == _knobOffset) return;
                _knobOffset = offset;
                _knob.style.translate = new Translate(offset.x, -offset.y, 0f);
            }
        }

        private void ApplyJoystickTurn(Vector2 stick, float accel, float dt)
        {
            float turnSpeed = CinematicDegreesPerSecond *
                CameraLookSpeed.HoldScale(_cameraSensitivity, _cameraSlowMotion, _driverView) * accel;
            float yawSpeed = stick.x * turnSpeed;
            float pitchDeltaPerSec = -stick.y * turnSpeed;

            _yawVelocity = yawSpeed;
            TurnInPlace(yawSpeed * dt, pitchDeltaPerSec * dt);
            _pitchVelocity = CameraPitchAtLimit ? 0f : pitchDeltaPerSec;
        }

        private bool CameraPitchAtLimit => _driverView || _camPitch <= MinCamPitch || _camPitch >= MaxCamPitch;

        // The joystick turns the camera where it stands (around the followed object while following): the eye stays put and the look-at point moves to
        // where the new view ray meets the ground, so turning never slides the camera across the map.
        private void TurnInPlace(float deltaYaw, float deltaPitch)
        {
            if (_driverView)
            {
                float limit = FirstPersonLookYawLimit;
                _driverLookYaw = Mathf.Clamp(_driverLookYaw + deltaYaw, -limit, limit);
                return;
            }
            if (IsFollowing)
            {
                // While following, keep the target centred and orbit it; turning never stops the follow.
                // Orbiting keeps the old left/right feel, so the yaw direction is the reverse of free look.
                _camYaw -= deltaYaw;
                _camPitch = Mathf.Clamp(_camPitch + deltaPitch, MinCamPitch, MaxCamPitch);
                UpdateCameraTransform();
                return;
            }
            Vector3 eye = _cam.transform.position - Vector3.up * _appliedCameraHeight;
            _camYaw += deltaYaw;
            _camPitch = Mathf.Clamp(_camPitch + deltaPitch, MinCamPitch, MaxCamPitch);
            Vector3 forward = Quaternion.Euler(Mathf.Max(_camPitch, OrbitFloorPitch), _camYaw, 0f) * Vector3.forward;
            float drop = eye.y - _camTarget.y;
            float distance = forward.y < -0.01f && drop > 0f ? drop / -forward.y : _camDistance;
            distance = Mathf.Clamp(distance, MinCamDistance, MaxCamDistance);
            Vector3 target = eye + forward * distance;
            float maxBound = GridSize * CellSize;
            target.x = Mathf.Clamp(target.x, 0f, maxBound);
            target.z = Mathf.Clamp(target.z, 0f, maxBound);
            target.y = FocusSurfaceY(target.x, target.z);
            _camTarget = target;
            _camDistance = distance;
            UpdateCameraTransform();
        }

        private void DampJoystickVelocity(float dt)
        {
            float decay = Mathf.Exp(-InertiaDamping * dt);
            _yawVelocity *= decay;
            _pitchVelocity *= decay;
        }

        private void PitchStep(float direction)
        {
            if (!_driverView) _pitchVelocity = direction * PitchStepSpeed * CameraStepScale;
        }

        private void RotateStep(float direction)
        {
            _yawVelocity = direction * RotateStepSpeed * CameraStepScale;
        }

        private void BeginTwoFingerGesture(Touch first, Touch second)
        {
            StopCameraInertia();
            _twoFingerPrevMid = (first.position + second.position) * 0.5f;
            _twoFingerPrevSpan = Vector2.Distance(first.position, second.position);
            _twoFingerAnchorY = SamplePinchAnchorY(_twoFingerPrevMid);
        }

        private float SamplePinchAnchorY(Vector2 screenMid)
        {
            if (_cam == null) return _camTarget.y;
            Ray ray = _cam.ScreenPointToRay(screenMid);
            var targetPlane = new Plane(Vector3.up, new Vector3(0f, _camTarget.y, 0f));
            if (ray.direction.y < -0.05f && targetPlane.Raycast(ray, out float dist) && dist > 0f && dist < _camDistance * 5f)
            {
                Vector3 hit = ray.GetPoint(dist);
                float maxBound = GridSize * CellSize;
                return FocusSurfaceY(Mathf.Clamp(hit.x, 0f, maxBound), Mathf.Clamp(hit.z, 0f, maxBound));
            }
            return _camTarget.y;
        }

        private void ContinueTwoFingerGesture(Touch first, Touch second)
        {
            Vector2 mid = (first.position + second.position) * 0.5f;
            float span = Vector2.Distance(first.position, second.position);
            if (span < 4f || _twoFingerPrevSpan < 4f)
            {
                _twoFingerPrevMid = mid;
                _twoFingerPrevSpan = span;
                return;
            }

            float dt = Mathf.Max(Time.unscaledDeltaTime, 0.001f);
            Vector2 midDelta = mid - _twoFingerPrevMid;
            float zoomRatio = _twoFingerPrevSpan / span;
            float zoomLog = Mathf.Log(zoomRatio);

            if (_driverView)
            {
                _twoFingerPrevMid = mid;
                _twoFingerPrevSpan = span;
                return;
            }
            if (IsFollowing)
            {
                _camDistance = Mathf.Clamp(_camDistance * zoomRatio, MinCamDistance, MaxCamDistance);
                UpdateCameraTransform();
                _zoomVelocity = Mathf.Lerp(_zoomVelocity, zoomLog / dt, 0.5f);
                _twoFingerPrevMid = mid;
                _twoFingerPrevSpan = span;
                return;
            }

            // Keep the pinch anchor for zoom and scale the midpoint's pan displacement independently.
            var anchorPlane = new Plane(Vector3.up, new Vector3(0f, _twoFingerAnchorY, 0f));
            Ray prevRay = _cam.ScreenPointToRay(_twoFingerPrevMid);
            if (prevRay.direction.y < -0.05f &&
                anchorPlane.Raycast(prevRay, out float prevDist) &&
                prevDist > 0f && prevDist < _camDistance * 5f)
            {
                Vector3 worldBefore = prevRay.GetPoint(prevDist);
                _camDistance = Mathf.Clamp(_camDistance * zoomRatio, MinCamDistance, MaxCamDistance);
                UpdateCameraTransform();

                Ray currRay = _cam.ScreenPointToRay(_twoFingerPrevMid + midDelta * CameraPanScale);
                if (currRay.direction.y < -0.05f && anchorPlane.Raycast(currRay, out float currDist) &&
                    currDist > 0f && currDist < _camDistance * 5f)
                {
                    Vector3 worldAfter = currRay.GetPoint(currDist);
                    Vector3 deltaWorld = worldBefore - worldAfter;
                    float maxBound = GridSize * CellSize;
                    _camTarget.x = Mathf.Clamp(_camTarget.x + deltaWorld.x, 0f, maxBound);
                    _camTarget.z = Mathf.Clamp(_camTarget.z + deltaWorld.z, 0f, maxBound);
                    _camTarget.y = FocusSurfaceY(_camTarget.x, _camTarget.z);
                    UpdateCameraTransform();
                }
            }
            else
            {
                _camDistance = Mathf.Clamp(_camDistance * zoomRatio, MinCamDistance, MaxCamDistance);
                PanCamera(midDelta);
                UpdateCameraTransform();
            }

            _panVelocity = Vector2.Lerp(_panVelocity, midDelta / dt, 0.5f);
            _zoomVelocity = Mathf.Lerp(_zoomVelocity, zoomLog / dt, 0.5f);
            _twoFingerPrevMid = mid;
            _twoFingerPrevSpan = span;
        }

        // Moves the camera so the ground follows the finger(s) by this many screen pixels.
        private void PanCamera(Vector2 screenDelta)
        {
            Vector3 right = Vector3.ProjectOnPlane(_cam.transform.right, Vector3.up).normalized;
            Vector3 forward = Vector3.ProjectOnPlane(_cam.transform.forward, Vector3.up).normalized;
            float panSpeed = _camDistance * 1.6f * CameraPanScale / Screen.height;
            _camTarget -= (right * screenDelta.x + forward * screenDelta.y) * panSpeed;
            float maxBound = GridSize * CellSize;
            _camTarget.x = Mathf.Clamp(_camTarget.x, 0f, maxBound);
            _camTarget.z = Mathf.Clamp(_camTarget.z, 0f, maxBound);
            _camTarget.y = FocusSurfaceY(_camTarget.x, _camTarget.z);
        }

        private void TrackPanVelocity(Vector2 screenDelta)
        {
            float dt = Mathf.Max(Time.unscaledDeltaTime, 0.001f);
            _panVelocity = Vector2.Lerp(_panVelocity, screenDelta / dt, 0.5f);
        }

        private void StopCameraInertia()
        {
            _panVelocity = Vector2.zero;
            _yawVelocity = 0f;
            _pitchVelocity = 0f;
            _zoomVelocity = 0f;
        }

        // Runs only while no finger, map drag, or joystick drag is active.
        private void UpdateCameraInertia()
        {
            if (Input.touchCount > 0 || _isDragging || (_cameraRing != null && _cameraRing.IsHeld) ||
                CameraVerticalStickHeld) return;
            float dt = Time.unscaledDeltaTime;
            if (_panVelocity.sqrMagnitude < 25f && Mathf.Abs(_yawVelocity) < 2f &&
                Mathf.Abs(_pitchVelocity) < 0.5f && Mathf.Abs(_zoomVelocity) < 0.02f)
            {
                StopCameraInertia();
                return;
            }

            if (_panVelocity.sqrMagnitude >= 25f)
            {
                ClearFollow();
                PanCamera(_panVelocity * dt);
            }
            _camDistance = Mathf.Clamp(_camDistance * Mathf.Exp(_zoomVelocity * dt), MinCamDistance, MaxCamDistance);
            if (Mathf.Abs(_yawVelocity) >= 2f || Mathf.Abs(_pitchVelocity) >= 0.5f)
            {
                UpdateCameraTransform(); // settle pan/zoom first so the turn pivots on the current eye
                TurnInPlace(_yawVelocity * dt, _pitchVelocity * dt);
                if (CameraPitchAtLimit) _pitchVelocity = 0f;
            }
            else UpdateCameraTransform();

            float decay = Mathf.Exp(-InertiaDamping * dt);
            _panVelocity *= decay;
            _yawVelocity *= decay;
            _pitchVelocity *= decay;
            _zoomVelocity *= decay;
        }
    }
}
