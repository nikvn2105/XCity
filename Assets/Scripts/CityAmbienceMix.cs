using System;

namespace XCity
{
    internal enum AmbienceLayer
    {
        TrafficLight, TrafficBusy, City, Birds, Crickets, Wind, River, Sea, RainLight, RainHeavy, Construction, Count
    }

    internal struct AmbienceSample
    {
        internal float Hour, Height, Traffic, Commercial, Greenery, Residential, RiverMeters, SeaMeters, Rain, Construction;
        internal bool Active;
    }

    internal static class CityAmbienceMix
    {
        internal static void Evaluate(in AmbienceSample s, Span<float> gains)
        {
            gains.Clear();
            if (!s.Active) return;

            float nearGround = 1f - Ramp(35f, 300f, s.Height);
            float atStreet = 1f - Ramp(15f, 105f, s.Height);
            float traffic = Clamp(s.Traffic);
            float daytime = Window(s.Hour, 6f, 20f, 1f);
            float busy = traffic * daytime;
            gains[(int)AmbienceLayer.TrafficLight] = nearGround * Ramp(0f, .25f, traffic) * (1f - .83f * busy) * .65f;
            gains[(int)AmbienceLayer.TrafficBusy] = nearGround * Ramp(.22f, .87f, busy);
            gains[(int)AmbienceLayer.City] = atStreet * Clamp(s.Commercial) * Window(s.Hour, 7f, 20f, .5f) * .8f;
            gains[(int)AmbienceLayer.Birds] = nearGround * (.16f + .84f * Clamp(s.Greenery)) *
                Window(s.Hour, 5f, 9f, .35f);
            float atNight = s.Hour < 5f ? 1f - Ramp(4.5f, 5f, s.Hour) : Ramp(20f, 20.5f, s.Hour);
            gains[(int)AmbienceLayer.Crickets] = nearGround * Clamp(s.Residential) * atNight * .85f;
            gains[(int)AmbienceLayer.Wind] = Ramp(55f, 280f, s.Height) * .9f;
            gains[(int)AmbienceLayer.River] = nearGround * (1f - Ramp(8f, 100f, s.RiverMeters)) * .85f;
            gains[(int)AmbienceLayer.Sea] = nearGround * (1f - Ramp(12f, 175f, s.SeaMeters));
            gains[(int)AmbienceLayer.RainLight] = nearGround * Clamp(s.Rain * 2f) * (1f - Ramp(.45f, .75f, s.Rain));
            gains[(int)AmbienceLayer.RainHeavy] = nearGround * Ramp(.45f, .75f, s.Rain);
            gains[(int)AmbienceLayer.Construction] = atStreet * Clamp(s.Construction) * .33f;
        }

        private static float Window(float value, float start, float end, float edge) =>
            Ramp(start, start + edge, value) * (1f - Ramp(end - edge, end, value));

        private static float Ramp(float start, float end, float value) => Clamp((value - start) / (end - start));
        private static float Clamp(float value) => Math.Max(0f, Math.Min(1f, value));
    }
}
