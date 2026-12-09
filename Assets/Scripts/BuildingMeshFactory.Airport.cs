using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 AirportGrass = new Color32(92, 128, 78, 255);
        private static readonly Color32 AirportRunwayAsphalt = new Color32(52, 56, 64, 255);
        private static readonly Color32 AirportTaxiwayAsphalt = new Color32(66, 70, 78, 255);
        private static readonly Color32 AirportApronConcrete = new Color32(168, 172, 178, 255);
        private static readonly Color32 AirportRoadway = new Color32(98, 102, 110, 255);
        private static readonly Color32 AirportMarkWhite = new Color32(236, 238, 242, 255);
        private static readonly Color32 AirportMarkYellow = new Color32(236, 194, 54, 255);
        private static readonly Color32 AirportTerminalWall = new Color32(224, 228, 234, 255);
        private static readonly Color32 AirportTerminalTrim = new Color32(142, 152, 166, 255);
        private static readonly Color32 AirportVaultRoof = new Color32(198, 208, 220, 255);
        private static readonly Color32 AirportVaultRib = new Color32(104, 118, 136, 255);
        private static readonly Color32 AirportGlass = new Color32(48, 86, 118, 255);
        private static readonly Color32 AirportAtcConcrete = new Color32(204, 206, 210, 255);
        private static readonly Color32 AirportAtcDark = new Color32(78, 84, 94, 255);
        private static readonly Color32 AirportHangarRoof = new Color32(82, 108, 136, 255);
        private static readonly Color32 AirportHangarWall = new Color32(188, 194, 202, 255);
        private static readonly Color32 AirportEdgeLightWhite = new Color32(252, 246, 214, 0);
        private static readonly Color32 AirportThresholdGreen = new Color32(64, 236, 116, 0);
        private static readonly Color32 AirportBeaconRed = new Color32(255, 58, 52, 0);
        private static readonly Color32 AirportTerminalGlow = new Color32(250, 218, 148, 0);

        internal static readonly Vector3 AirportAtcBeaconLocal = new Vector3(-48f, 26.6f, 21f);

        internal static void BuildRegionalAirport(MeshBuilder b, float width, float depth, bool full)
        {
            float hx = width * 0.5f;
            float hz = depth * 0.5f;
            const float padY = 0.06f;

            // 1. Airfield turf base & landside drop-off forecourt (+Z frontage)
            b.AddFlatQuad(-hx, -hz, hx, hz, padY, AirportGrass);
            b.AddFlatQuad(-hx + 2f, 26f, hx - 2f, hz, padY + 0.02f, AirportRoadway);

            // 2. Concrete passenger & cargo apron
            b.AddFlatQuad(-58f, 0.5f, 58f, 22f, padY + 0.03f, AirportApronConcrete);

            // 3. Asphalt parallel taxiway & runway connectors
            float taxiZ = AircraftSimulationV2.TaxiwayZ;
            float rwyZ = AircraftSimulationV2.RunwayCenterZ;
            b.AddFlatQuad(-60f, taxiZ - 3.2f, 58f, taxiZ + 3.2f, padY + 0.035f, AirportTaxiwayAsphalt);
            // West & east runway-to-taxiway connectors
            b.AddFlatQuad(AircraftSimulationV2.RunwayWestX - 4f, rwyZ + 6f, AircraftSimulationV2.RunwayWestX + 4f, taxiZ + 3.2f,
                padY + 0.036f, AirportTaxiwayAsphalt);
            b.AddFlatQuad(AircraftSimulationV2.RunwayEastX - 4f, rwyZ + 6f, AircraftSimulationV2.RunwayEastX + 4f, taxiZ + 3.2f,
                padY + 0.036f, AirportTaxiwayAsphalt);
            // Apron connectors
            b.AddFlatQuad(AircraftSimulationV2.GateLeftX - 4f, taxiZ + 2f, AircraftSimulationV2.GateLeftX + 4f, 1.5f,
                padY + 0.036f, AirportTaxiwayAsphalt);
            b.AddFlatQuad(AircraftSimulationV2.GateRightX - 4f, taxiZ + 2f, AircraftSimulationV2.GateRightX + 4f, 1.5f,
                padY + 0.036f, AirportTaxiwayAsphalt);

            // 4. Main runway (132m x 18m along X axis at z = -18m)
            float rwyHalfLen = Mathf.Min(66f, hx - 4f);
            const float rwyHalfW = 9f;
            b.AddFlatQuad(-rwyHalfLen, rwyZ - rwyHalfW, rwyHalfLen, rwyZ + rwyHalfW, padY + 0.042f, AirportRunwayAsphalt);

            // White runway side edges & threshold piano keys
            float markY = padY + 0.056f;
            b.AddFlatQuad(-rwyHalfLen + 0.8f, rwyZ - rwyHalfW + 0.45f, rwyHalfLen - 0.8f, rwyZ - rwyHalfW + 0.95f, markY, AirportMarkWhite);
            b.AddFlatQuad(-rwyHalfLen + 0.8f, rwyZ + rwyHalfW - 0.95f, rwyHalfLen - 0.8f, rwyZ + rwyHalfW - 0.45f, markY, AirportMarkWhite);
            for (int end = -1; end <= 1; end += 2)
            {
                float x0 = end < 0 ? -rwyHalfLen + 1.5f : rwyHalfLen - 6.5f;
                float x1 = x0 + 5.0f;
                for (int k = -3; k <= 3; k++)
                {
                    if (k == 0) continue;
                    float zc = rwyZ + k * 2.15f;
                    b.AddFlatQuad(x0, zc - 0.55f, x1, zc + 0.55f, markY, AirportMarkWhite);
                }
            }

            // 5. Vaulted passenger terminal (+Z side, centered at x = 0, z = 22.5m)
            BuildVaultedTerminal(b, full);

            // 6. Air Traffic Control (ATC) Tower at (-48, 0, +21)
            BuildAtcTower(b, full);

            // 7. Air-cargo logistics hangar on east flank (+46..+64, z = 14..26)
            BuildCargoHangar(b, full);

            if (!full) return;

            // Detailed airfield markings: dashed centerline, runway numbers 09 / 27, yellow taxiway lines, edge lights
            for (float x = -rwyHalfLen + 17f; x <= rwyHalfLen - 20f; x += 9.5f)
                b.AddFlatQuad(x, rwyZ - 0.35f, x + 5.0f, rwyZ + 0.35f, markY, AirportMarkWhite);

            // Runway numbers: "09" at west threshold, "27" at east threshold
            DrawRunwayDigit(b, 0, -rwyHalfLen + 11.2f, rwyZ - 2.1f, markY + 0.004f, false);
            DrawRunwayDigit(b, 9, -rwyHalfLen + 11.2f, rwyZ + 2.1f, markY + 0.004f, false);
            DrawRunwayDigit(b, 2, rwyHalfLen - 11.2f, rwyZ + 2.1f, markY + 0.004f, true);
            DrawRunwayDigit(b, 7, rwyHalfLen - 11.2f, rwyZ - 2.1f, markY + 0.004f, true);

            // Yellow taxiway centerline & gate lead-in lines
            b.AddFlatQuad(-56f, taxiZ - 0.22f, 52f, taxiZ + 0.22f, markY, AirportMarkYellow);
            b.AddFlatQuad(AircraftSimulationV2.RunwayWestX - 0.22f, rwyZ + 6.5f, AircraftSimulationV2.RunwayWestX + 0.22f, taxiZ, markY, AirportMarkYellow);
            b.AddFlatQuad(AircraftSimulationV2.RunwayEastX - 0.22f, rwyZ + 6.5f, AircraftSimulationV2.RunwayEastX + 0.22f, taxiZ, markY, AirportMarkYellow);
            b.AddFlatQuad(AircraftSimulationV2.GateLeftX - 0.22f, taxiZ, AircraftSimulationV2.GateLeftX + 0.22f, 11.5f, markY, AirportMarkYellow);
            b.AddFlatQuad(AircraftSimulationV2.GateRightX - 0.22f, taxiZ, AircraftSimulationV2.GateRightX + 0.22f, 11.5f, markY, AirportMarkYellow);

            // Runway edge lights along both sides + green threshold lights
            for (float x = -rwyHalfLen + 2f; x <= rwyHalfLen - 2f; x += 11f)
            {
                b.AddBox(new Vector3(x, padY + 0.26f, rwyZ - rwyHalfW - 0.65f), new Vector3(0.32f, 0.36f, 0.32f),
                    AirportAtcDark, AirportEdgeLightWhite);
                b.AddBox(new Vector3(x, padY + 0.26f, rwyZ + rwyHalfW + 0.65f), new Vector3(0.32f, 0.36f, 0.32f),
                    AirportAtcDark, AirportEdgeLightWhite);
            }
            for (int k = -2; k <= 2; k++)
            {
                float lz = rwyZ + k * 3.5f;
                b.AddBox(new Vector3(-rwyHalfLen - 0.5f, padY + 0.24f, lz), new Vector3(0.35f, 0.32f, 0.35f),
                    AirportThresholdGreen, AirportThresholdGreen);
                b.AddBox(new Vector3(rwyHalfLen + 0.5f, padY + 0.24f, lz), new Vector3(0.35f, 0.32f, 0.35f),
                    AirportBeaconRed, AirportBeaconRed);
            }
        }

        private static void BuildVaultedTerminal(MeshBuilder b, bool full)
        {
            const float termW = 64f;
            const float termD = 14f;
            const float termZ = 22.5f;
            const float wallH = 6.8f;

            // Main concourse base & interior floor plinth
            b.AddBox(new Vector3(0f, 0.28f, termZ), new Vector3(termW + 2.4f, 0.44f, termD + 2.4f),
                AirportTerminalTrim, AirportApronConcrete);

            // Main terminal body
            b.AddBox(new Vector3(0f, 0.5f + wallH * 0.5f, termZ), new Vector3(termW, wallH, termD),
                AirportTerminalWall, AirportTerminalTrim);

            // Panoramic curtain-wall glass on airside (-Z) and landside (+Z)
            b.AddFacadeRect(new Vector3(0f, 0.5f + wallH * 0.5f, termZ), new Vector3(termW, wallH, termD),
                0, -termW * 0.46f, termW * 0.46f, 0.9f, wallH - 0.6f, AirportGlass, BuildingSurface.Glazing);
            b.AddFacadeRect(new Vector3(0f, 0.5f + wallH * 0.5f, termZ), new Vector3(termW, wallH, termD),
                1, -termW * 0.46f, termW * 0.46f, 0.9f, wallH - 0.6f, AirportGlass, BuildingSurface.Glazing);

            // Curved barrel-vault roof across the terminal (7 smooth segments along Z)
            const int archSegs = 6;
            const float archBaseY = 0.5f + wallH;
            const float archRise = 4.4f;
            float roofHalfW = termW * 0.5f + 1.4f;
            float roofHalfD = termD * 0.5f + 2.0f;

            for (int s = 0; s < archSegs; s++)
            {
                float a0 = Mathf.PI * s / archSegs;
                float a1 = Mathf.PI * (s + 1) / archSegs;
                float z0 = termZ - Mathf.Cos(a0) * roofHalfD;
                float y0 = archBaseY + Mathf.Sin(a0) * archRise;
                float z1 = termZ - Mathf.Cos(a1) * roofHalfD;
                float y1 = archBaseY + Mathf.Sin(a1) * archRise;

                Vector3 p0 = new Vector3(-roofHalfW, y0, z0);
                Vector3 p1 = new Vector3(roofHalfW, y0, z0);
                Vector3 p2 = new Vector3(roofHalfW, y1, z1);
                Vector3 p3 = new Vector3(-roofHalfW, y1, z1);
                Vector3 n = Vector3.Cross(p1 - p0, p3 - p0).normalized;
                if (n.y < 0f) n = -n;
                b.AddQuad(p0, p1, p2, p3, n, AirportVaultRoof);
            }

            // End gable fills for the vaulted roof
            for (int side = -1; side <= 1; side += 2)
            {
                float gx = side * (termW * 0.5f);
                Vector3 outward = side > 0 ? Vector3.right : Vector3.left;
                Vector3 apexBase = new Vector3(gx, archBaseY, termZ);
                for (int s = 0; s < archSegs; s++)
                {
                    float a0 = Mathf.PI * s / archSegs;
                    float a1 = Mathf.PI * (s + 1) / archSegs;
                    Vector3 v0 = new Vector3(gx, archBaseY + Mathf.Sin(a0) * archRise, termZ - Mathf.Cos(a0) * roofHalfD);
                    Vector3 v1 = new Vector3(gx, archBaseY + Mathf.Sin(a1) * archRise, termZ - Mathf.Cos(a1) * roofHalfD);
                    b.AddTriangle(apexBase, v0, v1, outward, AirportGlass);
                }
            }

            // Landside passenger drop-off canopy (+Z)
            b.AddBox(new Vector3(0f, 4.3f, termZ + termD * 0.5f + 2.4f), new Vector3(36f, 0.38f, 4.4f),
                AirportVaultRib, AirportVaultRoof);

            // Two enclosed passenger jetbridges reaching toward Gate 0 (-22) and Gate 1 (+22)
            for (int g = 0; g < 2; g++)
            {
                float gx = g == 0 ? AircraftSimulationV2.GateLeftX : AircraftSimulationV2.GateRightX;
                b.AddBox(new Vector3(gx, 3.6f, 13.4f), new Vector3(2.8f, 2.2f, 5.2f),
                    AirportTerminalWall, AirportVaultRoof);
                b.AddBox(new Vector3(gx, 1.3f, 11.4f), new Vector3(0.65f, 2.4f, 0.65f),
                    AirportAtcDark, AirportAtcDark);
            }

            if (!full) return;

            // Structural steel arch ribs over the vaulted roof
            for (int r = -3; r <= 3; r++)
            {
                float rx = r * 10f;
                b.AddBox(new Vector3(rx, archBaseY + archRise * 0.88f, termZ), new Vector3(0.65f, 0.55f, roofHalfD * 1.45f),
                    AirportVaultRib, AirportVaultRib);
            }

            // Warm interior terminal welcome strip & drop-off canopy columns
            b.AddBox(new Vector3(0f, 3.85f, termZ + termD * 0.5f + 0.15f), new Vector3(32f, 0.25f, 0.2f),
                AirportTerminalGlow, AirportTerminalGlow);
            for (int c = -2; c <= 2; c++)
                b.AddBox(new Vector3(c * 8f, 2.15f, termZ + termD * 0.5f + 4.1f), new Vector3(0.45f, 4.1f, 0.45f),
                    AirportVaultRib, AirportVaultRib);
        }

        private static void BuildAtcTower(MeshBuilder b, bool full)
        {
            float tx = AirportAtcBeaconLocal.x;
            float tz = AirportAtcBeaconLocal.z;

            // Reinforced octagonal base & tapered shaft
            b.AddBox(new Vector3(tx, 1.4f, tz), new Vector3(8.5f, 2.8f, 8.5f), AirportAtcConcrete, AirportTerminalTrim);
            b.AddCylinder(new Vector3(tx, 2.8f, tz), 2.7f, 2.0f, 15.2f, 8, AirportAtcConcrete, true, AirportTerminalTrim);

            // Observation gallery & flared panoramic control cab
            b.AddCylinder(new Vector3(tx, 17.8f, tz), 2.1f, 4.1f, 1.4f, 8, AirportAtcDark, true, AirportAtcDark);
            b.AddCylinder(new Vector3(tx, 19.2f, tz), 3.6f, 4.35f, 3.1f, 8, AirportGlass, false, AirportGlass);

            // Overhanging roof disc, radome & antenna mast with red beacon cap
            b.AddCylinder(new Vector3(tx, 22.3f, tz), 4.7f, 4.2f, 0.85f, 8, AirportVaultRoof, true, AirportVaultRoof);
            b.AddCylinder(new Vector3(tx, 23.15f, tz), 1.45f, 1.1f, 1.4f, 8, AirportTerminalWall, true, AirportTerminalWall);
            b.AddCylinder(new Vector3(tx, 24.55f, tz), 0.18f, 0.10f, 1.9f, 6, AirportAtcDark, true, AirportAtcDark);
            b.AddBox(new Vector3(tx, 26.55f, tz), new Vector3(0.45f, 0.45f, 0.45f), AirportBeaconRed, AirportBeaconRed);

            if (!full) return;

            // Structural mullions around the control cab
            for (int m = 0; m < 8; m++)
            {
                float ang = m * Mathf.PI * 0.25f;
                float mx = tx + Mathf.Cos(ang) * 3.95f;
                float mz = tz + Mathf.Sin(ang) * 3.95f;
                b.AddBox(new Vector3(mx, 20.75f, mz), new Vector3(0.22f, 3.1f, 0.22f), AirportAtcDark, AirportAtcDark);
            }
        }

        private static void BuildCargoHangar(MeshBuilder b, bool full)
        {
            const float hx = 52f;
            const float hz = 18.5f;
            const float w = 18f;
            const float d = 11f;
            const float h = 6.2f;

            b.AddBox(new Vector3(hx, h * 0.5f, hz), new Vector3(w, h, d), AirportHangarWall, AirportHangarRoof);
            b.AddGableRoof(new Vector3(hx, h, hz), w, d, 2.2f, 0.45f, AirportHangarRoof, AirportHangarWall);
            if (!full) return;

            // Air-cargo roller doors facing the apron (-Z)
            b.AddFacadeRect(new Vector3(hx, h * 0.5f, hz), new Vector3(w, h, d),
                1, -6.5f, -1.0f, 0.2f, 4.2f, AirportAtcDark, BuildingSurface.Panel);
            b.AddFacadeRect(new Vector3(hx, h * 0.5f, hz), new Vector3(w, h, d),
                1, 1.0f, 6.5f, 0.2f, 4.2f, AirportAtcDark, BuildingSurface.Panel);
        }

        private static void DrawRunwayDigit(MeshBuilder b, int digit, float cx, float cz, float y, bool flipX)
        {
            // 7-segment runway numbers aligned along X (readable from approach).
            // Local coordinates: u along length (X), v across width (Z).
            const float hu = 2.0f;
            const float hv = 1.05f;
            const float t = 0.42f;
            float s = flipX ? -1f : 1f;

            void Seg(float u0, float v0, float u1, float v1)
            {
                float x0 = cx + u0 * s;
                float x1 = cx + u1 * s;
                float z0 = cz + v0 * s;
                float z1 = cz + v1 * s;
                b.AddFlatQuad(Mathf.Min(x0, x1), Mathf.Min(z0, z1), Mathf.Max(x0, x1), Mathf.Max(z0, z1), y, AirportMarkWhite);
            }

            // Segments: top (+u), bottom (-u), mid (u=0), left (-v), right (+v)
            int mask = digit switch
            {
                0 => 0b1111110,
                2 => 0b1101101,
                7 => 0b1110000,
                9 => 0b1111011,
                _ => 0
            };
            if ((mask & 0b1000000) != 0) Seg(hu - t, -hv, hu, hv);           // top
            if ((mask & 0b0100000) != 0) Seg(0f, hv - t, hu, hv);            // upper-right
            if ((mask & 0b0010000) != 0) Seg(-hu, hv - t, 0f, hv);           // lower-right
            if ((mask & 0b0001000) != 0) Seg(-hu, -hv, -hu + t, hv);         // bottom
            if ((mask & 0b0000100) != 0) Seg(-hu, -hv, 0f, -hv + t);         // lower-left
            if ((mask & 0b0000010) != 0) Seg(0f, -hv, hu, -hv + t);          // upper-left
            if ((mask & 0b0000001) != 0) Seg(-t * 0.5f, -hv, t * 0.5f, hv);  // middle
        }
    }
}
