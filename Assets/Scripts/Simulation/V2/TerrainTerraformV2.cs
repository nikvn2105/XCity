using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum TerrainTerraformMode
    {
        Raise,
        Lower,
        Level,
        Slope,
        Soften
    }

    internal static class TerrainToolRules
    {
        internal const float LevelStep = .5f;

        internal static float SampleTargetHeight(ContinuousHeightmap terrain, Vec2 point) =>
            terrain.SampleHeight(point.X, point.Z);

        internal static float AdjustLevelTarget(float target, int steps) => target + steps * LevelStep;

        internal static float SlopePercent(float heightDifference, float horizontalDistance) =>
            horizontalDistance > .01f ? 100f * heightDifference / horizontalDistance : 0f;

        internal static int Cost(double volumeM3) =>
            (int)Math.Min(int.MaxValue, Math.Ceiling(volumeM3 * CityBuildRules.TerraformCostPerCubicMeter));
    }

    /// <summary>
    /// Reusable, zero-allocation (after warmup) dry-run sampler for terrain tool edits.
    /// Computes exact predicted post-edit heights over the affected heightmap patch
    /// without mutating the live <see cref="ContinuousHeightmap"/>.
    /// </summary>
    public sealed class TerrainTerraformPreviewBuffer
    {
        private float[] _weights = Array.Empty<float>();
        private float[] _oldHeights = Array.Empty<float>();
        private float[] _predictedHeights = Array.Empty<float>();
        private float[] _deltas = Array.Empty<float>();
        private ContinuousHeightmap _sampledTerrain;
        private int _sampledVersion;

        public int MinX { get; private set; }
        public int MaxX { get; private set; }
        public int MinZ { get; private set; }
        public int MaxZ { get; private set; }
        public int Width { get; private set; }
        public int Depth { get; private set; }
        public int VertexResolution { get; private set; }
        public float Spacing { get; private set; }
        public float MaxAbsDelta { get; private set; }
        public bool HasRaised { get; private set; }
        public bool HasLowered { get; private set; }
        public bool HasChanges { get; private set; }
        public bool IsValidPatch => Width >= 2 && Depth >= 2;
        public double EarthworkVolumeM3 { get; private set; }
        public int Cost => TerrainToolRules.Cost(EarthworkVolumeM3);

        internal bool IsCurrentFor(ContinuousHeightmap terrain) =>
            _sampledTerrain == terrain && terrain != null && _sampledVersion == terrain.Version;

        public float[] Weights => _weights;
        public float[] OldHeights => _oldHeights;
        public float[] PredictedHeights => _predictedHeights;
        public float[] Deltas => _deltas;

        public int LocalIndex(int lx, int lz) => lx * Depth + lz;

        public void Clear()
        {
            MinX = MaxX = MinZ = MaxZ = 0;
            Width = Depth = 0;
            MaxAbsDelta = 0f;
            HasRaised = false;
            HasLowered = false;
            HasChanges = false;
            EarthworkVolumeM3 = 0;
            _sampledTerrain = null;
        }

        /// <summary>
        /// Samples predicted heights for a terrain brush/slope operation without modifying <paramref name="terrain"/>.
        /// </summary>
        public bool ComputePreview(
            ContinuousHeightmap terrain,
            IReadOnlyList<Vec2> centers,
            float radius,
            TerrainTerraformMode mode,
            float targetHeight,
            float strengthScale = 1f)
        {
            Clear();
            if (terrain == null || centers == null || centers.Count == 0 || !(radius > 0f))
                return false;

            float spacing = terrain.VertexSpacing;
            int res = terrain.VertexResolution;
            int maxCoord = res - 1;
            VertexResolution = res;
            Spacing = spacing;

            float minWorldX = float.PositiveInfinity, maxWorldX = float.NegativeInfinity;
            float minWorldZ = float.PositiveInfinity, maxWorldZ = float.NegativeInfinity;
            for (int i = 0; i < centers.Count; i++)
            {
                Vec2 c = centers[i];
                if (c.X < minWorldX) minWorldX = c.X;
                if (c.X > maxWorldX) maxWorldX = c.X;
                if (c.Z < minWorldZ) minWorldZ = c.Z;
                if (c.Z > maxWorldZ) maxWorldZ = c.Z;
            }

            // Include a 1-vertex skirt around affected vertices so the 3D ghost surface blends cleanly into surrounding ground.
            int minX = Math.Max(0, (int)MathF.Floor((minWorldX - radius) / spacing));
            int maxX = Math.Min(maxCoord, (int)MathF.Ceiling((maxWorldX + radius) / spacing));
            int minZ = Math.Max(0, (int)MathF.Floor((minWorldZ - radius) / spacing));
            int maxZ = Math.Min(maxCoord, (int)MathF.Ceiling((maxWorldZ + radius) / spacing));

            int width = maxX - minX + 1;
            int depth = maxZ - minZ + 1;
            if (width < 2 || depth < 2)
                return false;

            MinX = minX;
            MaxX = maxX;
            MinZ = minZ;
            MaxZ = maxZ;
            Width = width;
            Depth = depth;
            _sampledTerrain = terrain;
            _sampledVersion = terrain.Version;

            int count = width * depth;
            EnsureCapacity(count);
            Array.Clear(_weights, 0, count);

            float invRadius = 1f / radius;
            for (int cIdx = 0; cIdx < centers.Count; cIdx++)
            {
                Vec2 center = centers[cIdx];
                int cx0 = Math.Max(minX, (int)MathF.Ceiling((center.X - radius) / spacing));
                int cx1 = Math.Min(maxX, (int)MathF.Floor((center.X + radius) / spacing));
                int cz0 = Math.Max(minZ, (int)MathF.Ceiling((center.Z - radius) / spacing));
                int cz1 = Math.Min(maxZ, (int)MathF.Floor((center.Z + radius) / spacing));

                for (int x = cx0; x <= cx1; x++)
                {
                    float dx = x * spacing - center.X;
                    int rowOffset = (x - minX) * depth;
                    for (int z = cz0; z <= cz1; z++)
                    {
                        float dz = z * spacing - center.Z;
                        float dist = MathF.Sqrt(dx * dx + dz * dz);
                        float weight = 1f - dist * invRadius;
                        if (weight > 0f)
                        {
                            int li = rowOffset + (z - minZ);
                            if (weight > _weights[li])
                                _weights[li] = weight;
                        }
                    }
                }
            }

            // Slope endpoints (used when mode == Slope and we have a non-degenerate segment).
            bool hasSlopeSegment = false;
            Vec2 slopeStart = default;
            Vec2 slopeDelta = default;
            float slopeLenSq = 0f;
            float slopeStartY = targetHeight;
            float slopeEndY = targetHeight;
            if (mode == TerrainTerraformMode.Slope && centers.Count >= 2)
            {
                slopeStart = centers[0];
                Vec2 slopeEnd = centers[centers.Count - 1];
                slopeDelta = slopeEnd - slopeStart;
                slopeLenSq = slopeDelta.LengthSq;
                if (slopeLenSq > 1e-4f)
                {
                    hasSlopeSegment = true;
                    slopeEndY = TerrainToolRules.SampleTargetHeight(terrain, slopeEnd);
                }
            }

            float maxAbsDelta = 0f;
            bool hasRaised = false;
            bool hasLowered = false;
            bool hasChanges = false;
            double volume = 0;

            for (int lx = 0; lx < width; lx++)
            {
                int gx = minX + lx;
                float wx = gx * spacing;
                int rowOffset = lx * depth;
                int terrainRow = gx * res;
                double xAreaWeight = gx == 0 || gx == maxCoord ? .5 : 1;

                for (int lz = 0; lz < depth; lz++)
                {
                    int gz = minZ + lz;
                    int li = rowOffset + lz;
                    int vIdx = terrainRow + gz;
                    float oldH = terrain.Height(vIdx);
                    _oldHeights[li] = oldH;

                    float w = _weights[li];
                    if (w <= 0f)
                    {
                        _predictedHeights[li] = oldH;
                        _deltas[li] = 0f;
                        continue;
                    }

                    float predicted;
                    switch (mode)
                    {
                        case TerrainTerraformMode.Raise:
                            predicted = oldH + w * strengthScale;
                            break;
                        case TerrainTerraformMode.Lower:
                            predicted = oldH - w * strengthScale;
                            break;
                        case TerrainTerraformMode.Soften:
                        {
                            float wz = gz * spacing;
                            float avg = 0.25f * (
                                terrain.SampleHeight(wx - spacing, wz) +
                                terrain.SampleHeight(wx + spacing, wz) +
                                terrain.SampleHeight(wx, wz - spacing) +
                                terrain.SampleHeight(wx, wz + spacing));
                            float t = Math.Clamp(w * strengthScale, 0f, 1f);
                            predicted = oldH + (avg - oldH) * t;
                            break;
                        }
                        case TerrainTerraformMode.Slope:
                        {
                            float localTarget = targetHeight;
                            if (hasSlopeSegment)
                            {
                                float wz = gz * spacing;
                                float proj = ((wx - slopeStart.X) * slopeDelta.X + (wz - slopeStart.Z) * slopeDelta.Z) / slopeLenSq;
                                float rampT = Math.Clamp(proj, 0f, 1f);
                                localTarget = slopeStartY + (slopeEndY - slopeStartY) * rampT;
                            }
                            float t = Math.Clamp(w * strengthScale, 0f, 1f);
                            predicted = oldH + (localTarget - oldH) * t;
                            break;
                        }
                        default: // Level / Flatten
                        {
                            float t = Math.Clamp(w * strengthScale, 0f, 1f);
                            predicted = oldH + (targetHeight - oldH) * t;
                            break;
                        }
                    }

                    _predictedHeights[li] = predicted;
                    float delta = predicted - oldH;
                    _deltas[li] = delta;

                    if (delta != 0f)
                    {
                        hasChanges = true;
                        float absD = MathF.Abs(delta);
                        // A boundary vertex covers half a cell in that direction.
                        double zAreaWeight = gz == 0 || gz == maxCoord ? .5 : 1;
                        volume += absD * xAreaWeight * zAreaWeight;
                        if (absD > maxAbsDelta) maxAbsDelta = absD;
                        if (delta > 0f) hasRaised = true;
                        else hasLowered = true;
                    }
                }
            }

            MaxAbsDelta = maxAbsDelta;
            HasRaised = hasRaised;
            HasLowered = hasLowered;
            HasChanges = hasChanges;
            EarthworkVolumeM3 = volume * spacing * spacing;
            return true;
        }

        /// <summary>
        /// Writes all non-zero vertex edits from the last <see cref="ComputePreview"/> call into <paramref name="outEdits"/>.
        /// </summary>
        public void BuildEdits(List<HeightEdit> outEdits)
        {
            outEdits.Clear();
            if (!HasChanges || Width <= 0 || Depth <= 0) return;

            int res = VertexResolution;
            for (int lx = 0; lx < Width; lx++)
            {
                int gx = MinX + lx;
                int rowOffset = lx * Depth;
                int terrainRow = gx * res;
                for (int lz = 0; lz < Depth; lz++)
                {
                    int li = rowOffset + lz;
                    float oldH = _oldHeights[li];
                    float newH = _predictedHeights[li];
                    if (newH != oldH)
                        outEdits.Add(new HeightEdit(terrainRow + MinZ + lz, oldH, newH));
                }
            }
        }

        /// <summary>
        /// Samples the predicted post-edit terrain height at any world position using bilinear interpolation
        /// inside the preview patch, falling back to <see cref="ContinuousHeightmap.SampleHeight"/> outside.
        /// </summary>
        public float SamplePredictedHeight(ContinuousHeightmap terrain, float worldX, float worldZ)
        {
            if (Width < 2 || Depth < 2 || !(Spacing > 0f))
                return terrain != null ? terrain.SampleHeight(worldX, worldZ) : 0f;

            float gx = worldX / Spacing - MinX;
            float gz = worldZ / Spacing - MinZ;
            if (gx < 0f || gz < 0f || gx > Width - 1 || gz > Depth - 1)
                return terrain != null ? terrain.SampleHeight(worldX, worldZ) : 0f;

            int x0 = Math.Min((int)gx, Width - 2);
            int z0 = Math.Min((int)gz, Depth - 2);
            float tx = gx - x0;
            float tz = gz - z0;

            int i00 = x0 * Depth + z0;
            int i10 = (x0 + 1) * Depth + z0;
            float h00 = _predictedHeights[i00];
            float h01 = _predictedHeights[i00 + 1];
            float h10 = _predictedHeights[i10];
            float h11 = _predictedHeights[i10 + 1];

            float h0 = h00 + (h10 - h00) * tx;
            float h1 = h01 + (h11 - h01) * tx;
            return h0 + (h1 - h0) * tz;
        }

        private void EnsureCapacity(int required)
        {
            if (_weights.Length >= required) return;
            int next = Math.Max(required, _weights.Length == 0 ? 256 : _weights.Length * 2);
            _weights = new float[next];
            _oldHeights = new float[next];
            _predictedHeights = new float[next];
            _deltas = new float[next];
        }
    }
}
