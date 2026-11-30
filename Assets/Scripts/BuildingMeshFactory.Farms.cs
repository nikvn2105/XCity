using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 FarmGravel = new Color32(175, 152, 111, 255);
        private static readonly Color32 FarmConcrete = new Color32(188, 183, 168, 255);
        private static readonly Color32 FarmMetal = new Color32(88, 115, 125, 255);
        private static readonly Color32 FarmTimber = new Color32(170, 108, 63, 255);
        private static readonly Color32 FarmGlass = new Color32(137, 189, 171, 255);
        private static readonly Color32 FarmDark = new Color32(49, 58, 55, 255);

        internal static void BuildFarmBuilding(MeshBuilder mesh, BuildingModel model, Vector3 center,
            int facing, bool detail)
        {
            mesh.SetFrame(center + Vector3.up * CityChunkRenderer.BuildingBase, facing);
            if (model == BuildingModel.FarmWarehouse)
            {
                mesh.AddFlatQuad(-3.8f, -3.8f, 3.8f, 3.8f, .01f, FarmConcrete);
                Box(0f, 1.1f, -.8f, 6.3f, 2.2f, 4.7f, FarmConcrete);
                Box(0f, 2.25f, -.8f, 6.55f, .22f, 4.98f, FarmMetal);
                Box(0f, .19f, 2.15f, 6.1f, .38f, 1.22f, FarmGravel);
                Box(0f, 1.92f, 2.13f, 6.18f, .13f, 1.32f, FarmMetal);
                for (int dock = -1; dock <= 1; dock++)
                {
                    float x = dock * 1.86f;
                    Box(x, .99f, 1.565f, 1.23f, 1.28f, .07f, FarmDark);
                    if (!detail) continue;
                    Box(x + .67f, .97f, 2.69f, .10f, 1.89f, .10f, FarmMetal);
                    mesh.AddFlatQuad(x - .57f, 2.78f, x - .51f, 3.64f, .02f, new Color32(240, 213, 108, 255));
                    mesh.AddFlatQuad(x + .51f, 2.78f, x + .57f, 3.64f, .02f, new Color32(240, 213, 108, 255));
                }
                if (detail)
                {
                    Box(-2.79f, 2.44f, -2.48f, .44f, .18f, .62f, FarmMetal);
                    Box(2.79f, 2.44f, -2.48f, .44f, .18f, .62f, FarmMetal);
                    Box(2.72f, .52f, 2.20f, .55f, .29f, .46f, FarmTimber);
                }
            }
            else
            {
                bool rice = model == BuildingModel.RiceFarm;
                mesh.AddFlatQuad(-1.89f, -1.89f, 1.89f, 1.89f, .01f, FarmGravel);
                Box(-.58f, .52f, -.48f, 1.85f, 1.04f, 1.86f, rice ? FarmTimber : FarmConcrete);
                Box(-.58f, 1.16f, -.48f, 2.08f, .26f, 2.06f, rice ? new Color32(160, 73, 52, 255) : FarmMetal);
                Box(-.58f, .54f, .48f, .76f, .85f, .08f, FarmDark);
                if (rice)
                {
                    mesh.AddCylinder(new Vector3(1.13f, .01f, -.88f), .48f, .44f, 1.14f, 10, FarmMetal, true, FarmConcrete);
                    mesh.AddCylinder(new Vector3(1.13f, 1.15f, -.88f), .46f, .14f, .32f, 10, FarmConcrete, true, FarmMetal);
                }
                else
                {
                    Box(1.08f, .27f, -.89f, 1.18f, .54f, 1.45f, FarmGlass);
                    Box(1.08f, .59f, -.89f, 1.23f, .14f, 1.51f, FarmGlass);
                    if (detail)
                        for (int beam = -1; beam <= 1; beam++)
                            Box(1.08f + beam * .53f, .45f, -.89f, .045f, .45f, 1.54f, FarmMetal);
                }
                if (detail)
                {
                    Box(-1.11f, .65f, .47f, .23f, .28f, .048f, FarmGlass);
                    Box(-1.20f, .11f, 1.16f, .50f, .22f, .41f, FarmTimber);
                }
                AddParkedTractor(mesh, new Vector3(1.02f, .01f, 1.08f), rice, detail);
            }
            mesh.SetFrame(Vector3.zero, 0);

            void Box(float x, float y, float z, float width, float height, float length, Color32 color) =>
                mesh.AddBox(new Vector3(x, y, z), new Vector3(width, height, length), color, color);
        }

        private static void AddParkedTractor(MeshBuilder mesh, Vector3 at, bool rice, bool detail)
        {
            var body = rice ? new Color32(205, 62, 39, 255) : new Color32(91, 149, 62, 255);
            var tire = new Color32(40, 41, 35, 255);
            mesh.AddBox(at + new Vector3(0, .34f, .18f), new Vector3(.41f, .29f, .76f), body, body);
            mesh.AddBox(at + new Vector3(0, .58f, -.22f), new Vector3(.46f, .40f, .46f), FarmMetal, FarmGlass);
            mesh.AddBox(at + new Vector3(0, .80f, -.22f), new Vector3(.58f, .09f, .51f), body, body);
            if (detail)
                mesh.AddBox(at + new Vector3(-.15f, .55f, .27f), new Vector3(.06f, .31f, .07f), FarmDark, FarmDark);
            foreach (int side in FarmWheelSides)
            {
                mesh.AddWheelCylinder(at + new Vector3(side * .32f, .28f, -.29f), .28f, .18f,
                    detail ? 10 : 6, tire, FarmConcrete);
                mesh.AddWheelCylinder(at + new Vector3(side * .28f, .17f, .43f), .17f, .13f,
                    detail ? 8 : 6, tire, FarmConcrete);
            }
        }

        private static readonly int[] FarmWheelSides = { -1, 1 };

        internal static void BuildFarmField(MeshBuilder mesh, TerrainPatch surface, Vector3 center, float size,
            FarmSoil soil, bool rice, bool detail, bool alongX)
        {
            var ground = soil switch
            {
                FarmSoil.Alluvial => new Color32(122, 94, 63, 255),
                FarmSoil.Loam => new Color32(151, 102, 67, 255),
                _ => new Color32(170, 142, 95, 255)
            };
            mesh.SetFrame(center, 0);
            Patch(.018f, .018f, .982f, .982f, .121f, ground);
            if (rice) Patch(.070f, .070f, .930f, .930f, .135f, new Color32(82, 133, 116, 255));
            int rows = detail ? 6 : 3;
            for (int row = 0; row < rows; row++)
            {
                float t = .14f + (row + .5f) * .72f / rows;
                float width = rice ? .025f : .043f;
                Color32 green = (row & 1) == 0 ? new Color32(107, 161, 65, 255) : new Color32(76, 143, 53, 255);
                Patch(.09f, t - width, .91f, t + width, .167f, green);
                if (detail && !rice)
                    for (int bunch = 1; bunch <= 5; bunch++)
                    {
                        float position = .11f + bunch * .13f;
                        Patch(position, t - .045f, position + .038f, t + .045f, .188f,
                            new Color32(156, 185, 81, 255));
                    }
            }
            mesh.SetFrame(Vector3.zero, 0);

            void Patch(float u0, float v0, float u1, float v1, float lift, Color32 color)
            {
                if (!alongX) (u0, v0, u1, v1) = (v0, u0, v1, u1);
                mesh.AddQuad(Point(u0, v0, lift), Point(u0, v1, lift), Point(u1, v1, lift), Point(u1, v0, lift),
                    Vector3.up, color);
            }

            Vector3 Point(float u, float v, float lift) =>
                new Vector3((u - .5f) * size, surface.Sample(u, v) + lift, (v - .5f) * size);
        }
    }
}
