using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Simulation.Tests
{
    public sealed class V2TerrainPreviewTests
    {
        private static ContinuousHeightmap CreateSlopedTerrain(int resolution = 49, float spacing = 4f)
        {
            var map = new ContinuousHeightmap(resolution, spacing);
            for (int x = 0; x < resolution; x++)
            for (int z = 0; z < resolution; z++)
            {
                // Smoothly varying hill + slope so Raise, Lower, Level, Slope, and Soften all produce non-trivial deltas.
                float h = 5f + x * 0.15f + MathF.Sin(z * 0.25f) * 1.2f;
                map.SetHeight(x * resolution + z, h);
            }
            return map;
        }

        private static float[] SnapshotHeights(ContinuousHeightmap map)
        {
            int count = map.VertexResolution * map.VertexResolution;
            var snapshot = new float[count];
            for (int i = 0; i < count; i++)
                snapshot[i] = map.Height(i);
            return snapshot;
        }

        [Theory]
        [InlineData(TerrainTerraformMode.Raise)]
        [InlineData(TerrainTerraformMode.Lower)]
        [InlineData(TerrainTerraformMode.Level)]
        [InlineData(TerrainTerraformMode.Slope)]
        [InlineData(TerrainTerraformMode.Soften)]
        public void ComputePreview_NeverMutatesLiveHeightmap_AndMatchesExactPostApplyDelta(TerrainTerraformMode mode)
        {
            var terrain = CreateSlopedTerrain();
            int versionBefore = terrain.Version;
            float[] heightsBefore = SnapshotHeights(terrain);

            var centers = mode == TerrainTerraformMode.Slope
                ? new[] { new Vec2(64f, 64f), new Vec2(104f, 80f) }
                : new[] { new Vec2(80f, 80f), new Vec2(92f, 84f) };
            float radius = 12f;
            float targetHeight = mode == TerrainTerraformMode.Level
                ? 8.5f
                : terrain.SampleHeight(centers[0].X, centers[0].Z);

            var buffer = new TerrainTerraformPreviewBuffer();
            bool ok = buffer.ComputePreview(terrain, centers, radius, mode, targetHeight);
            Assert.True(ok);
            Assert.True(buffer.IsValidPatch);
            Assert.True(buffer.HasChanges);
            Assert.True(buffer.MaxAbsDelta > 0f);

            // Critical invariant: live ContinuousHeightmap must be completely untouched prior to confirmation.
            Assert.Equal(versionBefore, terrain.Version);
            for (int i = 0; i < heightsBefore.Length; i++)
                Assert.Equal(heightsBefore[i], terrain.Height(i));

            // Now apply the edits as confirmation does, and verify exact bit-for-bit parity with preview predictions.
            var edits = new List<HeightEdit>();
            buffer.BuildEdits(edits);
            Assert.NotEmpty(edits);

            var patch = new TerrainPatchDiff(edits);
            patch.Apply(terrain);
            Assert.True(terrain.Version > versionBefore);

            int res = terrain.VertexResolution;
            for (int lx = 0; lx < buffer.Width; lx++)
            {
                int gx = buffer.MinX + lx;
                for (int lz = 0; lz < buffer.Depth; lz++)
                {
                    int gz = buffer.MinZ + lz;
                    int li = buffer.LocalIndex(lx, lz);
                    int vIdx = gx * res + gz;
                    float expected = buffer.PredictedHeights[li];
                    float actual = terrain.Height(vIdx);
                    Assert.Equal(expected, actual);
                    Assert.Equal(expected - heightsBefore[vIdx], buffer.Deltas[li], 5);
                }
            }

            // Vertices strictly outside the preview patch must remain untouched.
            for (int gx = 0; gx < res; gx++)
            for (int gz = 0; gz < res; gz++)
            {
                if (gx >= buffer.MinX && gx <= buffer.MaxX && gz >= buffer.MinZ && gz <= buffer.MaxZ)
                    continue;
                int vIdx = gx * res + gz;
                Assert.Equal(heightsBefore[vIdx], terrain.Height(vIdx));
            }
        }

        [Fact]
        public void RaiseAndLower_ReportCorrectSignFlagsAndCenterDelta()
        {
            var terrain = new ContinuousHeightmap(33, 4f);
            for (int i = 0; i < 33 * 33; i++) terrain.SetHeight(i, 6f);

            var center = new[] { new Vec2(64f, 64f) };
            var buffer = new TerrainTerraformPreviewBuffer();

            Assert.True(buffer.ComputePreview(terrain, center, 12f, TerrainTerraformMode.Raise, 6f));
            Assert.True(buffer.HasRaised);
            Assert.False(buffer.HasLowered);
            Assert.Equal(7f, buffer.SamplePredictedHeight(terrain, 64f, 64f), 4);

            Assert.True(buffer.ComputePreview(terrain, center, 12f, TerrainTerraformMode.Lower, 6f));
            Assert.False(buffer.HasRaised);
            Assert.True(buffer.HasLowered);
            Assert.Equal(5f, buffer.SamplePredictedHeight(terrain, 64f, 64f), 4);
        }

        [Fact]
        public void LevelAndSlope_ReportCutAndFill_AndCreateMonotonicRamp()
        {
            var terrain = new ContinuousHeightmap(41, 4f);
            for (int x = 0; x < 41; x++)
            for (int z = 0; z < 41; z++)
            {
                // Step plateau: low on west (x < 20), high on east (x >= 20).
                terrain.SetHeight(x * 41 + z, x < 20 ? 4f : 12f);
            }

            var buffer = new TerrainTerraformPreviewBuffer();

            // Level across the step at mid-height 8m should produce both fill (raise) and cut (lower).
            Assert.True(buffer.ComputePreview(terrain, new[] { new Vec2(80f, 80f) }, 16f, TerrainTerraformMode.Level, 8f));
            Assert.True(buffer.HasRaised);
            Assert.True(buffer.HasLowered);

            // Slope from west (height 4) to east (height 12) across the step should interpolate smoothly.
            var slopePoints = new[] { new Vec2(64f, 80f), new Vec2(80f, 80f), new Vec2(96f, 80f) };
            Assert.True(buffer.ComputePreview(terrain, slopePoints, 12f, TerrainTerraformMode.Slope, 4f));
            float hStart = buffer.SamplePredictedHeight(terrain, 64f, 80f);
            float hMid = buffer.SamplePredictedHeight(terrain, 80f, 80f);
            float hEnd = buffer.SamplePredictedHeight(terrain, 96f, 80f);
            Assert.True(hStart < hMid && hMid < hEnd,
                $"Expected monotonic ramp: start={hStart}, mid={hMid}, end={hEnd}");
        }

        [Fact]
        public void Soften_ReducesSharpSpike_WithoutMutatingTerrain()
        {
            var terrain = new ContinuousHeightmap(33, 4f);
            for (int i = 0; i < 33 * 33; i++) terrain.SetHeight(i, 4f);
            int spikeIdx = 16 * 33 + 16;
            terrain.SetHeight(spikeIdx, 14f);
            int versionBefore = terrain.Version;

            var buffer = new TerrainTerraformPreviewBuffer();
            Assert.True(buffer.ComputePreview(terrain, new[] { new Vec2(64f, 64f) }, 12f, TerrainTerraformMode.Soften, 4f));

            Assert.Equal(versionBefore, terrain.Version);
            Assert.Equal(14f, terrain.Height(spikeIdx));
            float predictedSpike = buffer.SamplePredictedHeight(terrain, 64f, 64f);
            Assert.True(predictedSpike < 14f && predictedSpike >= 4f,
                $"Expected softened spike between 4 and 14, got {predictedSpike}");
        }

        [Fact]
        public void ReusedBuffer_ClearsPreviousWeightsBetweenDisjointPatches()
        {
            var terrain = CreateSlopedTerrain();
            var buffer = new TerrainTerraformPreviewBuffer();
            var edits = new List<HeightEdit>();

            Assert.True(buffer.ComputePreview(terrain, new[] { new Vec2(40f, 40f) }, 12f, TerrainTerraformMode.Raise, 0f));
            buffer.BuildEdits(edits);
            int firstCount = edits.Count;
            Assert.True(firstCount > 0);

            // Second call at a completely different location with smaller radius.
            Assert.True(buffer.ComputePreview(terrain, new[] { new Vec2(140f, 140f) }, 8f, TerrainTerraformMode.Lower, 0f));
            buffer.BuildEdits(edits);
            Assert.True(edits.Count > 0);
            Assert.True(edits.Count < firstCount);
            foreach (var edit in edits)
            {
                int gx = edit.VertexIndex / terrain.VertexResolution;
                int gz = edit.VertexIndex % terrain.VertexResolution;
                Assert.InRange(gx, buffer.MinX, buffer.MaxX);
                Assert.InRange(gz, buffer.MinZ, buffer.MaxZ);
                Assert.True(edit.NewHeight < edit.OldHeight);
            }
        }
    }
}
