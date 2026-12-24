using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2MergeQueueTests
    {
        // A snapshot taken after braking can have a smaller gap than Spawn allows.
        // Restore only the outstanding promise, which is not part of a city save.
        private static void RestoreRequest(VehicleSimulationV2 cars, EntityId id, LaneId target, float at)
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            object Field(string name) => typeof(VehicleSimulationV2).GetField(name, flags).GetValue(cars);
            var trip = ((IList)Field("_trips"))[id.Index];
            trip.GetType().GetField("RequestedLane", flags).SetValue(trip, target);
            trip.GetType().GetField("RequestedDistance", flags).SetValue(trip, at);
            ((Array)Field("_mergeRequest")).SetValue(trip, target.Index);
        }

        [Fact]
        public void V7FrontScooterClearsTheSedansReservedGap()
        {
            string path = Path.Combine(AppContext.BaseDirectory, "../../../../../Assets/Resources/XCityDemoCityV2.json");
            var snap = JsonSerializer.Deserialize<CitySnapshotV2>(File.ReadAllText(path),
                new JsonSerializerOptions { IncludeFields = true });
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snap, out var city));
            var signals = new TrafficSignalSystemV2(city.Roads, city.Lanes);
            var cars = new VehicleSimulationV2(city.Roads, city.Lanes, signals);
            var from = city.Lanes.EdgeLanes[115].Id;
            var to = city.Lanes.EdgeLanes[116].Id;
            var turn = city.Lanes.Connectors.First(c => c.Incoming == to);
            var merge = new[] { from, to, turn.Id, turn.Outgoing };
            var through = new[] { to, turn.Id, turn.Outgoing };
            // Keep the original IDs and processing order from V7 step 14400.
            void Pad(int index)
            {
                while (cars.Count < index)
                    Assert.True(cars.SpawnParked(VehicleRole.Car, 0, default, new Vec3(1, 0, 0)).IsValid);
            }
            Pad(21);
            var bus = cars.Spawn(VehicleRole.Bus, through, 204.800537f, 1);
            Pad(405);
            var tail = cars.Spawn(VehicleRole.Car, merge, 249.10173f, 8);
            Pad(487);
            var front = cars.Spawn(VehicleRole.Car, merge, 260.701721f, 8);
            Pad(650);
            var follower = cars.Spawn(VehicleRole.Car, through, 250.800735f);
            Pad(973);
            var owner = cars.Spawn(VehicleRole.Car, merge, 256.401733f, 8);
            cars.SetVisualVariant(owner, 2);
            Assert.Equal("487:1", front.ToString());
            Assert.Equal("973:1", owner.ToString());
            RestoreRequest(cars, owner, to, 256.401733f);
            Drain(cars, signals, new[] { bus, tail, front, follower, owner }, 14400);
        }

        private static void Drain(VehicleSimulationV2 cars, TrafficSignalSystemV2 signals, EntityId[] ids, int seed)
        {
            VehicleAgent Read(EntityId id)
            {
                if (!cars.TryGetVehicle(id, out var a)) throw new Exception($"seed={seed} missing {id}");
                return a;
            }
            string State() => string.Join("; ", ids.Select(id => {
                var a = Read(id);
                return $"{id} {a.Role}/{a.Length} lane={a.CurrentLane.Index} at={a.Distance:R} speed={a.Speed:R} active={a.Active} dwell={a.DwellTimer}";
            }));
            string initial = State();
            for (int i = 0; i < 1800; i++)
            {
                signals.Step(.1f);
                cars.Step(.1f);
                bool done = true;
                foreach (var id in ids) if (Read(id).Active) { done = false; break; }
                if (done) return;
            }
            Assert.Fail($"seed={seed} initial: {initial} after 180s: {State()}");
        }

        [Theory]
        [InlineData(2)]
        [InlineData(3)]
        public void SeededQueuesClearAcrossRepeatedGreens(int lanes)
        {
            var net = new RoadNetworkV2();
            var center = new Vec3(400, 0, 400);
            var junction = net.AddNode(center, true);
            foreach (var p in new[] { new Vec3(80,0,400), new Vec3(720,0,400), new Vec3(400,0,80), new Vec3(400,0,720) })
                net.AddEdge(net.AddNode(p), junction, CubicBezier3D.Line(p, center), RoadKind.Street,
                    laneFlags: RoadProfile.EncodeLaneFlags(0, lanes * 2, false));
            var graph = new LaneGraph();
            graph.Build(net);
            var approach = graph.EdgeLanes.Where(l => l.ToNode == junction && l.EdgeId.Index == 0)
                .OrderBy(l => l.LateralOffset).ToArray();
            Assert.Equal(lanes, approach.Length);
            var exits = approach.Select(l => graph.Connectors.Where(c => c.Incoming == l.Id).ToArray()).ToArray();
            for (int sample = 0; sample < 3000; sample++)
            {
                int seed = lanes * 100000 + sample;
                var random = new Random(seed);
                var signals = new TrafficSignalSystemV2(net, graph, 8);
                var cars = new VehicleSimulationV2(net, graph, signals);
                Assert.True(signals.GetPhaseCount(junction) >= 2);
                var ids = new EntityId[random.Next(3, 9)];
                int source = random.Next(lanes);
                int dest = source == 0 || source == 1 && lanes == 3 && sample % 3 == 1
                    ? source + 1 : source - 1;
                float at = random.Next(106, 126);
                // Every fourth sample starts with a held gap and a leader at its destination.
                // Alternate a through car behind that gap and a reciprocal lane change.
                bool held = sample % 4 == 0;
                bool through = sample % 8 == 0;
                float delta = (1 - sample % 3) * .00001f;
                for (int i = 0; i < ids.Length; i++)
                {
                    int start = i < 2 ? source : i == 2 ? dest : random.Next(lanes);
                    int end = i < 2 ? dest : i == 2 ? (through ? dest : source) : random.Next(lanes);
                    var role = i < 2 || i == 2 && through ? VehicleRole.Car : random.Next(5) switch
                    {
                        0 => VehicleRole.Bus, 1 => VehicleRole.Freight, 2 => VehicleRole.Emergency, _ => VehicleRole.Car
                    };
                    byte variant = (byte)(i == 0 ? 8 : i == 1 ? 2 : role == VehicleRole.Car ? random.Next(12) : 1);
                    if (role == VehicleRole.Bus) end = start;
                    var lane = approach[start];
                    var route = new List<LaneId> { lane.Id };
                    for (int j = start; j != end;) route.Add(approach[j += Math.Sign(end - j)].Id);
                    bool midway = i == 0 && held || i > 2 && role == VehicleRole.Car && random.Next(4) == 0;
                    if (!midway)
                    {
                        var turn = exits[end][random.Next(exits[end].Length)];
                        route.Add(turn.Id);
                        route.Add(turn.Outgoing);
                    }
                    float pos = i switch
                    {
                        0 => at,
                        1 => at - 4.3f + delta,
                        2 => through ? at - 9 : at - 2f + random.Next(-3, 4),
                        _ => at - 24 - 18 * (i - 3)
                    };
                    // Restore the sedan length after insertion to exercise both sides of
                    // the 4.3 m limit, including a gap that Spawn would reject.
                    ids[i] = cars.Spawn(role, route, pos, i == 1 ? (byte)8 : variant,
                        midway ? (i == 0 ? at : 165) : float.PositiveInfinity);
                    Assert.True(ids[i].IsValid, $"seed={seed} spawn={i} role={role} pos={pos}");
                    if (i == 1) cars.SetVisualVariant(ids[i], variant);
                    if (role == VehicleRole.Emergency) cars.SetPriority(ids[i], true);
                    if (role == VehicleRole.Bus)
                        Assert.True(cars.SetBusStop(ids[i], new BusStopV2(lane.EdgeId,
                            lane.StartTrim + pos + 12, (sbyte)Math.Sign(lane.LateralOffset)), 8));
                }
                if (held) RestoreRequest(cars, ids[1], approach[dest].Id, at - 4.3f + delta);
                Drain(cars, signals, ids, seed);
            }
        }
    }
}
