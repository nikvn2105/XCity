using System;

namespace XCity
{
    // Scales the statistics chart (metrics in UiText.StatsMetrics order). Plain C# so the tests run it without Unity.
    internal static class ChartScale
    {
        internal static float Value(CityDaySample sample, int metric) => metric switch
        {
            0 => sample.population,
            1 => sample.money,
            2 => sample.happiness,
            3 => sample.averageCongestion,
            4 => sample.garbageProduced == 0 ? 0f : sample.garbageCollected * 100f / sample.garbageProduced,
            5 => sample.PublicTransportRiders,
            6 => sample.childrenPercent,
            7 => sample.seniorsPercent,
            _ => sample.universityPercent
        };

        // Samples from before the age shares were recorded have no value for them.
        internal static bool Recorded(CityDaySample sample, int metric) => metric < 6 || sample.demographicsRecorded;

        // Shares keep a 0..100 axis; other metrics fit the recorded values, with a little height when they are flat.
        internal static (float Min, float Max) Range(DayHistory<CityDaySample> history, int metric)
        {
            if (metric is 2 or 3 or 4 or 6 or 7 or 8) return (0f, 100f);
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            for (int i = 0; i < history.Count; i++)
            {
                if (!Recorded(history[i], metric)) continue;
                float value = Value(history[i], metric);
                min = Math.Min(min, value);
                max = Math.Max(max, value);
            }
            if (float.IsPositiveInfinity(min)) return (0f, 1f);
            return (min, max > min ? max : min + Math.Max(1f, Math.Abs(min) * 0.03f));
        }

        internal static float Lerp(float min, float max, float at) => min + (max - min) * at;

        // Across the chart (0..1); a single sample sits in the middle.
        internal static float X(int index, int count) => count <= 1 ? 0.5f : index / (float)(count - 1);

        // Up the chart (0 at the bottom, 1 at the top).
        internal static float Y(float value, float min, float max) => max <= min ? 0f : Clamp01((value - min) / (max - min));

        // The sample nearest a tap at x (0..1 across the chart), or -1 without samples.
        internal static int Nearest(float x, int count) =>
            count == 0 ? -1 : (int)Math.Round(Clamp01(x) * (count - 1), MidpointRounding.AwayFromZero);

        // The sample named by day label 0 (left), 1 (middle) or 2 (right), or -1 when that label stays empty.
        internal static int DayLabelSample(int label, int count) => count switch
        {
            0 => -1,
            1 => label == 1 ? 0 : -1,
            2 => label == 1 ? -1 : label / 2,
            _ => (count - 1) * label / 2
        };

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }
}
