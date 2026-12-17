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

        [Theory]
        [InlineData(1f)]
        [InlineData(1.5f)]
        public void Level_ReachesExactTargetThroughoutCoreOnUnevenTerrain(float strength)
        {
            var terrain = CreateSlopedTerrain();
            for (int x = 18; x <= 22; x++)
            for (int z = 18; z <= 22; z++)
                terrain.SetHeight(x * 49 + z, terrain.Height(x * 49 + z) + ((x + z) % 2 == 0 ? 1f : -1f));

            var buffer = new TerrainTerraformPreviewBuffer();
            const float target = 8.1f;
            Assert.True(buffer.ComputePreview(terrain, new[] { new Vec2(80f, 80f) }, 12f,
                TerrainTerraformMode.Level, target, strength));
            // At 4 m spacing the center and its eight neighbors are all within the 7.2 m core.
            for (int x = 76; x <= 84; x += 4)
            for (int z = 76; z <= 84; z += 4)
                Assert.Equal(target, buffer.SamplePredictedHeight(terrain, x, z));
        }

        [Fact]
        public void Level_FeatherBlendsMonotonicallyIntoAdjacentSlope()
        {
            var terrain = new ContinuousHeightmap(41);
            for (int x = 0; x < 41; x++)
            for (int z = 0; z < 41; z++)
                terrain.SetHeight(x * 41 + z, x * .4f);

            var buffer = new TerrainTerraformPreviewBuffer();
            Assert.True(buffer.ComputePreview(terrain, new[] { new Vec2(80f, 80f) }, 24f,
                TerrainTerraformMode.Level, 8f));

            float previous = buffer.SamplePredictedHeight(terrain, 52f, 80f);
            for (int x = 56; x <= 108; x += 4)
            {
                float height = buffer.SamplePredictedHeight(terrain, x, 80f);
                float originalStep = terrain.SampleHeight(x, 80f) - terrain.SampleHeight(x - 4, 80f);
                Assert.InRange(height - previous, 0f, originalStep + .8f);
                previous = height;
            }
            Assert.Equal(terrain.SampleHeight(56f, 80f), buffer.SamplePredictedHeight(terrain, 56f, 80f));
            Assert.Equal(terrain.SampleHeight(104f, 80f), buffer.SamplePredictedHeight(terrain, 104f, 80f));
        }

        [Fact]
        public void Level_StraightDragHasUniformCenterAndFeatherBetweenSamples()
        {
            var terrain = new ContinuousHeightmap(41);
            var buffer = new TerrainTerraformPreviewBuffer();
            var centers = new[] { new Vec2(40f, 40f), new Vec2(60f, 40f), new Vec2(60f, 40f), new Vec2(84f, 40f) };
            Assert.True(buffer.ComputePreview(terrain, centers, 12f, TerrainTerraformMode.Level, 4f));

            float shoulder = buffer.SamplePredictedHeight(terrain, 40f, 48f);
            Assert.InRange(shoulder, .01f, 3.99f);
            for (int x = 40; x <= 84; x += 4)
            {
                Assert.Equal(4f, buffer.SamplePredictedHeight(terrain, x, 40f));
                Assert.Equal(shoulder, buffer.SamplePredictedHeight(terrain, x, 48f), 5);
            }

            // The patch includes the unchanged vertex ring that the preview mesh uses as a skirt.
            Assert.Equal(0f, buffer.Deltas[buffer.LocalIndex(0, 3)]);
            Assert.Equal(0f, buffer.Deltas[buffer.LocalIndex(buffer.Width - 1, 3)]);
            Assert.True(buffer.Deltas[buffer.LocalIndex(1, 3)] > 0f);
            Assert.True(buffer.Deltas[buffer.LocalIndex(buffer.Width - 2, 3)] > 0f);
        }

        [Fact]
        public void Raise_ProducesAFlatCoreAndFeatheredShoulder()
        {
            var terrain = new ContinuousHeightmap(33);
            var buffer = new TerrainTerraformPreviewBuffer();
            Assert.True(buffer.ComputePreview(terrain, new[] { new Vec2(64f, 64f) }, 12f,
                TerrainTerraformMode.Raise, 0f, 1.5f));

            for (int x = 60; x <= 68; x += 4)
            for (int z = 60; z <= 68; z += 4)
                Assert.Equal(1.5f, buffer.SamplePredictedHeight(terrain, x, z));
            Assert.InRange(buffer.SamplePredictedHeight(terrain, 72f, 64f), .01f, 1.49f);
            Assert.Equal(0f, buffer.SamplePredictedHeight(terrain, 76f, 64f));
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
            var slopePoints = new[] { new Vec2(64f, 80f), new Vec2(80f, 84f), new Vec2(96f, 80f) };
            Assert.True(buffer.ComputePreview(terrain, slopePoints, 12f, TerrainTerraformMode.Slope, 4f));
            for (int x = 64; x <= 96; x += 4)
            {
                float expected = 4f + (x - 64) * .25f;
                Assert.Equal(expected, buffer.SamplePredictedHeight(terrain, x, 80f));
                Assert.Equal(expected, buffer.SamplePredictedHeight(terrain, x, 84f));
            }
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

            float peakCurvature = 0f;
            for (int x = 52; x <= 76; x += 4)
            for (int z = 52; z <= 76; z += 4)
            {
                float curvature = MathF.Abs(4f * buffer.SamplePredictedHeight(terrain, x, z) -
                    buffer.SamplePredictedHeight(terrain, x - 4, z) -
                    buffer.SamplePredictedHeight(terrain, x + 4, z) -
                    buffer.SamplePredictedHeight(terrain, x, z - 4) -
                    buffer.SamplePredictedHeight(terrain, x, z + 4));
                peakCurvature = MathF.Max(peakCurvature, curvature);
            }
            // The old four-neighbor pass moved 10 / 6 m to each neighbor, giving a peak curvature of 20 / 3.
            Assert.InRange(peakCurvature, 0f, (20f / 3f) * .5f);
        }

        [Fact]
        public void ReusedBuffer_MatchesFullPreviewThroughDragAndRequotes()
        {
            var terrain = CreateSlopedTerrain();
            var centers = new List<Vec2>();
            var reused = new TerrainTerraformPreviewBuffer();
            var full = new TerrainTerraformPreviewBuffer();
            var reusedEdits = new List<HeightEdit>();
            var fullEdits = new List<HeightEdit>();

            void Check(float radius = 16f, TerrainTerraformMode mode = TerrainTerraformMode.Raise,
                float target = 4f, float strength = 1f)
            {
                full.Clear();
                Assert.True(full.ComputePreview(terrain, centers, radius, mode, target, strength));
                Assert.True(reused.ComputePreview(terrain, centers, radius, mode, target, strength));
                Assert.Equal((full.MinX, full.MinZ, full.Width, full.Depth),
                    (reused.MinX, reused.MinZ, reused.Width, reused.Depth));
                int count = full.Width * full.Depth;
                Assert.True(full.Weights.AsSpan(0, count).SequenceEqual(reused.Weights.AsSpan(0, count)));
                Assert.True(full.OldHeights.AsSpan(0, count).SequenceEqual(reused.OldHeights.AsSpan(0, count)));
                Assert.True(full.PredictedHeights.AsSpan(0, count).SequenceEqual(reused.PredictedHeights.AsSpan(0, count)));
                Assert.True(full.Deltas.AsSpan(0, count).SequenceEqual(reused.Deltas.AsSpan(0, count)));
                Assert.Equal(full.EarthworkVolumeM3, reused.EarthworkVolumeM3);
                Assert.Equal(full.Cost, reused.Cost);
                Assert.Equal((full.HasChanges, full.HasRaised, full.HasLowered, full.MaxAbsDelta),
                    (reused.HasChanges, reused.HasRaised, reused.HasLowered, reused.MaxAbsDelta));
                full.BuildEdits(fullEdits);
                reused.BuildEdits(reusedEdits);
                Assert.Equal<HeightEdit>(fullEdits, reusedEdits);
            }

            // Grow towards both lower and higher grid coordinates, then keep crossing the same patch.
            foreach (var point in new[] { new Vec2(90, 90), new Vec2(150, 130), new Vec2(22, 34),
                new Vec2(152, 28), new Vec2(20, 152) })
            {
                centers.Add(point);
                Check();
            }
            for (int i = 0; i < 160; i++)
            {
                float angle = i * .2f;
                centers.Add(new Vec2(86 + 57 * MathF.Cos(angle), 88 + 53 * MathF.Sin(2 * angle)));
                Check();
            }

            centers[1] = new Vec2(144, 44);
            Check();
            centers[centers.Count - 1] = new Vec2(172, 39);
            Check(16, TerrainTerraformMode.Slope);
            centers.RemoveAt(centers.Count - 1);
            Check(16, TerrainTerraformMode.Slope);
            Check(16, TerrainTerraformMode.Soften, strength: .5f);
            Check(24, TerrainTerraformMode.Soften, strength: .5f);
            Check(24, TerrainTerraformMode.Level, target: 7f, strength: 1.5f);

            terrain.SetHeight(22 * terrain.VertexResolution + 22, 19f);
            Check(24, TerrainTerraformMode.Slope);
            terrain = new ContinuousHeightmap(65, 3f);
            Check(24, TerrainTerraformMode.Lower);

            var economy = new CityEconomyV2(new BuildingManagerV2(new RoadNetworkV2(), terrain, reused.Cost));
            Assert.True(economy.TryTerraform(reused, out _, out _));
            Assert.Equal(0, economy.Money);
            foreach (var edit in fullEdits)
                Assert.Equal(edit.NewHeight, terrain.Height(edit.VertexIndex));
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
