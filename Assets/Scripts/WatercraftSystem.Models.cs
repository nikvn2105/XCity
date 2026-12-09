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
        private static readonly Color32 BridgeWhite = new Color32(244, 246, 248, 255);
        private static readonly Color32 FunnelLineOrange = new Color32(220, 86, 36, 255);
        private static readonly Color32 FunnelLineCrimson = new Color32(184, 44, 42, 255);
        private static readonly Color32[] ShipContainerColors =
        {
            new Color32(174, 56, 42, 255),   // brick red
            new Color32(36, 102, 152, 255),  // ocean blue
            new Color32(46, 128, 86, 255),   // sea green
            new Color32(214, 118, 38, 255),  // shipping orange
            new Color32(126, 134, 142, 255)  // steel grey
        };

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
            float deck = kind == VesselKind.SuperContainer ? 2.15f : cargo ? 1.65f : kind == VesselKind.Ferry ? 0.50f : 0.42f;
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
                // Raised forecastle deck, breakwater wall, bow railings & anchor posts
                float forecastleZ = length * 0.37f;
                float forecastleH = 0.56f;
                Box(0, deck + forecastleH * 0.5f, forecastleZ, width * 0.66f, forecastleH, length * 0.14f, hull, DeckSteel);
                Box(0, deck + forecastleH + 0.24f, length * 0.31f, width * 0.64f, 0.48f, 0.22f, hull, MetalLight);
                // Bow anchor windlass, bollards & perimeter railings
                BoxUniform(0, deck + forecastleH + 0.14f, forecastleZ + 0.38f, width * 0.30f, 0.28f, 0.42f, MetalDark);
                BoxUniform(0, deck + forecastleH + 0.36f, length * 0.44f, 0.12f, 0.72f, 0.12f, MetalLight);
                for (int side = -1; side <= 1; side += 2)
                {
                    BoxUniform(side * (width * 0.31f), deck + forecastleH + 0.15f, forecastleZ, 0.07f, 0.30f, length * 0.13f, BridgeWhite);
                    BoxUniform(side * (width * 0.22f), deck + forecastleH + 0.14f, forecastleZ + 0.52f, 0.14f, 0.28f, 0.14f, MetalDark);
                    BoxUniform(side * (width * 0.47f), deck + 0.15f, -length * 0.05f, 0.14f, 0.30f, length * 0.72f, hull);
                    BoxUniform(side * (width * 0.48f), deck + 0.33f, -length * 0.05f, 0.06f, 0.08f, length * 0.72f, BridgeWhite);
                }

                // 5-6 deck tall white accommodation bridge tower rising well above 3-4 container tiers
                float bridgeZ = variant == 0 ? -length * 0.35f : -length * 0.21f;
                float bridgeW = width * 0.78f;
                float bridgeL = length * 0.13f;
                float bridgeH = variant == 0 ? 3.30f : 3.05f;
                int deckTiers = variant == 0 ? 6 : 5;
                float lowerH = bridgeH * 0.42f;
                float upperH = bridgeH * 0.44f;

                Box(0, deck + lowerH * 0.5f, bridgeZ, bridgeW, lowerH, bridgeL, BridgeWhite, MetalLight);
                Box(0, deck + lowerH + upperH * 0.5f, bridgeZ + bridgeL * 0.04f, bridgeW * 0.90f, upperH, bridgeL * 0.84f, BridgeWhite, MetalLight);
                for (int tier = 0; tier < deckTiers - 1; tier++)
                {
                    float ty = deck + 0.34f + tier * ((bridgeH - 0.58f) / (deckTiers - 1));
                    float tw = tier < 2 ? bridgeW + 0.04f : bridgeW * 0.90f + 0.04f;
                    BoxUniform(0, ty, bridgeZ + bridgeL * 0.04f, tw, 0.13f, bridgeL * 0.74f, GlassDark);
                }
                // Cantilevered navigation bridge deck + panoramic bridge wings & under-wing struts
                float navY = deck + bridgeH - 0.18f;
                Box(0, navY, bridgeZ + bridgeL * 0.10f, width * 1.04f, 0.36f, bridgeL * 0.52f, BridgeWhite, hull);
                BoxUniform(0, navY + 0.03f, bridgeZ + bridgeL * 0.12f, width * 1.06f, 0.20f, bridgeL * 0.44f, GlassDark);
                for (int side = -1; side <= 1; side += 2)
                {
                    BoxUniform(side * (width * 0.46f), navY - 0.28f, bridgeZ + bridgeL * 0.10f, 0.10f, 0.26f, 0.16f, MetalLight);
                    BoxUniform(side * (bridgeW * 0.53f), deck + 0.82f, bridgeZ, 0.22f, 0.26f, 0.68f, RescueOrange);
                }

                // Prominent shipping-line funnel with dark exhaust cap
                Color32 funnelPaint = variant == 0 ? FunnelLineOrange : FunnelLineCrimson;
                float funnelX = variant == 0 ? 0f : -width * 0.18f;
                Box(funnelX, deck + bridgeH + 0.52f, bridgeZ - bridgeL * 0.30f, 0.78f, 1.08f, 0.86f, funnelPaint, MetalDark);
                BoxUniform(funnelX, deck + bridgeH + 1.08f, bridgeZ - bridgeL * 0.30f, 0.68f, 0.18f, 0.74f, MetalDark);
                // Tall radar mast with yardarm & scanner bar
                BoxUniform(0, deck + bridgeH + 0.64f, bridgeZ + bridgeL * 0.14f, 0.11f, 1.24f, 0.11f, MetalLight);
                BoxUniform(0, deck + bridgeH + 0.94f, bridgeZ + bridgeL * 0.14f, 0.78f, 0.07f, 0.09f, MetalLight);
                BoxUniform(0, deck + bridgeH + 1.14f, bridgeZ + bridgeL * 0.14f, 0.56f, 0.08f, 0.10f, BridgeWhite);

                // Distinct container bays with hatch coamings and 3-4 high container tiers
                int rows = 5;
                int cols = 7;
                for (int row = 0; row < rows; row++)
                {
                    float z = length * (-0.38f + 0.66f * (row + 0.5f) / rows);
                    if (Mathf.Abs(z - bridgeZ) < bridgeL * 0.82f) continue;
                    if (variant == 1 && row == 2)
                    {
                        // Variant 1 deck cargo crane pedestal clearing tall 4-tier stacks
                        BoxUniform(0, deck + 1.25f, z, 0.50f, 2.50f, 0.50f, trim);
                        BoxUniform(0, deck + 2.45f, z + 0.95f, 0.24f, 0.22f, 2.30f, trim);
                        continue;
                    }
                    BoxUniform(0, deck + 0.07f, z, width * 0.85f, 0.14f, 2.38f, DeckDark);
                    AddDeckContainers(z, deck + 0.14f, width * 0.79f, cols, row, 3, 2);
                }
                strobePos = new Vector3(0f, deck + bridgeH + 1.32f, bridgeZ + bridgeL * 0.14f);
            }
            else if (kind == VesselKind.SuperContainer)
            {
                // Tall raised forecastle deck, breakwater, bow railings & anchor gear
                float forecastleZ = length * 0.395f;
                float forecastleH = 0.72f;
                Box(0, deck + forecastleH * 0.5f, forecastleZ, width * 0.70f, forecastleH, length * 0.12f, hull, DeckSteel);
                Box(0, deck + forecastleH + 0.30f, length * 0.335f, width * 0.68f, 0.60f, 0.26f, hull, MetalLight);
                BoxUniform(0, deck + forecastleH + 0.18f, forecastleZ + 0.45f, width * 0.34f, 0.34f, 0.52f, MetalDark);
                BoxUniform(0, deck + forecastleH + 0.44f, length * 0.46f, 0.14f, 0.88f, 0.14f, MetalLight);
                for (int side = -1; side <= 1; side += 2)
                {
                    BoxUniform(side * (width * 0.33f), deck + forecastleH + 0.18f, forecastleZ, 0.08f, 0.36f, length * 0.11f, BridgeWhite);
                    BoxUniform(side * (width * 0.24f), deck + forecastleH + 0.16f, forecastleZ + 0.62f, 0.16f, 0.32f, 0.16f, MetalDark);
                    BoxUniform(side * (width * 0.48f), deck + 0.18f, -length * 0.04f, 0.18f, 0.36f, length * 0.76f, hull);
                    BoxUniform(side * (width * 0.49f), deck + 0.40f, -length * 0.04f, 0.07f, 0.10f, length * 0.76f, BridgeWhite);
                }

                // Towering 6-7 deck white accommodation bridge tower
                float bridgeZ = variant == 0 ? length * 0.10f : -length * 0.34f;
                float funnelZ = variant == 0 ? -length * 0.30f : -length * 0.40f;
                float bridgeW = width * 0.84f;
                float bridgeL = length * 0.10f;
                float bridgeH = variant == 0 ? 4.15f : 3.90f;
                int deckTiers = variant == 0 ? 7 : 6;
                float lowerH = bridgeH * 0.40f;
                float upperH = bridgeH * 0.46f;

                Box(0, deck + lowerH * 0.5f, bridgeZ, bridgeW, lowerH, bridgeL, BridgeWhite, MetalLight);
                Box(0, deck + lowerH + upperH * 0.5f, bridgeZ + bridgeL * 0.03f, bridgeW * 0.90f, upperH, bridgeL * 0.84f, BridgeWhite, MetalLight);
                for (int tier = 0; tier < deckTiers - 1; tier++)
                {
                    float ty = deck + 0.38f + tier * ((bridgeH - 0.64f) / (deckTiers - 1));
                    float tw = tier < 2 ? bridgeW + 0.05f : bridgeW * 0.90f + 0.05f;
                    BoxUniform(0, ty, bridgeZ + bridgeL * 0.03f, tw, 0.15f, bridgeL * 0.74f, GlassDark);
                }
                // Wide cantilevered navigation bridge deck + panoramic wings & lifeboats
                float navY = deck + bridgeH - 0.22f;
                Box(0, navY, bridgeZ + bridgeL * 0.08f, width * 1.06f, 0.42f, bridgeL * 0.56f, BridgeWhite, hull);
                BoxUniform(0, navY + 0.04f, bridgeZ + bridgeL * 0.10f, width * 1.08f, 0.24f, bridgeL * 0.46f, GlassDark);
                for (int side = -1; side <= 1; side += 2)
                {
                    BoxUniform(side * (width * 0.48f), navY - 0.34f, bridgeZ + bridgeL * 0.08f, 0.12f, 0.32f, 0.18f, MetalLight);
                    BoxUniform(side * (bridgeW * 0.53f), deck + 1.05f, bridgeZ, 0.26f, 0.30f, 0.82f, RescueOrange);
                }
                // Tall radar mast & twin scanners
                BoxUniform(0, deck + bridgeH + 0.78f, bridgeZ, 0.14f, 1.52f, 0.14f, MetalLight);
                BoxUniform(0, deck + bridgeH + 1.14f, bridgeZ, 1.05f, 0.09f, 0.12f, MetalLight);
                BoxUniform(0, deck + bridgeH + 1.38f, bridgeZ, 0.72f, 0.10f, 0.12f, BridgeWhite);

                // Separate aft engine casing & prominent shipping-line funnel (Variant 0 twin-island) or twin funnels (Variant 1)
                Color32 funnelPaint = variant == 0 ? FunnelLineOrange : FunnelLineCrimson;
                if (variant == 0)
                {
                    Box(0, deck + 1.45f, funnelZ, width * 0.48f, 2.90f, length * 0.09f, BridgeWhite, DeckDark);
                    Box(0, deck + 3.45f, funnelZ, 1.25f, 1.30f, 1.30f, funnelPaint, MetalDark);
                    BoxUniform(0, deck + 4.14f, funnelZ, 1.08f, 0.22f, 1.14f, MetalDark);
                }
                else
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Box(side * 1.25f, deck + bridgeH + 0.62f, funnelZ, 0.84f, 1.24f, 0.96f, funnelPaint, MetalDark);
                        BoxUniform(side * 1.25f, deck + bridgeH + 1.26f, funnelZ, 0.72f, 0.20f, 0.84f, MetalDark);
                    }
                }

                int rows = 7;
                int cols = 9;
                for (int row = 0; row < rows; row++)
                {
                    float z = length * (-0.39f + 0.70f * (row + 0.5f) / rows);
                    if (Mathf.Abs(z - bridgeZ) < bridgeL * 0.95f) continue;
                    if (variant == 0 && Mathf.Abs(z - funnelZ) < length * 0.075f) continue;
                    BoxUniform(0, deck + 0.08f, z, width * 0.86f, 0.16f, 2.36f, DeckDark);
                    AddDeckContainers(z, deck + 0.16f, width * 0.80f, cols, row, 4, 2);
                }
                strobePos = new Vector3(0f, deck + bridgeH + 1.58f, bridgeZ);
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
                        var color = ShipContainerColors[(row * 3 + col + level * 2 + variant + (block > 0 ? 1 : 0)) % ShipContainerColors.Length];
                        IntermodalContainerMesh.Add(mesh, new Vector3(x, y, z + block * .46f), color, detailed: false);
                    }
                }
            }
        }

        internal static Mesh BuildLogisticsMesh(bool ferry)
        {
            var kind = ferry ? VesselKind.Ferry : VesselKind.CargoShip;
            _templates ??= new VesselTemplate[12];
            int index = (int)kind * 2;
            var model = _templates[index] ??= BuildMarineVessel(kind, 0);
            var triangles = new List<int>(model.Triangles.Length);
            for (int i = 0; i < model.Triangles.Length; i += 3)
            {
                int a = model.Triangles[i], b = model.Triangles[i + 1], c = model.Triangles[i + 2];
                if (IsAnimatedPart(model.PartIds[a]) || IsAnimatedPart(model.PartIds[b]) || IsAnimatedPart(model.PartIds[c]))
                    continue;
                triangles.Add(a);
                triangles.Add(b);
                triangles.Add(c);
            }
            var mesh = new Mesh { name = ferry ? "V2 ferry" : "V2 cargo ship" };
            mesh.vertices = model.Vertices;
            mesh.normals = model.Normals;
            mesh.colors32 = model.Colors;
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        private static bool IsAnimatedPart(byte part) =>
            part == PartCargoLift || part == PartWake || part == PartStrobe;

        private static void EnsurePreviewTemplates()
        {
            _templates ??= new VesselTemplate[12];
            for (int i = 0; i < _templates.Length; i++)
                _templates[i] ??= BuildMarineVessel((VesselKind)(i / 2), i & 1);
        }

        internal static Mesh BuildCargoShipMesh(int deckContainers)
        {
            const float length = 20f;
            const float width = 6f;
            const float deck = 1.65f;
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

            // Raised forecastle deck, breakwater wall, bow railings & anchor posts (matching CargoShip 1:1 silhouette)
            float forecastleZ = length * 0.37f;
            const float forecastleH = 0.56f;
            Box(0, deck + forecastleH * 0.5f, forecastleZ, width * 0.66f, forecastleH, length * 0.14f, hull, DeckSteel);
            Box(0, deck + forecastleH + 0.24f, length * 0.31f, width * 0.64f, 0.48f, 0.22f, hull, MetalLight);
            BoxUniform(0, deck + forecastleH + 0.14f, forecastleZ + 0.38f, width * 0.30f, 0.28f, 0.42f, MetalDark);
            BoxUniform(0, deck + forecastleH + 0.36f, length * 0.44f, 0.12f, 0.72f, 0.12f, MetalLight);
            for (int side = -1; side <= 1; side += 2)
            {
                BoxUniform(side * (width * 0.31f), deck + forecastleH + 0.15f, forecastleZ, 0.07f, 0.30f, length * 0.13f, BridgeWhite);
                BoxUniform(side * (width * 0.22f), deck + forecastleH + 0.14f, forecastleZ + 0.52f, 0.14f, 0.28f, 0.14f, MetalDark);
                BoxUniform(side * (width * 0.47f), deck + 0.15f, -length * 0.05f, 0.14f, 0.30f, length * 0.72f, hull);
                BoxUniform(side * (width * 0.48f), deck + 0.33f, -length * 0.05f, 0.06f, 0.08f, length * 0.72f, BridgeWhite);
            }

            // 6-deck tall white accommodation bridge tower rising well above 4 container tiers
            float bridgeZ = -length * 0.35f;
            float bridgeW = width * 0.78f;
            float bridgeL = length * 0.13f;
            const float bridgeH = 3.30f;
            const int deckTiers = 6;
            const float lowerH = bridgeH * 0.42f;
            const float upperH = bridgeH * 0.44f;

            Box(0, deck + lowerH * 0.5f, bridgeZ, bridgeW, lowerH, bridgeL, BridgeWhite, MetalLight);
            Box(0, deck + lowerH + upperH * 0.5f, bridgeZ + bridgeL * 0.04f, bridgeW * 0.90f, upperH, bridgeL * 0.84f, BridgeWhite, MetalLight);
            for (int tier = 0; tier < deckTiers - 1; tier++)
            {
                float ty = deck + 0.34f + tier * ((bridgeH - 0.58f) / (deckTiers - 1));
                float tw = tier < 2 ? bridgeW + 0.04f : bridgeW * 0.90f + 0.04f;
                BoxUniform(0, ty, bridgeZ + bridgeL * 0.04f, tw, 0.13f, bridgeL * 0.74f, GlassDark);
            }
            // Cantilevered navigation bridge deck + panoramic bridge wings & under-wing struts
            float navY = deck + bridgeH - 0.18f;
            Box(0, navY, bridgeZ + bridgeL * 0.10f, width * 1.04f, 0.36f, bridgeL * 0.52f, BridgeWhite, hull);
            BoxUniform(0, navY + 0.03f, bridgeZ + bridgeL * 0.12f, width * 1.06f, 0.20f, bridgeL * 0.44f, GlassDark);
            for (int side = -1; side <= 1; side += 2)
            {
                BoxUniform(side * (width * 0.46f), navY - 0.28f, bridgeZ + bridgeL * 0.10f, 0.10f, 0.26f, 0.16f, MetalLight);
                BoxUniform(side * (bridgeW * 0.53f), deck + 0.82f, bridgeZ, 0.22f, 0.26f, 0.68f, RescueOrange);
            }

            // Prominent shipping-line funnel with dark exhaust cap & tall radar mast
            Box(0f, deck + bridgeH + 0.52f, bridgeZ - bridgeL * 0.30f, 0.78f, 1.08f, 0.86f, FunnelLineOrange, MetalDark);
            BoxUniform(0f, deck + bridgeH + 1.08f, bridgeZ - bridgeL * 0.30f, 0.68f, 0.18f, 0.74f, MetalDark);
            BoxUniform(0, deck + bridgeH + 0.64f, bridgeZ + bridgeL * 0.14f, 0.11f, 1.24f, 0.11f, MetalLight);
            BoxUniform(0, deck + bridgeH + 0.94f, bridgeZ + bridgeL * 0.14f, 0.78f, 0.07f, 0.09f, MetalLight);
            BoxUniform(0, deck + bridgeH + 1.14f, bridgeZ + bridgeL * 0.14f, 0.56f, 0.08f, 0.10f, BridgeWhite);

            // 4 cargo bay hatch coamings + exact count of loaded deck containers
            float[] bayZ = { -3.64f, -1.00f, 1.64f, 4.28f };
            for (int b = 0; b < bayZ.Length; b++)
                BoxUniform(0, deck + 0.07f, bayZ[b], width * 0.85f, 0.14f, 2.38f, DeckDark);

            int count = Mathf.Clamp(deckContainers, 0, 64);
            const int cols = 4;
            float bayWidth = width * 0.78f;
            float colStep = bayWidth / cols;
            for (int i = 0; i < count; i++)
            {
                int tier = i / (bayZ.Length * cols);
                int rem = i % (bayZ.Length * cols);
                int bay = rem % bayZ.Length;
                int col = rem / bayZ.Length;
                float x = (col - (cols - 1) * 0.5f) * colStep;
                float y = deck + 0.14f + 0.32f + tier * 0.66f;
                var paint = ShipContainerColors[(i * 3 + bay + tier) % ShipContainerColors.Length];
                BoxUniform(x, y, bayZ[bay], colStep * 0.86f, 0.62f, 2.26f, paint);
            }

            var result = new Mesh { name = "V2 cargo ship (" + count + ")" };
            mesh.ApplyTo(result);
            return result;
        }

#if XCITY_CAPTURE_PREVIEW
        internal static void VerifyCargoLiftSizes()
        {
            EnsurePreviewTemplates();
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
