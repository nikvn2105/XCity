using System.Collections.Generic;
using System;
using UnityEngine;

namespace XCity
{
    internal sealed partial class CityChunkRenderer
    {
        private RoadCurveGeometry _curves;

        private readonly Dictionary<int, int> _drawnEndTiles = new Dictionary<int, int>();
        private readonly List<int> _changedEndTiles = new List<int>();

        // A join reaches past the drawn segment: into old grid cells and across chunk borders.
        private void SyncEndTiles()
        {
            if (_curves == null) return;
            _curves.ChangedEndTiles(_drawnEndTiles, _changedEndTiles);
            foreach (int key in _changedEndTiles)
                MarkChunk(key / CitySimulation.GridSize, key % CitySimulation.GridSize, includeScenery: true);
        }

        private void OnRoadSegmentChanged(int id, RoadSegment segment, bool added)
        {
            if (segment.type == RoadType.Street || segment.wideAvenue)
            {
                MarkRoadNeighborhood((int)segment.ax, (int)segment.az);
                MarkRoadNeighborhood((int)segment.bx, (int)segment.bz);
            }
            foreach (var (x, z) in CitySimulation.SegmentFootprint(segment))
            {
                if (RoadCatalog.IsPaired(segment.type)) MarkRoadNeighborhood(x, z);
                else MarkChunk(x, z, includeScenery: true);
                // A junction can also change the end of an adjoining road slice.
                if (_city.SegmentAt(x - 1, z) != 0) MarkChunk(x - 1, z, includeScenery: true);
                if (_city.SegmentAt(x + 1, z) != 0) MarkChunk(x + 1, z, includeScenery: true);
                if (_city.SegmentAt(x, z - 1) != 0) MarkChunk(x, z - 1, includeScenery: true);
                if (_city.SegmentAt(x, z + 1) != 0) MarkChunk(x, z + 1, includeScenery: true);
            }
        }

        private bool AddDiagonalBridgeTile(MeshBuilder mesh, int x, int z, Vector3 center, CityCell cell)
        {
            if (!_city.TryDiagonalBridgeSegment(x, z, out _, out var bridge) || !_curves.TryGet(x, z, out var span))
                return false;

            if (WorldTerrain.IsLand(x, z))
                AddNaturalGround(mesh, WorldTerrain.GetSurface(x, z), x, z, cell, detailed: true);
            mesh.SetFrame(center, 0);
            mesh.WetSurface = true;
            float lane = RoadHalfWidthRatio(cell.RoadType);
            const float rim = .47f;
            var (bankA, bankB) = BridgeProfile.DiagonalBanks(bridge);
            float Height(float distance) => BridgeProfile.TerrainDeck(distance, span.Arc.Length, bankA, bankB);
            var concrete = new Color32(147, 153, 150, 255);
            var rail = new Color32(77, 94, 97, 255);
            Color32 asphalt = GetRoadColor(x, z);
            const int slices = 5;
            for (int i = 0; i < slices; i++)
            {
                float a = span.Start + (span.End - span.Start) * i / slices;
                float b = span.Start + (span.End - span.Start) * (i + 1) / slices;
                var first = span.Arc.Sample(a, out var u);
                var last = span.Arc.Sample(b, out var v);
                float h1 = Height(a), h2 = Height(b);
                Strip(-lane, lane, RoadY, asphalt);
                Strip(-rim, -lane, CurbY, Paving);
                Strip(lane, rim, CurbY, Paving);
                Strip(-rim, rim, RoadY - BridgeProfile.DeckThickness, concrete, facing: Vector3.down);
                if (!_infoView && ((int)((a + b) * 2f) & 1) == 0)
                    Strip(-.010f, .010f, PaintY, LanePaint);
                Side(-rim, -1f);
                Side(rim, 1f);

                void Strip(float left, float right, float lift, Color32 color, Vector3? facing = null) =>
                    mesh.AddQuad(Vertex(first + u.Right * left, h1 + lift), Vertex(last + v.Right * left, h2 + lift),
                        Vertex(last + v.Right * right, h2 + lift), Vertex(first + u.Right * right, h1 + lift), facing ?? Vector3.up, color);

                void Side(float offset, float sign)
                {
                    RoadPoint p = first + u.Right * offset, q = last + v.Right * offset;
                    var normal = new Vector3(u.Right.X * sign, 0f, u.Right.Z * sign);
                    float bottom = RoadY - BridgeProfile.DeckThickness;
                    mesh.AddQuad(Vertex(p, h1 + bottom), Vertex(q, h2 + bottom),
                        Vertex(q, h2 + CurbY), Vertex(p, h1 + CurbY), normal, concrete);
                    mesh.AddQuad(Vertex(p, h1 + CurbY), Vertex(q, h2 + CurbY),
                        Vertex(q, h2 + .27f), Vertex(p, h1 + .27f), normal, rail);
                }
            }
            if (cell.IsBridge && (x + z) % 2 == 0 &&
                !BridgeProfile.ForDiagonal(cell.BridgeAxis, bridge, span).HasNavigationOpening)
            {
                float at = (span.Start + span.End) * .5f;
                RoadPoint p = span.Arc.Sample(at, out _);
                float bottom = WorldTerrain.SurfaceY(p.X * _cellSize, p.Z * _cellSize, _cellSize);
                float bearing = Height(at) + RoadY - BridgeProfile.DeckThickness;
                if (bearing > bottom)
                    mesh.AddBox(Vertex(p, (bottom + bearing) * .5f), new Vector3(.72f, bearing - bottom, .72f), concrete, concrete);
            }
            if (!span.HasPrevious) AddLanding(span.Start);
            if (!span.HasNext) AddLanding(span.End);
            mesh.SetFrame(center, 0);
            return true;

            void AddLanding(float at)
            {
                RoadConnections links = _city.Roads.SurfaceConnections(x, z);
                var basePoint = span.Arc.Sample(at, out _);
                float baseHeight = Height(at);
                for (int direction = 0; direction < 4; direction++)
                {
                    if (((int)links & (1 << direction)) == 0) continue;
                    RoadPoint step = RoadCurveGeometry.Step(direction);
                    int nx = x + (int)step.X, nz = z + (int)step.Z;
                    if (_city.TryDiagonalBridgeSegment(nx, nz, out _, out _)) continue;
                    RoadPoint mouth = basePoint + step * .5f, right = step.Right;
                    GroundStrip(-lane, lane, RoadY, asphalt);
                    GroundStrip(-rim, -lane, CurbY, Paving);
                    GroundStrip(lane, rim, CurbY, Paving);

                    void GroundStrip(float left, float rightSide, float lift, Color32 color) =>
                        mesh.AddQuad(Vertex(basePoint + right * left, baseHeight + lift), Edge(mouth + right * left, lift),
                            Edge(mouth + right * rightSide, lift), Vertex(basePoint + right * rightSide, baseHeight + lift), Vector3.up, color);

                    Vector3 Edge(RoadPoint p, float lift) =>
                        Vertex(p, WorldTerrain.SurfaceY(p.X * _cellSize, p.Z * _cellSize, _cellSize) + lift);
                }
            }

            Vector3 Vertex(RoadPoint p, float height) =>
                new Vector3((p.X - x - .5f) * _cellSize, height - center.y, (p.Z - z - .5f) * _cellSize);
        }

