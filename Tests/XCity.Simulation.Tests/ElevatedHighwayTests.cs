using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class ElevatedHighwayTests
    {
        [Fact]
        public void ThreeLevelsHaveSmoothRampsAndRejectShorterSpans()
        {
            var segment = Straight(150, 155, 204);
            Assert.True(HighwayGeometry.TryCreate(segment, out var shape));
            float prior = 0f;
            for (byte level = 1; level <= 3; level++)
            {
                var deck = new ElevatedHighway(shape, level, 2f, 2f);
                Assert.True(deck.FitsRamps);
                Assert.True(deck.RampUp > prior);
                Assert.Equal(deck.RampUp, deck.RampDown);
                Assert.Equal(2f + ElevatedHighway.LevelRise * level, deck.Height(.5f), 3);
                Assert.Equal(2f, deck.Height(0f), 4);
                Assert.Equal(2f, deck.Height(1f), 4);
                Assert.InRange(deck.HeightAtDistance(.02f) - deck.HeightAtDistance(0f), 0f, .001f);
                Assert.InRange(deck.HeightAtDistance(deck.RampUp) - deck.HeightAtDistance(deck.RampUp - .02f), 0f, .001f);
                for (int i = 1; i < (int)deck.Length; i++)
                    Assert.InRange(Math.Abs(deck.HeightAtDistance(i) - deck.HeightAtDistance(i - 1)), 0f, ElevatedHighway.MaximumGrade);
                prior = deck.RampUp;
            }

            Assert.True(HighwayGeometry.TryCreate(Straight(150, 155, 158), out shape));
            Assert.False(new ElevatedHighway(shape, 2, 2f, 2f).FitsRamps);
        }

        [Fact]
        public void RoadAndRailKeepTheirRoutesAboveAndBelowWithoutSharingANode()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = FindLand(196, 35, 12);
            int roadX = x + 10, railX = x + 18, lateRoad = x + 14, lateRail = x + 22;
            var city = new CitySimulation { Sandbox = true };
            Assert.True(city.TryBuildRoad(Column(roadX), RoadType.Street));
            Assert.True(city.TryBuildRail(Column(railX)));

            RoadSegment line = Straight(x + 2, z + 5, x + 30);
            Assert.True(city.TryBuildElevatedHighway(line, 1, out int id));
            ElevatedHighway deck = city.ElevatedHighways[id];
            foreach (int key in deck.Piers.Keys)
                Assert.Equal(CellType.Empty, city.GetCell(key / CitySimulation.GridSize, key % CitySimulation.GridSize).Type);
            Assert.True(city.TryBuildRoad(Column(lateRoad), RoadType.Street));
            Assert.True(city.TryBuildRail(Column(lateRail)));
            Assert.False(city.TrySetCell(x + 2, z + 5, CellType.Residential));

            var lower = new List<int>();
            Assert.True(city.Roads.TryFindPath(roadX, z + 3, roadX, z + 8, lower));
            Assert.Equal(5, lower.Count);
            Assert.Equal(RoadConnections.South | RoadConnections.North, city.GetCell(railX, z + 5).RailLinks);

            var route = new List<HighwayLeg>();
            var first = new RoadPoint(line.ax, line.az);
            var last = new RoadPoint(line.bx, line.bz);
            Assert.True(city.TryFindHighwayRoute(first, last, route));
            var raisedLeg = Assert.Single(route);
            Assert.Same(deck, raisedLeg.Deck);
            Assert.False(city.TryFindHighwayRoute(first, new RoadPoint(roadX + .5f, z + 5.5f), route));

            var snap = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(snap);
            Assert.True(CitySimulation.TryRestore(snap, out var restored));
            Assert.Single(restored.ElevatedHighways);
            Assert.True(restored.TryFindHighwayRoute(last, first, route));
            Assert.False(Assert.Single(route).Forward);
            Assert.True(city.RemoveElevatedHighway(id));
            Assert.Empty(city.ElevatedHighways);
            Assert.Equal(CellType.Rail, city.GetCell(railX, z + 5).Type);
            Assert.True(city.TryUndoBuild());
            Assert.Single(city.ElevatedHighways);

            (int, int)[] Column(int column) => Enumerable.Range(z + 3, 6).Select(i => (column, i)).ToArray();
        }

        [Fact]
        public void CurvedDeckJoinsTheGroundHighwayAtAGradeSmoothAbutment()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = FindLand(196, 31, 31);
            var city = new CitySimulation { Sandbox = true };
            var curve = new RoadSegment(x + 7.5f, z + 3.5f, x + 26.5f, z + 3.5f, x + 26.5f, z + 26.5f, RoadType.Highway);
            var ground = Straight(x + 2, z + 3, x + 7);
            Assert.True(city.TryBuildSegment(ground, out _));
            Assert.True(city.TryBuildElevatedHighway(curve, 1, out _));
            var legs = new List<HighwayLeg>();
            Assert.True(city.TryFindHighwayRoute(new RoadPoint(ground.ax, ground.az), new RoadPoint(curve.bx, curve.bz), legs));
            Assert.Collection(legs, leg => Assert.Null(leg.Deck), leg => Assert.NotNull(leg.Deck));
            foreach (bool outer in new[] { false, true })
            {
                RoadPoint a = legs[0].Sample(legs[0].Length, outer, out float ya, out var da, out _);
                RoadPoint b = legs[1].Sample(0f, outer, out float yb, out var db, out float grade);
                Assert.InRange((a - b).Length, 0f, .001f);
                Assert.Equal(ya, yb, 3);
                Assert.InRange(RoadPoint.Dot(da, db), .999f, 1.001f);
                Assert.InRange(grade, 0f, .001f);
            }
        }

        [Fact]
        public void WaterCrossingHasPiersInWaterAndNoGroundRoadOnWater()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var city = new CitySimulation { Sandbox = true };
            RoadSegment candidate = default;
            int id = 0;
            for (int z = 40; z < CitySimulation.GridSize - 4 && id == 0; z += 4)
            for (int x = 14; x < CitySimulation.GridSize - 16 && id == 0; x++)
            {
                if (WorldTerrain.IsLand(x, z) || !WorldTerrain.IsLand(x - 1, z)) continue;
                int end = x + 1;
                while (end < CitySimulation.GridSize - 13 && !WorldTerrain.IsLand(end, z)) end++;
                if (end - x is < 10 or > 56) continue;
                var segment = Straight(x - 11, z, end + 11);
                if (city.TryBuildElevatedHighway(segment, 2, out id)) candidate = segment;
            }

            Assert.NotEqual(0, id);
            Console.WriteLine($"water-highway fixture {candidate.ax} {candidate.az} {candidate.bx}");
            var deck = city.ElevatedHighways[id];
            Assert.Contains(deck.Piers.Keys, tile => !WorldTerrain.IsLand(tile / CitySimulation.GridSize, tile % CitySimulation.GridSize));
            var supports = deck.Piers.Values.Select(deck.DistanceAt).OrderBy(p => p).ToArray();
            float prior = 0f;
            foreach (float support in supports)
            {
                Assert.InRange(support - prior, 0f, ElevatedHighway.MaxPierSpacing + .002f);
                prior = support;
            }
            Assert.InRange(deck.Length - prior, 0f, ElevatedHighway.MaxPierSpacing + .002f);
            foreach (int tile in deck.Geometry.Tiles.Keys)
            {
                int x = tile / CitySimulation.GridSize, z = tile % CitySimulation.GridSize;
                if (!WorldTerrain.IsLand(x, z)) Assert.Equal(CellType.Empty, city.GetCell(x, z).Type);
            }
        }

        [Fact]
        public void OldSaveHasNoElevatedRoadWhenJsonUtilityReturnsEmptyArrays()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var city = new CitySimulation();
            CitySnapshot snapshot = city.CreateSnapshot();
            snapshot.schemaVersion = CitySimulation.ElevatedHighwaySchemaVersion - 1;
            UnityJsonSaveTests.LikeJsonUtility(snapshot);
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            Assert.Empty(loaded.ElevatedHighways);
            Assert.Null(loaded.CreateSnapshot().elevatedHighways);
        }

        private static RoadSegment Straight(int x, int z, int end) =>
            new RoadSegment(x + .5f, z + .5f, (x + end + 1f) * .5f, z + .5f, end + .5f, z + .5f, RoadType.Highway);
    }
}
