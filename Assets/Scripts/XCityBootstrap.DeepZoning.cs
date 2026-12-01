using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private readonly List<ZonedPlot> _zoneBrushPlan = new List<ZonedPlot>(PreviewPoolCapacity);
        private Material _unusedZonePreviewMat;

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
            _unusedZonePreviewMat ??= MakeMat(_roadPreviewMat.shader, new Color(.88f, .72f, .3f));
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
                foreach (var entry in _residentialIssues)
                {
                    int x = entry.Key / CitySimulation.GridSize, z = entry.Key % CitySimulation.GridSize;
                    Mark(index++, x, z, x, z, entry.Value.Reason == LotIssue.Leftover ? _unusedZonePreviewMat : _invalidPreviewMat);
                }
                _lotPreviewMarkers = index;
            }
            else
            {
                _strokeCost = _city.PlanDeepZone(start.x, start.y, end.x, end.y, StrokeType, _zoneDepth, _zoneBrushPlan);
                _strokeOverBudget = _strokeCost > _city.Money;
                _lotIssue = _zoneBrushPlan.Count == 0 ? LotIssue.Road : LotIssue.None;
                Material material = _strokeOverBudget || _lotIssue != LotIssue.None ? _invalidPreviewMat : _roadPreviewMat;
                _strokeCells.Clear();
                int index = 0;
                foreach (ZonedPlot plot in _zoneBrushPlan)
                {
                    MarkPlot(index++, plot.Lot, material);
                    for (int x = plot.Lot.MinX; x <= plot.Lot.MaxX; x++)
                    for (int z = plot.Lot.MinZ; z <= plot.Lot.MaxZ; z++)
                        _strokeCells.Add(new Vector2Int(x, z));
                }
                for (int x = Mathf.Min(start.x, end.x); x <= Mathf.Max(start.x, end.x); x++)
                for (int z = Mathf.Min(start.y, end.y); z <= Mathf.Max(start.y, end.y); z++)
                {
                    if (_strokeCells.Contains(new Vector2Int(x, z))) continue;
                    bool leftover = _zoneBrushPlan.Count != 0 && _city.GetCell(x, z).Type == CellType.Empty &&
                        CitySimulation.IsBuildable(x, z, StrokeType);
                    Mark(index++, x, z, x, z, leftover ? _unusedZonePreviewMat : _invalidPreviewMat);
                }
                _lotPreviewMarkers = index;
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
