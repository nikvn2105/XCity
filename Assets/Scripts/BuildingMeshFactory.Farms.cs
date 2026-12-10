using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 FarmGravel = new Color32(174, 152, 114, 255);
        private static readonly Color32 FarmConcrete = new Color32(186, 182, 169, 255);
        private static readonly Color32 FarmConcreteDark = new Color32(142, 140, 131, 255);
        private static readonly Color32 FarmMetal = new Color32(86, 112, 122, 255);
        private static readonly Color32 FarmTimber = new Color32(164, 106, 64, 255);
        private static readonly Color32 FarmGlass = new Color32(91, 120, 116, 255);
        private static readonly Color32 FarmDark = new Color32(46, 54, 52, 255);
        private static readonly Color32 FarmSafety = new Color32(236, 198, 86, 255);
        private static readonly Color32 FarmSack = new Color32(214, 192, 146, 255);
        private static readonly Color32 FarmLeafBright = new Color32(85, 115, 69, 255);
        private static readonly Color32 FarmNightLamp = new Color32(255, 224, 152, 0);
        private static readonly int[] FarmWheelSides = { -1, 1 };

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
            else
            {
                bool rice = model == BuildingModel.RiceFarm;
                BuildFarmHouse(mesh, rice, detail);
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

        private static void BuildFarmHouse(MeshBuilder mesh, bool rice, bool detail)
        {
            mesh.AddFlatQuad(-1.89f, -1.89f, 1.89f, 1.89f, .01f, FarmGravel);
            Color32 roof = rice ? new Color32(158, 72, 50, 255) : FarmMetal;
            // Main barn / packing house
            Box(mesh, -.60f, .52f, -.48f, 1.82f, 1.04f, 1.84f, rice ? FarmTimber : FarmConcrete);
            AddFarmGable(mesh, -.60f, -.48f, 2.08f, 2.08f, 1.04f, .42f, roof);
            Box(mesh, -.60f, .115f, -.48f, 1.88f, .20f, 1.89f, FarmConcreteDark);
            Box(mesh, -.60f, .055f, .68f, 1.27f, .09f, .62f, FarmConcrete);
            Box(mesh, -.60f, .83f, .65f, 1.30f, .10f, .52f, roof);
            Box(mesh, -1.17f, .43f, .86f, .09f, .78f, .09f, FarmTimber);
            Box(mesh, -.03f, .43f, .86f, .09f, .78f, .09f, FarmTimber);
            Box(mesh, -.60f, .54f, .46f, .78f, .86f, .08f, FarmDark);

            if (rice)
            {
                // Cylindrical grain silo + conical roof + water tank
                mesh.AddCylinder(new Vector3(1.12f, .01f, -.92f), .46f, .44f, 1.18f, 10, FarmMetal, true, FarmConcrete);
                mesh.AddCylinder(new Vector3(1.12f, 1.19f, -.92f), .48f, .12f, .34f, 10, FarmConcrete, true, FarmMetal);
                if (detail)
                {
                    mesh.AddCylinder(new Vector3(.34f, .01f, -1.42f), .24f, .24f, .62f, 8, FarmMetal, true, FarmConcrete);
                    Box(mesh, -1.24f, .14f, 1.12f, .48f, .24f, .38f, FarmSack);
                }
                AddRiceCombineHarvester(mesh, new Vector3(.96f, .01f, 1.02f), detail);
            }
            else
            {
                // Leafy-vegetable glazed greenhouse with structural ribs & seedling benches
                Box(mesh, 1.08f, .28f, -.88f, 1.18f, .56f, 1.46f, FarmGlass);
                AddFarmGable(mesh, 1.08f, -.88f, 1.24f, 1.52f, .56f, .24f, FarmGlass);
                if (detail)
                {
                    for (int beam = -1; beam <= 1; beam++)
                    {
                        float z = -.88f + beam * .71f;
                        Box(mesh, .49f, .28f, z, .045f, .56f, .045f, FarmMetal);
                        Box(mesh, 1.67f, .28f, z, .045f, .56f, .045f, FarmMetal);
                        BuildSlantedStrut(mesh, new Vector3(.46f,.57f,z), new Vector3(1.08f,.81f,z), .037f, FarmMetal);
                        BuildSlantedStrut(mesh, new Vector3(1.08f,.81f,z), new Vector3(1.70f,.57f,z), .037f, FarmMetal);
                    }
                    Box(mesh, -1.22f, .13f, 1.14f, .48f, .24f, .40f, FarmTimber);
                    Box(mesh, -1.22f, .27f, 1.14f, .40f, .06f, .32f, FarmLeafBright);
                }
                AddVegetableHarvester(mesh, new Vector3(.98f, .01f, 1.04f), detail);
            }

            if (detail)
            {
                Box(mesh, -1.14f, .66f, .46f, .24f, .28f, .05f, FarmGlass);
                Box(mesh, -.60f, 1.02f, .52f, .18f, .08f, .10f, FarmNightLamp);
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

        private static void AddRiceCombineHarvester(MeshBuilder mesh, Vector3 at, bool detail)
        {
            var body = new Color32(204, 68, 40, 255);
            var track = new Color32(40, 42, 38, 255);
            var header = new Color32(226, 174, 52, 255);
            // Crawler tracks suitable for wet paddy fields
            foreach (int side in FarmWheelSides)
                mesh.AddBox(at + new Vector3(side * .33f, .15f, -.04f), new Vector3(.17f, .28f, .96f), track, track);
            // Main harvester chassis, grain hopper & cab
            mesh.AddBox(at + new Vector3(0, .44f, -.08f), new Vector3(.56f, .38f, .92f), body, body);
            mesh.AddBox(at + new Vector3(0, .74f, .18f), new Vector3(.48f, .32f, .40f), FarmMetal, FarmGlass);
            mesh.AddBox(at + new Vector3(0, .72f, -.28f), new Vector3(.52f, .24f, .46f), FarmConcrete, FarmSack);
            // Wide low cutter header + front reel
            mesh.AddBox(at + new Vector3(0, .20f, .56f), new Vector3(.96f, .18f, .26f), header, header);
            if (detail)
            {
                mesh.AddBox(at + new Vector3(0, .33f, .64f), new Vector3(.92f, .10f, .10f), FarmDark, FarmDark);
                // Side unloading auger pipe
                mesh.AddBox(at + new Vector3(-.38f, .76f, -.18f), new Vector3(.42f, .08f, .08f), FarmConcrete, FarmConcrete);
            }
        }

        private static void AddVegetableHarvester(MeshBuilder mesh, Vector3 at, bool detail)
        {
            var body = new Color32(84, 146, 62, 255);
            var tire = new Color32(40, 42, 38, 255);
            // Compact wheeled tractor chassis + rear crate hopper
            mesh.AddBox(at + new Vector3(0, .34f, .10f), new Vector3(.44f, .28f, .78f), body, body);
            mesh.AddBox(at + new Vector3(0, .60f, .12f), new Vector3(.44f, .36f, .38f), FarmMetal, FarmGlass);
            mesh.AddBox(at + new Vector3(0, .42f, -.36f), new Vector3(.50f, .30f, .38f), FarmTimber, FarmLeafBright);
            // Low front leafy-crop cutting table + inclined conveyor
            mesh.AddBox(at + new Vector3(0, .14f, .58f), new Vector3(.76f, .12f, .24f), FarmMetal, FarmMetal);
            if (detail)
                mesh.AddBox(at + new Vector3(0, .38f, .34f), new Vector3(.30f, .10f, .46f), FarmDark, FarmLeafBright);
            foreach (int side in FarmWheelSides)
            {
                mesh.AddWheelCylinder(at + new Vector3(side * .30f, .24f, -.26f), .24f, .16f, detail ? 10 : 6, tire, FarmConcrete);
                mesh.AddWheelCylinder(at + new Vector3(side * .28f, .16f, .36f), .16f, .12f, detail ? 8 : 6, tire, FarmConcrete);
            }
        }

        internal static void BuildFarmField(MeshBuilder mesh, TerrainPatch surface, Vector3 center, float size,
            FarmSoil soil, bool rice, bool detail, bool alongX)
        {
            var ground = soil switch
            {
                FarmSoil.Alluvial => new Color32(114, 88, 60, 255),
                FarmSoil.Loam => new Color32(146, 98, 64, 255),
                _ => new Color32(174, 146, 102, 255)
            };
            var furrowDark = new Color32((byte)(ground.r * 0.78f), (byte)(ground.g * 0.78f), (byte)(ground.b * 0.78f), 255);

            uint seed = Hash(Mathf.RoundToInt(center.x / Mathf.Max(1f, size)),
                Mathf.RoundToInt(center.z / Mathf.Max(1f, size)), rice ? 311 : 577);
            CropGrowthStage stage = FarmHarvestCycle.StageForPlotSeed(seed);

            mesh.SetFrame(center, 0);
            // Outer earthen bund / headland border
            Patch(.018f, .018f, .982f, .982f, .118f, ground);

            if (rice)
            {
                // Shallow paddy water visible in prepared/seedling/growing stages; dries in ripe/harvested
                if (stage <= CropGrowthStage.Growing)
                {
                    Color32 paddyWater = stage == CropGrowthStage.Prepared
                        ? new Color32(78, 126, 118, 255)
                        : new Color32(74, 118, 106, 255);
                    Patch(.068f, .068f, .932f, .932f, .136f, paddyWater);
                }
                else
                {
                    Patch(.068f, .068f, .932f, .932f, .132f, furrowDark);
                }

                int rows = detail ? 6 : 3;
                if (stage != CropGrowthStage.Prepared)
                {
                    for (int row = 0; row < rows; row++)
                    {
                        float t = .13f + (row + .5f) * .74f / rows;
                        float halfW = stage switch
                        {
                            CropGrowthStage.Seedling => .018f,
                            CropGrowthStage.Growing => .034f,
                            CropGrowthStage.Ripe => .042f,
                            _ => .026f
                        };
                        float lift = stage switch
                        {
                            CropGrowthStage.Seedling => .158f,
                            CropGrowthStage.Growing => .186f,
                            CropGrowthStage.Ripe => .208f,
                            _ => .150f
                        };
                        Color32 rowCol = stage switch
                        {
                            CropGrowthStage.Seedling => new Color32(128, 178, 76, 255),
                            CropGrowthStage.Growing => (row & 1) == 0 ? new Color32(74, 142, 54, 255) : new Color32(62, 126, 48, 255),
                            CropGrowthStage.Ripe => (row & 1) == 0 ? new Color32(214, 178, 66, 255) : new Color32(198, 160, 56, 255),
                            _ => new Color32(176, 148, 86, 255) // Harvested golden stubble
                        };
                        Patch(.085f, t - halfW, .915f, t + halfW, lift, rowCol);
                        // Crawler track ruts after harvest
                        if (detail && stage == CropGrowthStage.Harvested && (row == 1 || row == 4))
                            Patch(.085f, t - .012f, .915f, t + .012f, .142f, furrowDark);
                    }
                }
            }
            else
            {
                // Leafy vegetables grown on raised soil beds with distinct furrows
                int rows = detail ? 6 : 3;
                for (int row = 0; row < rows; row++)
                {
                    float t = .13f + (row + .5f) * .74f / rows;
                    // Raised soil bed
                    Patch(.085f, t - .046f, .915f, t + .046f, .144f, furrowDark);

                    if (stage == CropGrowthStage.Prepared) continue;

                    float halfW = stage switch
                    {
                        CropGrowthStage.Seedling => .020f,
                        CropGrowthStage.Growing => .034f,
                        CropGrowthStage.Ripe => .044f,
                        _ => .018f
                    };
                    float lift = stage switch
                    {
                        CropGrowthStage.Seedling => .162f,
                        CropGrowthStage.Growing => .180f,
                        CropGrowthStage.Ripe => .196f,
                        _ => .152f
                    };
                    Color32 leafCol = stage switch
                    {
                        CropGrowthStage.Seedling => new Color32(138, 184, 82, 255),
                        CropGrowthStage.Growing => (row & 1) == 0 ? new Color32(88, 152, 62, 255) : new Color32(74, 136, 54, 255),
                        CropGrowthStage.Ripe => (row & 1) == 0 ? new Color32(66, 144, 58, 255) : new Color32(82, 158, 66, 255),
                        _ => new Color32(114, 128, 72, 255) // Trimmed stems & leaf scraps
                    };
                    Patch(.095f, t - halfW, .905f, t + halfW, lift, leafCol);

                    if (detail && (stage == CropGrowthStage.Growing || stage == CropGrowthStage.Ripe))
                    {
                        Color32 headCol = stage == CropGrowthStage.Ripe
                            ? new Color32(146, 192, 86, 255)
                            : new Color32(118, 172, 76, 255);
                        for (int bunch = 1; bunch <= 5; bunch++)
                        {
                            float p = .10f + bunch * .14f;
                            Patch(p, t - .038f, p + .046f, t + .038f, lift + .020f, headCol);
                        }
                    }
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
