using System;
using UnityEngine.UIElements;

namespace XCity
{
    // Compact 30-day bar chart built from 30 pre-allocated VisualElement bars (0-alloc on steady frames).
    internal sealed class TrendBarChart : VisualElement
    {
        private readonly VisualElement[] _bars = new VisualElement[V2.DailyHistoryV2.Capacity];
        private readonly int _metric;

        internal TrendBarChart(int metric)
        {
            _metric = metric;
            AddToClassList("x-trend-bars");
            for (int i = 0; i < _bars.Length; i++)
            {
                var slot = XUi.Styled(new VisualElement(), "x-trend-bar-slot");
                var bar = XUi.Styled(new VisualElement(), "x-trend-bar");
                slot.Add(bar);
                Add(slot);
                _bars[i] = bar;
            }
        }

        internal void Refresh(V2.DailyHistoryV2 history)
        {
            int count = history != null ? history.Count : 0;
            if (count == 0)
            {
                for (int i = 0; i < _bars.Length; i++)
                    _bars[i].style.display = DisplayStyle.None;
                return;
            }

            int min, max, latest;
            history.GetMinMaxLatest(_metric, out min, out max, out latest);
            float low = _metric == V2.DailyHistoryV2.MetricTrafficFlow ? 0f : Math.Min(0, min);
            float high = _metric == V2.DailyHistoryV2.MetricTrafficFlow ? 100f : Math.Max(max, low + 1f);
            if (_metric == V2.DailyHistoryV2.MetricNetIncome)
            {
                int absMax = Math.Max(1, Math.Max(Math.Abs(min), Math.Abs(max)));
                low = -absMax;
                high = absMax;
            }
            else if (high <= low)
            {
                high = low + 1f;
            }

            float span = high - low;
            for (int i = 0; i < _bars.Length; i++)
            {
                var bar = _bars[i];
                if (i >= count)
                {
                    bar.style.display = DisplayStyle.None;
                    continue;
                }
                bar.style.display = DisplayStyle.Flex;
                int value = V2.DailyHistoryV2.GetMetricValue(history[i], _metric);
                float normalized = _metric == V2.DailyHistoryV2.MetricNetIncome
                    ? Math.Abs(value) / (high > 0f ? high : 1f)
                    : (value - low) / span;
                float heightPercent = Math.Clamp(normalized * 100f, 8f, 100f);
                bar.style.height = Length.Percent(heightPercent);

                bool negative = value < 0;
                bool warning = _metric == V2.DailyHistoryV2.MetricTrafficFlow && value < 70 && value >= 45;
                bool danger = negative || (_metric == V2.DailyHistoryV2.MetricTrafficFlow && value < 45);
                bool good = (_metric == V2.DailyHistoryV2.MetricNetIncome && value > 0) ||
                    (_metric == V2.DailyHistoryV2.MetricTrafficFlow && value >= 70);

                bar.EnableInClassList("x-trend-bar--danger", danger);
                bar.EnableInClassList("x-trend-bar--warning", warning);
                bar.EnableInClassList("x-trend-bar--good", good && !danger && !warning);
            }
        }
    }
}
