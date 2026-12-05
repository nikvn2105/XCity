using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    // Frosted glass container: a soft shadow and a fill sit behind the content. Taps on the glass stay on it;
    // the shadow, which reaches past the glass, lets them through to the city.
    internal sealed class Glass : VisualElement
    {
        private readonly VisualElement _content;

        internal Glass(string kind)
        {
            AddToClassList("x-glass");
            AddToClassList(kind);
            var fill = new GlassFill();
            hierarchy.Add(new GlassShadow(fill));
            hierarchy.Add(fill);
            _content = new VisualElement { name = "content", pickingMode = PickingMode.Ignore };
            _content.AddToClassList("x-glass__content");
            hierarchy.Add(_content);
        }

        public override VisualElement contentContainer => _content;
    }

    internal sealed class GlassFill : VisualElement
    {
        internal GlassFill()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("x-glass__fill");
        }
    }

    // USS has no box-shadow: a ring from the glass outline (28% black) out to an outline 24 larger and 8 lower
    // (clear). Nothing is drawn under the glass, so the glass keeps its own tint.
    internal sealed class GlassShadow : VisualElement
    {
        private const int Segments = 6;
        private const float Spread = 24f, Offset = 8f, Opacity = 0.28f;
        private static readonly int Count = RoundedRectMesh.PerimeterCount(Segments);
        // Scratch buffers shared by every shadow: UI Toolkit builds meshes on the main thread only.
        private static readonly float[] Xs = new float[Count], Ys = new float[Count];
        private static readonly ushort[] Indices = new ushort[Count * 6];
        private readonly VisualElement _fill;

        static GlassShadow() => RoundedRectMesh.Ring(Count, Indices);

        internal GlassShadow(VisualElement fill)
        {
            _fill = fill;
            pickingMode = PickingMode.Ignore;
            AddToClassList("x-glass__shadow");
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            float width = layout.width, height = layout.height;
            if (!(width > 0f && height > 0f)) return;
            float radius = _fill.resolvedStyle.borderTopLeftRadius;
            MeshWriteData mesh = context.Allocate(Count * 2, Indices.Length);
            RoundedRectMesh.Perimeter(0f, 0f, width, height, radius, Segments, Xs, Ys);
            Write(mesh, new Color(0f, 0f, 0f, Opacity));
            RoundedRectMesh.Perimeter(-Spread, Offset - Spread, width + 2f * Spread, height + 2f * Spread,
                radius + Spread, Segments, Xs, Ys);
            Write(mesh, Color.clear);
            mesh.SetAllIndices(Indices);
        }

        private static void Write(MeshWriteData mesh, Color32 tint)
        {
            for (int i = 0; i < Count; i++)
                mesh.SetNextVertex(new Vertex { position = new Vector3(Xs[i], Ys[i], Vertex.nearZ), tint = tint });
        }
    }
}
