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
            _skipIntro = false;
            _openingRenderedTime = 0f;
            SetMenuReveal(0f, 0f);
            _introOverlay = XUi.Styled(new VisualElement(), "x-intro");
            _introOverlay.RegisterCallback<ClickEvent>(_ => SkipOpening());
            var title = HudBox("x-intro__title");
            title.Add(CreateMenuLogo());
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
                title.style.opacity = Smooth(0f, IntroLogoIn, t) * (1f - titleHandoff);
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
        }

        private static float Smooth(float from, float to, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));
    }
}
