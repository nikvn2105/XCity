using System;
using UnityEngine;

namespace XCity
{
    internal sealed partial class CityChunkRenderer
    {
        private static readonly Color32 HighwayShoulder = new Color32(61, 67, 72, 255);
        private static readonly Color32 HighwayDeckAsphalt = new Color32(67, 74, 79, 255);
        private static readonly Color32 HighwayRail = new Color32(151, 163, 167, 255);
        private static readonly Color32 HighwayMedian = new Color32(81, 87, 89, 255);
        private static readonly Color32 HighwayLamp = new Color32(237, 221, 162, 0);

        private static bool HighwayRibbonContains(HighwayGeometry geometry, RoadPoint point)
        {
            if (!geometry.Tiles.TryGetValue(CitySimulation.CellIndex((int)point.X, (int)point.Z), out var span))
                return false;
            Span<RoadPoint> quad = stackalloc RoadPoint[4];
            for (int i = span.First; i <= span.Last; i++)
            {
                geometry.Quad(i, -HighwayGeometry.HalfWidth, HighwayGeometry.HalfWidth, quad);
                if (RoadRibbonClip.Contains(quad, point)) return true;
            }
            return false;
        }

        private void AddHighwaySurface(MeshBuilder mesh, int x, int z, Vector3 center, bool near, bool lamps)
        {
            CityCell cell = _city.GetCell(x, z);
            mesh.SetFrame(center, 0);
            AddSlopedGround(mesh, WorldTerrain.GetSurface(x, z),
                _infoView ? GetInfoGroundColor(cell, x, z) : GetNaturalGroundColor(x, z));
            var owners = _city.HighwayOwners(x, z);
            if (owners == null) return;
            foreach (int owner in owners)
                DrawHighwayRibbon(mesh, x, z, center, near, lamps, _city.Highways[owner], null);
        }

        private void AddElevatedHighwaySurface(MeshBuilder mesh, int x, int z, Vector3 center, bool near, bool lamps)
        {
            int id = _city.ElevatedHighwayAt(x, z);
            if (id == 0) return;
            ElevatedHighway deck = _city.ElevatedHighways[id];
            mesh.SetFrame(center, 0);
            DrawHighwayRibbon(mesh, x, z, center, near, lamps, deck.Geometry, deck);
            int key = CitySimulation.CellIndex(x, z);
            var underDiamond = _city.DiamondAt(x, z);
            if (underDiamond != null && underDiamond.Elevated && underDiamond.IsUnderpassTile(x, z)) return;
            if (!deck.Piers.TryGetValue(key, out float parameter)) return;

            var p = deck.Geometry.Offset(parameter, 0f, out var tangent);
            float baseY = WorldTerrain.SurfaceY(x, z) - (WorldTerrain.IsLand(x, z) ? .08f : .6f);
            float top = deck.Height(parameter) - ElevatedHighway.DeckThickness;
            float rise = top - baseY;
            if (rise < .1f) return;
            Vector3 at = new Vector3((p.X - x - .5f) * _cellSize, (top + baseY) * .5f - center.y,
                (p.Z - z - .5f) * _cellSize);
            var concrete = new Color32(132, 133, 127, 255);
            mesh.AddBox(at, new Vector3(.82f, rise, .82f), concrete, concrete);
            RoadPoint across = tangent.Right;
            float half = _cellSize * .99f;
            Vector3 tip = new Vector3(across.X * half, 0f, across.Z * half);
            Vector3 beam = new Vector3(at.x, top - center.y - .20f, at.z);
            mesh.AddBox(beam, new Vector3(Math.Abs(tip.x) * 2f + .7f, .4f, Math.Abs(tip.z) * 2f + .7f),
                concrete, concrete);
        }

