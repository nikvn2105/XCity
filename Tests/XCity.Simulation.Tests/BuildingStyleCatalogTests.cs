using System.Collections.Generic;
using Xunit;

namespace XCity.Tests
{
    public sealed class BuildingStyleCatalogTests
    {
        [Theory]
        [InlineData(CellType.Residential, 1, 3f, 6)]
        [InlineData(CellType.Residential, 2, 4.6f, 5)]
        [InlineData(CellType.Residential, 3, 6f, 5)]
        [InlineData(CellType.Commercial, 1, 4.6f, 5)]
        [InlineData(CellType.Commercial, 1, 5.6f, 5)]
        [InlineData(CellType.Commercial, 1, 7.2f, 5)]
        [InlineData(CellType.Industrial, 1, 2.8f, 10)]
        public void StyleChoicesAreRepeatableDistinctAcrossSharedEdgesAndReachAllNamedStyles(
            CellType type, int level, float height, int expected)
        {
            var cell = new CityCell { Type = type, Level = level, Height = height };
            Density density = BuildingStyleCatalog.DensityFor(cell);
            Assert.Equal(expected, BuildingStyleCatalog.Count(type, cell.Model, density));

            var selected = new HashSet<int>();
            var names = new HashSet<string>();
            for (int index = 0; index < expected; index++)
            {
                string name = BuildingStyleCatalog.Name(type, cell.Model, density, index);
                Assert.False(string.IsNullOrWhiteSpace(name));
                Assert.True(names.Add(name));
            }

            for (int x = -25; x <= 25; x++)
            for (int z = -25; z <= 25; z++)
            {
                int style = At(x, z);
                Assert.Equal(style, At(x, z));
                Assert.NotEqual(style, At(x + 1, z));
                Assert.NotEqual(style, At(x, z + 1));
                selected.Add(style);
            }
            Assert.Equal(expected, selected.Count);

            int At(int x, int z) => BuildingStyleCatalog.Pick(x, z, cell, cell, cell, cell, cell);
        }

        [Fact]
        public void MixedHeightCommercialLotsAndChunkBoundaryAlsoAvoidAdjacentRepetition()
        {
            var low = new CityCell { Type = CellType.Commercial, Level = 1, Height = 4.4f };
            var high = new CityCell { Type = CellType.Commercial, Level = 1, Height = 7.35f };
            for (int seam = 8; seam < 65; seam += 8)
            for (int z = 0; z < 25; z++)
            {
                int left = BuildingStyleCatalog.Pick(seam - 1, z, low, default, high, default, default);
                int right = BuildingStyleCatalog.Pick(seam, z, high, low, default, default, default);
                Assert.NotEqual(left, right);
            }
        }

        [Fact]
        public void ExplicitStyleOverridesHashWhileZeroKeepsTheExistingAutomaticVariant()
        {
            var cell = new CityCell { Type = CellType.Residential, Level = 1, Height = 3.4f };
            // Prior to the picker, the unchanged coordinate hash picks variant 3 at (2, 2).
            int automatic = BuildingStyleCatalog.Pick(2, 2, cell, default, default, default, default);
            Assert.Equal(3, automatic);
            cell.Style = 6;
            Assert.Equal(5, BuildingStyleCatalog.Pick(2, 2, cell, default, default, default, default));
            cell.Style = 0;
            Assert.Equal(automatic, BuildingStyleCatalog.Pick(2, 2, cell, default, default, default, default));
        }

        [Fact]
        public void CatalogueBuildingsAndUndevelopedLotsStayOffTheDefaultZoneRenderingPath()
        {
            var office = new CityCell { Type = CellType.Commercial, Level = 1, Model = BuildingModel.Office };
            var undeveloped = new CityCell { Type = CellType.Residential, Level = 0 };
            Assert.False(BuildingStyleCatalog.Applies(office));
            Assert.False(BuildingStyleCatalog.Applies(undeveloped));
            Assert.Equal(3, BuildingStyleCatalog.Count(office.Type, office.Model, Density.Medium));
            Assert.Equal(0, BuildingStyleCatalog.Count(CellType.School, BuildingModel.Preschool, Density.Low));
        }
    }
}
