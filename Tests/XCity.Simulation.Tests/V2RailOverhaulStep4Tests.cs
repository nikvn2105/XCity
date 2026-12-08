using System;
using XCity.V2;
using Xunit;

namespace XCity.Simulation.Tests
{
    public sealed class V2RailOverhaulStep4Tests
    {
        private static Vec3 P(float x, float z) => new Vec3(x, 0, z);

        [Fact]
        public void SingleTrack_ReservesTheWholeSectionBeforeOpposingTrainMovesInTheSameTick()
        {
            var rail = new RailNetworkV2(512);
            var a = rail.AddNode(P(20, 100));
            var b = rail.AddNode(P(120, 100));
            var c = rail.AddNode(P(220, 100));
            var d = rail.AddNode(P(320, 100));
            var e = rail.AddNode(P(420, 100));
            rail.AddEdge(a, b, CubicBezier3D.Line(P(20, 100), P(120, 100)), isDoubleTrack: true);
            var bc = rail.AddEdge(b, c, CubicBezier3D.Line(P(120, 100), P(220, 100)));
            var cd = rail.AddEdge(c, d, CubicBezier3D.Line(P(220, 100), P(320, 100)));
            rail.AddEdge(d, e, CubicBezier3D.Line(P(320, 100), P(420, 100)), isDoubleTrack: true);
            var first = rail.DispatchTrain(a, e, 2, 20f);
            var second = rail.DispatchTrain(e, a, 2, 20f);
            Assert.True(first.IsValid);
            Assert.True(second.IsValid);
            Assert.False(rail.IsTrainWaitingAtSignal(first));
            Assert.False(rail.IsTrainWaitingAtSignal(second));

            rail.StepTrains(5f);

            Assert.True(rail.IsBlockOccupied(bc, forward: true));
            Assert.False(rail.IsBlockOccupied(cd, forward: false));
            Assert.Equal(RailSignalAspect.Red, rail.GetBlockSignalAspect(cd, forward: false));
            Assert.True(rail.IsTrainWaitingAtSignal(second));
            Assert.InRange(rail.GetTrainDistance(second) + RailNetworkV2.CarSpacing * .5f, 99f, 100.01f);

            float heldDistance = rail.GetTrainDistance(second);
            rail.StepTrains(1f);
            Assert.True(rail.IsTrainWaitingAtSignal(second));
            Assert.Equal(heldDistance, rail.GetTrainDistance(second));

            Assert.True(rail.RemoveTrain(first));
            rail.StepTrains(1f);
            Assert.False(rail.IsTrainWaitingAtSignal(second));
            Assert.True(rail.IsBlockOccupied(cd, forward: false));
        }

        [Fact]
        public void SingleTrack_OpposingTrainsNeverOverlap_SecondWaitsAtStationUntilBlockClears()
        {
            var rail = new RailNetworkV2();
            var a = rail.AddNode(P(50, 100));
            var b = rail.AddNode(P(450, 100));
            var edgeId = rail.AddEdge(a, b, CubicBezier3D.Line(P(50, 100), P(450, 100)), isDoubleTrack: false);

            var cars = new[] { RailStockId.PassengerHardSeat, RailStockId.PassengerSoftAc };
            float speed = RailStockCatalog.Spec(RailStockId.LocomotiveDiesel).MaxSpeedKmh / 3.6f;

            var train1 = rail.DispatchTrain(a, b, RailStockId.LocomotiveDiesel, cars, speed, freight: false);
            var train2 = rail.DispatchTrain(b, a, RailStockId.LocomotiveDiesel, cars, speed, freight: false);
            Assert.True(train1.IsValid);
            Assert.True(train2.IsValid);

            // Train 1 occupies the single-track block; signal is Red for both directions.
            Assert.True(rail.IsBlockOccupied(edgeId, forward: true));
            Assert.True(rail.IsBlockOccupied(edgeId, forward: false));
            Assert.Equal(RailSignalAspect.Red, rail.GetBlockSignalAspect(edgeId, forward: false));
            Assert.True(rail.IsTrainWaitingAtSignal(train2));
            Assert.Equal(0f, rail.GetTrainSpeed(train2));

            // Step until train 1 arrives; train 2 must stay stopped at B.
            for (int i = 0; i < 400 && !rail.HasArrived(train1); i++)
            {
                rail.StepTrains(0.1f);
                Assert.True(rail.IsTrainWaitingAtSignal(train2));
                Assert.Equal(0f, rail.GetTrainSpeed(train2));
                Assert.Equal(0f, rail.GetTrainDistance(train2));
            }
            Assert.True(rail.HasArrived(train1));

            // Train 1 clears the station/block.
            Assert.True(rail.RemoveTrain(train1));
            Assert.False(rail.IsBlockOccupied(edgeId, forward: false));
            Assert.Equal(RailSignalAspect.Green, rail.GetBlockSignalAspect(edgeId, forward: false));

            // Now train 2 enters the single-track block and completes its journey.
            rail.StepTrains(0.1f);
            Assert.False(rail.IsTrainWaitingAtSignal(train2));
            Assert.True(rail.GetTrainSpeed(train2) > 0f);
            Assert.True(rail.IsBlockOccupied(edgeId, forward: false));

            for (int i = 0; i < 400 && !rail.HasArrived(train2); i++)
                rail.StepTrains(0.1f);

            Assert.True(rail.HasArrived(train2));
        }

