using System.Collections.Generic;
using System.Linq;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class RoadEditSelectionTests
    {
        [Fact]
        public void SameWidthUpgradeKeepsStopsConnectionsAndEditsWithOneUndo()
        {
            var city = Straight(out int x, out int z);
            Assert.True(city.TrySetRoadMarking(x, z + 1, RoadEditRules.Dashed));
            Assert.True(city.TrySetRoadEdit(x, z + 2, RoadEditRules.Crosswalk));
            Assert.True(city.TrySetCell(x + 1, z + 2, CellType.CivicService, BuildingModel.BusStop));
            var targets = Sweep(city, (x, z + 1), (x, z + 3)).Targets;
            int money = city.Money;
            int stop = Index(x + 1, z + 2);
            var surface = city.Roads.SurfaceConnections(x, z + 2);
            Assert.True(city.TryGetBusBoarding(stop, out int before, out _));
            Assert.Equal(RoadUpgradeIssue.None, city.QuoteRoadUpgrade(targets, RoadType.Boulevard, out int cost));
            Assert.Equal(3 * RoadCatalog.UpgradeCost(RoadType.Street, RoadType.Boulevard), cost);
            Assert.False(city.TryApplyRoadUpgrade(targets, RoadType.Boulevard, cost - 1));
            Assert.True(city.TryApplyRoadUpgrade(targets, RoadType.Boulevard, cost));
            Assert.Equal(money - cost, city.Money);
            Assert.Equal(surface, city.Roads.SurfaceConnections(x, z + 2));
            Assert.True(city.TryGetBusBoarding(stop, out int after, out _));
            Assert.Equal(before, after);
            Assert.Equal(RoadEditRules.Dashed, city.RoadMarkingAt(x, z + 1));
            Assert.True(city.HasCrosswalk(x, z + 2));
            Assert.Equal(RoadType.Boulevard, city.GetCell(x, z + 3).RoadType);
            var snapshot = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(snapshot);
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            Assert.Equal(RoadType.Boulevard, loaded.GetCell(x, z + 3).RoadType);
            Assert.True(loaded.HasCrosswalk(x, z + 2));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(money, city.Money);
            Assert.Equal(RoadType.Street, city.GetCell(x, z + 3).RoadType);
            Assert.Equal(RoadEditRules.Dashed, city.RoadMarkingAt(x, z + 1));
            Assert.True(city.HasCrosswalk(x, z + 2));
        }

        [Fact]
        public void UpgradeRejectsAnInvalidTargetOrStaleSelectionWithoutPartialChanges()
        {
            var city = Straight(out int x, out int z);
            var targets = Sweep(city, (x, z + 1), (x, z + 4)).Targets;
            Assert.Equal(RoadUpgradeIssue.Unsupported, city.QuoteRoadUpgrade(targets, RoadType.Avenue, out _));
            Assert.Equal(RoadUpgradeIssue.None, city.QuoteRoadUpgrade(targets, RoadType.Boulevard, out int cost));
            Assert.True(city.TrySetCell(x, z + 4, CellType.Empty));
            int money = city.Money;
            Assert.Equal(RoadUpgradeIssue.Changed, city.QuoteRoadUpgrade(targets, RoadType.Boulevard, out _));
            Assert.False(city.TryApplyRoadUpgrade(targets, RoadType.Boulevard, cost));
            Assert.Equal(money, city.Money);
            Assert.Equal(RoadType.Street, city.GetCell(x, z + 2).RoadType);
        }

        [Fact]
        public void UniformSweepUpdatesAllTilesAndPublishesAfterTheBatch()
        {
            var city = Straight(out int x, out int z);
            var targets = Sweep(city, (x, z + 1), (x, z + 4), (x, z + 2)).Targets;
            Assert.Equal(4, targets.Count);
            var notified = new HashSet<int>();
            bool applying = true;
            city.RoadEditChanged += (tx, tz) =>
            {
                Assert.True(notified.Add(Index(tx, tz)));
                Assert.All(targets, t => Assert.Equal(applying ? RoadEditRules.Dashed : 0,
                    city.RoadMarkingAt(t.Index / CitySimulation.GridSize, t.Index % CitySimulation.GridSize)));
            };
            Assert.True(Apply(city, targets, RoadEditRules.MarkingMask, RoadEditRules.Dashed));
            Assert.Equal(4, notified.Count);
            Assert.Equal(0, city.RoadMarkingAt(x, z + 5));

            notified.Clear();
            applying = false;
            Assert.True(city.TryUndoBuild());
            Assert.Equal(4, notified.Count);
        }

        [Fact]
        public void MixedMarkingLocksOnlyMarkingAndUndoKeepsEachTilesPreviousFlags()
        {
            var city = Straight(out int x, out int z);
            Assert.True(city.TrySetRoadMarking(x, z + 1, RoadEditRules.Dashed));
            Assert.True(city.TrySetRoadMarking(x, z + 2, RoadEditRules.Solid));
            var targets = Sweep(city, (x, z + 1), (x, z + 3)).Targets;

            Assert.Equal(RoadEditStatus.Mixed, city.InspectRoadEdit(targets, RoadEditRules.MarkingMask).Status);
            Assert.False(Apply(city, targets, RoadEditRules.MarkingMask, RoadEditRules.Solid));
            Assert.Equal(RoadEditStatus.Ready, city.InspectRoadEdit(targets, RoadEditRules.Crosswalk).Status);
            Assert.True(Apply(city, targets, RoadEditRules.Crosswalk, RoadEditRules.Crosswalk));
            for (int i = 1; i <= 3; i++) Assert.True(city.HasCrosswalk(x, z + i));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(RoadEditRules.Dashed, city.Roads.GetEdit(x, z + 1));
            Assert.Equal(RoadEditRules.Solid, city.Roads.GetEdit(x, z + 2));
            Assert.Equal(0, city.Roads.GetEdit(x, z + 3));
        }

        [Fact]
        public void SweepCanTurnAndBacktrackWithoutJumpingDiagonallyOrOverGaps()
        {
            var (x, z) = FindLand(196, 10, 10);
            var city = City(new Dictionary<(int, int), CityCell>
            {
                [(x + 1, z + 1)] = Road, [(x + 1, z + 2)] = Road, [(x + 2, z + 2)] = Road,
                [(x + 3, z + 2)] = Road, [(x + 5, z + 2)] = Road
            });
            var sweep = Sweep(city, (x + 1, z + 1), (x + 2, z + 2));
            Assert.Single(sweep.Targets);
            sweep.Visit(city, Index(x + 1, z + 1)); // Return to the road before extending.
            sweep.Visit(city, Index(x + 1, z + 2));
            sweep.Visit(city, Index(x + 2, z + 2));
            sweep.Visit(city, Index(x + 1, z + 2));
            sweep.Visit(city, Index(x + 2, z + 2));
            sweep.Visit(city, Index(x + 5, z + 2));
            Assert.Equal(new[] { Index(x + 1, z + 1), Index(x + 1, z + 2), Index(x + 2, z + 2), Index(x + 3, z + 2) },
                sweep.Targets.Select(t => t.Index));
            Assert.Equal(RoadEditStatus.Unsupported, city.InspectRoadEdit(sweep.Targets, RoadEditRules.Crosswalk).Status);
        }

        [Fact]
        public void EachApproachAndEachTurnIsCheckedIndependentlyAcrossJunctions()
        {
            var (x, z) = FindLand(196, 10, 10);
            var city = City(new Dictionary<(int, int), CityCell>
            {
                [(x + 1, z + 3)] = Road, [(x + 2, z + 3)] = Road, [(x + 3, z + 3)] = Road,
                [(x + 4, z + 3)] = Road, [(x + 2, z + 2)] = Road, [(x + 3, z + 4)] = Road
            });
            x += 2;
            z += 3;
            var targets = Sweep(city, (x, z), (x + 1, z)).Targets;
            Assert.Equal(RoadEditStatus.Unsupported, city.InspectRoadEdit(targets, RoadEditRules.LeftBan(3)).Status);
            Assert.Equal(RoadEditStatus.Unsupported, city.InspectRoadEdit(targets, RoadEditRules.UTurnBan(2)).Status);
            Assert.True(city.TrySetRoadEdit(x, z, RoadEditRules.LeftBan(1)));
            Assert.Equal(RoadEditStatus.Mixed, city.InspectRoadEdit(targets, RoadEditRules.LeftBan(1)).Status);
            Assert.Equal(RoadEditStatus.Ready, city.InspectRoadEdit(targets, RoadEditRules.UTurnBan(1)).Status);
            Assert.True(Apply(city, targets, RoadEditRules.UTurnBan(1), RoadEditRules.UTurnBan(1)));
            Assert.Equal(RoadEditRules.LeftBan(1) | RoadEditRules.UTurnBan(1), city.Roads.GetEdit(x, z));
        }

        [Fact]
        public void ChangingARoadOrTheDisplayedValueRejectsTheWholeAction()
        {
            var city = Straight(out int x, out int z);
            var targets = Sweep(city, (x, z + 1), (x, z + 4)).Targets;
            var ready = city.InspectRoadEdit(targets, RoadEditRules.MarkingMask);
            Assert.True(city.TrySetCell(x, z + 3, CellType.Empty));
            Assert.False(city.TryApplyRoadEdit(targets, RoadEditRules.MarkingMask, RoadEditRules.Dashed, ready, out var status));
            Assert.Equal(RoadEditStatus.Changed, status);
            Assert.Equal(0, city.RoadMarkingAt(x, z + 1));
            Assert.Equal(0, city.RoadMarkingAt(x, z + 4));
            Assert.True(city.TryUndoBuild());

            Assert.True(Apply(city, targets, RoadEditRules.MarkingMask, RoadEditRules.Dashed));
            Assert.False(city.TryApplyRoadEdit(targets, RoadEditRules.MarkingMask, RoadEditRules.Solid, ready, out status));
            Assert.Equal(RoadEditStatus.Changed, status);
            Assert.Equal(RoadEditRules.Dashed, city.RoadMarkingAt(x, z + 1));
        }

        [Fact]
        public void AvenueStrokeStaysOnItsHalfButMarkingsAndUndoCoverBoth()
        {
            var (x, z) = FindLand(196, 9, 10);
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 9).Select(i => (x + 3, z + i)), RoadType.Avenue));
            for (int i = 2; i <= 4; i++)
                Assert.True(city.TrySetRoadMarking(x + 4, z + i, RoadEditRules.Dashed));

            var targets = Sweep(city, (x + 3, z + 2), (x + 3, z + 4), (x + 4, z + 4)).Targets;
            Assert.Equal(3, targets.Count);
            Assert.True(Apply(city, targets, RoadEditRules.MarkingMask, RoadEditRules.Solid));
            for (int i = 2; i <= 4; i++)
            {
                Assert.Equal(RoadEditRules.Solid, city.RoadMarkingAt(x + 3, z + i));
                Assert.Equal(RoadEditRules.Solid, city.RoadMarkingAt(x + 4, z + i));
                Assert.Equal(0, city.Roads.GetEdit(x + 4, z + i));
            }
            Assert.True(city.TryUndoBuild());
            for (int i = 2; i <= 4; i++)
            {
                Assert.Equal(0, city.Roads.GetEdit(x + 3, z + i));
                Assert.Equal(RoadEditRules.Dashed, city.Roads.GetEdit(x + 4, z + i));
                Assert.Equal(RoadEditRules.Dashed, city.RoadMarkingAt(x + 3, z + i));
            }
        }

        [Fact]
        public void SignalSplitsRequireOneGroupAndReuseItsSingleUndo()
        {
            var (x, z) = FindLand(196, 9, 9);
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 8).Select(i => (x + 3, z + i)), RoadType.Avenue));
            foreach (int i in new[] { 2, 5 })
            {
                Assert.True(city.TrySetCell(x + 2, z + i, CellType.Road));
                Assert.True(city.TrySetCell(x + 5, z + i, CellType.Road));
                Assert.True(city.TryToggleTrafficLight(x + 3, z + i));
            }

            var group = new[] { Target(x + 3, z + 2), Target(x + 4, z + 2) };
            var mixed = new[] { group[0], Target(x + 3, z + 5) };
            var partlySignaled = new[] { group[0], Target(x + 3, z + 3) };
            int option = CitySimulation.SignalRoadEdit;
            Assert.Equal(RoadEditStatus.DifferentSignals, city.InspectRoadEdit(mixed, option).Status);
            Assert.Equal(RoadEditStatus.Unsupported, city.InspectRoadEdit(partlySignaled, option).Status);
            Assert.True(Apply(city, group, option, 2));
            int anchor = city.TrafficLightAnchor(x + 3, z + 2);
            Assert.Equal(2, city.GetSignalSplit(anchor));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(0, city.GetSignalSplit(anchor));

            RoadEditTarget Target(int tx, int tz) => new RoadEditTarget(city, Index(tx, tz));
        }

        private static CitySimulation Straight(out int x, out int z)
        {
            (x, z) = FindLand(196, 4, 10);
            var cells = new Dictionary<(int, int), CityCell>();
            for (int i = 0; i < 8; i++) cells[(x, z + i)] = Road;
            return City(cells);
        }

        private static RoadEditSelection Sweep(CitySimulation city, params (int X, int Z)[] cells)
        {
            var selection = new RoadEditSelection();
            foreach (var cell in cells) selection.Visit(city, Index(cell.X, cell.Z));
            return selection;
        }

        private static bool Apply(CitySimulation city, IReadOnlyList<RoadEditTarget> targets, int option, int value) =>
            city.TryApplyRoadEdit(targets, option, value, city.InspectRoadEdit(targets, option), out _);

        private static int Index(int x, int z) => CitySimulation.CellIndex(x, z);
    }
}
