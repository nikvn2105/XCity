using System;
using System.IO;
using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class Wave5PerfExportPolishTests
    {
        private static readonly JsonSerializerOptions JsonFields = new JsonSerializerOptions { IncludeFields = true };
        private static string Encode(object value) => JsonSerializer.Serialize(value, value.GetType(), JsonFields);

        private static object Decode(string json, Type type)
        {
            try { return JsonSerializer.Deserialize(json, type, JsonFields); }
            catch (JsonException ex) { throw new FormatException("Invalid save JSON.", ex); }
        }

        [Fact]
        public void ExportAndImportRoundTripPreservesCityState()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, 45_000, sandbox: false);
            for (int i = 0; i < 6; i++) city.Economy.Tick();

            int expectedMoney = city.Economy.Money;
            int expectedNodes = city.Roads.NodeCount;
            int expectedEdges = city.Roads.EdgeCount;
            long expectedTicks = city.Economy.TickCount;

            string json = CitySavePortabilityV2.ExportToJson(city, "Hà Nội Mới", Encode);
            Assert.False(string.IsNullOrWhiteSpace(json));

            var status = CitySavePortabilityV2.ValidateAndImport(json, Decode, out var imported, out var summary);
            Assert.Equal(SavePortabilityStatus.Success, status);
            Assert.NotNull(imported);
            Assert.NotNull(summary);
            Assert.Equal("Hà Nội Mới", summary.name);
            Assert.Equal(CitySnapshotV2.CurrentFormat, summary.FormatVersion);
            Assert.Equal(expectedMoney, imported.Economy.Money);
            Assert.Equal(expectedNodes, imported.Roads.NodeCount);
            Assert.Equal(expectedEdges, imported.Roads.EdgeCount);
            Assert.Equal(expectedTicks, imported.Economy.TickCount);
        }

        [Fact]
        public void ExportToFileAndImportFromFileRoundTrip()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "xcity-wave5-export-" + Guid.NewGuid().ToString("N"));
            try
            {
                var city = RestoredCityV2.Create(MapSpec.Classic, 33_500, sandbox: true);
                var exportStatus = CitySavePortabilityV2.ExportToFile(city, "Sài Gòn 2050", tempDir, Encode, out string writtenPath);

                Assert.Equal(SavePortabilityStatus.Success, exportStatus);
                Assert.NotNull(writtenPath);
                Assert.True(File.Exists(writtenPath));
                Assert.EndsWith(CitySavePortabilityV2.ExportFileExtension, writtenPath, StringComparison.OrdinalIgnoreCase);

                string latest = CitySavePortabilityV2.FindLatestExportFile(tempDir);
                Assert.Equal(writtenPath, latest);

                var importStatus = CitySavePortabilityV2.ImportFromFile(latest, Decode, out var restored, out var summary);
                Assert.Equal(SavePortabilityStatus.Success, importStatus);
                Assert.NotNull(restored);
                Assert.Equal("Sài Gòn 2050", summary.name);
                Assert.True(restored.Economy.Sandbox);
                Assert.Equal(33_500, restored.Economy.Money);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
        }

        [Fact]
        public void ValidateAndImportRejectsInvalidAndUnsupportedPayloadsSafely()
        {
            Assert.Equal(SavePortabilityStatus.EmptyInput,
                CitySavePortabilityV2.ValidateAndImport("   ", Decode, out var c1, out _));
            Assert.Null(c1);

            Assert.Equal(SavePortabilityStatus.InvalidJson,
                CitySavePortabilityV2.ValidateAndImport("not-json-at-all", Decode, out var c2, out _));
            Assert.Null(c2);

            Assert.Equal(SavePortabilityStatus.MissingSummaryOrCity,
                CitySavePortabilityV2.ValidateAndImport("{}", Decode, out var c3, out _));
            Assert.Null(c3);

            Assert.Equal(SavePortabilityStatus.InvalidJson,
                CitySavePortabilityV2.ValidateAndImport("{\"summary\":{broken},\"city\":{}}", Decode, out var c4, out _));
            Assert.Null(c4);

            // Future unsupported format version
            var city = RestoredCityV2.Create(MapSpec.Classic);
            string validJson = CitySavePortabilityV2.ExportToJson(city, "Test", Encode);
            string futureVersionJson = validJson.Replace(
                $"\"FormatVersion\":{CitySnapshotV2.CurrentFormat}",
                $"\"FormatVersion\":{CitySnapshotV2.CurrentFormat + 5}");
            Assert.Equal(SavePortabilityStatus.UnsupportedVersion,
                CitySavePortabilityV2.ValidateAndImport(futureVersionJson, Decode, out var c5, out _));
            Assert.Null(c5);

            // Legacy unsupported format version (v1)
            string oldVersionJson = validJson.Replace(
                $"\"FormatVersion\":{CitySnapshotV2.CurrentFormat}",
                "\"FormatVersion\":1");
            Assert.Equal(SavePortabilityStatus.UnsupportedVersion,
                CitySavePortabilityV2.ValidateAndImport(oldVersionJson, Decode, out var c6, out _));
            Assert.Null(c6);

            // Corrupted entity index inside valid JSON envelope
            string corruptedJson = validJson.Replace("\"Index\":0,", "\"Index\":99999999,");
            var corruptedStatus = CitySavePortabilityV2.ValidateAndImport(corruptedJson, Decode, out var c7, out _);
            Assert.Equal(SavePortabilityStatus.CorruptedCityData, corruptedStatus);
            Assert.Null(c7);
        }

        [Fact]
        public void InvalidImportNeverCorruptsExistingSlotStore()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "xcity-wave5-slot-" + Guid.NewGuid().ToString("N"));
            try
            {
                string slotPath = Path.Combine(tempDir, "slot-1.v2.json");
                var store = new CitySnapshotStoreV2(slotPath, Encode, Decode);
                var original = RestoredCityV2.Create(MapSpec.Classic, 88_800);
                store.Write(original, "Đà Nẵng");

                // Attempt invalid import — must fail before touching the slot store.
                var status = CitySavePortabilityV2.ValidateAndImport("{\"summary\":{},\"city\":{}}", Decode, out var badCity, out _);
                Assert.NotEqual(SavePortabilityStatus.Success, status);
                Assert.Null(badCity);

                // Existing slot remains untouched and fully loadable.
                Assert.Equal(SnapshotLoadResult.Success, store.Load(out var reloaded));
                Assert.Equal(88_800, reloaded.Economy.Money);
                Assert.Equal("Đà Nẵng", store.ReadSummary().name);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
        }

        [Fact]
        public void AdaptiveBudgetTightensForFarZoomAndMegacityPopulation()
        {
            var closeSmall = AdaptiveAgentBudget.Evaluate(
                cameraDistance: 75f,
                population: 2_500,
                activeVehicleCount: 250,
                activeCitizenCount: 180,
                graphicsLevel: 2);

            var farMegacity = AdaptiveAgentBudget.Evaluate(
                cameraDistance: 540f,
                population: 125_000,
                activeVehicleCount: 5_000,
                activeCitizenCount: 2_200,
                graphicsLevel: 2);

            Assert.Equal(1, closeSmall.VehicleSampleStride);
            Assert.True(closeSmall.DrawVehicleLights);
            Assert.True(closeSmall.MaxVisibleCitizens > 0);

            Assert.True(farMegacity.MaxVisibleVehicles < closeSmall.MaxVisibleVehicles);
            Assert.True(farMegacity.MaxVisibleVehicles <= 500);
            Assert.True(farMegacity.VehicleSampleStride >= 3);
            Assert.Equal(0, farMegacity.MaxVisibleCitizens);
            Assert.False(farMegacity.DrawVehicleLights);
        }

        [Fact]
        public void AdaptiveBudgetRespectsGraphicsQualityLevels()
        {
            var low = AdaptiveAgentBudget.Evaluate(200f, 110_000, 3_000, 1_000, graphicsLevel: 0);
            var med = AdaptiveAgentBudget.Evaluate(200f, 110_000, 3_000, 1_000, graphicsLevel: 1);
            var high = AdaptiveAgentBudget.Evaluate(200f, 110_000, 3_000, 1_000, graphicsLevel: 2);
            var ultra = AdaptiveAgentBudget.Evaluate(200f, 110_000, 3_000, 1_000, graphicsLevel: 3);

            Assert.True(low.MaxVisibleVehicles < med.MaxVisibleVehicles);
            Assert.True(med.MaxVisibleVehicles < high.MaxVisibleVehicles);
            Assert.True(high.MaxVisibleVehicles < ultra.MaxVisibleVehicles);
            Assert.False(low.DrawVehicleLights);
            Assert.True(high.DrawVehicleLights);
        }

        [Fact]
        public void ShouldRenderAgentEnforcesDistanceBudgetAndDeterministicStride()
        {
            float maxDistSq = 200f * 200f;

            // Within distance, budget, and matching stride
            Assert.True(AdaptiveAgentBudget.ShouldRenderAgent(0, 50f, 50f, maxDistSq, 3, 10, 100));
            Assert.True(AdaptiveAgentBudget.ShouldRenderAgent(6, 50f, 50f, maxDistSq, 3, 10, 100));

            // Filtered deterministically by stride
            Assert.False(AdaptiveAgentBudget.ShouldRenderAgent(1, 50f, 50f, maxDistSq, 3, 10, 100));
            Assert.False(AdaptiveAgentBudget.ShouldRenderAgent(2, 50f, 50f, maxDistSq, 3, 10, 100));

            // Culled by distance
            Assert.False(AdaptiveAgentBudget.ShouldRenderAgent(0, 210f, 0f, maxDistSq, 1, 10, 100));

            // Capped by budget
            Assert.False(AdaptiveAgentBudget.ShouldRenderAgent(0, 10f, 10f, maxDistSq, 1, 100, 100));
        }

        [Fact]
        public void AdaptiveBudgetEvaluationAndCullingAreZeroAllocation()
        {
            // Warm up JIT
            var warmup = AdaptiveAgentBudget.Evaluate(360f, 105_000, 4_000, 1_500, 2);
            _ = AdaptiveAgentBudget.ShouldRenderAgent(12, 40f, 60f, warmup.VehicleCullDistanceSq, warmup.VehicleSampleStride, 0, warmup.MaxVisibleVehicles);

            long before = GC.GetAllocatedBytesForCurrentThread();
            int kept = 0;
            for (int f = 0; f < 30; f++)
            {
                var budget = AdaptiveAgentBudget.Evaluate(120f + f * 15f, 110_000, 3_500, 1_200, 2);
                for (int i = 0; i < 200; i++)
                {
                    if (AdaptiveAgentBudget.ShouldRenderAgent(i, i * 2f, i, budget.VehicleCullDistanceSq, budget.VehicleSampleStride, kept, budget.MaxVisibleVehicles))
                        kept++;
                }
                kept = 0;
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, allocated);
        }

        [Fact]
        public void CityEconomySteadyStateTickIsZeroAllocation()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, 100_000, sandbox: false);
            // Warm up internal caches, dictionaries, and JIT on steady ticks
            for (int i = 0; i < 12; i++) city.Economy.Tick();

            // Measure steady-state non-periodic tick (no new building growth/day rollover)
            while (city.Economy.TickCount % 10 == 0 ||
                   GameClock.DayAt(city.Economy.TickCount) != GameClock.DayAt(city.Economy.TickCount + 1))
            {
                city.Economy.Tick();
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            city.Economy.Tick();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, allocated);
        }

        [Fact]
        public void Wave5VietnameseStringsAreCompleteAndLocalized()
        {
            Assert.False(string.IsNullOrWhiteSpace(UiText.SettingsHaptics));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ExportSave));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ImportSave));
            Assert.False(string.IsNullOrWhiteSpace(UiText.PropBrushTitle));
            Assert.False(string.IsNullOrWhiteSpace(UiText.WaterfrontQuayTitle));
            Assert.False(string.IsNullOrWhiteSpace(UiText.WaterfrontQuayBuilt));
            Assert.Equal("Thưa", UiText.PropBrushDensity(0));
            Assert.Equal("Vừa", UiText.PropBrushDensity(1));
            Assert.Equal("Dày", UiText.PropBrushDensity(2));
            Assert.Contains("m", UiText.PropBrushRadius(16));
            Assert.Contains("m", UiText.QuayWidth(5f));

            foreach (SavePortabilityStatus status in Enum.GetValues(typeof(SavePortabilityStatus)))
            {
                if (status == SavePortabilityStatus.Success) continue;
                string msg = UiText.ImportSaveError(status);
                Assert.False(string.IsNullOrWhiteSpace(msg));
            }
        }
    }
}
