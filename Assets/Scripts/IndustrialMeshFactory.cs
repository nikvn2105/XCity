using UnityEngine;

namespace XCity
{
    internal static class IndustrialMeshFactory
    {
        private const float CatalogStackHeightRatio = 1.08f;
        private static readonly Vector3 DieselStack = new Vector3(-1.02f, 2.27f, -1.10f);
        private const float DieselStackSpacing = 0.48f;
        private static readonly Vector3 CoalStack = new Vector3(-1.17f, 4.14f, -1.20f);
        private static readonly Vector3 FusionVent = new Vector3(1.16f, 1.22f, -0.94f);

        // CS2 Industrial Palette
        private static readonly Color32 PadAsphalt = new Color32(114, 116, 118, 255);
        private static readonly Color32 ApronConcrete = new Color32(158, 156, 150, 255);
        private static readonly Color32 BasaltPlinth = new Color32(64, 68, 74, 255);
        private static readonly Color32 SteelBeam = new Color32(76, 82, 90, 255);
        private static readonly Color32 RoofDark = new Color32(82, 88, 96, 255);
        private static readonly Color32 RoofLight = new Color32(142, 148, 154, 255);
        private static readonly Color32 SafetyYellow = new Color32(226, 176, 48, 255);
        private static readonly Color32 OxideRed = new Color32(168, 68, 54, 255);
        private static readonly Color32 LogisticsBlue = new Color32(54, 104, 156, 255);
        private static readonly Color32 SafetyOrange = new Color32(208, 104, 44, 255);
        private static readonly Color32 DarkShutter = new Color32(48, 52, 58, 255);
        private static readonly Color32 ShutterMetal = new Color32(148, 152, 156, 255);
        private static readonly Color32 DarkGlass = new Color32(66, 90, 112, 255);
        private static readonly Color32 TankSilver = new Color32(198, 202, 206, 255);
        private static readonly Color32 SiloConcrete = new Color32(186, 182, 174, 255);
        private static readonly Color32 PowerViolet = new Color32(124, 98, 156, 255);
        private static readonly Color32 FlueDark = new Color32(42, 44, 48, 255);

        private static readonly Color32[] CladdingPalette =
        {
            new Color32(176, 182, 188, 255), // 0: Aluzinc silver
            new Color32(96, 106, 116, 255),  // 1: Weathered slate steel
            new Color32(188, 182, 172, 255), // 2: Precast warm concrete
            new Color32(152, 92, 74, 255),   // 3: Industrial red-brown brick
            new Color32(126, 138, 128, 255), // 4: Olive/sage sheet metal
            new Color32(182, 168, 146, 255), // 5: Muted sand cladding
            new Color32(86, 128, 114, 255),  // 6: Vietnamese jade-green corrugated sheet
            new Color32(74, 114, 124, 255),  // 7: Muted teal steel
            new Color32(204, 194, 172, 255), // 8: Warm cream-beige plaster/sheet
            new Color32(174, 118, 88, 255)   // 9: Weathered terracotta ochre
        };

        private static readonly Color32[] ContainerPalette =
        {
            new Color32(62, 122, 168, 255),  // Maersk blue
            new Color32(162, 72, 52, 255),   // Rust corten red
            new Color32(56, 118, 82, 255),   // Evergreen
            new Color32(198, 148, 54, 255),  // Ochre
            new Color32(64, 132, 134, 255),  // Jade teal
            new Color32(188, 96, 62, 255)    // Warm terracotta
        };

        private static readonly Color32[] IndustrialSignPalette =
        {
            new Color32(54, 104, 156, 255),
            new Color32(208, 104, 44, 255),
            new Color32(46, 124, 96, 255),
            new Color32(176, 68, 54, 255),
            new Color32(214, 164, 48, 255),
            new Color32(64, 92, 118, 255)
        };

        private struct CellRng
        {
            private uint _s;

            public CellRng(uint seed)
            {
                _s = seed == 0 ? 1u : seed;
            }

            public float Next()
            {
                _s ^= _s << 13;
                _s ^= _s >> 17;
                _s ^= _s << 5;
                return (_s >> 8) * (1f / 16777216f);
            }

            public int Range(int a, int bExcl) => a + (int)(Next() * (bExcl - a));
        }

        public static void Build(MeshBuilder b, int x, int z, BuildingVisual cell, int quarterTurns, Vector3 cellCenterLocal, bool animatedWind = false)
        {
            b.SetFrame(cellCenterLocal + Vector3.up * BuildingVisual.BaseHeight, quarterTurns);
            if (cell.Type == CellType.PowerPlant && UtilityCatalog.IsNewModel(cell.Model))
            {
                BuildUtilityPlant(b, cell.Model, detailed: true);
                return;
            }
            BuildCompoundBase(b);

            var paletteRng = new CellRng(BuildingMeshFactory.Hash(x, z, (int)cell.Type + 404));
            int shapeLevel = cell.Model == BuildingModel.Default ? cell.Level : 1;
            var shapeRng = new CellRng(BuildingMeshFactory.Hash(x, z, (int)cell.Type * 19 + shapeLevel + 707));
            var detailRng = new CellRng(BuildingMeshFactory.Hash(x, z, 3037));
            float h = Mathf.Max(1.8f, cell.Height);

            if (cell.Type == CellType.PowerPlant)
            {
                if (cell.Model == BuildingModel.GasPlant) BuildGasPlant(b);
                else if (cell.Model == BuildingModel.WindPlant) BuildWindTurbine(b, includeRotor: !animatedWind);
                else BuildPowerPlant(b);
                return;
            }

            switch (cell.Model)
            {
                case BuildingModel.Workshop:
                    BuildWorkshop(b, h, ref paletteRng, ref shapeRng, ref detailRng, BuildingMeshFactory.CatalogVariant(x, z, cell));
                    return;
                case BuildingModel.Warehouse:
                    BuildWarehouse(b, h, ref paletteRng, ref shapeRng, ref detailRng, BuildingMeshFactory.CatalogVariant(x, z, cell));
                    return;
                case BuildingModel.Factory:
                    BuildHeavyFactoryCatalog(b, h, ref paletteRng, ref detailRng, BuildingMeshFactory.CatalogVariant(x, z, cell));
                    return;
            }

        }

