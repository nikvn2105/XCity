using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 QuayConcrete = new Color32(164, 163, 154, 255);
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
