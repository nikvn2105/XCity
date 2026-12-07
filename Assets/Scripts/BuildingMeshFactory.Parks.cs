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

        // Both catalog parks occupy a single 4 x 4 m lot. The path meets the
        // front boundary (+Z), with furnishings kept outside its walking strip.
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
