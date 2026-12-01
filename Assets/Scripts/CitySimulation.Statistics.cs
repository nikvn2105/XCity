using System;

namespace XCity
{
    internal static class GameClock
    {
        internal const float TickSeconds = 1.5f;
        internal const float CycleSeconds = 1200f; // 20 real minutes per game day at 1x
        private const decimal StartFraction = 0.43m;
        internal const float StartTime = (float)StartFraction;
        internal const int TicksPerDay = (int)(CycleSeconds / TickSeconds);
        private const int StartTicks = (int)(StartFraction * TicksPerDay);
        internal const int FirstMidnightTick = TicksPerDay - StartTicks;

        internal static long DayAt(long tick) => tick / TicksPerDay + (tick % TicksPerDay + StartTicks) / TicksPerDay + 1;
        internal static double TimeAt(long tick, float remainder) =>
            ((double)tick + StartTicks + remainder / TickSeconds) / TicksPerDay;
    }

    [Serializable]
    internal struct CityDaySample
    {
        public long day;
        public int population, money, netPerTick, happiness, employed, vacant;
        public int childrenPercent, seniorsPercent, universityPercent;
        public bool demographicsRecorded;
        public bool housingRecorded;
        public int housingCapacity;
        public MigrationCounts migration, unassignedMigration;
        public int roads, jammed, garbageCollected, garbageProduced, busRiders, metroRiders;
        internal float JamRate => roads == 0 ? 0f : jammed * 100f / roads;
    }

    [Serializable]
    internal struct DistrictDaySample
    {
        public long day;
        public int population, jobs, happiness, tax, serviceSpending, roads, jammed;
        public bool housingRecorded;
        public int housingCapacity;
        public MigrationCounts migration;
        internal int Net => tax - serviceSpending;
        internal float JamRate => roads == 0 ? 0f : jammed * 100f / roads;
    }

    [Serializable]
    internal struct DistrictHistoryData
    {
        public int id;
        public DistrictDaySample[] samples;
    }

    internal sealed class DayHistory<T> where T : struct
    {
        internal const int Capacity = 30;
        private readonly T[] _samples = new T[Capacity];
        private int _start;
        internal int Count { get; private set; }
        internal T this[int index] => _samples[(_start + index) % Capacity];

        internal void Add(T sample)
        {
            _samples[(_start + Count) % Capacity] = sample;
            if (Count < Capacity) Count++;
            else _start = (_start + 1) % Capacity;
        }

        internal T[] Snapshot()
        {
            var result = new T[Count];
            for (int i = 0; i < Count; i++) result[i] = this[i];
            return result;
        }
    }

    public sealed partial class CitySimulation
    {
        private struct DistrictTotals
        {
            internal int Population, Jobs, Services, Roads, Jammed;
            internal long Happiness, ResidentialTax, CommercialTax, IndustrialTax;
        }

        private readonly DistrictTotals[] _dailyDistricts = new DistrictTotals[MaxDistricts + 1];
        internal DayHistory<CityDaySample> CityHistory { get; } = new DayHistory<CityDaySample>();
        private readonly DayHistory<DistrictDaySample>[] _districtHistories = new DayHistory<DistrictDaySample>[MaxDistricts + 1];
        private long _dailyNet;
        private int _dailyTicks;

        internal DayHistory<DistrictDaySample> DistrictHistory(int id) => _districtHistories[id];

