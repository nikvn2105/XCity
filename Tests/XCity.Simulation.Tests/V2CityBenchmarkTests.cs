using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using XCity.V2;
using Xunit;
using Xunit.Abstractions;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2CityBenchmarkTests
    {
        private const int Rows = 32, Columns = 64;
        private static readonly JsonSerializerOptions SaveFields = new JsonSerializerOptions { IncludeFields = true };
        private readonly ITestOutputHelper _output;
        public V2CityBenchmarkTests(ITestOutputHelper output) => _output = output;

        [Fact]
        public void MetropolitanTickRouteUtilitiesAndSpatialQuery()
        {
            var city = BuildMetropolis(Rows * Columns * 56);
            var buildings = city.Buildings;
            var roads = buildings.Roads;
            var lanes = new LaneGraph();
            lanes.Build(roads, buildings.Terrain);
            var ids = new List<EntityId>();
            var path = new List<LaneId>();
            var hits = new List<EntityId>();
            var box = new Bounds2D(60, 40, 220, 130);
            buildings.CopyIds(ids);
            Assert.Equal(2048, ids.Count);
            Assert.Equal(2048, roads.EdgeCount);
            Assert.True(lanes.FindNearestLane(new Vec2(78, 46), RoadLaneAgents.Car, out var from, out _));
            Assert.True(lanes.FindNearestLane(new Vec2(1560, 46), RoadLaneAgents.Car, out var to, out _));
            for (int i = 0; i < 42; i++) city.Tick();
            Assert.True(city.Population >= 50000);
            long checkpointTick = city.TickCount;
            var checkpoint = Capture(city);
            Measure("Tick", city.Tick);
            long measuredTick = city.TickCount;
            ulong hash = MetropolitanHash(city);
            for (int replay = 0; replay < 2; replay++)
            {
                Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(
                    JsonSerializer.Deserialize<CitySnapshotV2>(checkpoint, SaveFields), out var restored));
                for (long tick = checkpointTick; tick < measuredTick; tick++) restored.Economy.Tick();
                Assert.Equal(hash, MetropolitanHash(restored.Economy));
                Assert.Equal(JsonSerializer.Serialize(city.Residents.Capture(), SaveFields),
                    JsonSerializer.Serialize(restored.Economy.Residents.Capture(), SaveFields));
            }

            Measure("A*", () =>
            {
                if (!lanes.FindVehiclePath(from, to, RoadLaneAgents.Car, path)) throw new InvalidOperationException("Broken corridor");
            });
            Assert.True(path.Count >= 60);
            Measure("Utilities", () => city.Utilities.RefreshUtilities(city.Hour));
            Measure("SpatialHash", () => buildings.QueryBuildings(box, hits));
            Assert.NotEmpty(hits);
            _output.WriteLine($"Tick {city.TickCount}, population {city.Population}, FNV-1a {hash:X16}");
            // Mortality and illness use actual resident cohorts.
            Assert.Equal(0x0F8728D5CE0E5E3AUL, hash);
        }

        [Fact]
        public void Metropolitan112547PopulationTickAndSaveLoad()
        {
            const int population = 112_547;
            var city = BuildMetropolis(population);
            Assert.Equal(population, city.Population);

            long start = Stopwatch.GetTimestamp();
            byte[] encoded = JsonSerializer.SerializeToUtf8Bytes(
                CitySnapshotV2.Capture(city, new MapSpec(MapStyle.Continent, 1337)), SaveFields);
            double saveMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            start = Stopwatch.GetTimestamp();
            var snapshot = JsonSerializer.Deserialize<CitySnapshotV2>(encoded, SaveFields);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            double loadMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

            Assert.Equal(population, restored.Economy.Residents.Count);
            Assert.Equal(population, restored.Economy.Population);
            foreach (var building in snapshot.Buildings)
                Assert.Equal(building.ResidentCount, restored.Economy.Residents.AtHome(building.Id.Value));
            _output.WriteLine($"{population} residents: {encoded.Length} UTF-8 bytes, save {saveMs:F2} ms, load {loadMs:F2} ms");
            for (int i = 0; i < 42; i++) restored.Economy.Tick();
            Measure("Tick (112,547 at load)", restored.Economy.Tick);
        }

        private static string Capture(CityEconomyV2 city) => JsonSerializer.Serialize(
            CitySnapshotV2.Capture(city, new MapSpec(MapStyle.Continent, 1337)), SaveFields);

        private static CityEconomyV2 BuildMetropolis(int population)
        {
            var roads = new RoadNetworkV2();
            var terrain = new ContinuousHeightmap(257, 8);
            var buildings = new BuildingManagerV2(roads, terrain, 20000000);
            // Restore a dense residential corridor per row. Each household has a real road entrance.
            roads.Execute(network =>
            {
                for (int row = 0; row < Rows; row++)
                {
                    var p = new Vec3(64, 0, 48 + 48 * row);
                    var a = network.AddNode(p);
                    for (int col = 0; col < Columns; col++)
                    {
                        int index = row * Columns + col;
                        var q = p + new Vec3(24, 0, 0);
                        var b = network.AddNode(q);
                        var edge = network.AddEdge(a, b, CubicBezier3D.Line(p, q), RoadKind.Street);
                        var center = new Vec2(p.X + 12, p.Z + 10);
                        buildings.RestoreBuilding(new BuildingEntity
                        {
                            Id = new EntityId(index, 1), Type = CellType.Residential,
                            Model = BuildingModel.Apartment, Level = 3,
                            ResidentCount = (ushort)(population / (Rows * Columns) + (index < population % (Rows * Columns) ? 1 : 0)),
                            Width = 6, Depth = 6, Height = 12, Position = new Vec3(center.X, 0, center.Z),
                            Footprint = Obb2D.FromAngle(center, 3, 3, 0),
                            Access = new RoadAccessPoint { EdgeId = edge, Distance = 12, Side = -1,
                                RoadPoint = p + new Vec3(12, 0, 4), OutwardNormal = new Vec3(0, 0, 1) }
                        });
                        p = q;
                        a = b;
                    }
                }
            });
            return new CityEconomyV2(buildings);
        }

        private static ulong MetropolitanHash(CityEconomyV2 city)
        {
            var buildings = city.Buildings;
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            ulong hash = 14695981039346656037UL;
            void Mix(long value)
            {
                for (int i = 0; i < 8; i++)
                {
                    hash = unchecked((hash ^ (byte)value) * 1099511628211UL);
                    value >>= 8;
                }
            }
            Mix(city.TickCount); Mix(city.Population); Mix(city.Money); Mix(buildings.Roads.EdgeCount);
            foreach (var id in ids)
            {
                ref var building = ref buildings.GetSimulationRef(id);
                Mix(id.Index); Mix(building.ResidentCount); Mix(building.NetworkId); Mix(building.Powered ? 1 : 0);
                Mix(building.Collapsed ? 1 : 0); Mix((int)MathF.Round(building.FireRemaining * 1000));
                Mix(building.MildIllnessCount); Mix(building.SevereIllnessCount);
                Mix(building.CrimeRisk); Mix(building.ActiveCrime ? 1 : 0);
            }
            return hash;
        }

        private void Measure(string label, Action action)
        {
            action();
            var samples = new double[21];
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < samples.Length; i++)
            {
                long start = Stopwatch.GetTimestamp();
                action();
                samples[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Array.Sort(samples);
            _output.WriteLine($"{label}: median {samples[10]:F4} ms, p95 {samples[19]:F4} ms, {allocated} bytes");
            Assert.Equal(0, allocated);
        }
    }
}
