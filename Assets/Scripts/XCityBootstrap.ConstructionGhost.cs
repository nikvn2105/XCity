using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Material _constructionGhostMaterial;
        private Material _buildingGhostMaterial, _buildingGhostDepth;
        private Material[] _constructionGhostMaterials, _buildingGhostMaterials;
        private readonly HashSet<Vector2Int> _blockedCurvePreview = new HashSet<Vector2Int>();

        private void EnsureConstructionGhost()
        {
            if (_constructionGhostRenderer != null)
            {
                if (_constructionGhostRenderer.sharedMaterial != _constructionGhostMaterial)
                    _constructionGhostRenderer.sharedMaterials = _constructionGhostMaterials;
                return;
            }
            var root = new GameObject("ConstructionGhost");
            root.transform.SetParent(transform, false);
            _constructionGhostMesh = new Mesh { name = "Construction preview" };
            _constructionGhostMesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh = _constructionGhostMesh;
            _constructionGhostRenderer = root.AddComponent<MeshRenderer>();
            _constructionGhostMaterial = new Material(Resources.Load<Shader>("XCityOverlay"));
            _constructionGhostMaterial.SetFloat("_UseVertexAlpha", 1f);
            _constructionGhostMaterial.SetFloat("_OverlayZTest", (float)CompareFunction.LessEqual);
            _constructionGhostMaterials = new[] { _constructionGhostMaterial };
            _constructionGhostRenderer.sharedMaterials = _constructionGhostMaterials;
            _constructionGhostRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _constructionGhostRenderer.receiveShadows = false;
        }

        private void UseBuildingGhostMaterial(bool valid)
        {
            if (_buildingGhostMaterial == null)
            {
                _buildingGhostMaterial = new Material(_buildingMaterial)
                {
                    name = "Building placement preview",
                    renderQueue = (int)RenderQueue.Transparent
                };
                _buildingGhostMaterial.SetOverrideTag("RenderType", "Transparent");
                _buildingGhostMaterial.SetFloat("_XCitySrcBlend", (float)BlendMode.SrcAlpha);
                _buildingGhostMaterial.SetFloat("_XCityDstBlend", (float)BlendMode.OneMinusSrcAlpha);
                _buildingGhostMaterial.SetFloat("_XCityZWrite", 0f);
                _buildingGhostMaterial.SetFloat("_XCityOpacity", .84f);
                _buildingGhostDepth = new Material(_constructionGhostMaterial)
                {
                    name = "Building placement depth",
                    renderQueue = (int)RenderQueue.Transparent - 1
                };
                _buildingGhostDepth.SetFloat("_OverlayDepthWrite", 1f);
                _buildingGhostDepth.SetFloat("_OverlayColorMask", 0f);
                _buildingGhostDepth.SetFloat("_OverlayCull", (float)CullMode.Back);
                _buildingGhostMaterials = new[] { _buildingGhostDepth, _buildingGhostMaterial };
            }
            _buildingGhostMaterial.SetFloat("_XCityInvalidPlacement", valid ? 0f : 1f);
            // Write the nearest surfaces first so details behind the roof cannot blend over it.
            _constructionGhostRenderer.sharedMaterials = _buildingGhostMaterials;
        }

        private void ShowDiagonalBridgeGhost(RoadSegment span, bool valid)
        {
            EnsureConstructionGhost();
            var arc = new RoadArc(span);
            var (bankA, bankB) = BridgeProfile.DiagonalBanks(span);
            Color32 tint = (Color32)(valid ? UiTheme.Positive : UiTheme.Error);
            tint.a = 144;
            _constructionGhost.Clear();
            _constructionGhost.SetFrame(Vector3.zero, 0);
            int slices = Mathf.Max(1, Mathf.CeilToInt(arc.Length * 5f));
            float step = arc.Length / slices;
            var a = arc.Sample(0f, out var heading);
            float y = bankA;
            const float rim = .47f;
            for (int i = 1; i <= slices; i++)
            {
                var b = arc.Sample(i * step, out var next);
                float h = BridgeProfile.TerrainDeck(i * step, arc.Length, bankA, bankB);
                _constructionGhost.AddQuad(Vertex(a - heading.Right * rim, y), Vertex(b - next.Right * rim, h),
                    Vertex(b + next.Right * rim, h), Vertex(a + heading.Right * rim, y), Vector3.up, tint);
                a = b;
                heading = next;
                y = h;
            }
            _constructionGhost.ApplyTo(_constructionGhostMesh);
            _constructionGhostRenderer.enabled = true;

            static Vector3 Vertex(RoadPoint point, float height) =>
                new Vector3(point.X * CellSize, height + CityChunkRenderer.RoadY + .025f, point.Z * CellSize);
        }

        private void ShowPlacementGhost(BuildingLot lot, bool valid)
        {
            EnsureConstructionGhost();
            UseBuildingGhostMaterial(valid);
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
            Color32 tint = valid ? new Color32(245, 242, 220, 255) : (Color32)UiTheme.Error;
            tint.a = 144;
            bool side = (lot.QuarterTurns & 1) != 0;
            var cell = CompletedBuildingPreview();
            bool station = cell.Model == BuildingModel.RailStation;
            if (station)
                _cityRenderer.AddThroughStationGhost(mesh, _pendingBuildCell.x, _pendingBuildCell.y, lot.QuarterTurns, y,
                    _activeTool == BuildTool.RailFreightStation);
            else if (CitySimulation.IsFarm(cell.Model) || CitySimulation.IsFarmFreightBuilding(cell.Model))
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

        private void ShowContainerYardGhost(Vector2Int anchor, bool valid, int owner)
        {
            EnsureConstructionGhost();
            UseBuildingGhostMaterial(valid);
            var mesh = _constructionGhost;
            mesh.Clear();
            _cityRenderer.AddContainerYardGhost(mesh, anchor.x, anchor.y, UsingPortYard, owner);
            mesh.ApplyTo(_constructionGhostMesh);
            _constructionGhostRenderer.enabled = mesh.VertexCount != 0;
        }

        private bool UsingRoadsideStation => !_buildViewOnly && !UsingDeepZoning &&
            CitySimulation.UsesRoadFrontage(StrokeType, _activeBuildingModel);

        private bool UsingSpecialBuildingPlacement => !_buildViewOnly && !UsingDeepZoning && !UsingContainerYard &&
            !_farmOwner.HasValue && !IsCustomParkTool(_activeTool) && _activeBuildingModel != BuildingModel.Default &&
            (_activeTool is BuildTool.PowerPlant or BuildTool.School or BuildTool.CivicService or BuildTool.RailFreightStation ||
                IsZoneBuildTool(_activeTool));

        private bool PreviewSpecialBuilding(Vector2 screen, bool stage = false)
        {
            if (!TryGetCell(screen, out var cell))
            {
                if (_constructionGhostRenderer != null) _constructionGhostRenderer.enabled = false;
                return false;
            }
            _pendingBuildCell = cell;
            if (stage) StageBuild(PendingBuild.Building);
            else
            {
                LotIssue issue = _city.QuoteManualPlacement(cell.x, cell.y, StrokeType, _activeBuildingModel, _placementTurns,
                    out var lot, out _, out _);
                ShowPlacementGhost(lot, issue == LotIssue.None);
            }
            return true;
        }

        private bool PreviewRoadsideStation(Vector2 screen, bool stage = false)
        {
            if (TryGetGroundPoint(screen, out var pointer, out _))
            {
                _roadsidePointer = pointer;
                if (stage) StageBuild(PendingBuild.RoadsideStation);
                else
                {
                    LotIssue issue = _city.QuoteFrontageBuilding(pointer, StrokeType, _activeBuildingModel, _frontagePreference,
                        out var pose, out _, out _);
                    TrackBuildingSnap(pose, issue is LotIssue.None or LotIssue.Funds);
                    ShowRoadsideStationGhost(pose, issue == LotIssue.None);
                }
                return true;
            }
            if (_constructionGhostRenderer != null) _constructionGhostRenderer.enabled = false;
            return false;
        }

        private void TrackBuildingSnap(RoadsideStation pose, bool snapped)
        {
            if (!snapped) { _trackedFrontage = default; return; }
            var before = _trackedFrontage;
            _trackedFrontage = pose;
            if (before.Exists)
            {
                RoadPoint delta = pose.Center + pose.Facing * pose.Setback -
                    (before.Center + before.Facing * before.Setback);
                if (RoadPoint.Dot(before.Facing, pose.Facing) > .78f &&
                    Mathf.Abs(RoadPoint.Dot(delta, pose.Facing)) < .8f) return;
            }
            PlayRoadSnapHaptic();
        }

        private void ShowRoadsideStationGhost(RoadsideStation pose, bool valid)
        {
            EnsureConstructionGhost();
            UseBuildingGhostMaterial(valid);
            var mesh = _constructionGhost;
            mesh.Clear();
            if (!pose.Exists)
            {
                var size = ActiveFootprint;
                pose = new RoadsideStation { x = _roadsidePointer.X, z = _roadsidePointer.Z,
                    width = (byte)size.Width, depth = (byte)size.Depth };
            }
            var lot = pose.Lot();
            if (CitySimulation.IsInBounds(lot.MinX, lot.MinZ) && CitySimulation.IsInBounds(lot.MaxX, lot.MaxZ))
            {
                var cell = CompletedBuildingPreview();
                cell.Roadside = pose;
                int anchor = pose.anchorPlusOne - 1;
                int style = BuildingChunkRenderer.PickZonedStyle(_city, anchor >= 0 ? anchor / GridSize : lot.MinX,
                    anchor >= 0 ? anchor % GridSize : lot.MaxZ, cell);
                BuildingChunkRenderer.BuildRoadsideBuilding(mesh, cell, lot, _city.RoadCurves, CellSize, 0, 0, full: true, style);
                Color32 tint = valid ? new Color32(245, 242, 220, 255) : (Color32)UiTheme.Error;
                if (pose.Exists)
                {
                    RoadPoint edge = pose.Center + pose.Facing * (pose.Setback - pose.roadEdge);
                    RoadPoint across = pose.Facing.Right * Mathf.Min(.8f, pose.Span * .45f);
                    mesh.AddQuad(Surface(edge - across, -.035f), Surface(edge + across, -.035f),
                        Surface(edge + across, .035f), Surface(edge - across, .035f), Vector3.up, tint);

                    Vector3 Surface(RoadPoint point, float shift)
                    {
                        point += pose.Facing * shift;
                        float x = point.X * CellSize, z = point.Z * CellSize;
                        return new Vector3(x, WorldTerrain.SurfaceY(x, z, CellSize) + .19f, z);
                    }
                }
            }
            mesh.ApplyTo(_constructionGhostMesh);
            _constructionGhostRenderer.enabled = mesh.VertexCount != 0;
        }

        private CityCell CompletedBuildingPreview()
        {
            float height = BuildingCatalog.Get(_activeBuildingModel).Height;
            return new CityCell { Type = StrokeType, Model = _activeBuildingModel, Level = 1,
                Style = _activeBuildingStyle, Height = height > 0f ? height : 1.5f };
        }

        private void ShowConstructionDirections(bool valid)
        {
            if (_activeTool != BuildTool.Road && !IsRailBuildTool && _pendingBuild != PendingBuild.Bridge) return;
            EnsureConstructionGhost();
            var mesh = _constructionGhost;
            mesh.Clear();
            mesh.SetFrame(Vector3.zero, 0);
            if ((_pendingBuild == PendingBuild.Curve || _activeTool == BuildTool.Road) && _roadAnchor.HasValue && _curvePreviewEnd.HasValue)
                ShowCurvedConstruction(valid);
            else
            {
                bool drawRibbon = _pendingBuild == PendingBuild.Stroke && _stroke.Count > 1;
                var path = _stroke;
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
                            mesh.AddQuad(AtGround(start - side), AtGround(start + side),
                                AtGround(finish + side), AtGround(finish - side), Vector3.up, tint);
                        }
                        middle = AtGround(middle);
                    }
                    AddConstructionArrow(middle + Vector3.up * .03f, forward, new Color32(255, 255, 255, 186));
                }
            }
            mesh.ApplyTo(_constructionGhostMesh);
            _constructionGhostRenderer.enabled = mesh.VertexCount != 0;

            Vector3 ConstructionPoint(Vector2Int point)
            {
                float height = PreviewRise(point) + ConstructionGhostLift;
                if (_pendingBuild == PendingBuild.Bridge)
                {
                    int index = _stroke.IndexOf(point);
                    if (index >= 0) height = _roadMarkers[index].transform.position.y + .18f;
                }
                return new Vector3((point.x + .5f) * CellSize, height, (point.y + .5f) * CellSize);
            }
        }

        private const float ConstructionGhostLift = 0.32f;

        private static Vector3 AtGround(Vector3 point)
        {
            point.y = WorldTerrain.SurfaceY(point.x, point.z, CellSize) + ConstructionGhostLift;
            return point;
        }

        private void ShowCurvedConstruction(bool valid)
        {
            var segment = RoadCurve(_roadAnchor.Value, _curvePreviewEnd.Value);
            var arc = new RoadArc(segment);
            bool road = _activeTool == BuildTool.Road;
            if (road)
            {
                for (int i = 0; i < _stroke.Count; i++)
                {
                    var tile = _stroke[i];
                    bool blocked = _blockedRoadTiles.Contains(CitySimulation.CellIndex(tile.x, tile.y));
                    _roadMarkers[i].gameObject.SetActive(blocked);
                }
                for (int i = 0; i < _avenuePreviewCount; i++) _roadMarkers[i].gameObject.SetActive(false);
            }
            if (road && _straightPairedRoad)
            {
                foreach (var (x, z) in _straightRoadTiles)
                {
                    if (!CitySimulation.IsInBounds(x, z)) continue;
                    var tint = CurvePreviewColor(x, z, valid);
                    int divisions = WorldTerrain.IsSlope(x, z) ? TerrainPatch.GroundSubdivisions : 1;
                    float step = 1f / divisions;
                    for (int u = 0; u < divisions; u++)
                    for (int v = 0; v < divisions; v++)
                    {
                        float a = x + u * step, b = z + v * step;
                        _constructionGhost.AddQuad(PreviewCurvePoint(new RoadPoint(a, b), 0f),
                            PreviewCurvePoint(new RoadPoint(a, b + step), 0f),
                            PreviewCurvePoint(new RoadPoint(a + step, b + step), 0f),
                            PreviewCurvePoint(new RoadPoint(a + step, b), 0f), Vector3.up, tint);
                    }
                }
                return;
            }
            if (road && (_previewStartJoin != null || _previewEndJoin != null))
            {
                DrawEndJoinPreview(segment, valid);
                return;
            }
            if (road && _wideCurvePreview != null)
            {
                DrawWideCurvePreview(_wideCurvePreview, valid, segment.wideAvenue);
                return;
            }

            float halfWidth = (road && segment.type == RoadType.Highway ? HighwayGeometry.HalfWidth :
                road && segment.wideAvenue ? HighwayGeometry.AvenueHalfWidth :
                road ? CityChunkRenderer.RoadHalfWidthRatio(segment.type) : .35f) * CellSize;
            int steps = Mathf.Clamp(Mathf.CeilToInt(arc.Length * (road ? 8f : 4f)), 1, PreviewPoolCapacity);
            for (int i = 0; i < steps; i++)
            {
                float t0 = (float)i / steps, t1 = (float)(i + 1) / steps;
                Vector3 a = Point(t0, out Vector3 forwardA, out float paramA), b = Point(t1, out Vector3 forwardB, out float paramB);
                Vector3 leftA = Vector3.Cross(Vector3.up, forwardA) * halfWidth;
                Vector3 leftB = Vector3.Cross(Vector3.up, forwardB) * halfWidth;
                Vector3 middle = (a + b) * .5f;
                int x = Mathf.FloorToInt(middle.x / CellSize), z = Mathf.FloorToInt(middle.z / CellSize);
                bool outsideTightBend = _curveIssue == UiText.CurveTooSharp && segment.SliderRadiusFitsAt((paramA + paramB) * .5f);
                Color32 tint = CurvePreviewColor(x, z, valid || outsideTightBend);
                bool elevated = _elevatedCurvePreview != null && _elevatedCurvePreview.FitsRamps;
                _constructionGhost.AddQuad(Edge(a - leftA), Edge(a + leftA), Edge(b + leftB), Edge(b - leftB), Vector3.up, tint);
                if ((i & 3) < 2 && road && segment.type is not (RoadType.Pedestrian or RoadType.OneWay))
                    AddPreviewStripe(a, b, leftA.normalized, leftB.normalized);
                if ((i & (road ? 15 : 3)) != 1 || road && segment.type == RoadType.Pedestrian) continue;
                var arrow = middle + Vector3.up * .05f;
                var paint = new Color32(255, 255, 255, 230);
                if (!road || segment.type == RoadType.OneWay) AddConstructionArrow(arrow, forwardA, paint);
                else
                {
                    AddConstructionArrow(arrow + leftA * .54f, forwardA, paint);
                    AddConstructionArrow(arrow - leftA * .54f, -forwardA, paint);
                }

                Vector3 Edge(Vector3 point) => elevated ? point : AtGround(point);
            }

            Vector3 Point(float t, out Vector3 forward, out float parameter)
            {
                RoadPoint sample = arc.Sample(t * arc.Length, out RoadPoint tangent, out parameter);
                forward = new Vector3(tangent.X, 0f, tangent.Z);
                return PreviewCurvePoint(sample, t);
            }
        }

        private void DrawEndJoinPreview(RoadSegment segment, bool valid)
        {
            var arc = new RoadArc(HighwayGeometry.AvenueCenterline(segment));
            float start = _previewStartJoin?.TrimB ?? 0f;
            float end = arc.Length - (_previewEndJoin?.TrimB ?? 0f);
            int steps = Mathf.Max(1, Mathf.CeilToInt((end - start) * 12f));
            var previous = OnRoad(start);
            for (int i = 1; i <= steps && end > start; i++)
            {
                var next = OnRoad(Mathf.Lerp(start, end, i / (float)steps));
                Draw(previous, next, i);
                previous = next;
            }
            DrawJoin(_previewStartJoin);
            DrawJoin(_previewEndJoin);

            RoadEndJoin.CrossSection OnRoad(float d) =>
                new RoadEndJoin.CrossSection(arc.Sample(d, out var heading), heading, segment.wideAvenue ? 1f : 0f);

            void DrawJoin(RoadEndJoin join)
            {
                if (join == null) return;
                var from = join.Section(0f);
                for (int i = 1; i <= join.Steps; i++)
                {
                    var to = join.Section(i / (float)join.Steps);
                    Draw(from, to, i);
                    from = to;
                }
            }

            void Draw(RoadEndJoin.CrossSection a, RoadEndJoin.CrossSection b, int step)
            {
                var tint = CurvePreviewColor((int)a.Center.X, (int)a.Center.Z, valid);
                _constructionGhost.AddQuad(PreviewCurvePoint(a.At(-a.Shoulder), 0f),
                    PreviewCurvePoint(a.At(a.Shoulder), 0f), PreviewCurvePoint(b.At(b.Shoulder), 0f),
                    PreviewCurvePoint(b.At(-b.Shoulder), 0f), Vector3.up, tint);
                if ((step / 3 & 1) == 0)
                    AddPreviewStripe(PreviewCurvePoint(a.Center, 0f), PreviewCurvePoint(b.Center, 0f),
                        new Vector3(a.Forward.Z, 0f, -a.Forward.X), new Vector3(b.Forward.Z, 0f, -b.Forward.X));
            }
        }

        private Color32 CurvePreviewColor(int x, int z, bool valid)
        {
            bool good = valid || _blockedRoadTiles.Count > 0 && CitySimulation.IsInBounds(x, z) &&
                !_blockedRoadTiles.Contains(CitySimulation.CellIndex(x, z));
            Color32 tint = good ? UiTheme.Valid : UiTheme.Error;
            tint.a = 168;
            return tint;
        }

        private Vector3 PreviewCurvePoint(RoadPoint p, float t)
        {
            float x = p.X * CellSize, z = p.Z * CellSize;
            float y = _elevatedCurvePreview != null && _elevatedCurvePreview.FitsRamps
                ? _elevatedCurvePreview.Height(t) : WorldTerrain.SurfaceY(x, z, CellSize);
            return new Vector3(x, y + ConstructionGhostLift, z);
        }

        private void AddPreviewStripe(Vector3 a, Vector3 b, Vector3 sideA, Vector3 sideB)
        {
            Vector3 lift = Vector3.up * .04f;
            Vector3 leftA = sideA * .055f, leftB = sideB * .055f;
            _constructionGhost.AddQuad(a - leftA + lift, a + leftA + lift, b + leftB + lift, b - leftB + lift,
                Vector3.up, new Color32(255, 255, 255, 205));
        }

        private void DrawWideCurvePreview(HighwayGeometry shape, bool valid, bool avenue)
        {
            float half = avenue ? HighwayGeometry.AvenueHalfWidth : HighwayGeometry.HalfWidth;
            Span<RoadPoint> quad = stackalloc RoadPoint[4];
            Span<RoadPoint> clipped = stackalloc RoadPoint[8];
            foreach (var (key, slice) in shape.Tiles)
            {
                int x = key / GridSize, z = key % GridSize;
                Color32 color = CurvePreviewColor(x, z, valid);
                for (int i = slice.First; i <= slice.Last; i++)
                {
                    shape.Quad(i, -half, half, quad);
                    int count = HighwayGeometry.ClipToTile(quad, x, z, clipped);
                    if (count < 3) continue;
                    float t0 = (float)i / shape.Steps, t1 = (float)(i + 1) / shape.Steps;
                    RoadPoint cross = shape.Offset(t1, 0f, out _) - shape.Offset(t0, 0f, out _);
                    RoadPoint start = shape.Offset(t0, 0f, out _);
                    Vector3 first = Point(clipped[0]);
                    for (int j = 2; j < count; j++)
                        _constructionGhost.AddTriangle(first, Point(clipped[j - 1]), Point(clipped[j]), Vector3.up, color);

                    Vector3 Point(RoadPoint p)
                    {
                        float along = Mathf.Clamp01(RoadPoint.Dot(p - start, cross) / Mathf.Max(.00001f, cross.LengthSquared));
                        return PreviewCurvePoint(p, Mathf.Lerp(t0, t1, along));
                    }
                }
            }

            float lane = avenue ? .45f : HighwayGeometry.LaneDivider;
            for (int i = 0; i < shape.Steps; i++)
            {
                float t0 = (float)i / shape.Steps, t1 = (float)(i + 1) / shape.Steps;
                if ((i % 8) < 4)
                {
                    Stripe(lane);
                    Stripe(-lane);
                }
                if (i % 16 == 6)
                {
                    Arrow(half * .72f, 1f);
                    Arrow(-half * .72f, -1f);
                }

                void Stripe(float offset)
                {
                    Vector3 a = PreviewCurvePoint(shape.Offset(t0, offset, out var tangentA), t0);
                    Vector3 b = PreviewCurvePoint(shape.Offset(t1, offset, out var tangentB), t1);
                    AddPreviewStripe(a, b, new Vector3(tangentA.Right.X, 0f, tangentA.Right.Z),
                        new Vector3(tangentB.Right.X, 0f, tangentB.Right.Z));
                }

                void Arrow(float offset, float sign)
                {
                    float t = (t0 + t1) * .5f;
                    Vector3 p = PreviewCurvePoint(shape.Offset(t, offset, out var tangent), t) + Vector3.up * .04f;
                    AddConstructionArrow(p, new Vector3(tangent.X * sign, 0f, tangent.Z * sign),
                        new Color32(255, 255, 255, 230));
                }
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
