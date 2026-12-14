using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Vector3 FestivalScreenCenter = new Vector3(0, .53f, -.22f);
        private static readonly Vector3 FestivalScreenSize = new Vector3(.48f, .47f, .06f);

        internal static void BuildFestivalStage(MeshBuilder mesh, Vector3 size, bool full)
        {
            var frame = new Color32(66, 77, 92, 255);
            var deck = new Color32(46, 49, 64, 255);
            var cover = new Color32(19, 29, 47, 255);
            var trim = new Color32(33, 163, 179, 255);
            Box(new Vector3(0, .07f, -.04f), new Vector3(.96f, .14f, .82f), deck);
            Box(new Vector3(0, .12f, .38f), new Vector3(.9f, .04f, .034f), trim);
            Box(new Vector3(0, .94f, -.09f), new Vector3(.76f, .1f, .53f), cover);
            Box(FestivalScreenCenter, FestivalScreenSize, new Color32(39, 59, 88, 255));

            for (int side = -1; side <= 1; side += 2)
            {
                float post = side * .35f;
                Box(new Vector3(post, .53f, -.32f), new Vector3(.028f, .78f, .04f), frame);
                Box(new Vector3(post, .53f, .14f), new Vector3(.028f, .78f, .04f), frame);
                Box(new Vector3(post, .87f, -.09f), new Vector3(.035f, .06f, .5f), frame);
                Box(new Vector3(side * .42f, .34f, .085f), new Vector3(.105f, .4f, .15f), cover);
                if (!full) continue;
                for (int i = 0; i < 3; i++)
                    Box(new Vector3(side * .42f, .21f + i * .13f, .164f), new Vector3(.08f, .105f, .015f), frame);
            }
            for (int i = 0; i < 5; i++)
                Box(new Vector3((i - 2) * .13f, .855f, .12f), new Vector3(.052f, .09f, .067f), deck);
            if (full)
            {
                for (int i = 0; i < 4; i++)
                    Box(new Vector3(0, .022f + i * .017f, .455f - i * .027f), new Vector3(.21f, .04f, .055f), deck);
            }

            void Box(Vector3 center, Vector3 dimensions, Color32 color) =>
                mesh.AddBox(Vector3.Scale(center, size), Vector3.Scale(dimensions, size), color, color, bottom: true);
        }

        internal static void BuildFestivalStageLights(MeshBuilder mesh)
        {
            // Vertex alpha marks emissive surfaces in the existing building material.
            var cyan = new Color32(37, 225, 255, 3);
            var violet = new Color32(172, 69, 251, 3);
            for (int i = 0; i < 7; i++)
            {
                float height = .12f + (i * 3 % 5) * .059f;
                var color = i % 2 == 0 ? cyan : violet;
                mesh.AddBox(FestivalScreenCenter + new Vector3((i - 3) * .062f, -.18f + height * .5f, .032f),
                    new Vector3(.043f, height, .006f), color, color);
            }
            for (int i = 0; i < 5; i++)
            {
                var color = i % 2 == 0 ? violet : cyan;
                mesh.AddBox(new Vector3((i - 2) * .13f, .851f, .155f), new Vector3(.043f, .056f, .008f),
                    color, color, bottom: true);
            }
        }
    }
}
