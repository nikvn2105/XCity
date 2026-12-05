using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace XCity.V2
{
    internal sealed class BuildingRendererV2 : IDisposable
    {
        private const int ChunkSize = RoadRibbonRenderer.ChunkSize, BlockWidth = 4;
        private static readonly FieldInfo MeshVerticesField = typeof(MeshBuilder).GetField("_vertices", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo MeshNormalsField = typeof(MeshBuilder).GetField("_normals", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo MeshColorsField = typeof(MeshBuilder).GetField("_colors", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo MeshSurfaceTypesField = typeof(MeshBuilder).GetField("_surfaceTypes", BindingFlags.Instance | BindingFlags.NonPublic);

        private readonly BuildingManagerV2 _manager;
        private readonly Func<int, int, ChunkDetail> _detail;
        private readonly Func<Vec3, ChunkDetail> _detailAtPosition;
        private readonly ConstructionSystemV2 _construction;
        private readonly RibbonChunkPages _pages;
        private readonly Dictionary<EntityId, Vector2Int> _owners = new Dictionary<EntityId, Vector2Int>();
        private readonly Dictionary<Vector2Int, List<EntityId>> _chunks = new Dictionary<Vector2Int, List<EntityId>>();
        private readonly Dictionary<Vector2Int, ChunkDetail> _levels = new Dictionary<Vector2Int, ChunkDetail>();
        private readonly HashSet<Vector2Int> _dirty = new HashSet<Vector2Int>();
        private readonly HashSet<Vector2Int> _blocks = new HashSet<Vector2Int>();
        private readonly MeshBuilder _local = new MeshBuilder(true);
        private readonly List<int> _triangles = new List<int>();
        private readonly int _count;

        internal BuildingRendererV2(BuildingManagerV2 manager, Transform root, Material material, Func<int, int, ChunkDetail> detail)
        {
            _manager = manager;
            _detail = detail;
            _count = Mathf.CeilToInt(manager.Terrain.WorldSize / ChunkSize);
            _detailAtPosition = p => { var tile = Tile(p); return _detail(tile.x, tile.y); };
            _pages = new RibbonChunkPages(root, material, null, null, null);
            _construction = new ConstructionSystemV2(manager, root, material);
            _construction.Finished += Changed;
            _manager.BuildingChanged += Changed;
            var existing = new List<EntityId>();
            manager.CopyIds(existing);
            foreach (var id in existing) Changed(id);
        }

        private Vector2Int Tile(Vec3 p) => new Vector2Int(
            Mathf.Clamp((int)(p.X / ChunkSize), 0, _count - 1), Mathf.Clamp((int)(p.Z / ChunkSize), 0, _count - 1));

        private void Changed(EntityId id)
        {
            if (_owners.TryGetValue(id, out var old))
            {
                _dirty.Add(old);
                _chunks[old].Remove(id);
                if (_chunks[old].Count == 0) _chunks.Remove(old);
                _owners.Remove(id);
            }
            if (!_manager.TryGet(id, out var entity)) return;
            var tile = Tile(entity.Position);
            if (!_chunks.TryGetValue(tile, out var ids)) _chunks.Add(tile, ids = new List<EntityId>());
            ids.Add(id);
            _owners.Add(id, tile);
            _dirty.Add(tile);
        }

        internal void Refresh(float fadeDt, float constructionDt)
        {
            _construction.Tick(constructionDt, fadeDt, _detailAtPosition);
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
                _pages.Begin(tile.y * _count + tile.x, true);
                if (level >= ChunkDetail.Overview) Draw(tile, level);
                _pages.End();
            }
            foreach (var block in _blocks)
            {
                _pages.Begin(~(block.y * _count + block.x), true);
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
        }

        internal static RoadPoint Facing(BuildingEntity b) => new RoadPoint(Mathf.Sin(b.YawRadians), Mathf.Cos(b.YawRadians));

        private void Draw(Vector2Int tile, ChunkDetail level)
        {
            if (!_chunks.TryGetValue(tile, out var ids)) return;
            foreach (var id in ids)
            {
                if (_construction.Active(id) || !_manager.TryGet(id, out var b)) continue;
                _local.Clear();
                var origin = RoadRibbonRenderer.Vector(b.Position);
                bool full = level == ChunkDetail.Full;
                if (b.CustomPolygon != null)
                {
                    JunctionSolver.TriangulatePolygon(b.CustomPolygon, _triangles);
                    var color = b.Type == CellType.FarmField ? new Color32(153, 148, 77, 255) :
                        b.Model == BuildingModel.Plaza ? new Color32(176, 170, 158, 255) : new Color32(99, 154, 83, 255);
                    for (int i = 0; i < _triangles.Count; i += 3)
                        _pages.Reserve(3).AddTriangle(Vertex(i), Vertex(i + 1), Vertex(i + 2), Vector3.up, color);
                    Vector3 Vertex(int i) { var p = b.CustomPolygon[_triangles[i]]; return new Vector3(p.X, origin.y + .03f, p.Z); }
                    continue;
                }
                BuildLocal(_local, b, full);
                _local.RotateHorizontal(0, Vector3.zero, Facing(b));
                _pages.AppendModel(_local, origin);
                Foundation(b);
            }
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

        internal static void BuildLocal(MeshBuilder mesh, BuildingEntity b, bool full)
        {
            int startVertex = mesh.VertexCount;
            BuildLocalGeometry(mesh, b, full);
            if (b.UpgradeFlags != BuildingUpgradeFlags.None && b.Type != CellType.BuildingPart)
                BuildingMeshFactory.AddInPlaceUpgrades(mesh, b, full);
            BakeBuildingFinish(mesh, startVertex, b);
        }

        private static void BuildLocalGeometry(MeshBuilder mesh, BuildingEntity b, bool full)
        {
            var cell = VisualOf(b);
            if (b.Type == CellType.BuildingPart && b.ExtensionKind != BuildingExtensionKind.None)
            {
                BuildingMeshFactory.CampusAnnex(mesh, b, full);
                return;
            }
            bool campusModel = CampusCatalog.TryGet(b.Model, out var campus) && (b.Model != BuildingModel.RailStation || b.FreightStation);
            if (campusModel) BuildingMeshFactory.CampusYard(mesh, b, campus, full);
            int first = mesh.VertexCount;
            if (b.Model == BuildingModel.RailStation)
            {
                cell.RailStationLayout = 1;
                cell.RailStationFacing = RoadConnections.North;
                var platformOrigin = new Vector3(0, 0, b.FreightStation ? -8 : -2);
                if (full) BuildingMeshFactory.Build(mesh, 0, 0, cell, 0, platformOrigin);
                else BuildingMeshFactory.BuildOverview(mesh, cell, 0, platformOrigin);
                return;
            }
            if (b.Model == BuildingModel.TubeHouse)
            {
                BuildingMeshFactory.BuildTubeHouse(mesh, b.Width, b.Depth, b.Height, b.Style, Vector3.zero, full, level: b.Level);
                return;
            }
            if (BuildingRules.IsVietnamIndustrial(b.Model))
            {
                BuildingMeshFactory.BuildVietnamIndustrial(mesh, b.Model, b.Width, b.Depth, b.Height, full);
                return;
            }
            if (BuildingRules.IsVietnamCommercial(b.Model))
            {
                BuildingMeshFactory.BuildVietnamCommercial(mesh, b.Model, b.Width, b.Depth, b.Height, full);
                return;
            }
            if (BuildingRules.IsVietnamResidential(b.Model))
            {
                BuildingMeshFactory.BuildVietnamResidential(mesh, b.Model, b.Width, b.Depth, b.Height, b.Style, full, b.Level);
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
            if (b.Type == CellType.School && !b.ParentBuildingId.IsValid)
            {
                var original = BuildingCatalog.Footprint(b.Model);
                width = original.Width * 4;
                depth = original.Depth * 4;
            }
            if (b.Type == CellType.School && b.ParentBuildingId.IsValid)
                BuildingMeshFactory.BuildSchoolWing(mesh, cell, Vector3.zero, 0, b.Width, b.Depth, full);
            else if (b.Type == CellType.School)
                BuildingMeshFactory.BuildSchoolCampus(mesh, cell, Vector3.zero, 0, width, depth, full);
            else if (BuildingRules.IsMarinePort(b.Model))
                BuildingMeshFactory.BuildMarinePort(mesh, b.Model, Vector3.zero, 2, 4, full, -b.Position.Y);
            else if (BuildingRules.IsFarm(b.Model) || BuildingRules.IsFarmFreightBuilding(b.Model))
                BuildingMeshFactory.BuildFarmBuilding(mesh, b.Model, Vector3.zero, 0, full);
            else if (full)
                BuildingMeshFactory.Build(mesh, 0, 0, cell, 0, Vector3.zero);
            else
                BuildingMeshFactory.BuildOverview(mesh, cell, 0, Vector3.zero);

            if (BuildingRules.IsZoneBuildingType(b.Type) || ServiceCatalog.HasHelipad(b.Model) ||
                b.Type == CellType.PowerPlant || b.Model is BuildingModel.Clinic or BuildingModel.PolicePost or
                    BuildingModel.FireStationSmall or BuildingModel.LargeWaterPump or BuildingModel.WastewaterWorks)
                width = depth = 4;
            if (campusModel && b.Model != BuildingModel.CargoPort)
            {
                width = depth = BuildingRules.IsFarmFreightBuilding(b.Model) ? 8 : 4;
                mesh.ScaleVertices(first, Vector3.zero, new Vector3(.9f, 1, .68f));
            }
            if (width != b.Width || depth != b.Depth || verticalScale != 1)
                mesh.ScaleVertices(first, Vector3.up * BuildingVisual.BaseHeight,
                    new Vector3(b.Width / width, verticalScale, b.Depth / depth));
            if (campusModel && b.Model != BuildingModel.CargoPort)
                mesh.OffsetVertices(first, new Vector3(0, .16f, -b.Depth * .14f));
            if (campusModel && campus.RoofUpgrade == CampusRoof.Helipad)
                BuildingMeshFactory.CampusRoofDeck(mesh,b,full);
        }

        private static void BakeBuildingFinish(MeshBuilder mesh, int startVertex, BuildingEntity b)
        {
            int endVertex = mesh.VertexCount;
            if (endVertex <= startVertex || MeshVerticesField == null || MeshColorsField == null) return;
            var vertices = (List<Vector3>)MeshVerticesField.GetValue(mesh);
            var normals = MeshNormalsField != null ? (List<Vector3>)MeshNormalsField.GetValue(mesh) : null;
            var colors = (List<Color32>)MeshColorsField.GetValue(mesh);
            var surfaceTypes = MeshSurfaceTypesField != null ? (List<Vector2>)MeshSurfaceTypesField.GetValue(mesh) : null;
            if (vertices == null || colors == null) return;

            float minY = float.PositiveInfinity;
            for (int i = startVertex; i < endVertex; i++)
            {
                float y = vertices[i].y;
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
                Color32 c = colors[i];
                if (c.a < 8) continue;

                float mulR = 1f, mulG = 1f, mulB = 1f;
                float localY = vertices[i].y - minY;
                if (localY < 2.5f)
                {
                    float nearBase = SmoothStep(0f, 0.45f, localY);
                    float tallFade = SmoothStep(0f, 2.5f, localY);
                    float rawAo = 1f - 0.22f * (1f - nearBase) - 0.10f * (1f - tallFade);
                    float wallMask = normals != null && i < normals.Count
                        ? 1f - Mathf.Clamp01(Mathf.Abs(normals[i].y))
                        : 1f;
                    float ao = Mathf.Lerp(1f - (1f - rawAo) * 0.4f, rawAo, wallMask);
                    mulR *= ao;
                    mulG *= ao;
                    mulB *= ao;
                }

                if (surfaceTypes != null && i < surfaceTypes.Count &&
                    Mathf.RoundToInt(surfaceTypes[i].x) == (int)BuildingSurface.Roof)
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
                    colors[i] = c;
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

        private void Foundation(BuildingEntity b)
        {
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
                _pages.Reserve(4).AddQuad(lowA, lowC, topC, topA, (topA + topC) * .5f - RoadRibbonRenderer.Vector(b.Position), concrete);
            }
        }

        public void Dispose()
        {
            _manager.BuildingChanged -= Changed;
            _construction.Finished -= Changed;
            _construction.Dispose();
            _pages.Dispose();
        }
    }
}
