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
            new Color32(230, 216, 186, 255), // Hanoi warm cream (vàng kem)
            new Color32(174, 208, 198, 255), // celadon jade (xanh ngọc nhạt)
            new Color32(222, 195, 142, 255), // heritage ochre (vàng nghệ dịu)
            new Color32(226, 207, 196, 255)  // warm blush ivory (hồng kem)
        };

        private static readonly Color32[] TubeTrimPalette =
        {
            new Color32(182, 118, 92, 255),
            new Color32(236, 232, 222, 255),
            new Color32(238, 228, 204, 255),
            new Color32(96, 108, 118, 255)
        };

        private static readonly Color32[] TubeRoofPalette =
        {
            new Color32(168, 165, 158, 255), // flat terrace concrete
            new Color32(158, 164, 160, 255), // flat terrace concrete
            new Color32(62, 114, 122, 255),  // jade-teal corrugated steel
            new Color32(148, 68, 58, 255)    // oxide-red corrugated steel
        };

        private static readonly Color32 TubePartyWall = new Color32(198, 194, 186, 255);
        private static readonly Color32 TubeShutterMetal = new Color32(150, 156, 162, 255);
        private static readonly Color32 TubeShutterLine = new Color32(92, 98, 106, 255);
        private static readonly Color32 TubeGateTeal = new Color32(62, 114, 116, 255);
        private static readonly Color32 TubeDoorRecess = new Color32(46, 54, 62, 255);

        internal static void BuildTubeHouse(MeshBuilder mesh, float width, float depth, float height, int style,
            Vector3 center, bool detailed, int quarterTurns = 0, byte level = 1)
        {
            int variant = ((style % TubeWallPalette.Length) + TubeWallPalette.Length) % TubeWallPalette.Length;
            int storeys = Mathf.Clamp(Mathf.RoundToInt(height / V2.BuildingManagerV2.ResidentialStorey),
                V2.BuildingManagerV2.MinTubeHouseStoreys, V2.BuildingManagerV2.MaxTubeHouseStoreys);
            int effLevel = System.Math.Max((int)level, storeys - V2.BuildingManagerV2.MinTubeHouseStoreys + 1);
            float storeyH = V2.BuildingManagerV2.ResidentialStorey;
            float wallH = storeys * storeyH;

            Color32 wall = TubeWallPalette[variant];
            Color32 trim = TubeTrimPalette[variant];
            Color32 roof = TubeRoofPalette[variant];

            // Keep a narrow 0.10 m party-wall seam so adjacent 4 m lots stand tightly without Z-fighting.
            float bodyW = Mathf.Max(2.5f, width - 0.10f);
            const float balconyDepth = 0.90f;
            const float frontMargin = 0.05f;
            const float backMargin = 0.25f;
            float frontZ = depth * 0.5f - frontMargin - balconyDepth;
            float backZ = -depth * 0.5f + backMargin;
            float bodyD = Mathf.Max(4f, frontZ - backZ);
            float bodyZ = (frontZ + backZ) * 0.5f;

            mesh.SetFrame(center + Vector3.up * 0.02f, quarterTurns);
            if (!detailed)
            {
                mesh.AddSimpleBox(new Vector3(0f, wallH * 0.5f, 0f),
                    new Vector3(bodyW, wallH, depth - 0.30f), wall, roof);
                mesh.SetFrame(Vector3.zero, 0);
                return;
            }

            float hx = bodyW * 0.5f;
            Color32 backWall = Darken(wall, 0.92f);
            // Main shaft: painted front (+Z), muted back (-Z), windowless cement party walls (±X), roof deck (+Y).
            mesh.AddQuad(new Vector3(-hx, 0f, frontZ), new Vector3(hx, 0f, frontZ),
                new Vector3(hx, wallH, frontZ), new Vector3(-hx, wallH, frontZ), Vector3.forward, wall, BuildingSurface.Masonry);
            mesh.AddQuad(new Vector3(hx, 0f, backZ), new Vector3(-hx, 0f, backZ),
                new Vector3(-hx, wallH, backZ), new Vector3(hx, wallH, backZ), Vector3.back, backWall, BuildingSurface.Masonry);
            mesh.AddQuad(new Vector3(hx, 0f, frontZ), new Vector3(hx, 0f, backZ),
                new Vector3(hx, wallH, backZ), new Vector3(hx, wallH, frontZ), Vector3.right, TubePartyWall, BuildingSurface.Masonry);
            mesh.AddQuad(new Vector3(-hx, 0f, backZ), new Vector3(-hx, 0f, frontZ),
                new Vector3(-hx, wallH, frontZ), new Vector3(-hx, wallH, backZ), Vector3.left, TubePartyWall, BuildingSurface.Masonry);
            mesh.AddQuad(new Vector3(-hx, wallH, frontZ), new Vector3(hx, wallH, frontZ),
                new Vector3(hx, wallH, backZ), new Vector3(-hx, wallH, backZ), Vector3.up, roof, BuildingSurface.Roof);

            // Front threshold paving beneath the projecting 2nd-floor balcony.
            mesh.AddFlatQuad(-hx, frontZ, hx, depth * 0.5f - frontMargin, 0.02f, LotPaving);

            var bodyCenter = new Vector3(0f, wallH * 0.5f, bodyZ);
            var bodySize = new Vector3(bodyW, wallH, bodyD);
            var detailSize = new Vector3(bodyW, wallH, bodyD + 0.02f);

            // Ground floor: variant 3 commercial rolling shutter + signboard; 0 modern glass; 1 neoclassical iron; 2 breeze-block gate.
            float doorHalf = bodyW * 0.38f;
            const float doorTop = 2.58f;
            bool rollingShutter = variant == 3 || variant == 2;
            mesh.AddFacadeRect(bodyCenter, bodySize, 0, -doorHalf, doorHalf, 0.04f, doorTop,
                variant == 0 ? WindowGlass : rollingShutter ? TubeShutterMetal : TubeDoorRecess,
                variant == 0 ? BuildingSurface.Glazing : BuildingSurface.Panel);
            mesh.AddFacadeRect(bodyCenter, detailSize, 0, -doorHalf - 0.06f, doorHalf + 0.06f,
                doorTop, doorTop + 0.28f, trim, BuildingSurface.Panel);
            if (rollingShutter)
            {
                for (int slat = 1; slat <= 3; slat++)
                {
                    float sy = slat * 0.62f;
                    mesh.AddFacadeRect(bodyCenter, detailSize, 0, -doorHalf + 0.04f, doorHalf - 0.04f,
                        sy, sy + 0.07f, TubeShutterLine, BuildingSurface.Panel);
                }
            }
            else if (variant == 1)
            {
                for (int bar = -1; bar <= 1; bar++)
                {
                    float bx = bar * doorHalf * 0.58f;
                    mesh.AddFacadeRect(bodyCenter, detailSize, 0, bx - 0.14f, bx + 0.14f,
                        0.08f, doorTop - 0.04f, VnResIronDark, BuildingSurface.Panel);
                }
            }
            if (variant == 3 || effLevel >= 3)
            {
                // Ground-floor shop signboard (Level 3 upgrades to glowing night LED signboard)
                Color32 signColor = effLevel >= 3 ? new Color32(250, 212, 92, 3) : VnResSignRed;
                Color32 signTop = effLevel >= 3 ? new Color32(96, 224, 245, 3) : VnResGoldAccent;
                mesh.AddBox(new Vector3(0f, doorTop + 0.55f, frontZ + 0.22f),
                    new Vector3(bodyW * 0.94f, 0.72f, 0.24f), signColor, signTop);
            }

            // Upper floors: 4 distinct Vietnamese facade treatments + 0.90 m projecting balcony.
            float balconyW = bodyW * 0.92f;
            Color32 balconyBody = variant == 0 ? VnResWood : variant == 1 ? VnResIronDark : variant == 2 ? VnResPaving : trim;
            Color32 balconyFloor = Darken(ConcreteLight, 0.72f);
            Color32 railAccent = variant == 0 ? VnResGlassBlue : variant == 1 ? VnResGoldAccent : variant == 2 ? trim : Darken(wall, 0.80f);
            float balconyZ = frontZ + balconyDepth * 0.5f;
            var balconySize = new Vector3(balconyW, 1.05f, balconyDepth);
            for (int floor = 1; floor < storeys; floor++)
            {
                float y0 = floor * storeyH;
                var balconyCenter = new Vector3(0f, y0 + 0.525f, balconyZ);
                mesh.AddBox(balconyCenter, balconySize, balconyBody, balconyFloor, bottom: true,
                    wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Plain);
                mesh.AddFacadeRect(balconyCenter, balconySize, 0, -balconyW * 0.46f, balconyW * 0.46f,
                    y0 + 0.88f, y0 + 1.02f, railAccent, BuildingSurface.Panel);

                if (variant == 0)
                {
                    // Vertical warm-wood louvers (lam gỗ hiện đại)
                    mesh.AddBox(new Vector3(-hx + 0.26f, y0 + storeyH * 0.5f, balconyZ + 0.18f),
                        new Vector3(0.24f, storeyH - 0.2f, 0.18f), VnResWood, VnResWood);
                    mesh.AddBox(new Vector3(hx - 0.26f, y0 + storeyH * 0.5f, balconyZ + 0.18f),
                        new Vector3(0.24f, storeyH - 0.2f, 0.18f), VnResWood, VnResWood);
                }
                else if (variant == 1)
                {
                    // Neoclassical pilasters & iron railing bars
                    mesh.AddBox(new Vector3(-hx + 0.22f, y0 + storeyH * 0.5f, frontZ + 0.10f),
                        new Vector3(0.26f, storeyH, 0.20f), VnResLineWhite, VnResLineWhite);
                    mesh.AddBox(new Vector3(hx - 0.22f, y0 + storeyH * 0.5f, frontZ + 0.10f),
                        new Vector3(0.26f, storeyH, 0.20f), VnResLineWhite, VnResLineWhite);
                }
                else if (variant == 2)
                {
                    // Breeze-block screen accent (gạch bông gió)
                    mesh.AddBox(new Vector3(hx - 0.55f, y0 + storeyH * 0.58f, balconyZ + 0.25f),
                        new Vector3(bodyW * 0.34f, storeyH * 0.72f, 0.18f), VnResPaving, trim);
                }

                Color32 frontGlass = (floor + variant) % 3 == 0 ? LitWindowGlass : WindowGlass;
                mesh.AddFacadeRect(bodyCenter, bodySize, 0, -bodyW * 0.34f, bodyW * 0.34f,
                    y0 + 0.95f, y0 + 2.55f, frontGlass, BuildingSurface.Glazing);
                mesh.AddFacadeRect(bodyCenter, bodySize, 1, -bodyW * 0.28f, bodyW * 0.28f,
                    y0 + 1.05f, y0 + 2.30f, WindowGlass, BuildingSurface.Glazing);
                if (effLevel >= 2)
                {
                    // Level 2+: tempered glass balcony panel + outdoor AC condenser unit (dàn nóng điều hòa)
                    mesh.AddFacadeRect(balconyCenter, balconySize, 0, -balconyW * 0.42f, balconyW * 0.42f,
                        y0 + 0.14f, y0 + 0.86f, VnResGlassBlue, BuildingSurface.Glazing);
                    mesh.AddBox(new Vector3(-hx + 0.48f, y0 + 0.55f, balconyZ + 0.08f),
                        new Vector3(0.68f, 0.52f, 0.30f), VnResLineWhite, TubeShutterLine);
                }
            }

            // Roof: flat terrace with stair penthouse (tum thang) on variants 0 & 1; low-slope metal roof on variants 2 & 3.
            if (variant < 2)
            {
                mesh.AddBox(new Vector3(0f, wallH + 0.40f, frontZ - 0.14f),
                    new Vector3(bodyW, 0.80f, 0.28f), wall, trim, wallSurface: BuildingSurface.Masonry);
                float tumW = bodyW * 0.68f;
                float tumD = Mathf.Min(5.2f, bodyD * 0.30f);
                const float tumH = 2.30f;
                var tumCenter = new Vector3(0f, wallH + tumH * 0.5f, bodyZ - bodyD * 0.10f);
                var tumSize = new Vector3(tumW, tumH, tumD);
                mesh.AddBox(tumCenter, tumSize, wall, roof, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
                mesh.AddFacadeRect(tumCenter, tumSize, 0, -tumW * 0.26f, tumW * 0.26f,
                    wallH + 0.15f, wallH + 1.85f, WindowGlass, BuildingSurface.Glazing);
            }
            else
            {
                mesh.AddBox(new Vector3(0f, wallH + 0.28f, frontZ - 0.12f),
                    new Vector3(bodyW, 0.56f, 0.24f), wall, trim, wallSurface: BuildingSurface.Masonry);
                float yLow = wallH + 0.24f;
                float yHigh = wallH + 1.08f;
                float roofFront = frontZ - 0.04f;
                float roofBack = backZ + 0.04f;
                Color32 fascia = Darken(roof, 0.82f);
                mesh.AddQuad(new Vector3(-hx, yLow, roofFront), new Vector3(hx, yLow, roofFront),
                    new Vector3(hx, yHigh, roofBack), new Vector3(-hx, yHigh, roofBack),
                    new Vector3(0f, 1f, 0.12f), roof, BuildingSurface.Roof);
                mesh.AddQuad(new Vector3(hx, wallH, roofBack), new Vector3(-hx, wallH, roofBack),
                    new Vector3(-hx, yHigh, roofBack), new Vector3(hx, yHigh, roofBack),
                    Vector3.back, backWall, BuildingSurface.Masonry);
                mesh.AddQuad(new Vector3(-hx, wallH, roofFront), new Vector3(hx, wallH, roofFront),
                    new Vector3(hx, yLow, roofFront), new Vector3(-hx, yLow, roofFront),
                    Vector3.forward, fascia, BuildingSurface.Panel);
                mesh.AddTriangle(new Vector3(hx, wallH, roofFront), new Vector3(hx, wallH, roofBack),
                    new Vector3(hx, yHigh, roofBack), Vector3.right, TubePartyWall, BuildingSurface.Masonry);
                mesh.AddTriangle(new Vector3(-hx, wallH, roofBack), new Vector3(-hx, wallH, roofFront),
                    new Vector3(-hx, yHigh, roofBack), Vector3.left, TubePartyWall, BuildingSurface.Masonry);
            }
            if (effLevel >= 3)
            {
                // Level 3: rooftop terrace shade canopy (mái che sân thượng) + stair penthouse (tum)
                float canopyY = wallH + 2.55f;
                mesh.AddBox(new Vector3(0f, canopyY, frontZ - 1.1f),
                    new Vector3(bodyW * 0.94f, 0.14f, 2.6f), VnResRoofNavy, VnResRoofNavy,
                    wallSurface: BuildingSurface.Roof, topSurface: BuildingSurface.Roof);
                for (int sx = -1; sx <= 1; sx += 2)
                    mesh.AddBox(new Vector3(sx * (hx - 0.18f), wallH + 1.28f, frontZ - 0.15f),
                        new Vector3(0.14f, 2.56f, 0.14f), VnResIronDark, VnResIronDark);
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
                    if (detail && cell.Level >= 2)
                    {
                        // Level 2+: colorful storefront awning (mái hiên)
                        mesh.AddBox(new Vector3(0f, 3.2f, span * 0.21f),
                            new Vector3(span * 0.78f, 0.22f, span * 0.12f), VnResSignBlue, VnResSignRed);
                    }
                    if (detail && cell.Level >= 3)
                    {
                        // Level 3: glowing night signboard (biển hiệu phát sáng ban đêm) + roof LED strip
                        mesh.AddBox(new Vector3(0f, podium + 0.45f, span * 0.19f),
                            new Vector3(span * 0.72f, 0.62f, 0.28f), new Color32(250, 212, 92, 3), new Color32(96, 224, 245, 3));
                        mesh.AddBox(new Vector3(0f, h + 0.35f, span * 0.08f),
                            new Vector3(span * 0.56f, 0.30f, 0.24f), new Color32(96, 224, 245, 3), new Color32(96, 224, 245, 3));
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