        private void DrawHighwayRibbon(MeshBuilder mesh, int x, int z, Vector3 center, bool near, bool lamps,
            HighwayGeometry geometry, ElevatedHighway deck)
        {
            Color32 asphalt = deck == null ? GetRoadColor(x, z) : HighwayDeckAsphalt;
            int interval = near ? 1 : 4;
            int tile = CitySimulation.CellIndex(x, z);
            var span = geometry.Tiles[tile];
            var branch = _city.PresetRampAt(x, z);
            var diamond = _city.DiamondAt(x, z);
            if (diamond != null)
            {
                bool matches = deck == null
                    ? !diamond.Elevated && ReferenceEquals(geometry, _city.Highways[diamond.Highway])
                    : diamond.Elevated && diamond.Highway == _city.ElevatedHighwayAt(x, z);
                if (!matches) diamond = null;
            }
            int branchSide = branch != null && branch.Saved.elevated == (deck != null) &&
                (deck != null ? branch.Parent == _city.ElevatedHighwayAt(x, z) : ReferenceEquals(geometry, _city.Highways[branch.Parent]))
                ? branch.Saved.forward ? 1 : -1 : 0;
            for (int i = span.First / interval * interval; i <= span.Last; i += interval)
            {
                float middle = Math.Min(geometry.Steps, i + interval * .5f) / geometry.Steps;
                Strip(geometry, i, -HighwayGeometry.HalfWidth, HighwayGeometry.HalfWidth, RoadY, asphalt);
                if (deck != null)
                {
                    Strip(geometry, i, -1.5f, 1.5f, -ElevatedHighway.DeckThickness, HighwayMedian);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        SideWall(geometry, i, side * 1.5f, -ElevatedHighway.DeckThickness, RoadY, HighwayMedian);
                        RoadPoint railPoint = geometry.Offset(middle, side * 1.48f, out _);
                        if ((side == branchSide && branch.CoversBarrier(tile, railPoint)) ||
                            (diamond != null && DiamondCoversPoint(diamond, railPoint)))
                            continue;
                        SideWall(geometry, i, side * 1.48f, RoadY, RoadY + .22f, HighwayRail);
                        Strip(geometry, i, side * 1.455f, side * 1.49f, RoadY + .22f, HighwayRail);
                    }
                }
                if (_infoView) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    float shoulder = side * HighwayGeometry.ShoulderStart;
                    RoadPoint marking = geometry.Offset(middle, shoulder, out _);
                    bool merge = side == branchSide && branch.CoversSurface(
                        CitySimulation.CellIndex((int)marking.X, (int)marking.Z), marking, 0f, branch.FlatStart);
                    merge |= diamond != null && DiamondCoversPoint(diamond, marking);
                    Strip(geometry, i, shoulder, side * 1.475f, RoadY + .002f, HighwayShoulder);
                    if (!merge || (i / 3) % 2 == 0) Mark(geometry, i, shoulder);
                    Mark(geometry, i, side * .115f);
                    if ((i / 4) % 2 == 0) Mark(geometry, i, side * HighwayGeometry.LaneDivider);
                }
                Strip(geometry, i, -.09f, .09f, RoadY + .012f, HighwayMedian);
                Strip(geometry, i, -.016f, .016f, RoadY + (near ? .26f : .06f), HighwayRail);
                if (near)
                {
                    SideWall(geometry, i, -.016f, RoadY + .17f, RoadY + .26f, HighwayRail);
                    SideWall(geometry, i, .016f, RoadY + .17f, RoadY + .26f, HighwayRail);
                }

                if (lamps && (i + 24) % 52 == 0)
                {
                    RoadPoint pole = geometry.Offset((float)i / geometry.Steps, 0f, out _);
                    if ((int)pole.X == x && (int)pole.Z == z)
                    {
                        _props.SetFrame(center, 0);
                        Vector3 local = Point(pole, i, RoadY);
                        _props.AddBox(local + Vector3.up * 1.45f, new Vector3(.065f, 2.9f, .065f), HighwayRail, HighwayRail);
                        _props.AddBox(local + Vector3.up * 2.92f, new Vector3(.65f, .08f, .17f), HighwayRail, HighwayRail);
                        _props.AddBox(local + Vector3.up * 2.87f, new Vector3(.54f, .025f, .13f), HighwayLamp, HighwayLamp);
                    }
                }
            }

            if (!_infoView && _city.MapGates.TryGetValue(CitySimulation.CellIndex(x, z), out var gate) &&
                gate.Elevated == (deck != null))
            {
                bool startsHere = (geometry.Offset(0f, 0f, out _) - gate.Position).LengthSquared < 1e-6f;
                bool endsHere = (geometry.Offset(1f, 0f, out _) - gate.Position).LengthSquared < 1e-6f;
                if (startsHere || endsHere) AddMapGateSign(startsHere ? 0f : 1f);
            }

