namespace XCity
{
    internal enum WeatherKind { Sunny, Cloudy, Rain, MorningMist }

    /// <summary>A day's weather can be reconstructed without advancing any simulation state.</summary>
    internal readonly struct WeatherSchedule
    {
        internal const int MistStart = 5 * 60;
        internal const int MistEnd = 8 * 60;

        private readonly WeatherKind _start, _first, _last;
        private readonly int _firstMinute, _lastMinute;

        internal WeatherSchedule(int mapSeed, long day)
        {
            _start = Choose(Hash(mapSeed, day - 1, 0));
            _last = Choose(Hash(mapSeed, day, 0));
            uint plan = Hash(mapSeed, day, 1);
            if (plan % 5 == 0)
            {
                _first = WeatherKind.MorningMist;
                _firstMinute = MistStart;
                _lastMinute = MistEnd;
            }
            else
            {
                _first = Choose(Hash(mapSeed, day, 2));
                _firstMinute = 7 * 60 + (int)(plan % (5 * 60));
                _lastMinute = 16 * 60 + (int)((plan >> 12) % (7 * 60));
            }
        }

        internal WeatherKind At(float minute) => minute < _firstMinute ? _start : minute < _lastMinute ? _first : _last;

        private static WeatherKind Choose(uint roll) => (roll % 20) switch
        {
            < 10 => WeatherKind.Sunny,
            < 16 => WeatherKind.Cloudy,
            _ => WeatherKind.Rain
        };

        private static uint Hash(int seed, long day, uint salt)
        {
            unchecked
            {
                uint value = (uint)seed ^ (uint)day * 0x9e3779b9u ^ (uint)(day >> 32) * 0x85ebca6bu ^ salt * 0xc2b2ae35u;
                value = (value ^ (value >> 16)) * 0x7feb352du;
                value = (value ^ (value >> 15)) * 0x846ca68bu;
                return value ^ (value >> 16);
            }
        }
    }

    internal readonly struct WeatherBlend
    {
        internal readonly float Cloud, Rain, Mist;

        private WeatherBlend(float cloud, float rain, float mist)
        {
            Cloud = cloud;
            Rain = rain;
            Mist = mist;
        }

        internal static WeatherBlend For(WeatherKind kind) => kind switch
        {
            WeatherKind.Cloudy => new WeatherBlend(1f, 0f, 0f),
            WeatherKind.Rain => new WeatherBlend(0f, 1f, 0f),
            WeatherKind.MorningMist => new WeatherBlend(0f, 0f, 1f),
            _ => default
        };

        internal static WeatherBlend Mix(WeatherBlend from, WeatherBlend to, float t) =>
            new WeatherBlend(from.Cloud + (to.Cloud - from.Cloud) * t,
                from.Rain + (to.Rain - from.Rain) * t, from.Mist + (to.Mist - from.Mist) * t);

        internal WeatherBlend FadeMorningMist(float minute)
        {
            float fade = minute < WeatherSchedule.MistStart ? 0f :
                System.Math.Clamp((WeatherSchedule.MistEnd - minute) / 30f, 0f, 1f);
            return new WeatherBlend(Cloud, Rain, Mist * fade * fade * (3f - 2f * fade));
        }
    }
}
