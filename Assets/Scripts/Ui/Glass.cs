using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    // Frosted glass container: a soft shadow, the blurred city (High graphics) and a tinted fill sit behind the
    // content. Taps on the glass stay on it; the shadow, which reaches past the glass, lets them through.
    internal sealed class Glass : VisualElement
    {
        private readonly VisualElement _content;

        internal Glass(string kind)
        {
            AddToClassList("x-glass");
            AddToClassList(kind);
            var fill = new GlassFill();
            hierarchy.Add(new GlassShadow(fill));
            hierarchy.Add(new GlassBackdrop(fill));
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

    // The blurred camera image (UiBlur) clipped to the glass shape, under the tinted fill. Draws nothing without it.
    internal sealed class GlassBackdrop : VisualElement
    {
        private const int Segments = 6;
        private static readonly int Count = RoundedRectMesh.PerimeterCount(Segments);
        private static readonly float[] Xs = new float[Count], Ys = new float[Count];
        private static readonly ushort[] Indices = new ushort[Count * 3];
        private static readonly List<GlassBackdrop> Attached = new List<GlassBackdrop>();
        private static Texture _source;
        private readonly VisualElement _fill;

        static GlassBackdrop() => RoundedRectMesh.Fan(Count, Indices);

        internal static bool AnyAttached => Attached.Count > 0;

        internal static Texture Source
        {
            get => _source;
            set
            {
                if (_source == value) return;
                _source = value;
                foreach (var backdrop in Attached) backdrop.MarkDirtyRepaint();
            }
        }

        internal GlassBackdrop(VisualElement fill)
        {
            _fill = fill;
            pickingMode = PickingMode.Ignore;
            AddToClassList("x-glass__backdrop");
            generateVisualContent += Draw;
            RegisterCallback<AttachToPanelEvent>(_ => Attached.Add(this));
            RegisterCallback<DetachFromPanelEvent>(_ => Attached.Remove(this));
            // shortcut: UVs follow this element's own moves only; when PR 2 animates islands, also refresh on
            // transform changes of the glass.
            RegisterCallback<GeometryChangedEvent>(_ => MarkDirtyRepaint());
        }

        private void Draw(MeshGenerationContext context)
        {
            if (_source == null || panel == null) return;
            float border = _fill.resolvedStyle.borderTopWidth;
            float width = layout.width - 2f * border, height = layout.height - 2f * border;
            if (!(width > 0f && height > 0f)) return;
            RoundedRectMesh.Perimeter(border, border, width, height,
                Mathf.Max(0f, _fill.resolvedStyle.borderTopLeftRadius - border), Segments, Xs, Ys);
            MeshWriteData mesh = context.Allocate(Count + 1, Indices.Length, _source);
            Vector2 screen = panel.visualTree.layout.size;
            Write(mesh, screen, border + width * 0.5f, border + height * 0.5f);
            for (int i = 0; i < Count; i++) Write(mesh, screen, Xs[i], Ys[i]);
            mesh.SetAllIndices(Indices);
        }

        // Each vertex samples the camera image under its own screen position (texture rows run bottom up).
        private void Write(MeshWriteData mesh, Vector2 screen, float x, float y)
        {
            Vector2 world = this.LocalToWorld(new Vector2(x, y));
            Vector2 uv = new Vector2(world.x / screen.x, 1f - world.y / screen.y);
#if !UNITY_6000_0_OR_NEWER
            Rect region = mesh.uvRegion;
            uv = region.position + Vector2.Scale(region.size, uv);
#endif
            mesh.SetNextVertex(new Vertex
            {
                position = new Vector3(x, y, Vertex.nearZ),
                tint = Color.white,
                uv = uv
            });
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
