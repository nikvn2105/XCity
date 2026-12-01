#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureUiKitPreview()
        {
            Application.runInBackground = true;
            _simSpeed = 0f;
            yield return null;
            Button confirm;
            GameObject dialog;
            try { (confirm, dialog) = PrepareUiKitPreview(); }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }
            yield return new WaitForEndOfFrame();
            try
            {
                WriteUiKitPreviewFrame("ui-kit.png");
                confirm.interactable = true;
                confirm.onClick.Invoke();
                if (!dialog.activeInHierarchy)
                    throw new InvalidOperationException("The valid action did not open its dialog.");
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }
            yield return null;
            yield return new WaitForEndOfFrame();
            try
            {
                WriteUiKitPreviewFrame("ui-kit-dialog.png");
                Debug.Log($"XCITY_UI_KIT {Screen.width}x{Screen.height} locked=True confirm=True");
                Application.Quit();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
            }
        }

        private (Button Confirm, GameObject Dialog) PrepareUiKitPreview()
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
            _hudStatusText.transform.parent.gameObject.SetActive(false);

            var panel = CreatePanel(_safeAreaRoot, "UiKitPreview", new Vector2(.20f, .32f), new Vector2(.76f, .88f),
                Vector2.zero, Vector2.zero, UiTheme.PanelSolid);
            UiTheme.Round(panel.GetComponent<Image>(), UiTheme.PanelRadius);
            var root = panel.transform;
            float inset = UiTheme.SpaceLarge;
            const float header = 42f;
            BuildLabel(root, UiText.UiKitTitle, UiTheme.TitleSize, Vector2.up, Vector2.one,
                new Vector2(inset, -header), new Vector2(-inset, -UiTheme.SpaceMedium))
                .fontStyle = FontStyle.Bold;
            var cards = BuildRect(root, "Cards", Vector2.up, Vector2.one,
                new Vector2(inset, -header), new Vector2(-inset, -header));
            cards.pivot = new Vector2(.5f, 1f);
            var layout = cards.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            layout.spacing = UiTheme.SpaceLarge;
            var first = CreateUiBuildingCard(cards, null, UiIcon.Park, UiText.SmallPark, 1, 1, 200, null, null);
            var locked = CreateUiBuildingCard(cards, null, UiIcon.Park, UiText.LargePark, 2, 2, 800,
                UiText.UnlockAt(1500), () => throw new InvalidOperationException("A locked card was activated."));
            if (!first.interactable || locked.interactable)
                throw new InvalidOperationException("The cards did not expose their lock state.");
            locked.onClick.Invoke();

            var sliderRow = BuildRect(root, "SliderRow", Vector2.zero, Vector2.right, new Vector2(inset, UiTheme.SpaceMedium),
                new Vector2(-inset, UiTheme.SpaceMedium + UiTheme.MinTouch));
            CreateUiLabeledSlider(sliderRow, UiText.UnifiedRampCurve, -4f, 4f, 1f, null, wholeNumbers: true);
            var dialog = CreateUiConfirmation(_safeAreaRoot, UiText.UiKitConfirmTitle, UiText.UiKitConfirmMessage,
                UiText.UiKitApply, null);
            dialog.SetActive(false);
            var actions = CreateUiActionArea(_safeAreaRoot, UiText.UiKitApply, () =>
            {
                dialog.transform.SetAsLastSibling();
                dialog.SetActive(true);
            }, null, UiText.UiKitRotate, UiIcon.RotateRight, () => { });
            actions.Confirm.onClick.Invoke();
            if (actions.Confirm.interactable || dialog.activeSelf)
                throw new InvalidOperationException("An invalid action opened the confirmation.");
            Canvas.ForceUpdateCanvases();
            if (BoundsOnCanvas((RectTransform)first.transform).Overlaps(BoundsOnCanvas(sliderRow)))
                throw new InvalidOperationException("The preview slider overlaps a building card.");
            return (actions.Confirm, dialog);
        }

        private void WriteUiKitPreviewFrame(string filename)
        {
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(Path.Combine(_previewOutput, filename), image.EncodeToPNG()); }
            finally { Destroy(image); }
        }
    }
}
#endif
