using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity.V2
{
    internal sealed class TerrainChunkRendererV2 : IDisposable
    {
        private readonly ContinuousHeightmap _map;
        private readonly Action<Bounds2D> _dirty;
        private readonly BuildingManagerV2 _buildings;
        private readonly List<EntityId> _lots = new List<EntityId>(8);
        private readonly byte[] _seaRim;
        private readonly int _divisions;
        private readonly Vertex[] _samples;

        internal struct Vertex
        {
            internal Vector3 Position, Normal;
            internal Color32 Tint;
        }
        // Midpoint of the grounded CS2-style grass tones in XCityVertexColor.shader, also used by the map preview.
        private static readonly Color32 Grass = new Color32(92, 114, 66, 255);
        private static readonly Color32 Sand = new Color32(174, 157, 119, 255);
        private static readonly Color32 WetSand = new Color32(128, 117, 91, 255);
        private static readonly Color32 Rock = new Color32(114, 116, 111, 255);
        private static readonly Color32 LowGrass = new Color32(95, 122, 69, 255);
        private static readonly Color32 HillGrass = new Color32(68, 93, 59, 255);
        private static readonly Color32 Alluvium = new Color32(124, 110, 74, 255);
        private static readonly Color32 Summit = new Color32(148, 150, 143, 255);
        private static readonly Color32 Riverbed = new Color32(42, 63, 64, 255);
        private static readonly Color32 Shoal = new Color32(78, 122, 104, 255);

        internal TerrainChunkRendererV2(ContinuousHeightmap map, Action<Bounds2D> dirty, BuildingManagerV2 buildings = null)
        {
            _map = map;
            _buildings = buildings;
            _dirty = dirty;
            _seaRim = new byte[map.VertexResolution * map.VertexResolution];
            _divisions = Mathf.Max(1, Mathf.CeilToInt(RoadRibbonRenderer.ChunkSize / map.VertexSpacing));
            _samples = new Vertex[(_divisions + 1) * (_divisions + 1)];
            _map.VertexChanged += InvalidateVertex;
        }

        public void Invalidate(Bounds2D bounds) => _dirty(bounds.Expand(_map.VertexSpacing * 2));
        public void Invalidate(IReadOnlyList<HeightEdit> edits)
        {
            foreach (var edit in edits) InvalidateVertex(edit.VertexIndex);
        }

        private void InvalidateVertex(int index)
        {
            int n = _map.VertexResolution;
            int ix = index / n, iz = index % n;
            for (int i = Mathf.Max(0, ix - 1); i <= Mathf.Min(n - 1, ix + 1); i++)
                for (int j = Mathf.Max(0, iz - 1); j <= Mathf.Min(n - 1, iz + 1); j++)
                    _seaRim[i * n + j] = 0;
            float x = ix * _map.VertexSpacing;
            float z = index % _map.VertexResolution * _map.VertexSpacing;
            Invalidate(new Bounds2D(x, z, x, z));
        }

        private int Index(float x, float z) => Index(_map, x, z);

        private static int Index(ContinuousHeightmap map, float x, float z)
        {
            int max = map.VertexResolution - 1;
            return Mathf.Clamp(Mathf.RoundToInt(x / map.VertexSpacing), 0, max) * map.VertexResolution
                + Mathf.Clamp(Mathf.RoundToInt(z / map.VertexSpacing), 0, max);
        }

        internal void Build(int x, int z, ChunkDetail detail, RibbonChunkPages pages, RoadNetworkV2 network)
        {
            // Keep boundary samples identical across levels. Terrain triangles and water clipping
            // share a diagonal, so shorelines meet the height field even after undo or grading.
            const int size = RoadRibbonRenderer.ChunkSize;
            float x0 = x * size, z0 = z * size;
            float x1 = Mathf.Min(x0 + size, _map.WorldSize), z1 = Mathf.Min(z0 + size, _map.WorldSize);
            if (detail == ChunkDetail.Far && TryBuildFar(x0, z0, x1, z1, pages)) return;

            int stride = _divisions + 1;
            for (int i = 0; i < stride; i++)
                for (int j = 0; j < stride; j++)
                    _samples[i * stride + j] = Sample(Mathf.Lerp(x0, x1, i / (float)_divisions),
                        Mathf.Lerp(z0, z1, j / (float)_divisions));
            for (int i = 0; i < _divisions; i++)
                for (int j = 0; j < _divisions; j++)
                {
                    int at = i * stride + j;
                    var a = _samples[at]; var b = _samples[at + 1];
                    var c = _samples[at + stride + 1]; var d = _samples[at + stride];
                    var mesh = pages.Reserve(4);
                    mesh.WetSurface = false;
                    mesh.AddQuadColors(a.Position, b.Position, c.Position, d.Position, a.Tint, b.Tint, c.Tint, d.Tint,
                        Vector3.up, BuildingSurface.Terrain, normals: (a.Normal, b.Normal, c.Normal, d.Normal));
                    if (Mathf.Min(Mathf.Min(a.Position.y, b.Position.y), Mathf.Min(c.Position.y, d.Position.y)) < 0)
                    {
                        Water(a.Position, b.Position, c.Position, pages);
                        Water(a.Position, c.Position, d.Position, pages);
                    }
                }
            Scenery(x, z, detail, pages, network);
        }

        // Keep the complete rim so two adjacent chunks match even at different LODs.
        // Mixed or sandy chunks retain the original water clipping to preserve the shore.
        private bool TryBuildFar(float x0, float z0, float x1, float z1, RibbonChunkPages pages)
        {
            int start = Index(x0, z0);
            bool land = _map.Height(start) >= 0;
            var kind = _map.VertexWaterKind(start);
            int stride = _divisions + 1;
            for (int i = 0; i < stride; i++)
                for (int j = 0; j < stride; j++)
                {
                    int index = Index(Mathf.Lerp(x0, x1, i / (float)_divisions), Mathf.Lerp(z0, z1, j / (float)_divisions));
                    if ((_map.Height(index) >= 0) != land || _map.VertexSandCoverage(index) != 0 ||
                        (!land && _map.VertexWaterKind(index) != kind)) return false;
                }

            // Reuse each perimeter sample in both adjacent fan triangles.
            for (int i = 0; i < _divisions; i++)
            {
                float t = i / (float)_divisions;
                _samples[i] = Sample(Mathf.Lerp(x0, x1, t), z0, land);
                _samples[i + _divisions] = Sample(x1, Mathf.Lerp(z0, z1, t), land);
                _samples[i + 2 * _divisions] = Sample(Mathf.Lerp(x1, x0, t), z1, land);
                _samples[i + 3 * _divisions] = Sample(x0, Mathf.Lerp(z1, z0, t), land);
            }
            var center = Sample((x0 + x1) * .5f, (z0 + z1) * .5f, land);
            int perimeter = 4 * _divisions;
            for (int i = 0; i < perimeter; i++)
            {
                var a = _samples[i]; var b = _samples[(i + 1) % perimeter];
                if (!land)
                {
                    Water(b.Position, a.Position, center.Position, pages);
                    continue;
                }
                var mesh = pages.Reserve(3);
                mesh.WetSurface = false;
                mesh.AddTriangleColors(b.Position, a.Position, center.Position, b.Tint, a.Tint, center.Tint, Vector3.up,
                    BuildingSurface.Terrain, normals: (b.Normal, a.Normal, center.Normal));
            }
            return true;
        }

        private readonly List<EntityId> _nearby = new List<EntityId>();
        private readonly List<EntityId> _nearbyNodes = new List<EntityId>();
        private readonly List<EntityId> _nodeEdges = new List<EntityId>();

        internal bool Occupied(Vec2 point)
        {
            if (_buildings == null) return false;
            _buildings.QueryBuildings(new Bounds2D(point.X, point.Z, point.X, point.Z), _lots);
            foreach (var id in _lots)
            {
                if (!_buildings.IsAlive(id)) continue;
                // TryGet clones custom polygons. Read the indexed shape in place during this query.
                ref readonly var b = ref _buildings.GetSimulationRef(id);
                if (b.CustomPolygon == null ? b.Footprint.ContainsPoint(point) :
                    Geometry2D.PointInPolygon(point, b.CustomPolygon)) return true;
            }
            return false;
        }

        private void Scenery(int x, int z, ChunkDetail detail, RibbonChunkPages pages, RoadNetworkV2 network)
        {
            if (detail == ChunkDetail.Far) return;
            uint seed = unchecked((uint)(x * 73856093 ^ z * 19349663));
            if (detail == ChunkDetail.Overview && ((seed ^ (seed >> 11)) & 1u) != 0) return;
            int count = 1;
            var climate = _map.Climate;
            if (_map.TerrainRevision != 0)
            {
                float cx = x * 32 + 16, cz = z * 32 + 16;
                float moist = _map.FloodplainMoisture(Index(cx, cz));
                float basin = MapGenerator.Noise(cx, cz, 124) * .68f + MapGenerator.Noise(cx + 69, cz + 117, 54) * .32f;
                float density = basin + moist * .14f + Mathf.InverseLerp(9, 28, _map.SampleHeight(cx, cz)) * .10f;
                if (climate != TerrainClimate.Legacy)
                {
                    _map.SampleSurfaceCover(new Vec2(cx, cz), out float vegetation, out float snow);
                    density += (vegetation - .5f) * .4f - snow * .5f;
                    if (climate == TerrainClimate.Dry) density -= .14f;
                }
                if (density < .48f) return;
                if (detail == ChunkDetail.Full) count = density > .68f ? 3 : density > .55f ? 2 : 1;
            }

            for (int i = 0; i < count; i++)
            {
                uint tree = unchecked(seed + (uint)i * 2654435761u);
                float px = (x + .15f + .7f * ((tree >> 8) & 255) / 255f) * 32;
                float pz = (z + .15f + .7f * ((tree >> 16) & 255) / 255f) * 32;
                var p = Point(px, pz);
                int vertex = Index(px, pz);
                if (p.y < .4f || _map.SampleSlope(px, pz) > .6f || _map.VertexSandCoverage(vertex) > 80) continue;
                var point = new Vec2(px, pz);
                if (_map.TerrainRevision != 0 && Vec2.DistanceSq(point, _map.StartPosition) < 110 * 110) continue;
                float roll = MapGenerator.Hash((int)px, (int)pz);
                if (climate != TerrainClimate.Legacy)
                {
                    float chance = _map.SampleLandCover(point) switch
                    {
                        10 or 95 => 1f,  // Forest and mangroves
                        20 => .66f,      // Shrubland
                        30 or 90 => .35f,
                        40 => .07f,      // Cropland
                        100 => .12f,
                        _ => 0
                    };
                    if (climate == TerrainClimate.Dry) chance *= .55f;
                    if (roll >= chance) continue;
                }
                network.QueryEdgesInRadius(point, 4.5f, _nearby);
                bool obstructed = false;
                for (int j = 0; j < _nearby.Count; j++)
                {
                    if (!network.TryGetEdge(_nearby[j], out var e)) continue;
                    e.Curve.ClosestPoint(point, out _, out float distanceSq);
                    float clearance = RoadProfile.Get(e).HalfWidth + 3.5f;
                    if (distanceSq >= clearance * clearance) continue;
                    obstructed = true;
                    break;
                }
                if (!obstructed)
                {
                    network.QueryNodesInRadius(point, 24f, _nearbyNodes);
                    for (int j = 0; j < _nearbyNodes.Count; j++)
                    {
                        if (!network.TryGetNode(_nearbyNodes[j], out var node)) continue;
                        network.GetConnectedEdges(node.Id, _nodeEdges);
                        if (_nodeEdges.Count < 2) continue;
                        float maxHalf = 0f;
                        for (int k = 0; k < _nodeEdges.Count; k++)
                        {
                            if (network.TryGetEdge(_nodeEdges[k], out var arm))
                                maxHalf = Mathf.Max(maxHalf, RoadProfile.Get(arm).HalfWidth);
                        }
                        float junctionClearance = maxHalf * 1.35f + 3.5f;
                        if (Vec2.DistanceSq(point, new Vec2(node.Position.X, node.Position.Z)) < junctionClearance * junctionClearance)
                        {
                            obstructed = true;
                            break;
                        }
                    }
                }
                if (obstructed || Occupied(point)) continue;
                if (_map.TerrainRevision == 0)
                {
                    TreeMeshFactory.AddWildTreeOverview(pages.Reserve(4000), p, 1.1f, tree, .5f);
                    continue;
                }
                TreeSpecies species = p.y > 14 && roll < .73f ? TreeSpecies.Spruce :
                    _map.FloodplainMoisture(vertex) > .4f && roll < .50f ? TreeSpecies.Poplar :
                    roll < .36f ? TreeSpecies.Birch : TreeSpecies.Oak;
                species = climate switch
                {
                    TerrainClimate.Tropical => tree % 5 == 0 ? TreeSpecies.Poplar : TreeSpecies.Oak,
                    TerrainClimate.Dry => TreeSpecies.Oak,
                    TerrainClimate.Cold => tree % 7 == 0 && p.y < 24 ? TreeSpecies.Birch : TreeSpecies.Spruce,
                    _ => species
                };
                float scale = 1.35f + .63f * roll;
                TreeMeshFactory.AddWildTreeOverview(pages.Reserve(4000), p, scale, tree, species, climate);
            }
        }

        private Vector3 Point(float x, float z) => new Vector3(x, _map.SampleHeight(x, z), z);
        private Vertex Sample(float x, float z, bool ground = true) =>
            ground ? SampleGround(_map, x, z) : new Vertex { Position = Point(x, z) };

        internal static Vertex SampleGround(ContinuousHeightmap map, float x, float z, TerrainTerraformPreviewBuffer preview = null)
        {
            var position = new Vector3(x, map.SampleHeight(x, z, preview), z);
            var normal = RoadRibbonRenderer.Vector(map.SampleNormal(x, z, preview));
            float slope = Mathf.Sqrt(normal.x * normal.x + normal.z * normal.z) / normal.y;
            return new Vertex { Position = position, Normal = normal, Tint = SampleGroundColor(map, Index(map, x, z), position.y, slope) };
        }

        internal static Color32 SampleGroundColor(ContinuousHeightmap map, int index, float height, float slope)
        {
            float sand = height >= 0 && slope <= ContinuousHeightmap.MaximumBeachGrade
                ? map.VertexSandCoverage(index) / 255f : 0;
            float wetness = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, 1.4f, height));
            bool continuous = map.TerrainRevision != 0;
            float rock = continuous ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.49f, .75f, slope)) :
                Mathf.InverseLerp(.25f, .9f, slope);
            Color beach = Color.Lerp(Sand, WetSand, wetness);
            float peak = continuous ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(31, 49, height)) : 0;
            if (height >= 0 && map.Climate != TerrainClimate.Legacy)
            {
                int stride = map.VertexResolution;
                var world = new Vec2(index / stride * map.VertexSpacing, index % stride * map.VertexSpacing);
                Color surface = ClimateGround(map, world, height, Mathf.Max(rock, peak * .65f));
                Color tint = Color.Lerp(surface, beach, sand);
                tint.a = surface.a * (1 - sand);
                return tint;
            }

            float alluvium = continuous ? map.FarmlandSuitability(index, height, slope) *
                map.FloodplainMoisture(index) : 0;
            Color grass = continuous ? Color.Lerp(LowGrass, HillGrass, Mathf.InverseLerp(4, 24, height)) : Grass;
            grass = Color.Lerp(grass, Alluvium, alluvium);
            Color color = Color.Lerp(Color.Lerp(grass, beach, sand), Color.Lerp(Rock, Summit, peak), Mathf.Max(rock, peak));
            // Alpha is procedural grass coverage on terrain vertices.
            color.a = (1f - sand) * (1f - Mathf.Max(rock, peak)) * (1f - alluvium * .85f);
            if (continuous && height < 0)
            {
                color = Color.Lerp(Riverbed, Shoal, Mathf.InverseLerp(-6, 0, height));
                color.a = 0;
            }
            return color;
        }

        private static Color ClimateGround(ContinuousHeightmap map, Vec2 world, float height, float rock)
        {
            map.SampleSurfaceCover(world, out float vegetation, out float snow);
            var (soil, meadow, forest, stone, grass) = map.Climate switch
            {
                TerrainClimate.Tropical => (new Color32(155, 120, 76, 255), new Color32(110, 156, 68, 255),
                    new Color32(48, 105, 51, 255), new Color32(122, 117, 96, 255), .68f),
                TerrainClimate.Temperate => (new Color32(150, 132, 93, 255), new Color32(142, 145, 96, 255),
                    new Color32(80, 105, 78, 255), new Color32(129, 132, 126, 255), .60f),
                TerrainClimate.Dry => (new Color32(200, 159, 106, 255), new Color32(164, 142, 89, 255),
                    new Color32(114, 119, 75, 255), new Color32(155, 115, 90, 255), .12f),
                _ => (new Color32(141, 145, 136, 255), new Color32(112, 135, 110, 255),
                    new Color32(64, 96, 89, 255), new Color32(136, 150, 155, 255), .34f)
            };
            Color ground = vegetation < .5f ? Color32.Lerp(soil, meadow, vegetation * 2) :
                Color32.Lerp(meadow, forest, (vegetation - .5f) * 2);
            ground = Color.Lerp(ground, stone, rock);
            if (map.Climate == TerrainClimate.Cold)
            {
                // Use snow and ice from the data, with a soft alpine snow line on cold terrain.
                float alpine = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(19, 58, height));
                snow = Mathf.Max(snow, alpine * Mathf.Lerp(.94f, .42f, vegetation * (1 - rock)));
            }
            ground = Color.Lerp(ground, new Color32(221, 232, 239, 255), snow);
            ground.a = grass * vegetation * (1 - rock) * (1 - snow);
            return ground;
        }

        private void Water(Vector3 a, Vector3 b, Vector3 c, RibbonChunkPages pages)
        {
            Span<Vector3> output = stackalloc Vector3[4];
            int count = ClipWaterTriangle(a, b, c, output);
            var deepest = a.y <= b.y ? a : b;
            if (c.y < deepest.y) deepest = c;
            var kind = _map.VertexWaterKind(Index(deepest.x, deepest.z));
            bool river = kind == WaterKind.River || kind == WaterKind.Land;
            var layer = kind == WaterKind.Sea ? RibbonChunkPages.Layer.Sea : RibbonChunkPages.Layer.Fresh;
            for (int i = 1; i < count - 1; i++)
            {
                var p = output[0]; var q = output[i]; var r = output[i + 1];
                pages.Reserve(3, layer).AddTriangleColors(Surface(p), Surface(q), Surface(r), Data(p), Data(q), Data(r), Vector3.up);
            }
            Vector3 Surface(Vector3 p) => new Vector3(p.x, 0, p.z);
            Color32 Data(Vector3 p) => new Color32(kind == WaterKind.Sea ? SeaRim(p) :
                (byte)(255 * Mathf.Clamp01(1 + p.y / 3)), 0, 128, river ? (byte)215 : (byte)128);
        }

        private byte SeaRim(Vector3 point)
        {
            // Clipped vertices lie on the contour. Other water vertices are original map samples.
            if (point.y >= -.00001f) return 255;
            int index = Index(point.x, point.z);
            if (_seaRim[index] != 0) return (byte)(_seaRim[index] - 1);
            int n = _map.VertexResolution;
            int x = index / n, z = index % n;
            float spacing = _map.VertexSpacing;
            float closest = spacing;
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if ((dx == 0 && dz == 0) || dx * dz < 0) continue;
                    int nx = x + dx, nz = z + dz;
                    if ((uint)nx >= n || (uint)nz >= n) continue;
                    float h = _map.Height(nx * n + nz);
                    if (h < 0) continue;
                    float edgeLength = dx * dz == 0 ? spacing : spacing * 1.41421356f;
                    closest = Mathf.Min(closest, edgeLength * point.y / (point.y - h));
                }
            byte rim = (byte)Mathf.RoundToInt(254 * (1 - closest / spacing));
            _seaRim[index] = (byte)(rim + 1);
            return rim;
        }

        internal static int ClipWaterTriangle(Vector3 a, Vector3 b, Vector3 c, Span<Vector3> output)
        {
            Span<Vector3> input = stackalloc Vector3[] { a, b, c };
            int count = 0;
            var previous = c;
            foreach (var current in input)
            {
                if ((previous.y < 0) != (current.y < 0))
                    output[count++] = Vector3.Lerp(previous, current, previous.y / (previous.y - current.y));
                if (current.y < 0) output[count++] = current;
                previous = current;
            }
            return count;
        }

        public void Dispose() => _map.VertexChanged -= InvalidateVertex;
        internal sealed class OutsideWorldSkirt : IDisposable
        {
            private const int Rings = 23;
            private const int CoarseSide = 128;
            internal const float Reach = 3000;
            internal const int MaxVertices = 16000;
            private readonly ContinuousHeightmap _map;
            private readonly GameObject _terrain, _border;
            private readonly Mesh _mesh, _borderMesh;
            private readonly Material _borderMaterial, _groundMaterial;
            private readonly List<Vector3> _vertices = new List<Vector3>(14000);
            private readonly List<Color32> _colors = new List<Color32>(14000);
            private readonly List<Vector2> _surface = new List<Vector2>(14000);
            private readonly List<Vector3> _normals = new List<Vector3>(14000);
            private readonly List<Vector3> _water = new List<Vector3>(14000);
            private readonly List<int> _triangles = new List<int>(82000);
            private readonly List<float> _heights = new List<float>(14000);
            private readonly Dictionary<(int, int, bool), int> _shore = new Dictionary<(int, int, bool), int>(512);
            private readonly MeshBuilder _borderBuilder = new MeshBuilder();
            private bool _dirty = true;

            internal OutsideWorldSkirt(ContinuousHeightmap map, Transform parent, Material ground)
            {
                _map = map;
                _groundMaterial = new Material(ground);
                _groundMaterial.EnableKeyword("XCITY_BACKDROP");
                _terrain = Create("OutsideWorldSkirt", parent, _groundMaterial, out _mesh);
                _borderMaterial = new Material(Resources.Load<Shader>("XCityOverlay"));
                _borderMaterial.SetFloat("_UseVertexAlpha", 1);
                _borderMaterial.SetFloat("_OverlayZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
                _border = Create("Build area boundary", parent, _borderMaterial, out _borderMesh);
                _border.SetActive(false);
                _map.VertexChanged += BoundaryChanged;
            }

#if XCITY_CAPTURE_PREVIEW
            internal int VertexCount => _mesh.vertexCount;
            internal int SubmeshCount => _mesh.subMeshCount;
            internal int SeamCrossings { get; private set; }
#endif

            private static GameObject Create(string name, Transform parent, Material material, out Mesh mesh)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                mesh = new Mesh { name = name };
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                return go;
            }

            private void BoundaryChanged(int vertex)
            {
                int n = _map.VertexResolution;
                int x = vertex / n, z = vertex % n;
                if (x == 0 || z == 0 || x == n - 1 || z == n - 1) _dirty = true;
            }

            internal void Refresh(bool showBoundary)
            {
                if (_dirty)
                {
                    Build();
                    _dirty = false;
                }
                if (_border.activeSelf != showBoundary) _border.SetActive(showBoundary);
            }

            private void Build()
            {
                BuildGeometry(clipShore: true);
                if (_vertices.Count > MaxVertices) BuildGeometry(clipShore: false);
                _mesh.Clear();
                _mesh.SetVertices(_vertices);
                _mesh.SetColors(_colors);
                _mesh.SetUVs(1, _surface);
                _mesh.SetUVs(2, _water);
                _mesh.SetTriangles(_triangles, 0);
                _mesh.RecalculateNormals();
                _mesh.GetNormals(_normals);
                int fine = _map.VertexResolution - 1;
                for (int i = 0; i < 4 * fine; i++)
                {
                    var p = _vertices[i];
                    _normals[i] = _water[i].x > 0 ? Vector3.up : RoadRibbonRenderer.Vector(_map.SampleNormal(p.x, p.z));
                }
                _mesh.SetNormals(_normals);
#if XCITY_CAPTURE_PREVIEW
                ValidateSeam(fine, _map.WorldSize);
#endif
                BuildBoundary(_map.WorldSize);
            }

            private void BuildGeometry(bool clipShore)
            {
                _vertices.Clear();
                _colors.Clear();
                _surface.Clear();
                _water.Clear();
                _triangles.Clear();
                _heights.Clear();
                _shore.Clear();
                float size = _map.WorldSize;
                int fine = _map.VertexResolution - 1, fineCount = 4 * fine;
                // Keep each 4 m vertex of the playable terrain at the inner seam.
                for (int i = 0; i < fineCount; i++)
                {
                    var p = RingPoint(i, fine, size, 0);
                    Add(p, _map.SampleHeight(p.X, p.Z), true);
                }
                // The bounded fallback shares one crossing at each seam segment and
                // leaves the shader to blend water outside the seam.
                if (!clipShore)
                    for (int i = 0; i < fineCount; i++)
                    {
                        int next = (i + 1) % fineCount;
                        if (Crosses(i, next))
                            ShoreVertex(_heights[i] < 0 ? i : next, _heights[i] < 0 ? next : i, water: true);
                    }
                Span<int> ringSides = stackalloc int[Rings];
                int requested = 0;
                for (int ring = 1; ring <= Rings; ring++)
                {
                    int horizonSide = ring <= 6 ? CoarseSide : ring <= 13 ? CoarseSide / 2 : CoarseSide / 4;
                    int side = Math.Min(fine, Math.Max(horizonSide, fine >> ring));
                    ringSides[ring - 1] = side;
                    requested += side;
                }

                // Reserve the exact seam first and scale only the outer rings when necessary.
                int budget = (MaxVertices - _vertices.Count) / 4;
                if (budget < Rings)
                    throw new InvalidOperationException($"Outside terrain seam uses {_vertices.Count} vertices.");

                int previousStart = 0, previousSide = fine;
                for (int ring = 1; ring <= Rings; ring++)
                {
                    int wanted = ringSides[ring - 1];
                    int side = budget >= requested ? wanted :
                        1 + (wanted - 1) * (budget - Rings) / (requested - Rings);
                    int count = 4 * side;
                    int start = _vertices.Count;
                    float distance = Reach * Mathf.Pow(ring / (float)Rings, 1.85f);
                    for (int i = 0; i < count; i++)
                    {
                        var p = RingPoint(i, side, size, distance);
                        float height = _map.SampleSurroundings(p.X, p.Z, out var water, out _);
                        Add(p, height, false, water);
                    }

                    // Stitch denser inner rings to the coarse horizon without leaving T-junctions.
                    int previousCount = previousSide * 4;
                    for (int i = 0; i < count; i++)
                    {
                        int lo = i * previousCount / count, hi = (i + 1) * previousCount / count;
                        for (int j = lo; j < hi; j++)
                        {
                            int next = previousStart + (j + 1) % previousCount;
                            if (clipShore)
                                Tri(previousStart + j, start + i, next);
                            else if (ring == 1 && Crosses(j, next))
                            {
                                int middle = ShoreVertex(_heights[j] < 0 ? j : next, _heights[j] < 0 ? next : j, water: true);
                                WriteTriangle(j, start + i, middle);
                                WriteTriangle(middle, start + i, next);
                            }
                            else WriteTriangle(previousStart + j, start + i, next);
                        }
                        if (clipShore) Tri(previousStart + hi % previousCount, start + i, start + (i + 1) % count);
                        else WriteTriangle(previousStart + hi % previousCount, start + i, start + (i + 1) % count);
                    }
                    previousStart = start;
                    previousSide = side;
                }
            }

            private bool Crosses(int a, int b) =>
                _heights[a] < 0 && _heights[b] > 0 || _heights[a] > 0 && _heights[b] < 0;

#if XCITY_CAPTURE_PREVIEW
            private void ValidateSeam(int fine, float size)
            {
                int count = fine * 4, crossings = 0;
                var expected = new HashSet<(int, int)>();
                var seam = new HashSet<int>();
                for (int i = 0; i < count; i++)
                {
                    int next = (i + 1) % count;
                    Vec2 a = RingPoint(i, fine, size, 0);
                    Vec2 b = RingPoint(next, fine, size, 0);
                    float ha = _map.SampleHeight(a.X, a.Z), hb = _map.SampleHeight(b.X, b.Z);
                    CheckVertex(i, a, Mathf.Max(0, ha), ha < 0);
                    seam.Add(i);
                    if (ha < 0 && hb > 0 || ha > 0 && hb < 0)
                    {
                        crossings++;
                        int wet = ha < 0 ? i : next, dry = ha < 0 ? next : i;
                        int wetCrossing = _shore[(wet, dry, true)];
                        bool distinct = _shore.TryGetValue((wet, dry, false), out int dryCrossing);
                        if (!distinct) dryCrossing = wetCrossing;
                        Vec2 point = Vec2.Lerp(a, b, ha / (ha - hb));
                        CheckVertex(wetCrossing, point, 0, true);
                        if (distinct) CheckVertex(dryCrossing, point, 0, false);
                        seam.Add(wetCrossing);
                        seam.Add(dryCrossing);
                        expected.Add(Key(wet, wetCrossing));
                        expected.Add(Key(dryCrossing, dry));
                    }
                    else if ((ha < 0) != (hb < 0) &&
                        _shore.TryGetValue((ha == 0 ? i : next, ha == 0 ? i : next, true), out int zero))
                    {
                        seam.Add(zero);
                        expected.Add(Key(ha < 0 ? i : next, zero));
                    }
                    else expected.Add(Key(i, next));
                }

                SeamCrossings = crossings;
                for (int i = 0; i < _triangles.Count; i += 3)
                {
                    int a = _triangles[i], b = _triangles[i + 1], c = _triangles[i + 2];
                    Edge(a, b);
                    Edge(b, c);
                    Edge(c, a);
                }
                if (expected.Count != 0)
                    throw new InvalidOperationException($"Outside terrain is missing {expected.Count} seam edges.");

                void Edge(int a, int b)
                {
                    if (seam.Contains(a) && seam.Contains(b) &&
                        (_vertices[a] - _vertices[b]).sqrMagnitude > 1e-8f && !expected.Remove(Key(a, b)))
                        throw new InvalidOperationException($"Unexpected or repeated outside seam edge {a}-{b}.");
                }

                void CheckVertex(int index, Vec2 p, float y, bool wet)
                {
                    var target = new Vector3(p.X, y, p.Z);
                    if ((_vertices[index] - target).sqrMagnitude > 1e-6f || (_water[index].x > 0) != wet)
                        throw new InvalidOperationException($"Outside seam vertex {index} differs from playable terrain at {target}.");
                    if (index < count)
                    {
                        Vector3 normal = wet ? Vector3.up : RoadRibbonRenderer.Vector(_map.SampleNormal(p.X, p.Z));
                        if ((_normals[index] - normal).sqrMagnitude > 1e-6f)
                            throw new InvalidOperationException($"Outside seam normal differs at vertex {index}.");
                    }
                }

                static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);
            }