        internal static bool TryGetPlumeOffset(BuildingVisual cell, float cellSize, int zonedStyle,
            out Vector3 localOffset, out bool isCoolingSteam, bool secondary = false)
        {
            if (cell.Model == BuildingModel.WindPlant)
            {
                localOffset = default;
                isCoolingSteam = false;
                return false;
            }
            if (cell.Model == BuildingModel.FusionPlant)
            {
                localOffset = FusionVent;
                isCoolingSteam = true;
            }
            else if (cell.Model == BuildingModel.CoalPlant)
            {
                localOffset = CoalStack;
                isCoolingSteam = false;
            }
            else if (cell.Type == CellType.PowerPlant && cell.Model == BuildingModel.GasPlant)
            {
                localOffset = new Vector3(-1.05f, GasStackHeight + 0.04f, -0.95f);
                isCoolingSteam = false;
            }
            else if (cell.Type == CellType.PowerPlant)
            {
                localOffset = cell.Model == BuildingModel.DieselPlant
                    ? DieselStack + Vector3.right * (secondary ? DieselStackSpacing : 0f) : new Vector3(-0.60f, 3.28f, -0.58f);
                isCoolingSteam = cell.Model != BuildingModel.DieselPlant;
            }
            else if (cell.Model == BuildingModel.Incinerator)
            {
                localOffset = new Vector3(1.14f, GarbageCatalog.IncineratorChimneyHeight, -1.12f);
                isCoolingSteam = false;
            }
            else if (cell.Type == CellType.Industrial && cell.Level > 0)
            {
                int lotModel = BuildingStyleCatalog.IndustrialLotModelIndex(cell, cell.Style);
                float h = Mathf.Max(1.8f, cell.Height);
                if (lotModel >= 0)
                {
                    isCoolingSteam = false;
                    localOffset = default;
                    if (!BuildingMeshFactory.TryIndustrialLotPlume(cell, lotModel, cellSize, secondary, out localOffset))
                        return false;
                }
                else if (cell.Model == BuildingModel.Factory)
                {
                    localOffset = new Vector3(-1.18f, 0.04f + h * CatalogStackHeightRatio, -1.38f);
                    isCoolingSteam = false;
                }
                else if (zonedStyle >= 0 &&
                    BuildingStyleMeshes.TryIndustrialPlume(zonedStyle, cell.Height, out localOffset))
                {
                    isCoolingSteam = false;
                }
                else
                {
                    localOffset = default;
                    isCoolingSteam = false;
                    return false;
                }
            }
            else
            {
                localOffset = default;
                isCoolingSteam = false;
                return false;
            }

            return true;
        }

        private static void BuildCompoundBase(MeshBuilder b)
        {
            b.AddBox(new Vector3(0f, 0.02f, 0f), new Vector3(3.70f, 0.04f, 3.70f), PadAsphalt, PadAsphalt);

            // Concrete truck apron at +Z front
            b.AddBox(new Vector3(0f, 0.024f, 1.18f), new Vector3(3.38f, 0.048f, 1.10f), ApronConcrete, ApronConcrete);

            // Yellow hazard apron edge stripes
            b.AddBox(new Vector3(-1.32f, 0.049f, 1.62f), new Vector3(0.45f, 0.008f, 0.06f), SafetyYellow, SafetyYellow);
            b.AddBox(new Vector3(1.32f, 0.049f, 1.62f), new Vector3(0.45f, 0.008f, 0.06f), SafetyYellow, SafetyYellow);

            // Low perimeter steel security fence along back (-Z) and rear side edges (z < 0.6)
            b.AddBox(new Vector3(0f, 0.17f, -1.78f), new Vector3(3.56f, 0.05f, 0.04f), SteelBeam, SteelBeam);
            b.AddBox(new Vector3(-1.78f, 0.17f, -0.60f), new Vector3(0.04f, 0.05f, 2.36f), SteelBeam, SteelBeam);
            b.AddBox(new Vector3(1.78f, 0.17f, -0.60f), new Vector3(0.04f, 0.05f, 2.36f), SteelBeam, SteelBeam);
            for (int i = -2; i <= 2; i++)
                b.AddBox(new Vector3(i * 0.88f, 0.12f, -1.78f), new Vector3(0.05f, 0.18f, 0.05f), SteelBeam, SteelBeam);
            for (int j = 0; j <= 2; j++)
            {
                float fz = -1.78f + j * 1.15f;
                b.AddBox(new Vector3(-1.78f, 0.12f, fz), new Vector3(0.05f, 0.18f, 0.05f), SteelBeam, SteelBeam);
                b.AddBox(new Vector3(1.78f, 0.12f, fz), new Vector3(0.05f, 0.18f, 0.05f), SteelBeam, SteelBeam);
            }
        }

