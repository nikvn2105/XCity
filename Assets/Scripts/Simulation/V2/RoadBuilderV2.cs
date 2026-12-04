using System;
using System.Collections.Generic;
using static XCity.V2.RoadIntersectionMath;

namespace XCity.V2
{
    public struct RoadBuildRequest
    {
        public CubicBezier3D Curve;
        public RoadKind Kind;
        public float ElevationOffset;
        public EntityId StartNode, EndNode, StartSplitEdge, EndSplitEdge;
        public int? Budget;
        public SpatialHash2D Obstacles;
        // Return true for an obstruction, including a bridge support at this height.
        public Func<Vec3, float, bool> IsBlocked;
    }

    public enum RoadBuildFailure : byte
    {
        None, OutOfBounds, TooShort, TurnTooSharp, SlopeTooSteep,
        AngleTooSharp, InsufficientClearance, ObstacleBlocked, InsufficientFunds, InvalidUpgrade, InvalidTarget
    }

    public sealed class RoadBuildPlan
    {
        public bool IsValid => Failure == RoadBuildFailure.None;
        public RoadBuildFailure Failure { get; internal set; }
        public RoadElevationMode Elevation { get; internal set; }
        public int EstimatedCost { get; internal set; }
        public int GradingCost { get; internal set; }
        internal readonly List<(EntityId Edge, float T, int Joint)> Cuts = new List<(EntityId, float, int)>();
        internal readonly List<(float T, Vec3 Point, EntityId Node)> Joints = new List<(float, Vec3, EntityId)>();
        internal readonly List<CubicBezier3D> Pieces = new List<CubicBezier3D>();
        public IReadOnlyList<(EntityId Edge, float T, int Joint)> SplitEdges { get; }
        public IReadOnlyList<CubicBezier3D> NewEdges { get; }
        internal RoadBuildPlan()
        {
            SplitEdges = Cuts.AsReadOnly();
            NewEdges = Pieces.AsReadOnly();
        }
        internal RoadNetworkV2 Owner;
        internal ContinuousHeightmap Terrain;
        internal int Version;
        internal RoadBuildRequest Request;
        internal Vec3[] Centerline;
    }

    public sealed class RoadBuildUndoRecord
    {
        private readonly RoadNetworkV2 _network;
        private readonly object _command;
        internal RoadBuildUndoRecord(RoadNetworkV2 network) { _network = network; _command = network.ActiveCommand; }
        public bool Undo() => _network.UndoCommand(_command);
        public bool Redo() => _network.RedoCommand(_command);
    }

    public static class RoadBuilderV2
    {
        private const float EndTolerance = .000001f;
        public static bool QuoteRoad(RoadNetworkV2 network, ContinuousHeightmap terrain, in RoadBuildRequest req, out RoadBuildPlan plan)
        {
            plan = new RoadBuildPlan { Owner = network, Terrain = terrain, Version = network.Version, Request = req };
            plan.Failure = Prepare(plan);
            return plan.IsValid;
        }

        private static RoadBuildFailure Shape(CubicBezier3D c, RoadProfile profile)
        {
            if (!float.IsFinite(c.Length) || c.Length < 1f) return RoadBuildFailure.TooShort;
            if (c.MinHorizontalRadius() < profile.MinTurnRadius) return RoadBuildFailure.TurnTooSharp;
            if (c.MaxGrade() > profile.MaxGrade) return RoadBuildFailure.SlopeTooSteep;
            return RoadBuildFailure.None;
        }

