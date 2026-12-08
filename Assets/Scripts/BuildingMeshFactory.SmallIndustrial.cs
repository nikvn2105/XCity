using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 WorkshopConcrete = new Color32(143, 140, 131, 255);
        private static readonly Color32 WorkshopSteel = new Color32(165, 173, 175, 255);
        private static readonly Color32 WorkshopCharcoal = new Color32(50, 57, 60, 255);
        private static readonly Color32 WorkshopPaint = new Color32(218, 182, 88, 255);
        private static readonly Color32 WorkshopWood = new Color32(151, 113, 72, 255);
        private static readonly Color32 WorkshopBrick = new Color32(139, 95, 76, 255);
        private static readonly Color32 WorkshopBlue = new Color32(58, 92, 121, 255);
        private static readonly Color32 WorkshopGlass = new Color32(91, 125, 141, 255);
        private static readonly Color32 WorkshopSign = new Color32(231, 198, 146, 255);

        internal static void BuildSmallIndustrial(MeshBuilder mesh, in BuildingEntity b, bool full)
        {
            mesh.SetFrame(Vector3.zero, 0);
            int style = b.Style % 3;
            int variant = b.Model == BuildingModel.Workshop ? style :
                b.Model == BuildingModel.Factory ? 3 + style : 6 + style;
            float halfW = b.Width * .5f;
            float halfD = b.Depth * .5f;
            float eave = BuildingManagerV2.SmallIndustrialEave(b.Level);
            var body = new Vector3(-.15f * halfW, eave * .5f, -.30f * halfD);
            var size = new Vector3(1.30f * halfW, eave, 1.25f * halfD);
            if (variant == 8)
            {
                // Reserve a 2.44 m ISO container bay in the side yard.
                size.x = b.Width - 3.2f;
                body.x = -1.47f;
            }
            float front = b.Depth * .1625f;
            float sideX = (body.x + size.x * .5f + halfW) * .5f;

            var (wall, roof, trim) = WorkshopPalette(variant);
            bool clean = b.Level >= 3;
            if (clean) (wall, roof, trim) = (WorkshopCladding, WorkshopRoofPanel, WorkshopNavy);
            var wallSurface = clean || variant is 1 or 4 or 6 or 8 ? BuildingSurface.Panel : BuildingSurface.Masonry;
            var roofSurface = clean ? BuildingSurface.Panel : BuildingSurface.Roof;
            var apron = b.Level == 1 ? WorkshopConcrete : VnConcretePad;
            mesh.AddFlatQuad(-halfW + .05f, -halfD + .05f, halfW - .05f, halfD - .05f, .025f, apron);
            AddWorkshopShell(mesh, body, size, wall, roof, trim, wallSurface, roofSurface, variant, full);

            switch (variant)
            {
                case 0:
                    AddWorkshopCanopy(mesh, body.x, front, size.x * .83f, .78f, 2.85f, roof);
                    AddWorkshopSign(mesh, body.x, front + .68f, 3.04f, 1.70f, trim, WorkshopSign, full);
                    if (full)
                    {
                        WorkshopBox(mesh, body.x, .58f, front - 1.25f, 1.02f, .96f, .59f, WorkshopBlue);
                        WorkshopBox(mesh, body.x + .18f, 1.26f, front - 1.25f, .57f, .39f, .44f, WorkshopSteel);
                        for (int i = -1; i <= 1; i += 2)
                            WorkshopBox(mesh, sideX, .34f, -.78f + i * .44f, .87f, .61f, .085f, WorkshopCharcoal);
                        for (int i = -1; i <= 1; i++)
                            mesh.AddWheelCylinder(new Vector3(sideX, .73f, -.78f + i * .22f),
                                .09f, .85f, 6, WorkshopSteel, WorkshopCharcoal);
                        mesh.AddCylinder(new Vector3(sideX, .04f, .77f), .26f, .26f, .69f, 8,
                            WorkshopBrick, true, WorkshopSteel);
                    }
                    break;
                case 1:
                    AddWorkshopSign(mesh, body.x, front + .05f, 3.16f, 1.55f, WorkshopBlue, WorkshopSign, full);
                    if (full)
                    {
                        for (int i = -1; i <= 1; i += 2)
                            WorkshopBox(mesh, body.x - size.x * .25f + i * .65f, 1.27f, front - 1.25f,
                                .18f, 2.49f, .25f, WorkshopBlue);
                        for (int i = 0; i < 3; i++)
                            mesh.AddCylinder(new Vector3(sideX, .05f + i * .18f, .78f), .33f, .34f, .17f, 8,
                                WorkshopCharcoal, true, WorkshopCharcoal);
                        mesh.AddCylinder(new Vector3(sideX, .59f, .78f), .16f, .16f, .008f, 8,
                            WorkshopCharcoal, true, WorkshopSteel);
                    }
                    break;
                case 2:
                    if (full)
                    {
                        mesh.AddCylinder(new Vector3(sideX, .31f, body.z - .42f), .27f, .35f, 1.92f, 8,
                            WorkshopSteel, true, WorkshopSteel);
                        float wallX = body.x + size.x * .5f;
                        WorkshopBox(mesh, (sideX + wallX) * .5f, 2.21f, body.z - .42f,
                            sideX - wallX, .24f, .24f, WorkshopSteel);
                        AddWorkshopPallet(mesh, sideX, .65f, .92f, 1.46f, WorkshopWood);
                    }
                    break;
                case 3:
                    AddWorkshopCanopy(mesh, body.x, front, size.x * .79f, 1.12f, 2.78f, roof);
                    AddWorkshopSilo(mesh, sideX, body.z + .67f, full);
                    if (full)
                    {
                        if (halfD >= 6f) AddWorkshopSilo(mesh, sideX, body.z - .88f, full);
                        for (int i = -1; i <= 1; i++)
                            WorkshopBox(mesh, body.x + i * .32f, .24f, front + .62f, .28f, .37f, .59f,
                                new Color32(175, 158, 121, 255));
                    }
                    break;
                case 4:
                    AddWorkshopCanopy(mesh, body.x, front, size.x * .68f, .90f, 2.85f, trim);
                    AddWorkshopHvac(mesh, body.x, body.z, eave + .2f, full);
                    if (full)
                        AddWorkshopPallet(mesh, sideX, front + .25f, .70f, 1.02f, WorkshopBlue);
                    break;
                case 5:
                    AddWorkshopCanopy(mesh, body.x, front, size.x * .82f, 1.08f, 2.82f, trim);
                    AddWorkshopSign(mesh, body.x, front + .94f, 3.03f, 1.85f, trim, WorkshopSign, full);
                    break;
                case 6:
                    for (int side = 2; side <= 3; side++)
                        mesh.AddFacadeRect(body, size, side, -.43f * size.z, .43f * size.z, 1.46f, 2.64f,
                            WorkshopGlass, BuildingSurface.Glazing);
                    AddWorkshopBikeShelter(mesh, body.x, size.x, halfD, full);
                    if (full)
                        for (int i = -1; i <= 1; i++)
                            AddWorkshopTurbine(mesh, body.x + i * size.x * .30f, body.z, eave + .18f);
                    break;
                case 7:
                    if (b.Level == 1)
                    {
                        var office = new Vector3(body.x, eave + .12f, front - size.z * .20f);
                        var officeSize = new Vector3(size.x * .91f, .98f, size.z * .34f);
                        mesh.AddBox(office, officeSize, WorkshopGlass, roof, wallSurface: BuildingSurface.Glazing);
                        WorkshopBox(mesh, office.x, office.y + .49f, office.z, officeSize.x + .16f, .13f, officeSize.z + .16f, roof);
                    }
                    if (full)
                        AddWorkshopPallet(mesh, sideX, front + .1f, .88f, 1.64f, new Color32(196, 177, 143, 255));
                    break;
                case 8:
                    WorkshopBox(mesh, halfW - 1.34f, 1.33f, 0, 2.44f, 2.59f, 6.06f, WorkshopBrick, BuildingSurface.Panel);
                    if (full)
                    {
                        float x = halfW - 1.34f;
                        for (int i = -1; i <= 1; i += 2)
                            WorkshopBox(mesh, x + i * .61f, 1.33f, 3.05f, .047f, 2.42f, .035f, WorkshopCharcoal);
                        TryWorkshopYardLamp(b, out var lamp);
                        WorkshopBox(mesh, lamp.x, 1.8f, lamp.z, .11f, 3.55f, .11f, WorkshopCharcoal);
                        AddWorkshopSign(mesh, lamp.x + .09f, lamp.z, lamp.y, .34f, WorkshopCharcoal, WorkshopSign, false);
                        for (int i = -1; i <= 1; i += 2)
                        {
                            float stripeX = body.x + size.x * .37f * i;
                            mesh.AddFlatQuad(stripeX - .085f, front + .16f, stripeX + .085f, front + 1.18f, .037f, WorkshopPaint);
                            for (int j = 0; j < 3; j++)
                                mesh.AddFlatQuad(stripeX - .085f, front + .22f + j * .32f,
                                    stripeX + .085f, front + .32f + j * .32f, .039f, WorkshopCharcoal);
                        }
                    }
                    break;
            }

            AddSmallIndustrialTierDetails(mesh, b, body, size, full);
        }

        private static readonly Color32 WorkshopCladding = new Color32(215, 218, 215, 255);
        private static readonly Color32 WorkshopRoofPanel = new Color32(159, 169, 175, 255);
        private static readonly Color32 WorkshopNavy = new Color32(45, 66, 84, 255);
        private static readonly Color32 WorkshopYardPaint = new Color32(222, 190, 102, 255);
        private static readonly Color32 WorkshopFern = new Color32(77, 106, 68, 255);

        internal static bool TryWorkshopYardLamp(in BuildingEntity b, out Vector3 lamp)
        {
            lamp = default;
            if (b.Model != BuildingModel.Warehouse || b.Style % 3 != 2 || !b.IsSmallIndustrialWorkshop) return false;
            lamp = new Vector3(-b.Width * .5f + .35f, 3.60f, b.Depth * .1625f + 1.53f);
            return true;
        }

        internal static bool TrySmallIndustrialPlume(in BuildingEntity b, out Vector3 opening)
        {
            opening = default;
            if (!b.IsSmallIndustrialWorkshop || b.Level < 1 || b.Level >= 3) return false;
            float eave = BuildingManagerV2.SmallIndustrialEave(b.Level);
            if (b.Model == BuildingModel.Factory && b.Style % 3 == 2)
            {
                // The coffee roaster exhaust terminates above its flat roof.
                opening = new Vector3(b.Width * .10f, eave + .75f, -b.Depth * .075f);
                return true;
            }
            opening = new Vector3(-b.Width * .24f, eave + .87f, -b.Depth * .47f);
            return true;
        }

        private static void AddSmallIndustrialTierDetails(MeshBuilder mesh, in BuildingEntity b,
            Vector3 body, Vector3 size, bool full)
        {
            if (TrySmallIndustrialPlume(b, out var opening))
            {
                bool roofMount = b.Model == BuildingModel.Factory && b.Style % 3 == 2;
                // Rear risers leave the roof profiles and the loading apron clear.
                float baseY = roofMount ? size.y + .18f : .06f;
                var foot = new Vector3(opening.x, baseY, opening.z);
                mesh.AddCylinder(foot, .12f, .11f, opening.y - foot.y - .08f,
                    full ? 8 : 5, VnDarkMetal, false, VnDarkMetal);
                mesh.AddCylinder(opening - Vector3.up * .08f, .15f, .15f, .08f, full ? 8 : 5,
                    VnTankSilver, true, VnDarkMetal);
            }
            if (b.Level < 2) return;

            float front = body.z + size.z * .5f;
            float officeW = size.x * .72f;
            const float officeH = 2.35f, officeD = 1.90f;
            var office = new Vector3(body.x, size.y - .14f + officeH * .5f, front - .48f);
            var officeSize = new Vector3(officeW, officeH, officeD);
            mesh.AddBox(office, officeSize, WorkshopNavy, WorkshopCladding,
                wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Panel);
            mesh.AddFacadeRect(office, officeSize, 0, -officeW * .46f, officeW * .46f,
                office.y - .77f, office.y + .88f, VnOfficeBlueGlass, BuildingSurface.Glazing);
            if (full)
            {
                for (int i = -1; i <= 1; i++)
                    mesh.AddBox(new Vector3(office.x + i * officeW * .23f, office.y + .055f, office.z + officeD * .5f + .026f),
                        new Vector3(.055f, 1.68f, .07f), WorkshopNavy, WorkshopNavy);
            }
            mesh.AddFacadeRect(office, officeSize, 0, -officeW * .36f, officeW * .36f,
                office.y - .99f, office.y - .85f, VnPaintWhite, BuildingSurface.NightSignage);

            // The guides leave the front approach to the loading doors open.
            float apronStart = front + .30f;
            float apronEnd = b.Depth * .5f - .32f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float line = body.x + sign * Mathf.Min(1.43f, size.x * .29f);
                mesh.AddFlatQuad(line - .042f, apronStart, line + .042f, apronEnd, .078f, WorkshopYardPaint);
            }

            float officeRoof = office.y + officeH * .5f;
            if (b.Level >= 3)
            {
                // The mezzanine's flat roof gives all nine roof profiles the same mounting surface.
                int panels = full ? 2 : 1;
                for (int i = 0; i < panels; i++)
                {
                    float px = office.x + ((i + .5f) / panels - .5f) * officeW;
                    AddSolarPanel(mesh, new Vector3(px, officeRoof, office.z), officeW * .88f / panels, 1.55f, .40f);
                }
                AddSmallIndustrialGreenEdge(mesh, b, full);
                return;
            }

            // Mount the tank and ventilator on the flat mezzanine roof, away from the production equipment.
            mesh.AddCylinder(new Vector3(office.x - officeW * .25f, officeRoof, office.z), .35f, .35f, .70f,
                full ? 10 : 6, VnTankSilver, true, TankSteel);
            var vent = new Vector3(office.x + officeW * .25f, officeRoof, office.z);
            int segments = full ? 8 : 5;
            mesh.AddCylinder(vent, .17f, .17f, .18f, segments, VnTankSilver, false, VnTankSilver);
            mesh.AddCylinder(vent + Vector3.up * .18f, .19f, .29f, .13f, segments, VnTankSilver, false, VnTankSilver);
            mesh.AddCylinder(vent + Vector3.up * .31f, .29f, .12f, .13f, segments, TankSteel, true, VnTankSilver);
        }

        private static void AddSmallIndustrialGreenEdge(MeshBuilder mesh, in BuildingEntity b, bool full)
        {
            // Keep the gate and side storage clear by planting along the front corners.
            float halfW = b.Width * .5f;
            float z = b.Depth * .5f - .44f;
            float bedW = Mathf.Min(1.65f, b.Width * .10f);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (halfW - bedW * .5f - .19f);
                mesh.AddBox(new Vector3(x, .13f, z), new Vector3(bedW, .23f, .67f),
                    KcnPlinth, WorkshopFern, wallSurface: BuildingSurface.Masonry);
                if (full)
                    for (int i = -1; i <= 1; i++)
                    {
                        float plantX = x + i * bedW * .29f;
                        mesh.AddCylinder(new Vector3(plantX, .23f, z), bedW * .20f, bedW * .12f, .26f, 5,
                            WorkshopFern, true, VnTreeCrown);
                    }
                mesh.AddBox(new Vector3(x, .59f, z + .27f), new Vector3(bedW, .06f, .06f), WorkshopNavy, WorkshopNavy);
                for (int post = -1; post <= 1; post += 2)
                    mesh.AddBox(new Vector3(x + post * (bedW * .5f - .06f), .34f, z + .27f),
                        new Vector3(.07f, .60f, .07f), WorkshopNavy, WorkshopNavy);
            }
        }

        private static (Color32 Wall, Color32 Roof, Color32 Trim) WorkshopPalette(int variant) => variant switch
        {
            0 => (new Color32(189, 179, 158, 255), WorkshopBlue, WorkshopBrick),
            1 => (new Color32(172, 178, 178, 255), WorkshopSteel, WorkshopBlue),
            2 => (new Color32(176, 158, 137, 255), new Color32(105, 121, 112, 255), WorkshopWood),
            3 => (new Color32(209, 193, 157, 255), WorkshopSteel, WorkshopWood),
            4 => (new Color32(218, 224, 224, 255), new Color32(136, 176, 186, 255), WorkshopBlue),
            5 => (WorkshopBrick, WorkshopCharcoal, new Color32(94, 68, 52, 255)),
            6 => (new Color32(172, 185, 180, 255), WorkshopSteel, new Color32(75, 108, 104, 255)),
            7 => (new Color32(187, 186, 176, 255), WorkshopBlue, WorkshopCharcoal),
            _ => (new Color32(169, 177, 180, 255), WorkshopSteel, WorkshopCharcoal)
        };

        private static void AddWorkshopShell(MeshBuilder mesh, Vector3 body, Vector3 size, Color32 wall,
            Color32 roof, Color32 trim, BuildingSurface wallSurface, BuildingSurface roofSurface, int variant, bool full)
        {
            float eave = size.y;
            float width = size.x, depth = size.z;
            float front = body.z + depth * .5f;
            float rear = body.z - depth * .5f;
            bool open = variant is 0 or 1;
            int doors = variant is 1 or 8 ? 2 : 1;
            if (open && full)
            {
                WorkshopBox(mesh, body.x, eave * .5f, rear + .12f, width, eave, .24f, wall, wallSurface);
                for (int i = -1; i <= 1; i += 2)
                    WorkshopBox(mesh, body.x + i * (width * .5f - .12f), eave * .5f, body.z,
                        .24f, eave, depth, wall, wallSurface);
                WorkshopBox(mesh, body.x, (eave + 2.76f) * .5f, front - .09f, width, eave - 2.76f, .18f, wall, wallSurface);
            }
            else
            {
                mesh.AddBox(body, size, wall, wall, wallSurface: wallSurface);
            }

            for (int i = 0; i < doors; i++)
            {
                float bayWidth = width / doors;
                float x = body.x + bayWidth * (i - (doors - 1) * .5f);
                float opening = bayWidth * (doors == 1 ? .58f : .84f);
                if (variant == 6 || variant == 7) opening = width * (variant == 6 ? .25f : .52f);
                if (open && full)
                {
                    float pier = (bayWidth - opening) * .5f;
                    for (int side = -1; side <= 1; side += 2)
                        WorkshopBox(mesh, x + side * (opening + pier) * .5f, 1.38f, front - .11f,
                            pier, 2.76f, .23f, wall, wallSurface);
                }
                else
                {
                    var doorColor = open ? WorkshopCharcoal : trim;
                    WorkshopBox(mesh, x, 1.31f, front + .028f, opening, 2.54f, .055f, doorColor, BuildingSurface.Panel);
                    if (full)
                        for (int rail = 1; rail <= 3; rail++)
                            WorkshopBox(mesh, x, .59f * rail, front + .061f, opening, .022f, .015f, WorkshopCharcoal);
                }
                if (full)
                {
                    for (int side = -1; side <= 1; side += 2)
                        WorkshopBox(mesh, x + side * opening * .5f, 1.36f, front - .036f, .10f, 2.67f, .20f, trim);
                    WorkshopBox(mesh, x, 2.69f, front + .027f, opening + .14f, .20f, .25f, trim);
                }
            }

            var roofBase = new Vector3(body.x, eave, body.z);
            switch (variant)
            {
                case 0:
                case 3:
                    mesh.AddGableRoof(roofBase, width, depth, .92f, .16f, roof, wall, roofSurface);
                    break;
                case 2:
                    mesh.AddGableRoof(roofBase, width, depth, .61f, .14f, roof, wall, roofSurface);
                    var monitor = new Vector3(body.x - width * .11f, eave + .63f, body.z);
                    var monitorSize = new Vector3(width * .65f, .59f, depth * .29f);
                    mesh.AddBox(monitor, monitorSize, WorkshopGlass, roof, wallSurface: BuildingSurface.Glazing);
                    mesh.AddGableRoof(monitor + Vector3.up * .295f, monitorSize.x, monitorSize.z, .23f, .13f, trim, wall, roofSurface);
                    break;
                case 7:
                    WorkshopBox(mesh, body.x, eave + .07f, body.z, width + .15f, .14f, depth + .15f, roof);
                    IndustrialMeshFactory.AddSawtoothSkylights(mesh, roofBase + new Vector3(0, .14f, -depth * .22f),
                        width, depth * .56f, .73f, full ? 3 : 2, wall, roof, roofSurface);
                    break;
                case 8:
                    IndustrialMeshFactory.AddBarrelRoof(mesh, roofBase, width, depth, .99f, wall, roof, roofSurface);
                    break;
                default:
                    WorkshopBox(mesh, body.x, eave + .09f, body.z, width + .24f, .18f, depth + .24f, roof,
                        BuildingSurface.Panel, roofSurface);
                    break;
            }
        }

        private static void AddWorkshopCanopy(MeshBuilder mesh, float x, float front, float width, float depth, float height, Color32 color)
        {
            WorkshopBox(mesh, x, height, front + depth * .5f, width, .13f, depth, color, top: BuildingSurface.Roof);
        }

        private static void AddWorkshopSign(MeshBuilder mesh, float x, float z, float y, float width,
            Color32 trim, Color32 glow, bool detail)
        {
            WorkshopBox(mesh, x, y, z, width, .34f, .12f, trim);
            mesh.AddFacadeRect(new Vector3(x, y, z), new Vector3(width, .34f, .12f), 0,
                -.38f * width, .38f * width, y - .092f, y + .092f, glow, BuildingSurface.NightSignage);
            if (detail)
                for (int i = -2; i <= 2; i++)
                    mesh.AddFacadeRect(new Vector3(x, y, z + .008f), new Vector3(width, .34f, .12f), 0,
                        width * (i * .134f - .045f), width * (i * .134f + .045f),
                        y - .027f, y + .027f, trim);
        }

        private static void AddWorkshopPallet(MeshBuilder mesh, float x, float z, float width, float depth,
            Color32 cargo)
        {
            WorkshopBox(mesh, x, .102f, z, width, .14f, depth, WorkshopWood);
            for (int i = -1; i <= 1; i += 2)
                WorkshopBox(mesh, x, .36f, z + i * depth * .245f, width * .93f, .41f, depth * .44f, cargo, BuildingSurface.Panel);
        }

        private static void AddWorkshopSilo(MeshBuilder mesh, float x, float z, bool full)
        {
            var basePoint = new Vector3(x, .04f, z);
            int sides = full ? 10 : 6;
            mesh.AddCylinder(basePoint, .54f, .54f, 2.44f, sides, WorkshopSteel, false, default);
            mesh.AddCylinder(basePoint + Vector3.up * 2.44f, .54f, .12f, .31f, sides, WorkshopSteel, true, WorkshopCharcoal);
        }

        private static void AddWorkshopHvac(MeshBuilder mesh, float x, float z, float y, bool full)
        {
            WorkshopBox(mesh, x, y + .31f, z, 1.6f, .62f, .89f, WorkshopSteel, BuildingSurface.Panel);
            if (full)
                for (int i = -1; i <= 1; i += 2)
                    mesh.AddCylinder(new Vector3(x + i * .37f, y + .62f, z), .23f, .23f, .04f, 8,
                        WorkshopSteel, true, WorkshopCharcoal);
        }

        private static void AddWorkshopTurbine(MeshBuilder mesh, float x, float z, float y)
        {
            var vent = new Vector3(x, y, z);
            mesh.AddCylinder(vent, .14f, .26f, .17f, 8, WorkshopSteel, false, default);
            mesh.AddCylinder(vent + Vector3.up * .17f, .26f, .08f, .21f, 8, WorkshopSteel, true, WorkshopSteel);
        }

        private static void AddWorkshopBikeShelter(MeshBuilder mesh, float x, float width, float halfDepth, bool full)
        {
            float shelterX = x - width * .24f;
            float shelterWidth = width * .42f;
            float shelterZ = halfDepth - 1.04f;
            WorkshopBox(mesh, shelterX, 2.14f, shelterZ, shelterWidth, .12f, 1.78f, WorkshopSteel, top: BuildingSurface.Roof);
            if (full)
                for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                    WorkshopBox(mesh, shelterX + i * shelterWidth * .45f, 1.08f, shelterZ + j * .77f,
                        .085f, 2.11f, .085f, WorkshopCharcoal);
        }

        private static void WorkshopBox(MeshBuilder mesh, float x, float y, float z, float width, float height, float depth,
            Color32 color, BuildingSurface wall = BuildingSurface.Plain, BuildingSurface top = BuildingSurface.Plain) =>
            mesh.AddBox(new Vector3(x, y, z), new Vector3(width, height, depth), color, color,
                wallSurface: wall, topSurface: top);
    }
}
