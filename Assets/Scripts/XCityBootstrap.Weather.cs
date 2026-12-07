using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const string WeatherSettingKey = "xcity.weather.automatic";
        private WeatherSystem _weather;
        private bool _weatherAutomatic = true;
        private WeatherKind? _weatherPreview;
        private UnityEngine.UIElements.Button _weatherIcon;
        private WeatherKind _shownWeather = (WeatherKind)(-1);
        private float _lastFog;

        private void SyncWeatherAndClock()
        {
            double days = GameDays;
            long day = (long)days;
            double cycle = GameClock.CycleAt(DisplayTick, DisplayRemainder);
            float minute = GameClock.ClockMinutes(cycle);
            if (_weatherPreview is WeatherKind forced) _weather.Preview(forced, _graphicsLevel);
            else _weather.Update(_worldV2.City.Map.Seed, day, minute, _weatherAutomatic, _graphicsLevel,
                Time.unscaledDeltaTime, !MainMenuOpen);

            WeatherBlend visual = _weather.Visual;
            _dayNight.SyncClock(cycle, visual, skyOnly: _graphicsLevel == 0, lightningFlash: _weather.LightningFlash);
            if (_weather.ConsumeLightningStrike(out float thunderDelay, out float thunderPan))
                _audio?.ScheduleThunder(thunderDelay, thunderPan);
            if (visual.Mist != _lastFog)
            {
                _lastFog = visual.Mist;
                if (_graphicsLevel > 0) UpdateAtmosphereRanges();
            }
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

        private UnityEngine.UIElements.Button CreateWeatherIcon()
        {
            _weatherIcon = XUi.Styled(new UnityEngine.UIElements.Button(() =>
                ShowToast(UiText.WeatherName(_weather.Kind), ChipKind.Neutral, UiIcon.Info)), "x-weather");
            RefreshWeatherIcon();
            return _weatherIcon;
        }

        private void RefreshWeatherIcon()
        {
            if (_weatherIcon == null || _weather == null || _weather.Kind == _shownWeather) return;
            _shownWeather = _weather.Kind;
            _weatherIcon.text = _shownWeather switch
            {
                WeatherKind.Cloudy => UiIcon.Cloud,
                WeatherKind.Rain => UiIcon.Rain,
                WeatherKind.MorningMist => UiIcon.Fog,
                _ => UiIcon.Sunny
            };
            _weatherIcon.EnableInClassList("x-weather--sunny", _shownWeather == WeatherKind.Sunny);
        }

        private void DisposeWeather() => _weather?.Dispose();
    }
}
