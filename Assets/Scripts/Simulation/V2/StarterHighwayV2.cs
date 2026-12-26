using System;
using System.Collections.Generic;
using static XCity.V2.RoadIntersectionMath;

namespace XCity.V2
{
    /// <summary>
    /// Deterministically selects and installs one starter highway from a map-edge gate
    /// into the inland start area, with a diamond interchange where the terrain has room.
    /// </summary>
    public static class StarterHighwayV2
    {
        private const float EdgeInset = 2f;
        private const float GateStubLength = 64f;
        private const float DiamondHalfLength = 178f;
        private const float FallbackHalfLength = 100f;
        private const float TargetSegmentLength = 200f;
        private const float SafeHighwayGrade = 0.058f;
        private const float MaxHighwayGrade = 0.068f;
        private const float SafeTurnRadius = 72f;
        private const float BridgeWaterClearance = 3.2f;
        private const float BridgeDeckMinimumY = 4.5f;
        private const float StartClearanceRadius = 18f;
        private const float EdgeMargin = 12f;
        private const float LateralMargin = 112f;

        // The wider offsets keep the interchange clear of the central river on small islands.
        private static readonly float[] DiamondInlandOffsets = { 0f, 64f, 128f, 192f };
        private static readonly float[] StreetInlandOffsets = { 0f };
        private static readonly int[] LateralOffsets = { -3, -2, 2, 3, -1, 1, -4, 4, -6, 6 };

        private sealed class RoutePlan
        {
            public Vec3[] Knots;
            public CubicBezier3D[] Curves;
            public RoadElevationMode[] Elevations;
            public CubicBezier3D Continuation;
            public DiamondAccess Diamond;
            public double Cost;
        }

        private sealed class DiamondAccess
        {
            public CubicBezier3D[] Streets;
            public float NearAnchor, FarAnchor;
            public (CubicBezier3D[] Pieces, bool NearGate, int Terminal, bool Exit)[] Ramps;
        }

        public static bool HasMapGate(RoadNetworkV2 roads)
        {
            if (roads == null || roads.NodeCount == 0) return false;
            var nodes = new List<EntityId>(roads.NodeCount);
            roads.CopyNodeIds(nodes);
            for (int i = 0; i < nodes.Count; i++)
                if (roads.TryGetNode(nodes[i], out var node) && node.IsMapGate)
                    return true;
            return false;
        }

        public static bool TryInstall(MapSpec map, ContinuousHeightmap terrain, RoadNetworkV2 roads,
            BuildingManagerV2 buildings = null, ZoneStripSystem zones = null, RailNetworkV2 rails = null)
        {
            if (terrain == null || roads == null || HasMapGate(roads)) return false;

            bool realTerrain = terrain.TerrainRevision == RealTerrainCatalog.Revision;
            foreach (bool diamond in new[] { true, false })
            {
                if (realTerrain)
                {
                    var alternatives = new List<RoutePlan>();
                    SelectBestRoute(map, terrain, diamond, alternatives);
                    alternatives.Sort((a, b) => a.Cost.CompareTo(b.Cost));
                    foreach (var candidate in alternatives)
                        if (IsRouteClear(candidate, roads, buildings, zones, rails))
                            return CommitPlan(candidate, terrain, roads);
                    continue;
                }

                var plan = SelectBestRoute(map, terrain, diamond);
                if (plan == null) continue;
                return IsRouteClear(plan, roads, buildings, zones, rails) && CommitPlan(plan, terrain, roads);
            }
            return TryInstallCoastalApproach(terrain, roads, buildings, zones, rails);
        }

