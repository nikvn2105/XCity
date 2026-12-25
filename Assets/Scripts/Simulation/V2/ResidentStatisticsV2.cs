using System;
using System.Collections.Generic;

namespace XCity.V2
{
    [Serializable]
    public struct ResidentTrendSampleV2
    {
        public long Day;
        public SavedId District;
        public int Population, Births, Deaths, Arrivals, Departures;
    }

    public sealed class ResidentStatisticsV2
    {
        private readonly ResidentRegistryV2 _residents;
        private readonly CitizenAssignmentsV2 _assignments;
        private readonly BuildingManagerV2 _buildings;
        private readonly DistrictManagerV2 _districts;
        private readonly List<long> _people = new List<long>();
        private readonly List<EntityId> _sites = new List<EntityId>();
        private readonly List<EntityId> _districtIds = new List<EntityId>();
        private readonly List<ResidentTrendSampleV2> _history = new List<ResidentTrendSampleV2>(DailyHistoryV2.Capacity);
        private readonly Dictionary<EntityId, ResidentTrendSampleV2> _today = new Dictionary<EntityId, ResidentTrendSampleV2>(1);
        private readonly Dictionary<EntityId, int> _districtPopulations = new Dictionary<EntityId, int>();
        private int _districtVersion = -1;

        internal ResidentStatisticsV2(ResidentRegistryV2 residents, CitizenAssignmentsV2 assignments,
            BuildingManagerV2 buildings, DistrictManagerV2 districts)
        {
            (_residents, _assignments, _buildings, _districts) = (residents, assignments, buildings, districts);
            RefreshDistricts();
        }

        public sealed class Summary
        {
            private readonly int[,] _ages = new int[Enum.GetValues(typeof(ResidentAgeGroup)).Length, 3];
            private readonly int[] _genders = new int[3];
            private readonly int[] _education = new int[Enum.GetValues(typeof(EducationCredentialV2)).Length];
            private readonly int[] _industries = new int[Enum.GetValues(typeof(JobIndustryV2)).Length];
            private readonly (int Used, int Capacity)[] _seats = new (int, int)[Enum.GetValues(typeof(EducationTierV2)).Length];
            public int Population { get; private set; }
            public int Displaced { get; private set; }
            public int UnknownEducation { get; private set; }
            public int EmployedAtSites { get; private set; }
            public int JobCapacity { get; private set; }
            public int AgeCount(ResidentAgeGroup age, ResidentGender gender) => _ages[(int)age, (int)gender];
            public int GenderCount(ResidentGender gender) => _genders[(int)gender];
            public int EducationCount(EducationCredentialV2 credential) => _education[(int)credential];
            public int IndustryCount(JobIndustryV2 industry) => _industries[(int)industry];
            public (int Used, int Capacity) SchoolSeats(EducationTierV2 tier) => _seats[(int)tier];

            internal void Add(in ResidentViewV2 person, bool assigned, in ResidentAssignmentV2 assignment)
            {
                Population++;
                if (person.Status == ResidentStatus.Displaced) Displaced++;
                _ages[(int)person.AgeGroup, (int)person.Gender]++;
                _genders[(int)person.Gender]++;
                if (!assigned) { UnknownEducation++; return; }
                _education[(int)assignment.Credential]++;
                if (assignment.Employment == CitizenEmploymentV2.Employed)
                    _industries[(int)assignment.Industry]++;
            }

            internal void AddSite(int staffed, int jobs, EducationTierV2 tier, int enrolled, int seats)
            {
                EmployedAtSites += staffed;
                JobCapacity += jobs;
                ref var total = ref _seats[(int)tier];
                total.Used += enrolled;
                total.Capacity += seats;
            }
        }

        public Summary Read(EntityId district = default)
        {
            var result = new Summary();
            _residents.CopyResidentIds(_people);
            foreach (long id in _people)
            {
                if (!_residents.TryGetResident(id, out var person) || district.IsValid && DistrictOf(person.Home) != district) continue;
                bool assigned = _assignments.TryGetResident(id, out var assignment);
                result.Add(in person, assigned, in assignment);
            }
            _buildings.CopyIds(_sites);
            foreach (var id in _sites)
            {
                if (district.IsValid && DistrictOf(id) != district ||
                    !_assignments.TryGetCapacity(id, out int jobs, out var tier, out int seats)) continue;
                result.AddSite(_assignments.StaffedJobs(id), jobs, tier, _assignments.Enrollment(id), seats);
            }
            return result;
        }

        public void CopyHistory(EntityId district, List<ResidentTrendSampleV2> results)
        {
            results.Clear();
            foreach (var sample in _history)
                if (sample.District.Value == district) results.Add(sample);
        }

