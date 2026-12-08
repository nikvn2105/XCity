using UnityEngine;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 LotGrass = new Color32(105, 137, 92, 255);
        private static readonly Color32 LotPaving = new Color32(185, 185, 180, 255);
        private static readonly Color32 LotAsphalt = new Color32(120, 120, 118, 255);

        private static readonly Color32[] WallPalette =
        {
            new Color32(226, 214, 184, 255), // warm Hanoi cream (vang kem)
            new Color32(218, 195, 148, 255), // heritage ochre (vang nghe diu)
            new Color32(218, 186, 178, 255), // pastel pink (hong nhat)
            new Color32(198, 160, 146, 255), // warm blush terracotta
            new Color32(164, 196, 186, 255), // celadon jade (xanh ngoc nhat)
            new Color32(138, 180, 176, 255), // muted jade turquoise (xanh ngoc)
            new Color32(224, 220, 210, 255), // warm limewash white
            new Color32(205, 195, 176, 255), // limestone cream
            new Color32(174, 186, 162, 255), // young-rice sage
            new Color32(168, 182, 194, 255), // soft powder blue
            new Color32(188, 144, 118, 255), // warm sun-baked peach
            new Color32(196, 190, 182, 255)  // warm greige
        };

        private static readonly Color32[] RoofPalette =
        {
            new Color32(172, 76, 56, 255),   // Vietnamese red clay tile (ngoi do)
            new Color32(146, 74, 58, 255),   // weathered terracotta tile
            new Color32(122, 82, 62, 255),   // aged clay brown
            new Color32(58, 108, 118, 255),  // jade-teal corrugated roof
            new Color32(66, 112, 90, 255),   // moss-jade metal roof
            new Color32(80, 86, 96, 255),    // slate
            new Color32(112, 108, 100, 255), // warm terrace concrete
            new Color32(136, 64, 54, 255)    // deep oxide red
        };

        private static readonly Color32[] AwningPalette =
        {
            new Color32(194, 62, 52, 255),   // red
            new Color32(224, 152, 48, 255),  // saffron orange
            new Color32(56, 138, 86, 255),   // emerald green
            new Color32(54, 108, 176, 255),  // cobalt blue
            new Color32(52, 136, 134, 255),  // jade teal
            new Color32(202, 96, 56, 255),   // coral terracotta
            new Color32(214, 198, 164, 255)  // warm canvas cream
        };

        private static readonly Color32[] SignPalette =
        {
            new Color32(184, 48, 44, 255),   // vermilion red
            new Color32(224, 174, 50, 255),  // warm gold
            new Color32(44, 132, 94, 255),   // jade green
            new Color32(46, 98, 168, 255),   // cobalt blue
            new Color32(94, 62, 46, 255),    // cafe brown
            new Color32(46, 128, 138, 255),  // sea teal
            new Color32(208, 96, 52, 255),   // warm tangerine
            new Color32(52, 66, 92, 255)     // indigo slate
        };

        private static readonly Color32[] FlowerPalette =
        {
            new Color32(214, 78, 124, 255),  // bougainvillea pink
            new Color32(234, 180, 54, 255),  // golden marigold
            new Color32(214, 78, 62, 255),   // coral hibiscus
            new Color32(236, 230, 214, 255)  // jasmine cream
        };

        private static readonly Color32[] CommercialGlassPalette =
        {
            new Color32(106, 158, 186, 255),
            new Color32(88, 132, 166, 255),
            new Color32(138, 182, 196, 255),
            new Color32(114, 140, 156, 255)
        };

        private static readonly Color32 WindowGlass = new Color32(70, 95, 125, 255);
        private static readonly Color32 LitWindowGlass = new Color32(162, 160, 139, 255);
        private static readonly Color32 DoorWood = new Color32(90, 60, 40, 255);
        private static readonly Color32 ConcreteLight = new Color32(204, 200, 190, 255);
        private static readonly Color32 TerracottaPot = new Color32(166, 96, 72, 255);
        private static readonly Color32 FoliageGreen = new Color32(76, 126, 68, 255);
        private static readonly Color32 TankSteel = new Color32(204, 212, 218, 255);
        private static readonly Color32 TankCapBlue = new Color32(52, 104, 164, 255);
        private static readonly Color32 SolarBlue = new Color32(34, 58, 96, 255);
        private static readonly Color32 SolarFrame = new Color32(182, 188, 194, 255);
        private static readonly Color32 AcGrille = new Color32(52, 58, 62, 255);

        public static uint Hash(int x, int z, int salt)
        {
            unchecked
            {
                uint h = (uint)x * 0x8DA6B343u ^ (uint)z * 0xD8163841u ^ (uint)salt * 0xCB1AB31Fu;
                h ^= h >> 16;
                h *= 0x7FEB352Du;
                h ^= h >> 15;
                h *= 0x846CA68Bu;
                h ^= h >> 16;
                return h == 0 ? 1u : h;
            }
        }

        internal static int CatalogVariant(int x, int z, BuildingVisual cell = default)
        {
            byte style = BuildingStyleCatalog.NormalizeStyle(cell, cell.Style);
            return style == 0 ? (int)(Hash(x, z, 1187) % 3u) : style - 1;
        }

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

            public float Range(float a, float b) => a + (b - a) * Next();
            public int Range(int a, int bExcl) => a + (int)(Next() * (bExcl - a));
        }

        public static void Build(MeshBuilder b, int x, int z, BuildingVisual cell, int quarterTurns, Vector3 cellCenterLocal, int parkedCars = 0, int zonedStyle = -1, bool animatedWind = false)
        {
            if (zonedStyle >= 0)
            {
                b.SetFrame(cellCenterLocal + Vector3.up * BuildingVisual.BaseHeight, quarterTurns);
                BuildingStyleMeshes.Build(b, cell, BuildingStyleCatalog.DensityFor(cell), zonedStyle, detailed: true);
                return;
            }

            if (cell.Type == CellType.Industrial || cell.Type == CellType.PowerPlant)
            {
                IndustrialMeshFactory.Build(b, x, z, cell, quarterTurns, cellCenterLocal, animatedWind);
                return;
            }

            if (cell.Model == BuildingModel.TubeHouse)
            {
                int tubeStyle = cell.Style > 0 ? cell.Style - 1 : (int)(Hash(x, z, 1187) % 4u);
                BuildTubeHouse(b, 4f, 20f, Mathf.Max(9.6f, cell.Height), tubeStyle, cellCenterLocal, detailed: true, quarterTurns);
                return;
            }

            b.SetFrame(cellCenterLocal + Vector3.up * BuildingVisual.BaseHeight, quarterTurns);

            if (ServiceCatalog.HasHelipad(cell.Model))
            {
                BuildCivicFacility(b, cell, detailed: true);
                return;
            }

            if (BuildingRules.IsTransportLot(cell.Model))
            {
                BuildTransportLot(b, cell, x, z, parkedCars, detailed: true);
                return;
            }

            var paletteRng = new CellRng(Hash(x, z, (int)cell.Type));
            int shapeLevel = cell.Model == BuildingModel.Default ? cell.Level : 1;
            var shapeRng = new CellRng(Hash(x, z, (int)cell.Type * 16 + shapeLevel + 100));
            var detailRng = new CellRng(Hash(x, z, 2027));

            Color32 lotColor = cell.Type switch
            {
                CellType.Residential => LotGrass,
                CellType.Commercial => LotPaving,
                CellType.School => new Color32(157, 170, 140, 255),
                CellType.CivicService => ParkCatalog.IsPark(cell.Model) ? LotGrass : LotPaving,
                _ => LotAsphalt
            };
            b.AddBox(new Vector3(0f, 0.02f, 0f), new Vector3(3.7f, 0.04f, 3.7f), lotColor, lotColor);

            float h = Mathf.Max(1.5f, cell.Height);
            if (cell.Model != BuildingModel.Default)
            {
                BuildCatalogModel(b, x, z, cell, h, ref paletteRng, ref shapeRng, ref detailRng);
            }
        }

        public static void BuildOverview(MeshBuilder builder, BuildingVisual cell, int quarterTurns, Vector3 center, int zonedStyle = -1)
        {
            if (cell.Model == BuildingModel.TubeHouse)
            {
                int tubeStyle = cell.Style > 0 ? cell.Style - 1 : 0;
                BuildTubeHouse(builder, 4f, 20f, Mathf.Max(9.6f, cell.Height), tubeStyle, center, detailed: false, quarterTurns);
                return;
            }
            builder.SetFrame(center + Vector3.up * BuildingVisual.BaseHeight, quarterTurns);
            if (zonedStyle >= 0)
            {
                BuildingStyleMeshes.Build(builder, cell, BuildingStyleCatalog.DensityFor(cell), zonedStyle, detailed: false);
                return;
            }
            if (cell.Model == BuildingModel.RailStation && cell.RailStationFacing != RoadConnections.None)
            {
                BuildLargeRailStation(builder, detailed: false, cell.RailStationLayout);
                return;
            }
            if (ServiceCatalog.HasHelipad(cell.Model))
            {
                BuildCivicFacility(builder, cell, detailed: false);
                return;
            }
            if (cell.Model is BuildingModel.FireStationSmall or BuildingModel.Clinic or BuildingModel.PolicePost)
            {
                BuildSmallService(builder, cell.Model, Mathf.Max(1.5f, cell.Height), 0, detailed: false);
                return;
            }
            if (BuildingRules.IsTransportLot(cell.Model))
            {
                BuildTransportLot(builder, cell, 0, 0, 0, detailed: false);
                return;
            }
            if (cell.Model == BuildingModel.WindPlant)
            {
                IndustrialMeshFactory.BuildWindTurbine(builder, includeRotor: true);
                return;
            }
            if (UtilityCatalog.IsNewModel(cell.Model))
            {
                if (cell.Type == CellType.PowerPlant) IndustrialMeshFactory.BuildUtilityPlant(builder, cell.Model, detailed: false);
                else BuildModernWaterWorks(builder, cell.Model, cell.HasUtilityModule, detailed: false);
                return;
            }
            if (ParkCatalog.IsLandmark(cell.Model))
            {
                builder.AddFlatQuad(-1.85f, -1.85f, 1.85f, 1.85f, 0.04f, LotGrass);
                BuildLandmark(builder, cell.Model);
                return;
            }
            if (ParkCatalog.IsPark(cell.Model))
            {
                builder.AddFlatQuad(-1.85f, -1.85f, 1.85f, 1.85f, 0.04f, LotGrass);
                if (cell.Model == BuildingModel.BotanicalGarden) BuildGarden(builder, 1283u, detailed: false);
                else BuildPark(builder, cell.Model, 2, 1283u, detailed: false);
                return;
            }
            if (UtilityCatalog.Kind(new BuildingFacts { Type = cell.Type, Model = cell.Model }) is UtilityKind.Water or UtilityKind.Sewage or UtilityKind.Garbage)
            {
                var palette = new CellRng(1);
                var shape = new CellRng(2);
                var detail = new CellRng(3);
                BuildCatalogModel(builder, 0, 0, cell, Mathf.Max(1.5f, cell.Height), ref palette, ref shape, ref detail);
                return;
            }
            var (walls, roof, width) = cell.Type switch
            {
                CellType.Residential => (new Color32(173, 156, 131, 255), new Color32(116, 86, 73, 255), 2.65f),
                CellType.Commercial => (new Color32(106, 140, 148, 255), new Color32(145, 154, 151, 255), 2.73f),
                CellType.Industrial => (new Color32(145, 142, 130, 255), new Color32(111, 118, 120, 255), 3.10f),
                CellType.School => (new Color32(201, 186, 147, 255), new Color32(88, 129, 124, 255), 2.98f),
                CellType.CivicService => (new Color32(189, 191, 177, 255), new Color32(97, 121, 132, 255), 3.06f),
                _ => (new Color32(159, 154, 141, 255), new Color32(84, 90, 93, 255), 3.02f)
            };

            if (cell.Model == BuildingModel.Harbor)
                builder.AddBox(new Vector3(0f, -0.36f, 3.02f), new Vector3(1.0f, 0.18f, 3.44f), walls, roof);

            float height = cell.Height;
            float depth = width * 0.82f;
            bool house = cell.Type == CellType.Residential && cell.Model != BuildingModel.Apartment && cell.Level == 1;
            if (house)
            {
                float wallHeight = height * 0.67f;
                builder.AddBox(new Vector3(0f, wallHeight * 0.5f, 0f), new Vector3(width, wallHeight, depth), walls, walls);
                builder.AddGableRoof(new Vector3(0f, wallHeight, 0f), width, depth,
                    height - wallHeight, 0.07f, roof, walls);
            }
            else
            {
                builder.AddBox(new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, depth), walls, roof);
            }
        }

        public static void BuildGroundwork(MeshBuilder b, int x, int z, CellType type, int quarterTurns, Vector3 cellCenterLocal)
        {
            b.SetFrame(cellCenterLocal + Vector3.up * BuildingVisual.BaseHeight, quarterTurns);

            var rng = new CellRng(Hash(x, z, (int)type + 505));
            Color32 dirt = new Color32(154, 140, 118, 255);
            Color32 stakeWood = new Color32(138, 102, 66, 255);
            Color32 coneOrange = new Color32(235, 115, 35, 255);
            Color32 brickRed = new Color32(180, 82, 62, 255);

            // Cleared dirt/gravel pad
            b.AddBox(new Vector3(0f, 0.015f, 0f), new Vector3(2.6f, 0.03f, 2.6f), dirt, dirt);

            // 4 corner stakes
            b.AddBox(new Vector3(-1.18f, 0.18f, -1.18f), new Vector3(0.08f, 0.36f, 0.08f), stakeWood, stakeWood);
            b.AddBox(new Vector3(1.18f, 0.18f, -1.18f), new Vector3(0.08f, 0.36f, 0.08f), stakeWood, stakeWood);
            b.AddBox(new Vector3(-1.18f, 0.18f, 1.18f), new Vector3(0.08f, 0.36f, 0.08f), stakeWood, stakeWood);
            b.AddBox(new Vector3(1.18f, 0.18f, 1.18f), new Vector3(0.08f, 0.36f, 0.08f), stakeWood, stakeWood);

            // Small material pallet
            float px = rng.Next() < 0.5f ? -0.55f : 0.55f;
            b.AddBox(new Vector3(px, 0.06f, -0.45f), new Vector3(0.65f, 0.06f, 0.50f), stakeWood, stakeWood);
            b.AddBox(new Vector3(px, 0.19f, -0.45f), new Vector3(0.50f, 0.20f, 0.38f), brickRed, brickRed);

            // Two safety cones near the road edge
            b.AddCylinder(new Vector3(-0.65f, 0.03f, 1.10f), 0.11f, 0.03f, 0.28f, 6, coneOrange, true, coneOrange);
            b.AddCylinder(new Vector3(0.65f, 0.03f, 1.10f), 0.11f, 0.03f, 0.28f, 6, coneOrange, true, coneOrange);
        }

        private static void BuildLargeRailStation(MeshBuilder b, bool detailed, byte layout)
        {
            if (layout != 0)
            {
                BuildThroughRailStation(b, detailed, freight: layout == 2);
                return;
            }
            var paving = new Color32(177, 179, 170, 255);
            var structure = new Color32(68, 88, 98, 255);
            var canopy = new Color32(53, 119, 136, 255);
            var glass = new Color32(113, 174, 186, 255);
            var edge = new Color32(216, 165, 59, 255);
            b.AddSimpleBox(new Vector3(0f, 0.12f, 2f), new Vector3(11.7f, 0.24f, 7.7f), paving, paving);
            b.AddSimpleBox(new Vector3(0f, 0.77f, 3.3f), new Vector3(8.8f, 1.16f, 3.75f), structure, canopy);
            b.AddSimpleBox(new Vector3(0f, 1.46f, 0.40f), new Vector3(10.6f, 0.16f, 2.14f), canopy, canopy);
            b.AddFlatQuad(-5.72f, -1.73f, 5.72f, -1.57f, 0.25f, edge);
            if (!detailed) return;
            for (int i = -2; i <= 2; i++)
            {
                float x = i * 2.04f;
                b.AddBox(new Vector3(x, 0.83f, -0.30f), new Vector3(0.17f, 1.22f, 0.17f), structure, structure);
                b.AddBox(new Vector3(x, 0.86f, 5.20f), new Vector3(1.44f, 0.68f, 0.08f), glass, glass);
            }
            b.AddBox(new Vector3(0f, 1.21f, 5.24f), new Vector3(2.07f, 0.24f, 0.13f), canopy, canopy);
        }

        private static void BuildThroughRailStation(MeshBuilder b, bool detailed, bool freight)
        {
            var concrete = new Color32(182, 186, 179, 255);
            var steel = new Color32(57, 78, 90, 255);
            var roof = freight ? new Color32(174, 112, 62, 255) : new Color32(52, 130, 147, 255);
            var stripe = new Color32(249, 189, 68, 255);
            // Tracks are at local z=0 and z=4, so the island and curb platforms leave both 12 m tracks clear.
            b.AddSimpleBox(new Vector3(0f, .16f, 2f), new Vector3(11.65f, .32f, 2.28f), concrete, concrete);
            b.AddSimpleBox(new Vector3(0f, .13f, 5.48f), new Vector3(11.65f, .26f, 1f), concrete, concrete);
            b.AddSimpleBox(new Vector3(0f, 2.47f, 2f), new Vector3(9.8f, .14f, 4.95f), steel, roof);
            b.AddSimpleBox(new Vector3(0f, .57f, 5.69f), new Vector3(freight ? 4.4f : 2.6f, 1.15f, .56f), steel, roof);
            b.AddFlatQuad(-5.78f, .91f, 5.78f, 1.00f, .325f, stripe);
            b.AddFlatQuad(-5.78f, 3f, 5.78f, 3.09f, .325f, stripe);
            for (int side = -1; side <= 1; side += 2)
            {
                float end = side * 5.54f;
                b.AddSimpleBox(new Vector3(end, 2.12f, 2f), new Vector3(.23f, .25f, 6f), steel, roof);
                foreach (float z in new[] { -.96f, 2f, 4.96f })
                    b.AddSimpleBox(new Vector3(end, 1.04f, z), new Vector3(.22f, 2.08f, .22f), steel, steel);
                if (detailed)
                    foreach (float z in new[] { 0f, 4f })
                        b.AddBox(new Vector3(end, 2.14f, z), new Vector3(.27f, .12f, .73f), stripe, stripe);
            }
            if (freight)
                b.AddSimpleBox(new Vector3(0f, 1.5f, 5.42f), new Vector3(5.2f, .12f, 1.05f), steel, roof);
        }

        private const int DepotParkingLanes = 3;
        private const float DepotLaneLeft = -1.74f;
        private const float DepotLaneWidth = .74f;

        internal static (float X, float Z) DepotParkingPosition(int slot) =>
            (DepotLaneLeft + (slot % DepotParkingLanes + .5f) * DepotLaneWidth, slot < DepotParkingLanes ? -.92f : .70f);

        private static void BuildTransportLot(MeshBuilder b, BuildingVisual cell, int x, int z, int parkedCars, bool detailed)
        {
            var asphalt = new Color32(76, 81, 83, 255);
            var lines = new Color32(236, 223, 170, 255);
            var steel = new Color32(59, 85, 89, 255);
            var roof = new Color32(39, 105, 109, 255);
            var light = new Color32(255, 230, 170, 0);
            b.AddBox(new Vector3(0f, 0.025f, 0f), new Vector3(3.90f, 0.05f, 3.90f), asphalt, asphalt);

            if (cell.Model == BuildingModel.BusDepot)
            {
                for (int lane = 0; lane <= DepotParkingLanes; lane++)
                {
                    float mark = DepotLaneLeft + lane * DepotLaneWidth;
                    b.AddFlatQuad(mark, -1.78f, mark + 0.025f, 1.56f, 0.055f, lines);
                }
                b.AddBox(new Vector3(-0.42f, 2.30f, -1.18f), new Vector3(2.90f, 0.24f, 1.50f), steel, roof);
                b.AddBox(new Vector3(-0.42f, 1.10f, -1.82f), new Vector3(2.90f, 2.20f, 0.10f), steel, steel);
                b.AddBox(new Vector3(1.41f, 0.68f, -0.88f), new Vector3(0.78f, 1.26f, 1.12f), ConcreteLight, roof);
                b.AddBox(new Vector3(1.41f, 0.90f, -0.30f), new Vector3(0.52f, 0.38f, 0.04f), steel, steel);
                foreach (float post in new[] { -1.79f, 0.96f })
                {
                    b.AddBox(new Vector3(post, 1.13f, -0.51f), new Vector3(0.07f, 2.18f, 0.08f), steel, steel);
                    b.AddBox(new Vector3(post, 0.48f, 1.77f), new Vector3(0.07f, 0.88f, 0.08f), lines, steel);
                }
                b.AddBox(new Vector3(-0.42f, 2.13f, -0.47f), new Vector3(1.93f, 0.06f, 0.09f), light, light);
                Lamp(1.62f, 1.65f);
                return;
            }

            b.AddFlatQuad(-0.46f, -2.35f, 0.46f, -1.92f, 0.052f, asphalt);
            b.AddFlatQuad(-0.02f, -2.28f, 0.02f, -1.95f, 0.058f, new Color32(240, 204, 74, 255));
            var curbCol = new Color32(188, 192, 196, 255);
            b.AddBox(new Vector3(-1.96f, 0.09f, 0f), new Vector3(0.08f, 0.10f, 3.92f), curbCol, curbCol);
            b.AddBox(new Vector3(1.96f, 0.09f, 0f), new Vector3(0.08f, 0.10f, 3.92f), curbCol, curbCol);
            b.AddBox(new Vector3(0f, 0.09f, 1.96f), new Vector3(3.96f, 0.10f, 0.08f), curbCol, curbCol);
            b.AddBox(new Vector3(-1.21f, 0.09f, -1.96f), new Vector3(1.50f, 0.10f, 0.08f), curbCol, curbCol);
            b.AddBox(new Vector3(1.21f, 0.09f, -1.96f), new Vector3(1.50f, 0.10f, 0.08f), curbCol, curbCol);
            for (int d = -3; d <= 3; d++)
                b.AddFlatQuad(d * 0.48f - 0.12f, -0.02f, d * 0.48f + 0.12f, 0.02f, 0.056f, new Color32(236, 206, 84, 255));
            for (int row = -1; row <= 1; row += 2)
            {
                float zNear = row < 0 ? -0.58f : 0.58f;
                float zFar = row < 0 ? -1.84f : 1.84f;
                float zStop = row < 0 ? -1.68f : 1.68f;
                for (int space = 0; space <= ParkingSpot.SpacesPerRow; space++)
                {
                    if (row < 0 && space == 3) continue;
                    float mark = ParkingSpot.RowLeft + space * ParkingSpot.SpaceWidth;
                    b.AddFlatQuad(mark, Mathf.Min(zNear, zFar), mark + 0.028f, Mathf.Max(zNear, zFar), 0.056f, lines);
                }
                for (int space = 0; space < ParkingSpot.SpacesPerRow; space++)
                {
                    if (row < 0 && (space == 2 || space == 3)) continue;
                    float cx = ParkingSpot.RowLeft + (space + 0.5f) * ParkingSpot.SpaceWidth;
                    b.AddBox(new Vector3(cx, 0.08f, zStop), new Vector3(0.32f, 0.07f, 0.08f), curbCol, curbCol);
                }
            }
            if (!detailed) return;

            b.AddBox(new Vector3(-0.56f, 0.42f, -1.72f), new Vector3(0.24f, 0.72f, 0.34f), ConcreteLight, new Color32(46, 128, 186, 255));
            b.AddBox(new Vector3(-0.22f, 0.28f, -1.72f), new Vector3(0.44f, 0.04f, 0.04f), new Color32(224, 62, 54, 255), lines);
            uint seed = Hash(x, z, 619);
            int first = (int)(seed % ParkingSpot.LotCapacity);
            for (int i = 0; i < parkedCars; i++)
            {
                int space = (first + i * 3) % ParkingSpot.LotCapacity;
                var (stallX, stallZ) = ParkingSpot.LotPosition(space);
                var car = VehicleMeshFactory.ParkedCar((int)((seed + (uint)i * 61) & 0xffff));
                b.AddParkedVehicle(car, new Vector3(stallX, 0.06f, stallZ),
                    cell.LotWidth, cell.LotDepth, reverse: space >= ParkingSpot.SpacesPerRow);
            }
            TreeMeshFactory.AddStreetTree(b, new Vector3(-1.82f, 0.05f, -1.80f), 0.26f, seed);
            TreeMeshFactory.AddStreetTree(b, new Vector3(1.82f, 0.05f, -1.80f), 0.26f, seed + 1);
            TreeMeshFactory.AddStreetTree(b, new Vector3(-1.82f, 0.05f, 1.80f), 0.26f, seed + 2);
            TreeMeshFactory.AddStreetTree(b, new Vector3(1.82f, 0.05f, 1.80f), 0.26f, seed + 3);
            Lamp(-1.72f, 0f);
            Lamp(1.72f, 0f);
            Lamp(0f, 1.78f);

            void Lamp(float lampX, float lampZ)
            {
                b.AddBox(new Vector3(lampX, 0.9f, lampZ), new Vector3(0.04f, 1.75f, 0.04f), steel, steel);
                b.AddBox(new Vector3(lampX, 1.77f, lampZ), new Vector3(0.16f, 0.08f, 0.12f), light, light);
            }
        }

        private static readonly Color32 FireWallRed = new Color32(143, 79, 70, 255);
        private static readonly Color32 FireTrimRed = new Color32(98, 57, 54, 255);

        // Compact service coordinates are scaled to their actual campus parcels by the renderer.
        private static void BuildCivicFacility(MeshBuilder b, BuildingVisual cell, bool detailed)
        {
            ServiceCoverage service = ServiceCatalog.Get(cell.Model).Coverage;
            bool provincial = ServiceCatalog.CivicTier(cell.Model) == 3;
            bool hospital = service == ServiceCoverage.Health;
            const float baseY = .05f;
            float height = cell.Height;
            var stone = new Color32(161, 158, 145, 255);
            var concrete = new Color32(204, 200, 188, 255);
            var softWhite = new Color32(222, 217, 202, 255);
            Color32 accent = service switch
            {
                ServiceCoverage.Police => new Color32(70, 89, 105, 255),
                ServiceCoverage.Health => new Color32(73, 107, 106, 255),
                _ => FireWallRed
            };
            b.AddBox(new Vector3(0f, .025f, 0f), new Vector3(3.78f, .05f, 3.78f), LotPaving, LotPaving);
            b.AddFlatQuad(-1.76f, .64f, 1.76f, 1.84f, .054f, LotAsphalt);

            if (service == ServiceCoverage.Fire)
            {
                float garageTop = Mathf.Min(1.76f, height * .54f);
                Block(0f, -.34f, 2.84f, 2.38f, height, concrete, accent, entrance: false);
                int bays = provincial ? 4 : 2;
                AddCivicGarageBays(b, 0f, .79f, 1.14f, 3.35f, garageTop, bays, accent, detailed);
                b.AddSimpleBox(new Vector3(-1.28f, height * .73f, -.80f),
                    new Vector3(.20f, height * .42f, .57f), accent, FireTrimRed);
                if (detailed)
                {
                    for (int i = 0; i <= bays; i++)
                    {
                        float x = 3.12f * i / bays - 1.56f;
                        b.AddFlatQuad(x - .011f, 1.17f, x + .011f, 1.81f, .056f, softWhite);
                    }
                    AddPublicSign(b, 0f, .90f, garageTop + .28f, 1.18f, accent);
                }
                return;
            }

            float wings = height * (provincial ? .67f : .51f);
            float coreFront = 1.10f;
            Block(0f, -.18f, 2.53f, 2.56f, height, hospital ? concrete : stone, accent, entrance: true);
            Block(-1.38f, -.50f, .66f, 2.03f, wings, hospital ? softWhite : concrete, accent, entrance: false);
            Block(1.38f, -.42f, .68f, 1.91f, wings * .87f, hospital ? accent : stone, CampusMetal, entrance: false);
            AddPublicCanopy(b, 0f, coreFront, baseY, hospital ? 1.45f : 1.24f,
                hospital ? 1.56f : 1.15f, hospital ? .65f : .50f, accent, detailed);
            if (hospital)
            {
                float canopyY = 1.51f;
                b.AddBox(new Vector3(1.24f, canopyY, .95f), new Vector3(1.05f, .11f, .80f), CampusMetal,
                    accent, bottom: true, topSurface: BuildingSurface.Roof);
                b.AddSimpleBox(new Vector3(1.72f, (baseY + canopyY) * .5f, 1.30f),
                    new Vector3(.085f, canopyY - baseY, .096f), CampusMetal, CampusMetal);
                b.AddFlatQuad(.96f, 1.37f, 1.53f, 1.74f, .057f, accent);
                b.AddFlatQuad(1.20f, 1.41f, 1.29f, 1.70f, .059f, softWhite);
                b.AddFlatQuad(1.05f, 1.51f, 1.44f, 1.59f, .059f, softWhite);
            }
            if (detailed)
            {
                if (hospital)
                    AddPublicCross(b, -.90f, coreFront, 1.58f, .34f, accent);
                else
                    AddPublicSign(b, .02f, coreFront, 1.59f, .98f, accent);
                AddPublicPlanter(b, -1.49f, 1.49f, .42f, .29f);
                if (!hospital) AddPublicPlanter(b, 1.49f, 1.49f, .42f, .29f);
                if (provincial)
                    b.AddBox(new Vector3(-1.38f, wings + .13f, -.56f),
                        new Vector3(.37f, .24f, .68f), CampusMetal, stone, wallSurface: BuildingSurface.Panel,
                        topSurface: BuildingSurface.Roof);
            }

            void Block(float x, float z, float width, float depth, float top, Color32 wall, Color32 band, bool entrance)
            {
                int floors = Mathf.Clamp(Mathf.RoundToInt(top / 1.49f), 1, 5);
                int bays = width >= 2f ? (entrance ? 3 : 4) : 1;
                var roof = new Color32(99, 101, 98, 255);
                AddPublicFacade(b, new Vector3(x, baseY, z), width, depth, top - baseY, floors, bays,
                    wall, roof, band, detailed, entrance);
                // The cornice stays at the roof plane so the central helipad can land flush above it.
                b.AddBox(new Vector3(x, top - .031f, z), new Vector3(width + .055f, .062f, depth + .055f),
                    CampusMetal, roof, topSurface: BuildingSurface.Roof);
            }
        }

        private static void AddCivicGarageBays(MeshBuilder b, float x, float back, float front, float width, float height,
            int bays, Color32 brick, bool detailed)
        {
            const float floor = .05f;
            float half = width * .5f;
            float inset = Mathf.Min(.125f, (front - back) * .50f);
            float doorPlane = front - inset;
            float doorHead = height * .78f;
            float step = width / bays;
            b.AddBox(new Vector3(x, (doorHead + height) * .5f, (back + front) * .5f),
                new Vector3(width, height - doorHead, front - back), Darken(brick, .84f), brick, bottom: true,
                wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
            b.AddBox(new Vector3(x, doorHead - .024f, front + .10f),
                new Vector3(width + .035f, .086f, .30f), CampusMetal, brick, bottom: true, topSurface: BuildingSurface.Roof);
            for (int i = 0; i <= bays; i++)
            {
                float column = x - half + Mathf.Clamp(i * step, .061f, width - .061f);
                b.AddBox(new Vector3(column, (doorHead + floor) * .5f, (front + back) * .5f),
                    new Vector3(.12f, doorHead - floor, front - back), brick, brick, wallSurface: BuildingSurface.Masonry);
                if (i == bays) continue;
                float centre = x - half + (i + .5f) * step;
                float doorW = step - .10f;
                var door = new Color32(73, 81, 83, 255);
                b.AddQuad(new Vector3(centre - doorW * .5f, floor, doorPlane), new Vector3(centre + doorW * .5f, floor, doorPlane),
                    new Vector3(centre + doorW * .5f, doorHead, doorPlane), new Vector3(centre - doorW * .5f, doorHead, doorPlane),
                    Vector3.forward, door, BuildingSurface.Panel);
                if (!detailed) continue;
                for (int stripe = 1; stripe <= 4; stripe++)
                {
                    float y = floor + (doorHead - floor) * stripe * .17f;
                    b.AddSimpleBox(new Vector3(centre, y, doorPlane + .010f),
                        new Vector3(doorW * .94f, .016f, .022f), CampusMetal, CampusMetal);
                }
                b.AddSimpleBox(new Vector3(centre, doorHead * .77f, doorPlane + .014f),
                    new Vector3(doorW * .65f, .080f, .026f), new Color32(101, 120, 127, 255), CampusMetal);
            }
        }

        private static void AddPublicSign(MeshBuilder b, float x, float front, float y, float width, Color32 color)
        {
            b.AddSimpleBox(new Vector3(x, y, front + .025f), new Vector3(width, .135f, .063f), color, color);
            b.AddSimpleBox(new Vector3(x, y, front + .064f),
                new Vector3(width * .68f, .036f, .019f), new Color32(215, 205, 181, 3), color);
        }

        private static void AddPublicCross(MeshBuilder b, float x, float front, float y, float size, Color32 field)
        {
            b.AddSimpleBox(new Vector3(x, y, front + .028f), new Vector3(size, size, .071f), field, field);
            Color32 inlay = new Color32(223, 217, 199, 255);
            b.AddSimpleBox(new Vector3(x, y, front + .070f), new Vector3(size * .19f, size * .69f, .025f), inlay, inlay);
            b.AddSimpleBox(new Vector3(x, y, front + .071f), new Vector3(size * .69f, size * .19f, .025f), inlay, inlay);
        }

        private static void AddPublicPlanter(MeshBuilder b, float x, float z, float width, float depth)
        {
            b.AddBox(new Vector3(x, .11f, z), new Vector3(width, .12f, depth), CampusStone, ConcreteLight);
            b.AddSimpleBox(new Vector3(x, .204f, z),
                new Vector3(width * .83f, .10f, depth * .81f), CampusGreen, CampusGreen);
        }

        private static void BuildCatalogModel(MeshBuilder b, int x, int z, BuildingVisual cell, float height,
            ref CellRng palette, ref CellRng shape, ref CellRng detail)
        {
            switch (cell.Model)
            {
                case BuildingModel.RailStation:
                    if (cell.RailStationFacing != RoadConnections.None)
                    {
                        BuildLargeRailStation(b, detailed: true, cell.RailStationLayout);
                        break;
                    }
                    var platform = new Color32(174, 175, 165, 255);
                    var wall = new Color32(69, 87, 103, 255);
                    var roof = new Color32(54, 121, 140, 255);
                    b.AddBox(new Vector3(0f, 0.12f, 0f), new Vector3(3.25f, 0.24f, 2.45f), platform, platform);
                    b.AddBox(new Vector3(-1.11f, 0.77f, 0.20f), new Vector3(0.18f, 1.3f, 0.18f), wall, wall);
                    b.AddBox(new Vector3(1.11f, 0.77f, 0.20f), new Vector3(0.18f, 1.3f, 0.18f), wall, wall);
                    b.AddBox(new Vector3(0f, 0.72f, 0.63f), new Vector3(2.36f, 1.02f, 0.24f), wall, wall);
                    b.AddBox(new Vector3(0f, 1.49f, 0.10f), new Vector3(2.76f, 0.14f, 1.78f), roof, roof);
                    b.AddBox(new Vector3(-1.48f, 0.87f, -0.73f), new Vector3(0.11f, 1.44f, 0.11f), wall, wall);
                    b.AddBox(new Vector3(-1.48f, 1.47f, -0.73f), new Vector3(0.43f, 0.28f, 0.16f), roof, roof);
                    break;
                case BuildingModel.MetroStation:
                {
                    // Modern metro entrance: granite plaza, a stair well walled in stone with glass rails,
                    // a glass canopy on slim posts, and a lit "M" totem by the street.
                    var granite = new Color32(196, 192, 184, 255);
                    var stone = new Color32(124, 120, 128, 255);
                    var well = new Color32(34, 34, 42, 255);
                    var step = new Color32(150, 146, 152, 255);
                    var glass = new Color32(150, 196, 214, 255);
                    var steel = new Color32(58, 62, 72, 255);
                    var brand = new Color32(214, 38, 52, 3); // alpha < 0.025: the sign glows day and night
                    var white = new Color32(250, 250, 246, 3);

                    b.AddBox(new Vector3(0f, 0.07f, 0f), new Vector3(2.75f, 0.06f, 2.85f), granite, granite);
                    // Stair well: dark floor, side and back walls, glass rails on top.
                    b.AddBox(new Vector3(0f, 0.11f, -0.30f), new Vector3(1.70f, 0.02f, 1.90f), well, well);
                    b.AddBox(new Vector3(-0.92f, 0.33f, -0.30f), new Vector3(0.14f, 0.46f, 1.90f), stone, stone);
                    b.AddBox(new Vector3(0.92f, 0.33f, -0.30f), new Vector3(0.14f, 0.46f, 1.90f), stone, stone);
                    b.AddBox(new Vector3(0f, 0.33f, -1.22f), new Vector3(1.98f, 0.46f, 0.12f), stone, stone);
                    b.AddBox(new Vector3(-0.92f, 0.70f, -0.30f), new Vector3(0.04f, 0.28f, 1.90f), glass, glass);
                    b.AddBox(new Vector3(0.92f, 0.70f, -0.30f), new Vector3(0.04f, 0.28f, 1.90f), glass, glass);
                    // Steps go down from the plaza at the front toward the back of the well.
                    for (int i = 0; i < 6; i++)
                    {
                        float top = 0.40f - i * 0.05f;
                        b.AddBox(new Vector3(0f, top * 0.5f + 0.05f, 0.42f - i * 0.26f),
                            new Vector3(1.66f, top - 0.10f, 0.26f), step, step);
                    }
                    b.AddBox(new Vector3(0f, 0.14f, -1.02f), new Vector3(1.66f, 0.06f, 0.30f), well, well); // landing into the dark
                    // Glass canopy on four slim posts.
                    foreach (float px in new[] { -0.92f, 0.92f })
                    foreach (float pz in new[] { -1.15f, 0.45f })
                        b.AddBox(new Vector3(px, 0.92f, pz), new Vector3(0.06f, 1.10f, 0.06f), steel, steel);
                    b.AddBox(new Vector3(0f, 1.50f, -0.35f), new Vector3(2.16f, 0.05f, 1.86f), glass, glass);
                    b.AddBox(new Vector3(0f, 1.47f, 0.56f), new Vector3(2.16f, 0.07f, 0.06f), steel, steel);
                    b.AddBox(new Vector3(0f, 1.47f, -1.26f), new Vector3(2.16f, 0.07f, 0.06f), steel, steel);
                    // Metro totem at the street corner: dark pole, lit red sign crossed by a white bar.
                    b.AddBox(new Vector3(1.18f, 0.80f, 1.02f), new Vector3(0.08f, 1.40f, 0.08f), steel, steel);
                    b.AddBox(new Vector3(1.18f, 1.58f, 1.02f), new Vector3(0.40f, 0.40f, 0.10f), brand, brand);
                    b.AddBox(new Vector3(1.18f, 1.58f, 1.02f), new Vector3(0.52f, 0.09f, 0.12f), white, white);
                    // Benches either side of the entrance.
                    AddParkBench(b, -1.05f, 1.05f, stone);
                    AddParkBench(b, 0.10f, 1.10f, stone);
                    break;
                }
                case BuildingModel.BusStop:
                    var shelter = new Color32(42, 125, 137, 255);
                    var metal = new Color32(66, 80, 91, 255);
                    b.AddBox(new Vector3(0f, 1.46f, 0.35f), new Vector3(2.45f, 0.14f, 1.05f), shelter, shelter);
                    b.AddBox(new Vector3(-1.05f, 0.72f, 0.68f), new Vector3(0.08f, 1.42f, 0.08f), metal, metal);
                    b.AddBox(new Vector3(1.05f, 0.72f, 0.68f), new Vector3(0.08f, 1.42f, 0.08f), metal, metal);
                    b.AddBox(new Vector3(0f, 0.83f, 0.68f), new Vector3(2.08f, 0.82f, 0.06f), shelter, shelter);
                    b.AddBox(new Vector3(0f, 0.43f, 0.41f), new Vector3(1.55f, 0.09f, 0.35f), metal, metal);
                    b.AddBox(new Vector3(1.45f, 0.82f, -0.12f), new Vector3(0.075f, 1.60f, 0.075f), metal, metal);
                    b.AddBox(new Vector3(1.45f, 1.48f, -0.12f), new Vector3(0.36f, 0.34f, 0.10f), shelter, shelter);
                    break;
                case BuildingModel.RowHouse:
                case BuildingModel.Villa:
                case BuildingModel.Apartment:
                    BuildHousingOption(b, cell, height, CatalogVariant(x, z, cell), ref palette, ref shape, ref detail);
                    break;
                case BuildingModel.Office:
                case BuildingModel.OfficeTower:
                    BuildOffice(b, height, cell.Model == BuildingModel.OfficeTower, ref palette, ref shape, ref detail, CatalogVariant(x, z, cell));
                    break;
                case BuildingModel.Market:
                    BuildMarket(b, height, CatalogVariant(x, z, cell), ref palette, ref detail);
                    break;
                case BuildingModel.NightMarket:
                    BuildMarket(b, height, CatalogVariant(x, z, cell), ref palette, ref detail);
                    // Alpha zero uses the existing day/night vertex emission.
                    var lantern = new Color32(255, 166, 68, 0);
                    for (int stall = -1; stall <= 1; stall++)
                        b.AddBox(new Vector3(stall * 0.96f, 0.92f, 1.09f), new Vector3(0.19f, 0.16f, 0.18f), lantern, lantern);
                    var neon = new Color32(242, 68, 120, 0);
                    b.AddBox(new Vector3(0f, 1.55f, 0.69f), new Vector3(1.58f, 0.12f, 0.09f), neon, neon);
                    break;
                case BuildingModel.HighStreet:
                    BuildHighStreet(b, height, CatalogVariant(x, z, cell), ref palette, ref detail);
                    break;
                case BuildingModel.Harbor:
                    BuildHarbor(b);
                    break;
                case BuildingModel.PolicePost:
                case BuildingModel.Clinic:
                case BuildingModel.FireStationSmall:
                    BuildSmallService(b, cell.Model, height, CatalogVariant(x, z), detailed: true);
                    break;
                case BuildingModel.ShoppingMall:
                    BuildMall(b, height, CatalogVariant(x, z, cell), ref palette, ref detail);
                    break;
                case BuildingModel.SmallPark:
                case BuildingModel.Plaza:
                case BuildingModel.LargePark:
                    BuildPark(b, cell.Model, CatalogVariant(x, z), Hash(x, z, 1283));
                    break;
                case BuildingModel.BotanicalGarden:
                    BuildGarden(b, Hash(x, z, 1283));
                    break;
                case BuildingModel.ClockTower:
                case BuildingModel.CityTheatre:
                case BuildingModel.HistoryMuseum:
                    BuildLandmark(b, cell.Model);
                    break;
                case BuildingModel.RecyclingCentre:
                    BuildRecyclingCentre(b);
                    break;
                case BuildingModel.Landfill:
                case BuildingModel.Incinerator:
                    BuildGarbageFacility(b, cell.Model, CatalogVariant(x, z), ref palette, ref detail);
                    break;
                case BuildingModel.WaterPump:
                case BuildingModel.SewagePlant:
                    BuildUtility(b, cell.Model, height, CatalogVariant(x, z), ref palette, ref detail);
                    break;
                case BuildingModel.LargeWaterPump:
                case BuildingModel.WastewaterWorks:
                    BuildModernWaterWorks(b, cell.Model, cell.HasUtilityModule, detailed: true);
                    break;
            }
        }

        private static void BuildGarden(MeshBuilder b, uint seed, bool detailed = true)
        {
            var gravel = new Color32(196, 177, 134, 255);
            var hedge = new Color32(78, 103, 73, 255);
            var blossom = new Color32(161, 104, 113, 255);
            b.AddFlatQuad(-0.38f, -1.72f, 0.38f, 1.72f, 0.05f, gravel);
            b.AddFlatQuad(-1.54f, -0.25f, 1.54f, 0.25f, 0.051f, gravel);
            for (int side = -1; side <= 1; side += 2)
            {
                b.AddBox(new Vector3(side * 1.38f, 0.21f, 0f), new Vector3(0.30f, 0.36f, 2.77f), hedge, hedge);
                b.AddCylinder(new Vector3(side * 0.84f, 0.05f, 0.82f), 0.50f, 0.44f, 0.24f, 8, gravel, true, blossom);
                if (detailed)
                {
                    TreeMeshFactory.AddStreetTree(b, new Vector3(side * .76f, .06f, -.98f), .56f, seed + (uint)(side + 1));
                    AddParkBench(b, side * .9f, 1.45f, ConcreteLight);
                }
                else AddParkOverviewTree(b, side * .76f, -.98f, .42f);
            }
        }

        private static void BuildLandmark(MeshBuilder b, BuildingModel model)
        {
            var limestone = new Color32(220, 205, 172, 255);
            var bronze = new Color32(121, 89, 65, 255);
            var roof = new Color32(72, 114, 129, 255);
            b.AddBox(new Vector3(0f, 0.10f, 0f), new Vector3(3.40f, 0.14f, 3.34f), ConcreteLight, limestone);

            switch (model)
            {
                case BuildingModel.ClockTower:
                    b.AddBox(new Vector3(0f, 1.85f, 0f), new Vector3(1.17f, 3.42f, 1.17f), limestone, limestone);
                    b.AddBox(new Vector3(0f, 3.47f, 0f), new Vector3(1.40f, 0.91f, 1.40f), bronze, limestone);
                    AddHipRoof(b, new Vector3(0f, 3.92f, 0f), 1.59f, 1.59f, 0.76f, roof);
                    var face = new Vector3(0f, 3.46f, 0.703f);
                    for (int i = 0; i < 12; i++)
                    {
                        float a = i * Mathf.PI / 6f, next = (i + 1) * Mathf.PI / 6f;
                        b.AddTriangle(face, face + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * 0.34f,
                            face + new Vector3(Mathf.Cos(next), Mathf.Sin(next), 0f) * 0.34f, Vector3.forward, limestone);
                    }
                    b.AddBox(face + new Vector3(0f, 0.10f, 0.012f), new Vector3(0.031f, 0.22f, 0.019f), bronze, bronze);
                    b.AddBox(face + new Vector3(0.075f, 0f, 0.013f), new Vector3(0.16f, 0.034f, 0.019f), bronze, bronze);
                    break;
                case BuildingModel.CityTheatre:
                    b.AddBox(new Vector3(0f, 1.02f, -0.08f), new Vector3(2.97f, 1.70f, 2.36f), limestone, limestone);
                    b.AddBox(new Vector3(0f, 0.91f, 1.10f), new Vector3(1.92f, 1.35f, 0.06f), WindowGlass, WindowGlass,
                        wallSurface: BuildingSurface.Glazing);
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 a = Arch(i), c = Arch(i + 1), span = Vector3.back * 2.65f;
                        b.AddQuad(a, a + span, c + span, c, Vector3.up, roof);
                        b.AddQuad(new Vector3(a.x, 1.87f, a.z), a, c, new Vector3(c.x, 1.87f, c.z), Vector3.forward, bronze);
                        b.AddQuad(new Vector3(a.x, 1.87f, a.z) + span, a + span, c + span,
                            new Vector3(c.x, 1.87f, c.z) + span, Vector3.back, bronze);
                    }
                    break;
                case BuildingModel.HistoryMuseum:
                    b.AddBox(new Vector3(0f, 1.29f, -0.35f), new Vector3(2.89f, 2.22f, 1.91f), limestone, limestone);
                    b.AddBox(new Vector3(0f, 2.33f, 0.92f), new Vector3(3.17f, 0.24f, 0.80f), limestone, bronze);
                    b.AddGableRoof(new Vector3(0f, 2.46f, -0.06f), 3.23f, 2.76f, 0.58f, 0.04f, roof, limestone);
                    for (int column = 0; column < 4; column++)
                        b.AddCylinder(new Vector3((column - 1.5f) * 0.77f, 0.17f, 1.19f), 0.15f, 0.11f,
                            2.04f, 8, limestone, true, limestone);
                    break;
            }

            Vector3 Arch(int i)
            {
                float t = i / 8f;
                return new Vector3(3.30f * (t - 0.5f), 1.91f + Mathf.Sin(t * Mathf.PI) * 0.87f, 1.21f);
            }
        }

        private static void BuildRecyclingCentre(MeshBuilder b)
        {
            var steel = new Color32(109, 137, 142, 255);
            var teal = new Color32(56, 136, 112, 255);
            b.AddBox(new Vector3(0f, 0.96f, -0.45f), new Vector3(2.96f, 1.84f, 2.39f), steel, steel);
            b.AddGableRoof(new Vector3(0f, 1.87f, -0.45f), 3.16f, 2.55f, 0.66f, 0.08f, teal, steel);
            b.AddBox(new Vector3(0f, 0.061f, 1.10f), new Vector3(3.55f, 0.06f, 1.38f), ConcreteLight, ConcreteLight);
            b.AddBox(new Vector3(0f, 1.24f, 1.04f), new Vector3(2.89f, 0.12f, 0.58f), teal, steel);
            for (int bay = -1; bay <= 1; bay++)
            {
                float x = bay * 0.90f;
                b.AddBox(new Vector3(x, 0.59f, 0.75f), new Vector3(0.70f, 1.04f, 0.05f), LotAsphalt, steel);
                b.AddBox(new Vector3(x - 0.42f, 0.10f, 1.41f), new Vector3(0.045f, 0.07f, 0.61f), LotPaving, LotPaving);
                if (bay != 1)
                {
                    var bale = bay < 0 ? new Color32(151, 131, 95, 255) : new Color32(160, 171, 160, 255);
                    b.AddBox(new Vector3(x, 0.23f, 1.45f), new Vector3(0.56f, 0.31f, 0.47f), bale, bale);
                    b.AddBox(new Vector3(x, 0.39f, 1.45f), new Vector3(0.065f, 0.018f, 0.47f), steel, steel);
                }
            }
        }

        private static void BuildGarbageFacility(MeshBuilder b, BuildingModel model, int variant,
            ref CellRng palette, ref CellRng detail)
        {
            var concrete = new Color32(159, 156, 137, 255);
            var metal = new Color32(81, 104, 111, 255);
            var amber = new Color32(208, 145, 66, 255);
            if (model == BuildingModel.Incinerator)
            {
                float width = variant == 2 ? 2.08f : 2.77f;
                float hall = variant == 1 ? 1.72f : 2.24f;
                var foot = new Vector3(-0.20f, 0.04f, -0.19f);
                var hallCenter = foot + Vector3.up * (hall * 0.5f);
                var hallSize = new Vector3(width, hall, 2.24f);
                AddWindowBlock(b, foot, width, 2.24f, hall, 2, concrete, metal);
                Vector3 roof = foot + Vector3.up * hall;
                if (variant == 1) b.AddGableRoof(roof, width, 2.24f, 0.64f, 0.04f, metal, concrete);
                if (variant == 2)
                    b.AddBox(new Vector3(1.16f, 0.72f, 0.46f), new Vector3(0.99f, 1.36f, 1.37f), concrete, metal);

                b.AddBox(new Vector3(-0.35f, 0.62f, 1.10f), new Vector3(1.66f, 1.13f, 0.38f), metal, metal);
                b.AddBox(new Vector3(-0.35f, 0.56f, 1.30f), new Vector3(0.83f, 0.98f, 0.04f), LotAsphalt, metal);
                b.AddBox(new Vector3(-0.35f, 1.19f, 1.32f), new Vector3(1.77f, 0.12f, 0.52f), amber, metal);
                b.AddBox(new Vector3(-0.35f, 0.063f, 1.48f), new Vector3(1.85f, 0.045f, 0.61f), ConcreteLight, ConcreteLight);

                int roll = detail.Range(0, 3);
                if (roll != 1 && variant != 1)
                    AddSolarPanel(b, roof + new Vector3(-0.35f, 0f, -0.20f), 0.72f, 0.48f, 0.16f);
                if (roll != 2)
                    AddShopSignboard(b, hallCenter, hallSize, 0, -0.52f, 0.52f, foot.y + hall - 0.36f, foot.y + hall - 0.14f,
                        PickSignColor(ref palette), ConcreteLight);
                else
                    AddWallAcUnit(b, hallCenter, hallSize, 2, 0.25f, foot.y + 0.78f, ConcreteLight);

                var stack = new Vector3(1.14f, 0.04f, -1.12f);
                b.AddCylinder(stack, 0.21f, 0.15f, GarbageCatalog.IncineratorChimneyHeight - 0.12f,
                    8, metal, false, default);
                stack.y = GarbageCatalog.IncineratorChimneyHeight - 0.08f;
                b.AddCylinder(stack, 0.165f, 0.165f, 0.08f, 8, amber, true, metal);
                return;
            }

            var dirt = new Color32(152, 114, 83, 255);
            var dirtTop = new Color32(187, 145, 99, 255);
            b.AddBox(new Vector3(0, 0.06f, 0), new Vector3(3.52f, 0.04f, 3.52f), dirt, dirt);
            // Side and rear rails with fence posts. The entrance stays open on the road side.
            b.AddBox(new Vector3(0, 0.42f, -1.67f), new Vector3(3.36f, 0.12f, 0.06f), metal, metal);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 1.67f;
                b.AddBox(new Vector3(x, 0.42f, -0.29f), new Vector3(0.06f, 0.12f, 2.81f), metal, metal);
                for (int post = -1; post <= 1; post++)
                    b.AddBox(new Vector3(x, 0.27f, -0.26f + post * 1.34f),
                        new Vector3(0.09f, 0.53f, 0.09f), metal, metal);
            }

            var lane = new Color32(121, 116, 102, 255);
            b.AddBox(new Vector3(1.23f, 0.089f, 0.15f), new Vector3(0.74f, 0.03f, 3.00f), lane, lane);
            b.AddBox(new Vector3(0f, 0.091f, -1.35f), new Vector3(2.55f, 0.03f, 0.54f), lane, lane);
            b.AddBox(new Vector3(-1.22f, 0.089f, -0.17f), new Vector3(0.57f, 0.03f, 2.13f), lane, lane);
            b.AddBox(new Vector3(0f, 0.16f, -0.63f), new Vector3(0.11f, 0.18f, 1.33f), dirtTop, dirt);
            float moundX = variant == 1 ? 0.55f : -0.55f;
            b.AddCylinder(new Vector3(moundX, 0.08f, -0.66f), variant == 2 ? 0.59f : 0.88f,
                0.28f, variant == 2 ? 0.95f : 0.67f, 7, dirt, true, dirtTop);
            b.AddCylinder(new Vector3(-moundX, 0.08f, -0.85f), 0.56f, 0.15f, 0.41f, 6, dirt, true, dirtTop);

            // Compactor and stationary truck, drawn in the same mesh as the site.
            b.AddBox(new Vector3(-0.80f, 0.32f, 0.74f), new Vector3(0.80f, 0.39f, 0.58f), metal, amber);
            b.AddBox(new Vector3(-0.80f, 0.18f, 1.11f), new Vector3(0.84f, 0.20f, 0.24f), amber, amber);
            b.AddBox(new Vector3(0.86f, 0.21f, 0.93f), new Vector3(0.60f, 0.18f, 1.23f), metal, metal);
            b.AddBox(new Vector3(0.86f, 0.40f, 1.36f), new Vector3(0.59f, 0.32f, 0.36f), amber, amber);
            b.AddBox(new Vector3(0.86f, 0.47f, 0.83f), new Vector3(0.56f, 0.45f, 0.67f), metal, concrete);
            for (int axle = 0; axle < 2; axle++)
                b.AddWheelCylinder(new Vector3(0.86f, 0.20f, 0.59f + 0.69f * axle),
                    0.12f, 0.67f, 6, metal, concrete);
        }

        private static void BuildPark(MeshBuilder b, BuildingModel model, int variant, uint seed, bool detailed = true)
        {
            if (model is BuildingModel.SmallPark or BuildingModel.LargePark)
            {
                BuildNeighborhoodPark(b, model == BuildingModel.LargePark, seed, detailed);
                return;
            }

            var gravel = new Color32(197, 183, 146, 255);
            var stone = new Color32(180, 187, 177, 255);
            const float y = 0.06f;
            bool plaza = model == BuildingModel.Plaza;
            bool large = model == BuildingModel.LargePark;

            if (detailed)
            {
                var hedge = new Color32(83, 100, 70, 255);
                var mulch = new Color32(114, 96, 77, 255);
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * 1.57f;
                    b.AddBox(new Vector3(x, y + .035f, -.97f),
                        new Vector3(.40f, .07f, 1.32f), stone, stone);
                    b.AddFlatQuad(x - .16f, -1.56f, x + .16f, -.39f, y + .073f, mulch);
                    b.AddBox(new Vector3(x, y + .14f, -.99f),
                        new Vector3(.23f, .16f, .95f), hedge, hedge);
                    b.AddCylinder(new Vector3(x, y, .79f), .026f, .018f, .82f, 5, stone, false, stone);
                    b.AddBox(new Vector3(x, y + .82f, .79f), new Vector3(.12f, .045f, .12f), stone, ConcreteLight);
                }
            }

            if (variant != 1)
                b.AddFlatQuad(-0.22f, -1.72f, 0.22f, 1.75f, y, gravel);
            if (variant != 0)
                b.AddFlatQuad(-1.72f, -0.22f, 1.72f, 0.22f, y + 0.001f, gravel);

            if (plaza)
            {
                float fountainX = variant == 1 ? 0.47f : 0f;
                float fountainZ = variant == 0 ? -0.32f : 0f;
                if (variant == 2)
                    b.AddFlatQuad(-1.18f, -0.85f, 1.18f, 0.85f, y + 0.003f, stone);
                else
                    b.AddCylinder(new Vector3(fountainX, y, fountainZ), 0.95f, 0.86f, 0.04f, 10, stone, true, stone);

                var water = new Color32(83, 122, 126, 255);
                b.AddCylinder(new Vector3(fountainX, y + 0.04f, fountainZ), 0.56f, 0.52f, 0.16f, 10, stone, true, water);
                b.AddCylinder(new Vector3(fountainX, y + 0.20f, fountainZ), 0.13f, 0.10f, 0.42f, 6, stone, true, water);
                AddParkBench(b, -0.94f, 0.96f, stone);
                AddParkBench(b, 0.94f, 0.96f, stone);
            }
            else
            {
                float benchX = variant == 1 ? 1.06f : -0.71f;
                float benchZ = variant == 1 ? 0.55f : 1.04f;
                AddParkBench(b, benchX, benchZ, stone);
                if (large)
                {
                    b.AddFlatQuad(-0.76f, -0.68f, 0.76f, 0.68f, y + 0.003f, stone);
                    AddParkBench(b, -benchX, -benchZ, stone);
                }
            }

            if (!detailed)
            {
                AddParkOverviewTree(b, -1.14f, -1.07f, .36f);
                if (!plaza) AddParkOverviewTree(b, 1.13f, .92f, .35f);
                return;
            }

            // Alternate planting beds as well as path shapes. Tree seeds are tied to the cell.
            float treeZ = variant == 1 ? -0.91f : -1.12f;
            TreeMeshFactory.AddYardTree(b, new Vector3(-1.14f, y, treeZ), 0.40f, seed);
            TreeMeshFactory.AddYardTree(b, new Vector3(1.14f, y, variant == 0 && !plaza ? 0.90f : treeZ),
                0.39f, seed + 17u);
            if (large)
                TreeMeshFactory.AddYardTree(b, new Vector3(variant == 1 ? 1.14f : -1.14f, y, 1.13f),
                    0.38f, seed + 39u);
        }

        private static void AddParkOverviewTree(MeshBuilder mesh, float x, float z, float radius)
        {
            var bark = new Color32(101, 85, 67, 255);
            var leaf = new Color32(78, 104, 71, 255);
            var upperLeaf = new Color32(90, 118, 77, 255);
            mesh.AddSimpleBox(new Vector3(x, .28f, z), new Vector3(.075f, .44f, .075f), bark, bark);
            mesh.AddCylinder(new Vector3(x, .41f, z), radius * .75f, radius, .22f, 5, leaf, false, leaf);
            mesh.AddCylinder(new Vector3(x, .63f, z), radius, radius * .38f, .29f, 5, leaf, upperLeaf, true, upperLeaf);
        }

        internal static void AddParkBench(MeshBuilder b, float x, float z, Color32 stone)
        {
            var wood = new Color32(155, 108, 69, 255);
            b.AddBox(new Vector3(x, 0.22f, z), new Vector3(0.60f, 0.08f, 0.25f), wood, wood);
            b.AddBox(new Vector3(x, 0.33f, z - 0.10f), new Vector3(0.60f, 0.15f, 0.05f), wood, wood);
            b.AddBox(new Vector3(x, 0.12f, z), new Vector3(0.44f, 0.14f, 0.13f), stone, stone);
        }

        internal static void AddParkBench(MeshBuilder b, Vector3 basePos, float yawRadians, Color32 stone)
        {
            int start = b.VertexCount;
            var wood = new Color32(155, 108, 69, 255);
            b.AddBox(new Vector3(0f, 0.34f, 0f), new Vector3(1.45f, 0.10f, 0.46f), wood, wood);
            b.AddBox(new Vector3(0f, 0.56f, -0.19f), new Vector3(1.45f, 0.28f, 0.08f), wood, wood);
            b.AddBox(new Vector3(-0.52f, 0.16f, 0f), new Vector3(0.14f, 0.30f, 0.38f), stone, stone);
            b.AddBox(new Vector3(0.52f, 0.16f, 0f), new Vector3(0.14f, 0.30f, 0.38f), stone, stone);
            b.RotateHorizontal(start, Vector3.zero, new RoadPoint(Mathf.Sin(yawRadians), Mathf.Cos(yawRadians)));
            b.OffsetVertices(start, basePos);
        }

        internal static void AddFlowerbed(MeshBuilder b, Vector3 basePos, float width, float depth, uint seed)
        {
            var border = new Color32(174, 170, 160, 255);
            var soil = new Color32(76, 60, 46, 255);
            var leaf = new Color32(66, 118, 62, 255);
            Color32 blossom = (seed % 4u) switch
            {
                0u => new Color32(224, 92, 98, 255),
                1u => new Color32(242, 198, 72, 255),
                2u => new Color32(226, 134, 178, 255),
                _ => new Color32(156, 122, 218, 255)
            };
            Color32 blossomAlt = ((seed + 1u) % 4u) switch
            {
                0u => new Color32(238, 124, 92, 255),
                1u => new Color32(248, 224, 124, 255),
                2u => new Color32(240, 168, 198, 255),
                _ => new Color32(188, 152, 232, 255)
            };

            const float curbH = 0.16f;
            b.AddBox(basePos + Vector3.up * (curbH * 0.5f), new Vector3(width, curbH, depth), border, border);
            b.AddBox(basePos + Vector3.up * (curbH + 0.01f), new Vector3(width - 0.22f, 0.03f, depth - 0.22f), soil, soil);

            int cols = Mathf.Max(2, Mathf.RoundToInt((width - 0.3f) / 0.52f));
            int rows = Mathf.Max(2, Mathf.RoundToInt((depth - 0.3f) / 0.52f));
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    uint h = seed ^ (uint)(r * 73856093 ^ c * 19349663);
                    float fx = ((c + 0.5f) / cols - 0.5f) * (width - 0.36f);
                    float fz = ((r + 0.5f) / rows - 0.5f) * (depth - 0.36f);
                    float fh = 0.14f + (h & 7u) * 0.015f;
                    var tuftPos = basePos + new Vector3(fx, curbH + fh * 0.5f, fz);
                    b.AddBox(tuftPos, new Vector3(0.32f, fh, 0.32f), leaf, leaf);
                    Color32 topCol = ((h >> 3) & 1u) == 0u ? blossom : blossomAlt;
                    b.AddBox(tuftPos + Vector3.up * (fh * 0.55f), new Vector3(0.22f, 0.08f, 0.22f), topCol, topCol);
                }
        }

        private static void BuildModernWaterWorks(MeshBuilder b, BuildingModel model, bool upgraded, bool detailed)
        {
            bool pump = model == BuildingModel.LargeWaterPump;
            var concrete = new Color32(186, 188, 180, 255);
            var steel = new Color32(121, 143, 150, 255);
            var roof = new Color32(62, 81, 88, 255);
            var water = new Color32(91, 119, 109, 255);
            var pipe = new Color32(61, 132, 153, 255);
            b.AddBox(new Vector3(0f, 0.075f, 0f), new Vector3(3.62f, 0.14f, 3.61f), concrete, concrete);
            b.AddBox(new Vector3(-0.95f, 0.66f, 0.39f), new Vector3(1.23f, 1.17f, 2.25f), concrete, roof);
            b.AddBox(new Vector3(-0.95f, 1.22f, 0.39f), new Vector3(1.34f, 0.16f, 2.34f), roof, roof);
            b.AddBox(new Vector3(-0.94f, 0.62f, 1.53f), new Vector3(0.53f, 0.70f, 0.035f), roof, roof);
            if (pump)
            {
                b.AddBox(new Vector3(0.61f, 0.43f, -1.18f), new Vector3(0.23f, 0.26f, 1.00f), pipe, steel);
                for (int i = 0; i < (upgraded ? 3 : 2); i++)
                {
                    float z = -0.76f + i * 0.88f;
                    b.AddBox(new Vector3(0.78f, 0.23f, z), new Vector3(1.52f, 0.14f, 0.62f), concrete, concrete);
                    b.AddWheelCylinder(new Vector3(0.82f, 0.50f, z), 0.27f, 1.10f, 12, steel, pipe);
                    b.AddBox(new Vector3(1.32f, 0.39f, z), new Vector3(0.31f, 0.43f, 0.29f), pipe, pipe);
                }
                b.AddBox(new Vector3(1.42f, 0.48f, upgraded ? 0.05f : -0.27f),
                    new Vector3(0.15f, 0.16f, upgraded ? 2.50f : 1.86f), pipe, steel);
            }
            else
            {
                b.AddBox(new Vector3(0.59f, 0.27f, -0.77f), new Vector3(1.91f, 0.28f, 1.34f), concrete, roof);
                for (int i = 0; i < 2; i++)
                    b.AddBox(new Vector3(0.16f + 0.86f * i, 0.418f, -0.77f),
                        new Vector3(0.77f, 0.016f, 1.17f), water, water);
                for (int i = 0; i < (upgraded ? 2 : 1); i++)
                {
                    var tank = new Vector3(0.08f + i * 1.05f, 0.14f, 0.84f);
                    const float radius = 0.49f;
                    AddClarifier(b, tank, radius, .34f, detailed ? 16 : 8, concrete, water, roof);
                    b.AddBox(tank + new Vector3(0f, 0.38f, 0f),
                        new Vector3(radius * 2.07f, 0.06f, 0.09f), roof, steel);
                }
            }
            if (detailed)
            {
                for (int i = 0; i < 4; i++)
                    b.AddBox(new Vector3(-0.30f, 0.87f, -0.42f + i * 0.43f),
                        new Vector3(0.025f, 0.25f, 0.25f), steel, steel);
            }
        }

        private static void AddClarifier(MeshBuilder mesh, Vector3 baseCenter, float radius, float height,
            int segments, Color32 concrete, Color32 water, Color32 innerWall)
        {
            float insideRadius = radius - .065f;
            float waterHeight = height * .57f;
            mesh.AddCylinder(baseCenter, radius, radius, height, segments, concrete, false, concrete);
            mesh.AddCylinder(baseCenter, insideRadius, insideRadius, waterHeight, segments, water, true, water);
            for (int side = 0; side < segments; side++)
            {
                float fromAngle = side * Mathf.PI * 2 / segments;
                float toAngle = (side + 1) * Mathf.PI * 2 / segments;
                var from = new Vector3(Mathf.Cos(fromAngle), 0, Mathf.Sin(fromAngle));
                var to = new Vector3(Mathf.Cos(toAngle), 0, Mathf.Sin(toAngle));
                var top = baseCenter + Vector3.up * height;
                var inset = baseCenter + Vector3.up * waterHeight;
                var innerFrom = top + from * insideRadius;
                var innerTo = top + to * insideRadius;
                mesh.AddQuad(top + from * radius, top + to * radius, innerTo, innerFrom, Vector3.up, concrete);
                mesh.AddQuad(innerFrom, innerTo, inset + to * insideRadius, inset + from * insideRadius,
                    -(from + to).normalized, innerWall);
            }
        }

        private static void BuildUtility(MeshBuilder b, BuildingModel model, float h, int variant,
            ref CellRng palette, ref CellRng detail)
        {
            float sx = variant == 1 ? -1f : 1f; // variant 1 mirrors the layout
            var concrete = new Color32(176, 178, 170, 255);
            var slate = new Color32(84, 98, 105, 255);
            var water = new Color32(78, 128, 142, 255);
            var steel = variant == 2 ? new Color32(196, 202, 204, 255) : new Color32(150, 161, 166, 255);
            b.AddBox(new Vector3(0, 0.067f, 0), new Vector3(3.38f, 0.054f, 3.38f), concrete, concrete);
            if (model == BuildingModel.WaterPump)
            {
                var pumpFoot = new Vector3(-0.85f * sx, 0.04f, -0.55f);
                float pumpH = h * 0.70f;
                AddWindowBlock(b, pumpFoot, 1.35f, 1.75f, pumpH, 2, concrete, slate);
                if (detail.Next() < 0.75f)
                    AddSolarPanel(b, pumpFoot + new Vector3(0f, pumpH, 0f), 0.76f, 0.50f, 0.16f);
                if (detail.Next() < 0.5f)
                    AddWallAcUnit(b, pumpFoot + Vector3.up * (pumpH * 0.5f), new Vector3(1.35f, pumpH, 1.75f),
                        variant == 1 ? 2 : 3, 0.20f, pumpFoot.y + 0.65f, ConcreteLight);
                b.AddBox(new Vector3(0.78f * sx, 0.18f, -0.32f), new Vector3(1.46f, 0.15f, 1.27f), concrete, concrete);
                b.AddWheelCylinder(new Vector3(0.80f * sx, 0.50f, -0.29f), 0.27f, 1.13f, 12, steel, water);
                b.AddBox(new Vector3(1.28f * sx, 0.36f, -0.78f), new Vector3(0.22f, 0.26f, 0.89f), water, slate);
                b.AddBox(new Vector3(0.84f * sx, 0.35f, -1.26f), new Vector3(1.10f, 0.24f, 0.23f), water, water);
                b.AddBox(new Vector3(0.80f * sx, 0.10f, 0.82f), new Vector3(1.12f, 0.08f, 0.56f), slate, slate);
            }
            else
            {
                for (int i = 0; i < 2; i++)
                {
                    if (variant == 2)
                    {
                        // Round clarifiers instead of rectangular basins.
                        var clarifier = new Vector3(0.62f, 0.09f, -0.80f + i * 1.45f);
                        AddClarifier(b, clarifier, .66f, .20f, 12, concrete, water, slate);
                        b.AddBox(clarifier + new Vector3(0f, 0.25f, 0f), new Vector3(1.30f, 0.05f, 0.06f), steel, steel);
                    }
                    else
                    {
                        var basin = new Vector3(0.62f * sx, 0.10f, -0.85f + i * 1.40f);
                        b.AddBox(basin, new Vector3(1.85f, 0.18f, 1.15f), concrete, concrete);
                        b.AddBox(basin + new Vector3(0, 0.095f, 0), new Vector3(1.65f, 0.01f, 0.95f), water, water);
                    }
                }
                var ctrlFoot = new Vector3(-1.10f * sx, 0.04f, -0.60f);
                float ctrlH = h * 0.65f;
                AddWindowBlock(b, ctrlFoot, 0.95f, 1.45f, ctrlH, 2, concrete, slate);
                AddSolarPanel(b, ctrlFoot + new Vector3(0f, ctrlH, 0f), 0.58f, 0.44f, 0.14f);
                if (detail.Next() < 0.5f)
                    AddShopSignboard(b, ctrlFoot + Vector3.up * (ctrlH * 0.5f), new Vector3(0.95f, ctrlH, 1.45f),
                        0, -0.34f, 0.34f, ctrlFoot.y + ctrlH - 0.30f, ctrlFoot.y + ctrlH - 0.12f,
                        PickSignColor(ref palette), ConcreteLight);
            }
        }

        private static void BuildHousingOption(MeshBuilder b, BuildingVisual cell, float h, int variant,
            ref CellRng palette, ref CellRng shape, ref CellRng detail)
        {
            Color32 wall = WallPalette[palette.Range(0, WallPalette.Length)];
            Color32 roof = RoofPalette[palette.Range(0, RoofPalette.Length)];
            if (cell.Model == BuildingModel.Apartment)
            {
                BuildApartmentTower(b, h, wall, ref palette, ref shape, ref detail, variant);
                return;
            }

            if (cell.Model == BuildingModel.Villa)
            {
                BuildVilla(b, h, cell.Level, variant, wall, roof, ref palette, ref detail);
                return;
            }

            bool multiTone = detail.Next() < 0.72f;
            int groundRoll = detail.Range(0, 4);
            int upperRoll = detail.Range(0, 4);
            int focusHouse = detail.Range(-1, 2);

            for (int house = -1; house <= 1; house++)
            {
                float x = house * 0.97f;
                float z = variant == 2 && house != 0 ? -0.30f : -0.06f;
                float body = h * (variant == 2 ? 0.80f : 0.70f);
                body += (variant == 1 ? house + 1 : house == 0 ? 1 : 0) * 0.10f;
                Color32 tone = multiTone
                    ? WallPalette[palette.Range(0, WallPalette.Length)]
                    : (house == 0 ? wall : Darken(wall, house < 0 ? 0.88f : 0.96f));
                Color32 houseRoof = multiTone && detail.Next() < 0.6f
                    ? RoofPalette[palette.Range(0, RoofPalette.Length)]
                    : roof;
                var foot = new Vector3(x, 0.04f, z);
                var blockCenter = foot + Vector3.up * (body * 0.5f);
                var blockSize = new Vector3(0.91f, body, 2.04f);
                AddWindowBlock(b, foot, 0.91f, 2.04f, body, cell.Level, tone, houseRoof);
                AddPorch(b, x, z + 1.03f, 0.57f, 0.72f);
                var eave = foot + Vector3.up * body;
                switch (variant)
                {
                    case 1:
                        AddHipRoof(b, eave, 0.95f, 2.08f, h * 0.20f, houseRoof);
                        break;
                    case 2:
                        b.AddBox(eave + new Vector3(0, h * 0.09f, -0.32f),
                            new Vector3(0.74f, h * 0.18f, 1.19f), tone, houseRoof);
                        b.AddBox(eave + new Vector3(0, 0.055f, 0.97f),
                            new Vector3(0.91f, 0.11f, 0.10f), tone, ConcreteLight);
                        break;
                    default:
                        if (house == focusHouse && upperRoll == 2)
                        {
                            // Swap one chimney for a rooftop water tank or solar water heater.
                            AddSolarPanel(b, eave + new Vector3(0f, h * 0.06f, 0.44f), 0.52f, 0.42f, 0.10f, pitchedMount: true);
                        }
                        else if (house == focusHouse && upperRoll == 3)
                        {
                            AddRooftopWaterTank(b, eave + new Vector3(0.20f, 0.02f, -0.45f), 0.78f);
                        }
                        else
                        {
                            b.AddBox(new Vector3(x + 0.24f, body + h * 0.13f, -0.36f),
                                new Vector3(0.16f, h * 0.27f, 0.21f), tone, ConcreteLight);
                        }
                        b.AddGableRoof(eave, 0.91f, 2.04f, h * 0.18f, 0.025f, houseRoof, tone);
                        break;
                }

                float frontZ = z + 1.02f;
                if (house == focusHouse)
                {
                    if (groundRoll == 0)
                    {
                        Color32 awn = AwningPalette[palette.Range(0, AwningPalette.Length)];
                        AddSlopedAwning(b, new Vector3(x, 0.92f, frontZ), 0.74f, 0.26f, 0.11f, awn, Darken(awn, 0.78f));
                        AddShopSignboard(b, blockCenter, blockSize, 0, -0.34f, 0.34f, 0.96f, 1.18f,
                            PickSignColor(ref palette), ConcreteLight);
                    }
                    else if (groundRoll == 1)
                    {
                        Color32 awn = AwningPalette[palette.Range(0, AwningPalette.Length)];
                        AddSlopedAwning(b, new Vector3(x, 0.92f, frontZ), 0.74f, 0.26f, 0.11f, awn, Darken(awn, 0.78f));
                        AddFlowerBox(b, new Vector3(x, 0.98f, frontZ + 0.10f), 0.52f, PickFlowerColor(ref palette));
                    }
                    else if (groundRoll == 2)
                    {
                        AddShopSignboard(b, blockCenter, blockSize, 0, -0.34f, 0.34f, 0.96f, 1.18f,
                            PickSignColor(ref palette), ConcreteLight);
                        AddFlowerBox(b, new Vector3(x + 0.26f, 0.11f, frontZ + 0.14f), 0.34f, PickFlowerColor(ref palette));
                    }
                    else
                    {
                        Color32 awn = AwningPalette[palette.Range(0, AwningPalette.Length)];
                        AddSlopedAwning(b, new Vector3(x, 0.92f, frontZ), 0.74f, 0.26f, 0.11f, awn, Darken(awn, 0.78f));
                    }

                    if (upperRoll == 0)
                        AddWallAcUnit(b, blockCenter, blockSize, 0, 0.28f, body * 0.58f, ConcreteLight);
                    else if (upperRoll == 1)
                        AddCompactBalcony(b, new Vector3(x, 0.04f + body * 0.55f, frontZ + 0.15f), 0.68f, 0.28f, Darken(tone, 0.86f), true);
                    else if (variant != 0 && upperRoll == 2)
                        AddSolarPanel(b, eave + new Vector3(0f, variant == 2 ? 0f : h * 0.06f, 0.40f), 0.52f, 0.42f, 0.11f, pitchedMount: variant == 1);
                    else if (variant == 2 && upperRoll == 3)
                        AddRooftopWaterTank(b, eave + new Vector3(0.18f, 0f, 0.46f), 0.78f);
                }
                else if (groundRoll == 3 && house == (focusHouse == 1 ? -1 : 1))
                {
                    Color32 awn2 = AwningPalette[palette.Range(0, AwningPalette.Length)];
                    AddSlopedAwning(b, new Vector3(x, 0.92f, frontZ), 0.70f, 0.24f, 0.10f, awn2, Darken(awn2, 0.78f));
                }
            }
        }

        private static void BuildVilla(MeshBuilder b, float h, int level, int variant, Color32 wall, Color32 roof,
            ref CellRng palette, ref CellRng detail)
        {
            var foot = new Vector3(-0.28f, 0.04f, variant == 1 ? -0.40f : -0.24f);
            float body = h * (variant == 2 ? 0.82f : 0.70f);
            AddWindowBlock(b, foot, 2.05f, 1.9f, body, level, wall, roof);
            Vector3 eave = foot + Vector3.up * body;
            if (variant == 0)
                b.AddGableRoof(eave, 2.05f, 1.9f, h * 0.24f, 0.12f, roof, wall);
            else if (variant == 1)
                AddHipRoof(b, eave, 2.23f, 2.08f, h * 0.27f, roof);
            else
            {
                b.AddBox(eave + new Vector3(-0.22f, h * 0.085f, -0.23f),
                    new Vector3(1.35f, h * 0.17f, 1.26f), wall, roof);
                b.AddBox(eave + new Vector3(0, 0.075f, 0.91f),
                    new Vector3(2.05f, 0.15f, 0.08f), wall, ConcreteLight);
            }

            AddPorch(b, -0.48f, foot.z + 0.96f, 0.94f, 0.80f);
            float wingHeight = variant == 1 ? h * 0.55f : 1.10f;
            float wingZ = variant == 1 ? -0.35f : -0.67f;
            b.AddBox(new Vector3(1.13f, 0.04f + wingHeight * 0.5f, wingZ),
                new Vector3(0.78f, wingHeight, 1.42f), wall, roof);
            b.AddBox(new Vector3(1.13f, 0.095f + wingHeight, wingZ),
                new Vector3(0.91f, 0.11f, 1.53f), roof, roof);
            b.AddBox(new Vector3(1.06f, 0.10f, variant == 1 ? 1.02f : 0.77f), new Vector3(0.98f, 0.12f, 1.16f),
                ConcreteLight, new Color32(119, 185, 188, 255));
            b.AddCylinder(new Vector3(-1.36f, 0.04f, 1.22f), 0.23f, 0.16f, 0.73f,
                6, new Color32(89, 138, 88, 255), true, LotGrass);

            // Keep Villa additions <= 22 tris on L1 so every cell stays below +15%.
            int roll = detail.Range(0, 4);
            var blockCenter = foot + Vector3.up * (body * 0.5f);
            var blockSize = new Vector3(2.05f, body, 1.9f);
            float frontZ = foot.z + 0.95f;
            Color32 awn = AwningPalette[palette.Range(0, AwningPalette.Length)];
            Color32 bloom = PickFlowerColor(ref palette);

            if (roll == 0)
            {
                AddSlopedAwning(b, new Vector3(foot.x + 0.45f, 0.96f, frontZ), 0.82f, 0.26f, 0.10f, awn, Darken(awn, 0.78f));
                AddWallAcUnit(b, blockCenter, blockSize, 3, -0.18f, foot.y + 0.78f, ConcreteLight);
            }
            else if (roll == 1)
            {
                AddRooftopWaterTank(b, new Vector3(1.13f, 0.15f + wingHeight, wingZ - 0.30f), 0.78f);
            }
            else if (roll == 2)
            {
                AddFlowerBox(b, new Vector3(foot.x + 0.48f, 0.12f, frontZ + 0.14f), 0.64f, bloom);
                AddSlopedAwning(b, new Vector3(foot.x + 0.48f, 0.96f, frontZ), 0.76f, 0.25f, 0.10f, awn, Darken(awn, 0.78f));
                AddSolarPanel(b, new Vector3(1.13f, 0.15f + wingHeight, wingZ + 0.22f), 0.60f, 0.46f, 0.12f);
            }
            else if (level >= 2)
            {
                AddCompactBalcony(b, new Vector3(foot.x + 0.28f, foot.y + body * 0.52f, frontZ + 0.16f), 0.92f, 0.32f, Darken(wall, 0.85f), true);
                AddFlowerBox(b, new Vector3(foot.x + 0.28f, foot.y + body * 0.52f + 0.20f, frontZ + 0.24f), 0.60f, bloom);
            }
            else
            {
                AddFlowerBox(b, new Vector3(foot.x + 0.48f, 0.12f, frontZ + 0.14f), 0.68f, bloom, lush: true);
            }
        }

        internal static void AddHipRoof(MeshBuilder b, Vector3 center, float width, float depth, float rise, Color32 roof)
        {
            float x = width * 0.5f;
            float z = depth * 0.5f;
            Vector3 frontLeft = center + new Vector3(-x, 0, z);
            Vector3 frontRight = center + new Vector3(x, 0, z);
            Vector3 backLeft = center + new Vector3(-x, 0, -z);
            Vector3 backRight = center + new Vector3(x, 0, -z);
            Vector3 ridgeLeft = center + new Vector3(-x * 0.46f, rise, 0);
            Vector3 ridgeRight = center + new Vector3(x * 0.46f, rise, 0);
            b.AddQuad(frontLeft, frontRight, ridgeRight, ridgeLeft, Vector3.up, roof, BuildingSurface.Roof);
            b.AddQuad(backRight, backLeft, ridgeLeft, ridgeRight, Vector3.up, roof, BuildingSurface.Roof);
            b.AddTriangle(frontRight, backRight, ridgeRight, Vector3.up, roof, BuildingSurface.Roof);
            b.AddTriangle(backLeft, frontLeft, ridgeLeft, Vector3.up, roof, BuildingSurface.Roof);
        }

        private static void BuildOffice(MeshBuilder b, float h, bool tower, ref CellRng palette, ref CellRng shape,
            ref CellRng detail, int variant = -1)
        {
            var pavement = new Color32(161, 163, 156, 255);
            var metal = new Color32(83, 94, 99, 255);
            int originalForm = shape.Range(0, 3);
            int form = variant < 0 ? originalForm : variant;
            Color32 glass = CommercialGlassPalette[palette.Range(0, CommercialGlassPalette.Length)];
            Color32 frame = form == 1 ? new Color32(176, 172, 159, 255) : Darken(glass, 0.59f);
            const float baseY = 0.04f;
            const float podiumHeight = 0.91f;

            // A taller glazed lobby and a forecourt face the road.
            var lobbyFoot = new Vector3(0, baseY, -0.17f);
            var lobbySize = new Vector3(3.21f, podiumHeight, 2.53f);
            AddTowerLobby(b, lobbyFoot, 3.21f, 2.53f, podiumHeight, metal, glass);
            b.AddBox(new Vector3(0, 0.071f, 1.38f), new Vector3(3.25f, 0.056f, 0.76f), pavement, pavement);
            AddPlanter(b, new Vector3(-1.30f, 0.10f, 1.39f), 0.46f);

            // Ground-floor retail signboard + deterministic street details
            int roll = detail.Range(0, 4);
            Color32 signColor = PickSignColor(ref palette);
            Color32 awn = AwningPalette[palette.Range(0, AwningPalette.Length)];
            AddShopSignboard(b, lobbyFoot + Vector3.up * (podiumHeight * 0.5f), lobbySize, 0,
                -0.68f, 0.68f, baseY + podiumHeight - 0.15f, baseY + podiumHeight + 0.04f, signColor, ConcreteLight);
            if (roll == 0)
                AddBladeSign(b, new Vector3(1.18f, baseY + podiumHeight * 0.65f, 1.24f), 0.48f, 0.28f, signColor, ConcreteLight);
            else if (roll == 1)
                AddSlopedAwning(b, new Vector3(-0.92f, baseY + podiumHeight * 0.85f, 1.095f), 0.92f, 0.28f, 0.10f, awn, Darken(awn, 0.78f));
            else if (roll == 2)
                AddFlowerBox(b, new Vector3(1.12f, baseY + 0.15f, 1.38f), 0.56f, PickFlowerColor(ref palette));
            else
                AddWallAcUnit(b, lobbyFoot + Vector3.up * (podiumHeight * 0.5f), lobbySize, 2, -0.35f, baseY + 0.55f, ConcreteLight);

            float shaftWidth = form == 2 ? 2.13f : shape.Range(2.28f, 2.64f);
            float shaftDepth = form == 2 ? 2.30f : 2.02f;
            float shaftBottom = baseY + podiumHeight;
            float shaftHeight = h - shaftBottom - 0.31f;
            float shift = form == 2 ? -0.19f : 0.07f;
            var shaft = new Vector3(shift, shaftBottom, -0.25f);
            int floors = Mathf.Clamp(Mathf.RoundToInt(shaftHeight / 0.74f), 3, 9);
            int crownFloors = (tower || h > 5.7f) && form != 1 ? 2 : 0;
            if (!tower && variant == 1) crownFloors = 1;
            else if (tower && variant == 2) crownFloors = Mathf.Min(3, floors - 1);
            int lowerFloors = floors - crownFloors;
            float lowerHeight = shaftHeight * lowerFloors / floors;
            AddTowerFloors(b, shaft, new Vector3(shaftWidth, lowerHeight, shaftDepth), lowerFloors,
                frame, glass, false, ref shape);

            float roofY = shaftBottom + lowerHeight;
            if (crownFloors > 0)
            {
                float setback = variant == 1 ? 0.82f : variant == 2 ? 0.71f : form == 0 ? 0.36f : 0.52f;
                float upperWidth = shaftWidth - setback;
                float upperDepth = shaftDepth - 0.39f;
                float upperHeight = shaftHeight - lowerHeight;
                var upper = new Vector3(shift + 0.14f, roofY, shaft.z - 0.10f);
                AddTowerFloors(b, upper, new Vector3(upperWidth, upperHeight, upperDepth), crownFloors,
                    frame, glass, false, ref shape);
                roofY += upperHeight;
                shaft = upper;
                shaftWidth = upperWidth;
                shaftDepth = upperDepth;
            }

            var roofCenter = new Vector3(shaft.x, roofY, shaft.z);
            AddTowerRoof(b, roofCenter, shaftWidth, shaftDepth, metal, form == 2);
            if ((roll & 1) == 0)
            {
                AddSolarPanel(b, roofCenter + new Vector3(shaftWidth * 0.22f, 0.01f, -shaftDepth * 0.22f), 0.62f, 0.42f, 0.14f);
                AddSolarPanel(b, roofCenter + new Vector3(-shaftWidth * 0.22f, 0.01f, shaftDepth * 0.22f), 0.62f, 0.42f, 0.14f);
            }
            else
            {
                AddRooftopWaterTank(b, roofCenter + new Vector3(shaftWidth * 0.24f, 0.01f, -shaftDepth * 0.24f), 0.85f);
            }
        }

        private static void BuildApartmentTower(MeshBuilder b, float h, Color32 wall, ref CellRng palette,
            ref CellRng shape, ref CellRng detail, int variant = -1)
        {
            var charcoal = new Color32(79, 85, 82, 255);
            var glazing = new Color32(84, 113, 129, 255);
            var plinth = Darken(wall, 0.79f);
            float width = shape.Range(2.50f, 2.82f);
            float depth = shape.Range(1.95f, 2.20f);
            float offset = shape.Next() < 0.5f ? -0.19f : 0.19f;
            if (variant == 1)
            {
                width = 2.24f;
                depth = 2.42f;
                offset = -0.24f;
            }
            else if (variant == 2)
            {
                width = 2.86f;
                depth = 1.80f;
                offset = 0.14f;
            }

            const float podiumHeight = 0.83f;
            const float baseY = 0.04f;
            var lobbyFoot = new Vector3(0, baseY, -0.16f);
            var lobbySize = new Vector3(3.02f, podiumHeight, 2.43f);
            AddTowerLobby(b, lobbyFoot, 3.02f, 2.43f, podiumHeight, plinth, glazing);
            AddPlanter(b, new Vector3(-1.24f, 0.04f, 1.33f), 0.48f);
            b.AddBox(new Vector3(1.19f, 0.077f, 1.31f), new Vector3(0.73f, 0.073f, 0.41f), plinth, ConcreteLight);

            int roll = detail.Range(0, 4);
            Color32 signColor = PickSignColor(ref palette);
            Color32 awn = AwningPalette[palette.Range(0, AwningPalette.Length)];
            Color32 bloom = PickFlowerColor(ref palette);
            AddShopSignboard(b, lobbyFoot + Vector3.up * (podiumHeight * 0.5f), lobbySize, 0,
                -0.62f, 0.62f, baseY + podiumHeight - 0.16f, baseY + podiumHeight + 0.02f, signColor, ConcreteLight);
            if (roll == 0 || roll == 2)
                AddSlopedAwning(b, new Vector3(0.88f, baseY + podiumHeight * 0.84f, 1.055f), 0.84f, 0.25f, 0.09f, awn, Darken(awn, 0.78f));

            float shaftBottom = baseY + podiumHeight;
            var foot = new Vector3(offset, shaftBottom, -0.29f);
            float shaftHeight = h - shaftBottom - 0.29f;
            int floors = Mathf.Clamp(Mathf.RoundToInt(shaftHeight / 0.77f), 3, 8);
            int crownFloors = variant == 2 ? 2 : 1;
            int mainFloors = floors - crownFloors;
            float pitch = shaftHeight / floors;
            float mainHeight = pitch * mainFloors;
            AddTowerFloors(b, foot, new Vector3(width, mainHeight, depth), mainFloors, wall,
                glazing, true, ref shape);

            int flowerFloor = detail.Range(0, Mathf.Max(1, mainFloors));
            Color32 railTone = roll == 1 ? Darken(wall, 0.65f) : charcoal;
            for (int floor = 0; floor < mainFloors; floor++)
            {
                float y = shaftBottom + floor * pitch + 0.10f;
                float balconyX = variant == 1 && (floor & 1) == 0 ? -0.245f : 0.245f;
                float balconyWidth = variant == 2 ? 0.82f : 0.39f;
                var balPos = new Vector3(variant == 2 ? offset : offset + width * balconyX,
                    y, foot.z + depth * 0.5f + 0.13f);
                AddTowerBalcony(b, balPos, width * balconyWidth, railTone);
                if (floor == flowerFloor)
                    AddFlowerBox(b, balPos + new Vector3(0f, 0.08f, 0.03f), Mathf.Min(0.65f, width * balconyWidth * 0.72f), bloom);
            }

            if (roll == 1 || roll == 3)
                AddWallAcUnit(b, foot + Vector3.up * (mainHeight * 0.5f), new Vector3(width, mainHeight, depth),
                    2, 0.15f, shaftBottom + pitch * 1.4f, ConcreteLight);

            var penthouse = new Vector3(offset - 0.13f, shaftBottom + mainHeight, foot.z - 0.16f);
            float setbackWidth = variant == 2 ? 0.92f : 0.52f;
            float setbackDepth = variant == 1 ? 0.62f : 0.36f;
            float crownHeight = pitch * crownFloors;
            AddTowerFloors(b, penthouse, new Vector3(width - setbackWidth, crownHeight, depth - setbackDepth),
                crownFloors, plinth, glazing, true, ref shape);
            var roofCenter = penthouse + Vector3.up * crownHeight;
            AddTowerRoof(b, roofCenter, width - setbackWidth, depth - setbackDepth, charcoal, false);
            if (roll < 2)
                AddRooftopWaterTank(b, roofCenter + new Vector3((width - setbackWidth) * 0.22f, 0.01f, -(depth - setbackDepth) * 0.22f), 0.85f);
            else
            {
                AddSolarPanel(b, roofCenter + new Vector3(-(width - setbackWidth) * 0.20f, 0.01f, (depth - setbackDepth) * 0.20f), 0.58f, 0.40f, 0.14f);
                AddSolarPanel(b, roofCenter + new Vector3((width - setbackWidth) * 0.22f, 0.01f, -(depth - setbackDepth) * 0.20f), 0.58f, 0.40f, 0.14f);
            }
        }

        private static void AddTowerLobby(MeshBuilder b, Vector3 foot, float width, float depth,
            float height, Color32 wall, Color32 glass)
        {
            var size = new Vector3(width, height, depth);
            var center = foot + Vector3.up * (height * 0.5f);
            b.AddBox(center, size, wall, wall);
            for (int side = 0; side < 4; side++)
            {
                float bay = (side < 2 ? width : depth) / 3.0f;
                for (int col = -1; col <= 1; col++)
                {
                    float bottom = foot.y + (side == 0 && col == 0 ? 0.025f : 0.15f);
                    float u = col * bay;
                    b.AddFacadeRect(center, size, side, u - bay * 0.40f, u + bay * 0.40f, bottom,
                        foot.y + height * 0.83f, glass, BuildingSurface.Glazing);
                }
            }
            float front = foot.z + depth * 0.5f;
            b.AddBox(new Vector3(foot.x, foot.y + height * 0.88f, front + 0.11f),
                new Vector3(width * 0.45f, 0.066f, 0.43f), wall, ConcreteLight);
        }

        private static void AddTowerFloors(MeshBuilder b, Vector3 foot, Vector3 size, int floors,
            Color32 wall, Color32 glass, bool residential, ref CellRng shape)
        {
            var center = foot + Vector3.up * (size.y * 0.5f);
            var roof = new Color32(111, 118, 115, 255);
            b.AddBox(center, size, wall, roof,
                wallSurface: residential ? BuildingSurface.Masonry : BuildingSurface.Plain);
            float pitch = size.y / floors;

            for (int side = 0; side < 4; side++)
            {
                float span = side < 2 ? size.x : size.z;
                int columns = residential ? 3 : span < 2.05f ? 3 : 4;
                float bay = span / columns;
                float halfPane = bay * (residential ? 0.33f : 0.46f);
                for (int floor = 0; floor < floors; floor++)
                {
                    float floorBase = foot.y + floor * pitch;
                    for (int col = 0; col < columns; col++)
                    {
                        float u = (col + 0.5f) * bay - span * 0.5f;
                        float tint = shape.Range(0.77f, 1.0f);
                        Color32 pane = residential && tint > 0.98f
                            ? new Color32(143, 142, 127, 255) : Darken(glass, tint);
                        float sill = residential ? 0.23f : 0.12f;
                        b.AddFacadeRect(center, size, side, u - halfPane, u + halfPane,
                            floorBase + pitch * sill, floorBase + pitch * 0.90f,
                            pane, BuildingSurface.Glazing);
                    }
                }
            }
        }

        private static void AddTowerBalcony(MeshBuilder b, Vector3 center, float width, Color32 rail)
        {
            b.AddBox(center, new Vector3(width, 0.066f, 0.31f), ConcreteLight, ConcreteLight);
            b.AddBox(center + new Vector3(0, 0.15f, 0.14f), new Vector3(width, 0.23f, 0.036f), rail, rail);
        }

        private static void AddTowerRoof(MeshBuilder b, Vector3 center, float width, float depth, Color32 metal, bool tallScreen)
        {
            const float rim = 0.063f;
            for (int edge = -1; edge <= 1; edge += 2)
            {
                b.AddBox(center + new Vector3(0, 0.065f, edge * (depth * 0.5f - rim * 0.5f)),
                    new Vector3(width, 0.13f, rim), metal, ConcreteLight);
                b.AddBox(center + new Vector3(edge * (width * 0.5f - rim * 0.5f), 0.065f, 0),
                    new Vector3(rim, 0.13f, depth - 2 * rim), metal, ConcreteLight);
            }
            float screen = tallScreen ? 0.35f : 0.24f;
            b.AddBox(center + new Vector3(-0.25f, screen * 0.5f, -0.28f),
                new Vector3(width * 0.47f, screen, depth * 0.43f), metal, metal, wallSurface: BuildingSurface.Panel);
            b.AddBox(center + new Vector3(width * 0.26f, 0.062f, 0.26f),
                new Vector3(0.28f, 0.124f, 0.46f), ConcreteLight, ConcreteLight);
        }

        private static void BuildMarket(MeshBuilder b, float h, int variant, ref CellRng palette, ref CellRng detail)
        {
            var steel = new Color32(83, 108, 107, 255);
            var canvas = new Color32(192, 158, 106, 255);
            var stone = new Color32(181, 170, 146, 255);
            Color32 roofColor = RoofPalette[palette.Range(0, RoofPalette.Length)];
            float eave = h * 0.62f;
            b.AddBox(new Vector3(0, 0.065f, -0.26f), new Vector3(3.28f, 0.052f, 2.82f), stone, stone);
            var roof = new Vector3(0, eave, -0.43f);
            if (variant == 1)
                AddHipRoof(b, roof, 3.32f, 2.09f, h * 0.32f, roofColor);
            else if (variant == 2)
            {
                b.AddGableRoof(roof + new Vector3(-0.81f, 0, 0), 1.54f, 1.85f, h * 0.33f, 0.04f, roofColor, steel);
                b.AddGableRoof(roof + new Vector3(0.81f, 0, 0), 1.54f, 1.85f, h * 0.21f, 0.04f, canvas, steel);
                for (int end = -1; end <= 1; end += 2)
                    b.AddBox(new Vector3(0, eave * 0.5f, roof.z + end * 0.88f),
                        new Vector3(0.09f, eave, 0.09f), steel, steel);
            }
            else
                b.AddGableRoof(roof, 3.08f, 1.85f, h * 0.28f, 0.12f, roofColor, steel);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int end = -1; end <= 1; end += 2)
                    b.AddBox(new Vector3(side * 1.47f, eave * 0.5f, -0.43f + end * 0.88f),
                        new Vector3(0.09f, eave, 0.09f), steel, steel);
            }

            const float floorY = 0.091f;
            int shopperStall = detail.Range(-1, 2);
            for (int stall = -1; stall <= 1; stall++)
            {
                float x = stall * 0.96f;
                Color32 awning = AwningPalette[palette.Range(0, AwningPalette.Length)];
                // Stall canopy and front support posts.
                b.AddBox(new Vector3(x, 1.04f, 0.77f), new Vector3(0.87f, 0.08f, 0.73f), awning, awning);
                b.AddBox(new Vector3(x - 0.36f, 0.56f, 1.07f), new Vector3(0.045f, 0.96f, 0.045f), steel, steel);
                b.AddBox(new Vector3(x + 0.36f, 0.56f, 1.07f), new Vector3(0.045f, 0.96f, 0.045f), steel, steel);

                // Waist-height market counter so vendors standing behind are clearly visible.
                b.AddBox(new Vector3(x, 0.245f, 0.32f), new Vector3(0.74f, 0.31f, 0.56f), stone, ConcreteLight);
                b.AddBox(new Vector3(x, 0.415f, 0.32f), new Vector3(0.76f, 0.03f, 0.58f), awning, canvas);

                // Stocked produce crates on the counter (greens, fruits, grain/goods).
                AddMarketProduceCrates(b, x, 0.43f, 0.34f, stall, ref palette);

                // Actual vendor standing behind the counter facing customers (+Z).
                float shiftX = (detail.Next() - 0.5f) * 0.18f;
                bool conicalHat = stall != 0 || detail.Next() < 0.6f;
                AddMarketPerson(b, new Vector3(x + shiftX, floorY, -0.16f), facingFront: true,
                    isVendor: true, conicalHat: conicalHat, ref palette);

                // Add a browsing shopper in front of selected stalls facing the vendor (-Z).
                if (stall == shopperStall || detail.Next() < 0.38f)
                {
                    float buyerShiftX = (detail.Next() - 0.5f) * 0.22f;
                    AddMarketPerson(b, new Vector3(x + buyerShiftX, floorY, 0.80f), facingFront: false,
                        isVendor: false, conicalHat: detail.Next() < 0.25f, ref palette);
                }
            }
            AddPlanter(b, new Vector3(1.36f, 0.06f, 1.39f), 0.46f);

            // Market entrance banner signboard, flower crate, and roof solar panels.
            Color32 signColor = PickSignColor(ref palette);
            b.AddBox(new Vector3(0f, eave - 0.05f, 0.56f), new Vector3(1.32f, 0.26f, 0.05f), signColor, ConcreteLight, wallSurface: BuildingSurface.Panel);
            AddFlowerBox(b, new Vector3(-1.32f, 0.13f, 1.38f), 0.54f, PickFlowerColor(ref palette));
            if (detail.Next() < 0.7f)
                AddSolarPanel(b, new Vector3(0.45f, eave + h * 0.14f, 0.05f), 0.80f, 0.48f, 0.16f, pitchedMount: true);
            if (detail.Next() < 0.5f)
                AddSolarPanel(b, new Vector3(-0.55f, eave + h * 0.14f, 0.05f), 0.80f, 0.48f, 0.16f, pitchedMount: true);
        }

        private static void AddMarketProduceCrates(MeshBuilder b, float cx, float topY, float cz, int stall, ref CellRng rng)
        {
            var wood = new Color32(148, 108, 68, 255);
            Color32 produceA = stall == -1 ? new Color32(72, 168, 68, 255)
                : stall == 0 ? new Color32(226, 98, 54, 255)
                : new Color32(236, 206, 128, 255);
            Color32 produceB = stall == -1 ? new Color32(126, 194, 74, 255)
                : stall == 0 ? new Color32(238, 174, 52, 255)
                : new Color32(214, 72, 62, 255);
            Color32 produceC = rng.Next() < 0.5f ? new Color32(234, 224, 198, 255) : new Color32(84, 162, 92, 255);

            // Three compact crates/baskets sitting along the counter.
            for (int i = -1; i <= 1; i++)
            {
                float x = cx + i * 0.23f;
                b.AddBox(new Vector3(x, topY + 0.032f, cz), new Vector3(0.20f, 0.064f, 0.34f), wood, wood);
                Color32 goods = i == -1 ? produceA : i == 0 ? produceB : produceC;
                b.AddBox(new Vector3(x, topY + 0.072f, cz), new Vector3(0.17f, 0.042f, 0.29f), goods, goods);
            }
        }

        private static void AddMarketPerson(MeshBuilder b, Vector3 feet, bool facingFront, bool isVendor,
            bool conicalHat, ref CellRng rng)
        {
            const float s = 1.08f;
            float dir = facingFront ? 1f : -1f;
            var skin = rng.Next() < 0.5f ? new Color32(226, 182, 142, 255) : new Color32(238, 200, 166, 255);
            var hair = new Color32(42, 36, 34, 255);
            var pants = new Color32(52, 60, 74, 255);
            Color32 shirt = rng.Range(0, 5) switch
            {
                0 => new Color32(44, 148, 142, 255),
                1 => new Color32(212, 86, 68, 255),
                2 => new Color32(62, 118, 188, 255),
                3 => new Color32(224, 168, 56, 255),
                _ => new Color32(232, 228, 218, 255)
            };
            var apron = new Color32(244, 240, 230, 255);

            float legH = 0.23f * s;
            float torsoH = 0.22f * s;
            float hipY = feet.y + legH;
            float neckY = hipY + torsoH;

            // Two legs
            b.AddBox(new Vector3(feet.x - 0.048f * s, feet.y + legH * 0.5f, feet.z),
                new Vector3(0.07f * s, legH, 0.075f * s), pants, pants);
            b.AddBox(new Vector3(feet.x + 0.048f * s, feet.y + legH * 0.5f, feet.z),
                new Vector3(0.07f * s, legH, 0.075f * s), pants, pants);

            // Torso + vendor apron
            b.AddBox(new Vector3(feet.x, hipY + torsoH * 0.5f, feet.z),
                new Vector3(0.19f * s, torsoH, 0.11f * s), shirt, shirt);
            if (isVendor)
            {
                b.AddBox(new Vector3(feet.x, hipY + torsoH * 0.36f, feet.z + dir * 0.062f * s),
                    new Vector3(0.145f * s, torsoH * 0.72f, 0.022f * s), apron, apron);
            }

            // Arms (vendors reach slightly forward toward the counter)
            float armReachZ = isVendor ? dir * 0.065f * s : 0f;
            float armY = hipY + torsoH * 0.56f;
            b.AddBox(new Vector3(feet.x - 0.125f * s, armY, feet.z + armReachZ),
                new Vector3(0.058f * s, 0.17f * s, isVendor ? 0.12f * s : 0.065f * s), shirt, skin);
            b.AddBox(new Vector3(feet.x + 0.125f * s, armY, feet.z + armReachZ),
                new Vector3(0.058f * s, 0.17f * s, isVendor ? 0.12f * s : 0.065f * s), shirt, skin);

            // Head & hair
            b.AddBox(new Vector3(feet.x, neckY + 0.062f * s, feet.z),
                new Vector3(0.13f * s, 0.124f * s, 0.13f * s), skin, hair);
            b.AddBox(new Vector3(feet.x, neckY + 0.112f * s, feet.z - dir * 0.01f * s),
                new Vector3(0.135f * s, 0.036f * s, 0.138f * s), hair, hair);

            // Iconic Vietnamese conical hat (nón lá)
            if (conicalHat)
            {
                var straw = new Color32(228, 206, 146, 255);
                var strawTop = new Color32(214, 188, 126, 255);
                b.AddBox(new Vector3(feet.x, neckY + 0.138f * s, feet.z),
                    new Vector3(0.27f * s, 0.028f * s, 0.27f * s), straw, straw);
                b.AddBox(new Vector3(feet.x, neckY + 0.168f * s, feet.z),
                    new Vector3(0.16f * s, 0.036f * s, 0.16f * s), strawTop, strawTop);
                b.AddBox(new Vector3(feet.x, neckY + 0.195f * s, feet.z),
                    new Vector3(0.07f * s, 0.026f * s, 0.07f * s), strawTop, strawTop);
            }
        }

        private static void BuildHighStreet(MeshBuilder b, float h, int variant, ref CellRng palette, ref CellRng detail)
        {
            int detailMask = detail.Range(0, 6);
            int focusShop = detail.Range(-1, 2);

            for (int shop = -1; shop <= 1; shop++)
            {
                float x = shop * 1.06f;
                float roof = h - (shop == 0 ? 0.08f : 0.34f);
                if (variant == 1) roof -= h * 0.13f;
                Color32 wall = WallPalette[palette.Range(0, WallPalette.Length)];
                Color32 trim = Darken(wall, 0.78f);
                Color32 awning = AwningPalette[palette.Range(0, AwningPalette.Length)];
                Color32 signColor = PickSignColor(ref palette);
                float depth = variant == 2 ? 1.50f : 2.05f;
                var upstairs = new Vector3(x, 0.97f, variant == 2 ? -0.53f : -0.30f);
                var upSize = new Vector3(1.01f, roof - 0.97f, depth);
                var upCenter = upstairs + Vector3.up * (upSize.y * 0.5f);
                AddWindowBlock(b, upstairs, 1.01f, depth, roof - 0.97f, 2, wall, trim);
                if (variant == 1)
                    b.AddGableRoof(new Vector3(x, roof, upstairs.z), 1.01f, depth, h * 0.15f, 0.02f, trim, wall);
                var foot = new Vector3(x, 0.04f, -0.30f);
                AddShopfront(b, foot, 1.01f, 2.05f, 0.93f, wall, awning);

                // Distinct colorful signboard on each shophouse
                AddShopSignboard(b, upCenter, upSize, 0, -0.44f, 0.44f, 1.01f, 1.24f, signColor, ConcreteLight);

                float frontZ = upstairs.z + depth * 0.5f;
                if (shop == focusShop)
                {
                    if ((detailMask & 1) == 0)
                        AddBladeSign(b, new Vector3(x + 0.42f, 1.56f, frontZ + 0.16f), 0.52f, 0.28f, signColor, ConcreteLight);
                    else
                        AddCompactBalcony(b, new Vector3(x, 0.97f + upSize.y * 0.48f, frontZ + 0.14f), 0.72f, 0.28f, trim, true);

                    if (detailMask < 2)
                        AddWallAcUnit(b, upCenter, upSize, 0, -0.32f, 0.97f + upSize.y * 0.34f, ConcreteLight);
                    else if (detailMask < 4 && variant != 1)
                        AddRooftopWaterTank(b, new Vector3(x - 0.18f, roof, upstairs.z - 0.20f), 0.80f);
                    else
                        AddFlowerBox(b, new Vector3(x, 1.32f, frontZ + 0.10f), 0.54f, PickFlowerColor(ref palette));

                    if (variant != 1)
                        AddSolarPanel(b, new Vector3(x + 0.16f, roof, upstairs.z + 0.26f), 0.54f, 0.40f, 0.12f);
                }
            }
            AddPlanter(b, new Vector3(-1.39f, 0.04f, 1.34f), 0.44f);
            AddPlanter(b, new Vector3(1.39f, 0.04f, 1.34f), 0.44f);
        }

        private static void BuildMall(MeshBuilder b, float h, int variant, ref CellRng palette, ref CellRng detail)
        {
            var wall = WallPalette[palette.Range(0, WallPalette.Length)];
            var cladding = new Color32(122, 145, 146, 255);
            var glass = new Color32(87, 148, 159, 255);
            const float baseY = 0.04f;
            float podiumHeight = h * 0.235f;
            float upperHeight = h * 0.47f;
            float roof = baseY + podiumHeight + upperHeight;
            float roofScale = h / 4.5f;
            var podFoot = new Vector3(0, baseY, -0.37f);
            var podSize = new Vector3(3.42f, podiumHeight, 2.48f);
            AddShopfront(b, podFoot, 3.42f, 2.48f, podiumHeight, wall, cladding);
            var upFoot = new Vector3(0, baseY + podiumHeight, -0.38f);
            var upSize = new Vector3(3.36f, upperHeight, 2.37f);
            AddWindowBlock(b, upFoot, 3.36f, 2.37f, upperHeight, 2, wall, cladding);
            var atrium = new Vector3(0, roof + 0.18f * roofScale, -0.38f);
            if (variant == 1)
            {
                b.AddBox(atrium + new Vector3(0.14f, 0.25f * roofScale, -0.12f), new Vector3(2.32f, 0.86f * roofScale, 1.45f),
                    glass, cladding, wallSurface: BuildingSurface.Glazing);
                b.AddBox(atrium + new Vector3(0.14f, 0.73f * roofScale, -0.12f), new Vector3(2.48f, 0.10f * roofScale, 1.59f), cladding, cladding);
            }
            else if (variant == 2)
            {
                b.AddBox(atrium + new Vector3(0.45f, 0.26f * roofScale, 0.24f), new Vector3(2.12f, 0.88f * roofScale, 1.17f),
                    glass, glass, wallSurface: BuildingSurface.Glazing);
                b.AddBox(atrium + new Vector3(-0.26f, -0.02f * roofScale, -0.45f), new Vector3(1.18f, 0.32f * roofScale, 0.75f), cladding, glass);
            }
            else
            {
                b.AddBox(atrium, new Vector3(1.91f, 0.36f * roofScale, 1.74f), glass, glass, wallSurface: BuildingSurface.Panel);
                b.AddGableRoof(atrium + Vector3.up * (0.18f * roofScale), 1.91f, 1.74f, 0.58f * roofScale, 0.06f,
                    glass, glass, BuildingSurface.Glazing);
            }
            AddRoofPlant(b, new Vector3(-1.10f, roof, -0.88f), cladding);
            var paving = new Color32(144, 151, 145, 255);
            b.AddBox(new Vector3(0, 0.07f, 1.34f), new Vector3(3.30f, 0.06f, 0.83f), paving, paving);
            b.AddBox(new Vector3(0, baseY + podiumHeight + 0.18f, 1.10f), new Vector3(1.78f, 0.10f, 0.65f), cladding, glass);
            AddPlanter(b, new Vector3(-1.24f, 0.10f, 1.39f), 0.57f);
            AddPlanter(b, new Vector3(1.24f, 0.10f, 1.39f), 0.57f);

            // Anchor brand signboards, side awnings, and rooftop solar array
            var upCenter = upFoot + Vector3.up * (upperHeight * 0.5f);
            AddShopSignboard(b, upCenter, upSize, 0, -1.35f, -0.55f, baseY + podiumHeight + upperHeight - 0.34f,
                baseY + podiumHeight + upperHeight - 0.08f, PickSignColor(ref palette), ConcreteLight);
            AddShopSignboard(b, upCenter, upSize, 0, 0.55f, 1.35f, baseY + podiumHeight + upperHeight - 0.34f,
                baseY + podiumHeight + upperHeight - 0.08f, PickSignColor(ref palette), ConcreteLight);
            Color32 awn = AwningPalette[palette.Range(0, AwningPalette.Length)];
            AddSlopedAwning(b, new Vector3(-1.15f, baseY + podiumHeight * 0.82f, 0.87f), 0.90f, 0.28f, 0.10f, awn, Darken(awn, 0.78f));
            AddSlopedAwning(b, new Vector3(1.15f, baseY + podiumHeight * 0.82f, 0.87f), 0.90f, 0.28f, 0.10f, awn, Darken(awn, 0.78f));
            AddSolarPanel(b, new Vector3(1.15f, roof, -0.95f), 0.72f, 0.46f, 0.16f);
            if (detail.Next() < 0.65f)
                AddSolarPanel(b, new Vector3(1.15f, roof, -0.25f), 0.72f, 0.46f, 0.16f);
            if (detail.Next() < 0.5f)
                AddWallAcUnit(b, podFoot + Vector3.up * (podiumHeight * 0.5f), podSize, 2, 0.20f, baseY + 0.55f, ConcreteLight);
        }

        private static void AddShopfront(MeshBuilder b, Vector3 foot, float width, float depth, float height,
            Color32 wall, Color32 canopy)
        {
            var size = new Vector3(width, height, depth);
            var center = foot + Vector3.up * (height * 0.5f);
            float front = foot.z + depth * 0.5f;
            b.AddBox(center, size, wall, wall, wallSurface: BuildingSurface.Masonry);
            for (int pane = -1; pane <= 1; pane++)
            {
                float u = pane * width * 0.275f;
                b.AddFacadeRect(center, size, 0, u - width * 0.116f, u + width * 0.116f,
                    foot.y + 0.14f, foot.y + height * 0.78f, WindowGlass, BuildingSurface.Glazing);
            }
            b.AddBox(new Vector3(foot.x, foot.y + height * 0.86f, front + 0.13f),
                new Vector3(width * 0.94f, 0.075f, 0.33f), canopy, canopy);
        }

        private static void AddPlanter(MeshBuilder b, Vector3 foot, float width)
        {
          uint seed = Hash(Mathf.RoundToInt(foot.x * 100f), Mathf.RoundToInt(foot.z * 100f), 709);
            TreeMeshFactory.AddPlanterShrub(b, foot, width, seed);
        }

        private static void BuildHarbor(MeshBuilder b)
        {
            var siding = new Color32(164, 173, 163, 255);
            var teal = new Color32(54, 105, 108, 255);
            var dock = new Color32(129, 117, 93, 255);
            var concrete = new Color32(171, 173, 158, 255);
            AddWindowBlock(b, new Vector3(-0.52f, 0.04f, -0.65f), 1.84f, 1.41f, 1.35f, 1,
                siding, teal, BuildingSurface.Panel);
            b.AddGableRoof(new Vector3(-0.52f, 1.39f, -0.65f), 1.84f, 1.41f, 0.42f, 0.088f,
                teal, siding);
            b.AddBox(new Vector3(0.77f, 0.23f, -0.50f), new Vector3(0.61f, 0.39f, 0.66f), dock, dock);
            b.AddBox(new Vector3(1.02f, 0.15f, 0.34f), new Vector3(1.04f, 0.21f, 0.45f), concrete, dock);
            b.AddBox(new Vector3(0.0f, 0.12f, 0.82f), new Vector3(2.72f, 0.18f, 1.69f), concrete, concrete);

            b.AddBox(new Vector3(0f, -0.34f, 3.18f), new Vector3(0.93f, 0.13f, 3.33f), dock, dock);
            b.AddBox(new Vector3(0f, -0.18f, 1.58f), new Vector3(0.94f, 0.26f, 0.46f), dock, dock);
            b.AddBox(new Vector3(0f, -0.35f, 4.80f), new Vector3(1.83f, 0.12f, 0.38f), dock, dock);
            for (int i = 0; i < 4; i++)
            {
                float z = 2.07f + i * 0.83f;
                for (int side = -1; side <= 1; side += 2)
                    b.AddBox(new Vector3(side * 0.34f, -0.67f, z), new Vector3(0.11f, 1.02f, 0.12f), teal, dock);
            }

            AddMooredBoat(b, -0.91f, 3.58f, new Color32(183, 187, 169, 255), teal);
            AddMooredBoat(b, 0.91f, 2.95f, new Color32(143, 76, 61, 255), siding);
        }

        internal static void BuildPreviewWatercraft(MeshBuilder builder, Vector3 worldPosition, int quarterTurns)
        {
            builder.SetFrame(worldPosition, quarterTurns);
            AddMooredBoat(builder, 0f, 0f, new Color32(182, 193, 179, 255), new Color32(55, 113, 116, 255));
        }

        private static void AddMooredBoat(MeshBuilder b, float x, float z, Color32 hull, Color32 cabin)
        {
            const float water = -1.12f;
            const float deck = -0.83f;
            var stern = new Vector3(x, (water + deck) * 0.5f, z - 0.27f);
            var wood = new Color32(166, 145, 109, 255);
            b.AddBox(stern, new Vector3(0.64f, deck - water, 1.04f), hull, wood);
            var left = new Vector3(x - 0.32f, deck, z + 0.25f);
            var right = new Vector3(x + 0.32f, deck, z + 0.25f);
            var bow = new Vector3(x, deck + 0.04f, z + 0.94f);
            var down = Vector3.up * (deck - water);
            b.AddTriangle(left, right, bow, Vector3.up, wood);
            b.AddQuad(left, bow, bow - down, left - down, Vector3.left, hull);
            b.AddQuad(bow, right, right - down, bow - down, Vector3.right, hull);
            b.AddBox(new Vector3(x, deck + 0.15f, z - 0.30f), new Vector3(0.41f, 0.30f, 0.47f),
                WindowGlass, cabin, wallSurface: BuildingSurface.Glazing);
            b.AddBox(new Vector3(x, deck + 0.45f, z - 0.42f), new Vector3(0.035f, 0.33f, 0.035f),
                cabin, cabin);
        }

        private static void BuildSmallService(MeshBuilder b, BuildingModel model, float height, int variant, bool detailed)
        {
            const float baseY = .052f;
            const float z = -.39f;
            const float w = 2.50f;
            const float d = 1.65f;
            const float front = z + d * .5f;
            float h = height * .78f;
            bool fire = model == BuildingModel.FireStationSmall;
            bool clinic = model == BuildingModel.Clinic;
            var slate = new Color32(83, 90, 92, 255);
            var wall = variant == 2 ? new Color32(201, 184, 162, 255) : new Color32(196, 192, 180, 255);
            Color32 accent = fire ? FireWallRed : clinic ? new Color32(72, 107, 103, 255) : new Color32(67, 88, 108, 255);
            b.AddBox(new Vector3(0f, .027f, 0f), new Vector3(3.82f, .05f, 3.78f), LotPaving, LotPaving);
            AddPublicFacade(b, new Vector3(0f, baseY, z), w, d, h, 2, 3, wall, slate, accent, detailed, entrance: !fire);
            if (variant == 2 && !fire && !clinic)
                b.AddGableRoof(new Vector3(0f, baseY + h, z), w, d, .41f, .08f, slate, wall);
            else
                AddPublicRoofEdge(b, 0f, baseY + h, z, w, d, slate);

            if (fire)
            {
                b.AddFlatQuad(-1.44f, front, 1.44f, 1.84f, .054f, ConcreteLight);
                float head = h * .96f;
                AddCivicGarageBays(b, 0f, front - .04f, front + .26f, 2.35f, head, 2, accent, detailed);
                AddPublicSign(b, 0f, front + .26f, head + .12f, 1.14f, accent);
                AddHoseTower(b, height, slate, detailed);
                if (detailed)
                {
                    var safety = new Color32(215, 178, 71, 255);
                    for (int bay = -1; bay <= 1; bay++)
                    {
                        float x = bay * 1.10f;
                        b.AddFlatQuad(x - .025f, front + .47f, x + .025f, 1.83f, .057f, safety);
                        b.AddSimpleBox(new Vector3(x, head * .37f, front + .267f),
                            new Vector3(.046f, head * .73f, .018f), safety, safety);
                    }
                }
            }
            else if (clinic)
            {
                AddPublicCanopy(b, 0f, front, baseY, h * .56f, 1.64f, .88f, accent, detailed);
                AddClinicCross(b, .91f, front, h * .77f);
                if (detailed)
                {
                    AddRoofPlant(b, new Vector3(-.61f, baseY + h, -.60f), slate);
                    b.AddBox(new Vector3(.55f, baseY + h + .11f, -.66f),
                        new Vector3(.72f, .22f, .54f), CampusMetal, slate, wallSurface: BuildingSurface.Panel);
                    b.AddSimpleBox(new Vector3(0f, baseY + h * .56f, front + .912f),
                        new Vector3(.92f, .033f, .019f), new Color32(232, 96, 79, 0), accent);
                }
            }
            else
            {
                float porchHeight = h * .54f;
                AddPublicCanopy(b, 0f, front, baseY, porchHeight, 1.30f, .50f, accent, detailed);
                AddPublicSign(b, 0f, front, h * .68f, 1.06f, accent);
                if (detailed)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        b.AddSimpleBox(new Vector3(side * .59f, baseY + porchHeight * .5f, front + .37f),
                            new Vector3(.139f, porchHeight, .139f), wall, slate);
                        Color32 marker = side < 0 ? new Color32(103, 158, 213, 0) : new Color32(217, 87, 75, 0);
                        b.AddSimpleBox(new Vector3(side * .42f, h * .68f, front + .086f),
                            new Vector3(.048f, .045f, .022f), marker, marker);
                    }
                    for (int step = 0; step < 3; step++)
                        b.AddSimpleBox(new Vector3(0f, baseY + (step + 1) * .016f, front + .64f - step * .11f),
                            new Vector3(1.16f - step * .09f, (step + 1) * .032f, .13f), CampusStone, ConcreteLight);
                    float mount = baseY + h + (variant == 2 ? .30f : 0f);
                    float length = Mathf.Max(.12f, height - mount);
                    b.AddCylinder(new Vector3(.90f, mount, -.55f), .029f, .014f, length, 5,
                        CampusMetal, true, slate);
                    b.AddSimpleBox(new Vector3(.90f, mount + length * .7f, -.55f),
                        new Vector3(.26f, .023f, .028f), CampusMetal, CampusMetal);
                }
            }

            if (!detailed) return;
            AddPublicPlanter(b, 1.51f, .98f, .32f, .35f);
            if (!fire) AddPublicPlanter(b, -1.51f, .98f, .32f, .35f);
        }

        private static void AddClinicCross(MeshBuilder b, float x, float front, float y)
        {
            var enamel = new Color32(228, 224, 211, 255);
            var illuminatedRed = new Color32(211, 69, 54, 0);
            b.AddSimpleBox(new Vector3(x, y, front + .024f), new Vector3(.36f, .36f, .058f), enamel, enamel);
            b.AddSimpleBox(new Vector3(x, y, front + .059f), new Vector3(.068f, .253f, .021f), illuminatedRed, illuminatedRed);
            b.AddSimpleBox(new Vector3(x, y, front + .061f), new Vector3(.253f, .068f, .021f), illuminatedRed, illuminatedRed);
        }

        private static void AddHoseTower(MeshBuilder b, float height, Color32 roof, bool detailed)
        {
            const float x = 1.38f, z = -.92f, depth = .56f, width = .51f;
            var towerPaint = new Color32(166, 79, 65, 255);
            b.AddBox(new Vector3(x, height * .49f, z), new Vector3(width, height * .98f, depth),
                towerPaint, roof, wallSurface: BuildingSurface.Masonry);
            b.AddBox(new Vector3(x, height - .035f, z), new Vector3(width + .07f, .07f, depth + .08f),
                CampusMetal, roof, topSurface: BuildingSurface.Roof);
            if (!detailed) return;

            float face = z + depth * .5f;
            for (int floor = 1; floor <= 3; floor++)
            {
                float y = height * (.24f + floor * .16f);
                b.AddSimpleBox(new Vector3(x, y, face + .008f), new Vector3(.31f, .20f, .020f), CampusMetal, CampusMetal);
                for (int louvre = -1; louvre <= 1; louvre++)
                    b.AddSimpleBox(new Vector3(x, y + louvre * .055f, face + .023f),
                        new Vector3(.28f, .019f, .016f), roof, roof);
            }
        }

        private static void AddWindowBlock(MeshBuilder b, Vector3 foot, float width, float depth, float height,
            int floors, Color32 wall, Color32 top, BuildingSurface facade = BuildingSurface.Masonry, bool flatLintels = false)
        {
            var size = new Vector3(width, height, depth);
            var center = foot + Vector3.up * (height * 0.5f);
            b.AddBox(center, size, wall, top, wallSurface: facade, topSurface: BuildingSurface.Roof);

            b.AddBox(new Vector3(foot.x, foot.y + height - 0.025f, foot.z),
                new Vector3(width + 0.085f, 0.05f, depth + 0.085f), Darken(top, 0.78f), top);
            float floorHeight = height / floors;
            int columns = width > 2.2f ? 3 : width > 1.1f ? 2 : 1;
            float bay = width / columns;
            for (int floor = 0; floor < floors; floor++)
            {
                float y = foot.y + (floor + 0.36f) * floorHeight;
                for (int column = 0; column < columns; column++)
                {
                    float x = (column + 0.5f) * bay - width * 0.5f;
                    // Projecting lintels catch sunlight above the glazing and shade the upper reveal.
                    if (width > 1.4f && flatLintels)
                    {
                        float lintelY = y + floorHeight * .40f;
                        b.AddFacadeRect(center, new Vector3(width, height, depth + .17f), 0,
                            x - bay * .34f, x + bay * .34f, lintelY - .0225f, lintelY + .0225f, Darken(wall, .78f));
                    }
                    else if (width > 1.4f)
                        b.AddBox(new Vector3(center.x + x, y + floorHeight * 0.40f, center.z + depth * 0.5f + 0.038f),
                            new Vector3(bay * 0.68f, 0.045f, 0.095f), Darken(wall, 0.78f), wall);
                    Color32 window = (floor + column) % 5 == 3 ? LitWindowGlass : WindowGlass;
                    b.AddFacadeRect(center, size, 0, x - bay * 0.30f, x + bay * 0.30f,
                        y, y + floorHeight * 0.38f, window, BuildingSurface.Glazing);
                    b.AddFacadeRect(center, size, 1, x - bay * 0.30f, x + bay * 0.30f,
                        y, y + floorHeight * 0.38f, WindowGlass, BuildingSurface.Glazing);
                }

                for (int side = 2; side < 4; side++)
                    b.AddFacadeRect(center, size, side, -depth * 0.31f, depth * 0.31f,
                        y, y + floorHeight * 0.34f, WindowGlass, BuildingSurface.Glazing);
            }
        }

        private static void AddPorch(MeshBuilder b, float x, float facadeZ, float width, float height)
        {
            const float depth = 0.34f;
            float z = facadeZ + depth * 0.5f;
            var metal = new Color32(70, 77, 78, 255);
            b.AddBox(new Vector3(x, 0.09f, z), new Vector3(width, 0.10f, depth + 0.13f), ConcreteLight, ConcreteLight);
            b.AddBox(new Vector3(x, height, z), new Vector3(width + 0.10f, 0.075f, depth + 0.09f), metal, metal);
            b.AddBox(new Vector3(x - width * 0.39f, height * 0.5f, facadeZ + depth),
                new Vector3(0.05f, height, 0.05f), metal, metal);
            b.AddBox(new Vector3(x, height * 0.48f, facadeZ + 0.028f),
                new Vector3(width * 0.47f, height * 0.83f, 0.06f), DoorWood, DoorWood);
        }

        private static void AddRoofPlant(MeshBuilder b, Vector3 foot, Color32 metal)
        {
            b.AddBox(foot + Vector3.up * 0.14f, new Vector3(0.84f, 0.28f, 0.58f), metal, ConcreteLight);
            for (int i = -1; i <= 1; i += 2)
                b.AddCylinder(foot + new Vector3(i * 0.19f, 0.28f, 0), 0.14f, 0.14f, 0.04f, 8,
                    metal, true, Darken(metal, 0.62f));
        }

        private static Color32 PickSignColor(ref CellRng rng) =>
            SignPalette[rng.Range(0, SignPalette.Length)];

        private static Color32 PickFlowerColor(ref CellRng rng) =>
            FlowerPalette[rng.Range(0, FlowerPalette.Length)];

        internal static Color32 PickFlowerColor(int index) =>
            FlowerPalette[((index % FlowerPalette.Length) + FlowerPalette.Length) % FlowerPalette.Length];

        internal static void AddSlopedAwning(MeshBuilder b, Vector3 wallHinge, float width, float proj, float drop,
            Color32 topColor, Color32 trimColor)
        {
            float hx = width * 0.5f;
            float x0 = wallHinge.x - hx;
            float x1 = wallHinge.x + hx;
            float yTop = wallHinge.y;
            float yEdge = wallHinge.y - drop;
            float z0 = wallHinge.z;
            float z1 = wallHinge.z + proj;

            b.AddQuad(new Vector3(x0, yEdge, z1), new Vector3(x1, yEdge, z1),
                new Vector3(x1, yTop, z0), new Vector3(x0, yTop, z0),
                new Vector3(0f, 1f, 0.6f), topColor, BuildingSurface.Roof);
            b.AddQuad(new Vector3(x0, yEdge - 0.06f, z1), new Vector3(x1, yEdge - 0.06f, z1),
                new Vector3(x1, yEdge, z1), new Vector3(x0, yEdge, z1),
                Vector3.forward, trimColor);
            b.AddTriangle(new Vector3(x0, yEdge, z0), new Vector3(x0, yEdge, z1),
                new Vector3(x0, yTop, z0), Vector3.left, trimColor);
            b.AddTriangle(new Vector3(x1, yEdge, z1), new Vector3(x1, yEdge, z0),
                new Vector3(x1, yTop, z0), Vector3.right, trimColor);
        }

        internal static void AddWallAcUnit(MeshBuilder b, Vector3 boxCenter, Vector3 boxSize, int sideIndex,
            float u, float y, Color32 bodyColor)
        {
            const float acW = 0.28f;
            const float acH = 0.20f;
            const float acD = 0.13f;
            float hx = boxSize.x * 0.5f;
            float hz = boxSize.z * 0.5f;
            Vector3 center;
            Vector3 size;
            switch (sideIndex)
            {
                case 0:
                    center = new Vector3(boxCenter.x + u, y, boxCenter.z + hz + acD * 0.5f);
                    size = new Vector3(acW, acH, acD);
                    break;
                case 1:
                    center = new Vector3(boxCenter.x + u, y, boxCenter.z - hz - acD * 0.5f);
                    size = new Vector3(acW, acH, acD);
                    break;
                case 2:
                    center = new Vector3(boxCenter.x + hx + acD * 0.5f, y, boxCenter.z + u);
                    size = new Vector3(acD, acH, acW);
                    break;
                default:
                    center = new Vector3(boxCenter.x - hx - acD * 0.5f, y, boxCenter.z + u);
                    size = new Vector3(acD, acH, acW);
                    break;
            }

            b.AddBox(center, size, bodyColor, Darken(bodyColor, 0.88f), wallSurface: BuildingSurface.Panel);
            b.AddFacadeRect(center, size, sideIndex, -0.09f, 0.09f, y - 0.06f, y + 0.06f, AcGrille);
        }

        internal static void AddFlowerBox(MeshBuilder b, Vector3 center, float width, Color32 bloomColor, bool lush = false)
        {
            b.AddBox(center, new Vector3(width, 0.13f, 0.20f), TerracottaPot, FoliageGreen,
                wallSurface: BuildingSurface.Masonry);
            if (lush)
                b.AddBox(center + new Vector3(0f, 0.095f, 0f), new Vector3(width * 0.78f, 0.09f, 0.14f),
                    FoliageGreen, bloomColor);
        }

        internal static void AddShopSignboard(MeshBuilder b, Vector3 boxCenter, Vector3 boxSize, int sideIndex,
            float u0, float u1, float y0, float y1, Color32 signColor, Color32 trimColor)
        {
            b.AddFacadeRect(boxCenter, boxSize, sideIndex, u0, u1, y0, y1, signColor, BuildingSurface.Panel);
            float padU = (u1 - u0) * 0.14f;
            float padY = (y1 - y0) * 0.28f;
            b.AddFacadeRect(boxCenter, boxSize + new Vector3(0.012f, 0f, 0.012f), sideIndex,
                u0 + padU, u1 - padU, y0 + padY, y1 - padY, trimColor, BuildingSurface.Panel);
        }

        internal static void AddBladeSign(MeshBuilder b, Vector3 center, float height, float proj,
            Color32 signColor, Color32 trimColor)
        {
            b.AddBox(center, new Vector3(0.065f, height, proj), signColor, trimColor, wallSurface: BuildingSurface.Panel);
        }

        internal static void AddCompactBalcony(MeshBuilder b, Vector3 center, float width, float depth,
            Color32 wallOrRail, bool solidParapet)
        {
            if (solidParapet)
            {
                b.AddBox(center, new Vector3(width, 0.28f, depth), wallOrRail, ConcreteLight,
                    wallSurface: BuildingSurface.Masonry);
                return;
            }
            b.AddBox(center, new Vector3(width, 0.066f, depth), ConcreteLight, ConcreteLight);
            b.AddBox(center + new Vector3(0f, 0.14f, depth * 0.5f - 0.02f),
                new Vector3(width, 0.22f, 0.04f), wallOrRail, wallOrRail);
        }

        internal static void AddRooftopWaterTank(MeshBuilder b, Vector3 roofPos, float scale = 1f)
        {
            b.AddCylinder(roofPos, 0.19f * scale, 0.19f * scale, 0.44f * scale, 6,
                TankSteel, true, TankCapBlue);
        }

        internal static void AddSolarPanel(MeshBuilder b, Vector3 basePos, float width, float depth, float rise,
            bool pitchedMount = false)
        {
            float hx = width * 0.5f;
            float hz = depth * 0.5f;
            float x0 = basePos.x - hx;
            float x1 = basePos.x + hx;
            float zFront = basePos.z + hz;
            float zBack = basePos.z - hz;
            float yLow = basePos.y + 0.02f;
            float yHigh = basePos.y + 0.02f + rise;

            b.AddQuad(new Vector3(x0, yLow, zFront), new Vector3(x1, yLow, zFront),
                new Vector3(x1, yHigh, zBack), new Vector3(x0, yHigh, zBack),
                new Vector3(0f, 1f, 0.4f), SolarBlue, BuildingSurface.Panel);

            if (pitchedMount)
            {
                b.AddQuad(new Vector3(x0, yLow - 0.02f, zFront), new Vector3(x0, yLow, zFront),
                    new Vector3(x0, yHigh, zBack), new Vector3(x0, yHigh - 0.02f, zBack),
                    Vector3.left, SolarFrame, BuildingSurface.Panel);
                b.AddQuad(new Vector3(x1, yLow, zFront), new Vector3(x1, yLow - 0.02f, zFront),
                    new Vector3(x1, yHigh - 0.02f, zBack), new Vector3(x1, yHigh, zBack),
                    Vector3.right, SolarFrame, BuildingSurface.Panel);
            }
            else
            {
                b.AddQuad(new Vector3(x0, basePos.y, zFront), new Vector3(x1, basePos.y, zFront),
                    new Vector3(x1, yLow, zFront), new Vector3(x0, yLow, zFront),
                    Vector3.forward, SolarFrame, BuildingSurface.Panel);
                b.AddTriangle(new Vector3(x0, basePos.y, zFront), new Vector3(x0, yHigh, zBack),
                    new Vector3(x0, basePos.y, zBack), Vector3.left, SolarFrame);
                b.AddTriangle(new Vector3(x1, basePos.y, zBack), new Vector3(x1, yHigh, zBack),
                    new Vector3(x1, basePos.y, zFront), Vector3.right, SolarFrame);
            }
        }

        private static Color32 Darken(Color32 c, float factor) =>
            new Color32((byte)(c.r * factor), (byte)(c.g * factor), (byte)(c.b * factor), c.a);
    }
}