            void AddMapGateSign(float end)
            {
                RoadPoint point = geometry.Offset(end, 0f, out var bearing);
                RoadPoint across = bearing.Right;
                Vector3 at = Point(point, end == 0f ? 0 : geometry.Steps, RoadY);
                at += new Vector3(bearing.X, 0f, bearing.Z) * (end == 0f ? .65f : -.65f);
                const float height = 4.1f;
                var steel = new Color32(110, 126, 132, 255);
                var panel = new Color32(28, 118, 119, 255);
                var rim = new Color32(116, 220, 188, 255);
                var right = new Vector3(across.X, 0f, across.Z);
                bool acrossX = Math.Abs(across.X) > Math.Abs(across.Z);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 column = at + right * (side * 1.42f * _cellSize);
                    mesh.AddBox(column + Vector3.up * (height / 2f), new Vector3(.20f, height, .20f), steel, steel);
                    Vector3 sign = at + right * (side * .72f * _cellSize) + Vector3.up * (height + .47f);
                    mesh.AddBox(sign, AcrossSize(3.3f, .91f, .24f), panel, panel, bottom: true);
                    mesh.AddBox(sign + Vector3.up * .43f, AcrossSize(3.3f, .09f, .27f), rim, rim);
                }
                mesh.AddBox(at + Vector3.up * height, AcrossSize(_cellSize * 2.9f, .24f, .28f), steel, steel, bottom: true);

                Vector3 AcrossSize(float width, float tall, float depth) =>
                    acrossX ? new Vector3(width, tall, depth) : new Vector3(depth, tall, width);
            }

            void Mark(HighwayGeometry geometry, int step, float offset) =>
                Strip(geometry, step, offset - .009f, offset + .009f, PaintY + (branchSide == 0 ? 0f : .003f), Paint);

            void Strip(HighwayGeometry geometry, int step, float a, float b, float height, Color32 color)
            {
                Span<RoadPoint> quad = stackalloc RoadPoint[4];
                Span<RoadPoint> clipped = stackalloc RoadPoint[8];
                geometry.Quad(step, Math.Min(a, b), Math.Max(a, b), quad, interval);
                int count = HighwayGeometry.ClipToTile(quad, x, z, clipped);
                if (count < 3) return;
                Vector3 normal = height < 0f ? Vector3.down : Vector3.up;
                Vector3 origin = Point(clipped[0], step, height);
                for (int j = 2; j < count; j++)
                    mesh.AddTriangle(origin, Point(clipped[j - 1], step, height),
                        Point(clipped[j], step, height), normal, color);
            }

            void SideWall(HighwayGeometry geometry, int step, float offset, float bottom, float top, Color32 color)
            {
                RoadPoint a = geometry.Offset((float)step / geometry.Steps, offset, out RoadPoint tangent);
                RoadPoint b = geometry.Offset(Math.Min(geometry.Steps, step + interval) / (float)geometry.Steps, offset, out _);
                float first = 0f, last = 1f;
                if (!Clip(a.X, b.X - a.X, x, ref first, ref last) ||
                    !Clip(a.Z, b.Z - a.Z, z, ref first, ref last) || first >= last) return;
                RoadPoint from = a + (b - a) * first, to = a + (b - a) * last;
                RoadPoint side = tangent.Right * Math.Sign(offset);
                Vector3 normal = new Vector3(side.X, 0f, side.Z);
                mesh.AddQuad(Point(from, step, bottom), Point(to, step, bottom),
                    Point(to, step, top), Point(from, step, top), normal, color);
            }

            Vector3 Point(RoadPoint point, int step, float lift)
            {
                if (deck == null) return LocalRibbonPoint(point, x, z, center, lift);
                float from = step / (float)geometry.Steps, to = Math.Min(step + interval, geometry.Steps) / (float)geometry.Steps;
                RoadPoint a = geometry.Offset(from, 0f, out var forwardA);
                RoadPoint b = geometry.Offset(to, 0f, out var forwardB);
                float afterStart = Math.Max(0f, RoadPoint.Dot(point - a, forwardA));
                float beforeEnd = Math.Max(0f, RoadPoint.Dot(b - point, forwardB));
                float fraction = afterStart / Math.Max(1e-6f, afterStart + beforeEnd);
                float height = deck.Height(from + (to - from) * fraction);
                return new Vector3((point.X - x - .5f) * _cellSize, height - center.y + lift,
                    (point.Z - z - .5f) * _cellSize);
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