        private static RoadBuildFailure Prepare(RoadBuildPlan plan)
        {
            var req = plan.Request; var network = plan.Owner; var terrain = plan.Terrain;
            if ((byte)req.Kind > (byte)RoadKind.HighwayRamp || !float.IsFinite(req.ElevationOffset)) return RoadBuildFailure.InvalidTarget;
            var profile = RoadProfile.Get(req.Kind);
            var c = req.Curve; var lift = new Vec3(0, req.ElevationOffset, 0);
            c = new CubicBezier3D(c.P0 + lift, c.P1 + lift, c.P2 + lift, c.P3 + lift);
            float size = Math.Min(network.WorldSize, terrain?.WorldSize ?? network.WorldSize);
            var bounds = c.ComputeBounds2D(profile.HalfWidth);
            if (bounds.MinX < 0 || bounds.MinZ < 0 || bounds.MaxX > size || bounds.MaxZ > size) return RoadBuildFailure.OutOfBounds;
            var issue = Shape(c, profile);
            if (issue != RoadBuildFailure.None) return issue;
            float spacing = Math.Min(2f, terrain?.VertexSpacing ?? 2f);
            int steps = (int)Math.Ceiling(c.Length / spacing);
            plan.Centerline = new Vec3[steps + 1];
            var buffer = new List<EntityId>();
            bool water = false;
            for (int i = 0; i <= steps; i++)
            {
                c.SampleAtDistance(c.Length * i / steps, out var p, out _);
                plan.Centerline[i] = p;
                water |= terrain != null && !terrain.IsLand(p.X, p.Z);
                if (req.IsBlocked?.Invoke(p, profile.HalfWidth) == true) return RoadBuildFailure.ObstacleBlocked;
                if (i > 0 && req.Obstacles != null)
                {
                    var prev = XZ(plan.Centerline[i - 1]); var delta = XZ(p) - prev;
                    var box = Obb2D.FromAngle(prev + delta * .5f, delta.Length * .5f, profile.HalfWidth, MathF.Atan2(delta.Z, delta.X));
                    req.Obstacles.QueryObb(box, buffer);
                    if (buffer.Count > 0) return RoadBuildFailure.ObstacleBlocked;
                }
            }
            var mid = c.Evaluate(.5f);
            float height = terrain == null ? req.ElevationOffset : mid.Y - terrain.SampleHeight(mid.X, mid.Z);
            plan.Elevation = water ? RoadElevationMode.Bridge : height > 1.5f ? RoadElevationMode.Elevated :
                height < -2f ? RoadElevationMode.Tunnel : RoadElevationMode.Ground;
            if (!Endpoint(0, c.P0, req.StartNode) || !Endpoint(1, c.P3, req.EndNode)) return RoadBuildFailure.InvalidTarget;
            network.QueryEdgesInBounds(bounds, buffer);
            var hits = new List<CurveIntersection>();
            bool startFound = !req.StartSplitEdge.IsValid, endFound = !req.EndSplitEdge.IsValid;
            foreach (var edgeId in buffer)
            {
                network.TryGetEdge(edgeId, out var e);
                FindIntersectionsXZ(c, e.Curve, hits);
                // Decks can overlap laterally even when their centerlines never cross.
                if (hits.Count == 0 && (plan.Elevation != RoadElevationMode.Ground || e.Elevation != RoadElevationMode.Ground))
                {
                    float width = profile.HalfWidth + RoadProfile.Get(e.Kind).HalfWidth;
                    foreach (var sample in plan.Centerline)
                    {
                        e.Curve.ClosestPoint(XZ(sample), out float nearT, out float distanceSq);
                        if (distanceSq >= width * width) continue;
                        if (Math.Abs(e.Curve.Evaluate(nearT).Y - sample.Y) < MinVerticalClearance)
                            return RoadBuildFailure.InsufficientClearance;
                    }
                }
                foreach (var h in hits)
                {
                    if (h.VerticalGap >= MinVerticalClearance) continue;
                    bool start = h.TA <= EndTolerance, end = h.TA >= 1 - EndTolerance;
                    EntityId node = h.TB <= EndTolerance ? e.StartNode : h.TB >= 1 - EndTolerance ? e.EndNode : default;
                    bool joinedEnds = (start || end) && node.IsValid;
                    if (h.CrossingAngleDeg < MinIntersectionAngleDeg && !joinedEnds) return RoadBuildFailure.AngleTooSharp;
                    if (joinedEnds && h.CrossingAngleDeg < .01f)
                    {
                        Vec2 away = XZ(c.Tangent(h.TA)) * (start ? 1 : -1);
                        Vec2 old = XZ(e.Curve.Tangent(h.TB)) * (node == e.StartNode ? 1 : -1);
                        if (Vec2.Dot(away, old) > 0) return RoadBuildFailure.AngleTooSharp;
                    }
                    if ((plan.Elevation != e.Elevation || e.Elevation != RoadElevationMode.Ground) && h.VerticalGap > .001f)
                        return RoadBuildFailure.InsufficientClearance;
                    int joint = plan.Joints.FindIndex(j => Math.Abs(j.T - h.TA) <= EndTolerance);
                    if (joint < 0) { joint = plan.Joints.Count; plan.Joints.Add((h.TA, h.PointB, node)); }
                    else
                    {
                        var old = plan.Joints[joint];
                        if (old.Node.IsValid && node.IsValid && old.Node != node) return RoadBuildFailure.InvalidTarget;
                        if (!old.Node.IsValid) plan.Joints[joint] = (old.T, h.PointB, node);
                    }
                    if (!node.IsValid) plan.Cuts.Add((edgeId, h.TB, joint));
                    startFound |= start && req.StartSplitEdge == edgeId;
                    endFound |= end && req.EndSplitEdge == edgeId;
                }
            }
            if (!startFound || !endFound) return RoadBuildFailure.InvalidTarget;
            var ordered = Ordered(plan);
            for (int i = 1; i < ordered.Count; i++)
            {
                var a = plan.Joints[ordered[i - 1]]; var b = plan.Joints[ordered[i]];
                var piece = Section(c, a.T, b.T, a.Point, b.Point);
                var failure = Shape(piece, profile);
                if (failure != RoadBuildFailure.None) return failure;
                plan.Pieces.Add(piece);
            }
            // Grade the actual joined elevations, including a small vertical correction at a shared node.
            var samples = new List<Vec3>();
            foreach (var piece in plan.Pieces)
            {
                int count = (int)Math.Ceiling(piece.Length / spacing);
                if (samples.Count == 0) samples.Add(piece.P0);
                for (int i = 1; i <= count; i++)
                {
                    piece.SampleAtDistance(piece.Length * i / count, out var point, out _);
                    samples.Add(point);
                }
            }
            plan.Centerline = samples.ToArray();
            if (terrain != null && plan.Elevation == RoadElevationMode.Ground)
            {
                var edits = new List<HeightEdit>();
                TerrainCutAndFill.ApplyRoadGrading(terrain, plan.Centerline, profile.HalfWidth, 2, edits, false);
                plan.GradingCost = (int)Math.Ceiling(TerrainCutAndFill.QuoteGradingCost(terrain, edits.ToArray()));
            }
            plan.EstimatedCost = checked((int)Math.Ceiling(c.Length * profile.CostPerMeter) + plan.GradingCost);
            return req.Budget.HasValue && req.Budget.Value < plan.EstimatedCost ? RoadBuildFailure.InsufficientFunds : RoadBuildFailure.None;

            bool Endpoint(float t, Vec3 p, EntityId id)
            {
                if (id.IsValid && (!network.TryGetNode(id, out var n) || Vec3.Distance(p, n.Position) > .0001f)) return false;
                plan.Joints.Add((t, p, id)); return true;
            }
        }

