using System;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 VnConcretePad = new Color32(162, 161, 154, 255);
        private static readonly Color32 VnRoadAsphalt = new Color32(83, 86, 87, 255);
        private static readonly Color32 VnParkingAsphalt = new Color32(75, 78, 80, 255);
        private static readonly Color32 VnPaintWhite = new Color32(216, 217, 208, 255);
        private static readonly Color32 VnPaintYellow = new Color32(197, 158, 70, 255);
        private static readonly Color32 VnFenceConcrete = new Color32(164, 164, 156, 255);
        private static readonly Color32 VnFenceSteel = new Color32(70, 76, 80, 255);
        private static readonly Color32 VnGrassBed = new Color32(101, 121, 83, 255);
        private static readonly Color32 VnTreeCrown = new Color32(72, 100, 65, 255);
        private static readonly Color32 VnTreeTrunk = new Color32(108, 82, 58, 255);
        private static readonly Color32 VnOfficeWhite = new Color32(202, 201, 191, 255);
        private static readonly Color32 VnOfficeBlueGlass = new Color32(49, 68, 79, 255);
        private static readonly Color32 VnOfficeAccent = new Color32(65, 83, 96, 255);
        private static readonly Color32 VnHallWallLight = new Color32(184, 189, 186, 255);
        private static readonly Color32 VnHallWallSteel = new Color32(157, 166, 167, 255);
        private static readonly Color32 VnRoofBlue = new Color32(72, 90, 105, 255);
        private static readonly Color32 VnRoofGreen = new Color32(77, 99, 92, 255);
        private static readonly Color32 VnRoofGray = new Color32(113, 119, 120, 255);
        private static readonly Color32 VnRoofRed = new Color32(119, 77, 66, 255);
        private static readonly Color32 VnShutterSteel = new Color32(125, 131, 132, 255);
        private static readonly Color32 VnDarkMetal = new Color32(43, 47, 54, 255);
        private static readonly Color32 VnBarrierRed = new Color32(153, 70, 57, 255);
        private static readonly Color32 VnTankBlue = new Color32(85, 105, 113, 255);
        private static readonly Color32 VnTankSilver = new Color32(181, 190, 191, 255);

        private static readonly Color32 KcnPlinth = new Color32(111, 109, 102, 255);
        private static readonly Color32 KcnGlazingBright = new Color32(71, 91, 101, 255);

        private enum KcnRoof { Barrel, Northlight, LowGable, Insulated }

        internal static void BuildVietnamIndustrial(MeshBuilder mesh, BuildingModel model,
            float width, float depth, float height, bool detail)
        {
            mesh.SetFrame(Vector3.zero, 0);

            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;
            float gateX = VietnamIndustrialLayout.GateLocalX(width);
            float gateW = width >= 120f ? 12f : 10f;

            // 1. Concrete compound base & internal truck circulation apron.
            mesh.AddFlatQuad(-halfW + 0.15f, -halfD + 0.15f, halfW - 0.15f, halfD - 0.15f, 0.04f, VnConcretePad);

            float apronZ0 = depth * 0.03f;
            float apronZ1 = depth * 0.22f;
            // Central truck road spine wide enough for 16m container semi-trucks to turn around.
            mesh.AddFlatQuad(-halfW + 3f, apronZ0, halfW - 3f, apronZ1, 0.055f, VnRoadAsphalt);
            // Main gate entry driveway from front road (+halfD) into central apron.
            mesh.AddFlatQuad(gateX - gateW * 0.5f, apronZ1, gateX + gateW * 0.5f, halfD - 0.1f, 0.06f, VnRoadAsphalt);
            // Access lane from gate into employee parking lot.
            VietnamIndustrialLayout.ParkingBounds(width, depth, out float parkX0, out float parkX1, out float parkZ0, out float parkZ1);
            mesh.AddFlatQuad(gateX + gateW * 0.45f, apronZ1 - 2f, parkX0 + 1f, parkZ0 + 3.5f, 0.058f, VnRoadAsphalt);

            // 2. Employee car parking lot (front-right, aligned with AmbientTrafficV2 bays).
            BuildEmployeeParking(mesh, model, parkX0, parkX1, parkZ0, parkZ1, detail);

            // 3. Long corrugated-iron worker motorbike shed (front-left, iconic VN KCN feature).
            BuildMotorbikeShed(mesh, model, width, depth, detail);

            // 4. Perimeter fence, main gate arch, guard house, boom barrier, and front green flower beds.
            BuildPerimeterAndGate(mesh, width, depth, gateX, gateW, detail);

            // 5. Executive office block (2-4 storeys glass/white with entrance canopy) in front zone.
            BuildOfficeBlock(mesh, model, width, depth, detail);

            // 6. Pre-engineered steel production halls (1-3 halls) + container loading docks.
            BuildProductionHalls(mesh, model, width, depth, detail);

            // 7. Rear utility zone: transformer substation, fire-fighting water tank, chimneys/cooling towers.
            BuildRearUtilities(mesh, model, width, depth, detail);
        }

        private static void BuildEmployeeParking(MeshBuilder mesh, BuildingModel model,
            float x0, float x1, float z0, float z1, bool detail)
        {
            mesh.AddFlatQuad(x0, z0, x1, z1, 0.065f, VnParkingAsphalt);
            if (!detail) return;

            int capacity = Math.Max(2, VietnamIndustrialLayout.ParkingBayCount(model));
            int cols = capacity / 2;
            float usableW = Math.Max(4f, (x1 - x0) - 3.2f);
            float colStep = cols > 1 ? usableW / (cols - 1) : 3.2f;
            float bayHalf = Math.Min(1.5f, colStep * 0.48f);

            float aisleZ = (z0 + z1) * 0.5f;
            for (float x = x0 + 1.2f; x + 0.8f < x1 - 1.2f; x += 3.6f)
                mesh.AddFlatQuad(x, aisleZ - 0.07f, x + 1.6f, aisleZ + 0.07f, 0.075f, VnPaintYellow);

            // Flush pedestrian edge and precast drains leave every simulated bay and aisle clear.
            mesh.AddFlatQuad(x0, z1 + 0.12f, x1, z1 + 0.92f, 0.073f, VnFenceConcrete);
            for (float x = x0 + 2.5f; x < x1 - 1.2f; x += 5.2f)
                mesh.AddFlatQuad(x - 0.3f, z1 + 0.17f, x + 0.3f, z1 + 0.35f, 0.082f, VnFenceSteel);

            for (int c = 0; c <= cols; c++)
            {
                float lx = x0 + 1.6f + (c - 0.5f) * colStep;
                if (lx < x0 + 0.3f) lx = x0 + 0.3f;
                if (lx > x1 - 0.3f) lx = x1 - 0.3f;
                // Front row divider lines
                mesh.AddFlatQuad(lx - 0.07f, z1 - 4.6f, lx + 0.07f, z1 - 0.35f, 0.075f, VnPaintWhite);
                // Inner row divider lines
                mesh.AddFlatQuad(lx - 0.07f, z0 + 0.35f, lx + 0.07f, z0 + 4.6f, 0.075f, VnPaintWhite);
            }

            // Wheel stops in front/inner rows.
            for (int c = 0; c < cols; c++)
            {
                float cx = x0 + 1.6f + c * colStep;
                float sw = Math.Min(1.6f, bayHalf * 1.4f);
                mesh.AddBox(new Vector3(cx, 0.14f, z1 - 0.65f), new Vector3(sw, 0.14f, 0.22f), VnFenceConcrete, VnPaintYellow);
                mesh.AddBox(new Vector3(cx, 0.14f, z0 + 0.65f), new Vector3(sw, 0.14f, 0.22f), VnFenceConcrete, VnPaintYellow);
            }
        }

        private static void BuildMotorbikeShed(MeshBuilder mesh, BuildingModel model, float width, float depth, bool detail)
        {
            float halfW = width * 0.5f;
            float shedX0 = -halfW + 2.4f;
            float shedX1 = VietnamIndustrialLayout.GateLocalX(width) - (width >= 120f ? 8.2f : 7.0f);
            if (shedX1 - shedX0 < 6f) shedX1 = shedX0 + 6f;

            float shedZ0 = depth * 0.25f;
            float shedZ1 = depth * 0.43f;
            float shedW = shedX1 - shedX0;
            float shedD = shedZ1 - shedZ0;
            float shedCx = (shedX0 + shedX1) * 0.5f;
            float shedCz = (shedZ0 + shedZ1) * 0.5f;

            Color32 roofColor = model == BuildingModel.VnGarmentFactory ? VnRoofGreen : VnRoofBlue;
            AddMotorbikeShedUnit(mesh, shedCx, shedCz, shedW, shedD, roofColor, detail);

            // Extra long secondary motorbike shed for large complexes / electronics / garment plants.
            if (model is BuildingModel.VnElectronicsPlant or BuildingModel.VnIndustrialComplex)
            {
                float backShedZ0 = -depth * 0.12f;
                float backShedZ1 = depth * 0.01f;
                AddMotorbikeShedUnit(mesh, -halfW + 5.5f, (backShedZ0 + backShedZ1) * 0.5f,
                    6.8f, backShedZ1 - backShedZ0, roofColor, detail);
            }
        }

        private static void AddMotorbikeShedUnit(MeshBuilder mesh, float cx, float cz, float w, float d,
            Color32 roofColor, bool detail)
        {
            mesh.AddFlatQuad(cx - w * 0.5f, cz - d * 0.5f, cx + w * 0.5f, cz + d * 0.5f, 0.068f, VnConcretePad);
            const float lowerEave = 2.65f, upperEave = 3.13f;
            float left = cx - w * 0.5f, right = cx + w * 0.5f;
            float back = cz - d * 0.5f, front = cz + d * 0.5f;
            mesh.AddQuad(new Vector3(left, lowerEave, back), new Vector3(right, lowerEave, back),
                new Vector3(right, upperEave, front), new Vector3(left, upperEave, front), Vector3.up, roofColor,
                BuildingSurface.Roof);
            mesh.AddQuad(new Vector3(left, lowerEave - 0.10f, back), new Vector3(right, lowerEave - 0.10f, back),
                new Vector3(right, upperEave - 0.10f, front), new Vector3(left, upperEave - 0.10f, front),
                Vector3.down, VnDarkMetal);
            mesh.AddBox(new Vector3(cx, lowerEave - 0.05f, back), new Vector3(w, 0.17f, 0.16f), VnFenceSteel, roofColor);
            mesh.AddBox(new Vector3(cx, upperEave - 0.05f, front), new Vector3(w, 0.17f, 0.16f), VnFenceSteel, roofColor);

            int postsX = Mathf.Clamp(Mathf.CeilToInt(w / (detail ? 4.5f : 8.0f)) + 1, 2, 15);
            for (int i = 0; i < postsX; i++)
            {
                float px = Mathf.Lerp(left + 0.28f, right - 0.28f, i / (float)(postsX - 1));
                mesh.AddBox(new Vector3(px, lowerEave * 0.5f, back + 0.12f), new Vector3(0.16f, lowerEave, 0.16f), VnFenceSteel, VnFenceSteel);
                mesh.AddBox(new Vector3(px, upperEave * 0.5f, front - 0.12f), new Vector3(0.16f, upperEave, 0.16f), VnFenceSteel, VnFenceSteel);
                if (detail)
                    mesh.AddQuad(new Vector3(px - 0.032f, lowerEave + 0.012f, back), new Vector3(px + 0.032f, lowerEave + 0.012f, back),
                        new Vector3(px + 0.032f, upperEave + 0.012f, front), new Vector3(px - 0.032f, upperEave + 0.012f, front),
                        Vector3.up, Darken(roofColor, 0.70f), BuildingSurface.Roof);
            }

            if (!detail) return;
            // Subtle parked motorbike rows under the shed.
            int bikes = Math.Max(2, Math.Min(10, (int)(w / 1.8f)));
            for (int i = 0; i < bikes; i++)
            {
                float bx = cx - w * 0.42f + (bikes > 1 ? i * (w * 0.84f) / (bikes - 1) : 0f);
                Color32 bikeCol = (i & 1) == 0 ? VnDarkMetal : VnRoofRed;
                mesh.AddBox(new Vector3(bx, 0.55f, cz - d * 0.22f), new Vector3(0.55f, 0.85f, 1.55f), bikeCol, bikeCol);
                mesh.AddBox(new Vector3(bx, 0.55f, cz + d * 0.22f), new Vector3(0.55f, 0.85f, 1.55f), VnShutterSteel, bikeCol);
            }
        }

        private static void BuildPerimeterAndGate(MeshBuilder mesh, float width, float depth,
            float gateX, float gateW, bool detail)
        {
            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;
            float fenceZ = halfD - 0.55f;
            float backZ = -halfD + 0.55f;
            float leftX = -halfW + 0.55f;
            float rightX = halfW - 0.55f;

            // Rear, left, and right perimeter walls (concrete lower plinth + steel upper fence).
            AddFenceRun(mesh, leftX, backZ, rightX, backZ, detail);
            AddFenceRun(mesh, leftX, backZ, leftX, fenceZ, detail);
            AddFenceRun(mesh, rightX, backZ, rightX, fenceZ, detail);

            // Front fence split by main gate.
            float gateLeft = gateX - gateW * 0.5f;
            float gateRight = gateX + gateW * 0.5f;
            if (gateLeft - leftX > 1f) AddFenceRun(mesh, leftX, fenceZ, gateLeft, fenceZ, detail);
            if (rightX - gateRight > 1f) AddFenceRun(mesh, gateRight, fenceZ, rightX, fenceZ, detail);

            // Preserve the gate opening in plan and keep truck clearance beneath its sign frame.
            const float beamY = 5.58f;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = gateX + side * (gateW * 0.5f + 0.45f);
                mesh.AddBox(new Vector3(x, 0.46f, fenceZ), new Vector3(0.94f, 0.92f, 0.92f), KcnPlinth, VnFenceConcrete);
                mesh.AddBox(new Vector3(x, 3.00f, fenceZ), new Vector3(0.76f, 4.40f, 0.74f),
                    VnOfficeWhite, VnOfficeAccent, wallSurface: BuildingSurface.Masonry);
                if (detail)
                    mesh.AddBox(new Vector3(x, 4.33f, fenceZ - 0.39f), new Vector3(0.27f, 0.18f, 0.24f),
                        VnDarkMetal, VnFenceSteel);
            }
            mesh.AddBox(new Vector3(gateX, beamY, fenceZ), new Vector3(gateW + 2.2f, 0.76f, 0.64f),
                VnOfficeAccent, VnRoofBlue, bottom: true);
            if (detail)
                mesh.AddBox(new Vector3(gateX, beamY, fenceZ + 0.34f), new Vector3(gateW * 0.72f, 0.34f, 0.035f),
                    VnFenceConcrete, VnPaintWhite);

            // Guard house (Nhà bảo vệ) beside right gate pillar.
            float guardX = gateRight + 2.6f;
            float guardZ = fenceZ - 2.3f;
            mesh.AddBox(new Vector3(guardX, 1.55f, guardZ), new Vector3(3.2f, 3.0f, 2.8f), VnOfficeWhite, VnOfficeWhite, wallSurface: BuildingSurface.Masonry);
            mesh.AddBox(new Vector3(guardX, 3.18f, guardZ), new Vector3(3.8f, 0.28f, 3.4f), VnOfficeAccent, VnRoofBlue, topSurface: BuildingSurface.Roof);
            if (detail)
            {
                mesh.AddBox(new Vector3(guardX, 1.85f, guardZ + 1.43f), new Vector3(2.2f, 1.05f, 0.08f), VnOfficeBlueGlass, VnOfficeBlueGlass, wallSurface: BuildingSurface.Glazing);
                mesh.AddBox(new Vector3(guardX - 1.63f, 1.85f, guardZ), new Vector3(0.08f, 1.05f, 1.8f), VnOfficeBlueGlass, VnOfficeBlueGlass, wallSurface: BuildingSurface.Glazing);
            }

            // An open barrier stays clear of the active truck route.
            float barrierZ = fenceZ - 1.6f;
            mesh.AddBox(new Vector3(gateRight + 0.32f, 0.6f, barrierZ), new Vector3(0.44f, 1.15f, 0.45f), VnPaintYellow, VnDarkMetal);
            if (detail)
            {
                const float armLength = 3.1f;
                mesh.AddBox(new Vector3(gateRight + 0.16f, 1.0f + armLength * 0.50f, barrierZ),
                    new Vector3(0.12f, armLength, 0.11f), VnPaintWhite, VnBarrierRed);
                for (int i = 0; i < 3; i++)
                    mesh.AddBox(new Vector3(gateRight + 0.16f, 1.4f + i * 0.85f, barrierZ),
                        new Vector3(0.127f, 0.29f, 0.116f), VnBarrierRed, VnBarrierRed);
            }

            // Front green landscape beds & street trees along frontage.
            if (gateLeft - leftX > 4f)
                AddGreenStrip(mesh, leftX + 0.8f, gateLeft - 1.2f, fenceZ - 1.9f, fenceZ - 0.65f, detail);
            if (rightX - (guardX + 2.2f) > 4f)
                AddGreenStrip(mesh, guardX + 2.2f, rightX - 0.8f, fenceZ - 1.9f, fenceZ - 0.65f, detail);
        }

        private static void AddFenceRun(MeshBuilder mesh, float x0, float z0, float x1, float z1, bool detail)
        {
            float cx = (x0 + x1) * 0.5f;
            float cz = (z0 + z1) * 0.5f;
            float lenX = Math.Abs(x1 - x0);
            float lenZ = Math.Abs(z1 - z0);
            bool alongX = lenX >= lenZ;
            float w = alongX ? lenX : 0.28f;
            float d = alongX ? 0.28f : lenZ;

            mesh.AddBox(new Vector3(cx, 0.34f, cz), new Vector3(w, 0.62f, d), KcnPlinth, VnFenceConcrete);
            mesh.AddBox(new Vector3(cx, 0.69f, cz), new Vector3(alongX ? w : 0.34f, 0.10f, alongX ? 0.34f : d),
                VnFenceConcrete, VnFenceConcrete);
            for (int rail = 0; rail < 2; rail++)
                mesh.AddBox(new Vector3(cx, 0.88f + rail * 0.90f, cz), new Vector3(alongX ? w : 0.065f, 0.09f, alongX ? 0.065f : d),
                    VnFenceSteel, VnFenceSteel);

            float span = alongX ? lenX : lenZ;
            int sections = Mathf.Clamp(Mathf.CeilToInt(span / (detail ? 5.5f : 11f)), 1, 25);
            for (int i = 0; i <= sections; i++)
            {
                float t = i / (float)sections;
                float px = Mathf.Lerp(x0, x1, t), pz = Mathf.Lerp(z0, z1, t);
                mesh.AddBox(new Vector3(px, 1.06f, pz), new Vector3(0.31f, 2.07f, 0.31f), KcnPlinth, VnFenceConcrete);
                if (!detail || i == sections) continue;
                for (int bar = 1; bar <= 3; bar++)
                {
                    float along = (i + bar * 0.25f) / sections;
                    px = Mathf.Lerp(x0, x1, along);
                    pz = Mathf.Lerp(z0, z1, along);
                    // Narrow crossed quads retain the open fence silhouette at a fraction of the cost of boxes.
                    mesh.AddQuad(new Vector3(px - 0.055f, 0.72f, pz), new Vector3(px + 0.055f, 0.72f, pz),
                        new Vector3(px + 0.055f, 1.94f, pz), new Vector3(px - 0.055f, 1.94f, pz), Vector3.forward, VnFenceSteel);
                    mesh.AddQuad(new Vector3(px, 0.72f, pz + 0.055f), new Vector3(px, 0.72f, pz - 0.055f),
                        new Vector3(px, 1.94f, pz - 0.055f), new Vector3(px, 1.94f, pz + 0.055f), Vector3.right, VnFenceSteel);
                }
            }
        }

        private static void AddGreenStrip(MeshBuilder mesh, float x0, float x1, float z0, float z1, bool detail)
        {
            if (x1 <= x0 + 1f) return;
            float cx = (x0 + x1) * 0.5f;
            float cz = (z0 + z1) * 0.5f;
            mesh.AddBox(new Vector3(cx, 0.18f, cz), new Vector3(x1 - x0, 0.28f, z1 - z0), VnFenceConcrete, VnGrassBed);
            if (!detail) return;

            int trees = Math.Max(1, Math.Min(6, (int)((x1 - x0) / 9f)));
            for (int i = 0; i < trees; i++)
            {
                float tx = x0 + (i + 0.5f) * (x1 - x0) / trees;
                mesh.AddCylinder(new Vector3(tx, 0.32f, cz), 0.18f, 0.14f, 2.2f, 6, VnTreeTrunk, false, VnTreeTrunk);
                mesh.AddCylinder(new Vector3(tx, 2.15f, cz), 1.35f, 0.55f, 2.4f, 7, VnTreeCrown, true, VnGrassBed);
            }
        }

        private static void BuildOfficeBlock(MeshBuilder mesh, BuildingModel model, float width, float depth, bool detail)
        {
            int storeys = model switch
            {
                BuildingModel.VnElectronicsPlant or BuildingModel.VnIndustrialComplex => 4,
                BuildingModel.VnFoodFactory => 3,
                _ => 2
            };
            float officeW = model switch
            {
                BuildingModel.VnIndustrialComplex => 32f,
                BuildingModel.VnElectronicsPlant => 28f,
                BuildingModel.VnLogisticsCenter or BuildingModel.VnFoodFactory => 20f,
                _ => 15f
            };
            float officeD = model is BuildingModel.VnElectronicsPlant or BuildingModel.VnIndustrialComplex ? 14f : 10f;

            // Place office cleanly between gate driveway and employee parking lot.
            float gateRight = VietnamIndustrialLayout.GateLocalX(width) + (width >= 120f ? 6.5f : 5.5f);
            VietnamIndustrialLayout.ParkingBounds(width, depth, out float parkX0, out _, out float parkZ0, out float parkZ1);
            float availX = parkX0 - gateRight - 1.5f;
            if (officeW > availX && availX > 10f) officeW = availX;

            float officeX = (gateRight + parkX0) * 0.5f;
            float officeZ = (parkZ0 + parkZ1) * 0.5f;

            Color32 accent = model switch
            {
                BuildingModel.VnGarmentFactory or BuildingModel.VnFoodFactory => VnRoofGreen,
                BuildingModel.VnIndustrialComplex => VnRoofRed,
                _ => VnOfficeAccent
            };

            const float baseY = 0.06f, storeyH = 3.45f, podiumH = 3.95f, reveal = 0.32f;
            float roofY = baseY + podiumH + (storeys - 1) * storeyH;
            float frontZ = officeZ + officeD * 0.5f, backZ = officeZ - officeD * 0.5f;
            float left = officeX - officeW * 0.5f, right = officeX + officeW * 0.5f;
            float bayW = officeW / Mathf.Clamp(Mathf.RoundToInt(officeW / 2.75f), 4, 10);
            int bays = Mathf.RoundToInt(officeW / bayW);
            mesh.AddBox(new Vector3(officeX, (baseY + roofY) * 0.5f, officeZ - reveal * 0.5f),
                new Vector3(officeW, roofY - baseY, officeD - reveal), VnOfficeWhite, VnRoofGray,
                wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);

            for (int floor = 0; floor < storeys; floor++)
            {
                float floorY = baseY + (floor == 0 ? 0f : podiumH + (floor - 1) * storeyH);
                float height = floor == 0 ? podiumH : storeyH;
                float bottom = floorY + (floor == 0 ? 0.33f : 0.68f);
                float top = floorY + height - 0.46f;
                mesh.AddBox(new Vector3(officeX, (floorY + bottom) * 0.5f, frontZ - reveal * 0.5f),
                    new Vector3(officeW, bottom - floorY, reveal), floor == 0 ? KcnPlinth : VnOfficeWhite, VnFenceConcrete);
                mesh.AddBox(new Vector3(officeX, (floorY + height + top) * 0.5f, frontZ - reveal * 0.45f),
                    new Vector3(officeW, floorY + height - top, reveal * 1.15f), VnOfficeWhite, VnFenceConcrete, bottom: true);
                for (int i = 0; i < bays; i++)
                {
                    float center = left + (i + 0.5f) * bayW;
                    float a = center - bayW * 0.50f, b = center + bayW * 0.50f;
                    Color32 glass = ((i + floor * 3) & 3) == 0 ? KcnGlazingBright : VnOfficeBlueGlass;
                    float z = frontZ - reveal + 0.017f;
                    mesh.AddQuadColors(new Vector3(a, bottom, z), new Vector3(b, bottom, z), new Vector3(b, top, z),
                        new Vector3(a, top, z), glass, glass, Darken(glass, 0.70f), Darken(glass, 0.70f),
                        Vector3.forward, BuildingSurface.Glazing);
                    mesh.AddBox(new Vector3(a + 0.035f, (top + bottom) * 0.5f, frontZ - 0.10f),
                        new Vector3(0.13f, top - bottom, 0.23f), VnDarkMetal, VnDarkMetal);
                    if (!detail) continue;
                    mesh.AddBox(new Vector3(center, (top + bottom) * 0.5f, z + 0.04f),
                        new Vector3(0.061f, top - bottom, 0.077f), VnDarkMetal, VnDarkMetal);
                    mesh.AddBox(new Vector3(center, top - 0.50f, z + 0.038f),
                        new Vector3(bayW - 0.10f, 0.055f, 0.072f), VnDarkMetal, VnDarkMetal);
                }

                if (detail)
                    mesh.AddFacadeRect(new Vector3(officeX, 0f, officeZ), new Vector3(officeW, 0f, officeD), 1,
                        -officeW * 0.42f, officeW * 0.42f, bottom, top, VnOfficeBlueGlass, BuildingSurface.Glazing);
            }
            mesh.AddBox(new Vector3(right - 0.055f, (baseY + roofY) * 0.5f, frontZ - 0.13f),
                new Vector3(0.13f, roofY - baseY, 0.27f), VnDarkMetal, VnDarkMetal);

            for (int side = -1; side <= 1; side += 2)
            {
                mesh.AddBox(new Vector3(officeX, roofY + 0.27f, officeZ + side * (officeD * 0.5f - 0.08f)),
                    new Vector3(officeW + 0.10f, 0.54f, 0.25f), accent, VnFenceSteel);
                mesh.AddBox(new Vector3(officeX + side * (officeW * 0.5f - 0.08f), roofY + 0.27f, (frontZ + backZ) * 0.5f),
                    new Vector3(0.25f, 0.54f, officeD), accent, VnFenceSteel);
            }

            float canopyW = Mathf.Min(officeW * 0.56f, 9.5f);
            float canopyD = Mathf.Clamp(depth * 0.5f - frontZ - 0.85f, 1.1f, 3.15f);
            mesh.AddBox(new Vector3(officeX, 3.65f, frontZ + canopyD * 0.5f),
                new Vector3(canopyW, 0.29f, canopyD), accent, VnOfficeWhite, bottom: true);
            mesh.AddBox(new Vector3(officeX, 0.16f, frontZ + canopyD * 0.46f),
                new Vector3(canopyW, 0.24f, canopyD * 0.96f), KcnPlinth, VnFenceConcrete);
            mesh.AddBox(new Vector3(officeX, 0.08f, frontZ + canopyD * 0.50f),
                new Vector3(canopyW + 0.32f, 0.14f, canopyD), KcnPlinth, VnFenceConcrete);
            for (int side = -1; side <= 1; side += 2)
                mesh.AddBox(new Vector3(officeX + side * (canopyW * 0.41f), 1.89f, frontZ + canopyD - 0.17f),
                    new Vector3(0.20f, 3.26f, 0.20f), VnDarkMetal, VnDarkMetal);

            AddKcnPlantUnit(mesh, officeX - officeW * 0.24f, roofY, officeZ - officeD * 0.17f, 2.6f, detail);
            mesh.AddBox(new Vector3(officeX + officeW * 0.22f, roofY + 0.96f, officeZ - officeD * 0.16f),
                new Vector3(2.8f, 1.92f, 2.2f), VnOfficeWhite, VnRoofGray, wallSurface: BuildingSurface.Masonry);
        }

        private static void BuildProductionHalls(MeshBuilder mesh, BuildingModel model,
            float width, float depth, bool detail)
        {
            float hallCenterZ = -depth * 0.16f;
            float hallMaxD = depth * 0.36f;

            switch (model)
            {
                case BuildingModel.VnMechanicalPlant:
                    AddSteelHall(mesh, -width * 0.04f, hallCenterZ, width * 0.72f, hallMaxD,
                        9.2f, VnHallWallSteel, VnRoofGray, 3, KcnRoof.Barrel, detail);
                    break;

                case BuildingModel.VnGarmentFactory:
                    AddSteelHall(mesh, 0f, hallCenterZ, width * 0.78f, hallMaxD,
                        8.4f, VnHallWallLight, VnRoofGreen, 3, KcnRoof.Northlight, detail);
                    break;

                case BuildingModel.VnLogisticsCenter:
                    AddSteelHall(mesh, 0f, hallCenterZ, width * 0.82f, hallMaxD * 1.08f,
                        10.2f, VnHallWallLight, VnRoofBlue, 7, KcnRoof.LowGable, detail, elevatedDock: true);
                    break;

                case BuildingModel.VnFoodFactory:
                {
                    float w1 = width * 0.42f;
                    float w2 = width * 0.34f;
                    AddSteelHall(mesh, -width * 0.19f, hallCenterZ, w1, hallMaxD,
                        9.6f, VnOfficeWhite, VnRoofGreen, 4, KcnRoof.Insulated, detail, elevatedDock: true);
                    AddSteelHall(mesh, width * 0.23f, hallCenterZ, w2, hallMaxD * 0.92f,
                        8.8f, VnOfficeWhite, VnRoofGray, 2, KcnRoof.LowGable, detail);
                    // Connecting hygiene corridor + stainless steel silos.
                    mesh.AddBox(new Vector3(width * 0.04f, 3.2f, hallCenterZ),
                        new Vector3(width * 0.08f, 6.2f, 6.5f), VnOfficeWhite, VnRoofGray);
                    AddKcnTank(mesh, width * 0.43f, 0.06f, hallCenterZ - hallMaxD * 0.2f, 2.1f, 11.2f, VnTankSilver, detail);
                    AddKcnTank(mesh, width * 0.43f, 0.06f, hallCenterZ + hallMaxD * 0.18f, 2.1f, 10.4f, VnTankSilver, detail);
                    break;
                }

                case BuildingModel.VnElectronicsPlant:
                {
                    float hw = width * 0.40f;
                    AddSteelHall(mesh, -width * 0.22f, hallCenterZ, hw, hallMaxD * 1.05f,
                        11.0f, VnOfficeWhite, VnRoofBlue, 5, KcnRoof.Insulated, detail, elevatedDock: true);
                    AddSteelHall(mesh, width * 0.22f, hallCenterZ, hw, hallMaxD * 1.05f,
                        11.0f, VnOfficeWhite, VnRoofGray, 5, KcnRoof.Insulated, detail, elevatedDock: true);
                    // Elevated glass skybridge connecting the two cleanroom halls.
                    mesh.AddBox(new Vector3(0f, 6.8f, hallCenterZ + 2f),
                        new Vector3(width * 0.08f, 3.4f, 5.5f), VnOfficeBlueGlass, VnOfficeWhite,
                        wallSurface: BuildingSurface.Glazing);
                    break;
                }

                case BuildingModel.VnIndustrialComplex:
                {
                    float hw = width * 0.28f;
                    AddSteelHall(mesh, -width * 0.31f, hallCenterZ, hw, hallMaxD * 1.05f,
                        11.4f, VnHallWallSteel, VnRoofBlue, 4, KcnRoof.Barrel, detail, elevatedDock: true);
                    AddSteelHall(mesh, 0f, hallCenterZ, hw, hallMaxD * 1.05f,
                        12.0f, VnHallWallLight, VnRoofRed, 4, KcnRoof.Northlight, detail, elevatedDock: true);
                    AddSteelHall(mesh, width * 0.31f, hallCenterZ, hw, hallMaxD * 0.98f,
                        10.6f, VnHallWallSteel, VnRoofGray, 4, KcnRoof.LowGable, detail, elevatedDock: true);
                    break;
                }
            }
        }

        private static void AddSteelHall(MeshBuilder mesh, float cx, float cz, float w, float d, float wallH,
            Color32 wall, Color32 roof, int docks, KcnRoof profile, bool detail, bool elevatedDock = false)
        {
            const float baseY = 0.06f, reveal = 0.36f;
            float eave = baseY + wallH;
            float left = cx - w * 0.5f, right = cx + w * 0.5f;
            float back = cz - d * 0.5f, front = cz + d * 0.5f;
            float sill = baseY + (elevatedDock ? 1.15f : 0f);
            float lintel = sill + (elevatedDock ? 3.4f : 4.0f);
            float apron = elevatedDock ? 2.2f : 0f;
            float canopyWidth = w * 0.84f;
            float bay = canopyWidth / docks;
            float doorWidth = Mathf.Min(3.8f, bay * 0.62f);
            float firstDock = cx - canopyWidth * 0.5f + bay * 0.5f;
            Color32 baseWall = Darken(wall, 0.78f);

            // The front wall reaches through the loading bay piers; only the shutters are set back.
            // Build opaque walls without a front-facing box so the four returns can shade each recess.
            mesh.AddQuadColors(new Vector3(right, baseY, back), new Vector3(left, baseY, back),
                new Vector3(left, eave, back), new Vector3(right, eave, back),
                baseWall, baseWall, wall, wall, Vector3.back, BuildingSurface.Panel);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = cx + side * w * 0.5f;
                mesh.AddQuadColors(new Vector3(x, baseY, back), new Vector3(x, baseY, front),
                    new Vector3(x, eave, front), new Vector3(x, eave, back),
                    baseWall, baseWall, wall, wall, Vector3.right * side, BuildingSurface.Panel);
            }

            Face(left, right, lintel, eave, front, Darken(wall, 0.88f), wall);
            if (elevatedDock)
            {
                Face(left, right, baseY, sill, front, KcnPlinth, VnFenceConcrete);
                mesh.AddBox(new Vector3(cx, baseY + 0.575f, front + apron * 0.5f),
                    new Vector3(canopyWidth, 1.15f, apron), KcnPlinth, VnConcretePad,
                    wallSurface: BuildingSurface.Masonry);
            }

            float firstPier = left;
            for (int i = 0; i < docks; i++)
            {
                float x = firstDock + i * bay;
                float a = x - doorWidth * 0.5f, b = x + doorWidth * 0.5f;
                float rearZ = front - reveal;
                Face(firstPier, a, sill, lintel, front, baseWall, wall);
                Face(a, b, sill, lintel, rearZ, Darken(VnShutterSteel, 0.75f), VnShutterSteel);
                mesh.AddQuad(new Vector3(a, sill, front), new Vector3(a, lintel, front),
                    new Vector3(a, lintel, rearZ), new Vector3(a, sill, rearZ), Vector3.right, VnDarkMetal);
                mesh.AddQuad(new Vector3(b, sill, rearZ), new Vector3(b, lintel, rearZ),
                    new Vector3(b, lintel, front), new Vector3(b, sill, front), Vector3.left, VnDarkMetal);
                mesh.AddQuad(new Vector3(a, lintel, rearZ), new Vector3(a, lintel, front),
                    new Vector3(b, lintel, front), new Vector3(b, lintel, rearZ), Vector3.down, VnDarkMetal);
                mesh.AddQuad(new Vector3(a, sill, front), new Vector3(a, sill, rearZ),
                    new Vector3(b, sill, rearZ), new Vector3(b, sill, front), Vector3.up, Darken(KcnPlinth, 0.86f));
                firstPier = b;

                if (!detail) continue;
                for (int slat = 1; slat <= 6; slat++)
                {
                    float y = Mathf.Lerp(sill, lintel, slat / 7f);
                    Face(a + 0.04f, b - 0.04f, y - 0.015f, y + 0.015f, rearZ + 0.015f,
                        Darken(VnShutterSteel, 0.66f), Darken(VnShutterSteel, 0.66f));
                }

                if (elevatedDock)
                    mesh.AddFlatQuad(a + 0.12f, front + 0.08f, b - 0.12f, front + apron, sill + 0.025f, VnDarkMetal);
                for (int side = -1; side <= 1; side += 2)
                {
                    float jamb = x + side * (doorWidth * 0.5f + 0.18f);
                    mesh.AddBox(new Vector3(jamb, (lintel + sill) * 0.5f, front + 0.12f),
                        new Vector3(0.22f, lintel - sill, 0.24f), VnDarkMetal, VnFenceSteel);
                    float dockZ = front + apron;
                    if (elevatedDock)
                        mesh.AddBox(new Vector3(jamb, sill - 0.3f, dockZ + 0.055f),
                            new Vector3(0.25f, 0.50f, 0.16f), VnDarkMetal, VnDarkMetal);
                    mesh.AddFlatQuad(jamb - 0.06f, dockZ + 0.1f, jamb + 0.06f, dockZ + 1.55f,
                        baseY + 0.015f, VnPaintYellow);
                }
            }
            Face(firstPier, right, sill, lintel, front, baseWall, wall);

            float canopyDepth = elevatedDock ? 4.4f : 3.4f;
            float canopyY = elevatedDock ? 5.2f : 4.8f;
            mesh.AddBox(new Vector3(cx, canopyY, front + canopyDepth * 0.5f),
                new Vector3(canopyWidth, 0.30f, canopyDepth), VnDarkMetal, roof, bottom: true, topSurface: BuildingSurface.Roof);
            if (detail)
            {
                for (int i = 0; i <= docks; i++)
                {
                    float x = cx - canopyWidth * 0.5f + i * bay;
                    mesh.AddBox(new Vector3(x, canopyY - 0.46f, front + 0.82f),
                        new Vector3(0.13f, 0.60f, 1.64f), VnFenceSteel, VnFenceSteel, bottom: true);
                }
            }

            AddKcnHallRoof(mesh, cx, cz, w, d, eave, profile, roof, wall, detail);
            if (!detail) return;
            AddKcnCladding(mesh, cx, cz, w, d, eave, canopyY + 0.75f, wall);
            AddKcnRoofDrain(mesh, cx, front, w, eave, roof);

            void Face(float x0, float x1, float y0, float y1, float z, Color32 bottom, Color32 top)
            {
                mesh.AddQuadColors(new Vector3(x0, y0, z), new Vector3(x1, y0, z),
                    new Vector3(x1, y1, z), new Vector3(x0, y1, z), bottom, bottom, top, top,
                    Vector3.forward, BuildingSurface.Panel);
            }
        }

        private static void AddKcnHallRoof(MeshBuilder mesh, float cx, float cz, float width, float depth, float eave,
            KcnRoof profile, Color32 roof, Color32 wall, bool detail)
        {
            float left = cx - width * 0.5f, right = cx + width * 0.5f;
            float back = cz - depth * 0.5f, front = cz + depth * 0.5f;
            const float overhang = 0.38f;
            if (profile == KcnRoof.Northlight)
            {
                int teeth = Mathf.Clamp(Mathf.RoundToInt(depth / 5f), 3, 6);
                float step = depth / teeth;
                float rise = Mathf.Clamp(step * 0.39f, 1.25f, 2.55f);
                for (int i = 0; i < teeth; i++)
                {
                    float z0 = back + step * i, z1 = z0 + step;
                    RoofStrip(z0, eave, z1, eave + rise);
                    mesh.AddQuad(new Vector3(left, eave + rise, z1), new Vector3(right, eave + rise, z1),
                        new Vector3(right, eave, z1), new Vector3(left, eave, z1), Vector3.forward,
                        VnOfficeBlueGlass, BuildingSurface.Glazing);
                    if (!detail) continue;
                    int frames = Mathf.Clamp(Mathf.RoundToInt(width / 5f), 4, 14);
                    for (int j = 0; j <= frames; j++)
                    {
                        float x = Mathf.Lerp(left, right, j / (float)frames);
                        mesh.AddBox(new Vector3(x, eave + rise * 0.50f, z1 + 0.035f),
                            new Vector3(0.10f, rise, 0.09f), VnDarkMetal, VnDarkMetal);
                    }
                }
                return;
            }

            if (profile == KcnRoof.Insulated)
            {
                mesh.AddBox(new Vector3(cx, eave + 0.13f, cz), new Vector3(width + 0.38f, 0.26f, depth + 0.38f),
                    VnFenceSteel, roof, topSurface: BuildingSurface.Roof);
                for (int side = -1; side <= 1; side += 2)
                {
                    mesh.AddBox(new Vector3(cx, eave + 0.48f, cz + side * (depth * 0.5f - 0.13f)),
                        new Vector3(width, 0.47f, 0.27f), wall, VnFenceSteel);
                    mesh.AddBox(new Vector3(cx + side * (width * 0.5f - 0.13f), eave + 0.48f, cz),
                        new Vector3(0.27f, 0.47f, depth), wall, VnFenceSteel);
                }
                for (int i = -1; i <= 1; i++)
                    AddKcnPlantUnit(mesh, cx + i * width * 0.23f, eave + 0.26f, cz - depth * 0.12f, 3.8f, detail);
                return;
            }

            int strips = profile == KcnRoof.Barrel ? 8 : 2;
            float roofRise = profile == KcnRoof.Barrel
                ? Mathf.Clamp(depth * 0.105f, 1.85f, 4.2f)
                : Mathf.Clamp(depth * 0.055f, 1.30f, 2.4f);
            float previousZ = back;
            float previousY = eave;
            for (int i = 1; i <= strips; i++)
            {
                float t = i / (float)strips;
                float nextZ = Mathf.Lerp(back, front, t);
                float nextY = i == strips ? eave : eave + (profile == KcnRoof.Barrel ? Mathf.Sin(Mathf.PI * t) : 1f) * roofRise;
                RoofStrip(previousZ, previousY, nextZ, nextY);
                previousZ = nextZ;
                previousY = nextY;
            }

            for (int side = -1; side <= 1; side += 2)
            {
                float z = cz + side * 0.70f;
                float y = eave + roofRise - 0.08f;
                mesh.AddBox(new Vector3(cx, y + 0.30f, z), new Vector3(width * 0.66f, 0.60f, 1.28f),
                    VnDarkMetal, VnOfficeBlueGlass, wallSurface: BuildingSurface.Glazing, topSurface: BuildingSurface.Glazing);
            }

            void RoofStrip(float z0, float y0, float z1, float y1)
            {
                Color32 tint = y1 > y0 ? roof : Darken(roof, 0.88f);
                mesh.AddQuad(new Vector3(left - overhang, y0, z0), new Vector3(right + overhang, y0, z0),
                    new Vector3(right + overhang, y1, z1), new Vector3(left - overhang, y1, z1),
                    Vector3.up, tint, BuildingSurface.Roof);
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = cx + side * width * 0.5f;
                    if (y0 < eave + 0.01f || y1 < eave + 0.01f)
                    {
                        if (y0 > eave + 0.01f || y1 > eave + 0.01f)
                            mesh.AddTriangle(new Vector3(x, y0, z0), new Vector3(x, y1, z1),
                                y0 > y1 ? new Vector3(x, eave, z0) : new Vector3(x, eave, z1),
                                Vector3.right * side, wall, BuildingSurface.Panel);
                    }
                    else
                        mesh.AddQuad(new Vector3(x, eave, z0), new Vector3(x, eave, z1),
                            new Vector3(x, y1, z1), new Vector3(x, y0, z0),
                            Vector3.right * side, wall, BuildingSurface.Panel);
                }
                if (!detail) return;
                int seams = Mathf.Clamp(Mathf.RoundToInt(width / 3.3f), 7, 18);
                for (int i = 1; i < seams; i++)
                {
                    float x = Mathf.Lerp(left, right, i / (float)seams);
                    mesh.AddQuad(new Vector3(x - 0.045f, y0 + 0.015f, z0), new Vector3(x + 0.045f, y0 + 0.015f, z0),
                        new Vector3(x + 0.045f, y1 + 0.015f, z1), new Vector3(x - 0.045f, y1 + 0.015f, z1),
                        Vector3.up, Darken(tint, 0.8f), BuildingSurface.Roof);
                }
            }
        }

        private static void AddKcnCladding(MeshBuilder mesh, float x, float z, float w, float d, float eave,
            float lowerWindow, Color32 wall)
        {
            int bays = Mathf.Clamp(Mathf.RoundToInt(w / 5f), 4, 15);
            float step = w / bays;
            float y = Mathf.Min(eave - 1.55f, lowerWindow + 0.45f);
            float paneHeight = Mathf.Min(0.95f, eave - y - 0.5f);
            for (int side = -1; side <= 1; side += 2)
            {
                float faceZ = z + side * d * 0.5f;
                for (int i = 0; i < bays; i++)
                {
                    float left = x - w * 0.5f + i * step;
                    float center = left + step * 0.5f;
                    Color32 glass = ((i + side) & 3) == 0 ? KcnGlazingBright : VnOfficeBlueGlass;
                    mesh.AddBox(new Vector3(center, y, faceZ + side * 0.05f), new Vector3(step * 0.78f, paneHeight, 0.10f),
                        glass, glass, wallSurface: BuildingSurface.Glazing);
                    mesh.AddBox(new Vector3(center, y - paneHeight * 0.5f - 0.025f, faceZ + side * 0.09f),
                        new Vector3(step * 0.8f, 0.06f, 0.19f), VnDarkMetal, VnFenceSteel);
                    mesh.AddBox(new Vector3(left + 0.16f, (eave + lowerWindow) * 0.5f, faceZ + side * 0.075f),
                        new Vector3(0.15f, eave - lowerWindow, 0.19f), Darken(wall, 0.72f), VnFenceSteel);
                }
            }
        }

        private static void AddKcnRoofDrain(MeshBuilder mesh, float x, float front, float width, float eave, Color32 roof)
        {
            mesh.AddBox(new Vector3(x, eave - 0.06f, front + 0.19f), new Vector3(width + 0.72f, 0.23f, 0.36f),
                VnDarkMetal, roof, bottom: true);
            for (int side = -1; side <= 1; side += 2)
                mesh.AddCylinder(new Vector3(x + side * (width * 0.5f - 0.19f), 0.12f, front + 0.14f),
                    0.067f, 0.067f, eave - 0.11f, 6, VnFenceSteel, false, VnFenceSteel);
        }

        private static void AddKcnPlantUnit(MeshBuilder mesh, float x, float y, float z, float width, bool detail)
        {
            mesh.AddBox(new Vector3(x, y + 0.09f, z), new Vector3(width + 0.34f, 0.18f, 2.10f), KcnPlinth, KcnPlinth);
            mesh.AddBox(new Vector3(x, y + 0.61f, z), new Vector3(width, 0.86f, 1.78f),
                VnHallWallSteel, VnTankSilver, wallSurface: BuildingSurface.Panel);
            if (!detail) return;
            for (int side = -1; side <= 1; side += 2)
            {
                float fanX = x + side * width * 0.23f;
                mesh.AddCylinder(new Vector3(fanX, y + 1.04f, z), 0.64f, 0.64f, 0.10f, 10,
                    VnFenceSteel, true, VnDarkMetal);
                mesh.AddBox(new Vector3(fanX, y + 1.15f, z), new Vector3(1.12f, 0.035f, 0.085f), VnShutterSteel, VnShutterSteel);
                mesh.AddBox(new Vector3(fanX, y + 1.15f, z), new Vector3(0.085f, 0.035f, 1.12f), VnShutterSteel, VnShutterSteel);
            }
        }

        private static void BuildRearUtilities(MeshBuilder mesh, BuildingModel model, float width, float depth, bool detail)
        {
            float rearZ = -depth * 0.43f;
            float baseY = 0.06f;

            // 1. Transformer substation (Trạm biến áp) at rear-left.
            float subX = -width * 0.34f;
            mesh.AddBox(new Vector3(subX, baseY + 0.18f, rearZ), new Vector3(7.2f, 0.36f, 5.2f), VnFenceConcrete, VnConcretePad);
            mesh.AddBox(new Vector3(subX - 1.4f, baseY + 1.55f, rearZ), new Vector3(2.8f, 2.4f, 2.2f), VnHallWallSteel, VnRoofGray);
            mesh.AddBox(new Vector3(subX + 1.6f, baseY + 1.35f, rearZ), new Vector3(2.2f, 2.0f, 1.8f), VnDarkMetal, VnHallWallSteel);
            if (detail)
            {
                for (int i = -1; i <= 1; i++)
                    mesh.AddCylinder(new Vector3(subX + 1.6f + i * 0.55f, baseY + 2.35f, rearZ), 0.12f, 0.09f, 0.9f, 6, VnPaintWhite, true, VnPaintWhite);
            }

            // 2. Fire-fighting water tank (Bồn nước PCCC) + pump house at rear-center.
            float tankX = -width * 0.05f;
            float tankRadius = width >= 120f ? 3.8f : 2.8f;
            float tankHeight = width >= 120f ? 6.4f : 5.2f;
            AddKcnTank(mesh, tankX, baseY, rearZ, tankRadius, tankHeight, VnTankBlue, detail);
            mesh.AddBox(new Vector3(tankX + tankRadius + 2.4f, baseY + 1.65f, rearZ),
                new Vector3(3.8f, 3.2f, 3.2f), VnOfficeWhite, VnRoofRed, topSurface: BuildingSurface.Roof);

            // 3. Chimneys / Cooling towers at rear-right depending on plant type.
            float utilX = width * 0.28f;
            if (model is BuildingModel.VnMechanicalPlant or BuildingModel.VnIndustrialComplex)
            {
                // Industrial exhaust stack(s) with red/white aviation safety bands.
                float stackH = model == BuildingModel.VnIndustrialComplex ? 22f : 16f;
                AddIndustrialStack(mesh, utilX, rearZ, stackH, detail);
                if (model == BuildingModel.VnIndustrialComplex)
                    AddIndustrialStack(mesh, utilX + 6.5f, rearZ, stackH * 0.86f, detail);
            }

            if (model is BuildingModel.VnFoodFactory or BuildingModel.VnElectronicsPlant or BuildingModel.VnIndustrialComplex)
            {
                // Cooling towers (tháp giải nhiệt).
                float ctX = model == BuildingModel.VnIndustrialComplex ? utilX - 10f : utilX;
                int towerCount = model == BuildingModel.VnFoodFactory ? 2 : 3;
                for (int i = 0; i < towerCount; i++)
                {
                    float tx = ctX + i * 4.4f;
                    mesh.AddBox(new Vector3(tx, baseY + 2.1f, rearZ), new Vector3(3.6f, 4.2f, 3.6f), VnHallWallLight, VnRoofGray);
                    mesh.AddCylinder(new Vector3(tx, baseY + 4.2f, rearZ), 1.35f, 1.15f, 1.1f, 10, VnFenceSteel, true, VnDarkMetal);
                    if (!detail) continue;
                    for (int slat = 0; slat < 6; slat++)
                        mesh.AddBox(new Vector3(tx, baseY + 0.85f + slat * 0.36f, rearZ + 1.84f),
                            new Vector3(3.0f, 0.20f, 0.14f), VnDarkMetal, VnShutterSteel);
                    mesh.AddBox(new Vector3(tx, baseY + 5.32f, rearZ), new Vector3(1.90f, 0.08f, 0.13f), VnFenceSteel, VnTankSilver);
                    mesh.AddBox(new Vector3(tx, baseY + 5.32f, rearZ), new Vector3(0.13f, 0.08f, 1.90f), VnFenceSteel, VnTankSilver);
                }
            }
        }

        private static void AddKcnTank(MeshBuilder mesh, float x, float y, float z, float radius, float height,
            Color32 shell, bool detail)
        {
            int sides = detail ? 14 : 8;
            mesh.AddCylinder(new Vector3(x, y, z), radius * 1.04f, radius * 1.04f, 0.17f, sides,
                KcnPlinth, false, VnFenceConcrete);
            mesh.AddCylinder(new Vector3(x, y + 0.17f, z), radius, radius, height - 0.55f, sides,
                Darken(shell, 0.78f), shell, false, VnTankSilver);
            mesh.AddCylinder(new Vector3(x, y + height - 0.38f, z), radius, radius * 0.68f, 0.38f, sides,
                shell, true, VnTankSilver);
            if (!detail) return;
            for (int i = 1; i < 3; i++)
                mesh.AddCylinder(new Vector3(x, y + i * height / 3f, z), radius + 0.035f, radius + 0.035f, 0.064f,
                    sides, Darken(shell, 0.81f), false, VnTankSilver);
            for (int side = -1; side <= 1; side += 2)
                mesh.AddBox(new Vector3(x + side * 0.23f, y + (height - 0.30f) * 0.50f, z + radius + 0.03f),
                    new Vector3(0.048f, height - 0.30f, 0.055f), VnFenceSteel, VnTankSilver);
            for (float h = 0.45f; h < height - 0.48f; h += 0.38f)
                mesh.AddBox(new Vector3(x, y + h, z + radius + 0.05f), new Vector3(0.46f, 0.045f, 0.055f),
                    VnFenceSteel, VnTankSilver);
        }

        private static void AddIndustrialStack(MeshBuilder mesh, float x, float z, float stackH, bool detail)
        {
            mesh.AddCylinder(new Vector3(x, 0.06f, z), 1.35f, 0.85f, stackH, 10, VnHallWallSteel, true, VnDarkMetal);
            if (!detail) return;
            mesh.AddCylinder(new Vector3(x, stackH * 0.72f, z), 1.02f, 0.96f, 1.4f, 10, VnBarrierRed, false, VnBarrierRed);
            mesh.AddCylinder(new Vector3(x, stackH * 0.86f, z), 0.94f, 0.89f, 1.4f, 10, VnPaintWhite, false, VnPaintWhite);
        }
    }
}
