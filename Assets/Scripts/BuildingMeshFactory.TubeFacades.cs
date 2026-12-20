using System.Collections.Generic;
using UnityEngine;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    // The caller owns the scratch list for the duration of a single mesh build.
    internal readonly struct TubeSite
    {
        internal const float Margin = .32f;
        private readonly BuildingManagerV2 _manager;
        private readonly List<EntityId> _nearby;
        private readonly EntityId _self;
        private readonly Obb2D _lot;
        private readonly float _baseY;

        internal static bool Applies(BuildingModel model) =>
            model is BuildingModel.TubeHouse or BuildingModel.VnTownhouseRow;

        internal TubeSite(BuildingManagerV2 manager, List<EntityId> nearby, in BuildingEntity b)
        {
            _manager = manager;
            _nearby = nearby;
            _self = b.Id;
            _lot = b.Footprint;
            _baseY = b.Position.Y;
            manager.QueryBuildings(_lot.GetBounds().Expand(Margin), nearby);
        }

        // Test the actual span of a vent rather than hiding an entire side for a partial overlap.
        internal float Obstruction(int sign, float z, float halfSpan)
        {
            if (_manager == null) return 0f;
            var axis = _lot.Axis;
            var centre = _lot.Center + axis * (sign * (_lot.HalfWidth + Margin * .5f)) + axis.PerpLeft * z;
            var strip = new Obb2D(centre, Margin * .5f, halfSpan, _lot.Cos, _lot.Sin);
            float top = 0f;
            foreach (var id in _nearby)
            {
                if (id == _self || !_manager.TryGet(id, out var other) || _manager.IsRuined(other) ||
                    !Geometry2D.Overlaps(strip, other.Footprint)) continue;
                float height = other.Height;
                if (Applies(other.Model))
                {
                    int floors = other.Model == BuildingModel.TubeHouse ? 2 : 4;
                    height = ResidentialFloorPlan.ForLevel(floors, other.Level, .60f).TotalStoreys *
                        BuildingManagerV2.ResidentialStorey + 1.02f;
                }
                top = Mathf.Max(top, other.Position.Y + height - _baseY);
            }
            return top;
        }
    }

    internal static partial class BuildingMeshFactory
    {
        private static void TubeFacades(MeshBuilder mesh, float cx, float z, float width, float depth,
            ResidentialFloorPlan floors, int style, Color32 wall, Color32 trim, bool full,
            TubeSite site, float negativeWall, float positiveWall)
        {
            const float storey = BuildingManagerV2.ResidentialStorey;
            var shaft = ResidentialFloorPlan.Shaft(cx, z, width - .10f, depth, style);
            var cap = floors.Setback(shaft, style);
            Section(shaft, 0, floors.MainStoreys);
            if (floors.SetbackStoreys > 0) Section(cap, floors.MainStoreys, floors.SetbackStoreys);
            TubeRoof(mesh, cap.X, storey * floors.TotalStoreys, cap.Z, cap.Width, cap.Depth, style, trim, full);

            void Section((float X, float Z, float Width, float Depth) part, int first, int count)
            {
                float y = first * storey, height = count * storey;
                float rear = part.Z - part.Depth * .5f;
                TubeRear(mesh, part.X, y, rear, part.Width, count, style, wall, trim, full);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    float x = part.X + sign * part.Width * .5f;
                    float room = width * .5f - sign * (x - cx) - .005f;
                    float neighbour = sign > 0 ? positiveWall : negativeWall;
                    if (room <= .01f || neighbour >= y + height) continue;
                    float half = Mathf.Min(style == 1 ? 1.15f : .84f, part.Depth * .13f);
                    float backZ = part.Z - part.Depth * .26f, frontZ = part.Z + part.Depth * .23f;
                    float back = neighbour > 0 ? neighbour : site.Obstruction(sign, backZ, half + .15f);
                    float front = neighbour > 0 ? neighbour : site.Obstruction(sign, frontZ, half + .15f);
                    if (Mathf.Min(back, front) >= y + height) continue;
                    TubeSide(mesh, x, sign, y, part.Z, count, part.Depth, room, style, wall, trim, full,
                        backZ, frontZ, half, back, front);
                }
            }
        }

        private static void TubeSide(MeshBuilder mesh, float x, int sign, float from, float z, int count, float depth,
            float room, int style, Color32 wall, Color32 trim, bool full, float backZ, float frontZ, float half,
            float back, float front)
        {
            const float storey = BuildingManagerV2.ResidentialStorey;
            float height = count * storey;
            float relief = Mathf.Min(.155f, room);
            Color32 stone = Darken(wall, .69f);
            Color32 accent = style == 0 ? VnResWood : style == 2 ? VnResTinRoof : trim;
            float start = Mathf.Max(from, Mathf.Min(front, back));
            float end = from + height;
            if (from == 0 && start == 0) Band(z, .25f, depth, .50f, .32f, VnResPlinth);
            // A continuous service chase and joint at each slab keep the elevation legible at distance.
            float chaseZ = z + (style == 3 ? .02f : -.04f) * depth;
            Band(chaseZ, (start + end) * .5f, style == 2 ? .72f : .40f, end - start, .45f, stone);
            // A setback drains onto the terrace. Do not hang a pipe above a party wall.
            if (full && start == 0)
            {
                float radius = Mathf.Min(.058f, room * .39f);
                mesh.AddCylinder(new Vector3(x + sign * (relief - radius), start, chaseZ), radius, radius,
                    end - start, 6, VnResIronDark, true, VnResMetal);
            }
            for (int i = 0; i < count; i++)
            {
                float y = from + i * storey;
                if (y + storey <= start) continue;
                Band(z, y + storey - .13f, depth, .14f, .62f, Darken(wall, .83f));
                if (y + 1.52f > back) Vent(backZ, y + 2.06f, style == 3 ? .55f : .43f);
                if (y + 1.52f > front && (full || style != 3))
                    Vent(frontZ, y + 2.16f, style == 2 ? .53f : .34f);
            }

            void Band(float centreZ, float y, float span, float h, float fraction, Color32 color)
            {
                float projection = relief * fraction;
                var centre = new Vector3(x + sign * projection * .5f, y, centreZ);
                if (full) mesh.AddSimpleBox(centre, new Vector3(projection, h, span), color, color);
                else Face(centreZ, y, span, h, projection, color);
            }

            void Face(float centreZ, float y, float span, float h, float projection, Color32 color,
                BuildingSurface surface = BuildingSurface.Plain)
            {
                var centre = new Vector3(x + sign * (projection - .02f), 0, centreZ);
                mesh.AddFacadeRect(centre, Vector3.zero, sign > 0 ? 2 : 3, -span * .5f, span * .5f,
                    y - h * .5f, y + h * .5f, color, surface);
            }

            void Vent(float centreZ, float y, float h)
            {
                float span = half * 2f;
                Face(centreZ, y, span + .13f, h * 2 + .12f, relief * .08f, stone);
                Face(centreZ, y, span, h * 2, relief * .14f, VnResIronDark, BuildingSurface.Panel);
                Band(centreZ, y - h, span + .24f, .10f, .92f, accent);
                if (!full) return;
                Band(centreZ, y + h, span + .19f, .095f, 1f, trim);
                if (style == 2)
                {
                    for (int j = -2; j <= 2; j++)
                        Face(centreZ + half * j * .35f, y, .075f, h * 2, .70f * relief, wall);
                }
                else
                {
                    for (int j = -1; j <= 1; j++)
                        Face(centreZ, y + h * j * .49f, span, .065f, relief * .65f, accent);
                    Face(centreZ, y, .067f, h * 2, relief * .73f, wall);
                }
            }
        }

        private static void TubeRear(MeshBuilder mesh, float x, float from, float rear, float width, int count,
            int style, Color32 wall, Color32 trim, bool full)
        {
            const float storey = BuildingManagerV2.ResidentialStorey;
            float span = width * .84f;
            float shade = style == 1 ? .36f : style == 3 ? .32f : .23f;
            float height = count * storey;
            Color32 frame = style == 0 ? VnResWood : Darken(trim, .76f);
            if (from == 0)
                mesh.AddSimpleBox(new Vector3(x, .22f, rear - .04f), new Vector3(width, .44f, .08f), VnResPlinth, trim);
            for (int i = 0; i < count; i++)
            {
                float floor = from + i * storey;
                float sill = floor + storey * .25f, head = floor + storey * .83f;
                mesh.AddBox(new Vector3(x, head + .065f, rear - shade * .5f),
                    new Vector3(span + .20f, .13f, shade), frame, trim, bottom: true);
                if (!full) continue;
                mesh.AddSimpleBox(new Vector3(x, sill, rear - .095f), new Vector3(span + .15f, .115f, .19f), frame, wall);
                for (int j = 0; j <= 3; j++)
                    mesh.AddSimpleBox(new Vector3(x + span * (j / 3f - .5f), (sill + head) * .5f, rear - .056f),
                        new Vector3(.092f, head - sill, .112f), frame, trim);
                mesh.AddFacadeRect(new Vector3(x, 0, rear - .05f), Vector3.zero, 1, -span * .5f, span * .5f,
                    head - .46f, head - .389f, frame);
            }
            // The left rear corner stays fixed when the upper floor narrows. On the flat
            // roof the upper pipe instead empties onto the recessed terrace.
            if (full) mesh.AddCylinder(new Vector3(x - width * .5f + .11f, from, rear - .04f),
                .052f, .052f, height, 6, VnResTinRoof, true, trim);
        }

        private static void TubeRoof(MeshBuilder mesh, float x, float y, float z, float w, float d,
            int style, Color32 trim, bool full)
        {
            if (style == 2)
            {
                // Compact rooftop water storage behind the parapet, also on sub-four-metre roofs.
                float radius = Mathf.Min(.48f, Mathf.Min(w * .22f, d * .17f));
                float rz = z - d * .22f;
                // Leave the central stair head and the condenser on its left clear on wider roofs.
                if (w >= 4f && d >= 3f) x += .30f * w;
                mesh.AddCylinder(new Vector3(x, y + .24f, rz), radius, radius, 1.12f, full ? 10 : 6,
                    VnResMetal, true, VnResTinRoof);
                if (!full) return;
                mesh.AddCylinder(new Vector3(x, y + 1.36f, rz), radius * .48f, radius * .48f,
                    .11f, 8, VnResIronDark, true, trim);
                for (int i = 0; i < 2; i++)
                    mesh.AddCylinder(new Vector3(x, y + .41f + i * .73f, rz), radius + .03f, radius + .03f,
                        .06f, 10, VnResTinRoof, false, trim);
                return;
            }

            float half = d * .5f + (style == 1 ? 0f : .06f);
            float rise = style == 1 ? .78f : .95f;
            float panelW = w * (style == 1 ? .34f : .68f);
            float length = Mathf.Min(2.2f, half * .55f);
            float near = half * .26f;
            // A framed solar collector follows the front roof plane, clear of ridge and hip seams.
            Quad(-panelW * .5f, panelW * .5f, near, near + length, .046f, VnResMetal);
            int panels = full ? 3 : 1;
            for (int i = 0; i < panels; i++)
                Quad(panelW * (i / (float)panels - .5f) + .032f, panelW * ((i + 1f) / panels - .5f) - .032f,
                    near + .055f, near + length - .055f, .063f, VnResSolar);
            if (full)
                mesh.AddSimpleBox(new Vector3(x, y - .04f, z - half - .045f),
                    new Vector3(w, .13f, .12f), Darken(trim, .65f), VnResTinRoof);

            void Quad(float left, float right, float a, float b, float lift, Color32 color)
            {
                float low = y + lift + rise * (1 - b / half);
                float high = y + lift + rise * (1 - a / half);
                mesh.AddQuad(new Vector3(x + left, low, z + b), new Vector3(x + right, low, z + b),
                    new Vector3(x + right, high, z + a), new Vector3(x + left, high, z + a),
                    new Vector3(0, half, rise).normalized, color);
            }
        }
    }
}
