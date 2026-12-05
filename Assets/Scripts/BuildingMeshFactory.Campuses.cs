using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 CampusPaving = new Color32(142, 147, 145, 255);
        private static readonly Color32 CampusPaint = new Color32(237, 231, 203, 255);
        private static readonly Color32 CampusGateRed = new Color32(187, 64, 48, 255);
        private static readonly Color32 CampusDoor = new Color32(65, 79, 87, 255);

        internal static void CampusYard(MeshBuilder mesh, in BuildingEntity building, CampusDefinition campus, bool full)
        {
            float w = campus.WidthM, d = campus.DepthM, front = d * .5f;
            mesh.SetFrame(new Vector3(0,0,(building.Depth-campus.DepthM)*.5f), 0);
            mesh.AddFlatQuad(-w / 2, -front, w / 2, front, .12f, CampusPaving);
            if (!full) return;
            Gate(mesh, (int)campus.Entrance * w * .325f, front);
            if (campus.Exit.HasValue)
            {
                Gate(mesh, (int)campus.Exit.Value * w * .325f, front);
                mesh.AddFlatQuad(-2, front - 1.8f, 2, front - 1.5f, .16f, CampusPaint);
                mesh.AddTriangle(new Vector3(2,.16f,front-2.4f), new Vector3(2,.16f,front-.9f),
                    new Vector3(3,.16f,front-1.65f), Vector3.up, CampusPaint);
            }
            int spots = campus.ParkingSpots + (building.RoofUpgraded && building.Model == BuildingModel.PolicePost ? 1 : 0);
            float spacing = Mathf.Min(2.5f, (w - 2) / spots);
            for (int i = 0; i <= spots; i++)
            {
                float x = (i - spots * .5f) * spacing;
                mesh.AddFlatQuad(x, front - 4, x + .09f, front - 2, .15f, CampusPaint);
            }
            if (!building.RoofUpgraded || campus.RoofUpgrade != CampusRoof.ExtraVehicle) return;
            if (building.Model == BuildingModel.Clinic)
            {
                mesh.AddBox(new Vector3(-2,2.8f,front-3), new Vector3(3,.18f,3), CampusDoor, CampusPaint);
                mesh.AddBox(new Vector3(-3.3f,1.4f,front-2), new Vector3(.15f,2.8f,.15f), CampusDoor, CampusDoor);
            }
            if (building.Model == BuildingModel.FireStationSmall)
                mesh.AddBox(new Vector3(2,1.4f,front-4), new Vector3(2.8f,2.8f,.3f), CampusDoor, CampusDoor);
        }

        internal static void CampusRoofDeck(MeshBuilder mesh, in BuildingEntity b, bool full)
        {
            mesh.SetFrame(new Vector3(0,b.Height + .26f,-b.Depth * .14f),0);
            mesh.AddBox(Vector3.zero,new Vector3(10,.22f,10),CampusDoor,CampusPaving);
            if (!b.RoofUpgraded) return;
            const float top = .14f;
            mesh.AddFlatQuad(-5,-5,5,5,top,CampusDoor);
            mesh.AddFlatQuad(-1.6f,-2,-1.1f,2,top+.02f,CampusPaint);
            mesh.AddFlatQuad(1.1f,-2,1.6f,2,top+.02f,CampusPaint);
            mesh.AddFlatQuad(-1.1f,-.25f,1.1f,.25f,top+.02f,CampusPaint);
            if (!full) return;
            var lamp = new Color32(246,196,75,3);
            for (int side = -1; side <= 1; side += 2)
            {
                float edge = side * 4.65f;
                mesh.AddFlatQuad(edge-.06f,-4.7f,edge+.06f,4.7f,top+.02f,CampusPaint);
                mesh.AddFlatQuad(-4.7f,edge-.06f,4.7f,edge+.06f,top+.02f,CampusPaint);
                mesh.AddBox(new Vector3(edge,.26f,4.65f),new Vector3(.22f,.22f,.22f),lamp,lamp);
                mesh.AddBox(new Vector3(edge,.26f,-4.65f),new Vector3(.22f,.22f,.22f),lamp,lamp);
            }
            mesh.AddBox(new Vector3(4,1.2f,3),new Vector3(.09f,2.4f,.09f),CampusDoor,CampusDoor);
            mesh.AddBox(new Vector3(4.5f,2.3f,3),new Vector3(1,.32f,.32f),CampusGateRed,CampusPaint);
        }

        private static void Gate(MeshBuilder mesh, float x, float z)
        {
            mesh.AddBox(new Vector3(x-1.5f,.65f,z-.3f), new Vector3(.4f,1.3f,.4f), CampusDoor, CampusPaint);
            mesh.AddBox(new Vector3(x,1.1f,z-.3f), new Vector3(3,.17f,.18f), CampusGateRed, CampusPaint);
        }

        private static readonly Color32 SolarPanelBlue = new Color32(22, 48, 92, 255);
        private static readonly Color32 SolarFrameSilver = new Color32(198, 206, 214, 255);
        private static readonly Color32 UpgradeCanopyRoof = new Color32(62, 86, 112, 255);
        private static readonly Color32 UpgradeLedWarm = new Color32(250, 212, 92, 3);
        private static readonly Color32 UpgradeLedCyan = new Color32(96, 224, 245, 3);
        private static readonly Color32 UpgradeGreenRoof = new Color32(68, 148, 72, 255);
        private static readonly Color32 AnnexAsphalt = new Color32(78, 84, 90, 255);
        private static readonly Color32 AnnexGlass = new Color32(72, 134, 168, 255);
        private static readonly Color32 AnnexSteelRoof = new Color32(76, 108, 134, 255);
        private static readonly Color32 AnnexCream = new Color32(232, 226, 214, 255);
        private static readonly Color32 AnnexTealWater = new Color32(48, 152, 176, 255);
        private static readonly Color32 AnnexOrange = new Color32(216, 118, 46, 255);
        private static readonly Color32 AnnexWood = new Color32(158, 112, 70, 255);

        internal static void AddInPlaceUpgrades(MeshBuilder mesh, in BuildingEntity b, bool full)
        {
            var flags = b.UpgradeFlags;
            if (flags == BuildingUpgradeFlags.None) return;
            float w = b.Width, d = b.Depth, h = b.Height;
            mesh.SetFrame(Vector3.zero, 0);

            if ((flags & BuildingUpgradeFlags.SolarRoof) != 0)
            {
                float panelW = Mathf.Clamp(w * 0.54f, 2.2f, 16f);
                float panelD = Mathf.Clamp(d * 0.42f, 2.0f, 12f);
                float roofY = h + 0.18f;
                int rows = panelD >= 5f ? 2 : 1;
                float rowD = panelD / rows - 0.35f;
                for (int r = 0; r < rows; r++)
                {
                    float rz = -d * 0.08f + (r - (rows - 1) * 0.5f) * (rowD + 0.45f);
                    mesh.AddBox(new Vector3(0f, roofY, rz), new Vector3(panelW + 0.2f, 0.12f, rowD + 0.2f),
                        SolarFrameSilver, SolarFrameSilver, wallSurface: BuildingSurface.Panel);
                    mesh.AddBox(new Vector3(0f, roofY + 0.09f, rz), new Vector3(panelW, 0.08f, rowD),
                        SolarPanelBlue, SolarPanelBlue, wallSurface: BuildingSurface.Glazing, topSurface: BuildingSurface.Glazing);
                }
            }

            if ((flags & BuildingUpgradeFlags.ParkingOrDockBoost) != 0)
            {
                float canopyW = Mathf.Clamp(w * 0.44f, 2.6f, 14f);
                float canopyD = Mathf.Clamp(d * 0.20f, 2.2f, 5.2f);
                float cz = d * 0.5f - canopyD * 0.5f - 0.45f;
                float cx = w >= 12f ? w * 0.20f : 0f;
                mesh.AddBox(new Vector3(cx, 2.65f, cz), new Vector3(canopyW, 0.16f, canopyD),
                    UpgradeCanopyRoof, UpgradeCanopyRoof, wallSurface: BuildingSurface.Roof, topSurface: BuildingSurface.Roof);
                if (full)
                {
                    float px = canopyW * 0.44f;
                    float pz = canopyD * 0.40f;
                    for (int sx = -1; sx <= 1; sx += 2)
                        for (int sz = -1; sz <= 1; sz += 2)
                            mesh.AddBox(new Vector3(cx + sx * px, 1.32f, cz + sz * pz),
                                new Vector3(0.16f, 2.64f, 0.16f), CampusDoor, CampusDoor);
                    // Expanded signboard beside entrance
                    mesh.AddBox(new Vector3(cx - canopyW * 0.5f - 0.5f, 1.8f, d * 0.5f - 0.5f),
                        new Vector3(0.18f, 3.6f, 0.18f), CampusDoor, CampusDoor);
                    mesh.AddBox(new Vector3(cx - canopyW * 0.5f - 0.5f, 3.3f, d * 0.5f - 0.5f),
                        new Vector3(1.4f, 0.72f, 0.22f), AnnexSteelRoof, UpgradeLedWarm);
                }
            }

            if ((flags & BuildingUpgradeFlags.EfficiencyOrGlow) != 0)
            {
                float trimW = Mathf.Max(2.2f, w * 0.86f);
                float trimZ = d * 0.5f - 0.35f;
                // Night LED accent cornice strip (alpha=3 emissive)
                mesh.AddBox(new Vector3(0f, Mathf.Max(3.0f, h - 0.25f), trimZ),
                    new Vector3(trimW, 0.26f, 0.20f), UpgradeLedWarm, UpgradeLedWarm);
                if (full)
                {
                    // Rooftop green planter strip + secondary cyan glow accent
                    mesh.AddBox(new Vector3(0f, h + 0.16f, trimZ - 0.6f),
                        new Vector3(trimW * 0.82f, 0.32f, 0.75f), CampusPaving, UpgradeGreenRoof);
                    mesh.AddBox(new Vector3(0f, 2.95f, trimZ + 0.05f),
                        new Vector3(trimW * 0.65f, 0.20f, 0.18f), UpgradeLedCyan, UpgradeLedCyan);
                }
            }
            mesh.SetFrame(Vector3.zero, 0);
        }

        internal static void CampusAnnex(MeshBuilder mesh, in BuildingEntity b, bool full)
        {
            float w = b.Width, d = b.Depth;
            mesh.SetFrame(Vector3.zero, 0);
            if (b.ExtensionKind == BuildingExtensionKind.MarinaPierWing)
            {
                BuildMarinaPierWing(mesh, w, d, full);
                return;
            }
            mesh.AddFlatQuad(-w / 2, -d / 2, w / 2, d / 2, .12f,
                b.ExtensionKind is BuildingExtensionKind.LogisticsYard or BuildingExtensionKind.FerryStagingLot or BuildingExtensionKind.ParkingTowerAnnex
                    ? AnnexAsphalt : CampusPaving);

            switch (b.ExtensionKind)
            {
                case BuildingExtensionKind.ContainerYard:
                    for (int i = -1; i <= 1; i++)
                        mesh.AddBox(new Vector3(i * w * .26f, 1.2f, -1), new Vector3(w * .22f, 2.4f, d * .62f),
                            i == 0 ? CampusGateRed : CampusDoor, CampusPaving);
                    break;
                case BuildingExtensionKind.Silo:
                case BuildingExtensionKind.PumpModule:
                    mesh.AddCylinder(new Vector3(0, .12f, 0), w * .34f, w * .34f,
                        b.ExtensionKind == BuildingExtensionKind.Silo ? 7 : 3, full ? 12 : 6, CampusPaving, true, CampusDoor);
                    break;
                case BuildingExtensionKind.FactoryAnnex:
                    BuildFactoryAnnex(mesh, w, d, full);
                    break;
                case BuildingExtensionKind.LogisticsYard:
                    BuildLogisticsYard(mesh, w, d, full);
                    break;
                case BuildingExtensionKind.EcoTreatmentWing:
                    BuildEcoTreatmentWing(mesh, w, d, full);
                    break;
                case BuildingExtensionKind.ParkingTowerAnnex:
                    BuildParkingTowerAnnex(mesh, w, d, full);
                    break;
                case BuildingExtensionKind.RetailAnnex:
                    BuildRetailAnnex(mesh, w, d, full);
                    break;
                case BuildingExtensionKind.ResidentialTowerAnnex:
                    BuildResidentialTowerAnnex(mesh, w, d, full);
                    break;
                case BuildingExtensionKind.CommunityAmenityWing:
                    BuildCommunityAmenityWing(mesh, w, d, full);
                    break;
                case BuildingExtensionKind.FerryStagingLot:
                    BuildFerryStagingLot(mesh, w, d, full);
                    break;
                default:
                    bool hall = b.ExtensionKind == BuildingExtensionKind.ProcessingHall;
                    float height = hall ? 5 : 3.6f;
                    mesh.AddBox(new Vector3(0, height / 2, -d * .12f), new Vector3(w * .92f, height, d * .68f), CampusPaving, CampusDoor);
                    if (full)
                    {
                        int bays = b.ExtensionKind == BuildingExtensionKind.BusShed ? 3 : 2;
                        for (int i = 0; i < bays; i++)
                            mesh.AddBox(new Vector3(((i + .5f) / bays - .5f) * w, 1.45f, d * .23f),
                                new Vector3(w * .7f / bays, 2.9f, .1f), CampusDoor, CampusDoor);
                    }
                    break;
            }
            if (b.SlotName == "S")
                mesh.AddBox(new Vector3(0, .7f, d * .5f - .12f), new Vector3(w * .65f, 1.4f, .24f), CampusPaving, CampusDoor);
            else
            {
                float join = b.SlotName != null && b.SlotName.StartsWith("T", System.StringComparison.Ordinal) ? 1 : -1;
                mesh.AddBox(new Vector3(join * (w * .5f - .12f), .7f, -d * .15f),
                    new Vector3(.24f, 1.4f, d * .56f), CampusPaving, CampusDoor);
                if (full) Gate(mesh, 0, d * .5f);
            }
        }

        private static void BuildFactoryAnnex(MeshBuilder mesh, float w, float d, bool full)
        {
            float bw = w * 0.84f, bd = d * 0.66f, bh = 7.2f;
            mesh.AddBox(new Vector3(0f, bh * 0.5f, -d * 0.08f), new Vector3(bw, bh, bd), AnnexCream, AnnexSteelRoof);
            // Pitched corrugated steel roof ridge
            mesh.AddBox(new Vector3(0f, bh + 0.9f, -d * 0.08f), new Vector3(bw + 0.8f, 1.8f, bd * 0.72f),
                AnnexSteelRoof, AnnexSteelRoof, wallSurface: BuildingSurface.Roof, topSurface: BuildingSurface.Roof);
            if (!full) return;
            for (int i = -1; i <= 1; i++)
                mesh.AddBox(new Vector3(i * bw * 0.28f, 2.2f, -d * 0.08f + bd * 0.5f + 0.08f),
                    new Vector3(3.6f, 4.2f, 0.16f), CampusDoor, CampusDoor);
            for (int i = -1; i <= 1; i += 2)
                mesh.AddBox(new Vector3(i * bw * 0.24f, bh + 2.1f, -d * 0.08f),
                    new Vector3(2.4f, 0.7f, 1.8f), SolarFrameSilver, CampusDoor);
        }

        private static void BuildLogisticsYard(MeshBuilder mesh, float w, float d, bool full)
        {
            // Rear covered transshipment canopy
            mesh.AddBox(new Vector3(0f, 5.2f, -d * 0.28f), new Vector3(w * 0.84f, 0.35f, d * 0.34f),
                AnnexSteelRoof, AnnexSteelRoof, wallSurface: BuildingSurface.Roof, topSurface: BuildingSurface.Roof);
            for (int i = -1; i <= 1; i++)
                mesh.AddBox(new Vector3(i * w * 0.36f, 2.6f, -d * 0.28f), new Vector3(0.45f, 5.2f, 0.45f), CampusDoor, CampusDoor);
            // Stacked multi-color containers
            Color32[] colors = { CampusGateRed, AnnexSteelRoof, AnnexOrange };
            for (int i = -1; i <= 1; i++)
            {
                float cx = i * w * 0.26f;
                mesh.AddBox(new Vector3(cx, 1.35f, d * 0.12f), new Vector3(w * 0.22f, 2.6f, d * 0.34f),
                    colors[(i + 1) % 3], colors[(i + 1) % 3]);
                if (full && i != 0)
                    mesh.AddBox(new Vector3(cx, 3.95f, d * 0.12f), new Vector3(w * 0.22f, 2.6f, d * 0.34f),
                        colors[(i + 2) % 3], colors[(i + 2) % 3]);
            }
        }

        private static void BuildEcoTreatmentWing(MeshBuilder mesh, float w, float d, bool full)
        {
            // Twin bio-filtration tanks
            float r = Mathf.Min(w, d) * 0.20f;
            mesh.AddCylinder(new Vector3(-w * 0.22f, 0.12f, -d * 0.05f), r, r, 3.2f, full ? 12 : 6, AnnexCream, true, AnnexTealWater);
            mesh.AddCylinder(new Vector3(w * 0.04f, 0.12f, -d * 0.05f), r * 0.85f, r * 0.85f, 2.8f, full ? 12 : 6, AnnexCream, true, AnnexTealWater);
            // Solar control station on the right
            mesh.AddBox(new Vector3(w * 0.30f, 2.2f, -d * 0.06f), new Vector3(w * 0.28f, 4.4f, d * 0.54f), AnnexCream, SolarFrameSilver);
            mesh.AddBox(new Vector3(w * 0.30f, 4.55f, -d * 0.06f), new Vector3(w * 0.24f, 0.16f, d * 0.44f), SolarPanelBlue, SolarPanelBlue);
            if (full)
            {
                // Green eco-buffer strip along front
                mesh.AddFlatQuad(-w * 0.45f, d * 0.28f, w * 0.45f, d * 0.46f, 0.16f, UpgradeGreenRoof);
            }
        }

        private static void BuildParkingTowerAnnex(MeshBuilder mesh, float w, float d, bool full)
        {
            float bw = w * 0.84f, bd = d * 0.72f;
            const int decks = 4;
            const float floorH = 3.0f;
            for (int f = 0; f < decks; f++)
            {
                float y = (f + 1) * floorH;
                mesh.AddBox(new Vector3(0f, y, -d * 0.04f), new Vector3(bw, 0.45f, bd), AnnexCream, AnnexAsphalt);
                if (full)
                    mesh.AddBox(new Vector3(0f, y + 0.55f, -d * 0.04f + bd * 0.5f - 0.12f),
                        new Vector3(bw, 0.75f, 0.22f), CampusPaving, CampusPaint);
            }
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    mesh.AddBox(new Vector3(sx * (bw * 0.46f), decks * floorH * 0.5f, -d * 0.04f + sz * (bd * 0.44f)),
                        new Vector3(0.65f, decks * floorH, 0.65f), CampusDoor, CampusDoor);
            // Side ramp block & blue P beacon
            mesh.AddBox(new Vector3(-bw * 0.32f, decks * floorH * 0.5f, -d * 0.04f),
                new Vector3(bw * 0.24f, decks * floorH - 0.4f, bd * 0.82f), CampusDoor, AnnexAsphalt);
            mesh.AddBox(new Vector3(bw * 0.34f, decks * floorH + 1.4f, -d * 0.04f + bd * 0.40f),
                new Vector3(2.4f, 2.2f, 0.35f), AnnexSteelRoof, UpgradeLedCyan);
        }

        private static void BuildRetailAnnex(MeshBuilder mesh, float w, float d, bool full)
        {
            float bw = w * 0.84f, bd = d * 0.70f, bh = 11.5f;
            mesh.AddBox(new Vector3(0f, bh * 0.5f, -d * 0.06f), new Vector3(bw, bh, bd), AnnexGlass, CampusDoor,
                wallSurface: BuildingSurface.Glazing, topSurface: BuildingSurface.Roof);
            mesh.AddBox(new Vector3(0f, bh + 0.45f, -d * 0.06f), new Vector3(bw + 0.6f, 0.9f, bd + 0.6f), AnnexCream, CampusDoor);
            // Glowing LED fascia band
            mesh.AddBox(new Vector3(0f, bh - 0.3f, -d * 0.06f + bd * 0.5f + 0.18f),
                new Vector3(bw * 0.92f, 0.65f, 0.26f), UpgradeLedWarm, UpgradeLedWarm);
            if (full)
            {
                mesh.AddBox(new Vector3(0f, 3.6f, -d * 0.06f + bd * 0.5f + 1.2f),
                    new Vector3(bw * 0.56f, 0.28f, 2.4f), AnnexCream, UpgradeLedCyan);
            }
        }

        private static void BuildResidentialTowerAnnex(MeshBuilder mesh, float w, float d, bool full)
        {
            float pw = w * 0.86f, pd = d * 0.76f;
            // Podium
            mesh.AddBox(new Vector3(0f, 2.2f, -d * 0.04f), new Vector3(pw, 4.4f, pd), AnnexCream, CampusPaving);
            // 7-storey residential tower shaft
            float tw = w * 0.68f, td = d * 0.56f, th = 22.4f;
            mesh.AddBox(new Vector3(0f, 4.4f + th * 0.5f, -d * 0.06f), new Vector3(tw, th, td), AnnexCream, CampusDoor);
            if (full)
            {
                for (int f = 1; f <= 6; f++)
                {
                    float y = 4.4f + f * 3.2f;
                    mesh.AddBox(new Vector3(0f, y, -d * 0.06f + td * 0.5f + 0.45f),
                        new Vector3(tw * 0.86f, 0.35f, 0.9f), CampusPaving, AnnexGlass);
                }
            }
            mesh.AddBox(new Vector3(0f, 4.4f + th + 0.6f, -d * 0.06f), new Vector3(tw + 0.5f, 1.2f, td + 0.5f),
                CampusDoor, AnnexSteelRoof);
        }

        private static void BuildCommunityAmenityWing(MeshBuilder mesh, float w, float d, bool full)
        {
            // Preschool wing (left) + Clinic wing (right) + green courtyard
            mesh.AddFlatQuad(-w * 0.44f, d * 0.14f, w * 0.44f, d * 0.44f, 0.16f, UpgradeGreenRoof);
            // Preschool block (warm ivory + orange roof)
            mesh.AddBox(new Vector3(-w * 0.22f, 3.2f, -d * 0.14f), new Vector3(w * 0.40f, 6.4f, d * 0.48f), AnnexCream, AnnexOrange);
            // Clinic block (white + teal roof + red cross)
            mesh.AddBox(new Vector3(w * 0.22f, 3.6f, -d * 0.14f), new Vector3(w * 0.38f, 7.2f, d * 0.48f), CampusPaint, AnnexTealWater);
            if (full)
            {
                float cz = -d * 0.14f + d * 0.24f + 0.12f;
                mesh.AddBox(new Vector3(w * 0.22f, 5.4f, cz), new Vector3(1.8f, 0.45f, 0.18f), CampusGateRed, CampusGateRed);
                mesh.AddBox(new Vector3(w * 0.22f, 5.4f, cz), new Vector3(0.45f, 1.8f, 0.18f), CampusGateRed, CampusGateRed);
            }
        }

        private static void BuildFerryStagingLot(MeshBuilder mesh, float w, float d, bool full)
        {
            // Vehicle queuing lanes
            if (full)
            {
                for (int i = -2; i <= 2; i++)
                    mesh.AddFlatQuad(i * w * 0.16f - 0.10f, -d * 0.38f, i * w * 0.16f + 0.10f, d * 0.36f, 0.16f, CampusPaint);
            }
            // Ticket / staging canopy
            mesh.AddBox(new Vector3(0f, 3.6f, d * 0.24f), new Vector3(w * 0.72f, 0.32f, 4.2f), AnnexSteelRoof, AnnexSteelRoof);
            mesh.AddBox(new Vector3(-w * 0.28f, 1.8f, d * 0.24f), new Vector3(2.2f, 3.4f, 2.2f), AnnexCream, AnnexSteelRoof);
            mesh.AddBox(new Vector3(w * 0.28f, 1.8f, d * 0.24f), new Vector3(0.35f, 3.6f, 0.35f), CampusDoor, CampusDoor);
        }

        private static void BuildMarinaPierWing(MeshBuilder mesh, float w, float d, bool full)
        {
            // Main timber pier promenade along landward side + 3 floating finger piers extending seaward (-Z)
            mesh.AddBox(new Vector3(0f, 0.35f, d * 0.32f), new Vector3(w * 0.96f, 0.55f, 3.4f), AnnexWood, AnnexWood);
            for (int i = -1; i <= 1; i++)
            {
                float px = i * w * 0.30f;
                mesh.AddBox(new Vector3(px, 0.28f, -d * 0.06f), new Vector3(2.0f, 0.42f, d * 0.72f), AnnexWood, CampusPaint);
                if (full && i < 1)
                {
                    // Moored white yacht in slip
                    float yx = px + w * 0.15f;
                    mesh.AddBox(new Vector3(yx, 0.65f, -d * 0.08f), new Vector3(2.4f, 1.1f, 8.2f), CampusPaint, CampusPaint);
                    mesh.AddBox(new Vector3(yx, 1.55f, -d * 0.12f), new Vector3(1.8f, 0.9f, 4.0f), AnnexGlass, CampusPaint);
                }
            }
        }
    }
}
