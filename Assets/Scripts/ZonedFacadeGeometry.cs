using UnityEngine;

namespace XCity
{
    // Wall bands leave real openings. Recesses face the street and remain legible without textures.
    internal static class ZonedFacadeGeometry
    {
        private static readonly Color32 Frame = new Color32(43, 47, 54, 255);
        private static readonly Color32 Stone = new Color32(112, 111, 105, 255);
        private static readonly Color32 Fan = new Color32(73, 79, 80, 255);

        internal static Color32 Shade(Color32 color, float light)
        {
            return new Color32((byte)(color.r * light), (byte)(color.g * light), (byte)(color.b * light), color.a);
        }

        private readonly struct Wall
        {
            internal readonly Vector3 Origin, Along, Normal;

            internal Wall(Vector3 foot, float width, float depth, int side)
            {
                Normal = side switch
                {
                    0 => Vector3.forward,
                    1 => Vector3.back,
                    2 => Vector3.right,
                    _ => Vector3.left
                };
                Along = side < 2 ? Vector3.right : Vector3.forward;
                Origin = foot + Normal * ((side < 2 ? depth : width) * .5f);
            }

            internal Vector3 Point(float u, float y, float offset) =>
                Origin + Along * u + Vector3.up * y + Normal * offset;

            internal void Panel(MeshBuilder mesh, float left, float right, float bottom, float top, float offset,
                Color32 low, Color32 high, BuildingSurface surface)
            {
                if (right <= left || top <= bottom) return;
                mesh.AddQuadColors(Point(left, bottom, offset), Point(right, bottom, offset), Point(right, top, offset),
                    Point(left, top, offset), low, low, high, high, Normal, surface);
            }

            internal void Opening(MeshBuilder mesh, float left, float right, float bottom, float top, float depth,
                Color32 wall, Color32 glass, bool split, bool transom, BuildingSurface glazing = BuildingSurface.Glazing)
            {
                Vector3 a = Point(left, bottom, 0), b = Point(right, bottom, 0);
                Vector3 c = Point(right, top, 0), d = Point(left, top, 0);
                Vector3 back = -Normal * depth;
                mesh.AddQuad(a, b, b + back, a + back, Vector3.up, Shade(wall, .78f), BuildingSurface.Masonry);
                mesh.AddQuad(d, c, c + back, d + back, Vector3.down, Shade(wall, .59f), BuildingSurface.Masonry);
                mesh.AddQuad(a, d, d + back, a + back, Along, Shade(wall, .66f), BuildingSurface.Masonry);
                mesh.AddQuad(b, c, c + back, b + back, -Along, Shade(wall, .70f), BuildingSurface.Masonry);
                Panel(mesh, left, right, bottom, top, -depth, Shade(glass, .72f), glass, glazing);

                float bead = Mathf.Min(.033f, (right - left) * .04f);
                float frameDepth = -depth + .012f;
                Panel(mesh, left, left + bead, bottom, top, frameDepth, Frame, Frame, BuildingSurface.Panel);
                Panel(mesh, right - bead, right, bottom, top, frameDepth, Frame, Frame, BuildingSurface.Panel);
                Panel(mesh, left + bead, right - bead, bottom, bottom + bead, frameDepth, Frame, Frame, BuildingSurface.Panel);
                Panel(mesh, left + bead, right - bead, top - bead, top, frameDepth, Frame, Frame, BuildingSurface.Panel);
                if (!split) return;
                float middle = (left + right) * .5f;
                Panel(mesh, middle - bead * .5f, middle + bead * .5f, bottom, top,
                    frameDepth, Frame, Frame, BuildingSurface.Panel);
                if (transom)
                {
                    float cross = Mathf.Lerp(bottom, top, .70f);
                    Panel(mesh, left, right, cross - bead * .5f, cross + bead * .5f,
                        frameDepth + .001f, Frame, Frame, BuildingSurface.Panel);
                }
            }
        }