#endif

            private static Vec2 RingPoint(int index, int side, float size, float distance)
            {
                float low = -distance, high = size + distance;
                float at = Mathf.Lerp(low, high, (index % side) / (float)side);
                return (index / side) switch
                {
                    0 => new Vec2(low, at),
                    1 => new Vec2(at, high),
                    2 => new Vec2(high, high + low - at),
                    _ => new Vec2(high + low - at, low)
                };
            }

            private int Add(Vec2 p, float height, bool seam, WaterKind outsideWater = WaterKind.Land)
            {
                float size = _map.WorldSize;
                int index = _vertices.Count;
                _vertices.Add(new Vector3(p.X, Mathf.Max(0, height), p.Z));
                _heights.Add(height);
                if (height < 0)
                {
                    var water = seam ? _map.VertexWaterKind(VertexIndex(p)) : outsideWater;
                    bool fresh = water == WaterKind.River || !seam && water == WaterKind.Lake;
                    _surface.Add(Vector2.zero);
                    _water.Add(new Vector3(1, Mathf.Clamp01(1 + height / (fresh ? 3f : .8f)), fresh ? 1 : 0));
                    _colors.Add(new Color32(57, 107, 123, 255));
                    return index;
                }
                _surface.Add(new Vector2((int)BuildingSurface.Terrain, 0));
                _water.Add(Vector3.zero);
                if (seam)
                {
                    _colors.Add(SampleGroundColor(_map, VertexIndex(p), height, _map.SampleSlope(p.X, p.Z)));
                    return index;
                }
                float distance = Mathf.Max(Mathf.Max(-p.X, p.X - size), Mathf.Max(-p.Z, p.Z - size));
                var baseColor = Color32.Lerp(LowGrass, HillGrass, Mathf.InverseLerp(3, 32, height));
                var mountain = Color32.Lerp(baseColor, Summit, Mathf.InverseLerp(27, 78, height));
                var color = Color32.Lerp(mountain, new Color32(135, 150, 156, 255), Mathf.InverseLerp(430, Reach, distance));
                color.a = (byte)Mathf.RoundToInt(215 * (1 - Mathf.InverseLerp(27, 78, height)));
                if (_map.Climate != TerrainClimate.Legacy)
                {
                    Color32 climate = ClimateGround(_map, p, height, Mathf.InverseLerp(32, 90, height) * .68f);
                    byte coverage = climate.a;
                    color = Color32.Lerp(climate, new Color32(135, 150, 156, 255),
                        Mathf.InverseLerp(430, Reach, distance));
                    color.a = coverage;
                }
                float x = Mathf.Clamp(p.X, 0, size), z = Mathf.Clamp(p.Z, 0, size);
                float edgeHeight = _map.SampleHeight(x, z);
                if (distance < 160 && edgeHeight > 0)
                {
                    var seamColor = SampleGroundColor(_map, VertexIndex(new Vec2(x, z)), edgeHeight, _map.SampleSlope(x, z));
                    color = Color32.Lerp(seamColor, color, Mathf.SmoothStep(0, 1, distance / 160));
                }
                _colors.Add(color);
                return index;
            }

            private int VertexIndex(Vec2 p) => Mathf.RoundToInt(p.X / _map.VertexSpacing) * _map.VertexResolution +
                Mathf.RoundToInt(p.Z / _map.VertexSpacing);

            private void Tri(int a, int b, int c)
            {
                bool wetA = _heights[a] < 0, wetB = _heights[b] < 0, wetC = _heights[c] < 0;
                if (wetA == wetB && wetB == wetC)
                {
                    WriteTriangle(a, b, c);
                    return;
                }

                // The interpolated zero contour is the same on both sides of the playable seam.
                // Split both surfaces there so the river surface remains flat up to the bank.
                Span<int> input = stackalloc int[] { a, b, c };
                Span<int> output = stackalloc int[4];
                ClipTriangle(input, output, false);
                ClipTriangle(input, output, true);
            }

            private void ClipTriangle(ReadOnlySpan<int> input, Span<int> output, bool water)
            {
                int count = 0, previous = input[2];
                foreach (int current in input)
                {
                    bool previousWet = _heights[previous] < 0, currentWet = _heights[current] < 0;
                    if (previousWet != currentWet)
                        output[count++] = ShoreVertex(previousWet ? previous : current, previousWet ? current : previous, water);
                    if (currentWet == water) output[count++] = current;
                    previous = current;
                }

                for (int i = 1; i + 1 < count; i++)
                    WriteTriangle(output[0], output[i], output[i + 1]);
            }

            private int ShoreVertex(int wet, int dry, bool water)
            {
                float height = _heights[dry];
                if (height == 0 && !water) return dry;
                var key = (height == 0 ? dry : wet, dry, water);
                if (_shore.TryGetValue(key, out int index)) return index;
                float t = -_heights[wet] / (height - _heights[wet]);
                index = _vertices.Count;
                _shore.Add(key, index);
                var shoreline = Vector3.Lerp(_vertices[wet], _vertices[dry], t);
                // The wet endpoint is already flattened for drawing. Only interpolate X/Z;
                // the contour must meet the playable water mesh at sea level.
                shoreline.y = 0f;
                _vertices.Add(shoreline);
                _heights.Add(0);
                _surface.Add(water ? Vector2.zero : new Vector2((int)BuildingSurface.Terrain, 0));
                _water.Add(water ? new Vector3(1, 1, _water[wet].z) : Vector3.zero);
                _colors.Add(water ? _colors[wet] : _colors[dry]);
                return index;
            }

            private void WriteTriangle(int a, int b, int c)
            {
                if (a == b || b == c || a == c) return;
                _triangles.Add(a);
                _triangles.Add(b);
                _triangles.Add(c);
            }

            private void BuildBoundary(float size)
            {
                _borderBuilder.Clear();
                var color = new Color32(225, 231, 216, 120);
                int dashes = Mathf.CeilToInt(size / 13);
                for (int side = 0; side < 4; side++)
                for (int i = 0; i < dashes; i++)
                {
                    var a = RingPoint(side * dashes + i, dashes, size, 0);
                    var b = RingPoint((side * dashes + i + 1) % (4 * dashes), dashes, size, 0);
                    var toward = (b - a).Normalized.PerpRight * .13f;
                    for (int part = 0; part < 2; part++)
                    {
                        var p = Vec2.Lerp(a, b, part * .29f);
                        var q = Vec2.Lerp(a, b, (part + 1) * .29f);
                        _borderBuilder.AddQuad(Point(p - toward), Point(q - toward), Point(q + toward), Point(p + toward),
                            Vector3.up, color);
                    }
                }
                _borderBuilder.ApplyTo(_borderMesh);
                Vector3 Point(Vec2 p) => new Vector3(p.X, Mathf.Max(0, _map.SampleHeight(p.X, p.Z)) + .06f, p.Z);
            }

            public void Dispose()
            {
                _map.VertexChanged -= BoundaryChanged;
                UnityEngine.Object.Destroy(_terrain);
                UnityEngine.Object.Destroy(_border);
                UnityEngine.Object.Destroy(_mesh);
                UnityEngine.Object.Destroy(_borderMesh);
                UnityEngine.Object.Destroy(_borderMaterial);
                UnityEngine.Object.Destroy(_groundMaterial);
            }
        }
    }
}