        // A small island may have room for a surface street but not a pair of ramps.
        // In that case terminate the highway in a straight, two-way road transition.
        private static bool TryInstallCoastalApproach(ContinuousHeightmap terrain, RoadNetworkV2 roads,
            BuildingManagerV2 buildings, ZoneStripSystem zones, RailNetworkV2 rails)
        {
            float size = terrain.WorldSize;
            Vec2 start = terrain.StartPosition;
            if (start.LengthSq == 0) start = new Vec2(size * .5f, size * .5f);
            var highway = RoadProfile.Get(RoadKind.Highway);
            var street = RoadProfile.Get(RoadKind.Street);
            var hits = new List<EntityId>();
            var crossings = new List<CurveIntersection>();
            foreach (int axis in new[] { 0, 1 })
            foreach (int sign in new[] { 1, -1 })
            foreach (float offset in new[] { 40f, -40f, 56f, -56f })
            {
                float cross = (axis == 0 ? start.Z : start.X) + offset;
                if (cross < highway.HalfWidth || cross > size - highway.HalfWidth) continue;
                float gate = sign > 0 ? EdgeInset : size - EdgeInset;
                float approach = (axis == 0 ? start.X : start.Z) - sign * 16;
                float span = Math.Abs(approach - gate);
                int segments = (int)Math.Ceiling(span / 32f);
                if (segments < 3) continue;
                var points = new Vec3[segments + 1];
                var modes = new RoadElevationMode[segments];
                var finish = ToWorld(axis, approach + sign * 52, cross);
                var join = ToWorld(axis, approach, cross);
                float joinY = terrain.SampleHeight(join.X, join.Z);
                var local = CubicBezier3D.Line(new Vec3(join.X, joinY, join.Z),
                    new Vec3(finish.X, terrain.SampleHeight(finish.X, finish.Z), finish.Z));
                if (!IsAccessCurveValid(terrain, size, start, local, street)) continue;
                float spacing = span / segments;
                float rise = spacing * SafeHighwayGrade;
                var required = new float[segments + 1];
                for (int i = 0; i < segments; i++)
                {
                    float a = gate + sign * (i * spacing), b = gate + sign * ((i + 1) * spacing);
                    // Bound the entire road surface, including the two shoulders.
                    for (int n = 0; n <= 8; n++)
                    for (int side = -1; side <= 1; side++)
                    {
                        var p = ToWorld(axis, a + (b - a) * n / 8f, cross + side * highway.HalfWidth);
                        float ground = terrain.SampleHeight(p.X, p.Z);
                        if (ground < 0) modes[i] = RoadElevationMode.Bridge;
                        float deck = ground < 0 ? BridgeDeckMinimumY : ground - .35f;
                        required[i] = Math.Max(required[i], deck - rise * n / 8f);
                        required[i + 1] = Math.Max(required[i + 1], deck - rise * (8 - n) / 8f);
                    }
                }
                for (int i = 1; i <= segments; i++) required[i] = Math.Max(required[i], required[i - 1] - rise);
                if (required[segments] > joinY) continue;
                required[segments] = joinY;
                for (int i = segments - 1; i >= 0; i--) required[i] = Math.Max(required[i], required[i + 1] - rise);
                for (int i = 0; i <= segments; i++)
                {
                    var p = i == segments ? join : ToWorld(axis, gate + sign * (i * spacing), cross);
                    points[i] = new Vec3(p.X, required[i], p.Z);
                }

                var curves = new CubicBezier3D[segments];
                bool clear = IsCurveClear(local, street.HalfWidth, roads, buildings, zones, rails, hits, crossings);
                for (int i = 0; clear && i < segments; i++)
                {
                    var curve = curves[i] = CubicBezier3D.Line(points[i], points[i + 1]);
                    var mid = curve.Evaluate(.5f);
                    if (modes[i] != RoadElevationMode.Bridge && mid.Y - terrain.SampleHeight(mid.X, mid.Z) > 1.5f)
                        modes[i] = RoadElevationMode.Elevated;
                    for (int n = 0; clear && n <= 8; n++)
                    {
                        var p = curve.Evaluate(n / 8f);
                        for (int side = -1; side <= 1; side++)
                        {
                            var groundPoint = ToWorld(axis, axis == 0 ? p.X : p.Z, cross + side * highway.HalfWidth);
                            float ground = terrain.SampleHeight(groundPoint.X, groundPoint.Z);
                            if (ground < 0 ? p.Y < BridgeWaterClearance : p.Y < ground - 2f)
                                clear = false;
                        }
                    }
                    clear = clear && IsCurveClear(curve, highway.HalfWidth, roads, buildings, zones, rails, hits, crossings);
                }
                if (!clear) continue;

                roads.Execute(net =>
                {
                    var grading = new List<HeightEdit>();
                    var edits = new List<HeightEdit>();
                    EntityId previous = net.AddNode(points[0], isMapGate: true);
                    for (int i = 0; i < curves.Length; i++)
                        Add(curves[i], RoadKind.Highway, modes[i]);
                    Add(local, RoadKind.Street, RoadElevationMode.Ground);
                    net.AttachGrading(terrain, new TerrainPatchDiff(grading));

                    void Add(CubicBezier3D curve, RoadKind kind, RoadElevationMode mode)
                    {
                        EntityId next = net.AddNode(curve.P3);
                        var id = net.AddEdge(previous, next, curve, kind, mode, RoadNetworkV2.StarterRoadFlag);
                        previous = next;
                        net.TryGetEdge(id, out var edge);
                        GradeStarterRoad(net, edge, terrain, grading, edits);
                    }
                });
                roads.ClearHistory();
                return true;
            }
            return false;
        }

        private static RoutePlan SelectBestRoute(MapSpec map, ContinuousHeightmap terrain, bool diamond, List<RoutePlan> alternatives = null)
        {
            float size = terrain.WorldSize;
            if (size < 512f) return null;

            Vec2 start = terrain.StartPosition;
            if (start.X <= 0f && start.Z <= 0f) start = new Vec2(size * .5f, size * .5f);

            int phase = (map.Seed & 1) == 0 ? 1 : -1;
            int seedEdgeOffset = ((map.Seed % 4) + 4) % 4;

            RoutePlan best = null;
            for (int e = 0; e < 4; e++)
            {
                int edgeIndex = (seedEdgeOffset + e) & 3;
                int axis = edgeIndex >> 1;
                int dir = (edgeIndex & 1) == 0 ? 1 : -1;
                for (int oi = 0; oi < LateralOffsets.Length; oi++)
                {
                    int offset = LateralOffsets[oi];
                    foreach (float inland in diamond ? DiamondInlandOffsets : StreetInlandOffsets)
                    for (int bend = 0; bend < 4; bend++)
                    {
                        RoutePlan candidate = EvaluateCandidate(terrain, size, start, axis, dir, offset, bend, phase, diamond, inland);
                        if (candidate == null) continue;
                        alternatives?.Add(candidate);
                        if (best == null || candidate.Cost < best.Cost)
                            best = candidate;
                    }
                }
            }
            return best;
        }

