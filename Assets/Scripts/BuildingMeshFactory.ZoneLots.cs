using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        internal static int PickZoneLotStyle(int x, int z, BuildingVisual cell) =>
            cell.Style is >= 1 and <= BuildingStyleCatalog.LegacyZoneLotStyleCount ? cell.Style - 1 :
                (int)(Hash(x, z, 1741 + cell.LotWidth * 13 + (int)cell.Type * 59) % BuildingStyleCatalog.LegacyZoneLotStyleCount);

        internal static void BuildPlannedPlot(MeshBuilder mesh, BuildingVisual cell, int facing, Vector3 center, float span, float depth,
            bool detail, bool hasEnvelope = false, ConstructionEnvelope envelope = default)
        {
            mesh.SetFrame(center + Vector3.up * BuildingVisual.BaseHeight, facing);
            Color32 tint = cell.Type switch
            {
                CellType.Residential => new Color32(116, 148, 97, 255),
                CellType.Commercial => new Color32(117, 148, 163, 255),
                _ => new Color32(169, 145, 91, 255)
            };
            float edge = span * .45f, back = depth * .45f;
            mesh.AddFlatQuad(-edge, -back, edge, back, .025f, tint);
            if (cell.ZoneConstruction > 0)
            {
                var concrete = new Color32(174, 167, 155, 255);
                var gravel = new Color32(139, 127, 108, 255);
                var crane = new Color32(220, 168, 44, 255);
                float progress = Mathf.Clamp01(cell.ZoneConstruction / (float)BuildingRules.ZoneConstructionDuration);
                float targetH = hasEnvelope
                    ? envelope.Height
                    : BuildingRules.ZoneLotHeight(cell.Type, cell.ZoneDensity) *
                      (cell.HasBuildingLot
                          ? BuildingRules.ZoneLotHeightScale(cell.Type, cell.ZoneDensity, cell.LotWidth)
                          : 1f);
                float bodyW = hasEnvelope ? Mathf.Clamp(envelope.BodyWidth * 0.82f, 1.0f, span * 0.84f) : span * 0.53f;
                float bodyD = hasEnvelope ? Mathf.Clamp(envelope.BodyDepth * 0.82f, 1.0f, depth * 0.84f) : depth * 0.48f;
                float offsetX = hasEnvelope ? envelope.BodyOffsetX : 0f;
                float offsetZ = hasEnvelope ? envelope.BodyOffsetZ : -0.05f * depth;

                float height = Mathf.Max(Mathf.Min(0.35f, targetH * 0.3f), targetH * (0.25f + 0.72f * progress));
                mesh.AddFlatQuad(-edge, -back, edge, back, .045f, gravel);
                mesh.AddSimpleBox(new Vector3(offsetX, height * .5f, offsetZ),
                    new Vector3(bodyW, height, bodyD), concrete, gravel);
                if (detail)
                {
                    float minSpan = Mathf.Min(bodyW, bodyD);
                    float postThick = Mathf.Clamp(minSpan * 0.065f, 0.14f, 0.34f);
                    float postX = Mathf.Min(edge - postThick, bodyW * 0.52f);
                    float postZ = Mathf.Min(back - postThick, bodyD * 0.52f);
                    float postH = Mathf.Min(targetH, height + Mathf.Clamp(targetH * 0.08f, 0.16f, 0.45f));
                    for (int sx = -1; sx <= 1; sx += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            mesh.AddBox(new Vector3(offsetX + sx * postX, postH * 0.5f, offsetZ + sz * postZ),
                                new Vector3(postThick, postH, postThick), concrete, concrete);
                        }
                    }

                    if (targetH >= 1.5f)
                    {
                        float craneX = Mathf.Max(-edge + 0.25f, offsetX - postX - 0.15f);
                        float craneZ = Mathf.Max(-back + 0.25f, offsetZ - postZ - 0.15f);
                        float mastClearance = Mathf.Clamp(targetH * 0.22f, 0.65f, 2.2f);
                        float mast = targetH + mastClearance;
                        float mastThick = Mathf.Clamp(0.22f + targetH * 0.012f, 0.22f, 0.42f);
                        float boomLen = Mathf.Max(bodyW, bodyD) * 0.92f;
                        float boomThick = Mathf.Clamp(mastThick * 0.78f, 0.16f, 0.32f);
                        mesh.AddBox(new Vector3(craneX, mast * .5f, craneZ),
                            new Vector3(mastThick, mast, mastThick), crane, crane);
                        mesh.AddBox(new Vector3(craneX + boomLen * 0.35f, mast, craneZ),
                            new Vector3(boomLen, boomThick, boomThick), crane, crane);
                    }
                }
            }
            mesh.SetFrame(Vector3.zero, 0);
        }

        private static readonly Color32[] TubeWallPalette =
        {
            new Color32(209, 195, 172, 255), new Color32(171, 182, 170, 255),
            new Color32(197, 171, 132, 255), new Color32(202, 185, 176, 255)
        };

        private static readonly Color32[] TubeRoofPalette =
        {
            new Color32(135, 133, 125, 255), new Color32(121, 128, 124, 255),
            new Color32(69, 93, 100, 255), new Color32(119, 77, 69, 255)
        };

        private const float TubeHouseFrameY = .02f;
        internal const float TubeHouseFrontageY = .02f + TubeHouseFrameY;

        internal static void BuildTubeHouse(MeshBuilder mesh, float width, float depth, float height, int style,
            Vector3 center, bool detailed, int quarterTurns = 0, byte level = 1,
            int maxStoreys = V2.BuildingManagerV2.MaxTubeHouseStoreys)
        {
            int variant = ((style % TubeWallPalette.Length) + TubeWallPalette.Length) % TubeWallPalette.Length;
            float storey = V2.BuildingManagerV2.ResidentialStorey;
            int floors = Mathf.Clamp(Mathf.RoundToInt(height / storey),
                V2.BuildingManagerV2.MinTubeHouseStoreys, maxStoreys);
            int finish = Mathf.Clamp(Mathf.Max(level, floors - V2.BuildingManagerV2.MinTubeHouseStoreys + 1), 1, 3);
            float wallH = floors * storey;

            var wall = TubeWallPalette[variant];
            var roof = TubeRoofPalette[variant];
            var metal = new Color32(43, 47, 54, 255);
            var stone = new Color32(137, 133, 126, 255);
            var glass = new Color32(80, 107, 117, 255);
            var wood = new Color32(131, 98, 75, 255);
            var party = new Color32(180, 177, 169, 255);

            float bodyW = Mathf.Max(2.5f, width - .10f);
            float half = bodyW * .5f;
            const float balconyDepth = .90f, frontMargin = .05f;
            float front = depth * .5f - frontMargin - balconyDepth;
            float back = -depth * .5f + .25f;
            float bodyD = Mathf.Max(4f, front - back);
            float bodyZ = (front + back) * .5f;

            mesh.SetFrame(center + Vector3.up * TubeHouseFrameY, quarterTurns);
            mesh.AddFlatQuad(-half, front, half, depth * .5f, TubeHouseFrontageY - TubeHouseFrameY, LotPaving);
            if (detailed)
            {
                mesh.AddQuad(new Vector3(half, 0, front), new Vector3(half, 0, back), new Vector3(half, wallH, back),
                    new Vector3(half, wallH, front), Vector3.right, party, BuildingSurface.Masonry);
                mesh.AddQuad(new Vector3(-half, 0, back), new Vector3(-half, 0, front), new Vector3(-half, wallH, front),
                    new Vector3(-half, wallH, back), Vector3.left, party, BuildingSurface.Masonry);
                mesh.AddFlatQuad(-half, back, half, front, wallH, roof);
                Color32 entry = variant switch
                {
                    0 => glass, 1 => metal, 2 => new Color32(91, 109, 101, 255),
                    _ => new Color32(129, 131, 129, 255)
                };
                ZonedFacadeGeometry.TubeElevation(mesh, new Vector3(0, 0, bodyZ), bodyW, bodyD, storey, floors,
                    finish, variant, wall, glass, entry);
                mesh.AddSimpleBox(new Vector3(0, .076f, front + .23f),
                    new Vector3(bodyW * .82f, .15f, .47f), stone, LotPaving);
            }
            else
                mesh.AddSimpleBox(new Vector3(0, wallH * .5f, bodyZ), new Vector3(bodyW, wallH, bodyD), wall, roof);

            for (int floor = 1; floor < floors; floor++)
            {
                float y = floor * storey;
                if (finish == 1 && floor > 1)
                {
                    if (detailed)
                        mesh.AddSimpleBox(new Vector3(0, y + 1f, front + .055f), new Vector3(bodyW * .70f, .08f, .16f), stone, stone);
                    continue;
                }

                float projection = finish == 1 ? .59f : balconyDepth - .035f;
                float railZ = front + projection - .045f;
                float balconyW = bodyW * (variant == 1 ? .93f : .84f);
                mesh.AddBox(new Vector3(0, y - .095f, front + projection * .5f),
                    new Vector3(balconyW, .19f, projection), ZonedFacadeGeometry.Shade(stone, .72f), stone, bottom: true);
                if (!detailed) continue;
                float outer = balconyW * .5f - .04f;
                mesh.AddSimpleBox(new Vector3(0, y + .98f, railZ), new Vector3(balconyW, .053f, .06f), metal, metal);
                for (int post = -1; post <= 1; post++)
                    mesh.AddSimpleBox(new Vector3(post * outer, y + .49f, railZ),
                        new Vector3(.053f, .98f, .053f), metal, metal);
                for (int side = -1; side <= 1; side += 2)
                    mesh.AddSimpleBox(new Vector3(side * outer, y + .97f, front + projection * .5f),
                        new Vector3(.055f, .048f, projection - .09f), metal, metal);
                if (finish >= 2)
                    mesh.AddBox(new Vector3(0, y + .55f, railZ - .029f), new Vector3(balconyW - .16f, .62f, .036f),
                        new Color32(91, 118, 126, 255), metal, wallSurface: BuildingSurface.Panel);
                if (finish >= 2 && (variant == 0 || variant == 2))
                {
                    for (int fin = 0; fin < 3; fin++)
                        mesh.AddSimpleBox(new Vector3(outer - .12f - fin * .17f, y + 1.44f, front + projection * .58f),
                            new Vector3(.055f, 2.88f, .13f), variant == 0 ? wood : stone, metal);
                }
                if (finish == 3 && floor == 1)
                    mesh.AddSimpleBox(new Vector3(-outer * .54f, y + .12f, railZ - .19f),
                        new Vector3(.72f, .24f, .30f), stone, new Color32(88, 105, 77, 255));
            }

            if (variant < 2)
            {
                float parapet = finish == 1 ? .34f : .68f;
                mesh.AddSimpleBox(new Vector3(0, wallH + parapet * .5f, front - .09f),
                    new Vector3(bodyW, parapet, .18f), wall, stone);
                if (detailed)
                    mesh.AddSimpleBox(new Vector3(0, wallH + parapet + .03f, front - .09f),
                        new Vector3(bodyW, .06f, .24f), stone, stone);
                if (finish >= 2)
                {
                    var stair = new Vector3(-bodyW * .13f, wallH, bodyZ - bodyD * .23f);
                    mesh.AddSimpleBox(stair + Vector3.up * .98f, new Vector3(bodyW * .53f, 1.96f, Mathf.Min(3.3f, bodyD * .28f)),
                        wall, roof);
                    if (detailed)
                    {
                        var tank = new Vector3(bodyW * .27f, wallH, bodyZ + bodyD * .17f);
                        mesh.AddCylinder(tank, .32f, .32f, .45f, 6, metal, true, metal);
                        mesh.AddCylinder(tank + Vector3.up * .45f, .42f, .40f, .82f, 10, stone, true, party);
                    }
                }
                if (finish >= 3)
                    ZonedFacadeGeometry.RoofPlant(mesh, new Vector3(-bodyW * .14f, wallH, front - Mathf.Min(bodyD * .15f, 1.5f)),
                        bodyW * .55f, Mathf.Min(2.5f, bodyD * .19f), detailed, commercial: false);
            }
            else
            {
                float high = wallH + .86f;
                mesh.AddQuad(new Vector3(-half, wallH, front), new Vector3(half, wallH, front),
                    new Vector3(half, high, back), new Vector3(-half, high, back), Vector3.up, roof, BuildingSurface.Roof);
                mesh.AddQuad(new Vector3(half, wallH, back), new Vector3(-half, wallH, back), new Vector3(-half, high, back),
                    new Vector3(half, high, back), Vector3.back, wall, BuildingSurface.Masonry);
                mesh.AddTriangle(new Vector3(half, wallH, front), new Vector3(half, wallH, back), new Vector3(half, high, back),
                    Vector3.right, party, BuildingSurface.Masonry);
                mesh.AddTriangle(new Vector3(-half, wallH, back), new Vector3(-half, wallH, front), new Vector3(-half, high, back),
                    Vector3.left, party, BuildingSurface.Masonry);
                if (finish >= 3)
                {
                    float widthPanel = bodyW * .62f, roofRun = front - back;
                    float lowZ = front - roofRun * .32f, highZ = front - roofRun * .63f;
                    Vector3 a = new Vector3(-widthPanel * .5f, wallH + .35f, lowZ);
                    Vector3 b = new Vector3(widthPanel * .5f, wallH + .35f, lowZ);
                    Vector3 c = new Vector3(widthPanel * .5f, wallH + .62f, highZ);
                    Vector3 d = new Vector3(-widthPanel * .5f, wallH + .62f, highZ);
                    mesh.AddQuad(a, b, c, d, Vector3.up, metal, BuildingSurface.Panel);
                    if (detailed)
                        mesh.AddQuad((a + b) * .5f + Vector3.up * .012f, (a + b) * .5f + new Vector3(.033f, .012f, 0),
                            (c + d) * .5f + new Vector3(.033f, .012f, 0), (c + d) * .5f + Vector3.up * .012f,
                            Vector3.up, stone);
                }
            }
            mesh.SetFrame(Vector3.zero, 0);
        }

        private static void BuildNarrowHome(MeshBuilder mesh, BuildingVisual cell, int style, float size, bool detail, bool metres)
        {
            var paving = new Color32(185, 177, 158, 255);
            var trim = new Color32(236, 223, 196, 255);
            var brick = new Color32(173, 108, 85, 255);
            var slate = new Color32(65, 92, 108, 255);
            var terracotta = new Color32(147, 71, 61, 255);
            var door = new Color32(99, 76, 61, 255);
            var glass = new Color32(91, 142, 161, 255);
            var hedge = new Color32(82, 124, 66, 255);

            float width = size * (style == 0 ? .75f : .68f);
            float depth = size * (style == 0 ? 1.30f : 1.03f);
            float z = size * (style == 1 ? -.25f : style == 2 ? .33f : -.07f);
            float height = metres ? (style == 0 ? cell.Height : V2.BuildingManagerV2.ResidentialStorey) :
                cell.Height * (style == 0 ? 1f : style == 1 ? .68f : .74f);
            float front = z + depth * .5f;
            Color32 walls = style == 0 ? brick : trim;
            Color32 roof = style == 2 ? terracotta : slate;

            mesh.AddFlatQuad(-size * .47f, -size * .96f, size * .47f, size * .96f, .03f, LotGrass);
            mesh.AddFlatQuad(-size * .12f, front, size * .12f, size * .96f, .055f, paving);
            mesh.AddSimpleBox(new Vector3(0, height * .5f, z), new Vector3(width, height, depth), walls, walls);
            if (style == 2)
                mesh.AddGableRoof(new Vector3(0, height, z), width, depth, height * .37f, .09f, roof, trim);
            else
                mesh.AddSimpleBox(new Vector3(0, height + .08f, z),
                    new Vector3(width + .14f, .16f, depth + .14f), roof, roof);

            if (style == 0)
                mesh.AddSimpleBox(new Vector3(0, height * .51f, front + .03f),
                    new Vector3(width + .08f, .10f, .12f), trim, trim);
            if (style == 1 || style == 2)
            {
                float yard = size * (style == 1 ? .76f : -.78f);
                mesh.AddSimpleBox(new Vector3(-size * .34f, .19f, yard),
                    new Vector3(size * .13f, .38f, size * .32f), hedge, hedge);
                mesh.AddFlatQuad(size * .13f, yard - size * .15f, size * .39f, yard + size * .15f, .057f, paving);
            }

            if (!detail) return;
            mesh.AddBox(new Vector3(0, height * .24f, front + .03f),
                new Vector3(width * .24f, height * .48f, .08f), door, door);
            for (int side = -1; side <= 1; side += 2)
            {
                float sideX = side * width * .31f;
                mesh.AddBox(new Vector3(sideX, height * .42f, front + .035f),
                    new Vector3(width * .22f, height * .24f, .08f), glass, trim);
                if (style == 0)
                    mesh.AddBox(new Vector3(sideX, height * .75f, front + .035f),
                        new Vector3(width * .25f, height * .22f, .08f), glass, trim);
            }
        }

        internal static void BuildZoneLot(MeshBuilder mesh, BuildingVisual cell, int style, Vector3 center, float cellSize, bool detail, bool metres = false)
        {
            mesh.SetFrame(center + Vector3.up * BuildingVisual.BaseHeight, cell.LotTurns);
            if (cell.Type == CellType.Residential && cell.LotWidth == 1 && cell.LotDepth == 2)
            {
                BuildNarrowHome(mesh, cell, style, cellSize, detail, metres);
                mesh.SetFrame(Vector3.zero, 0);
                return;
            }
            Density density = cell.ZoneDensity;
            float span = cellSize * cell.LotWidth;
            float edge = span * 0.47f;
            float baseH = cell.Height;
            float scale = metres ? 1f : BuildingRules.ZoneLotHeightScale(cell.Type, density, cell.LotWidth);
            float h = baseH * scale;
            int industrialModel = BuildingStyleCatalog.IndustrialLotModelIndex(cell, cell.Style);
            if (industrialModel >= 0)
            {
                BuildIndustrialLot(mesh, industrialModel, span, metres ? h / .76f : h, detail);
                mesh.SetFrame(Vector3.zero, 0);
                return;
            }
            Color32 surface = cell.Type == CellType.Residential ? LotGrass :
                cell.Type == CellType.Commercial ? LotPaving : LotAsphalt;
            var concrete = new Color32(190, 184, 169, 255);
            var darkRoof = new Color32(101, 114, 119, 255);
            var terracotta = new Color32(152, 91, 70, 255);
            var paint = new Color32(224, 218, 197, 255);
            Color32 glass = CommercialGlassPalette[style];
            float plinth = metres ? V2.BuildingManagerV2.ResidentialStorey : baseH * .19f;
            if (metres && cell.Type == CellType.Industrial) h /= style == 0 ? .73f : style == 1 ? .48f : .62f;

            mesh.AddFlatQuad(-edge, -edge, edge, edge, 0.03f, surface);
            switch (cell.Type)
            {
                case CellType.Residential when density == Density.Low:
                    if (style == 0)
                    {
                        Block(-0.14f, -0.06f, .47f, .54f, h * .68f, concrete, terracotta, 2);
                        mesh.AddFlatQuad(span * .14f, -span * .22f, span * .36f, span * .15f, .065f, new Color32(55, 152, 178, 255));
                        Path(-.25f, .075f, .18f, .47f);
                    }
                    else if (style == 1)
                    {
                        for (int i = -1; i <= 1; i++)
                            Block(i * .25f, -.19f, .23f, .38f, h * .74f, i == 0 ? paint : concrete, terracotta, 2);
                        Path(-.39f, .02f, .39f, .25f);
                    }
                    else
                    {
                        Block(-.24f, -.12f, .30f, .63f, h * .72f, paint, darkRoof, 2);
                        Block(.15f, -.24f, .47f, .36f, h * .52f, concrete, darkRoof, 1);
                        Path(-.07f, -.03f, .3f, .47f);
                    }
                    Landscaping();
                    break;
                case CellType.Residential:
                    Block(0, -.04f, .83f, .71f, plinth, concrete, LotGrass, 1, grows: false);
                    if (style == 0)
                    {
                        Block(-.18f, -.08f, .31f, .40f, h * .76f, paint, darkRoof, density == Density.High && metres ? 5 : 4, plinth);
                        Block(.18f, .04f, .28f, .34f, h * .60f, concrete, darkRoof, 3, plinth);
                    }
                    else if (style == 1)
                    {
                        Block(-.25f, -.02f, .23f, .57f, h * .58f, concrete, terracotta, 3, plinth);
                        Block(.25f, -.02f, .23f, .57f, h * .58f, paint, terracotta, 3, plinth);
                        Block(0, -.23f, .28f, .15f, h * .54f, paint, darkRoof, 3, plinth);
                    }
                    else
                    {
                        float lower = metres ? (3 + cell.Level - 1) * V2.BuildingManagerV2.ResidentialStorey : h * .46f;
                        Block(0, -.14f, .65f, .35f, lower, concrete, LotGrass, 3, plinth);
                        Block(-.07f, -.19f, .42f, .23f, h * .33f, paint, darkRoof, 2, plinth + lower, grows: !metres);
                    }
                    Path(-.14f, .3f, .14f, .47f);
                    Landscaping();
                    break;
                case CellType.Commercial:
                    float podium = metres ? V2.BuildingManagerV2.CommercialGround : baseH * (density == Density.High ? .23f : .45f);
                    Block(0, -.12f, .84f, .60f, podium, concrete, darkRoof, 1, grows: false);
                    Path(-.39f, .19f, .39f, .40f);
                    if (style == 0)
                    {
                        Block(-.14f, -.12f, .42f, .42f, h - podium, glass, concrete, density == Density.High && metres ? 5 : 4, podium);
                        ParkingLines(.30f, -.12f, podium + .045f, 4);
                    }
                    else if (style == 1)
                    {
                        Block(0, -.20f, .69f, .34f, h * .48f, glass, darkRoof, 3, podium);
                        Block(.25f, .10f, .19f, .17f, h * .23f, paint, concrete, 1, podium);
                    }
                    else
                    {
                        Block(-.21f, -.16f, .27f, .37f, h * .58f - podium, glass, concrete, 3, podium);
                        Block(.16f, -.13f, .33f, .32f, h - podium, glass, darkRoof, density == Density.High && metres ? 5 : 4, podium);
                        Path(-.06f, .18f, .06f, .47f);
                    }
                    if (detail)
                    {
                        // Ground-floor Vietnamese commercial storefront signboard fascia.
                        Color32 fasciaColor = style == 0 ? VnResSignBlue : style == 1 ? VnResSignRed : VcAwningOrange;
                        mesh.AddBox(new Vector3(0f, Mathf.Min(podium - 0.35f, 3.65f), span * 0.19f),
                            new Vector3(span * 0.74f, 0.42f, 0.14f), fasciaColor, darkRoof, wallSurface: NightSignage);
                    }
                    if (detail && cell.Level >= 2)
                    {
                        // Level 2+: colorful storefront awning (mái hiên)
                        mesh.AddBox(new Vector3(0f, 3.2f, span * 0.21f),
                            new Vector3(span * 0.78f, 0.22f, span * 0.12f), VnResSignBlue, VnResSignRed,
                            wallSurface: NightSignage);
                    }
                    if (detail && cell.Level >= 3)
                    {
                        // Level 3: glowing night signboard (biển hiệu phát sáng ban đêm) + roof LED strip
                        mesh.AddBox(new Vector3(0f, podium + 0.45f, span * 0.19f),
                            new Vector3(span * 0.72f, 0.62f, 0.28f), new Color32(250, 212, 92, 3), new Color32(96, 224, 245, 3),
                            wallSurface: NightSignage, topSurface: NightSignage);
                        mesh.AddBox(new Vector3(0f, h + 0.35f, span * 0.08f),
                            new Vector3(span * 0.56f, 0.30f, 0.24f), new Color32(96, 224, 245, 3), new Color32(96, 224, 245, 3),
                            wallSurface: NightSignage, topSurface: NightSignage);
                    }
                    Landscaping();
                    break;
                default:
                    if (style == 0)
                    {
                        Block(-.09f, -.21f, .61f, .41f, h * .73f, concrete, darkRoof, 2);
                        Block(.31f, -.20f, .17f, .30f, h * .46f, paint, concrete, 1);
                        ParkingLines(-.07f, .24f, .055f, 6);
                    }
                    else if (style == 1)
                    {
                        for (int i = -1; i <= 1; i++)
                        {
                            float px = i * .25f;
                            Block(px, -.19f, .23f, .43f, h * .48f, concrete, darkRoof, 1);
                            mesh.AddGableRoof(new Vector3(px * span, h * .48f + .035f, -.19f * span),
                                .23f * span, .43f * span, baseH * .30f, .04f, terracotta, concrete);
                        }
                        ParkingLines(-.04f, .22f, .055f, 5);
                    }
                    else
                    {
                        Block(-.22f, -.14f, .39f, .52f, h * .62f, concrete, darkRoof, 2);
                        for (int i = -1; i <= 1; i++)
                            mesh.AddCylinder(new Vector3(span * .23f, .04f, span * i * .27f), span * .105f,
                                span * .105f, h * .72f, detail ? 12 : 6, TankSteel, true, TankCapBlue);
                    }
                    break;
            }
            mesh.SetFrame(Vector3.zero, 0);

            void Block(float x, float z, float width, float depth, float height, Color32 wall, Color32 roof, int floors, float y = 0f, bool grows = true)
            {
                Vector3 foot = new Vector3(x * span, y + .04f, z * span);
                if (metres)
                {
                    if (cell.Type == CellType.Residential)
                    {
                        if (grows) floors += cell.Level - 1;
                        height = floors * V2.BuildingManagerV2.ResidentialStorey;
                    }
                    else if (cell.Type == CellType.Commercial && grows)
                    {
                        floors += System.Math.Max(0, cell.Level - 1);
                        height = floors * V2.BuildingManagerV2.CommercialStorey;
                    }
                }
                else if (grows) floors = Mathf.Max(floors, Mathf.RoundToInt(floors * scale));
                if (detail) AddWindowBlock(mesh, foot, width * span, depth * span, height, floors, wall, roof, flatLintels: metres);
                else mesh.AddSimpleBox(foot + Vector3.up * height * .5f, new Vector3(width * span, height, depth * span), wall, roof);
            }

            void Path(float left, float back, float right, float front) =>
                mesh.AddFlatQuad(left * span, back * span, right * span, front * span, .055f, concrete);

            void ParkingLines(float x, float z, float y, int spaces)
            {
                if (!detail) return;
                for (int i = 0; i <= spaces; i++)
                {
                    float line = (x + (i - spaces * .5f) * .065f) * span;
                    mesh.AddFlatQuad(line, (z - .065f) * span, line + .055f, (z + .065f) * span, y, paint);
                }
            }

            void Landscaping()
            {
                if (!detail) return;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 tree = new Vector3(side * span * .40f, .04f, span * .36f);
                    mesh.AddCylinder(tree, .075f, .065f, .42f, 5, DoorWood, false, DoorWood);
                    mesh.AddCylinder(tree + Vector3.up * .36f, .38f, .06f, .75f, 7, FoliageGreen, true, FoliageGreen);
                }
            }
        }
    }
}
