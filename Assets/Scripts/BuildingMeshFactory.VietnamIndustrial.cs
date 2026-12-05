using System;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 VnConcretePad = new Color32(176, 178, 173, 255);
        private static readonly Color32 VnRoadAsphalt = new Color32(92, 97, 102, 255);
        private static readonly Color32 VnParkingAsphalt = new Color32(78, 84, 90, 255);
        private static readonly Color32 VnPaintWhite = new Color32(236, 238, 234, 255);
        private static readonly Color32 VnPaintYellow = new Color32(232, 188, 72, 255);
        private static readonly Color32 VnFenceConcrete = new Color32(194, 196, 190, 255);
        private static readonly Color32 VnFenceSteel = new Color32(76, 94, 108, 255);
        private static readonly Color32 VnGrassBed = new Color32(84, 138, 74, 255);
        private static readonly Color32 VnTreeCrown = new Color32(62, 114, 58, 255);
        private static readonly Color32 VnTreeTrunk = new Color32(108, 82, 58, 255);
        private static readonly Color32 VnOfficeWhite = new Color32(226, 230, 232, 255);
        private static readonly Color32 VnOfficeBlueGlass = new Color32(62, 118, 152, 255);
        private static readonly Color32 VnOfficeAccent = new Color32(46, 86, 126, 255);
        private static readonly Color32 VnHallWallLight = new Color32(204, 210, 214, 255);
        private static readonly Color32 VnHallWallSteel = new Color32(168, 178, 184, 255);
        private static readonly Color32 VnRoofBlue = new Color32(52, 102, 148, 255);
        private static readonly Color32 VnRoofGreen = new Color32(56, 118, 92, 255);
        private static readonly Color32 VnRoofGray = new Color32(114, 124, 132, 255);
        private static readonly Color32 VnRoofRed = new Color32(148, 68, 58, 255);
        private static readonly Color32 VnShutterSteel = new Color32(124, 134, 142, 255);
        private static readonly Color32 VnDarkMetal = new Color32(48, 56, 62, 255);
        private static readonly Color32 VnBarrierRed = new Color32(202, 56, 48, 255);
        private static readonly Color32 VnTankBlue = new Color32(66, 122, 162, 255);
        private static readonly Color32 VnTankSilver = new Color32(188, 196, 200, 255);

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
            BuildProductionHalls(mesh, model, width, depth, height, detail);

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

            // Center aisle dashed guide line.
            float aisleZ = (z0 + z1) * 0.5f;
            mesh.AddFlatQuad(x0 + 1.2f, aisleZ - 0.08f, x1 - 1.2f, aisleZ + 0.08f, 0.075f, VnPaintYellow);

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
            // Corrugated steel roof deck.
            mesh.AddBox(new Vector3(cx, 2.85f, cz), new Vector3(w, 0.22f, d), VnHallWallSteel, roofColor, topSurface: BuildingSurface.Roof);

            int postsX = Math.Max(2, (int)(w / 4.5f) + 1);
            for (int i = 0; i < postsX; i++)
            {
                float px = cx - w * 0.46f + (postsX > 1 ? i * (w * 0.92f) / (postsX - 1) : 0f);
                mesh.AddBox(new Vector3(px, 1.42f, cz - d * 0.44f), new Vector3(0.22f, 2.8f, 0.22f), VnFenceSteel, VnFenceSteel);
                mesh.AddBox(new Vector3(px, 1.42f, cz + d * 0.44f), new Vector3(0.22f, 2.8f, 0.22f), VnFenceSteel, VnFenceSteel);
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

            // Gate pillars and overhead company welcome arch.
            mesh.AddBox(new Vector3(gateLeft - 0.45f, 2.2f, fenceZ), new Vector3(0.9f, 4.4f, 0.9f), VnOfficeWhite, VnOfficeAccent);
            mesh.AddBox(new Vector3(gateRight + 0.45f, 2.2f, fenceZ), new Vector3(0.9f, 4.4f, 0.9f), VnOfficeWhite, VnOfficeAccent);
            mesh.AddBox(new Vector3(gateX, 4.55f, fenceZ), new Vector3(gateW + 2.2f, 0.95f, 0.75f), VnOfficeAccent, VnRoofBlue);
            if (detail)
                mesh.AddBox(new Vector3(gateX, 4.55f, fenceZ + 0.4f), new Vector3(gateW * 0.72f, 0.42f, 0.08f), VnPaintWhite, VnPaintWhite);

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

            // Boom barrier (Barie) across the main gate.
            float barieZ = fenceZ - 1.6f;
            mesh.AddBox(new Vector3(gateRight - 0.35f, 0.6f, barieZ), new Vector3(0.45f, 1.15f, 0.45f), VnPaintYellow, VnDarkMetal);
            float armLen = Math.Min(gateW * 0.62f, 6.2f);
            float armCenterX = gateRight - 0.55f - armLen * 0.5f;
            mesh.AddBox(new Vector3(armCenterX, 1.02f, barieZ), new Vector3(armLen, 0.14f, 0.12f), VnBarrierRed, VnPaintWhite);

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

            // Concrete plinth base + upper steel fence panel.
            mesh.AddBox(new Vector3(cx, 0.52f, cz), new Vector3(w, 0.96f, d), VnFenceConcrete, VnFenceConcrete);
            mesh.AddBox(new Vector3(cx, 1.55f, cz), new Vector3(alongX ? w : 0.14f, 1.10f, alongX ? 0.14f : d), VnFenceSteel, VnFenceSteel);

            if (!detail) return;
            float span = alongX ? lenX : lenZ;
            int posts = Math.Max(2, (int)(span / 8f) + 1);
            for (int i = 0; i < posts; i++)
            {
                float t = posts > 1 ? i / (float)(posts - 1) : 0.5f;
                float px = x0 + (x1 - x0) * t;
                float pz = z0 + (z1 - z0) * t;
                mesh.AddBox(new Vector3(px, 1.15f, pz), new Vector3(0.36f, 2.25f, 0.36f), VnFenceConcrete, VnFenceConcrete);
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
            float officeH = storeys * 3.55f;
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

            // Main executive office volume.
            mesh.AddBox(new Vector3(officeX, officeH * 0.5f + 0.05f, officeZ),
                new Vector3(officeW, officeH, officeD), VnOfficeWhite, VnRoofGray,
                wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            // Rooftop parapet & accent fascia band.
            mesh.AddBox(new Vector3(officeX, officeH + 0.35f, officeZ),
                new Vector3(officeW + 0.4f, 0.65f, officeD + 0.4f), accent, VnRoofGray, topSurface: BuildingSurface.Roof);

            // Front entrance canopy (sảnh đón có mái che) facing +Z (toward road).
            float frontZ = officeZ + officeD * 0.5f;
            float canopyW = Math.Min(officeW * 0.48f, 9.5f);
            mesh.AddBox(new Vector3(officeX, 3.65f, frontZ + 1.65f),
                new Vector3(canopyW, 0.36f, 3.3f), accent, VnOfficeWhite);
            mesh.AddBox(new Vector3(officeX - canopyW * 0.42f, 1.8f, frontZ + 2.9f),
                new Vector3(0.32f, 3.55f, 0.32f), VnOfficeWhite, VnOfficeWhite);
            mesh.AddBox(new Vector3(officeX + canopyW * 0.42f, 1.8f, frontZ + 2.9f),
                new Vector3(0.32f, 3.55f, 0.32f), VnOfficeWhite, VnOfficeWhite);

            // Continuous horizontal glass curtain bands on each floor.
            for (int floor = 0; floor < storeys; floor++)
            {
                float fy = 0.05f + floor * 3.55f + 2.0f;
                float glassH = floor == 0 ? 2.4f : 1.75f;
                mesh.AddBox(new Vector3(officeX, fy, frontZ + 0.06f),
                    new Vector3(officeW * 0.88f, glassH, 0.14f), VnOfficeBlueGlass, VnOfficeBlueGlass,
                    wallSurface: BuildingSurface.Glazing);
                if (detail)
                {
                    mesh.AddBox(new Vector3(officeX, fy, officeZ - officeD * 0.5f - 0.06f),
                        new Vector3(officeW * 0.82f, glassH, 0.12f), VnOfficeBlueGlass, VnOfficeBlueGlass,
                        wallSurface: BuildingSurface.Glazing);
                }
            }

            if (!detail) return;
            // Vertical glass mullions & rooftop HVAC units.
            int mullions = Math.Max(3, (int)(officeW / 3.2f));
            for (int i = 0; i <= mullions; i++)
            {
                float mx = officeX - officeW * 0.44f + i * (officeW * 0.88f) / mullions;
                mesh.AddBox(new Vector3(mx, officeH * 0.5f + 0.05f, frontZ + 0.14f),
                    new Vector3(0.14f, officeH - 0.6f, 0.12f), VnHallWallSteel, VnHallWallSteel);
            }
            mesh.AddBox(new Vector3(officeX - officeW * 0.25f, officeH + 1.15f, officeZ - officeD * 0.15f),
                new Vector3(2.8f, 1.1f, 2.2f), VnHallWallSteel, VnOfficeWhite);
            mesh.AddBox(new Vector3(officeX + officeW * 0.22f, officeH + 1.0f, officeZ - officeD * 0.18f),
                new Vector3(2.2f, 0.85f, 1.8f), VnHallWallSteel, VnOfficeWhite);
        }

        private static void BuildProductionHalls(MeshBuilder mesh, BuildingModel model,
            float width, float depth, float height, bool detail)
        {
            float hallCenterZ = -depth * 0.16f;
            float hallMaxD = depth * 0.36f;

            switch (model)
            {
                case BuildingModel.VnMechanicalPlant:
                    AddSteelHall(mesh, -width * 0.04f, hallCenterZ, width * 0.72f, hallMaxD,
                        9.2f, VnHallWallSteel, VnRoofBlue, 3, true, detail);
                    break;

                case BuildingModel.VnGarmentFactory:
                    AddSteelHall(mesh, 0f, hallCenterZ, width * 0.78f, hallMaxD,
                        8.4f, VnHallWallLight, VnRoofGreen, 3, true, detail);
                    break;

                case BuildingModel.VnLogisticsCenter:
                    AddSteelHall(mesh, 0f, hallCenterZ, width * 0.82f, hallMaxD * 1.08f,
                        10.2f, VnHallWallLight, VnRoofBlue, 7, true, detail, elevatedDock: true);
                    break;

                case BuildingModel.VnFoodFactory:
                {
                    float w1 = width * 0.42f;
                    float w2 = width * 0.34f;
                    AddSteelHall(mesh, -width * 0.19f, hallCenterZ, w1, hallMaxD,
                        9.6f, VnOfficeWhite, VnRoofGreen, 4, true, detail, elevatedDock: true);
                    AddSteelHall(mesh, width * 0.23f, hallCenterZ, w2, hallMaxD * 0.92f,
                        8.8f, VnOfficeWhite, VnRoofBlue, 2, true, detail);
                    // Connecting hygiene corridor + stainless steel silos.
                    mesh.AddBox(new Vector3(width * 0.04f, 3.2f, hallCenterZ),
                        new Vector3(width * 0.08f, 6.2f, 6.5f), VnOfficeWhite, VnRoofGray);
                    mesh.AddCylinder(new Vector3(width * 0.43f, 0.06f, hallCenterZ - hallMaxD * 0.2f),
                        2.1f, 2.1f, 11.2f, 10, VnTankSilver, true, VnOfficeWhite);
                    mesh.AddCylinder(new Vector3(width * 0.43f, 0.06f, hallCenterZ + hallMaxD * 0.18f),
                        2.1f, 2.1f, 10.4f, 10, VnTankSilver, true, VnOfficeWhite);
                    break;
                }

                case BuildingModel.VnElectronicsPlant:
                {
                    float hw = width * 0.40f;
                    AddSteelHall(mesh, -width * 0.22f, hallCenterZ, hw, hallMaxD * 1.05f,
                        11.0f, VnOfficeWhite, VnRoofBlue, 5, true, detail, elevatedDock: true);
                    AddSteelHall(mesh, width * 0.22f, hallCenterZ, hw, hallMaxD * 1.05f,
                        11.0f, VnOfficeWhite, VnRoofGray, 5, true, detail, elevatedDock: true);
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
                        11.4f, VnHallWallSteel, VnRoofBlue, 4, true, detail, elevatedDock: true);
                    AddSteelHall(mesh, 0f, hallCenterZ, hw, hallMaxD * 1.05f,
                        12.0f, VnHallWallLight, VnRoofRed, 4, true, detail, elevatedDock: true);
                    AddSteelHall(mesh, width * 0.31f, hallCenterZ, hw, hallMaxD * 0.98f,
                        10.6f, VnHallWallSteel, VnRoofGray, 4, true, detail, elevatedDock: true);
                    break;
                }
            }
        }

        private static void AddSteelHall(MeshBuilder mesh, float cx, float cz, float w, float d, float wallH,
            Color32 wallColor, Color32 roofColor, int dockCount, bool ridgeVent, bool detail, bool elevatedDock = false)
        {
            float baseY = 0.06f;
            float roofRise = Math.Clamp(d * 0.085f, 1.8f, 3.4f);

            // Pre-engineered steel main body.
            mesh.AddBox(new Vector3(cx, baseY + wallH * 0.5f, cz), new Vector3(w, wallH, d),
                wallColor, wallColor, wallSurface: BuildingSurface.Panel);
            // Concrete lower dado wall (1.8m).
            mesh.AddBox(new Vector3(cx, baseY + 0.9f, cz), new Vector3(w + 0.14f, 1.8f, d + 0.14f),
                VnFenceConcrete, VnFenceConcrete);
            // Pitched corrugated metal gable roof.
            mesh.AddGableRoof(new Vector3(cx, baseY + wallH, cz), w, d, roofRise, 0.55f, roofColor, wallColor);

            // Roof ridge ventilator (cửa thông gió mái).
            if (ridgeVent)
            {
                float ventY = baseY + wallH + roofRise;
                mesh.AddBox(new Vector3(cx, ventY + 0.55f, cz), new Vector3(w * 0.76f, 0.85f, 2.2f),
                    VnHallWallSteel, roofColor, topSurface: BuildingSurface.Roof);
            }

            // Front container loading dock canopy (+Z face facing central truck apron).
            float frontZ = cz + d * 0.5f;
            float canopyW = w * 0.84f;
            float canopyD = elevatedDock ? 4.4f : 3.4f;
            float canopyY = elevatedDock ? 5.2f : 4.8f;
            mesh.AddBox(new Vector3(cx, canopyY, frontZ + canopyD * 0.5f),
                new Vector3(canopyW, 0.34f, canopyD), VnDarkMetal, roofColor, topSurface: BuildingSurface.Roof);

            // Elevated concrete dock platform if logistics / large plant.
            float sillY = baseY;
            if (elevatedDock)
            {
                sillY = baseY + 1.15f;
                mesh.AddBox(new Vector3(cx, baseY + 0.575f, frontZ + 1.1f),
                    new Vector3(canopyW, 1.15f, 2.2f), VnFenceConcrete, VnConcretePad);
            }

            // Rolling shutter doors (cửa cuốn) & dock bays.
            float doorW = Math.Min(3.8f, (canopyW / Math.Max(1, dockCount)) * 0.62f);
            float doorH = elevatedDock ? 3.4f : 4.0f;
            for (int i = 0; i < dockCount; i++)
            {
                float bx = cx - canopyW * 0.5f + (i + 0.5f) * (canopyW / dockCount);
                mesh.AddBox(new Vector3(bx, sillY + doorH * 0.5f, frontZ + 0.14f),
                    new Vector3(doorW + 0.35f, doorH + 0.25f, 0.24f), VnDarkMetal, VnDarkMetal);
                mesh.AddBox(new Vector3(bx, sillY + doorH * 0.5f, frontZ + 0.26f),
                    new Vector3(doorW, doorH, 0.12f), VnShutterSteel, VnShutterSteel);

                if (detail)
                {
                    // Yellow safety bollards beside each loading bay.
                    mesh.AddBox(new Vector3(bx - doorW * 0.55f, baseY + 0.55f, frontZ + 2.4f),
                        new Vector3(0.22f, 1.1f, 0.22f), VnPaintYellow, VnPaintYellow);
                    mesh.AddBox(new Vector3(bx + doorW * 0.55f, baseY + 0.55f, frontZ + 2.4f),
                        new Vector3(0.22f, 1.1f, 0.22f), VnPaintYellow, VnPaintYellow);
                }
            }

            if (!detail) return;
            // Clerestory daylight window bands along front & rear walls.
            mesh.AddBox(new Vector3(cx, baseY + wallH - 1.45f, frontZ + 0.12f),
                new Vector3(w * 0.88f, 1.15f, 0.12f), VnOfficeBlueGlass, VnOfficeBlueGlass,
                wallSurface: BuildingSurface.Glazing);
            mesh.AddBox(new Vector3(cx, baseY + wallH - 1.45f, cz - d * 0.5f - 0.12f),
                new Vector3(w * 0.88f, 1.15f, 0.12f), VnOfficeBlueGlass, VnOfficeBlueGlass,
                wallSurface: BuildingSurface.Glazing);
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
            mesh.AddCylinder(new Vector3(tankX, baseY, rearZ), tankRadius, tankRadius, tankHeight, 12, VnTankBlue, true, VnTankSilver);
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
                    mesh.AddCylinder(new Vector3(tx, baseY + 4.2f, rearZ), 1.35f, 1.15f, 1.1f, 10, VnDarkMetal, true, VnDarkMetal);
                }
            }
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