        private static RoutePlan EvaluateCandidate(ContinuousHeightmap terrain, float size, Vec2 start,
            int axis, int dir, int offset, int bend, int phase, bool diamond, float inland)
        {
            float edgeAlong = dir > 0 ? EdgeInset : size - EdgeInset;
            float startAlong = axis == 0 ? start.X : start.Z;
            float startAcross = axis == 0 ? start.Z : start.X;

            float halfLength = diamond ? DiamondHalfLength : FallbackHalfLength;
            float interchangeAcross = Math.Clamp(RoundToGrid(startAcross + offset * 48f), LateralMargin, size - LateralMargin);
            float minAlong = dir > 0 ? EdgeInset + GateStubLength + 120f + halfLength : halfLength + 80f;
            float maxAlong = dir > 0 ? size - halfLength - 80f : size - EdgeInset - GateStubLength - 120f - halfLength;
            if (minAlong > maxAlong) return null;
            float interchangeAlong = Math.Clamp(RoundToGrid(startAlong + dir * inland), minAlong, maxAlong);

            float preAlong = interchangeAlong - dir * halfLength;
            float endAlong = interchangeAlong + dir * halfLength;
            float distBeforeInterchange = Math.Abs(preAlong - edgeAlong);
            if (distBeforeInterchange < GateStubLength + 96f) return null;

            float middleSpan = distBeforeInterchange - GateStubLength;
            int middleSegments = Math.Max(1, (int)Math.Round(middleSpan / TargetSegmentLength));
            int segmentCount = 1 + middleSegments + 1; // gate stub + middle segments + interchange segment
            int knotCount = segmentCount + 1;

            var along = new float[knotCount];
            var across = new float[knotCount];

            along[0] = edgeAlong;
            along[1] = edgeAlong + dir * GateStubLength;
            for (int j = 1; j < middleSegments; j++)
                along[1 + j] = edgeAlong + dir * (GateStubLength + middleSpan * j / middleSegments);
            along[segmentCount - 1] = preAlong;
            along[segmentCount] = endAlong;

            // Gentle V1-style sine wave on interior knots; gate stub and interchange segment stay straight.
            across[segmentCount - 1] = interchangeAcross;
            across[segmentCount] = interchangeAcross;
            float amplitude = bend == 0 ? 0f : 16f + bend * 10f;
            for (int j = middleSegments - 1; j >= 1; j--)
            {
                double wave = Math.Sin(j * 0.97 + bend * 1.3);
                float desired = Math.Clamp(interchangeAcross + (float)Math.Round(phase * wave * amplitude),
                    LateralMargin, size - LateralMargin);
                float nextLen = Math.Abs(along[2 + j] - along[1 + j]);
                float maxShift = nextLen * nextLen / (6f * SafeTurnRadius);
                float nextAcross = across[2 + j];
                across[1 + j] = Math.Clamp(desired, nextAcross - maxShift, nextAcross + maxShift);
            }
            if (middleSegments == 1)
            {
                across[1] = interchangeAcross;
            }
            else
            {
                float firstLen = Math.Abs(along[2] - along[1]);
                float maxShift = firstLen * firstLen / (6f * SafeTurnRadius);
                double wave = Math.Sin(bend * 1.3);
                float desired = Math.Clamp(interchangeAcross + (float)Math.Round(phase * wave * amplitude),
                    LateralMargin, size - LateralMargin);
                across[1] = Math.Clamp(desired, across[2] - maxShift, across[2] + maxShift);
            }
            across[0] = across[1];

            // Fast check: highway access area must be on dry land.
            Vec2 icCenter = ToWorld(axis, interchangeAlong, interchangeAcross);
            if (!terrain.IsLand(icCenter.X, icCenter.Z)) return null;

            var segWater = new bool[segmentCount];
            var segMaxGround = new float[segmentCount];
            var segMinGround = new float[segmentCount];
            var segSlopeSum = new double[segmentCount];
            var segLen = new float[segmentCount];
            var highwayProfile = RoadProfile.Get(RoadKind.Highway);

            for (int i = 0; i < segmentCount; i++)
            {
                Vec2 p0 = ToWorld(axis, along[i], across[i]);
                Vec2 p3 = ToWorld(axis, along[i + 1], across[i + 1]);
                segLen[i] = Vec2.Distance(p0, p3);
                SampleHorizontalCorridor(terrain, axis, along[i], across[i], along[i + 1], across[i + 1],
                    highwayProfile.HalfWidth, out segWater[i], out segMinGround[i], out segMaxGround[i], out segSlopeSum[i]);
            }

            // The interchange and the street transition both require a dry, ground-level highway.
            if (segWater[segmentCount - 1]) return null;
            return TryBuildElevationAndInterchange(terrain, size, start, axis, dir, along, across,
                segWater, segMinGround, segMaxGround, segSlopeSum, segLen, icCenter, diamond);
        }

