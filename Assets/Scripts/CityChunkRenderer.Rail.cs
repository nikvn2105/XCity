using UnityEngine;

namespace XCity
{
    internal static class RailAlignment
    {
        internal static Vector3 Direction(int d) => d switch
        {
            0 => Vector3.left, 1 => Vector3.right, 2 => Vector3.back, _ => Vector3.forward
        };

        internal static void Sample(Vector3 center, Vector3 entry, Vector3 exit, float t, out Vector3 point, out Vector3 tangent)
        {
            float u = 1f - t;
            point = center + u * u * entry + t * t * exit;
            tangent = (-u * entry + t * exit).normalized;
        }
    }

    internal sealed partial class CityChunkRenderer
    {
        private static readonly Color32 Ballast = new Color32(102, 106, 108, 255);
        private static readonly Color32 Sleeper = new Color32(92, 69, 60, 255);
        private static readonly Color32 RailSteel = new Color32(189, 192, 202, 255);

        private void AddRailTile(MeshBuilder mesh, Vector3 center, CityCell cell, TerrainPatch surface, bool detailed)
        {
            mesh.SetFrame(center, 0);
            float half = _cellSize * 0.5f;
            if (surface.IsSlope) AddSlopedGround(mesh, surface, NeutralLand);
            else Rect(mesh, -half, -half, half, half, 0.010f, NeutralLand);
            int first = -1, second = -1, count = 0;
            // Keep a visible rail end when the adjacent tile is bulldozed.
            for (int d = 0; d < 4; d++)
                if (((int)cell.RailLinks & (1 << d)) != 0)
                {
                    if (count == 0) first = d;
                    else if (count == 1) second = d;
                    count++;
                }
            if (count == 2)
                Track(RailAlignment.Direction(first) * half, RailAlignment.Direction(second) * half,
                    first != (second ^ 1) ? (detailed ? 8 : 4) : (detailed ? 6 : 2));
            else if (count == 4)
            {
                Track(Vector3.left * half, Vector3.right * half, detailed ? 6 : 2);
                Track(Vector3.back * half, Vector3.forward * half, detailed ? 6 : 2);
            }
            else
                for (int d = 0; d < 4; d++)
                    if (((int)cell.RailLinks & (1 << d)) != 0)
                        Track(RailAlignment.Direction(d) * half, Vector3.zero, detailed ? 4 : 2);

            void Track(Vector3 start, Vector3 end, int segments)
            {
                Vector3 previous = default, previousSide = default;
                for (int i = 0; i <= segments; i++)
                {
                    RailAlignment.Sample(Vector3.zero, start, end, (float)i / segments, out var point, out var along);
                    if (along == Vector3.zero) along = (end - start).normalized;
                    Vector3 side = new Vector3(-along.z, 0f, along.x);
                    if (i > 0)
                    {
                        Strip(previous, previousSide, point, side, 0f, 0.64f, 0.038f, Ballast);
                        Strip(previous, previousSide, point, side, -0.28f, 0.043f, 0.075f, RailSteel);
                        Strip(previous, previousSide, point, side, 0.28f, 0.043f, 0.075f, RailSteel);
                    }
                    if (detailed && i > 0 && i < segments)
                        Strip(point - along * 0.084f, side, point + along * 0.084f, side, 0f, 0.49f, 0.057f, Sleeper);
                    previous = point;
                    previousSide = side;
                }
            }

            void Strip(Vector3 a, Vector3 sideA, Vector3 b, Vector3 sideB, float offset, float width, float height, Color32 color)
            {
                mesh.AddQuad(OnGround(a + sideA * (offset - width)), OnGround(a + sideA * (offset + width)),
                    OnGround(b + sideB * (offset + width)), OnGround(b + sideB * (offset - width)), Vector3.up, color);
                Vector3 OnGround(Vector3 point)
                {
                    point.y = surface.Sample(Mathf.Clamp01(point.x / _cellSize + 0.5f),
                        Mathf.Clamp01(point.z / _cellSize + 0.5f)) - center.y + height;
                    return point;
                }
            }
        }
    }
}
