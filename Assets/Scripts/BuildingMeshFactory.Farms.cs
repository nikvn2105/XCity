using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 FarmConcrete = new Color32(186, 182, 169, 255);
        private static readonly Color32 FarmConcreteDark = new Color32(142, 140, 131, 255);
        private static readonly Color32 FarmMetal = new Color32(86, 112, 122, 255);
        private static readonly Color32 FarmTimber = new Color32(164, 106, 64, 255);
        private static readonly Color32 FarmDark = new Color32(46, 54, 52, 255);
        private static readonly Color32 FarmSafety = new Color32(236, 198, 86, 255);
        private static readonly Color32 FarmSack = new Color32(214, 192, 146, 255);
        private static readonly Color32 FarmLeafBright = new Color32(85, 115, 69, 255);
        private static readonly Color32 FarmNightLamp = new Color32(255, 224, 152, 0);

        internal static void BuildFarmBuilding(MeshBuilder mesh, BuildingModel model, Vector3 center,
            int facing, bool detail)
        {
            mesh.SetFrame(center + Vector3.up * BuildingVisual.BaseHeight, facing);
            if (model == BuildingModel.ForestryDepot)
            {
                Box(mesh, -.52f, .44f, -.56f, 1.25f, .85f, 1.14f, FarmTimber);
                Box(mesh, -.52f, .94f, -.56f, 1.40f, .14f, 1.28f, FarmMetal);
                Box(mesh, -.52f, .43f, .02f, .40f, .59f, .06f, FarmDark);
                for (int row = 0; row < (detail ? 3 : 1); row++)
                for (int log = 0; log < (detail ? 3 : 2); log++)
                    Box(mesh, .37f + log * .29f, .12f + row * .19f, -.12f, .22f, .18f, 1.28f, FarmTimber);
            }
            else if (BuildingRules.IsFarmFreightBuilding(model))
            {
                BuildFarmWarehouse(mesh, detail);
                if (model == BuildingModel.RiceMill)
                {
                    Box(mesh, -2.36f, 2.96f, -1.40f, 1.10f, 1.20f, 1.04f, FarmMetal);
                    Box(mesh, -.85f, 2.56f, -1.40f, 2.25f, .30f, .58f, FarmSafety);
                    Box(mesh, -2.36f, 3.61f, -1.40f, 1.26f, .10f, 1.18f, FarmSafety);
                }
            }
            mesh.SetFrame(Vector3.zero, 0);
        }

        private static void BuildFarmWarehouse(MeshBuilder mesh, bool detail)
        {
            mesh.AddFlatQuad(-3.8f, -3.8f, 3.8f, 3.8f, .01f, FarmConcrete);
            // Main insulated warehouse hall + pitched metal roof trim
            Box(mesh, 0f, 1.12f, -.85f, 6.40f, 2.24f, 4.65f, FarmConcrete);
            AddFarmGable(mesh, 0, -.85f, 6.68f, 4.96f, 2.24f, .46f, FarmMetal);
            Box(mesh, 0, .28f, -.85f, 6.46f, .53f, 4.68f, FarmConcreteDark);
            // Raised loading dock apron & overhead rain canopy
            Box(mesh, 0f, .20f, 2.12f, 6.20f, .40f, 1.28f, FarmConcreteDark);
            Box(mesh, 0f, 1.94f, 2.12f, 6.32f, .13f, 1.42f, FarmMetal);

            for (int dock = -1; dock <= 1; dock++)
            {
                float x = dock * 1.88f;
                Box(mesh, x, 1.00f, 1.495f, 1.34f, 1.34f, .025f, FarmDark);
                Box(mesh, x - .69f, 1.02f, 1.57f, .14f, 1.36f, .20f, FarmConcrete);
                Box(mesh, x + .69f, 1.02f, 1.57f, .14f, 1.36f, .20f, FarmConcrete);
                Box(mesh, x, 1.73f, 1.57f, 1.52f, .13f, .20f, FarmConcrete);
                if (!detail) continue;
                // Dock bumpers, canopy posts, night dock lamp & truck alignment stripes
                Box(mesh, x - .58f, .28f, 2.74f, .14f, .22f, .10f, FarmDark);
                Box(mesh, x + .58f, .28f, 2.74f, .14f, .22f, .10f, FarmDark);
                Box(mesh, x + .72f, .98f, 2.72f, .10f, 1.90f, .10f, FarmMetal);
                Box(mesh, x, 1.84f, 2.58f, .28f, .10f, .16f, FarmNightLamp);
                mesh.AddFlatQuad(x - .58f, 2.82f, x - .51f, 3.68f, .02f, FarmSafety);
                mesh.AddFlatQuad(x + .51f, 2.82f, x + .58f, 3.68f, .02f, FarmSafety);
            }

            if (detail)
            {
                // Rooftop vents
                Box(mesh, -2.72f, 2.48f, -2.42f, .46f, .20f, .64f, FarmMetal);
                Box(mesh, 2.72f, 2.48f, -2.42f, .46f, .20f, .64f, FarmMetal);
                // Stacked rice grain sacks (left dock) & wooden leafy-veg crates on pallets (right dock)
                Box(mesh, -2.64f, .52f, 2.18f, .58f, .24f, .46f, FarmSack);
                Box(mesh, -2.62f, .74f, 2.18f, .48f, .20f, .38f, FarmSack);
                Box(mesh, 2.66f, .52f, 2.18f, .58f, .26f, .48f, FarmTimber);
                Box(mesh, 2.66f, .67f, 2.18f, .50f, .08f, .40f, FarmLeafBright);
                Box(mesh, 2.10f, .50f, 2.26f, .46f, .22f, .42f, FarmTimber);
                Box(mesh, 2.10f, .63f, 2.26f, .38f, .08f, .34f, FarmLeafBright);
            }
        }

        private static void AddFarmGable(MeshBuilder mesh, float x, float z, float width, float depth,
            float eave, float rise, Color32 roof)
        {
            var leftBack = new Vector3(x - width * .5f, eave, z - depth * .5f);
            var leftFront = leftBack + Vector3.forward * depth;
            var rightBack = leftBack + Vector3.right * width;
            var rightFront = rightBack + Vector3.forward * depth;
            var ridgeBack = leftBack + new Vector3(width * .5f, rise, 0);
            var ridgeFront = ridgeBack + Vector3.forward * depth;
            var normal = new Vector3(rise, width * .5f, 0).normalized;
            mesh.AddQuad(leftBack, leftFront, ridgeFront, ridgeBack, new Vector3(-normal.x, normal.y, 0), roof);
            mesh.AddQuad(ridgeBack, ridgeFront, rightFront, rightBack, normal, roof);
            mesh.AddTriangle(leftBack, ridgeBack, rightBack, Vector3.back, roof);
            mesh.AddTriangle(leftFront, rightFront, ridgeFront, Vector3.forward, roof);
            Box(mesh, x - width * .5f, eave - .025f, z, .05f, .055f, depth, FarmDark);
            Box(mesh, x + width * .5f, eave - .025f, z, .05f, .055f, depth, FarmDark);
            Box(mesh, x, eave + rise, z, .06f, .05f, depth, roof);
        }
    }
}
