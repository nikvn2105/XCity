using System;
using System.Collections.Generic;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class TerraformOverhaulTests : IDisposable
    {
        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Fact]
        public void SlopeToolBuildsMonotonicRampBetweenTwoTiers()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = FindLand(205, 16, 16);
            var city = new CitySimulation { Sandbox = true };

            // Raise one end to tier 2 so we can build a slope from tier 0 up to tier 2.
            var plateau = new List<(int, int)>();
            for (int dx = 8; dx <= 12; dx++)
            for (int dz = 2; dz <= 6; dz++)
                plateau.Add((x + dx, z + dz));
            Assert.True(city.TryTerraform(plateau, TerrainTool.Level, 2));

            var plan = new TerraformPlan();
            city.QuoteTerraformSlope((x + 2, z + 4), (x + 10, z + 4), 1, plan);
            Assert.True(plan.Tiers.Count > 0);
            Assert.True(city.ApplyTerraform(plan));

            byte previous = WorldTerrain.Tier(x + 2, z + 4);
            for (int dx = 3; dx <= 10; dx++)
            {
                byte current = WorldTerrain.Tier(x + dx, z + 4);
                Assert.True(current >= previous, $"Expected non-decreasing slope at dx={dx}: {previous} -> {current}");
                previous = current;
            }
            Assert.Equal(2, WorldTerrain.Tier(x + 10, z + 4));
        }

        [Fact]
        public void SoftenToolReducesIsolatedSpikeTowardsNeighborAverage()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = FindLand(205, 12, 12);
            var city = new CitySimulation { Sandbox = true };

            var spike = (x + 6, z + 6);
            Assert.True(city.TryTerraform(new[] { spike }, TerrainTool.Level, 3));
            Assert.Equal(3, WorldTerrain.Tier(spike.Item1, spike.Item2));

            var plan = new TerraformPlan();
            city.QuoteTerraformSoften(new[] { spike }, plan);
            Assert.True(plan.Tiers.Count == 1);
            Assert.True(city.ApplyTerraform(plan));
            Assert.True(WorldTerrain.Tier(spike.Item1, spike.Item2) < 3);
        }
    }
}
