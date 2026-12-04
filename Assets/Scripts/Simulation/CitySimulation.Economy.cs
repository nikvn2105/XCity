using System;
using System.Collections.Generic;

namespace XCity
{
    [Flags]
    public enum ServiceCoverage : byte
    {
        None = 0,
        Education = 1,
        Health = 2,
        Police = 4,
        Fire = 8
    }

    internal static class ServiceCatalog
    {
        internal const float HelipadDeckHeight = 0.17f;

        internal static int CivicTier(BuildingModel model) => model switch
        {
            BuildingModel.PolicePost or BuildingModel.Clinic or BuildingModel.FireStationSmall => 1,
            BuildingModel.PoliceStation or BuildingModel.Hospital or BuildingModel.FireStation => 2,
            BuildingModel.ProvincialPolice or BuildingModel.ProvincialHospital or BuildingModel.ProvincialFireStation => 3,
            _ => 0
        };

        internal static bool HasHelipad(BuildingModel model) => CivicTier(model) >= 2;

        public static (ServiceCoverage Coverage, int Radius) Get(BuildingModel model) => model switch
        {
            BuildingModel.Preschool => (ServiceCoverage.Education, 6),
            BuildingModel.PrimarySchool => (ServiceCoverage.Education, 10),
            BuildingModel.HighSchool => (ServiceCoverage.Education, 14),
            BuildingModel.University => (ServiceCoverage.Education, 20),
            BuildingModel.HistoryMuseum => (ServiceCoverage.Education, 8),
            BuildingModel.PoliceStation => (ServiceCoverage.Police, 14),
            BuildingModel.Hospital => (ServiceCoverage.Health, 18),
            BuildingModel.FireStation => (ServiceCoverage.Fire, 14),
            // Small starter versions: open from the start, cheaper, with a shorter reach.
            BuildingModel.PolicePost => (ServiceCoverage.Police, 8),
            BuildingModel.Clinic => (ServiceCoverage.Health, 10),
            BuildingModel.FireStationSmall => (ServiceCoverage.Fire, 8),
            BuildingModel.ProvincialPolice => (ServiceCoverage.Police, 24),
            BuildingModel.ProvincialHospital => (ServiceCoverage.Health, 28),
            BuildingModel.ProvincialFireStation => (ServiceCoverage.Fire, 24),
            _ => (ServiceCoverage.None, 0)
        };

        public static int Jobs(CityCell cell) => Jobs(cell.Facts);

        internal static int Jobs(BuildingFacts cell)
        {
            if (cell.Level == 0) return 0;
            int jobs = cell.Model switch
            {
                BuildingModel.Market or BuildingModel.NightMarket => 6,
                BuildingModel.HighStreet => 10,
                BuildingModel.Office => 12,
                BuildingModel.ShoppingMall => 24,
                BuildingModel.OfficeTower => 30,
                BuildingModel.Workshop => 10,
                BuildingModel.Warehouse => 12,
                BuildingModel.Factory => 20,
                _ when ParkCatalog.IsPark(cell.Model) || GarbageCatalog.IsFacility(cell.Model) => 0,
                BuildingModel.BusStop or BuildingModel.MetroStation or BuildingModel.BusDepot or BuildingModel.ParkingLot or BuildingModel.RailStation => 0,
                _ => cell.Type switch
                {
                    CellType.Commercial => 8,
                    CellType.Industrial => 12,
                    CellType.School or CellType.CivicService => 10,
                    _ => 0
                }
            };
            return cell.IsZoneLot ? BuildingRules.WithZoneLotBonus(jobs * cell.LotWidth * cell.LotDepth) : jobs;
        }

        public static int Count(ServiceCoverage coverage)
        {
            int count = 0;
            for (int bits = (int)coverage; bits != 0; bits &= bits - 1) count++;
            return count;
        }
    }

    // Demand, jobs and service coverage are all derived from the cells, so saves need no extra data.
    public sealed partial class CitySimulation
    {
        internal int FindFireHelipad(int targetX, int targetZ)
        {
            RefreshPower();
            int closest = -1, bestDistance = int.MaxValue;
            foreach (int index in _serviceCells)
            {
                int x = index / GridSize, z = index % GridSize;
                BuildingModel model = _cells[x, z].Model;
                if (!_powered[index] || !ServiceCatalog.HasHelipad(model) ||
                    ServiceCatalog.Get(model).Coverage != ServiceCoverage.Fire) continue;
                BuildingLot lot = GetBuildingLot(x, z);
                int dx = 2 * (lot.MinX - targetX) + lot.Width - 1;
                int dz = 2 * (lot.MinZ - targetZ) + lot.Depth - 1;
                int distance = dx * dx + dz * dz;
                if (distance >= bestDistance) continue;
                closest = index;
                bestDistance = distance;
            }
            return closest;
        }

