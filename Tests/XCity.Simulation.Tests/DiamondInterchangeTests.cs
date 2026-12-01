using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class DiamondInterchangeTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void BridgeAndRampsConnectWithoutReversing(bool alongX)
        {
            var city = BuildHighway(alongX, out int x, out int z);
            Assert.Equal(DiamondQuote.Ready, city.QuoteDiamond(x, z, out _));
            Assert.True(city.TryBuildDiamond(x, z));
            var diamond = Assert.Single(city.DiamondInterchanges).Value;
            Assert.Equal(4, diamond.Ramps.Length);
            var (ax, az) = diamond.CrossSection(-5);
            var (bx, bz) = diamond.CrossSection(5);
            Assert.True(diamond.TryBankOutward(ax, az, out var aOutward));
            Assert.True(diamond.TryBankOutward(bx, bz, out var bOutward));
            Assert.Equal(-diamond.Dz, aOutward.X);
            Assert.Equal(-diamond.Dx, aOutward.Z);
            Assert.Equal(diamond.Dz, bOutward.X);
            Assert.Equal(diamond.Dx, bOutward.Z);
            Assert.False(diamond.TryBankOutward(x, z, out _));
            var streetRoute = new List<int>();
            Assert.True(city.Roads.TryFindPath(ax, az, bx, bz, streetRoute));
            Assert.Equal(10, streetRoute.Count);
            Assert.True(city.Roads.TryFindPath(bx, bz, ax, az, streetRoute));
            Assert.False(city.Roads.TryFindPath(ax, az, x + diamond.Dx * 15, z + diamond.Dz * 15, streetRoute));
            Assert.True(city.TryGetOverpassProfile(x, z, out var profile));
            Assert.True(profile.Middle > 3f);

            var geometry = Assert.Single(city.Highways).Value;
            var route = new List<HighwayLeg>();
            foreach (var ramp in diamond.Ramps)
            {
                var endpoint = geometry.Offset(ramp.Entrance == ramp.Forward ? 1f : 0f, 0f, out _);
                var reverse = geometry.Offset(ramp.Entrance == ramp.Forward ? 0f : 1f, 0f, out _);
                Assert.False(city.TryFindDiamondRoute(diamond, ramp, reverse, route));
                Assert.True(city.TryFindDiamondRoute(diamond, ramp, endpoint, route));
                Assert.Equal(2, route.Count);
                Assert.Same(ramp, (ramp.Entrance ? route[0] : route[1]).Ramp);
                Assert.True(route[0].Length > 0 && route[1].Length > 0);
                var a = route[0].Sample(route[0].Length, true, out float y, out var tangent, out _);
                var b = route[1].Sample(0f, true, out float y2, out var nextTangent, out _);
                Assert.InRange((a - b).Length, 0f, .002f);
                Assert.InRange(Math.Abs(y - y2), 0f, .002f);
                Assert.True(RoadPoint.Dot(tangent, nextTangent) > .995f);
            }
            Assert.All(diamond.Ramps.GroupBy(r => r.Forward), group =>
                Assert.True(group.Single(r => !r.Entrance).HighwayDistance < group.Single(r => r.Entrance).HighwayDistance));
        }

        [Fact]
        public void RemoveUndoAndSavePreserveTheUnderlyingHighwayAndExistingStreets()
        {
            var city = BuildHighway(true, out int x, out int z);
            Assert.True(city.TrySetCell(x, z - 5, CellType.Road));
            Assert.True(city.TrySetCell(x, z + 5, CellType.Road));
            Assert.True(city.TryBuildDiamond(x, z));
            Assert.Equal(DiamondQuote.Nearby, city.QuoteDiamond(x, z, out _));
            var snapshot = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(snapshot);
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            Assert.Single(loaded.DiamondInterchanges);
            Assert.False(loaded.TryBuildRoad(new[] { (x, z - 4) }, RoadType.Street));
            Assert.True(loaded.TryApplyBuild(new[] { (x - 15, z), (x, z), (x + 15, z) }, CellType.Empty));
            Assert.Empty(loaded.DiamondInterchanges);
            Assert.Equal(RoadType.Highway, loaded.GetCell(x, z).RoadType);
            Assert.True(loaded.Roads.IsHighway(x, z));
            Assert.Equal(CellType.Road, loaded.GetCell(x, z + 5).Type);
            Assert.Equal(CellType.Road, loaded.GetCell(x, z - 5).Type);
            Assert.Equal(DiamondQuote.Ready, loaded.QuoteDiamond(x, z, out _));
            Assert.True(loaded.TryUndoBuild());
            Assert.Single(loaded.DiamondInterchanges);
            Assert.True(loaded.Roads.IsDiamondDeck(x, z));

            Assert.True(city.TryUndoBuild());
            Assert.Empty(city.DiamondInterchanges);
            Assert.True(city.Roads.IsHighway(x, z));
        }

        [Fact]
        public void ABuildingInTheRampFootprintPreventsPlacement()
        {
            var city = BuildHighway(true, out int x, out int z);
            Assert.Equal(DiamondQuote.Ready, city.QuoteDiamond(x, z, out var plan));
            int blocked = plan.RampTiles.Keys.First(key => city.GetCell(key / CitySimulation.GridSize, key % CitySimulation.GridSize).Type == CellType.Empty);
            Assert.True(city.TrySetCell(blocked / CitySimulation.GridSize, blocked % CitySimulation.GridSize, CellType.Residential));
            Assert.Equal(DiamondQuote.Obstructed, city.QuoteDiamond(x, z, out _));
            Assert.False(city.TryBuildDiamond(x, z));
            Assert.Single(city.Highways);
        }

        [Fact]
        public void TheGeneratedHighwayOffersAPlacementNearTheStart()
        {
            WorldTerrain.Use(new MapSpec(MapStyle.Continent, 9));
            var city = new CitySimulation { Sandbox = true };
            Assert.True(city.TryGenerateStarterHighway());
            var start = new RoadPoint(WorldTerrain.Start.X, WorldTerrain.Start.Z);
            Assert.Contains(city.Highways.Values.SelectMany(h => h.Tiles.Keys),
                key => (new RoadPoint(key / CitySimulation.GridSize, key % CitySimulation.GridSize) - start).Length < 120f &&
                    city.QuoteDiamond(key / CitySimulation.GridSize, key % CitySimulation.GridSize, out _) == DiamondQuote.Ready);
        }

        private static CitySimulation BuildHighway(bool alongX, out int x, out int z)
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (left, bottom) = NetworkTests.FindLand(196, 39, 39);
            x = left + 18; z = bottom + 18;
            var city = new CitySimulation { Sandbox = true };
            var road = new (int, int)[37];
            for (int i = 0; i < road.Length; i++)
                road[i] = alongX ? (left + i, z) : (x, bottom + i);
            Assert.True(city.TryBuildRoad(road, RoadType.Highway));
            return city;
        }
    }
}
