using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Material _constructionGhostMaterial;
        private readonly HashSet<Vector2Int> _blockedCurvePreview = new HashSet<Vector2Int>();

        private void EnsureConstructionGhost()
        {
            if (_constructionGhostRenderer != null) return;
            var root = new GameObject("ConstructionGhost");
            root.transform.SetParent(transform, false);
            _constructionGhostMesh = new Mesh { name = "Construction preview" };
            _constructionGhostMesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh = _constructionGhostMesh;
            _constructionGhostRenderer = root.AddComponent<MeshRenderer>();
            _constructionGhostMaterial = new Material(Resources.Load<Shader>("XCityOverlay"));
            _constructionGhostMaterial.SetFloat("_UseVertexAlpha", 1f);
            _constructionGhostMaterial.SetFloat("_OverlayZTest", (float)CompareFunction.LessEqual);
            _constructionGhostRenderer.sharedMaterial = _constructionGhostMaterial;
            _constructionGhostRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _constructionGhostRenderer.receiveShadows = false;
        }

        private void ShowPlacementGhost(BuildingLot lot, bool valid)
        {
            EnsureConstructionGhost();
            var mesh = _constructionGhost;
            mesh.Clear();
            mesh.SetFrame(Vector3.zero, 0);
            float y = PreviewRise(_pendingBuildCell) + .14f;
            for (int x = Mathf.Max(0, lot.MinX); x <= Mathf.Min(GridSize - 1, lot.MaxX); x++)
            for (int z = Mathf.Max(0, lot.MinZ); z <= Mathf.Min(GridSize - 1, lot.MaxZ); z++)
                y = Mathf.Max(y, WorldTerrain.GetSurface(x, z).MaxY + .14f);
            float left = lot.MinX * CellSize, right = (lot.MaxX + 1) * CellSize;
            float bottom = lot.MinZ * CellSize, top = (lot.MaxZ + 1) * CellSize;
            var center = new Vector3((left + right) * .5f, y, (top + bottom) * .5f);
            Color32 tint = valid ? UiTheme.Valid : UiTheme.Error;
            tint.a = 144;
            bool side = (lot.QuarterTurns & 1) != 0;
            var cell = new CityCell { Type = StrokeType, Model = _activeBuildingModel, Level = 1, Style = _activeBuildingStyle,
                Height = Mathf.Max(1.5f, BuildingCatalog.Get(_activeBuildingModel).Height) };
            if (CitySimulation.IsFarm(cell.Model) || cell.Model == BuildingModel.FarmWarehouse)
                BuildingMeshFactory.BuildFarmBuilding(mesh, cell.Model, center, lot.QuarterTurns, true);
            else if (CitySimulation.IsMarinePort(cell.Model))
                BuildingMeshFactory.BuildMarinePort(mesh, cell.Model, center, lot.QuarterTurns, CellSize, true);
            else if (cell.Type == CellType.School)
                BuildingMeshFactory.BuildSchoolCampus(mesh, cell, center, lot.QuarterTurns,
                    (side ? lot.Depth : lot.Width) * CellSize, (side ? lot.Width : lot.Depth) * CellSize, true);
            else
            {
                int style = IsZoneBuildTool(_activeTool)
                    ? BuildingChunkRenderer.PickZonedStyle(_city, _pendingBuildCell.x, _pendingBuildCell.y, cell)
                    : -1;
                BuildingMeshFactory.Build(mesh, _pendingBuildCell.x, _pendingBuildCell.y, cell, lot.QuarterTurns, center,
                    zonedStyle: style);
                if (lot.Width > 1 || lot.Depth > 1) mesh.StretchHorizontal(0, center, lot.Width, lot.Depth);
            }
            mesh.SetVertexColor(0, mesh.VertexCount, tint);
            mesh.SetFrame(Vector3.zero, 0);
            const float edge = .24f;
            mesh.AddFlatQuad(left, bottom, right, bottom + edge, y, tint);
            mesh.AddFlatQuad(left, top - edge, right, top, y, tint);
            mesh.AddFlatQuad(left, bottom, left + edge, top, y, tint);
            mesh.AddFlatQuad(right - edge, bottom, right, top, y, tint);
            Vector3 front = Quaternion.Euler(0f, lot.QuarterTurns * 90f, 0f) * Vector3.forward;
            AddConstructionArrow(center + front * ((side ? lot.Width : lot.Depth) * CellSize * .5f + .8f), front, tint);
            mesh.ApplyTo(_constructionGhostMesh);
            _constructionGhostRenderer.enabled = true;
        }

        private void ShowConstructionDirections(bool valid)
        {
            if (_activeTool != BuildTool.Road && !IsRailBuildTool && _pendingBuild != PendingBuild.Bridge) return;
            EnsureConstructionGhost();
            var mesh = _constructionGhost;
            mesh.Clear();
            mesh.SetFrame(Vector3.zero, 0);
            if (_pendingBuild == PendingBuild.Curve && _roadAnchor.HasValue && _curvePreviewEnd.HasValue)
                ShowCurvedConstruction(valid);
            else
            {
                bool drawRibbon = _pendingBuild == PendingBuild.Stroke && !UsingWideAvenueTool && _stroke.Count > 1;
                var path = _roadTrace.Count > 1 && _activeTool == BuildTool.Road ? _roadTrace : _stroke;
                if (drawRibbon)
                {
                    _blockedCurvePreview.Clear();
                    for (int i = 0; i < _stroke.Count; i++)
                    {
                        MeshRenderer marker = _roadMarkers[i];
                        if (marker.sharedMaterial == _invalidPreviewMat) _blockedCurvePreview.Add(_stroke[i]);
                        marker.gameObject.SetActive(false);
                    }
                }
                for (int i = 1; i < path.Count; i++)
                {
                    var first = path[i - 1];
                    var last = path[i];
                    if (Mathf.Abs(first.x - last.x) + Mathf.Abs(first.y - last.y) != 1) continue;
                    Vector3 a = ConstructionPoint(first), b = ConstructionPoint(last);
                    Vector3 forward = b - a;
                    forward.y = 0f;
                    forward.Normalize();
                    Vector3 middle = (a + b) * .5f;
                    if (drawRibbon)
                    {
                        Vector3 side = Vector3.Cross(Vector3.up, forward) * (CellSize * .38f);
                        DrawHalf(a, middle, first);
                        DrawHalf(middle, b, last);

                        void DrawHalf(Vector3 start, Vector3 finish, Vector2Int tile)
                        {
                            Color32 tint = _blockedCurvePreview.Contains(tile) ? UiTheme.Error : UiTheme.Valid;
                            tint.a = 158;
                            mesh.AddQuad(start - side, start + side, finish + side, finish - side, Vector3.up, tint);
                        }
                    }
                    AddConstructionArrow(middle + Vector3.up * .03f, forward, new Color32(255, 255, 255, 186));
                }
            }
            mesh.ApplyTo(_constructionGhostMesh);
            _constructionGhostRenderer.enabled = mesh.VertexCount != 0;

            Vector3 ConstructionPoint(Vector2Int point)
            {
                float height = PreviewRise(point) + .32f;
                if (_pendingBuild == PendingBuild.Bridge)
                {
                    int index = _stroke.IndexOf(point);
                    if (index >= 0) height = _roadMarkers[index].transform.position.y + .18f;
                }
                return new Vector3((point.x + .5f) * CellSize, height, (point.y + .5f) * CellSize);
            }
        }

        private void ShowCurvedConstruction(bool valid)
        {
            var segment = RoadCurve(_roadAnchor.Value, _curvePreviewEnd.Value);
            var arc = new RoadArc(segment);
            ElevatedHighway elevated = null;
            if (BuildingElevatedHighway)
                _city.QuoteElevatedHighway(segment, _highwayLevel, out elevated, out _, out _);
            float halfWidth = _activeRoadType == RoadType.Highway && !IsRailBuildTool ? CellSize * 1.2f :
                !IsRailBuildTool && RoadCatalog.IsPaired(_activeRoadType) ? CellSize * .81f : CellSize * .35f;
            _blockedCurvePreview.Clear();
            if (!valid && _activeTool == BuildTool.Road && !RoadCatalog.IsPaired(_activeRoadType) && !_strokeOverBudget)
                for (int i = 0; i < _stroke.Count; i++)
                    if (_roadMarkers[i].sharedMaterial == _invalidPreviewMat) _blockedCurvePreview.Add(_stroke[i]);
            int steps = Mathf.Clamp(Mathf.CeilToInt(arc.Length * 4f), 1, PreviewPoolCapacity);
            for (int i = 0; i < steps; i++)
            {
                float t0 = (float)i / steps, t1 = (float)(i + 1) / steps;
                Vector3 a = Point(t0, out Vector3 forwardA), b = Point(t1, out Vector3 forwardB);
                Vector3 leftA = Vector3.Cross(Vector3.up, forwardA) * halfWidth;
                Vector3 leftB = Vector3.Cross(Vector3.up, forwardB) * halfWidth;
                Vector3 middle = (a + b) * .5f;
                var tile = new Vector2Int(Mathf.FloorToInt(middle.x / CellSize), Mathf.FloorToInt(middle.z / CellSize));
                bool good = valid || _blockedCurvePreview.Count != 0 && !_blockedCurvePreview.Contains(tile);
                Color32 tint = good ? UiTheme.Valid : UiTheme.Error;
                tint.a = 108;
                _constructionGhost.AddQuad(a - leftA, a + leftA, b + leftB, b - leftB, Vector3.up, tint);
                if ((i & 3) == 1) AddConstructionArrow(middle + Vector3.up * .03f, forwardA,
                    new Color32(255, 255, 255, 220));
            }

            Vector3 Point(float t, out Vector3 forward)
            {
                RoadPoint sample = arc.Sample(t * arc.Length, out RoadPoint tangent);
                forward = new Vector3(tangent.X, 0f, tangent.Z);
                float x = sample.X * CellSize, z = sample.Z * CellSize;
                float y = elevated != null && elevated.FitsRamps ? elevated.Height(t) : WorldTerrain.SurfaceY(x, z, CellSize);
                return new Vector3(x, y + .30f, z);
            }
        }

        private void AddConstructionArrow(Vector3 center, Vector3 forward, Color32 color)
        {
            Vector3 side = Vector3.Cross(Vector3.up, forward) * .44f;
            Vector3 tail = center - forward * .42f;
            _constructionGhost.AddTriangle(tail - side, tail + side, center + forward * .68f, Vector3.up, color);
        }
    }
}
