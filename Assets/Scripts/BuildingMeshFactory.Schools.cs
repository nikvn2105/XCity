using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static (Color32 Wall, Color32 Roof, Color32 Trim) SchoolPalette(int tier) => tier switch
        {
            1 => (new Color32(222, 197, 139, 255), new Color32(147, 67, 50, 255), new Color32(183, 105, 77, 255)),
            2 => (new Color32(224, 223, 214, 255), new Color32(88, 111, 126, 255), new Color32(63, 113, 140, 255)),
            _ => (new Color32(172, 168, 153, 255), new Color32(76, 98, 74, 255), new Color32(140, 100, 66, 255))
        };

        private static (int Level, int Rank) SchoolArchitecture(BuildingModel model)
        {
            var school = SchoolCatalog.Get(model);
            int level = school.Tier switch
            {
                EducationTierV2.Preschool => 0,
                EducationTierV2.Primary => 1,
                EducationTierV2.MiddleSchool or EducationTierV2.HighSchool => 2,
                _ => 3
            };
            return (level, school.Rank);
        }

        internal const float SchoolMainPathY = .042f;

        internal static int SchoolWingFacing(int schoolFacing, int side) =>
            (schoolFacing + (side < 0 ? 1 : side > 0 ? -1 : 0)) & 3;

        internal static void BuildSchoolCampus(MeshBuilder mesh, BuildingVisual cell, Vector3 origin, int facing,
            float width, float depth, bool detailed)
        {
            var campusOrigin = origin + Vector3.up * BuildingVisual.BaseHeight;
            mesh.SetFrame(campusOrigin, facing);
            var (level, tier) = SchoolArchitecture(cell.Model);
            var (wall, roof, trim) = SchoolPalette(tier);
            float front = depth * .5f;
            bool middle = SchoolCatalog.Get(cell.Model).Tier == EducationTierV2.MiddleSchool;
            float verge = width * (middle ? .5f : .49f);
            mesh.AddFlatQuad(-verge, -depth * .49f, verge, depth * .49f, .02f, LotGrass);
            mesh.AddFlatQuad(-width * .43f, -depth * .43f, width * .43f, depth * .43f, .04f,
                tier == 1 ? new Color32(174, 119, 91, 255) : LotPaving);
            mesh.AddFlatQuad(-3, depth * .09f, 3, front, SchoolMainPathY, ConcreteLight);

            if (middle)
            {
                MiddleSchoolBlock(mesh, -depth * .31f, width * .81f, depth * .23f, tier, detailed, true);
                AddSideWing(-1, 3);
                AddSideWing(1, 3);
                mesh.SetFrame(campusOrigin, facing);
                MiddleSchoolYard(mesh, width, depth, tier, detailed);
            }
            else
            {
                int floors = tier == 2 ? Mathf.Clamp(level + 1, 2, 3) : level + 1;
                SchoolBuilding(mesh, 0, -depth * .29f, width * (level == 3 && tier == 1 ? .37f : .78f),
                    depth * .27f, floors, tier, detailed);
                if (level >= 1 || tier != 1)
                {
                    int wingFloors = tier == 3 ? Mathf.Max(2, floors - 1) : Mathf.Max(1, floors - 1);
                    AddSideWing(-1, wingFloors);
                    if (level >= 2 || tier == 3)
                        AddSideWing(1, wingFloors);
                    mesh.SetFrame(campusOrigin, facing);
                }

                float courtZ = depth * .25f;
                if (tier == 1 && level == 0)
                {
                    SchoolCourt(mesh, width * .19f, courtZ, width * .34f, depth * .21f, trim, detailed);
                    for (int i = 0; i < 3; i++)
                        mesh.AddCylinder(new Vector3(width * .13f + i * 2, .07f, courtZ), .55f, .55f,
                            .42f + .30f * i, 8, roof, true, wall);
                    mesh.AddBox(new Vector3(-width * .19f, .85f, courtZ), new Vector3(2.6f, 1.6f, 2.4f), wall, trim);
                    mesh.AddGableRoof(new Vector3(-width * .19f, 1.67f, courtZ), 2.6f, 2.4f, .8f, .19f, roof, roof);
                }
                else if (tier == 1)
                {
                    if (detailed)
                    {
                        var mortar = new Color32(198, 145, 113, 255);
                        for (int i = -4; i <= 4; i++)
                        {
                            float x = i * width * .08f;
                            mesh.AddFlatQuad(x, depth * .13f, x + .07f, depth * .40f, .081f, mortar);
                            float z = depth * (.265f + i * .032f);
                            mesh.AddFlatQuad(-width * .32f, z, width * .32f, z + .07f, .082f, mortar);
                        }
                    }
                    if (level >= 2)
                        SchoolBikeShelter(mesh, -width * .30f, courtZ, width * .22f, Mathf.Min(depth * .16f, 4.6f), detailed);
                }
                else
                {
                    float fieldX = width * .20f;
                    float fieldW = width * .43f, fieldD = depth * .30f;
                    SchoolCourt(mesh, fieldX, courtZ, fieldW * (tier == 3 && level == 2 ? .73f : .92f),
                        fieldD * (tier == 3 && level == 2 ? .65f : .89f), CampusGreen, detailed);
                    if (tier == 3 && level == 2)
                        SchoolTrack(mesh, fieldX, courtZ, fieldW * .5f, fieldD * .5f, detailed);
                    SchoolHall(mesh, -width * .23f, courtZ, width * .28f, depth * .20f, 4.3f,
                        level == 3 ? WindowGlass : roof, level == 3, detailed);
                    if (tier == 3)
                    {
                        float bridgeY = (Mathf.Max(2, floors - 1) - .5f) * 3.25f;
                        float bridgeZ = -depth * .09f;
                        mesh.AddBox(new Vector3(0, bridgeY, bridgeZ),
                            new Vector3(width * .44f, 2.6f, 2.6f), WindowGlass, CampusMetal,
                            bottom: true, wallSurface: BuildingSurface.Glazing);
                        if (detailed)
                        {
                            int mullions = Mathf.Clamp(Mathf.RoundToInt(width * .12f), 5, 15);
                            for (int i = 0; i < mullions; i++)
                                mesh.AddSimpleBox(new Vector3((i / (mullions - 1f) - .5f) * width * .41f, bridgeY, bridgeZ + 1.32f),
                                    new Vector3(.14f, 2.6f, .07f), CampusMetal, CampusMetal);
                        }
                        if (level == 3)
                        {
                            mesh.AddBox(new Vector3(width * .19f, .73f, depth * .40f),
                                new Vector3(width * .32f, 1.4f, 2f), CampusStone, ConcreteLight);
                            mesh.AddBox(new Vector3(width * .19f, .33f, depth * .375f),
                                new Vector3(width * .32f, .64f, 1.8f), CampusStone, ConcreteLight);
                            mesh.AddFlatQuad(-width * .42f, depth * .11f, -width * .37f, depth * .41f, .073f, CampusGreen);
                            mesh.AddFlatQuad(-width * .41f, depth * .13f, -width * .38f, depth * .37f, .077f, ConcreteLight);
                            if (detailed)
                                for (int i = 0; i < 3; i++)
                                    TreeMeshFactory.AddYardTree(mesh, new Vector3(-width * .42f, .075f, depth * (.15f + i * .09f)),
                                        2.3f, (uint)(281 + i * 29));
                        }
                    }
                    else
                    {
                        SchoolHall(mesh, -width * .26f, depth * .425f, width * .27f, 3.3f, 2.9f, trim, false, detailed);
                        if (level == 3)
                            mesh.AddFlatQuad(-width * .12f, depth * .14f, -width * .06f, depth * .35f, .075f, new Color32(88, 127, 137, 255));
                    }
                }
            }
            float gateZ = front - .6f;
            for (int side = -1; side <= 1; side += 2)
            {
                mesh.AddBox(new Vector3(side * 3.2f, 1.45f, gateZ), new Vector3(.75f, 2.9f, .8f), wall, roof);
                float fenceW = width * .45f - 3.6f;
                mesh.AddBox(new Vector3(side * (3.6f + fenceW * .5f), .63f, gateZ),
                    new Vector3(fenceW, 1.25f, .32f), wall, trim);
                if (detailed)
                {
                    TreeMeshFactory.AddYardTree(mesh, new Vector3(side * width * .40f, .04f, depth * (middle ? .435f : .37f)),
                        2.8f, side < 0 ? 208u : 536u);
                    SchoolYardLamp(mesh, side * width * .10f, front - 4);
                }
            }
            mesh.AddBox(new Vector3(0, 2.93f, gateZ), new Vector3(7.2f, .48f, .56f), trim, roof,
                wallSurface: middle || tier == 3 ? BuildingSurface.NightSignage : BuildingSurface.Panel);
            if (middle || tier == 1)
            {
                float flagX = middle ? -width * .12f : 0;
                float flagZ = middle ? .02f * depth : depth * .11f;
                mesh.AddCylinder(new Vector3(flagX, .08f, flagZ), .11f, .07f, 6.8f, 7, CampusMetal, true, roof);
                mesh.AddBox(new Vector3(flagX + .88f, 6.23f, flagZ), new Vector3(1.8f, 1.12f, .045f), middle ? new Color32(190, 43, 26, 255) : roof, trim);
            }
            mesh.SetFrame(Vector3.zero, 0);

            void AddSideWing(int side, int wingFloors)
            {
                var centre = new Vector3(side * width * .30f, 0, -depth * (middle ? .045f : .015f));
                var rotation = Quaternion.Euler(0, (facing & 3) * 90f, 0);
                mesh.SetFrame(campusOrigin + rotation * centre, SchoolWingFacing(facing, side));
                if (middle)
                {
                    MiddleSchoolBlock(mesh, 0, depth * .26f, width * .17f, tier, detailed, false);
                    return;
                }
                SchoolBuilding(mesh, 0, 0, depth * .29f, width * .19f, wingFloors, tier, detailed, classrooms: true);
            }
        }

        internal static void BuildSchoolWing(MeshBuilder mesh, BuildingVisual cell, Vector3 origin, int schoolFacing, string slotName,
            float width, float depth, bool detailed)
        {
            var baseOrigin = origin + Vector3.up * BuildingVisual.BaseHeight;
            mesh.SetFrame(baseOrigin, schoolFacing);
            var (level, tier) = SchoolArchitecture(cell.Model);
            bool middle = SchoolCatalog.Get(cell.Model).Tier == EducationTierV2.MiddleSchool;
            float edge = width * (middle ? .5f : .49f);
            mesh.AddFlatQuad(-edge, -depth * .49f, edge, depth * .49f, .04f, LotPaving);
            int side = slotName == "T" ? -1 : slotName == "P" ? 1 : 0;
            var rotation = Quaternion.Euler(0, (schoolFacing & 3) * 90f, 0);
            mesh.SetFrame(baseOrigin + rotation * new Vector3(0, 0, -depth * .035f), SchoolWingFacing(schoolFacing, side));
            float facadeWidth = side == 0 ? width * .70f : depth * .66f;
            float buildingDepth = side == 0 ? depth * .66f : width * .70f;
            if (middle)
                MiddleSchoolBlock(mesh, 0, facadeWidth, buildingDepth, tier, detailed, false);
            else
                SchoolBuilding(mesh, 0, 0, facadeWidth, buildingDepth, level == 0 ? 1 : 2, tier, detailed, classrooms: true);
            mesh.SetFrame(Vector3.zero, 0);
        }

        private static void MiddleSchoolBlock(MeshBuilder mesh, float z, float width, float depth,
            int rank, bool detailed, bool main)
        {
            var wall = new Color32(238, 223, 182, 255);
            var teal = new Color32(33, 108, 112, 255);
            var tile = new Color32(165, 69, 47, 255);
            float front = z + depth / 2;
            int bays = Mathf.Max(3, Mathf.RoundToInt(width / (detailed ? 4.3f : 7f)) | 1);
            AddClassroomFacade(mesh, 0, z, width, depth, 3, bays, wall, teal, teal, detailed);
            AddSchoolGallery(mesh, 0, front, width, 3, bays, wall, teal);
            var centre = new Vector3(0, 4.935f, z);
            var size = new Vector3(width, 9.75f, depth);
            for (int side = 1; side <= 3; side++)
            {
                float run = side == 1 ? width : depth;
                int count = Mathf.Max(2, Mathf.RoundToInt(run / (detailed ? 3.6f : 6)));
                float step = run / count;
                for (int floor = 0; floor < 3; floor++)
                {
                    float y = floor * 3.25f;
                    mesh.AddFacadeRect(centre, size, side, -run / 2, run / 2, y + .12f, y + .36f, teal);
                    for (int i = 0; i < count; i++)
                    {
                        float u = (i + .5f) * step - run / 2;
                        mesh.AddFacadeRect(centre, size, side, u - step * .32f, u + step * .32f,
                            y + 1, y + 2.54f, WindowGlass, BuildingSurface.Glazing);
                        if (!detailed) continue;
                        mesh.AddFacadeRect(centre, size + new Vector3(.05f, 0, .05f), side, u - .05f, u + .05f,
                            y + 1, y + 2.54f, ConcreteLight);
                        var shade = side == 1 ? new Vector3(u, y + 2.69f, z - depth / 2 - .22f)
                            : new Vector3((side == 2 ? -1 : 1) * (width / 2 + .22f), y + 2.69f, z + u);
                        mesh.AddSimpleBox(shade, side == 1 ? new Vector3(step * .78f, .13f, .5f)
                            : new Vector3(.5f, .13f, step * .78f), teal, teal);
                    }
                }
            }
            if (rank == 1)
                mesh.AddGableRoof(new Vector3(0, 9.83f, z), width, depth, 1.1f, .32f, tile, wall);
            else
            {
                AddPublicRoofEdge(mesh, 0, 9.81f, z, width, depth, teal);
                for (int i = -1; i <= 1; i++)
                    AddSolarPanel(mesh, new Vector3(i * width * .28f, 9.94f, z), width * .23f, depth * .53f, .22f);
            }
            if (!main) return;
            mesh.AddBox(new Vector3(0, 5.05f, front + 1.58f), new Vector3(5.2f, 4, .38f), teal, wall);
            mesh.AddBox(new Vector3(0, 7.25f, front + 1.58f), new Vector3(5.8f, .26f, 1.3f), tile, tile);
            AddPublicCanopy(mesh, 0, front + 1.4f, .08f, 3, 7, 2.3f, teal, detailed);
            if (!detailed) return;
            mesh.AddBox(new Vector3(0, 5.15f, front + 1.82f), new Vector3(2.5f, 2.5f, .14f),
                ConcreteLight, ConcreteLight, wallSurface: BuildingSurface.NightSignage);
            mesh.AddSimpleBox(new Vector3(0, 5.59f, front + 1.94f), new Vector3(.13f, .94f, .07f), CampusMetal, CampusMetal);
            mesh.AddSimpleBox(new Vector3(.32f, 5.15f, front + 1.94f), new Vector3(.74f, .13f, .07f), CampusMetal, CampusMetal);
        }

        private static void MiddleSchoolYard(MeshBuilder mesh, float width, float depth, int rank, bool detailed)
        {
            float x = width * .242f, z = depth * .25f;
            mesh.AddFlatQuad(-3, -depth * .15f, 3, depth * .09f, SchoolMainPathY, ConcreteLight);
            mesh.AddFlatQuad(-width / 2, depth * .095f, width / 2, depth * .095f + 1.8f, .054f, ConcreteLight);
            float w = rank == 1 ? 13.4f : 18, d = rank == 1 ? 6.1f : 9;
            SchoolBikeShelter(mesh, -x, depth * .33f, width * .28f, 4, detailed);
            if (rank == 2)
            {
                float hallZ = depth * .195f, hallWidth = width * .28f;
                SchoolHall(mesh, -x, hallZ, hallWidth, 5.8f, 4, new Color32(69, 114, 135, 255), false, detailed);
                var centre = new Vector3(-x, 2, hallZ);
                var size = new Vector3(hallWidth, 4, 5.8f);
                for (int side = 0; side < 4; side++)
                {
                    int bays = side < 2 ? 7 : 2;
                    float step = (side < 2 ? hallWidth : 5.8f) / bays;
                    for (int i = 0; i < bays; i++)
                    {
                        float u = (i + .5f) * step - bays * step / 2;
                        mesh.AddFacadeRect(centre, size, side, u - .35f * step, u + .35f * step,
                            2.1f, 3.45f, WindowGlass, BuildingSurface.Glazing);
                    }
                }
            }
            SchoolCourt(mesh, x, z, w, d, new Color32(38, 122, 106, 255), false);
            const float line = .12f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float end = x + sign * w / 2, edge = z + sign * d / 2;
                mesh.AddFlatQuad(end - line, z - d / 2, end, z + d / 2, .095f, ConcreteLight);
                mesh.AddFlatQuad(x - w / 2, edge - line, x + w / 2, edge, .095f, ConcreteLight);
                mesh.AddSimpleBox(new Vector3(x, 1.27f, edge), new Vector3(.10f, 2.48f, .10f), CampusMetal, CampusMetal);
                if (detailed)
                    TreeMeshFactory.AddYardTree(mesh, new Vector3(sign * width * .445f, .05f, 0), 3.2f, 801u);
            }
            mesh.AddSimpleBox(new Vector3(x, 2.26f, z), new Vector3(.07f, .09f, d), ConcreteLight, ConcreteLight);
            if (detailed)
                for (int i = 0; i < 6; i++)
                    mesh.AddSimpleBox(new Vector3(x, 1.51f + .12f * i, z), new Vector3(.03f, .03f, d), CampusMetal, CampusMetal);
        }

        private static void SchoolBuilding(MeshBuilder mesh, float x, float z, float width, float depth, int floors,
            int tier, bool detailed, bool classrooms = false)
        {
            var (wall, roof, trim) = SchoolPalette(tier);
            float height = floors * 3.25f;
            float front = z + depth * .5f;
            int bays = Mathf.Clamp(Mathf.RoundToInt(width / 4.3f), 2, detailed ? 13 : 5);
            if (classrooms)
                AddClassroomFacade(mesh, x, z, width, depth, floors, bays, wall, roof, trim, detailed);
            else
                AddPublicFacade(mesh, new Vector3(x, .06f, z), width, depth, height, floors, bays, wall, roof, trim, detailed, entrance: true);

            if (classrooms || tier == 1)
                AddSchoolGallery(mesh, x, front, width, floors, classrooms && !detailed ? 1 : bays, wall, roof);

            if (tier == 1)
                mesh.AddGableRoof(new Vector3(x, height + .07f, z), width, depth, Mathf.Min(depth * .24f, 3.6f), .35f, roof, wall);
            else
            {
                AddPublicRoofEdge(mesh, x, height + .06f, z, width, depth, roof);
                if (!classrooms)
                    AddPublicCanopy(mesh, x, front, .08f, 3.02f, Mathf.Min(width * .65f, 12), Mathf.Min(depth * .22f, 3.2f), trim, detailed);
                if (tier == 2 && !classrooms)
                {
                    var warmAccent = new Color32(176, 106, 67, 255);
                    mesh.AddSimpleBox(new Vector3(x + width * .37f, height * .5f + .06f, front + .044f),
                        new Vector3(width * .065f, height, .092f), warmAccent, trim);
                }
                if (tier == 3)
                {
                    float glazing = front + .015f;
                    if (!classrooms)
                    {
                        for (int floor = 1; floor < floors; floor++)
                            mesh.AddFacadeRect(new Vector3(x, 0, glazing), new Vector3(width, 0, 0), 0,
                                -width * .43f, width * .43f, floor * 3.25f + .42f, (floor + 1) * 3.25f - .30f,
                                WindowGlass, BuildingSurface.Glazing);
                        if (detailed)
                            for (int bay = 0; bay <= bays * 2; bay++)
                                mesh.AddSimpleBox(new Vector3(x + width * .43f * (bay / (float)bays - 1), height * .51f, glazing + .09f),
                                    new Vector3(.115f, height * .86f, .23f), trim, trim);
                        mesh.AddBox(new Vector3(x, 3.32f, front + .52f), new Vector3(Mathf.Min(6, width * .50f), .26f, .12f),
                            new Color32(220, 224, 200, 255), CampusMetal, wallSurface: BuildingSurface.NightSignage);
                    }
                    mesh.AddFlatQuad(x - width * .41f, z - depth * .40f, x + width * .41f, z + depth * .40f, height + .08f, CampusGreen);
                    for (int i = 0; i < (detailed ? 3 : 2); i++)
                        AddSolarPanel(mesh, new Vector3(x + width * (.22f * i - .23f), height + .12f, z), width * .17f, depth * .33f, .19f);
                }
            }
        }

        private static void AddClassroomFacade(MeshBuilder mesh, float x, float z, float width, float depth, int floors,
            int bays, Color32 wall, Color32 roof, Color32 trim, bool detailed)
        {
            float height = floors * 3.25f;
            var centre = new Vector3(x, .06f + height * .5f, z);
            var size = new Vector3(width, height, depth);
            mesh.AddBox(centre, size, wall, roof, wallSurface: BuildingSurface.Masonry);
            float bayWidth = width * .94f / bays;
            float doorWidth = Mathf.Min(1.08f, bayWidth * .32f);
            for (int floor = 0; floor < floors; floor++)
            {
                float y = floor * 3.25f;
                for (int bay = 0; bay < bays; bay++)
                {
                    float left = (bay - bays * .5f) * bayWidth + bayWidth * .08f;
                    float right = left + bayWidth * .84f;
                    float window = left + doorWidth + bayWidth * .10f;
                    mesh.AddFacadeRect(centre, size, 0, left, left + doorWidth, y + .22f, y + 2.48f,
                        Darken(trim, .70f), BuildingSurface.Panel);
                    mesh.AddFacadeRect(centre, size, 0, window, right, y + 1.07f, y + 2.48f,
                        WindowGlass, BuildingSurface.Glazing);
                    if (!detailed) continue;
                    var glazing = size + Vector3.forward * .04f;
                    mesh.AddFacadeRect(centre, glazing, 0, left + doorWidth * .16f, left + doorWidth * .84f,
                        y + 1.29f, y + 2.29f, WindowGlass, BuildingSurface.Glazing);
                    float mullion = (window + right) * .5f;
                    mesh.AddFacadeRect(centre, glazing, 0, mullion - .027f, mullion + .027f,
                        y + 1.07f, y + 2.48f, CampusMetal);
                }
            }
        }

        private static void AddSchoolGallery(MeshBuilder mesh, float x, float front, float width, int floors, int bays,
            Color32 wall, Color32 roof)
        {
            float galleryWidth = width * .94f;
            for (int floor = 0; floor < floors; floor++)
            {
                float y = floor * 3.25f;
                mesh.AddBox(new Vector3(x, y + .11f, front + .67f),
                    new Vector3(galleryWidth, .22f, 1.4f), wall, ConcreteLight, bottom: true);
                mesh.AddBox(new Vector3(x, y + 2.93f, front + .67f),
                    new Vector3(galleryWidth, .18f, 1.4f), roof, roof, bottom: true);
                for (int bay = 0; bay <= bays; bay++)
                {
                    float column = x + galleryWidth * (bay / (float)bays - .5f);
                    mesh.AddSimpleBox(new Vector3(column, y + 1.58f, front + 1.26f),
                        new Vector3(.22f, 2.78f, .22f), wall, wall);
                }
                if (floor != 0)
                    mesh.AddSimpleBox(new Vector3(x, y + .96f, front + 1.27f),
                        new Vector3(galleryWidth, .14f, .12f), CampusMetal, CampusMetal);
            }
        }

        private static void SchoolBikeShelter(MeshBuilder mesh, float x, float z, float width, float depth, bool detailed)
        {
            const float floor = .09f, lowEave = 2.42f, highEave = 2.92f;
            float left = x - width * .5f, right = x + width * .5f;
            float back = z - depth * .5f, front = z + depth * .5f;
            mesh.AddFlatQuad(left, back, right, front, floor, CampusStone);
            mesh.AddQuad(new Vector3(left, lowEave, back), new Vector3(right, lowEave, back),
                new Vector3(right, highEave, front), new Vector3(left, highEave, front),
                Vector3.up, VnResTinRoof, BuildingSurface.Panel);
            mesh.AddQuad(new Vector3(left, lowEave - .04f, back), new Vector3(right, lowEave - .04f, back),
                new Vector3(right, highEave - .04f, front), new Vector3(left, highEave - .04f, front),
                Vector3.down, Darken(VnResTinRoof, .73f));

            int postPairs = detailed ? 3 : 2;
            for (int i = 0; i < postPairs; i++)
            {
                float px = Mathf.Lerp(left + .24f, right - .24f, i / (postPairs - 1f));
                Post(px, back + .19f, lowEave);
                Post(px, front - .19f, highEave - .05f);
            }
            if (!detailed) return;

            mesh.AddSimpleBox(new Vector3(x, lowEave - .07f, back + .19f),
                new Vector3(width, .12f, .13f), CampusMetal, VnResTinRoof);
            mesh.AddSimpleBox(new Vector3(x, highEave - .10f, front - .19f),
                new Vector3(width, .12f, .13f), CampusMetal, VnResTinRoof);
            for (float rib = left + .28f; rib < right; rib += .55f)
                mesh.AddQuad(new Vector3(rib, lowEave + .014f, back), new Vector3(rib + .035f, lowEave + .014f, back),
                    new Vector3(rib + .035f, highEave + .014f, front), new Vector3(rib, highEave + .014f, front),
                    Vector3.up, Darken(VnResTinRoof, .78f));

            int bikes = Mathf.Clamp(Mathf.FloorToInt(width / 1.38f), 3, 9);
            for (int i = 0; i < bikes; i++)
            {
                float bx = Mathf.Lerp(left + .75f, right - .75f, i / (bikes - 1f));
                Color32 body = i % 3 == 0 ? VnResSignRed : i % 3 == 1 ? VnResSignBlue : CampusMetal;
                mesh.AddWheelCylinder(new Vector3(bx, floor + .23f, z - .57f), .23f, .12f, 6, CampusMetal, VnResMetal);
                mesh.AddWheelCylinder(new Vector3(bx, floor + .23f, z + .55f), .23f, .12f, 6, CampusMetal, VnResMetal);
                mesh.AddSimpleBox(new Vector3(bx, floor + .51f, z - .16f),
                    new Vector3(.42f, .32f, .99f), body, body);
                mesh.AddSimpleBox(new Vector3(bx, floor + .70f, z - .32f),
                    new Vector3(.32f, .12f, .56f), CampusMetal, CampusMetal);
                mesh.AddSimpleBox(new Vector3(bx, floor + .59f, z + .46f),
                    new Vector3(.17f, .53f, .18f), VnResMetal, body);
                mesh.AddSimpleBox(new Vector3(bx, floor + .87f, z + .39f),
                    new Vector3(.54f, .075f, .10f), CampusMetal, VnResMetal);
            }

            void Post(float px, float pz, float height) =>
                mesh.AddSimpleBox(new Vector3(px, (floor + height) * .5f, pz),
                    new Vector3(.13f, height - floor, .13f), CampusMetal, VnResTinRoof);
        }

        private static void SchoolHall(MeshBuilder mesh, float x, float z, float w, float d, float h,
            Color32 roof, bool glass, bool detailed)
        {
            var skin = glass ? BuildingSurface.Glazing : BuildingSurface.Roof;
            mesh.AddBox(new Vector3(x, h * .5f, z), new Vector3(w, h, d), glass ? WindowGlass : ConcreteLight,
                roof, wallSurface: glass ? BuildingSurface.Glazing : BuildingSurface.Panel);
            int count = detailed ? 10 : 6;
            for (int i = 0; i < count; i++)
            {
                float u = i / (float)count, v = (i + 1) / (float)count;
                float a = x + (u - .5f) * w, b = x + (v - .5f) * w;
                float ay = h + Mathf.Sin(u * Mathf.PI) * h * .52f;
                float by = h + Mathf.Sin(v * Mathf.PI) * h * .52f;
                Vector3 normal = new Vector3(ay - by, b - a, 0).normalized;
                mesh.AddQuad(new Vector3(a, ay, z - d * .51f), new Vector3(a, ay, z + d * .51f),
                    new Vector3(b, by, z + d * .51f), new Vector3(b, by, z - d * .51f), normal, roof, skin);
                for (int side = -1; side <= 1; side += 2)
                {
                    float edge = z + side * d * .5f;
                    mesh.AddQuad(new Vector3(a, h, edge), new Vector3(b, h, edge),
                        new Vector3(b, by, edge), new Vector3(a, ay, edge), Vector3.forward * side, roof, skin);
                }
            }
        }

        private static void SchoolTrack(MeshBuilder mesh, float x, float z, float rx, float rz, bool detailed)
        {
            var clay = new Color32(151, 81, 68, 255);
            int count = detailed ? 28 : 12;
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2 / count, b = (i + 1) * Mathf.PI * 2 / count;
                mesh.AddQuad(Point(a, 1), Point(b, 1), Point(b, .80f), Point(a, .80f), Vector3.up, clay);
                if (detailed)
                    mesh.AddQuad(Point(a, .91f, .078f), Point(b, .91f, .078f),
                        Point(b, .898f, .078f), Point(a, .898f, .078f), Vector3.up, ConcreteLight);
            }
            Vector3 Point(float angle, float radius, float y = .073f) => new Vector3(
                x + Mathf.Cos(angle) * rx * radius, y, z + Mathf.Sin(angle) * rz * radius);
        }

        private static readonly Color32 CampusStone = new Color32(121, 118, 113, 255);
        private static readonly Color32 CampusMetal = new Color32(43, 47, 54, 255);
        private static readonly Color32 CampusGreen = new Color32(77, 96, 66, 255);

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

        private static void SchoolYardLamp(MeshBuilder mesh, float x, float z)
        {
            mesh.AddSimpleBox(new Vector3(x, .70f, z), new Vector3(.09f, 1.32f, .09f), CampusMetal, CampusMetal);
            mesh.AddSimpleBox(new Vector3(x - .10f, 1.36f, z), new Vector3(.28f, .046f, .12f), CampusMetal, CampusMetal);
        }

        private static void SchoolCourt(MeshBuilder mesh, float x, float z, float w, float d, Color32 color, bool detailed)
        {
            float left = x - w * .5f, right = x + w * .5f, back = z - d * .5f, front = z + d * .5f;
            mesh.AddFlatQuad(left, back, right, front, .087f, color);
            if (!detailed) return;
            const float line = .035f;
            mesh.AddFlatQuad(left, back, right, back + line, .091f, ConcreteLight);
            mesh.AddFlatQuad(left, front - line, right, front, .091f, ConcreteLight);
            mesh.AddFlatQuad(left, back, left + line, front, .091f, ConcreteLight);
            mesh.AddFlatQuad(right - line, back, right, front, .091f, ConcreteLight);
            mesh.AddFlatQuad(x - line * .5f, back, x + line * .5f, front, .091f, ConcreteLight);
            if (w < 2.5f || d < 1.55f) return;
            for (int side = -1; side <= 1; side += 2)
            {
                float towardsEnd = x + side * w * .34f;
                float low = z - d * .24f, high = z + d * .24f;
                mesh.AddFlatQuad(Mathf.Min(towardsEnd, x + side * w * .48f), low,
                    Mathf.Max(towardsEnd, x + side * w * .48f), low + line, .091f, ConcreteLight);
                mesh.AddFlatQuad(towardsEnd - line * .5f, low, towardsEnd + line * .5f, high, .091f, ConcreteLight);
                float outerEnd = x + side * w * .46f;
                mesh.AddSimpleBox(new Vector3(outerEnd, .33f, z),
                    new Vector3(.052f, .55f, .052f), CampusMetal, CampusMetal);
                mesh.AddSimpleBox(new Vector3(outerEnd - side * .11f, .58f, z),
                    new Vector3(.05f, .22f, .31f), ConcreteLight, ConcreteLight);
                mesh.AddCylinder(new Vector3(outerEnd - side * .24f, .52f, z),
                    .085f, .085f, .022f, 8, CampusMetal, false, CampusMetal);
            }
        }

    }
}