        [Fact]
        public void DoubleTrack_OpposingTrainsPassSimultaneouslyWithoutBlocking()
        {
            var rail = new RailNetworkV2();
            var a = rail.AddNode(P(50, 100));
            var b = rail.AddNode(P(650, 100));
            var edgeId = rail.AddEdge(a, b, CubicBezier3D.Line(P(50, 100), P(650, 100)), isDoubleTrack: true);

            var cars = new[] { RailStockId.PassengerHardSeat, RailStockId.PassengerSoftAc };
            float speed = RailStockCatalog.Spec(RailStockId.LocomotiveElectric).MaxSpeedKmh / 3.6f;

            var train1 = rail.DispatchTrain(a, b, RailStockId.LocomotiveElectric, cars, speed, freight: false);
            var train2 = rail.DispatchTrain(b, a, RailStockId.LocomotiveElectric, cars, speed, freight: false);
            Assert.True(train1.IsValid);
            Assert.True(train2.IsValid);

            Assert.False(rail.IsTrainWaitingAtSignal(train1));
            Assert.False(rail.IsTrainWaitingAtSignal(train2));
            Assert.True(rail.IsBlockOccupied(edgeId, forward: true));
            Assert.True(rail.IsBlockOccupied(edgeId, forward: false));

            bool passedEachOtherMidTrack = false;
            for (int i = 0; i < 400; i++)
            {
                rail.StepTrains(0.1f);
                Assert.False(rail.IsTrainWaitingAtSignal(train1));
                Assert.False(rail.IsTrainWaitingAtSignal(train2));
                rail.SampleCar(train1, 0, out var f1, out _, out _, out _);
                rail.SampleCar(train2, 0, out var f2, out _, out _, out _);
                if (f1.X > f2.X && !rail.HasArrived(train1) && !rail.HasArrived(train2))
                    passedEachOtherMidTrack = true;
                if (rail.HasArrived(train1) && rail.HasArrived(train2))
                    break;
            }

            Assert.True(passedEachOtherMidTrack, "Opposing trains on double-track should pass each other mid-track.");
            Assert.True(rail.HasArrived(train1));
            Assert.True(rail.HasArrived(train2));
        }