        private static RoutePlan TryBuildElevationAndInterchange(ContinuousHeightmap terrain, float size, Vec2 start,
            int axis, int dir, float[] along, float[] across, bool[] segWater, float[] segMinGround,
            float[] segMaxGround, double[] segSlopeSum, float[] segLen, Vec2 icCenter, bool diamond)
        {
            int segmentCount = segLen.Length;
            int knotCount = segmentCount + 1;
            int last = segmentCount - 1;
            var y = new float[knotCount];
            var ground = new float[knotCount];

            for (int k = 0; k < knotCount; k++)
            {
                Vec2 p = ToWorld(axis, along[k], across[k]);
                ground[k] = terrain.SampleHeight(p.X, p.Z);
                y[k] = ground[k] < 0f ? BridgeDeckMinimumY : ground[k];
            }

            float yA = Math.Max(0.4f, ground[last]);
            float yB = Math.Max(0.4f, ground[segmentCount]);
            float maxDiff = SafeHighwayGrade * 0.85f * segLen[last];
            if (Math.Abs(yB - yA) > maxDiff)
            {
                float avg = (yA + yB) * 0.5f;
                yA = Math.Clamp(yA, avg - maxDiff * 0.5f, avg + maxDiff * 0.5f);
                yB = Math.Clamp(yB, avg - maxDiff * 0.5f, avg + maxDiff * 0.5f);
            }
            y[last] = yA;
            y[segmentCount] = yB;

            // Relax knot heights to clear water, avoid burrowing into hills, and satisfy MaxGrade everywhere.
            for (int iter = 0; iter < 10; iter++)
            {
                for (int i = 0; i < segmentCount; i++)
                {
                    if (i == last) continue;
                    const int samples = 12;
                    for (int s = 0; s <= samples; s++)
                    {
                        float t = s / (float)samples;
                        Vec2 pt = EvalHorizontalS(axis, along[i], across[i], along[i + 1], across[i + 1], t);
                        float h = terrain.SampleHeight(pt.X, pt.Z);
                        float curY = y[i] + (y[i + 1] - y[i]) * t;
                        float required = h < 0f ? BridgeWaterClearance : (segWater[i] ? h + 1.5f : h - 0.6f);
                        if (curY >= required) continue;
                        float delta = required - curY;
                        if (i + 1 == last)
                            y[i] += delta / Math.Max(0.25f, 1f - t);
                        else if (t <= 0.35f)
                            y[i] += delta;
                        else if (t >= 0.65f)
                            y[i + 1] += delta;
                        else
                        {
                            y[i] += delta;
                            y[i + 1] += delta;
                        }
                    }
                }

                // Grade clamp pass: lift the lower endpoint so clearances are never reduced.
                for (int i = 0; i < segmentCount; i++)
                {
                    float maxDelta = SafeHighwayGrade * segLen[i];
                    if (y[i + 1] < y[i] - maxDelta) y[i + 1] = y[i] - maxDelta;
                    else if (y[i] < y[i + 1] - maxDelta) y[i] = y[i + 1] - maxDelta;
                }
                for (int i = segmentCount - 1; i >= 0; i--)
                {
                    float maxDelta = SafeHighwayGrade * segLen[i];
                    if (y[i + 1] < y[i] - maxDelta) y[i + 1] = y[i] - maxDelta;
                    else if (y[i] < y[i + 1] - maxDelta) y[i] = y[i + 1] - maxDelta;
                }
            }

            // Build quantized 3D knots and verify every highway curve against RoadBuilderV2 limits.
            var knots = new Vec3[knotCount];
            for (int k = 0; k < knotCount; k++)
            {
                Vec2 p = ToWorld(axis, along[k], across[k]);
                knots[k] = new Vec3(Q(p.X), Q(y[k]), Q(p.Z));
            }

            var curves = new CubicBezier3D[segmentCount];
            var elevations = new RoadElevationMode[segmentCount];
            var highwayProfile = RoadProfile.Get(RoadKind.Highway);

            for (int i = 0; i < segmentCount; i++)
            {
                CubicBezier3D curve = MakeSCurve(axis, knots[i], knots[i + 1]);
                if (!float.IsFinite(curve.Length) || curve.Length < 1f) return null;
                if (curve.MinHorizontalRadius() < highwayProfile.MinTurnRadius) return null;
                if (curve.MaxGrade() > MaxHighwayGrade) return null;

                // Ensure interior segments (except gate entry along border) stay inside world bounds.
                var bounds = curve.ComputeBounds2D(highwayProfile.HalfWidth);
                if (i > 0 && (bounds.MinX < 0f || bounds.MinZ < 0f || bounds.MaxX > size || bounds.MaxZ > size))
                    return null;
                if (i == 0 && (axis == 0
                    ? (bounds.MinZ < 0f || bounds.MaxZ > size)
                    : (bounds.MinX < 0f || bounds.MaxX > size)))
                    return null;

                // Keep StartPosition clear for player's first structures and sandbox tests.
                curve.ClosestPoint(start, out _, out float distToStartSq);
                float minClear = highwayProfile.HalfWidth + StartClearanceRadius;
                if (distToStartSq < minClear * minClear) return null;

                Vec3 mid = curve.Evaluate(0.5f);
                float midClearance = mid.Y - terrain.SampleHeight(mid.X, mid.Z);
                if (segWater[i])
                {
                    // Verify deck stays above water on every water sample.
                    for (int s = 0; s <= 12; s++)
                    {
                        Vec3 sample = curve.Evaluate(s / 12f);
                        if (!terrain.IsLand(sample.X, sample.Z) && sample.Y < 2.0f) return null;
                    }
                    elevations[i] = RoadElevationMode.Bridge;
                }
                else if (i != last && midClearance > 1.5f)
                {
                    elevations[i] = RoadElevationMode.Elevated;
                }
                else
                {
                    if (midClearance < -2.0f) return null;
                    elevations[i] = RoadElevationMode.Ground;
                }
                curves[i] = curve;
            }

            if (!TryPlanAccess(terrain, size, start, curves[last], diamond, out var continuation, out var access))
                return null;

            double cost = Vec2.Distance(XZ(continuation.P3), start);
            bool previousRaised = false;
            double totalLength = 0;
            for (int i = 0; i < segmentCount; i++)
            {
                float len = curves[i].Length;
                totalLength += len;
                bool raised = elevations[i] != RoadElevationMode.Ground;
                if (elevations[i] == RoadElevationMode.Bridge)
                    cost += len * 1.45 + (previousRaised ? 0 : 96);
                else if (elevations[i] == RoadElevationMode.Elevated)
                    cost += len * 0.65 + (previousRaised ? 0 : 48);
                else
                    cost += (segMaxGround[i] - segMinGround[i]) * 8.0 + (segSlopeSum[i] / 17.0) * 120.0;
                previousRaised = raised;
            }
            cost += Vec2.Distance(icCenter, start) * 1.1;
            cost += totalLength * 0.25;
            if (terrain.Resources != null)
            {
                Vec2 gate = XZ(knots[0]);
                Vec2 outside = (gate - XZ(knots[1])).Normalized;
                float shoulder = highwayProfile.HalfWidth;
                float previousDeck = knots[0].Y;
                for (int i = 1; i <= 6; i++)
                {
                    var section = gate + outside * (i * 16);
                    float natural = terrain.NaturalHeight(section);
                    float edgeA = terrain.NaturalHeight(section + outside.PerpRight * shoulder);
                    float edgeB = terrain.NaturalHeight(section - outside.PerpRight * shoulder);
                    if (Math.Min(natural, Math.Min(edgeA, edgeB)) < 0) cost += 22;
                    float deck = Math.Max(0, Math.Max(natural, Math.Max(edgeA, edgeB)));
                    cost += Math.Max(0, Math.Abs(deck - previousDeck) - 16 * SafeHighwayGrade) * 8;
                    previousDeck = deck;
                }
            }

            return new RoutePlan
            {
                Knots = knots,
                Curves = curves,
                Elevations = elevations,
                Continuation = continuation,
                Diamond = access,
                Cost = cost
            };
        }

