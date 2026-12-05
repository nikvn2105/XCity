using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 QuayConcrete = new Color32(154, 152, 143, 255);
        private static readonly Color32 QuayConcreteLight = new Color32(187, 184, 173, 255);
        private static readonly Color32 QuayConcreteDark = new Color32(103, 103, 96, 255);
        private static readonly Color32 QuayAsphalt = new Color32(67, 72, 75, 255);
        private static readonly Color32 QuaySteel = new Color32(43, 47, 54, 255);
        private static readonly Color32 QuaySteelLight = new Color32(132, 144, 149, 255);
        private static readonly Color32 QuayFender = new Color32(32, 34, 38, 255);
        private static readonly Color32 QuaySafety = new Color32(201, 163, 70, 255);
        private static readonly Color32 QuayCraneRed = new Color32(157, 66, 55, 255);
        private static readonly Color32 QuayCraneRedDark = new Color32(113, 57, 49, 255);
        private static readonly Color32 QuayRtgOrange = new Color32(186, 130, 58, 255);
        private static readonly Color32 QuayWaterBlue = new Color32(61, 94, 109, 255);
        private static readonly Color32 QuayRoofBlue = new Color32(76, 112, 126, 255);
        private static readonly Color32 QuayGlass = new Color32(48, 68, 79, 255);
        private static readonly Color32 QuayGlassGlow = new Color32(174, 144, 99, 0);
        private static readonly Color32 QuayBarrierRed = new Color32(166, 65, 56, 255);
        private static readonly Color32 QuayWhite = new Color32(211, 211, 201, 255);
        private static readonly Color32 QuayWood = new Color32(139, 108, 78, 255);
        private static readonly Color32 QuayWoodDark = new Color32(90, 72, 58, 255);
        private static readonly Color32 QuayFoliage = new Color32(70, 105, 71, 255);
        private static readonly Color32 QuayFoliageLight = new Color32(97, 128, 84, 255);
        private static readonly Color32 QuayTrunk = new Color32(92, 74, 61, 255);
        private static readonly Color32 QuayNightLamp = new Color32(255, 224, 152, 0);

        internal static readonly Color32[] PortContainerColors =
        {
            new Color32(178, 56, 42, 255),
            new Color32(36, 108, 152, 255),
            new Color32(208, 152, 48, 255),
            new Color32(46, 124, 96, 255),
            new Color32(44, 68, 114, 255),
            new Color32(218, 98, 40, 255),
            new Color32(226, 228, 226, 255)
        };

        private static readonly float[] CargoStackCenterX = { -46f, -26f, -6f, 14f };
        private static readonly float[] CargoLanePiers = { -16f, -6f, 4f, 14f };

        internal static readonly float[] CargoPortCraneX = { -36f, 0f, 36f };

        internal static void BuildMarinePort(MeshBuilder mesh, BuildingModel model, Vector3 center,
            int turns, float cellSize, bool detail, float waterLevelOffset = 0f)
        {
            BuildingFootprint size = BuildingCatalog.Footprint(model);
            float width = size.Width * cellSize, depth = size.Depth * cellSize;
            float front = depth * 0.5f;
            mesh.SetFrame(center + Vector3.up * BuildingVisual.BaseHeight, turns);

            float water = waterLevelOffset + WaterSurface.SeaLevel - center.y - BuildingVisual.BaseHeight;
            float wallBottom = Mathf.Min(-4.5f, water - 3.2f);
            float wallHeight = 0.25f - wallBottom;

            Box(mesh, 0f, 0.12f, 0f, width - 0.12f, 0.28f, depth - 0.12f, QuayAsphalt);
            AddQuayWall(mesh, width, front, wallBottom, wallHeight, water, detail);

            if (model == BuildingModel.CargoPort)
                BuildCargoPort1to1(mesh, width, depth, front, detail);
            else if (model == BuildingModel.FerryTerminal)
                BuildFerryTerminal1to1(mesh, width, depth, front, water, detail);
            else
                BuildMarina1to1(mesh, width, depth, front, water, detail);

            if (detail)
            {
                // Mooring bollards & black rubber marine fenders along full sea wall
                int stations = Mathf.Max(6, Mathf.RoundToInt(width / 8f));
                for (int i = 0; i < stations; i++)
                {
                    float bx = -width * 0.5f + (i + 0.5f) * (width / stations);
                    if (model == BuildingModel.FerryTerminal && Mathf.Abs(bx) < 11.5f) continue;
                    Box(mesh, bx, 0.46f, front - 0.65f, 0.72f, 0.10f, 0.50f, QuaySteel);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var bitt = new Vector3(bx + side * .18f, .50f, front - .65f);
                        mesh.AddCylinder(bitt, .11f, .11f, .28f, 6, QuayFender, false, QuaySteel);
                        mesh.AddCylinder(bitt + Vector3.up * .27f, .15f, .14f, .06f, 6, QuaySteel, true, QuaySteelLight);
                    }

                    Box(mesh, bx, -.35f, front + .04f, 1.65f, 1.18f, .10f, QuaySteel);
                    var rubber = new Vector3(bx, -.35f, front + .22f);
                    mesh.AddBox(rubber, new Vector3(1.45f, 1.05f, .42f), QuayFender, QuayFender, bottom: true);
                    Box(mesh, bx, -.35f, front + .43f, 1.06f, .78f, .03f, QuaySteel);
                }
            }
            mesh.SetFrame(Vector3.zero, 0);
        }

        private static void AddQuayWall(MeshBuilder mesh, float width, float front, float bottom, float height, float water, bool detail)
        {
            float half = width * .5f;
            mesh.AddBox(new Vector3(0f, bottom + height * .5f, front - 1.1f), new Vector3(width, height, 2.2f),
                QuayConcreteDark, QuayConcrete, wallSurface: BuildingSurface.Masonry);
            mesh.AddBox(new Vector3(0f, .24f, front - 1f), new Vector3(width, .34f, 2f),
                QuayConcrete, QuayConcreteLight, wallSurface: BuildingSurface.Masonry);
            float washY = Mathf.Clamp(water + .48f, bottom + .12f, -.42f);
            var waterline = new Color32(71, 86, 82, 255);
            var splash = new Color32(109, 112, 102, 255);
            mesh.AddQuadColors(new Vector3(-half, bottom, front + .003f), new Vector3(half, bottom, front + .003f),
                new Vector3(half, washY, front + .003f), new Vector3(-half, washY, front + .003f),
                waterline, waterline, splash, splash, Vector3.forward, BuildingSurface.Masonry);
            if (!detail) return;

            mesh.AddFlatQuad(-half + .08f, front - .31f, half - .08f, front - .05f, .416f, QuaySafety);
            for (float joint = -half + 4f; joint < half - .1f; joint += 4f)
            {
                float z = front + .008f;
                mesh.AddQuad(new Vector3(joint - .025f, bottom, z), new Vector3(joint + .025f, bottom, z),
                    new Vector3(joint + .025f, .08f, z), new Vector3(joint - .025f, .08f, z),
                    Vector3.forward, new Color32(83, 85, 80, 255), BuildingSurface.Masonry);
            }
        }

        private static void BuildCargoPort1to1(MeshBuilder mesh, float width, float depth, float front, bool detail)
        {
            // Reinforced concrete quay apron + container yard slab
            Box(mesh, 0f, 0.22f, front - 8.5f, width - 0.4f, 0.24f, 15.5f, QuayConcrete);
            Box(mesh, -10f, 0.20f, -3.5f, width - 26f, 0.20f, 34f, QuayConcreteLight);

            // Twin heavy steel STS crane rails running full length of 128m quay (12m gauge)
            float railSeaZ = front - 2.2f;
            float railLandZ = front - 14.2f;
            Box(mesh, 0f, 0.38f, railSeaZ, width - 2.4f, 0.12f, 0.34f, QuaySteel);
            Box(mesh, 0f, 0.38f, railLandZ, width - 2.4f, 0.12f, 0.34f, QuaySteel);

            // 3 International A-Frame STS Gantry Cranes (~35.5m tall, Red-White livery)
            for (int c = 0; c < CargoPortCraneX.Length; c++)
                BuildStsGantryCrane(mesh, CargoPortCraneX[c], railSeaZ, railLandZ, front, detail);

            // Dedicated crane handover transfer pads (between yard and cranes)
            for (int c = 0; c < CargoPortCraneX.Length; c++)
            {
                float px = CargoPortCraneX[c];
                float pz = front - 19.5f;
                Box(mesh, px, 0.31f, pz, 14.5f, 0.05f, 4.2f, QuayConcreteDark);
                if (detail)
                {
                    Box(mesh, px, 0.34f, pz - 1.95f, 14.5f, 0.04f, 0.22f, QuaySafety);
                    Box(mesh, px, 0.34f, pz + 1.95f, 14.5f, 0.04f, 0.22f, QuaySafety);
                }
            }

            // Structured 40ft container stack blocks (4 blocks, realistic 12m x 2.5m x 2.6m containers)
            int rowsPerBlock = detail ? 5 : 4;
            for (int b = 0; b < CargoStackCenterX.Length; b++)
            {
                float bx = CargoStackCenterX[b];
                if (detail)
                    Box(mesh, bx, 0.31f, -3.5f, 15.6f, 0.03f, 20.5f, QuayConcreteDark);
                for (int r = 0; r < rowsPerBlock; r++)
                {
                    float cz = -11.5f + r * 3.85f;
                    int stack = 2 + ((b * 3 + r * 5) % 3);
                    for (int tier = 0; tier < stack; tier++)
                    {
                        var col = PortContainerColors[(b * 2 + r + tier) % PortContainerColors.Length];
                        float cy = 0.32f + 1.30f + tier * 2.62f;
                        Box(mesh, bx, cy, cz, 12.2f, 2.56f, 2.48f, col);
                        if (detail && tier == stack - 1)
                            AddContainerFinish(mesh, bx, cy, cz, col);
                    }
                }
            }

            // 2 Yellow-Orange Rubber-Tyred Gantry (RTG) cranes straddling container blocks
            BuildRtgYardCrane(mesh, -26f, -3.5f, detail);
            BuildRtgYardCrane(mesh, 14f, -3.5f, detail);

            // 3-storey glass Port Operations Control Building (east end of yard)
            BuildPortOperationsBuilding(mesh, width * 0.5f - 15f, -9.5f, detail);

            // 4-lane Container Truck Gatehouse, Canopy & Barrier Arms (road-facing back edge)
            BuildCargoGatehouse(mesh, -6f, -front + 4.8f, detail);

            // 4 High-Mast Port Floodlight Towers (24m tall, night glow alpha = 0)
            if (detail)
            {
                BuildHighMastFloodlight(mesh, -58f, -18f, 24f);
                BuildHighMastFloodlight(mesh, -16f, -18f, 24f);
                BuildHighMastFloodlight(mesh, 28f, -18f, 24f);
                BuildHighMastFloodlight(mesh, 58f, 12f, 24f);
            }
        }

        private static void AddContainerFinish(MeshBuilder mesh, float x, float y, float z, Color32 paint)
        {
            var roof = Color32.Lerp(paint, QuayWhite, .18f);
            var recess = Color32.Lerp(paint, QuayFender, .28f);
            mesh.AddFlatQuad(x - 5.9f, z - 1.13f, x + 5.9f, z + 1.13f, y + 1.284f, roof);
            for (int side = -1; side <= 1; side += 2)
            {
                float face = z + side * 1.244f;
                Vector3 outward = Vector3.forward * side;
                for (int rib = -4; rib <= 4; rib++)
                {
                    float u = x + rib * 1.18f;
                    mesh.AddQuad(new Vector3(u - .035f, y - 1.05f, face), new Vector3(u + .035f, y - 1.05f, face),
                        new Vector3(u + .035f, y + 1.02f, face), new Vector3(u - .035f, y + 1.02f, face),
                        outward, recess, BuildingSurface.Panel);
                }
            }
            Box(mesh, x + 6.11f, y, z - .46f, .06f, 2.22f, .045f, QuaySteelLight);
            Box(mesh, x + 6.11f, y, z + .46f, .06f, 2.22f, .045f, QuaySteelLight);
        }

        private static void BuildStsGantryCrane(MeshBuilder mesh, float x, float railSeaZ, float railLandZ, float front, bool detail)
        {
            const float halfSpanX = 7.4f;
            float midZ = (railSeaZ + railLandZ) * 0.5f;
            float railGauge = railSeaZ - railLandZ;

            // Sill beams & bogie wheel assemblies riding on both crane rails
            for (int side = -1; side <= 1; side += 2)
            {
                float lx = x + side * halfSpanX;
                Box(mesh, lx, 1.15f, railSeaZ, 2.4f, 1.45f, 1.85f, QuaySteel);
                Box(mesh, lx, 1.15f, railLandZ, 2.4f, 1.45f, 1.85f, QuaySteel);
                Box(mesh, lx, 1.35f, midZ, 1.45f, 1.10f, railGauge + 1.6f, QuayCraneRedDark);
                if (detail)
                {
                    Box(mesh, lx, 0.55f, railSeaZ, 2.75f, 0.35f, 0.70f, QuaySafety);
                    Box(mesh, lx, 0.55f, railLandZ, 2.75f, 0.35f, 0.70f, QuaySafety);
                }

                // 4 Main A-frame portal legs rising from y=1.8m to portal girder y=23.0m
                BuildSlantedStrut(mesh, new Vector3(lx, 1.8f, railSeaZ), new Vector3(lx, 23.0f, railSeaZ - 1.4f), 1.15f, QuayCraneRed);
                BuildSlantedStrut(mesh, new Vector3(lx, 1.8f, railLandZ), new Vector3(lx, 23.0f, railLandZ + 1.4f), 1.15f, QuayCraneRed);
                // Crisp white accent band on portal legs
                Box(mesh, lx, 12.8f, railSeaZ - 0.7f, 1.24f, 2.2f, 1.24f, QuayWhite);
                Box(mesh, lx, 12.8f, railLandZ + 0.7f, 1.24f, 2.2f, 1.24f, QuayWhite);
                // Mid-level horizontal tie beam (high clearance for container trucks below)
                Box(mesh, lx, 11.2f, midZ, 0.85f, 0.95f, railGauge - 1.2f, QuayCraneRed);

                // Upper A-frame apex legs rising from y=23.0m to apex y=35.4m
                BuildSlantedStrut(mesh, new Vector3(lx, 23.0f, railSeaZ - 1.4f), new Vector3(lx, 35.4f, midZ + 0.8f), 0.92f, QuayCraneRed);
                BuildSlantedStrut(mesh, new Vector3(lx, 23.0f, railLandZ + 1.4f), new Vector3(lx, 35.4f, midZ + 0.8f), 0.92f, QuayWhite);

                // Twin cantilevered STS box-girder boom (backreach z=front-26 .. waterside tip z=front+22)
                float boomStartZ = front - 25.0f;
                float boomEndZ = front + 22.0f;
                float boomLen = boomEndZ - boomStartZ;
                float boomCenterZ = (boomStartZ + boomEndZ) * 0.5f;
                Box(mesh, lx * 1f - side * 0.65f, 23.8f, boomCenterZ, 1.05f, 1.55f, boomLen, QuayWhite);
                Box(mesh, lx * 1f - side * 0.65f, 23.0f, boomCenterZ, 1.10f, 0.22f, boomLen, QuaySafety);

                // Tension forestays & backstays from apex tower to boom
                if (detail)
                {
                    Vector3 apex = new Vector3(lx - side * 0.45f, 35.2f, midZ + 0.8f);
                    BuildSlantedStrut(mesh, apex, new Vector3(lx - side * 0.65f, 24.4f, front + 19.5f), 0.24f, QuaySteel);
                    BuildSlantedStrut(mesh, apex, new Vector3(lx - side * 0.65f, 24.4f, front + 8.5f), 0.22f, QuaySteel);
                    BuildSlantedStrut(mesh, apex, new Vector3(lx - side * 0.65f, 24.4f, front - 23.0f), 0.24f, QuaySteel);
                }
            }

            // Transverse portal cross-girders & apex crown
            Box(mesh, x, 22.8f, railSeaZ - 1.4f, halfSpanX * 2f + 1.4f, 1.65f, 1.55f, QuayCraneRed);
            Box(mesh, x, 22.8f, railLandZ + 1.4f, halfSpanX * 2f + 1.4f, 1.65f, 1.55f, QuayCraneRed);
            Box(mesh, x, 35.4f, midZ + 0.8f, halfSpanX * 2f + 1.2f, 1.25f, 1.65f, QuayCraneRed);
            if (detail)
                Box(mesh, x, 35.4f, midZ + 0.8f, halfSpanX * 1.1f, 1.30f, 1.70f, QuayWhite);

            // Machinery house & rear counterweight box
            Box(mesh, x, 26.8f, midZ - 1.2f, halfSpanX * 1.65f, 4.4f, 7.6f, QuayWhite);
            Box(mesh, x, 29.1f, midZ - 1.2f, halfSpanX * 1.72f, 0.42f, 8.0f, QuayCraneRed);
            Box(mesh, x, 25.4f, front - 24.2f, halfSpanX * 1.55f, 2.2f, 2.6f, QuayCraneRedDark);

            // Boom tip & backreach safety bumpers
            Box(mesh, x, 23.8f, front + 22.1f, halfSpanX * 1.9f, 1.60f, 0.75f, QuayCraneRed);
            Box(mesh, x, 23.8f, front - 25.1f, halfSpanX * 1.9f, 1.60f, 0.75f, QuayCraneRed);
        }

        private static void BuildRtgYardCrane(MeshBuilder mesh, float x, float z, bool detail)
        {
            const float halfSpanZ = 10.6f;
            const float legSpreadX = 4.6f;
            for (int side = -1; side <= 1; side += 2)
            {
                float lz = z + side * halfSpanZ;
                // Heavy rubber-tyred bogie beam
                Box(mesh, x, 1.25f, lz, 11.2f, 1.10f, 1.35f, QuayRtgOrange);
                if (detail)
                {
                    for (int w = -1; w <= 1; w += 2)
                    {
                        Box(mesh, x + w * 4.2f, 0.78f, lz, 1.55f, 1.55f, 1.65f, QuayFender);
                        Box(mesh, x + w * 2.2f, 0.78f, lz, 1.55f, 1.55f, 1.65f, QuayFender);
                    }
                }
                // Twin upright steel portal columns
                Box(mesh, x - legSpreadX, 8.6f, lz, 0.85f, 14.2f, 0.90f, QuayRtgOrange);
                Box(mesh, x + legSpreadX, 8.6f, lz, 0.85f, 14.2f, 0.90f, QuayRtgOrange);
                // Top sill beam
                Box(mesh, x, 15.8f, lz, legSpreadX * 2f + 1.4f, 1.15f, 1.05f, QuayRtgOrange);
            }
            // Overhead spanning bridge girders + trolley cab
            Box(mesh, x - legSpreadX * 0.5f, 16.4f, z, 1.05f, 1.35f, halfSpanZ * 2f + 1.6f, QuayRtgOrange);
            Box(mesh, x + legSpreadX * 0.5f, 16.4f, z, 1.05f, 1.35f, halfSpanZ * 2f + 1.6f, QuayRtgOrange);
            Box(mesh, x, 15.4f, z - 2.5f, 4.4f, 1.25f, 2.8f, QuaySteel);
            if (detail)
            {
                Box(mesh, x + 2.6f, 14.1f, z - 2.5f, 1.45f, 1.65f, 1.75f, QuayWhite);
                Box(mesh, x + 2.6f, 14.2f, z - 1.6f, 1.30f, 0.90f, 0.12f, QuayGlass);
                Box(mesh, x, 11.4f, z - 2.5f, 8.2f, 0.65f, 2.2f, QuaySafety);
            }
        }

        private static void BuildPortOperationsBuilding(MeshBuilder mesh, float x, float z, bool detail)
        {
            mesh.AddBox(new Vector3(x, .51f, z), new Vector3(18f, .50f, 13.6f), QuayConcreteDark, QuayConcrete,
                wallSurface: BuildingSurface.Masonry);
            Box(mesh, x, 5.83f, z, 16.4f, 10.15f, 12.1f, QuaySteel);
            for (int floor = 0; floor < 3; floor++)
            {
                float floorY = .75f + floor * 3.45f;
                Box(mesh, x, floorY + .31f, z, 18f, .62f, 13.6f, QuayWhite);
                for (int side = -1; side <= 1; side += 2)
                {
                    AddPortGlazing(mesh, x, z + side * 6.49f, floorY + .62f, 17.2f, 2.72f, detail ? 8 : 4, side, false, detail, floor);
                    AddPortGlazing(mesh, z, x + side * 8.69f, floorY + .62f, 12.3f, 2.72f, detail ? 5 : 3, side, true, detail, floor);
                }
            }

            for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; j += 2)
                Box(mesh, x + i * 8.65f, 5.79f, z + j * 6.43f, .72f, 10.2f, .72f, QuayConcrete);

            mesh.AddBox(new Vector3(x, 11.05f, z), new Vector3(19.7f, .72f, 15.4f), QuayWaterBlue, QuaySteelLight,
                bottom: true, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
            Box(mesh, x, 3.65f, z - 7.65f, 7.6f, .21f, 2.84f, QuaySteel);
            Box(mesh, x, .39f, z - 7.53f, 7.3f, .23f, 1.64f, QuayConcreteLight);
            if (detail)
            {
                Box(mesh, x + 3.5f, 12.19f, z - 1.5f, 4.2f, 1.67f, 4.2f, QuayConcreteLight);
                Box(mesh, x + 3.5f, 15.05f, z - 1.5f, .40f, 4.1f, .40f, QuaySteelLight);
                Box(mesh, x + 3.5f, 17.1f, z - 1.5f, 3.2f, .31f, .43f, QuayWhite);
                AddMarineRoofEquipment(mesh, x - 4.5f, 11.42f, z + 1.9f);
                for (int side = -1; side <= 1; side += 2)
                {
                    Box(mesh, x, 11.83f, z + side * 7.53f, 19.3f, .82f, .20f, QuaySteel);
                    Box(mesh, x, 12.27f, z + side * 7.53f, 19.5f, .09f, .32f, QuaySteelLight);
                }
            }
        }

        // The glass, frame and floor edge occupy separate depths.
        private static void AddPortGlazing(MeshBuilder mesh, float along, float face, float baseY, float width,
            float height, int panes, int sign, bool side, bool detail, int floor)
        {
            float step = width / panes;
            float start = along - width * .5f;
            var outward = (side ? Vector3.right : Vector3.forward) * sign;
            for (int i = 0; i < panes; i++)
            {
                float a = start + i * step;
                var glass = Color32.Lerp(QuayGlass, QuaySteelLight, .05f + ((i * 3 + floor * 5) % 7) * .024f);
                var shade = Color32.Lerp(glass, QuayFender, .26f);
                mesh.AddQuadColors(Point(a + .025f, baseY, face), Point(a + step - .025f, baseY, face),
                    Point(a + step - .025f, baseY + height, face), Point(a + .025f, baseY + height, face),
                    shade, shade, glass, glass, outward, BuildingSurface.Glazing);
                float frameFace = face + sign * .13f;
                if (detail)
                {
                    var frame = Point(a, baseY + height * .5f, frameFace);
                    Box(mesh, frame.x, frame.y, frame.z, .105f, height, .105f, QuaySteel);
                    if ((i + floor * 2) % 5 == 2 && i != 0)
                    {
                        float glow = face + sign * .017f;
                        mesh.AddQuad(Point(a + .16f, baseY + .25f, glow), Point(a + step - .18f, baseY + .25f, glow),
                            Point(a + step - .18f, baseY + .57f, glow), Point(a + .16f, baseY + .57f, glow),
                            outward, QuayGlassGlow, BuildingSurface.Glazing);
                    }
                }
            }
            if (!detail) return;
            var last = Point(start + width, baseY + height * .5f, face + sign * .13f);
            Box(mesh, last.x, last.y, last.z, .105f, height, .105f, QuaySteel);
            var transom = Point(along, baseY + height * .34f, face + sign * .13f);
            Box(mesh, transom.x, transom.y, transom.z, side ? .09f : width, .085f, side ? width : .09f, QuaySteel);

            Vector3 Point(float u, float y, float d) => side ? new Vector3(d, y, u) : new Vector3(u, y, d);
        }

        private static void AddMarineRoofEquipment(MeshBuilder mesh, float x, float baseY, float z)
        {
            Box(mesh, x, baseY + .13f, z, 3.4f, .26f, 2.15f, QuayConcreteDark);
            Box(mesh, x, baseY + .69f, z, 3.1f, .91f, 1.82f, QuaySteelLight);
            for (int side = -1; side <= 1; side += 2)
                mesh.AddCylinder(new Vector3(x + side * .75f, baseY + 1.145f, z), .47f, .47f, .10f, 8,
                    QuaySteel, true, QuayFender);
            Box(mesh, x - 1.9f, baseY + .55f, z, 1.1f, .49f, 1.15f, QuaySteel);
        }

        private static void BuildCargoGatehouse(MeshBuilder mesh, float x, float z, bool detail)
        {
            // Wide steel truck-check canopy (36m x 7m, 6.2m clearance for 40ft container trucks)
            Box(mesh, x, 6.45f, z, 36.0f, 0.95f, 7.2f, QuayWaterBlue);
            Box(mesh, x, 7.05f, z, 36.4f, 0.25f, 7.5f, QuayWhite);
            for (int i = 0; i < CargoLanePiers.Length; i++)
            {
                float px = x + CargoLanePiers[i];
                Box(mesh, px, 3.2f, z, 1.35f, 6.1f, 3.8f, QuayConcrete);
                if (detail)
                {
                    // Customs / security check booth & barrier arm
                    Box(mesh, px, 1.65f, z, 1.85f, 2.85f, 4.2f, QuayWhite);
                    Box(mesh, px, 2.15f, z, 1.95f, 1.05f, 2.8f, QuayGlass);
                    if (i < CargoLanePiers.Length - 1)
                    {
                        float barX = px + 4.4f;
                        Box(mesh, px + 1.25f, 0.90f, z - 1.8f, 0.42f, 1.35f, 0.42f, QuaySafety);
                        Box(mesh, barX, 1.32f, z - 1.8f, 5.8f, 0.16f, 0.16f, QuayBarrierRed);
                        Box(mesh, barX, 1.32f, z - 1.8f, 1.9f, 0.18f, 0.18f, QuayWhite);
                    }
                }
            }
            if (detail)
            {
                // 4 truck approach lane stripes
                for (int lane = 0; lane < 4; lane++)
                {
                    float lx = x - 11f + lane * 10f;
                    Box(mesh, lx, 0.27f, z - 4.8f, 0.24f, 0.04f, 4.5f, QuaySafety);
                    Box(mesh, lx, 0.27f, z + 5.2f, 0.24f, 0.04f, 4.5f, QuaySafety);
                }
            }
        }

        private static void BuildHighMastFloodlight(MeshBuilder mesh, float x, float z, float height)
        {
            Box(mesh, x, .8f, z, 1.4f, 1.2f, 1.4f, QuayConcreteDark);
            var foot = new Vector3(x, .25f, z);
            mesh.AddCylinder(foot, .29f, .17f, height - .25f, 8, QuaySteel, QuaySteelLight, true, QuaySteel);
            mesh.AddCylinder(new Vector3(x, height - .50f, z), .74f, .74f, .12f, 8, QuaySteel, true, QuaySteelLight);
            Box(mesh, x, height + .34f, z, 3.2f, .36f, .62f, QuaySteel);
            for (int head = -1; head <= 1; head++)
            {
                float px = x + head * 1.03f;
                Box(mesh, px, height + .18f, z + .39f, .78f, .43f, .37f, QuaySteel);
                Box(mesh, px, height + .13f, z + .585f, .59f, .24f, .035f, QuayNightLamp);
            }
        }

        private static void BuildFerryTerminal1to1(MeshBuilder mesh, float width, float depth, float front, float water, bool detail)
        {
            // Concrete quay apron + passenger plaza
            Box(mesh, -16f, 0.22f, 0f, 30f, 0.22f, depth - 2f, QuayConcreteLight);
            Box(mesh, 15f, 0.20f, -1f, 32f, 0.18f, depth - 3f, QuayAsphalt);

            // Twin Ro-Ro berth piers framing the animated Ro-Ro ramp slip (x = -14 & +14, z = front..front+15)
            float pierTopY = Mathf.Max(0.45f, water + 1.45f);
            float pierH = pierTopY - (water - 2.8f);
            for (int side = -1; side <= 1; side += 2)
            {
                float px = side * 13.5f;
                Box(mesh, px, pierTopY - pierH * 0.5f, front + 7.5f, 4.2f, pierH, 15.0f, QuayConcrete);
                Box(mesh, px, pierTopY + 0.12f, front + 7.5f, 4.4f, 0.22f, 15.2f, QuayConcreteLight);
                // Twin steel Ro-Ro cable lift portal towers (x = +-10.8, z = front + 2.5, 12m tall)
                float tx = side * 10.6f;
                Box(mesh, tx, 6.2f, front + 2.5f, 1.45f, 12.0f, 1.65f, QuaySteel);
                Box(mesh, tx, 11.4f, front + 2.5f, 1.85f, 1.15f, 2.05f, QuaySafety);
                if (detail)
                {
                    // Mooring dolphin & rubber fenders inside the slip
                    Box(mesh, side * 11.3f, water + 0.7f, front + 11.5f, 0.55f, 1.8f, 6.5f, QuayFender);
                    Box(mesh, px + side * 1.8f, pierTopY + 0.95f, front + 7.5f, 0.16f, 1.4f, 14.0f, QuaySteelLight);
                    Box(mesh, px, pierTopY + 3.2f, front + 14.2f, 0.28f, 5.2f, 0.28f, QuaySteel);
                    Box(mesh, px, pierTopY + 5.9f, front + 14.2f, 0.65f, 0.35f, 0.65f, QuayNightLamp);
                }
            }
            // Overhead steel cable gantry beam connecting the twin lift towers
            Box(mesh, 0f, 11.8f, front + 2.5f, 22.8f, 1.15f, 1.35f, QuayWaterBlue);
            Box(mesh, 0f, 12.5f, front + 2.5f, 23.2f, 0.28f, 1.55f, QuayWhite);

            // The concourse keeps its existing position clear of the Ro-Ro vehicle lanes.
            float hallX = -17.5f, hallZ = -1.5f;
            Box(mesh, hallX, .52f, hallZ, 23.2f, .56f, 13.7f, QuayConcreteDark);
            Box(mesh, hallX, 2.62f, hallZ, 21.8f, 3.82f, 12.2f, QuaySteel);
            Box(mesh, hallX, 4.82f, hallZ, 23.2f, .60f, 13.7f, QuayConcreteLight);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int position = -1; position <= 1; position += 2)
                    Box(mesh, hallX + position * 11.25f, 2.58f, hallZ + side * 6.50f, .60f, 3.8f, .60f, QuayWhite);
                AddPortGlazing(mesh, hallX, hallZ + side * 6.52f, .84f, 22f, 3.62f, detail ? 9 : 4, side, false, detail, 0);
                AddPortGlazing(mesh, hallZ, hallX + side * 11.25f, .84f, 12.6f, 3.62f, detail ? 6 : 3, side, true, detail, 0);
                Box(mesh, hallX, 3.55f, hallZ + side * 7.65f, 11f, .23f, 2.68f, QuayRoofBlue);
                Box(mesh, hallX, .47f, hallZ + side * 7.4f, 10.8f, .20f, 1.7f, QuayConcreteLight);
            }
            AddFerryBarrelRoof(mesh, hallX, hallZ, detail);
            // Covered seaside walkway connecting terminal hall to the ferry pier
            Box(mesh, -13.5f, 3.85f, front - 5.5f, 4.4f, 0.34f, 10.5f, QuayRoofBlue);
            if (detail)
            {
                for (int p = 0; p < 3; p++)
                    Box(mesh, -15.2f, 2.0f, front - 9.0f + p * 3.8f, 0.28f, 3.6f, 0.28f, QuaySteelLight);
            }

            // 4 Marked Car Queuing Lanes + Covered Ticket Toll Canopy + Drop-off Parking (east half)
            if (detail)
            {
                for (int lane = 0; lane <= 4; lane++)
                {
                    float lx = 1.5f + lane * 4.4f;
                    Box(mesh, lx, 0.31f, -1.5f, 0.18f, 0.03f, 32.0f, QuayWhite);
                }
                // Drop-off parking bays on far east edge
                for (int stall = 0; stall < 6; stall++)
                {
                    float sz = -14.5f + stall * 4.2f;
                    Box(mesh, 26.5f, 0.31f, sz, 5.2f, 0.03f, 0.18f, QuayWhite);
                }
            }
            // Ticket plaza canopy & 3 toll booths
            float tollZ = -front + 7.2f;
            Box(mesh, 10.5f, 4.85f, tollZ, 21.5f, 0.65f, 5.4f, QuayRoofBlue);
            Box(mesh, 10.5f, 5.26f, tollZ, 21.8f, 0.20f, 5.6f, QuayWhite);
            for (int b = 0; b < 3; b++)
            {
                float bx = 3.7f + b * 6.8f;
                Box(mesh, bx, 1.75f, tollZ, 1.55f, 3.1f, 3.2f, QuayWhite);
                Box(mesh, bx, 2.25f, tollZ, 1.65f, 0.95f, 2.2f, QuayGlass);
                if (detail)
                {
                    Box(mesh, bx + 2.4f, 1.10f, tollZ - 1.5f, 3.4f, 0.14f, 0.14f, QuayBarrierRed);
                    Box(mesh, bx + 2.4f, 1.10f, tollZ - 1.5f, 1.1f, 0.16f, 0.16f, QuayWhite);
                }
            }

            if (detail)
            {
                // Coastal landscaping trees & warm promenade lamps
                AddCoastalTree(mesh, -27.5f, -14.5f, 1.15f);
                AddCoastalTree(mesh, -27.5f, 12.5f, 1.05f);
                AddCoastalTree(mesh, 28.5f, 14.5f, 1.10f);
                for (int i = -2; i <= 2; i++)
                {
                    float lx = i * 11.5f;
                    if (Mathf.Abs(lx) < 12f) continue;
                    Box(mesh, lx, 2.8f, front - 2.4f, 0.24f, 5.2f, 0.24f, QuaySteel);
                    Box(mesh, lx, 5.5f, front - 2.4f, 0.72f, 0.30f, 0.42f, QuayNightLamp);
                }
            }
        }

        private static void AddFerryBarrelRoof(MeshBuilder mesh, float x, float z, bool detail)
        {
            const float halfWidth = 12.7f, halfDepth = 8.2f, spring = 5.16f;
            int bays = detail ? 10 : 6;
            var previous = new Vector3(x - halfWidth, spring, z - halfDepth);
            for (int i = 1; i <= bays; i++)
            {
                float u = (float)i / bays;
                var here = new Vector3(x - halfWidth, spring + Mathf.Sin(Mathf.PI * u) * 2.62f, z - halfDepth + u * 2f * halfDepth);
                var across = Vector3.right * (halfWidth * 2f);
                mesh.AddQuad(previous, here, here + across, previous + across, Vector3.up, QuayWhite, BuildingSurface.Roof);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 edge = side < 0 ? Vector3.zero : across;
                    var from = previous + edge;
                    var to = here + edge;
                    Vector3 outward = Vector3.right * side;
                    mesh.AddQuad(from, to, to - Vector3.up * .23f, from - Vector3.up * .23f, outward, QuayRoofBlue, BuildingSurface.Panel);
                    Vector3 inset = outward * -.58f;
                    var end = to + inset;
                    var begin = from + inset;
                    mesh.AddQuad(begin, end, new Vector3(end.x, spring - .34f, end.z),
                        new Vector3(begin.x, spring - .34f, begin.z), outward, QuayGlass, BuildingSurface.Glazing);
                }
                if (detail && i < bays)
                    BuildSlantedStrut(mesh, here + Vector3.up * .055f, here + across + Vector3.up * .055f, .105f, QuaySteelLight);
                previous = here;
            }
            for (int side = -1; side <= 1; side += 2)
                Box(mesh, x, spring - .095f, z + side * halfDepth, 2f * halfWidth, .20f, .21f, QuaySteel);
        }

        private static void BuildMarina1to1(MeshBuilder mesh, float width, float depth, float front, float water, bool detail)
        {
            // Stone seawall + full-width timber waterfront promenade
            Box(mesh, 0f, 0.26f, front - 5.2f, width - 0.6f, 0.26f, 9.6f, QuayWood);
            Box(mesh, 15.5f, 0.20f, -6.5f, 29.0f, 0.18f, 28.0f, QuayAsphalt);
            Box(mesh, -16.5f, 0.22f, -6.5f, 29.0f, 0.20f, 28.0f, QuayConcreteLight);

            // 2-Storey Yacht Clubhouse with overhanging timber roof & panoramic glass balcony (x = -16.5, z = -3.5)
            float cx = -16.5f, cz = -3.5f;
            // Raised timber terrace deck
            Box(mesh, cx, 0.48f, cz + 1.8f, 23.5f, 0.44f, 18.2f, QuayWood);
            Box(mesh, cx, 2.15f, cz - .8f, 19.6f, 3.1f, 11.94f, QuayConcreteLight);
            Box(mesh, cx, 5.45f, cz - 1.2f, 18.2f, 2.85f, 10.82f, QuayWhite);
            Box(mesh, cx, 3.92f, cz + 1.2f, 21.8f, .42f, 16.6f, QuayConcreteLight);
            AddPortGlazing(mesh, cx, cz + 5.48f, 1.00f, 17.6f, 2.27f, detail ? 8 : 4, 1, false, detail, 0);
            AddPortGlazing(mesh, cx, cz + 4.49f, 4.27f, 16.8f, 2.42f, detail ? 8 : 4, 1, false, detail, 1);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = cx + side * 9.2f;
                Box(mesh, x, 2.33f, cz + 5.65f, .44f, 3.20f, .46f, QuayWoodDark);
                Box(mesh, cx + side * 8.76f, 5.49f, cz + 4.61f, .37f, 2.68f, .40f, QuayWoodDark);
            }
            mesh.AddBox(new Vector3(cx, 6.99f, cz - .65f), new Vector3(22.5f, .30f, 15.7f), QuayWoodDark, QuayWood,
                bottom: true, topSurface: BuildingSurface.Roof);
            mesh.AddGableRoof(new Vector3(cx, 7.14f, cz - .65f), 22.5f, 15.7f, 1.15f, .34f, QuayRoofBlue, QuayWoodDark);
            Box(mesh, cx, 8.28f, cz - .65f, 23.1f, .15f, .22f, QuaySteelLight);

            if (detail)
            {
                Box(mesh, cx, 4.65f, cz + 9.35f, 21.40f, .94f, .09f, QuayGlass);
                Box(mesh, cx, 5.13f, cz + 9.35f, 21.60f, .09f, .14f, QuaySteelLight);
                for (int i = -4; i <= 4; i++)
                    Box(mesh, cx + i * 2.63f, 4.65f, cz + 9.35f, .075f, 1.03f, .13f, QuaySteel);
                for (int side = -1; side <= 1; side += 2)
                    Box(mesh, cx, 7.12f, cz - .65f + side * 8.18f, 23.1f, .20f, .23f, QuaySteel);
            }
            // Parking lot markings (east half)
            if (detail)
            {
                for (int row = 0; row < 2; row++)
                {
                    float rx = 7.5f + row * 15.5f;
                    for (int s = 0; s < 6; s++)
                    {
                        float sz = -16.5f + s * 4.2f;
                        Box(mesh, rx, 0.31f, sz, 5.2f, 0.03f, 0.18f, QuayWhite);
                    }
                }
                // Waterfront promenade trees & warm lamp posts
                AddCoastalTree(mesh, -27f, -18f, 1.15f);
                AddCoastalTree(mesh, 27f, -18f, 1.15f);
                for (int i = -1; i <= 1; i += 2)
                {
                    AddCoastalTree(mesh, i * 27f, front - 5.5f, 1.15f);
                    AddCoastalTree(mesh, i * 5.5f, front - 5.5f, 1.15f);
                    Box(mesh, i * 8.2f, .64f, front - 6f, 2.25f, .23f, .56f, QuayWoodDark);
                    Box(mesh, i * 8.2f, .45f, front - 6f, 1.8f, .21f, .39f, QuayConcreteDark);
                }

                for (int i = 0; i < 6; i++)
                {
                    float lx = -25f + i * 10f;
                    Box(mesh, lx, 2.35f, front - 1.8f, 0.20f, 4.3f, 0.20f, QuaySteel);
                    Box(mesh, lx, 4.62f, front - 1.8f, 0.56f, 0.34f, 0.56f, QuayNightLamp);
                }
            }

            // Comb-shaped floating wood/aluminum pier network at water elevation
            float pierY = water + 0.42f;
            for (int side = -1; side <= 1; side += 2)
            {
                float mainX = side * 14.0f;
                // Access gangway from promenade down to floating pier
                AddMarinaGangway(mesh, mainX, front, pierY, detail);
                // Main floating wooden/aluminum walkway (28m long out into the bay)
                Box(mesh, mainX, pierY, front + 18.0f, 3.2f, 0.48f, 28.0f, QuayWood);
                Box(mesh, mainX - 1.55f, pierY + 0.06f, front + 18.0f, 0.18f, 0.54f, 28.0f, QuaySteelLight);
                Box(mesh, mainX + 1.55f, pierY + 0.06f, front + 18.0f, 0.18f, 0.54f, 28.0f, QuaySteelLight);

                // 3 Finger piers per main walkway (comb-shaped yacht slips)
                for (int f = 0; f < 3; f++)
                {
                    float fz = front + 9.5f + f * 9.0f;
                    float dir = -side; // branch inward and outward
                    Box(mesh, mainX + dir * 5.8f, pierY - 0.04f, fz, 9.2f, 0.40f, 1.45f, QuayWood);
                    Box(mesh, mainX - dir * 5.8f, pierY - 0.04f, fz, 9.2f, 0.40f, 1.45f, QuayWood);
                    if (detail)
                    {
                        // Steel guide pilings at finger tips + warm shore-power bollards
                        Box(mesh, mainX + dir * 10.2f, pierY + 0.45f, fz, 0.36f, 3.2f, 0.36f, QuaySteel);
                        Box(mesh, mainX - dir * 10.2f, pierY + 0.45f, fz, 0.36f, 3.2f, 0.36f, QuaySteel);
                        Box(mesh, mainX, pierY + 0.65f, fz, 0.32f, 0.85f, 0.32f, QuayWaterBlue);
                        Box(mesh, mainX, pierY + 1.12f, fz, 0.28f, 0.20f, 0.28f, QuayNightLamp);
                    }
                }
            }
            // Cross-walkway linking the two main floating piers at the shore end
            Box(mesh, 0f, pierY, front + 5.2f, 26.0f, 0.46f, 2.6f, QuayWood);
        }

        private static void AddMarinaGangway(MeshBuilder mesh, float x, float front, float pierY, bool detail)
        {
            var a = new Vector3(x - 1.4f, .40f, front - .2f);
            var b = new Vector3(x - 1.4f, pierY + .24f, front + 4.6f);
            Vector3 across = Vector3.right * 2.8f;
            mesh.AddQuad(a, b, b + across, a + across, Vector3.up, QuaySteelLight, BuildingSurface.Panel);
            for (int side = 0; side < 2; side++)
            {
                var from = a + across * side;
                var to = b + across * side;
                BuildSlantedStrut(mesh, from - Vector3.up * .08f, to - Vector3.up * .08f, .18f, QuaySteel);
                if (!detail) continue;
                BuildSlantedStrut(mesh, from + Vector3.up * 1.04f, to + Vector3.up * 1.04f, .075f, QuaySteelLight);
                for (int p = 0; p < 3; p++)
                {
                    var point = Vector3.Lerp(from, to, p * .5f);
                    Box(mesh, point.x, point.y + .53f, point.z, .08f, 1.06f, .08f, QuaySteel);
                }
            }
        }

        private static void AddCoastalTree(MeshBuilder mesh, float x, float z, float scale)
        {
            Box(mesh, x, .42f, z, 2.2f * scale, .52f, 2.2f * scale, QuayConcreteDark);
            mesh.AddCylinder(new Vector3(x, .67f, z), .21f * scale, .13f * scale, 2.8f * scale, 6,
                QuayTrunk, false, QuayTrunk);
            for (int side = -1; side <= 1; side++)
            {
                float cx = x + side * .95f * scale;
                float cz = z + (side == 0 ? -.66f : .36f) * scale;
                float y = (side == 0 ? 3.33f : 2.83f) * scale;
                float radius = (side == 0 ? 1.21f : .93f) * scale;
                mesh.AddCylinder(new Vector3(cx, y, cz), radius * .55f, radius, .78f * scale, 6,
                    QuayFoliage, false, QuayFoliage);
                mesh.AddCylinder(new Vector3(cx, y + .78f * scale, cz), radius, radius * .32f, 1.25f * scale, 6,
                    QuayFoliage, QuayFoliageLight, true, QuayFoliageLight);
            }
        }

        private static void BuildSlantedStrut(MeshBuilder mesh, Vector3 a, Vector3 b, float thickness, Color32 color)
        {
            Vector3 axis = (b - a).normalized;
            Vector3 reference = Mathf.Abs(axis.y) > .94f ? Vector3.forward : Vector3.up;
            Vector3 u = Vector3.Cross(reference, axis).normalized;
            Vector3 v = Vector3.Cross(axis, u);
            float half = thickness * .5f;
            Vector3 p = (u + v) * half, q = (u - v) * half;
            mesh.AddQuad(a + p, b + p, b + q, a + q, u, color, BuildingSurface.Panel);
            mesh.AddQuad(a - p, a - q, b - q, b - p, -u, color, BuildingSurface.Panel);
            mesh.AddQuad(a + p, a - q, b - q, b + p, v, color, BuildingSurface.Panel);
            mesh.AddQuad(a - p, b - p, b + q, a + q, -v, color, BuildingSurface.Panel);
            mesh.AddQuad(a + p, a + q, a - p, a - q, -axis, color, BuildingSurface.Panel);
            mesh.AddQuad(b + p, b - q, b - p, b + q, axis, color, BuildingSurface.Panel);
        }

        private static void Box(MeshBuilder mesh, float x, float y, float z, float w, float h, float d, Color32 color) =>
            mesh.AddBox(new Vector3(x, y, z), new Vector3(w, h, d), color, color);
    }
}
