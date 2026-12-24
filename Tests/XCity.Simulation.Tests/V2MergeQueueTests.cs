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
    }
}
