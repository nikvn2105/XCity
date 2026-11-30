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
            if (first) RefreshHUD();
            else
            {
                RefreshDeepZonePreview();
                UpdateStrokeCost();
            }
        }

        private void RefreshDeepZonePreview()
        {
            if (_stroke.Count == 0) return;
            HideStreetPreview();
            Vector2Int start = _stroke[0], end = _lastStrokeSample;
            if (UsingResidentialBrush)
            {
                _strokeCost = _city.PlanResidentialZone(start.x, start.y, end.x, end.y, _residentialDensity,
                    _zoneBrushPlan, _residentialIssues);
                _strokeOverBudget = false;
                _lotIssue = LotIssue.None;
                int index = 0;
                foreach (ZonedPlot plot in _zoneBrushPlan)
                    MarkPlot(index++, plot.Lot, _roadPreviewMat);
                foreach (int cell in _residentialIssues.Keys)
                {
                    int x = cell / CitySimulation.GridSize, z = cell % CitySimulation.GridSize;
                    Mark(index++, x, z, x, z, _invalidPreviewMat);
                }
                _lotPreviewMarkers = index;
            }
            else
            {
                _strokeCost = _city.PlanDeepZone(start.x, start.y, end.x, end.y, StrokeType, _zoneDepth, _zoneBrushPlan);
                _strokeOverBudget = _strokeCost > _city.Money;
                _lotIssue = _zoneBrushPlan.Count == 0 ? LotIssue.Road : LotIssue.None;
                Material material = _strokeOverBudget || _lotIssue != LotIssue.None ? _invalidPreviewMat : _roadPreviewMat;
                if (_zoneBrushPlan.Count == 0)
                    Mark(0, Mathf.Min(start.x, end.x), Mathf.Min(start.y, end.y),
                        Mathf.Max(start.x, end.x), Mathf.Max(start.y, end.y), material);
                else
                    for (int i = 0; i < _zoneBrushPlan.Count; i++)
                        MarkPlot(i, _zoneBrushPlan[i].Lot, material);
                _lotPreviewMarkers = Mathf.Max(1, _zoneBrushPlan.Count);
            }

            void MarkPlot(int index, BuildingLot lot, Material material) =>
                Mark(index, lot.MinX, lot.MinZ, lot.MaxX, lot.MaxZ, material);

            void Mark(int index, int left, int bottom, int right, int top, Material material)
            {
                float rise = float.NegativeInfinity;
                for (int x = left; x <= right; x++)
                for (int z = bottom; z <= top; z++)
                    rise = Mathf.Max(rise, WorldTerrain.GetSurface(x, z).MaxY);
                var marker = _roadMarkers[index];
                marker.sharedMaterial = material;
                marker.transform.SetLocalPositionAndRotation(
                    new Vector3((left + right + 1) * CellSize * 0.5f, rise + .18f, (bottom + top + 1) * CellSize * 0.5f),
                    Quaternion.identity);
                marker.transform.localScale = new Vector3((right - left + 1) * CellSize - .25f, .06f,
                    (top - bottom + 1) * CellSize - .25f);
                marker.gameObject.SetActive(true);
            }
        }

        private bool ApplyDeepZone()
        {
            if (_stroke.Count == 0) return false;
            Vector2Int start = _stroke[0], end = _lastStrokeSample;
            if (UsingResidentialBrush)
            {
                bool painted = _city.TryPaintResidentialZone(start.x, start.y, end.x, end.y, _residentialDensity,
                    _zoneBrushPlan, _residentialIssues);
                ShowResidentialBrushIssues();
                return painted;
            }
            bool applied = _city.TryPaintDeepZone(start.x, start.y, end.x, end.y, StrokeType, _zoneDepth, _zoneBrushPlan);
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
