using System;
using System.Collections.Generic;
using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace XCity.Tests
{
    [CollectionDefinition("Utility performance", DisableParallelization = true)]
    public sealed class UtilityPerformanceCollection { }

    [Collection("Utility performance")]
    public sealed class UtilityPerfTests
    {
        private readonly ITestOutputHelper _output;

        public UtilityPerfTests(ITestOutputHelper output) => _output = output;

        [Fact]
        public void LargeCity_UtilityRefreshAfterRoadBuild()
        {
            CitySimulation city = CreateLargeCity(out int occupied);
            var elapsed = new double[21];
            var allocated = new long[elapsed.Length];
            for (int i = -8; i < elapsed.Length; i++)
            {
                long bytes = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                bool built = city.TrySetCell(256, 257, CellType.Road);
                ReadDerivedState(city);
                double milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (i >= 0)
                {
                    elapsed[i] = milliseconds;
                    allocated[i] = GC.GetAllocatedBytesForCurrentThread() - bytes;
                }
                Assert.True(built);
                Assert.True(city.TryUndoBuild());
                ReadDerivedState(city);
            }

            Array.Sort(elapsed);
            Array.Sort(allocated);
            _output.WriteLine($"{occupied:N0} occupied tiles; median {elapsed[10]:F3} ms, p90 {elapsed[18]:F3} ms; " +
                $"median allocated {allocated[10]:N0} bytes per road build + derived reads.");
        }

        [Fact]
        public void LargeCity_UtilityAndServiceStateMatchesReference()
        {
            CitySimulation city = CreateLargeCity(out _);
            var states = new List<ulong> { Fingerprint(city) };
            Assert.True(city.TrySetCell(256, 257, CellType.Road));
            states.Add(Fingerprint(city));
            Assert.True(city.TrySetCell(255, 256, CellType.Empty));
            states.Add(Fingerprint(city));
            Assert.True(city.TryUndoBuild());
            states.Add(Fingerprint(city));
            Assert.True(city.TryUndoBuild());
            states.Add(Fingerprint(city));
            city.Tick();
            states.Add(Fingerprint(city));
            _output.WriteLine(string.Join(", ", states.ConvertAll(state => $"0x{state:X16}UL")));
            // Golden values captured on 6f1cdab before replacing the utility algorithms; re-captured for land
            // value tax, utility capacity 80 (2e), the garbage penalty (2d: no facilities here) and the
            // administration cost and the power plant rebalance (2e), and the late-game rebalance.
            // 5a replaces whole-network load and employment in the fingerprint with commute assignments
            // and per-road load. In 5c, truck trips change per-road load and rerouting. The two undo
            // steps still reproduce the previous states exactly. 6d changes school enrollment, the
            // work-age population and happiness in the absence of schools or healthcare.
            // The budget rebalance changes cash after the first tick; growth adds freight and staffing to demand.
            Assert.Equal(new[]
            {
                0x4314330BA5F91A17UL, 0x13B2769BBC415E0BUL, 0xD08AF6B063628D9CUL,
                0x13B2769BBC415E0BUL, 0x4314330BA5F91A17UL, 0x562430F7625D46B1UL
            }, states);
        }

        [Fact]
        public void LargeCity_TickPathTrafficAndUndo()
        {
            CitySimulation city = CreateLargeCity(out int occupied);
            _output.WriteLine($"Fixture: {occupied:N0} occupied cells");
            Measure("Tick", city.Tick);

            var route = new List<int>(CitySimulation.GridSize * 2);
            void FindPath()
            {
                if (!city.Roads.TryFindPath(150, 160, 270, 258, route))
                    throw new InvalidOperationException("Benchmark route must reach its destination.");
            }
            Measure("TryFindPath", FindPath);
            Assert.Equal(218, route.Count);

            CitySimulation trafficCity = CreateLargeCity(out _);
            Assert.True(trafficCity.TrySetCell(256, 257, CellType.Road));
            _ = trafficCity.UnpoweredZones;
            long trafficStarted = Stopwatch.GetTimestamp();
            long trafficBytes = GC.GetAllocatedBytesForCurrentThread();
            var slices = new List<double>();
            bool trafficReady;
            do
            {
                long sliceStarted = Stopwatch.GetTimestamp();
                trafficReady = trafficCity.AdvanceTraffic();
                slices.Add(Stopwatch.GetElapsedTime(sliceStarted).TotalMilliseconds);
            }
            while (!trafficReady);
            slices.Sort();
            Assert.True(slices.Count > 1);
            _output.WriteLine($"Traffic: {slices.Count:N0} slices, p90 {slices[slices.Count * 9 / 10]:F3} ms, " +
                $"max {slices[slices.Count - 1]:F3} ms, total {Stopwatch.GetElapsedTime(trafficStarted).TotalMilliseconds:F0} ms, " +
                $"allocated {GC.GetAllocatedBytesForCurrentThread() - trafficBytes:N0} bytes.");

            CitySimulation undoCity = CreateLargeCity(out _);
            Measure("Undo road build (one tile)", () =>
            {
                if (!undoCity.TryUndoBuild()) throw new InvalidOperationException("Benchmark undo must succeed.");
            }, () => Assert.True(undoCity.TrySetCell(256, 257, CellType.Road)));
        }

        [Fact]
        public void LargeCity_TicksAndFarRouteMatchReference()
        {
            CitySimulation city = CreateLargeCity(out _);
            var route = new List<int>();
            Assert.True(city.Roads.TryFindPath(150, 160, 270, 258, route));
            ulong path = 14695981039346656037UL;
            foreach (int step in route) path = unchecked((path ^ (uint)step) * 1099511628211UL);
            Assert.Equal(0xB130B91B09D9AA5BUL, path);
            Assert.True(city.TrySetCell(256, 257, CellType.Residential));
            Assert.True(city.TrySetCell(257, 257, CellType.Industrial));
            // Golden values captured on 2449372 with two newly zoned cells; money re-captured when tax
            // started following land value and when utility capacity doubled (random states and money
            // unchanged; only the water state in the fingerprint moved) and when the garbage penalty cut
            // taxable income in this unserved city (2d), and for the administration cost and power plant
            // upkeep (2e), and for the late-game rebalance (5x service upkeep, admin 1.2 per resident past
            // 10,000). In 5a, local congestion, land value and reachable jobs change tax and the fingerprint.
            // 5c adds truck load to those roads and reduces tax on lots without a freight connection.
            // 6d recalculates workers from ages, lowers happiness for missing schools/healthcare, and
            // applies qualification shortages to business tax. The route hash and random states stay the same.
            // The budget rebalance raises administration for this fixture by 346,780 per tick.
            // Five ticks are still before the first midnight after the clock change to 960 ticks/day.
            // Demand scores change with the growth model; cash, routes and RNG stay at the budget reference.
            var expected = new (ulong Fingerprint, int Money, long RandomState)[]
            {
                (0xCE3765CED0DA90F1UL, 152115, 2647435461),
                (0x91505BEC82A1BF2DUL, -695670, 307599695),
                (0x91505BEC82A1BF2DUL, -1543455, 2398689233),
                (0x91505BEC82A1BF2DUL, -2391240, 745495504),
                (0x91505BEC82A1BF2DUL, -3239025, 632435482)
            };
            var actual = new List<(ulong Fingerprint, int Money, long RandomState)>();
            foreach (var state in expected)
            {
                city.Tick();
                actual.Add((Fingerprint(city), city.Money, city.CreateSnapshot().randomState));
            }
            foreach (var state in actual)
                _output.WriteLine($"(0x{state.Fingerprint:X16}UL, {state.Money}, {state.RandomState}),");
            Assert.Equal(expected, actual);
        }

        private void Measure(string label, Action operation, Action prepare = null)
        {
            var elapsed = new double[21];
            var allocated = new long[elapsed.Length];
            for (int i = -8; i < elapsed.Length; i++)
            {
                prepare?.Invoke();
                long bytes = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                operation();
                double milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (i < 0) continue;
                elapsed[i] = milliseconds;
                allocated[i] = GC.GetAllocatedBytesForCurrentThread() - bytes;
            }

            Array.Sort(elapsed);
            Array.Sort(allocated);
            _output.WriteLine($"{label}: median {elapsed[10]:F3} ms; p90 {elapsed[18]:F3} ms; median allocated {allocated[10]:N0} bytes.");
        }

        private static void ReadDerivedState(CitySimulation city)
        {
            _ = city.UnpoweredZones;
            _ = city.HasWater(256, 256);
            _ = city.HasSewage(256, 256);
            _ = city.GetCoverage(256, 256);
            _ = city.GetTrafficLoad(256, 256);
        }

        private static CitySimulation CreateLargeCity(out int occupied)
        {
            var indices = new List<int>();
            var cells = new List<CityCell>();
            int shorelineUtilities = 0;
            for (int x = 105; x <= 407; x++)
            for (int z = 105; z <= 407; z++)
            {
                if ((x == 256 && z == 257) || !CitySimulation.IsBuildable(x, z)) continue;
                CityCell cell;
                if (x % 3 == 0 || z % 24 == 16)
                    cell = new CityCell { Type = CellType.Road };
                else if (shorelineUtilities < 24 && CitySimulation.TryHarborFacing(x, z, out _, out _, out _))
                    cell = Developed(shorelineUtilities++ % 2 == 0 ? BuildingModel.WaterPump : BuildingModel.SewagePlant);
                else if ((z + x * 9) % 14 == 0)
                    cell = new CityCell { Type = CellType.PowerPlant, Level = 1, Height = CitySimulation.PowerPlantHeight };
                else
                {
                    int kind = (x * 59 + z * 127) % 149;
                    BuildingModel model = kind switch
                    {
                        0 => BuildingModel.University,
                        1 => BuildingModel.Preschool,
                        2 => BuildingModel.PoliceStation,
                        3 => BuildingModel.Hospital,
                        4 => BuildingModel.FireStation,
                        < 40 => BuildingModel.Factory,
                        < 72 => BuildingModel.HighStreet,
                        _ => BuildingModel.Apartment
                    };
                    cell = Developed(model);
                    if (cell.Type == CellType.Residential) cell.Level = 2 + ((x ^ z) & 1);
                }
                indices.Add(CitySimulation.CellIndex(x, z));
                cells.Add(cell);
            }

            Assert.Equal(24, shorelineUtilities);
            occupied = indices.Count;
            Assert.True(occupied > 70000);
            Assert.True(CitySimulation.TryRestore(new CitySnapshot
            {
                schemaVersion = CitySimulation.CurrentSchemaVersion,
                money = 1000000,
                randomState = 1,
                cellIndices = indices.ToArray(),
                cells = cells.ToArray()
            }, out var city));
            Assert.Equal(0, city.DroppedCellsOnLoad);
            return city;
        }

        private static CityCell Developed(BuildingModel model)
        {
            var entry = BuildingCatalog.Get(model);
            return new CityCell { Type = entry.Type, Model = model, Height = entry.Height, Level = 1 };
        }

        private static ulong Fingerprint(CitySimulation city)
        {
            while (!city.AdvanceTraffic(int.MaxValue)) { }
            ulong hash = 14695981039346656037UL;
            for (int x = 100; x <= 412; x++)
            for (int z = 100; z <= 412; z++)
            {
                Add((int)city.GetZoneStatus(x, z));
                Add(city.HasWater(x, z) ? 1 : 0);
                Add(city.HasSewage(x, z) ? 1 : 0);
                Add((int)city.GetCoverage(x, z));
                Add(city.GetSchoolStudents(x, z));
                Add(city.GetTrafficLoad(x, z));
                Add(city.GetHappiness(x, z));
            }
            Add(city.UnpoweredZones);
            Add(city.Jobs);
            Add(city.EmploymentPercent);
            Add(city.ResidentialDemand);
            Add(city.CommercialDemand);
            Add(city.IndustrialDemand);
            Add(city.AverageHappiness);
            Add(city.LastNetIncome);
            return hash;

            void Add(int value) => hash = unchecked((hash ^ (uint)value) * 1099511628211UL);
        }
    }
}
