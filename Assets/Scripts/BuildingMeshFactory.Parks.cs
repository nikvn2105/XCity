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

        // SmallPark and the legacy LargePark use the original 4 x 4 m layout.
        private static void BuildNeighborhoodPark(MeshBuilder mesh, bool fountain, uint seed, bool detailed)
        {
            const float ground = .047f, paving = .057f;
            mesh.AddFlatQuad(-2f, -2f, 2f, 2f, ground, LotGrass);
            const float halfPath = .43f;
            int sections = detailed ? 16 : 6;
            for (int i = 0; i < sections; i++)
            {
                var start = PathCenter(i / (float)sections);
                var end = PathCenter((i + 1f) / sections);
                var across = Vector3.right * halfPath;
                var paver = (i % 3 == 0) ? ParkStone : ParkPavers;
                mesh.AddQuad(start - across, end - across, end + across, start + across, Vector3.up, paver);
                if (detailed)
                {
                    var seam = Vector3.Lerp(start, end, .94f) + Vector3.up * .002f;
                    var joint = end + Vector3.up * .002f;
                    mesh.AddQuad(seam - across, joint - across, joint + across, seam + across,
                        Vector3.up, ParkStone);
                }
            }

            // Connect the sitting area and the path at the widest open point.
            mesh.AddFlatQuad(-.48f, -.01f, 1.67f, .98f, paving + .004f, ParkPavers);
            if (fountain)
            {
                AddPocketFountain(mesh, .88f, -.96f, detailed);
                mesh.AddFlatQuad(.45f, -.50f, 1.42f, .01f, paving, ParkPavers);
                AddParkSeat(mesh, .92f, .77f);
            }
            else
            {
                AddParkPergola(mesh, .87f, .46f, detailed);
                AddParkSeat(mesh, .88f, .73f);
            }

            AddPocketTree(mesh, -1.43f, -.98f, seed, detailed);
            AddPocketTree(mesh, 1.43f, 1.43f, seed + 17u, detailed);
            if (!detailed) return;

            AddParkFlowers(mesh, -1.10f, 1.46f, seed);
            AddParkFlowers(mesh, fountain ? 1.31f : .89f, -1.72f, seed + 71u, .32f);
            AddParkBollard(mesh, -.73f, 1.77f);
            AddParkBollard(mesh, 1.80f, -.04f);

            static Vector3 PathCenter(float t) =>
                new Vector3(-.73f * Mathf.Sin(t * 2.25f), paving, 2f - 3.68f * t);
        }

        private static void AddParkPergola(MeshBuilder mesh, float x, float z, bool detailed)
        {
            const float width = 1.55f, depth = 1.04f, footing = .061f, roof = 2.22f;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int end = -1; end <= 1; end += 2)
                    mesh.AddSimpleBox(new Vector3(x + side * .67f, (roof + footing) * .5f, z + end * .43f),
                        new Vector3(.082f, roof - footing, .082f), ParkTimber, ParkTimber);
                mesh.AddSimpleBox(new Vector3(x, roof - .03f, z + side * .43f),
                    new Vector3(width, .105f, .098f), ParkTimber, ParkTimber);
            }
            int slats = detailed ? 7 : 4;
            for (int i = 0; i < slats; i++)
                mesh.AddSimpleBox(new Vector3(x + (i / (float)(slats - 1) - .5f) * 1.42f, roof, z),
                    new Vector3(.072f, .075f, depth), ParkTimber, ParkTimber);
        }

        private static void AddParkSeat(MeshBuilder mesh, float x, float z)
        {
            for (int side = -1; side <= 1; side += 2)
                mesh.AddSimpleBox(new Vector3(x + side * .43f, .23f, z),
                    new Vector3(.125f, .34f, .31f), ParkStone, ParkStone);
            mesh.AddSimpleBox(new Vector3(x, .445f, z), new Vector3(1.19f, .11f, .38f), ParkStone, ParkPavers);
            mesh.AddSimpleBox(new Vector3(x, .66f, z + .16f), new Vector3(1.19f, .32f, .084f), ParkStone, ParkPavers);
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

        private static void AddPocketTree(MeshBuilder mesh, float x, float z, uint seed, bool detailed)
        {
            if (detailed)
                TreeMeshFactory.AddYardTree(mesh, new Vector3(x, .05f, z), .37f, seed);
            else
                AddParkOverviewTree(mesh, x, z, .39f);
        }

        private static void AddParkFlowers(MeshBuilder mesh, float x, float z, uint seed, float depth = .48f)
        {
            mesh.AddSimpleBox(new Vector3(x, .142f, z), new Vector3(.90f, .18f, depth), ParkStone, ParkSoil);
            for (int i = 0; i < 7; i++)
            {
                var bloom = ((seed + (uint)i) % 3u) switch
                {
                    0 => new Color32(218, 170, 69, 255),
                    1 => new Color32(188, 102, 129, 255),
                    _ => new Color32(221, 212, 174, 255)
                };
                float dx = (i - 3) * .111f;
                float dz = (i % 2 == 0 ? -.08f : .08f);
                mesh.AddSimpleBox(new Vector3(x + dx, .26f, z + dz),
                    new Vector3(.076f, .068f, .084f), LotGrass, bloom);
            }
        }

        private static void AddParkBollard(MeshBuilder mesh, float x, float z)
        {
            var glow = new Color32(255, 213, 143, 0);
            mesh.AddCylinder(new Vector3(x, .053f, z), .052f, .045f, .58f, 6, ParkIron, false, ParkIron);
            mesh.AddCylinder(new Vector3(x, .613f, z), .048f, .048f, .047f, 6, glow, true, ParkIron);
        }
    }
}
