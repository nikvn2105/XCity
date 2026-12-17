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
        private float[] _softenA = Array.Empty<float>();
        private float[] _softenB = Array.Empty<float>();
        private ContinuousHeightmap _sampledTerrain;
        private int _sampledVersion;
        private Vec2[] _weightCenters = Array.Empty<Vec2>();
        private int _weightCenterCount;
        private float _weightRadius;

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
            int prefixCount = IsCurrentFor(terrain) && _weightRadius == radius ? _weightCenterCount : 0;
            var (oldMinX, oldMinZ, oldWidth, oldDepth) = (MinX, MinZ, Width, Depth);
            Clear();
            if (terrain == null || centers == null || centers.Count == 0 || !(radius > 0f))
                return false;

            int terrainVersion = terrain.Version;
            int centerCount = centers.Count;
            // A single-point preview rasterizes a dab that is absent from the drag's segment sequence.
            if (prefixCount > centerCount || (prefixCount == 1 && centerCount > 1))
                prefixCount = 0;

            float spacing = terrain.VertexSpacing;
            int res = terrain.VertexResolution;
            int maxCoord = res - 1;
            VertexResolution = res;
            Spacing = spacing;

            float minWorldX = float.PositiveInfinity, maxWorldX = float.NegativeInfinity;
            float minWorldZ = float.PositiveInfinity, maxWorldZ = float.NegativeInfinity;
            for (int i = 0; i < centerCount; i++)
            {
                Vec2 c = centers[i];
                if (i < prefixCount && (c.X != _weightCenters[i].X || c.Z != _weightCenters[i].Z))
                    prefixCount = 0;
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
            int count = width * depth;
            EnsureCapacity(count);
            int firstSegment = centerCount == 1 ? 0 : 1;
            int xOffset = oldMinX - minX, zOffset = oldMinZ - minZ;
            if (prefixCount > 0 && xOffset >= 0 && zOffset >= 0 &&
                xOffset + oldWidth <= width && zOffset + oldDepth <= depth)
            {
                firstSegment = prefixCount;
                if (oldWidth != width || oldDepth != depth)
                {
                    // Move rows backwards because growing the patch can only move their indices forward.
                    int end = count;
                    for (int x = oldWidth - 1; x >= 0; x--)
                    {
                        int row = (xOffset + x) * depth + zOffset;
                        Array.Copy(_weights, x * oldDepth, _weights, row, oldDepth);
                        Array.Clear(_weights, row + oldDepth, end - row - oldDepth);
                        end = row;
                    }
                    Array.Clear(_weights, 0, end);
                }
            }
            else
            {
                Array.Clear(_weights, 0, count);
            }

            if (_weightCenters.Length < centerCount)
                Array.Resize(ref _weightCenters, Math.Max(centerCount, Math.Max(128, _weightCenters.Length * 2)));
            float radiusSq = radius * radius;
            float coreRadius = .6f * radius;
            float coreRadiusSq = coreRadius * coreRadius;
            float invFeatherWidth = 1f / (radius - coreRadius);
            Vec2 start = centers[Math.Max(0, firstSegment - 1)];
            _weightCenters[0] = centers[0];
            // A click is a zero-length segment. Each drag segment contributes its capsule to the stroke.
            for (int i = firstSegment; i < centerCount; i++)
            {
                Vec2 end = centers[i];
                _weightCenters[i] = end;
                Vec2 segment = end - start;
                float lengthSq = segment.LengthSq;
                int cx0 = Math.Max(minX, (int)MathF.Ceiling((MathF.Min(start.X, end.X) - radius) / spacing));
                int cx1 = Math.Min(maxX, (int)MathF.Floor((MathF.Max(start.X, end.X) + radius) / spacing));
                int cz0 = Math.Max(minZ, (int)MathF.Ceiling((MathF.Min(start.Z, end.Z) - radius) / spacing));
                int cz1 = Math.Min(maxZ, (int)MathF.Floor((MathF.Max(start.Z, end.Z) + radius) / spacing));

                for (int x = cx0; x <= cx1; x++)
                {
                    float dx = x * spacing - start.X;
                    int rowOffset = (x - minX) * depth;
                    for (int z = cz0; z <= cz1; z++)
                    {
                        int li = rowOffset + z - minZ;
                        if (_weights[li] >= 1f) continue;

                        float dz = z * spacing - start.Z;
                        float along = lengthSq > 0f
                            ? Math.Clamp((dx * segment.X + dz * segment.Z) / lengthSq, 0f, 1f)
                            : 0f;
                        float offsetX = dx - along * segment.X;
                        float offsetZ = dz - along * segment.Z;
                        float distSq = offsetX * offsetX + offsetZ * offsetZ;
                        if (distSq >= radiusSq) continue;

                        float t = distSq <= coreRadiusSq ? 1f : (radius - MathF.Sqrt(distSq)) * invFeatherWidth;
                        float weight = t * t * (3f - 2f * t);
                        _weights[li] = MathF.Max(_weights[li], weight);
                    }
                }
                start = end;
            }

            for (int lx = 0; lx < width; lx++)
            for (int lz = 0; lz < depth; lz++)
                _oldHeights[LocalIndex(lx, lz)] = terrain.Height((minX + lx) * res + minZ + lz);
            float[] softened = mode == TerrainTerraformMode.Soften ? SoftenPatch() : null;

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
                double xAreaWeight = gx == 0 || gx == maxCoord ? .5 : 1;

                for (int lz = 0; lz < depth; lz++)
                {
                    int gz = minZ + lz;
                    int li = rowOffset + lz;
                    float oldH = _oldHeights[li];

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
                            predicted = BlendHeight(oldH, softened[li], w * strengthScale);
                            break;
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
                            predicted = BlendHeight(oldH, localTarget, w * strengthScale);
                            break;
                        }
                        default: // Level / Flatten
                            predicted = BlendHeight(oldH, targetHeight, w * strengthScale);
                            break;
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
            _weightCenterCount = centerCount;
            _weightRadius = radius;
            _sampledTerrain = terrain;
            _sampledVersion = terrainVersion;
            return true;
        }

        private static float BlendHeight(float oldHeight, float target, float amount) =>
            amount >= 1f ? target : oldHeight + (target - oldHeight) * MathF.Max(0f, amount);

        private float[] SoftenPatch()
        {
            if (_softenA.Length < Width * Depth)
            {
                _softenA = new float[_oldHeights.Length];
                _softenB = new float[_oldHeights.Length];
            }

            float[] source = _oldHeights;
            float[] destination = _softenA;
            for (int pass = 0; pass < 3; pass++)
            {
                for (int x = 0; x < Width; x++)
                {
                    int row = x * Depth;
                    int prev = Math.Max(0, x - 1) * Depth;
                    int next = Math.Min(Width - 1, x + 1) * Depth;
                    for (int z = 0; z < Depth; z++)
                    {
                        int i = row + z;
                        if (_weights[i] <= 0f)
                        {
                            destination[i] = source[i];
                            continue;
                        }

                        // Gaussian kernel [1 2 1; 2 4 2; 1 2 1] / 16 with fixed heights beyond the brush.
                        int left = Math.Max(0, z - 1);
                        int right = Math.Min(Depth - 1, z + 1);
                        float corners = source[prev + left] + source[prev + right] + source[next + left] + source[next + right];
                        float sides = source[prev + z] + source[row + left] + source[row + right] + source[next + z];
                        destination[i] = (corners + 2f * sides + 4f * source[i]) / 16f;
                    }
                }
                source = destination;
                destination = destination == _softenA ? _softenB : _softenA;
            }
            return source;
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
        /// Samples predicted elevations using the same interpolation as the committed terrain.
        /// </summary>
        public float SamplePredictedHeight(ContinuousHeightmap terrain, float worldX, float worldZ) =>
            terrain == null ? 0f : terrain.SampleHeight(worldX, worldZ, IsCurrentFor(terrain) ? this : null);

        internal float PredictedVertex(ContinuousHeightmap terrain, int index)
        {
            int x = index / VertexResolution - MinX, z = index % VertexResolution - MinZ;
            return (uint)x < (uint)Width && (uint)z < (uint)Depth
                ? _predictedHeights[LocalIndex(x, z)] : terrain.Height(index);
        }

        internal void EnsureCapacity(int required)
        {
            if (_weights.Length >= required) return;
            int next = Math.Max(required, _weights.Length == 0 ? 256 : _weights.Length * 2);
            Array.Resize(ref _weights, next);
            _oldHeights = new float[next];
            _predictedHeights = new float[next];
            _deltas = new float[next];
        }
    }
}