        internal const int BaseHappiness = HousingRules.BaseHappiness;
        internal const int HappinessPerService = HousingRules.HappinessPerService;
        internal const int MissingUtilityPenalty = HousingRules.MissingUtilityPenalty;
        internal const int CongestionPenalty = 10;
        internal const int StudentPercent = HousingRules.StudentPercent;
        internal const int CommutersPerRoad = 10;
        private readonly int[] _cellComponent = new int[GridSize * GridSize];
        private readonly SortedSet<int> _serviceCells = new SortedSet<int>();
        private readonly List<int> _coverageServiceOrder = new List<int>();
        private bool _coverageServiceOrderDirty = true;
        private readonly List<int> _componentRoadCapacity = new List<int>();
        private readonly Dictionary<int, int> _schoolStudents = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _schoolLotDistances = new Dictionary<int, int>();
        private readonly List<(int Distance, int Index)> _schoolCandidates = new List<(int, int)>();
        public const int LoanAmount = 20000;
        public const int LoanRepaid = 24000;
        public const int LoanRepayment = 250;
        public const int MaxLoanBalance = 3 * LoanRepaid;
        private readonly ServiceCoverage[] _coverage = new ServiceCoverage[GridSize * GridSize];
        private bool _coverageDirty = true;
        private bool _coverageChangedByGrowth;

        /// <summary>Demand for new homes, shops and industry, from -100 (oversupplied) to +100.</summary>
        public int ResidentialDemand { get; private set; }
        private int _residentialMarketDemand;
        public int CommercialDemand { get; private set; }
        public int IndustrialDemand { get; private set; }
        public int Jobs { get; private set; }
        /// <summary>Share of jobs that can be filled, 0-100. Understaffed businesses pay less tax.</summary>
        public int EmploymentPercent { get; private set; } = 100;
        public int AverageHappiness { get; private set; }
        /// <summary>What the city still owes; repaid automatically each tick.</summary>
        public int LoanBalance { get; private set; }
        public bool CanTakeLoan => !IsBankrupt && LoanBalance + LoanRepaid <= MaxLoanBalance;

        /// <summary>Ticks in a row the treasury has ended below zero; reaching BankruptcyTicks ends the city.</summary>
        public const int BankruptcyTicks = 40;
        public int TicksInDebt { get; private set; }
        public bool IsBankrupt => TicksInDebt >= BankruptcyTicks;

        public bool TryTakeLoan()
        {
            if (!CanTakeLoan) return false;
            Money += LoanAmount;
            RecordBudgetBorrowing(LoanAmount);
            LoanBalance += LoanRepaid;
            return true;
        }

        public bool HasWater(int x, int z)
        {
            RefreshPower();
            return IsInBounds(x, z) && _watered[BuildingAnchorIndex(x, z)];
        }

        public bool HasSewage(int x, int z)
        {
            RefreshPower();
            return IsInBounds(x, z) && _sewered[BuildingAnchorIndex(x, z)];
        }

        public ServiceCoverage GetCoverage(int x, int z)
        {
            RefreshCoverage();
            return IsInBounds(x, z) ? ZoneLotCoverage(x, z) : ServiceCoverage.None;
        }

        public int GetHappiness(int x, int z)
        {
            ServiceCoverage coverage = GetCoverage(x, z);
            return Math.Min(100, CalculateHappiness(coverage, HasWater(x, z), HasSewage(x, z), GetTrafficLoad(x, z))
                + ParkBonusAt(x, z) + PedestrianBonusAt(x, z, RoadCatalog.PedestrianHappinessBonus, IsInBounds(x, z) ? _cells[x, z].Type : CellType.Empty) - GarbageHappinessPenalty(x, z)
                - (HasDirtyWater(x, z) ? DirtyWaterPenalty : 0) - AgeNeedsPenalty(x, z, coverage));
        }

        private int PedestrianBonusAt(int x, int z, int bonus, CellType type)
        {
            if (!Roads.HasPedestrianRoads || type is not (CellType.Residential or CellType.Commercial)) return 0;
            return (IsPedestrian(x - 1, z) || IsPedestrian(x + 1, z) ||
                IsPedestrian(x, z - 1) || IsPedestrian(x, z + 1)) ? bonus : 0;

            bool IsPedestrian(int nx, int nz) => IsInBounds(nx, nz) && _cells[nx, nz].RoadType == RoadType.Pedestrian;
        }

        private int GarbageHappinessPenalty(int x, int z) =>
            IsInBounds(x, z) && _cells[x, z].Type == CellType.Residential && NeedsGarbageCollection(x, z) ? 10 : 0;

