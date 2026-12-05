using System;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 VcStoneBase = new Color32(77, 77, 75, 255);
        private static readonly Color32 VcPaveStone = new Color32(177, 171, 160, 255);
        private static readonly Color32 VcConcrete = new Color32(149, 151, 147, 255);
        private static readonly Color32 VcAsphalt = new Color32(67, 72, 76, 255);
        private static readonly Color32 VcPaintWhite = new Color32(213, 215, 209, 255);
        private static readonly Color32 VcPaintYellow = new Color32(197, 174, 98, 255);
        private static readonly Color32 VcGrass = new Color32(103, 123, 82, 255);
        private static readonly Color32 VcTreeCrown = new Color32(73, 99, 71, 255);
        private static readonly Color32 VcTreeTrunk = new Color32(105, 86, 68, 255);
        private static readonly Color32 VcMarketRoofGreen = new Color32(77, 103, 94, 255);
        private static readonly Color32 VcMarketRoofDark = new Color32(58, 78, 73, 255);
        private static readonly Color32 VcMarketWall = new Color32(190, 178, 153, 255);
        private static readonly Color32 VcAwningRed = new Color32(140, 83, 75, 255);
        private static readonly Color32 VcAwningBlue = new Color32(82, 106, 123, 255);
        private static readonly Color32 VcAwningOrange = new Color32(148, 112, 72, 255);
        private static readonly Color32 VcGlassBlue = new Color32(96, 120, 134, 255);
        private static readonly Color32 VcGlassDeep = new Color32(72, 97, 111, 255);
        private static readonly Color32 VcWallWhite = new Color32(208, 207, 198, 255);
        private static readonly Color32 VcWallCream = new Color32(211, 201, 179, 255);
        private static readonly Color32 VcWallOchre = new Color32(186, 161, 127, 255);
        private static readonly Color32 VcSlateDark = new Color32(43, 47, 54, 255);
        private static readonly Color32 VcChampagne = new Color32(166, 145, 115, 255);
        private static readonly Color32 VcSupermarketBlue = new Color32(69, 91, 111, 255);
        private static readonly Color32 VcSupermarketRed = new Color32(139, 72, 64, 255);
        private static readonly Color32 VcWaterBlue = new Color32(70, 118, 129, 255);
        // The existing material treats near-zero alpha as an emissive detail.
        private static readonly Color32 VcLedWarm = new Color32(244, 219, 170, 3);
        private static readonly Color32 VcLedRed = new Color32(172, 100, 86, 3);
        private static readonly Color32 VcHelipadDeck = new Color32(72, 78, 84, 255);

        internal static void BuildVietnamCommercial(MeshBuilder mesh, BuildingModel model,
            float width, float depth, float height, bool detail)
        {
            mesh.SetFrame(Vector3.zero, 0);

            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;

            // Compound base apron.
            Color32 baseColor = model == BuildingModel.VnShophouseRow ? VcPaveStone : VcConcrete;
            mesh.AddFlatQuad(-halfW + 0.15f, -halfD + 0.15f, halfW - 0.15f, halfD - 0.15f, 0.04f, baseColor);

            // Rear delivery yard (aligned with VietnamCommercialLayout.DeliveryYardBounds).
            BuildCommercialDeliveryYard(mesh, width, depth, detail);

            // Front customer car parking lot (aligned with VietnamCommercialLayout.ParkingBounds).
            BuildCommercialCustomerParking(mesh, model, width, depth, detail);

            // Main entry driveway from road (+halfD) into compound.
            float gateX = VietnamCommercialLayout.MainGateLocalX(width);
            float gateW = width >= 96f ? 10f : 7.5f;
            mesh.AddFlatQuad(gateX - gateW * 0.5f, depth * 0.16f, gateX + gateW * 0.5f, halfD - 0.1f, 0.058f, VcAsphalt);

            switch (model)
            {
                case BuildingModel.VnWholesaleMarket:
                    BuildVnWholesaleMarket(mesh, width, depth, height, detail);
                    break;
                case BuildingModel.VnSupermarket:
                    BuildVnSupermarket(mesh, width, depth, height, detail);
                    break;
                case BuildingModel.VnShophouseRow:
                    BuildVnShophouseRow(mesh, width, depth, height, detail);
                    break;
                case BuildingModel.VnShoppingPlaza:
                    BuildVnShoppingPlaza(mesh, width, depth, height, detail);
                    break;
                case BuildingModel.VnMegaMall:
                    BuildVnMegaMall(mesh, width, depth, height, detail);
                    break;
                case BuildingModel.VnGradeATower:
                    BuildVnGradeATower(mesh, width, depth, height, detail);
                    break;
            }
        }

        private static void BuildCommercialCustomerParking(MeshBuilder mesh, BuildingModel model,
            float width, float depth, bool detail)
        {
            VietnamCommercialLayout.ParkingBounds(model, width, depth, out float x0, out float x1, out float z0, out float z1);
            mesh.AddFlatQuad(x0, z0, x1, z1, 0.062f, VcAsphalt);
            if (!detail) return;

            int capacity = Math.Max(2, VietnamCommercialLayout.ParkingBayCount(model));
            int cols = capacity / 2;
            float usableW = Math.Max(4f, (x1 - x0) - 3.0f);
            float colStep = cols > 1 ? usableW / (cols - 1) : 3.0f;
            float aisleZ = (z0 + z1) * 0.5f;

            // Center yellow aisle guide line.
            mesh.AddFlatQuad(x0 + 1.0f, aisleZ - 0.08f, x1 - 1.0f, aisleZ + 0.08f, 0.074f, VcPaintYellow);

            for (int c = 0; c <= cols; c++)
            {
                float lx = Math.Clamp(x0 + 1.5f + (c - 0.5f) * colStep, x0 + 0.3f, x1 - 0.3f);
                mesh.AddFlatQuad(lx - 0.06f, z1 - 4.2f, lx + 0.06f, z1 - 0.35f, 0.074f, VcPaintWhite);
                mesh.AddFlatQuad(lx - 0.06f, z0 + 0.35f, lx + 0.06f, z0 + 4.2f, 0.074f, VcPaintWhite);
            }
        }

        private static void BuildCommercialDeliveryYard(MeshBuilder mesh, float width, float depth, bool detail)
        {
            VietnamCommercialLayout.DeliveryYardBounds(width, depth, out float x0, out float x1, out float z0, out float z1);
            mesh.AddFlatQuad(x0, z0, x1, z1, 0.06f, VcAsphalt);

            // Side service lane connecting rear delivery yard to front road along left perimeter.
            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;
            mesh.AddFlatQuad(-halfW + 0.8f, z0, -halfW + 4.8f, halfD - 0.1f, 0.056f, VcAsphalt);

            if (!detail) return;
            // Striped loading dock apron & safety bollards.
            float dockCx = (x0 + x1) * 0.5f;
            mesh.AddFlatQuad(dockCx - 3.5f, z1 - 0.25f, dockCx + 3.5f, z1 + 0.25f, 0.075f, VcPaintYellow);
            mesh.AddBox(new Vector3(dockCx, 1.5f, z1 + 0.9f), new Vector3(7.2f, 3.0f, 1.4f), VcConcrete, VcSlateDark,
                wallSurface: BuildingSurface.Panel);
        }

        // 1. Chợ trung tâm / Chợ đầu mối (48m x 36m)
        private static void BuildVnWholesaleMarket(MeshBuilder mesh, float width, float depth, float height, bool detail)
        {
            float halfW = width * 0.5f;

            // Main vaulted green corrugated iron market hall with raised clerestory ventilation ridge.
            float hallW = width * 0.52f;
            float hallD = depth * 0.44f;
            float hallCz = -depth * 0.04f;
            float wallH = Math.Max(5.8f, height * 0.56f);

            mesh.AddBox(new Vector3(0f, wallH * 0.5f, hallCz), new Vector3(hallW, wallH, hallD),
                VcMarketWall, VcMarketRoofGreen, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);

            // Stepped vaulted arch roof profile (3 tiered green steel spans).
            mesh.AddBox(new Vector3(0f, wallH + 0.9f, hallCz), new Vector3(hallW + 1.4f, 1.8f, hallD + 1.2f),
                VcMarketRoofDark, VcMarketRoofGreen, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
            mesh.AddBox(new Vector3(0f, wallH + 2.4f, hallCz), new Vector3(hallW * 0.72f, 1.4f, hallD + 0.6f),
                VcMarketRoofDark, VcMarketRoofGreen, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
            // Raised ventilation clerestory monitor along the ridge.
            mesh.AddBox(new Vector3(0f, wallH + 3.65f, hallCz), new Vector3(hallW * 0.34f, 1.1f, hallD * 0.88f),
                VcGlassBlue, VcMarketRoofDark, wallSurface: BuildingSurface.Glazing, topSurface: BuildingSurface.Roof);

            // Front market entrance arch & glowing red signboard.
            float frontZ = hallCz + hallD * 0.5f;
            mesh.AddBox(new Vector3(0f, 4.6f, frontZ + 0.5f), new Vector3(11.0f, 1.8f, 0.7f),
                VcLedRed, VcAwningRed, wallSurface: BuildingSurface.Panel);
            mesh.AddBox(new Vector3(0f, 2.1f, frontZ + 0.2f), new Vector3(7.4f, 4.2f, 0.5f),
                VcSlateDark, VcSlateDark, wallSurface: BuildingSurface.Glazing);

            // Side kiosk rows (left & right wings with colorful awnings).
            float kioskD = hallD * 0.92f;
            float leftX = -hallW * 0.5f - 4.4f;
            float rightX = hallW * 0.5f + 4.4f;
            mesh.AddBox(new Vector3(leftX, 1.9f, hallCz), new Vector3(5.6f, 3.8f, kioskD),
                VcWallCream, VcAwningBlue, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            mesh.AddBox(new Vector3(rightX, 1.9f, hallCz), new Vector3(5.6f, 3.8f, kioskD),
                VcWallCream, VcAwningOrange, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);

            // Front-left motorbike parking shed.
            AddSimpleMotorbikeShed(mesh, -halfW + 9.2f, depth * 0.33f, 9.5f, 6.2f, VcMarketRoofGreen, detail);

            if (!detail) return;
            // Colorful kiosk awnings & agricultural produce crates at rear loading area.
            Color32[] awnings = { VcAwningRed, VcAwningBlue, VcAwningOrange };
            for (int i = 0; i < 4; i++)
            {
                float kz = hallCz - kioskD * 0.38f + i * (kioskD * 0.25f);
                Color32 aw = awnings[i % awnings.Length];
                mesh.AddBox(new Vector3(leftX + 3.1f, 2.8f, kz), new Vector3(1.2f, 0.28f, 3.0f), aw, aw, topSurface: BuildingSurface.Roof);
                mesh.AddBox(new Vector3(rightX - 3.1f, 2.8f, kz), new Vector3(1.2f, 0.28f, 3.0f), aw, aw, topSurface: BuildingSurface.Roof);
            }
            // Agricultural produce crates in rear unloading yard.
            float crateZ = -depth * 0.34f;
            for (int c = 0; c < 4; c++)
                mesh.AddBox(new Vector3(width * 0.12f + c * 2.4f, 0.65f, crateZ), new Vector3(1.7f, 1.3f, 1.5f),
                    VcAwningOrange, VcWallOchre, wallSurface: BuildingSurface.Panel);
        }

        // 2. Siêu thị & Điện máy (48m x 32m)
        private static void BuildVnSupermarket(MeshBuilder mesh, float width, float depth, float height, bool detail)
        {
            float halfW = width * 0.5f;
            float boxW = width * 0.78f;
            float boxD = depth * 0.44f;
            float boxCz = -depth * 0.04f;
            float boxH = Math.Max(9.0f, height * 0.82f);

            // Main clean modern retail box.
            mesh.AddBox(new Vector3(0f, boxH * 0.5f, boxCz), new Vector3(boxW, boxH, boxD),
                VcWallWhite, VcConcrete, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);

            // Bold blue & red brand fascia crown + glowing storefront sign.
            float frontZ = boxCz + boxD * 0.5f;
            mesh.AddBox(new Vector3(0f, boxH - 1.1f, frontZ + 0.18f), new Vector3(boxW + 0.4f, 2.2f, 0.45f),
                VcSupermarketBlue, VcSupermarketBlue, wallSurface: BuildingSurface.Panel);
            mesh.AddBox(new Vector3(0f, boxH + 1.1f, frontZ + 0.25f), new Vector3(boxW * 0.54f, 2.3f, 0.65f),
                VcLedRed, VcSupermarketRed, wallSurface: BuildingSurface.Panel);

            // Full-width glass storefront facade.
            mesh.AddBox(new Vector3(0f, boxH * 0.38f, frontZ + 0.12f), new Vector3(boxW * 0.82f, boxH * 0.66f, 0.28f),
                VcGlassBlue, VcSlateDark, wallSurface: BuildingSurface.Glazing);

            // Wide cantilevered entrance canopy.
            mesh.AddBox(new Vector3(0f, 4.2f, frontZ + 2.4f), new Vector3(boxW * 0.72f, 0.55f, 4.6f),
                VcSupermarketBlue, VcWallWhite, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);

            // Front-left motorbike parking shed.
            AddSimpleMotorbikeShed(mesh, -halfW + 8.6f, depth * 0.33f, 9.0f, 5.8f, VcSupermarketBlue, detail);

            if (!detail) return;
            // Canopy columns & rooftop HVAC units.
            for (int i = -2; i <= 2; i++)
            {
                float px = i * (boxW * 0.16f);
                mesh.AddBox(new Vector3(px, 2.0f, frontZ + 4.2f), new Vector3(0.36f, 4.0f, 0.36f), VcSlateDark, VcSlateDark);
            }
            for (int i = 0; i < 3; i++)
                mesh.AddBox(new Vector3(-8f + i * 8f, boxH + 0.85f, boxCz - 1.5f), new Vector3(3.4f, 1.7f, 2.8f),
                    VcConcrete, VcSlateDark, wallSurface: BuildingSurface.Panel);
        }

        // 3. Khu Shophouse thương mại (64m x 32m) — 8 neoclassical 4-5 storey shophouses
        private static void BuildVnShophouseRow(MeshBuilder mesh, float width, float depth, float height, bool detail)
        {
            const int units = 8;
            float totalRowW = width - 4.0f;
            float unitW = totalRowW / units;
            float unitD = depth * 0.38f;
            float rowCz = -depth * 0.04f;
            float frontZ = rowCz + unitD * 0.5f;

            // Wide stone promenade & front landscaped planter strip.
            mesh.AddFlatQuad(-width * 0.48f, frontZ, width * 0.48f, depth * 0.22f, 0.068f, VcPaveStone);

            Color32[] facades = { VcWallCream, VcWallWhite, VcWallOchre };
            Color32[] awnings = { VcAwningBlue, VcAwningRed, VcAwningOrange, VcMarketRoofGreen };

            for (int i = 0; i < units; i++)
            {
                float cx = -totalRowW * 0.5f + (i + 0.5f) * unitW;
                float unitH = (i % 3 == 1 ? 18.2f : 15.6f);
                Color32 wall = facades[i % facades.Length];
                Color32 awning = awnings[i % awnings.Length];

                // Main neoclassical shophouse body.
                mesh.AddBox(new Vector3(cx, unitH * 0.5f, rowCz), new Vector3(unitW - 0.16f, unitH, unitD),
                    wall, VcSlateDark, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);

                // Classical mansard roof crown.
                mesh.AddBox(new Vector3(cx, unitH + 1.05f, rowCz), new Vector3(unitW - 0.6f, 2.1f, unitD - 0.8f),
                    VcSlateDark, VcSlateDark, wallSurface: BuildingSurface.Roof, topSurface: BuildingSurface.Roof);

                // Ground-floor glass shopfront & commercial awning.
                mesh.AddBox(new Vector3(cx, 2.1f, frontZ + 0.1f), new Vector3(unitW - 1.1f, 3.8f, 0.26f),
                    VcGlassBlue, VcSlateDark, wallSurface: BuildingSurface.Glazing);
                mesh.AddBox(new Vector3(cx, 4.15f, frontZ + 0.95f), new Vector3(unitW - 0.4f, 0.32f, 1.8f),
                    awning, awning, topSurface: BuildingSurface.Roof);

                if (!detail) continue;

                // Upper floor windows + wrought-iron balconies (floors 2-4).
                int upperFloors = i % 3 == 1 ? 4 : 3;
                for (int f = 1; f <= upperFloors; f++)
                {
                    float fy = 4.4f + (f - 1) * 3.3f;
                    mesh.AddBox(new Vector3(cx, fy + 1.4f, frontZ + 0.08f), new Vector3(unitW * 0.56f, 1.9f, 0.2f),
                        VcGlassBlue, VcSlateDark, wallSurface: BuildingSurface.Glazing);
                    // Wrought-iron balcony slab & dark iron rail.
                    mesh.AddBox(new Vector3(cx, fy + 0.22f, frontZ + 0.52f), new Vector3(unitW * 0.64f, 0.22f, 0.95f),
                        VcWallWhite, VcWallWhite);
                    mesh.AddBox(new Vector3(cx, fy + 0.72f, frontZ + 0.94f), new Vector3(unitW * 0.64f, 0.78f, 0.12f),
                        VcSlateDark, VcSlateDark);
                }

                // Ornamental street tree & planter along the stone promenade.
                if (i % 2 == 0)
                    AddCommercialTree(mesh, cx, frontZ + 2.6f, 3.8f);
            }
        }

        private static void BuildVnShoppingPlaza(MeshBuilder mesh, float width, float depth, float height, bool detail)
        {
            float podiumW = width * 0.76f, podiumD = depth * 0.46f, cz = -depth * 0.04f;
            float roof = height - 2.60f, front = cz + podiumD * .5f;
            const float lobby = 4.18f;

            AddVcLobby(mesh, podiumW, podiumD, cz, lobby, 21f, 4.4f, VcChampagne, detail);
            AddVcCurtainVolume(mesh, new Vector3(0, lobby, cz), podiumW, podiumD, roof - lobby, 5,
                VcGlassBlue, VcChampagne, detail);
            AddVcParapet(mesh, 0, cz, roof, podiumW, podiumD, VcConcrete, detail);

            float atriumW = podiumW * .43f, atriumD = podiumD * .49f;
            mesh.AddBox(new Vector3(0, roof + .38f, cz), new Vector3(atriumW, .76f, atriumD),
                VcChampagne, VcSlateDark, wallSurface: BuildingSurface.Panel);
            mesh.AddGableRoof(new Vector3(0, roof + .76f, cz), atriumW, atriumD, 1.64f, .12f,
                VcGlassDeep, VcGlassBlue, BuildingSurface.Glazing);
            mesh.AddBox(new Vector3(0, roof + 2.39f, cz), new Vector3(atriumW + .26f, .16f, .18f),
                VcSlateDark, VcConcrete, wallSurface: BuildingSurface.Panel);

            AddVcSign(mesh, -podiumW * .24f, lobby + 4.8f, front, 11.6f, 2.7f, VcChampagne, detail);
            AddVcSign(mesh, 0, roof - .75f, front, 14f, .82f, VcWallCream, detail);
            if (detail)
            {
                AddVcMechanicalPlant(mesh, podiumW * .33f, roof, cz - podiumD * .17f, 2, true);
                AddVcForecourt(mesh, width, depth, front, podiumW * .43f, centeredParking: false);
            }
        }

        private static void BuildVnMegaMall(MeshBuilder mesh, float width, float depth, float height, bool detail)
        {
            float mallW = width * .84f, mallD = depth * .42f, cz = -depth * .06f;
            float roof = height - .74f, front = cz + mallD * .5f;
            const float lobby = 4.25f;

            AddVcLobby(mesh, mallW, mallD, cz, lobby, 25f, 3.8f, VcMarketRoofDark, detail);
            float atriumW = mallW * .33f, atriumD = mallD * .55f;
            float wingW = (mallW - atriumW) * .5f, wingH = roof - lobby - 2.30f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float wingX = sign * (atriumW + wingW) * .5f;
                mesh.AddBox(new Vector3(wingX, lobby + wingH * .5f, cz - .145f), new Vector3(wingW, wingH, mallD - .29f),
                    VcWallWhite, VcConcrete, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
                AddVcParapet(mesh, wingX, cz, lobby + wingH, wingW, mallD, VcWallCream, detail);
                AddVcRibbonFacade(mesh, wingX, front, wingW, lobby, wingH, detail);
            }

            float atriumZ = front - atriumD * .5f + .34f;
            AddVcCurtainVolume(mesh, new Vector3(0, lobby, atriumZ), atriumW, atriumD, roof - lobby, 4,
                VcGlassBlue, VcSlateDark, detail);
            // A lower service volume steps down behind the public atrium.
            float rearD = mallD - atriumD;
            mesh.AddBox(new Vector3(0, lobby + wingH * .5f, cz - atriumD * .5f),
                new Vector3(atriumW, wingH, rearD), VcWallCream, VcConcrete,
                wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            AddVcParapet(mesh, 0, atriumZ, roof, atriumW, atriumD, VcSlateDark, detail);
            AddVcSign(mesh, 0, roof - .68f, front + .34f, 14f, .90f, VcWallCream, detail);

            AddSimpleMotorbikeShed(mesh, width * .36f, depth * .30f, width * .18f, depth * .24f, VcSlateDark, detail);
            if (detail)
            {
                AddVcMechanicalPlant(mesh, -mallW * .30f, lobby + wingH, cz - mallD * .22f, 3, true);
                AddVcMechanicalPlant(mesh, mallW * .30f, lobby + wingH, cz - mallD * .22f, 3, false);
                for (int i = 0; i < 4; i++)
                    AddSolarPanel(mesh, new Vector3(mallW * .22f + i * 2.65f, lobby + wingH + .05f, cz + mallD * .20f),
                        2.35f, 1.70f, .38f);
                AddVcForecourt(mesh, width, depth, front, mallW * .44f, centeredParking: true);
            }
        }

        private static void BuildVnGradeATower(MeshBuilder mesh, float width, float depth, float height, bool detail)
        {
            float podiumW = width * .74f, podiumD = depth * .44f, cz = -depth * .05f;
            float front = cz + podiumD * .5f;
            const float lobby = 4.24f, podiumRoof = 16f;
            AddVcLobby(mesh, podiumW, podiumD, cz, lobby, 16f, 4.2f, VcChampagne, detail);
            AddVcCurtainVolume(mesh, new Vector3(0, lobby, cz), podiumW, podiumD, podiumRoof - lobby, 4,
                VcGlassBlue, VcWallCream, detail);
            AddVcParapet(mesh, 0, cz, podiumRoof, podiumW, podiumD, VcWallCream, detail);

            float towerW = width * .38f, towerD = depth * .30f;
            float roof = Math.Max(56f, height), shaftH = roof - podiumRoof - 6.60f;
            float upperW = towerW - 3.20f, upperD = towerD - 2f;
            int floors = Mathf.RoundToInt(shaftH / 3.15f);
            AddVcCurtainVolume(mesh, new Vector3(0, podiumRoof, cz), towerW, towerD, shaftH, floors,
                VcGlassDeep, VcSlateDark, detail);
            AddVcParapet(mesh, 0, cz, podiumRoof + shaftH, towerW, towerD, VcSlateDark, detail);
            AddVcCurtainVolume(mesh, new Vector3(0, podiumRoof + shaftH, cz), upperW, upperD, 6.20f, 2,
                VcGlassBlue, VcChampagne, detail);
            AddVcParapet(mesh, 0, cz, roof - .40f, upperW, upperD, VcSlateDark, detail);

            var crown = new VcFacade(0, cz, upperW, upperD, 0);
            crown.Face(mesh, -upperW * .5f, upperW * .5f, roof - .68f, roof - .56f, .08f, VcLedWarm, VcLedWarm);
            AddVcHelipad(mesh, cz, roof, Math.Min(towerW, towerD) * .66f, detail);

            // Keep the existing roundabout and fountain position clear of the street gate.
            float roundX = -width * .14f, roundZ = depth * .30f;
            mesh.AddFlatQuad(roundX - 9f, roundZ - 6.5f, roundX + 9f, roundZ + 6.5f, .064f, VcAsphalt);
            mesh.AddCylinder(new Vector3(roundX, .08f, roundZ), 2.58f, 2.45f, .52f, detail ? 14 : 8,
                VcWallCream, true, VcWaterBlue);
            if (!detail) return;
            mesh.AddCylinder(new Vector3(roundX, .60f, roundZ), .32f, .23f, .34f, 7, VcSlateDark, true, VcConcrete);
            AddVcMechanicalPlant(mesh, podiumW * .34f, podiumRoof, cz - podiumD * .18f, 2, true);
            AddVcMechanicalPlant(mesh, -upperW * .35f, roof - .4f, cz - upperD * .31f, 1, false);
            AddVcForecourt(mesh, width, depth, front, podiumW * .45f, centeredParking: false);
        }

        // A glass volume anchors its tessellated facade to a solid core, with a distinct wall plane for the pane
        // and continuously modeled projections for the sill, mullions and floor edges.
        private static void AddVcCurtainVolume(MeshBuilder mesh, Vector3 foot, float width, float depth,
            float height, int floors, Color32 glass, Color32 cladding, bool detail)
        {
            mesh.AddBox(foot + Vector3.up * (height * .5f), new Vector3(width - .56f, height, depth - .56f),
                Darken(cladding, .68f), VcConcrete, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
            for (int side = 0; side < 4; side++)
            {
                var face = new VcFacade(foot.x, foot.z, width, depth, side);
                int bays = Math.Clamp(Mathf.RoundToInt(face.Span / 3.25f), 3, 13);
                AddVcCurtainGrid(mesh, face, foot.y, height, floors, bays, glass, cladding, detail);
            }
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    mesh.AddBox(foot + new Vector3(x * (width * .5f - .13f), height * .5f, z * (depth * .5f - .13f)),
                        new Vector3(.32f, height, .32f), VcSlateDark, cladding, wallSurface: BuildingSurface.Panel);
        }

        private static void AddVcCurtainGrid(MeshBuilder mesh, VcFacade face, float y, float height,
            int floors, int bays, Color32 glass, Color32 cladding, bool detail)
        {
            // Distant meshes keep floor rhythm and glass variety without the full close-up grid.
            int rows = detail ? floors : Math.Min(floors, 5);
            int cols = detail ? bays : Math.Min(bays, 4);
            float stepX = face.Span / cols, stepY = height / rows;
            float left = -face.Span * .5f, right = face.Span * .5f;
            float mullion = detail ? .095f : .16f;
            float floorBand = detail ? .24f : .42f;

            for (int row = 0; row < rows; row++)
            {
                float floor = y + row * stepY;
                face.Face(mesh, left, right, floor, floor + floorBand, -.17f, Darken(cladding, .68f), cladding,
                    BuildingSurface.Panel);
                for (int col = 0; col < cols; col++)
                {
                    float x = left + stepX * col;
                    int tint = (row * 13 + col * 7 + face.Index * 3) % 6;
                    Color32 pane = tint >= 3 ? glass : Darken(glass, .82f + tint * .05f);
                    face.Face(mesh, x + mullion * .5f, x + stepX - mullion * .5f, floor + floorBand,
                        floor + stepY, -.17f, pane, Darken(pane, .81f), BuildingSurface.Glazing);
                }

                if (detail)
                    face.Bar(mesh, 0f, floor + floorBand - .08f, -.05f, face.Span, .11f, .35f, cladding);
            }

            for (int col = 0; col <= cols; col++)
            {
                float x = left + stepX * col;
                if (detail)
                    face.Bar(mesh, x, y + height * .5f, -.07f, mullion, height, .28f, VcSlateDark);
                else
                    face.Face(mesh, x - mullion * .5f, x + mullion * .5f, y, y + height, -.10f,
                        VcSlateDark, VcSlateDark, BuildingSurface.Panel);
            }
        }

        private static void AddVcLobby(MeshBuilder mesh, float width, float depth, float cz, float height,
            float canopyW, float projection, Color32 accent, bool detail)
        {
            float front = cz + depth * .5f;
            mesh.AddBox(new Vector3(0, .23f, cz), new Vector3(width, .46f, depth), VcStoneBase, VcPaveStone,
                wallSurface: BuildingSurface.Masonry);
            // Set the core 32 cm behind the glazing datum. Exterior columns carry the overhanging slab.
            mesh.AddBox(new Vector3(0, height * .5f, cz - .22f), new Vector3(width - .36f, height, depth - .20f),
                VcWallCream, VcConcrete, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            var face = new VcFacade(0, cz, width, depth, 0);
            AddVcCurtainGrid(mesh, face, .46f, height - .46f, 1,
                Mathf.Clamp(Mathf.RoundToInt(width / 3.65f), 3, 13), VcGlassBlue, accent, detail);
            mesh.AddBox(new Vector3(0, height - .12f, front + projection * .48f), new Vector3(canopyW, .30f, projection),
                VcSlateDark, accent, bottom: true, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
            mesh.AddBox(new Vector3(0, height - .31f, front + projection * .48f),
                new Vector3(canopyW * .98f, .08f, projection * .98f), VcStoneBase, VcStoneBase, bottom: true);
            mesh.AddBox(new Vector3(0, .10f, front + .56f), new Vector3(canopyW, .20f, 1.12f),
                VcStoneBase, VcPaveStone, wallSurface: BuildingSurface.Masonry);
            for (int sign = -1; sign <= 1; sign += 2)
                mesh.AddBox(new Vector3(sign * canopyW * .41f, height * .46f, front - .02f),
                    new Vector3(.52f, height * .92f, .62f), VcStoneBase, VcChampagne, wallSurface: BuildingSurface.Masonry);
            if (detail)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                    mesh.AddBox(new Vector3(sign * canopyW * .32f, height - .38f, front + projection * .70f),
                        new Vector3(canopyW * .11f, .05f, .11f), VcLedWarm, VcSlateDark, bottom: true);
            }
        }

        private static void AddVcParapet(MeshBuilder mesh, float x, float z, float y,
            float width, float depth, Color32 color, bool detail)
        {
            const float h = .62f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float px = x + sign * (width * .5f - .20f), pz = z + sign * (depth * .5f - .20f);
                mesh.AddBox(new Vector3(x, y + h * .5f - .03f, pz), new Vector3(width, h, .28f),
                    Darken(color, .83f), color, wallSurface: BuildingSurface.Masonry);
                mesh.AddBox(new Vector3(px, y + h * .5f - .03f, z), new Vector3(.28f, h, depth - .43f),
                    Darken(color, .83f), color, wallSurface: BuildingSurface.Masonry);
                if (!detail) continue;
                mesh.AddBox(new Vector3(x, y + h, pz), new Vector3(width + .08f, .12f, .43f),
                    VcConcrete, VcPaveStone, wallSurface: BuildingSurface.Panel);
                mesh.AddBox(new Vector3(px, y + h, z), new Vector3(.43f, .12f, depth - .40f),
                    VcConcrete, VcPaveStone, wallSurface: BuildingSurface.Panel);
            }
        }

        private static void AddVcRibbonFacade(MeshBuilder mesh, float x, float front, float width,
            float baseY, float height, bool detail)
        {
            var face = new VcFacade(x, front, width, 0f, 0);
            AddVcCurtainGrid(mesh, face, baseY + height * .48f, 2.9f, 1,
                Mathf.RoundToInt(width / 4f), VcGlassBlue, VcWallWhite, detail);
            int bays = detail ? 7 : 3;
            for (int i = 0; i < bays; i++)
            {
                float px = width * ((i + .5f) / bays - .5f);
                face.Bar(mesh, px, baseY + height * .32f, .38f, detail ? .26f : .42f,
                    height * .62f, .68f, i % 3 == 0 ? VcChampagne : VcConcrete);
            }
        }

        private static void AddVcSign(MeshBuilder mesh, float x, float y, float z, float width, float height,
            Color32 highlight, bool detail)
        {
            mesh.AddBox(new Vector3(x, y, z + .10f), new Vector3(width, height, .24f),
                VcSlateDark, VcSlateDark, wallSurface: BuildingSurface.Panel);
            var fascia = new VcFacade(x, z + .22f, width, 0f, 0);
            fascia.Face(mesh, -width * .46f, width * .46f, y - height * .27f, y + height * .29f, .015f,
                Darken(highlight, .64f), highlight, BuildingSurface.Panel);
            if (detail)
                fascia.Face(mesh, -width * .46f, width * .46f, y - height * .31f, y - height * .24f,
                    .025f, VcLedWarm, VcLedWarm, BuildingSurface.Panel);
        }

        private static void AddVcMechanicalPlant(MeshBuilder mesh, float x, float roof, float z, int units, bool access)
        {
            for (int i = 0; i < units; i++)
            {
                float px = x + (i - (units - 1) * .5f) * 2.95f;
                mesh.AddBox(new Vector3(px, roof + .15f, z), new Vector3(2.66f, .30f, 1.80f),
                    VcStoneBase, VcConcrete, wallSurface: BuildingSurface.Masonry);
                mesh.AddBox(new Vector3(px, roof + .75f, z), new Vector3(2.44f, 1.02f, 1.64f),
                    VcConcrete, VcPaveStone, wallSurface: BuildingSurface.Panel);
                mesh.AddCylinder(new Vector3(px, roof + 1.26f, z), .53f, .53f, .08f, 8,
                    VcSlateDark, true, VcSlateDark);
                mesh.AddBox(new Vector3(px, roof + 1.35f, z), new Vector3(.78f, .025f, .11f),
                    VcConcrete, VcConcrete);
                mesh.AddBox(new Vector3(px, roof + .46f, z + .99f), new Vector3(.67f, .38f, .64f),
                    VcSlateDark, VcConcrete, wallSurface: BuildingSurface.Panel);
            }
            if (!access) return;
            mesh.AddBox(new Vector3(x, roof + 1.18f, z - 2.0f), new Vector3(2.3f, 2.36f, 1.65f),
                VcWallCream, VcConcrete, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            var accessFace = new VcFacade(x, z - 2.0f, 2.3f, 1.65f, 1);
            accessFace.Face(mesh, -.51f, .51f, roof + .04f, roof + 2.06f, .018f,
                VcSlateDark, VcSlateDark, BuildingSurface.Panel);
        }

        private static void AddVcHelipad(MeshBuilder mesh, float cz, float roof, float size, bool detail)
        {
            float h = size * .5f;
            mesh.AddBox(new Vector3(0, roof - .17f, cz), new Vector3(size, .48f, size),
                VcSlateDark, VcHelipadDeck, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
            float mark = roof + .084f, radius = h * .80f;
            int segments = detail ? 20 : 12;
            for (int i = 0; i < segments; i++)
            {
                float a = i * (2f * Mathf.PI / segments), b = (i + 1) * (2f * Mathf.PI / segments);
                Vector3 center = new Vector3(0, mark, cz);
                Vector3 p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Vector3 q = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b));
                mesh.AddQuad(center + p * radius, center + q * radius, center + q * (radius - .34f),
                    center + p * (radius - .34f), Vector3.up, VcPaintWhite);
            }
            float r = size * .20f;
            mesh.AddFlatQuad(-r, cz - r, -r + .56f, cz + r, mark, VcPaintWhite);
            mesh.AddFlatQuad(r - .56f, cz - r, r, cz + r, mark, VcPaintWhite);
            mesh.AddFlatQuad(-r + .56f, cz - .28f, r - .56f, cz + .28f, mark, VcPaintWhite);
            if (!detail) return;
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    mesh.AddBox(new Vector3(x * (h - .24f), roof + .16f, cz + z * (h - .24f)),
                        new Vector3(.20f, .18f, .20f), VcLedWarm, VcLedWarm, wallSurface: BuildingSurface.Panel);
        }

        private static void AddVcForecourt(MeshBuilder mesh, float width, float depth, float front, float planterX,
            bool centeredParking)
        {
            float forecourtBack = front + .40f;
            float forecourtFront = Math.Max(forecourtBack, depth * (centeredParking ? .16f : .21f));
            if (forecourtFront > forecourtBack)
                mesh.AddFlatQuad(-planterX, forecourtBack, planterX, forecourtFront, .071f, VcPaveStone);
            float x = centeredParking ? width * .468f : -width * .37f;
            float z = depth * .462f;
            mesh.AddBox(new Vector3(x, .21f, z), new Vector3(2.6f, .42f, 1.65f),
                VcStoneBase, VcGrass, wallSurface: BuildingSurface.Masonry);
            AddCommercialTree(mesh, x, z, 4.5f, .42f);
        }

        private readonly struct VcFacade
        {
            private readonly Vector3 _origin, _along, _outward;
            internal readonly float Span;
            internal readonly int Index;

            internal VcFacade(float x, float z, float width, float depth, int side)
            {
                Index = side;
                bool alongX = side < 2;
                _outward = side switch { 0 => Vector3.forward, 1 => Vector3.back, 2 => Vector3.right, _ => Vector3.left };
                _along = alongX ? Vector3.right : Vector3.forward;
                Span = alongX ? width : depth;
                _origin = new Vector3(x, 0, z) + _outward * ((alongX ? depth : width) * .5f);
            }

            internal void Face(MeshBuilder mesh, float left, float right, float bottom, float top, float offset,
                Color32 lower, Color32 upper, BuildingSurface surface = BuildingSurface.Panel)
            {
                Vector3 basePoint = _origin + _outward * offset;
                Vector3 a = basePoint + _along * left, b = basePoint + _along * right;
                mesh.AddQuadColors(a + Vector3.up * bottom, b + Vector3.up * bottom, b + Vector3.up * top,
                    a + Vector3.up * top, lower, lower, upper, upper, _outward, surface);
            }

            internal void Bar(MeshBuilder mesh, float u, float y, float offset, float width, float height,
                float projection, Color32 color)
            {
                Vector3 center = _origin + _along * u + Vector3.up * y + _outward * offset;
                Vector3 size = Index < 2 ? new Vector3(width, height, projection) : new Vector3(projection, height, width);
                mesh.AddBox(center, size, Darken(color, .82f), color, wallSurface: BuildingSurface.Panel);
            }
        }

        private static void AddSimpleMotorbikeShed(MeshBuilder mesh, float cx, float cz, float w, float d,
            Color32 roofColor, bool detail)
        {
            mesh.AddFlatQuad(cx - w * 0.5f, cz - d * 0.5f, cx + w * 0.5f, cz + d * 0.5f, 0.066f, VcConcrete);
            mesh.AddBox(new Vector3(cx, 2.75f, cz), new Vector3(w, 0.24f, d),
                VcSlateDark, roofColor, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
            if (!detail) return;
            int posts = Math.Max(2, (int)(w / 4.5f) + 1);
            for (int i = 0; i < posts; i++)
            {
                float px = cx - w * 0.45f + (posts > 1 ? i * (w * 0.9f) / (posts - 1) : 0f);
                mesh.AddBox(new Vector3(px, 1.38f, cz - d * 0.42f), new Vector3(0.22f, 2.7f, 0.22f), VcSlateDark, VcSlateDark);
                mesh.AddBox(new Vector3(px, 1.38f, cz + d * 0.42f), new Vector3(0.22f, 2.7f, 0.22f), VcSlateDark, VcSlateDark);
            }
        }

        private static void AddCommercialTree(MeshBuilder mesh, float x, float z, float h, float y = .04f)
        {
            mesh.AddCylinder(new Vector3(x, y, z), .20f, .12f, h * .62f, 5, VcTreeTrunk, true, VcTreeTrunk);
            mesh.AddCylinder(new Vector3(x, y + h * .45f, z), .62f, 1.42f, h * .23f, 7,
                Darken(VcTreeCrown, .85f), false, VcTreeCrown);
            mesh.AddCylinder(new Vector3(x, y + h * .68f, z), 1.42f, .34f, h * .30f, 7,
                VcTreeCrown, true, VcGrass);
        }
    }
}
