using System;
using UnityEngine;

namespace XCity
{
    internal sealed partial class CityChunkRenderer
    {
        private static readonly float DiamondBankLane = RoadHalfWidthRatio(RoadType.Street);
        private const float DiamondBankCap = .26f;
        private const float DiamondJoinRise = .38f;
        private const float DiamondDeckRim = .47f;
        private const float DiamondTileJoinTolerance = .002f;

        private bool AddTerminalDiamondBank(MeshBuilder mesh, Vector3 center, TerrainPatch surface,
            int x, int z, RoadConnections links, RoadPoint outward)
        {
            var inward = RoadCatalog.Direction(-(int)outward.X, -(int)outward.Z);
            if ((links & ~inward) != RoadConnections.None) return false;

            mesh.SetFrame(center, 0);
            mesh.WetSurface = false;
            var cell = _city.GetCell(x, z);
            AddSlopedGround(mesh, surface, _infoView ? GetInfoGroundColor(cell, x, z) : GetNaturalGroundColor(x, z));
            mesh.WetSurface = true;
            Color32 asphalt = GetRoadColor(x, z);
            mesh.AddQuad(Point(-.5f, -DiamondBankLane), Point(0f, -DiamondBankLane),
                Point(0f, DiamondBankLane), Point(-.5f, DiamondBankLane), Vector3.up, asphalt);

            const int segments = 16;
            Vector3 previous = Point(0f, -DiamondBankLane);
            for (int i = 1; i <= segments; i++)
            {
                float angle = Mathf.PI * i / segments;
                Vector3 next = Point(DiamondBankCap * Mathf.Sin(angle), -DiamondBankLane * Mathf.Cos(angle));
                mesh.AddTriangle(Point(0f, 0f), previous, next, Vector3.up, asphalt);
                previous = next;
            }
            return true;

            Vector3 Point(float along, float across)
            {
                var p = outward * along + outward.Right * across;
                return new Vector3(p.X * _cellSize, RoadY, p.Z * _cellSize);
            }
        }

        private static void DiamondVisualQuad(DiamondRamp ramp, int step, Span<RoadPoint> quad,
            int marking = 0)
        {
            float from = ramp.Length * step / DiamondInterchange.RampSteps;
            float to = ramp.Length * (step + 1) / DiamondInterchange.RampSteps;
            var a = ramp.Sample(from, out var first, out _, out _);
            var b = ramp.Sample(to, out var last, out _, out _);
            float aw = Width(from), bw = Width(to);
            float left = marking == 0 ? -1f : marking * .94f - .031f;
            float right = marking == 0 ? 1f : marking * .94f + .031f;
            quad[0] = a + first.Right * (aw * left);
            quad[1] = a + first.Right * (aw * right);
            quad[2] = b + last.Right * (bw * right);
            quad[3] = b + last.Right * (bw * left);

            float Width(float distance)
            {
                float toBank = ramp.Entrance ? distance : ramp.Length - distance;
                float progress = Mathf.Clamp01(toBank / (1.5f * ElevatedHighway.TileSize));
                return Mathf.SmoothStep(DiamondBankLane - DiamondRamp.StreetLane - .007f, DiamondRamp.HalfWidth, progress);
            }
        }

        private static bool DiamondCoversPoint(DiamondInterchange diamond, RoadPoint point)
        {
            if (!diamond.RampTiles.TryGetValue(CitySimulation.CellIndex((int)point.X, (int)point.Z), out var slices))
                return false;
            Span<RoadPoint> quad = stackalloc RoadPoint[4];
            foreach (var (ramp, step) in slices)
            {
                DiamondVisualQuad(ramp, step, quad);
                if (RoadRibbonClip.Contains(quad, point)) return true;
            }
            return false;
        }