        private int CalculateHappiness(ServiceCoverage coverage, bool water, bool sewage, int traffic) =>
            TaxHappinessShift + BaseHappiness + HappinessPerService * ServiceCatalog.Count(coverage) -
            (water ? 0 : MissingUtilityPenalty) - (sewage ? 0 : MissingUtilityPenalty) -
            (traffic > JammedRoadLoad ? CongestionPenalty : 0);

        /// <summary>Students enrolled at the school on this cell (0 for other cells).</summary>
        public int GetSchoolStudents(int x, int z)
        {
            RefreshCoverage();
            return IsInBounds(x, z) && _schoolStudents.TryGetValue(CellIndex(x, z), out int students) ? students : 0;
        }

        internal int RoadCapacityAt(int x, int z)
        {
            if (!IsInBounds(x, z)) return 0;
            RefreshPower();
            return _componentRoadCapacity[_roadComponent[CellIndex(x, z)]];
        }

        // A home needs water, sewage and one service type in reach to reach level 2, and two services for level 3.
        private bool CanUpgradeResidence(int x, int z, int level) =>
            ResidenceUpgradeBlocker(x, z, level) == GrowthBlocker.None;

        private GrowthBlocker ResidenceUpgradeBlocker(int x, int z, int level)
        {
            if (ResidentialDemand <= 0) return GrowthBlocker.Demand;
            if (NeedsGarbageCollection(x, z)) return GrowthBlocker.Garbage;
            if (!HasWater(x, z)) return GrowthBlocker.Water;
            if (!HasSewage(x, z)) return GrowthBlocker.Sewage;
            return ServiceCatalog.Count(GetCoverage(x, z)) < level ? GrowthBlocker.Services : GrowthBlocker.None;
        }

        private float DevelopmentChance(CityCell cell, int localBonus)
        {
            if (IsOffice(cell.Model) && _officeWorkerSurplus == 0) return 0f;
            int demand = localBonus + cell.Type switch
            {
                CellType.Residential => ResidentialDemand,
                CellType.Commercial => IsOffice(cell.Model) ? OfficeDemand : CommercialDemand,
                _ => IndustrialDemand
            };
            return demand <= 0 ? 0f : 0.05f + 0.30f * demand / 100f;
        }

        private int OperatingJobs(int x, int z, CityCell cell) =>
            IsFarm(cell.Model) ? FarmJobs(x, z) :
            cell.Type != CellType.Residential && cell.Type != CellType.Road && cell.Type != CellType.PowerPlant &&
            GetZoneStatus(x, z) == ZoneStatus.Developed ? ServiceCatalog.Jobs(cell) : 0;

        private void RecalculateEconomy()
        {
            RefreshCoverage();
            RefreshTraffic();
            RefreshQualifiedJobs();
            int jobs = 0;
            var business = new GrowthBusiness();
            long happiness = 0;
            foreach (int index in _orderedConsumers)
            {
                int x = index / GridSize;
                int z = index % GridSize;
                CityCell cell = _cells[x, z];
                int cellJobs = OperatingJobs(x, z, cell);
                jobs += cellJobs;
                CountGrowthBusiness(ref business, x, z, cell, cellJobs);
                if (cell.Type == CellType.Residential)
                {
                    int local = GetHappiness(x, z);
                    happiness += (long)local * OccupiedResidents(cell);
                }
            }
            UpdateDemand(jobs, business, happiness);
        }

        private void UpdateDemand(int jobs, GrowthBusiness business, long happinessByResident, bool sample = false)
        {
            Jobs = jobs;
            UpdateEmploymentPercent();
            AverageHappiness = Population == 0 ? 0 : (int)(happinessByResident / Population);
            RefreshGrowthDemand(jobs, business, sample);
        }

        private const int FirstFireAttempt = (int)(300f / GameClock.TickSeconds);
        private const int FireAttemptInterval = (int)(360f / GameClock.TickSeconds);

        internal int ScheduledFireSite { get; private set; } = -1;
        internal bool ScheduledFireCovered { get; private set; }

        private void ScheduleFire()
        {
            ScheduledFireSite = -1;
            ScheduledFireCovered = false;
            if (TickCount < FirstFireAttempt || (TickCount - FirstFireAttempt) % FireAttemptInterval != 0) return;

            var random = new Random(unchecked(Map.Seed * 397 ^ TickCount.GetHashCode() ^ 9001));
            int candidate = -1, weightSum = 0;
            foreach (int index in _occupied)
            {
                int x = index / GridSize, z = index % GridSize;
                CityCell cell = _cells[x, z];
                if (cell.Height <= 0f || cell.Type == CellType.Road ||
                    ServiceCatalog.Get(cell.Model).Coverage == ServiceCoverage.Fire ||
                    BuildingAccessRoad(x, z) < 0) continue;

                int weight = cell.Type is CellType.Industrial or CellType.PowerPlant ? 2 : 1;
                weightSum += weight;
                if (random.Next(weightSum) < weight) candidate = index;
            }
            if (weightSum < 14) return;
            bool covered = (_coverage[candidate] & ServiceCoverage.Fire) != 0;
            if (covered && random.NextDouble() < 0.9) return;
            ScheduledFireSite = candidate;
            ScheduledFireCovered = covered;
        }

