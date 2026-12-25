using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using XCity.V2;
using Xunit;
using Xunit.Abstractions;

namespace XCity.Tests
{
    public sealed class V2ResidentRegistryTests
    {
        private readonly ITestOutputHelper _output;
        public V2ResidentRegistryTests(ITestOutputHelper output) => _output = output;

        private static readonly JsonSerializerOptions Fields = new JsonSerializerOptions { IncludeFields = true };
        private static string Encode(object value) => JsonSerializer.Serialize(value, value.GetType(), Fields);
        private static object Decode(string json, Type type) => JsonSerializer.Deserialize(json, type, Fields);

        [Theory]
        [InlineData(0, ResidentAgeGroup.Age0To2)]
        [InlineData(3, ResidentAgeGroup.Age3To5)]
        [InlineData(6, ResidentAgeGroup.Age6To11)]
        [InlineData(12, ResidentAgeGroup.Age12To14)]
        [InlineData(15, ResidentAgeGroup.Age15To17)]
        [InlineData(18, ResidentAgeGroup.Age18To24)]
        [InlineData(25, ResidentAgeGroup.Age25To44)]
        [InlineData(45, ResidentAgeGroup.Age45To64)]
        [InlineData(65, ResidentAgeGroup.Age65Plus)]
        public void BirthdaysChangeGroupAtExactBoundary(int age, ResidentAgeGroup group)
        {
            Assert.Equal(age, ResidentRegistryV2.AgeAt(-7, -7 + age * 30));
            Assert.Equal(group, ResidentRegistryV2.GroupAtAge(age));
        }

        [Fact]
        public void LegacyTeenGroupSplitsByBirthdayAndSurvivesAnotherSave()
        {
            var home = new EntityId(2, 1);
            var saved = new SavedPopulationV2
            {
                DaysPerYear = 30, Seed = 4, NextResidentId = 3,
                Households = new[] { new SavedHouseholdV2 { Id = 1, Home = new SavedId(home) } },
                Residents = new[]
                {
                    new SavedResidentV2 { Id = 1, HouseholdId = 1, SurnameKey = 1, BirthDay = 1 - 14 * 30, TrackedAgeGroup = (ResidentAgeGroup)3 },
                    new SavedResidentV2 { Id = 2, HouseholdId = 1, SurnameKey = 1, BirthDay = 1 - 17 * 30, TrackedAgeGroup = (ResidentAgeGroup)3 }
                }
            };
            for (int i = 0; i < 2; i++)
            {
                var registry = ResidentRegistryV2.Restore(saved, 1, id => id == home);
                Assert.Equal(1, registry.HousedInAgeGroup(ResidentAgeGroup.Age12To14));
                Assert.Equal(1, registry.HousedInAgeGroup(ResidentAgeGroup.Age15To17));
                Assert.Equal(2, registry.HousedChildren);
                saved = (SavedPopulationV2)Decode(Encode(registry.Capture()), typeof(SavedPopulationV2));
                registry.StepAges(31, 2);
                Assert.Equal(1, registry.HousedChildren);
                Assert.Equal(1, registry.HousedInAgeGroup(ResidentAgeGroup.Age15To17));
                Assert.Equal(1, registry.HousedInAgeGroup(ResidentAgeGroup.Age18To24));
            }
        }

        [Fact]
        public void HouseholdsKeepIdentityThroughDisplacementAndRehousing()
        {
            var residents = new ResidentRegistryV2(145);
            var original = new EntityId(7, 1);
            var destination = new EntityId(7, 2);
            residents.AddResidents(original, new AgeGroups(1, 1, 0));
            Assert.True(residents.TryGetResident(2, out var child));
            Assert.Equal(1, child.CaregiverId);
            Assert.True(residents.TrySetHouseholdIncome(child.HouseholdId, 12));
            Assert.True(residents.TrySetAssignments(child.Id, new EntityId(4, 1), default));
            residents.Displace(original);
            residents.Displace(original);
            Assert.Equal(2, residents.Count);
            Assert.Equal(0, residents.HousedCount);
            Assert.True(residents.TryGetResident(child.Id, out var displaced));
            Assert.Equal(ResidentStatus.Displaced, displaced.Status);
            int budget = 4;
            Assert.Equal(0, residents.Rehouse(destination, 1, ref budget));
            Assert.Equal(2, residents.Rehouse(destination, 2, ref budget));
            var ids = new List<long>();
            residents.CopyResidentsAtHome(destination, ids);
            Assert.Equal(new long[] { 1, 2 }, ids);
            Assert.True(residents.TryGetResident(child.Id, out var moved));
            Assert.Equal(child.Name, moved.Name);
            Assert.Equal(child.AppearanceKey, moved.AppearanceKey);
            Assert.Equal(child.Gender, moved.Gender);
            Assert.Equal(child.BirthDay, moved.BirthDay);
            Assert.Equal(new EntityId(4, 1), moved.School);
            Assert.True(residents.TryGetHousehold(moved.HouseholdId, out var household));
            Assert.Equal(12, household.Income);
            Assert.Equal(destination, household.Home);
        }

