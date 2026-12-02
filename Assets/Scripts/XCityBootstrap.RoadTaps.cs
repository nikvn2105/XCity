using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    // Roads use two endpoints and a shared curvature slider. Rail keeps its own optional bend tap.
    public partial class XCityBootstrap
    {
        private Vector2Int? _roadAnchor;
        private RoadPoint? _streetAnchor, _streetEnd;
        private bool _roadPlacementDrag;
        private MeshRenderer _roadAnchorMarker;
        private readonly MeshRenderer[] _roadGuides = new MeshRenderer[2];
        private readonly Mesh[] _roadGuideMeshes = new Mesh[2];
        private readonly MeshBuilder _roadGuideBuilder = new MeshBuilder();
        private const int RoadGuideCells = 60;
        private const float RailModeWidth = 2f * (UiTheme.MinTouch + 24f) + 3f * UiTheme.SpaceMedium;
        private bool _curveRails;
        private Vector2Int? _roadBend;
        private MeshRenderer _roadBendMarker;
        private RectTransform _roadCurvaturePanel;
        private Button _railCurveToggle;
        private Text _railCurveLabel;
        private RectTransform _railCurvePanel;
        private Slider _roadBendSlider;
        private float _roadBendAmount;
        private HighwayGeometry _wideCurvePreview;
        private ElevatedHighway _elevatedCurvePreview;
        private readonly HashSet<int> _blockedRoadTiles = new HashSet<int>();
        private readonly HashSet<(int X, int Z)> _straightRoadTiles = new HashSet<(int X, int Z)>();
        private bool _straightPairedRoad;
        private string _curveIssue;
        private Vector2Int? _curvePreviewEnd;
        private List<(int X, int Z)> _curvePreviewPath;
        private int _avenuePreviewCount;
        private byte _highwayLevel;
        private HighwayDeckQuote _deckQuote;
        private bool BuildingElevatedHighway => _activeTool == BuildTool.Road &&
            _activeRoadType == RoadType.Highway && _highwayLevel > 0;

        private bool UsingRailCurve => _activeTool == BuildTool.Rail && _curveRails;
        private bool UsingFreeStreet => _activeTool == BuildTool.Road && _activeRoadType == RoadType.Street;

        private RoadSegment RoadCurve(Vector2Int start, Vector2Int end)
        {
            if (_activeTool == BuildTool.Road)
            {
                if (UsingFreeStreet && _streetAnchor is RoadPoint first && _streetEnd is RoadPoint last)
                    return RoadSegment.FromBend(first, last, RoadType.Street, _roadBendAmount);
                return RoadSegment.FromBend(start.x, start.y, end.x, end.y, _activeRoadType, _roadBendAmount);
            }

            // Before the bend is chosen, a midpoint control point makes the guide straight.
            float cx = _roadBend.HasValue ? _roadBend.Value.x : (start.x + end.x) * 0.5f;
            float cz = _roadBend.HasValue ? _roadBend.Value.y : (start.y + end.y) * 0.5f;
            return new RoadSegment(start.x + 0.5f, start.y + 0.5f, cx + 0.5f, cz + 0.5f,
                end.x + 0.5f, end.y + 0.5f, _activeRoadType);
        }

        private void UpdateRailCurvePreview(Vector2 position)
        {
            if (!_roadAnchor.HasValue) return;
            if (TryGetCell(position, out var end))
            {
                if (end == _roadAnchor.Value) HideCurvePreview();
                else if (SetCurvePreviewEnd(end, onMap: true)) RefreshHUD();
                return;
            }

            // The rasterizer rejects off-map endpoints. Show just the rejected tile in that case.
            Ray ray = _cam.ScreenPointToRay(position);
            Plane plane = new Plane(Vector3.up, new Vector3(0f, BridgeProfile.WaterSurface, 0f));
            if (!plane.Raycast(ray, out float distance))
            {
                HideCurvePreview();
                return;
            }
            Vector3 point = ray.GetPoint(distance);
            end = new Vector2Int(Mathf.FloorToInt(point.x / CellSize), Mathf.FloorToInt(point.z / CellSize));
            if (SetCurvePreviewEnd(end, onMap: false)) RefreshHUD();
        }

        private bool TryGetGroundPoint(Vector2 screen, out RoadPoint point, out Vector2Int cell)
        {
            point = default;
            cell = default;
            Ray ray = _cam.ScreenPointToRay(screen);
            var water = new Plane(Vector3.up, new Vector3(0f, BridgeProfile.WaterSurface, 0f));
            if (!water.Raycast(ray, out float distance) ||
                !TryPickTerrain(ray, distance, out cell, out float nearest)) return false;
            Vector3 hit = ray.GetPoint(nearest);
            point = new RoadPoint(hit.x / CellSize, hit.z / CellSize);
            return true;
        }

        private RoadPoint RoadPlacementPoint(RoadPoint point, Vector2Int cell)
        {
            if (!UsingFreeStreet) return new RoadPoint(cell.x + .5f, cell.y + .5f);
            return _city.RoadCurves.TryProjectStreet(point, .6f, out var snap, out _, out _) ? snap : point;
        }

        private static Vector2Int RoadPlacementCell(RoadPoint point) =>
            new Vector2Int(Mathf.FloorToInt(point.X), Mathf.FloorToInt(point.Z));

        private bool StartRoadPlacement(Vector2 screen)
        {
            if (!TryGetGroundPoint(screen, out var point, out var cell) || !WorldTerrain.IsLand(cell.x, cell.y))
                return false;
            point = RoadPlacementPoint(point, cell);
            SetRoadAnchor(RoadPlacementCell(point), point);
            return true;
        }

        private void UpdateRoadPlacement(Vector2 screen)
        {
            if (!_roadPlacementDrag && IsPanMovement(screen))
            {
                _roadPlacementDrag = true;
                if (!StartRoadPlacement(_gestureStart))
                {
                    ClearRoadAnchor();
                    return;
                }
            }
            if (!_streetAnchor.HasValue) return;
            if (!TryGetGroundPoint(screen, out var point, out var cell))
            {
                HideCurvePreview();
                return;
            }
            point = RoadPlacementPoint(point, cell);
            if ((point - _streetAnchor.Value).LengthSquared < .04f)
            {
                HideCurvePreview();
                return;
            }
            if (_streetEnd is RoadPoint previous && (point - previous).LengthSquared < .0001f) return;
            SetRoadPlacementEnd(point);
            ShowConstructionDirections(_curveIssue == null);
            RefreshHUD();
        }

        private void SetRoadPlacementEnd(RoadPoint point)
        {
            _streetEnd = point;
            _curvePreviewEnd = RoadPlacementCell(point);
            _curvePreviewPath = CitySimulation.RasterizeSegment(RoadCurve(_roadAnchor.Value, _curvePreviewEnd.Value));
            RefreshCurvePreview();
        }

        private void FinishRoadPlacement(Vector2 screen)
        {
            if (_streetAnchor.HasValue || IsPanMovement(screen)) UpdateRoadPlacement(screen);
            else StartRoadPlacement(screen);
            if (!_streetEnd.HasValue)
            {
                CancelGesture();
                RefreshHUD();
                return;
            }
            StageBuild(PendingBuild.Curve);
            if (_quickBuild && _roadPlacementDrag) ConfirmBuildReview();
        }

        private bool SetCurvePreviewEnd(Vector2Int end, bool onMap)
        {
            if (_curvePreviewEnd == end && (_curvePreviewPath != null) == onMap) return false;
            _curvePreviewEnd = end;
            _curvePreviewPath = onMap ? CitySimulation.RasterizeSegment(RoadCurve(_roadAnchor.Value, end)) : null;
            RefreshCurvePreview();
            return true;
        }

        private void HideCurvePreview()
        {
            if (!_curvePreviewEnd.HasValue) return;
            HideStreetPreview();
            _stroke.Clear();
            _strokeCells.Clear();
            _curvePreviewEnd = null;
            _curvePreviewPath = null;
            _streetEnd = null;
            if (_activeTool == BuildTool.Road && _constructionGhostRenderer != null) _constructionGhostRenderer.enabled = false;
            RefreshHUD();
        }

        private bool RefreshCurvePreview()
        {
            HideStreetPreview();
            _stroke.Clear();
            _strokeCells.Clear();
            _strokeCost = 0;
            _strokeOverBudget = false;
            _curveIssue = UiText.CurveFailed;
            _wideCurvePreview = null;
            _elevatedCurvePreview = null;
            _straightPairedRoad = false;
            _blockedRoadTiles.Clear();
            if (BuildingElevatedHighway) _deckQuote = HighwayDeckQuote.Geometry;

            if (_curvePreviewPath == null || _curvePreviewPath.Count < (_activeTool == BuildTool.Road ? 2 : 1))
            {
                Vector2Int end = _curvePreviewEnd.Value;
                _stroke.Add(end);
                ShowStreetPreview(0, end, _invalidPreviewMat, PreviewRise(end));
                return false;
            }

            if (_activeTool == BuildTool.Road)
                return RefreshSliderRoadQuote(RoadCurve(_roadAnchor.Value, _curvePreviewEnd.Value));

            if (_activeTool == BuildTool.Rail)
            {
                bool ready = _city.TryQuoteRailCurve(RoadCurve(_roadAnchor.Value, _curvePreviewEnd.Value),
                    out var cells, out _strokeCost);
                _strokeOverBudget = _strokeCost > _city.Money;
                bool valid = ready && !_strokeOverBudget;
                List<(int X, int Z)> display = cells.Count > 0 ? cells : _curvePreviewPath;
                foreach (var (x, z) in display)
                {
                    var tile = new Vector2Int(x, z);
                    if (!_strokeCells.Add(tile)) continue;
                    ShowStreetPreview(_stroke.Count, tile, valid ? _roadPreviewMat : _invalidPreviewMat, PreviewRise(tile));
                    _stroke.Add(tile);
                }
                return valid;
            }

            return false;
        }

        private bool RefreshSliderRoadQuote(RoadSegment segment)
        {
            _straightPairedRoad = _roadBendAmount == 0f &&
                (_activeRoadType is RoadType.Avenue or RoadType.Pedestrian) &&
                (segment.ax == segment.bx || segment.az == segment.bz);
            if (_straightPairedRoad) return RefreshStraightPairedRoad();

            if (_activeRoadType == RoadType.Highway)
            {
                bool ready;
                if (BuildingElevatedHighway)
                {
                    _deckQuote = _city.QuoteElevatedHighway(segment, _highwayLevel, out _elevatedCurvePreview,
                        out _wideCurvePreview, out _strokeCost, _blockedRoadTiles);
                    ready = _deckQuote == HighwayDeckQuote.Ready;
                    _curveIssue = ready ? null : UiText.ElevatedHighwayError(_deckQuote);
                }
                else
                {
                    ready = _city.QuoteHighway(segment, out _wideCurvePreview, out _strokeCost,
                        _blockedRoadTiles, out LotIssue issue);
                    _curveIssue = ready ? null : _wideCurvePreview == null ? UiText.HighwayCurveBlocked : UiText.CurveRoadIssue(issue);
                }
                if (!ready && !segment.SliderRadiusFits()) _curveIssue = UiText.CurveTooSharp;
                if (_wideCurvePreview != null)
                    ShowHighwayPreviewTiles(_wideCurvePreview, _elevatedCurvePreview, ready, highlightBlocked: true);
                return ready;
            }

            if (!segment.SliderRadiusFits())
            {
                _curveIssue = UiText.CurveTooSharp;
                return false;
            }
            if (segment.wideAvenue && !HighwayGeometry.TryCreateAvenue(segment, out _wideCurvePreview))
            {
                _curveIssue = UiText.WideAvenueBlocked;
                return false;
            }

            LotIssue issueFound = LotIssue.None;
            bool changed = false;
            if (_wideCurvePreview != null)
            {
                foreach (int key in _wideCurvePreview.Tiles.Keys)
                    CheckTile(key / GridSize, key % GridSize, RoadConnections.None);
            }
            else
            {
                var exit = RoadConnections.None;
                for (int i = 0; i < _curvePreviewPath.Count; i++)
                {
                    var (x, z) = _curvePreviewPath[i];
                    if (i + 1 < _curvePreviewPath.Count)
                    {
                        var (nextX, nextZ) = _curvePreviewPath[i + 1];
                        exit = RoadCatalog.ExitForStep(_activeRoadType, nextX - x, nextZ - z, exit);
                    }
                    if (_strokeCells.Add(new Vector2Int(x, z))) CheckTile(x, z, exit);
                }
            }

            _strokeOverBudget = _strokeCost > _city.Money || _city.IsBankrupt;
            if (issueFound == LotIssue.None)
                issueFound = _strokeOverBudget ? LotIssue.Funds : !changed ? LotIssue.Unavailable : LotIssue.None;
            bool valid = issueFound == LotIssue.None;
            if (_wideCurvePreview != null) ShowHighwayPreviewTiles(_wideCurvePreview, null, valid, highlightBlocked: true);
            else
                for (int i = 0; i < _stroke.Count; i++)
                {
                    var tile = _stroke[i];
                    bool good = valid || _blockedRoadTiles.Count > 0 && !_blockedRoadTiles.Contains(CitySimulation.CellIndex(tile.x, tile.y));
                    ShowStreetPreview(i, tile, good ? _roadPreviewMat : _invalidPreviewMat, PreviewRise(tile));
                }
            _curveIssue = valid ? null : UiText.CurveRoadIssue(issueFound);
            return valid;

            void CheckTile(int x, int z, RoadConnections exit)
            {
                if (_wideCurvePreview == null) _stroke.Add(new Vector2Int(x, z));
                LotIssue issue = _city.QuoteSliderRoadTile(x, z, _activeRoadType, exit, out int cost);
                if (issue != LotIssue.None)
                {
                    if (issueFound == LotIssue.None) issueFound = issue;
                    _blockedRoadTiles.Add(CitySimulation.CellIndex(x, z));
                    return;
                }
                _strokeCost += cost;
                CityCell cell = _city.GetCell(x, z);
                changed |= cell.Type != CellType.Road || cell.RoadType != _activeRoadType || cell.OneWayExit != exit;
            }
        }

        private bool RefreshStraightPairedRoad()
        {
            bool fits = _city.GetAvenueFootprint(_curvePreviewPath, _straightRoadTiles, _activeRoadType);
            bool changed = false;
            int index = 0;
            foreach (var (x, z) in _straightRoadTiles)
            {
                bool valid = _city.TryQuoteAvenueTile(x, z, out int cost, _activeRoadType, _straightRoadTiles) &&
                    CitySimulation.IsBuildable(x, z, CellType.Road);
                _strokeCost += cost;
                fits &= valid;
                if (CitySimulation.IsInBounds(x, z))
                {
                    CityCell cell = _city.GetCell(x, z);
                    changed |= cell.Type != CellType.Road || cell.RoadType != _activeRoadType;
                    var tile = new Vector2Int(x, z);
                    ShowStreetPreview(index++, tile, valid ? _roadPreviewMat : _invalidPreviewMat, PreviewRise(tile));
                }
            }
            _avenuePreviewCount = index;
            _strokeOverBudget = _strokeCost > _city.Money || _city.IsBankrupt;
            if (_strokeOverBudget)
                for (int i = 0; i < index; i++) _roadMarkers[i].sharedMaterial = _invalidPreviewMat;
            _curveIssue = !fits ? UiText.WideAvenueBlocked : _strokeOverBudget ? UiText.BuildingLotIssue(LotIssue.Funds) :
                !changed ? UiText.CurveRoadIssue(LotIssue.Unavailable) : null;
            return _curveIssue == null && index > 0;
        }

        private void ShowHighwayPreviewTiles(HighwayGeometry geometry, ElevatedHighway deck, bool ready, bool highlightBlocked = false)
        {
            int index = 0;
            foreach (var (key, slice) in geometry.Tiles)
            {
                var tile = new Vector2Int(key / GridSize, key % GridSize);
                float rise = PreviewRise(tile);
                if (deck != null && deck.FitsRamps)
                {
                    float t = (slice.First + slice.Last + 1f) * .5f / geometry.Steps;
                    rise += Mathf.Max(0f, deck.Height(t) - WorldTerrain.SurfaceY(tile.x, tile.y));
                }
                bool valid = ready || highlightBlocked && _blockedRoadTiles.Count > 0 && !_blockedRoadTiles.Contains(key);
                ShowStreetPreview(index++, tile, valid ? _roadPreviewMat : _invalidPreviewMat, rise);
            }
            _avenuePreviewCount = index;
        }

        private void HandleRailTap(Vector2Int cell)
        {
            if (!_roadAnchor.HasValue)
            {
                SetRoadAnchor(cell);
                if (UsingRailCurve) RefreshHUD();
                return;
            }

            Vector2Int start = _roadAnchor.Value;
            if (cell == start)
            {
                ClearRoadAnchor();
                if (UsingRailCurve) RefreshHUD();
                return;
            }

            if (UsingRailCurve)
            {
                if (!_roadBend.HasValue)
                {
                    SetRoadBend(cell);
                    HideCurvePreview();
                    RefreshHUD();
                    return;
                }
                SetCurvePreviewEnd(cell, onMap: true);
                StageBuild(PendingBuild.Curve);
                return;
            }

            // Straight rail taps lay an L-shaped path from the anchor.
            HideStreetPreview();
            _stroke.Clear();
            _strokeCells.Clear();
            _quotedBridges.Clear();
            _strokeCost = 0;
            _strokeOverBudget = false;
            Vector2Int corner = Mathf.Abs(cell.x - start.x) >= Mathf.Abs(cell.y - start.y)
                ? new Vector2Int(cell.x, start.y)
                : new Vector2Int(start.x, cell.y);
            AddStrokeSample(start);
            AddStrokeSample(corner);
            AddStrokeSample(cell);
            StageStroke(cell);
        }

        private void SetRoadAnchor(Vector2Int cell, RoadPoint? streetPoint = null)
        {
            if (_roadAnchorMarker == null)
            {
                CreateStreetMarker();
                _roadAnchorMarker = _roadMarkers[_roadMarkers.Count - 1];
                _roadMarkers.RemoveAt(_roadMarkers.Count - 1);
                _roadAnchorMarker.name = "RoadAnchor";
                _roadAnchorMarker.transform.localScale = new Vector3(CellSize * 0.6f, 0.5f, CellSize * 0.6f);
            }
            _roadAnchor = cell;
            _streetAnchor = streetPoint;
            _roadBendAmount = 0f;
            _roadAnchorMarker.transform.position = new Vector3((cell.x + 0.5f) * CellSize, PreviewRise(cell) + 0.3f, (cell.y + 0.5f) * CellSize);
            _roadAnchorMarker.transform.rotation = TerrainRotation(WorldTerrain.GetSurface(cell.x, cell.y));
            _roadAnchorMarker.gameObject.SetActive(true);
            if (streetPoint is RoadPoint point)
            {
                _roadAnchorMarker.transform.position = new Vector3(point.X * CellSize,
                    WorldTerrain.SurfaceY(point.X * CellSize, point.Z * CellSize, CellSize) + .3f, point.Z * CellSize);
                return;
            }
            // Alignment guides along the anchor's row and column, so the next tap lands straight.
            for (int axis = 0; axis < 2; axis++)
                UpdateRoadGuide(cell, axis == 0);
        }

        private void UpdateRoadGuide(Vector2Int cell, bool alongX)
        {
            int axis = alongX ? 0 : 1;
            if (_roadGuides[axis] == null)
            {
                var guide = new GameObject("RoadGuide");
                guide.transform.SetParent(transform, false);
                _roadGuideMeshes[axis] = new Mesh { name = "RoadGuide" };
                _roadGuideMeshes[axis].MarkDynamic();
                guide.AddComponent<MeshFilter>().sharedMesh = _roadGuideMeshes[axis];
                _roadGuides[axis] = guide.AddComponent<MeshRenderer>();
                _roadGuides[axis].sharedMaterial = _roadPreviewMat;
                _roadGuides[axis].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            _roadGuideBuilder.Clear();
            int anchor = alongX ? cell.x : cell.y;
            for (int i = Mathf.Max(0, anchor - RoadGuideCells); i <= Mathf.Min(GridSize - 1, anchor + RoadGuideCells); i++)
            {
                int x = alongX ? i : cell.x, z = alongX ? cell.y : i;
                if ((uint)x >= GridSize || (uint)z >= GridSize) continue;
                if (!WorldTerrain.IsLand(x, z)) continue;
                TerrainPatch surface = WorldTerrain.GetSurface(x, z);
                if (alongX) Strip(0f, 0.46f, 1f, 0.54f);
                else Strip(0.46f, 0f, 0.54f, 1f);

                void Strip(float u0, float v0, float u1, float v1) =>
                    _roadGuideBuilder.AddQuad(Point(u0, v0), Point(u0, v1), Point(u1, v1), Point(u1, v0),
                        Vector3.up, Color.white);

                Vector3 Point(float u, float v) => new Vector3((x + u) * CellSize, surface.Sample(u, v) + 0.10f, (z + v) * CellSize);
            }
            _roadGuideBuilder.ApplyTo(_roadGuideMeshes[axis]);
            _roadGuides[axis].gameObject.SetActive(true);
        }

        private void SetRoadBend(Vector2Int cell)
        {
            if (_roadBendMarker == null)
            {
                CreateStreetMarker();
                _roadBendMarker = _roadMarkers[_roadMarkers.Count - 1];
                _roadMarkers.RemoveAt(_roadMarkers.Count - 1);
                _roadBendMarker.name = "RoadBend";
                _roadBendMarker.transform.localScale = new Vector3(CellSize * 0.35f, 0.9f, CellSize * 0.35f);
            }
            _roadBend = cell;
            _roadBendMarker.transform.position = new Vector3((cell.x + 0.5f) * CellSize, PreviewRise(cell) + 0.45f, (cell.y + 0.5f) * CellSize);
            _roadBendMarker.gameObject.SetActive(true);
        }

        private void ClearRoadBend()
        {
            _roadBend = null;
            if (_roadBendMarker != null) _roadBendMarker.gameObject.SetActive(false);
        }

        private void SetupCurvatureControls()
        {
            _roadCurvaturePanel = CreatePanel(_safeAreaRoot, "RoadCurvature", new Vector2(.15f, 0f), new Vector2(1f, 0f),
                Vector2.zero, Vector2.zero, UiTheme.PanelSolid).GetComponent<RectTransform>();
            UiTheme.Round(_roadCurvaturePanel.GetComponent<Image>(), UiTheme.PanelRadius);
            var row = BuildRect(_roadCurvaturePanel, "Curvature", Vector2.zero, Vector2.one,
                new Vector2(UiTheme.SpaceMedium, 4f), new Vector2(-UiTheme.SpaceMedium, -4f));
            _roadBendSlider = CreateUiLabeledSlider(row, UiText.UnifiedRampCurve, -RoadSegment.MaxSliderBend,
                RoadSegment.MaxSliderBend, 0f, SetRoadCurvature, wholeNumbers: true);

            _railCurvePanel = CreatePanel(_safeAreaRoot, "RailCurveMode", new Vector2(.15f, 0f), new Vector2(.15f, 0f),
                Vector2.zero, Vector2.right * RailModeWidth, UiTheme.PanelSolid).GetComponent<RectTransform>();
            UiTheme.Round(_railCurvePanel.GetComponent<Image>(), UiTheme.PanelRadius);
            var railControls = BuildRect(_railCurvePanel, "Controls", Vector2.zero, Vector2.one,
                new Vector2(UiTheme.SpaceMedium, 4f), new Vector2(-UiTheme.SpaceMedium, -4f));
            _railCurveToggle = CreateUiSecondaryButton(railControls, UiText.RailCurveOn, ToggleRailCurve);
            _railCurveLabel = _railCurveToggle.GetComponentInChildren<Text>();
        }

        private void ToggleRailCurve()
        {
            if (_buildViewOnly || _openBuildCategory != null || _activeTool != BuildTool.Rail) return;
            CancelGesture();
            _curveRails = !_curveRails;
            ClearRoadAnchor();
            RefreshHUD();
        }

        private void SetRoadCurvature(float value)
        {
            if (_pendingBuild != PendingBuild.Curve || _activeTool != BuildTool.Road ||
                _buildViewOnly || _roadBendAmount == value) return;
            _roadBendAmount = value;
            if (_curvePreviewEnd is Vector2Int end && CitySimulation.IsInBounds(end.x, end.y))
                _curvePreviewPath = CitySimulation.RasterizeSegment(RoadCurve(_roadAnchor.Value, end));
            RefreshBuildReview();
        }

        private void RefreshCurvatureControls()
        {
            if (_roadCurvaturePanel == null) return;
            bool placing = !_buildViewOnly && _openBuildCategory == null;
            bool reviewing = _pendingBuild is PendingBuild.Stroke or PendingBuild.Curve;
            bool showRoad = placing && _activeTool == BuildTool.Road && _pendingBuild == PendingBuild.Curve;
            bool showRail = placing && _activeTool == BuildTool.Rail;
            if (_roadCurvaturePanel.gameObject.activeSelf != showRoad) _roadCurvaturePanel.gameObject.SetActive(showRoad);
            if (_railCurvePanel.gameObject.activeSelf != showRail) _railCurvePanel.gameObject.SetActive(showRail);
            if (!showRoad && !showRail) return;

            float bottom = reviewing ? BuildBarTop + UiTheme.MinTouch + 3f * UiTheme.SpaceMedium + 35f : BuildBarTop + UiTheme.SpaceMedium;
            var panel = showRoad ? _roadCurvaturePanel : _railCurvePanel;
            var min = new Vector2(0f, bottom);
            var max = new Vector2(showRoad ? -BuildPanelRightInset : RailModeWidth, bottom + UiTheme.MinTouch + 8f);
            if (panel.offsetMin != min) panel.offsetMin = min;
            if (panel.offsetMax != max) panel.offsetMax = max;
            if (showRoad) _roadBendSlider.SetValueWithoutNotify(_roadBendAmount);
            else _railCurveLabel.text = _curveRails ? UiText.RailCurveOff : UiText.RailCurveOn;
        }

        private void ClearRoadAnchor()
        {
            _roadAnchor = null;
            _streetAnchor = null;
            _roadBendAmount = 0f;
            ClearRoadBend();
            if (_roadAnchorMarker != null) _roadAnchorMarker.gameObject.SetActive(false);
            foreach (MeshRenderer guide in _roadGuides)
                if (guide != null) guide.gameObject.SetActive(false);
            HideCurvePreview();
        }

        private string CurveHint => !_roadAnchor.HasValue ? UiText.CurveTapStart :
            _activeTool == BuildTool.Rail && !_roadBend.HasValue ? UiText.CurveTapBend : UiText.CurveTapEnd;

        private string RoadHint => _roadAnchor.HasValue ? UiText.RoadTapEnd : UiText.RoadTapStart;
    }
}
