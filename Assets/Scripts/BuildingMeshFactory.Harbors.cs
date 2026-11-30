using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 QuayConcrete = new Color32(162, 160, 151, 255);
        private static readonly Color32 QuayConcreteDark = new Color32(126, 125, 118, 255);
        private static readonly Color32 QuaySteel = new Color32(64, 76, 82, 255);
        private static readonly Color32 QuayFender = new Color32(34, 36, 40, 255);
        private static readonly Color32 QuaySafety = new Color32(236, 174, 52, 255);
        private static readonly Color32 QuayWaterBlue = new Color32(38, 108, 126, 255);
        private static readonly Color32 QuayGlass = new Color32(42, 64, 82, 255);
        private static readonly Color32 QuayBarrierRed = new Color32(198, 56, 46, 255);
        private static readonly Color32 QuayWhite = new Color32(236, 236, 230, 255);
        private static readonly Color32 QuayWood = new Color32(158, 114, 70, 255);
        private static readonly Color32 QuayNightLamp = new Color32(255, 224, 152, 0);
        private static readonly Color32 QuayBeaconRed = new Color32(236, 68, 52, 0);

        internal static readonly Color32[] PortContainerColors =
        {
            new Color32(164, 62, 44, 255), new Color32(37, 107, 147, 255),
            new Color32(195, 151, 62, 255), new Color32(79, 119, 102, 255)
        };

        internal static void BuildMarinePort(MeshBuilder mesh, BuildingModel model, Vector3 center,
            int turns, float cellSize, bool detail)
        {
            BuildingFootprint size = BuildingCatalog.Footprint(model);
            float width = size.Width * cellSize, depth = size.Depth * cellSize;
            float front = depth * 0.5f;
            mesh.SetFrame(center + Vector3.up * CityChunkRenderer.BuildingBase, turns);

            // Base apron & quay coping lip
            Box(mesh, 0, 0.04f, 0, width - 0.06f, 0.12f, depth - 0.06f, LotAsphalt);
            Box(mesh, 0, 0.11f, front - 0.30f, width, 0.22f, 0.60f, QuayConcrete);
            if (detail)
                Box(mesh, 0, 0.225f, front - 0.06f, width - 0.04f, 0.03f, 0.10f, QuaySafety);

            if (model == BuildingModel.CargoPort)
            {
                BuildPortYard(mesh, width, depth, cellSize, detail);
                BuildQuayCrane(mesh, -width * 0.26f, front, detail);
                BuildQuayCrane(mesh, width * 0.17f, front, detail);
            }
            else
            {
                float water = BridgeProfile.WaterSurface - center.y - CityChunkRenderer.BuildingBase;
                if (model == BuildingModel.FerryTerminal) BuildFerryDock(mesh, front, water, detail);
                else BuildMarina(mesh, front, water, detail);
            }

            if (detail)
            {
                // Mooring bollards & black rubber fenders along sea face
                for (int i = 0; i < size.Width * 2; i++)
                {
                    float bx = (i + 0.5f) * cellSize * 0.5f - width * 0.5f;
                    Box(mesh, bx, 0.28f, front - 0.28f, 0.22f, 0.26f, 0.22f, QuaySteel);
                    Box(mesh, bx, 0.02f, front + 0.05f, 0.44f, 0.30f, 0.14f, QuayFender);
                }
            }
            mesh.SetFrame(Vector3.zero, 0);
        }

        private static void BuildPortYard(MeshBuilder mesh, float width, float depth, float cellSize, bool detail)
        {
            float front = depth * 0.5f;
            float yardCenter = -cellSize * 0.5f, yardSize = width - cellSize;

            // Concrete yard slab + twin steel crane rails running full width of the quay
            Box(mesh, yardCenter, 0.10f, -0.35f, yardSize - 0.22f, 0.12f, depth - 1.10f, QuayConcrete);
            if (detail)
            {
                Box(mesh, 0, 0.17f, front - 0.42f, width - 0.16f, 0.04f, 0.09f, QuaySteel);
                Box(mesh, 0, 0.17f, front - 1.46f, width - 0.16f, 0.04f, 0.09f, QuaySteel);
                // Quay electrical cabinet & water ladder
                Box(mesh, -width * 0.46f, 0.46f, front - 0.85f, 0.44f, 0.58f, 0.34f, QuaySteel);
                Box(mesh, width * 0.42f, -0.18f, front + 0.04f, 0.36f, 0.85f, 0.08f, QuaySafety);
            }

            // Structured container stack blocks with open central reach-stacker drive aisle
            int rows = detail ? 3 : 2;
            int columns = 4;
            for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                float x = yardCenter + (column - (columns - 1) * 0.5f) * 2.65f;
                float z = -depth * 0.36f + row * 2.55f;
                int stack = 1 + (column * 3 + row * 5) % 3;
                for (int level = 0; level < stack; level++)
                    IndustrialMeshFactory.AddIsoContainer(mesh, new Vector3(x, 0.44f + level * 0.57f, z),
                        2.18f, 0, PortContainerColors[(row + column + level) % PortContainerColors.Length]);
                if (detail) Box(mesh, x, 0.17f, z + 0.72f, 2.34f, 0.02f, 0.08f, QuaySafety);
            }

            // Dedicated crane transfer pad (handover zone between reach stacker and quay cranes)
            float padX = width * 0.17f;
            float padZ = front - 2.30f;
            Box(mesh, padX, 0.165f, padZ, 2.85f, 0.02f, 1.45f, QuayConcreteDark);
            if (detail)
            {
                for (int s = -1; s <= 1; s += 2)
                    Box(mesh, padX, 0.18f, padZ + s * 0.68f, 2.85f, 0.02f, 0.10f, QuaySafety);
            }

            // Roadside gatehouse, entry/exit barrier arms & marked truck/stacker driveway
            float lane = (width - cellSize) * 0.5f;
            Box(mesh, lane + 1.18f, 0.66f, -depth * 0.30f, 1.24f, 1.26f, 2.30f, QuayConcrete);
            Box(mesh, lane + 1.18f, 1.36f, -depth * 0.30f, 1.48f, 0.16f, 2.60f, QuayWaterBlue);
            if (detail)
            {
                Box(mesh, lane + 0.54f, 0.94f, -depth * 0.30f, 0.06f, 0.44f, 1.72f, QuayGlass);
                // Entry & exit barrier arms
                Box(mesh, lane + 0.42f, 0.42f, -depth * 0.44f, 0.18f, 0.64f, 0.18f, QuaySafety);
                Box(mesh, lane - 0.12f, 0.64f, -depth * 0.44f, 1.05f, 0.07f, 0.07f, QuayBarrierRed);
                Box(mesh, lane - 0.12f, 0.64f, -depth * 0.44f, 0.35f, 0.075f, 0.075f, QuayWhite);
                // Driveway lane dashes
                for (int i = -3; i <= 3; i++)
                    Box(mesh, lane - 0.28f, 0.12f, i * 1.45f, 0.09f, 0.03f, 0.72f, QuaySafety);
                // High-mast port floodlights (night glow)
                for (int lx = -1; lx <= 1; lx += 2)
                {
                    float px = lx < 0 ? -width * 0.44f : lane + 1.45f;
                    Box(mesh, px, 2.15f, -depth * 0.02f, 0.14f, 4.10f, 0.14f, QuaySteel);
                    Box(mesh, px, 4.22f, -depth * 0.02f, 0.52f, 0.18f, 0.24f, QuayNightLamp);
                }
            }
        }

        private static void BuildQuayCrane(MeshBuilder mesh, float x, float front, bool detail)
        {
            // Portal legs straddling crane rails (z = front - 1.46 .. front - 0.42)
            for (int side = -1; side <= 1; side += 2)
            {
                Box(mesh, x + side * 0.92f, 1.85f, front - 0.44f, 0.28f, 3.55f, 0.30f, QuayWaterBlue);
                Box(mesh, x + side * 0.92f, 1.85f, front - 1.44f, 0.28f, 3.55f, 0.30f, QuayWaterBlue);
                // Horizontal portal tie & bogie wheel beams
                Box(mesh, x + side * 0.92f, 0.26f, front - 0.94f, 0.34f, 0.24f, 1.38f, QuaySteel);
                Box(mesh, x + side * 0.92f, 3.60f, front - 0.94f, 0.30f, 0.32f, 1.32f, QuayWaterBlue);
                // Cantilevered STS boom reaching over both standard (5x1.5) & super (7x2) ships + backreach
                Box(mesh, x + side * 0.88f, 4.12f, front + 2.35f, 0.24f, 0.30f, 9.20f, QuaySafety);
            }

            // Upper portal girder & machinery house
            Box(mesh, x, 3.62f, front - 0.94f, 2.26f, 0.38f, 0.82f, QuayWaterBlue);
            Box(mesh, x, 4.46f, front - 0.94f, 2.10f, 0.96f, 1.10f, QuayWhite);

            if (!detail) return;
            // A-frame apex tower + tension forestays & backstays
            Box(mesh, x, 5.55f, front - 0.94f, 1.90f, 1.35f, 0.26f, QuayWaterBlue);
            Box(mesh, x, 6.26f, front - 0.94f, 2.02f, 0.22f, 0.34f, QuaySafety);
            Box(mesh, x, 6.44f, front - 0.94f, 0.22f, 0.16f, 0.22f, QuayBeaconRed);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(mesh, x + side * 0.88f, 5.20f, front + 1.85f, 0.08f, 0.08f, 5.80f, QuaySteel);
                Box(mesh, x + side * 0.88f, 5.20f, front - 2.15f, 0.08f, 0.08f, 2.60f, QuaySteel);
            }
            // Operator trolley cabin & boom end stoppers
            Box(mesh, x + 0.65f, 3.64f, front + 1.70f, 0.62f, 0.62f, 0.68f, QuayGlass);
            Box(mesh, x, 4.14f, front + 6.85f, 2.02f, 0.30f, 0.34f, QuaySafety);
            Box(mesh, x, 4.14f, front - 2.15f, 2.02f, 0.30f, 0.34f, QuaySafety);
        }

        private static void BuildFerryDock(MeshBuilder mesh, float front, float water, bool detail)
        {
            // Passenger waiting terminal hall with panoramic glazing & stepped maritime canopy
            Box(mesh, 0, 0.84f, -1.05f, 8.90f, 1.48f, 2.70f, QuayWhite);
            Box(mesh, 0, 1.66f, -0.60f, 9.60f, 0.24f, 3.85f, QuayWaterBlue);
            Box(mesh, 0, 1.84f, -0.85f, 6.40f, 0.18f, 2.40f, QuayWhite);
            Box(mesh, 0, 0.96f, 0.32f, 8.20f, 0.82f, 0.08f, QuayGlass);

            // Covered passenger gangway & floating boarding pontoon aligned with ferry doors
            Box(mesh, 0, water + 0.24f, front + 1.75f, 2.55f, 0.44f, 3.55f, QuayConcrete);
            Box(mesh, 0, water + 0.22f, front + 3.72f, 9.20f, 0.42f, 0.92f, QuayConcrete);
            if (detail)
            {
                // Gangway canopy roof & safety handrails
                Box(mesh, 0, water + 1.65f, front + 1.75f, 2.75f, 0.12f, 3.30f, QuayWaterBlue);
                for (int side = -1; side <= 1; side += 2)
                {
                    Box(mesh, side * 1.18f, water + 0.92f, front + 1.75f, 0.08f, 1.32f, 3.20f, QuaySteel);
                    Box(mesh, side * 3.80f, 1.50f, 0.90f, 0.28f, 0.14f, 0.22f, QuayNightLamp);
                }
                for (int i = -4; i <= 4; i++)
                {
                    Box(mesh, i, water + 0.44f, front + 3.72f, 0.12f, 0.66f, 0.12f, QuaySafety);
                    if (i % 2 == 0)
                        Box(mesh, i, water + 0.10f, front + 4.20f, 0.42f, 0.28f, 0.14f, QuayFender);
                }
            }
        }

        private static void BuildMarina(MeshBuilder mesh, float front, float water, bool detail)
        {
            // Coastal yacht clubhouse (wood + crisp white + veranda deck)
            Box(mesh, -1.85f, 0.22f, -1.35f, 3.40f, 0.24f, 2.85f, QuayWood);
            Box(mesh, -1.85f, 0.88f, -1.50f, 2.80f, 1.14f, 2.15f, QuayWhite);
            Box(mesh, -1.85f, 1.52f, -1.50f, 3.25f, 0.22f, 2.65f, QuayWaterBlue);
            if (detail)
            {
                Box(mesh, -1.85f, 0.90f, -0.40f, 2.20f, 0.58f, 0.06f, QuayGlass);
                Box(mesh, -0.75f, 1.36f, -0.35f, 0.22f, 0.14f, 0.18f, QuayNightLamp);
            }

            // Floating timber main pier + 4 symmetric finger piers with pilings & shore-power posts
            Box(mesh, 0, water + 0.22f, front + 2.38f, 1.32f, 0.38f, 4.78f, QuayWood);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(mesh, side * 2.22f, water + 0.20f, front + 2.08f, 3.30f, 0.34f, 0.66f, QuayWood);
                Box(mesh, side * 2.24f, water + 0.20f, front + 4.36f, 3.24f, 0.34f, 0.66f, QuayWood);
                if (detail)
                {
                    Box(mesh, side * 3.68f, water + 0.36f, front + 2.08f, 0.16f, 1.10f, 0.16f, QuaySteel);
                    Box(mesh, side * 3.68f, water + 0.36f, front + 4.36f, 0.16f, 1.10f, 0.16f, QuaySteel);
                    Box(mesh, side * 0.56f, water + 0.56f, front + 3.22f, 0.14f, 0.42f, 0.14f, QuayNightLamp);
                }
            }
        }

        private static void Box(MeshBuilder mesh, float x, float y, float z, float w, float h, float d, Color32 color) =>
            mesh.AddBox(new Vector3(x, y, z), new Vector3(w, h, d), color, color);
    }
}
        private static readonly Color32 QuaySteel = new Color32(66, 79, 83, 255);
        private static readonly Color32 QuaySafety = new Color32(238, 174, 51, 255);
        private static readonly Color32 QuayWaterBlue = new Color32(38, 112, 127, 255);
        internal static readonly Color32[] PortContainerColors =
        {
            new Color32(164, 62, 44, 255), new Color32(37, 107, 147, 255),
            new Color32(195, 151, 62, 255), new Color32(79, 119, 102, 255)
        };

        internal static void BuildMarinePort(MeshBuilder mesh, BuildingModel model, Vector3 center,
            int turns, float cellSize, bool detail)
        {
            BuildingFootprint size = BuildingCatalog.Footprint(model);
            float width = size.Width * cellSize, depth = size.Depth * cellSize;
            float front = depth * 0.5f;
            mesh.SetFrame(center + Vector3.up * CityChunkRenderer.BuildingBase, turns);
            Box(mesh, 0, 0.04f, 0, width - 0.06f, 0.12f, depth - 0.06f, LotAsphalt);
            Box(mesh, 0, 0.1f, front - 0.27f, width, 0.21f, 0.54f, QuayConcrete);
            if (model == BuildingModel.CargoPort)
            {
                BuildPortYard(mesh, width, depth, cellSize, detail);
                BuildQuayCrane(mesh, -width * 0.26f, front, detail);
                BuildQuayCrane(mesh, width * 0.17f, front, detail);
            }
            else
            {
                float water = BridgeProfile.WaterSurface - center.y - CityChunkRenderer.BuildingBase;
                if (model == BuildingModel.FerryTerminal) BuildFerryDock(mesh, front, water, detail);
                else BuildMarina(mesh, front, water, detail);
            }

            if (detail)
                for (int i = 0; i < size.Width * 2; i++)
                    Box(mesh, (i + 0.5f) * cellSize * 0.5f - width * 0.5f, 0.28f, front - 0.3f,
                        0.23f, 0.26f, 0.23f, QuaySteel);
            mesh.SetFrame(Vector3.zero, 0);
        }

        private static void BuildPortYard(MeshBuilder mesh, float width, float depth, float cellSize, bool detail)
        {
            float yardCenter = -cellSize * 0.5f, yardSize = width - cellSize;
            Box(mesh, yardCenter, 0.1f, 0, yardSize - 0.22f, 0.12f, depth - 0.52f, QuayConcrete);
            int rows = detail ? 4 : 3, columns = 4;
            for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                float x = yardCenter + (column - (columns - 1) * 0.5f) * 2.55f;
                float z = (row - (rows - 1) * 0.5f) * 2.42f - 0.4f;
                int stack = 1 + (column * 3 + row * 5) % 3;
                for (int level = 0; level < stack; level++)
                    IndustrialMeshFactory.AddIsoContainer(mesh, new Vector3(x, 0.44f + level * 0.57f, z),
                        2.18f, 0, PortContainerColors[(row + column + level) % PortContainerColors.Length]);
                if (detail) Box(mesh, x, 0.17f, z + 0.70f, 2.33f, 0.02f, 0.08f, QuaySafety);
            }

            float lane = (width - cellSize) * 0.5f;
            Box(mesh, lane + 1.14f, 0.68f, -depth * 0.29f, 1.18f, 1.3f, 2.25f, QuayConcrete);
            Box(mesh, lane + 1.14f, 1.38f, -depth * 0.29f, 1.3f, 0.16f, 2.4f, QuayWaterBlue);
            if (detail)
            {
                Box(mesh, lane + 0.52f, 0.96f, -depth * 0.29f, 0.05f, 0.44f, 1.65f, QuaySteel);
                for (int i = -3; i <= 3; i++)
                    Box(mesh, lane - 0.25f, 0.12f, i * 1.5f, 0.08f, 0.03f, 0.78f, QuaySafety);
            }
        }

        private static void BuildQuayCrane(MeshBuilder mesh, float x, float front, bool detail)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Box(mesh, x + side * 0.9f, 1.7f, front - 0.77f, 0.3f, 3.36f, 0.34f, QuayWaterBlue);
                Box(mesh, x + side * 0.9f, 4.01f, front + 2.42f, 0.26f, 0.29f, 7.45f, QuaySafety);
            }
            Box(mesh, x, 3.42f, front - 0.77f, 2.3f, 0.36f, 0.62f, QuayWaterBlue);
            Box(mesh, x, 4.08f, front - 0.77f, 2.23f, 0.93f, 0.48f, QuayWaterBlue);
            if (!detail) return;
            Box(mesh, x + 0.9f, 3.57f, front + 1.84f, 0.61f, 0.66f, 0.62f, QuaySteel);
            Box(mesh, x, 4.03f, front + 5.98f, 2.02f, 0.29f, 0.34f, QuaySafety);
            Box(mesh, x, 4.03f, front + 2.38f, 1.9f, 0.14f, 0.23f, QuaySafety);
        }

        private static void BuildFerryDock(MeshBuilder mesh, float front, float water, bool detail)
        {
            Box(mesh, 0, 0.82f, -1.0f, 8.8f, 1.47f, 2.6f, QuayConcrete);
            Box(mesh, 0, 1.65f, -0.64f, 9.4f, 0.28f, 3.57f, QuayWaterBlue);
            Box(mesh, 0, 1.08f, 0.31f, 8.3f, 0.72f, 0.06f, QuaySteel);
            Box(mesh, 0, water + 0.23f, front + 1.75f, 2.45f, 0.44f, 3.5f, QuayConcrete);
            Box(mesh, 0, water + 0.20f, front + 3.72f, 9.1f, 0.42f, 0.81f, QuayConcrete);
            if (detail)
                for (int i = -4; i <= 4; i++)
                    Box(mesh, i, water + 0.42f, front + 3.71f, 0.12f, 0.68f, 0.12f, QuaySafety);
        }

        private static void BuildMarina(MeshBuilder mesh, float front, float water, bool detail)
        {
            Color32 wood = new Color32(161, 114, 68, 255);
            Box(mesh, -1.9f, 0.69f, -1.5f, 2.85f, 1.3f, 2.2f, QuayConcrete);
            Box(mesh, -1.9f, 1.42f, -1.5f, 3.17f, 0.28f, 2.55f, QuayWaterBlue);
            Box(mesh, 0, water + 0.22f, front + 2.36f, 1.28f, 0.42f, 4.72f, wood);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(mesh, side * 2.20f, water + 0.20f, front + 2.08f, 3.31f, 0.38f, 0.68f, wood);
                Box(mesh, side * 2.24f, water + 0.20f, front + 4.35f, 3.24f, 0.38f, 0.69f, wood);
                if (detail)
                    Box(mesh, side * 3.65f, water + 0.32f, front + 4.30f, 0.16f, 1.13f, 0.16f, QuaySteel);
            }
        }

        private static void Box(MeshBuilder mesh, float x, float y, float z, float w, float h, float d, Color32 color) =>
            mesh.AddBox(new Vector3(x, y, z), new Vector3(w, h, d), color, color);
    }
}
