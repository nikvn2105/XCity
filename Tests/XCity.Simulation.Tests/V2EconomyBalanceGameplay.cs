using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    public sealed partial class V2EconomyBalanceBench
    {
        private const int DecisionTick = FullTicks / 2 + 1;
        private const int HealthRecoveryTick = FullTicks * 3 / 4 + 1;

        [Fact]
        public void BusCorridorOptionallyReport()
        {
            if (Environment.GetEnvironmentVariable("XCITY_BALANCE_BENCH") != "1") return;

            string path = Path.Combine(ReportDirectory(), "bus-corridor.csv");
            using var csv = File.CreateText(path);
            csv.AutoFlush = true;
            csv.WriteLine("seed,decision,car_trips,shifted_car_trips,bus_riders,west_load,connector_load,block_load,east_load," +
                "west_bus_metres,connector_bus_metres,block_bus_metres,east_bus_metres," +
                "west_car_metres,connector_car_metres,block_car_metres,east_car_metres,mean_ambient_vehicles,bus_requests,corridor_load");
            foreach (uint seed in Seeds)
            {
                var control = Run(PlayerDecision.Control);
                var bus = Run(PlayerDecision.BusRoute);
                Assert.True(bus.BusCorridorLoad < control.BusCorridorLoad,
                    $"Seed {seed}: corridor load {control.BusCorridorLoad:F5} -> {bus.BusCorridorLoad:F5}");
                Assert.True(bus.BusCorridorCarTrips < control.BusCorridorCarTrips,
                    $"Seed {seed}: car trips {control.BusCorridorCarTrips} -> {bus.BusCorridorCarTrips}");
                Assert.InRange(bus.BusCorridorShifts, 1, Math.Min(bus.BusCorridorRequests, bus.BusRiders));

                V2EconomyBalanceCity Run(PlayerDecision decision)
                {
                    var city = new V2EconomyBalanceCity(BalanceScenario.Expansion, seed, new DistrictManagerV2(512));
                    city.InitializeAuditTransit();
                    for (int tick = 1; tick <= FullTicks; tick++)
                    {
                        if (tick == DecisionTick) city.BeginBusCorridorAudit(decision);
                        if (IsExpansionTick(tick)) city.Expand(tick);
                        city.StepServiceVehicles();
                        city.Economy.Tick();
                        Reconcile(city.Economy, BalanceScenario.Expansion, seed);
                        Assert.False(city.Economy.IsBankrupt);
                    }
                    csv.WriteLine($"{seed},{decision},{city.BusCorridorCsv()}");
                    return city;
                }
            }
            _output.WriteLine($"Bus corridor report: {path}");
        }

        [Fact]
        public void ExpansionPlayerDecisionsOptionallyReport()
        {
            if (Environment.GetEnvironmentVariable("XCITY_BALANCE_BENCH") != "1") return;

            string path = Path.Combine(ReportDirectory(), "gameplay-expansion.csv");
            using var csv = File.CreateText(path);
            csv.WriteLine("seed,decision," + GameplaySample.Header + ",busy_load,quiet_load,busy_home_traffic,tick_us,busy_delay,quiet_delay");
            string recoveryPath = Path.Combine(ReportDirectory(), "health-funding-recovery.csv");
            using var recoveryCsv = File.CreateText(recoveryPath);
            recoveryCsv.WriteLine("seed,decision," + GameplaySample.Header);
            foreach (uint seed in Seeds)
            {
                foreach (var decision in Enum.GetValues<PlayerDecision>())
                {
                    var city = new V2EconomyBalanceCity(BalanceScenario.Expansion, seed, new DistrictManagerV2(512));
                    city.InitializeAuditTransit();
                    var economy = city.Economy;
                    bool restoresFunding = decision == PlayerDecision.HealthFundingRecovery;
                    var sample = restoresFunding ? null : new GameplaySample();
                    var recovery = decision is PlayerDecision.Control or PlayerDecision.HealthFunding50 or PlayerDecision.HealthFundingRecovery
                        ? new GameplaySample() : null;
                    double busyLoad = 0, quietLoad = 0, busyDelay = 0, quietDelay = 0;
                    long tickDuration = 0;
                    for (int tick = 1; tick <= FullTicks; tick++)
                    {
                        if (tick == DecisionTick) city.ApplyDecision(decision);
                        if (restoresFunding && tick == HealthRecoveryTick) city.SetHealthFunding(100);
                        if (IsExpansionTick(tick)) city.Expand(tick);
                        city.StepServiceVehicles();
                        long start = Stopwatch.GetTimestamp();
                        economy.Tick();
                        tickDuration += Stopwatch.GetTimestamp() - start;
                        Assert.Equal(tick, economy.TickCount);
                        Reconcile(economy, BalanceScenario.Expansion, seed);
                        Assert.False(economy.IsBankrupt, $"{seed}, {decision}, tick {tick}");
                        if (tick < DecisionTick) continue;
                        var (busy, quiet) = city.RoadUpgradeMeasurements();
                        busyLoad += busy.TrafficLoad;
                        quietLoad += quiet.TrafficLoad;
                        busyDelay += TrafficCalculationV2.DelayRatio(busy.TrafficLoad);
                        quietDelay += TrafficCalculationV2.DelayRatio(quiet.TrafficLoad);
                        sample?.Add(economy, busy.Id);
                        if (tick >= HealthRecoveryTick) recovery?.Add(economy, busy.Id);
                    }

                    if (decision == PlayerDecision.BusRoute) Assert.True(city.BusRiders > 0, $"Bus had no riders for seed {seed}");
                    if (decision == PlayerDecision.FreePublicTransit)
                    {
                        Assert.Equal(0, sample.PolicyPoints);
                        Assert.Equal(0, sample.TotalPolicyCost);
                    }
                    if (decision == PlayerDecision.FreePublicTransitWithBus)
                    {
                        Assert.True(sample.PolicyPoints > 0, $"No transit happiness for seed {seed}");
                        Assert.Equal(city.BusRiders * TransitSystemV2.DefaultTicketPrice(TransitModeV2.Bus), sample.TotalPolicyCost);
                    }
                    const int samples = FullTicks - DecisionTick + 1;
                    double tickUs = tickDuration * 1_000_000.0 / Stopwatch.Frequency / FullTicks;
                    if (sample != null)
                        csv.WriteLine($"{seed},{decision}," + sample.ToCsv(economy, city.BusRiders, city.BlockedGrowthSites) +
                            FormattableString.Invariant($",{busyLoad / samples:F4},{quietLoad / samples:F4},{sample.BusyHomeTraffic:F4},{tickUs:F2},{busyDelay / samples:F4},{quietDelay / samples:F4}"));
                    if (recovery != null)
                        recoveryCsv.WriteLine($"{seed},{decision}," + recovery.ToCsv(economy, city.BusRiders, city.BlockedGrowthSites));
                }
            }
            _output.WriteLine($"Gameplay report: {path}");
            _output.WriteLine($"Health funding recovery report: {recoveryPath}");
        }

        [Fact]
        public void ExpansionCoverageForecastOptionallyReports()
        {
            if (Environment.GetEnvironmentVariable("XCITY_BALANCE_BENCH") != "1") return;

            string path = Path.Combine(ReportDirectory(), "coverage-preview.csv");
            using var csv = File.CreateText(path);
            csv.WriteLine("seed,site,covered_before,covered_after,predicted_additional,actual_additional");
            foreach (uint seed in Seeds)
            {
                var city = new V2EconomyBalanceCity(BalanceScenario.Expansion, seed, new DistrictManagerV2(512));
                for (int tick = 1; tick < DecisionTick; tick++)
                {
                    if (IsExpansionTick(tick)) city.Expand(tick);
                    city.StepServiceVehicles();
                    city.Economy.Tick();
                }
                city.MeasureCoverageForecast(seed, csv);
            }
            _output.WriteLine($"Coverage forecast report: {path}");
        }

        private sealed class GameplaySample
        {
            private enum Term
            {
                Base, Education, Healthcare, Taxes, Utilities, LandValue, Pollution, Deathcare, Unemployment,
                Traffic, ServiceFunding, Disaster, Illness, Crime, ServiceCoverage, Park, SchoolBonus,
                DistrictPolicy, HomeUpgrade, CommunityAmenity, Clamp
            }

            private static readonly Term[] Terms = Enum.GetValues<Term>();
            private static readonly HomeHappinessPenalty[] Penalties = Enum.GetValues<HomeHappinessPenalty>()
                .Where(p => p != HomeHappinessPenalty.None).ToArray();
            private static readonly CoverageV2[] Coverage = Enum.GetValues<CoverageV2>()
                .Where(c => c != CoverageV2.None).ToArray();

            internal static readonly string Header =
                "happiness_mean,population_end,cash_end,capex_end,flow_mean,raw_flow_mean,jammed_edges_mean,trips_mean,bus_riders,land_mean,home_happiness_mean,blocked_growth_sites,policies_total," +
                string.Join(",", Terms.Select(t => $"points_{t}")) + "," +
                string.Join(",", Penalties.Select(p => $"warning_pct_{p}")) + "," +
                string.Join(",", Coverage.Select(c => $"coverage_pct_{c}")) + ",deathcare_wait_housing_cycles_mean,health_upkeep_mean";

            private readonly List<EntityId> _buildings = new List<EntityId>();
            private readonly long[] _terms = new long[Terms.Length];
            private readonly long[] _warnings = new long[Penalties.Length];
            private readonly long[] _coverage = new long[Coverage.Length];
            private long _ticks, _residentTicks, _happiness, _homeHappiness, _flow, _rawFlow, _jammed, _policies;
            private long _deathcareWait, _waitingResidentTicks, _healthUpkeep;
            private double _trips, _land;
            private long _busyHomeTraffic, _busyResidentTicks;

            internal long PolicyPoints => _terms[(int)Term.DistrictPolicy];
            internal long TotalPolicyCost => _policies;

            internal double BusyHomeTraffic => _busyResidentTicks == 0 ? 0 : (double)_busyHomeTraffic / _busyResidentTicks;

            internal void Add(CityEconomyV2 economy, EntityId busyRoad)
            {
                _ticks++;
                _happiness += economy.Happiness;
                _flow += economy.EffectiveTrafficFlowPercent;
                _rawFlow += economy.Traffic.TrafficFlowPercent;
                _jammed += economy.Traffic.CongestedRoadCount;
                _trips += economy.Traffic.TripsPerTick;
                _healthUpkeep += economy.Budget.Health;
                _policies += economy.Budget.Policies;

                economy.Buildings.CopyIds(_buildings);
                foreach (var id in _buildings)
                {
                    var home = economy.Buildings.GetSimulationRef(id);
                    if (home.Type != CellType.Residential || home.ResidentCount == 0) continue;
                    int residents = home.ResidentCount;
                    _residentTicks += residents;
                    if (home.PendingDeceased > 0)
                    {
                        _waitingResidentTicks += residents;
                        _deathcareWait += (long)residents * home.DeceasedWaitTicks;
                    }
                    float land = economy.EffectiveLandValue(in home);
                    _land += land * residents;
                    int happiness = economy.HomeHappiness(home, out var penalties);
                    _homeHappiness += happiness * residents;
                    int traffic = economy.HomeTrafficHappinessDelta(in home);
                    AddTerms(economy, in home, (int)land, happiness, traffic);
                    if (home.Access.EdgeId == busyRoad)
                    {
                        _busyHomeTraffic += traffic * residents;
                        _busyResidentTicks += residents;
                    }
                    for (int i = 0; i < Penalties.Length; i++)
                        if ((penalties & Penalties[i]) != 0) _warnings[i] += residents;
                    for (int i = 0; i < Coverage.Length; i++)
                        if ((home.Coverage & Coverage[i]) != 0) _coverage[i] += residents;
                }
            }

            // Attribute the current HomeHappiness formula without changing the simulation.
            // Reconcile each sampled home before logging any contributions.
            private void AddTerms(CityEconomyV2 economy, in BuildingEntity home, int land, int happiness, int traffic)
            {
                int total = 0;
                int homeResidents = home.ResidentCount;
                void Add(Term term, int points)
                {
                    _terms[(int)term] += points * homeResidents;
                    total += points;
                }

                Add(Term.Base, HousingRules.BaseHappiness);
                bool educated = (home.Coverage & CoverageV2.Education) != 0;
                bool hasHealth = (home.Coverage & CoverageV2.Health) != 0;
                var ages = HousingRules.DivideAges(home.Model, home.ResidentCount, hasHealth, home.AgeShift);
                if (!educated && ages.Children > 0 && economy.UnlockPopulation >= BuildingCatalog.UnlockPopulation(BuildingModel.PrimarySchool))
                    Add(Term.Education, -HousingRules.MissingSchoolPenalty);
                if (!hasHealth && ages.Seniors > 0 && economy.UnlockPopulation >= BuildingCatalog.UnlockPopulation(BuildingModel.Clinic))
                    Add(Term.Healthcare, -HousingRules.MissingHealthcarePenalty);
                Add(Term.Taxes, TaxRules.ResidentialHappinessAdjustment(economy.ResidentialTaxRate));
                if (!home.Powered || !home.Watered || !home.Sewered || home.DirtyWater)
                    Add(Term.Utilities, -HousingRules.MissingUtilityPenalty);
                Add(Term.LandValue, (land - 40) / 5);

                var policy = (DistrictPolicyFlags)economy.EffectivePolicyFlagsAt(home.DistrictId);
                var position = home.Footprint.Center;
                float air = economy.Fields.SampleAirPollution(position);
                float noise = economy.Fields.SampleNoisePollution(position);
                int severeAir = air >= PollutionSeparationRules.SevereAirLimit ? 12 : 0;
                if ((policy & DistrictPolicyFlags.BanHeavyTrucks) != 0)
                {
                    air *= .7f;
                    noise *= .6f;
                }
                int policyBonus = 0;
                if (economy.Districts?.SpecializationAt(home.DistrictId) == DistrictSpecialization.EcoUrban)
                {
                    air *= .75f;
                    noise *= .75f;
                    policyBonus += 6;
                }
                Add(Term.Pollution, -severeAir - (int)(air + noise) / 8);
                if (home.HasDeathcareWarning)
                    Add(Term.Deathcare, -Math.Min(12, 3 + home.DeceasedWaitTicks));
                if (economy.UnemploymentPercent >= 16)
                    Add(Term.Unemployment, -Math.Min(12, (economy.UnemploymentPercent - 12) / 4));
                Add(Term.Traffic, traffic);
                Add(Term.ServiceFunding, economy.ServiceFundingHappinessDelta());
                if (economy.Disasters.ActiveDisaster != CityDisasterKind.None)
                    Add(Term.Disaster, economy.Disasters.HappinessPenalty(in home, economy.Buildings.Terrain));
                if (home.HealthPenaltyTicks > 0) Add(Term.Illness, -6 * home.HealthPenaltyLevel);
                if (home.CrimeLossTicks > 0 || home.CrimeRisk >= CityIncidentsV2.MinorCrime)
                    Add(Term.Crime, -(home.CrimeLossTicks > 0 ? 12 : Math.Min(8, 2 + (home.CrimeRisk - 25) / 10)));
                Add(Term.ServiceCoverage, ServiceCatalog.Count((ServiceCoverage)((byte)home.Coverage & 15)) * HousingRules.HappinessPerService);
                if ((home.Coverage & CoverageV2.Park) != 0) Add(Term.Park, 8);
                Add(Term.SchoolBonus, home.SchoolHappinessBonus);
                policyBonus += economy.FreeTransitHappinessBonus(in home, policy);
                if ((policy & DistrictPolicyFlags.GreenConservation) != 0) policyBonus += 5;
                if ((policy & DistrictPolicyFlags.HighRiseBan) != 0) policyBonus += 5;
                Add(Term.DistrictPolicy, policyBonus);
                if ((home.UpgradeFlags & BuildingUpgradeFlags.EfficiencyOrGlow) != 0) Add(Term.HomeUpgrade, 6);
                if (economy.Buildings.CountExtensions(home.Id, BuildingExtensionKind.CommunityAmenityWing) > 0)
                    Add(Term.CommunityAmenity, 4);

                int clamped = Math.Clamp(total, 0, 100);
                Assert.True(clamped == happiness, $"Happiness at tick {economy.TickCount}, home {home.Id}: {clamped} vs {happiness}");
                Add(Term.Clamp, clamped - total);
            }

            internal string ToCsv(CityEconomyV2 economy, int busRiders, int blockedGrowthSites)
            {
                Assert.True(_residentTicks > 0);
                var values = new[]
                {
                    (double)_happiness / _ticks, economy.Population, economy.Money, economy.CumulativeCapex,
                    (double)_flow / _ticks, (double)_rawFlow / _ticks, (double)_jammed / _ticks, _trips / _ticks,
                    busRiders, _land / _residentTicks, (double)_homeHappiness / _residentTicks, blockedGrowthSites, _policies
                };
                return string.Join(",", values
                    .Concat(_terms.Select(t => (double)t / _residentTicks))
                    .Concat(_warnings.Select(w => 100.0 * w / _residentTicks))
                    .Concat(_coverage.Select(c => 100.0 * c / _residentTicks))
                    .Append(_waitingResidentTicks == 0 ? 0 : (double)_deathcareWait / _waitingResidentTicks)
                    .Append((double)_healthUpkeep / _ticks)
                    .Select(v => v.ToString("0.####", CultureInfo.InvariantCulture)));
            }
        }
    }

    internal enum PlayerDecision
    {
        Control, BusRoute, MainAvenue, ExtraSchool, ExtraHospital, ExtraPolice, Tax5, Tax15,
        HealthFunding50, HealthFunding150, FreePublicTransit, FreePublicTransitWithBus, HealthFundingRecovery, QuietAvenue
    }

    internal sealed partial class V2EconomyBalanceCity
    {
        private static readonly Vec2 AuditServiceSite = new Vec2(230, 110);

        private RestoredCityV2 _transitCity;
        private TransitOperationsV2 _transitOperations;
        private CitizenSimulationV2 _transitWalkers;
        private AmbientTrafficV2 _auditAmbient;
        private EntityId[] _auditEdges;
        private readonly double[] _auditLoads = new double[4];
        private readonly double[] _auditBusMetres = new double[4], _auditCarMetres = new double[4];
        private long _auditAmbientVehicles;
        private int _auditSamples, _auditPriorCarTrips, _auditPriorBusRequests;

        internal void BeginBusCorridorAudit(PlayerDecision decision)
        {
            ApplyDecision(PlayerDecision.Control);
            if (decision == PlayerDecision.BusRoute) AddAuditBusRoute();
            _auditEdges = new[]
            {
                EdgeBetween(20, MainStreet, Junction, MainStreet),
                EdgeBetween(Junction, MainStreet, Junction, MainStreet - BlockDepth),
                EdgeBetween(Junction, MainStreet - BlockDepth, 20, MainStreet - BlockDepth),
                EdgeBetween(Junction, MainStreet, 480, MainStreet)
            };
            // The audit counts car trips from its own ambient traffic, so rebind once the audited edges exist.
            _fleetRoadVersion = -1;
        }

        internal int BusCorridorCarTrips => _auditPriorCarTrips + _auditAmbient.LocalCarTripsStarted;
        internal int BusCorridorRequests => _auditPriorBusRequests + _auditAmbient.BusTripsRequested;
        // The first three edges are the audited corridor. The east segment is a control.
        internal double BusCorridorLoad => (_auditLoads[0] + _auditLoads[1] + _auditLoads[2]) / (3 * _auditSamples);

        internal string BusCorridorCsv() =>
            $"{BusCorridorCarTrips},{BusCorridorShifts},{BusRiders}," +
            string.Join(",", _auditLoads.Concat(_auditBusMetres).Concat(_auditCarMetres)
                .Append((double)_auditAmbientVehicles).Select(value => (value / _auditSamples).ToString("0.00000", CultureInfo.InvariantCulture))) +
            FormattableString.Invariant($",{BusCorridorRequests},{BusCorridorLoad:F5}");

        internal int BusCorridorShifts => _transitCity.Transit.Routes.Sum(
            route => _transitOperations.RouteCarTripsShiftedToBus(route.Id.Value));

        private void StepBusCorridor(float seconds, int frame)
        {
            if (_auditAmbient == null) return;
            float hours = GameClock.ClockMinutes(GameClock.CycleAt(Economy.TickCount, frame * seconds)) / 60f;
            _auditAmbient.TimeOfDayHours = hours;
            _auditAmbient.SyncTransitDemand(_transitOperations);
            _auditAmbient.Step(seconds);
        }

        private void SampleBusCorridor(int frame)
        {
            if (_auditAmbient == null || frame % 2 == 0) return;
            Economy.Traffic.SyncPhysicalTraffic();
            if (frame % 10 == 1) _transitCity.Lanes.RefreshDynamicCosts(_roads);
            _auditSamples++;
            _auditAmbientVehicles += _auditAmbient.ActiveVehicleCount;
            for (int i = 0; i < _fleet.Count; i++)
            {
                var vehicle = _fleet.GetVehicle(i);
                if (!vehicle.Active || vehicle.Parked || !vehicle.CurrentLane.IsValid || vehicle.CurrentLane.IsConnector) continue;
                var edges = vehicle.Role == VehicleRole.Bus ? _auditBusMetres :
                    vehicle.Role == VehicleRole.Car && !AmbientTrafficV2.IsBicycleVariant(vehicle.VisualVariant) &&
                    !VehicleScaleCatalog.IsResidentScooterVariant(vehicle.VisualVariant) ? _auditCarMetres : null;
                if (edges == null) continue;
                var edgeId = _transitCity.Lanes.EdgeLanes[vehicle.CurrentLane.Index].EdgeId;
                int index = Array.IndexOf(_auditEdges, edgeId);
                if (index >= 0) edges[index] += vehicle.Length + Math.Clamp(vehicle.Length * .35f, 1.5f, 3f);
            }
            for (int i = 0; i < _auditEdges.Length; i++)
                if (_roads.TryGetEdge(_auditEdges[i], out var edge)) _auditLoads[i] += edge.TrafficLoad;
        }

        internal int BusRiders => _transitOperations?.Delivered(TransitModeV2.Bus) ?? 0;
        internal int BlockedGrowthSites { get; private set; }

        private EntityId _busyRoad, _quietRoad;

        internal (RoadEdge Busy, RoadEdge Quiet) RoadUpgradeMeasurements()
        {
            Assert.True(_roads.TryGetEdge(_busyRoad, out var busy));
            Assert.True(_roads.TryGetEdge(_quietRoad, out var quiet));
            return (busy, quiet);
        }

        internal void InitializeAuditTransit()
        {
            // Bind the transit graph at startup. A budget or policy decision must not recreate vehicles.
            _transitCity = new RestoredCityV2(Economy, MapSpec.Classic, new RailNetworkV2(_terrain.WorldSize), null, null, default);
            _transitOperations = new TransitOperationsV2(_transitCity);
        }

        internal void ApplyDecision(PlayerDecision decision)
        {
            const string districtName = "Khu mở rộng";
            var district = Economy.Districts.CreateDistrict(districtName, 0, new[]
            {
                new Vec2(21, 50), new Vec2(244, 50), new Vec2(244, 400), new Vec2(21, 400)
            });
            Assert.True(district.IsValid);
            _busyRoad = EdgeBetween(20, MainStreet, Junction, MainStreet);
            _quietRoad = EdgeBetween(Junction, MainStreet - 3 * BlockDepth, 480, MainStreet - 3 * BlockDepth);
            switch (decision)
            {
                case PlayerDecision.Control: break;
                case PlayerDecision.BusRoute: AddBusRoute(); break;
                case PlayerDecision.MainAvenue:
                    // The east segment retains the expansion scenario's reserved diesel sites.
                case PlayerDecision.QuietAvenue:
                    var road = decision == PlayerDecision.MainAvenue ? _busyRoad : _quietRoad;
                    Assert.True(Economy.TryEditRoad(road, RoadKind.Avenue, 0, out var undo, out var failure), failure.ToString());
                    Assert.NotNull(undo);
                    break;
                case PlayerDecision.ExtraSchool: Place(BuildingModel.PrimarySchool, AuditServiceSite.X, AuditServiceSite.Z); break;
                case PlayerDecision.ExtraHospital: Place(BuildingModel.Hospital, AuditServiceSite.X, AuditServiceSite.Z); break;
                case PlayerDecision.ExtraPolice: Place(BuildingModel.PoliceStation, AuditServiceSite.X, AuditServiceSite.Z); break;
                case PlayerDecision.Tax5: Economy.ResidentialTaxRate = 5; break;
                case PlayerDecision.Tax15: Economy.ResidentialTaxRate = 15; break;
                case PlayerDecision.HealthFunding50:
                case PlayerDecision.HealthFundingRecovery: SetHealthFunding(50); break;
                case PlayerDecision.HealthFunding150: SetHealthFunding(150); break;
                case PlayerDecision.FreePublicTransitWithBus:
                    AddBusRoute();
                    goto case PlayerDecision.FreePublicTransit;
                case PlayerDecision.FreePublicTransit:
                    Assert.True(Economy.Districts.UpdateMetadata(district, districtName, 0, (uint)DistrictPolicyFlags.FreePublicTransit));
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(decision));
            }
        }

        internal void MeasureCoverageForecast(uint seed, TextWriter csv)
        {
            var ids = new List<EntityId>();
            Measure(BuildingModel.PrimarySchool, AuditServiceSite, "school");
            Measure(BuildingModel.Hospital, AuditServiceSite, "hospital");
            Measure(BuildingModel.PoliceStation, AuditServiceSite, "police");

            // The audit city already has full school coverage. Close its existing primary
            // school to measure a separate placement with unmet demand.
            _buildings.CopyIds(ids);
            var existing = Assert.Single(ids, id => _buildings.GetSimulationRef(id).Model == BuildingModel.PrimarySchool);
            Assert.True(_buildings.RemoveBuilding(existing));
            Measure(BuildingModel.PrimarySchool, AuditServiceSite, "school_shortage", requireGain: true);

            void Measure(BuildingModel model, Vec2 site, string label, bool requireGain = false)
            {
                Assert.True(_buildings.TryQuoteManualPlacement(model, site, 0, 1, out var quote), $"{seed}, {label}");
                var kind = ServiceCoverageV2.PlacementForecastKind(model);
                int before = RefreshAndCount(kind);
                int predicted = ServiceCoverageV2.ForecastAdditionalResidents(Economy, quote);
                Assert.True(_buildings.TryPlaceManual(model, site, 0, 1, out var placed));
                int after = RefreshAndCount(kind);
                int actual = after - before;
                Assert.Equal(actual, predicted);
                if (requireGain) Assert.True(actual > 0, $"No new school coverage for seed {seed}");
                csv.WriteLine($"{seed},{label},{before},{after},{predicted},{actual}");
                Assert.True(placed.Undo());
            }

            int RefreshAndCount(CoverageV2 kind)
            {
                Economy.Utilities.RefreshUtilities(Economy.Hour, Economy.GlobalPolicies,
                    Economy.Events.PowerDemandMultiplier, Economy.Events.WaterDemandMultiplier);
                Economy.Services.Refresh(_buildings, Economy.Districts, Economy.GlobalPolicies);
                _buildings.CopyIds(ids);
                return ids.Sum(id =>
                {
                    var b = _buildings.GetSimulationRef(id);
                    return b.Type == CellType.Residential && (b.Coverage & kind) != 0 ? b.ResidentCount : 0;
                });
            }
        }

        internal void SetHealthFunding(int funding)
        {
            Economy.SetFunding(BudgetService.Health, funding, night: false);
            Economy.SetFunding(BudgetService.Health, funding, night: true);
        }

        private EntityId EdgeBetween(int x1, int z1, int x2, int z2)
        {
            EntityId start = NodeAt(x1, z1);
            EntityId end = NodeAt(x2, z2);
            var edges = new List<EntityId>();
            _roads.GetConnectedEdges(start, edges);
            return Assert.Single(edges, id =>
                _roads.TryGetEdge(id, out var edge) && (edge.StartNode == end || edge.EndNode == end));
        }

        private void AddBusRoute()
        {
            var west = EdgeBetween(20, MainStreet, Junction, MainStreet);
            var firstBlock = EdgeBetween(Junction, MainStreet - BlockDepth, 20, MainStreet - BlockDepth);
            var stops = new[]
            {
                _transitCity.Transit.FindOrAddStop(west, 90, 1, out _),
                _transitCity.Transit.FindOrAddStop(firstBlock, 125, 1, out _)
            };
            Assert.True(Economy.TrySpend(stops.Length * TransitSystemV2.StopCost));
            Assert.True(Economy.TryBuildTransitRoute(_transitCity.Transit, TransitModeV2.Bus, stops, "Tuyến khu tây", out _));
        }

        private void AddAuditBusRoute()
        {
            // Connect both residential rows to the junction within walking distance of east-side jobs.
            var west = EdgeBetween(20, MainStreet, Junction, MainStreet);
            var connector = EdgeBetween(Junction, MainStreet, Junction, MainStreet - BlockDepth);
            var firstBlock = EdgeBetween(Junction, MainStreet - BlockDepth, 20, MainStreet - BlockDepth);
            var stops = new[]
            {
                _transitCity.Transit.FindOrAddStop(west, 110, 1, out _),
                _transitCity.Transit.FindOrAddStop(connector, 52, 1, out _),
                _transitCity.Transit.FindOrAddStop(firstBlock, 120, 1, out _)
            };
            Assert.True(Economy.TrySpend(stops.Length * TransitSystemV2.StopCost));
            Assert.True(Economy.TryBuildTransitRoute(_transitCity.Transit, TransitModeV2.Bus, stops, "Tuyến khu tây", out _));
            Assert.True(_transitCity.Transit.TrySetRouteLoop(_transitCity.Transit.Routes.Single().Id.Value, true));
        }

        private void BindAuditTransit()
        {
            if (_transitOperations == null) return;
            _transitWalkers = new CitizenSimulationV2(_transitCity.Lanes, _signals);
            var freight = new FreightLogisticsV2(_buildings, _transitCity.Lanes, _fleet, _transitCity.Rails);
            _transitOperations.BindFleet(_fleet, freight);
            _transitOperations.BindWalkers(_transitWalkers);
            if (_auditEdges != null)
            {
                _auditPriorCarTrips += _auditAmbient?.LocalCarTripsStarted ?? 0;
                _auditPriorBusRequests += _auditAmbient?.BusTripsRequested ?? 0;
                _auditAmbient = new AmbientTrafficV2(_buildings, _transitCity.Lanes, _fleet, maxVehicles: 108);
                Economy.Traffic.BindPhysicalFleet(_transitCity.Lanes, _fleet);
            }
        }

        private void StepAuditTransit(float seconds, int frame)
        {
            if (_transitOperations == null) return;
            _transitOperations.Step(seconds, GameClock.ClockMinutes(GameClock.CycleAt(Economy.TickCount, frame * seconds)));
        }
    }
}