        private static List<int> Ordered(RoadBuildPlan plan)
        {
            var list = new List<int>();
            for (int i = 0; i < plan.Joints.Count; i++) list.Add(i);
            list.Sort((x, y) => plan.Joints[x].T.CompareTo(plan.Joints[y].T));
            return list;
        }

        private static CubicBezier3D Section(CubicBezier3D curve, float lo, float hi, Vec3 start, Vec3 end)
        {
            if (hi < 1) curve.Split(hi, out curve, out _);
            if (lo > 0) curve.Split(lo / hi, out _, out curve);
            return new CubicBezier3D(start, curve.P1 + (start - curve.P0), curve.P2 + (end - curve.P3), end);
        }

        public static bool CommitRoad(RoadNetworkV2 network, ContinuousHeightmap terrain, in RoadBuildPlan plan, out RoadBuildUndoRecord undo)
        {
            undo = null;
            if (plan == null || !plan.IsValid || network != plan.Owner || terrain != plan.Terrain || network.Version != plan.Version ||
                !QuoteRoad(network, terrain, plan.Request, out var p) || p.EstimatedCost != plan.EstimatedCost || p.Elevation != plan.Elevation) return false;
            RoadBuildUndoRecord record = null;
            network.Execute(n =>
            {
                record = new RoadBuildUndoRecord(n);
                ApplyRoadGeometry(n, p);
                if (terrain != null && p.Elevation == RoadElevationMode.Ground)
                {
                    var edits = new List<HeightEdit>();
                    TerrainCutAndFill.ApplyRoadGrading(terrain, p.Centerline, RoadProfile.Get(p.Request.Kind).HalfWidth, 2, edits);
                    n.AttachGrading(terrain, new TerrainPatchDiff(edits));
                }
            });
            undo = record; return true;
        }

