using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public readonly struct HeightEdit
    {
        public readonly int VertexIndex;
        public readonly float OldHeight, NewHeight;
        public HeightEdit(int vertexIndex, float oldHeight, float newHeight) =>
            (VertexIndex, OldHeight, NewHeight) = (vertexIndex, oldHeight, newHeight);
    }

    // Own the edits so the tool can immediately reuse its scratch list.
    public sealed class TerrainPatchDiff
    {
        private readonly HeightEdit[] _edits;
        private readonly int _lastIndex = -1;

        public TerrainPatchDiff(List<HeightEdit> edits)
        {
            _edits = edits.ToArray();
            foreach (var edit in _edits)
            {
                if (edit.VertexIndex < 0) throw new ArgumentOutOfRangeException(nameof(edits));
                _lastIndex = Math.Max(_lastIndex, edit.VertexIndex);
            }
        }

        private void CheckSize(ContinuousHeightmap terrain)
        {
            if (_lastIndex >= terrain.VertexResolution * terrain.VertexResolution)
                throw new ArgumentException("Terrain does not contain every vertex in this patch.", nameof(terrain));
        }

        internal bool Matches(ContinuousHeightmap terrain, bool applied)
        {
            foreach (var edit in _edits)
                if (terrain.Height(edit.VertexIndex) != (applied ? edit.NewHeight : edit.OldHeight)) return false;
            return true;
        }

        public void Apply(ContinuousHeightmap terrain)
        {
            CheckSize(terrain);
            foreach (var e in _edits) terrain.SetHeight(e.VertexIndex, e.NewHeight);
        }
        public void Revert(ContinuousHeightmap terrain)
        {
            CheckSize(terrain);
            for (int i = _edits.Length - 1; i >= 0; i--)
                terrain.SetHeight(_edits[i].VertexIndex, _edits[i].OldHeight);
        }
    }

    [Serializable]
    public struct WaterSourceV2
    {
        public float X, Z, Elevation, Radius;
        public WaterSourceV2(float x, float z, float elevation, float radius)
        {
            X = x; Z = z; Elevation = elevation; Radius = radius;
        }
    }

    public sealed class ContinuousHeightmap
    {
        private readonly float[] _baseHeights, _editedHeights;
        private readonly List<WaterSourceV2> _waterSources = new List<WaterSourceV2>();
        private float[] _localWaterHeights;
        private int[] _waterBfsQueue;
        private byte[] _waterBfsVisited;
        public int WaterVersion { get; private set; }
        public IReadOnlyList<WaterSourceV2> WaterSources => _waterSources;
        private readonly WaterKind[] _waterKinds;
        private byte[] _riverDistance;
        private readonly byte[] _sand;
        public int VertexResolution { get; }
        public float VertexSpacing { get; }
        public float WorldSize => (VertexResolution - 1) * VertexSpacing;
        internal const int ContinuousTerrainRevision = 1;
        internal int TerrainRevision { get; private set; }
        internal MapSpec SourceMap { get; private set; }
        internal bool UsesMapGenerator { get; private set; }
        public Vec2 StartPosition { get; private set; }

        public ContinuousHeightmap(int vertexResolution = 513, float vertexSpacing = 4f)
        {
            if (vertexResolution < 2) throw new ArgumentOutOfRangeException(nameof(vertexResolution));
            if (!(vertexSpacing > 0) || float.IsInfinity(vertexSpacing * (vertexResolution - 1)))
                throw new ArgumentOutOfRangeException(nameof(vertexSpacing));
            VertexResolution = vertexResolution;
            VertexSpacing = vertexSpacing;
            int count = checked(vertexResolution * vertexResolution);
            _baseHeights = new float[count];
            _editedHeights = new float[count];
            _waterKinds = new WaterKind[count];
            _sand = new byte[count];
        }

        public static ContinuousHeightmap FromMapSpec(MapSpec spec)
        {
            var map = CreateBaseTerrain(spec);
            if (spec.GeneratorVersion == 0 && spec.WideBeaches) map.PreparePortFrontages();
            map.RebuildSand();
            return map;
        }

        internal static ContinuousHeightmap CreateBaseTerrain(MapSpec spec)
        {
            if (spec.GeneratorVersion == RealTerrainCatalog.Revision) return CreateRealTerrain(spec);
            if (spec.GeneratorVersion != 0) throw new ArgumentException("Unknown terrain generator version.", nameof(spec));
            var cells = MapGenerator.GenerateContinuous(spec, out var start, out var water);
            const int size = MapGenerator.Size;
            var map = new ContinuousHeightmap(size + 1) { UsesMapGenerator = true, TerrainRevision = ContinuousTerrainRevision, SourceMap = spec };
            map.StartPosition = new Vec2(start.X + .5f, start.Z + .5f) * map.VertexSpacing;
            for (int x = 0; x <= size; x++)
                for (int z = 0; z <= size; z++)
                {
                    float height = 0, lowest = float.PositiveInfinity;
                    int count = 0;
                    var kind = WaterKind.Land;
                    for (int cx = Math.Max(0, x - 1); cx <= Math.Min(size - 1, x); cx++)
                        for (int cz = Math.Max(0, z - 1); cz <= Math.Min(size - 1, z); cz++)
                        {
                            int cell = cx * size + cz;
                            height += cells[cell];
                            count++;
                            // Preserve banks shared with water. At a confluence use the deepest wet cell.
                            if (water[cell] != WaterKind.Land && cells[cell] < lowest)
                            {
                                lowest = cells[cell];
                                kind = water[cell];
                            }
                        }
                    int i = x * map.VertexResolution + z;
                    map._baseHeights[i] = map._editedHeights[i] = height / count;
                    map._waterKinds[i] = kind;
                }
            map.BuildRiverDistances();
            return map;
        }

        private static ContinuousHeightmap CreateRealTerrain(MapSpec spec)
        {
            var catalog = RealTerrainCatalog.Installed ??
                throw new InvalidOperationException("Real terrain catalog has not been installed.");
            var placement = catalog.Select(spec);
            var map = new ContinuousHeightmap(MapGenerator.Size + 1)
            {
                UsesMapGenerator = true,
                TerrainRevision = RealTerrainCatalog.Revision,
                SourceMap = spec,
                _realTerrain = placement,
                StartPosition = placement.Start
            };
            int resolution = map.VertexResolution;
            for (int x = 0; x < resolution; x++)
                for (int z = 0; z < resolution; z++)
                {
                    int index = x * resolution + z;
                    map._baseHeights[index] = map._editedHeights[index] = placement.Sample(x, z, out map._waterKinds[index]);
                }
            map.BuildRiverDistances();
            return map;
        }

        private RealTerrainCatalog.Placement _realTerrain;
        private MapResourcesV2 _resources;
        internal MapResourcesV2 Resources => TerrainRevision == RealTerrainCatalog.Revision ? _resources ??= new MapResourcesV2(this) : null;

        internal float NaturalHeight(Vec2 world) => _realTerrain.Sample(world, out _, out _);
        internal TerrainClimate Climate => _realTerrain.Climate;
        internal string TerrainTileId => _realTerrain.TileId;

        internal void SampleSurfaceCover(Vec2 world, out float vegetation, out float snow) =>
            _realTerrain.SurfaceCover(world, out vegetation, out snow);

        internal byte SampleLandCover(Vec2 world) => _realTerrain.LandCover(world);

        internal float SampleSurroundings(float x, float z, out WaterKind water, out bool inSource)
        {
            float edgeX = Math.Clamp(x, 0, WorldSize), edgeZ = Math.Clamp(z, 0, WorldSize);
            var edge = new Vec2(edgeX, edgeZ);
            var point = new Vec2(x, z);
            float reach = (point - edge).Length;
            if (TerrainRevision != RealTerrainCatalog.Revision)
            {
                inSource = false;
                water = MapGenerator.BackdropLand(SourceMap, z / 4) > .5f ? WaterKind.River : WaterKind.Sea;
                return reach == 0 ? SampleHeight(x, z) :
                    MapGenerator.OutsideHeight(SourceMap, x, z, SampleHeight(edgeX, edgeZ));
            }

            float natural = _realTerrain.Sample(point, out water, out inSource);
            // Fade any playable terrain edits at the seam into the unedited source tile.
            if (reach < 32f)
            {
                float difference = SampleHeight(edgeX, edgeZ) - _realTerrain.Sample(edge, out _, out _);
                natural += difference * (1f - reach / 32f);
            }
            return natural;
        }

        private const int FloodplainReach = 16;

        // Manhattan distance on the texture/mesh grid is sufficient for a soft biome boundary.
        // Cache the natural floodplain so chunk rebuilds and map previews share the same field.
        private void BuildRiverDistances()
        {
            int n = VertexResolution;
            _riverDistance = new byte[n * n];
            for (int x = 0; x < n; x++)
            for (int z = 0; z < n; z++)
            {
                int i = x * n + z;
                int distance = _waterKinds[i] == WaterKind.River ? 0 : FloodplainReach;
                if (x > 0) distance = Math.Min(distance, _riverDistance[i - n] + 1);
                if (z > 0) distance = Math.Min(distance, _riverDistance[i - 1] + 1);
                _riverDistance[i] = (byte)distance;
            }
            for (int x = n - 1; x >= 0; x--)
            for (int z = n - 1; z >= 0; z--)
            {
                int i = x * n + z;
                int distance = _riverDistance[i];
                if (x < n - 1) distance = Math.Min(distance, _riverDistance[i + n] + 1);
                if (z < n - 1) distance = Math.Min(distance, _riverDistance[i + 1] + 1);
                _riverDistance[i] = (byte)distance;
            }
        }

        internal float FloodplainMoisture(int index) =>
            _riverDistance == null ? 0 : 1 - _riverDistance[index] / (float)FloodplainReach;

        internal float FarmlandSuitability(int index, float height, float slope)
        {
            if (height < .35f || height > 12f || slope >= ZoneStripSystem.MaxSlope || VertexSandCoverage(index) > 96) return 0;
            float level = 1 - slope / ZoneStripSystem.MaxSlope;
            return level * (.28f + .72f * FloodplainMoisture(index));
        }

        internal float FarmSuitabilityAt(Vec2 point)
        {
            int n = VertexResolution;
            int x = Math.Clamp((int)MathF.Round(point.X / VertexSpacing), 0, n - 1);
            int z = Math.Clamp((int)MathF.Round(point.Z / VertexSpacing), 0, n - 1);
            return FarmlandSuitability(x * n + z, SampleHeight(point.X, point.Z), SampleSlope(point.X, point.Z));
        }

        internal float FarmSuitability(in Obb2D box, Vec2[] polygon = null)
        {
            Span<Vec2> corners = stackalloc Vec2[4];
            box.GetCorners(corners);
            float total = 0;
            int count = 0;
            for (int i = 0; i <= corners.Length; i++)
            {
                var point = i == 4 ? box.Center : Vec2.Lerp(box.Center, corners[i], .65f);
                if (polygon != null && !Geometry2D.PointInPolygon(point, polygon)) continue;
                total += FarmSuitabilityAt(point);
                count++;
            }
            if (count == 0 && polygon != null && polygon.Length > 0) return FarmSuitabilityAt(polygon[0]);
            return count > 0 ? total / count : 0;
        }

        internal const float MaximumBeachDistance = 24f;
        internal const float MaximumBeachGrade = .25f;

        internal void RebuildSand()
        {
            if (!UsesMapGenerator) return;
            Array.Clear(_sand, 0, _sand.Length);
            int n = VertexResolution;
            int radius = (int)(MaximumBeachDistance / VertexSpacing);
            for (int x = 0; x < n; x++)
                for (int z = 0; z < n; z++)
                {
                    int sea = x * n + z;
                    if (_waterKinds[sea] != WaterKind.Sea || Height(sea) >= 0 || Height(sea) < -.75f) continue;
                    for (int dx = Math.Max(-radius, -x); dx <= Math.Min(radius, n - 1 - x); dx++)
                        for (int dz = Math.Max(-radius, -z); dz <= Math.Min(radius, n - 1 - z); dz++)
                        {
                            int land = (x + dx) * n + z + dz;
                            if (Height(land) < 0 || _waterKinds[land] is WaterKind.River or WaterKind.Lake) continue;
                            float distance = MathF.Sqrt(dx * dx + dz * dz) * VertexSpacing;
                            byte coverage = (byte)(255 * Math.Clamp((MaximumBeachDistance - distance) / 12f, 0, 1));
                            _sand[land] = Math.Max(_sand[land], coverage);
                        }
                }

            // Use edge grades too: the interpolator can have a horizontal tangent at a cliff lip.
            float rise = MaximumBeachGrade * VertexSpacing;
            Span<int> coverageCounts = stackalloc int[256];
            coverageCounts.Clear();
            int landCount = 0, sandCount = 0;
            for (int x = 0; x < n; x++)
                for (int z = 0; z < n; z++)
                {
                    int i = x * n + z;
                    if (Height(i) >= 0) landCount++;
                    if (_sand[i] == 0) continue;
                    float h = Height(i);
                    if ((x > 0 && Math.Abs(h - Height(i - n)) > rise) ||
                        (x + 1 < n && Math.Abs(h - Height(i + n)) > rise) ||
                        (z > 0 && Math.Abs(h - Height(i - 1)) > rise) ||
                        (z + 1 < n && Math.Abs(h - Height(i + 1)) > rise) ||
                        SampleSlope(x * VertexSpacing, z * VertexSpacing) > MaximumBeachGrade)
                        _sand[i] = 0;
                    else
                    {
                        coverageCounts[_sand[i]]++;
                        sandCount++;
                    }
                }

            // On highly indented coasts, narrow all beaches equally until the land cap fits.
            int limit = landCount * 15 / 100;
            int cutoff = 0;
            while (sandCount > limit) sandCount -= coverageCounts[++cutoff];
            if (cutoff == 0) return;
            for (int i = 0; i < _sand.Length; i++)
                if (_sand[i] != 0)
                    _sand[i] = (byte)(Math.Max(0, _sand[i] - cutoff) * 255 / (256 - cutoff));
        }

        private void PreparePortFrontages()
        {
            const int halfWidth = 9;
            const int apron = 8; // 24 m cargo terminal plus approach grading.
            const int basin = 4;
            const float quayHeight = 2;
            int n = VertexResolution;
            int previousX = -n, previousZ = -n;
            // Store the two local grades as ordinary terrain edits, so legacy saves keep their base coast.
            for (int port = 0; port < 2; port++)
            {
                int best = -1, bestAcross = 0, bestOutward = 0;
                float bestCost = float.PositiveInfinity;
                for (int x = halfWidth; x < n - halfWidth; x++)
                    for (int z = halfWidth; z < n - halfWidth; z++)
                    {
                        int i = x * n + z;
                        if (Height(i) < 0 || Math.Abs(x - previousX) + Math.Abs(z - previousZ) < 55 ||
                            (Math.Abs(x * VertexSpacing - StartPosition.X) < 120 &&
                             Math.Abs(z * VertexSpacing - StartPosition.Z) < 120)) continue;
                        for (int side = 0; side < 4; side++)
                        {
                            int outward = side == 0 ? n : side == 1 ? -n : side == 2 ? 1 : -1;
                            int across = side < 2 ? 1 : n;
                            if (Height(i + outward) >= 0 || _waterKinds[i + outward] != WaterKind.Sea) continue;
                            float cost = 0;
                            for (int a = -halfWidth; a <= halfWidth && cost < bestCost; a++)
                                for (int d = -apron; d <= basin; d++)
                                {
                                    int j = i + a * across + d * outward;
                                    float h = Height(j);
                                    if (_waterKinds[j] is WaterKind.Lake or WaterKind.River ||
                                        (d <= 0 && h < 0) ||
                                        (d > 2 && (h >= 0 || _waterKinds[j] != WaterKind.Sea)))
                                    {
                                        cost = float.PositiveInfinity;
                                        break;
                                    }
                                    cost += Math.Abs(h - (d <= 0 ? quayHeight : -MapGenerator.DeepSeaDepth));
                                }
                            if (cost >= bestCost) continue;
                            best = i;
                            bestCost = cost;
                            bestAcross = across;
                            bestOutward = outward;
                        }
                    }

                if (best < 0) break;
                previousX = best / n;
                previousZ = best % n;
                for (int a = -halfWidth; a <= halfWidth; a++)
                    for (int d = -apron; d <= basin; d++)
                        SetHeight(best + a * bestAcross + d * bestOutward,
                            d <= 0 ? quayHeight : -MapGenerator.DeepSeaDepth);
            }
        }

        internal float Height(int index) => _editedHeights[index];
        public int Version { get; private set; }
        public event Action<int> VertexChanged;

        internal Bounds2D HeightSampleBoundsAffectedBy(int index)
        {
            int n = VertexResolution;
            float x = index / n * VertexSpacing, z = index % n * VertexSpacing;
            // A cell uses its four corners and one neighboring vertex per corner tangent.
            return new Bounds2D(x, z, x, z).Expand(2f * VertexSpacing);
        }

        internal void SetHeight(int index, float value)
        {
            if (_editedHeights[index] == value) return;
            _editedHeights[index] = value;
            if (_waterSources.Count > 0) RebuildLocalWater();
            Version++;
            VertexChanged?.Invoke(index);
        }
        public WaterKind VertexWaterKind(int index)
        {
            var kind = _waterKinds[index];
            // A new quay can cut back up to two samples into the coast. Its saved dredging
            // still belongs to the sea when the original land/sea classification is restored.
            if (kind != WaterKind.Land || Height(index) != -MapGenerator.DeepSeaDepth || !UsesMapGenerator) return kind;
            int n = VertexResolution;
            int x = index / n, z = index % n;
            for (int direction = 0; direction < 4; direction++)
            {
                int dx = direction == 0 ? 1 : direction == 1 ? -1 : 0;
                int dz = direction == 2 ? 1 : direction == 3 ? -1 : 0;
                for (int step = 1; step <= 2; step++)
                {
                    int sx = x + dx * step, sz = z + dz * step;
                    if ((uint)sx >= n || (uint)sz >= n) break;
                    int sea = sx * n + sz;
                    if (Height(sea) >= 0) break;
                    if (_waterKinds[sea] == WaterKind.Sea) return WaterKind.Sea;
                }
            }
            return kind;
        }
        public byte VertexSandCoverage(int index) => _sand[index];

        public void ExtractHeightDeltas(List<HeightEdit> results)
        {
            results.Clear();
            for (int i = 0; i < _editedHeights.Length; i++)
                if (_editedHeights[i] != _baseHeights[i])
                    results.Add(new HeightEdit(i, _baseHeights[i], _editedHeights[i]));
        }

        // Shared minmod tangents stop at extrema. The two independent corner tangents are
        // bounded by their incident edges; the bicubic Bezier controls stay in the cell range.
        private float SampleVertex(int index, TerrainTerraformPreviewBuffer preview) =>
            preview == null ? Height(index) : preview.PredictedVertex(this, index);

        private float Tangent(int i, int stride, int coord, TerrainTerraformPreviewBuffer preview)
        {
            if (coord == 0 || coord == VertexResolution - 1) return 0;
            float center = SampleVertex(i, preview);
            float left = center - SampleVertex(i - stride, preview), right = SampleVertex(i + stride, preview) - center;
            return left > 0 ? Math.Max(0, Math.Min(left, right)) : Math.Min(0, Math.Max(left, right));
        }

        private static float Hermite(float a, float b, float da, float db, float t)
        {
            float u = 1 - t;
            if (t == 1f) return b;
            return a + (b - a) * (t * t * (3 - 2 * t)) + da * t * u * u - db * t * t * u;
        }

        public float SampleHeight(float worldX, float worldZ) => SampleHeight(worldX, worldZ, null);

        internal float SampleHeight(float worldX, float worldZ, TerrainTerraformPreviewBuffer preview)
        {
            int n = VertexResolution;
            float gx = Math.Clamp(worldX / VertexSpacing, 0, n - 1);
            float gz = Math.Clamp(worldZ / VertexSpacing, 0, n - 1);
            int x = Math.Min((int)gx, n - 2), z = Math.Min((int)gz, n - 2);
            int a = x * n + z, b = a + n;
            float u = gx - x, v = gz - z;
            float near = Hermite(SampleVertex(a, preview), SampleVertex(b, preview),
                Tangent(a, n, x, preview), Tangent(b, n, x + 1, preview), u);
            float far = Hermite(SampleVertex(a + 1, preview), SampleVertex(b + 1, preview),
                Tangent(a + 1, n, x, preview), Tangent(b + 1, n, x + 1, preview), u);
            float dzNear = Hermite(Tangent(a, 1, z, preview), Tangent(b, 1, z, preview), 0, 0, u);
            float dzFar = Hermite(Tangent(a + 1, 1, z + 1, preview), Tangent(b + 1, 1, z + 1, preview), 0, 0, u);
            return Hermite(near, far, dzNear, dzFar, v);
        }

        private Vec2 Gradient(float x, float z, TerrainTerraformPreviewBuffer preview = null)
        {
            x = Math.Clamp(x, 0, WorldSize);
            z = Math.Clamp(z, 0, WorldSize);
            float h = VertexSpacing / 64;
            return new Vec2(SampleHeight(x + h, z, preview) - SampleHeight(x - h, z, preview),
                SampleHeight(x, z + h, preview) - SampleHeight(x, z - h, preview)) / (2 * h);
        }
        public Vec3 SampleNormal(float worldX, float worldZ) => SampleNormal(worldX, worldZ, null);

        internal Vec3 SampleNormal(float worldX, float worldZ, TerrainTerraformPreviewBuffer preview)
        {
            var g = Gradient(worldX, worldZ, preview);
            return new Vec3(-g.X, 1, -g.Z).Normalized;
        }
        public float SampleSlope(float worldX, float worldZ) => Gradient(worldX, worldZ).Length;
        public int AddWaterSource(float x, float z, float elevation, float radius)
        {
            if (!float.IsFinite(x) || !float.IsFinite(z) || !float.IsFinite(elevation) || !float.IsFinite(radius) || radius < 4f)
                return -1;
            _waterSources.Add(new WaterSourceV2(Math.Clamp(x, 0f, WorldSize), Math.Clamp(z, 0f, WorldSize),
                elevation, Math.Clamp(radius, 4f, 160f)));
            RebuildLocalWater();
            return _waterSources.Count - 1;
        }

        public bool RemoveNearestWaterSource(float x, float z, float maxDistance, out WaterSourceV2 removed)
        {
            removed = default;
            int best = -1;
            float bestSq = maxDistance * maxDistance;
            for (int i = 0; i < _waterSources.Count; i++)
            {
                float dx = _waterSources[i].X - x;
                float dz = _waterSources[i].Z - z;
                float dSq = dx * dx + dz * dz;
                if (dSq <= bestSq) { bestSq = dSq; best = i; }
            }
            if (best < 0) return false;
            removed = _waterSources[best];
            _waterSources.RemoveAt(best);
            RebuildLocalWater();
            return true;
        }

        public void SetWaterSources(IReadOnlyList<WaterSourceV2> sources)
        {
            _waterSources.Clear();
            if (sources != null)
            {
                for (int i = 0; i < sources.Count; i++)
                {
                    var s = sources[i];
                    if (float.IsFinite(s.X) && float.IsFinite(s.Z) && float.IsFinite(s.Elevation) && s.Radius >= 4f)
                        _waterSources.Add(s);
                }
            }
            RebuildLocalWater();
        }

        public float LocalWaterHeightAtVertex(int index) =>
            _localWaterHeights != null && (uint)index < (uint)_localWaterHeights.Length ? _localWaterHeights[index] : float.NegativeInfinity;

        public void RebuildLocalWater()
        {
            WaterVersion++;
            if (_waterSources.Count == 0)
            {
                _localWaterHeights = null;
                return;
            }
            int n = VertexResolution;
            int count = n * n;
            if (_localWaterHeights == null || _localWaterHeights.Length != count) _localWaterHeights = new float[count];
            if (_waterBfsQueue == null || _waterBfsQueue.Length != count) _waterBfsQueue = new int[count];
            if (_waterBfsVisited == null || _waterBfsVisited.Length != count) _waterBfsVisited = new byte[count];
            for (int i = 0; i < count; i++) _localWaterHeights[i] = float.NegativeInfinity;

            for (int s = 0; s < _waterSources.Count; s++)
            {
                var src = _waterSources[s];
                int cx = Math.Clamp((int)MathF.Round(src.X / VertexSpacing), 0, n - 1);
                int cz = Math.Clamp((int)MathF.Round(src.Z / VertexSpacing), 0, n - 1);
                int seed = -1;
                if (_editedHeights[cx * n + cz] < src.Elevation)
                {
                    seed = cx * n + cz;
                }
                else
                {
                    for (int dx = -2; dx <= 2 && seed < 0; dx++)
                    for (int dz = -2; dz <= 2 && seed < 0; dz++)
                    {
                        int nx = cx + dx, nz = cz + dz;
                        if ((uint)nx < (uint)n && (uint)nz < (uint)n && _editedHeights[nx * n + nz] < src.Elevation)
                            seed = nx * n + nz;
                    }
                }
                if (seed < 0) continue;

                Array.Clear(_waterBfsVisited, 0, count);
                float rSq = src.Radius * src.Radius;
                int head = 0, tail = 0;
                _waterBfsQueue[tail++] = seed;
                _waterBfsVisited[seed] = 1;
                while (head < tail)
                {
                    int idx = _waterBfsQueue[head++];
                    if (src.Elevation > _localWaterHeights[idx]) _localWaterHeights[idx] = src.Elevation;
                    int x = idx / n, z = idx % n;
                    TryEnqueue(x - 1, z);
                    TryEnqueue(x + 1, z);
                    TryEnqueue(x, z - 1);
                    TryEnqueue(x, z + 1);
                }

                void TryEnqueue(int nx, int nz)
                {
                    if ((uint)nx >= (uint)n || (uint)nz >= (uint)n) return;
                    int ni = nx * n + nz;
                    if (_waterBfsVisited[ni] != 0 || _editedHeights[ni] >= src.Elevation) return;
                    float wx = nx * VertexSpacing - src.X;
                    float wz = nz * VertexSpacing - src.Z;
                    if (wx * wx + wz * wz > rSq) return;
                    _waterBfsVisited[ni] = 1;
                    _waterBfsQueue[tail++] = ni;
                }
            }
        }

        public float SampleWaterElevation(float worldX, float worldZ)
        {
            if (_localWaterHeights == null) return 0f;
            int n = VertexResolution;
            int x = Math.Clamp((int)MathF.Round(worldX / VertexSpacing), 0, n - 1);
            int z = Math.Clamp((int)MathF.Round(worldZ / VertexSpacing), 0, n - 1);
            float local = _localWaterHeights[x * n + z];
            return local > 0f ? local : 0f;
        }

        public bool IsLand(float worldX, float worldZ) => SampleHeight(worldX, worldZ) >= SampleWaterElevation(worldX, worldZ);
        public float WaterDepth(float worldX, float worldZ) => Math.Max(0f, SampleWaterElevation(worldX, worldZ) - SampleHeight(worldX, worldZ));
    }
}
