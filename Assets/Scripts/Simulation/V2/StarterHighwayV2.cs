using System;
using System.Collections.Generic;
using static XCity.V2.RoadIntersectionMath;

namespace XCity.V2
{
    /// <summary>
    /// Deterministically selects and installs one starter highway from a map-edge gate
    /// into the inland start area, plus two one-way ramps and a connecting ground street.
    /// </summary>
    public static class StarterHighwayV2
    {
        private const float EdgeInset = 2f;
        private const float GateStubLength = 64f;
        private const float InterchangeHalfLength = 100f;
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
        private static readonly int[] LateralOffsets = { -3, -2, 2, 3, -1, 1, -4, 4, -6, 6 };

        private sealed class RoutePlan
        {
            public Vec3[] Knots;
            public CubicBezier3D[] Curves;
            public RoadElevationMode[] Elevations;
            public CubicBezier3D[] Streets;
            public CubicBezier3D ExitInput, EntranceInput;
            public CubicBezier3D[] ExitRamp, EntranceRamp;
            public double Cost;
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

            if (terrain.TerrainRevision == RealTerrainCatalog.Revision)
            {
                var alternatives = new List<RoutePlan>();
                SelectBestRoute(map, terrain, alternatives);
                alternatives.Sort((a, b) => a.Cost.CompareTo(b.Cost));
                foreach (var candidate in alternatives)
                    if (IsRouteClear(candidate, roads, buildings, zones, rails) && CommitPlan(candidate, terrain, roads))
                        return true;
                return TryInstallCoastalApproach(terrain, roads, buildings, zones, rails);
            }

            RoutePlan plan = SelectBestRoute(map, terrain);
            if (plan == null) return false;

            if (!IsRouteClear(plan, roads, buildings, zones, rails)) return false;

            return CommitPlan(plan, terrain, roads);
        }