        // Copy the affected arms by ID so the exact commit geometry can be rendered
        // without writing terrain, changing the live network or consuming any funds.
        internal static RoadNetworkV2 MakePreview(RoadBuildPlan plan)
        {
            if (plan?.IsValid != true || plan.Owner.Version != plan.Version) return null;
            var source = plan.Owner;
            var preview = new RoadNetworkV2(source.WorldSize);
            var linked = new List<EntityId>();
            var relevant = new HashSet<EntityId>();
            foreach (var joint in plan.Joints)
            {
                if (!joint.Node.IsValid) continue;
                source.GetConnectedEdges(joint.Node, linked);
                foreach (var edge in linked) relevant.Add(edge);
            }
            foreach (var cut in plan.Cuts) relevant.Add(cut.Edge);
            foreach (var id in relevant)
            {
                source.TryGetEdge(id, out var edge);
                CopyNode(edge.StartNode);
                CopyNode(edge.EndNode);
                preview.RestoreEdge(edge);
            }
            foreach (var joint in plan.Joints)
                if (joint.Node.IsValid) CopyNode(joint.Node);

            ApplyRoadGeometry(preview, plan);
            return preview;

            void CopyNode(EntityId id)
            {
                if (preview.TryGetNode(id, out _)) return;
                source.TryGetNode(id, out var node);
                preview.RestoreNode(node);
            }
        }

        private static void ApplyRoadGeometry(RoadNetworkV2 n, RoadBuildPlan p)
        {
            var nodes = new EntityId[p.Joints.Count];
            for (int i = 0; i < nodes.Length; i++)
            {
                var j = p.Joints[i]; nodes[i] = j.Node.IsValid ? j.Node : n.AddNode(j.Point);
            }
            var cuts = new List<(EntityId Edge, float T, int Joint)>(p.Cuts);
            cuts.Sort((a, b) => a.Edge != b.Edge ? a.Edge.CompareTo(b.Edge) : a.T.CompareTo(b.T));
            int k = 0;
            while (k < cuts.Count)
            {
                n.TryGetEdge(cuts[k].Edge, out var old);
                var splits = new List<(float T, EntityId Node)>();
                while (k < cuts.Count && cuts[k].Edge == old.Id)
                {
                    var cut = cuts[k++]; splits.Add((cut.T, nodes[cut.Joint]));
                }
                Replace(n, old, splits);
            }
            var order = Ordered(p);
            for (int i = 0; i < p.Pieces.Count; i++) n.AddEdge(nodes[order[i]], nodes[order[i + 1]], p.Pieces[i], p.Request.Kind, p.Elevation);
        }

        private static void Replace(RoadNetworkV2 n, RoadEdge old, List<(float T, EntityId Node)> splits)
        {
            n.RemoveEdge(old.Id, false);
            splits.Add((1, old.EndNode));
            EntityId start = old.StartNode; float lo = 0;
            foreach (var cut in splits)
            {
                n.TryGetNode(start, out var a); n.TryGetNode(cut.Node, out var b);
                var curve = Section(old.Curve, lo, cut.T, a.Position, b.Position);
                var flags = old.EditFlags;
                if (lo > 0) flags &= ~(RoadEditFlags.NoLeftTurnStart | RoadEditFlags.ForceTrafficLightStart);
                if (cut.T < 1) flags &= ~(RoadEditFlags.NoLeftTurnEnd | RoadEditFlags.ForceTrafficLightEnd);
                var id = n.AddEdge(start, cut.Node, curve, old.Kind, old.Elevation, old.LaneFlags, flags);
                if (old.TrafficLoad != 0)
                {
                    n.TryGetEdge(id, out var child); child.TrafficLoad = old.TrafficLoad; n.UpdateEdge(child);
                }
                start = cut.Node; lo = cut.T;
            }
        }

        public static bool TryUpgradeEdge(RoadNetworkV2 network, EntityId edgeId, RoadKind newKind, out RoadBuildFailure failure)
        {
            failure = RoadBuildFailure.InvalidUpgrade;
            if (!network.TryGetEdge(edgeId, out var edge) || (byte)newKind > (byte)RoadKind.HighwayRamp) return false;
            failure = Shape(edge.Curve, RoadProfile.Get(newKind));
            if (failure != RoadBuildFailure.None) return false;
            edge.Kind = newKind; network.Execute(n => n.UpdateEdge(edge)); return true;
        }

        public const int DiamondInterchangeCost = 8600;