        private bool AddCurvedRoadTile(MeshBuilder mesh, int x, int z, TerrainPatch surface,
            Vector3 center, CityCell cell, bool scenery)
        {
            bool wide = _curves.TryGetWideAvenue(x, z, out var slice);
            bool curved = _curves.TryGet(x, z, out var span);
            if (_curves.TryEndTile(x,z,out var endTile))
            {
                AddNaturalGround(mesh, surface, x,z,cell,detailed: true);
                // The tile already re-emits the untrimmed rest of both arms; drawing the street span
                // again would lay the old strip over the taper wherever the street arm is trimmed.
                AddEndJoinTile(mesh,endTile,x,z,center);
                return true;
            }
            bool hasCorner = _curves.TryGetStreetCorner(x, z, out var corner) && curved;
            bool junction = !hasCorner && _curves.IsJunction(x, z);
            if (!wide && !curved && !junction) return false;

            Color32 asphalt = GetRoadColor(x, z);
            if (_curves.TryGetStreetSurface(x, z, out var faces))
            {
                AddNaturalGround(mesh, surface, x, z, cell, detailed: true);
                Color32 paving = _infoView ? GetInfoGroundColor(cell, x, z) : Paving;
                bool solid = (_city.Roads.GetEdit(x, z) & RoadEditRules.MarkingMask) == RoadEditRules.Solid;
                foreach (var face in faces)
                {
                    bool curb = face.Layer == StreetLayer.Curb, paint = face.Layer > StreetLayer.Curb;
                    if (paint && (_infoView || solid != (face.Layer == StreetLayer.DoubleLine))) continue;
                    EmitRibbonPolygon(mesh, face.Points, x, z, center,
                        paint ? PaintY : curb ? CurbY : RoadY, paint ? LanePaint : curb ? paving : asphalt);
                }
                if (!_infoView) AddRoadSigns(mesh, center, x, z, _cellSize * .5f, RoadHalfWidth(cell.RoadType));
                return true;
            }
            if (junction)
            {
                if (AddRoundedStreet(mesh, surface, x, z, center, cell, junction: true))
                    return true;

                // A single full-square patch on flat land. On slopes the same patch is
                // subdivided so each point on the perimeter agrees with the adjoining road.
                int divisions = surface.IsSlope ? 2 : 1;
                for (int u = 0; u < divisions; u++)
                for (int v = 0; v < divisions; v++)
                    AddTerrainQuad(mesh, surface, center.y, u / (float)divisions, v / (float)divisions,
                        (u + 1) / (float)divisions, (v + 1) / (float)divisions, RoadY, asphalt, false);
                AddJunctionPaving(mesh, surface, center.y, x, z, cell);
                if (!_infoView)
                {
                    AddJunctionMarkings(mesh, x, z, surface, center);
                    AddRoadSigns(mesh, center, x, z, _cellSize * 0.5f, RoadHalfWidth(cell.RoadType));
                }
                return true;
            }

            AddNaturalGround(mesh, surface, x, z, cell, detailed: true);
            if (wide) AddWideAvenueCurve(mesh, slice, x, z, center, asphalt);
            else AddRoadRibbon(mesh, span, x, z, center, cell.RoadType, asphalt, scenery);
            if (hasCorner && corner.X == x && corner.Z == z && !_curves.TryEndTile(corner.X, corner.Z, out _))
                AddStreetCorner(mesh, corner, center, asphalt);
            if (!_infoView) AddRoadSigns(mesh, center, x, z, _cellSize * 0.5f, RoadHalfWidth(cell.RoadType));
            return true;
        }

