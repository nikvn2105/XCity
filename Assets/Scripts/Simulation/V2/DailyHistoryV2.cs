using System;

namespace XCity.V2
{
    [Serializable]
    public struct DailyHistorySampleV2
    {
        public long Day;
        public int Population;
        public int ResidentialDemand;
        public int Funds;
        public int NetIncome;
        public int TrafficFlowPercent;
    }

    /// <summary>
    /// 0-allocation fixed-size 30-day ring buffer storing daily city metrics for trend charts and save persistence.
    /// </summary>
    public sealed class DailyHistoryV2
    {
        public const int Capacity = 30;
        public const int MetricPopulation = 0;
        public const int MetricFunds = 1;
        public const int MetricNetIncome = 2;
        public const int MetricTrafficFlow = 3;
        public const int MetricCount = 4;

        private readonly DailyHistorySampleV2[] _samples = new DailyHistorySampleV2[Capacity];
        private int _start;

        public int Count { get; private set; }

        public DailyHistorySampleV2 this[int index]
        {
            get
            {
                if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
                return _samples[(_start + index) % Capacity];
            }
        }

        public DailyHistorySampleV2 Latest => Count > 0 ? this[Count - 1] : default;

        public void Record(in DailyHistorySampleV2 sample)
        {
            var sanitized = sample;
            sanitized.TrafficFlowPercent = Math.Clamp(sanitized.TrafficFlowPercent, 0, 100);
            if (sanitized.Population < 0) sanitized.Population = 0;
            _samples[(_start + Count) % Capacity] = sanitized;
            if (Count < Capacity) Count++;
            else _start = (_start + 1) % Capacity;
        }

        public void Clear()
        {
            _start = 0;
            Count = 0;
        }

        public DailyHistorySampleV2[] Capture()
        {
            if (Count == 0) return Array.Empty<DailyHistorySampleV2>();
            var result = new DailyHistorySampleV2[Count];
            for (int i = 0; i < Count; i++) result[i] = this[i];
            return result;
        }

        public void Restore(DailyHistorySampleV2[] samples)
        {
            Clear();
            if (samples == null || samples.Length == 0) return;
            int offset = samples.Length > Capacity ? samples.Length - Capacity : 0;
            for (int i = offset; i < samples.Length; i++)
                Record(samples[i]);
        }

        public static int GetMetricValue(in DailyHistorySampleV2 sample, int metric) => metric switch
        {
            MetricPopulation => sample.Population,
            MetricFunds => sample.Funds,
            MetricNetIncome => sample.NetIncome,
            _ => sample.TrafficFlowPercent
        };

        public void GetMinMaxLatest(int metric, out int min, out int max, out int latest)
        {
            if (Count == 0)
            {
                min = max = latest = 0;
                return;
            }
            int first = GetMetricValue(this[0], metric);
            min = max = latest = first;
            for (int i = 1; i < Count; i++)
            {
                int value = GetMetricValue(this[i], metric);
                if (value < min) min = value;
                if (value > max) max = value;
                latest = value;
            }
        }
    }
}