        private static bool TryPlanAccess(ContinuousHeightmap terrain, float size, Vec2 start,
            CubicBezier3D highway, bool diamond, out CubicBezier3D continuation, out DiamondAccess access)
        {
            continuation = default;
            access = null;
            var axis = XZ(highway.P3 - highway.P0).Normalized;
            var right = axis.PerpRight;
            var mid = highway.Evaluate(.5f);
            var street = RoadProfile.Get(RoadKind.Street);
            var main = RoadProfile.Get(RoadKind.Highway);
            var ramp = RoadProfile.Get(RoadKind.HighwayRamp);
            var continuationProfile = diamond ? RoadProfile.Get(RoadKind.Avenue) : street;
            var end = XZ(highway.P3);
            foreach (float length in new[] { 64f, 48f, 36f })
            {
                var candidate = CubicBezier3D.Line(highway.P3, Ground(end + axis * length));
                if (!IsAccessCurveValid(terrain, size, start, candidate, continuationProfile)) continue;
                continuation = candidate;
                break;
            }
            if (continuation.Length == 0) return false;
            if (!diamond) return true;

            const float overpassClearance = 4.65f;
            float deckY = Math.Max(highway.Evaluate(.48f).Y, highway.Evaluate(.52f).Y) +
                overpassClearance + RoadBuilderV2.BridgeDeckThickness;
            foreach (float side in new[] { 84f, 88f, 92f, 80f, 74f })
            {
                float deckHalf = main.HalfWidth + 5;
                // Ground stubs on both approaches keep the ramp terminals at grade.
                var points = new[]
                {
                    GroundAt(-side - 23), GroundAt(-side), GroundAt(-side + 18),
                    At(-deckHalf, deckY), At(deckHalf, deckY),
                    GroundAt(side - 18), GroundAt(side), GroundAt(side + 23)
                };
                var streets = new CubicBezier3D[points.Length - 1];
                for (int i = 0; i < streets.Length; i++)
                {
                    var leg = CubicBezier3D.Line(points[i], points[i + 1]);
                    streets[i] = i is 2 or 4
                        ? new CubicBezier3D(leg.P0, new Vec3(leg.P1.X, leg.P0.Y, leg.P1.Z),
                            new Vec3(leg.P2.X, leg.P3.Y, leg.P2.Z), leg.P3)
                        : leg;
                }
                if (Array.Exists(streets, leg => !IsAccessCurveValid(terrain, size, start, leg, street))) continue;

                float nearAnchor = 19f / highway.Length;
                float farAnchor = 1f - nearAnchor;
                var ramps = new (CubicBezier3D[] Pieces, bool NearGate, int Terminal, bool Exit)[4];
                int count = 0;
                foreach (int sideSign in new[] { 1, -1 })
                foreach (bool exit in new[] { true, false })
                {
                    int terminal = sideSign > 0 ? 6 : 1;
                    int anchorSign = sideSign * (exit ? -1 : 1);
                    float t = anchorSign < 0 ? nearAnchor : farAnchor;
                    var anchor = highway.Evaluate(t);
                    var foot = points[terminal];
                    var approach = axis * (anchorSign * 19) - right * (sideSign * 20);
                    var handle = foot + new Vec3(approach.X, 0, approach.Z);
                    var input = exit ? new CubicBezier3D(anchor, Vec3.Lerp(anchor, foot, 1f / 3), handle, foot) :
                        new CubicBezier3D(foot, handle, Vec3.Lerp(foot, anchor, 2f / 3), anchor);
                    if (!RoadBuilderV2.TryShapeHighwayRamp(highway, t, foot, exit, input, main, out var pieces, out _) ||
                        pieces.Length != 3 || Array.Exists(pieces, leg => !IsAccessCurveValid(terrain, size, start, leg, ramp)))
                        continue;
                    ramps[count++] = (pieces, anchorSign < 0, terminal, exit);
                }
                if (count != ramps.Length) continue;

                access = new DiamondAccess { Streets = streets, Ramps = ramps, NearAnchor = nearAnchor, FarAnchor = farAnchor };
                return true;
            }
            return false;

            Vec3 Ground(Vec2 p) => new Vec3(Q(p.X), Q(terrain.SampleHeight(p.X, p.Z)), Q(p.Z));
            Vec3 GroundAt(float lateral) => Ground(XZ(mid) + right * lateral);
            Vec3 At(float lateral, float y)
            {
                var p = XZ(mid) + right * lateral;
                return new Vec3(Q(p.X), Q(y), Q(p.Z));
            }
        }

        private static bool IsAccessCurveValid(ContinuousHeightmap terrain, float size, Vec2 start,
            in CubicBezier3D curve, RoadProfile profile)
        {
            if (!float.IsFinite(curve.Length) || curve.Length < 1f) return false;
            if (curve.MinHorizontalRadius() < profile.MinTurnRadius) return false;
            if (curve.MaxGrade() > profile.MaxGrade * 0.92f) return false;
            var box = curve.ComputeBounds2D(profile.HalfWidth);
            if (box.MinX < EdgeMargin || box.MinZ < EdgeMargin ||
                box.MaxX > size - EdgeMargin || box.MaxZ > size - EdgeMargin)
                return false;
            curve.ClosestPoint(start, out _, out float distSq);
            float clear = profile.HalfWidth + StartClearanceRadius;
            if (distSq < clear * clear) return false;
            int steps = Math.Max(4, (int)Math.Ceiling(curve.Length / 6f));
            for (int i = 0; i <= steps; i++)
            {
                Vec3 p = curve.Evaluate(i / (float)steps);
                if (!terrain.IsLand(p.X, p.Z)) return false;
            }
            return true;
        }

