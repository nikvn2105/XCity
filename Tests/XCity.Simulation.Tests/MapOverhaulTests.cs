using System;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class MapOverhaulTests : IDisposable
    {
        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Theory]
        [InlineData(MapStyle.RiverDelta, 12)]
        [InlineData(MapStyle.CoastalBay, 24)]
        [InlineData(MapStyle.HighlandValley, 36)]
        public void NewMapArchetypesGeneratePlayableTerrainWithFreshWaterAndStarterHighway(MapStyle style, int seed)
        {
            var spec = new MapSpec(style, seed);
            WorldTerrain.Use(spec);
            var city = new CitySimulation { Sandbox = true };
            Assert.True(city.TryGenerateStarterHighway(), $"{style} {seed}");
            Assert.Equal(2, city.MapGates.Count);

            var snapshot = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(snapshot);
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            Assert.Equal(spec, restored.Map);
            Assert.Equal(2, restored.MapGates.Count);
        }
    }
}
