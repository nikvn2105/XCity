using System;
using System.Collections.Generic;

namespace XCity.V2
{
    internal enum ZoneGrowthReason { Waiting, NoPower, NoWater, NoSewage, NoDemand, NoMoney, Pollution, Count }
    internal enum ResidentialUpgradeIssue { None, NotHome, MaxLevel, Road, Utilities, District, Occupancy, Happiness, Demand, Funds, Pollution }

    [Flags]
    internal enum HomeHappinessPenalty
    {
        None = 0, Education = 1, Healthcare = 2, Taxes = 4, Utilities = 8, LandValue = 16,
        Pollution = 32, Deathcare = 64, Unemployment = 128, Traffic = 256, ServiceFunding = 512, Disaster = 1024, Illness = 2048, Crime = 4096
    }

    public sealed class CityEconomyV2
    {
        private readonly BuildingManagerV2 _buildings;
        private readonly RoadNetworkV2 _roads;
        private readonly ZoneStripSystem _zones;
        private readonly DistrictManagerV2 _districts;
        private readonly List<EntityId> _ids = new List<EntityId>(), _edges = new List<EntityId>(), _slots = new List<EntityId>(), _nodeIds = new List<EntityId>();
        private readonly List<Vec2> _airportCenters = new List<Vec2>(4);
        private readonly HashSet<EntityId> _agedHomes = new HashSet<EntityId>();
        private readonly int[] _taxRates = { 10, 10, 10 };
        private readonly long _constructionAtStart;
        private int _buildingVersion = -1, _districtVersion = -1, _roadVersion = -1, _sortedIdsVersion = -1;
        private uint _randomState;
        private long _roadCapex;

        public CityIncidentsV2 Incidents { get; }
        public ResidentRegistryV2 Residents { get; }
        private ResidentTripsV2 _residentTrips;
        public ResidentStatisticsV2 ResidentStatistics { get; }
        public ResidentTripsV2 ResidentTrips => _residentTrips ??= new ResidentTripsV2(Residents, Assignments, _buildings);
        internal float IndustryEmploymentShare { get; private set; }

        internal int RecordIncidentDeaths(ref BuildingEntity home)
        {
            SyncResidence(ref home);
            int deaths = Residents.RemoveResidents(home.Id, home.SevereIllnessCount, preferSevere: true);
            TodayDeaths += deaths;
            if (deaths > 0) ResidentStatistics.Record(ResidentStatistics.DistrictOf(home.Id), deaths: deaths);
            ProjectResidence(ref home);
            return deaths;
        }

        internal void DisplaceResidents(ref BuildingEntity home)
        {
            if (home.Type != CellType.Residential) return;
            SyncResidence(ref home);
            Residents.Displace(home.Id);
            ProjectResidence(ref home);
        }

        public ScalarFieldsV2 Fields { get; }
        public UtilitiesV2 Utilities { get; }
        public TrafficCalculationV2 Traffic { get; }
        public ServiceCoverageV2 Services { get; } = new ServiceCoverageV2();
        public CityEventSystemV2 Events { get; }
        public ScenarioModeV2 Scenario { get; } = new ScenarioModeV2();
        public CityDisasterSystemV2 Disasters { get; }
        public const byte AbandonmentStressThreshold = 6;
        public const byte AbandonmentTicksRequired = 3;
        private const int HousingMoveInHappiness = 25, HousingStayHappiness = 20;
        private const int SevereUnemploymentPercent = 65, UnemploymentDepartureInterval = 6;
        private const int HousingDepartureDemandThreshold = -12;
        private const int VeryLowHousingDemandThreshold = -24;
        private const int LowDemandDepartureDelayCycles = 3;
        private const int LowDemandDepartureInterval = 4;
        public int AbandonedBuildings { get; private set; }
        internal int Jobs { get; private set; }
        public int UnemploymentPercent => Assignments.UnemploymentPercent;
        private CitizenAssignmentsV2 _assignments;
        public CitizenAssignmentsV2 Assignments =>
            _assignments ??= new CitizenAssignmentsV2(_buildings, Residents, ActiveJobs, Fields.SampleLandValue);
        public long EffectivePowerDemandKw => Utilities.PowerDemandKw;
        public long EffectiveWaterDemandM3h => Utilities.WaterDemandM3h;
        public int EffectiveTrafficFlowPercent => ApplyTrafficConditions(Traffic.TrafficFlowPercent);

        private int ApplyTrafficConditions(float flowPercent)
        {
            float mult = Events.TrafficCapacityMultiplier * Disasters.TrafficCapacityMultiplier;
            return Math.Clamp((int)MathF.Round(flowPercent * mult), 0, 100);
        }

        internal int HomeTrafficHappinessDelta(in BuildingEntity home)
        {
            if (!Traffic.TryGetFrontageFlow(home.Access.EdgeId, out float frontageFlow)) return 0;
            int flow = ApplyTrafficConditions(frontageFlow);
            if (flow < 75) return -Math.Min(10, (75 - flow) / 5);
            return flow >= 90 && (Traffic.TripsPerTick > 0f || Traffic.HasPhysicalFleet) ? 2 : 0;
        }
        private readonly SupplyChainV2 _supplyChain = new SupplyChainV2();
        public SupplyChainReport SupplyChain => _supplyChain.Latest;
        public long CumulativeExportRevenue => _supplyChain.CumulativeExportRevenue;
        public long CumulativeImportCost => _supplyChain.CumulativeImportCost;
        public long TickCount { get; private set; }
        public int Hour => GameClock.ClockHourAt(TickCount);
        private bool FestivalStageLive => AudioAcoustics.IsFestivalStageLive(Hour, Events.ActiveEvent == CityEventKind.Festival);
        public int Money => _buildings.Money;
        public bool Sandbox => _buildings.Sandbox;
        internal int AvailableFunds => _buildings.AvailableFunds;
        public int StartingCash { get; private set; }
        public long CumulativeOperatingResult { get; private set; }
        public long CumulativeCapex => _roadCapex + _buildings.NetConstructionSpending - _constructionAtStart;
        public BudgetReport Budget { get; private set; }
        public int ResidentialDemand { get; private set; }
        public int CommercialDemand { get; private set; }
        public int IndustrialDemand { get; private set; }
        /// <summary>Office growth pressure: university and educated residents versus office jobs. Display and office growth only.</summary>
        public int OfficeDemand { get; private set; }
        public int OfficeJobs { get; private set; }
        public const float AirportCatchmentRadius = 220f;
        public const int AirportLocalCommercialBoostPercent = 25;
        public const int AirportCityTourismBoostPerHubPercent = 10;
        public int ActiveAirports { get; private set; }
        public int AirportPassengers { get; private set; }
        public int AirportTourismBonusPercent { get; private set; }
        public int TouristAttractiveness { get; private set; }
        public int DailyTourists { get; private set; }
        public int ActiveLandmarkCount { get; private set; }
        public int TourismOutsideConnections { get; private set; }
        private bool _hasHighwayGate;

