using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        // Local +Z faces the curb. The pier is the only projection beyond a site.
        internal static void BuildMetricSite(MeshBuilder mesh, BuildingModel model, float width, float depth, bool full)
        {
            mesh.SetFrame(Vector3.zero, 0);
            float x = width / 2, z = depth / 2;
            var cream = new Color32(236, 219, 182, 255);
            var teal = new Color32(33, 104, 113, 255);
            var tile = new Color32(171, 76, 50, 255);
            var glass = new Color32(90, 154, 168, 255);
            bool green = model is BuildingModel.SmallPark or BuildingModel.ClockTower;
            mesh.AddFlatQuad(-x, -z, x, z, .03f, green ? LotGrass : ParkPavers);

            switch (model)
            {
                case BuildingModel.BusStop:
                    Shelter(0, -.55f, 5.2f, teal);
                    Box(3, 1.42f, .6f, .1f, 2.8f, .1f, ParkIron);
                    Box(3, 2.52f, .6f, .72f, .74f, .14f, teal);
                    mesh.AddBox(new Vector3(3, 2.54f, .68f), new Vector3(.48f, .29f, .04f), cream, cream,
                        wallSurface: BuildingSurface.NightSignage);
                    if (full)
                        for (int i = -7; i <= 7; i++)
                            Box(i * .5f, .05f, 1.68f, .44f, .03f, .24f, cream);
                    break;
                case BuildingModel.MetroStation:
                    // A stair between two parapets, with a glazed station hall behind.
                    Hall(0, -3.1f, 12, 4, teal);
                    Box(0, .09f, 1.15f, 4, .1f, 4.6f, ParkIron);
                    for (int i = 0; i < 8; i++)
                        Box(0, .16f + i * .115f, 3.2f - i * .55f, 3.8f, .16f, .54f, ParkStone);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Box(side * 2.04f, .68f, 1.2f, .25f, 1.3f, 4.7f, cream);
                        Box(side * 2.04f, 1.36f, 1.2f, .28f, .1f, 4.7f, teal);
                        Box(side * 2.04f, 2.3f, 3.36f, .16f, 2, .16f, ParkIron);
                        AddParkBench(mesh, new Vector3(side * 5, .04f, 2), 0, ParkStone);
                    }
                    Box(0, 3.38f, 1.36f, 5.3f, .22f, 5, teal);
                    mesh.AddBox(new Vector3(0, 3.1f, 3.75f), new Vector3(4, .45f, .12f), teal, teal,
                        wallSurface: BuildingSurface.NightSignage);
                    for (int i = -2; i <= 2; i++)
                        Box(i * .55f, 3.1f, 3.82f, .4f, .16f, .03f, cream);
                    break;
                case BuildingModel.Harbor:
                    Hall(-5, -1, 15, 7, teal);
                    Shelter(8, 4, 7, teal);
                    for (int i = 0; i < 6; i++)
                        Box(-10 + 4 * i, .13f, -11.5f, 3.96f, .2f, .9f, ParkStone);
                    Box(0, .17f, -15, 2.8f, .25f, 6, ParkTimber);
                    Box(0, .17f, -19, 10, .25f, 2, ParkTimber);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        for (int i = 0; i <= 3; i++)
                            Box(side * 1.3f, -1.5f, -12 - i * 2, .24f, 4, .24f, ParkIron);
                        Box(side * 4.7f, -1.5f, -19, .35f, 4.4f, .35f, ParkIron);
                    }
                    break;
                case BuildingModel.RiceFarm:
                case BuildingModel.VegetableFarm:
                    bool rice = model == BuildingModel.RiceFarm;
                    Hall(-5, -4, 11, 7, rice ? tile : teal);
                    Box(-5, 1.48f, -.32f, 5, 2.85f, .25f, ParkTimber);
                    for (int i = 0; i < 2; i++)
                    {
                        float cx = 4 + i * 4.3f;
                        if (rice)
                        {
                            mesh.AddCylinder(new Vector3(cx, .04f, -5), 1.86f, 1.86f, 4.3f, 12, ParkStone, true, ParkStone);
                            mesh.AddCylinder(new Vector3(cx, 4.34f, -5), 2, .25f, 1, 12, tile, true, tile);
                        }
                        else
                        {
                            Box(cx, 1.25f, -5, 3.6f, 2.4f, 7, glass);
                            mesh.AddGableRoof(new Vector3(cx, 2.45f, -5), 3.6f, 7, .9f, .13f, cream, teal);
                            for (int j = -1; j <= 1; j++)
                                Box(cx + j * 1.72f, 1.24f, -1.5f, .1f, 2.4f, .15f, teal);
                        }
                    }
                    for (int i = 0; i < 5; i++)
                    {
                        Box(4 + i * 1.36f, .39f, 3, 1.23f, .7f, 2, ParkTimber);
                        Box(4 + i * 1.36f, .8f, 3, 1, .2f, 1.8f, rice ? cream : LotGrass);
                    }
                    if (full)
                        for (int i = 0; i < 7; i++)
                            Box(-10 + i * 1.4f, .048f, 6, 1.28f, .02f, 4, ParkStone);
                    break;
                default:
                    bool plaza = model == BuildingModel.Plaza;
                    float loop = x - (plaza ? 4 : 2.2f);
                    AddParkLoop(mesh, loop, loop, .86f, ParkStone);
                    mesh.AddFlatQuad(-1.2f, -z, 1.2f, z, .08f, ParkPavers);
                    mesh.AddFlatQuad(-x, -1.2f, x, 1.2f, .081f, ParkPavers);
                    if (model == BuildingModel.ClockTower)
                    {
                        Box(0, .2f, 0, 4.2f, .32f, 4.2f, ParkStone);
                        Box(0, .53f, 0, 3.5f, .34f, 3.5f, cream);
                        Box(0, 3.55f, 0, 2.65f, 5.7f, 2.65f, cream);
                        Box(0, 6.46f, 0, 3.45f, .26f, 3.45f, teal);
                        Box(0, 7.91f, 0, 3.2f, 2.66f, 3.2f, ParkTimber);
                        AddHipRoof(mesh, new Vector3(0, 9.24f, 0), 3.9f, 3.9f, 2, teal);
                        for (int side = 0; side < 4; side++)
                        {
                            var normal = Quaternion.Euler(0, side * 90, 0) * Vector3.forward;
                            var right = Vector3.Cross(Vector3.up, normal);
                            var center = normal * 1.62f + Vector3.up * 7.91f;
                            int segments = full ? 24 : 12;
                            for (int n = 0; n < segments; n++)
                                mesh.AddTriangle(center, Dial(n), Dial(n + 1), normal, cream, BuildingSurface.NightSignage);
                            Hand(Vector3.up * .8f);
                            Hand(right * .5f + Vector3.up * .28f);
                            if (full)
                                for (int n = 0; n < 12; n++)
                                    mesh.AddBox(Dial(n * 2) - (Dial(n * 2) - center) * .12f, Vector3.one * .09f, teal, teal);

                            Vector3 Dial(int tick)
                            {
                                float angle = tick * 2 * Mathf.PI / segments;
                                return center + (right * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle)) * 1.05f;
                            }

                            void Hand(Vector3 length)
                            {
                                var edge = Vector3.Cross(length, normal).normalized * .055f;
                                var origin = center + normal * .02f;
                                mesh.AddQuad(origin - edge, origin + edge, origin + length + edge,
                                    origin + length - edge, normal, ParkIron);
                            }
                        }
                    }
                    else
                    {
                        if (plaza)
                        {
                            mesh.AddCylinder(new Vector3(0, .09f, 0), 5, 5, .06f, 32, ParkStone, true, ParkStone);
                            int basin = mesh.VertexCount;
                            AddPocketFountain(mesh, 0, 0, full);
                            mesh.ScaleVertices(basin, Vector3.zero, new Vector3(4, 2.4f, 4));
                            mesh.OffsetVertices(basin, Vector3.up * .04f);
                        }
                        for (int side = -1; side <= 1; side += 2)
                        for (int end = -1; end <= 1; end += 2)
                        {
                            float row = plaza ? 9 : 3.05f;
                            AddMetricParkTree(mesh, side * row, end * row, 1.48f, (uint)(717 + side + 4 * end), full);
                            AddParkBench(mesh, new Vector3(side * (plaza ? 5 : 2.8f), .09f, end * (loop - 1.2f)),
                                end > 0 ? Mathf.PI : 0, ParkStone);
                            if (plaza) AddMetricParkTree(mesh, side * 4, end * row, 1.65f, (uint)(880 + side + end), full);
                        }
                    }
                    break;
            }

            if (full && width >= 12)
                for (int side = -1; side <= 1; side += 2)
                    AddParkBollard(mesh, side * 1.65f, z - .55f);

            void Box(float cx, float cy, float cz, float w, float h, float d, Color32 color) =>
                mesh.AddBox(new Vector3(cx, cy, cz), new Vector3(w, h, d), color, color);

            void Shelter(float cx, float cz, float span, Color32 roof)
            {
                Box(cx, 1.42f, cz - .78f, span - .4f, 2.25f, .09f, glass);
                for (int i = -1; i <= 1; i++)
                    Box(cx + i * (span / 2 - .23f), 1.36f, cz - .7f, .13f, 2.68f, .13f, ParkIron);
                Box(cx, 2.76f, cz, span, .2f, 2.26f, roof);
                Box(cx, 2.65f, cz + .86f, span - .2f, .08f, .18f, cream);
                for (int i = -1; i <= 1; i += 2)
                    AddParkBench(mesh, new Vector3(cx + i * 1.03f, .05f, cz - .2f), 0, ParkStone);
            }

            void Hall(float cx, float cz, float span, float length, Color32 roof)
            {
                AddWindowBlock(mesh, new Vector3(cx, .04f, cz), span, length, 3.6f, 1, cream, teal);
                mesh.AddGableRoof(new Vector3(cx, 3.64f, cz), span, length, 1.5f, .34f, roof, cream);
                Box(cx, 1.44f, cz + length / 2, 2.8f, 2.8f, .18f, glass);
                Box(cx, 2.94f, cz + length / 2 + .45f, 3.5f, .18f, 1.1f, roof);
                if (full)
                    for (int i = -1; i <= 1; i++)
                        Box(cx + i * 1.35f, 1.44f, cz + length / 2 + .12f, .085f, 2.8f, .08f, teal);
            }
        }
    }
}