        // A small island may have room for a surface street but not a pair of ramps.
        // In that case terminate the highway in a straight, two-way road transition.
        private static bool TryInstallCoastalApproach(ContinuousHeightmap terrain, RoadNetworkV2 roads,
            BuildingManagerV2 buildings, ZoneStripSystem zones, RailNetworkV2 rails)
        {
            float size = terrain.WorldSize;
            Vec2 start = terrain.StartPosition;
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
                        net.AddEdge(previous, next, curve, kind, mode, RoadNetworkV2.StarterRoadFlag);
                        previous = next;
                        if (mode != RoadElevationMode.Ground) return;
                        TerrainCutAndFill.ApplyRoadGrading(terrain, SampleCenterline(curve, 2f),
                            RoadProfile.Get(kind).GetGradingHalfWidth(), RoadProfile.DefaultGradingEmbankment, edits, apply: true);
                        RoadBuilderV2.MergeGradingEdits(grading, edits);
                    }
                });
                roads.ClearHistory();
                return true;
            }
            return false;
        }

        private static RoutePlan SelectBestRoute(MapSpec map, ContinuousHeightmap terrain, List<RoutePlan> alternatives = null)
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
                    for (int bend = 0; bend < 4; bend++)
                    {
                        RoutePlan candidate = EvaluateCandidate(terrain, size, start, axis, dir, offset, bend, phase);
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
            int axis, int dir, int offset, int bend, int phase)
        {
            float edgeAlong = dir > 0 ? EdgeInset : size - EdgeInset;
            float startAlong = axis == 0 ? start.X : start.Z;
            float startAcross = axis == 0 ? start.Z : start.X;

            float interchangeAcross = Math.Clamp(RoundToGrid(startAcross + offset * 48f), LateralMargin, size - LateralMargin);
            float minAlong = dir > 0 ? EdgeInset + GateStubLength + 120f + InterchangeHalfLength : InterchangeHalfLength + 80f;
            float maxAlong = dir > 0 ? size - InterchangeHalfLength - 80f : size - EdgeInset - GateStubLength - 120f - InterchangeHalfLength;
            if (minAlong > maxAlong) return null;
            float interchangeAlong = Math.Clamp(RoundToGrid(startAlong), minAlong, maxAlong);

            float preAlong = interchangeAlong - dir * InterchangeHalfLength;
            float endAlong = interchangeAlong + dir * InterchangeHalfLength;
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

            float icGround = terrain.SampleHeight(icCenter.X, icCenter.Z);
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

            // Decide whether the interchange highway can sit on Ground or must be Elevated.
            int last = segmentCount - 1;
            bool preferGroundInterchange = !segWater[last] &&
                (segMaxGround[last] - segMinGround[last]) <= 6f &&
                (segSlopeSum[last] / 17.0) <= 0.14;

            RoutePlan bestPlan = null;
            for (int modeAttempt = 0; modeAttempt < 2; modeAttempt++)
            {
                bool elevatedInterchange = modeAttempt == 0 ? !preferGroundInterchange : preferGroundInterchange;
                if (modeAttempt == 1 && bestPlan != null) break;
                if (!elevatedInterchange && segWater[last]) continue;

                RoutePlan built = TryBuildElevationAndInterchange(terrain, size, start, axis, dir,
                    along, across, segWater, segMinGround, segMaxGround, segSlopeSum, segLen,
                    icCenter, icGround, elevatedInterchange);
                if (built != null && (bestPlan == null || built.Cost < bestPlan.Cost))
                    bestPlan = built;
            }
            return bestPlan;
        }

        private static RoutePlan TryBuildElevationAndInterchange(ContinuousHeightmap terrain, float size, Vec2 start,
            int axis, int dir, float[] along, float[] across, bool[] segWater, float[] segMinGround,
            float[] segMaxGround, double[] segSlopeSum, float[] segLen, Vec2 icCenter, float icGround,
            bool elevatedInterchange)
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

            if (elevatedInterchange)
            {
                float deckY = Math.Max(icGround + 5.5f, segMaxGround[last] + 4.0f);
                deckY = Math.Max(deckY, BridgeDeckMinimumY + 1.0f);
                y[last] = deckY;
                y[segmentCount] = deckY;
            }
            else
            {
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
            }

            // Relax knot heights to clear water, avoid burrowing into hills, and satisfy MaxGrade everywhere.
            for (int iter = 0; iter < 10; iter++)
            {
                for (int i = 0; i < segmentCount; i++)
                {
                    if (i == last && !elevatedInterchange) continue;
                    const int samples = 12;
                    for (int s = 0; s <= samples; s++)
                    {
                        float t = s / (float)samples;
                        Vec2 pt = EvalHorizontalS(axis, along[i], across[i], along[i + 1], across[i + 1], t);
                        float h = terrain.SampleHeight(pt.X, pt.Z);
                        float curY = y[i] + (y[i + 1] - y[i]) * t;
                        float required = h < 0f ? BridgeWaterClearance : (segWater[i] || elevatedInterchange && i == last ? h + 1.5f : h - 0.6f);
                        if (curY >= required) continue;
                        float delta = required - curY;
                        if (i + 1 == last && !elevatedInterchange)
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
                else if (midClearance > 1.5f)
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

            // Keep the starter access on a dry segment.
            RoadElevationMode icMode = elevations[last];
            if (icMode != RoadElevationMode.Ground && icMode != RoadElevationMode.Elevated) return null;
            if (icMode == RoadElevationMode.Elevated)
            {
                Vec3 icMid = curves[last].Evaluate(0.5f);
                float gap = icMid.Y - terrain.SampleHeight(icMid.X, icMid.Z);
                if (gap < MinVerticalClearance + 0.4f || gap > 9.0f) return null;
            }

            if (!TryPlanAccess(terrain, size, start, curves[last], out var streets,
                out var exitInput, out var entranceInput, out var exitRamp, out var entranceRamp, out double interchangePenalty))
                return null;

            // Score candidate using V1's criteria: minimize water/bridges, transitions, slope, and distance to StartPosition.
            double cost = interchangePenalty;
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
            if (icMode == RoadElevationMode.Elevated) cost += 380.0;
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
                Streets = streets,
                ExitInput = exitInput, EntranceInput = entranceInput,
                ExitRamp = exitRamp, EntranceRamp = entranceRamp,
                Cost = cost
            };
        }

        private static bool TryPlanAccess(ContinuousHeightmap terrain, float size, Vec2 start,
            CubicBezier3D highway, out CubicBezier3D[] streets, out CubicBezier3D exitInput,
            out CubicBezier3D entranceInput, out CubicBezier3D[] exitRamp, out CubicBezier3D[] entranceRamp,
            out double penalty)
        {
            streets = null;
            exitInput = entranceInput = default;
            exitRamp = entranceRamp = null;
            penalty = 0;
            var origin = XZ(highway.P0);
            var dir = XZ(highway.P3 - highway.P0).Normalized;
            var right = dir.PerpRight;
            var street = RoadProfile.Get(RoadKind.Street);
            var ramp = RoadProfile.Get(RoadKind.HighwayRamp);
            var main = RoadProfile.Get(RoadKind.Highway);
            var normal = new Vec3(right.X, 0, right.Z);
            // With a longer run the access streets leave room for both auxiliary lanes.
            // Retain a compact approach on land that cannot fit the full-length ramps.
            foreach (var (exitT, entranceT, firstFoot, lastFoot, fullLength) in new[]
            {
                (.10f, .14f, 158f, 174f, true),
                (.25f, .35f, 112f, 144f, false),
                (.16f, .22f, 112f, 160f, false)
            })
            {
                var exitAnchor = highway.Evaluate(exitT);
                var entranceAnchor = highway.Evaluate(entranceT);
                for (float width = 38; width <= 70; width += 16)
                for (float attach = firstFoot; attach <= lastFoot; attach += 16)
                {
                    var rightFoot = Ground(attach, width);
                    var leftFoot = Ground(attach, -width);
                    var rightStart = Ground(attach - 20, width);
                    var leftStart = Ground(attach - 20, -width);
                    var rightCorner = Ground(highway.Length + 20, width);
                    var leftCorner = Ground(highway.Length + 20, -width);
                    var localStreets = new[]
                    {
                        CubicBezier3D.Line(rightStart, rightFoot), CubicBezier3D.Line(rightFoot, rightCorner),
                        CubicBezier3D.Line(rightCorner, leftCorner), CubicBezier3D.Line(leftCorner, leftFoot),
                        CubicBezier3D.Line(leftFoot, leftStart)
                    };
                    if (Array.Exists(localStreets, piece => !IsAccessCurveValid(terrain, size, start, piece, street))) continue;

                    exitInput = new CubicBezier3D(exitAnchor, Vec3.Lerp(exitAnchor, rightFoot, 1f / 3),
                        rightFoot - normal * 20, rightFoot);
                    entranceInput = new CubicBezier3D(leftFoot, leftFoot + normal * 20,
                        Vec3.Lerp(leftFoot, entranceAnchor, 2f / 3), entranceAnchor);
                    if (!RoadBuilderV2.TryShapeHighwayRamp(highway, exitT, rightFoot, true, exitInput, main, out exitRamp, out _) ||
                        !RoadBuilderV2.TryShapeHighwayRamp(highway, entranceT, leftFoot, false, entranceInput, main, out entranceRamp, out _) ||
                        fullLength && (exitRamp.Length == 1 || entranceRamp.Length == 1) ||
                        Array.Exists(exitRamp, piece => !IsAccessCurveValid(terrain, size, start, piece, ramp)) ||
                        Array.Exists(entranceRamp, piece => !IsAccessCurveValid(terrain, size, start, piece, ramp))) continue;

                    streets = localStreets;
                    penalty = Vec2.Distance(XZ(rightFoot), start) + width;
                    return true;
                }
            }
            return false;

            Vec3 Ground(float distance, float lateral)
            {
                var point = origin + dir * distance + right * lateral;
                return new Vec3(Q(point.X), Q(terrain.SampleHeight(point.X, point.Z)), Q(point.Z));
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

            foreach (var street in plan.Streets)
                if (!IsCurveClear(street, streetHalf, roads, buildings, zones, rails, hits, intersections))
                    return false;

            return !Array.Exists(plan.ExitRamp, piece => !IsCurveClear(piece, rampHalf, roads, buildings, zones, rails, hits, intersections)) &&
                !Array.Exists(plan.EntranceRamp, piece => !IsCurveClear(piece, rampHalf, roads, buildings, zones, rails, hits, intersections));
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
            var addedNodes = new EntityId[plan.Knots.Length];
            var streetNodes = new EntityId[plan.Streets.Length + 1];
            var addedHighwayEdges = new EntityId[plan.Curves.Length];
            var edits = new List<HeightEdit>();
            var grading = new List<HeightEdit>();
            RoadBuildUndoRecord baseUndo = null;
            roads.Execute(net =>
            {
                baseUndo = new RoadBuildUndoRecord(net);
                for (int k = 0; k < plan.Knots.Length; k++)
                    addedNodes[k] = net.AddNode(plan.Knots[k], isMapGate: k == 0);
                for (int i = 0; i < plan.Curves.Length; i++)
                    addedHighwayEdges[i] = Add(addedNodes[i], addedNodes[i + 1], plan.Curves[i],
                        RoadKind.Highway, plan.Elevations[i]);
                streetNodes[0] = net.AddNode(plan.Streets[0].P0);
                for (int i = 0; i < plan.Streets.Length; i++)
                {
                    streetNodes[i + 1] = net.AddNode(plan.Streets[i].P3);
                    Add(streetNodes[i], streetNodes[i + 1], plan.Streets[i], RoadKind.Street, RoadElevationMode.Ground);
                }
                net.AttachGrading(terrain, new TerrainPatchDiff(grading));

                EntityId Add(EntityId a, EntityId b, CubicBezier3D curve, RoadKind kind, RoadElevationMode mode)
                {
                    if (mode == RoadElevationMode.Ground)
                    {
                        TerrainCutAndFill.ApplyRoadGrading(terrain, SampleCenterline(curve, 2f),
                            RoadProfile.Get(kind).GetGradingHalfWidth(), RoadProfile.DefaultGradingEmbankment, edits, apply: true);
                        grading.AddRange(edits);
                    }
                    return net.AddEdge(a, b, curve, kind, mode, RoadNetworkV2.StarterRoadFlag);
                }
            });

            var highway = addedHighwayEdges[addedHighwayEdges.Length - 1];
            RoadBuildUndoRecord exitUndo = null;
            var exit = new RoadBuildRequest
            {
                Curve = plan.ExitInput, Kind = RoadKind.OneWay, StartSplitEdge = highway, EndNode = streetNodes[1],
                LaneFlags = RoadNetworkV2.StarterRoadFlag
            };
            if (Place(exit, out exitUndo))
            {
                var ids = new List<EntityId>();
                roads.QueryEdgesInRadius(XZ(plan.EntranceInput.P3), 1, ids);
                foreach (var id in ids)
                {
                    if (!roads.TryGetEdge(id, out var edge) || edge.Kind != RoadKind.Highway) continue;
                    edge.Curve.ClosestPoint(XZ(plan.EntranceInput.P3), out _, out float d);
                    if (d > .01f) continue;
                    var entrance = new RoadBuildRequest
                    {
                        Curve = plan.EntranceInput, Kind = RoadKind.OneWay, EndSplitEdge = id, StartNode = streetNodes[4],
                        LaneFlags = RoadNetworkV2.StarterRoadFlag
                    };
                    if (!Place(entrance, out _)) continue;
                    roads.ClearHistory();
                    return true;
                }
            }

            exitUndo?.Undo();
            baseUndo.Undo();
            roads.ClearHistory();
            return false;

            bool Place(RoadBuildRequest request, out RoadBuildUndoRecord undo)
            {
                undo = null;
                if (!RoadBuilderV2.QuoteRoad(roads, terrain, request, out var quote)) return false;
                return RoadBuilderV2.CommitRoad(roads, terrain, quote, out undo);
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
