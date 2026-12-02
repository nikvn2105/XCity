using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private readonly List<ZonedPlot> _zoneBrushPlan = new List<ZonedPlot>(PreviewPoolCapacity);

        private readonly Dictionary<int, ResidentialBrushIssue> _residentialIssues =
            new Dictionary<int, ResidentialBrushIssue>(PreviewPoolCapacity);
        private readonly Dictionary<ResidentialBrushIssue, int> _residentialIssueCounts =
            new Dictionary<ResidentialBrushIssue, int>();

        private void SampleDeepZone(Vector2Int point)
        {
            bool first = _stroke.Count == 0;
            var origin = first ? point : _stroke[0];
            const int reach = CitySimulation.MaxZoneBrushSide - 1;
            point.x = Mathf.Clamp(point.x, origin.x - reach, origin.x + reach);
            point.y = Mathf.Clamp(point.y, origin.y - reach, origin.y + reach);
            if (!first && point == _lastStrokeSample) return;
            if (first) _stroke.Add(origin);
            _lastStrokeSample = point;
            RefreshDeepZonePreview();
            if (first) RefreshHUD();
            else UpdateStrokeCost();
        }

        private void RefreshDeepZonePreview()
        {
            if (_stroke.Count == 0) return;
            HideStreetPreview();
            Vector2Int start = _stroke[0], end = _lastStrokeSample;
            _strokeCost = _city.PlanFrontageZone(start.x, start.y, end.x, end.y, StrokeType, ZoneBrushDepth,
                FrontageZoneDensity, _zoneBrushPlan, _residentialIssues);
            _strokeOverBudget = false;
            if (_zoneBrushPlan.Count == 0)
                foreach (var issue in _residentialIssues.Values)
                    if (issue.Reason == LotIssue.Funds) { _strokeOverBudget = true; break; }
            _lotIssue = _strokeOverBudget ? LotIssue.Funds : _zoneBrushPlan.Count == 0 ? LotIssue.Road : LotIssue.None;
            EnsureConstructionGhost();
            var mesh = _constructionGhost;
            mesh.Clear();
            mesh.SetFrame(Vector3.zero, 0);
            Color32 tint = UiTheme.Valid;
            tint.a = 175;
            foreach (var plot in _zoneBrushPlan)
                ZoneBuildOverlay.AddFootprint(mesh, plot.Frontage, CellSize, 0, 0, .23f, tint);
            mesh.ApplyTo(_constructionGhostMesh);
            _constructionGhostRenderer.enabled = mesh.VertexCount > 0;
        }

        private Density? FrontageZoneDensity => UsingResidentialBrush ? _residentialDensity :
            IsGrowableZoneTool && _activeZoneLotSize > 1 ? _activeZoneLotDensity : (Density?)null;

        private bool ApplyDeepZone()
        {
            if (_stroke.Count == 0) return false;
            Vector2Int start = _stroke[0], end = _lastStrokeSample;
            bool applied = _city.TryPaintFrontageZone(start.x, start.y, end.x, end.y, StrokeType, ZoneBrushDepth,
                FrontageZoneDensity, _zoneBrushPlan, _residentialIssues,
                IsGrowableZoneTool ? _activeBuildingStyle : (byte)0);
            if (UsingResidentialBrush) ShowResidentialBrushIssues();
            if (!applied) RefreshDeepZonePreview();
            return applied;
        }

        private string ResidentialPreviewIssue()
        {
            int index = CitySimulation.CellIndex(_lastStrokeSample.x, _lastStrokeSample.y);
            return _residentialIssues.TryGetValue(index, out var issue) ? UiText.ResidentialPlacementIssue(issue) : null;
        }

        private void ShowResidentialBrushIssues()
        {
            if (_residentialIssues.Count == 0) return;
            _residentialIssueCounts.Clear();
            foreach (ResidentialBrushIssue issue in _residentialIssues.Values)
            {
                _residentialIssueCounts.TryGetValue(issue, out int count);
                _residentialIssueCounts[issue] = count + 1;
            }

            var message = new StringBuilder();
            foreach (var entry in _residentialIssueCounts)
            {
                if (message.Length > 0) message.AppendLine();
                message.Append(UiText.ResidentialPlacementCount(entry.Value, entry.Key));
            }
            ShowToast(message.ToString(), UiTheme.Warning, UiIcon.Info, lines: _residentialIssueCounts.Count);
        }
    }
}
