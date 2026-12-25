using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum CitizenEmploymentV2 : byte { Underage, Student, SeekingWork, Employed, Retired }

    public readonly struct ResidentAssignmentV2
    {
        public EntityId School { get; }
        public EducationTierV2? EnrolledTier { get; }
        public EducationCredentialV2 Credential { get; }
        public EntityId Workplace { get; }
        public CitizenEmploymentV2 Employment { get; }
        public JobIndustryV2 Industry { get; }
        public CitizenOccupationV2 Occupation { get; }
        public JobSkillV2 Skill { get; }
        public JobWageBandV2 WageBand { get; }
        public JobShiftV2 Shift { get; }
        public bool PartTime { get; }
        public int DailyWage { get; }
        public int WorkStartHour => Shift switch { JobShiftV2.Day => 8, JobShiftV2.Evening => PartTime ? 17 : 14, JobShiftV2.Night => 22, _ => 0 };
        public int WorkEndHour => Shift switch { JobShiftV2.Day => 16, JobShiftV2.Evening => PartTime ? 21 : 22, JobShiftV2.Night => 6, _ => 0 };

        internal ResidentAssignmentV2(in ResidentViewV2 person, in SavedResidentAssignmentV2 state,
            JobIndustryV2 industry, BuildingModel model, int daysPerYear)
        {
            School = person.School;
            EnrolledTier = School.IsValid ? (EducationTierV2)(state.StudyTier - 1) : (EducationTierV2?)null;
            Credential = state.Credential;
            Workplace = person.Workplace;
            Employment = Workplace.IsValid ? CitizenEmploymentV2.Employed : person.Age >= CitizenAssignmentRulesV2.RetirementAge ?
                CitizenEmploymentV2.Retired : person.Age < 18 ? CitizenEmploymentV2.Underage :
                EnrolledTier == EducationTierV2.University ? CitizenEmploymentV2.Student : CitizenEmploymentV2.SeekingWork;
            Industry = industry;
            Occupation = Workplace.IsValid ? CitizenAssignmentRulesV2.Occupation(industry, model, state.JobGrade) : CitizenOccupationV2.None;
            Skill = CitizenAssignmentRulesV2.Skill(Credential, state.WorkDays >= daysPerYear ? JobSkillV2.Skilled : JobSkillV2.Entry);
            PartTime = Workplace.IsValid && state.PartTime;
            WageBand = Workplace.IsValid ? (JobWageBandV2)state.JobGrade : default;
            Shift = Workplace.IsValid ? CitizenAssignmentRulesV2.Shift(industry, PartTime, state.JobSlot) : JobShiftV2.None;
            DailyWage = Workplace.IsValid ? CitizenAssignmentRulesV2.DailyWage(WageBand, Shift, PartTime) : 0;
        }
    }

    [Serializable]
    public struct SavedResidentAssignmentV2
    {
        public long ResidentId;
        public EducationCredentialV2 Credential;
        public byte StudyTier;
        public int StudyDays, WorkDays, JobSlot;
        public JobSkillV2 JobGrade;
        public bool PartTime;
    }

    public sealed class CitizenAssignmentsV2
    {
        internal delegate int JobCapacity(in BuildingEntity building, in BuildingFacts facts);

        private readonly struct Site
        {
            internal readonly BuildingModel Model;
            internal readonly RoadAccessPoint Access;
            internal readonly int Network, Seats, Jobs;
            internal readonly float SchoolRadius;
            internal readonly EducationTierV2 Tier;
            internal readonly JobIndustryV2 Industry;

            internal Site(in BuildingEntity building, int seats, float radius, EducationTierV2 tier, int jobs, JobIndustryV2 industry)
            {
                Model = building.Model;
                Access = building.Access;
                Network = building.NetworkId;
                (Seats, SchoolRadius, Tier, Jobs, Industry) = (seats, radius, tier, jobs, industry);
            }

            internal bool Matches(in Site site) => Model == site.Model && Network == site.Network && Seats == site.Seats && Jobs == site.Jobs &&
                Industry == site.Industry && SchoolRadius == site.SchoolRadius && Access.EdgeId == site.Access.EdgeId &&
                Access.Distance == site.Access.Distance && Access.RoadPoint.X == site.Access.RoadPoint.X &&
                Access.RoadPoint.Z == site.Access.RoadPoint.Z;
        }

        private struct Resident
        {
            internal long Id, HouseholdId;
            internal int Age;
            internal EntityId Home, School, Workplace;
            internal bool AssignmentChanged;

            internal Resident(in ResidentViewV2 person)
            {
                (Id, HouseholdId, Age, Home, School, Workplace) =
                    (person.Id, person.HouseholdId, person.Age, person.Home, person.School, person.Workplace);
                AssignmentChanged = false;
            }
        }

        private readonly BuildingManagerV2 _buildings;
        private readonly ResidentRegistryV2 _residents;
        private readonly JobCapacity _capacity;
        private readonly Func<Vec2, float> _landValue;
        private readonly SpatialHash2D _index = new SpatialHash2D(128f);
        private readonly Dictionary<(EntityId Home, EntityId Site), (RoadAccessPoint Gate, float Distance)> _retainedRoutes =
            new Dictionary<(EntityId, EntityId), (RoadAccessPoint, float)>(4);
        private readonly ServiceRoadDistanceV2 _routes = new ServiceRoadDistanceV2();
        private Dictionary<EntityId, Site> _sites = new Dictionary<EntityId, Site>(), _nextSites = new Dictionary<EntityId, Site>();
        private readonly Dictionary<long, SavedResidentAssignmentV2> _state = new Dictionary<long, SavedResidentAssignmentV2>();
        private readonly List<long> _ids = new List<long>();
        private readonly List<Resident> _people = new List<Resident>();
        private readonly List<EntityId> _hits = new List<EntityId>();
        private readonly List<(float Distance, EntityId Id)> _nearby = new List<(float, EntityId)>();
        private readonly Dictionary<EntityId, int> _enrolled = new Dictionary<EntityId, int>(), _staffed = new Dictionary<EntityId, int>();
        private readonly int[] _enrolledByTier = new int[ServiceCoverageV2.EducationTierCount];
        private readonly int[] _seatsByTier = new int[ServiceCoverageV2.EducationTierCount];
        private readonly HashSet<(EntityId Id, JobSkillV2 Grade, bool PartTime, int Slot)> _occupiedJobs =
            new HashSet<(EntityId, JobSkillV2, bool, int)>();
        private readonly Dictionary<(EntityId Id, JobSkillV2 Grade, bool PartTime), int> _nextJob =
            new Dictionary<(EntityId, JobSkillV2, bool), int>();
        private readonly Dictionary<long, int> _income = new Dictionary<long, int>(), _householdPressure = new Dictionary<long, int>();
        private readonly Dictionary<EntityId, (int Sum, int Households)> _homePressure = new Dictionary<EntityId, (int, int)>();
        private static readonly Comparison<Resident> HomeThenId = CompareHomeThenId;
        private int _roadVersion = -1, _buildingVersion = -1;
        private (int Residents, int Housed) _population;
        private long _day;
        private float _radius;
        private bool _seedLegacyCredentials;

        public int LaborForce { get; private set; }
        public int Employed { get; private set; }
        public int Unemployed => LaborForce - Employed;
        public int UnemploymentPercent => LaborForce == 0 ? 0 : (int)(Unemployed * 100L / LaborForce);
        public int EducatedResidents { get; private set; }
        public int UniversityGraduates { get; private set; }
        public int JobCapacityTotal { get; private set; }

        internal CitizenAssignmentsV2(BuildingManagerV2 buildings, ResidentRegistryV2 residents, JobCapacity capacity,
            Func<Vec2, float> landValue) => (_buildings, _residents, _capacity, _landValue) = (buildings, residents, capacity, landValue);

        public bool TryGetResident(long id, out ResidentAssignmentV2 assignment)
        {
            if (_state.TryGetValue(id, out var state) && _residents.TryGetResident(id, out var person))
            {
                _sites.TryGetValue(person.Workplace, out var site);
                assignment = new ResidentAssignmentV2(in person, in state, site.Industry, site.Model, _residents.DaysPerYear);
                return true;
            }
            assignment = default;
            return false;
        }

        public int SchoolSeats(EducationTierV2 tier) => (uint)tier < _seatsByTier.Length ? _seatsByTier[(int)tier] : 0;
        public int Enrollment(EducationTierV2 tier) => (uint)tier < _enrolledByTier.Length ? _enrolledByTier[(int)tier] : 0;
        public int Enrollment(EntityId school) => _enrolled.TryGetValue(school, out int count) ? count : 0;
        public int StaffedJobs(EntityId workplace) => _staffed.TryGetValue(workplace, out int count) ? count : 0;
        public bool TryGetCapacity(EntityId id, out int jobs, out EducationTierV2 tier, out int seats)
        {
            bool found = _sites.TryGetValue(id, out var site);
            (jobs, tier, seats) = (site.Jobs, site.Tier, site.Seats);
            return found;
        }

        public int HousingPressure(long householdId) => _householdPressure.TryGetValue(householdId, out int pressure) ? pressure : 0;
        internal int HousingPressure(EntityId home) => _homePressure.TryGetValue(home, out var pressure) ? pressure.Sum / pressure.Households : 0;

        internal void Refresh(IReadOnlyList<EntityId> buildings, bool populationBatch)
        {
            bool sitesChanged = RefreshSites(buildings);
            // RefreshSites covers road edits, destination access and the search radius.
            // Limit old pairs left behind by moves to the scale of two assignments per person.
            if (sitesChanged || _retainedRoutes.Count > 2 * _residents.Count) _retainedRoutes.Clear();
            bool buildingsChanged = _buildingVersion != _buildings.Version;
            _buildingVersion = _buildings.Version;
            var population = (_residents.Count, _residents.HousedCount);
            int days = (int)Math.Clamp(_residents.Day - _day, 0, _residents.DaysPerYear);
            if (!sitesChanged && !buildingsChanged && !populationBatch && _residents.Day == _day && population == _population) return;
            if (_day == 0) days = 0;
            _day = _residents.Day;
            _population = population;

            _residents.CopyResidentIds(_ids);
            _people.Clear();
            foreach (long id in _ids)
                if (_residents.TryGetResident(id, out var person)) _people.Add(new Resident(in person));
            _ids.Clear();
            foreach (long id in _state.Keys)
                if (!_residents.ContainsResident(id)) _ids.Add(id);
            foreach (long id in _ids) _state.Remove(id);
            if (_sites.Count > 0) _people.Sort(HomeThenId);
            AssignPlaces(days);
            UpdateTotals();
            _seedLegacyCredentials = false;
        }

        // Replay the opening population on the finished demo layout without advancing the city clock.
        internal void ReplayDemoHistory()
        {
            foreach (var state in _state.Values)
                if (state.Credential != EducationCredentialV2.None || state.StudyDays != 0 || state.WorkDays != 0)
                    throw new InvalidOperationException("Demo history requires a population without earned progress.");

            var buildings = new List<EntityId>();
            _buildings.CopyIds(buildings);
            buildings.Sort();
            Refresh(buildings, populationBatch: true);
            _state.Clear();
            var births = new long[_people.Count];
            int year = _residents.DaysPerYear;
            long firstDay = _day;
            for (int i = 0; i < _people.Count; i++)
            {
                var person = _people[i];
                _residents.TryGetResident(person.Id, out var resident);
                births[i] = resident.BirthDay;
                firstDay = Math.Min(firstDay, resident.BirthDay + 3L * year);
                person.School = person.Workplace = default;
                person.AssignmentChanged = true;
                _people[i] = person;
            }

            // Day zero is a real day here. Only the first placement has no preceding day to credit.
            for (long day = firstDay; day <= _day; day++)
            {
                for (int i = 0; i < _people.Count; i++)
                {
                    var person = _people[i];
                    person.Age = ResidentRegistryV2.AgeAt(births[i], day, year);
                    _people[i] = person;
                }
                AssignPlaces(day == firstDay ? 0 : 1);
            }
            UpdateTotals();
        }

        private void AssignPlaces(int days)
        {
            _enrolled.Clear();
            _staffed.Clear();
            _occupiedJobs.Clear();
            _nextJob.Clear();
            Array.Clear(_enrolledByTier, 0, _enrolledByTier.Length);

            for (int i = 0; i < _people.Count; i++)
            {
                var person = _people[i];
                RetainSchool(ref person, days);
                _people[i] = person;
            }
            FillSchools();
            for (int i = 0; i < _people.Count; i++)
            {
                var person = _people[i];
                RetainJob(ref person, days);
                _people[i] = person;
            }
            FillJobs();
        }

        private static int CompareHomeThenId(Resident left, Resident right)
        {
            int order = left.Home.CompareTo(right.Home);
            return order == 0 ? left.Id.CompareTo(right.Id) : order;
        }

        private bool RefreshSites(IReadOnlyList<EntityId> buildings)
        {
            bool changed = _roadVersion != _buildings.Roads.Version;
            _roadVersion = _buildings.Roads.Version;
            _nextSites.Clear();
            for (int i = 0; i < buildings.Count; i++)
            {
                var id = buildings[i];
                ref var building = ref _buildings.GetSimulationRef(id);
                if (building.Level == 0 || building.NetworkId == 0 || !building.Access.IsValid || !building.Powered ||
                    building.Abandoned || building.ParentBuildingId.IsValid || _buildings.IsRuined(in building)) continue;
                int seats = 0;
                float radius = 0;
                bool school = SchoolCatalog.TryGet(building.Model, out var spec);
                if (school)
                {
                    seats = ServiceCoverageV2.Capacity(_buildings, in building, CoverageV2.Education);
                    radius = ServiceCoverageV2.EffectiveRadius(_buildings, in building, out _);
                }
                var facts = UtilitiesV2.Facts(building);
                int jobs = building.Watered && building.Sewered && !building.DirtyWater ? _capacity(in building, in facts) : 0;
                if (jobs == 0 && seats == 0) continue;
                var site = new Site(in building, seats, radius, spec.Tier, jobs,
                    jobs > 0 ? CitizenAssignmentRulesV2.Industry(in facts) : JobIndustryV2.None);
                changed |= !_sites.TryGetValue(id, out var prior) || !site.Matches(in prior);
                _nextSites.Add(id, site);
            }
            if (!changed && _sites.Count == _nextSites.Count) return false;
            (_sites, _nextSites) = (_nextSites, _sites);
            _index.Clear();
            Array.Clear(_seatsByTier, 0, _seatsByTier.Length);
            JobCapacityTotal = 0;
            _radius = CitizenAssignmentRulesV2.WorkRadius;
            foreach (var pair in _sites)
            {
                var site = pair.Value;
                var gate = ServiceRoadDistanceV2.Gate(in site.Access);
                _index.Insert(pair.Key, Bounds2D.FromCenterExtents(gate, default));
                _seatsByTier[(int)site.Tier] += site.Seats;
                JobCapacityTotal += site.Jobs;
                _radius = Math.Max(_radius, site.SchoolRadius);
            }
            return true;
        }

        private bool TryHome(EntityId id, out BuildingEntity home) =>
            _buildings.TryGet(id, out home) && home.Type == CellType.Residential && home.NetworkId != 0 && home.Access.IsValid &&
            !home.Abandoned && !_buildings.IsRuined(in home);

        private float Distance(in BuildingEntity home, in Site site) => home.NetworkId == site.Network
            ? _routes.GateDistance(_buildings.Roads, in home.Access, in site.Access, _radius) : float.PositiveInfinity;

        private float RetainedDistance(in BuildingEntity home, EntityId destination, in Site site)
        {
            if (home.NetworkId != site.Network) return float.PositiveInfinity;
            var key = (home.Id, destination);
            if (_retainedRoutes.TryGetValue(key, out var route) && route.Gate.Equals(home.Access))
                return route.Distance;
            float distance = Distance(in home, in site);
            _retainedRoutes[key] = (home.Access, distance);
            return distance;
        }

        private void RetainSchool(ref Resident person, int days)
        {
            if (!_state.TryGetValue(person.Id, out var state))
            {
                state.ResidentId = person.Id;
                if (_seedLegacyCredentials && _buildings.TryGet(person.Home, out var legacyHome))
                    state.Credential = LegacyCredential(person.Age, legacyHome.EducationLevel);
            }
            if (person.School.IsValid) state.StudyDays = Math.Min(_residents.DaysPerYear, state.StudyDays + days);
            var tier = CitizenAssignmentRulesV2.SchoolTier(person.Age);
            byte code = tier.HasValue ? (byte)((int)tier.Value + 1) : (byte)0;
            // Old saves put 12â€“14 year olds in high school. Transfer their attendance, not a diploma.
            if (tier == EducationTierV2.MiddleSchool && state.StudyTier == (byte)EducationCredentialV2.HighSchool)
                state.StudyTier = code;
            if (state.StudyTier != code)
            {
                if (state.StudyTier != 0 && state.StudyDays >= _residents.DaysPerYear &&
                    CitizenAssignmentRulesV2.Grade((EducationCredentialV2)state.StudyTier) > CitizenAssignmentRulesV2.Grade(state.Credential))
                    state.Credential = CitizenAssignmentRulesV2.Credential((EducationTierV2)(state.StudyTier - 1));
                state.StudyTier = code;
                state.StudyDays = 0;
            }
            _state[person.Id] = state;
            if (!person.School.IsValid) return;
            if (tier.HasValue && _sites.TryGetValue(person.School, out var site) && site.Tier == tier &&
                Enrollment(person.School) < site.Seats && TryHome(person.Home, out var home) &&
                RetainedDistance(in home, person.School, in site) <= site.SchoolRadius)
                ReserveSeat(person.School, site.Tier);
            else
            {
                person.School = default;
                person.AssignmentChanged = true;
            }
        }

        private static EducationCredentialV2 LegacyCredential(int age, int level) =>
            level >= 3 && age >= 25 ? EducationCredentialV2.University : level >= 2 && age >= 18 ? EducationCredentialV2.HighSchool :
            level >= 1 && age >= 12 ? EducationCredentialV2.Primary : EducationCredentialV2.None;

        private void ReserveSeat(EntityId id, EducationTierV2 tier)
        {
            _enrolled[id] = Enrollment(id) + 1;
            _enrolledByTier[(int)tier]++;
        }

        private void FindNearby(EntityId homeId, bool schools)
        {
            _nearby.Clear();
            if (!TryHome(homeId, out var home)) return;
            _hits.Clear();
            _index.QueryRadius(ServiceRoadDistanceV2.Gate(in home.Access), _radius, _hits);
            foreach (var id in _hits)
            {
                var site = _sites[id];
                if (schools ? site.Seats <= Enrollment(id) : site.Jobs <= StaffedJobs(id)) continue;
                float distance = Distance(in home, in site);
                if (distance <= (schools ? site.SchoolRadius : CitizenAssignmentRulesV2.WorkRadius)) _nearby.Add((distance, id));
            }
            _nearby.Sort();
        }

        private void FillSchools()
        {
            EntityId lastHome = default;
            int unavailable = 0;
            for (int i = 0; i < _people.Count; i++)
            {
                var person = _people[i];
                var state = _state[person.Id];
                if (!person.Home.IsValid || state.StudyTier == 0 || person.School.IsValid) continue;
                int tier = state.StudyTier - 1;
                if (_enrolledByTier[tier] >= _seatsByTier[tier]) continue;
                if (person.Home != lastHome)
                {
                    FindNearby(lastHome = person.Home, schools: true);
                    unavailable = 0;
                }
                if ((unavailable & (1 << tier)) != 0) continue;
                EntityId school = FindSeat(tier);
                if (!school.IsValid)
                {
                    unavailable |= 1 << tier;
                    continue;
                }
                person.School = school;
                person.AssignmentChanged = true;
                _people[i] = person;
            }
        }

        private EntityId FindSeat(int tier)
        {
            foreach (var (_, id) in _nearby)
            {
                var site = _sites[id];
                if ((int)site.Tier != tier || Enrollment(id) >= site.Seats) continue;
                ReserveSeat(id, site.Tier);
                return id;
            }
            return default;
        }

        private void RetainJob(ref Resident person, int days)
        {
            if (!person.Workplace.IsValid) return;
            var state = _state[person.Id];
            state.WorkDays = Math.Min(_residents.DaysPerYear, state.WorkDays + days);
            if (CanWork(person.Age) && state.PartTime == IsStudent(in person, in state) &&
                _sites.TryGetValue(person.Workplace, out var site) && state.JobSlot >= 0 &&
                state.JobGrade <= Skill(in state) &&
                state.JobSlot < CitizenAssignmentRulesV2.Slots(site.Jobs, site.Industry, state.JobGrade, state.PartTime) &&
                TryHome(person.Home, out var home) && RetainedDistance(in home, person.Workplace, in site) <= CitizenAssignmentRulesV2.WorkRadius &&
                _occupiedJobs.Add((person.Workplace, state.JobGrade, state.PartTime, state.JobSlot)))
                _staffed[person.Workplace] = StaffedJobs(person.Workplace) + 1;
            else
            {
                person.Workplace = default;
                person.AssignmentChanged = true;
                (state.JobGrade, state.JobSlot, state.PartTime) = (default, 0, false);
            }
            _state[person.Id] = state;
        }

        private bool TryReserveJob(EntityId workplace, in Site site, JobSkillV2 grade, bool partTime, out int slot)
        {
            var key = (workplace, grade, partTime);
            _nextJob.TryGetValue(key, out slot);
            int limit = CitizenAssignmentRulesV2.Slots(site.Jobs, site.Industry, grade, partTime);
            while (slot < limit && !_occupiedJobs.Add((workplace, grade, partTime, slot))) slot++;
            _nextJob[key] = slot < limit ? slot + 1 : slot;
            return slot < limit;
        }

        private void FillJobs()
        {
            if (JobCapacityTotal == 0) return;
            EntityId lastHome = default;
            int unavailable = 0;
            for (int i = 0; i < _people.Count; i++)
            {
                var person = _people[i];
                if (!person.Home.IsValid || !CanWork(person.Age) || person.Workplace.IsValid) continue;
                var state = _state[person.Id];
                bool partTime = IsStudent(in person, in state);
                if (person.Home != lastHome)
                {
                    FindNearby(lastHome = person.Home, schools: false);
                    unavailable = 0;
                }
                for (int grade = partTime ? 0 : (int)Skill(in state); grade >= 0; grade--)
                {
                    int flag = partTime ? 8 : 1 << grade;
                    if ((unavailable & flag) != 0) continue;
                    if (!FindJob((JobSkillV2)grade, partTime, out var workplace, out int slot))
                    {
                        unavailable |= flag;
                        continue;
                    }
                    state.JobGrade = (JobSkillV2)grade;
                    state.JobSlot = slot;
                    state.PartTime = partTime;
                    _state[person.Id] = state;
                    _staffed[workplace] = StaffedJobs(workplace) + 1;
                    person.Workplace = workplace;
                    person.AssignmentChanged = true;
                    _people[i] = person;
                    break;
                }
            }
        }

        private bool FindJob(JobSkillV2 grade, bool partTime, out EntityId workplace, out int slot)
        {
            foreach (var (_, id) in _nearby)
            {
                var site = _sites[id];
                if (site.Jobs <= StaffedJobs(id) || !TryReserveJob(id, in site, grade, partTime, out slot)) continue;
                workplace = id;
                return true;
            }
            workplace = default;
            slot = 0;
            return false;
        }

        private static bool CanWork(int age) => age >= 18 && age < CitizenAssignmentRulesV2.RetirementAge;

        private static bool IsStudent(in Resident person, in SavedResidentAssignmentV2 state) =>
            person.School.IsValid && state.StudyTier == (byte)EducationCredentialV2.University;

        private JobSkillV2 Skill(in SavedResidentAssignmentV2 state) => CitizenAssignmentRulesV2.Skill(state.Credential,
            state.WorkDays >= _residents.DaysPerYear ? JobSkillV2.Skilled : JobSkillV2.Entry);

        private void UpdateTotals()
        {
            LaborForce = Employed = EducatedResidents = UniversityGraduates = 0;
            _income.Clear();
            _householdPressure.Clear();
            _homePressure.Clear();
            foreach (var person in _people)
            {
                if (person.AssignmentChanged) _residents.TrySetAssignments(person.Id, person.School, person.Workplace);
                var state = _state[person.Id];
                bool working = person.Workplace.IsValid;
                int wage = 0;
                if (working)
                {
                    Employed++;
                    var site = _sites[person.Workplace];
                    var shift = CitizenAssignmentRulesV2.Shift(site.Industry, state.PartTime, state.JobSlot);
                    wage = CitizenAssignmentRulesV2.DailyWage((JobWageBandV2)state.JobGrade, shift, state.PartTime);
                }
                EducationTierV2? enrollment = IsStudent(in person, in state) ? EducationTierV2.University : (EducationTierV2?)null;
                if (CitizenAssignmentRulesV2.InLaborForce(person.Age, enrollment, working)) LaborForce++;
                if (state.Credential >= EducationCredentialV2.Primary) EducatedResidents++;
                if (state.Credential == EducationCredentialV2.University) UniversityGraduates++;
                _income.TryGetValue(person.HouseholdId, out int sum);
                _income[person.HouseholdId] = sum + wage;
            }
            foreach (var (id, income) in _income)
            {
                if (!_residents.TryGetHousehold(id, out var household)) continue;
                if (household.Income != income) _residents.TrySetHouseholdIncome(id, income);
                int pressure = 100;
                if (TryHome(household.Home, out var home))
                {
                    int cost = 12 + 6 * household.MemberCount + Math.Clamp((int)_landValue(home.Footprint.Center), 0, 100) / 4;
                    pressure = Math.Clamp((cost - income) * 100 / cost, 0, 100);
                    _homePressure.TryGetValue(household.Home, out var previous);
                    _homePressure[household.Home] = (previous.Sum + pressure, previous.Households + 1);
                }
                _householdPressure[id] = pressure;
            }
        }

        internal SavedResidentAssignmentV2[] Capture()
        {
            _residents.CopyResidentIds(_ids);
            var saved = new List<SavedResidentAssignmentV2>();
            foreach (long id in _ids)
                if (_state.TryGetValue(id, out var state) && (state.Credential != EducationCredentialV2.None ||
                    state.StudyDays != 0 || state.WorkDays != 0 || state.JobGrade != JobSkillV2.Entry || state.JobSlot != 0 || state.PartTime))
                    saved.Add(state);
            return saved.ToArray();
        }

        internal void Restore(SavedResidentAssignmentV2[] saved)
        {
            _state.Clear();
            _day = _residents.Day;
            _seedLegacyCredentials = saved == null;
            foreach (var state in saved ?? Array.Empty<SavedResidentAssignmentV2>())
            {
                if (state.ResidentId <= 0 || state.Credential > EducationCredentialV2.MiddleSchool ||
                    state.StudyTier > ServiceCoverageV2.EducationTierCount || state.JobGrade > JobSkillV2.Professional ||
                    (uint)state.StudyDays > _residents.DaysPerYear || (uint)state.WorkDays > _residents.DaysPerYear ||
                    state.JobSlot < 0 || !_residents.ContainsResident(state.ResidentId) || !_state.TryAdd(state.ResidentId, state))
                    throw new ArgumentException("Invalid resident assignment.");
            }
        }
    }
}
