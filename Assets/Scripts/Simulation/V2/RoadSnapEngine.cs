using System;
using System.Collections.Generic;
using static XCity.V2.RoadIntersectionMath;

namespace XCity.V2
{
    public enum RoadSnapKind : byte { None, Node, Edge, Orthogonal, Straight, ParallelOffset, Guideline }
    public readonly struct RoadSnapResult
    {
        public readonly RoadSnapKind Kind;
        public readonly Vec3 Position;
        public readonly EntityId TargetNode, TargetEdge;
        public readonly float EdgeT;
        public readonly Vec2 Direction, GuidelineOrigin;
        public readonly bool HasGuideline;
        public readonly RoadElevationMode Elevation;
        public bool IsDeck => Elevation is RoadElevationMode.Elevated or RoadElevationMode.Bridge;
        internal RoadSnapResult(RoadSnapKind kind, Vec3 pos, EntityId node = default, EntityId edge = default,
            float t = 0, Vec2 direction = default, Vec2 origin = default, RoadElevationMode elevation = RoadElevationMode.Ground)
        {
            Kind = kind; Position = pos; TargetNode = node; TargetEdge = edge; EdgeT = t; Direction = direction;
            GuidelineOrigin = origin; HasGuideline = kind >= RoadSnapKind.Orthogonal; Elevation = elevation;
        }
    }

    public sealed class RoadSnapEngine
    {
        private readonly List<EntityId> _ids = new List<EntityId>(), _adjacent = new List<EntityId>();
        private RoadSnapResult _last;
        public float EnterRadius { get; }
        public float ExitRadius { get; }
        public RoadSnapEngine(float enterRadius = 6, float exitRadius = 8)
        {
            if (!(enterRadius > 0 && exitRadius > enterRadius)) throw new ArgumentOutOfRangeException(nameof(exitRadius));
            EnterRadius = enterRadius; ExitRadius = exitRadius;
        }
        public void Reset() => _last = default;

