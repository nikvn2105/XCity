using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using Xunit.Abstractions;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class EconomyReportTests
    {
        public enum Scenario { Balanced, HousingHeavy, IndustryHeavy, EarlyServices, Growth, Metropolis }

        [Fact]
        public void FireAttemptUsesTheSameSiteAcrossSaveReload()
        {
            var (x, z) = FindLand(196, 6, 18);
            var cells = new Dictionary<(int, int), CityCell>();
            for (int offset = 0; offset < 16; offset++)
            {
                cells[(x + 1, z + offset)] = Road;
                cells[(x, z + offset)] = Factory();
            }
            cells[(x + 2, z + 4)] = Plant;
            var snapshot = City(cells).CreateSnapshot();
            snapshot.tick = 198;
            Assert.True(CitySimulation.TryRestore(snapshot, out var city));
            city.Tick();
            Assert.Equal(-1, city.ScheduledFireSite);

            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var restored));
            city.Tick();
            restored.Tick();
            Assert.True(city.ScheduledFireSite >= 0);
            Assert.Equal(city.ScheduledFireSite, restored.ScheduledFireSite);
            Assert.Equal(city.ScheduledFireCovered, restored.ScheduledFireCovered);
            city.Tick();
            Assert.Equal(-1, city.ScheduledFireSite);
        }

        [Theory]
        [InlineData(MapStyle.Classic, 0, 1u)]
        [InlineData(MapStyle.Continent, 217, 5u)]
        [InlineData(MapStyle.Islands, 421, 9u)]
        public void CurrentStarterUtilitiesSupportABalancedNeighborhood(MapStyle style, int mapSeed, uint citySeed)
        {
            WorldTerrain.Use(new MapSpec(style, mapSeed));
            try
            {
                const int length = 28;
                var (x, z) = (from ix in Enumerable.Range(35, CitySimulation.GridSize - 40)
                              from iz in Enumerable.Range(2, CitySimulation.GridSize - length - 4)
                              where !WorldTerrain.IsLand(ix + 1, iz - 1) &&
                                  Enumerable.Range(-1, 4).All(dx => Enumerable.Range(0, length)
                                      .All(dz => CitySimulation.IsBuildable(ix + dx, iz + dz, CellType.Residential)))
                              select (ix, iz)).First();
                var city = new CitySimulation(citySeed);
                Assert.True(city.TryApplyBuild(Enumerable.Range(0, length).Select(dz => (x, z + dz)), CellType.Road));
                Assert.True(city.TrySetCell(x + 1, z, CellType.CivicService, BuildingModel.WaterPump));
                Assert.True(city.TrySetCell(x - 1, z, CellType.PowerPlant, BuildingModel.DieselPlant));
                Assert.True(city.TrySetCell(x + 1, z + 2, CellType.CivicService, BuildingModel.WastewaterWorks));
                Assert.True(city.TrySetCell(x - 1, z + 5, CellType.CivicService, BuildingModel.PolicePost));
                for (int dz = 5; dz < length; dz++)
                {
                    Assert.True(city.TrySetCell(x + 1, z + dz, CellType.Residential, BuildingModel.RowHouse));
                    if (dz != 5 && dz % 4 != 0)
                        Assert.True(city.TrySetCell(x - 1, z + dz, dz % 2 == 0 ? CellType.Industrial : CellType.Commercial));
                }

                int opening = city.Money, low = opening, peak = 0, breakEven = 0;
                for (int tick = 1; tick <= 300 && !city.IsBankrupt; tick++)
                {
                    city.Tick();
                    low = Math.Min(low, city.Money);
                    peak = Math.Max(peak, city.Population);
                    if (breakEven == 0 && city.LastNetIncome > 0) breakEven = tick;
                }
                _output.WriteLine($"Starter {style}/{mapSeed}: opening {opening}; low {low}; peak {peak}; break-even tick {breakEven}; net {city.LastNetIncome}; cash {city.Money}.");
                Assert.Equal((CitySimulation.UtilityCapacity, 1080L),
                    (city.WaterNetworkTotals().CleanCapacity, city.WaterNetworkTotals().SewageCapacity));
                Assert.True(city.HasWater(x + 1, z + 6) && !city.HasDirtyWater(x + 1, z + 6));
                Assert.True(city.HasSewage(x + 1, z + 6));
                Assert.InRange(breakEven, 1, 120);
                Assert.False(city.IsBankrupt);
                Assert.True(city.LastNetIncome > 0 && low > 5000);
            }
            finally { WorldTerrain.Use(MapSpec.Classic); }
        }

        private const int Turns = 2000;
        private const int StreetDepth = 22;
        private const int StreetCount = 14;
        private static readonly int[] Milestones = { 500, 2000, 5000 };
        private readonly ITestOutputHelper _output;

        public EconomyReportTests(ITestOutputHelper output) => _output = output;

        [Theory]
        [InlineData(Scenario.Balanced)]
        [InlineData(Scenario.HousingHeavy)]
        [InlineData(Scenario.IndustryHeavy)]
        [InlineData(Scenario.EarlyServices)]
        [InlineData(Scenario.Growth, 8)]
        [InlineData(Scenario.Growth, 10)]
        [InlineData(Scenario.Growth, 13)]
        [InlineData(Scenario.Growth, 16)]
        [InlineData(Scenario.Metropolis)]
        [InlineData(Scenario.Metropolis, CitySimulation.DefaultTaxRate, true)]
        public void ReportEconomyOverTwoThousandTurns(Scenario scenario, int taxRate = CitySimulation.DefaultTaxRate,
            bool signals = false)
        {
            bool metropolis = scenario == Scenario.Metropolis;
            // The metropolis runs on a 40 x 30 street grid (2,400 lots, 9 shore lots) to reach ~10,000 people.
            var plan = metropolis ? new CityPlan(40, 30, 9) : new CityPlan();
            int turns = metropolis ? 4000 : Turns;
            foreach (TaxZone zone in new[] { TaxZone.Residential, TaxZone.Commercial, TaxZone.Industrial })
                plan.City.SetTaxRate(zone, taxRate);
            _output.WriteLine($"Scenario {scenario}, tax {taxRate}%, signals {signals}");
            CitySimulation city = plan.City;
            var unlockedAt = new Dictionary<int, int>();
            var servicePacks = new HashSet<int>();
            int? firstDebt = null, bankruptcy = null, first100K = null, firstMillion = null;
            int startingCash = city.Money;
            int minimumCash = startingCash;
            long operatingResult = 0;
            int expansion = 0;
            bool demoWritten = false;
            switch (scenario)
            {
                case Scenario.Balanced:
                    plan.Zone(30, StarterMix);
                    break;
                case Scenario.HousingHeavy:
                    plan.Zone(36, new[] { BuildingModel.RowHouse });
                    plan.Zone(1, new[] { BuildingModel.Market });
                    break;
                case Scenario.IndustryHeavy:
                    plan.Zone(36, new[]
                    {
                        BuildingModel.RowHouse, BuildingModel.Market, BuildingModel.Workshop,
                        BuildingModel.Warehouse, BuildingModel.Workshop, BuildingModel.RowHouse
                    });
                    break;
                case Scenario.Growth:
                case Scenario.Metropolis:
                    plan.Zone(20, StarterMix);
                    plan.BuildShore(BuildingModel.WaterPump);
                    plan.BuildShore(BuildingModel.SewagePlant);
                    break;
                case Scenario.EarlyServices:
                    plan.Zone(90, StarterMix);
                    plan.BuildShore(BuildingModel.WaterPump);
                    plan.BuildShore(BuildingModel.SewagePlant);
                    break;
            }

            _output.WriteLine("| Lượt | Tick thực tế | Tiền | Ròng/tick | Dân | Việc | Hạnh phúc | R | C | I | % trẻ em | % người già | % đại học |");
            _output.WriteLine("|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
            int[] busiestJunctions = Array.Empty<int>();
            int signalCapex = 0;
            for (int turn = 1; turn <= turns; turn++)
            {
                if (metropolis && turn == 1250 && !city.IsBankrupt)
                {
                    busiestJunctions = city.OccupiedIndices
                        .Where(i => city.QuoteTrafficLight(i / CitySimulation.GridSize, i % CitySimulation.GridSize) == SignalQuote.Install)
                        .OrderByDescending(i => city.GetTrafficLoad(i / CitySimulation.GridSize, i % CitySimulation.GridSize))
                        .ThenBy(i => i).Take(24).ToArray();
                    Assert.Equal(24, busiestJunctions.Length);
                    if (signals)
                    {
                        foreach (int i in busiestJunctions)
                            Assert.True(city.TryToggleTrafficLight(i / CitySimulation.GridSize, i % CitySimulation.GridSize));
                        signalCapex = busiestJunctions.Length * CitySimulation.TrafficLightCost;
                    }
                }
                if (scenario == Scenario.EarlyServices && !city.IsBankrupt)
                {
                    BuildAvailableServices(plan, servicePacks);
                    if (turn % 25 == 0 && city.PeakPopulation >= 500 && expansion < 9 && city.Money >= 25000)
                    {
                        plan.Zone(50, ExpansionMix);
                        expansion++;
                    }
                }

                // Auto-mayor: every 10 turns zone what demand asks for while cash allows, plus a park per ~30 homes.
                if ((scenario == Scenario.Growth || metropolis) && !city.IsBankrupt)
                {
                    BuildAvailableServices(plan, servicePacks);
                    int step = metropolis ? 2 : 1;
                    if (metropolis && turn % 150 == 0 && plan.ShoreLeft >= 2 && city.Money > 8000)
                    {
                        plan.BuildShore(BuildingModel.WaterPump);
                        plan.BuildShore(BuildingModel.SewagePlant);
                    }
                    // Full coverage: a service set at the zoning frontier every 100 turns, as a real player would.
                    if (metropolis && turn % 100 == 0 && city.PeakPopulation >= 2000 && plan.LotsLeft > 16 && city.Money > 20000)
                        foreach (var model in new[] { BuildingModel.PrimarySchool, BuildingModel.PoliceStation,
                            BuildingModel.Hospital, BuildingModel.FireStation })
                            plan.BuildService(model);
                    if (turn % 10 == 0 && plan.LotsLeft > 16)
                    {
                        bool high = city.PeakPopulation >= 500;
                        if (city.ResidentialDemand > 0 && city.Money > 4000)
                            plan.Zone(4 * step, new[] { high && turn % 20 == 0 ? BuildingModel.Apartment : BuildingModel.RowHouse });
                        if (city.CommercialDemand > 0 && city.Money > 4000)
                            plan.Zone(2 * step, new[] { high ? BuildingModel.Office : BuildingModel.Market, BuildingModel.HighStreet });
                        if (city.IndustrialDemand > 0 && city.Money > 4000)
                            plan.Zone(2 * step, new[] { BuildingModel.Workshop, BuildingModel.Warehouse });
                        if (plan.Homes >= plan.Parks * 30 + 30 && city.Money > 3000)
                            plan.BuildService(BuildingModel.SmallPark);
                        // Garbage: at most one facility per 50 turns while collection is clearly short (placement is
                        // just the next free lot, so faster building would spam facilities out of reach).
                        if (turn % 50 == 0 && city.GarbageProduced - city.GarbageCollected > 60 && city.Money > 5000)
                            plan.BuildService(city.PeakPopulation >= 2000 ? BuildingModel.Incinerator : BuildingModel.Landfill);
                    }
                }

                long previousTick = city.TickCount;
                city.Tick();
                // Run with XCITY_WRITE_DEMO_CITY=1 to refresh the bundled 10,000-person sample city (sandbox).
                if (metropolis && !demoWritten && city.Population >= 10000 &&
                    Environment.GetEnvironmentVariable("XCITY_WRITE_DEMO_CITY") == "1")
                {
                    CitySnapshot demo = city.CreateSnapshot();
                    demo.sandbox = true;
                    string path = System.IO.Path.Combine(AppContext.BaseDirectory, "../../../../../Assets/Resources/XCityDemoCityLegacy.json");
                    System.IO.File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(demo,
                        new System.Text.Json.JsonSerializerOptions { IncludeFields = true }));
                    _output.WriteLine($"Demo city written at turn {turn}: {city.Population} people -> {System.IO.Path.GetFullPath(path)}");
                    demoWritten = true;
                }
                if (city.TickCount != previousTick) operatingResult += city.LastNetIncome;
                foreach (int milestone in Milestones)
                    if (city.PeakPopulation >= milestone) unlockedAt.TryAdd(milestone, turn);
                if (city.Money < 0) firstDebt ??= turn;
                if (city.IsBankrupt) bankruptcy ??= turn;
                if (city.Money >= 100000) first100K ??= turn;
                if (city.Money >= 1000000) firstMillion ??= turn;
                minimumCash = Math.Min(minimumCash, Math.Min(plan.LowestAfterBuild, city.Money));

                if (turn % (metropolis ? 250 : 100) == 0)
                    _output.WriteLine($"| {turn} | {city.TickCount} | {city.Money} | {city.LastNetIncome} | " +
                        $"{city.Population} | {city.Jobs} | {city.AverageHappiness} | {city.ResidentialDemand} | " +
                        $"{city.CommercialDemand} | {city.IndustrialDemand} | " +
                        $"{Percent(city.Children, city.Population):F1} | {Percent(city.Seniors, city.Population):F1} | " +
                        $"{Percent(city.UniversityResidents, city.Population):F1} |");
            }

            Assert.Equal((long)(bankruptcy ?? turns), city.TickCount);
            Assert.Equal(0, city.UnpoweredZones);
            Assert.Equal(startingCash + operatingResult - plan.Capex.Sum() - signalCapex, (long)city.Money);
            if (metropolis)
            {
                if (Environment.GetEnvironmentVariable("XCITY_REPORT_RAIL") == "1")
                    ReportCargo(city, signals ? "Metropolis signals" : "Metropolis");
                // Seed 1, same 4,000-turn builder as the pre-6d reference (16,332 residents, happiness 68).
                Assert.Null(bankruptcy);
                var power = city.PowerNetworkTotals();
                var water = city.WaterNetworkTotals();
                Assert.True(city.Population * 100 >= 16332 * 90,
                    $"Metropolis population {city.Population} fell more than 10%. Power {power}, water {water}, " +
                    $"power upkeep {city.LastBudget.Power}, roads {city.LastBudget.Roads}, admin {city.LastBudget.Admin}, " +
                    $"tax {city.LastBudget.TaxIncome}, lots left {plan.LotsLeft}.");
                Assert.True(city.AverageHappiness >= 60, $"Metropolis happiness fell to {city.AverageHappiness}.");
                Assert.InRange(city.LastNetIncome, 1, 3000);
                int[] loads = busiestJunctions.Select(i => city.GetTrafficLoad(i / CitySimulation.GridSize,
                    i % CitySimulation.GridSize)).ToArray();
                _output.WriteLine($"Signal comparison: {loads.Length} junctions, {signalCapex} capex, " +
                    $"mean load {loads.Average():F2}%, congested {loads.Count(load => load > 100)}, " +
                    $"net {city.LastNetIncome}, population {city.Population}, cash {city.Money}.");
                if (!signals && Environment.GetEnvironmentVariable("XCITY_REPORT_ZONE_LOTS") == "1")
                    ReportZoneLotComparison(city);
                if (!signals && Environment.GetEnvironmentVariable("XCITY_REPORT_METRO") == "1")
                    ReportMetroComparison(city, busiestJunctions);
                if (!signals && Environment.GetEnvironmentVariable("XCITY_REPORT_RAIL") == "1")
                {
                    ReportSurfaceRailComparison(city, freight: false);
                    ReportSurfaceRailComparison(city, freight: true);
                }
            }
            var upkeep = plan.Upkeep();
            Assert.Equal(city.LastBudget.Income - upkeep.Road - upkeep.Power - upkeep.Services - upkeep.Water -
                city.LastBudget.Admin - city.LastBudget.BusOperations, city.LastNetIncome);
            _output.WriteLine($"Milestones (500/2000/5000): {Reached(unlockedAt, 500)} / {Reached(unlockedAt, 2000)} / {Reached(unlockedAt, 5000)}");
            _output.WriteLine($"Debt: {Turn(firstDebt)}; bankruptcy: {Turn(bankruptcy)}; 100k: {Turn(first100K)}; " +
                $"1m: {Turn(firstMillion)}; minimum cash: {minimumCash}; peak: {city.PeakPopulation}; expansions: {expansion}");
            _output.WriteLine($"Capex (road / power / zones / services / water): {plan.Capex[(int)Cost.Road]} / {plan.Capex[(int)Cost.Power]} / " +
                $"{plan.Capex[(int)Cost.Zones]} / {plan.Capex[(int)Cost.Services]} / {plan.Capex[(int)Cost.Water]}");
            _output.WriteLine($"Upkeep (road / power / services / water): {upkeep.Road} / {upkeep.Power} / {upkeep.Services} / {upkeep.Water}; " +
                $"tax: {city.LastTaxIncome}");
            var homes = city.OccupiedIndices.Select(index => (X: index / CitySimulation.GridSize, Z: index % CitySimulation.GridSize))
                .Where(p => city.GetCell(p.X, p.Z).Type == CellType.Residential && city.GetCell(p.X, p.Z).Level > 0)
                .ToArray();
            int residentialTax = city.LastBudget.ResidentialTax;
            int waterAndSewage = homes.Count(p => city.HasWater(p.X, p.Z) && city.HasSewage(p.X, p.Z));
            int upgraded = homes.Count(p => city.GetCell(p.X, p.Z).Level > 1);
            _output.WriteLine($"Final homes (developed / water and sewage / upgraded): {homes.Length} / {waterAndSewage} / {upgraded}; " +
                $"residential tax: {residentialTax}; business tax: {city.LastTaxIncome - residentialTax}");
            BudgetReport b = city.LastBudget;
            _output.WriteLine($"Budget: tax R/C/I {b.ResidentialTax}/{b.CommercialTax}/{b.IndustrialTax}; roads {b.Roads}, power {b.Power}, " +
                $"education {b.Education}, health {b.Health}, police {b.Police}, fire {b.Fire}, garbage {b.Garbage}, other {b.Other}, admin {b.Admin}, loan {b.Loan}; " +
                $"lots left {plan.LotsLeft}");
            _output.WriteLine($"Site: ({plan.Origin.X}, {plan.Origin.Z}); builds: {string.Join(", ", plan.BuildLog)}");
            _output.WriteLine($"Job occupancy: {city.EmploymentPercent}%");
        }

        private void ReportZoneLotComparison(CitySimulation city)
        {
            CitySnapshot snapshot = city.CreateSnapshot();
            var selected = new HashSet<int>();
            var mismatchedStyles = new List<SavedBuildingStyle>();
            foreach (CellType type in new[] { CellType.Commercial, CellType.Industrial })
            {
                int[] block = null;
                foreach (int index in snapshot.cellIndices)
                {
                    int x = index / CitySimulation.GridSize, z = index % CitySimulation.GridSize;
                    if (x == 0 || x + 2 >= CitySimulation.GridSize || z + 1 >= CitySimulation.GridSize ||
                        city.GetCell(x - 1, z).Type != CellType.Road || city.GetCell(x + 2, z).Type != CellType.Road) continue;
                    var square = new[] { index, index + 1, index + CitySimulation.GridSize, index + CitySimulation.GridSize + 1 };
                    if (!square.All(tile => Suitable(tile, type))) continue;
                    block = square;
                    break;
                }
                Assert.NotNull(block);
                foreach (int tile in block)
                {
                    selected.Add(tile);
                    snapshot.cells[Array.BinarySearch(snapshot.cellIndices, tile)] = CitySimulation.ZoneLotModel(type, Density.Low);
                }
                mismatchedStyles.Add(new SavedBuildingStyle { index = block[0], style = 1 });
            }

            // Hold both cities at the same existing density while the low-density blocks compete for a merge.
            snapshot.taxRates[(int)TaxZone.Residential] = CitySimulation.MaxTaxRate;
            Assert.True(CitySimulation.TryRestore(snapshot, out var merged));
            snapshot.buildingStyles = mismatchedStyles.OrderBy(item => item.index).ToArray();
            Assert.True(CitySimulation.TryRestore(snapshot, out var control));

            int turns = 0, lots;
            do
            {
                merged.Tick();
                control.Tick();
                turns++;
                lots = selected.Count(index => CitySimulation.IsZoneLot(
                    merged.GetCell(index / CitySimulation.GridSize, index % CitySimulation.GridSize)));
            } while (lots < 2 && turns < 500);
            Assert.True(lots == 2, $"Merged {lots} blocks in {turns} turns. Remaining levels and densities: " +
                string.Join(", ", selected.OrderBy(i => i).Select(i =>
                {
                    CityCell cell = merged.GetCell(i / CitySimulation.GridSize, i % CitySimulation.GridSize);
                    return $"{cell.Type} at {i}: {cell.Level}/{CitySimulation.ZoneLotDensity(cell)}";
                })));
            // Let both traffic assignments settle before comparing budgets.
            for (int i = 0; i < 60; i++)
            {
                merged.Tick();
                control.Tick();
            }
            Assert.DoesNotContain(control.CreateSnapshot().cells, CitySimulation.IsZoneLot);
            Assert.Equal(control.Population, merged.Population);
            Assert.Equal(control.Jobs + 7, merged.Jobs);
            _output.WriteLine($"Zone lot comparison: {lots} lots after {turns} turns; bonus {CitySimulation.ZoneLotBonusPercent}%; residential tax {CitySimulation.MaxTaxRate}%.");
            _output.WriteLine($"Zone lot comparison: control {Metrics(control)}; merged {Metrics(merged)}.");

            bool Suitable(int index, CellType type)
            {
                int x = index / CitySimulation.GridSize, z = index % CitySimulation.GridSize;
                CityCell cell = city.GetCell(x, z);
                return !selected.Contains(index) && cell.Type == type && cell.Level > 0 &&
                    city.GetZoneStatus(x, z) == ZoneStatus.Developed;
            }

            static string Metrics(CitySimulation variant) =>
                $"population {variant.Population}, jobs {variant.Jobs}, tax R/C/I " +
                $"{variant.LastBudget.ResidentialTax}/{variant.LastBudget.CommercialTax}/{variant.LastBudget.IndustrialTax}, " +
                $"net {variant.LastNetIncome}";
        }

        private void ReportMetroComparison(CitySimulation city, int[] junctions)
        {
            const int size = CitySimulation.GridSize;
            int[] roads = city.OccupiedIndices.Where(i => city.GetCell(i / size, i % size).Type == CellType.Road).ToArray();
            var stationLots = new SortedSet<int>();
            foreach (int road in roads)
            {
                int x = road / size, z = road % size;
                AddLot(x - 1, z); AddLot(x + 1, z); AddLot(x, z - 1); AddLot(x, z + 1);
            }
            void AddLot(int x, int z)
            {
                if ((uint)x < size && (uint)z < size && CitySimulation.IsBuildable(x, z, CellType.CivicService) &&
                    city.GetCell(x, z).Type == CellType.Empty)
                    stationLots.Add(CitySimulation.CellIndex(x, z));
            }

            var sites = stationLots.Select(station =>
            {
                int workers = 0, jobs = 0;
                int sx = station / size, sz = station % size;
                for (int x = Math.Max(0, sx - CitySimulation.MetroCatchment); x < size && x <= sx + CitySimulation.MetroCatchment; x++)
                {
                    int radius = CitySimulation.MetroCatchment - Math.Abs(x - sx);
                    for (int z = Math.Max(0, sz - radius); z < size && z <= sz + radius; z++)
                    {
                        var cell = city.GetCell(x, z);
                        if (cell.Level == 0) continue;
                        if (cell.Type == CellType.Residential) workers += city.HomeAges(x, z).Workers;
                        else jobs += ServiceCatalog.Jobs(cell);
                    }
                }
                return (Station: station, HomeScore: workers - jobs, JobScore: jobs - workers);
            }).ToArray();
            var jobSites = sites.OrderByDescending(site => site.JobScore).ToArray();
            var pair = (from home in sites.OrderByDescending(site => site.HomeScore)
                        from job in jobSites
                        let distance = Math.Abs(home.Station / size - job.Station / size) +
                            Math.Abs(home.Station % size - job.Station % size)
                        where distance >= 24 && distance <= 64
                        select (home, job)).First();
            int[] stations = { pair.home.Station, pair.job.Station };
            var snapshot = city.CreateSnapshot();
            Assert.True(CitySimulation.TryRestore(snapshot, out var control));
            Assert.True(CitySimulation.TryRestore(snapshot, out var metro));
            foreach (int station in stations)
                Assert.True(metro.TrySetCell(station / size, station % size, CellType.CivicService, BuildingModel.MetroStation));
            Assert.True(metro.TryCreateMetroRoute(stations));
            int capex = snapshot.money - metro.Money;
            control.Tick();
            metro.Tick();
            var route = Assert.Single(metro.MetroRoutes);
            string Metrics(CitySimulation variant) =>
                $"load road sum {roads.Sum(i => (long)variant.GetPrivateTrafficLoad(i / size, i % size))}, " +
                $"mean at {junctions.Length} junctions {junctions.Average(i => variant.GetTrafficLoad(i / size, i % size)):F2}%, " +
                $"employment {variant.EmploymentPercent}%, net {variant.LastNetIncome}";
            _output.WriteLine($"Metro comparison: stations {stations[0] / size},{stations[0] % size} and " +
                $"{stations[1] / size},{stations[1] % size}; {route.Path.Length} tiles; capex {capex}; " +
                $"{metro.MetroRiders(route.Id)} riders; fares {metro.LastBudget.MetroFares}; upkeep {metro.LastBudget.MetroOperations}");
            _output.WriteLine($"Metro comparison: control {Metrics(control)}; metro {Metrics(metro)}.");
        }

        private void ReportSurfaceRailComparison(CitySimulation city, bool freight)
        {
            const int size = CitySimulation.GridSize, length = 26;
            int[] roads = city.OccupiedIndices.Where(i => city.GetCell(i / size, i % size).Type == CellType.Road).ToArray();
            var access = new Dictionary<int, (int Origin, int Destination)>();
            int best = -1;
            (int X, int Z)[] track = null;
            (int X, int Z) first = default, last = default;
            RoadConnections facing = RoadConnections.None;
            foreach (int road in roads)
            {
                int x = road / size, z = road % size;
                if (z + length >= size || city.GetCell(x, z + length - 1).Type != CellType.Road) continue;
                foreach (int side in new[] { -1, 1 })
                {
                    int tx = x + 3 * side, sx = x + 2 * side;
                    if ((uint)tx >= size) continue;
                    var direction = side < 0 ? RoadConnections.East : RoadConnections.West;
                    var cells = Enumerable.Range(z, length).Select(p => (X: tx, Z: p)).ToArray();
                    int end = z + length - 1;
                    if (!cells.All(p => CanClear(p.X, p.Z)) ||
                        !Footprint(sx, z, direction).All(p => CanClear(p.X, p.Z)) ||
                        !Footprint(sx, end, direction).All(p => CanClear(p.X, p.Z))) continue;
                    var a = Access(sx, z);
                    var b = Access(sx, z + length - 1);
                    int score = Math.Max(Math.Min(a.Origin, b.Destination), Math.Min(b.Origin, a.Destination));
                    if (score <= best) continue;
                    best = score;
                    track = cells;
                    first = (sx, z);
                    last = (sx, end);
                    facing = direction;
                }
            }
            Assert.NotNull(track);
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var control));
            foreach (var lot in track.Concat(Footprint(first.X, first.Z, facing)).Concat(Footprint(last.X, last.Z, facing)))
                if (control.GetCell(lot.X, lot.Z).Type != CellType.Empty)
                    Assert.True(control.TrySetCell(lot.X, lot.Z, CellType.Empty));
            Assert.True(CitySimulation.TryRestore(control.CreateSnapshot(), out var rail));
            Assert.True(rail.TryBuildRail(track));
            Assert.True(rail.TrySetCell(first.X, first.Z, CellType.CivicService, BuildingModel.RailStation));
            Assert.True(rail.TrySetCell(last.X, last.Z, CellType.CivicService, BuildingModel.RailStation));
            Assert.True(rail.TryCreateRailRoute(new[] { CitySimulation.CellIndex(first.X, first.Z),
                CitySimulation.CellIndex(last.X, last.Z) }, freight));
            int capex = control.Money - rail.Money;
            control.Tick();
            rail.Tick();
            var route = Assert.Single(rail.RailRoutes);
            _output.WriteLine($"Surface rail ({(freight ? "freight" : "passenger")}): " +
                $"track {track[0]} to {track[track.Length - 1]}, capex {capex}, riders {rail.RailRiders(route.Id)}, " +
                $"deliveries {rail.RailDeliveries(route.Id)}, upkeep {rail.LastBudget.RailOperations}.");
            _output.WriteLine($"Surface rail: control {Metrics(control)}; rail {Metrics(rail)}.");
            if (freight)
            {
                ReportCargo(control, "Metropolis freight control");
                ReportCargo(rail, "Metropolis freight rail");
            }

            bool CanClear(int x, int z) => (uint)x < size && (uint)z < size && CitySimulation.IsBuildable(x, z, CellType.Rail) &&
                (city.GetCell(x, z).Type is CellType.Empty or CellType.Residential or CellType.Commercial or CellType.Industrial);

            IEnumerable<(int X, int Z)> Footprint(int x, int z, RoadConnections direction) =>
                Enumerable.Range(0, 6).Select(i => CitySimulation.RailStationTile(x, z, direction, i));

            (int Origin, int Destination) Access(int x, int z)
            {
                int key = CitySimulation.CellIndex(x, z);
                if (access.TryGetValue(key, out var result)) return result;
                for (int dx = -8; dx <= 8; dx++)
                for (int dz = -8 + Math.Abs(dx); dz <= 8 - Math.Abs(dx); dz++)
                {
                    if ((uint)(x + dx) >= size || (uint)(z + dz) >= size) continue;
                    var cell = city.GetCell(x + dx, z + dz);
                    if (cell.Level == 0) continue;
                    if (freight)
                    {
                        if (cell.Type == CellType.Industrial) result.Origin++;
                        if (cell.Type == CellType.Commercial) result.Destination++;
                    }
                    else
                    {
                        if (cell.Type == CellType.Residential) result.Origin += BuildingCatalog.Residents(cell);
                        else result.Destination += ServiceCatalog.Jobs(cell);
                    }
                }
                access.Add(key, result);
                return result;
            }

            string Metrics(CitySimulation sim) =>
                $"private load sum {roads.Sum(i => (long)sim.GetPrivateTrafficLoad(i / size, i % size))}, " +
                $"truck tile traversals {roads.Sum(i => (long)sim.GetCargoTraffic(i / size, i % size))}, " +
                $"employment {sim.EmploymentPercent}%, net {sim.LastNetIncome}";
        }

        private void ReportCargo(CitySimulation city, string scenario)
        {
            const int size = CitySimulation.GridSize;
            int shops = 0, shortShops = 0, ports = 0, imports = 0, visits = 0;
            foreach (int index in city.OccupiedIndices)
            {
                int x = index / size, z = index % size;
                CityCell cell = city.GetCell(x, z);
                if (cell.Type == CellType.Commercial && cell.Level > 0)
                {
                    shops++;
                    if (city.NeedsCargoDelivery(x, z)) shortShops++;
                }
                if (cell.Model is not (BuildingModel.Harbor or BuildingModel.CargoPort)) continue;
                ports++;
                imports += city.GetHarborTrade(index).Imported;
                var manifest = city.GetHarborManifest(index);
                visits += manifest.StandardVisits + manifest.SuperVisits;
            }
            _output.WriteLine($"Cargo report [{scenario}]: commercial tax {city.LastBudget.CommercialTax}, " +
                $"short shops {shortShops}/{shops} ({Percent(shortShops, shops):F2}%), ports {ports}, " +
                $"port imports {imports}, ship visits {visits}, rail deliveries {city.RailRoutes.Sum(route => city.RailDeliveries(route.Id))}.");
        }

        private static string Turn(int? turn) => turn?.ToString() ?? "—";
        private static string Reached(Dictionary<int, int> unlocks, int threshold) =>
            unlocks.TryGetValue(threshold, out int turn) ? Turn(turn) : Turn(null);

        private static readonly BuildingModel[] StarterMix =
        {
            BuildingModel.RowHouse, BuildingModel.Market, BuildingModel.RowHouse, BuildingModel.Workshop,
            BuildingModel.RowHouse, BuildingModel.Market, BuildingModel.RowHouse, BuildingModel.Workshop,
            BuildingModel.RowHouse, BuildingModel.Warehouse
        };
        private static readonly BuildingModel[] ExpansionMix =
        {
            BuildingModel.Apartment, BuildingModel.Office, BuildingModel.Apartment, BuildingModel.Factory,
            BuildingModel.Apartment, BuildingModel.Office, BuildingModel.Apartment, BuildingModel.Factory,
            BuildingModel.Apartment, BuildingModel.Factory
        };

        private static void BuildAvailableServices(CityPlan plan, HashSet<int> built)
        {
            CitySimulation city = plan.City;
            if (city.PeakPopulation >= 500 && city.Money >= 5000 && built.Add(500))
            {
                plan.BuildService(BuildingModel.Preschool);
                plan.BuildService(BuildingModel.PrimarySchool);
                plan.BuildService(BuildingModel.PolicePost);
            }
            if (city.PeakPopulation >= 2000 && city.Money >= 10000 && built.Add(2000))
            {
                plan.BuildService(BuildingModel.HighSchool);
                plan.BuildService(BuildingModel.PoliceStation);
                plan.BuildService(BuildingModel.Hospital);
                plan.BuildService(BuildingModel.FireStation);
                plan.BuildShore(BuildingModel.Harbor);
            }
            if (city.PeakPopulation >= 5000 && city.Money >= 5000 && built.Add(5000))
            {
                plan.BuildService(BuildingModel.University);
                plan.Zone(2, new[] { BuildingModel.OfficeTower, BuildingModel.ShoppingMall });
            }
        }

        private static double Percent(int count, int population) => population == 0 ? 0 : count * 100d / population;

        private enum Cost { Road, Power, Zones, Services, Water }

        private sealed class CityPlan
        {
            private readonly Queue<(int X, int Z)> _lots;
            private readonly Queue<(int X, int Z)> _shore;
            private int _consumers;
            private int _plants;
            public readonly CitySimulation City = new CitySimulation(seed: 1);
            public readonly long[] Capex = new long[5];
            public readonly List<string> BuildLog = new List<string>();
            public readonly (int X, int Z) Origin;
            public int LowestAfterBuild { get; private set; } = int.MaxValue;
            public int LotsLeft => _lots.Count;
            public int ShoreLeft => _shore.Count;
            private readonly int _streetCount;
            private readonly int _streetDepth;
            public int Homes { get; private set; }
            public int Parks { get; private set; }

            public CityPlan(int streetCount = StreetCount, int streetDepth = StreetDepth, int shoreLots = 3)
            {
                _streetCount = streetCount;
                _streetDepth = streetDepth;
                Origin = FindSite(streetCount, streetDepth, shoreLots);
                var lots = (from street in Enumerable.Range(0, streetCount)
                            from dz in Enumerable.Range(1, streetDepth)
                            from side in new[] { 0, 2 }
                            select (X: Origin.X + street * 3 + side, Z: Origin.Z + dz)).ToArray();
                var shore = lots.Where(p => p.Z == Origin.Z + streetDepth &&
                    CitySimulation.TryHarborFacing(p.X, p.Z, out _, out _, out _)).Take(shoreLots).ToArray();
                Assert.Equal(shoreLots, shore.Length);
                _shore = new Queue<(int, int)>(shore);
                _lots = new Queue<(int, int)>(lots.Except(shore));
            }

            public void Zone(int count, BuildingModel[] mix)
            {
                for (int i = 0; i < count; i++) BuildConsumer(mix[i % mix.Length], Cost.Zones);
            }

            public void BuildService(BuildingModel model) => BuildConsumer(model, Cost.Services);
            public void BuildShore(BuildingModel model) =>
                BuildConsumer(model, model == BuildingModel.Harbor ? Cost.Services : Cost.Water, shore: true);

            private void BuildConsumer(BuildingModel model, Cost cost, bool shore = false)
            {
                var power = City.PowerNetworkTotals();
                if (_consumers == _plants * 60 || power.Capacity - power.Used < 60)
                {
                    BuildLot(_lots.Dequeue(), CellType.PowerPlant, BuildingModel.Default, Cost.Power);
                    _plants++;
                }

                BuildLot((shore ? _shore : _lots).Dequeue(), BuildingCatalog.Get(model).Type, model, cost);
                _consumers++;
                if (BuildingCatalog.Get(model).Type == CellType.Residential) Homes++;
                if (model == BuildingModel.SmallPark) Parks++;
                if (cost != Cost.Zones || model == BuildingModel.OfficeTower || model == BuildingModel.ShoppingMall)
                    BuildLog.Add($"{model}@{City.TickCount + 1}");
            }

            private void BuildLot((int X, int Z) lot, CellType type, BuildingModel model, Cost cost)
            {
                int street = Origin.X + (lot.X - Origin.X) / 3 * 3 + 1;
                for (int x = Origin.X + 1; x <= street; x++) BuildRoadIfEmpty(x, Origin.Z);
                for (int z = Origin.Z + 1; z <= lot.Z; z++) BuildRoadIfEmpty(street, z);
                Build(lot.X, lot.Z, type, model, cost);
            }

            private void BuildRoadIfEmpty(int x, int z)
            {
                if (City.GetCell(x, z).Type == CellType.Empty)
                    Build(x, z, CellType.Road, BuildingModel.Default, Cost.Road);
            }

            private void Build(int x, int z, CellType type, BuildingModel model, Cost cost)
            {
                int before = City.Money;
                Assert.Equal(CellType.Empty, City.GetCell(x, z).Type);
                Assert.True(City.PeakPopulation >= BuildingCatalog.UnlockPopulation(model));
                bool built = type == CellType.School ? City.TryPlaceLegacySchoolForEconomy(x, z, model) :
                    ServiceCatalog.CivicTier(model) == 2 ? City.TryPlaceLegacyCivicServiceForEconomy(x, z, model) :
                    City.TrySetCell(x, z, type, model);
                Assert.True(built,
                    $"Cannot build {type}/{model} at ({x}, {z}), turn {City.TickCount + 1}, cash {before}.");
                Capex[(int)cost] += before - City.Money;
                LowestAfterBuild = Math.Min(LowestAfterBuild, City.Money);
            }

            public (int Road, int Power, int Services, int Water) Upkeep()
            {
                int roads = 0, services = 0, water = 0;
                foreach (int index in City.OccupiedIndices)
                {
                    var cell = City.GetCell(index / CitySimulation.GridSize, index % CitySimulation.GridSize);
                    if (cell.Type == CellType.Road) roads++;
                    if (cell.Model == BuildingModel.WaterPump || cell.Model == BuildingModel.SewagePlant)
                        water += BuildingCatalog.ServiceUpkeep(cell.Model);
                    else if (BuildingCatalog.IsPublicService(cell.Type))
                        services += BuildingCatalog.ServiceUpkeep(cell.Model);
                }
                // Tick keeps these two rates private or inline. The report reconciles them against actual net income.
                return (roads * 2, _plants * CitySimulation.PowerPlantUpkeep, services, water);
            }

            private static (int X, int Z) FindSite(int streetCount, int streetDepth, int shoreLots)
            {
                int width = streetCount * 3;
                for (int z = 420; z >= 180; z--)
                for (int x = 150; x < 350; x++)
                {
                    int shore = 0;
                    for (int dx = 0; dx < width && shore < shoreLots; dx++)
                        if (dx % 3 != 1 && CitySimulation.TryHarborFacing(x + dx, z + streetDepth, out _, out _, out _))
                            shore++;
                    if (shore < shoreLots) continue;
                    if (Enumerable.Range(x, width).All(cx =>
                        Enumerable.Range(z, streetDepth + 1).All(cz => CitySimulation.IsBuildable(cx, cz))))
                        return (x, z);
                }
                throw new InvalidOperationException("No connected land for the economy report and its three shore lots.");
            }
        }
    }
}
