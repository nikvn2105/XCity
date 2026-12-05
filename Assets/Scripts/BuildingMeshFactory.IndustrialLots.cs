using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 FactoryAsphalt = new Color32(99, 105, 108, 255);
        private static readonly Color32 FactoryConcrete = new Color32(170, 171, 165, 255);
        private static readonly Color32 FactorySteel = new Color32(112, 130, 137, 255);
        private static readonly Color32 FactoryRoof = new Color32(77, 91, 97, 255);
        private static readonly Color32 FactoryDark = new Color32(50, 60, 65, 255);
        private static readonly Color32 FactoryGlass = new Color32(52, 73, 84, 255);
        private static readonly Color32 FactoryBrick = new Color32(154, 101, 86, 255);
        private static readonly Color32 FactoryWhite = new Color32(206, 212, 207, 255);
        private static readonly Color32 FactoryBlue = new Color32(64, 106, 134, 255);
        private static readonly Color32 FactoryGreen = new Color32(85, 115, 103, 255);
        private static readonly Color32 FactoryRed = new Color32(138, 74, 65, 255);
        private static readonly Color32 FactoryPaint = new Color32(191, 153, 76, 255);

        private const int SteelworksLotModel = 11;
        private static readonly Vector3 SteelworksStack = new Vector3(.19f, 1.66f, -.37f);
        private static readonly Vector3 SteelworksSecondStack = new Vector3(.35f, 1.50f, -.37f);

        internal static bool TryIndustrialLotPlume(BuildingVisual cell, int model, float cellSize, bool secondary, out Vector3 offset)
        {
            offset = default;
            if (model != SteelworksLotModel) return false;
            Vector3 stack = secondary ? SteelworksSecondStack : SteelworksStack;
            float height = cell.Height * BuildingRules.ZoneLotHeightScale(cell.Type,
                cell.ZoneDensity, cell.LotWidth);
            // The legacy parcel transform already multiplies horizontal offsets by the footprint.
            offset = new Vector3(stack.x * cellSize, stack.y * height + .09f, stack.z * cellSize);
            return true;
        }

        private static void BuildIndustrialLot(MeshBuilder mesh, int model, float span, float height, bool detail)
        {
            mesh.AddFlatQuad(-span * .48f, -span * .48f, span * .48f, span * .48f, .035f, FactoryConcrete);
            Yard(-.46f, -.46f, .46f, .48f, .045f, FactoryAsphalt);
            switch (model)
            {
                case 0: // Machine shop
                    Hall(-.08f, -.15f, .65f, .53f, .76f, FactorySteel, FactoryBlue, 2, pitched: true);
                    Office(.31f, .02f, .22f, .24f, .43f, FactoryBlue);
                    Loading(-.08f, .115f, .53f, 2, .015f);
                    Pallets(-.33f, .32f, 2, FactorySteel);
                    break;
                case 1: // Wood workshop
                    Hall(-.16f, -.17f, .46f, .54f, .70f, FactoryBrick, FactoryRed, 1, pitched: true);
                    Canopy(.23f, -.13f, .34f, .51f, .49f, FactoryGreen);
                    Loading(-.16f, .10f, .34f, 1, .01f);
                    Pallets(.24f, -.16f, 2, new Color32(154, 117, 77, 255));
                    Yard(.05f, -.42f, .42f, .20f, .053f, FactoryConcrete);
                    break;
                case 2: // Print shop
                    Hall(-.08f, -.15f, .66f, .51f, .68f, FactoryWhite, FactoryRoof, 1);
                    Office(.20f, .13f, .36f, .24f, .54f, FactoryBrick);
                    Skylight(-.15f, -.17f, .34f, .12f, .68f);
                    Loading(-.21f, .105f, .27f, 1, .02f);
                    Parking(.23f, .35f, .32f, 3);
                    break;
                case 3: // Equipment repair
                    Hall(-.15f, -.18f, .54f, .48f, .86f, FactoryRed, FactoryRoof, 2);
                    Canopy(.21f, .07f, .44f, .28f, .57f, FactorySteel);
                    Loading(-.15f, .06f, .44f, 2, .015f);
                    Pallets(.24f, -.27f, 2, FactoryGreen);
                    break;
                case 4: // Packaging
                    Hall(-.10f, -.17f, .65f, .47f, .75f, FactoryGreen, FactoryRoof, 2);
                    Office(.28f, -.07f, .26f, .37f, .47f, FactoryWhite);
                    Skylight(-.13f, -.23f, .40f, .08f, .75f);
                    Skylight(-.13f, -.08f, .40f, .08f, .75f);
                    Loading(-.10f, .065f, .55f, 2, .04f);
                    Pallets(.25f, .24f, 2, FactoryBrick);
                    break;
                case 5: // Cold storage
                    Hall(-.07f, -.14f, .73f, .53f, .83f, FactoryWhite, FactorySteel, 4);
                    Office(.31f, .025f, .24f, .26f, .49f, FactoryBlue);
                    for (int i = 0; i < 3; i++) Vent(-.28f + i * .2f, -.23f, .83f, .12f, .19f);
                    Loading(-.11f, .125f, .61f, 4, .055f);
                    break;
                case 6: // Distribution warehouse
                    Hall(-.03f, -.20f, .82f, .47f, .77f, FactorySteel, FactoryRoof, 5);
                    Office(-.30f, .10f, .30f, .20f, .46f, FactoryBrick);
                    Canopy(.12f, .09f, .57f, .15f, .54f, FactoryBlue);
                    Loading(.12f, .035f, .50f, 4, .05f);
                    Parking(-.29f, .31f, .26f, 3);
                    break;
                case 7: // Assembly plant
                    Hall(-.19f, -.15f, .46f, .57f, .80f, FactorySteel, FactoryBlue, 2, pitched: true);
                    Hall(.23f, -.16f, .31f, .55f, .66f, FactoryWhite, FactoryRoof, 1);
                    IndustrialMeshFactory.AddSawtoothSkylights(mesh, new Vector3(.23f * span, height * .66f + .19f, -.16f * span),
                        .30f * span, .54f * span, height * .15f, 3, FactoryWhite);
                    Office(.23f, .18f, .30f, .20f, .49f, FactoryBlue);
                    Loading(-.19f, .135f, .40f, 2, .025f);
                    Vent(-.13f, -.15f, 1.00f, .07f, .07f);
                    break;
                case 8: // Food processing plant
                    Hall(-.13f, -.15f, .55f, .52f, .79f, FactoryWhite, FactoryGreen, 3);
                    Office(-.28f, .13f, .27f, .28f, .52f, FactoryGreen);
                    Tank(.25f, -.26f, .076f, .82f, FactorySteel);
                    Tank(.25f, -.07f, .076f, .82f, FactoryWhite);
                    Pipe(.25f, -.32f, .25f, .02f, .92f);
                    Loading(-.03f, .11f, .31f, 2, .045f);
                    break;
                case 9: // Building materials
                    Hall(-.22f, -.15f, .40f, .56f, .75f, FactoryBrick, FactoryRoof, 2, pitched: true);
                    Tank(.17f, -.28f, .071f, 1.22f, FactorySteel);
                    Tank(.34f, -.28f, .071f, 1.09f, FactorySteel);
                    Pipe(.11f, -.28f, .37f, -.28f, .84f);
                    Canopy(.24f, .04f, .35f, .25f, .57f, FactorySteel);
                    Loading(-.22f, .13f, .36f, 2, .025f);
                    Pallets(.23f, .23f, 2, FactoryConcrete);
                    break;
                case 10: // Logistics campus
                    Hall(-.15f, -.20f, .61f, .47f, .78f, FactoryWhite, FactoryBlue, 5);
                    Hall(.30f, -.14f, .25f, .59f, .61f, FactorySteel, FactoryRoof, 2);
                    Office(-.31f, .17f, .23f, .26f, .55f, FactoryBlue);
                    Canopy(-.08f, .08f, .44f, .13f, .56f, FactoryGreen);
                    Loading(-.08f, .035f, .40f, 4, .045f);
                    Loading(.30f, .155f, .20f, 2, .035f);
                    for (int i = 0; i < 3; i++) Skylight(-.16f, -.34f + i * .13f, .38f, .045f, .78f);
                    Pallets(.31f, .29f, 2, FactoryBlue);
                    break;
                case SteelworksLotModel:
                    Hall(-.19f, -.17f, .48f, .57f, 1.02f, FactoryBrick, FactoryRoof, 2, pitched: true);
                    Hall(.27f, -.26f, .30f, .35f, .72f, FactorySteel, FactoryRed, 2);
                    Canopy(.24f, .09f, .38f, .31f, .63f, FactoryRoof);
                    Stack(SteelworksStack, .042f);
                    Stack(SteelworksSecondStack, .037f);
                    Pipe(.01f, -.21f, .18f, -.21f, .82f);
                    Loading(-.18f, .115f, .40f, 2, .03f);
                    Pallets(.23f, .09f, 3, FactorySteel);
                    break;
                case 12: // Tank plant
                    Hall(-.25f, -.13f, .36f, .59f, .73f, FactoryGreen, FactoryRoof, 2);
                    Yard(-.045f, -.41f, .43f, .21f, .06f, FactoryConcrete);
                    Tank(.08f, -.26f, .095f, .99f, FactorySteel);
                    Tank(.31f, -.26f, .088f, 1.14f, FactoryWhite);
                    Tank(.09f, .06f, .098f, .64f, FactorySteel);
                    Tank(.32f, .07f, .076f, .71f, FactoryWhite);
                    Pipe(.08f, -.264f, .08f, .065f, .75f);
                    Pipe(.31f, -.26f, .31f, .07f, .84f);
                    Pipe(.08f, -.26f, .31f, -.26f, 1.14f);
                    Office(.24f, .32f, .34f, .20f, .47f, FactoryGreen);
                    Loading(-.25f, .165f, .30f, 2, .02f);
                    break;
            }
            if (detail) FrontEdge();

            void Box(float x, float z, float bottom, float width, float depth, float tall, Color32 wall, Color32 top,
                BuildingSurface facade = BuildingSurface.Plain, BuildingSurface roof = BuildingSurface.Plain) =>
                mesh.AddBox(new Vector3(x * span, bottom + tall * .5f, z * span),
                    new Vector3(width * span, tall, depth * span), wall, top, wallSurface: facade, topSurface: roof);

            void Yard(float left, float back, float right, float front, float y, Color32 color) =>
                mesh.AddFlatQuad(left * span, back * span, right * span, front * span, y, color);

            void Hall(float x, float z, float w, float d, float h, Color32 wall, Color32 roof, int bays, bool pitched = false)
            {
                float top = h * height + .06f;
                float front = z + d * .5f;
                bool brick = wall.Equals(FactoryBrick);
                Color32 lowerWall = Darken(wall, 0.75f);
                float centerX = x * span, centerZ = z * span;
                Vector3 west = Vector3.left * (w * span * 0.5f), east = -west;
                Vector3 south = Vector3.back * (d * span * 0.5f), north = -south;
                var foot = new Vector3(centerX, 0.06f, centerZ);
                Vector3 rise = Vector3.up * (h * height);
                BuildingSurface surface = brick ? BuildingSurface.Masonry : BuildingSurface.Panel;
                Wall(west + north, east + north, Vector3.forward);
                Wall(east + south, west + south, Vector3.back);
                Wall(east + north, east + south, Vector3.right);
                Wall(west + south, west + north, Vector3.left);

                void Wall(Vector3 a, Vector3 b, Vector3 outward)
                {
                    mesh.AddQuadColors(foot + a, foot + b, foot + b + rise, foot + a + rise,
                        lowerWall, lowerWall, wall, wall, outward, surface);
                }
                if (pitched)
                {
                    mesh.AddGableRoof(new Vector3(x * span, top, z * span), w * span, d * span, height * .22f, .12f, roof, wall);
                    Box(x, z, top + height * .22f - .025f, w + .019f, .018f, .08f, roof, roof);
                }
                else
                    Box(x, z, top - .03f, w + .019f, d + .016f, .16f, roof, roof, roof: BuildingSurface.Roof);

                Box(x, front + .003f, .070f, w, .010f, height * .11f, FactoryDark, FactoryConcrete);
                Box(x, front + .010f, top - .13f, w + .015f, .029f, .14f, FactoryDark, roof);
                if (!detail) return;

                float windowY = .06f + h * height * .68f;
                float windowH = Mathf.Clamp(h * height * .13f, .33f, .86f);
                float jamb = Mathf.Max(.006f, .055f / span);
                for (int i = 0; i <= bays; i++)
                    Box(x + (i / (float)bays - .5f) * w * .9f, front + .006f, .19f, jamb, .017f,
                        h * height - .25f, Darken(wall, .70f), FactorySteel);
                for (int i = 0; i < bays; i++)
                {
                    float bx = x + (i + .50f - bays * .5f) * w * .89f / bays;
                    float pane = w * .69f / bays;
                    Color32 glass = i % 3 == 0 ? FactoryGlass : Darken(FactoryGlass, .82f);
                    Box(bx, front + .004f, windowY, pane, .006f, windowH, glass, glass, BuildingSurface.Glazing);
                    Box(bx, front + .012f, windowY - .055f, pane + .006f, .023f, .07f, FactoryDark, FactorySteel);
                    Box(bx, front + .015f, windowY + windowH * .52f, pane + .006f, .023f, .046f, FactoryDark, FactoryRoof);
                    Box(bx, front + .010f, windowY, jamb * .52f, .012f, windowH, FactoryDark, FactoryDark);
                }

                for (int side = -1; side <= 1; side += 2)
                {
                    for (int i = 1; i < 5; i++)
                    {
                        float pierZ = z + (i * .2f - .5f) * d;
                        Box(x + side * (w * .5f + .004f), pierZ, .15f, .014f, jamb,
                            h * height - .20f, Darken(wall, .71f), FactorySteel);
                    }
                    Box(x + side * (w * .5f + .006f), z, top * .54f, .012f, d * .58f, windowH * .7f,
                        FactoryGlass, FactoryDark, BuildingSurface.Glazing);
                }
            }

            void Office(float x, float z, float w, float d, float h, Color32 wall)
            {
                float front = z + d * .5f;
                float high = height * h;
                float inset = Mathf.Min(.032f, .25f / span);
                float trim = Mathf.Max(.004f, .085f / span);
                float lintel = .06f + high * .75f, sill = .06f + high * .35f;
                Box(x, z - inset * .5f, .06f, w, d - inset, high, wall, wall, BuildingSurface.Masonry);
                Box(x, front - inset * .5f, .06f, w, inset, sill - .06f, FactoryDark, FactoryConcrete);
                Box(x, front - inset * .5f, lintel, w, inset, high + .06f - lintel, wall, FactoryConcrete);
                Box(x, z, high + .045f, w + .012f, d + .017f, .15f, FactoryDark, FactoryRoof, roof: BuildingSurface.Roof);
                Box(x, front - inset + .004f, sill, w * .98f, .006f, lintel - sill,
                    FactoryGlass, FactoryDark, BuildingSurface.Glazing);
                if (!detail) return;
                for (int i = -2; i <= 2; i++)
                    Box(x + i * w * .24f, front - inset * .33f, sill, trim, inset * .64f, lintel - sill,
                        FactoryDark, FactorySteel);
                Box(x, front - .005f, sill - .03f, w, .027f, .06f, FactoryDark, FactorySteel);
                Box(x + w * .27f, front + .005f, .08f, w * .22f, .010f, high * .47f,
                    Darken(FactoryGlass, .79f), FactoryDark, BuildingSurface.Glazing);
                Box(x + w * .27f, front + .033f, high * .53f, w * .36f, .073f, .11f, FactoryDark, FactorySteel);
                Vent(x - w * .25f, z - d * .19f, h, w * .26f, d * .28f);
            }

            void Loading(float x, float front, float w, int doors, float platform)
            {
                float sill = .07f + platform * span;
                float projection = Mathf.Clamp(.027f * span, .18f, .40f) / span;
                float jamb = Mathf.Clamp(.012f * span, .11f, .23f) / span;
                float doorHeight = height * .32f;
                float canopyBottom = sill + doorHeight + .18f;
                float canopyDepth = Mathf.Min(.075f, 2.35f / span);
                Box(x, front + canopyDepth * .48f, canopyBottom, w + .032f, canopyDepth, .17f,
                    FactoryDark, FactoryRoof, roof: BuildingSurface.Roof);
                if (platform >= .035f)
                    Box(x, front + .023f, .045f, w, .056f, sill - .045f, FactoryDark, FactoryConcrete);
                for (int i = 0; i < doors; i++)
                {
                    float bx = x + (i + .5f - doors * .5f) * w / doors;
                    float bw = w * .70f / doors;
                    Box(bx, front + .009f, sill, bw, .012f, doorHeight, Darken(FactorySteel, .72f), FactorySteel);
                    Box(bx, front + projection * .48f, sill + doorHeight, bw + jamb * 2f, projection, .14f,
                        FactoryDark, FactorySteel);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float post = bx + side * (bw * .50f + jamb * .47f);
                        Box(post, front + projection * .48f, sill, jamb, projection, doorHeight,
                            FactoryDark, FactorySteel);
                        if (!detail) continue;
                        Box(post, front + .047f, Mathf.Max(.055f, sill - .41f), jamb * .75f, .009f,
                            .28f, FactoryDark, FactoryDark);
                        Yard(post - .002f, front + .058f, post + .002f, .464f, .067f, FactoryPaint);
                    }
                    if (!detail) continue;
                    for (int slat = 1; slat < 6; slat++)
                        Box(bx, front + .017f, sill + doorHeight * slat / 6f,
                            bw * .96f, .003f, .027f, FactoryRoof, FactorySteel);
                }
            }

            void Canopy(float x, float z, float w, float d, float h, Color32 roof)
            {
                Box(x, z, height * h, w, d, .18f, FactoryRoof, roof, roof: BuildingSurface.Roof);
                for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                {
                    float px = x + i * w * .44f, pz = z + j * d * .40f;
                    Box(px, pz, .06f, .013f, .014f, h * height, FactorySteel, FactorySteel);
                    if (detail) Box(px, pz, .055f, .026f, .026f, .27f, FactoryConcrete, FactoryConcrete);
                }
            }

            void Vent(float x, float z, float h, float w, float d)
            {
                float y = h * height + .18f;
                Box(x, z, y, w, d, .38f, FactorySteel, FactoryWhite);
                if (!detail) return;
                for (int i = -1; i <= 1; i++)
                    Box(x + i * w * .26f, z, y + .385f, w * .14f, d * .82f, .034f, FactoryRoof, FactoryDark);
            }

            void Skylight(float x, float z, float w, float d, float h)
            {
                float curb = height * h + .18f;
                float ridge = curb + Mathf.Clamp(d * span * .28f, .12f, .39f);
                float back = (z - d * .5f) * span, front = (z + d * .5f) * span;
                float left = (x - w * .5f) * span, right = (x + w * .5f) * span;
                float middle = z * span;
                Box(x, z, curb - .055f, w + .006f, d + .008f, .07f, FactoryDark, FactorySteel);
                for (int side = -1; side <= 1; side += 2)
                {
                    float edge = side < 0 ? back : front;
                    mesh.AddQuad(new Vector3(left, curb, edge), new Vector3(right, curb, edge),
                        new Vector3(right, ridge, middle), new Vector3(left, ridge, middle), Vector3.up,
                        side < 0 ? FactoryGlass : Darken(FactoryGlass, .79f), BuildingSurface.Glazing);
                    float edgeX = side < 0 ? left : right;
                    mesh.AddTriangle(new Vector3(edgeX, curb, back), new Vector3(edgeX, curb, front),
                        new Vector3(edgeX, ridge, middle), Vector3.right * side, FactorySteel);
                    if (!detail) continue;
                    for (int i = 1; i <= 3; i++)
                    {
                        float frame = Mathf.Lerp(left, right, i * .25f);
                        mesh.AddQuad(new Vector3(frame - .025f, curb + .012f, edge),
                            new Vector3(frame + .025f, curb + .012f, edge), new Vector3(frame + .025f, ridge + .012f, middle),
                            new Vector3(frame - .025f, ridge + .012f, middle), Vector3.up, FactoryDark);
                    }
                }
            }

            void Tank(float x, float z, float r, float h, Color32 shell)
            {
                var foot = new Vector3(x * span, .055f, z * span);
                float radius = r * span, top = h * height;
                int sides = detail ? 16 : 7;
                mesh.AddCylinder(foot, radius * 1.11f, radius * 1.11f, .16f, sides, FactoryConcrete, true, FactoryConcrete);
                mesh.AddCylinder(foot + Vector3.up * .14f, radius, radius, top, sides, Darken(shell, .84f), shell, false, shell);
                mesh.AddCylinder(foot + Vector3.up * (top + .14f), radius, radius * .67f, .22f, sides,
                    shell, true, FactoryWhite);
                if (!detail) return;
                for (int i = 1; i <= 2; i++)
                    mesh.AddCylinder(foot + Vector3.up * (top * i / 3f), radius * 1.015f, radius * 1.015f, .05f,
                        sides, Darken(shell, .89f), false, shell);
                float front = z + r;
                for (int side = -1; side <= 1; side += 2)
                    Box(x + side * .012f, front, .14f, .005f, .009f, top, FactorySteel, FactorySteel);
                float left = (x - .0135f) * span, right = (x + .0135f) * span;
                float outZ = (front + .006f) * span, innerZ = (front + .002f) * span;
                for (float rung = .33f; rung < top; rung += .34f)
                {
                    float y = rung + .055f;
                    var outLeft = new Vector3(left, y, outZ);
                    var outRight = new Vector3(right, y, outZ);
                    mesh.AddQuad(new Vector3(left, rung, outZ), new Vector3(right, rung, outZ), outRight, outLeft,
                        Vector3.forward, FactorySteel);
                    mesh.AddQuad(outLeft, outRight, new Vector3(right, y, innerZ), new Vector3(left, y, innerZ),
                        Vector3.up, FactorySteel);
                }
            }

            void Stack(Vector3 stack, float r)
            {
                var foot = new Vector3(stack.x * span, .06f, stack.z * span);
                float radius = r * span, tall = stack.y * height;
                int sides = detail ? 12 : 6;
                mesh.AddCylinder(foot, radius, radius * .72f, tall, sides, FactoryBrick, true, FactoryDark);
                mesh.AddCylinder(foot + Vector3.up * (tall - .55f), radius * .79f, radius * .79f, .30f,
                    sides, FactoryWhite, false, FactoryWhite);
                mesh.AddCylinder(foot + Vector3.up * (tall - .13f), radius * .83f, radius * .83f, .16f,
                    sides, FactoryDark, true, FactoryDark);
            }

            void Pipe(float x0, float z0, float x1, float z1, float h)
            {
                float y = h * height + .06f;
                float thickness = Mathf.Clamp(.018f * span, .12f, .24f);
                float unit = thickness / span;
                Box((x0 + x1) * .5f, (z0 + z1) * .5f, y, Mathf.Abs(x1 - x0) + unit,
                    Mathf.Abs(z1 - z0) + unit, thickness, FactorySteel, FactoryWhite);
                if (!detail) return;
                Box(x0, z0, .08f, unit, unit, y, FactorySteel, FactorySteel);
                Box(x1, z1, .08f, unit, unit, y, FactorySteel, FactorySteel);
                Box(x0, z0, y - .035f, unit * 1.43f, unit * 1.43f, thickness + .07f, FactoryRoof, FactorySteel);
                Box(x1, z1, y - .035f, unit * 1.43f, unit * 1.43f, thickness + .07f, FactoryRoof, FactorySteel);
            }

            void Pallets(float x, float z, int count, Color32 color)
            {
                if (!detail) return;
                for (int i = 0; i < count; i++)
                {
                    float px = x + (i - (count - 1) * .5f) * .065f;
                    Box(px, z, .07f, .055f, .092f, .14f, FactoryBrick, FactoryConcrete);
                    Box(px, z, .21f, .051f, .086f, .34f + i * .11f, Darken(color, .9f), color);
                    for (int band = -1; band <= 1; band += 2)
                        Box(px + band * .015f, z, .21f, .005f, .089f, .36f + i * .11f, FactoryDark, FactorySteel);
                }
            }

            void Parking(float x, float z, float w, int spaces)
            {
                if (!detail) return;
                for (int i = 0; i <= spaces; i++)
                {
                    float line = x + (i / (float)spaces - .5f) * w;
                    Yard(line, z - .075f, line + .005f, z + .075f, .069f, FactoryWhite);
                }
            }

            void FrontEdge()
            {
                Yard(-.46f, .467f, -.34f, .48f, .063f, FactoryPaint);
                Yard(.34f, .467f, .46f, .48f, .063f, FactoryPaint);
                for (int side = -1; side <= 1; side += 2)
                for (int post = 0; post < 3; post++)
                {
                    float z = -.38f + post * .17f;
                    Box(side * .457f, z, .054f, .006f, .009f, .72f, FactorySteel, FactorySteel);
                    if (post < 2)
                        Box(side * .457f, z + .085f, .54f, .004f, .17f, .045f, FactorySteel, FactorySteel);
                }
            }
        }
    }
}