        // Pick the first road surface on the camera ray, up to the terrain hit.
        public bool TryPickRoad(RoadNetworkV2 network, Vec3 origin, Vec3 direction, float maxDistance, out RoadSnapResult result, bool tunnelsOnly = false)
        {
            result = default;
            var end = origin + direction * maxDistance;
            network.QueryEdgesInBounds(new Bounds2D(Math.Min(origin.X, end.X), Math.Min(origin.Z, end.Z),
                Math.Max(origin.X, end.X), Math.Max(origin.Z, end.Z)), _ids);
            float nearest = maxDistance;
            foreach (var id in _ids)
            {
                network.TryGetEdge(id, out var edge);
                if ((edge.Elevation == RoadElevationMode.Tunnel) != tunnelsOnly) continue;
                var curve = edge.Curve;
                var profile = RoadProfile.Get(edge);
                float width = profile.HalfWidth;
                int steps = Math.Max(1, (int)Math.Ceiling(curve.Length / 4));
                float previousT = 0;
                Mouth(0, out var left, out var right);
                for (int i = 1; i <= steps; i++)
                {
                    float t = curve.ParameterAtDistance(curve.Length * i / steps);
                    Mouth(t, out var nextLeft, out var nextRight);
                    float picked = -1;
                    if (Hit(left, right, nextLeft, out _, out float v)) picked = previousT + (t - previousT) * v;
                    if (Hit(right, nextLeft, nextRight, out float u, out v)) picked = previousT + (t - previousT) * (u + v);
                    if (picked >= 0)
                    {
                        var point = curve.Evaluate(picked);
                        float fromStart = Vec3.DistanceSq(point, curve.P0);
                        float fromEnd = Vec3.DistanceSq(point, curve.P3);
                        if (Math.Min(fromStart, fromEnd) <= EnterRadius * EnterRadius)
                        {
                            bool atStart = fromStart <= fromEnd;
                            float endpointT = atStart ? 0f : 1f;
                            result = new RoadSnapResult(RoadSnapKind.Node, atStart ? curve.P0 : curve.P3,
                                node: atStart ? edge.StartNode : edge.EndNode, edge: id, t: endpointT,
                                direction: XZ(curve.Tangent(endpointT)).Normalized, elevation: edge.Elevation);
                        }
                        else
                        {
                            result = new RoadSnapResult(RoadSnapKind.Edge, point, edge: id, t: picked,
                                direction: XZ(curve.Tangent(picked)).Normalized, elevation: edge.Elevation);
                        }
                    }
                    left = nextLeft; right = nextRight; previousT = t;
                }

                // The strip stops at the center of a rounded dead end. Test the rendered cap
                // at its actual height so a tap just past the center still reaches the node.
                bool rounded = profile.SidewalkWidth > 0 && edge.Elevation != RoadElevationMode.Bridge;
                ConsiderEnd(true, ref result);
                ConsiderEnd(false, ref result);

                void ConsiderEnd(bool atStart, ref RoadSnapResult candidate)
                {
                    if (Math.Abs(direction.Y) < 1e-6f) return;
                    var point = atStart ? curve.P0 : curve.P3;
                    float distance = (point.Y - origin.Y) / direction.Y;
                    // On overlapping caps at the same depth, prefer the nearer node
                    // instead of letting the spatial index's traversal order decide.
                    const float depthTolerance = .0001f;
                    bool tied = candidate.Kind == RoadSnapKind.Node && Math.Abs(distance - nearest) <= depthTolerance;
                    if (distance < 0 || distance > maxDistance || (!tied && distance > nearest)) return;
                    Vec2 delta = XZ(origin + direction * distance - point);
                    if (tied && delta.LengthSq >= XZ(origin + direction * distance - candidate.Position).LengthSq) return;
                    var node = atStart ? edge.StartNode : edge.EndNode;
                    float t = atStart ? 0 : 1;
                    var tangent = XZ(curve.Tangent(t)).Normalized;
                    if (delta.LengthSq > .01f)
                    {
                        if (!rounded || delta.LengthSq > width * width ||
                            Vec2.Dot(delta, tangent) * (atStart ? 1 : -1) > 0) return;
                        network.GetConnectedEdges(node, _adjacent);
                        if (_adjacent.Count != 1) return;
                    }
                    nearest = distance;
                    candidate = new RoadSnapResult(RoadSnapKind.Node, point, node, id, t, tangent, elevation: edge.Elevation);
                }

                void Mouth(float t, out Vec3 a, out Vec3 b)
                {
                    var p = curve.Evaluate(t);
                    var tangent = XZ(curve.Tangent(t)).Normalized;
                    var side = new Vec3(tangent.Z, 0, -tangent.X) * width;
                    a = p - side; b = p + side;
                }
            }
            return result.Kind != RoadSnapKind.None;

            bool Hit(Vec3 a, Vec3 b, Vec3 c, out float u, out float v)
            {
                var ab = b - a; var ac = c - a;
                var p = Vec3.Cross(direction, ac);
                float det = Vec3.Dot(ab, p);
                u = v = 0;
                if (Math.Abs(det) < 1e-6f) return false;
                var offset = origin - a;
                u = Vec3.Dot(offset, p) / det;
                var q = Vec3.Cross(offset, ab);
                v = Vec3.Dot(direction, q) / det;
                float distance = Vec3.Dot(ac, q) / det;
                if (u < -1e-5f || v < -1e-5f || u + v > 1 + 1e-5f || distance < 0 || distance >= nearest) return false;
                nearest = distance;
                return true;
            }
        }