        [Fact]
        public void TrainAcceleratesSmoothlySlowsOnSharpCurveAndDwells20SecondsAtStations()
        {
            // Part A: Acceleration & curvature slowdown
            var railCurve = new RailNetworkV2();
            var c0 = railCurve.AddNode(P(50, 100));
            var c1 = railCurve.AddNode(P(250, 100));
            var c2 = railCurve.AddNode(P(300, 150));
            var c3 = railCurve.AddNode(P(600, 150));
            railCurve.AddEdge(c0, c1, CubicBezier3D.Line(P(50, 100), P(250, 100)), isDoubleTrack: true);
            railCurve.AddEdge(c1, c2, new CubicBezier3D(P(250, 100), P(300, 100), P(250, 150), P(300, 150)), isDoubleTrack: true);
            railCurve.AddEdge(c2, c3, CubicBezier3D.Line(P(300, 150), P(600, 150)), isDoubleTrack: true);

            float maxSpeed = RailStockCatalog.Spec(RailStockId.LocomotiveElectric).MaxSpeedKmh / 3.6f; // ~38.89 m/s
            var cars = new[] { RailStockId.PassengerHardSeat };
            var train = railCurve.DispatchTrain(c0, c3, RailStockId.LocomotiveElectric, cars, maxSpeed, freight: false);
            Assert.True(train.IsValid);
            Assert.Equal(0f, railCurve.GetTrainSpeed(train));

            railCurve.StepTrains(0.5f);
            float accelSpeed = railCurve.GetTrainSpeed(train);
            Assert.InRange(accelSpeed, 0.5f, maxSpeed - 1f);

            float minSpeedNearCurve = float.MaxValue;
            float peakSpeed = 0f;
            for (int i = 0; i < 400 && !railCurve.HasArrived(train); i++)
            {
                railCurve.StepTrains(0.1f);
                float spd = railCurve.GetTrainSpeed(train);
                if (spd > peakSpeed) peakSpeed = spd;
                float dist = railCurve.GetTrainDistance(train);
                if (dist >= 195f && dist <= 265f && spd > 0f && spd < minSpeedNearCurve)
                    minSpeedNearCurve = spd;
            }
            Assert.True(peakSpeed > 25f, $"Expected train to accelerate on straightaway, peak={peakSpeed}");
            Assert.True(minSpeedNearCurve < peakSpeed * 0.85f,
                $"Expected curvature slowdown near sharp bend: minCurve={minSpeedNearCurve}, peak={peakSpeed}");
            Assert.True(railCurve.HasArrived(train));

            // Part B: 20s station dwell in TransitOperationsV2
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var rA = P(20, 120);
            var rB = P(480, 120);
            roads.AddEdge(roads.AddNode(rA), roads.AddNode(rB), CubicBezier3D.Line(rA, rB), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 1000000);
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(100, 132), 0, 1, out var stA));
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(320, 132), 0, 1, out var stB));

            var testRail = new RailNetworkV2(terrain.WorldSize);
            var nA = testRail.AddNode(P(100, 132));
            var nB = testRail.AddNode(P(320, 132));
            testRail.AddEdge(nA, nB, CubicBezier3D.Line(P(100, 132), P(320, 132)), isDoubleTrack: true);

            var economy = new CityEconomyV2(buildings);
            var city = new RestoredCityV2(economy, MapSpec.Classic, testRail, null, null, default);
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.RailPassenger,
                new[] { new SavedId(stA.BuildingId), new SavedId(stB.BuildingId) }, "Tuyến 20s", out var routeId));
            Assert.True(city.Transit.TryAddConsist(routeId.Value, RailStockId.LocomotiveElectric,
                new[] { RailStockId.PassengerHardSeat }, out _));

            var ops = new TransitOperationsV2(city);
            ops.Step(0.1f); // Depart station A
            Assert.Equal(1, ops.ActiveVehicles(routeId.Value));

            // Step until train arrives at B and begins 20s dwell
            for (int i = 0; i < 300 && ops.ActiveVehicles(routeId.Value) > 0; i++)
            {
                testRail.StepTrains(0.1f);
                ops.Step(0.1f);
            }
            Assert.Equal(0, ops.ActiveVehicles(routeId.Value));
            Assert.Equal(1, ops.ServiceStopIndex(routeId.Value, 0));
            Assert.InRange(ops.ServiceDepartureDelay(routeId.Value, 0), 19.5f, 20.1f);

            // After 18s of dwell, train must still be dwelling at station B
            for (int i = 0; i < 180; i++)
            {
                testRail.StepTrains(0.1f);
                ops.Step(0.1f);
            }
            Assert.Equal(0, ops.ActiveVehicles(routeId.Value));

            // After ~2.5s more (total > 20s), train departs B back toward A
            for (int i = 0; i < 25; i++)
            {
                testRail.StepTrains(0.1f);
                ops.Step(0.1f);
            }
            Assert.Equal(1, ops.ActiveVehicles(routeId.Value));
        }

        [Fact]
        public void MultipleConsists_StaggerEvenHeadway_AndZeroAllocInSteadyState()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var rA = P(20, 120);
            var rB = P(480, 120);
            roads.AddEdge(roads.AddNode(rA), roads.AddNode(rB), CubicBezier3D.Line(rA, rB), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 1000000);
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(100, 132), 0, 1, out var stA));
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(420, 132), 0, 1, out var stB));

            var rail = new RailNetworkV2(terrain.WorldSize);
            var nA = rail.AddNode(P(100, 132));
            var nB = rail.AddNode(P(420, 132));
            rail.AddEdge(nA, nB, CubicBezier3D.Line(P(100, 132), P(420, 132)), isDoubleTrack: true);

            var economy = new CityEconomyV2(buildings);
            var city = new RestoredCityV2(economy, MapSpec.Classic, rail, null, null, default);
            Assert.True(city.Transit.TryCreateRoute(TransitModeV2.RailPassenger,
                new[] { new SavedId(stA.BuildingId), new SavedId(stB.BuildingId) }, "Tuyến Đa Đoàn", out var routeId));
            Assert.True(city.Transit.TryAddConsist(routeId.Value, RailStockId.LocomotiveDiesel,
                new[] { RailStockId.PassengerHardSeat }, out _));
            Assert.True(city.Transit.TryAddConsist(routeId.Value, RailStockId.LocomotiveDiesel,
                new[] { RailStockId.PassengerSoftAc }, out _));

            var ops = new TransitOperationsV2(city);
            ops.Step(0.1f);

            // Unit 0 departs immediately; Unit 1 has staggered even headway > 10s
            Assert.Equal(1, ops.ActiveVehicles(routeId.Value));
            Assert.True(ops.ServiceDepartureDelay(routeId.Value, 1) > 10f);

            // Warm up steady state, then assert 0-alloc for both RailNetworkV2.StepTrains and TransitOperationsV2.Step
            for (int i = 0; i < 50; i++)
            {
                rail.StepTrains(0.05f);
                ops.Step(0.05f);
            }

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                rail.StepTrains(0.05f);
                ops.Step(0.05f);
            }
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.Equal(0, allocAfter - allocBefore);
        }
    }
}