        private void AddEndJoinTile(MeshBuilder mesh, RoadEndJoin.Tile tile, int x, int z, Vector3 center)
        {
            Span<RoadPoint> quad = stackalloc RoadPoint[4];
            Span<RoadPoint> clipped = stackalloc RoadPoint[8];
            Color32 paving = _infoView ? GetInfoGroundColor(_city.GetCell(x,z),x,z) : Paving;
            Color32 asphalt = GetRoadColor(x,z);
            bool solid = (_city.Roads.GetEdit(x,z) & RoadEditRules.MarkingMask) == RoadEditRules.Solid;
            foreach (var strip in tile.Strips)
            {
                var a = strip.From;
                var b = strip.To;
                Band(a,b,-a.Asphalt,a.Asphalt,-b.Asphalt,b.Asphalt,RoadY,asphalt,quad,clipped);
                Band(a,b,-a.Shoulder,-a.Asphalt,-b.Shoulder,-b.Asphalt,CurbY,paving,quad,clipped);
                Band(a,b,a.Asphalt,a.Shoulder,b.Asphalt,b.Shoulder,CurbY,paving,quad,clipped);
                if (_infoView) continue;
                if (a.Wide > .01f || b.Wide > .01f)
                    Band(a,b,-.035f*a.Wide,.035f*a.Wide,-.035f*b.Wide,.035f*b.Wide,CurbY,Curb,quad,clipped);
                else if (solid || strip.Dash)
                    Band(a,b,-.01f,.01f,-.01f,.01f,PaintY,LanePaint,quad,clipped);
                if (strip.Dash && a.Wide > .2f && b.Wide > .2f)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float left = side * (a.Lane(true) + a.Lane(false)) * .5f;
                        float right = side * (b.Lane(true) + b.Lane(false)) * .5f;
                        Band(a,b,left-.01f,left+.01f,right-.01f,right+.01f,PaintY,Paint,quad,clipped);
                    }
                }
                if (strip.MergeArrow)
                {
                    float sign = tile.Join.WideA ? 1f : -1f;
                    var dir = (a.Forward * sign - a.Forward.Right * (.38f * sign)).Unit;
                    var tip = a.At(sign * a.Lane(true));
                    var neck = tip - dir * .12f;
                    var tail = neck - dir * .21f;
                    quad[0] = tail - dir.Right*.018f; quad[1] = neck - dir.Right*.018f;
                    quad[2] = neck + dir.Right*.018f; quad[3] = tail + dir.Right*.018f;
                    Face(quad,PaintY,Paint,clipped);
                    quad[0] = neck - dir.Right*.06f; quad[1] = tip; quad[2] = neck + dir.Right*.06f;
                    Face(quad.Slice(0,3),PaintY,Paint,clipped);
                }
            }

            void Band(RoadEndJoin.CrossSection a,RoadEndJoin.CrossSection b,float leftA,float rightA,float leftB,
                float rightB,float height,Color32 color,Span<RoadPoint> points,Span<RoadPoint> result)
            {
                points[0] = a.At(leftA); points[1] = b.At(leftB);
                points[2] = b.At(rightB); points[3] = a.At(rightA);
                Face(points,height,color,result);
            }

