using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity.V2
{
    internal sealed class RoadRibbonRenderer : IDisposable
    {
        internal const int ChunkSize = 32;
        private const float DeckThickness = RoadBuilderV2.BridgeDeckThickness;
        private const int SmallBlockSize = 4, LargeBlockSize = 10;
        private const float Curb = .12f;
        internal const float Lift = .09f;
        internal const float SidewalkSurfaceLift = Lift + Curb;
        internal const float CurbPreviewLift = Curb + .04f;
        private const float PaintPeriod = 5, PaintDash = 2.7f;
        private static readonly Color32 Asphalt = new Color32(62, 73, 84, 255), Paving = new Color32(167, 163, 151, 255),
            CurbFace = new Color32(132, 132, 126, 255), LanePaint = new Color32(236, 189, 98, 255),
            NoParkingCurb = new Color32(218, 173, 63, 255), White = new Color32(226, 226, 212, 255), Median = new Color32(109, 132, 83, 255), Steel = new Color32(130, 141, 148, 255),
            MedianCurbTop = new Color32(182, 180, 172, 255), MedianCurbSide = new Color32(114, 114, 110, 255),
            MedianBarrierTop = new Color32(198, 196, 188, 255), MedianBarrierSide = new Color32(146, 146, 140, 255),
            MedianAccentRed = new Color32(214, 78, 56, 255), MedianAccentWhite = new Color32(238, 238, 230, 255),
            MedianWarnYellow = new Color32(242, 198, 48, 255), MedianWarnDark = new Color32(42, 46, 52, 255);
        private readonly RoadNetworkV2 _net;
        private readonly List<EntityId> _rampHighways = new List<EntityId>();
        private readonly HashSet<EntityId> _contextEdges;
        private readonly LaneGraph _lanes;
        private readonly ContinuousHeightmap _map;
        private readonly BuildingRendererV2 _buildings;
        internal bool IsBuildingUnderConstruction(EntityId id) => _buildings?.IsUnderConstruction(id) == true;
        internal void DrawFestivalStageLights() => _buildings?.DrawFestivalStageLights();
        internal bool FindBuilding(Ray ray, float reach, out BuildingEntity building, out float distance)
        {
            building = default;
            distance = reach;
            return _buildings != null && _buildings.FindAlongRay(ray, reach, out building, out distance);
        }
        private readonly TerrainChunkRendererV2 _terrain;
        private readonly Material _groundMaterial, _seaMaterial;
        private readonly RibbonChunkPages _mesh;
        private readonly int _count, _blockSize, _blockCount;
        private readonly bool[] _visibleBlocks;
        private bool _visibilityDirty = true;
        private DetailDrawDistances _detailDistances = new DetailDrawDistances(DetailDrawDistances.Default);
#if XCITY_CAPTURE_PREVIEW
        internal const float TrailerFullEnter = 1200f, TrailerFullExit = 1320f;
        internal const float TrailerOverviewEnter = 2400f, TrailerOverviewExit = 2640f;
        private bool _trailerDetail;
#endif
        private readonly ChunkDetail[] _lod;
        private readonly float[] _centerHeights, _blockMins, _blockMaxes;
        private readonly HashSet<int> _dirty = new HashSet<int>();
        private readonly HashSet<int> _nearDirty = new HashSet<int>();
        private readonly HashSet<int> _farDirty = new HashSet<int>();
        private readonly List<int> _blocks = new List<int>();
        private readonly IComparer<int> _compareBlockDistance;
        private Vector3 _viewPosition;
        private readonly HashSet<EntityId> _bridgePreviewEdges = new HashSet<EntityId>();
        private readonly HashSet<EntityId> _edgeChanges = new HashSet<EntityId>();
        private readonly HashSet<EntityId> _nodeChanges = new HashSet<EntityId>();
        private readonly List<EntityId> _ids = new List<EntityId>(), _crossings = new List<EntityId>();
        private readonly Dictionary<int, List<Run>> _runs = new Dictionary<int, List<Run>>();
        private readonly Dictionary<EntityId, List<int>> _owners = new Dictionary<EntityId, List<int>>();
        private readonly Dictionary<EntityId, int> _nodeTiles = new Dictionary<EntityId, int>();
        private readonly Dictionary<int, List<EntityId>> _nodes = new Dictionary<int, List<EntityId>>();
        private readonly Dictionary<int, List<BendRun>> _bendRuns = new Dictionary<int, List<BendRun>>();
        private readonly Dictionary<EntityId, List<int>> _bendOwners = new Dictionary<EntityId, List<int>>();
        private readonly Dictionary<EntityId, List<int>> _nodeConnectors = new Dictionary<EntityId, List<int>>();
        private readonly List<List<int>> _connectorListPool = new List<List<int>>();
        private int _indexedLanesVersion = -1;
        private readonly List<int> _arrowLaneIds = new List<int>(12);
        private readonly List<LaneTurnMask> _arrowTurnMasks = new List<LaneTurnMask>(12);
        private readonly Plane[] _planes = new Plane[6];
        private Matrix4x4 _lastView;
        private bool _overlay;
        private readonly List<EntityId> _medianArms = new List<EntityId>();
        private struct Run
        {
            internal EntityId Edge, TaperMain, StartRamp, EndRamp;
            internal float From, To, MedianStart, MedianEnd, MedianCutStart, MedianCutEnd, RailStart, RailEnd, PaintPhase;
            internal bool TaperAtStart, First, Last;
        }
        private struct BendRun { internal JunctionGeometry Junction; internal int From, To, Segments; }
        internal ChunkDetail DetailAt(int x, int z) => _lod[z * _count + x];
        internal int PeakPageVertices => _mesh.PeakPageVertices;
        internal static Vector3 Vector(Vec3 p) => new Vector3(p.X, p.Y, p.Z);
        internal bool UndergroundOverlay
        {
            get => _overlay;
            set { if (value == _overlay) return; _overlay = value; for (int i = 0; i < _lod.Length; i++) if (_lod[i] != ChunkDetail.Hidden) Dirty(i); }
        }

        internal RoadRibbonRenderer(Transform root, RoadNetworkV2 network, ContinuousHeightmap terrain,
            Material surface, Material glow, Material sea, Material fresh, Texture terrainField = null, Texture shoreField = null, BuildingManagerV2 buildings = null, bool roadsOnly = false,
            RestoredCityV2 city = null, StreetlightGlowRendererV2 streetlights = null, HashSet<EntityId> contextEdges = null)
        {
            _net = network; _lanes = city?.Lanes; _map = terrain;
            _contextEdges = contextEdges;
            _compareBlockDistance = Comparer<int>.Create(CompareBlockDistance);
            _count = Mathf.CeilToInt(network.WorldSize / ChunkSize);
            _blockSize = network.WorldSize > 2048 ? LargeBlockSize : SmallBlockSize;
            _blockCount = (_count + _blockSize - 1) / _blockSize;
            _visibleBlocks = new bool[_blockCount * _blockCount];
            _blockMins = new float[_visibleBlocks.Length];
            _blockMaxes = new float[_visibleBlocks.Length];
            _lod = new ChunkDetail[_count * _count];
            _centerHeights = new float[_lod.Length];
            for (int tile = 0; tile < _lod.Length; tile++)
                UpdateCenterHeight(tile, tile % _count, tile / _count);
            // Fields can be shared with the scene's existing landscape. Material-local bindings
            // also allow previews of a different map without changing global terrain state.
            _groundMaterial = new Material(surface);
            _seaMaterial = new Material(sea);
            _seaMaterial.SetFloat("_XCityContourShore", 1);
            _seaMaterial.SetFloat("_XCityWaterTimePalette", terrain.TerrainRevision == 0 ? 0 : 1);
            if (terrainField != null)
            {
                _groundMaterial.SetTexture("_XCityTerrainField", terrainField);
                var parameters = Shader.GetGlobalVector("_XCityTerrainParams");
                parameters.x = 1f / terrain.WorldSize;
                _groundMaterial.SetVector("_XCityTerrainParams", parameters);
            }
            if (shoreField != null) _seaMaterial.SetTexture("_XCityShoreTex", shoreField);
            _mesh = new RibbonChunkPages(root, _groundMaterial, glow, _seaMaterial, fresh);
            if (!roadsOnly) _terrain = new TerrainChunkRendererV2(terrain, Invalidate, buildings);
            if (buildings != null)
            {
                _buildings = new BuildingRendererV2(buildings, root, surface, DetailAt, city, streetlights, InvalidateScenery);
                streetlights?.SetConstructionCheck(_buildings.IsUnderConstruction);
            }
            network.EdgeChanged += EdgeChanged; network.NodeChanged += NodeChanged;
            network.QueryEdgesInBounds(new Bounds2D(0, 0, network.WorldSize, network.WorldSize), _ids);
            foreach (var id in _ids) _edgeChanges.Add(id);
            network.QueryNodesInRadius(new Vec2(network.WorldSize / 2, network.WorldSize / 2), network.WorldSize, _ids);
            var all = _ids.ToArray();
            foreach (var id in all) NodeChanged(id);
            if (!roadsOnly) BuildOutsideHighways(root, terrain, surface);
        }

        private GameObject _outsideHighwaysObj;
        private Mesh _outsideHighwaysMesh;

        internal const float OutsideHighwayLength = 1760f;
        private const float OutsideRoadStep = 4f;
        private readonly Dictionary<EntityId, OutsideHighway> _highways = new Dictionary<EntityId, OutsideHighway>();

        internal sealed class OutsideHighway
        {
            internal readonly EntityId Edge;
            internal readonly float OffsetSign;
            internal readonly Vector3[] Points;
            internal OutsideHighway(EntityId edge, bool atStart, Vector3[] points)
            {
                Edge = edge;
                OffsetSign = atStart ? -1 : 1;
                Points = points;
            }

            internal void Sample(float distance, float offset, out Vector3 position, out Vector3 forward)
            {
                float step = Mathf.Clamp(distance / OutsideRoadStep, 0, Points.Length - 1);
                int i = Mathf.Min((int)step, Points.Length - 2);
                position = Vector3.Lerp(Points[i], Points[i + 1], step - i);
                forward = (Points[i + 1] - Points[i]).normalized;
                var right = new Vector3(forward.z, 0, -forward.x).normalized;
                position += right * offset;
            }
        }

        internal bool TryOutsideHighway(EntityId gate, EntityId edge, out OutsideHighway highway) =>
            _highways.TryGetValue(gate, out highway) && highway.Edge == edge;

        private void BuildOutsideHighways(Transform root, ContinuousHeightmap terrain, Material surface)
        {
            var nodeIds = new List<EntityId>();
            _net.CopyNodeIds(nodeIds);
            var builder = new MeshBuilder(wetSurfaces: true);
            var connected = new List<EntityId>(4);
            int steps = Mathf.RoundToInt(OutsideHighwayLength / OutsideRoadStep);
            bool realTerrain = terrain.TerrainRevision == RealTerrainCatalog.Revision;
            foreach (var id in nodeIds)
            {
                if (!_net.TryGetNode(id, out var node) || !node.IsMapGate) continue;
                connected.Clear();
                _net.GetConnectedEdges(id, connected);
                if (connected.Count == 0 || !_net.TryGetEdge(connected[0], out var edge)) continue;
                bool atStart = edge.StartNode == id;
                var tangent = edge.Curve.Tangent(atStart ? 0f : 1f);
                var seam = new Section(edge, atStart ? 0 : edge.Length, _map);
                var origin = seam.Center - Vector3.up * Lift;
                var outDir = Vector(tangent) * (atStart ? -1 : 1);
                outDir.y = 0;
                outDir.Normalize();
                if (outDir.sqrMagnitude < .5f) continue;
                var side = new Vector3(outDir.z, 0, -outDir.x);
                var profile = RoadProfile.Get(edge);
                float size = terrain.WorldSize;
                var points = new Vector3[steps + 1];
                points[0] = origin;
                for (int i = 1; i <= steps; i++)
                {
                    float distance = i * OutsideRoadStep, u = distance / OutsideHighwayLength;
                    float bend = Mathf.Sin(u * 5.6f) * u * 125f;
                    var p = origin + outDir * distance + side * (id.Index % 2 == 0 ? bend : -bend);
                    float ground = Surface(p);
                    // Hold the grade at the seam and blend into the exterior terrain.
                    float blend = Mathf.SmoothStep(0, 1, distance / 60f);
                    p.y = Mathf.Max(Mathf.Lerp(origin.y, ground + .85f, blend),
                        ground + Mathf.SmoothStep(0, .85f, distance / 20f));
                    if (realTerrain)
                    {
                        var shoulder = side * profile.HalfWidth;
                        float left = Surface(p - shoulder), right = Surface(p + shoulder);
                        p.y = Mathf.Max(p.y, Mathf.Max(left, right) + .85f);
                        if (Mathf.Min(ground, Mathf.Min(left, right)) < 0f)
                            p.y = Mathf.Max(p.y, Mathf.Lerp(origin.y, 4.5f, blend));
                    }
                    points[i] = p;
                }
                if (realTerrain)
                {
                    const float rise = OutsideRoadStep * .068f;
                    for (int i = steps - 1; i > 0; i--)
                        points[i].y = Mathf.Max(points[i].y, points[i + 1].y - rise);
                    for (int i = 1; i <= steps; i++)
                        points[i].y = Mathf.Max(points[i].y, points[i - 1].y - rise);
                }
                var highway = new OutsideHighway(edge.Id, atStart, points);
                _highways.Add(id, highway);

                for (int step = 0; step < steps; step++)
                {
                    float from = step * OutsideRoadStep, to = from + OutsideRoadStep;
                    float half = profile.RoadwayHalfWidth;
                    Band(from, to, -half, half, Lift, Asphalt, wet: true);
                    // Carry the asphalt down to the roadside terrain so the exterior ribbon
                    // has a visible edge even where the crown sits above uneven ground.
                    EdgeFace(from, to, -profile.HalfWidth, -1);
                    EdgeFace(from, to, profile.HalfWidth, 1);
                    if (realTerrain && step % 5 == 0)
                    {
                        highway.Sample(from, 0, out var deck, out _);
                        float ground = Surface(deck);
                        float height = deck.y - ground;
                        if (height > 2.5f)
                            builder.AddBox(new Vector3(deck.x, ground + height * .5f, deck.z),
                                new Vector3(1.7f, height, 1.7f), Paving, Paving, bottom: true);
                    }
                    if (profile.MedianHalfWidth > .05f)
                        Band(from, to, -profile.MedianHalfWidth, profile.MedianHalfWidth, Lift + Curb, Median);
                    if (profile.SidewalkWidth > 0)
                    {
                        Band(from, to, -profile.HalfWidth, -half, Lift + Curb, Paving);
                        Band(from, to, half, profile.HalfWidth, Lift + Curb, Paving);
                    }
                    Band(from, to, -half + .16f, -half + .31f, Lift + .02f, White);
                    Band(from, to, half - .31f, half - .16f, Lift + .02f, White);
                    if (step % 2 == 0)
                    {
                        var lanes = profile.Lanes;
                        for (int lane = 0; lane + 1 < lanes.Length; lane++)
                        {
                            if (lanes[lane].Forward != lanes[lane + 1].Forward) continue;
                            float offset = (lanes[lane].LateralOffset + lanes[lane + 1].LateralOffset) * .5f * highway.OffsetSign;
                            Band(from, to, offset - .075f, offset + .075f, Lift + .02f, White);
                        }
                    }
                    if (step % 9 == 2 && RoadProfile.UsesCenterMedianStreetlights(profile, edge))
                    {
                        highway.Sample(from, 0, out _, out var forward);
                        var lamp = SurfacePoint(from, 0, Lift);
                        builder.AddCylinder(lamp, .09f, .055f, 8f, 5, Steel, true, Steel);
                        var arm = new Vector3(forward.z, 0, -forward.x);
                        for (int sideSign = -1; sideSign <= 1; sideSign += 2)
                        {
                            var head = lamp + arm * sideSign * .65f;
                            head.y += 7.92f;
                            builder.AddBox(head, new Vector3(.35f, .13f, .35f), Steel, Steel, bottom: true);
                            var lens = new Color32(248, 221, 168, 0);
                            builder.AddBox(head - Vector3.up * .075f, new Vector3(.30f, .035f, .30f), lens, lens, bottom: true);
                        }
                    }
                }

                float Surface(Vector3 p)
                {
                    return p.x >= 0 && p.x <= size && p.z >= 0 && p.z <= size
                        ? terrain.SampleHeight(p.x, p.z) : terrain.SampleSurroundings(p.x, p.z, out _, out _);
                }

                void EdgeFace(float from, float to, float offset, int sideSign)
                {
                    highway.Sample(from, offset, out _, out var forward);
                    float lift = profile.SidewalkWidth > 0 ? Lift + Curb : Lift;
                    var a = SurfacePoint(from, offset, lift);
                    var b = SurfacePoint(to, offset, lift);
                    var groundA = a;
                    var groundB = b;
                    groundA.y = Mathf.Min(a.y - .08f, Surface(a) - .08f);
                    groundB.y = Mathf.Min(b.y - .08f, Surface(b) - .08f);
                    if (realTerrain)
                    {
                        groundA.y = Mathf.Max(groundA.y, a.y - .7f);
                        groundB.y = Mathf.Max(groundB.y, b.y - .7f);
                    }
                    var normal = new Vector3(forward.z, 0, -forward.x) * sideSign;
                    builder.AddQuad(a, b, groundB, groundA, normal, Asphalt);
                }

                Vector3 SurfacePoint(float distance, float offset, float lift)
                {
                    if (distance == 0)
                        return seam.At(offset * highway.OffsetSign, lift - Lift);
                    highway.Sample(distance, offset, out var p, out _);
                    // The broad skirt triangles can sit above the height function between
                    // vertices. Raise the approach progressively while keeping the shared edge exact.
                    float margin = Mathf.SmoothStep(0, .85f, distance / 20f);
                    p.y = Mathf.Max(p.y, Surface(p) + margin) + lift;
                    return p;
                }

                void Band(float from, float to, float lo, float hi, float dy, Color32 color, bool wet = false)
                {
                    builder.WetSurface = wet;
                    builder.AddQuad(SurfacePoint(from, lo, dy), SurfacePoint(to, lo, dy),
                        SurfacePoint(to, hi, dy), SurfacePoint(from, hi, dy), Vector3.up, color);
                    builder.WetSurface = false;
                }
            }
            _outsideHighwaysObj = new GameObject("Outside world highways");
            _outsideHighwaysObj.transform.SetParent(root, false);
            _outsideHighwaysMesh = new Mesh { name = "Outside world highways", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            builder.ApplyTo(_outsideHighwaysMesh);
            _outsideHighwaysObj.AddComponent<MeshFilter>().sharedMesh = _outsideHighwaysMesh;
            var renderer = _outsideHighwaysObj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = surface;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _outsideHighwaysObj.SetActive(_outsideHighwaysMesh.vertexCount > 0);
        }

        private int Axis(float v) => Mathf.Clamp(Mathf.FloorToInt(v / ChunkSize), 0, _count - 1);
        private int Tile(float x, float z) => Axis(z) * _count + Axis(x);
        private int Block(int tile) => tile % _count / _blockSize + tile / _count / _blockSize * _blockCount;
        private void UpdateCenterHeight(int tile, int x, int z)
        {
            float height = _map.SampleHeight((x + .5f) * ChunkSize, (z + .5f) * ChunkSize);
            _centerHeights[tile] = height;
            int block = Block(tile);
            _blockMins[block] = Mathf.Min(_blockMins[block], height);
            _blockMaxes[block] = Mathf.Max(_blockMaxes[block], height);
        }

        private void Dirty(int tile)
        {
            var level = _lod[tile];
            if (level == ChunkDetail.Hidden) return;
            if (level == ChunkDetail.Far) _farDirty.Add(Block(tile));
            else _nearDirty.Add(tile);
            _dirty.Add(Block(tile));
        }

        // Roadside scenery and bridge piers also depend on roads across the tile boundary.
        private void DirtyRoad(int tile)
        {
            int x = tile % _count, z = tile / _count;
            for (int j = Math.Max(0, z - 1); j <= Math.Min(_count - 1, z + 1); j++)
                for (int i = Math.Max(0, x - 1); i <= Math.Min(_count - 1, x + 1); i++)
                    Dirty(j * _count + i);
        }
        private void InvalidateScenery(Bounds2D bounds)
        {
            if (_terrain == null) return;
            for (int z = Axis(bounds.MinZ); z <= Axis(bounds.MaxZ); z++)
                for (int x = Axis(bounds.MinX); x <= Axis(bounds.MaxX); x++)
                {
                    int tile = z * _count + x;
                    if (_lod[tile] >= ChunkDetail.Overview) Dirty(tile);
                }
        }

        private void Invalidate(Bounds2D bounds)
        {
            for (int z = Axis(bounds.MinZ); z <= Axis(bounds.MaxZ); z++)
                for (int x = Axis(bounds.MinX); x <= Axis(bounds.MaxX); x++)
                {
                    int tile = z * _count + x;
                    UpdateCenterHeight(tile, x, z);
                    _visibilityDirty = true;
                    Dirty(tile);
                    if (!_runs.TryGetValue(tile, out var runs)) continue;
                    foreach (var run in runs)
                        if (_waterSpans.Remove(run.Edge))
                            foreach (int owner in _owners[run.Edge]) Dirty(owner);
                }
        }
        internal void SetBridgePreview(IReadOnlyList<RoadEdge> replacements)
        {
            foreach (var id in _bridgePreviewEdges) MarkOwners(id);
            _bridgePreviewEdges.Clear();
            if (replacements != null)
                foreach (var edge in replacements)
                    if (_bridgePreviewEdges.Add(edge.Id)) MarkOwners(edge.Id);

            void MarkOwners(EntityId id)
            {
                if (_owners.TryGetValue(id, out var owners))
                    foreach (int tile in owners) Dirty(tile);
            }
        }

        private void EdgeChanged(EntityId id) => _edgeChanges.Add(id);
        private void NodeChanged(EntityId id)
        {
            _nodeChanges.Add(id);
            // A bend at the opposite mouth can use more of an edge when this node becomes a terminal.
            _net.GetConnectedEdges(id, _ids);
            foreach (var edgeId in _ids)
                if (_net.TryGetEdge(edgeId, out var edge)) _nodeChanges.Add(edge.StartNode == id ? edge.EndNode : edge.StartNode);
        }

        private void IndexNode(EntityId id)
        {
            if (_nodeTiles.TryGetValue(id, out int old))
            {
                _nodes[old].Remove(id); _nodeTiles.Remove(id); Dirty(old);
            }
            if (_bendOwners.TryGetValue(id, out var owners))
            {
                foreach (int owner in owners)
                {
                    var runs = _bendRuns[owner];
                    for (int i = runs.Count - 1; i >= 0; i--)
                        if (runs[i].Junction.NodeId == id) runs.RemoveAt(i);
                    Dirty(owner);
                }
                _bendOwners.Remove(id);
            }
            if (!_net.TryGetNode(id, out var node)) return;
            if (_contextEdges != null)
            {
                var edges = _net.ConnectedEdges(id);
                int i = 0;
                while (i < edges.Count && _contextEdges.Contains(edges[i])) i++;
                if (i == edges.Count) return;
            }
            var layout = JunctionSolver.Layout(_net, id, forRendering: true);
            if (layout.Kind == JunctionKind.Bend) IndexBend(layout);
            else
            {
                int tile = Tile(node.Position.X, node.Position.Z);
                _nodeTiles.Add(id, tile);
                if (!_nodes.TryGetValue(tile, out var list)) _nodes.Add(tile, list = new List<EntityId>());
                list.Add(id); Dirty(tile);
            }
            _net.GetConnectedEdges(id, _ids);
            foreach (var edge in _ids) _edgeChanges.Add(edge);
        }

        private void IndexBend(JunctionGeometry junction)
        {
            var owners = new List<int>();
            _bendOwners.Add(junction.NodeId, owners);
            int segments = junction.Bend.Segments(junction.Arms[0].HalfWidth);
            int previous = -1, from = 0;
            for (int i = 0; i < segments; i++)
            {
                var mid = junction.Bend.Point((i + .5f) / segments, 0);
                int tile = Tile(mid.X, mid.Z);
                if (tile == previous) continue;
                if (previous >= 0) AddRun(previous, from, i);
                previous = tile; from = i;
            }
            AddRun(previous, from, segments);

            void AddRun(int tile, int first, int last)
            {
                if (!_bendRuns.TryGetValue(tile, out var list)) _bendRuns.Add(tile, list = new List<BendRun>());
                list.Add(new BendRun { Junction = junction, From = first, To = last, Segments = segments });
                if (!owners.Contains(tile)) owners.Add(tile);
                Dirty(tile);
            }
        }
        private void IndexEdge(EntityId id)
        {
            if (_contextEdges?.Contains(id) == true) return;
            _waterSpans.Remove(id);
            if (_owners.TryGetValue(id, out var owners))
            {
                foreach (int tile in owners)
                {
                    var runs = _runs[tile];
                    for (int i = runs.Count - 1; i >= 0; i--) if (runs[i].Edge == id) runs.RemoveAt(i);
                    DirtyRoad(tile);
                }
                owners.Clear();
            }
            if (!_net.TryGetEdge(id, out var edge)) { _owners.Remove(id); return; }
            if (owners == null) _owners.Add(id, owners = new List<int>());
            JunctionSolver.GetRenderEdgeMouths(_net, edge, out var startMouth, out var endMouth, out bool throughStart, out bool throughEnd);
            float start = startMouth.TrimDistance, endTrim = endMouth.TrimDistance;
            if (start + endTrim > edge.Length)
            {
                float scale = (start + endTrim) > 1e-5f ? edge.Length / (start + endTrim) : 0f;
                start *= scale;
                endTrim *= scale;
            }
            float end = edge.Length - endTrim, from = start;
            float railStart = start > 0 && !_bendOwners.ContainsKey(edge.StartNode) ? start + JunctionSolver.GuardrailSetback : start;
            float railEnd = endTrim > 0 && !_bendOwners.ContainsKey(edge.EndNode) ? end - JunctionSolver.GuardrailSetback : end;
            // Canonical ownership is independent of display detail. Adjacent LODs sample the
            // exact same curve distance at a tile hand-off, including reversed edge seams.
            float medianStart = float.NegativeInfinity, medianEnd = float.PositiveInfinity;
            EntityId taperMain = default, startRamp = default, endRamp = default;
            bool taperAtStart = false;
            float paintPhase = 0;
            if (edge.Kind == RoadKind.Highway)
            {
                if (throughStart) startRamp = FindRamp(edge.StartNode);
                if (throughEnd) endRamp = FindRamp(edge.EndNode);
                if (startRamp.IsValid)
                {
                    var previousEdge = edge;
                    while (FindRamp(previousEdge.StartNode).IsValid)
                    {
                        _net.GetConnectedEdges(previousEdge.StartNode, _medianArms);
                        EntityId preceding = default;
                        foreach (var candidate in _medianArms)
                            if (_net.TryGetEdge(candidate, out var linked) && linked.Kind == RoadKind.Highway &&
                                linked.EndNode == previousEdge.StartNode) { preceding = candidate; break; }
                        if (!preceding.IsValid || preceding == edge.Id) break;
                        _net.TryGetEdge(preceding, out previousEdge);
                        paintPhase += previousEdge.Length;
                    }
                }
            }
            else if ((edge.LaneFlags & RoadNetworkV2.HighwayTaperFlag) != 0 && (throughStart || throughEnd))
            {
                taperAtStart = throughStart;
                var contact = taperAtStart ? edge.StartNode : edge.EndNode;
                var outward = edge.Curve.Tangent(taperAtStart ? 0 : 1) * (taperAtStart ? 1 : -1);
                _net.GetConnectedEdges(contact, _medianArms);
                float alignment = 0;
                foreach (var candidate in _medianArms)
                {
                    if (!_net.TryGetEdge(candidate, out var linked) || linked.Kind != RoadKind.Highway) continue;
                    bool first = linked.StartNode == contact;
                    float dot = Vec3.Dot(outward, linked.Curve.Tangent(first ? 0 : 1) * (first ? 1 : -1));
                    if (dot > alignment) { taperMain = candidate; alignment = dot; }
                }
            }
            float medianCutStart = 0f, medianCutEnd = 0f;
            if (RoadProfile.Get(edge).MedianHalfWidth > 0)
            {
                _net.GetConnectedEdges(edge.StartNode, _medianArms);
                if (_medianArms.Count >= 3 && !throughStart) medianStart = start + JunctionSolver.JunctionMedianSetback;
                else if (startMouth.MedianSetback > 0) medianStart = start + startMouth.MedianSetback;
                _net.GetConnectedEdges(edge.EndNode, _medianArms);
                if (_medianArms.Count >= 3 && !throughEnd) medianEnd = end - JunctionSolver.JunctionMedianSetback;
                else if (endMouth.MedianSetback > 0) medianEnd = end - endMouth.MedianSetback;
                if (RoadProfile.TryGetMedianOpeningSpan(edge, medianStart, edge.Length - medianEnd, out float cs, out float ce))
                {
                    medianCutStart = cs;
                    medianCutEnd = ce;
                }
            }
            int previous = -1;
            for (float s = start; s < end;)
            {
                float next = Mathf.Min(end, s + 4);
                edge.Curve.SampleAtDistance((s + next) / 2, out var mid, out _);
                int tile = Tile(mid.X, mid.Z);
                if (tile != previous)
                {
                    if (previous >= 0) AddRun(previous, from, s);
                    previous = tile; from = s;
                }
                s = next;
            }
            if (previous >= 0) AddRun(previous, from, end);
            void AddRun(int tile, float a, float b)
            {
                if (!_runs.TryGetValue(tile, out var list)) _runs.Add(tile, list = new List<Run>());
                list.Add(new Run { Edge = id, From = a, To = b,
                    MedianStart = medianStart, MedianEnd = medianEnd,
                    MedianCutStart = medianCutStart, MedianCutEnd = medianCutEnd,
                    RailStart = Mathf.Max(a, railStart), RailEnd = Mathf.Min(b, railEnd), PaintPhase = paintPhase,
                    TaperMain = taperMain, TaperAtStart = taperAtStart, StartRamp = startRamp, EndRamp = endRamp,
                    First = a == start, Last = b == end });
                if (!owners.Contains(tile)) owners.Add(tile);
                DirtyRoad(tile);
            }

            EntityId FindRamp(EntityId node)
            {
                _net.GetConnectedEdges(node, _medianArms);
                foreach (var id in _medianArms)
                    if (_net.TryGetEdge(id, out var linked) && (linked.LaneFlags & RoadNetworkV2.HighwayTaperFlag) != 0)
                        return id;
                return default;
            }
        }

        internal void Refresh(Camera camera, int blockBudget = 4, float? constructionDt = null)
        {
            foreach (var id in _nodeChanges) IndexNode(id);
            _nodeChanges.Clear();
            foreach (var id in _edgeChanges) IndexEdge(id);
            _edgeChanges.Clear();
            var view = camera.projectionMatrix * camera.worldToCameraMatrix;
            if (_visibilityDirty || view != _lastView)
            {
                _lastView = view;
                _visibilityDirty = false;
                GeometryUtility.CalculateFrustumPlanes(camera, _planes);
                RefreshVisibility(camera.transform.position);
            }
            _blocks.Clear(); _blocks.AddRange(_dirty);
            bool animate = blockBudget != int.MaxValue;
            int blocksPerFrame = blockBudget;
            if (animate && _blockSize > SmallBlockSize && blockBudget > 0)
            {
                // A far mesh is replaced as one block. Keep roughly the same tile
                // budget as on the small map and show the nearby ground first.
                blocksPerFrame = Math.Max(1, blockBudget * SmallBlockSize * SmallBlockSize / (_blockSize * _blockSize));
                if (_blocks.Count > 1)
                {
                    _viewPosition = camera.transform.position;
                    _blocks.Sort(_compareBlockDistance);
                }
            }
            for (int i = 0; i < _blocks.Count && i < blocksPerFrame; i++)
            {
                int block = _blocks[i]; _dirty.Remove(block);
                int x0 = block % _blockCount * _blockSize, z0 = block / _blockCount * _blockSize;
                for (int z = z0; z < Math.Min(_count, z0 + _blockSize); z++)
                    for (int x = x0; x < Math.Min(_count, x0 + _blockSize); x++)
                    {
                        int key = z * _count + x;
                        if (!_nearDirty.Remove(key)) continue;
                        _mesh.Begin(key, animate);
                        if (_lod[key] >= ChunkDetail.Overview) BuildTile(key, _lod[key]);
                        _mesh.End();
                    }
                if (_farDirty.Remove(block))
                {
                    _mesh.Begin(_lod.Length + block, false);
                    for (int z = z0; z < Math.Min(_count, z0 + _blockSize); z++)
                        for (int x = x0; x < Math.Min(_count, x0 + _blockSize); x++)
                        {
                            int key = z * _count + x;
                            if (_lod[key] == ChunkDetail.Far) BuildTile(key, ChunkDetail.Far);
                        }
                    _mesh.End();
                }
            }
            float realDt = Time.unscaledDeltaTime;
            _mesh.Tick(realDt);
            _buildings?.Refresh(realDt, constructionDt ?? realDt);
        }

        private int CompareBlockDistance(int a, int b)
        {
            int order = BlockDistance(a).CompareTo(BlockDistance(b));
            return order != 0 ? order : a.CompareTo(b);
        }

        private float BlockDistance(int block)
        {
            int x = block % _blockCount * _blockSize, z = block / _blockCount * _blockSize;
            float dx = Mathf.Max(0, Mathf.Max(x * ChunkSize - _viewPosition.x,
                _viewPosition.x - Math.Min(_count, x + _blockSize) * ChunkSize));
            float dz = Mathf.Max(0, Mathf.Max(z * ChunkSize - _viewPosition.z,
                _viewPosition.z - Math.Min(_count, z + _blockSize) * ChunkSize));
            return dx * dx + dz * dz;
        }

        internal void SetDetailDistance(float fullEnterMeters)
        {
            var distances = new DetailDrawDistances(fullEnterMeters);
            if (distances.FullEnter == _detailDistances.FullEnter) return;
            _detailDistances = distances;
            _visibilityDirty = true;
        }

#if XCITY_CAPTURE_PREVIEW
        internal void EnableTrailerDetail()
        {
            _trailerDetail = true;
            _visibilityDirty = true;
            _buildings?.EnableTrailerDetail();
        }

        internal void FlushTrailerDetail(Camera camera, float constructionDt)
        {
            // One unbounded refresh consumes every dirty block for the current frustum.
            Refresh(camera, int.MaxValue, constructionDt);
            if (_dirty.Count != 0 || _nearDirty.Count != 0 || _farDirty.Count != 0)
                throw new InvalidOperationException("Trailer visibility still has queued chunks.");
        }
#endif

        private void RefreshVisibility(Vector3 eye)
        {
            float fullEnterSq = _detailDistances.FullEnter * _detailDistances.FullEnter;
            float fullExitSq = _detailDistances.FullExit * _detailDistances.FullExit;
            float overviewEnterSq = _detailDistances.OverviewEnter * _detailDistances.OverviewEnter;
            float overviewExitSq = _detailDistances.OverviewExit * _detailDistances.OverviewExit;
#if XCITY_CAPTURE_PREVIEW
            if (_trailerDetail)
            {
                fullEnterSq = TrailerFullEnter * TrailerFullEnter;
                fullExitSq = TrailerFullExit * TrailerFullExit;
                overviewEnterSq = TrailerOverviewEnter * TrailerOverviewEnter;
                overviewExitSq = TrailerOverviewExit * TrailerOverviewExit;
            }
#endif
            for (int bz = 0; bz < _blockCount; bz++)
                for (int bx = 0; bx < _blockCount; bx++)
                {
                    int x0 = bx * _blockSize, z0 = bz * _blockSize;
                    int x1 = Math.Min(_count, x0 + _blockSize), z1 = Math.Min(_count, z0 + _blockSize);
                    int block = bz * _blockCount + bx;
                    // The block encloses every padded tile bound. Height edits can expand
                    // this bound but never cause a previously rendered tile to be missed.
                    float low = _blockMins[block], high = _blockMaxes[block] + DetailDrawDistances.TallestStructure;
                    var center = new Vector3((x0 + x1) * ChunkSize * .5f, (low + high) * .5f, (z0 + z1) * ChunkSize * .5f);
                    var size = new Vector3((x1 - x0 + 2) * ChunkSize, high - low + 160, (z1 - z0 + 2) * ChunkSize);
                    bool visible = GeometryUtility.TestPlanesAABB(_planes, new Bounds(center, size));
                    float dx = Mathf.Max(0, Mathf.Max(x0 * ChunkSize - eye.x, eye.x - x1 * ChunkSize));
                    float dz = Mathf.Max(0, Mathf.Max(z0 * ChunkSize - eye.z, eye.z - z1 * ChunkSize));
                    bool near = dx * dx + dz * dz < fullExitSq;
                    if (!visible && !near && !_visibleBlocks[block]) continue;
                    _visibleBlocks[block] = visible || near;
                    for (int z = z0; z < z1; z++)
                        for (int x = x0; x < x1; x++)
                        {
                            int tile = z * _count + x;
                            var p = new Vector3((x + .5f) * ChunkSize, _centerHeights[tile], (z + .5f) * ChunkSize);
                            var old = _lod[tile];
                            float overviewSq = old == ChunkDetail.Overview ? overviewExitSq : overviewEnterSq;
                            float distance = (eye - p).sqrMagnitude;
                            // Tile boxes reach the tallest roof, so a tower whose base leaves the frame stays drawn.
                            var tall = new Bounds(p + Vector3.up * (DetailDrawDistances.TallestStructure * .5f),
                                new Vector3(96, DetailDrawDistances.TallestStructure + 160, 96));
                            // fullSq equals the KeepsFull radius except in trailer mode, which widens it for visible tiles only.
                            float fullSq = old == ChunkDetail.Full ? fullExitSq : fullEnterSq;
                            var detail = _detailDistances.KeepsFull(distance, old == ChunkDetail.Full) ? ChunkDetail.Full :
                                !visible || !GeometryUtility.TestPlanesAABB(_planes, tall) ? ChunkDetail.Hidden :
                                distance < fullSq ? ChunkDetail.Full :
                                distance < overviewSq ? ChunkDetail.Overview : ChunkDetail.Far;
#if XCITY_CAPTURE_PREVIEW
                            // Keep the built-up skyline and road markings at full fidelity across the bay.
                            if (_trailerDetail && (detail is ChunkDetail.Overview or ChunkDetail.Far) &&
                                (_runs.ContainsKey(tile) || _nodes.ContainsKey(tile) || _buildings?.HasBuildingsInChunk(x, z) == true))
                                detail = ChunkDetail.Full;
#endif
                            if (detail == old) continue;
                            Dirty(tile);
                            _lod[tile] = detail;
                            Dirty(tile);
                        }
                }
        }

        private void BuildTile(int key, ChunkDetail detail)
        {
            var terrainDetail = detail;
#if XCITY_CAPTURE_PREVIEW
            // Overview already uses the full height field. Keep its tree density at Full too.
            if (_trailerDetail && detail == ChunkDetail.Overview) terrainDetail = ChunkDetail.Full;
#endif
            if (!_overlay) _terrain?.Build(key % _count, key / _count, terrainDetail, _mesh, _net);
            if (_runs.TryGetValue(key, out var runs))
                foreach (var run in runs)
                    if (_net.TryGetEdge(run.Edge, out var edge)) BuildEdgeRibbon(edge, run, detail);
            if (_bendRuns.TryGetValue(key, out var bends))
                foreach (var bend in bends) BuildBendRibbon(bend, detail);
            if (_nodes.TryGetValue(key, out var nodes))
                foreach (var id in nodes) BuildJunctionMesh(id, detail);
        }

        private readonly struct Section
        {
            internal readonly Vector3 Center, Right;
            private readonly ContinuousHeightmap _ground;
            internal Section(RoadEdge edge, float s, ContinuousHeightmap ground = null)
            {
                edge.Curve.SampleAtDistance(s, out var p, out var t);
                Center = Vector(p) + Vector3.up * Lift;
                Right = new Vector3(t.Z, 0, -t.X).normalized;
                _ground = ground;
            }
            internal Section(RoadBend bend, float fraction, ContinuousHeightmap ground = null)
            {
                bend.Sample(fraction, 0, out var p, out var t);
                Center = Vector(p) + Vector3.up * Lift;
                Right = new Vector3(t.Z, 0, -t.X).normalized;
                _ground = ground;
            }
            internal bool HasGround => _ground != null;
            internal Vector3 At(float offset, float height = 0)
            {
                return ClampToGround(Center + Right * offset, height);
            }
            internal Vector3 ClampToGround(Vector3 p, float height = 0)
            {
                if (_ground != null)
                {
                    float floorY = _ground.SampleHeight(p.x, p.z) + Lift;
                    if (p.y < floorY) p.y = floorY;
                }
                p.y += height;
                return p;
            }
        }

        private void Band(Section a, Section b, float left, float right, float height, Color32 color, bool wet = false)
            => Band(a, b, left, right, left, right, height, color, wet);

        private void Band(Section a, Section b, float leftA, float rightA, float leftB, float rightB, float height, Color32 color, bool wet = false)
        {
            if (!JunctionSolver.ClampRibbonQuad(
                new Vec3(a.Center.x, a.Center.y, a.Center.z), new Vec3(a.Right.x, a.Right.y, a.Right.z), leftA, rightA,
                new Vec3(b.Center.x, b.Center.y, b.Center.z), new Vec3(b.Right.x, b.Right.y, b.Right.z), leftB, rightB,
                out var c0, out var c1, out var c2, out var c3, out bool collapsedLeft, out bool collapsedRight))
                return;

            var p0 = a.ClampToGround(Vector(c0), height);
            var p1 = b.ClampToGround(Vector(c1), height);
            var p2 = b.ClampToGround(Vector(c2), height);
            var p3 = a.ClampToGround(Vector(c3), height);
            if (collapsedLeft)
            {
                var mesh = _mesh.Reserve(3);
                mesh.WetSurface = wet;
                mesh.AddTriangle(p0, p2, p3, Vector3.up, color);
                mesh.WetSurface = false;
            }
            else if (collapsedRight)
            {
                var mesh = _mesh.Reserve(3);
                mesh.WetSurface = wet;
                mesh.AddTriangle(p0, p1, p2, Vector3.up, color);
                mesh.WetSurface = false;
            }
            else
            {
                var mesh = _mesh.Reserve(4);
                mesh.WetSurface = wet;
                mesh.AddQuad(p0, p1, p2, p3, Vector3.up, color);
                mesh.WetSurface = false;
            }
        }

        private void MedianBand(RoadEdge edge, Run run, float from, float to, float radius, ChunkDetail detail)
        {
            bool hasCut = run.MedianCutEnd > run.MedianCutStart + 0.1f;
            if (!hasCut)
            {
                MedianSegment(edge, run.MedianStart, run.MedianEnd, from, to, radius, false, false, detail);
                return;
            }
            if (run.MedianCutStart > run.MedianStart + 0.25f)
                MedianSegment(edge, run.MedianStart, run.MedianCutStart, from, to, radius, false, true, detail);
            if (run.MedianEnd > run.MedianCutEnd + 0.25f)
                MedianSegment(edge, run.MedianCutEnd, run.MedianEnd, from, to, radius, true, false, detail);
        }

        private void MedianSegment(RoadEdge edge, float segStart, float segEnd, float from, float to, float radius,
            bool warnStartNose, bool warnEndNose, ChunkDetail detail)
        {
            const float curbH = 0.20f;
            const float planterH = 0.16f;
            const float barrierH = 0.56f;
            const float barrierRamp = 1.2f;
            const float accentStep = 3.0f;

            float segLen = segEnd - segStart;
            if (segLen <= 0.25f) return;
            float noseLen = Mathf.Min(radius, segLen * 0.45f);
            float s = Mathf.Max(from, segStart);
            float end = Mathf.Min(to, segEnd);
            bool highway = edge.Kind == RoadKind.Highway;
            var groundMap = edge.Elevation == RoadElevationMode.Ground ? _map : null;
            Color32 planterColor = highway ? MedianCurbSide : Median;

            float rampStart = segStart + noseLen + barrierRamp;
            float rampEnd = segEnd - noseLen - barrierRamp;
            while (s < end - 0.0001f)
            {
                float next = end;
                bool inStartNose = s < segStart + noseLen - 0.0001f;
                bool inEndNose = s >= segEnd - noseLen - 0.0001f;
                if (inStartNose)
                    next = Mathf.Min(end, Mathf.Min(segStart + noseLen, s + 0.25f));
                else if (inEndNose)
                    next = Mathf.Min(end, s + 0.25f);
                else
                {
                    float bodyLimit = Mathf.Min(end, segEnd - noseLen);
                    if (s < rampStart - 0.0001f)
                        next = Mathf.Min(bodyLimit, rampStart);
                    else if (s < rampEnd - 0.0001f)
                        next = Mathf.Min(bodyLimit, rampEnd);
                    else
                        next = bodyLimit;
                    if (detail != ChunkDetail.Far)
                    {
                        float nextAccent = (Mathf.Floor(s / accentStep) + 1f) * accentStep;
                        if (nextAccent > s + 0.05f && nextAccent < next) next = nextAccent;
                    }
                }
                if (next <= s + 0.0001f) next = end;

                var a = new Section(edge, s, groundMap);
                var b = new Section(edge, next, groundMap);
                float w = Width(s), v = Width(next);
                float midS = (s + next) * 0.5f;
                bool isNose = inStartNose || inEndNose;
                bool isWarnNose = (inStartNose && warnStartNose) || (inEndNose && warnEndNose);

                // Outer raised concrete curb side faces (0 -> curbH) for crisp 3D AO pop
                Color32 sideColor = isWarnNose
                    ? (((int)Mathf.Floor(midS * 2.5f) & 1) == 0 ? MedianWarnYellow : MedianWarnDark)
                    : MedianCurbSide;
                if (w > 0.001f || v > 0.001f)
                {
                    _mesh.Reserve(4).AddQuad(a.At(-w, 0f), b.At(-v, 0f), b.At(-v, curbH), a.At(-w, curbH), -a.Right, sideColor);
                    _mesh.Reserve(4).AddQuad(a.At(w, 0f), b.At(v, 0f), b.At(v, curbH), a.At(w, curbH), a.Right, sideColor);
                }

                if (isNose || w < radius * 0.88f || v < radius * 0.88f)
                {
                    Color32 capColor = isWarnNose
                        ? (((int)Mathf.Floor(midS * 2.5f) & 1) == 0 ? MedianWarnYellow : MedianWarnDark)
                        : MedianCurbTop;
                    if (w <= 0.001f)
                        _mesh.Reserve(3).AddTriangle(a.At(0f, curbH), b.At(-v, curbH), b.At(v, curbH), Vector3.up, capColor);
                    else if (v <= 0.001f)
                        _mesh.Reserve(3).AddTriangle(a.At(-w, curbH), b.At(0f, curbH), a.At(w, curbH), Vector3.up, capColor);
                    else
                        _mesh.Reserve(4).AddQuad(a.At(-w, curbH), b.At(-v, curbH), b.At(v, curbH), a.At(w, curbH), Vector3.up, capColor);
                }
                else
                {
                    float curbRim = Mathf.Min(0.22f, radius * 0.25f);
                    float baseHalf = Mathf.Min(0.22f, Mathf.Max(0.12f, (radius - curbRim) * 0.44f));
                    float topHalf = baseHalf * 0.48f;
                    bool hasPlanter = radius >= 0.72f && (radius - curbRim - baseHalf) > 0.08f;

                    float hA = BarrierHeight(s);
                    float hB = BarrierHeight(next);
                    float baseY = hasPlanter ? planterH : curbH;

                    if (hasPlanter)
                    {
                        // Outer concrete curb rims
                        Band(a, b, -w, -w + curbRim, curbH, MedianCurbTop);
                        Band(a, b, w - curbRim, w, curbH, MedianCurbTop);
                        // Recessed landscaped green planter (or concrete apron on Highway)
                        Band(a, b, -w + curbRim, -baseHalf, planterH, planterColor);
                        Band(a, b, baseHalf, w - curbRim, planterH, planterColor);
                    }
                    else
                    {
                        Band(a, b, -w, w, curbH, MedianCurbTop);
                    }

                    // Central raised Jersey-style concrete barrier spine
                    _mesh.Reserve(4).AddQuad(a.At(-baseHalf, baseY), b.At(-baseHalf, baseY), b.At(-topHalf, hB), a.At(-topHalf, hA), -a.Right, MedianBarrierSide);
                    _mesh.Reserve(4).AddQuad(a.At(baseHalf, baseY), b.At(baseHalf, baseY), b.At(topHalf, hB), a.At(topHalf, hA), a.Right, MedianBarrierSide);
                    Color32 topCol = detail == ChunkDetail.Far
                        ? MedianBarrierTop
                        : (((int)Mathf.Floor(midS / accentStep) & 1) == 0 ? MedianAccentWhite : MedianAccentRed);
                    _mesh.Reserve(4).AddQuad(a.At(-topHalf, hA), b.At(-topHalf, hB), b.At(topHalf, hB), a.At(topHalf, hA), Vector3.up, topCol);
                }
                s = next;
            }

            float Width(float distance)
            {
                float inset = Mathf.Min(distance - segStart, segEnd - distance);
                float x = Mathf.Max(0f, noseLen - inset);
                if (noseLen <= 0.001f) return radius;
                float t = Mathf.Sqrt(Mathf.Max(0f, noseLen * noseLen - x * x)) / noseLen;
                return radius * t;
            }

            float BarrierHeight(float distance)
            {
                float inset = Mathf.Min(distance - segStart, segEnd - distance) - noseLen;
                float ramp = Mathf.Clamp01(inset / barrierRamp);
                return Mathf.Lerp(curbH, barrierH, ramp);
            }
        }

        private void BuildBendMedian(Section a, Section b, float radius, bool highway)
        {
            const float curbH = 0.20f;
            const float planterH = 0.16f;
            const float barrierH = 0.56f;
            float curbRim = Mathf.Min(0.22f, radius * 0.25f);
            float baseHalf = Mathf.Min(0.22f, Mathf.Max(0.12f, (radius - curbRim) * 0.44f));
            float topHalf = baseHalf * 0.48f;
            bool hasPlanter = radius >= 0.72f && (radius - curbRim - baseHalf) > 0.08f;
            float baseY = hasPlanter ? planterH : curbH;

            Side(a, b, -radius, 0f, curbH, MedianCurbSide, -1);
            Side(a, b, radius, 0f, curbH, MedianCurbSide, 1);
            if (hasPlanter)
            {
                Band(a, b, -radius, -radius + curbRim, curbH, MedianCurbTop);
                Band(a, b, radius - curbRim, radius, curbH, MedianCurbTop);
                Color32 fill = highway ? MedianCurbSide : Median;
                Band(a, b, -radius + curbRim, -baseHalf, planterH, fill);
                Band(a, b, baseHalf, radius - curbRim, planterH, fill);
            }
            else
            {
                Band(a, b, -radius, radius, curbH, MedianCurbTop);
            }
            _mesh.Reserve(4).AddQuad(a.At(-baseHalf, baseY), b.At(-baseHalf, baseY), b.At(-topHalf, barrierH), a.At(-topHalf, barrierH), -a.Right, MedianBarrierSide);
            _mesh.Reserve(4).AddQuad(a.At(baseHalf, baseY), b.At(baseHalf, baseY), b.At(topHalf, barrierH), a.At(topHalf, barrierH), a.Right, MedianBarrierSide);
            Band(a, b, -topHalf, topHalf, barrierH, MedianBarrierTop);
        }

        private void Side(Section a, Section b, float offset, float bottom, float top, Color32 color, int facing)
        {
            var aBot = a.At(offset, bottom);
            var bBot = b.At(offset, bottom);
            float fwdX = b.Center.x - a.Center.x, fwdZ = b.Center.z - a.Center.z;
            if ((bBot.x - aBot.x) * fwdX + (bBot.z - aBot.z) * fwdZ <= 1e-6f) return;
            _mesh.Reserve(4).AddQuad(aBot, bBot, b.At(offset, top), a.At(offset, top), a.Right * facing, color);
        }

        private void BuildEdgeRibbon(RoadEdge edge, Run run, ChunkDetail detail)
        {
            if (edge.Elevation == RoadElevationMode.Tunnel && !_overlay) return;
            var profile = RoadProfile.Get(edge);
            float r = profile.RoadwayHalfWidth;
            bool full = detail == ChunkDetail.Full;
            bool deck = edge.Elevation is RoadElevationMode.Elevated or RoadElevationMode.Bridge;
            var groundMap = edge.Elevation == RoadElevationMode.Ground ? _map : null;
            bool shapedRamp = edge.Kind == RoadKind.HighwayRamp && (edge.EditFlags & RoadEditFlags.ShapedHighwayRamp) != 0;
            bool taper = _net.TryGetEdge(run.TaperMain, out var main);
            if (shapedRamp || deck && edge.Kind == RoadKind.Highway)
                _net.QueryEdgesInBounds(edge.Curve.ComputeBounds2D(r + 23f), _rampHighways);
            bool suppressStructure = edge.Elevation == RoadElevationMode.Bridge && _bridgePreviewEdges.Contains(edge.Id);
            var spans = !suppressStructure && edge.Elevation == RoadElevationMode.Bridge && edge.Bridge.Style == RoadBridgeStyle.Legacy
                ? BridgeSpans(edge) : null;
            var a = new Section(edge, run.From, groundMap);
            for (float s = run.From; s < run.To;)
            {
                float next = Mathf.Min(run.To, s + (full ? 4 : detail == ChunkDetail.Overview ? 8 : 16));
                var b = new Section(edge, next, groundMap);
                if (Vector3.Dot(a.Right, b.Right) < .9998f)
                {
                    next = Mathf.Min(next, s + (full ? 1 : detail == ChunkDetail.Overview ? 3 : 6));
                    b = new Section(edge, next, groundMap);
                }
                bool taperSpan = !shapedRamp && taper && (run.TaperAtStart ? s : edge.Length - next) < 60;
                RoadEdge beside = default;
                bool besideHighway = shapedRamp && FindAdjacentHighway(edge, a, out beside);
                if (besideHighway)
                {
                    next = Mathf.Min(next, s + 1);
                    b = new Section(edge, next, groundMap);
                    BuildTaperStrip(a, b, beside, r, detail, deck, profile.TravelHalfWidth);
                    BuildRampGore(a, b, beside, r, s, next, detail);
                }
                else if (taperSpan)
                {
                    next = Mathf.Min(next, s + 1);
                    b = new Section(edge, next, groundMap);
                    BuildTaperStrip(a, b, main, r, detail, deck);
                }
                else
                {
                    BuildRoadBands(a, b, profile, paintParking: detail != ChunkDetail.Far);
                    if (shapedRamp && detail != ChunkDetail.Far)
                        PaintRampShoulders(a, b, profile.TravelHalfWidth);
                    if (groundMap != null && !_overlay && profile.SidewalkWidth > 0)
                        BuildQuay(a, b, profile.HalfWidth, detail);
                }
                if (profile.MedianHalfWidth > 0)
                    MedianBand(edge, run, s, next, profile.MedianHalfWidth, detail);
                if (deck && !taperSpan && !besideHighway)
                {
                    BuildStructure(a, b, profile.HalfWidth, profile.HalfWidth, ArchDepth(a, s, spans), ArchDepth(b, next, spans));
                    if (!suppressStructure && edge.Bridge.Style == RoadBridgeStyle.ConcreteGirder)
                        BuildConcreteGirders(a, b, profile.HalfWidth);
                }
                s = next; a = b;
            }
            if (detail != ChunkDetail.Far && edge.Kind != RoadKind.Pedestrian)
            {
                if (JunctionSolver.TryGetRoundaboutCenter(_net, edge, out var center))
                    PaintRoundabout(edge, profile, center, run.From, run.To, detail);
                else
                    Paint(edge, run, profile);
            }
            if (full && edge.Elevation != RoadElevationMode.Tunnel)
            {
                bool divided = RoadProfile.UsesCenterMedianStreetlights(profile, edge);
                if (divided || profile.SidewalkWidth > 0f)
                {
                    float offset = RoadProfile.StreetlightLateralOffset(profile, divided);
                    for (int mark = Mathf.CeilToInt(run.From / 18); mark * 18 < run.To; mark++)
                    {
                        float s = mark * 18;
                        if (s < 5 || s > edge.Length - 5) continue;
                        if (divided && (s < run.MedianStart || s > run.MedianEnd)) continue;
                        if (divided && run.MedianCutEnd > run.MedianCutStart + 0.1f &&
                            s >= run.MedianCutStart - 2f && s <= run.MedianCutEnd + 2f)
                            continue;
                        var cut = new Section(edge, s, groundMap);
                        var foot = cut.At(offset, divided ? 0.20f : Curb);
                        if (mark % 2 == 0 || !profile.HasTreesDecoration || edge.Kind == RoadKind.Highway || edge.Elevation != RoadElevationMode.Ground)
                        {
                            Lamp(foot, -cut.Right, divided);
                            if (!_overlay)
                            {
                                float lane = divided ? (profile.MedianHalfWidth + r) * .5f : Mathf.Clamp(offset * .57f, -r + .4f, r - .4f);
                                WetLampPool(edge, s, groundMap, lane);
                                if (divided) WetLampPool(edge, s, groundMap, -lane);
                            }
                        }
                        else TreeMeshFactory.AddStreetTree(_mesh.Reserve(4000), foot, .55f, (uint)(mark + edge.Id.Index * 67), 2.3f);
                    }
                }
            }
            if (deck)
            {
                BuildGuardrails(edge, run, profile, detail);
                if (!suppressStructure) Supports(edge, run, profile, detail);
                if (edge.Kind == RoadKind.Pedestrian && detail != ChunkDetail.Far)
                    BuildPedestrianOverpassStairs(edge, run, profile);
            }
        }

        private bool FindAdjacentHighway(RoadEdge ramp, Section section, out RoadEdge highway)
        {
            highway = default;
            var point = new Vec2(section.Center.x, section.Center.z);
            float best = float.PositiveInfinity;
            foreach (var id in _rampHighways)
            {
                if (!_net.TryGetEdge(id, out var edge) || edge.Kind != RoadKind.Highway || edge.Elevation != ramp.Elevation)
                    continue;
                float limit = RoadProfile.Get(edge).RoadwayHalfWidth + RoadProfile.Get(ramp).RoadwayHalfWidth + 6;
                edge.Curve.ClosestPoint(point, out float t, out float distance);
                if (distance > limit * limit || distance >= best) continue;
                var p = edge.Curve.Evaluate(t);
                var forward = edge.Curve.Tangent(t);
                var direction = new Vector3(forward.X, 0, forward.Z).normalized;
                if (Mathf.Abs(p.Y + Lift - section.Center.y) > 1 ||
                    Mathf.Abs(Vector3.Dot(section.Right, direction)) > .7f ||
                    Mathf.Abs(Vector3.Dot(section.Center - Vector(p), direction)) > 1.5f) continue;
                best = distance;
                highway = edge;
            }
            return highway.Id.IsValid;
        }

        private void BuildRampGore(Section a, Section b, RoadEdge highway, float halfWidth, float from, float to, ChunkDetail detail)
        {
            Mouth(a, out var roadA, out var rampA, out float gapA);
            Mouth(b, out var roadB, out var rampB, out float gapB);
            if (gapA <= 0 && gapB <= 0) return;
            var mesh = _mesh.Reserve(4);
            mesh.WetSurface = true;
            mesh.AddQuad(roadA, roadB, rampB, rampA, Vector3.up, Asphalt);
            mesh.WetSurface = false;
            if (detail == ChunkDetail.Far) return;

            var lift = Vector3.up * .025f;
            EdgeLine(roadA, roadB, rampA, rampB);
            EdgeLine(rampA, rampB, roadA, roadB);
            if (Mathf.Max(gapA, gapB) < .5f) return;

            const float period = 4f, stripe = .28f;
            var centerA = (roadA + rampA) * .5f;
            var centerB = (roadB + rampB) * .5f;
            const float pointOffset = 1.1f;
            float firstMark = Mathf.Floor((from - pointOffset) / period) * period;
            for (float mark = firstMark; mark < to; mark += period)
            {
                if (mark + pointOffset + stripe <= from) continue;
                float start = Progress(mark), end = Progress(mark + stripe);
                float tipStart = Progress(mark + pointOffset), tipEnd = Progress(mark + pointOffset + stripe);
                var tip = Vector3.Lerp(centerA, centerB, tipStart) + lift;
                var tail = Vector3.Lerp(centerA, centerB, tipEnd) + lift;
                Stripe(roadA, roadB);
                Stripe(rampA, rampB);

                void Stripe(Vector3 p, Vector3 q)
                {
                    _mesh.Reserve(4).AddQuad(Vector3.Lerp(p, q, start) + lift,
                        Vector3.Lerp(p, q, end) + lift, tail, tip, Vector3.up, White);
                }
            }

            float Progress(float distance) => Mathf.Clamp01((distance - from) / (to - from));

            void EdgeLine(Vector3 p, Vector3 q, Vector3 innerP, Vector3 innerQ)
            {
                _mesh.Reserve(4).AddQuad(p + lift, q + lift,
                    q + Vector3.ClampMagnitude(innerQ - q, .12f) + lift,
                    p + Vector3.ClampMagnitude(innerP - p, .12f) + lift, Vector3.up, White);
            }

            void Mouth(Section section, out Vector3 motorwayEdge, out Vector3 rampEdge, out float gap)
            {
                var p = section.Center;
                highway.Curve.ClosestPoint(new Vec2(p.x, p.z), out float t, out _);
                var center = Vector(highway.Curve.Evaluate(t)) + Vector3.up * Lift;
                var forward = highway.Curve.Tangent(t);
                var normal = new Vector3(forward.Z, 0, -forward.X).normalized;
                if (Vector3.Dot(normal, p - center) < 0) normal = -normal;
                float side = Vector3.Dot(normal, section.Right) > 0 ? -1 : 1;
                rampEdge = section.At(side * halfWidth);
                motorwayEdge = section.ClampToGround(center + normal * RoadProfile.Get(highway).RoadwayHalfWidth);
                gap = Vector3.Dot(rampEdge - motorwayEdge, normal);
                if (gap <= 0) rampEdge = motorwayEdge;
            }
        }

        private void PaintRampShoulders(Section a, Section b, float laneHalf)
        {
            Band(a, b, -laneHalf - .07f, -laneHalf + .07f, .025f, White);
            Band(a, b, laneHalf - .07f, laneHalf + .07f, .025f, White);
        }

        private void BuildTaperStrip(Section a, Section b, RoadEdge main, float width, ChunkDetail detail, bool deck,
            float laneHalf = 0)
        {
            Clip(a, out var leftA, out var rightA, out float widthA, out bool joinedA);
            Clip(b, out var leftB, out var rightB, out float widthB, out bool joinedB);
            if (widthA + widthB <= .001f) return;
            var mesh = _mesh.Reserve(4);
            mesh.WetSurface = true;
            mesh.AddQuad(leftA, leftB, rightB, rightA, Vector3.up, Asphalt);
            mesh.WetSurface = false;
            if (deck)
            {
                var depth = Vector3.down * DeckThickness;
                _mesh.Reserve(4).AddQuad(leftA + depth, leftB + depth, rightB + depth, rightA + depth, Vector3.down, CurbFace);
                _mesh.Reserve(4).AddQuad(leftA + depth, leftB + depth, leftB, leftA, -a.Right, CurbFace);
                _mesh.Reserve(4).AddQuad(rightA + depth, rightB + depth, rightB, rightA, a.Right, CurbFace);
            }
            if (detail != ChunkDetail.Far && laneHalf > 0 &&
                Mathf.Min(widthA, widthB) >= 2 * width - .04f)
                PaintRampShoulders(a, b, laneHalf);
            else if (detail != ChunkDetail.Far && (joinedA || joinedB))
            {
                var lift = Vector3.up * .03f;
                float insetA = Mathf.Min(.15f, widthA * .35f), insetB = Mathf.Min(.15f, widthB * .35f);
                var offsetA = a.Right * insetA;
                var offsetB = b.Right * insetB;
                _mesh.Reserve(4).AddQuad(leftA + lift, leftB + lift, leftB + lift + offsetB, leftA + lift + offsetA, Vector3.up, White);
                _mesh.Reserve(4).AddQuad(rightA + lift - offsetA, rightB + lift - offsetB, rightB + lift, rightA + lift, Vector3.up, White);
            }

            void Clip(Section section, out Vector3 left, out Vector3 right, out float span, out bool joined)
            {
                var center = section.Center;
                var side = section.Right;
                JunctionSolver.ClipHighwayTaper(main, new Vec3(center.x, center.y - Lift, center.z),
                    new Vec3(side.x, 0, side.z), width, out float lo, out float hi, out float rise, out joined);
                span = hi - lo;
                left = section.At(lo, rise);
                right = section.At(hi, rise);
            }
        }

        private void BuildRoadBands(Section a, Section b, RoadProfile profile, bool paintParking)
        {
            float roadway = profile.RoadwayHalfWidth;
            float outer = profile.HalfWidth;
            var surfaceColor = profile.Kind == RoadKind.Pedestrian ? Paving : Asphalt;
            if (a.HasGround && roadway > 4.5f)
            {
                float median = profile.MedianHalfWidth;
                if (median > .05f && median < roadway - .25f)
                {
                    EmitAsphaltSpan(-roadway, -median);
                    Band(a, b, -median, median, 0f, surfaceColor, true);
                    EmitAsphaltSpan(median, roadway);
                }
                else
                {
                    EmitAsphaltSpan(-roadway, 0f);
                    EmitAsphaltSpan(0f, roadway);
                }
            }
            else
            {
                Band(a, b, -roadway, roadway, 0f, surfaceColor, true);
            }

            void EmitAsphaltSpan(float lo, float hi)
            {
                if (hi - lo > 5.5f)
                {
                    float mid = (lo + hi) * .5f;
                    Band(a, b, lo, mid, 0f, surfaceColor, true);
                    Band(a, b, mid, hi, 0f, surfaceColor, true);
                }
                else
                {
                    Band(a, b, lo, hi, 0f, surfaceColor, true);
                }
            }
            if (paintParking && profile.CurbParkingAllowed)
            {
                const float halfStripe = .08f;
                float edge = profile.TravelHalfWidth;
                Band(a, b, -edge - halfStripe, -edge + halfStripe, .025f, White);
                Band(a, b, edge - halfStripe, edge + halfStripe, .025f, White);
            }
            if (profile.SidewalkWidth <= 0) return;
            Band(a, b, -outer, -roadway, Curb, Paving);
            Band(a, b, roadway, outer, Curb, Paving);
            bool noParking = HasNoParkingCurb(profile);
            var curbColor = noParking ? NoParkingCurb : CurbFace;
            Side(a, b, -roadway, 0f, Curb, curbColor, 1);
            Side(a, b, roadway, 0f, Curb, curbColor, -1);
            if (noParking)
            {
                const float stripe = .08f;
                Band(a, b, -roadway - stripe, -roadway, Curb + .002f, curbColor);
                Band(a, b, roadway, roadway + stripe, Curb + .002f, curbColor);
            }
        }

        private static bool HasNoParkingCurb(RoadProfile profile) =>
            profile.ParkingShoulder > 0f && !profile.CurbParkingAllowed;

        private void BuildQuay(Section a, Section b, float width, ChunkDetail detail)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 normal = (a.Right + b.Right).normalized * side;
                Vector3 start = a.At(width * side, Curb), finish = b.At(width * side, Curb);
                Vector3 probe = normal * 1.35f;
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(start, finish) / 4f));
                for (int i = 0; i < steps; i++)
                {
                    Vector3 p = Vector3.Lerp(start, finish, i / (float)steps);
                    Vector3 q = Vector3.Lerp(start, finish, (i + 1) / (float)steps);
                    Vector3 wp = p + probe, wq = q + probe;
                    float waterP = _map.SampleWaterElevation(wp.x, wp.z);
                    float waterQ = _map.SampleWaterElevation(wq.x, wq.z);
                    float bedP = _map.SampleHeight(wp.x, wp.z), bedQ = _map.SampleHeight(wq.x, wq.z);
                    if (waterP - bedP < .15f || waterQ - bedQ < .15f ||
                        p.y - waterP < .55f || q.y - waterQ < .55f) continue;
                    var middle = (wp + wq) * .5f;
                    if (_map.WaterDepth(middle.x, middle.z) < .15f) continue;

                    bool railing = detail != ChunkDetail.Far;
                    var mesh = _mesh.Reserve(railing ? 52 : 20);
                    AppendQuayWallSegment(mesh, p, q, normal, waterP, waterQ, bedP, bedQ, railing);
                }
            }
        }

        internal static void AppendQuayWallSegment(MeshBuilder mesh, Vector3 p, Vector3 q, Vector3 normal,
            float waterP, float waterQ, float bedP, float bedQ, bool includeRailing)
        {
            var moss = new Color32(82, 102, 88, 255);
            var stone = new Color32(151, 154, 149, 255);
            var coping = new Color32(187, 184, 171, 255);
            var wetP = new Vector3(p.x, waterP + .16f, p.z);
            var wetQ = new Vector3(q.x, waterQ + .16f, q.z);
            var footP = new Vector3(p.x, bedP - .23f, p.z);
            var footQ = new Vector3(q.x, bedQ - .23f, q.z);
            var capP = p + Vector3.up * .13f;
            var capQ = q + Vector3.up * .13f;
            var inset = normal * .20f;
            mesh.AddQuad(footP, footQ, wetQ, wetP, normal, moss);
            mesh.AddQuadColors(wetP, wetQ, q, p, moss, moss, stone, stone, normal);
            mesh.AddQuad(p, q, capQ, capP, normal, coping);
            mesh.AddQuad(capP, capQ, capQ - inset, capP - inset, Vector3.up, coping);
            mesh.AddQuad(capQ - inset, capP - inset, p - inset, q - inset, -normal, coping);
            if (!includeRailing) return;
            var rail = Vector3.up * .75f - inset * .52f;
            AppendBeam(mesh, capP + rail, capQ + rail, .032f, Steel);
            var post = (capP + capQ) * .5f;
            AppendBeam(mesh, post - inset * .52f, post + rail, .045f, Steel);
        }

        internal static void BuildStandaloneQuayMesh(MeshBuilder mesh, ContinuousHeightmap terrain,
            in SavedStandaloneQuay quay, List<StreetlightGlowRendererV2.ExtraLamp> outLamps)
        {
            var start = new Vector3(quay.Start.X, quay.DeckY, quay.Start.Z);
            var end = new Vector3(quay.End.X, quay.DeckY, quay.End.Z);
            var delta = end - start;
            float length = delta.magnitude;
            if (length < 1f) return;

            var fwd = delta / length;
            var right = new Vector3(fwd.z, 0f, -fwd.x);
            float waterSign = quay.WaterSide >= 0 ? 1f : -1f;
            var waterNormal = right * waterSign;
            var landNormal = -waterNormal;
            float width = Mathf.Max(2.5f, quay.Width);

            var stoneDeck = new Color32(174, 170, 159, 255);
            var deckTrim = new Color32(154, 151, 142, 255);
            var lampIron = new Color32(62, 68, 74, 255);
            var lampLens = new Color32(248, 224, 168, 255);

            int steps = Mathf.Max(1, Mathf.CeilToInt(length / 4f));
            var probe = waterNormal * 1.35f;
            for (int i = 0; i < steps; i++)
            {
                Vector3 p = Vector3.Lerp(start, end, i / (float)steps);
                Vector3 q = Vector3.Lerp(start, end, (i + 1) / (float)steps);
                Vector3 wp = p + probe, wq = q + probe;

                float waterP = Mathf.Min(terrain.SampleWaterElevation(wp.x, wp.z), quay.DeckY - 0.35f);
                float waterQ = Mathf.Min(terrain.SampleWaterElevation(wq.x, wq.z), quay.DeckY - 0.35f);
                float bedP = Mathf.Min(terrain.SampleHeight(wp.x, wp.z), waterP - 0.45f);
                float bedQ = Mathf.Min(terrain.SampleHeight(wq.x, wq.z), waterQ - 0.45f);

                // Flip winding order when waterSide < 0 so outward wall normal faces the water.
                if (waterSign > 0f)
                    AppendQuayWallSegment(mesh, p, q, waterNormal, waterP, waterQ, bedP, bedQ, includeRailing: true);
                else
                    AppendQuayWallSegment(mesh, q, p, waterNormal, waterQ, waterP, bedQ, bedP, includeRailing: true);

                // Paved waterfront promenade deck extending behind the coping.
                Vector3 innerP = p + landNormal * 0.20f;
                Vector3 innerQ = q + landNormal * 0.20f;
                Vector3 backP = p + landNormal * width;
                Vector3 backQ = q + landNormal * width;
                if (waterSign > 0f)
                    mesh.AddQuad(innerP, innerQ, backQ, backP, Vector3.up, stoneDeck);
                else
                    mesh.AddQuad(innerQ, innerP, backP, backQ, Vector3.up, stoneDeck);

                // Back skirt grounding the promenade deck into the graded backfill.
                float backGroundP = Mathf.Min(quay.DeckY - 0.14f, terrain.SampleHeight(backP.x, backP.z) - 0.14f);
                float backGroundQ = Mathf.Min(quay.DeckY - 0.14f, terrain.SampleHeight(backQ.x, backQ.z) - 0.14f);
                var backBotP = new Vector3(backP.x, backGroundP, backP.z);
                var backBotQ = new Vector3(backQ.x, backGroundQ, backQ.z);
                if (waterSign > 0f)
                    mesh.AddQuad(backQ, backP, backBotP, backBotQ, landNormal, deckTrim);
                else
                    mesh.AddQuad(backP, backQ, backBotQ, backBotP, landNormal, deckTrim);

                // End caps closing the start and end faces of the quay promenade.
                if (i == 0)
                {
                    var footStart = new Vector3(p.x, bedP - 0.20f, p.z);
                    mesh.AddQuad(p, backP, backBotP, footStart, -fwd, deckTrim);
                }
                if (i == steps - 1)
                {
                    var footEnd = new Vector3(q.x, bedQ - 0.20f, q.z);
                    mesh.AddQuad(backQ, q, footEnd, backBotQ, fwd, deckTrim);
                }
            }

            // Promenade lampposts spaced along the quay and registered for night glow.
            const float lampSpacing = 16f;
            const float lampMargin = 4f;
            const float poleHeight = 4.4f;
            for (float s = lampMargin; s <= length - lampMargin; s += lampSpacing)
            {
                Vector3 foot = start + fwd * s + landNormal * 0.90f;
                mesh.AddCylinder(foot, 0.085f, 0.055f, poleHeight, 5, lampIron, true, lampIron);
                Vector3 head = foot + Vector3.up * poleHeight;
                mesh.AddBox(head + Vector3.up * 0.09f, new Vector3(0.38f, 0.10f, 0.38f), lampIron, lampIron);
                mesh.AddBox(head - Vector3.up * 0.06f, new Vector3(0.28f, 0.22f, 0.28f), lampLens, lampLens);

                if (outLamps != null)
                {
                    Vector3 poolCenter = foot + landNormal * Mathf.Min(1.2f, width * 0.35f);
                    outLamps.Add(new StreetlightGlowRendererV2.ExtraLamp(head, poolCenter, right, fwd, quay.DeckY, 2.6f, 6.2f));
                }
            }
        }

        private static void AppendBeam(MeshBuilder mesh, Vector3 start, Vector3 end, float half, Color32 color)
        {
            var axis = (end - start).normalized;
            var u = Vector3.Cross(axis, Mathf.Abs(axis.y) > .95f ? Vector3.right : Vector3.up).normalized * half;
            var v = Vector3.Cross(axis, u);
            for (int i = 0; i < 4; i++)
            {
                mesh.AddQuad(start + u + v, end + u + v, end + u - v, start + u - v, u, color);
                (u, v) = (v, -u);
            }
        }

        private void BuildBendRibbon(BendRun run, ChunkDetail detail)
        {
            var arm = run.Junction.Arms[0];
            if (arm.Elevation == RoadElevationMode.Tunnel && !_overlay) return;
            bool deck = arm.Elevation is RoadElevationMode.Elevated or RoadElevationMode.Bridge;
            var groundMap = arm.Elevation == RoadElevationMode.Ground ? _map : null;
            var bend = run.Junction.Bend;
            var profile = _net.TryGetEdge(arm.EdgeId, out var armEdge) ? RoadProfile.Get(armEdge) : RoadProfile.Get(arm.Kind);
            var other = run.Junction.Arms[1];
            var otherProfile = _net.TryGetEdge(other.EdgeId, out var otherEdge) ? RoadProfile.Get(otherEdge) : RoadProfile.Get(other.Kind);
            float deckHalfWidth = profile.HalfWidth;
            bool paintParking = detail != ChunkDetail.Far;
            var a = new Section(bend, run.From / (float)run.Segments, groundMap);
            for (int i = run.From + 1; i <= run.To; i++)
            {
                var b = new Section(bend, i / (float)run.Segments, groundMap);
                if ((i - 1) * 2 < run.Segments && i * 2 > run.Segments &&
                    profile.CurbParkingAllowed != otherProfile.CurbParkingAllowed)
                {
                    var middle = new Section(bend, .5f, groundMap);
                    BuildRoadBands(a, middle, profile, paintParking);
                    BuildRoadBands(middle, b, otherProfile, paintParking);
                }
                else
                    BuildRoadBands(a, b, i * 2 <= run.Segments ? profile : otherProfile, paintParking);
                var quayProfile = i * 2 <= run.Segments ? profile : otherProfile;
                if (groundMap != null && !_overlay && quayProfile.SidewalkWidth > 0)
                    BuildQuay(a, b, quayProfile.HalfWidth, detail);
                if (profile.MedianHalfWidth > 0)
                    BuildBendMedian(a, b, profile.MedianHalfWidth, arm.Kind == RoadKind.Highway);
                if (deck)
                {
                    BuildStructure(a, b, deckHalfWidth, deckHalfWidth);
                    GuardrailSection(a, b, deckHalfWidth, deckHalfWidth, detail);
                }
                a = b;
            }
            if (detail != ChunkDetail.Far && arm.Kind != RoadKind.Pedestrian) PaintBend(run, profile);
        }

        private void PaintBend(BendRun run, RoadProfile profile)
        {
            var arms = run.Junction.Arms;
            var groundMap = arms[0].Elevation == RoadElevationMode.Ground ? _map : null;
            _net.TryGetEdge(arms[0].EdgeId, out var edgeA);
            _net.TryGetEdge(arms[1].EdgeId, out var edgeB);
            float startPhase = PaintPhase(arms[0], edgeA, !arms[0].IsStartOfEdge);
            float endPhase = PaintPhase(arms[1], edgeB, arms[1].IsStartOfEdge);
            float phaseDelta = Mathf.Repeat(endPhase - startPhase, PaintPeriod);
            var bend = run.Junction.Bend;
            var lanes = profile.Lanes;
            for (int lane = 1; lane < lanes.Length; lane++)
            {
                bool center = lanes[lane - 1].Forward != lanes[lane].Forward;
                if (center && profile.MedianHalfWidth > 0) continue;
                float offset = (lanes[lane - 1].LateralOffset + lanes[lane].LateralOffset) / 2;
                // Stretch the dash period to meet the paint phases already installed on the two edges.
                float length = bend.RadiusAt(offset) * Mathf.Abs(bend.Sweep);
                float span = phaseDelta + PaintPeriod * Mathf.Max(0, Mathf.Round((length - phaseDelta) / PaintPeriod));
                if (span < .0001f) span += PaintPeriod;
                for (int i = run.From; i < run.To; i++)
                {
                    float from = startPhase + span * i / run.Segments;
                    float to = startPhase + span * (i + 1) / run.Segments;
                    for (float s = Mathf.Floor(from / PaintPeriod) * PaintPeriod; s < to; s += PaintPeriod)
                    {
                        float a = Mathf.Max(s, from), b = Mathf.Min(s + PaintDash, to);
                        if (b > a) Band(new Section(bend, (a - startPhase) / span, groundMap), new Section(bend, (b - startPhase) / span, groundMap),
                            offset - .07f, offset + .07f, .025f, center ? LanePaint : White);
                    }
                }
            }

            static float PaintPhase(JunctionArm arm, RoadEdge edge, bool forward)
            {
                float distance = arm.IsStartOfEdge ? arm.TrimDistance : edge.Length - arm.TrimDistance;
                return Mathf.Repeat(forward ? distance : PaintDash - distance, PaintPeriod);
            }
        }

        private void PaintRoundabout(RoadEdge edge, RoadProfile profile, Vec2 center, float from, float to, ChunkDetail detail)
        {
            if (to - from < .001f) return;
            var start = new Section(edge, from, _map);
            var end = new Section(edge, to, _map);
            const float fullCircle = 2f * Mathf.PI;
            float angle = Angle(start.Center);
            float sweep = Mathf.Repeat(Angle(end.Center) - angle, fullCircle);
            if (sweep < .00001f) return;

            // An integer number of dashes per revolution keeps phase through every edge and trim seam.
            float radius = (new Vec2(edge.Curve.P0.X, edge.Curve.P0.Z) - center).Length;
            float periodsPerRadian = Mathf.Round(radius * fullCircle / PaintPeriod) / fullCircle;
            float firstPeriod = angle * periodsPerRadian;
            float lastPeriod = firstPeriod + sweep * periodsPerRadian;
            float metersPerPeriod = (to - from) / (lastPeriod - firstPeriod);
            float edgeOffset = -profile.RoadwayHalfWidth + .19f;
            Stripe(from, to, edgeOffset);

            var lanes = profile.Lanes;
            for (int lane = 1; lane < lanes.Length; lane++)
            {
                float offset = (lanes[lane - 1].LateralOffset + lanes[lane].LateralOffset) * .5f;
                for (float period = Mathf.Floor(firstPeriod); period < lastPeriod; period++)
                {
                    float a = Mathf.Max(firstPeriod, period);
                    float b = Mathf.Min(lastPeriod, period + PaintDash / PaintPeriod);
                    if (b > a)
                        Stripe(from + (a - firstPeriod) * metersPerPeriod, from + (b - firstPeriod) * metersPerPeriod, offset);
                }
            }

            if (detail != ChunkDetail.Full) return;
            const float arrowSpacing = fullCircle / 8f;
            float firstArrow = (Mathf.Ceil(angle / arrowSpacing - .5f) + .5f) * arrowSpacing;
            for (float arrow = firstArrow; arrow < angle + sweep; arrow += arrowSpacing)
            {
                var section = new Section(edge, from + (arrow - angle) / sweep * (to - from), _map);
                Vector3 forward = Vector3.Cross(section.Right, Vector3.up);
                for (int lane = 0; lane < lanes.Length; lane++)
                {
                    float offset = lanes[lane].LateralOffset;
                    Vector3 foot = section.Center + section.Right * offset;
                    var mesh = _mesh.Reserve(7);
                    mesh.AddQuad(Point(-.085f, -.85f), Point(.085f, -.85f),
                        Point(.085f, .36f), Point(-.085f, .36f), Vector3.up, White);
                    mesh.AddTriangle(Point(-.31f, .36f), Point(.31f, .36f),
                        Point(0f, 1f), Vector3.up, White);

                    Vector3 Point(float across, float ahead) =>
                        section.ClampToGround(foot + section.Right * across + forward * ahead, .034f);
                }
            }

            float Angle(Vector3 point) => Mathf.Atan2(point.z - center.Z, point.x - center.X);

            void Stripe(float a, float b, float offset)
            {
                float step = detail == ChunkDetail.Full ? 1.25f : 2.5f;
                var previous = new Section(edge, a, _map);
                for (float s = a; s < b;)
                {
                    s = Mathf.Min(s + step, b);
                    var next = new Section(edge, s, _map);
                    Band(previous, next, offset - .07f, offset + .07f, .032f, White);
                    previous = next;
                }
            }
        }

        private void Paint(RoadEdge edge, Run run, RoadProfile p)
        {
            var groundMap = edge.Elevation == RoadElevationMode.Ground ? _map : null;
            var lanes = p.Lanes;
            for (int lane = 1; lane < lanes.Length; lane++)
            {
                bool center = lanes[lane - 1].Forward != lanes[lane].Forward;
                if (center && p.MedianHalfWidth > 0) continue;
                float offset = (lanes[lane - 1].LateralOffset + lanes[lane].LateralOffset) / 2;
                for (float s = Mathf.Floor((run.From + run.PaintPhase) / PaintPeriod) * PaintPeriod - run.PaintPhase;
                    s < run.To; s += PaintPeriod)
                {
                    float a = Mathf.Max(s, run.From), b = Mathf.Min(s + PaintDash, run.To);
                    if (b > a) Band(new Section(edge, a, groundMap), new Section(edge, b, groundMap), offset - .07f, offset + .07f, .025f, center ? LanePaint : White);
                }
            }
            if (p.MedianHalfWidth > 0f && run.MedianCutEnd > run.MedianCutStart + 0.1f)
            {
                float bayFrom = Mathf.Max(run.From, run.MedianCutStart + 0.35f);
                float bayTo = Mathf.Min(run.To, run.MedianCutEnd - 0.35f);
                if (bayTo > bayFrom + 0.1f)
                {
                    float edgeOff = Mathf.Max(0.18f, p.MedianHalfWidth - 0.12f);
                    for (float s = Mathf.Floor(bayFrom / 3.0f) * 3.0f; s < bayTo; s += 3.0f)
                    {
                        float a = Mathf.Max(s, bayFrom), b = Mathf.Min(s + 1.6f, bayTo);
                        if (b <= a) continue;
                        var sa = new Section(edge, a, groundMap);
                        var sb = new Section(edge, b, groundMap);
                        Band(sa, sb, -edgeOff - 0.07f, -edgeOff + 0.07f, 0.028f, LanePaint);
                        Band(sa, sb, edgeOff - 0.07f, edgeOff + 0.07f, 0.028f, LanePaint);
                    }
                    for (float s = Mathf.Floor(bayFrom / 2.6f) * 2.6f; s < bayTo; s += 2.6f)
                    {
                        float a = Mathf.Max(s, bayFrom), b = Mathf.Min(s + 1.2f, bayTo);
                        if (b <= a) continue;
                        Band(new Section(edge, a, groundMap), new Section(edge, b, groundMap), -0.09f, 0.09f, 0.028f, White);
                    }
                    float barSpan = Mathf.Max(0.25f, p.MedianHalfWidth - 0.22f);
                    float startBar = run.MedianCutStart + 0.55f;
                    if (startBar >= run.From && startBar + 0.28f <= run.To)
                        Band(new Section(edge, startBar, groundMap), new Section(edge, startBar + 0.28f, groundMap), -barSpan, barSpan, 0.028f, White);
                    float endBar = run.MedianCutEnd - 0.83f;
                    if (endBar >= run.From && endBar + 0.28f <= run.To)
                        Band(new Section(edge, endBar, groundMap), new Section(edge, endBar + 0.28f, groundMap), -barSpan, barSpan, 0.028f, White);
                }
            }
            if (p.HasTramTrack)
                PaintTramTracks(edge, run, p, groundMap);
        }

        private void PaintTramTracks(RoadEdge edge, Run run, RoadProfile p, ContinuousHeightmap groundMap)
        {
            var lanes = p.Lanes;
            var railSteel = new Color32(142, 152, 164, 255);
            var railGroove = new Color32(46, 50, 56, 255);
            const float halfGauge = 0.7175f; // Standard 1.435m tram gauge
            const float railHalfW = 0.045f;
            const float grooveHalfW = 0.095f;
            const float stepLen = 4f;
            for (int lane = 0; lane < lanes.Length; lane++)
            {
                if (!RoadProfile.IsTramLane(lanes[lane])) continue;
                float center = lanes[lane].LateralOffset;
                for (float s = run.From; s < run.To;)
                {
                    float next = Mathf.Min(run.To, s + stepLen);
                    var a = new Section(edge, s, groundMap);
                    var b = new Section(edge, next, groundMap);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float off = center + side * halfGauge;
                        Band(a, b, off - grooveHalfW, off + grooveHalfW, 0.018f, railGroove);
                        Band(a, b, off - railHalfW, off + railHalfW, 0.024f, railSteel);
                    }
                    s = next;
                }
            }
        }

        private void BuildPedestrianOverpassStairs(RoadEdge edge, Run run, RoadProfile p)
        {
            if (run.From <= 0.5f)
                TryBuildStairAtEndpoint(edge, atStart: true, p.HalfWidth);
            if (run.To >= edge.Length - 0.5f)
                TryBuildStairAtEndpoint(edge, atStart: false, p.HalfWidth);
        }

        private void TryBuildStairAtEndpoint(RoadEdge edge, bool atStart, float halfWidth)
        {
            EntityId node = atStart ? edge.StartNode : edge.EndNode;
            if (_net.HasElevatedPedestrianContinuation(node, edge.Id)) return;
            var sec = new Section(edge, atStart ? 0f : edge.Length);
            float ground = _map.SampleHeight(sec.Center.x, sec.Center.z);
            float height = sec.Center.y - ground;
            if (height < 1.5f) return;
            float runLen = Mathf.Clamp(height * 1.45f, 3.2f, 9f);
            float stairHalfW = Mathf.Clamp(halfWidth * 0.45f, 0.85f, 1.5f);
            Vector3 forward = Vector3.Cross(sec.Right, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            if (atStart) forward = -forward;
            Vector3 topCenter = sec.Center;
            Vector3 botCenter = new Vector3(topCenter.x + forward.x * runLen, ground + 0.05f, topCenter.z + forward.z * runLen);
            AddStairFlight(topCenter, botCenter, sec.Right, stairHalfW);
        }

        private void AddStairFlight(Vector3 topCenter, Vector3 botCenter, Vector3 right, float halfW)
        {
            Vector3 r = right.normalized * halfW;
            var deckColor = Paving;
            var sideColor = CurbFace;
            Vector3 depth = Vector3.down * 0.22f;
            var mesh = _mesh.Reserve(20);
            mesh.AddQuad(topCenter - r, botCenter - r, botCenter + r, topCenter + r, Vector3.up, deckColor);
            mesh.AddQuad(topCenter - r + depth, botCenter - r + depth, botCenter - r, topCenter - r, -right, sideColor);
            mesh.AddQuad(topCenter + r + depth, botCenter + r + depth, botCenter + r, topCenter + r, right, sideColor);
            Vector3 railLift = Vector3.up * 0.9f;
            Beam(topCenter - r + railLift, botCenter - r + railLift, 0.06f, Steel);
            Beam(topCenter + r + railLift, botCenter + r + railLift, 0.06f, Steel);
        }

        private void BuildCrosswalkOverpassBridge(CrosswalkSpec cross, Vector3 left, Vector3 right)
        {
            var delta = right - left;
            float span = delta.magnitude;
            if (span < 1.2f) return;
            var across = delta / span;
            var along = Vector(cross.OutwardTangent);
            along.y = 0f;
            if (along.sqrMagnitude < 1e-4f) along = Vector3.Cross(Vector3.up, across);
            along.Normalize();

            float clearance = JunctionSolver.PedestrianOverpassClearance;
            float halfW = 1.15f;
            Vector3 lift = Vector3.up * clearance;
            Vector3 deckA = left - across * 1.1f + lift;
            Vector3 deckB = right + across * 1.1f + lift;
            Vector3 sideVec = along * halfW;
            Vector3 thick = Vector3.down * 0.28f;

            var mesh = _mesh.Reserve(24);
            mesh.AddQuad(deckA - sideVec, deckB - sideVec, deckB + sideVec, deckA + sideVec, Vector3.up, Paving);
            mesh.AddQuad(deckA - sideVec + thick, deckB - sideVec + thick, deckB + sideVec + thick, deckA + sideVec + thick, Vector3.down, CurbFace);
            mesh.AddQuad(deckA - sideVec + thick, deckB - sideVec + thick, deckB - sideVec, deckA - sideVec, -along, CurbFace);
            mesh.AddQuad(deckA + sideVec + thick, deckB + sideVec + thick, deckB + sideVec, deckA + sideVec, along, CurbFace);

            Vector3 rail = Vector3.up * 0.95f;
            Beam(deckA - sideVec + rail, deckB - sideVec + rail, 0.07f, Steel);
            Beam(deckA + sideVec + rail, deckB + sideVec + rail, 0.07f, Steel);

            // Support columns & descending staircases on both sidewalks.
            Vector3 colBaseA = new Vector3(deckA.x, left.y, deckA.z);
            Vector3 colBaseB = new Vector3(deckB.x, right.y, deckB.z);
            _mesh.Reserve(40).AddCylinder(colBaseA, 0.28f, 0.32f, clearance - 0.25f, 8, CurbFace, false, CurbFace);
            _mesh.Reserve(40).AddCylinder(colBaseB, 0.28f, 0.32f, clearance - 0.25f, 8, CurbFace, false, CurbFace);

            Vector3 stairFootA = colBaseA + along * 5.2f;
            Vector3 stairFootB = colBaseB + along * 5.2f;
            AddStairFlight(deckA, stairFootA, across, 0.85f);
            AddStairFlight(deckB, stairFootB, across, 0.85f);
        }

        private void BuildStructure(Section a, Section b, float widthA, float widthB, float archA = 0, float archB = 0)
        {
            float depthA = -DeckThickness - archA, depthB = -DeckThickness - archB;
            _mesh.Reserve(4).AddQuad(a.At(-widthA, depthA), b.At(-widthB, depthB), b.At(widthB, depthB),
                a.At(widthA, depthA), Vector3.down, CurbFace);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float offA = sign * widthA, offB = sign * widthB;
                _mesh.Reserve(4).AddQuad(a.At(offA, depthA), b.At(offB, depthB), b.At(offB, .02f),
                    a.At(offA, .02f), a.Right * sign, CurbFace);
            }
        }

        private float ArchDepth(Section cut, float distance, List<Vector2> spans)
        {
            if (spans == null) return 0;
            foreach (var span in spans)
            {
                float width = span.y - span.x;
                if (width < 25 || width >= 60 || distance < span.x || distance > span.y) continue;
                float progress = (distance - span.x) / width;
                float arch = .32f + .85f * Mathf.Pow(Mathf.Abs(progress * 2 - 1), 2);
                if (_map.WaterDepth(cut.Center.x, cut.Center.z) >= HarborDockV2.NavigationDepth)
                    arch = Mathf.Min(arch, Mathf.Max(0, cut.Center.y - DeckThickness - RoadBuilderV2.NavigationClearance));
                return arch;
            }
            return 0;
        }

        private void BuildConcreteGirders(Section a, Section b, float halfWidth)
        {
            const float bottom = -RoadBuilderV2.ConcreteDeckThickness;
            const float top = -DeckThickness + .02f;
            float halfGirder = Mathf.Min(.38f, halfWidth * .20f);
            for (int side = -1; side <= 1; side += 2)
            {
                float offset = side * halfWidth * .53f;
                float left = offset - halfGirder, right = offset + halfGirder;
                var mesh = _mesh.Reserve(12);
                mesh.AddQuad(a.At(left, bottom), b.At(left, bottom), b.At(right, bottom), a.At(right, bottom),
                    Vector3.down, CurbFace);
                mesh.AddQuad(a.At(left, bottom), b.At(left, bottom), b.At(left, top), a.At(left, top), -a.Right, CurbFace);
                mesh.AddQuad(a.At(right, top), b.At(right, top), b.At(right, bottom), a.At(right, bottom), a.Right, CurbFace);
            }
        }

        private void BuildSteelArch(RoadEdge edge, Run run, float halfWidth, ChunkDetail detail)
        {
            var design = edge.Bridge;
            var color = new Color32(128, 65, 53, 255);
            float spacing = detail == ChunkDetail.Full ? 2.5f : 5.5f;
            float s = run.From;
            var a = new Section(edge, s);
            float height = ArchHeight(s);
            while (s < run.To)
            {
                float next = Mathf.Min(run.To, s + spacing);
                var b = new Section(edge, next);
                float nextHeight = ArchHeight(next);
                for (int side = -1; side <= 1; side += 2)
                    Beam(a.At(side * (halfWidth + .32f), height), b.At(side * (halfWidth + .32f), nextHeight), .26f, color);
                s = next;
                a = b;
                height = nextHeight;
            }

            if (detail == ChunkDetail.Far) return;
            int bays = Mathf.Max(4, Mathf.CeilToInt(design.SpanLength / 5.5f));
            for (int bay = 1; bay < bays; bay++)
            {
                float progress = bay / (float)bays;
                if (progress < design.From || progress > design.To) continue;
                float parameter = (progress - design.From) / (design.To - design.From);
                float distance = edge.Curve.DistanceAtParameter(parameter);
                if (distance < run.From || distance >= run.To) continue;
                var cut = new Section(edge, distance);
                float rise = design.ArchHeight(progress);
                for (int side = -1; side <= 1; side += 2)
                {
                    float rib = side * (halfWidth + .32f);
                    Beam(cut.At(rib, -.08f), cut.At(rib, rise), .055f, Steel);
                    Beam(cut.At(side * (halfWidth - .18f), -.08f), cut.At(rib, -.08f), .10f, color);
                }
            }

            float ArchHeight(float distance) => design.ArchHeight(design.Position(edge.Curve.ParameterAtDistance(distance)));
        }

        private void BuildSteelTruss(RoadEdge edge, Run run, float halfWidth, ChunkDetail detail)
        {
            var design = edge.Bridge;
            var frame = new Color32(60, 75, 83, 255);
            var bracing = new Color32(86, 99, 105, 255);
            float width = halfWidth + RoadBridgeDesign.StructureOffset;
            float bottom = RoadBridgeDesign.TrussBottom;
            float top = RoadBridgeDesign.TrussHeight - .24f;
            int panels = design.TrussPanels;
            const float tolerance = .001f;
            for (int bay = 0; bay < panels; bay++)
            {
                float from = bay / (float)panels;
                float to = (bay + 1f) / panels;
                if (to <= design.From || from >= design.To) continue;
                float aDistance = Mathf.Max(run.From, BridgeDistance(edge, Mathf.Max(from, design.From)));
                float bDistance = Mathf.Min(run.To, BridgeDistance(edge, Mathf.Min(to, design.To)));
                if (bDistance - aDistance <= tolerance) continue;
                var a = new Section(edge, aDistance);
                var b = new Section(edge, bDistance);
                float y0 = (bay & 1) == 0 ? bottom : top;
                float y1 = (bay & 1) == 0 ? top : bottom;
                float clippedA = Mathf.InverseLerp(from, to, design.Position(edge.Curve.ParameterAtDistance(aDistance)));
                float clippedB = Mathf.InverseLerp(from, to, design.Position(edge.Curve.ParameterAtDistance(bDistance)));
                for (int side = -1; side <= 1; side += 2)
                {
                    float offset = side * width;
                    Beam(a.At(offset, bottom), b.At(offset, bottom), .22f, frame);
                    Beam(a.At(offset, top), b.At(offset, top), .20f, frame);
                    Beam(a.At(offset, Mathf.Lerp(y0, y1, clippedA)), b.At(offset, Mathf.Lerp(y0, y1, clippedB)), .14f, bracing);
                }
                if (clippedA <= tolerance) Portal(a);
                if (bay == panels - 1 && clippedB >= 1f - tolerance) Portal(b);
                if (detail == ChunkDetail.Full && clippedA <= tolerance && clippedB >= 1f - tolerance)
                    Beam(a.At(-width, top), b.At(width, top), .09f, bracing);
            }

            void Portal(Section section)
            {
                Beam(section.At(-width, bottom), section.At(-width, top), .21f, frame);
                Beam(section.At(width, bottom), section.At(width, top), .21f, frame);
                Beam(section.At(-width, top), section.At(width, top), .19f, frame);
            }
        }

        private static float BridgeDistance(in RoadEdge edge, float progress) =>
            edge.Curve.DistanceAtParameter(Mathf.InverseLerp(edge.Bridge.From, edge.Bridge.To, progress));

        private void BuildCableStayed(RoadEdge edge, Run run, ChunkDetail detail)
        {
            var design = edge.Bridge;
            var concrete = new Color32(169, 172, 163, 255);
            var foundation = new Color32(128, 134, 130, 255);
            var cable = new Color32(212, 218, 220, 255);
            int anchors = Mathf.Clamp(Mathf.RoundToInt(design.SpanLength / 20f), 6, 12);
            for (int bank = 0; bank <= 1; bank++)
            {
                bool far = bank == 1;
                var towerEdge = edge;
                while (RoadBuilderV2.TryBridgeNeighbor(_net, towerEdge, far, out var next)) towerEdge = next;
                if (far ? towerEdge.Bridge.To != 1f : towerEdge.Bridge.From != 0f) continue;
                var tower = new Section(towerEdge, far ? towerEdge.Length : 0f);
                var delta = far ? towerEdge.Curve.P3 - towerEdge.Curve.P2 : towerEdge.Curve.P0 - towerEdge.Curve.P1;
                var setback = new Vector3(delta.X, 0f, delta.Z).normalized * RoadBridgeDesign.TowerSetback;
                float towerWidth = RoadProfile.Get(towerEdge).HalfWidth + RoadBridgeDesign.TowerOffset;
                float runFrom = design.Position(edge.Curve.ParameterAtDistance(run.From));
                float runTo = design.Position(edge.Curve.ParameterAtDistance(run.To));
                float height = design.TowerHeight;
                if (towerEdge.Id == edge.Id && (far ? run.Last : run.First))
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var foot = tower.At(side * towerWidth) + setback;
                        foot.y = _map.SampleHeight(foot.x, foot.z) - .12f;
                        Beam(foot, tower.At(side * towerWidth, -.42f) + setback, .78f, foundation, .79f);
                        var crown = tower.At(side * towerWidth, height) + setback;
                        Beam(tower.At(side * towerWidth, -.55f) + setback, crown, .58f, concrete, .70f);
                        if (detail != ChunkDetail.Far)
                            _mesh.Reserve(8, RibbonChunkPages.Layer.Glow).AddQuad(
                                crown + new Vector3(-.17f, .035f, -.17f), crown + new Vector3(-.17f, .035f, .17f),
                                crown + new Vector3(.17f, .035f, .17f), crown + new Vector3(.17f, .035f, -.17f),
                                Vector3.up, new Color32(237, 94, 65, 255));
                    }
                    Beam(tower.At(-towerWidth, height - .49f) + setback, tower.At(towerWidth, height - .49f) + setback, .50f, concrete, .63f);
                    Beam(tower.At(-towerWidth, 8.1f) + setback, tower.At(towerWidth, 8.1f) + setback, .46f, concrete, .58f);
                }

                for (int i = 0; i < anchors; i++)
                {
                    float proportion = i / (float)(anchors - 1);
                    float progress = Mathf.Lerp(.07f, .46f, proportion);
                    if (far) progress = 1f - progress;
                    float clipA = far ? Mathf.Max(runFrom, progress) : runFrom;
                    float clipB = far ? runTo : Mathf.Min(runTo, progress);
                    if (clipB - clipA <= .00001f) continue;
                    var anchorEdge = edge;
                    while (progress >= anchorEdge.Bridge.To && RoadBuilderV2.TryBridgeNeighbor(_net, anchorEdge, true, out var nextAnchor))
                        anchorEdge = nextAnchor;
                    while (progress < anchorEdge.Bridge.From && RoadBuilderV2.TryBridgeNeighbor(_net, anchorEdge, false, out var previousAnchor))
                        anchorEdge = previousAnchor;
                    if (progress < anchorEdge.Bridge.From || progress >= anchorEdge.Bridge.To) continue;
                    var anchor = new Section(anchorEdge, BridgeDistance(anchorEdge, progress));
                    float deckWidth = RoadProfile.Get(anchorEdge).HalfWidth;
                    float towerAnchorHeight = height * Mathf.Lerp(.72f, .96f, proportion);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var attachment = anchor.At(side * (deckWidth + RoadBridgeDesign.CableInset), .18f);
                        var origin = tower.At(side * towerWidth, towerAnchorHeight) + setback;
                        float a = Mathf.InverseLerp(bank, progress, clipA);
                        float b = Mathf.InverseLerp(bank, progress, clipB);
                        Beam(Vector3.Lerp(origin, attachment, a), Vector3.Lerp(origin, attachment, b), .057f, cable);
                        if (progress >= runFrom && progress < runTo && detail != ChunkDetail.Far)
                            Beam(anchor.At(side * (deckWidth - .13f), -.16f), attachment, .16f, foundation);
                    }
                }
            }
        }

        private void BuildGuardrails(RoadEdge edge, Run run, RoadProfile profile, ChunkDetail detail)
        {
            if (run.RailStart >= run.RailEnd) return;
            float width = profile.HalfWidth;
            var a = new Section(edge, run.RailStart);
            for (float s = run.RailStart; s < run.RailEnd;)
            {
                float next = Mathf.Min(run.RailEnd, s + 2);
                var b = new Section(edge, next);
                int blockedSides = 0;
                if (run.StartRamp.IsValid && s < 60) blockedSides |= RampOpening(run.StartRamp, a, b, width);
                if (run.EndRamp.IsValid && edge.Length - next < 60) blockedSides |= RampOpening(run.EndRamp, a, b, width);
                if (edge.Kind == RoadKind.Highway)
                    foreach (var id in _rampHighways)
                        if (_net.TryGetEdge(id, out var ramp) && ramp.Kind == RoadKind.HighwayRamp &&
                            ramp.Elevation == edge.Elevation && (ramp.EditFlags & RoadEditFlags.ShapedHighwayRamp) != 0)
                            blockedSides |= RampOpening(id, a, b, width);
                if (edge.Kind == RoadKind.HighwayRamp && (edge.EditFlags & RoadEditFlags.ShapedHighwayRamp) != 0)
                {
                    if (FindAdjacentHighway(edge, a, out var main))
                    {
                        main.Curve.ClosestPoint(new Vec2(a.Center.x, a.Center.z), out float t, out _);
                        var side = Vector(main.Curve.Evaluate(t)) - a.Center;
                        blockedSides = Vector3.Dot(a.Right, side) < 0 ? 1 : 2;
                    }
                }
                else if (run.TaperMain.IsValid && (run.TaperAtStart ? s : edge.Length - next) < 36) blockedSides = 3;
                GuardrailSection(a, b, width, width, detail, blockedSides);
                s = next; a = b;
            }
        }

        private int RampOpening(EntityId id, Section a, Section b, float width)
        {
            if (!_net.TryGetEdge(id, out var ramp)) return 0;
            int sides = 0;
            float half = RoadProfile.Get(ramp.Kind).HalfWidth + .4f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var p = (a.At(sign * width) + b.At(sign * width)) * .5f;
                ramp.Curve.ClosestPoint(new Vec2(p.x, p.z), out _, out float distance);
                if (distance < half * half) sides |= sign < 0 ? 1 : 2;
            }
            return sides;
        }

        private void GuardrailSection(Section a, Section b, float widthA, float widthB, ChunkDetail detail, int blockedSides = 0)
        {
            for (int sign = -1; sign <= 1; sign += 2)
            {
                if ((blockedSides & (sign < 0 ? 1 : 2)) != 0) continue;
                var p = a.At(sign * widthA); var q = b.At(sign * widthB);
                if (!JunctionSolver.TryGuardrailSpan(_map, new Vec3(p.x, p.y - Lift, p.z),
                    new Vec3(q.x, q.y - Lift, q.z), out float start, out float end)) continue;
                var first = Vector3.Lerp(p, q, start); var last = Vector3.Lerp(p, q, end);
                var high = Vector3.up * .36f;
                var normal = a.Right * sign;
                var mesh = _mesh.Reserve(8);
                mesh.AddQuad(first, last, last + high, first + high, normal, CurbFace);
                mesh.AddQuad(first + high, last + high, last, first, -normal, CurbFace);
                if (detail == ChunkDetail.Far) continue;
                var rail = Vector3.up * .87f;
                Beam(first + rail, last + rail, .095f, Steel);
                Beam(first + Vector3.up * .32f, first + rail, .07f, Steel);
            }
        }

        private void Supports(RoadEdge edge, Run run, RoadProfile p, ChunkDetail detail)
        {
            if (edge.Bridge.Style != RoadBridgeStyle.Legacy)
            {
                switch (edge.Bridge.Style)
                {
                    case RoadBridgeStyle.SteelArch: BuildSteelArch(edge, run, p.HalfWidth, detail); break;
                    case RoadBridgeStyle.SteelTruss: BuildSteelTruss(edge, run, p.HalfWidth, detail); break;
                    case RoadBridgeStyle.TwinTowerCableStayed: BuildCableStayed(edge, run, detail); break;
                }
                if (run.First && edge.Bridge.From == 0) Abutment(0, atBank: true);
                if (run.Last && edge.Bridge.To == 1) Abutment(edge.Length, atBank: true);
                return;
            }
            for (float s = (Mathf.Ceil((run.From - 14) / 28) * 28) + 14; s < run.To; s += 28)
            {
                var a = new Section(edge, s);
                float ground = _map.SampleHeight(a.Center.x, a.Center.z);
                float height = a.Center.y - ground - DeckThickness;
                if (height < .5f || _map.WaterDepth(a.Center.x, a.Center.z) > 3) continue;
                var pos = new Vec2(a.Center.x, a.Center.z);
                _net.QueryEdgesInRadius(pos, 16, _crossings);
                bool blocked = false;
                foreach (var id in _crossings)
                {
                    if (id == edge.Id || !_net.TryGetEdge(id, out var under)) continue;
                    under.Curve.ClosestPoint(pos, out float t, out float distanceSq);
                    float clearance = RoadProfile.Get(under.Kind).HalfWidth + 1;
                    float y = under.Curve.Evaluate(t).Y;
                    if (y >= ground - 1 && y < a.Center.y && distanceSq < clearance * clearance) { blocked = true; break; }
                }
                if (!blocked) _mesh.Reserve(100).AddCylinder(new Vector3(pos.X, ground, pos.Z), .8f, .95f, height, 8, CurbFace, false, CurbFace);
            }
            if (edge.Elevation != RoadElevationMode.Bridge) return;
            foreach (var span in BridgeSpans(edge))
            {
                float length = span.y - span.x;
                if (length < 25) continue;
                Abutment(span.x);
                Abutment(span.y);
                if (length < 60) continue;
                for (int tower = 1; tower <= 2; tower++)
                {
                    float s = Mathf.Lerp(span.x, span.y, tower / 3f);
                    if (s < run.From || s >= run.To) continue;
                    var a = new Section(edge, s);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var foot = a.At(side * p.HalfWidth); var top = foot + Vector3.up * 10;
                        Beam(foot, top, .45f, CurbFace);
                        for (int cable = -3; cable <= 3; cable++) if (cable != 0)
                            Beam(top, new Section(edge, s + cable * length / 17).At(side * p.HalfWidth, .45f), .055f, Steel);
                    }
                }

            }

            void Abutment(float s, bool atBank = false)
            {
                if (!atBank && (s < run.From || s >= run.To)) return;
                var section = new Section(edge, s);
                var center = section.Center;
                if (edge.Bridge.Style != RoadBridgeStyle.Legacy &&
                    _map.WaterDepth(center.x, center.z) >= HarborDockV2.NavigationDepth) return;
                float bottom = _map.SampleHeight(center.x, center.z) - .6f;
                float top = center.y - DeckThickness;
                if (top <= bottom) return;
                var across = section.Right * p.HalfWidth;
                var middle = new Vector3(center.x, (top + bottom) * .5f, center.z);
                float halfHeight = (top - bottom) * .5f;
                Beam(middle - across, middle + across,
                    edge.Bridge.Style == RoadBridgeStyle.Legacy ? halfHeight : .60f, CurbFace, halfHeight);
            }
        }

        private List<Vector2> BridgeSpans(RoadEdge edge)
        {
            if (_waterSpans.TryGetValue(edge.Id, out var spans)) return spans;
            spans = new List<Vector2>();
            float start = -1, previous = 0;
            for (float s = 0; ; s = Mathf.Min(edge.Length, s + 2))
            {
                var cut = new Section(edge, s);
                bool wet = _map.WaterDepth(cut.Center.x, cut.Center.z) > 0;
                if (wet && start < 0) start = s == 0 ? 0 : Contact(previous, s, true);
                if (start >= 0 && (!wet || s == edge.Length))
                {
                    spans.Add(new Vector2(start, wet ? s : Contact(previous, s, false)));
                    start = -1;
                }
                if (s == edge.Length) break;
                previous = s;
            }
            _waterSpans.Add(edge.Id, spans);
            return spans;

            float Contact(float lo, float hi, bool entering)
            {
                for (int i = 0; i < 8; i++)
                {
                    float middle = (lo + hi) * .5f;
                    var section = new Section(edge, middle);
                    if ((_map.WaterDepth(section.Center.x, section.Center.z) > 0) == entering) hi = middle;
                    else lo = middle;
                }
                return (lo + hi) * .5f;
            }
        }
        private readonly Dictionary<EntityId, List<Vector2>> _waterSpans = new Dictionary<EntityId, List<Vector2>>();

        private void Beam(Vector3 start, Vector3 end, float half, Color32 color, float? otherHalf = null)
        {
            var axis = (end - start).normalized;
            var u = Vector3.Cross(axis, Mathf.Abs(axis.y) > .95f ? Vector3.right : Vector3.up).normalized * half;
            var v = Vector3.Cross(axis, u);
            if (otherHalf.HasValue) v *= otherHalf.Value / half;
            for (int i = 0; i < 4; i++)
            {
                _mesh.Reserve(4).AddQuad(start + u + v, end + u + v, end + u - v, start + u - v, u, color);
                (u, v) = (v, -u);
            }
        }

        private void WetLampPool(RoadEdge edge, float distance, ContinuousHeightmap ground, float offset)
        {
            const float lift = .008f;
            var a = new Section(edge, distance - 2.5f, ground);
            var b = new Section(edge, distance, ground);
            var c = new Section(edge, distance + 2.5f, ground);
            Vector3 point = b.At(offset, lift);
            var core = new Color32(255, 199, 126, 158);
            var rim = new Color32(255, 199, 126, 0);
            var mesh = _mesh.Reserve(12, RibbonChunkPages.Layer.Glow);
            mesh.WetSurface = true;
            mesh.AddTriangleColors(point, a.At(offset, lift), b.At(offset - .60f, lift), core, rim, rim, Vector3.up);
            mesh.AddTriangleColors(point, b.At(offset - .60f, lift), c.At(offset, lift), core, rim, rim, Vector3.up);
            mesh.AddTriangleColors(point, c.At(offset, lift), b.At(offset + .60f, lift), core, rim, rim, Vector3.up);
            mesh.AddTriangleColors(point, b.At(offset + .60f, lift), a.At(offset, lift), core, rim, rim, Vector3.up);
            mesh.WetSurface = false;
        }

        private void Lamp(Vector3 foot, Vector3 inwardDir, bool divided)
        {
            const float poleHeight = 5.5f;
            var top = foot + Vector3.up * poleHeight;
            _mesh.Reserve(80).AddCylinder(foot, .09f, .065f, poleHeight, 5, Steel, true, Steel);
            var headPos = divided ? top : top + inwardDir * RoadProfile.StreetlightArmReach;
            if (!divided)
                Beam(top, headPos, .045f, Steel);
            _mesh.Reserve(28).AddBox(headPos, new Vector3(.52f, .16f, .28f), new Color32(255, 240, 192, 255), new Color32(255, 248, 214, 255));
        }

        private void BuildJunctionMesh(EntityId id, ChunkDetail detail)
        {
            _net.GetConnectedEdges(id, _ids);
            bool tunnel = false, ground = false, visible = false;
            foreach (var edgeId in _ids)
            {
                _net.TryGetEdge(edgeId, out var edge);
                tunnel |= edge.Elevation == RoadElevationMode.Tunnel;
                ground |= edge.Elevation == RoadElevationMode.Ground;
                visible |= edge.Elevation != RoadElevationMode.Tunnel;
            }
            if (!visible && !_overlay) return;
            var g = JunctionSolver.SolveForRendering(_net, id, _map);
            foreach (var arm in g.Arms)
            {
                if (tunnel && ground && arm.Elevation == RoadElevationMode.Tunnel)
                {
                    var l = Vector(arm.LeftOuterEdge); var r = Vector(arm.RightOuterEdge);
                    Beam(l, l + Vector3.up * 5, .32f, CurbFace); Beam(r, r + Vector3.up * 5, .32f, CurbFace);
                    Beam(l + Vector3.up * 5, r + Vector3.up * 5, .38f, CurbFace);
                }
            }
            var lift = Vector3.up * Lift;
            bool deck = false;
            foreach (var arm in g.Arms)
                deck |= arm.Elevation == RoadElevationMode.Elevated || arm.Elevation == RoadElevationMode.Bridge;
            deck &= g.Center.Y > _map.SampleHeight(g.Center.X, g.Center.Z) + DeckThickness;
            if (deck)
            {
                var bottom = lift - Vector3.up * DeckThickness;
                for (int i = 0; i < g.OuterTriangles.Length; i += 3)
                    _mesh.Reserve(3).AddTriangle(Vector(g.OuterPolygon[g.OuterTriangles[i]]) + bottom,
                        Vector(g.OuterPolygon[g.OuterTriangles[i + 1]]) + bottom,
                        Vector(g.OuterPolygon[g.OuterTriangles[i + 2]]) + bottom, Vector3.down, CurbFace);
            }
            bool onGround = ground && !deck;
            for (int i = 0; i < g.RoadwayTriangles.Length; i += 3)
            {
                EmitJunctionTriangle(
                    Vector(g.RoadwayPolygon[g.RoadwayTriangles[i]]),
                    Vector(g.RoadwayPolygon[g.RoadwayTriangles[i + 1]]),
                    Vector(g.RoadwayPolygon[g.RoadwayTriangles[i + 2]]), 0);
            }
            if (g.Kind == JunctionKind.DeadEnd)
            {
                bool noParking = _net.TryGetEdge(g.Arms[0].EdgeId, out var capEdge) &&
                    HasNoParkingCurb(RoadProfile.Get(capEdge));
                Walk(g.RoadwayPolygon, g.OuterPolygon, noParking ? NoParkingCurb : CurbFace);
            }
            foreach (var arc in g.Fillets) Walk(arc.RoadwayPoints, arc.OuterPoints, CurbFace);
            if (g.ThroughArmA >= 0) PaintThroughTerminal(g, detail, onGround);
            if (g.Roundabout && detail != ChunkDetail.Far)
            {
                foreach (var arm in g.Arms)
                {
                    if (arm.TrimDistance <= 0f || !_net.TryGetEdge(arm.EdgeId, out var ring) ||
                        !JunctionSolver.TryGetRoundaboutCenter(_net, ring, out var center)) continue;
                    float from = arm.IsStartOfEdge ? 0f : ring.Length - arm.TrimDistance;
                    float to = arm.IsStartOfEdge ? arm.TrimDistance : ring.Length;
                    PaintRoundabout(ring, RoadProfile.Get(ring), center, from, to, detail);
                }
            }
            if (detail != ChunkDetail.Full) return;
            foreach (var stop in g.StopLines)
            {
                var d = Vector(stop.OutwardTangent);
                var left = Vector(stop.Left); var right = Vector(stop.Right);
                if (stop.IsYield)
                {
                    const float spacing = .68f, toothWidth = .48f, depth = .58f;
                    var across = right - left;
                    float span = across.magnitude;
                    int teeth = Mathf.FloorToInt(span / spacing);
                    if (teeth == 0) continue;
                    across /= span;
                    var first = left + d * VehicleSimulationV2.StopLineNear + across * ((span - (teeth - 1) * spacing) * .5f);
                    for (int i = 0; i < teeth; i++)
                    {
                        var tooth = first + across * (i * spacing);
                        _mesh.Reserve(3).AddTriangle(GroundPt(tooth - across * (toothWidth * .5f), .03f),
                            GroundPt(tooth + across * (toothWidth * .5f), .03f), GroundPt(tooth + d * depth, .03f), Vector3.up, White);
                    }
                    continue;
                }
                _mesh.Reserve(4).AddQuad(
                    GroundPt(left + d * VehicleSimulationV2.StopLineNear, .03f),
                    GroundPt(right + d * VehicleSimulationV2.StopLineNear, .03f),
                    GroundPt(right + d * VehicleSimulationV2.StopLineFar, .03f),
                    GroundPt(left + d * VehicleSimulationV2.StopLineFar, .03f), Vector3.up, White);
            }
            foreach (var cross in g.Crosswalks)
            {
                if (cross.IsOverpass)
                {
                    if (cross.HasBuiltInBridge)
                        BuildCrosswalkOverpassBridge(cross, GroundPt(Vector(cross.Left), 0f), GroundPt(Vector(cross.Right), 0f));
                    continue;
                }
                var delta = Vector(cross.Right - cross.Left);
                float span = delta.magnitude;
                if (span < .8f) continue;
                var unit = delta / span;
                var d = Vector(cross.OutwardTangent) * cross.Width;
                var left = Vector(cross.Left);
                const float stripeWidth = .42f, spacing = .88f, edgeGap = .18f;
                int count = 1 + Mathf.FloorToInt((span - stripeWidth - 2f * edgeGap) / spacing);
                float first = (span - stripeWidth - (count - 1) * spacing) * .5f;
                for (int i = 0; i < count; i++)
                {
                    var a = left + unit * (first + i * spacing);
                    _mesh.Reserve(4).AddQuad(
                        GroundPt(a, .03f),
                        GroundPt(a + unit * stripeWidth, .03f),
                        GroundPt(a + unit * stripeWidth + d, .03f),
                        GroundPt(a + d, .03f), Vector3.up, White);
                }
            }
            if (!g.Roundabout && g.Arms.Length >= 3 && g.Kind != JunctionKind.DeadEnd && g.Kind != JunctionKind.Bend && g.Kind != JunctionKind.Transition)
                PaintJunctionLaneArrows(id, onGround);
            if (g.Kind == JunctionKind.Transition)
            {
                var a = g.Arms[0]; var b = g.Arms[1];
                var profileA = _net.TryGetEdge(a.EdgeId, out var edgeA) ? RoadProfile.Get(edgeA) : RoadProfile.Get(a.Kind);
                var profileB = _net.TryGetEdge(b.EdgeId, out var edgeB) ? RoadProfile.Get(edgeB) : RoadProfile.Get(b.Kind);
                if (profileA.MedianHalfWidth < profileB.MedianHalfWidth) { (a, b) = (b, a); (profileA, profileB) = (profileB, profileA); }
                float width = profileA.MedianHalfWidth;
                if (width > 0 && profileB.MedianHalfWidth == 0)
                {
                    var right = Vector3.Cross(Vector3.up, Vector(a.OutwardTangent)).normalized;
                    var mouth = Vector(a.CenterAtTrim);
                    var tip = Vector(g.Center);
                    // The raised island and its rounded nose are built with the approach ribbon.
                    // Leave the crosswalk span clear of the transition's lane guide markings.
                    if (a.MedianSetback > 0)
                    {
                        // Lead up to the crossing, leaving its stripes and raised island clear.
                        var narrow = Vector(b.CenterAtTrim);
                        var axis = (mouth - narrow).normalized;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            var from = narrow + right * (side * .08f);
                            var to = mouth + right * (side * width);
                            GuideStripe(g, from, to, onGround);
                            if (!profileB.CurbParkingAllowed || profileA.Lanes.Length != 4) continue;
                            var inner = narrow + right * (side * profileB.TravelHalfWidth);
                            var outer = mouth + right * (side * (profileA.TravelHalfWidth + width) * .5f);
                            for (float t = 0; t < .99f; t += .2f)
                                GuideStripe(g, Vector3.Lerp(inner, outer, t), Vector3.Lerp(inner, outer, t + .11f), onGround);
                        }
                        float span = Vector3.Distance(mouth, narrow);
                        for (float d = span * .45f; d < span - .8f; d += 1.4f)
                        {
                            var center = narrow + axis * d;
                            var half = right * (width * d / span);
                            GuideStripe(g, center - half, center + half + axis * .55f, onGround);
                        }
                        return;
                    }
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var from = mouth + right * side * (a.RoadwayHalfWidth + width) * .5f;
                        var to = Vector3.Lerp(from, tip, .65f);
                        var stripe = right * .065f;
                        _mesh.Reserve(4).AddQuad(
                            GroundPt(from - stripe, .036f),
                            GroundPt(from + stripe, .036f),
                            GroundPt(to + stripe, .036f),
                            GroundPt(to - stripe, .036f), Vector3.up, White);
                    }
                }
            }

            Vector3 GroundPt(Vector3 p, float extraY = 0f)
            {
                float y = p.y + Lift;
                if (onGround)
                {
                    float floorY = _map.SampleHeight(p.x, p.z) + Lift;
                    if (y < floorY) y = floorY;
                }
                return new Vector3(p.x, y + extraY, p.z);
            }

            void EmitJunctionTriangle(Vector3 p0, Vector3 p1, Vector3 p2, int depth)
            {
                if (onGround && depth < 3)
                {
                    float e01 = (p1.x - p0.x) * (p1.x - p0.x) + (p1.z - p0.z) * (p1.z - p0.z);
                    float e12 = (p2.x - p1.x) * (p2.x - p1.x) + (p2.z - p1.z) * (p2.z - p1.z);
                    float e20 = (p0.x - p2.x) * (p0.x - p2.x) + (p0.z - p2.z) * (p0.z - p2.z);
                    const float maxEdgeSq = 6.5f * 6.5f;
                    if (e01 > maxEdgeSq || e12 > maxEdgeSq || e20 > maxEdgeSq)
                    {
                        if (e01 >= e12 && e01 >= e20)
                        {
                            var mid = (p0 + p1) * .5f;
                            EmitJunctionTriangle(p0, mid, p2, depth + 1);
                            EmitJunctionTriangle(mid, p1, p2, depth + 1);
                        }
                        else if (e12 >= e20)
                        {
                            var mid = (p1 + p2) * .5f;
                            EmitJunctionTriangle(p0, p1, mid, depth + 1);
                            EmitJunctionTriangle(p0, mid, p2, depth + 1);
                        }
                        else
                        {
                            var mid = (p2 + p0) * .5f;
                            EmitJunctionTriangle(p0, p1, mid, depth + 1);
                            EmitJunctionTriangle(mid, p1, p2, depth + 1);
                        }
                        return;
                    }
                }
                var m = _mesh.Reserve(3); m.WetSurface = true;
                m.AddTriangle(GroundPt(p0), GroundPt(p1), GroundPt(p2), Vector3.up, Asphalt);
                m.WetSurface = false;
            }

            void Walk(Vec3[] road, Vec3[] outer, Color32 curbColor)
            {
                for (int j = 1; j < road.Length; j++)
                {
                    var r0 = Vector(road[j - 1]); var r1 = Vector(road[j]);
                    var o1 = Vector(outer[j]); var o0 = Vector(outer[j - 1]);
                    int sub = onGround ? Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(
                        Mathf.Sqrt((r1.x - r0.x) * (r1.x - r0.x) + (r1.z - r0.z) * (r1.z - r0.z)),
                        Mathf.Sqrt((o1.x - o0.x) * (o1.x - o0.x) + (o1.z - o0.z) * (o1.z - o0.z))) / 4f), 1, 6) : 1;
                    for (int s = 0; s < sub; s++)
                    {
                        float t0 = s / (float)sub, t1 = (s + 1) / (float)sub;
                        var a = GroundPt(Vector3.Lerp(r0, r1, t0));
                        var b = GroundPt(Vector3.Lerp(r0, r1, t1));
                        var c = GroundPt(Vector3.Lerp(o0, o1, t1));
                        var d = GroundPt(Vector3.Lerp(o0, o1, t0));
                        if (deck)
                        {
                            var depth = Vector3.down * DeckThickness;
                            var outward = Vector3.Cross(Vector3.up, d - c);
                            _mesh.Reserve(4).AddQuad(d, c, c + depth, d + depth, outward, CurbFace);
                        }
                        if ((a - d).sqrMagnitude + (b - c).sqrMagnitude < .00001f) continue;
                        // At a sidewalk-free highway mouth the curb must shrink to zero.
                        var ha = Vector3.up * Curb * Mathf.Clamp01((a - d).magnitude / .3f);
                        var hb = Vector3.up * Curb * Mathf.Clamp01((b - c).magnitude / .3f);
                        _mesh.Reserve(4).AddQuad(a + ha, b + hb, c + hb, d + ha, Vector3.up, Paving);
                        _mesh.Reserve(4).AddQuad(a, b, b + hb, a + ha, a - d + b - c, curbColor);
                    }
                }
            }
        }

        private bool EnsureLaneConnectorIndex()
        {
            if (_lanes == null || _lanes.BuiltNetworkVersion < 0) return false;
            if (_indexedLanesVersion == _lanes.BuiltNetworkVersion) return true;

            foreach (var pair in _nodeConnectors)
            {
                pair.Value.Clear();
                _connectorListPool.Add(pair.Value);
            }
            _nodeConnectors.Clear();

            var connectors = _lanes.Connectors;
            for (int i = 0; i < connectors.Count; i++)
            {
                var c = connectors[i];
                if (!c.NodeId.IsValid || c.Incoming.IsConnector || c.Outgoing.IsConnector) continue;
                if (!_nodeConnectors.TryGetValue(c.NodeId, out var list))
                {
                    int last = _connectorListPool.Count - 1;
                    if (last >= 0)
                    {
                        list = _connectorListPool[last];
                        _connectorListPool.RemoveAt(last);
                    }
                    else list = new List<int>(8);
                    _nodeConnectors.Add(c.NodeId, list);
                }
                list.Add(i);
            }

            _indexedLanesVersion = _lanes.BuiltNetworkVersion;
            return true;
        }

        private void PaintJunctionLaneArrows(EntityId nodeId, bool onGround)
        {
            if (!EnsureLaneConnectorIndex() || !_nodeConnectors.TryGetValue(nodeId, out var connIndices) || connIndices.Count == 0)
                return;

            _arrowLaneIds.Clear();
            _arrowTurnMasks.Clear();
            var edgeLanes = _lanes.EdgeLanes;
            var connectors = _lanes.Connectors;

            for (int i = 0; i < connIndices.Count; i++)
            {
                var c = connectors[connIndices[i]];
                int inIdx = c.Incoming.Index;
                int outIdx = c.Outgoing.Index;
                if ((uint)inIdx >= (uint)edgeLanes.Count || (uint)outIdx >= (uint)edgeLanes.Count) continue;

                if ((c.AllowedAgents & RoadLaneAgents.Car) == 0 || edgeLanes[inIdx].EdgeId == edgeLanes[outIdx].EdgeId) continue;

                int found = -1;
                for (int j = 0; j < _arrowLaneIds.Count; j++)
                {
                    if (_arrowLaneIds[j] == inIdx) { found = j; break; }
                }
                if (found >= 0) _arrowTurnMasks[found] |= c.Turn;
                else
                {
                    _arrowLaneIds.Add(inIdx);
                    _arrowTurnMasks.Add(c.Turn);
                }
            }

            for (int i = 0; i < _arrowLaneIds.Count; i++)
            {
                var lane = edgeLanes[_arrowLaneIds[i]];
                if (lane.Length < 7.0f) continue;
                LaneTurnMask mask = _arrowTurnMasks[i];

                // Keep ramp arrows upstream of the stop bar and hatched shoulder.
                float setback = _net.TryGetEdge(lane.EdgeId, out var approach) && approach.Kind == RoadKind.HighwayRamp
                    ? 16f : 4.6f;
                if (lane.Length <= setback + 1f) continue;
                lane.Geometry.Sample(lane.Length - setback, out var lp, out var lt);
                Vector3 fwd = new Vector3(lt.X, 0f, lt.Z);
                if (fwd.sqrMagnitude < 1e-4f) continue;
                fwd.Normalize();
                Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
                Vector3 center = Vector(lp);

                bool straight = (mask & LaneTurnMask.Straight) != 0;
                bool turnRight = (mask & LaneTurnMask.Right) != 0;
                bool turnLeft = (mask & LaneTurnMask.Left) != 0;
                float stemTop = straight ? 0.52f : 0.22f;

                // Main stem
                var m = _mesh.Reserve(4);
                m.AddQuad(Pt(-0.085f, -0.75f), Pt(0.085f, -0.75f), Pt(0.085f, stemTop), Pt(-0.085f, stemTop), Vector3.up, White);

                if (straight)
                {
                    _mesh.Reserve(3).AddTriangle(Pt(-0.30f, 0.48f), Pt(0.30f, 0.48f), Pt(0f, 1.02f), Vector3.up, White);
                }
                if (turnLeft)
                {
                    _mesh.Reserve(4).AddQuad(Pt(-0.085f, 0.04f), Pt(-0.085f, 0.22f), Pt(-0.36f, 0.40f), Pt(-0.26f, 0.22f), Vector3.up, White);
                    _mesh.Reserve(3).AddTriangle(Pt(-0.22f, 0.14f), Pt(-0.42f, 0.54f), Pt(-0.76f, 0.44f), Vector3.up, White);
                }
                if (turnRight)
                {
                    _mesh.Reserve(4).AddQuad(Pt(0.085f, 0.04f), Pt(0.085f, 0.22f), Pt(0.36f, 0.40f), Pt(0.26f, 0.22f), Vector3.up, White);
                    _mesh.Reserve(3).AddTriangle(Pt(0.22f, 0.14f), Pt(0.42f, 0.54f), Pt(0.76f, 0.44f), Vector3.up, White);
                }

                Vector3 Pt(float rx, float fz)
                {
                    Vector3 p = center + right * rx + fwd * fz;
                    float y = p.y + Lift;
                    if (onGround)
                    {
                        float floorY = _map.SampleHeight(p.x, p.z) + Lift;
                        if (y < floorY) y = floorY;
                    }
                    return new Vector3(p.x, y + 0.032f, p.z);
                }
            }
        }

        private void PaintThroughTerminal(JunctionGeometry junction, ChunkDetail detail, bool onGround)
        {
            var a = junction.Arms[junction.ThroughArmA];
            var b = junction.Arms[junction.ThroughArmB];
            var profile = _net.TryGetEdge(a.EdgeId, out var armEdge) ? RoadProfile.Get(armEdge) : RoadProfile.Get(a.Kind);
            var start = Vector(a.CenterAtTrim); var end = Vector(b.CenterAtTrim);
            var acrossStart = Vector3.Cross(Vector3.up, Vector(a.OutwardTangent)).normalized;
            var acrossEnd = Vector3.Cross(Vector(b.OutwardTangent), Vector3.up).normalized;
            float median = profile.MedianHalfWidth;
            if (median > 0) BandOnSurface(-median, median, 0, 1, .035f, Median);
            if (detail == ChunkDetail.Far) return;

            float length = Vector3.Distance(start, end);
            var lanes = profile.Lanes;
            for (int i = 1; i < lanes.Length; i++)
            {
                bool center = lanes[i - 1].Forward != lanes[i].Forward;
                if (center && median > 0) continue;
                float offset = (lanes[i - 1].LateralOffset + lanes[i].LateralOffset) / 2;
                for (float s = 1.15f; s + 1.15f < length; s += 5)
                    BandOnSurface(offset - .07f, offset + .07f, s / length,
                        Mathf.Min(s + 2.7f, length - 1.15f) / length, .025f, center ? LanePaint : White);
            }

            if (profile.CurbParkingAllowed)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * profile.TravelHalfWidth;
                    for (float d = 0; d < length; d += 2.4f)
                        BandOnSurface(x - .07f, x + .07f, d / length, Mathf.Min(1, (d + 1.25f) / length), .025f, White);
                }
                foreach (var ramp in junction.Arms)
                {
                    if (ramp.Kind != RoadKind.HighwayRamp) continue;
                    var mouth = Vector(ramp.CenterAtTrim);
                    var outward = Vector(ramp.OutwardTangent).normalized;
                    var lateral = Vector3.Cross(Vector3.up, outward);
                    var axis = (end - start).normalized;
                    if (Vector3.Dot(axis, outward) < 0) axis = -axis;
                    if (Vector3.Dot(lateral, axis) < 0) lateral = -lateral;
                    float rampHalf = RoadProfile.Get(ramp.Kind).TravelHalfWidth;
                    var shoulder = mouth + lateral * rampHalf;
                    var outerEdge = mouth - lateral * rampHalf;
                    GuideStripe(junction, outerEdge, outerEdge - outward * 2.5f, onGround);
                    var origin = Vector(junction.Center);
                    var side = Mathf.Sign(Vector3.Dot(mouth - origin, acrossStart));
                    var tip = origin + acrossStart * (side * profile.TravelHalfWidth);
                    var basePoint = tip + axis * Vector3.Dot(shoulder - tip, axis);
                    if (Vector3.Distance(basePoint, tip) < 2f) continue;
                    GuideStripe(junction, tip, shoulder, onGround);
                    GuideStripe(junction, tip, basePoint, onGround);
                    for (int i = 1; i <= 4; i++)
                        GuideStripe(junction, Vector3.Lerp(tip, basePoint, i * .18f),
                            Vector3.Lerp(tip, shoulder, i * .18f + .09f), onGround);
                }
            }

            void BandOnSurface(float left, float right, float from, float to, float height, Color32 color)
            {
                var leftStart = start + acrossStart * left;
                var rightStart = start + acrossStart * right;
                var leftEnd = end + acrossEnd * left;
                var rightEnd = end + acrossEnd * right;
                Span<Vector3> band = stackalloc Vector3[4];
                band[0] = Vector3.Lerp(leftStart, leftEnd, from);
                band[1] = Vector3.Lerp(rightStart, rightEnd, from);
                band[2] = Vector3.Lerp(rightStart, rightEnd, to);
                band[3] = Vector3.Lerp(leftStart, leftEnd, to);
                PaintOnJunctionSurface(junction, band, height, color, onGround);
            }
        }

        private void GuideStripe(JunctionGeometry junction, Vector3 start, Vector3 end, bool onGround)
        {
            var offset = Vector3.Cross(Vector3.up, end - start).normalized * .075f;
            Span<Vector3> band = stackalloc Vector3[4] { start - offset, start + offset, end + offset, end - offset };
            PaintOnJunctionSurface(junction, band, .032f, White, onGround);
        }

        private void PaintOnJunctionSurface(JunctionGeometry junction, ReadOnlySpan<Vector3> band, float height, Color32 color, bool onGround)
        {
            // Clip the paint to each asphalt triangle so that the median follows the
            // junction surface even when an elevated ramp raises one side of the mesh.
            Span<Vector3> input = stackalloc Vector3[7];
            Span<Vector3> output = stackalloc Vector3[7];
            var inside = (band[0] + band[1] + band[2] + band[3]) * .25f;
            var triangles = junction.RoadwayTriangles;
            var polygon = junction.RoadwayPolygon;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int count = 3;
                for (int j = 0; j < count; j++) input[j] = Vector(polygon[triangles[i + j]]);
                for (int j = 0; j < band.Length && count >= 3; j++)
                {
                    var start = band[j];
                    var delta = band[(j + 1) % band.Length] - start;
                    float sign = Side(inside, start, delta) >= 0 ? 1 : -1;
                    int clipped = 0;
                    var previous = input[count - 1];
                    float previousSide = sign * Side(previous, start, delta);
                    for (int k = 0; k < count; k++)
                    {
                        var current = input[k];
                        float currentSide = sign * Side(current, start, delta);
                        if (previousSide * currentSide < 0)
                            output[clipped++] = Vector3.Lerp(previous, current, previousSide / (previousSide - currentSide));
                        if (currentSide >= 0) output[clipped++] = current;
                        previous = current;
                        previousSide = currentSide;
                    }
                    count = clipped;
                    var swap = input; input = output; output = swap;
                }
                for (int j = 1; j + 1 < count; j++)
                    if (Mathf.Abs(Side(input[j + 1], input[0], input[j] - input[0])) > .00001f)
                        _mesh.Reserve(3).AddTriangle(PaintPt(input[0]), PaintPt(input[j]), PaintPt(input[j + 1]), Vector3.up, color);

                Vector3 PaintPt(Vector3 p)
                {
                    float y = p.y + Lift;
                    if (onGround)
                    {
                        float floorY = _map.SampleHeight(p.x, p.z) + Lift;
                        if (y < floorY) y = floorY;
                    }
                    return new Vector3(p.x, y + height, p.z);
                }
            }

            static float Side(Vector3 point, Vector3 start, Vector3 delta) =>
                delta.z * (point.x - start.x) - delta.x * (point.z - start.z);
        }

        public void Dispose()
        {
            _net.NodeChanged -= NodeChanged; _net.EdgeChanged -= EdgeChanged;
            _buildings?.Dispose();
            _terrain?.Dispose();
            if (_outsideHighwaysMesh != null) UnityEngine.Object.Destroy(_outsideHighwaysMesh);
            if (_outsideHighwaysObj != null) UnityEngine.Object.Destroy(_outsideHighwaysObj);
            _mesh.Dispose();
            UnityEngine.Object.Destroy(_groundMaterial);
            UnityEngine.Object.Destroy(_seaMaterial);
        }
    }
}
