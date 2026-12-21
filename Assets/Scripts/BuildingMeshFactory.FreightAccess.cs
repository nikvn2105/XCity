using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private const float PlatformTailWidth = .94f;
        private const float DockLevel = .82f;
        private const float WalkX = 3.6f, WalkHalf = .75f;
        private const float ApronEnd = 4f;
        private const float FlightEnd = 13f;
        private const float DeckThickness = .28f;
        private static float SmallPlatformWidth(float space) => Mathf.Clamp(space - .57f, .60f, 2.55f);

        private static void SmallFreightApron(MeshBuilder b, bool full)
        {
            b.AddBox(new Vector3(0, .47f, 2.40f), new Vector3(11.6f, .70f, 3.16f), CampusDoor, CampusPaving);
            b.AddBox(new Vector3(0, .72f, 3.9875f), new Vector3(11.62f, .20f, .025f), RailSteel, RailSteel);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 5.72f;
                b.AddBox(new Vector3(x, .90f, 2.43f), new Vector3(.16f, .16f, 3.10f), AnnexCream, CampusPaint);
            }
            b.AddFlatQuad(-5.6f, 3.78f, WalkX - WalkHalf, 3.88f, .83f, PlatformYellow);
            b.AddFlatQuad(WalkX + WalkHalf, 3.78f, 5.6f, 3.88f, .83f, PlatformYellow);
            YardLamp(b, -5.15f, 2.55f, 7);
            if (!full) return;
            for (int i = 0; i < 3; i++)
            {
                float x = -4.5f + i * 1.52f;
                b.AddFlatQuad(x, 1.85f, x + .07f, 3.55f, .829f, CampusPaint);
                if (i == 2) continue;
                b.AddFlatQuad(x, 3.48f, x + 1.52f, 3.55f, .829f, CampusPaint);
                var pallet = new Vector3(x + .79f, .89f, 2.68f);
                b.AddBox(pallet, new Vector3(1.20f, .14f, 1f), AnnexWood, CampusPaint);
                b.AddBox(pallet + Vector3.up * .50f, new Vector3(1.10f, .86f, .94f), AnnexWood, AnnexCream);
                for (int j = -1; j <= 1; j += 2)
                    b.AddBox(pallet + new Vector3(j * .32f, .50f, 0), new Vector3(.038f, .88f, .96f), CampusDoor, CampusDoor);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float x = WalkX + side * WalkHalf;
                b.AddFlatQuad(x - .045f, 1.05f, x + .045f, 3.88f, .831f, PlatformYellow);
            }
        }

        internal static void AddFreightAccess(MeshBuilder b, BuildingEntity wing, BuildingManagerV2 manager, bool full)
        {
            if (!manager.TryFreightApproach(wing, out float near, out float y, out float highest, out bool crossing)) return;
            float edge = near + RailPlatformGap;
            float deck = y + RailPlatformFloorAboveTrack;
            float left = WalkX - WalkHalf, right = WalkX + WalkHalf;
            if (!crossing)
            {
                if (!Clear(left, right, ApronEnd, edge, Mathf.Min(0, deck - DeckThickness))) return;
                Flight(b, new Vector3(WalkX, DockLevel, ApronEnd), new Vector3(WalkX, deck, edge), WalkHalf, false);
                for (int i = 1; i < 4; i++)
                    Pier(WalkX, Mathf.Lerp(ApronEnd, edge, i * .25f), Mathf.Lerp(DockLevel, deck, i * .25f) - .12f);
                return;
            }

            // The last flight runs behind the boarding strip. Leave its entire yellow edge clear.
            float back = edge + Mathf.Min(PlatformTailWidth, SmallPlatformWidth(24f - edge));
            const float stairHalf = .34f;
            float stairZ = back + stairHalf;
            float outside = back + stairHalf * 2;
            float top = highest + 5.72f;
            if (top - DockLevel < 1 || top - DockLevel > 5.8f || top - deck > 4.55f ||
                !Clear(left, right, ApronEnd, FlightEnd, 0) ||
                !Clear(left, right, FlightEnd, outside, top - DeckThickness) ||
                !Clear(-4.5f, right, back, outside, Mathf.Min(0, deck - DeckThickness))) return;

            float landing = (DockLevel + top) * .5f;
            Flight(b, new Vector3(WalkX, DockLevel, ApronEnd), new Vector3(WalkX, landing, 8), WalkHalf, full);
            b.AddBox(new Vector3(WalkX, landing - .12f, 8.5f), new Vector3(2 * WalkHalf, .24f, 1), CampusDoor, AnnexCream, true);
            for (int i = -1; i <= 1; i += 2)
            {
                float x = WalkX + i * (WalkHalf - .03f);
                Guard(b, new Vector3(x, landing, 8), new Vector3(x, landing, 9), full);
            }
            Pier(WalkX, 8.5f, landing - .24f);
            Flight(b, new Vector3(WalkX, landing, 9), new Vector3(WalkX, top, FlightEnd), WalkHalf, full);
            b.AddBox(new Vector3(WalkX, top - DeckThickness * .5f, (FlightEnd + outside) * .5f),
                new Vector3(2 * WalkHalf, DeckThickness, outside - FlightEnd), CampusDoor, AnnexCream, true);
            Guard(b, new Vector3(left + .03f, top, FlightEnd), new Vector3(left + .03f, top, back), full);
            Guard(b, new Vector3(right - .03f, top, FlightEnd), new Vector3(right - .03f, top, outside), full);
            Guard(b, new Vector3(left, top, outside - .03f), new Vector3(right, top, outside - .03f), full);
            if (full)
                for (float z = FlightEnd + 1; z < back; z += 3f)
                    b.AddBox(new Vector3(right - .065f, top + 1.03f, z), new Vector3(.08f, .075f, .62f),
                        CampusNight, CampusNight);
            Flight(b, new Vector3(-3, deck, stairZ), new Vector3(left, top, stairZ), stairHalf, full);
            b.AddBox(new Vector3(-3.75f, deck - .12f, stairZ), new Vector3(1.5f, .24f, stairHalf * 2),
                CampusDoor, AnnexCream, true);
            Guard(b, new Vector3(-4.46f, deck, outside - .03f), new Vector3(-3, deck, outside - .03f), full);
            Guard(b, new Vector3(-4.46f, deck, back), new Vector3(-4.46f, deck, outside - .03f), full);
            Pier(WalkX, FlightEnd - .15f, top - .24f);
            Pier(WalkX, stairZ, top - DeckThickness);
            Pier(-3.75f, stairZ, deck - .24f);

            bool Clear(float x0, float x1, float z0, float z1, float bottom)
            {
                var lot = wing.Footprint;
                var center = lot.Center + lot.Axis * ((x0 + x1) * .5f) + lot.Axis.PerpLeft * ((z0 + z1) * .5f);
                var area = new Obb2D(center, (x1 - x0) * .5f, (z1 - z0) * .5f, lot.Cos, lot.Sin);
                return manager.ClearFreightAccess(wing, area, bottom);
            }

            void Pier(float x, float z, float cap)
            {
                var lot = wing.Footprint;
                var p = lot.Center + lot.Axis * x + lot.Axis.PerpLeft * z;
                float ground = manager.Terrain.SampleHeight(p.X, p.Z) - wing.Position.Y - .12f;
                if (ground < cap)
                    b.AddBox(new Vector3(x, (cap + ground) * .5f, z), new Vector3(.32f, cap - ground, .32f),
                        CampusDoor, RailSteel);
            }
        }

        private static void Flight(MeshBuilder b, Vector3 start, Vector3 end, float half, bool steps)
        {
            bool across = start.x != end.x;
            Vector3 side = across ? Vector3.forward : Vector3.right;
            Vector3 span = side * half;
            if (steps)
            {
                int count = Mathf.CeilToInt((end.y - start.y) / .18f);
                Vector3 step = (end - start) / count;
                var size = new Vector3(step.x, .24f, step.z) + span * 2;
                for (int i = 0; i < count; i++)
                    b.AddBox(start + step * (i + .5f) + Vector3.up * (step.y * .5f - .12f),
                        size, CampusDoor, AnnexCream, true);
            }
            else
            {
                b.AddQuad(start - span, start + span, end + span, end - span, Vector3.up, AnnexCream);
                var drop = Vector3.down * .15f;
                b.AddQuad(start - span + drop, start + span + drop, end + span + drop, end - span + drop, Vector3.down, CampusDoor);
                for (int i = -1; i <= 1; i += 2)
                {
                    var a = start + span * i;
                    var c = end + span * i;
                    b.AddQuad(a, c, c + drop, a + drop, side * i, CampusDoor);
                }
            }
            var offset = side * (half - .03f);
            Guard(b, start - offset, end - offset, steps);
            Guard(b, start + offset, end + offset, steps);
        }

        private static void Guard(MeshBuilder b, Vector3 a, Vector3 c, bool full)
        {
            var side = (a.x == c.x ? Vector3.right : Vector3.forward) * .025f;
            var top = Vector3.up * 1.1f;
            var bottom = Vector3.up * (full ? .98f : .08f);
            b.AddQuad(a - side + top, c - side + top, c + side + top, a + side + top, Vector3.up, PlatformYellow);
            b.AddQuad(a - side + bottom, c - side + bottom, c - side + top, a - side + top, -side.normalized, RailSteel);
            b.AddQuad(a + side + bottom, c + side + bottom, c + side + top, a + side + top, side.normalized, RailSteel);
            if (!full) return;
            int n = Mathf.CeilToInt(Vector3.Distance(a, c) / 1.25f);
            for (int i = 0; i <= n; i++)
                b.AddBox(Vector3.Lerp(a, c, i / (float)n) + Vector3.up * .5f,
                    new Vector3(.055f, 1f, .055f), CampusDoor, RailSteel);
        }
    }
}
