using System;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 VnResAsphalt = new Color32(84, 89, 95, 255);
        private static readonly Color32 VnResPaving = new Color32(196, 192, 182, 255);
        private static readonly Color32 VnResBrickYard = new Color32(174, 106, 82, 255);
        private static readonly Color32 VnResGrass = new Color32(82, 144, 74, 255);
        private static readonly Color32 VnResGrassLight = new Color32(104, 162, 86, 255);
        private static readonly Color32 VnResTree = new Color32(58, 114, 56, 255);
        private static readonly Color32 VnResTrunk = new Color32(104, 78, 54, 255);
        private static readonly Color32 VnResWater = new Color32(58, 152, 194, 255);
        private static readonly Color32 VnResPool = new Color32(66, 186, 214, 255);
        private static readonly Color32 VnResCourtGreen = new Color32(54, 134, 86, 255);
        private static readonly Color32 VnResCourtBlue = new Color32(56, 110, 156, 255);
        private static readonly Color32 VnResLineWhite = new Color32(238, 240, 236, 255);
        private static readonly Color32 VnResRampDark = new Color32(52, 56, 62, 255);
        private static readonly Color32 VnResTileRed = new Color32(176, 74, 52, 255);
        private static readonly Color32 VnResRoofCharcoal = new Color32(66, 74, 82, 255);
        private static readonly Color32 VnResRoofNavy = new Color32(56, 84, 118, 255);
        private static readonly Color32 VnResWood = new Color32(154, 102, 62, 255);
        private static readonly Color32 VnResIronDark = new Color32(46, 52, 58, 255);
        private static readonly Color32 VnResGoldAccent = new Color32(214, 174, 92, 255);
        private static readonly Color32 VnResGlassBlue = new Color32(72, 134, 168, 255);
        private static readonly Color32 VnResGlassDark = new Color32(52, 88, 114, 255);
        private static readonly Color32 VnResGlassWarm = new Color32(198, 184, 148, 255);
        private static readonly Color32 VnResSignRed = new Color32(194, 52, 46, 255);
        private static readonly Color32 VnResSignBlue = new Color32(42, 104, 164, 255);
        private static readonly Color32 VnResPaddyGold = new Color32(218, 188, 92, 255);
        private static readonly Color32 VnResFence = new Color32(188, 190, 184, 255);
        private static readonly Color32 VnResTinRoof = new Color32(94, 128, 152, 255);

        private static readonly Color32[] VnResWallPalettes =
        {
            new Color32(236, 232, 222, 255), // Warm cream
            new Color32(224, 228, 232, 255), // Modern cool white-gray
            new Color32(234, 218, 194, 255), // Champagne / warm sand
            new Color32(222, 236, 226, 255), // Soft mint-ivory
        };

        private static readonly Color32[] VnResTrimPalettes =
        {
            new Color32(92, 104, 116, 255),
            new Color32(142, 114, 86, 255),
            new Color32(66, 98, 126, 255),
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
            if (!detail)
            {
                mesh.AddSimpleBox(new Vector3(x, 1.8f * scale, z),
                    new Vector3(2.0f * scale, 2.6f * scale, 2.0f * scale), VnResTree, VnResTree);
                return;
            }
            mesh.AddBox(new Vector3(x, 0.9f * scale, z),
                new Vector3(0.36f * scale, 1.8f * scale, 0.36f * scale), VnResTrunk, VnResTrunk);
            mesh.AddBox(new Vector3(x, 2.6f * scale, z),
                new Vector3(2.2f * scale, 2.0f * scale, 2.2f * scale), VnResTree, VnResGrassLight);
            mesh.AddBox(new Vector3(x, 3.8f * scale, z),
                new Vector3(1.5f * scale, 1.1f * scale, 1.5f * scale), VnResGrassLight, VnResGrassLight);
        }

        private static void AddVnGableRoof(MeshBuilder mesh, float cx, float baseY, float cz,
            float w, float d, float ridgeH, Color32 roofColor, Color32 wallColor)
        {
            float hx = w * 0.5f;
            float hz = d * 0.5f;
            float topY = baseY + ridgeH;
            // Front slope (+Z)
            mesh.AddQuad(
                new Vector3(cx - hx, baseY, cz + hz), new Vector3(cx + hx, baseY, cz + hz),
                new Vector3(cx + hx, topY, cz), new Vector3(cx - hx, topY, cz),
                new Vector3(0f, 0.85f, 0.52f), roofColor, BuildingSurface.Roof);
            // Back slope (-Z)
            mesh.AddQuad(
                new Vector3(cx + hx, baseY, cz - hz), new Vector3(cx - hx, baseY, cz - hz),
                new Vector3(cx - hx, topY, cz), new Vector3(cx + hx, topY, cz),
                new Vector3(0f, 0.85f, -0.52f), Darken(roofColor, 0.90f), BuildingSurface.Roof);
            // Left & right gable end walls (approximated as narrow ridge-top boxes for clean shading)
            mesh.AddBox(new Vector3(cx, baseY + ridgeH * 0.45f, cz),
                new Vector3(w - 0.16f, ridgeH * 0.88f, d * 0.46f), wallColor, roofColor);
        }

        private static void AddVnHipRoof(MeshBuilder mesh, float cx, float baseY, float cz,
            float w, float d, float ridgeH, Color32 roofColor)
        {
            mesh.AddBox(new Vector3(cx, baseY + ridgeH * 0.25f, cz),
                new Vector3(w, ridgeH * 0.50f, d), roofColor, roofColor,
                wallSurface: BuildingSurface.Roof, topSurface: BuildingSurface.Roof);
            mesh.AddBox(new Vector3(cx, baseY + ridgeH * 0.65f, cz),
                new Vector3(w * 0.72f, ridgeH * 0.36f, d * 0.72f), Darken(roofColor, 0.94f), roofColor,
                wallSurface: BuildingSurface.Roof, topSurface: BuildingSurface.Roof);
            mesh.AddBox(new Vector3(cx, baseY + ridgeH * 0.92f, cz),
                new Vector3(w * 0.40f, ridgeH * 0.22f, d * 0.40f), roofColor, roofColor,
                wallSurface: BuildingSurface.Roof, topSurface: BuildingSurface.Roof);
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

        // 1. VnRuralHome (16-24m x 16-20m, Level 1 -> 2 -> 3 visual evolution + 4 Vietnamese rural variants)
        private static void BuildVnRuralHome(MeshBuilder mesh, float width, float depth, int style, bool detail, byte level = 1)
        {
            int variant = level >= 3 ? 2 : level == 2 ? 1 : ((style % 4) + 4) % 4;
            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;
            float gateX = VietnamResidentialLayout.GateLocalX(BuildingModel.VnRuralHome, width);

            // Base lot: grass garden + front yard
            mesh.AddFlatQuad(-halfW + 0.15f, -halfD + 0.15f, halfW - 0.15f, halfD - 0.15f, 0.035f, VnResGrass);
            Color32 yardColor = variant == 0 ? VnResBrickYard : VnResPaving;
            mesh.AddFlatQuad(-halfW + 1.2f, 0.5f, halfW - 1.2f, halfD - 0.6f, 0.048f, yardColor);

            if (variant == 0)
            {
                // Variant 0: Nhà 3 gian mái ngói đỏ sân gạch phơi lúa
                Color32 wall = new Color32(236, 224, 192, 255);
                float mw = width * 0.56f;
                float md = depth * 0.34f;
                float mz = -depth * 0.16f;
                mesh.AddBox(new Vector3(0.8f, 1.85f, mz), new Vector3(mw, 3.7f, md), wall, VnResTileRed);
                AddVnGableRoof(mesh, 0.8f, 3.7f, mz, mw + 1.1f, md + 1.2f, 2.3f, VnResTileRed, wall);
                // Side kitchen wing (nhà ngang)
                mesh.AddBox(new Vector3(-halfW + 3.0f, 1.55f, 1.2f), new Vector3(3.4f, 3.1f, 6.2f), wall, VnResTileRed);
                AddVnGableRoof(mesh, -halfW + 3.0f, 3.1f, 1.2f, 3.8f, 6.6f, 1.4f, VnResTileRed, wall);
                if (detail)
                {
                    // Verandah wooden columns + golden paddy drying mat
                    for (int i = -1; i <= 1; i++)
                        mesh.AddBox(new Vector3(0.8f + i * (mw * 0.34f), 1.6f, mz + md * 0.5f + 0.7f),
                            new Vector3(0.24f, 3.2f, 0.24f), VnResWood, VnResWood);
                    mesh.AddFlatQuad(0.5f, 2.2f, halfW - 2.6f, halfD - 2.2f, 0.056f, VnResPaddyGold);
                }
            }
            else if (variant == 1)
            {
                // Variant 1: Nhà mái Nhật 1 tầng tường trắng ngói than
                Color32 wall = new Color32(242, 244, 246, 255);
                float mw = width * 0.62f;
                float md = depth * 0.42f;
                float mz = -depth * 0.12f;
                mesh.AddBox(new Vector3(0f, 2.15f, mz), new Vector3(mw, 4.3f, md), wall, VnResRoofCharcoal);
                AddVnHipRoof(mesh, 0f, 4.3f, mz, mw + 1.6f, md + 1.6f, 2.1f, VnResRoofCharcoal);
                if (detail)
                {
                    mesh.AddBox(new Vector3(0f, 0.25f, mz + md * 0.5f + 0.9f),
                        new Vector3(3.8f, 0.5f, 1.8f), VnResPaving, VnResLineWhite);
                    var center = new Vector3(0f, 2.15f, mz);
                    var size = new Vector3(mw, 4.3f, md);
                    mesh.AddFacadeRect(center, size, 0, -mw * 0.36f, -mw * 0.14f, 1.1f, 3.0f, VnResGlassBlue, BuildingSurface.Glazing);
                    mesh.AddFacadeRect(center, size, 0, mw * 0.14f, mw * 0.36f, 1.1f, 3.0f, VnResGlassBlue, BuildingSurface.Glazing);
                    mesh.AddFacadeRect(center, size, 0, -1.1f, 1.1f, 0.4f, 3.1f, VnResWood, BuildingSurface.Panel);
                }
            }
            else if (variant == 2)
            {
                // Variant 2: Nhà mái Thái 2 tầng có cổng sắt + vườn cây
                Color32 wall = new Color32(238, 232, 218, 255);
                float mw = width * 0.50f;
                float md = depth * 0.40f;
                float mz = -depth * 0.12f;
                mesh.AddBox(new Vector3(1.2f, 3.3f, mz), new Vector3(mw, 6.6f, md), wall, VnResRoofNavy);
                AddVnGableRoof(mesh, 1.2f, 6.6f, mz, mw + 1.2f, md + 1.2f, 2.6f, VnResRoofNavy, wall);
                // Front projecting porch roof
                AddVnGableRoof(mesh, 1.2f, 3.6f, mz + md * 0.5f + 0.9f, mw * 0.45f, 2.2f, 1.2f, VnResRoofNavy, wall);
                if (detail)
                {
                    var center = new Vector3(1.2f, 3.3f, mz);
                    var size = new Vector3(mw, 6.6f, md);
                    mesh.AddFacadeRect(center, size, 0, -mw * 0.34f, mw * 0.34f, 4.2f, 5.8f, VnResGlassBlue, BuildingSurface.Glazing);
                    mesh.AddFacadeRect(center, size, 0, -mw * 0.28f, mw * 0.28f, 0.6f, 2.8f, VnResWood, BuildingSurface.Panel);
                    // Iron front gate bars
                    mesh.AddBox(new Vector3(gateX, 1.1f, halfD - 0.28f), new Vector3(3.4f, 2.1f, 0.14f), VnResIronDark, VnResGoldAccent);
                }
            }
            else
            {
                // Variant 3: Nhà vườn Nam Bộ hàng hiên rộng + ao/vườn sau
                Color32 wall = new Color32(226, 238, 224, 255);
                float mw = width * 0.58f;
                float md = depth * 0.34f;
                float mz = 0.2f;
                mesh.AddBox(new Vector3(0f, 1.9f, mz), new Vector3(mw, 3.8f, md), wall, VnResTileRed);
                AddVnHipRoof(mesh, 0f, 3.8f, mz, mw + 2.0f, md + 2.6f, 2.0f, VnResTileRed);
                // Rear fish pond (ao cá)
                mesh.AddFlatQuad(-halfW + 2.0f, -halfD + 1.4f, halfW - 2.0f, -depth * 0.22f, 0.055f, VnResWater);
                if (detail)
                {
                    for (int i = -2; i <= 2; i++)
                        mesh.AddBox(new Vector3(i * (mw * 0.22f), 1.6f, mz + md * 0.5f + 1.1f),
                            new Vector3(0.22f, 3.2f, 0.22f), VnResLineWhite, VnResLineWhite);
                }
            }

            if (level == 2)
            {
                // Level 2 upgrade: brick courtyard + ornamental wall caps
                mesh.AddFlatQuad(-halfW + 1.0f, 0.4f, halfW - 1.0f, halfD - 0.5f, 0.054f, VnResBrickYard);
                if (detail)
                {
                    mesh.AddBox(new Vector3(gateX - 2.1f, 2.38f, halfD - 0.25f), new Vector3(0.68f, 0.18f, 0.68f), VnResGoldAccent, VnResGoldAccent);
                    mesh.AddBox(new Vector3(gateX + 2.1f, 2.38f, halfD - 0.25f), new Vector3(0.68f, 0.18f, 0.68f), VnResGoldAccent, VnResGoldAccent);
                }
            }
            else if (level >= 3)
            {
                // Level 3 upgrade: dedicated side car garage (gara ô tô) + paved driveway + lush garden
                float garageX = -halfW + 3.4f;
                float garageZ = -depth * 0.04f;
                mesh.AddBox(new Vector3(garageX, 1.75f, garageZ), new Vector3(4.6f, 3.5f, 6.2f), VnResWallPalettes[0], VnResRoofNavy);
                AddVnGableRoof(mesh, garageX, 3.5f, garageZ, 5.0f, 6.6f, 1.3f, VnResRoofNavy, VnResWallPalettes[0]);
                mesh.AddFlatQuad(garageX - 2.2f, garageZ + 3.1f, garageX + 2.2f, halfD - 0.4f, 0.056f, VnResPaving);
                if (detail)
                {
                    mesh.AddBox(new Vector3(garageX, 1.35f, garageZ + 3.14f), new Vector3(3.4f, 2.5f, 0.14f), VnResIronDark, VnResIronDark);
                    AddVnTree(mesh, -halfW + 2.4f, halfD - 2.4f, 1.05f, detail);
                }
            }
            if (detail)
            {
                AddVnPerimeterFence(mesh, halfW, halfD, gateX, 4.2f, level >= 2 ? VnResWallPalettes[0] : VnResFence, variant == 3);
                AddVnTree(mesh, -halfW + 2.2f, -halfD + 2.4f, level >= 3 ? 1.15f : 1.0f, detail);
                AddVnTree(mesh, halfW - 2.2f, -halfD + 2.6f, level >= 3 ? 1.25f : 1.15f, detail);
                AddVnTree(mesh, halfW - 2.0f, halfD - 2.4f, 0.9f, detail);
            }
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
                else AddVnGableRoof(mesh, cx, vh, cz, vw + 1.2f, vd + 1.2f, 2.4f, roof, wall);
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
