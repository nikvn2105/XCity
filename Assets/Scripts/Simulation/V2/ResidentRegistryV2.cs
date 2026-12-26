using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum ResidentAgeGroup : byte
    {
        Age0To2, Age3To5, Age6To11, Age12To17, Age18To24, Age25To44, Age45To64, Age65Plus, Age12To14, Age15To17
    }

    public enum ResidentGender : byte { Female, Male, NonBinary }
    public enum ResidentHealth : byte { Healthy, MildIllness, SevereIllness }
    public enum ResidentStatus : byte { Housed, Displaced }

    public readonly struct ResidentViewV2
    {
        public long Id { get; }
        public long HouseholdId { get; }
        public long CaregiverId { get; }
        public string Surname { get; }
        public string GivenName { get; }
        public string Name => Surname + " " + GivenName;
        public ResidentGender Gender { get; }
        public uint AppearanceKey { get; }
        public long BirthDay { get; }
        public int Age { get; }
        public ResidentAgeGroup AgeGroup { get; }
        public EntityId Home { get; }
        public ResidentHealth Health { get; }
        public byte Happiness { get; }
        public ResidentStatus Status => Home.IsValid ? ResidentStatus.Housed : ResidentStatus.Displaced;
        public EntityId School { get; }
        public EntityId Workplace { get; }

        internal ResidentViewV2(in SavedResidentV2 resident, EntityId home, long caregiver, byte happiness,
            uint seed, long day, int daysPerYear)
        {
            Id = resident.Id;
            HouseholdId = resident.HouseholdId;
            CaregiverId = caregiver;
            Surname = ResidentRegistryV2.Surname(seed, resident.SurnameKey);
            GivenName = ResidentRegistryV2.GivenName(seed, Id);
            uint gender = ResidentRegistryV2.Key(seed, Id, 3) % 100u;
            Gender = gender == 0 ? ResidentGender.NonBinary : (ResidentGender)(gender % 2);
            AppearanceKey = ResidentRegistryV2.Key(seed, Id, 4);
            BirthDay = resident.BirthDay;
            Age = ResidentRegistryV2.AgeAt(BirthDay, day, daysPerYear);
            AgeGroup = ResidentRegistryV2.GroupAtAge(Age);
            Home = home;
            Health = resident.Health;
            Happiness = happiness;
            School = resident.School.Value;
            Workplace = resident.Workplace.Value;
        }
    }

    public readonly struct HouseholdViewV2
    {
        public long Id { get; }
        public EntityId Home { get; }
        public int MemberCount { get; }
        public int Income { get; }

        internal HouseholdViewV2(long id, EntityId home, int count, int income) =>
            (Id, Home, MemberCount, Income) = (id, home, count, income);
    }

    [Serializable]
    public struct SavedResidentV2
    {
        public long Id, HouseholdId, SurnameKey, BirthDay;
        public ResidentAgeGroup TrackedAgeGroup;
        public ResidentHealth Health;
        public SavedId School, Workplace;
    }

    [Serializable]
    public struct SavedHouseholdV2
    {
        public long Id;
        public SavedId Home;
        public int Income;
    }

    [Serializable]
    public sealed class SavedPopulationV2
    {
        public uint Seed;
        public int DaysPerYear;
        public long NextResidentId;
        public SavedResidentV2[] Residents;
        public SavedHouseholdV2[] Households;
    }

    public sealed class ResidentRegistryV2
    {
        public const int DefaultDaysPerYear = 30;
        private static readonly int[] GroupEnds = { 3, 6, 12, 18, 25, 45, 65, int.MaxValue, 15, 18 };
        private static readonly string[] Surnames =
            { "Nguyễn", "Trần", "Lê", "Phạm", "Hoàng", "Phan", "Vũ", "Đặng", "Bùi", "Đỗ", "Hồ", "Ngô", "Dương", "Lý" };
        private static readonly string[] GivenNames =
            { "An", "Anh", "Bình", "Châu", "Duy", "Giang", "Hà", "Hiếu", "Hoa", "Khánh", "Lan", "Linh", "Mai", "Minh",
                "Nam", "Ngân", "Ngọc", "Nhân", "Phúc", "Phương", "Quân", "Tâm", "Thảo", "Thanh", "Thiện", "Trang", "Tú", "Vy" };

        private sealed class Household
        {
            internal EntityId Home;
            internal int Income;
            internal readonly List<long> Members = new List<long>(4);
        }

        private sealed class HomePopulation
        {
            internal readonly List<long> Members = new List<long>();
            internal readonly int[] Ages = new int[GroupEnds.Length];
            internal int Mild, Severe;
            internal byte Happiness;
        }

        private readonly Dictionary<long, SavedResidentV2> _people = new Dictionary<long, SavedResidentV2>();
        private readonly Dictionary<long, Household> _households = new Dictionary<long, Household>();
        private readonly Dictionary<EntityId, HomePopulation> _homes = new Dictionary<EntityId, HomePopulation>();
        private readonly SortedSet<(long Day, long Id)> _ageEvents = new SortedSet<(long Day, long Id)>();
        private readonly SortedSet<(int Size, long Id)> _displaced = new SortedSet<(int Size, long Id)>();
        private readonly int[] _housedAges = new int[GroupEnds.Length];
        private long _nextId = 1;

        public uint Seed { get; }
        public long Day { get; private set; } = 1;
        public int DaysPerYear { get; }
        public int Count => _people.Count;
        public int HousedCount { get; private set; }
        public int HouseholdCount => _households.Count;
        public int HousedInAgeGroup(ResidentAgeGroup group) => _housedAges[(int)group];
        internal int HousedChildren => _housedAges[0] + _housedAges[1] + _housedAges[2] + _housedAges[8] + _housedAges[9];
        internal int HousedSeniors => _housedAges[7];

        internal ResidentRegistryV2(uint seed, int daysPerYear = DefaultDaysPerYear)
        {
            if (daysPerYear < 1 || daysPerYear > 366) throw new ArgumentOutOfRangeException(nameof(daysPerYear));
            Seed = seed;
            DaysPerYear = daysPerYear;
        }

        public bool TryGetResident(long id, out ResidentViewV2 resident)
        {
            if (!_people.TryGetValue(id, out var data))
            {
                resident = default;
                return false;
            }
            var household = _households[data.HouseholdId];
            _homes.TryGetValue(household.Home, out var home);
            long caregiver = AgeAt(data.BirthDay, Day, DaysPerYear) < 18 ? FindAdult(household, home) : 0;
            resident = new ResidentViewV2(in data, household.Home, caregiver, home?.Happiness ?? 0, Seed, Day, DaysPerYear);
            return true;
        }

        public bool TryGetHousehold(long id, out HouseholdViewV2 household)
        {
            if (_households.TryGetValue(id, out var data))
            {
                household = new HouseholdViewV2(id, data.Home, data.Members.Count, data.Income);
                return true;
            }
            household = default;
            return false;
        }

        internal bool ContainsResident(long id) => _people.ContainsKey(id);

        // Assignments don't need names, appearance, happiness or caregiver lookups.
        internal void CopyAssignmentResidents(List<CitizenAssignmentsV2.Resident> destination)
        {
            destination.Clear();
            foreach (var person in _people.Values)
                destination.Add(new CitizenAssignmentsV2.Resident
                {
                    Id = person.Id,
                    HouseholdId = person.HouseholdId,
                    Home = _households[person.HouseholdId].Home,
                    Age = AgeAt(person.BirthDay, Day, DaysPerYear),
                    School = person.School.Value,
                    Workplace = person.Workplace.Value
                });
        }

        public void CopyResidentIds(List<long> destination)
        {
            destination.Clear();
            destination.AddRange(_people.Keys);
            destination.Sort();
        }

        public void CopyResidentsAtHome(EntityId home, List<long> destination)
        {
            destination.Clear();
            if (_homes.TryGetValue(home, out var data)) destination.AddRange(data.Members);
        }

        public void CopyHouseholdMembers(long household, List<long> destination)
        {
            destination.Clear();
            if (_households.TryGetValue(household, out var data)) destination.AddRange(data.Members);
        }

        public bool TrySetAssignments(long residentId, EntityId school, EntityId workplace)
        {
            if (!_people.TryGetValue(residentId, out var resident)) return false;
            resident.School = new SavedId(school.IsValid ? school : default);
            resident.Workplace = new SavedId(workplace.IsValid ? workplace : default);
            try { _ = resident.School.Value; _ = resident.Workplace.Value; }
            catch (ArgumentException) { return false; }
            _people[resident.Id] = resident;
            return true;
        }

        public bool TrySetHouseholdIncome(long householdId, int dailyIncome)
        {
            if (dailyIncome < 0 || !_households.TryGetValue(householdId, out var household)) return false;
            household.Income = dailyIncome;
            return true;
        }

        private long FindAdult(Household household, HomePopulation home)
        {
            foreach (long id in household.Members)
                if (AgeAt(_people[id].BirthDay, Day, DaysPerYear) >= 18) return id;
            if (home == null) return 0;
            foreach (long id in home.Members)
                if (AgeAt(_people[id].BirthDay, Day, DaysPerYear) >= 18) return id;
            return 0;
        }

        public static int AgeAt(long birthDay, long day, int daysPerYear = DefaultDaysPerYear)
        {
            if (daysPerYear <= 0) throw new ArgumentOutOfRangeException(nameof(daysPerYear));
            if (day <= birthDay) return 0;
            ulong elapsed = unchecked((ulong)day - (ulong)birthDay);
            return (int)Math.Min(int.MaxValue, elapsed / (uint)daysPerYear);
        }

        public static ResidentAgeGroup GroupAtAge(int age)
        {
            int group = 0;
            if (age >= 12 && age < 18) return age < 15 ? ResidentAgeGroup.Age12To14 : ResidentAgeGroup.Age15To17;
            while (group < (int)ResidentAgeGroup.Age65Plus && age >= GroupEnds[group]) group++;
            return (ResidentAgeGroup)group;
        }

        internal static string Surname(uint seed, long key) => Surnames[Key(seed, key, 1) % Surnames.Length];
        internal static string GivenName(uint seed, long key) => GivenNames[Key(seed, key, 2) % GivenNames.Length];

        internal static uint Key(uint seed, long id, uint stream)
        {
            unchecked
            {
                ulong value = (ulong)id + ((ulong)seed << 32) + stream * 0x9E3779B97F4A7C15UL;
                value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
                value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
                return (uint)(value ^ (value >> 31));
            }
        }

        private static int Children(HomePopulation home) => home.Ages[0] + home.Ages[1] + home.Ages[2] + home.Ages[8] + home.Ages[9];

        internal int AtHome(EntityId id) => _homes.TryGetValue(id, out var home) ? home.Members.Count : 0;

        internal SchoolDemandV2 SchoolDemand(EntityId id) =>
            _homes.TryGetValue(id, out var home) ? new SchoolDemandV2(home.Ages) : default;

        internal AgeGroups AgesAtHome(EntityId id)
        {
            if (!_homes.TryGetValue(id, out var home)) return default;
            int children = Children(home), seniors = home.Ages[7];
            return new AgeGroups(children, home.Members.Count - children - seniors, seniors);
        }

        internal void StepAges(long day, int budget, HashSet<EntityId> changedHomes = null)
        {
            Day = day;
            while (budget-- > 0 && _ageEvents.Count > 0)
            {
                var next = _ageEvents.Min;
                if (next.Day > day) break;
                _ageEvents.Remove(next);
                var resident = _people[next.Id];
                var group = GroupAtAge(AgeAt(resident.BirthDay, day, DaysPerYear));
                var address = _households[resident.HouseholdId].Home;
                if (_homes.TryGetValue(address, out var home))
                {
                    home.Ages[(int)resident.TrackedAgeGroup]--;
                    home.Ages[(int)group]++;
                    _housedAges[(int)resident.TrackedAgeGroup]--;
                    _housedAges[(int)group]++;
                    changedHomes?.Add(address);
                }
                resident.TrackedAgeGroup = group;
                _people[resident.Id] = resident;
                Schedule(in resident);
            }
        }

        private (long Day, long Id) NextAgeEvent(in SavedResidentV2 resident) =>
            (resident.BirthDay + (long)GroupEnds[(int)resident.TrackedAgeGroup] * DaysPerYear, resident.Id);

        private void Schedule(in SavedResidentV2 resident)
        {
            if (resident.TrackedAgeGroup != ResidentAgeGroup.Age65Plus) _ageEvents.Add(NextAgeEvent(in resident));
        }

        internal void AddResidents(EntityId home, AgeGroups ages)
        {
            int workers = ages.Workers, seniors = ages.Seniors, children = ages.Children;
            while (workers + seniors + children > 0)
            {
                long householdId = _nextId;
                _households.Add(householdId, new Household { Home = home });
                if (workers > 0) { AddAgedResident(householdId, 18, 65); workers--; }
                else if (seniors > 0) { AddAgedResident(householdId, 65, 83); seniors--; }
                int dependants = Math.Min(children, 1 + (int)(Key(Seed, householdId, 6) % 2));
                for (int i = 0; i < dependants; i++) AddAgedResident(householdId, 0, 18);
                children -= dependants;
                if (workers > 0 && Key(Seed, householdId, 7) % 4 != 0)
                {
                    AddAgedResident(householdId, 18, 65);
                    workers--;
                }
            }
        }

        private void AddAgedResident(long household, int firstAge, int endAge)
        {
            uint ageInDays = Key(Seed, _nextId, 5) % (uint)((endAge - firstAge) * DaysPerYear);
            AddResident(household, household, Day - firstAge * DaysPerYear - ageInDays);
        }

        private void AddResident(long household, long surname, long birthDay)
        {
            var resident = new SavedResidentV2
            {
                Id = _nextId++, HouseholdId = household, SurnameKey = surname, BirthDay = birthDay,
                TrackedAgeGroup = GroupAtAge(AgeAt(birthDay, Day, DaysPerYear))
            };
            Insert(in resident);
        }

        private void Insert(in SavedResidentV2 resident)
        {
            _people.Add(resident.Id, resident);
            var household = _households[resident.HouseholdId];
            household.Members.Add(resident.Id);
            if (household.Home.IsValid) EnterHome(household.Home, in resident);
            Schedule(in resident);
        }

        private void EnterHome(EntityId id, in SavedResidentV2 resident)
        {
            if (!_homes.TryGetValue(id, out var home)) _homes.Add(id, home = new HomePopulation());
            if (home.Members.Count == 0 || home.Members[home.Members.Count - 1] < resident.Id)
                home.Members.Add(resident.Id);
            else home.Members.Insert(~home.Members.BinarySearch(resident.Id), resident.Id);
            home.Ages[(int)resident.TrackedAgeGroup]++;
            _housedAges[(int)resident.TrackedAgeGroup]++;
            if (resident.Health == ResidentHealth.MildIllness) home.Mild++;
            if (resident.Health == ResidentHealth.SevereIllness) home.Severe++;
            HousedCount++;
        }

        private void LeaveHome(HomePopulation home, int index, in SavedResidentV2 resident)
        {
            home.Members.RemoveAt(index);
            home.Ages[(int)resident.TrackedAgeGroup]--;
            _housedAges[(int)resident.TrackedAgeGroup]--;
            if (resident.Health == ResidentHealth.MildIllness) home.Mild--;
            if (resident.Health == ResidentHealth.SevereIllness) home.Severe--;
            HousedCount--;
        }

        internal int Births(EntityId id, int count, long phase)
        {
            if (!_homes.TryGetValue(id, out var home) || count <= 0 || home.Ages[4] + home.Ages[5] == 0) return 0;
            int originalCount = home.Members.Count;
            int start = (int)(phase % originalCount), born = 0;
            for (int i = 0; i < originalCount && born < count; i++)
            {
                var parent = _people[home.Members[(start + i) % originalCount]];
                int age = AgeAt(parent.BirthDay, Day, DaysPerYear);
                if (age < 18 || age >= 45) continue;
                AddResident(parent.HouseholdId, parent.SurnameKey, Day);
                born++;
            }
            return born;
        }

        internal int RemoveResidents(EntityId id, int count, bool preferSenior = false, bool preferSevere = false)
        {
            if (count <= 0 || !_homes.TryGetValue(id, out var home)) return 0;
            int removed = 0;
            if (preferSenior || preferSevere)
            {
                for (int i = home.Members.Count - 1; i >= 0 && removed < count; i--)
                {
                    var resident = _people[home.Members[i]];
                    if (preferSenior && resident.TrackedAgeGroup != ResidentAgeGroup.Age65Plus ||
                        preferSevere && resident.Health != ResidentHealth.SevereIllness) continue;
                    RemoveResident(home, i, in resident);
                    removed++;
                }
            }
            while (home.Members.Count > 0 && removed < count)
            {
                int index = home.Members.Count - 1;
                var resident = _people[home.Members[index]];
                RemoveResident(home, index, in resident);
                removed++;
            }
            if (home.Members.Count == 0) _homes.Remove(id);
            return removed;
        }

        private void RemoveResident(HomePopulation home, int index, in SavedResidentV2 resident)
        {
            LeaveHome(home, index, in resident);
            if (resident.TrackedAgeGroup != ResidentAgeGroup.Age65Plus) _ageEvents.Remove(NextAgeEvent(in resident));
            _people.Remove(resident.Id);
            var household = _households[resident.HouseholdId];
            household.Members.Remove(resident.Id);
            if (household.Members.Count == 0) _households.Remove(resident.HouseholdId);
        }

        internal void Displace(EntityId id)
        {
            if (!_homes.TryGetValue(id, out var home)) return;
            foreach (long residentId in home.Members)
            {
                var resident = _people[residentId];
                var household = _households[resident.HouseholdId];
                if (household.Home.IsValid)
                {
                    household.Home = default;
                    _displaced.Add((household.Members.Count, resident.HouseholdId));
                }
            }
            for (int i = 0; i < home.Ages.Length; i++) _housedAges[i] -= home.Ages[i];
            HousedCount -= home.Members.Count;
            _homes.Remove(id);
        }

        internal int Rehouse(EntityId id, int vacancies, ref int budget)
        {
            int housed = 0;
            while (vacancies > 0 && budget > 0 && _displaced.Count > 0)
            {
                var match = _displaced.Min;
                if (match.Size > vacancies) break;
                budget--;
                var household = _households[match.Id];
                household.Home = id;
                _displaced.Remove(match);
                foreach (long personId in household.Members)
                {
                    var resident = _people[personId];
                    EnterHome(id, in resident);
                }
                housed += household.Members.Count;
                vacancies -= household.Members.Count;
            }
            return housed;
        }

        internal (ushort Mild, ushort Severe) PatientCounts(EntityId id) => _homes.TryGetValue(id, out var home)
            ? ((ushort)home.Mild, (ushort)home.Severe) : default;

        internal void SetPatients(EntityId id, int mild, int severe)
        {
            if (!_homes.TryGetValue(id, out var home) || home.Mild == mild && home.Severe == severe) return;
            for (int i = home.Members.Count - 1; i >= 0 && (home.Mild > mild || home.Severe > severe); i--)
            {
                var resident = _people[home.Members[i]];
                if (resident.Health == ResidentHealth.MildIllness && home.Mild > mild ||
                    resident.Health == ResidentHealth.SevereIllness && home.Severe > severe)
                    SetHealth(home, ref resident, home.Severe < severe ? ResidentHealth.SevereIllness : ResidentHealth.Healthy);
            }
            for (int i = home.Members.Count - 1; i >= 0 && (home.Mild < mild || home.Severe < severe); i--)
            {
                var resident = _people[home.Members[i]];
                if (resident.Health == ResidentHealth.Healthy)
                    SetHealth(home, ref resident, home.Severe < severe ? ResidentHealth.SevereIllness : ResidentHealth.MildIllness);
            }
        }

        private void SetHealth(HomePopulation home, ref SavedResidentV2 resident, ResidentHealth health)
        {
            if (resident.Health == ResidentHealth.MildIllness) home.Mild--;
            if (resident.Health == ResidentHealth.SevereIllness) home.Severe--;
            resident.Health = health;
            if (health == ResidentHealth.MildIllness) home.Mild++;
            if (health == ResidentHealth.SevereIllness) home.Severe++;
            _people[resident.Id] = resident;
        }

        internal byte HomeHappiness(EntityId id) => _homes.TryGetValue(id, out var home) ? home.Happiness : (byte)0;

        internal void SetHomeHappiness(EntityId id, int happiness)
        {
            if (_homes.TryGetValue(id, out var home)) home.Happiness = (byte)Math.Clamp(happiness, 0, 100);
        }

        internal SavedPopulationV2 Capture()
        {
            var people = new SavedResidentV2[_people.Count];
            _people.Values.CopyTo(people, 0);
            Array.Sort(people, (a, b) => a.Id.CompareTo(b.Id));
            var households = new SavedHouseholdV2[_households.Count];
            int index = 0;
            foreach (var entry in _households)
                households[index++] = new SavedHouseholdV2 { Id = entry.Key, Home = new SavedId(entry.Value.Home), Income = entry.Value.Income };
            Array.Sort(households, (a, b) => a.Id.CompareTo(b.Id));
            return new SavedPopulationV2
            {
                Seed = Seed, DaysPerYear = DaysPerYear, NextResidentId = _nextId,
                Residents = people, Households = households
            };
        }

        internal static ResidentRegistryV2 Restore(SavedPopulationV2 saved, long day, Func<EntityId, bool> isHome)
        {
            if (saved?.Residents == null || saved.Households == null || saved.NextResidentId <= 0 || saved.NextResidentId == long.MaxValue)
                throw new ArgumentException("Invalid saved population.");
            var registry = new ResidentRegistryV2(saved.Seed, saved.DaysPerYear) { Day = day, _nextId = saved.NextResidentId };
            foreach (var household in saved.Households)
            {
                var home = household.Home.Value;
                if (household.Id <= 0 || household.Id >= saved.NextResidentId || household.Income < 0 || home.IsValid && !isHome(home))
                    throw new ArgumentException("Invalid saved household.");
                registry._households.Add(household.Id, new Household { Home = home, Income = household.Income });
            }

            var people = (SavedResidentV2[])saved.Residents.Clone();
            Array.Sort(people, (a, b) => a.Id.CompareTo(b.Id));
            foreach (var savedPerson in people)
            {
                var resident = savedPerson;
                int age = AgeAt(resident.BirthDay, day, saved.DaysPerYear);
                if (resident.TrackedAgeGroup == ResidentAgeGroup.Age12To17 && age >= 12)
                    resident.TrackedAgeGroup = GroupAtAge(age);
                if (resident.Id <= 0 || resident.Id >= saved.NextResidentId || resident.SurnameKey <= 0 || resident.SurnameKey >= saved.NextResidentId ||
                    resident.BirthDay > day || resident.BirthDay < -83L * saved.DaysPerYear ||
                    (uint)resident.TrackedAgeGroup >= GroupEnds.Length ||
                    GroupEnds[(int)resident.TrackedAgeGroup] > GroupEnds[(int)GroupAtAge(age)] ||
                    resident.Health > ResidentHealth.SevereIllness || !registry._households.TryGetValue(resident.HouseholdId, out var household) ||
                    registry.AtHome(household.Home) >= ushort.MaxValue)
                    throw new ArgumentException("Invalid saved resident.");
                _ = resident.School.Value;
                _ = resident.Workplace.Value;
                registry.Insert(in resident);
            }

            foreach (var entry in registry._households)
            {
                if (entry.Value.Members.Count == 0) throw new ArgumentException("Empty saved household.");
                if (!entry.Value.Home.IsValid) registry._displaced.Add((entry.Value.Members.Count, entry.Key));
            }
            return registry;
        }
    }
}
