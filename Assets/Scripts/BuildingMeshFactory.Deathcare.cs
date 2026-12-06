using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 DeathcareLawn = new Color32(78, 114, 72, 255);
        private static readonly Color32 DeathcareStone = new Color32(188, 186, 178, 255);
        private static readonly Color32 DeathcareStoneDark = new Color32(118, 120, 124, 255);
        private static readonly Color32 DeathcarePath = new Color32(158, 155, 146, 255);
        private static readonly Color32 DeathcareRoof = new Color32(58, 64, 72, 255);
        private static readonly Color32 DeathcareWall = new Color32(216, 212, 202, 255);
        private static readonly Color32 DeathcareGlass = new Color32(46, 58, 74, 255);
        private static readonly Color32 DeathcareCypress = new Color32(44, 76, 48, 255);
        private static readonly Color32 DeathcareTrim = new Color32(198, 172, 112, 255);

        /// <summary>
        /// 1:1 metric placeholder mesh for Memorial Cemetery (48m x 36m, height ~6.5m).
        /// Exact art hook for Part 2 detail replacement.
        /// </summary>
        internal static void BuildCemetery(MeshBuilder b, float width, float depth, bool full)
        {
            const float grade = 0.08f;
            float hx = width * 0.5f;
            float hz = depth * 0.5f;

            // Memorial park lawn ground pad
            b.AddFlatQuad(-hx, -hz, hx, hz, grade, DeathcareLawn);

            // Central axial stone promenade & cross walkway
            float pathW = Mathf.Min(4.2f, width * 0.12f);
            b.AddFlatQuad(-pathW * 0.5f, -hz + 1.5f, pathW * 0.5f, hz, grade + 0.02f, DeathcarePath);
            b.AddFlatQuad(-hx + 2.0f, -1.6f, hx - 2.0f, 1.6f, grade + 0.02f, DeathcarePath);

            // Perimeter stone walls with ceremonial front gate opening (+Z frontage)
            const float wallH = 1.6f;
            const float wallT = 0.45f;
            float gateHalf = Mathf.Min(3.6f, width * 0.10f);
            float frontSeg = Mathf.Max(1f, hx - gateHalf);
            b.AddBox(new Vector3(-(gateHalf + frontSeg * 0.5f), wallH * 0.5f, hz - wallT * 0.5f),
                new Vector3(frontSeg, wallH, wallT), DeathcareStone, DeathcareStoneDark);
            b.AddBox(new Vector3(gateHalf + frontSeg * 0.5f, wallH * 0.5f, hz - wallT * 0.5f),
                new Vector3(frontSeg, wallH, wallT), DeathcareStone, DeathcareStoneDark);
            b.AddBox(new Vector3(0f, wallH * 0.5f, -hz + wallT * 0.5f),
                new Vector3(width, wallH, wallT), DeathcareStone, DeathcareStoneDark);
            b.AddBox(new Vector3(-hx + wallT * 0.5f, wallH * 0.5f, 0f),
                new Vector3(wallT, wallH, depth), DeathcareStone, DeathcareStoneDark);
            b.AddBox(new Vector3(hx - wallT * 0.5f, wallH * 0.5f, 0f),
                new Vector3(wallT, wallH, depth), DeathcareStone, DeathcareStoneDark);

            // Ceremonial entrance gate pillars (+Z)
            for (int side = -1; side <= 1; side += 2)
            {
                float px = side * (gateHalf + 0.45f);
                b.AddBox(new Vector3(px, 1.75f, hz - 0.55f), new Vector3(0.95f, 3.5f, 0.95f), DeathcareStone, DeathcareStoneDark);
                b.AddBox(new Vector3(px, 3.65f, hz - 0.55f), new Vector3(1.15f, 0.3f, 1.15f), DeathcareRoof, DeathcareRoof);
            }

            // Central memorial chapel / pavilion (~6.5m tall)
            float chapelW = Mathf.Min(11.0f, width * 0.28f);
            float chapelD = Mathf.Min(9.0f, depth * 0.28f);
            float chapelZ = -hz * 0.38f;
            b.AddBox(new Vector3(0f, 0.25f, chapelZ), new Vector3(chapelW + 1.6f, 0.5f, chapelD + 1.6f), DeathcareStone, DeathcareStoneDark);
            b.AddBox(new Vector3(0f, 2.35f, chapelZ), new Vector3(chapelW, 3.7f, chapelD), DeathcareWall, DeathcareStone);
            b.AddBox(new Vector3(0f, 4.75f, chapelZ), new Vector3(chapelW + 1.1f, 1.1f, chapelD + 1.1f), DeathcareRoof, DeathcareRoof);
            b.AddBox(new Vector3(0f, 5.85f, chapelZ), new Vector3(chapelW * 0.42f, 1.1f, chapelD * 0.42f), DeathcareRoof, DeathcareTrim);

            if (!full) return;

            // Neat rows of stone headstones in left/right memorial quadrants
            for (int side = -1; side <= 1; side += 2)
            {
                for (int row = 0; row < 4; row++)
                {
                    float z = -hz + 5.5f + row * ((depth - 11.0f) / 3.5f);
                    if (Mathf.Abs(z) < 2.2f) continue;
                    for (int col = 0; col < 4; col++)
                    {
                        float x = side * (pathW * 0.5f + 3.2f + col * ((hx - pathW * 0.5f - 5.2f) / 3.2f));
                        b.AddBox(new Vector3(x, 0.55f, z), new Vector3(0.75f, 0.95f, 0.28f), DeathcareStone, DeathcareStoneDark);
                    }
                }
                // Cypress trees flanking the central promenade
                for (int t = 0; t < 3; t++)
                {
                    float tz = hz - 4.5f - t * 6.5f;
                    float tx = side * (pathW * 0.5f + 1.4f);
                    b.AddBox(new Vector3(tx, 2.2f, tz), new Vector3(1.1f, 4.2f, 1.1f), DeathcareCypress, DeathcareCypress);
                }
            }
        }

        /// <summary>
        /// 1:1 metric placeholder mesh for Crematorium & Funeral Hall (32m x 24m, height ~12.0m).
        /// Exact art hook for Part 2 detail replacement.
        /// </summary>
        internal static void BuildCrematorium(MeshBuilder b, float width, float depth, bool full)
        {
            const float grade = 0.08f;
            float hx = width * 0.5f;
            float hz = depth * 0.5f;

            // Paved ceremonial forecourt & landscaped border
            b.AddFlatQuad(-hx, -hz, hx, hz, grade, DeathcarePath);
            b.AddFlatQuad(-hx + 0.8f, -hz + 0.8f, hx - 0.8f, hz - 5.5f, grade + 0.015f, DeathcareLawn);

            // Main ceremonial funeral hall
            float hallW = Mathf.Min(18.0f, width * 0.62f);
            float hallD = Mathf.Min(12.5f, depth * 0.54f);
            float hallZ = -1.2f;
            b.AddBox(new Vector3(0f, 0.30f, hallZ), new Vector3(hallW + 1.8f, 0.60f, hallD + 1.8f), DeathcareStone, DeathcareStoneDark);
            b.AddBox(new Vector3(0f, 3.30f, hallZ), new Vector3(hallW, 5.40f, hallD), DeathcareWall, DeathcareStone);
            b.AddBox(new Vector3(0f, 6.45f, hallZ), new Vector3(hallW + 1.2f, 0.90f, hallD + 1.2f), DeathcareRoof, DeathcareRoof);

            // Front portico canopy & glass entrance (+Z)
            b.AddBox(new Vector3(0f, 4.25f, hallZ + hallD * 0.5f + 1.6f), new Vector3(hallW * 0.48f, 0.45f, 3.2f), DeathcareRoof, DeathcareTrim);
            b.AddBox(new Vector3(0f, 2.10f, hallZ + hallD * 0.5f + 0.08f), new Vector3(hallW * 0.34f, 3.4f, 0.2f), DeathcareGlass, DeathcareGlass);

            // Rear cremation wing & 12.0m clean exhaust chimney tower
            float wingW = Mathf.Min(8.5f, width * 0.28f);
            float wingD = Mathf.Min(6.5f, depth * 0.28f);
            float wingX = hx - wingW * 0.5f - 1.8f;
            float wingZ = -hz + wingD * 0.5f + 1.6f;
            b.AddBox(new Vector3(wingX, 2.5f, wingZ), new Vector3(wingW, 4.8f, wingD), DeathcareStone, DeathcareStoneDark);
            b.AddBox(new Vector3(wingX + 1.4f, 6.0f, wingZ - 0.8f), new Vector3(2.2f, 12.0f, 2.2f), DeathcareStoneDark, DeathcareRoof);
            b.AddBox(new Vector3(wingX + 1.4f, 11.85f, wingZ - 0.8f), new Vector3(2.5f, 0.35f, 2.5f), DeathcareRoof, DeathcareTrim);

            if (!full) return;

            // Colonnade pillars along front portico
            for (int i = -2; i <= 2; i++)
            {
                if (i == 0) continue;
                float px = i * (hallW * 0.11f);
                b.AddBox(new Vector3(px, 2.15f, hallZ + hallD * 0.5f + 2.8f), new Vector3(0.45f, 3.9f, 0.45f), DeathcareStone, DeathcareStoneDark);
            }
        }
    }
}
