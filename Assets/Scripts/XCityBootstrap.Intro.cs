using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;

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

        private VisualElement _introOverlay;
        private VisualElement[] _introLayers;
        private static readonly string[] IntroLayerArt = { "XCityTitleLeft", "XCityTitleRight", "XCityTitleWord" };
        private bool _skipIntro;
        private float _openingRenderedTime;
        private float _menuStreetYaw;
        private float _menuStreetTime;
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
            _audio?.SetMusicAllowed(false);
            _skipIntro = false;
            _openingRenderedTime = 0f;
            SetMenuReveal(0f, 0f);
            _introOverlay = XUi.Styled(new VisualElement(), "x-intro");
            _introOverlay.RegisterCallback<ClickEvent>(_ => SkipOpening());
            var title = HudBox("x-intro__title");
            _introLayers = CreateIntroLayers();
            if (_introLayers == null) title.Add(CreateMenuLogo());
            else foreach (VisualElement layer in _introLayers) title.Add(layer);
            var pulse = HudBox("x-intro__accent");
            title.Add(pulse);
            _introOverlay.Add(title);
            _ui.Top.Add(_introOverlay);
            StartCoroutine(IntroRoutine(title, pulse));
        }

        private void SkipOpening() => _skipIntro = true;

        private IEnumerator IntroRoutine(VisualElement title, VisualElement pulse)
        {
            var start = new Rect(.23f, .365f, .54f, .27f);
            Rect finish = start;
            float t = 0f;

            while (!_skipIntro)
            {
                _openingRenderedTime = t;
                float city = Smooth(IntroHoldUntil, IntroRevealUntil, t);
                float dock = Smooth(1.55f, 2.53f, t);
                float menu = Smooth(1.88f, IntroMenuUntil, t);
                float titleHandoff = Smooth(2.49f, IntroMenuUntil, t);
                // Move the title from the centre to the logo's position in the menu.
                Rect logo = _menuLogo.worldBound;
                Vector2 screen = _ui.Top.layout.size;
                if (screen.x > 0f && screen.y > 0f && logo.width > 0f)
                    finish = new Rect(logo.x / screen.x, logo.y / screen.y, logo.width / screen.x, logo.height / screen.y);
                title.style.left = Length.Percent(Mathf.Lerp(start.x, finish.x, dock) * 100f);
                title.style.top = Length.Percent(Mathf.Lerp(start.y, finish.y, dock) * 100f);
                title.style.width = Length.Percent(Mathf.Lerp(start.width, finish.width, dock) * 100f);
                title.style.height = Length.Percent(Mathf.Lerp(start.height, finish.height, dock) * 100f);
                title.style.opacity = (_introLayers != null ? 1f : Smooth(0f, IntroLogoIn, t)) * (1f - titleHandoff);
                if (_introLayers != null) AnimateIntroLayers(t);
                pulse.style.width = Length.Percent(48f * Smooth(.15f, .60f, t));
                pulse.style.opacity = .8f * (1f - city);
                _introOverlay.style.backgroundColor = new Color(.051f, .082f, .125f, 1f - city);
                SetMenuReveal(menu, titleHandoff);
                if (t >= IntroMenuUntil) break;
                yield return null;
                // First-frame scene and shader work can take longer than the entire opening.
                t += Mathf.Min(Time.unscaledDeltaTime, 1f / 15f);
            }

            FinishIntro();
        }

        private void FinishIntro()
        {
            SetMenuReveal(1f, 1f);
            _introOverlay.RemoveFromHierarchy();
            _introOverlay = null;
            _introLayers = null;
            _audio?.SetMusicAllowed(true);
        }

        // The logo is split into its two chevrons and the word, drawn over the same frame as the full artwork.
        private static VisualElement[] CreateIntroLayers()
        {
            var layers = new VisualElement[IntroLayerArt.Length];
            for (int i = 0; i < layers.Length; i++)
            {
                var art = Resources.Load<Texture2D>(IntroLayerArt[i]);
                if (art == null) return null;
                layers[i] = HudBox("x-intro__layer");
                layers[i].style.backgroundImage = new StyleBackground(art);
            }
            return layers;
        }

        // The two halves of the X glide in from opposite sides and meet, then the word follows.
        private void AnimateIntroLayers(float t)
        {
            SetIntroLayer(_introLayers[0], EaseOut(0f, .46f, t), -14f);
            SetIntroLayer(_introLayers[1], EaseOut(.06f, .52f, t), 14f);
            SetIntroLayer(_introLayers[2], EaseOut(.30f, .70f, t), -3f);
        }

        private static void SetIntroLayer(VisualElement layer, float shown, float fromPercent)
        {
            layer.style.opacity = shown;
            layer.style.translate = new Translate(Length.Percent(fromPercent * (1f - shown)), 0f, 0f);
        }

        private static float EaseOut(float from, float to, float t)
        {
            float u = Mathf.InverseLerp(from, to, t);
            return 1f - (1f - u) * (1f - u) * (1f - u);
        }

        private static float Smooth(float from, float to, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));
    }
}
