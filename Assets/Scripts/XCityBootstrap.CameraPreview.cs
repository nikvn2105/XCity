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
            // The capture player has no window focus; without this it pauses and the job times out.
            Application.runInBackground = true;
            _simSpeed = 0f;
            yield return null;
            try { PrepareCameraControlsPreview(); }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }

            yield return null;
            try { VerifyCameraControlLayout(); }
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
        }

        // Runs a frame after PrepareCameraControlsPreview, once UI Toolkit has laid the cluster out.
        private void VerifyCameraControlLayout()
        {
            Rect look = _cameraRing.worldBound, height = _cameraHeightSlider.worldBound;
            Rect zoom = _cameraZoomSlider.worldBound, slow = _cameraSlowButton.worldBound;
            // The Player rounds each edge to a physical pixel before reporting world bounds.
            float pixel = 1f / _ui.PixelsPerUnit;
            if (Mathf.Abs(look.width - CameraRingSize) > pixel || Mathf.Abs(look.height - CameraRingSize) > pixel)
                throw new InvalidOperationException($"The look ring measures {look.size} instead of {CameraRingSize}.");
            if (height.xMax > look.xMin || zoom.xMin < look.xMax || Mathf.Abs(height.width - zoom.width) > pixel ||
                Mathf.Abs(height.height - zoom.height) > pixel ||
                Mathf.Abs(height.center.y - zoom.center.y) > pixel || Mathf.Abs(look.center.y - zoom.center.y) > pixel)
                throw new InvalidOperationException("Matching height and zoom sliders must flank the look ring.");
            if (slow.yMax > look.yMin || Mathf.Abs(slow.center.x - look.center.x) > pixel)
                throw new InvalidOperationException("SloMo must sit directly above the look ring.");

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
            Rect picker = ScreenBounds(_buildPickerRect);
            if (!_buildPicker.gameObject.activeInHierarchy || picker.Overlaps(PanelToScreen(_cameraCluster.worldBound)))
                throw new InvalidOperationException("The build picker covers the camera controls.");
            CloseBuildPicker();
        }

        private void VerifyCameraControlReach()
        {
            CheckCameraControlHit(_cameraRing, new Vector2(.43f, 0f));
            CheckCameraControlHit(_cameraHeightSlider, new Vector2(0f, .3f));
            CheckCameraControlHit(_cameraZoomSlider, new Vector2(0f, .3f));
            CheckCameraControlHit(_cameraSlowButton, Vector2.zero);
            ToggleCameraSlowMotion();
            if (!_cameraSlowMotion || CameraStepScale != 1f)
                throw new InvalidOperationException("Tapping the nearby SloMo control did not restore the slow speed.");
            ToggleCameraSlowMotion();
            if (_cameraSlowMotion)
                throw new InvalidOperationException("Tapping SloMo again did not restore normal speed.");
        }

        // The control must be what UI Toolkit picks there, and no uGUI panel may sit on top of it.
        private void CheckCameraControlHit(UnityEngine.UIElements.VisualElement control, Vector2 offset)
        {
            Rect bounds = control.worldBound;
            Vector2 point = bounds.center + Vector2.Scale(bounds.size, new Vector2(offset.x, -offset.y));
            var picked = control.panel.Pick(point);
            if (picked == null || picked != control && !control.Contains(picked))
                throw new InvalidOperationException($"{control.GetType().Name} at {point} picked {picked?.name ?? "nothing"}.");
            Vector2 screen = new Vector2(point.x * _ui.PixelsPerUnit, Screen.height - point.y * _ui.PixelsPerUnit);
            var hits = new List<RaycastResult>();
            _hudRaycaster.Raycast(new PointerEventData(EventSystem.current) { position = screen }, hits);
            if (hits.Count > 0)
                throw new InvalidOperationException($"{hits[0].gameObject.name} covers the camera control at {screen}.");
            if (!_ui.Covers(screen)) throw new InvalidOperationException($"The camera control at {screen} lets taps through.");
        }

        // Panel units have their origin at the top left; screen pixels at the bottom left.
        private Rect PanelToScreen(Rect bounds)
        {
            float s = _ui.PixelsPerUnit;
            return new Rect(bounds.x * s, Screen.height - bounds.yMax * s, bounds.width * s, bounds.height * s);
        }

        private static Rect ScreenBounds(RectTransform control)
        {
            var corners = new Vector3[4];
            control.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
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