        private static bool IsRouteClear(RoutePlan plan, RoadNetworkV2 roads,
            BuildingManagerV2 buildings, ZoneStripSystem zones, RailNetworkV2 rails)
        {
            bool hasRoads = roads != null && (roads.EdgeCount > 0 || roads.NodeCount > 0);
            bool hasBuildings = buildings != null;
            bool hasZones = zones != null && zones.SlotCount > 0;
            bool hasRails = rails != null && rails.Edges.Count > 0;
            if (!hasRoads && !hasBuildings && !hasZones && !hasRails) return true;

            var hits = new List<EntityId>(32);
            var intersections = new List<CurveIntersection>(8);
            var highwayHalf = RoadProfile.Get(RoadKind.Highway).HalfWidth;
            var streetHalf = RoadProfile.Get(RoadKind.Street).HalfWidth;
            var rampHalf = RoadProfile.Get(RoadKind.HighwayRamp).HalfWidth;

            for (int i = 0; i < plan.Curves.Length; i++)
                if (!IsCurveClear(plan.Curves[i], highwayHalf, roads, buildings, zones, rails, hits, intersections))
                    return false;

            var continuationKind = plan.Diamond != null ? RoadKind.Avenue : RoadKind.Street;
            if (!IsCurveClear(plan.Continuation, RoadProfile.Get(continuationKind).HalfWidth,
                roads, buildings, zones, rails, hits, intersections)) return false;
            if (plan.Diamond == null) return true;
            foreach (var street in plan.Diamond.Streets)
                if (!IsCurveClear(street, streetHalf, roads, buildings, zones, rails, hits, intersections))
                    return false;
            foreach (var ramp in plan.Diamond.Ramps)
            foreach (var piece in ramp.Pieces)
                if (!IsCurveClear(piece, rampHalf, roads, buildings, zones, rails, hits, intersections))
                    return false;
            return true;
        }

        private static bool IsCurveClear(in CubicBezier3D curve, float halfWidth, RoadNetworkV2 roads,
            BuildingManagerV2 buildings, ZoneStripSystem zones, RailNetworkV2 rails,
            List<EntityId> hits, List<CurveIntersection> intersections)
        {
            const float margin = 3f;
            float maxRoadHalf = RoadProfile.Get(RoadKind.Highway).HalfWidth;
            int steps = Math.Max(2, (int)Math.Ceiling(curve.Length / 4f));

            if (roads != null && roads.EdgeCount > 0)
            {
                roads.QueryEdgesInBounds(curve.ComputeBounds2D(halfWidth + maxRoadHalf + margin), hits);
                for (int i = 0; i < hits.Count; i++)
                {
                    if (!roads.TryGetEdge(hits[i], out var existing)) continue;
                    FindIntersectionsXZ(curve, existing.Curve, intersections);
                    if (intersections.Count > 0) return false;
                    float minDist = halfWidth + RoadProfile.Get(existing.Kind).HalfWidth + margin;
                    float minDistSq = minDist * minDist;
                    for (int s = 0; s <= steps; s++)
                    {
                        Vec3 sample = curve.Evaluate(s / (float)steps);
                        existing.Curve.ClosestPoint(XZ(sample), out _, out float distSq);
                        if (distSq < minDistSq) return false;
                    }
                }
            }

            if (roads != null && roads.NodeCount > 0)
            {
                float nodeClear = halfWidth + margin;
                for (int s = 0; s <= steps; s++)
                {
                    Vec3 sample = curve.Evaluate(s / (float)steps);
                    roads.QueryNodesInRadius(XZ(sample), nodeClear, hits);
                    if (hits.Count > 0) return false;
                }
            }

            if (rails != null && rails.Edges.Count > 0)
            {
                rails.QueryRails(curve.ComputeBounds2D(halfWidth + 4f + margin), hits);
                for (int i = 0; i < hits.Count; i++)
                {
                    if (!rails.TryGetEdge(hits[i], out var rail) || rail.IsUnderground) continue;
                    FindIntersectionsXZ(curve, rail.Curve, intersections);
                    if (intersections.Count > 0) return false;
                    float minDist = halfWidth + 4f + margin;
                    float minDistSq = minDist * minDist;
                    for (int s = 0; s <= steps; s++)
                    {
                        Vec3 sample = curve.Evaluate(s / (float)steps);
                        rail.Curve.ClosestPoint(XZ(sample), out _, out float distSq);
                        if (distSq < minDistSq) return false;
                    }
                }
            }

            if (buildings != null || (zones != null && zones.SlotCount > 0))
            {
                Vec2 prev = XZ(curve.P0);
                for (int s = 1; s <= steps; s++)
                {
                    Vec2 cur = XZ(curve.Evaluate(s / (float)steps));
                    Vec2 delta = cur - prev;
                    float len = delta.Length;
                    if (len > 0.001f)
                    {
                        Obb2D obb = Obb2D.FromAngle(prev + delta * 0.5f, len * 0.5f + 0.5f, halfWidth + margin,
                            MathF.Atan2(delta.Z, delta.X));
                        Bounds2D obbBounds = obb.GetBounds();
                        if (buildings != null)
                        {
                            buildings.QueryBuildings(obbBounds, hits);
                            for (int i = 0; i < hits.Count; i++)
                            {
                                if (!buildings.TryGet(hits[i], out var b)) continue;
                                if (Geometry2D.Overlaps(obb, b.Footprint)) return false;
                                if (b.CustomPolygon != null && b.CustomPolygon.Length >= 3 &&
                                    PolygonOverlapsObb(b.CustomPolygon, obb))
                                    return false;
                            }
                        }
                        if (zones != null && zones.SlotCount > 0)
                        {
                            zones.QuerySlots(obbBounds, hits);
                            for (int i = 0; i < hits.Count; i++)
                            {
                                if (!zones.TryGetSlot(hits[i], out var slot)) continue;
                                if (slot.Category == ZoneCategory.None && !slot.OccupyingBuilding.IsValid) continue;
                                if (Geometry2D.Overlaps(obb, slot.Footprint)) return false;
                            }
                        }
                    }
                    prev = cur;
                }
            }

            return true;
        }