        private static void BuildWorkshop(MeshBuilder b, float h, ref CellRng paletteRng, ref CellRng shapeRng,
            ref CellRng detailRng, int variant)
        {
            const float baseY = 0.04f;
            int[] hallIndices = { 0, 4, 6, 7, 8 };
            Color32 hallWall = CladdingPalette[hallIndices[paletteRng.Range(0, hallIndices.Length)]];
            Color32 officeBrick = CladdingPalette[paletteRng.Next() < 0.55f ? 3 : 9];
            float hallH = h * (variant == 2 ? 0.91f : 0.74f);

            // Fabrication hall on left/rear
            Vector3 hallCenter = new Vector3(-0.42f, baseY + hallH * 0.5f, -0.35f);
            Vector3 hallSize = new Vector3(2.15f, hallH, 2.05f);
            AddSteelHall(b, hallCenter, hallSize, hallWall, RoofDark, 3);
            var roof = new Vector3(hallCenter.x, baseY + hallH, hallCenter.z);
            if (variant == 0)
                b.AddGableRoof(roof, hallSize.x, hallSize.z, h * 0.19f, 0.06f, RoofDark, hallWall);
            else if (variant == 1)
                AddSawtoothSkylights(b, roof, hallSize.x, hallSize.z, h * 0.23f, 2, hallWall);
            else
                b.AddBox(roof + new Vector3(0.24f, h * 0.045f, -0.30f),
                    new Vector3(1.12f, h * 0.09f, 1.18f), SteelBeam, RoofLight, topSurface: BuildingSurface.Roof);
            AddLoadingDockRow(b, hallCenter, hallSize, 2, SafetyOrange);

            // Brick front office annex on right
            float offH = variant == 2 ? h * 0.63f : 1.15f;
            Vector3 offCenter = new Vector3(1.12f, baseY + offH * 0.5f, variant == 2 ? -0.18f : 0.15f);
            Vector3 offSize = new Vector3(1.05f, offH, 1.35f);
            b.AddBox(offCenter, offSize, officeBrick, RoofLight, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            b.AddFacadeRect(offCenter, offSize, 0, -0.38f, 0.38f, baseY + 0.52f, baseY + 0.92f, DarkGlass, BuildingSurface.Glazing);
            b.AddBox(new Vector3(1.12f, baseY + 0.48f, offCenter.z + 0.77f), new Vector3(0.68f, 0.06f, 0.24f), SteelBeam, SteelBeam);

            // Dust collector cyclone + ISO yard container
            AddStorageTank(b, new Vector3(-1.42f, baseY, 1.05f), 0.24f, 1.28f, TankSilver, SafetyOrange);
            if (shapeRng.Next() < 0.7f)
                AddIsoContainer(b, new Vector3(1.12f, baseY + 0.32f, -1.15f), 1.05f, 0, ContainerPalette[paletteRng.Range(0, ContainerPalette.Length)]);

            // Deterministic cell-hash details: signboard, solar panels, AC unit, water tank
            Color32 signColor = IndustrialSignPalette[paletteRng.Range(0, IndustrialSignPalette.Length)];
            BuildingMeshFactory.AddShopSignboard(b, hallCenter, hallSize, 0, -0.68f, 0.68f,
                baseY + hallH - 0.36f, baseY + hallH - 0.14f, signColor, ApronConcrete);
            int roll = detailRng.Range(0, 3);
            if (roll == 0)
            {
                BuildingMeshFactory.AddSolarPanel(b, new Vector3(offCenter.x, baseY + offH, offCenter.z - 0.15f), 0.68f, 0.46f, 0.14f);
                BuildingMeshFactory.AddWallAcUnit(b, offCenter, offSize, 2, 0.10f, baseY + 0.62f, ApronConcrete);
            }
            else if (roll == 1)
            {
                BuildingMeshFactory.AddRooftopWaterTank(b, new Vector3(offCenter.x + 0.18f, baseY + offH, offCenter.z - 0.25f), 0.85f);
                BuildingMeshFactory.AddSolarPanel(b, new Vector3(offCenter.x - 0.20f, baseY + offH, offCenter.z + 0.25f), 0.56f, 0.40f, 0.12f);
            }
            else
            {
                BuildingMeshFactory.AddSlopedAwning(b, new Vector3(offCenter.x, baseY + 0.96f, offCenter.z + offSize.z * 0.5f),
                    0.78f, 0.24f, 0.09f, signColor, SteelBeam);
                BuildingMeshFactory.AddWallAcUnit(b, offCenter, offSize, 2, 0.10f, baseY + 0.62f, ApronConcrete);
            }
        }

        private static void BuildWarehouse(MeshBuilder b, float h, ref CellRng paletteRng, ref CellRng shapeRng,
            ref CellRng detailRng, int variant = -1)
        {
            const float baseY = 0.04f;
            int[] wallIndices = { 0, 1, 2, 5, 6, 7, 8 };
            Color32 wall = CladdingPalette[wallIndices[paletteRng.Range(0, wallIndices.Length)]];
            Color32 accent = IndustrialSignPalette[paletteRng.Range(0, IndustrialSignPalette.Length)];
            float hallH = variant < 0 ? Mathf.Clamp(h * 0.80f, 1.75f, 2.65f) :
                h * (variant == 0 ? 0.82f : 0.72f);

            Vector3 hallCenter = new Vector3(0f, baseY + hallH * 0.5f, -0.45f);
            Vector3 hallSize = new Vector3(3.16f, hallH, 2.02f);
            AddSteelHall(b, hallCenter, hallSize, wall, RoofLight, 4);

            // Horizontal accent fascia stripe & clerestory glazing
            b.AddFacadeRect(hallCenter, hallSize, 0, -1.52f, 1.52f, baseY + hallH - 0.34f, baseY + hallH - 0.16f, accent);
            b.AddFacadeRect(hallCenter, hallSize, 2, -0.94f, 0.94f, baseY + hallH - 0.44f, baseY + hallH - 0.18f, DarkGlass, BuildingSurface.Glazing);
            b.AddFacadeRect(hallCenter, hallSize, 3, -0.94f, 0.94f, baseY + hallH - 0.44f, baseY + hallH - 0.18f, DarkGlass, BuildingSurface.Glazing);

            // 3-bay loading dock on +Z
            AddLoadingDockRow(b, hallCenter, hallSize, 3, accent);

            // 2 rooftop HVAC chillers or roof form
            var roof = new Vector3(0f, baseY + hallH, hallCenter.z);
            if (variant == 1)
                AddBarrelRoof(b, roof, hallSize.x, hallSize.z, h * 0.25f, wall);
            else if (variant == 2)
                AddSawtoothSkylights(b, roof, hallSize.x - 0.12f, hallSize.z - 0.10f, h * 0.24f, 3, wall);
            else
            {
                AddRooftopHvac(b, new Vector3(-0.78f, baseY + hallH, -0.50f), 1.0f);
                AddRooftopHvac(b, new Vector3(0.74f, baseY + hallH, -0.35f), 0.9f);
            }

            // Stacked ISO containers on front-left apron
            int c1 = paletteRng.Range(0, ContainerPalette.Length);
            int c2 = (c1 + 1) % ContainerPalette.Length;
            AddIsoContainer(b, new Vector3(-1.12f, baseY + 0.30f, 1.18f), 1.10f, 1, ContainerPalette[c1]);
            if (shapeRng.Next() < 0.65f)
                AddIsoContainer(b, new Vector3(-1.12f, baseY + 0.90f, 1.18f), 1.06f, 1, ContainerPalette[c2]);

            // Logistics signboard, rooftop solar array, and AC unit
            BuildingMeshFactory.AddShopSignboard(b, hallCenter, hallSize, 0, -0.78f, 0.78f,
                baseY + hallH - 0.56f, baseY + hallH - 0.36f, accent, ApronConcrete);
            int roll = detailRng.Range(0, 3);
            if (variant != 1 && variant != 2)
            {
                BuildingMeshFactory.AddSolarPanel(b, new Vector3(-0.78f, baseY + hallH, 0.15f), 0.78f, 0.46f, 0.14f);
                BuildingMeshFactory.AddSolarPanel(b, new Vector3(0.74f, baseY + hallH, 0.15f), 0.78f, 0.46f, 0.14f);
            }
            if (roll == 0)
                BuildingMeshFactory.AddWallAcUnit(b, hallCenter, hallSize, 2, 0.22f, baseY + 0.85f, ApronConcrete);
            else if (roll == 1)
                BuildingMeshFactory.AddFlowerBox(b, new Vector3(1.18f, baseY + 0.10f, 1.48f), 0.56f,
                    BuildingMeshFactory.PickFlowerColor(paletteRng.Range(0, 16)));
            else if (variant != 1 && variant != 2)
                BuildingMeshFactory.AddRooftopWaterTank(b, new Vector3(0.05f, baseY + hallH, -0.60f), 0.90f);
        }

        private static void BuildHeavyFactoryCatalog(MeshBuilder b, float h, ref CellRng paletteRng,
            ref CellRng detailRng, int variant)
        {
            const float baseY = 0.04f;
            int[] wallIndices = { 1, 2, 3, 4, 6, 7, 9 };
            Color32 wall = CladdingPalette[wallIndices[paletteRng.Range(0, wallIndices.Length)]];
            float hallH = h * (variant == 2 ? 0.76f : 0.62f);

            // High-bay main manufacturing hall shifted slightly right
            Vector3 hallCenter = new Vector3(0.32f, baseY + hallH * 0.5f, -0.32f);
            Vector3 hallSize = new Vector3(2.15f, hallH, 2.20f);
            AddSteelHall(b, hallCenter, hallSize, wall, RoofDark, 3);
            var roof = new Vector3(hallCenter.x, baseY + hallH, hallCenter.z);
            switch (variant)
            {
                case 1:
                    b.AddGableRoof(roof, hallSize.x, hallSize.z, h * 0.28f, 0.06f, RoofDark, wall);
                    AddStorageTank(b, new Vector3(-1.16f, baseY, 0.36f), 0.49f, h * 0.70f, TankSilver, LogisticsBlue);
                    break;
                case 2:
                    b.AddBox(roof + new Vector3(0, h * 0.105f, -0.20f), new Vector3(1.48f, h * 0.21f, 1.48f),
                        SteelBeam, RoofLight, topSurface: BuildingSurface.Roof);
                    b.AddBox(new Vector3(-1.10f, baseY + h * 0.24f, 0.38f), new Vector3(0.85f, h * 0.48f, 1.28f),
                        wall, RoofDark, wallSurface: BuildingSurface.Masonry);
                    break;
                default:
                    AddSawtoothSkylights(b, roof, 2.10f, 2.10f, h * 0.15f, 3, wall);
                    AddStorageTank(b, new Vector3(-1.22f, baseY, -0.25f), 0.36f, 2.15f, TankSilver, LogisticsBlue);
                    AddStorageTank(b, new Vector3(-1.22f, baseY, 0.62f), 0.36f, 1.95f, TankSilver, LogisticsBlue);
                    break;
            }
            AddLoadingDockRow(b, hallCenter, hallSize, 2, OxideRed);
            AddPipeRack(b, new Vector3(-1.22f, baseY, 0.15f), new Vector3(-0.65f, baseY, 0.15f), 1.65f, TankSilver, SteelBeam);
            AddTaperedStack(b, new Vector3(-1.18f, baseY, -1.38f), 0.24f, 0.14f,
                h * CatalogStackHeightRatio, SiloConcrete, OxideRed);

            Color32 signColor = IndustrialSignPalette[paletteRng.Range(0, IndustrialSignPalette.Length)];
            BuildingMeshFactory.AddShopSignboard(b, hallCenter, hallSize, 0, -0.68f, 0.68f,
                baseY + hallH - 0.38f, baseY + hallH - 0.16f, signColor, ApronConcrete);
            BuildingMeshFactory.AddWallAcUnit(b, hallCenter, hallSize, 2, 0.20f, baseY + 0.90f, ApronConcrete);
            if (detailRng.Next() < 0.7f)
                BuildingMeshFactory.AddSolarPanel(b, new Vector3(0.32f, baseY + hallH + (variant == 2 ? h * 0.21f : 0f),
                    variant == 1 ? 0.30f : -0.20f), 0.78f, 0.46f, 0.14f, pitchedMount: variant == 1);
        }

        private const float GasStackHeight = 3.6f;

        // Combined-cycle gas plant: long turbine hall, two slim exhaust stacks, gas tanks and a switchyard.
        internal static readonly Vector3 WindHub = new Vector3(0f, 3.55f, 0.45f);
        private static readonly Color32 WindSteel = new Color32(214, 222, 220, 255);
        private static readonly Color32 WindTrim = new Color32(117, 140, 142, 255);

        internal static void BuildWindTurbine(MeshBuilder b, bool includeRotor)
        {
            b.AddCylinder(new Vector3(0f, 0.04f, 0f), 0.61f, 0.52f, 0.20f, 12, ApronConcrete, true, RoofLight);
            b.AddCylinder(new Vector3(0f, 0.24f, 0f), 0.235f, 0.105f, 3.30f, 12, WindSteel, true, WindSteel);
            b.AddBox(new Vector3(0f, 0.34f, 0.23f), new Vector3(0.15f, 0.22f, 0.04f), WindTrim, WindTrim);
            b.AddBox(new Vector3(0f, WindHub.y, -0.05f), new Vector3(0.39f, 0.30f, 0.76f), WindSteel, WindTrim);
            if (includeRotor) BuildWindRotor(b, WindHub);
        }

        internal static void BuildWindRotor(MeshBuilder b, Vector3 hub)
        {
            b.AddBox(hub, new Vector3(0.23f, 0.23f, 0.24f), WindSteel, WindSteel);
            for (int blade = 0; blade < 3; blade++)
            {
                float angle = (0.16f + blade * 2f / 3f) * Mathf.PI;
                Vector3 radial = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0f);
                Vector3 side = new Vector3(radial.y, -radial.x, 0f);
                Vector3 root = hub + radial * 0.10f;
                Vector3 shoulder = hub + radial * 0.48f;
                Vector3 leading = shoulder + side * 0.11f + Vector3.forward * 0.055f;
                Vector3 trailing = shoulder - side * 0.15f;
                Vector3 tip = hub + radial * 1.43f + Vector3.forward * 0.08f - side * 0.08f;
                b.AddTriangle(root, leading, trailing, Vector3.forward, WindSteel);
                b.AddTriangle(root, trailing, leading, Vector3.back, WindTrim);
                b.AddTriangle(leading, tip, trailing, Vector3.forward, WindSteel);
                b.AddTriangle(leading, trailing, tip, Vector3.back, WindSteel);
            }
        }

