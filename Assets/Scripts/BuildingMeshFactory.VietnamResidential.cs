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

        private static readonly Color32 VnResMetal = new Color32(148, 152, 153, 255);
        private static readonly Color32 VnResSolar = new Color32(55, 68, 85, 255);
        private static readonly Color32 VnResLamp = new Color32(220, 203, 162, 3);
        internal const float IntegratedParkingSurfaceY = .087f;
        internal const float LegacyResidentialEntryY = .052f;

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
            float baseHeight = BuildingCatalog.Get(model).Height;
            switch (model)
            {
                case BuildingModel.VnRuralHome:
                    BuildVnRuralHome(mesh, width, depth, style, detail, level);
                    break;
                case BuildingModel.VnTownhouseRow:
                    BuildVnTownhouseRow(mesh, width, depth, style, detail, level);
                    break;
                case BuildingModel.VnMiniApartment:
                    BuildVnMiniApartment(mesh, width, depth, baseHeight, style, detail, level);
                    break;
                case BuildingModel.VnSocialHousing:
                    BuildVnSocialHousing(mesh, width, depth, style, detail, level);
                    break;
                case BuildingModel.VnVillaCompound:
                    BuildVnVillaCompound(mesh, width, depth, style, detail, level);
                    break;
                case BuildingModel.VnMidriseCondo:
                    BuildVnMidriseCondo(mesh, width, depth, baseHeight, style, detail, level);
                    break;
                case BuildingModel.VnLuxuryCondo:
                    BuildVnLuxuryCondo(mesh, width, depth, baseHeight, style, detail, level);
                    break;
                case BuildingModel.VnMegaUrban:
                    BuildVnMegaUrban(mesh, width, depth, baseHeight, style, detail, level);
                    break;
            }
            DrawIntegratedParking(mesh, model, width, depth, VnResAsphalt, VnResLineWhite, detail);
            mesh.SetFrame(Vector3.zero, 0);
        }

        private static void DrawIntegratedParking(MeshBuilder mesh, BuildingModel model,
            float width, float depth, Color32 asphalt, Color32 paint, bool detail)
        {
            if (!IntegratedParkingLayout.TryCreate(model, width, depth, out var layout)) return;
            var gate = layout.GateIn;
            var entry = layout.EntryAisle;
            var first = layout.BayPosition(0);
            var last = layout.BayPosition(layout.Capacity - 1);
            float left = first.X - IntegratedParkingLayout.BayWidth * .5f;
            float right = last.X + IntegratedParkingLayout.BayWidth * .5f;
            float front = first.Z + IntegratedParkingLayout.BayLength * .5f;
            float rear = first.Z - IntegratedParkingLayout.BayLength * .5f;
            float apronLeft = Math.Min(left, gate.X - 1.6f);
            float apronRight = Math.Max(right, gate.X + 1.6f);
            float mouth = entry.Z + IntegratedParkingLayout.AisleWidth * .5f;
            const float y = IntegratedParkingSurfaceY;
            mesh.AddFlatQuad(left, rear, right, front, y, asphalt);
            mesh.AddFlatQuad(apronLeft, front, apronRight, mouth, y, Darken(asphalt, .92f));
            mesh.AddFlatQuad(gate.X - 1.6f, mouth, gate.X + 1.6f, depth * .5f, y, Darken(asphalt, .92f));
            if (!detail) return;
            const float stripe = .06f;
            for (int bay = 0; bay <= layout.Capacity; bay++)
            {
                float x = left + bay * IntegratedParkingLayout.BayWidth;
                mesh.AddFlatQuad(x - stripe, rear, x + stripe, front, y + .01f, paint);
            }
            mesh.AddFlatQuad(left, rear - stripe, right, rear + stripe, y + .01f, paint);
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

        private static float AddResidentialMassing(MeshBuilder mesh, float x, float y, float z,
            float width, float depth, float floorHeight, in ResidentialFloorPlan floors, int style,
            Color32 wall, Color32 trim, Color32 glass, bool detail, bool pitchedRoof, byte level)
        {
            // Each orientation has the same net plate area in its own fixed envelope.
            int layout = style % 3;
            var shaft = ResidentialFloorPlan.Shaft(x, z, width, depth, style);
            var (shaftX, shaftZ, shaftW, shaftD) = shaft;
            float roofY = y + floorHeight * floors.MainStoreys;
            VnResTowerSection(mesh, shaftX, y, shaftZ, shaftW, shaftD, floorHeight,
                floors.MainStoreys, wall, trim, glass, detail, style);

            var (capX, capZ, capW, capD) = floors.Setback(shaft, style);
            if (floors.SetbackStoreys > 0)
            {
                VnResParapet(mesh, shaftX, roofY, shaftZ, shaftW, shaftD, trim, detail);
                VnResTowerSection(mesh, capX, roofY, capZ, capW, capD, floorHeight,
                    floors.SetbackStoreys, Darken(wall, .91f), trim, glass, detail, style);
                roofY += floorHeight * floors.SetbackStoreys;
            }

            if (pitchedRoof && layout != 2)
            {
                if (layout == 0) AddVnGableRoof(mesh, capX, roofY, capZ, capW, capD, .95f, .06f, trim, wall);
                else AddVnHipRoof(mesh, capX, roofY, capZ, capW, capD, .78f, trim);
            }
            else
            {
                VnResParapet(mesh, capX, roofY, capZ, capW, capD, trim, detail);
                if (detail && capW >= 4f && capD >= 3f)
                    VnResRoofServices(mesh, capX, roofY, capZ, capW, capD, wall, trim, level >= 3);
            }
            return roofY;
        }

        private static float AddVnTower(MeshBuilder mesh, float x, float y, float z,
            float width, float depth, float height, int storeys, Color32 wall, Color32 trim, Color32 glass, bool detail,
            byte level, int style)
        {
            storeys = ResidentialFloorPlan.TowerBaseStoreys(height, storeys);
            var floors = ResidentialFloorPlan.ForLevel(storeys, level);
            return AddResidentialMassing(mesh, x, y, z, width, depth, height / storeys,
                floors, style, wall, trim, glass, detail, pitchedRoof: false, level: level);
        }

        internal static void BuildResidentialTubeMesh(MeshBuilder mesh, float width, float depth, int style,
            Vector3 center, bool detail, byte level, int baseStoreys = 3)
        {
            var floors = ResidentialFloorPlan.ForLevel(baseStoreys - 1, level, .60f);
            float widthM = width - .10f, depthM = depth - 1.40f;
            float z = center.z - .40f;
            var wall = TubeWallPalette[style % TubeWallPalette.Length];
            var trim = TubeRoofPalette[style % TubeRoofPalette.Length];
            AddResidentialMassing(mesh, center.x, center.y, z, widthM, depthM, BuildingManagerV2.ResidentialStorey,
                floors, style, wall, trim, VnResGlassBlue, detail, pitchedRoof: true, level: level);
            var (entryX, entryZ, entryWidth, entryDepth) = ResidentialFloorPlan.Shaft(center.x, z, widthM, depthM, style);
            float facade = entryZ + entryDepth * .5f;
            float curb = center.z + depth * .5f;
            float doorHalf = Mathf.Min(1.20f, entryWidth * .31f);
            mesh.AddFlatQuad(entryX - doorHalf, facade, entryX + doorHalf, curb - .04f, .04f, VnResPaving);
            if (detail)
            {
                VnResRecess(mesh, entryX - doorHalf, entryX + doorHalf, .1f, 2.42f, facade, .14f,
                    style == 3 ? VnResIronDark : VnResGlassDark, trim, style != 3,
                    style == 3 ? BuildingSurface.Panel : BuildingSurface.Glazing);
                float projection = Math.Min(style == 0 ? 1.15f : .65f, curb - facade - .08f);
                Color32 canopyColor = style == 0 ? VnResSignBlue : style == 2 ? VnResSignRed : trim;
                mesh.AddBox(new Vector3(entryX, 2.63f, facade + projection * .5f),
                    new Vector3(doorHalf * 2f + .18f, .16f, projection), canopyColor, trim, bottom: true,
                    wallSurface: NightSignage);
                if (style == 0 || style == 2)
                {
                    mesh.AddQuad(
                        new Vector3(entryX - doorHalf, 2.74f, facade + .04f),
                        new Vector3(entryX + doorHalf, 2.74f, facade + .04f),
                        new Vector3(entryX + doorHalf, 3.16f, facade + .04f),
                        new Vector3(entryX - doorHalf, 3.16f, facade + .04f),
                        Vector3.forward, canopyColor, NightSignage);
                }
            }
        }

        internal static void BuildLegacyResidentialMesh(MeshBuilder mesh, in BuildingEntity building, bool detail)
        {
            int style = building.Style % 3;
            int baseStoreys = ResidentialFloorPlan.LegacyBaseStoreys(building.Model, building.Density);
            float width = building.Width * .82f, depth = building.Depth * .70f;
            float halfWidth = building.Width * .5f, halfDepth = building.Depth * .5f;
            var entry = LegacyResidentialEntry(building);
            mesh.AddFlatQuad(-halfWidth, -halfDepth, halfWidth, halfDepth, .032f, VnResGrass);
            mesh.AddFlatQuad(-halfWidth, halfDepth - Mathf.Min(1.2f, building.Depth * .18f), halfWidth, halfDepth,
                .046f, VnResPaving);
            mesh.AddFlatQuad(entry.X - entry.HalfWidth, entry.Facade, entry.X + entry.HalfWidth, halfDepth,
                LegacyResidentialEntryY, VnResPaving);
            var floors = ResidentialFloorPlan.ForLevel(baseStoreys, building.Level);
            AddResidentialMassing(mesh, 0f, 0f, -building.Depth * .08f, width, depth, BuildingManagerV2.ResidentialStorey,
                floors, style, VnResWallPalettes[style], VnResTrimPalettes[style], VnResGlassBlue, detail,
                pitchedRoof: baseStoreys < 5, level: building.Level);
            VnResRecess(mesh, entry.X - entry.HalfWidth * .76f, entry.X + entry.HalfWidth * .76f, LegacyResidentialEntryY,
                2.40f, entry.Facade, .16f, VnResGlassDark, VnResTrimPalettes[style], detail, BuildingSurface.Glazing);
        }

        internal static (float X, float Facade, float HalfWidth) LegacyResidentialEntry(in BuildingEntity building)
        {
            var (x, z, width, depth) = ResidentialFloorPlan.Shaft(0f, -building.Depth * .08f,
                building.Width * .82f, building.Depth * .70f, building.Style % 3);
            return (x, z + depth * .5f, Mathf.Min(1.2f, Mathf.Min(building.Width * .20f, width * .29f)));
        }

        private static void VnResTowerSection(MeshBuilder mesh, float x, float from, float z, float w, float d, float floorH,
            int floors, Color32 wall, Color32 trim, Color32 glass, bool detail, int seed)
        {
            float h = floors * floorH;
            var center = new Vector3(x, from + h * .5f, z);
            var size = new Vector3(w, h, d);
            int layout = seed % 3;
            mesh.AddBox(center, size, wall, trim, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            int rowStep = detail ? 1 : Mathf.Max(1, floors / 4);
            Color32 mullion = VnResIronDark;
            for (int side = 0; side < 4; side++)
            {
                bool front = side == 0;
                float span = side < 2 ? w : d;
                // Full-height piers carry the face in front of the glazing without adding one solid box per window.
                if (detail) AddVnTowerPiers(mesh, side, center, size, span, wall, trim);
                int panes = detail ? front ? (layout == 0 ? 3 : 4) : 3 : 1;
                float bay = span * .84f / panes;
                int firstFloor = detail ? 0 : (rowStep - 1) / 2;
                for (int floor = firstFloor; floor < floors; floor += rowStep)
                {
                    float floorY = from + floor * floorH;
                    for (int pane = 0; pane < panes; pane++)
                    {
                        float left = -span * .42f + pane * bay;
                        int variant = (seed + floor * 3 + pane * 7 + side + 256) & 7;
                        Color32 tint = variant == 1 ? VnResGlassWarm : Darken(glass, .80f + variant * .035f);
                        float sillY = floorY + floorH * .25f;
                        float headY = floorY + floorH * .83f;
                        mesh.AddFacadeRect(center, size, side, left + .07f, left + bay - .07f,
                            sillY, headY, tint, BuildingSurface.Glazing);
                        if (detail && front)
                        {
                            float midpoint = left + bay * .5f;
                            var projectingFrame = size + Vector3.forward * .14f;
                            mesh.AddFacadeRect(center, projectingFrame, side, midpoint - .027f, midpoint + .027f,
                                sillY, headY, mullion, BuildingSurface.Panel);
                            mesh.AddFacadeRect(center, projectingFrame, side, left + .07f, left + bay - .07f,
                                sillY + .53f, sillY + .58f, mullion, BuildingSurface.Panel);
                        }
                    }

                    if (front && (detail || floor == firstFloor) && (layout == 0 || (floor & 1) == 0))
                    {
                        float offset = layout == 1 ? ((floor / 2 & 1) == 0 ? -.20f : .20f) * w : 0f;
                        float balconyWidth = w * (layout == 0 ? .72f : layout == 1 ? .36f : .54f);
                        if (detail)
                            VnResBalcony(mesh, x + offset, floorY + floorH * .20f, z + d * .5f, balconyWidth, trim, glass);
                        else
                            mesh.AddSimpleBox(new Vector3(x + offset, floorY + floorH * .20f, z + d * .5f + .18f),
                                new Vector3(balconyWidth, .16f, .36f), trim, trim);
                    }
                    else if (detail && front)
                    {
                        mesh.AddBox(new Vector3(x, floorY + floorH * .21f, z + d * .5f + .09f),
                            new Vector3(w * .84f, .11f, .26f), mullion, trim);
                    }
                }
            }
        }

        private static void AddVnTowerPiers(MeshBuilder mesh, int side, Vector3 center, Vector3 size,
            float span, Color32 wall, Color32 trim)
        {
            bool zFace = side < 2;
            float outward = (side & 1) == 0 ? 1f : -1f;
            float depth = zFace ? size.z : size.x;
            float width = span > 18f ? .62f : .49f;
            for (int i = -1; i <= 1; i++)
            {
                float u = i * (span * .44f - width * .5f);
                float shift = outward * (depth * .5f + .10f);
                mesh.AddBox(center + (zFace ? new Vector3(u, 0, shift) : new Vector3(shift, 0, u)),
                    zFace ? new Vector3(width, size.y, .35f) : new Vector3(.35f, size.y, width),
                    i == 0 ? Darken(trim, .83f) : wall, wall, wallSurface: BuildingSurface.Masonry);
            }
        }

        private static void VnResBalcony(MeshBuilder mesh, float x, float y, float facadeZ, float width, Color32 slab, Color32 glass)
        {
            const float projection = .94f;
            float half = width * .5f;
            float front = facadeZ + projection;
            mesh.AddBox(new Vector3(x, y - .09f, facadeZ + projection * .47f),
                new Vector3(width, .18f, projection * 1.10f), Darken(slab, .72f), slab, bottom: true);
            float left = x - half + .07f;
            float right = x + half - .07f;
            mesh.AddQuad(new Vector3(left, y + .12f, front), new Vector3(right, y + .12f, front),
                new Vector3(right, y + 1f, front), new Vector3(left, y + 1f, front),
                Vector3.forward, Darken(glass, .91f), BuildingSurface.Panel);
            mesh.AddBox(new Vector3(x, y + 1.02f, front), new Vector3(width, .075f, .085f), VnResIronDark, slab);
            mesh.AddQuad(new Vector3(left, y + .12f, facadeZ + .12f), new Vector3(left, y + .12f, front),
                new Vector3(left, y + 1f, front), new Vector3(left, y + 1f, facadeZ + .12f),
                Vector3.left, Darken(glass, .82f), BuildingSurface.Panel);
            mesh.AddQuad(new Vector3(right, y + .12f, front), new Vector3(right, y + .12f, facadeZ + .12f),
                new Vector3(right, y + 1f, facadeZ + .12f), new Vector3(right, y + 1f, front),
                Vector3.right, Darken(glass, .82f), BuildingSurface.Panel);
        }

        private static void VnResParapet(MeshBuilder mesh, float x, float roofY, float z, float w, float d,
            Color32 color, bool detail)
        {
            mesh.AddBox(new Vector3(x, roofY + .12f, z), new Vector3(w + .22f, .24f, d + .22f),
                Darken(color, .80f), color, bottom: true, topSurface: BuildingSurface.Roof);
            if (!detail) return;
            for (int side = -1; side <= 1; side += 2)
            {
                float wallZ = z + side * (d * .5f - .12f);
                float wallX = x + side * (w * .5f - .12f);
                mesh.AddBox(new Vector3(x, roofY + .55f, wallZ),
                    new Vector3(w, .64f, .22f), color, VnResPaving);
                mesh.AddBox(new Vector3(wallX, roofY + .55f, z),
                    new Vector3(.22f, .64f, d - .45f), color, VnResPaving);
            }
        }

        private static void VnResRoofServices(MeshBuilder mesh, float x, float deckY, float z, float w, float d,
            Color32 wall, Color32 trim, bool solar)
        {
            float y = deckY + .24f;
            float plantZ = z - d * .23f;
            mesh.AddBox(new Vector3(x, y + 1.06f, plantZ),
                new Vector3(w * .31f, 2.12f, d * .30f), Darken(wall, .88f), trim,
                wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            VnResRecess(mesh, x - .43f, x + .43f, y + .10f, y + 1.89f, plantZ + d * .15f,
                .12f, VnResIronDark, trim, false, BuildingSurface.Panel);
            float chillerX = x - w * .30f;
            mesh.AddBox(new Vector3(chillerX, y + .43f, plantZ), new Vector3(w * .18f, .86f, 1.7f),
                VnResMetal, VnResPaving, wallSurface: BuildingSurface.Panel);
            mesh.AddCylinder(new Vector3(chillerX, y + .86f, plantZ), .50f, .50f, .07f, 8,
                VnResIronDark, true, VnResIronDark);
            mesh.AddBox(new Vector3(x - w * .23f, y + .29f, plantZ), new Vector3(w * .17f, .28f, .39f),
                VnResPlinth, VnResMetal);
            if (!solar) return;
            float panelW = w * .53f;
            float panelZ = z + d * .20f;
            for (int side = -1; side <= 1; side += 2)
            {
                float supportX = x + side * panelW * .40f;
                mesh.AddBox(new Vector3(supportX, y + .18f, panelZ + .76f),
                    new Vector3(.10f, .36f, .11f), VnResIronDark, VnResMetal);
                mesh.AddBox(new Vector3(supportX, y + .40f, panelZ - .76f),
                    new Vector3(.10f, .8f, .11f), VnResIronDark, VnResMetal);
            }
            mesh.AddQuad(new Vector3(x - panelW * .5f, y + .36f, panelZ + .81f),
                new Vector3(x + panelW * .5f, y + .36f, panelZ + .81f),
                new Vector3(x + panelW * .5f, y + .8f, panelZ - .81f),
                new Vector3(x - panelW * .5f, y + .8f, panelZ - .81f), Vector3.up, VnResSolar, BuildingSurface.Panel);
            mesh.AddBox(new Vector3(x, y + .36f, panelZ + .81f), new Vector3(panelW, .09f, .08f), VnResIronDark, VnResMetal);
            mesh.AddBox(new Vector3(x, y + .80f, panelZ - .81f), new Vector3(panelW, .09f, .08f), VnResIronDark, VnResMetal);
        }

        private static void VnResPodium(MeshBuilder mesh, float x, float z, float w, float d, float h,
            Color32 trim, Color32 roof, bool detail)
        {
            var center = new Vector3(x, h * .5f, z);
            mesh.AddBox(center, new Vector3(w, h, d), trim, roof,
                wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            float front = z + d * .5f;
            mesh.AddBox(new Vector3(x, .22f, z), new Vector3(w + .12f, .40f, d + .12f),
                VnResPlinth, VnResPaving, wallSurface: BuildingSurface.Masonry);
            if (!detail) return;

            const float podiumFloor = 4.0f;
            float bay = w * .86f / 5f;
            for (int i = -2; i <= 2; i++)
            {
                float bx = x + i * bay;
                float glassWidth = bay * .41f;
                VnResRecess(mesh, bx - glassWidth, bx + glassWidth, .45f, podiumFloor - .55f,
                    front, .35f, i == 0 ? VnResGlassBlue : VnResGlassDark, VnResPlinth, true);
                VnResRecess(mesh, bx - glassWidth, bx + glassWidth, podiumFloor + .31f, h - .62f,
                    front, .23f, i == 1 ? VnResGlassWarm : VnResGlassBlue, trim, true);
            }
            mesh.AddBox(new Vector3(x, podiumFloor + .04f, front + .11f),
                new Vector3(w - .3f, .22f, .50f), VnResGoldAccent, roof, wallSurface: NightSignage);
        }

        private static void VnResEntranceCanopy(MeshBuilder mesh, float x, float floorZ, float w, float d, float height, Color32 trim)
        {
            float front = floorZ + d * .5f - .3f;
            mesh.AddBox(new Vector3(x, height, floorZ), new Vector3(w, .32f, d), VnResIronDark, trim, bottom: true);
            for (int side = -1; side <= 1; side += 2)
            {
                float colX = x + side * w * .42f;
                mesh.AddBox(new Vector3(colX, height * .5f, front),
                    new Vector3(.42f, height, .42f), VnResPlinth, VnResMetal);
                mesh.AddQuad(new Vector3(colX - .36f, height - .165f, front),
                    new Vector3(colX + .36f, height - .165f, front),
                    new Vector3(colX + .36f, height - .165f, front - .18f),
                    new Vector3(colX - .36f, height - .165f, front - .18f), Vector3.down, VnResLamp);
            }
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
            float mz = -depth * .20f - 2.1f;
            var (porchX, shaftZ, shaftW, shaftD) = ResidentialFloorPlan.Shaft(mx, mz, mw, md, variant);
            float facadeZ = shaftZ + shaftD * .5f;
            Color32 wall = VnResWallPalettes[(variant + 2) % VnResWallPalettes.Length];
            Color32 roof = variant == 1 ? VnResRoofCharcoal : variant == 2 ? VnResRoofNavy : VnResTileRed;

            mesh.AddFlatQuad(-halfW + .15f, -halfD + .15f, halfW - .15f, halfD - .15f, .035f, VnResGrass);
            mesh.AddFlatQuad(-halfW + 1.2f, .5f, halfW - 1.2f, halfD - .6f, .048f,
                variant == 0 || level == 2 ? VnResBrickYard : VnResPaving);
            mesh.AddBox(new Vector3(mx, .26f, mz), new Vector3(mw + .12f, .46f, md + .08f),
                VnResPlinth, VnResPaving, wallSurface: BuildingSurface.Masonry);
            var floors = ResidentialFloorPlan.ForLevel(variant == 2 ? 2 : 1, level);
            AddResidentialMassing(mesh, mx, .44f, mz, mw, md, BuildingManagerV2.ResidentialStorey, floors,
                variant, wall, roof, VnResGlassBlue, detail, pitchedRoof: true, level: level);

            float porchW = shaftW * (variant == 0 || variant == 3 ? .94f : .64f);
            VnResPorch(mesh, porchX, facadeZ, porchW, variant == 0 ? VnResWood : VnResPlinth, detail);
            if (detail)
            {
                float doorHalf = Mathf.Min(1.05f, shaftW * .16f);
                VnResRecess(mesh, porchX - doorHalf, porchX + doorHalf, .33f, 2.62f, facadeZ, .27f,
                    variant == 0 ? VnResWood : VnResGlassDark, VnResPlinth, variant != 0,
                    variant == 0 ? BuildingSurface.Panel : BuildingSurface.Glazing);
                float w = Mathf.Min(.68f, shaftW * .11f);
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = porchX + side * shaftW * .31f;
                    VnResRecess(mesh, x - w, x + w, 1.04f, 2.48f, facadeZ, .22f, VnResGlassBlue, wall, true);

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
            if (variant == 0 && sideGap > 3.35f)
            {
                float wingW = Mathf.Min(4.25f, sideGap - .35f);
                float wingD = Mathf.Min(5.8f, depth * .29f);
                float wingX = -halfW + .64f + wingW * .5f;
                float wingZ = -depth * .16f;
                const float wingH = 2.88f;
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
        private static void BuildVnTownhouseRow(MeshBuilder mesh, float width, float depth, int style, bool detail, byte level)
        {
            int variant = ((style % 3) + 3) % 3;
            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;

            // Continuous front sidewalk/driveway apron
            mesh.AddFlatQuad(-halfW + 0.1f, -halfD + 0.1f, halfW - 0.1f, halfD - 0.1f, 0.04f, VnResPaving);
            const int units = 7;
            float unitW = width / units;
            VietnamResidentialLayout.ParkingBounds(BuildingModel.VnTownhouseRow, width, depth,
                out _, out _, out float parkingFront, out _);
            float rear = -halfD + .35f;
            parkingFront = Math.Min(parkingFront, halfD - IntegratedParkingLayout.FrontSetback - IntegratedParkingLayout.AisleWidth - IntegratedParkingLayout.BayLength - .2f);
            float houseD = parkingFront - .25f - rear;
            float houseZ = rear + houseD * .5f;
            for (int i = 0; i < units; i++)
            {
                float ux = -halfW + (i + 0.5f) * unitW;
                int storeys = 3 + (i + variant) % 3;
                int unitStyle = (variant == 0) ? (i % 2 == 0 ? 0 : 3) : (variant == 1 ? 1 : (i % 2 == 0 ? 2 : 0));
                BuildResidentialTubeMesh(mesh, unitW, houseD, unitStyle, new Vector3(ux, 0f, houseZ), detail, level, storeys);
                if (detail)
                {
                    mesh.AddFlatQuad(ux - unitW * .42f, parkingFront - .23f, ux + unitW * .42f,
                        parkingFront - .09f, .052f, VnResPlinth);
                }
            }
        }

        // 3. VnMiniApartment (24m x 24m, 5-7 storeys, wide motorbike ground floor, 3 variants)
        private static void BuildVnMiniApartment(MeshBuilder mesh, float width, float depth, float height, int style, bool detail, byte level)
        {
            int variant = ((style % 3) + 3) % 3;
            float halfW = width * 0.5f;
            float halfD = depth * 0.5f;
            Color32 wall = VnResWallPalettes[variant];
            Color32 trim = VnResTrimPalettes[variant];

            mesh.AddFlatQuad(-halfW + 0.15f, -halfD + 0.15f, halfW - 0.15f, halfD - 0.15f, 0.04f, VnResAsphalt);
            VietnamResidentialLayout.ParkingBounds(BuildingModel.VnMiniApartment, width, depth,
                out _, out _, out float parkingFront, out _);
            float bw = width - 4f;
            float front = Math.Min(parkingFront - 1.0f, halfD - IntegratedParkingLayout.FrontSetback - IntegratedParkingLayout.AisleWidth - IntegratedParkingLayout.BayLength - .2f);
            float back = -halfD + 1.4f;
            float bd = front - back;
            float bz = (front + back) * .5f;
            int storeys = 5 + variant;
            const float lobbyTop = 3.85f;
            float upperH = Math.Max(13.5f, height - lobbyTop);

            // The motorbike hall is an open overhang with a rear core, rather than an enclosed block.
            float coreDepth = bd * .60f;
            mesh.AddBox(new Vector3(0f, lobbyTop * .5f, back + coreDepth * .5f),
                new Vector3(bw - .35f, lobbyTop, coreDepth), VnResRampDark, trim,
                wallSurface: BuildingSurface.Masonry);
            mesh.AddBox(new Vector3(0f, lobbyTop - .11f, bz), new Vector3(bw, .22f, bd),
                VnResPlinth, trim, bottom: true);
            for (int c = -2; c <= 2; c++)
                mesh.AddBox(new Vector3(c * bw * .215f, lobbyTop * .5f, front - .25f),
                    new Vector3(.44f, lobbyTop, .52f), VnResPlinth, VnResPaving,
                    wallSurface: BuildingSurface.Masonry);
            if (detail)
            {
                mesh.AddBox(new Vector3(0f, lobbyTop - .27f, front + .12f),
                    new Vector3(bw * .60f, .29f, .26f), variant == 2 ? VnResSignRed : VnResSignBlue, VnResMetal,
                    wallSurface: NightSignage);
                mesh.AddBox(new Vector3(0f, lobbyTop - .41f, front - .21f),
                    new Vector3(bw * .72f, .11f, .65f), VnResIronDark, trim, bottom: true);
            }
            AddVnTower(mesh, 0f, lobbyTop, bz, bw, bd, upperH, storeys - 1, wall, trim,
                VnResGlassBlue, detail, level, variant);
            if (!detail) return;
            AddVnTree(mesh, -halfW + 1.55f, halfD - 1.9f, .86f, true);
            AddVnTree(mesh, halfW - 1.55f, halfD - 1.9f, .86f, true);
        }

        // 4. VnSocialHousing (64m x 48m, 2-3 blocks 7-9 storeys + central sports court + tin motorbike shed, 3 variants)
        private static void BuildVnSocialHousing(MeshBuilder mesh, float width, float depth, int style, bool detail, byte level)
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
            AddVnTower(mesh, -halfW + 10.5f, 0f, -4f, 14f, 26f, blockH, storeys, wall, trim, VnResGlassBlue, detail, level, variant);
            AddVnTower(mesh, halfW - 10.5f, 0f, -4f, 14f, 26f, blockH, storeys, wall, trim, VnResGlassBlue, detail, level, variant);
            if (variant != 2)
            {
                AddVnTower(mesh, 0f, 0f, -halfD + 8.5f, 26f, 12f, blockH - 3f, storeys - 1, wall, trim, VnResGlassBlue, detail, level, variant);
            }

            // Corrugated-iron worker motorbike shed (nhà xe mái tôn)
            float shedX = -halfW + 12f;
            float shedZ = halfD - 6.5f;
            mesh.AddQuad(new Vector3(shedX - 8.4f, 3.03f, shedZ + 2.9f),
                new Vector3(shedX + 8.4f, 3.03f, shedZ + 2.9f),
                new Vector3(shedX + 8.4f, 3.48f, shedZ - 2.9f),
                new Vector3(shedX - 8.4f, 3.48f, shedZ - 2.9f), Vector3.up, VnResTinRoof, BuildingSurface.Roof);
            mesh.AddBox(new Vector3(shedX, 3.01f, shedZ + 2.86f),
                new Vector3(16.8f, .15f, .15f), VnResIronDark, VnResTinRoof);
            for (int i = -1; i <= 1; i++)
            {
                mesh.AddBox(new Vector3(shedX + i * 7.8f, 1.51f, shedZ + 2.62f),
                    new Vector3(.18f, 3.02f, .18f), VnResIronDark, VnResMetal);
                mesh.AddBox(new Vector3(shedX + i * 7.8f, 1.72f, shedZ - 2.62f),
                    new Vector3(.18f, 3.44f, .18f), VnResIronDark, VnResMetal);
            }

            if (detail)
            {
                AddVnPerimeterFence(mesh, halfW, halfD, gateX, 9f, VnResFence, false);
                AddVnTree(mesh, -14f, 8.5f, 1.1f, detail);
                AddVnTree(mesh, 14f, 8.5f, 1.1f, detail);
                AddVnTree(mesh, halfW - 4f, depth * .19f, 1.1f, detail);
            }
        }

        // 5. VnVillaCompound (48m x 36m, 4 garden villas + green hedge + private garages, 3 variants)
        private static void BuildVnVillaCompound(MeshBuilder mesh, float width, float depth, int style, bool detail, byte level)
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

            // Place the homes behind the existing drive and parking rectangle.
            VietnamResidentialLayout.ParkingBounds(BuildingModel.VnVillaCompound, width, depth,
                out _, out _, out float parkingFront, out _);
            float villaDepth = Mathf.Min(10f, (parkingFront + halfD) * .70f);
            float cz = parkingFront - villaDepth * .5f - 1.7f;
            int villaCount = variant == 2 ? 3 : 4;
            float cellW = (width - 3.2f) / villaCount;
            for (int i = 0; i < villaCount; i++)
            {
                float cx = (i - (villaCount - 1) * .5f) * cellW;
                float vw = cellW - 2.2f;
                var (doorX, shaftZ, shaftW, shaftD) = ResidentialFloorPlan.Shaft(cx, cz, vw, villaDepth, variant);
                float face = shaftZ + shaftD * .5f;
                var floors = ResidentialFloorPlan.ForLevel(2, level);
                AddResidentialMassing(mesh, cx, .30f, cz, vw, villaDepth, BuildingManagerV2.ResidentialStorey,
                    floors, variant, wall, roof, VnResGlassBlue, detail, pitchedRoof: true, level: level);
                mesh.AddBox(new Vector3(cx, .16f, cz),
                    new Vector3(vw + .12f, .30f, villaDepth + .12f), VnResPlinth, VnResPaving,
                    wallSurface: BuildingSurface.Masonry);
                if (!detail) continue;

                float left = doorX - shaftW * .23f;
                float right = doorX + shaftW * .21f;
                VnResRecess(mesh, left - 1.05f, left + 1.05f, .34f, 2.75f, face, .32f,
                    VnResGlassDark, VnResPlinth, true);
                VnResRecess(mesh, right - 1.12f, right + 1.12f, .26f, 2.50f, face, .27f,
                    VnResIronDark, VnResPlinth, false, BuildingSurface.Panel);
                mesh.AddBox(new Vector3(doorX, 3.29f, face + .39f),
                    new Vector3(shaftW * .83f, .24f, .91f), Darken(roof, .83f), roof, bottom: true);
                mesh.AddFlatQuad(cx - vw * .37f, face + .31f, cx + vw * .37f, parkingFront,
                    .055f, VnResPaving);
            }

            if (detail)
            {
                AddVnPerimeterFence(mesh, halfW, halfD, gateX, 6.8f, VnResFence, true);
                AddVnTree(mesh, 0f, -halfD + 1.1f, .84f, detail);
                AddVnTree(mesh, -halfW + 2.8f, 0f, 1.2f, detail);
                AddVnTree(mesh, halfW - 2.8f, 0f, 1.2f, detail);
            }
        }

        // 6. VnMidriseCondo (64m x 48m, 2 towers 14-18 storeys on shared 2-storey podium + basement ramp + playground)
        private static void BuildVnMidriseCondo(MeshBuilder mesh, float width, float depth, float height, int style, bool detail, byte level)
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
            VnResPodium(mesh, 0f, podZ, podW, podD, podiumH, trim, VnResPaving, detail);
            if (detail)
                VnResEntranceCanopy(mesh, 0f, podZ + podD * .5f + 1.67f, 11f, 3.63f, 3.82f, trim);

            // 2 residential towers (14-18 storeys)
            int storeys = 14 + variant * 2;
            float towerH = Math.Max(38f, height - podiumH);
            AddVnTower(mesh, -podW * 0.26f, podiumH, podZ, 17f, 16f, towerH, storeys, wall, trim, VnResGlassBlue, detail, level, variant);
            AddVnTower(mesh, podW * 0.26f, podiumH, podZ, 17f, 16f, towerH - 4.5f, storeys - 1, wall, trim, VnResGlassBlue, detail, level, variant);

            if (detail)
            {
                AddVnTree(mesh, -8f, depth * 0.19f, 1.2f, detail);
                AddVnTree(mesh, 8f, depth * 0.19f, 1.2f, detail);
                AddVnTree(mesh, halfW - 3.5f, -depth * 0.12f, 1.3f, detail);
            }
        }

        // 7. VnLuxuryCondo (96m x 64m, 3 towers 22-28 storeys L/U + outdoor pool + grand lobby + 2 basement ramps)
        private static void BuildVnLuxuryCondo(MeshBuilder mesh, float width, float depth, float height, int style, bool detail, byte level)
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

            // The glazed lobby and canopy meet the central arrival path before the parking strip.
            float lobbyZ = depth * .17f;
            mesh.AddBox(new Vector3(0f, 1.91f, lobbyZ), new Vector3(17.5f, 3.82f, 1.45f), trim, VnResPaving,
                wallSurface: BuildingSurface.Masonry);
            if (detail)
            {
                for (int bay = -2; bay <= 2; bay++)
                {
                    float x = bay * 3.20f;
                    VnResRecess(mesh, x - 1.4f, x + 1.4f, .32f, 3.18f, lobbyZ + .725f, .25f,
                        VnResGlassDark, VnResPlinth, true);
                }
                VnResEntranceCanopy(mesh, 0f, depth * .203f, 18f, 2.8f, 3.78f, trim);
            }

            // 3 high-rise luxury towers (22-28 storeys) in U or L arrangement
            const float podH = 8.4f;
            int storeys = 22 + variant * 3;
            float hMain = Math.Max(66f, height - podH);
            float hWing = hMain - 9.0f;
            if (variant == 1)
            {
                // L-shape layout
                VnResPodium(mesh, -halfW + 15f, -4f, 24f, 34f, podH, trim, VnResGrass, detail);
                VnResPodium(mesh, 10f, -halfD + 14f, 58f, 20f, podH, trim, VnResGrass, detail);
                AddVnTower(mesh, -halfW + 15f, podH, 6f, 20f, 18f, hWing, storeys - 2, wall, trim, glass, detail, level, variant);
                AddVnTower(mesh, -10f, podH, -halfD + 14f, 22f, 18f, hMain, storeys, wall, trim, glass, detail, level, variant);
                AddVnTower(mesh, 24f, podH, -halfD + 14f, 20f, 18f, hWing, storeys - 2, wall, trim, glass, detail, level, variant);
            }
            else
            {
                // U-shape layout framing the central pool
                VnResPodium(mesh, -halfW + 14f, -4f, 22f, 34f, podH, trim, VnResGrass, detail);
                VnResPodium(mesh, halfW - 14f, -4f, 22f, 34f, podH, trim, VnResGrass, detail);
                VnResPodium(mesh, 0f, -halfD + 13f, 56f, 18f, podH, trim, VnResGrass, detail);
                AddVnTower(mesh, -halfW + 14f, podH, 4f, 19f, 18f, hWing, storeys - 2, wall, trim, glass, detail, level, variant);
                AddVnTower(mesh, halfW - 14f, podH, 4f, 19f, 18f, hWing, storeys - 2, wall, trim, glass, detail, level, variant);
                AddVnTower(mesh, 0f, podH, -halfD + 13f, 24f, 17f, hMain, storeys, wall, trim, glass, detail, level, variant);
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
        private static void BuildVnMegaUrban(MeshBuilder mesh, float width, float depth, float height, int style, bool detail, byte level)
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
            mesh.AddBox(new Vector3(-11f, 4.8f, halfD - 13f), new Vector3(2.4f, 9.6f, 2.4f), wall, VnResGoldAccent);
            mesh.AddBox(new Vector3(11f, 4.8f, halfD - 13f), new Vector3(2.4f, 9.6f, 2.4f), wall, VnResGoldAccent);
            mesh.AddBox(new Vector3(0f, 9.4f, halfD - 13f), new Vector3(26f, 2.2f, 3.0f), trim, VnResGoldAccent);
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
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                float tx = (i % 2 == 0 ? -1 : 1) * width * .315f;
                float tz = front ? depth * .066f : -depth * .133f;
                float th = front ? hSide : hTall;
                int st = front ? storeys - 3 : storeys;
                VnResPodium(mesh, tx, tz, 24f, 20f, podH, trim, VnResPaving, detail);
                AddVnTower(mesh, tx, podH, tz, 21f, 19f, th, st, wall, trim, glass, detail, level, variant);
                if (front)
                {
                    float rearFront = -depth * .133f + 10f;
                    float frontRear = tz - 10f;
                    float length = frontRear - rearFront + .2f;
                    VnResPodium(mesh, tx, (frontRear + rearFront) * .5f, 12f, length, 5.8f, trim, VnResGrass, detail);
                    if (detail)
                        VnResEntranceCanopy(mesh, tx, tz + 10.8f, 10f, 1.9f, 3.91f, trim);
                }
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
