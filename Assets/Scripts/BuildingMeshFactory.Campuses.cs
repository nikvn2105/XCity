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
            var model = building.Model;
            if (model is BuildingModel.Cemetery or BuildingModel.Crematorium or BuildingModel.FerryTerminal or BuildingModel.Marina ||
                BuildingRules.IsVietnamIndustrial(model) || BuildingRules.IsVietnamCommercial(model) ||
                BuildingRules.IsVietnamResidential(model)) return;

            float w = campus.WidthM, d = campus.DepthM, front = d * .5f;
            mesh.SetFrame(new Vector3(0,0,(building.Depth-campus.DepthM)*.5f), 0);
            mesh.AddFlatQuad(-w / 2, -front, w / 2, front, .12f, CampusPaving);
            if (!full) { mesh.SetFrame(Vector3.zero, 0); return; }
            bool civicDrive = building.Model is BuildingModel.Clinic or BuildingModel.PolicePost or BuildingModel.FireStationSmall;
            var drive = building.Model == BuildingModel.FireStationSmall ? ConcreteLight : LotAsphalt;
            AddDriveGate(CampusCatalog.GateLocalX(w, campus.Entrance), true);
            if (campus.Exit.HasValue)
            {
                AddDriveGate(CampusCatalog.GateLocalX(w, campus.Exit.Value), false);
                mesh.AddFlatQuad(-2, front - 1.8f, 2, front - 1.5f, .16f, CampusPaint);
                mesh.AddTriangle(new Vector3(2,.16f,front-2.4f), new Vector3(2,.16f,front-.9f),
                    new Vector3(3,.16f,front-1.65f), Vector3.up, CampusPaint);
            }
            int spots = campus.ParkingSpots + (building.RoofUpgraded && building.Model == BuildingModel.PolicePost ? 1 : 0);
            float spacing = spots > 0 ? Mathf.Min(2.5f, (w - 2) / spots) : 0f;
            for (int i = 0; spots > 0 && i <= spots; i++)
            {
                float x = (i - spots * .5f) * spacing;
                mesh.AddFlatQuad(x, front - 4, x + .09f, front - 2, .15f, CampusPaint);
            }
            void AddDriveGate(float x, bool entrance)
            {
                if (!civicDrive)
                {
                    Gate(mesh, x, front);
                    return;
                }

                var curb = new Color32(179, 183, 178, 255);
                var light = entrance ? new Color32(117, 193, 138, 0) : new Color32(216, 92, 76, 0);
                float half = Mathf.Min(1.70f, w * .5f - Mathf.Abs(x) - .24f);
                mesh.AddFlatQuad(x - half, front - 2.2f, x + half, front, .126f, drive);
                for (int side = -1; side <= 1; side += 2)
                {
                    float pier = x + side * (half + .12f);
                    mesh.AddSimpleBox(new Vector3(pier, .45f, front - .26f),
                        new Vector3(.16f, .68f, .26f), curb, CampusDoor);
                    mesh.AddSimpleBox(new Vector3(pier, .82f, front - .26f),
                        new Vector3(.13f, .051f, .076f), light, light);
                    mesh.AddFlatQuad(x + side * (half - .12f) - .045f, front - 1.46f,
                        x + side * (half - .12f) + .045f, front - .18f, .154f, CampusPaint);
                }
            }

            if (!building.RoofUpgraded || campus.RoofUpgrade != CampusRoof.ExtraVehicle)
            { mesh.SetFrame(Vector3.zero, 0); return; }
            if (building.Model == BuildingModel.Clinic)
            {
                mesh.AddBox(new Vector3(-2,2.8f,front-3), new Vector3(3,.18f,3), CampusDoor, CampusPaint);
                mesh.AddBox(new Vector3(-3.3f,1.4f,front-2), new Vector3(.15f,2.8f,.15f), CampusDoor, CampusDoor);
            }
            if (building.Model == BuildingModel.FireStationSmall)
                mesh.AddBox(new Vector3(2,1.4f,front-4), new Vector3(2.8f,2.8f,.3f), CampusDoor, CampusDoor);
            mesh.SetFrame(Vector3.zero, 0);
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
            if (CampusCatalog.RoadsideShed(b))
            {
                RoadsideWarehouse(mesh, b, full);
                return;
            }
            if (b.ExtensionKind == BuildingExtensionKind.MarinaPierWing)
            {
                BuildMarinaPierWing(mesh, w, d, full);
                return;
            }
            mesh.AddFlatQuad(-w / 2, -d / 2, w / 2, d / 2, .12f,
                b.ExtensionKind is BuildingExtensionKind.LogisticsYard or BuildingExtensionKind.FerryStagingLot or BuildingExtensionKind.ParkingTowerAnnex
                    or BuildingExtensionKind.FreightPlatformWing
                    ? AnnexAsphalt : CampusPaving);

            if (b.ExtensionKind == BuildingExtensionKind.BusShed && w >= 24 && d >= 20)
            {
                BuildMetricBusShed(mesh, full);
                return;
            }

            switch (b.ExtensionKind)
            {
                case BuildingExtensionKind.ContainerYard:
                    BuildContainerYard(mesh, w, d, full);
                    break;
                case BuildingExtensionKind.TractorGarage when w >= 16f:
                    BuildTractorGarage(mesh, w, d, full);
                    break;
                case BuildingExtensionKind.PassengerPlatformWing:
                    BuildPassengerPlatformWing(mesh, w, d, full);
                    break;
                case BuildingExtensionKind.FreightPlatformWing:
                    BuildFreightPlatformWing(mesh, w, d, full);
                    break;
                case BuildingExtensionKind.PumpModule when w == 8 && d == 8:
                    BuildPumpAnnex(mesh, full);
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
            float height = hall ? 5.4f : 4.3f;
            float back = -depth * .45f, front = depth * .2f;
            float halfWidth = width * .46f;
            const float recess = .34f;
            float wallDepth = front - back - recess;
            mesh.AddBox(new Vector3(0, height * .5f, back + wallDepth * .5f),
                new Vector3(halfWidth * 2, height, wallDepth), CampusPaving, CampusDoor, wallSurface: BuildingSurface.Panel);
            mesh.AddBox(new Vector3(0, height + .09f, (front + back) * .5f),
                new Vector3(halfWidth * 2 + .2f, .18f, front - back + .26f),
                CampusDoor, AnnexSteelRoof, topSurface: BuildingSurface.Roof);
            int bays = kind == BuildingExtensionKind.BusShed && width >= 11 ? 3 : 2;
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

            // Two banks face a clear truck aisle. Long boxes run along the width of the lot.
            float length = Mathf.Min(12.192f, w * .40f);
            for (int bank = -1; bank <= 1; bank += 2)
            for (int bay = -1; bay <= 1; bay += 2)
            for (int row = 0; row < 2; row++)
            {
                float x = bay * w * .24f;
                float z = bank * (d * .23f + row * 2.8f);
                int tiers = row == 0 ? 3 : 4;
                for (int tier = 0; tier < tiers; tier++)
                {
                    float size = bank == bay ? length : length * .497f;
                    float y = .12f + 2.59f * (tier + .5f);
                    var color = ContainerFinish(tier + row + (bay > 0 ? 1 : 0));
                    mesh.AddBox(new Vector3(x, y, z), new Vector3(size, 2.55f, 2.44f),
                        color, color, wallSurface: BuildingSurface.Panel);
                    if (!full) continue;
                    for (int rib = 1; rib <= 5; rib++)
                        mesh.AddBox(new Vector3(x + size * (rib / 6f - .5f), y, z - bank * 1.225f),
                            new Vector3(.045f, 2.3f, .045f), color, CampusDoor);
                    mesh.AddBox(new Vector3(x + size * .5f, y, z),
                        new Vector3(.05f, 2.2f, .045f), SolarFrameSilver, SolarFrameSilver);
                }
            }

            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (w * .5f - .35f);
                float z = side * (d * .5f - .35f);
                mesh.AddBox(new Vector3(x, .85f, 0), new Vector3(.12f, 1.45f, d - .7f), CampusDoor, SolarFrameSilver);
                for (int segment = -1; segment <= 1; segment += 2)
                {
                    float span = w * .5f - 3.4f;
                    mesh.AddBox(new Vector3(segment * (3 + span * .5f), .85f, z),
                        new Vector3(span, 1.45f, .12f), CampusDoor, SolarFrameSilver);
                }
                YardLamp(mesh, x - side * .45f, z - side * .45f, 12);
                if (!full) continue;
                for (int dash = -3; dash <= 3; dash++)
                    mesh.AddFlatQuad(dash * w / 8f - .7f, side * 2.65f - .04f,
                        dash * w / 8f + .7f, side * 2.65f + .04f, .135f, CampusPaint);
            }
        }

        internal static readonly Color32 PlatformYellow = new Color32(238, 182, 47, 255);
        private static readonly Color32 CampusNight = new Color32(225, 172, 104, 0);
        private static readonly Color32 RailSteel = new Color32(140, 148, 148, 255);

        private static void YardLamp(MeshBuilder b, float x, float z, float height)
        {
            b.AddCylinder(new Vector3(x, .12f, z), .14f, .075f, height, 6, CampusDoor, true, CampusDoor);
            b.AddBox(new Vector3(x, height, z), new Vector3(.92f, .28f, .45f), CampusDoor, CampusDoor);
            b.AddBox(new Vector3(x, height - .16f, z), new Vector3(.64f, .06f, .3f), CampusNight, CampusNight);
        }

        private static void RailShedRoof(MeshBuilder b, float span, float z, float halfDepth,
            float eaves, float rise, bool full)
        {
            int panels = full ? 10 : 6;
            float end = span * .5f;
            for (int panel = 0; panel < panels; panel++)
            {
                float u = panel / (float)panels * 2 - 1;
                float v = (panel + 1f) / panels * 2 - 1;
                float z0 = z + u * halfDepth, z1 = z + v * halfDepth;
                float y0 = eaves + rise * (1 - u * u), y1 = eaves + rise * (1 - v * v);
                var normal = new Vector3(0, z1 - z0, y0 - y1).normalized;
                bool glass = panel % 3 == 1;
                b.AddQuad(new Vector3(-end, y0, z0), new Vector3(-end, y1, z1),
                    new Vector3(end, y1, z1), new Vector3(end, y0, z0),
                    normal, glass ? AnnexGlass : AnnexSteelRoof, glass ? BuildingSurface.Glazing : BuildingSurface.Roof);
                b.AddQuad(new Vector3(end, y0 - .10f, z0), new Vector3(end, y1 - .10f, z1),
                    new Vector3(-end, y1 - .10f, z1), new Vector3(-end, y0 - .10f, z0),
                    -normal, CampusDoor);
                if (!full) continue;
                for (int rib = -2; rib <= 2; rib++)
                {
                    float x = rib * span * .243f;
                    b.AddQuad(new Vector3(x - .08f, y0 + .025f, z0), new Vector3(x - .08f, y1 + .025f, z1),
                        new Vector3(x + .08f, y1 + .025f, z1), new Vector3(x + .08f, y0 + .025f, z0),
                        normal, RailSteel);
                }
            }
        }

        private static void PlatformBench(MeshBuilder b, float x, float y, float z, float facing = 1f)
        {
            b.AddBox(new Vector3(x, y + .47f, z), new Vector3(2.05f, .10f, .46f), AnnexWood, AnnexWood);
            b.AddBox(new Vector3(x, y + .74f, z + .19f * facing), new Vector3(2.05f, .31f, .07f), AnnexWood, AnnexWood);
            for (int side = -1; side <= 1; side += 2)
                b.AddBox(new Vector3(x + side * .76f, y + .22f, z), new Vector3(.11f, .44f, .35f), CampusDoor, CampusDoor);
        }

        // Coach shell floor in RailStockMeshes, measured from the rendered rail head.
        private const float RailPlatformFloorAboveTrack = RailAndLogisticsRendererV2.RailHeadHeight + 1.31f;
        private const float RailPlatformGap = 1.68f;

        internal static void BuildMetricRailStation(MeshBuilder b, BuildingModel model, float width, float depth, bool full,
            bool freight = false, float accessX = 0f, float accessSide = 1f, float trackA = 0f, float trackB = float.NaN,
            float trackHeightA = .07f, float trackHeightB = .07f, float gateZ = float.NaN, bool includePlatformTails = true, float platformOffset = 0f)
        {
            b.SetFrame(Vector3.zero, 0);
            bool large = model == BuildingModel.LargeRailStation;
            float halfWidth = width * .5f;
            float halfLength = includePlatformTails ? BuildingRules.RailPlatformLength(model) * .5f : halfWidth;
            if (!includePlatformTails) platformOffset = 0;
            float halfDepth = depth * .5f;
            float frontage = float.IsNaN(gateZ) ? accessSide * halfDepth : gateZ;
            bool twoTracks = !float.IsNaN(trackB) && Mathf.Abs(trackA - trackB) > .2f;
            bool swapTracks = twoTracks && (trackB - trackA) * accessSide > 0f;
            float nearTrack = swapTracks ? trackB : trackA;
            float farTrack = swapTracks || !twoTracks ? trackA : trackB;
            float nearRailY = swapTracks ? trackHeightB : trackHeightA;
            float farRailY = swapTracks || !twoTracks ? trackHeightA : trackHeightB;
            float nearEdge = nearTrack + accessSide * RailPlatformGap;
            float farEdge = farTrack - accessSide * RailPlatformGap;
            float nearDeck = nearRailY + RailPlatformFloorAboveTrack;
            float farDeck = farRailY + RailPlatformFloorAboveTrack;
            float nearSpace = Mathf.Max(0f, (frontage - nearEdge) * accessSide);
            float farSpace = Mathf.Max(0f, farEdge * accessSide + halfDepth);

            float nearWidth = Mathf.Clamp(nearSpace - (large ? 3f : .57f), .60f, large ? 4.0f : 2.55f);
            float farWidth = Mathf.Clamp(farSpace - .22f, .60f, 4.15f);
            float canopySpan = width * (large ? .90f : .88f);
            float nearZ = AddRailPlatform(b, halfLength, halfWidth, nearEdge, nearDeck, accessSide, nearWidth,
                canopySpan, large, full, freight, platformOffset);
            if (large)
            {
                float farZ = AddRailPlatform(b, halfLength, halfWidth, farEdge, farDeck, -accessSide, farWidth,
                    canopySpan, true, full, freight, platformOffset);
                AddStationFootbridge(b, width, nearZ, farZ, nearDeck, farDeck, Mathf.Max(nearRailY, farRailY), full);
            }

            float nearBack = nearEdge + accessSide * nearWidth;
            if (!large && width == 40 && depth == 36)
            {
                RoadsideHall(b, nearBack, nearDeck, freight, full);
                return;
            }
            float forecourt = (frontage - nearBack) * accessSide;
            if (forecourt > .1f)
            {
                float gateHalf = Mathf.Min(large ? 4.6f : 1.4f, halfWidth * .62f);
                float gateX = float.IsNaN(gateZ) ? Mathf.Clamp(accessX, -halfWidth + gateHalf, halfWidth - gateHalf) : accessX;
                float deckFront = nearBack + accessSide * Mathf.Min(forecourt * .15f, .42f);
                b.AddFlatQuad(gateX - gateHalf, Mathf.Min(nearBack, deckFront), gateX + gateHalf,
                    Mathf.Max(nearBack, deckFront), nearDeck, CampusPaving);
                float ground = .09f;
                float run = Mathf.Abs(deckFront - frontage);
                int steps = Mathf.Max(1, Mathf.CeilToInt((nearDeck - ground) / .18f));
                if (full && nearDeck - ground > .01f && run >= steps * .23f)
                {
                    for (int i = 0; i < steps; i++)
                    {
                        float z0 = Mathf.Lerp(frontage, deckFront, i / (float)steps);
                        float z1 = Mathf.Lerp(frontage, deckFront, (i + 1f) / steps);
                        float top = Mathf.Lerp(ground, nearDeck, (i + 1f) / steps);
                        b.AddBox(new Vector3(gateX, (top + ground) * .5f, (z0 + z1) * .5f),
                            new Vector3(gateHalf * 2f, top - ground, Mathf.Abs(z1 - z0)), CampusPaving, AnnexCream);
                    }
                }
                else
                {
                    b.AddQuad(new Vector3(gateX - gateHalf, nearDeck, deckFront), new Vector3(gateX + gateHalf, nearDeck, deckFront),
                        new Vector3(gateX + gateHalf, ground, frontage), new Vector3(gateX - gateHalf, ground, frontage),
                        Vector3.up, AnnexCream);
                }
                if (large)
                    AddStationEntrance(b, gateX, gateHalf * 2f, nearDeck, nearBack, frontage, accessSide, full);
            }
        }

        private static float AddRailPlatform(MeshBuilder b, float halfLength, float halfWidth, float edge, float deck,
            float side, float walkingWidth, float canopySpan, bool large, bool full, bool freight, float platformOffset)
        {
            const float extensionWidth = .94f;
            var pavement = new Color32(169, 173, 167, 255);
            var fascia = new Color32(116, 126, 127, 255);
            var glass = new Color32(79, 135, 152, 255);
            float back = edge + side * walkingWidth;
            float tail = edge + side * Mathf.Min(extensionWidth, walkingWidth);
            float z = (edge + back) * .5f;
            float floorThickness = Mathf.Max(.18f, deck - .02f);

            // Away from the parcel, keep just the boarding strip; the main waiting area stays in the hall lot.
            b.AddBox(new Vector3(platformOffset, deck - floorThickness * .5f, (edge + tail) * .5f),
                new Vector3(halfLength * 2f, floorThickness, Mathf.Abs(tail - edge)), fascia, pavement);
            if (Mathf.Abs(back - tail) > .01f)
                b.AddBox(new Vector3(0, deck - floorThickness * .5f, (tail + back) * .5f),
                    new Vector3(halfWidth * 2f, floorThickness, Mathf.Abs(back - tail)), fascia, pavement);
            float strip = edge + side * .25f;
            b.AddFlatQuad(platformOffset - halfLength, strip - .085f, platformOffset + halfLength, strip + .085f, deck + .004f, PlatformYellow);
            if (full && Mathf.Abs(back - tail) > .01f)
            {
                for (float x = -halfWidth + 1f; x < halfWidth; x += 2f)
                    b.AddFlatQuad(x - .012f, Mathf.Min(back, tail), x + .012f, Mathf.Max(back, tail), deck + .003f, fascia);
            }

            float eave = Mathf.Max(deck + (large ? 6.30f : 3.10f), 4.82f);
            float roofHalfDepth = walkingWidth * .5f + .28f;
            RailShedRoof(b, canopySpan, z, roofHalfDepth, eave, large ? 1.32f : .42f, full);
            int bays = large ? 5 : 3;
            float postZ = back - side * .20f;
            for (int i = 0; i < bays; i++)
            {
                float x = ((i + .5f) / bays - .5f) * canopySpan;
                float column = large ? .32f : .20f;
                b.AddBox(new Vector3(x, (deck + eave) * .5f, postZ),
                    new Vector3(column, eave - deck, column), CampusDoor, RailSteel);
                b.AddBox(new Vector3(x, eave - .12f, z), new Vector3(.18f, .22f, roofHalfDepth * 1.96f), CampusDoor, RailSteel);
                b.AddBox(new Vector3(x, eave - .26f, z), new Vector3(1.1f, .08f, .22f), CampusNight, CampusNight);
                if (large)
                    b.AddBox(new Vector3(x + .33f, deck + .22f, postZ), new Vector3(.24f, .11f, .21f), CampusDoor, PlatformUplight);
                if (full && walkingWidth >= 1.6f && i % 2 == 0)
                    PlatformBench(b, x + .65f, deck, postZ - side * .30f, side);
            }

            float signY = deck + 2.25f;
            float signZ = z + side * .10f;
            float labelWidth = large ? 4.2f : 3.2f;
            var label = new Vector3(0f, signY, signZ);
            b.AddBox(label, new Vector3(labelWidth, .50f, .15f), CampusDoor, CampusDoor);
            if (full)
            {
                string sign = freight ? UiText.RailStationFreightSign : large ? UiText.RailStationLargeSign : UiText.RailStationSmallSign;
                AddRailSignFace(b, sign, label + Vector3.forward * side * .08f, side, .052f);
                AddRailSignFace(b, sign, label - Vector3.forward * side * .08f, -side, .052f);
                if (walkingWidth > 2.05f)
                {
                    for (int end = -1; end <= 1; end += 2)
                        b.AddBox(new Vector3(end * canopySpan * .335f, deck + 1.12f, postZ),
                            new Vector3(.84f, 2.24f, .07f), glass, RailSteel, wallSurface: BuildingSurface.Glazing);
                }
            }
            return z;
        }

        private static readonly Color32 PlatformUplight = new Color32(189, 150, 96, 0);

        private static void AddStationFootbridge(MeshBuilder b, float width, float nearZ, float farZ, float nearDeck,
            float farDeck, float railY, bool full)
        {
            float x = width * .212f;
            float span = Mathf.Abs(nearZ - farZ);
            float z = (nearZ + farZ) * .5f;
            float landing = Mathf.Max(railY + 5.40f, Mathf.Max(nearDeck, farDeck) + 3.85f);
            b.AddBox(new Vector3(x, landing - .14f, z), new Vector3(2.28f, .28f, span + 1.25f), CampusDoor, AnnexCream);
            for (int side = -1; side <= 1; side += 2)
                b.AddBox(new Vector3(x + side * 1.08f, landing + .56f, z),
                    new Vector3(.10f, 1.12f, span + 1.25f), AnnexGlass, RailSteel, wallSurface: BuildingSurface.Glazing);

            for (int side = -1; side <= 1; side += 2)
            {
                float top = side < 0 ? nearDeck : farDeck;
                float deckZ = side < 0 ? nearZ : farZ;
                const float run = 8.0f;
                if (full)
                {
                    int steps = Mathf.CeilToInt((landing - top) / .18f);
                    float step = run / steps;
                    for (int i = 0; i < steps; i++)
                    {
                        float y = Mathf.Lerp(top, landing, (i + 1f) / steps);
                        b.AddBox(new Vector3(x + 1.12f + (steps - i - .5f) * step, y - .15f, deckZ),
                            new Vector3(step + .01f, .30f, 1.25f), CampusPaving, AnnexCream);
                    }
                }
                else
                {
                    b.AddQuad(new Vector3(x + 1.12f, landing, deckZ - .63f),
                        new Vector3(x + 1.12f, landing, deckZ + .63f),
                        new Vector3(x + run + 1.12f, top, deckZ + .63f),
                        new Vector3(x + run + 1.12f, top, deckZ - .63f), Vector3.up, AnnexCream);
                }
                b.AddBox(new Vector3(x, (top + landing) * .5f - .14f, deckZ),
                    new Vector3(.36f, landing - top, .36f), CampusDoor, CampusDoor);
            }
        }

        private static void AddStationEntrance(MeshBuilder b, float x, float width, float deck, float back,
            float front, float side, bool full)
        {
            float depth = Mathf.Abs(front - back);
            float z = (back + front) * .5f;
            float roofY = deck + 3.32f;
            float postHeight = roofY - .10f;
            float postCenter = .10f + postHeight * .5f;
            b.AddBox(new Vector3(x, roofY, z), new Vector3(width, .26f, depth + .25f), CampusDoor, AnnexSteelRoof, bottom: true);
            for (int end = -1; end <= 1; end += 2)
            {
                float wingX = x + end * (width * .5f - .28f);
                b.AddBox(new Vector3(wingX, postCenter, z), new Vector3(.29f, postHeight, .30f), AnnexCream, CampusDoor);
                b.AddBox(new Vector3(wingX + end * .13f, postCenter, z),
                    new Vector3(.085f, postHeight - .60f, depth * .88f), AnnexGlass, CampusDoor,
                    wallSurface: BuildingSurface.Glazing);
            }
            b.AddBox(new Vector3(x, roofY - .19f, z), new Vector3(width * .64f, .075f, .14f), CampusNight, CampusNight);
            var sign = new Vector3(x, roofY - .21f, front + side * .15f);
            b.AddBox(sign, new Vector3(3.1f, .70f, .08f), CampusDoor, CampusDoor);
            if (full) AddRailSignFace(b, UiText.RailStationLargeSign, sign + Vector3.forward * side * .045f, side, .085f);
        }

        private static void AddRailSignFace(MeshBuilder b, string text, Vector3 center, float side, float pixel, bool streetFace = false)
        {
            float direction = streetFace ? -side : side;
            for (int i = 0; i < text.Length; i++)
            {
                int glyph = text[i] switch
                {
                    'A' => 0b010_101_111_101_101, 'G' => 0b111_100_101_101_111,
                    'H' => 0b101_101_111_101_101, 'L' => 0b100_100_100_100_111,
                    'N' => 0b101_111_111_111_101, 'O' or 'Ỏ' or 'Ớ' => 0b111_101_101_101_111,
                    'I' => 0b111_010_010_010_111, 'K' => 0b101_101_110_101_101,
                    'V' => 0b101_101_101_101_010,
                    'E' or 'É' => 0b111_100_110_100_111, 'À' => 0b010_101_111_101_101,
                    _ => 0
                };
                float x = center.x + direction * (i * 4 - text.Length * 2 + .5f) * pixel;
                for (int row = 0; row < 5; row++)
                {
                    int bits = (glyph >> ((4 - row) * 3)) & 7;
                    for (int col = 0; col < 3; col++)
                    {
                        if ((bits & (4 >> col)) == 0) continue;
                        int first = col;
                        while (col < 2 && (bits & (4 >> (col + 1))) != 0) col++;
                        AddPixel(first, 3 - row, col - first + 1);
                    }
                }
                switch (text[i])
                {
                    case 'À': AddPixel(0, 6); AddPixel(1, 5); break;
                    case 'É': AddPixel(2, 6); AddPixel(1, 5); break;
                    case 'Ỏ': AddPixel(1, 6); AddPixel(2, 6); AddPixel(1, 5); break;
                    case 'Ớ': AddPixel(2, 6); AddPixel(1, 5); AddPixel(3, 4); break;
                }

                void AddPixel(int col, int row, int length = 1)
                {
                    float left = x + direction * col * pixel;
                    float y = center.y + (row - 1.5f) * pixel;
                    float right = left + direction * pixel * length;
                    b.AddQuad(new Vector3(left, y, center.z), new Vector3(right, y, center.z),
                        new Vector3(right, y + pixel, center.z), new Vector3(left, y + pixel, center.z),
                        side * Vector3.forward, CampusNight);
                }
            }
        }

        internal static void BuildPassengerPlatformWing(MeshBuilder b, float width, float depth, bool full)
        {
            float z = -depth * .07f;
            b.AddBox(new Vector3(0, .42f, z), new Vector3(width * .94f, .60f, depth * .65f), CampusPaving, AnnexCream);
            b.AddFlatQuad(-width * .46f, -depth * .38f, width * .46f, -depth * .365f, .728f, PlatformYellow);
            RailShedRoof(b, width * .91f, z, depth * .24f, 3.65f, .78f, full);
            for (int i = -1; i <= 1; i++)
            {
                float x = i * width * .34f;
                b.AddBox(new Vector3(x, 2.23f, z - depth * .21f), new Vector3(.18f, 3.02f, .18f), CampusDoor, RailSteel);
                b.AddBox(new Vector3(x, 2.23f, z + depth * .21f), new Vector3(.18f, 3.02f, .18f), CampusDoor, RailSteel);
                b.AddBox(new Vector3(x, 3.79f, z), new Vector3(1.1f, .07f, .22f), CampusNight, CampusNight);
                if (full) PlatformBench(b, x, .72f, z + .5f);
            }
            b.AddBox(new Vector3(0, 3.04f, z - .8f), new Vector3(2.8f, .48f, .21f), CampusDoor, CampusDoor);
            if (full)
            {
                bool large = width >= 16f;
                string sign = large ? UiText.RailPassengerWingLargeSign : UiText.RailPassengerWingSmallSign;
                AddRailSignFace(b, sign, new Vector3(0, 3.04f, z - .917f), -1f, .048f);
            }
        }

        private static void DockDoor(MeshBuilder b, float x, float sill, float z, float width, float height, bool full)
        {
            b.AddBox(new Vector3(x, sill + height * .5f, z), new Vector3(width, height, .18f), CampusDoor, RailSteel);
            b.AddBox(new Vector3(x, sill + height * .5f, z + .11f), new Vector3(width - .22f, height - .20f, .07f),
                RailSteel, SolarFrameSilver, wallSurface: BuildingSurface.Panel);
            if (!full) return;
            for (int slat = 1; slat < 10; slat++)
                b.AddBox(new Vector3(x, sill + slat * height * .1f, z + .149f),
                    new Vector3(width - .27f, .028f, .026f), CampusDoor, CampusDoor);
        }

        internal static void BuildFreightPlatformWing(MeshBuilder b, float width, float depth, bool full)
        {
            float shedW = width * .87f, shedD = depth * .48f, shedZ = -depth * .20f;
            float front = shedZ + shedD * .5f;
            b.AddBox(new Vector3(0, .47f, shedZ + .25f), new Vector3(shedW + .5f, .70f, shedD + .5f), CampusPaving, AnnexCream);
            b.AddBox(new Vector3(0, 3.12f, shedZ), new Vector3(shedW, 4.6f, shedD), AnnexCream, CampusDoor,
                wallSurface: BuildingSurface.Panel);
            b.AddGableRoof(new Vector3(0, 5.42f, shedZ), shedW, shedD, 1.18f, .30f, AnnexSteelRoof, CampusDoor);
            for (int bay = -1; bay <= 1; bay++)
                DockDoor(b, bay * shedW * .31f, .82f, front + .06f, shedW * .27f, 3.2f, full);

            float rampEnd = depth * .44f, rx = width * .30f;
            b.AddQuad(new Vector3(rx - 1.38f, .82f, front + .5f), new Vector3(rx - 1.38f, .135f, rampEnd),
                new Vector3(rx + 1.38f, .135f, rampEnd), new Vector3(rx + 1.38f, .82f, front + .5f),
                new Vector3(0, rampEnd - front - .5f, .685f).normalized, CampusPaving);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = rx + side * 1.38f;
                b.AddTriangle(new Vector3(x, .125f, front + .5f), new Vector3(x, .82f, front + .5f),
                    new Vector3(x, .135f, rampEnd), Vector3.right * side, CampusPaving);
            }
            YardLamp(b, -width * .43f, depth * .32f, 7);
            if (!full) return;
            for (int row = 0; row < 2; row++)
            for (int col = 0; col < 3; col++)
                b.AddBox(new Vector3(-width * .39f + col * 1.4f, .64f, depth * .22f + row * 1.45f),
                    new Vector3(1.17f, 1.01f, 1.15f), AnnexWood, CampusPaint, wallSurface: BuildingSurface.Panel);
        }

        internal static void BuildMetricBusDepot(MeshBuilder b, bool full)
        {
            b.AddFlatQuad(-28, -20, 28, 20, .12f, AnnexAsphalt);
            b.AddFlatQuad(-27.6f, -15, 27.6f, 15, .125f, CampusPaving);
            DrawBusBays(b, 10, full);

            var workshop = new Vector3(0, 3.30f, -16.5f);
            var workshopSize = new Vector3(42, 6.36f, 6);
            b.AddBox(workshop, workshopSize, AnnexCream, CampusDoor, wallSurface: BuildingSurface.Panel);
            RailShedRoof(b, 42.5f, -16.5f, 3.3f, 6.49f, 2.01f, full);
            for (int door = 0; door < 4; door++)
            {
                float x = (door - 1.5f) * 10.3f;
                DockDoor(b, x, .12f, -13.41f, 5.6f, 4.5f, full);
                b.AddFacadeRect(workshop, workshopSize, 0, x - 2.7f, x + 2.7f,
                    4.9f, 5.9f, AnnexGlass, BuildingSurface.Glazing);
            }

            // Canopies and columns stay behind the painted parking openings.
            b.AddBox(new Vector3(-9, 4.65f, -6.8f), new Vector3(18, .22f, 12.4f),
                CampusDoor, AnnexSteelRoof, bottom: true, topSurface: BuildingSurface.Roof);
            for (int column = 0; column < 3; column++)
            {
                float x = -17.95f + column * 8.95f;
                b.AddBox(new Vector3(x, 2.3f, -12.97f), new Vector3(.19f, 4.5f, .18f), CampusDoor, RailSteel);
            }
            b.AddBox(new Vector3(-23.7f, 4.55f, -8.8f), new Vector3(5.6f, .20f, 8.3f),
                CampusDoor, AnnexSteelRoof, bottom: true);
            for (int pump = -1; pump <= 1; pump += 2)
            {
                float z = -8.8f + pump * 2.8f;
                b.AddBox(new Vector3(-26.05f, 2.36f, z), new Vector3(.22f, 4.42f, .22f), CampusDoor, RailSteel);
                b.AddBox(new Vector3(-25.48f, .89f, z), new Vector3(.65f, 1.52f, .72f), AnnexOrange, CampusDoor);
            }

            var office = new Vector3(24.7f, 3.15f, 17.6f);
            var officeSize = new Vector3(5.25f, 6.06f, 4.2f);
            b.AddBox(office, officeSize, AnnexGlass, CampusDoor, wallSurface: BuildingSurface.Glazing);
            for (int level = 0; level < 2; level++)
                b.AddBox(new Vector3(office.x, 3.16f + level * 3.08f, office.z),
                    new Vector3(5.65f, .22f, 4.45f), AnnexCream, AnnexSteelRoof);
            b.AddBox(new Vector3(-24, 1.48f, 18.2f), new Vector3(2.5f, 2.72f, 2.7f),
                AnnexCream, AnnexSteelRoof);
            for (int side = -1; side <= 1; side += 2)
            {
                float gate = side * 18.2f;
                YardLamp(b, side * 26.8f, -18.1f, 8.2f);
                YardLamp(b, side * 27.35f, 16.8f, 8.2f);
                b.AddBox(new Vector3(gate, 5.22f, 19.05f), new Vector3(8.65f, .38f, .32f),
                    CampusDoor, CampusDoor);
                b.AddBox(new Vector3(gate, 5.25f, 19.235f), new Vector3(1.18f, .19f, .06f),
                    CampusNight, CampusNight);
                for (int wheel = -1; wheel <= 1; wheel += 2)
                    b.AddBox(new Vector3(gate + wheel * .36f, 5.11f, 19.235f),
                        new Vector3(.14f, .10f, .06f), CampusNight, CampusNight);
                // The barrier is shown raised beside the driveway, outside the vehicle envelope.
                float barrierX = gate + side * 3.85f;
                b.AddBox(new Vector3(barrierX, .55f, 18.16f), new Vector3(.32f, .86f, .36f), CampusDoor, CampusPaving);
                b.AddBox(new Vector3(barrierX, 2.0f, 18.16f), new Vector3(.095f, 2.03f, .095f), CampusGateRed, CampusPaint);
                for (int post = -1; post <= 1; post += 2)
                    b.AddBox(new Vector3(gate + post * 4.08f, 2.62f, 19.05f),
                        new Vector3(.22f, 5.15f, .3f), CampusDoor, CampusDoor);
                float tip = side > 0 ? 18.4f : 15.15f, neck = tip - side * .94f;
                b.AddFlatQuad(gate - .18f, 15.9f, gate + .18f, 17.7f, .135f, CampusPaint);
                b.AddTriangle(new Vector3(gate - .65f * side, .135f, neck),
                    new Vector3(gate + .65f * side, .135f, neck), new Vector3(gate, .135f, tip),
                    Vector3.up, CampusPaint);
                b.AddBox(new Vector3(side * 27.6f, .83f, -3.0f), new Vector3(.1f, 1.42f, 26f),
                    CampusDoor, RailSteel);
                if (full)
                    for (int i = 0; i < 5; i++)
                        Cypress(b, side * 26.75f, -14 + 4.4f * i, 3.1f + i % 2 * .35f);
            }
            b.AddBox(new Vector3(0, .83f, -19.8f), new Vector3(55.5f, 1.42f, .1f), CampusDoor, RailSteel);
        }

        private static void BuildMetricBusShed(MeshBuilder b, bool full)
        {
            DrawBusBays(b, 6, full);
            RailShedRoof(b, 23.4f, -2.5f, 6.85f, 4.85f, 1.05f, full);
            b.AddBox(new Vector3(0, 2.43f, -9.44f), new Vector3(23.4f, 4.62f, .18f),
                CampusDoor, AnnexSteelRoof, wallSurface: BuildingSurface.Panel);
            for (int i = 0; i <= 6; i++)
            {
                float x = (i - 3) * CampusCatalog.BusBayWidth;
                b.AddBox(new Vector3(x, 2.48f, 3.85f), new Vector3(.17f, 4.72f, .17f), CampusDoor, RailSteel);
                if (i == 6) continue;
                b.AddBox(new Vector3(x + CampusCatalog.BusBayWidth * .5f, 4.77f, 3.84f),
                    new Vector3(1.5f, .10f, .22f), CampusNight, CampusNight);
            }
        }

        private static void DrawBusBays(MeshBuilder b, int count, bool full)
        {
            float halfWidth = CampusCatalog.BusBayWidth * .5f;
            float halfLength = CampusCatalog.BusBayLength * .5f;
            for (int i = 0; i < count; i++)
            {
                var center = CampusCatalog.BusBayLocal(i, count);
                float left = center.X - halfWidth, back = center.Z - halfLength, front = center.Z + halfLength;
                b.AddFlatQuad(left, back, left + .064f, front, .132f, CampusPaint);
                b.AddFlatQuad(left, back, left + halfWidth * 2, back + .075f, .132f, PlatformYellow);
                if (i == count - 1)
                    b.AddFlatQuad(left + halfWidth * 2 - .064f, back, left + halfWidth * 2, front, .132f, CampusPaint);
                if (!full) continue;
                // One or two groups of tally marks distinguish bays without a font atlas.
                for (int mark = 0; mark <= i % 5; mark++)
                {
                    float x = center.X + (mark - 2) * .16f;
                    b.AddFlatQuad(x, front + .18f, x + .07f, front + .56f, .133f, i < 5 ? CampusPaint : PlatformYellow);
                }
            }
        }

        private static void BuildTractorGarage(MeshBuilder b, float width, float depth, bool full)
        {
            float w = width * .91f, d = depth * .58f, z = -depth * .14f;
            float front = z + d * .5f;
            b.AddBox(new Vector3(0, 2.8f, z), new Vector3(w, 5.6f, d), CampusPaving, CampusDoor,
                wallSurface: BuildingSurface.Panel);
            RailShedRoof(b, w + .28f, z, d * .5f + .20f, 5.61f, 1.85f, full);
            for (int bay = 0; bay < 4; bay++)
            {
                float x = (bay - 1.5f) * w * .25f;
                DockDoor(b, x, .14f, front + .07f, w * .216f, 4.28f, full);
                if (!full) continue;
                b.AddFlatQuad(x - w * .106f, front + .6f, x - w * .106f + .06f, depth * .46f, .134f, PlatformYellow);
                b.AddBox(new Vector3(x, 4.85f, front + .098f), new Vector3(.76f, .23f, .15f), CampusDoor, CampusDoor);
                b.AddBox(new Vector3(x, 4.85f, front + .184f), new Vector3(.39f, .06f, .03f), CampusNight, CampusNight);
            }
        }
    }
}