        internal static void BuildUtilityPlant(MeshBuilder b, BuildingModel model, bool detailed)
        {
            var concrete = new Color32(178, 183, 176, 255);
            var roof = new Color32(77, 88, 94, 255);
            var metal = new Color32(131, 143, 148, 255);
            var amber = new Color32(210, 153, 57, 255);
            b.AddBox(new Vector3(0f, 0.045f, 0f), new Vector3(3.62f, 0.09f, 3.62f), PadAsphalt, PadAsphalt);
            if (model == BuildingModel.DieselPlant)
            {
                var hall = new Vector3(-0.43f, 0.75f, -0.15f);
                AddSteelHall(b, hall, new Vector3(2.14f, 1.32f, 1.86f), metal, roof, detailed ? 4 : 2);
                for (int i = 0; i < 2; i++)
                {
                    var stack = DieselStack + Vector3.right * (i * DieselStackSpacing);
                    b.AddCylinder(new Vector3(stack.x, 0.12f, stack.z), 0.125f, 0.10f, stack.y - 0.12f, 10, roof, true, FlueDark);
                    b.AddCylinder(new Vector3(stack.x, stack.y - 0.13f, stack.z), 0.115f, 0.115f, 0.08f, 10, TankSilver, false, roof);
                }
                b.AddBox(new Vector3(1.13f, 0.15f, -0.45f), new Vector3(1.30f, 0.15f, 0.99f), concrete, concrete);
                b.AddWheelCylinder(new Vector3(1.13f, 0.52f, -0.45f), 0.30f, 1.02f, 14, TankSilver, RoofLight);
                b.AddBox(new Vector3(0.62f, 0.47f, 0.47f), new Vector3(0.82f, 0.10f, 0.12f), amber, amber);
                b.AddBox(new Vector3(-0.51f, 0.06f, 1.28f), new Vector3(1.28f, 0.04f, 0.70f), ApronConcrete, ApronConcrete);
                if (detailed)
                    for (int i = 0; i < 4; i++)
                        b.AddBox(new Vector3(0.13f, 0.84f + i * 0.12f, 0.69f), new Vector3(0.90f, 0.042f, 0.02f), roof, roof);
            }
            else if (model == BuildingModel.CoalPlant)
            {
                var masonry = new Color32(141, 109, 92, 255);
                AddSteelHall(b, new Vector3(0.40f, 1.17f, -0.42f), new Vector3(2.32f, 2.16f, 2.26f), masonry, roof, detailed ? 5 : 2);
                b.AddBox(new Vector3(0.58f, 2.36f, -0.70f), new Vector3(1.30f, 0.27f, 0.88f), metal, roof);
                b.AddCylinder(new Vector3(CoalStack.x, 0.07f, CoalStack.z), 0.24f, 0.15f,
                    CoalStack.y - 0.07f, 14, masonry, true, FlueDark);
                b.AddBox(new Vector3(0.68f, 0.12f, 1.20f), new Vector3(1.62f, 0.16f, 0.85f), BasaltPlinth, BasaltPlinth);
                for (int pile = 0; pile < 3; pile++)
                    b.AddCylinder(new Vector3(0.19f + pile * 0.48f, 0.18f, 1.21f), 0.35f, 0.065f,
                        0.23f + (pile % 2) * 0.10f, 7, FlueDark, true, SteelBeam);
                b.AddBox(new Vector3(-0.47f, 0.90f, 0.22f), new Vector3(0.35f, 0.24f, 1.98f), SteelBeam, RoofLight);
                b.AddBox(new Vector3(-0.47f, 0.46f, 1.13f), new Vector3(0.08f, 0.92f, 0.08f), SteelBeam, SteelBeam);
                b.AddCylinder(new Vector3(-1.17f, 3.50f, -1.20f), 0.172f, 0.17f, 0.27f, 10, concrete, false, roof);
                b.AddBox(new Vector3(-1.10f, 0.25f, 0.75f), new Vector3(0.86f, 0.42f, 1.32f), roof, roof);
                b.AddGableRoof(new Vector3(-1.10f, 0.46f, 0.75f), 0.86f, 1.32f, 0.43f, 0.07f, roof, roof);
                if (detailed)
                    for (int i = 0; i < 5; i++)
                        b.AddBox(new Vector3(-0.64f + i * 0.43f, 1.46f, 0.91f), new Vector3(0.25f, 0.48f, 0.04f), roof, roof);
            }
            else
            {
                var cyan = new Color32(61, 148, 159, 255);
                b.AddBox(new Vector3(-0.38f, 0.62f, 0.13f), new Vector3(2.37f, 1.17f, 2.53f), concrete, roof);
                b.AddBox(new Vector3(0.45f, 0.52f, 0.07f), new Vector3(1.53f, 0.20f, 0.32f), metal, TankSilver);
                b.AddCylinder(new Vector3(FusionVent.x, 0.08f, FusionVent.z), 0.47f, 0.35f, 0.66f, 14, metal, false, roof);
                b.AddCylinder(new Vector3(FusionVent.x, 0.74f, FusionVent.z), 0.35f, 0.43f, FusionVent.y - 0.74f, 14, concrete, true, DarkGlass);
                b.AddCylinder(new Vector3(FusionVent.x, 1.10f, FusionVent.z), 0.43f, 0.44f, 0.08f, 14, cyan, false, roof);
                b.AddBox(new Vector3(0.99f, 0.41f, 1.06f), new Vector3(0.83f, 0.64f, 0.87f), metal, roof);
                b.AddCylinder(new Vector3(0f, 1.39f, -0.17f), 0.91f, 0.91f, 0.79f, 18, concrete, false, roof);
                b.AddCylinder(new Vector3(0f, 2.18f, -0.17f), 0.91f, 0.65f, 0.48f, 18, metal, false, roof);
                b.AddCylinder(new Vector3(0f, 2.66f, -0.17f), 0.65f, 0.16f, 0.32f, 18, metal, true, roof);
                b.AddCylinder(new Vector3(0f, 2.00f, -0.17f), 0.94f, 0.94f, 0.12f, 18, cyan, false, cyan);
                if (detailed)
                    for (int i = -1; i <= 1; i++)
                        b.AddBox(new Vector3(i * 0.72f, 0.82f, 1.33f), new Vector3(0.55f, 0.32f, 0.025f), cyan, cyan);
            }
        }