        [Fact]
        public void NewbornJoinsTheParentsHouseholdAndAgesOnTheConfiguredCalendar()
        {
            var registry = new ResidentRegistryV2(145, daysPerYear: 12);
            var home = new EntityId(8, 1);
            registry.StepAges(21, 0);
            registry.AddResidents(home, new AgeGroups(0, 16, 0));
            Assert.Equal(1, registry.Births(home, 1, 0));
            Assert.True(registry.TryGetResident(17, out var child));
            Assert.Equal(21, child.BirthDay);
            Assert.Equal(0, child.Age);
            Assert.True(registry.TryGetResident(child.CaregiverId, out var carer));
            Assert.Equal(carer.HouseholdId, child.HouseholdId);
            Assert.Equal(carer.Surname, child.Surname);
            registry.StepAges(56, 128);
            Assert.True(registry.TryGetResident(child.Id, out var two));
            Assert.Equal(ResidentAgeGroup.Age0To2, two.AgeGroup);
            registry.StepAges(57, 128);
            Assert.True(registry.TryGetResident(child.Id, out var three));
            Assert.Equal(ResidentAgeGroup.Age3To5, three.AgeGroup);
            Assert.Equal(1, registry.HousedInAgeGroup(ResidentAgeGroup.Age3To5));
        }

        [Theory]
        [InlineData(3)]
        [InlineData(4)]
        public void LegacyMigrationKeepsEveryBuildingCountAndUsesSortedIdsAndMapSeed(int format)
        {
            var city = FlatCity();
            var upper = AddHome(city, 10, 14);
            var lower = AddHome(city, 2, 37);
            var legacy = CitySnapshotV2.Capture(city);
            legacy.FormatVersion = format;
            legacy.ResidentPopulation = null;
            legacy.Statistics.Population = 9999;
            string original = Encode(legacy);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(legacy, out var restored));
            Assert.Equal(original, Encode(legacy));
            Assert.Equal(51, restored.Economy.Population);
            Assert.Equal(51, restored.Economy.Residents.Count);
            Assert.Equal(37, restored.Buildings.GetSimulationRef(lower).ResidentCount);
            Assert.Equal(14, restored.Buildings.GetSimulationRef(upper).ResidentCount);
            var canonical = CitySnapshotV2.Capture(restored);
            Array.Reverse(legacy.Buildings);
            legacy.RandomState++;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(legacy, out var reordered));
            Assert.Equal(Encode(canonical.ResidentPopulation), Encode(CitySnapshotV2.Capture(reordered).ResidentPopulation));
            Assert.True(restored.Economy.Residents.TryGetResident(1, out var first));
            Assert.Equal(lower, first.Home);
            Assert.NotEmpty(first.Surname);
            Assert.Equal(unchecked((uint)city.Map.Seed), restored.Economy.Residents.Seed);