        // One undoable command changes the road type and the lane edits of a single edge.
        public static bool TryEditEdge(RoadNetworkV2 network, EntityId edgeId, RoadKind kind, RoadEditFlags flags,
            out RoadBuildUndoRecord undo, out RoadBuildFailure failure)
        {
            undo = null;
            failure = RoadBuildFailure.InvalidUpgrade;
            if (network == null || !network.TryGetEdge(edgeId, out var edge) || (byte)kind > (byte)RoadKind.HighwayRamp) return false;
            if (kind != edge.Kind)
            {
                if (IsHighwayKind(edge.Kind) || IsHighwayKind(kind)) return false;
                failure = Shape(edge.Curve, RoadProfile.Get(kind));
                if (failure != RoadBuildFailure.None) return false;
            }
            failure = RoadBuildFailure.None;
            if (kind == edge.Kind && flags == edge.EditFlags) return true;
            edge.Kind = kind;
            edge.EditFlags = flags;
            RoadBuildUndoRecord record = null;
            network.Execute(n =>
            {
                record = new RoadBuildUndoRecord(n);
                n.UpdateEdge(edge);
            });
            undo = record;
            return true;
        }

        public static bool IsHighwayKind(RoadKind kind) => kind == RoadKind.Highway || kind == RoadKind.HighwayRamp;

        // A ramp must start or end on a highway lane: either on the body of a highway edge or at a node one touches.
        public static bool TouchesHighway(RoadNetworkV2 network, EntityId node, EntityId edge, List<EntityId> scratch)
        {
            if (network.TryGetEdge(edge, out var body)) return IsHighwayKind(body.Kind);
            if (!node.IsValid || !network.TryGetNode(node, out _)) return false;
            network.GetConnectedEdges(node, scratch);
            foreach (var id in scratch)
                if (network.TryGetEdge(id, out var connected) && IsHighwayKind(connected.Kind)) return true;
            return false;
        }

        public static bool IsMapGateEdge(RoadNetworkV2 network, EntityId edgeId)
        {
            if (!network.TryGetEdge(edgeId, out var edge)) return false;
            return network.TryGetNode(edge.StartNode, out var a) && a.IsMapGate ||
                network.TryGetNode(edge.EndNode, out var b) && b.IsMapGate;
        }

        public static bool TryPlaceDiamondInterchange(RoadNetworkV2 network, ContinuousHeightmap terrain, EntityId highwayEdgeId,
            float splitT, float crossHalfLength, RoadKind crossRoadKind, out RoadBuildUndoRecord undo, out RoadBuildFailure failure)
            => BuildDiamondInterchange(network, terrain, highwayEdgeId, splitT, crossHalfLength, crossRoadKind,
                false, out _, out undo, out failure);

        internal static bool QuoteDiamondInterchange(RoadNetworkV2 network, ContinuousHeightmap terrain,
            EntityId highwayEdgeId, float splitT, out CubicBezier3D[] preview, out RoadBuildFailure failure) =>
            BuildDiamondInterchange(network, terrain, highwayEdgeId, splitT, 80, RoadKind.Street, true,
                out preview, out _, out failure);