            void Face(ReadOnlySpan<RoadPoint> points,float height,Color32 color,Span<RoadPoint> result)
            {
                int n = HighwayGeometry.ClipToTile(points,x,z,result);
                if (n >= 3) AddGroundRibbon(mesh,result.Slice(0,n),x,z,center,height,color);
            }
        }

        private void AddStreetCorner(MeshBuilder mesh, StreetCorner corner, Vector3 center, Color32 asphalt)
        {
            const float half = RoadCatalog.StreetHalfWidth, shoulder = RoadCatalog.StreetShoulder;
            const float period = 1.10f, dash = .55f, paintHalf = .01f;
            int x = corner.X, z = corner.Z, radius = corner.Radius;
            float left = x - radius, right = x + radius + 1f, bottom = z - radius, top = z + radius + 1f;
            RoadPoint point = corner.Point;
            Color32 paving = _infoView ? GetInfoGroundColor(_city.GetCell(x, z), x, z) : Paving;
            bool roundedInside = corner.BendRadius > 0f;
            Span<RoadPoint> polygon = stackalloc RoadPoint[4];
            Span<RoadPoint> side = stackalloc RoadPoint[5];
            Span<RoadPoint> clipped = stackalloc RoadPoint[9];
            Arm(corner.First, corner.Split, polygon, side, clipped);
            Arm(corner.Second, corner.Split * -1f, polygon, side, clipped);

            // At square joins the paving keeps the same width along each of the two arcs.
            // At acute joins the existing bisector still separates the inside edges.
            RoadPoint previous = corner.FirstOutside;
            const int steps = 16;
            for (int i = 1; i <= steps; i++)
            {
                float from = (i - 1) / (float)steps, to = i / (float)steps;
                RoadPoint next = corner.BendOutsideAt(to);
                AddBendBand(polygon, previous, next, half, roundedInside ? -half : 0f, RoadY, asphalt);
                AddBendBand(polygon, previous, next, shoulder, half, CurbY, paving);
                if (roundedInside)
                {
                    AddBendBand(polygon, previous, next, -half, -shoulder, CurbY, paving);
                    from = Math.Max(from, 1f / 6f);
                    to = Math.Min(to, 5f / 6f);
                    if (!_infoView && from < to)
                        AddBendBand(polygon, corner.BendOutsideAt(from), corner.BendOutsideAt(to),
                            paintHalf, -paintHalf, PaintY, LanePaint);
                }
                previous = next;
            }

            void AddBendBand(Span<RoadPoint> band, RoadPoint from, RoadPoint to, float outside, float inside,
                float lift, Color32 color)
            {
                band[0] = corner.BendPoint(inside, from);
                band[1] = corner.BendPoint(outside, from);
                band[2] = corner.BendPoint(outside, to);
                band[3] = corner.BendPoint(inside, to);
                AddGroundRibbon(mesh, !roundedInside && inside == 0f ? band.Slice(0, 3) : band, x, z, center, lift, color);
            }

            void Arm((RoadArc Arc, RoadPoint Direction, bool StartsHere) arm, RoadPoint inward,
                Span<RoadPoint> band, Span<RoadPoint> selected, Span<RoadPoint> tile)
            {
                RoadPoint across = arm.Direction.Right;
                float reach = corner.Reach;
                Strip(0f, reach, -half, half, RoadY, asphalt, band, selected, tile, inward, arm.Direction, across);
                Strip(0f, reach, -shoulder, -half, CurbY, paving, band, selected, tile, inward, arm.Direction, across);
                Strip(0f, reach, half, shoulder, CurbY, paving, band, selected, tile, inward, arm.Direction, across);
                if (_infoView) return;

                float paintStart = Math.Max(.2f, corner.BendStart(0f));
                float start = arm.StartsHere ? paintStart : arm.Arc.Length - reach;
                float finish = arm.StartsHere ? reach : arm.Arc.Length - paintStart;
                for (float d = MathF.Floor(start / period) * period; d < finish; d += period)
                {
                    float from = Math.Max(start, d), to = Math.Min(finish, d + dash);
                    if (to <= from) continue;
                    // A dash clipped at the bend can leave an isolated speck just before the curved marking.
                    bool touchesBend = arm.StartsHere ? from == start : to == finish;
                    if (roundedInside && touchesBend && to - from < .1f) continue;
                    float a = arm.StartsHere ? from : arm.Arc.Length - to;
                    float b = arm.StartsHere ? to : arm.Arc.Length - from;
                    Strip(a, b, -paintHalf, paintHalf, PaintY, LanePaint, band, selected, tile,
                        inward, arm.Direction, across);
                }
            }

            void Strip(float from, float to, float a, float b, float lift, Color32 color, Span<RoadPoint> band,
                Span<RoadPoint> selected, Span<RoadPoint> tile, RoadPoint inward, RoadPoint along, RoadPoint across)
            {
                float outsideSign = MathF.Sign(RoadPoint.Dot(inward, across));
                float startA = Math.Max(from, corner.BendStart(a * outsideSign));
                float startB = Math.Max(from, corner.BendStart(b * outsideSign));
                if (to <= Math.Max(startA, startB)) return;
                RoadPoint end = point + along * to;
                band[0] = point + along * startA + across * a;
                band[1] = end + across * a;
                band[2] = end + across * b;
                band[3] = point + along * startB + across * b;
                int n = RoadRibbonClip.HalfPlane(band, selected, point, inward);
                if (n < 3) return;
                n = RoadRibbonClip.Rectangle(selected.Slice(0, n), tile, left, bottom, right, top);
                if (n >= 3) AddGroundRibbon(mesh, tile.Slice(0, n), x, z, center, lift, color);
            }
        }

        private bool AddRoundedStreet(MeshBuilder mesh, TerrainPatch surface, int x, int z,
            Vector3 center, CityCell cell, bool junction = false)
        {
            if (!RoadCatalog.HasRoundedEnds(cell.RoadType)) return false;
            var links = _city.Roads.SurfaceConnections(x, z);
            int first = -1, second = -1;
            for (int d = 0; d < 4; d++)
            {
                if (((int)links & (1 << d)) == 0) continue;
                if (first < 0) first = d;
                else if (second < 0) second = d;
                else return false;
            }
            if ((second >= 0 && second == (first ^ 1)) || (junction && second < 0)) return false;
            if (_city.HasCrosswalk(x, z) || _city.BusBaySide(x, z) != RoadConnections.None ||
                _city.DiamondAt(x, z) != null || RampLanding(x, z) != null ||
                _city.TryGetOverpassProfile(x, z, out _)) return false;
            if ((first >= 0 && !StreetArm(first)) || (second >= 0 && !StreetArm(second))) return false;

            mesh.SetFrame(center, 0);
            AddNaturalGround(mesh, surface, x, z, cell, detailed: true);
            const float half = RoadCatalog.StreetHalfWidth;
            const float shoulder = 0.445f;
            var tile = new RoadPoint(x + .5f, z + .5f);
            Color32 asphalt = GetRoadColor(x, z);
            Color32 paving = _infoView ? GetInfoGroundColor(cell, x, z) : Paving;
            int marking = _city.Roads.GetEdit(x, z) & RoadEditRules.MarkingMask;

            if (second >= 0)
            {
                RoadPoint a = RoadCurveGeometry.Step(first), b = RoadCurveGeometry.Step(second);
                RoadPoint intersection = tile;
                if (junction)
                    intersection += _curves.JunctionApproachShift(x, z, (int)a.X, (int)a.Z) +
                        _curves.JunctionApproachShift(x, z, (int)b.X, (int)b.Z);
                var bend = new RoadBend(tile, intersection, a, b);
                float r = bend.Radius;
                float insideRoad = Math.Max(0f, r - half);
                float pavingA = r + .5f + RoadPoint.Dot(intersection - tile, b);
                float pavingB = r + .5f + RoadPoint.Dot(intersection - tile, a);
                const int steps = 10;
                for (int i = 0; i < steps; i++)
                {
                    float from = i * (Mathf.PI * .5f / steps), to = (i + 1) * (Mathf.PI * .5f / steps);
                    float sinA = Mathf.Sin(from), cosA = Mathf.Cos(from), sinB = Mathf.Sin(to), cosB = Mathf.Cos(to);
                    Band(r + half, r + half, insideRoad, insideRoad, RoadY, asphalt);
                    // The outside paving reaches the edge of both adjoining sidewalks.
                    Band(pavingA, pavingB, r + half, r + half, CurbY, paving);
                    if (insideRoad > 0f) Band(insideRoad, insideRoad, 0f, 0f, CurbY, paving);
                    if (!_infoView)
                    {
                        if (marking == RoadEditRules.Solid)
                        {
                            Band(r + .031f, r + .031f, r + .013f, r + .013f, PaintY, LanePaint);
                            Band(r - .013f, r - .013f, r - .031f, r - .031f, PaintY, LanePaint);
                        }
                        else if ((marking != 0 || cell.RoadType != RoadType.OneWay) && i is >= 3 and <= 6)
                            Band(r + .01f, r + .01f, r - .01f, r - .01f, PaintY, LanePaint);
                    }

                    void Band(float outerA, float outerB, float innerA, float innerB, float lift, Color32 color) =>
                        AddRoundBand(mesh, x, z, center, lift, color,
                            bend.Point(sinA, cosA, outerA, outerB), bend.Point(sinB, cosB, outerA, outerB),
                            bend.Point(sinB, cosB, innerA, innerB), bend.Point(sinA, cosA, innerA, innerB));
                }

                Arm(a, b, bend.FirstLength, r);
                Arm(b, a, bend.SecondLength, r);

                void Arm(RoadPoint direction, RoadPoint inside, float length, float start)
                {
                    if (length - start < 0.0001f) return;
                    RoadPoint seam = intersection + direction * length, edge = intersection + direction * start;
                    float outside = .5f + RoadPoint.Dot(intersection - tile, inside);
                    float insideWidth = .5f - RoadPoint.Dot(intersection - tile, inside);
                    Strip(seam, edge, inside, -half, -half, half, half, RoadY, asphalt);
                    Strip(seam, edge, inside, -outside, -outside, -half, -half, CurbY, paving);
                    Strip(seam, edge, inside, half, half, insideWidth, r, CurbY, paving);
                    if (!_infoView && marking == RoadEditRules.Solid)
                    {
                        Strip(seam, edge, inside, -.031f, -.031f, -.013f, -.013f, PaintY, LanePaint);
                        Strip(seam, edge, inside, .013f, .013f, .031f, .031f, PaintY, LanePaint);
                    }
                }
            }
            else
            {
                RoadPoint open = RoadCurveGeometry.Step(first >= 0 ? first : 0);
                AddRoundCap(mesh, x, z, center, tile, open * -1f, half, shaftDepth: shoulder, asphalt, paving);
                if (first < 0)
                    AddRoundCap(mesh, x, z, center, tile, open, half, shaftDepth: shoulder, asphalt, paving);
                else
                {
                    RoadPoint seam = tile + open * .5f, across = open.Right;
                    Strip(seam, tile, across, -half, -half, half, half, RoadY, asphalt);
                    Strip(seam, tile, across, -.5f, -shoulder, -half, -half, CurbY, paving);
                    Strip(seam, tile, across, half, half, .5f, shoulder, CurbY, paving);
                    if (!_infoView)
                    {
                        if (marking == RoadEditRules.Solid)
                        {
                            Strip(seam, tile, across, -.031f, -.031f, -.013f, -.013f, PaintY, LanePaint);
                            Strip(seam, tile, across, .013f, .013f, .031f, .031f, PaintY, LanePaint);
                        }
                        else if (marking != 0 || cell.RoadType != RoadType.OneWay)
                            Strip(tile + open * .42f, tile + open * .24f, across,
                                -.01f, -.01f, .01f, .01f, PaintY, LanePaint);
                    }
                }
            }
            if (!_infoView) AddRoadSigns(mesh, center, x, z, _cellSize * .5f, RoadHalfWidth(cell.RoadType));
            return true;

            bool StreetArm(int direction)
            {
                RoadPoint step = RoadCurveGeometry.Step(direction);
                return RoadCatalog.HasRoundedEnds(_city.GetCell(x + (int)step.X, z + (int)step.Z).RoadType);
            }

            void Strip(RoadPoint seam, RoadPoint edge, RoadPoint across,
                float leftSeam, float leftEdge, float rightSeam, float rightEdge, float lift, Color32 color) =>
                AddRoundBand(mesh, x, z, center, lift, color, seam + across * leftSeam, edge + across * leftEdge,
                    edge + across * rightEdge, seam + across * rightSeam);
        }

        private void AddRoundCap(MeshBuilder mesh, int x, int z, Vector3 center, RoadPoint origin, RoadPoint outward,
            float half, float shaftDepth, Color32 asphalt, Color32 paving, bool clipJunctions = false)
        {
            const int steps = 12;
            float shoulder = half + .11f, asphaltDepth = shaftDepth * (half / shoulder);
            RoadPoint outer = origin + outward.Right * shoulder, inner = origin + outward.Right * half;
            Span<RoadPoint> polygon = stackalloc RoadPoint[4];
            for (int i = 1; i <= steps; i++)
            {
                float angle = i * (Mathf.PI / steps);
                float sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
                RoadPoint nextOuter = RoadBend.CapPoint(origin, outward, sin, cos, shoulder, shaftDepth);
                RoadPoint nextInner = RoadBend.CapPoint(origin, outward, sin, cos, half, asphaltDepth);
                if (clipJunctions)
                {
                    polygon[0] = origin; polygon[1] = inner; polygon[2] = nextInner;
                    EmitRibbonPolygon(mesh, polygon.Slice(0, 3), x, z, center, RoadY, asphalt);
                    polygon[0] = outer; polygon[1] = nextOuter; polygon[3] = inner;
                    EmitRibbonPolygon(mesh, polygon, x, z, center, CurbY, paving);
                }
                else
                {
                    polygon[0] = origin; polygon[1] = inner; polygon[2] = nextInner;
                    AddGroundRibbon(mesh, polygon.Slice(0, 3), x, z, center, RoadY, asphalt);
                    AddRoundBand(mesh, x, z, center, CurbY, paving, outer, nextOuter, nextInner, inner);
                }
                outer = nextOuter;
                inner = nextInner;
            }
        }

        private void AddRoundBand(MeshBuilder mesh, int x, int z, Vector3 center, float lift, Color32 color,
            RoadPoint a, RoadPoint b, RoadPoint c, RoadPoint d)
        {
            Span<RoadPoint> polygon = stackalloc RoadPoint[] { a, b, c, d };
            AddGroundRibbon(mesh, (c - d).LengthSquared == 0f ? polygon.Slice(0, 3) : polygon,
                x, z, center, lift, color);
        }

        private void AddWideAvenueCurve(MeshBuilder mesh, HighwayGeometry.Slice slice, int x, int z,
            Vector3 center, Color32 asphalt)
        {
            const float half = HighwayGeometry.AvenueHalfWidth;
            Span<RoadPoint> quad = stackalloc RoadPoint[4];
            Span<RoadPoint> clipped = stackalloc RoadPoint[8];
            Color32 paving = _infoView ? GetInfoGroundColor(_city.GetCell(x, z), x, z) : Paving;
            for (int i = slice.First; i <= slice.Last; i++)
            {
                Strip(i, -.86f, .86f, RoadY, asphalt, quad, clipped);
                Strip(i, -half, -.86f, CurbY, paving, quad, clipped);
                Strip(i, .86f, half, CurbY, paving, quad, clipped);
                if (_infoView) continue;
                Strip(i, -.035f, .035f, CurbY, Curb, quad, clipped);
                if ((i / 3 & 1) != 0) continue;
                Strip(i, -.46f, -.44f, PaintY, LanePaint, quad, clipped);
                Strip(i, .44f, .46f, PaintY, LanePaint, quad, clipped);
            }

            void Strip(int step, float a, float b, float height, Color32 tint, Span<RoadPoint> strip, Span<RoadPoint> tile)
            {
                slice.Geometry.Quad(step, a, b, strip);
                int count = HighwayGeometry.ClipToTile(strip, x, z, tile);
                if (count >= 3) AddGroundRibbon(mesh, tile.Slice(0, count), x, z, center, height, tint);
            }
        }

        private void AddJunctionMarkings(MeshBuilder mesh, int x, int z, TerrainPatch surface, Vector3 center)
        {
            int marking = _city.Roads.GetEdit(x, z) & RoadEditRules.MarkingMask;
            if (marking == 0) return;
            mesh.SetFrame(center, 0);
            var links = _city.Roads.GetConnections(x, z);
            for (int d = 0; d < 4; d++)
            {
                if (((int)links & (1 << d)) == 0) continue;
                float edge = (d & 1) == 0 ? 0f : 1f;
                RoadPoint step = RoadCurveGeometry.Step(d);
                RoadPoint shift = _curves.JunctionApproachShift(x, z, (int)step.X, (int)step.Z);
                float stripeCenter = 0.5f + (d < 2 ? shift.Z : shift.X);
                if (marking == RoadEditRules.Dashed) Stripe(0f, 0.007f, 0.64f, 0.89f);
                else
                {
                    Stripe(-0.018f, 0.006f, 0.55f, 1f);
                    Stripe(0.018f, 0.006f, 0.55f, 1f);
                }

                void Stripe(float side, float width, float from, float to)
                {
                    float a = Mathf.Lerp(0.5f, edge, from), b = Mathf.Lerp(0.5f, edge, to);
                    float lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
                    float left = stripeCenter + side - width, right = stripeCenter + side + width;
                    if (d < 2) AddTerrainQuad(mesh, surface, center.y, lo, left, hi, right, PaintY, LanePaint, false);
                    else AddTerrainQuad(mesh, surface, center.y, left, lo, right, hi, PaintY, LanePaint, false);
                }
            }
        }

        private void AddJunctionPaving(MeshBuilder mesh, TerrainPatch surface, float level, int x, int z,
            CityCell cell)
        {
            RoadConnections links = _city.Roads.GetConnections(x, z);
            float lane = RoadHalfWidthRatio(cell.RoadType);
            Color32 paving = _infoView ? GetInfoGroundColor(cell, x, z) : Paving;

            for (int dx = -1; dx <= 1; dx += 2)
            for (int dz = -1; dz <= 1; dz += 2)
            {
                bool alongX = (links & (dx < 0 ? RoadConnections.West : RoadConnections.East)) != 0;
                bool alongZ = (links & (dz < 0 ? RoadConnections.South : RoadConnections.North)) != 0;
                // Use the width of each incoming road so the sidewalk meets its edge at the seam.
                float innerX = alongZ ? RoadHalfWidthRatio(_city.GetCell(x, z + dz).RoadType) : lane;
                float innerZ = alongX ? RoadHalfWidthRatio(_city.GetCell(x + dx, z).RoadType) : lane;
                if (alongZ) innerX += dx * _curves.JunctionApproachShift(x, z, 0, dz).X;
                if (alongX) innerZ += dz * _curves.JunctionApproachShift(x, z, dx, 0).Z;
                Pave(innerX, innerZ, 0.5f, 0.5f);
                if (!alongX) Pave(innerX, 0f, 0.5f, innerZ);
                if (!alongZ) Pave(0f, innerZ, innerX, 0.5f);

                void Pave(float x0, float z0, float x1, float z1) =>
                    AddTerrainQuad(mesh, surface, level,
                        0.5f + dx * (dx < 0 ? x1 : x0), 0.5f + dz * (dz < 0 ? z1 : z0),
                        0.5f + dx * (dx < 0 ? x0 : x1), 0.5f + dz * (dz < 0 ? z0 : z1),
                        CurbY, paving, false);
            }
        }

        private void AddRoadRibbon(MeshBuilder mesh, RoadCurveCell span, int x, int z, Vector3 center,
            RoadType type, Color32 asphalt, bool scenery)
        {
            float half = RoadHalfWidthRatio(type);
            float outside = RoadCatalog.IsPaired(type) ? 0.49f : 0.445f;
            bool joinStart = _curves.JoinsGrid(span, span.Previous, span.HasPrevious);
            bool joinEnd = _curves.JoinsGrid(span, span.Next, span.HasNext);
            float length = span.End - span.Start;
            // Make room for the end cap within the length originally placed by the player.
            float inset = RoadCatalog.HasRoundedEnds(type) ? RoadBend.CapInset(length) : 0f;
            float start = !span.HasPrevious && length > 0f ? inset / length : 0f;
            float end = !span.HasNext && length > 0f ? 1f - inset / length : 1f;
            int marking = _city.Roads.GetEdit(x, z) & RoadEditRules.MarkingMask;
            int steps = span.RibbonSteps(joinStart || joinEnd);
            Span<RoadPoint> polygon = stackalloc RoadPoint[4];
            Color32 paving = _infoView ? GetInfoGroundColor(_city.GetCell(x, z), x, z) :
                type == RoadType.Pedestrian ? PedestrianPaving : Paving;

            for (int i = 0; i < steps; i++)
            {
                float a = Mathf.Lerp(start, end, i / (float)steps);
                float b = Mathf.Lerp(start, end, (i + 1) / (float)steps);
                PaintStrip(polygon, a, b, -half, half, RoadY, asphalt);
                PaintStrip(polygon, a, b, -outside, -half, CurbY, paving, leftMouth: -0.5f);
                PaintStrip(polygon, a, b, half, outside, CurbY, paving, rightMouth: 0.5f);

                if (_infoView) continue;
                bool dash = span.DashAt(i, steps);
                if (marking == RoadEditRules.Solid)
                {
                    PaintStrip(polygon, a, b, -0.027f, -0.014f, PaintY, LanePaint);
                    PaintStrip(polygon, a, b, 0.014f, 0.027f, PaintY, LanePaint);
                }
                else if (marking == RoadEditRules.Dashed && dash)
                    PaintStrip(polygon, a, b, -0.010f, 0.010f, PaintY, LanePaint);
                if (type == RoadType.Avenue)
                {
                    if (marking == 0) PaintStrip(polygon, a, b, -0.025f, 0.025f, PaintY + 0.012f, Curb);
                    if (dash)
                    {
                        PaintStrip(polygon, a, b, -0.204f, -0.186f, PaintY, Paint);
                        PaintStrip(polygon, a, b, 0.186f, 0.204f, PaintY, Paint);
                    }
                }
                else if (type == RoadType.OneWay)
                {
                    PaintStrip(polygon, a, b, -0.269f, -0.251f, PaintY, Paint);
                    PaintStrip(polygon, a, b, 0.251f, 0.269f, PaintY, Paint);
                }
                else if (dash && marking == 0) PaintStrip(polygon, a, b, -0.010f, 0.010f, PaintY, LanePaint);
            }

            if (start > 0f) Cap(start, -1f);
            if (end < 1f) Cap(end, 1f);

            if (!_infoView && type == RoadType.OneWay && length >= 0.32f)
            {
                bool forward = !span.HasNext || (int)_city.GetCell(x, z).OneWayExit ==
                    Direction(span.Next - span.Center);
                float tail = Mathf.Lerp(start, end, forward ? 0.32f : 0.68f);
                float head = Mathf.Lerp(start, end, forward ? 0.68f : 0.32f);
                float neck = Mathf.Lerp(start, end, 0.5f);
                PaintStrip(polygon, Math.Min(tail, neck), Math.Max(tail, neck), -0.014f, 0.014f, PaintY, Paint);
                polygon[0] = Sample(neck, -0.063f);
                polygon[1] = Sample(neck, 0.063f);
                polygon[2] = Sample(head, 0f);
                EmitRibbonPolygon(mesh, polygon.Slice(0, 3), x, z, center, PaintY, Paint);
            }

            if (scenery && (type is RoadType.Boulevard or RoadType.Pedestrian) && length >= 0.45f)
            {
                uint seed = BuildingMeshFactory.Hash(x, z, 419);
                for (int side = -1; side <= 1; side += 2)
                {
                    RoadPoint p = Sample(0.5f, side * 0.39f);
                    if (!WorldTerrain.IsLand((int)p.X, (int)p.Z) || _curves.IsJunction((int)p.X, (int)p.Z)) continue;
                    CityCell lot = _city.GetCell((int)p.X, (int)p.Z);
                    if (lot.Type != CellType.Empty && lot.Type != CellType.Road) continue;
                    TreeMeshFactory.AddStreetTree(_props, LocalRibbonPoint(p, x, z, center, CurbY), 0.48f, seed + (uint)(side + 1));
                }
            }

            RoadPoint Sample(float t, float side) => span.Sample(t, side, joinStart, joinEnd);

            void Cap(float t, float sign)
            {
                RoadPoint origin = span.Arc.Sample(span.Start + t * length, out RoadPoint tangent);
                AddRoundCap(mesh, x, z, center, origin, tangent * sign, half, inset, asphalt, paving, clipJunctions: true);
            }

            void PaintStrip(Span<RoadPoint> quad, float from, float to, float left, float right, float lift, Color32 color,
                float? leftMouth = null, float? rightMouth = null)
            {
                quad[0] = span.Sample(from, left, joinStart, joinEnd, leftMouth, leftMouth);
                quad[1] = span.Sample(to, left, joinStart, joinEnd, leftMouth, leftMouth);
                quad[2] = span.Sample(to, right, joinStart, joinEnd, rightMouth, rightMouth);
                quad[3] = span.Sample(from, right, joinStart, joinEnd, rightMouth, rightMouth);
                EmitRibbonPolygon(mesh, quad, x, z, center, lift, color);
            }

            static int Direction(RoadPoint step) => step.X < 0f ? 1 : step.X > 0f ? 2 : step.Z < 0f ? 4 : 8;
        }

        private Vector3 LocalRibbonPoint(RoadPoint point, int x, int z, Vector3 center, float lift)
        {
            float worldX = point.X * _cellSize, worldZ = point.Z * _cellSize;
            return new Vector3((point.X - x - 0.5f) * _cellSize,
                WorldTerrain.SurfaceY(worldX, worldZ, _cellSize) - center.y + lift,
                (point.Z - z - 0.5f) * _cellSize);
        }

        private void EmitRibbonPolygon(MeshBuilder mesh, ReadOnlySpan<RoadPoint> polygon, int x, int z,
            Vector3 center, float lift, Color32 color)
        {
            // Remove any portion inside a junction square, including wide shoulders that
            // reach a junction diagonally. Both meshes meet on the same terrain samples.
            _curves.TryGet(x, z, out var span);
            EmitOutside(polygon, 0);

            void EmitOutside(ReadOnlySpan<RoadPoint> points, int after)
            {
                if (points.Length < 3) return;
                float minX = points[0].X, maxX = minX, minZ = points[0].Z, maxZ = minZ;
                foreach (RoadPoint p in points)
                {
                    minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
                    minZ = Math.Min(minZ, p.Z); maxZ = Math.Max(maxZ, p.Z);
                }
                for (int ix = Math.Max(0, (int)Math.Floor(minX)); ix <= (int)Math.Floor(maxX); ix++)
                for (int iz = Math.Max(0, (int)Math.Floor(minZ)); iz <= (int)Math.Floor(maxZ); iz++)
                {
                    int key = CitySimulation.CellIndex(ix, iz) + 1;
                    if (key <= after || minX >= ix + 1 || maxX <= ix || minZ >= iz + 1 || maxZ <= iz ||
                        !CutsRibbon(ix, iz)) continue;

                    Span<RoadPoint> remaining = stackalloc RoadPoint[points.Length + 4];
                    Span<RoadPoint> inside = stackalloc RoadPoint[remaining.Length];
                    Span<RoadPoint> outside = stackalloc RoadPoint[remaining.Length];
                    points.CopyTo(remaining);
                    int count = points.Length;
                    for (int edge = 0; edge < 4 && count >= 3; edge++)
                    {
                        bool useX = edge < 2, positive = edge % 2 == 0;
                        float boundary = (useX ? ix : iz) + (positive ? 0 : 1);
                        int countInside = RoadRibbonClip.HalfPlane(remaining.Slice(0, count), inside, useX, boundary, positive);
                        int countOutside = RoadRibbonClip.HalfPlane(remaining.Slice(0, count), outside, useX, boundary, !positive);
                        EmitOutside(outside.Slice(0, countOutside), key);
                        inside.Slice(0, countInside).CopyTo(remaining);
                        count = countInside;
                    }
                    return;
                }

                AddGroundRibbon(mesh, points, x, z, center, lift, color);
            }

            bool CutsRibbon(int ix, int iz) => _curves.TryEndTile(ix, iz, out _) || _curves.IsJunction(ix, iz) && !_curves.HasStreetSurface(ix, iz) ||
                span != null && _curves.TryGetStreetCorner(ix, iz, out var corner) && corner.Contains(span.Arc) &&
                !_curves.TryEndTile(corner.X,corner.Z,out _);
        }

        private void AddGroundRibbon(MeshBuilder mesh, ReadOnlySpan<RoadPoint> points, int x, int z,
            Vector3 center, float lift, Color32 color)
        {
            float minX = points[0].X, maxX = minX, minZ = points[0].Z, maxZ = minZ;
            foreach (RoadPoint point in points)
            {
                minX = Math.Min(minX, point.X); maxX = Math.Max(maxX, point.X);
                minZ = Math.Min(minZ, point.Z); maxZ = Math.Max(maxZ, point.Z);
            }
            int left = Mathf.FloorToInt(minX), right = Mathf.CeilToInt(maxX) - 1;
            int bottom = Mathf.FloorToInt(minZ), top = Mathf.CeilToInt(maxZ) - 1;
            bool sloped = false;
            for (int ix = left; !sloped && ix <= right; ix++)
            for (int iz = bottom; !sloped && iz <= top; iz++)
                sloped = WorldTerrain.IsSlope(ix, iz);

            if (!sloped)
            {
                Vector3 a = LocalRibbonPoint(points[0], x, z, center, lift);
                for (int i = 2; i < points.Length; i++)
                {
                    RoadPoint ab = points[i - 1] - points[0], ac = points[i] - points[0];
                    if (Math.Abs(ab.X * ac.Z - ab.Z * ac.X) < 1e-7f) continue;
                    AddTriangle(a, LocalRibbonPoint(points[i - 1], x, z, center, lift),
                        LocalRibbonPoint(points[i], x, z, center, lift), points[0], points[i - 1], points[i]);
                }
                return;
            }

            for (int ix = left; ix <= right; ix++)
            for (int iz = bottom; iz <= top; iz++)
            {
                TerrainPatch patch = WorldTerrain.GetSurface(ix, iz);
                bool detailed = CitySimulation.IsInBounds(ix, iz) &&
                    (_city.GetCell(ix, iz).Type != CellType.Empty ||
                        _details[ix / ChunkSize, iz / ChunkSize] == ChunkDetail.Full);
                int divisions = GroundDivisions(patch, detailed);
                RoadRibbonClip.DrapeOverTile(points, patch, ix, iz, divisions, Emit);
            }

            void Emit(RoadPoint a, RoadPoint b, RoadPoint c, float ay, float by, float cy) =>
                AddTriangle(Position(a, ay), Position(b, by), Position(c, cy), a, b, c);

            // Keep the height of each ground face, with continuous lighting across its edges.
            void AddTriangle(Vector3 a, Vector3 b, Vector3 c, RoadPoint pa, RoadPoint pb, RoadPoint pc) =>
                mesh.AddTriangleColors(a, b, c, color, color, color, Vector3.up,
                    normals: (Normal(pa), Normal(pb), Normal(pc)));

            Vector3 Normal(RoadPoint p)
            {
                int ix = Mathf.FloorToInt(p.X), iz = Mathf.FloorToInt(p.Z);
                return NaturalGroundNormal(ix, iz, p.X - ix, p.Z - iz);
            }

            Vector3 Position(RoadPoint p, float height) => new Vector3((p.X - x - .5f) * _cellSize,
                height - center.y + lift, (p.Z - z - .5f) * _cellSize);
        }
    }
}
