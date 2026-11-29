using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private readonly List<ZonedPlot> _zoneBrushPlan = new List<ZonedPlot>(PreviewPoolCapacity);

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
            _strokeCost = _city.PlanDeepZone(start.x, start.y, end.x, end.y, StrokeType, _zoneDepth, _zoneBrushPlan);
            _strokeOverBudget = _strokeCost > _city.Money;
            _lotIssue = _zoneBrushPlan.Count == 0 ? LotIssue.Road : LotIssue.None;
            Material material = _strokeOverBudget || _lotIssue != LotIssue.None ? _invalidPreviewMat : _roadPreviewMat;
            if (_zoneBrushPlan.Count == 0)
                Mark(0, Mathf.Min(start.x, end.x), Mathf.Min(start.y, end.y),
                    Mathf.Max(start.x, end.x), Mathf.Max(start.y, end.y));
            else
                for (int i = 0; i < _zoneBrushPlan.Count; i++)
                {
                    BuildingLot lot = _zoneBrushPlan[i].Lot;
                    Mark(i, lot.MinX, lot.MinZ, lot.MaxX, lot.MaxZ);
                }

            _lotPreviewMarkers = Mathf.Max(1, _zoneBrushPlan.Count);

            void Mark(int index, int left, int bottom, int right, int top)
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
            bool applied = _city.TryPaintDeepZone(start.x, start.y, end.x, end.y, StrokeType, _zoneDepth, _zoneBrushPlan);
            if (!applied) RefreshDeepZonePreview();
            return applied;
        }
    }
}
