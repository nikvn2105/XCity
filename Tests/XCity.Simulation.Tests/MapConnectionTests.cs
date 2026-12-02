using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class MapConnectionTests
    {
        [Theory]
        [InlineData(MapStyle.Classic, 0)]
        [InlineData(MapStyle.Continent, 9)]
        [InlineData(MapStyle.Continent, 21)]
        [InlineData(MapStyle.Islands, 17)]
        public void StarterRouteJoinsOppositeGatesAndAvoidsGroundRoadOnWater(MapStyle style, int seed)
        {
            WorldTerrain.Use(new MapSpec(style, seed));
            var city = new CitySimulation();
            int cash = city.Money;
            Assert.True(city.TryGenerateStarterHighway(), $"{style} {seed}");
            Assert.Equal(cash, city.Money);
            city.Tick();
            Assert.Equal(0, city.LastBudget.Roads);
            var gates = city.MapGates.Values.ToArray();
            Assert.Equal(2, gates.Length);
            var a = gates[0].Position;
            var b = gates[1].Position;
            Assert.True((int)a.X == 0 && (int)b.X == CitySimulation.GridSize - 1 ||
                (int)a.Z == 0 && (int)b.Z == CitySimulation.GridSize - 1);

            var route = new List<HighwayLeg>();
            Assert.True(city.TryFindHighwayRoute(a, b, route));
            Assert.Contains(route, leg => leg.Deck != null);
            Assert.Contains(route, leg => leg.Geometry.Segment.ax != leg.Geometry.Segment.bx &&
                leg.Geometry.Segment.az != leg.Geometry.Segment.bz);
            Assert.True(city.TryFindHighwayRoute(b, a, route));
            foreach (var geometry in city.Highways.Values)
            foreach (int tile in geometry.Tiles.Keys)
                Assert.True(WorldTerrain.IsLand(tile / CitySimulation.GridSize, tile % CitySimulation.GridSize));
            if (style == MapStyle.Continent && seed == 9)
                Assert.Contains(city.ElevatedHighways.Values, deck => deck.Geometry.Tiles.Keys.Any(tile =>
                    WorldTerrain.WaterKind(tile / CitySimulation.GridSize, tile % CitySimulation.GridSize) == WaterKind.River));

            foreach (var gate in gates)
            {
                if (gate.Elevated) Assert.False(city.RemoveElevatedHighway(gate.Segment));
                else Assert.False(city.TrySetCell((int)gate.Position.X, (int)gate.Position.Z, CellType.Empty));
            }

            var save = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(save);
            Assert.True(CitySimulation.TryRestore(save, out var restored));
            Assert.True(restored.TryFindHighwayRoute(a, b, route));

            var interior = route[route.Count / 2];
            if (interior.Deck == null)
            {
                var diamond = restored.DiamondInterchanges.Values.FirstOrDefault(node => node.Highway == interior.Id);
                if (diamond != null)
                {
                    Assert.True(restored.TrySetCell(diamond.Saved.x, diamond.Saved.z, CellType.Empty));
                    Assert.Null(restored.DiamondAt(diamond.Saved.x, diamond.Saved.z));
                    Assert.True(restored.TryFindHighwayRoute(a, b, route));
                }
            }
            Assert.True(interior.Deck != null ? restored.RemoveElevatedHighway(interior.Id) :
                restored.TrySetCell(interior.Geometry.Tiles.Keys.First() / CitySimulation.GridSize,
                    interior.Geometry.Tiles.Keys.First() % CitySimulation.GridSize, CellType.Empty));
            Assert.False(restored.TryFindHighwayRoute(a, b, route));
            Assert.Equal(2, restored.MapGates.Count);
        }

        [Fact]
        public void SameSeedReproducesEveryHighwayPieceAndGate()
        {
            WorldTerrain.Use(new MapSpec(MapStyle.Continent, 7));
            var one = new CitySimulation();
            var two = new CitySimulation();
            Assert.True(one.TryGenerateStarterHighway());
            Assert.True(two.TryGenerateStarterHighway());
            Assert.Equal(one.CreateSnapshot().highways ?? System.Array.Empty<RoadSegment>(),
                two.CreateSnapshot().highways ?? System.Array.Empty<RoadSegment>());
            Assert.Equal(one.MapGates.Keys, two.MapGates.Keys);
            Assert.Equal(one.ElevatedHighways.Values.Select(d => (d.Geometry.Segment, d.Datum, d.EndFlags)),
                two.ElevatedHighways.Values.Select(d => (d.Geometry.Segment, d.Datum, d.EndFlags)));
        }

        [Fact]
        public void AnExistingCityCanBuildACoastalGateAndSaveIt()
        {
            WorldTerrain.Use(new MapSpec(MapStyle.Continent, 7));
            var oldSave = new CitySimulation { Sandbox = true }.CreateSnapshot();
            oldSave.schemaVersion--;
            Assert.True(CitySimulation.TryRestore(oldSave, out var city));
            var (startX, startZ) = WorldTerrain.Start;
            int id = 0;
            var quotes = new List<HighwayDeckQuote>();
            for (int z = startZ - 12; id == 0 && z <= startZ + 12; z++)
            {
                var line = new RoadSegment
                {
                    ax = .5f, az = z + .5f, bx = startX + .5f, bz = z + .5f,
                    cx = (startX + 1f) * .5f, cz = z + .5f, type = RoadType.Highway
                };
                quotes.Add(city.QuoteElevatedHighway(line, 1, out _, out _, out _));
                city.TryBuildElevatedHighway(line, 1, out id);
            }

            Assert.True(id != 0, $"{startX},{startZ} {city.Sandbox} {string.Join(",", quotes)}");
            var gate = Assert.Single(city.MapGates).Value;
            Assert.Equal(id, gate.Segment);
            Assert.True(gate.Elevated);
            Assert.False(city.RemoveElevatedHighway(id));
            var save = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(save);
            Assert.True(CitySimulation.TryRestore(save, out var restored));
            Assert.Equal(gate.Position.X, Assert.Single(restored.MapGates).Value.Position.X);
        }

        [Fact]
        public void LegacySaveDoesNotGenerateHighwaysOrGates()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var save = new CitySimulation().CreateSnapshot();
            save.schemaVersion--;
            UnityJsonSaveTests.LikeJsonUtility(save);
            Assert.True(CitySimulation.TryRestore(save, out var restored));
            Assert.Empty(restored.Highways);
            Assert.Empty(restored.ElevatedHighways);
            Assert.Empty(restored.MapGates);
        }

        [Fact]
        public void StarterHighwayIncludesFreeDiamondInterchangeReadyToConnect()
        {
            WorldTerrain.Use(new MapSpec(MapStyle.Continent, 9));
            var city = new CitySimulation();
            int cash = city.Money;
            Assert.True(city.TryGenerateStarterHighway());
            Assert.Equal(cash, city.Money);
            var diamond = Assert.Single(city.DiamondInterchanges).Value;
            city.Tick();
            Assert.Equal(0, city.LastBudget.Roads);

            // Player can immediately connect a street to either bank of the starter diamond for outside access.
            var route = new OutsideRoute();
            for (int side = 0; side < 2; side++)
            {
                int bank = diamond.Ramps[side * 2].Bank;
                Assert.True(city.TryFindOutsideRoute(bank, export: false, route));
                Assert.True(city.TryFindOutsideRoute(bank, export: true, route));
            }

            var save = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(save);
            Assert.True(CitySimulation.TryRestore(save, out var restored));
            Assert.Single(restored.DiamondInterchanges);
            restored.Tick();
            Assert.Equal(0, restored.LastBudget.Roads);
        }
    }
}
