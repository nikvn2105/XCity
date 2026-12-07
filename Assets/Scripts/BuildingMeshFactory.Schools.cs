using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static (Color32 Wall, Color32 Roof, Color32 Trim) SchoolPalette(BuildingModel model) => model switch
        {
            BuildingModel.Preschool => (new Color32(216, 199, 160, 255), new Color32(147, 81, 62, 255), new Color32(86, 116, 112, 255)),
            BuildingModel.PrimarySchool => (new Color32(209, 198, 168, 255), new Color32(74, 94, 94, 255), new Color32(152, 92, 69, 255)),
            BuildingModel.HighSchool => (new Color32(170, 129, 108, 255), new Color32(94, 100, 103, 255), new Color32(207, 199, 183, 255)),
            _ => (new Color32(202, 198, 182, 255), new Color32(76, 88, 96, 255), new Color32(134, 99, 81, 255))
        };

        internal static void BuildSchoolCampus(MeshBuilder mesh, BuildingVisual cell, Vector3 origin, int facing,
            float width, float depth, bool detailed)
        {
            mesh.SetFrame(origin + Vector3.up * BuildingVisual.BaseHeight, facing);
            var (wall, roof, trim) = SchoolPalette(cell.Model);
            float h = cell.Height;
            bool compact = width < 5f;
            mesh.AddFlatQuad(-width * .49f, -depth * .49f, width * .49f, depth * .49f, .018f, LotGrass);
            mesh.AddFlatQuad(-width * .43f, -depth * .43f, width * .43f, depth * .43f, .029f, LotPaving);
            mesh.AddFlatQuad(-.56f, depth * .30f, .56f, depth * .5f, .033f, ConcreteLight);
            mesh.AddFlatQuad(-.056f, depth * .395f, .056f, depth * .5f, .035f, new Color32(172, 150, 106, 255));

            if (cell.Model == BuildingModel.Preschool)
            {
                SchoolBlock(mesh, 0, -depth * .15f, width * .69f, depth * .45f, h * .62f, 1, wall, roof, trim, detailed, pitched: true);
                mesh.AddGableRoof(new Vector3(0, h * .62f + .04f, -depth * .15f), width * .69f, depth * .45f,
                    h * .26f, .05f, roof, wall);
                mesh.AddFlatQuad(-width * .4f, depth * .13f, width * .4f, depth * .42f, .037f, trim);
                if (detailed)
                {
                    mesh.AddBox(new Vector3(-.76f, .21f, .88f), new Vector3(.68f, .37f, .48f), roof, wall);
                    mesh.AddGableRoof(new Vector3(-.76f, .40f, .88f), .68f, .48f, .18f, .04f, wall, roof);
                    for (int i = 0; i < 3; i++)
                        mesh.AddCylinder(new Vector3(.36f + i * .25f, .04f, .91f), .09f, .09f,
                            .12f + i * .11f, 7, wall, true, wall);
                }
            }
            else if (compact)
            {
                SchoolBlock(mesh, 0, -depth * .15f, width * .77f, depth * .49f, h * .82f,
                    cell.Model == BuildingModel.PrimarySchool ? 2 : 3, wall, roof, trim, detailed);
                SchoolCourt(mesh, 0, depth * .28f, width * .64f, depth * .25f, trim, detailed);
            }
            else if (cell.Model == BuildingModel.PrimarySchool)
            {
                SchoolBlock(mesh, 0, -depth * .26f, width * .82f, depth * .30f, h * .81f, 2, wall, roof, trim, detailed);
                SchoolBlock(mesh, -width * .29f, depth * .07f, width * .23f, depth * .29f, h * .55f, 1, wall, roof, trim, detailed);
                SchoolCoveredWalk(mesh, -width * .29f, -depth * .09f, width * .14f, depth * .13f, trim, detailed);
                SchoolCourt(mesh, width * .12f, depth * .16f, width * .47f, depth * .39f, trim, detailed);
            }
            else if (cell.Model == BuildingModel.HighSchool)
            {
                SchoolBlock(mesh, -width * .19f, -depth * .24f, width * .47f, depth * .37f, h * .89f, 3, wall, roof, trim, detailed);
                SchoolBlock(mesh, width * .27f, -depth * .22f, width * .29f, depth * .41f, h * .63f, 2, wall, roof, trim, detailed);
                SchoolCoveredWalk(mesh, width * .057f, -depth * .19f, width * .16f, depth * .11f, trim, detailed);
                SchoolCourt(mesh, width * .14f, depth * .18f, width * .56f, depth * .36f,
                    new Color32(85, 112, 94, 255), detailed);
            }
            else
            {
                SchoolBlock(mesh, -width * .26f, -depth * .13f, width * .27f, depth * .53f, h * .9f, 4, wall, roof, trim, detailed);
                SchoolBlock(mesh, width * .26f, -depth * .20f, width * .29f, depth * .39f, h * .72f, 3, wall, roof, trim, detailed);
                SchoolBlock(mesh, 0, -depth * .29f, width * .19f, depth * .24f, h * .59f, 2, trim, roof, wall, detailed);
                SchoolCoveredWalk(mesh, -width * .147f, -depth * .245f, width * .13f, depth * .10f, trim, detailed);
                SchoolCoveredWalk(mesh, width * .105f, -depth * .24f, width * .13f, depth * .10f, trim, detailed);
                mesh.AddCylinder(new Vector3(0f, .043f, depth * .06f), .82f, .78f, .18f,
                    detailed ? 12 : 6, ConcreteLight, true, ConcreteLight);
                mesh.AddCylinder(new Vector3(0f, .22f, depth * .06f), .68f, .68f, .01f,
                    detailed ? 12 : 6, new Color32(79, 113, 121, 255), true, new Color32(91, 126, 133, 255));
                SchoolCourt(mesh, width * .235f, depth * .22f, width * .34f, depth * .29f, CampusGreen, detailed);
            }

            if (cell.Model != BuildingModel.Preschool && !compact)
            {
                SchoolFrontage(mesh, width, depth, trim, detailed);
            }
            else if (detailed)
            {
                SchoolTree(mesh, -width * .37f, depth * .35f);
                SchoolTree(mesh, width * .37f, depth * .35f);
                mesh.AddBox(new Vector3(-.86f, .28f, depth * .435f), new Vector3(.28f, .50f, .28f), CampusStone, CampusStone);
                mesh.AddBox(new Vector3(-.86f, .68f, depth * .435f), new Vector3(.24f, .39f, .17f), CampusMetal, trim);
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * width * .405f;
                    if (width > 5f) SchoolYardLamp(mesh, x, depth * .40f);
                    mesh.AddBox(new Vector3(x, .14f, -depth * .40f),
                        new Vector3(width * .14f, .18f, depth * .09f), CampusStone, CampusGreen);
                }
            }
            mesh.SetFrame(Vector3.zero, 0);
        }

        private static void SchoolFrontage(MeshBuilder mesh, float width, float depth, Color32 trim, bool detailed)
        {
            float front = depth * .5f;
            const float opening = .84f;
            float fenceZ = front - .19f;
            var gateRed = new Color32(173, 66, 50, 255);
            for (int side = -1; side <= 1; side += 2)
            {
                float outer = side * (width * .5f - .14f);
                float inner = side * opening;
                float span = Mathf.Abs(inner - outer);
                float middle = (inner + outer) * .5f;
                mesh.AddSimpleBox(new Vector3(middle, .095f, fenceZ),
                    new Vector3(span, .19f, .15f), CampusStone, CampusStone);
                mesh.AddSimpleBox(new Vector3(middle, .49f, fenceZ),
                    new Vector3(span, .041f, .055f), CampusMetal, CampusMetal);
                mesh.AddSimpleBox(new Vector3(inner, .33f, fenceZ),
                    new Vector3(.19f, .66f, .24f), CampusStone, ConcreteLight);
                if (detailed)
                {
                    int bars = Mathf.CeilToInt(span / .26f);
                    for (int i = 1; i <= bars; i++)
                    {
                        float x = Mathf.Lerp(inner, outer, i / (bars + 1f));
                        mesh.AddSimpleBox(new Vector3(x, .34f, fenceZ), new Vector3(.032f, .32f, .041f), CampusMetal, CampusMetal);
                    }
                }
            }

            float guardX = -width * .36f;
            float guardZ = front - .78f;
            var guard = new Vector3(guardX, .475f, guardZ);
            var cabin = new Vector3(.83f, .86f, .78f);
            mesh.AddBox(guard, cabin, ConcreteLight, trim, wallSurface: BuildingSurface.Masonry);
            mesh.AddBox(guard + Vector3.up * .47f, new Vector3(.99f, .09f, .91f), CampusMetal, trim,
                topSurface: BuildingSurface.Roof);
            mesh.AddFacadeRect(guard, cabin, 0, -.29f, .29f, .44f, .76f, WindowGlass, BuildingSurface.Glazing);
            mesh.AddFacadeRect(guard, cabin, 3, -.27f, .27f, .44f, .76f, WindowGlass, BuildingSurface.Glazing);

            // Keep the existing center entrance and its approach clear. The flag and
            // student bicycle canopy sit on either side of the entrance path.
            float flagX = -opening - .52f;
            float flagZ = front - .92f;
            mesh.AddCylinder(new Vector3(flagX, .04f, flagZ), .20f, .17f, .16f, 6, CampusStone, true, ConcreteLight);
            mesh.AddCylinder(new Vector3(flagX, .19f, flagZ), .021f, .015f, 1.64f, 5, CampusMetal, true, CampusMetal);
            mesh.AddQuad(new Vector3(flagX, 1.78f, flagZ), new Vector3(flagX + .54f, 1.78f, flagZ - .05f),
                new Vector3(flagX + .54f, 1.47f, flagZ - .05f), new Vector3(flagX, 1.47f, flagZ),
                Vector3.forward, gateRed);
            mesh.AddQuad(new Vector3(flagX, 1.47f, flagZ), new Vector3(flagX + .54f, 1.47f, flagZ - .05f),
                new Vector3(flagX + .54f, 1.78f, flagZ - .05f), new Vector3(flagX, 1.78f, flagZ),
                Vector3.back, gateRed);
            if (!detailed) return;

            var star = new Color32(242, 203, 74, 255);
            var emblem = new Vector3(flagX + .27f, 1.625f, flagZ - .025f);
            for (int i = 0; i < 10; i++)
            {
                var a = FlagPoint(i);
                var b = FlagPoint(i + 1);
                var depthOffset = new Vector3(0, 0, .003f);
                mesh.AddTriangle(emblem + depthOffset, a + depthOffset, b + depthOffset, Vector3.forward, star);
                mesh.AddTriangle(emblem - depthOffset, b - depthOffset, a - depthOffset, Vector3.back, star);
            }

            Vector3 FlagPoint(int i)
            {
                float angle = Mathf.PI * .5f + i * Mathf.PI / 5f;
                float r = (i & 1) == 0 ? .092f : .038f;
                float x = Mathf.Cos(angle) * r;
                return emblem + new Vector3(x, Mathf.Sin(angle) * r, -x * .05f / .54f);
            }

            float rackX = width * .31f;
            float rackWidth = width * .26f;
            float rackZ = front - .71f;
            SchoolCoveredWalk(mesh, rackX, rackZ, rackWidth, .58f, trim, detailed);
            for (int side = -1; side <= 1; side += 2)
                mesh.AddSimpleBox(new Vector3(rackX + side * rackWidth * .39f, .41f, rackZ - .23f),
                    new Vector3(.085f, .82f, .09f), CampusMetal, CampusMetal);
            for (int bay = 0; bay < 4; bay++)
            {
                float x = rackX + rackWidth * ((bay + .5f) / 4f - .5f);
                mesh.AddSimpleBox(new Vector3(x, .10f, rackZ - .03f),
                    new Vector3(.043f, .16f, .28f), CampusMetal, CampusMetal);
            }
            SchoolLayeredTree(mesh, -width * .405f, depth * .12f);
            SchoolLayeredTree(mesh, width * .408f, -depth * .11f);
            SchoolYardLamp(mesh, width * .45f, depth * .30f);
            AddPublicPlanter(mesh, -width * .44f, -depth * .35f, .52f, .56f);
            AddPublicPlanter(mesh, width * .44f, depth * .085f, .52f, .56f);
        }

        internal static void BuildSchoolWing(MeshBuilder mesh, BuildingVisual cell, Vector3 origin, int schoolFacing,
            float width, float depth, bool detailed)
        {
            mesh.SetFrame(origin + Vector3.up * BuildingVisual.BaseHeight, schoolFacing);
            var (wall, roof, trim) = SchoolPalette(cell.Model);
            float height = cell.Height * (cell.Model == BuildingModel.Preschool ? .58f : .65f);
            mesh.AddFlatQuad(-width * .49f, -depth * .49f, width * .49f, depth * .49f, .022f, LotPaving);
            SchoolBlock(mesh, 0, -depth * .09f, width * .81f, depth * .68f, height,
                cell.Model == BuildingModel.Preschool ? 1 : 2, wall, roof, trim, detailed, pitched: cell.Model == BuildingModel.Preschool);
            if (cell.Model == BuildingModel.Preschool)
                mesh.AddGableRoof(new Vector3(0, height + .04f, -depth * .09f), width * .81f, depth * .68f,
                    .44f, .065f, roof, wall);
            if (detailed) SchoolTree(mesh, width * .33f, depth * .35f);
            mesh.SetFrame(Vector3.zero, 0);
        }

        private static readonly Color32 CampusStone = new Color32(121, 118, 113, 255);
        private static readonly Color32 CampusMetal = new Color32(43, 47, 54, 255);
        private static readonly Color32 CampusGreen = new Color32(77, 96, 66, 255);

        private static void SchoolBlock(MeshBuilder mesh, float x, float z, float w, float d, float h, int floors,
            Color32 wall, Color32 roof, Color32 trim, bool detailed, bool pitched = false)
        {
            const float baseY = .04f;
            float front = z + d * .5f;
            int bays = Mathf.Clamp(Mathf.RoundToInt(w / 2.2f), 1, detailed ? 6 : 3);
            AddPublicFacade(mesh, new Vector3(x, baseY, z), w, d, h, floors, bays, wall, roof, trim, detailed, entrance: true);
            float canopyWidth = Mathf.Min(w * .68f, 2.35f);
            float canopyDepth = Mathf.Min(.72f, d * .30f);
            float entryX = x + (bays / 2 + .5f - bays * .5f) * w / bays;
            AddPublicCanopy(mesh, entryX, front, baseY, h / floors * .93f, canopyWidth, canopyDepth, trim, detailed);
            if (!pitched && floors > 1 && w >= 2.1f)
            {
                SchoolGallery(mesh, x, front, w, h, floors, trim, detailed);
                if (detailed)
                    AddPublicSign(mesh, entryX, front + canopyDepth, baseY + h / floors * .93f + .028f,
                        canopyWidth * .76f, trim);
            }

            if (pitched)
            {
                if (detailed)
                {
                    mesh.AddSimpleBox(new Vector3(x, h + .015f, front + .055f),
                        new Vector3(w + .12f, .037f, .073f), roof, roof);
                    mesh.AddSimpleBox(new Vector3(x, h + .015f, z - d * .5f - .055f),
                        new Vector3(w + .12f, .037f, .073f), roof, roof);
                }
                return;
            }
            AddPublicRoofEdge(mesh, x, baseY + h, z, w, d, roof);
            if (detailed && w >= 1.9f)
            {
                float serviceX = x + w * .18f;
                mesh.AddBox(new Vector3(serviceX, baseY + h + .16f, z - d * .19f),
                    new Vector3(w * .23f, .32f, d * .22f), wall, roof, wallSurface: BuildingSurface.Panel,
                    topSurface: BuildingSurface.Roof);
                if (d >= 1.04f)
                    AddRoofPlant(mesh, new Vector3(x - w * .19f, baseY + h, z + d * .08f), CampusMetal);
                if (floors > 1 && w > 3.0f && d > 1.8f)
                {
                    var tank = new Vector3(x - w * .29f, baseY + h, z - d * .30f);
                    mesh.AddSimpleBox(tank + Vector3.up * .035f, new Vector3(.24f, .07f, .23f), CampusMetal, CampusMetal);
                    mesh.AddCylinder(tank + Vector3.up * .07f, .12f, .125f, .17f, 7,
                        CampusMetal, BrushedAluminium, true, BrushedAluminium);
                }
            }
        }

        private static void SchoolGallery(MeshBuilder mesh, float x, float front, float w, float h, int floors,
            Color32 shade, bool detailed)
        {
            float storey = h / floors;
            float galleryDepth = .43f;
            float edge = front + galleryDepth;
            for (int level = 1; level < floors; level++)
            {
                float y = .04f + storey * level;
                mesh.AddBox(new Vector3(x, y, front + galleryDepth * .46f),
                    new Vector3(w, .086f, galleryDepth), CampusStone, shade, bottom: true);
                mesh.AddSimpleBox(new Vector3(x, y + .24f, edge - .025f),
                    new Vector3(w, .052f, .066f), CampusMetal, CampusMetal);
                if (!detailed) continue;
                int posts = Mathf.Clamp(Mathf.RoundToInt(w / .90f), 2, 9);
                for (int i = 0; i <= posts; i++)
                {
                    float post = x + w * (i / (float)posts - .5f) * .975f;
                    mesh.AddSimpleBox(new Vector3(post, y + .124f, edge - .024f),
                        new Vector3(.043f, .23f, .058f), CampusMetal, CampusMetal);
                }
            }
        }

        // Compact front-wall bands surround the glass. The structural core stops behind the door
        // and window planes, leaving the shaded heads and jambs as real geometry.
        private static void AddPublicFacade(MeshBuilder mesh, Vector3 foot, float width, float depth, float height,
            int floors, int bays, Color32 wall, Color32 roof, Color32 trim, bool detailed, bool entrance = false)
        {
            float front = foot.z + depth * .5f;
            float back = foot.z - depth * .5f;
            float recess = Mathf.Min(.26f, depth * .14f);
            float inset = front - recess;
            float left = foot.x - width * .5f;
            float right = left + width;
            float toRoof = foot.y + height;
            Color32 plinth = Darken(wall, .65f);
            mesh.AddBox(new Vector3(foot.x, foot.y + height * .5f, (back + inset) * .5f),
                new Vector3(width, height, inset - back), wall, roof, wallSurface: BuildingSurface.Masonry,
                topSurface: BuildingSurface.Roof);
            mesh.AddQuad(new Vector3(left, foot.y, inset), new Vector3(left, foot.y, front),
                new Vector3(left, toRoof, front), new Vector3(left, toRoof, inset), Vector3.left, wall, BuildingSurface.Masonry);
            mesh.AddQuad(new Vector3(right, foot.y, front), new Vector3(right, foot.y, inset),
                new Vector3(right, toRoof, inset), new Vector3(right, toRoof, front), Vector3.right, wall, BuildingSurface.Masonry);
            mesh.AddQuad(new Vector3(left, toRoof, inset), new Vector3(right, toRoof, inset),
                new Vector3(right, toRoof, front), new Vector3(left, toRoof, front), Vector3.up, roof, BuildingSurface.Roof);

            float storey = height / floors;
            float step = width / bays;
            float pier = Mathf.Min(.33f, step * .18f);
            int entranceBay = bays / 2;
            for (int floor = 0; floor < floors; floor++)
            {
                float lower = foot.y + floor * storey;
                float top = lower + storey;
                float openingTop = top - storey * .16f;
                Front(left, right, openingTop, top, front, floor == 0 ? wall : trim, BuildingSurface.Masonry);
                for (int bay = 0; bay < bays; bay++)
                {
                    float edge = left + step * bay;
                    float from = edge + pier * .5f;
                    float to = edge + step - pier * .5f;
                    bool door = entrance && floor == 0 && bay == entranceBay;
                    float sill = lower + storey * (door ? .09f : .33f);
                    Color32 glass = ((bay + floor * 2) % 4) switch
                    {
                        1 => new Color32(77, 99, 107, 255),
                        2 => new Color32(106, 121, 123, 255),
                        _ => new Color32(69, 87, 96, 255)
                    };
                    Front(edge, edge + pier * .5f, lower, openingTop, front, wall, BuildingSurface.Masonry);
                    Front(to, edge + step, lower, openingTop, front, wall, BuildingSurface.Masonry);
                    Front(from, to, lower, sill, front, floor == 0 ? plinth : wall, BuildingSurface.Masonry);
                    const float glassOffset = .012f;
                    Front(from, to, sill, openingTop, inset + glassOffset, glass, BuildingSurface.Glazing);
                    mesh.AddQuad(new Vector3(from, sill, inset), new Vector3(from, sill, front),
                        new Vector3(from, openingTop, front), new Vector3(from, openingTop, inset), Vector3.right, CampusStone);
                    mesh.AddQuad(new Vector3(to, sill, front), new Vector3(to, sill, inset),
                        new Vector3(to, openingTop, inset), new Vector3(to, openingTop, front), Vector3.left, CampusStone);
                    mesh.AddQuad(new Vector3(from, openingTop, inset), new Vector3(from, openingTop, front),
                        new Vector3(to, openingTop, front), new Vector3(to, openingTop, inset), Vector3.down, Darken(wall, .51f));
                    mesh.AddFlatQuad(from, inset, to, front + .035f, sill, CampusStone);
                    if (!detailed) continue;
                    float centre = (from + to) * .5f;
                    mesh.AddSimpleBox(new Vector3(centre, (sill + openingTop) * .5f, inset + .04f),
                        new Vector3(.045f, openingTop - sill, .052f), CampusMetal, CampusMetal);
                    mesh.AddSimpleBox(new Vector3(centre, Mathf.Lerp(sill, openingTop, .70f), inset + .041f),
                        new Vector3(to - from, .025f, .053f), CampusMetal, CampusMetal);
                }
                if (!detailed) continue;
                for (int side = 1; side <= 3; side++)
                {
                    float run = side == 1 ? width : depth - recess;
                    SideWindows(side, run, lower + storey * .35f, openingTop);
                }
            }

            void Front(float x0, float x1, float y0, float y1, float z, Color32 color, BuildingSurface surface)
            {
                mesh.AddQuad(new Vector3(x0, y0, z), new Vector3(x1, y0, z),
                    new Vector3(x1, y1, z), new Vector3(x0, y1, z), Vector3.forward, color, surface);
            }

            void SideWindows(int side, float run, float y0, float y1)
            {
                int repeats = Mathf.Clamp(Mathf.RoundToInt(run / 3f), 1, 3);
                float spacing = run / repeats;
                var body = new Vector3(foot.x, foot.y + height * .5f, (back + inset) * .5f);
                var bodySize = new Vector3(width, height, inset - back);
                for (int i = 0; i < repeats; i++)
                {
                    float at = (i + .5f) * spacing - run * .5f;
                    mesh.AddFacadeRect(body, bodySize, side, at - spacing * .31f, at + spacing * .31f,
                        y0, y1, CampusMetal);
                    mesh.AddFacadeRect(body, bodySize + new Vector3(.006f, 0f, .006f), side,
                        at - spacing * .28f, at + spacing * .28f, y0 + .030f, y1 - .030f, WindowGlass, BuildingSurface.Glazing);
                }
            }
        }

        private static void AddPublicRoofEdge(MeshBuilder mesh, float x, float y, float z, float width, float depth, Color32 roof)
        {
            var coping = Darken(roof, .82f);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                mesh.AddBox(new Vector3(x, y + .066f, z + sign * (depth * .5f - .025f)),
                    new Vector3(width + .05f, .145f, .090f), coping, roof, topSurface: BuildingSurface.Roof);
                mesh.AddBox(new Vector3(x + sign * (width * .5f - .023f), y + .066f, z),
                    new Vector3(.09f, .145f, Mathf.Max(.06f, depth - .02f)), coping, roof, topSurface: BuildingSurface.Roof);
            }
        }

        private static void AddPublicCanopy(MeshBuilder mesh, float x, float facade, float floor, float height, float width,
            float depth, Color32 accent, bool detailed)
        {
            float centre = facade + depth * .5f - .035f;
            float top = floor + height;
            mesh.AddBox(new Vector3(x, top, centre), new Vector3(width, .115f, depth + .075f),
                CampusMetal, accent, bottom: true, topSurface: BuildingSurface.Roof);
            mesh.AddBox(new Vector3(x, floor + .035f, centre), new Vector3(width * .92f, .065f, depth + .045f), CampusStone, ConcreteLight);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float edge = x + sign * width * .42f;
                mesh.AddSimpleBox(new Vector3(edge, floor + height * .5f, facade + depth * .89f),
                    new Vector3(.075f, height, .075f), CampusMetal, CampusMetal);
            }
            if (detailed)
                mesh.AddSimpleBox(new Vector3(x, top - .064f, centre + depth * .26f),
                    new Vector3(width * .52f, .022f, .047f), new Color32(223, 204, 168, 3), CampusMetal);
        }

        private static void SchoolCoveredWalk(MeshBuilder mesh, float x, float z, float w, float d, Color32 trim, bool detailed)
        {
            const float y = .81f;
            mesh.AddBox(new Vector3(x, y, z), new Vector3(w, .10f, d), CampusMetal, trim, bottom: true,
                topSurface: BuildingSurface.Roof);
            mesh.AddFlatQuad(x - w * .45f, z - d * .49f, x + w * .45f, z + d * .49f, .046f, ConcreteLight);
            if (!detailed) return;
            for (int side = -1; side <= 1; side += 2)
                mesh.AddSimpleBox(new Vector3(x + side * w * .39f, y * .5f, z + d * .39f),
                    new Vector3(.09f, y, .10f), CampusMetal, CampusMetal);
        }

        private static void SchoolYardLamp(MeshBuilder mesh, float x, float z)
        {
            mesh.AddSimpleBox(new Vector3(x, .70f, z), new Vector3(.09f, 1.32f, .09f), CampusMetal, CampusMetal);
            mesh.AddSimpleBox(new Vector3(x - .10f, 1.36f, z), new Vector3(.28f, .046f, .12f), CampusMetal, CampusMetal);
        }

        private static void SchoolCourt(MeshBuilder mesh, float x, float z, float w, float d, Color32 color, bool detailed)
        {
            float left = x - w * .5f, right = x + w * .5f, back = z - d * .5f, front = z + d * .5f;
            mesh.AddFlatQuad(left, back, right, front, .046f, color);
            if (!detailed) return;
            const float line = .035f;
            mesh.AddFlatQuad(left, back, right, back + line, .05f, ConcreteLight);
            mesh.AddFlatQuad(left, front - line, right, front, .05f, ConcreteLight);
            mesh.AddFlatQuad(left, back, left + line, front, .05f, ConcreteLight);
            mesh.AddFlatQuad(right - line, back, right, front, .05f, ConcreteLight);
            mesh.AddFlatQuad(x - line * .5f, back, x + line * .5f, front, .05f, ConcreteLight);
            if (w < 2.5f || d < 1.55f) return;
            for (int side = -1; side <= 1; side += 2)
            {
                float towardsEnd = x + side * w * .34f;
                float low = z - d * .24f, high = z + d * .24f;
                mesh.AddFlatQuad(Mathf.Min(towardsEnd, x + side * w * .48f), low,
                    Mathf.Max(towardsEnd, x + side * w * .48f), low + line, .05f, ConcreteLight);
                mesh.AddFlatQuad(towardsEnd - line * .5f, low, towardsEnd + line * .5f, high, .05f, ConcreteLight);
                float outerEnd = x + side * w * .46f;
                mesh.AddSimpleBox(new Vector3(outerEnd, .33f, z),
                    new Vector3(.052f, .55f, .052f), CampusMetal, CampusMetal);
                mesh.AddSimpleBox(new Vector3(outerEnd - side * .11f, .58f, z),
                    new Vector3(.05f, .22f, .31f), ConcreteLight, ConcreteLight);
                mesh.AddCylinder(new Vector3(outerEnd - side * .24f, .52f, z),
                    .085f, .085f, .022f, 8, CampusMetal, false, CampusMetal);
            }
        }

        private static void SchoolTree(MeshBuilder mesh, float x, float z)
        {
            mesh.AddCylinder(new Vector3(x, .035f, z), .065f, .05f, .61f, 5, DoorWood, false, DoorWood);
            mesh.AddCylinder(new Vector3(x, .42f, z), .35f, .06f, .61f, 7, FoliageGreen, true, FoliageGreen);
        }

        private static void SchoolLayeredTree(MeshBuilder mesh, float x, float z)
        {
            mesh.AddCylinder(new Vector3(x, .035f, z), .065f, .05f, .61f, 5, DoorWood, false, DoorWood);
            var shade = Darken(FoliageGreen, .80f);
            mesh.AddCylinder(new Vector3(x, .42f, z), .25f, .35f, .16f, 7, shade, FoliageGreen, false, FoliageGreen);
            mesh.AddCylinder(new Vector3(x, .58f, z), .35f, .13f, .31f, 7, FoliageGreen, true, FoliageGreen);
            mesh.AddCylinder(new Vector3(x + .06f, .76f, z - .055f), .23f, .065f, .31f, 6,
                FoliageGreen, new Color32(108, 137, 83, 255), true, FoliageGreen);
        }
    }
}
