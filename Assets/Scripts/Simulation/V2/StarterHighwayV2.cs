using System;
using System.Collections.Generic;
using static XCity.V2.RoadIntersectionMath;

namespace XCity.V2
{
    /// <summary>
    /// Deterministically selects and installs one starter highway from a map-edge gate
    /// into the inland start area, plus one free diamond interchange and connecting street.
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

        private static readonly int[] LateralOffsets = { -3, -2, 2, 3, -1, 1, -4, 4 };
        private static readonly float[] CrossHalfLengths = { 80f, 64f, 48f, 32f };
        private static readonly float[] RampLengths = { 56f, 68f, 80f };
        private static readonly float[] StubLengths = { 48f, 32f };

        private sealed class RoutePlan
        {
            public Vec3[] Knots;
            public CubicBezier3D[] Curves;
            public RoadElevationMode[] Elevations;
            public float CrossHalfLength;
            public int ConnectSign;
            public bool HasRamp;
            public CubicBezier3D RampCurve;
            public bool HasStub;
            public CubicBezier3D StubCurve;
            public CubicBezier3D[] DiamondLegs;
            public RoadKind[] DiamondKinds;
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

            RoutePlan plan = SelectBestRoute(map, terrain);
            if (plan == null) return false;

            if (!IsRouteClear(plan, roads, buildings, zones, rails)) return false;

            return CommitPlan(plan, terrain, roads);
        }

        private static RoutePlan SelectBestRoute(MapSpec map, ContinuousHeightmap terrain)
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
                        if (candidate != null && (best == null || candidate.Cost < best.Cost))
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

            // Fast check: diamond interchange center must be on dry land.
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

            // Interchange highway edge MUST be Ground or Elevated (TryPlaceDiamondInterchange rejects Bridge).
            RoadElevationMode icMode = elevations[last];
            if (icMode != RoadElevationMode.Ground && icMode != RoadElevationMode.Elevated) return null;
            if (icMode == RoadElevationMode.Elevated)
            {
                Vec3 icMid = curves[last].Evaluate(0.5f);
                float gap = icMid.Y - terrain.SampleHeight(icMid.X, icMid.Z);
                if (gap < MinVerticalClearance + 0.4f || gap > 9.0f) return null;
            }

            // Validate diamond interchange geometry + connecting Street stub.
            if (!TryPlanDiamondAndStreet(terrain, size, start, curves[last], icMode,
                out float crossHalfLength, out int connectSign,
                out CubicBezier3D[] diamondLegs, out RoadKind[] diamondKinds,
                out bool hasRamp, out CubicBezier3D rampCurve,
                out bool hasStub, out CubicBezier3D stubCurve,
                out double interchangePenalty))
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

