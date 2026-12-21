using System;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 VcStoneBase = new Color32(77, 77, 75, 255);
        private static readonly Color32 VcPaveStone = new Color32(177, 171, 160, 255);
        private static readonly Color32 VcConcrete = new Color32(149, 151, 147, 255);
        private static readonly Color32 VcAsphalt = new Color32(67, 72, 76, 255);
        private static readonly Color32 VcPaintWhite = new Color32(213, 215, 209, 255);
        private static readonly Color32 VcPaintYellow = new Color32(197, 174, 98, 255);
        private static readonly Color32 VcGrass = new Color32(103, 123, 82, 255);
        private static readonly Color32 VcTreeCrown = new Color32(73, 99, 71, 255);
        private static readonly Color32 VcTreeTrunk = new Color32(105, 86, 68, 255);
        private static readonly Color32 VcMarketRoofGreen = new Color32(77, 103, 94, 255);
        private static readonly Color32 VcMarketRoofDark = new Color32(58, 78, 73, 255);
        private static readonly Color32 VcMarketWall = new Color32(190, 178, 153, 255);
        private static readonly Color32 VcAwningRed = new Color32(140, 83, 75, 255);
        private static readonly Color32 VcAwningBlue = new Color32(82, 106, 123, 255);
        private static readonly Color32 VcAwningOrange = new Color32(148, 112, 72, 255);
        private static readonly Color32 VcGlassBlue = new Color32(96, 120, 134, 255);
        private static readonly Color32 VcGlassDeep = new Color32(72, 97, 111, 255);
        private static readonly Color32 VcWallWhite = new Color32(208, 207, 198, 255);
        private static readonly Color32 VcWallCream = new Color32(211, 201, 179, 255);
        private static readonly Color32 VcWallOchre = new Color32(186, 161, 127, 255);
        private static readonly Color32 VcSlateDark = new Color32(43, 47, 54, 255);
        private static readonly Color32 VcChampagne = new Color32(166, 145, 115, 255);
        private static readonly Color32 VcSupermarketBlue = new Color32(69, 91, 111, 255);
        private static readonly Color32 VcSupermarketRed = new Color32(139, 72, 64, 255);
        private static readonly Color32 VcWaterBlue = new Color32(70, 118, 129, 255);
        // The existing material treats near-zero alpha as an emissive detail.
        private static readonly Color32 VcLedWarm = new Color32(244, 219, 170, 3);
        private static readonly Color32 VcHelipadDeck = new Color32(72, 78, 84, 255);
        // Surface type 5 is reserved for illuminated night signage / storefronts on XCITY_ARCHITECTURE meshes.
        private const BuildingSurface NightSignage = (BuildingSurface)5;

        internal static void BuildVietnamCommercial(MeshBuilder mesh, BuildingModel model,
            float width, float depth, float height, bool detail, int level = 1)
        {
            mesh.SetFrame(Vector3.zero, 0);

            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;

            // Compound base apron.
            Color32 baseColor = model == BuildingModel.VnShophouseRow ? VcPaveStone : VcConcrete;
            mesh.AddFlatQuad(-halfW + 0.15f, -halfD + 0.15f, halfW - 0.15f, halfD - 0.15f, 0.04f, baseColor);

            // Rear delivery yard (aligned with VietnamCommercialLayout.DeliveryYardBounds).
            BuildCommercialDeliveryYard(mesh, width, depth, detail, model == BuildingModel.VnWholesaleMarket);

            // Front customer car parking lot (aligned with VietnamCommercialLayout.ParkingBounds).
            DrawIntegratedParking(mesh, model, width, depth, VcAsphalt, VcPaintWhite, detail);

            // Main entry driveway from road (+halfD) into compound.
            float gateX = VietnamCommercialLayout.MainGateLocalX(width);
            float gateW = width >= 96f ? 10f : 7.5f;
            mesh.AddFlatQuad(gateX - gateW * 0.5f, depth * 0.16f, gateX + gateW * 0.5f, halfD - 0.1f, 0.058f, VcAsphalt);

            switch (model)
            {
                case BuildingModel.VnWholesaleMarket:
                    BuildVnWholesaleMarket(mesh, width, depth, BuildingManagerV2.MarketHeight(model), detail, level);
                    break;
                case BuildingModel.VnSupermarket:
                    BuildVnSupermarket(mesh, width, depth, height, detail);
                    break;
                case BuildingModel.VnShophouseRow:
                    BuildVnShophouseRow(mesh, width, depth, height, detail);
                    break;
                case BuildingModel.VnShoppingPlaza:
                    BuildVnShoppingPlaza(mesh, width, depth, height, detail);
                    break;
                case BuildingModel.VnMegaMall:
                    BuildVnMegaMall(mesh, width, depth, height, detail);
                    break;
                case BuildingModel.VnGradeATower:
                    BuildVnGradeATower(mesh, width, depth, height, detail);
                    break;
            }
        }

        private static void BuildCommercialDeliveryYard(MeshBuilder mesh, float width, float depth, bool detail, bool wholesale)
        {
            VietnamCommercialLayout.DeliveryYardBounds(width, depth, out float x0, out float x1, out float z0, out float z1);
            mesh.AddFlatQuad(x0, z0, x1, z1, 0.06f, VcAsphalt);

            // Side service lane connecting rear delivery yard to front road along left perimeter.
            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;
            mesh.AddFlatQuad(-halfW + 0.8f, z0, -halfW + 4.8f, halfD - 0.1f, 0.056f, VcAsphalt);

            if (wholesale)
            {
                AddWholesaleDock(mesh, (x0 + x1) * .5f, z1, detail);
                return;
            }
            if (!detail) return;
            // Striped loading dock apron & safety bollards.
            float dockCx = (x0 + x1) * 0.5f;
            mesh.AddFlatQuad(dockCx - 3.5f, z1 - 0.25f, dockCx + 3.5f, z1 + 0.25f, 0.075f, VcPaintYellow);
            // Place the wall behind the opening so the shutters sit inside framed dock bays.
            float dockFront = z1 + .80f;
            mesh.AddBox(new Vector3(dockCx, 1.64f, dockFront + .79f),
                new Vector3(7.2f, 3.28f, 1.10f), VcConcrete, VcStoneBase, wallSurface: BuildingSurface.Panel);
            mesh.AddBox(new Vector3(dockCx, 3.41f, dockFront - .45f),
                new Vector3(7.5f, .20f, 1.50f), VcSlateDark, VcConcrete, bottom: true);
            for (int bay = -1; bay <= 1; bay += 2)
            {
                float x = dockCx + bay * 1.71f;
                mesh.AddBox(new Vector3(x, 1.75f, dockFront + .21f),
                    new Vector3(2.54f, 2.56f, .05f), VcSlateDark, VcSlateDark, wallSurface: BuildingSurface.Panel);
                for (int slat = 1; slat <= 5; slat++)
                    mesh.AddBox(new Vector3(x, .53f + slat * .4f, dockFront + .17f),
                        new Vector3(2.37f, .032f, .045f), VcConcrete, VcConcrete);
                for (int edge = -1; edge <= 1; edge += 2)
                    mesh.AddBox(new Vector3(x + edge * 1.34f, .72f, dockFront - .03f),
                        new Vector3(.20f, .52f, .34f), VcSlateDark, VcSlateDark);
            }
        }

        private static void AddWholesaleDock(MeshBuilder mesh, float cx, float apron, bool detail)
        {
            // The hall core reaches 60 cm from the apron. Keep both shutters on the yard side.
            var dock = new VcFacade(cx, apron + .54f, 7.2f, 0, 1);
            dock.Bar(mesh, 0, 1.64f, -.55f, 7.2f, 3.28f, 1.10f, VcConcrete);
            dock.Bar(mesh, 0, 3.41f, .19f, 7.5f, .26f, 1.50f, VcMarketRoofDark);
            if (detail)
                mesh.AddFlatQuad(cx - 3.5f, apron - .25f, cx + 3.5f, apron + .25f, .075f, VcPaintYellow);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 1.71f;
                dock.Face(mesh, x - 1.27f, x + 1.27f, .47f, 3.03f, .10f, VcGlassDeep, VcSlateDark);
                if (!detail) continue;
                for (int i = 1; i <= 5; i++)
                {
                    float y = .53f + i * .4f;
                    dock.Face(mesh, x - 1.18f, x + 1.18f, y, y + .04f, .12f, VcConcrete, VcConcrete);
                }
                for (int edge = -1; edge <= 1; edge += 2)
                    dock.Bar(mesh, x + edge * 1.38f, .72f, .18f, .18f, .52f, .38f, VcPaintYellow);
            }
            if (!detail) return;
            for (int i = -1; i <= 1; i++)
                dock.Bar(mesh, i * 3.25f, 1.65f, .10f, .24f, 3.22f, .24f, VcStoneBase);
        }

        private static void AddWholesaleReceiving(MeshBuilder mesh, VcFacade rear, float x, float half, bool detail)
        {
            rear.Bar(mesh, x, 1.82f, .20f, half * 2, 2.92f, .22f, VcGlassDeep);
            rear.Bar(mesh, x, 3.61f, .46f, half * 2 + .52f, .20f, .96f, VcMarketRoofGreen);
            rear.Face(mesh, x - half, x + half, 5.05f, 5.94f, .04f, VcGlassBlue, VcSlateDark);
            rear.Face(mesh, x - half * .5f, x + half * .5f, 3.35f, 3.48f, .16f, VcLedWarm, VcLedWarm, NightSignage);
            if (!detail) return;
            for (int i = 1; i <= 5; i++)
            {
                float y = .45f + i * .46f;
                rear.Face(mesh, x - half, x + half, y, y + .045f, .33f, VcConcrete, VcConcrete);
            }
            for (int side = -1; side <= 1; side += 2)
                rear.Bar(mesh, x + side * (half + .12f), 1.81f, .26f, .21f, 3.37f, .36f, VcStoneBase);
        }

        private static void BuildVnWholesaleMarket(MeshBuilder mesh, float width, float depth, float height, bool detail, int level)
        {
            float hallW = width * .52f, hallD = depth * .44f, cz = -depth * .04f;
            float front = cz + hallD * .5f, wallH = Math.Max(5.8f, height * .56f);
            const float lobby = 4.02f;

            AddVcLobby(mesh, hallW, hallD, cz, lobby, 8.5f, 1.85f, VcMarketRoofDark, detail);
            mesh.AddBox(new Vector3(0, (wallH + lobby) * .5f, cz), new Vector3(hallW, wallH - lobby, hallD),
                VcMarketWall, VcConcrete, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            AddVcVault(mesh, hallW, hallD, cz, wallH, detail ? 10 : 6);
            float ridge = wallH + 2.75f;
            mesh.AddBox(new Vector3(0, ridge + .39f, cz), new Vector3(hallW * .76f, .85f, 2.7f),
                VcGlassBlue, VcSlateDark, wallSurface: BuildingSurface.Glazing, topSurface: BuildingSurface.Roof);
            mesh.AddGableRoof(new Vector3(0, ridge + .82f, cz), hallW * .76f, 2.7f, .42f, .19f,
                VcMarketRoofGreen, VcMarketRoofDark);
            AddVcSign(mesh, 0, lobby + .82f, front, 8.2f, 1.03f, VcMarketWall, detail);

            var rear = new VcFacade(0, cz, hallW, hallD, 1);
            AddWholesaleReceiving(mesh, rear, -5.05f, 1.62f, detail);
            AddWholesaleReceiving(mesh, rear, 0, 2.48f, detail);
            AddWholesaleReceiving(mesh, rear, 7.85f, 3.47f, detail);

            // Service stalls on each side and a sheltered motorbike row in the clear strip beside the driveway.
            float kioskX = hallW * .5f + 3.93f, kioskD = hallD * .86f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                // Set back the left row so even the level-three counter clears the 4 m lane.
                float cx = sign * kioskX + (sign < 0 ? .66f : 0);
                mesh.AddBox(new Vector3(cx, 1.82f, cz), new Vector3(4.65f, 3.64f, kioskD),
                    VcWallCream, VcConcrete, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
                mesh.AddGableRoof(new Vector3(cx, 3.64f, cz), 4.65f, kioskD, .84f, .16f,
                    VcMarketRoofDark, VcWallCream);
                int side = sign < 0 ? 3 : 2;
                var vents = new VcFacade(0, cz, hallW, hallD, side);
                var shop = new VcFacade(cx, cz, 4.65f, kioskD, 0);
                var staff = new VcFacade(cx, cz, 4.65f, kioskD, 1);
                shop.Bar(mesh, 0, 1.84f, .07f, 3.02f, 1.84f, .18f, VcGlassDeep);
                staff.Bar(mesh, 0, 1.41f, .08f, 1.76f, 2.64f, .20f, VcMarketRoofDark);
                shop.Bar(mesh, 0, 2.92f, .32f, 3.56f, .19f, .70f, VcAwningRed, NightSignage);
                staff.Bar(mesh, 0, 2.91f, .26f, 2.08f, .15f, .56f, VcMarketRoofGreen);
                if (detail)
                {
                    shop.Bar(mesh, 0, .94f, .26f, 3.26f, .14f, .55f, VcWallOchre);
                    shop.Bar(mesh, 0, 1.89f, .15f, .10f, 1.76f, .16f, VcWallCream);
                    staff.Face(mesh, -.65f, .65f, 1.83f, 2.46f, .21f, VcGlassBlue, VcSlateDark);
                }
                int ventCount = detail ? 3 : 2;
                for (int bay = 0; bay < ventCount; bay++)
                {
                    float u = (bay - (ventCount - 1) * .5f) * (detail ? 4.68f : 6.3f);
                    vents.Bar(mesh, u, 5.43f, .08f, 3.96f, 1.08f, .20f, VcGlassDeep);
                    if (detail)
                        vents.Bar(mesh, u, 5.42f, .22f, 4.02f, .10f, .18f, VcConcrete);
                }
                var stalls = new VcFacade(cx, cz, 4.65f, kioskD, side);
                int count = detail ? 4 : 2;
                for (int i = 0; i < count; i++)
                {
                    float span = kioskD / count;
                    float u = (i + .5f) * span - kioskD * .5f;
                    Color32 awning = i % 2 == 0 ? VcAwningBlue : VcAwningRed;
                    stalls.Face(mesh, u - span * .40f, u + span * .40f, .25f, 2.6f, .015f,
                        VcStoneBase, VcGlassDeep, BuildingSurface.Glazing);
                    stalls.Bar(mesh, u, 2.70f, .48f, span * .90f, .20f, 1.06f, awning, NightSignage);
                    if (!detail) continue;
                    stalls.Bar(mesh, u, 1.44f, .22f, .10f, 2.45f, .43f, VcSlateDark);
                    if (level >= 2)
                        stalls.Bar(mesh, u, .51f, .74f, span * .72f, .90f, .60f, VcWallOchre);
                    if (level >= 3)
                        stalls.Bar(mesh, u, 2.54f, .84f, span * .66f, .12f, .15f, LandmarkWarmGlow, NightSignage);
                }
            }
            AddSimpleMotorbikeShed(mesh, -width * .355f, depth * .367f, width * .068f, 6.6f, VcMarketRoofGreen, detail);
            if (detail)
            {
                float loadingZ = -depth * .34f;
                for (int i = 0; i < 4; i++)
                {
                    float x = width * .12f + i * 2.05f, stackH = .61f + i % 3 * .30f;
                    mesh.AddBox(new Vector3(x, stackH * .5f, loadingZ), new Vector3(1.62f, stackH, 1.36f),
                        i % 2 == 0 ? VcWallOchre : VcMarketRoofDark, VcPaveStone, wallSurface: BuildingSurface.Panel);
                    mesh.AddBox(new Vector3(x, .10f, loadingZ), new Vector3(1.78f, .14f, 1.50f),
                        VcAwningOrange, VcWallOchre);
                }
            }
        }

        private static void AddVcVault(MeshBuilder mesh, float width, float depth, float cz, float y, int panels)
        {
            const float lip = .46f;
            float ex = width * .5f, hz = depth * .5f + lip;
            for (int i = 0; i < panels; i++)
            {
                float a = -1f + 2f * i / panels, b = -1f + 2f * (i + 1) / panels;
                float z0 = cz + a * hz, z1 = cz + b * hz;
                float y0 = y + .10f + (1f - a * a) * 2.64f;
                float y1 = y + .10f + (1f - b * b) * 2.64f;
                Vector3 left0 = new Vector3(-ex - lip, y0, z0), left1 = new Vector3(-ex - lip, y1, z1);
                mesh.AddQuad(left0, left1, new Vector3(ex + lip, y1, z1), new Vector3(ex + lip, y0, z0), Vector3.up,
                    i % 2 == 0 ? VcMarketRoofGreen : Darken(VcMarketRoofGreen, .88f), BuildingSurface.Roof);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    float x = sign * ex;
                    mesh.AddQuad(new Vector3(x, y, z0), new Vector3(x, y, z1),
                        new Vector3(x, y1, z1), new Vector3(x, y0, z0), Vector3.right * sign,
                        VcMarketRoofDark, BuildingSurface.Panel);
                }
            }
            for (int sign = -1; sign <= 1; sign += 2)
                mesh.AddBox(new Vector3(0, y + .025f, cz + sign * hz), new Vector3(width + .96f, .20f, .20f),
                    VcSlateDark, VcMarketRoofDark, wallSurface: BuildingSurface.Panel);
        }

        private static void BuildVnSupermarket(MeshBuilder mesh, float width, float depth, float height, bool detail)
        {
            float storeW = width * .78f, storeD = depth * .44f, cz = -depth * .04f;
            float roof = height - 2.08f, front = cz + storeD * .5f;
            const float lobby = 4.12f;
            AddVcLobby(mesh, storeW, storeD, cz, lobby, 12.0f, 2.55f, VcSupermarketBlue, detail);

            float upperH = roof - lobby;
            mesh.AddBox(new Vector3(0, (roof + lobby) * .5f, cz - .14f), new Vector3(storeW, upperH, storeD - .28f),
                VcWallWhite, VcConcrete, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
            AddVcParapet(mesh, 0, cz, roof, storeW, storeD, VcSupermarketBlue, detail);
            var wall = new VcFacade(0, cz, storeW, storeD, 0);
            for (int sign = -1; sign <= 1; sign += 2)
                wall.Bar(mesh, sign * storeW * .33f, lobby + upperH * .50f, .08f,
                    storeW * .20f, upperH, .38f, VcWallCream);
            int fins = detail ? 10 : 4;
            for (int i = 0; i < fins; i++)
            {
                float x = storeW * ((i + .5f) / fins - .5f);
                wall.Bar(mesh, x, lobby + upperH * .44f, .26f, .16f, upperH * .82f, .55f, VcSupermarketBlue);
            }
            AddVcSign(mesh, 0, lobby + upperH * .57f, front + .28f, storeW * .34f, 1.72f, VcSupermarketRed, detail);

            AddSimpleMotorbikeShed(mesh, -width * .357f, depth * .366f, width * .068f, 6.0f, VcSupermarketBlue, detail);
            if (detail)
            {
                AddVcMechanicalPlant(mesh, storeW * .29f, roof, cz - 1.3f, 2, false);
                for (int i = 0; i < 3; i++)
                    AddSolarPanel(mesh, new Vector3(-storeW * .32f + i * 2.7f, roof + .03f, cz + .9f), 2.35f, 1.76f, .34f);
                mesh.AddGableRoof(new Vector3(0, roof, cz), 4.8f, 3.4f, .83f, .10f,
                    VcGlassDeep, VcConcrete, BuildingSurface.Glazing);
            }
        }

        private static void BuildVnShophouseRow(MeshBuilder mesh, float width, float depth, float height, bool detail)
        {
            const int units = 8;
            const float podium = 4.08f;
            float total = width - 4.0f, unitW = total / units, unitD = depth * .38f, cz = -depth * .04f;
            float front = cz + unitD * .5f, parkingEdge = depth * .22f;
            float gate = VietnamCommercialLayout.MainGateLocalX(width);
            mesh.AddFlatQuad(-width * .48f, front, width * .48f, parkingEdge, .068f, VcPaveStone);

            for (int i = 0; i < units; i++)
            {
                float x = (i + .5f) * unitW - total * .5f;
                int form = i % 3;
                int floors = form == 1 ? 4 : 3;
                float storey = Mathf.Clamp((height - podium - 1.74f) / 4f, 3.04f, 3.32f);
                float wallH = podium + storey * floors;
                Color32 wall = form == 0 ? VcWallCream : form == 1 ? VcWallWhite : VcWallOchre;
                Color32 canopy = form == 0 ? VcAwningBlue : form == 1 ? VcAwningRed : VcMarketRoofGreen;

                float facadeW = unitW - .16f;
                mesh.AddBox(new Vector3(x, wallH * .5f, cz - .15f), new Vector3(facadeW, wallH, unitD - .30f),
                    wall, VcConcrete, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
                var face = new VcFacade(x, cz, facadeW, unitD, 0);
                face.Bar(mesh, 0, .19f, -.11f, facadeW, .38f, .34f, VcStoneBase);
                AddVcCurtainGrid(mesh, face, .38f, podium - .38f, 1, detail ? 3 : 2, VcGlassBlue, wall, detail);
                face.Bar(mesh, 0, podium - .16f, .66f, facadeW * .89f, .20f, 1.72f, canopy, NightSignage);
                face.Face(mesh, -facadeW * .41f, facadeW * .41f, podium + .02f, podium + .56f, .04f,
                    Darken(canopy, .78f), canopy, NightSignage);
                for (int side = -1; side <= 1; side += 2)
                    face.Bar(mesh, side * facadeW * .46f, podium * .53f, -.04f, .36f, podium * .93f, .44f, VcStoneBase);

                for (int floor = 0; floor < floors; floor++)
                {
                    float y = podium + floor * storey;
                    AddVcShopWindow(mesh, face, y, storey, wall, form, floor, detail);
                }
                AddVcShopRoof(mesh, x, cz, wallH, facadeW, unitD, form, detail);
                if (detail && i % 2 == 0 && Math.Abs(x - gate) > 5.6f)
                {
                    float z = (front + parkingEdge) * .5f;
                    mesh.AddBox(new Vector3(x, .19f, z), new Vector3(1.76f, .38f, 1.02f),
                        VcStoneBase, VcGrass, wallSurface: BuildingSurface.Masonry);
                    AddCommercialTree(mesh, x, z, 3.4f, .38f);
                }
            }
        }

        private static void AddVcShopWindow(MeshBuilder mesh, VcFacade face, float y, float storey, Color32 wall,
            int form, int floor, bool detail)
        {
            float span = face.Span, half = span * .5f;
            float mid = form == 2 ? span * .08f : 0f;
            float left = mid - span * .28f, right = mid + span * .28f;
            float sill = y + .57f, lintel = y + storey - .44f, top = y + storey;

            face.Face(mesh, -half, left, sill, lintel, .015f, Darken(wall, .90f), wall, BuildingSurface.Masonry);
            face.Face(mesh, right, half, sill, lintel, .015f, Darken(wall, .90f), wall, BuildingSurface.Masonry);
            face.Face(mesh, -half, half, y, sill, .015f, Darken(wall, .84f), wall, BuildingSurface.Masonry);
            face.Face(mesh, -half, half, lintel, top, .015f, wall, Darken(wall, .87f), BuildingSurface.Masonry);
            Color32 pane = (floor + form) % 3 == 0 ? VcGlassBlue : VcGlassDeep;
            face.Face(mesh, left, right, sill, lintel, -.21f, pane, Darken(pane, .83f), BuildingSurface.Glazing);

            face.Bar(mesh, mid, sill - .025f, -.015f, span * .61f, .11f, .55f, VcStoneBase);
            if (!detail) return;
            for (int side = -1; side <= 1; side += 2)
            {
                face.Bar(mesh, mid + side * (right - left) * .50f, (sill + lintel) * .5f, -.09f,
                    .15f, lintel - sill, .31f, VcSlateDark);
                face.Bar(mesh, mid + side * (right - left) * .19f, (sill + lintel) * .5f, -.10f,
                    .075f, lintel - sill, .20f, VcSlateDark);
            }
            face.Bar(mesh, mid, lintel - .51f, -.11f, right - left, .085f, .20f, VcSlateDark);

            bool balcony = form == 0 || (form == 1 && floor < 2) || (form == 2 && floor == 1);
            if (!balcony) return;
            float bw = span * .68f;
            face.Bar(mesh, mid, y + .39f, .57f, bw, .21f, 1.22f, wall);
            face.Bar(mesh, mid, y + 1.33f, 1.13f, bw, .065f, .08f, VcSlateDark);
            face.Face(mesh, mid - bw * .49f, mid + bw * .49f, y + .56f, y + 1.30f, 1.10f,
                Darken(VcGlassBlue, .83f), VcGlassBlue, BuildingSurface.Panel);
            for (int side = -1; side <= 1; side += 2)
                face.Bar(mesh, mid + side * bw * .48f, y + .91f, .61f, .085f, .82f, 1.12f, VcSlateDark);
        }

        private static void AddVcShopRoof(MeshBuilder mesh, float x, float z, float y, float width, float depth,
            int form, bool detail)
        {
            mesh.AddBox(new Vector3(x, y, z), new Vector3(width + .14f, .20f, depth + .40f),
                VcStoneBase, VcSlateDark, wallSurface: BuildingSurface.Panel);
            if (form == 2)
            {
                AddVcParapet(mesh, x, z, y + .10f, width - .26f, depth, VcWallOchre, detail);
                if (detail) AddVcMechanicalPlant(mesh, x, y + .1f, z - depth * .18f, 1, false);
                return;
            }
            AddHipRoof(mesh, new Vector3(x, y + .10f, z), width, depth - .22f, form == 0 ? 1.32f : 1.61f,
                form == 0 ? VcMarketRoofDark : VcHelipadDeck);
        }

        private static void BuildVnShoppingPlaza(MeshBuilder mesh, float width, float depth, float height, bool detail)
        {
            float podiumW = width * 0.76f, podiumD = depth * 0.46f, cz = -depth * 0.04f;
            float roof = height - 2.60f, front = cz + podiumD * .5f;
            const float lobby = 4.18f;

            AddVcLobby(mesh, podiumW, podiumD, cz, lobby, 21f, 4.4f, VcChampagne, detail);
            AddVcCurtainVolume(mesh, new Vector3(0, lobby, cz), podiumW, podiumD, roof - lobby, 5,
                VcGlassBlue, VcChampagne, detail);
            AddVcParapet(mesh, 0, cz, roof, podiumW, podiumD, VcConcrete, detail);

            float atriumW = podiumW * .43f, atriumD = podiumD * .49f;
            mesh.AddBox(new Vector3(0, roof + .38f, cz), new Vector3(atriumW, .76f, atriumD),
                VcChampagne, VcSlateDark, wallSurface: BuildingSurface.Panel);
            mesh.AddGableRoof(new Vector3(0, roof + .76f, cz), atriumW, atriumD, 1.64f, .12f,
                VcGlassDeep, VcGlassBlue, BuildingSurface.Glazing);
            mesh.AddBox(new Vector3(0, roof + 2.39f, cz), new Vector3(atriumW + .26f, .16f, .18f),
                VcSlateDark, VcConcrete, wallSurface: BuildingSurface.Panel);

            AddVcSign(mesh, -podiumW * .24f, lobby + 4.8f, front, 11.6f, 2.7f, VcChampagne, detail);
            AddVcSign(mesh, 0, roof - .75f, front, 14f, .82f, VcWallCream, detail);
            if (detail)
            {
                AddVcMechanicalPlant(mesh, podiumW * .33f, roof, cz - podiumD * .17f, 2, true);
                AddVcForecourt(mesh, width, depth, front, podiumW * .43f, centeredParking: false);
            }
        }

        private static void BuildVnMegaMall(MeshBuilder mesh, float width, float depth, float height, bool detail)
        {
            float mallW = width * .84f, mallD = depth * .42f, cz = -depth * .06f;
            float roof = height - .74f, front = cz + mallD * .5f;
            const float lobby = 4.25f;

            AddVcLobby(mesh, mallW, mallD, cz, lobby, 25f, 3.8f, VcMarketRoofDark, detail);
            float atriumW = mallW * .33f, atriumD = mallD * .55f;
            float wingW = (mallW - atriumW) * .5f, wingH = roof - lobby - 2.30f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float wingX = sign * (atriumW + wingW) * .5f;
                mesh.AddBox(new Vector3(wingX, lobby + wingH * .5f, cz - .145f), new Vector3(wingW, wingH, mallD - .29f),
                    VcWallWhite, VcConcrete, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
                AddVcParapet(mesh, wingX, cz, lobby + wingH, wingW, mallD, VcWallCream, detail);
                AddVcRibbonFacade(mesh, wingX, front, wingW, lobby, wingH, detail);
            }

            float atriumZ = front - atriumD * .5f + .34f;
            AddVcCurtainVolume(mesh, new Vector3(0, lobby, atriumZ), atriumW, atriumD, roof - lobby, 4,
                VcGlassBlue, VcSlateDark, detail);
            // A lower service volume steps down behind the public atrium.
            float rearD = mallD - atriumD;
            mesh.AddBox(new Vector3(0, lobby + wingH * .5f, cz - atriumD * .5f),
                new Vector3(atriumW, wingH, rearD), VcWallCream, VcConcrete,
                wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            AddVcParapet(mesh, 0, atriumZ, roof, atriumW, atriumD, VcSlateDark, detail);
            AddVcSign(mesh, 0, roof - .68f, front + .34f, 14f, .90f, VcWallCream, detail);

            AddSimpleMotorbikeShed(mesh, width * .36f, depth * .30f, width * .18f, depth * .24f, VcSlateDark, detail);
            if (detail)
            {
                AddVcMechanicalPlant(mesh, -mallW * .30f, lobby + wingH, cz - mallD * .22f, 3, true);
                AddVcMechanicalPlant(mesh, mallW * .30f, lobby + wingH, cz - mallD * .22f, 3, false);
                for (int i = 0; i < 4; i++)
                    AddSolarPanel(mesh, new Vector3(mallW * .22f + i * 2.65f, lobby + wingH + .05f, cz + mallD * .20f),
                        2.35f, 1.70f, .38f);
                AddVcForecourt(mesh, width, depth, front, mallW * .44f, centeredParking: true);
            }
        }

        private static void BuildVnGradeATower(MeshBuilder mesh, float width, float depth, float height, bool detail)
        {
            float podiumW = width * .74f, podiumD = depth * .44f, cz = -depth * .05f;
            float front = cz + podiumD * .5f;
            const float lobby = 4.24f, podiumRoof = 16f;
            AddVcLobby(mesh, podiumW, podiumD, cz, lobby, 16f, 4.2f, VcChampagne, detail);
            AddVcCurtainVolume(mesh, new Vector3(0, lobby, cz), podiumW, podiumD, podiumRoof - lobby, 4,
                VcGlassBlue, VcWallCream, detail);
            AddVcParapet(mesh, 0, cz, podiumRoof, podiumW, podiumD, VcWallCream, detail);

            float towerW = width * .38f, towerD = depth * .30f;
            float roof = Math.Max(56f, height), shaftH = roof - podiumRoof - 6.60f;
            float upperW = towerW - 3.20f, upperD = towerD - 2f;
            int floors = Mathf.RoundToInt(shaftH / 3.15f);
            AddVcCurtainVolume(mesh, new Vector3(0, podiumRoof, cz), towerW, towerD, shaftH, floors,
                VcGlassDeep, VcSlateDark, detail);
            AddVcParapet(mesh, 0, cz, podiumRoof + shaftH, towerW, towerD, VcSlateDark, detail);
            AddVcCurtainVolume(mesh, new Vector3(0, podiumRoof + shaftH, cz), upperW, upperD, 6.20f, 2,
                VcGlassBlue, VcChampagne, detail);
            AddVcParapet(mesh, 0, cz, roof - .40f, upperW, upperD, VcSlateDark, detail);

            var crown = new VcFacade(0, cz, upperW, upperD, 0);
            crown.Face(mesh, -upperW * .5f, upperW * .5f, roof - .68f, roof - .56f, .08f, VcLedWarm, VcLedWarm);
            AddVcHelipad(mesh, cz, roof, Math.Min(towerW, towerD) * .66f, detail);

            // Keep the existing roundabout and fountain position clear of the street gate.
            float roundX = -width * .14f, roundZ = depth * .30f;
            mesh.AddFlatQuad(roundX - 9f, roundZ - 6.5f, roundX + 9f, roundZ + 6.5f, .064f, VcAsphalt);
            mesh.AddCylinder(new Vector3(roundX, .08f, roundZ), 2.58f, 2.45f, .52f, detail ? 14 : 8,
                VcWallCream, true, VcWaterBlue);
            if (!detail) return;
            mesh.AddCylinder(new Vector3(roundX, .60f, roundZ), .32f, .23f, .34f, 7, VcSlateDark, true, VcConcrete);
            AddVcMechanicalPlant(mesh, podiumW * .34f, podiumRoof, cz - podiumD * .18f, 2, true);
            AddVcMechanicalPlant(mesh, -upperW * .35f, roof - .4f, cz - upperD * .31f, 1, false);
            AddVcForecourt(mesh, width, depth, front, podiumW * .45f, centeredParking: false);
        }

        // A glass volume anchors its tessellated facade to a solid core, with a distinct wall plane for the pane
        // and continuously modeled projections for the sill, mullions and floor edges.
        private static void AddVcCurtainVolume(MeshBuilder mesh, Vector3 foot, float width, float depth,
            float height, int floors, Color32 glass, Color32 cladding, bool detail)
        {
            mesh.AddBox(foot + Vector3.up * (height * .5f), new Vector3(width - .56f, height, depth - .56f),
                Darken(cladding, .68f), VcConcrete, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
            for (int side = 0; side < 4; side++)
            {
                var face = new VcFacade(foot.x, foot.z, width, depth, side);
                int bays = Math.Clamp(Mathf.RoundToInt(face.Span / 3.25f), 3, 13);
                AddVcCurtainGrid(mesh, face, foot.y, height, floors, bays, glass, cladding, detail);
            }
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    mesh.AddBox(foot + new Vector3(x * (width * .5f - .13f), height * .5f, z * (depth * .5f - .13f)),
                        new Vector3(.32f, height, .32f), VcSlateDark, cladding, wallSurface: BuildingSurface.Panel);
        }

        private static void AddVcCurtainGrid(MeshBuilder mesh, VcFacade face, float y, float height,
            int floors, int bays, Color32 glass, Color32 cladding, bool detail)
        {
            // Distant meshes keep floor rhythm and glass variety without the full close-up grid.
            int rows = detail ? floors : Math.Min(floors, 5);
            int cols = detail ? bays : Math.Min(bays, 4);
            float stepX = face.Span / cols, stepY = height / rows;
            float left = -face.Span * .5f, right = face.Span * .5f;
            float mullion = detail ? .095f : .16f;
            float floorBand = detail ? .24f : .42f;

            for (int row = 0; row < rows; row++)
            {
                float floor = y + row * stepY;
                face.Face(mesh, left, right, floor, floor + floorBand, -.17f, Darken(cladding, .68f), cladding,
                    BuildingSurface.Panel);
                for (int col = 0; col < cols; col++)
                {
                    float x = left + stepX * col;
                    int tint = (row * 13 + col * 7 + face.Index * 3) % 6;
                    Color32 pane = tint >= 3 ? glass : Darken(glass, .82f + tint * .05f);
                    if (detail && row >= 1 && (row * 19 + col * 11 + face.Index) % 11 == 0)
                    {
                        pane = new Color32(149, 134, 103, 3);
                    }
                    face.Face(mesh, x + mullion * .5f, x + stepX - mullion * .5f, floor + floorBand,
                        floor + stepY, -.17f, pane, Darken(pane, .81f), BuildingSurface.Glazing);
                }

                if (detail)
                    face.Bar(mesh, 0f, floor + floorBand - .08f, -.05f, face.Span, .11f, .35f, cladding);
            }

            for (int col = 0; col <= cols; col++)
            {
                float x = left + stepX * col;
                if (detail)
                    face.Bar(mesh, x, y + height * .5f, -.07f, mullion, height, .28f, VcSlateDark);
                else
                    face.Face(mesh, x - mullion * .5f, x + mullion * .5f, y, y + height, -.10f,
                        VcSlateDark, VcSlateDark, BuildingSurface.Panel);
            }
        }

        private static void AddVcLobby(MeshBuilder mesh, float width, float depth, float cz, float height,
            float canopyW, float projection, Color32 accent, bool detail)
        {
            float front = cz + depth * .5f;
            mesh.AddBox(new Vector3(0, .23f, cz), new Vector3(width, .46f, depth), VcStoneBase, VcPaveStone,
                wallSurface: BuildingSurface.Masonry);
            // Set the core 32 cm behind the glazing datum. Exterior columns carry the overhanging slab.
            mesh.AddBox(new Vector3(0, height * .5f, cz - .22f), new Vector3(width - .36f, height, depth - .20f),
                VcWallCream, VcConcrete, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            var face = new VcFacade(0, cz, width, depth, 0);
            AddVcCurtainGrid(mesh, face, .46f, height - .46f, 1,
                Mathf.Clamp(Mathf.RoundToInt(width / 3.65f), 3, 13), VcGlassBlue, accent, detail);
            mesh.AddBox(new Vector3(0, height - .12f, front + projection * .48f), new Vector3(canopyW, .30f, projection),
                accent, accent, bottom: true, wallSurface: NightSignage, topSurface: BuildingSurface.Roof);
            mesh.AddBox(new Vector3(0, height - .31f, front + projection * .48f),
                new Vector3(canopyW * .98f, .08f, projection * .98f), VcStoneBase, VcStoneBase, bottom: true);
            mesh.AddBox(new Vector3(0, .10f, front + .56f), new Vector3(canopyW, .20f, 1.12f),
                VcStoneBase, VcPaveStone, wallSurface: BuildingSurface.Masonry);
            for (int sign = -1; sign <= 1; sign += 2)
                mesh.AddBox(new Vector3(sign * canopyW * .41f, height * .46f, front - .02f),
                    new Vector3(.52f, height * .92f, .62f), VcStoneBase, VcChampagne, wallSurface: BuildingSurface.Masonry);
            if (detail)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                    mesh.AddBox(new Vector3(sign * canopyW * .32f, height - .38f, front + projection * .70f),
                        new Vector3(canopyW * .11f, .05f, .11f), VcLedWarm, VcSlateDark, bottom: true);
            }
        }

        private static void AddVcParapet(MeshBuilder mesh, float x, float z, float y,
            float width, float depth, Color32 color, bool detail)
        {
            const float h = .62f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float px = x + sign * (width * .5f - .20f), pz = z + sign * (depth * .5f - .20f);
                mesh.AddBox(new Vector3(x, y + h * .5f - .03f, pz), new Vector3(width, h, .28f),
                    Darken(color, .83f), color, wallSurface: BuildingSurface.Masonry);
                mesh.AddBox(new Vector3(px, y + h * .5f - .03f, z), new Vector3(.28f, h, depth - .43f),
                    Darken(color, .83f), color, wallSurface: BuildingSurface.Masonry);
                if (!detail) continue;
                mesh.AddBox(new Vector3(x, y + h, pz), new Vector3(width + .08f, .12f, .43f),
                    VcConcrete, VcPaveStone, wallSurface: BuildingSurface.Panel);
                mesh.AddBox(new Vector3(px, y + h, z), new Vector3(.43f, .12f, depth - .40f),
                    VcConcrete, VcPaveStone, wallSurface: BuildingSurface.Panel);
            }
        }

        private static void AddVcRibbonFacade(MeshBuilder mesh, float x, float front, float width,
            float baseY, float height, bool detail)
        {
            var face = new VcFacade(x, front, width, 0f, 0);
            AddVcCurtainGrid(mesh, face, baseY + height * .48f, 2.9f, 1,
                Mathf.RoundToInt(width / 4f), VcGlassBlue, VcWallWhite, detail);
            int bays = detail ? 7 : 3;
            for (int i = 0; i < bays; i++)
            {
                float px = width * ((i + .5f) / bays - .5f);
                face.Bar(mesh, px, baseY + height * .32f, .38f, detail ? .26f : .42f,
                    height * .62f, .68f, i % 3 == 0 ? VcChampagne : VcConcrete);
            }
        }

        private static void AddVcSign(MeshBuilder mesh, float x, float y, float z, float width, float height,
            Color32 highlight, bool detail)
        {
            mesh.AddBox(new Vector3(x, y, z + .10f), new Vector3(width, height, .24f),
                VcSlateDark, VcSlateDark, wallSurface: BuildingSurface.Panel);
            var fascia = new VcFacade(x, z + .22f, width, 0f, 0);
            fascia.Face(mesh, -width * .46f, width * .46f, y - height * .27f, y + height * .29f, .015f,
                Darken(highlight, .64f), highlight, NightSignage);
            if (detail)
                fascia.Face(mesh, -width * .46f, width * .46f, y - height * .31f, y - height * .24f,
                    .025f, VcLedWarm, VcLedWarm, NightSignage);
        }

        private static void AddVcMechanicalPlant(MeshBuilder mesh, float x, float roof, float z, int units, bool access)
        {
            for (int i = 0; i < units; i++)
            {
                float px = x + (i - (units - 1) * .5f) * 2.95f;
                mesh.AddBox(new Vector3(px, roof + .15f, z), new Vector3(2.66f, .30f, 1.80f),
                    VcStoneBase, VcConcrete, wallSurface: BuildingSurface.Masonry);
                mesh.AddBox(new Vector3(px, roof + .75f, z), new Vector3(2.44f, 1.02f, 1.64f),
                    VcConcrete, VcPaveStone, wallSurface: BuildingSurface.Panel);
                mesh.AddCylinder(new Vector3(px, roof + 1.26f, z), .53f, .53f, .08f, 8,
                    VcSlateDark, true, VcSlateDark);
                mesh.AddBox(new Vector3(px, roof + 1.35f, z), new Vector3(.78f, .025f, .11f),
                    VcConcrete, VcConcrete);
                mesh.AddBox(new Vector3(px, roof + .46f, z + .99f), new Vector3(.67f, .38f, .64f),
                    VcSlateDark, VcConcrete, wallSurface: BuildingSurface.Panel);
            }
            if (!access) return;
            mesh.AddBox(new Vector3(x, roof + 1.18f, z - 2.0f), new Vector3(2.3f, 2.36f, 1.65f),
                VcWallCream, VcConcrete, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            var accessFace = new VcFacade(x, z - 2.0f, 2.3f, 1.65f, 1);
            accessFace.Face(mesh, -.51f, .51f, roof + .04f, roof + 2.06f, .018f,
                VcSlateDark, VcSlateDark, BuildingSurface.Panel);
        }

        private static void AddVcHelipad(MeshBuilder mesh, float cz, float roof, float size, bool detail)
        {
            float h = size * .5f;
            mesh.AddBox(new Vector3(0, roof - .17f, cz), new Vector3(size, .48f, size),
                VcSlateDark, VcHelipadDeck, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
            float mark = roof + .084f, radius = h * .80f;
            int segments = detail ? 20 : 12;
            for (int i = 0; i < segments; i++)
            {
                float a = i * (2f * Mathf.PI / segments), b = (i + 1) * (2f * Mathf.PI / segments);
                Vector3 center = new Vector3(0, mark, cz);
                Vector3 p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Vector3 q = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b));
                mesh.AddQuad(center + p * radius, center + q * radius, center + q * (radius - .34f),
                    center + p * (radius - .34f), Vector3.up, VcPaintWhite);
            }
            float r = size * .20f;
            mesh.AddFlatQuad(-r, cz - r, -r + .56f, cz + r, mark, VcPaintWhite);
            mesh.AddFlatQuad(r - .56f, cz - r, r, cz + r, mark, VcPaintWhite);
            mesh.AddFlatQuad(-r + .56f, cz - .28f, r - .56f, cz + .28f, mark, VcPaintWhite);
            if (!detail) return;
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    mesh.AddBox(new Vector3(x * (h - .24f), roof + .16f, cz + z * (h - .24f)),
                        new Vector3(.20f, .18f, .20f), VcLedWarm, VcLedWarm, wallSurface: BuildingSurface.Panel);
        }

        private static void AddVcForecourt(MeshBuilder mesh, float width, float depth, float front, float planterX,
            bool centeredParking)
        {
            float forecourtBack = front + .40f;
            float forecourtFront = Math.Max(forecourtBack, depth * (centeredParking ? .16f : .21f));
            if (forecourtFront > forecourtBack)
                mesh.AddFlatQuad(-planterX, forecourtBack, planterX, forecourtFront, .071f, VcPaveStone);
            float x = centeredParking ? width * .468f : -width * .37f;
            float z = depth * .462f;
            mesh.AddBox(new Vector3(x, .21f, z), new Vector3(2.6f, .42f, 1.65f),
                VcStoneBase, VcGrass, wallSurface: BuildingSurface.Masonry);
            AddCommercialTree(mesh, x, z, 4.5f, .42f);
        }

        private readonly struct VcFacade
        {
            private readonly Vector3 _origin, _along, _outward;
            internal readonly float Span;
            internal readonly int Index;

            internal VcFacade(float x, float z, float width, float depth, int side)
            {
                Index = side;
                bool alongX = side < 2;
                _outward = side switch { 0 => Vector3.forward, 1 => Vector3.back, 2 => Vector3.right, _ => Vector3.left };
                _along = alongX ? Vector3.right : Vector3.forward;
                Span = alongX ? width : depth;
                _origin = new Vector3(x, 0, z) + _outward * ((alongX ? depth : width) * .5f);
            }

            internal void Face(MeshBuilder mesh, float left, float right, float bottom, float top, float offset,
                Color32 lower, Color32 upper, BuildingSurface surface = BuildingSurface.Panel)
            {
                Vector3 basePoint = _origin + _outward * offset;
                Vector3 a = basePoint + _along * left, b = basePoint + _along * right;
                mesh.AddQuadColors(a + Vector3.up * bottom, b + Vector3.up * bottom, b + Vector3.up * top,
                    a + Vector3.up * top, lower, lower, upper, upper, _outward, surface);
            }

            internal void Bar(MeshBuilder mesh, float u, float y, float offset, float width, float height,
                float projection, Color32 color, BuildingSurface surface = BuildingSurface.Panel)
            {
                Vector3 center = _origin + _along * u + Vector3.up * y + _outward * offset;
                Vector3 size = Index < 2 ? new Vector3(width, height, projection) : new Vector3(projection, height, width);
                mesh.AddBox(center, size, Darken(color, .82f), color, wallSurface: surface);
            }
        }

        private static void AddSimpleMotorbikeShed(MeshBuilder mesh, float cx, float cz, float w, float d,
            Color32 roofColor, bool detail)
        {
            mesh.AddFlatQuad(cx - w * 0.5f, cz - d * 0.5f, cx + w * 0.5f, cz + d * 0.5f, 0.066f, VcConcrete);
            mesh.AddBox(new Vector3(cx, 2.75f, cz), new Vector3(w, 0.24f, d),
                VcSlateDark, roofColor, wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
            if (!detail) return;
            int posts = Math.Max(2, (int)(w / 4.5f) + 1);
            for (int i = 0; i < posts; i++)
            {
                float px = cx - w * 0.45f + (posts > 1 ? i * (w * 0.9f) / (posts - 1) : 0f);
                mesh.AddBox(new Vector3(px, 1.38f, cz - d * 0.42f), new Vector3(0.22f, 2.7f, 0.22f), VcSlateDark, VcSlateDark);
                mesh.AddBox(new Vector3(px, 1.38f, cz + d * 0.42f), new Vector3(0.22f, 2.7f, 0.22f), VcSlateDark, VcSlateDark);
            }
        }

        private static void AddCommercialTree(MeshBuilder mesh, float x, float z, float h, float y = .04f)
        {
            mesh.AddCylinder(new Vector3(x, y, z), .20f, .12f, h * .62f, 5, VcTreeTrunk, true, VcTreeTrunk);
            mesh.AddCylinder(new Vector3(x, y + h * .45f, z), .62f, 1.42f, h * .23f, 7,
                Darken(VcTreeCrown, .85f), false, VcTreeCrown);
            mesh.AddCylinder(new Vector3(x, y + h * .68f, z), 1.42f, .34f, h * .30f, 7,
                VcTreeCrown, true, VcGrass);
        }
    }
}
