using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal static partial class BuildingMeshFactory
    {
        private static readonly Color32 StationTrim = new Color32(229, 154, 54, 255);
        private static readonly Color32 StationTeal = new Color32(27, 79, 87, 255);
        private static readonly Color32 StationTile = new Color32(174, 80, 48, 255);
        private static readonly Color32 StationPlaster = new Color32(232, 212, 171, 255);
        private static readonly Color32 StationGlass = new Color32(57, 99, 115, 255);
        private static readonly Color32 StationPaving = new Color32(179, 175, 159, 255);

        private static void RoadsideHall(MeshBuilder b, float platformBack, float deck, bool freight, bool full)
        {
            const float back = 7f;
            float floor = Mathf.Max(.3f, deck);
            b.AddBox(new Vector3(0, .08f, 12.5f), new Vector3(40, .12f, 11), CampusDoor, StationPaving);
            // Landing between the train-side doors and the actual boarding strip.
            if (platformBack < back)
                b.AddBox(new Vector3(0, floor * .5f, (back + platformBack) * .5f),
                    new Vector3(32, floor, back - platformBack), CampusDoor, CampusPaving);
            b.AddBox(new Vector3(0, (floor + .14f) * .5f, 10), new Vector3(32, floor - .14f, 6),
                CampusDoor, AnnexCream);
            b.AddBox(new Vector3(0, floor + 1.87f, 10), new Vector3(29, 3.74f, 5.85f),
                StationPlaster, StationPlaster);
            b.AddGableRoof(new Vector3(0, floor + 3.74f, 10), 29, 5.85f, 1.42f, .58f, StationTile, StationPlaster);
            b.AddBox(new Vector3(0, floor + 2.72f, 10), new Vector3(8.6f, 5.44f, 6.24f), StationPlaster, StationTeal);
            b.AddBox(new Vector3(0, floor + 5.51f, 10), new Vector3(9.18f, .24f, 6.8f), StationTeal, StationTile);
            for (int side = -1; side <= 1; side += 2)
            {
                StationFacade(b, floor, side, freight, full);
                b.AddBox(new Vector3(side * 14.53f, floor + 1.87f, 10), new Vector3(.14f, 2.35f, 3.7f),
                    StationGlass, StationTeal, wallSurface: BuildingSurface.Glazing);
                for (int i = -2; full && i <= 2; i++)
                    b.AddBox(new Vector3(side * 14.62f, floor + 1.87f, 10 + i * .92f),
                        new Vector3(.08f, 2.45f, .08f), StationTeal, StationTeal);
                b.AddBox(new Vector3(side * 10, floor + 3.4f, 13.95f), new Vector3(11, .19f, 2.45f),
                    StationTeal, StationTeal);
                b.AddBox(new Vector3(side * 10, floor + 3.29f, 15.12f), new Vector3(11, .09f, .12f),
                    StationTrim, StationTrim);
                b.AddBox(new Vector3(side * 10, (floor + .14f) * .5f, 14.2f), new Vector3(11, floor - .14f, 2.4f),
                    CampusDoor, AnnexCream);
                for (int i = 0; i < 3; i++)
                {
                    float x = side * (4.78f + i * 5.18f);
                    b.AddBox(new Vector3(x, floor + 1.65f, 14.86f), new Vector3(.19f, 3.3f, .19f), StationTeal, RailSteel);
                    if (full) b.AddBox(new Vector3(x, floor + 3.24f, 14.1f), new Vector3(1.4f, .14f, .24f), CampusNight, CampusNight);
                }
                if (full)
                {
                    PlatformBench(b, side * 12, floor, 13.62f);
                    YardLamp(b, side * 17.5f, 16.55f, 5.8f);
                    b.AddBox(new Vector3(side * 17.5f, .34f, 11), new Vector3(2.1f, .4f, 6.7f), StationTile, AnnexCream);
                    b.AddBox(new Vector3(side * 17.5f, .78f, 11), new Vector3(1.86f, .55f, 6.48f),
                        new Color32(61, 108, 68, 255), new Color32(91, 142, 66, 255));
                }
            }
            b.AddBox(new Vector3(0, floor + 3.47f, 14.4f), new Vector3(9.1f, .26f, 3.18f), StationTeal, StationTeal);
            b.AddBox(new Vector3(0, floor + 3.30f, 15.9f), new Vector3(9.1f, .09f, .14f), StationTrim, StationTrim);
            b.AddBox(new Vector3(0, (floor + .14f) * .5f, 13.46f), new Vector3(9, floor - .14f, .92f), CampusDoor, AnnexCream);
            int steps = full ? Mathf.CeilToInt((floor - .14f) / .17f) : 4;
            float run = 3.28f / steps;
            for (int i = 0; i < steps; i++)
            {
                float rise = (floor - .14f) * (1 - i / (float)steps);
                b.AddBox(new Vector3(0, .14f + rise * .5f, 13.92f + (i + .5f) * run),
                    new Vector3(8.8f, rise, run), CampusPaving, AnnexCream);
            }
            b.AddFlatQuad(-2.2f, 17.2f, 2.2f, 18, .145f, AnnexCream);
        }

        private static void StationFacade(MeshBuilder b, float floor, int side, bool freight, bool full)
        {
            float z = 10 + side * 3.14f;
            b.AddBox(new Vector3(0, floor + 1.56f, z), new Vector3(7.26f, 3.12f, .14f),
                StationGlass, StationTeal, wallSurface: BuildingSurface.Glazing);
            for (int i = -3; full && i <= 3; i++)
                b.AddBox(new Vector3(i * 1.2f, floor + 1.56f, z + side * .09f),
                    new Vector3(.085f, 3.12f, .08f), StationTeal, StationTeal);
            var sign = new Vector3(0, floor + 4.44f, z + side * .09f);
            b.AddBox(sign, new Vector3(7.4f, 1.55f, .22f), StationTeal, StationTeal);
            AddRailSignFace(b, freight ? UiText.RailStationFreightSign : UiText.RailStationSmallSign,
                sign + Vector3.forward * (side * .12f), side, .175f, streetFace: true);
            for (int i = -4; i <= 4; i++)
            {
                if (Mathf.Abs(i) < 2) continue;
                float x = i * 3.08f;
                float face = 10 + side * 2.95f;
                b.AddBox(new Vector3(x, floor + 1.84f, face), new Vector3(2.46f, 1.87f, .16f),
                    StationGlass, StationTeal, wallSurface: BuildingSurface.Glazing);
                if (!full) continue;
                b.AddBox(new Vector3(x, floor + 1.84f, face + side * .10f), new Vector3(.09f, 1.87f, .08f),
                    StationTeal, StationTeal);
                bool ticket = side == 1 && Mathf.Abs(i) == 2;
                b.AddBox(new Vector3(x, floor + .9f, face + side * .15f), new Vector3(2.78f, .13f, ticket ? .62f : .27f),
                    StationTeal, RailSteel);
                if (ticket)
                {
                    b.AddBox(new Vector3(x, floor + 2.61f, face + .16f), new Vector3(2.46f, .46f, .12f),
                        StationTeal, StationTeal);
                    AddRailSignFace(b, "VÉ", new Vector3(x, floor + 2.61f, face + .23f), 1, .053f, streetFace: true);
                }
            }
        }

        private static void RoadsideWarehouse(MeshBuilder b, in BuildingEntity wing, bool full)
        {
            b.AddBox(new Vector3(0, .07f, 0), new Vector3(16, .10f, 12), CampusDoor, AnnexAsphalt);
            b.AddBox(new Vector3(0, .47f, -2.16f), new Vector3(15, .7f, 7.04f), CampusDoor, CampusPaving);
            b.AddBox(new Vector3(0, 3.12f, -2.55f), new Vector3(14.1f, 4.6f, 5.7f), StationPlaster,
                StationTeal, wallSurface: BuildingSurface.Panel);
            b.AddGableRoof(new Vector3(0, 5.42f, -2.55f), 14.1f, 5.7f, 1.15f, .42f, StationTile, StationTeal);
            b.AddBox(new Vector3(0, 4.42f, .97f), new Vector3(14.65f, .16f, 1.8f), StationTeal, StationTeal);
            b.AddFlatQuad(-7.4f, 1.21f, 7.4f, 1.32f, .832f, PlatformYellow);
            for (int i = -1; i <= 1; i++)
            {
                float x = i * 4.38f;
                DockDoor(b, x, .82f, .37f, 3.45f, 3.2f, full);
                if (full)
                {
                    b.AddBox(new Vector3(x, 4.27f, 1.52f), new Vector3(1.45f, .14f, .30f), CampusNight, CampusNight);
                    for (int j = -1; j <= 1; j += 2)
                        b.AddBox(new Vector3(x + j * 1.24f, .50f, 1.4f), new Vector3(.34f, .4f, .12f),
                            CampusDoor, PlatformYellow);
                }
            }
            for (int i = -1; i <= 1; i += 2)
            {
                float x = i * 2.3f;
                b.AddFlatQuad(x - .058f, 1.58f, x + .058f, 5.99f, .133f, CampusPaint);
                b.AddBox(new Vector3(x, .54f, 5.68f), new Vector3(.18f, .84f, .18f), PlatformYellow, CampusDoor);
                b.AddBox(new Vector3(i * 5.1f, .23f, 5.9f), new Vector3(5.5f, .22f, .2f), CampusPaving, AnnexCream);
            }
            YardLamp(b, 7.3f, 4.55f, 6.8f);
            if (full)
            {
                for (int i = 0; i < 3; i++)
                    b.AddBox(new Vector3(-6.28f + i * 1.32f, .64f, 4.32f), new Vector3(1.16f, 1.04f, 1.08f),
                        AnnexWood, StationPlaster, wallSurface: BuildingSurface.Panel);
                b.AddFlatQuad(-2.15f, 1.87f, 2.15f, 2f, .135f, PlatformYellow);
            }
            if (!wing.Access.IsValid) return;
            var road = wing.Access.RoadPoint;
            var lot = wing.Footprint;
            var offset = new Vec2(road.X, road.Z) - lot.Center;
            var curb = new Vector3(Vec2.Dot(offset, lot.Axis), road.Y - wing.Position.Y + RoadRibbonRenderer.SidewalkSurfaceLift,
                Vec2.Dot(offset, lot.Axis.PerpLeft));
            var along = new Vec2(wing.Access.OutwardNormal.X, wing.Access.OutwardNormal.Z).PerpLeft;
            if (Vec2.Dot(along, lot.Axis) < 0) along *= -1;
            var half = new Vector3(Vec2.Dot(along, lot.Axis), 0, Vec2.Dot(along, lot.Axis.PerpLeft)) * 2.2f;
            b.AddQuad(new Vector3(-2.2f, .12f, 6), new Vector3(2.2f, .12f, 6),
                curb + half, curb - half, Vector3.up, AnnexAsphalt);
        }
    }
}
