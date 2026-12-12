using System;
using System.Collections.Generic;
using System.Diagnostics;
using XCity.V2;
using Xunit;
using Xunit.Abstractions;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2CityBenchmarkTests
    {
        private readonly ITestOutputHelper _output;
        public V2CityBenchmarkTests(ITestOutputHelper output) => _output = output;

        [Fact]
        public void MetropolitanTickRouteUtilitiesAndSpatialQuery()
        {
            const int rows = 32, columns = 64;
            var roads = new RoadNetworkV2();
            var terrain = new ContinuousHeightmap(257, 8);
            var buildings = new BuildingManagerV2(roads, terrain, 20000000);
            var ids = new List<EntityId>();
            // Restore a dense residential corridor per row. Each household has a real road entrance.
            roads.Execute(network =>
            {
                for (int row = 0; row < rows; row++)
                {
                    var p = new Vec3(64, 0, 48 + 48 * row);
                    var a = network.AddNode(p);
                    for (int col = 0; col < columns; col++)
                    {
                        var q = p + new Vec3(24, 0, 0);
                        var b = network.AddNode(q);
                        var edge = network.AddEdge(a, b, CubicBezier3D.Line(p, q), RoadKind.Street);
                        var center = new Vec2(p.X + 12, p.Z + 10);
                        buildings.RestoreBuilding(new BuildingEntity
                        {
                            Id = new EntityId(row * columns + col, 1), Type = CellType.Residential,
                            Model = BuildingModel.Apartment, Level = 3, ResidentCount = 56,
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
            var city = new CityEconomyV2(buildings);
            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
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
            Measure("Tick", city.Tick);
            Measure("A*", () =>
            {
                if (!lanes.FindVehiclePath(from, to, RoadLaneAgents.Car, path)) throw new InvalidOperationException("Broken corridor");
            });
            Assert.True(path.Count >= 60);
            Measure("Utilities", () => city.Utilities.RefreshUtilities(city.Hour));
            Measure("SpatialHash", () => buildings.QueryBuildings(box, hits));
            Assert.NotEmpty(hits);

            ulong hash = 14695981039346656037UL;
            void Mix(long value)
            {
                for (int i = 0; i < 8; i++)
                {
                    hash = unchecked((hash ^ (byte)value) * 1099511628211UL);
                    value >>= 8;
                }
            }
            Mix(city.TickCount); Mix(city.Population); Mix(city.Money); Mix(roads.EdgeCount);
            foreach (var id in ids)
            {
                ref var building = ref buildings.GetSimulationRef(id);
                Mix(id.Index); Mix(building.ResidentCount); Mix(building.NetworkId); Mix(building.Powered ? 1 : 0);
                Mix(building.Collapsed ? 1 : 0); Mix((int)MathF.Round(building.FireRemaining * 1000));
                Mix(building.MildIllnessCount); Mix(building.SevereIllnessCount);
                Mix(building.CrimeRisk); Mix(building.ActiveCrime ? 1 : 0);
            }
            _output.WriteLine($"Tick {city.TickCount}, population {city.Population}, FNV-1a {hash:X16}");
            // The revised mortality rate changes the resident counts in this corridor.
            Assert.Equal(0x94D607EBAB0C2D43UL, hash);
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
