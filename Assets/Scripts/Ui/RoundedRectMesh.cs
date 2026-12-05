using System;

namespace XCity
{
    // Rounded-rectangle outlines for the glass meshes. Points run clockwise on screen (y down), corner by corner:
    // top-left, top-right, bottom-right, bottom-left; the top-left arc runs from (x, y + r) to (x + r, y).
    internal static class RoundedRectMesh
    {
        internal static int PerimeterCount(int segments) => 4 * (segments + 1);

        internal static void Perimeter(float x, float y, float w, float h, float radius, int segments,
            float[] xs, float[] ys)
        {
            float r = Math.Max(0f, Math.Min(radius, Math.Min(w, h) * 0.5f));
            int i = 0;
            Corner(x + r, y + r, 180.0);
            Corner(x + w - r, y + r, 270.0);
            Corner(x + w - r, y + h - r, 0.0);
            Corner(x + r, y + h - r, 90.0);

            void Corner(float cx, float cy, double startDegrees)
            {
                for (int s = 0; s <= segments; s++, i++)
                {
                    double angle = (startDegrees + 90.0 * s / segments) * Math.PI / 180.0;
                    xs[i] = cx + r * (float)Math.Cos(angle);
                    ys[i] = cy + r * (float)Math.Sin(angle);
                }
            }
        }

        // Vertex 0 is the centre, 1..count the outline.
        internal static void Fan(int count, ushort[] indices)
        {
            for (int t = 0; t < count; t++)
            {
                indices[t * 3] = 0;
                indices[t * 3 + 1] = (ushort)(t + 1);
                indices[t * 3 + 2] = (ushort)(t + 1 < count ? t + 2 : 1);
            }
        }

        // Inner outline 0..count-1, outer outline count..2count-1.
        internal static void Ring(int count, ushort[] indices)
        {
            for (int t = 0; t < count; t++)
            {
                int next = (t + 1) % count;
                indices[t * 6] = (ushort)t;
                indices[t * 6 + 1] = (ushort)(count + t);
                indices[t * 6 + 2] = (ushort)(count + next);
                indices[t * 6 + 3] = (ushort)t;
                indices[t * 6 + 4] = (ushort)(count + next);
                indices[t * 6 + 5] = (ushort)next;
            }
        }
    }
}