        private void CompleteStatisticsTick(bool capture, long day, BudgetReport budget)
        {
            _dailyNet += LastNetIncome;
            _dailyTicks++;
            if (!capture) return;

            int roads = 0, jammed = 0, services = 0, busRiders = 0, metroRiders = 0;
            foreach (var district in _dailyDistricts)
            {
                roads += district.Roads;
                jammed += district.Jammed;
                services += district.Services;
            }
            if (_trafficResult != null)
            {
                foreach (int riders in _trafficResult.BusRiders.Values) busRiders += riders;
                foreach (int riders in _trafficResult.MetroRiders.Values) metroRiders += riders;
            }

            RefreshHousingReport();
            var cityMigration = new MigrationCounts();
            int totalHousingCapacity = 0;
            for (int id = 0; id <= MaxDistricts; id++)
            {
                totalHousingCapacity += _housingByDistrict[id].Capacity;
                cityMigration.Add(_migrationToday[id]);
            }
            int filled = Math.Min(Jobs, QualifiedEmployed);
            CityHistory.Add(new CityDaySample
            {
                day = day, population = Population, money = Money, netPerTick = (int)(_dailyNet / _dailyTicks),
                happiness = AverageHappiness, employed = filled, vacant = Jobs - filled, roads = roads, jammed = jammed,
                garbageProduced = _garbageProduced, garbageCollected = _garbageCollected,
                busRiders = busRiders, metroRiders = metroRiders,
                demographicsRecorded = true,
                housingRecorded = true, housingCapacity = totalHousingCapacity,
                migration = cityMigration, unassignedMigration = _migrationToday[0],
                childrenPercent = Population == 0 ? 0 : Children * 100 / Population,
                seniorsPercent = Population == 0 ? 0 : Seniors * 100 / Population,
                universityPercent = Population == 0 ? 0 : UniversityResidents * 100 / Population
            });
            _dailyNet = 0;
            _dailyTicks = 0;

            // Include unassigned cells in the cumulative totals; allocate integer rounding remainders once.
            int serviceBudget = budget.Education + budget.Health + budget.Police + budget.Fire + budget.Garbage + budget.Other + budget.WaterAndSewage;
            long residential = 0, commercial = 0, industrial = 0;
            int allocatedTax = 0, allocatedSpending = 0, servicePrefix = 0;
            for (int id = 0; id <= MaxDistricts; id++)
            {
                var totals = _dailyDistricts[id];
                residential += totals.ResidentialTax;
                commercial += totals.CommercialTax;
                industrial += totals.IndustrialTax;
                const int divisor = 2 * DefaultTaxRate;
                int taxPrefix = (int)(residential / divisor + commercial / (divisor * 100) + industrial / divisor);
                servicePrefix += totals.Services;
                int spendingPrefix = services == 0 ? 0 : (int)((long)servicePrefix * serviceBudget / services);
                if (id != 0 && GetDistrict(id).id != 0)
                {
                    (_districtHistories[id] ??= new DayHistory<DistrictDaySample>()).Add(new DistrictDaySample
                    {
                        day = day, population = totals.Population, jobs = totals.Jobs, roads = totals.Roads,
                        jammed = totals.Jammed, happiness = totals.Population == 0 ? 0 : (int)(totals.Happiness / totals.Population),
                        tax = taxPrefix - allocatedTax, serviceSpending = spendingPrefix - allocatedSpending,
                        housingRecorded = true, housingCapacity = _housingByDistrict[id].Capacity, migration = _migrationToday[id]
                    });
                }
                allocatedTax = taxPrefix;
                allocatedSpending = spendingPrefix;
            }
            Array.Clear(_migrationToday, 0, _migrationToday.Length);
        }

        private void WriteStatistics(CitySnapshot snapshot)
        {
            snapshot.cityHistory = CityHistory.Snapshot();
            snapshot.dayNetSum = _dailyNet;
            snapshot.dayNetTicks = _dailyTicks;
            int count = 0;
            for (int id = 1; id <= MaxDistricts; id++)
                if (_districtHistories[id] != null) count++;
            snapshot.districtHistory = new DistrictHistoryData[count];
            int index = 0;
            for (int id = 1; id <= MaxDistricts; id++)
                if (_districtHistories[id] != null)
                    snapshot.districtHistory[index++] = new DistrictHistoryData { id = id, samples = _districtHistories[id].Snapshot() };
        }

        private bool RestoreStatistics(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < 27) return true;
            if (snapshot.dayNetTicks < 0 || snapshot.dayNetTicks >= GameClock.TicksPerDay) return false;
            _dailyNet = snapshot.dayNetSum;
            _dailyTicks = snapshot.dayNetTicks;
            long nextDay = GameClock.DayAt(snapshot.tick);
            if (snapshot.cityHistory != null)
                foreach (CityDaySample sample in snapshot.cityHistory)
                    if (sample.housingRecorded && snapshot.schemaVersion >= PopulationSchemaVersion && (
                        sample.housingCapacity < sample.population || !sample.migration.IsValid || !sample.unassignedMigration.IsValid)) return false;
            if (!RestoreHistory(CityHistory, snapshot.cityHistory, sample => sample.day, nextDay)) return false;
            if (snapshot.districtHistory == null) return true;
            foreach (var district in snapshot.districtHistory)
            {
                if (GetDistrict(district.id).id == 0 || _districtHistories[district.id] != null) return false;
                if (district.samples != null)
                    foreach (DistrictDaySample sample in district.samples)
                        if (sample.housingRecorded && snapshot.schemaVersion >= PopulationSchemaVersion && (
                            sample.housingCapacity < sample.population || !sample.migration.IsValid)) return false;
                var history = new DayHistory<DistrictDaySample>();
                if (!RestoreHistory(history, district.samples, sample => sample.day, nextDay)) return false;
                _districtHistories[district.id] = history;
            }
            return true;
        }

        private static bool RestoreHistory<T>(DayHistory<T> history, T[] samples, Func<T, long> day, long nextDay) where T : struct
        {
            if (samples == null) return true;
            if (samples.Length > DayHistory<T>.Capacity) return false;
            long previous = 0;
            foreach (T sample in samples)
            {
                long current = day(sample);
                if (current <= previous || current >= nextDay) return false;
                history.Add(sample);
                previous = current;
            }
            return true;
        }
    }
}