        public void CopyBuildingResidents(EntityId building, List<long> results)
        {
            results.Clear();
            if (!_buildings.TryGet(building, out var site)) return;
            if (site.Type == CellType.Residential)
            {
                _residents.CopyResidentsAtHome(building, results);
                return;
            }
            _residents.CopyResidentIds(_people);
            foreach (long id in _people)
                if (_residents.TryGetResident(id, out var resident) && (resident.School == building || resident.Workplace == building))
                    results.Add(id);
        }

        public ResidentTrendSampleV2 Today(EntityId district = default) =>
            _today.TryGetValue(district, out var sample) ? sample : default;

        internal EntityId DistrictOf(EntityId site)
        {
            if (_districts == null || !_buildings.IsAlive(site)) return default;
            ref readonly var b = ref _buildings.GetSimulationRef(site);
            // A geometry edit can occur between economy ticks.
            return b.DistrictVersion == _districts.Version ? b.DistrictId :
                _districts.TryFindDistrictAt(new Vec2(b.Position.X, b.Position.Z), out var district) ? district : default;
        }

        internal void Record(EntityId district, int births = 0, int deaths = 0, int arrivals = 0, int departures = 0)
        {
            if ((births | deaths | arrivals | departures) == 0) return;
            AddFlow(default, births, deaths, arrivals, departures);
            if (district.IsValid) AddFlow(district, births, deaths, arrivals, departures);
        }

        private void AddFlow(EntityId district, int births, int deaths, int arrivals, int departures)
        {
            var sample = Today(district);
            sample.District = new SavedId(district);
            sample.Births += births;
            sample.Deaths += deaths;
            sample.Arrivals += arrivals;
            sample.Departures += departures;
            _today[district] = sample;
        }

        internal void FinishDay(long day, IReadOnlyList<EntityId> buildings)
        {
            RefreshDistricts();
            int expired = 0;
            while (expired < _history.Count && _history[expired].Day <= day - DailyHistoryV2.Capacity) expired++;
            _history.RemoveRange(0, expired);
            WriteSample(default, day, _residents.Count);
            if (_districtIds.Count > 0)
            {
                _districtPopulations.Clear();
                for (int i = 0; i < buildings.Count; i++)
                {
                    var id = buildings[i];
                    int count = _residents.AtHome(id);
                    if (count == 0) continue;
                    var district = DistrictOf(id);
                    if (!district.IsValid) continue;
                    _districtPopulations.TryGetValue(district, out int total);
                    _districtPopulations[district] = total + count;
                }
                foreach (var district in _districtIds)
                    WriteSample(district, day, _districtPopulations.TryGetValue(district, out int population) ? population : 0);
            }
            _today.Clear();
        }

        internal void RefreshDistricts()
        {
            if (_districts == null || _districtVersion == _districts.Version) return;
            _districtVersion = _districts.Version;
            _districts.CopyDistrictIds(_districtIds);
            _districtIds.Sort();
            int historyCapacity = (_districtIds.Count + 1) * DailyHistoryV2.Capacity;
            if (_history.Capacity < historyCapacity) _history.Capacity = historyCapacity;
            _districtPopulations.EnsureCapacity(_districtIds.Count);
            _today.EnsureCapacity(_districtIds.Count + 1);
        }

        private void WriteSample(EntityId district, long day, int population)
        {
            var sample = Today(district);
            sample.Day = day;
            sample.District = new SavedId(district);
            sample.Population = population;
            _history.Add(sample);
        }

        internal ResidentTrendSampleV2[] CaptureHistory() => _history.ToArray();
        internal ResidentTrendSampleV2[] CaptureToday()
        {
            var samples = new ResidentTrendSampleV2[_today.Count];
            _today.Values.CopyTo(samples, 0);
            Array.Sort(samples, (a, b) => a.District.Value.CompareTo(b.District.Value));
            return samples;
        }

        internal void Restore(ResidentTrendSampleV2[] history, ResidentTrendSampleV2[] today, long day)
        {
            _history.Clear();
            _today.Clear();
            if (history != null)
            {
                foreach (var entry in history)
                    if (entry.Day >= Math.Max(1, day - DailyHistoryV2.Capacity) && entry.Day < day) _history.Add(entry);
                _history.Sort((a, b) =>
                {
                    int order = a.Day.CompareTo(b.Day);
                    return order != 0 ? order : a.District.Value.CompareTo(b.District.Value);
                });
            }
            if (today != null)
                foreach (var entry in today) _today[entry.District.Value] = entry;
        }
    }
}
