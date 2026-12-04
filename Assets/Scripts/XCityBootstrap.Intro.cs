using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    // The opening reveals the live city before handing control to the main menu.
    public partial class XCityBootstrap
    {
        private const float IntroLogoIn = .48f;
        private const float IntroHoldUntil = .68f;
        private const float IntroRevealUntil = 1.62f;
        private const float IntroMenuUntil = 2.75f;
        private const float MenuStreetPitch = 16f;
        private const float MenuStreetSweep = 5f;

        private GameObject _introOverlay;
        private bool _skipIntro;
        private float _openingRenderedTime;
        private float _menuStreetYaw;
        private float _menuStreetTime;
        private RectTransform _menuWindow;
        private CanvasGroup _menuWindowGroup;
        private CanvasGroup _menuLogoGroup;
        private LightingMode _lightingBeforeMenu;
        private float _menuLightingTime;
        private const float MenuLightingDuration = 14f;

        private void BeginMenuLighting()
        {
            _lightingBeforeMenu = _dayNight.Mode;
            _menuLightingTime = 0f;
            if (_previewOutput == null) _dayNight.SetMode(LightingMode.Day);
        }

        private void EndMenuLighting()
        {
            _dayNight.SetMode(_lightingBeforeMenu);
            RefreshUXButtons();
        }

        private void UpdateMenuLighting()
        {
            if (_previewOutput != null || _introOverlay != null) return;
            _menuLightingTime += Time.unscaledDeltaTime;
            if (_menuLightingTime < MenuLightingDuration) return;
            _menuLightingTime -= MenuLightingDuration;
            _dayNight.SetMode(_dayNight.Mode switch
            {
                LightingMode.Day => LightingMode.Sunset,
                LightingMode.Sunset => LightingMode.Night,
                _ => LightingMode.Day
            });
        }

        private void SetMenuFade(float alpha)
        {
            _menuWindowGroup.alpha = alpha;
            _menuLogoGroup.alpha = alpha;
        }

        // Menu and intro share the complete title artwork. The OS icon stays a separate asset.
        private static GameObject CreateTitleArtwork(Transform parent, float height, float fallbackIconSize, int fallbackTextSize)
        {
            var texture = Resources.Load<Texture2D>("XCityTitleArtwork");
            if (texture == null) return CreateLogo(parent, fallbackIconSize, fallbackTextSize);

            var frame = new GameObject("TitleArtwork", typeof(RectTransform));
            frame.transform.SetParent(parent, false);
            var layout = frame.AddComponent<LayoutElement>();
            layout.minHeight = height;
            layout.preferredHeight = height;

            var graphic = new GameObject("Artwork", typeof(RectTransform));
            graphic.transform.SetParent(frame.transform, false);
            var image = graphic.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            var fit = graphic.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = (float)texture.width / texture.height;
            return frame;
        }

        // The emblem (rounded) beside a bold "XCITY" wordmark.
        private static GameObject CreateLogo(Transform parent, float iconSize, int textSize)
        {
            var row = new GameObject("Logo", typeof(RectTransform));
            row.transform.SetParent(parent, false);
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = iconSize * 0.25f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            row.AddComponent<LayoutElement>().minHeight = iconSize;

            var frame = new GameObject("Emblem", typeof(RectTransform));
            frame.transform.SetParent(row.transform, false);
            var size = frame.AddComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = size.minHeight = size.preferredHeight = iconSize;
            var mask = frame.AddComponent<Image>();
            UiTheme.Round(mask, iconSize * 0.22f, outline: false);
            frame.AddComponent<Mask>().showMaskGraphic = false;
            var art = new GameObject("Art", typeof(RectTransform));
            var artRect = (RectTransform)art.transform;
            artRect.SetParent(frame.transform, false);
            artRect.anchorMin = Vector2.zero;
            artRect.anchorMax = Vector2.one;
            artRect.offsetMin = artRect.offsetMax = Vector2.zero;
            var image = art.AddComponent<RawImage>();
            image.texture = Resources.Load<Texture2D>("XCityLogo");
            image.raycastTarget = false;

            var word = new GameObject("Wordmark", typeof(RectTransform));
            word.transform.SetParent(row.transform, false);
            var text = word.AddComponent<Text>();
            text.font = UiTheme.Font;
            text.fontSize = textSize;
            text.fontStyle = FontStyle.Bold;
            text.color = UiTheme.Text;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.raycastTarget = false;
            text.text = UiText.Wordmark;
            return row;
        }

        // Frame the city from a street with a clear view between its buildings.
        private void FrameMenuCamera()
        {
            _cameraHeightOffset = 0f;
            _camDistance = 84f;
            _menuStreetYaw = _camYaw;
            _menuStreetTime = 0;
            _camPitch = MenuStreetPitch;
            UpdateCameraTransform();
        }

        private void OrbitMenuCamera()
        {
            UpdateMenuLighting();
            _menuStreetTime += Time.unscaledDeltaTime;
            _camYaw = _menuStreetYaw + MenuStreetSweep * Mathf.Sin(_menuStreetTime * .32f);
            UpdateCameraTransform();
        }

        private void PlayIntro()
        {
            _skipIntro = false;
            _openingRenderedTime = 0f;
            _menuControls.interactable = false;
            SetMenuFade(0f);
            _introOverlay = CreatePanel(_safeAreaRoot.parent, "Intro", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, UiTheme.IntroBackdrop);
            _introOverlay.AddComponent<Button>().onClick.AddListener(() => _skipIntro = true);

            var title = (RectTransform)CreateTitleArtwork(_introOverlay.transform, 180f, 86f, 58).transform;
            var titleGroup = title.gameObject.AddComponent<CanvasGroup>();
            var pulse = BuildDecoration(title, "IntroAccent", new Vector2(.26f, .08f), new Vector2(.74f, .08f),
                Vector2.zero, new Vector2(0f, 2f), UiTheme.HudAccentText);
            pulse.raycastTarget = false;
            StartCoroutine(IntroRoutine(_introOverlay.GetComponent<Image>(), title, titleGroup, pulse));
        }

        private IEnumerator IntroRoutine(Image backdrop, RectTransform title, CanvasGroup titleGroup, Image pulse)
        {
            Canvas.ForceUpdateCanvases();
            var overlay = (RectTransform)_introOverlay.transform;
            var menuTitle = (RectTransform)_menuLogo.transform;
            Vector2 low = ToOverlayAnchor(menuTitle.TransformPoint(menuTitle.rect.min));
            Vector2 high = ToOverlayAnchor(menuTitle.TransformPoint(menuTitle.rect.max));
            var startLow = new Vector2(.23f, .365f);
            var startHigh = new Vector2(.77f, .635f);
            Vector2 windowHome = _menuWindow.anchoredPosition;
            float t = 0f;

            while (!_skipIntro)
            {
                _openingRenderedTime = t;
                float city = Smooth(IntroHoldUntil, IntroRevealUntil, t);
                float dock = Smooth(1.55f, 2.53f, t);
                float menu = Smooth(1.88f, IntroMenuUntil, t);
                float titleHandoff = Smooth(2.49f, IntroMenuUntil, t);
                title.anchorMin = Vector2.Lerp(startLow, low, dock);
                title.anchorMax = Vector2.Lerp(startHigh, high, dock);
                title.offsetMin = title.offsetMax = Vector2.zero;
                titleGroup.alpha = Smooth(0f, IntroLogoIn, t) * (1f - titleHandoff);
                pulse.rectTransform.localScale = new Vector3(Smooth(.15f, .60f, t), 1f, 1f);
                Color accent = UiTheme.HudAccentText;
                accent.a = .8f * (1f - city);
                pulse.color = accent;
                Color background = UiTheme.IntroBackdrop;
                background.a *= 1f - city;
                backdrop.color = background;
                _menuWindowGroup.alpha = menu;
                _menuLogoGroup.alpha = titleHandoff;
                _menuWindow.anchoredPosition = windowHome - new Vector2(0f, 18f * (1f - menu));
                if (t >= IntroMenuUntil) break;
                yield return null;
                // First-frame scene and shader work can take longer than the entire opening.
                t += Mathf.Min(Time.unscaledDeltaTime, 1f / 15f);
            }

            FinishIntro(windowHome);

            Vector2 ToOverlayAnchor(Vector3 world)
            {
                Vector3 local = overlay.InverseTransformPoint(world);
                return new Vector2(Mathf.InverseLerp(overlay.rect.xMin, overlay.rect.xMax, local.x),
                    Mathf.InverseLerp(overlay.rect.yMin, overlay.rect.yMax, local.y));
            }
        }

        private void FinishIntro(Vector2 windowHome)
        {
            _menuWindow.anchoredPosition = windowHome;
            SetMenuFade(1f);
            _menuControls.interactable = true;
            Destroy(_introOverlay);
            _introOverlay = null;
        }

        private static float Smooth(float from, float to, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));
    }
}