        // Legacy loans: kept for backward compatibility with existing saves and tests.
        public const int LoanAmount = 20000, LoanRepaid = 24000, LoanRepayment = 250, MaxLoanBalance = 3 * LoanRepaid;
        public const int DefaultFunding = 100, MinFunding = 50, MaxFunding = 150, FundingStep = 10;
        private int _legacyLoanBalance;
        private readonly CityLoanV2[] _bankLoans = new CityLoanV2[CityLoanCatalogV2.TierCount];
        private long _dayTrafficFlowSum;
        private int _dayTrafficFlowTicks;
        public DailyHistoryV2 DailyHistory { get; } = new DailyHistoryV2();
        internal int LegacyLoanBalance => _legacyLoanBalance;
        public int BankLoanBalance
        {
            get
            {
                int total = 0;
                for (int i = 0; i < _bankLoans.Length; i++)
                    if (_bankLoans[i].IsActive) total += _bankLoans[i].RemainingBalance;
                return total;
            }
        }
        public int ActiveBankLoanCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _bankLoans.Length; i++)
                    if (_bankLoans[i].IsActive) count++;
                return count;
            }
        }
        public int DailyBankLoanPayment
        {
            get
            {
                int total = 0;
                for (int i = 0; i < _bankLoans.Length; i++)
                    if (_bankLoans[i].IsActive) total += Math.Min(_bankLoans[i].RemainingBalance, _bankLoans[i].DailyPayment);
                return total;
            }
        }
        public int LoanBalance => _legacyLoanBalance + BankLoanBalance;
        public int TicksInDebt { get; private set; }
        public bool IsBankrupt => TicksInDebt >= CityBuildRules.BankruptcyTicks;
        public bool CanTakeLoan => !Sandbox && !IsBankrupt && _legacyLoanBalance + LoanRepaid <= MaxLoanBalance;
        public const int BudgetServiceCount = (int)BudgetService.Transit + 1;
        public bool IsNightBudgetActive { get; private set; }
        private readonly int[] _fundingDay = { DefaultFunding, DefaultFunding, DefaultFunding, DefaultFunding, DefaultFunding, DefaultFunding, DefaultFunding, DefaultFunding };
        private readonly int[] _fundingNight = { DefaultFunding, DefaultFunding, DefaultFunding, DefaultFunding, DefaultFunding, DefaultFunding, DefaultFunding, DefaultFunding };

        public static float FundingEfficiency(int percent)
        {
            int p = Math.Clamp(percent, MinFunding, MaxFunding);
            if (p == DefaultFunding) return 1f;
            if (p < DefaultFunding) return p * 0.01f;
            return 1f + (p - DefaultFunding) * 0.005f;
        }

        public static int FundingEfficiencyPercent(int percent)
        {
            int p = Math.Clamp(percent, MinFunding, MaxFunding);
            if (p == DefaultFunding) return 100;
            if (p < DefaultFunding) return p;
            return 100 + (p - DefaultFunding) / 2;
        }

        public void SetTimeOfDay(float hours) => SetNightMode(DayRhythmV2.IsNightAt(hours));

        public void SetNightMode(bool isNight)
        {
            if (IsNightBudgetActive == isNight) return;
            IsNightBudgetActive = isNight;
            SyncBuildingFunding();
        }

        public bool TryTakeLoan()
        {
            if (!CanTakeLoan) return false;
            _buildings.ApplyOperatingResult(LoanAmount);
            _legacyLoanBalance += LoanRepaid;
            if (Money >= 0) TicksInDebt = 0;
            return true;
        }

        public CityLoanV2 GetBankLoan(LoanTierV2 tier)
        {
            int index = (int)tier;
            return (uint)index < (uint)_bankLoans.Length ? _bankLoans[index] : default;
        }

        public bool CanTakeBankLoan(LoanTierV2 tier)
        {
            int index = (int)tier;
            return !Sandbox && !IsBankrupt && (uint)index < (uint)_bankLoans.Length && !_bankLoans[index].IsActive;
        }

        public bool TryTakeBankLoan(LoanTierV2 tier)
        {
            if (!CanTakeBankLoan(tier)) return false;
            var loan = CityLoanV2.Create(tier);
            _bankLoans[(int)tier] = loan;
            _buildings.ApplyOperatingResult(loan.Principal);
            if (Money >= 0) TicksInDebt = 0;
            return true;
        }

        public bool CanRepayLoanEarly(LoanTierV2 tier)
        {
            int index = (int)tier;
            if (Sandbox || IsBankrupt || (uint)index >= (uint)_bankLoans.Length) return false;
            var loan = _bankLoans[index];
            return loan.IsActive && AvailableFunds >= loan.EarlyPayoffCost;
        }

        public bool TryRepayLoanEarly(LoanTierV2 tier)
        {
            if (!CanRepayLoanEarly(tier)) return false;
            int index = (int)tier;
            int payoff = _bankLoans[index].EarlyPayoffCost;
            _buildings.ApplyOperatingResult(-payoff);
            _bankLoans[index] = default;
            return true;
        }

        internal CityLoanV2[] CaptureBankLoans()
        {
            int active = ActiveBankLoanCount;
            if (active == 0) return Array.Empty<CityLoanV2>();
            var saved = new CityLoanV2[active];
            int write = 0;
            for (int i = 0; i < _bankLoans.Length; i++)
                if (_bankLoans[i].IsActive) saved[write++] = _bankLoans[i];
            return saved;
        }

        internal void RestoreBankLoans(CityLoanV2[] saved)
        {
            Array.Clear(_bankLoans, 0, _bankLoans.Length);
            if (saved == null) return;
            for (int i = 0; i < saved.Length; i++)
            {
                var loan = saved[i].Sanitize();
                if (loan.IsActive) _bankLoans[(int)loan.Tier] = loan;
            }
        }

        public const int DefaultUtilityFeePercent = 100, MaxUtilityFeePercent = 200, UtilityFeeStep = 10;
        public int PowerFeePercent { get; private set; } = DefaultUtilityFeePercent;
        public int WaterFeePercent { get; private set; } = DefaultUtilityFeePercent;

        public void SetPowerFeePercent(int percent) => PowerFeePercent = NormalizeUtilityFee(percent);
        public void SetWaterFeePercent(int percent) => WaterFeePercent = NormalizeUtilityFee(percent);

        private static int NormalizeUtilityFee(int percent) =>
            (Math.Clamp(percent, 0, MaxUtilityFeePercent) + UtilityFeeStep / 2) / UtilityFeeStep * UtilityFeeStep;

        /// <summary>Active period service grant in percent. Upkeep and operational efficiency scale with it.</summary>
        public int GetFunding(BudgetService service) => GetFunding(service, IsNightBudgetActive);

        public int GetFunding(BudgetService service, bool night)
        {
            var table = night ? _fundingNight : _fundingDay;
            int index = (int)service;
            return (uint)index < (uint)table.Length ? table[index] : DefaultFunding;
        }

        public float GetFundingEfficiency(BudgetService service) => FundingEfficiency(GetFunding(service));

        public int GetFundingEfficiencyPercent(BudgetService service) => FundingEfficiencyPercent(GetFunding(service));

        public void SetFunding(BudgetService service, int percent) => SetFunding(service, percent, IsNightBudgetActive);

        public void SetFunding(BudgetService service, int percent, bool night)
        {
            var table = night ? _fundingNight : _fundingDay;
            int index = (int)service;
            if ((uint)index >= (uint)table.Length) return;
            table[index] = Math.Clamp(percent, MinFunding, MaxFunding);
            if (night == IsNightBudgetActive)
                _buildings.SetServiceEfficiencyPercent(service, FundingEfficiencyPercent(table[index]));
        }

        private void SyncBuildingFunding()
        {
            var active = IsNightBudgetActive ? _fundingNight : _fundingDay;
            for (int i = 0; i < active.Length; i++)
                _buildings.SetServiceEfficiencyPercent((BudgetService)i, FundingEfficiencyPercent(active[i]));
        }

        // Default funding is saved as an empty array, so saves that never touched funding stay byte-identical.
        internal int[] CaptureFunding()
        {
            for (int i = 0; i < _fundingDay.Length; i++)
                if (_fundingDay[i] != DefaultFunding) return (int[])_fundingDay.Clone();
            return Array.Empty<int>();
        }

        internal int[] CaptureNightFunding()
        {
            for (int i = 0; i < _fundingNight.Length; i++)
                if (_fundingNight[i] != DefaultFunding) return (int[])_fundingNight.Clone();
            return Array.Empty<int>();
        }

        internal void RestoreManagement(int loanBalance, int[] funding, int[] nightFunding = null)
        {
            _legacyLoanBalance = Math.Clamp(loanBalance, 0, MaxLoanBalance);
            for (int i = 0; i < _fundingDay.Length; i++)
                _fundingDay[i] = funding != null && i < funding.Length ? Math.Clamp(funding[i], MinFunding, MaxFunding) : DefaultFunding;
            for (int i = 0; i < _fundingNight.Length; i++)
                _fundingNight[i] = nightFunding != null && i < nightFunding.Length ? Math.Clamp(nightFunding[i], MinFunding, MaxFunding) : DefaultFunding;
            SyncBuildingFunding();
        }

        private static int FundingSlot(in BuildingEntity b, UtilityKind kind)
        {
            if (kind == UtilityKind.Power) return (int)BudgetService.Power;
            if (kind is UtilityKind.Water or UtilityKind.Sewage) return (int)BudgetService.Water;
            if (kind == UtilityKind.Garbage) return (int)BudgetService.Garbage;
            if (b.Model == BuildingModel.BusDepot || b.Model == BuildingModel.MetroStation ||
                b.Model == BuildingModel.FerryTerminal || BuildingRules.IsRailStation(b.Model) ||
                BuildingRules.IsAirport(b.Model))
                return (int)BudgetService.Transit;
            return ServiceCatalog.Get(b.Model).Coverage switch
            {
                ServiceCoverage.Education => (int)BudgetService.Education,
                ServiceCoverage.Health => (int)BudgetService.Health,
                ServiceCoverage.Deathcare => (int)BudgetService.Health,
                ServiceCoverage.Police => (int)BudgetService.Police,
                ServiceCoverage.Fire => (int)BudgetService.Fire,
                _ => -1
            };
        }
        public CityPolicy GlobalPolicies { get; set; }

        public CityPolicy EffectivePoliciesAt(EntityId districtId) =>
            GlobalPolicies | (CityPolicy)(_districts != null && _districts.HasDistricts ? _districts.PolicyFlagsAt(districtId) : 0u);

        internal uint EffectivePolicyFlagsAt(EntityId districtId) =>
            (uint)GlobalPolicies | (_districts != null && _districts.HasDistricts ? _districts.PolicyFlagsAt(districtId) : 0u);

        internal uint EffectivePolicyFlagsAt(Vec2 pos) =>
            (uint)GlobalPolicies | (_districts != null && _districts.HasDistricts ? (uint)_districts.GetPolicyFlagsAt(pos) : 0u);

        public const int MapTileGridSize = CityMilestoneV2.MapTileGridSize;
        public const int MapTileCount = CityMilestoneV2.TotalMapTiles;
        public const uint FullMapTileMask = (1u << MapTileCount) - 1u;
        public const int StarterTileIndex = 4;

        public uint UnlockedTileMask { get; private set; }

        public int UnlockedTileCount
        {
            get
            {
                uint mask = UnlockedTileMask & FullMapTileMask;
                int count = 0;
                while (mask != 0)
                {
                    count += (int)(mask & 1u);
                    mask >>= 1;
                }
                return count;
            }
        }

        public int MaxUnlockedTiles =>
            Sandbox ? MapTileCount : CityMilestoneV2.GetTier(HighestMilestoneReached).TileUnlockCount;

        public bool IsTileUnlocked(int tileIndex) =>
            (uint)tileIndex < MapTileCount && (UnlockedTileMask & (1u << tileIndex)) != 0;

        public int TileIndexAt(Vec2 pos)
        {
            float span = Math.Max(1f, _buildings.Terrain.WorldSize);
            int tx = Math.Clamp((int)(pos.X / span * MapTileGridSize), 0, MapTileGridSize - 1);
            int tz = Math.Clamp((int)(pos.Z / span * MapTileGridSize), 0, MapTileGridSize - 1);
            return tz * MapTileGridSize + tx;
        }

        public bool IsAdjacentToUnlockedTile(int tileIndex)
        {
            if ((uint)tileIndex >= MapTileCount) return false;
            int col = tileIndex % MapTileGridSize;
            int row = tileIndex / MapTileGridSize;
            if (col > 0 && IsTileUnlocked(tileIndex - 1)) return true;
            if (col + 1 < MapTileGridSize && IsTileUnlocked(tileIndex + 1)) return true;
            if (row > 0 && IsTileUnlocked(tileIndex - MapTileGridSize)) return true;
            if (row + 1 < MapTileGridSize && IsTileUnlocked(tileIndex + MapTileGridSize)) return true;
            return false;
        }

        public int TilePrice(int tileIndex)
        {
            if ((uint)tileIndex >= MapTileCount) return 0;
            int col = tileIndex % MapTileGridSize;
            int row = tileIndex / MapTileGridSize;
            int dist = Math.Abs(col - 1) + Math.Abs(row - 1);
            int purchased = Math.Max(0, UnlockedTileCount - 1);
            return 5_000 + dist * 2_500 + purchased * 3_000;
        }

        public bool CanBuyTile(int tileIndex)
        {
            if ((uint)tileIndex >= MapTileCount || IsTileUnlocked(tileIndex)) return false;
            if (!IsAdjacentToUnlockedTile(tileIndex)) return false;
            if (UnlockedTileCount >= MaxUnlockedTiles) return false;
            return Sandbox || (!IsBankrupt && AvailableFunds >= TilePrice(tileIndex));
        }

        public bool TryBuyTile(int tileIndex)
        {
            if (!CanBuyTile(tileIndex)) return false;
            int price = TilePrice(tileIndex);
            if (!Sandbox && price > 0 && !TrySpend(price)) return false;
            UnlockedTileMask |= 1u << tileIndex;
            return true;
        }

        private uint ComputeStarterTileMask()
        {
            var start = _buildings.Terrain.StartPosition;
            int starter = start.X > 0f || start.Z > 0f ? TileIndexAt(start) : StarterTileIndex;
            return 1u << starter;
        }

        private uint ComputeLegacyUnlockedTileMask()
        {
            uint mask = ComputeStarterTileMask();
            EnsureSortedIds();
            for (int i = 0; i < _ids.Count; i++)
            {
                ref var b = ref _buildings.GetSimulationRef(_ids[i]);
                mask |= 1u << TileIndexAt(b.Footprint.Center);
            }
            _roads.CopyEdgeIds(_edges);
            for (int i = 0; i < _edges.Count; i++)
            {
                if (!_roads.TryGetEdge(_edges[i], out var edge)) continue;
                var mid = edge.Curve.Evaluate(.5f);
                mask |= 1u << TileIndexAt(new Vec2(mid.X, mid.Z));
            }
            return mask & FullMapTileMask;
        }

        public int PeakPopulation { get; private set; }
        public int UnlockPopulation => Sandbox ? int.MaxValue : PeakPopulation;
        public int HighestMilestoneReached { get; private set; }
        public int PendingMilestoneReached { get; private set; } = -1;
        public int PendingMilestoneReward { get; private set; }
        public CityMilestoneTier CurrentMilestone => CityMilestoneV2.GetTier(HighestMilestoneReached);

        public bool TryConsumePendingMilestone(out CityMilestoneTier tier, out int totalReward)
        {
            if (PendingMilestoneReached < 0)
            {
                tier = default;
                totalReward = 0;
                return false;
            }
            tier = CityMilestoneV2.GetTier(PendingMilestoneReached);
            totalReward = PendingMilestoneReward;
            PendingMilestoneReached = -1;
            PendingMilestoneReward = 0;
            return true;
        }
        public int Population => Residents.HousedCount;
        public int Children => Residents.HousedChildren;
        public int Workers => Population - Children - Seniors;
        public int Seniors => Residents.HousedSeniors;
        public int EducatedResidents { get; private set; }
        public int UniversityResidents { get; private set; }
        public int TodayBirths { get; private set; }
        public int TodayDeaths { get; private set; }
        public int YesterdayBirths { get; private set; }
        public int YesterdayDeaths { get; private set; }
        public int TodayArrivals { get; private set; }
        public int YesterdayArrivals { get; private set; }
        public int WaitingForHearse { get; private set; }
        public int OverdueForHearse { get; private set; }
        public bool HasDeathcareFacility { get; private set; }
        public bool HasDistrictAccounts { get; private set; }
        private readonly Dictionary<EntityId, int> _districtNet = new Dictionary<EntityId, int>();
        public int DistrictOperatingNet(EntityId id) => _districtNet.TryGetValue(id, out int net) ? net : 0;
        private void Book(EntityId district, int amount) => _districtNet[district] = DistrictOperatingNet(district) + amount;
        private Dictionary<EntityId, MigrationCounts> _todayMigration = new Dictionary<EntityId, MigrationCounts>(16);
        private Dictionary<EntityId, MigrationCounts> _yesterdayMigration = new Dictionary<EntityId, MigrationCounts>(16);
        internal MigrationCounts DistrictMigration(EntityId district, bool yesterday) =>
            (yesterday ? _yesterdayMigration : _todayMigration).TryGetValue(district, out var counts) ? counts : default;

        private void RecordMigration(EntityId district, int arrivals, HousingIssue departure, int departures = 1)
        {
            ResidentStatistics.Record(district, arrivals: arrivals, departures: arrivals > 0 ? 0 : departures);
            if (arrivals == 0 && departure == HousingIssue.None) return;
            if (arrivals > 0) TodayArrivals += arrivals;
            var counts = DistrictMigration(district, false);
            counts.arrived += arrivals;
            counts.AddDeparture(departure, departures);
            _todayMigration[district] = counts;
        }

        internal HousingIssue HousingObstacle(BuildingEntity b, int happiness) =>
            b.NetworkId == 0 ? HousingIssue.Road : !b.Powered ? HousingIssue.Power :
            !b.Watered || b.DirtyWater ? HousingIssue.Water : !b.Sewered ? HousingIssue.Sewage :
            happiness < 40 ? HousingIssue.Happiness : HousingIssue.None;
        internal bool HasPreviousMigrationDay { get; private set; }
        public int Happiness { get; private set; }

        public CityEconomyV2(BuildingManagerV2 buildings, DistrictManagerV2 districts = null, uint seed = 1337,
            uint? residentSeed = null, int daysPerYear = ResidentRegistryV2.DefaultDaysPerYear)
            : this(buildings, districts, seed, new ResidentRegistryV2(residentSeed ?? seed, daysPerYear), restoreProfiles: false) { }

        internal CityEconomyV2(BuildingManagerV2 buildings, DistrictManagerV2 districts, uint seed,
            ResidentRegistryV2 residents, bool restoreProfiles)
        {
            _buildings = buildings ?? throw new ArgumentNullException(nameof(buildings));
            _roads = buildings.Roads;
            _zones = buildings.Zones;
            _districts = districts ?? buildings.Districts;
            _randomState = seed == 0 ? 1337u : seed;
            StartingCash = Money;
            _constructionAtStart = buildings.NetConstructionSpending;
            Fields = new ScalarFieldsV2(buildings.Terrain.WorldSize);
            Utilities = new UtilitiesV2(buildings, Fields);
            Traffic = new TrafficCalculationV2(buildings);
            Events = new CityEventSystemV2(_randomState);
            Disasters = new CityDisasterSystemV2(_randomState);
            Incidents = new CityIncidentsV2(buildings, this);
            Residents = residents;
            ResidentStatistics = new ResidentStatisticsV2(Residents, Assignments, _buildings, _districts);
            SyncResidentialBuildings(restoreProfiles);
            _buildings.ResidenceRemoving += OnResidenceRemoving;
            HighestMilestoneReached = CityMilestoneV2.TierForPopulation(Population);
            UnlockedTileMask = ComputeStarterTileMask();
        }

        private void OnResidenceRemoving(EntityId id) => DisplaceResidents(ref _buildings.GetSimulationRef(id));

        internal void SyncResidentialBuildings(bool restoreProfiles = false, bool syncPatients = false)
        {
            EnsureSortedIds();
            for (int i = 0; i < _ids.Count; i++)
            {
                ref var b = ref _buildings.GetSimulationRef(_ids[i]);
                if (b.Type != CellType.Residential || _buildings.IsRuined(in b)) continue;
                if (restoreProfiles) ProjectResidence(ref b);
                else if (b.ResidentCountNeedsImport || syncPatients && (b.MildIllnessCount != 0 || b.SevereIllnessCount != 0))
                    SyncResidence(ref b);
            }
        }

        internal void SyncResidence(ref BuildingEntity home)
        {
            if (home.Type != CellType.Residential || home.Collapsed) return;
            if (home.ResidentCountNeedsImport)
            {
                int tracked = Residents.AtHome(home.Id);
                if (tracked < home.ResidentCount)
                    AddArrivals(in home, home.ResidentCount - tracked, home.ResidentCount);
                else if (tracked > home.ResidentCount)
                    Residents.RemoveResidents(home.Id, tracked - home.ResidentCount);
                if ((tracked == 0) != (home.ResidentCount == 0)) _buildings.ResidentialOccupancyChanged();
            }
            CityIncidentsV2.ClampPatients(ref home);
            Residents.SetPatients(home.Id, home.MildIllnessCount, home.SevereIllnessCount);
            ProjectResidence(ref home);
        }

        internal void ProjectResidence(ref BuildingEntity home)
        {
            var ages = Residents.AgesAtHome(home.Id);
            int occupancy = ages.Children + ages.Workers + ages.Seniors;
            if ((home.ResidentCount != 0) != (occupancy != 0)) _buildings.ResidentialOccupancyChanged();
            home.ProjectResidentAges(ages);
            (home.MildIllnessCount, home.SevereIllnessCount) = Residents.PatientCounts(home.Id);
            if (home.SevereIllnessCount == 0) home.SevereWaitRemaining = 0;
        }

        private void AddArrivals(in BuildingEntity home, int count, int targetOccupancy)
        {
            bool healthcare = (home.Coverage & CoverageV2.Health) != 0;
            var target = HousingRules.DivideAges(home.Model, targetOccupancy, healthcare, home.AgeShift);
            var existing = Residents.AgesAtHome(home.Id);
            int seniors = Math.Clamp(target.Seniors - existing.Seniors, 0, count);
            int children = Math.Clamp(target.Children - existing.Children, 0, count - seniors);
            Residents.AddResidents(home.Id, new AgeGroups(children, count - children - seniors, seniors));
        }

        internal BuildingManagerV2 Buildings => _buildings;
        internal DistrictManagerV2 Districts => _districts;
        internal uint RandomState => _randomState;
        internal int[] CaptureTaxRates() => (int[])_taxRates.Clone();

        internal void CapturePendingEconomy(CitySnapshotV2 snapshot)
        {
            snapshot.PendingRailFares = _pendingRailFares;
            if (_pendingFreeTransitSubsidies.Count > 0)
            {
                var subsidies = new SavedTransitSubsidy[_pendingFreeTransitSubsidies.Count];
                int i = 0;
                foreach (var entry in _pendingFreeTransitSubsidies)
                    subsidies[i++] = new SavedTransitSubsidy { District = new SavedId(entry.Key), Amount = entry.Value };
                Array.Sort(subsidies, (a, b) => a.District.Value.CompareTo(b.District.Value));
                snapshot.PendingTransitSubsidies = subsidies;
            }
            snapshot.TodayMigration = CaptureMigration(_todayMigration);
            snapshot.YesterdayMigration = CaptureMigration(_yesterdayMigration);
            snapshot.HasPreviousMigrationDay = HasPreviousMigrationDay;
            snapshot.DayTrafficFlowSum = _dayTrafficFlowSum;
            snapshot.DayTrafficFlowTicks = _dayTrafficFlowTicks;
        }

        private static SavedDistrictMigration[] CaptureMigration(Dictionary<EntityId, MigrationCounts> counts)
        {
            if (counts.Count == 0) return Array.Empty<SavedDistrictMigration>();
            var saved = new SavedDistrictMigration[counts.Count];
            int i = 0;
            foreach (var entry in counts)
                saved[i++] = new SavedDistrictMigration(entry.Key, entry.Value);
            Array.Sort(saved, (a, b) => a.District.Value.CompareTo(b.District.Value));
            return saved;
        }

        private static void RestoreMigration(SavedDistrictMigration[] saved, Dictionary<EntityId, MigrationCounts> counts)
        {
            foreach (var entry in saved ?? Array.Empty<SavedDistrictMigration>())
            {
                var migration = entry.Counts;
                if (!migration.IsValid || !counts.TryAdd(entry.District.Value, migration))
                    throw new ArgumentException("Invalid district migration.");
            }
        }

        internal void RestoreState(CitySnapshotV2 snapshot)
        {
            if (snapshot.TickCount < 0) throw new ArgumentException("Invalid tick count.");
            TickCount = snapshot.TickCount;
            TicksInDebt = Sandbox || Money >= 0 ? 0 : Math.Clamp(snapshot.TicksInDebt, 0, CityBuildRules.BankruptcyTicks);
            CumulativeOperatingResult = snapshot.OperatingResult;
            _roadCapex = snapshot.CapitalSpending;
            StartingCash = snapshot.StartingCash;
            var statistics = snapshot.Statistics;
            IndustryEmploymentShare = float.IsFinite(snapshot.IncidentIndustryEmploymentShare)
                ? Math.Clamp(snapshot.IncidentIndustryEmploymentShare, 0f, 1f) : 0f;
            int legacyPopulation = snapshot.FormatVersion < CitySnapshotV2.ResidentFormat ? statistics.Population : 0;
            PeakPopulation = Math.Max(Population, Math.Max(snapshot.PeakPopulation, legacyPopulation));
            int inferredMilestone = CityMilestoneV2.TierForPopulation(PeakPopulation);
            HighestMilestoneReached = Math.Max(inferredMilestone,
                Math.Clamp(snapshot.HighestMilestoneReached, 0, CityMilestoneV2.MaxTier));
            PendingMilestoneReached = -1;
            PendingMilestoneReward = 0;
            GlobalPolicies = (CityPolicy)(snapshot.GlobalPolicies & 0xFF);
            UnlockedTileMask = snapshot.UnlockedTileMask != 0
                ? (snapshot.UnlockedTileMask & FullMapTileMask)
                : ComputeLegacyUnlockedTileMask();
            EducatedResidents = statistics.EducatedResidents;
            UniversityResidents = Math.Max(0, statistics.UniversityResidents);
            OfficeDemand = Math.Clamp(statistics.OfficeDemand, -100, 100);
            OfficeJobs = Math.Max(0, statistics.OfficeJobs);
            TodayArrivals = Math.Max(0, statistics.TodayArrivals);
            YesterdayArrivals = Math.Max(0, statistics.YesterdayArrivals);
            TodayBirths = Math.Max(0, statistics.TodayBirths);
            TodayDeaths = Math.Max(0, statistics.TodayDeaths);
            YesterdayBirths = Math.Max(0, statistics.YesterdayBirths);
            YesterdayDeaths = Math.Max(0, statistics.YesterdayDeaths);
            Happiness = statistics.Happiness;
            ResidentialDemand = ClampDemand(statistics.ResidentialDemand);
            CommercialDemand = statistics.CommercialDemand;
            IndustrialDemand = statistics.IndustrialDemand;
            TouristAttractiveness = Math.Max(0, statistics.TouristAttractiveness);
            DailyTourists = Math.Max(0, statistics.DailyTourists);
            Budget = statistics.Budget.Value;
            _supplyChain.Restore(statistics.SupplyChain.Value, statistics.SupplyChain.CumulativeExportRevenue, statistics.SupplyChain.CumulativeImportCost);
            for (int i = 0; i < Math.Min(3, snapshot.Policies?.Length ?? 0); i++)
                SetTaxRate((TaxZone)i, snapshot.Policies[i].Rate);
            IsNightBudgetActive = DayRhythmV2.IsNightAt(GameClock.ClockMinutes(
                GameClock.CycleAt(TickCount, snapshot.GameClock.TickRemainder)) / 60f);
            RestoreManagement(snapshot.LoanBalance, snapshot.ServiceFunding, snapshot.ServiceFundingNight);
            SetPowerFeePercent(snapshot.UtilityFeesConfigured || snapshot.PowerFeePercent != 0
                ? snapshot.PowerFeePercent : DefaultUtilityFeePercent);
            SetWaterFeePercent(snapshot.UtilityFeesConfigured || snapshot.WaterFeePercent != 0
                ? snapshot.WaterFeePercent : DefaultUtilityFeePercent);
            PendingParkingIncome = Math.Clamp(snapshot.PendingParkingIncome, 0, MaxParkingIncomePerTick);
            if (snapshot.PendingRailFares < 0) throw new ArgumentException("Invalid pending rail fares.");
            _pendingRailFares = snapshot.PendingRailFares;
            long totalSubsidy = 0;
            foreach (var subsidy in snapshot.PendingTransitSubsidies ?? Array.Empty<SavedTransitSubsidy>())
            {
                totalSubsidy += subsidy.Amount;
                if (subsidy.Amount <= 0 || totalSubsidy > int.MaxValue ||
                    !_pendingFreeTransitSubsidies.TryAdd(subsidy.District.Value, subsidy.Amount))
                    throw new ArgumentException("Invalid pending transit subsidy.");
            }
            RestoreMigration(snapshot.TodayMigration, _todayMigration);
            RestoreMigration(snapshot.YesterdayMigration, _yesterdayMigration);
            HasPreviousMigrationDay = snapshot.HasPreviousMigrationDay;
            RestoreBankLoans(snapshot.BankLoans);
            DailyHistory.Restore(snapshot.DailyHistory);
            ResidentStatistics.Restore(snapshot.ResidentTrends, snapshot.ResidentFlowsToday, GameClock.DayAt(TickCount));
            if (snapshot.ResidentFlowsToday == null || snapshot.ResidentFlowsToday.Length == 0)
                ResidentStatistics.Record(default, births: TodayBirths, deaths: TodayDeaths, arrivals: TodayArrivals);
            Events.Restore(snapshot.CityEvent);
            Scenario.Restore(snapshot.Scenario);
            Disasters.Restore(snapshot.DisastersEnabled, snapshot.CityDisaster, _randomState);
            if (snapshot.DayTrafficFlowTicks < 0 || snapshot.DayTrafficFlowTicks >= GameClock.TicksPerDay ||
                snapshot.DayTrafficFlowSum < 0 || snapshot.DayTrafficFlowSum > 100L * snapshot.DayTrafficFlowTicks)
                throw new ArgumentException("Invalid daily traffic samples.");
            _dayTrafficFlowSum = snapshot.DayTrafficFlowSum;
            _dayTrafficFlowTicks = snapshot.DayTrafficFlowTicks;
            Fields.RefreshPollution(_roads, _buildings, _districts, FestivalStageLive);
            RefreshUtilities();
            Fields.RefreshLand(_buildings, Transit);
            Traffic.Compute();
            Services.Refresh(_buildings, _districts, GlobalPolicies);
            _hasHighwayGate = DetectHighwayMapGate();
            ActiveLandmarkCount = CountActiveLandmarks();
            EnsureSortedIds();
            Assignments.Restore(snapshot.ResidentAssignments);
            Assignments.Refresh(_ids, populationBatch: true);
            RefreshZoneGrowthReport();
        }

        private bool DetectHighwayMapGate()
        {
            _roads.CopyNodeIds(_nodeIds);
            for (int i = 0; i < _nodeIds.Count; i++)
                if (_roads.TryGetNode(_nodeIds[i], out var node) && node.IsMapGate) return true;
            return false;
        }

        private int CountActiveLandmarks()
        {
            int count = 0;
            EnsureSortedIds();
            for (int i = 0; i < _ids.Count; i++)
            {
                ref var b = ref _buildings.GetSimulationRef(_ids[i]);
                if (!b.ParentBuildingId.IsValid && !b.Abandoned && BuildingRules.IsUniqueLandmark(b.Model))
                    count++;
            }
            return count;
        }

        private int ActiveJobs(in BuildingEntity building, in BuildingFacts facts)
        {
            int jobs = ServiceCatalog.Jobs(facts);
            if (jobs <= 0 || building.ParentBuildingId.IsValid || building.Abandoned) return 0;
            if (building.Type == CellType.Industrial)
            {
                int annexes = _buildings.CountExtensions(building.Id, BuildingExtensionKind.FactoryAnnex) +
                    _buildings.CountExtensions(building.Id, BuildingExtensionKind.LogisticsYard);
                jobs = (jobs * (100 + 30 * annexes) + 50) / 100;
            }
            else if (building.Type == CellType.Commercial)
            {
                int annexes = _buildings.CountExtensions(building.Id, BuildingExtensionKind.ParkingTowerAnnex) +
                    _buildings.CountExtensions(building.Id, BuildingExtensionKind.RetailAnnex);
                jobs = (jobs * (100 + 25 * annexes) + 50) / 100;
            }
            return (building.UpgradeFlags & BuildingUpgradeFlags.ParkingOrDockBoost) != 0
                ? (jobs * 115 + 50) / 100 : jobs;
        }

        public int ResidentialTaxRate
        {
            get => _taxRates[(int)TaxZone.Residential];
            set => SetTaxRate(TaxZone.Residential, value);
        }

        public int CommercialTaxRate
        {
            get => _taxRates[(int)TaxZone.Commercial];
            set => SetTaxRate(TaxZone.Commercial, value);
        }

        public int IndustrialTaxRate
        {
            get => _taxRates[(int)TaxZone.Industrial];
            set => SetTaxRate(TaxZone.Industrial, value);
        }

        public int GetTaxRate(TaxZone zone) => _taxRates[(int)zone];

        public void SetTaxRate(TaxZone zone, int rate) => _taxRates[(int)zone] = Math.Clamp(rate, TaxRules.MinTaxRate, TaxRules.MaxTaxRate);

        public bool TryBuildRoad(RoadBuildPlan plan) => TryBuildRoad(plan, out _);

        // The undo reverts the road command and refunds the price only while it is still the latest road edit.
        public bool TryBuildRoad(RoadBuildPlan plan, out Func<bool> undo) =>
            TryBuildRoad(plan, out undo, out _);

        internal bool TryBuildRoad(RoadBuildPlan plan, out Func<bool> undo, out Func<bool> redo)
        {
            redo = null;
            undo = null;
            if (plan == null || plan.EstimatedCost > AvailableFunds ||
                !RoadBuilderV2.CommitRoad(_roads, _buildings.Terrain, plan, out var record)) return false;
            (undo, redo) = Charge(plan.EstimatedCost, record.Undo, record.Redo);
            return true;
        }

        internal bool QuoteDetachedBuilding(BuildingModel model, Vec2 point, bool freightStation,
            out BuildingEntity building, out RoadBuildPlan road, out int buildingCost, byte residentialStyleChoice = 0)
        {
            road = null;
            if (!_buildings.TryQuoteDetachedAccess(model, point, freightStation, out building, out buildingCost, residentialStyleChoice)) return false;
            var lot = building.Footprint;
            var along = lot.Axis;
            var center = lot.Center + along.PerpLeft * (lot.HalfDepth + RoadProfile.Get(RoadKind.Street).HalfWidth + 1f);
            float halfLength = Math.Max(12f, lot.HalfWidth + 4f);
            var a = center - along * halfLength;
            var b = center + along * halfLength;
            var terrain = _buildings.Terrain;
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(new Vec3(a.X, terrain.SampleHeight(a.X, a.Z), a.Z),
                    new Vec3(b.X, terrain.SampleHeight(b.X, b.Z), b.Z)),
                Kind = RoadKind.Street, DetachedAccess = true, Budget = AvailableFunds - buildingCost,
                IsBlocked = _detachedRoadObstruction ??= DetachedRoadObstructed
            };
            return RoadBuilderV2.QuoteRoad(_roads, terrain, request, out road);
        }

        private Func<Vec3, float, bool> _detachedRoadObstruction;

        private bool DetachedRoadObstructed(Vec3 point, float radius) =>
            _buildings.OverlapsRoadSite(point, radius);

        internal bool TryBuildDetachedBuilding(BuildingModel model, Vec2 point, bool freightStation,
            out Func<bool> undo, out Func<bool> redo, byte residentialStyleChoice = 0)
        {
            undo = redo = null;
            if (!QuoteDetachedBuilding(model, point, freightStation, out var building, out var road, out int cost, residentialStyleChoice) ||
                AvailableFunds - cost < road.EstimatedCost ||
                !RoadBuilderV2.CommitRoad(_roads, _buildings.Terrain, road, out var record)) return false;
            if (!_buildings.TryCommitDetachedAccess(building, record.FirstNewEdge, out var placed, residentialStyleChoice))
            {
                record.Undo();
                return false;
            }

            (undo, redo) = Charge(road.EstimatedCost, UndoBoth, RedoBoth);
            return true;

            bool UndoBoth()
            {
                if (!placed.Undo()) return false;
                if (record.Undo()) return true;
                placed.Redo();
                return false;
            }

            bool RedoBoth()
            {
                if (AvailableFunds - cost < road.EstimatedCost || !record.Redo()) return false;
                if (placed.Redo()) return true;
                record.Undo();
                return false;
            }
        }

        public bool TryPlaceDiamond(EntityId highwayEdge, float splitT, RoadKind crossKind, out Func<bool> undo,
            out RoadBuildFailure failure) =>
            TryPlaceDiamond(highwayEdge, splitT, crossKind, out undo, out _, out failure);

        internal bool TryPlaceDiamond(EntityId highwayEdge, float splitT, RoadKind crossKind, out Func<bool> undo,
            out Func<bool> redo, out RoadBuildFailure failure)
        {
            undo = redo = null;
            failure = RoadBuildFailure.InsufficientFunds;
            if (AvailableFunds < RoadBuilderV2.DiamondInterchangeCost) return false;
            if (!RoadBuilderV2.TryPlaceDiamondInterchange(_roads, _buildings.Terrain, highwayEdge, splitT, 80, crossKind,
                out var record, out failure)) return false;
            (undo, redo) = Charge(RoadBuilderV2.DiamondInterchangeCost, record.Undo, record.Redo);
            return true;
        }

        public bool TryPlaceTrumpet(Vec2 center, float yawRadians, out Func<bool> undo, out RoadBuildFailure failure) =>
            TryPlaceTrumpet(center, yawRadians, out undo, out _, out failure);

        internal bool TryPlaceTrumpet(Vec2 center, float yawRadians, out Func<bool> undo,
            out Func<bool> redo, out RoadBuildFailure failure)
        {
            undo = redo = null;
            failure = RoadBuildFailure.InsufficientFunds;
            if (AvailableFunds < RoadBuilderV2.TrumpetInterchangeCost) return false;
            if (!RoadBuilderV2.TryPlaceTrumpetInterchange(_roads, _buildings.Terrain, center, yawRadians, false,
                out var plan, out var record))
            {
                failure = plan.Failure;
                return false;
            }
            failure = RoadBuildFailure.None;
            (undo, redo) = Charge(plan.EstimatedCost, record.Undo, record.Redo);
            return true;
        }

        public bool TryPlaceCloverleaf(Vec2 center, float yawRadians, out Func<bool> undo, out RoadBuildFailure failure) =>
            TryPlaceCloverleaf(center, yawRadians, out undo, out _, out failure);

        internal bool TryPlaceCloverleaf(Vec2 center, float yawRadians, out Func<bool> undo,
            out Func<bool> redo, out RoadBuildFailure failure)
        {
            undo = redo = null;
            failure = RoadBuildFailure.InsufficientFunds;
            if (AvailableFunds < RoadBuilderV2.CloverleafInterchangeCost) return false;
            if (!RoadBuilderV2.TryPlaceCloverleafInterchange(_roads, _buildings.Terrain, center, yawRadians, false,
                out var plan, out var record))
            {
                failure = plan.Failure;
                return false;
            }
            failure = RoadBuildFailure.None;
            (undo, redo) = Charge(plan.EstimatedCost, record.Undo, record.Redo);
            return true;
        }

        internal RoadBuildFailure QuoteBridgeChange(EntityId edge, RoadBridgeStyle style, Func<Vec3, float, bool> blocked, out int price)
        {
            var issue = RoadBuilderV2.QuoteBridgeChange(_roads, _buildings.Terrain, edge, style, blocked, out price, out _);
            return issue == RoadBuildFailure.None && price > AvailableFunds ? RoadBuildFailure.InsufficientFunds : issue;
        }

        internal RoadBuildFailure PreviewBridgeChange(EntityId edge, RoadBridgeStyle style, Func<Vec3, float, bool> blocked,
            out int price, out RoadNetworkV2 preview, out List<RoadEdge> replacements)
        {
            var issue = RoadBuilderV2.QuoteBridgeChange(_roads, _buildings.Terrain, edge, style, blocked, out price, out replacements);
            preview = issue == RoadBuildFailure.None ? RoadBuilderV2.MakeBridgeChangePreview(_roads, replacements) : null;
            return issue == RoadBuildFailure.None && price > AvailableFunds ? RoadBuildFailure.InsufficientFunds : issue;
        }

        internal bool TryChangeBridge(EntityId edge, RoadBridgeStyle style, Func<Vec3, float, bool> blocked,
            out Func<bool> undo, out Func<bool> redo, out RoadBuildFailure failure)
        {
            undo = redo = null;
            RoadBuildUndoRecord record;
            int price;
            lock (_roads.TrafficSync)
            {
                failure = RoadBuilderV2.QuoteBridgeChange(_roads, _buildings.Terrain, edge, style, blocked, out price, out var replacements);
                if (failure != RoadBuildFailure.None) return false;
                if (price > AvailableFunds)
                {
                    failure = RoadBuildFailure.InsufficientFunds;
                    return false;
                }
                record = RoadBuilderV2.ApplyBridgeChange(_roads, replacements);
            }
            (undo, redo) = Charge(price, record.Undo, record.Redo);
            return true;
        }

        public bool TryEditRoad(EntityId edge, RoadKind kind, RoadEditFlags flags, out Func<bool> undo, out RoadBuildFailure failure) =>
            TryEditRoad(edge, kind, flags, out undo, out _, out failure);

        internal bool TryEditRoad(EntityId edge, RoadKind kind, RoadEditFlags flags, out Func<bool> undo,
            out Func<bool> redo, out RoadBuildFailure failure)
        {
            undo = redo = null;
            if (!_roads.TryGetEdge(edge, out var current))
            {
                failure = RoadBuildFailure.InvalidTarget;
                return false;
            }
            int price = QuoteRoadEdit(edge, kind);
            failure = RoadBuildFailure.InsufficientFunds;
            if (price > AvailableFunds) return false;
            if (!RoadBuilderV2.TryEditEdge(_roads, _buildings.Terrain, edge, kind, current.LaneFlags, flags, out var record, out failure)) return false;
            if (record != null) (undo, redo) = Charge(price, record.Undo, record.Redo);
            return true;
        }

        internal bool QuoteTrafficLight(EntityId id, out int price)
        {
            price = 0;
            if (!_roads.TryGetNode(id, out var node)) return false;
            if (node.HasTrafficLight) return true;
            _roads.GetConnectedEdges(id, _signalEdges);
            int approaches = 0;
            foreach (var edgeId in _signalEdges)
                if (_roads.TryGetEdge(edgeId, out var edge) && edge.Kind != RoadKind.Pedestrian)
                    approaches++;
            if (approaches < 3) return false;
            price = CityBuildRules.TrafficLightCost;
            return true;
        }

        private readonly List<EntityId> _signalEdges = new List<EntityId>();

        internal bool TryToggleTrafficLight(EntityId id, out Func<bool> undo, out Func<bool> redo)
        {
            undo = redo = null;
            if (IsBankrupt || !QuoteTrafficLight(id, out int price) || (price != 0 && price > AvailableFunds) ||
                !_roads.TryGetNode(id, out var node)) return false;
            node.HasTrafficLight = !node.HasTrafficLight;
            object token = null;
            _roads.Execute(roads =>
            {
                token = roads.ActiveCommand;
                roads.UpdateNode(node);
            });
            undo = () => _roads.UndoCommand(token);
            redo = () => _roads.RedoCommand(token);
            if (price != 0) (undo, redo) = Charge(price, undo, redo);
            return true;
        }

        public int QuoteRoadEdit(EntityId edge, RoadKind kind)
        {
            byte laneFlags = _roads.TryGetEdge(edge, out var cur) ? cur.LaneFlags : (byte)0;
            return QuoteRoadEdit(edge, kind, laneFlags);
        }

        public int QuoteRoadEdit(EntityId edge, RoadKind kind, byte laneFlags)
        {
            if (!_roads.TryGetEdge(edge, out var current)) return 0;
            float before = RoadProfile.Get(current).CostPerMeter;
            float after = RoadProfile.Get(kind, laneFlags, current.EditFlags).CostPerMeter;
            return (int)Math.Ceiling(current.Length * Math.Max(0f, after - before));
        }

        internal bool TryEditRoad(EntityId edge, RoadKind kind, byte laneFlags, RoadEditFlags flags,
            out Func<bool> undo, out Func<bool> redo, out RoadBuildFailure failure)
        {
            undo = redo = null;
            failure = RoadBuildFailure.InvalidUpgrade;
            if (IsBankrupt) return false;
            int price = QuoteRoadEdit(edge, kind, laneFlags);
            failure = RoadBuildFailure.InsufficientFunds;
            if (price > AvailableFunds) return false;
            if (!RoadBuilderV2.TryEditEdge(_roads, _buildings.Terrain, edge, kind, laneFlags, flags, out var record, out failure)) return false;
            if (record != null) (undo, redo) = Charge(price, record.Undo, record.Redo);
            return true;
        }

        public int QuoteRoadRouteEdit(IReadOnlyList<EntityId> edges, RoadKind kind, byte laneFlags)
        {
            int total = 0;
            if (edges != null)
                foreach (var id in edges) total += QuoteRoadEdit(id, kind, laneFlags);
            return total;
        }

        /// <summary>Applies kind, lanes and the corridor flags to every edge of a route as one undo step.</summary>
        internal bool TryEditRoadRoute(IReadOnlyList<EntityId> edges, RoadKind kind, byte laneFlags, RoadEditFlags flags,
            out Func<bool> undo, out Func<bool> redo, out RoadBuildFailure failure)
        {
            undo = redo = null;
            failure = RoadBuildFailure.InvalidUpgrade;
            if (IsBankrupt || edges == null || edges.Count == 0) return false;
            int price = QuoteRoadRouteEdit(edges, kind, laneFlags);
            failure = RoadBuildFailure.InsufficientFunds;
            if (price > AvailableFunds) return false;
            var records = new List<RoadBuildUndoRecord>();
            foreach (var id in edges)
            {
                if (!_roads.TryGetEdge(id, out var edge))
                {
                    failure = RoadBuildFailure.InvalidTarget;
                    Rollback(records);
                    return false;
                }
                var merged = (edge.EditFlags & ~RoadProfile.CorridorFlags) | (flags & RoadProfile.CorridorFlags);
                if (!RoadBuilderV2.TryEditEdge(_roads, _buildings.Terrain, id, kind, laneFlags, merged, out var record, out failure))
                {
                    Rollback(records);
                    return false;
                }
                if (record != null) records.Add(record);
            }
            failure = RoadBuildFailure.None;
            if (records.Count == 0) return true;
            (undo, redo) = Charge(price, () => Rollback(records), () =>
            {
                foreach (var record in records)
                    if (!record.Redo()) return false;
                return true;
            });
            return true;
        }

        /// <summary>
        /// Splits [distA, distB] off an edge and applies kind, lanes and corridor flags to that piece only.
        /// An open median on the piece is cut along its whole length.
        /// </summary>
        internal bool TryEditRoadSpan(EntityId edgeId, float distA, float distB, RoadKind kind, byte laneFlags, RoadEditFlags flags,
            out Func<bool> undo, out Func<bool> redo, out EntityId piece, out RoadBuildFailure failure)
        {
            undo = redo = null;
            piece = default;
            failure = RoadBuildFailure.InvalidUpgrade;
            if (IsBankrupt || !_roads.TryGetEdge(edgeId, out _)) return false;
            if (!RoadBuilderV2.TrySplitEdgeSpan(_roads, edgeId, distA, distB, out piece, out var split)) return false;
            if (!_roads.TryGetEdge(piece, out var edge)) return false;
            var merged = (edge.EditFlags & ~RoadProfile.CorridorFlags) | (flags & RoadProfile.CorridorFlags);
            if ((merged & RoadEditFlags.OpenMedian) != 0) merged |= RoadEditFlags.OpenMedianFull;
            int price = QuoteRoadEdit(piece, kind, laneFlags);
            failure = RoadBuildFailure.InsufficientFunds;
            if (price > AvailableFunds || !RoadBuilderV2.TryEditEdge(_roads, _buildings.Terrain, piece, kind, laneFlags, merged, out var edit, out failure))
            {
                split?.Undo();
                piece = default;
                return false;
            }
            failure = RoadBuildFailure.None;
            if (split == null && edit == null) return true;
            (undo, redo) = Charge(price, () => (edit == null || edit.Undo()) && (split == null || split.Undo()),
                () => (split == null || split.Redo()) && (edit == null || edit.Redo()));
            return true;
        }

        private static bool Rollback(List<RoadBuildUndoRecord> records)
        {
            for (int i = records.Count - 1; i >= 0; i--)
                if (!records[i].Undo()) return false;
            return true;
        }

        internal bool TryBuildRoundabout(EntityId nodeId, float radius, out Func<bool> undo, out Func<bool> redo, out RoadBuildFailure failure)
        {
            undo = redo = null;
            failure = RoadBuildFailure.InvalidTarget;
            if (IsBankrupt) return false;
            int price = RoadBuilderV2.QuoteRoundaboutCost(radius);
            if (price > AvailableFunds) { failure = RoadBuildFailure.InsufficientFunds; return false; }
            if (!RoadBuilderV2.TryConvertJunctionToRoundabout(_roads, _buildings.Terrain, nodeId, radius, out var record, out failure, Transit))
                return false;
            if (record != null) (undo, redo) = Charge(price, record.Undo, record.Redo);
            return true;
        }

        internal bool TryBuildUtilityLine(UtilityLineKind kind, UtilityAnchor start, UtilityAnchor end,
            IReadOnlyList<Vec3> points, out int id, out Func<bool> undo, out Func<bool> redo)
        {
            id = 0;
            undo = redo = null;
            if (IsBankrupt) return false;
            var line = Utilities.QuoteLine(kind, start, end, points);
            if (line == null) return false;
            int price = UtilityLineV2.Price(kind, line.Length);
            if (price > AvailableFunds || !Utilities.AddLine(line)) return false;
            id = line.Id;
            (undo, redo) = Charge(price, () => Utilities.RemoveLine(line), () => Utilities.AddLine(line));
            return true;
        }

        internal bool TryRemoveUtilityLine(int id, out Func<bool> undo, out Func<bool> redo)
        {
            undo = redo = null;
            if (!Utilities.TryGetLine(id, out var line) || !Utilities.RemoveLine(line)) return false;
            undo = () => Utilities.AddLine(line);
            redo = () => Utilities.RemoveLine(line);
            return true;
        }

        private readonly List<HeightEdit> _terraformEdits = new List<HeightEdit>();

        internal int TerraformPrice(TerrainTerraformPreviewBuffer preview) => Sandbox ? 0 : preview.Cost;

        internal bool TryTerraform(TerrainTerraformPreviewBuffer preview, out Func<bool> undo, out Func<bool> redo)
        {
            undo = redo = null;
            var terrain = _buildings.Terrain;
            if (preview == null || !preview.HasChanges || !preview.IsCurrentFor(terrain)) return false;
            int price = TerraformPrice(preview);
            if (price > AvailableFunds) return false;
            preview.BuildEdits(_terraformEdits);
            var patch = new TerrainPatchDiff(_terraformEdits);
            patch.Apply(terrain);
            (undo, redo) = Charge(price, () =>
            {
                if (!patch.Matches(terrain, true)) return false;
                patch.Revert(terrain);
                return true;
            }, () =>
            {
                if (!patch.Matches(terrain, false)) return false;
                patch.Apply(terrain);
                return true;
            });
            return true;
        }

        // Capital spending outside the road network (transit routes, stops, yards, terrain).
        public bool TrySpend(int amount)
        {
            if (amount < 0 || amount > AvailableFunds) return false;
            _buildings.ApplyOperatingResult(-amount);
            _roadCapex += amount;
            return true;
        }

        public bool TryApplyInPlaceUpgrade(EntityId buildingId, BuildingUpgradeFlags flag, int cost, out Func<bool> undo) =>
            _buildings.TryApplyInPlaceUpgrade(buildingId, flag, cost, out undo);

        public bool TryApplyInPlaceUpgrade(EntityId buildingId, BuildingUpgradeFlags flag, int cost, out Func<bool> undo, out Func<bool> redo) =>
            _buildings.TryApplyInPlaceUpgrade(buildingId, flag, cost, out undo, out redo);

        public bool TryDryRunUpgradeRailStation(EntityId stationId, out Vec2 upgradedCenter, out RailStationUpgradeIssue issue) =>
            _buildings.TryDryRunUpgradeRailStation(stationId, out upgradedCenter, out issue);

        public bool TryUpgradeRailStation(EntityId stationId, out Func<bool> undo, out Func<bool> redo, out RailStationUpgradeIssue issue) =>
            _buildings.TryUpgradeRailStation(stationId, out undo, out redo, out issue);

        public bool CanBuyTrainConsist(TransitSystemV2 transit, EntityId routeId, RailStockId locomotive,
            IReadOnlyList<RailStockId> cars, out int cost, out RailConsistIssue issue)
        {
            cost = RailStockCatalog.ComputeTrainPrice(locomotive, cars);
            if (transit == null)
            {
                issue = RailConsistIssue.RouteNotFound;
                return false;
            }
            if (!transit.CanAddConsist(routeId, locomotive, cars, out issue)) return false;
            if (AvailableFunds < cost)
            {
                issue = RailConsistIssue.InsufficientFunds;
                return false;
            }
            return true;
        }

        public bool TryBuyTrainConsist(TransitSystemV2 transit, EntityId routeId, RailStockId locomotive,
            IReadOnlyList<RailStockId> cars, out SavedId consistId, out int cost, out RailConsistIssue issue)
        {
            consistId = default;
            if (!CanBuyTrainConsist(transit, routeId, locomotive, cars, out cost, out issue)) return false;
            if (!transit.TryAddConsist(routeId, locomotive, cars, out consistId, out issue)) return false;
            TrySpend(cost);
            return true;
        }

        public bool TrySellTrainConsist(TransitSystemV2 transit, SavedId consistId, out int refund)
        {
            refund = 0;
            if (transit == null || !transit.TrySellConsist(consistId, out refund)) return false;
            if (refund > 0) _buildings.ApplyOperatingResult(refund);
            return true;
        }

        internal bool TryBuildTransitRoute(TransitSystemV2 transit, TransitModeV2 mode, IReadOnlyList<SavedId> stops,
            string name, out Func<bool> undo) => TryBuildTransitRoute(transit, mode, stops, name, out undo, out _);

        internal bool TryBuildTransitRoute(TransitSystemV2 transit, TransitModeV2 mode, IReadOnlyList<SavedId> stops,
            string name, out Func<bool> undo, out Func<bool> redo)
        {
            undo = redo = null;
            if (stops == null) return false;
            int price = TransitSystemV2.RouteCost(mode, stops.Count);
            if (price > AvailableFunds || !transit.TryCreateRoute(mode, stops, name, out var route)) return false;
            var savedStops = new SavedId[stops.Count];
            for (int i = 0; i < savedStops.Length; i++) savedStops[i] = stops[i];
            (undo, redo) = Charge(price, () => transit.RemoveRoute(route),
                () =>
                {
                    if (!transit.TryCreateRoute(mode, savedStops, name, out var restored)) return false;
                    route = restored;
                    return true;
                });
            return true;
        }

        internal (Func<bool> Undo, Func<bool> Redo) Charge(int price, Func<bool> undo, Func<bool> redo)
        {
            TrySpend(price);
            return (() =>
            {
                if (!undo()) return false;
                _buildings.ApplyOperatingResult(price);
                _roadCapex -= price;
                return true;
            }, () =>
            {
                if (AvailableFunds < price || !redo()) return false;
                return TrySpend(price);
            });
        }

        internal int QuoteRoadDemolitionRefund(in RoadEdge edge) => Sandbox
            ? 0 : (int)Math.Ceiling(edge.Length * RoadProfile.Get(edge).CostPerMeter) / 2;

        internal int QuoteBusStopDemolitionRefund() => Sandbox ? 0 : TransitSystemV2.StopCost / 2;

        internal bool CanApplyDemolitionCredit(int amount) =>
            (long)Money + amount is >= int.MinValue and <= int.MaxValue;

        internal (Func<bool> Undo, Func<bool> Redo) CreditDemolitionRefund(int refund, Func<bool> undo, Func<bool> redo)
        {
            if (refund == 0) return (undo, redo);
            Apply(refund);
            return (() => Change(undo, -refund), () => Change(redo, refund));

            void Apply(int amount)
            {
                _buildings.ApplyOperatingResult(amount);
                _roadCapex -= amount;
            }

            bool Change(Func<bool> edit, int amount)
            {
                if (!CanApplyDemolitionCredit(amount) || !edit()) return false;
                Apply(amount);
                return true;
            }
        }

        internal FarmLogisticsV2 FarmLogistics { get; set; }
        internal FreightLogisticsV2 FreightLogistics { get; set; }
        internal TransitSystemV2 Transit { get; set; }
        internal TransitOperationsV2 TransitOperations { get; set; }
        private int _pendingRailFares;
        private readonly Dictionary<EntityId, int> _pendingFreeTransitSubsidies = new Dictionary<EntityId, int>();

        internal void RecordFreeTransitSubsidy(EntityId district, int amount)
        {
            if (amount <= 0) return;
            _pendingFreeTransitSubsidies.TryGetValue(district, out int pending);
            _pendingFreeTransitSubsidies[district] = pending + amount;
        }
        private const int MaxParkingIncomePerTick = 50;
        private const int MunicipalParkingFee = 2;
        internal int PendingParkingIncome { get; private set; }

        internal void RecordMunicipalParkingVisit() =>
            PendingParkingIncome = Math.Min(MaxParkingIncomePerTick, PendingParkingIncome + MunicipalParkingFee);

        private int _pendingHeadlessRailFreightExport;
        private int _pendingHeadlessRailFreightCommercial;

        internal void CreditRailFareRevenue(int amount)
        {
            if (amount > 0) _pendingRailFares += amount;
        }

        internal void RecordHeadlessRailFreightDelivery(int units, bool isExport)
        {
            if (units <= 0) return;
            if (isExport) _pendingHeadlessRailFreightExport += units;
            else _pendingHeadlessRailFreightCommercial += units;
        }

        public void Tick() => StepTick();

        private void EnsureSortedIds()
        {
            int version = _buildings.Version;
            if (_sortedIdsVersion == version) return;
            _buildings.CopyIds(_ids);
            _ids.Sort();
            _sortedIdsVersion = version;
        }

        public void StepTick() => StepTick(simulateIncidents: true);

        internal void StepTick(bool simulateIncidents)
        {
            if (IsBankrupt) return;
            long priorDay = GameClock.DayAt(TickCount++);
            if (_buildings.Terrain.Resources is MapResourcesV2 resources) resources.Day = GameClock.DayAt(TickCount);
            bool newDay = priorDay != GameClock.DayAt(TickCount);
            if (newDay)
            {
                EnsureSortedIds();
                ResidentStatistics.FinishDay(priorDay, _ids);
                (_todayMigration, _yesterdayMigration) = (_yesterdayMigration, _todayMigration);
                _todayMigration.Clear();
                YesterdayBirths = TodayBirths;
                YesterdayDeaths = TodayDeaths;
                YesterdayArrivals = TodayArrivals;
                TodayBirths = 0;
                TodayDeaths = 0;
                TodayArrivals = 0;
                HasPreviousMigrationDay = true;
            }
            SyncResidentialBuildings();
            Residents.StepAges(GameClock.DayAt(TickCount), 512, _agedHomes);
            foreach (var home in _agedHomes) ProjectResidence(ref _buildings.GetSimulationRef(home));
            _agedHomes.Clear();
            if (newDay)
            {
                Incidents.NewDay(_ids);
                EnsureSortedIds();
                for (int i = 0; i < _ids.Count; i++)
                {
                    ref var b = ref _buildings.GetSimulationRef(_ids[i]);
                    if (b.Model == BuildingModel.Crematorium) b.DailyProcessed = 0;
                }
            }
            bool periodic = (TickCount - 1) % GrowthInterval == 0;
            bool roadsChanged = _roadVersion != _roads.Version;
            _roadVersion = _roads.Version;
            bool buildingsChanged = _buildingVersion != _buildings.Version;
            RefreshDistricts(buildingsChanged);
            if (roadsChanged)
            {
                _buildings.RefreshStaleRoadAccess(_ids);
                _hasHighwayGate = DetectHighwayMapGate();
            }
            bool refreshFields = periodic || buildingsChanged || roadsChanged;
            if (refreshFields)
            {
                Traffic.Compute();
                Fields.RefreshPollution(_roads, _buildings, _districts, FestivalStageLive);
            }
            RefreshUtilities();
            if (refreshFields)
            {
                // Treatment power is the only pollution input utilities can change here.
                if (Fields.TreatmentPowerChanged(_buildings))
                {
                    Fields.RefreshPollution(_roads, _buildings, _districts, FestivalStageLive);
                    RefreshUtilities();
                }
                Fields.RefreshLand(_buildings, Transit);
            }
            Services.Refresh(_buildings, _districts, GlobalPolicies);
            Disasters.RefreshShelters(_buildings);
            if (simulateIncidents)
            {
                Incidents.Evaluate(_ids, Population);
                if (Incidents.Dispatch == null) Incidents.Step(GameClock.TickSeconds);
            }
            bool housingTick = TickCount % HousingRules.HousingInterval == 0;
            SimulateEconomy(housingTick, newDay, simulateIncidents);
            _dayTrafficFlowSum += EffectiveTrafficFlowPercent;
            _dayTrafficFlowTicks++;
            if (newDay)
            {
                int avgTrafficFlow = _dayTrafficFlowTicks > 0
                    ? (int)((_dayTrafficFlowSum + _dayTrafficFlowTicks / 2) / _dayTrafficFlowTicks)
                    : EffectiveTrafficFlowPercent;
                DailyHistory.Record(new DailyHistorySampleV2
                {
                    Day = priorDay,
                    Population = Population,
                    ResidentialDemand = ResidentialDemand,
                    Funds = Money,
                    NetIncome = Budget.Net,
                    TrafficFlowPercent = Math.Clamp(avgTrafficFlow, 0, 100)
                });
                _dayTrafficFlowSum = 0;
                _dayTrafficFlowTicks = 0;
            }
            TicksInDebt = !Sandbox && Money < 0 ? TicksInDebt + 1 : 0;
            // Evaluate after the first move-in cycle of the day so midnight deaths do not bias small homes.
            if (housingTick && !IsBankrupt && GameClock.DayAt(TickCount - HousingRules.HousingInterval) != GameClock.DayAt(TickCount))
                GrowResidentialBuildings();
            if (periodic && !IsBankrupt) Grow();
            Events.Step(TickCount, Population);
            Disasters.Step(TickCount, Population, Events.ActiveEvent, _buildings, _buildings.Terrain);
            Scenario.Step(this);
        }

        private void RefreshUtilities() =>
            Utilities.RefreshUtilities(Hour, GlobalPolicies, Events.PowerDemandMultiplier, Events.WaterDemandMultiplier);

        private void RefreshDistricts(bool buildingsChanged)
        {
            int districtsVersion = _districts?.Version ?? 0;
            if (!buildingsChanged && districtsVersion == _districtVersion) return;
            _buildingVersion = _buildings.Version;
            _districtVersion = districtsVersion;
            ResidentStatistics.RefreshDistricts();
            for (int i = 0; i < _ids.Count; i++)
            {
                ref var b = ref _buildings.GetSimulationRef(_ids[i]);
                BuildingManagerV2.RefreshDistrict(ref b, _districts);
            }
        }

        // Early-game relief tapers linearly to zero at 500 residents so mid/late-game budgets keep their full challenge.
        private const int StarterReliefPopulation = 500;
        private const int StarterUtilityUpkeepFloorPercent = 65;
        private const int StarterRoadUpkeepFloorPercent = 65;
        private const int StarterLandTaxBonus = 20;
        private const int MunicipalTaxSharePercent = 18;
        private const int StarterTaxSharePercent = 85;

        private static int UtilityFee(long delivered, int unitPriceCents, int upkeep, int percent)
        {
            // At the standard tariff, high utilization recovers at most 75% of upkeep.
            long baseCents = Math.Min(delivered * unitPriceCents, (long)upkeep * 75);
            long fee = (baseCents * percent + 5000) / 10000;
            // Keep the remaining 15% available to the separate export market. Raising
            // upkeep alone cannot create a net profit, even at the maximum tariff.
            return (int)Math.Min(fee, (long)upkeep * 85 / 100);
        }

        private void AddServiceIncome(ref BudgetReport budget)
        {
            budget.PowerFeeIncome = UtilityFee(Utilities.ServedPowerKw, 16, budget.Power, PowerFeePercent);
            budget.WaterFeeIncome = UtilityFee(Utilities.ServedWaterM3h + Utilities.ServedSewageM3h, 65,
                budget.WaterAndSewage, WaterFeePercent);

            if (_hasHighwayGate && Population > 0)
            {
                // Reserve capacity for local loads first. Export rates and revenue stay below domestic upkeep.
                if (Utilities.ServedPowerKw > 0)
                {
                    long surplus = Math.Max(0L, Utilities.SurplusPowerKw -
                        (Utilities.PowerDemandKw - Utilities.ServedPowerKw) - Utilities.PowerDemandKw / 10);
                    budget.UtilityExportIncome += (int)Math.Min(Math.Min(60L, (long)budget.Power * 15 / 100), surplus / 60);
                }
                if (Utilities.ServedWaterM3h > 0)
                {
                    long surplus = Math.Max(0L, Utilities.SurplusCleanWaterM3h -
                        (Utilities.WaterDemandM3h - Utilities.ServedWaterM3h) - Utilities.WaterDemandM3h / 10);
                    budget.UtilityExportIncome += (int)Math.Min(Math.Min(30L, (long)budget.WaterAndSewage * 15 / 100), surplus / 12);
                }
            }

            const int subsidyEndPopulation = 450, subsidyDays = 7;
            long daysLeft = subsidyDays - GameClock.DayAt(TickCount) + 1;
            int populationLeft = Math.Max(0, subsidyEndPopulation - Math.Max(PeakPopulation, Population));
            if (daysLeft > 0 && Utilities.ServedPowerKw > 0 && Utilities.ServedWaterM3h > 0)
                budget.GovernmentSubsidy = (int)(Math.Min(Population, 150) * populationLeft * daysLeft /
                    (subsidyEndPopulation * subsidyDays));

            budget.ParkingIncome = PendingParkingIncome;
            PendingParkingIncome = 0;
            int income = budget.PowerFeeIncome + budget.WaterFeeIncome + budget.UtilityExportIncome + budget.GovernmentSubsidy + budget.ParkingIncome;
            if (income != 0) Book(default, income);
        }

        private void SimulateEconomy(bool migrate, bool newDay, bool simulateIncidents)
        {
            int currentPopulation = Population;
            // Use the previous completed tick so every home sees the same demand.
            int arrivalChancePercent = Math.Clamp(100 + 2 * ResidentialDemand, 25, 100);
            int vacancyPercent = Math.Max(0, HousingDepartureDemandThreshold - ResidentialDemand) +
                3 * Math.Max(0, VeryLowHousingDemandThreshold - ResidentialDemand);
            int housingOccupancyPercent = 100 - Math.Min(75, vacancyPercent);
            bool lowHousingDemand = ResidentialDemand < HousingDepartureDemandThreshold;
            bool hasDeathcare = false;
            _airportCenters.Clear();
            for (int i = 0; i < _ids.Count; i++)
            {
                ref var b = ref _buildings.GetSimulationRef(_ids[i]);
                if (BuildingRules.IsDeathcare(b.Model) && !b.ParentBuildingId.IsValid) hasDeathcare = true;
                else if (b.Model == BuildingModel.RegionalAirport && !b.ParentBuildingId.IsValid &&
                    b.NetworkId != 0 && b.Powered && b.Watered && b.Sewered && !b.DirtyWater)
                    _airportCenters.Add(b.Footprint.Center);
            }
            PeakPopulation = Math.Max(PeakPopulation, currentPopulation);
            HasDeathcareFacility = hasDeathcare;
            WaitingForHearse = 0;
            OverdueForHearse = 0;
            bool deathcareActive = currentPopulation >= BuildingRules.DeathcareUnlockPopulation || hasDeathcare;
            long demoCycle = TickCount / HousingRules.HousingInterval;
            // A stride coprime with 100 gives each home the same arrival rate over time.
            long arrivalPhase = demoCycle % 100 * 37;
            bool starterTown = currentPopulation < StarterReliefPopulation;
            int utilityUpkeepPercent = starterTown
                ? StarterUtilityUpkeepFloorPercent + (100 - StarterUtilityUpkeepFloorPercent) * currentPopulation / StarterReliefPopulation
                : 100;
            int roadUpkeepPercent = StarterRoadUpkeepFloorPercent + (100 - StarterRoadUpkeepFloorPercent) *
                Math.Min(PeakPopulation, StarterReliefPopulation) / StarterReliefPopulation;
            int taxSharePercent = MunicipalTaxSharePercent + (StarterTaxSharePercent - MunicipalTaxSharePercent) *
                (StarterReliefPopulation - Math.Min(PeakPopulation, StarterReliefPopulation)) / StarterReliefPopulation;
            int landTaxFloor = starterTown
                ? 50 + StarterLandTaxBonus * (StarterReliefPopulation - currentPopulation) / StarterReliefPopulation
                : 50;
            int publicJobs = 0, retail = 0, industry = 0, vacancies = 0, recycling = 0, officeJobs = 0, freeTransitSubsidy = 0, highTechCost = 0, greenConservationCost = 0, smallBusinessCost = 0;
            int landmarkAttractiveness = 0, parkAttractiveness = 0, tourismDistrictAttractiveness = 0, activeLandmarks = 0, landmarkTicketWeight = 0;
            bool hasSeaConnection = false, hasRailConnection = false;
            _districtNet.Clear();
            HasDistrictAccounts = true;
            UniversityResidents = 0;
            EducatedResidents = 0;
            int residentBudget = 4096, relocationBudget = 256;
            AbandonedBuildings = 0;
            long happiness = 0;
            var budget = new BudgetReport();
            _roads.CopyEdgeIds(_edges);
            for (int eIdx = 0; eIdx < _edges.Count; eIdx++)
            {
                _roads.TryGetEdge(_edges[eIdx], out var edge);
                float rate = RoadProfile.Get(edge).UpkeepPerMeter;
                // Bill by centimetres so floating-point noise at whole metres cannot add a coin.
                int maintenance = (edge.LaneFlags & RoadNetworkV2.StarterRoadFlag) != 0 ? 0
                    : (int)Math.Ceiling(rate * Math.Round(edge.Length, 2) * roadUpkeepPercent / 100);
                budget.Roads += maintenance;
                var midpoint = edge.Curve.Evaluate(.5f);
                EntityId district = default;
                _districts?.TryFindDistrictAt(new Vec2(midpoint.X, midpoint.Z), out district);
                Book(district, -maintenance);
            }
            for (int i = 0; i < Utilities.LineCount; i++)
            {
                var line = Utilities.LineAt(i);
                int maintenance = line.Upkeep;
                if (line.Kind == UtilityLineKind.PowerLine) budget.Power += maintenance;
                else budget.WaterAndSewage += maintenance;
                var midpoint = line.Midpoint();
                EntityId district = default;
                _districts?.TryFindDistrictAt(new Vec2(midpoint.X, midpoint.Z), out district);
                Book(district, -maintenance);
            }
            ActiveAirports = _airportCenters.Count;
            int cityTourismBoost = Math.Min(25, ActiveAirports * AirportCityTourismBoostPerHubPercent);
            AirportTourismBonusPercent = cityTourismBoost;
            float airportCatchmentSq = AirportCatchmentRadius * AirportCatchmentRadius;
            for (int bIdx = 0; bIdx < _ids.Count; bIdx++)
            {
                var id = _ids[bIdx];
                ref var b = ref _buildings.GetSimulationRef(id);
                if (_buildings.IsRuined(in b)) continue;
                var cell = UtilitiesV2.Facts(b);
                var kind = UtilityCatalog.Kind(cell);
                int upkeep = UtilityCatalog.Upkeep(cell, kind == UtilityKind.Power ? BuildingRules.PowerUpkeep(b.Model) : BuildingCatalog.ServiceUpkeep(b.Model));
                if (b.ExtensionKind == BuildingExtensionKind.SchoolWing) upkeep = BuildingRules.SchoolWing(b.Model).Upkeep;
                else if (b.Type == CellType.FarmField) upkeep = 0;
                else if (b.Type == CellType.BuildingPart) upkeep = CampusCatalog.Upkeep(b.ExtensionKind);
                if (kind != UtilityKind.None && utilityUpkeepPercent < 100)
                    upkeep = (upkeep * utilityUpkeepPercent + 50) / 100;
                int slot = FundingSlot(in b, kind);
                if (slot >= 0)
                {
                    int fundingPercent = (IsNightBudgetActive ? _fundingNight : _fundingDay)[slot];
                    if (fundingPercent != DefaultFunding) upkeep = upkeep * fundingPercent / DefaultFunding;
                }
                Book(b.DistrictId, -upkeep);
                if (kind == UtilityKind.Power) budget.Power += upkeep;
                else if (kind is UtilityKind.Water or UtilityKind.Sewage) budget.WaterAndSewage += upkeep;
                else if (kind == UtilityKind.Garbage) budget.Garbage += upkeep;
                else switch (ServiceCatalog.Get(b.Model).Coverage)
                    {
                        case ServiceCoverage.Education: budget.Education += upkeep; break;
                        case ServiceCoverage.Health:
                        case ServiceCoverage.Deathcare: budget.Health += upkeep; break;
                        case ServiceCoverage.Police: budget.Police += upkeep; break;
                        case ServiceCoverage.Fire: budget.Fire += upkeep; break;
                        default:
                            budget.Other += upkeep;
                            if (b.Model == BuildingModel.RegionalAirport) budget.AirportUpkeep += upkeep;
                            if (b.Model == BuildingModel.CargoPort) budget.CargoPortUpkeep += upkeep;
                            break;
                    }
                bool ready = b.NetworkId != 0 && b.Powered && b.Watered && b.Sewered && !b.DirtyWater;
                if (!b.ParentBuildingId.IsValid && !b.Abandoned)
                {
                    if (BuildingRules.IsUniqueLandmark(b.Model))
                    {
                        if (b.NetworkId != 0 && b.Powered)
                        {
                            var lmSpec = BuildingCatalog.Landmark(b.Model);
                            landmarkAttractiveness += lmSpec.Attractiveness;
                            landmarkTicketWeight += lmSpec.TicketValue;
                            activeLandmarks++;
                        }
                    }
                    else
                    {
                        int attr = BuildingCatalog.TouristAttractiveness(b.Model);
                        if (attr > 0 && (ParkCatalog.IsPark(b.Model) || (b.NetworkId != 0 && b.Powered)))
                            parkAttractiveness += attr;
                    }
                    if (b.NetworkId != 0 && b.Powered)
                    {
                        if (b.Model is BuildingModel.Harbor or BuildingModel.FerryTerminal or BuildingModel.Marina or BuildingModel.CargoPort)
                            hasSeaConnection = true;
                        else if (BuildingRules.IsRailStation(b.Model))
                            hasRailConnection = true;
                    }
                    if (ready && b.Type == CellType.Commercial && _districts != null && _districts.HasDistricts &&
                        _districts.SpecializationAt(b.DistrictId) == DistrictSpecialization.TourismLeisure)
                    {
                        tourismDistrictAttractiveness += 4;
                    }
                }
                int jobs = ready ? ActiveJobs(b, cell) : 0;
                if (!UtilitiesV2.IsZone(b.Type))
                {
                    if (!b.ParentBuildingId.IsValid && !cell.IsBuildingPart) publicJobs += jobs;
                    continue;
                }
                uint rawPolicy = EffectivePolicyFlagsAt(b.DistrictId);
                var policy = (CityPolicy)rawPolicy;
                var districtPolicy = (DistrictPolicyFlags)rawPolicy;
                if (b.Type == CellType.Residential)
                {
                    bool evacuating = Disasters.ActiveDisaster != CityDisasterKind.None && Disasters.RequiresEvacuation(in b, _buildings.Terrain);
                    if (evacuating && b.ResidentCount > 0) DisplaceResidents(ref b);
                    int homeHappiness = HomeHappiness(b);
                    int capacity = ResidentialCapacity(b);
                    bool hasHealth = (b.Coverage & CoverageV2.Health) != 0;
                    if (migrate)
                    {
                        bool wasAbandoned = b.Abandoned;
                        bool wasOccupied = b.ResidentCount > 0;
                        bool severePollution = Fields.SampleAirPollution(b.Footprint.Center) >= PollutionSeparationRules.SevereAirLimit;
                        // Employment affects migration separately from the condition of the home.
                        // Give existing households more tolerance than new arrivals.
                        int housingHappiness = homeHappiness + UnemploymentHappinessPenalty - Assignments.HousingPressure(b.Id) / 25;
                        bool habitable = ready && !severePollution && !evacuating;
                        bool fewJobs = UnemploymentPercent >= SevereUnemploymentPercent;
                        uint houseHash = HousingRules.BuildingHash(b.Id.Index);
                        uint phase = houseHash % 24u;
                        if (habitable && housingHappiness >= HousingStayHappiness)
                        {
                            bool tracksLowDemand = lowHousingDemand && !fewJobs && wasOccupied && !wasAbandoned;
                            // In an occupied, habitable home the saved counter tracks vacancy pressure.
                            int lowDemandCycles = tracksLowDemand && b.HousingStress == 0 ? b.AbandonmentCounter : 0;
                            b.HousingStress = 0;
                            b.AbandonmentCounter = tracksLowDemand
                                ? (byte)Math.Min(lowDemandCycles + 1, LowDemandDepartureDelayCycles) : (byte)0;
                            bool canMoveIn = !fewJobs && housingHappiness >= HousingMoveInHappiness;
                            if (canMoveIn && b.ResidentCount > capacity && residentBudget > 0)
                            {
                                int departures = Residents.RemoveResidents(b.Id, Math.Min(residentBudget, b.ResidentCount - capacity));
                                residentBudget -= departures;
                                ResidentStatistics.Record(b.DistrictId, departures: departures);
                                ProjectResidence(ref b);
                            }
                            // Round across buildings so small homes also contribute vacancies.
                            int occupancyTarget = (capacity * housingOccupancyPercent + (int)(houseHash % 100)) / 100;
                            if (fewJobs && b.ResidentCount > 0 && residentBudget > 0 && (demoCycle + phase) % UnemploymentDepartureInterval == 0)
                            {
                                residentBudget -= Residents.RemoveResidents(b.Id, 1);
                                ProjectResidence(ref b);
                                RecordMigration(b.DistrictId, 0, HousingIssue.Jobs);
                            }
                            else if (lowDemandCycles >= LowDemandDepartureDelayCycles && b.ResidentCount > occupancyTarget && residentBudget > 0 &&
                                (demoCycle + phase) % LowDemandDepartureInterval == 0)
                            {
                                int departures = Math.Min(b.ResidentCount - occupancyTarget, Math.Max(1, capacity / 25));
                                departures = Residents.RemoveResidents(b.Id, Math.Min(departures, residentBudget));
                                residentBudget -= departures;
                                ProjectResidence(ref b);
                                RecordMigration(b.DistrictId, 0, HousingIssue.Demand, departures);
                            }
                            else if (canMoveIn && b.ResidentCount < capacity && residentBudget > 0)
                            {
                                int relocated = Residents.Rehouse(b.Id, Math.Min(capacity - b.ResidentCount, residentBudget), ref relocationBudget);
                                if (relocated > 0)
                                {
                                    residentBudget -= relocated;
                                    ProjectResidence(ref b);
                                    Incidents.TrackRelocatedPatients(ref b);
                                    b.Abandoned = false;
                                }
                                if (b.ResidentCount < occupancyTarget && residentBudget > 0 &&
                                    (arrivalPhase + houseHash) % 100 < arrivalChancePercent)
                                {
                                    int arrivals = starterTown ? Math.Max(4, (capacity + 1) / 2) : Math.Max(2, (capacity + 2) / 3);
                                    arrivals = Math.Min(residentBudget, Math.Min(arrivals, occupancyTarget - b.ResidentCount));
                                    AddArrivals(in b, arrivals, b.ResidentCount + arrivals);
                                    residentBudget -= arrivals;
                                    ProjectResidence(ref b);
                                    b.Abandoned = false;
                                    RecordMigration(b.DistrictId, arrivals, HousingIssue.None);
                                }
                            }
                            if (b.ResidentCount > 0 && CanAdvanceEducation(in b))
                                b.EducationLevel++;
                        }
                        else
                        {
                            if (wasOccupied && b.HousingStress == 0)
                                b.AbandonmentCounter = 0;
                            if (b.HousingStress < byte.MaxValue)
                            {
                                b.HousingStress = (byte)Math.Min(byte.MaxValue, b.HousingStress + (severePollution ? 2 : 1));
                                if (b.HousingStress >= 3 && b.ResidentCount > 0 && residentBudget > 0)
                                {
                                    residentBudget -= Residents.RemoveResidents(b.Id, 1);
                                    ProjectResidence(ref b);
                                    RecordMigration(b.DistrictId, 0, HousingObstacle(b, homeHappiness));
                                }
                            }
                            if (b.ResidentCount == 0 && b.HousingStress >= AbandonmentStressThreshold)
                            {
                                b.AbandonmentCounter = (byte)Math.Min(byte.MaxValue, b.AbandonmentCounter + (severePollution ? 2 : 1));
                                if (b.AbandonmentCounter >= AbandonmentTicksRequired) b.Abandoned = true;
                            }
                        }
                        if (b.Abandoned != wasAbandoned) _buildingVersion = -1;

                        if (b.ResidentCount > 0 && residentBudget > 0)
                        {
                            float air = Fields.SampleAirPollution(b.Footprint.Center);
                            var preAges = b.ResidentAges(hasHealth);
                            int births = HousingRules.ComputeNaturalBirths(
                                b.Model, preAges.Workers, b.ResidentCount, capacity,
                                hasHealth, (b.Coverage & CoverageV2.Education) != 0,
                                homeHappiness, _taxRates[0], ready, air, phase, demoCycle);
                            births = Residents.Births(b.Id, Math.Min(births, residentBudget), demoCycle + phase);
                            if (births > 0)
                            {
                                residentBudget -= births;
                                ProjectResidence(ref b);
                                TodayBirths += births;
                                ResidentStatistics.Record(b.DistrictId, births: births);
                            }

                            int deaths = HousingRules.ComputeNaturalDeaths(
                                preAges.Seniors, b.ResidentCount, hasHealth, b.DirtyWater,
                                air, b.HousingStress, houseHash, demoCycle);
                            deaths = Residents.RemoveResidents(b.Id, Math.Min(deaths, residentBudget), preferSenior: true);
                            if (deaths > 0)
                            {
                                residentBudget -= deaths;
                                ProjectResidence(ref b);
                                TodayDeaths += deaths;
                                ResidentStatistics.Record(b.DistrictId, deaths: deaths);
                                if (deathcareActive)
                                    b.PendingDeceased = (ushort)Math.Min(ushort.MaxValue, b.PendingDeceased + deaths);
                            }
                        }

                        if (b.PendingDeceased > 0)
                        {
                            if (b.DeceasedWaitTicks < byte.MaxValue) b.DeceasedWaitTicks++;
                        }
                        else
                        {
                            b.DeceasedWaitTicks = 0;
                        }
                        if (wasOccupied && b.ResidentCount == 0 && b.HousingStress == 0)
                            b.AbandonmentCounter = 0;
                    }
                    if (b.MildIllnessCount + b.SevereIllnessCount > b.ResidentCount) SyncResidence(ref b);
                    if (b.Abandoned) AbandonedBuildings++;
                    WaitingForHearse += b.PendingDeceased;
                    if (b.HasDeathcareWarning) OverdueForHearse += b.PendingDeceased;
                    if (ready && !b.Abandoned && !evacuating) vacancies += Math.Max(0, capacity - b.ResidentCount);
                    // Shops in mixed-use housing also supply jobs to the city labor market.
                    if (!b.Abandoned && b.Access.IsValid) retail += jobs;
                    Residents.SetHomeHappiness(b.Id, homeHappiness);
                    if (b.EducationLevel >= 3) UniversityResidents += b.ResidentCount;
                    if (b.EducationLevel > 0) EducatedResidents += b.ResidentCount;
                    happiness += (long)homeHappiness * b.ResidentCount;
                }
                else if (b.Type == CellType.Commercial)
                {
                    retail += jobs;
                    if (b.Model == BuildingModel.Office || b.Model == BuildingModel.OfficeTower || b.Model == BuildingModel.VnGradeATower) officeJobs += jobs;
                }
                else industry += jobs;

                if ((policy & CityPolicy.Recycling) != 0)
                {
                    int priorFee = recycling * TaxRules.RecyclingFeePer100Units / 100;
                    recycling += b.Type == CellType.Residential ? (b.ResidentCount + 3) / 4 : (jobs + 2) / 3;
                    Book(b.DistrictId, priorFee - recycling * TaxRules.RecyclingFeePer100Units / 100);
                }
                if ((policy & CityPolicy.HighTechFocus) != 0)
                {
                    int fee = 4 * Math.Max(1, (int)b.Level);
                    highTechCost += fee;
                    Book(b.DistrictId, -fee);
                }
                if ((districtPolicy & DistrictPolicyFlags.GreenConservation) != 0)
                {
                    const int fee = 2;
                    greenConservationCost += fee;
                    Book(b.DistrictId, -fee);
                }
                if ((districtPolicy & DistrictPolicyFlags.SmallBusinessBoost) != 0 && b.Type == CellType.Commercial)
                {
                    const int subsidy = 3;
                    smallBusinessCost += subsidy;
                    Book(b.DistrictId, -subsidy);
                }
            }
            Assignments.Refresh(_ids, populationBatch: migrate);
            int totalJobs = retail + industry + publicJobs;
            int employed = Math.Min(Workers, totalJobs);
            // Model a shared city labor market. Allocate whole workers proportionally, carrying the
            // fractional remainder across lots so small employers still receive their share.
            long hiringRemainder = 0;
            for (int i = 0; i < _ids.Count; i++)
            {
                ref var b = ref _buildings.GetSimulationRef(_ids[i]);
                if (!UtilitiesV2.IsZone(b.Type) || _buildings.IsRuined(in b) || b.Abandoned ||
                    b.NetworkId == 0 || !b.Powered || !b.Watered || !b.Sewered || b.DirtyWater) continue;

                uint rawPolicy = EffectivePolicyFlagsAt(b.DistrictId);
                var policy = (CityPolicy)rawPolicy;
                var districtPolicy = (DistrictPolicyFlags)rawPolicy;
                TaxZone zone = b.Type == CellType.Residential ? TaxZone.Residential :
                    b.Type == CellType.Commercial ? TaxZone.Commercial : TaxZone.Industrial;
                int taxable;
                if (zone == TaxZone.Residential)
                {
                    taxable = b.ResidentCount * 5 / 4;
                }
                else
                {
                    if (employed == 0) continue;
                    int jobs = ActiveJobs(b, UtilitiesV2.Facts(b));
                    long hiringShare = (long)jobs * employed + hiringRemainder;
                    int staffed = (int)(hiringShare / totalJobs);
                    hiringRemainder = hiringShare % totalJobs;
                    taxable = 15 * b.Level * staffed / 8;
                }
                if (zone != TaxZone.Industrial)
                {
                    int landValue = Math.Min(100, (int)Fields.SampleLandValue(b.Footprint.Center) + PolicyLandValueBonus(rawPolicy));
                    int landTax = starterTown ? landTaxFloor + landValue * (150 - landTaxFloor) / 100 : 50 + landValue;
                    taxable = taxable * landTax / 100;
                }
                if (zone != TaxZone.Residential && UnlockPopulation >= BuildingCatalog.UnlockPopulation(BuildingModel.Landfill) &&
                    (b.Coverage & CoverageV2.Garbage) == 0)
                {
                    int garbageKeepPercent = starterTown ? 100 - 20 * currentPopulation / StarterReliefPopulation : 80;
                    taxable = taxable * garbageKeepPercent / 100;
                }
                // The city keeps a share of gross tax. Early towns retain more while their tax base fills in.
                taxable = (taxable * taxSharePercent + 50) / 100;
                int rate = _taxRates[(int)zone], nominal = taxable * TaxRules.EffectiveTaxRate(rate) / 20;
                bool hasIncentive = zone != TaxZone.Residential && (policy & CityPolicy.TaxIncentive) != 0;
                if (hasIncentive) rate = Math.Max(0, rate - TaxRules.TaxIncentivePoints);
                int tax = taxable * TaxRules.EffectiveTaxRate(rate) / 20;
                if (hasIncentive) budget.TaxIncentiveLoss += Math.Max(0, nominal - tax);
                if ((policy & CityPolicy.HighTechFocus) != 0 &&
                    (b.Model == BuildingModel.Office || b.Model == BuildingModel.OfficeTower || b.Model == BuildingModel.VnGradeATower || b.Type == CellType.Industrial))
                    tax = (tax * 115 + 50) / 100;
                if (zone == TaxZone.Industrial && (districtPolicy & DistrictPolicyFlags.BanHeavyTrucks) != 0)
                    tax = (tax * 92 + 50) / 100;
                if (zone == TaxZone.Commercial && (districtPolicy & DistrictPolicyFlags.SmallBusinessBoost) != 0)
                    tax = (tax * 115 + 50) / 100;
                if (_districts != null && _districts.HasDistricts)
                {
                    var spec = _districts.SpecializationAt(b.DistrictId);
                    if (spec == DistrictSpecialization.HighTechIndustry && zone == TaxZone.Industrial)
                    {
                        int mult = b.Model == BuildingModel.VnElectronicsPlant ? 130
                            : b.Model is BuildingModel.VnIndustrialComplex or BuildingModel.VnMechanicalPlant ? 120 : 110;
                        tax = (tax * mult + 50) / 100;
                    }
                    else if (spec == DistrictSpecialization.TourismLeisure && zone == TaxZone.Commercial)
                    {
                        int mult = b.Model is BuildingModel.NightMarket or BuildingModel.VnShophouseRow ? 130
                            : b.Model is BuildingModel.Market or BuildingModel.VnShoppingPlaza or BuildingModel.VnMegaMall or BuildingModel.HighStreet ? 115 : 100;
                        if (mult != 100) tax = (tax * mult + 50) / 100;
                    }
                    else if (spec == DistrictSpecialization.Agriculture &&
                        b.Model == BuildingModel.VnFoodFactory)
                    {
                        tax = (tax * 115 + 50) / 100;
                    }
                }
                if ((b.UpgradeFlags & BuildingUpgradeFlags.EfficiencyOrGlow) != 0)
                    tax = (tax * 120 + 50) / 100;
                if (zone == TaxZone.Commercial && ActiveAirports > 0)
                {
                    int airportBoost = cityTourismBoost;
                    var center = b.Footprint.Center;
                    for (int ai = 0; ai < _airportCenters.Count; ai++)
                    {
                        if (Vec2.DistanceSq(center, _airportCenters[ai]) <= airportCatchmentSq)
                        {
                            airportBoost += AirportLocalCommercialBoostPercent;
                            break;
                        }
                    }
                    tax = (tax * (100 + airportBoost) + 50) / 100;
                }
                if (zone == TaxZone.Commercial && Events.CommercialRevenueMultiplier != 1f)
                    tax = (int)MathF.Round(tax * Events.CommercialRevenueMultiplier);
                if (Disasters.ActiveDisaster != CityDisasterKind.None)
                {
                    float disasterEff = Disasters.BuildingEfficiencyMultiplier(in b, _buildings.Terrain);
                    if (disasterEff < 1f) tax = (int)MathF.Round(tax * disasterEff);
                }
                if (zone == TaxZone.Commercial && (b.CrimeLossTicks > 0 || b.CrimeRisk >= CityIncidentsV2.MinorCrime))
                {
                    int loss = b.CrimeLossTicks > 0 ? 45 : Math.Min(20, 4 + (b.CrimeRisk - 25) * 16 / 40);
                    tax = (tax * (100 - loss) + 50) / 100;
                }
                Book(b.DistrictId, tax);
                if (zone == TaxZone.Residential) budget.ResidentialTax += tax;
                else if (zone == TaxZone.Commercial) budget.CommercialTax += tax;
                else budget.IndustrialTax += tax;
            }
            if (simulateIncidents) IndustryEmploymentShare = industry / (float)Math.Max(1, industry + retail + publicJobs);
            int railUpkeep = 0;
            int freightRailUpkeep = 0;
            if (Transit != null)
            {
                var consists = Transit.Consists;
                for (int i = 0; i < consists.Count; i++)
                {
                    var consist = consists[i];
                    int upkeep = RailStockCatalog.ComputeTrainUpkeep(in consist);
                    if (upkeep <= 0) continue;
                    railUpkeep += upkeep;
                    if (Transit.TryGetRoute(consist.RouteId.Value, out var route) &&
                        route.Mode == (int)TransitModeV2.RailFreight)
                    {
                        freightRailUpkeep += upkeep;
                    }
                }
            }
            if (ActiveAirports > 0)
            {
                int transitEff = GetFundingEfficiencyPercent(BudgetService.Transit);
                int perAirportPax = Math.Min(CityBuildRules.RegionalAirportPassengerCapacity, 60 + Population / 15 + retail / 2);
                AirportPassengers = Math.Max(ActiveAirports * 20, (ActiveAirports * perAirportPax * transitEff + 50) / 100);
                int airportRev = Math.Max(ActiveAirports * 24, (AirportPassengers * 4 + 5) / 10);
                budget.AirportRevenue = airportRev;
                Book(default, airportRev);
            }
            else
            {
                AirportPassengers = 0;
            }
            budget.RailOperations = railUpkeep;
            budget.FreightRailOperations = freightRailUpkeep;
            if (railUpkeep > 0) Book(default, -railUpkeep);
            if (_pendingRailFares > 0)
            {
                budget.RailFares = _pendingRailFares;
                Book(default, _pendingRailFares);
                _pendingRailFares = 0;
            }
            int headlessExport = _pendingHeadlessRailFreightExport;
            int headlessCommercial = _pendingHeadlessRailFreightCommercial;
            _pendingHeadlessRailFreightExport = 0;
            _pendingHeadlessRailFreightCommercial = 0;
            var supply = _supplyChain.Evaluate(_buildings, _ids, FarmLogistics, FreightLogistics, starterTown,
                headlessExport, headlessCommercial, _districts, Fields);
            budget.FarmIncome = supply.FarmExportRevenue;
            budget.CargoExportIncome = supply.GoodsExportRevenue;
            budget.TradeImportCost = supply.ImportCost;
            if (supply.NetTradeBalance != 0) Book(default, supply.NetTradeBalance);
            bool hasTourismAnchor = activeLandmarks > 0 || tourismDistrictAttractiveness > 0 || ActiveAirports > 0;
            int totalAttractiveness = hasTourismAnchor
                ? landmarkAttractiveness + parkAttractiveness + tourismDistrictAttractiveness + ActiveAirports * 20
                : 0;
            int outsideConnections = (_hasHighwayGate ? 1 : 0) + (hasSeaConnection ? 1 : 0) + (hasRailConnection ? 1 : 0) + (ActiveAirports > 0 ? 1 : 0);
            TouristAttractiveness = totalAttractiveness;
            ActiveLandmarkCount = activeLandmarks;
            TourismOutsideConnections = outsideConnections;
            if (totalAttractiveness > 0)
            {
                int connPercent = 50 + (_hasHighwayGate ? 35 : 0) + (hasRailConnection ? 35 : 0) + (hasSeaConnection ? 30 : 0);
                int avgHappy = Population == 0 ? 70 : (int)(happiness / Population);
                int happyPercent = 75 + avgHappy / 2;
                int dailyTourists = (int)((long)totalAttractiveness * 8 * connPercent / 100 * happyPercent / 100);
                DailyTourists = Math.Max(1, dailyTourists);
                int spendPer10Tourists = 3 + Math.Min(12, landmarkTicketWeight) + (tourismDistrictAttractiveness > 0 ? 2 : 0);
                int tourismIncome = Math.Max(1, (int)((long)DailyTourists * spendPer10Tourists / 10));
                if (Events.CommercialRevenueMultiplier != 1f)
                    tourismIncome = Math.Max(1, (int)MathF.Round(tourismIncome * Events.CommercialRevenueMultiplier));
                budget.TourismIncome = tourismIncome;
                Book(default, tourismIncome);
            }
            else
            {
                DailyTourists = 0;
            }
            AddServiceIncome(ref budget);
            int outsidePowerCost = Utilities.OutsidePowerCost, outsideWaterCost = Utilities.OutsideWaterCost;
            budget.Power += outsidePowerCost;
            budget.WaterAndSewage += outsideWaterCost;
            if (outsidePowerCost + outsideWaterCost > 0) Book(default, -outsidePowerCost - outsideWaterCost);
            foreach (var subsidy in _pendingFreeTransitSubsidies)
            {
                freeTransitSubsidy += subsidy.Value;
                Book(subsidy.Key, -subsidy.Value);
            }
            _pendingFreeTransitSubsidies.Clear();
            budget.Policies = recycling * TaxRules.RecyclingFeePer100Units / 100 + freeTransitSubsidy + highTechCost + greenConservationCost + smallBusinessCost;
            int legacyRepayment = Math.Min(_legacyLoanBalance, LoanRepayment);
            if (legacyRepayment > 0)
            {
                _legacyLoanBalance -= legacyRepayment;
            }
            int bankRepayment = 0;
            if (newDay)
            {
                for (int i = 0; i < _bankLoans.Length; i++)
                {
                    if (_bankLoans[i].IsActive)
                        bankRepayment += _bankLoans[i].ApplyDailyRepayment();
                }
            }
            int totalRepayment = legacyRepayment + bankRepayment;
            if (totalRepayment > 0)
            {
                budget.Loan = totalRepayment;
                _buildings.ApplyOperatingResult(-totalRepayment);
            }
            _buildings.ApplyOperatingResult(budget.OperatingNet);
            CumulativeOperatingResult += budget.OperatingNet;
            Budget = budget;
            PeakPopulation = Math.Max(PeakPopulation, Population);
            CheckMilestones();
            Happiness = Population == 0 ? 0 : (int)(happiness / Population);
            Jobs = totalJobs;
            int wantedJobs = Workers * 110 / 100 + 20, wantedRetail = wantedJobs * 35 / 100;
            ResidentialDemand = ClampDemand(10 + (totalJobs - Workers) * 100 / Math.Max(40, Workers) - Math.Min(30, vacancies / Math.Max(4, Population / 40)) + TaxShift(0));
            int airportCommercialLift = Math.Min(15, ActiveAirports * 8);
            int tourismCommercialBoost = Math.Min(15, DailyTourists / 80);
            CommercialDemand = ClampDemand(Gap(wantedRetail, retail) + Math.Clamp(Gap(7 + Population * 22 / 100, wantedRetail) / 3, -12, 12) + airportCommercialLift + tourismCommercialBoost + TaxShift(1));
            IndustrialDemand = ClampDemand(Gap(wantedJobs - wantedRetail, industry + publicJobs) + TaxShift(2));
            OfficeJobs = officeJobs;
            OfficeDemand = ComputeOfficeDemand(UniversityResidents, EducatedResidents, officeJobs, TaxShift(1));
        }

        private void CheckMilestones()
        {
            int targetTier = CityMilestoneV2.TierForPopulation(Population);
            if (targetTier <= HighestMilestoneReached) return;
            int totalReward = 0;
            for (int tier = HighestMilestoneReached + 1; tier <= targetTier; tier++)
            {
                int reward = CityMilestoneV2.GetTier(tier).Reward;
                if (reward > 0) totalReward += reward;
            }
            HighestMilestoneReached = targetTier;
            if (totalReward > 0)
            {
                if (!Sandbox)
                {
                    _buildings.ApplyOperatingResult(totalReward);
                    CumulativeOperatingResult += totalReward;
                }
                PendingMilestoneReward += totalReward;
            }
            PendingMilestoneReached = targetTier;
        }

        private int TaxShift(int zone)
        {
            int delta = TaxRules.DefaultTaxRate - _taxRates[zone];
            return delta * (delta < 0 ? TaxRules.DemandPerTaxPointAbove : TaxRules.DemandPerTaxPoint);
        }

        private static int Gap(int wanted, int existing) => (int)((long)(wanted - existing) * 100 / Math.Max(20, wanted));
        private static int ClampDemand(int value) => Math.Clamp(value, -100, 100);

        /// <summary>Offices hire graduates: 60% of university residents plus 15% of other educated residents want office work.</summary>
        internal static int ComputeOfficeDemand(int universityResidents, int educatedResidents, int officeJobs, int taxShift)
        {
            int wanted = universityResidents * 60 / 100 + Math.Max(0, educatedResidents - universityResidents) * 15 / 100;
            if (wanted == 0 && officeJobs == 0) return ClampDemand(taxShift - 10);
            return ClampDemand(Gap(wanted, officeJobs) + taxShift);
        }

        private static int PolicyLandValueBonus(uint rawPolicy)
        {
            if (rawPolicy == 0u) return 0;
            int bonus = 0;
            if (((CityPolicy)rawPolicy & CityPolicy.HighTechFocus) != 0) bonus += 10;
            var districtPolicy = (DistrictPolicyFlags)rawPolicy;
            if ((districtPolicy & DistrictPolicyFlags.BanHeavyTrucks) != 0) bonus += 4;
            if ((districtPolicy & DistrictPolicyFlags.GreenConservation) != 0) bonus += 5;
            if ((districtPolicy & DistrictPolicyFlags.HighRiseBan) != 0) bonus += 5;
            return bonus;
        }

        public float EffectiveLandValue(Vec2 p)
        {
            float value = Fields.SampleLandValue(p);
            uint rawPolicy = EffectivePolicyFlagsAt(p);
            if (rawPolicy != 0u)
            {
                int bonus = PolicyLandValueBonus(rawPolicy);
                if (bonus > 0) return Math.Min(100f, value + bonus);
            }
            return value;
        }

        internal float EffectiveLandValue(in BuildingEntity b)
        {
            float value = Fields.SampleLandValue(b.Footprint.Center);
            uint rawPolicy = EffectivePolicyFlagsAt(b.DistrictId);
            if (rawPolicy != 0u)
            {
                int bonus = PolicyLandValueBonus(rawPolicy);
                if (bonus > 0) return Math.Min(100f, value + bonus);
            }
            return value;
        }

        internal static CoverageV2 UnlockedResidentialServices(int population)
        {
            CoverageV2 services = CoverageV2.None;
            if (population >= BuildingCatalog.UnlockPopulation(BuildingModel.PrimarySchool)) services |= CoverageV2.Education;
            if (population >= BuildingCatalog.UnlockPopulation(BuildingModel.Clinic)) services |= CoverageV2.Health;
            if (population >= BuildingCatalog.UnlockPopulation(BuildingModel.PolicePost)) services |= CoverageV2.Police;
            if (population >= BuildingCatalog.UnlockPopulation(BuildingModel.FireStationSmall)) services |= CoverageV2.Fire;
            return services;
        }

        internal static CoverageV2 MissingResidentialServices(in BuildingEntity home, int unlockPopulation)
        {
            if (home.Type != CellType.Residential || home.ResidentCount == 0) return CoverageV2.None;
            var missing = UnlockedResidentialServices(unlockPopulation) & ~home.Coverage;
            if ((missing & CoverageV2.Education) != 0)
            {
                var ages = home.ResidentAges((home.Coverage & CoverageV2.Health) != 0);
                if (!IsEducationMissing(in home, unlockPopulation, ages.Children > 0))
                    missing &= ~CoverageV2.Education;
            }
            return missing;
        }

        private static bool IsEducationMissing(in BuildingEntity home, int unlockPopulation, bool hasChildren)
        {
            if ((home.Coverage & CoverageV2.Education) != 0) return false;
            // Children in educated households still need primary access.
            var school = hasChildren ? BuildingModel.PrimarySchool : home.EducationLevel switch
            {
                1 => BuildingModel.HighSchool,
                2 => BuildingModel.University,
                _ => BuildingModel.PrimarySchool
            };
            return unlockPopulation >= BuildingCatalog.UnlockPopulation(school);
        }

        internal static int ResidentialServiceWarningCount(int population, int occupiedHomes, int uncoveredHomes) =>
            population > 0 && occupiedHomes > 0 && 4L * uncoveredHomes >= occupiedHomes ? uncoveredHomes : 0;

        private int UnemploymentHappinessPenalty => UnemploymentPercent >= 16
            ? Math.Min(12, (UnemploymentPercent - 12) / 4) : 0;

        internal int FreeTransitHappinessBonus(in BuildingEntity home, DistrictPolicyFlags policy) =>
            (policy & DistrictPolicyFlags.FreePublicTransit) != 0 && home.Type == CellType.Residential &&
            home.Access.IsValid && home.Level > 0 &&
            TransitOperations?.ServesHome(home.DistrictId, new Vec2(home.Position.X, home.Position.Z),
                (GlobalPolicies & CityPolicy.FreePublicTransit) != 0) == true ? 5 : 0;

        internal int HomeHappiness(BuildingEntity b) => HomeHappiness(b, out _);

        internal int HomeHappiness(BuildingEntity b, out HomeHappinessPenalty penalties)
        {
            penalties = HomeHappinessPenalty.None;
            int value = HousingRules.BaseHappiness;
            if (b.HealthPenaltyTicks > 0)
            {
                value -= 6 * b.HealthPenaltyLevel;
                penalties |= HomeHappinessPenalty.Illness;
            }
            if (b.CrimeLossTicks > 0 || b.CrimeRisk >= CityIncidentsV2.MinorCrime)
            {
                value -= b.CrimeLossTicks > 0 ? 12 : Math.Min(8, 2 + (b.CrimeRisk - 25) / 10);
                penalties |= HomeHappinessPenalty.Crime;
            }
            var ages = b.ResidentAges((b.Coverage & CoverageV2.Health) != 0);
            if (ages.Children > 0 && IsEducationMissing(in b, UnlockPopulation, hasChildren: true))
            {
                value -= HousingRules.MissingSchoolPenalty;
                penalties |= HomeHappinessPenalty.Education;
            }
            if (UnlockPopulation >= BuildingCatalog.UnlockPopulation(BuildingModel.Clinic) &&
                ages.Seniors > 0 && (b.Coverage & CoverageV2.Health) == 0)
            {
                value -= HousingRules.MissingHealthcarePenalty;
                penalties |= HomeHappinessPenalty.Healthcare;
            }
            int taxHappiness = TaxRules.ResidentialHappinessAdjustment(_taxRates[0]);
            value += taxHappiness;
            if (taxHappiness < 0) penalties |= HomeHappinessPenalty.Taxes;
            value += ServiceCatalog.Count((ServiceCoverage)((byte)b.Coverage & 15)) * HousingRules.HappinessPerService;
            if ((b.Coverage & CoverageV2.Park) != 0) value += 8;
            value += b.SchoolHappinessBonus;
            if (!b.Powered || !b.Watered || !b.Sewered || b.DirtyWater)
            {
                value -= HousingRules.MissingUtilityPenalty;
                penalties |= HomeHappinessPenalty.Utilities;
            }
            var p = b.Footprint.Center;
            uint rawPolicy = EffectivePolicyFlagsAt(b.DistrictId);
            var districtPolicy = (DistrictPolicyFlags)rawPolicy;
            int land = Math.Min(100, (int)Fields.SampleLandValue(p) + PolicyLandValueBonus(rawPolicy));
            value += (land - 40) / 5;
            if (land <= 35) penalties |= HomeHappinessPenalty.LandValue;
            float air = Fields.SampleAirPollution(p);
            if (air >= PollutionSeparationRules.SevereAirLimit)
            {
                value -= 12;
                penalties |= HomeHappinessPenalty.Pollution;
            }
            float noise = Fields.SampleNoisePollution(p);
            if ((districtPolicy & DistrictPolicyFlags.BanHeavyTrucks) != 0)
            {
                air *= 0.7f;
                noise *= 0.6f;
            }
            if (_districts != null && _districts.HasDistricts &&
                _districts.SpecializationAt(b.DistrictId) == DistrictSpecialization.EcoUrban)
            {
                air *= 0.75f;
                noise *= 0.75f;
                value += 6;
            }
            value -= (int)(air + noise) / 8;
            if (air + noise >= 8) penalties |= HomeHappinessPenalty.Pollution;
            value += FreeTransitHappinessBonus(in b, districtPolicy);
            if ((districtPolicy & DistrictPolicyFlags.GreenConservation) != 0) value += 5;
            if ((districtPolicy & DistrictPolicyFlags.HighRiseBan) != 0) value += 5;
            if ((b.UpgradeFlags & BuildingUpgradeFlags.EfficiencyOrGlow) != 0) value += 6;
            if (_buildings.CountExtensions(b.Id, BuildingExtensionKind.CommunityAmenityWing) > 0) value += 4;
            if (b.HasDeathcareWarning)
            {
                value -= Math.Min(12, 3 + b.DeceasedWaitTicks);
                penalties |= HomeHappinessPenalty.Deathcare;
            }
            if (UnemploymentPercent >= 16)
            {
                value -= UnemploymentHappinessPenalty;
                penalties |= HomeHappinessPenalty.Unemployment;
            }
            int traffic = HomeTrafficHappinessDelta(in b);
            value += traffic;
            if (traffic < 0) penalties |= HomeHappinessPenalty.Traffic;
            int funding = ServiceFundingHappinessDelta();
            value += funding;
            if (funding < 0) penalties |= HomeHappinessPenalty.ServiceFunding;
            if (Disasters.ActiveDisaster != CityDisasterKind.None)
            {
                int disaster = Disasters.HappinessPenalty(in b, _buildings.Terrain);
                value += disaster;
                if (disaster < 0) penalties |= HomeHappinessPenalty.Disaster;
            }
            return Math.Clamp(value, 0, 100);
        }

        internal int ServiceFundingHappinessDelta()
        {
            var active = IsNightBudgetActive ? _fundingNight : _fundingDay;
            int sum = 0;
            for (int i = 0; i < active.Length; i++)
                sum += FundingEfficiencyPercent(active[i]) - 100;
            if (sum == 0) return 0;
            if (sum < 0) return Math.Max(-18, (sum - 12) / 25);
            return Math.Min(8, (sum + 12) / 25);
        }

        // Up to 6 houses every 9 s at 1x speed so newly zoned blocks develop promptly.
        internal const int GrowthInterval = 6;
        internal const int MaxPlacementsPerGrowth = 6;
        private readonly int[] _waitingZones = new int[(int)ZoneGrowthReason.Count];

        private (int Roads, int Buildings, int Zones) _reportedZoneVersions = (-1, -1, -1);

        internal void RefreshZoneGrowthAfterEdit()
        {
            if (_reportedZoneVersions == (_roads.Version, _buildings.Version, _zones.Version)) return;
            RefreshZoneGrowthReport(refreshUtilities: true);
        }

        internal int WaitingZones(ZoneGrowthReason reason) => _waitingZones[(int)reason];

        private int ZoneDemand(ZoneCategory category) => category == ZoneCategory.Residential ? ResidentialDemand :
            category == ZoneCategory.Commercial ? Math.Max(CommercialDemand, OfficeDemand) : IndustrialDemand;

        internal bool ResidentialZoneViolation(in ZoneSlot slot, out EntityId blocking, out float required) =>
            PollutionSeparationRules.FindNearestViolation(slot.Footprint.Center, PollutionSeparationRules.FootprintRadius(slot.Footprint),
                BuildingModel.Default, CellType.Residential, _buildings, _districts, out blocking, out required, out _);

        internal ZoneGrowthReason GrowthReason(in ZoneSlot slot)
        {
            if (slot.Category == ZoneCategory.Residential && ResidentialZoneViolation(slot, out _, out _))
                return ZoneGrowthReason.Pollution;
            var issue = Utilities.DevelopmentIssue(slot.EdgeId, slot.Category);
            if (issue != ZoneGrowthReason.Waiting) return issue;
            return ZoneDemand(slot.Category) > 0 ? ZoneGrowthReason.Waiting : ZoneGrowthReason.NoDemand;
        }

        private static readonly InPredicate<ZoneSlot> IsWaitingFrontage = WaitingFrontage;
        private static bool WaitingFrontage(in ZoneSlot slot) => !slot.Blocked && slot.Row == 0 &&
            slot.Category != ZoneCategory.None && !slot.OccupyingBuilding.IsValid;

        internal void RefreshZoneGrowthReport(bool refreshUtilities = false)
        {
            if (refreshUtilities) RefreshUtilities();
            _zones.SyncWithRoadNetwork();
            _zones.CopySlotIds(_slots, IsWaitingFrontage);
            _reportedZoneVersions = (_roads.Version, _buildings.Version, _zones.Version);
            Array.Clear(_waitingZones, 0, _waitingZones.Length);
            foreach (var id in _slots)
                if (_zones.TryGetSlot(id, out var slot))
                    _waitingZones[(int)GrowthReason(slot)]++;
        }

        private static bool CanAdvanceEducation(in BuildingEntity b) => b.EducationLevel switch
        {
            0 => (b.EducationTierMask & ((1 << (int)EducationTierV2.Preschool) | (1 << (int)EducationTierV2.Primary))) != 0,
            1 => (b.EducationTierMask & (1 << (int)EducationTierV2.HighSchool)) != 0,
            2 => (b.EducationTierMask & (1 << (int)EducationTierV2.University)) != 0,
            _ => false
        };

        private BuildingModel SelectOfficeModel(int targetLevel, float landValue, bool highRiseBan)
        {
            if (!highRiseBan && (targetLevel >= 3 || landValue >= 75f) && UniversityResidents >= 40 &&
                UnlockPopulation >= BuildingCatalog.UnlockPopulation(BuildingModel.VnGradeATower))
                return BuildingModel.VnGradeATower;
            if (!highRiseBan && (targetLevel >= 2 || landValue >= 65f) && UniversityResidents > 0 &&
                UnlockPopulation >= BuildingCatalog.UnlockPopulation(BuildingModel.OfficeTower))
                return BuildingModel.OfficeTower;
            return BuildingModel.Office;
        }

        private void Grow()
        {
            int educatedRatioPercent = Population > 0 ? EducatedResidents * 100 / Population : 0;
            bool hasCityFreightHub = SupplyChain.HasPortOrRailTradeHub;
            bool hasLogisticsCenter = false;
            if (!hasCityFreightHub)
            {
                for (int i = 0; i < _ids.Count; i++)
                {
                    ref var b = ref _buildings.GetSimulationRef(_ids[i]);
                    if (!b.ParentBuildingId.IsValid && b.Model == BuildingModel.VnLogisticsCenter &&
                        b.NetworkId != 0 && b.Powered && b.Watered && b.Sewered && !b.DirtyWater)
                    {
                        hasLogisticsCenter = true;
                        break;
                    }
                }
            }
            bool officePressure = OfficeDemand > 0 && (OfficeDemand >= CommercialDemand || OfficeDemand >= 25);
            bool highEduCity = UniversityResidents > 0 || educatedRatioPercent >= 40;

            foreach (var id in _ids)
            {
                ref var b = ref _buildings.GetSimulationRef(id);
                if (b.ParentBuildingId.IsValid || b.NetworkId == 0 || !b.Powered || !b.Watered || !b.Sewered || b.DirtyWater) continue;
                bool highRiseBan = (EffectivePolicyFlagsAt(b.DistrictId) & (uint)DistrictPolicyFlags.HighRiseBan) != 0;
                if (b.Type == CellType.Commercial && b.OwnerParcel.IsValid)
                {
                    int maxCommercialLevel = highRiseBan ? 2 : BuildingManagerV2.MaxVietnamZonedLevel;
                    if (b.Level >= maxCommercialLevel) continue;
                    float landVal = EffectiveLandValue(b);
                    int minLand = b.Level == 1 ? 45 : 62;
                    if (landVal < minLand || b.Coverage == CoverageV2.None) continue;
                    bool preferOffice = officePressure && highEduCity && landVal >= 55f;
                    float chance = preferOffice ? .20f : .12f;
                    if (NextRandom() < chance)
                    {
                        if (preferOffice)
                            _buildings.UpgradeCommercialToOffice(ref b, SelectOfficeModel(b.Level + 1, landVal, highRiseBan));
                        else
                            _buildings.Upgrade(ref b);
                    }
                    continue;
                }
                if (b.Type == CellType.Industrial)
                {
                    if (b.Level >= BuildingManagerV2.MaxVietnamZonedLevel) continue;
                    if (b.IsSmallIndustrialWorkshop)
                    {
                        float minWorkshopLand = b.Level == 1 ? 25f : 32f;
                        if (!b.Abandoned && EffectiveLandValue(b) >= minWorkshopLand && NextRandom() < .20f)
                            _buildings.Upgrade(ref b);
                        continue;
                    }
                    bool hasFreight = hasCityFreightHub || hasLogisticsCenter ||
                        _buildings.CountExtensions(b.Id, BuildingExtensionKind.LogisticsYard) > 0;
                    if (!hasFreight) continue;
                    int minEduRatio = b.Level == 1 ? 25 : 50;
                    float minLand = b.Level == 1 ? 30f : 48f;
                    if (educatedRatioPercent < minEduRatio || EffectiveLandValue(b) < minLand) continue;
                    if (NextRandom() < .20f) _buildings.Upgrade(ref b);
                    continue;
                }
            }
            _zones.SyncWithRoadNetwork();
            // The copy visits only waiting frontages in stable entity order.
            _zones.CopySlotIds(_slots, IsWaitingFrontage);
            int placed = 0;
            foreach (var id in _slots)
            {
                if (!_zones.TryGetSlot(id, out var slot) || !WaitingFrontage(slot)) continue;
                if (slot.Category == ZoneCategory.Residential && ResidentialZoneViolation(slot, out _, out _)) continue;
                int demand = ZoneDemand(slot.Category);
                if (demand <= 0 ||
                    (slot.Density != ZoneDensity.AutomaticResidential && NextRandom() >= demand / 100f) ||
                    !Utilities.HasDevelopmentHeadroom(slot.EdgeId, slot.Category)) continue;
                if (TryDevelopSlot(slot) && ++placed >= MaxPlacementsPerGrowth) break;
            }
            RefreshZoneGrowthReport();
        }

        private bool TryDevelopSlot(in ZoneSlot slot)
        {
            if (slot.Category == ZoneCategory.Residential)
            {
                if (slot.Density == ZoneDensity.AutomaticResidential) return TryDevelopAutomaticHousing(slot);
                if (slot.Density == ZoneDensity.High) return TryDevelopUrbanApartment(slot);
                if (slot.Density == ZoneDensity.Medium)
                    return _buildings.TryDevelopTubeHouse(slot, 1, out _);
                if (slot.Density == ZoneDensity.Low)
                {
                    byte widthCells = (byte)(BuildingManagerV2.RuralHomeMinWidthCells +
                        (int)(NextRandom() * (BuildingManagerV2.RuralHomeMaxWidthCells - BuildingManagerV2.RuralHomeMinWidthCells + 1)));
                    return _buildings.TryDevelopRuralHome(slot, widthCells, out _);
                }
            }
            if (slot.Category == ZoneCategory.Commercial) return TryDevelopCommercial(slot);
            if (slot.Category == ZoneCategory.Industrial)
                return slot.Density == ZoneDensity.Low
                    ? _buildings.TryDevelopSmallIndustrial(slot, (int)(NextRandom() * 9))
                    : _buildings.TryDevelopIndustrialCampus(slot, (int)(NextRandom() * 3), UnlockPopulation);
            return _buildings.TryDevelop(slot, out _);
        }

        private static readonly BuildingModel[] LowCommercialModels =
            { BuildingModel.NightMarket, BuildingModel.VnWholesaleMarket, BuildingModel.VnShophouseRow };
        private static readonly BuildingModel[] MediumCommercialModels =
            { BuildingModel.VnSupermarket, BuildingModel.VnShoppingPlaza, BuildingModel.VnMegaMall };
        private static readonly BuildingModel[] HighCommercialModels =
            { BuildingModel.VnGradeATower, BuildingModel.VnShoppingPlaza, BuildingModel.VnMegaMall };

        private bool TryDevelopCommercial(in ZoneSlot slot)
        {
            float landValue = EffectiveLandValue(slot.Footprint.Center);
            bool highRiseBan = (EffectivePolicyFlagsAt(slot.Footprint.Center) & (uint)DistrictPolicyFlags.HighRiseBan) != 0;
            bool wantsOffice = OfficeDemand > 0 && (OfficeDemand >= CommercialDemand || OfficeDemand >= 25);
            bool hasEducation = UniversityResidents > 0 || Population > 0 && EducatedResidents * 100L >= Population * 40L;
            if (slot.Density == ZoneDensity.Low && wantsOffice && hasEducation && landValue >= 50f &&
                UnlockPopulation >= BuildingCatalog.UnlockPopulation(BuildingModel.Office) &&
                _buildings.TryDevelopCommercialModel(slot, BuildingModel.Office, out _)) return true;
            var models = slot.Density == ZoneDensity.High ? HighCommercialModels :
                slot.Density == ZoneDensity.Medium ? MediumCommercialModels : LowCommercialModels;
            int first = (int)(NextRandom() * models.Length);
            for (int i = 0; i < models.Length; i++)
            {
                var model = models[(first + i) % models.Length];
                bool office = model == BuildingModel.VnGradeATower;
                if (office ? !wantsOffice || !hasEducation || highRiseBan : CommercialDemand <= 0) continue;
                if (UnlockPopulation < BuildingCatalog.UnlockPopulation(model) ||
                    landValue < BuildingCatalog.MinLandValue(BuildingCatalog.DensityOf(model))) continue;
                if (_buildings.TryDevelopCommercialModel(slot, model, out _)) return true;
            }
            return slot.Density == ZoneDensity.Low && CommercialDemand > 0 &&
                _buildings.TryDevelopCommercialModel(slot, BuildingModel.Market, out _);
        }

        private void GrowResidentialBuildings()
        {
            if (DailyHistory.Count < 2) return;
            int demand = Math.Min(DailyHistory.Latest.ResidentialDemand, DailyHistory[DailyHistory.Count - 2].ResidentialDemand);
            foreach (var id in _ids)
                TryAdvanceResidentialLevel(id, demand);
        }

        internal bool TryAdvanceResidentialLevel(EntityId id, int sustainedDemand)
        {
            if (!_buildings.TryGet(id, out var home) || ResidentialUpgradeEligibility(home, sustainedDemand) != ResidentialUpgradeIssue.None ||
                !Utilities.HasResidentialHeadroom(home, upgrade: true, reserve: true)) return false;
            _buildings.Upgrade(ref _buildings.GetSimulationRef(id));
            return true;
        }

        private int ResidentialCapacity(in BuildingEntity home)
        {
            int baseCapacity = HousingRules.Capacity(UtilitiesV2.Facts(home));
            int annexes = _buildings.CountExtensions(home.Id, BuildingExtensionKind.ResidentialTowerAnnex);
            return (baseCapacity * (100 + 35 * annexes) + 50) / 100;
        }

        private ResidentialUpgradeIssue ResidentialUpgradeEligibility(in BuildingEntity home, int? sustainedDemand)
        {
            if (home.Type != CellType.Residential || home.Level < 1 || home.ParentBuildingId.IsValid)
                return ResidentialUpgradeIssue.NotHome;
            if (home.Level >= 3) return ResidentialUpgradeIssue.MaxLevel;
            if (Fields.SampleAirPollution(home.Footprint.Center) >= PollutionSeparationRules.UpgradeAirLimit)
                return ResidentialUpgradeIssue.Pollution;
            if (!home.Access.IsValid || !_roads.TryGetEdge(home.Access.EdgeId, out _)) return ResidentialUpgradeIssue.Road;
            if (home.Level == 2 && (EffectivePolicyFlagsAt(home.Footprint.Center) & (uint)DistrictPolicyFlags.HighRiseBan) != 0)
                return ResidentialUpgradeIssue.District;
            if (!home.Powered || !home.Watered || !home.Sewered || home.DirtyWater) return ResidentialUpgradeIssue.Utilities;
            bool firstUpgrade = home.Level == 1;
            int requiredOccupancy = sustainedDemand.HasValue ? (firstUpgrade ? 85 : 95) : (firstUpgrade ? 60 : 75);
            int capacity = ResidentialCapacity(home);
            if (capacity <= 0 || home.ResidentCount * 100 < capacity * requiredOccupancy) return ResidentialUpgradeIssue.Occupancy;
            if (HomeHappiness(home) < (firstUpgrade ? 65 : 75)) return ResidentialUpgradeIssue.Happiness;
            if (sustainedDemand.HasValue && sustainedDemand.Value < (firstUpgrade ? 50 : 65)) return ResidentialUpgradeIssue.Demand;
            return ResidentialUpgradeIssue.None;
        }

        internal ResidentialUpgradeIssue QuoteResidentialUpgrade(EntityId id, out byte nextLevel, out int cost, out int addedResidents)
        {
            nextLevel = 0;
            cost = addedResidents = 0;
            if (!_buildings.TryGet(id, out var home) || home.Type != CellType.Residential)
                return ResidentialUpgradeIssue.NotHome;
            if (home.Level >= 3) return ResidentialUpgradeIssue.MaxLevel;
            if (home.Level < 1) return ResidentialUpgradeIssue.NotHome;
            nextLevel = (byte)(home.Level + 1);
            int baseCost = home.Model == BuildingModel.Default ? BuildingRules.ZoneCost : BuildingCatalog.Get(home.Model).Cost;
            cost = Math.Max(1, BuildingCatalog.LevelScale(baseCost, nextLevel) - BuildingCatalog.LevelScale(baseCost, home.Level));
            int capacity = ResidentialCapacity(home);
            var next = home;
            next.Level = nextLevel;
            addedResidents = ResidentialCapacity(next) - capacity;
            var eligibility = ResidentialUpgradeEligibility(home, null);
            if (eligibility != ResidentialUpgradeIssue.None) return eligibility;
            if (!Utilities.HasResidentialHeadroom(home, upgrade: true)) return ResidentialUpgradeIssue.Utilities;
            return cost <= _buildings.AvailableFunds ? ResidentialUpgradeIssue.None : ResidentialUpgradeIssue.Funds;
        }

        internal bool TryUpgradeResidential(EntityId id, byte expectedLevel, out Func<bool> undo, out Func<bool> redo)
        {
            undo = redo = null;
            if (!_buildings.TryGet(id, out var original) || original.Level + 1 != expectedLevel) return false;
            if (!Apply(out int paid)) return false;
            undo = Revert;
            redo = () => Apply(out _);
            return true;

            bool Apply(out int cost)
            {
                RefreshUtilities();
                if (QuoteResidentialUpgrade(id, out var next, out cost, out _) != ResidentialUpgradeIssue.None || next != expectedLevel)
                    return false;
                ref var home = ref _buildings.GetSimulationRef(id);
                if (home.Model != original.Model || !Utilities.HasResidentialHeadroom(home, upgrade: true, reserve: true)) return false;
                _buildings.ApplyResidentialUpgradeCost(cost);
                _buildings.Upgrade(ref home);
                return true;
            }

            bool Revert()
            {
                if (!_buildings.TryGet(id, out var home) || home.Model != original.Model || home.Level != expectedLevel) return false;
                var reverted = home;
                reverted.Level = original.Level;
                if (home.ResidentCount > ResidentialCapacity(reverted)) return false;
                _buildings.ApplyResidentialUpgradeCost(-paid);
                _buildings.RestoreResidentialLevel(ref _buildings.GetSimulationRef(id), original.Level, original.Height);
                RefreshUtilities();
                return true;
            }
        }

        private static readonly BuildingModel[] AutomaticHousingModels =
        {
            BuildingModel.TubeHouse, BuildingModel.Villa, BuildingModel.RowHouse, BuildingModel.Apartment,
            BuildingModel.VnRuralHome, BuildingModel.VnTownhouseRow, BuildingModel.VnMiniApartment,
            BuildingModel.VnSocialHousing, BuildingModel.VnVillaCompound, BuildingModel.VnMidriseCondo,
            BuildingModel.VnLuxuryCondo, BuildingModel.VnMegaUrban
        };

        private static readonly BuildingModel[] UrbanApartmentModels =
        {
            BuildingModel.VnMiniApartment, BuildingModel.VnSocialHousing, BuildingModel.VnMidriseCondo,
            BuildingModel.VnLuxuryCondo, BuildingModel.VnMegaUrban
        };

        internal bool TryDevelopAutomaticHousing(in ZoneSlot slot) =>
            slot.Density == ZoneDensity.AutomaticResidential && TryDevelopResidentialChoice(slot, AutomaticHousingModels);

        internal bool TryDevelopUrbanApartment(in ZoneSlot slot) =>
            slot.Density == ZoneDensity.High && TryDevelopResidentialChoice(slot, UrbanApartmentModels);

        private bool TryDevelopResidentialChoice(in ZoneSlot slot, BuildingModel[] models)
        {
            if (slot.Category != ZoneCategory.Residential || slot.Row != 0 || ResidentialDemand <= 0) return false;

            int bestScore = int.MinValue;
            var bestBuilding = default(BuildingEntity);
            var bestParcel = default(ZoneParcel);
            foreach (var model in models)
            {
                if (UnlockPopulation < BuildingCatalog.UnlockPopulation(model)) continue;
                var size = BuildingManagerV2.ResidentialDevelopmentFootprint(model);
                Consider(model, (byte)size.Width, (byte)size.Depth, slot, ref bestScore, ref bestBuilding, ref bestParcel);
                if (model == BuildingModel.TubeHouse)
                    Consider(model, (byte)size.Width, BuildingManagerV2.TubeHouseMinDepthCells, slot,
                        ref bestScore, ref bestBuilding, ref bestParcel);
            }
            if (bestBuilding.Level == 0 || !Utilities.HasResidentialHeadroom(bestBuilding, upgrade: false, reserve: true)) return false;
            _buildings.CommitParcel(bestBuilding, bestParcel, grows: true);
            return true;
        }

        private void Consider(BuildingModel model, byte width, byte depth, in ZoneSlot slot,
            ref int bestScore, ref BuildingEntity bestBuilding, ref ZoneParcel bestParcel)
        {
            if (!_buildings.TryQuoteResidentialDevelopment(slot, model, width, depth, out var building, out var parcel))
                return;
            // The zoning density belongs to the parcel. Give the building the density of the selected model.
            building.Density = BuildingCatalog.DensityOf(model);
            var point = parcel.Footprint.Center;
            int residents = HousingRules.Capacity(UtilitiesV2.Facts(building));
            float landValue = EffectiveLandValue(point);
            if (residents >= 180 && (ResidentialDemand < 65 || landValue < 45)) return;
            if (building.Density == Density.High &&
                (EffectivePolicyFlagsAt(point) & (uint)DistrictPolicyFlags.HighRiseBan) != 0) return;

            float localQuality = landValue - Fields.SampleNoisePollution(point) * .5f;
            float pressure = Math.Clamp(ResidentialDemand + (localQuality - 45f) / 3f +
                (Population == 0 ? 0 : (Happiness - 60f) / 4f), 0f, 120f);
            int desiredResidents = Math.Max(5, (int)(pressure * pressure * pressure / 850f));
            int score = Math.Min(residents, desiredResidents) - Math.Max(0, residents - desiredResidents) * 2 + width * depth / 8;
            if (score <= bestScore || !Utilities.HasResidentialHeadroom(building, upgrade: false)) return;
            bestScore = score;
            bestBuilding = building;
            bestParcel = parcel;
        }

        private float NextRandom()
        {
            _randomState ^= _randomState << 13;
            _randomState ^= _randomState >> 17;
            _randomState ^= _randomState << 5;
            return (_randomState >> 8) * (1f / 16777216f);
        }
    }
}
