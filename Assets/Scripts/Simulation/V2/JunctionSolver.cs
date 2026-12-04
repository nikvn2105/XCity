using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum JunctionKind : byte { DeadEnd, StraightThrough, Transition, Intersection }

    public struct JunctionArm
    {
        public EntityId EdgeId;
        public bool IsStartOfEdge;
        public RoadKind Kind;
        public RoadElevationMode Elevation;
        public float Azimuth, TrimDistance, HalfWidth, RoadwayHalfWidth, SidewalkWidth;
        public Vec3 CenterAtTrim, OutwardTangent, LeftRoadwayEdge, RightRoadwayEdge, LeftOuterEdge, RightOuterEdge;
    }

    public struct FilletArc
    {
        public int ArmIndexA, ArmIndexB;
        public Vec3[] RoadwayPoints, OuterPoints;
    }

    public struct StopLineSpec
    {
        public EntityId EdgeId;
        public Vec3 Left, Right, OutwardTangent;
        public float DistanceFromNode;
    }

    public struct CrosswalkSpec
    {
        public EntityId EdgeId;
        public Vec3 Center, Left, Right, OutwardTangent;
        public float Width;
    }

    public sealed class JunctionGeometry
    {
        public EntityId NodeId;
        public JunctionKind Kind;
        public Vec3 Center, PlaneNormal;
        public JunctionArm[] Arms;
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
        internal const float GuardrailSetback = .2f;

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

        private static JunctionGeometry Layout(RoadNetworkV2 network, EntityId nodeId, bool forRendering)
        {
            if (!network.TryGetNode(nodeId, out var node)) throw new ArgumentException("Unknown road node.", nameof(nodeId));
            var ids = new List<EntityId>();
            network.GetConnectedEdges(nodeId, ids);
            var arms = new JunctionArm[ids.Count];
            for (int i = 0; i < arms.Length; i++)
            {
                network.TryGetEdge(ids[i], out var edge);
                var profile = RoadProfile.Get(edge.Kind);
                bool start = edge.StartNode == nodeId;
                var direction = edge.Curve.Tangent(start ? 0 : 1) * (start ? 1 : -1);
                arms[i] = new JunctionArm
                {
                    EdgeId = edge.Id,
                    IsStartOfEdge = start,
                    Kind = edge.Kind,
                    Elevation = edge.Elevation,
                    // Positive rotation around +Y, starting at +Z. The next mouth borders this mouth's right side.
                    Azimuth = MathF.Atan2(direction.X, direction.Z),
                    HalfWidth = profile.HalfWidth,
                    RoadwayHalfWidth = profile.RoadwayHalfWidth,
                    SidewalkWidth = profile.SidewalkWidth
                };
            }
            Array.Sort(arms, (a, b) => a.Azimuth.CompareTo(b.Azimuth));
            var kind = JunctionKind.DeadEnd;
            if (arms.Length == 2)
            {
                float deviation = MathF.Abs(MathF.PI - (arms[1].Azimuth - arms[0].Azimuth));
                kind = arms[0].Kind == arms[1].Kind && deviation < 5 * MathF.PI / 180
                    ? JunctionKind.StraightThrough : JunctionKind.Transition;
            }
            if (arms.Length >= 3) kind = JunctionKind.Intersection;
            if (kind == JunctionKind.Transition || kind == JunctionKind.Intersection)
            {
                for (int i = 0; i < arms.Length; i++)
                {
                    int j = (i + 1) % arms.Length;
                    float angle = arms[j].Azimuth - arms[i].Azimuth;
                    if (j == 0) angle += 2 * MathF.PI;
                    float a = 0, b = 0;
                    if (angle < 1e-5f) throw new InvalidOperationException("Road mouths have coincident directions.");
                    if (angle < MathF.PI - .001f)
                    {
                        float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
                        a = (arms[j].HalfWidth + arms[i].HalfWidth * cos) / sin;
                        b = (arms[i].HalfWidth + arms[j].HalfWidth * cos) / sin;
                        // An intersection behind either mouth does not constrain two outgoing rays.
                        if (a < 0 || b < 0) a = b = 0;
                    }
                    float widthDifference = MathF.Abs(arms[i].HalfWidth - arms[j].HalfWidth);
                    float minimum = kind == JunctionKind.Transition
                        ? (widthDifference > .01f ? MathF.Max(Margin, 1.55f * widthDifference) : 7) : Margin;
                    arms[i].TrimDistance = Math.Max(arms[i].TrimDistance, Math.Max(minimum, a + Margin));
                    arms[j].TrimDistance = Math.Max(arms[j].TrimDistance, Math.Max(minimum, b + Margin));
                }
            }
            bool groundRampJunction = IsGroundRampJunction(arms);
            int throughA = -1, throughB = -1;
            bool terminal = forRendering && TryFindRampTerminal(arms, out throughA, out throughB);
            for (int i = 0; i < arms.Length; i++)
            {
                ref var arm = ref arms[i];
                network.TryGetEdge(arm.EdgeId, out var edge);
                float trimLimit = .42f;
                if (groundRampJunction && arm.Elevation == RoadElevationMode.Ground)
                {
                    // A terminal has no competing trim. Leave room for the acute ramp corner on a short avenue arm.
                    network.GetConnectedEdges(arm.IsStartOfEdge ? edge.EndNode : edge.StartNode, ids);
                    if (ids.Count == 1) trimLimit = .65f;
                }
                float setbackLimit = trimLimit * edge.Length;
                if (terminal)
                {
                    float mainWidth = 2 * arms[throughA].HalfWidth;
                    // A road width bounds the main mouth. Give the ramp one extra ramp
                    // width to clear the shoulder when it approaches at a shallow angle.
                    float widthLimit = arm.Kind == RoadKind.HighwayRamp ? mainWidth + 2 * arm.HalfWidth : mainWidth;
                    setbackLimit = Math.Min(setbackLimit, widthLimit);
                }
                arm.TrimDistance = Math.Min(arm.TrimDistance, setbackLimit);
                edge.Curve.SampleAtDistance(arm.IsStartOfEdge ? arm.TrimDistance : edge.Length - arm.TrimDistance,
                    out arm.CenterAtTrim, out var tangent);
                arm.OutwardTangent = arm.IsStartOfEdge ? tangent : tangent * -1;
                var right = Vec3.Cross(Up, arm.OutwardTangent).Normalized;
                if (right.LengthSq == 0) throw new InvalidOperationException("Vertical road mouth.");
                arm.LeftRoadwayEdge = arm.CenterAtTrim - right * arm.RoadwayHalfWidth;
                arm.RightRoadwayEdge = arm.CenterAtTrim + right * arm.RoadwayHalfWidth;
                arm.LeftOuterEdge = arm.CenterAtTrim - right * arm.HalfWidth;
                arm.RightOuterEdge = arm.CenterAtTrim + right * arm.HalfWidth;
            }
            return new JunctionGeometry
            {
                NodeId = nodeId, Center = node.Position, PlaneNormal = Up, Arms = arms, Kind = kind,
                ThroughArmA = terminal ? throughA : -1, ThroughArmB = terminal ? throughB : -1
            };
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
            trimStart = FindTrim(edge.StartNode, out throughStart);
            trimEnd = FindTrim(edge.EndNode, out throughEnd);
            float FindTrim(EntityId node, out bool through)
            {
                var layout = Layout(network, node, forRendering);
                for (int i = 0; i < layout.Arms.Length; i++)
                {
                    var arm = layout.Arms[i];
                    if (arm.EdgeId != edgeId) continue;
                    through = i == layout.ThroughArmA || i == layout.ThroughArmB;
                    return arm.TrimDistance;
                }
                throw new InvalidOperationException("Edge missing from node adjacency.");
            }
        }

        public static JunctionGeometry Solve(RoadNetworkV2 network, EntityId nodeId, ContinuousHeightmap terrain = null)
            => Solve(network, nodeId, terrain, false);

        internal static JunctionGeometry SolveForRendering(RoadNetworkV2 network, EntityId nodeId, ContinuousHeightmap terrain = null)
            => Solve(network, nodeId, terrain, true);

        private static JunctionGeometry Solve(RoadNetworkV2 network, EntityId nodeId, ContinuousHeightmap terrain, bool forRendering)
        {
            var geometry = Layout(network, nodeId, forRendering);
            var arms = geometry.Arms;
            bool groundRampJunction = IsGroundRampJunction(arms);
            bool ground = terrain != null && Array.TrueForAll(arms, a => a.Elevation == RoadElevationMode.Ground);
            var center = geometry.Center;
            if (ground) geometry.Center = new Vec3(center.X, terrain.SampleHeight(center.X, center.Z), center.Z);
            var normal = ground ? terrain.SampleNormal(center.X, center.Z) : Up;
            // Least squares through the node and trimmed centers. The terrain gradient supplies missing
            // information in the direction perpendicular to a straight or isolated road.
            double xx = .001, xz = 0, zz = .001, xy = -xx * normal.X / normal.Y, zy = -zz * normal.Z / normal.Y;
            foreach (var arm in arms)
            {
                // A zero-trim mouth is centered on the node and contributes its grade directly.
                var d = arm.TrimDistance == 0 ? arm.OutwardTangent : arm.CenterAtTrim - geometry.Center;
                double x = d.X, z = d.Z;
                xx += x * x; xz += x * z; zz += z * z;
                xy += x * d.Y; zy += z * d.Y;
            }
            double det = xx * zz - xz * xz;
            geometry.PlaneNormal = new Vec3((float)((xz * zy - zz * xy) / det), 1, (float)((xz * xy - xx * zy) / det)).Normalized;
            if (arms.Length == 0 || geometry.Kind == JunctionKind.StraightThrough) return geometry;
            if (geometry.ThroughArmA >= 0)
            {
                BuildRampTerminal(geometry);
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
                Bounds2D? roadBounds = groundRampJunction ? MouthBounds(arms, false) : (Bounds2D?)null;
                Bounds2D? outerBounds = groundRampJunction ? MouthBounds(arms, true) : (Bounds2D?)null;
                if (intersection) geometry.StopLines = new StopLineSpec[arms.Length];
                for (int i = 0; i < arms.Length; i++)
                {
                    int j = (i + 1) % arms.Length;
                    var a = arms[i]; var b = arms[j];
                    var arc = new FilletArc
                    {
                        ArmIndexA = i,
                        ArmIndexB = j,
                        RoadwayPoints = Fillet(geometry, a, b, a.RightRoadwayEdge, b.LeftRoadwayEdge, roadBounds),
                        OuterPoints = Fillet(geometry, a, b, a.RightOuterEdge, b.LeftOuterEdge, outerBounds)
                    };
                    geometry.Fillets[i] = arc;
                    Append(road, arc.RoadwayPoints);
                    Append(outer, arc.OuterPoints);
                    if (!intersection) continue;
                    geometry.StopLines[i] = new StopLineSpec
                    {
                        EdgeId = a.EdgeId,
                        Left = a.LeftRoadwayEdge,
                        Right = a.RightRoadwayEdge,
                        OutwardTangent = a.OutwardTangent,
                        DistanceFromNode = a.TrimDistance
                    };
                    if (a.SidewalkWidth > 0)
                        walks.Add(new CrosswalkSpec
                        {
                            EdgeId = a.EdgeId,
                            Center = a.CenterAtTrim,
                            Left = a.LeftRoadwayEdge,
                            Right = a.RightRoadwayEdge,
                            OutwardTangent = a.OutwardTangent,
                            Width = 2
                        });
                }
                geometry.Crosswalks = walks.ToArray();
                geometry.RoadwayPolygon = road.ToArray();
                geometry.OuterPolygon = outer.ToArray();
            }
            if (geometry.Kind == JunctionKind.Intersection && !groundRampJunction && Array.Exists(arms, arm => arm.Kind == RoadKind.Avenue))
            {
                geometry.RoadwayPolygon = ConvexMouths(arms, false);
                geometry.OuterPolygon = ConvexMouths(arms, true);
            }
            geometry.RoadwayTriangles = MeshTriangles(geometry.RoadwayPolygon);
            geometry.OuterTriangles = MeshTriangles(geometry.OuterPolygon);
            return geometry;
        }

        private static void BuildRampTerminal(JunctionGeometry geometry)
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
                var arc = new FilletArc
                {
                    ArmIndexA = i, ArmIndexB = j,
                    RoadwayPoints = RampTerminalCorner(a, b, a.RightRoadwayEdge, b.LeftRoadwayEdge, roadBounds),
                    OuterPoints = RampTerminalCorner(a, b, a.RightOuterEdge, b.LeftOuterEdge, outerBounds)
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
            geometry.RoadwayTriangles = MeshTriangles(geometry.RoadwayPolygon);
            geometry.OuterTriangles = MeshTriangles(geometry.OuterPolygon);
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

        private static Vec3[] RampTerminalCorner(JunctionArm a, JunctionArm b, Vec3 start, Vec3 end, Bounds2D bounds)
        {
            var d = RoadIntersectionMath.XZ(a.OutwardTangent);
            var e = RoadIntersectionMath.XZ(b.OutwardTangent);
            var delta = RoadIntersectionMath.XZ(end - start);
            float cross = Vec2.Cross(d, e);
            var corner = Vec3.Lerp(start, end, .5f);
            if (Math.Abs(cross) > .001f)
            {
                float da = Vec2.Cross(delta, e) / cross, db = Vec2.Cross(delta, d) / cross;
                var first = start + a.OutwardTangent * da;
                var second = end + b.OutwardTangent * db;
                // Beyond a capped mouth, bevel directly between the two edges. When
                // the shoulder intersection fits inside the mouths, keep its corner.
                if (da < -.02f && db < -.02f && bounds.Contains(RoadIntersectionMath.XZ(first)))
                    corner = a.Kind != RoadKind.HighwayRamp ? first : b.Kind != RoadKind.HighwayRamp ? second : Vec3.Lerp(first, second, .5f);
            }
            return new[] { start, corner, end };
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
            if (arms[first].Kind == RoadKind.OneWay && arms[first].IsStartOfEdge == arms[second].IsStartOfEdge) return false;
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
            return (groundStreet && deckRamp) || (groundAvenue && groundRamp);
        }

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
            var forward = arm.OutwardTangent / new Vec2(arm.OutwardTangent.X, arm.OutwardTangent.Z).Length;
            var points = new Vec3[17];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = i * MathF.PI / 16;
                points[i] = arm.CenterAtTrim + (right * MathF.Cos(angle) - forward * MathF.Sin(angle)) * width;
            }
            points[16] = arm.CenterAtTrim - right * width;
            return points;
        }

        private static Vec3[] Fillet(JunctionGeometry geometry, JunctionArm a, JunctionArm b, Vec3 start, Vec3 end, Bounds2D? bounds)
        {
            float chord = geometry.Kind == JunctionKind.Transition && MathF.Abs(a.HalfWidth - b.HalfWidth) > .01f
                ? (a.CenterAtTrim - b.CenterAtTrim).Length : (end - start).Length;
            // Short handles stay within the setback margin even at acute, unequal-width corners.
            float handle = Math.Min(chord / 3, Math.Min(a.TrimDistance, b.TrimDistance) / 2);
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
                float residual = Vec3.Dot(delta, geometry.PlaneNormal) / geometry.PlaneNormal.Y;
                samples[i] = new Vec3(point.X, point.Y - residual * (16 * t * t * u * u), point.Z);
            }
            return samples;
        }

        private static void Append(List<Vec3> polygon, Vec3[] arc)
        {
            foreach (var point in arc)
                if (polygon.Count == 0 || Vec3.DistanceSq(point, polygon[polygon.Count - 1]) >= 1e-8f)
                    polygon.Add(point);
        }

        private static int[] MeshTriangles(Vec3[] polygon)
        {
            if (!TryMeshTriangles(polygon, out var triangles))
                throw new InvalidOperationException("Insufficient clearance for a simple junction boundary.");
            return triangles;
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
    }
}
