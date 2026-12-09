using System;
using System.Collections.Generic;
using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    public class V2MapScaleTests
    {
        public static IEnumerable<object[]> Maps()
        {
            foreach (MapStyle style in Enum.GetValues(typeof(MapStyle)))
                foreach (int seed in new[] { 0, 7, 17, 42 })
                    yield return new object[] { style, seed };
        }

        [Fact]
        public void PollutionSourcesPastTwoKilometresUseTheirRealMapPosition()
        {
            var terrain = new ContinuousHeightmap(MapGenerator.Size + 1);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 0, sandbox: true) { BypassPollutionSeparation = true };
            var economy = new CityEconomyV2(buildings);
            var center = new Vec2(4064f, 4704f);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(1, 1), Model = BuildingModel.SewagePlant,
                Position = new Vec3(center.X, 0, center.Z), Width = 8, Depth = 8,
                Footprint = Obb2D.FromAngle(center, 4, 4, 0)
            });

            economy.Fields.RefreshPollution(roads, buildings);
            Assert.True(economy.Fields.SampleWaterPollution(center + new Vec2(12, 0)) > 0);
            Assert.Equal(0f, economy.Fields.SampleWaterPollution(new Vec2(2000, 2000)));
        }

        [Theory]
        [MemberData(nameof(Maps))]
        public void EveryMapHasBuildableCentreGateAndRiverAcrossIt(MapStyle style, int seed)
        {
            const int n = MapGenerator.Size;
            var spec = new MapSpec(style, seed);
            var cells = MapGenerator.GenerateContinuous(spec, out _, out var water);

            // At least two thirds of the central 2 x 2 km is dry land.
            int dry = 0, total = 0;
            for (int x = n / 2 - 250; x < n / 2 + 250; x += 5)
                for (int z = n / 2 - 250; z < n / 2 + 250; z += 5, total++)
                    if (water[x * n + z] == WaterKind.Land && cells[x * n + z] > .3f) dry++;
            Assert.True(3 * dry >= 2 * total, $"{dry}/{total} central samples are dry");

            // The main river reaches open water or the map edge at both ends.
            bool eastWest = MapGenerator.RiverRunsEastWest(spec);
            foreach (int along in new[] { 0, n - 1 })
            {
                int across = (int)MapGenerator.V2RiverCenter(spec, along);
                Assert.NotEqual(WaterKind.Land, water[eastWest ? along * n + across : across * n + along]);
            }

            var city = RestoredCityV2.Create(spec);
            Assert.Equal(n * 4f, city.Terrain.WorldSize);
            Assert.True(StarterHighwayV2.HasMapGate(city.Roads));
        }
    }
}