        private static bool PolygonOverlapsObb(Vec2[] polygon, in Obb2D obb) =>
            Geometry2D.OverlapsPolygon(obb, polygon);

        private static bool CommitPlan(RoutePlan plan, ContinuousHeightmap terrain, RoadNetworkV2 roads)
        {
            var edits = new List<HeightEdit>();
            var grading = new List<HeightEdit>();
            roads.Execute(net =>
            {
                EntityId from = net.AddNode(plan.Knots[0], isMapGate: true);
                int last = plan.Curves.Length - 1;
                var highway = plan.Curves[last];
                var end = net.AddNode(highway.P3);
                var added = new List<EntityId>();
                var deckEdges = new List<EntityId>();
                var junctionsToGrade = new List<EntityId>(3) { end };
                for (int i = 0; i < last; i++)
                {
                    var to = net.AddNode(plan.Knots[i + 1]);
                    Add(from, to, plan.Curves[i], RoadKind.Highway, plan.Elevations[i]);
                    from = to;
                }

                var diamond = plan.Diamond;
                if (diamond == null)
                {
                    Add(from, end, highway, RoadKind.Highway, RoadElevationMode.Ground);
                    Add(end, net.AddNode(plan.Continuation.P3), plan.Continuation, RoadKind.Street, RoadElevationMode.Ground);
                }
                else
                {
                    // Both carriageways share each logical junction on the highway axis.
                    float first = diamond.NearAnchor, second = diamond.FarAnchor;
                    highway.Split(first, out var approach, out var rest);
                    rest.Split((second - first) / (1 - first), out var center, out var departure);
                    var firstNode = net.AddNode(approach.P3);
                    var secondNode = net.AddNode(center.P3);
                    Add(from, firstNode, approach, RoadKind.Highway, RoadElevationMode.Ground);
                    Add(firstNode, secondNode, center, RoadKind.Highway, RoadElevationMode.Ground);
                    Add(secondNode, end, departure, RoadKind.Highway, RoadElevationMode.Ground);
                    Add(end, net.AddNode(plan.Continuation.P3), plan.Continuation, RoadKind.Avenue, RoadElevationMode.Ground);

                    var cross = new EntityId[diamond.Streets.Length + 1];
                    cross[0] = net.AddNode(diamond.Streets[0].P0);
                    for (int i = 0; i < diamond.Streets.Length; i++)
                    {
                        var street = diamond.Streets[i];
                        cross[i + 1] = net.AddNode(street.P3);
                        Add(cross[i], cross[i + 1], street, RoadKind.Street,
                            i >= 2 && i <= 4 ? RoadElevationMode.Elevated : RoadElevationMode.Ground);
                    }
                    foreach (var ramp in diamond.Ramps)
                    {
                        var anchor = ramp.NearGate ? firstNode : secondNode;
                        var node = ramp.Exit ? anchor : cross[ramp.Terminal];
                        for (int i = 0; i < ramp.Pieces.Length; i++)
                        {
                            var piece = ramp.Pieces[i];
                            bool final = i == ramp.Pieces.Length - 1;
                            var next = final ? (ramp.Exit ? cross[ramp.Terminal] : anchor) : net.AddNode(piece.P3);
                            var flags = RoadEditFlags.ShapedHighwayRamp;
                            if (ramp.Exit && i == 0) flags |= RoadEditFlags.HighwayRampShoulderStart;
                            if (!ramp.Exit && final) flags |= RoadEditFlags.HighwayRampShoulderEnd;
                            Add(node, next, piece, RoadKind.HighwayRamp, RoadElevationMode.Ground, flags);
                            node = next;
                        }
                    }
                    junctionsToGrade.Add(cross[1]);
                    junctionsToGrade.Add(cross[6]);
                }
                float mainHalfWidth = RoadProfile.Get(RoadKind.Highway).HalfWidth;
                try
                {
                    foreach (var id in added)
                    {
                        net.TryGetEdge(id, out var edge);
                        GradeStarterRoad(net, edge, terrain, grading, edits,
                            edge.Kind == RoadKind.HighwayRamp ? ProtectedMain : null);
                    }
                    foreach (var id in junctionsToGrade)
                        RoadBuilderV2.GradeJunctionNode(net, terrain, id, grading);
                    // Clear soil refilled under the deck at the landing. Keep the ground
                    // approach's grading on its side of the shared cross-section.
                    foreach (var id in deckEdges)
                    {
                        net.TryGetEdge(id, out var edge);
                        var curve = edge.Curve;
                        var deckStart = XZ(curve.P0);
                        var deckEnd = XZ(curve.P3);
                        var startDirection = XZ(curve.Tangent(0));
                        var endDirection = XZ(curve.Tangent(1));
                        GradeStarterRoad(net, edge, terrain, grading, edits,
                            point => Vec2.Dot(point - deckStart, startDirection) < 0 ||
                                     Vec2.Dot(point - deckEnd, endDirection) > 0,
                            embankmentWidth: 0);
                    }
                }
                finally
                {
                    net.AttachGrading(terrain, new TerrainPatchDiff(grading));
                }

                void Add(EntityId a, EntityId b, CubicBezier3D curve, RoadKind kind, RoadElevationMode mode,
                    RoadEditFlags flags = RoadEditFlags.None)
                {
                    bool ramp = kind == RoadKind.HighwayRamp;
                    byte laneFlags = RoadNetworkV2.StarterRoadFlag;
                    if (ramp) laneFlags |= RoadNetworkV2.HighwayTaperFlag;
                    var id = net.AddEdge(a, b, curve, kind, mode, laneFlags, flags);
                    added.Add(id);
                    if (mode is RoadElevationMode.Elevated or RoadElevationMode.Bridge)
                        deckEdges.Add(id);
                }

                bool ProtectedMain(Vec2 sample) => RoadBuilderV2.WithinRoadFootprint(highway, mainHalfWidth, sample);
            });
            roads.ClearHistory();
            return true;
        }