        private static bool BuildDiamondInterchange(RoadNetworkV2 network, ContinuousHeightmap terrain,
            EntityId highwayEdgeId, float splitT, float crossHalfLength, RoadKind crossRoadKind, bool quote,
            out CubicBezier3D[] preview, out RoadBuildUndoRecord undo, out RoadBuildFailure failure)
        {
            preview = null;
            undo = null; failure = RoadBuildFailure.InvalidTarget;
            if (!network.TryGetEdge(highwayEdgeId, out var highway) || highway.Kind != RoadKind.Highway ||
                highway.Elevation is not (RoadElevationMode.Ground or RoadElevationMode.Elevated) ||
                !(splitT > 0 && splitT < 1 && float.IsFinite(crossHalfLength) && crossHalfLength > 0) ||
                (byte)crossRoadKind > (byte)RoadKind.Avenue) return false;
            var center = highway.Curve.Evaluate(splitT);
            var dir = XZ(highway.Curve.Tangent(splitT)).Normalized;
            Vec2 normal = dir.PerpLeft;
            float s = highway.Curve.ClosestPoint(XZ(center), out _, out _);
            bool over = highway.Elevation == RoadElevationMode.Ground;
            float y = over ? center.Y + 5f : terrain?.SampleHeight(center.X, center.Z) ?? center.Y - 5f;
            float gap = Math.Abs(center.Y - y);
            if (!over && center.Y - y < MinVerticalClearance) { failure = RoadBuildFailure.InsufficientClearance; return false; }
            float run = Math.Max(55, gap / .08f);
            if (s <= run + 1 || highway.Length - s <= run + 1 || crossHalfLength < 12) { failure = RoadBuildFailure.TooShort; return false; }
            float t0 = highway.Curve.ParameterAtDistance(s - run), t1 = highway.Curve.ParameterAtDistance(s + run);
            var positions = new Vec3[6];
            positions[0] = highway.Curve.Evaluate(t0); positions[1] = highway.Curve.Evaluate(t1);
            float side = crossHalfLength * .65f;
            positions[2] = Cross(-crossHalfLength); positions[3] = Cross(-side);
            positions[4] = Cross(side); positions[5] = Cross(crossHalfLength);
            var layout = new (int From, int To, RoadKind Kind, RoadElevationMode Mode)[]
            {
                (2,3,crossRoadKind,over?RoadElevationMode.Elevated:RoadElevationMode.Ground),
                (3,4,crossRoadKind,over?RoadElevationMode.Elevated:RoadElevationMode.Ground),
                (4,5,crossRoadKind,over?RoadElevationMode.Elevated:RoadElevationMode.Ground),
                (0,3,RoadKind.HighwayRamp,RoadElevationMode.Elevated),(3,1,RoadKind.HighwayRamp,RoadElevationMode.Elevated),
                (1,4,RoadKind.HighwayRamp,RoadElevationMode.Elevated),(4,0,RoadKind.HighwayRamp,RoadElevationMode.Elevated)
            };
            var curves = new CubicBezier3D[layout.Length];
            var candidates = new List<EntityId>();
            var hits = new List<CurveIntersection>();
            for (int i = 0; i < layout.Length; i++)
            {
                var leg = layout[i];
                var curve = CubicBezier3D.Line(positions[leg.From], positions[leg.To]);
                curves[i] = curve;
                var profile = RoadProfile.Get(leg.Kind);
                failure = Shape(curve, profile);
                if (failure != RoadBuildFailure.None) return false;
                var box = curve.ComputeBounds2D(profile.HalfWidth);
                float limit = Math.Min(network.WorldSize, terrain?.WorldSize ?? network.WorldSize);
                if (box.MinX < 0 || box.MinZ < 0 || box.MaxX > limit || box.MaxZ > limit)
                { failure = RoadBuildFailure.OutOfBounds; return false; }
                network.QueryEdgesInBounds(box, candidates);
                foreach (var id in candidates)
                {
                    network.TryGetEdge(id, out var other);
                    FindIntersectionsXZ(curve, other.Curve, hits);
                    foreach (var h in hits)
                    {
                        if (h.VerticalGap >= MinVerticalClearance || id == highway.Id &&
                            leg.Kind == RoadKind.HighwayRamp && (h.TA < EndTolerance || h.TA > 1 - EndTolerance)) continue;
                        failure = RoadBuildFailure.InsufficientClearance; return false;
                    }
                }
            }
            if (quote)
            {
                preview = curves;
                failure = RoadBuildFailure.None;
                return true;
            }
            RoadBuildUndoRecord record = null;
            network.Execute(n =>
            {
                record = new RoadBuildUndoRecord(n);
                var ids = new EntityId[positions.Length];
                for (int i = 0; i < ids.Length; i++) ids[i] = n.AddNode(positions[i]);
                Replace(n, highway, new List<(float, EntityId)> { (t0, ids[0]), (t1, ids[1]) });
                for (int i = 0; i < layout.Length; i++)
                {
                    var leg = layout[i];
                    n.AddEdge(ids[leg.From], ids[leg.To], curves[i], leg.Kind, leg.Mode);
                }
                if (!over && terrain != null)
                {
                    var edits = new List<HeightEdit>();
                    TerrainCutAndFill.ApplyRoadGrading(terrain, positions.AsSpan(2, 4), RoadProfile.Get(crossRoadKind).HalfWidth, 2, edits);
                    n.AttachGrading(terrain, new TerrainPatchDiff(edits));
                }
            });
            undo = record; failure = RoadBuildFailure.None; return true;

            Vec3 Cross(float offset)
            {
                var p = XZ(center) + normal * offset;
                return new Vec3(p.X, !over && terrain != null ? terrain.SampleHeight(p.X, p.Z) : y, p.Z);
            }
        }
    }
}
