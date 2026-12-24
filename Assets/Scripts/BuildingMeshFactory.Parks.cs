using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 ParkStone = new Color32(166, 174, 166, 255);
        private static readonly Color32 ParkPavers = new Color32(193, 189, 175, 255);
        private static readonly Color32 ParkTimber = new Color32(127, 91, 59, 255);
        private static readonly Color32 ParkSoil = new Color32(99, 80, 58, 255);
        private static readonly Color32 ParkIron = new Color32(62, 70, 62, 255);
        private static readonly Color32 ParkWater = new Color32(64, 121, 129, 255);

        private const float ParkPathY = .065f;

        internal static void BuildMetricPark(MeshBuilder mesh, BuildingModel model, float width, float depth, bool detailed)
        {
            mesh.SetFrame(Vector3.zero, 0);
            float halfWidth = width * .5f, halfDepth = depth * .5f;
            mesh.AddFlatQuad(-halfWidth, -halfDepth, halfWidth, halfDepth, .035f, LotGrass);

            if (model == BuildingModel.LargePark)
            {
                // A loop around the open lawn, with seating bays off the walking strip.
                float x = halfWidth - 4f, z = halfDepth - 4f;
                AddParkLoop(mesh, x, z, 1f, ParkPavers);
                AddParkEntrance(mesh, z + 1f, halfDepth, 1.1f, ParkPavers);
                AddShadePavilion(mesh, 0, -4f, detailed, tiled: true);
                mesh.AddFlatQuad(-1f, -z + 1f, 1f, -6f, ParkPathY, ParkPavers);
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int row = -1; row <= 1; row++)
                        AddBoundaryTree(mesh, side * (halfWidth - 1.5f), row * 6f, row == side, detailed);
                    float seatX = side * 3.5f;
                    mesh.AddFlatQuad(seatX - 1.15f, z - 2.3f, seatX + 1.15f, z - 1f, ParkPathY, ParkStone);
                    AddParkBench(mesh, new Vector3(seatX, ParkPathY, z - 1.7f), 0f, ParkStone);
                    AddMetricParkTree(mesh, side * (x - 3f), z - 4.8f, 1.6f, (uint)(1409 + side), detailed);
                    AddMetricParkTree(mesh, side * (x - 2.8f), -z + 3.4f, 1.75f, (uint)(1451 + side), detailed);
                    if (detailed) AddParkBollard(mesh, side * 1.45f, halfDepth - .7f);
                }
                return;
            }

            // The botanical garden has a central promenade and ordered display beds.
            var gravel = new Color32(196, 177, 134, 255);
            const float walkHalf = 1.1f, promenadeHalf = 1.4f;
            float loopX = halfWidth - 4.5f, loopZ = halfDepth - 4.5f;
            AddParkLoop(mesh, loopX, loopZ, walkHalf, gravel);
            mesh.AddFlatQuad(-promenadeHalf, -loopZ + walkHalf, promenadeHalf, loopZ - walkHalf, ParkPathY, gravel);
            AddParkEntrance(mesh, loopZ + walkHalf, halfDepth, promenadeHalf, gravel);
            mesh.AddFlatQuad(-loopX + walkHalf, -walkHalf, -promenadeHalf, walkHalf, ParkPathY, gravel);
            mesh.AddFlatQuad(promenadeHalf, -walkHalf, loopX - walkHalf, walkHalf, ParkPathY, gravel);
            for (int side = -1; side <= 1; side += 2)
            {
                AddBoundaryTree(mesh, side * (halfWidth - 1.7f), 0f, true, detailed);
                for (int end = -1; end <= 1; end += 2)
                {
                    float z = end * (loopZ - 4.2f);
                    uint seed = (uint)(1511 + 11 * side + 2 * end);
                    AddBoundaryTree(mesh, side * (halfWidth - 1.7f), end * 8f, false, detailed);
                    AddMetricParkTree(mesh, side * (loopX - 3.5f), z, 1.8f, seed + 1u, detailed);
                    if (end > 0) AddGardenBed(side * 5.2f, z, seed);
                    else if (side > 0)
                    {
                        AddShadePavilion(mesh, 5.2f, z, detailed, tiled: false);
                        mesh.AddFlatQuad(4.1f, z + 2f, 6.3f, -walkHalf, ParkPathY, gravel);
                    }
                    else
                    {
                        var pond = new Vector3(-5.2f, .035f, z);
                        mesh.AddCylinder(pond, 2.7f, 2.7f, .19f, 10, ParkStone, true, ParkStone);
                        mesh.AddCylinder(pond + Vector3.up * .19f, 2.4f, 2.4f, .025f, 10, LandmarkWater, true, LandmarkWater);
                    }
                    AddMetricParkTree(mesh, side * (loopX - 4f), end * (halfDepth - 2.7f), 1.5f, seed, detailed);
                }
            }

            void AddGardenBed(float x, float z, uint seed)
            {
                const float bedWidth = 3.4f, bedDepth = 2.4f;
                var foot = new Vector3(x, .035f, z);
                if (detailed)
                    AddFlowerbed(mesh, foot, bedWidth, bedDepth, seed);
                else
                {
                    mesh.AddSimpleBox(foot + Vector3.up * .08f, new Vector3(bedWidth, .16f, bedDepth), ParkStone, ParkSoil);
                    mesh.AddSimpleBox(foot + Vector3.up * .21f, new Vector3(bedWidth - .4f, .13f, bedDepth - .4f),
                        FoliageGreen, FlowerPalette[(int)(seed % 4u)]);
                }
            }
        }

        private static void AddParkEntrance(MeshBuilder mesh, float loop, float front, float half, Color32 path)
        {
            mesh.AddQuad(new Vector3(-half, ParkPathY, loop), new Vector3(-1.1f, .055f, front),
                new Vector3(1.1f, .055f, front), new Vector3(half, ParkPathY, loop), Vector3.up, path);
        }

        // Keep the outermost crown inside the narrow verge at both detail levels.
        private static void AddBoundaryTree(MeshBuilder mesh, float x, float z, bool tall, bool full)
        {
            int n = full ? 7 : 4;
            float y = tall ? 2.8f : 2.05f;
            var leaf = tall ? new Color32(52, 102, 73, 255) : new Color32(106, 143, 72, 255);
            mesh.AddCylinder(new Vector3(x, .035f, z), .17f, .12f, y, n, LandmarkBronze, false, LandmarkBronze);
            mesh.AddCylinder(new Vector3(x, y, z), 1.33f, .54f, tall ? 2.4f : 1.7f, n, leaf, true, leaf);
            if (!full) return;
            mesh.AddCylinder(new Vector3(x, y - .64f, z), .41f, 1.33f, .64f, n, FoliageGreen, false, leaf);
            mesh.AddCylinder(new Vector3(x, .035f, z + 1.75f), 1f, .69f, .72f, 6, FoliageGreen, true, leaf);
        }

        private static void AddShadePavilion(MeshBuilder mesh, float x, float z, bool full, bool tiled)
        {
            var wood = LandmarkBronze;
            mesh.AddFlatQuad(x - 2f, z - 2f, x + 2f, z + 2f, ParkPathY, ParkStone);
            for (int side = -1; side <= 1; side += 2)
            {
                float post = x + side * 1.65f;
                for (int end = -1; end <= 1; end += 2)
                    mesh.AddBox(new Vector3(post, 1.48f, z + end * 1.65f), new Vector3(.22f, 2.88f, .22f), wood, wood);
                mesh.AddBox(new Vector3(post, 2.84f, z), new Vector3(.28f, .24f, 4.2f), wood, wood);
                if (full && !tiled)
                {
                    mesh.AddBox(new Vector3(post, .48f, z), new Vector3(.5f, .86f, 2.8f), FoliageGreen, FlowerPalette[2]);
                    for (int i = -2; i <= 2; i++)
                        mesh.AddCylinder(new Vector3(post, 2.17f, z + i * .54f), .12f, .23f, .62f, 5,
                            FlowerPalette[3], false, FoliageGreen);
                }
            }
            if (tiled)
            {
                mesh.AddBox(new Vector3(x, 3f, z), new Vector3(4.6f, .22f, 4.6f), wood, wood, bottom: true);
                AddHipRoof(mesh, new Vector3(x, 3.11f, z), 4.6f, 4.6f, 1.5f, new Color32(170, 77, 49, 255));
                if (full) AddParkBench(mesh, new Vector3(x, ParkPathY, z + 1.3f), Mathf.PI, ParkStone);
            }
            else
            {
                int n = full ? 5 : 2;
                for (int i = -n; i <= n; i++)
                    mesh.AddBox(new Vector3(x, 3f, z + i * 1.94f / n), new Vector3(4.2f, .16f, .19f),
                        wood, FoliageGreen, bottom: true);
            }
        }

        private static void AddParkLoop(MeshBuilder mesh, float x, float z, float halfPath, Color32 surface)
        {
            mesh.AddFlatQuad(-x - halfPath, -z - halfPath, x + halfPath, -z + halfPath, ParkPathY, surface);
            mesh.AddFlatQuad(-x - halfPath, z - halfPath, x + halfPath, z + halfPath, ParkPathY, surface);
            mesh.AddFlatQuad(-x - halfPath, -z + halfPath, -x + halfPath, z - halfPath, ParkPathY, surface);
            mesh.AddFlatQuad(x - halfPath, -z + halfPath, x + halfPath, z - halfPath, ParkPathY, surface);
        }

        private static void AddMetricParkTree(MeshBuilder mesh, float x, float z, float scale, uint seed, bool detailed)
        {
            var foot = new Vector3(x, .035f, z);
            if (detailed) TreeMeshFactory.AddWildTree(mesh, foot, scale, seed, .5f);
            else TreeMeshFactory.AddWildTreeOverview(mesh, foot, scale, seed, .5f);
        }

        private static void AddPocketFountain(MeshBuilder mesh, float x, float z, bool detailed)
        {
            var baseCenter = new Vector3(x, .052f, z);
            int sides = detailed ? 16 : 8;
            const float outerRadius = .59f, waterRadius = .47f;
            var waterLight = new Color32(148, 187, 184, 255);
            mesh.AddCylinder(baseCenter, outerRadius, outerRadius, .29f, sides, ParkStone, false, ParkStone);
            mesh.AddCylinder(baseCenter + Vector3.up * .22f, waterRadius, waterRadius, .01f, sides, ParkWater, true, ParkWater);
            Vector3 rim = baseCenter + Vector3.up * .29f;
            for (int i = 0; i < sides; i++)
            {
                var a = CirclePoint(i * Mathf.PI * 2 / sides);
                var b = CirclePoint((i + 1) * Mathf.PI * 2 / sides);
                mesh.AddQuad(rim + a * waterRadius, rim + a * outerRadius, rim + b * outerRadius,
                    rim + b * waterRadius, Vector3.up, ParkPavers);
                mesh.AddQuad(rim + a * waterRadius - Vector3.up * .065f, rim + a * waterRadius,
                    rim + b * waterRadius, rim + b * waterRadius - Vector3.up * .065f,
                    -(a + b), ParkStone);
            }
            mesh.AddCylinder(baseCenter + Vector3.up * .22f, .12f, .07f, .28f, 6, ParkStone, true, ParkPavers);
            mesh.AddCylinder(baseCenter + Vector3.up * .50f, .027f, .044f, .32f, 5, ParkWater, waterLight, true, waterLight);

            static Vector3 CirclePoint(float angle) => new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
        }

        private static void AddParkBollard(MeshBuilder mesh, float x, float z)
        {
            var glow = new Color32(255, 213, 143, 0);
            mesh.AddCylinder(new Vector3(x, .053f, z), .052f, .045f, .58f, 6, ParkIron, false, ParkIron);
            mesh.AddCylinder(new Vector3(x, .613f, z), .048f, .048f, .047f, 6, glow, true, ParkIron);
        }
    }
}