        private static void BuildGasPlant(MeshBuilder b)
        {
            const float baseY = 0.04f;
            Vector3 hallCenter = new Vector3(0.20f, baseY + 0.80f, 0.30f);
            Vector3 hallSize = new Vector3(2.30f, 1.60f, 1.50f);
            AddSteelHall(b, hallCenter, hallSize, CladdingPalette[1], PowerViolet, 4);
            b.AddFacadeRect(hallCenter, hallSize, 0, -1.00f, 1.00f, baseY + 1.05f, baseY + 1.40f, DarkGlass, BuildingSurface.Glazing);
            AddLoadingDockRow(b, hallCenter, hallSize, 1, PowerViolet);

            // Heat-recovery boilers feeding two slim stacks at the back-left.
            for (int i = 0; i < 2; i++)
            {
                float x = -1.05f + i * 0.55f;
                b.AddBox(new Vector3(x, baseY + 0.70f, -0.95f), new Vector3(0.42f, 1.40f, 0.62f), SiloConcrete, SteelBeam);
                b.AddCylinder(new Vector3(x, baseY + 1.40f, -0.95f), 0.15f, 0.13f, GasStackHeight - 1.40f, 10,
                    SiloConcrete, true, FlueDark);
                b.AddCylinder(new Vector3(x, baseY + GasStackHeight - 0.25f, -0.95f), 0.16f, 0.16f, 0.12f, 10,
                    PowerViolet, false, default);
            }

            // Gas tanks and switchyard on the right.
            b.AddCylinder(new Vector3(1.05f, baseY, -0.90f), 0.38f, 0.38f, 0.70f, 14, TankSilver, true, TankSilver);
            b.AddCylinder(new Vector3(1.05f, baseY, -0.10f), 0.30f, 0.30f, 0.55f, 14, TankSilver, true, TankSilver);
            b.AddBox(new Vector3(0.35f, baseY + 0.28f, -1.15f), new Vector3(0.36f, 0.56f, 0.40f), SteelBeam, TankSilver);
            b.AddBox(new Vector3(0.10f, baseY + 0.62f, -1.40f), new Vector3(0.06f, 1.24f, 0.06f), SteelBeam, SteelBeam);
            b.AddBox(new Vector3(0.60f, baseY + 0.62f, -1.40f), new Vector3(0.06f, 1.24f, 0.06f), SteelBeam, SteelBeam);
            b.AddBox(new Vector3(0.35f, baseY + 1.22f, -1.40f), new Vector3(0.56f, 0.05f, 0.05f), SteelBeam, SteelBeam);
        }

