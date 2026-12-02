using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal readonly struct ConstructionEnvelope
    {
        public readonly Vector3 Origin;
        public readonly float LotWidth;
        public readonly float LotDepth;
        public readonly float BodyWidth;
        public readonly float BodyDepth;
        public readonly float BodyOffsetX;
        public readonly float BodyOffsetZ;
        public readonly float Height;
        public readonly int QuarterTurns;
        public readonly int MinCellX;
        public readonly int MaxCellX;
        public readonly int MinCellZ;
        public readonly int MaxCellZ;

        public ConstructionEnvelope(
            Vector3 origin,
            float lotWidth,
            float lotDepth,
            float bodyWidth,
            float bodyDepth,
            float bodyOffsetX,
            float bodyOffsetZ,
            float height,
            int quarterTurns,
            int minCellX,
            int maxCellX,
            int minCellZ,
            int maxCellZ)
        {
            Origin = origin;
            LotWidth = lotWidth;
            LotDepth = lotDepth;
            BodyWidth = bodyWidth;
            BodyDepth = bodyDepth;
            BodyOffsetX = bodyOffsetX;
            BodyOffsetZ = bodyOffsetZ;
            Height = height;
            QuarterTurns = quarterTurns;
            MinCellX = minCellX;
            MaxCellX = maxCellX;
            MinCellZ = minCellZ;
            MaxCellZ = maxCellZ;
        }
    }

    internal sealed partial class BuildingChunkRenderer : IDisposable
    {
        private const int ChunkSize = ChunkRenderScheduler.Size;
        private const int ChunkCount = ChunkRenderScheduler.Count;
        private const int FarBlockChunks = 8;
        private const int FarBlockCount = (ChunkCount + FarBlockChunks - 1) / FarBlockChunks;

        private readonly HashSet<Vector2Int> _dirty = new HashSet<Vector2Int>();
        private readonly HashSet<Vector2Int> _dirtyFar = new HashSet<Vector2Int>();
        private readonly HashSet<Vector2Int> _urgentFarBlocks = new HashSet<Vector2Int>();
        private readonly List<Vector2Int> _fadingChunks = new List<Vector2Int>(256);
        private readonly bool[,] _isFading = new bool[ChunkCount, ChunkCount];
        private readonly CrossfadeTrack[,] _tracks = new CrossfadeTrack[ChunkCount, ChunkCount];
        private readonly bool[,] _inMergedFar = new bool[ChunkCount, ChunkCount];
        private readonly Mesh[,] _farMeshes = new Mesh[FarBlockCount, FarBlockCount];
        private readonly MeshRenderer[,] _farLayers = new MeshRenderer[FarBlockCount, FarBlockCount];
        private readonly ChunkDetail[,] _details = new ChunkDetail[ChunkCount, ChunkCount];
        private readonly bool[,] _waitingRendered = new bool[CitySimulation.GridSize, CitySimulation.GridSize];
        private readonly MeshBuilder _builder = new MeshBuilder(buildingSurfaces: true);
        private readonly MeshBuilder _overviewBuilder = new MeshBuilder();
        private readonly MeshBuilder _farBuilder = new MeshBuilder();
        private readonly MeshBuilder _measureBuilder = new MeshBuilder();
        private readonly CitySimulation _city;
        private readonly Material _material;
        private readonly Material _overviewMaterial;
        private readonly Transform _root;
        private readonly RenderSlotPool _slotPool;
        private readonly float _cellSize;

        private Func<int, int, bool> _isUnderConstruction;
        private long _lastSyncedTick = -1;
        private Vector3 _eye;

        public BuildingChunkRenderer(CitySimulation city, float cellSize, Material material, Material overviewMaterial, Transform parent)
        {
            _city = city;
            _cellSize = cellSize;
            _material = material;
            _overviewMaterial = overviewMaterial;
            _root = new GameObject("BuildingChunks").transform;
            _root.SetParent(parent, false);
            _slotPool = new RenderSlotPool(_root, "BuildingChunk");
            _city.CellChanged += MarkDirty;
            _city.RoadSegmentChanged += OnRoadSegmentChanged;
        }

        public int ActiveFadeCount => _fadingChunks.Count;

        public void SetCameraPosition(Vector3 eye) => _eye = eye;

        public void SetDetail(int x, int z, ChunkDetail detail, bool animate = true)
        {
            ChunkDetail prev = _details[x, z];
            if (prev == detail) return;
            _details[x, z] = detail;
            var chunk = new Vector2Int(x, z);
            _dirty.Remove(chunk);

            bool wasInMergedFar = _inMergedFar[x, z];
            if (wasInMergedFar)
            {
                _inMergedFar[x, z] = false;
                var block = new Vector2Int(x / FarBlockChunks, z / FarBlockChunks);
                _dirtyFar.Remove(block);
                _urgentFarBlocks.Add(block);
            }

            if (detail == ChunkDetail.Hidden)
            {
                if (wasInMergedFar && animate) BuildSingleFarChunk(x, z, outgoing: true);
                _tracks[x, z].FadeOutToEmpty(_slotPool, animate);
            }
            else if (detail == ChunkDetail.Far)
            {
                if (!animate)
                {
                    _tracks[x, z].ReleaseAll(_slotPool);
                    _dirtyFar.Add(new Vector2Int(x / FarBlockChunks, z / FarBlockChunks));
                }
                else
                {
                    _tracks[x, z].PrepareReplacement(_slotPool, true);
                    BuildSingleFarChunk(x, z, outgoing: false);
                }
            }
            else
            {
                if (wasInMergedFar && animate) BuildSingleFarChunk(x, z, outgoing: true);
                _tracks[x, z].PrepareReplacement(_slotPool, animate);
                RebuildChunk(chunk);
            }

            TrackFade(x, z);
        }

        public void FlushUrgentFarBlocks()
        {
            if (_urgentFarBlocks.Count == 0) return;
            foreach (Vector2Int block in _urgentFarBlocks)
            {
                _dirtyFar.Remove(block);
                RebuildFarBlock(block);
            }
            _urgentFarBlocks.Clear();
        }

        public void UpdateFades(float dt, float duration)
        {
            for (int i = _fadingChunks.Count - 1; i >= 0; i--)
            {
                Vector2Int c = _fadingChunks[i];
                if (_tracks[c.x, c.y].Step(_slotPool, dt, duration)) continue;

                _isFading[c.x, c.y] = false;
                int last = _fadingChunks.Count - 1;
                _fadingChunks[i] = _fadingChunks[last];
                _fadingChunks.RemoveAt(last);

                if (_details[c.x, c.y] == ChunkDetail.Far && !_inMergedFar[c.x, c.y])
                    _dirtyFar.Add(new Vector2Int(c.x / FarBlockChunks, c.y / FarBlockChunks));
            }
        }

        private void TrackFade(int x, int z)
        {
            if (_isFading[x, z] || !_tracks[x, z].IsAnimating) return;
            _isFading[x, z] = true;
            _fadingChunks.Add(new Vector2Int(x, z));
        }

        public void SetConstructionFilter(Func<int, int, bool> filter) => _isUnderConstruction = filter;

        public void RefreshCell(int x, int z) => MarkDirty(x, z);

        private void MarkDirty(int x, int z)
        {
            AddChunk(x, z);
            CityCell cell = _city.GetCell(x, z);
            if (cell.HasBuildingLot || cell.IsBuildingPart)
            {
                DirtyLot(_city.GetBuildingLot(x, z));
                int anchor = _city.BuildingAnchorIndex(x, z);
                cell = _city.GetCell(anchor / CitySimulation.GridSize, anchor % CitySimulation.GridSize);
            }
            if (cell.HasSchoolWing) DirtyLot(CitySimulation.SchoolWingLot(cell));
            if (x > 0) AddChunk(x - 1, z);
            if (x < CitySimulation.GridSize - 1) AddChunk(x + 1, z);
            if (z > 0) AddChunk(x, z - 1);
            if (z < CitySimulation.GridSize - 1) AddChunk(x, z + 1);
            if (!_city.Roads.HasSidewalks) return;
            MarkAcrossSidewalk(-1, 0);
            MarkAcrossSidewalk(1, 0);
            MarkAcrossSidewalk(0, -1);
            MarkAcrossSidewalk(0, 1);

            void MarkAcrossSidewalk(int dx, int dz)
            {
                if (!_city.Roads.IsSidewalk(x + dx, z + dz)) return;
                int nx = x + 2 * dx, nz = z + 2 * dz;
                if ((uint)nx >= CitySimulation.GridSize || (uint)nz >= CitySimulation.GridSize) return;
                int anchor = _city.BuildingAnchorIndex(nx, nz);
                AddChunk(anchor / CitySimulation.GridSize, anchor % CitySimulation.GridSize);
            }
        }

        private void DirtyLot(BuildingLot lot)
        {
            for (int cx = lot.MinX / ChunkSize; cx <= lot.MaxX / ChunkSize; cx++)
            for (int cz = lot.MinZ / ChunkSize; cz <= lot.MaxZ / ChunkSize; cz++)
                AddChunk(cx * ChunkSize, cz * ChunkSize);
        }

        private void OnRoadSegmentChanged(int id, RoadSegment segment, bool added)
        {
            foreach (var (x, z) in CitySimulation.RasterizeSegment(segment)) MarkDirty(x, z);
        }

        internal bool HasAnimatedWindAt(int x, int z) =>
            _details[x / ChunkSize, z / ChunkSize] == ChunkDetail.Full && _tracks[x / ChunkSize, z / ChunkSize].Current.Valid;

        private void FaceCurve(MeshBuilder mesh, int start, int x, int z, CityCell cell, int quarterTurns, Vector3 center)
        {
            // A harbor faces water rather than its access road.
            if (cell.HasBuildingLot || CitySimulation.HasManualFacing(cell) || ServiceCatalog.HasHelipad(cell.Model) ||
                cell.Model is BuildingModel.Harbor or BuildingModel.RailStation or
                    BuildingModel.WindPlant or BuildingModel.DieselPlant or BuildingModel.Incinerator ||
                !_city.RoadCurves.TryFacing(x, z, out var facing)) return;
            float width = WorldTerrain.IsSlope(x, z) ? CityChunkRenderer.SlopeFoundationWidth : 0.98f;
            mesh.FitRoadFacing(start, center, quarterTurns, facing, _cellSize * width * 0.5f);
        }

        private void AddChunk(int x, int z)
        {
            int cx = x / ChunkSize;
            int cz = z / ChunkSize;
            ChunkDetail detail = _details[cx, cz];
            if (detail == ChunkDetail.Full || detail == ChunkDetail.Overview || (detail == ChunkDetail.Far && !_inMergedFar[cx, cz]))
                _dirty.Add(new Vector2Int(cx, cz));
            else if (detail == ChunkDetail.Far)
                _dirtyFar.Add(new Vector2Int(cx / FarBlockChunks, cz / FarBlockChunks));
        }

        private void SyncWaitingZones()
        {
            long tick = _city.TickCount;
            if (tick == _lastSyncedTick) return;
            _lastSyncedTick = tick;

            foreach (int index in _city.OccupiedIndices)
            {
                int x = index / CitySimulation.GridSize;
                int z = index % CitySimulation.GridSize;
                if (_details[x / ChunkSize, z / ChunkSize] != ChunkDetail.Full ||
                    _isUnderConstruction != null && _isUnderConstruction(x, z)) continue;

                CityCell cell = _city.GetCell(x, z);
                bool waiting = !cell.IsPlannedZone && IsZone(cell.Type) && cell.Level == 0 &&
                               _city.GetZoneStatus(x, z) == ZoneStatus.WaitingForDevelopment;
                if (waiting != _waitingRendered[x, z]) AddChunk(x, z);
            }
        }

        private int _parkingTrafficVersion = -1;
        private bool _daytimeParking = true;
        internal Func<int, int, bool> HasOvernightCars { private get; set; }

        internal void RefreshParkingLot(int x, int z)
        {
            if (_daytimeParking) AddChunk(x, z);
        }

        internal void SetDaytimeParking(bool visible)
        {
            if (_daytimeParking == visible) return;
            _daytimeParking = visible;
            DirtyParkingLots();
        }

        private void DirtyParkingLots()
        {
            foreach (int index in _city.ParkingLots)
                AddChunk(index / CitySimulation.GridSize, index % CitySimulation.GridSize);
        }

        public void RebuildDirtyChunks(int budget)
        {
            if (_parkingTrafficVersion != _city.TrafficVersion)
            {
                _parkingTrafficVersion = _city.TrafficVersion;
                if (_daytimeParking) DirtyParkingLots();
            }
            SyncWaitingZones();
            while (_dirty.Count > 0 && budget > 0)
            {
                budget--;
                var pending = _dirty.GetEnumerator();
                pending.MoveNext();
                Vector2Int chunk = pending.Current;
                _dirty.Remove(chunk);
                if (_details[chunk.x, chunk.y] == ChunkDetail.Far)
                {
                    if (!_inMergedFar[chunk.x, chunk.y]) BuildSingleFarChunk(chunk.x, chunk.y, outgoing: false);
                }
                else RebuildChunk(chunk);

                // Construction can leave a chunk empty when its detail changes. Register the fade
                // when a later rebuild finally supplies the finished building mesh.
                TrackFade(chunk.x, chunk.y);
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

        private void RebuildChunk(Vector2Int chunk)
        {
            bool full = _details[chunk.x, chunk.y] == ChunkDetail.Full;
            MeshBuilder meshBuilder = full ? _builder : _overviewBuilder;
            meshBuilder.Clear();
            int startX = chunk.x * ChunkSize;
            int startZ = chunk.y * ChunkSize;

            for (int x = startX; x < Mathf.Min(startX + ChunkSize, CitySimulation.GridSize); x++)
            {
                for (int z = startZ; z < Mathf.Min(startZ + ChunkSize, CitySimulation.GridSize); z++)
                {
                    if (full && _isUnderConstruction != null && _isUnderConstruction(x, z))
                    {
                        _waitingRendered[x, z] = false;
                        continue;
                    }

                    CityCell cell = _city.GetCell(x, z);
                    if (cell.Roadside.Exists && cell.Type != CellType.School)
                    {
                        _waitingRendered[x, z] = false;
                        BuildRoadsideBuilding(meshBuilder, cell, _city.GetBuildingLot(x, z), _city.RoadCurves, _cellSize, startX, startZ,
                            full, PickZonedStyle(_city, x, z, cell));
                        continue;
                    }
                    if (AppendCustomParkTile(meshBuilder, cell, x, z, startX, startZ, full))
                    {
                        _waitingRendered[x, z] = false;
                        continue;
                    }
                    if (cell.Type == CellType.FarmField)
                    {
                        AppendFarmField(meshBuilder, x, z, cell, startX, startZ, full);
                        continue;
                    }
                    if (cell.IsBuildingPart) continue;
                    if (cell.IsPlannedZone && cell.Level == 0)
                    {
                        _waitingRendered[x, z] = false;
                        AppendPlannedPlot(meshBuilder, x, z, cell, startX, startZ, full);
                        continue;
                    }
                    if (cell.Level > 0)
                    {
                        _waitingRendered[x, z] = false;
                        if (CitySimulation.IsFarm(cell.Model) || CitySimulation.IsFarmFreightBuilding(cell.Model))
                        {
                            AppendFarmBuilding(meshBuilder, x, z, startX, startZ, cell, full);
                            continue;
                        }
                        if (CitySimulation.IsMarinePort(cell.Model))
                        {
                            AppendMarinePort(meshBuilder, x, z, startX, startZ, cell, full);
                            continue;
                        }
                        if (cell.Type == CellType.School)
                        {
                            AppendSchool(meshBuilder, x, z, cell, startX, startZ, full);
                            continue;
                        }
                        var centerLocal = new Vector3((x - startX + 0.5f) * _cellSize, CityChunkRenderer.LotMeshOriginY(x, z), (z - startZ + 0.5f) * _cellSize);
                        BuildingLot lot = default;
                        if (cell.HasBuildingLot)
                        {
                            lot = _city.GetBuildingLot(x, z);
                            centerLocal = LotCenter(lot, startX, startZ);
                            AddLotFoundation(meshBuilder, lot, centerLocal);
                        }
                        if (CitySimulation.IsZoneLot(cell))
                        {
                            BuildingMeshFactory.BuildZoneLot(meshBuilder, cell, BuildingMeshFactory.PickZoneLotStyle(x, z, cell),
                                centerLocal, _cellSize, full);
                            continue;
                        }
                        int quarterTurns = PickQuarterTurns(_city, x, z);
                        int firstVertex = meshBuilder.VertexCount;
                        int style = PickZonedStyle(_city, x, z, cell);
                        if (full)
                        {
                            int parkedCars = _daytimeParking && cell.Model == BuildingModel.ParkingLot &&
                                HasOvernightCars?.Invoke(x, z) != true
                                ? 2 + _city.ParkingEmployment(x, z) * 6 / 100 : 0;
                            BuildingMeshFactory.Build(meshBuilder, x, z, cell, quarterTurns, centerLocal, parkedCars, style, animatedWind: true);
                        }
                        else
                            BuildingMeshFactory.BuildOverview(meshBuilder, cell, quarterTurns, centerLocal, style);
                        if (cell.HasBuildingLot)
                            meshBuilder.StretchHorizontal(firstVertex, centerLocal, lot.Width, lot.Depth);
                        else
                            FaceCurve(meshBuilder, firstVertex, x, z, cell, quarterTurns, centerLocal);
                    }
                    else if (full && IsZone(cell.Type) && cell.Level == 0 &&
                             _city.GetZoneStatus(x, z) == ZoneStatus.WaitingForDevelopment)
                    {
                        _waitingRendered[x, z] = true;
                        int quarterTurns = PickQuarterTurns(_city, x, z);
                        Vector3 centerLocal = new Vector3((x - startX + 0.5f) * _cellSize, CityChunkRenderer.LotMeshOriginY(x, z), (z - startZ + 0.5f) * _cellSize);
                        BuildingLot lot = default;
                        if (cell.HasBuildingLot)
                        {
                            lot = _city.GetBuildingLot(x, z);
                            centerLocal = LotCenter(lot, startX, startZ);
                            AddLotFoundation(meshBuilder, lot, centerLocal);
                        }
                        int firstVertex = meshBuilder.VertexCount;
                        BuildingMeshFactory.BuildGroundwork(meshBuilder, x, z, cell.Type, quarterTurns, centerLocal);
                        if (cell.HasBuildingLot)
                            meshBuilder.StretchHorizontal(firstVertex, centerLocal, lot.Width, lot.Depth);
                        else
                            FaceCurve(meshBuilder, firstVertex, x, z, cell, quarterTurns, centerLocal);
                    }
                    else
                    {
                        _waitingRendered[x, z] = false;
                    }
                }
            }

            if (meshBuilder.VertexCount > 60000)
                Debug.LogWarning($"Building chunk ({chunk.x}, {chunk.y}) has {meshBuilder.VertexCount} vertices.");

            ref CrossfadeTrack track = ref _tracks[chunk.x, chunk.y];
            if (meshBuilder.VertexCount == 0)
            {
                _slotPool.Release(ref track.Current);
                track.HasComplement = false;
                return;
            }

            Material mat = full ? _material : _overviewMaterial;
            ShadowCastingMode shadows = full ? ShadowCastingMode.On : ShadowCastingMode.Off;
            var origin = new Vector3(startX * _cellSize, 0f, startZ * _cellSize);
            if (!track.Current.Valid)
                track.Current = _slotPool.Acquire(origin, mat, shadows, receiveShadows: true);
            else
            {
                track.Current.Renderer.sharedMaterial = mat;
                track.Current.Renderer.shadowCastingMode = shadows;
                track.Current.Object.transform.localPosition = origin;
            }
            meshBuilder.ApplyTo(track.Current.Mesh);
            _slotPool.ApplyFade(track.Current.Renderer, track.CurrentFade, invert: false);
        }

        private void BuildSingleFarChunk(int cx, int cz, bool outgoing)
        {
            _farBuilder.Clear();
            _farBuilder.SetFrame(Vector3.zero, 0);
            int originX = cx * ChunkSize;
            int originZ = cz * ChunkSize;
            AppendFarChunk(cx, cz, originX, originZ);
            if (_farBuilder.VertexCount == 0)
            {
                if (!outgoing)
                {
                    ref CrossfadeTrack empty = ref _tracks[cx, cz];
                    _slotPool.Release(ref empty.Current);
                    empty.HasComplement = false;
                }
                return;
            }

            var origin = new Vector3(originX * _cellSize, 0f, originZ * _cellSize);
            RenderSlot slot = _slotPool.Acquire(origin, _overviewMaterial, ShadowCastingMode.Off, receiveShadows: true);
            _farBuilder.ApplyTo(slot.Mesh);
            ref CrossfadeTrack track = ref _tracks[cx, cz];
            if (outgoing)
            {
                _slotPool.Release(ref track.Outgoing);
                track.Outgoing = slot;
                track.OutgoingFade = 1f;
                track.HasComplement = false;
                _slotPool.ApplyFade(slot.Renderer, 1f, invert: false);
            }
            else
            {
                _slotPool.Release(ref track.Current);
                track.Current = slot;
                _slotPool.ApplyFade(slot.Renderer, track.CurrentFade, invert: false);
            }
        }

        private void RebuildFarBlock(Vector2Int block)
        {
            _farBuilder.Clear();
            _farBuilder.SetFrame(Vector3.zero, 0);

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
                    if (_details[cx, cz] != ChunkDetail.Far || _tracks[cx, cz].IsAnimating) continue;
                    AppendFarChunk(cx, cz, originX, originZ);
                    _inMergedFar[cx, cz] = true;
                    if (_tracks[cx, cz].Current.Valid)
                        _tracks[cx, cz].ReleaseAll(_slotPool);
                }
            }

            Mesh mesh = _farMeshes[block.x, block.y];
            MeshRenderer renderer = _farLayers[block.x, block.y];
            if (_farBuilder.VertexCount == 0)
            {
                if (renderer != null)
                {
                    renderer.enabled = false;
                    UnityEngine.Object.Destroy(renderer.gameObject);
                    _farLayers[block.x, block.y] = null;
                }
                if (mesh != null)
                {
                    UnityEngine.Object.Destroy(mesh);
                    _farMeshes[block.x, block.y] = null;
                }
                return;
            }

            if (mesh == null)
            {
                mesh = new Mesh { name = "BuildingFar" };
                _farMeshes[block.x, block.y] = mesh;
                var layer = new GameObject("BuildingFar");
                layer.transform.SetParent(_root, false);
                layer.transform.localPosition = new Vector3(originX * _cellSize, 0f, originZ * _cellSize);
                layer.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = layer.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _overviewMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                _farLayers[block.x, block.y] = renderer;
            }

            _farBuilder.ApplyTo(mesh);
        }

        private void AppendFarChunk(int cx, int cz, int originX, int originZ)
        {
            int startX = cx * ChunkSize;
            int startZ = cz * ChunkSize;
            int endX = Mathf.Min(startX + ChunkSize, CitySimulation.GridSize);
            int endZ = Mathf.Min(startZ + ChunkSize, CitySimulation.GridSize);

            for (int x = startX; x < endX; x++)
            {
                for (int z = startZ; z < endZ; z++)
                {
                    CityCell cell = _city.GetCell(x, z);
                    if (cell.Roadside.Exists && cell.Type != CellType.School)
                    {
                        BuildRoadsideBuilding(_farBuilder, cell, _city.GetBuildingLot(x, z), _city.RoadCurves, _cellSize, originX, originZ,
                            full: false, PickZonedStyle(_city, x, z, cell));
                        continue;
                    }
                    if (AppendCustomParkTile(_farBuilder, cell, x, z, originX, originZ, false)) continue;
                    if (cell.Type == CellType.FarmField)
                    {
                        AppendFarmField(_farBuilder, x, z, cell, originX, originZ, false);
                        continue;
                    }
                    if (CitySimulation.IsFarm(cell.Model) || CitySimulation.IsFarmFreightBuilding(cell.Model))
                    {
                        AppendFarmBuilding(_farBuilder, x, z, originX, originZ, cell, false);
                        continue;
                    }
                    if (cell.IsPlannedZone && cell.Level == 0)
                        AppendPlannedPlot(_farBuilder, x, z, cell, originX, originZ, false);
                    if (cell.Level <= 0) continue;
                    if (CitySimulation.IsMarinePort(cell.Model))
                    {
                        AppendMarinePort(_farBuilder, x, z, originX, originZ, cell, false);
                        continue;
                    }
                    if (cell.Type == CellType.School)
                    {
                        AppendSchool(_farBuilder, x, z, cell, originX, originZ, false);
                        continue;
                    }
                    if (cell.Model == BuildingModel.RailStation && cell.RailStationFacing != RoadConnections.None)
                    {
                        var origin = new Vector3((x - originX + 0.5f) * _cellSize, CityChunkRenderer.LotMeshOriginY(x, z),
                            (z - originZ + 0.5f) * _cellSize);
                        BuildingMeshFactory.BuildOverview(_farBuilder, cell, PickQuarterTurns(_city, x, z), origin);
                        _farBuilder.SetFrame(Vector3.zero, 0);
                        continue;
                    }

                    if (CitySimulation.IsZoneLot(cell))
                    {
                        var lot = _city.GetBuildingLot(x, z);
                        BuildingMeshFactory.BuildZoneLot(_farBuilder, cell, BuildingMeshFactory.PickZoneLotStyle(x, z, cell),
                            LotCenter(lot, originX, originZ), _cellSize, false);
                        continue;
                    }

                    int style = PickZonedStyle(_city, x, z, cell);
                    if (style >= 0)
                    {
                        var origin = new Vector3((x - originX + 0.5f) * _cellSize, CityChunkRenderer.LotMeshOriginY(x, z),
                            (z - originZ + 0.5f) * _cellSize);
                        int facing = PickQuarterTurns(_city, x, z);
                        int start = _farBuilder.VertexCount;
                        BuildingMeshFactory.BuildOverview(_farBuilder, cell, facing, origin, style);
                        FaceCurve(_farBuilder, start, x, z, cell, facing, origin);
                        _farBuilder.SetFrame(Vector3.zero, 0);
                        continue;
                    }

                    if (UtilityCatalog.IsNewModel(cell.Model) || ServiceCatalog.HasHelipad(cell.Model) ||
                        cell.Model is BuildingModel.WindPlant or BuildingModel.FireStationSmall)
                    {
                        BuildingLot facilityLot = _city.GetBuildingLot(x, z);
                        Vector3 facilityCenter = LotCenter(facilityLot, originX, originZ);
                        if (!cell.HasBuildingLot) facilityCenter.y = CityChunkRenderer.LotMeshOriginY(x, z);
                        int start = _farBuilder.VertexCount;
                        BuildingMeshFactory.BuildOverview(_farBuilder, cell, PickQuarterTurns(_city, x, z), facilityCenter);
                        if (cell.HasBuildingLot)
                            _farBuilder.StretchHorizontal(start, facilityCenter, facilityLot.Width, facilityLot.Depth);
                        _farBuilder.SetFrame(Vector3.zero, 0);
                        continue;
                    }

                    var (walls, roof, width) = GetFarPalette(cell.Type);
                    bool parking = cell.Model == BuildingModel.ParkingLot;
                    float height = parking ? 0.08f : Mathf.Max(1.5f, cell.Height);
                    if (parking) walls = roof = new Color32(76, 81, 83, 255);
                    float depth = width * 0.86f;
                    var center = new Vector3(
                        (x - originX + 0.5f) * _cellSize,
                        CityChunkRenderer.LotTopY(x, z) + height * 0.5f,
                        (z - originZ + 0.5f) * _cellSize);
                    if (cell.HasBuildingLot)
                    {
                        BuildingLot lot = _city.GetBuildingLot(x, z);
                        center = LotCenter(lot, originX, originZ) + Vector3.up * (CityChunkRenderer.BuildingBase + height * 0.5f);
                        width *= lot.Width;
                        depth *= lot.Depth;
                    }
                    int firstVertex = _farBuilder.VertexCount;
                    _farBuilder.AddSimpleBox(center, new Vector3(width, height, depth), walls, roof);
                    FaceCurve(_farBuilder, firstVertex, x, z, cell, 0, center);
                }
            }
        }

        internal static void BuildRoadsideBuilding(MeshBuilder mesh, CityCell cell, BuildingLot lot, RoadCurveGeometry curves,
            float cellSize, int originX, int originZ, bool full, int zonedStyle = -1, bool rotate = true)
        {
            RoadsideStation pose = cell.Roadside;
            float top = lot.SurfaceTop();
            float bottom = top;
            for (int x = lot.MinX; x <= lot.MaxX; x++)
            for (int z = lot.MinZ; z <= lot.MaxZ; z++)
                bottom = Mathf.Min(bottom, WorldTerrain.GetSurface(x, z).MinY);
            var center = new Vector3((pose.x - originX) * cellSize, top, (pose.z - originZ) * cellSize);
            int start = mesh.VertexCount;
            mesh.SetFrame(center, 0);
            float floorHeight = top - bottom + CityChunkRenderer.BuildingBase;
            float span = pose.Span * cellSize, depth = pose.Length * cellSize;
            var concrete = new Color32(164, 161, 151, 255);
            mesh.AddBox(new Vector3(0f, CityChunkRenderer.BuildingBase - floorHeight * .5f, 0f),
                new Vector3(span, floorHeight, depth), concrete, concrete);
            RoadPoint front = pose.Facing;
            float pavingStart = depth * .5f - .02f;
            if (pose.Exists)
                mesh.AddQuad(new Vector3(-.65f, CityChunkRenderer.BuildingBase, pavingStart),
                    StreetEnd(-.65f), StreetEnd(.65f), new Vector3(.65f, CityChunkRenderer.BuildingBase, pavingStart),
                    Vector3.up, concrete);
            if (cell.IsPlannedZone && cell.Level == 0)
                BuildingMeshFactory.BuildPlannedPlot(mesh, cell, 0, center, span, depth, full);
            else if (cell.Type == CellType.School)
                BuildingMeshFactory.BuildSchoolCampus(mesh, cell, center, 0, span, depth, full);
            else if (CitySimulation.IsZoneLot(cell))
                BuildingMeshFactory.BuildZoneLot(mesh, cell, BuildingMeshFactory.PickZoneLotStyle(lot.MinX, lot.MaxZ, cell),
                    center, cellSize * RoadsideStation.HalfWidth * 2f, full);
            else
            {
                int modelStart = mesh.VertexCount;
                if (full) BuildingMeshFactory.Build(mesh, lot.MinX, lot.MaxZ, cell, 0, center, zonedStyle: zonedStyle);
                else BuildingMeshFactory.BuildOverview(mesh, cell, 0, center, zonedStyle);
                if (pose.width > 1 || pose.depth > 1)
                    mesh.StretchHorizontal(modelStart, center, pose.width, pose.depth);
            }
            if (rotate) mesh.RotateHorizontal(start, center, front);
            mesh.SetFrame(Vector3.zero, 0);

            Vector3 StreetEnd(float lateral)
            {
                RoadPoint at = curves.FrontagePavingEdge(pose, lateral / cellSize) * cellSize;
                RoadPoint offset = at - pose.Center * cellSize;
                return new Vector3(RoadPoint.Dot(offset, front.Right), WorldTerrain.SurfaceY(at.X, at.Z, cellSize) - top + .045f,
                    RoadPoint.Dot(offset, front));
            }
        }

        private static (Color32 Walls, Color32 Roof, float Width) GetFarPalette(CellType type) => type switch
        {
            CellType.Residential => (new Color32(173, 156, 131, 255), new Color32(116, 86, 73, 255), 2.65f),
            CellType.Commercial => (new Color32(106, 140, 148, 255), new Color32(145, 154, 151, 255), 2.73f),
            CellType.Industrial => (new Color32(145, 142, 130, 255), new Color32(111, 118, 120, 255), 3.10f),
            CellType.School => (new Color32(201, 186, 147, 255), new Color32(88, 129, 124, 255), 2.98f),
            CellType.CivicService => (new Color32(189, 191, 177, 255), new Color32(97, 121, 132, 255), 3.06f),
            _ => (new Color32(159, 154, 141, 255), new Color32(84, 90, 93, 255), 3.02f)
        };

        private void AppendPlannedPlot(MeshBuilder mesh, int x, int z, CityCell cell, int originX, int originZ, bool detail)
        {
            BuildingLot lot = _city.GetBuildingLot(x, z);
            var center = LotCenter(lot, originX, originZ);
            if (cell.HasBuildingLot) AddLotFoundation(mesh, lot, center);
            float span = (cell.HasBuildingLot ? cell.LotWidth : 1) * _cellSize;
            float depth = (cell.HasBuildingLot ? cell.LotDepth : 1) * _cellSize;
            ConstructionEnvelope envelope = default;
            bool hasEnvelope = cell.ZoneConstruction > 0 && TryMeasurePlannedZoneTarget(x, z, cell, out envelope);
            BuildingMeshFactory.BuildPlannedPlot(mesh, cell, PickQuarterTurns(_city, x, z), center,
                span, depth, detail, hasEnvelope, envelope);
        }

        internal bool TryMeasurePlannedZoneTarget(int x, int z, CityCell cell, out ConstructionEnvelope envelope)
        {
            CityCell target = CitySimulation.PlannedZoneTarget(cell);
            CityCell completed = cell;
            completed.Level = target.Level;
            completed.Height = target.Height;
            completed.ZoneConstruction = 0;
            return TryMeasureBuilding(x, z, completed, out envelope);
        }

        internal bool TryMeasureBuilding(int x, int z, CityCell cell, out ConstructionEnvelope envelope)
        {
            envelope = default;
            if (cell.Level <= 0 || cell.IsBuildingPart) return false;

            bool hasLot = cell.HasBuildingLot;
            RoadsideStation pose = cell.Roadside;
            BuildingLot lot = hasLot || pose.Exists ? _city.GetBuildingLot(x, z) : default;
            int quarterTurns = pose.Exists ? 0 : cell.Type == CellType.School
                ? _city.SchoolFacing(x, z, cell)
                : hasLot && CitySimulation.IsMarinePort(cell.Model)
                    ? lot.QuarterTurns
                    : PickQuarterTurns(_city, x, z);

            Vector3 centerWorld = pose.Exists ? new Vector3(pose.x * _cellSize, lot.SurfaceTop(), pose.z * _cellSize) : hasLot
                ? LotCenter(lot, 0, 0)
                : new Vector3((x + 0.5f) * _cellSize, CityChunkRenderer.LotMeshOriginY(x, z), (z + 0.5f) * _cellSize);

            int localTilesX = hasLot ? Math.Max(1, (int)cell.LotWidth) : 1;
            int localTilesZ = hasLot ? Math.Max(1, (int)cell.LotDepth) : 1;
            if (cell.Type == CellType.School && hasLot)
            {
                bool rotated = (quarterTurns & 1) != 0;
                localTilesX = Math.Max(1, rotated ? lot.Depth : lot.Width);
                localTilesZ = Math.Max(1, rotated ? lot.Width : lot.Depth);
            }

            float lotWidth = (pose.Exists ? pose.Span : localTilesX) * _cellSize;
            float lotDepth = (pose.Exists ? pose.Length : localTilesZ) * _cellSize;
            int minCellX = hasLot ? lot.MinX : x;
            int maxCellX = hasLot ? lot.MaxX : x;
            int minCellZ = hasLot ? lot.MinZ : z;
            int maxCellZ = hasLot ? lot.MaxZ : z;

            _measureBuilder.Clear();
            _measureBuilder.SetFrame(Vector3.zero, 0);

            if (pose.Exists)
            {
                BuildRoadsideBuilding(_measureBuilder, cell, lot, _city.RoadCurves, _cellSize, 0, 0, true,
                    PickZonedStyle(_city, x, z, cell), rotate: false);
            }
            else if (CitySimulation.IsFarm(cell.Model) || CitySimulation.IsFarmFreightBuilding(cell.Model))
            {
                BuildingMeshFactory.BuildFarmBuilding(_measureBuilder, cell.Model, centerWorld, quarterTurns, true);
            }
            else if (CitySimulation.IsMarinePort(cell.Model))
            {
                BuildingMeshFactory.BuildMarinePort(_measureBuilder, cell.Model, centerWorld, quarterTurns, _cellSize, true);
            }
            else if (cell.Type == CellType.School)
            {
                BuildingMeshFactory.BuildSchoolCampus(_measureBuilder, cell, centerWorld, quarterTurns, lotWidth, lotDepth, true);
            }
            else if (CitySimulation.IsZoneLot(cell))
            {
                BuildingMeshFactory.BuildZoneLot(_measureBuilder, cell, BuildingMeshFactory.PickZoneLotStyle(x, z, cell),
                    centerWorld, _cellSize, true);
            }
            else
            {
                int firstVertex = _measureBuilder.VertexCount;
                int style = PickZonedStyle(_city, x, z, cell);
                BuildingMeshFactory.Build(_measureBuilder, x, z, cell, quarterTurns, centerWorld, parkedCars: 0, style, animatedWind: true);
                if (hasLot)
                    _measureBuilder.StretchHorizontal(firstVertex, centerWorld, lot.Width, lot.Depth);
                else
                    FaceCurve(_measureBuilder, firstVertex, x, z, cell, quarterTurns, centerWorld);
            }

            Vector3 baseOrigin = centerWorld + Vector3.up * CityChunkRenderer.BuildingBase;
            if (!_measureBuilder.TryComputeLocalBounds(0, baseOrigin, quarterTurns, minBodyY: 0.14f,
                out Vector3 bodyMin, out Vector3 bodyMax, out float maxY))
            {
                float fallbackH = Mathf.Max(0.4f, cell.Height);
                envelope = new ConstructionEnvelope(
                    baseOrigin, lotWidth, lotDepth,
                    lotWidth * 0.68f, lotDepth * 0.68f, 0f, 0f,
                    fallbackH, quarterTurns, minCellX, maxCellX, minCellZ, maxCellZ);
                return true;
            }

            float maxAllowedW = lotWidth * 0.92f;
            float maxAllowedD = lotDepth * 0.92f;
            float measuredW = Mathf.Clamp(bodyMax.x - bodyMin.x, Mathf.Min(1.2f, maxAllowedW), maxAllowedW);
            float measuredD = Mathf.Clamp(bodyMax.z - bodyMin.z, Mathf.Min(1.2f, maxAllowedD), maxAllowedD);
            float maxOffsetX = Mathf.Max(0f, (lotWidth * 0.94f - measuredW) * 0.5f);
            float maxOffsetZ = Mathf.Max(0f, (lotDepth * 0.94f - measuredD) * 0.5f);
            float offsetX = Mathf.Clamp((bodyMin.x + bodyMax.x) * 0.5f, -maxOffsetX, maxOffsetX);
            float offsetZ = Mathf.Clamp((bodyMin.z + bodyMax.z) * 0.5f, -maxOffsetZ, maxOffsetZ);
            float height = Mathf.Max(0.35f, maxY);

            envelope = new ConstructionEnvelope(
                baseOrigin, lotWidth, lotDepth,
                measuredW, measuredD, offsetX, offsetZ,
                height, quarterTurns, minCellX, maxCellX, minCellZ, maxCellZ);
            return true;
        }

        private void AppendFarmField(MeshBuilder mesh, int x, int z, CityCell field, int originX, int originZ, bool detail)
        {
            int ownerX = field.LotAnchor / CitySimulation.GridSize, ownerZ = field.LotAnchor % CitySimulation.GridSize;
            BuildingModel model = _city.GetCell(ownerX, ownerZ).Model;
            var center = new Vector3((x - originX + .5f) * _cellSize, 0f, (z - originZ + .5f) * _cellSize);
            BuildingMeshFactory.BuildFarmField(mesh, WorldTerrain.GetSurface(x, z), center, _cellSize,
                _city.GetFarmSoil(x, z), model == BuildingModel.RiceFarm, detail, (field.LotAnchor & 1) == 0);
        }

        private void AppendMarinePort(MeshBuilder mesh, int x, int z, int originX, int originZ, CityCell cell, bool detail)
        {
            BuildingLot lot = _city.GetBuildingLot(x, z);
            Vector3 center = LotCenter(lot, originX, originZ);
            AddLotFoundation(mesh, lot, center);
            BuildingMeshFactory.BuildMarinePort(mesh, cell.Model, center, lot.QuarterTurns, _cellSize, detail);
        }

        private void AppendFarmBuilding(MeshBuilder mesh, int x, int z, int originX, int originZ, CityCell cell, bool detail)
        {
            BuildingLot lot = _city.GetBuildingLot(x, z);
            Vector3 center = LotCenter(lot, originX, originZ);
            AddLotFoundation(mesh, lot, center);
            BuildingMeshFactory.BuildFarmBuilding(mesh, cell.Model, center, PickQuarterTurns(_city, x, z), detail);
        }

        private void AppendSchool(MeshBuilder mesh, int x, int z, CityCell cell, int originX, int originZ, bool detail)
        {
            int facing = _city.SchoolFacing(x, z, cell);
            BuildingLot campus = _city.GetBuildingLot(x, z);
            Vector3 center = LotCenter(campus, originX, originZ);
            Vector3 wingCenter = default;
            BuildingLot wing = default;
            if (cell.HasSchoolWing)
            {
                wing = CitySimulation.SchoolWingLot(cell);
                wingCenter = LotCenter(wing, originX, originZ);
                center.y = wingCenter.y = Mathf.Max(center.y, wingCenter.y);
            }

            bool rotated = (facing & 1) != 0;
            if (cell.Roadside.HasFrontage)
                BuildRoadsideBuilding(mesh, cell, campus, _city.RoadCurves, _cellSize, originX, originZ, detail);
            else
            {
                AddLotFoundation(mesh, campus, center);
                BuildingMeshFactory.BuildSchoolCampus(mesh, cell, center, facing,
                    (rotated ? campus.Depth : campus.Width) * _cellSize, (rotated ? campus.Width : campus.Depth) * _cellSize, detail);
            }
            if (!cell.HasSchoolWing) return;
            AddLotFoundation(mesh, wing, wingCenter);
            BuildingMeshFactory.BuildSchoolWing(mesh, cell, wingCenter, facing,
                (rotated ? wing.Depth : wing.Width) * _cellSize, (rotated ? wing.Width : wing.Depth) * _cellSize, detail);

            // Paving joins the two pads at their shared edge. Each façade keeps the original street bearing.
            float crossX, crossZ;
            if (cell.SchoolWingAlongX)
            {
                crossX = (Mathf.Max(campus.MinX, wing.MinX) + Mathf.Min(campus.MaxX, wing.MaxX) + 1) * .5f;
                crossZ = wing.MaxZ < campus.MinZ ? campus.MinZ : wing.MinZ;
            }
            else
            {
                crossX = wing.MaxX < campus.MinX ? campus.MinX : wing.MinX;
                crossZ = (Mathf.Max(campus.MinZ, wing.MinZ) + Mathf.Min(campus.MaxZ, wing.MaxZ) + 1) * .5f;
            }
            float pathX = (crossX - originX) * _cellSize, pathZ = (crossZ - originZ) * _cellSize;
            var paving = new Color32(186, 180, 169, 255);
            mesh.AddFlatQuad(pathX - .68f, pathZ - .68f, pathX + .68f, pathZ + .68f,
                center.y + CityChunkRenderer.BuildingBase + .039f, paving);
        }

        private Vector3 LotCenter(BuildingLot lot, int originX, int originZ) => new Vector3(
            (lot.MinX - originX + lot.Width * 0.5f) * _cellSize, lot.SurfaceTop(),
            (lot.MinZ - originZ + lot.Depth * 0.5f) * _cellSize);

        private void AddLotFoundation(MeshBuilder mesh, BuildingLot lot, Vector3 center)
        {
            const float thickness = CitySimulation.MaxLotSlopeRise + CityChunkRenderer.BuildingBase;
            var concrete = new Color32(146, 144, 134, 255);
            mesh.SetFrame(Vector3.zero, 0);
            mesh.AddBox(center + Vector3.up * (CityChunkRenderer.BuildingBase - thickness * 0.5f),
                new Vector3(_cellSize * lot.Width * 0.98f, thickness, _cellSize * lot.Depth * 0.98f), concrete, concrete);
        }

        internal static int PickZonedStyle(CitySimulation city, int x, int z, CityCell cell)
        {
            if (!BuildingStyleCatalog.Applies(cell)) return -1;
            return BuildingStyleCatalog.Pick(x, z, cell, Read(x - 1, z), Read(x + 1, z), Read(x, z - 1), Read(x, z + 1));

            CityCell Read(int nx, int nz) => (uint)nx < CitySimulation.GridSize && (uint)nz < CitySimulation.GridSize
                ? city.GetCell(nx, nz) : default;
        }

        internal static int PickQuarterTurns(CitySimulation city, int x, int z)
        {
            CityCell cell = city.GetCell(x, z);
            if (cell.HasBuildingLot || CitySimulation.HasManualFacing(cell)) return cell.LotTurns;
            if (cell.RailStationFacing != RoadConnections.None)
                return cell.RailStationFacing switch
                {
                    RoadConnections.East => 1, RoadConnections.South => 2, RoadConnections.West => 3, _ => 0
                };
            if (cell.Model == BuildingModel.Harbor &&
                CitySimulation.TryHarborFacing(x, z, out int towardWater, out _, out _))
                return towardWater;
            int facing = city.FindAdjacentBuildingFacing(x, z);
            return facing >= 0 ? facing : (int)(BuildingMeshFactory.Hash(x, z, 99) & 3u);
        }

        private static bool IsZone(CellType type) =>
            type >= CellType.Residential && type <= CellType.Industrial;

        public void Dispose()
        {
            _city.CellChanged -= MarkDirty;
            _city.RoadSegmentChanged -= OnRoadSegmentChanged;
            for (int x = 0; x < ChunkCount; x++)
            for (int z = 0; z < ChunkCount; z++)
                _tracks[x, z].ReleaseAll(_slotPool);
            _slotPool.Dispose();
            foreach (Mesh mesh in _farMeshes)
                if (mesh != null) UnityEngine.Object.Destroy(mesh);
            if (_root != null) UnityEngine.Object.Destroy(_root.gameObject);
        }
    }
}
