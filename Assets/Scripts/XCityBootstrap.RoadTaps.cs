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
        private enum RoadSnap { None, Centerline, Entrance, AlongRoad, EastWest, NorthSouth }
        private const float RoadSnapRange = .32f;
        private const float RoadSnapReleaseRange = .42f;
        private RoadSnap _roadSnap;
        private RoadSnapCandidate _roadSnapTarget;
        private bool _roadRightAngleHeld;
        private readonly List<RoadSnapCandidate> _streetSnapCandidates = new List<RoadSnapCandidate>(24);
        private Vector2? _roadSnapPointer;
        private Vector2 _roadDragDirection;
        private MeshRenderer _roadSnapHighlight;
        private Mesh _roadSnapHighlightMesh;
        private RectTransform _roadJoinAngle;
        private Text _roadJoinAngleText;
        private Vector3 _roadJoinAnglePoint, _roadJoinVertex;
        private int _roadJoinDegrees = -1;
        private bool _roadSnapEnabled = true;
        private Button _roadSnapToggle;
        private Text _roadSnapCaption, _roadMeasurements;
        private string _roadMeasurementText;
        private RoadPoint _roadAnchorDirection;
        private float _nextRoadSnapHaptic;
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
        private RoadEndJoin _previewStartJoin, _previewEndJoin;
        private string _curveIssue;
        private Vector2Int? _curvePreviewEnd;
        private List<(int X, int Z)> _curvePreviewPath;
        private int _avenuePreviewCount;
        private byte _highwayLevel;
        private HighwayDeckQuote _deckQuote;
        private bool BuildingElevatedHighway => _activeTool == BuildTool.Road &&
            _activeRoadType == RoadType.Highway && _highwayLevel > 0;

        private bool UsingRailCurve => _activeTool == BuildTool.Rail && _curveRails;

        private RoadSegment RoadCurve(Vector2Int start, Vector2Int end)
        {
            if (_activeTool == BuildTool.Road)
            {
                if (_streetAnchor is RoadPoint first && _streetEnd is RoadPoint last)
                    return HighwayGeometry.AvenueCenterline(RoadSegment.FromBend(first, last, _activeRoadType, _roadBendAmount), toStored: true);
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

        private RoadPoint RoadPlacementPoint(RoadPoint point, Vector2 screen, bool align, out RoadSnap snap)
        {
            snap = RoadSnap.None;
            if (!_roadSnapEnabled) return point;
            if (align && _activeRoadType == RoadType.Street)
            {
                bool found = TryChooseStreetSnap(point, screen, out var chosenRoad, out snap);
                bool held = _roadRightAngleHeld && _roadSnap == RoadSnap.Centerline && chosenRoad.SameRoad(_roadSnapTarget);
                RoadSnapCandidate perpendicular = default;
                _roadRightAngleHeld = found && snap == RoadSnap.Centerline &&
                    TrySnapRoadAtRightAngle(chosenRoad, screen, held, out perpendicular);
                if (found)
                {
                    if (_roadRightAngleHeld) chosenRoad = perpendicular;
                    _roadSnapTarget = chosenRoad;
                    return chosenRoad.Point;
                }
            }
            else
            {
                bool held = _roadSnap == RoadSnap.Centerline;
                if (_city.RoadCurves.TryProjectRoadCenter(point, held ? RoadSnapReleaseRange : RoadSnapRange,
                        _activeRoadType, BuildingElevatedHighway, out var road, out _) &&
                    WithinSnapScreenRange(road, screen, held))
                {
                    snap = RoadSnap.Centerline;
                    return road;
                }
            }

            RoadPoint best = point;
            RoadSnap target = RoadSnap.None;
            if (align && _streetAnchor is RoadPoint anchor)
            {
                float nearest = float.PositiveInfinity;
                if (_roadAnchorDirection.LengthSquared > 0f) TryAlign(_roadAnchorDirection, RoadSnap.AlongRoad);
                TryAlign(new RoadPoint(1f, 0f), RoadSnap.EastWest);
                TryAlign(new RoadPoint(0f, 1f), RoadSnap.NorthSouth);

                void TryAlign(RoadPoint heading, RoadSnap kind)
                {
                    float along = RoadPoint.Dot(point - anchor, heading);
                    if (Mathf.Abs(along) < .5f) return;
                    RoadPoint candidate = anchor + heading * along;
                    float distance = (candidate - point).LengthSquared;
                    float threshold = _roadSnap == kind ? RoadSnapReleaseRange : RoadSnapRange;
                    if (distance >= nearest || distance >= threshold * threshold ||
                        !WithinSnapScreenRange(candidate, screen, _roadSnap == kind)) return;
                    best = candidate;
                    nearest = distance;
                    target = kind;
                }
            }
            snap = target;
            return best;
        }

        private bool TryChooseStreetSnap(RoadPoint point, Vector2 screen, out RoadSnapCandidate target, out RoadSnap kind)
        {
            const float capturePixels = 15f, releasePixels = 20f, switchPixels = 4f;
            float pixelScale = Screen.height / 720f;
            float best = float.PositiveInfinity, retained = float.PositiveInfinity;
            RoadSnapCandidate bestTarget = default, retainedTarget = default;
            RoadSnap bestKind = RoadSnap.None, retainedKind = RoadSnap.None;
            var start = _streetAnchor.Value;

            // Bound the map search even when a zoomed-out view packs many roads under a finger.
            _city.RoadCurves.CollectStreetSnapCandidates(point, .95f, _streetSnapCandidates);
            foreach (var candidate in _streetSnapCandidates)
                Consider(candidate, RoadSnap.Centerline);
            if (_city.TrySnapBuildingEntrance(point, start, .75f, out var entrance))
                Consider(new RoadSnapCandidate(entrance, default, null, 0, -1, false), RoadSnap.Entrance);

            bool keep = retained < float.PositiveInfinity && best + switchPixels >= retained;
            target = keep ? retainedTarget : bestTarget;
            kind = keep ? retainedKind : bestKind;
            return kind != RoadSnap.None;

            void Consider(RoadSnapCandidate candidate, RoadSnap candidateKind)
            {
                if ((candidate.Point - start).LengthSquared < .04f ||
                    !TryRoadSnapScreenPoint(candidate.Point, out var projected)) return;
                bool held = _roadSnap == candidateKind && (candidateKind == RoadSnap.Centerline
                    ? candidate.SameRoad(_roadSnapTarget)
                    : (candidate.Point - _roadSnapTarget.Point).LengthSquared < .0001f);
                float pixels = (projected - screen).magnitude / pixelScale;
                if (pixels > (held ? releasePixels : capturePixels)) return;
                float score = pixels;
                if (candidate.Heading.LengthSquared > 0f && _roadDragDirection.sqrMagnitude > 0f &&
                    TryRoadSnapScreenPoint(candidate.Point + candidate.Heading * .35f, out var along))
                {
                    float parallel = Mathf.Abs(Vector2.Dot((along - projected).normalized, _roadDragDirection));
                    score += candidate.Endpoint ? -2f * parallel : 2f * parallel;
                }

                if (held && score < retained)
                {
                    retained = score;
                    retainedTarget = candidate;
                    retainedKind = candidateKind;
                }
                if (pixels > capturePixels || score >= best) return;
                best = score;
                bestTarget = candidate;
                bestKind = candidateKind;
            }
        }

        private bool TrySnapRoadAtRightAngle(RoadSnapCandidate road, Vector2 screen, bool held, out RoadSnapCandidate target)
        {
            target = default;
            if (!road.TryPerpendicular(_streetAnchor.Value, held ? .45f : .30f, out var perpendicular) ||
                (perpendicular.Point - _streetAnchor.Value).LengthSquared < .04f ||
                !WithinSnapScreenRange(perpendicular.Point, screen, _roadSnap == RoadSnap.Centerline && road.SameRoad(_roadSnapTarget)) ||
                !TryRoadSnapScreenPoint(road.Point, out var original) ||
                !TryRoadSnapScreenPoint(perpendicular.Point, out var adjusted)) return false;

            // Hold the right angle through small finger movements, then release it on a deliberate slide.
            float pixels = (held ? 12f : 8f) * Screen.height / 720f;
            if ((original - adjusted).sqrMagnitude > pixels * pixels) return false;
            Vector2Int cell = RoadPlacementCell(perpendicular.Point);
            if (!RoadCurveGeometry.HasFrontage(_city.GetCell(cell.x, cell.y))) return false;
            target = perpendicular;
            return true;
        }

        private bool WithinSnapScreenRange(RoadPoint point, Vector2 screen, bool held)
        {
            float pixels = (held ? 20f : 15f) * Screen.height / 720f;
            return TryRoadSnapScreenPoint(point, out var projected) && (projected - screen).sqrMagnitude <= pixels * pixels;
        }

        private bool TryRoadSnapScreenPoint(RoadPoint point, out Vector2 screen)
        {
            float x = point.X * CellSize, z = point.Z * CellSize;
            Vector3 projected = _cam.WorldToScreenPoint(new Vector3(x, WorldTerrain.SurfaceY(x, z, CellSize), z));
            screen = projected;
            return projected.z > 0f;
        }

        private void ResetRoadSnap()
        {
            _roadSnap = RoadSnap.None;
            _roadSnapTarget = default;
            _roadRightAngleHeld = false;
            _roadSnapPointer = null;
            _roadDragDirection = default;
            if (_roadSnapHighlight != null) _roadSnapHighlight.gameObject.SetActive(false);
            HideRoadJoinAngle();
        }

        private void DrawRoadSnapHighlight()
        {
            bool show = _activeRoadType == RoadType.Street && _roadSnap is RoadSnap.Centerline or RoadSnap.Entrance;
            if (!show)
            {
                if (_roadSnapHighlight != null) _roadSnapHighlight.gameObject.SetActive(false);
                HideRoadJoinAngle();
                return;
            }
            if (_roadSnapHighlight == null)
            {
                var guide = new GameObject("RoadSnapHighlight");
                guide.transform.SetParent(transform, false);
                _roadSnapHighlightMesh = new Mesh { name = "RoadSnapHighlight" };
                _roadSnapHighlightMesh.MarkDynamic();
                guide.AddComponent<MeshFilter>().sharedMesh = _roadSnapHighlightMesh;
                _roadSnapHighlight = guide.AddComponent<MeshRenderer>();
                _roadSnapHighlight.sharedMaterial = _roadPreviewMat;
                _roadSnapHighlight.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            _roadGuideBuilder.Clear();
            RoadPoint point = _roadSnapTarget.Point;
            RoadPoint targetRay = _roadSnapTarget.Heading;
            bool fixedRay = false;
            if (_roadSnapTarget.Arc is RoadArc arc)
            {
                float center = arc.ClosestDistance(point);
                fixedRay = center < .001f || arc.Length - center < .001f;
                if (arc.Length - center < .001f) targetRay *= -1f;
                float from = Mathf.Max(0f, center - 1.35f), to = Mathf.Min(arc.Length, center + 1.35f);
                RoadPoint previous = arc.Sample(from, out var heading);
                for (int i = 1; i <= 12; i++)
                {
                    var next = arc.Sample(Mathf.Lerp(from, to, i / 12f), out var nextHeading);
                    Strip(previous, heading, next, nextHeading);
                    previous = next;
                    heading = nextHeading;
                }
            }
            else if (_roadSnap == RoadSnap.Centerline && _roadSnapTarget.Heading.LengthSquared > 0f)
            {
                var heading = _roadSnapTarget.Heading;
                var cell = _roadSnapTarget.Cell;
                var center = new RoadPoint(cell / GridSize + .5f, cell % GridSize + .5f);
                var middle = point + heading * RoadPoint.Dot(center - point, heading);
                Strip(middle - heading * .48f, heading, middle + heading * .48f, heading);
            }
            Vector3 marker = OnTerrain(point, .24f);
            RoadPoint rim = point + new RoadPoint(.15f, 0f);
            for (int i = 1; i <= 16; i++)
            {
                float angle = i * (Mathf.PI / 8f);
                var next = point + new RoadPoint(Mathf.Cos(angle), Mathf.Sin(angle)) * .15f;
                _roadGuideBuilder.AddTriangle(marker, OnTerrain(rim, .24f), OnTerrain(next, .24f), Vector3.up, Color.white);
                rim = next;
            }
            if (_roadSnap == RoadSnap.Centerline && targetRay.LengthSquared > 0f && _curvePreviewEnd.HasValue)
                DrawRoadJoinAngle(point, targetRay, fixedRay);
            else HideRoadJoinAngle();
            _roadGuideBuilder.ApplyTo(_roadSnapHighlightMesh);
            _roadSnapHighlight.gameObject.SetActive(true);
            PositionRoadJoinAngle();

            void Strip(RoadPoint start, RoadPoint startHeading, RoadPoint end, RoadPoint endHeading)
            {
                var a = startHeading.Right * .055f;
                var b = endHeading.Right * .055f;
                _roadGuideBuilder.AddQuad(OnTerrain(start - a, .18f), OnTerrain(end - b, .18f),
                    OnTerrain(end + b, .18f), OnTerrain(start + a, .18f), Vector3.up, Color.white);
            }

            static Vector3 OnTerrain(RoadPoint p, float lift)
            {
                float x = p.X * CellSize, z = p.Z * CellSize;
                return new Vector3(x, WorldTerrain.SurfaceY(x, z, CellSize) + lift, z);
            }
        }

        private void DrawRoadJoinAngle(RoadPoint point, RoadPoint targetRay, bool fixedRay)
        {
            var branch = RoadCurve(_roadAnchor.Value, _curvePreviewEnd.Value);
            // The endpoint tangent runs from the control point into the join. Draw the ray back into the branch.
            var back = new RoadPoint(branch.cx - branch.bx, branch.cz - branch.bz);
            if (!fixedRay && RoadPoint.Dot(targetRay, back) < 0f) targetRay *= -1f;
            float radians = Mathf.Atan2(targetRay.X * back.Z - targetRay.Z * back.X, RoadPoint.Dot(targetRay, back));
            var across = targetRay.Right * -1f;
            const float radius = .85f, halfStroke = .038f;
            const int sections = 16;
            Color32 tint = UiTheme.Warning;

            DrawRay(targetRay);
            if (Mathf.Abs(radians) > .015f)
            {
                DrawRay(back.Unit);
                var previous = targetRay;
                for (int i = 1; i <= sections; i++)
                {
                    var next = Direction(radians * i / sections);
                    _roadGuideBuilder.AddQuad(Vertex(previous * (radius - halfStroke)), Vertex(previous * (radius + halfStroke)),
                        Vertex(next * (radius + halfStroke)), Vertex(next * (radius - halfStroke)), Vector3.up, tint);
                    previous = next;
                }
            }

            if (_roadJoinAngle == null)
            {
                var pill = CreatePanel(_safeAreaRoot, "RoadJoinAngle", Vector2.one * .5f, Vector2.one * .5f,
                    new Vector2(-18f, -8f), new Vector2(18f, 8f), UiTheme.PanelSolid).GetComponent<Image>();
                pill.raycastTarget = false;
                UiTheme.Round(pill, UiTheme.PanelRadius);
                _roadJoinAngle = pill.rectTransform;
                _roadJoinAngle.SetAsFirstSibling();
                _roadJoinAngleText = BuildLabel(_roadJoinAngle, "", UiTheme.TinySize, Vector2.zero, Vector2.one,
                    Vector2.zero, Vector2.zero);
                _roadJoinAngleText.color = UiTheme.Warning;
            }

            int degrees = Mathf.RoundToInt(Mathf.Abs(radians) * Mathf.Rad2Deg);
            if (_roadJoinDegrees != degrees) _roadJoinAngleText.text = UiText.RoadJoinAngle(degrees);
            _roadJoinDegrees = degrees;
            _roadJoinVertex = Vertex(default);
            _roadJoinAnglePoint = Vertex(Direction(radians * .5f) * (radius + halfStroke));

            RoadPoint Direction(float angle) => targetRay * Mathf.Cos(angle) + across * Mathf.Sin(angle);

            Vector3 Vertex(RoadPoint offset)
            {
                var p = point + offset;
                float x = p.X * CellSize, z = p.Z * CellSize;
                return new Vector3(x, WorldTerrain.SurfaceY(x, z, CellSize) + .29f, z);
            }

            void DrawRay(RoadPoint ray)
            {
                var side = ray.Right * halfStroke;
                _roadGuideBuilder.AddQuad(Vertex(ray * .19f - side), Vertex(ray * radius - side),
                    Vertex(ray * radius + side), Vertex(ray * .19f + side), Vector3.up, tint);
            }
        }

        private void HideRoadJoinAngle()
        {
            _roadJoinDegrees = -1;
            if (_roadJoinAngle != null) _roadJoinAngle.gameObject.SetActive(false);
        }

        private void PositionRoadJoinAngle()
        {
            if (_roadJoinAngle == null || _roadJoinDegrees < 0) return;
            bool visible = _roadSnapHighlight.gameObject.activeSelf && !_buildViewOnly;
            if (visible)
            {
                Vector3 vertex = _cam.WorldToScreenPoint(_roadJoinVertex);
                bool projected = RectTransformUtility.ScreenPointToLocalPointInRectangle(_safeAreaRoot, vertex, null, out var local);
                Vector2 awayFromArc = ((Vector2)(vertex - _cam.WorldToScreenPoint(_roadJoinAnglePoint))).normalized;
                Vector2 halfLabel = _roadJoinAngle.rect.size * .5f;
                float clearance = Mathf.Abs(awayFromArc.x) * halfLabel.x + Mathf.Abs(awayFromArc.y) * halfLabel.y + 3f;
                local += awayFromArc * clearance;
                visible = vertex.z > 0 && projected && _safeAreaRoot.rect.Contains(local);
                if (visible) _roadJoinAngle.anchoredPosition = local - _safeAreaRoot.rect.center;
            }
            _roadJoinAngle.gameObject.SetActive(visible);
        }

#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern void XCityRoadSnapHaptic();
#endif

        private void PlayRoadSnapHaptic()
        {
            if (_activeFingerId < 0 || !Application.isMobilePlatform) return;
#if UNITY_IOS && !UNITY_EDITOR
            XCityRoadSnapHaptic();
#elif UNITY_ANDROID && !UNITY_EDITOR
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            if (activity == null) return;
            activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
            {
                using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var current = unity.GetStatic<AndroidJavaObject>("currentActivity");
                if (current == null) return;
                using var window = current.Call<AndroidJavaObject>("getWindow");
                using var view = window.Call<AndroidJavaObject>("getDecorView");
                using var feedback = new AndroidJavaClass("android.view.HapticFeedbackConstants");
                view.Call<bool>("performHapticFeedback", feedback.GetStatic<int>("CLOCK_TICK"));
            }));
#endif
        }

        private static Vector2Int RoadPlacementCell(RoadPoint point) =>
            new Vector2Int(Mathf.FloorToInt(point.X), Mathf.FloorToInt(point.Z));

        private bool StartRoadPlacement(Vector2 screen)
        {
            if (!TryGetGroundPoint(screen, out var point, out var cell) || !WorldTerrain.IsLand(cell.x, cell.y))
                return false;
            point = RoadPlacementPoint(point, screen, align: false, out _);
            SetRoadAnchor(RoadPlacementCell(point), point);
            return true;
        }

        private void UpdateRoadPlacement(Vector2 screen, bool tracking = false)
        {
            // A swipe may set both endpoints, but a previously placed start stays put.
            if (!_streetAnchor.HasValue && (!IsPanMovement(screen) || !StartRoadPlacement(_gestureStart))) return;
            if (!TryGetGroundPoint(screen, out var point, out _))
            {
                HideCurvePreview();
                return;
            }
            if (_roadSnapPointer is Vector2 last && (screen - last).sqrMagnitude > 4f)
                _roadDragDirection = (screen - last).normalized;
            _roadSnapPointer = screen;
            RoadSnapCandidate previousTarget = _roadSnapTarget;
            point = RoadPlacementPoint(point, screen, align: true, out var snap);
            if (snap is not (RoadSnap.Centerline or RoadSnap.Entrance))
                point = RoadSegment.RoundPlacementEnd(_streetAnchor.Value, point);
            if ((point - _streetAnchor.Value).LengthSquared < .04f)
            {
                HideCurvePreview();
                return;
            }
            bool changedTarget = snap != _roadSnap || snap == RoadSnap.Centerline &&
                !_roadSnapTarget.SameRoad(previousTarget);
            if (tracking && snap != RoadSnap.None && changedTarget && Time.unscaledTime >= _nextRoadSnapHaptic)
            {
                PlayRoadSnapHaptic();
                _nextRoadSnapHaptic = Time.unscaledTime + .15f;
            }
            _roadSnap = snap;
            bool moved = !(_streetEnd is RoadPoint previous) || (point - previous).LengthSquared >= .0001f;
            if (!changedTarget && !moved) return;
            if (moved) SetRoadPlacementEnd(point);
            DrawRoadSnapHighlight();
            if (!moved) return;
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
            RoadPoint? anchor = _streetAnchor;
            bool swipe = IsPanMovement(screen);
            if (anchor.HasValue || swipe)
            {
                if (!_streetEnd.HasValue || !(_roadSnapPointer is Vector2 last) ||
                    (screen - last).sqrMagnitude > 1f) UpdateRoadPlacement(screen);
            }
            else StartRoadPlacement(screen);
            if (!_streetEnd.HasValue)
            {
                if (!swipe && anchor is RoadPoint start && TryGetGroundPoint(screen, out var point, out _) &&
                    (point - start).LengthSquared < RoadSnapRange * RoadSnapRange)
                    ClearRoadAnchor();
                CancelGesture();
                RefreshHUD();
                return;
            }
            StageBuild(PendingBuild.Curve);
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
            ResetRoadSnap();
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
            _previewStartJoin = _previewEndJoin = null;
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
            var arc = new RoadArc(segment);
            float y1 = WorldTerrain.SurfaceY(segment.ax * CellSize, segment.az * CellSize, CellSize);
            float y2 = WorldTerrain.SurfaceY(segment.bx * CellSize, segment.bz * CellSize, CellSize);
            float grade = (y2 - y1) * 100f / Mathf.Max(.01f, arc.Length * CellSize);
            float angle = Mathf.Repeat(Mathf.Atan2(segment.bz - segment.az, segment.bx - segment.ax) * Mathf.Rad2Deg, 360f);
            _roadMeasurementText = UiText.RoadMeasurements(arc.Length, angle, grade);
            if (!BuildingElevatedHighway && _city.SliderCoversFrontage(segment))
            {
                _curveIssue = UiText.CurveRoadIssue(LotIssue.Occupied);
                return false;
            }
            if (!_city.RoadCurves.QuoteEndJoins(segment, out _previewStartJoin, out _previewEndJoin,
                out float missing, out var blockedEnd))
            {
                _blockedRoadTiles.Add(CitySimulation.CellIndex((int)blockedEnd.X,(int)blockedEnd.Z));
                _curveIssue = UiText.EndJoinIssue(missing);
                return false;
            }
            _straightPairedRoad = _roadBendAmount == 0f &&
                _activeRoadType == RoadType.Pedestrian &&
                (segment.ax == segment.bx || segment.az == segment.bz) &&
                Centered(segment.ax) && Centered(segment.az) && Centered(segment.bx) && Centered(segment.bz);

            static bool Centered(float v) => Mathf.Abs(v - (Mathf.Floor(v) + .5f)) < .001f;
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

            if (issueFound == LotIssue.None) _strokeCost = _city.QuoteRoadLength(segment, arc);
            changed |= _strokeCost > 0;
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
                LotIssue issue = _city.QuoteSliderRoadTile(x, z, _activeRoadType, exit, out _);
                if (issue != LotIssue.None)
                {
                    if (issueFound == LotIssue.None) issueFound = issue;
                    _blockedRoadTiles.Add(CitySimulation.CellIndex(x, z));
                    return;
                }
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
                    if (!valid) _blockedRoadTiles.Add(CitySimulation.CellIndex(x, z));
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
            _roadAnchorDirection = default;
            if (streetPoint.HasValue)
                _city.RoadCurves.TryProjectRoadCenter(streetPoint.Value, .04f, _activeRoadType, BuildingElevatedHighway,
                    out _, out _roadAnchorDirection);
            ResetRoadSnap();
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
            _roadSnapToggle = BuildButton(_safeAreaRoot, "RoadSnapToggle", Vector2.zero, Vector2.zero,
                new Vector2(12f, BuildBarTop + 16f), new Vector2(152f, BuildBarTop + 16f + UiTheme.MinTouch));
            _roadSnapCaption = BuildLabel(_roadSnapToggle.transform, "Hút điểm bật", UiTheme.SmallSize, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero);
            _roadSnapToggle.onClick.AddListener(() =>
            {
                _roadSnapEnabled = !_roadSnapEnabled;
                HideCurvePreview();
                RefreshCurvatureControls();
            });
            var measurements = CreatePanel(_safeAreaRoot, "RoadMeasurements", Vector2.zero, Vector2.zero,
                new Vector2(12f, BuildBarTop + 24f + UiTheme.MinTouch), new Vector2(270f, BuildBarTop + 62f + UiTheme.MinTouch),
                UiTheme.PanelSolid);
            UiTheme.Round(measurements.GetComponent<Image>(), UiTheme.PanelRadius);
            measurements.GetComponent<Image>().raycastTarget = false;
            _roadMeasurements = BuildLabel(measurements.transform, "", UiTheme.SmallSize, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero);

            _roadCurvaturePanel = CreatePanel(_safeAreaRoot, "RoadCurvature", new Vector2(.15f, 0f), new Vector2(1f, 0f),
                Vector2.zero, Vector2.zero, UiTheme.PanelSolid).GetComponent<RectTransform>();
            UiTheme.Round(_roadCurvaturePanel.GetComponent<Image>(), UiTheme.PanelRadius);
            var row = BuildRect(_roadCurvaturePanel, "Curvature", Vector2.zero, Vector2.one,
                new Vector2(UiTheme.SpaceMedium, 4f), new Vector2(-UiTheme.SpaceMedium, -4f));
            _roadBendSlider = CreateUiLabeledSlider(row, UiText.UnifiedRampCurve, -RoadSegment.MaxSliderBend,
                RoadSegment.MaxSliderBend, 0f, SetRoadCurvature, wholeNumbers: true, markZero: true);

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
            DrawRoadSnapHighlight();
        }

        private void RefreshCurvatureControls()
        {
            if (_roadCurvaturePanel == null) return;
            bool placing = !_buildViewOnly && ToolControlsVisible;
            bool roadActive = placing && _activeTool == BuildTool.Road;
            if (_roadSnapHighlight != null)
                _roadSnapHighlight.gameObject.SetActive(roadActive && _streetEnd.HasValue &&
                    _activeRoadType == RoadType.Street && _roadSnap is RoadSnap.Centerline or RoadSnap.Entrance);
            PositionRoadJoinAngle();
            _roadSnapToggle.gameObject.SetActive(roadActive && _pendingBuild == PendingBuild.None);
            _roadSnapCaption.text = _roadSnapEnabled ? "Hút điểm bật" : "Hút điểm tắt";
            _roadMeasurements.transform.parent.gameObject.SetActive(roadActive && _streetEnd.HasValue);
            _roadMeasurements.text = _roadMeasurementText;
            bool reviewing = _pendingBuild is PendingBuild.Stroke or PendingBuild.Curve;
            bool showRoad = roadActive && _pendingBuild == PendingBuild.Curve;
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
            _roadAnchorDirection = default;
            ResetRoadSnap();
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