        public RoadSnapResult Snap(RoadNetworkV2 network, Vec2 cursorXZ, Vec3? anchorStart = null,
            Vec2? anchorTangent = null, float parallelSpacing = 36f, bool groundOnly = false)
        {
            var best = new RoadSnapResult(RoadSnapKind.None, new Vec3(cursorXZ.X, anchorStart?.Y ?? 0, cursorXZ.Z));
            float nearest = float.PositiveInfinity;
            network.QueryNodesInRadius(cursorXZ, ExitRadius, _ids);
            foreach (var id in _ids)
            {
                network.TryGetNode(id, out var node);
                if (groundOnly)
                {
                    network.GetConnectedEdges(id, _adjacent);
                    bool ground = false;
                    foreach (var edgeId in _adjacent)
                        if (network.TryGetEdge(edgeId, out var edge) && edge.Elevation == RoadElevationMode.Ground) { ground = true; break; }
                    if (!ground) continue;
                }
                Consider(new RoadSnapResult(RoadSnapKind.Node, node.Position, node: id));
            }
            if (best.Kind != RoadSnapKind.None) return _last = best;
            network.QueryEdgesInRadius(cursorXZ, ExitRadius, _ids);
            foreach (var id in _ids)
            {
                network.TryGetEdge(id, out var e);
                if (groundOnly && e.Elevation != RoadElevationMode.Ground) continue;
                e.Curve.ClosestPoint(cursorXZ, out float t, out _);
                Consider(new RoadSnapResult(RoadSnapKind.Edge, e.Curve.Evaluate(t), edge: id, t: t, direction: XZ(e.Curve.Tangent(t)).Normalized));
            }
            if (best.Kind != RoadSnapKind.None) return _last = best;
            if (anchorStart.HasValue && anchorTangent.HasValue && anchorTangent.Value.LengthSq > 0)
            {
                Vec2 dir = anchorTangent.Value.Normalized;
                Line(RoadSnapKind.Orthogonal, anchorStart.Value, dir.PerpLeft);
                if (best.Kind == RoadSnapKind.None) Line(RoadSnapKind.Straight, anchorStart.Value, dir);
                if (best.Kind != RoadSnapKind.None) return _last = best;
                network.QueryEdgesInRadius(cursorXZ, parallelSpacing + ExitRadius, _ids);
                foreach (var id in _ids)
                {
                    network.TryGetEdge(id, out var e);
                    e.Curve.ClosestPoint(cursorXZ, out float t, out _);
                    var p = e.Curve.Evaluate(t);
                    dir = XZ(e.Curve.Tangent(t)).Normalized;
                    var normal = dir.PerpLeft;
                    var offset = normal * (parallelSpacing * Math.Sign(Vec2.Dot(cursorXZ - XZ(p), normal)));
                    var target = new Vec3(p.X + offset.X, p.Y, p.Z + offset.Z);
                    Consider(new RoadSnapResult(RoadSnapKind.ParallelOffset, target, edge: id, t: t, direction: dir, origin: XZ(target)));
                }
            }
            if (best.Kind != RoadSnapKind.None) return _last = best;
            network.QueryNodesInRadius(cursorXZ, Math.Max(36, parallelSpacing) + ExitRadius, _ids);
            foreach (var id in _ids)
            {
                network.TryGetNode(id, out var node);
                Line(RoadSnapKind.Guideline, node.Position, new Vec2(1, 0), id);
                Line(RoadSnapKind.Guideline, node.Position, new Vec2(0, 1), id);
                network.GetConnectedEdges(id, _adjacent);
                foreach (var edgeId in _adjacent)
                {
                    network.TryGetEdge(edgeId, out var e);
                    Line(RoadSnapKind.Guideline, node.Position, XZ(e.Curve.Tangent(id == e.StartNode ? 0 : 1)).Normalized, id);
                }
            }
            return _last = best;

            void Line(RoadSnapKind kind, Vec3 start, Vec2 dir, EntityId node = default)
            {
                if (dir.LengthSq == 0) return;
                Vec2 origin = XZ(start), p = origin + dir * Vec2.Dot(cursorXZ - origin, dir);
                Consider(new RoadSnapResult(kind, new Vec3(p.X, start.Y, p.Z), node: node, direction: dir, origin: origin));
            }
            void Consider(RoadSnapResult candidate)
            {
                bool held = candidate.Kind == _last.Kind && candidate.TargetNode == _last.TargetNode && candidate.TargetEdge == _last.TargetEdge;
                float d = Vec2.Distance(cursorXZ, XZ(candidate.Position));
                if (d > (held ? ExitRadius : EnterRadius)) return;
                float score = held ? d - ExitRadius : d;
                if (score >= nearest) return;
                nearest = score; best = candidate;
            }
        }
    }
}
