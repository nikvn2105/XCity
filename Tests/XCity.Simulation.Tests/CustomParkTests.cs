using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class CustomParkTests
    {
        [Fact]
        public void LShapeKeepsItsHoleAndChoosesTheSameGateInEitherPaintOrder()
        {
            var (x, z) = FindPlot(6, 6);
            var city = City(new Dictionary<(int, int), CityCell>
            {
                [(x, z + 1)] = Road,
                [(x + 1, z)] = Road
            }, deferTraffic: true);
            int[] tiles = { Cell(x + 1, z + 1), Cell(x + 1, z + 2), Cell(x + 2, z + 2) };
            var quote = city.QuoteCustomPark(tiles, BuildingModel.SmallPark);
            var reversed = city.QuoteCustomPark(tiles.Reverse().ToArray(), BuildingModel.SmallPark);
            Assert.Equal(CustomParkIssue.None, quote.Issue);
            Assert.Equal(tiles[0], reversed.Gate);
            Assert.Equal(RoadConnections.West, reversed.GateSide);
            Assert.Equal(quote.Gate, reversed.Gate);
            Assert.Equal(quote.GateSide, reversed.GateSide);
            Assert.Equal(750, quote.Cost);
            Assert.Equal(15, quote.Upkeep);
            int money = city.Money;
            Assert.True(city.TryBuildCustomPark(tiles.Reverse().ToArray(), BuildingModel.SmallPark));
            Assert.Equal(money - quote.Cost, city.Money);
            var park = city.CustomParkAt(x + 2, z + 2);
            Assert.Equal(tiles, park.Tiles);
            Assert.Equal(CellType.Empty, city.GetCell(x + 2, z + 1).Type);
            Assert.Equal(new[] { RoadConnections.West | RoadConnections.North,
                RoadConnections.South | RoadConnections.East, RoadConnections.West }, park.Paths);
            Assert.Equal(-1, park.FeatureTile);
        }

        [Fact]
        public void SixteenTileStripHasAContinuousPathAndUsesOnlyTheGateForInfluenceAndFees()
        {
            var (x, z) = FindPlot(5, 19);
            var city = City(new Dictionary<(int, int), CityCell>
            {
                [(x, z + 1)] = Road,
                [(x + 2, z + 2)] = Apartment(1),
                [(x + 2, z + 15)] = Apartment(1)
            }, deferTraffic: true);
            int[] strip = Enumerable.Range(1, 16).Select(dz => Cell(x + 1, z + dz)).ToArray();
            int before = city.Money;
            Assert.True(city.TryBuildCustomPark(strip, BuildingModel.SmallPark));
            Assert.Equal(before - 4000, city.Money);
            var park = city.CustomParkAt(x + 1, z + 16);
            Assert.Equal(RoadConnections.West | RoadConnections.North, park.Paths[0]);
            Assert.All(park.Paths.Skip(1).Take(14), path => Assert.Equal(RoadConnections.South | RoadConnections.North, path));
            Assert.Equal(RoadConnections.South, park.Paths[15]);
            Assert.Equal(-1, park.FeatureTile);
            Assert.Equal(4, city.ParkBonusAt(x + 2, z + 2));
            Assert.Equal(0, city.ParkBonusAt(x + 2, z + 15));
            city.Tick();
            Assert.Equal(80, city.LastBudget.Other);
            Assert.Equal(1, city.OccupiedIndices.Count(tile => city.GetCell(tile / CitySimulation.GridSize,
                tile % CitySimulation.GridSize).Model == BuildingModel.SmallPark));
        }

        [Fact]
        public void InvalidSelectionsNeverBuildOrCharge()
        {
            var (x, z) = FindPlot(6, 21);
            var city = City(new Dictionary<(int, int), CityCell>
            {
                [(x, z + 1)] = Road,
                [(x + 2, z + 1)] = Apartment(1)
            }, deferTraffic: true);
            int before = city.Money;
            Check(Array.Empty<int>(), CustomParkIssue.Empty);
            Check(new[] { Cell(x + 1, z + 1), Cell(x + 2, z + 2) }, CustomParkIssue.Disconnected);
            Check(new[] { Cell(x + 1, z + 1), Cell(x + 2, z + 1) }, CustomParkIssue.Occupied);
            Check(new[] { Cell(x + 3, z + 1) }, CustomParkIssue.Road);
            Check(Enumerable.Range(1, 17).Select(dz => Cell(x + 1, z + dz)).ToArray(), CustomParkIssue.Size);
            Assert.Equal(before, city.Money);
            Assert.False(city.CanUndoBuild);

            void Check(int[] tiles, CustomParkIssue issue)
            {
                Assert.Equal(issue, city.QuoteCustomPark(tiles, BuildingModel.SmallPark).Issue);
                Assert.False(city.TryBuildCustomPark(tiles, BuildingModel.SmallPark));
            }
        }

        [Fact]
        public void BulldozingAnyPartChargesOnceAndUndoRestoresTheWholePlaza()
        {
            var (x, z) = FindPlot(6, 6);
            var city = WithPlazaAccess(x, z);
            int[] tiles = { Cell(x + 1, z + 1), Cell(x + 1, z + 2), Cell(x + 2, z + 2) };
            int before = city.Money;
            Assert.True(city.TryBuildCustomPark(tiles, BuildingModel.Plaza));
            Assert.Equal(before - 1800, city.Money);
            var old = city.CustomParkAt(x + 2, z + 2);
            Assert.True(city.TryApplyBuild(new[] { (x + 2, z + 2), (x + 1, z + 1), (x + 1, z + 2) }, CellType.Empty));
            Assert.Equal(before - 1830, city.Money);
            Assert.All(tiles, tile => Assert.Equal(CellType.Empty, city.GetCell(tile / CitySimulation.GridSize,
                tile % CitySimulation.GridSize).Type));
            Assert.Null(city.CustomParkAt(x + 1, z + 1));
            Assert.True(city.TryUndoBuild());
            var restored = city.CustomParkAt(x + 2, z + 2);
            Assert.Equal(old.Tiles, restored.Tiles);
            Assert.Equal(old.Paths, restored.Paths);
            Assert.Equal(old.Gate, restored.Gate);
            Assert.Equal(old.GateSide, restored.GateSide);
            Assert.Equal(BuildingModel.Plaza, restored.Model);
            Assert.Equal(36, restored.Upkeep);
            Assert.Equal(before - 1800, city.Money);
            Assert.True(city.TryUndoBuild());
            Assert.Null(city.CustomParkAt(x + 2, z + 2));
            Assert.Equal(before, city.Money);
        }

        [Fact]
        public void JsonRoundTripKeepsCustomAndLegacyParksEvenAfterTheGateRoadIsRemoved()
        {
            var (x, z) = FindPlot(7, 7);
            var city = WithPlazaAccess(x, z);
            Assert.True(city.TrySetCell(x + 5, z + 5, CellType.CivicService, BuildingModel.SmallPark));
            CitySnapshot legacy = city.CreateSnapshot();
            legacy.schemaVersion = 35;
            Assert.True(CitySimulation.TryRestore(legacy, out var fromOld, deferTraffic: true));
            Assert.Null(fromOld.CustomParkAt(x + 5, z + 5));
            Assert.Equal(BuildingModel.SmallPark, fromOld.GetCell(x + 5, z + 5).Model);

            int[] tiles = { Cell(x + 1, z + 1), Cell(x + 1, z + 2), Cell(x + 2, z + 2) };
            Assert.True(city.TryBuildCustomPark(tiles, BuildingModel.Plaza));
            Assert.True(city.TrySetCell(x, z + 1, CellType.Empty));
            var options = new JsonSerializerOptions { IncludeFields = true };
            string json = JsonSerializer.Serialize(city.CreateSnapshot(), options);
            var saved = JsonSerializer.Deserialize<CitySnapshot>(json, options);
            Assert.True(CitySimulation.TryRestore(saved, out var reloaded, deferTraffic: true));
            var park = Assert.IsType<CustomPark>(reloaded.CustomParkAt(x + 2, z + 2));
            Assert.Equal(tiles, park.Tiles);
            Assert.Equal(tiles[0], park.Gate);
            Assert.Equal(RoadConnections.West, park.GateSide);
            Assert.Equal(BuildingModel.Plaza, park.Model);
            Assert.Equal(CellType.Empty, reloaded.GetCell(x, z + 1).Type);
            Assert.Equal(BuildingModel.SmallPark, reloaded.GetCell(x + 5, z + 5).Model);
            Assert.Null(reloaded.CustomParkAt(x + 5, z + 5));

            saved.customParks[0].tiles = new[] { tiles[0], Cell(x + 4, z + 4) };
            Assert.False(CitySimulation.TryRestore(saved, out _, deferTraffic: true));
        }

        private static CitySimulation WithPlazaAccess(int x, int z)
        {
            var city = City(new Dictionary<(int, int), CityCell> { [(x, z + 1)] = Road }, deferTraffic: true);
            var snapshot = city.CreateSnapshot();
            snapshot.peakPopulation = 500;
            Assert.True(CitySimulation.TryRestore(snapshot, out var unlocked, deferTraffic: true));
            return unlocked;
        }

        private static (int X, int Z) FindPlot(int width, int depth)
        {
            WorldTerrain.Use(MapSpec.Classic);
            return FindLand(196, width, depth);
        }

        private static int Cell(int x, int z) => CitySimulation.CellIndex(x, z);
    }
}
