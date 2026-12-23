using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity.V2
{
    internal sealed class BuildingRendererV2 : IDisposable
    {
        private const int ChunkSize = RoadRibbonRenderer.ChunkSize, BlockWidth = 4;
        private readonly BuildingManagerV2 _manager;
        private readonly RestoredCityV2 _city;
        private readonly HashSet<EntityId> _railStations = new HashSet<EntityId>();
        private readonly List<EntityId> _stationTrackEdges = new List<EntityId>(8);
        private int _stationRailVersion = -1;
        private readonly HashSet<EntityId> _terrainSites = new HashSet<EntityId>();
        private readonly Func<int, int, ChunkDetail> _detail;
        private readonly Func<Vec3, ChunkDetail> _detailAtPosition;
        private readonly Material _buildingMaterial;
        private readonly HashSet<EntityId> _scraperSites = new HashSet<EntityId>();
        private readonly HashSet<EntityId> _windSites = new HashSet<EntityId>();
        private readonly HashSet<EntityId> _festivalStages = new HashSet<EntityId>();
        private readonly Mesh _scraperMesh;
        private readonly Mesh _windRotorMesh;
        private readonly Mesh _festivalLightsMesh;
        private readonly int _layer;
        private readonly ConstructionSystemV2 _construction;
        private readonly RibbonChunkPages _pages;
        private readonly Action<Bounds2D> _invalidateScenery;
        private readonly Dictionary<EntityId, (Vector2Int Tile, Obb2D Lot, Vec2[] Polygon)> _owners = new();
        private readonly List<EntityId> _neighbours = new List<EntityId>(16);
        private readonly Dictionary<Vector2Int, List<EntityId>> _chunks = new Dictionary<Vector2Int, List<EntityId>>();
        private readonly Stack<List<EntityId>> _chunkListPool = new Stack<List<EntityId>>(32);
        private readonly Dictionary<Vector2Int, ChunkDetail> _levels = new Dictionary<Vector2Int, ChunkDetail>();
        private readonly HashSet<Vector2Int> _dirty = new HashSet<Vector2Int>();
        private readonly HashSet<Vector2Int> _blocks = new HashSet<Vector2Int>();
        private readonly MeshBuilder _local = new MeshBuilder(true);
        private readonly SpatialHash2D _pickIndex;
        private readonly Dictionary<EntityId, Bounds> _pickBounds = new Dictionary<EntityId, Bounds>();
        private readonly List<EntityId> _pickHits = new List<EntityId>(32);
        private readonly List<EntityId> _terrainHits = new List<EntityId>(32);
        private readonly Predicate<EntityId> _isUnderConstruction;
        private readonly List<int> _triangles = new List<int>();
        private readonly StreetlightGlowRendererV2 _streetlights;
        private readonly List<EntityId> _parkRoadHits = new List<EntityId>(8);
        private readonly List<Vec2> _parkPathEntries = new List<Vec2>(4);
        private readonly List<StreetlightGlowRendererV2.ExtraLamp> _parkLamps = new List<StreetlightGlowRendererV2.ExtraLamp>(8);
        private readonly int _count;

        internal BuildingRendererV2(BuildingManagerV2 manager, Transform root, Material material, Func<int, int, ChunkDetail> detail,
            RestoredCityV2 city = null, StreetlightGlowRendererV2 streetlights = null, Action<Bounds2D> invalidateScenery = null)
        {
            _manager = manager;
            _invalidateScenery = invalidateScenery;
            _city = city;
            _streetlights = streetlights;
            _detail = detail;
            _count = Mathf.CeilToInt(manager.Terrain.WorldSize / ChunkSize);
            _pickIndex = new SpatialHash2D(manager.Terrain.WorldSize, ChunkSize);
            _isUnderConstruction = IsUnderConstruction;
            _detailAtPosition = p => { var tile = Tile(p); return _detail(tile.x, tile.y); };
            _buildingMaterial = new Material(material);
            _buildingMaterial.EnableKeyword("XCITY_ARCHITECTURE");
            _layer = root.gameObject.layer;
            _scraperMesh = new Mesh { name = "Utility clarifier scraper" };
            BuildingMeshFactory.BuildUtilityScraper(_local);
            _local.ApplyTo(_scraperMesh);
            _local.Clear();
            _windRotorMesh = new Mesh { name = "Wind turbine rotor" };
            BuildingMeshFactory.BuildMetricWindRotor(_local, Vector3.zero);
            _local.ApplyTo(_windRotorMesh);
            _local.Clear();
            _festivalLightsMesh = new Mesh { name = "Festival stage lights" };
            BuildingMeshFactory.BuildFestivalStageLights(_local);
            _local.ApplyTo(_festivalLightsMesh);
            _local.Clear();
            _pages = new RibbonChunkPages(root, _buildingMaterial, null, null, null);
            _construction = new ConstructionSystemV2(manager, root, _buildingMaterial);
            _construction.Finished += Changed;
            _manager.BuildingChanged += Changed;
            _manager.Terrain.VertexChanged += TerrainVertexChanged;
            var existing = new List<EntityId>();
            manager.CopyIds(existing);
            foreach (var id in existing) Register(id);
        }

        internal bool IsUnderConstruction(EntityId id) => _construction.Active(id);

        private Vector2Int Tile(Vec3 p) => new Vector2Int(
            Mathf.Clamp((int)(p.X / ChunkSize), 0, _count - 1), Mathf.Clamp((int)(p.Z / ChunkSize), 0, _count - 1));

        private void Changed(EntityId id)
        {
            // A move can uncover a wall in the old chunk and cover one in a different chunk.
            bool hadLot = _owners.TryGetValue(id, out var previous);
            var oldBounds = previous.Lot.GetBounds();
            if (hadLot) RefreshNeighbours(oldBounds);
            Register(id);
            bool hasLot = _owners.TryGetValue(id, out var current);
            var bounds = current.Lot.GetBounds();
            bool moved = !hadLot || !hasLot || bounds.MinX != oldBounds.MinX || bounds.MaxX != oldBounds.MaxX ||
                bounds.MinZ != oldBounds.MinZ || bounds.MaxZ != oldBounds.MaxZ;
            if (hasLot && moved) RefreshNeighbours(bounds);

            // Flat parcels may not change any heights. Rotation can also leave the AABB unchanged.
            if (moved || previous.Polygon != current.Polygon || previous.Lot.Cos != current.Lot.Cos ||
                previous.Lot.Sin != current.Lot.Sin || previous.Lot.HalfWidth != current.Lot.HalfWidth ||
                previous.Lot.HalfDepth != current.Lot.HalfDepth)
            {
                if (hadLot) _invalidateScenery?.Invoke(oldBounds);
                if (hasLot && moved) _invalidateScenery?.Invoke(bounds);
            }
        }

        private void RefreshNeighbours(Bounds2D lot)
        {
            _manager.QueryBuildings(lot.Expand(TubeSite.Margin), _neighbours);
            foreach (var other in _neighbours)
                if (_owners.TryGetValue(other, out var owner) && _manager.TryGet(other, out var b) && TubeSite.Applies(b.Model))
                    _dirty.Add(owner.Tile);
        }

        private void Register(EntityId id)
        {
            _pickIndex.Remove(id);
            _pickBounds.Remove(id);
            if (_owners.TryGetValue(id, out var owner))
            {
                var old = owner.Tile;
                _dirty.Add(old);
                var oldIds = _chunks[old];
                oldIds.Remove(id);
                if (oldIds.Count == 0)
                {
                    _chunks.Remove(old);
                    _chunkListPool.Push(oldIds);
                }
                _owners.Remove(id);
            }
            _scraperSites.Remove(id);
            _windSites.Remove(id);
            _festivalStages.Remove(id);
            _railStations.Remove(id);
            _terrainSites.Remove(id);
            _streetlights?.RemoveParkLamps(id);
            _streetlights?.InvalidateBuildings();
            if (!_manager.TryGet(id, out var entity)) return;
            if (_city != null && (BuildingRules.IsRailStation(entity.Model) || _manager.IsStationAnnex(entity)))
                _railStations.Add(id);
            if (!entity.Collapsed && UsesMetricUtilityMesh(entity) && BuildingMeshFactory.TryUtilityScraper(entity.Model, entity.Width, 0, out _, out _))
                _scraperSites.Add(id);
            if (!entity.Collapsed && UsesMetricUtilityMesh(entity) && entity.Model == BuildingModel.WindPlant)
                _windSites.Add(id);
            if (!entity.Collapsed && entity.Model == BuildingModel.FestivalStage)
                _festivalStages.Add(id);
            if (entity.CustomPolygon != null || (entity.Model == BuildingModel.TubeHouse && entity.Access.IsValid))
                _terrainSites.Add(id);
            if (entity.CustomPolygon != null && entity.Type != CellType.FarmField && _streetlights != null)
            {
                CollectCustomParkLamps(entity, _parkLamps);
                _streetlights.SetParkLamps(id, _parkLamps);
            }
            var tile = Tile(entity.Position);
            if (!_chunks.TryGetValue(tile, out var ids)) _chunks.Add(tile, ids = _chunkListPool.Count > 0 ? _chunkListPool.Pop() : new List<EntityId>(8));
            ids.Add(id);
            _owners.Add(id, (tile, entity.Footprint, _manager.GetSimulationRef(id).CustomPolygon));
            _dirty.Add(tile);
        }

        private void TerrainVertexChanged(int index)
        {
            if (_terrainSites.Count == 0) return;
            _pickIndex.QueryBounds(_manager.Terrain.HeightSampleBoundsAffectedBy(index), _terrainHits);
            foreach (var id in _terrainHits)
                if (_terrainSites.Contains(id) && _owners.TryGetValue(id, out var owner)) _dirty.Add(owner.Tile);
        }

#if XCITY_CAPTURE_PREVIEW
        private bool _trailerDetail;
        internal bool HasBuildingsInChunk(int x, int z) => _chunks.ContainsKey(new Vector2Int(x, z));

        internal void EnableTrailerDetail()
        {
            _trailerDetail = true;
            _pages.CastSurfaceShadowsForTrailer = true;
            foreach (var tile in _chunks.Keys) _dirty.Add(tile);
        }
#endif

        internal void Refresh(float fadeDt, float constructionDt)
        {
            bool animate = true;
#if XCITY_CAPTURE_PREVIEW
            animate = !_trailerDetail;
#endif
            _construction.Tick(constructionDt, fadeDt, _detailAtPosition);
            if (_city != null && _stationRailVersion != _city.Rails.Version)
            {
                _stationRailVersion = _city.Rails.Version;
                foreach (var station in _railStations)
                    if (_owners.TryGetValue(station, out var owner)) _dirty.Add(owner.Tile);
            }
            foreach (var pair in _chunks)
            {
                var tile = pair.Key;
                if (!_levels.TryGetValue(tile, out var previous) || _detail(tile.x, tile.y) != previous) _dirty.Add(tile);
            }
            foreach (var tile in _dirty)
            {
                var level = _detail(tile.x, tile.y);
                if (level == ChunkDetail.Far || (_levels.TryGetValue(tile, out var old) && old == ChunkDetail.Far))
                    _blocks.Add(new Vector2Int(tile.x / BlockWidth, tile.y / BlockWidth));
                if (_chunks.ContainsKey(tile)) _levels[tile] = level;
                else _levels.Remove(tile);
                _pages.Begin(tile.y * _count + tile.x, animate);
                if (level >= ChunkDetail.Overview) Draw(tile, level);
                else if (level == ChunkDetail.Hidden && _chunks.TryGetValue(tile, out var hidden))
                    foreach (var id in hidden)
                    {
                        _pickIndex.Remove(id);
                        _pickBounds.Remove(id);
                    }
                _pages.End();
            }
            foreach (var block in _blocks)
            {
                _pages.Begin(~(block.y * _count + block.x), animate);
                for (int z = block.y * BlockWidth; z < (block.y + 1) * BlockWidth; z++)
                    for (int x = block.x * BlockWidth; x < (block.x + 1) * BlockWidth; x++)
                    {
                        var tile = new Vector2Int(x, z);
                        if (_levels.TryGetValue(tile, out var level) && level == ChunkDetail.Far) Draw(tile, level);
                    }
                _pages.End();
            }
            _dirty.Clear();
            _blocks.Clear();
            _pages.Tick(fadeDt);
            DrawScrapers();
            DrawWindRotors();
        }

        private void DrawScrapers()
        {
            foreach (var id in _scraperSites)
            {
                if (_construction.Active(id) || !_manager.TryGet(id, out var building) ||
                    _detailAtPosition(building.Position) != ChunkDetail.Full) continue;
                Vector3 origin = RoadRibbonRenderer.Vector(building.Position);
                Quaternion facing = Quaternion.Euler(0, building.YawRadians * Mathf.Rad2Deg, 0);
                for (int i = 0; BuildingMeshFactory.TryUtilityScraper(building.Model, building.Width, i, out var pivot, out float radius); i++)
                {
                    Quaternion rotation = Quaternion.Euler(0, Time.time * 4 + (id.Index % 9) * 37 + i * 103, 0);
                    var matrix = Matrix4x4.TRS(origin + facing * pivot, facing * rotation, new Vector3(radius, 1, 1));
                    Graphics.DrawMesh(_scraperMesh, matrix, _buildingMaterial, _layer);
                }
            }
        }

        private void DrawWindRotors()
        {
            foreach (var id in _windSites)
            {
                if (_construction.Active(id) || !_manager.TryGet(id, out var building)) continue;
                var detail = _detailAtPosition(building.Position);
                if (detail == ChunkDetail.Hidden || detail == ChunkDetail.Far) continue;
                Vector3 origin = RoadRibbonRenderer.Vector(building.Position);
                Quaternion facing = Quaternion.Euler(0, building.YawRadians * Mathf.Rad2Deg, 0);
                // Slightly faster spin on higher, windier hills plus per-turbine phase variation.
                float altitudeBoost = Mathf.Clamp(building.Position.Y * 0.4f, 0f, 18f);
                float speedDegPerSec = 48f + (id.Index % 5) * 5f + altitudeBoost;
                float angle = -(Time.time * speedDegPerSec + (id.Index % 17) * 21.17f);
                Quaternion spin = Quaternion.Euler(0f, 0f, angle);
                var matrix = Matrix4x4.TRS(origin + facing * BuildingMeshFactory.MetricWindHub, facing * spin, Vector3.one);
                Graphics.DrawMesh(_windRotorMesh, matrix, _buildingMaterial, _layer);
            }
        }

        internal void DrawFestivalStageLights()
        {
            if (_festivalStages.Count == 0 || (Time.unscaledTimeAsDouble * (140.0 / 60.0)) % 1.0 >= .42) return;
            foreach (var id in _festivalStages)
            {
                if (_construction.Active(id) || !_manager.TryGet(id, out var stage) || stage.Abandoned ||
                    _detailAtPosition(stage.Position) < ChunkDetail.Overview) continue;
                var facing = Quaternion.Euler(0f, stage.YawRadians * Mathf.Rad2Deg, 0f);
                var matrix = Matrix4x4.TRS(RoadRibbonRenderer.Vector(stage.Position), facing,
                    new Vector3(stage.Width, stage.Height, stage.Depth));
                Graphics.DrawMesh(_festivalLightsMesh, matrix, _buildingMaterial, _layer, null, 0, null, false, false);
            }
        }

        internal static RoadPoint Facing(BuildingEntity b) => new RoadPoint(Mathf.Sin(b.YawRadians), Mathf.Cos(b.YawRadians));

        private Vector3 FarmVertex(Vec2[] poly, List<int> triangles, int i, Vector3 origin)
        {
            var p = poly[triangles[i]];
            return new Vector3(p.X, _manager.Terrain.SampleHeight(p.X, p.Z) + .03f, p.Z) - origin;
        }

        private void Draw(Vector2Int tile, ChunkDetail level)
        {
            if (!_chunks.TryGetValue(tile, out var ids)) return;
            for (int idx = 0; idx < ids.Count; idx++)
            {
                var id = ids[idx];
                if (_construction.Active(id) || !_manager.TryGet(id, out var b)) continue;
                var origin = RoadRibbonRenderer.Vector(b.Position);
                BuildGeometry(b, origin, level);
                if (!UpdatePickBounds(id, origin)) continue;
                _pages.AppendModel(_local, origin);
            }
        }

        private bool UpdatePickBounds(EntityId id, Vector3 origin)
        {
            // Apron probes and refined vertices lie between the four emitted corners, which can extend past the lot.
            if (!_local.TryComputeLocalBounds(0, Vector3.zero, 0, float.NegativeInfinity,
                out var min, out var max, out _)) return false;
            var bounds = new Bounds();
            bounds.SetMinMax(min + origin, max + origin);
            _pickBounds[id] = bounds;
            var xz = new Bounds2D(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z).Expand(.001f);
            if (!_pickIndex.Update(id, xz)) _pickIndex.Insert(id, xz);
            return true;
        }

        // Keep only bounds across frames. On a tap, rebuild the few meshes the
        // ray crosses at their rendered LOD and use the closest visible surface.
        internal bool FindAlongRay(Ray ray, float reach, out BuildingEntity building, out float distance)
        {
            building = default;
            distance = reach;
            var from = ray.origin;
            var to = ray.GetPoint(reach);
            _pickIndex.QueryBounds(new Bounds2D(Mathf.Min(from.x, to.x), Mathf.Min(from.z, to.z),
                Mathf.Max(from.x, to.x), Mathf.Max(from.z, to.z)), _pickHits);
            foreach (var id in _pickHits)
            {
                if (!_pickBounds.TryGetValue(id, out var bounds) || !Intersects(ray, bounds, distance) ||
                    !_owners.TryGetValue(id, out var owner) || !_levels.TryGetValue(owner.Tile, out var level) ||
                    !_manager.TryGet(id, out var candidate)) continue;
                var origin = RoadRibbonRenderer.Vector(candidate.Position);
                BuildGeometry(candidate, origin, level);
                float hit = distance;
                if (!_local.TryPickSurface(new Ray(ray.origin - origin, ray.direction), ref hit) ||
                    (hit == distance && building.Id.IsValid && building.Id.CompareTo(id) < 0)) continue;
                distance = hit;
                building = candidate;
            }
            if (building.Id.IsValid) return true;
            return _manager.FindAlongRay(new Vec3(from.x, from.y, from.z),
                new Vec3(ray.direction.x, ray.direction.y, ray.direction.z), reach, out building, _isUnderConstruction);
        }

        private static bool Intersects(Ray ray, Bounds bounds, float reach)
        {
            var min = bounds.min;
            var max = bounds.max;
            float enter = 0f;
            return Clip(ray.origin.x, ray.direction.x, min.x, max.x) &&
                   Clip(ray.origin.y, ray.direction.y, min.y, max.y) &&
                   Clip(ray.origin.z, ray.direction.z, min.z, max.z);

            bool Clip(float origin, float direction, float low, float high)
            {
                if (Mathf.Abs(direction) < 1e-6f) return origin >= low && origin <= high;
                float a = (low - origin) / direction;
                float b = (high - origin) / direction;
                enter = Mathf.Max(enter, Mathf.Min(a, b));
                reach = Mathf.Min(reach, Mathf.Max(a, b));
                return enter <= reach;
            }
        }

        private void BuildGeometry(BuildingEntity b, Vector3 origin, ChunkDetail level)
        {
            _local.Clear();
            bool full = level == ChunkDetail.Full;
            // A pre-existing obstructed wing retains its identity and capacity. Show an open
            // loading apron until the conflict goes away, without writing to the save.
            if (_manager.ObstructsRail(b))
            {
                float x = b.Width * .48f, z = b.Depth * .48f;
                _local.AddFlatQuad(-x, -z, x, z, .10f, new Color32(94, 101, 105, 255));
                _local.AddFlatQuad(-x, z - .15f, x, z, .11f, new Color32(240, 184, 45, 255));
                _local.RotateHorizontal(0, Vector3.zero, Facing(b));
                return;
            }
            if (_manager.IsRuined(in b))
            {
                if (b.Collapsed)
                {
                    BuildLocal(_local, b, full);
                    _local.RotateHorizontal(0, Vector3.zero, Facing(b));
                }
                return;
            }
            if (b.CustomPolygon != null)
            {
                if (b.Type == CellType.FarmField)
                {
                    JunctionSolver.TriangulatePolygon(b.CustomPolygon, _triangles);
                    var farmColor = new Color32(153, 148, 77, 255);
                    for (int i = 0; i < _triangles.Count; i += 3)
                        _local.AddTriangle(
                            FarmVertex(b.CustomPolygon, _triangles, i, origin),
                            FarmVertex(b.CustomPolygon, _triangles, i + 1, origin),
                            FarmVertex(b.CustomPolygon, _triangles, i + 2, origin),
                            Vector3.up, farmColor);
                }
                else
                {
                    BuildFurnishedCustomPark(_local, b, origin, level);
                    _local.ConformToTerrain(_manager.Terrain, origin);
                }
                return;
            }
            if (b.Type != CellType.BuildingPart && BuildingRules.IsRailStation(b.Model))
            {
                BuildRailStation(_local, b, full, _city, _stationTrackEdges);
                if (b.UpgradeFlags != BuildingUpgradeFlags.None)
                    BuildingMeshFactory.AddInPlaceUpgrades(_local, b, full, 0, _local.TriangleCount);
                BakeBuildingFinish(_local, 0, b);
            }
            else BuildAtSite(_local, b, full, _manager, _neighbours, animateScrapers: full,
                roads: _manager.Roads, terrain: _manager.Terrain);

            _local.RotateHorizontal(0, Vector3.zero, Facing(b));
            Foundation(b, origin);
        }

        internal static BuildingVisual VisualOf(BuildingEntity b) =>
            new BuildingVisual
            {
                Type = b.Type,
                Model = b.Model,
                Level = b.Level,
                Height = b.Height,
                Style = (byte)(b.Style + 1),
                PlannedZoneDensity = b.OwnerParcel.IsValid ? (byte)(1 + (int)b.Density) : (byte)0,
                LotWidth = (byte)(b.Width / ZoneStripSystem.ZoneUnit),
                LotDepth = (byte)(b.Depth / ZoneStripSystem.ZoneUnit),
                HasUtilityModule = b.HasUtilityModule
            };

        internal static void BuildLocal(MeshBuilder mesh, BuildingEntity b, bool full, bool animateScrapers = false,
            bool includePlatformTails = true, RoadNetworkV2 roads = null, ContinuousHeightmap terrain = null) =>
            BuildAtSite(mesh, b, full, null, null, animateScrapers, includePlatformTails, roads, terrain);

        internal static void BuildAtSite(MeshBuilder mesh, BuildingEntity b, bool full, BuildingManagerV2 manager,
            List<EntityId> neighbours, bool animateScrapers = false, bool includePlatformTails = true,
            RoadNetworkV2 roads = null, ContinuousHeightmap terrain = null)
        {
            if (b.Collapsed)
            {
                var soot = new Color32(64, 60, 56, 255);
                var rubble = new Color32(102, 95, 87, 255);
                mesh.AddBox(new Vector3(0, .12f, 0), new Vector3(b.Width * .92f, .24f, b.Depth * .90f), soot, soot);
                for (int i = 0; i < (full ? 7 : 3); i++)
                {
                    float x = (i % 3 - 1) * b.Width * .23f;
                    float z = (i % 5 - 2) * b.Depth * .13f;
                    float h = .55f + (i % 3) * .42f;
                    mesh.AddBox(new Vector3(x, h * .5f, z), new Vector3(b.Width * .20f, h, b.Depth * .18f), rubble, soot);
                }
                return;
            }
            int startVertex = mesh.VertexCount;
            int startTriangle = mesh.TriangleCount;
            var site = manager != null && TubeSite.Applies(b.Model) ? new TubeSite(manager, neighbours, b) : default;
            if (manager != null && CampusCatalog.RoadsideStation(b))
                BuildRailStation(mesh, b, full, includePlatformTails: includePlatformTails, manager: manager);
            else BuildLocalGeometry(mesh, b, full, animateScrapers, includePlatformTails, site);
            if (b.UpgradeFlags != BuildingUpgradeFlags.None && b.Type != CellType.BuildingPart)
                BuildingMeshFactory.AddInPlaceUpgrades(mesh, b, full, startTriangle, mesh.TriangleCount);
            BakeBuildingFinish(mesh, startVertex, b);
            AppendRoadApron(mesh, b, roads, terrain: terrain);
        }

        internal static void AppendRoadApron(MeshBuilder mesh, in BuildingEntity building, RoadNetworkV2 roads = null,
            RoadEdge? plannedRoad = null, float plannedRoadLift = 0f, ContinuousHeightmap terrain = null)
        {
            if ((!building.Access.IsValid && !plannedRoad.HasValue) || building.Type is CellType.BuildingPart or CellType.FarmField ||
                building.CustomPolygon != null || BuildingRules.IsRailStation(building.Model) ||
                !(building.Width > 0f && building.Depth > 0f)) return;

            var b = building;
            var access = b.Access;
            float front = b.Depth * .5f;
            float sin = Mathf.Sin(b.YawRadians), cos = Mathf.Cos(b.YawRadians);
            var across = new Vec2(cos, -sin);
            var forward = across.PerpLeft;
            RoadEdge road = plannedRoad.GetValueOrDefault();
            bool hasRoad = plannedRoad.HasValue || (roads != null && roads.TryGetEdge(access.EdgeId, out road));
            mesh.SetFrame(Vector3.zero, 0);

            if (b.Model is BuildingModel.ParkingLot or BuildingModel.ParkingGarage &&
                ParkingGeometryV2.TryGetLocal(b.Model == BuildingModel.ParkingGarage, 0, out var parking, b.Width, b.Depth))
            {
                float threshold = b.Model == BuildingModel.ParkingGarage ? .10f : .064f;
                Add(parking.GateIn.X, threshold, 3.2f, driveway: true, projectGate: true);
                Add(parking.GateOut.X, threshold, 3.2f, driveway: true, projectGate: true);
            }
            else if (CampusCatalog.TryLayout(b, out var campus) && campus.ParkingSpots > 0)
            {
                float width = b.Model == BuildingModel.BusDepot ? 4.5f : 3.4f;
                float threshold = b.Model is BuildingModel.FireStationSmall or BuildingModel.Clinic or BuildingModel.PolicePost ? .126f : .12f;
                Add(CampusCatalog.GateLocalX(b.Width, campus.Entrance), threshold, width, driveway: true);
                if (campus.Exit.HasValue && campus.Exit.Value != campus.Entrance)
                    Add(CampusCatalog.GateLocalX(b.Width, campus.Exit.Value), threshold, width, driveway: true, projectGate: true);
            }
            else if (BuildingRules.IsVietnamIndustrial(b.Model))
            {
                Add(VietnamIndustrialLayout.GateLocalX(b.Width), .06f, 4.5f, driveway: true);
                if (IntegratedParkingLayout.TryCreate(b.Model, b.Width, b.Depth, out var industrialParking))
                    Add(industrialParking.GateIn.X, BuildingMeshFactory.IntegratedParkingSurfaceY, 3.2f, driveway: true, projectGate: true);
            }
            else if (IntegratedParkingLayout.TryCreate(b.Model, b.Width, b.Depth, out var integrated))
            {
                Add(integrated.GateIn.X, BuildingMeshFactory.IntegratedParkingSurfaceY, 3.2f, driveway: true);
            }
            else if (UsesMetricUtilityMesh(b))
            {
                Add(BuildingMeshFactory.MetricUtilityGateX(b.Model, b.Width), .12f, 4.5f, driveway: true);
            }
            else if (b.IsSmallIndustrialWorkshop)
            {
                Add(-.075f * b.Width, .025f, 3.2f, driveway: true);
            }
            else if (b.Type == CellType.Residential && b.Model != BuildingModel.TubeHouse && !BuildingRules.IsVietnamResidential(b.Model))
            {
                var entry = BuildingMeshFactory.LegacyResidentialEntry(b);
                Add(entry.X, BuildingMeshFactory.LegacyResidentialEntryY, 2f * entry.HalfWidth, driveway: false);
            }
            else if (b.Model is BuildingModel.PrimarySchool or BuildingModel.HighSchool or BuildingModel.University)
            {
                float height = BuildingVisual.BaseHeight + BuildingMeshFactory.SchoolMainPathY *
                    BuildingManagerV2.CatalogHeightScale(b.Model, b.Type);
                Add(0f, height, 2.8f, driveway: false);
            }
            else if (b.Model == BuildingModel.TubeHouse)
            {
                var entry = BuildingMeshFactory.TubeHouseEntry(b.Width, b.Depth, b.Style);
                Add(entry.X, BuildingMeshFactory.TubeHouseFrontageY, 2f * entry.HalfWidth, driveway: false);
            }
            else
            {
                Add(0f, .055f, 2.2f, driveway: false);
            }

            void Add(float x, float thresholdY, float width, bool driveway, bool projectGate = false)
            {
                float half = Mathf.Min(width * .5f, b.Width * .5f - Mathf.Abs(x));
                if (half <= .05f) return;
                var end = access.RoadPoint;
                var normal = new Vec2(access.OutwardNormal.X, access.OutwardNormal.Z).Normalized;
                float grade = 0f;
                float surfaceLift = .015f;
                if (hasRoad)
                {
                    if (b.Model == BuildingModel.TubeHouse)
                        surfaceLift = (RoadProfile.Get(road).SidewalkWidth > 0f
                            ? RoadRibbonRenderer.SidewalkSurfaceLift : RoadRibbonRenderer.Lift) + plannedRoadLift;
                    float t = road.Curve.ParameterAtDistance(access.Distance);
                    if (projectGate && access.Side is -1 or 1)
                    {
                        Vec2 gate = new Vec2(b.Position.X, b.Position.Z) + across * x + forward * front;
                        road.Curve.ClosestPoint(gate, out t, out _);
                        var center = road.Curve.Evaluate(t);
                        var direction = road.Curve.Tangent(t);
                        normal = new Vec2(direction.X, direction.Z).Normalized.PerpRight * access.Side;
                        var offset = normal * RoadProfile.Get(road).HalfWidth;
                        end = new Vec3(center.X + offset.X, center.Y, center.Z + offset.Z);
                    }
                    var tangent = road.Curve.Tangent(t);
                    var planar = new Vec2(tangent.X, tangent.Z);
                    if (planar.LengthSq > 1e-8f)
                        grade = tangent.Y / planar.Length * (Vec2.Dot(planar, across) < 0f ? -1f : 1f);
                }
                else if (projectGate && normal.LengthSq > 0f)
                {
                    Vec2 gate = new Vec2(b.Position.X, b.Position.Z) + across * x + forward * front;
                    var along = normal.PerpLeft;
                    var projected = along * Vec2.Dot(gate - new Vec2(end.X, end.Z), along);
                    end += new Vec3(projected.X, 0f, projected.Z);
                }

                var delta = new Vec2(end.X - b.Position.X, end.Z - b.Position.Z);
                var curb = new Vector3(Vec2.Dot(delta, across), end.Y - b.Position.Y + surfaceLift, Vec2.Dot(delta, forward));
                if (!float.IsFinite(curb.sqrMagnitude)) return;
                // Parcels against the sidewalk need a small overlap to close the threshold seam.
                float rise = curb.z - front;
                if (rise < -.15f) return;
                float throat = rise < .04f ? Mathf.Min(front, curb.z) - .14f : front;
                var start = new Vector3(x, thresholdY + (throat < front ? .004f : 0f), throat);
                float gap = curb.z - throat;
                var curbRight = normal.LengthSq > 0f ? normal.PerpLeft : across;
                if (Vec2.Dot(curbRight, across) < 0f) curbRight *= -1f;
                // Do not let a skewed corner of a wide driveway fold into the building's frontage.
                float curbDepth = Mathf.Clamp(Vec2.Dot(curbRight, forward) * half, -gap * .95f, gap * .95f);
                var startSide = Vector3.right * half;
                var curbSide = new Vector3(Vec2.Dot(curbRight, across) * half, half * grade, curbDepth);
                bool followsTerrain = b.Model == BuildingModel.TubeHouse && hasRoad && terrain != null &&
                    road.Elevation == RoadElevationMode.Ground;
                if (driveway)
                {
                    float inner = 1f - Mathf.Min(.12f, half * .2f) / half;
                    Strip(-1f, -inner, ApronEdge);
                    Strip(-inner, inner, ApronAsphalt);
                    Strip(inner, 1f, ApronEdge);
                }
                else if (followsTerrain)
                {
                    float reach = gap + Mathf.Abs(curbDepth);
                    float spacing = Mathf.Max(.5f, terrain.VertexSpacing * .5f);
                    int rows = Mathf.Max(2, Mathf.CeilToInt(reach / spacing));
                    int columns = Mathf.Max(2, Mathf.CeilToInt(width / spacing));
                    while (true)
                    {
                        // Refine a shared grid along both axes to keep neighbouring cells joined.
                        // shortcut: probes stop at 20 cm; use terrain triangles if finer surface conformity is needed.
                        bool checkWidth = width / columns > .20f, checkLength = reach / rows > .20f;
                        bool refineWidth = false, refineLength = false;
                        if (checkWidth || checkLength)
                        {
                            for (int row = 0; row < rows; row++)
                            for (int col = 0; col < columns; col++)
                            {
                                float x0 = Side(col), x1 = Side(col + 1), xMid = (x0 + x1) * .5f;
                                float t0 = (float)row / rows, t1 = (float)(row + 1) / rows, tMid = (t0 + t1) * .5f;
                                float nearLeft = GroundPoint(x0, t0).y, nearRight = GroundPoint(x1, t0).y;
                                float farRight = GroundPoint(x1, t1).y, farLeft = GroundPoint(x0, t1).y;
                                bool centreRise = CutsRise(xMid, tMid, nearLeft, farRight);
                                refineWidth |= checkWidth &&
                                    (centreRise || CutsRise(xMid, t0, nearLeft, nearRight) || CutsRise(xMid, t1, farLeft, farRight));
                                refineLength |= checkLength &&
                                    (centreRise || CutsRise(x0, tMid, nearLeft, farLeft) || CutsRise(x1, tMid, nearRight, farRight));
                            }
                        }
                        if (!refineWidth && !refineLength) break;
                        if (refineWidth) columns *= 2;
                        if (refineLength) rows *= 2;
                    }

                    for (int row = 0; row < rows; row++)
                    for (int col = 0; col < columns; col++)
                    {
                        float x0 = Side(col), x1 = Side(col + 1);
                        float t0 = (float)row / rows, t1 = (float)(row + 1) / rows;
                        mesh.AddQuad(GroundPoint(x0, t0), GroundPoint(x1, t0), GroundPoint(x1, t1), GroundPoint(x0, t1),
                            Vector3.up, ApronConcrete);
                    }

                    float Side(int col) => 2f * col / columns - 1f;
                    bool CutsRise(float side, float t, float first, float second) =>
                        GroundPoint(side, t).y - (first + second) * .5f > .02f;
                }
                else Strip(-1f, 1f, ApronConcrete);

                void Strip(float left, float right, Color32 color) => mesh.AddQuad(start + startSide * left,
                    start + startSide * right, curb + curbSide * right, curb + curbSide * left, Vector3.up, color);

                Vector3 GroundPoint(float side, float t)
                {
                    var point = Vector3.Lerp(start + startSide * side, curb + curbSide * side, t);
                    if (t == 0f) return point;
                    var world = new Vec2(b.Position.X, b.Position.Z) + across * point.x + forward * point.z;
                    float clearance = Mathf.Lerp(thresholdY, surfaceLift, t);
                    point.y = Mathf.Max(point.y, terrain.SampleHeight(world.X, world.Z) - b.Position.Y + clearance);
                    return point;
                }
            }
        }

        private static readonly Color32 ApronConcrete = new Color32(176, 171, 158, 255);
        private static readonly Color32 ApronAsphalt = new Color32(79, 81, 82, 255);
        private static readonly Color32 ApronEdge = new Color32(160, 157, 145, 255);

        internal static bool UsesMetricUtilityMesh(in BuildingEntity b)
        {
            if (b.Type == CellType.BuildingPart || BuildingCatalog.MetricUtilityHeight(b.Model) <= 0) return false;
            if (BuildingCatalog.IsStarterSewage(b.Model, b.Width, b.Depth)) return true;
            var footprint = BuildingCatalog.Footprint(b.Model);
            // Existing saves keep their original parcel and the mesh that fits it.
            return b.Width >= footprint.Width * ZoneStripSystem.ZoneUnit &&
                b.Depth >= footprint.Depth * ZoneStripSystem.ZoneUnit;
        }

        private static void BuildLocalGeometry(MeshBuilder mesh, BuildingEntity b, bool full, bool animateScrapers,
            bool includePlatformTails, TubeSite site)
        {
            if (b.IsSmallIndustrialWorkshop)
            {
                BuildingMeshFactory.BuildSmallIndustrial(mesh, b, full);
                return;
            }
            var cell = VisualOf(b);
            if (b.Type == CellType.BuildingPart && b.ExtensionKind != BuildingExtensionKind.None)
            {
                BuildingMeshFactory.CampusAnnex(mesh, b, full);
                return;
            }
            if (UsesMetricUtilityMesh(b))
            {
                BuildingMeshFactory.BuildMetricUtility(mesh, b.Model, b.Width, b.Depth, full, b.HasUtilityModule, animateScrapers);
                return;
            }
            if (b.Model == BuildingModel.BusDepot && CampusCatalog.HasMetricBusYard(b))
            {
                BuildingMeshFactory.BuildMetricBusDepot(mesh, full);
                return;
            }
            if (b.Type == CellType.School)
            {
                if (b.ParentBuildingId.IsValid)
                    BuildingMeshFactory.BuildSchoolWing(mesh, cell, Vector3.zero, 0, b.SlotName, b.Width, b.Depth, full);
                else
                    BuildingMeshFactory.BuildSchoolCampus(mesh, cell, Vector3.zero, 0, b.Width, b.Depth, full);
                return;
            }
            bool campusModel = CampusCatalog.TryLayout(b, out var campus) && !BuildingRules.IsRailStation(b.Model);
            if (campusModel) BuildingMeshFactory.CampusYard(mesh, b, campus, full);
            int first = mesh.VertexCount;
            if (BuildingRules.IsRailStation(b.Model))
            {
                BuildRailStation(mesh, b, full, includePlatformTails: includePlatformTails);
                return;
            }
            if (b.Model == BuildingModel.ParkingLot)
            {
                BuildingMeshFactory.BuildParkingLot(mesh, b.Width, b.Depth, full);
                return;
            }
            var siteSize = BuildingManagerV2.ExpandedSite(b.Model);
            if (siteSize.Width > 0 && b.Width == siteSize.Width && b.Depth == siteSize.Depth &&
                b.CustomPolygon == null && !b.ParentBuildingId.IsValid)
            {
                BuildingMeshFactory.BuildMetricSite(mesh, b.Model, b.Width, b.Depth, full);
                return;
            }
            bool culturalVenue = ParkCatalog.IsCulturalVenue(b.Model);
            if (ParkCatalog.HasExpandedFootprint(b.Model) || culturalVenue)
            {
                var footprint = BuildingCatalog.Footprint(b.Model);
                // Saved compact lots still use their original meshes.
                if (b.Width >= footprint.Width * ZoneStripSystem.ZoneUnit &&
                    b.Depth >= footprint.Depth * ZoneStripSystem.ZoneUnit)
                {
                    if (culturalVenue)
                        BuildingMeshFactory.BuildMetricCulturalVenue(mesh, b.Model, b.Width, b.Depth, full);
                    else
                        BuildingMeshFactory.BuildMetricPark(mesh, b.Model, b.Width, b.Depth, full);
                    return;
                }
            }
            if (b.Model == BuildingModel.FestivalStage)
            {
                BuildingMeshFactory.BuildFestivalStage(mesh, new Vector3(b.Width, b.Height, b.Depth), full);
                return;
            }
            if (b.Model == BuildingModel.ParkingGarage)
            {
                BuildingMeshFactory.BuildParkingGarage(mesh, b.Width, b.Depth, b.Height, full);
                return;
            }
            if (b.Model == BuildingModel.Cemetery)
            {
                BuildingMeshFactory.BuildCemetery(mesh, b.Width, b.Depth, full);
                return;
            }
            if (b.Model == BuildingModel.Crematorium)
            {
                BuildingMeshFactory.BuildCrematorium(mesh, b.Width, b.Depth, full);
                return;
            }
            if (b.Model == BuildingModel.RegionalAirport)
            {
                BuildingMeshFactory.BuildRegionalAirport(mesh, b.Width, b.Depth, full);
                return;
            }
            if (BuildingRules.IsUniqueLandmark(b.Model))
            {
                BuildingMeshFactory.BuildUniqueLandmark(mesh, b.Model, b.Width, b.Depth, b.Height, full);
                return;
            }
            if (b.Model == BuildingModel.EmergencyShelter)
            {
                BuildingMeshFactory.BuildEmergencyShelter(mesh, b.Width, b.Depth, b.Height, full);
                return;
            }
            if (b.Model == BuildingModel.TubeHouse)
            {
                BuildingMeshFactory.BuildResidentialTubeMesh(mesh, b.Width, b.Depth, b.Style, Vector3.zero, full, b.Level,
                    standalone: true, site: site);
                return;
            }
            if (BuildingRules.IsVietnamIndustrial(b.Model))
            {
                BuildingMeshFactory.BuildVietnamIndustrial(mesh, b.Model, b.Width, b.Depth, b.Height, full);
                return;
            }
            if (b.Model is BuildingModel.Market or BuildingModel.NightMarket)
            {
                mesh.SetFrame(Vector3.zero, 0);
                BuildingMeshFactory.BuildTradingHall(mesh, b, full);
                return;
            }
            if (b.Model == BuildingModel.Office && b.Width >= 16f && b.Depth >= 20f)
            {
                BuildingMeshFactory.BuildOfficeBlock(mesh, b, full);
                return;
            }
            if (BuildingRules.IsVietnamCommercial(b.Model))
            {
                BuildingMeshFactory.BuildVietnamCommercial(mesh, b.Model, b.Width, b.Depth, b.Height, full, b.Level);
                return;
            }
            if (BuildingRules.IsVietnamResidential(b.Model))
            {
                BuildingMeshFactory.BuildVietnamResidential(mesh, b.Model, b.Width, b.Depth, b.Height, b.Style, full, b.Level, site);
                return;
            }
            if (b.Type == CellType.Residential)
            {
                BuildingMeshFactory.BuildLegacyResidentialMesh(mesh, b, full);
                return;
            }
            int style = BuildingStyleCatalog.Applies(cell) ? b.Style : -1;
            if (cell.IsZoneLot && b.OwnerParcel.IsValid)
            {
                BuildingMeshFactory.BuildZoneLot(mesh, cell, b.Style, Vector3.zero, ZoneStripSystem.ZoneUnit, full, metres: true);
                float originalDepth = (cell.LotWidth == 1 && cell.LotDepth == 2 && b.Type == CellType.Residential ? 2 : cell.LotWidth)
                    * ZoneStripSystem.ZoneUnit;
                if (originalDepth != b.Depth)
                    mesh.ScaleVertices(first, Vector3.zero, new Vector3(1, 1, b.Depth / originalDepth));
                return;
            }

            float verticalScale = BuildingManagerV2.CatalogHeightScale(b.Model, b.Type);
            if (style >= 0)
            {
                // The compact meshes take a height in their original design units.
                cell.Height = b.Type switch
                {
                    CellType.Residential when b.Density == Density.Low => style == 0 ? 2 * BuildingManagerV2.ResidentialStorey / .60f : b.Height / .65f,
                    CellType.Residential => b.Height / (b.Density == Density.High ? .92f : .82f),
                    CellType.Commercial when b.Density == Density.Low => b.Height / (.72f * .78f),
                    CellType.Commercial => b.Height / .91f,
                    _ => b.Height / .76f
                };
                mesh.SetFrame(Vector3.up * BuildingVisual.BaseHeight, 0);
                BuildingStyleMeshes.Build(mesh, cell, b.Density, style, full);
                mesh.ScaleVertices(first, Vector3.zero, new Vector3(b.Width / 4, 1, b.Depth / 4));
                return;
            }
            cell.Height /= verticalScale;
            float width = b.Width, depth = b.Depth;
            if (BuildingRules.IsMarinePort(b.Model))
                BuildingMeshFactory.BuildMarinePort(mesh, b.Model, Vector3.zero, 2, 4, full, -b.Position.Y);
            else if (BuildingRules.IsFarm(b.Model) || BuildingRules.IsFarmFreightBuilding(b.Model) || b.Model == BuildingModel.ForestryDepot)
                BuildingMeshFactory.BuildFarmBuilding(mesh, b.Model, Vector3.zero, 0, full);
            else if (full)
                BuildingMeshFactory.Build(mesh, 0, 0, cell, 0, Vector3.zero);
            else
                BuildingMeshFactory.BuildOverview(mesh, cell, 0, Vector3.zero);

            if (b.Model == BuildingModel.ForestryDepot) width = depth = 4;
            if (BuildingRules.IsZoneBuildingType(b.Type) || ServiceCatalog.HasHelipad(b.Model) ||
                b.Type == CellType.PowerPlant || b.Model is BuildingModel.Clinic or BuildingModel.PolicePost or
                    BuildingModel.FireStationSmall or BuildingModel.LargeWaterPump or BuildingModel.WastewaterWorks)
                width = depth = 4;
            if (campusModel && !BuildingRules.IsMarinePort(b.Model))
            {
                width = depth = BuildingRules.IsFarmFreightBuilding(b.Model) ? 8 : 4;
                mesh.ScaleVertices(first, Vector3.zero, new Vector3(.9f, 1, .68f));
            }
            if (width != b.Width || depth != b.Depth || verticalScale != 1)
                mesh.ScaleVertices(first, Vector3.up * BuildingVisual.BaseHeight,
                    new Vector3(b.Width / width, verticalScale, b.Depth / depth));
            if (campusModel && !BuildingRules.IsMarinePort(b.Model))
                mesh.OffsetVertices(first, new Vector3(0, .16f, -b.Depth * .14f));
            if (campusModel && campus.RoofUpgrade == CampusRoof.Helipad && b.RoofUpgraded)
                BuildingMeshFactory.CampusRoofDeck(mesh, b, full);
        }

        private static void BuildRailStation(MeshBuilder mesh, in BuildingEntity b, bool full,
            RestoredCityV2 city = null, List<EntityId> edges = null, bool includePlatformTails = true, BuildingManagerV2 manager = null)
        {
            var axis = new Vec2(Mathf.Cos(b.YawRadians), -Mathf.Sin(b.YawRadians));
            var across = axis.PerpLeft;
            var center = new Vec2(b.Position.X, b.Position.Z);
            var road = new Vec2(b.Access.RoadPoint.X, b.Access.RoadPoint.Z) - center;
            var gate = b.Access.IsValid ? CampusCatalog.GatePoint(b.Footprint, CampusGate.Middle) - center :
                across * (b.Depth * .5f);
            float gateX = Vec2.Dot(gate, axis);
            float side = Vec2.Dot(gate, across) < 0f ? -1f : 1f;
            float trackA = 0f, trackB = float.NaN, heightA = .07f, heightB = .07f;
            float width = b.Width, depth = b.Depth, gateZ = float.NaN;
            var railAxis = axis;
            float platformOffset = b.RailPlatformOffset;
            bool roadside = CampusCatalog.RoadsideStation(b);
            if (roadside && (manager ?? city?.Buildings) is BuildingManagerV2 owner)
                owner.RoadsideBoardingTrack(b, out trackA, out heightA);
            else if (city != null && city.TryGetRailPlatformNodes(b.Id, out var primary, out var alternate))
            {
                var position = new Vec2(primary.Position.X, primary.Position.Z);
                var offset = default(Vec2);
                city.Rails.QueryRails(new Bounds2D(position.X - .1f, position.Z - .1f,
                    position.X + .1f, position.Z + .1f), edges);
                float bestAlignment = -1f;
                foreach (var edgeId in edges)
                {
                    if (!city.Rails.TryGetEdge(edgeId, out var edge)) continue;
                    if (edge.Start != primary.Id && edge.End != primary.Id) continue;
                    bool start = edge.Start == primary.Id;
                    var tangent = edge.Curve.Tangent(start ? 0f : 1f);
                    var planar = new Vec2(tangent.X, tangent.Z);
                    if (planar.LengthSq < 1e-8f) continue;
                    var tangentXZ = planar.Normalized;
                    float alignment = Vec2.Dot(tangentXZ, axis);
                    float score = Mathf.Abs(alignment);
                    if (score < bestAlignment || (score == bestAlignment && offset.LengthSq > 0)) continue;
                    bestAlignment = score;
                    railAxis = tangentXZ * (alignment < 0f ? -1f : 1f);
                    offset = edge.IsDoubleTrack && !alternate.Id.IsValid ? city.Rails.ParallelTrackOffset(edge, start) : default;
                }

                var railAcross = railAxis.PerpLeft;
                if (b.UpgradeStop.IsValid) platformOffset += Vec2.Dot(position - center, railAxis);
                trackA = Vec2.Dot(position - center, railAcross);
                heightA = primary.Position.Y - b.Position.Y;
                if (alternate.Id.IsValid)
                {
                    trackB = Vec2.Dot(new Vec2(alternate.Position.X, alternate.Position.Z) - center, railAcross);
                    heightB = alternate.Position.Y - b.Position.Y;
                }
                else if (offset.LengthSq > 0f)
                {
                    trackB = trackA + Vec2.Dot(offset, railAcross);
                    heightB = heightA;
                }

                if (Mathf.Abs(Vec2.Cross(axis, railAxis)) > .001f)
                {
                    float parallel = Mathf.Abs(Vec2.Dot(axis, railAxis));
                    float perpendicular = Mathf.Abs(Vec2.Cross(axis, railAxis));
                    width = Mathf.Min(b.Width / Mathf.Max(parallel, .001f), b.Depth / perpendicular);
                    depth = Mathf.Min(b.Width / perpendicular, b.Depth / Mathf.Max(parallel, .001f));
                    gateX = Vec2.Dot(gate, railAxis);
                    gateZ = Vec2.Dot(gate, railAcross);
                    side = gateZ < trackA ? -1f : 1f;
                }
            }
            int first = mesh.VertexCount;
            BuildingMeshFactory.BuildMetricRailStation(mesh, b.Model, width, depth, full,
                b.FreightStation, gateX, side, trackA, trackB, heightA, heightB, gateZ, includePlatformTails, platformOffset);
            if (!float.IsNaN(gateZ))
                mesh.RotateHorizontal(first, Vector3.zero, new RoadPoint(-Vec2.Dot(railAxis, across), Vec2.Dot(railAxis, axis)));
            if (b.Access.IsValid && Vec2.DistanceSq(gate, road) > .0025f)
            {
                float half = roadside ? 2.2f : b.Model == BuildingModel.LargeRailStation ? 1.55f : 1.12f;
                var curbNormal = new Vec2(b.Access.OutwardNormal.X, b.Access.OutwardNormal.Z).PerpLeft;
                // Keep the threshold and curb edges square to their own source geometry.
                if (Vec2.Dot(curbNormal, axis) < 0f) curbNormal *= -1f;
                Vector3 gatePoint = new Vector3(Vec2.Dot(gate, axis), roadside ? .14f : .092f, Vec2.Dot(gate, across));
                Vector3 curbPoint = new Vector3(Vec2.Dot(road, axis), b.Access.RoadPoint.Y - b.Position.Y + (roadside ? RoadRibbonRenderer.SidewalkSurfaceLift : .013f),
                    Vec2.Dot(road, across));
                Vector3 alongCurb = new Vector3(Vec2.Dot(curbNormal, axis), 0f, Vec2.Dot(curbNormal, across)) * half;
                mesh.AddQuad(gatePoint - Vector3.right * half, gatePoint + Vector3.right * half,
                    curbPoint + alongCurb, curbPoint - alongCurb, Vector3.up, new Color32(205, 205, 195, 255));
            }
        }

        private static void BakeBuildingFinish(MeshBuilder mesh, int startVertex, BuildingEntity b)
        {
            int endVertex = mesh.VertexCount;
            if (endVertex <= startVertex) return;

            float minY = float.PositiveInfinity;
            for (int i = startVertex; i < endVertex; i++)
            {
                float y = mesh.VertexAt(i).y;
                if (y < minY) minY = y;
            }
            if (float.IsPositiveInfinity(minY)) return;

            uint h1 = HashUInt((uint)b.Id.Index * 747796405u + 2891336453u);
            uint h2 = HashUInt(h1 ^ 0x9E3779B9u);
            float rTemp = (h1 & 0xFFFFu) * (1f / 65535f);
            float rVal = (h2 & 0xFFFFu) * (1f / 65535f);
            float roofBright = Mathf.Lerp(0.95f, 1.05f, rVal);
            float roofR = Mathf.Lerp(0.94f, 1.06f, rTemp) * roofBright;
            float roofG = Mathf.Lerp(0.97f, 0.99f, rTemp) * roofBright;
            float roofB = Mathf.Lerp(1.04f, 0.93f, rTemp) * roofBright;

            for (int i = startVertex; i < endVertex; i++)
            {
                Color32 c = mesh.VertexColorAt(i);
                if (c.a < 8) continue;

                float mulR = 1f, mulG = 1f, mulB = 1f;
                float localY = mesh.VertexAt(i).y - minY;
                if (localY < 2.5f)
                {
                    float nearBase = SmoothStep(0f, 0.45f, localY);
                    float tallFade = SmoothStep(0f, 2.5f, localY);
                    float rawAo = 1f - 0.22f * (1f - nearBase) - 0.10f * (1f - tallFade);
                    float wallMask = 1f - Mathf.Clamp01(Mathf.Abs(mesh.NormalAt(i).y));
                    float ao = Mathf.Lerp(1f - (1f - rawAo) * 0.4f, rawAo, wallMask);
                    mulR *= ao;
                    mulG *= ao;
                    mulB *= ao;
                }

                if (mesh.SurfaceAt(i) == BuildingSurface.Roof)
                {
                    mulR *= roofR;
                    mulG *= roofG;
                    mulB *= roofB;
                }

                if (mulR != 1f || mulG != 1f || mulB != 1f)
                {
                    c.r = (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * mulR), 0, 255);
                    c.g = (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * mulG), 0, 255);
                    c.b = (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * mulB), 0, 255);
                    mesh.SetVertexColor(i, c);
                }
            }
        }

        private static uint HashUInt(uint x)
        {
            x ^= x >> 16;
            x *= 0x7FEB352Du;
            x ^= x >> 15;
            x *= 0x846CA68Bu;
            x ^= x >> 16;
            return x;
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private void BuildFurnishedCustomPark(MeshBuilder mesh, in BuildingEntity b, Vector3 origin, ChunkDetail level)
        {
            var poly = b.CustomPolygon;
            if (poly == null || poly.Length < 3) return;
            bool isPlaza = b.Model == BuildingModel.Plaza;
            const float surfaceY = 0.03f;
            var baseColor = isPlaza ? new Color32(176, 170, 158, 255) : new Color32(99, 154, 83, 255);
            var curbTop = new Color32(186, 183, 174, 255);
            var curbSide = new Color32(138, 136, 130, 255);
            var pathColor = isPlaza ? new Color32(192, 186, 173, 255) : new Color32(180, 174, 160, 255);
            var hubTrim = new Color32(162, 157, 146, 255);
            var benchStone = new Color32(166, 163, 154, 255);

            // 1. Base triangulated polygon surface.
            JunctionSolver.TriangulatePolygon(poly, _triangles);
            for (int i = 0; i < _triangles.Count; i += 3)
            {
                var p0 = poly[_triangles[i]];
                var p1 = poly[_triangles[i + 1]];
                var p2 = poly[_triangles[i + 2]];
                mesh.AddTriangle(
                    new Vector3(p0.X - origin.x, surfaceY, p0.Z - origin.z),
                    new Vector3(p1.X - origin.x, surfaceY, p1.Z - origin.z),
                    new Vector3(p2.X - origin.x, surfaceY, p2.Z - origin.z),
                    Vector3.up, baseColor);
            }

            // 2. Raised stone curb border around perimeter.
            float signedArea2 = 0f;
            for (int i = 0; i < poly.Length; i++)
            {
                var a = poly[i];
                var c = poly[(i + 1) % poly.Length];
                signedArea2 += a.X * c.Z - c.X * a.Z;
            }
            float inwardSign = signedArea2 >= 0f ? 1f : -1f;
            const float curbW = 0.34f;
            const float curbH = 0.14f;
            for (int i = 0; i < poly.Length; i++)
            {
                var a = poly[i];
                var c = poly[(i + 1) % poly.Length];
                var d = c - a;
                float len = d.Length;
                if (len < 0.1f) continue;
                var dir = d / len;
                var inN = new Vec2(-dir.Z * inwardSign, dir.X * inwardSign);
                var outN3 = new Vector3(-inN.X, 0f, -inN.Z);
                var inN3 = new Vector3(inN.X, 0f, inN.Z);

                var oaBot = new Vector3(a.X - origin.x, surfaceY - 0.04f, a.Z - origin.z);
                var ocBot = new Vector3(c.X - origin.x, surfaceY - 0.04f, c.Z - origin.z);
                var oaTop = new Vector3(a.X - origin.x, surfaceY + curbH, a.Z - origin.z);
                var ocTop = new Vector3(c.X - origin.x, surfaceY + curbH, c.Z - origin.z);
                var iaTop = oaTop + inN3 * curbW;
                var icTop = ocTop + inN3 * curbW;
                var iaBot = new Vector3(iaTop.x, surfaceY, iaTop.z);
                var icBot = new Vector3(icTop.x, surfaceY, icTop.z);

                mesh.AddQuad(oaBot, ocBot, ocTop, oaTop, outN3, curbSide);
                mesh.AddQuad(oaTop, ocTop, icTop, iaTop, Vector3.up, curbTop);
                mesh.AddQuad(icTop, ocBot == icBot ? icBot : icBot, iaBot, iaTop, inN3, curbSide);
            }

            if (level == ChunkDetail.Far) return;

            // 3. Interior hub + pedestrian walking paths from road-adjacent edge(s).
            ComputeCustomParkLayout(b, out Vec2 hub, out float hubRadius, _parkPathEntries);
            float pathHalfW = isPlaza ? 1.30f : 1.00f;
            float pathY = surfaceY + 0.042f;
            float hubY = surfaceY + 0.048f;

            // Central octagonal plaza hub.
            const int hubSegs = 8;
            var hubCenter3 = new Vector3(hub.X - origin.x, hubY, hub.Z - origin.z);
            for (int i = 0; i < hubSegs; i++)
            {
                float a0 = i * (Mathf.PI * 2f / hubSegs);
                float a1 = (i + 1) * (Mathf.PI * 2f / hubSegs);
                var v0 = hubCenter3 + new Vector3(Mathf.Cos(a0) * hubRadius, 0f, Mathf.Sin(a0) * hubRadius);
                var v1 = hubCenter3 + new Vector3(Mathf.Cos(a1) * hubRadius, 0f, Mathf.Sin(a1) * hubRadius);
                mesh.AddTriangle(hubCenter3, v1, v0, Vector3.up, pathColor);
            }
            if (hubRadius >= 2.2f)
            {
                float innerR = hubRadius * 0.34f;
                var plinthPos = new Vector3(hub.X - origin.x, hubY + 0.02f, hub.Z - origin.z);
                mesh.AddCylinder(plinthPos, innerR, innerR * 0.94f, 0.24f, 8, hubTrim, true, curbTop);
                if (isPlaza)
                    BuildingMeshFactory.AddFlowerbed(mesh, plinthPos + Vector3.up * 0.22f, innerR * 1.15f, innerR * 1.15f, HashUInt((uint)(b.Id.Index * 97 + 13)));
                else if (level == ChunkDetail.Full)
                    TreeMeshFactory.AddPlanterShrub(mesh, plinthPos + Vector3.up * 0.22f, innerR * 1.1f, HashUInt((uint)(b.Id.Index * 71 + 7)));
            }

            // Walking paths from each road-adjacent entry point into the hub.
            for (int e = 0; e < _parkPathEntries.Count; e++)
            {
                var entry = _parkPathEntries[e];
                var d = hub - entry;
                float len = d.Length;
                if (len < 1.0f) continue;
                var dir = d / len;
                var perp = dir.PerpRight;
                // Trim path start slightly inward past the curb.
                var pStart = entry + dir * 0.35f;
                var pEnd = hub;
                var q0 = new Vector3(pStart.X - perp.X * pathHalfW - origin.x, pathY, pStart.Z - perp.Z * pathHalfW - origin.z);
                var q1 = new Vector3(pEnd.X - perp.X * pathHalfW - origin.x, pathY, pEnd.Z - perp.Z * pathHalfW - origin.z);
                var q2 = new Vector3(pEnd.X + perp.X * pathHalfW - origin.x, pathY, pEnd.Z + perp.Z * pathHalfW - origin.z);
                var q3 = new Vector3(pStart.X + perp.X * pathHalfW - origin.x, pathY, pStart.Z + perp.Z * pathHalfW - origin.z);
                mesh.AddQuad(q0, q1, q2, q3, Vector3.up, pathColor);
            }

            // 4. Park lampposts (3D poles matching the night glow registered in StreetlightGlowRendererV2).
            CollectCustomParkLamps(b, _parkLamps);
            var lampIron = new Color32(58, 64, 70, 255);
            var lampLens = new Color32(248, 224, 168, 255);
            for (int i = 0; i < _parkLamps.Count; i++)
            {
                var lamp = _parkLamps[i];
                var foot = new Vector3(lamp.GroundCenter.x - origin.x, surfaceY, lamp.GroundCenter.z - origin.z);
                float poleH = Mathf.Max(2.6f, lamp.HeadPosition.y - origin.y - surfaceY);
                mesh.AddCylinder(foot, 0.085f, 0.055f, poleH, 5, lampIron, true, lampIron);
                var head = foot + Vector3.up * poleH;
                mesh.AddBox(head + Vector3.up * 0.08f, new Vector3(0.36f, 0.10f, 0.36f), lampIron, lampIron);
                mesh.AddBox(head - Vector3.up * 0.06f, new Vector3(0.28f, 0.20f, 0.28f), lampLens, lampLens);
            }

            // 5. Park benches around the hub and along walking paths (Full LOD).
            if (level == ChunkDetail.Full)
            {
                int hubBenches = hubRadius >= 2.8f ? 4 : 2;
                for (int i = 0; i < hubBenches; i++)
                {
                    float a = i * (Mathf.PI * 2f / hubBenches) + 0.42f;
                    var bp = new Vec2(hub.X + Mathf.Cos(a) * (hubRadius + 0.55f), hub.Z + Mathf.Sin(a) * (hubRadius + 0.55f));
                    if (!IsClearInsidePark(bp, poly, 1.2f, hub, 0f, _parkPathEntries, pathHalfW + 0.35f, checkHub: false))
                        continue;
                    float yaw = Mathf.Atan2(hub.X - bp.X, hub.Z - bp.Z);
                    BuildingMeshFactory.AddParkBench(mesh, new Vector3(bp.X - origin.x, surfaceY, bp.Z - origin.z), yaw, benchStone);
                }

                for (int e = 0; e < _parkPathEntries.Count; e++)
                {
                    var entry = _parkPathEntries[e];
                    var d = hub - entry;
                    float len = d.Length;
                    if (len < hubRadius + 5.5f) continue;
                    var dir = d / len;
                    var perp = dir.PerpRight;
                    int benchCount = Mathf.Min(3, Mathf.FloorToInt((len - hubRadius - 2.5f) / 7.5f));
                    for (int s = 0; s < benchCount; s++)
                    {
                        float dist = 3.2f + s * 7.5f;
                        float side = ((e + s) & 1) == 0 ? 1f : -1f;
                        var bp = entry + dir * dist + perp * (side * (pathHalfW + 0.62f));
                        if (!Geometry2D.PointInPolygon(bp, poly) || DistanceToPolygonBoundary(bp, poly) < 1.2f) continue;
                        if (Vec2.Distance(bp, hub) < hubRadius + 0.9f) continue;
                        float yaw = Mathf.Atan2(-perp.X * side, -perp.Z * side);
                        BuildingMeshFactory.AddParkBench(mesh, new Vector3(bp.X - origin.x, surfaceY, bp.Z - origin.z), yaw, benchStone);
                    }
                }
            }

            // 6. Deterministic scatter of trees, shrubs, and flowerbeds inside the polygon.
            var bounds = new Bounds2D(poly[0].X, poly[0].Z, poly[0].X, poly[0].Z);
            for (int i = 1; i < poly.Length; i++) bounds = bounds.Encapsulate(poly[i]);
            float step = isPlaza ? 6.4f : 4.8f;
            uint baseSeed = HashUInt((uint)(b.Id.Index * 2654435761u) ^ (uint)Mathf.RoundToInt(hub.X * 13f + hub.Z * 31f));
            int gx0 = Mathf.FloorToInt(bounds.MinX / step);
            int gx1 = Mathf.CeilToInt(bounds.MaxX / step);
            int gz0 = Mathf.FloorToInt(bounds.MinZ / step);
            int gz1 = Mathf.CeilToInt(bounds.MaxZ / step);
            int scattered = 0;
            const int maxScatter = 64;

            for (int gx = gx0; gx <= gx1 && scattered < maxScatter; gx++)
                for (int gz = gz0; gz <= gz1 && scattered < maxScatter; gz++)
                {
                    uint cellSeed = HashUInt(baseSeed ^ (uint)(gx * 73856093) ^ (uint)(gz * 19349663));
                    float jx = ((cellSeed & 0xFFu) / 255f - 0.5f) * step * 0.62f;
                    float jz = (((cellSeed >> 8) & 0xFFu) / 255f - 0.5f) * step * 0.62f;
                    var pt = new Vec2((gx + 0.5f) * step + jx, (gz + 0.5f) * step + jz);

                    if (!IsClearInsidePark(pt, poly, 1.55f, hub, hubRadius + 1.35f, _parkPathEntries, pathHalfW + 1.15f, checkHub: true))
                        continue;

                    float roll = ((cellSeed >> 16) & 0xFFu) / 255f;
                    var localPos = new Vector3(pt.X - origin.x, surfaceY, pt.Z - origin.z);

                    if (isPlaza)
                    {
                        if (roll < 0.34f)
                        {
                            if (level == ChunkDetail.Full)
                                TreeMeshFactory.AddStreetTree(mesh, localPos, 1.25f, cellSeed, 1.05f);
                            else
                                TreeMeshFactory.AddWildTreeOverview(mesh, localPos, 0.95f, cellSeed, 0.3f);
                            scattered++;
                        }
                        else if (level == ChunkDetail.Full && roll < 0.54f)
                        {
                            BuildingMeshFactory.AddFlowerbed(mesh, localPos, 1.9f, 1.3f, cellSeed);
                            scattered++;
                        }
                    }
                    else
                    {
                        if (roll < 0.52f)
                        {
                            float scale = 0.85f + (((cellSeed >> 24) & 0xFFu) / 255f) * 0.45f;
                            if (level == ChunkDetail.Full)
                                TreeMeshFactory.AddYardTree(mesh, localPos, scale, cellSeed);
                            else
                                TreeMeshFactory.AddWildTreeOverview(mesh, localPos, scale, cellSeed, 0.35f);
                            scattered++;
                        }
                        else if (level == ChunkDetail.Full && roll < 0.72f)
                        {
                            BuildingMeshFactory.AddFlowerbed(mesh, localPos, 1.8f, 1.2f, cellSeed);
                            scattered++;
                        }
                        else if (level == ChunkDetail.Full && roll < 0.84f)
                        {
                            TreeMeshFactory.AddWildShrub(mesh, localPos, 0.95f + (((cellSeed >> 24) & 0xFFu) / 255f) * 0.35f, cellSeed);
                            scattered++;
                        }
                    }
                }
        }

        private void ComputeCustomParkLayout(in BuildingEntity b, out Vec2 hub, out float hubRadius, List<Vec2> outEntries)
        {
            outEntries.Clear();
            var poly = b.CustomPolygon;
            Vec2 centroid = default;
            for (int i = 0; i < poly.Length; i++) centroid += poly[i];
            centroid /= poly.Length;

            if (Geometry2D.PointInPolygon(centroid, poly) && DistanceToPolygonBoundary(centroid, poly) >= 1.8f)
            {
                hub = centroid;
            }
            else
            {
                // Concave polygon fallback: centroid of the largest triangulated triangle.
                JunctionSolver.TriangulatePolygon(poly, _triangles);
                float bestArea = -1f;
                hub = centroid;
                for (int i = 0; i < _triangles.Count; i += 3)
                {
                    var a = poly[_triangles[i]];
                    var p = poly[_triangles[i + 1]];
                    var c = poly[_triangles[i + 2]];
                    float area = Mathf.Abs((p.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (p.Z - a.Z));
                    if (area > bestArea)
                    {
                        bestArea = area;
                        hub = (a + p + c) / 3f;
                    }
                }
            }

            float minEdgeDist = DistanceToPolygonBoundary(hub, poly);
            bool isPlaza = b.Model == BuildingModel.Plaza;
            hubRadius = Mathf.Clamp(minEdgeDist * 0.40f, 1.6f, isPlaza ? 4.6f : 3.2f);

            // Detect road-adjacent polygon edges (up to 3 well-spaced entries).
            int longestEdge = 0;
            float longestLen = -1f;
            int accessEdge = -1;
            float bestAccessDistSq = float.PositiveInfinity;
            Vec2 accessRoadPt = b.Access.IsValid ? new Vec2(b.Access.RoadPoint.X, b.Access.RoadPoint.Z) : default;

            for (int i = 0; i < poly.Length; i++)
            {
                var a = poly[i];
                var c = poly[(i + 1) % poly.Length];
                float len = Vec2.Distance(a, c);
                if (len > longestLen) { longestLen = len; longestEdge = i; }
                var mid = (a + c) * 0.5f;

                if (b.Access.IsValid)
                {
                    float dSq = Vec2.DistanceSq(mid, accessRoadPt);
                    if (dSq < bestAccessDistSq) { bestAccessDistSq = dSq; accessEdge = i; }
                }

                if (_city != null && outEntries.Count < 3 && len >= 3.0f)
                {
                    _parkRoadHits.Clear();
                    _city.Roads.QueryEdgesInRadius(mid, 14f, _parkRoadHits);
                    bool nearRoad = false;
                    for (int r = 0; r < _parkRoadHits.Count; r++)
                    {
                        if (!_city.Roads.TryGetEdge(_parkRoadHits[r], out var edge) || edge.Elevation == RoadElevationMode.Tunnel)
                            continue;
                        edge.Curve.ClosestPoint(mid, out _, out float sq);
                        float reach = RoadProfile.Get(edge).HalfWidth + 6.5f;
                        if (sq <= reach * reach) { nearRoad = true; break; }
                    }
                    if (nearRoad && IsWellSpacedEntry(mid, outEntries, 8f))
                        outEntries.Add(mid);
                }
            }

            if (outEntries.Count == 0)
            {
                int pick = accessEdge >= 0 ? accessEdge : longestEdge;
                outEntries.Add((poly[pick] + poly[(pick + 1) % poly.Length]) * 0.5f);
            }
        }

        private void CollectCustomParkLamps(in BuildingEntity b, List<StreetlightGlowRendererV2.ExtraLamp> outLamps)
        {
            outLamps.Clear();
            var poly = b.CustomPolygon;
            if (poly == null || poly.Length < 3) return;
            ComputeCustomParkLayout(b, out Vec2 hub, out float hubRadius, _parkPathEntries);

            float groundY = b.Position.Y + 0.03f;
            const float parkLampHeight = 3.8f;

            // Place 2-3 lamps around the central hub.
            int hubLamps = hubRadius >= 2.6f ? 3 : 2;
            for (int i = 0; i < hubLamps; i++)
            {
                float a = i * (Mathf.PI * 2f / hubLamps) + 0.85f;
                var lp = new Vec2(hub.X + Mathf.Cos(a) * (hubRadius + 0.45f), hub.Z + Mathf.Sin(a) * (hubRadius + 0.45f));
                if (!Geometry2D.PointInPolygon(lp, poly) || DistanceToPolygonBoundary(lp, poly) < 0.8f) continue;
                AddParkLampEntry(lp, groundY, parkLampHeight, outLamps);
            }

            // Place an entrance lamp near each walking path entry if spaced >= 9m from existing lamps.
            for (int e = 0; e < _parkPathEntries.Count && outLamps.Count < 6; e++)
            {
                var entry = _parkPathEntries[e];
                var d = hub - entry;
                float len = d.Length;
                if (len < hubRadius + 3.5f) continue;
                var dir = d / len;
                var perp = dir.PerpRight;
                var lp = entry + dir * 2.2f + perp * 1.45f;
                if (!Geometry2D.PointInPolygon(lp, poly) || DistanceToPolygonBoundary(lp, poly) < 0.8f) continue;
                bool tooClose = false;
                for (int k = 0; k < outLamps.Count; k++)
                {
                    float dx = outLamps[k].GroundCenter.x - lp.X;
                    float dz = outLamps[k].GroundCenter.z - lp.Z;
                    if (dx * dx + dz * dz < 81f) { tooClose = true; break; }
                }
                if (!tooClose) AddParkLampEntry(lp, groundY, parkLampHeight, outLamps);
            }
        }

        private static void AddParkLampEntry(Vec2 pos, float groundY, float poleHeight, List<StreetlightGlowRendererV2.ExtraLamp> outLamps)
        {
            var ground = new Vector3(pos.X, groundY, pos.Z);
            var head = new Vector3(pos.X, groundY + poleHeight, pos.Z);
            outLamps.Add(new StreetlightGlowRendererV2.ExtraLamp(head, ground, Vector3.right, Vector3.forward, groundY, 2.4f, 5.6f));
        }

        private static bool IsWellSpacedEntry(Vec2 candidate, List<Vec2> existing, float minSpacing)
        {
            float minSq = minSpacing * minSpacing;
            for (int i = 0; i < existing.Count; i++)
                if (Vec2.DistanceSq(candidate, existing[i]) < minSq) return false;
            return true;
        }

        private static bool IsClearInsidePark(Vec2 pt, Vec2[] poly, float edgeClearance, Vec2 hub, float hubClearance,
            List<Vec2> pathEntries, float pathClearance, bool checkHub)
        {
            if (!Geometry2D.PointInPolygon(pt, poly)) return false;
            if (DistanceToPolygonBoundary(pt, poly) < edgeClearance) return false;
            if (checkHub && Vec2.Distance(pt, hub) < hubClearance) return false;
            float pathSq = pathClearance * pathClearance;
            for (int i = 0; i < pathEntries.Count; i++)
                if (PointToSegmentDistanceSq(pt, pathEntries[i], hub) < pathSq) return false;
            return true;
        }

        private static float DistanceToPolygonBoundary(Vec2 pt, Vec2[] poly)
        {
            float bestSq = float.PositiveInfinity;
            for (int i = 0; i < poly.Length; i++)
            {
                float dSq = PointToSegmentDistanceSq(pt, poly[i], poly[(i + 1) % poly.Length]);
                if (dSq < bestSq) bestSq = dSq;
            }
            return Mathf.Sqrt(bestSq);
        }

        private static float PointToSegmentDistanceSq(Vec2 pt, Vec2 a, Vec2 b)
        {
            var ab = b - a;
            float lenSq = ab.LengthSq;
            if (lenSq < 1e-6f) return Vec2.DistanceSq(pt, a);
            float t = Mathf.Clamp01(Vec2.Dot(pt - a, ab) / lenSq);
            return Vec2.DistanceSq(pt, a + ab * t);
        }

        private void Foundation(BuildingEntity b, Vector3 origin)
        {
            _local.SetFrame(Vector3.zero, 0);
            Span<Vec2> corners = stackalloc Vec2[4];
            b.Footprint.GetCorners(corners);
            var concrete = new Color32(164, 161, 151, 255);
            for (int i = 0; i < 4; i++)
            {
                var a = corners[i];
                var c = corners[(i + 1) % 4];
                var topA = new Vector3(a.X, b.Position.Y + .02f, a.Z);
                var topC = new Vector3(c.X, b.Position.Y + .02f, c.Z);
                var lowA = new Vector3(a.X, Mathf.Min(b.Position.Y, _manager.Terrain.SampleHeight(a.X, a.Z)) - .06f, a.Z);
                var lowC = new Vector3(c.X, Mathf.Min(b.Position.Y, _manager.Terrain.SampleHeight(c.X, c.Z)) - .06f, c.Z);
                _local.AddQuad(lowA - origin, lowC - origin, topC - origin, topA - origin,
                    (topA + topC) * .5f - origin, concrete);
            }
        }

        public void Dispose()
        {
            _manager.Terrain.VertexChanged -= TerrainVertexChanged;
            _manager.BuildingChanged -= Changed;
            _construction.Finished -= Changed;
            _construction.Dispose();
            _pages.Dispose();
            UnityEngine.Object.Destroy(_scraperMesh);
            UnityEngine.Object.Destroy(_windRotorMesh);
            UnityEngine.Object.Destroy(_festivalLightsMesh);
            UnityEngine.Object.Destroy(_buildingMaterial);
        }
    }
}
