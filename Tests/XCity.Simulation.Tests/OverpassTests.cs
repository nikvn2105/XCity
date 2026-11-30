using System.Collections.Generic;
using System.Linq;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class OverpassTests
    {
        [Fact]
        public void RampHeightAndSlopeAreSmoothThroughEveryTileAndMeetTheLevelDeck()
        {
            const float elevation = 2f;
            int tiles = CitySimulation.OverpassLength - 1;
            BridgeProfile Profile(int i) => new BridgeProfile(CitySimulation.BridgeAlongX,
                i, tiles, elevation, elevation, overpass: true);

            Assert.Equal(elevation, Profile(0).HeightAt(0f));
            Assert.Equal(0f, Profile(0).SlopeAt(0f));
            Assert.Equal(elevation, Profile(tiles - 1).HeightAt(1f));
            Assert.Equal(0f, Profile(tiles - 1).SlopeAt(1f));
            Assert.True(Profile(0).HeightAt(.25f) < elevation + CitySimulation.OverpassRise * .25f / 4f);
            Assert.True(Profile(0).SlopeAt(.75f) > Profile(0).SlopeAt(.25f));
            Assert.Equal(elevation + CitySimulation.OverpassRise, Profile(tiles / 2).HeightAt(.5f));
            Assert.Equal(0f, Profile(tiles / 2).SlopeAt(.5f));

            for (int i = 0; i < tiles - 1; i++)
            {
                Assert.Equal(Profile(i).HeightAt(1f), Profile(i + 1).HeightAt(0f));
                Assert.Equal(Profile(i).SlopeAt(1f), Profile(i + 1).SlopeAt(0f));
            }
            for (int i = 0; i < tiles; i++)
            {
                var ramp = Profile(i);
                float derivative = (ramp.HeightAt(.501f) - ramp.HeightAt(.499f)) / .002f;
                Assert.InRange(derivative - ramp.SlopeAt(.5f), -.001f, .001f);
                Assert.Equal(ramp.HeightAt(.25f), Profile(tiles - i - 1).HeightAt(.75f), 5);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void BothRoadsRemainContinuousWithoutATurnBetweenThem(bool northbound)
        {
            var (x, z) = FlatSite();
            var city = Cross(x, z, northbound);
            Assert.Equal(OverpassQuote.Ready, Quote(city, x, z, northbound, out int cost));
            Assert.True(city.TryToggleTrafficLight(x, z));
            int balance = city.Money;
            Assert.True(Build(city, x, z, northbound));
            Assert.Equal(balance - cost, city.Money);
            CheckRoutes(city, x, z, northbound);
            int tileCapacity = RoadCatalog.Capacity(RoadType.Street);
            Assert.Equal(5 * tileCapacity, city.RoadCapacityAt(x, z));
            Assert.Equal(11 * tileCapacity, city.RoadCapacityAt(x + (northbound ? 0 : 4), z + (northbound ? 4 : 0)));
            Assert.True(city.TryGetOverpassProfile(x, z, out var center));
            Assert.Equal(CitySimulation.OverpassRise, center.Middle - WorldTerrain.SurfaceY(x, z), 3);
            Assert.False(city.TryGetBridgeProfile(x, z, out _));
            Assert.False(city.Roads.IsJunction(x, z));
            Assert.Equal(-1, city.TrafficLightAnchor(x, z));
            Assert.False(city.Roads.CanWalkBetween(x, z, northbound ? 3 : 1));

            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var loaded, deferTraffic: true));
            CheckRoutes(loaded, x, z, northbound);
            Assert.True(loaded.TryGetOverpassProfile(x, z, out var loadedCenter));
            Assert.Equal(center.Middle, loadedCenter.Middle);
        }

        [Fact]
        public void RemovingOneLayerAndUndoLeaveTheOtherLayerIntact()
        {
            var (x, z) = FlatSite();
            var city = Cross(x, z);
            Assert.True(Build(city, x, z, false));
            var walk = new List<int>();
            Assert.True(city.TryRemoveOverpass(x, z, upper: false));
            Assert.False(city.Roads.TryFindPath(x, z - 2, x, z + 2, walk));
            Assert.True(city.Roads.TryFindPath(x - 5, z, x + 5, z, walk));
            Assert.True(city.TryUndoBuild());
            CheckRoutes(city, x, z, false);

            Assert.True(city.TrySetRoadMarking(x, z, RoadEditRules.Solid));
            Assert.True(city.TryRemoveOverpass(x - 2, z, upper: true));
            Assert.Equal(RoadEditRules.Solid, city.RoadMarkingAt(x, z));
            Assert.True(city.Roads.TryFindPath(x, z - 2, x, z + 2, walk));
            Assert.False(city.Roads.TryFindPath(x - 5, z, x + 5, z, walk));
            Assert.True(city.TryUndoBuild());
            CheckRoutes(city, x, z, false);
            Assert.True(city.TryUndoBuild()); // Lower-road marking.
            Assert.True(city.TryUndoBuild()); // Overpass placement.
            Assert.Equal(RoadConnections.None, city.GetCell(x, z).OverpassAxis);
            Assert.True(city.Roads.TryFindPath(x - 5, z, x, z + 2, walk));
        }

        [Fact]
        public void AnObstructedRampRejectsTheWholeBuildAndLegacySavesStillLoad()
        {
            var (x, z) = FlatSite();
            var city = Cross(x, z);
            var snapshot = city.CreateSnapshot();
            snapshot.schemaVersion = 39;
            Assert.True(CitySimulation.TryRestore(snapshot, out city, deferTraffic: true));
            Assert.True(city.TrySetCell(x - 3, z + 1, CellType.Road));
            int balance = city.Money;
            Assert.Equal(OverpassQuote.Obstructed, Quote(city, x, z, false, out _));
            Assert.False(Build(city, x, z, false));
            Assert.Equal(balance, city.Money);
            Assert.Equal(RoadConnections.None, city.GetCell(x, z).OverpassAxis);
        }

        private static CitySimulation Cross(int x, int z, bool northbound = false)
        {
            var cells = new Dictionary<(int, int), CityCell>();
            for (int offset = -5; offset <= 5; offset++)
                cells[northbound ? (x, z + offset) : (x + offset, z)] = Road;
            for (int offset = -2; offset <= 2; offset++)
                cells[northbound ? (x + offset, z) : (x, z + offset)] = Road;
            return City(cells, deferTraffic: true);
        }

        private static (int X, int Z) FlatSite()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = FindLand(196, 13, 13);
            return (x + 6, z + 6);
        }

        private static OverpassQuote Quote(CitySimulation city, int x, int z, bool northbound, out int cost) =>
            northbound ? city.QuoteOverpass(x, z - 5, x, z + 5, out cost) :
                city.QuoteOverpass(x - 5, z, x + 5, z, out cost);

        private static bool Build(CitySimulation city, int x, int z, bool northbound) =>
            northbound ? city.TryBuildOverpass(x, z + 5, x, z - 5) : city.TryBuildOverpass(x - 5, z, x + 5, z);

        private static void CheckRoutes(CitySimulation city, int x, int z, bool northbound)
        {
            var route = new List<int>();
            int upperX = northbound ? 0 : 1, upperZ = 1 - upperX;
            Assert.True(city.Roads.TryFindPath(x - 5 * upperX, z - 5 * upperZ, x + 5 * upperX, z + 5 * upperZ, route));
            Assert.Equal(Enumerable.Repeat(northbound ? 3 : 1, 10), route);
            Assert.True(city.Roads.TryFindPath(x - 2 * upperZ, z - 2 * upperX, x + 2 * upperZ, z + 2 * upperX, route));
            Assert.Equal(Enumerable.Repeat(northbound ? 1 : 3, 4), route);
            Assert.False(city.Roads.TryFindPath(x - 5 * upperX, z - 5 * upperZ, x + 2 * upperZ, z + 2 * upperX, route));
            Assert.False(city.Roads.TryFindPath(x - 2 * upperZ, z - 2 * upperX, x + 5 * upperX, z + 5 * upperZ, route));
        }
    }
}