        private static void BuildPowerPlant(MeshBuilder b)
        {
            const float baseY = 0.04f;
            Vector3 towerPos = new Vector3(-0.60f, baseY, -0.58f);

            // Dark water cooling basin + 8 open air-intake colonnade pillars
            b.AddCylinder(towerPos, 1.24f, 1.22f, 0.14f, 16, BasaltPlinth, true, new Color32(42, 66, 78, 255));
            for (int i = 0; i < 8; i++)
            {
                float a = i * (Mathf.PI * 2f / 8f);
                float px = towerPos.x + Mathf.Cos(a) * 1.10f;
                float pz = towerPos.z + Mathf.Sin(a) * 1.10f;
                b.AddBox(new Vector3(px, baseY + 0.28f, pz), new Vector3(0.11f, 0.34f, 0.11f), SiloConcrete, SiloConcrete);
            }

            // 16-segment hyperbolic cooling tower shell (3 smooth rings + stiffening top ring)
            b.AddCylinder(new Vector3(towerPos.x, baseY + 0.42f, towerPos.z), 1.18f, 0.86f, 1.12f, 16, SiloConcrete, false, default);
            b.AddCylinder(new Vector3(towerPos.x, baseY + 1.54f, towerPos.z), 0.86f, 0.82f, 0.86f, 16, SiloConcrete, false, default);
            b.AddCylinder(new Vector3(towerPos.x, baseY + 2.40f, towerPos.z), 0.82f, 0.92f, 0.80f, 16, SiloConcrete, false, default);
            b.AddCylinder(new Vector3(towerPos.x, baseY + 3.20f, towerPos.z), 0.96f, 0.96f, 0.08f, 16, ApronConcrete, true, FlueDark);

            // Turbine & boiler hall at front-right with muted violet-slate roof trim for PowerPlant readability
            Vector3 hallCenter = new Vector3(0.76f, baseY + 0.72f, 0.42f);
            Vector3 hallSize = new Vector3(1.68f, 1.44f, 1.85f);
            AddSteelHall(b, hallCenter, hallSize, CladdingPalette[2], PowerViolet, 3);
            b.AddFacadeRect(hallCenter, hallSize, 0, -0.68f, 0.68f, baseY + 0.96f, baseY + 1.28f, DarkGlass, BuildingSurface.Glazing);
            b.AddFacadeRect(hallCenter, hallSize, 2, -0.74f, 0.74f, baseY + 0.96f, baseY + 1.28f, DarkGlass, BuildingSurface.Glazing);
            AddLoadingDockRow(b, hallCenter, hallSize, 1, PowerViolet);

            // Outdoor high-voltage transformer bay at back-right + steel busbar portal
            b.AddBox(new Vector3(0.68f, baseY + 0.28f, -0.92f), new Vector3(0.40f, 0.56f, 0.44f), SteelBeam, TankSilver);
            b.AddBox(new Vector3(1.18f, baseY + 0.28f, -0.92f), new Vector3(0.40f, 0.56f, 0.44f), SteelBeam, TankSilver);
            b.AddBox(new Vector3(0.45f, baseY + 0.58f, -1.25f), new Vector3(0.06f, 1.16f, 0.06f), SteelBeam, SteelBeam);
            b.AddBox(new Vector3(1.38f, baseY + 0.58f, -1.25f), new Vector3(0.06f, 1.16f, 0.06f), SteelBeam, SteelBeam);
            b.AddBox(new Vector3(0.92f, baseY + 1.10f, -1.25f), new Vector3(0.98f, 0.06f, 0.06f), SteelBeam, SteelBeam);

            // Overhead steam pipe bridge from turbine hall to cooling tower
            AddPipeRack(b, new Vector3(-0.08f, baseY, 0.15f), new Vector3(0.32f, baseY, 0.15f), 1.38f, TankSilver, SteelBeam);

            // Tapered flue stack
            AddTaperedStack(b, new Vector3(1.32f, baseY, -1.38f), 0.22f, 0.13f, 4.15f, SiloConcrete, OxideRed);
        }

