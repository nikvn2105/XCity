using UnityEngine;

namespace XCity
{
    internal enum ZonedIndustrialStyle
    {
        LogisticsHub, SawtoothPlant, ChemicalTankFarm, BulkSilosMill, HeavyFoundry, CleanTechFab,
        TimberWorkshop, ColdStore, ContainerYard, Printworks
    }

    // Each style describes the same structural blocks for all LODs. Only facade
    // panels and small fixtures are omitted at distance.
    internal static partial class BuildingStyleCatalog
    {
        private readonly struct Palette
        {
            internal readonly Color32 Wall, Roof, Glass;
            internal Palette(uint wall, uint roof, uint glass)
            {
                Wall = Color(wall);
                Roof = Color(roof);
                Glass = Color(glass);
            }
        }

        private static readonly Palette[] Houses =
        {
            new Palette(0xcabfa6, 0x885b51, 0x526869), new Palette(0xc6c7b3, 0x696d6a, 0x566c74),
            new Palette(0xb6c5bc, 0x626d71, 0x50687b), new Palette(0xcdb598, 0x766d5f, 0x616d67),
            new Palette(0xb1b6a9, 0x775e56, 0x58697e), new Palette(0xc4ad97, 0x936c58, 0x596e68)
        };
        private static readonly Palette[] Apartments =
        {
            new Palette(0xbe9e87, 0x775a50, 0x586d76), new Palette(0xb5bda9, 0x6c746c, 0x4e6571),
            new Palette(0xc5b7a3, 0x82756e, 0x61777e), new Palette(0xa6b4b7, 0x5b6d7b, 0x4d6978),
            new Palette(0xc3aa97, 0x806359, 0x557377)
        };
        private static readonly Palette[] Towers =
        {
            new Palette(0xb8bcb6, 0x77847e, 0x53717c), new Palette(0xb7aa9b, 0x776b62, 0x5c7180),
            new Palette(0xa5b4b5, 0x5d7277, 0x54788a), new Palette(0xc9b9aa, 0x8b7767, 0x607986),
            new Palette(0xb5b5a3, 0x787966, 0x526c72)
        };
        private static readonly Palette[] Shops =
        {
            new Palette(0xc2ae98, 0x84695b, 0x546d75), new Palette(0xbca891, 0x7d654f, 0x557374),
            new Palette(0xb6bdb5, 0x667570, 0x5a7880), new Palette(0xc7bba5, 0x827366, 0x5c6e79),
            new Palette(0xabbdba, 0x647c7b, 0x4c717b)
        };
        private static readonly Palette[] Offices =
        {
            new Palette(0x839ea6, 0x65777d, 0x557b8a), new Palette(0xb8a99b, 0x766e66, 0x527484),
            new Palette(0xbab6a4, 0x796b60, 0x587280), new Palette(0x9bacb0, 0x5b7177, 0x446c7a),
            new Palette(0xa8bcb6, 0x637970, 0x52777e)
        };
        private static readonly Palette[] HighOffices =
        {
            new Palette(0x869da9, 0x556b78, 0x4c7588), new Palette(0xbbafa7, 0x6e6663, 0x536f80),
            new Palette(0xbdb4a4, 0x817569, 0x58747c), new Palette(0x9cb0b5, 0x536b75, 0x477183),
            new Palette(0xaeb5a7, 0x6c7569, 0x557278)
        };
        private static readonly Palette[] Industry =
        {
            new Palette(0x9da9ab, 0x58646a, 0x435761), new Palette(0xa89484, 0x696c6d, 0x4f636b),
            new Palette(0xabb3a4, 0x6e7770, 0x4f646b), new Palette(0xb9afa0, 0x817972, 0x55666a),
            new Palette(0x9b7e71, 0x595d61, 0x495766), new Palette(0x9baeb1, 0x5f757a, 0x4f7582),
            new Palette(0xa98c6f, 0x705f54, 0x536563), new Palette(0xaebbc0, 0x6f8a97, 0x4f7284),
            new Palette(0x9d7767, 0x646e72, 0x526773), new Palette(0xa69da5, 0x6f6472, 0x546778)
        };

