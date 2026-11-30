using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal sealed partial class WatercraftSystem
    {
        private static void EnsureTemplates()
        {
            if (_templates != null) return;
            _templates = new VesselTemplate[12];
            for (int kind = 0; kind < _templates.Length / 2; kind++)
            for (int variant = 0; variant < 2; variant++)
                _templates[kind * 2 + variant] = BuildMarineVessel((VesselKind)kind, variant);
        }

        private static VesselTemplate BuildMarineVessel(VesselKind kind, int variant)
        {
            var (tiles, beam, speed, hull, trim, name) = kind switch
            {
                VesselKind.CargoShip => (5f, 1.5f, 3.9f, new Color32(41, 88, 126, 255), new Color32(241, 193, 87, 255), UiText.ContainerShip),
                VesselKind.SuperContainer => (7f, 2f, 3.5f, new Color32(59, 91, 73, 255), new Color32(247, 234, 190, 255), UiText.SuperContainerShip),
                VesselKind.Ferry => (3f, 1f, 5.9f, new Color32(34, 131, 145, 255), new Color32(231, 234, 216, 255), UiText.FerryVessel),
                VesselKind.Tugboat => (1.5f, 0.7f, 5.1f, new Color32(169, 70, 39, 255), new Color32(238, 168, 62, 255), UiText.HarborTug),
                VesselKind.CoastGuard => (2f, 0.7f, 6.6f, new Color32(58, 96, 151, 255), new Color32(244, 246, 242, 255), UiText.CoastGuardVessel),
                _ => (1.5f, 0.6f, 5f, new Color32(117, 71, 125, 255), new Color32(250, 230, 201, 255), UiText.MarinaYacht)
            };
            const float tile = 4f;
            float length = tiles * tile, width = beam * tile;
            bool cargo = kind is VesselKind.CargoShip or VesselKind.SuperContainer;
            float deck = cargo ? 0.76f : 0.44f;
            float bow = length * (variant == 0 ? 0.22f : 0.31f);
            float stern = length - bow;
            var mesh = new MeshBuilder();
            mesh.SetFrame(Vector3.back * (bow * 0.5f), 0);
            Color32 deckColor = new Color32(90, 94, 93, 255);
            AddHullShape(mesh, width - 0.02f, stern, bow, deck, hull, trim, deckColor);
            mesh.SetFrame(Vector3.zero, 0);

            void Box(float x, float y, float z, float w, float h, float d, Color32 color) =>
                mesh.AddBox(new Vector3(x, y, z), new Vector3(w, h, d), color, color);

            float cabinZ = length * (cargo ? variant == 0 ? -0.35f : -0.20f : variant == 0 ? -0.10f : 0.03f);
            float cabinLength = length * (cargo ? 0.13f : kind == VesselKind.Ferry ? 0.56f : 0.30f);
            float cabinWidth = width * (cargo ? 0.76f : kind == VesselKind.Yacht ? 0.59f : 0.79f);
            float cabinHeight = cargo ? 1.72f : kind == VesselKind.Ferry ? 1.12f : 0.84f;
            Box(0, deck + cabinHeight * 0.5f, cabinZ, cabinWidth, cabinHeight, cabinLength, trim);
            Box(0, deck + cabinHeight * 0.79f, cabinZ, cabinWidth + 0.02f, 0.26f, cabinLength + 0.02f, GlassDark);
            Box(0, deck + cabinHeight, cabinZ, cabinWidth + 0.11f, 0.13f, cabinLength + 0.18f, hull);

            if (cargo)
            {
                int rows = kind == VesselKind.SuperContainer ? 7 : 5;
                int columns = kind == VesselKind.SuperContainer ? 5 : 4;
                for (int row = 0; row < rows; row++)
                {
                    float z = length * (-0.39f + 0.67f * (row + 0.5f) / rows);
                    if (Mathf.Abs(z - cabinZ) < cabinLength * 0.75f) continue;
                    for (int col = 0; col < columns; col++)
                    {
                        float x = width * 0.81f * ((col + 0.5f) / columns - 0.5f);
                        int stack = 1 + (col + row + variant) % (variant == 0 ? 2 : 3);
                        for (int level = 0; level < stack; level++)
                            IndustrialMeshFactory.AddIsoContainer(mesh, new Vector3(x, deck + 0.28f + level * 0.56f, z),
                                Mathf.Min(2.32f, length * 0.60f / rows), 1,
                                BuildingMeshFactory.PortContainerColors[(row * 3 + col + level + variant) % 4]);
                    }
                }
                Box(width * (variant == 0 ? 0f : -0.19f), deck + cabinHeight + 0.36f, cabinZ - cabinLength * 0.30f,
                    0.69f, 0.74f, 0.76f, hull);
            }
            else if (kind == VesselKind.Ferry)
            {
                if (variant == 0)
                {
                    Box(0, deck + cabinHeight + 0.37f, cabinZ - cabinLength * 0.18f, cabinWidth * 0.77f, 0.63f, cabinLength * 0.43f, trim);
                    Box(0, deck + cabinHeight + 0.63f, cabinZ - cabinLength * 0.18f, cabinWidth * 0.81f, 0.17f, cabinLength * 0.46f, GlassDark);
                }
                else
                {
                    Box(0, deck + cabinHeight + 0.15f, -length * 0.20f, width * 0.89f, 0.22f, length * 0.42f, hull);
                    for (int i = -1; i <= 1; i++)
                        Box(i * width * 0.26f, deck + 0.12f, length * 0.30f, 0.12f, 0.18f, length * 0.15f, trim);
                }
            }
            else if (kind == VesselKind.Yacht)
            {
                if (variant == 0)
                {
                    float mast = deck + 1.2f;
                    Box(0, mast + 0.68f, 0, 0.10f, 2.0f, 0.10f, trim);
                    Vector3 bottom = new Vector3(0, mast - 0.18f, -1.48f);
                    Vector3 corner = new Vector3(0, mast - 0.18f, 0.08f);
                    Vector3 peak = new Vector3(0, mast + 1.55f, 0.04f);
                    mesh.AddTriangle(bottom, corner, peak, Vector3.right, trim);
                    mesh.AddTriangle(bottom, peak, corner, Vector3.left, trim);
                }
                else Box(0, deck + 0.65f, -length * 0.30f, width * 0.67f, 0.16f, length * 0.21f, trim);
            }
            else if (kind == VesselKind.Tugboat)
            {
                Box(0, deck + 0.19f, -length * 0.31f, width * 0.55f, 0.37f, variant == 0 ? 0.51f : 0.90f, GlassDark);
                for (int side = -1; side <= 1; side += 2)
                    Box(side * width * 0.48f, deck * 0.56f, 0, 0.19f, 0.34f, length * 0.58f, GlassDark);
            }
            else
            {
                Box(0, deck + 0.12f, length * 0.28f, width * 0.48f, 0.23f, variant == 0 ? 0.6f : 1.1f, trim);
                if (variant == 1) Box(0, deck + cabinHeight + 0.30f, cabinZ, 0.70f, 0.53f, 0.13f, trim);
            }

            var parts = new List<byte>(mesh.VertexCount + 32);
            void Mark(int start, byte part)
            {
                while (parts.Count < start) parts.Add(PartHull);
                while (parts.Count < mesh.VertexCount) parts.Add(part);
            }
            int glow = mesh.VertexCount;
            Box(0, deck + cabinHeight + 0.19f, cabinZ + cabinLength * 0.24f, 0.30f, 0.22f, 0.26f, NavGlowWhite);
            Mark(glow, PartStrobe);
            if (cargo)
            {
                int lift = mesh.VertexCount;
                IndustrialMeshFactory.AddIsoContainer(mesh, Vector3.zero, 2.18f, 1,
                    BuildingMeshFactory.PortContainerColors[variant]);
                Mark(lift, PartCargoLift);
            }
            AddWakeFoam(mesh, parts, -length * 0.51f, width * 0.45f, length * 0.32f, Mark);
            VesselTemplate template = Bake(mesh, parts, kind, name, speed, width, kind == VesselKind.CoastGuard
                ? new Color32(65, 157, 255, 0) : kind == VesselKind.Tugboat ? new Color32(255, 181, 43, 0) : NavGlowWhite);
            template.Length = length;
            return template;
        }

        private static VesselTemplate Template(VesselKind kind, int variant) => _templates[(int)kind * 2 + (variant & 1)];
    }
}
