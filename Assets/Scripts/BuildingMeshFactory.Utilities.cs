using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 UtilityConcrete = new Color32(151, 154, 149, 255);
        private static readonly Color32 UtilitySteel = new Color32(78, 89, 92, 255);
        private static readonly Color32 UtilityPanel = new Color32(117, 133, 133, 255);
        private static readonly Color32 UtilityYard = new Color32(77, 80, 77, 255);
        private static readonly Color32 UtilityGlass = new Color32(45, 67, 76, 255);
        private static readonly Color32 UtilityLamp = new Color32(252, 219, 155, 0);
        private static readonly Color32 UtilityAmber = new Color32(181, 140, 65, 255);
        private static readonly Color32 UtilityRed = new Color32(149, 72, 61, 255);
        private static readonly Color32 UtilityWhite = new Color32(195, 197, 185, 255);
        private static readonly Color32 UtilityWater = new Color32(57, 91, 90, 255);

        // Local +Z faces the access road. Shore pipes extend out on local -Z.
        internal static float MetricUtilityGateX(BuildingModel model, float width) => model switch
        {
            BuildingModel.Landfill or BuildingModel.RecyclingCentre => -.325f * width,
            BuildingModel.Incinerator => .325f * width,
            _ => 0f
        };

        internal static void BuildMetricUtility(MeshBuilder mesh, BuildingModel model, float width, float depth,
            bool full, bool upgraded = false, bool animateScrapers = false)
        {
            mesh.SetFrame(Vector3.zero, 0);
            UtilityBox(mesh, 0, .06f, 0, width, .12f, depth, UtilityYard);
            float gate = MetricUtilityGateX(model, width);
            float front = depth * .5f - .25f;
            UtilityBox(mesh, gate, .125f, front - 2.25f, 4.8f, .012f, 4.5f, UtilityConcrete);
            UtilityLampPost(mesh, gate + 3, front - 1, 3.4f);
            if (full) UtilityLampPost(mesh, gate - 3, front - 1, 3.4f);

            switch (model)
            {
                case BuildingModel.DieselPlant:
                    UtilityDiesel(mesh, full);
                    break;
                case BuildingModel.WindPlant:
                    UtilityWind(mesh, full, includeRotor: !animateScrapers);
                    break;
                case BuildingModel.GasPlant:
                    UtilityGas(mesh, full);
                    break;
                case BuildingModel.CoalPlant:
                    UtilityCoal(mesh, full);
                    break;
                case BuildingModel.FusionPlant:
                    UtilityFusion(mesh, full);
                    break;
                case BuildingModel.WaterPump:
                case BuildingModel.LargeWaterPump:
                    UtilityPump(mesh, depth, model == BuildingModel.LargeWaterPump, upgraded, full);
                    break;
                case BuildingModel.SewagePlant:
                case BuildingModel.WastewaterWorks:
                    if (BuildingCatalog.IsStarterSewage(model, width, depth))
                        StarterTreatment(mesh, full, upgraded, animateScrapers);
                    else UtilityWastewater(mesh, depth, model == BuildingModel.WastewaterWorks, upgraded, full, animateScrapers);
                    break;
                case BuildingModel.Landfill:
                    UtilityLandfill(mesh, full);
                    break;
                case BuildingModel.Incinerator:
                    UtilityIncinerator(mesh, full);
                    break;
                case BuildingModel.RecyclingCentre:
                    UtilityRecycling(mesh, full);
                    break;
            }

            bool stacks = model == BuildingModel.DieselPlant || model == BuildingModel.GasPlant ||
                model == BuildingModel.CoalPlant || model == BuildingModel.Incinerator ||
                model == BuildingModel.FusionPlant;
            if (stacks)
            {
                for (int i = 0; TryMetricUtilityPlume(model, i, out var top, out bool steam); i++)
                {
                    if (steam) continue; // Cooling towers have their own shell around this opening.
                    float radius = model == BuildingModel.CoalPlant ? 1.45f :
                        model == BuildingModel.Incinerator ? .95f : model == BuildingModel.GasPlant ? .85f : .34f;
                    UtilityStack(mesh, top, radius, model == BuildingModel.CoalPlant ||
                        model == BuildingModel.Incinerator, full);
                }
            }

            if (model != BuildingModel.WindPlant)
            {
                float side = width * .5f - .35f;
                UtilityFence(mesh, new Vector3(-side, .12f, -front), new Vector3(-side, .12f, front), full);
                UtilityFence(mesh, new Vector3(side, .12f, front), new Vector3(side, .12f, -front), full);
                UtilityFence(mesh, new Vector3(-side, .12f, front), new Vector3(gate - 2.5f, .12f, front), full);
                UtilityFence(mesh, new Vector3(gate + 2.5f, .12f, front), new Vector3(side, .12f, front), full);
            }
        }

        internal static bool TryMetricUtilityPlume(BuildingModel model, int index, out Vector3 top, out bool steam)
        {
            steam = model == BuildingModel.FusionPlant;
            float direction = index == 0 ? -1 : 1;
            top = model switch
            {
                BuildingModel.DieselPlant when index < 3 => new Vector3(-4 + index * 2.6f, 10.5f, -5.6f),
                BuildingModel.GasPlant when index < 2 => new Vector3(direction * 8, 27, -11),
                BuildingModel.CoalPlant when index < 2 => new Vector3(direction * 8, 48, -16),
                BuildingModel.FusionPlant when index < 2 => new Vector3(direction * 27, 25, -18),
                BuildingModel.Incinerator when index == 0 => new Vector3(13, 32, -10),
                _ => Vector3.zero
            };
            return top.y > 0;
        }

        private static void UtilityDiesel(MeshBuilder b, bool full)
        {
            UtilityHall(b, -3, -2.5f, 11, 6.2f, 7.8f, UtilityPanel, 3, true);
            if (full)
                for (int i = 0; i < 14; i++)
                    UtilityBox(b, -8.2f + i * .78f, 3.8f, -6.48f, .15f, 4.9f, .15f, UtilitySteel);
            for (int i = 0; i < 2; i++)
            {
                float z = -4.8f + i * 3.35f;
                UtilityTube(b, new Vector3(4, 1.55f, z), new Vector3(10.6f, 1.55f, z), 1.05f, UtilityPanel, full ? 12 : 8);
                UtilityBox(b, 5.1f, .46f, z, .75f, .68f, 1.95f, UtilityConcrete);
                UtilityBox(b, 9.5f, .46f, z, .75f, .68f, 1.95f, UtilityConcrete);
                UtilityTube(b, new Vector3(4, 1.8f, z), new Vector3(3.1f, 2.75f, z), .17f, UtilityAmber);
            }
            UtilitySubstation(b, 7.4f, 3.2f, 2, full);
        }

        internal static readonly Vector3 MetricWindHub = new Vector3(0, 43, 1.5f);

        internal static void BuildMetricWindRotor(MeshBuilder b, Vector3 hub)
        {
            UtilityTube(b, hub - Vector3.forward * .9f, hub + Vector3.forward * .65f, .88f, UtilityPanel, 12);
            for (int i = 0; i < 3; i++)
            {
                float angle = i * (2 * Mathf.PI / 3);
                Vector3 radial = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0);
                Vector3 side = new Vector3(radial.y, -radial.x, 0);
                Vector3 a = hub + radial * .65f;
                Vector3 shoulder = hub + radial * 6;
                Vector3 tip = hub + radial * 21 + side * .4f - Vector3.forward * .22f;
                b.AddQuad(a - side * .38f, shoulder - side * 1.02f, shoulder + side * .57f, a + side * .39f,
                    Vector3.forward, UtilityWhite);
                b.AddTriangle(shoulder - side * 1.02f, tip, shoulder + side * .57f, Vector3.forward, UtilityWhite);
                Vector3 ridge = shoulder - Vector3.forward * .32f;
                b.AddTriangle(a - side * .38f, ridge, a + side * .39f, Vector3.back, UtilityPanel);
                b.AddTriangle(ridge, tip, shoulder - side * 1.02f, Vector3.back, UtilityWhite);
                b.AddTriangle(ridge, shoulder + side * .57f, tip, Vector3.back, UtilityPanel);
                b.AddTriangle(a - side * .38f, shoulder - side * 1.02f, ridge, -side, UtilityPanel);
                b.AddTriangle(a + side * .39f, ridge, shoulder + side * .57f, side, UtilityWhite);
            }
        }

        private static void UtilityWind(MeshBuilder b, bool full, bool includeRotor = true)
        {
            UtilityRound(b, 0, .12f, -1.5f, 3.6f, 3.15f, .72f, UtilityConcrete, 8);
            UtilityRound(b, 0, .84f, -1.5f, 1.36f, .61f, 42, UtilityWhite, full ? 14 : 9);
            UtilityHall(b, -4.6f, 2.3f, 2.7f, 2.4f, 2.7f, UtilitySteel, 1, true);
            UtilityBox(b, 0, 43, -1.25f, 2.2f, 2f, 4.5f, UtilityWhite);
            if (includeRotor) BuildMetricWindRotor(b, MetricWindHub);
            UtilityBox(b, .62f, 44.07f, -1.25f, .22f, .1f, .22f, UtilityLamp);
        }

        private static void UtilityGas(MeshBuilder b, bool full)
        {
            for (int i = -1; i <= 1; i += 2)
            {
                float x = i * 8;
                UtilityHall(b, x, -4, 12, 8.2f, 18, UtilityPanel, 3, true);
                UtilityBox(b, x, 7, -10.7f, 5.8f, 13.7f, 5.3f, UtilitySteel);
                UtilityRound(b, x, 8, -11, 1.55f, 1.55f, 5.3f, UtilityPanel);
                if (full)
                    for (int vent = 0; vent < 6; vent++)
                        UtilityBox(b, x, 5.4f + vent * .23f, 5.1f, 7.7f, .12f, .25f, UtilitySteel);
                UtilityTube(b, new Vector3(x, 4.5f, -12), new Vector3(i * 17, 4.5f, -12), .48f, UtilityAmber);
                UtilityTube(b, new Vector3(i * 17, 4.5f, -12), new Vector3(i * 17, 1.0f, 4), .46f, UtilityAmber);
            }
            UtilityHall(b, -12, 9.3f, 12, 5, 5.8f, UtilityConcrete, 4, false);
            UtilitySubstation(b, 13, 9.6f, 3, full);
        }

        private static void UtilityCoal(MeshBuilder b, bool full)
        {
            UtilityHall(b, 4, -7, 23, 26, 23, UtilitySteel, 5, true);
            UtilityHall(b, 14, 9.8f, 14, 9, 9, UtilityPanel, 4, true);
            for (int i = 0; i < 5; i++)
            {
                float x = -6.5f + 5.15f * i;
                UtilityBox(b, x, 13.6f, 4.6f, .48f, 26.8f, .58f, UtilityPanel);
                if (full && i < 4)
                    for (int level = 0; level < 3; level++)
                    {
                        Vector3 a = new Vector3(x, .5f + level * 8.6f, 4.9f);
                        Vector3 c = a + new Vector3(5.15f, 8.6f, 0);
                        UtilityTube(b, a, c, .16f, UtilityPanel, 4);
                        UtilityTube(b, new Vector3(c.x, a.y, a.z), new Vector3(a.x, c.y, a.z), .16f, UtilityPanel, 4);
                    }
            }
            UtilityBox(b, -23, 1.4f, -2, .55f, 2.6f, 25, UtilityConcrete);
            UtilityBox(b, -18, 1.4f, -14.5f, 10.4f, 2.6f, .55f, UtilityConcrete);
            UtilityMound(b, -17, -4, 5.4f, 9f, 4.9f, new Color32(54, 53, 49, 255));
            UtilityMound(b, -16.9f, 4.4f, 4.8f, 5.4f, 4.3f, UtilityYard);
            UtilityConveyor(b, new Vector3(-19, 3.8f, 1), new Vector3(-5, 17, -4));
            UtilitySubstation(b, 14, 17, 4, full);
        }

        private static void UtilityFusion(MeshBuilder b, bool full)
        {
            UtilityRound(b, 0, .12f, -5, 19, 19, 5, UtilityConcrete, 24);
            const int ringPanels = 24;
            for (int i = 0; i < ringPanels; i++)
            {
                float a = i * (2 * Mathf.PI / ringPanels);
                float c = (i + 1) * (2 * Mathf.PI / ringPanels);
                var left = new Vector3(19 * Mathf.Cos(a), 5.12f, -5 + 19 * Mathf.Sin(a));
                var right = new Vector3(19 * Mathf.Cos(c), 5.12f, -5 + 19 * Mathf.Sin(c));
                var rise = Vector3.up * 1.5f;
                var normal = (left + right) * .5f - new Vector3(0, 5.12f, -5);
                b.AddQuad(left, right, right + rise, left + rise, normal,
                    i % 3 == 0 ? UtilitySteel : UtilityGlass,
                    i % 3 == 0 ? BuildingSurface.Panel : BuildingSurface.Glazing);
            }
            UtilityDome(b, new Vector3(0, 6.62f, -5), 18, 26.38f, UtilityWhite, full ? 28 : 16, 7);
            UtilityRound(b, 0, 10, -5, 18.9f, 18.6f, 1.5f, UtilityPanel, 24);
            for (int i = 0; i < 2; i++)
            {
                TryMetricUtilityPlume(BuildingModel.FusionPlant, i, out var center, out _);
                int sides = full ? 22 : 14;
                UtilityRound(b, center.x, .12f, center.z, 7.4f, 4.6f, 17, UtilityConcrete, sides, false);
                UtilityRound(b, center.x, 17.12f, center.z, 4.6f, 5.9f, 7.88f, UtilityConcrete, sides, false);
                UtilityRound(b, center.x, 24.65f, center.z, 5.91f, 5.94f, .35f, UtilitySteel, sides, false);
                UtilityRound(b, center.x, 23.75f, center.z, 5.04f, 5.61f, 1.25f, UtilitySteel, sides);
            }
            UtilityHall(b, -15, 20, 23, 9.8f, 10, UtilityConcrete, 6, false, 2);
            UtilitySubstation(b, 22, 19, 5, full);
            UtilityLampPost(b, 16, -2, 5.5f);
        }

        private static void UtilityPump(MeshBuilder b, float depth, bool large, bool upgraded, bool full)
        {
            UtilityHall(b, large ? -6 : 0, large ? .2f : -.6f, large ? 14 : 10,
                large ? 8.45f : 5.56f, large ? 11 : 5, UtilityConcrete, large ? 4 : 3, true);
            float bank = -depth * .5f;
            var model = large ? BuildingModel.LargeWaterPump : BuildingModel.WaterPump;
            UtilityOutfalls(b, model, bank, large ? .65f : .49f, full);
            if (large)
            {
                UtilityClarifier(b, 9.25f, -6.65f, 3.65f, full);
                UtilityClarifier(b, 9.25f, 1.4f, 3.65f, full);
                UtilitySubstation(b, 10, 8.2f, 2, full);
            }
            UtilityShoreRail(b, bank, large ? 14 : 7.3f, full);
            if (upgraded) UtilityModuleHub(b, large ? 14.35f : 6.4f, depth * .5f - 2.4f, full);
        }

        private static void StarterTreatment(MeshBuilder b, bool full, bool upgraded, bool animateScrapers)
        {
            const BuildingModel model = BuildingModel.SewagePlant;
            TreatmentBasins(b, model, 16, full, animateScrapers);
            UtilityHall(b, 5.2f, 2.35f, 4.2f, 3.45f, 3.8f, UtilityConcrete, 2, false);
            UtilityBox(b, 5.2f, 3.66f, 2.35f, 4.5f, .18f, 4.1f, UtilitySteel);
            UtilityRound(b, 6, 3.75f, 1.65f, .61f, .61f, .45f, UtilityPanel);
            UtilityRound(b, 6, 4.2f, 1.65f, .49f, .49f, .03f, UtilitySteel);
            UtilityBox(b, 3.07f, 1.26f, 2.85f, .12f, 2.28f, 1.23f, UtilitySteel);
            UtilityBox(b, 2.85f, 2.58f, 2.85f, .62f, .09f, 1.55f, UtilityAmber);
            UtilityBox(b, 5.2f, 2.88f, 4.3f, 3.85f, .18f, .18f, UtilityAmber);
            UtilityBox(b, 5.2f, 2.76f, 4.34f, 2.7f, .07f, .09f, UtilityLamp);
            for (int i = 0; i < 2; i++)
            {
                float x = 4.02f + i * 2.06f;
                UtilityPumpMotor(b, x, -1.95f, full);
                UtilityTube(b, new Vector3(x, 1, -2.35f), new Vector3(x, 1, -3.85f), .16f, UtilityPanel);
            }
            UtilityTube(b, new Vector3(6.08f, 1, -3.85f), new Vector3(2, 1, -3.85f), .19f, UtilityPanel);
            UtilityTube(b, new Vector3(2, 1, -3.85f), new Vector3(2, 1.65f, -3.85f), .19f, UtilityPanel);
            UtilityTube(b, new Vector3(-3, 1.05f, -2.8f), new Vector3(-1.1f, 1.65f, -2.8f), .23f, UtilitySteel);
            UtilityTube(b, new Vector3(-1.1f, 1.65f, -2.8f), new Vector3(2, 1.65f, -2.8f), .23f, UtilitySteel);
            UtilityOutfalls(b, model, -6, .36f, full);
            UtilityShoreRail(b, -6, 7.3f, full);
            if (upgraded)
            {
                UtilityBox(b, 7.08f, .84f, -.25f, .75f, 1.44f, .66f, UtilitySteel);
                UtilityTube(b, new Vector3(7.08f, 1, -.25f), new Vector3(7.98f, 1, -.25f), .15f, UtilityAmber);
            }
            if (full) TreatmentAccess(b);
        }

        private static void TreatmentAccess(MeshBuilder b)
        {
            UtilityBox(b, -4.65f, .145f, 3.45f, 1.44f, .05f, 3.65f, UtilityConcrete);
            UtilityBox(b, -3.55f, .145f, 4.72f, 2.34f, .05f, 1.1f, UtilityConcrete);
            for (int i = 0; i < 7; i++)
            {
                float h = .17f * (i + 1);
                UtilityBox(b, -4.65f, .17f + h * .5f, 3.66f - i * .32f, 1.26f, h, .33f, UtilityPanel);
                UtilityBox(b, 7.32f, 1.25f + i * .14f, 2.1f, .1f, .07f, 1.44f, UtilitySteel);
                UtilityBox(b, 6, 4.24f, 1.29f + .12f * i, .68f, .035f, .035f, UtilityConcrete);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float x = -4.65f + side * .63f;
                UtilityTube(b, new Vector3(x, 1.3f, 3.7f), new Vector3(x, 2.36f, 1.72f), .05f, UtilityAmber);
                UtilityBox(b, x, .8f, 3.7f, .08f, 1.05f, .08f, UtilitySteel);
                UtilityBox(b, x, 1.83f, 1.72f, .08f, 1.08f, .08f, UtilitySteel);
            }
            UtilityTube(b, new Vector3(7.41f, .18f, 3.9f), new Vector3(7.41f, 3.66f, 3.9f), .08f, UtilityPanel);
            UtilityRound(b, .4f, .14f, .45f, .51f, .51f, .04f, UtilitySteel);
            UtilityBox(b, .4f, .17f, .45f, .55f, .03f, .09f, UtilityPanel);
        }

        private static void UtilityWastewater(MeshBuilder b, float depth, bool large, bool upgraded, bool full, bool animateScrapers)
        {
            UtilityHall(b, large ? -12 : -5, large ? 8.2f : 3.1f, large ? 16 : 8,
                large ? 10.95f : 4.95f, large ? 9.2f : 5.2f, UtilityConcrete, large ? 5 : 2, false, large ? 2 : 1);
            if (large)
            {
                UtilityBox(b, 12.3f, 1.05f, -9, 15.4f, 1.86f, 12, UtilityConcrete);
                UtilityBox(b, 12.3f, 2, -9, 14.3f, .06f, 10.8f, UtilityWater);
                for (int i = 0; i < 3; i++)
                    UtilityBox(b, 7.6f + 4.7f * i, 2.13f, -9, .38f, .25f, 11.6f, UtilityPanel);
                UtilityBox(b, 12.3f, 2.33f, -8.9f, 15.4f, .19f, 1.15f, UtilitySteel);
                UtilityDome(b, new Vector3(13.5f, 3.15f, 4.5f), 3.1f, 3.1f, UtilityPanel, 14, 5);
                UtilityDome(b, new Vector3(13.5f, 3.15f, 4.5f), 3.1f, -3.1f, UtilityPanel, 14, 5);
                UtilityTube(b, new Vector3(13.5f, 2.4f, 4.5f), new Vector3(13.5f, 2.4f, -5), .33f, UtilityAmber);
                UtilitySubstation(b, 15.4f, 12, 2, full);
            }
            var model = large ? BuildingModel.WastewaterWorks : BuildingModel.SewagePlant;
            TreatmentBasins(b, model, large ? 48 : 24, full, animateScrapers);
            float bank = -depth * .5f;
            UtilityOutfalls(b, model, bank, large ? .69f : .46f, full);
            UtilityShoreRail(b, bank, large ? 23 : 11.45f, full);
            if (upgraded) UtilityModuleHub(b, large ? 22.35f : 8.35f, depth * .5f - 2.4f, full);
        }

        private static void TreatmentBasins(MeshBuilder b, BuildingModel model, float width, bool full, bool animateScrapers)
        {
            for (int i = 0; TryUtilityScraper(model, width, i, out var pivot, out float radius); i++)
            {
                UtilityClarifier(b, pivot.x, pivot.z, radius, full);
                if (animateScrapers) continue;
                int first = b.VertexCount;
                BuildUtilityScraper(b);
                b.ScaleVertices(first, Vector3.zero, new Vector3(radius, 1, 1));
                b.OffsetVertices(first, pivot);
            }
        }

        private static void UtilityLandfill(MeshBuilder b, bool full)
        {
            var dirt = new Color32(119, 103, 83, 255);
            UtilityBox(b, 0, .19f, -4.4f, 42, .13f, 23, dirt);
            UtilityMound(b, -8.5f, -5, 11.7f, 9.8f, 7.85f, dirt);
            UtilityMound(b, 9, -5.2f, 11, 9.4f, 6.4f, new Color32(109, 105, 89, 255));
            UtilityBox(b, -21.3f, 1.55f, -4, .6f, 2.9f, 24, UtilityConcrete);
            UtilityBox(b, 21.3f, 1.55f, -4, .6f, 2.9f, 24, UtilityConcrete);
            UtilityBox(b, 0, 1.55f, -16, 43, 2.9f, .6f, UtilityConcrete);
            UtilityHall(b, -7.5f, 11, 7.1f, 3.3f, 5.6f, UtilityConcrete, 2, false);
            UtilityBox(b, -15.6f, .22f, 11.6f, 3.9f, .19f, 8.2f, UtilitySteel);
            UtilityParking(b, 8, 12, 4);
            if (full)
                for (int i = 0; i < 9; i++)
                    UtilityBox(b, -17 + i * 2.13f, 1.2f + (i % 3) * .3f, 2.5f - i % 3,
                        1.2f, .45f, .9f, i % 2 == 0 ? UtilityPanel : UtilityYard);
        }

        private static void UtilityIncinerator(MeshBuilder b, bool full)
        {
            UtilityHall(b, -5.2f, -4, 21, 18.2f, 17.3f, UtilityPanel, 3, true);
            UtilityHall(b, -5.2f, 5, 21, 9.2f, 5, UtilitySteel, 3, true);
            for (int i = 0; i < 3; i++)
            {
                float x = 7.8f + i * 3.35f;
                UtilityRound(b, x, .12f, -3.9f, 1.4f, 1.4f, 6.8f, UtilityConcrete);
                UtilityTube(b, new Vector3(x, 6.55f, -3.9f), new Vector3(x, 9.5f, -8.8f), .52f, UtilityPanel);
            }
            UtilityTube(b, new Vector3(6, 9.5f, -8.8f), new Vector3(13, 9.5f, -10), .67f, UtilitySteel);
            UtilityHall(b, -14.6f, 10.1f, 7.5f, 4.2f, 4.4f, UtilityConcrete, 2, false);
            UtilityParking(b, 3, 12, 3);
            if (full) UtilityLampPost(b, 16.3f, 7, 5.6f);
        }

        private static void UtilityRecycling(MeshBuilder b, bool full)
        {
            const float width = 24f;
            const float depth = 14f;
            const float z = -4.6f;
            UtilityHall(b, 1.5f, z, width, 7.6f, depth, UtilityPanel, 4, true);
            for (int i = 0; i < 4; i++)
            {
                float x = -10.5f + i * 6;
                float back = z - depth * .5f;
                Vector3 a = new Vector3(x, 7.6f, back);
                Vector3 c = new Vector3(x + 6, 10.5f, back);
                Vector3 d = c + Vector3.forward * depth;
                Vector3 e = a + Vector3.forward * depth;
                b.AddQuad(a, c, d, e, Vector3.up, UtilitySteel, surface: BuildingSurface.Roof);
                b.AddQuad(c, c - Vector3.up * 2.9f, d - Vector3.up * 2.9f, d, Vector3.right, UtilityGlass,
                    surface: BuildingSurface.Glazing);
                b.AddTriangle(a, c, c - Vector3.up * 2.9f, Vector3.back, UtilityPanel);
                b.AddTriangle(e, d, d - Vector3.up * 2.9f, Vector3.forward, UtilityPanel);
            }
            UtilityHall(b, -6.2f, 9.6f, 5.8f, 3.2f, 4, UtilityConcrete, 2, false);
            UtilityParking(b, 7.4f, 10.5f, 3);
            for (int i = 0; i < 3; i++)
            {
                float zBox = -7 + i * 3.1f;
                Color32 color = i == 0 ? UtilityAmber : i == 1 ? UtilityPanel : UtilityRed;
                UtilityBox(b, -14, 1.28f, zBox, 3.6f, 2.3f, 2.33f, color);
                if (full)
                    for (int rib = 0; rib < 6; rib++)
                        UtilityBox(b, -15.5f + rib * .57f, 1.28f, zBox + 1.18f, .14f, 2.12f, .11f, color);
            }
        }

        private static void UtilityHall(MeshBuilder b, float x, float z, float w, float h, float d, Color32 walls,
            int bays, bool doors, int floors = 1)
        {
            Vector3 center = new Vector3(x, .12f + h * .5f, z);
            Vector3 size = new Vector3(w, h, d);
            b.AddBox(center, size, walls, UtilitySteel, wallSurface: BuildingSurface.Panel,
                topSurface: BuildingSurface.Roof);
            float bay = w / bays;
            for (int i = 0; i < bays; i++)
            {
                float u = -w * .5f + (i + .5f) * bay;
                if (doors)
                    UtilityBox(b, x + u, .12f + h * .23f, z + d * .5f + .035f,
                        bay * .72f, h * .46f, .09f, UtilitySteel);
                for (int floor = 0; floor < floors; floor++)
                {
                    float sill = .12f + (floor + (doors ? .58f : .31f)) * h / floors;
                    float head = sill + Mathf.Min(1.75f, h * .29f);
                    // Front and rear industrial clerestories.
                    b.AddFacadeRect(center, size, 0, u - bay * .35f, u + bay * .35f, sill, head, UtilityGlass,
                        surface: BuildingSurface.Glazing);
                    b.AddFacadeRect(center, size, 1, u - bay * .35f, u + bay * .35f, sill, head, UtilityGlass,
                        surface: BuildingSurface.Glazing);
                }
            }
        }

        private static void UtilityBox(MeshBuilder b, float x, float y, float z, float w, float h, float d, Color32 color) =>
            b.AddBox(new Vector3(x, y, z), new Vector3(w, h, d), color, color);

        private static void UtilityRound(MeshBuilder b, float x, float y, float z, float r0, float r1,
            float height, Color32 color, int sides = 12, bool cap = true) =>
            b.AddCylinder(new Vector3(x, y, z), r0, r1, height, sides, color, cap, color);

        private static void UtilityTube(MeshBuilder b, Vector3 start, Vector3 end, float radius, Color32 color, int sides = 8)
        {
            Vector3 axis = (end - start).normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < .95f ? Vector3.up : Vector3.right).normalized;
            Vector3 v = Vector3.Cross(axis, u);
            Vector3 before = u * radius;
            for (int i = 1; i <= sides; i++)
            {
                float angle = i * (2 * Mathf.PI / sides);
                Vector3 after = i == sides ? u * radius : (u * Mathf.Cos(angle) + v * Mathf.Sin(angle)) * radius;
                b.AddQuad(start + before, end + before, end + after, start + after, (before + after).normalized, color);
                b.AddTriangle(start, start + before, start + after, -axis, color);
                b.AddTriangle(end, end + after, end + before, axis, color);
                before = after;
            }
        }

        private static void UtilityLampPost(MeshBuilder b, float x, float z, float height)
        {
            UtilityBox(b, x, .12f + height * .5f, z, .105f, height, .105f, UtilitySteel);
            UtilityBox(b, x, height + .18f, z + .19f, .38f, .13f, .56f, UtilitySteel);
            UtilityBox(b, x, height + .105f, z + .25f, .29f, .038f, .35f, UtilityLamp);
        }

        private static void UtilityFence(MeshBuilder b, Vector3 start, Vector3 end, bool full)
        {
            Vector3 length = end - start;
            if (length.sqrMagnitude < .64f) return;
            UtilityTube(b, start + Vector3.up * 1.62f, end + Vector3.up * 1.62f, .048f, UtilitySteel, 4);
            int spans = Mathf.CeilToInt(length.magnitude / (full ? 4 : 8));
            for (int i = 0; i <= spans; i++)
            {
                Vector3 post = start + length * (i / (float)spans);
                UtilityBox(b, post.x, .98f, post.z, .11f, 1.72f, .11f, UtilitySteel);
            }
            if (!full) return;
            UtilityTube(b, start + Vector3.up * .23f, end + Vector3.up * .23f, .038f, UtilitySteel, 4);
            int links = Mathf.CeilToInt(length.magnitude / .85f);
            Vector3 normal = Vector3.Cross(length, Vector3.up).normalized;
            Vector3 diagonal = Vector3.up * 1.39f;
            Vector3 offset = Vector3.up * .034f;
            for (int i = 0; i < links; i++)
            {
                Vector3 a = start + length * (i / (float)links);
                Vector3 c = start + length * ((i + 1f) / links);
                Vector3 lowA = a + Vector3.up * .23f;
                Vector3 lowB = c + Vector3.up * .23f;
                b.AddQuad(lowA, lowB + diagonal, lowB + diagonal + offset, lowA + offset, normal, UtilityPanel);
                b.AddQuad(lowB, lowA + diagonal, lowA + diagonal + offset, lowB + offset, -normal, UtilityPanel);
            }
        }

        private static void UtilitySubstation(MeshBuilder b, float x, float z, int bays, bool full)
        {
            UtilityBox(b, x, .22f, z, bays * 2.1f + .55f, .2f, 3.6f, UtilityConcrete);
            for (int i = 0; i < bays; i++)
            {
                float xx = x + (i - (bays - 1) * .5f) * 2.1f;
                UtilityBox(b, xx, 1.03f, z, 1.42f, 1.42f, 1.9f, UtilitySteel);
                UtilityRound(b, xx, 1.73f, z, .21f, .15f, .8f, UtilityAmber, 7);
                if (full)
                {
                    UtilityBox(b, xx, 1.63f, z - 1.3f, .1f, 3.02f, .1f, UtilitySteel);
                    UtilityBox(b, xx, 3.14f, z - 1.3f, 1.7f, .12f, .16f, UtilitySteel);
                    UtilityTube(b, new Vector3(xx, 2.5f, z), new Vector3(xx, 3.16f, z - 1.3f), .045f, UtilitySteel, 4);
                }
            }
        }

        private static void BuildPumpAnnex(MeshBuilder b, bool full)
        {
            UtilityBox(b, 0, .17f, 0, 7.8f, .1f, 7.8f, UtilityConcrete);
            UtilityBox(b, 0, .235f, 2.7f, 7.5f, .025f, 1.6f, UtilityYard);
            UtilityTube(b, new Vector3(-3.5f, 1, -2.6f), new Vector3(2.25f, 1, -2.6f), .26f, UtilitySteel);
            UtilityTube(b, new Vector3(-3.5f, 1, -2.6f), new Vector3(-3.5f, .2f, -2.6f), .26f, UtilitySteel);
            for (int i = -1; i <= 1; i += 2)
            {
                float x = i * 1.5f;
                UtilityPumpMotor(b, x, -.5f, full);
                UtilityTube(b, new Vector3(x, 1, -1), new Vector3(x, 1, -2.6f), .19f, UtilityPanel);
                UtilityBox(b, x, .54f, -2.6f, .6f, .64f, .55f, UtilityConcrete);
                UtilityBox(b, x, .26f, 2.7f, 2.4f, .02f, .085f, UtilityAmber);
            }
            UtilityBox(b, -3.12f, 1.11f, .84f, .84f, 1.8f, 1.12f, UtilityPanel);
            UtilityBox(b, -3.12f, 1.5f, 1.41f, .58f, .29f, .05f, UtilityGlass);
            UtilityLampPost(b, 3.3f, 2.95f, 3.25f);
            UtilityShoreRail(b, -4, 3.5f, full);
            UtilityFence(b, new Vector3(3.6f, .22f, -3.55f), new Vector3(3.6f, .22f, 1.9f), full);
        }

        private static void UtilityPumpMotor(MeshBuilder b, float x, float z, bool full)
        {
            UtilityBox(b, x, .39f, z, 1.45f, .43f, 2.3f, UtilityConcrete);
            UtilityRound(b, x, .58f, z - .4f, .63f, .52f, .78f, UtilityPanel);
            UtilityTube(b, new Vector3(x, 1, z), new Vector3(x, 1, z + 1), .4f, UtilitySteel);
            UtilityRound(b, x, 1.34f, z - .4f, .38f, .38f, .1f, UtilityAmber);
            if (!full) return;
            UtilityRound(b, x, 1.44f, z - .4f, .07f, .07f, .36f, UtilitySteel);
            UtilityRound(b, x, 1.8f, z - .4f, .26f, .26f, .07f, UtilityRed);
            for (int j = 0; j < 4; j++)
            {
                float at = z + .17f + j * .21f;
                UtilityTube(b, new Vector3(x, 1, at), new Vector3(x, 1, at + .065f), .44f, UtilityPanel);
            }
        }

        private static void UtilityModuleHub(MeshBuilder b, float x, float z, bool full)
        {
            UtilitySubstation(b, x, z, 1, full);
            UtilityTube(b, new Vector3(x, .65f, z + .7f), new Vector3(x, .65f, z + 2.1f), .23f, UtilityAmber);
        }

        private static void UtilityStack(MeshBuilder b, Vector3 top, float radius, bool banded, bool full)
        {
            int sides = full ? 14 : 8;
            float y = .12f;
            float h = top.y - y;
            UtilityRound(b, top.x, y, top.z, radius * 1.27f, radius, h * .70f, UtilityConcrete, sides);
            for (int i = 0; i < 4; i++)
            {
                float bottom = y + h * .70f + i * h * .075f;
                UtilityRound(b, top.x, bottom, top.z, radius, radius, h * .075f,
                    banded ? (i % 2 == 0 ? UtilityRed : UtilityWhite) : UtilitySteel, sides, false);
            }
            UtilityRound(b, top.x, top.y - .27f, top.z, radius * .81f, radius, .27f, UtilityYard, sides, false);
            UtilityRound(b, top.x, top.y - .28f, top.z, radius * .81f, radius * .81f, .02f, UtilityYard, sides);
            if (banded) UtilityBox(b, top.x + radius, top.y - .12f, top.z, .21f, .22f, .27f, UtilityLamp);
        }

        private static void UtilityDome(MeshBuilder b, Vector3 p, float radius, float height, Color32 color, int sides, int rings)
        {
            for (int ring = 0; ring < rings; ring++)
            {
                float a = ring * (Mathf.PI * .5f / rings);
                float c = (ring + 1) * (Mathf.PI * .5f / rings);
                float r0 = radius * Mathf.Cos(a), r1 = radius * Mathf.Cos(c);
                float y0 = height * Mathf.Sin(a), y1 = height * Mathf.Sin(c);
                for (int i = 0; i < sides; i++)
                {
                    float t0 = i * (Mathf.PI * 2 / sides);
                    float t1 = (i + 1) * (Mathf.PI * 2 / sides);
                    Vector3 u = new Vector3(Mathf.Cos(t0), 0, Mathf.Sin(t0));
                    Vector3 v = new Vector3(Mathf.Cos(t1), 0, Mathf.Sin(t1));
                    Vector3 normal = (u + v) * Mathf.Cos((a + c) * .5f) +
                        Vector3.up * (Mathf.Sin((a + c) * .5f) * Mathf.Sign(height));
                    Vector3 q = p + Vector3.up * y0;
                    Vector3 r = p + Vector3.up * y1;
                    if (ring == rings - 1)
                        b.AddTriangle(q + u * r0, q + v * r0, r, normal, color, surface: BuildingSurface.Roof);
                    else
                        b.AddQuad(q + u * r0, q + v * r0, r + v * r1, r + u * r1, normal, color,
                            surface: BuildingSurface.Roof);
                }
            }
        }

        internal static bool TryUtilityScraper(BuildingModel model, float width, int index, out Vector3 pivot, out float radius)
        {
            if (model == BuildingModel.SewagePlant && width == 16)
            {
                radius = 2.65f;
                pivot = new Vector3(-4.65f, 1.71f, -1.1f);
                return index == 0;
            }
            radius = model == BuildingModel.WastewaterWorks ? 4.85f : 3.6f;
            pivot = model switch
            {
                BuildingModel.WastewaterWorks when index < 4 => new Vector3(index % 2 == 0 ? -13.8f : -2.4f,
                    1.71f, index < 2 ? -10.35f : .5f),
                BuildingModel.SewagePlant when index < 2 => new Vector3(index == 0 ? -6.1f : 4.9f, 1.71f, -3.5f),
                _ => Vector3.zero
            };
            return pivot.y > 0;
        }

        internal static void BuildUtilityScraper(MeshBuilder b)
        {
            UtilityBox(b, .49f, .11f, 0, .97f, .18f, .62f, UtilitySteel);
            for (int i = -1; i <= 1; i += 2)
            {
                UtilityBox(b, .49f, .83f, i * .27f, .97f, .065f, .09f, UtilityAmber);
                for (int post = 0; post < 4; post++)
                    UtilityBox(b, .07f + post * .28f, .51f, i * .27f, .025f, .66f, .07f, UtilityPanel);
            }
            UtilityBox(b, .87f, -.28f, 0, .04f, .73f, .37f, UtilityPanel);
        }

        private static void UtilityClarifier(MeshBuilder b, float x, float z, float radius, bool full)
        {
            int sides = full ? 20 : 12;
            UtilityRound(b, x, .12f, z, radius, radius, 1.23f, UtilityConcrete, sides, false);
            UtilityRound(b, x, 1.13f, z, radius - .22f, radius - .22f, .055f, UtilityWater, sides);
            UtilityRound(b, x, 1.19f, z, radius - .22f, radius, .16f, UtilityPanel, sides, false);
            UtilityRound(b, x, 1.15f, z, .56f, .5f, .83f, UtilitySteel, 10);
        }

        private static void UtilityOutfalls(MeshBuilder b, BuildingModel model, float bank, float radius, bool full)
        {
            int count = BuildingCatalog.UtilityPipeCount(model);
            for (int i = 0; i < count; i++)
                UtilityOutfall(b, BuildingCatalog.UtilityPipeOffset(model, i), bank, radius, full);
        }

        private static void UtilityOutfall(MeshBuilder b, float x, float bank, float radius, bool full)
        {
            Vector3 a = new Vector3(x, 1.65f, bank + 3.2f);
            Vector3 c = new Vector3(x, 1.65f, bank - .25f);
            Vector3 d = new Vector3(x, .04f, bank - BuildingCatalog.UtilityPipeReach + .9f);
            Vector3 e = new Vector3(x, -.55f, bank - BuildingCatalog.UtilityPipeReach);
            int sides = full ? 12 : 8;
            UtilityTube(b, a, c, radius, UtilityPanel, sides);
            UtilityTube(b, c, d, radius, UtilityPanel, sides);
            UtilityTube(b, d, e, radius, UtilityPanel, sides);
            UtilityBox(b, x, .58f, bank + .7f, 1.65f * radius + .3f, 1.2f, .65f, UtilityConcrete);
            UtilityRound(b, x, 1.65f, bank + 1.3f, radius * 1.12f, radius * .72f, radius + .4f, UtilityAmber);
        }

        private static void UtilityShoreRail(MeshBuilder b, float bank, float width, bool full)
        {
            Vector3 a = new Vector3(-width, .12f, bank + .45f);
            Vector3 c = new Vector3(width, .12f, bank + .45f);
            UtilityTube(b, a + Vector3.up * 1.12f, c + Vector3.up * 1.12f, .053f, UtilityAmber, 5);
            int bays = Mathf.CeilToInt(2 * width / (full ? 2.5f : 5f));
            for (int i = 0; i <= bays; i++)
                UtilityBox(b, Mathf.Lerp(-width, width, i / (float)bays), .67f, bank + .45f, .09f, 1.11f, .09f, UtilitySteel);
        }

        private static void UtilityMound(MeshBuilder b, float x, float z, float width, float depth, float height, Color32 color)
        {
            const int sides = 12;
            for (int layer = 0; layer < 3; layer++)
            {
                var tint = Color32.Lerp(color, UtilityYard, layer * .12f);
                Vector3 p = new Vector3(x, .19f, z);
                for (int i = 0; i < sides; i++)
                {
                    Vector3 a = UtilityMoundPoint(i, layer, width, depth, height);
                    Vector3 c = UtilityMoundPoint(i + 1, layer, width, depth, height);
                    Vector3 d = UtilityMoundPoint(i + 1, layer + 1, width, depth, height);
                    Vector3 e = UtilityMoundPoint(i, layer + 1, width, depth, height);
                    if (layer == 2)
                        b.AddTriangle(p + a, p + c, p + d, Vector3.up, tint);
                    else b.AddQuad(p + a, p + c, p + d, p + e, Vector3.up, tint);
                }
            }
        }

        private static Vector3 UtilityMoundPoint(int index, int level, float width, float depth, float height)
        {
            float t = (index % 12) * (Mathf.PI / 6);
            float r = (1 - level / 3f) * (.90f + .1f * Mathf.Sin(t * 3 + level));
            return new Vector3(width * r * Mathf.Cos(t), height * level / 3f, depth * r * Mathf.Sin(t));
        }

        private static void UtilityConveyor(MeshBuilder b, Vector3 low, Vector3 high)
        {
            Vector3 side = Vector3.Cross(Vector3.up, high - low).normalized * .86f;
            UtilityTube(b, low + side, high + side, .17f, UtilitySteel, 4);
            UtilityTube(b, low - side, high - side, .17f, UtilitySteel, 4);
            b.AddQuad(low - side, low + side, high + side, high - side, Vector3.up, UtilityPanel);
            for (int i = 1; i <= 2; i++)
            {
                Vector3 p = Vector3.Lerp(low, high, i / 3f);
                UtilityTube(b, new Vector3(p.x, .12f, p.z) + side, p + side, .21f, UtilitySteel, 4);
                UtilityTube(b, new Vector3(p.x, .12f, p.z) - side, p - side, .21f, UtilitySteel, 4);
            }
        }

        private static void UtilityParking(MeshBuilder b, float center, float z, int count)
        {
            UtilityBox(b, center, .13f, z, count * 3.4f, .018f, 6.2f, UtilitySteel);
            for (int i = 0; i <= count; i++)
                UtilityBox(b, center + (i - count * .5f) * 3.4f, .147f, z, .12f, .016f, 6, UtilityWhite);
        }
    }
}
