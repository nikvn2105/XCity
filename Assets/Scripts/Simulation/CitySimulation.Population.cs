using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum HousingIssue : byte { None, Road, Power, Water, Sewage, Jobs, Happiness, Count }

    [Serializable]
    internal struct HousingState
    {
        public int index;
        public int residents;
        public int stress;
        public int services;
    }

    [Serializable]
    internal struct MigrationCounts
    {
        public int arrived, displaced, road, power, water, sewage, jobs, happiness;

        internal int Departed => road + power + water + sewage + jobs + happiness;
        internal bool Empty => arrived == 0 && displaced == 0 && Departed == 0;
        internal bool IsValid => arrived >= 0 && displaced >= 0 && road >= 0 && power >= 0 && water >= 0 &&
            sewage >= 0 && jobs >= 0 && happiness >= 0 &&
            (long)arrived + displaced + road + power + water + sewage + jobs + happiness <= int.MaxValue;

        internal int ByCause(HousingIssue issue) => issue switch
        {
            HousingIssue.Road => road, HousingIssue.Power => power, HousingIssue.Water => water,
            HousingIssue.Sewage => sewage, HousingIssue.Jobs => jobs, HousingIssue.Happiness => happiness, _ => 0
        };

        internal void AddDeparture(HousingIssue issue, int amount)
        {
            switch (issue)
            {
                case HousingIssue.Road: road += amount; break;
                case HousingIssue.Power: power += amount; break;
                case HousingIssue.Water: water += amount; break;
                case HousingIssue.Sewage: sewage += amount; break;
                case HousingIssue.Jobs: jobs += amount; break;
                case HousingIssue.Happiness: happiness += amount; break;
            }
        }

        internal void Add(MigrationCounts counts)
        {
            arrived += counts.arrived;
            displaced += counts.displaced;
            road += counts.road;
            power += counts.power;
            water += counts.water;
            sewage += counts.sewage;
            jobs += counts.jobs;
            happiness += counts.happiness;
        }
    }

    [Serializable]
    internal struct SavedHousingMigration
    {
        public int district;
        public MigrationCounts counts;
    }

    internal struct DistrictHousing
    {
        internal int Residents, Capacity, ReadyVacancies;
        internal int Vacancies => Capacity - Residents;
    }

    public sealed partial class CitySimulation
    {
        internal const int PopulationSchemaVersion = RailSecondConsistSchemaVersion + 1;
        internal const int HousingInterval = 20;
        private const int HousingStressRounds = 3;
        private const int StarterHousingAllowance = 48;
        private const int DepartureHappiness = 10;
        private const byte WaterService = 1, SewageService = 2;

        private readonly SortedSet<int> _homes = new SortedSet<int>();
        private readonly List<(int Index, int Priority, int Vacancies, bool Ready)> _housingCandidates =
            new List<(int, int, int, bool)>();
        private readonly DistrictHousing[] _housingByDistrict = new DistrictHousing[MaxDistricts + 1];
        private readonly MigrationCounts[] _migrationToday = new MigrationCounts[MaxDistricts + 1];
        private readonly int[,] _blockedVacancies = new int[MaxDistricts + 1, (int)HousingIssue.Count];
        private readonly int[,] _housingExamples = new int[MaxDistricts + 1, (int)HousingIssue.Count];
        private int[] _housingJobs = Array.Empty<int>();
        private long _housingReportTick = -1;
        private int _housingReportDistrictVersion = -1, _housingReportRoadVersion = -1;
        private int _readyHousingVacancies, _readyHousingForDemand;
        private List<(int District, int Residents)> _housingDisplacements;
        private byte _housingUtilities, _operatingHousingUtilities;

        // The absent value is a full home, so old snapshots keep their original population.
        internal static int OccupiedResidents(CityCell cell) => cell.Type != CellType.Residential ? 0 :
            cell.ResidentCountPlusOne == 0 ? BuildingCatalog.Residents(cell) : cell.ResidentCountPlusOne - 1;

        internal static int HousingCapacity(CityCell cell) =>
            cell.Type == CellType.Residential ? BuildingCatalog.Residents(cell) : 0;

        internal (int Residents, int Capacity) HousingAt(int x, int z)
        {
            if (!IsInBounds(x, z)) return default;
            int home = BuildingAnchorIndex(x, z);
            CityCell cell = _cells[home / GridSize, home % GridSize];
            return (OccupiedResidents(cell), HousingCapacity(cell));
        }

        private static void SetResidentCount(ref CityCell cell, int count) =>
            cell.ResidentCountPlusOne = count == HousingCapacity(cell) ? (ushort)0 : (ushort)(count + 1);

        private void TrackHousing(int index, CityCell previous, CityCell current)
        {
            if (current.Type == CellType.Residential) _homes.Add(index);
            else if (previous.Type == CellType.Residential) _homes.Remove(index);
            _housingReportTick = -1;
        }

        private void RecordDisplacement(int x, int z, CityCell cell)
        {
            int residents = OccupiedResidents(cell);
            if (residents == 0) return;
            Population -= residents;
            int district = DistrictAt(x, z);
            _migrationToday[district].displaced += residents;
            (_housingDisplacements ??= new List<(int, int)>()).Add((district, residents));
        }

        private List<(int District, int Residents)> TakeHousingDisplacements()
        {
            var records = _housingDisplacements;
            _housingDisplacements = null;
            return records;
        }

        private void UndoHousingDisplacements(UndoStep step)
        {
            if (step.HousingDisplaced == null || step.HousingDay != GameClock.DayAt(TickCount)) return;
            foreach (var (district, residents) in step.HousingDisplaced)
                _migrationToday[district].displaced -= residents;
        }

        internal MigrationCounts HousingMigrationToday(int district) => _migrationToday[district];

        private void RemoveHousingDistrict(int id)
        {
            _migrationToday[0].Add(_migrationToday[id]);
            _migrationToday[id] = default;
            foreach (UndoStep step in _undoSteps)
            {
                if (step.HousingDisplaced == null) continue;
                for (int i = 0; i < step.HousingDisplaced.Count; i++)
                    if (step.HousingDisplaced[i].District == id)
                        step.HousingDisplaced[i] = (0, step.HousingDisplaced[i].Residents);
            }
        }

        private int HousingRoad(int index, CityCell cell) => cell.HasBuildingLot && _cellComponent[index] > 0
            ? BuildingAccessRoad(index / GridSize, index % GridSize, _cellComponent[index])
            : BuildingAccessRoad(index / GridSize, index % GridSize);

        private void CollectHousingJobs()
        {
            RefreshPower();
            _operatingHousingUtilities = 0;
            foreach (int source in _utilitySources)
            {
                if (!_powered[source]) continue;
                UtilityKind kind = UtilityCatalog.Kind(_cells[source / GridSize, source % GridSize]);
                if (kind == UtilityKind.Water) _operatingHousingUtilities |= WaterService;
                if (kind == UtilityKind.Sewage) _operatingHousingUtilities |= SewageService;
            }
            ClearCapacity(ref _housingJobs, _componentRoadCapacity.Count);
            foreach (int index in _orderedConsumers)
            {
                int x = index / GridSize, z = index % GridSize;
                CityCell cell = _cells[x, z];
                if (cell.Type == CellType.Residential || _cellComponent[index] == 0) continue;
                _housingJobs[_cellComponent[index]] += OperatingJobs(x, z, cell);
            }
        }

        private HousingIssue HousingConditions(int index, CityCell cell, int population, bool departure = false)
        {
            int road = HousingRoad(index, cell);
            if (road < 0) return HousingIssue.Road;
            if (!_powered[index]) return HousingIssue.Power;
            int expectedUtilities = _housingUtilities | _operatingHousingUtilities;
            if (_dirtyWater[index] || (!_watered[index] &&
                ((departure ? cell.HousingServicesSeen : expectedUtilities) & WaterService) != 0)) return HousingIssue.Water;
            if (!_sewered[index] && ((departure ? cell.HousingServicesSeen : expectedUtilities) & SewageService) != 0)
                return HousingIssue.Sewage;
            if (population > StarterHousingAllowance && _housingJobs[_roadComponent[road]] == 0)
                return HousingIssue.Jobs;
            return HousingIssue.None;
        }

        private int HousingHappiness(int index, CityCell cell)
        {
            // Households can tolerate a service they have never had better than a sustained outage.
            int grace = (_watered[index] || (cell.HousingServicesSeen & WaterService) != 0 ? 0 : MissingUtilityPenalty) +
                (_sewered[index] || (cell.HousingServicesSeen & SewageService) != 0 ? 0 : MissingUtilityPenalty);
            return GetHappiness(index / GridSize, index % GridSize) + grace;
        }

        private void AdvanceHousing()
        {
            if (_homes.Count == 0)
            {
                _readyHousingForDemand = 0;
                return;
            }
            if ((TickCount + 1) % HousingInterval != 0) return;
            CollectHousingJobs();
            _housingUtilities |= _operatingHousingUtilities;
            RefreshGarbage();
            _garbageTickSnapshot = true;
            try { ApplyHousingRound(); }
            finally { _garbageTickSnapshot = false; }
        }

        private void ApplyHousingRound()
        {
            _housingCandidates.Clear();
            int startingPopulation = Population;
            bool changed = false;
            foreach (int index in _homes)
            {
                int x = index / GridSize, z = index % GridSize;
                ref CityCell cell = ref _cells[x, z];
                int capacity = HousingCapacity(cell);
                if (capacity == 0) continue;
                int residents = OccupiedResidents(cell);
                if (_watered[index] && !_dirtyWater[index]) cell.HousingServicesSeen |= WaterService;
                if (_sewered[index]) cell.HousingServicesSeen |= SewageService;
                HousingIssue issue = HousingConditions(index, cell, startingPopulation);
                HousingIssue departure = HousingConditions(index, cell, startingPopulation, departure: true);
                bool basicServiceGrace = (issue is HousingIssue.Water or HousingIssue.Sewage) && departure == HousingIssue.None;
                if (residents > 0 && departure == HousingIssue.None && HousingHappiness(index, cell) < DepartureHappiness)
                    departure = HousingIssue.Happiness;
                if (residents > 0 && departure != HousingIssue.None)
                {
                    int rounds = cell.HousingStress / 4 == (int)departure ? (cell.HousingStress % 4) + 1 : 1;
                    cell.HousingStress = (byte)((int)departure * 4 + Math.Min(rounds, HousingStressRounds));
                    if (rounds >= HousingStressRounds)
                    {
                        int departing = Math.Max(1, residents / 12);
                        ChangeResidents(index, ref cell, residents - departing);
                        _migrationToday[DistrictAt(x, z)].AddDeparture(departure, departing);
                        if (residents == departing) cell.HousingStress = 0;
                        changed = true;
                    }
                    continue;
                }
                cell.HousingStress = 0;
                if (residents == capacity || (issue != HousingIssue.None && !basicServiceGrace)) continue;
                int road = HousingRoad(index, cell);
                int access = Math.Min(1000, _housingJobs[_roadComponent[road]]);
                int priority = access * 2 + HousingHappiness(index, cell) + (residents > 0 ? 25 : 0);
                _housingCandidates.Add((index, priority, capacity - residents, issue == HousingIssue.None));
            }

            int demand = Math.Max(_residentialMarketDemand, Math.Min(80, (Jobs * 5 - startingPopulation) * 2));
            if (startingPopulation < StarterHousingAllowance) demand = Math.Max(25, demand);
            int budget = demand <= 0 ? 0 : Math.Max(1, (120 + startingPopulation / 5) * demand / 100);
            if (Jobs == 0) budget = Math.Min(budget, Math.Max(0, StarterHousingAllowance - startingPopulation));
            if (budget > 0 && _housingCandidates.Count > 0)
            {
                _housingCandidates.Sort(static (a, b) =>
                {
                    int order = b.Ready.CompareTo(a.Ready);
                    if (order == 0) order = b.Priority.CompareTo(a.Priority);
                    return order != 0 ? order : a.Index.CompareTo(b.Index);
                });
                foreach (var (index, _, vacancies, ready) in _housingCandidates)
                {
                    int x = index / GridSize, z = index % GridSize;
                    ref CityCell cell = ref _cells[x, z];
                    int residents = OccupiedResidents(cell);
                    int perHome = Math.Clamp(HousingCapacity(cell) * 3 / 4, 3, 24);
                    if (!ready) perHome = Math.Max(1, perHome * 2 / 3);
                    int arrivals = Math.Min(budget, Math.Min(vacancies, perHome));
                    ChangeResidents(index, ref cell, residents + arrivals);
                    _migrationToday[DistrictAt(x, z)].arrived += arrivals;
                    QueueMoveIn(index);
                    changed = true;
                    budget -= arrivals;
                    if (budget == 0) break;
                }
            }

            CountHousing();
            _readyHousingForDemand = _readyHousingVacancies;
            if (!changed) return;
            _peopleDirty = _coverageDirty = _powerDirty = true;
            InvalidateTraffic();
        }

        private void ChangeResidents(int index, ref CityCell cell, int residents)
        {
            Population += residents - OccupiedResidents(cell);
            SetResidentCount(ref cell, residents);
            TrackGarbageDemand(index, cell);
        }

        private void CountHousing()
        {
            _housingReportTick = TickCount;
            _housingReportDistrictVersion = DistrictVersion;
            _housingReportRoadVersion = Roads.Version;
            Array.Clear(_housingByDistrict, 0, _housingByDistrict.Length);
            Array.Clear(_blockedVacancies, 0, _blockedVacancies.Length);
            Array.Clear(_housingExamples, 0, _housingExamples.Length);
            _readyHousingVacancies = 0;
            foreach (int index in _homes)
            {
                int x = index / GridSize, z = index % GridSize;
                CityCell cell = _cells[x, z];
                int capacity = HousingCapacity(cell);
                if (capacity == 0) continue;
                int residents = OccupiedResidents(cell);
                int district = DistrictAt(x, z);
                ref DistrictHousing totals = ref _housingByDistrict[district];
                totals.Residents += residents;
                totals.Capacity += capacity;
                int vacancies = capacity - residents;
                if (vacancies == 0 && cell.HousingStress == 0) continue;
                HousingIssue issue = HousingConditions(index, cell, Population);
                if (issue == HousingIssue.None && residents > 0 && HousingHappiness(index, cell) < DepartureHappiness)
                    issue = HousingIssue.Happiness;
                if (issue == HousingIssue.None)
                {
                    totals.ReadyVacancies += vacancies;
                    _readyHousingVacancies += vacancies;
                    continue;
                }
                _blockedVacancies[district, (int)issue] += vacancies;
                if (_housingExamples[district, (int)issue] == 0)
                    _housingExamples[district, (int)issue] = index + 1;
            }
        }

        private void RefreshHousingReport()
        {
            if (_housingReportTick >= 0 && _housingReportTick / HousingInterval == TickCount / HousingInterval &&
                _housingReportDistrictVersion == DistrictVersion &&
                _housingReportRoadVersion == Roads.Version && !_powerDirty) return;
            CollectHousingJobs();
            CountHousing();
        }

        internal DistrictHousing HousingInDistrict(int district)
        {
            RefreshHousingReport();
            return _housingByDistrict[district];
        }

        internal (int Vacancies, int Example) HousingBlocker(int district, HousingIssue issue)
        {
            RefreshHousingReport();
            return (_blockedVacancies[district, (int)issue], _housingExamples[district, (int)issue] - 1);
        }

        internal HousingIssue HousingIssueAt(int x, int z)
        {
            if (!IsInBounds(x, z)) return HousingIssue.None;
            int index = BuildingAnchorIndex(x, z);
            CityCell cell = _cells[index / GridSize, index % GridSize];
            if (HousingCapacity(cell) == 0) return HousingIssue.None;
            RefreshHousingReport();
            HousingIssue issue = HousingConditions(index, cell, Population);
            return issue == HousingIssue.None && OccupiedResidents(cell) > 0 && HousingHappiness(index, cell) < DepartureHappiness
                ? HousingIssue.Happiness : issue;
        }

        private void WriteHousing(CitySnapshot snapshot)
        {
            List<HousingState> homes = null;
            foreach (int index in _homes)
            {
                CityCell cell = _cells[index / GridSize, index % GridSize];
                if (cell.ResidentCountPlusOne != 0 || cell.HousingStress != 0 || cell.HousingServicesSeen != 0)
                    (homes ??= new List<HousingState>()).Add(new HousingState
                        { index = index, residents = OccupiedResidents(cell), stress = cell.HousingStress, services = cell.HousingServicesSeen });
            }
            snapshot.housing = homes?.ToArray();
            snapshot.housingReadyForDemand = _readyHousingForDemand;
            snapshot.housingUtilities = _housingUtilities;
            List<SavedHousingMigration> migration = null;
            for (int id = 0; id <= MaxDistricts; id++)
                if (!_migrationToday[id].Empty)
                    (migration ??= new List<SavedHousingMigration>()).Add(new SavedHousingMigration
                        { district = id, counts = _migrationToday[id] });
            snapshot.housingMigration = migration?.ToArray();
        }

        private bool RestoreHousing(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < PopulationSchemaVersion) return true;
            if (snapshot.housingReadyForDemand < 0 || snapshot.housingReadyForDemand > GridSize * GridSize * 60 ||
                (snapshot.housingUtilities & ~(WaterService | SewageService)) != 0) return false;
            _readyHousingForDemand = snapshot.housingReadyForDemand;
            _housingUtilities = snapshot.housingUtilities;
            int previous = -1;
            if (snapshot.housing != null)
            {
                foreach (HousingState saved in snapshot.housing)
                {
                    if (saved.index <= previous || saved.index >= GridSize * GridSize || saved.residents < 0 ||
                        saved.services < 0 || saved.services > (WaterService | SewageService) ||
                        saved.stress < 0 || (saved.stress != 0 && (saved.residents == 0 || saved.stress < 5 ||
                        saved.stress / 4 >= (int)HousingIssue.Count || saved.stress % 4 == 0))) return false;
                    previous = saved.index;
                    ref CityCell cell = ref _cells[saved.index / GridSize, saved.index % GridSize];
                    int capacity = HousingCapacity(cell);
                    if (capacity == 0)
                    {
                        // Terrain migrations may have dropped a house that was valid in the save.
                        int source = Array.BinarySearch(snapshot.cellIndices, saved.index);
                        if (cell.Type == CellType.Empty && source >= 0 && HousingCapacity(snapshot.cells[source]) >= saved.residents &&
                            HousingCapacity(snapshot.cells[source]) > 0) continue;
                        return false;
                    }
                    if (saved.residents > capacity) return false;
                    ChangeResidents(saved.index, ref cell, saved.residents);
                    cell.HousingStress = (byte)saved.stress;
                    cell.HousingServicesSeen = (byte)saved.services;
                }
            }
            previous = -1;
            long totalToday = 0;
            if (snapshot.housingMigration != null)
                foreach (SavedHousingMigration saved in snapshot.housingMigration)
                {
                    if (saved.district <= previous || saved.district > MaxDistricts || !saved.counts.IsValid ||
                        saved.district != 0 && GetDistrict(saved.district).id == 0) return false;
                    totalToday += (long)saved.counts.arrived + saved.counts.Departed + saved.counts.displaced;
                    if (totalToday > int.MaxValue) return false;
                    previous = saved.district;
                    _migrationToday[saved.district] = saved.counts;
                }
            return true;
        }
    }
}