        internal static void Block(MeshBuilder mesh, Vector3 foot, float width, float depth, float height, int floors,
            int level, Color32 wall, Color32 roof, Color32 glass, bool commercial = false, bool garage = false,
            bool pitched = false)
        {
            float halfWidth = width * .5f, halfDepth = depth * .5f;
            Vector3 roofCentre = foot + Vector3.up * height;
            mesh.AddQuad(roofCentre + new Vector3(-halfWidth, 0, halfDepth), roofCentre + new Vector3(halfWidth, 0, halfDepth),
                roofCentre + new Vector3(halfWidth, 0, -halfDepth), roofCentre + new Vector3(-halfWidth, 0, -halfDepth),
                Vector3.up, roof, BuildingSurface.Roof);

            for (int side = 0; side < 4; side++)
            {
                var face = new Wall(foot, width, depth, side);
                float span = side < 2 ? width : depth;
                if (floors <= 0 && !(garage && side == 0))
                {
                    face.Panel(mesh, -span * .5f, span * .5f, 0, height, 0, Shade(wall, .78f), wall, BuildingSurface.Masonry);
                    continue;
                }

                // The quieter rear and party-side elevations use fewer deep openings.
                int count = garage && side == 0 ? 1 : Mathf.Clamp(Mathf.RoundToInt(span / 2.65f), 1, side == 0 ? 5 : 3);
                int rows = Mathf.Max(1, floors);
                float ground = commercial && rows > 1
                    ? Mathf.Clamp(height / rows * 1.18f, 0, height * .55f)
                    : height / rows;
                float typical = rows == 1 ? height : (height - ground) / (rows - 1);
                bool deep = side == 0 || level >= 3 && side == 2;
                for (int row = 0; row < rows; row++)
                {
                    bool storefront = row == 0 && side == 0 && (commercial || garage);
                    float from = row == 0 ? 0 : ground + (row - 1) * typical;
                    float to = row == rows - 1 ? height : row == 0 ? ground : from + typical;
                    AddStorey(mesh, face, span, from, to, count, row, side, level, wall, glass, deep, storefront, garage && side == 0);
                }
                if (!pitched && side == 0)
                    face.Panel(mesh, -span * .5f, span * .5f, Mathf.Max(0, height - .09f), height + .03f,
                        .026f, Shade(roof, .70f), roof, BuildingSurface.Panel);
            }
        }

        private static void AddStorey(MeshBuilder mesh, Wall face, float span, float bottom, float top, int bays, int row,
            int side, int level, Color32 wall, Color32 glass, bool deep, bool storefront, bool garage)
        {
            float halfSpan = span * .5f;
            float floor = top - bottom;
            float sill = bottom + floor * (storefront ? .09f : .35f);
            float head = bottom + floor * (storefront ? .82f : .80f);
            float bayWidth = span / bays;
            float margin = bayWidth * (storefront ? .13f : .23f);
            Color32 footWall = row == 0 ? Shade(wall, .85f) : Shade(wall, .90f);
            if (row == 0)
            {
                // Architecture at the sidewalk has a stone base, with a softer transition above it.
                float stoneTop = Mathf.Min(floor * .11f, .22f);
                face.Panel(mesh, -halfSpan, halfSpan, 0, stoneTop, .018f,
                    Shade(Stone, .75f), Stone, BuildingSurface.Masonry);
            }
            if (!deep)
            {
                face.Panel(mesh, -halfSpan, halfSpan, bottom, top, 0, footWall, wall, BuildingSurface.Masonry);
                for (int i = 0; i < bays; i++)
                {
                    float x = -halfSpan + i * bayWidth;
                    face.Panel(mesh, x + margin, x + bayWidth - margin, sill, head, .012f,
                        Shade(glass, .71f + .05f * ((i + row + side) % 3)), glass, BuildingSurface.Glazing);
                }
                return;
            }

            face.Panel(mesh, -halfSpan, halfSpan, bottom, sill, 0, footWall, wall, BuildingSurface.Masonry);
            face.Panel(mesh, -halfSpan, halfSpan, head, top, 0, Shade(wall, .86f), wall, BuildingSurface.Masonry);
            float end = -halfSpan;
            for (int i = 0; i < bays; i++)
            {
                float x = -halfSpan + i * bayWidth;
                float left = x + margin, right = x + bayWidth - margin;
                face.Panel(mesh, end, left, sill, head, 0, wall, wall, BuildingSurface.Masonry);
                Color32 pane = Shade(glass, .81f + .07f * ((row * 2 + i + side) % 3));
                face.Opening(mesh, left, right, sill, head, Mathf.Min(garage || storefront ? .32f : .20f, bayWidth * .17f), wall,
                    pane, !garage && (storefront || level >= 2), !garage && level >= 3 && row % 2 == 0);
                if (level >= 2 && !storefront)
                    face.Panel(mesh, left - .022f, right + .022f, sill - .035f, sill, .032f,
                        Shade(Stone, .72f), Stone, BuildingSurface.Masonry);
                end = right;
            }
            face.Panel(mesh, end, halfSpan, sill, head, 0, wall, wall, BuildingSurface.Masonry);
        }

