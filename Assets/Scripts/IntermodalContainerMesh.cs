using UnityEngine;

namespace XCity
{
    internal static class IntermodalContainerMesh
    {
        // Three containers sit crosswise on a 1.072-unit rail deck.
        internal const float Width = .33f;
        internal const float Height = .36f;
        internal const float Length = .82f;
        internal const float HalfHeight = Height * .5f;
        internal const float YardFloor = .04f;

        internal static void Add(MeshBuilder mesh, Vector3 center, Color32 color, bool crosswise = false,
            bool detailed = true)
        {
            Color32 dark = Color32.Lerp(color, new Color32(30, 39, 44, 255), .28f);
            Color32 light = Color32.Lerp(color, new Color32(189, 196, 197, 255), .22f);
            if (!detailed)
            {
                Box(0f, 0f, 0f, Width, Height, Length, color);
                return;
            }

            Box(0f, 0f, 0f, Width - .012f, Height - .048f, Length - .038f, color);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(0f, 0f, side * (Length * .5f - .014f), Width, Height - .048f, .018f, dark);
                Box(0f, side * (HalfHeight - .012f), 0f, Width, .024f, Length, side < 0 ? dark : light);
            }

            for (int rib = -3; rib <= 3; rib++)
            for (int side = -1; side <= 1; side += 2)
                Box(side * (Width * .5f - .005f), 0f, rib * .095f, .010f, Height - .054f, .014f, light);

            for (int side = -1; side <= 1; side += 2)
                Box(side * .071f, 0f, -Length * .5f + .006f, .015f, Height - .060f, .012f, light);

            void Box(float x, float y, float z, float w, float h, float l, Color32 paint)
            {
                Vector3 offset = crosswise ? new Vector3(z, y, -x) : new Vector3(x, y, z);
                Vector3 dimensions = crosswise ? new Vector3(l, h, w) : new Vector3(w, h, l);
                mesh.AddBox(center + offset, dimensions, paint, paint, bottom: true);
            }
        }

        internal static float YardCenterHeight(int layer) => YardFloor + HalfHeight + layer * Height;

        internal static Vector3 YardOffset(int layer, bool port)
        {
            float side = port && (layer & 1) != 0 ? .88f : -.88f;
            return new Vector3(side, YardCenterHeight(port ? layer / 2 : layer), 0f);
        }

        internal static Vector3 YardPosition(RailYardSlot slot, float cellSize, bool port)
        {
            int x = slot.Cell / CitySimulation.GridSize, z = slot.Cell % CitySimulation.GridSize;
            return new Vector3((x + .5f) * cellSize, WorldTerrain.SurfaceY(x, z), (z + .5f) * cellSize) +
                YardOffset(slot.Layer, port);
        }

#if XCITY_CAPTURE_PREVIEW
        internal static void VerifySize(Vector3 size, string stage)
        {
            var expected = new Vector3(Width, Height, Length);
            if ((size - expected).sqrMagnitude > .000001f)
                throw new System.InvalidOperationException($"{stage} container measures {size}, expected {expected}.");
        }

        internal static void VerifySize(Transform cargo, string stage) =>
            VerifySize(Vector3.Scale(cargo.GetComponent<MeshFilter>().sharedMesh.bounds.size, cargo.lossyScale), stage);
#endif
    }
}
