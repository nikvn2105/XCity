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