        private static void AddSteelHall(MeshBuilder b, Vector3 center, Vector3 size, Color32 wallColor, Color32 roofColor, int pilasterCount)
        {
            b.AddBox(center, size, wallColor, roofColor, wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);

            // Dark concrete base plinth
            float baseY = center.y - size.y * 0.5f;
            b.AddBox(new Vector3(center.x, baseY + 0.13f, center.z),
                new Vector3(size.x + 0.04f, 0.26f, size.z + 0.04f), BasaltPlinth, BasaltPlinth);

            // Parapet coping overhang
            b.AddBox(new Vector3(center.x, baseY + size.y - 0.02f, center.z),
                new Vector3(size.x + 0.07f, 0.06f, size.z + 0.07f), SteelBeam, roofColor, topSurface: BuildingSurface.Roof);

            // Exterior vertical steel I-beam pilasters on front & back walls
            for (int i = 0; i < pilasterCount; i++)
            {
                float t = pilasterCount == 1 ? 0.5f : (float)i / (pilasterCount - 1);
                float px = center.x - size.x * 0.44f + t * size.x * 0.88f;
                b.AddBox(new Vector3(px, center.y, center.z + size.z * 0.5f + 0.02f),
                    new Vector3(0.08f, size.y - 0.04f, 0.07f), SteelBeam, SteelBeam);
                b.AddBox(new Vector3(px, center.y, center.z - size.z * 0.5f - 0.02f),
                    new Vector3(0.08f, size.y - 0.04f, 0.07f), SteelBeam, SteelBeam);
            }

            if (pilasterCount <= 2) return;
            // Folded steel joints read as narrow shadow lines at street level.
            int seams = Mathf.Clamp(Mathf.CeilToInt(size.z / 0.21f), 3, 12);
            float seamHeight = Mathf.Max(0.1f, size.y - 0.31f);
            for (int i = 1; i < seams; i++)
            {
                float z = center.z + size.z * (i / (float)seams - 0.5f);
                for (int side = -1; side <= 1; side += 2)
                    b.AddBox(new Vector3(center.x + side * (size.x * 0.5f + 0.008f),
                            baseY + 0.25f + seamHeight * 0.5f, z),
                        new Vector3(0.022f, seamHeight, 0.015f), SteelBeam, wallColor);
            }
        }

        private static void AddLoadingDockRow(MeshBuilder b, Vector3 hallCenter, Vector3 hallSize, int bays, Color32 accentColor)
        {
            float baseY = hallCenter.y - hallSize.y * 0.5f;
            float frontZ = hallCenter.z + hallSize.z * 0.5f;
            float baySpan = Mathf.Min(0.84f, (hallSize.x - 0.30f) / Mathf.Max(1, bays));
            float startX = hallCenter.x - (bays - 1) * baySpan * 0.5f;

            // Projecting steel rain canopy over dock row
            float canopyW = bays * baySpan + 0.28f;
            b.AddBox(new Vector3(hallCenter.x, baseY + 0.92f, frontZ + 0.18f),
                new Vector3(canopyW, 0.06f, 0.36f), SteelBeam, accentColor);

            for (int i = 0; i < bays; i++)
            {
                float bx = startX + i * baySpan;
                float opening = Mathf.Clamp(baySpan - 0.08f, 0.18f, 0.56f);
                float halfOpening = opening * 0.5f;
                // Set the shutter behind a projecting dock seal, then cap the raised sill.
                b.AddBox(new Vector3(bx, baseY + 0.41f, frontZ + 0.01f),
                    new Vector3(opening, 0.73f, 0.026f), DarkShutter, DarkShutter);
                b.AddBox(new Vector3(bx, baseY + 0.40f, frontZ + 0.028f),
                    new Vector3(opening - 0.10f, 0.55f, 0.014f), ShutterMetal, ShutterMetal);
                for (int side = -1; side <= 1; side += 2)
                    b.AddBox(new Vector3(bx + side * (halfOpening - 0.025f), baseY + 0.41f, frontZ + 0.07f),
                        new Vector3(0.05f, 0.73f, 0.10f), SteelBeam, SteelBeam);
                b.AddBox(new Vector3(bx, baseY + 0.77f, frontZ + 0.07f),
                    new Vector3(opening, 0.05f, 0.10f), SteelBeam, accentColor);
                b.AddBox(new Vector3(bx, baseY + 0.06f, frontZ + 0.065f),
                    new Vector3(opening, 0.12f, 0.13f), BasaltPlinth, ApronConcrete);

                // Black rubber dock bumpers & yellow truck bay guides
                b.AddBox(new Vector3(bx - 0.28f, baseY + 0.12f, frontZ + 0.04f), new Vector3(0.06f, 0.22f, 0.07f), DarkShutter, DarkShutter);
                b.AddBox(new Vector3(bx + 0.28f, baseY + 0.12f, frontZ + 0.04f), new Vector3(0.06f, 0.22f, 0.07f), DarkShutter, DarkShutter);
                b.AddBox(new Vector3(bx - 0.34f, baseY + 0.006f, frontZ + 0.38f), new Vector3(0.04f, 0.01f, 0.62f), SafetyYellow, SafetyYellow);
                b.AddBox(new Vector3(bx + 0.34f, baseY + 0.006f, frontZ + 0.38f), new Vector3(0.04f, 0.01f, 0.62f), SafetyYellow, SafetyYellow);
            }
        }

        internal static void AddBarrelRoof(MeshBuilder b, Vector3 center, float width, float depth, float rise, Color32 endWall,
            Color32? roof = null, BuildingSurface roofSurface = BuildingSurface.Roof)
        {
            const int segments = 6;
            float halfWidth = width * 0.5f;
            Vector3 front = center + new Vector3(0, 0, depth * 0.5f);
            Vector3 back = center - new Vector3(0, 0, depth * 0.5f);
            Vector3 edge = new Vector3(-halfWidth, 0, 0);
            for (int i = 1; i <= segments; i++)
            {
                float angle = Mathf.PI * i / segments;
                Vector3 next = i == segments ? new Vector3(halfWidth, 0, 0) :
                    new Vector3(-Mathf.Cos(angle) * halfWidth, Mathf.Sin(angle) * rise, 0);
                b.AddQuad(front + edge, front + next, back + next, back + edge, Vector3.up, roof ?? RoofLight, roofSurface);
                b.AddTriangle(front, front + edge, front + next, Vector3.forward, endWall, BuildingSurface.Masonry);
                b.AddTriangle(back, back + next, back + edge, Vector3.back, endWall, BuildingSurface.Masonry);
                edge = next;
            }
        }

