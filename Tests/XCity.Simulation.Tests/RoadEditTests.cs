using System.Collections.Generic;
using System.Linq;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    public sealed class RoadEditTests
    {
        [Fact]
        public void AvenueMarkingOpensAndClosesTheSameMedianForBothHalves()
        {
            var (x, z) = FindLand(196, 6, 10);
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 9).Select(i => (x + 1, z + i)), RoadType.Avenue));
            int edge = x + 2, opposite = x + 1, middle = z + 4;
            var route = new List<int>();
            Assert.False(city.Roads.IsAvenueCrossing(edge, middle));
            Assert.True(city.TrySetRoadMarking(edge, middle, RoadEditRules.Dashed));
            Assert.True(city.Roads.IsAvenueCrossing(opposite, middle));
            Assert.True(city.Roads.TryFindPath(edge, middle - 1, opposite, middle - 1, route));
            Assert.Equal(new[] { 3, 0, 2 }, route);
            Assert.True(city.TrySetRoadMarking(opposite, middle, RoadEditRules.Solid));
            Assert.Equal(RoadEditRules.Solid, city.RoadMarkingAt(edge, middle));
            Assert.False(city.Roads.IsAvenueCrossing(edge, middle));
            Assert.True(city.Roads.TryFindPath(edge, middle - 1, opposite, middle - 1, route));
            Assert.True(route.Count > 3);
            Assert.True(city.TryUndoBuild());
            Assert.True(city.Roads.IsAvenueCrossing(edge, middle));
        }

        [Fact]
        public void AvenueLeftTurnAndUTurnUseDifferentExitsAfterCrossingTheMedian()
        {
            var (x, z) = FindLand(196, 9, 9);
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 8).Select(i => (x + 3, z + i)), RoadType.Avenue));
            Assert.True(city.TrySetCell(x + 2, z + 3, CellType.Road));
            Assert.True(city.TrySetCell(x + 5, z + 3, CellType.Road));
            int east = x + 4, west = x + 3, junction = z + 3;
            var route = new List<int>();
            Assert.True(city.TrySetRoadEdit(east, junction, RoadEditRules.LeftBan(3)));
            Assert.Equal(RoadEditRules.ViaMedian, city.Roads.NextArrival(east, junction, 3, 0));
            Assert.Equal(RoadConnections.South, city.Roads.GetVehicleTurns(west, junction, RoadEditRules.ViaMedian));
            Assert.True(city.Roads.TryFindPath(east, junction - 1, west, junction - 1, route));
            Assert.Equal(new[] { 3, 0, 2 }, route);

            Assert.True(city.TrySetRoadEdit(east, junction, RoadEditRules.UTurnBan(3)));
            Assert.Equal(RoadConnections.West, city.Roads.GetVehicleTurns(west, junction, RoadEditRules.ViaMedian));
            Assert.True(city.Roads.TryFindPath(east, junction - 1, x + 2, junction, route));
            Assert.Equal(new[] { 3, 0, 0 }, route);
            Assert.True(city.Roads.TryFindPath(east, junction - 1, west, junction - 1, route));
            Assert.True(route.Count > 3);
        }

        [Fact]
        public void PedestriansCanCrossOnlyAtJunctionsAndMarkedStraightTiles()
        {
            var city = Cross(out int x, out int z);
            Assert.True(city.Roads.CanPedestrianCross(x, z));
            Assert.False(city.TrySetRoadEdit(x, z, RoadEditRules.Crosswalk));
            Assert.False(city.Roads.CanPedestrianCross(x, z + 2));
            Assert.True(city.TrySetRoadEdit(x, z + 2, RoadEditRules.Crosswalk));
            Assert.True(city.Roads.CanPedestrianCross(x, z + 2));
            Assert.True(city.HasCrosswalk(x, z + 2));
            Assert.True(city.TryUndoBuild());
            Assert.False(city.Roads.CanPedestrianCross(x, z + 2));
        }

        [Fact]
        public void SignsLimitOnlyTheChosenApproachAndRoutingCanReenterFromAnotherArm()
        {
            var city = Cross(out int x, out int z);
            var route = new List<int>();
            Assert.True(city.Roads.TryFindPath(x, z - 1, x - 1, z, route));
            Assert.Equal(new[] { 3, 0 }, route);
            Assert.True(city.TrySetRoadEdit(x, z, RoadEditRules.LeftBan(3) | RoadEditRules.UTurnBan(3)));
            Assert.Equal(RoadConnections.North | RoadConnections.East, city.Roads.GetVehicleTurns(x, z, 3));
            Assert.Equal(RoadConnections.All, city.Roads.GetVehicleTurns(x, z, 2));
            Assert.Equal(RoadConnections.All, city.Roads.GetConnections(x, z));
            Assert.True(city.Roads.TryFindPath(x, z - 1, x - 1, z, route));
            Assert.True(route.Count > 2);
            Assert.True(city.TryUndoBuild());
            Assert.True(city.Roads.TryFindPath(x, z - 1, x - 1, z, route));
            Assert.Equal(new[] { 3, 0 }, route);
        }

        [Fact]
        public void CrosswalkDelayCountsAgainstTheTrafficSearchLimit()
        {
            var (x, z) = FindLand(196, 3, 120);
            var cells = new Dictionary<(int, int), CityCell>();
            for (int i = 0; i < 120; i++) cells[(x + 1, z + i)] = OneWay(RoadConnections.North);
            cells[(x, z)] = Factory();
            cells[(x, z + 119)] = new CityCell { Type = CellType.Commercial, Model = BuildingModel.Market,
                Level = 1, Height = 4f };
            var city = City(cells);
            Assert.False(city.NeedsCargoDelivery(x, z + 119));
            Assert.True(city.TrySetRoadEdit(x + 1, z + 60, RoadEditRules.Crosswalk));
            Assert.True(city.AdvanceTraffic());
            Assert.True(city.NeedsCargoDelivery(x, z + 119));
            Assert.True(city.TryUndoBuild());
            Assert.True(city.AdvanceTraffic());
            Assert.False(city.NeedsCargoDelivery(x, z + 119));
        }

        [Fact]
        public void SignsReportTheLegOfABusRouteThatTheyInterrupt()
        {
            var (x, z) = FindLand(196, 9, 9);
            x += 4;
            z += 4;
            var cells = new Dictionary<(int, int), CityCell> { [(x, z)] = Road };
            for (int i = 1; i <= 3; i++)
            {
                cells[(x, z - i)] = OneWay(RoadConnections.North);
                cells[(x - i, z)] = OneWay(RoadConnections.West);
                cells[(x, z + i)] = OneWay(RoadConnections.North);
            }
            cells[(x + 1, z - 3)] = Factory();
            cells[(x - 3, z + 1)] = new CityCell { Type = CellType.Commercial, Model = BuildingModel.Market,
                Level = 1, Height = 4f };
            var city = City(cells);
            Assert.False(city.NeedsCargoDelivery(x - 3, z + 1));
            Assert.Equal(1, city.GetCargoTraffic(x, z));
            Assert.True(city.TrySetCell(x + 1, z - 2, CellType.CivicService, BuildingModel.BusStop));
            Assert.True(city.TrySetCell(x - 2, z + 1, CellType.CivicService, BuildingModel.BusStop));
            var stops = new[] { CitySimulation.CellIndex(x + 1, z - 2), CitySimulation.CellIndex(x - 2, z + 1) };
            Assert.True(city.TryPlanBusPath(stops, false, out _));
            Assert.True(city.TrySetRoadEdit(x, z, RoadEditRules.LeftBan(3)));
            Assert.False(city.TryPlanBusPath(stops, false, out _, out int interrupted));
            Assert.Equal(0, interrupted);
            Assert.True(city.AdvanceTraffic());
            Assert.True(city.NeedsCargoDelivery(x - 3, z + 1));
            Assert.True(city.CannotShipCargo(x + 1, z - 3));
            Assert.Equal(0, city.GetCargoTraffic(x, z));
        }

        [Fact]
        public void RatiosKeepFourteenSecondsWithHalfSecondsForYellowAndClearance()
        {
            Assert.Equal(SignalPhase.NorthSouth, TrafficLightRules.PhaseAt(0, 7.79, 1));
            Assert.Equal(SignalPhase.NorthSouthYellow, TrafficLightRules.PhaseAt(0, 7.81, 1));
            Assert.Equal(SignalPhase.AllRedBeforeEastWest, TrafficLightRules.PhaseAt(0, 8.31, 1));
            Assert.Equal(SignalPhase.EastWest, TrafficLightRules.PhaseAt(0, 8.81, 1));
            Assert.Equal(SignalPhase.EastWest, TrafficLightRules.PhaseAt(0, 12.99, 1));
            Assert.Equal(SignalPhase.NorthSouth, TrafficLightRules.PhaseAt(0, 14, 1));
            Assert.Equal(SignalPhase.EastWest, TrafficLightRules.PhaseAt(0, 5.21, 2));
            Assert.Equal(SignalPhase.NorthSouth, TrafficLightRules.PhaseAt(0, 14, 2));
        }

        [Fact]
        public void ASignalSplitAppliesToBothAvenueHalves()
        {
            var (x, z) = FindLand(196, 9, 9);
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 8).Select(i => (x + 3, z + i)), RoadType.Avenue));
            Assert.True(city.TrySetCell(x + 2, z + 3, CellType.Road));
            Assert.True(city.TrySetCell(x + 5, z + 3, CellType.Road));
            Assert.True(city.TryToggleTrafficLight(x + 3, z + 3));
            Assert.True(city.TrySetSignalSplit(x + 4, z + 3, 2));
            int anchor = city.TrafficLightAnchor(x + 3, z + 3);
            Assert.Equal(anchor, city.TrafficLightAnchor(x + 4, z + 3));
            Assert.Equal(2, city.GetSignalSplit(anchor));
            Assert.Equal(anchor, Assert.Single(city.CreateSnapshot().signalSplits).index);
        }

        [Fact]
        public void Save22RoundTripsAndUndoRestoresSettingsWhileSave21UsesDefaults()
        {
            var city = Cross(out int x, out int z);
            int anchor = CitySimulation.CellIndex(x, z);
            int flags = RoadEditRules.Solid | RoadEditRules.LeftBan(3);
            Assert.False(city.TrySetSignalSplit(x, z, 1));
            Assert.True(city.TryToggleTrafficLight(x, z));
            Assert.True(city.TrySetSignalSplit(x, z, 1));
            Assert.True(city.TrySetSignalSplit(x, z, 2));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(1, city.GetSignalSplit(anchor));
            Assert.True(city.TrySetRoadEdit(x, z, flags));
            var save = city.CreateSnapshot();
            Assert.Equal(CitySimulation.CurrentSchemaVersion, save.schemaVersion);
            Assert.Single(save.roadEdits);
            Assert.Single(save.signalSplits);
            Assert.True(CitySimulation.TryRestore(save, out var restored));
            Assert.Equal(flags, restored.Roads.GetEdit(x, z));
            Assert.Equal(1, restored.GetSignalSplit(anchor));
            Assert.True(restored.TryToggleTrafficLight(x, z));
            Assert.Equal(0, restored.GetSignalSplit(anchor));
            Assert.True(restored.TryUndoBuild());
            Assert.Equal(1, restored.GetSignalSplit(anchor));
            Assert.True(restored.TrySetCell(x, z, CellType.Empty));
            Assert.Equal(0, restored.Roads.GetEdit(x, z));
            Assert.True(restored.TryUndoBuild());
            Assert.Equal(flags, restored.Roads.GetEdit(x, z));
            Assert.Equal(1, restored.GetSignalSplit(anchor));
            Assert.True(restored.TryBuildRoad(new[] { (x, z) }, RoadType.Boulevard));
            Assert.Equal(0, restored.Roads.GetEdit(x, z));
            Assert.True(restored.TryUndoBuild());
            Assert.Equal(flags, restored.Roads.GetEdit(x, z));

            save.schemaVersion = 21;
            Assert.True(CitySimulation.TryRestore(save, out var old));
            Assert.Equal(anchor, old.TrafficLightAnchor(x, z));
            Assert.Equal(0, old.GetSignalSplit(anchor));
            Assert.Equal(0, old.Roads.GetEdit(x, z));
        }

        private static CityCell OneWay(RoadConnections heading) =>
            new CityCell { Type = CellType.Road, RoadType = RoadType.OneWay, OneWayExit = heading };

        private static CitySimulation Cross(out int x, out int z)
        {
            (x, z) = FindLand(196, 9, 9);
            x += 4;
            z += 4;
            var cells = new Dictionary<(int, int), CityCell>();
            for (int i = -3; i <= 3; i++)
            {
                cells[(x + i, z)] = Road;
                cells[(x, z + i)] = Road;
            }
            return City(cells);
        }
    }
}
