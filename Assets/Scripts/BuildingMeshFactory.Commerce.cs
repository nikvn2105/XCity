using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        internal static void BuildTradingHall(MeshBuilder b, in BuildingEntity lot, bool full)
        {
            bool night = lot.Model == BuildingModel.NightMarket;
            bool permanent = lot.Level >= 2, finished = lot.Level >= 3;
            float x = lot.Width * .46f, z = lot.Depth * .43f;
            float eave = 4.4f;
            float rise = 1.35f;
            var steel = new Color32(53, 88, 87, 255);
            var canvas = new Color32(227, 168, 71, 255);
            var red = new Color32(176, 62, 46, 255);
            var tile = night ? new Color32(62, 80, 112, 255) : new Color32(167, 80, 57, 255);
            var light = night || finished ? new Color32(255, 163, 68, 0) : LandmarkCream;
            var roof = permanent ? tile : night ? red : canvas;
            b.AddFlatQuad(-x, -z * 1.12f, x, lot.Depth * .5f, .055f, finished ? LandmarkGranite : LandmarkCream);

            // The night market has an open pedestrian spine between two covered rows.
            int style = lot.Style;
            if (night)
            {
                Canopy(-x * .6f, x * .4f, roof);
                Canopy(x * .6f, x * .4f, permanent ? steel : canvas);
            }
            else Canopy(0, x, roof);

            int bays = Mathf.Max(2, Mathf.RoundToInt(z * 2 / (permanent ? 4f : 6f)));
            float pitch = z * 1.84f / bays;
            float post = permanent ? .23f : .15f;
            for (int side = -1; side <= 1; side += 2)
            {
                float cx = side * x * .6f;
                float width = x * .54f;
                if (!full)
                {
                    b.AddSimpleBox(new Vector3(cx, eave * .5f, 0), new Vector3(width, eave - .14f, z * 1.78f),
                        side < 0 ? red : canvas, steel);
                    continue;
                }

                for (int i = 0; i <= bays; i++)
                {
                    float at = pitch * (i - bays * .5f);
                    Column(side * x * .91f, at);
                    if (night) Column(side * x * .26f, at);
                }
                if (finished)
                {
                    float edge = side * x * .98f;
                    b.AddFlatQuad(edge - .045f, -z, edge + .045f, z, .065f, steel);
                    float lane = side * x * .18f;
                    b.AddFlatQuad(lane - .06f, -z, lane + .06f, z, .066f, canvas);
                }
                for (int i = 0; i < bays; i++)
                {
                    float at = pitch * (i + .5f - bays * .5f);
                    var cloth = (i + (side > 0 ? 1 : 0)) % 2 == 0 ? red : canvas;
                    float length = pitch * .68f;
                    b.AddBox(new Vector3(cx, .48f, at), new Vector3(width, .85f, length),
                        permanent ? steel : LandmarkBronze, LandmarkCream);
                    for (int bin = -1; bin <= 1; bin++)
                    {
                        var produce = bin == 0 ? new Color32(115, 154, 71, 255) : bin < 0 ? red : canvas;
                        b.AddSimpleBox(new Vector3(cx + bin * width * .3f, 1.01f, at),
                            new Vector3(width * .27f, .21f, length * .73f), LandmarkBronze, produce);
                    }
                    if (permanent)
                    {
                        float y = eave - 1.45f;
                        b.AddBox(new Vector3(cx, y, at), new Vector3(width * 1.15f, .13f, pitch * .9f),
                            cloth, cloth, bottom: true);
                        for (int end = -1; end <= 1; end += 2)
                            b.AddSimpleBox(new Vector3(cx + end * width * .46f, (y + .905f) * .5f, at),
                                new Vector3(.065f, y - .905f, .065f), steel, steel);
                    }
                    if (night || finished)
                    {
                        float lampX = side * x * .95f;
                        float drop = .86f;
                        b.AddCylinder(new Vector3(lampX, eave - .14f - drop, at),
                            .14f, .18f, drop, 6, light, true, red);
                    }
                }
                if (permanent)
                {
                    // Slats shade the loading end while leaving a high ventilation gap.
                    for (int i = 0; i < 3; i++)
                        b.AddSimpleBox(new Vector3(cx, eave - .36f - i * .18f, -z * .92f),
                            new Vector3(x * .66f, .095f, .09f), steel, steel);
                    float bay = side * x * .65f;
                    b.AddSimpleBox(new Vector3(bay, .19f, -z * 1.035f), new Vector3(width, .27f, .91f),
                        steel, LandmarkBronze);
                    for (int i = -1; i <= 1; i++)
                        b.AddSimpleBox(new Vector3(bay + i * .8f, .59f, -z * 1.035f),
                            new Vector3(.72f, .53f, .66f), i == 0 ? red : canvas, LandmarkBronze);
                }
            }

            void Column(float columnX, float at)
            {
                b.AddSimpleBox(new Vector3(columnX, (eave - .085f) * .5f, at),
                    new Vector3(post, eave - .195f, post), permanent ? steel : LandmarkBronze, steel);
            }

            void Canopy(float center, float half, Color32 color)
            {
                if (full)
                    b.AddBox(new Vector3(center, eave - .07f, 0), new Vector3(half * 2, .14f, z * 2),
                        steel, color, bottom: true);
                else
                    b.AddQuad(new Vector3(center - half, eave, -z), new Vector3(center + half, eave, -z),
                        new Vector3(center + half, eave, z), new Vector3(center - half, eave, z), Vector3.down, steel);
                if (style == 1)
                    AddHipRoof(b, new Vector3(center, eave, 0), half * 2, z * 2, rise, color);
                else if (style == 2)
                    b.AddGableRoof(new Vector3(center, eave, 0), half * 2, z * 2, rise, 0, color, LandmarkCream);
                else
                {
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        var edge = new Vector3(center + sign * half, eave, 0);
                        var peak = new Vector3(center, eave + rise, 0);
                        var span = Vector3.forward * z;
                        b.AddQuad(edge - span, edge + span, peak + span, peak - span, Vector3.up, color, BuildingSurface.Roof);
                        b.AddTriangle(new Vector3(center - half, eave, 0) + sign * span,
                            new Vector3(center + half, eave, 0) + sign * span, peak + sign * span,
                            Vector3.forward * sign, LandmarkCream);
                    }
                }
                float board = Mathf.Min(half * 1.1f, 5f);
                float signZ = full ? z + .13f : z;
                if (full)
                    b.AddBox(new Vector3(center, eave - .28f, z + .06f), new Vector3(board, .55f, .12f),
                        red, red, bottom: true);
                if (night && full)
                {
                    // A row of lanterns hangs from the street fascia.
                    for (int i = -2; i <= 2; i++)
                    {
                        float at = center + i * board * .19f;
                        b.AddCylinder(new Vector3(at, eave - 1.11f, z + .06f), .19f, .23f, .555f, 6,
                            i % 2 == 0 ? light : LandmarkWarmGlow, true, red);
                    }
                }
                if (full)
                    MarketSign(b, center, eave - .26f, signZ, light);
                else
                    b.AddQuad(new Vector3(center - board * .4f, eave - .39f, signZ),
                        new Vector3(center + board * .4f, eave - .39f, signZ),
                        new Vector3(center + board * .4f, eave, signZ),
                        new Vector3(center - board * .4f, eave, signZ), Vector3.forward, light);
            }
        }

        // CH?, read from the street looking down the negative Z axis.
        private static void MarketSign(MeshBuilder mesh, float x, float y, float z, Color32 ink)
        {
            Stroke(0, 0, 1, 5);
            Stroke(1, 0, 3, 1);
            Stroke(1, 4, 3, 1);
            Stroke(6, 0, 1, 5);
            Stroke(7, 2, 2, 1);
            Stroke(9, 0, 1, 5);
            Stroke(12, 0, 1, 5);
            Stroke(13, 0, 2, 1);
            Stroke(13, 4, 2, 1);
            Stroke(15, 0, 1, 5);
            Stroke(16, 4, 1, 1.5f);
            Stroke(13.5f, -1.4f, 1, 1);

            void Stroke(float column, float row, float width, float height)
            {
                const float unit = .063f;
                float left = x + (8 - column) * unit, right = left - width * unit;
                float bottom = y + (row - 2.5f) * unit, top = bottom + height * unit;
                mesh.AddQuad(new Vector3(left, bottom, z), new Vector3(right, bottom, z),
                    new Vector3(right, top, z), new Vector3(left, top, z), Vector3.forward, ink);
            }
        }

        // These shops use the catalogue frame. BuildLocalGeometry scales it to the site in metres.
        private static void AddRetailSign(MeshBuilder b, Vector3 center, Vector3 size, float x, float width,
            float bottom, float top, Color32 color)
        {
            // The glazing already projects .02 from the front. Mount the sign on its own metal tray.
            float projection = size.x > 1.4f ? .10f : .044f; // Mall lintels project .0855.
            var tray = new Vector3(center.x + x, (bottom + top) * .5f, center.z + size.z * .5f + projection * .5f);
            var box = new Vector3(width, top - bottom, projection);
            b.AddBox(tray, box, AcGrille, ConcreteLight, bottom: true);
            AddShopSignboard(b, tray, box, 0, -.5f * width, .5f * width, bottom, top, color, ConcreteLight);
        }

        private static void AddLoadingDoor(MeshBuilder b, float x, float rear, float width, float height, Color32 trim)
        {
            var center = new Vector3(x, 0, rear);
            var size = new Vector3(width, height, .025f);
            b.AddFacadeRect(center, Vector3.zero, 1, -width * .5f, width * .5f, .04f, height + .04f, AcGrille);
            for (int slat = 0; slat < 4; slat++)
            {
                float y = .10f + slat * height * .22f;
                b.AddFacadeRect(center, size, 1, -.46f * width, .46f * width, y, y + height * .18f,
                    trim, BuildingSurface.Panel);
            }
            b.AddBox(new Vector3(x, height + .14f, rear - .094f),
                new Vector3(width + .14f, .05f, .20f), trim, ConcreteLight, bottom: true);
        }

        private static void AddRetailSide(MeshBuilder b, int side, float baseX, float upperX, float floor,
            float roof, float z, float depth, Color32 trim, int variant)
        {
            const float exit = -.69f;
            var center = new Vector3(side * baseX, 0, exit);
            int face = side > 0 ? 2 : 3;
            b.AddFacadeRect(center, Vector3.zero, face, -.11f, .11f, .04f, .88f, AcGrille, BuildingSurface.Panel);
            b.AddFacadeRect(center, Vector3.right * .024f, face, -.08f, .08f, .42f, .46f, ConcreteLight);
            b.AddBox(new Vector3(side * (baseX + .072f), .92f, exit),
                new Vector3(.16f, .048f, .35f), trim, ConcreteLight, bottom: true);

            // Keep the uprights outside the window strips and under the projecting cornice.
            float height = roof - floor - .05f;
            for (int end = -1; end <= 1; end += 2)
                b.AddSimpleBox(new Vector3(side * (upperX + .016f), floor + height * .5f, z + end * depth * .38f),
                    new Vector3(.038f, height, variant == 1 ? .075f : .045f), trim, trim);
            if (variant == 2)
                b.AddBox(new Vector3(side * (upperX + .047f), floor + height * .5f, z),
                    new Vector3(.10f, .05f, depth * .67f), trim, ConcreteLight, bottom: true);
        }

        internal static void BuildOfficeBlock(MeshBuilder b, in BuildingEntity lot, bool full)
        {
            b.SetFrame(Vector3.zero, 0);
            const float ground = BuildingManagerV2.CommercialGround;
            const float pitch = BuildingManagerV2.CommercialStorey;
            float x = lot.Width * .4f, z = lot.Depth * .38f;
            bool stepped = lot.Style == 1;
            bool crown = lot.Style == 2;
            var glass = stepped ? new Color32(65, 114, 123, 255) : crown ? new Color32(74, 96, 124, 255) : LandmarkGlass;
            var fins = crown ? LandmarkBronze : stepped ? LandmarkCream : LandmarkSteel;
            b.AddFlatQuad(-x * 1.16f, -z * 1.22f, x * 1.16f, lot.Depth * .5f, .055f, LandmarkGranite);
            b.AddBox(new Vector3(0, ground * .5f, 0), new Vector3(x * 2, ground - .1f, z * 2), LandmarkRoofSlate,
                LandmarkGraniteDark, wallSurface: BuildingSurface.Glazing);
            b.AddBox(new Vector3(0, ground - .24f, 0), new Vector3(x * 2.15f, .48f, z * 2.15f),
                fins, LandmarkGranite, bottom: true);
            const float door = 3.6f;
            b.AddBox(new Vector3(0, 1.65f, z), new Vector3(door, 3.2f, .18f), glass, fins);
            b.AddBox(new Vector3(0, 3.35f, z * 1.12f), new Vector3(door * 1.6f, .26f, z * .32f),
                fins, LandmarkRoofSlate, bottom: true);
            if (full)
            {
                b.AddBox(new Vector3(0, 1.62f, z + .1f), new Vector3(.09f, 3.2f, .07f), fins, fins);
                b.AddBox(new Vector3(0, 3.2f, z * 1.18f), new Vector3(door, .08f, .12f), LandmarkWarmGlow, fins);
                for (int side = -1; side <= 1; side += 2)
                {
                    b.AddBox(new Vector3(side * x * .82f, 2.1f, 0), new Vector3(x * .28f, 4.2f, z * 2.08f),
                        LandmarkGranite, fins);
                    const int posts = 5;
                    for (int i = 0; i < posts; i++)
                    {
                        float at = (i - 2) * z * .4f;
                        b.AddBox(new Vector3(side * x, 2.06f, at),
                            new Vector3(.42f, 4f, .34f), fins, fins);
                    }
                    b.AddBox(new Vector3(side * x, .48f, 0), new Vector3(.16f, .9f, z * 1.97f), fins, fins);
                }
            }

            // Converted offices can have the same roof height as a lower-level purpose-built office.
            int floors = Mathf.Max(1, Mathf.FloorToInt((lot.Height - ground) / pitch));
            float top = ground + floors * pitch;
            int split = stepped ? (floors + 1) / 2 : floors;
            float w = x * .96f, d = z * .93f;
            Tier(ground, split, w, d);
            if (split < floors)
            {
                w *= .74f;
                d *= .78f;
                Tier(ground + split * pitch, floors - split, w, d);
            }
            float cap = lot.Height - top;
            b.AddBox(new Vector3(0, top + cap * .5f, 0),
                new Vector3(w * (crown ? 1.32f : .86f), cap, d * (crown ? 1.48f : .72f)),
                crown ? fins : LandmarkGraniteDark, LandmarkRoofSlate, topSurface: BuildingSurface.Roof);
            if (full)
            {
                b.AddBox(new Vector3(0, top + cap * .8f, 0),
                    new Vector3(w * (crown ? 1.39f : .92f), .16f, d * (crown ? 1.55f : .78f)), fins, fins);
                b.AddBox(new Vector3(0, 1.54f, -z), new Vector3(door, 3f, .24f), LandmarkGraniteDark, fins);
                b.AddBox(new Vector3(0, 3.1f, -1.07f * z), new Vector3(door * 1.16f, .21f, z * .2f),
                    fins, LandmarkRoofSlate, bottom: true);
            }

            void Tier(float baseY, int count, float halfX, float halfZ)
            {
                float h = count * pitch;
                var center = new Vector3(0, baseY + h * .5f, 0);
                b.AddBox(center, new Vector3(halfX * 2f, h, halfZ * 2f), glass, LandmarkRoofSlate,
                    wallSurface: BuildingSurface.Glazing, topSurface: BuildingSurface.Roof);
                b.AddBox(center + Vector3.back * halfZ - Vector3.up * .04f, new Vector3(halfX * .58f, h - .08f, z * .16f),
                    fins, LandmarkGranite);
                for (int i = full ? 1 : count; i <= count; i++)
                {
                    b.AddBox(new Vector3(0, baseY + pitch * i - .2f, 0),
                        new Vector3(halfX * 2.1f, .44f, halfZ * 2.1f), fins, LandmarkGranite, bottom: true);
                }
                if (!full) return;
                const int bays = 6;
                for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i <= bays; i++)
                {
                    float t = (2f * i / bays - 1f) * .90f;
                    const float blade = .28f;
                    if (side > 0 || i != bays / 2)
                        b.AddBox(center + new Vector3(halfX * t, 0, side * halfZ),
                            new Vector3(blade, h - .12f, blade * 2f), fins, fins);
                    b.AddBox(center + new Vector3(side * halfX, 0, halfZ * t),
                        new Vector3(blade * 2f, h - .12f, blade), crown ? LandmarkSteel : fins, fins);
                }
            }
        }
    }
}
