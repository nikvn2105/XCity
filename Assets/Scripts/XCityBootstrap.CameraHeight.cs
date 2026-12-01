using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const float CameraHeightSpeed = 18f;
        private const float MaxCameraHeightOffset = 160f;
        private float _cameraHeightOffset;
        private float _appliedCameraHeight;
        private CameraHeightStick _cameraHeightStick;

        private bool CanMoveCameraHeight => !MainMenuOpen && !SettingsOpen && !_driverView &&
            _followKind == FollowKind.None && _bankruptPanel == null && !_worldMapPanel.activeSelf;

        private void SetupCameraHeightStick()
        {
            float bottom = BuildBarTop + 16f;
            float right = -CameraControlEdge - CameraJoystickSize - CameraStickGap;
            var pad = CreatePanel(_safeAreaRoot, "CameraHeight", new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(right - CameraHeightStickWidth, bottom),
                new Vector2(right, bottom + FormerCameraJoystickSize), UiTheme.Panel);
            UiTheme.Float(pad.GetComponent<Image>());
            CreateJoystickGlyph(pad.transform, UiIcon.ExpandLess, 16, new Vector2(.5f, 1f), new Vector2(0f, -12f));
            CreateJoystickGlyph(pad.transform, UiIcon.ExpandMore, 16, new Vector2(.5f, 0f), new Vector2(0f, 12f));

            RectTransform knob = BuildRect(pad.transform, "Knob", new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                new Vector2(-15f, -12f), new Vector2(15f, 12f));
            var indicator = knob.gameObject.AddComponent<Image>();
            indicator.color = UiTheme.Button;
            indicator.raycastTarget = false;
            UiTheme.Round(indicator, 9f, outline: false);

            _cameraHeightStick = pad.AddComponent<CameraHeightStick>();
            _cameraHeightStick.Init(this, (RectTransform)pad.transform, indicator);
        }

        private void MoveCameraHeight(float input, float dt)
        {
            float delta = input * CameraHeightSpeed * (_cameraHeightSensitivity / 100f) * dt;
            float next = Mathf.Clamp(_appliedCameraHeight + delta, -MaxCameraHeightOffset, MaxCameraHeightOffset);
            if (Mathf.Approximately(_cameraHeightOffset, next)) return;
            _cameraHeightOffset = next;
            UpdateCameraTransform();
        }

        private sealed class CameraHeightStick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
        {
            private XCityBootstrap _owner;
            private RectTransform _pad;
            private Image _knob;
            private float _input;

            public int ActivePointerId { get; private set; } = int.MinValue;
            public bool IsHeld => ActivePointerId != int.MinValue;

            public void Init(XCityBootstrap owner, RectTransform pad, Image knob)
            {
                _owner = owner;
                _pad = pad;
                _knob = knob;
            }

            public void OnPointerDown(PointerEventData data)
            {
                if (IsHeld || data.button != PointerEventData.InputButton.Left || !_owner.CanMoveCameraHeight) return;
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

            private void Update()
            {
                if (!IsHeld) return;
                if (!_owner.CanMoveCameraHeight) Release();
                else if (_input != 0f) _owner.MoveCameraHeight(_input, Mathf.Min(Time.unscaledDeltaTime, .05f));
            }
        }
    }
}
