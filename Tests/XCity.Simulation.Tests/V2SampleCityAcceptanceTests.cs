using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;
using XCity.V2;

namespace XCity.Tests
{
    public sealed class SampleCityAuditAttribute : FactAttribute
    {
        public SampleCityAuditAttribute()
        {
            if (Environment.GetEnvironmentVariable("XCITY_SAMPLE_CITY_AUDIT") != "1")
                Skip = "Set XCITY_SAMPLE_CITY_AUDIT=1 to run this seven-day simulation.";
        }
    }

    public sealed class V2SampleCityAcceptanceTests
    {
        private const int Days = 7;
        private const int FramesPerTick = 15;
        private const float FrameSeconds = GameClock.TickSeconds / FramesPerTick;
        private const CoverageV2 HomeServices = CoverageV2.Education | CoverageV2.Health | CoverageV2.Police |
            CoverageV2.Fire | CoverageV2.Park | CoverageV2.Garbage | CoverageV2.Deathcare;
        private static readonly JsonSerializerOptions SaveFields = new JsonSerializerOptions { IncludeFields = true };
        private static readonly JsonSerializerOptions ReportFields = new JsonSerializerOptions { WriteIndented = true };
        private static readonly string AssetPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "../../../../../Assets/Resources/XCityDemoCityV2.json"));
        private readonly ITestOutputHelper _output;

        public V2SampleCityAcceptanceTests(ITestOutputHelper output) => _output = output;

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PoliceLeaveTheCurbWithoutJumpingAcrossTheMedian(bool reload)
        {
            var snapshot = JsonSerializer.Deserialize<CitySnapshotV2>(File.ReadAllText(AssetPath), SaveFields);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var city));
            var signals = new TrafficSignalSystemV2(city.Roads, city.Lanes);
            var fleet = new VehicleSimulationV2(city.Roads, city.Lanes, signals);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Lanes, fleet);
            var incidents = city.Economy.Incidents;
            incidents.Bind(dispatch);
            var site = new EntityId(405, 1);
            city.Buildings.GetSimulationRef(site).CrimeRisk = 100;
            incidents.Evaluate(new List<EntityId> { site }, city.Economy.Population);
            var call = dispatch.FindResponse(EmergencyServiceV2.Police, site);
            Assert.NotNull(call);
            bool parked = false, restored = false;
            Vec3 last = default, heading = default;
            float speed = 0;
            for (int i = 0; i < 300; i++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                incidents.Step(.1f);
                dispatch.Step(.1f);
                Assert.True(fleet.TryGetVehicle(call.Vehicle, out var car));
                Assert.True(fleet.SampleVehiclePose(call.Vehicle, out var position, out var forward, out _));
                if (parked)
                {
                    Assert.True((position - last).Length <= .1f * Math.Max(speed, car.Speed) + .1f);
                    Assert.True(Vec3.Dot(heading, forward) >= MathF.Cos(MathF.PI / 12));
                    if (reload && !restored && !car.Parked && car.LateralPullOffset is > .5f and < 1.5f)
                    {
                        var saved = dispatch.Capture();
                        fleet = new VehicleSimulationV2(city.Roads, city.Lanes, signals);
                        dispatch = new EmergencyDispatchV2(city.Buildings, city.Lanes, fleet);
                        incidents.Bind(dispatch);
                        dispatch.Restore(saved);
                        call = dispatch.Responses.Single(r => r.Incident == site);
                        restored = true;
                    }
                    if (!car.Parked && car.LateralPullOffset == 0 && car.Speed > 4)
                    {
                        Assert.Equal(reload, restored);
                        return;
                    }
                }
                parked |= car.Parked;
                last = position;
                heading = forward;
                speed = car.Speed;
            }
            Assert.Fail("The police car did not complete its departure.");
        }

        [Fact]
        public void ReusedServiceDistancesMatchAFreshPassWhenDemandAndPowerChange()
        {
            var snapshot = JsonSerializer.Deserialize<CitySnapshotV2>(File.ReadAllText(AssetPath), SaveFields);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var city));
            var services = new ServiceCoverageV2();
            var ids = new List<EntityId>();
            city.Buildings.CopyIds(ids);
            services.Refresh(city.Buildings);
            var home = ids.First(id => city.Buildings.GetSimulationRef(id).Type == CellType.Residential);
            var provider = ids.First(id => services.ServedBy(id) > 0);
            city.Buildings.GetSimulationRef(home).ResidentCount = 31;
            for (int pass = 0; pass < 3; pass++)
            {
                if (pass != 0) city.Buildings.GetSimulationRef(provider).Powered = pass == 2;
                services.Refresh(city.Buildings);
                var coverage = ids.Select(id => city.Buildings.GetSimulationRef(id).Coverage).ToArray();
                var check = new ServiceCoverageV2();
                check.Refresh(city.Buildings);
                Assert.Equal(coverage, ids.Select(id => city.Buildings.GetSimulationRef(id).Coverage).ToArray());
                Assert.Equal(ids.Select(check.ServedBy), ids.Select(services.ServedBy));
                Assert.Equal(check.GarbageCollected, services.GarbageCollected);
            }
        }

        [Fact]
        public void FerryKeepsItsValidatedWaypointsAfterAnUnrelatedRoadChange()
        {
            var snapshot = JsonSerializer.Deserialize<CitySnapshotV2>(File.ReadAllText(AssetPath), SaveFields);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var city));
            var route = city.Transit.Routes.First(r => r.Mode == (int)TransitModeV2.Ferry);
            var berths = new List<HarborDockV2>();
            Assert.True(HarborDockV2.TryPlanFerry(city.Buildings, route.Stops, berths));
            var fleet = new VehicleSimulationV2(city.Roads, city.Lanes, new TrafficSignalSystemV2(city.Roads, city.Lanes));
            var freight = new FreightLogisticsV2(city.Buildings, city.Lanes, fleet, city.Rails);
            freight.ServeFerryRoutes(city.Transit);
            freight.Step(.1f);
            var ferry = freight.Active.First(job => job.IsFerry);
            var reference = new FreightLogisticsV2(city.Buildings, city.Lanes, fleet, city.Rails)
                .SailFerry(berths[0], berths[1]);
            Assert.NotNull(reference.Course);
            Assert.Equal(reference.Course, ferry.Course);
            var version = city.Roads.Version;
            city.Roads.AddNode(new Vec3(3, 0, 3));
            Assert.NotEqual(version, city.Roads.Version);
            long before = GC.GetAllocatedBytesForCurrentThread();
            freight.Step(.1f);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Same(ferry, freight.Active.First(job => job.IsFerry));
            Assert.Equal(reference.Course, ferry.Course);
            // A new course search alone needs two full int grids.
            Assert.True(allocated < 65536, $"Unchanged waterway allocated {allocated} bytes.");
        }

        [Fact]
        public void SampleCityCanSuppressIndustrialAndResidentialFiresOnOneAirRotation()
        {
            var snapshot = JsonSerializer.Deserialize<CitySnapshotV2>(File.ReadAllText(AssetPath), SaveFields);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var city));
            var fleet = new VehicleSimulationV2(city.Roads, city.Lanes,
                new TrafficSignalSystemV2(city.Roads, city.Lanes));
            var incidents = city.Economy.Incidents;
            incidents.Bind(new EmergencyDispatchV2(city.Buildings, city.Lanes, fleet));
            var industry = snapshot.Buildings.First(b => b.Model == BuildingModel.VnIndustrialComplex).Id.Value;
            var housing = snapshot.Buildings.First(b => b.Model == BuildingModel.VnMegaUrban).Id.Value;
            Assert.True(incidents.Ignite(industry));
            Assert.True(incidents.Ignite(housing));
            // Hold traffic still. The same aircraft must finish, return and fly the second leg.
            for (int frame = 0; frame * FrameSeconds <= CityIncidentsV2.FireSeconds; frame++)
                incidents.Step(FrameSeconds);
            foreach (var target in new[] { industry, housing })
            {
                Assert.True(city.Buildings.TryGet(target, out var site));
                Assert.False(site.Collapsed);
                Assert.Equal(0, site.FireRemaining);
            }
        }

        [Fact]
        public void SampleCityCanSuppressIndustrialFireWhileEnginesAreStuck()
        {
            var snapshot = JsonSerializer.Deserialize<CitySnapshotV2>(File.ReadAllText(AssetPath), SaveFields);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var city));
            var fleet = new VehicleSimulationV2(city.Roads, city.Lanes,
                new TrafficSignalSystemV2(city.Roads, city.Lanes));
            var incidents = city.Economy.Incidents;
            incidents.Bind(new EmergencyDispatchV2(city.Buildings, city.Lanes, fleet));
            var target = snapshot.Buildings.First(b => b.Model == BuildingModel.VnIndustrialComplex).Id.Value;
            Assert.True(incidents.Ignite(target));
            // Keep road vehicles stationary for the entire fire deadline.
            for (int frame = 0; frame * FrameSeconds <= CityIncidentsV2.FireSeconds; frame++)
                incidents.Step(FrameSeconds);
            Assert.True(city.Buildings.TryGet(target, out var site));
            Assert.False(site.Collapsed);
            Assert.Equal(0, site.FireRemaining);
        }

        [SampleCityAudit]
        public void AuditSevenDaysWithRoadRailWaterAndPedestrianAgents()
        {
            string json = File.ReadAllText(AssetPath);
            var snapshot = JsonSerializer.Deserialize<CitySnapshotV2>(json, SaveFields);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var city));
            Assert.Equal(RealTerrainCatalog.Revision, city.Terrain.TerrainRevision);
            Assert.Equal("lang-co", city.Terrain.TerrainTileId);
            foreach (var home in snapshot.Buildings.Where(b => b.Type == CellType.Residential))
                Assert.Equal(home.ResidentCount, city.Economy.Residents.AtHome(home.Id.Value));
            string upgraded = JsonSerializer.Serialize(CitySnapshotV2.Capture(city), SaveFields);
            var reloaded = JsonSerializer.Deserialize<CitySnapshotV2>(upgraded, SaveFields);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(reloaded, out var roundTrip));
            Assert.Equal(upgraded, JsonSerializer.Serialize(CitySnapshotV2.Capture(roundTrip), SaveFields));

            var simulation = new SampleRuntime(city);
            int ticks = Days * GameClock.TicksPerDay;
            var elapsed = new double[ticks];
            var days = new List<object>();
            long initialTick = city.Economy.TickCount;
            int initialCash = city.Economy.Money;
            var initial = Inspect(city);
            int cashBeforeLast48 = 0;
            long operatingBeforeLast48 = 0;
            int minPopulation = city.Economy.Population, maxPopulation = minPopulation;
            int minRegisteredResidents = city.Economy.Residents.Count;
            int peakDisplacedResidents = 0;
            var populationLow = InspectPopulation(city.Economy);
            int minCash = initialCash;
            int maxPowerShortage = 0, maxWaterShortage = 0;
            bool bankruptcy = false;
            int peakUnavailableBuildings = 0;
            var uncoveredHomes = new HashSet<string>();
            var incidentSites = new HashSet<string>();
            var missingModels = new HashSet<BuildingModel>();
            var functioningModels = new HashSet<BuildingModel>();
            var buildingIds = new List<EntityId>();
            string reportPath = Environment.GetEnvironmentVariable("XCITY_SAMPLE_CITY_REPORT");
            int lastBusRiders = 0, stalledDays = 0, longestBusStall = 0;
            bool busInDemand = false;

            for (int tick = 0; tick < ticks; tick++)
            {
                if (tick == ticks - 48)
                {
                    cashBeforeLast48 = city.Economy.Money;
                    operatingBeforeLast48 = city.Economy.CumulativeOperatingResult;
                }
                elapsed[tick] = simulation.Tick();
                busInDemand |= simulation.HasBusPassengers();
                if (city.Economy.Population < minPopulation) populationLow = InspectPopulation(city.Economy);
                minPopulation = Math.Min(minPopulation, city.Economy.Population);
                maxPopulation = Math.Max(maxPopulation, city.Economy.Population);
                minRegisteredResidents = Math.Min(minRegisteredResidents, city.Economy.Residents.Count);
                peakDisplacedResidents = Math.Max(peakDisplacedResidents,
                    city.Economy.Residents.Count - city.Economy.Population);
                minCash = Math.Min(minCash, city.Economy.Money);
                maxPowerShortage = Math.Max(maxPowerShortage, city.Economy.Utilities.UnpoweredZones);
                maxWaterShortage = Math.Max(maxWaterShortage, city.Economy.Utilities.UnwateredZones);
                bankruptcy |= city.Economy.IsBankrupt;
                if ((tick + 1) % GameClock.TicksPerDay == 0)
                {
                    city.Buildings.CopyIds(buildingIds);
                    int unavailable = 0;
                    functioningModels.Clear();
                    foreach (var id in buildingIds)
                    {
                        if (!city.Buildings.TryGet(id, out var b) || b.ParentBuildingId.IsValid) continue;
                        if (city.Buildings.IsRuined(in b))
                        {
                            incidentSites.Add($"{b.Model} ({b.Position.X:F0}, {b.Position.Z:F0})");
                            continue;
                        }
                        if (b.Abandoned || b.NetworkId == 0 || !b.Access.IsValid || !b.Powered ||
                            !b.Watered || b.DirtyWater || !b.Sewered) unavailable++;
                        else functioningModels.Add(b.Model);
                        if (b.Type == CellType.Residential && b.ResidentCount > 0 && (b.Coverage & HomeServices) != HomeServices)
                            uncoveredHomes.Add($"{b.Model} ({b.Position.X:F0}, {b.Position.Z:F0}): {HomeServices & ~b.Coverage}");
                    }
                    foreach (var model in Enum.GetValues<BuildingModel>())
                        if (!functioningModels.Contains(model)) missingModels.Add(model);
                    peakUnavailableBuildings = Math.Max(peakUnavailableBuildings, unavailable);
                    int riders = simulation.BusRiders;
                    stalledDays = busInDemand && riders == lastBusRiders ? stalledDays + 1 : 0;
                    longestBusStall = Math.Max(longestBusStall, stalledDays);
                    lastBusRiders = riders;
                    busInDemand = false;
                    days.Add(new { DaysElapsed = days.Count + 1, State = Inspect(city),
                        simulation.Waste.DeliveredLoads, simulation.Deathcare.CompletedPickups,
                        Riders = simulation.TransportCounts() });
                    if (!string.IsNullOrEmpty(reportPath))
                        File.WriteAllText(reportPath + ".progress", JsonSerializer.Serialize(days, ReportFields));
                }
            }

            Assert.Equal(ticks, city.Economy.TickCount - initialTick);
            var final = Inspect(city);
            Array.Sort(elapsed, 64, elapsed.Length - 64);
            int measured = elapsed.Length - 64;
            var result = new
            {
                Opening = initial,
                Days = days,
                Closing = final,
                CityTicks = city.Economy.TickCount - initialTick,
                MinPopulation = minPopulation,
                MaxPopulation = maxPopulation,
                MinRegisteredResidents = minRegisteredResidents,
                PeakDisplacedResidents = peakDisplacedResidents,
                PopulationLow = populationLow,
                MinCash = minCash,
                PeakZonesWithoutPower = maxPowerShortage,
                PeakZonesWithoutWater = maxWaterShortage,
                PeakUnavailableBuildings = peakUnavailableBuildings,
                UncoveredHomes = uncoveredHomes.OrderBy(x => x),
                CollapsedInIncidents = incidentSites.OrderBy(x => x),
                MissingOperatingModels = missingModels.Select(x => x.ToString()).OrderBy(x => x),
                BankruptcyObserved = bankruptcy,
                SnapshotBytes = new FileInfo(AssetPath).Length,
                EconomyTickMs = new
                {
                    P50 = elapsed[64 + (measured - 1) / 2],
                    P95 = elapsed[64 + (int)Math.Ceiling(measured * .95) - 1]
                },
                InitialCash = initialCash,
                FinalCash = city.Economy.Money,
                CashChangeLast48 = city.Economy.Money - cashBeforeLast48,
                OperatingChangeLast48 = city.Economy.CumulativeOperatingResult - operatingBeforeLast48,
                PeakWait = simulation.PeakWait,
                MaxFleet = simulation.MaxFleet,
                Routes = simulation.TransportCounts(),
                Logistics = simulation.LogisticsCounts(),
                RouteStatistics = city.Transit.Routes.Select(r => new { r.Name, Mode = ((TransitModeV2)r.Mode).ToString(),
                    r.LastRidership, r.LastRevenue }),
                SidewalkAudit = AuditSidewalks(city),
                Incidents = AuditIncidents(snapshot)
            };
            string report = JsonSerializer.Serialize(result, ReportFields);
            _output.WriteLine(report);
            if (!string.IsNullOrEmpty(reportPath)) File.WriteAllText(reportPath, report);
            Assert.True(longestBusStall < 2,
                $"Active buses with passengers waiting or onboard delivered nobody for {longestBusStall} consecutive days.");
            Assert.InRange(minPopulation, 10_491, 13_113);
            // The 283 homes hold 12,629 residents at level 1 and 22,184 after automatic upgrades to level 3.
            Assert.InRange(maxPopulation, 10_491, 22_184);
            Assert.True(minCash > 0 && !bankruptcy);
            Assert.Equal(0, maxPowerShortage);
            Assert.Equal(0, maxWaterShortage);
            Assert.Equal(0, peakUnavailableBuildings);
            Assert.Empty(uncoveredHomes);
            Assert.Empty(missingModels);
            Assert.NotEmpty(city.Terrain.Resources.CaptureForest());
            simulation.AssertOperatingTransport();
        }

        private static object InspectPopulation(CityEconomyV2 economy) => new
        {
            economy.TickCount,
            economy.Population,
            RegisteredResidents = economy.Residents.Count,
            DisplacedResidents = economy.Residents.Count - economy.Population,
            economy.ResidentialDemand,
            economy.TodayArrivals,
            economy.TodayBirths,
            economy.TodayDeaths,
            economy.Assignments.LaborForce,
            economy.Assignments.Employed,
            economy.Assignments.JobCapacityTotal,
            Event = economy.Events.ActiveEvent.ToString()
        };

        private static object Inspect(RestoredCityV2 city)
        {
            var ids = new List<EntityId>();
            city.Buildings.CopyIds(ids);
            var buildings = ids.Select(id => { city.Buildings.TryGet(id, out var b); return b; }).ToArray();
            var primary = buildings.Where(b => !b.ParentBuildingId.IsValid).ToArray();
            var homes = primary.Where(b => b.Type == CellType.Residential && b.ResidentCount > 0).ToArray();
            var economy = city.Economy;
            Assert.Equal(economy.Population, homes.Sum(b => (int)b.ResidentCount));
            var snapshot = CitySnapshotV2.Capture(city);
            return new
            {
                economy.TickCount,
                economy.Population,
                Residents = InspectPopulation(economy),
                economy.Money,
                economy.Workers,
                economy.UnemploymentPercent,
                economy.OfficeJobs,
                economy.IsBankrupt,
                economy.ActiveAirports,
                economy.AirportPassengers,
                economy.Services.GarbageProduced,
                economy.Services.GarbageCollected,
                Buildings = buildings.Length,
                Models = buildings.Select(b => b.Model).Distinct().Count(),
                MissingModels = Enum.GetValues<BuildingModel>().Except(buildings.Select(b => b.Model)).Select(m => m.ToString()),
                RoadEdges = city.Roads.EdgeCount,
                RailEdges = city.Rails.Edges.Count,
                Districts = snapshot.Districts.Length,
                EligibleJobs = primary.Where(b => b.NetworkId != 0 && b.Powered && b.Watered && b.Sewered &&
                    !b.DirtyWater && b.Type != CellType.Residential).Sum(b => ServiceCatalog.Jobs(UtilitiesV2.Facts(b))),
                Bridges = Enum.GetValues<RoadBridgeStyle>().Where(style => style != RoadBridgeStyle.Automatic &&
                    style != RoadBridgeStyle.Legacy).ToDictionary(style => style.ToString(),
                    style => snapshot.RoadEdges.Count(e => e.BridgeStyle == style)),
                MissingRoadNetwork = primary.Count(b => b.NetworkId == 0),
                MissingAccess = primary.Where(b => !b.Access.IsValid).GroupBy(b => b.Model)
                    .ToDictionary(g => g.Key.ToString(), g => g.Count()),
                MissingPower = primary.Count(b => !b.Powered),
                MissingCleanWater = primary.Count(b => !b.Watered || b.DirtyWater),
                MissingSewage = primary.Count(b => !b.Sewered),
                MissingHomeCoverage = new[] { CoverageV2.Education, CoverageV2.Health, CoverageV2.Police, CoverageV2.Fire,
                    CoverageV2.Garbage, CoverageV2.Deathcare, CoverageV2.Park }
                    .ToDictionary(c => c.ToString(), c => homes.Count(b => (b.Coverage & c) == 0)),
                OccupiedHomes = homes.Length
            };
        }

        private static object AuditSidewalks(RestoredCityV2 city)
        {
            var ids = new List<EntityId>();
            city.Buildings.CopyIds(ids);
            var walker = new CitizenSimulationV2(city.Lanes, new TrafficSignalSystemV2(city.Roads, city.Lanes));
            var isolated = new List<string>();
            if (city.Lanes.Sidewalks.Nodes.Count == 0) return new { GraphExists = false, NoNearbySidewalk = isolated };
            foreach (var id in ids)
            {
                if (!city.Buildings.TryGet(id, out var b) || b.ParentBuildingId.IsValid) continue;
                Vec2 from = b.Access.IsValid ? new Vec2(b.Access.RoadPoint.X, b.Access.RoadPoint.Z) : b.Footprint.Center;
                if (walker.FindNearestNode(from, 100f * 100f) < 0)
                    isolated.Add($"{b.Model}@{b.Position.X:F0},{b.Position.Z:F0}");
            }
            return new { GraphExists = true, NoNearbySidewalk = isolated };
        }

        private static object AuditIncidents(CitySnapshotV2 snapshot)
        {
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var city));
            var simulation = new SampleRuntime(city);
            simulation.Tick();
            var ids = new List<EntityId>();
            city.Buildings.CopyIds(ids);
            var incidents = new[]
            {
                (EmergencyServiceV2.Fire, CoverageV2.Fire),
                (EmergencyServiceV2.Medical, CoverageV2.Health),
                (EmergencyServiceV2.Police, CoverageV2.Police)
            };
            var results = new List<object>();
            foreach (var (service, coverage) in incidents)
            {
                EmergencyDispatchV2.Response call = null;
                EntityId target = default;
                foreach (var id in ids)
                {
                    if (!city.Buildings.TryGet(id, out var b) || b.ResidentCount == 0 || (b.Coverage & coverage) == 0)
                        continue;
                    call = simulation.Emergency.Dispatch(service, id);
                    if (call == null) continue;
                    target = id;
                    break;
                }
                bool reached = false;
                for (int i = 0; call != null && !call.Returned && i < 240; i++)
                    simulation.Tick(() => reached |= call.OnScene);
                results.Add(new { Service = service.ToString(), Target = target.ToString(), Dispatched = call != null,
                    Reached = reached, Resolved = call?.Resolved ?? false, Returned = call?.Returned ?? false });
            }
            EntityId deathcareTarget = default;
            int before = simulation.Deathcare.CompletedPickups;
            foreach (var id in ids)
            {
                if (!city.Buildings.TryGet(id, out var b) || b.ResidentCount == 0 ||
                    (b.Coverage & CoverageV2.Deathcare) == 0) continue;
                deathcareTarget = id;
                city.Buildings.GetSimulationRef(id).PendingDeceased++;
                break;
            }
            for (int i = 0; i < 240 && deathcareTarget.IsValid && simulation.Deathcare.CompletedPickups == before; i++)
                simulation.Tick();
            return new { Responses = results, DeathcareTarget = deathcareTarget.ToString(),
                ControlledDeathcarePickups = simulation.Deathcare.CompletedPickups - before };
        }

        // Uses the runtime's order and clock with a fixed 100 ms simulation step and no Unity renderers.
        private sealed class SampleRuntime
        {
            private readonly RestoredCityV2 _city;
            private readonly TrafficSignalSystemV2 _signals;
            private readonly VehicleSimulationV2 _fleet;
            private readonly CitizenSimulationV2 _walkers;
            private readonly AmbientTrafficV2 _ambient;
            private readonly FarmLogisticsV2 _farm;
            private readonly FreightLogisticsV2 _freight;
            private readonly TransitOperationsV2 _transit;
            private readonly AircraftSimulationV2 _aircraft;
            private readonly Dictionary<EntityId, (EntityId Node, int FirstFrame, int LastFrame, float Distance)> _stopped =
                new Dictionary<EntityId, (EntityId, int, int, float)>();
            private readonly List<EntityId> _expired = new List<EntityId>();
            private readonly HashSet<FreightLogisticsV2.Export> _outsideDeliveries = new HashSet<FreightLogisticsV2.Export>();
            private readonly List<FreightLogisticsV2.Export> _finishedDeliveries = new List<FreightLogisticsV2.Export>();
            private int _seaShipments, _railShipments;
            private int _frame;
            private float _trafficSync, _dynamicRefresh, _dispatch;
            public WasteCollectionV2 Waste { get; }
            public DeathcareDispatchV2 Deathcare { get; }
            public EmergencyDispatchV2 Emergency { get; }
            public int MaxFleet { get; private set; }
            public object PeakWait { get; private set; }
            private float _longestWait;

            public SampleRuntime(RestoredCityV2 city)
            {
                _city = city;
                _signals = new TrafficSignalSystemV2(city.Roads, city.Lanes);
                _fleet = new VehicleSimulationV2(city.Roads, city.Lanes, _signals)
                    { Budget = VehicleSimulationV2.BudgetForGraphics(1) };
                city.Economy.Traffic.BindPhysicalFleet(city.Lanes, _fleet);
                _ambient = new AmbientTrafficV2(city.Buildings, city.Lanes, _fleet);
                _ambient.MunicipalParkingVisit += city.Economy.RecordMunicipalParkingVisit;
                _walkers = new CitizenSimulationV2(city.Lanes, _signals);
                _farm = new FarmLogisticsV2(city.Buildings, city.Lanes, _fleet);
                _freight = new FreightLogisticsV2(city.Buildings, city.Lanes, _fleet, city.Rails) { StationNode = city.StationNode };
                city.Economy.FarmLogistics = _farm;
                city.Economy.FreightLogistics = _freight;
                _transit = new TransitOperationsV2(city);
                _transit.BindFleet(_fleet, _freight);
                _transit.BindWalkers(_walkers);
                Waste = new WasteCollectionV2(city.Buildings, city.Lanes, _fleet);
                Deathcare = new DeathcareDispatchV2(city.Buildings, city.Lanes, _fleet);
                Emergency = new EmergencyDispatchV2(city.Buildings, city.Lanes, _fleet);
                city.Economy.Incidents.Bind(Emergency);
                Emergency.Restore(city.EmergencyUnits);
                _aircraft = new AircraftSimulationV2(city.Buildings);
            }

            public int BusRiders => _transit.Delivered(TransitModeV2.Bus);

            public bool HasBusPassengers()
            {
                foreach (var route in _city.Transit.Routes)
                {
                    if (route.Mode != (int)TransitModeV2.Bus) continue;
                    var id = route.Id.Value;
                    if (_transit.ActiveVehicles(id) > 0 &&
                        (_transit.RouteWaitingRiders(id) > 0 || _transit.RouteOnboardRiders(id) > 0)) return true;
                }
                return false;
            }

            public object TransportCounts() => new
            {
                Services = Enum.GetValues<TransitModeV2>().ToDictionary(m => m.ToString(), m => _transit.Delivered(m)),
                _aircraft.CompletedFlights
            };

            public void AssertOperatingTransport()
            {
                foreach (TransitModeV2 mode in Enum.GetValues<TransitModeV2>())
                    Assert.True(_transit.Delivered(mode) > 0, $"No completed journeys for {mode}.");
                Assert.True(_aircraft.CompletedFlights > 0);
                Assert.True(_farm.DeliveredShipments > 0);
                Assert.True(_freight.ExportedUnits + _freight.ImportedUnits > 0);
                Assert.True(_seaShipments > 0, "No completed cargo ship trip.");
                Assert.True(_railShipments > 0, "No freight reached an outside rail approach.");
                Assert.True(Waste.DeliveredLoads > 0);
            }

            public object LogisticsCounts() => new
            {
                _farm.DeliveredShipments,
                FarmDeliveredUnits = _farm.DeliveredUnits,
                _freight.ExportedUnits,
                _freight.ImportedUnits,
                _freight.DeliveredCommercialUnits,
                SeaShipments = _seaShipments,
                OutsideRailShipments = _railShipments,
                Waste.DeliveredLoads,
                Deathcare.CompletedPickups
            };

            public double Tick(Action observe = null)
            {
                for (int f = 0; f < FramesPerTick; f++)
                {
                    float minute = GameClock.ClockMinutes(GameClock.CycleAt(_city.Economy.TickCount, f * FrameSeconds));
                    _city.Economy.SetTimeOfDay(minute / 60);
                    _walkers.TimeOfDayHours = _ambient.TimeOfDayHours = minute / 60;
                    _signals.Step(FrameSeconds);
                    _walkers.Step(FrameSeconds);
                    _fleet.Step(FrameSeconds);
                    _ambient.SyncTransitDemand(_transit);
                    _ambient.Step(FrameSeconds);
                    _city.Rails.StepTrains(FrameSeconds);
                    _farm.Step(FrameSeconds);
                    Waste.Step(FrameSeconds);
                    Deathcare.Step(FrameSeconds);
                    _dispatch += FrameSeconds;
                    if (_dispatch >= GameClock.TickSeconds * 4)
                    {
                        _dispatch = 0;
                        _farm.DispatchHarvest();
                        _freight.DispatchCargo();
                        RecordOutsideDeliveries();
                    }
                    _freight.Step(FrameSeconds);
                    _transit.Step(FrameSeconds, minute);
                    _city.Economy.Incidents.Step(FrameSeconds);
                    Emergency.Step(FrameSeconds);
                    _aircraft.Tick(FrameSeconds);
                    ObserveTraffic();
                    observe?.Invoke();
                    _trafficSync -= FrameSeconds;
                    _dynamicRefresh -= FrameSeconds;
                    if (_trafficSync <= 0)
                    {
                        _trafficSync = .25f;
                        if (_city.Economy.Traffic.SyncPhysicalTraffic() && _dynamicRefresh <= 0)
                        {
                            _dynamicRefresh = 2.5f;
                            _city.Lanes.RefreshDynamicCosts(_city.Roads);
                        }
                    }
                    _frame++;
                }
                long start = Stopwatch.GetTimestamp();
                _city.Economy.Tick();
                return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }

            private void RecordOutsideDeliveries()
            {
                foreach (var job in _freight.Active)
                    if (!job.IsFerry && !job.Exported && (job.Dock != null || job.RailExit.IsValid))
                        _outsideDeliveries.Add(job);
                _finishedDeliveries.Clear();
                foreach (var job in _outsideDeliveries)
                {
                    if (!job.Exported) continue;
                    if (job.Dock != null) _seaShipments++;
                    else if (job.RailExit.IsValid) _railShipments++;
                    _finishedDeliveries.Add(job);
                }
                foreach (var job in _finishedDeliveries) _outsideDeliveries.Remove(job);
            }

            private void ObserveTraffic()
            {
                MaxFleet = Math.Max(MaxFleet, _fleet.Count);
                for (int i = 0; i < _fleet.Count; i++)
                {
                    var car = _fleet.GetVehicle(i);
                    if (!car.Active || car.Parked || car.PullingOver || car.DwellTimer > 0 || car.Speed >= .4f ||
                        !car.CurrentLane.IsValid) continue;
                    EntityId node;
                    if (car.CurrentLane.IsConnector)
                        node = _city.Lanes.Connectors[car.CurrentLane.Index].NodeId;
                    else
                    {
                        var lane = _city.Lanes.EdgeLanes[car.CurrentLane.Index];
                        if (lane.Length - car.Distance > car.Length * .5f + VehicleSimulationV2.StopMargin + 4f) continue;
                        node = lane.ToNode;
                    }

                    if (!_stopped.TryGetValue(car.Id, out var previous) || previous.Node != node ||
                        previous.LastFrame != _frame - 1 || car.Travelled - previous.Distance > 1f)
                        previous = (node, _frame, _frame, car.Travelled);

                    _stopped[car.Id] = (node, previous.FirstFrame, _frame, previous.Distance);
                    float seconds = (_frame - previous.FirstFrame + 1) * FrameSeconds;
                    if (seconds <= _longestWait) continue;
                    _longestWait = seconds;
                    _fleet.SampleVehiclePose(car.Id, out var position, out _, out _);
                    PeakWait = new
                    {
                        Vehicle = car.Id.ToString(), car.Role, Node = node.ToString(),
                        LaneIndex = car.CurrentLane.Index, car.CurrentLane.IsConnector,
                        X = position.X, Z = position.Z, SignalPhases = _signals.GetPhaseCount(node),
                        Seconds = seconds, GameMinutes = seconds / GameClock.CycleSeconds * 1440
                    };
                }

                if (_frame % 600 != 0) return;
                _expired.Clear();
                foreach (var pair in _stopped)
                    if (pair.Value.LastFrame != _frame) _expired.Add(pair.Key);
                foreach (var id in _expired) _stopped.Remove(id);
            }
        }
    }
}