            var portable = new CitySavePortabilityV2.PortableSaveDocument
            {
                city = legacy, summary = new CitySaveSummary { FormatVersion = format, name = "Town", population = 9999 }
            };
            Assert.Equal(SavePortabilityStatus.Success, CitySavePortabilityV2.ValidateAndImport(Encode(portable), Decode, out _, out var summary));
            Assert.Equal(CitySnapshotV2.CurrentFormat, summary.FormatVersion);
            Assert.Equal(51, summary.population);
        }

        [Fact]
        public void IllnessDeathCollapseAndDemolitionKeepOneLedgerOfResidents()
        {
            var city = FlatCity();
            var first = AddHome(city, 2, 8);
            var second = AddHome(city, 4, 6);
            city.Economy.SyncResidentialBuildings();
            ref var home = ref city.Buildings.GetSimulationRef(first);
            city.Economy.Incidents.AddSevere(ref home, 2);
            var registry = city.Economy.Residents;
            var ids = new List<long>();
            registry.CopyResidentsAtHome(first, ids);
            var patients = ids.FindAll(id => registry.TryGetResident(id, out var person) && person.Health == ResidentHealth.SevereIllness);
            Assert.Equal(2, patients.Count);
            city.Economy.Incidents.Step(75);
            Assert.Equal(2, home.PendingDeceased);
            Assert.Equal(2, city.Economy.TodayDeaths);
            foreach (long id in patients) Assert.False(registry.TryGetResident(id, out _));
            Assert.Equal(12, city.Economy.Population);

            Assert.True(city.Economy.Incidents.Ignite(first));
            city.Economy.Incidents.Step(60);
            Assert.True(home.Collapsed);
            Assert.Equal(6, city.Economy.Population);
            Assert.Equal(12, registry.Count);
            Assert.True(city.Buildings.RemoveBuilding(first));
            Assert.True(city.Buildings.TryRemoveBuilding(second, out var undo, out var redo));
            Assert.Equal(0, city.Economy.Population);
            Assert.Equal(12, registry.Count);
            Assert.True(undo());
            Assert.Equal(0, city.Buildings.GetSimulationRef(second).ResidentCount);
            Assert.True(redo());
            Assert.Equal(12, registry.Count);
            Assert.Equal(2, city.Economy.TodayDeaths);

            var saved = CitySnapshotV2.Capture(city);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var restored));
            Assert.Equal(Encode(saved.ResidentPopulation), Encode(CitySnapshotV2.Capture(restored).ResidentPopulation));
            registry.CopyResidentIds(ids);
            Assert.All(ids, id =>
            {
                Assert.True(restored.Economy.Residents.TryGetResident(id, out var person));
                Assert.Equal(ResidentStatus.Displaced, person.Status);
            });
        }

        [Fact]
        public void WildfireEvacuatesTheBurningHomeOnceWithoutKillingResidents()
        {
            var city = FlatCity();
            var burning = AddHome(city, 2, 8);
            var nearby = AddHome(city, 4, 6);
            city.Economy.Disasters.Enabled = true;
            Assert.True(city.Economy.Disasters.TriggerIndustrialWildfire(burning, city.Buildings));
            city.Economy.Tick();
            city.Economy.Tick();
            Assert.Equal(0, city.Buildings.GetSimulationRef(burning).ResidentCount);
            Assert.Equal(6, city.Buildings.GetSimulationRef(nearby).ResidentCount);
            Assert.Equal(14, city.Economy.Residents.Count);
            Assert.Equal(0, city.Economy.TodayDeaths);
            Assert.True(city.Economy.Residents.TryGetResident(1, out var formerResident));
            Assert.Equal(ResidentStatus.Displaced, formerResident.Status);
        }

        [Fact]
        public void V5PortableRoundTripPreservesIdentityAndClearsStaleAssignments()
        {
            var city = FlatCity();
            var id = AddHome(city, 2, 80);
            city.Economy.Tick();
            var people = city.Economy.Residents;
            Assert.True(people.TryGetResident(1, out var original));
            Assert.True(people.TrySetAssignments(original.Id, new EntityId(7, 1), new EntityId(9, 3)));
            Assert.True(people.TrySetHouseholdIncome(original.HouseholdId, 80));
            string json = CitySavePortabilityV2.ExportToJson(city, "Town", Encode);
            Assert.Equal(SavePortabilityStatus.Success, CitySavePortabilityV2.ValidateAndImport(json, Decode, out var loaded, out var summary));
            Assert.Equal(80, summary.population);
            Assert.True(loaded.Economy.Residents.TryGetResident(original.Id, out var imported));
            Assert.Equal(original.Name, imported.Name);
            Assert.Equal(original.BirthDay, imported.BirthDay);
            Assert.Equal(original.AppearanceKey, imported.AppearanceKey);
            Assert.Equal(original.Happiness, imported.Happiness);
            Assert.False(imported.Workplace.IsValid);
            Assert.False(imported.School.IsValid);
            Assert.True(loaded.Economy.Residents.TryGetHousehold(imported.HouseholdId, out var household));
            Assert.Equal(0, household.Income);

            for (int i = 0; i < 61; i++)
            {
                city.Economy.Tick();
                loaded.Economy.Tick();
            }
            Assert.Equal(Encode(CitySnapshotV2.Capture(city).ResidentPopulation), Encode(CitySnapshotV2.Capture(loaded).ResidentPopulation));
            var staleProjection = CitySnapshotV2.Capture(loaded);
            staleProjection.Buildings[0].ResidentCount = 0;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(staleProjection, out var repaired));
            Assert.Equal(loaded.Economy.Population, repaired.Economy.Population);
            Assert.Equal(loaded.Buildings.GetSimulationRef(id).ResidentCount, repaired.Buildings.GetSimulationRef(id).ResidentCount);
            staleProjection.ResidentPopulation.Residents[1].Id = staleProjection.ResidentPopulation.Residents[0].Id;
            Assert.Equal(SnapshotLoadResult.Invalid, CitySnapshotV2.Restore(staleProjection, out _));
        }

        [Fact]
        public void AutosavesPreserveTheOriginalLegacyFileBytes()
        {
            var city = FlatCity();
            AddHome(city, 2, 8);
            var legacy = CitySnapshotV2.Capture(city);
            legacy.FormatVersion = 4;
            legacy.ResidentPopulation = null;
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string slot = Path.Combine(directory, "city.json");
                var store = new CitySnapshotStoreV2(slot, Encode, Decode);
                string original = Encode(new CitySnapshotStoreV2.Document
                {
                    city = legacy, summary = new CitySaveSummary { FormatVersion = 4, name = "Original", population = 8 }
                });
                File.WriteAllText(slot, original);
                Assert.Equal(SnapshotLoadResult.Success, store.Load(out var loaded));
                Assert.Equal(original, File.ReadAllText(slot));
                store.Write(loaded, "Upgraded");
                store.Write(loaded, "Autosave 1");
                store.Write(loaded, "Autosave 2");
                Assert.Equal(original, File.ReadAllText(slot + ".legacy.bak"));
                Assert.Equal(CitySnapshotV2.CurrentFormat, store.ReadSummary().FormatVersion);
                File.Delete(slot);
                File.Delete(slot + ".bak");
                Assert.Equal(SnapshotLoadResult.RecoveredBackup, store.Load(out loaded));
                Assert.Equal(8, loaded.Economy.Population);
            }
            finally { Directory.Delete(directory, recursive: true); }
        }

        [Fact]
        public void RegistryAt112547ResidentsBatchesAgeEventsAndKeepsIdleTicksAllocationFree()
        {
            const int population = 112_547;
            var registry = new ResidentRegistryV2(145);
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < 1125; i++) registry.AddResidents(new EntityId(i, 1), new AgeGroups(20, 65, 15));
            registry.AddResidents(new EntityId(1125, 1), new AgeGroups(9, 31, 7));
            Assert.Equal(population, registry.HousedCount);
            double createMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            registry.StepAges(1, 512);
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            start = Stopwatch.GetTimestamp();
            for (int tick = 0; tick < 960; tick++) registry.StepAges(1, 512);
            double idleMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            Assert.Equal(allocated, GC.GetAllocatedBytesForCurrentThread());

            int seniors = registry.HousedInAgeGroup(ResidentAgeGroup.Age65Plus);
            registry.StepAges(3000, 512);
            Assert.Equal(seniors + 512, registry.HousedInAgeGroup(ResidentAgeGroup.Age65Plus));
            start = Stopwatch.GetTimestamp();
            var snapshot = registry.Capture();
            var restored = ResidentRegistryV2.Restore(snapshot, 3000, _ => true);
            Assert.Equal(population, restored.Count);
            restored.StepAges(3000, 512);
            Assert.Equal(seniors + 1024, restored.HousedInAgeGroup(ResidentAgeGroup.Age65Plus));
            _output.WriteLine($"{population} residents: initialize {createMs:F1} ms, 960 idle ticks {idleMs:F3} ms, snapshot and restore {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F1} ms");
        }

        private static RestoredCityV2 FlatCity()
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 500_000, sandbox: true);
            var map = new MapSpec(MapStyle.Continent, 813);
            return new RestoredCityV2(new CityEconomyV2(buildings, residentSeed: (uint)map.Seed), map,
                new RailNetworkV2(terrain.WorldSize), null, null, new SavedGameClock());
        }

        private static EntityId AddHome(RestoredCityV2 city, int index, ushort count)
        {
            var id = new EntityId(index, 1);
            var position = new Vec2(20 + 10 * index, 100);
            city.Buildings.RestoreBuilding(new BuildingEntity
            {
                Id = id, Type = CellType.Residential, Model = BuildingModel.Apartment, Level = 1,
                Width = 6, Depth = 6, Height = 9, Position = new Vec3(position.X, 0, position.Z),
                Footprint = Obb2D.FromAngle(position, 3, 3, 0), ResidentCount = count
            });
            return id;
        }
    }
}
