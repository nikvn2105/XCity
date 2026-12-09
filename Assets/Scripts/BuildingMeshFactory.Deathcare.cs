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

        private static readonly Color32 WarmLamp = new Color32(175, 108, 54, 0);

        private static void Cypress(MeshBuilder b, float x, float z, float height)
        {
            b.AddCylinder(new Vector3(x, .08f, z), .13f, .09f, height * .55f, 5, DeathcareRoof, false, DeathcareRoof);
            b.AddCylinder(new Vector3(x, height * .25f, z), .62f, .06f, height * .75f, 7,
                DeathcareCypress, DeathcareLawn, true, DeathcareLawn);
        }

        private static void StoneLamp(MeshBuilder b, float x, float z)
        {
            b.AddBox(new Vector3(x, .42f, z), new Vector3(.28f, .68f, .28f), DeathcareStoneDark, DeathcareStone);
            b.AddBox(new Vector3(x, .72f, z), new Vector3(.20f, .11f, .20f), WarmLamp, WarmLamp);
        }

        internal static void BuildCemetery(MeshBuilder b, float width, float depth, bool full)
        {
            const float grade = 0.08f;
            float hx = width * 0.5f;
            float hz = depth * 0.5f;

            // Memorial park lawn ground pad
            b.AddFlatQuad(-hx, -hz, hx, hz, grade, DeathcareLawn);

            // Central axial stone promenade & cross walkway
            float pathW = Mathf.Min(6.0f, width * 0.15f);
            b.AddFlatQuad(-pathW * 0.5f, -hz + 1.5f, pathW * 0.5f, hz, grade + 0.02f, DeathcarePath);
            b.AddFlatQuad(-hx + 2.0f, -1.6f, hx - 2.0f, 1.6f, grade + 0.024f, DeathcarePath);

            // Perimeter stone walls with ceremonial front gate opening (+Z frontage)
            const float wallH = 1.05f;
            const float wallT = 0.45f;
            float gateHalf = Mathf.Min(3.6f, width * 0.10f);
            float frontWallStart = gateHalf + 2.75f;
            float frontSeg = Mathf.Max(1f, hx - frontWallStart);
            b.AddBox(new Vector3(-(frontWallStart + frontSeg * 0.5f), wallH * 0.5f, hz - wallT * 0.5f),
                new Vector3(frontSeg, wallH, wallT), DeathcareStone, DeathcareStoneDark);
            b.AddBox(new Vector3(frontWallStart + frontSeg * 0.5f, wallH * 0.5f, hz - wallT * 0.5f),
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

            // Wide central vehicle bay, with two lower pedestrian bays.
            b.AddGableRoof(new Vector3(0, 4.45f, hz - 1.25f), gateHalf * 2 + 1.7f, 1.5f,
                1.18f, .28f, DeathcareRoof, DeathcareStone);
            b.AddBox(new Vector3(0, 4.1f, hz - 1.15f), new Vector3(gateHalf * 2 + 1, .7f, 1.55f),
                DeathcareStone, DeathcareStoneDark);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (gateHalf + 2.75f);
                b.AddBox(new Vector3(x, 1.65f, hz - .95f), new Vector3(.58f, 3.3f, .75f),
                    DeathcareStone, DeathcareStoneDark);
                b.AddGableRoof(new Vector3(side * (gateHalf + 1.65f), 3.28f, hz - 1.1f),
                    2.8f, 1.25f, .7f, .15f, DeathcareRoof, DeathcareStone);
                b.AddBox(new Vector3(side * gateHalf, 2.95f, hz - .62f), new Vector3(.23f, .24f, .13f), WarmLamp, WarmLamp);
            }

            float officeX = -hx + 7.5f;
            b.AddFlatQuad(-hx + 1, hz - 10, -4.2f, hz - 1, .104f, DeathcarePath);
            b.AddBox(new Vector3(officeX, 1.56f, hz - 4.1f), new Vector3(8.4f, 3, 4.8f), DeathcareWall, DeathcareStone);
            b.AddGableRoof(new Vector3(officeX, 3.06f, hz - 4.1f), 8.4f, 4.8f, 1.45f, .38f,
                DeathcareRoof, DeathcareStone);
            b.AddFacadeRect(new Vector3(officeX, 1.56f, hz - 4.1f), new Vector3(8.4f, 3, 4.8f),
                1, -2.8f, 2.8f, .75f, 2.5f, DeathcareGlass, BuildingSurface.Glazing);

            // Central memorial chapel / pavilion (~6.5m tall)
            float chapelW = Mathf.Min(11.0f, width * 0.28f);
            float chapelD = Mathf.Min(9.0f, depth * 0.28f);
            float chapelZ = -hz * 0.38f;
            b.AddBox(new Vector3(0f, 0.25f, chapelZ), new Vector3(chapelW + 1.6f, 0.5f, chapelD + 1.6f), DeathcareStone, DeathcareStoneDark);
            b.AddBox(new Vector3(0f, 2.35f, chapelZ), new Vector3(chapelW, 3.7f, chapelD), DeathcareWall, DeathcareStone);
            b.AddBox(new Vector3(0f, 4.75f, chapelZ), new Vector3(chapelW + 1.1f, 1.1f, chapelD + 1.1f), DeathcareRoof, DeathcareRoof);
            b.AddBox(new Vector3(0f, 5.85f, chapelZ), new Vector3(chapelW * 0.42f, 1.3f, chapelD * 0.42f), DeathcareRoof, DeathcareTrim);

            float memorialFront = chapelZ + chapelD * .5f;
            b.AddBox(new Vector3(0, 2.2f, memorialFront + .06f), new Vector3(2.2f, 3.05f, .15f), DeathcareStoneDark, DeathcareRoof);
            b.AddBox(new Vector3(0, .48f, memorialFront + .38f), new Vector3(1.8f, .12f, .24f), WarmLamp, WarmLamp);
            if (!full) return;

            // Neat rows of stone headstones in left/right memorial quadrants
            for (int side = -1; side <= 1; side += 2)
            {
                for (int row = 0; row < 4; row++)
                {
                    float z = -hz + 4.5f + row * 6.1f;
                    if (Mathf.Abs(z) < 2.2f || (side < 0 && z > hz - 11)) continue;
                    for (int col = 0; col < 4; col++)
                    {
                        float x = side * (pathW * 0.5f + 3.2f + col * ((hx - pathW * 0.5f - 5.2f) / 3.2f));
                        b.AddBox(new Vector3(x, .22f, z + .85f), new Vector3(1.35f, .26f, 2.25f),
                            DeathcareStoneDark, DeathcareWall);
                        b.AddBox(new Vector3(x, 0.55f, z), new Vector3(0.75f, 0.95f, 0.28f), DeathcareStone, DeathcareStoneDark);
                    }
                }
                // Cypress trees flanking the central promenade
                for (int t = 0; t < 3; t++)
                {
                    float tz = hz - 4.5f - t * 6.5f;
                    float tx = side * (pathW * 0.5f + 1.4f);
                    Cypress(b, tx, tz, 3.7f + t * .2f);
                    StoneLamp(b, side * (pathW * .5f + .35f), tz + 1.6f);
                }
                for (int i = 0; i < 5; i++)
                    Cypress(b, side * (hx - 1.4f), -hz + 3.3f + 5.5f * i, 3.1f + (i % 3) * .28f);
            }
            for (int i = 0; i < 3; i++)
            {
                float x = -(8f + i * 3.1f);
                b.AddFlatQuad(x - .035f, hz - 9.6f, x + .035f, hz - 6.9f, .114f, DeathcareWall);
            }
        }

        internal static Vector3 CrematoriumExhaust(float width, float depth) =>
            new Vector3(width * .5f - Mathf.Min(8.5f, width * .28f) * .5f - .4f, 12f,
                -depth * .5f + Mathf.Min(6.5f, depth * .28f) * .5f + .8f);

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

            // Rear cremation wing & 12.0m clean exhaust chimney tower
            float wingW = Mathf.Min(8.5f, width * 0.28f);
            float wingD = Mathf.Min(6.5f, depth * 0.28f);
            float wingX = hx - wingW * 0.5f - 1.8f;
            float wingZ = -hz + wingD * 0.5f + 1.6f;
            b.AddBox(new Vector3(wingX, 2.5f, wingZ), new Vector3(wingW, 4.8f, wingD), DeathcareStone, DeathcareStoneDark);
            var chimney = CrematoriumExhaust(width, depth);
            b.AddCylinder(new Vector3(chimney.x, 4.9f, chimney.z), .63f, .47f, 6.92f, 10,
                DeathcareStoneDark, DeathcareStone, false, DeathcareRoof);
            b.AddCylinder(new Vector3(chimney.x, 11.82f, chimney.z), .53f, .53f, .18f, 10,
                DeathcareRoof, true, DeathcareStoneDark);

            float front = hallZ + hallD * .5f;
            b.AddFacadeRect(new Vector3(0, 3.3f, hallZ), new Vector3(hallW, 5.4f, hallD),
                0, -hallW * .46f, hallW * .46f, 1.05f, 3.7f, DeathcareGlass, BuildingSurface.Glazing);
            b.AddBox(new Vector3(0, 4.25f, front + 2.1f), new Vector3(hallW * .64f, .36f, 4.2f), DeathcareRoof, DeathcareStone);
            b.AddBox(new Vector3(0, 4.04f, front + 1.3f), new Vector3(4.2f, .055f, .17f), WarmLamp, WarmLamp);
            b.AddFlatQuad(-hx + .8f, front + 2.8f, hx - .8f, hz, .112f, DeathcarePath);
            b.AddFlatQuad(-hx + 1.1f, -hz + 1.1f, -hallW * .54f, front - .9f, .109f, DeathcareLawn);

            if (!full) return;
            var bronze = new Color32(100, 77, 62, 255);
            for (int i = -7; i <= 7; i++)
            {
                if (Mathf.Abs(i) <= 2) continue;
                b.AddBox(new Vector3(i * hallW * .061f, 2.55f, front + .12f),
                    new Vector3(.11f, 2.8f, .17f), bronze, DeathcareTrim);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                b.AddBox(new Vector3(side * hallW * .305f, 2.1f, front + 3.7f),
                    new Vector3(.36f, 4.05f, .40f), DeathcareStone, DeathcareStoneDark);
                StoneLamp(b, side * (hx - 1.4f), hz - 3);
            }
            for (int i = 0; i < 4; i++)
                Cypress(b, -hx + 2.2f, -hz + 2.2f + 3.25f * i, 3.25f);
        }
    }
}
