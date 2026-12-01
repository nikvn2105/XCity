using System.Collections.Generic;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    public sealed class TrafficLightTests
    {
        [Fact]
        public void SignalPriorityChangesBothApproachCostsAndRepublishesOnUndo()
        {
            var city = Junction(out int x, out int z);
            Assert.True(city.TryToggleTrafficLight(x, z));
            while (!city.AdvanceTraffic()) { }
            int version = city.TrafficVersion;
            int average = TrafficLightRules.WaitDecitiles(x, z);
            Assert.True(city.TrySetSignalSplit(x, z, 1));
            int preference = TrafficLightRules.SignalPreference(city.GetSignalSplit(CitySimulation.CellIndex(x, z)));
            Assert.True(TrafficLightRules.WaitForApproach(average, preference, 2) < average);
            Assert.True(TrafficLightRules.WaitForApproach(average, preference, 0) > average);
            while (!city.AdvanceTraffic()) { }
            Assert.Equal(version + 1, city.TrafficVersion);

            Assert.True(city.TryUndoBuild());
            while (!city.AdvanceTraffic()) { }
            Assert.Equal(version + 2, city.TrafficVersion);
            Assert.Equal(0, city.GetSignalSplit(CitySimulation.CellIndex(x, z)));
        }

        [Fact]
        public void InstallationAndRemovalAreUndoableAndCostOnlyOnce()
        {
            var city = Junction(out int x, out int z);
            Assert.Equal(SignalQuote.NotJunction, city.QuoteTrafficLight(x + 1, z));
            Assert.False(city.TryToggleTrafficLight(x + 1, z));
            int money = city.Money;
            Assert.True(city.TryToggleTrafficLight(x, z));
            Assert.Equal(money - 120, city.Money);
            Assert.True(city.TrafficLightAnchor(x, z) >= 0);
            Assert.True(city.TryToggleTrafficLight(x, z));
            Assert.Equal(money - 120, city.Money);
            Assert.Equal(-1, city.TrafficLightAnchor(x, z));
            Assert.True(city.TryUndoBuild());
            Assert.True(city.TrafficLightAnchor(x, z) >= 0);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(-1, city.TrafficLightAnchor(x, z));
            Assert.Equal(money, city.Money);
        }

        [Fact]
        public void EditsRestoreOrRemoveLightsAndSchema20IgnoresThem()
        {
            var city = Junction(out int x, out int z);
            Assert.True(city.TryToggleTrafficLight(x, z));
            var save = city.CreateSnapshot();
            Assert.Equal(CitySimulation.CurrentSchemaVersion, save.schemaVersion);
            Assert.Equal(new[] { CitySimulation.CellIndex(x, z) }, save.trafficLights);
            Assert.True(CitySimulation.TryRestore(save, out var restored));
            Assert.Equal(CitySimulation.CellIndex(x, z), restored.TrafficLightAnchor(x, z));
            Assert.True(restored.TrySetCell(x, z, CellType.Empty));
            Assert.Equal(-1, restored.TrafficLightAnchor(x, z));
            Assert.Null(restored.CreateSnapshot().trafficLights);
            Assert.True(restored.TryUndoBuild());
            Assert.Equal(CitySimulation.CellIndex(x, z), restored.TrafficLightAnchor(x, z));

            save.schemaVersion = 20;
            Assert.True(CitySimulation.TryRestore(save, out var old));
            Assert.Equal(-1, old.TrafficLightAnchor(x, z));
            Assert.Null(old.CreateSnapshot().trafficLights);
        }

        [Theory]
        [InlineData(false, 2)]
        [InlineData(true, 4)]
        public void EntireAvenueJunctionUsesOnePhaseAndOnePrice(bool wideCrossing, int expected)
        {
            var (x, z) = FindLand(196, 9, 9);
            var city = new CitySimulation();
            var north = new List<(int, int)>();
            var east = new List<(int, int)>();
            for (int i = 0; i < 8; i++)
            {
                north.Add((x + 3, z + i));
                east.Add((x + i, z + 3));
            }
            Assert.True(city.TryBuildRoad(north, RoadType.Avenue));
            if (wideCrossing) Assert.True(city.TryBuildRoad(east, RoadType.Avenue));
            else
            {
                Assert.True(city.TrySetCell(x + 2, z + 3, CellType.Road));
                Assert.True(city.TrySetCell(x + 5, z + 3, CellType.Road));
            }

            int money = city.Money;
            Assert.True(city.TryToggleTrafficLight(x + 4, z + 3));
            Assert.Equal(money - 120, city.Money);
            int anchor = city.TrafficLightAnchor(x + 3, z + 3);
            Assert.Equal(CitySimulation.CellIndex(x + 3, z + 3), anchor);
            Assert.Equal(anchor, city.TrafficLightAnchor(x + 4, z + 3));
            if (wideCrossing)
            {
                Assert.Equal(anchor, city.TrafficLightAnchor(x + 3, z + 4));
                Assert.Equal(anchor, city.TrafficLightAnchor(x + 4, z + 4));
            }
            Assert.Equal(expected, city.CreateSnapshot().trafficLights.Length);
            Assert.True(city.TryToggleTrafficLight(x + 3, z + 3));
            Assert.Null(city.CreateSnapshot().trafficLights);
        }

        [Fact]
        public void SignalCycleSeparatesApproachesAndKeepsOneSecondClearance()
        {
            Assert.Equal(SignalPhase.NorthSouth, TrafficLightRules.PhaseAt(0, 5.99));
            Assert.Equal(SignalPhase.NorthSouthYellow, TrafficLightRules.PhaseAt(0, 6.0));
            Assert.Equal(SignalPhase.AllRedBeforeEastWest, TrafficLightRules.PhaseAt(0, 6.5));
            Assert.Equal(SignalPhase.EastWest, TrafficLightRules.PhaseAt(0, 7.0));
            Assert.Equal(SignalPhase.EastWestYellow, TrafficLightRules.PhaseAt(0, 13.0));
            Assert.Equal(SignalPhase.AllRedBeforeNorthSouth, TrafficLightRules.PhaseAt(0, 13.5));
            Assert.Equal(SignalPhase.NorthSouth, TrafficLightRules.PhaseAt(0, 14.0));
            Assert.NotEqual(TrafficLightRules.PhaseAt(0, 0.0), TrafficLightRules.PhaseAt(1, 0.0));
            Assert.False(TrafficLightRules.CanDrive(SignalPhase.NorthSouthYellow, 3, true, true));
            Assert.False(TrafficLightRules.CanDrive(SignalPhase.NorthSouth, 1, true, false));
            Assert.True(TrafficLightRules.CanDrive(SignalPhase.NorthSouth, 1, true, true));
            Assert.False(TrafficLightRules.CanDrive(SignalPhase.NorthSouth, 1, false, true));
            Assert.True(TrafficLightRules.CanDrive(SignalPhase.NorthSouth, 3, false, true));
            Assert.True(TrafficLightRules.CanWalk(SignalPhase.NorthSouth, 1));
            Assert.False(TrafficLightRules.CanWalk(SignalPhase.NorthSouth, 3));
        }

        [Fact]
        public void SignalCapacityAndDelayKeepUnsignaledUnitsExact()
        {
            Assert.Equal(40, TrafficLightRules.CapacityUnits(10, false));
            Assert.Equal(50, TrafficLightRules.CapacityUnits(10, true));
            Assert.Equal(100, TrafficLightRules.CapacityUnits(20, true));
            Assert.Equal(3, TrafficLightRules.WaitDecitiles(0, 0) + TrafficLightRules.WaitDecitiles(0, 1));
        }

        [Fact]
        public void FreightLoadUsesSignalCapacityAndUndoRecoversTheOldResult()
        {
            var (x, z) = FindLand(196, 5, 15);
            var cells = new Dictionary<(int, int), CityCell>();
            for (int i = 0; i < 15; i++) cells[(x + 1, z + i)] = Road;
            cells[(x + 2, z + 7)] = Road;
            cells[(x, z + 2)] = Factory();
            cells[(x, z + 12)] = new CityCell { Type = CellType.Commercial, Model = BuildingModel.Market,
                Level = 1, Height = 4f };
            var city = City(cells);
            Assert.Equal(6, city.GetTrafficLoad(x + 1, z + 7));
            Assert.True(city.TryToggleTrafficLight(x + 1, z + 7));
            Assert.True(city.AdvanceTraffic());
            Assert.Equal(5, city.GetTrafficLoad(x + 1, z + 7));
            Assert.Equal(6, city.GetTrafficLoad(x + 1, z + 8));
            Assert.True(city.TryUndoBuild());
            Assert.True(city.AdvanceTraffic());
            Assert.Equal(6, city.GetTrafficLoad(x + 1, z + 7));
        }

        private static CitySimulation Junction(out int x, out int z)
        {
            (x, z) = FindLand(196, 7, 7);
            x += 2;
            z += 2;
            return City(new Dictionary<(int, int), CityCell>
            {
                [(x, z)] = Road, [(x + 1, z)] = Road, [(x - 1, z)] = Road,
                [(x, z - 1)] = Road, [(x, z + 1)] = Road
            });
        }
    }
}