        internal void BuildCardDiamond(Mesh mesh, DiamondInterchange diamond)
        {
            _surface.Clear();
            for (int dx = -14; dx <= 14; dx++)
            for (int dz = -9; dz <= 9; dz++)
            {
                int x = diamond.Saved.x + dx, z = diamond.Saved.z + dz;
                CityCell cell = _city.GetCell(x, z);
                var center = new Vector3(dx * _cellSize, WorldTerrain.SurfaceY(x, z), dz * _cellSize);
                AddDiamondRamps(_surface, x, z, center);
                bool hasDeck = _city.TryGetOverpassProfile(x, z, out var deck);
                if (hasDeck)
                {
                    var bridgeCenter = new Vector3(center.x, 0f, center.z);
                    AddBridge(bridgeCenter, deck, full: false, emitScenery: false, x, z);
                    AddRoadDetails(_surface, bridgeCenter, x, z, cell, deck);
                }
                if (cell.Type != CellType.Road) continue;
                if (cell.RoadType == RoadType.Highway)
                    AddHighwaySurface(_surface, x, z, center, near: true, lamps: false);
                else if (!hasDeck)
                    AddStreet(_surface, center, WorldTerrain.GetSurface(x, z), x, z, false);
            }
            _surface.ApplyTo(mesh);
            _surface.Clear();
        }