        private static void GradeStarterRoad(RoadNetworkV2 network, RoadEdge edge,
            ContinuousHeightmap terrain, List<HeightEdit> grading, List<HeightEdit> edits, Func<Vec2, bool> protect = null,
            float embankmentWidth = RoadProfile.DefaultGradingEmbankment)
        {
            var curve = edge.Curve;
            var samples = SampleCenterline(curve, Math.Min(2f, terrain.VertexSpacing));
            bool deck = edge.Elevation is RoadElevationMode.Elevated or RoadElevationMode.Bridge;
            if (deck)
                for (int i = 0; i < samples.Length; i++)
                    samples[i] -= new Vec3(0, RoadBuilderV2.DeckCutClearance, 0);
            else if (edge.Kind == RoadKind.Highway)
            {
                var start = TowardDeck(edge.StartNode, atStart: true);
                var end = TowardDeck(edge.EndNode, atStart: false);
                if (start.LengthSq > 0 || end.LengthSq > 0)
                {
                    // The round grading cap can refill the cut under a descending deck.
                    // End ground grading at the shared cross-section of the landing.
                    var first = XZ(curve.P0);
                    var last = XZ(curve.P3);
                    protect = point => Vec2.Dot(point - first, start) > 0 || Vec2.Dot(point - last, end) > 0;
                }
            }
            TerrainCutAndFill.ApplyRoadGrading(terrain, samples,
                RoadProfile.Get(edge.Kind).GetGradingHalfWidth() + terrain.VertexSpacing,
                embankmentWidth, edits, cutOnly: deck, protect: protect);
            RoadBuilderV2.MergeGradingEdits(grading, edits);

            Vec2 TowardDeck(EntityId node, bool atStart)
            {
                foreach (var id in network.ConnectedEdges(node))
                    if (network.TryGetEdge(id, out var neighbor) && neighbor.Kind == RoadKind.Highway &&
                        neighbor.Elevation is RoadElevationMode.Elevated or RoadElevationMode.Bridge)
                        return XZ(curve.Tangent(atStart ? 0f : 1f)) * (atStart ? -1f : 1f);
                return default;
            }
        }

        private static Vec3[] SampleCenterline(in CubicBezier3D curve, float spacing)
        {
            int steps = Math.Max(2, (int)Math.Ceiling(curve.Length / spacing));
            var points = new Vec3[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                curve.SampleAtDistance(curve.Length * i / steps, out var p, out _);
                points[i] = p;
            }
            return points;
        }

        private static void SampleHorizontalCorridor(ContinuousHeightmap terrain, int axis,
            float a0, float u0, float a1, float u1, float halfWidth,
            out bool hasWater, out float minGround, out float maxGround, out double slopeSum)
        {
            hasWater = false;
            minGround = float.PositiveInfinity;
            maxGround = float.NegativeInfinity;
            slopeSum = 0;
            const int samples = 16;
            for (int s = 0; s <= samples; s++)
            {
                float t = s / (float)samples;
                Vec2 center = EvalHorizontalS(axis, a0, u0, a1, u1, t);
                slopeSum += terrain.SampleSlope(center.X, center.Z);
                for (int side = -1; side <= 1; side++)
                {
                    float offset = side * halfWidth;
                    float x = Math.Clamp(center.X + (axis == 0 ? 0f : offset), 0f, terrain.WorldSize);
                    float z = Math.Clamp(center.Z + (axis == 0 ? offset : 0f), 0f, terrain.WorldSize);
                    float h = terrain.SampleHeight(x, z);
                    if (h < 0f) hasWater = true;
                    if (h < minGround) minGround = h;
                    if (h > maxGround) maxGround = h;
                }
            }
        }

        private static Vec2 EvalHorizontalS(int axis, float a0, float u0, float a1, float u1, float t)
        {
            float along = a0 + (a1 - a0) * t;
            float smooth = t * t * (3f - 2f * t);
            float across = u0 + (u1 - u0) * smooth;
            return ToWorld(axis, along, across);
        }

        private static CubicBezier3D MakeSCurve(int axis, Vec3 p0, Vec3 p3)
        {
            float y1 = p0.Y + (p3.Y - p0.Y) / 3f;
            float y2 = p0.Y + (p3.Y - p0.Y) * (2f / 3f);
            if (axis == 0)
            {
                float x1 = p0.X + (p3.X - p0.X) / 3f;
                float x2 = p0.X + (p3.X - p0.X) * (2f / 3f);
                return new CubicBezier3D(p0, new Vec3(x1, y1, p0.Z), new Vec3(x2, y2, p3.Z), p3);
            }
            float z1 = p0.Z + (p3.Z - p0.Z) / 3f;
            float z2 = p0.Z + (p3.Z - p0.Z) * (2f / 3f);
            return new CubicBezier3D(p0, new Vec3(p0.X, y1, z1), new Vec3(p3.X, y2, z2), p3);
        }

        private static Vec2 ToWorld(int axis, float along, float across) =>
            axis == 0 ? new Vec2(along, across) : new Vec2(across, along);

        private static float RoundToGrid(float value) => MathF.Round(value * 0.25f) * 4f;

        private static float Q(float value) => CitySnapshotV2.Quantize(value, 2);
    }
}
