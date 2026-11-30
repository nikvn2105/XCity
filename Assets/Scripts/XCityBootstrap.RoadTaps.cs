using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    // Road by taps: the first tap sets a start point, each next tap builds an L-shaped road to it
    // (longer side first) and becomes the new start. Tapping the start again stops. Dragging still
    // draws freehand roads. Curve mode (phase 4c): start, bend, end — three taps build one curved segment.
    public partial class XCityBootstrap
    {
        private Vector2Int? _roadAnchor;
        private MeshRenderer _roadAnchorMarker;
        private readonly MeshRenderer[] _roadGuides = new MeshRenderer[2];
        private readonly Mesh[] _roadGuideMeshes = new Mesh[2];
        private readonly MeshBuilder _roadGuideBuilder = new MeshBuilder();
        private const int RoadGuideCells = 60;
        private bool _curveRoads, _curveRails;
        private Vector2Int? _roadBend;
        private MeshRenderer _roadBendMarker;
        private Button _curveToggle;
        private Text _curveToggleText;
        private Vector2Int? _curvePreviewEnd;
        private List<(int X, int Z)> _curvePreviewPath;
        private readonly HashSet<(int X, int Z)> _avenueFootprint = new HashSet<(int X, int Z)>();
        private int _avenuePreviewCount;
        private bool _avenueBlocked;
        private byte _highwayLevel;
        private HighwayDeckQuote _deckQuote;
        private bool BuildingElevatedHighway => _activeTool == BuildTool.Road &&
            _activeRoadType == RoadType.Highway && _highwayLevel > 0;

        private bool UsingCurveTool => _activeTool == BuildTool.Road && _curveRoads ||
            _activeTool == BuildTool.Rail && _curveRails;
        private bool UsingWideAvenueTool => _activeTool == BuildTool.Road && !_curveRoads && RoadCatalog.IsPaired(_activeRoadType);

        private void RefreshAvenuePreview()
        {
            HideStreetPreview();
            _strokeCost = 0;
            if (_activeRoadType == RoadType.Highway)
            {
                RoadSegment segment = default;
                bool straight = CitySimulation.TryHighwayPath(GetStrokeCells(), out segment);
                if (!straight) _deckQuote = HighwayDeckQuote.Geometry;
                _avenueBlocked = !straight || !ShowHighwayPreview(segment);
                if (!straight && _stroke.Count != 0)
                {
                    var end = _stroke[_stroke.Count - 1];
                    ShowStreetPreview(0, end, _invalidPreviewMat, PreviewRise(end));
                    _avenuePreviewCount = 1;
                }
                return;
            }
            _avenueBlocked = !_city.GetAvenueFootprint(GetStrokeCells(), _avenueFootprint, _activeRoadType);
            foreach (var (x, z) in _avenueFootprint)
            {
                bool valid = _city.TryQuoteAvenueTile(x, z, out int cost, _activeRoadType, _avenueFootprint);
                _strokeCost += cost;
                _avenueBlocked |= !valid;
                var tile = new Vector2Int(x, z);
                ShowStreetPreview(_avenuePreviewCount++, tile, valid ? _roadPreviewMat : _invalidPreviewMat, PreviewRise(tile));
            }
            _strokeOverBudget = _strokeCost > _city.Money;
            if (_strokeOverBudget)
                for (int i = 0; i < _avenuePreviewCount; i++)
                    _roadMarkers[i].sharedMaterial = _invalidPreviewMat;
        }

        private RoadSegment RoadCurve(Vector2Int start, Vector2Int end)
        {
            // Before the bend is chosen, a midpoint control point makes the guide straight.
            float cx = _roadBend.HasValue ? _roadBend.Value.x : (start.x + end.x) * 0.5f;
            float cz = _roadBend.HasValue ? _roadBend.Value.y : (start.y + end.y) * 0.5f;
            return new RoadSegment(start.x + 0.5f, start.y + 0.5f, cx + 0.5f, cz + 0.5f,
                end.x + 0.5f, end.y + 0.5f, _activeRoadType);
        }

        private void UpdateCurvePreview(Vector2 position)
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

        private bool SetCurvePreviewEnd(Vector2Int end, bool onMap)
        {
            if (_curvePreviewEnd == end && (_curvePreviewPath != null) == onMap) return false;
            _curvePreviewEnd = end;
            _curvePreviewPath = onMap ? CitySimulation.RasterizeSegment(RoadCurve(_roadAnchor.Value, end)) : null;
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
            RefreshHUD();
        }

        private bool RefreshCurvePreview()
        {
            HideStreetPreview();
            _stroke.Clear();
            _strokeCells.Clear();
            _strokeCost = 0;
            _strokeOverBudget = false;
            if (BuildingElevatedHighway) _deckQuote = HighwayDeckQuote.Geometry;

            if (_curvePreviewPath == null || _curvePreviewPath.Count == 0)
            {
                Vector2Int end = _curvePreviewEnd.Value;
                _stroke.Add(end);
                ShowStreetPreview(0, end, _invalidPreviewMat, PreviewRise(end));
                return false;
            }

            if (_activeTool == BuildTool.Road && _activeRoadType == RoadType.Highway)
                return ShowHighwayPreview(RoadCurve(_roadAnchor.Value, _curvePreviewEnd.Value), _curvePreviewPath);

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

            bool buildable = _curvePreviewPath.Count >= 2;
            var exit = RoadConnections.None;
            for (int i = 0; i < _curvePreviewPath.Count; i++)
            {
                var (x, z) = _curvePreviewPath[i];
                if (i + 1 < _curvePreviewPath.Count)
                {
                    var (nextX, nextZ) = _curvePreviewPath[i + 1];
                    exit = RoadCatalog.ExitForStep(_activeRoadType, nextX - x, nextZ - z, exit);
                }

                var tile = new Vector2Int(x, z);
                if (!_strokeCells.Add(tile)) continue;
                CityCell cell = _city.GetCell(x, z);
                bool valid = WorldTerrain.IsLand(x, z) && !cell.IsBridge &&
                    (cell.Type == CellType.Empty || cell.Type == CellType.Road);
                if (valid && _city.TryQuoteCell(x, z, CellType.Road, BuildingModel.Default,
                    out int cost, out _, roadType: _activeRoadType, exit: exit))
                    _strokeCost += cost;
                buildable &= valid;
                ShowStreetPreview(_stroke.Count, tile, valid ? _roadPreviewMat : _invalidPreviewMat, PreviewRise(tile));
                _stroke.Add(tile);
            }

            _strokeOverBudget = _strokeCost > _city.Money;
            if (_strokeOverBudget)
                for (int i = 0; i < _stroke.Count; i++)
                    _roadMarkers[i].sharedMaterial = _invalidPreviewMat;
            return buildable && !_strokeOverBudget && !_city.IsBankrupt;
        }

        private bool ShowHighwayPreview(RoadSegment segment, List<(int X, int Z)> fallback = null)
        {
            ElevatedHighway deck = null;
            HighwayGeometry geometry;
            bool ready;
            if (BuildingElevatedHighway)
            {
                _deckQuote = _city.QuoteElevatedHighway(segment, _highwayLevel, out deck, out geometry, out _strokeCost);
                ready = _deckQuote == HighwayDeckQuote.Ready;
            }
            else ready = _city.QuoteHighway(segment, out geometry, out _strokeCost);
            _strokeOverBudget = _strokeCost > _city.Money;
            if (geometry != null)
            {
                int index = 0;
                foreach (int key in geometry.Tiles.Keys)
                {
                    Vector2Int tile = new Vector2Int(key / GridSize, key % GridSize);
                    float rise = PreviewRise(tile);
                    if (deck != null && deck.FitsRamps)
                    {
                        var slice = geometry.Tiles[key];
                        float t = (slice.First + slice.Last + 1f) * .5f / geometry.Steps;
                        rise += Mathf.Max(0f, deck.Height(t) - WorldTerrain.SurfaceY(tile.x, tile.y));
                    }
                    ShowStreetPreview(index++, tile, ready ? _roadPreviewMat : _invalidPreviewMat, rise);
                }
                _avenuePreviewCount = index;
            }
            else if (fallback != null)
            {
                int index = 0;
                foreach (var (x, z) in fallback)
                {
                    Vector2Int tile = new Vector2Int(x, z);
                    ShowStreetPreview(index++, tile, _invalidPreviewMat, PreviewRise(tile));
                }
                _avenuePreviewCount = index;
            }
            return ready;
        }

        private void HandleRoadTap(Vector2Int cell)
        {
            if (!_roadAnchor.HasValue)
            {
                SetRoadAnchor(cell);
                if (UsingCurveTool) RefreshHUD();
                return;
            }

            Vector2Int start = _roadAnchor.Value;
            if (cell == start)
            {
                ClearRoadAnchor();
                if (UsingCurveTool) RefreshHUD();
                return;
            }

            if (UsingCurveTool)
            {
                if (!_roadBend.HasValue)
                {
                    SetRoadBend(cell);
                    HideCurvePreview();
                    RefreshHUD();
                    return;
                }
                RoadSegment segment = RoadCurve(start, cell);
                SetCurvePreviewEnd(cell, onMap: true);
                bool canBuild = RefreshCurvePreview();
                HideCurvePreview();
                bool rail = _activeTool == BuildTool.Rail;
                if (canBuild && (rail ? _city.TryBuildRailCurve(segment) :
                    BuildingElevatedHighway ? _city.TryBuildElevatedHighway(segment, _highwayLevel, out _) :
                    BuildRoadWithSlopeHint(() => _city.TryBuildSegment(segment, out _))))
                {
                    _audio?.PlayRoad();
                    _cityDirty = true;
                    SetRoadAnchor(cell);
                }
                else ShowToast(rail ? UiText.RailCurveFailed :
                    BuildingElevatedHighway ? UiText.ElevatedHighwayError(_deckQuote) :
                    _activeRoadType == RoadType.Highway ? UiText.HighwayCurveBlocked : UiText.CurveFailed, UiTheme.Danger, UiIcon.Warning);
                RefreshHUD();
                return;
            }

            // Replace the touch-down sample with the full L path from the anchor.
            HideStreetPreview();
            _stroke.Clear();
            _strokeCells.Clear();
            _roadTrace.Clear();
            _strokeRoadExits.Clear();
            _quotedBridges.Clear();
            _strokeCost = 0;
            _strokeOverBudget = false;
            Vector2Int corner = Mathf.Abs(cell.x - start.x) >= Mathf.Abs(cell.y - start.y)
                ? new Vector2Int(cell.x, start.y)
                : new Vector2Int(start.x, cell.y);
            AddStrokeSample(start);
            AddStrokeSample(corner);
            AddStrokeSample(cell);
            // Keep going from the end point unless money ran out (an all-existing path builds nothing).
            if (ApplyBuildStroke() || (!_strokeOverBudget && (!UsingWideAvenueTool || !_avenueBlocked))) SetRoadAnchor(cell);
        }

        private void SetRoadAnchor(Vector2Int cell)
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
            _roadAnchorMarker.transform.position = new Vector3((cell.x + 0.5f) * CellSize, PreviewRise(cell) + 0.3f, (cell.y + 0.5f) * CellSize);
            _roadAnchorMarker.transform.rotation = TerrainRotation(WorldTerrain.GetSurface(cell.x, cell.y));
            _roadAnchorMarker.gameObject.SetActive(true);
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
            // An avenue also lays the next row (z+1) or column (x+1), so it gets a second, parallel guide there.
            int rows = UsingWideAvenueTool ? _activeRoadType == RoadType.Highway ? 3 : 2 : 1;
            for (int row = rows == 3 ? -1 : 0; row < (rows == 3 ? 2 : rows); row++)
            for (int i = Mathf.Max(0, anchor - RoadGuideCells); i <= Mathf.Min(GridSize - 1, anchor + RoadGuideCells); i++)
            {
                int x = alongX ? i : cell.x + row, z = alongX ? cell.y + row : i;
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

        // Small "Cong"/"Thẳng" switch above the camera joystick, shown only with the road tool.
        private void SetupCurveToggle()
        {
            float bottom = BuildBarTop + 16f + CameraJoystickSize + 12f;
            var panel = CreatePanel(_safeAreaRoot, "CurveToggle", new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-16f - 2 * UiTheme.MinTouch - 18f, bottom),
                new Vector2(-16f, bottom + UiTheme.MinTouch + 12f), UiTheme.Panel);
            UiTheme.Float(panel.GetComponent<Image>());
            var row = panel.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(6, 6, 6, 6);
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = true;
            _curveToggle = CreateIconButton(panel.transform, "", "CurveMode");
            _curveToggleText = _curveToggle.GetComponentInChildren<Text>();
            _curveToggleText.font = UiTheme.Font;
            _curveToggleText.fontSize = UiTheme.SmallSize;
            _curveToggle.onClick.AddListener(() =>
            {
                CancelGesture();
                if (_activeTool == BuildTool.Rail) _curveRails = !_curveRails;
                else _curveRoads = !_curveRoads;
                ClearRoadAnchor();
                RefreshHUD();
            });
        }

        private void RefreshCurveToggle()
        {
            if (_curveToggle == null) return;
            _curveToggle.transform.parent.gameObject.SetActive(_activeTool is BuildTool.Road or BuildTool.Rail);
            _curveToggleText.text = UsingCurveTool ? UiText.CurveModeOn : UiText.CurveModeOff;
            ((Image)_curveToggle.targetGraphic).color = UsingCurveTool ? UiTheme.Active : UiTheme.Button;
        }

        private void ClearRoadAnchor()
        {
            _roadAnchor = null;
            ClearRoadBend();
            if (_roadAnchorMarker != null) _roadAnchorMarker.gameObject.SetActive(false);
            foreach (MeshRenderer guide in _roadGuides)
                if (guide != null) guide.gameObject.SetActive(false);
            HideCurvePreview();
        }

        private string CurveHint => !_roadAnchor.HasValue ? UiText.CurveTapStart :
            !_roadBend.HasValue ? UiText.CurveTapBend : UiText.CurveTapEnd;

        private string RoadHint => _curveRoads ? CurveHint :
            _roadAnchor.HasValue ? UiText.RoadTapEnd : UiText.RoadTapStart;
    }
}
