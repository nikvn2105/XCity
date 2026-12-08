using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 ShelterPad = new Color32(142, 146, 150, 255);
        private static readonly Color32 ShelterConcrete = new Color32(182, 186, 190, 255);
        private static readonly Color32 ShelterConcreteDark = new Color32(118, 124, 130, 255);
        private static readonly Color32 ShelterRoof = new Color32(138, 144, 152, 255);
        private static readonly Color32 ShelterRib = new Color32(96, 102, 110, 255);
        private static readonly Color32 ShelterSteel = new Color32(64, 72, 82, 255);
        private static readonly Color32 ShelterSteelDark = new Color32(42, 48, 56, 255);
        private static readonly Color32 ShelterHazardYellow = new Color32(228, 178, 42, 255);
        private static readonly Color32 ShelterSafetyGreen = new Color32(44, 162, 102, 255);
        private static readonly Color32 ShelterSafetyWhite = new Color32(242, 246, 248, 255);
        private static readonly Color32 ShelterBeaconAmber = new Color32(248, 172, 46, 0);

        /// <summary>
        /// Reinforced concrete emergency shelter with ribbed blast roof, heavy steel vault doors,
        /// hazard framing, and high-visibility safety cross emblem readable on mobile.
        /// </summary>
        internal static void BuildEmergencyShelter(MeshBuilder b, float width, float depth, float height, bool full)
        {
            const float grade = 0.08f;
            float hx = width * 0.5f;
            float hz = depth * 0.5f;

            // Concrete staging pad & perimeter flood curb
            b.AddFlatQuad(-hx, -hz, hx, hz, grade, ShelterPad);
            b.AddBox(new Vector3(0f, 0.24f, 0f), new Vector3(width - 0.6f, 0.36f, depth - 0.6f),
                ShelterConcreteDark, ShelterPad);

            // Main reinforced bunker core (sits slightly back so +Z has an evacuation apron)
            float coreW = width * 0.78f;
            float coreD = depth * 0.64f;
            float coreZ = -depth * 0.08f;
            float coreH = Mathf.Clamp(height * 0.62f, 3.2f, 4.6f);
            float baseY = 0.42f;

            // Lower battered concrete plinth
            b.AddBox(new Vector3(0f, baseY + 0.55f, coreZ),
                new Vector3(coreW + 1.1f, 1.1f, coreD + 1.0f), ShelterConcreteDark, ShelterConcrete);

            // Upper monolithic reinforced concrete bunker walls
            b.AddBox(new Vector3(0f, baseY + coreH * 0.5f, coreZ),
                new Vector3(coreW, coreH, coreD), ShelterConcrete, ShelterRoof);

            // Stepped reinforced concrete roof deck
            float roofY = baseY + coreH;
            b.AddBox(new Vector3(0f, roofY + 0.38f, coreZ),
                new Vector3(coreW + 0.5f, 0.76f, coreD + 0.5f), ShelterRoof, ShelterConcreteDark);
            b.AddBox(new Vector3(0f, roofY + 0.92f, coreZ),
                new Vector3(coreW * 0.84f, 0.48f, coreD * 0.82f), ShelterConcrete, ShelterRoof);

            // Structural concrete reinforcement ribs spanning the roof
            int ribCount = full ? 5 : 3;
            for (int i = 0; i < ribCount; i++)
            {
                float t = ribCount == 1 ? 0.5f : (float)i / (ribCount - 1);
                float rx = Mathf.Lerp(-coreW * 0.38f, coreW * 0.38f, t);
                b.AddBox(new Vector3(rx, roofY + 1.24f, coreZ),
                    new Vector3(0.58f, 0.32f, coreD * 0.86f), ShelterRib, ShelterConcreteDark);
            }

            // High-visibility safety emblem pad + safety cross on the roof
            float emblemY = roofY + 1.44f;
            float padSize = Mathf.Min(coreW, coreD) * 0.44f;
            b.AddBox(new Vector3(0f, emblemY, coreZ),
                new Vector3(padSize, 0.10f, padSize), ShelterSafetyGreen, ShelterSafetyGreen);
            float crossLen = padSize * 0.72f;
            float crossThick = padSize * 0.24f;
            b.AddBox(new Vector3(0f, emblemY + 0.08f, coreZ),
                new Vector3(crossLen, 0.08f, crossThick), ShelterSafetyWhite, ShelterSafetyWhite);
            b.AddBox(new Vector3(0f, emblemY + 0.08f, coreZ),
                new Vector3(crossThick, 0.08f, crossLen), ShelterSafetyWhite, ShelterSafetyWhite);

            // Heavy steel blast-door entrance portal on +Z facade
            float frontZ = coreZ + coreD * 0.5f;
            float portalW = Mathf.Min(coreW * 0.44f, 7.2f);
            float portalH = Mathf.Min(coreH * 0.82f, 3.2f);

            // Protective concrete portal hood / canopy
            b.AddBox(new Vector3(0f, baseY + portalH + 0.38f, frontZ + 0.95f),
                new Vector3(portalW + 1.6f, 0.62f, 2.1f), ShelterConcreteDark, ShelterRoof);
            for (int side = -1; side <= 1; side += 2)
            {
                b.AddBox(new Vector3(side * (portalW * 0.5f + 0.55f), baseY + portalH * 0.5f, frontZ + 0.85f),
                    new Vector3(0.72f, portalH, 1.85f), ShelterConcreteDark, ShelterConcrete);
            }

            // Recessed double steel blast doors
            float doorW = portalW * 0.46f;
            b.AddBox(new Vector3(-doorW * 0.52f, baseY + portalH * 0.48f, frontZ + 0.14f),
                new Vector3(doorW, portalH * 0.92f, 0.28f), ShelterSteel, ShelterSteelDark);
            b.AddBox(new Vector3(doorW * 0.52f, baseY + portalH * 0.48f, frontZ + 0.14f),
                new Vector3(doorW, portalH * 0.92f, 0.28f), ShelterSteel, ShelterSteelDark);
            // Center locking bar
            b.AddBox(new Vector3(0f, baseY + portalH * 0.48f, frontZ + 0.30f),
                new Vector3(0.26f, portalH * 0.86f, 0.14f), ShelterSteelDark, ShelterRib);

            // Hazard yellow lintel & front safety emblem above the portal
            b.AddBox(new Vector3(0f, baseY + portalH + 0.04f, frontZ + 1.98f),
                new Vector3(portalW + 1.2f, 0.22f, 0.12f), ShelterHazardYellow, ShelterHazardYellow);
            b.AddBox(new Vector3(0f, baseY + portalH + 0.52f, frontZ + 2.02f),
                new Vector3(1.18f, 1.18f, 0.10f), ShelterSafetyGreen, ShelterSafetyGreen);
            b.AddBox(new Vector3(0f, baseY + portalH + 0.52f, frontZ + 2.08f),
                new Vector3(0.82f, 0.26f, 0.08f), ShelterSafetyWhite, ShelterSafetyWhite);
            b.AddBox(new Vector3(0f, baseY + portalH + 0.52f, frontZ + 2.08f),
                new Vector3(0.26f, 0.82f, 0.08f), ShelterSafetyWhite, ShelterSafetyWhite);

            if (!full) return;

            // Entrance emergency amber beacons
            for (int side = -1; side <= 1; side += 2)
            {
                b.AddBox(new Vector3(side * (portalW * 0.5f + 0.55f), baseY + portalH + 0.36f, frontZ + 1.96f),
                    new Vector3(0.28f, 0.28f, 0.18f), ShelterBeaconAmber, ShelterBeaconAmber);
            }

            // Front evacuation bollard posts along the apron
            float apronZ = hz - 1.35f;
            for (int i = -2; i <= 2; i++)
            {
                if (i == 0) continue;
                float bx = i * (portalW * 0.28f + 0.55f);
                b.AddCylinder(new Vector3(bx, grade, apronZ), 0.16f, 0.14f, 0.95f, 6,
                    ShelterHazardYellow, ShelterSteelDark, true, ShelterHazardYellow);
            }

            // Side air-filtration / ventilation hoods
            for (int i = -1; i <= 1; i += 2)
            {
                float vz = coreZ + i * (coreD * 0.24f);
                b.AddBox(new Vector3(-coreW * 0.5f - 0.45f, baseY + coreH * 0.52f, vz),
                    new Vector3(0.85f, 1.15f, 1.35f), ShelterSteel, ShelterSteelDark);
            }

            // Backup generator housing & emergency radio mast on rear-right corner
            float genX = coreW * 0.5f + 1.05f;
            float genZ = coreZ - coreD * 0.22f;
            b.AddBox(new Vector3(genX, baseY + 0.85f, genZ),
                new Vector3(1.65f, 1.70f, 2.85f), ShelterSteel, ShelterSteelDark);
            b.AddCylinder(new Vector3(genX, baseY + 1.70f, genZ - 0.85f), 0.14f, 0.12f, 1.45f, 6,
                ShelterSteelDark, ShelterRib, true, ShelterRib);

            float mastX = coreW * 0.36f;
            float mastZ = coreZ - coreD * 0.30f;
            b.AddCylinder(new Vector3(mastX, roofY + 1.15f, mastZ), 0.12f, 0.06f, 3.4f, 6,
                ShelterSteel, ShelterRib, true, ShelterBeaconAmber);
            b.AddBox(new Vector3(mastX, roofY + 4.45f, mastZ),
                new Vector3(0.24f, 0.24f, 0.24f), ShelterBeaconAmber, ShelterBeaconAmber);
        }
    }
}
