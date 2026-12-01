using System;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const int RampGradeSections = 6;
        private Vector2Int? _freeRampStart, _freeRampGuide, _freeRampEnd;
        private bool _freeRampElevated;
        private MeshBuilder _freeRampBuilder;
        private Mesh _freeRampMesh;
        private GameObject _freeRampVisual, _freeRampPanel;
        private Text _freeRampSummary;
        private Button _freeRampConfirm;
        private bool UsingFreeRamp => _activeTool is BuildTool.FreeExitRamp or BuildTool.FreeEntranceRamp;
        private bool FreeRampEntrance => _activeTool == BuildTool.FreeEntranceRamp;

        private string FreeRampHint => !_freeRampStart.HasValue ? UiText.FreeRampPickStart :
            !_freeRampGuide.HasValue ? UiText.FreeRampPickGuide :
            !_freeRampEnd.HasValue ? UiText.FreeRampPickEnd : UiText.FreeRampReview;

        private void FinishFreeRampTap(Vector2 position)
        {
            bool tap = _isDragging && !IsPanMovement(position) && !IsPointerOverUI(position);
            _isDragging = false;
            _activeFingerId = -1;
            if (!tap || !TryGetCell(position, out var cell, allowWater: true)) return;
            if (!_freeRampStart.HasValue)
            {
                bool elevated = _pickedElevatedHighway != 0;
                var quote = _city.QuoteFreeRampStart(cell.x, cell.y, elevated, FreeRampEntrance);
                if (quote != RampQuote.Ready)
                {
                    ShowToast(UiText.FreeRampError(quote), UiTheme.Warning, UiIcon.Info);
                    return;
                }
                _freeRampStart = cell;
                _freeRampElevated = elevated;
            }
            else if (!_freeRampGuide.HasValue)
            {
                if (cell == _freeRampStart.Value) return;
                _freeRampGuide = cell;
            }
            else _freeRampEnd = cell;
            RefreshFreeRampPreview();
            RefreshHUD();
        }

        private RampQuote QuoteFreeRamp(out HighwayRamp ramp, out int cost)
        {
            var start = _freeRampStart.Value;
            var guide = _freeRampGuide.Value;
            var end = _freeRampEnd.Value;
            return _city.QuoteFreeRamp(start.x, start.y, _freeRampElevated, FreeRampEntrance,
                guide.x, guide.y, end.x, end.y, out ramp, out cost);
        }

        private void ConfirmFreeRamp()
        {
            if (!UsingFreeRamp || !_freeRampEnd.HasValue) return;
            var start = _freeRampStart.Value;
            var guide = _freeRampGuide.Value;
            var end = _freeRampEnd.Value;
            if (!_city.TryBuildFreeRamp(start.x, start.y, _freeRampElevated, FreeRampEntrance,
                guide.x, guide.y, end.x, end.y))
            {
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
            renderer.sharedMaterial = _vertexColorMat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            _freeRampPanel = CreatePanel(_safeAreaRoot, "FreeRampPlacement",
                new Vector2(.12f, 0f), new Vector2(.88f, 0f), new Vector2(0f, BuildBarTop + 6f),
                new Vector2(0f, BuildBarTop + 110f), UiTheme.PanelSolid);
            UiTheme.Round(_freeRampPanel.GetComponent<Image>(), 10f);
            _freeRampSummary = BuildLabel(_freeRampPanel.transform, "", UiTheme.SmallSize,
                new Vector2(0f, .49f), Vector2.one, new Vector2(8f, 0f), new Vector2(-8f, -4f));
            var cancel = BuildRect(_freeRampPanel.transform, "Cancel", Vector2.zero, new Vector2(.5f, .49f),
                new Vector2(8f, 5f), new Vector2(-3f, -3f));
            DistrictButton(cancel, UiText.Cancel, () =>
            {
                ClearFreeRampPreview();
                RefreshHUD();
            });
            var confirm = BuildRect(_freeRampPanel.transform, "Confirm", new Vector2(.5f, 0f), new Vector2(1f, .49f),
                new Vector2(3f, 5f), new Vector2(-8f, -3f));
            _freeRampConfirm = DistrictButton(confirm, UiText.FreeRampPlace, ConfirmFreeRamp);
        }

        private void RefreshFreeRampPreview()
        {
            if (_freeRampPanel == null) SetupFreeRampPreview();
            var readyTint = new Color32(67, 228, 123, 255);
            var invalidTint = new Color32(245, 78, 84, 255);
            _freeRampBuilder.Clear();
            _freeRampBuilder.SetFrame(Vector3.zero, 0);
            _freeRampConfirm.interactable = false;
            _freeRampSummary.text = FreeRampHint;
            if (_freeRampEnd.HasValue)
            {
                var quote = QuoteFreeRamp(out var ramp, out int cost);
                _freeRampConfirm.interactable = quote == RampQuote.Ready;
                _freeRampSummary.text = quote == RampQuote.Ready ? UiText.FreeRampPrice(cost) : UiText.FreeRampError(quote);
                if (ramp != null)
                {
                    _freeRampSummary.text += "\n" + FreeRampGradeText(ramp);
                    DrawFreeRampStrip(ramp, quote, readyTint, invalidTint);
                }
                else
                {
                    Mark(_freeRampGuide.Value, false, invalidTint);
                    Mark(_freeRampEnd.Value, false, invalidTint);
                }
            }
            else if (_freeRampGuide.HasValue) Mark(_freeRampGuide.Value, false, readyTint);
            Mark(_freeRampStart.Value, _freeRampElevated, readyTint);
            _freeRampBuilder.ApplyTo(_freeRampMesh);
            _freeRampVisual.SetActive(true);
            _freeRampPanel.SetActive(true);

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
                    _ => true
                };
                int section = Mathf.Min(RampGradeSections - 1, (int)(mid * RampGradeSections / ramp.Length));
                Color32 color = rejected ? bad : (section & 1) == 0 ? good : new Color32(33, 185, 106, 255);
                ramp.Quad(i, HighwayRamp.HalfWidth, 0f, quad);
                _freeRampBuilder.AddQuad(Point(quad[0], from), Point(quad[1], from),
                    Point(quad[2], to), Point(quad[3], to), Vector3.up, color);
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
            _freeRampStart = _freeRampGuide = _freeRampEnd = null;
            if (_freeRampVisual != null) _freeRampVisual.SetActive(false);
            if (_freeRampPanel != null) _freeRampPanel.SetActive(false);
        }
    }
}
