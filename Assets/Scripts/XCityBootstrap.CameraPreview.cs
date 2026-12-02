#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureCameraControlsPreview()
        {
            _simSpeed = 0f;
            yield return null;
            try { PrepareCameraControlsPreview(); }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }

            yield return new WaitForEndOfFrame();
            Texture2D image = null;
            try
            {
                image = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(_previewOutput, "camera-controls.png"), image.EncodeToPNG());
                VerifyCameraControlReach();
                VerifyCameraFollowCycle();
                Debug.Log($"XCITY_CAMERA_CONTROLS {image.width}x{image.height} fixed=True reachable=True follow=outside-driver-free height=outside zoom=outside");
                Application.Quit();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
            }
            finally
            {
                if (image != null) Destroy(image);
            }
        }

        private void PrepareCameraControlsPreview()
        {
            int center = CitySimulation.LegacyOffset + 16;
            float position = (center + .5f) * CellSize;
            _camTarget = new Vector3(position, WorldTerrain.SurfaceY(center, center), position);
            _camDistance = 65f;
            _camPitch = 62f;
            _camYaw = 35f;
            _weatherPreview = WeatherKind.Sunny;
            _dayNight.SetMode(LightingMode.Day);
            UpdateCameraTransform();
            RefreshSceneDetail(int.MaxValue);
            RefreshHUD();
            Canvas.ForceUpdateCanvases();
            var look = (RectTransform)_cameraJoystick.transform;
            var height = (RectTransform)_cameraHeightStick.transform;
            var zoom = (RectTransform)_cameraZoomStick.transform;
            var lookBefore = BoundsOnCanvas(look);
            var heightBefore = BoundsOnCanvas(height);
            var zoomBefore = BoundsOnCanvas(zoom);
            if (Mathf.Abs(look.offsetMin.x - height.offsetMax.x - CameraStickGap) > .01f ||
                Mathf.Abs(zoom.offsetMin.x - look.offsetMax.x - CameraStickGap) > .01f ||
                Mathf.Abs(heightBefore.center.y - zoomBefore.center.y) > .01f ||
                Mathf.Abs(lookBefore.center.y - zoomBefore.center.y) > .01f ||
                zoom.rect.width < UiTheme.MinTouch || zoom.rect.size != height.rect.size)
                throw new InvalidOperationException("Matching height and zoom sticks must flank the look stick.");
            var slow = (RectTransform)_safeAreaRoot.Find("Btn_CameraSlowMotion");
            var slowBefore = BoundsOnCanvas(slow);
            if (Mathf.Abs(slow.offsetMin.y - look.offsetMax.y - CameraStickGap) > .01f ||
                Mathf.Abs(slowBefore.center.x - lookBefore.center.x) > .01f || slow.rect.height < UiTheme.MinTouch)
                throw new InvalidOperationException("SloMo must sit directly above the look stick.");

            BuildCategory widest = null;
            foreach (var category in _buildCategories)
            {
                if (!category.IsMap && category.Tab != null &&
                    (widest == null || category.Options.Length > widest.Options.Length))
                    widest = category;
            }
            if (widest == null) throw new InvalidOperationException("No build picker to open.");
            OpenBuildPicker(widest);
            Canvas.ForceUpdateCanvases();

            var picker = BoundsOnCanvas(_buildPickerRect);
            if (!_buildPicker.gameObject.activeInHierarchy || lookBefore != BoundsOnCanvas(look) ||
                heightBefore != BoundsOnCanvas(height) || zoomBefore != BoundsOnCanvas(zoom) ||
                slowBefore != BoundsOnCanvas(slow) || picker.Overlaps(lookBefore) || picker.Overlaps(heightBefore) ||
                picker.Overlaps(zoomBefore) || picker.Overlaps(slowBefore))
                throw new InvalidOperationException("Opening the build picker moved or covered a camera stick.");
            if (Mathf.Abs(look.rect.width - FormerCameraJoystickSize * 1.25f) > .01f)
                throw new InvalidOperationException($"The look stick measures {look.rect.width} instead of {CameraJoystickSize}.");
        }

        private void VerifyCameraControlReach()
        {
            CheckCameraControlHit((RectTransform)_cameraJoystick.transform, new Vector2(.43f, 0f));
            CheckCameraControlHit((RectTransform)_cameraHeightStick.transform, new Vector2(0f, .3f));
            CheckCameraControlHit((RectTransform)_cameraZoomStick.transform, new Vector2(0f, .3f));
            var slow = (RectTransform)_safeAreaRoot.Find("Btn_CameraSlowMotion");
            CheckCameraControlHit(slow, Vector2.zero);
            PreviewDeliveryClick(slow.GetComponent<UnityEngine.UI.Button>());
            if (!_cameraSlowMotion || CameraStepScale != 1f)
                throw new InvalidOperationException("Tapping the nearby SloMo control did not restore the slow speed.");
            PreviewDeliveryClick(slow.GetComponent<UnityEngine.UI.Button>());
            if (_cameraSlowMotion)
                throw new InvalidOperationException("Tapping SloMo again did not restore normal speed.");
        }

        private void VerifyCameraFollowCycle()
        {
            CloseBuildPicker();
            _vehicles.Prewarm(6f);
            CheckCameraControlHit((RectTransform)_followButton.transform, Vector2.zero);
            PreviewDeliveryClick(_followButton);
            if (!FollowingRoadVehicle || _driverView || !TryReadFollowFocus(out var focus, out _) ||
                !_cameraHeightStick.gameObject.activeSelf || !_cameraZoomStick.gameObject.activeSelf)
                throw new InvalidOperationException("The first tap did not start an outside view of a road vehicle.");

            int followed = _followIndex;
            _camTarget = focus;
            UpdateCameraTransform();
            CheckCameraControlHit((RectTransform)_cameraHeightStick.transform, new Vector2(0f, .3f));
            CheckCameraControlHit((RectTransform)_cameraZoomStick.transform, new Vector2(0f, .3f));

            float initialY = _cam.transform.position.y;
            UsePreviewCameraStick(_cameraHeightStick, 1f);
            if (_cam.transform.position.y <= initialY || _followIndex != followed)
                throw new InvalidOperationException("Raising the outside camera did not keep the vehicle followed.");

            float initialDistance = _camDistance;
            UsePreviewCameraStick(_cameraZoomStick, 1f);
            if (_camDistance >= initialDistance || _followIndex != followed)
                throw new InvalidOperationException("Zooming in lost the vehicle or failed to move the camera.");
            float nearDistance = _camDistance;
            UsePreviewCameraStick(_cameraZoomStick, -1f);
            Vector3 screenVehicle = _cam.WorldToViewportPoint(focus);
            if (_camDistance <= nearDistance || _followIndex != followed ||
                Vector2.Distance(screenVehicle, new Vector2(.5f, .5f)) > .001f)
                throw new InvalidOperationException("Outside height and zoom must preserve the camera target.");

            PreviewDeliveryClick(_followButton);
            if (!_driverView || _followIndex != followed || _cameraPitchUpGlyph.enabled ||
                _cameraHeightStick.gameObject.activeSelf || _cameraZoomStick.gameObject.activeSelf ||
                !TryGetFollowedDriverPose(out _, out var eye, out _, out _) ||
                (_cam.transform.position - eye).sqrMagnitude > 1e-6f)
                throw new InvalidOperationException("The second tap did not enter the driver view of the same vehicle.");

            PreviewDeliveryClick(_followButton);
            if (_followKind != FollowKind.None || _followIndex != -1 || _driverView || !_cameraPitchUpGlyph.enabled ||
                (_driverCabin != null && _driverCabin.gameObject.activeSelf) || !_cameraHeightStick.gameObject.activeSelf ||
                !_cameraZoomStick.gameObject.activeSelf)
                throw new InvalidOperationException("The third tap did not restore free camera control.");
        }

        private static void UsePreviewCameraStick(CameraVerticalStick stick, float direction)
        {
            var control = (RectTransform)stick.transform;
            var pointer = new PointerEventData(EventSystem.current)
            {
                pointerId = 10,
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null,
                    control.TransformPoint(control.rect.center + Vector2.up * (.36f * control.rect.height * direction)))
            };
            stick.OnPointerDown(pointer);
            if (!stick.IsHeld) throw new InvalidOperationException($"{control.name} rejected the pointer.");
            stick.Tick(.05f);
            stick.OnPointerUp(pointer);
            if (stick.IsHeld) throw new InvalidOperationException($"{control.name} did not release the pointer.");
        }

        private void CheckCameraControlHit(RectTransform control, Vector2 offset)
        {
            var screenPosition = RectTransformUtility.WorldToScreenPoint(null,
                control.TransformPoint(control.rect.center + Vector2.Scale(control.rect.size, offset)));
            var pointer = new PointerEventData(EventSystem.current) { position = screenPosition };
            var hits = new List<RaycastResult>();
            _hudRaycaster.Raycast(pointer, hits);
            Transform hit = hits.Count > 0 ? hits[0].gameObject.transform : null;
            if (hit != control && (hit == null || !hit.IsChildOf(control)))
                throw new InvalidOperationException($"{control.name} at {screenPosition} hit {hit?.name ?? "nothing"}.");
        }

        private static Rect BoundsOnCanvas(RectTransform control)
        {
            Vector2 min = control.TransformPoint(control.rect.min);
            Vector2 max = control.TransformPoint(control.rect.max);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
}
#endif
