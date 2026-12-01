using System;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Vector2Int? _rampAnchor;
        private bool _rampOnDeck;
        private RampQuote _rampQuote;
        private int _rampMarkers, _rampCost;
        private bool UsingPresetRamp => _activeTool is BuildTool.ExitRamp or BuildTool.EntranceRamp;

        private void PreviewPresetRamp(Vector2 screen)
        {
            if (!TryGetCell(screen, out var cell, allowWater: true)) { ClearPresetRampPreview(); return; }
            bool raised = _pickedElevatedHighway != 0;
            if (_rampAnchor == cell && _rampOnDeck == raised) return;
            ClearPresetRampPreview();
            _rampAnchor = cell;
            _rampOnDeck = raised;
            _rampQuote = _city.QuotePresetRamp(cell.x, cell.y, raised, _activeTool == BuildTool.EntranceRamp,
                out var ramp, out _rampCost);
            var material = _rampQuote == RampQuote.Ready ? _roadPreviewMat : _invalidPreviewMat;
            if (ramp == null) ShowStreetPreview(_rampMarkers++, cell, material, PreviewRise(cell));
            else
                foreach (var (key, slice) in ramp.Tiles)
                {
                    float middle = ramp.Length * (slice.First + slice.Last + 1f) * .5f / ramp.Steps;
                    ShowStreetPreview(_rampMarkers++, new Vector2Int(key / GridSize, key % GridSize), material, ramp.Height(middle));
                }
            RefreshHUD();
        }

        private void ClearPresetRampPreview()
        {
            if (_rampMarkers != 0) HideStreetPreview();
            _rampMarkers = 0;
            _rampAnchor = null;
        }

        private void FinishPresetRamp(Vector2 position)
        {
            if (!_isDragging || IsPointerOverUI(position)) return;
            PreviewPresetRamp(position);
            if (!_rampAnchor.HasValue) return;
            var cell = _rampAnchor.Value;
            if (_rampQuote != RampQuote.Ready || !_city.TryBuildPresetRamp(cell.x, cell.y, _rampOnDeck, _activeTool == BuildTool.EntranceRamp))
            {
                var quote = _city.QuotePresetRamp(cell.x, cell.y, _rampOnDeck, _activeTool == BuildTool.EntranceRamp, out _, out _);
                ShowToast(UiText.RampError(quote), UiTheme.Warning, UiIcon.Info);
                return;
            }
            _cityDirty = true;
            _audio?.PlayBridge();
        }

        private bool TryPickPresetRamp(Ray ray, float limit, out Vector2Int cell)
        {
            cell = default;
            float nearest = limit;
            Span<RoadPoint> quad = stackalloc RoadPoint[4];
            foreach (var ramp in _city.HighwayRamps.Values)
            {
                float y = ramp.Height(0f), y2 = ramp.Height(ramp.Length);
                var bounds = new Bounds(new Vector3((ramp.MinX + ramp.MaxX + 1f) * CellSize * .5f, (y + y2) * .5f,
                    (ramp.MinZ + ramp.MaxZ + 1f) * CellSize * .5f),
                    new Vector3((ramp.MaxX - ramp.MinX + 1f) * CellSize, Mathf.Abs(y - y2) + .6f,
                        (ramp.MaxZ - ramp.MinZ + 1f) * CellSize));
                if (!bounds.IntersectRay(ray, out float entrance) || entrance >= nearest) continue;
                for (int step = 0; step < ramp.Steps; step++)
                {
                    ramp.Quad(step, HighwayRamp.HalfWidth, 0f, quad);
                    y = ramp.Height(ramp.Length * step / ramp.Steps);
                    y2 = ramp.Height(ramp.Length * (step + 1) / ramp.Steps);
                    Vector3 p = ToWorld(quad[0], y), q = ToWorld(quad[1], y),
                        r = ToWorld(quad[2], y2), s = ToWorld(quad[3], y2);
                    if (HitsTriangle(ray, p, q, r, out float hit) && hit < nearest ||
                        HitsTriangle(ray, p, r, s, out hit) && hit < nearest)
                        nearest = hit;
                }
            }
            if (nearest >= limit) return false;
            var point = ray.GetPoint(nearest);
            cell = new Vector2Int(Mathf.FloorToInt(point.x / CellSize), Mathf.FloorToInt(point.z / CellSize));
            return _city.PresetRampAt(cell.x, cell.y) != null;

            Vector3 ToWorld(RoadPoint p, float y) => new Vector3(p.X * CellSize, y + CityChunkRenderer.RoadY + .015f, p.Z * CellSize);
        }
    }
}