        internal static void AddSawtoothSkylights(MeshBuilder b, Vector3 roofCenter, float width, float depth, float height, int teeth, Color32 endWall,
            Color32? roof = null, BuildingSurface roofSurface = BuildingSurface.Roof)
        {
            float toothW = width / teeth;
            float z0 = roofCenter.z - depth * 0.5f;
            float z1 = roofCenter.z + depth * 0.5f;

            for (int i = 0; i < teeth; i++)
            {
                float x0 = roofCenter.x - width * 0.5f + i * toothW;
                float x1 = x0 + toothW;

                b.AddQuad(
                    new Vector3(x1, roofCenter.y, z1),
                    new Vector3(x1, roofCenter.y, z0),
                    new Vector3(x1, roofCenter.y + height, z0),
                    new Vector3(x1, roofCenter.y + height, z1),
                    Vector3.right, DarkGlass, BuildingSurface.Glazing);

                b.AddQuad(
                    new Vector3(x0, roofCenter.y, z1),
                    new Vector3(x1, roofCenter.y + height, z1),
                    new Vector3(x1, roofCenter.y + height, z0),
                    new Vector3(x0, roofCenter.y, z0),
                    new Vector3(-height, toothW, 0f), roof ?? RoofDark, roofSurface);

                b.AddTriangle(new Vector3(x0, roofCenter.y, z1), new Vector3(x1, roofCenter.y, z1),
                    new Vector3(x1, roofCenter.y + height, z1), Vector3.forward, endWall, BuildingSurface.Masonry);
                b.AddTriangle(new Vector3(x1, roofCenter.y, z0), new Vector3(x0, roofCenter.y, z0),
                    new Vector3(x1, roofCenter.y + height, z0), Vector3.back, endWall, BuildingSurface.Masonry);
            }
        }

        internal static void AddIsoContainer(MeshBuilder b, Vector3 center, float length, int quarterTurn, Color32 color)
        {
            float w = quarterTurn == 0 ? length : 0.58f;
            float d = quarterTurn == 0 ? 0.58f : length;
            var size = new Vector3(w, 0.56f, d);
            b.AddBox(center, size, color, color);
            b.AddBox(center + Vector3.up * 0.285f, new Vector3(w * 0.94f, 0.015f, d * 0.94f), Darken(color, 0.85f), Darken(color, 0.85f));
        }

        private static void AddRooftopHvac(MeshBuilder b, Vector3 roofPos, float scale)
        {
            b.AddBox(roofPos + new Vector3(0f, 0.14f * scale, 0f),
                new Vector3(0.62f * scale, 0.28f * scale, 0.48f * scale), RoofLight, RoofLight);
            b.AddCylinder(roofPos + new Vector3(-0.14f * scale, 0.28f * scale, 0f),
                0.13f * scale, 0.13f * scale, 0.04f * scale, 8, SteelBeam, true, DarkShutter);
            b.AddCylinder(roofPos + new Vector3(0.14f * scale, 0.28f * scale, 0f),
                0.13f * scale, 0.13f * scale, 0.04f * scale, 8, SteelBeam, true, DarkShutter);
            b.AddBox(roofPos + new Vector3(0f, 0.10f * scale, 0.34f * scale),
                new Vector3(0.16f * scale, 0.14f * scale, 0.26f * scale), TankSilver, TankSilver);
        }

        private static void AddStorageTank(MeshBuilder b, Vector3 basePos, float radius, float height, Color32 tankColor, Color32 bandColor)
        {
            b.AddCylinder(basePos, radius * 1.06f, radius * 1.06f, 0.12f, 12, BasaltPlinth, false, default);
            b.AddCylinder(new Vector3(basePos.x, basePos.y + 0.12f, basePos.z), radius, radius, height - 0.12f, 12, tankColor, true, RoofLight);
            b.AddCylinder(new Vector3(basePos.x, basePos.y + height - 0.22f, basePos.z),
                radius + 0.012f, radius + 0.012f, 0.10f, 12, bandColor, false, default);
        }

        private static void AddPipeRack(MeshBuilder b, Vector3 p0, Vector3 p1, float height, Color32 pipeColor, Color32 steelColor)
        {
            b.AddBox(new Vector3(p0.x, p0.y + height * 0.5f, p0.z), new Vector3(0.08f, height, 0.08f), steelColor, steelColor);
            b.AddBox(new Vector3(p1.x, p1.y + height * 0.5f, p1.z), new Vector3(0.08f, height, 0.08f), steelColor, steelColor);

            Vector3 mid = (p0 + p1) * 0.5f + Vector3.up * height;
            float dx = Mathf.Abs(p1.x - p0.x);
            float dz = Mathf.Abs(p1.z - p0.z);
            if (dx >= dz)
            {
                float span = Mathf.Max(0.2f, dx + 0.12f);
                b.AddBox(mid + new Vector3(0f, 0f, -0.09f), new Vector3(span, 0.09f, 0.09f), pipeColor, pipeColor);
                b.AddBox(mid + new Vector3(0f, 0f, 0.09f), new Vector3(span, 0.09f, 0.09f), pipeColor, pipeColor);
            }
            else
            {
                float span = Mathf.Max(0.2f, dz + 0.12f);
                b.AddBox(mid + new Vector3(-0.09f, 0f, 0f), new Vector3(0.09f, 0.09f, span), pipeColor, pipeColor);
                b.AddBox(mid + new Vector3(0.09f, 0f, 0f), new Vector3(0.09f, 0.09f, span), pipeColor, pipeColor);
            }
        }

        private static void AddTaperedStack(MeshBuilder b, Vector3 basePos, float rBottom, float rTop, float height, Color32 baseColor, Color32 stripeColor)
        {
            float pedH = 0.34f;
            float shaftH = Mathf.Max(0.8f, height - pedH);
            b.AddCylinder(basePos, rBottom * 1.32f, rBottom * 1.15f, pedH, 10, BasaltPlinth, false, default);
            b.AddCylinder(new Vector3(basePos.x, basePos.y + pedH, basePos.z),
                rBottom, rTop, shaftH, 10, baseColor, true, FlueDark);

            // Two subtle warning stripes near top
            float bandY1 = basePos.y + height - 0.50f;
            float bandY2 = basePos.y + height - 0.24f;
            float r1 = Mathf.Lerp(rBottom, rTop, (bandY1 - basePos.y - pedH) / shaftH) + 0.01f;
            float r2 = Mathf.Lerp(rBottom, rTop, (bandY2 - basePos.y - pedH) / shaftH) + 0.01f;
            b.AddCylinder(new Vector3(basePos.x, bandY1, basePos.z), r1, r1, 0.12f, 10, stripeColor, false, default);
            b.AddCylinder(new Vector3(basePos.x, bandY2, basePos.z), r2, r2, 0.12f, 10, stripeColor, false, default);
        }

        private static Color32 Darken(Color32 c, float factor) =>
            new Color32((byte)(c.r * factor), (byte)(c.g * factor), (byte)(c.b * factor), c.a);
    }
}