        private void RefreshCoverage()
        {
            RefreshPower();
            if (!_coverageDirty) return;
            _coverageDirty = false;
            _coverageChangedByGrowth = false;
            Array.Clear(_coverage, 0, _coverage.Length);
            _peopleDirty = true;
            Array.Clear(_homeSchool, 0, _homeSchool.Length);
            _schoolStudents.Clear();
            if (_coverageServiceOrderDirty)
            {
                _coverageServiceOrder.Clear();
                _coverageServiceOrder.AddRange(_serviceCells);
                _coverageServiceOrderDirty = false;
            }
            foreach (int index in _coverageServiceOrder)
            {
                var (coverage, radius) = CoverageSource(index);
                if (coverage != ServiceCoverage.None && !IsSchoolSeatsSource(index, coverage))
                    ApplyService(index, coverage, radius, school: false, qualifyingOnly: false);
            }
            // First give homes a chance at the school that can advance their current level.
            // The second pass spends the remaining seats on nearby children who still need a school.
            for (int pass = 0; pass < 2; pass++)
                foreach (int index in _coverageServiceOrder)
                {
                    var (coverage, radius) = CoverageSource(index);
                    if (IsSchoolSeatsSource(index, coverage))
                        ApplyService(index, coverage, radius, school: true, qualifyingOnly: pass == 0);
                }
        }

        private bool IsSchoolSeatsSource(int index, ServiceCoverage coverage) =>
            coverage == ServiceCoverage.Education && !ParkCatalog.IsPark(_cells[index / GridSize, index % GridSize].Model);

        private (ServiceCoverage Coverage, int Radius) CoverageSource(int index)
        {
            CityCell cell = _cells[index / GridSize, index % GridSize];
            if (cell.Level == 0 || (!_powered[index] && !ParkCatalog.IsPark(cell.Model))) return default;
            var (coverage, radius) = ServiceCatalog.Get(cell.Model);
            return (coverage, FundedRadius(cell.Model, radius));
        }

        private void ApplyService(int index, ServiceCoverage coverage, int radius, bool school, bool qualifyingOnly)
        {
            int x = index / GridSize, z = index % GridSize;
            BuildingModel model = _cells[x, z].Model;
            byte schoolLevel = SchoolEducation(model);
            if (qualifyingOnly && schoolLevel == 0) return;
            _schoolCandidates.Clear();
            _schoolLotDistances.Clear();
            for (int cx = Math.Max(0, x - radius); cx <= Math.Min(GridSize - 1, x + radius); cx++)
            for (int cz = Math.Max(0, z - radius); cz <= Math.Min(GridSize - 1, z + radius); cz++)
            {
                int dx = cx - x, dz = cz - z;
                int distance = dx * dx + dz * dz;
                if (distance > radius * radius) continue;
                int cell = CellIndex(cx, cz);
                if (!school)
                {
                    _coverage[cell] |= coverage;
                    continue;
                }

                int home = BuildingAnchorIndex(cx, cz);
                CityCell house = _cells[home / GridSize, home % GridSize];
                if (house.Type != CellType.Residential)
                    _coverage[cell] |= coverage;
                else if (_homeSchool[home] == 0 && (!qualifyingOnly || schoolLevel == _homeEducation[home] + 1))
                {
                    if (!house.HasBuildingLot) _schoolCandidates.Add((distance, home));
                    else if (!_schoolLotDistances.TryGetValue(home, out int nearest) || distance < nearest)
                        _schoolLotDistances[home] = distance;
                }
            }
            if (!school) return;

            foreach (var pair in _schoolLotDistances) _schoolCandidates.Add((pair.Value, pair.Key));
            _schoolCandidates.Sort();
            int seats = SchoolSeats(_cells[x, z]);
            _schoolStudents.TryGetValue(index, out int enrolled);
            foreach (var (_, cell) in _schoolCandidates)
            {
                int students = AgesAt(cell, _cells[cell / GridSize, cell % GridSize]).Children;
                if (enrolled + students > seats) continue;
                enrolled += students;
                _coverage[cell] |= coverage;
                if (students != 0) _homeSchool[cell] = (byte)(schoolLevel + 1);
            }
            _schoolStudents[index] = enrolled;
        }

    }
}
