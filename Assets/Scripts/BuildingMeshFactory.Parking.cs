using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 ParkingAsphalt = new Color32(57, 62, 68, 255);
        private static readonly Color32 ParkingAisle = new Color32(72, 77, 81, 255);
        private static readonly Color32 ParkingConcrete = new Color32(189, 189, 180, 255);
        private static readonly Color32 ParkingMetal = new Color32(48, 62, 70, 255);
        private static readonly Color32 ParkingMark = new Color32(238, 236, 222, 255);
        private static readonly Color32 ParkingRed = new Color32(177, 46, 41, 255);
        private static readonly Color32 ParkingBlue = new Color32(38, 92, 150, 255);
        private static readonly Color32 ParkingWarmLamp = new Color32(255, 224, 160, 0);
        private static readonly Color32 ParkingGreenLamp = new Color32(119, 237, 154, 0);
        private static readonly Color32 ParkingRedLamp = new Color32(242, 100, 75, 0);

        internal static void BuildParkingLot(MeshBuilder mesh, float width, float depth, bool full)
        {
            const float grade = .06f;
            float hx = width / 2, hz = depth / 2;
            mesh.AddFlatQuad(-hx, -hz, hx, hz, grade, ParkingAsphalt);
            var first = ParkingLayoutBay(false, 0, width, depth);
            float entry = first.GateIn.X, exit = first.GateOut.X;
            float aisle = first.AisleIn.Z;
            bool large = ParkingGeometryV2.TryGetLocal(false, 11, out _, width, depth);
            float rear = large ? ParkingLayoutBay(false, 12, width, depth).AisleIn.Z : aisle;
            mesh.AddFlatQuad(entry - 1.45f, rear - 1.25f, entry + 1.45f, hz, grade + .004f, ParkingAisle);
            mesh.AddFlatQuad(exit - 1.45f, rear - 1.25f, exit + 1.45f, hz, grade + .004f, ParkingAisle);
            mesh.AddFlatQuad(entry + 1.45f, aisle - 2.65f, exit - 1.45f, aisle + 2.65f,
                grade + .004f, ParkingAisle);
            if (large)
                mesh.AddFlatQuad(entry + 1.45f, rear - .95f, exit - 1.45f, rear + .88f,
                    grade + .004f, ParkingAisle);

            ParkingCurb(mesh, -hx, entry - 1.55f, hz);
            ParkingCurb(mesh, entry + 1.55f, -1.04f, hz);
            ParkingCurb(mesh, 1.04f, exit - 1.55f, hz);
            ParkingCurb(mesh, exit + 1.55f, hx, hz);
            ParkingCurb(mesh, -hx, hx, -hz);
            mesh.AddBox(new Vector3(-hx + .10f, .15f, 0), new Vector3(.2f, .18f, depth),
                ParkingConcrete, ParkingConcrete);
            mesh.AddBox(new Vector3(hx - .10f, .15f, 0), new Vector3(.2f, .18f, depth),
                ParkingConcrete, ParkingConcrete);

            int cars = large ? 12 : 6;
            for (int i = 0; i < cars; i++)
            {
                var pose = ParkingLayoutBay(false, i, width, depth);
                ParkingBayLines(mesh, pose.Bay.X, grade, pose.Bay.Z, 2.5f, 5f, pose.BayForward.Z, i == 2, full);
            }

            ParkingGate(mesh, entry, hz, grade, 1, true, full);
            ParkingGate(mesh, exit, hz, grade, -1, false, full);
            if (!full) return;

            // The pedestrian strip stays in front of the car row.
            for (int i = 0; i < 6; i++)
                mesh.AddFlatQuad(-1.0f, hz - .35f - i * .32f, 1.0f, hz - .18f - i * .32f,
                    grade + .013f, ParkingMark);

            if (large)
            {
                for (int i = 0; i < 6; i++)
                {
                    var bike = ParkingLayoutBay(false, cars + i, width, depth).Bay;
                    ParkingBayLines(mesh, bike.X, grade, bike.Z - .30f, 1.82f, 2.60f, -1f, false, false);
                }
                float z = ParkingLayoutBay(false, cars, width, depth).Bay.Z;
                mesh.AddBox(new Vector3(0, grade + 2.12f, z - .36f), new Vector3(12.15f, .14f, 2.64f),
                    ParkingMetal, ParkingMetal, wallSurface: BuildingSurface.Panel);
                for (int post = -2; post <= 2; post++)
                    mesh.AddBox(new Vector3(post * 2.95f, grade + 1.03f, z - 1.58f), new Vector3(.095f, 2.06f, .095f),
                        ParkingMetal, ParkingMetal);
            }

            // Both booth and planting are outside the driveway and stalls.
            float boothZ = hz - 1.13f;
            mesh.AddBox(new Vector3(-3.25f, grade + 1.08f, boothZ), new Vector3(1.48f, 2.16f, 1.64f),
                ParkingConcrete, ParkingMetal, wallSurface: BuildingSurface.Masonry);
            mesh.AddBox(new Vector3(-3.25f, grade + 1.37f, boothZ + .827f), new Vector3(1.12f, .62f, .042f),
                WindowGlass, WindowGlass, wallSurface: BuildingSurface.Glazing);
            mesh.AddBox(new Vector3(-3.25f, grade + 2.18f, boothZ), new Vector3(1.81f, .16f, 1.95f),
                ParkingMetal, ParkingMetal);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 5.8f;
                mesh.AddBox(new Vector3(x, .15f, hz - .9f), new Vector3(1.2f, .18f, 1.25f), ParkingConcrete, LotGrass);
                TreeMeshFactory.AddStreetTree(mesh, new Vector3(x, .24f, hz - .9f), .31f, (uint)(side + 10), 2.2f);
                ParkingLamp(mesh, side * (hx - .38f), grade, -hz + .60f);
                ParkingLamp(mesh, side * 5.8f, grade, hz - .40f);
            }
        }

        private static void ParkingCurb(MeshBuilder mesh, float x0, float x1, float z)
        {
            if (x1 - x0 <= .06f) return;
            const float half = .10f;
            float bevel = Mathf.Min(.18f, (x1 - x0) * .22f);
            mesh.AddBox(new Vector3((x0 + x1) * .5f, .15f, z),
                new Vector3(x1 - x0 - 2 * bevel, .18f, half * 2), ParkingConcrete, ParkingConcrete);
            for (int side = -1; side <= 1; side += 2)
            {
                float end = side < 0 ? x0 : x1;
                float joint = end - side * bevel;
                var tip = new Vector3(end, .24f, z);
                var a = new Vector3(joint, .24f, z - half);
                var b = new Vector3(joint, .24f, z + half);
                mesh.AddTriangle(tip, a, b, Vector3.up, ParkingConcrete);
                for (int edge = -1; edge <= 1; edge += 2)
                {
                    var corner = new Vector3(joint, .24f, z + edge * half);
                    var normal = new Vector3(side * half, 0, edge * bevel).normalized;
                    mesh.AddQuad(tip, corner, corner - Vector3.up * .18f, tip - Vector3.up * .18f,
                        normal, ParkingConcrete);
                }
            }
        }

        private static void ParkingBayLines(MeshBuilder mesh, float x, float y, float z, float w, float d, float forward, bool priority, bool full)
        {
            float halfW = w * .5f, halfD = d * .5f;
            if (priority)
                mesh.AddFlatQuad(x - halfW + .04f, z - halfD + .06f, x + halfW - .04f,
                    z + halfD - .06f, y + .006f, ParkingBlue);
            for (int side = -1; side <= 1; side += 2)
                mesh.AddFlatQuad(x + side * halfW - .035f, z - halfD, x + side * halfW + .035f,
                    z + halfD, y + .012f, ParkingMark);
            float end = z + forward * (halfD - .035f);
            mesh.AddFlatQuad(x - halfW, end - .035f, x + halfW, end + .035f, y + .012f, ParkingMark);
            if (!full) return;
            var stopYellow = new Color32(230, 188, 66, 255);
            for (int block = -2; block <= 2; block++)
                mesh.AddBox(new Vector3(x + block * .26f, y + .045f, z + forward * (halfD - .24f)),
                    new Vector3(.26f, .09f, .13f), ParkingMetal, (block & 1) == 0 ? stopYellow : ParkingMetal);
        }

        private static void ParkingGate(MeshBuilder mesh, float x, float z, float y, int boothSide, bool entry, bool full)
        {
            float divider = x + boothSide * 1.62f;
            mesh.AddBox(new Vector3(divider, y + .08f, z - .84f), new Vector3(.44f, .16f, 1.05f),
                ParkingConcrete, ParkingConcrete);
            mesh.AddBox(new Vector3(divider, y + .62f, z - .52f), new Vector3(.30f, 1.08f, .31f),
                ParkingRed, ParkingMetal);
            if (full)
                for (int stripe = 0; stripe < 7; stripe++)
                    mesh.AddBox(new Vector3(divider, y + 1.15f + stripe * .23f, z - .52f),
                        new Vector3(.095f, .23f, .085f), (stripe & 1) == 0 ? ParkingRed : ParkingMark, ParkingMark);

            float signZ = z - .74f;
            mesh.AddBox(new Vector3(divider, y + 2.15f, signZ), new Vector3(.10f, 2.05f, .10f),
                ParkingMetal, ParkingMetal);
            ParkingSign(mesh, divider, y + 3.02f, signZ, .74f);

            float dir = entry ? -1 : 1;
            float arrowTip = z - (entry ? 2.1f : .48f), a = arrowTip - dir * .60f, b = arrowTip - dir * 1.28f;
            mesh.AddFlatQuad(x - .105f, Mathf.Min(a, b), x + .105f, Mathf.Max(a, b), y + .013f, ParkingMark);
            mesh.AddTriangle(new Vector3(x, y + .013f, arrowTip), new Vector3(x - .36f, y + .013f, a),
                new Vector3(x + .36f, y + .013f, a), Vector3.up, ParkingMark);
            if (full) ParkingGateLabel(mesh, x, y + .014f, z - (entry ? 1.25f : 2.45f), entry);
        }

        private static void ParkingGateLabel(MeshBuilder mesh, float x, float y, float z, bool entry)
        {
            if (entry)
            {
                Stroke(-.76f, .22f, -.55f, -.22f);
                Stroke(-.55f, -.22f, -.34f, .22f); // V
            }
            else
            {
                Stroke(-.50f, -.22f, -.50f, .22f);
                Stroke(-.50f, .22f, -.14f, .22f);
                Stroke(-.14f, .22f, -.14f, .02f);
                Stroke(-.14f, .02f, -.50f, .02f);
                Stroke(-.33f, .02f, -.09f, -.22f); // R
            }

            float letter = entry ? 0f : .34f;
            Stroke(letter - .19f, -.22f, letter, .22f);
            Stroke(letter, .22f, letter + .19f, -.22f);
            Stroke(letter - .11f, -.055f, letter + .11f, -.055f); // A
            if (entry)
            {
                Stroke(-.09f, .38f, .033f, .30f);
                Stroke(.34f, -.15f, .34f, .15f);
                Stroke(.42f, -.22f, .68f, -.22f);
                Stroke(.76f, -.15f, .76f, .15f);
                Stroke(.42f, .22f, .68f, .22f);
                Stroke(.34f, -.15f, .42f, -.22f);
                Stroke(.34f, .15f, .42f, .22f);
                Stroke(.76f, -.15f, .68f, -.22f);
                Stroke(.76f, .15f, .68f, .22f); // O
            }

            void Stroke(float x0, float z0, float x1, float z1)
            {
                var a = new Vector3(x + x0, y, z - z0);
                var b = new Vector3(x + x1, y, z - z1);
                var d = (b - a).normalized;
                var p = new Vector3(d.z, 0f, -d.x) * .035f;
                mesh.AddQuad(a - p, b - p, b + p, a + p, Vector3.up, ParkingMark);
            }
        }

        private static void ParkingSign(MeshBuilder mesh, float x, float y, float z, float size)
        {
            mesh.AddBox(new Vector3(x, y, z), new Vector3(size, size, .12f), ParkingBlue, ParkingMetal,
                wallSurface: BuildingSurface.Panel);
            var rim = new Color32(97, 177, 251, 0);
            for (int side = -1; side <= 1; side += 2)
            {
                mesh.AddBox(new Vector3(x + side * size * .47f, y, z + .066f), new Vector3(size * .035f, size * .94f, .012f), rim, rim);
                mesh.AddBox(new Vector3(x, y + side * size * .47f, z + .066f), new Vector3(size * .94f, size * .035f, .012f), rim, rim);
            }
            // Geometric P glyph, keeping atlas-independent signage legible.
            Bar(-.13f, 0, .082f, .56f);
            Bar(.031f, .24f, .27f, .08f);
            Bar(.031f, .024f, .27f, .08f);
            Bar(.165f, .133f, .08f, .29f);

            void Bar(float dx, float dy, float w, float h)
            {
                mesh.AddBox(new Vector3(x + dx * size, y + dy * size, z + .07f),
                    new Vector3(w * size, h * size, .022f), ParkingWarmLamp, ParkingWarmLamp);
            }
        }

        private static void ParkingLamp(MeshBuilder mesh, float x, float y, float z)
        {
            mesh.AddCylinder(new Vector3(x, y, z), .10f, .06f, 4.05f, 6, ParkingMetal, true, ParkingMetal);
            mesh.AddBox(new Vector3(x, y + 4.06f, z + .23f), new Vector3(.38f, .11f, .58f),
                ParkingMetal, ParkingMetal);
            mesh.AddBox(new Vector3(x, y + 3.99f, z + .36f), new Vector3(.29f, .035f, .30f),
                ParkingWarmLamp, ParkingWarmLamp);
        }

        internal static void BuildParkingGarage(MeshBuilder mesh, float width, float depth, float height, bool full, bool annex = false)
        {
            const float grade = .10f;
            float hx = width / 2, hz = depth / 2;
            float front = hz - .72f, back = -hz + .55f;
            float deck = annex ? (height - 1.4f) / 4f : ParkingGeometryV2.GarageFloorHeight;
            float left = -hx + .55f, right = hx - .55f;
            float rampEdge = left + Mathf.Min(4.0f, width * .16f);
            float coreWidth = Mathf.Min(3.1f, width * .20f);
            var first = ParkingLayoutBay(true, 0, width, depth);
            float entry = first.GateIn.X, exit = first.GateOut.X;
            mesh.AddFlatQuad(-hx, -hz, hx, hz, grade, ParkingAsphalt);
            ParkingCurb(mesh, -hx, entry - 1.7f, hz);
            ParkingCurb(mesh, entry + 1.7f, exit - 1.7f, hz);
            ParkingCurb(mesh, exit + 1.7f, hx, hz);
            ParkingGate(mesh, entry, hz, grade, 1, true, full);
            ParkingGate(mesh, exit, hz, grade, -1, false, full);

            float boothW = Mathf.Clamp(exit - entry - 5.3f, .52f, 2.25f);
            mesh.AddBox(new Vector3(0, grade + 1.23f, front - .30f), new Vector3(boothW, 2.46f, 1.46f),
                ParkingConcrete, ParkingMetal, wallSurface: BuildingSurface.Masonry);
            mesh.AddBox(new Vector3(0, grade + 1.53f, front + .44f), new Vector3(boothW * .76f, .69f, .065f),
                WindowGlass, WindowGlass, wallSurface: BuildingSurface.Glazing);
            mesh.AddBox(new Vector3(0, grade + 2.55f, front - .30f), new Vector3(boothW + .30f, .15f, 1.77f),
                ParkingMetal, ParkingMetal);

            for (int floor = 1; floor <= 4; floor++)
            {
                float y = grade + floor * deck;
                mesh.AddBox(new Vector3((rampEdge + right) * .5f, y - .16f, (front + back) * .5f),
                    new Vector3(right - rampEdge, .32f, front - back), ParkingConcrete, ParkingAsphalt,
                    topSurface: BuildingSurface.Roof, bottom: true);
                mesh.AddBox(new Vector3((left + right) * .5f, y - .12f, front),
                    new Vector3(right - left, .34f, .34f), ParkingConcrete, ParkingConcrete);
                mesh.AddBox(new Vector3((left + right) * .5f, y - .12f, back),
                    new Vector3(right - left, .34f, .34f), ParkingConcrete, ParkingConcrete);
                ParkingRail(front, y);
                ParkingRail(back, y);

                // Alternate ramp direction. Each landing meets a deck on the inner side of this opening.
                bool fromRear = (floor & 1) != 0;
                float a = fromRear ? back + .9f : front - .9f;
                float b = fromRear ? front - .9f : back + .9f;
                float low = y - deck;
                var la = new Vector3(left, low, a);
                var ra = new Vector3(rampEdge, low, a);
                var lb = new Vector3(left, y, b);
                var rb = new Vector3(rampEdge, y, b);
                var normal = new Vector3(0, Mathf.Abs(b - a), -Mathf.Sign(b - a) * deck).normalized;
                mesh.AddQuad(la, ra, rb, lb, normal, ParkingAisle, BuildingSurface.Roof);
                mesh.AddQuad(lb, rb, ra, la, -normal, ParkingMetal);
                mesh.AddQuad(la, lb, lb - Vector3.up * .27f, la - Vector3.up * .27f,
                    Vector3.left, ParkingConcrete);
                mesh.AddQuad(ra, rb, rb - Vector3.up * .27f, ra - Vector3.up * .27f,
                    Vector3.right, ParkingConcrete);
                mesh.AddBox(new Vector3((left + rampEdge) * .5f, y - .14f, (b + (fromRear ? front : back)) * .5f),
                    new Vector3(rampEdge - left, .28f, .92f), ParkingConcrete, ParkingAisle);
                if (full)
                {
                    mesh.AddBox(new Vector3((rampEdge + right) * .5f, y - .48f, front + .008f),
                        new Vector3(right - rampEdge - .15f, .074f, .055f), ParkingWarmLamp, ParkingWarmLamp);
                    if (!annex)
                        for (int i = 0; i < ParkingGeometryV2.GarageBaysPerLevel; i++)
                        {
                            var bay = ParkingGeometryV2.RoofBay(i);
                            ParkingBayLines(mesh, bay.X, y, bay.Z, 2.5f, 5f, Mathf.Sign(bay.Z), false, floor == 4);
                        }
                }
            }

            for (int i = 0; i < 6; i++)
            {
                float x = Mathf.Lerp(left, right, i / 5f);
                for (int side = -1; side <= 1; side += 2)
                {
                    float z = side < 0 ? back + .22f : front - .18f;
                    if (side > 0 && (Mathf.Abs(x - entry) < 1.85f || Mathf.Abs(x - exit) < 1.85f))
                    {
                        mesh.AddBox(new Vector3(x, grade + deck * 2.5f, z), new Vector3(.53f, deck * 3f, .55f),
                            ParkingConcrete, ParkingConcrete, wallSurface: BuildingSurface.Masonry);
                        continue;
                    }
                    mesh.AddBox(new Vector3(x, grade + deck * 2f, z), new Vector3(.55f, deck * 4f, .58f),
                        ParkingConcrete, ParkingConcrete, wallSurface: BuildingSurface.Masonry);
                }
            }

            float coreX = right - coreWidth * .49f;
            float coreZ = back + 2f;
            mesh.AddBox(new Vector3(coreX, grade + height * .5f, coreZ),
                new Vector3(coreWidth, height, 3.55f), WindowGlass, ParkingConcrete,
                wallSurface: BuildingSurface.Glazing, topSurface: BuildingSurface.Roof);
            ParkingSign(mesh, coreX, grade + deck * 3.58f, front + .18f, Mathf.Min(2.15f, coreWidth));
            mesh.AddBox(new Vector3(entry, grade + deck - .33f, front + .20f), new Vector3(.68f, .18f, .09f),
                ParkingGreenLamp, ParkingGreenLamp);
            mesh.AddBox(new Vector3(exit, grade + deck - .33f, front + .20f), new Vector3(.68f, .18f, .09f),
                ParkingRedLamp, ParkingRedLamp);
            if (!full) return;

            for (int floor = 1; floor <= 4; floor++)
                mesh.AddBox(new Vector3(coreX, grade + floor * deck - .35f, coreZ + 1.79f),
                    new Vector3(coreWidth - .20f, .08f, .055f), ParkingWarmLamp, ParkingWarmLamp);
            float roofY = grade + deck * 4f;
            float canopyW = Mathf.Min(7.2f, (right - rampEdge) * .42f);
            float canopyX = rampEdge + canopyW * .57f;
            float canopyZ = front - 2.4f;
            for (int side = -1; side <= 1; side += 2)
                mesh.AddBox(new Vector3(canopyX + side * canopyW * .43f, roofY + 1.1f, canopyZ + 1.35f),
                    new Vector3(.12f, 2.2f, .12f), ParkingMetal, ParkingMetal);
            for (int panel = 0; panel < 5; panel++)
                mesh.AddBox(new Vector3(canopyX + (panel - 2) * canopyW * .2f, roofY + 2.2f, canopyZ),
                    new Vector3(canopyW * .194f, .12f, 3.05f), ParkingMetal, ParkingBlue,
                    topSurface: BuildingSurface.Panel);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (hx - .65f);
                mesh.AddBox(new Vector3(x, .10f, hz - 2.10f), new Vector3(.92f, .20f, 3.0f), ParkingConcrete, LotGrass);
                TreeMeshFactory.AddStreetTree(mesh, new Vector3(x, .19f, hz - 2.1f), .32f, (uint)(side + 5), 2.45f);
            }

            void ParkingRail(float z, float y)
            {
                mesh.AddBox(new Vector3((left + right) * .5f, y + .49f, z),
                    new Vector3(right - left, .075f, .09f), ParkingMetal, ParkingMetal);
                if (!full) return;
                for (int column = 0; column <= 12; column++)
                    mesh.AddBox(new Vector3(Mathf.Lerp(left, right, column / 12f), y + .29f, z),
                        new Vector3(.06f, .53f, .064f), ParkingMetal, ParkingMetal);
                mesh.AddBox(new Vector3((left + right) * .5f, y + .30f, z - .033f),
                    new Vector3(right - left, .06f, .06f), ParkingMetal, ParkingMetal);
            }
        }

        private static ParkingManeuverV2 ParkingLayoutBay(bool garage, int bay, float width, float depth)
        {
            ParkingGeometryV2.TryGetLocal(garage, bay, out var layout, width, depth);
            return layout;
        }
    }
}
