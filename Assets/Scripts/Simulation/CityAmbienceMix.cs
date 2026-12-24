using System;

namespace XCity
{
    internal enum AmbienceLayer
    {
        TrafficLight,
        TrafficBusy,
        City,
        Birds,
        Crickets,
        Wind,
        River,
        Sea,
        RainLight,
        RainHeavy,
        Construction,
        IndustrialHum,
        MarketBustle,
        RuralDay,
        HarborQuay,
        MotorbikeTraffic,
        Count
    }

    internal struct AmbienceSample
    {
        internal float Hour, Height, Traffic, Commercial, Greenery, Residential, RiverMeters, SeaMeters, Rain, Construction;
        internal float Industrial, Market, Rural, Port, Motorbikes, Reflections;
        internal bool Active;
    }

    internal static class CityAmbienceMix
    {
        internal const float DefaultMaxTotalEnergy = 2.6f;

        internal static void Evaluate(in AmbienceSample s, Span<float> gains)
        {
            gains.Clear();
            if (!s.Active || gains.IsEmpty) return;

            float nearGround = 1f - Ramp(35f, 300f, s.Height);
            float atStreet = 1f - Ramp(15f, 105f, s.Height);
            float traffic = Clamp(s.Traffic);
            float daytime = Window(s.Hour, 6f, 20f, 1f);
            float busy = traffic * daytime;
            SetGain(gains, AmbienceLayer.TrafficLight, nearGround * Ramp(0f, .25f, traffic) * (1f - .83f * busy) * .65f);
            SetGain(gains, AmbienceLayer.TrafficBusy, nearGround * Ramp(.22f, .87f, busy));
            SetGain(gains, AmbienceLayer.City, atStreet * Clamp(s.Commercial) * Window(s.Hour, 7f, 20f, .5f) * .8f);
            SetGain(gains, AmbienceLayer.Birds, nearGround * (.16f + .84f * Clamp(s.Greenery)) *
                Window(s.Hour, 5f, 9f, .35f));
            float atNight = s.Hour < 5f ? 1f - Ramp(4.5f, 5f, s.Hour) : Ramp(20f, 20.5f, s.Hour);
            SetGain(gains, AmbienceLayer.Crickets, nearGround * Clamp(s.Residential) * atNight * .85f);
            SetGain(gains, AmbienceLayer.Wind, Ramp(55f, 280f, s.Height) * .9f);
            SetGain(gains, AmbienceLayer.River, nearGround * (1f - Ramp(8f, 100f, s.RiverMeters)) * .85f);
            SetGain(gains, AmbienceLayer.Sea, nearGround * (1f - Ramp(12f, 175f, s.SeaMeters)));
            var rainLayer = s.Rain < .65f ? AmbienceLayer.RainLight : AmbienceLayer.RainHeavy;
            SetGain(gains, rainLayer, nearGround * Clamp(s.Rain));
            SetGain(gains, AmbienceLayer.Construction, atStreet * Clamp(s.Construction) * .33f);

            // Extended regional & activity layers (11..15)
            float industrialShift = .35f + .65f * Window(s.Hour, 6f, 22f, 1f);
            SetGain(gains, AmbienceLayer.IndustrialHum, nearGround * Clamp(s.Industrial) * industrialShift * .75f);
            SetGain(gains, AmbienceLayer.MarketBustle, atStreet * Clamp(s.Market) * Window(s.Hour, 5.5f, 21f, .75f) * .85f);
            SetGain(gains, AmbienceLayer.RuralDay, nearGround * Clamp(s.Rural) * Window(s.Hour, 6f, 19f, .75f) * .70f);
            float portShift = .40f + .60f * Window(s.Hour, 5.5f, 21.5f, 1f);
            SetGain(gains, AmbienceLayer.HarborQuay, nearGround * Clamp(s.Port) * portShift * .80f);
            SetGain(gains, AmbienceLayer.MotorbikeTraffic, atStreet * Clamp(s.Motorbikes) * (.25f + .75f * daytime) * .80f);

            NormalizeAmbienceEnergy(gains, DefaultMaxTotalEnergy);
        }

        internal static void NormalizeAmbienceEnergy(Span<float> gains, float maxTotalEnergy = DefaultMaxTotalEnergy)
        {
            if (gains.IsEmpty) return;
            if (!float.IsFinite(maxTotalEnergy) || maxTotalEnergy <= 0f)
            {
                gains.Clear();
                return;
            }
            float total = 0f;
            for (int i = 0; i < gains.Length; i++)
            {
                float g = float.IsFinite(gains[i]) ? Clamp(gains[i]) : 0f;
                gains[i] = g;
                total += g;
            }
            if (total <= maxTotalEnergy || total <= 0f) return;
            float scale = maxTotalEnergy / total;
            for (int i = 0; i < gains.Length; i++)
                gains[i] *= scale;
        }

        private static void SetGain(Span<float> gains, AmbienceLayer layer, float value)
        {
            int idx = (int)layer;
            if ((uint)idx < (uint)gains.Length)
                gains[idx] = Clamp(value);
        }

        private static float Window(float value, float start, float end, float edge) =>
            Ramp(start, start + edge, value) * (1f - Ramp(end - edge, end, value));

        private static float Ramp(float start, float end, float value) => Clamp((value - start) / (end - start));
        private static float Clamp(float value) => Math.Max(0f, Math.Min(1f, value));
    }
}
