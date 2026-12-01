using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class CurveSliderTests
    {
        [Theory]
        [InlineData(-8)]
        [InlineData(0)]
        [InlineData(8)]
        public void SliderMatchesTheEquivalentThreeTapCurve(int bend)
        {
            var slider = RoadSegment.FromBend(160, 170, 180, 170, RoadType.Street, bend);
            var threeTaps = new RoadSegment(160.5f, 170.5f, 170.5f, 170.5f - bend, 180.5f, 170.5f, RoadType.Street);
            Assert.Equal((threeTaps.ax, threeTaps.az, threeTaps.bx, threeTaps.bz), (slider.ax, slider.az, slider.bx, slider.bz));
            Assert.Equal(CitySimulation.RasterizeSegment(threeTaps), CitySimulation.RasterizeSegment(slider));
        }

        [Fact]
        public void MidpointIsStraightAndShortTurnsAreRejected()
        {
            var straight = RoadSegment.FromBend(160, 170, 179, 182, RoadType.Street, 0f);
            for (int i = 0; i <= 8; i++)
            {
                float t = i / 8f;
                Assert.Equal((160.5f + 19f * t, 170.5f + 12f * t), straight.At(t));
            }

            var curve = RoadSegment.FromBend(160, 170, 163, 170, RoadType.Street, 8f);
            Assert.False(curve.SliderRadiusFits());
            Assert.True(curve.SliderRadiusFitsAt(0f));
            Assert.True(curve.SliderRadiusFitsAt(1f));
        }

        [Fact]
        public void LegacyThreeTapAvenueRestoresWithItsOriginalWidth()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = NetworkTests.FindLand(196, 22, 8);
            var city = new CitySimulation();
            var legacy = new RoadSegment(x + 1.5f, z + 1.5f, x + 9.5f, z + 7.5f,
                x + 19.5f, z + 3.5f, RoadType.Avenue);
            Assert.True(city.TryBuildSegment(legacy, out _));
            var snapshot = city.CreateSnapshot();
            snapshot.schemaVersion = CitySimulation.WideAvenueCurveSchemaVersion - 1;
            UnityJsonSaveTests.LikeJsonUtility(snapshot);

            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            var curve = Assert.Single(restored.RoadSegments).Value;
            Assert.False(curve.wideAvenue);
            Assert.Equal(legacy.At(.5f), curve.At(.5f));
            Assert.Equal(CitySimulation.RasterizeSegment(legacy), CitySimulation.SegmentFootprint(curve));
        }

        [Fact]
        public void StraightAvenueUsesTwoRowsAndCurvedAvenueUsesItsFullWidthAfterRestoring()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = NetworkTests.FindLand(196, 24, 12);
            var straight = RoadSegment.FromBend(x + 2, z + 3, x + 20, z + 3, RoadType.Avenue, 0f);
            var straightFootprint = CitySimulation.SegmentFootprint(straight);
            Assert.Equal(38, straightFootprint.Count);
            Assert.All(straightFootprint, cell => Assert.InRange(cell.Z, z + 3, z + 4));

            var curve = RoadSegment.FromBend(x + 2, z + 3, x + 20, z + 3, RoadType.Avenue, -8f);
            var footprint = CitySimulation.SegmentFootprint(curve);
            Assert.Contains(footprint, tile => tile.Z >= z + 8);
            Assert.DoesNotContain(footprint, tile => tile == (x + 11, z + 3));

            var city = new CitySimulation();
            int money = city.Money;
            Assert.True(city.TryBuildSliderRoad(curve));
            Assert.All(footprint, tile => Assert.NotEqual(0, city.SegmentAt(tile.X, tile.Z)));
            var route = new List<int>();
            Assert.True(city.Roads.TryFindPath(x + 2, z + 3, x + 20, z + 3, route));
            Assert.True(city.Roads.TryFindPath(x + 20, z + 3, x + 2, z + 3, route));

            var snapshot = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(snapshot);
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            Assert.True(Assert.Single(restored.RoadSegments).Value.wideAvenue);
            Assert.All(footprint, tile => Assert.NotEqual(0, restored.SegmentAt(tile.X, tile.Z)));

            var side = footprint.Except(CitySimulation.RasterizeSegment(curve)).First();
            Assert.True(city.TrySetCell(side.X, side.Z, CellType.Empty));
            Assert.Empty(city.RoadSegments);
            Assert.True(city.TryUndoBuild());
            Assert.Single(city.RoadSegments);
            Assert.True(city.TryUndoBuild());
            Assert.Empty(city.RoadSegments);
            Assert.Equal(money, city.Money);
            Assert.All(footprint, tile => Assert.Equal(CellType.Empty, city.GetCell(tile.X, tile.Z).Type));
        }

        [Fact]
        public void UndoOfAnUpgradeRestoresRoadsAndDropsTheNewCurve()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = NetworkTests.FindLand(196, 17, 8);
            var curve = RoadSegment.FromBend(x + 1, z + 2, x + 15, z + 2, RoadType.Boulevard, -6f);
            var cells = CitySimulation.RasterizeSegment(curve);
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(cells, RoadType.Street));
            int money = city.Money;

            Assert.True(city.TryBuildSliderRoad(curve));
            Assert.Single(city.RoadSegments);
            Assert.True(city.TryUndoBuild());
            Assert.Empty(city.RoadSegments);
            Assert.Equal(money, city.Money);
            Assert.All(cells, tile => Assert.Equal(RoadType.Street, city.GetCell(tile.X, tile.Z).RoadType));
        }

        [Fact]
        public void HighwayPreviewIdentifiesTheBlockedTileAndLeavesTheRestUnchanged()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = NetworkTests.FindLand(196, 26, 14);
            var curve = RoadSegment.FromBend(x + 3, z + 3, x + 22, z + 3, RoadType.Highway, -7f);
            var city = new CitySimulation { Sandbox = true };
            var blocked = new HashSet<int>();
            Assert.True(city.QuoteHighway(curve, out var original, out _, blocked, out _));
            var tile = original.Tiles.Keys.First();
            Assert.True(city.TrySetCell(tile / CitySimulation.GridSize, tile % CitySimulation.GridSize, CellType.Residential));

            Assert.False(city.QuoteHighway(curve, out var preview, out _, blocked, out LotIssue issue));
            Assert.Equal(LotIssue.Occupied, issue);
            Assert.Equal(tile, Assert.Single(blocked));
            Assert.Equal(original.Tiles.Keys, preview.Tiles.Keys);
            int money = city.Money;
            Assert.False(city.TryBuildSliderRoad(curve));
            Assert.Equal(money, city.Money);
            Assert.Empty(city.Highways);
        }
    }
}
