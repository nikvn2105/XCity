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

        internal static void CampusRoofDeck(MeshBuilder mesh, in BuildingEntity building, bool full)
        {
            // Preserve the helicopter system's landing center and surface height.
            mesh.SetFrame(new Vector3(0f, building.Height + .4f, -building.Depth * .14f), 0);
            var deck = new Color32(75, 83, 87, 255);
            var beam = new Color32(51, 56, 61, 255);
            var net = new Color32(102, 111, 110, 255);
            var lamp = new Color32(164, 185, 124, 3);

            mesh.AddBox(new Vector3(0, -.09f, 0), new Vector3(10f, .18f, 10f), beam, deck,
                bottom: true, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
            if (!building.RoofUpgraded)
            {
                mesh.SetFrame(Vector3.zero, 0);
                return;
            }
            // The low stringers span the existing roof and meet the edge frame.
            for (int i = -1; i <= 1; i++)
                mesh.AddBox(new Vector3(i * 3.1f, -.215f, 0f), new Vector3(.28f, .15f, 9.65f), beam, BrushedAluminium,
                    bottom: true, wallSurface: BuildingSurface.Panel);
            const float paintY = .007f;
            mesh.AddFlatQuad(-1.58f, -1.92f, -1.12f, 1.92f, paintY, CampusPaint);
            mesh.AddFlatQuad(1.12f, -1.92f, 1.58f, 1.92f, paintY, CampusPaint);
            mesh.AddFlatQuad(-1.12f, -.23f, 1.12f, .23f, paintY, CampusPaint);
            int segments = full ? 24 : 12;
            for (int i = 0; i < segments; i++)
            {
                float a = i * 2f * Mathf.PI / segments, b = (i + 1) * 2f * Mathf.PI / segments;
                var da = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var db = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b));
                var up = new Vector3(0f, paintY, 0f);
                mesh.AddQuad(up + da * 3.96f, up + da * 3.77f, up + db * 3.77f, up + db * 3.96f,
                    Vector3.up, CampusPaint);
            }

            if (full)
            {
                for (int facing = 0; facing < 4; facing++)
                {
                    mesh.SetFrame(new Vector3(0f, building.Height + .4f, -building.Depth * .14f), facing);
                    mesh.AddBox(new Vector3(0f, -.06f, 5.30f), new Vector3(9.9f, .07f, .09f), BrushedAluminium, beam,
                        bottom: true, wallSurface: BuildingSurface.Panel);
                    // Outward horizontal safety net stays below the landing surface.
                    for (int i = -4; i <= 4; i++)
                        mesh.AddFlatQuad(i * 1.16f - .012f, 4.97f, i * 1.16f + .012f, 5.26f, -.038f, net);
                    mesh.AddFlatQuad(-4.92f, 5.08f, 4.92f, 5.11f, -.038f, net);
                    mesh.AddFlatQuad(-4.92f, 5.18f, 4.92f, 5.21f, -.038f, net);
                    mesh.AddBox(new Vector3(4.65f, .042f, 4.65f), new Vector3(.24f, .084f, .24f), beam, lamp,
                        wallSurface: BuildingSurface.Panel);
                }
            }
            mesh.SetFrame(Vector3.zero, 0);
        }

        private static void Gate(MeshBuilder mesh, float x, float z)
        {
            mesh.AddBox(new Vector3(x-1.5f,.65f,z-.3f), new Vector3(.4f,1.3f,.4f), CampusDoor, CampusPaint);
            mesh.AddBox(new Vector3(x,1.1f,z-.3f), new Vector3(3,.17f,.18f), CampusGateRed, CampusPaint);
        }

        private static readonly Color32 SolarPanelBlue = new Color32(22, 48, 92, 255);
        private static readonly Color32 SolarFrameSilver = new Color32(198, 206, 214, 255);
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
                    or BuildingExtensionKind.FreightPlatformWing
                    ? AnnexAsphalt : CampusPaving);

            switch (b.ExtensionKind)
            {
                case BuildingExtensionKind.ContainerYard:
                    BuildContainerYard(mesh, w, d, full);
                    break;
                case BuildingExtensionKind.PassengerPlatformWing:
                    BuildPassengerPlatformWing(mesh, w, d, full);
                    break;
                case BuildingExtensionKind.FreightPlatformWing:
                    BuildFreightPlatformWing(mesh, w, d, full);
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
                    BuildGarageAnnex(mesh, w, d, b.ExtensionKind, full);
                    break;
            }
            if (b.ExtensionKind is BuildingExtensionKind.ContainerYard or BuildingExtensionKind.LogisticsYard or
                BuildingExtensionKind.FerryStagingLot or BuildingExtensionKind.PassengerPlatformWing or
                BuildingExtensionKind.FreightPlatformWing)
            {
                if (full && b.SlotName != "S") Gate(mesh, 0, d * .5f);
                return;
            }

            // A covered connection reaches the shared lot line. Supports stay inside the annex.
            bool rear = b.SlotName == "S";
            float side = b.SlotName != null && b.SlotName.StartsWith("T", System.StringComparison.Ordinal) ? 1 : -1;
            float span = Mathf.Min(2.7f, (rear ? w : d) * .45f);
            float reach = (rear ? d : w) * .17f;
            var center = rear ? new Vector3(0, 3.0f, d * .5f - reach * .5f)
                : new Vector3(side * (w * .5f - reach * .5f), 3.0f, -d * .15f);
            mesh.AddBox(center, rear ? new Vector3(span, .18f, reach) : new Vector3(reach, .18f, span),
                CampusDoor, AnnexSteelRoof, bottom: true, topSurface: BuildingSurface.Roof);
            for (int edge = -1; edge <= 1; edge += 2)
            {
                var post = rear ? new Vector3(edge * span * .42f, 1.51f, d * .5f - .12f)
                    : new Vector3(side * (w * .5f - .12f), 1.51f, center.z + edge * span * .42f);
                mesh.AddBox(post, new Vector3(.14f, 2.82f, .14f), CampusDoor, CampusDoor);
            }
            if (full && !rear) Gate(mesh, 0, d * .5f);
        }

        private static void BuildGarageAnnex(MeshBuilder mesh, float width, float depth, BuildingExtensionKind kind, bool full)
        {
            bool hall = kind == BuildingExtensionKind.ProcessingHall;
            bool largeTractorDepot = kind == BuildingExtensionKind.TractorGarage && width >= 16f;
            float height = largeTractorDepot ? 5.6f : hall ? 5.4f : 4.3f;
            float back = -depth * .45f, front = depth * .2f;
            float halfWidth = width * .46f;
            const float recess = .34f;
            float wallDepth = front - back - recess;
            mesh.AddBox(new Vector3(0, height * .5f, back + wallDepth * .5f),
                new Vector3(halfWidth * 2, height, wallDepth), CampusPaving, CampusDoor, wallSurface: BuildingSurface.Panel);
            mesh.AddBox(new Vector3(0, height + .09f, (front + back) * .5f),
                new Vector3(halfWidth * 2 + .2f, .18f, front - back + .26f),
                CampusDoor, AnnexSteelRoof, topSurface: BuildingSurface.Roof);
            int bays = largeTractorDepot ? Mathf.Clamp(Mathf.RoundToInt(width / 5.5f), 3, 5) :
                kind == BuildingExtensionKind.BusShed && width >= 11 ? 3 : 2;
            float bayWidth = halfWidth * 2 / bays;
            float doorHeight = height - .75f;
            mesh.AddBox(new Vector3(0, (doorHeight + height) * .5f, front - recess * .5f),
                new Vector3(halfWidth * 2, height - doorHeight, recess), CampusPaving, CampusDoor);
            for (int j = 0; j <= bays; j++)
            {
                float x = -halfWidth + j * bayWidth;
                mesh.AddBox(new Vector3(x, doorHeight * .5f, front - recess * .5f),
                    new Vector3(.18f, doorHeight, recess), CampusPaving, CampusDoor);
                if (j == bays) break;
                x += bayWidth * .5f;
                mesh.AddBox(new Vector3(x, doorHeight * .5f, front - recess + .024f),
                    new Vector3(bayWidth - .23f, doorHeight - .2f, .035f), CampusDoor, CampusDoor,
                    wallSurface: BuildingSurface.Panel);
                if (!full) continue;
                for (int band = 1; band <= 4; band++)
                    mesh.AddBox(new Vector3(x, doorHeight * band / 5, front - recess + .05f),
                        new Vector3(bayWidth - .28f, .025f, .018f), BrushedAluminium, CampusDoor);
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

            for (int i = -1; i <= 1; i++)
            {
                float cx = i * w * 0.26f;
                mesh.AddBox(new Vector3(cx, 1.35f, d * 0.12f), new Vector3(w * 0.22f, 2.6f, d * 0.34f),
                    ContainerFinish(i + 1), ContainerFinish(i + 1));
                if (full && i != 0)
                    mesh.AddBox(new Vector3(cx, 3.95f, d * 0.12f), new Vector3(w * 0.22f, 2.6f, d * 0.34f),
                        ContainerFinish(i + 2), ContainerFinish(i + 2));
            }
        }

        private static Color32 ContainerFinish(int index) => (index % 3) switch
        {
            0 => CampusGateRed,
            1 => AnnexSteelRoof,
            _ => AnnexOrange
        };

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
            BuildParkingGarage(mesh, w, d, 12f, full, annex: true);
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

        private static void BuildContainerYard(MeshBuilder mesh, float w, float d, bool full)
        {
            if (w < 20f)
            {
                for (int i = -1; i <= 1; i++)
                {
                    var color = ContainerFinish(i + 1);
                    mesh.AddBox(new Vector3(i * w * .26f, 1.35f, -d * .08f), new Vector3(w * .22f, 2.5f, d * .60f),
                        color, color);
                    if (full && i != 0)
                        mesh.AddBox(new Vector3(i * w * .26f, 3.85f, -d * .08f), new Vector3(w * .22f, 2.5f, d * .56f),
                            ContainerFinish(i + 2), ContainerFinish(i + 2));
                }
                return;
            }

            // Large port-scale container yard (e.g. 32x24 m): multi-row, multi-tier ISO container stacks + service lanes.
            int cols = Mathf.Clamp(Mathf.FloorToInt((w - 4f) / 3.6f), 4, 8);
            int rows = d >= 20f ? 2 : 1;
            float colSpan = (w - 4.4f) / cols;
            float containerW = Mathf.Min(2.6f, colSpan * .74f);
            float containerL = rows == 2 ? Mathf.Min(9.2f, d * .36f) : Mathf.Min(12.0f, d * .62f);
            const float boxH = 2.6f;

            for (int r = 0; r < rows; r++)
            {
                float cz = rows == 2 ? (r == 0 ? -d * .23f : d * .19f) : -d * .06f;
                for (int c = 0; c < cols; c++)
                {
                    float cx = -(cols - 1) * .5f * colSpan + c * colSpan;
                    int tiers = full ? (1 + ((c + r * 2) % 3)) : 2;
                    for (int t = 0; t < tiers; t++)
                    {
                        var finish = ContainerFinish(c + r * 3 + t);
                        mesh.AddBox(new Vector3(cx, .12f + boxH * (.5f + t), cz),
                            new Vector3(containerW, boxH, containerL), finish, finish, wallSurface: BuildingSurface.Panel);
                    }
                }
            }
            if (full)
            {
                // Yard lane striping along the central truck aisle and front gate apron.
                mesh.AddFlatQuad(-w * .46f, -0.18f, w * .46f, 0.18f, .15f, CampusPaint);
                mesh.AddFlatQuad(-w * .46f, d * .42f, w * .46f, d * .44f, .15f, CampusPaint);
            }
        }

        // 1:1 placeholder art hook for Codex: Large Rail Station (40x20 m).
        internal static void BuildLargeRailStation(MeshBuilder b, float width, float depth, bool full)
        {
            b.SetFrame(Vector3.zero, 0);
            var concrete = new Color32(182, 186, 179, 255);
            var steel = new Color32(57, 78, 90, 255);
            var canopy = new Color32(52, 130, 147, 255);
            var stripe = new Color32(249, 189, 68, 255);

            // Base plaza slab
            b.AddFlatQuad(-width * .5f, -depth * .5f, width * .5f, depth * .5f, .12f, CampusPaving);
            // Twin through-platforms (rear island + front curb platform)
            b.AddBox(new Vector3(0f, .42f, -depth * .18f), new Vector3(width * .94f, .60f, depth * .26f), concrete, concrete);
            b.AddBox(new Vector3(0f, .36f, depth * .28f), new Vector3(width * .94f, .48f, depth * .22f), concrete, concrete);
            // Yellow platform safety strips
            b.AddFlatQuad(-width * .46f, -depth * .06f, width * .46f, -depth * .03f, .73f, stripe);
            b.AddFlatQuad(-width * .46f, depth * .17f, width * .46f, depth * .19f, .61f, stripe);

            // Grand central station concourse hall facing road (+Z)
            float hallW = width * .48f, hallD = depth * .30f, hallH = 6.8f;
            b.AddBox(new Vector3(0f, .12f + hallH * .5f, depth * .31f), new Vector3(hallW, hallH, hallD), AnnexCream, steel);
            b.AddBox(new Vector3(0f, .12f + hallH + .35f, depth * .31f), new Vector3(hallW + 1.2f, .70f, hallD + 1.0f),
                steel, canopy, topSurface: BuildingSurface.Roof);

            // Wide train-shed canopy spanning the platforms
            b.AddBox(new Vector3(0f, 5.4f, -depth * .12f), new Vector3(width * .88f, .32f, depth * .46f),
                steel, canopy, bottom: true, topSurface: BuildingSurface.Roof);

            if (!full) return;
            // Front glazing curtain wall & entrance canopy
            b.AddBox(new Vector3(0f, 3.2f, depth * .31f + hallD * .5f + .06f), new Vector3(hallW * .78f, 4.4f, .12f),
                AnnexGlass, AnnexGlass, wallSurface: BuildingSurface.Glazing);
            b.AddBox(new Vector3(0f, 3.4f, depth * .48f), new Vector3(hallW * .56f, .24f, 1.6f), steel, canopy);
            // Platform canopy support columns
            for (int i = -3; i <= 3; i++)
            {
                float px = i * (width * .12f);
                b.AddBox(new Vector3(px, 2.8f, -depth * .18f), new Vector3(.36f, 5.2f, .36f), steel, steel);
            }
        }

        // 1:1 placeholder art hook for Codex: Passenger Platform Wing annex.
        internal static void BuildPassengerPlatformWing(MeshBuilder b, float width, float depth, bool full)
        {
            var concrete = new Color32(182, 186, 179, 255);
            var steel = new Color32(57, 78, 90, 255);
            var canopy = new Color32(52, 130, 147, 255);
            var stripe = new Color32(249, 189, 68, 255);

            // Raised passenger platform deck
            b.AddBox(new Vector3(0f, .42f, -depth * .08f), new Vector3(width * .92f, .60f, depth * .58f), concrete, concrete);
            b.AddFlatQuad(-width * .45f, -depth * .36f, width * .45f, -depth * .32f, .73f, stripe);
            // Overhead passenger canopy
            b.AddBox(new Vector3(0f, 4.1f, -depth * .06f), new Vector3(width * .86f, .24f, depth * .48f),
                steel, canopy, bottom: true, topSurface: BuildingSurface.Roof);
            // Waiting / ticket pavilion
            b.AddBox(new Vector3(0f, 1.9f, depth * .24f), new Vector3(width * .44f, 3.2f, depth * .22f),
                AnnexCream, canopy);
            if (!full) return;
            for (int i = -1; i <= 1; i++)
                b.AddBox(new Vector3(i * width * .32f, 2.2f, -depth * .06f), new Vector3(.26f, 3.6f, .26f), steel, steel);
            b.AddBox(new Vector3(0f, 1.8f, depth * .35f + .05f), new Vector3(width * .32f, 1.8f, .08f),
                AnnexGlass, AnnexGlass, wallSurface: BuildingSurface.Glazing);
        }

        // 1:1 placeholder art hook for Codex: Freight Platform Wing annex.
        internal static void BuildFreightPlatformWing(MeshBuilder b, float width, float depth, bool full)
        {
            var concrete = new Color32(166, 170, 165, 255);
            var steel = new Color32(62, 74, 84, 255);
            var freightRoof = new Color32(174, 112, 62, 255);

            // Raised freight loading platform + warehouse shed
            b.AddBox(new Vector3(0f, .48f, -depth * .16f), new Vector3(width * .90f, .72f, depth * .54f), concrete, concrete);
            float shedW = width * .76f, shedD = depth * .42f, shedH = 5.2f;
            b.AddBox(new Vector3(0f, .84f + shedH * .5f, -depth * .16f), new Vector3(shedW, shedH, shedD),
                AnnexCream, freightRoof, wallSurface: BuildingSurface.Panel);
            b.AddBox(new Vector3(0f, .84f + shedH + .24f, -depth * .16f), new Vector3(shedW + .6f, .48f, shedD + .6f),
                steel, freightRoof, topSurface: BuildingSurface.Roof);
            // Staging cargo containers on freight apron
            for (int i = -1; i <= 1; i += 2)
                b.AddBox(new Vector3(i * width * .24f, 1.42f, depth * .24f), new Vector3(width * .28f, 2.5f, depth * .22f),
                    ContainerFinish(i + 2), ContainerFinish(i + 2));
            if (!full) return;
            // Truck loading dock doors along the front face of the freight shed
            for (int i = -1; i <= 1; i++)
                b.AddBox(new Vector3(i * shedW * .28f, 2.2f, -depth * .16f + shedD * .5f + .06f),
                    new Vector3(shedW * .20f, 3.0f, .12f), CampusDoor, CampusDoor);
        }
    }
}
