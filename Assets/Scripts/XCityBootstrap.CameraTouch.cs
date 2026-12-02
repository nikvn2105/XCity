using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace XCity
{
    // Two-finger Google-Maps-style pan and anchor-locked pinch zoom (simultaneous, no mode lock),
    // paired with a virtual camera joystick on the right edge for yaw, pitch, and 45° edge taps.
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

        private const float CameraJoystickScale = 1.25f;
        private const float FormerCameraJoystickSize = UiTheme.MinTouch * 2f + 12f;
        internal const float CameraJoystickSize = FormerCameraJoystickSize * CameraJoystickScale;
        private const float CameraControlEdge = 16f;
        private const float CameraVerticalStickWidth = UiTheme.MinTouch + 4f;
        private const float CameraStickGap = 8f;
        private const float CameraLookRight = -CameraControlEdge - CameraVerticalStickWidth - CameraStickGap;
        private const float CameraControlBottom = BuildBarTop + 16f;
        private const float BuildPanelRightInset = CameraControlEdge + CameraJoystickSize +
            2f * (CameraStickGap + CameraVerticalStickWidth) + UiTheme.SpaceMedium;

        private Vector2 _twoFingerPrevMid;
        private float _twoFingerPrevSpan;
        private float _twoFingerAnchorY;
        private Vector2 _panVelocity;
        private float _yawVelocity;
        private float _pitchVelocity;
        private float _zoomVelocity;
        private bool _cameraSlowMotion;
        private CameraJoystick _cameraJoystick;
        private Text _cameraPitchUpGlyph, _cameraPitchDownGlyph;
        private float CameraStepScale => CameraLookSpeed.StepScale(_cameraSensitivity, _cameraSlowMotion, _driverView);

        // Inertia glides v / InertiaDamping degrees, giving SloMo 45° yaw and 20° pitch taps.
        private const float RotateStepSpeed = 45f * InertiaDamping;
        private const float PitchStepSpeed = 20f * InertiaDamping;

        // SloMo reference speeds for the edge glide and the accelerated hold.
        private const float HoldDelay = 0.35f;
        private const float CinematicDegreesPerSecond = 14f;
        private const float JoystickDeadzone = 0.15f;
        private const float JoystickSoftRampSeconds = 0.5f;
        private const float JoystickDragThreshold = 8f * CameraJoystickScale;
        private const float JoystickEdgeTapMinX = 0.38f;

        private void SetupRotateButtons()
        {
            var pad = CreatePanel(_safeAreaRoot, "Rotate", new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(CameraLookRight - CameraJoystickSize, CameraControlBottom),
                new Vector2(CameraLookRight, CameraControlBottom + CameraJoystickSize), UiTheme.Panel);
            UiTheme.FloatCircle(pad.GetComponent<Image>());

            CreateJoystickGlyph(pad.transform, UiIcon.RotateLeft, 22, new Vector2(0f, 0.5f), new Vector2(19f, 0f), CameraJoystickScale);
            CreateJoystickGlyph(pad.transform, UiIcon.RotateRight, 22, new Vector2(1f, 0.5f), new Vector2(-19f, 0f), CameraJoystickScale);
            _cameraPitchUpGlyph = CreateJoystickGlyph(pad.transform, UiIcon.ExpandLess, 20, new Vector2(0.5f, 1f), new Vector2(0f, -15f), CameraJoystickScale);
            _cameraPitchDownGlyph = CreateJoystickGlyph(pad.transform, UiIcon.ExpandMore, 20, new Vector2(0.5f, 0f), new Vector2(0f, 15f), CameraJoystickScale);

            var knobObj = new GameObject("Knob", typeof(RectTransform));
            var knobRect = (RectTransform)knobObj.transform;
            knobRect.SetParent(pad.transform, false);
            knobRect.anchorMin = knobRect.anchorMax = new Vector2(0.5f, 0.5f);
            knobRect.sizeDelta = Vector2.one * (38f * CameraJoystickScale);
            knobRect.anchoredPosition = Vector2.zero;
            var knobImage = knobObj.AddComponent<Image>();
            knobImage.color = UiTheme.Button;
            knobImage.raycastTarget = false;
            UiTheme.Circle(knobImage, outline: true);

            var pipObj = new GameObject("Pip", typeof(RectTransform));
            var pipRect = (RectTransform)pipObj.transform;
            pipRect.SetParent(knobRect, false);
            pipRect.anchorMin = pipRect.anchorMax = new Vector2(0.5f, 0.5f);
            pipRect.sizeDelta = Vector2.one * (10f * CameraJoystickScale);
            var pipImage = pipObj.AddComponent<Image>();
            pipImage.color = UiTheme.TextMuted;
            pipImage.raycastTarget = false;
            UiTheme.Circle(pipImage, outline: false);

            _cameraJoystick = pad.AddComponent<CameraJoystick>();
            _cameraJoystick.Init(this, (RectTransform)pad.transform, knobRect, knobImage);

            var slowButton = CreateCompactButton(_safeAreaRoot, UiTheme.Font, UiText.CameraSlowMotion, "Btn_CameraSlowMotion");
            slowButton.image.color = UiTheme.Panel;
            UiTheme.Float(slowButton.image);
            var slowRect = (RectTransform)slowButton.transform;
            slowRect.anchorMin = slowRect.anchorMax = new Vector2(1f, 0f);
            const float slowWidth = 108f;
            float slowRight = CameraLookRight - (CameraJoystickSize - slowWidth) * .5f;
            float slowBottom = ((RectTransform)pad.transform).offsetMax.y + CameraStickGap;
            slowRect.offsetMin = new Vector2(slowRight - slowWidth, slowBottom);
            slowRect.offsetMax = new Vector2(slowRight, slowBottom + UiTheme.MinTouch);
            Text slowLabel = slowButton.GetComponentInChildren<Text>();
            slowButton.onClick.AddListener(() =>
            {
                _cameraSlowMotion = !_cameraSlowMotion;
                slowButton.image.color = _cameraSlowMotion ? UiTheme.Active : UiTheme.Panel;
                slowLabel.text = _cameraSlowMotion ? UiText.CameraSlowMotionOn : UiText.CameraSlowMotion;
            });
        }

        private static Text CreateJoystickGlyph(Transform parent, string icon, int size, Vector2 anchor, Vector2 offset,
            float scale = 1f, Font font = null)
        {
            Text glyph = CreateLabel(parent, font ?? UiTheme.IconFont, size, UiTheme.TextMuted, TextAnchor.MiddleCenter);
            glyph.text = icon;
            RectTransform rect = glyph.rectTransform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.sizeDelta = Vector2.one * (22f * scale);
            rect.anchoredPosition = offset;
            return glyph;
        }

        private void SetCameraPitchControlsVisible(bool visible)
        {
            _cameraPitchUpGlyph.enabled = visible;
            _cameraPitchDownGlyph.enabled = visible;
        }

        private sealed class CameraJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
        {
            private XCityBootstrap _owner;
            private RectTransform _padRect;
            private RectTransform _knobRect;
            private Image _knobImage;

            private int _pointerId = int.MinValue;
            private float _downTime = -1f;
            private float _activeDuration;
            private Vector2 _downLocal;
            private Vector2 _currentLocal;
            private float _maxDragSqr;
            private bool _continuousActive;

            public bool IsHeld { get; private set; }
            public int ActivePointerId => _pointerId;

            public void Init(XCityBootstrap owner, RectTransform padRect, RectTransform knobRect, Image knobImage)
            {
                _owner = owner;
                _padRect = padRect;
                _knobRect = knobRect;
                _knobImage = knobImage;
            }

            public void OnPointerDown(PointerEventData data)
            {
                if (IsHeld) return;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        _padRect, data.position, data.pressEventCamera, out Vector2 local))
                    return;

                IsHeld = true;
                _pointerId = data.pointerId;
                _downTime = Time.unscaledTime;
                _activeDuration = 0f;
                _downLocal = local;
                _currentLocal = local;
                _maxDragSqr = 0f;
                _continuousActive = false;
                _knobImage.color = UiTheme.Active;
                _owner?.StopCameraInertia();
                UpdateKnobVisual(local);
            }

            public void OnDrag(PointerEventData data)
            {
                if (!IsHeld || data.pointerId != _pointerId) return;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        _padRect, data.position, data.pressEventCamera, out Vector2 local))
                    return;

                _currentLocal = local;
                float dragSqr = (local - _downLocal).sqrMagnitude;
                if (dragSqr > _maxDragSqr) _maxDragSqr = dragSqr;
                if (!_continuousActive && _maxDragSqr > JoystickDragThreshold * JoystickDragThreshold)
                    _continuousActive = true;
                UpdateKnobVisual(local);
            }

            public void OnPointerUp(PointerEventData data)
            {
                if (!IsHeld || data.pointerId != _pointerId) return;
                bool dragged = _maxDragSqr > JoystickDragThreshold * JoystickDragThreshold;
                float held = Time.unscaledTime - _downTime;
                if (!dragged && held < HoldDelay && _owner != null)
                {
                    float half = CameraJoystickSize * 0.5f;
                    float nx = _downLocal.x / half;
                    float ny = _owner._driverView ? 0f : _downLocal.y / half;
                    if (Mathf.Abs(nx) >= JoystickEdgeTapMinX && Mathf.Abs(nx) >= Mathf.Abs(ny) * 0.75f)
                        _owner.RotateStep(nx < 0f ? -1f : 1f);
                    else if (Mathf.Abs(ny) >= JoystickEdgeTapMinX)
                        _owner.PitchStep(ny > 0f ? -1f : 1f); // top edge looks up, bottom edge looks down
                }
                ReleaseStick();
            }

            private void OnDisable() => ReleaseStick();

            private void ReleaseStick()
            {
                IsHeld = false;
                _pointerId = int.MinValue;
                _downTime = -1f;
                _continuousActive = false;
                _activeDuration = 0f;
                if (_knobImage != null) _knobImage.color = UiTheme.Button;
            }

            private void Update()
            {
                float dt = Time.unscaledDeltaTime;
                if (dt <= 0f) return;

                if (!IsHeld)
                {
                    if (_knobRect != null && _knobRect.anchoredPosition != Vector2.zero)
                    {
                        float alpha = 1f - Mathf.Exp(-18f * dt);
                        Vector2 next = Vector2.Lerp(_knobRect.anchoredPosition, Vector2.zero, alpha);
                        _knobRect.anchoredPosition = next.sqrMagnitude < 0.04f ? Vector2.zero : next;
                    }
                    return;
                }

                if (!_continuousActive && Time.unscaledTime - _downTime >= HoldDelay)
                    _continuousActive = true;

                if (!_continuousActive || _owner == null) return;

                UpdateKnobVisual(_currentLocal);
                float inputRadius = CameraJoystickSize * 0.42f;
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
                Vector2 stick = clamped * (scaled / mag);
                _activeDuration += dt;
                float accel = Mathf.SmoothStep(0f, 1f, _activeDuration / JoystickSoftRampSeconds);
                _owner.ApplyJoystickTurn(stick, accel, dt);
            }

            private void UpdateKnobVisual(Vector2 localPos)
            {
                if (_knobRect == null) return;
                float maxTravel = CameraJoystickSize * 0.5f - _knobRect.sizeDelta.x * 0.5f - 4f;
                float inputRadius = CameraJoystickSize * 0.42f;
                if (_owner != null && _owner._driverView) localPos.y = 0f;
                Vector2 clamped = Vector2.ClampMagnitude(localPos / inputRadius, 1f);
                _knobRect.anchoredPosition = clamped * maxTravel;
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
                _driverLookYaw = Mathf.Clamp(_driverLookYaw + deltaYaw, -DriverLookYawLimit, DriverLookYawLimit);
                return;
            }
            if (_followKind != FollowKind.None)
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
            target.y = WorldTerrain.SurfaceY(target.x, target.z, CellSize);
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
                return WorldTerrain.SurfaceY(Mathf.Clamp(hit.x, 0f, maxBound), Mathf.Clamp(hit.z, 0f, maxBound), CellSize);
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

            ClearFollow();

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
                    _camTarget.y = WorldTerrain.SurfaceY(_camTarget.x, _camTarget.z, CellSize);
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
            _camTarget.y = WorldTerrain.SurfaceY(_camTarget.x, _camTarget.z, CellSize);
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
            if (Input.touchCount > 0 || _isDragging || (_cameraJoystick != null && _cameraJoystick.IsHeld) ||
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
