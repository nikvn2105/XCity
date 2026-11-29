using System.Collections.Generic;
using System.Linq;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    public sealed class DistrictTests
    {
        [Fact]
        public void SeparateStrokesAccumulateAndUndoOneStrokeAtATime()
        {
            var city = new CitySimulation();
            var (x, z) = FindLand(196, 3, 3);
            int id = city.CreateDistrict();
            int money = city.Money;
            long tick = city.TickCount;
            int a = CitySimulation.CellIndex(x, z), b = CitySimulation.CellIndex(x + 1, z);
            Assert.True(city.TryPaintDistrict(new[] { a }, id));
            Assert.True(city.TryPaintDistrict(new[] { a, b, b }, id));
            Assert.Equal(2, city.DistrictLandCount(id));
            Assert.Equal(id, city.DistrictAt(x, z));
            Assert.Equal(id, city.DistrictAt(x + 1, z));
            Assert.Equal(money, city.Money);
            Assert.Equal(tick, city.TickCount);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(id, city.DistrictAt(x, z));
            Assert.Equal(0, city.DistrictAt(x + 1, z));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(0, city.DistrictLandCount(id));
        }

        [Fact]
        public void PaintingAnotherDistrictTransfersTheTileAndEraserIsUndoable()
        {
            var city = new CitySimulation();
            var (x, z) = FindLand(196, 1, 1);
            int a = city.CreateDistrict(), b = city.CreateDistrict();
            int[] stroke = { CitySimulation.CellIndex(x, z) };
            Assert.True(city.TryPaintDistrict(stroke, a));
            Assert.True(city.TryPaintDistrict(stroke, b));
            Assert.Equal(b, city.DistrictAt(x, z));
            Assert.Equal(0, city.DistrictLandCount(a));
            Assert.Equal(1, city.DistrictLandCount(b));
            Assert.True(city.TryPaintDistrict(stroke, 0));
            Assert.Equal(0, city.DistrictAt(x, z));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(b, city.DistrictAt(x, z));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(a, city.DistrictAt(x, z));
        }

        [Fact]
        public void WaterBelongsToTheDistrictButDoesNotCountAsLand()
        {
            var city = new CitySimulation();
            int water = Enumerable.Range(0, CitySimulation.GridSize * CitySimulation.GridSize)
                .First(i => !WorldTerrain.IsLand(i / CitySimulation.GridSize, i % CitySimulation.GridSize));
            var (x, z) = FindLand(196, 1, 1);
            int id = city.CreateDistrict();
            Assert.True(city.TryPaintDistrict(new[] { water, CitySimulation.CellIndex(x, z) }, id));
            Assert.Equal(id, city.DistrictAt(water / CitySimulation.GridSize, water % CitySimulation.GridSize));
            Assert.Equal(1, city.DistrictLandCount(id));
            Assert.Equal(2, city.CreateSnapshot().districtTiles.Length);
        }

        [Fact]
        public void SixteenDistrictsHaveSeededUniqueNamesAndInitialColors()
        {
            var city = new CitySimulation();
            var other = new CitySimulation();
            var names = new HashSet<string>();
            var colors = new HashSet<int>();
            for (int i = 1; i <= CitySimulation.MaxDistricts; i++)
            {
                Assert.Equal(i, city.CreateDistrict());
                Assert.Equal(i, other.CreateDistrict());
                DistrictData district = city.GetDistrict(i);
                Assert.Equal(other.GetDistrict(i).name, district.name);
                Assert.True(names.Add(district.name));
                Assert.True(colors.Add(district.color));
            }
            Assert.Equal(0, city.CreateDistrict());
        }

        [Fact]
        public void DeletingClearsItsTilesAndUndoCannotResurrectADeletedDistrict()
        {
            var city = new CitySimulation();
            var (x, z) = FindLand(196, 2, 1);
            int a = city.CreateDistrict(), b = city.CreateDistrict();
            int first = CitySimulation.CellIndex(x, z), second = CitySimulation.CellIndex(x + 1, z);
            Assert.True(city.TryPaintDistrict(new[] { first, second }, a));
            Assert.True(city.TryPaintDistrict(new[] { first }, b));
            Assert.True(city.DeleteDistrict(a));
            Assert.Equal(0, city.GetDistrict(a).id);
            Assert.Equal(b, city.DistrictAt(x, z));
            Assert.Equal(0, city.DistrictAt(x + 1, z));
            Assert.Equal(a, city.CreateDistrict());
            Assert.True(city.TryUndoBuild());
            Assert.Equal(0, city.DistrictAt(x, z));
        }

        [Fact]
        public void RoundTripPreservesSparseMembershipAndSnapsCentroidToADistrictTile()
        {
            var city = new CitySimulation();
            var (x, z) = FindLand(196, 3, 1);
            int a = city.CreateDistrict(), b = city.CreateDistrict();
            int first = CitySimulation.CellIndex(x, z), last = CitySimulation.CellIndex(x + 2, z);
            Assert.True(city.RenameDistrict(a, "  Quận Ven Sông  "));
            Assert.True(city.SetDistrictColor(a, 14));
            Assert.True(city.TryPaintDistrict(new[] { last, first }, a));
            Assert.Equal(first, city.DistrictCenter(a));
            Assert.Equal(-1, city.DistrictCenter(b));

            var snapshot = city.CreateSnapshot();
            Assert.Equal(CitySimulation.CurrentSchemaVersion, snapshot.schemaVersion);
            Assert.Equal(new[] { first, last }, snapshot.districtTiles.Select(tile => tile.index));
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            Assert.Equal("Quận Ven Sông", restored.GetDistrict(a).name);
            Assert.Equal(14, restored.GetDistrict(a).color);
            Assert.Equal(b, restored.GetDistrict(b).id);
            Assert.Equal(a, restored.DistrictAt(x, z));
            Assert.Equal(0, restored.DistrictAt(x + 1, z));
            Assert.Equal(a, restored.DistrictAt(x + 2, z));
            Assert.Equal(2, restored.DistrictLandCount(a));
            Assert.Equal(first, restored.DistrictCenter(a));

            snapshot.schemaVersion = 22;
            Assert.True(CitySimulation.TryRestore(snapshot, out var old));
            Assert.Equal(0, old.DistrictAt(x, z));
            Assert.Equal(0, old.GetDistrict(a).id);
            Assert.Null(old.CreateSnapshot().districtTiles);
        }

        [Fact]
        public void DistrictsDoNotChangeEconomyTrafficCellsOrSimulationRandomness()
        {
            var (x, z) = FindLand(196, 5, 8);
            var cells = new Dictionary<(int, int), CityCell>();
            for (int i = 0; i < 8; i++) cells[(x + 2, z + i)] = Road;
            cells[(x + 1, z + 1)] = Apartment(2);
            cells[(x + 3, z + 2)] = Factory();
            cells[(x + 3, z + 3)] = Plant;
            cells[(x + 1, z + 6)] = new CityCell { Type = CellType.Commercial,
                Model = BuildingModel.Market, Level = 1, Height = 4f };
            var plain = City(cells);
            var zoned = City(cells);
            int id = zoned.CreateDistrict();
            Assert.True(zoned.TryPaintDistrict(cells.Keys.Select(p => CitySimulation.CellIndex(p.Item1, p.Item2)), id));
            for (int i = 0; i < 20; i++)
            {
                plain.Tick();
                zoned.Tick();
                Assert.Equal(plain.Money, zoned.Money);
                Assert.Equal(plain.Population, zoned.Population);
                Assert.Equal(plain.Jobs, zoned.Jobs);
                Assert.Equal(plain.GetTrafficLoad(x + 2, z + 4), zoned.GetTrafficLoad(x + 2, z + 4));
            }
            var before = plain.CreateSnapshot();
            var after = zoned.CreateSnapshot();
            Assert.Equal(before.randomState, after.randomState);
            Assert.Equal(before.cellIndices, after.cellIndices);
            Assert.Equal(before.cells, after.cells);
        }
    }
}
