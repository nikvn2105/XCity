using System;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 VcPaveStone = new Color32(194, 190, 182, 255);
        private static readonly Color32 VcConcrete = new Color32(174, 176, 172, 255);
        private static readonly Color32 VcAsphalt = new Color32(82, 87, 94, 255);
        private static readonly Color32 VcPaintWhite = new Color32(238, 240, 236, 255);
        private static readonly Color32 VcPaintYellow = new Color32(238, 194, 68, 255);
        private static readonly Color32 VcGrass = new Color32(82, 142, 74, 255);
        private static readonly Color32 VcTreeCrown = new Color32(58, 118, 56, 255);
        private static readonly Color32 VcTreeTrunk = new Color32(104, 78, 54, 255);
        private static readonly Color32 VcMarketRoofGreen = new Color32(42, 128, 96, 255);
        private static readonly Color32 VcMarketRoofDark = new Color32(34, 98, 76, 255);
        private static readonly Color32 VcMarketWall = new Color32(228, 222, 206, 255);
        private static readonly Color32 VcAwningRed = new Color32(196, 58, 52, 255);
        private static readonly Color32 VcAwningBlue = new Color32(46, 108, 168, 255);
        private static readonly Color32 VcAwningOrange = new Color32(218, 128, 42, 255);
        private static readonly Color32 VcGlassBlue = new Color32(62, 126, 166, 255);
        private static readonly Color32 VcGlassDeep = new Color32(42, 86, 124, 255);
        private static readonly Color32 VcWallWhite = new Color32(234, 234, 230, 255);
        private static readonly Color32 VcWallCream = new Color32(236, 226, 204, 255);
        private static readonly Color32 VcWallOchre = new Color32(224, 204, 164, 255);
        private static readonly Color32 VcSlateDark = new Color32(54, 62, 72, 255);
        private static readonly Color32 VcChampagne = new Color32(198, 178, 142, 255);
        private static readonly Color32 VcAeonMagenta = new Color32(168, 44, 116, 255);
        private static readonly Color32 VcSupermarketBlue = new Color32(32, 92, 168, 255);
        private static readonly Color32 VcSupermarketRed = new Color32(208, 48, 44, 255);
        private static readonly Color32 VcWaterBlue = new Color32(66, 158, 198, 255);
        // Alpha = 0 triggers night-emissive glow in XCityVertexColor.shader.
        private static readonly Color32 VcLedCyan = new Color32(64, 206, 255, 0);
        private static readonly Color32 VcLedWarm = new Color32(255, 204, 88, 0);
        private static readonly Color32 VcLedMagenta = new Color32(246, 86, 168, 0);
        private static readonly Color32 VcLedRed = new Color32(244, 72, 62, 0);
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

        // 4. Trung tâm Thương mại (Vincom/Lotte) (96m x 64m)
        private static void BuildVnShoppingPlaza(MeshBuilder mesh, float width, float depth, float height, bool detail)
        {
            float podiumW = width * 0.76f;
            float podiumD = depth * 0.46f;
            float podiumCz = -depth * 0.04f;
            float podiumH = Math.Max(20.0f, height * 0.88f);
            float frontZ = podiumCz + podiumD * 0.5f;

            // 4-5 storey glass & champagne-clad commercial podium.
            mesh.AddBox(new Vector3(0f, podiumH * 0.5f, podiumCz), new Vector3(podiumW, podiumH, podiumD),
                VcGlassBlue, VcConcrete, wallSurface: BuildingSurface.Glazing, topSurface: BuildingSurface.Roof);

            // Architectural horizontal floor bands & vertical champagne fins.
            for (int f = 1; f <= 4; f++)
            {
                float fy = f * (podiumH / 5f);
                mesh.AddBox(new Vector3(0f, fy, podiumCz), new Vector3(podiumW + 0.5f, 0.55f, podiumD + 0.5f),
                    VcChampagne, VcWallWhite, wallSurface: BuildingSurface.Panel);
            }
            // Rooftop glass atrium skylight.
            mesh.AddBox(new Vector3(0f, podiumH + 1.6f, podiumCz), new Vector3(podiumW * 0.42f, 3.2f, podiumD * 0.46f),
                VcGlassBlue, VcGlassDeep, wallSurface: BuildingSurface.Glazing, topSurface: BuildingSurface.Roof);

            // Night-glowing giant LED facade billboard (alpha = 0 emissive).
            mesh.AddBox(new Vector3(-podiumW * 0.24f, podiumH * 0.62f, frontZ + 0.45f), new Vector3(18.0f, 8.2f, 0.45f),
                VcLedCyan, VcSlateDark, wallSurface: BuildingSurface.Panel);
            mesh.AddBox(new Vector3(podiumW * 0.24f, podiumH * 0.62f, frontZ + 0.45f), new Vector3(14.0f, 6.4f, 0.45f),
                VcLedWarm, VcSlateDark, wallSurface: BuildingSurface.Panel);
            // Rooftop glowing plaza brand crest.
            mesh.AddBox(new Vector3(0f, podiumH + 1.8f, frontZ + 0.2f), new Vector3(20.0f, 2.8f, 0.6f),
                VcLedRed, VcAwningRed, wallSurface: BuildingSurface.Panel);

            // Grand drop-off porte-cochere canopy in front of main entrance.
            mesh.AddBox(new Vector3(0f, 5.2f, frontZ + 4.2f), new Vector3(22.0f, 0.85f, 7.8f),
                VcChampagne, VcWallWhite, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
            mesh.AddFlatQuad(-16.0f, frontZ + 1.0f, 16.0f, depth * 0.22f, 0.064f, VcAsphalt);

            // Sloped basement parking ramp portal on left side.
            float rampX = -podiumW * 0.46f;
            float rampZ = frontZ + 4.8f;
            mesh.AddBox(new Vector3(rampX, 1.9f, rampZ), new Vector3(6.8f, 3.8f, 10.5f),
                VcSlateDark, VcChampagne, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
            mesh.AddFlatQuad(rampX - 2.6f, rampZ + 5.2f, rampX + 2.6f, rampZ + 9.2f, 0.068f, VcAsphalt);

            if (!detail) return;
            // Drop-off pillars & decorative trees.
            for (int i = -1; i <= 1; i += 2)
                mesh.AddBox(new Vector3(i * 9.2f, 2.5f, frontZ + 7.2f), new Vector3(0.75f, 5.0f, 0.75f), VcWallWhite, VcWallWhite);
            for (int i = 0; i < 4; i++)
                AddCommercialTree(mesh, -width * 0.42f + i * 8.5f, depth * 0.46f - 1.4f, 4.4f);
        }

        // 5. Đại siêu thị (Aeon Mall / GO!) (128m x 80m)
        private static void BuildVnMegaMall(MeshBuilder mesh, float width, float depth, float height, bool detail)
        {
            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;

            // Green perimeter landscaping belt surrounding the mega-mall compound.
            mesh.AddFlatQuad(-halfW + 0.4f, halfD - 2.6f, halfW - 0.4f, halfD - 0.4f, 0.052f, VcGrass);
            mesh.AddFlatQuad(halfW - 2.8f, -halfD + 0.4f, halfW - 0.4f, halfD - 0.4f, 0.052f, VcGrass);
            mesh.AddFlatQuad(-halfW + 0.4f, -halfD + 0.4f, halfW - 0.4f, -halfD + 2.4f, 0.052f, VcGrass);

            // Massive 3-storey hypermarket / mega-mall main volume.
            float mallW = width * 0.84f;
            float mallD = depth * 0.42f;
            float mallCz = -depth * 0.06f;
            float mallH = Math.Max(16.5f, height * 0.88f);
            float frontZ = mallCz + mallD * 0.5f;

            mesh.AddBox(new Vector3(0f, mallH * 0.5f, mallCz), new Vector3(mallW, mallH, mallD),
                VcWallWhite, VcConcrete, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);

            // Signature Aeon/GO magenta-and-glass front entrance atrium & glowing signage.
            mesh.AddBox(new Vector3(0f, mallH * 0.52f, frontZ + 0.4f), new Vector3(mallW * 0.34f, mallH * 0.96f, 1.4f),
                VcGlassBlue, VcAeonMagenta, wallSurface: BuildingSurface.Glazing, topSurface: BuildingSurface.Roof);
            mesh.AddBox(new Vector3(0f, mallH + 1.8f, frontZ + 0.5f), new Vector3(26.0f, 3.2f, 0.8f),
                VcLedMagenta, VcAeonMagenta, wallSurface: BuildingSurface.Panel);
            // Left & right secondary entrance canopies.
            mesh.AddBox(new Vector3(-mallW * 0.32f, 4.5f, frontZ + 2.6f), new Vector3(18.0f, 0.7f, 4.8f),
                VcAeonMagenta, VcWallWhite, topSurface: BuildingSurface.Roof);
            mesh.AddBox(new Vector3(mallW * 0.32f, 4.5f, frontZ + 2.6f), new Vector3(18.0f, 0.7f, 4.8f),
                VcAeonMagenta, VcWallWhite, topSurface: BuildingSurface.Roof);

            // Giant covered motorbike parking pavilion on front-right.
            AddSimpleMotorbikeShed(mesh, width * 0.36f, depth * 0.30f, width * 0.18f, depth * 0.24f, VcSlateDark, detail);

            if (!detail) return;
            // Perimeter trees along green belt.
            for (int i = 0; i < 8; i++)
            {
                float tx = -halfW + 8f + i * ((width - 16f) / 7f);
                AddCommercialTree(mesh, tx, halfD - 1.6f, 4.6f);
            }
            for (int i = 0; i < 5; i++)
            {
                float tz = -halfD + 8f + i * ((depth - 16f) / 4f);
                AddCommercialTree(mesh, halfW - 1.6f, tz, 4.6f);
            }
        }

        // 6. Tháp Văn phòng hạng A / Tổ hợp KS (80m x 64m)
        private static void BuildVnGradeATower(MeshBuilder mesh, float width, float depth, float height, bool detail)
        {
            float podiumW = width * 0.74f;
            float podiumD = depth * 0.44f;
            float podiumCz = -depth * 0.05f;
            float podiumH = 16.0f;
            float frontZ = podiumCz + podiumD * 0.5f;

            // 4-storey luxury commercial podium.
            mesh.AddBox(new Vector3(0f, podiumH * 0.5f, podiumCz), new Vector3(podiumW, podiumH, podiumD),
                VcWallCream, VcConcrete, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            mesh.AddBox(new Vector3(0f, podiumH * 0.5f, frontZ + 0.15f), new Vector3(podiumW * 0.86f, podiumH * 0.78f, 0.35f),
                VcGlassBlue, VcChampagne, wallSurface: BuildingSurface.Glazing);

            // Sleek 18-storey Grade-A glass curtain-wall tower rising above the podium.
            float towerW = width * 0.38f;
            float towerD = depth * 0.30f;
            float towerTotalH = Math.Max(56.0f, height);
            float shaftH = towerTotalH - podiumH;
            mesh.AddBox(new Vector3(0f, podiumH + shaftH * 0.5f, podiumCz), new Vector3(towerW, shaftH, towerD),
                VcGlassDeep, VcHelipadDeck, wallSurface: BuildingSurface.Glazing, topSurface: BuildingSurface.Roof);

            // Crown trim with night-glowing architectural accent strip.
            mesh.AddBox(new Vector3(0f, towerTotalH - 0.7f, podiumCz), new Vector3(towerW + 0.6f, 1.4f, towerD + 0.6f),
                VcLedWarm, VcChampagne, wallSurface: BuildingSurface.Panel);

            // Rooftop Helipad deck & bold "H" marking.
            float roofY = towerTotalH + 0.06f;
            float padSize = Math.Min(towerW, towerD) * 0.66f;
            mesh.AddFlatQuad(-padSize * 0.5f, podiumCz - padSize * 0.5f, padSize * 0.5f, podiumCz + padSize * 0.5f,
                roofY, VcHelipadDeck);
            // Yellow perimeter ring (4 sides) + white H.
            float r = padSize * 0.42f;
            mesh.AddFlatQuad(-r, podiumCz + r - 0.45f, r, podiumCz + r, roofY + 0.03f, VcPaintYellow);
            mesh.AddFlatQuad(-r, podiumCz - r, r, podiumCz - r + 0.45f, roofY + 0.03f, VcPaintYellow);
            mesh.AddFlatQuad(-r, podiumCz - r, -r + 0.45f, podiumCz + r, roofY + 0.03f, VcPaintYellow);
            mesh.AddFlatQuad(r - 0.45f, podiumCz - r, r, podiumCz + r, roofY + 0.03f, VcPaintYellow);
            // Letter "H"
            float hs = padSize * 0.24f;
            mesh.AddFlatQuad(-hs, podiumCz - hs, -hs + 0.65f, podiumCz + hs, roofY + 0.04f, VcPaintWhite);
            mesh.AddFlatQuad(hs - 0.65f, podiumCz - hs, hs, podiumCz + hs, roofY + 0.04f, VcPaintWhite);
            mesh.AddFlatQuad(-hs, podiumCz - 0.35f, hs, podiumCz + 0.35f, roofY + 0.04f, VcPaintWhite);

            // Front roundabout drop-off plaza with central fountain island.
            float roundCx = -width * 0.14f;
            float roundCz = depth * 0.30f;
            mesh.AddFlatQuad(roundCx - 9.0f, roundCz - 6.5f, roundCx + 9.0f, roundCz + 6.5f, 0.064f, VcAsphalt);
            mesh.AddBox(new Vector3(roundCx, 0.32f, roundCz), new Vector3(7.4f, 0.64f, 5.2f),
                VcWallCream, VcWaterBlue, wallSurface: BuildingSurface.Masonry);

            if (!detail) return;
            // Vertical structural mullions on the glass tower.
            for (int i = -2; i <= 2; i++)
            {
                float mx = i * (towerW * 0.22f);
                mesh.AddBox(new Vector3(mx, podiumH + shaftH * 0.5f, podiumCz + towerD * 0.5f + 0.12f),
                    new Vector3(0.45f, shaftH, 0.25f), VcChampagne, VcChampagne);
            }
            // Grand lobby canopy & landscaped trees.
            mesh.AddBox(new Vector3(0f, 4.8f, frontZ + 2.8f), new Vector3(16.0f, 0.7f, 5.4f),
                VcChampagne, VcWallWhite, topSurface: BuildingSurface.Roof);
            AddCommercialTree(mesh, roundCx - 11.5f, roundCz, 4.5f);
            AddCommercialTree(mesh, -width * 0.42f, depth * 0.42f, 4.5f);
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

        private static void AddCommercialTree(MeshBuilder mesh, float x, float z, float h)
        {
            mesh.AddBox(new Vector3(x, h * 0.22f, z), new Vector3(0.36f, h * 0.44f, 0.36f), VcTreeTrunk, VcTreeTrunk);
            mesh.AddBox(new Vector3(x, h * 0.66f, z), new Vector3(2.4f, h * 0.52f, 2.4f), VcTreeCrown, VcTreeCrown);
        }
    }
}