        private static Color32 Color(uint rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        internal static void Build(MeshBuilder mesh, CityCell cell, Density density, int style, bool detailed)
        {
            int tier = (int)density;
            float height = Mathf.Max(1.5f, cell.Height);
            if (cell.Type == CellType.Industrial)
                BuildIndustry(mesh, (ZonedIndustrialStyle)style, height, detailed);
            else if (cell.Type == CellType.Residential)
            {
                var p = tier == 0 ? Houses[style] : tier == 1 ? Apartments[style] : Towers[style];
                var lot = new Lot(mesh, p, detailed, Color(0x8e9c78));
                if (tier == 0) Homes(lot, style, height);
                else if (tier == 1) MidRiseHousing(lot, style, height);
                else HousingTower(lot, style, height);
            }
            else
            {
                var p = tier == 0 ? Shops[style] : tier == 1 ? Offices[style] : HighOffices[style];
                var lot = new Lot(mesh, p, detailed, Color(0xa4a19a));
                if (tier == 0) Retail(lot, style, height * .72f);
                else Business(lot, style, height, tier);
            }
        }

        private static void Homes(Lot l, int style, float h)
        {
            switch (style)
            {
                case 0: // Tall pitched roof and return wing.
                    l.Hall(-.24f, -.19f, 2.1f, 2.2f, h * .60f, h * .34f, 2, hip: true);
                    l.Block(.95f, -.50f, .78f, 1.45f, 0, h * .52f, 1);
                    break;
                case 1: // Flat roof with a setback room and terrace edge.
                    l.Block(0, -.2f, 2.45f, 2.18f, 0, h * .65f, 2);
                    l.Block(-.4f, -.67f, 1.30f, 1.15f, h * .65f, h * .22f, 1);
                    l.Trim(.24f, .91f, 1.72f, .10f, h * .65f, .18f);
                    break;
                case 2: // Three-floor tube house with a narrow projecting bay.
                    l.Block(-.26f, 0, 1.43f, 2.86f, 0, h * .94f, 3);
                    l.Trim(-.26f, 1.48f, 1.62f, .42f, h * .62f, .13f);
                    l.Trim(-.26f, 1.48f, 1.62f, .42f, h * .32f, .13f);
                    break;
                case 3: // Villa with a low, wide garage wing.
                    l.Hall(-.52f, -.28f, 1.90f, 2.35f, h * .68f, h * .24f, 2);
                    l.Block(.94f, .27f, 1.0f, 1.48f, 0, h * .38f, 0, door: true);
                    break;
                case 4: // Offset corner house and wraparound balcony slabs.
                    l.Block(.23f, -.24f, 2.2f, 2.22f, 0, h * .87f, 2);
                    l.Trim(.37f, .94f, 2.60f, .42f, h * .42f, .14f);
                    l.Trim(1.38f, -.22f, .40f, 1.86f, h * .42f, .14f);
                    break;
                case 5: // Long porch below a broad, shallow gable.
                    l.Hall(0, -.40f, 2.84f, 1.78f, h * .57f, h * .22f, 1);
                    l.Trim(0, .96f, 2.58f, 1.02f, h * .37f, .13f);
                    l.Posts(.94f, 1.28f, h * .37f);
                    break;
            }
        }

        private static void MidRiseHousing(Lot l, int style, float h)
        {
            switch (style)
            {
                case 0: // Individual roof lines for a terrace of three houses.
                    for (int i = -1; i <= 1; i++)
                        l.Hall(i * 1.05f, -.13f, 1.0f, 2.45f, (i == 0 ? .86f : .74f) * h, .34f, 3);
                    break;
                case 1: // Apartment with an outside stair and landings.
                    l.Block(-.33f, -.38f, 2.34f, 2.55f, 0, h * .91f, 4);
                    l.Trim(1.16f, -.32f, .53f, 2.27f, h * .46f, .14f);
                    l.Stairs(1.18f, h * .46f);
                    break;
                case 2:
                    l.Block(0, -.42f, 3.05f, 1.85f, 0, h * .86f, 4);
                    l.Block(-1.02f, .94f, 1.0f, .85f, 0, h * .66f, 3);
                    l.Block(1.02f, .94f, 1.0f, .85f, 0, h * .66f, 3);
                    break;
                case 3:
                    l.Block(.34f, -.22f, 2.36f, 2.64f, 0, h, 4);
                    l.Trim(-.95f, -.03f, .85f, 1.68f, h * .27f, .12f);
                    l.Trim(-.95f, -.03f, .85f, 1.68f, h * .53f, .12f);
                    l.Trim(-.95f, -.03f, .85f, 1.68f, h * .77f, .12f);
                    break;
                case 4:
                    l.Block(0, -.18f, 2.92f, 2.66f, 0, h * .56f, 2);
                    l.Hall(-.52f, -.30f, 1.65f, 2.13f, h * .84f, h * .14f, 2, h * .56f);
                    break;
            }
        }

        private static void HousingTower(Lot l, int style, float h)
        {
            switch (style)
            {
                case 0: // Square tower.
                    l.Block(0, 0, 2.58f, 2.58f, 0, h * .92f, 7);
                    l.Trim(0, 0, 2.74f, 2.74f, h * .92f, .20f);
                    break;
                case 1: // L plan.
                    l.Block(-.60f, -.19f, 1.57f, 2.75f, 0, h, 7);
                    l.Block(.73f, -.78f, 1.09f, 1.56f, 0, h * .83f, 6);
                    break;
                case 2: // Alternating setbacks.
                    l.Block(0, .11f, 3.02f, 2.74f, 0, h * .44f, 3);
                    l.Block(-.28f, -.10f, 2.22f, 2.07f, h * .44f, h * .30f, 2);
                    l.Block(-.49f, -.40f, 1.48f, 1.47f, h * .74f, h * .25f, 2);
                    break;
                case 3: // Two towers sharing a short plinth.
                    l.Block(0, 0, 3.26f, 2.58f, 0, h * .19f, 1);
                    l.Block(-.82f, -.16f, 1.13f, 2.04f, h * .19f, h * .81f, 6);
                    l.Hall(.75f, .06f, 1.17f, 2.08f, h * .78f, h * .10f, 4, h * .19f);
                    break;
                case 4: // Slender roof lantern above a gabled crown.
                    l.Hall(0, -.20f, 2.21f, 2.82f, h * .85f, h * .13f, 6);
                    l.Trim(0, -.40f, .75f, .86f, h * .92f, h * .12f);
                    break;
            }
        }

        private static void Retail(Lot l, int style, float h)
        {
            switch (style)
            {
                case 0:
                    l.Hall(0, -.52f, 2.86f, 1.86f, h * .78f, .32f, 2);
                    l.Awning(0, .44f, 2.72f, h * .34f, .79f);
                    break;
                case 1: // Cafe with a wing and outdoor tables.
                    l.Block(-.38f, -.44f, 2.0f, 1.92f, 0, h * .82f, 2);
                    l.Trim(.76f, -.74f, .75f, 1.45f, h * .40f, .23f);
                    l.Tables();
                    break;
                case 2:
                    l.Block(0, -.60f, 3.0f, 1.84f, 0, h * .62f, 1);
                    l.Trim(0, .34f, 3.18f, .56f, h * .61f, .21f);
                    l.StoreSign(0, .65f, 2.62f, h * .57f);
                    break;
                case 3:
                    l.Block(-.50f, -.05f, 1.67f, 2.71f, 0, h, 3);
                    l.Trim(.62f, .98f, .81f, .30f, 0, h * .52f);
                    l.StoreSign(-.50f, 1.31f, 1.55f, h * .71f);
                    break;
                case 4:
                    l.Hall(-.64f, -.28f, 1.60f, 2.25f, h * .62f, .28f, 1);
                    l.Hall(.64f, -.25f, .90f, 1.94f, h * .70f, .28f, 2);
                    l.Awning(-.28f, .87f, 2.49f, h * .34f, .56f);
                    break;
            }
        }

        private static void Business(Lot l, int style, float h, int tier)
        {
            switch (style)
            {
                case 0: // Glazed office bar with a stepped service crown.
                    l.Block(0, -.12f, tier == 2 ? 2.19f : 3.02f, 2.39f, 0, h * .91f, 6, glazed: true);
                    l.Trim(-.44f, -.60f, .92f, 1.02f, h * .91f, .32f);
                    break;
                case 1: // Wide retail podium below the back-set tower.
                    l.Block(0, .12f, 3.25f, 2.74f, 0, h * .28f, 2);
                    l.Block(.34f, -.39f, 1.93f, 1.62f, h * .28f, h * .70f, 5, glazed: true);
                    l.StoreSign(0, 1.51f, 2.46f, h * .20f);
                    break;
                case 2: // Hotel with a drop-off canopy and two wings.
                    l.Block(-.62f, -.32f, 1.68f, 2.52f, 0, h * .91f, 6);
                    l.Block(.69f, -.54f, .94f, 1.98f, 0, h * .70f, 4);
                    l.Trim(-.58f, 1.12f, 1.58f, .96f, h * .19f, .15f);
                    break;
                case 3:
                    l.Block(.52f, -.47f, 1.73f, 1.90f, 0, h * .96f, 6, glazed: true);
                    l.Block(-.79f, -.54f, .83f, 1.67f, 0, h * .80f, 5);
                    l.Block(0, 0, 2.88f, .96f, h * .36f, h * .19f, 1, glazed: true);
                    break;
                case 4:
                    l.Block(0, -.03f, 3.12f, 2.66f, 0, h * .43f, 3);
                    l.Block(0, -.40f, 2.43f, 1.95f, h * .43f, h * .30f, 2, glazed: true);
                    l.Hall(.28f, -.55f, 1.53f, 1.53f, h * .92f, h * .09f, 1, h * .73f);
                    break;
            }
        }

        private static void BuildIndustry(MeshBuilder mesh, ZonedIndustrialStyle style, float h, bool detailed)
        {
            var l = new Lot(mesh, Industry[(int)style], detailed, Color(0x777a79));
            switch (style)
            {
                case ZonedIndustrialStyle.LogisticsHub:
                    l.Block(0, -.59f, 3.18f, 2.09f, 0, h * .76f, 1);
                    l.Trim(0, .57f, 3.32f, .67f, h * .55f, .15f);
                    l.Shutters(3, .49f);
                    break;
                case ZonedIndustrialStyle.SawtoothPlant:
                    l.Block(0, -.19f, 3.02f, 2.74f, 0, h * .68f, 2);
                    for (int i = -1; i <= 1; i++)
                        l.ShedRoof(i * .91f, -.19f, .91f, 2.74f, h * .68f, h * .27f);
                    break;
                case ZonedIndustrialStyle.ChemicalTankFarm:
                    l.Tank(-.89f, -.53f, .63f, h * .60f);
                    l.Tank(.56f, -.83f, .71f, h * .72f);
                    l.Block(.57f, .61f, 1.34f, 1.11f, 0, h * .37f, 1);
                    l.Trim(-1.37f, 1.13f, .23f, .23f, 0, h * 1.10f);
                    break;
                case ZonedIndustrialStyle.BulkSilosMill:
                    l.Tank(-.78f, -.79f, .59f, h * .97f);
                    l.Tank(.74f, -.79f, .55f, h * 1.05f);
                    l.Block(0, .61f, 2.83f, 1.20f, 0, h * .48f, 1);
                    l.Trim(0, -.80f, 1.17f, .32f, h * .79f, .19f);
                    break;
                case ZonedIndustrialStyle.HeavyFoundry:
                    l.Hall(-.40f, -.20f, 2.23f, 2.71f, h * .76f, h * .16f, 2);
                    l.Block(1.08f, .28f, .74f, 1.84f, 0, h * .49f, 1, door: true);
                    l.Trim(1.25f, -1.17f, .34f, .34f, 0, h * 1.31f);
                    break;
                case ZonedIndustrialStyle.CleanTechFab:
                    l.Block(0, -.46f, 3.12f, 2.33f, 0, h * .80f, 2, glazed: true);
                    l.Trim(-.40f, -.81f, 1.33f, 1.01f, h * .80f, .30f);
                    l.Trim(.65f, .88f, 1.65f, .61f, h * .40f, .15f);
                    break;
                case ZonedIndustrialStyle.TimberWorkshop:
                    l.Hall(-.64f, -.35f, 1.65f, 2.50f, h * .57f, h * .30f, 1);
                    l.Trim(.73f, -.64f, 1.04f, 1.91f, h * .45f, .14f);
                    l.Posts(.92f, .28f, h * .45f);
                    l.Timber();
                    break;
                case ZonedIndustrialStyle.ColdStore:
                    l.Block(0, -.48f, 3.12f, 2.21f, 0, h * .85f, 0);
                    l.Trim(0, .76f, 3.0f, .54f, h * .48f, .16f);
                    l.Trim(.55f, -.59f, 1.11f, .84f, h * .85f, .33f);
                    l.Shutters(2, .64f);
                    break;
                case ZonedIndustrialStyle.ContainerYard:
                    l.Container(-.95f, -.38f, 0, .82f, 2.30f, Color(0x657c83));
                    l.Container(-.95f, -.38f, .49f, .82f, 2.30f, Color(0xa17661));
                    l.Container(.16f, -.56f, 0, .78f, 1.95f, Color(0x84856c));
                    l.Container(1.19f, -.80f, 0, .67f, 1.60f, Color(0x748590));
                    l.Block(1.02f, .90f, .79f, .87f, 0, .85f, 1);
                    break;
                case ZonedIndustrialStyle.Printworks:
                    l.Block(-.38f, -.46f, 2.28f, 2.26f, 0, h * .72f, 2);
                    l.Hall(.99f, -.10f, .86f, 2.40f, h * .52f, h * .18f, 1);
                    l.Trim(-.89f, -.39f, .63f, .81f, h * .72f, .38f);
                    l.StoreSign(-.38f, .69f, 1.44f, h * .61f);
                    break;
            }
        }

        internal static bool TryIndustrialPlume(int style, float height, out Vector3 offset)
        {
            float h = Mathf.Max(1.5f, height);
            switch ((ZonedIndustrialStyle)style)
            {
                case ZonedIndustrialStyle.HeavyFoundry:
                    offset = new Vector3(1.25f, .04f + h * 1.31f, -1.17f);
                    return true;
                case ZonedIndustrialStyle.ChemicalTankFarm:
                    offset = new Vector3(-1.37f, .04f + h * 1.10f, 1.13f);
                    return true;
                default:
                    offset = default;
                    return false;
            }
        }

        private readonly struct Lot
        {
            private const float Slab = .04f;
            private readonly MeshBuilder _mesh;
            private readonly Palette _p;
            private readonly bool _detailed;

            internal Lot(MeshBuilder mesh, Palette palette, bool detailed, Color32 pad)
            {
                _mesh = mesh;
                _p = palette;
                _detailed = detailed;
                _mesh.AddFlatQuad(-1.85f, -1.85f, 1.85f, 1.85f, Slab, pad);
            }

            internal void Block(float x, float z, float w, float d, float y, float h, int floors,
                bool glazed = false, bool door = false)
            {
                var center = new Vector3(x, Slab + y + h * .5f, z);
                var size = new Vector3(w, h, d);
                if (!_detailed)
                {
                    _mesh.AddSimpleBox(center, size, _p.Wall, _p.Roof);
                    return;
                }

                _mesh.AddBox(center, size, _p.Wall, _p.Roof, bottom: false,
                    wallSurface: BuildingSurface.Masonry, topSurface: BuildingSurface.Roof);
                if (door)
                    _mesh.AddFacadeRect(center, size, 0, -w * .38f, w * .38f,
                        Slab + y + .035f, Slab + y + h * .76f, _p.Roof);
                if (floors == 0) return;
                float floorHeight = h / floors;
                for (int side = 0; side < 4; side++)
                {
                    float span = side < 2 ? w : d;
                    int bays = span < 1.3f ? 1 : span > 2.3f ? 3 : 2;
                    float bayWidth = span / bays, inset = bayWidth * (glazed ? .09f : .20f);
                    for (int floor = 0; floor < floors; floor++)
                    for (int bay = 0; bay < bays; bay++)
                    {
                        float left = -span * .5f + bay * bayWidth;
                        float baseY = Slab + y + floor * floorHeight;
                        _mesh.AddFacadeRect(center, size, side, left + inset, left + bayWidth - inset,
                            baseY + floorHeight * (glazed ? .15f : .30f), baseY + floorHeight * .81f,
                            _p.Glass, BuildingSurface.Glazing);
                    }
                }
            }

            internal void Hall(float x, float z, float w, float d, float top, float roof, int floors, float bottom = 0f,
                bool hip = false)
            {
                Block(x, z, w, d, bottom, top - bottom, floors);
                if (!hip)
                {
                    _mesh.AddGableRoof(new Vector3(x, Slab + top, z), w, d, roof, .07f, _p.Roof, _p.Wall);
                    return;
                }

                float y = Slab + top, halfW = w * .5f + .07f, halfD = d * .5f + .07f;
                var a = new Vector3(x - halfW, y, z + halfD);
                var b = new Vector3(x + halfW, y, z + halfD);
                var c = new Vector3(x + halfW, y, z - halfD);
                var d0 = new Vector3(x - halfW, y, z - halfD);
                var left = new Vector3(x - w * .19f, y + roof, z);
                var right = new Vector3(x + w * .19f, y + roof, z);
                _mesh.AddQuad(a, b, right, left, new Vector3(0, 1, 1), _p.Roof, BuildingSurface.Roof);
                _mesh.AddQuad(c, d0, left, right, new Vector3(0, 1, -1), _p.Roof, BuildingSurface.Roof);
                _mesh.AddTriangle(b, c, right, new Vector3(1, 1, 0), _p.Roof, BuildingSurface.Roof);
                _mesh.AddTriangle(d0, a, left, new Vector3(-1, 1, 0), _p.Roof, BuildingSurface.Roof);
            }

            internal void Trim(float x, float z, float w, float d, float y, float h) =>
                _mesh.AddSimpleBox(new Vector3(x, Slab + y + h * .5f, z), new Vector3(w, h, d), _p.Roof, _p.Roof);

            internal void Posts(float halfSpan, float z, float h)
            {
                if (!_detailed) return;
                Trim(-halfSpan, z, .10f, .10f, 0, h);
                Trim(halfSpan, z, .10f, .10f, 0, h);
            }

            internal void Stairs(float x, float height)
            {
                if (!_detailed) return;
                for (int i = 0; i < 7; i++)
                    Trim(x, .72f - i * .27f, .43f, .29f, height * i / 7f, .085f);
            }

            internal void Awning(float x, float z, float w, float y, float depth)
            {
                float left = x - w * .5f, right = x + w * .5f;
                var a = new Vector3(left, Slab + y, z);
                var b = new Vector3(right, Slab + y, z);
                var c = new Vector3(right, Slab + y - .18f, z + depth);
                var d = new Vector3(left, Slab + y - .18f, z + depth);
                _mesh.AddQuad(a, b, c, d, Vector3.up, _p.Roof);
                _mesh.AddQuad(d, c, b, a, Vector3.down, _p.Roof);
            }

            internal void Tables()
            {
                if (!_detailed) return;
                for (int i = 0; i < 2; i++)
                {
                    float x = -.89f + 1.35f * i;
                    Trim(x, 1.19f, .09f, .09f, 0, .26f);
                    Trim(x, 1.19f, .49f, .43f, .26f, .07f);
                    Trim(x + .34f, 1.19f, .17f, .24f, 0, .17f);
                }
            }

            internal void StoreSign(float x, float z, float width, float y)
            {
                Trim(x, z, width, .12f, y, .38f);
                if (!_detailed) return;
                for (int i = -2; i <= 2; i++)
                    _mesh.AddBox(new Vector3(x + i * width * .14f, Slab + y + .19f, z + .065f),
                        new Vector3(width * .095f, i % 2 == 0 ? .16f : .12f, .018f), _p.Wall, _p.Wall);
            }

            internal void ShedRoof(float x, float z, float width, float depth, float y, float rise)
            {
                float a = x - width * .5f, b = x + width * .5f;
                float near = z + depth * .5f, far = z - depth * .5f;
                y += Slab;
                var lowFront = new Vector3(a, y, near);
                var lowBack = new Vector3(a, y, far);
                var highFront = new Vector3(b, y + rise, near);
                var highBack = new Vector3(b, y + rise, far);
                var baseFront = new Vector3(b, y, near);
                var baseBack = new Vector3(b, y, far);
                _mesh.AddQuad(lowFront, highFront, highBack, lowBack, Vector3.up, _p.Roof, BuildingSurface.Roof);
                _mesh.AddQuad(highFront, baseFront, baseBack, highBack, Vector3.right, _p.Glass, BuildingSurface.Glazing);
                _mesh.AddTriangle(lowFront, baseFront, highFront, Vector3.forward, _p.Wall);
                _mesh.AddTriangle(lowBack, highBack, baseBack, Vector3.back, _p.Wall);
            }

            internal void Tank(float x, float z, float radius, float height)
            {
                // Same low-sided profile at every LOD. Reservoirs remain distinct from box-shaped plants.
                _mesh.AddCylinder(new Vector3(x, Slab, z), radius, radius * .85f, height, 6, _p.Wall, true, _p.Roof);
            }

            internal void Shutters(int count, float z)
            {
                if (!_detailed) return;
                for (int i = 0; i < count; i++)
                {
                    float x = (i - (count - 1) * .5f) * 1.02f;
                    _mesh.AddSimpleBox(new Vector3(x, .47f, z), new Vector3(.78f, .82f, .06f), _p.Glass, _p.Roof);
                    for (int line = 0; line < 4; line++)
                        _mesh.AddSimpleBox(new Vector3(x, .20f + line * .16f, z + .035f),
                            new Vector3(.74f, .022f, .016f), _p.Wall, _p.Wall);
                }
            }

            internal void Timber()
            {
                if (!_detailed) return;
                for (int i = 0; i < 4; i++)
                    _mesh.AddSimpleBox(new Vector3(.69f, .11f + i * .11f, .62f),
                        new Vector3(.93f, .10f, 1.18f), i % 2 == 0 ? _p.Wall : _p.Roof, _p.Wall);
            }

            internal void Container(float x, float z, float y, float w, float d, Color32 color)
            {
                _mesh.AddSimpleBox(new Vector3(x, Slab + y + .24f, z), new Vector3(w, .48f, d), color, color);
                if (!_detailed) return;
                for (int i = 0; i < 5; i++)
                {
                    float ribZ = z - d * .36f + i * d * .18f;
                    _mesh.AddSimpleBox(new Vector3(x + w * .5f, Slab + y + .24f, ribZ),
                        new Vector3(.035f, .43f, .035f), _p.Roof, color);
                }
            }
        }
    }
}
