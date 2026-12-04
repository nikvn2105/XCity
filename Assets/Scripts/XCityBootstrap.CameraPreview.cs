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
                Debug.Log($"XCITY_CAMERA_CONTROLS {image.width}x{image.height} fixed=True reachable=True");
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
            var start = _worldV2.City.Terrain.StartPosition;
            _camTarget = new Vector3(start.X, _worldV2.City.Terrain.SampleHeight(start.X, start.Z), start.Z);
            _camDistance = 65f;
            _camPitch = 62f;
            _camYaw = 35f;
            _weatherPreview = WeatherKind.Sunny;
            _dayNight.SetMode(LightingMode.Day);
            UpdateCameraTransform();
            DrawWorldV2();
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
