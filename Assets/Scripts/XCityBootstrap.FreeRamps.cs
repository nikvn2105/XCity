using System;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const int RampGradeSections = 6;
        private Vector2Int? _freeRampStart, _freeRampEnd;
        private bool _freeRampElevated, _freeRampEndElevated, _freeRampStartOnHighway;
        private HighwayRamp _freeRampAutomatic;
        private RampQuote _freeRampAutomaticQuote;
        private int _freeRampAutomaticCost, _freeRampBend;
        private Slider _freeRampCurve;
        private Material _freeRampMaterial;
        private MeshBuilder _freeRampBuilder;
        private Mesh _freeRampMesh;
        private GameObject _freeRampVisual, _freeRampPanel;
        private Text _freeRampSummary;
        private Button _freeRampConfirm;
        private bool UnifiedRampTool => _activeTool == BuildTool.UnifiedRamp;
        private bool UsingFreeRamp => UnifiedRampTool || _activeTool is BuildTool.FreeExitRamp or BuildTool.FreeEntranceRamp;
        private bool CanPickFreeRampHighway => !_freeRampStart.HasValue || UnifiedRampTool && !_freeRampStartOnHighway;
        private bool FreeRampEntrance => _activeTool == BuildTool.FreeEntranceRamp;

        private string FreeRampHint => !_freeRampStart.HasValue ? UnifiedRampTool ? UiText.UnifiedRampStart : UiText.FreeRampPickStart :
            !_freeRampEnd.HasValue ? UnifiedRampTool && !_freeRampStartOnHighway ? UiText.UnifiedRampPickHighway : UiText.FreeRampPickEnd :
                UiText.FreeRampReview;

        private void FinishFreeRampTap(Vector2 position)
        {
            bool tap = _isDragging && !_panMoved && !IsPanMovement(position) && !IsPointerOverUI(position);
            _isDragging = false;
            _activeFingerId = -1;
            if (!tap || !TryGetCell(position, out var cell, allowWater: true)) return;
            bool elevated = _pickedElevatedHighway != 0;
            if (!_freeRampStart.HasValue)
            {
                if (UnifiedRampTool && !elevated && !_city.IsUnifiedRampHighway(cell.x, cell.y, false) &&
                    _city.PresetRampAt(cell.x, cell.y) == null && _city.DiamondAt(cell.x, cell.y) == null)
                    cell = FindFreeRampEnd(position, cell);
                var quote = UnifiedRampTool ? _city.QuoteUnifiedRampStart(cell.x, cell.y, elevated, out _freeRampStartOnHighway) :
                    _city.QuoteFreeRampStart(cell.x, cell.y, elevated, FreeRampEntrance);
                if (quote != RampQuote.Ready)
                {
                    ShowToast(UiText.FreeRampError(quote), UiTheme.Warning, UiIcon.Info);
                    return;
                }
                _freeRampStart = cell;
                _freeRampElevated = elevated;
            }
            else
            {
                bool snapToStreet = !UnifiedRampTool || _freeRampStartOnHighway;
                _freeRampEnd = snapToStreet && !elevated && _city.PresetRampAt(cell.x, cell.y) == null &&
                    _city.DiamondAt(cell.x, cell.y) == null ? FindFreeRampEnd(position, cell) : cell;
                _freeRampEndElevated = elevated;
                ResetFreeRampCurve();
                if (UnifiedRampTool) FindAutomaticRamp();
            }
            RefreshFreeRampPreview();
            RefreshHUD();
        }

        private Vector2Int FindFreeRampEnd(Vector2 position, Vector2Int cell)
        {
            if (_city.GetCell(cell.x, cell.y).Type == CellType.Road) return cell;
            // Allow a small miss alongside the target on a phone. An explicit
            // road tap always stays on that tile so its quoted error is visible.
            var nearest = cell;
            float maxDistance = 30f * Screen.height / 720f;
            float best = maxDistance * maxDistance;
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                var candidate = cell + new Vector2Int(dx, dz);
                if (!_city.CanSelectFreeRampStreet(candidate.x, candidate.y)) continue;
                var center = new Vector3((candidate.x + .5f) * CellSize, PreviewRise(candidate),
                    (candidate.y + .5f) * CellSize);
                var projected = _cam.WorldToScreenPoint(center);
                if (projected.z <= 0f) continue;
                float distance = ((Vector2)projected - position).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = candidate;
            }
            return nearest;
        }

        private void FindAutomaticRamp()
        {
            var start = _freeRampStart.Value;
            var end = _freeRampEnd.Value;
            _freeRampAutomaticQuote = _city.QuoteUnifiedRamp(start.x, start.y, _freeRampElevated,
                end.x, end.y, _freeRampEndElevated, out _freeRampAutomatic, out _freeRampAutomaticCost);
        }

        private void ResetFreeRampCurve()
        {
            _freeRampBend = 0;
            if (_freeRampCurve != null) _freeRampCurve.SetValueWithoutNotify(0f);
        }

        private RampQuote QuoteFreeRamp(out HighwayRamp ramp, out int cost)
        {
            if (UnifiedRampTool)
            {
                if (_freeRampBend != 0 && _freeRampAutomatic != null)
                    return _city.QuoteUnifiedRampCurve(_freeRampAutomatic, _freeRampBend, out ramp, out cost);
                ramp = _freeRampAutomatic;
                cost = _freeRampAutomaticCost;
                return _freeRampAutomaticQuote;
            }
            var start = _freeRampStart.Value;
            var end = _freeRampEnd.Value;
            return _city.QuoteAutomaticFreeRamp(start.x, start.y, _freeRampElevated, FreeRampEntrance,
                end.x, end.y, out ramp, out cost);
        }

        private void ConfirmFreeRamp()
        {
            if (!UsingFreeRamp || !_freeRampEnd.HasValue || !_freeRampConfirm.interactable) return;
            var start = _freeRampStart.Value;
            var end = _freeRampEnd.Value;
            bool built = UnifiedRampTool ? _freeRampAutomatic != null && _city.TryBuildUnifiedRamp(_freeRampAutomatic, _freeRampBend) :
                _city.TryBuildAutomaticFreeRamp(start.x, start.y, _freeRampElevated, FreeRampEntrance, end.x, end.y);
            if (!built)
            {
                if (UnifiedRampTool)
                {
                    FindAutomaticRamp();
                    ResetFreeRampCurve();
                }
                RefreshFreeRampPreview();
                return;
            }
            _cityDirty = true;
            _audio?.PlayBridge();
            ClearFreeRampPreview();
            RefreshHUD();
        }

        private void SetupFreeRampPreview()
        {
            _freeRampBuilder = new MeshBuilder();
            _freeRampMesh = new Mesh { name = "Free ramp preview" };
            _freeRampMesh.MarkDynamic();
            _freeRampVisual = new GameObject("FreeRampPreview");
            _freeRampVisual.transform.SetParent(transform, false);
            _freeRampVisual.AddComponent<MeshFilter>().sharedMesh = _freeRampMesh;
            var renderer = _freeRampVisual.AddComponent<MeshRenderer>();
            var overlay = Resources.Load<Shader>("XCityOverlay");
            if (overlay != null)
            {
                _freeRampMaterial = new Material(overlay);
                _freeRampMaterial.SetFloat("_UseVertexAlpha", 1f);
            }
            renderer.sharedMaterial = _freeRampMaterial != null ? _freeRampMaterial : _vertexColorMat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            float touch = UiTheme.MinTouch;
            _freeRampPanel = CreatePanel(_safeAreaRoot, "FreeRampPlacement",
                new Vector2(.15f, 0f), new Vector2(1f, 0f), new Vector2(0f, BuildBarTop + 6f),
                new Vector2(-BuildPanelRightInset, BuildBarTop + 2f * touch + 62f), UiTheme.PanelSolid);
            var panelImage = _freeRampPanel.GetComponent<Image>();
            panelImage.raycastTarget = false;
            UiTheme.Round(panelImage, 10f);
            var root = _freeRampPanel.transform;
            _freeRampSummary = BuildLabel(root, "", UiTheme.SmallSize,
                new Vector2(0f, .66f), Vector2.one, new Vector2(8f, 0f), new Vector2(-8f, -4f));
            BuildLabel(root, UiText.UnifiedRampCurve, UiTheme.SmallSize,
                new Vector2(0f, 0f), new Vector2(.22f, 0f), new Vector2(8f, touch + 8f), new Vector2(0f, 2 * touch + 8f));
            var sliderRect = BuildRect(root, "Curvature",
                new Vector2(.22f, 0f), new Vector2(1f, 0f), new Vector2(6f, touch + 8f), new Vector2(-12f, 2f * touch + 8f));
            _freeRampCurve = CreateSettingsSlider(sliderRect);
            _freeRampCurve.minValue = -4f;
            _freeRampCurve.maxValue = 4f;
            _freeRampCurve.wholeNumbers = true;
            _freeRampCurve.SetValueWithoutNotify(0f);
            _freeRampCurve.onValueChanged.AddListener(value =>
            {
                _freeRampBend = (int)value;
                RefreshFreeRampPreview();
            });
            AddAction(0, UiText.Cancel, Cancel);
            AddAction(1, UiText.UnifiedRampChangeStart, Cancel);
            AddAction(2, UiText.UnifiedRampAuto, () =>
            {
                ResetFreeRampCurve();
                RefreshFreeRampPreview();
            });
            _freeRampConfirm = AddAction(3, UiText.UnifiedRampBuild, ConfirmFreeRamp);

            Button AddAction(int index, string label, UnityEngine.Events.UnityAction action)
            {
                var slot = BuildRect(root, "RampAction", new Vector2(index * .25f, 0f),
                    new Vector2((index + 1f) * .25f, 0f), new Vector2(8f, 5f), new Vector2(-8f, touch + 5f));
                return DistrictButton(slot, label, action);
            }

            void Cancel()
            {
                ClearFreeRampPreview();
                RefreshHUD();
            }
        }

        private void RefreshFreeRampPreview()
        {
            if (_freeRampPanel == null) SetupFreeRampPreview();
            Color32 readyTint = WithOpacity(UiTheme.MapTeal, .76f);
            Color32 invalidTint = WithOpacity(UiTheme.Danger, .84f);
            _freeRampBuilder.Clear();
            _freeRampBuilder.SetFrame(Vector3.zero, 0);
            _freeRampConfirm.interactable = false;
            _freeRampSummary.text = FreeRampHint;
            _freeRampCurve.interactable = UnifiedRampTool && _freeRampAutomatic != null;
            if (_freeRampEnd.HasValue)
            {
                var quote = QuoteFreeRamp(out var ramp, out int cost);
                _freeRampConfirm.interactable = quote == RampQuote.Ready;
                _freeRampSummary.text = quote == RampQuote.Ready ?
                    UiText.UnifiedRampPrice(ramp.Saved.entrance, cost) : UiText.FreeRampError(quote);
                if (ramp != null)
                {
                    _freeRampSummary.text += "\n" + FreeRampGradeText(ramp);
                    DrawFreeRampStrip(ramp, quote, readyTint, invalidTint);
                }
                Mark(_freeRampEnd.Value, _freeRampEndElevated, quote == RampQuote.Ready ? readyTint : invalidTint);
            }
            Mark(_freeRampStart.Value, _freeRampElevated, readyTint);
            _freeRampBuilder.ApplyTo(_freeRampMesh);
            _freeRampVisual.SetActive(true);
            _freeRampPanel.SetActive(_freeRampEnd.HasValue);

            static Color WithOpacity(Color tint, float opacity)
            {
                tint.a = opacity;
                return tint;
            }

            void Mark(Vector2Int cell, bool elevated, Color32 tint)
            {
                float y = PreviewRise(cell) + .27f;
                int deckId = elevated ? _city.ElevatedHighwayAt(cell.x, cell.y) : 0;
                if (deckId != 0)
                {
                    var deck = _city.ElevatedHighways[deckId];
                    float fraction = deck.Geometry.Arc.ClosestDistance(new RoadPoint(cell.x + .5f, cell.y + .5f)) /
                        deck.Geometry.Arc.Length;
                    y = deck.HeightAtDistance(deck.DistanceAt(fraction)) + .27f;
                }
                float x = (cell.x + .5f) * CellSize, z = (cell.y + .5f) * CellSize;
                _freeRampBuilder.AddFlatQuad(x - .55f, z - .55f, x + .55f, z + .55f, y, tint);
            }
        }

        private void DrawFreeRampStrip(HighwayRamp ramp, RampQuote quote, Color32 good, Color32 bad)
        {
            Span<RoadPoint> quad = stackalloc RoadPoint[4];
            for (int i = 0; i < ramp.Steps; i++)
            {
                float from = ramp.Length * i / ramp.Steps, to = ramp.Length * (i + 1) / ramp.Steps;
                float mid = (from + to) * .5f;
                ramp.SampleOutward(mid, out _, out _, out float grade);
                bool rejected = quote switch
                {
                    RampQuote.Ready => false,
                    RampQuote.Grade => Math.Abs(grade) > HighwayRamp.MaximumGrade || ramp.FlatStart >= ramp.FlatEnd,
                    RampQuote.Curvature => mid >= ramp.BadCurveStart && mid <= ramp.BadCurveEnd,
                    RampQuote.Direction => to >= ramp.FlatEnd,
                    _ => ramp.BlockedStart < 0 || (i >= ramp.BlockedStart && i <= ramp.BlockedEnd)
                };
                Color32 color = rejected ? bad : good;
                ramp.Quad(i, HighwayRamp.HalfWidth, 0f, quad);
                _freeRampBuilder.AddQuad(Point(quad[0], from), Point(quad[1], from),
                    Point(quad[2], to), Point(quad[3], to), Vector3.up, color);
            }

            for (float distance = 7f; distance < ramp.Length - 4f; distance += 13f)
            {
                var middle = ramp.Sample(distance, out var heading, out float height, out _);
                var left = middle - heading.Right * .23f - heading * .20f;
                var right = middle + heading.Right * .23f - heading * .20f;
                var tip = middle + heading * .30f;
                _freeRampBuilder.AddTriangle(World(left), World(tip), World(right), Vector3.up, UiTheme.Text);
                Vector3 World(RoadPoint p) => new Vector3(p.X * CellSize, height + .23f, p.Z * CellSize);
            }

            Vector3 Point(RoadPoint p, float s) =>
                new Vector3(p.X * CellSize, ramp.Height(s) + .20f, p.Z * CellSize);
        }

        private static string FreeRampGradeText(HighwayRamp ramp)
        {
            var grades = new System.Text.StringBuilder(UiText.FreeRampGrades);
            int sections = RampGradeSections;
            for (int i = 0; i < sections; i++)
            {
                float from = ramp.Length * i / sections, to = ramp.Length * (i + 1) / sections;
                if (i != 0) grades.Append(" / ");
                grades.Append(Mathf.CeilToInt(ramp.PeakGrade(from, to) * 100f));
                grades.Append('%');
            }
            return grades.ToString();
        }

        private void ClearFreeRampPreview()
        {
            _freeRampStart = _freeRampEnd = null;
            _freeRampAutomatic = null;
            ResetFreeRampCurve();
            if (_freeRampVisual != null) _freeRampVisual.SetActive(false);
            if (_freeRampPanel != null) _freeRampPanel.SetActive(false);
        }
    }
}
