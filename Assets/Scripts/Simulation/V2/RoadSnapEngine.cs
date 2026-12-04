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
        internal RoadSnapResult(RoadSnapKind kind, Vec3 pos, EntityId node = default, EntityId edge = default,
            float t = 0, Vec2 direction = default, Vec2 origin = default)
        {
            Kind = kind; Position = pos; TargetNode = node; TargetEdge = edge; EdgeT = t; Direction = direction;
            GuidelineOrigin = origin; HasGuideline = kind >= RoadSnapKind.Orthogonal;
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
        public RoadSnapResult Snap(RoadNetworkV2 network, Vec2 cursorXZ, Vec3? anchorStart = null,
            Vec2? anchorTangent = null, float parallelSpacing = 36f)
        {
            var best = new RoadSnapResult(RoadSnapKind.None, new Vec3(cursorXZ.X, anchorStart?.Y ?? 0, cursorXZ.Z));
            float nearest = float.PositiveInfinity;
            network.QueryNodesInRadius(cursorXZ, ExitRadius, _ids);
            foreach (var id in _ids)
            {
                network.TryGetNode(id, out var node);
                Consider(new RoadSnapResult(RoadSnapKind.Node, node.Position, node: id));
            }
            if (best.Kind != RoadSnapKind.None) return _last = best;
            network.QueryEdgesInRadius(cursorXZ, ExitRadius, _ids);
            foreach (var id in _ids)
            {
                network.TryGetEdge(id, out var e);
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
