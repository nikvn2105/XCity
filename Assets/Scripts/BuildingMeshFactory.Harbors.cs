using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 QuayConcrete = new Color32(164, 162, 154, 255);
        private static readonly Color32 QuayConcreteLight = new Color32(194, 192, 184, 255);
        private static readonly Color32 QuayConcreteDark = new Color32(118, 118, 112, 255);
        private static readonly Color32 QuayAsphalt = new Color32(74, 78, 82, 255);
        private static readonly Color32 QuaySteel = new Color32(62, 72, 80, 255);
        private static readonly Color32 QuaySteelLight = new Color32(168, 176, 182, 255);
        private static readonly Color32 QuayFender = new Color32(32, 34, 38, 255);
        private static readonly Color32 QuaySafety = new Color32(238, 178, 44, 255);
        private static readonly Color32 QuayCraneRed = new Color32(204, 48, 38, 255);
        private static readonly Color32 QuayCraneRedDark = new Color32(158, 36, 30, 255);
        private static readonly Color32 QuayRtgOrange = new Color32(238, 152, 28, 255);
        private static readonly Color32 QuayWaterBlue = new Color32(36, 106, 134, 255);
        private static readonly Color32 QuayRoofBlue = new Color32(48, 124, 156, 255);
        private static readonly Color32 QuayGlass = new Color32(38, 62, 84, 255);
        private static readonly Color32 QuayGlassGlow = new Color32(246, 212, 146, 0);
        private static readonly Color32 QuayBarrierRed = new Color32(198, 56, 46, 255);
        private static readonly Color32 QuayWhite = new Color32(242, 242, 238, 255);
        private static readonly Color32 QuayWood = new Color32(164, 118, 72, 255);
        private static readonly Color32 QuayWoodDark = new Color32(118, 82, 48, 255);
        private static readonly Color32 QuayFoliage = new Color32(66, 128, 68, 255);
        private static readonly Color32 QuayFoliageLight = new Color32(94, 154, 84, 255);
        private static readonly Color32 QuayTrunk = new Color32(96, 72, 52, 255);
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

            // Deep concrete quay retaining wall + full apron slab
            Box(mesh, 0f, 0.12f, 0f, width - 0.12f, 0.28f, depth - 0.12f, QuayAsphalt);
            Box(mesh, 0f, wallBottom + wallHeight * 0.5f, front - 1.10f, width, wallHeight, 2.20f, QuayConcreteDark);
            Box(mesh, 0f, 0.24f, front - 1.00f, width, 0.34f, 2.00f, QuayConcrete);
            if (detail)
                Box(mesh, 0f, 0.42f, front - 0.18f, width - 0.16f, 0.04f, 0.26f, QuaySafety);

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
                    // Double-bitt mooring bollard
                    Box(mesh, bx, 0.46f, front - 0.65f, 0.72f, 0.12f, 0.50f, QuaySteel);
                    Box(mesh, bx - 0.18f, 0.66f, front - 0.65f, 0.22f, 0.34f, 0.22f, QuayFender);
                    Box(mesh, bx + 0.18f, 0.66f, front - 0.65f, 0.22f, 0.34f, 0.22f, QuayFender);
                    // Heavy black rubber fender pad on vertical sea wall
                    Box(mesh, bx, -0.35f, front + 0.22f, 1.45f, 1.05f, 0.44f, QuayFender);
                    Box(mesh, bx, -0.35f, front + 0.04f, 1.65f, 1.18f, 0.10f, QuaySteel);
                }
            }
            mesh.SetFrame(Vector3.zero, 0);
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
            float[] blockX = { -46f, -26f, -6f, 14f };
            int rowsPerBlock = detail ? 5 : 4;
            for (int b = 0; b < blockX.Length; b++)
            {
                float bx = blockX[b];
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
                            Box(mesh, bx, cy + 1.29f, cz, 11.8f, 0.06f, 2.25f, Color32.Lerp(col, QuayWhite, 0.22f));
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
                float[] mastX = { -58f, -16f, 28f, 58f };
                float[] mastZ = { -18f, -18f, -18f, 12f };
                for (int i = 0; i < mastX.Length; i++)
                    BuildHighMastFloodlight(mesh, mastX[i], mastZ[i], 24f);
            }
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
            // 3-storey modern maritime operations building (18m x 14m, ~11.5m tall)
            Box(mesh, x, 5.75f, z, 18.0f, 11.2f, 13.6f, QuayWhite);
            // Dark reflective glass curtain walls on all 3 storeys
            for (int floor = 0; floor < 3; floor++)
            {
                float fy = 2.0f + floor * 3.55f;
                Box(mesh, x, fy, z, 18.24f, 2.35f, 12.2f, QuayGlass);
                Box(mesh, x, fy, z, 16.6f, 2.35f, 13.84f, QuayGlass);
                if (detail)
                {
                    // Warm interior night-glow window band
                    Box(mesh, x, fy - 0.1f, z + 6.95f, 14.2f, 0.85f, 0.08f, QuayGlassGlow);
                    Box(mesh, x - 9.15f, fy - 0.1f, z, 0.08f, 0.85f, 9.6f, QuayGlassGlow);
                }
            }
            // Cantilevered harbor-view roof deck & maritime blue fascia
            Box(mesh, x, 11.65f, z + 0.6f, 19.8f, 0.70f, 15.6f, QuayWaterBlue);
            if (detail)
            {
                // Rooftop communications & harbor radar tower
                Box(mesh, x + 3.5f, 12.8f, z - 1.5f, 4.2f, 1.7f, 4.2f, QuayConcreteLight);
                Box(mesh, x + 3.5f, 15.6f, z - 1.5f, 0.45f, 4.2f, 0.45f, QuaySteelLight);
                Box(mesh, x + 3.5f, 17.5f, z - 1.5f, 3.2f, 0.35f, 0.45f, QuayWhite);
            }
        }

        private static void BuildCargoGatehouse(MeshBuilder mesh, float x, float z, bool detail)
        {
            // Wide steel truck-check canopy (36m x 7m, 6.2m clearance for 40ft container trucks)
            Box(mesh, x, 6.45f, z, 36.0f, 0.95f, 7.2f, QuayWaterBlue);
            Box(mesh, x, 7.05f, z, 36.4f, 0.25f, 7.5f, QuayWhite);
            float[] pierX = { -16f, -6f, 4f, 14f };
            for (int i = 0; i < pierX.Length; i++)
            {
                float px = x + pierX[i];
                Box(mesh, px, 3.2f, z, 1.35f, 6.1f, 3.8f, QuayConcrete);
                if (detail)
                {
                    // Customs / security check booth & barrier arm
                    Box(mesh, px, 1.65f, z, 1.85f, 2.85f, 4.2f, QuayWhite);
                    Box(mesh, px, 2.15f, z, 1.95f, 1.05f, 2.8f, QuayGlass);
                    if (i < pierX.Length - 1)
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
            Box(mesh, x, 0.8f, z, 1.4f, 1.2f, 1.4f, QuayConcreteDark);
            Box(mesh, x, height * 0.5f, z, 0.52f, height, 0.52f, QuaySteelLight);
            Box(mesh, x, height + 0.35f, z, 3.2f, 0.42f, 1.25f, QuaySteel);
            Box(mesh, x, height + 0.15f, z + 0.45f, 2.85f, 0.52f, 0.48f, QuayNightLamp);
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

            // Modern curved-arch glass passenger waiting terminal (west half: x = -17, z = -2)
            float hallX = -17.5f;
            float hallZ = -1.5f;
            Box(mesh, hallX, 2.65f, hallZ, 23.0f, 4.9f, 13.5f, QuayWhite);
            Box(mesh, hallX, 2.75f, hallZ + 6.72f, 21.2f, 3.85f, 0.22f, QuayGlass);
            Box(mesh, hallX, 2.75f, hallZ - 6.72f, 21.2f, 3.85f, 0.22f, QuayGlass);
            Box(mesh, hallX + 11.48f, 2.75f, hallZ, 0.22f, 3.85f, 11.6f, QuayGlass);
            if (detail)
            {
                Box(mesh, hallX, 2.25f, hallZ + 6.86f, 19.6f, 1.15f, 0.08f, QuayGlassGlow);
                Box(mesh, hallX, 2.25f, hallZ - 6.86f, 19.6f, 1.15f, 0.08f, QuayGlassGlow);
            }
            // Segmented curved barrel-vault roof (7 panels forming a sleek architectural arch)
            const int archSegs = 7;
            for (int s = 0; s < archSegs; s++)
            {
                float u = (s + 0.5f) / archSegs - 0.5f; // -0.5 .. +0.5
                float segZ = hallZ + u * 16.4f;
                float archY = 5.45f + Mathf.Cos(u * Mathf.PI) * 2.45f;
                var roofCol = (s == 0 || s == archSegs - 1) ? QuayRoofBlue : QuayWhite;
                Box(mesh, hallX, archY, segZ, 25.4f, 0.42f, 2.55f, roofCol);
            }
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
            // Ground floor hall
            Box(mesh, cx, 2.15f, cz - 0.8f, 19.6f, 3.1f, 12.6f, QuayWhite);
            Box(mesh, cx, 2.15f, cz + 5.55f, 17.6f, 2.35f, 0.18f, QuayGlass);
            // Second floor with cantilevered sea-view balcony & glass balustrade
            Box(mesh, cx, 3.92f, cz + 1.2f, 21.8f, 0.42f, 16.6f, QuayConcreteLight);
            Box(mesh, cx, 5.45f, cz - 1.2f, 18.2f, 2.85f, 11.4f, QuayWhite);
            Box(mesh, cx, 5.45f, cz + 4.55f, 16.8f, 2.25f, 0.18f, QuayGlass);
            if (detail)
            {
                // Glass balcony railing & warm interior evening glow
                Box(mesh, cx, 4.68f, cz + 9.35f, 21.4f, 1.08f, 0.14f, QuayGlass);
                Box(mesh, cx, 2.10f, cz + 5.68f, 15.8f, 0.95f, 0.08f, QuayGlassGlow);
                Box(mesh, cx, 5.35f, cz + 4.68f, 15.2f, 0.95f, 0.08f, QuayGlassGlow);
            }
            // Overhanging warm teak timber roof (sloped two-tier modern gable)
            Box(mesh, cx, 7.18f, cz - 0.6f, 23.2f, 0.52f, 16.4f, QuayWood);
            Box(mesh, cx, 7.72f, cz - 0.8f, 19.6f, 0.62f, 12.2f, QuayWoodDark);
            Box(mesh, cx, 8.20f, cz - 0.8f, 15.0f, 0.44f, 7.8f, QuayWood);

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
                float[] treeX = { -27f, -5f, 6f, 27f, -27f, 27f };
                float[] treeZ = { front - 5.5f, front - 5.5f, front - 5.5f, front - 5.5f, -18f, -18f };
                for (int i = 0; i < treeX.Length; i++)
                    AddCoastalTree(mesh, treeX[i], treeZ[i], 1.15f);

                for (int i = 0; i < 6; i++)
                {
                    float lx = -25f + i * 10f;
                    Box(mesh, lx, 2.35f, front - 1.8f, 0.20f, 4.3f, 0.20f, QuaySteel);
                    Box(mesh, lx, 4.62f, front - 1.8f, 0.56f, 0.34f, 0.56f, QuayNightLamp);
                }
            }

            // Comb-shaped floating wood/aluminum pier network at water elevation
            float pierY = water + 0.42f;
            float gangwayMidY = (0.35f + pierY) * 0.5f;
            for (int side = -1; side <= 1; side += 2)
            {
                float mainX = side * 14.0f;
                // Access gangway from promenade down to floating pier
                Box(mesh, mainX, gangwayMidY, front + 2.2f, 2.8f, 0.28f, 4.8f, QuaySteelLight);
                // Main floating wooden/aluminum walkway (28m long out into the bay)
                Box(mesh, mainX, pierY, front + 18.0f, 3.2f, 0.48f, 28.0f, QuayWood);
                Box(mesh, mainX - 1.55f, pierY + 0.06f, front + 18.0f, 0.18f, 0.54f, 28.0f, QuaySteelLight);
                Box(mesh, mainX + 1.55f, pierY + 0.06f, front + 18.0f, 0.18f, 0.54f, 28.0f, QuaySteelLight);

                // 3 Finger piers per main walkway (comb-shaped yacht slips)
                for (int f = 0; f < 3; f++)
                {
                    float fz = front + 9.5f + f * 9.0f;
                    float dir = -side; // branch inward & outward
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

        private static void AddCoastalTree(MeshBuilder mesh, float x, float z, float scale)
        {
            Box(mesh, x, 0.42f, z, 2.2f * scale, 0.52f, 2.2f * scale, QuayConcreteDark);
            Box(mesh, x, 1.9f * scale, z, 0.46f * scale, 2.8f * scale, 0.46f * scale, QuayTrunk);
            Box(mesh, x, 3.9f * scale, z, 3.0f * scale, 2.0f * scale, 3.0f * scale, QuayFoliage);
            Box(mesh, x, 5.1f * scale, z, 2.1f * scale, 1.5f * scale, 2.1f * scale, QuayFoliageLight);
        }

        private static void BuildSlantedStrut(MeshBuilder mesh, Vector3 a, Vector3 b, float thickness, Color32 color)
        {
            const int steps = 5;
            Vector3 seg = (b - a) / steps;
            float sx = Mathf.Max(thickness, Mathf.Abs(seg.x) + thickness * 0.65f);
            float sy = Mathf.Max(thickness, Mathf.Abs(seg.y) + thickness * 0.65f);
            float sz = Mathf.Max(thickness, Mathf.Abs(seg.z) + thickness * 0.65f);
            for (int i = 0; i < steps; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, (i + 0.5f) / steps);
                Box(mesh, p.x, p.y, p.z, sx, sy, sz, color);
            }
        }

        private static void Box(MeshBuilder mesh, float x, float y, float z, float w, float h, float d, Color32 color) =>
            mesh.AddBox(new Vector3(x, y, z), new Vector3(w, h, d), color, color);
    }
}
