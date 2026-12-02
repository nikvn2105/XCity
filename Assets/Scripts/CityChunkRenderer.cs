using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed partial class CityChunkRenderer : IDisposable
    {
        internal const float BuildingWidthRatio = 0.72f;
        internal const float BuildingBase = 0.1f;
        internal const float SlopeFoundationWidth = 0.94f;

        internal static float LotTopY(int x, int z)
        {
            TerrainPatch surface = WorldTerrain.GetSurface(x, z);
            return surface.IsSlope ? surface.MaxY : surface.MaxY + BuildingBase;
        }

        // Building factories already add the classic pad thickness to their mesh origin.
        internal static float LotMeshOriginY(int x, int z)
        {
            TerrainPatch surface = WorldTerrain.GetSurface(x, z);
            return surface.IsSlope ? surface.MaxY - BuildingBase : surface.MaxY;
        }
        private const int ChunkSize = ChunkRenderScheduler.Size;
        private const int ChunkCount = ChunkRenderScheduler.Count;
        private const int FarBlockChunks = 8;
        private const int FarBlockCount = (ChunkCount + FarBlockChunks - 1) / FarBlockChunks;
        internal const float RoadY = 0.048f;
        private const float CurbY = 0.106f;
        private const float PaintY = RoadY + 0.004f;
        private static readonly RoadConnections[] Directions =
        {
            RoadConnections.North, RoadConnections.East, RoadConnections.South, RoadConnections.West
        };
        private static readonly Color32 Asphalt = new Color32(62, 73, 84, 255);
        private static readonly Color32 Paving = new Color32(167, 163, 151, 255);
        private static readonly Color32 PedestrianPaving = new Color32(188, 143, 112, 255);
        private static readonly Color32 Curb = new Color32(135, 135, 127, 255);
        private static readonly Color32 Paint = new Color32(240, 231, 200, 255);
        private static readonly Color32 LanePaint = new Color32(236, 189, 98, 255);
        private static readonly Color32 GrassLight = new Color32(111, 144, 92, 255);
        private static readonly Color32 GrassDark = new Color32(79, 115, 77, 255);
        private static readonly Color32 MeadowWarm = new Color32(130, 152, 88, 255);
        private static readonly Color32 BeachSand = new Color32(200, 184, 142, 255);
        private static readonly Color32 BeachWetSand = new Color32(168, 152, 114, 255);
        private static readonly Color32 BankEarth = new Color32(124, 134, 110, 255);
        private static readonly Color32 FoamWhite = new Color32(226, 236, 240, 255);

        private static readonly Color32 HappinessRed = new Color32(214, 58, 52, 255);
        private static readonly Color32 HappinessYellow = new Color32(236, 198, 56, 255);
        private static readonly Color32 HappinessGreen = new Color32(66, 196, 92, 255);
        private static readonly Color32 NeutralLand = new Color32(124, 128, 134, 255);
        private static readonly Color32 NeutralLot = new Color32(142, 146, 152, 255);
        private static readonly Color32 NeutralRoad = new Color32(82, 86, 92, 255);
        private static readonly Color32 CoverageEducation = new Color32(64, 146, 232, 255);
        private static readonly Color32 CoverageHealth = new Color32(52, 202, 174, 255);
        private static readonly Color32 CoveragePolice = new Color32(94, 108, 236, 255);
        private static readonly Color32 CoverageFire = new Color32(236, 134, 52, 255);

        private readonly HashSet<Vector2Int> _dirtySurfaces = new HashSet<Vector2Int>();
        private readonly HashSet<Vector2Int> _dirtyScenery = new HashSet<Vector2Int>();
        private readonly HashSet<Vector2Int> _dirtyFar = new HashSet<Vector2Int>();
        private readonly HashSet<Vector2Int> _urgentFarBlocks = new HashSet<Vector2Int>();
        private readonly List<Vector2Int> _fadingChunks = new List<Vector2Int>(256);
        private readonly bool[,] _isFading = new bool[ChunkCount, ChunkCount];
        private readonly CrossfadeTrack[,] _groundTracks = new CrossfadeTrack[ChunkCount, ChunkCount];
        private readonly CrossfadeTrack[,] _sceneryTracks = new CrossfadeTrack[ChunkCount, ChunkCount];
        private readonly CrossfadeTrack[,] _glowTracks = new CrossfadeTrack[ChunkCount, ChunkCount];
        private readonly bool[,] _inMergedFar = new bool[ChunkCount, ChunkCount];
        private readonly Mesh[,] _farMeshes = new Mesh[FarBlockCount, FarBlockCount];
        private readonly GameObject[,] _farLayers = new GameObject[FarBlockCount, FarBlockCount];
        private readonly ChunkDetail[,] _details = new ChunkDetail[ChunkCount, ChunkCount];
        private readonly CellType[,] _renderedTypes = new CellType[CitySimulation.GridSize, CitySimulation.GridSize];
        private readonly MeshBuilder _surface = new MeshBuilder(wetSurfaces: true);
        private readonly MeshBuilder _props = new MeshBuilder();
        private readonly MeshBuilder _farSurface = new MeshBuilder(wetSurfaces: true);
        // Night-only light pools under street lamps: additive, no real lights (cheap on iPhone).
        private readonly MeshBuilder _glow = new MeshBuilder(wetSurfaces: true);
        private readonly Material _glowMaterial;
        private readonly CitySimulation _city;
        private readonly Material _material;
        private readonly Transform _root;
        private readonly RenderSlotPool _slotPool;
        private readonly float _cellSize;
        private readonly Texture2D _shoreTexture;

        private bool _infoView;
        private bool _trafficView;
        private int _lastTrafficVersion = -1;
        private long _lastInfoTick = -1;
        private Vector3 _eye;

        public CityChunkRenderer(CitySimulation city, float cellSize, Material material, Material waterMaterial, Transform parent)
        {
            _city = city;
            _cellSize = cellSize;
            _material = material;
            _waterMaterial = waterMaterial;
            _freshWaterProperties.SetFloat("_XCityFreshWater", 1f);
            Shader glow = Resources.Load<Shader>("XCityGlow");
            if (glow != null) _glowMaterial = new Material(glow);
            _root = new GameObject("Streets and Landscape").transform;
            _root.SetParent(parent, false);
            _slotPool = new RenderSlotPool(_root, "CityLayer");
            _shoreTexture = CreateShoreTexture();
            Shader.SetGlobalTexture("_XCityShoreTex", _shoreTexture);
            _curves = _city.RoadCurves;
            _city.RoadSegmentChanged += OnRoadSegmentChanged;
            _city.CellChanged += MarkDirty;
            _city.RoadEditChanged += MarkRoadEditDirty;
            _city.TerrainChanged += MarkTerrainDirty;
            _city.DiamondTileChanged += MarkSceneryDirty;
            _city.RampTileChanged += MarkSceneryDirty;
        }

        public bool InfoViewEnabled => _infoView;

        public void SetCameraPosition(Vector3 eye) => _eye = eye;

        public void SetMapOverlay(CityOverlayMode mode)
        {
            bool happiness = mode == CityOverlayMode.Happiness;
            bool traffic = mode == CityOverlayMode.Traffic;
            if (_infoView == happiness && _trafficView == traffic) return;
            bool trafficTransition = _trafficView || traffic;
            _infoView = happiness;
            _trafficView = traffic;
            _lastInfoTick = _city.TickCount;
            _lastTrafficVersion = _city.TrafficVersion;
            SnapGroundFades();
            MarkAllActiveInfoDirty();
            if (!trafficTransition) RebuildDirtyChunks(int.MaxValue);
        }

        public void SetDetail(int x, int z, ChunkDetail detail, bool animate = true)
        {
            ChunkDetail prev = _details[x, z];
            if (prev == detail) return;
            _details[x, z] = detail;
            var chunk = new Vector2Int(x, z);
            _dirtySurfaces.Remove(chunk);
            _dirtyScenery.Remove(chunk);

            bool wasInMergedFar = _inMergedFar[x, z];
            if (wasInMergedFar)
            {
                _inMergedFar[x, z] = false;
                var block = new Vector2Int(x / FarBlockChunks, z / FarBlockChunks);
                _dirtyFar.Remove(block);
                _urgentFarBlocks.Add(block);
            }

            if (detail != ChunkDetail.Full)
            {
                _sceneryTracks[x, z].FadeOutToEmpty(_slotPool, animate);
                _glowTracks[x, z].FadeOutToEmpty(_slotPool, animate);
            }

            if (detail == ChunkDetail.Hidden)
            {
                if (wasInMergedFar && animate) BuildSingleFarChunk(x, z, outgoing: true);
                _groundTracks[x, z].FadeOutToEmpty(_slotPool, animate);
            }
            else if (detail == ChunkDetail.Far)
            {
                if (!animate)
                {
                    _groundTracks[x, z].ReleaseAll(_slotPool);
                    _dirtyFar.Add(new Vector2Int(x / FarBlockChunks, z / FarBlockChunks));
                }
                else
                {
                    _groundTracks[x, z].PrepareReplacement(_slotPool, true);
                    BuildSingleFarChunk(x, z, outgoing: false);
                }
            }
            else
            {
                if (wasInMergedFar && animate) BuildSingleFarChunk(x, z, outgoing: true);
                // Ground entering from Hidden (screen edge / far clip) stays opaque so terrain never shows sky holes.
                _groundTracks[x, z].PrepareReplacement(_slotPool, animate && prev != ChunkDetail.Hidden);
                if (detail == ChunkDetail.Full)
                {
                    _sceneryTracks[x, z].PrepareReplacement(_slotPool, animate);
                    _glowTracks[x, z].PrepareReplacement(_slotPool, animate);
                }
                RebuildChunk(chunk, rebuildScenery: detail == ChunkDetail.Full);
            }

            if (detail == ChunkDetail.Hidden)
                ReleaseLayer(ref _freshWaterMeshes[x, z], ref _freshWaterLayers[x, z]);
            else if (prev == ChunkDetail.Hidden)
                BuildFreshWaterLayer(x, z);

            TrackFade(x, z);
        }

        private static void ReleaseLayer(ref Mesh mesh, ref GameObject layer)
        {
            if (layer != null)
            {
                layer.SetActive(false);
                UnityEngine.Object.Destroy(layer);
                layer = null;
            }
            if (mesh != null)
            {
                UnityEngine.Object.Destroy(mesh);
                mesh = null;
            }
        }

        private void MarkDirty(int x, int z)
        {
            CellType before = _renderedTypes[x, z];
            CellType after = _city.GetCell(x, z).Type;
            bool roadTouch = before == CellType.Road || after == CellType.Road;

            if (roadTouch) MarkRoadNeighborhood(x, z);
            else if (before != after || after == CellType.Rail) MarkChunk(x, z, includeScenery: true);
            else if (after == CellType.PortYard || _infoView)
            {
                MarkChunk(x, z, includeScenery: false);
            }

            if (roadTouch && _city.RoadSegments.Count != 0)
            {
                // A new grid arm may make an adjacent spline cell a junction, changing
                // the ribbon mouth on the other side of that cell as well.
                for (int dx = -2; dx <= 2; dx++)
                for (int dz = -2; dz <= 2; dz++)
                    if (Mathf.Abs(dx) + Mathf.Abs(dz) <= 2 && _city.SegmentAt(x + dx, z + dz) != 0)
                        MarkChunk(x + dx, z + dz, includeScenery: true);
            }

            if (_infoView && (roadTouch || BuildingCatalog.IsPublicService(before) || BuildingCatalog.IsPublicService(after)))
                MarkAllActiveInfoDirty();
        }

        private void MarkSceneryDirty(int x, int z) => MarkChunk(x, z, includeScenery: true);

        private void MarkTerrainDirty(int x, int z)
        {
            MarkChunk(x, z, includeScenery: true);
            if (WorldTerrain.IsFreshWater(x, z) && TryGetBankOwner(x, z, out int ownerX, out int ownerZ))
                MarkChunk(ownerX, ownerZ, includeScenery: false);
        }

        private void MarkRoadNeighborhood(int x, int z)
        {
            // A seam depends on both candidate partners and their adjacent avenue rows.
            const int radius = 4;
            int maxX = Mathf.Min(CitySimulation.GridSize - 1, x + radius) / ChunkSize;
            int maxZ = Mathf.Min(CitySimulation.GridSize - 1, z + radius) / ChunkSize;
            for (int cx = Mathf.Max(0, x - radius) / ChunkSize; cx <= maxX; cx++)
            for (int cz = Mathf.Max(0, z - radius) / ChunkSize; cz <= maxZ; cz++)
                MarkChunk(cx * ChunkSize, cz * ChunkSize, includeScenery: true);
        }

        private void MarkRoadEditDirty(int x, int z) => MarkChunk(x, z, includeScenery: true);

        private void MarkChunk(int x, int z, bool includeScenery)
        {
            if (x < 0 || z < 0 || x >= CitySimulation.GridSize || z >= CitySimulation.GridSize) return;
            int cx = x / ChunkSize;
            int cz = z / ChunkSize;
            ChunkDetail detail = _details[cx, cz];
            if (detail == ChunkDetail.Full || detail == ChunkDetail.Overview || (detail == ChunkDetail.Far && !_inMergedFar[cx, cz]))
            {
                var chunk = new Vector2Int(cx, cz);
                _dirtySurfaces.Add(chunk);
                if (includeScenery && detail == ChunkDetail.Full) _dirtyScenery.Add(chunk);
            }
            else if (detail == ChunkDetail.Far)
            {
                _dirtyFar.Add(new Vector2Int(cx / FarBlockChunks, cz / FarBlockChunks));
            }
        }

        private void MarkAllActiveInfoDirty()
        {
            for (int cx = 0; cx < ChunkCount; cx++)
            {
                for (int cz = 0; cz < ChunkCount; cz++)
                {
                    ChunkDetail detail = _details[cx, cz];
                    if (detail == ChunkDetail.Full || detail == ChunkDetail.Overview || (detail == ChunkDetail.Far && !_inMergedFar[cx, cz]))
                        _dirtySurfaces.Add(new Vector2Int(cx, cz));
                    else if (detail == ChunkDetail.Far)
                        _dirtyFar.Add(new Vector2Int(cx / FarBlockChunks, cz / FarBlockChunks));
                }
            }
        }

        public void RebuildDirtyChunks(int budget)
        {
            if ((_infoView && _city.TickCount != _lastInfoTick) ||
                ((_infoView || _trafficView) && _city.TrafficVersion != _lastTrafficVersion))
            {
                _lastInfoTick = _city.TickCount;
                _lastTrafficVersion = _city.TrafficVersion;
                MarkAllActiveInfoDirty();
            }

            while (_dirtySurfaces.Count > 0 && budget > 0)
            {
                budget--;
                var pending = _dirtySurfaces.GetEnumerator();
                pending.MoveNext();
                Vector2Int chunk = pending.Current;
                _dirtySurfaces.Remove(chunk);
                if (_details[chunk.x, chunk.y] == ChunkDetail.Far)
                {
                    _dirtyScenery.Remove(chunk);
                    if (!_inMergedFar[chunk.x, chunk.y]) BuildSingleFarChunk(chunk.x, chunk.y, outgoing: false);
                    continue;
                }
                bool rebuildScenery = _dirtyScenery.Remove(chunk) && _details[chunk.x, chunk.y] == ChunkDetail.Full;
                RebuildChunk(chunk, rebuildScenery);
            }

            while (_dirtyFar.Count > 0 && budget > 0)
            {
                budget--;
                Vector2Int block = PopClosestFarBlock();
                RebuildFarBlock(block);
            }
        }

        private Vector2Int PopClosestFarBlock()
        {
            float blockSpan = FarBlockChunks * ChunkSize * _cellSize;
            Vector2Int best = default;
            float bestDistSq = float.MaxValue;
            foreach (Vector2Int block in _dirtyFar)
            {
                float bx = (block.x + 0.5f) * blockSpan - _eye.x;
                float bz = (block.y + 0.5f) * blockSpan - _eye.z;
                float distSq = bx * bx + bz * bz;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = block;
                }
            }
            _dirtyFar.Remove(best);
            return best;
        }

        private void RebuildChunk(Vector2Int chunk, bool rebuildScenery)
        {
            _surface.Clear();
            if (rebuildScenery)
            {
                _props.Clear();
                _glow.Clear();
            }
            bool full = _details[chunk.x, chunk.y] == ChunkDetail.Full;
            bool emitScenery = full && rebuildScenery;
            int startX = chunk.x * ChunkSize;
            int startZ = chunk.y * ChunkSize;
            for (int x = startX; x < Mathf.Min(startX + ChunkSize, CitySimulation.GridSize); x++)
            {
                for (int z = startZ; z < Mathf.Min(startZ + ChunkSize, CitySimulation.GridSize); z++)
                {
                    CityCell cell = _city.GetCell(x, z);
                    _renderedTypes[x, z] = cell.Type;
                    float elevation = WorldTerrain.SurfaceY(x, z);
                    var center = new Vector3((x - startX + 0.5f) * _cellSize, elevation, (z - startZ + 0.5f) * _cellSize);
                    _surface.WetSurface = false;
                    _surface.SetFrame(center, 0);
                    if (emitScenery) _props.SetFrame(center, 0);
                    AddElevatedHighwaySurface(_surface, x, z, center, full, emitScenery);
                    AddDiamondRamps(_surface, x, z, center);
                    AddPresetRamp(_surface, x, z, center, full);
                    if (_city.TryGetBridgeProfile(x, z, out BridgeProfile bridge) || _city.TryGetOverpassProfile(x, z, out bridge))
                    {
                        if (bridge.IsOverpass && cell.IsBridge)
                            AddSlopedGround(_surface, WorldTerrain.GetSurface(x, z), GetFarTileColor(default, x, z));
                        _surface.WetSurface = true;
                        center.y = 0f; // Bridge profiles already include bank elevation.
                        AddBridge(center, bridge, full, emitScenery, x, z);
                        AddRoadDetails(_surface, center, x, z, cell, bridge);
                        if (emitScenery && cell.RoadType == RoadType.Boulevard)
                            AddBoulevardTrees(center, x, z, bridge);
                        if (cell.IsBridge) continue;
                        center.y = elevation;
                        _surface.SetFrame(center, 0);
                        if (emitScenery) _props.SetFrame(center, 0);
                    }
                    if (!WorldTerrain.IsLand(x, z)) continue;
                    AddFreshWaterBanks(_surface, x, z, center);
                    TerrainPatch surface = WorldTerrain.GetSurface(x, z);
                    AddCoast(x, z, cell.Type);
                    if (cell.Type == CellType.Road)
                    {
                        _surface.WetSurface = true;
                        if (cell.RoadType == RoadType.Highway)
                        {
                            AddHighwaySurface(_surface, x, z, center, full, emitScenery);
                            continue;
                        }
                        if (AddCurvedRoadTile(_surface, x, z, surface, center, cell, emitScenery)) continue;
                        if (cell.RoadType == RoadType.Avenue && AddWideAvenueTile(_surface, center, x, z, emitScenery))
                        {
                            AddAvenueOverpassDeck(_surface, center, x, z, cell.AvenueOverpassMedian, full);
                            continue;
                        }
                        if (cell.RoadType == RoadType.Pedestrian || full || surface.IsSlope || ConnectsToSlope(x, z) ||
                            RampLanding(x, z) != null ||
                            (_city.DiamondAt(x, z)?.TryBankOutward(x, z, out _) ?? false) ||
                            _city.Roads.GetEdit(x, z) != 0 || _city.BusBaySide(x, z) != RoadConnections.None)
                            AddStreet(_surface, center, surface, x, z, emitScenery &&
                                cell.RoadType != RoadType.Boulevard && _city.DiamondAt(x, z) == null && _city.PresetRampAt(x, z) == null);
                        else AddOverviewStreet(center, x, z);
                        AddRoadDetails(_surface, center, x, z, cell);
                        if (emitScenery && cell.RoadType == RoadType.Boulevard && _city.BusBaySide(x, z) == RoadConnections.None)
                            AddBoulevardTrees(center, x, z);
                    }
                    else if (cell.Type is CellType.RailYard or CellType.PortYard)
                        AddContainerYardTile(_surface, center, cell, x, z);
                    else if (cell.Type == CellType.Rail)
                        AddRailTile(_surface, center, cell.RailLinks, cell.RailCurve, surface, full);
                    else if (_city.ThroughStationTrack(x, z) is var stationTrack && stationTrack != RoadConnections.None)
                        AddRailTile(_surface, center, stationTrack, default, surface, full);
                    else if (cell.Type == CellType.Sidewalk)
                        AddSidewalkPavers(_surface, surface, x, z, full);
                    else
                        AddLot(cell, x, z, full, emitScenery, surface);
                }
            }

            var origin = new Vector3(startX * _cellSize, 0, startZ * _cellSize);
            ApplyTrackLayer(_surface, ref _groundTracks[chunk.x, chunk.y], origin, ShadowCastingMode.Off);
            if (emitScenery) ApplyTrackLayer(_props, ref _sceneryTracks[chunk.x, chunk.y], origin, ShadowCastingMode.On);
            if (emitScenery && _glowMaterial != null)
                ApplyTrackLayer(_glow, ref _glowTracks[chunk.x, chunk.y], origin, ShadowCastingMode.Off, _glowMaterial);
        }

        private void RebuildFarBlock(Vector2Int block)
        {
            _farSurface.Clear();
            _farSurface.SetFrame(Vector3.zero, 0);

            int startCx = block.x * FarBlockChunks;
            int startCz = block.y * FarBlockChunks;
            int endCx = Mathf.Min(startCx + FarBlockChunks, ChunkCount);
            int endCz = Mathf.Min(startCz + FarBlockChunks, ChunkCount);
            int originX = startCx * ChunkSize;
            int originZ = startCz * ChunkSize;

            for (int cx = startCx; cx < endCx; cx++)
            {
                for (int cz = startCz; cz < endCz; cz++)
                {
                    if (_details[cx, cz] != ChunkDetail.Far || _groundTracks[cx, cz].IsAnimating) continue;
                    AppendFarChunkSurface(_farSurface, cx, cz, originX, originZ);
                    _inMergedFar[cx, cz] = true;
                    if (_groundTracks[cx, cz].Current.Valid)
                        _groundTracks[cx, cz].ReleaseAll(_slotPool);
                }
            }

            if (_farSurface.VertexCount == 0)
            {
                ReleaseLayer(ref _farMeshes[block.x, block.y], ref _farLayers[block.x, block.y]);
                return;
            }

            var origin = new Vector3(originX * _cellSize, 0f, originZ * _cellSize);
            ApplyLayer(_farSurface, ref _farMeshes[block.x, block.y], ref _farLayers[block.x, block.y], "GroundFar", origin, ShadowCastingMode.Off);
        }

        private void AppendFarChunkSurface(MeshBuilder target, int cx, int cz, int originX, int originZ)
        {
            int minTileX = cx * ChunkSize;
            int maxTileX = Mathf.Min(minTileX + ChunkSize, CitySimulation.GridSize);
            int minTileZ = cz * ChunkSize;
            int maxTileZ = Mathf.Min(minTileZ + ChunkSize, CitySimulation.GridSize);
            float half = _cellSize * 0.5f;

            for (int x = minTileX; x < maxTileX; x++)
            {
                float x0 = (x - originX) * _cellSize;
                float x1 = x0 + _cellSize;

                bool hasSpan = false;
                float spanZ0 = 0f;
                float spanZ1 = 0f;
                float spanY = 0f;
                uint spanColorKey = 0u;
                Color32 spanColor = default;

                for (int z = minTileZ; z < maxTileZ; z++)
                {
                    CityCell cell = _city.GetCell(x, z);
                    _renderedTypes[x, z] = cell.Type;
                    float z0 = (z - originZ) * _cellSize;
                    float z1 = z0 + _cellSize;

                    float elevation = WorldTerrain.SurfaceY(x, z);
                    var groundCenter = new Vector3(x0 + half, elevation, z0 + half);
                    target.WetSurface = false;
                    target.SetFrame(groundCenter, 0);
                    AddElevatedHighwaySurface(target, x, z, groundCenter, near: false, lamps: false);
                    AddDiamondRamps(target, x, z, groundCenter);
                    AddPresetRamp(target, x, z, groundCenter, near: false);
                    TerrainPatch surface = WorldTerrain.GetSurface(x, z);
                    bool shaped = surface.IsSlope || (cell.Type == CellType.Road && RampLanding(x, z) != null);
                    if (WorldTerrain.IsLand(x, z))
                    {
                        AddFreshWaterBanks(target, x, z, groundCenter);
                        AddFarWaterBank(target, surface, x, z);
                    }
                    if (cell.Type == CellType.Road && (_city.SegmentAt(x, z) != 0 || _curves.IsJunction(x, z)))
                    {
                        target.SetFrame(Vector3.zero, 0);
                        FlushSpan();
                        var center = new Vector3(x0 + half, elevation, z0 + half);
                        target.SetFrame(center, 0);
                        target.WetSurface = true;
                        AddCurvedRoadTile(target, x, z, surface, center, cell, false);
                        target.SetFrame(Vector3.zero, 0);
                        continue;
                    }
                    var stationTrack = _city.ThroughStationTrack(x, z);
                    if (cell.Type is CellType.RailYard or CellType.PortYard)
                    {
                        target.SetFrame(Vector3.zero, 0);
                        FlushSpan();
                        AddContainerYardTile(target, groundCenter, cell, x, z);
                        target.SetFrame(Vector3.zero, 0);
                        continue;
                    }
                    if (cell.Type == CellType.Rail || stationTrack != RoadConnections.None)
                    {
                        target.SetFrame(Vector3.zero, 0);
                        FlushSpan();
                        AddRailTile(target, groundCenter, stationTrack | cell.RailLinks, cell.RailCurve, surface, detailed: false);
                        target.SetFrame(Vector3.zero, 0);
                        continue;
                    }
                    if (shaped)
                    {
                        target.SetFrame(Vector3.zero, 0);
                        FlushSpan();
                        target.SetFrame(new Vector3(x0 + half, elevation, z0 + half), 0);
                        if (cell.Type == CellType.Road)
                        {
                            var center = new Vector3(x0 + half, elevation, z0 + half);
                            target.WetSurface = true;
                            AddStreet(target, center, surface, x, z, false);
                            AddRoadDetails(target, center, x, z, cell);
                        }
                        else if (cell.Type == CellType.Sidewalk)
                            AddSidewalkPavers(target, surface, x, z, detail: false);
                        else
                        {
                            Color32 color = GetFarTileColor(cell, x, z);
                            AddSlopedGround(target, surface, color);
                            if (cell.Type is not (CellType.Empty or CellType.FarmField))
                                AddLotFoundation(target, surface, color, color);
                        }
                    }
                    target.SetFrame(Vector3.zero, 0);
                    if (shaped) continue;

                    if (_city.TryGetBridgeProfile(x, z, out BridgeProfile bridge) || _city.TryGetOverpassProfile(x, z, out bridge))
                    {
                        FlushSpan();
                        if (bridge.IsOverpass && cell.IsBridge)
                            target.AddFlatQuad(x0, z0, x1, z1, elevation + .007f, GetFarTileColor(default, x, z));
                        target.WetSurface = true;
                        Color32 roadColor = GetRoadColor(x, z);
                        int turn = bridge.Axis == CitySimulation.BridgeAlongX ? 1 : 0;
                        target.SetFrame(new Vector3(x0 + half, 0f, z0 + half), turn);
                        bool diamondApproach = bridge.IsOverpass && (bridge.Index == 0 || bridge.Index == bridge.Count - 1) &&
                            _city.DiamondAt(x, z) != null;
                        float spanLane = diamondApproach ? DiamondDeckRim * _cellSize : RoadHalfWidth(cell.RoadType);
                        int slices = bridge.IsOverpass ? BridgeProfile.OverpassSlices : 2;
                        for (int i = 0; i < slices; i++)
                            Strip(i / (float)slices, (i + 1f) / slices);
                        AddRoadDetails(target, new Vector3(x0 + half, 0f, z0 + half), x, z, cell, bridge);
                        target.SetFrame(Vector3.zero, 0);

                        void Strip(float from, float to)
                        {
                            float lower = bridge.HeightAt(from) + RoadY, upper = bridge.HeightAt(to) + RoadY;
                            float z0 = from * _cellSize - half, z1 = to * _cellSize - half;
                            var a = new Vector3(-spanLane, lower, z0);
                            var b = new Vector3(-spanLane, upper, z1);
                            var c = new Vector3(spanLane, upper, z1);
                            var d = new Vector3(spanLane, lower, z0);
                            if (bridge.IsOverpass)
                                target.AddSmoothStrip(a, b, c, d, BridgeNormal(bridge, from), BridgeNormal(bridge, to), roadColor);
                            else target.AddQuad(a, b, c, d, Vector3.up, roadColor);
                        }
                        if (cell.IsBridge) continue;
                    }

                    if (!WorldTerrain.IsLand(x, z))
                    {
                        FlushSpan();
                        continue;
                    }

                    if (cell.Type == CellType.Road)
                    {
                        FlushSpan();
                        target.WetSurface = true;
                        var tileCenter = new Vector3(x0 + half, elevation, z0 + half);
                        if (cell.RoadType == RoadType.Highway)
                        {
                            AddHighwaySurface(target, x, z, tileCenter, near: false, lamps: false);
                            target.SetFrame(Vector3.zero, 0);
                            continue;
                        }
                        if (cell.RoadType == RoadType.Avenue && AddWideAvenueTile(target, tileCenter, x, z, false))
                        {
                            AddAvenueOverpassDeck(target, tileCenter, x, z, cell.AvenueOverpassMedian, false);
                            target.SetFrame(Vector3.zero, 0);
                            continue;
                        }
                        if (cell.RoadType == RoadType.Pedestrian || ConnectsToSlope(x, z) ||
                            (_city.DiamondAt(x, z)?.TryBankOutward(x, z, out _) ?? false) ||
                            _city.Roads.GetEdit(x, z) != 0 || _city.BusBaySide(x, z) != RoadConnections.None)
                        {
                            AddStreet(target, tileCenter, surface, x, z, false);
                            AddRoadDetails(target, tileCenter, x, z, cell);
                            target.SetFrame(Vector3.zero, 0);
                            continue;
                        }
                        float roadHalfWidth = RoadHalfWidth(cell.RoadType);
                        Color32 groundUnderRoad = _infoView ? GetInfoGroundColor(cell, x, z) : Paving;
                        target.AddFlatQuad(x0, z0, x1, z1, elevation + 0.007f, groundUnderRoad);
                        Color32 roadColor = GetRoadColor(x, z);
                        float centerX = x0 + half;
                        float centerZ = z0 + half;
                        RoadConnections links = _city.Roads.SurfaceConnections(x, z);
                        float rx0 = (links & RoadConnections.West) != 0 ? x0 : centerX - roadHalfWidth;
                        float rx1 = (links & RoadConnections.East) != 0 ? x1 : centerX + roadHalfWidth;
                        float rz0 = (links & RoadConnections.South) != 0 ? z0 : centerZ - roadHalfWidth;
                        float rz1 = (links & RoadConnections.North) != 0 ? z1 : centerZ + roadHalfWidth;
                        target.AddFlatQuad(rx0, centerZ - roadHalfWidth, rx1, centerZ + roadHalfWidth, elevation + RoadY, roadColor);
                        if (rz0 < centerZ - roadHalfWidth || rz1 > centerZ + roadHalfWidth)
                            target.AddFlatQuad(centerX - roadHalfWidth, rz0, centerX + roadHalfWidth, rz1, elevation + RoadY, roadColor);
                        AddRoadDetails(target, new Vector3(centerX, elevation, centerZ), x, z, cell);
                        target.SetFrame(Vector3.zero, 0);
                        continue;
                    }

                    bool naturalHeight = cell.Type is CellType.Empty or CellType.FarmField || HasCustomParkSurface(cell, x, z);
                    float tileY = elevation + (cell.Type == CellType.Sidewalk ? SidewalkPavingY : naturalHeight ? 0.007f : BuildingBase);
                    Color32 tileColor = GetFarTileColor(cell, x, z);
                    uint colorKey = ((uint)tileColor.r << 16) | ((uint)tileColor.g << 8) | tileColor.b;

                    if (hasSpan && Mathf.Approximately(spanZ1, z0) && Mathf.Approximately(spanY, tileY) && spanColorKey == colorKey)
                    {
                        spanZ1 = z1;
                    }
                    else
                    {
                        FlushSpan();
                        hasSpan = true;
                        spanZ0 = z0;
                        spanZ1 = z1;
                        spanY = tileY;
                        spanColorKey = colorKey;
                        spanColor = tileColor;
                    }
                }

                FlushSpan();

                void FlushSpan()
                {
                    if (!hasSpan) return;
                    target.WetSurface = false;
                    target.AddFlatQuad(x0, spanZ0, x1, spanZ1, spanY, spanColor);
                    hasSpan = false;
                }
            }
        }

        private void ApplyLayer(MeshBuilder builder, ref Mesh mesh, ref GameObject layer, string name, Vector3 origin, ShadowCastingMode shadows,
            Material material = null)
        {
            if (mesh == null)
            {
                if (builder.VertexCount == 0) return;
                mesh = new Mesh { name = name };
                mesh.MarkDynamic();
                layer = new GameObject(name);
                layer.transform.SetParent(_root, false);
                layer.transform.localPosition = origin;
                layer.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = layer.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material ?? _material;
                renderer.shadowCastingMode = shadows;
                renderer.receiveShadows = material == null;
            }
            builder.ApplyTo(mesh);
        }

        private void AddBridge(Vector3 center, BridgeProfile bridge, bool full, bool emitScenery, int x, int z)
        {
            int turn = bridge.Axis == CitySimulation.BridgeAlongX ? 1 : 0;
            _surface.SetFrame(center, turn);
            if (emitScenery) _props.SetFrame(center, turn);
            float half = _cellSize * 0.5f;
            float lane = RoadHalfWidth(_city.GetCell(x, z).RoadType);
            float edge = half * 0.94f;
            var concrete = new Color32(147, 153, 150, 255);
            var steel = new Color32(77, 94, 97, 255);
            Color32 roadColor = GetRoadColor(x, z);
            Color32 walkwayColor = _infoView ? GetInfoGroundColor(_city.GetCell(x, z), x, z) : Paving;
            var diamond = bridge.IsOverpass && (bridge.Index == 0 || bridge.Index == bridge.Count - 1)
                ? _city.DiamondAt(x, z) : null;

            int slices = bridge.IsOverpass && bridge.Start != bridge.End ? BridgeProfile.OverpassSlices : 2;
            for (int i = 0; i < slices; i++)
                DeckSlice(i * _cellSize / slices - half, (i + 1) * _cellSize / slices - half);

            if (emitScenery)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float rail = side * (edge - 0.065f);
                    AddPost(-half * .5f);
                    AddPost(half * .5f);

                    void AddPost(float zPos)
                    {
                        if (OpensIntoRamp(side, zPos)) return;
                        _props.AddBox(new Vector3(rail, Grade(zPos) + 0.21f, zPos),
                            new Vector3(0.061f, 0.22f, 0.065f), steel, steel);
                    }
                }
            }

            if (full && emitScenery && bridge.HasNavigationOpening &&
                Mathf.Abs(bridge.Index + 0.5f - bridge.Count * 0.5f) <= 0.55f)
            {
                var channelGreen = new Color32(58, 242, 134, 0);
                float beaconY = bridge.Middle + RoadY - BridgeProfile.DeckThickness - 0.06f;
                _props.AddBox(new Vector3(-edge, beaconY, 0f), new Vector3(0.14f, 0.12f, 0.24f), channelGreen, channelGreen);
                _props.AddBox(new Vector3(edge, beaconY, 0f), new Vector3(0.14f, 0.12f, 0.24f), channelGreen, channelGreen);
            }

            bool isGatewayTower = !bridge.IsOverpass && full && bridge.Count >= 5 && !bridge.HasNavigationOpening &&
                (IsNavigationIndex(bridge.Index - 1, bridge.Count) || IsNavigationIndex(bridge.Index + 1, bridge.Count));
            if ((bridge.IsOverpass && (bridge.Index == bridge.Count / 2 ||
                _city.Roads.IsDiamondDeck(x, z) && _city.GetCell(x, z).RoadType == RoadType.Highway)) ||
                bridge.HasNavigationOpening || (!isGatewayTower && bridge.Index % 2 != 0 && bridge.Index != bridge.Count - 1))
                return;
            if (!full || emitScenery)
            {
                float pierBase = WorldTerrain.SurfaceY(x, z) + (bridge.IsOverpass ? 0f : BridgeProfile.WaterSurface - 0.30f);
                float bearing = bridge.Middle + RoadY - BridgeProfile.DeckThickness;
                MeshBuilder support = full ? _props : _surface;
                support.AddBox(new Vector3(0f, (pierBase + bearing) * 0.5f, 0f),
                    new Vector3(0.72f, bearing - pierBase, 0.70f), concrete, concrete);
                support.AddBox(new Vector3(0f, bearing - 0.09f, 0f),
                    new Vector3(edge * 1.55f, 0.18f, 0.57f), concrete, concrete);
                // Towers are scenery props, so they follow the same emitScenery split as the piers.
                if (isGatewayTower && emitScenery)
                    AddBridgeTowers(bridge.Middle, edge, bearing, concrete, steel);
            }

            float Grade(float zPos) => bridge.HeightAt((zPos + half) / _cellSize);

            bool OpensIntoRamp(int side, float along)
            {
                if (diamond == null || Grade(along) - diamond.Height > DiamondJoinRise) return false;
                return Covers(side * lane) || Covers(side * edge);

                bool Covers(float across)
                {
                    var p = turn == 0 ? new RoadPoint(across, along) : new RoadPoint(along, -across);
                    var point = new RoadPoint(x + .5f, z + .5f) + p / _cellSize;
                    return DiamondCoversPoint(diamond, point);
                }
            }

            void DeckSlice(float from, float to)
            {
                Strip(-lane, lane, from, to, RoadY, roadColor);
                for (int side = -1; side <= 1; side += 2)
                {
                    float curb = side * lane;
                    float rim = side * edge;
                    if (OpensIntoRamp(side, (from + to) * .5f))
                    {
                        Strip(Mathf.Min(curb, rim), Mathf.Max(curb, rim), from, to, RoadY, roadColor);
                        continue;
                    }
                    Strip(Mathf.Min(curb, rim), Mathf.Max(curb, rim), from, to, CurbY, walkwayColor);
                    float low = RoadY - BridgeProfile.DeckThickness;
                    Side(rim, from, to, low, CurbY, side * Vector3.right, concrete);
                    Side(curb, from, to, RoadY, CurbY, -side * Vector3.right, Curb);
                    if (emitScenery)
                    {
                        float rail = rim - side * 0.065f;
                        Side(rail, from, to, 0.27f, 0.33f, Vector3.right, steel);
                        Side(rail, from, to, 0.27f, 0.33f, Vector3.left, steel);
                    }
                }

                float bottom = RoadY - BridgeProfile.DeckThickness;
                _surface.AddQuad(new Vector3(-edge, Grade(from) + bottom, from), new Vector3(-edge, Grade(to) + bottom, to),
                    new Vector3(edge, Grade(to) + bottom, to), new Vector3(edge, Grade(from) + bottom, from),
                    Vector3.down, concrete);
                if (full && _city.GetCell(x, z).RoadType == RoadType.Street)
                    Strip(-0.041f, 0.041f, Mathf.Max(from, -0.31f), Mathf.Min(to, 0.31f), PaintY, LanePaint);
            }

            void Strip(float left, float right, float from, float to, float y, Color32 color)
            {
                if (from >= to) return;
                var a = new Vector3(left, Grade(from) + y, from);
                var b = new Vector3(left, Grade(to) + y, to);
                var c = new Vector3(right, Grade(to) + y, to);
                var d = new Vector3(right, Grade(from) + y, from);
                if (bridge.IsOverpass)
                    _surface.AddSmoothStrip(a, b, c, d, BridgeNormal(bridge, (from + half) / _cellSize),
                        BridgeNormal(bridge, (to + half) / _cellSize), color);
                else _surface.AddQuad(a, b, c, d, Vector3.up, color);
            }

            void Side(float xPos, float from, float to, float bottom, float top, Vector3 normal, Color32 color)
            {
                _surface.AddQuad(new Vector3(xPos, Grade(from) + bottom, from), new Vector3(xPos, Grade(to) + bottom, to),
                    new Vector3(xPos, Grade(to) + top, to), new Vector3(xPos, Grade(from) + top, from), normal, color);
            }
        }

        private Vector3 BridgeNormal(BridgeProfile profile, float progress) =>
            new Vector3(0f, 1f, -profile.SlopeAt(progress) / _cellSize);

        private void AddAvenueOverpassDeck(MeshBuilder mesh, Vector3 center, int x, int z,
            RoadConnections median, bool detail)
        {
            if (median == RoadConnections.None || !_city.TryGetAvenueOverpassProfile(x, z, out var profile)) return;
            bool alongX = profile.Axis == CitySimulation.BridgeAlongX;
            float sign = median is RoadConnections.East or RoadConnections.North ? 1f : -1f;
            float half = _cellSize * 0.5f;
            float elevation = center.y;
            var asphalt = GetRoadColor(x, z);
            var concrete = new Color32(147, 153, 150, 255);
            var rail = new Color32(82, 98, 100, 255);
            const float lift = RoadY + .004f;
            int slices = profile.Start != profile.End ? BridgeProfile.OverpassSlices : 1;
            center.y = 0f;
            mesh.SetFrame(center, 0);
            for (int i = 0; i < slices; i++)
            {
                float from = i / (float)slices, to = (i + 1f) / slices;
                Strip(0f, half, lift, asphalt);
                mesh.AddQuad(Point(from, 0f, lift - BridgeProfile.DeckThickness),
                    Point(from, half, lift - BridgeProfile.DeckThickness), Point(to, half, lift - BridgeProfile.DeckThickness),
                    Point(to, 0f, lift - BridgeProfile.DeckThickness), Vector3.down, concrete);
                Side(0f, lift - BridgeProfile.DeckThickness, lift, concrete);
                if (!_infoView) Strip(half * .92f, half * .96f, lift + .006f, LanePaint);
                if (detail) Side(0.035f, lift, lift + .22f, rail, true);

                void Strip(float lo, float hi, float y, Color32 color)
                {
                    Vector3 Normal(float t) => (Vector3.up - (alongX ? Vector3.right : Vector3.forward) *
                        (profile.SlopeAt(t) / _cellSize)).normalized;
                    mesh.AddSmoothStrip(Point(from, lo, y), Point(from, hi, y), Point(to, hi, y),
                        Point(to, lo, y), Normal(from), Normal(to), color);
                }

                void Side(float across, float bottom, float top, Color32 color, bool tapered = false)
                {
                    float First(float t) => tapered ? Mathf.Clamp01((profile.HeightAt(t) - elevation) * 3f) : 1f;
                    var outward = (alongX ? Vector3.back : Vector3.left) * sign;
                    Vector3 a = Point(from, across, bottom), b = Point(to, across, bottom);
                    Vector3 c = Point(to, across, Mathf.Lerp(bottom, top, First(to)));
                    Vector3 d = Point(from, across, Mathf.Lerp(bottom, top, First(from)));
                    mesh.AddQuad(a, b, c, d, outward, color);
                    if (tapered) mesh.AddQuad(a, b, c, d, -outward, color);
                }

                Vector3 Point(float along, float across, float y) => alongX
                    ? new Vector3(along * _cellSize - half, profile.HeightAt(along) + y, across * sign)
                    : new Vector3(across * sign, profile.HeightAt(along) + y, along * _cellSize - half);
            }

            // Each half contributes one side of the median pier. Keep the crossing itself clear.
            if (profile.Index is 3 or 5)
            {
                float height = profile.Middle + lift - BridgeProfile.DeckThickness - elevation;
                float centerAcross = sign * (half - .16f);
                var pier = new Vector3(alongX ? 0f : centerAcross, elevation + height * .5f, alongX ? centerAcross : 0f);
                mesh.AddBox(pier, new Vector3(alongX ? .55f : .32f, height, alongX ? .32f : .55f), concrete, concrete);
            }
        }

        internal static void ApplyRoadGrade(CitySimulation city, Vector2Int cell, float cellSize,
            ref Vector3 position, ref Vector3 tangent, int heading = -1, bool avenueOverpass = false)
        {
            bool bridgeRoad = city.TryGetBridgeProfile(cell.x, cell.y, out BridgeProfile bridge);
            if (avenueOverpass && !bridgeRoad)
                bridgeRoad = city.TryGetAvenueOverpassProfile(cell.x, cell.y, out bridge);
            if (!bridgeRoad && heading >= 0 &&
                (city.Roads.OverpassCrossing(cell.x, cell.y) & (RoadConnections)(1 << heading)) != 0)
                bridgeRoad = city.TryGetOverpassProfile(cell.x, cell.y, out bridge);
            if (!bridgeRoad)
            {
                TerrainPatch surface = WorldTerrain.GetSurface(cell.x, cell.y);
                float u = position.x / cellSize - cell.x;
                float v = position.z / cellSize - cell.y;
                if (city.SegmentAt(cell.x, cell.y) != 0 && (u < 0f || u > 1f || v < 0f || v > 1f))
                {
                    // A U-turn can end at a diagonal spline slice outside the raster cell.
                    int x = Mathf.FloorToInt(position.x / cellSize), z = Mathf.FloorToInt(position.z / cellSize);
                    surface = WorldTerrain.GetSurface(x, z);
                    u = position.x / cellSize - x;
                    v = position.z / cellSize - z;
                }
                u = Mathf.Clamp01(u);
                v = Mathf.Clamp01(v);
                position.y += surface.Sample(u, v);
                if (surface.IsSlope)
                {
                    var slope = surface.SlopeAt(u, v);
                    tangent.y += (tangent.x * slope.X + tangent.z * slope.Z) / cellSize;
                }
                return;
            }
            bool xAxis = bridge.Axis == CitySimulation.BridgeAlongX;
            float progress = Mathf.Clamp01(xAxis ? position.x / cellSize - cell.x : position.z / cellSize - cell.y);
            position.y += bridge.HeightAt(progress);
            tangent.y += (xAxis ? tangent.x : tangent.z) * bridge.SlopeAt(progress) / cellSize;
        }

        private void AddBridgeTowers(float deckY, float edge, float bearing, Color32 concrete, Color32 steel)
        {
            float towerTop = deckY + 3.85f;
            float pylonX = edge - 0.05f;
            var cableSilver = new Color32(198, 206, 214, 255);
            var aviationRed = new Color32(255, 58, 52, 0);

            for (int side = -1; side <= 1; side += 2)
            {
                float px = side * pylonX;
                float lowerTop = deckY + 1.1f;
                _props.AddBox(new Vector3(px, (bearing + lowerTop) * 0.5f, 0f),
                    new Vector3(0.24f, lowerTop - bearing, 0.28f), concrete, concrete);
                _props.AddBox(new Vector3(px, (lowerTop + towerTop) * 0.5f, 0f),
                    new Vector3(0.18f, towerTop - lowerTop, 0.22f), steel, steel);
                _props.AddBox(new Vector3(px, towerTop + 0.09f, 0f),
                    new Vector3(0.11f, 0.12f, 0.11f), aviationRed, aviationRed);

                // Stay cables fanning along the bridge deck edge without obstructing traffic lanes.
                for (int c = 1; c <= 3; c++)
                {
                    float reach = c * 0.60f;
                    float anchorY = deckY + 3.55f - c * 0.22f;
                    float deckAnchorY = deckY + 0.30f;
                    AddStayCable(px, anchorY, reach, deckAnchorY, cableSilver);
                    AddStayCable(px, anchorY, -reach, deckAnchorY, cableSilver);
                }
            }

            // High portal crossbeam clear above all trucks/buses.
            _props.AddBox(new Vector3(0f, deckY + 3.15f, 0f),
                new Vector3(pylonX * 2f - 0.12f, 0.22f, 0.20f), steel, concrete);
        }

        private void AddStayCable(float x, float topY, float zAnchor, float botY, Color32 color)
        {
            const float hw = 0.024f;
            _props.AddQuad(
                new Vector3(x - hw, topY, 0f),
                new Vector3(x + hw, topY, 0f),
                new Vector3(x + hw, botY, zAnchor),
                new Vector3(x - hw, botY, zAnchor),
                Vector3.up, color);
        }

        private static bool IsNavigationIndex(int index, int count) =>
            index >= 0 && index < count && Math.Abs(index + 0.5f - count * 0.5f) <= 1.5f;

        private void AddCoast(int x, int z, CellType cellType)
        {
            float landH = WorldTerrain.LandHeight(x, z);
            bool waterE = !WorldTerrain.IsLand(x + 1, z);
            bool waterW = !WorldTerrain.IsLand(x - 1, z);
            bool waterN = !WorldTerrain.IsLand(x, z + 1);
            bool waterS = !WorldTerrain.IsLand(x, z - 1);
            bool waterNE = !WorldTerrain.IsLand(x + 1, z + 1);
            bool waterNW = !WorldTerrain.IsLand(x - 1, z + 1);
            bool waterSE = !WorldTerrain.IsLand(x + 1, z - 1);
            bool waterSW = !WorldTerrain.IsLand(x - 1, z - 1);
            if (!(waterE || waterW || waterN || waterS || waterNE || waterNW || waterSE || waterSW))
                return;

            float edge = _cellSize * 0.5f;
            const float bankTop = 0.009f;
            const float foamY = -1.024f;
            bool lowBeach = landH < 0.14f;
            bool seaE = SeaAt(x + 1, z), seaW = SeaAt(x - 1, z);
            bool seaN = SeaAt(x, z + 1), seaS = SeaAt(x, z - 1);
            Color32 bankColor = lowBeach ? BeachWetSand : BankEarth;

            bool naturalBeach = cellType == CellType.Empty && lowBeach;
            if (waterE) CoastEdge(edge, -edge, edge, edge, Vector3.right, x + 1, z);
            if (waterW) CoastEdge(-edge, edge, -edge, -edge, Vector3.left, x - 1, z);
            if (waterN) CoastEdge(edge, edge, -edge, edge, Vector3.forward, x, z + 1);
            if (waterS) CoastEdge(-edge, -edge, edge, -edge, Vector3.back, x, z - 1);
            if (naturalBeach)
            {
                if (seaE && seaN) CoastCorner(edge, edge, Vector3.right, Vector3.forward, x + 1, z + 1);
                if (seaW && seaN) CoastCorner(-edge, edge, Vector3.left, Vector3.forward, x - 1, z + 1);
                if (seaE && seaS) CoastCorner(edge, -edge, Vector3.right, Vector3.back, x + 1, z - 1);
                if (seaW && seaS) CoastCorner(-edge, -edge, Vector3.left, Vector3.back, x - 1, z - 1);
            }

            if (!_infoView && landH < 0.22f && !WorldTerrain.IsSlope(x, z))
            {
                float sandWidth = cellType == CellType.Empty ? _cellSize * 0.36f : 0.28f;
                float shade = (BuildingMeshFactory.Hash(x, z, 601) & 15u) / 15f;
                Color32 sandCol = Color32.Lerp(BeachWetSand, BeachSand, 0.72f + shade * 0.28f);
                const float sandY = 0.022f;

                if (seaE) Rect(_surface, edge - sandWidth, -edge, edge, edge, sandY, sandCol);
                if (seaW) Rect(_surface, -edge, -edge, -edge + sandWidth, edge, sandY, sandCol);
                if (seaN) Rect(_surface, -edge, edge - sandWidth, edge, edge, sandY, sandCol);
                if (seaS) Rect(_surface, -edge, -edge, edge, -edge + sandWidth, sandY, sandCol);

                if (cellType == CellType.Empty)
                {
                    if (waterNE && SeaAt(x + 1, z + 1) && !waterN && !waterE) Rect(_surface, edge - sandWidth, edge - sandWidth, edge, edge, sandY, sandCol);
                    if (waterNW && SeaAt(x - 1, z + 1) && !waterN && !waterW) Rect(_surface, -edge, edge - sandWidth, -edge + sandWidth, edge, sandY, sandCol);
                    if (waterSE && SeaAt(x + 1, z - 1) && !waterS && !waterE) Rect(_surface, edge - sandWidth, -edge, edge, -edge + sandWidth, sandY, sandCol);
                    if (waterSW && SeaAt(x - 1, z - 1) && !waterS && !waterW) Rect(_surface, -edge, -edge, -edge + sandWidth, -edge + sandWidth, sandY, sandCol);
                }
            }

            bool SeaAt(int bx, int bz) => WorldTerrain.WaterKind(bx, bz) == WaterKind.Sea;

            void CoastEdge(float x0, float z0, float x1, float z1, Vector3 normal, int nx, int nz)
            {
                if (!SeaAt(nx, nz)) return;
                float waterline = -1.14f + WorldTerrain.SurfaceY(nx, nz) - WorldTerrain.SurfaceY(x, z);
                if (landH > 0.35f) return;
                float skirtReach = naturalBeach ? 0.62f : 0.38f;
                Vector3 bankOut = normal * skirtReach;
                Vector3 foamInner = normal * 0.16f;
                Vector3 foamOuter = normal * (skirtReach + 0.04f);
                Vector3 slopeNormal = (normal + Vector3.up * 0.65f).normalized;

                TerrainPatch surface = WorldTerrain.GetSurface(x, z);
                float level = WorldTerrain.SurfaceY(x, z);
                var topA = new Vector3(x0, bankTop + surface.Sample(x0 / _cellSize + 0.5f, z0 / _cellSize + 0.5f) - level, z0);
                var topB = new Vector3(x1, bankTop + surface.Sample(x1 / _cellSize + 0.5f, z1 / _cellSize + 0.5f) - level, z1);
                var botA = new Vector3(x0, waterline, z0) + bankOut;
                var botB = new Vector3(x1, waterline, z1) + bankOut;
                _surface.AddQuad(botA, botB, topB, topA, slopeNormal, bankColor);

                var f0 = new Vector3(x0, foamY, z0) + foamInner;
                var f1 = new Vector3(x1, foamY, z1) + foamInner;
                _surface.AddQuad(f0, f1, new Vector3(x1, foamY, z1) + foamOuter, new Vector3(x0, foamY, z0) + foamOuter,
                    Vector3.up, FoamWhite);
            }

            void CoastCorner(float cx, float cz, Vector3 nA, Vector3 nB, int nx, int nz)
            {
                if (WorldTerrain.IsLand(nx, nz)) return;
                float waterline = -1.14f + WorldTerrain.SurfaceY(nx, nz) - WorldTerrain.SurfaceY(x, z);
                TerrainPatch surface = WorldTerrain.GetSurface(x, z);
                float level = WorldTerrain.SurfaceY(x, z);
                float topY = bankTop + surface.Sample(cx / _cellSize + 0.5f, cz / _cellSize + 0.5f) - level;
                var top = new Vector3(cx, topY, cz);
                var botA = new Vector3(cx, waterline, cz) + nA * 0.62f;
                var botB = new Vector3(cx, waterline, cz) + nB * 0.62f;
                Vector3 diagN = ((nA + nB).normalized + Vector3.up * 0.72f).normalized;
                _surface.AddTriangle(top, botA, botB, diagN, bankColor);
                _surface.AddTriangle(top, botB, botA, diagN, bankColor);
            }
        }

        private void AddFarWaterBank(MeshBuilder mesh, TerrainPatch surface, int x, int z)
        {
            float center = surface.Sample(0.5f, 0.5f);
            if (center == 0f && !surface.IsSlope) return;
            Edge(x - 1, z, 0f, 1f, 0f, 0f, Vector3.left);
            Edge(x + 1, z, 1f, 0f, 1f, 1f, Vector3.right);
            Edge(x, z - 1, 0f, 0f, 1f, 0f, Vector3.back);
            Edge(x, z + 1, 1f, 1f, 0f, 1f, Vector3.forward);

            void Edge(int nx, int nz, float u0, float v0, float u1, float v1, Vector3 normal)
            {
                if (WorldTerrain.WaterKind(nx, nz) != WaterKind.Sea) return;
                float waterTier = WorldTerrain.SurfaceY(nx, nz);
                float a = surface.Sample(u0, v0), b = surface.Sample(u1, v1);
                if (Mathf.Max(a, b) <= waterTier) return;
                float bottom = waterTier + BridgeProfile.WaterSurface - center;
                Vector3 topA = new Vector3((u0 - 0.5f) * _cellSize, a - center + 0.007f, (v0 - 0.5f) * _cellSize);
                Vector3 topB = new Vector3((u1 - 0.5f) * _cellSize, b - center + 0.007f, (v1 - 0.5f) * _cellSize);
                mesh.AddQuad(new Vector3(topA.x, bottom, topA.z), new Vector3(topB.x, bottom, topB.z),
                    topB, topA, normal, BankEarth);
            }
        }

        internal const float SidewalkPavingY = .106f;
        private static readonly Color32 SidewalkStone = new Color32(193, 188, 175, 255);
        private static readonly Color32 SidewalkSeam = new Color32(157, 153, 143, 255);

        private void AddSidewalkPavers(MeshBuilder mesh, TerrainPatch surface, int x, int z, bool detail)
        {
            float center = surface.Sample(.5f, .5f);
            mesh.WetSurface = true;
            for (int row = 0; row < 2; row++)
            for (int column = 0; column < 2; column++)
            {
                float u = row * .5f, v = column * .5f;
                AddTerrainQuad(mesh, surface, center, u, v, u + .5f, v + .5f,
                    SidewalkPavingY - .008f, detail ? SidewalkSeam : SidewalkStone, tintSlope: false);
                if (!detail) continue;
                bool pale = ((row + column + x + z) & 1) == 0;
                Color32 color = pale ? SidewalkStone : new Color32(184, 179, 168, 255);
                AddTerrainQuad(mesh, surface, center, u + .008f, v + .008f, u + .492f, v + .492f,
                    SidewalkPavingY, color, tintSlope: false);
            }
            mesh.WetSurface = false;
        }

        private void AddSlopedGround(MeshBuilder mesh, TerrainPatch surface, Color32 grass)
        {
            float level = surface.Sample(0.5f, 0.5f);
            const int subdivisions = TerrainPatch.GroundSubdivisions;
            const float step = 1f / subdivisions;
            for (int ix = 0; ix < subdivisions; ix++)
            for (int iz = 0; iz < subdivisions; iz++)
                AddTerrainQuad(mesh, surface, level, ix * step, iz * step,
                    (ix + 1) * step, (iz + 1) * step, 0.007f, grass, true);
        }

        private bool ConnectsToSlope(int x, int z)
        {
            RoadConnections links = _city.Roads.GetConnections(x, z);
            return ((links & RoadConnections.West) != 0 && WorldTerrain.IsSlope(x - 1, z)) ||
                ((links & RoadConnections.East) != 0 && WorldTerrain.IsSlope(x + 1, z)) ||
                ((links & RoadConnections.South) != 0 && WorldTerrain.IsSlope(x, z - 1)) ||
                ((links & RoadConnections.North) != 0 && WorldTerrain.IsSlope(x, z + 1));
        }

        internal static float RoadBoundary(int index, RoadType type)
        {
            float lane = RoadHalfWidthRatio(type);
            return index == 0 ? 0f : index == 1 ? 0.5f - lane : index == 2 ? 0.5f : index == 3 ? 0.5f + lane : 1f;
        }

        private void AddTerrainQuad(MeshBuilder mesh, TerrainPatch surface, float level,
            float u0, float v0, float u1, float v1, float lift, Color32 color, bool tintSlope)
        {
            mesh.AddQuadColors(Point(u0, v0), Point(u0, v1), Point(u1, v1), Point(u1, v0),
                Shade(u0, v0), Shade(u0, v1), Shade(u1, v1), Shade(u1, v0), Vector3.up);

            Vector3 Point(float u, float v) => new Vector3((u - 0.5f) * _cellSize,
                surface.Sample(u, v) - level + lift, (v - 0.5f) * _cellSize);
            Color32 Shade(float u, float v)
            {
                if (!tintSlope) return color;
                float dx = surface.DeltaX(v), dz = surface.DeltaZ(u);
                float slope = Mathf.Sqrt(dx * dx + dz * dz) / _cellSize;
                return Color32.Lerp(color, BankEarth, Mathf.Clamp01(slope * 1.8f));
            }
        }

        private float RoadHalfWidth(RoadType type) => _cellSize * RoadHalfWidthRatio(type);
        private static float RoadHalfWidthRatio(RoadType type) => type == RoadType.Avenue ? 0.455f : type == RoadType.Pedestrian ? 0.25f : 0.335f;

        private bool AddWideAvenueTile(MeshBuilder mesh, Vector3 center, int x, int z, bool emitScenery)
        {
            if (WorldTerrain.IsSlope(x, z)) return false;
            RoadConnections seam = _city.Roads.GetAvenueMedian(x, z);
            if (seam == RoadConnections.None) return false;
            int turn = seam == RoadConnections.East ? 0 : seam == RoadConnections.South ? 1 :
                seam == RoadConnections.West ? 2 : 3;
            mesh.SetFrame(center, turn); // The seam is the tile's local +X edge.
            RoadConnections links = _city.Roads.GetConnections(x, z);
            bool forward = (links & Directions[turn]) != 0;
            bool back = (links & Directions[(turn + 2) % 4]) != 0;
            bool outerLink = (links & Directions[(turn + 3) % 4]) != 0;
            float half = _cellSize * 0.5f;
            float lane = RoadHalfWidth(RoadType.Avenue);
            float from = back ? -half : -lane, to = forward ? half : lane;
            bool taperBack = back && SlopedNeighbor(Directions[(turn + 2) % 4]);
            bool taperForward = forward && SlopedNeighbor(Directions[turn]);
            float wideFrom = taperBack ? -lane : from, wideTo = taperForward ? lane : to;
            Color32 sidewalk = _infoView ? GetInfoGroundColor(_city.GetCell(x, z), x, z) : Paving;
            Color32 road = GetRoadColor(x, z);

            Rect(mesh, -lane, wideFrom, half, wideTo, RoadY, road);
            if (taperBack) Taper(wideFrom, from);
            if (taperForward) Taper(wideTo, to);
            if (!back) Rect(mesh, -lane, -half, half, from, CurbY, sidewalk);
            if (!forward) Rect(mesh, -lane, to, half, half, CurbY, sidewalk);
            if (outerLink)
            {
                Rect(mesh, -half, -lane, -lane, lane, RoadY, road);
                Rect(mesh, -half, -half, -lane, -lane, CurbY, sidewalk);
                Rect(mesh, -half, lane, -lane, half, CurbY, sidewalk);
            }
            else
            {
                Rect(mesh, -half, -half, -lane, half, CurbY, sidewalk);
                mesh.AddQuad(new Vector3(-lane, RoadY, -half), new Vector3(-lane, RoadY, half),
                    new Vector3(-lane, CurbY, half), new Vector3(-lane, CurbY, -half), Vector3.right, Curb);
            }

            int medianMarking = _city.Roads.AvenueMarking(x, z, seam);
            if (!_infoView && (medianMarking != 0 || !_city.Roads.IsAvenueCrossing(x, z)))
            {
                // One yellow line per half makes the double line straddle the shared edge.
                float left = half - _cellSize * 0.023f, right = half - _cellSize * 0.012f;
                if (medianMarking == RoadEditRules.Dashed)
                {
                    float length = wideTo - wideFrom;
                    Rect(mesh, left, wideFrom + length * 0.12f, right, wideFrom + length * 0.38f, PaintY, LanePaint);
                    Rect(mesh, left, wideFrom + length * 0.62f, right, wideFrom + length * 0.88f, PaintY, LanePaint);
                }
                else Rect(mesh, left, from, right, to, PaintY, LanePaint); // through the taper, to meet the slope's line
                if (back) Rect(mesh, -_cellSize * 0.006f, -half * 0.88f, _cellSize * 0.006f, -half * 0.28f, PaintY, Paint);
                if (forward) Rect(mesh, -_cellSize * 0.006f, half * 0.28f, _cellSize * 0.006f, half * 0.88f, PaintY, Paint);
            }
            if (!_infoView && _city.HasCrosswalk(x, z))
                for (int i = 0; i < 7; i++)
                {
                    float offset = Mathf.Lerp(-lane, half, (i + 0.5f) / 7f);
                    Rect(mesh, offset - 0.075f, -0.17f, offset + 0.075f, 0.17f, PaintY + 0.002f, Paint);
                }
            if (!_infoView) AddRoadSigns(mesh, center, x, z, half, lane);
            if (emitScenery) AddStreetScenery(center, x, z, (half + lane) * 0.5f, seam);
            return true;

            bool SlopedNeighbor(RoadConnections direction) => direction switch
            {
                RoadConnections.West => WorldTerrain.IsSlope(x - 1, z),
                RoadConnections.East => WorldTerrain.IsSlope(x + 1, z),
                RoadConnections.South => WorldTerrain.IsSlope(x, z - 1),
                _ => WorldTerrain.IsSlope(x, z + 1)
            };

            void Taper(float start, float edge)
            {
                // On grades each Avenue tile uses the ordinary single-tile cross section.
                // Meet that sidewalk at the boundary, with the taper on the flat tile.
                mesh.AddQuad(new Vector3(-lane, RoadY, start), new Vector3(-lane, RoadY, edge),
                    new Vector3(lane, RoadY, edge), new Vector3(half, RoadY, start), Vector3.up, road);
                mesh.AddTriangle(new Vector3(half, CurbY, start), new Vector3(lane, CurbY, edge),
                    new Vector3(half, CurbY, edge), Vector3.up, sidewalk);
                mesh.AddQuad(new Vector3(half, RoadY, start), new Vector3(lane, RoadY, edge),
                    new Vector3(lane, CurbY, edge), new Vector3(half, CurbY, start), Vector3.left, Curb);
            }
        }

        private void AddRoadDetails(MeshBuilder mesh, Vector3 center, int x, int z, CityCell cell, BridgeProfile? bridge = null)
        {
            if (_infoView) return;
            bool upperCrossing = bridge.HasValue && _city.Roads.OverpassCrossing(x, z) != RoadConnections.None;
            int marking = upperCrossing ? RoadEditRules.Dashed : _city.Roads.GetEdit(x, z) & RoadEditRules.MarkingMask;
            bool bridgeMarking = bridge.HasValue && marking != 0;
            if (!bridgeMarking && cell.RoadType != RoadType.OneWay && cell.RoadType != RoadType.Avenue) return;
            if (!bridge.HasValue && cell.RoadType == RoadType.Avenue &&
                _city.Roads.GetAvenueMedian(x, z) != RoadConnections.None) return;
            mesh.SetFrame(center, 0);
            TerrainPatch surfacePatch = bridge.HasValue ? default : WorldTerrain.GetSurface(x, z);
            RoadConnections twin = _city.Roads.GetAvenueMedian(x, z);
            RoadConnections connections = (bridge.HasValue ? _city.Roads.GetConnections(x, z) & bridge.Value.Axis :
                _city.Roads.SurfaceConnections(x, z)) & ~twin;
            bool straight = connections == (RoadConnections.North | RoadConnections.South) ||
                connections == (RoadConnections.East | RoadConnections.West);
            var landing = bridge.HasValue ? null : RampLanding(x, z);
            bool terminal = landing != null && landing.Saved.road == CitySimulation.CellIndex(x, z) &&
                connections is RoadConnections.North or RoadConnections.South or RoadConnections.East or RoadConnections.West;
            for (int d = 0; d < 4; d++)
            {
                RoadConnections direction = (RoadConnections)(1 << d);
                Vector3 forward = direction switch
                {
                    RoadConnections.West => Vector3.left,
                    RoadConnections.East => Vector3.right,
                    RoadConnections.South => Vector3.back,
                    _ => Vector3.forward
                };
                Vector3 across = new Vector3(forward.z, 0f, -forward.x);

                if ((connections & direction) != 0)
                {
                    float start = straight ? 0f : 0.31f;
                    if (bridgeMarking)
                    {
                        if (marking == RoadEditRules.Solid)
                        {
                            Strip(0f, 0.5f, -0.017f, 0.006f, LanePaint);
                            Strip(0f, 0.5f, 0.017f, 0.006f, LanePaint);
                        }
                        else Strip(0.13f, 0.37f, 0f, 0.007f, LanePaint);
                    }
                    if (cell.RoadType == RoadType.Avenue)
                    {
                        if (twin != RoadConnections.None)
                        {
                            // One direction of a sloped pair: lane dashes down the middle, yellow on the median side.
                            Vector3 toTwin = twin switch
                            {
                                RoadConnections.West => Vector3.left,
                                RoadConnections.East => Vector3.right,
                                RoadConnections.South => Vector3.back,
                                _ => Vector3.forward
                            };
                            // Same offset and width as the flat seam line, so the double yellow carries on downhill.
                            float median = Vector3.Dot(across, toTwin) * 0.4825f;
                            if (straight) Strip(0f, 0.5f, median, 0.0055f, LanePaint);
                            Strip(start + 0.1f, 0.4f, 0f, 0.009f, Paint);
                        }
                        else
                        {
                            // Leave the middle of junctions and sharp bends clear for turning traffic.
                            if (straight && marking == 0) Strip(0f, 0.5f, 0f, 0.025f, Curb);
                            Strip(start + 0.035f, 0.46f, 0.195f, 0.009f, Paint);
                            Strip(start + 0.035f, 0.46f, -0.195f, 0.009f, Paint);
                        }
                    }
                    else if (cell.RoadType == RoadType.OneWay)
                    {
                        float edgeStart = terminal ? -RoadHalfWidthRatio(cell.RoadType) : start;
                        Strip(edgeStart, 0.5f, 0.26f, 0.009f, Paint, cutAtRamp: !terminal);
                        Strip(edgeStart, 0.5f, -0.26f, 0.009f, Paint, cutAtRamp: !terminal);
                    }
                }
                if (cell.RoadType == RoadType.OneWay && cell.OneWayExit == direction)
                {
                    Strip(-0.16f, 0.06f, 0f, 0.016f, Paint);
                    mesh.AddTriangle(Point(0.18f, 0f), Point(0.035f, -0.065f), Point(0.035f, 0.065f), Vector3.up, Paint);
                }

                Vector3 Point(float along, float acrossLane)
                {
                    Vector3 local = forward * along + across * acrossLane;
                    float surface = bridge.HasValue
                        ? bridge.Value.HeightAt((bridge.Value.Axis == CitySimulation.BridgeAlongX ? local.x : local.z) + 0.5f)
                        : surfacePatch.Sample(local.x + 0.5f, local.z + 0.5f) - center.y;
                    return local * _cellSize + Vector3.up * (surface + PaintY + 0.012f);
                }

                void Strip(float from, float to, float side, float halfWidth, Color32 color, bool cutAtRamp = false)
                {
                    if (cutAtRamp && landing != null)
                    {
                        Span<RoadPoint> polygon = stackalloc RoadPoint[]
                        {
                            World(from, side - halfWidth), World(to, side - halfWidth),
                            World(to, side + halfWidth), World(from, side + halfWidth)
                        };
                        var curbNormal = new RoadPoint(across.x, across.z) * Mathf.Sign(side);
                        AddSurfaceOutsideRamp(mesh, landing, x, z, center, PaintY + .012f, color, polygon, curbNormal);
                        return;
                    }
                    int slices = bridge.HasValue && bridge.Value.IsOverpass
                        ? Mathf.Max(2, Mathf.CeilToInt((to - from) * BridgeProfile.OverpassSlices)) : 2;
                    for (int i = 0; i < slices; i++)
                        Patch(Mathf.Lerp(from, to, i / (float)slices), Mathf.Lerp(from, to, (i + 1f) / slices));
                    void Patch(float a, float b) => mesh.AddQuad(Point(a, side - halfWidth), Point(b, side - halfWidth),
                        Point(b, side + halfWidth), Point(a, side + halfWidth), Vector3.up, color);
                    RoadPoint World(float along, float cross) => new RoadPoint(
                        x + .5f + forward.x * along + across.x * cross, z + .5f + forward.z * along + across.z * cross);
                }
            }
        }

        private void AddBoulevardTrees(Vector3 center, int x, int z, BridgeProfile? bridge = null)
        {
            RoadConnections links = _city.Roads.GetConnections(x, z);
            bool alongX = (links & CitySimulation.BridgeAlongX) != 0;
            bool alongZ = (links & CitySimulation.BridgeAlongZ) != 0;
            if (alongX == alongZ) return; // Keep corners and junctions clear.
            _props.SetFrame(center, 0);
            uint seed = BuildingMeshFactory.Hash(x, z, 419);
            for (int side = -1; side <= 1; side += 2)
            {
                float u = alongX ? 0f : side * 0.39f;
                float v = alongX ? side * 0.39f : 0f;
                TreeMeshFactory.AddStreetTree(_props, new Vector3(u * _cellSize,
                    (bridge?.Middle ?? (WorldTerrain.GetSurface(x, z).Sample(u + 0.5f, v + 0.5f) - center.y)) + CurbY, v * _cellSize), 0.48f, seed + (uint)(side + 1));
            }
        }

        private void AddOverviewStreet(Vector3 center, int x, int z)
        {
            RoadConnections links = _city.Roads.SurfaceConnections(x, z);
            float half = _cellSize * 0.5f;
            float lane = RoadHalfWidth(_city.GetCell(x, z).RoadType);
            Color32 sidewalk = _infoView ? GetInfoGroundColor(_city.GetCell(x, z), x, z) : Paving;
            Color32 roadColor = GetRoadColor(x, z);
            Rect(_surface, -half, -half, half, half, RoadY - 0.012f, sidewalk);
            Rect(_surface, -lane, -lane, lane, lane, RoadY, roadColor);
            for (int turn = 0; turn < Directions.Length; turn++)
            {
                if ((links & Directions[turn]) == 0) continue;
                _surface.SetFrame(center, turn);
                Rect(_surface, -lane, lane, lane, half, RoadY, roadColor);
            }
        }

        private void AddStreet(MeshBuilder mesh, Vector3 center, TerrainPatch surface, int x, int z, bool emitScenery)
        {
            CityCell cell = _city.GetCell(x, z);
            RoadConnections links = _city.Roads.SurfaceConnections(x, z);
            var landing = RampLanding(x, z);
            var diamond = _city.DiamondAt(x, z);
            if (diamond != null)
            {
                if (!diamond.TryBankOutward(x, z, out var outward)) diamond = null;
                else if (AddTerminalDiamondBank(mesh, center, surface, x, z, links, outward)) return;
            }
            var rampCuts = RampCuts(landing, diamond, x, z);
            float half = _cellSize * 0.5f;
            float lane = RoadHalfWidth(cell.RoadType);
            float shoulder = (half + lane) * 0.5f;
            bool graded = surface.IsSlope;
            float marking = PaintY + (graded ? 0.012f : 0f);
            int roadMarking = _city.Roads.GetEdit(x, z) & RoadEditRules.MarkingMask;
            bool zebra = !_infoView && _city.HasCrosswalk(x, z);
            int turn = 0;
            int degree = 0;
            // A sloped Avenue's twin side is the median: paved across, no curbs, corners or crosswalks.
            RoadConnections twin = cell.RoadType == RoadType.Avenue ? _city.AvenueTwin(x, z) : RoadConnections.None;
            foreach (RoadConnections direction in Directions)
                if ((links & direction) != 0 && direction != twin) degree++;

            bool pedestrian = cell.RoadType == RoadType.Pedestrian;
            Color32 sidewalk = _infoView ? GetInfoGroundColor(cell, x, z) : pedestrian ? PedestrianPaving : Paving;
            Color32 roadColor = GetRoadColor(x, z);
            if (pedestrian && _city.Roads.GetAvenueMedian(x, z) != RoadConnections.None)
            {
                AddPedestrianHalf();
                return;
            }

            RoadConnections bay = _city.BusBaySide(x, z);
            mesh.SetFrame(center, 0);
            if (bay == RoadConnections.None)
                SurfaceRect(-lane, -lane, lane, lane, RoadY, roadColor);
            else AddBusBay();
            turn = 0;
            for (; turn < Directions.Length; turn++)
            {
                mesh.SetFrame(center, turn);
                bool connected = (links & Directions[turn]) != 0;
                bool rightConnected = (links & Directions[(turn + 1) % 4]) != 0;
                bool medianCorner = (Directions[turn] == twin && rightConnected) ||
                    (Directions[(turn + 1) % 4] == twin && connected);
                if (bay == RoadConnections.None)
                {
                    if (medianCorner) SurfaceRect(lane, lane, half, half, RoadY, roadColor);
                    else SurfaceRect(lane, lane, half, half, CurbY, sidewalk);
                }

                if (connected)
                {
                    if (bay == RoadConnections.None)
                    {
                        SurfaceRect(-lane, lane, lane, half, RoadY, roadColor);
                        if (Directions[turn] != twin && Directions[(turn + 1) % 4] != twin)
                            CurbFace(lane, lane, lane, half, Vector3.left);
                        if (Directions[turn] != twin && Directions[(turn + 3) % 4] != twin)
                            CurbFace(-lane, half, -lane, lane, Vector3.right);
                    }

                    if (degree >= 3 && Directions[turn] != twin)
                        Crosswalk();
                    else if (roadMarking == 0 && (cell.RoadType is RoadType.Street or RoadType.Boulevard))
                        SurfaceRect(-0.044f, shoulder - 0.17f, 0.044f, shoulder + 0.17f, marking, LanePaint);
                    if (!_infoView && twin == RoadConnections.None && roadMarking == RoadEditRules.Solid)
                    {
                        float start = degree >= 3 || zebra ? lane : 0f;
                        SurfaceRect(-0.088f, start, -0.050f, half, marking, LanePaint);
                        SurfaceRect(0.050f, start, 0.088f, half, marking, LanePaint);
                    }
                    else if (!_infoView && twin == RoadConnections.None && roadMarking == RoadEditRules.Dashed)
                        SurfaceRect(-0.024f, half * 0.36f, 0.024f, half * 0.83f, marking, LanePaint);
                }
                else if (bay == RoadConnections.None)
                {
                    SurfaceRect(-lane, lane, lane, half, CurbY, sidewalk);
                    CurbFace(-lane, lane, lane, lane, Vector3.back);
                }

                // At the inner corner of a bend the two curb faces meet without covering the road.
                if (degree == 2 && connected && rightConnected)
                    SurfaceRect(lane + 0.12f, lane + 0.12f, half - 0.12f, half - 0.12f,
                        CurbY + 0.003f, Curb);
            }

            int medianMarking = twin == RoadConnections.None ? 0 : _city.Roads.AvenueMarking(x, z, twin);
            if (!_infoView && twin != RoadConnections.None && (medianMarking != 0 || !_city.Roads.IsAvenueCrossing(x, z)))
            {
                turn = Array.IndexOf(Directions, twin);
                mesh.SetFrame(center, turn);
                // At the median frame local Z points toward the other half.
                float from = half - _cellSize * 0.023f, to = half - _cellSize * 0.012f;
                if (medianMarking == RoadEditRules.Dashed)
                {
                    SurfaceRect(-half * 0.76f, from, -half * 0.24f, to, marking, LanePaint);
                    SurfaceRect(half * 0.24f, from, half * 0.76f, to, marking, LanePaint);
                }
                else SurfaceRect(-half, from, half, to, marking, LanePaint);
                SurfaceRect(-half * 0.88f, -0.024f, -half * 0.28f, 0.024f, marking, Paint);
                SurfaceRect(half * 0.28f, -0.024f, half * 0.88f, 0.024f, marking, Paint);
            }

            if (zebra)
            {
                turn = (links & ~twin & RoadConnections.North) != 0 ? 0 : 1;
                mesh.SetFrame(center, turn);
                int count = twin == RoadConnections.None ? 5 : 7;
                float left = Directions[(turn + 3) % 4] == twin ? -half : -lane;
                float right = Directions[(turn + 1) % 4] == twin ? half : lane;
                for (int i = 0; i < count; i++)
                {
                    float offset = Mathf.Lerp(left, right, (i + 0.5f) / count);
                    SurfaceRect(offset - 0.075f, -0.17f, offset + 0.075f, 0.17f, marking + 0.002f, Paint);
                }
            }
            if (!_infoView) AddRoadSigns(mesh, center, x, z, half, lane);
            if (emitScenery && bay == RoadConnections.None) AddStreetScenery(center, x, z, shoulder);

            void AddBusBay()
            {
                turn = Array.IndexOf(Directions, bay);
                mesh.SetFrame(center, turn); // Local +Z points toward the stop.
                SurfaceRect(-half, -lane, half, lane, RoadY, roadColor);
                SurfaceRect(-half, -half, half, -lane, CurbY, sidewalk);
                CurbFace(-half, -lane, half, -lane, Vector3.forward);

                float narrow = (0.5f - VehicleLaneRules.BusBayTaperStart) * _cellSize;
                float full = (0.5f - VehicleLaneRules.BusBayFullStart) * _cellSize;
                float curb = VehicleLaneRules.BusBayCurb * _cellSize;
                Span<float> along = stackalloc float[] { -half, -narrow, -full, full, narrow, half };
                Span<float> edge = stackalloc float[] { lane, lane, curb, curb, lane, lane };
                for (int i = 1; i < along.Length; i++)
                {
                    float left = along[i - 1], right = along[i], a = edge[i - 1], b = edge[i];
                    if (a == lane && b != lane)
                        mesh.AddTriangle(Point(left, lane, RoadY), Point(right, b, RoadY),
                            Point(right, lane, RoadY), Vector3.up, roadColor);
                    else if (a != lane && b == lane)
                        mesh.AddTriangle(Point(left, lane, RoadY), Point(left, a, RoadY),
                            Point(right, lane, RoadY), Vector3.up, roadColor);
                    else if (a != lane)
                        SurfaceRect(left, lane, right, curb, RoadY, roadColor);
                    mesh.AddQuad(Point(left, a, CurbY), Point(left, half, CurbY),
                        Point(right, half, CurbY), Point(right, b, CurbY), Vector3.up, sidewalk);
                    CurbFace(left, a, right, b, Vector3.back);
                }

                if (_infoView) return;
                const float line = 0.034f;
                float front = curb - 0.025f, back = (VehicleLaneRules.BusBayParkingOffset - 0.107f) * _cellSize;
                SurfaceRect(-full, back, full, back + line, marking, Paint);
                SurfaceRect(-full, front - line, full, front, marking, Paint);
                SurfaceRect(-full, back + line, -full + line, front - line, marking, Paint);
                SurfaceRect(full - line, back + line, full, front - line, marking, Paint);
            }

            void AddPedestrianHalf()
            {
                RoadConnections seam = _city.Roads.GetAvenueMedian(x, z);
                turn = Array.IndexOf(Directions, seam);
                mesh.SetFrame(center, turn);
                bool sideStreet = (links & RoadGraph.Opposite(seam)) != 0;
                SurfaceRect(-half, 0f, half, half, RoadY, roadColor);
                if (sideStreet)
                {
                    float mouth = RoadHalfWidth(RoadType.Street);
                    SurfaceRect(-mouth, -half, mouth, 0f, RoadY, roadColor);
                    Sidewalk(-half, -mouth);
                    Sidewalk(mouth, half);
                }
                else
                {
                    Sidewalk(-half, half);
                    if (emitScenery)
                    {
                        float offset = _cellSize * 0.39f;
                        Vector3 position = Point(0f, -offset, CurbY);
                        var (dx, dz) = RoadGraph.Offset(seam);
                        var propCenter = new Vector3(center.x - dx * offset, center.y + position.y, center.z - dz * offset);
                        _props.SetFrame(propCenter, turn);
                        _glow.SetFrame(propCenter, turn);
                        uint seed = BuildingMeshFactory.Hash(x, z, 419);
                        switch ((x + z) % 3)
                        {
                            case 0: TreeMeshFactory.AddStreetTree(_props, Vector3.zero, 0.48f, seed); break;
                            case 1: BuildingMeshFactory.AddParkBench(_props, 0f, 0f, Curb); break;
                            default: AddStreetlight(0f); break;
                        }
                    }
                }

                if (!_infoView)
                {
                    if (_city.Roads.AvenueMarking(x, z, seam) == RoadEditRules.Solid)
                        SurfaceRect(-half, half - 0.055f, half, half - 0.018f, marking, LanePaint);
                    else
                    {
                        SurfaceRect(-half * 0.76f, half - 0.032f, -half * 0.24f, half, marking, LanePaint);
                        SurfaceRect(half * 0.24f, half - 0.032f, half * 0.76f, half, marking, LanePaint);
                    }
                    var (twinX, twinZ) = RoadGraph.Offset(seam);
                    if (zebra || _city.HasCrosswalk(x + twinX, z + twinZ))
                        for (int stripe = 0; stripe < 5; stripe++)
                        {
                            float zStripe = (stripe + 0.5f) * half / 5f;
                            SurfaceRect(-0.17f, zStripe - 0.07f, 0.17f, zStripe + 0.07f, marking + 0.002f, Paint);
                        }
                    AddRoadSigns(mesh, center, x, z, half, lane);
                }

                void Sidewalk(float from, float to)
                {
                    SurfaceRect(from, -half, to, 0f, CurbY, sidewalk);
                    if (emitScenery && !_infoView)
                    {
                        var joint = new Color32(163, 121, 98, 255);
                        for (int row = 1; row <= 2; row++)
                            SurfaceRect(from, -half * row / 3f - 0.012f, to, -half * row / 3f + 0.012f,
                                CurbY + 0.002f, joint);
                        for (int column = -2; column <= 2; column++)
                        {
                            float line = half * column / 3f;
                            SurfaceRect(Mathf.Max(from, line - 0.012f), -half, Mathf.Min(to, line + 0.012f), 0f,
                                CurbY + 0.003f, joint);
                        }
                    }
                    CurbFace(from, 0f, to, 0f, Vector3.forward);
                }
            }

            void SurfaceRect(float x0, float z0, float x1, float z1, float lift, Color32 color)
            {
                if (x0 >= x1 || z0 >= z1) return;
                if (rampCuts.Count > 0 && lift >= CurbY)
                {
                    Span<RoadPoint> rectangle = stackalloc RoadPoint[]
                    {
                        WorldPoint(x0, z0), WorldPoint(x0, z1), WorldPoint(x1, z1), WorldPoint(x1, z0)
                    };
                    mesh.SetFrame(center, 0);
                    AddSurfaceOutsideRamp(mesh, landing, x, z, center, lift, color, rectangle, diamond: diamond);
                    mesh.SetFrame(center, turn);
                    return;
                }
                // Keep the slope's existing 4×4 surface grid and its shared edge samples.
                float splitX = graded && x0 < 0f && x1 > 0f ? 0f : x1;
                float splitZ = graded && z0 < 0f && z1 > 0f ? 0f : z1;
                Quad(x0, z0, splitX, splitZ);
                if (splitX < x1) Quad(splitX, z0, x1, splitZ);
                if (splitZ < z1) Quad(x0, splitZ, splitX, z1);
                if (splitX < x1 && splitZ < z1) Quad(splitX, splitZ, x1, z1);

                void Quad(float a, float b, float c, float d)
                {
                    // Keep the terrain picker's world-space SW–NE diagonal after rotating an arm.
                    if (graded && (turn & 1) != 0)
                        mesh.AddQuad(Point(a, d, lift), Point(c, d, lift), Point(c, b, lift), Point(a, b, lift), Vector3.up, color);
                    else
                        mesh.AddQuad(Point(a, b, lift), Point(a, d, lift), Point(c, d, lift), Point(c, b, lift), Vector3.up, color);
                }
            }

            void CurbFace(float x0, float z0, float x1, float z1, Vector3 outward)
            {
                if (rampCuts.Count == 0)
                {
                    Emit(0f, 1f);
                    return;
                }
                RoadPoint a = WorldPoint(x0, z0), b = WorldPoint(x1, z1);
                Clip(0f, 1f, 0);

                void Clip(float from, float to, int step)
                {
                    Span<RoadPoint> quad = stackalloc RoadPoint[4];
                    for (; step < rampCuts.Count; step++)
                    {
                        rampCuts.Quad(step, quad);
                        float first = from, last = to;
                        if (!RoadRibbonClip.ClipSegment(quad, a, b, ref first, ref last)) continue;
                        if (first - from > 1e-5f) Clip(from, first, step + 1);
                        if (to - last > 1e-5f) Clip(last, to, step + 1);
                        return;
                    }
                    Emit(from, to);
                }

                void Emit(float from, float to)
                {
                    float a = Mathf.Lerp(x0, x1, from), b = Mathf.Lerp(z0, z1, from);
                    float c = Mathf.Lerp(x0, x1, to), d = Mathf.Lerp(z0, z1, to);
                    mesh.AddQuad(Point(a, b, RoadY), Point(c, d, RoadY),
                        Point(c, d, CurbY), Point(a, b, CurbY), outward, Curb);
                }
            }

            RoadPoint WorldPoint(float localX, float localZ)
            {
                var (u, v) = turn switch
                {
                    1 => (localZ, -localX),
                    2 => (-localX, -localZ),
                    3 => (-localZ, localX),
                    _ => (localX, localZ)
                };
                return new RoadPoint(x + .5f + u / _cellSize, z + .5f + v / _cellSize);
            }

            Vector3 Point(float localX, float localZ, float lift)
            {
                if (!graded) return new Vector3(localX, lift, localZ);
                var (sampleX, sampleZ) = turn switch
                {
                    1 => (localZ, -localX),
                    2 => (-localX, -localZ),
                    3 => (-localZ, localX),
                    _ => (localX, localZ)
                };
                float height = surface.Sample(0.5f + sampleX / _cellSize, 0.5f + sampleZ / _cellSize);
                return new Vector3(localX, height - center.y + lift, localZ);
            }

            void Crosswalk()
            {
                float near = Mathf.Lerp(lane, half, 0.32f);
                float far = Mathf.Lerp(lane, half, 0.77f);
                float stripe = lane * 0.17f;
                for (int i = -2; i <= 2; i++)
                {
                    float offset = i * lane * 0.34f;
                    SurfaceRect(offset - stripe * 0.5f, near, offset + stripe * 0.5f, far, marking, Paint);
                }
            }
        }

        private void AddRoadSigns(MeshBuilder mesh, Vector3 center, int x, int z, float half, float lane)
        {
            int flags = _city.Roads.GetEdit(x, z);
            if ((flags & RoadEditRules.TurnMask) == 0 || !_city.Roads.IsJunction(x, z)) return;
            for (int turn = 0; turn < Directions.Length; turn++)
            {
                if ((_city.Roads.GetConnections(x, z) & Directions[turn]) == 0) continue;
                int heading = Directions[turn] switch
                {
                    RoadConnections.West => 1, RoadConnections.East => 0, RoadConnections.South => 3, _ => 2
                };
                bool left = (flags & RoadEditRules.LeftBan(heading)) != 0;
                bool uturn = (flags & RoadEditRules.UTurnBan(heading)) != 0;
                if (!left && !uturn) continue;
                mesh.SetFrame(center, turn);
                float side = -(lane + half) * 0.5f, front = half * 0.68f;
                var frame = Quaternion.Euler(0f, turn * 90f, 0f);
                var offset = frame * new Vector3(side, 0f, front);
                float ground = WorldTerrain.SurfaceY((x + 0.5f) * _cellSize + offset.x,
                    (z + 0.5f) * _cellSize + offset.z, _cellSize) - center.y + CurbY;
                mesh.AddBox(new Vector3(side, ground + 0.26f, front), new Vector3(0.04f, 0.52f, 0.04f), Curb, Curb);
                if (left) Plate(ground + (uturn ? 0.70f : 0.55f), false);
                if (uturn) Plate(ground + 0.49f, true);

                void Plate(float height, bool reverse)
                {
                    const float width = 0.23f;
                    var red = new Color32(190, 44, 46, 255);
                    mesh.AddBox(new Vector3(side, height, front), new Vector3(width, 0.20f, 0.027f), red, red);
                    mesh.AddBox(new Vector3(side, height, front + 0.016f), new Vector3(0.17f, 0.14f, 0.005f), Paint, Paint);
                    mesh.AddBox(new Vector3(side + 0.025f, height, front + 0.022f),
                        new Vector3(0.026f, 0.10f, 0.006f), Curb, Curb);
                    mesh.AddBox(new Vector3(side, height + 0.032f, front + 0.022f),
                        new Vector3(0.10f, 0.022f, 0.006f), Curb, Curb);
                    if (reverse)
                        mesh.AddBox(new Vector3(side - 0.04f, height + 0.007f, front + 0.022f),
                            new Vector3(0.022f, 0.065f, 0.006f), Curb, Curb);
                }
            }
        }

        private void AddStreetScenery(Vector3 center, int x, int z, float shoulder, RoadConnections seam = RoadConnections.None)
        {
            RoadConnections links = _city.Roads.GetConnections(x, z);
            int degree = 0;
            foreach (RoadConnections direction in Directions)
                if ((links & direction) != 0) degree++;
            uint seed = BuildingMeshFactory.Hash(x, z, 412);
            int turn = (int)((seed >> 8) & 3u);
            bool east = turn == 0 || turn == 1, north = turn == 0 || turn == 3;
            if (seam == (east ? RoadConnections.East : RoadConnections.West) ||
                seam == (north ? RoadConnections.North : RoadConnections.South))
                turn = (turn + 2) % 4;
            float u = shoulder / _cellSize, v = u;
            if (turn == 2 || turn == 3) u = -u;
            if (turn == 1 || turn == 2) v = -v;
            center.y = WorldTerrain.GetSurface(x, z).Sample(u + 0.5f, v + 0.5f);
            if (degree >= 1 && seed % 2u == 0) // About every other road tile gets a lamp.
            {
                _props.SetFrame(center, turn);
                _glow.SetFrame(center, turn);
                AddStreetlight(shoulder);
                AddLampReflection(center, x, z, links, turn);
            }
            else if (degree >= 2 && seed % 7u == 3u)
            {
                _props.SetFrame(center, turn);
                var planterBase = new Vector3(shoulder, CurbY, shoulder);
                TreeMeshFactory.AddStreetTree(_props, planterBase, 0.50f, seed);
            }
        }

        private void AddLampReflection(Vector3 center, int x, int z, RoadConnections links, int turn)
        {
            // Existing additive lamp mesh, confined to the asphalt at the centre of each tile.
            TerrainPatch surface = WorldTerrain.GetSurface(x, z);
            _glow.SetFrame(new Vector3(center.x, surface.Sample(.5f, .5f), center.z), 0);
            float tangentSign = turn is 0 or 3 ? 1f : -1f;
            float crossSign = turn is 0 or 1 ? 1f : -1f;
            bool alongZ = (links & (RoadConnections.North | RoadConnections.South)) != 0;
            Vector2 along = alongZ ? Vector2.up : Vector2.right;
            Vector2 across = new Vector2(along.y, along.x);
            Vector2 middle = across * (.62f * (alongZ ? crossSign : tangentSign));
            float length = RoadHalfWidth(_city.GetCell(x, z).RoadType) * .96f;
            Vector3 middlePoint = Point(middle);
            var core = new Color32(255, 211, 148, 168);
            var rim = new Color32(255, 211, 148, 0);
            var a = Point(middle - along * length);
            var b = Point(middle + across * .22f);
            var c = Point(middle + along * length);
            var d = Point(middle - across * .22f);
            _glow.WetSurface = true;
            _glow.AddTriangleColors(middlePoint, a, b, core, rim, rim, Vector3.up);
            _glow.AddTriangleColors(middlePoint, b, c, core, rim, rim, Vector3.up);
            _glow.AddTriangleColors(middlePoint, c, d, core, rim, rim, Vector3.up);
            _glow.AddTriangleColors(middlePoint, d, a, core, rim, rim, Vector3.up);
            _glow.WetSurface = false;

            Vector3 Point(Vector2 p) => new Vector3(p.x,
                surface.Sample(.5f + p.x / _cellSize, .5f + p.y / _cellSize) - surface.Sample(.5f, .5f) + RoadY + .006f, p.y);
        }

        private void AddStreetlight(float offset)
        {
            var metal = new Color32(52, 72, 79, 255);
            var lampWarm = new Color32(255, 240, 198, 0);
            _props.AddBox(new Vector3(offset, 0.17f, offset), new Vector3(0.19f, 0.14f, 0.19f), Curb, Paving);
            _props.AddBox(new Vector3(offset, 1.10f, offset), new Vector3(0.08f, 1.84f, 0.08f), metal, metal);
            _props.AddBox(new Vector3(offset - 0.18f, 2.04f, offset), new Vector3(0.43f, 0.09f, 0.08f), metal, metal);
            _props.AddBox(new Vector3(offset - 0.39f, 2.02f, offset), new Vector3(0.24f, 0.10f, 0.16f), lampWarm, metal);
            AddLightPool(new Vector3(offset - 0.39f, CurbY + 0.02f, offset), _cellSize * 0.8f); // Above the sidewalk so nothing hides it.
        }

        // A soft disc on the ground: bright warm centre (alpha 255) fading to the rim (alpha 0).
        private void AddLightPool(Vector3 center, float radius)
        {
            const int Segments = 10;
            var core = new Color32(255, 196, 120, 255);
            var rim = new Color32(255, 196, 120, 0);
            for (int i = 0; i < Segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / Segments, a1 = (i + 1) * Mathf.PI * 2f / Segments;
                var p0 = center + new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                var p1 = center + new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
                _glow.AddQuadColors(center, p1, p0, center, core, rim, rim, core, Vector3.up);
            }
        }

        private void AddLot(CityCell cell, int x, int z, bool full, bool emitScenery, TerrainPatch surface)
        {
            CellType type = cell.Type;
            float half = _cellSize * 0.5f;
            Color32 ground = _infoView
                ? GetInfoGroundColor(cell, x, z)
                : GetNaturalGroundColor(x, z);
            if (surface.IsSlope) AddSlopedGround(_surface, surface, ground);
            else Rect(_surface, -half, -half, half, half, 0.007f, ground);

            if (type == CellType.FarmField) return; // Crop mesh follows the natural ground.
            if (type != CellType.Empty)
            {
                int anchor = _city.BuildingAnchorIndex(x, z);
                if (_city.GetCell(anchor / CitySimulation.GridSize, anchor % CitySimulation.GridSize).Roadside.Exists)
                    return;
                // The building chunk supplies the turf or paving for a custom park.
                if (HasCustomParkSurface(cell, x, z)) return;
                Color32 plot = _infoView ? GetInfoLotColor(cell, x, z) : GetStandardPlotColor(type);
                AddLotFoundation(_surface, surface, plot, ground);
                return;
            }

            if (!full || _city.DiamondAt(x, z) != null || _city.PresetRampAt(x, z) != null) return;
            uint seed = BuildingMeshFactory.Hash(x, z, 921);
            if (!surface.IsSlope && _city.Roads.HasRoadAccess(x, z) && CountAdjacentBuildings(x, z) >= 2)
            {
                AddPocketPark(half, seed, emitScenery);
                return;
            }
            if (!emitScenery) return;

            float grove = WorldTerrain.Vegetation(x, z);
            float threshold = _city.Roads.HasRoadAccess(x, z) ? 0.53f : 0.39f;
            if (grove > threshold && seed % 5u < 3u)
            {
                float dx = ((seed >> 8 & 255u) / 255f - 0.5f) * half * 0.85f;
                float dz = ((seed >> 16 & 255u) / 255f - 0.5f) * half * 0.85f;
                float size = 0.78f + (seed >> 24 & 255u) / 255f * 0.44f;
                TreeMeshFactory.AddWildTree(_props, new Vector3(dx, Height(dx, dz) + 0.008f, dz), size, seed, grove);
                if (grove > 0.62f && seed % 3u == 0)
                {
                    float sdx = dx * -0.55f;
                    float sdz = dz * -0.55f + (dz > 0 ? -0.67f : 0.67f);
                    TreeMeshFactory.AddWildTree(_props, new Vector3(sdx, Height(sdx, sdz) + 0.008f, sdz), size * 0.64f, seed ^ 0x9E3779B9u, grove + 0.12f);
                }
            }
            else if (seed % 19u == 0)
            {
                var rock = new Color32(138, 149, 132, 255);
                _props.AddCylinder(new Vector3(0.37f, Height(0.37f, -0.44f) + 0.01f, -0.44f), 0.34f, 0.22f, 0.22f, 5, rock, true, Paving);
            }

            float Height(float localX, float localZ) =>
                surface.Sample(localX / _cellSize + 0.5f, localZ / _cellSize + 0.5f) - surface.Sample(0.5f, 0.5f);
        }

        private bool HasCustomParkSurface(CityCell cell, int x, int z) =>
            (cell.IsBuildingPart || ParkCatalog.IsPark(cell.Model)) && _city.CustomParkAt(x, z) != null;

        private void AddLotFoundation(MeshBuilder mesh, TerrainPatch surface, Color32 top, Color32 ground)
        {
            if (!surface.IsSlope)
            {
                float width = _cellSize * 0.95f;
                mesh.AddBox(new Vector3(0f, BuildingBase * 0.5f, 0f),
                    new Vector3(width, BuildingBase, width), Curb, top);
                return;
            }

            float half = _cellSize * 0.5f;
            float pad = half * SlopeFoundationWidth;
            float centerY = surface.Sample(0.5f, 0.5f);
            float capY = surface.MaxY - centerY;
            Color32 toe = Color32.Lerp(ground, BankEarth, 0.45f);
            mesh.AddFlatQuad(-pad, -pad, pad, pad, capY, top);
            Side(-1, -1, -1, 1, Vector3.left);
            Side(-1, 1, 1, 1, Vector3.forward);
            Side(1, 1, 1, -1, Vector3.right);
            Side(1, -1, -1, -1, Vector3.back);

            void Side(int ax, int az, int bx, int bz, Vector3 outward)
            {
                mesh.AddQuadColors(Foot(ax, az), Foot(bx, bz),
                    new Vector3(bx * pad, capY, bz * pad), new Vector3(ax * pad, capY, az * pad),
                    toe, toe, Curb, Curb, outward);
            }

            Vector3 Foot(int x, int z)
            {
                // Flare to the cell edge and meet the same ground triangles as the neighboring tile.
                // At the high side the ground can already cover the skirt.
                float y = surface.Sample((x + 1) * 0.5f, (z + 1) * 0.5f) - centerY + 0.007f;
                return new Vector3(x * half, Mathf.Min(capY, y), z * half);
            }
        }

        private int CountAdjacentBuildings(int x, int z)
        {
            int count = 0;
            for (int d = 0; d < 4; d++)
            {
                int nx = x + (d == 0 ? -1 : d == 1 ? 1 : 0);
                int nz = z + (d == 2 ? -1 : d == 3 ? 1 : 0);
                if (nx >= 0 && nz >= 0 && nx < CitySimulation.GridSize && nz < CitySimulation.GridSize &&
                    _city.GetCell(nx, nz).Height > 0f)
                    count++;
            }
            return count;
        }

        private void AddPocketPark(float half, uint seed, bool emitScenery)
        {
            var wood = new Color32(146, 102, 62, 255);
            var fountainWater = new Color32(94, 184, 212, 255);
            var spray = new Color32(236, 248, 254, 255);
            var lamp = new Color32(255, 240, 198, 0);

            // Cross stone walkways
            Rect(_surface, -0.30f, -half * 0.92f, 0.30f, half * 0.92f, 0.026f, Paving);
            Rect(_surface, -half * 0.92f, -0.30f, half * 0.92f, 0.30f, 0.026f, Paving);
            _surface.AddCylinder(new Vector3(0f, 0.026f, 0f), 0.72f, 0.72f, 0.04f, 8, Paving, true, Curb);
            if (!emitScenery) return;

            // Fountain plaza vs planter court
            if ((seed & 1u) == 0u)
            {
                _props.AddCylinder(new Vector3(0f, 0.06f, 0f), 0.56f, 0.56f, 0.16f, 8, Concrete(), true, fountainWater);
                _props.AddCylinder(new Vector3(0f, 0.20f, 0f), 0.12f, 0.06f, 0.28f, 6, spray, true, spray);
            }
            else
            {
                _props.AddBox(new Vector3(0f, 0.14f, 0f), new Vector3(0.84f, 0.16f, 0.84f), Curb, GrassLight);
                TreeMeshFactory.AddStreetTree(_props, new Vector3(0f, 0.22f, 0f), 0.62f, seed);
            }

            // Wooden benches & park lantern
            _props.AddBox(new Vector3(-0.78f, 0.11f, 0.44f), new Vector3(0.42f, 0.12f, 0.16f), wood, wood);
            _props.AddBox(new Vector3(0.78f, 0.11f, -0.44f), new Vector3(0.42f, 0.12f, 0.16f), wood, wood);
            _props.AddBox(new Vector3(-0.78f, 0.52f, -0.78f), new Vector3(0.06f, 0.96f, 0.06f), Curb, Curb);
            _props.AddBox(new Vector3(-0.78f, 1.04f, -0.78f), new Vector3(0.14f, 0.14f, 0.14f), lamp, lamp);

            // Corner park trees
            TreeMeshFactory.AddWildTree(_props, new Vector3(1.18f, 0.02f, 1.18f), 0.58f, seed ^ 0x517u, 0.4f);
            TreeMeshFactory.AddWildTree(_props, new Vector3(-1.18f, 0.02f, -1.18f), 0.54f, seed ^ 0xA23u, 0.7f);
            if ((seed & 2u) == 0u)
                TreeMeshFactory.AddWildTree(_props, new Vector3(1.18f, 0.02f, -1.18f), 0.52f, seed ^ 0x7E9u, 0.6f);
        }

        private static Color32 Concrete() => new Color32(182, 184, 178, 255);

        private Color32 GetFarTileColor(CityCell cell, int x, int z)
        {
            if (cell.Type == CellType.Sidewalk) return SidewalkStone;
            if (_infoView) return GetInfoLotColor(cell, x, z);
            if (cell.Type != CellType.Empty) return GetStandardPlotColor(cell.Type);
            if (!WorldTerrain.IsLand(x + 1, z) || !WorldTerrain.IsLand(x - 1, z) ||
                !WorldTerrain.IsLand(x, z + 1) || !WorldTerrain.IsLand(x, z - 1))
                return Color32.Lerp(GrassLight, BeachSand, 0.72f);

            float veg = Mathf.Round(WorldTerrain.Vegetation(x, z) * 6f) / 6f;
            float meadow = Mathf.Round(Mathf.Clamp01(WorldTerrain.LandHeight(x, z) * 1.4f) * 3f) / 3f;
            Color32 baseGrass = Color32.Lerp(GrassDark, GrassLight, veg);
            return Color32.Lerp(baseGrass, MeadowWarm, meadow * 0.25f);
        }

        private static Color32 GetNaturalGroundColor(int x, int z)
        {
            float veg = WorldTerrain.Vegetation(x, z);
            float h = WorldTerrain.LandHeight(x, z);
            Color32 col = Color32.Lerp(GrassDark, GrassLight, veg);
            float meadow = Mathf.Clamp01((veg - 0.35f) * 1.6f) * Mathf.Clamp01(h * 1.6f);
            col = Color32.Lerp(col, MeadowWarm, meadow * 0.30f);
            if (h < 0.09f)
                col = Color32.Lerp(col, BeachSand, (0.09f - h) * 3.2f);

            uint hash = BuildingMeshFactory.Hash(x, z, 313);
            int jitter = (int)(hash % 11u) - 5;
            return new Color32(
                (byte)Mathf.Clamp(col.r + jitter, 0, 255),
                (byte)Mathf.Clamp(col.g + jitter, 0, 255),
                (byte)Mathf.Clamp(col.b + jitter / 2, 0, 255),
                255);
        }

        private static Texture2D CreateShoreTexture()
        {
            const int size = CitySimulation.GridSize;
            const float maxDist = 11f;
            const float diag = 1.4142135f;
            var dist = new float[size * size];

            for (int z = 0; z < size; z++)
            {
                int row = z * size;
                for (int x = 0; x < size; x++)
                    dist[row + x] = WorldTerrain.IsLand(x, z) ? 0f : maxDist + 1f;
            }

            for (int z = 0; z < size; z++)
            {
                int row = z * size;
                for (int x = 0; x < size; x++)
                {
                    int idx = row + x;
                    float d = dist[idx];
                    if (d <= 0f) continue;
                    if (x > 0) d = Mathf.Min(d, dist[idx - 1] + 1f);
                    if (z > 0)
                    {
                        int prev = (z - 1) * size + x;
                        d = Mathf.Min(d, dist[prev] + 1f);
                        if (x > 0) d = Mathf.Min(d, dist[prev - 1] + diag);
                        if (x < size - 1) d = Mathf.Min(d, dist[prev + 1] + diag);
                    }
                    dist[idx] = d;
                }
            }

            for (int z = size - 1; z >= 0; z--)
            {
                int row = z * size;
                for (int x = size - 1; x >= 0; x--)
                {
                    int idx = row + x;
                    float d = dist[idx];
                    if (d <= 0f) continue;
                    if (x < size - 1) d = Mathf.Min(d, dist[idx + 1] + 1f);
                    if (z < size - 1)
                    {
                        int next = (z + 1) * size + x;
                        d = Mathf.Min(d, dist[next] + 1f);
                        if (x < size - 1) d = Mathf.Min(d, dist[next + 1] + diag);
                        if (x > 0) d = Mathf.Min(d, dist[next - 1] + diag);
                    }
                    dist[idx] = d;
                }
            }

            // Two light smoothing passes turn blocky grid chamfer contours into organic curved shore gradients.
            var smooth = new float[size * size];
            for (int pass = 0; pass < 2; pass++)
            {
                float[] src = pass == 0 ? dist : smooth;
                float[] dst = pass == 0 ? smooth : dist;
                for (int z = 0; z < size; z++)
                {
                    int row = z * size;
                    int zPrev = z > 0 ? (z - 1) * size : row;
                    int zNext = z < size - 1 ? (z + 1) * size : row;
                    for (int x = 0; x < size; x++)
                    {
                        int xPrev = x > 0 ? x - 1 : x;
                        int xNext = x < size - 1 ? x + 1 : x;
                        int i = row + x;
                        if (src[i] <= 0f) { dst[i] = 0f; continue; }
                        dst[i] = (src[i] * 4f + src[row + xPrev] + src[row + xNext] + src[zPrev + x] + src[zNext + x]) * 0.125f;
                    }
                }
            }

            var pixels = new byte[size * size];
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                if (WorldTerrain.IsFreshWater(x, z)) continue; // No surf foam on inland water.
                int i = z * size + x;
                pixels[i] = (byte)Mathf.RoundToInt(Mathf.Clamp01(1f - dist[i] / maxDist) * 255f);
            }

            var tex = new Texture2D(size, size, TextureFormat.R8, mipChain: false, linear: true)
            {
                name = "ShoreDistance",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            tex.LoadRawTextureData(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Color32 GetStandardPlotColor(CellType type) => type switch
        {
            CellType.Residential => new Color32(105, 153, 106, 255),
            CellType.Commercial => new Color32(126, 151, 161, 255),
            CellType.Industrial => new Color32(163, 146, 113, 255),
            CellType.School => new Color32(136, 151, 116, 255),
            CellType.CivicService => new Color32(155, 159, 158, 255),
            _ => new Color32(146, 145, 144, 255)
        };

        private Color32 GetInfoGroundColor(CityCell cell, int x, int z)
        {
            if (cell.Type == CellType.Residential && cell.Level > 0)
                return GetHappinessColor(x, z);
            return ApplyCoverageTint(NeutralLand, _city.GetCoverage(x, z), 0.50f);
        }

        private Color32 GetInfoLotColor(CityCell cell, int x, int z)
        {
            if (cell.Type == CellType.Residential && cell.Level > 0)
                return GetHappinessColor(x, z);

            if (cell.Type == CellType.School)
                return Color32.Lerp(NeutralLot, CoverageEducation, 0.85f);

            if (cell.Type == CellType.CivicService)
            {
                Color32 badge = ServiceCatalog.Get(cell.Model).Coverage switch
                {
                    ServiceCoverage.Police => CoveragePolice,
                    ServiceCoverage.Fire => CoverageFire,
                    _ => CoverageHealth
                };
                return Color32.Lerp(NeutralLot, badge, 0.85f);
            }

            Color32 baseGrey = cell.Type == CellType.Empty ? NeutralLand : NeutralLot;
            return ApplyCoverageTint(baseGrey, _city.GetCoverage(x, z), 0.50f);
        }

        private Color32 GetRoadColor(int x, int z)
        {
            if (!_trafficView)
                return _infoView ? ApplyCoverageTint(NeutralRoad, _city.GetCoverage(x, z), 0.25f) : Asphalt;
            int load = _city.GetTrafficLoad(x, z);
            return load > CitySimulation.JammedRoadLoad ? HappinessRed :
                load >= CitySimulation.BusyRoadLoad ? HappinessYellow : HappinessGreen;
        }

        private Color32 GetHappinessColor(int x, int z)
        {
            int happiness = _city.GetHappiness(x, z);
            // Happiness runs 10-100 once missing utilities and traffic jams count against it.
            float t = Mathf.InverseLerp(10f, 100f, happiness);
            return t < 0.5f
                ? Color32.Lerp(HappinessRed, HappinessYellow, t * 2f)
                : Color32.Lerp(HappinessYellow, HappinessGreen, (t - 0.5f) * 2f);
        }

        private static Color32 ApplyCoverageTint(Color32 baseGrey, ServiceCoverage coverage, float strength)
        {
            if (coverage == ServiceCoverage.None) return baseGrey;

            int r = 0;
            int g = 0;
            int b = 0;
            int count = 0;
            if ((coverage & ServiceCoverage.Education) != 0)
            {
                r += CoverageEducation.r;
                g += CoverageEducation.g;
                b += CoverageEducation.b;
                count++;
            }
            if ((coverage & ServiceCoverage.Health) != 0)
            {
                r += CoverageHealth.r;
                g += CoverageHealth.g;
                b += CoverageHealth.b;
                count++;
            }
            if ((coverage & ServiceCoverage.Police) != 0)
            {
                r += CoveragePolice.r;
                g += CoveragePolice.g;
                b += CoveragePolice.b;
                count++;
            }
            if ((coverage & ServiceCoverage.Fire) != 0)
            {
                r += CoverageFire.r;
                g += CoverageFire.g;
                b += CoverageFire.b;
                count++;
            }

            if (count == 0) return baseGrey;
            var avg = new Color32((byte)(r / count), (byte)(g / count), (byte)(b / count), 255);
            float weight = Mathf.Clamp01(strength + (count - 1) * 0.10f);
            return Color32.Lerp(baseGrey, avg, weight);
        }

        private static void Rect(MeshBuilder mesh, float x0, float z0, float x1, float z1, float y, Color32 color)
        {
            mesh.AddQuad(new Vector3(x0, y, z0), new Vector3(x0, y, z1),
                new Vector3(x1, y, z1), new Vector3(x1, y, z0), Vector3.up, color);
        }

        public void Dispose()
        {
            _city.RoadSegmentChanged -= OnRoadSegmentChanged;
            _city.CellChanged -= MarkDirty;
            _city.RoadEditChanged -= MarkRoadEditDirty;
            _city.TerrainChanged -= MarkTerrainDirty;
            _city.DiamondTileChanged -= MarkSceneryDirty;
            _city.RampTileChanged -= MarkSceneryDirty;
            for (int x = 0; x < ChunkCount; x++)
            for (int z = 0; z < ChunkCount; z++)
            {
                _groundTracks[x, z].ReleaseAll(_slotPool);
                _sceneryTracks[x, z].ReleaseAll(_slotPool);
                _glowTracks[x, z].ReleaseAll(_slotPool);
            }
            _slotPool.Dispose();
            if (_glowMaterial != null) UnityEngine.Object.Destroy(_glowMaterial);
            foreach (Mesh mesh in _farMeshes)
                if (mesh != null) UnityEngine.Object.Destroy(mesh);
            foreach (Mesh mesh in _freshWaterMeshes)
                if (mesh != null) UnityEngine.Object.Destroy(mesh);
            if (_shoreTexture != null) UnityEngine.Object.Destroy(_shoreTexture);
            UnityEngine.Object.Destroy(_root.gameObject);
        }
    }
}