        internal static void TubeElevation(MeshBuilder mesh, Vector3 foot, float width, float depth, float storey,
            int floors, int level, int variant, Color32 wall, Color32 glass, Color32 entrance)
        {
            for (int side = 0; side <= 1; side++)
            {
                var face = new Wall(foot, width, depth, side);
                float half = width * .5f;
                for (int floor = 0; floor < floors; floor++)
                {
                    float bottom = storey * floor, top = bottom + storey;
                    bool streetEntrance = floor == 0 && side == 0;
                    bool gate = streetEntrance && variant != 0;
                    float opening = width * (streetEntrance ? .38f : side == 0 ? .34f : .24f);
                    float sill = bottom + (streetEntrance ? .035f : 1.00f);
                    float head = bottom + (streetEntrance ? 2.63f : 2.58f);
                    float inset = streetEntrance ? .32f : .19f;
                    Color32 pane = streetEntrance ? entrance : Shade(glass, .80f + (floor + variant + side) % 3 * .065f);

                    face.Panel(mesh, -half, half, bottom, sill, 0, Shade(wall, floor == 0 ? .73f : .86f), wall, BuildingSurface.Masonry);
                    face.Panel(mesh, -half, half, head, top, 0, Shade(wall, .86f), wall, BuildingSurface.Masonry);
                    face.Panel(mesh, -half, -opening, sill, head, 0, wall, wall, BuildingSurface.Masonry);
                    face.Panel(mesh, opening, half, sill, head, 0, wall, wall, BuildingSurface.Masonry);
                    face.Opening(mesh, -opening, opening, sill, head, inset, wall, pane, !gate, level >= 2 && !gate,
                        gate ? BuildingSurface.Panel : BuildingSurface.Glazing);
                    if (gate)
                    {
                        for (int rail = 1; rail < 5; rail++)
                        {
                            float y = sill + (head - sill) * rail / 5;
                            face.Panel(mesh, -opening, opening, y, y + .025f, -inset + .02f,
                                Frame, Frame, BuildingSurface.Panel);
                        }
                    }
                }
            }
        }

        internal static void RoofPlant(MeshBuilder mesh, Vector3 deck, float width, float depth, bool detail, bool commercial)
        {
            // This equipment starts at the deck and fits inside the central service zone.
            float plantW = Mathf.Min(width * .44f, 2.8f), plantD = Mathf.Min(depth * .42f, 1.8f);
            const float plantH = .46f;
            Color32 steel = new Color32(135, 143, 143, 255);
            mesh.AddSimpleBox(deck + Vector3.up * plantH * .5f, new Vector3(plantW, plantH, plantD), Shade(steel, .80f), steel);
            if (!detail) return;

            float radius = Mathf.Min(plantW * .14f, plantD * .34f);
            for (int i = -1; i <= 1; i += 2)
                mesh.AddCylinder(deck + new Vector3(i * plantW * .23f, plantH, 0), radius, radius, .035f, 6, steel, true, Fan);

            if (commercial) return;
            float planterW = plantW * .70f;
            float planterZ = Mathf.Min(depth * .32f, plantD * .88f);
            mesh.AddSimpleBox(deck + new Vector3(0, .11f, planterZ), new Vector3(planterW, .22f, plantD * .30f),
                Stone, new Color32(89, 106, 79, 255));
        }
    }
}
