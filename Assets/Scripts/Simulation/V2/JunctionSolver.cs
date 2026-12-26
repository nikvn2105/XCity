using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum JunctionKind : byte { DeadEnd, StraightThrough, Transition, Intersection, Bend, HighwayTaper }

    public struct JunctionArm
    {
        public EntityId EdgeId;
        public bool IsStartOfEdge;
        public RoadKind Kind;
        public RoadElevationMode Elevation;
        public float Azimuth, TrimDistance, HalfWidth, RoadwayHalfWidth, SidewalkWidth;
        public Vec3 CenterAtTrim, OutwardTangent, LeftRoadwayEdge, RightRoadwayEdge, LeftOuterEdge, RightOuterEdge;
        internal float ZoneTrimDistance, ZoneLayoutHalfWidth, MedianSetback, InsideFilletRadius, RoundaboutBranchReach;
        internal bool HighwayTaper, OneWayOutOfNode;
    }

    // Horizontal circle, with a vertical profile matching the height and grade at both mouths.
    internal readonly struct RoadBend
    {
        internal readonly Vec2 Center;
        private readonly Vec2 _centerShift;
        internal readonly float Radius, Sweep;
        private readonly Vec3 _from, _to, _incoming, _outgoing;

        internal RoadBend(Vec2 center, float radius, float sweep, Vec3 from, Vec3 to, Vec3 incoming, Vec3 outgoing,
            Vec2 centerShift = default)
        {
            Center = center; Radius = radius; Sweep = sweep;
            _centerShift = centerShift;
            _from = from; _to = to; _incoming = incoming; _outgoing = outgoing;
        }

        internal float RadiusAt(float offset) => Radius + Math.Sign(Sweep) * offset;
        internal int Segments(float halfWidth) => Math.Max(2, (int)MathF.Ceiling(MathF.Abs(Sweep) * RadiusAt(Math.Sign(Sweep) * halfWidth)));

        internal void Sample(float fraction, float offset, out Vec3 position, out Vec3 tangent)
        {
            float radius = RadiusAt(offset), angle = Sweep * fraction;
            var incoming = RoadIntersectionMath.XZ(_incoming).Normalized;
            var outgoing = RoadIntersectionMath.XZ(_outgoing).Normalized;
            var direction = incoming * MathF.Cos(angle) + incoming.PerpLeft * MathF.Sin(angle);
            if (fraction <= 0) direction = incoming;
            if (fraction >= 1) direction = outgoing;
            var right = direction.PerpRight;
            var point = Center + right * (Math.Sign(Sweep) * radius) +
                _centerShift * (fraction * fraction * (3 - 2 * fraction));
            if (fraction <= 0) point = RoadIntersectionMath.XZ(_from) + right * offset;
            if (fraction >= 1) point = RoadIntersectionMath.XZ(_to) + right * offset;

            float length = Radius * MathF.Abs(Sweep);
            float inHoriz = RoadIntersectionMath.XZ(_incoming).Length;
            float outHoriz = RoadIntersectionMath.XZ(_outgoing).Length;
            float startSlope = inHoriz > 1e-5f ? _incoming.Y / inHoriz * length : 0f;
            float endSlope = outHoriz > 1e-5f ? _outgoing.Y / outHoriz * length : 0f;
            float t = fraction, u = 1 - t, rise = _to.Y - _from.Y;
            float height = _from.Y + t * t * (3 - 2 * t) * rise + t * u * (u * startSlope - t * endSlope);
            float dy = 6 * t * u * rise + u * (1 - 3 * t) * startSlope + t * (3 * t - 2) * endSlope;
            float horizontal = radius * MathF.Abs(Sweep);
            position = new Vec3(point.X, height, point.Z);
            tangent = new Vec3(direction.X * horizontal, dy, direction.Z * horizontal).Normalized;
        }

        internal Vec3 Point(float fraction, float offset)
        {
            Sample(fraction, offset, out var point, out _);
            return point;
        }
    }

    public struct FilletArc
    {
        public int ArmIndexA, ArmIndexB;
        public Vec3[] RoadwayPoints, OuterPoints;
        internal bool RoundaboutShoulder;
    }

    public struct StopLineSpec
    {
        public EntityId EdgeId;
        public Vec3 Left, Right, OutwardTangent;
        public float DistanceFromNode;
        public bool IsYield;
    }

    public struct CrosswalkSpec
    {
        public EntityId EdgeId;
        public Vec3 Center, Left, Right, OutwardTangent;
        public float Width;
        public bool IsOverpass;
        public bool HasBuiltInBridge;
    }

    public sealed class JunctionGeometry
    {
        public EntityId NodeId;
        public JunctionKind Kind;
        public Vec3 Center, PlaneNormal;
        public JunctionArm[] Arms;
        internal RoadBend Bend;
        internal bool Roundabout;
        public FilletArc[] Fillets = Array.Empty<FilletArc>();
        public Vec3[] RoadwayPolygon = Array.Empty<Vec3>(), OuterPolygon = Array.Empty<Vec3>();
        public int[] RoadwayTriangles = Array.Empty<int>(), OuterTriangles = Array.Empty<int>();
        public StopLineSpec[] StopLines = Array.Empty<StopLineSpec>();
        public CrosswalkSpec[] Crosswalks = Array.Empty<CrosswalkSpec>();
        internal int ThroughArmA = -1, ThroughArmB = -1;
    }

    public static class JunctionSolver
    {
        private static readonly Vec3 Up = new Vec3(0, 1, 0);
        private const float Margin = 2f;
        private const float SharedTrimLimit = .42f;
        private const float CornerReachFraction = .9f;
        private const float CrosswalkSetback = .12f;
        private const float CrosswalkWidth = 2f;
        internal const float JunctionMedianSetback = 2.5f;
        internal const float GuardrailSetback = .2f;
        public const float PedestrianOverpassClearance = 4.6f;
        public const float PedestrianOverpassCoverRadius = 18f;
        [ThreadStatic] private static List<EntityId> _overpassQueryScratch;

        public static bool HasElevatedPedestrianOverpassNear(RoadNetworkV2 network, Vec3 groundPoint, float radius = PedestrianOverpassCoverRadius)
        {
            if (network == null) return false;
            var scratch = _overpassQueryScratch ??= new List<EntityId>(16);
            scratch.Clear();
            var center2 = new Vec2(groundPoint.X, groundPoint.Z);
            network.QueryEdgesInRadius(center2, radius, scratch);
            float radiusSq = radius * radius;
            for (int i = 0; i < scratch.Count; i++)
            {
                if (!network.TryGetEdge(scratch[i], out var e)) continue;
                if (e.Kind != RoadKind.Pedestrian || (e.Elevation != RoadElevationMode.Elevated && e.Elevation != RoadElevationMode.Bridge))
                    continue;
                e.Curve.ClosestPoint(center2, out float t, out float distSq);
                if (distSq > radiusSq) continue;
                var p = e.Curve.Evaluate(t);
                if (p.Y >= groundPoint.Y + 1.5f)
                    return true;
            }
            return false;
        }

        // Keep the full highway ribbon. Only the part of each ramp cross-section outside
        // its shoulder contributes pavement, starting from a zero-width nose.
        internal static void ClipHighwayTaper(RoadEdge highway, Vec3 center, Vec3 right, float width,
            out float left, out float rightEdge, out float rise, out bool joined)
        {
            highway.Curve.ClosestPoint(RoadIntersectionMath.XZ(center), out float t, out _);
            var p = highway.Curve.Evaluate(t);
            var normal = RoadIntersectionMath.XZ(highway.Curve.Tangent(t)).Normalized.PerpRight;
            float lateral = Vec2.Dot(RoadIntersectionMath.XZ(center - p), normal);
            float projection = Vec2.Dot(RoadIntersectionMath.XZ(right), normal) * (lateral < 0 ? -1 : 1);
            float shoulder = RoadProfile.Get(highway).RoadwayHalfWidth;
            float overhang = shoulder - Math.Abs(lateral);
            float cut = overhang / ((projection < 0 ? -1 : 1) * Math.Max(.001f, Math.Abs(projection)));
            left = projection >= 0 ? Math.Clamp(cut, -width, width) : -width;
            rightEdge = projection < 0 ? Math.Clamp(cut, -width, width) : width;
            float clearance = -overhang - Math.Abs(projection) * width;
            joined = clearance <= 0;
            rise = (p.Y - center.Y) * (1 - Math.Clamp(clearance / 3, 0, 1));
        }

        internal static bool TryGuardrailSpan(ContinuousHeightmap terrain, Vec3 a, Vec3 b, out float start, out float end)
        {
            start = 0; end = 1;
            bool highStart = AboveGround(0), highEnd = AboveGround(1);
            if (highStart && highEnd) return AboveGround(.5f);
            if (!highStart && !highEnd) return false;

            // Find the clearance crossing for this short roadside segment.
            float lo = 0, hi = 1;
            for (int i = 0; i < 9; i++)
            {
                float mid = (lo + hi) * .5f;
                if (AboveGround(mid) == highStart) lo = mid;
                else hi = mid;
            }
            if (highStart) end = lo; else start = hi;
            return end > start;

            bool AboveGround(float t)
            {
                var p = Vec3.Lerp(a, b, t);
                return p.Y - terrain.SampleHeight(p.X, p.Z) >= 1;
            }
        }

        internal static JunctionGeometry Layout(RoadNetworkV2 network, EntityId nodeId, bool forRendering, bool joinRibbons = true)
        {
            if (!network.TryGetNode(nodeId, out var node)) throw new ArgumentException("Unknown road node.", nameof(nodeId));
            var ids = new List<EntityId>();
            network.GetConnectedEdges(nodeId, ids);
            var arms = new JunctionArm[ids.Count];
            for (int i = 0; i < arms.Length; i++)
            {
                network.TryGetEdge(ids[i], out var edge);
                var profile = RoadProfile.Get(edge);
                bool start = edge.StartNode == nodeId;
                var direction = edge.Curve.Tangent(start ? 0 : 1) * (start ? 1 : -1);
                arms[i] = new JunctionArm
                {
                    EdgeId = edge.Id,
                    IsStartOfEdge = start,
                    OneWayOutOfNode = start ^ edge.RunsInReverse,
                    Kind = edge.Kind,
                    Elevation = edge.Elevation,
                    // Positive rotation around +Y, starting at +Z. The next mouth borders this mouth's right side.
                    Azimuth = MathF.Atan2(direction.X, direction.Z),
                    HalfWidth = profile.HalfWidth,
                    ZoneLayoutHalfWidth = profile.ZoneLayoutHalfWidth,
                    RoadwayHalfWidth = profile.RoadwayHalfWidth,
                    SidewalkWidth = profile.SidewalkWidth,
                    HighwayTaper = edge.Kind == RoadKind.HighwayRamp && (edge.LaneFlags & RoadNetworkV2.HighwayTaperFlag) != 0
                };
            }
            Array.Sort(arms, (a, b) => a.Azimuth.CompareTo(b.Azimuth));
            int highway = Array.FindIndex(arms, a => a.Kind == RoadKind.Highway);
            if (highway >= 0 && Array.Exists(arms, a => a.HighwayTaper) &&
                Array.TrueForAll(arms, a => a.Kind == RoadKind.Highway || a.HighwayTaper))
            {
                network.TryGetEdge(arms[highway].EdgeId, out var main);
                var axis = RoadIntersectionMath.XZ(main.Curve.Tangent(arms[highway].IsStartOfEdge ? 0 : 1)).Normalized;
                var lanes = RoadProfile.Get(main).Lanes;
                float laneOffset = lanes[lanes.Length - 1].LateralOffset;
                for (int i = 0; i < arms.Length; i++)
                {
                    ref var arm = ref arms[i];
                    network.TryGetEdge(arm.EdgeId, out var edge);
                    float trim = 0;
                    if (!forRendering && arm.HighwayTaper)
                    {
                        float max = .42f * edge.Length;
                        if ((edge.EditFlags & RoadEditFlags.ShapedHighwayRamp) != 0)
                        {
                            // Leave space for the lane-change connector from the outer through lane.
                            trim = Math.Min(14, max);
                        }
                        else
                        {
                            for (trim = Math.Min(1, max); trim < max; trim = Math.Min(trim + 1, max))
                            {
                                edge.Curve.SampleAtDistance(arm.IsStartOfEdge ? trim : edge.Length - trim, out var p, out _);
                                if (Math.Abs(Vec2.Dot(RoadIntersectionMath.XZ(p - node.Position), axis.PerpRight)) >= laneOffset)
                                    break;
                            }
                        }
                    }
                    SetMouth(ref arm, edge, trim);
                }
                return new JunctionGeometry
                {
                    NodeId = nodeId, Center = node.Position, PlaneNormal = Up, Arms = arms, Kind = JunctionKind.HighwayTaper
                };
            }
            var kind = JunctionKind.DeadEnd;
            if (arms.Length == 2)
            {
                float deviation = MathF.Abs(MathF.PI - (arms[1].Azimuth - arms[0].Azimuth));
                kind = arms[0].Kind == arms[1].Kind && deviation < 5 * MathF.PI / 180
                    ? JunctionKind.StraightThrough : JunctionKind.Transition;
            }
            if (arms.Length >= 3) kind = JunctionKind.Intersection;
            var zoneKind = kind;
            if (kind == JunctionKind.StraightThrough &&
                (arms[0].HalfWidth != arms[1].HalfWidth || arms[0].RoadwayHalfWidth != arms[1].RoadwayHalfWidth))
                kind = JunctionKind.Transition;
            bool groundRampJunction = IsGroundRampJunction(arms);
            bool mixedSidewalkJunction = false;
            bool ringJunction = false;
            if (forRendering && kind == JunctionKind.Intersection)
                foreach (var arm in arms)
                    if (network.TryGetEdge(arm.EdgeId, out var ring) && TryGetRoundaboutCenter(network, ring, out _))
                    { ringJunction = true; break; }
            if (kind == JunctionKind.Transition || kind == JunctionKind.Intersection)
            {
                for (int i = 0; i < arms.Length; i++)
                {
                    int j = (i + 1) % arms.Length;
                    float angle = arms[j].Azimuth - arms[i].Azimuth;
                    if (j == 0) angle += 2 * MathF.PI;
                    bool sidewalkCorner = kind == JunctionKind.Intersection && !groundRampJunction &&
                        arms[i].SidewalkWidth > 0 && arms[j].SidewalkWidth > 0;
                    bool mixedCorner = sidewalkCorner && angle < MathF.PI &&
                        MathF.Abs(arms[i].HalfWidth - arms[j].HalfWidth) > .01f;
                    mixedSidewalkJunction |= mixedCorner;
                    CornerSetback(angle, arms[i].HalfWidth, arms[j].HalfWidth, out float a, out float b);
                    // A two-arm width transition has a dedicated taper budget.
                    bool mixedTaper = kind == JunctionKind.Transition && MathF.Abs(arms[i].HalfWidth - arms[j].HalfWidth) > .01f;
                    if (mixedTaper) a = b = 0f;
                    float minimum = MinimumSetback(kind, arms[i].HalfWidth, arms[j].HalfWidth);
                    if (forRendering && joinRibbons && mixedTaper && arms[i].SidewalkWidth > 0 && arms[j].SidewalkWidth > 0)
                        minimum = Math.Max(minimum, 2.5f * MathF.Abs(arms[i].HalfWidth - arms[j].HalfWidth));
                    if (zoneKind != JunctionKind.StraightThrough)
                    {
                        CornerSetback(angle, arms[i].ZoneLayoutHalfWidth, arms[j].ZoneLayoutHalfWidth, out float zoneA, out float zoneB);
                        if (mixedTaper) zoneA = zoneB = 0f;
                        float zoneMinimum = MinimumSetback(zoneKind, arms[i].ZoneLayoutHalfWidth, arms[j].ZoneLayoutHalfWidth);
                        arms[i].ZoneTrimDistance = Math.Max(arms[i].ZoneTrimDistance, Math.Max(zoneMinimum, zoneA + Margin));
                        arms[j].ZoneTrimDistance = Math.Max(arms[j].ZoneTrimDistance, Math.Max(zoneMinimum, zoneB + Margin));
                    }
                    float clearance = Margin;
                    if (sidewalkCorner && angle > .01f && angle < MathF.PI)
                    {
                        float reach = CurbRadius(arms[i], arms[j]) / MathF.Tan(angle * .5f);
                        // The per-edge budget below limits the reach even when a sharp sector needs a longer lead-in.
                        clearance = Math.Max(clearance, !forRendering || ringJunction ? Math.Min(6f, reach) : reach);
                    }
                    arms[i].TrimDistance = Math.Max(arms[i].TrimDistance, Math.Max(minimum, a + clearance));
                    arms[j].TrimDistance = Math.Max(arms[j].TrimDistance, Math.Max(minimum, b + clearance));
                    if (kind == JunctionKind.Transition)
                        SetInsideBendTrim(ref arms[i], ref arms[j], angle);
                }
            }
            int throughA = -1, throughB = -1;
            if (forRendering && kind == JunctionKind.Intersection)
            {
                foreach (ref var arm in arms.AsSpan())
                {
                    if (!network.TryGetEdge(arm.EdgeId, out var ring) || !TryGetRoundaboutCenter(network, ring, out var center) ||
                        !TryRoundaboutShoulderReach(network, ring, nodeId, center, out var branch, out bool needsSpace,
                            out float ringReach, out float branchReach) || !needsSpace) continue;
                    arm.TrimDistance = Math.Max(arm.TrimDistance, ringReach);
                    for (int i = 0; i < arms.Length; i++)
                        if (arms[i].EdgeId == branch)
                            arms[i].RoundaboutBranchReach = Math.Max(arms[i].RoundaboutBranchReach, branchReach);
                }
            }
            bool terminal = forRendering && TryFindRampTerminal(arms, out throughA, out throughB);
            float terminalLimit = float.PositiveInfinity;
            if (terminal)
            {
                float rampWidth = 0;
                foreach (var candidate in arms)
                    if (candidate.Kind == RoadKind.HighwayRamp)
                        rampWidth = Math.Max(rampWidth, 2 * candidate.HalfWidth);
                terminalLimit = 2 * arms[throughA].HalfWidth + rampWidth;
            }
            for (int i = 0; i < arms.Length; i++)
            {
                ref var arm = ref arms[i];
                network.TryGetEdge(arm.EdgeId, out var edge);
                float trimLimit = SharedTrimLimit;
                bool roomAtTerminal = forRendering && kind == JunctionKind.Intersection && !ringJunction && !groundRampJunction;
                if ((groundRampJunction || (mixedSidewalkJunction || roomAtTerminal) && arm.TrimDistance > trimLimit * edge.Length) &&
                    arm.Elevation == RoadElevationMode.Ground)
                {
                    // A terminal has no competing trim. Use the extra room for a short mixed-width approach.
                    network.GetConnectedEdges(arm.IsStartOfEdge ? edge.EndNode : edge.StartNode, ids);
                    if (ids.Count == 1) trimLimit = roomAtTerminal ? .85f : .65f;
                }
                float setbackLimit = trimLimit * edge.Length;
                float zoneLimit = groundRampJunction && HasNewRamp(arms)
                    ? Math.Min(setbackLimit, 2 * arm.ZoneLayoutHalfWidth) : setbackLimit;
                arm.ZoneTrimDistance = Math.Min(arm.ZoneTrimDistance, zoneLimit);
                if (arm.RoundaboutBranchReach > 0f)
                {
                    arm.TrimDistance = Math.Max(arm.TrimDistance, arm.RoundaboutBranchReach);
                    network.GetConnectedEdges(arm.IsStartOfEdge ? edge.EndNode : edge.StartNode, ids);
                    if (ids.Count == 1) setbackLimit = Math.Max(setbackLimit, edge.Length - .05f);
                }
                if (forRendering && kind == JunctionKind.Intersection && arm.TrimDistance > setbackLimit &&
                    CanExtendRoundaboutShoulder(network, arms, arm, edge, out float extensionShare))
                    setbackLimit = Math.Max(setbackLimit, edge.Length * extensionShare - .05f);
                else if (forRendering && kind == JunctionKind.Intersection &&
                    TryGetRoundaboutCenter(network, edge, out var ringCenter))
                {
                    var opposite = arm.IsStartOfEdge ? edge.EndNode : edge.StartNode;
                    bool wide = HasSixLaneApproach(network, nodeId);
                    bool oppositeWide = HasSixLaneApproach(network, opposite);
                    if (wide || oppositeWide)
                    {
                        // A wide approach meets a small ring farther along the arc. Both ends
                        // partition one arc so extending a shoulder cannot overlap the next mouth.
                        float radius = (RoadIntersectionMath.XZ(edge.Curve.P0) - ringCenter).Length;
                        float compact = Math.Clamp((RoadBuilderV2.RoundaboutMediumRadius - radius) /
                            (RoadBuilderV2.RoundaboutMediumRadius - RoadBuilderV2.RoundaboutSmallRadius), 0f, 1f);
                        float wideShare = .57f + .12f * compact;
                        float share = wide && HasStraightContinuation(network, edge, arm) ? .95f :
                            wide == oppositeWide ? .49f : wide ? wideShare : .99f - wideShare;
                        setbackLimit = edge.Length * share;
                    }
                    bool foundHere = TryRoundaboutShoulderReach(network, edge, nodeId, ringCenter, out _,
                        out bool needsHere, out float hereReach, out _);
                    bool foundOpposite = TryRoundaboutShoulderReach(network, edge, opposite, ringCenter, out _,
                        out bool needsOpposite, out float oppositeReach, out _);
                    if (needsHere || needsOpposite)
                    {
                        // Each end reserves the space it needs. The unclaimed span remains on the road ribbon.
                        float usable = edge.Length * .99f;
                        float here = foundHere ? hereReach : edge.Length * SharedTrimLimit;
                        float there = foundOpposite ? oppositeReach : edge.Length * SharedTrimLimit;
                        float spare = Math.Max(0, usable - here - there);
                        setbackLimit = here * Math.Min(1f, usable / (here + there)) + spare * .5f;
                    }
                }
                if (terminal)
                {
                    // A matching straight continuation has no mouth at the other end.
                    // Let the terminal use the short link to clear the ramp opening.
                    if (arm.SidewalkWidth > 0 && ContinuationAlignment(network, edge, arm, allowElevationChange: true) > .997f)
                        setbackLimit = edge.Length;
                    setbackLimit = Math.Min(setbackLimit, terminalLimit);
                }
                else if (groundRampJunction && HasNewRamp(arms))
                    setbackLimit = Math.Min(setbackLimit, 2 * arm.HalfWidth);
                arm.TrimDistance = Math.Min(arm.TrimDistance, setbackLimit);
            }
            RoadBend bend = default;
            // A small turn is straight for traffic, but its two perpendicular end sections
            // leave an open wedge on the outside. Join the rendered ribbons separately.
            bool urbanJoin = forRendering && joinRibbons && arms.Length == 2 && arms[0].Kind == arms[1].Kind &&
                arms[0].Kind is RoadKind.Street or RoadKind.Boulevard or RoadKind.Avenue &&
                arms[0].Elevation == RoadElevationMode.Ground && arms[1].Elevation == RoadElevationMode.Ground &&
                arms[0].HalfWidth == arms[1].HalfWidth && arms[0].RoadwayHalfWidth == arms[1].RoadwayHalfWidth;
            if ((kind == JunctionKind.Transition || urbanJoin) && !node.HasTrafficLight && !node.IsMapGate &&
                TryBend(network, arms, ids, urbanJoin, out bend))
                kind = JunctionKind.Bend;
            else
                for (int i = 0; i < arms.Length; i++)
                {
                    ref var arm = ref arms[i];
                    network.TryGetEdge(arm.EdgeId, out var edge);
                    SetMouth(ref arm, edge, arm.TrimDistance);
                }
            if (kind == JunctionKind.Transition && arms[0].SidewalkWidth > 0 && arms[1].SidewalkWidth > 0)
            {
                network.TryGetEdge(arms[0].EdgeId, out var first);
                network.TryGetEdge(arms[1].EdgeId, out var second);
                bool firstDivided = RoadProfile.Get(first).MedianHalfWidth > 0;
                bool secondDivided = RoadProfile.Get(second).MedianHalfWidth > 0;
                if (firstDivided != secondDivided)
                    arms[firstDivided ? 0 : 1].MedianSetback = JunctionMedianSetback;
            }
            return new JunctionGeometry
            {
                NodeId = nodeId, Center = node.Position, PlaneNormal = Up, Arms = arms, Kind = kind, Bend = bend,
                ThroughArmA = terminal ? throughA : -1, ThroughArmB = terminal ? throughB : -1
            };
        }

        private static bool TryRoundaboutShoulderReach(RoadNetworkV2 network, in RoadEdge ring, EntityId id, Vec2 center,
            out EntityId branchId, out bool needsSpace, out float ringReach, out float branchReach)
        {
            branchId = default;
            needsSpace = false;
            ringReach = branchReach = 0;
            var connected = network.ConnectedEdges(id);
            if (connected.Count < 3) return false;
            bool start = ring.StartNode == id;
            var at = RoadIntersectionMath.XZ(start ? ring.Curve.P0 : ring.Curve.P3) - center;
            var ringDirection = RoadIntersectionMath.XZ(ring.Curve.Tangent(start ? 0 : 1) * (start ? 1 : -1)).Normalized;
            var ringProfile = RoadProfile.Get(ring);
            var branch = default(RoadEdge);
            var along = default(Vec2);
            float nearestAngle = float.PositiveInfinity;
            for (int i = 0; i < connected.Count; i++)
            {
                var edgeId = connected[i];
                if (edgeId == ring.Id || !network.TryGetEdge(edgeId, out var candidate)) continue;
                bool branchStart = candidate.StartNode == id;
                var direction = RoadIntersectionMath.XZ(candidate.Curve.Tangent(branchStart ? 0 : 1) * (branchStart ? 1 : -1)).Normalized;
                // The exterior borders the next clockwise arm at the start of the ring,
                // and the previous arm at the end, even when the node has several approaches.
                float angle = MathF.Atan2(Vec2.Cross(direction, ringDirection), Vec2.Dot(direction, ringDirection)) * (start ? 1 : -1);
                if (angle < 0f) angle += 2 * MathF.PI;
                if (angle >= nearestAngle) continue;
                nearestAngle = angle;
                branch = candidate;
                along = direction;
            }
            if (!branch.Id.IsValid || branch.Elevation != RoadElevationMode.Ground ||
                TryRoundaboutArcCenter(branch, out var otherCenter) && SameRoundaboutCenter(center, otherCenter)) return false;

            branchId = branch.Id;
            var across = along.PerpLeft;
            if (Vec2.Dot(across, ringDirection) < 0) across *= -1;
            var profile = RoadProfile.Get(branch);
            needsSpace = profile.MedianHalfWidth > 0f || Math.Abs(Vec2.Dot(along, at.Normalized.PerpLeft)) > .1f;
            Measure(ringProfile.HalfWidth, profile.HalfWidth, 1f, out float curbRing, out float curbBranch);
            Measure(ringProfile.RoadwayHalfWidth, profile.RoadwayHalfWidth,
                1f + Math.Min(ringProfile.SidewalkWidth, profile.SidewalkWidth), out float roadRing, out float roadBranch);
            ringReach = Math.Max(curbRing, roadRing);
            branchReach = Math.Max(curbBranch, roadBranch);
            return true;

            void Measure(float ringHalf, float branchHalf, float blend, out float arcReach, out float tailReach)
            {
                float radius = at.Length + ringHalf + blend;
                float offset = Vec2.Dot(at, across) + branchHalf + blend;
                float tail = MathF.Sqrt(Math.Max(0, radius * radius - offset * offset));
                var touch = across * Math.Clamp(offset, -radius, radius) + along * tail;
                float sweep = MathF.Atan2(Vec2.Cross(at, touch), Vec2.Dot(at, touch));
                arcReach = Math.Max(0f, sweep * MathF.Sign(Vec2.Cross(at, ringDirection))) * at.Length + .75f;
                tailReach = Math.Max(0f, tail - Vec2.Dot(at, along)) + 1.5f;
            }
        }

        private static bool HasSixLaneApproach(RoadNetworkV2 network, EntityId node)
        {
            var edges = network.ConnectedEdges(node);
            for (int i = 0; i < edges.Count; i++)
            {
                if (!network.TryGetEdge(edges[i], out var edge)) continue;
                var profile = RoadProfile.Get(edge);
                if (!profile.IsOneWay && profile.MedianHalfWidth > 0 && profile.Lanes.Length == 6) return true;
            }
            return false;
        }

        private static void SetInsideBendTrim(ref JunctionArm a, ref JunctionArm b, float angle)
        {
            const float degrees = MathF.PI / 180f;
            if (a.Elevation != RoadElevationMode.Ground || b.Elevation != RoadElevationMode.Ground ||
                a.SidewalkWidth <= 0f || b.SidewalkWidth <= 0f || MathF.Abs(a.HalfWidth - b.HalfWidth) <= .01f ||
                angle < 45f * degrees) return;

            // Leave gentle tapers alone. Give the inside of a sharper two-width bend room to
            // begin curving while it still follows the tangent of the narrow approach.
            float strength = Math.Clamp((120f * degrees - angle) / (10f * degrees), 0f, 1f);
            if (strength < .0001f) return;
            float baseRadius = CurbRadius(a, b);
            float targetRadius = MathF.Max(a.HalfWidth, b.HalfWidth) * 1.3f;
            a.InsideFilletRadius = baseRadius + (targetRadius - baseRadius) * strength * strength * (3f - 2f * strength);
            CornerSetback(angle, a.RoadwayHalfWidth, b.RoadwayHalfWidth, out float reachA, out float reachB);
            float tangentReach = a.InsideFilletRadius / MathF.Tan(angle * .5f);
            // Allow room for a straight tangent sample before the circular arc.
            float clearance = tangentReach / CornerReachFraction + .1f;
            a.TrimDistance = MathF.Max(a.TrimDistance, reachA + clearance);
            b.TrimDistance = MathF.Max(b.TrimDistance, reachB + clearance);
        }

        private static float MinimumSetback(JunctionKind kind, float a, float b)
        {
            if (kind != JunctionKind.Transition) return Margin;
            float difference = MathF.Abs(a - b);
            return difference > .01f ? MathF.Max(Margin, 1.55f * difference) : 7f;
        }

        private static void CornerSetback(float angle, float widthA, float widthB, out float a, out float b)
        {
            a = b = 0f;
            if (angle < 1e-4f)
                a = b = MathF.Max(widthA, widthB) * 6f;
            else if (angle < MathF.PI - .001f)
            {
                float cos = MathF.Cos(angle), sin = MathF.Max(MathF.Sin(angle), .05f);
                // The wide arm can push the other mouth out without using any of its own reach.
                a = Math.Max(0f, (widthB + widthA * cos) / sin);
                b = Math.Max(0f, (widthA + widthB * cos) / sin);
            }
        }

        private static void SetMouth(ref JunctionArm arm, RoadEdge edge, float trim)
        {
            arm.TrimDistance = trim;
            edge.Curve.SampleAtDistance(arm.IsStartOfEdge ? trim : edge.Length - trim, out arm.CenterAtTrim, out var tangent);
            arm.OutwardTangent = arm.IsStartOfEdge ? tangent : tangent * -1;
            var right = Vec3.Cross(Up, arm.OutwardTangent).Normalized;
            if (right.LengthSq == 0) right = new Vec3(1, 0, 0);
            arm.LeftRoadwayEdge = arm.CenterAtTrim - right * arm.RoadwayHalfWidth;
            arm.RightRoadwayEdge = arm.CenterAtTrim + right * arm.RoadwayHalfWidth;
            arm.LeftOuterEdge = arm.CenterAtTrim - right * arm.HalfWidth;
            arm.RightOuterEdge = arm.CenterAtTrim + right * arm.HalfWidth;
        }

        private static bool TryBend(RoadNetworkV2 network, JunctionArm[] arms, List<EntityId> ids,
            bool urbanJoin, out RoadBend bend)
        {
            bend = default;
            var a = arms[0]; var b = arms[1];
            if (a.Kind != b.Kind || a.HalfWidth != b.HalfWidth || a.Elevation != b.Elevation) return false;
            network.TryGetEdge(a.EdgeId, out var edgeA);
            network.TryGetEdge(b.EdgeId, out var edgeB);
            if (ForcesSignal(a, edgeA) || ForcesSignal(b, edgeB)) return false;
            float sweep = MathF.PI - (b.Azimuth - a.Azimuth);
            if (MathF.Abs(sweep) < .002f || MathF.Abs(sweep) > MathF.PI - .002f) return false;

            float minTurn = Math.Max(RoadProfile.Get(edgeA).MinTurnRadius, RoadProfile.Get(edgeB).MinTurnRadius);
            float radius = Math.Max(minTurn, a.HalfWidth + .5f);
            float limitA = TrimLimit(a, edgeA), limitB = TrimLimit(b, edgeB);
            for (int i = 0; i < 4; i++)
            {
                // Nearby radii avoid unstable distance samples at float precision on long edges.
                if (FitBend(arms, edgeA, edgeB, sweep, radius + i * .01f, limitA, limitB, out bend)) return true;
            }
            return urbanJoin && TryShortJoin(arms, edgeA, edgeB, radius, out bend);

            float TrimLimit(JunctionArm arm, RoadEdge edge)
            {
                network.GetConnectedEdges(arm.IsStartOfEdge ? edge.EndNode : edge.StartNode, ids);
                // A terminal contributes no trim. For a shared edge, leave room for the other junction.
                return edge.Length * (ids.Count == 1 ? .95f : .42f);
            }

            static bool ForcesSignal(JunctionArm arm, RoadEdge edge) => (edge.EditFlags &
                (arm.IsStartOfEdge ? RoadEditFlags.ForceTrafficLightStart : RoadEditFlags.ForceTrafficLightEnd)) != 0;
        }

        // A short shared edge may not have room for a symmetric circular fillet.
        // Keep both trim budgets and interpolate the two arc centers with zero
        // endpoint derivatives, so the curb and paint meet both mouths tangentially.
        private static bool TryShortJoin(JunctionArm[] arms, RoadEdge edgeA, RoadEdge edgeB, float minRadius,
            out RoadBend bend)
        {
            bend = default;
            var a = arms[0]; var b = arms[1];
            if (a.TrimDistance <= 0 || b.TrimDistance <= 0) return false;
            SetMouth(ref a, edgeA, a.TrimDistance);
            SetMouth(ref b, edgeB, b.TrimDistance);
            var incoming = RoadIntersectionMath.XZ(a.OutwardTangent).Normalized * -1;
            var outgoing = RoadIntersectionMath.XZ(b.OutwardTangent).Normalized;
            float turn = MathF.Atan2(Vec2.Cross(incoming, outgoing), Vec2.Dot(incoming, outgoing));
            float angle = MathF.Abs(turn);
            if (angle < .002f) return false;
            var from = RoadIntersectionMath.XZ(a.CenterAtTrim);
            var to = RoadIntersectionMath.XZ(b.CenterAtTrim);
            float radius = (to - from).Length / (2 * MathF.Sin(angle * .5f));
            if (radius < minRadius) return false;
            float signedRadius = Math.Sign(turn) * radius;
            var center = from + incoming.PerpLeft * signedRadius;
            var shift = to + outgoing.PerpLeft * signedRadius - center;
            // Smoothstep's peak derivative is 1.5. Even the inside sidewalk
            // must advance faster than the correction, or the strip can fold.
            if ((radius - a.HalfWidth) * angle <= 1.5f * shift.Length) return false;
            bend = new RoadBend(center, radius, turn, a.CenterAtTrim, b.CenterAtTrim,
                a.OutwardTangent * -1, b.OutwardTangent, shift);
            arms[0] = a; arms[1] = b;
            return true;
        }

        private static bool FitBend(JunctionArm[] arms, RoadEdge edgeA, RoadEdge edgeB, float sweep, float radius,
            float limitA, float limitB, out RoadBend bend)
        {
            bend = default;
            var a = arms[0]; var b = arms[1];
            float side = Math.Sign(sweep);
            float initial = radius * MathF.Tan(MathF.Abs(sweep) / 2);
            float trimA = Math.Min(initial, limitA), trimB = Math.Min(initial, limitB);
            for (int i = 0; i < 12; i++)
            {
                SetMouth(ref a, edgeA, trimA); SetMouth(ref b, edgeB, trimB);
                var directionA = RoadIntersectionMath.XZ(a.OutwardTangent).Normalized;
                var directionB = RoadIntersectionMath.XZ(b.OutwardTangent).Normalized;
                // Intersect the two radius-offset curves. Their crossing gives the circle center.
                var offsetA = directionA.PerpRight * (side * radius);
                var offsetB = directionB.PerpLeft * (side * radius);
                var delta = RoadIntersectionMath.XZ(b.CenterAtTrim - a.CenterAtTrim) + offsetB - offsetA;
                if (delta.LengthSq <= 2.5e-7f)
                {
                    float turn = MathF.Atan2(Vec2.Cross(directionA * -1, directionB), -Vec2.Dot(directionA, directionB));
                    if (turn * side < .002f || trimA <= 0 || trimB <= 0) return false;
                    bend = new RoadBend(RoadIntersectionMath.XZ(a.CenterAtTrim) + offsetA, radius, turn,
                        a.CenterAtTrim, b.CenterAtTrim, a.OutwardTangent * -1, b.OutwardTangent);
                    arms[0] = a; arms[1] = b;
                    return true;
                }
                var derivativeA = OffsetDerivative(a, edgeA, side * radius);
                var derivativeB = OffsetDerivative(b, edgeB, -side * radius);
                float det = Vec2.Cross(derivativeA, derivativeB);
                if (MathF.Abs(det) < .0001f) return false;
                float nextA = Math.Clamp(trimA + Vec2.Cross(delta, derivativeB) / det, 0, limitA);
                float nextB = Math.Clamp(trimB + Vec2.Cross(delta, derivativeA) / det, 0, limitB);
                if (nextA == trimA && nextB == trimB) return false;
                trimA = nextA; trimB = nextB;
            }
            return false;

            static Vec2 OffsetDerivative(JunctionArm arm, RoadEdge edge, float offset)
            {
                float t = edge.Curve.ParameterAtDistance(arm.IsStartOfEdge ? arm.TrimDistance : edge.Length - arm.TrimDistance);
                var first = RoadIntersectionMath.XZ(edge.Curve.Derivative(t));
                var second = RoadIntersectionMath.XZ(edge.Curve.SecondDerivative(t));
                float horizontal = first.Length;
                if (horizontal < 1e-5f) return default;
                float curvature = Vec2.Cross(first, second) / (horizontal * horizontal * horizontal);
                if (!arm.IsStartOfEdge) curvature = -curvature;
                return RoadIntersectionMath.XZ(arm.OutwardTangent) * (1 + offset * curvature);
            }
        }

        public static void GetEdgeTrims(RoadNetworkV2 network, EntityId edgeId, out float trimStart, out float trimEnd,
            ContinuousHeightmap terrain = null)
            => GetEdgeTrims(network, edgeId, false, out trimStart, out trimEnd, out _, out _);

        internal static void GetRenderEdgeTrims(RoadNetworkV2 network, EntityId edgeId, out float trimStart, out float trimEnd,
            out bool throughStart, out bool throughEnd)
            => GetEdgeTrims(network, edgeId, true, out trimStart, out trimEnd, out throughStart, out throughEnd);

        private static void GetEdgeTrims(RoadNetworkV2 network, EntityId edgeId, bool forRendering,
            out float trimStart, out float trimEnd, out bool throughStart, out bool throughEnd)
        {
            if (!network.TryGetEdge(edgeId, out var edge)) throw new ArgumentException("Unknown road edge.", nameof(edgeId));
            GetEdgeMouths(network, edge, forRendering, out var start, out var end, out throughStart, out throughEnd);
            trimStart = start.TrimDistance;
            trimEnd = end.TrimDistance;
        }

        internal static void GetEdgeMouths(RoadNetworkV2 network, RoadEdge edge, out JunctionArm start, out JunctionArm end)
            => GetEdgeMouths(network, edge, false, out start, out end, out _, out _);

        internal static void GetRenderEdgeMouths(RoadNetworkV2 network, RoadEdge edge,
            out JunctionArm start, out JunctionArm end, out bool throughStart, out bool throughEnd)
            => GetEdgeMouths(network, edge, true, out start, out end, out throughStart, out throughEnd);

        private static void GetEdgeMouths(RoadNetworkV2 network, RoadEdge edge, bool forRendering,
            out JunctionArm start, out JunctionArm end, out bool throughStart, out bool throughEnd)
        {
            start = FindMouth(edge.StartNode, out throughStart);
            end = FindMouth(edge.EndNode, out throughEnd);
            JunctionArm FindMouth(EntityId node, out bool through)
            {
                var layout = Layout(network, node, forRendering);
                for (int i = 0; i < layout.Arms.Length; i++)
                {
                    var arm = layout.Arms[i];
                    if (arm.EdgeId != edge.Id) continue;
                    through = layout.Kind == JunctionKind.HighwayTaper || i == layout.ThroughArmA || i == layout.ThroughArmB;
                    return arm;
                }
                throw new InvalidOperationException("Edge missing from node adjacency.");
            }
        }

        public static JunctionGeometry Solve(RoadNetworkV2 network, EntityId nodeId, ContinuousHeightmap terrain = null)
            => Solve(network, nodeId, terrain, false);

        internal static JunctionGeometry SolveForRendering(RoadNetworkV2 network, EntityId nodeId,
            ContinuousHeightmap terrain = null, bool joinRibbons = true)
            => Solve(network, nodeId, terrain, true, joinRibbons);

        private static JunctionGeometry Solve(RoadNetworkV2 network, EntityId nodeId, ContinuousHeightmap terrain,
            bool forRendering, bool joinRibbons = false)
        {
            var geometry = Layout(network, nodeId, forRendering, joinRibbons);
            var arms = geometry.Arms;
            if (geometry.Kind == JunctionKind.HighwayTaper) return geometry;
            if (geometry.Kind == JunctionKind.Bend)
            {
                var bend = geometry.Bend;
                int segments = bend.Segments(arms[0].HalfWidth);
                geometry.Fillets = new FilletArc[2];
                for (int side = 0; side < 2; side++)
                {
                    int sign = side == 0 ? -1 : 1;
                    var road = new Vec3[segments + 1];
                    var outer = new Vec3[road.Length];
                    for (int i = 0; i <= segments; i++)
                    {
                        float fraction = (side == 0 ? i : segments - i) / (float)segments;
                        road[i] = bend.Point(fraction, sign * arms[0].RoadwayHalfWidth);
                        outer[i] = bend.Point(fraction, sign * arms[0].HalfWidth);
                    }
                    geometry.Fillets[side] = new FilletArc
                    {
                        ArmIndexA = side, ArmIndexB = 1 - side, RoadwayPoints = road, OuterPoints = outer
                    };
                }
                return geometry;
            }
            bool groundRampJunction = IsGroundRampJunction(arms);
            bool ground = terrain != null && Array.TrueForAll(arms, a => a.Elevation == RoadElevationMode.Ground);
            var center = geometry.Center;
            // Keep the node's road height: terrain under a graded junction sits below the surface and would tilt the plane.
            var normal = ground ? terrain.SampleNormal(center.X, center.Z) : Up;
            // Least squares through the node and trimmed centers. The terrain gradient supplies missing
            // information in the direction perpendicular to a straight or isolated road.
            double normalY = Math.Abs(normal.Y) > 1e-5f ? normal.Y : 1.0;
            double xx = .001, xz = 0, zz = .001, xy = -xx * normal.X / normalY, zy = -zz * normal.Z / normalY;
            foreach (var arm in arms)
            {
                // A zero-trim mouth is centered on the node and contributes its grade directly.
                var d = arm.TrimDistance == 0 ? arm.OutwardTangent : arm.CenterAtTrim - geometry.Center;
                double x = d.X, z = d.Z;
                xx += x * x; xz += x * z; zz += z * z;
                xy += x * d.Y; zy += z * d.Y;
            }
            double det = xx * zz - xz * xz;
            geometry.PlaneNormal = Math.Abs(det) > 1e-12
                ? new Vec3((float)((xz * zy - zz * xy) / det), 1, (float)((xz * xy - xx * zy) / det)).Normalized
                : Up;
            if (arms.Length == 0 || geometry.Kind == JunctionKind.StraightThrough) return geometry;
            if (geometry.ThroughArmA >= 0)
            {
                BuildRampTerminal(geometry, joinRibbons);
                return geometry;
            }
            if (arms.Length == 1)
            {
                var a = arms[0];
                if (a.SidewalkWidth > 0 && a.Elevation != RoadElevationMode.Bridge)
                {
                    geometry.RoadwayPolygon = Cap(a, a.RoadwayHalfWidth);
                    geometry.OuterPolygon = Cap(a, a.HalfWidth);
                }
                else return geometry;
            }
            else
            {
                var road = new List<Vec3>();
                var outer = new List<Vec3>();
                var walks = new List<CrosswalkSpec>();
                geometry.Fillets = new FilletArc[arms.Length];
                bool intersection = geometry.Kind == JunctionKind.Intersection;
                Vec2 ringCenter = default;
                if (intersection)
                    foreach (var arm in arms)
                    {
                        if (!network.TryGetEdge(arm.EdgeId, out var edge) ||
                            !TryGetRoundaboutCenter(network, edge, out ringCenter)) continue;
                        geometry.Roundabout = true;
                        break;
                    }
                Bounds2D? roadBounds = groundRampJunction ? MouthBounds(arms, false) : (Bounds2D?)null;
                Bounds2D? outerBounds = groundRampJunction ? MouthBounds(arms, true) : (Bounds2D?)null;
                int stopCount = 0;
                if (intersection) geometry.StopLines = new StopLineSpec[arms.Length];
                for (int i = 0; i < arms.Length; i++)
                {
                    int j = (i + 1) % arms.Length;
                    var a = arms[i]; var b = arms[j];
                    Vec3[] roadArc = null, outerArc = null;
                    bool roundaboutCorner = intersection &&
                        TryRoundaboutInnerCorner(network, a, b, out roadArc, out outerArc);
                    bool roundCorner = intersection && !groundRampJunction || a.InsideFilletRadius > 0;
                    if (!roundaboutCorner && (!roundCorner || !TryRoundCorner(a, b, out roadArc, out outerArc)))
                    {
                        if (intersection && !groundRampJunction)
                            PairedFillet(geometry, a, b, out roadArc, out outerArc);
                        else
                        {
                            roadArc = Fillet(geometry, a, b, a.RightRoadwayEdge, b.LeftRoadwayEdge, roadBounds);
                            outerArc = Fillet(geometry, a, b, a.RightOuterEdge, b.LeftOuterEdge, outerBounds);
                        }
                    }
                    var arc = new FilletArc
                    {
                        ArmIndexA = i, ArmIndexB = j, RoadwayPoints = roadArc, OuterPoints = outerArc
                    };
                    geometry.Fillets[i] = arc;
                    Append(road, arc.RoadwayPoints);
                    Append(outer, arc.OuterPoints);
                    if (geometry.Roundabout && network.TryGetEdge(a.EdgeId, out var ringEdge) &&
                        TryRoundaboutArcCenter(ringEdge, out var armCenter) && SameRoundaboutCenter(ringCenter, armCenter))
                        continue;
                    if (intersection && TryStopLine(network, a, geometry.Roundabout, out var stop))
                        geometry.StopLines[stopCount++] = stop;
                    bool dividedTransition = a.MedianSetback > 0 && a.Elevation == RoadElevationMode.Ground &&
                        b.Elevation == RoadElevationMode.Ground;
                    if ((intersection || dividedTransition) && TryCrosswalk(network, a, dividedTransition, out var cross))
                        walks.Add(cross);
                }
                if (intersection && stopCount < geometry.StopLines.Length) Array.Resize(ref geometry.StopLines, stopCount);
                geometry.Crosswalks = walks.ToArray();
                geometry.RoadwayPolygon = road.ToArray();
                geometry.OuterPolygon = outer.ToArray();
                if (forRendering && intersection && TryApplyRoundaboutShoulders(network, geometry)) return geometry;
            }
            if (!TryMeshTriangles(geometry.RoadwayPolygon, out geometry.RoadwayTriangles) ||
                !TryMeshTriangles(geometry.OuterPolygon, out geometry.OuterTriangles))
            {
                if (arms.Length >= 2)
                {
                    geometry.Fillets = Array.Empty<FilletArc>();
                    geometry.RoadwayPolygon = ConvexMouths(arms, false);
                    geometry.OuterPolygon = ConvexMouths(arms, true);
                }
                if (!TryMeshTriangles(geometry.RoadwayPolygon, out geometry.RoadwayTriangles))
                    geometry.RoadwayTriangles = FallbackFanTriangles(geometry.RoadwayPolygon);
                if (!TryMeshTriangles(geometry.OuterPolygon, out geometry.OuterTriangles))
                    geometry.OuterTriangles = FallbackFanTriangles(geometry.OuterPolygon);
            }
            return geometry;
        }

        private static bool TryStopLine(RoadNetworkV2 network, in JunctionArm arm, bool roundabout, out StopLineSpec stop)
        {
            stop = new StopLineSpec
            {
                EdgeId = arm.EdgeId, Left = arm.LeftRoadwayEdge, Right = arm.RightRoadwayEdge,
                OutwardTangent = arm.OutwardTangent, DistanceFromNode = arm.TrimDistance
            };
            if (!network.TryGetEdge(arm.EdgeId, out var edge)) return false;
            var stopFlag = arm.IsStartOfEdge ? RoadEditFlags.StopSignStart : RoadEditFlags.StopSignEnd;
            bool stopSign = (edge.EditFlags & stopFlag) != 0;
            stop.IsYield = !stopSign && (roundabout || (arm.IsStartOfEdge ? edge.HasYieldStart : edge.HasYieldEnd));
            if (!stop.IsYield && !roundabout) return true;

            // In the outward frame, incoming traffic occupies the left side of a two-way road.
            // Read the actual lane bounds so medians and parking shoulders stay free of paint.
            float left = float.PositiveInfinity, right = float.NegativeInfinity;
            foreach (var lane in RoadProfile.Get(edge).Lanes)
            {
                if ((lane.AllowedAgents & RoadLaneAgents.AllVehicles) == 0 ||
                    (lane.Forward != edge.RunsInReverse) == arm.IsStartOfEdge) continue;
                float offset = arm.IsStartOfEdge ? lane.LateralOffset : -lane.LateralOffset;
                left = MathF.Min(left, offset - lane.Width * .5f);
                right = MathF.Max(right, offset + lane.Width * .5f);
            }
            if (left >= right) return false;
            var across = (arm.RightRoadwayEdge - arm.LeftRoadwayEdge).Normalized;
            stop.Left = arm.CenterAtTrim + across * left;
            stop.Right = arm.CenterAtTrim + across * right;
            return true;
        }

        private static bool TryCrosswalk(RoadNetworkV2 network, JunctionArm arm, bool dividedTransition, out CrosswalkSpec walk)
        {
            walk = default;
            if (arm.SidewalkWidth <= 0 || !network.TryGetEdge(arm.EdgeId, out var edge)) return false;
            if (dividedTransition && edge.Length * (1f - SharedTrimLimit) < arm.TrimDistance + arm.MedianSetback) return false;

            var noCrosswalk = arm.IsStartOfEdge ? RoadEditFlags.NoCrosswalkStart : RoadEditFlags.NoCrosswalkEnd;
            var overpass = arm.IsStartOfEdge ? RoadEditFlags.PedestrianOverpassStart : RoadEditFlags.PedestrianOverpassEnd;
            bool builtIn = (edge.EditFlags & overpass) != 0;
            if (!builtIn && (edge.EditFlags & noCrosswalk) != 0) return false;

            var setback = arm.OutwardTangent * CrosswalkSetback;
            var center = arm.CenterAtTrim + setback;
            walk = new CrosswalkSpec
            {
                EdgeId = arm.EdgeId, Center = center, Left = arm.LeftRoadwayEdge + setback,
                Right = arm.RightRoadwayEdge + setback, OutwardTangent = arm.OutwardTangent, Width = CrosswalkWidth,
                IsOverpass = builtIn || (arm.Elevation == RoadElevationMode.Ground && HasElevatedPedestrianOverpassNear(network, center)),
                HasBuiltInBridge = builtIn
            };
            return true;
        }

        private static void BuildRampTerminal(JunctionGeometry geometry, bool roundCurbs)
        {
            var arms = geometry.Arms;
            var road = new List<Vec3>(3 * arms.Length);
            var outer = new List<Vec3>(3 * arms.Length);
            var stops = new List<StopLineSpec>(2);
            var roadBounds = MouthBounds(arms, false).Expand(.001f);
            var outerBounds = MouthBounds(arms, true).Expand(.001f);
            geometry.Fillets = new FilletArc[arms.Length];
            for (int i = 0; i < arms.Length; i++)
            {
                int j = (i + 1) % arms.Length;
                var a = arms[i]; var b = arms[j];
                Vec3[] roadCorner;
                var outerCorner = RampTerminalCorner(a, b, a.RightOuterEdge, b.LeftOuterEdge, outerBounds, roundCurbs, out bool sidewalkOverrunsMouth);
                if (sidewalkOverrunsMouth && !roundCurbs)
                {
                    // Grading keeps the original bevel so a cosmetic change cannot alter costs.
                    roadCorner = new[] { a.RightRoadwayEdge, a.RightOuterEdge, b.LeftOuterEdge, b.LeftRoadwayEdge };
                    outerCorner = new[] { a.RightOuterEdge, a.RightOuterEdge, b.LeftOuterEdge, b.LeftOuterEdge };
                }
                else if (sidewalkOverrunsMouth)
                {
                    // The shoulder intersection falls beyond the mouth. Round off the
                    // remaining sidewalk inside the bevel without narrowing the ramp.
                    var tip = a.SidewalkWidth > 0 ? a.RightOuterEdge : b.LeftOuterEdge;
                    roadCorner = RoundedCorner(a.RightRoadwayEdge, tip, b.LeftRoadwayEdge);
                    outerCorner = RoundedCorner(a.RightOuterEdge, tip, b.LeftOuterEdge);
                }
                else
                    roadCorner = RampTerminalCorner(a, b, a.RightRoadwayEdge, b.LeftRoadwayEdge, roadBounds, roundCurbs, out _);
                var arc = new FilletArc
                {
                    ArmIndexA = i, ArmIndexB = j, RoadwayPoints = roadCorner, OuterPoints = outerCorner
                };
                geometry.Fillets[i] = arc;
                Append(road, arc.RoadwayPoints);
                Append(outer, arc.OuterPoints);
                if (a.Kind == RoadKind.HighwayRamp && !a.IsStartOfEdge && RampStopClearsMain(geometry, a))
                    stops.Add(new StopLineSpec
                    {
                        EdgeId = a.EdgeId, Left = a.LeftRoadwayEdge, Right = a.RightRoadwayEdge,
                        OutwardTangent = a.OutwardTangent, DistanceFromNode = a.TrimDistance
                    });
            }
            geometry.StopLines = stops.ToArray();
            geometry.RoadwayPolygon = road.ToArray();
            geometry.OuterPolygon = outer.ToArray();
            if (TryMeshTriangles(geometry.RoadwayPolygon, out geometry.RoadwayTriangles) &&
                TryMeshTriangles(geometry.OuterPolygon, out geometry.OuterTriangles)) return;

            // Short or strongly curved arms can overlap at the mouth. Their capped
            // envelope still provides a surface when there is no room for a bevel.
            geometry.Fillets = Array.Empty<FilletArc>();
            geometry.RoadwayPolygon = ConvexMouths(arms, false);
            geometry.OuterPolygon = ConvexMouths(arms, true);
            if (!TryMeshTriangles(geometry.RoadwayPolygon, out geometry.RoadwayTriangles))
                geometry.RoadwayTriangles = FallbackFanTriangles(geometry.RoadwayPolygon);
            if (!TryMeshTriangles(geometry.OuterPolygon, out geometry.OuterTriangles))
                geometry.OuterTriangles = FallbackFanTriangles(geometry.OuterPolygon);
        }

        private static bool RampStopClearsMain(JunctionGeometry geometry, JunctionArm ramp)
        {
            var a = geometry.Arms[geometry.ThroughArmA];
            var b = geometry.Arms[geometry.ThroughArmB];
            var origin = RoadIntersectionMath.XZ(a.CenterAtTrim);
            var axis = (RoadIntersectionMath.XZ(b.CenterAtTrim) - origin).Normalized;
            // A shallow merge can still share the outside lane at the trimmed mouth.
            // Keep a stop bar only where its full width fits on the separate ramp.
            float left = Offset(ramp.LeftRoadwayEdge), right = Offset(ramp.RightRoadwayEdge);
            return Math.Min(left, right) >= a.RoadwayHalfWidth || Math.Max(left, right) <= -a.RoadwayHalfWidth;

            float Offset(Vec3 point) => Vec2.Cross(axis,
                RoadIntersectionMath.XZ(point + ramp.OutwardTangent * VehicleSimulationV2.StopLineNear) - origin);
        }

        private static Vec3[] RampTerminalCorner(JunctionArm a, JunctionArm b, Vec3 start, Vec3 end, Bounds2D bounds,
            bool roundCurbs, out bool sidewalkOverrunsMouth)
        {
            var d = RoadIntersectionMath.XZ(a.OutwardTangent);
            var e = RoadIntersectionMath.XZ(b.OutwardTangent);
            var delta = RoadIntersectionMath.XZ(end - start);
            float cross = Vec2.Cross(d, e);
            var corner = Vec3.Lerp(start, end, .5f);
            sidewalkOverrunsMouth = false;
            if (Math.Abs(cross) > .001f)
            {
                float da = Vec2.Cross(delta, e) / cross, db = Vec2.Cross(delta, d) / cross;
                sidewalkOverrunsMouth = (a.SidewalkWidth > 0 && b.Kind == RoadKind.HighwayRamp && da > .02f && db < -.02f) ||
                    (b.SidewalkWidth > 0 && a.Kind == RoadKind.HighwayRamp && db > .02f && da < -.02f);
                var first = start + a.OutwardTangent * da;
                var second = end + b.OutwardTangent * db;
                // Beyond a capped mouth, bevel directly between the two edges. When
                // the shoulder intersection fits inside the mouths, keep its corner.
                if (da < -.02f && db < -.02f && bounds.Contains(RoadIntersectionMath.XZ(first)))
                    corner = a.Kind != RoadKind.HighwayRamp ? first : b.Kind != RoadKind.HighwayRamp ? second : Vec3.Lerp(first, second, .5f);
            }
            return roundCurbs ? RoundedCorner(start, corner, end) : new[] { start, corner, end };
        }

        private static Vec3[] RoundedCorner(Vec3 start, Vec3 corner, Vec3 end)
        {
            var points = new Vec3[7];
            for (int i = 0; i < points.Length; i++)
            {
                float t = i / 6f;
                points[i] = Vec3.Lerp(Vec3.Lerp(start, corner, t), Vec3.Lerp(corner, end, t), t);
            }
            return points;
        }

        private static bool TryFindRampTerminal(JunctionArm[] arms, out int first, out int second)
        {
            first = second = -1;
            if (arms.Length < 3 || arms.Length > 4) return false;
            for (int i = 0; i < arms.Length; i++)
            {
                var arm = arms[i];
                if (arm.Kind == RoadKind.HighwayRamp)
                {
                    if (arm.Elevation == RoadElevationMode.Tunnel) return false;
                    continue;
                }
                if (arm.Elevation != RoadElevationMode.Ground || RoadBuilderV2.IsHighwayKind(arm.Kind) ||
                    arm.Kind == RoadKind.Pedestrian) return false;
                if (first < 0) first = i;
                else if (second < 0 && arm.Kind == arms[first].Kind) second = i;
                else return false;
            }
            if (second < 0) return false;
            if (arms[first].Kind == RoadKind.OneWay && arms[first].OneWayOutOfNode == arms[second].OneWayOutOfNode) return false;
            return MathF.Cos(arms[first].Azimuth - arms[second].Azimuth) < -MathF.Cos(5 * MathF.PI / 180);
        }

        private static bool IsGroundRampJunction(JunctionArm[] arms)
        {
            if (arms.Length < 3) return false;
            bool groundStreet = false, groundAvenue = false, groundRamp = false, deckRamp = false;
            foreach (var arm in arms)
            {
                groundStreet |= arm.Elevation == RoadElevationMode.Ground && !RoadBuilderV2.IsHighwayKind(arm.Kind);
                groundAvenue |= arm.Kind == RoadKind.Avenue && arm.Elevation == RoadElevationMode.Ground;
                groundRamp |= arm.Kind == RoadKind.HighwayRamp && arm.Elevation == RoadElevationMode.Ground;
                deckRamp |= arm.Kind == RoadKind.HighwayRamp && arm.Elevation is (RoadElevationMode.Elevated or RoadElevationMode.Bridge);
            }
            return (groundStreet && (deckRamp || groundRamp && HasNewRamp(arms))) || (groundAvenue && groundRamp);
        }

        private static bool HasNewRamp(JunctionArm[] arms) => Array.Exists(arms, a => a.HighwayTaper);

        private static Bounds2D MouthBounds(JunctionArm[] arms, bool outer)
        {
            var first = RoadIntersectionMath.XZ(outer ? arms[0].LeftOuterEdge : arms[0].LeftRoadwayEdge);
            var bounds = new Bounds2D(first.X, first.Z, first.X, first.Z);
            foreach (var arm in arms)
                bounds = bounds.Encapsulate(RoadIntersectionMath.XZ(outer ? arm.LeftOuterEdge : arm.LeftRoadwayEdge))
                    .Encapsulate(RoadIntersectionMath.XZ(outer ? arm.RightOuterEdge : arm.RightRoadwayEdge));
            return bounds;
        }

        private static Vec3[] ConvexMouths(JunctionArm[] arms, bool outer)
        {
            var points = new Vec3[arms.Length * 2];
            for (int i = 0; i < arms.Length; i++)
            {
                points[2*i] = outer ? arms[i].LeftOuterEdge : arms[i].LeftRoadwayEdge;
                points[2*i+1] = outer ? arms[i].RightOuterEdge : arms[i].RightRoadwayEdge;
            }
            Array.Sort(points, (a,b) => a.X == b.X ? a.Z.CompareTo(b.Z) : a.X.CompareTo(b.X));
            var hull = new List<Vec3>(points.Length + 1);
            for (int i = 0; i < points.Length; i++) Push(points[i], 0);
            int lower = hull.Count - 1;
            for (int i = points.Length - 2; i >= 0; i--) Push(points[i], lower);
            hull.RemoveAt(hull.Count - 1);
            return hull.ToArray();

            void Push(Vec3 p, int start)
            {
                while (hull.Count - start >= 2)
                {
                    var a = hull[hull.Count - 2]; var b = hull[hull.Count - 1];
                    if ((double)(b.X-a.X)*(p.Z-a.Z) - (double)(b.Z-a.Z)*(p.X-a.X) > .00002) break;
                    hull.RemoveAt(hull.Count - 1);
                }
                hull.Add(p);
            }
        }

        private static Vec3[] Cap(JunctionArm arm, float width)
        {
            var right = Vec3.Cross(Up, arm.OutwardTangent).Normalized;
            float horizLen = new Vec2(arm.OutwardTangent.X, arm.OutwardTangent.Z).Length;
            var forward = horizLen > 1e-5f ? arm.OutwardTangent / horizLen : new Vec3(0, 0, 1);
            var points = new Vec3[17];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = i * MathF.PI / 16;
                points[i] = arm.CenterAtTrim + (right * MathF.Cos(angle) - forward * MathF.Sin(angle)) * width;
            }
            points[16] = arm.CenterAtTrim - right * width;
            return points;
        }

        // Match adjacent arcs made by the roundabout tool, including rings already stored in saves.
        // The island's curb follows the two trimmed parts of those arcs rather than a generic T-junction fillet.
        private static bool TryRoundaboutInnerCorner(RoadNetworkV2 network, JunctionArm a, JunctionArm b,
            out Vec3[] road, out Vec3[] outer)
        {
            road = outer = null;
            if (a.Kind != RoadKind.OneWay || b.Kind != RoadKind.OneWay || a.IsStartOfEdge == b.IsStartOfEdge ||
                a.HalfWidth != b.HalfWidth || a.RoadwayHalfWidth != b.RoadwayHalfWidth ||
                !network.TryGetEdge(a.EdgeId, out var edgeA) || !network.TryGetEdge(b.EdgeId, out var edgeB) ||
                !TryRoundaboutArcCenter(edgeA, out var centerA) || !TryRoundaboutArcCenter(edgeB, out var centerB) ||
                Vec2.DistanceSq(centerA, centerB) > .08f * .08f ||
                Vec2.Dot(centerA - RoadIntersectionMath.XZ(a.CenterAtTrim), RoadIntersectionMath.XZ(a.RightOuterEdge - a.CenterAtTrim)) <= 0 ||
                Vec2.Dot(centerB - RoadIntersectionMath.XZ(b.CenterAtTrim), RoadIntersectionMath.XZ(b.LeftOuterEdge - b.CenterAtTrim)) <= 0)
                return false;

            const int samples = 12;
            road = new Vec3[2 * samples + 1];
            outer = new Vec3[road.Length];
            for (int i = 0; i <= 2 * samples; i++)
            {
                bool first = i <= samples;
                var arm = first ? a : b;
                var edge = first ? edgeA : edgeB;
                float fromNode = arm.TrimDistance * (first ? samples - i : i - samples) / samples;
                edge.Curve.SampleAtDistance(arm.IsStartOfEdge ? fromNode : edge.Length - fromNode,
                    out var point, out var tangent);
                var inward = Vec3.Cross(Up, tangent).Normalized * (first == arm.IsStartOfEdge ? 1 : -1);
                road[i] = point + inward * arm.RoadwayHalfWidth;
                outer[i] = point + inward * arm.HalfWidth;
            }
            return true;
        }

        private static bool CanExtendRoundaboutShoulder(RoadNetworkV2 network, JunctionArm[] arms,
            JunctionArm branch, in RoadEdge edge, out float share)
        {
            share = 0f;
            if (arms.Length != 3 || branch.Elevation != RoadElevationMode.Ground) return false;
            var first = default(JunctionArm);
            foreach (var arm in arms)
            {
                if (arm.EdgeId == branch.EdgeId) continue;
                if (arm.Kind != RoadKind.OneWay) return false;
                if (!first.EdgeId.IsValid) { first = arm; continue; }
                if (first.IsStartOfEdge == arm.IsStartOfEdge || !network.TryGetEdge(first.EdgeId, out var before) ||
                    !network.TryGetEdge(arm.EdgeId, out var after) || !TryRoundaboutArcCenter(before, out var centerA) ||
                    !TryRoundaboutArcCenter(after, out var centerB) || Vec2.DistanceSq(centerA, centerB) > .08f * .08f)
                    return false;
            }
            // A straight split has no trim at the next node. The renderer can use the short
            // approach almost to that split without changing the road graph or the island mouths.
            float alignment = ContinuationAlignment(network, edge, branch);
            if (alignment < .985f) return false;
            share = alignment > .997f ? 1f : 1f - SharedTrimLimit;
            return true;
        }

        private static bool HasStraightContinuation(RoadNetworkV2 network, in RoadEdge edge, in JunctionArm arm) =>
            ContinuationAlignment(network, edge, arm) > .997f;

        private static float ContinuationAlignment(RoadNetworkV2 network, in RoadEdge edge, in JunctionArm arm,
            bool allowElevationChange = false)
        {
            var end = arm.IsStartOfEdge ? edge.EndNode : edge.StartNode;
            var connected = network.ConnectedEdges(end);
            if (connected.Count != 2 ||
                !network.TryGetEdge(connected[0] == edge.Id ? connected[1] : connected[0], out var continuation) ||
                continuation.Kind != edge.Kind || (!allowElevationChange && continuation.Elevation != edge.Elevation)) return -1f;
            var profile = RoadProfile.Get(continuation);
            if (profile.HalfWidth != arm.HalfWidth || profile.RoadwayHalfWidth != arm.RoadwayHalfWidth) return -1f;
            var incoming = edge.Curve.Tangent(arm.IsStartOfEdge ? 1 : 0) * (arm.IsStartOfEdge ? 1 : -1);
            bool start = continuation.StartNode == end;
            var outgoing = continuation.Curve.Tangent(start ? 0 : 1) * (start ? 1 : -1);
            return allowElevationChange
                ? Vec2.Dot(RoadIntersectionMath.XZ(incoming).Normalized, RoadIntersectionMath.XZ(outgoing).Normalized)
                : Vec3.Dot(incoming, outgoing);
        }

        private static bool TryApplyRoundaboutShoulders(RoadNetworkV2 network, JunctionGeometry geometry)
        {
            if (!geometry.Roundabout) return false;
            return TryApplyRoundaboutShoulders(network, geometry, 1f) ||
                TryApplyRoundaboutShoulders(network, geometry, .65f) ||
                TryApplyRoundaboutShoulders(network, geometry, .35f);
        }

        private static bool TryApplyRoundaboutShoulders(RoadNetworkV2 network, JunctionGeometry geometry, float blendScale)
        {
            FilletArc[] shoulders = null;
            var arms = geometry.Arms;
            int ringBranchCorners = 0, fitted = 0;
            bool IsRing(int arm) => network.TryGetEdge(arms[arm].EdgeId, out var edge) &&
                TryGetRoundaboutCenter(network, edge, out _);
            for (int i = 0; i < geometry.Fillets.Length; i++)
            {
                var arc = geometry.Fillets[i];
                if (IsRing(arc.ArmIndexA) != IsRing(arc.ArmIndexB)) ringBranchCorners++;
                if (!TryRoundaboutOuterCorner(network, arms, arms[arc.ArmIndexA], arms[arc.ArmIndexB],
                    blendScale, out var roadway, out var curb)) continue;
                fitted++;
                shoulders ??= (FilletArc[])geometry.Fillets.Clone();
                shoulders[i].RoadwayPoints = roadway;
                shoulders[i].OuterPoints = curb;
                shoulders[i].RoundaboutShoulder = true;
            }
            if (shoulders == null || fitted != ringBranchCorners) return false;

            var road = new List<Vec3>();
            var outer = new List<Vec3>();
            foreach (var arc in shoulders)
            {
                Append(road, arc.RoadwayPoints);
                Append(outer, arc.OuterPoints);
            }
            var roadPolygon = road.ToArray();
            var outerPolygon = outer.ToArray();
            // A very skewed approach can leave no room for this shoulder. Preserve the original
            // junction surface, including the island curb, if the resulting outline crosses itself.
            if (!TryMeshTriangles(roadPolygon, out var roadTriangles) || !TryMeshTriangles(outerPolygon, out var outerTriangles))
                return false;
            geometry.Fillets = shoulders;
            geometry.RoadwayPolygon = roadPolygon;
            geometry.OuterPolygon = outerPolygon;
            geometry.RoadwayTriangles = roadTriangles;
            geometry.OuterTriangles = outerTriangles;
            return true;
        }

        private static bool TryRoundaboutOuterCorner(RoadNetworkV2 network, JunctionArm[] arms, JunctionArm a, JunctionArm b,
            float blendScale, out Vec3[] road, out Vec3[] outer)
        {
            if (TryShoulder(a, b, true, out road, out outer)) return true;
            return TryShoulder(b, a, false, out road, out outer);

            bool TryShoulder(JunctionArm ring, JunctionArm branch, bool ringFirst, out Vec3[] roadPoints, out Vec3[] outerPoints)
            {
                roadPoints = outerPoints = null;
                if (!TryCenter(ring, out var center)) return false;
                foreach (var other in arms)
                {
                    if (other.EdgeId == ring.EdgeId || other.EdgeId == branch.EdgeId ||
                        other.IsStartOfEdge == ring.IsStartOfEdge || !TryCenter(other, out var otherCenter) ||
                        Vec2.DistanceSq(center, otherCenter) > .08f * .08f) continue;

                    float curbBlendRadius = blendScale;
                    float asphaltBlendRadius = curbBlendRadius + Math.Min(ring.SidewalkWidth, branch.SidewalkWidth);
                    if (!TryRoundaboutShoulder(center, ring, branch, ringFirst, asphaltBlendRadius, blendScale, false, false,
                            out roadPoints, out bool roadTransition) ||
                        !TryRoundaboutShoulder(center, ring, branch, ringFirst, curbBlendRadius, blendScale, true, false,
                            out outerPoints, out bool outerTransition)) return false;
                    if (roadTransition == outerTransition) return true;
                    // The renderer joins samples across the pavement and curb one by one.
                    return TryRoundaboutShoulder(center, ring, branch, ringFirst, asphaltBlendRadius, blendScale, false, true,
                               out roadPoints, out _) &&
                           TryRoundaboutShoulder(center, ring, branch, ringFirst, curbBlendRadius, blendScale, true, true,
                               out outerPoints, out _);
                }
                return false;
            }

            bool TryCenter(JunctionArm arm, out Vec2 center)
            {
                center = default;
                return arm.Kind == RoadKind.OneWay && network.TryGetEdge(arm.EdgeId, out var edge) &&
                    TryRoundaboutArcCenter(edge, out center);
            }
        }

        // Follow the circle up to the common tangent with a small blend arc, then follow the approach.
        // Solve this independently for both sides of the sidewalk so the asphalt and curb share the seam.
        private static bool TryRoundaboutShoulder(Vec2 center, JunctionArm ring, JunctionArm branch, bool ringFirst,
            float blendRadius, float blendScale, bool curb, bool forceTransition, out Vec3[] points, out bool usedTransition)
        {
            points = null;
            usedTransition = true;
            var ringMouth = curb ? (ringFirst ? ring.RightOuterEdge : ring.LeftOuterEdge)
                : (ringFirst ? ring.RightRoadwayEdge : ring.LeftRoadwayEdge);
            var branchMouth = curb ? (ringFirst ? branch.LeftOuterEdge : branch.RightOuterEdge)
                : (ringFirst ? branch.LeftRoadwayEdge : branch.RightRoadwayEdge);
            var radial = RoadIntersectionMath.XZ(ringMouth) - center;
            var ringToCenter = center - RoadIntersectionMath.XZ(ring.CenterAtTrim);
            if (Vec2.Dot(ringToCenter, RoadIntersectionMath.XZ(ringMouth - ring.CenterAtTrim)) >= 0) return false;
            float radius = radial.Length;
            var along = RoadIntersectionMath.XZ(branch.OutwardTangent).Normalized;
            var across = RoadIntersectionMath.XZ(branchMouth - branch.CenterAtTrim).Normalized;
            var end = RoadIntersectionMath.XZ(branchMouth);
            bool constrained = branch.RoundaboutBranchReach > 0f;
            if (forceTransition) return Transition(out points);
            float branchOffset = Vec2.Dot(end - center, across);
            if (radius > branchOffset)
            {
                // Tight circles or short approaches can fit a smaller blend. Keep a short
                // section of the original circle and a straight tail at both joins.
                var direction = radial / radius;
                float side = MathF.Sign(Vec2.Dot(direction.PerpLeft, RoadIntersectionMath.XZ(ring.OutwardTangent)));
                const float leadAngle = .011f;
                float reach = Vec2.Dot(direction * MathF.Cos(leadAngle) - direction.PerpLeft * (side * MathF.Sin(leadAngle)), across);
                float tailReach = Vec2.Dot(end - center, along) - .011f;
                if (reach < .999f) blendRadius = Math.Min(blendRadius, (radius * reach - branchOffset) / (1f - reach));
                if (tailReach > 0f) blendRadius = Math.Min(blendRadius,
                    (tailReach * tailReach - radius * radius + branchOffset * branchOffset) / (2f * (radius - branchOffset)));
                if (blendRadius < .2f) return Transition(out points);
            }
            // The center of the blend is at distance R+r from the ring center and r from the branch edge.
            float offset = branchOffset + blendRadius;
            float reachSq = (radius + blendRadius) * (radius + blendRadius) - offset * offset;
            if (reachSq <= 0) return Transition(out points);
            var blendCenter = center + across * offset + along * MathF.Sqrt(reachSq);
            var branchTouch = blendCenter - across * blendRadius;
            float tail = Vec2.Dot(end - branchTouch, along);
            if (tail <= .01f) return Transition(out points);
            var ringTouch = center + (blendCenter - center).Normalized * radius;
            float ringSweep = Angle(radial, ringTouch - center);
            // A nearly zero arc leaves a cluster of sub-centimetre mesh ears at the seam.
            if (MathF.Abs(ringSweep) < (constrained ? .008f : .035f) ||
                ringSweep * Vec2.Dot(radial.PerpLeft, RoadIntersectionMath.XZ(ring.OutwardTangent)) >= 0)
                return Transition(out points);

            var blendStart = ringTouch - blendCenter;
            float blendSweep = Angle(blendStart, branchTouch - blendCenter);
            float branchTouchY = branchMouth.Y - tail * branch.OutwardTangent.Y /
                Math.Max(.001f, RoadIntersectionMath.XZ(branch.OutwardTangent).Length);
            // Keep matched curb/asphalt samples, but avoid sub-centimetre triangles
            // where a wide exit meets a compact ring almost at the mouth.
            int ringSteps = branch.HalfWidth >= 12f && ringToCenter.Length < RoadBuilderV2.RoundaboutMediumRadius - .1f ? 4 : 8;
            int blendSteps = constrained ? 14 : 8;
            points = new Vec3[ringSteps + blendSteps + 2];
            points[0] = ringMouth;
            points[points.Length - 1] = branchMouth;
            for (int i = 1; i <= ringSteps; i++)
                points[i] = CurvePoint(center, radial, ringSweep * i / ringSteps, ringMouth.Y);
            for (int i = 1; i <= blendSteps; i++)
            {
                float t = i / (float)blendSteps;
                points[ringSteps + i] = CurvePoint(blendCenter, blendStart, blendSweep * t,
                    ringMouth.Y + (branchTouchY - ringMouth.Y) * t);
            }
            if (!ringFirst) Array.Reverse(points);
            usedTransition = false;
            return true;

            bool Transition(out Vec3[] curve)
            {
                // The two tangent circles cannot always fit between adjacent mouths.
                // Keep the ring and road seams fixed, and bound the cubic by the approach
                // line (or by the ring seam if that seam already lies inside the line).
                curve = null;
                float side = MathF.Sign(Vec2.Dot(radial.PerpLeft, RoadIntersectionMath.XZ(ring.OutwardTangent)));
                if (radius <= .1f || side == 0 || along.LengthSq <= .01f) return false;
                float floor = Math.Min(0f, Vec2.Dot(RoadIntersectionMath.XZ(ringMouth) - end, across));
                float lead = -side * Math.Min(.075f, ring.TrimDistance / Math.Max(1f, ringToCenter.Length) * .18f);
                for (int i = 0; constrained && i < 10 && Offset(CurvePoint(center, radial, lead, ringMouth.Y)) < floor - .005f; i++)
                    lead *= .5f;
                var from = CurvePoint(center, radial, lead, ringMouth.Y);
                var tangent = (RoadIntersectionMath.XZ(from) - center).Normalized.PerpLeft * -side;
                float length = (branchMouth - from).Length;
                if (length <= .2f) return false;
                float tailLength = Math.Min(.4f, length * .08f);
                var to = branchMouth - branch.OutwardTangent * tailLength;
                float handle = length * (.08f + .22f * blendScale);
                float lateral = Vec2.Dot(tangent, across);
                float startHandle = constrained && lateral < -.0001f
                    ? Math.Min(handle, (Offset(from) - floor + .034f) / -lateral) : handle;
                var firstControl = new Vec3(tangent.X, 0, tangent.Z) * startHandle;
                var transition = new CubicBezier3D(from, from + firstControl,
                    to - branch.OutwardTangent * handle, to);
                float handleRatio = startHandle / handle;
                float spacing = .4f * MathF.Sqrt(handleRatio) + .6f * handleRatio;
                const int leadSteps = 4;
                int transitionSteps = constrained ? 36 : 8;
                curve = new Vec3[leadSteps + transitionSteps + 2];
                curve[0] = ringMouth;
                for (int i = 1; i <= leadSteps; i++) curve[i] = CurvePoint(center, radial, lead * i / leadSteps, ringMouth.Y);
                for (int i = 1; i <= transitionSteps; i++)
                {
                    // Concentrate samples near the ring when the first tangent has little room.
                    float t = i / (float)transitionSteps;
                    t *= spacing + (1f - spacing) * t * t;
                    if (!constrained)
                    {
                        curve[leadSteps + i] = transition.Evaluate(t);
                        continue;
                    }
                    float u = 1f - t;
                    curve[leadSteps + i] = from + (firstControl * (3f * u * u * t) +
                        (transition.P2 - from) * (3f * u * t * t) + (to - from) * (t * t * t));
                }
                curve[curve.Length - 1] = branchMouth;
                if (!ringFirst) Array.Reverse(curve);

                float Offset(Vec3 point) => Vec2.Dot(RoadIntersectionMath.XZ(point) - end, across);
                return true;
            }

            static float Angle(Vec2 from, Vec2 to) => MathF.Atan2(Vec2.Cross(from, to), Vec2.Dot(from, to));
            static Vec3 CurvePoint(Vec2 origin, Vec2 start, float angle, float y)
            {
                float sin = MathF.Sin(angle), cos = MathF.Cos(angle);
                return new Vec3(origin.X + start.X * cos - start.Z * sin, y, origin.Z + start.X * sin + start.Z * cos);
            }
        }

        internal static bool TryGetRoundaboutCenter(RoadNetworkV2 network, in RoadEdge edge, out Vec2 center)
        {
            if (!TryRoundaboutArcCenter(edge, out center)) return false;
            return HasMatchingArc(edge.StartNode, edge.Id, true, center) || HasMatchingArc(edge.EndNode, edge.Id, false, center);

            bool HasMatchingArc(EntityId node, EntityId id, bool start, Vec2 expectedCenter)
            {
                var adjacent = network.ConnectedEdges(node);
                for (int i = 0; i < adjacent.Count; i++)
                    if (adjacent[i] != id && network.TryGetEdge(adjacent[i], out var other) &&
                        (start ? other.EndNode == node : other.StartNode == node) &&
                        TryRoundaboutArcCenter(other, out var otherCenter) && SameRoundaboutCenter(expectedCenter, otherCenter))
                        return true;
                return false;
            }
        }

        private static bool SameRoundaboutCenter(Vec2 a, Vec2 b) => Vec2.DistanceSq(a, b) <= .08f * .08f;

        internal static bool TryRoundaboutArcCenter(in RoadEdge edge, out Vec2 center)
        {
            center = default;
            var curve = edge.Curve;
            if (edge.Kind != RoadKind.OneWay || edge.Elevation != RoadElevationMode.Ground || edge.RunsInReverse ||
                (edge.EditFlags & RoadEditFlags.NoCurbParking) == 0 ||
                MathF.Abs(curve.P0.Y - curve.P3.Y) > .002f) return false;
            var start = RoadIntersectionMath.XZ(curve.P0);
            var end = RoadIntersectionMath.XZ(curve.P3);
            var firstHandle = RoadIntersectionMath.XZ(curve.P1 - curve.P0);
            var lastHandle = RoadIntersectionMath.XZ(curve.P3 - curve.P2);
            var inward = firstHandle.Normalized.PerpLeft;
            var chord = end - start;
            float twiceProjection = 2 * Vec2.Dot(chord, inward);
            if (twiceProjection <= .001f) return false;
            float radius = chord.LengthSq / twiceProjection;
            if (radius < 9.95f || radius > 40.05f) return false;
            center = start + inward * radius;
            var endRadius = (end - center).Normalized;
            if (Vec2.Dot(endRadius.PerpLeft, lastHandle.Normalized) < .9999f) return false;
            var startRadius = inward * -1;
            float sweep = MathF.Atan2(Vec2.Cross(startRadius, endRadius), Vec2.Dot(startRadius, endRadius));
            if (sweep <= 0) sweep += 2 * MathF.PI;
            float expectedHandle = (4f / 3f) * MathF.Tan(sweep / 4) * radius;
            return MathF.Abs(firstHandle.Length - expectedHandle) <= .035f &&
                MathF.Abs(lastHandle.Length - expectedHandle) <= .035f;
        }

        private static float CurbRadius(in JunctionArm a, in JunctionArm b) =>
            Math.Clamp(Math.Min(a.RoadwayHalfWidth, b.RoadwayHalfWidth) * .85f, 3.5f, 6f);

        private static Vec3[] Fillet(JunctionGeometry geometry, JunctionArm a, JunctionArm b, Vec3 start, Vec3 end,
            Bounds2D? bounds)
        {
            bool widthStep = geometry.Kind == JunctionKind.Transition && MathF.Abs(a.HalfWidth - b.HalfWidth) > .01f;
            float chord = widthStep
                ? (a.CenterAtTrim - b.CenterAtTrim).Length : (end - start).Length;
            // Short handles stay within the setback margin even at acute, unequal-width corners.
            float handle = Math.Min(chord / 3, Math.Min(a.TrimDistance, b.TrimDistance) / 2);
            if (geometry.Kind == JunctionKind.Transition && !widthStep)
            {
                var inA = RoadIntersectionMath.XZ(a.OutwardTangent * -1f);
                var inB = RoadIntersectionMath.XZ(b.OutwardTangent * -1f);
                if (inA.LengthSq > 1e-8f) inA = inA.Normalized;
                if (inB.LengthSq > 1e-8f) inB = inB.Normalized;
                var chordXZ = RoadIntersectionMath.XZ(end - start);
                float projA = Vec2.Dot(chordXZ, inA);
                float projB = Vec2.Dot(chordXZ * -1f, inB);
                if (projA > .05f && projB > .05f)
                    handle = Math.Min(handle, Math.Min(projA, projB) * .45f);
            }
            if (bounds is Bounds2D box)
            {
                Limit(start, a.OutwardTangent);
                Limit(end, b.OutwardTangent);

                void Limit(Vec3 p, Vec3 outward)
                {
                    handle = Math.Min(handle, Reach(p.X, -outward.X, box.MinX, box.MaxX));
                    handle = Math.Min(handle, Reach(p.Z, -outward.Z, box.MinZ, box.MaxZ));
                }

                static float Reach(float point, float direction, float min, float max) =>
                    direction > 0 ? (max - point) / direction : direction < 0 ? (min - point) / direction : float.PositiveInfinity;
            }
            var p = start - a.OutwardTangent * handle;
            var q = end - b.OutwardTangent * handle;
            var samples = new Vec3[9];
            samples[0] = start; samples[8] = end;
            // Preserve both analytical tangents in the sampled polyline consumed by the renderer.
            samples[1] = Vec3.Lerp(start, p, .25f);
            samples[7] = Vec3.Lerp(end, q, .25f);
            for (int i = 2; i < 7; i++)
            {
                float t = (i - 1) / 6f, u = 1 - t;
                var point = Vec3.Lerp(Vec3.Lerp(Vec3.Lerp(samples[1], p, t), Vec3.Lerp(p, q, t), t),
                    Vec3.Lerp(Vec3.Lerp(p, q, t), Vec3.Lerp(q, samples[7], t), t), t);
                // Ease the interior onto the fitted plane, preserving the exact section
                // heights and endpoint derivatives of the cubic at both road seams.
                var delta = point - geometry.Center;
                float normalY = MathF.Abs(geometry.PlaneNormal.Y) > 1e-5f ? geometry.PlaneNormal.Y : 1f;
                float residual = Vec3.Dot(delta, geometry.PlaneNormal) / normalY;
                samples[i] = new Vec3(point.X, point.Y - residual * (16 * t * t * u * u), point.Z);
            }
            return samples;
        }

        internal static void PairedFillet(JunctionGeometry geometry, in JunctionArm a, in JunctionArm b,
            out Vec3[] road, out Vec3[] curb)
        {
            float angle = b.Azimuth - a.Azimuth;
            if (angle < 0) angle += 2 * MathF.PI;
            // Offset toward the outside of the turn so a narrow inner radius cannot fold the offset back over itself.
            bool innerIsCurb = angle <= MathF.PI;
            var inner = innerIsCurb ? Fillet(geometry, a, b, a.RightOuterEdge, b.LeftOuterEdge, null) :
                Fillet(geometry, a, b, a.RightRoadwayEdge, b.LeftRoadwayEdge, null);
            var outer = new Vec3[inner.Length];
            int last = inner.Length - 1;
            outer[0] = innerIsCurb ? a.RightRoadwayEdge : a.RightOuterEdge;
            outer[last] = innerIsCurb ? b.LeftRoadwayEdge : b.LeftOuterEdge;
            var normal = RoadIntersectionMath.XZ(a.RightOuterEdge - a.RightRoadwayEdge).Normalized;
            if (normal.LengthSq == 0f)
                normal = RoadIntersectionMath.XZ(a.OutwardTangent * -1f).Normalized.PerpLeft;
            if (normal.LengthSq == 0f)
                normal = RoadIntersectionMath.XZ(b.OutwardTangent).Normalized.PerpLeft;
            if (normal.LengthSq == 0f) normal = new Vec2(1f, 0f);
            for (int i = 1; i < last; i++)
            {
                var tangent = RoadIntersectionMath.XZ(i == 1 ? a.OutwardTangent * -1f :
                    i == last - 1 ? b.OutwardTangent : inner[i + 1] - inner[i - 1]);
                if (tangent.LengthSq > 1e-8f) normal = tangent.Normalized.PerpLeft;
                float t = (i - 1) / (float)(last - 2);
                float width = a.SidewalkWidth + (b.SidewalkWidth - a.SidewalkWidth) * t * t * (3f - 2f * t);
                var offset = normal * (innerIsCurb ? -width : width);
                outer[i] = inner[i] + new Vec3(offset.X, 0f, offset.Z);
            }
            road = innerIsCurb ? outer : inner;
            curb = innerIsCurb ? inner : outer;
        }

        private static bool TryRoundCorner(in JunctionArm a, in JunctionArm b, out Vec3[] road, out Vec3[] curb)
        {
            road = curb = null;
            if (a.SidewalkWidth <= 0 || b.SidewalkWidth <= 0) return false;
            var start = a.RightRoadwayEdge;
            var end = b.LeftRoadwayEdge;
            var directionA = RoadIntersectionMath.XZ(a.OutwardTangent).Normalized;
            var directionB = RoadIntersectionMath.XZ(b.OutwardTangent).Normalized;
            float cross = Vec2.Cross(directionB, directionA);
            if (cross < .01f) return false;
            float cosine = Math.Clamp(Vec2.Dot(directionA, directionB), -1f, 1f);
            var delta = RoadIntersectionMath.XZ(end - start);
            float availableA = Vec2.Cross(delta, directionB) / cross;
            float availableB = Vec2.Cross(delta, directionA) / cross;
            if (availableA <= 0 || availableB <= 0) return false;
            float cotangent = (1f + cosine) / cross;
            float preferredRadius = a.InsideFilletRadius > 0 ? a.InsideFilletRadius : CurbRadius(a, b);
            float offset = Math.Min(preferredRadius * cotangent, Math.Min(availableA, availableB) * CornerReachFraction);
            float radius = offset / cotangent;
            // A shorter arc would make the inner offset fold back on itself.
            if (offset < .15f || radius <= Math.Max(a.SidewalkWidth, b.SidewalkWidth) + .1f) return false;
            var tangentA = start - a.OutwardTangent * ((availableA - offset) / RoadIntersectionMath.XZ(a.OutwardTangent).Length);
            var tangentB = end - b.OutwardTangent * ((availableB - offset) / RoadIntersectionMath.XZ(b.OutwardTangent).Length);
            var center = RoadIntersectionMath.XZ(tangentA) + directionA.PerpRight * radius;
            float sweep = MathF.PI - MathF.Acos(cosine);
            int segments = a.InsideFilletRadius > 0 ? Math.Clamp((int)MathF.Ceiling(radius * sweep / 1.2f), 12, 32) : 6;
            int last = segments + 2;
            road = new Vec3[last + 1];
            curb = new Vec3[road.Length];
            road[0] = start;
            road[last] = end;
            curb[0] = a.RightOuterEdge;
            curb[last] = b.LeftOuterEdge;
            var radial = directionA.PerpLeft;
            for (int i = 1; i < last; i++)
            {
                float fraction = (i - 1) / (float)segments;
                float angle = sweep * fraction;
                var direction = radial * MathF.Cos(angle) + radial.PerpLeft * MathF.Sin(angle);
                var point = center + direction * radius;
                float height = tangentA.Y + (tangentB.Y - tangentA.Y) * fraction;
                // Smooth the change in sidewalk width while keeping the radial offset and both mouth tangents.
                float width = a.SidewalkWidth + (b.SidewalkWidth - a.SidewalkWidth) *
                    (fraction * fraction * (3f - 2f * fraction));
                var edge = center + direction * (radius - width);
                road[i] = i == 1 ? tangentA : i == last - 1 ? tangentB : new Vec3(point.X, height, point.Z);
                curb[i] = new Vec3(edge.X, height, edge.Z);
            }
            return true;
        }

        private static void Append(List<Vec3> polygon, Vec3[] arc)
        {
            foreach (var point in arc)
                if (polygon.Count == 0 || Vec3.DistanceSq(point, polygon[polygon.Count - 1]) >= 1e-8f)
                    polygon.Add(point);
        }

        private static int[] FallbackFanTriangles(Vec3[] polygon)
        {
            if (polygon == null || polygon.Length < 3) return Array.Empty<int>();
            var tris = new List<int>((polygon.Length - 2) * 3);
            var a = new Vec2(polygon[0].Z, polygon[0].X);
            if (!float.IsFinite(a.X) || !float.IsFinite(a.Z)) return Array.Empty<int>();
            for (int i = 1; i + 1 < polygon.Length; i++)
            {
                var b = new Vec2(polygon[i].Z, polygon[i].X);
                var c = new Vec2(polygon[i + 1].Z, polygon[i + 1].X);
                if (!float.IsFinite(b.X) || !float.IsFinite(b.Z) || !float.IsFinite(c.X) || !float.IsFinite(c.Z)) continue;
                double turn = Turn(a, b, c);
                if (Math.Abs(turn) <= 1e-7) continue;
                if (turn > 0) { tris.Add(0); tris.Add(i); tris.Add(i + 1); }
                else { tris.Add(0); tris.Add(i + 1); tris.Add(i); }
            }
            return tris.ToArray();
        }

        private static bool TryMeshTriangles(Vec3[] polygon, out int[] indices)
        {
            // Project onto ZX: positive signed area corresponds to an upward 3D normal.
            var flat = new Vec2[polygon.Length];
            for (int i = 0; i < flat.Length; i++) flat[i] = new Vec2(polygon[i].Z, polygon[i].X);
            var triangles = new List<int>();
            bool valid = TriangulatePolygon(flat, triangles);
            indices = valid ? triangles.ToArray() : Array.Empty<int>();
            return valid;
        }

        private static double Turn(Vec2 a, Vec2 b, Vec2 c) =>
            ((double)b.X - a.X) * ((double)c.Z - a.Z) - ((double)b.Z - a.Z) * ((double)c.X - a.X);

        public static bool TriangulatePolygon(ReadOnlySpan<Vec2> polygon, List<int> outIndices)
        {
            outIndices.Clear();
            int count = polygon.Length;
            if (count < 3) return false;
            for (int i = 0; i < count; i++)
                if (!float.IsFinite(polygon[i].X) || !float.IsFinite(polygon[i].Z)) return false;
            double area = 0;
            for (int i = 0; i < count; i++)
            {
                int next = (i + 1) % count;
                area += Turn(polygon[0], polygon[i], polygon[next]);
                for (int j = i + 2; j < count; j++)
                {
                    int end = (j + 1) % count;
                    if (end != i && Geometry2D.SegmentsIntersect(polygon[i], polygon[next], polygon[j], polygon[end],
                        out _, out _, out _)) return false;
                }
            }
            var ring = new List<int>(count);
            for (int i = 0; i < count; i++) ring.Add(area > 0 ? i : count - 1 - i);
            double remaining = Math.Abs(area);
            const double minimumTurn = 2e-5;
            while (ring.Count >= 3)
            {
                int ear = -1;
                double bestQuality = 0;
                for (int i = 0; i < ring.Count; i++)
                {
                    int a = ring[(i + ring.Count - 1) % ring.Count], b = ring[i], c = ring[(i + 1) % ring.Count];
                    double turn = Turn(polygon[a], polygon[b], polygon[c]);
                    // Keep a non-degenerate ear available for every remaining triangle, even
                    // when a complete straight fillet consists of collinear samples.
                    if (turn <= minimumTurn || (ring.Count > 3 && remaining - turn <= minimumTurn * (ring.Count - 3))) continue;
                    bool contains = false;
                    foreach (int k in ring)
                    {
                        if (k == a || k == b || k == c) continue;
                        if (Turn(polygon[a], polygon[b], polygon[k]) >= -1e-8 &&
                            Turn(polygon[b], polygon[c], polygon[k]) >= -1e-8 &&
                            Turn(polygon[c], polygon[a], polygon[k]) >= -1e-8) { contains = true; break; }
                    }
                    if (contains) continue;
                    // Prefer a well-shaped triangle; greedy first-ear clipping can strand a
                    // shallow arc whose last triangle is smaller than the mesh tolerance.
                    double quality = turn / (Vec2.DistanceSq(polygon[a], polygon[b])
                        + Vec2.DistanceSq(polygon[b], polygon[c]) + Vec2.DistanceSq(polygon[c], polygon[a]));
                    if (quality > bestQuality)
                    {
                        bestQuality = quality;
                        ear = i;
                    }
                }
                if (ear < 0) { outIndices.Clear(); return false; }
                int prev = ring[(ear + ring.Count - 1) % ring.Count], tip = ring[ear], next = ring[(ear + 1) % ring.Count];
                remaining -= Turn(polygon[prev], polygon[tip], polygon[next]);
                outIndices.Add(prev); outIndices.Add(tip); outIndices.Add(next);
                ring.RemoveAt(ear);
            }
            return true;
        }

        /// <summary>
        /// Clamps lateral offsets of a ribbon quad strip (a -> b) so that inner-curve vertices never
        /// fold backward past each other when the turn radius is smaller than the road half-width.
        /// Returns false when the entire strip lies inside the center of curvature and would invert.
        /// </summary>
        public static bool ClampRibbonQuad(
            Vec3 centerA, Vec3 rightA, float leftA, float rightOffA,
            Vec3 centerB, Vec3 rightB, float leftB, float rightOffB,
            out Vec3 p0, out Vec3 p1, out Vec3 p2, out Vec3 p3,
            out bool collapsedLeft, out bool collapsedRight)
        {
            p0 = centerA + rightA * leftA;
            p1 = centerB + rightB * leftB;
            p2 = centerB + rightB * rightOffB;
            p3 = centerA + rightA * rightOffA;
            collapsedLeft = false;
            collapsedRight = false;

            var fwd = new Vec2(centerB.X - centerA.X, centerB.Z - centerA.Z);
            if (fwd.LengthSq < 1e-10f) return false;

            float leftDot = Vec2.Dot(new Vec2(p1.X - p0.X, p1.Z - p0.Z), fwd);
            float rightDot = Vec2.Dot(new Vec2(p2.X - p3.X, p2.Z - p3.Z), fwd);
            if (leftDot >= 0f && rightDot >= 0f) return true;
            if (leftDot <= 0f && rightDot <= 0f) return false;

            var cA = new Vec2(centerA.X, centerA.Z);
            var rA = new Vec2(rightA.X, rightA.Z);
            var cB = new Vec2(centerB.X, centerB.Z);
            var rB = new Vec2(rightB.X, rightB.Z);
            float denom = Vec2.Cross(rA, rB);

            if (leftDot < 0f)
            {
                Vec3 pivot = (p0 + p1) * .5f;
                if (MathF.Abs(denom) > 1e-5f)
                {
                    float s = Vec2.Cross(cB - cA, rB) / denom;
                    float lo = MathF.Min(leftA, rightOffA);
                    float hi = MathF.Max(leftA, rightOffA);
                    if (s >= lo && s <= hi)
                    {
                        var hit = cA + rA * s;
                        pivot = new Vec3(hit.X, pivot.Y, hit.Z);
                    }
                }
                p0 = pivot;
                p1 = pivot;
                collapsedLeft = true;
                return true;
            }
            else
            {
                Vec3 pivot = (p2 + p3) * .5f;
                if (MathF.Abs(denom) > 1e-5f)
                {
                    float s = Vec2.Cross(cB - cA, rB) / denom;
                    float lo = MathF.Min(leftA, rightOffA);
                    float hi = MathF.Max(leftA, rightOffA);
                    if (s >= lo && s <= hi)
                    {
                        var hit = cA + rA * s;
                        pivot = new Vec3(hit.X, pivot.Y, hit.Z);
                    }
                }
                p2 = pivot;
                p3 = pivot;
                collapsedRight = true;
                return true;
            }
        }
    }
}
