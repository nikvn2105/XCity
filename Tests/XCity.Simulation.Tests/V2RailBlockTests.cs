using System;
using Xunit;
using XCity.V2;

namespace XCity.Simulation.Tests
{
    public sealed class V2RailBlockTests
    {
        private static Vec3 P(float x, float z = 40f) => new Vec3(x, 0f, z);

        [Fact]
        public void FreightTrainCanDispatchAcrossACurvedBlockBoundary()
        {
            var rail = new RailNetworkV2(1024);
            var start = new Vec3(450, 4.12f, 347);
            var end = new Vec3(635, 4.12f, 374);
            var from = rail.AddNode(start);
            var to = rail.AddNode(end);
            var curve = new CubicBezier3D(start, new Vec3(507, 4.12f, 304), new Vec3(576, 4.12f, 414), end);
            curve.Split(.23f, out var first, out var second);
            var boundary = rail.AddNode(first.P3);
            var entry = rail.AddEdge(from, boundary, first, isDoubleTrack: true);
            var exit = rail.AddEdge(boundary, to, second, isDoubleTrack: true);
            rail.SetPlatformSignalBoundary(boundary, true);

            var cars = new[] { RailStockId.FreightOpen, RailStockId.FreightTanker, RailStockId.FreightContainer };
            Assert.True(rail.DispatchTrain(from, to, RailStockId.LocomotiveDiesel, cars, 12f, freight: true).IsValid);
            rail.StepTrains(4f);
            AssertSignal(rail, entry, false, false);
            AssertSignal(rail, exit, true, true);
        }

        [Fact]
        public void SignalsPassThroughOrdinaryRailJointsAndSplitAtJunctions()
        {
            var rail = new RailNetworkV2(512);
            var a = rail.AddNode(P(20));
            var b = rail.AddNode(P(120));
            var c = rail.AddNode(P(220));
            var d = rail.AddNode(P(120, 140));
            var ab = rail.AddEdge(a, b, CubicBezier3D.Line(P(20), P(120)));
            var cb = rail.AddEdge(c, b, CubicBezier3D.Line(P(220), P(120)));

            Assert.Equal(2, rail.BlockSignals.Count);
            AssertSignal(rail, ab, true, false);
            AssertSignal(rail, cb, true, false);

            var bd = rail.AddEdge(b, d, CubicBezier3D.Line(P(120), P(120, 140)));
            Assert.Equal(6, rail.BlockSignals.Count);
            AssertSignal(rail, ab, false, false);
            AssertSignal(rail, cb, false, false);
            AssertSignal(rail, bd, true, false);
            AssertSignal(rail, bd, false, false);

            Assert.True(rail.RemoveEdge(bd));
            Assert.Equal(2, rail.BlockSignals.Count);
            AssertSignal(rail, ab, true, false);
            AssertSignal(rail, cb, true, false);
        }

        [Fact]
        public void ClosedRailLoopGetsTwoSignalsForOneBlockWhenAPlatformIsAdded()
        {
            var rail = new RailNetworkV2(512);
            var a = rail.AddNode(P(20));
            var b = rail.AddNode(P(120));
            var c = rail.AddNode(P(120, 140));
            var ab = rail.AddEdge(a, b, CubicBezier3D.Line(P(20), P(120)));
            rail.AddEdge(b, c, CubicBezier3D.Line(P(120), P(120, 140)));
            var ca = rail.AddEdge(c, a, CubicBezier3D.Line(P(120, 140), P(20)));

            Assert.Empty(rail.BlockSignals);
            rail.SetPlatformSignalBoundary(a, true);
            Assert.Equal(2, rail.BlockSignals.Count);
            AssertSignal(rail, ab, true, false);
            AssertSignal(rail, ca, false, false);

            Assert.True(rail.DispatchTrain(b, c, 2, 10f).IsValid);
            AssertSignal(rail, ab, true, true);
            AssertSignal(rail, ca, false, true);
        }

        [Fact]
        public void StationPlacementAndUndoChangeBlockBoundariesWithoutChangingExistingRails()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var roadStart = roads.AddNode(P(20, 140));
            var roadEnd = roads.AddNode(P(490, 140));
            roads.AddEdge(roadStart, roadEnd, CubicBezier3D.Line(P(20, 140), P(490, 140)), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            var rail = new RailNetworkV2(terrain.WorldSize);
            var a = rail.AddNode(P(40, 148));
            var b = rail.AddNode(P(250, 148));
            var c = rail.AddNode(P(460, 148));
            var ab = rail.AddEdge(a, b, CubicBezier3D.Line(P(40, 148), P(250, 148)));
            var bc = rail.AddEdge(b, c, CubicBezier3D.Line(P(250, 148), P(460, 148)));
            var city = new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic, rail, null, null, default);

