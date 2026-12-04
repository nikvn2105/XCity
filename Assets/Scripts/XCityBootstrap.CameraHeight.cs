using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const float CameraHeightSpeed = 18f;
        private const float MaxCameraHeightOffset = 160f;
        private const float CameraZoomSpeed = 1.3f;
        private float _cameraHeightOffset;
        private float _appliedCameraHeight;
        private CameraVerticalStick _cameraHeightStick, _cameraZoomStick;

        private bool CanMoveCameraSticks => !MainMenuOpen && !SettingsOpen && !_driverView &&
            _bankruptPanel == null && (_worldMapPanel == null || !_worldMapPanel.activeSelf);
        private bool CameraVerticalStickHeld => _cameraHeightStick?.IsHeld == true || _cameraZoomStick?.IsHeld == true;

        private void SetupCameraVerticalSticks()
        {
            float heightRight = CameraLookRight - CameraJoystickSize - CameraStickGap;
            _cameraHeightStick = CreateCameraVerticalStick("CameraHeight", heightRight, UiIcon.ExpandLess,
                UiIcon.ExpandMore, MoveCameraHeight);
            _cameraZoomStick = CreateCameraVerticalStick("CameraZoom", -CameraControlEdge, "+", "−",
                MoveCameraZoom, UiTheme.Font);
        }

        private CameraVerticalStick CreateCameraVerticalStick(string name, float right, string up, string down,
            Action<float, float> move, Font font = null)
        {
            float bottom = CameraControlBottom + (CameraJoystickSize - FormerCameraJoystickSize) * .5f;
            var pad = CreatePanel(_safeAreaRoot, name, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(right - CameraVerticalStickWidth, bottom),
                new Vector2(right, bottom + FormerCameraJoystickSize), UiTheme.Panel);
            UiTheme.Float(pad.GetComponent<Image>());
            CreateJoystickGlyph(pad.transform, up, 16, new Vector2(.5f, 1f), new Vector2(0f, -12f), font: font);
            CreateJoystickGlyph(pad.transform, down, 16, new Vector2(.5f, 0f), new Vector2(0f, 12f), font: font);

            RectTransform knob = BuildRect(pad.transform, "Knob", new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                new Vector2(-15f, -12f), new Vector2(15f, 12f));
            var indicator = knob.gameObject.AddComponent<Image>();
            indicator.color = UiTheme.Button;
            indicator.raycastTarget = false;
            UiTheme.Round(indicator, 9f, outline: false);

            var stick = pad.AddComponent<CameraVerticalStick>();
            stick.Init(this, (RectTransform)pad.transform, indicator, move);
            return stick;
        }

        private void MoveCameraHeight(float input, float dt)
        {
            float delta = input * CameraHeightSpeed * (_cameraHeightSensitivity / 100f) * dt;
            float next = Mathf.Clamp(_appliedCameraHeight + delta, -MaxCameraHeightOffset, MaxCameraHeightOffset);
            if (Mathf.Approximately(_cameraHeightOffset, next)) return;
            _cameraHeightOffset = next;
            UpdateCameraTransform();
        }

        private void MoveCameraZoom(float input, float dt)
        {
            float next = Mathf.Clamp(_camDistance * Mathf.Exp(-input * CameraZoomSpeed * dt),
                MinCamDistance, MaxCamDistance);
            if (Mathf.Approximately(_camDistance, next)) return;
            _camDistance = next;
            UpdateCameraTransform();
        }

        private sealed class CameraVerticalStick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
        {
            private XCityBootstrap _owner;
            private RectTransform _pad;
            private Image _knob;
            private Action<float, float> _move;
            private float _input;

            public int ActivePointerId { get; private set; } = int.MinValue;
            public bool IsHeld => ActivePointerId != int.MinValue;

            public void Init(XCityBootstrap owner, RectTransform pad, Image knob, Action<float, float> move)
            {
                _owner = owner;
                _pad = pad;
                _knob = knob;
                _move = move;
            }

            public void OnPointerDown(PointerEventData data)
            {
                if (IsHeld || data.button != PointerEventData.InputButton.Left || !_owner.CanMoveCameraSticks) return;
                ActivePointerId = data.pointerId;
                _owner.StopCameraInertia();
                _knob.color = UiTheme.Active;
                OnDrag(data);
            }

            public void OnDrag(PointerEventData data)
            {
                if (data.pointerId != ActivePointerId || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        _pad, data.position, data.pressEventCamera, out Vector2 local)) return;

                float position = Mathf.Clamp(local.y / (FormerCameraJoystickSize * .36f), -1f, 1f);
                _input = Mathf.Sign(position) * Mathf.InverseLerp(JoystickDeadzone, 1f, Mathf.Abs(position));
                _knob.rectTransform.anchoredPosition = Vector2.up * (position * 24f);
            }

            public void OnPointerUp(PointerEventData data)
            {
                if (data.pointerId == ActivePointerId) Release();
            }

            private void OnDisable() => Release();

            private void Release()
            {
                ActivePointerId = int.MinValue;
                _input = 0f;
                if (_knob == null) return;
                _knob.rectTransform.anchoredPosition = Vector2.zero;
                _knob.color = UiTheme.Button;
            }

            private void Update() => Tick(Mathf.Min(Time.unscaledDeltaTime, .05f));

            internal void Tick(float dt)
            {
                if (!IsHeld) return;
                if (!_owner.CanMoveCameraSticks) Release();
                else if (_input != 0f) _move(_input, dt);
            }
        }
    }
}
