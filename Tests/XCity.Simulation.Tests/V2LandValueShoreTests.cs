using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    public class V2LandValueShoreTests
    {
        [Fact]
        public void ShoreBonusIsCachedButFollowsTerrainEdits()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            for (int i = 0; i < 129 * 129; i++) terrain.SetHeight(i, 2);
            var buildings = new BuildingManagerV2(new RoadNetworkV2(terrain.WorldSize), terrain, 0);
            var fields = new ScalarFieldsV2(terrain.WorldSize);
            var probe = new Vec2(200, 200);
            fields.RefreshLand(buildings);
            float inland = fields.SampleLandValue(probe);

            // Dig a pond just east of the probe: the cached shore bonus must be rebuilt.
            for (int x = 52; x <= 56; x++)
                for (int z = 48; z <= 52; z++)
                    terrain.SetHeight(x * 129 + z, -3);
            fields.RefreshLand(buildings);
            Assert.True(fields.SampleLandValue(probe) > inland);
        }
    }
}
