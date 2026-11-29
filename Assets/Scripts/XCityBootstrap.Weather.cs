using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const string WeatherSettingKey = "xcity.weather.automatic";
        private WeatherSystem _weather;
        private bool _weatherAutomatic = true;
        private WeatherKind? _weatherPreview;
        private Button _weatherButton;
        private Image _weatherIcon;
        private readonly Sprite[] _weatherSprites = new Sprite[4];
        private readonly Texture2D[] _weatherTextures = new Texture2D[4];
        private WeatherKind _shownWeather = (WeatherKind)(-1);
        private float _lastFog;

        private void SyncWeatherAndClock()
        {
            double days = GameDays;
            long day = (long)days;
            float cycle = (float)(days - day);
            float minute = DayNightSystem.DaylightClock(cycle) * 1440f;
            if (_weatherPreview is WeatherKind forced) _weather.Preview(forced, _graphicsLevel);
            else _weather.Update(_city.Map.Seed, day, minute, _weatherAutomatic, _graphicsLevel,
                Time.unscaledDeltaTime, !MainMenuOpen);

            WeatherBlend visual = _weather.Visual;
            _dayNight.SyncClock(cycle, visual, skyOnly: _graphicsLevel == 0);
            if (visual.Mist != _lastFog)
            {
                _lastFog = visual.Mist;
                if (_graphicsLevel > 0) UpdateAtmosphereRanges();
            }
            _audio?.SetRain(MainMenuOpen || _graphicsLevel == 0 ? 0f : visual.Rain);
            RefreshWeatherIcon();
        }

        private void ToggleWeather()
        {
            _weatherAutomatic = !_weatherAutomatic;
            PlayerPrefs.SetInt(WeatherSettingKey, _weatherAutomatic ? 1 : 0);
            PlayerPrefs.Save();
            RefreshSettingsButtons();
            SyncWeatherAndClock();
        }

        private void SetupWeatherIcon(Transform parent)
        {
            Button button = CreateIconButton(parent, "", "WeatherIcon");
            button.image.color = Color.clear;
            var layout = button.GetComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = 28f;

            _weatherIcon = new GameObject("WeatherGlyph", typeof(RectTransform)).AddComponent<Image>();
            _weatherIcon.transform.SetParent(button.transform, false);
            _weatherIcon.rectTransform.anchorMin = _weatherIcon.rectTransform.anchorMax = new Vector2(.5f, .5f);
            _weatherIcon.rectTransform.sizeDelta = new Vector2(23f, 23f);
            _weatherIcon.raycastTarget = false;
            for (int i = 0; i < _weatherSprites.Length; i++) CreateWeatherIcon((WeatherKind)i);
            button.onClick.AddListener(() => ShowToast(UiText.WeatherName(_weather.Kind), UiTheme.Sky, UiIcon.Info));
            RefreshWeatherIcon();
        }

        private void RefreshWeatherIcon()
        {
            if (_weatherIcon == null || _weather.Kind == _shownWeather) return;
            _shownWeather = _weather.Kind;
            _weatherIcon.sprite = _weatherSprites[(int)_shownWeather];
            _weatherIcon.color = _shownWeather == WeatherKind.Sunny ? UiTheme.Gold : UiTheme.Sky;
        }

        private void CreateWeatherIcon(WeatherKind kind)
        {
            const int size = 40;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2((x + .5f) / size * 2f - 1f, (y + .5f) / size * 2f - 1f);
                float cloud = Mathf.Min((p - new Vector2(-.4f, .02f)).magnitude - .27f,
                    Mathf.Min((p - new Vector2(-.03f, .25f)).magnitude - .42f,
                        (p - new Vector2(.41f, .03f)).magnitude - .31f));
                float shape = Mathf.Max(cloud, -.24f - p.y);
                switch (kind)
                {
                    case WeatherKind.Sunny:
                        float radius = p.magnitude;
                        float angle = Mathf.Atan2(p.y, p.x);
                        float spokes = Mathf.Max(Mathf.Abs(radius - .74f) - .13f, (.91f - Mathf.Cos(angle * 8f)) * .25f);
                        shape = Mathf.Min(radius - .43f, spokes);
                        break;
                    case WeatherKind.Rain:
                        for (int i = -1; i <= 1; i++)
                            shape = Mathf.Min(shape, Mathf.Max(Mathf.Abs(p.y + .55f) - .14f,
                                Mathf.Abs(p.x - i * .32f - (p.y + .55f) * .45f) - .047f));
                        break;
                    case WeatherKind.MorningMist:
                        for (int i = -1; i <= 1; i++)
                            shape = Mathf.Min(shape, Mathf.Max(Mathf.Abs(p.x) - (.68f - .14f * Mathf.Abs(i)),
                                Mathf.Abs(p.y - i * .32f) - .065f));
                        shape = Mathf.Max(shape, p.y - .40f);
                        break;
                }
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(.5f - shape * 20f) * 255f));
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Weather " + kind };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            _weatherTextures[(int)kind] = texture;
            _weatherSprites[(int)kind] = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f));
        }

        private void DisposeWeather()
        {
            _weather?.Dispose();
            foreach (Sprite sprite in _weatherSprites)
                if (sprite != null) Destroy(sprite);
            foreach (Texture2D texture in _weatherTextures)
                if (texture != null) Destroy(texture);
        }
    }
}