            Assert.Equal(2, rail.BlockSignals.Count);
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(250, 148), 0, 1, out var station));
            Assert.Equal(b, city.StationNode(station.BuildingId));
            Assert.Equal(4, rail.BlockSignals.Count);
            AssertSignal(rail, ab, false, false);
            AssertSignal(rail, bc, true, false);

            var snapshot = CitySnapshotV2.Capture(city);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Equal(b, restored.StationNode(station.BuildingId));
            Assert.Equal(4, restored.Rails.BlockSignals.Count);
            AssertSignal(restored.Rails, ab, false, false);
            AssertSignal(restored.Rails, bc, true, false);

            Assert.True(station.Undo());
            Assert.Equal(new[] { ab, bc }, rail.Edges);
            Assert.Equal(2, rail.BlockSignals.Count);
            AssertSignal(rail, ab, true, false);
            AssertSignal(rail, bc, false, false);
        }

        [Fact]
        public void SignalOccupancySpansTheEntireTrainAndUpdatesWithoutAllocation()
        {
            var rail = new RailNetworkV2(512);
            var a = rail.AddNode(P(20));
            var b = rail.AddNode(P(120));
            var c = rail.AddNode(P(170));
            var d = rail.AddNode(P(370));
            var ab = rail.AddEdge(a, b, CubicBezier3D.Line(P(20), P(120)));
            var bc = rail.AddEdge(b, c, CubicBezier3D.Line(P(120), P(170)));
            var cd = rail.AddEdge(c, d, CubicBezier3D.Line(P(170), P(370)));
            rail.SetPlatformSignalBoundary(c, true);

            var train = rail.DispatchTrain(a, d, RailStockId.LocomotiveDiesel,
                new[] { RailStockId.PassengerHardSeat, RailStockId.PassengerHardSeat,
                    RailStockId.PassengerHardSeat, RailStockId.PassengerHardSeat }, 10f);
            Assert.True(train.IsValid);
            Assert.Equal(4, rail.BlockSignals.Count);
            AssertBlocks(true, false);

            rail.StepTrains(5f);
            AssertBlocks(true, true);

            rail.StepTrains(11f);
            AssertBlocks(false, true);

            int signalCount = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 32; i++)
            {
                rail.StepTrains(.125f);
                var signals = rail.BlockSignals;
                for (int j = 0; j < signals.Count; j++)
                    if (signals[j].IsOccupied) signalCount++;
            }
            Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.Equal(64, signalCount);

            Assert.True(rail.RemoveTrain(train));
            AssertBlocks(false, false);

            void AssertBlocks(bool leftOccupied, bool rightOccupied)
            {
                AssertSignal(rail, ab, true, leftOccupied);
                AssertSignal(rail, bc, false, leftOccupied);
                AssertSignal(rail, cd, true, rightOccupied);
                AssertSignal(rail, cd, false, rightOccupied);
            }
        }

        [Fact]
        public void ATrainOccupiesOnlyItsPhysicalRouteOnSeparateParallelEdges()
        {
            var rail = new RailNetworkV2(512);
            var a = rail.AddNode(P(20));
            var b = rail.AddNode(P(220));
            var c = rail.AddNode(P(20, 44));
            var d = rail.AddNode(P(220, 44));
            var ab = rail.AddEdge(a, b, CubicBezier3D.Line(P(20), P(220)), isDoubleTrack: true);
            var cd = rail.AddEdge(c, d, CubicBezier3D.Line(P(20, 44), P(220, 44)));

            Assert.True(rail.DispatchTrain(b, a, 2, 10f).IsValid);
            Assert.Equal(4, rail.BlockSignals.Count);
            AssertSignal(rail, ab, true, true);
            AssertSignal(rail, ab, false, true);
            AssertSignal(rail, cd, true, false);
            AssertSignal(rail, cd, false, false);
        }

        private static void AssertSignal(RailNetworkV2 rail, EntityId edge, bool forward, bool occupied)
        {
            var signal = Assert.Single(rail.BlockSignals, signal => signal.EdgeId == edge && signal.Forward == forward);
            Assert.Equal(occupied, signal.IsOccupied);
        }
    }
}
