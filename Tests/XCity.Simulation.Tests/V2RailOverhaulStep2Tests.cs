using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Simulation.Tests
{
    public sealed class V2RailOverhaulStep2Tests
    {
        private static Vec3 P(float x, float z) => new Vec3(x, 0, z);

        [Fact]
        public void BallastJoinsUniqueTranslatedPhysicalTracksWithoutJoiningMismatchedGrades()
        {
            var rail = new RailNetworkV2();
            var scratch = new List<EntityId>();
            var first = Add(new Vec3(8f, 0f, 8f), new Vec3(8f, 2f, 28f));
            var reverseTwin = Add(new Vec3(12f, 2f, 28f), new Vec3(12f, 0f, 8f));
            var differentGrade = Add(new Vec3(4f, 0f, 8f), new Vec3(4f, 2.1f, 28f));

            Assert.Equal((false, true), rail.PhysicalParallelNeighbors(first, scratch));
            Assert.Equal((false, true), rail.PhysicalParallelNeighbors(reverseTwin, scratch));
            Assert.Equal((false, false), rail.PhysicalParallelNeighbors(differentGrade, scratch));

            Add(reverseTwin.Curve.P0, reverseTwin.Curve.P3);
            Assert.Equal((false, false), rail.PhysicalParallelNeighbors(first, scratch));
            Assert.Equal((false, false), rail.PhysicalParallelNeighbors(reverseTwin, scratch));

            RailEdge Add(Vec3 start, Vec3 end)
            {
                var id = rail.AddEdge(rail.AddNode(start), rail.AddNode(end), CubicBezier3D.Line(start, end));
                Assert.True(rail.TryGetEdge(id, out var edge));
                return edge;
            }
        }

        [Fact]
        public void RailStockCatalog_DefinesAll9ModelsWithExactSpecsAndNoMixing()
        {
            Assert.Equal(9, RailStockCatalog.ModelCount);

            // 1-3: Locomotives
            var shunter = RailStockCatalog.Get(RailStockId.LocomotiveShunter);
            Assert.Equal(RailStockCategory.Locomotive, shunter.Category);
            Assert.Equal(14.0f, shunter.Length);
            Assert.Equal(3.0f, shunter.Width);
            Assert.Equal(3, shunter.MaxCars);
            Assert.Equal(70f, shunter.MaxSpeedKmh);
            Assert.Equal(1800, shunter.Cost);
            Assert.Equal(35, shunter.Upkeep);

            var diesel = RailStockCatalog.Get(RailStockId.LocomotiveDiesel);
            Assert.Equal(RailStockCategory.Locomotive, diesel.Category);
            Assert.Equal(19.0f, diesel.Length);
            Assert.Equal(3.0f, diesel.Width);
            Assert.Equal(6, diesel.MaxCars);
            Assert.Equal(100f, diesel.MaxSpeedKmh);
            Assert.Equal(4200, diesel.Cost);
            Assert.Equal(85, diesel.Upkeep);

            var electric = RailStockCatalog.Get(RailStockId.LocomotiveElectric);
            Assert.Equal(RailStockCategory.Locomotive, electric.Category);
            Assert.Equal(20.0f, electric.Length);
            Assert.Equal(3.0f, electric.Width);
            Assert.Equal(10, electric.MaxCars);
            Assert.Equal(140f, electric.MaxSpeedKmh);
            Assert.Equal(9000, electric.Cost);
            Assert.Equal(180, electric.Upkeep);

            // 4-6: Passenger cars
            var hard = RailStockCatalog.Get(RailStockId.PassengerHardSeat);
            Assert.Equal(RailStockCategory.PassengerCar, hard.Category);
            Assert.Equal(23.0f, hard.Length);
            Assert.Equal(64, hard.PassengerCapacity);
            Assert.Equal(1.0f, hard.FareMultiplier);
            Assert.Equal(700, hard.Cost);
            Assert.Equal(12, hard.Upkeep);

            var soft = RailStockCatalog.Get(RailStockId.PassengerSoftAc);
            Assert.Equal(RailStockCategory.PassengerCar, soft.Category);
            Assert.Equal(23.0f, soft.Length);
            Assert.Equal(56, soft.PassengerCapacity);
            Assert.Equal(1.4f, soft.FareMultiplier);
            Assert.Equal(1200, soft.Cost);
            Assert.Equal(20, soft.Upkeep);

            var sleeper = RailStockCatalog.Get(RailStockId.PassengerSleeper);
            Assert.Equal(RailStockCategory.PassengerCar, sleeper.Category);
            Assert.Equal(23.0f, sleeper.Length);
            Assert.Equal(40, sleeper.PassengerCapacity);
            Assert.Equal(2.5f, sleeper.FareMultiplier);
            Assert.Equal(2000, sleeper.Cost);
            Assert.Equal(32, sleeper.Upkeep);

            // 7-9: Freight cars
            var open = RailStockCatalog.Get(RailStockId.FreightOpen);
            Assert.Equal(RailStockCategory.FreightCar, open.Category);
            Assert.Equal(15.0f, open.Length);
            Assert.Equal(8, open.CargoCapacity);
            Assert.Equal(600, open.Cost);
            Assert.Equal(10, open.Upkeep);

            var tanker = RailStockCatalog.Get(RailStockId.FreightTanker);
            Assert.Equal(RailStockCategory.FreightCar, tanker.Category);
            Assert.Equal(17.0f, tanker.Length);
            Assert.Equal(10, tanker.CargoCapacity);
            Assert.Equal(900, tanker.Cost);
            Assert.Equal(14, tanker.Upkeep);

            var container = RailStockCatalog.Get(RailStockId.FreightContainer);
            Assert.Equal(RailStockCategory.FreightCar, container.Category);
            Assert.Equal(20.0f, container.Length);
            Assert.Equal(12, container.CargoCapacity);
            Assert.Equal(1300, container.Cost);
            Assert.Equal(20, container.Upkeep);

            // Mode isolation (no mixing passenger & freight)
            Assert.True(RailStockCatalog.IsCarAllowedForMode(TransitModeV2.RailPassenger, RailStockId.PassengerHardSeat));
            Assert.False(RailStockCatalog.IsCarAllowedForMode(TransitModeV2.RailPassenger, RailStockId.FreightOpen));
            Assert.True(RailStockCatalog.IsCarAllowedForMode(TransitModeV2.RailFreight, RailStockId.FreightContainer));
            Assert.False(RailStockCatalog.IsCarAllowedForMode(TransitModeV2.RailFreight, RailStockId.PassengerSleeper));
            Assert.False(RailStockCatalog.IsCarAllowedForMode(TransitModeV2.RailPassenger, RailStockId.LocomotiveDiesel));

            // Length, cost, 50% sell refund, upkeep
            var cars = new[] { RailStockId.PassengerHardSeat, RailStockId.PassengerSoftAc };
            // 19.0 + (1.0 + 23.0) + (1.0 + 23.0) = 67.0 m
            Assert.Equal(67.0f, RailStockCatalog.ComputeTrainLength(RailStockId.LocomotiveDiesel, cars));
            int cost = RailStockCatalog.ComputeTrainCost(RailStockId.LocomotiveDiesel, cars);
            Assert.Equal(4200 + 700 + 1200, cost);
            Assert.Equal(cost / 2, RailStockCatalog.ComputeTrainSellRefund(RailStockId.LocomotiveDiesel, cars));
            Assert.Equal(85 + 12 + 20, RailStockCatalog.ComputeTrainUpkeep(RailStockId.LocomotiveDiesel, cars));

            // Bilingual names
            for (int i = 0; i < RailStockCatalog.ModelCount; i++)
            {
                var id = (RailStockId)i;
                Assert.False(string.IsNullOrWhiteSpace(RailStockCatalog.DisplayName(id)));
                Assert.False(string.IsNullOrWhiteSpace(RailStockCatalog.DisplayNameEnglish(id)));
            }
        }

        [Fact]
        public void TransitSystemV2_ValidatesConsistModeMaxCarsAndStationPlatformLength()
        {
            Assert.Equal(130f, BuildingRules.RailPlatformLength(BuildingModel.RailStation));
            Assert.Equal(260f, BuildingRules.RailPlatformLength(BuildingModel.LargeRailStation));
            var fullLengthCars = new RailStockId[10];
            System.Array.Fill(fullLengthCars, RailStockId.PassengerHardSeat);
            Assert.Equal(BuildingRules.RailPlatformLength(BuildingModel.LargeRailStation),
                RailStockCatalog.ComputeTrainLength(RailStockId.LocomotiveElectric, fullLengthCars));

            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var rA = roads.AddNode(P(40, 140));
            var rB = roads.AddNode(P(460, 140));
            roads.AddEdge(rA, rB, CubicBezier3D.Line(P(40, 140), P(460, 140)), RoadKind.Street);

            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(120, 148), 0, 1, out var smallCmd));
            Assert.True(buildings.TryPlaceManual(BuildingModel.LargeRailStation, new Vec2(300, 152), 0, 1, out var largeCmd));

            var transit = new TransitSystemV2(null, null) { Buildings = buildings };
            Assert.True(transit.TryCreateRoute(TransitModeV2.RailPassenger,
                new[] { new SavedId(smallCmd.BuildingId), new SavedId(largeCmd.BuildingId) }, "Tuyến 1", out var passRouteId));
            Assert.True(transit.TryCreateRoute(TransitModeV2.RailFreight,
                new[] { new SavedId(smallCmd.BuildingId), new SavedId(largeCmd.BuildingId) }, "Hàng 1", out var freightRouteId));

            // Mixing freight car onto passenger route is rejected
            Assert.False(transit.TryAddConsist(passRouteId.Value, RailStockId.LocomotiveDiesel,
                new[] { RailStockId.FreightOpen }, out _, out var mixIssue));
            Assert.Equal(RailConsistIssue.CarModeMismatch, mixIssue);

            // Exceeding locomotive max cars (Shunter max 3) is rejected
            Assert.False(transit.TryAddConsist(passRouteId.Value, RailStockId.LocomotiveShunter,
                new[] { RailStockId.PassengerHardSeat, RailStockId.PassengerHardSeat, RailStockId.PassengerHardSeat, RailStockId.PassengerHardSeat },
                out _, out var maxCarIssue));
            Assert.Equal(RailConsistIssue.TooManyCars, maxCarIssue);

            // Exceeding shortest platform length (130m Small RailStation) is rejected:
            // Electric (20m) + 5 * 23m + 5 * 1m = 140m > 130m!
            Assert.False(transit.TryAddConsist(passRouteId.Value, RailStockId.LocomotiveElectric,
                new[]
                {
                    RailStockId.PassengerHardSeat, RailStockId.PassengerHardSeat, RailStockId.PassengerHardSeat,
                    RailStockId.PassengerHardSeat, RailStockId.PassengerHardSeat
                },
                out _, out var platformIssue));
            Assert.Equal(RailConsistIssue.ExceedsPlatformLength, platformIssue);

            // Valid 4-car consist fits 130m platform: Electric (20m) + 4 * 23m + 4 * 1m = 116m <= 130m
            var validCars = new[]
            {
                RailStockId.PassengerHardSeat, RailStockId.PassengerSoftAc,
                RailStockId.PassengerSleeper, RailStockId.PassengerHardSeat
            };
            Assert.True(transit.TryAddConsist(passRouteId.Value, RailStockId.LocomotiveElectric, validCars, out var consistId));

            // Sell consist returns 50% refund
            int expectedRefund = RailStockCatalog.ComputeTrainSellRefund(RailStockId.LocomotiveElectric, validCars);
            Assert.True(transit.TrySellConsist(consistId, out int refund));
            Assert.Equal(expectedRefund, refund);
            Assert.Empty(transit.Consists);

            // Freight consist on freight route
            Assert.True(transit.TryAddConsist(freightRouteId.Value, RailStockId.LocomotiveDiesel,
                new[] { RailStockId.FreightOpen, RailStockId.FreightTanker, RailStockId.FreightContainer }, out _));
        }

        [Fact]
        public void RailNetworkV2_CumulativeCarSpacingPlacesMixedStockBumperToBumperWithoutOverlap()
        {
            var rail = new RailNetworkV2();
            var a = rail.AddNode(P(20, 80));
            var b = rail.AddNode(P(220, 120));
            var c = rail.AddNode(P(450, 120));
            rail.AddEdge(a, b, new CubicBezier3D(P(20, 80), P(90, 80), P(150, 120), P(220, 120)));
            rail.AddEdge(b, c, CubicBezier3D.Line(P(220, 120), P(450, 120)));

            var cars = new[]
            {
                RailStockId.PassengerHardSeat, // 23m
                RailStockId.PassengerSoftAc,   // 23m
                RailStockId.PassengerSleeper   // 23m
            };
            // Shunter (14m) + 3 * 23m + 3 * 1m = 86m
            var trainId = rail.DispatchTrain(a, c, RailStockId.LocomotiveShunter, cars, 18f, freight: false);
            Assert.True(trainId.IsValid);
            Assert.Equal(4, rail.CarCount(trainId));
            Assert.Equal(14.0f, rail.CarLength(trainId, 0));
            Assert.Equal(23.0f, rail.CarLength(trainId, 1));

            for (int i = 0; i < 50; i++) rail.StepTrains(0.01f);
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++) rail.StepTrains(0.01f);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - allocBefore);

            rail.StepTrains(2.0f);
            Vec3 prevRearCoupler = default;
            for (int k = 0; k < 4; k++)
            {
                Assert.True(rail.SampleCar(trainId, k, out var frontBogie, out var rearBogie, out var frontCoupler, out var rearCoupler));
                float expectedLength = k == 0 ? 14.0f : 23.0f;
                float couplerSpan = (frontCoupler - rearCoupler).Length;
                Assert.InRange(couplerSpan, expectedLength - 0.25f, expectedLength + 0.05f);
                if (k > 0)
                {
                    float gap = (prevRearCoupler - frontCoupler).Length;
                    Assert.InRange(gap, RailStockCatalog.CouplerGap - 0.1f, RailStockCatalog.CouplerGap + 0.1f);
                }
                prevRearCoupler = rearCoupler;
            }
        }

        [Theory]
        [InlineData(RailStockId.LocomotiveShunter, false, false)]
        [InlineData(RailStockId.LocomotiveDiesel, true, true)]
        [InlineData(RailStockId.LocomotiveElectric, false, true)]
        public void RailNetworkV2_StockIdAndMetricBogieLocationsMatchStraightConsist(
            RailStockId locomotive, bool freight, bool reverse)
        {
            // Sampling positions uses the curve's arc-length lookup, even on a straight rail.
            const float tolerance = 0.05f;
            var rail = new RailNetworkV2();
            var low = P(40, 20);
            var high = P(40, 420);
            var lowNode = rail.AddNode(low);
            var highNode = rail.AddNode(high);
            rail.AddEdge(lowNode, highNode, CubicBezier3D.Line(low, high));
            var cars = freight
                ? new[] { RailStockId.FreightOpen, RailStockId.FreightTanker, RailStockId.FreightContainer }
                : new[] { RailStockId.PassengerHardSeat, RailStockId.PassengerSoftAc, RailStockId.PassengerSleeper };
            var train = rail.DispatchTrain(reverse ? highNode : lowNode, reverse ? lowNode : highNode,
                locomotive, cars, 12f, freight);
            Assert.True(train.IsValid);
            rail.StepTrains(2f);

            float direction = reverse ? -1f : 1f;
            float previousRear = 0f;
            float firstFront = 0f;
            Assert.Equal(1 + cars.Length, rail.CarCount(train));
            for (int unit = 0; unit < rail.CarCount(train); unit++)
            {
                var expected = unit == 0 ? locomotive : cars[unit - 1];
                Assert.True(rail.TryGetUnitStockId(train, unit, out var actual));
                Assert.Equal(expected, actual);
                ref readonly var stock = ref RailStockCatalog.Get(expected);
                Assert.Equal(3f, stock.Width);
                Assert.Equal(stock.Length, rail.CarLength(train, unit));
                Assert.True(rail.SampleCar(train, unit, out var frontBogie, out var rearBogie,
                    out var front, out var rear));
                Assert.InRange(direction * (front.Z - rear.Z) - stock.Length, -tolerance, tolerance);
                Assert.InRange(direction * (frontBogie.Z - rearBogie.Z) - RailStockCatalog.BogieSpacing(expected),
                    -tolerance, tolerance);
                Assert.InRange((frontBogie.Z + rearBogie.Z - front.Z - rear.Z) * 0.5f, -tolerance, tolerance);

                if (unit == 0) firstFront = front.Z;
                else Assert.InRange(direction * (previousRear - front.Z) - RailStockCatalog.CouplerGap,
                    -tolerance, tolerance);
                previousRear = rear.Z;
            }
            Assert.InRange(direction * (firstFront - previousRear) - RailStockCatalog.ComputeTrainLength(locomotive, cars),
                -tolerance, tolerance);
        }

        [Fact]
        public void DoubleTrackOffsetJoinsEdgesAuthoredInOppositeDirections()
        {
            var rail = new RailNetworkV2(512);
            var a = P(20, 80);
            var b = P(120, 80);
            var c = P(220, 80);
            var junction = rail.AddNode(b);
            var ab = rail.AddEdge(rail.AddNode(a), junction, CubicBezier3D.Line(a, b), isDoubleTrack: true);
            var cb = rail.AddEdge(rail.AddNode(c), junction, CubicBezier3D.Line(c, b), isDoubleTrack: true);
            Assert.True(rail.TryGetEdge(ab, out var first));
            Assert.True(rail.TryGetEdge(cb, out var second));

            var firstOffset = rail.ParallelTrackOffset(first, atStart: false);
            var secondOffset = rail.ParallelTrackOffset(second, atStart: false);
            Assert.Equal(4f, firstOffset.Length, 3);
            Assert.Equal(0f, firstOffset.X, 3);
            Assert.Equal(0f, Vec2.Distance(firstOffset, secondOffset), 3);
            Assert.Equal(0f, Vec2.Distance(firstOffset, rail.ParallelTrackOffset(first, atStart: true)), 3);
            Assert.Equal(0f, Vec2.Distance(secondOffset, rail.ParallelTrackOffset(second, atStart: true)), 3);
        }

        [Fact]
        public void DoubleTrackAndTrainConsists_UpgradeAndRoundTripInCitySnapshotV2()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var rA = roads.AddNode(P(40, 140));
            var rB = roads.AddNode(P(460, 140));
            roads.AddEdge(rA, rB, CubicBezier3D.Line(P(40, 140), P(460, 140)), RoadKind.Street);

            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(120, 148), 0, 1, out var s1));
            Assert.True(buildings.TryPlaceManual(BuildingModel.LargeRailStation, new Vec2(320, 152), 0, 1, out var s2));

            var rail = new RailNetworkV2(terrain.WorldSize);
            var n1 = rail.AddNode(P(120, 140));
            var n2 = rail.AddNode(P(220, 140));
            var n3 = rail.AddNode(P(320, 140));

            var singleEdgeId = rail.AddEdge(n1, n2, CubicBezier3D.Line(P(120, 140), P(220, 140)), isDoubleTrack: false);
            var doubleEdgeId = rail.AddEdge(n2, n3, CubicBezier3D.Line(P(220, 140), P(320, 140)), isDoubleTrack: true);

            Assert.Equal(RailNetworkV2.TrackCost(100f) * 2, RailNetworkV2.TrackCost(100f, isDoubleTrack: true));
            Assert.True(rail.TryGetEdge(singleEdgeId, out var e1) && !e1.IsDoubleTrack);
            Assert.True(rail.TryGetEdge(doubleEdgeId, out var e2) && e2.IsDoubleTrack);

            // Upgrade single edge to double track in-place with undo/redo
            Assert.Equal(RailNetworkV2.TrackCost(100f), rail.UpgradeToDoubleTrackCost(singleEdgeId));
            Assert.True(rail.TryUpgradeEdgeToDoubleTrack(singleEdgeId, out var undo, out var redo));
            Assert.True(rail.TryGetEdge(singleEdgeId, out e1) && e1.IsDoubleTrack);
            Assert.True(undo());
            Assert.True(rail.TryGetEdge(singleEdgeId, out e1) && !e1.IsDoubleTrack);
            Assert.True(redo());
            Assert.True(rail.TryGetEdge(singleEdgeId, out e1) && e1.IsDoubleTrack);

            var transit = new TransitSystemV2(null, null) { Buildings = buildings };
            Assert.True(transit.TryCreateRoute(TransitModeV2.RailPassenger,
                new[] { new SavedId(s1.BuildingId), new SavedId(s2.BuildingId) }, "Tuyến Bắc Nam", out var routeId));
            Assert.True(transit.TryAddConsist(routeId.Value, RailStockId.LocomotiveDiesel,
                new[] { RailStockId.PassengerHardSeat, RailStockId.PassengerSoftAc }, out var consistId));

            var economy = new CityEconomyV2(buildings);
            var snapshot = CitySnapshotV2.Capture(economy, new MapSpec(MapStyle.RiverDelta, 42), rail,
                default, transit.StopArray(), transit.RouteArray(), transit.YardArray(), transit.ConsistArray());

            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.True(restored.Rails.TryGetEdge(singleEdgeId, out var restoredE1) && restoredE1.IsDoubleTrack);
            Assert.True(restored.Rails.TryGetEdge(doubleEdgeId, out var restoredE2) && restoredE2.IsDoubleTrack);
            Assert.Single(restored.Transit.Consists);
            Assert.Equal(consistId, restored.Transit.Consists[0].Id);
            Assert.Equal(RailStockId.LocomotiveDiesel, restored.Transit.Consists[0].Locomotive);
            Assert.Equal(2, restored.Transit.Consists[0].Cars.Length);

            // Backward-compatibility check: V4 snapshot with null TrainConsists loads cleanly with 0 consists
            snapshot.TrainConsists = null;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var legacyRestored));
            Assert.Empty(legacyRestored.Transit.Consists);
        }

        [Fact]
        public void InPlaceRailStationUpgrade_KeepsStopAroundObstructionAndPreservesNetwork()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var rA = roads.AddNode(P(20, 200));
            var rB = roads.AddNode(P(490, 200));
            roads.AddEdge(rA, rB, CubicBezier3D.Line(P(20, 200), P(490, 200)), RoadKind.Street);

            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(250, 208), 0, 1, out var stationCmd));
            var stationId = stationCmd.BuildingId;

            // Expansion is optional. Use the actual snapped site as the fixed reference.
            Assert.True(buildings.TryGet(stationId, out var originalStation));
            Assert.False(buildings.HasCompletedRailStationStage1Modules(stationId));
            Assert.True(buildings.TryDryRunUpgradeRailStation(stationId, out _, out var stageIssue));
            Assert.Equal(RailStationUpgradeIssue.None, stageIssue);

            // Complete all 4 Stage-1 modules on RailStation (T, P, T2, P2)
            Assert.True(buildings.TryAttachExtension(stationId, "T", BuildingExtensionKind.PassengerPlatformWing, out _));
            Assert.True(buildings.TryAttachExtension(stationId, "P", BuildingExtensionKind.FreightPlatformWing, out _));
            Assert.True(buildings.TryAttachExtension(stationId, "T2", BuildingExtensionKind.TractorGarage, out _));
            Assert.True(buildings.TryAttachExtension(stationId, "P2", BuildingExtensionKind.ContainerYard, out _));
            Assert.True(buildings.HasCompletedRailStationStage1Modules(stationId));

            // Connect rail network, transit route, and running train to stationId
            var rail = new RailNetworkV2(terrain.WorldSize);
            var nStation = rail.AddNode(P(250, 208));
            var nFar = rail.AddNode(P(470, 208));
            var edgeId = rail.AddEdge(nStation, nFar, CubicBezier3D.Line(P(250, 208), P(470, 208)));
            var runningTrain = rail.DispatchTrain(nStation, nFar, RailStockId.LocomotiveDiesel,
                new[] { RailStockId.PassengerHardSeat, RailStockId.PassengerSoftAc }, 14f, freight: false);
            Assert.True(runningTrain.IsValid);

            var transit = new TransitSystemV2(null, null) { Buildings = buildings };
            Assert.True(buildings.TryPlaceManual(BuildingModel.LargeRailStation, new Vec2(450, 212), 0, 1, out var farStationCmd));
            Assert.True(transit.TryCreateRoute(TransitModeV2.RailPassenger,
                new[] { new SavedId(stationId), new SavedId(farStationCmd.BuildingId) }, "Tuyến 1", out var routeId));
            Assert.True(transit.TryAddConsist(routeId.Value, RailStockId.LocomotiveDiesel,
                new[] { RailStockId.PassengerHardSeat }, out var consistId));

            // Block the +X end of the 260m corridor (at x = 350, within 250 + 130 = 380) so the platform must extend toward -X
            Assert.True(buildings.TryPlaceManual(BuildingModel.Clinic, new Vec2(350, 210), 0, 14, out var eastBlocker));
            Assert.True(buildings.TryDryRunUpgradeRailStation(stationId, out var slidCenter, out var slideIssue));
            Assert.Equal(RailStationUpgradeIssue.None, slideIssue);
            Assert.Equal(originalStation.Position.X, slidCenter.X, 3);

            // Also block the -X end (at x = 150) -> both ends obstructed!
            Assert.True(buildings.TryPlaceManual(BuildingModel.Clinic, new Vec2(150, 210), 0, 14, out var westBlocker));
            Assert.False(buildings.TryDryRunUpgradeRailStation(stationId, out _, out var blockedIssue));
            Assert.Equal(RailStationUpgradeIssue.ObstructedBothEnds, blockedIssue);

            // Remove west blocker so the platform can extend west
            Assert.True(buildings.RemoveBuilding(westBlocker.BuildingId));
            int moneyBefore = buildings.Money;
            Assert.True(buildings.TryUpgradeRailStation(stationId, out var undo, out var redo, out var okIssue));
            Assert.Equal(RailStationUpgradeIssue.None, okIssue);
            Assert.Equal(moneyBefore - BuildingManagerV2.RailStationUpgradeCost, buildings.Money);

            Assert.True(buildings.TryGet(stationId, out var upgraded));
            Assert.Equal(BuildingModel.LargeRailStation, upgraded.Model);
            Assert.Equal(originalStation.Position.X, upgraded.Position.X, 3);
            Assert.NotEqual(0, upgraded.RailPlatformOffset);
            Assert.Equal(40f, upgraded.Width);
            Assert.Equal(20f, upgraded.Depth);
            Assert.Equal(260f, BuildingRules.RailPlatformLength(upgraded.Model));

            // Rail edge, running train, transit route, and consist remain preserved
            Assert.True(rail.TryGetEdge(edgeId, out _));
            Assert.True(rail.HasTrain(runningTrain));
            Assert.True(transit.TryGetRoute(routeId.Value, out _));
            Assert.True(transit.TryGetConsist(consistId, out _));

            // Undo / Redo works cleanly
            Assert.True(undo());
            Assert.True(buildings.TryGet(stationId, out var reverted));
            Assert.Equal(BuildingModel.RailStation, reverted.Model);
            Assert.Equal(moneyBefore, buildings.Money);
            Assert.True(redo());
            Assert.True(buildings.TryGet(stationId, out var reUpgraded));
            Assert.Equal(BuildingModel.LargeRailStation, reUpgraded.Model);
        }
    }
}
