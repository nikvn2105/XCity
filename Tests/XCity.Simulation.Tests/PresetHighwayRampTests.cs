using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class PresetHighwayRampTests
    {
        [Theory]
        [InlineData(0, false)]
        [InlineData(0, true)]
        [InlineData(1, false)]
        [InlineData(2, false)]
        [InlineData(3, false)]
        [InlineData(3, true)]
        public void RampJoinsParallelLanesAndHasAContinuousBoundedGrade(int level, bool entrance)
        {
            var city = MakeFixture(level, out int x, out int z);
            Assert.Equal(RampQuote.Ready, city.QuotePresetRamp(x, z, level > 0, entrance, out var shape, out int cost));
            Assert.True(cost > 0);
            Assert.True(city.TryBuildPresetRamp(x, z, level > 0, entrance));
            shape = Assert.Single(city.HighwayRamps).Value;
            Assert.Equal(1, shape.Heading);
            Assert.Equal(entrance, shape.Saved.entrance);

            float high = shape.Height(0f), low = shape.Height(shape.Length);
            Assert.Equal(level * ElevatedHighway.LevelRise, high - low, 2);
            Assert.Equal(high, shape.Height(shape.FlatStart), 4);
            Assert.Equal(low, shape.Height(shape.FlatEnd), 4);
            var begin = shape.SampleOutward(0f, out var atHighway, out _, out float startGrade);
            var end = shape.SampleOutward(shape.Length, out var atRoad, out _, out float endGrade);
            Assert.True(RoadPoint.Dot(atHighway, atRoad) > .999f);
            Assert.Equal(0f, startGrade);
            Assert.Equal(0f, endGrade);
            Assert.True(end.Z < begin.Z);
            for (float m = 0f; m <= shape.Length; m += .25f)
            {
                shape.SampleOutward(m, out _, out _, out float grade);
                Assert.InRange(grade, -HighwayRamp.MaximumGrade - .001f, .001f);
            }

            var geometry = level > 0 ? city.ElevatedHighways[shape.Parent].Geometry : city.Highways[shape.Parent];
            var route = new List<HighwayLeg>();
            var endpoint = geometry.Offset(entrance ? 1f : 0f, 0f, out _);
            Assert.True(city.TryFindPresetRampRoute(shape, endpoint, route));
            Assert.Equal(2, route.Count);
            Assert.Same(shape, route[entrance ? 0 : 1].Preset);
            var from = route[0].Sample(route[0].Length, true, out float y, out var first, out float grade1);
            var to = route[1].Sample(0f, true, out float y2, out var second, out float grade2);
            Assert.InRange((from - to).Length, 0f, .003f);
            Assert.InRange(Math.Abs(y - y2), 0f, .002f);
            Assert.Equal(grade1, grade2, 3);
            Assert.True(RoadPoint.Dot(first, second) > .999f);

            if (level >= 2) Assert.NotEmpty(shape.Piers);
            foreach (int key in shape.Piers.Keys)
                Assert.Equal(CellType.Empty, city.GetCell(key / CitySimulation.GridSize, key % CitySimulation.GridSize).Type);
        }

        [Fact]
        public void WrongWayCollectorIsRejected()
        {
            var city = MakeFixture(0, out int x, out int z, roadType: RoadType.OneWay, reverse: true);
            Assert.Equal(RampQuote.Direction, city.QuotePresetRamp(x, z, false, false, out _, out _));
            Assert.Empty(city.HighwayRamps);
        }

        [Fact]
        public void HighRampNeedsAFlatTakeoffAndRoomToReachGrade()
        {
            var city = MakeFixture(3, out int x, out int z, collectorLength: 61);
            Assert.Equal(RampQuote.Level, city.QuotePresetRamp(x - 30, z, true, false, out _, out _));
            Assert.Equal(RampQuote.Length, city.QuotePresetRamp(x, z, true, false, out _, out _));
        }

        [Fact]
        public void SaveReloadAndDemolitionPreserveRoadsAndPiers()
        {
            var city = MakeFixture(2, out int x, out int z);
            Assert.True(city.TryBuildPresetRamp(x, z, true, false));
            var prior = Assert.Single(city.HighwayRamps).Value;
            var save = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(save);
            Assert.True(CitySimulation.TryRestore(save, out var restored));
            var ramp = Assert.Single(restored.HighwayRamps).Value;
            Assert.Equal(prior.Piers.OrderBy(pair => pair.Key), ramp.Piers.OrderBy(pair => pair.Key));
            Assert.False(restored.RemoveElevatedHighway(ramp.Parent));
            Assert.True(restored.TryRemovePresetRamp(x, z));
            Assert.Empty(restored.HighwayRamps);
            Assert.Single(restored.ElevatedHighways);
            Assert.Equal(CellType.Road, restored.GetCell(ramp.Saved.road / CitySimulation.GridSize,
                ramp.Saved.road % CitySimulation.GridSize).Type);
            Assert.True(restored.TryUndoBuild());
            Assert.Single(restored.HighwayRamps);
        }

        [Fact]
        public void ElevatedBranchCanCrossRailWithoutPlacingAPierOnIt()
        {
            var city = MakeFixture(3, out int x, out int z);
            Assert.Equal(RampQuote.Ready, city.QuotePresetRamp(x, z, true, false, out var plan, out _));
            int overRail = plan.Piers.Keys.First(key => plan.Height(plan.Piers[key]) > ElevatedHighway.RailClearance + .7f);
            int rx = overRail / CitySimulation.GridSize, rz = overRail % CitySimulation.GridSize;
            Assert.True(city.TryBuildRail(new[] { (rx, rz), (rx + 1, rz) }));
            Assert.True(city.TryBuildPresetRamp(x, z, true, false));
            var installed = Assert.Single(city.HighwayRamps).Value;
            Assert.Contains(overRail, installed.Tiles.Keys);
            Assert.DoesNotContain(overRail, installed.Piers.Keys);
            Assert.Equal(CellType.Rail, city.GetCell(rx, rz).Type);
        }

        private static CitySimulation MakeFixture(int level, out int x, out int z,
            RoadType roadType = RoadType.Street, bool reverse = false, int collectorLength = 110)
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (left, bottom) = NetworkTests.FindLand(183, 112, 12);
            var city = new CitySimulation { Sandbox = true };
            int center = bottom + 9;
            x = left + 45;
            z = center - 1;
            if (level > 0)
            {
                var segment = new RoadSegment(left + .5f, center + .5f,
                    left + 44.5f, center + .5f, left + 88.5f, center + .5f, RoadType.Highway);
                Assert.True(city.TryBuildElevatedHighway(segment, (byte)level, out _));
            }
            else Assert.True(city.TryBuildRoad(Enumerable.Range(left, 89).Select(i => (i, center)), RoadType.Highway));
            var collector = Enumerable.Range(left, collectorLength).Select(i => (i, bottom + 2));
            Assert.True(city.TryBuildRoad(reverse ? collector.Reverse() : collector, roadType));
            return city;
        }
    }
}
