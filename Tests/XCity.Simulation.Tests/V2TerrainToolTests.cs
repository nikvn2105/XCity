using System;
using System.Collections.Generic;
using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    public sealed class V2TerrainToolTests
    {
        [Theory]
        [InlineData(24, 24)]
        [InlineData(26, 26)]
        public void DefaultSingleBrushFitsEvenTheHardStartingBudget(float x, float z)
        {
            var map = new ContinuousHeightmap(15);
            var preview = new TerrainTerraformPreviewBuffer();
            Assert.True(preview.ComputePreview(map, new[] { new Vec2(x, z) }, 12, TerrainTerraformMode.Raise, 0));
            Assert.InRange(preview.Cost, 280, CityBuildRules.StartingBudget(StartingBudgetTier.Hard) / 100);
            Assert.Equal(0, map.Height(6 * 15 + 6));
        }

        [Fact]
        public void QuoteAddsBothCutAndFillAndUsesPartialCellsAtTheMapEdge()
        {
            var map = new ContinuousHeightmap(2, 4);
            map.SetHeight(0, -2);
            map.SetHeight(3, 2);
            var preview = new TerrainTerraformPreviewBuffer();
            Assert.True(preview.ComputePreview(map, new[] { new Vec2(2, 2) }, 12, TerrainTerraformMode.Level, 0, 2));
            Assert.True(preview.HasRaised && preview.HasLowered);
            Assert.Equal(16, preview.EarthworkVolumeM3);
            Assert.Equal(16, preview.Cost);
            Assert.Equal(17, TerrainToolRules.Cost(16.1));
            Assert.Equal(0, TerrainToolRules.Cost(0));
        }

        [Fact]
        public void LevelTargetSamplesExactHeightAndMovesInHalfMeterSteps()
        {
            var map = new ContinuousHeightmap(5);
            map.SetHeight(12, 3.25f);
            float target = TerrainToolRules.SampleTargetHeight(map, new Vec2(8, 8));
            Assert.Equal(3.25f, target);
            Assert.Equal(3.75f, TerrainToolRules.AdjustLevelTarget(target, 1));
            Assert.Equal(2.75f, TerrainToolRules.AdjustLevelTarget(target, -1));
        }

        [Theory]
        [InlineData(4, 50, 8)]
        [InlineData(-4, 50, -8)]
        [InlineData(4, 0, 0)]
        public void SlopeUsesSignedRiseOverHorizontalRun(float rise, float run, float percent) =>
            Assert.Equal(percent, TerrainToolRules.SlopePercent(rise, run));

        [Fact]
        public void ApplyUndoAndRedoChargeTheQuotedPriceAndBlockWhenFundsRunOut()
        {
            var map = new ContinuousHeightmap(15);
            var preview = new TerrainTerraformPreviewBuffer();
            var centers = new[] { new Vec2(24, 24) };
            Assert.True(preview.ComputePreview(map, centers, 12, TerrainTerraformMode.Raise, 0, 1.5f));
            int price = preview.Cost;
            var buildings = new BuildingManagerV2(new RoadNetworkV2(), map, price - 1);
            var economy = new CityEconomyV2(buildings);
            int center = 6 * 15 + 6;
            Assert.False(economy.TryTerraform(preview, out _, out _));
            Assert.Equal(price - 1, economy.Money);
            Assert.Equal(0, map.Height(center));

            buildings.ApplyOperatingResult(1);
            Assert.True(economy.TryTerraform(preview, out var undo, out var redo));
            Assert.Equal(0, economy.Money);
            Assert.Equal(1.5f, map.Height(center));
            Assert.False(economy.TryTerraform(preview, out _, out _));
            Assert.True(undo());
            Assert.Equal(price, economy.Money);
            Assert.Equal(0, map.Height(center));
            Assert.True(economy.TrySpend(1));
            Assert.False(redo());
            Assert.Equal(price - 1, economy.Money);
            Assert.Equal(0, map.Height(center));
            buildings.ApplyOperatingResult(1);
            Assert.True(redo());
            Assert.Equal(0, economy.Money);
            Assert.Equal(1.5f, map.Height(center));
        }

        [Fact]
        public void SandboxEarthworksAreFreeAndTerrainVersionRejectsStaleQuotes()
        {
            var terrain = new ContinuousHeightmap(15);
            var economy = new CityEconomyV2(new BuildingManagerV2(new RoadNetworkV2(), terrain, 0, sandbox: true));
            var centers = new[] { new Vec2(24, 24) };
            var preview = new TerrainTerraformPreviewBuffer();
            Assert.True(preview.ComputePreview(terrain, centers, 12, TerrainTerraformMode.Lower, 0));
            Assert.Equal(0, economy.TerraformPrice(preview));
            terrain.SetHeight(0, 1);
            Assert.False(economy.TryTerraform(preview, out _, out _));
            Assert.True(preview.ComputePreview(terrain, centers, 12, TerrainTerraformMode.Lower, 0));
            Assert.True(economy.TryTerraform(preview, out var undo, out var redo));
            Assert.True(undo());
            Assert.True(redo());
            Assert.Equal(0, economy.Money);
        }

        [Fact]
        public void PreviewHeightAndNormalMatchCommittedTerrainBetweenVerticesAndAtMapEdges()
        {
            var map = new ContinuousHeightmap(15);
            for (int i = 0; i < 15 * 15; i++) map.SetHeight(i, (i % 11) * .25f);
            var preview = new TerrainTerraformPreviewBuffer();
            preview.ComputePreview(map, new[] { new Vec2(0, 0), new Vec2(8, 8) }, 6, TerrainTerraformMode.Level, 1.25f);
            var probes = new[] { new Vec2(0, 0), new Vec2(2.5f, 5.5f), new Vec2(11, 8), new Vec2(14, 8), new Vec2(32, 32) };
            var heights = new float[probes.Length];
            var normals = new Vec3[probes.Length];
            for (int i = 0; i < probes.Length; i++)
            {
                var p = probes[i];
                heights[i] = preview.SamplePredictedHeight(map, p.X, p.Z);
                normals[i] = map.SampleNormal(p.X, p.Z, preview);
            }
            var edits = new List<HeightEdit>();
            preview.BuildEdits(edits);
            Assert.NotEmpty(edits);
            new TerrainPatchDiff(edits).Apply(map);
            for (int i = 0; i < probes.Length; i++)
            {
                var p = probes[i];
                Assert.Equal(heights[i], map.SampleHeight(p.X, p.Z));
                Assert.Equal(normals[i], map.SampleNormal(p.X, p.Z));
            }
        }

        [Theory]
        [InlineData(TerrainTerraformMode.Slope)]
        [InlineData(TerrainTerraformMode.Soften)]
        public void WarmPreviewPriceAllocatesNothing(TerrainTerraformMode mode)
        {
            var map = new ContinuousHeightmap(15);
            map.SetHeight(6 * 15 + 6, 4f);
            var preview = new TerrainTerraformPreviewBuffer();
            var centers = new[] { new Vec2(24, 24), new Vec2(32, 32) };
            preview.ComputePreview(map, centers, 12, mode, 0);
            int price = preview.Cost;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 64; i++)
            {
                preview.ComputePreview(map, centers, 12, mode, 1);
                price = preview.Cost;
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.True(price > 0);
            Assert.Equal(0, allocated);
        }
    }
}
