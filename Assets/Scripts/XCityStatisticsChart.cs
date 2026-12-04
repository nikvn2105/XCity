using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace XCity
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class XCityStatisticsChart : MaskableGraphic, IPointerClickHandler
    {
        private readonly float[] _values = new float[DayHistory<CityDaySample>.Capacity];
        private readonly bool[] _recorded = new bool[DayHistory<CityDaySample>.Capacity];
        private int _count, _selected = -1;
        private float _minimum, _maximum;
        internal Action<int> OnSelect;

        internal void SetSamples(DayHistory<CityDaySample> history, int metric, bool available = true)
        {
            _count = history.Count;
            _minimum = float.PositiveInfinity;
            _maximum = float.NegativeInfinity;
            for (int i = 0; i < _count; i++)
            {
                _recorded[i] = available && (metric < 6 || history[i].demographicsRecorded);
                if (!_recorded[i]) continue;
                float value = _values[i] = Value(history[i], metric);
                _minimum = Mathf.Min(_minimum, value);
                _maximum = Mathf.Max(_maximum, value);
            }
            if (float.IsPositiveInfinity(_minimum)) { _minimum = 0f; _maximum = 1f; }
            if (metric is 2 or 3 or 4 or 6 or 7 or 8)
            {
                _minimum = 0f;
                _maximum = 100f;
            }
            else if (_maximum <= _minimum) _maximum = _minimum + Mathf.Max(1f, Mathf.Abs(_minimum) * 0.03f);
            SetVerticesDirty();
        }

        internal static float Value(CityDaySample sample, int metric) => metric switch
        {
            0 => sample.population,
            1 => sample.money,
            2 => sample.happiness,
            3 => sample.averageCongestion,
            4 => sample.garbageProduced == 0 ? 0f : sample.garbageCollected * 100f / sample.garbageProduced,
            5 => sample.PublicTransportRiders,
            6 => sample.childrenPercent,
            7 => sample.seniorsPercent,
            _ => sample.universityPercent
        };

        internal float AxisValue(float at) => Mathf.Lerp(_minimum, _maximum, at);

        internal void Select(int index)
        {
            if (_selected == index) return;
            _selected = index;
            SetVerticesDirty();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_count == 0 || OnSelect == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                rectTransform, eventData.position, eventData.pressEventCamera, out Vector2 local)) return;
            Rect bounds = rectTransform.rect;
            float at = Mathf.InverseLerp(bounds.xMin, bounds.xMax, local.x);
            OnSelect(Mathf.RoundToInt(at * (_count - 1)));
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect bounds = rectTransform.rect;
            for (int i = 0; i < 3; i++)
            {
                float y = Mathf.Lerp(bounds.yMin, bounds.yMax, i / 2f);
                Line(mesh, new Vector2(bounds.xMin, y), new Vector2(bounds.xMax, y), 1f, UiTheme.Divider);
            }
            Line(mesh, new Vector2(bounds.xMin, bounds.yMin), new Vector2(bounds.xMin, bounds.yMax), 1.5f, UiTheme.Outline);
            for (int i = 1; i < _count; i++)
                if (_recorded[i - 1] && _recorded[i]) Line(mesh, Point(i - 1, bounds), Point(i, bounds), 2.5f, UiTheme.MapTeal);
            if (_selected >= 0 && _selected < _count && _recorded[_selected])
            {
                Vector2 point = Point(_selected, bounds);
                Line(mesh, new Vector2(point.x, bounds.yMin), new Vector2(point.x, bounds.yMax), 1f, UiTheme.TextMuted);
                Line(mesh, point + Vector2.left * 5f, point + Vector2.right * 5f, 10f, UiTheme.Gold);
            }
        }

        private Vector2 Point(int index, Rect bounds) =>
            new Vector2(Mathf.Lerp(bounds.xMin, bounds.xMax, _count <= 1 ? 0.5f : index / (float)(_count - 1)),
                Mathf.Lerp(bounds.yMin, bounds.yMax, Mathf.InverseLerp(_minimum, _maximum, _values[index])));

        private static void Line(VertexHelper mesh, Vector2 from, Vector2 to, float width, Color32 color)
        {
            Vector2 step = to - from;
            if (step.sqrMagnitude < 0.0001f) return;
            Vector2 edge = new Vector2(-step.y, step.x).normalized * (width * 0.5f);
            int at = mesh.currentVertCount;
            mesh.AddVert(from - edge, color, Vector2.zero);
            mesh.AddVert(from + edge, color, Vector2.zero);
            mesh.AddVert(to + edge, color, Vector2.zero);
            mesh.AddVert(to - edge, color, Vector2.zero);
            mesh.AddTriangle(at, at + 1, at + 2);
            mesh.AddTriangle(at + 2, at + 3, at);
        }
    }
}