            return new RoutePlan
            {
                Knots = knots,
                Curves = curves,
                Elevations = elevations,
                CrossHalfLength = crossHalfLength,
                ConnectSign = connectSign,
                HasRamp = hasRamp,
                RampCurve = rampCurve,
                HasStub = hasStub,
                StubCurve = stubCurve,
                DiamondLegs = diamondLegs,
                DiamondKinds = diamondKinds,
                Cost = cost
            };
        }

        private static bool TryPlanDiamondAndStreet(ContinuousHeightmap terrain, float size, Vec2 start,
            in CubicBezier3D highwayCurve, RoadElevationMode highwayMode,
            out float bestCrossHalfLength, out int bestConnectSign,
            out CubicBezier3D[] bestDiamondLegs, out RoadKind[] bestDiamondKinds,
            out bool bestHasRamp, out CubicBezier3D bestRamp,
            out bool bestHasStub, out CubicBezier3D bestStub,
            out double bestPenalty)
        {
            bestCrossHalfLength = 0f;
            bestConnectSign = 1;
            bestDiamondLegs = null;
            bestDiamondKinds = null;
            bestHasRamp = false;
            bestRamp = default;
            bestHasStub = false;
            bestStub = default;
            bestPenalty = double.PositiveInfinity;

            Vec3 center = highwayCurve.Evaluate(0.5f);
            Vec2 dir = XZ(highwayCurve.Tangent(0.5f)).Normalized;
            Vec2 normal = dir.PerpLeft;
            float s = highwayCurve.ClosestPoint(XZ(center), out _, out _);
            bool over = highwayMode == RoadElevationMode.Ground;
            float y = over ? center.Y + 5f : terrain.SampleHeight(center.X, center.Z);
            float gap = Math.Abs(center.Y - y);
            if (!over && center.Y - y < MinVerticalClearance) return false;
            float run = Math.Max(55f, gap / 0.08f);
            if (s <= run + 1f || highwayCurve.Length - s <= run + 1f) return false;

            float t0 = highwayCurve.ParameterAtDistance(s - run);
            float t1 = highwayCurve.ParameterAtDistance(s + run);
            Vec3 p0 = highwayCurve.Evaluate(t0);
            Vec3 p1 = highwayCurve.Evaluate(t1);

            var streetProfile = RoadProfile.Get(RoadKind.Street);
            var rampProfile = RoadProfile.Get(RoadKind.HighwayRamp);

            for (int ci = 0; ci < CrossHalfLengths.Length; ci++)
            {
                float crossHalf = CrossHalfLengths[ci];
                float side = crossHalf * 0.65f;
                var pos = new Vec3[6];
                pos[0] = p0;
                pos[1] = p1;
                pos[2] = CrossPoint(-crossHalf);
                pos[3] = CrossPoint(-side);
                pos[4] = CrossPoint(side);
                pos[5] = CrossPoint(crossHalf);

                var legs = new CubicBezier3D[7];
                var kinds = new RoadKind[]
                {
                    RoadKind.Street, RoadKind.Street, RoadKind.Street,
                    RoadKind.HighwayRamp, RoadKind.HighwayRamp, RoadKind.HighwayRamp, RoadKind.HighwayRamp
                };
                int[] fromIdx = { 2, 3, 4, 0, 3, 1, 4 };
                int[] toIdx = { 3, 4, 5, 3, 1, 4, 0 };

                bool diamondValid = true;
                int wetCrossSamples = 0;
                for (int i = 0; i < 7; i++)
                {
                    var leg = CubicBezier3D.Line(pos[fromIdx[i]], pos[toIdx[i]]);
                    legs[i] = leg;
                    var profile = kinds[i] == RoadKind.Street ? streetProfile : rampProfile;
                    if (!float.IsFinite(leg.Length) || leg.Length < 1f ||
                        leg.MinHorizontalRadius() < profile.MinTurnRadius ||
                        leg.MaxGrade() > profile.MaxGrade)
                    {
                        diamondValid = false;
                        break;
                    }
                    var box = leg.ComputeBounds2D(profile.HalfWidth);
                    if (box.MinX < EdgeMargin || box.MinZ < EdgeMargin ||
                        box.MaxX > size - EdgeMargin || box.MaxZ > size - EdgeMargin)
                    {
                        diamondValid = false;
                        break;
                    }
                    leg.ClosestPoint(start, out _, out float distSq);
                    float clear = profile.HalfWidth + StartClearanceRadius;
                    if (distSq < clear * clear)
                    {
                        diamondValid = false;
                        break;
                    }
                    // Keep the diamond cross-street endpoints on dry land.
                    if (kinds[i] == RoadKind.Street)
                    {
                        for (int k = 0; k <= 4; k++)
                        {
                            Vec3 sp = leg.Evaluate(k * 0.25f);
                            if (!terrain.IsLand(sp.X, sp.Z)) wetCrossSamples++;
                        }
                    }
                }
                if (!diamondValid) continue;
                if (!over && wetCrossSamples > 0) continue;
                if (over && (!terrain.IsLand(pos[2].X, pos[2].Z) && !terrain.IsLand(pos[5].X, pos[5].Z))) continue;

                // Try extending a connecting Street from the side facing StartPosition first, then the opposite side.
                int preferredSign = Vec2.Dot(start - XZ(center), normal) >= 0f ? 1 : -1;
                for (int si = 0; si < 2; si++)
                {
                    int sign = si == 0 ? preferredSign : -preferredSign;
                    Vec3 outerNode = sign < 0 ? pos[2] : pos[5];
                    Vec2 outDir = normal * sign;

                    bool hasRamp = false, hasStub = false;
                    CubicBezier3D rampCurve = default, stubCurve = default;

                    if (over)
                    {
                        // Descend from the +5m overpass down to ground level, then add a flat ground street stub.
                        for (int ri = 0; ri < RampLengths.Length && !hasRamp; ri++)
                        {
                            Vec2 landXZ = XZ(outerNode) + outDir * RampLengths[ri];
                            if (landXZ.X < EdgeMargin + streetProfile.HalfWidth || landXZ.X > size - EdgeMargin - streetProfile.HalfWidth ||
                                landXZ.Z < EdgeMargin + streetProfile.HalfWidth || landXZ.Z > size - EdgeMargin - streetProfile.HalfWidth)
                                continue;
                            if (!terrain.IsLand(landXZ.X, landXZ.Z)) continue;
                            Vec3 landPos = new Vec3(Q(landXZ.X), Q(terrain.SampleHeight(landXZ.X, landXZ.Z)), Q(landXZ.Z));
                            var candidateRamp = CubicBezier3D.Line(outerNode, landPos);
                            if (!IsStreetCurveValid(terrain, size, start, candidateRamp, streetProfile, requireAllLand: true))
                                continue;
                            hasRamp = true;
                            rampCurve = candidateRamp;
                        }
                        if (hasRamp)
                        {
                            Vec3 groundAnchor = rampCurve.P3;
                            for (int bi = 0; bi < StubLengths.Length && !hasStub; bi++)
                            {
                                Vec2 stubXZ = XZ(groundAnchor) + outDir * StubLengths[bi];
                                if (stubXZ.X < EdgeMargin + streetProfile.HalfWidth || stubXZ.X > size - EdgeMargin - streetProfile.HalfWidth ||
                                    stubXZ.Z < EdgeMargin + streetProfile.HalfWidth || stubXZ.Z > size - EdgeMargin - streetProfile.HalfWidth)
                                    continue;
                                if (!terrain.IsLand(stubXZ.X, stubXZ.Z)) continue;
                                Vec3 stubPos = new Vec3(Q(stubXZ.X), Q(terrain.SampleHeight(stubXZ.X, stubXZ.Z)), Q(stubXZ.Z));
                                var candidateStub = CubicBezier3D.Line(groundAnchor, stubPos);
                                if (!IsStreetCurveValid(terrain, size, start, candidateStub, streetProfile, requireAllLand: true))
                                    continue;
                                Vec3 mid = candidateStub.Evaluate(0.5f);
                                float midH = mid.Y - terrain.SampleHeight(mid.X, mid.Z);
                                if (midH > 1.5f || midH < -2.0f) continue;
                                hasStub = true;
                                stubCurve = candidateStub;
                            }
                        }
                    }
                    else
                    {
                        // Cross-street is already on Ground; extend a ground Street stub for the player.
                        for (int bi = 0; bi < StubLengths.Length && !hasStub; bi++)
                        {
                            Vec2 stubXZ = XZ(outerNode) + outDir * StubLengths[bi];
                            if (stubXZ.X < EdgeMargin + streetProfile.HalfWidth || stubXZ.X > size - EdgeMargin - streetProfile.HalfWidth ||
                                stubXZ.Z < EdgeMargin + streetProfile.HalfWidth || stubXZ.Z > size - EdgeMargin - streetProfile.HalfWidth)
                                continue;
                            if (!terrain.IsLand(stubXZ.X, stubXZ.Z)) continue;
                            Vec3 stubPos = new Vec3(Q(stubXZ.X), Q(terrain.SampleHeight(stubXZ.X, stubXZ.Z)), Q(stubXZ.Z));
                            var candidateStub = CubicBezier3D.Line(outerNode, stubPos);
                            if (!IsStreetCurveValid(terrain, size, start, candidateStub, streetProfile, requireAllLand: true))
                                continue;
                            Vec3 mid = candidateStub.Evaluate(0.5f);
                            float midH = mid.Y - terrain.SampleHeight(mid.X, mid.Z);
                            if (midH > 1.5f || midH < -2.0f) continue;
                            hasStub = true;
                            stubCurve = candidateStub;
                        }
                    }

                    // For a Ground highway (Elevated overpass), require at least the landing ramp down to ground.
                    if (over && !hasRamp) continue;

                    double penalty = ci * 140.0 + wetCrossSamples * 35.0;
                    if (!hasStub) penalty += 220.0;
                    if (sign != preferredSign) penalty += 60.0;

                    if (penalty < bestPenalty)
                    {
                        bestPenalty = penalty;
                        bestCrossHalfLength = crossHalf;
                        bestConnectSign = sign;
                        bestDiamondLegs = legs;
                        bestDiamondKinds = kinds;
                        bestHasRamp = hasRamp;
                        bestRamp = rampCurve;
                        bestHasStub = hasStub;
                        bestStub = stubCurve;
                    }
                }
                if (bestDiamondLegs != null && ci == 0 && bestHasStub) break;
            }
            return bestDiamondLegs != null;

            Vec3 CrossPoint(float offset)
            {
                Vec2 p = XZ(center) + normal * offset;
                return new Vec3(p.X, !over ? terrain.SampleHeight(p.X, p.Z) : y, p.Z);
            }
        }

        private static bool IsStreetCurveValid(ContinuousHeightmap terrain, float size, Vec2 start,
            in CubicBezier3D curve, RoadProfile profile, bool requireAllLand)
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
            if (requireAllLand)
            {
                int steps = Math.Max(4, (int)Math.Ceiling(curve.Length / 6f));
                for (int i = 0; i <= steps; i++)
                {
                    Vec3 p = curve.Evaluate(i / (float)steps);
                    if (!terrain.IsLand(p.X, p.Z)) return false;
                }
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

            for (int i = 0; i < plan.DiamondLegs.Length; i++)
            {
                float half = plan.DiamondKinds[i] == RoadKind.Street ? streetHalf : rampHalf;
                if (!IsCurveClear(plan.DiamondLegs[i], half, roads, buildings, zones, rails, hits, intersections))
                    return false;
            }

            if (plan.HasRamp && !IsCurveClear(plan.RampCurve, streetHalf, roads, buildings, zones, rails, hits, intersections))
                return false;
            if (plan.HasStub && !IsCurveClear(plan.StubCurve, streetHalf, roads, buildings, zones, rails, hits, intersections))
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
                    if (!rails.TryGetEdge(hits[i], out var rail)) continue;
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

        private static bool PolygonOverlapsObb(Vec2[] polygon, in Obb2D obb)
        {
            for (int i = 0; i < polygon.Length; i++)
                if (obb.ContainsPoint(polygon[i])) return true;
            Span<Vec2> corners = stackalloc Vec2[4];
            obb.GetCorners(corners);
            for (int i = 0; i < 4; i++)
                if (Geometry2D.PointInPolygon(corners[i], polygon)) return true;
            return false;
        }

        private static bool CommitPlan(RoutePlan plan, ContinuousHeightmap terrain, RoadNetworkV2 roads)
        {
            var existingEdges = new HashSet<EntityId>();
            var scratch = new List<EntityId>(roads.EdgeCount + 16);
            roads.CopyEdgeIds(scratch);
            for (int i = 0; i < scratch.Count; i++) existingEdges.Add(scratch[i]);

            var addedNodes = new EntityId[plan.Knots.Length];
            var addedHighwayEdges = new EntityId[plan.Curves.Length];
            var allHeightEdits = new List<HeightEdit>();
            var stepEdits = new List<HeightEdit>();
            var highwayHalf = RoadProfile.Get(RoadKind.Highway).HalfWidth;

            roads.Execute(net =>
            {
                for (int k = 0; k < plan.Knots.Length; k++)
                    addedNodes[k] = net.AddNode(plan.Knots[k], hasTrafficLight: false, isMapGate: k == 0);
                for (int i = 0; i < plan.Curves.Length; i++)
                {
                    addedHighwayEdges[i] = net.AddEdge(addedNodes[i], addedNodes[i + 1], plan.Curves[i],
                        RoadKind.Highway, plan.Elevations[i], RoadNetworkV2.StarterRoadFlag);
                    if (plan.Elevations[i] == RoadElevationMode.Ground)
                    {
                        Vec3[] centerline = SampleCenterline(plan.Curves[i], 2f);
                        TerrainCutAndFill.ApplyRoadGrading(terrain, centerline, highwayHalf, 2f, stepEdits, apply: true);
                        for (int e = 0; e < stepEdits.Count; e++) allHeightEdits.Add(stepEdits[e]);
                    }
                }
            });

            EntityId interchangeEdge = addedHighwayEdges[addedHighwayEdges.Length - 1];
            if (!RoadBuilderV2.TryPlaceDiamondInterchange(roads, terrain, interchangeEdge, 0.5f,
                plan.CrossHalfLength, RoadKind.Street, out _, out _))
            {
                // Atomic rollback if diamond interchange unexpectedly failed.
                roads.Execute(net =>
                {
                    for (int i = addedHighwayEdges.Length - 1; i >= 0; i--)
                        net.RemoveEdge(addedHighwayEdges[i], pruneOrphanNodes: false);
                    for (int k = addedNodes.Length - 1; k >= 0; k--)
                        net.RemoveNode(addedNodes[k]);
                });
                if (allHeightEdits.Count > 0)
                    new TerrainPatchDiff(allHeightEdits).Revert(terrain);
                roads.ClearHistory();
                return false;
            }

            // Connect the Street ramp / ground stub from the chosen outer node of the diamond interchange.
            Vec3 outerPos = plan.ConnectSign < 0 ? plan.DiamondLegs[0].P0 : plan.DiamondLegs[2].P3;
            EntityId connectNode = FindNearestNode(roads, XZ(outerPos), 1.0f, scratch);
            if (connectNode.IsValid && roads.TryGetNode(connectNode, out var connectRecord))
            {
                EntityId stubStartNode = connectNode;
                if (plan.HasRamp)
                {
                    var rampCurve = CubicBezier3D.Line(connectRecord.Position, plan.RampCurve.P3);
                    var rampReq = new RoadBuildRequest
                    {
                        Curve = rampCurve,
                        Kind = RoadKind.Street,
                        StartNode = connectNode,
                        Budget = null
                    };
                    if (RoadBuilderV2.QuoteRoad(roads, terrain, rampReq, out var rampPlan) &&
                        RoadBuilderV2.CommitRoad(roads, terrain, rampPlan, out _))
                    {
                        stubStartNode = FindNearestNode(roads, XZ(plan.RampCurve.P3), 1.0f, scratch);
                    }
                    else
                    {
                        stubStartNode = default;
                    }
                }

                if (plan.HasStub && stubStartNode.IsValid && roads.TryGetNode(stubStartNode, out var stubStart))
                {
                    var stubCurve = CubicBezier3D.Line(stubStart.Position, plan.StubCurve.P3);
                    var stubReq = new RoadBuildRequest
                    {
                        Curve = stubCurve,
                        Kind = RoadKind.Street,
                        StartNode = stubStartNode,
                        Budget = null
                    };
                    if (RoadBuilderV2.QuoteRoad(roads, terrain, stubReq, out var stubPlan))
                        RoadBuilderV2.CommitRoad(roads, terrain, stubPlan, out _);
                }
            }

            // Mark every newly created starter edge with StarterRoadFlag (0 upkeep, matching V1).
            roads.CopyEdgeIds(scratch);
            roads.Execute(net =>
            {
                for (int i = 0; i < scratch.Count; i++)
                {
                    if (existingEdges.Contains(scratch[i])) continue;
                    if (!net.TryGetEdge(scratch[i], out var edge)) continue;
                    if ((edge.LaneFlags & RoadNetworkV2.StarterRoadFlag) != 0) continue;
                    edge.LaneFlags |= RoadNetworkV2.StarterRoadFlag;
                    net.UpdateEdge(edge);
                }
            });

            roads.ClearHistory();
            return true;
        }

        private static EntityId FindNearestNode(RoadNetworkV2 roads, Vec2 point, float radius, List<EntityId> hits)
        {
            roads.QueryNodesInRadius(point, radius, hits);
            EntityId best = default;
            float bestDistSq = float.PositiveInfinity;
            for (int i = 0; i < hits.Count; i++)
            {
                if (!roads.TryGetNode(hits[i], out var n)) continue;
                float d = Vec2.DistanceSq(point, XZ(n.Position));
                if (d < bestDistSq)
                {
                    bestDistSq = d;
                    best = hits[i];
                }
            }
            return best;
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
