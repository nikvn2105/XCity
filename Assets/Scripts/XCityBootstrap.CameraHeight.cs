using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const float CameraHeightSpeed = 18f;
        private const float MaxCameraHeightOffset = 160f;
        private const float CameraZoomSpeed = 1.3f;
        private float _cameraHeightOffset;
        private float _appliedCameraHeight;
        private CameraSlider _cameraHeightSlider, _cameraZoomSlider;

        private bool CanMoveCameraSticks => !MainMenuOpen && !SettingsOpen && !_driverView &&
            (_worldMapPanel == null || !_worldMapPanel.activeSelf);
        private bool CameraVerticalStickHeld => _cameraHeightSlider?.IsHeld == true || _cameraZoomSlider?.IsHeld == true;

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

        // Drag up or down from the middle; the further from it, the faster the camera moves.
        private sealed class CameraSlider : VisualElement
        {
            // Points (XCityHud.uss): full input this far from the centre, and how far the knob travels.
            private const float InputRange = 26f, KnobTravel = 22f;
            private readonly XCityBootstrap _owner;
            private readonly VisualElement _knob;
            private readonly Action<float, float> _move;
            private int _pointerId = PointerId.invalidPointerId;
            private float _input;

            internal bool IsHeld => _pointerId != PointerId.invalidPointerId;
            internal int FingerId { get; private set; } = int.MinValue;

            internal CameraSlider(XCityBootstrap owner, string up, string down, Action<float, float> move)
            {
                _owner = owner;
                _move = move;
                AddToClassList("x-slider");
                Add(PadGlyph(up, "x-slider__glyph--up"));
                Add(PadGlyph(down, "x-slider__glyph--down"));
                _knob = HudBox("x-slider__knob");
                Add(_knob);
                RegisterCallback<PointerDownEvent>(OnDown);
                RegisterCallback<PointerMoveEvent>(OnMove);
                RegisterCallback<PointerUpEvent>(OnUp);
                RegisterCallback<PointerCaptureOutEvent>(_ => Release());
            }

            private void OnDown(PointerDownEvent evt)
            {
                if (IsHeld || evt.button != 0 || !_owner.CanMoveCameraSticks) return;
                _pointerId = evt.pointerId;
                FingerId = FingerOf(evt);
                this.CapturePointer(evt.pointerId);
                _owner.StopCameraInertia();
                AddToClassList("x-pad--held");
                Track(evt.position);
                evt.StopPropagation();
            }

            private void OnMove(PointerMoveEvent evt)
            {
                if (evt.pointerId != _pointerId) return;
                Track(evt.position);
                evt.StopPropagation();
            }

            private void OnUp(PointerUpEvent evt)
            {
                if (evt.pointerId != _pointerId) return;
                Release();
                evt.StopPropagation();
            }

            private void Track(Vector2 panelPosition)
            {
                float up = layout.height * .5f - this.WorldToLocal(panelPosition).y;
                float position = Mathf.Clamp(up / InputRange, -1f, 1f);
                _input = Mathf.Sign(position) * Mathf.InverseLerp(JoystickDeadzone, 1f, Mathf.Abs(position));
                _knob.style.translate = new Translate(0f, -position * KnobTravel, 0f);
            }

            internal void Release()
            {
                int id = _pointerId;
                _pointerId = PointerId.invalidPointerId;
                FingerId = int.MinValue;
                _input = 0f;
                RemoveFromClassList("x-pad--held");
                _knob.style.translate = new Translate(0f, 0f, 0f);
                if (id != PointerId.invalidPointerId && this.HasPointerCapture(id)) this.ReleasePointer(id);
            }

            internal void Tick(float dt)
            {
                if (!IsHeld) return;
                if (!_owner.CanMoveCameraSticks) Release();
                else if (_input != 0f) _move(_input, dt);
            }
        }
    }
}
