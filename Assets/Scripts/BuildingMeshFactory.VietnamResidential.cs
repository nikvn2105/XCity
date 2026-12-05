using System;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 VnResAsphalt = new Color32(69, 71, 74, 255);
        private static readonly Color32 VnResPaving = new Color32(170, 164, 151, 255);
        private static readonly Color32 VnResBrickYard = new Color32(139, 91, 73, 255);
        private static readonly Color32 VnResGrass = new Color32(94, 112, 76, 255);
        private static readonly Color32 VnResGrassLight = new Color32(112, 123, 86, 255);
        private static readonly Color32 VnResTree = new Color32(70, 91, 61, 255);
        private static readonly Color32 VnResTrunk = new Color32(104, 78, 54, 255);
        private static readonly Color32 VnResWater = new Color32(74, 107, 117, 255);
        private static readonly Color32 VnResPool = new Color32(91, 134, 147, 255);
        private static readonly Color32 VnResCourtGreen = new Color32(75, 106, 88, 255);
        private static readonly Color32 VnResCourtBlue = new Color32(78, 103, 127, 255);
        private static readonly Color32 VnResLineWhite = new Color32(212, 211, 203, 255);
        private static readonly Color32 VnResRampDark = new Color32(52, 56, 62, 255);
        private static readonly Color32 VnResTileRed = new Color32(140, 78, 62, 255);
        private static readonly Color32 VnResRoofCharcoal = new Color32(66, 74, 82, 255);
        private static readonly Color32 VnResRoofNavy = new Color32(62, 76, 92, 255);
        private static readonly Color32 VnResWood = new Color32(138, 98, 72, 255);
        private static readonly Color32 VnResIronDark = new Color32(43, 47, 54, 255);
        private static readonly Color32 VnResGoldAccent = new Color32(166, 141, 102, 255);
        private static readonly Color32 VnResGlassBlue = new Color32(75, 102, 116, 255);
        private static readonly Color32 VnResGlassDark = new Color32(53, 71, 83, 255);
        private static readonly Color32 VnResGlassWarm = new Color32(104, 105, 98, 255);
        private static readonly Color32 VnResSignRed = new Color32(151, 70, 59, 255);
        private static readonly Color32 VnResSignBlue = new Color32(68, 96, 121, 255);
        private static readonly Color32 VnResPaddyGold = new Color32(180, 151, 93, 255);
        private static readonly Color32 VnResFence = new Color32(161, 159, 150, 255);
        private static readonly Color32 VnResTinRoof = new Color32(107, 119, 128, 255);

        private static readonly Color32 VnResPlinth = new Color32(103, 102, 97, 255);

        private static readonly Color32[] VnResWallPalettes =
        {
            new Color32(220, 214, 201, 255), // Warm cream
            new Color32(207, 210, 211, 255), // Modern cool white-gray
            new Color32(219, 201, 175, 255), // Champagne / warm sand
            new Color32(204, 212, 200, 255), // Soft mint-ivory
        };

        private static readonly Color32[] VnResTrimPalettes =
        {
            new Color32(92, 104, 116, 255),
            new Color32(142, 114, 86, 255),
            new Color32(76, 94, 108, 255),
            new Color32(126, 84, 62, 255),
        };

        internal static void BuildVietnamResidential(MeshBuilder mesh, BuildingModel model,
            float width, float depth, float height, int style, bool detail, byte level = 1)
        {
            mesh.SetFrame(Vector3.zero, 0);
            switch (model)
            {
                case BuildingModel.VnRuralHome:
                    BuildVnRuralHome(mesh, width, depth, style, detail, level);
                    break;
                case BuildingModel.VnTownhouseRow:
                    BuildVnTownhouseRow(mesh, width, depth, height, style, detail);
                    break;
                case BuildingModel.VnMiniApartment:
                    BuildVnMiniApartment(mesh, width, depth, height, style, detail);
                    break;
                case BuildingModel.VnSocialHousing:
                    BuildVnSocialHousing(mesh, width, depth, height, style, detail);
                    break;
                case BuildingModel.VnVillaCompound:
                    BuildVnVillaCompound(mesh, width, depth, height, style, detail);
                    break;
                case BuildingModel.VnMidriseCondo:
                    BuildVnMidriseCondo(mesh, width, depth, height, style, detail);
                    break;
                case BuildingModel.VnLuxuryCondo:
                    BuildVnLuxuryCondo(mesh, width, depth, height, style, detail);
                    break;
                case BuildingModel.VnMegaUrban:
                    BuildVnMegaUrban(mesh, width, depth, height, style, detail);
                    break;
            }
            mesh.SetFrame(Vector3.zero, 0);
        }

        private static void AddVnTree(MeshBuilder mesh, float x, float z, float scale, bool detail)
        {
            Vector3 foot = new Vector3(x, 0.045f, z);
            mesh.AddCylinder(foot, 0.14f * scale, 0.10f * scale, 1.8f * scale, 5,
                VnResTrunk, false, VnResTrunk);
            mesh.AddCylinder(foot + Vector3.up * (1.44f * scale), 0.78f * scale, 1.10f * scale,
                0.75f * scale, detail ? 8 : 5, VnResTree, false, VnResTree);
            mesh.AddCylinder(foot + Vector3.up * (2.19f * scale), 1.10f * scale, 0.24f * scale,
                1.42f * scale, detail ? 8 : 5, VnResTree, VnResGrassLight, true, VnResGrassLight);
        }

        private static void AddVnGableRoof(MeshBuilder mesh, float cx, float baseY, float cz,
            float wallW, float wallD, float ridgeH, float overhang, Color32 roof, Color32 wall)
        {
            mesh.AddGableRoof(new Vector3(cx, baseY, cz), wallW, wallD, ridgeH, overhang, roof, wall);
            float roofW = wallW + overhang * 2f;
            float roofD = wallD + overhang * 2f;
            AddVnRoofEaves(mesh, cx, baseY, cz, roofW, roofD, roof);
            mesh.AddBox(new Vector3(cx, baseY + ridgeH, cz), new Vector3(roofW, .13f, .17f),
                Darken(roof, .83f), roof);
        }

        private static void AddVnHipRoof(MeshBuilder mesh, float cx, float baseY, float cz,
            float w, float d, float ridgeH, Color32 roof)
        {
            float hx = w * .5f;
            float hz = d * .5f;
            float ridge = Mathf.Max(.24f, hx - hz * .88f);
            Vector3 frontLeft = new Vector3(cx - hx, baseY, cz + hz);
            Vector3 frontRight = new Vector3(cx + hx, baseY, cz + hz);
            Vector3 backLeft = new Vector3(cx - hx, baseY, cz - hz);
            Vector3 backRight = new Vector3(cx + hx, baseY, cz - hz);
            Vector3 leftPeak = new Vector3(cx - ridge, baseY + ridgeH, cz);
            Vector3 rightPeak = new Vector3(cx + ridge, baseY + ridgeH, cz);
            Color32 eave = Darken(roof, .84f);
            Color32 back = Darken(roof, .93f);
            mesh.AddQuadColors(frontLeft, frontRight, rightPeak, leftPeak, eave, eave, roof, roof,
                Vector3.up + Vector3.forward, BuildingSurface.Roof);
            mesh.AddQuadColors(backRight, backLeft, leftPeak, rightPeak, eave, eave, back, back,
                Vector3.up + Vector3.back, BuildingSurface.Roof);
            mesh.AddTriangleColors(frontRight, backRight, rightPeak, eave, eave, roof,
                Vector3.up + Vector3.right, BuildingSurface.Roof);
            mesh.AddTriangleColors(backLeft, frontLeft, leftPeak, eave, eave, back,
                Vector3.up + Vector3.left, BuildingSurface.Roof);
            AddVnRoofEaves(mesh, cx, baseY, cz, w, d, roof);
            mesh.AddBox(new Vector3(cx, baseY + ridgeH, cz), new Vector3(ridge * 2f, .13f, .17f), eave, roof);
        }

        private static void AddVnRoofEaves(MeshBuilder mesh, float x, float y, float z, float width, float depth, Color32 roof)
        {
            Color32 edge = Darken(roof, .72f);
            mesh.AddBox(new Vector3(x, y - .075f, z), new Vector3(width, .15f, depth), edge, roof, bottom: true,
                wallSurface: BuildingSurface.Panel, topSurface: BuildingSurface.Roof);
        }

        private static void VnResRecess(MeshBuilder mesh, float x0, float x1, float bottom, float top, float backZ,
            float projection, Color32 pane, Color32 surround, bool mullions, BuildingSurface surface = BuildingSurface.Glazing)
        {
            float glassZ = backZ + .018f;
            float frontZ = backZ + projection;
            const float lip = .078f;
            Color32 darkReveal = Darken(surround, .61f);
            Color32 sideReveal = Darken(surround, .79f);
            Quad(x0, x1, bottom, top, glassZ, pane, surface);
            mesh.AddQuad(new Vector3(x0, bottom, glassZ), new Vector3(x0, bottom, frontZ),
                new Vector3(x0, top, frontZ), new Vector3(x0, top, glassZ), Vector3.right, sideReveal);
            mesh.AddQuad(new Vector3(x1, bottom, frontZ), new Vector3(x1, bottom, glassZ),
                new Vector3(x1, top, glassZ), new Vector3(x1, top, frontZ), Vector3.left, darkReveal);
            mesh.AddQuad(new Vector3(x0, top, glassZ), new Vector3(x0, top, frontZ),
                new Vector3(x1, top, frontZ), new Vector3(x1, top, glassZ), Vector3.down, darkReveal);
            mesh.AddQuad(new Vector3(x0 - lip, bottom, glassZ), new Vector3(x1 + lip, bottom, glassZ),
                new Vector3(x1 + lip, bottom, frontZ + .055f), new Vector3(x0 - lip, bottom, frontZ + .055f),
                Vector3.up, surround);
            Quad(x0 - lip, x0, bottom - lip, top + lip, frontZ, surround, BuildingSurface.Masonry);
            Quad(x1, x1 + lip, bottom - lip, top + lip, frontZ, surround, BuildingSurface.Masonry);
            Quad(x0, x1, bottom - lip, bottom, frontZ + .054f, surround, BuildingSurface.Masonry);
            Quad(x0, x1, top, top + lip, frontZ, surround, BuildingSurface.Masonry);
            if (!mullions) return;
            float middle = (x0 + x1) * .5f;
            float transom = Mathf.Lerp(bottom, top, .73f);
            Quad(middle - .035f, middle + .035f, bottom, top, glassZ + .045f, VnResIronDark, BuildingSurface.Panel);
            Quad(x0, x1, transom - .025f, transom + .025f, glassZ + .046f, VnResIronDark, BuildingSurface.Panel);

            void Quad(float left, float right, float y0, float y1, float z, Color32 tint, BuildingSurface material) =>
                mesh.AddQuad(new Vector3(left, y0, z), new Vector3(right, y0, z),
                    new Vector3(right, y1, z), new Vector3(left, y1, z), Vector3.forward, tint, material);
        }

        private static void VnResPorch(MeshBuilder mesh, float x, float z, float span, Color32 color, bool detail)
        {
            const float projection = 1.12f;
            mesh.AddBox(new Vector3(x, .12f, z + projection * .58f), new Vector3(span, .20f, projection * 1.12f),
                VnResPlinth, VnResPaving);
            if (!detail) return;
            mesh.AddBox(new Vector3(x, .065f, z + projection + .19f), new Vector3(span - .34f, .10f, .35f),
                VnResPlinth, VnResPaving);
            for (int sign = -1; sign <= 1; sign += 2)
                mesh.AddBox(new Vector3(x + sign * (span * .5f - .16f), 1.64f, z + projection - .06f),
                    new Vector3(.23f, 2.88f, .23f), color, VnResPaving);
            mesh.AddBox(new Vector3(x, 3.16f, z + projection * .53f), new Vector3(span, .18f, projection * 1.18f),
                Darken(color, .85f), color, bottom: true);
        }

        private static void AddVnPerimeterFence(MeshBuilder mesh, float halfW, float halfD,
            float gateX, float gateW, Color32 fenceColor, bool greenHedge)
        {
            const float wallH = 1.35f;
            const float thick = 0.28f;
            Color32 topColor = greenHedge ? VnResGrassLight : Darken(fenceColor, 0.85f);
            Color32 bodyColor = greenHedge ? VnResTree : fenceColor;

            // Back, left, right walls
            mesh.AddBox(new Vector3(0f, wallH * 0.5f, -halfD + 0.25f),
                new Vector3(halfW * 2f - 0.4f, wallH, thick), bodyColor, topColor);
            mesh.AddBox(new Vector3(-halfW + 0.25f, wallH * 0.5f, 0f),
                new Vector3(thick, wallH, halfD * 2f - 0.5f), bodyColor, topColor);
            mesh.AddBox(new Vector3(halfW - 0.25f, wallH * 0.5f, 0f),
                new Vector3(thick, wallH, halfD * 2f - 0.5f), bodyColor, topColor);

            // Front wall split around gate opening
            float leftEnd = gateX - gateW * 0.5f;
            float rightStart = gateX + gateW * 0.5f;
            if (leftEnd > -halfW + 0.6f)
            {
                float lw = leftEnd - (-halfW + 0.25f);
                mesh.AddBox(new Vector3(-halfW + 0.25f + lw * 0.5f, wallH * 0.5f, halfD - 0.25f),
                    new Vector3(lw, wallH, thick), bodyColor, topColor);
            }
            if (rightStart < halfW - 0.6f)
            {
                float rw = (halfW - 0.25f) - rightStart;
                mesh.AddBox(new Vector3(rightStart + rw * 0.5f, wallH * 0.5f, halfD - 0.25f),
                    new Vector3(rw, wallH, thick), bodyColor, topColor);
            }
            // Gate pillars
            mesh.AddBox(new Vector3(leftEnd, 1.15f, halfD - 0.25f), new Vector3(0.55f, 2.3f, 0.55f), fenceColor, topColor);
            mesh.AddBox(new Vector3(rightStart, 1.15f, halfD - 0.25f), new Vector3(0.55f, 2.3f, 0.55f), fenceColor, topColor);
        }

        private static void AddVnBasementRamp(MeshBuilder mesh, float rx, float zTop, float zMouth, float rampW, bool detail)
        {
            float zMid = (zTop + zMouth) * 0.5f;
            float len = Mathf.Abs(zTop - zMouth);
            mesh.AddFlatQuad(rx - rampW * 0.5f, zMouth, rx + rampW * 0.5f, zTop, 0.065f, VnResRampDark);
            if (!detail) return;
            // Side retaining curbs + yellow warning chevron header
            mesh.AddBox(new Vector3(rx - rampW * 0.5f - 0.22f, 0.45f, zMid),
                new Vector3(0.36f, 0.9f, len), VnResFence, VnResLineWhite);
            mesh.AddBox(new Vector3(rx + rampW * 0.5f + 0.22f, 0.45f, zMid),
                new Vector3(0.36f, 0.9f, len), VnResFence, VnResLineWhite);
            mesh.AddBox(new Vector3(rx, 2.65f, zMouth + 0.45f),
                new Vector3(rampW + 0.8f, 0.55f, 0.6f), VnResIronDark, VnResGoldAccent);
            mesh.AddFlatQuad(rx - 0.10f, zMouth + 0.6f, rx + 0.10f, zTop - 0.6f, 0.072f, VnResGoldAccent);
        }

        private static void AddVnTower(MeshBuilder mesh, float cx, float baseY, float cz,
            float w, float d, float h, int storeys, Color32 wall, Color32 trim, Color32 glass, bool detail)
        {
            var center = new Vector3(cx, baseY + h * 0.5f, cz);
            var size = new Vector3(w, h, d);
            if (!detail)
            {
                mesh.AddSimpleBox(center, size, wall, trim);
                return;
            }
            mesh.AddBox(center, size, wall, trim, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            // Window bands & balcony slabs every floor (skip every 2nd on ultra-tall towers to keep mesh crisp & fast)
            int step = storeys > 20 ? 2 : 1;
            float floorH = h / Math.Max(1, storeys);
            for (int f = 0; f < storeys; f += step)
            {
                float y0 = baseY + f * floorH + floorH * 0.22f;
                float y1 = y0 + floorH * (step == 2 ? 1.15f : 0.56f);
                if (y1 > baseY + h - 0.3f) break;
                Color32 pane = ((f + (int)Mathf.Abs(cx)) % 4 == 0) ? VnResGlassWarm : glass;
                mesh.AddFacadeRect(center, size, 0, -w * 0.42f, w * 0.42f, y0, y1, pane, BuildingSurface.Glazing);
                mesh.AddFacadeRect(center, size, 1, -w * 0.42f, w * 0.42f, y0, y1, pane, BuildingSurface.Glazing);
                mesh.AddFacadeRect(center, size, 2, -d * 0.40f, d * 0.40f, y0, y1, glass, BuildingSurface.Glazing);
                mesh.AddFacadeRect(center, size, 3, -d * 0.40f, d * 0.40f, y0, y1, glass, BuildingSurface.Glazing);
            }
            // Rooftop crown & mechanical core
            mesh.AddBox(new Vector3(cx, baseY + h + 0.55f, cz),
                new Vector3(w + 0.45f, 1.1f, d + 0.45f), trim, trim, wallSurface: BuildingSurface.Panel);
            mesh.AddBox(new Vector3(cx, baseY + h + 2.1f, cz),
                new Vector3(w * 0.42f, 2.4f, d * 0.42f), Darken(wall, 0.90f), trim);
        }

        // Distinct rural variants share the same gate, courtyard and parking layout across levels.
        private static void BuildVnRuralHome(MeshBuilder mesh, float width, float depth, int style, bool detail, byte level = 1)
        {
            int variant = ((style % 4) + 4) % 4;
            float halfW = width * .5f;
            float halfD = depth * .5f;
            float gateX = VietnamResidentialLayout.GateLocalX(BuildingModel.VnRuralHome, width);
            float mw = width * (variant == 1 ? .56f : .53f);
            float md = depth * (variant == 3 ? .31f : .34f);
            float mx = variant == 1 ? .25f : width * .085f;
            float mz = -depth * .20f;
            float wallH = variant == 2 || level >= 3 ? 6.40f : level == 2 ? 4.05f : 3.62f;
            float facadeZ = mz + md * .5f;
            float ridgeH = variant == 2 ? 2.40f : 1.88f;
            Color32 wall = VnResWallPalettes[(variant + 2) % VnResWallPalettes.Length];
            Color32 roof = variant == 1 ? VnResRoofCharcoal : variant == 2 ? VnResRoofNavy : VnResTileRed;

            mesh.AddFlatQuad(-halfW + .15f, -halfD + .15f, halfW - .15f, halfD - .15f, .035f, VnResGrass);
            mesh.AddFlatQuad(-halfW + 1.2f, .5f, halfW - 1.2f, halfD - .6f, .048f,
                variant == 0 || level == 2 ? VnResBrickYard : VnResPaving);
            mesh.AddBox(new Vector3(mx, .26f, mz), new Vector3(mw + .12f, .46f, md + .08f),
                VnResPlinth, VnResPaving, wallSurface: BuildingSurface.Masonry);
            mesh.AddBox(new Vector3(mx, (wallH + .44f) * .5f, mz), new Vector3(mw, wallH - .44f, md),
                wall, roof, wallSurface: BuildingSurface.Masonry);
            if (variant is 1 or 3)
                AddVnHipRoof(mesh, mx, wallH, mz, mw + 1.30f, md + 1.60f, ridgeH, roof);
            else
                AddVnGableRoof(mesh, mx, wallH, mz, mw, md, ridgeH, .58f, roof, wall);

            float porchW = mw * (variant == 0 || variant == 3 ? .94f : .64f);
            VnResPorch(mesh, mx, facadeZ, porchW, variant == 0 ? VnResWood : VnResPlinth, detail);
            if (detail)
            {
                float doorHalf = Mathf.Min(1.05f, mw * .16f);
                VnResRecess(mesh, mx - doorHalf, mx + doorHalf, .33f, 2.62f, facadeZ, .27f,
                    variant == 0 ? VnResWood : VnResGlassDark, VnResPlinth, variant != 0,
                    variant == 0 ? BuildingSurface.Panel : BuildingSurface.Glazing);
                float w = Mathf.Min(.68f, mw * .11f);
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = mx + side * mw * .31f;
                    VnResRecess(mesh, x - w, x + w, 1.04f, 2.48f, facadeZ, .22f, VnResGlassBlue, wall, true);
                    if (wallH > 4.2f)
                        VnResRecess(mesh, x - w, x + w, 4.15f, 5.58f, facadeZ, .22f, VnResGlassDark, wall, true);
                }
            }

            // Keep yard details outside the parking rectangle and outside the gate opening.
            VietnamResidentialLayout.ParkingBounds(BuildingModel.VnRuralHome, width, depth,
                out _, out float parkingRight, out _, out _);
            if (variant == 0 && detail)
                mesh.AddFlatQuad(Mathf.Max(.5f, parkingRight + .35f), 2.2f, halfW - 2.1f, halfD - 2.2f, .055f, VnResPaddyGold);
            if (variant == 3)
                mesh.AddFlatQuad(-halfW + 2f, -halfD + 1.4f, halfW - 2f, -depth * .39f, .055f, VnResWater);

            float sideGap = mx - mw * .5f + halfW - .65f;
            if ((variant == 0 || level >= 3) && sideGap > 3.35f)
            {
                float wingW = Mathf.Min(4.25f, sideGap - .35f);
                float wingD = Mathf.Min(5.8f, depth * .29f);
                float wingX = -halfW + .64f + wingW * .5f;
                float wingZ = -depth * .16f;
                float wingH = level >= 3 ? 3.18f : 2.88f;
                mesh.AddBox(new Vector3(wingX, wingH * .5f, wingZ), new Vector3(wingW, wingH, wingD),
                    wall, roof, wallSurface: BuildingSurface.Masonry);
                AddVnGableRoof(mesh, wingX, wingH, wingZ, wingW, wingD, 1.25f, .28f, roof, wall);
                if (detail)
                    VnResRecess(mesh, wingX - wingW * .35f, wingX + wingW * .35f, .12f, 2.34f,
                        wingZ + wingD * .5f, .24f, VnResIronDark, VnResPlinth, false, BuildingSurface.Panel);
            }

            if (!detail) return;
            AddVnPerimeterFence(mesh, halfW, halfD, gateX, 4.2f, VnResFence, variant == 3);
            AddVnTree(mesh, halfW - 1.9f, halfD - 2.1f, .86f, true);
            AddVnTree(mesh, halfW - 2.2f, -halfD + 2.6f, 1.04f, true);
            if (level < 2) return;
            float bedX = Mathf.Lerp(parkingRight, halfW, .58f);
            mesh.AddBox(new Vector3(bedX, .19f, depth * .15f), new Vector3(1.65f, .29f, 2.1f),
                VnResPlinth, VnResTree);
            mesh.AddBox(new Vector3(bedX, .39f, depth * .15f), new Vector3(1.05f, .21f, 1.53f),
                VnResTree, VnResGrassLight);
        }

        // 2. VnTownhouseRow (32m x 20m, 7 attached tube houses in 3 synchronized row styles)
        private static void BuildVnTownhouseRow(MeshBuilder mesh, float width, float depth, float height, int style, bool detail)
        {
            int variant = ((style % 3) + 3) % 3;
            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;

            // Continuous front sidewalk/driveway apron
            mesh.AddFlatQuad(-halfW + 0.1f, -halfD + 0.1f, halfW - 0.1f, halfD - 0.1f, 0.04f, VnResPaving);
            const int units = 7;
            float unitW = width / units;
            float houseD = depth - 2.4f;
            for (int i = 0; i < units; i++)
            {
                float ux = -halfW + (i + 0.5f) * unitW;
                int storeys = 3 + ((i + variant) % 3); // 3-5 storeys staggered
                float uh = storeys * BuildingManagerV2.ResidentialStorey;
                int unitStyle = (variant == 0) ? (i % 2 == 0 ? 0 : 3) : (variant == 1 ? 1 : (i % 2 == 0 ? 2 : 0));
                BuildTubeHouse(mesh, unitW, houseD, uh, unitStyle, new Vector3(ux, 0f, -1.0f), detail);
            }
        }

        // 3. VnMiniApartment (24m x 24m, 5-7 storeys, wide motorbike ground floor, 3 variants)
        private static void BuildVnMiniApartment(MeshBuilder mesh, float width, float depth, float height, int style, bool detail)
        {
            int variant = ((style % 3) + 3) % 3;
            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;
            Color32 wall = VnResWallPalettes[variant];
            Color32 trim = VnResTrimPalettes[variant];

            mesh.AddFlatQuad(-halfW + 0.15f, -halfD + 0.15f, halfW - 0.15f, halfD - 0.15f, 0.04f, VnResAsphalt);
            float bw = width - 4.0f;
            float bd = depth - 6.8f;
            float bz = -2.0f;
            int storeys = 5 + variant; // 5-7 storeys
            float upperH = Math.Max(14f, height - 3.6f);

            // Ground floor wide open motorbike parking hall
            mesh.AddBox(new Vector3(0f, 1.8f, bz), new Vector3(bw - 0.6f, 3.6f, bd - 0.6f), VnResRampDark, trim);
            if (detail)
            {
                for (int c = -2; c <= 2; c++)
                    mesh.AddBox(new Vector3(c * (bw * 0.22f), 1.8f, bz + bd * 0.5f - 0.2f),
                        new Vector3(0.45f, 3.6f, 0.45f), wall, wall);
                // Front sign & parking lane markings
                mesh.AddBox(new Vector3(0f, 3.85f, bz + bd * 0.5f + 0.2f),
                    new Vector3(bw * 0.55f, 0.7f, 0.25f), variant == 2 ? VnResSignRed : VnResSignBlue, VnResLineWhite);
            }

            // Upper residential block
            AddVnTower(mesh, 0f, 3.6f, bz, bw, bd, upperH, storeys - 1, wall, trim, VnResGlassBlue, detail);
            if (detail)
            {
                // Iconic corrugated sun roof & stainless water tanks
                mesh.AddBox(new Vector3(0f, 3.6f + upperH + 1.4f, bz),
                    new Vector3(bw * 0.90f, 0.28f, bd * 0.88f), VnResTinRoof, VnResTinRoof);
                mesh.AddBox(new Vector3(-bw * 0.28f, 3.6f + upperH + 2.4f, bz - bd * 0.22f),
                    new Vector3(1.8f, 1.8f, 1.8f), VnResLineWhite, VnResLineWhite);
                AddVnTree(mesh, -halfW + 1.6f, halfD - 1.8f, 0.85f, detail);
                AddVnTree(mesh, halfW - 1.6f, halfD - 1.8f, 0.85f, detail);
            }
        }

        // 4. VnSocialHousing (64m x 48m, 2-3 blocks 7-9 storeys + central sports court + tin motorbike shed, 3 variants)
        private static void BuildVnSocialHousing(MeshBuilder mesh, float width, float depth, float height, int style, bool detail)
        {
            int variant = ((style % 3) + 3) % 3;
            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;
            Color32 wall = VnResWallPalettes[variant];
            Color32 trim = VnResTrimPalettes[variant];
            float gateX = VietnamResidentialLayout.GateLocalX(BuildingModel.VnSocialHousing, width);

            // Compound concrete pad + asphalt parking strip
            mesh.AddFlatQuad(-halfW + 0.2f, -halfD + 0.2f, halfW - 0.2f, halfD - 0.2f, 0.04f, VnResPaving);
            VietnamResidentialLayout.ParkingBounds(BuildingModel.VnSocialHousing, width, depth,
                out float px0, out float px1, out float pz0, out float pz1);
            mesh.AddFlatQuad(px0, pz0, px1, pz1, 0.055f, VnResAsphalt);

            // Central badminton/sports court
            mesh.AddFlatQuad(-10f, -8f, 10f, 6f, 0.06f, variant == 1 ? VnResCourtBlue : VnResCourtGreen);
            if (detail)
            {
                mesh.AddFlatQuad(-9.2f, -7.2f, 9.2f, -7.0f, 0.066f, VnResLineWhite);
                mesh.AddFlatQuad(-9.2f, 5.0f, 9.2f, 5.2f, 0.066f, VnResLineWhite);
                mesh.AddFlatQuad(-0.15f, -7.2f, 0.15f, 5.2f, 0.066f, VnResLineWhite);
            }

            // 2-3 blocks of 7-9 storeys
            int storeys = 7 + variant;
            float blockH = 24f + variant * 3.0f;
            AddVnTower(mesh, -halfW + 10.5f, 0f, -4f, 14f, 26f, blockH, storeys, wall, trim, VnResGlassBlue, detail);
            AddVnTower(mesh, halfW - 10.5f, 0f, -4f, 14f, 26f, blockH, storeys, wall, trim, VnResGlassBlue, detail);
            if (variant != 2)
            {
                AddVnTower(mesh, 0f, 0f, -halfD + 8.5f, 26f, 12f, blockH - 3f, storeys - 1, wall, trim, VnResGlassBlue, detail);
            }

            // Corrugated-iron worker motorbike shed (nhà xe mái tôn)
            mesh.AddBox(new Vector3(-halfW + 12f, 1.55f, halfD - 6.5f), new Vector3(16f, 3.1f, 5.2f), VnResRampDark, VnResTinRoof);
            mesh.AddBox(new Vector3(-halfW + 12f, 3.25f, halfD - 6.5f), new Vector3(16.8f, 0.3f, 5.8f), VnResTinRoof, VnResTinRoof);

            if (detail)
            {
                AddVnPerimeterFence(mesh, halfW, halfD, gateX, 9f, VnResFence, false);
                AddVnTree(mesh, -14f, 8.5f, 1.1f, detail);
                AddVnTree(mesh, 14f, 8.5f, 1.1f, detail);
                AddVnTree(mesh, halfW - 4f, halfD - 4f, 1.1f, detail);
            }
        }

        // 5. VnVillaCompound (48m x 36m, 4 garden villas + green hedge + private garages, 3 variants)
        private static void BuildVnVillaCompound(MeshBuilder mesh, float width, float depth, float height, int style, bool detail)
        {
            int variant = ((style % 3) + 3) % 3;
            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;
            float gateX = VietnamResidentialLayout.GateLocalX(BuildingModel.VnVillaCompound, width);
            Color32 wall = VnResWallPalettes[variant];
            Color32 roof = variant == 0 ? VnResRoofCharcoal : variant == 1 ? VnResTileRed : VnResRoofNavy;

            // Lush green lawn + internal paved access road
            mesh.AddFlatQuad(-halfW + 0.2f, -halfD + 0.2f, halfW - 0.2f, halfD - 0.2f, 0.04f, VnResGrass);
            mesh.AddFlatQuad(-halfW + 3.5f, 1.5f, halfW - 3.5f, 8.5f, 0.055f, VnResPaving);
            mesh.AddFlatQuad(gateX - 3.2f, 8.0f, gateX + 3.2f, halfD - 0.2f, 0.058f, VnResPaving);

            // 4 detached luxury villas (2 front-flank, 2 rear) with private garages
            float[] vx = { -11.5f, 11.5f, -11.5f, 11.5f };
            float[] vz = { -8.5f, -8.5f, 11.8f, 11.8f };
            int villaCount = variant == 2 ? 3 : 4;
            for (int i = 0; i < villaCount; i++)
            {
                float cx = vx[i];
                float cz = vz[i];
                float vw = 12.0f;
                float vd = 9.2f;
                float vh = variant == 1 ? 9.6f : 7.8f;
                mesh.AddBox(new Vector3(cx, vh * 0.5f, cz), new Vector3(vw, vh, vd), wall, roof);
                if (variant == 0) AddVnHipRoof(mesh, cx, vh, cz, vw + 1.4f, vd + 1.4f, 2.2f, roof);
                else AddVnGableRoof(mesh, cx, vh, cz, vw, vd, 2.4f, .60f, roof, wall);
                // Private car garage wing
                mesh.AddBox(new Vector3(cx + vw * 0.5f + 2.2f, 1.7f, cz + 0.8f),
                    new Vector3(4.2f, 3.4f, 5.6f), Darken(wall, 0.94f), roof);
                if (detail)
                {
                    var vc = new Vector3(cx, vh * 0.5f, cz);
                    var vs = new Vector3(vw, vh, vd);
                    mesh.AddFacadeRect(vc, vs, 0, -vw * 0.36f, vw * 0.36f, 4.2f, vh - 0.9f, VnResGlassBlue, BuildingSurface.Glazing);
                    mesh.AddFacadeRect(vc, vs, 0, -vw * 0.34f, vw * 0.34f, 0.6f, 3.1f, VnResGlassDark, BuildingSurface.Glazing);
                    mesh.AddBox(new Vector3(cx + vw * 0.5f + 2.2f, 1.35f, cz + 3.65f),
                        new Vector3(3.2f, 2.5f, 0.14f), VnResIronDark, VnResIronDark);
                }
            }

            if (detail)
            {
                AddVnPerimeterFence(mesh, halfW, halfD, gateX, 6.8f, VnResFence, true);
                AddVnTree(mesh, 0f, -10f, 1.3f, detail);
                AddVnTree(mesh, -halfW + 2.8f, 0f, 1.2f, detail);
                AddVnTree(mesh, halfW - 2.8f, 0f, 1.2f, detail);
                AddVnTree(mesh, 0f, 13.5f, 1.15f, detail);
            }
        }

        // 6. VnMidriseCondo (64m x 48m, 2 towers 14-18 storeys on shared 2-storey podium + basement ramp + playground)
        private static void BuildVnMidriseCondo(MeshBuilder mesh, float width, float depth, float height, int style, bool detail)
        {
            int variant = ((style % 3) + 3) % 3;
            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;
            Color32 wall = VnResWallPalettes[variant];
            Color32 trim = VnResTrimPalettes[variant];

            // Site paving + drop-off driveway + front playground
            mesh.AddFlatQuad(-halfW + 0.2f, -halfD + 0.2f, halfW - 0.2f, halfD - 0.2f, 0.04f, VnResPaving);
            mesh.AddFlatQuad(-halfW + 2.5f, depth * 0.18f, halfW - 2.5f, halfD - 0.5f, 0.055f, VnResAsphalt);
            mesh.AddFlatQuad(-10f, depth * 0.22f, 10f, depth * 0.40f, 0.062f, VnResGrass);

            // Basement parking ramp on left side
            AddVnBasementRamp(mesh, -width * 0.34f, depth * 0.36f, depth * 0.12f, 6.2f, detail);

            // Shared 2-storey commercial podium
            const float podiumH = 7.4f;
            float podW = width * 0.78f;
            float podD = depth * 0.50f;
            float podZ = -depth * 0.14f;
            mesh.AddBox(new Vector3(0f, podiumH * 0.5f, podZ), new Vector3(podW, podiumH, podD), trim, VnResPaving);
            if (detail)
            {
                var pc = new Vector3(0f, podiumH * 0.5f, podZ);
                var ps = new Vector3(podW, podiumH, podD);
                mesh.AddFacadeRect(pc, ps, 0, -podW * 0.46f, podW * 0.46f, 0.6f, podiumH - 0.8f, VnResGlassBlue, BuildingSurface.Glazing);
                // Entrance canopy
                mesh.AddBox(new Vector3(0f, 3.8f, podZ + podD * 0.5f + 2.2f), new Vector3(11f, 0.5f, 4.4f), trim, VnResGoldAccent);
            }

            // 2 residential towers (14-18 storeys)
            int storeys = 14 + variant * 2;
            float towerH = Math.Max(38f, height - podiumH);
            AddVnTower(mesh, -podW * 0.26f, podiumH, podZ, 17f, 16f, towerH, storeys, wall, trim, VnResGlassBlue, detail);
            AddVnTower(mesh, podW * 0.26f, podiumH, podZ, 17f, 16f, towerH - 4.5f, storeys - 1, wall, trim, VnResGlassBlue, detail);

            if (detail)
            {
                AddVnTree(mesh, -8f, depth * 0.32f, 1.2f, detail);
                AddVnTree(mesh, 8f, depth * 0.32f, 1.2f, detail);
                AddVnTree(mesh, halfW - 3.5f, -depth * 0.12f, 1.3f, detail);
            }
        }

        // 7. VnLuxuryCondo (96m x 64m, 3 towers 22-28 storeys L/U + outdoor pool + grand lobby + 2 basement ramps)
        private static void BuildVnLuxuryCondo(MeshBuilder mesh, float width, float depth, float height, int style, bool detail)
        {
            int variant = ((style % 3) + 3) % 3;
            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;
            Color32 wall = VnResWallPalettes[(variant + 1) % 3];
            Color32 trim = VnResTrimPalettes[(variant + 2) % 4];
            Color32 glass = variant == 2 ? VnResGlassWarm : VnResGlassBlue;

            // Podium plaza + perimeter driveway + 2 symmetrical basement ramps
            mesh.AddFlatQuad(-halfW + 0.2f, -halfD + 0.2f, halfW - 0.2f, halfD - 0.2f, 0.04f, VnResPaving);
            mesh.AddFlatQuad(-halfW + 3f, depth * 0.22f, halfW - 3f, halfD - 0.4f, 0.055f, VnResAsphalt);
            AddVnBasementRamp(mesh, -width * 0.34f, depth * 0.38f, depth * 0.14f, 6.8f, detail);
            AddVnBasementRamp(mesh, width * 0.34f, depth * 0.38f, depth * 0.14f, 6.8f, detail);

            // Central resort outdoor swimming pool + landscaped deck
            mesh.AddFlatQuad(-18f, -4f, 18f, 14f, 0.058f, VnResGrassLight);
            mesh.AddFlatQuad(-13f, -1f, 13f, 10f, 0.068f, VnResPool);

            // Grand porte-cochère drop-off lobby
            mesh.AddBox(new Vector3(0f, 4.4f, depth * 0.24f), new Vector3(18f, 0.65f, 7.5f), trim, VnResGoldAccent);
            if (detail)
            {
                mesh.AddBox(new Vector3(-7.5f, 2.2f, depth * 0.28f), new Vector3(0.75f, 4.4f, 0.75f), VnResGoldAccent, VnResGoldAccent);
                mesh.AddBox(new Vector3(7.5f, 2.2f, depth * 0.28f), new Vector3(0.75f, 4.4f, 0.75f), VnResGoldAccent, VnResGoldAccent);
            }

            // 3 high-rise luxury towers (22-28 storeys) in U or L arrangement
            const float podH = 8.4f;
            int storeys = 22 + variant * 3;
            float hMain = Math.Max(66f, height - podH);
            float hWing = hMain - 9.0f;
            if (variant == 1)
            {
                // L-shape layout
                mesh.AddBox(new Vector3(-halfW + 15f, podH * 0.5f, -4f), new Vector3(24f, podH, 42f), trim, VnResGrass);
                mesh.AddBox(new Vector3(10f, podH * 0.5f, -halfD + 14f), new Vector3(58f, podH, 20f), trim, VnResGrass);
                AddVnTower(mesh, -halfW + 15f, podH, 6f, 20f, 18f, hWing, storeys - 2, wall, trim, glass, detail);
                AddVnTower(mesh, -10f, podH, -halfD + 14f, 22f, 18f, hMain, storeys, wall, trim, glass, detail);
                AddVnTower(mesh, 24f, podH, -halfD + 14f, 20f, 18f, hWing, storeys - 2, wall, trim, glass, detail);
            }
            else
            {
                // U-shape layout framing the central pool
                mesh.AddBox(new Vector3(-halfW + 14f, podH * 0.5f, -4f), new Vector3(22f, podH, 40f), trim, VnResGrass);
                mesh.AddBox(new Vector3(halfW - 14f, podH * 0.5f, -4f), new Vector3(22f, podH, 40f), trim, VnResGrass);
                mesh.AddBox(new Vector3(0f, podH * 0.5f, -halfD + 13f), new Vector3(56f, podH, 18f), trim, VnResGrass);
                AddVnTower(mesh, -halfW + 14f, podH, 4f, 19f, 18f, hWing, storeys - 2, wall, trim, glass, detail);
                AddVnTower(mesh, halfW - 14f, podH, 4f, 19f, 18f, hWing, storeys - 2, wall, trim, glass, detail);
                AddVnTower(mesh, 0f, podH, -halfD + 13f, 24f, 17f, hMain, storeys, wall, trim, glass, detail);
            }

            if (detail)
            {
                AddVnTree(mesh, -16f, 12f, 1.4f, detail);
                AddVnTree(mesh, 16f, 12f, 1.4f, detail);
                AddVnTree(mesh, -16f, -2.5f, 1.3f, detail);
                AddVnTree(mesh, 16f, -2.5f, 1.3f, detail);
            }
        }

        // 8. VnMegaUrban (160m x 120m, Vinhomes-style mega urban: iconic gate, 4 towers 28-35F, central park + lake + pool + sports + lakeside villas)
        private static void BuildVnMegaUrban(MeshBuilder mesh, float width, float depth, float height, int style, bool detail)
        {
            int variant = ((style % 3) + 3) % 3;
            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;
            Color32 wall = VnResWallPalettes[variant];
            Color32 trim = VnResTrimPalettes[variant];
            Color32 glass = variant == 2 ? VnResGlassWarm : VnResGlassBlue;

            // 1. Master landscaped green park base + internal ring boulevard
            mesh.AddFlatQuad(-halfW + 0.3f, -halfD + 0.3f, halfW - 0.3f, halfD - 0.3f, 0.04f, VnResGrass);
            // Front boulevard & internal loop
            mesh.AddFlatQuad(-halfW + 6f, halfD - 18f, halfW - 6f, halfD - 0.4f, 0.055f, VnResAsphalt);
            mesh.AddFlatQuad(-halfW + 6f, -halfD + 22f, -halfW + 15f, halfD - 16f, 0.052f, VnResAsphalt);
            mesh.AddFlatQuad(halfW - 15f, -halfD + 22f, halfW - 6f, halfD - 16f, 0.052f, VnResAsphalt);

            // 2. Iconic Grand Entrance Arch (cổng chào biểu tượng) + 2 basement ramps
            mesh.AddBox(new Vector3(-11f, 4.8f, halfD - 2.2f), new Vector3(2.4f, 9.6f, 2.4f), wall, VnResGoldAccent);
            mesh.AddBox(new Vector3(11f, 4.8f, halfD - 2.2f), new Vector3(2.4f, 9.6f, 2.4f), wall, VnResGoldAccent);
            mesh.AddBox(new Vector3(0f, 9.4f, halfD - 2.2f), new Vector3(26f, 2.2f, 3.0f), trim, VnResGoldAccent);
            AddVnBasementRamp(mesh, -width * 0.30f, depth * 0.38f, depth * 0.16f, 7.2f, detail);
            AddVnBasementRamp(mesh, width * 0.30f, depth * 0.38f, depth * 0.16f, 7.2f, detail);

            // 3. Central Park + Regulating Lake (hồ điều hòa) + Swimming Pool + Sports Courts
            mesh.AddFlatQuad(-38f, -24f, 38f, 26f, 0.052f, VnResPaving);
            mesh.AddFlatQuad(-34f, -20f, 34f, 22f, 0.058f, VnResGrassLight);
            // Regulating lake
            mesh.AddFlatQuad(-28f, -15f, 16f, 15f, 0.068f, VnResWater);
            // Resort swimming pool & sports courts beside the lake
            mesh.AddFlatQuad(20f, 2f, 32f, 16f, 0.070f, VnResPool);
            mesh.AddFlatQuad(20f, -16f, 32f, -2f, 0.068f, VnResCourtGreen);
            if (detail)
            {
                // Pedestrian bridge across lake
                mesh.AddBox(new Vector3(-6f, 0.55f, 0f), new Vector3(4.2f, 0.4f, 32f), VnResPaving, VnResGoldAccent);
            }

            // 4. Four landmark high-rise towers (28-35 storeys) framing the central park
            const float podH = 9.0f;
            int storeys = 28 + variant * 3;
            float hTall = Math.Max(92f, height - podH);
            float hSide = hTall - 12f;
            float[] tx = { -56f, 56f, -56f, 56f };
            float[] tz = { 18f, 18f, -16f, -16f };
            for (int i = 0; i < 4; i++)
            {
                float th = (i < 2) ? hSide : hTall;
                int st = (i < 2) ? storeys - 3 : storeys;
                mesh.AddBox(new Vector3(tx[i], podH * 0.5f, tz[i]), new Vector3(26f, podH, 24f), trim, VnResPaving);
                AddVnTower(mesh, tx[i], podH, tz[i], 21f, 19f, th, st, wall, trim, glass, detail);
            }

            // 5. Row of lakeside villas (dãy biệt thự ven hồ) along the rear edge
            const int villaCount = 5;
            for (int i = 0; i < villaCount; i++)
            {
                float vx = -52f + i * 26f;
                float vz = -halfD + 11.5f;
                mesh.AddBox(new Vector3(vx, 4.2f, vz), new Vector3(14f, 8.4f, 10.5f), wall, VnResTileRed);
                AddVnHipRoof(mesh, vx, 8.4f, vz, 15.2f, 11.8f, 2.4f, variant == 1 ? VnResRoofCharcoal : VnResTileRed);
            }

            if (detail)
            {
                // Park trees lining the central lake & boulevard
                for (int i = -3; i <= 3; i++)
                {
                    AddVnTree(mesh, i * 11f, 24f, 1.5f, detail);
                    AddVnTree(mesh, i * 11f, -24f, 1.4f, detail);
                }
                AddVnTree(mesh, -36f, 0f, 1.6f, detail);
                AddVnTree(mesh, 36f, 0f, 1.6f, detail);
            }
        }
    }
}
