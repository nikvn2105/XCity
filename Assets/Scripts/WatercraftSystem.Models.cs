using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal static partial class WatercraftSystem
    {
        private static readonly Color32 BootTopRed = new Color32(124, 46, 40, 255);
        private static readonly Color32 BootTopDark = new Color32(42, 50, 58, 255);
        private static readonly Color32 DeckSteel = new Color32(94, 100, 104, 255);
        private static readonly Color32 DeckDark = new Color32(72, 78, 82, 255);
        private static readonly Color32 DeckTeak = new Color32(174, 136, 92, 255);
        private static readonly Color32 FenderBlack = new Color32(36, 38, 42, 255);
        private static readonly Color32 MetalLight = new Color32(214, 220, 224, 255);
        private static readonly Color32 MetalDark = new Color32(62, 68, 74, 255);
        private static readonly Color32 RescueOrange = new Color32(226, 94, 38, 255);
        private static readonly Color32 SailCream = new Color32(246, 244, 236, 255);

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
            var (tiles, beam, speed, hull0, hull1, trim0, trim1, name) = kind switch
            {
                VesselKind.CargoShip => (5f, 1.5f, 3.9f,
                    new Color32(42, 82, 118, 255), new Color32(46, 90, 102, 255),
                    new Color32(236, 232, 222, 255), new Color32(238, 198, 102, 255), UiText.ContainerShip),
                VesselKind.SuperContainer => (7f, 2f, 3.5f,
                    new Color32(46, 86, 68, 255), new Color32(38, 62, 88, 255),
                    new Color32(238, 236, 226, 255), new Color32(234, 226, 206, 255), UiText.SuperContainerShip),
                VesselKind.Ferry => (3f, 1f, 5.9f,
                    new Color32(34, 126, 138, 255), new Color32(44, 108, 152, 255),
                    new Color32(236, 238, 230, 255), new Color32(242, 240, 232, 255), UiText.FerryVessel),
                VesselKind.Tugboat => (1.5f, 0.7f, 5.1f,
                    new Color32(166, 62, 38, 255), new Color32(188, 96, 36, 255),
                    new Color32(236, 228, 212, 255), new Color32(240, 196, 78, 255), UiText.HarborTug),
                VesselKind.CoastGuard => (2f, 0.7f, 6.6f,
                    new Color32(236, 240, 242, 255), new Color32(48, 84, 136, 255),
                    new Color32(242, 244, 246, 255), new Color32(238, 240, 242, 255), UiText.CoastGuardVessel),
                _ => (1.5f, 0.6f, 5f,
                    new Color32(58, 76, 114, 255), new Color32(118, 62, 78, 255),
                    new Color32(246, 242, 234, 255), new Color32(248, 244, 236, 255), UiText.MarinaYacht)
            };

            Color32 hull = variant == 0 ? hull0 : hull1;
            Color32 trim = variant == 0 ? trim0 : trim1;
            const float tile = 4f;
            float length = tiles * tile;
            float width = beam * tile;
            bool cargo = kind is VesselKind.CargoShip or VesselKind.SuperContainer;
            float deck = kind == VesselKind.SuperContainer ? 0.92f : cargo ? 0.78f : kind == VesselKind.Ferry ? 0.50f : 0.42f;
            float bow = length * (kind switch
            {
                VesselKind.CoastGuard => variant == 0 ? 0.34f : 0.27f,
                VesselKind.Yacht => variant == 0 ? 0.35f : 0.28f,
                VesselKind.Tugboat => variant == 0 ? 0.22f : 0.18f,
                _ => variant == 0 ? 0.22f : 0.28f
            });
            float stern = length - bow;
            Color32 bootTop = (cargo || kind == VesselKind.Tugboat) ? BootTopRed : BootTopDark;
            Color32 deckColor = kind == VesselKind.Yacht ? DeckTeak : cargo ? DeckSteel : DeckDark;

            var mesh = new MeshBuilder();
            mesh.SetFrame(Vector3.back * (bow * 0.5f), 0);
            AddHullShape(mesh, width - 0.04f, stern, bow, deck, bootTop, hull, trim, deckColor);
            mesh.SetFrame(Vector3.zero, 0);

            void Box(float x, float y, float z, float w, float h, float d, Color32 side, Color32 top) =>
                mesh.AddBox(new Vector3(x, y, z), new Vector3(w, h, d), side, top);
            void BoxUniform(float x, float y, float z, float w, float h, float d, Color32 color) =>
                mesh.AddBox(new Vector3(x, y, z), new Vector3(w, h, d), color, color);

            Vector3 strobePos = new Vector3(0f, deck + 1.2f, 0f);

            if (kind == VesselKind.CargoShip)
            {
                // Forecastle breakwater & gunwale coaming
                Box(0, deck + 0.18f, length * 0.36f, width * 0.62f, 0.36f, length * 0.12f, hull, DeckDark);
                for (int side = -1; side <= 1; side += 2)
                    BoxUniform(side * (width * 0.47f), deck + 0.09f, -length * 0.04f, 0.12f, 0.18f, length * 0.72f, hull);

                float bridgeZ = variant == 0 ? -length * 0.35f : -length * 0.21f;
                float bridgeW = width * 0.76f;
                float bridgeL = length * 0.13f;
                float bridgeH = variant == 0 ? 1.85f : 1.65f;

                // Tiered bridge house + bridge wings + windows
                Box(0, deck + bridgeH * 0.45f, bridgeZ, bridgeW, bridgeH * 0.90f, bridgeL, trim, MetalLight);
                Box(0, deck + bridgeH * 0.88f, bridgeZ + bridgeL * 0.08f, width * 0.92f, 0.28f, bridgeL * 0.52f, trim, hull);
                BoxUniform(0, deck + bridgeH * 0.88f, bridgeZ + bridgeL * 0.10f, width * 0.94f, 0.18f, bridgeL * 0.44f, GlassDark);
                // Funnel with dark exhaust cap
                float funnelX = variant == 0 ? 0f : -width * 0.18f;
                Box(funnelX, deck + bridgeH + 0.38f, bridgeZ - bridgeL * 0.28f, 0.66f, 0.76f, 0.74f, hull, MetalDark);
                BoxUniform(funnelX, deck + bridgeH + 0.76f, bridgeZ - bridgeL * 0.28f, 0.58f, 0.12f, 0.64f, MetalDark);
                // Radar mast & lifeboats
                BoxUniform(0, deck + bridgeH + 0.52f, bridgeZ + bridgeL * 0.14f, 0.10f, 0.90f, 0.10f, MetalLight);
                BoxUniform(0, deck + bridgeH + 0.82f, bridgeZ + bridgeL * 0.14f, 0.62f, 0.08f, 0.10f, MetalLight);
                for (int side = -1; side <= 1; side += 2)
                    BoxUniform(side * (bridgeW * 0.52f), deck + 0.65f, bridgeZ, 0.20f, 0.22f, 0.62f, RescueOrange);

                // Distinct container bays with hatch coamings
                int rows = 5;
                int cols = 7;
                for (int row = 0; row < rows; row++)
                {
                    float z = length * (-0.38f + 0.66f * (row + 0.5f) / rows);
                    if (Mathf.Abs(z - bridgeZ) < bridgeL * 0.82f) continue;
                    if (variant == 1 && row == 2)
                    {
                        // Variant 1 deck cargo crane pedestal between bays
                        BoxUniform(0, deck + 0.95f, z, 0.46f, 1.90f, 0.46f, trim);
                        BoxUniform(0, deck + 1.85f, z + 0.95f, 0.22f, 0.20f, 2.20f, trim);
                        continue;
                    }
                    BoxUniform(0, deck + 0.05f, z, width * 0.84f, 0.10f, 2.38f, DeckDark);
                    AddDeckContainers(z, deck + .10f, width * .78f, cols, row, 1, variant == 0 ? 2 : 3);
                }
                strobePos = new Vector3(0f, deck + bridgeH + 1.02f, bridgeZ + bridgeL * 0.14f);
            }
            else if (kind == VesselKind.SuperContainer)
            {
                // Raised forecastle breakwater + side catwalk coamings
                Box(0, deck + 0.24f, length * 0.39f, width * 0.68f, 0.48f, length * 0.11f, hull, DeckDark);
                for (int side = -1; side <= 1; side += 2)
                    BoxUniform(side * (width * 0.48f), deck + 0.12f, -length * 0.04f, 0.16f, 0.24f, length * 0.76f, hull);

                float bridgeZ = variant == 0 ? length * 0.10f : -length * 0.34f;
                float funnelZ = variant == 0 ? -length * 0.30f : -length * 0.40f;
                float bridgeW = width * 0.82f;
                float bridgeL = length * 0.10f;
                float bridgeH = variant == 0 ? 2.55f : 2.35f;

                // Tall bridge island with panoramic wings
                Box(0, deck + bridgeH * 0.46f, bridgeZ, bridgeW, bridgeH * 0.92f, bridgeL, trim, MetalLight);
                Box(0, deck + bridgeH * 0.90f, bridgeZ + bridgeL * 0.06f, width * 0.98f, 0.32f, bridgeL * 0.55f, trim, hull);
                BoxUniform(0, deck + bridgeH * 0.90f, bridgeZ + bridgeL * 0.08f, width * 1.0f, 0.20f, bridgeL * 0.46f, GlassDark);
                BoxUniform(0, deck + bridgeH + 0.60f, bridgeZ, 0.12f, 1.15f, 0.12f, MetalLight);
                BoxUniform(0, deck + bridgeH + 0.98f, bridgeZ, 0.85f, 0.10f, 0.12f, MetalLight);

                // Separate aft engine casing & funnel (Variant 0 twin-island) or twin funnels (Variant 1)
                if (variant == 0)
                {
                    Box(0, deck + 0.95f, funnelZ, width * 0.46f, 1.90f, length * 0.09f, trim, DeckDark);
                    Box(0, deck + 2.35f, funnelZ, 1.10f, 1.05f, 1.15f, hull, MetalDark);
                    BoxUniform(0, deck + 2.90f, funnelZ, 0.96f, 0.16f, 1.02f, MetalDark);
                }
                else
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Box(side * 1.15f, deck + bridgeH + 0.45f, funnelZ, 0.72f, 0.95f, 0.86f, hull, MetalDark);
                        BoxUniform(side * 1.15f, deck + bridgeH + 0.94f, funnelZ, 0.62f, 0.14f, 0.74f, MetalDark);
                    }
                }

                int rows = 7;
                int cols = 9;
                for (int row = 0; row < rows; row++)
                {
                    float z = length * (-0.39f + 0.70f * (row + 0.5f) / rows);
                    if (Mathf.Abs(z - bridgeZ) < bridgeL * 0.95f) continue;
                    if (variant == 0 && Mathf.Abs(z - funnelZ) < length * 0.075f) continue;
                    BoxUniform(0, deck + 0.06f, z, width * 0.86f, 0.12f, 2.36f, DeckDark);
                    AddDeckContainers(z, deck + .12f, width * .80f, cols, row, 2, 2);
                }
                strobePos = new Vector3(0f, deck + bridgeH + 1.22f, bridgeZ);
            }
            else if (kind == VesselKind.Ferry)
            {
                // Side railings & dock-facing boarding doors
                for (int side = -1; side <= 1; side += 2)
                {
                    BoxUniform(side * (width * 0.47f), deck + 0.16f, -length * 0.02f, 0.08f, 0.26f, length * 0.74f, trim);
                    BoxUniform(side * (width * 0.43f), deck + 0.44f, length * 0.06f, 0.08f, 0.72f, 0.90f, GlassDark);
                }

                if (variant == 0)
                {
                    // Double-deck commuter ferry: lower salon + upper lounge + forward wheelhouse
                    Box(0, deck + 0.48f, -length * 0.06f, width * 0.80f, 0.96f, length * 0.62f, trim, DeckSteel);
                    BoxUniform(0, deck + 0.58f, -length * 0.06f, width * 0.82f, 0.34f, length * 0.54f, GlassDark);
                    Box(0, deck + 1.28f, -length * 0.10f, width * 0.68f, 0.64f, length * 0.42f, trim, hull);
                    BoxUniform(0, deck + 1.34f, -length * 0.08f, width * 0.70f, 0.26f, length * 0.36f, GlassDark);
                    // Aft upper deck passenger benches
                    for (int b = -1; b <= 1; b += 2)
                        BoxUniform(b * width * 0.24f, deck + 1.06f, -length * 0.36f, 0.22f, 0.18f, 1.20f, RescueOrange);
                    strobePos = new Vector3(0f, deck + 1.76f, -length * 0.05f);
                }
                else
                {
                    // Double-ended Ro-Pax ferry: wide main passenger hall + central perched bridge + fore/aft ramps
                    Box(0, deck + 0.52f, 0f, width * 0.86f, 1.04f, length * 0.54f, trim, DeckSteel);
                    BoxUniform(0, deck + 0.64f, 0f, width * 0.88f, 0.32f, length * 0.46f, GlassDark);
                    Box(0, deck + 1.34f, 0f, width * 0.58f, 0.58f, length * 0.24f, trim, hull);
                    BoxUniform(0, deck + 1.40f, 0f, width * 0.60f, 0.22f, length * 0.20f, GlassDark);
                    // Fore & aft loading ramp aprons + benches
                    BoxUniform(0, deck + 0.06f, length * 0.36f, width * 0.66f, 0.12f, 1.05f, DeckSteel);
                    BoxUniform(0, deck + 0.06f, -length * 0.39f, width * 0.66f, 0.12f, 0.90f, DeckSteel);
                    for (int s = -1; s <= 1; s += 2)
                        BoxUniform(s * width * 0.28f, deck + 1.12f, -length * 0.18f, 0.20f, 0.16f, 1.0f, trim);
                    strobePos = new Vector3(0f, deck + 1.78f, 0f);
                }
            }
            else if (kind == VesselKind.Tugboat)
            {
                // Heavy black rubber bow & side tire fenders
                BoxUniform(0, deck * 0.55f, length * 0.46f, width * 0.72f, 0.38f, 0.36f, FenderBlack);
                for (int side = -1; side <= 1; side += 2)
                    BoxUniform(side * (width * 0.51f), deck * 0.54f, -length * 0.04f, 0.22f, 0.34f, length * 0.68f, FenderBlack);

                if (variant == 0)
                {
                    // Classic harbor stern-drive tug: forward cabin, twin exhaust stacks, aft winch & tow hook
                    Box(0, deck + 0.46f, length * 0.06f, width * 0.66f, 0.92f, length * 0.34f, trim, hull);
                    BoxUniform(0, deck + 0.72f, length * 0.08f, width * 0.68f, 0.26f, length * 0.30f, GlassDark);
                    for (int side = -1; side <= 1; side += 2)
                        mesh.AddCylinder(new Vector3(side * 0.36f, deck + 0.85f, -length * 0.12f), 0.13f, 0.11f, 0.62f, 6, hull, MetalDark, true, MetalDark);
                    // Aft towing winch & tow hook
                    BoxUniform(0, deck + 0.22f, -length * 0.26f, width * 0.46f, 0.36f, 0.54f, MetalDark);
                    BoxUniform(0, deck + 0.28f, -length * 0.36f, 0.20f, 0.24f, 0.28f, RescueOrange);
                    strobePos = new Vector3(0f, deck + 1.48f, length * 0.08f);
                }
                else
                {
                    // Escort azimuth tug: taller panoramic control tower, fire monitor, wide aft staple arch
                    Box(0, deck + 0.42f, length * 0.02f, width * 0.72f, 0.84f, length * 0.38f, trim, DeckDark);
                    Box(0, deck + 1.06f, length * 0.06f, width * 0.52f, 0.50f, length * 0.24f, trim, hull);
                    BoxUniform(0, deck + 1.12f, length * 0.06f, width * 0.54f, 0.24f, length * 0.22f, GlassDark);
                    BoxUniform(0, deck + 1.40f, length * 0.16f, 0.14f, 0.22f, 0.42f, RescueOrange);
                    // Aft towing staple arch & winch drum
                    BoxUniform(0, deck + 0.24f, -length * 0.28f, width * 0.56f, 0.34f, 0.46f, MetalDark);
                    BoxUniform(0, deck + 0.52f, -length * 0.36f, width * 0.54f, 0.12f, 0.14f, trim);
                    strobePos = new Vector3(0f, deck + 1.56f, length * 0.04f);
                }
            }
            else if (kind == VesselKind.CoastGuard)
            {
                // Iconic rescue orange diagonal stripe & foredeck gunwale
                for (int side = -1; side <= 1; side += 2)
                    BoxUniform(side * (width * 0.48f), deck * 0.56f, length * 0.16f, 0.08f, 0.32f, length * 0.14f, RescueOrange);

                if (variant == 0)
                {
                    // Fast patrol cutter: sharp bow, raked low cabin, radar arch, stern RIB launch bay
                    Box(0, deck + 0.42f, -length * 0.04f, width * 0.68f, 0.84f, length * 0.38f, trim, MetalLight);
                    BoxUniform(0, deck + 0.62f, length * 0.02f, width * 0.70f, 0.24f, length * 0.28f, GlassDark);
                    BoxUniform(0, deck + 0.16f, length * 0.26f, width * 0.34f, 0.24f, 0.58f, MetalDark);
                    // Radar mast & spinning bar
                    BoxUniform(0, deck + 1.12f, -length * 0.06f, 0.12f, 0.62f, 0.12f, MetalLight);
                    BoxUniform(0, deck + 1.38f, -length * 0.06f, 0.72f, 0.09f, 0.14f, RescueOrange);
                    strobePos = new Vector3(0f, deck + 1.52f, -length * 0.06f);
                }
                else
                {
                    // Offshore rescue cruiser: two-tier bridge, twin radar domes, open aft recovery deck with davit
                    Box(0, deck + 0.44f, length * 0.02f, width * 0.76f, 0.88f, length * 0.42f, trim, RescueOrange);
                    BoxUniform(0, deck + 0.62f, length * 0.06f, width * 0.78f, 0.26f, length * 0.34f, GlassDark);
                    Box(0, deck + 1.06f, -length * 0.02f, width * 0.54f, 0.42f, length * 0.22f, trim, MetalLight);
                    BoxUniform(0, deck + 1.12f, length * 0.02f, width * 0.56f, 0.18f, length * 0.16f, GlassDark);
                    for (int side = -1; side <= 1; side += 2)
                        mesh.AddCylinder(new Vector3(side * 0.34f, deck + 1.28f, -length * 0.04f), 0.15f, 0.12f, 0.20f, 6, MetalLight, MetalLight, true, MetalLight);
                    // Stern recovery frame
                    BoxUniform(0, deck + 0.36f, -length * 0.34f, width * 0.56f, 0.54f, 0.14f, RescueOrange);
                    strobePos = new Vector3(0f, deck + 1.56f, -length * 0.02f);
                }
            }
            else
            {
                // Yacht: Variant 0 = Sloop Sailboat (mast + mainsail + jib); Variant 1 = Luxury Flybridge Motor Yacht
                if (variant == 0)
                {
                    // Low flush cabin trunk + recessed cockpit
                    Box(0, deck + 0.20f, -length * 0.04f, width * 0.56f, 0.40f, length * 0.36f, trim, trim);
                    BoxUniform(0, deck + 0.24f, -length * 0.02f, width * 0.58f, 0.14f, length * 0.24f, GlassDark);
                    // Tapered mast + boom
                    float mastBase = deck + 0.38f;
                    mesh.AddCylinder(new Vector3(0f, mastBase, length * 0.04f), 0.065f, 0.035f, 3.05f, 6, MetalLight, MetalLight, true, MetalLight);
                    BoxUniform(0f, mastBase + 0.35f, -length * 0.16f, 0.06f, 0.06f, 1.75f, MetalDark);
                    // Crisp triangular mainsail (both faces)
                    Vector3 mTack = new Vector3(0f, mastBase + 0.38f, length * 0.02f);
                    Vector3 mClew = new Vector3(0.06f, mastBase + 0.38f, -length * 0.32f);
                    Vector3 mHead = new Vector3(0f, mastBase + 2.95f, length * 0.02f);
                    mesh.AddTriangle(mTack, mClew, mHead, Vector3.right, SailCream);
                    mesh.AddTriangle(mTack, mHead, mClew, Vector3.left, SailCream);
                    // Forward jib foresail
                    Vector3 jTack = new Vector3(0f, deck + 0.16f, length * 0.42f);
                    Vector3 jClew = new Vector3(-0.05f, mastBase + 0.42f, length * 0.08f);
                    Vector3 jHead = new Vector3(0f, mastBase + 2.55f, length * 0.06f);
                    mesh.AddTriangle(jTack, jClew, jHead, Vector3.right, SailCream);
                    mesh.AddTriangle(jTack, jHead, jClew, Vector3.left, SailCream);
                    strobePos = new Vector3(0f, mastBase + 3.12f, length * 0.04f);
                }
                else
                {
                    // Sleek flybridge motor yacht (no sails): sculpted main salon + upper flybridge + radar arch + swim platform
                    BoxUniform(0, deck * 0.45f, -length * 0.48f, width * 0.84f, 0.18f, 0.56f, DeckTeak);
                    Box(0, deck + 0.36f, -length * 0.04f, width * 0.72f, 0.72f, length * 0.48f, trim, trim);
                    BoxUniform(0, deck + 0.46f, length * 0.02f, width * 0.74f, 0.24f, length * 0.36f, GlassDark);
                    // Flybridge deck & windbreak + radar arch
                    Box(0, deck + 0.88f, -length * 0.08f, width * 0.56f, 0.34f, length * 0.26f, trim, DeckTeak);
                    BoxUniform(0, deck + 0.96f, length * 0.03f, width * 0.56f, 0.16f, 0.14f, GlassDark);
                    BoxUniform(0, deck + 1.24f, -length * 0.14f, width * 0.58f, 0.12f, 0.16f, hull);
                    for (int side = -1; side <= 1; side += 2)
                        BoxUniform(side * (width * 0.26f), deck + 1.06f, -length * 0.14f, 0.10f, 0.36f, 0.14f, hull);
                    strobePos = new Vector3(0f, deck + 1.38f, -length * 0.14f);
                }
            }

            var parts = new List<byte>(mesh.VertexCount + 48);
            void Mark(int start, byte part)
            {
                while (parts.Count < start) parts.Add(PartHull);
                while (parts.Count < mesh.VertexCount) parts.Add(part);
            }
            int glow = mesh.VertexCount;
            BoxUniform(strobePos.x, strobePos.y, strobePos.z, 0.24f, 0.18f, 0.22f, NavGlowWhite);
            Mark(glow, PartStrobe);

            if (cargo)
            {
                int lift = mesh.VertexCount;
                IntermodalContainerMesh.Add(mesh, Vector3.zero, BuildingMeshFactory.PortContainerColors[variant]);
                Mark(lift, PartCargoLift);
            }

            AddWakeFoam(mesh, parts, -length * 0.50f, width * 0.46f, length * 0.42f, Mark);
            VesselTemplate template = Bake(mesh, parts, kind, name, speed, width, kind == VesselKind.CoastGuard
                ? new Color32(65, 157, 255, 0) : kind == VesselKind.Tugboat ? new Color32(255, 181, 43, 0) : NavGlowWhite);
            template.Length = length;
            return template;

            void AddDeckContainers(float z, float baseY, float bayWidth, int columns, int row, int minStack, int variants)
            {
                for (int block = -1; block <= 1; block += 2)
                for (int col = 0; col < columns; col++)
                {
                    float x = bayWidth * ((col + .5f) / columns - .5f);
                    int stack = minStack + (col + row + variant) % variants;
                    for (int level = 0; level < stack; level++)
                    {
                        float y = baseY + IntermodalContainerMesh.HalfHeight + level * IntermodalContainerMesh.Height;
                        var color = BuildingMeshFactory.PortContainerColors[(row * 3 + col + level + variant + block + 1) % 4];
                        IntermodalContainerMesh.Add(mesh, new Vector3(x, y, z + block * .46f), color, detailed: false);
                    }
                }
            }
        }

        private static VesselTemplate Template(VesselKind kind, int variant) => _templates[(int)kind * 2 + (variant & 1)];

        internal static Mesh BuildLogisticsMesh(bool ferry)
        {
            EnsureTemplates();
            var model = Template(ferry ? VesselKind.Ferry : VesselKind.CargoShip, 0);
            var mesh = new Mesh { name = ferry ? "V2 ferry" : "V2 cargo ship" };
            mesh.vertices = model.Vertices;
            mesh.normals = model.Normals;
            mesh.colors32 = model.Colors;
            mesh.triangles = model.Triangles;
            return mesh;
        }

        internal static Mesh BuildCargoShipMesh(int deckContainers)
        {
            const float length = 20f;
            const float width = 6f;
            const float deck = 0.78f;
            const float bow = length * 0.22f;
            const float stern = length - bow;
            var hull = new Color32(42, 82, 118, 255);
            var trim = new Color32(236, 232, 222, 255);

            var mesh = new MeshBuilder();
            mesh.SetFrame(Vector3.back * (bow * 0.5f), 0);
            AddHullShape(mesh, width - 0.04f, stern, bow, deck, BootTopRed, hull, trim, DeckSteel);
            mesh.SetFrame(Vector3.zero, 0);

            void Box(float x, float y, float z, float w, float h, float d, Color32 side, Color32 top) =>
                mesh.AddBox(new Vector3(x, y, z), new Vector3(w, h, d), side, top);
            void BoxUniform(float x, float y, float z, float w, float h, float d, Color32 color) =>
                mesh.AddBox(new Vector3(x, y, z), new Vector3(w, h, d), color, color);

            // Forecastle breakwater & gunwale coaming
            Box(0, deck + 0.18f, length * 0.36f, width * 0.62f, 0.36f, length * 0.12f, hull, DeckDark);
            for (int side = -1; side <= 1; side += 2)
                BoxUniform(side * (width * 0.47f), deck + 0.09f, -length * 0.04f, 0.12f, 0.18f, length * 0.72f, hull);

            // Aft tiered bridge house, wings, funnel, mast & lifeboats
            float bridgeZ = -length * 0.35f;
            float bridgeW = width * 0.76f;
            float bridgeL = length * 0.13f;
            const float bridgeH = 1.85f;
            Box(0, deck + bridgeH * 0.45f, bridgeZ, bridgeW, bridgeH * 0.90f, bridgeL, trim, MetalLight);
            Box(0, deck + bridgeH * 0.88f, bridgeZ + bridgeL * 0.08f, width * 0.92f, 0.28f, bridgeL * 0.52f, trim, hull);
            BoxUniform(0, deck + bridgeH * 0.88f, bridgeZ + bridgeL * 0.10f, width * 0.94f, 0.18f, bridgeL * 0.44f, GlassDark);
            Box(0f, deck + bridgeH + 0.38f, bridgeZ - bridgeL * 0.28f, 0.66f, 0.76f, 0.74f, hull, MetalDark);
            BoxUniform(0f, deck + bridgeH + 0.76f, bridgeZ - bridgeL * 0.28f, 0.58f, 0.12f, 0.64f, MetalDark);
            BoxUniform(0, deck + bridgeH + 0.52f, bridgeZ + bridgeL * 0.14f, 0.10f, 0.90f, 0.10f, MetalLight);
            BoxUniform(0, deck + bridgeH + 0.82f, bridgeZ + bridgeL * 0.14f, 0.62f, 0.08f, 0.10f, MetalLight);
            for (int side = -1; side <= 1; side += 2)
                BoxUniform(side * (bridgeW * 0.52f), deck + 0.65f, bridgeZ, 0.20f, 0.22f, 0.62f, RescueOrange);

            // 4 cargo bay hatch coamings + exact count of loaded deck containers
            float[] bayZ = { -3.64f, -1.00f, 1.64f, 4.28f };
            for (int b = 0; b < bayZ.Length; b++)
                BoxUniform(0, deck + 0.05f, bayZ[b], width * 0.84f, 0.10f, 2.38f, DeckDark);

            int count = Mathf.Clamp(deckContainers, 0, 64);
            const int cols = 4;
            float bayWidth = width * 0.76f;
            float colStep = bayWidth / cols;
            for (int i = 0; i < count; i++)
            {
                int tier = i / (bayZ.Length * cols);
                int rem = i % (bayZ.Length * cols);
                int bay = rem % bayZ.Length;
                int col = rem / bayZ.Length;
                float x = (col - (cols - 1) * 0.5f) * colStep;
                float y = deck + 0.10f + 0.32f + tier * 0.66f;
                var paint = BuildingMeshFactory.PortContainerColors[(i * 3 + bay + tier) % BuildingMeshFactory.PortContainerColors.Length];
                BoxUniform(x, y, bayZ[bay], colStep * 0.86f, 0.62f, 2.26f, paint);
            }

            var result = new Mesh { name = "V2 cargo ship (" + count + ")" };
            mesh.ApplyTo(result);
            return result;
        }

#if XCITY_CAPTURE_PREVIEW
        internal static void VerifyCargoLiftSizes()
        {
            EnsureTemplates();
            foreach (var template in _templates)
            {
                if (template.Kind is not (VesselKind.CargoShip or VesselKind.SuperContainer)) continue;
                var bounds = new Bounds(Vector3.zero, Vector3.zero);
                for (int i = 0; i < template.Vertices.Length; i++)
                    if (template.PartIds[i] == PartCargoLift) bounds.Encapsulate(template.Vertices[i]);
                IntermodalContainerMesh.VerifySize(bounds.size, "ship crane");
            }
        }
#endif
    }
}
