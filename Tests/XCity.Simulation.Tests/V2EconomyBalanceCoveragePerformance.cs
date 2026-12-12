using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    internal sealed partial class V2EconomyBalanceCity
    {
        internal void ConnectCoverageLots()
        {
            // Reserve connected frontage for the widest campuses, after reaching the audit tick.
            const int z = MainStreet - 3 * BlockDepth;
            Assert.True(BuildRoad(480, z, 560, z));
            Assert.True(BuildRoad(560, z, 560, 390));
        }
    }

    public sealed partial class V2EconomyBalanceBench
    {
        [Fact]
        public void CoverageForecastPerformanceOptionallyReports()
        {
            if (Environment.GetEnvironmentVariable("XCITY_BALANCE_BENCH") != "1") return;

            using var csv = File.CreateText(Path.Combine(ReportDirectory(), "coverage-preview-performance.csv"));
            csv.WriteLine("city,seed,population,buildings,model,first_ms,first_bytes,median_ms,p95_ms,min_bytes,max_bytes,predicted,actual");
            string path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../Assets/Resources/XCityDemoCityV2.json"));
            var snapshot = JsonSerializer.Deserialize<CitySnapshotV2>(File.ReadAllText(path),
                new JsonSerializerOptions { IncludeFields = true });
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var demo));
            MeasureCity(demo.Economy, "demo", null, csv);

            foreach (uint seed in Seeds)
            {
                var city = new V2EconomyBalanceCity(BalanceScenario.Expansion, seed, new DistrictManagerV2(768),
                    reserveCoverageLots: true);
                for (int tick = 1; tick < DecisionTick; tick++)
                {
                    if (IsExpansionTick(tick)) city.Expand(tick);
                    city.StepServiceVehicles();
                    city.Economy.Tick();
                }
                city.ConnectCoverageLots();
                MeasureCity(city.Economy, "expansion", seed, csv);
            }
        }

        private static void MeasureCity(CityEconomyV2 city, string name, uint? seed, TextWriter csv)
        {
            var buildings = city.Buildings;
            var roads = buildings.Roads;
            var ids = new List<EntityId>();
            var edges = new List<EntityId>();
            roads.CopyEdgeIds(edges);
            // Prefer active neighborhoods. Use the remaining roads for models with larger lots.
            buildings.CopyIds(ids);
            var neighborhoodEdges = ids.Select(id => buildings.GetSimulationRef(id))
                .Where(b => b.Type == CellType.Residential && b.ResidentCount > 0 && b.Access.IsValid)
                .Select(b => b.Access.EdgeId).Concat(edges).Distinct().ToArray();

            foreach (var model in Enum.GetValues<BuildingModel>())
            {
                var kind = ServiceCoverageV2.PlacementForecastKind(model);
                if (kind == CoverageV2.None) continue;
                var (point, quote) = FindSite(model);
                int before = RefreshAndCount(kind);
                long firstBytes = GC.GetAllocatedBytesForCurrentThread();
                long firstStart = Stopwatch.GetTimestamp();
                int forecast = ServiceCoverageV2.ForecastAdditionalResidents(city, quote);
                double firstMs = Stopwatch.GetElapsedTime(firstStart).TotalMilliseconds;
                firstBytes = GC.GetAllocatedBytesForCurrentThread() - firstBytes;
                for (int warmup = 0; warmup < 12; warmup++)
                    forecast = ServiceCoverageV2.ForecastAdditionalResidents(city, quote);

                var durations = new double[21];
                long minBytes = long.MaxValue, maxBytes = 0;
                for (int i = 0; i < durations.Length; i++)
                {
                    long bytes = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    forecast = ServiceCoverageV2.ForecastAdditionalResidents(city, quote);
                    durations[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
                    minBytes = Math.Min(minBytes, bytes);
                    maxBytes = Math.Max(maxBytes, bytes);
                }
                Array.Sort(durations);

                Assert.True(buildings.TryPlaceManual(model, point, 0, 1, out var placed), model.ToString());
                int actual = RefreshAndCount(kind) - before;
                Assert.True(placed.Undo());
                Assert.Equal(actual, forecast);
                csv.WriteLine(FormattableString.Invariant(
                    $"{name},{seed},{city.Population},{ids.Count - 1},{model},{firstMs:F4},{firstBytes},{durations[10]:F4},{durations[19]:F4},{minBytes},{maxBytes},{forecast},{actual}"));
            }

            (Vec2, BuildingEntity) FindSite(BuildingModel model)
            {
                var failures = new HashSet<BuildingPlacementFailure>();
                foreach (var id in neighborhoodEdges)
                {
                    if (!roads.TryGetEdge(id, out var edge) || edge.Kind is RoadKind.Highway or RoadKind.HighwayRamp) continue;
                    for (float distance = 16; distance <= edge.Length - 16; distance += 12)
                    {
                        edge.Curve.SampleAtDistance(distance, out var p, out var tangent);
                        var normal = new Vec2(tangent.X, tangent.Z).PerpRight;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            var point = new Vec2(p.X, p.Z) + normal * (side * 14);
                            if (buildings.TryQuoteManualPlacement(model, point, 0, 1, out var quote, out var failure) &&
                                quote.Access.IsValid && quote.Access.EdgeId == id)
                                return (point, quote);
                            failures.Add(failure);
                        }
                    }
                }
                throw new InvalidOperationException(
                    $"No placement for {model} in {name}, seed {seed}, funds {city.AvailableFunds}. {string.Join(", ", failures)}.");
            }

            int RefreshAndCount(CoverageV2 kind)
            {
                city.Utilities.RefreshUtilities(city.Hour, city.GlobalPolicies,
                    city.Events.PowerDemandMultiplier, city.Events.WaterDemandMultiplier);
                city.Services.Refresh(buildings, city.Districts, city.GlobalPolicies);
                buildings.CopyIds(ids);
                return ids.Sum(id =>
                {
                    ref var home = ref buildings.GetSimulationRef(id);
                    return home.Type == CellType.Residential && (home.Coverage & kind) != 0 ? home.ResidentCount : 0;
                });
            }
        }
    }
}
