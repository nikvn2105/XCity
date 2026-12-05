using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    // Day-by-day line chart for the statistics page. The grid, cursor and marker are styled children; the line and
    // the fading area under it are one mesh in the element's text colour (.x-chart in XCityPanels.uss).
    internal sealed class LineChart : VisualElement
    {
        private const float LineWidth = 2.5f, AreaAlpha = 0.22f;
        private readonly float[] _values = new float[DayHistory<CityDaySample>.Capacity];
        private readonly bool[] _recorded = new bool[DayHistory<CityDaySample>.Capacity];
        private readonly VisualElement _cursor, _marker;
        private int _count, _selected = -1;
        private float _min, _max = 1f;
        internal Action<int> Selected;

        internal LineChart()
        {
            AddToClassList("x-chart");
            for (int i = 0; i < 3; i++)
            {
                var grid = XUi.Styled(new VisualElement(), "x-chart__grid");
                grid.style.top = Length.Percent(i * 50f);
                Add(grid);
            }
            _cursor = XUi.Styled(new VisualElement(), "x-chart__cursor");
            _marker = XUi.Styled(new VisualElement(), "x-chart__marker");
            Add(_cursor);
            Add(_marker);
            generateVisualContent += Draw;
            RegisterCallback<ClickEvent>(evt =>
            {
                float width = contentRect.width;
                if (_count > 0 && width > 0f) Selected?.Invoke(ChartScale.Nearest(this.WorldToLocal(evt.position).x / width, _count));
            });
        }

        internal int Count => _count;

        internal void SetSamples(DayHistory<CityDaySample> history, int metric)
        {
            _count = history.Count;
            for (int i = 0; i < _count; i++)
            {
                _recorded[i] = ChartScale.Recorded(history[i], metric);
                _values[i] = _recorded[i] ? ChartScale.Value(history[i], metric) : 0f;
            }
            (_min, _max) = ChartScale.Range(history, metric);
            MarkDirtyRepaint();
            PlaceMarker();
        }

        internal float AxisValue(float at) => ChartScale.Lerp(_min, _max, at);

        internal void Select(int index)
        {
            _selected = index;
            PlaceMarker();
        }

        private void PlaceMarker()
        {
            bool shown = _selected >= 0 && _selected < _count && _recorded[_selected];
            _cursor.style.display = _marker.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (!shown) return;
            _cursor.style.left = _marker.style.left = Length.Percent(ChartScale.X(_selected, _count) * 100f);
            _marker.style.top = Length.Percent((1f - ChartScale.Y(_values[_selected], _min, _max)) * 100f);
        }

        private void Draw(MeshGenerationContext context)
        {
            float width = contentRect.width, height = contentRect.height;
            int segments = 0;
            for (int i = 1; i < _count; i++)
                if (_recorded[i - 1] && _recorded[i]) segments++;
            if (segments == 0 || !(width > 0f && height > 0f)) return;
            Color line = resolvedStyle.color;
            Color top = new Color(line.r, line.g, line.b, AreaAlpha), bottom = new Color(line.r, line.g, line.b, 0f);
            MeshWriteData mesh = context.Allocate(segments * 8, segments * 12);
            int vertex = 0;
            for (int i = 1; i < _count; i++)
            {
                if (!_recorded[i - 1] || !_recorded[i]) continue;
                Vector2 a = Point(i - 1, width, height), b = Point(i, width, height);
                Quad(mesh, ref vertex, a, b, new Vector2(b.x, height), new Vector2(a.x, height), top, bottom);
                Vector2 edge = new Vector2(a.y - b.y, b.x - a.x).normalized * (LineWidth * 0.5f);
                Quad(mesh, ref vertex, a - edge, b - edge, b + edge, a + edge, line, line);
            }
        }

        private Vector2 Point(int index, float width, float height) =>
            new Vector2(ChartScale.X(index, _count) * width, (1f - ChartScale.Y(_values[index], _min, _max)) * height);

        // Corners clockwise from the top left; the first two take the upper colour, the last two the lower.
        private static void Quad(MeshWriteData mesh, ref int vertex, Vector2 a, Vector2 b, Vector2 c, Vector2 d,
            Color upper, Color lower)
        {
            mesh.SetNextVertex(new Vertex { position = new Vector3(a.x, a.y, Vertex.nearZ), tint = upper });
            mesh.SetNextVertex(new Vertex { position = new Vector3(b.x, b.y, Vertex.nearZ), tint = upper });
            mesh.SetNextVertex(new Vertex { position = new Vector3(c.x, c.y, Vertex.nearZ), tint = lower });
            mesh.SetNextVertex(new Vertex { position = new Vector3(d.x, d.y, Vertex.nearZ), tint = lower });
            foreach (int corner in Corners) mesh.SetNextIndex((ushort)(vertex + corner));
            vertex += 4;
        }

        private static readonly int[] Corners = { 0, 1, 2, 0, 2, 3 };
    }
}
