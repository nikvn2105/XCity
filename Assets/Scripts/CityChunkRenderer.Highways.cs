using System;
using UnityEngine;

namespace XCity
{
    internal sealed partial class CityChunkRenderer
    {
        private static readonly Color32 HighwayShoulder = new Color32(61, 67, 72, 255);
        private static readonly Color32 HighwayRail = new Color32(151, 163, 167, 255);
        private static readonly Color32 HighwayMedian = new Color32(81, 87, 89, 255);
        private static readonly Color32 HighwayLamp = new Color32(237, 221, 162, 0);

        private void AddHighwaySurface(MeshBuilder mesh, int x, int z, Vector3 center, bool near, bool lamps)
        {
            CityCell cell = _city.GetCell(x, z);
            mesh.SetFrame(center, 0);
            AddSlopedGround(mesh, WorldTerrain.GetSurface(x, z),
                _infoView ? GetInfoGroundColor(cell, x, z) : GetNaturalGroundColor(x, z));
            var owners = _city.HighwayOwners(x, z);
            if (owners == null) return;
            Color32 asphalt = GetRoadColor(x, z);
            int interval = near ? 1 : 4;
            foreach (int owner in owners)
            {
                var geometry = _city.Highways[owner];
                var span = geometry.Tiles[CitySimulation.CellIndex(x, z)];
                for (int i = span.First / interval * interval; i <= span.Last; i += interval)
                {
                    Strip(geometry, i, -HighwayGeometry.HalfWidth, HighwayGeometry.HalfWidth, RoadY, asphalt);
                    if (_infoView) continue;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Strip(geometry, i, side * HighwayGeometry.ShoulderStart, side * 1.475f, RoadY + .002f, HighwayShoulder);
                        Mark(geometry, i, side * HighwayGeometry.ShoulderStart);
                        Mark(geometry, i, side * .115f);
                        if ((i / 4) % 2 == 0) Mark(geometry, i, side * HighwayGeometry.LaneDivider);
                    }
                    Strip(geometry, i, -.09f, .09f, RoadY + .012f, HighwayMedian);
                    Strip(geometry, i, -.016f, .016f, RoadY + (near ? .26f : .06f), HighwayRail);
                    if (near)
                    {
                        SideRail(geometry, i, -.016f);
                        SideRail(geometry, i, .016f);
                    }

                    if (lamps && (i + 24) % 52 == 0)
                    {
                        RoadPoint pole = geometry.Offset((float)i / geometry.Steps, 0f, out _);
                        if ((int)pole.X == x && (int)pole.Z == z)
                        {
                            _props.SetFrame(center, 0);
                            Vector3 local = LocalRibbonPoint(pole, x, z, center, RoadY);
                            _props.AddBox(local + Vector3.up * 1.45f, new Vector3(.065f, 2.9f, .065f), HighwayRail, HighwayRail);
                            _props.AddBox(local + Vector3.up * 2.92f, new Vector3(.65f, .08f, .17f), HighwayRail, HighwayRail);
                            _props.AddBox(local + Vector3.up * 2.87f, new Vector3(.54f, .025f, .13f), HighwayLamp, HighwayLamp);
                        }
                    }
                }
            }

            void Mark(HighwayGeometry geometry, int step, float offset) =>
                Strip(geometry, step, offset - .009f, offset + .009f, PaintY, Paint);

            void Strip(HighwayGeometry geometry, int step, float a, float b, float height, Color32 color)
            {
                Span<RoadPoint> quad = stackalloc RoadPoint[4];
                Span<RoadPoint> clipped = stackalloc RoadPoint[8];
                geometry.Quad(step, Math.Min(a, b), Math.Max(a, b), quad, interval);
                int count = HighwayGeometry.ClipToTile(quad, x, z, clipped);
                if (count < 3) return;
                Vector3 A = LocalRibbonPoint(clipped[0], x, z, center, height);
                for (int j = 2; j < count; j++)
                    mesh.AddTriangle(A, LocalRibbonPoint(clipped[j - 1], x, z, center, height),
                        LocalRibbonPoint(clipped[j], x, z, center, height), Vector3.up, color);
            }

            void SideRail(HighwayGeometry geometry, int step, float offset)
            {
                RoadPoint a = geometry.Offset((float)step / geometry.Steps, offset, out RoadPoint tangent);
                RoadPoint b = geometry.Offset((step + 1f) / geometry.Steps, offset, out _);
                float first = 0f, last = 1f;
                if (!Clip(a.X, b.X - a.X, x, ref first, ref last) ||
                    !Clip(a.Z, b.Z - a.Z, z, ref first, ref last) || first >= last) return;
                RoadPoint from = a + (b - a) * first, to = a + (b - a) * last;
                RoadPoint side = tangent.Right * Math.Sign(offset);
                Vector3 normal = new Vector3(side.X, 0f, side.Z);
                mesh.AddQuad(LocalRibbonPoint(from, x, z, center, RoadY + .17f),
                    LocalRibbonPoint(to, x, z, center, RoadY + .17f),
                    LocalRibbonPoint(to, x, z, center, RoadY + .26f),
                    LocalRibbonPoint(from, x, z, center, RoadY + .26f), normal, HighwayRail);
            }

            static bool Clip(float point, float delta, int tile, ref float first, ref float last)
            {
                if (Math.Abs(delta) < .00001f) return point >= tile && point <= tile + 1;
                float a = (tile - point) / delta, b = (tile + 1 - point) / delta;
                first = Math.Max(first, Math.Min(a, b));
                last = Math.Min(last, Math.Max(a, b));
                return first < last;
            }
        }
    }
}
