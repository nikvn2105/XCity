using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class ZoneLotTests : IDisposable
    {
        public ZoneLotTests() => WorldTerrain.Use(MapSpec.Classic);
        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Theory]
        [InlineData(CellType.Commercial, Density.Medium, 3, 79)]
        [InlineData(CellType.Industrial, Density.Low, 3, 118)]
        [InlineData(CellType.Industrial, Density.High, 4, 211)]
        public void MatureBlockMergesAtLargestAllowedSize(CellType type, Density density, int size, int capacity)
        {
            var (cells, x, z) = Block(type, density, size);
            CitySimulation city = NetworkTests.City(cells);
            var dirty = new HashSet<(int, int)>();
            city.CellChanged += (cx, cz) => dirty.Add((cx, cz));

            TickUntilLot(city, x, z);
            int anchor = city.BuildingAnchorIndex(x, z);
            CityCell result = city.GetCell(anchor / CitySimulation.GridSize, anchor % CitySimulation.GridSize);
            Assert.Equal(size, result.LotWidth);
            Assert.Equal(size, result.LotDepth);
            Assert.Equal(0, result.LotTurns);
            Assert.Equal(size * size, dirty.Count);
            Assert.Equal(capacity, ServiceCatalog.Jobs(result));
            Assert.Single(city.CreateSnapshot().cells, CitySimulation.IsZoneLot);
            if (type == CellType.Industrial)
            {
                int choice = BuildingStyleCatalog.ZoneLotChoice(type, size, result.Style);
                Assert.InRange(choice, 1, BuildingStyleCatalog.ZoneLotStyleCount(type, size));
                Assert.Equal(result.Style, BuildingStyleCatalog.NormalizeStyle(result, result.Style));
            }
        }

        [Theory]
        [InlineData(2, Density.Low, 5)]
        [InlineData(3, Density.Medium, 5)]
        [InlineData(4, Density.High, 3)]
        public void IndustrialLotModelsAreSizeSpecificAndSurviveSave(int size, Density density, int addedStyles)
        {
            const CellType type = CellType.Industrial;
            int legacy = BuildingStyleCatalog.LegacyZoneLotStyleCount;
            Assert.Equal(legacy + addedStyles, BuildingStyleCatalog.ZoneLotStyleCount(type, size));
            var (left, bottom) = NetworkTests.FindLand(170, addedStyles * (size + 1) + 3, size + 4);
            int z = bottom + size;
            int CellX(int choice) => left + 1 + choice * (size + 1);
            var city = new CitySimulation { Sandbox = true };
            Assert.True(city.TryBuildRoad(Enumerable.Range(left + 1, addedStyles * (size + 1))
                .Select(x => (x, z + 1)), RoadType.Street));

            for (int i = 0; i < addedStyles; i++)
            {
                int x = CellX(i);
                byte style = BuildingStyleCatalog.ZoneLotStyleId(type, size, legacy + i + 1);
                var footprint = new BuildingFootprint(size, size);
                int otherSize = size == 2 ? 3 : 2;
                byte incompatible = BuildingStyleCatalog.ZoneLotStyleId(type, otherSize, legacy + 1);
                Assert.False(city.TryBuildLot(x, z, type, BuildingModel.Default, footprint, incompatible, density));
                Assert.True(city.TryBuildLot(x, z, type, BuildingModel.Default, footprint, style, density));
            }

            var snapshot = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(),
                new JsonSerializerOptions { IncludeFields = true }), new JsonSerializerOptions { IncludeFields = true });
            Assert.True(CitySimulation.TryRestore(snapshot, out CitySimulation restored));
            for (int i = 0; i < addedStyles; i++)
            {
                CityCell lot = restored.GetCell(CellX(i), z);
                Assert.Equal(size, lot.LotWidth);
                Assert.Equal(legacy + i + 1, BuildingStyleCatalog.ZoneLotChoice(type, size, lot.Style));
                Assert.Contains(UiText.IndustrialLotNames(size)[i], UiText.ZoneLotTitle(lot));
            }

            Assert.True(restored.TrySetCell(CellX(0), z, CellType.Empty));
            CityCell cleared = restored.GetCell(CellX(0), z);
            Assert.Equal(type, cleared.Type);
            Assert.False(cleared.HasBuildingLot);
            Assert.Equal(0, cleared.Style);
            Assert.True(CitySimulation.TryRestore(restored.CreateSnapshot(), out _));
            Assert.True(restored.TryUndoBuild());
            Assert.Equal(BuildingStyleCatalog.ZoneLotStyleId(type, size, legacy + 1), restored.GetCell(CellX(0), z).Style);
        }

        [Theory]
        [InlineData("vacant")]
        [InlineData("road")]
        [InlineData("different style")]
        [InlineData("named model")]
        [InlineData("no frontage")]
        public void RejectsIneligibleBlocks(string obstacle)
        {
            var (cells, x, z) = Block(CellType.Commercial, Density.Low, 2);
            if (obstacle == "no frontage")
            {
                for (int dx = 0; dx < 2; dx++)
                {
                    cells.Remove((x + dx, z - 1));
                    cells.Remove((x + dx, z + 2));
                }
            }

            CityCell cell = cells[(x + 1, z + 1)];
            switch (obstacle)
            {
                case "vacant": cell.Level = 0; cell.Height = 0f; break;
                case "road": cell = NetworkTests.Road; break;
                case "different style": break;
                case "named model": cell.Model = BuildingModel.Market; break;
            }
            cells[(x + 1, z + 1)] = cell;
            var snapshot = NetworkTests.City(cells).CreateSnapshot();
            if (obstacle == "different style")
                snapshot.buildingStyles = new[] { new SavedBuildingStyle
                {
                    index = CitySimulation.CellIndex(x + 1, z + 1), style = 1
                } };
            Assert.True(CitySimulation.TryRestore(snapshot, out CitySimulation city));

            for (int i = 0; i < 680; i++) city.Tick();
            Assert.DoesNotContain(city.CreateSnapshot().cells, CitySimulation.IsZoneLot);
        }

        [Fact]
        public void ManualPlacementAndDemolitionAreAtomicAndDoNotOverrideOtherLots()
        {
            var city = new CitySimulation();
            var (x, z) = WorldTerrain.Start;
            Assert.True(city.TrySetCell(x, z + 1, CellType.Road));
            var size = new BuildingFootprint(3, 3);
            Assert.Equal(LotIssue.OutsideMap, city.QuoteBuildingLot(-1, z, CellType.Residential, BuildingModel.Default,
                size, out _, out _, Density.Medium));
            Assert.True(city.TryBuildLot(x, z, CellType.Residential, BuildingModel.Default, size, 2, Density.Medium));
            Assert.Equal((0, 237), city.HousingAt(x, z));
            Assert.Equal(0, city.Population);
            Assert.Equal(2, city.GetCell(x, z).Style);
            Assert.False(city.TryBuildLot(x, z, CellType.Residential, BuildingModel.Default, size, 0, Density.Medium));

            BuildingLot lot = city.GetBuildingLot(x, z);
            Assert.True(city.TrySetCell(lot.MaxX, lot.MinZ, CellType.Empty));
            Assert.Equal(0, city.Population);
            for (int tx = lot.MinX; tx <= lot.MaxX; tx++)
            for (int tz = lot.MinZ; tz <= lot.MaxZ; tz++)
            {
                CityCell cell = city.GetCell(tx, tz);
                Assert.Equal(CellType.Residential, cell.Type);
                Assert.Equal(0, cell.Level);
                Assert.False(cell.HasBuildingLot);
            }

            Assert.True(city.TryUndoBuild());
            Assert.Equal((0, 237), city.HousingAt(x, z));
            Assert.Equal(0, city.Population);
            Assert.Equal(CellType.BuildingPart, city.GetCell(lot.MaxX, lot.MinZ).Type);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(0, city.Population);
            Assert.Equal(CellType.Empty, city.GetCell(lot.MaxX, lot.MinZ).Type);
        }

        [Fact]
        public void CannotMergeAcrossAnExistingBuildingPart()
        {
            var (cells, x, z) = Block(CellType.Industrial, Density.High, 4);
            for (int dx = 0; dx < 3; dx++)
            for (int dz = 0; dz < 3; dz++)
                cells.Remove((x + dx, z + dz));
            CityCell existing = CitySimulation.ZoneLotModel(CellType.Industrial, Density.High);
            existing.LotWidth = existing.LotDepth = 3;
            existing.LotTurns = 2;
            cells[(x + 2, z)] = existing;
            CitySimulation city = NetworkTests.City(cells);
            for (int i = 0; i < 680; i++) city.Tick();
            Assert.Equal(3, Assert.Single(city.CreateSnapshot().cells, CitySimulation.IsZoneLot).LotWidth);
        }

        [Fact]
        public void Save32KeepsMatureHomesOnTheirOriginalLots()
        {
            var (cells, x, z) = Block(CellType.Residential, Density.Low, 2);
            CitySnapshot old = NetworkTests.City(cells).CreateSnapshot();
            old.schemaVersion = 32;
            int[] indices = cells.Where(pair => pair.Value.Type == CellType.Residential)
                .Select(pair => CitySimulation.CellIndex(pair.Key.Item1, pair.Key.Item2)).OrderBy(i => i).ToArray();
            old.buildingStyles = indices.Select(index => new SavedBuildingStyle { index = index, style = 2 }).ToArray();
            Assert.True(CitySimulation.TryRestore(old, out CitySimulation a));
            Assert.True(CitySimulation.TryRestore(old, out CitySimulation b));
            Assert.Equal(48, a.Population);
            Assert.DoesNotContain(a.CreateSnapshot().cells, CitySimulation.IsZoneLot);

            for (int i = 0; i < 680; i++)
            {
                a.Tick();
                b.Tick();
            }
            Assert.Equal(a.TickCount, b.TickCount);
            Assert.Equal(a.Population, b.Population);
            var json = new JsonSerializerOptions { IncludeFields = true };
            string first = JsonSerializer.Serialize(a.CreateSnapshot(), json);
            Assert.Equal(first, JsonSerializer.Serialize(b.CreateSnapshot(), json));
            var saved = JsonSerializer.Deserialize<CitySnapshot>(first, json);
            Assert.Equal(CitySimulation.CurrentSchemaVersion, saved.schemaVersion);
            Assert.Equal(4, saved.cells.Count(cell => cell.Type == CellType.Residential));
            Assert.DoesNotContain(saved.cells, cell => cell.IsBuildingPart);
            Assert.Equal(4, saved.buildingStyles.Length);
            Assert.True(CitySimulation.TryRestore(saved, out CitySimulation loaded));
            Assert.Equal(a.Population, loaded.Population);
            int anchor = a.BuildingAnchorIndex(x, z);
            Assert.Equal(anchor, loaded.BuildingAnchorIndex(x, z));
            Assert.Equal(2, loaded.GetCell(anchor / CitySimulation.GridSize, anchor % CitySimulation.GridSize).Style);
        }

        [Fact]
        public void MergingDoesNotConsumeTheGrowthRandomStream()
        {
            var (cells, x, z) = Block(CellType.Commercial, Density.Low, 2);
            CitySnapshot saved = NetworkTests.City(cells).CreateSnapshot();
            Assert.True(CitySimulation.TryRestore(saved, out CitySimulation merged));
            saved.buildingStyles = new[] { new SavedBuildingStyle { index = CitySimulation.CellIndex(x, z), style = 1 } };
            Assert.True(CitySimulation.TryRestore(saved, out CitySimulation control));
            TickUntilLot(merged, x, z);
            while (control.TickCount < merged.TickCount) control.Tick();
            Assert.DoesNotContain(control.CreateSnapshot().cells, CitySimulation.IsZoneLot);
            Assert.Equal(control.CreateSnapshot().randomState, merged.CreateSnapshot().randomState);
        }

        [Fact]
        public void OneCoveredTileSuppliesTheWholeLotAndDistrictComesFromAnchor()
        {
            var (cells, x, z) = Block(CellType.Residential, Density.High, 4);
            // Only the south frontage has a plant. The north-facing anchor is outside the clinic radius.
            int clinicX = x - 10;
            for (int tx = clinicX; tx < x; tx++) cells[(tx, z - 1)] = NetworkTests.Road;
            cells[(x, z - 2)] = NetworkTests.Plant;
            cells[(clinicX, z)] = new CityCell
                { Type = CellType.CivicService, Model = BuildingModel.Clinic, Level = 1, Height = BuildingCatalog.Get(BuildingModel.Clinic).Height };
            for (int dx = 0; dx < 4; dx++)
            for (int dz = 0; dz < 4; dz++)
                cells.Remove((x + dx, z + dz));
            CityCell existing = CitySimulation.ZoneLotModel(CellType.Residential, Density.High);
            existing.LotWidth = existing.LotDepth = 4;
            cells[(x, z + 3)] = existing;
            CitySnapshot legacy = NetworkTests.City(cells).CreateSnapshot();
            legacy.schemaVersion = CitySimulation.UtilityModuleSchemaVersion;
            Assert.True(CitySimulation.TryRestore(legacy, out CitySimulation city));
            int anchor = city.BuildingAnchorIndex(x, z);
            int ax = anchor / CitySimulation.GridSize, az = anchor % CitySimulation.GridSize;
            Assert.Equal(z + 3, az);
            Assert.Equal(ZoneStatus.Developed, city.GetZoneStatus(ax, az));
            Assert.Equal(ServiceCoverage.Health, city.GetCoverage(ax, az) & ServiceCoverage.Health);
            Assert.Equal(city.GetCoverage(ax, az), city.GetCoverage(x, z));

            int first = city.CreateDistrict(), second = city.CreateDistrict();
            int part = CitySimulation.CellIndex(x, z);
            Assert.True(city.TryPaintDistrict(new[] { anchor }, first));
            Assert.True(city.TryPaintDistrict(new[] { part }, second));
            Assert.True(city.SetPolicy(first, CityPolicy.Recycling, true));
            Assert.Equal(first, city.LotDistrictAt(x, z));
            Assert.Equal(CityPolicy.Recycling, city.PolicyAt(x, z));
            Assert.Equal(633, city.Population);
        }

        private static (Dictionary<(int, int), CityCell> Cells, int X, int Z) Block(CellType type, Density density, int size)
        {
            var (left, bottom) = NetworkTests.FindLand(170, size + 16, size + 9);
            int x = left + 11, z = bottom + 2;
            var cells = new Dictionary<(int, int), CityCell>
            {
                [(x - 1, z - 1)] = NetworkTests.Plant
            };
            for (int dx = 0; dx < size; dx++)
            {
                cells[(x + dx, z - 1)] = NetworkTests.Road;
                cells[(x + dx, z + size)] = NetworkTests.Road;
                for (int dz = 0; dz < size; dz++)
                    cells[(x + dx, z + dz)] = CitySimulation.ZoneLotModel(type, density);
            }
            return (cells, x, z);
        }

        private static void TickUntilLot(CitySimulation city, int x, int z)
        {
            for (int i = 0; i < 680; i++)
            {
                city.Tick();
                int anchor = city.BuildingAnchorIndex(x, z);
                if (CitySimulation.IsZoneLot(city.GetCell(anchor / CitySimulation.GridSize, anchor % CitySimulation.GridSize))) return;
            }
            throw new InvalidOperationException("The mature zone never merged.");
        }
    }
}

namespace XCity.Tests
{
    public class ZoneLotHeightTests
    {
        [Xunit.Theory]
        [Xunit.InlineData(CellType.Residential, Density.Low)]
        [Xunit.InlineData(CellType.Residential, Density.High)]
        [Xunit.InlineData(CellType.Commercial, Density.Medium)]
        [Xunit.InlineData(CellType.Industrial, Density.High)]
        public void BiggerLots_AreTaller(CellType type, Density density)
        {
            Xunit.Assert.Equal(1f, CitySimulation.ZoneLotHeightScale(type, density, 1));
            float previous = 1f;
            for (int size = 2; size <= 4; size++)
            {
                float scale = CitySimulation.ZoneLotHeightScale(type, density, size);
                Xunit.Assert.True(scale > previous, $"{type} {density} {size}x{size}");
                previous = scale;
            }
        }
    }
}