        private void AddDiamondRamps(MeshBuilder mesh, int x, int z, Vector3 center)
        {
            var diamond = _city.DiamondAt(x, z);
            if (diamond == null || !diamond.RampTiles.TryGetValue(CitySimulation.CellIndex(x, z), out var slices)) return;
            if (diamond.Elevated)
            {
                AddElevatedDiamondRamps(mesh, diamond, slices, x, z, center);
                return;
            }
            mesh.SetFrame(center, 0);
            mesh.WetSurface = true;
            bool alongZ = diamond.Dx != 0;
            int bridgeX = alongZ ? diamond.Saved.x : x;
            int bridgeZ = alongZ ? z : diamond.Saved.z;
            bool approach = diamond.TryBridgeProfile(bridgeX, bridgeZ, out var profile) &&
                (profile.Index == 0 || profile.Index == profile.Count - 1);
            bool onBridge = x == bridgeX && z == bridgeZ && diamond.TryBridgeProfile(x, z, out _);
            float crossCenter = (alongZ ? bridgeX : bridgeZ) + .5f;
            float alongStart = alongZ ? z : x;
            var geometry = _city.Highways[diamond.Highway];
            Color32 asphalt = GetRoadColor(x, z);
            foreach (var (ramp, step) in slices)
            {
                Draw(ramp, step, 0, RoadY - .006f, asphalt);
                if (_infoView) continue;
                for (int side = -1; side <= 1; side += 2)
                    Draw(ramp, step, side, PaintY + .003f, Paint);
            }
            mesh.WetSurface = false;

            void Draw(DiamondRamp ramp, int step, int marking, float rise, Color32 color)
            {
                Span<RoadPoint> quad = stackalloc RoadPoint[4];
                Span<RoadPoint> clip = stackalloc RoadPoint[8];
                DiamondVisualQuad(ramp, step, quad, marking);
                int count = approach && marking == 0 ? ClipApronTile(quad, clip) :
                    HighwayGeometry.ClipToTile(quad, x, z, clip);
                if (count < 3) return;
                if (marking != 0)
                {
                    RoadPoint middle = default;
                    for (int i = 0; i < count; i++) middle += clip[i];
                    middle /= count;
                    float across = diamond.Dx != 0 ? middle.X - x - .5f : middle.Z - z - .5f;
                    if (Math.Abs(across) < DiamondBankLane && (onBridge || diamond.TryBankOutward(x, z, out _)) ||
                        HighwayRibbonContains(geometry, middle)) return;
                }
                if (!approach)
                {
                    Emit(clip.Slice(0, count), rise, color, marking);
                    return;
                }

                // Divide the ramp at the same stations as the bridge. The bridge is
                // the only surface inside its rim, and the ramp meets it edge to edge.
                Span<RoadPoint> from = stackalloc RoadPoint[10];
                Span<RoadPoint> segment = stackalloc RoadPoint[12];
                Span<RoadPoint> outside = stackalloc RoadPoint[14];
                for (int i = 0; i < BridgeProfile.OverpassSlices; i++)
                {
                    float start = alongStart + i / (float)BridgeProfile.OverpassSlices;
                    float end = alongStart + (i + 1f) / BridgeProfile.OverpassSlices;
                    if (marking == 0 && i == 0) start -= DiamondTileJoinTolerance;
                    if (marking == 0 && i == BridgeProfile.OverpassSlices - 1) end += DiamondTileJoinTolerance;
                    int n = RoadRibbonClip.HalfPlane(clip.Slice(0, count), from, !alongZ, start, true);
                    if (n < 3) continue;
                    n = RoadRibbonClip.HalfPlane(from.Slice(0, n), segment, !alongZ, end, false);
                    if (n < 3) continue;
                    var piece = segment.Slice(0, n);
                    if (!onBridge)
                    {
                        Emit(piece, rise, color, marking);
                        continue;
                    }
                    int left = RoadRibbonClip.HalfPlane(piece, outside, alongZ, crossCenter - DiamondDeckRim, false);
                    Emit(outside.Slice(0, left), rise, color, marking);
                    int right = RoadRibbonClip.HalfPlane(piece, outside, alongZ, crossCenter + DiamondDeckRim, true);
                    Emit(outside.Slice(0, right), rise, color, marking);
                }
            }

            int ClipApronTile(ReadOnlySpan<RoadPoint> polygon, Span<RoadPoint> result)
            {
                // A small overlap along the flat tile join seals raster gaps between separately baked meshes.
                Span<RoadPoint> buffer = stackalloc RoadPoint[8];
                float px = alongZ ? 0f : DiamondTileJoinTolerance;
                float pz = alongZ ? DiamondTileJoinTolerance : 0f;
                int n = RoadRibbonClip.HalfPlane(polygon, buffer, true, x - px, true);
                if (n < 3) return 0;
                n = RoadRibbonClip.HalfPlane(buffer.Slice(0, n), result, true, x + 1 + px, false);
                if (n < 3) return 0;
                n = RoadRibbonClip.HalfPlane(result.Slice(0, n), buffer, false, z - pz, true);
                return n < 3 ? 0 : RoadRibbonClip.HalfPlane(buffer.Slice(0, n), result, false, z + 1 + pz, false);
            }

            void Emit(ReadOnlySpan<RoadPoint> polygon, float rise, Color32 color, int marking)
            {
                if (polygon.Length < 3) return;
                var a = polygon[0];
                Vector3 origin = Vertex(a, rise, marking);
                Vector3 normal = Normal(a, marking);
                for (int i = 2; i < polygon.Length; i++)
                {
                    var b = polygon[i - 1];
                    var c = polygon[i];
                    if (Math.Abs(RoadPoint.Dot(c - a, (b - a).Right)) < 1e-7f) continue;
                    mesh.AddTriangleColors(origin, Vertex(b, rise, marking), Vertex(c, rise, marking),
                        color, color, color, Vector3.up, normals: (normal, Normal(b, marking), Normal(c, marking)));
                }
            }

            Vector3 Vertex(RoadPoint p, float rise, int marking) =>
                new Vector3((p.X - x - .5f) * _cellSize, diamond.Height - center.y + rise + ApronLift(p, marking),
                    (p.Z - z - .5f) * _cellSize);

            Vector3 Normal(RoadPoint p, int marking)
            {
                if (!approach) return Vector3.up;
                const float sample = .0125f;
                var dx = new RoadPoint(sample, 0f);
                var dz = new RoadPoint(0f, sample);
                float scale = 1f / (2f * sample * _cellSize);
                return new Vector3((ApronLift(p - dx, marking) - ApronLift(p + dx, marking)) * scale, 1f,
                    (ApronLift(p - dz, marking) - ApronLift(p + dz, marking)) * scale).normalized;
            }

            float ApronLift(RoadPoint p, int marking)
            {
                float along = alongZ ? p.Z : p.X;
                float lateral = Mathf.Abs((alongZ ? p.X : p.Z) - crossCenter);
                float deckEnd = (CitySimulation.OverpassLength - 1f) * .5f;
                float axisCenter = (alongZ ? diamond.Saved.z : diamond.Saved.x) + .5f;
                float bankDistance = Mathf.Abs(Mathf.Abs(along - axisCenter) - deckEnd);
                // Keep the asphalt flush just outside the street width on both sides of the tile joint.
                float bankBias = marking == 0 ? .006f * (1f - Mathf.InverseLerp(0f, .08f, bankDistance)) *
                    Mathf.InverseLerp(DiamondBankLane, DiamondDeckRim, lateral) : 0f;
                if (!approach) return bankBias;
                float t = Mathf.Clamp01(along - alongStart) * BridgeProfile.OverpassSlices;
                int slice = Mathf.Min((int)t, BridgeProfile.OverpassSlices - 1);
                float grade = Mathf.Lerp(profile.HeightAt(slice / (float)BridgeProfile.OverpassSlices),
                    profile.HeightAt((slice + 1f) / BridgeProfile.OverpassSlices), t - slice) - diamond.Height;
                float seam = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(DiamondDeckRim, DiamondDeckRim + .65f, lateral));
                float innerHeight = Mathf.Max(profile.Start, profile.End) - diamond.Height;
                float rise = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(DiamondJoinRise, innerHeight, grade));
                // At both tile boundaries the ramp must return to its original height.
                float surfaceBias = marking == 0 ? .006f * Mathf.InverseLerp(0f, .018f, grade) : 0f;
                return grade * seam * rise + Mathf.Max(bankBias, surfaceBias * seam * rise);
            }
        }

        private void AddElevatedDiamondRamps(MeshBuilder mesh, DiamondInterchange diamond,
            System.Collections.Generic.List<(DiamondRamp Ramp, int Step)> slices, int x, int z, Vector3 center)
        {
            mesh.SetFrame(center, 0);
            mesh.WetSurface = true;
            var geometry = _city.ElevatedHighways[diamond.Highway].Geometry;
            Color32 roadColor = GetRoadColor(x, z);
            var edge = new Color32(126, 141, 146, 255);
            var concrete = new Color32(136, 140, 138, 255);
            bool onHighway = _city.ElevatedHighwayAt(x, z) == diamond.Highway;
            bool onUnderpass = diamond.IsUnderpassTile(x, z);

            Span<RoadPoint> wallQuad = stackalloc RoadPoint[4];
            int midStep = DiamondInterchange.RampSteps / 2;

            foreach (var (ramp, step) in slices)
            {
                float from = ramp.Length * step / DiamondInterchange.RampSteps;
                float to = ramp.Length * (step + 1) / DiamondInterchange.RampSteps;
                float mid = (from + to) * .5f;
                RoadPoint a = ramp.Sample(from, out var first, out float hFrom, out float grade);
                RoadPoint b = ramp.Sample(to, out var last, out float hTo, out _);
                float hMid = (hFrom + hTo) * .5f;
                float blend = Mathf.Clamp01((hMid - ramp.GroundHeight) / Math.Max(0.01f, ramp.DeckHeight - ramp.GroundHeight));
                var asphalt = Color32.Lerp(roadColor, HighwayDeckAsphalt, blend);
                Vector3 upNormal = new Vector3(-first.X * grade, 1f, -first.Z * grade).normalized;

                DrawSlopedStrip(0, RoadY - .006f, asphalt, upNormal);

                if (!_infoView)
                {
                    for (int side = -1; side <= 1; side += 2)
                        DrawSlopedStrip(side, PaintY + .003f, Paint, upNormal, checkOverlap: true);
                }

                bool inTaper = ramp.Entrance ? mid > ramp.RampLength : mid < ramp.TaperLength;
                if (hMid - center.y >= .42f && !inTaper)
                {
                    DrawSlopedStrip(0, -ElevatedHighway.DeckThickness, concrete, Vector3.down);
                    DiamondVisualQuad(ramp, step, wallQuad, 0);
                    RoadPoint aLeft = wallQuad[0], aRight = wallQuad[1], bRight = wallQuad[2], bLeft = wallQuad[3];
                    RoadPoint leftOut = first.Right * -1f;
                    DrawSideWall(aLeft, bLeft, leftOut, -ElevatedHighway.DeckThickness, RoadY, concrete);
                    DrawSideWall(aRight, bRight, first.Right, -ElevatedHighway.DeckThickness, RoadY, concrete);
                    DrawSideWall(aLeft, bLeft, leftOut, RoadY, RoadY + .27f, edge);
                    DrawSideWall(aRight, bRight, first.Right, RoadY, RoadY + .27f, edge);
                }

                if (step == midStep && !onHighway && !onUnderpass && hMid - center.y >= .75f)
                {
                    RoadPoint p = ramp.Sample(mid, out _, out float ph, out _);
                    int px = (int)Math.Floor(p.X), pz = (int)Math.Floor(p.Z);
                    if (px == x && pz == z)
                    {
                        float pierH = ph - center.y - ElevatedHighway.DeckThickness;
                        if (pierH > .2f)
                        {
                            Vector3 col = new Vector3((p.X - x - .5f) * _cellSize, pierH * .5f, (p.Z - z - .5f) * _cellSize);
                            mesh.AddBox(col, new Vector3(.68f, pierH, .68f), concrete, concrete);
                        }
                    }
                }

                void DrawSlopedStrip(int marking, float lift, Color32 color, Vector3 normal, bool checkOverlap = false)
                {
                    Span<RoadPoint> quad = stackalloc RoadPoint[4];
                    Span<RoadPoint> clipped = stackalloc RoadPoint[8];
                    DiamondVisualQuad(ramp, step, quad, marking);
                    int count = HighwayGeometry.ClipToTile(quad, x, z, clipped);
                    if (count < 3) return;
                    if (checkOverlap)
                    {
                        RoadPoint centroid = default;
                        for (int i = 0; i < count; i++) centroid += clipped[i];
                        centroid /= count;
                        if (HighwayRibbonContains(geometry, centroid)) return;
                    }
                    Vector3 v0 = SlopedVertex(clipped[0], lift);
                    for (int i = 2; i < count; i++)
                    {
                        RoadPoint e1 = clipped[i - 1] - clipped[0];
                        if (Math.Abs(RoadPoint.Dot(clipped[i] - clipped[0], e1.Right)) < 1e-7f) continue;
                        mesh.AddTriangle(v0, SlopedVertex(clipped[i - 1], lift), SlopedVertex(clipped[i], lift), normal, color);
                    }
                }

                void DrawSideWall(RoadPoint p0, RoadPoint p1, RoadPoint outward, float bottom, float top, Color32 color)
                {
                    if ((int)Math.Floor((p0.X + p1.X) * .5f) != x || (int)Math.Floor((p0.Z + p1.Z) * .5f) != z) return;
                    Vector3 n = new Vector3(outward.X, 0f, outward.Z).normalized;
                    mesh.AddQuad(SlopedVertex(p0, bottom), SlopedVertex(p1, bottom),
                        SlopedVertex(p1, top), SlopedVertex(p0, top), n, color);
                }

                Vector3 SlopedVertex(RoadPoint p, float lift)
                {
                    float after = Math.Max(0f, RoadPoint.Dot(p - a, first));
                    float before = Math.Max(0f, RoadPoint.Dot(b - p, last));
                    float frac = after / Math.Max(.00001f, after + before);
                    float y = Mathf.Lerp(hFrom, hTo, frac) - center.y + lift;
                    return new Vector3((p.X - x - .5f) * _cellSize, y, (p.Z - z - .5f) * _cellSize);
                }
            }
            mesh.WetSurface = false;
        }
    }
}
