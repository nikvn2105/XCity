using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum UtilityLineKind : byte { WaterPipe, PowerLine }
    public enum UtilityAnchorKind : byte { None, RoadNode, RoadEdge, Building, LineStart, LineEnd }

    internal readonly struct UtilityAnchor
    {
        internal readonly UtilityAnchorKind Kind;
        internal readonly EntityId Entity;
        internal readonly int LineId;

        internal UtilityAnchor(UtilityAnchorKind kind, EntityId entity = default, int lineId = 0) =>
            (Kind, Entity, LineId) = (kind, entity, lineId);
    }

    internal sealed class UtilityLineV2
    {
        internal const float MinimumLength = 2;
        internal const float MaximumLength = 16_000;
        private readonly Vec3[] _points;
        internal int Id { get; }
        internal UtilityLineKind Kind { get; }
        internal UtilityAnchor Start { get; }
        internal UtilityAnchor End { get; }
        internal float Length { get; }
        internal int PointCount => _points.Length;
        internal Vec3 Point(int i) => _points[i];

        internal UtilityLineV2(int id, UtilityLineKind kind, UtilityAnchor start, UtilityAnchor end, Vec3[] points, float length) =>
            (Id, Kind, Start, End, _points, Length) = (id, kind, start, end, points, length);

        // A utility corridor carries a single service without pavement or traffic infrastructure.
        // Even after the street upkeep discount (0.0375/m), pipe and wire stay cheaper at 0.01/m and 0.02/m.
        internal static int Price(UtilityLineKind kind, float length) =>
            (int)Math.Ceiling(Math.Round(length, 2) * (kind == UtilityLineKind.WaterPipe ? 2 : 3));

        internal int Upkeep => ((int)Math.Round(Length * 100.0) * (Kind == UtilityLineKind.WaterPipe ? 1 : 2) + 9999) / 10000;

        internal static float Distance(Vec3 a, Vec3 b) => Vec2.Distance(new Vec2(a.X, a.Z), new Vec2(b.X, b.Z));

        internal float DistanceSquared(Vec2 point)
        {
            float best = float.PositiveInfinity;
            for (int i = 1; i < PointCount; i++)
            {
                var a = Point(i - 1);
                var b = Point(i);
                var offset = point - new Vec2(a.X, a.Z);
                var span = new Vec2(b.X - a.X, b.Z - a.Z);
                float t = span.LengthSq > 0 ? Math.Clamp(Vec2.Dot(offset, span) / span.LengthSq, 0, 1) : 0;
                best = Math.Min(best, (offset - span * t).LengthSq);
            }
            return best;
        }

        internal Vec3 Midpoint()
        {
            float remaining = Length * .5f;
            for (int i = 1; i < PointCount; i++)
            {
                float length = Distance(Point(i - 1), Point(i));
                if (length > 0 && remaining <= length) return Vec3.Lerp(Point(i - 1), Point(i), remaining / length);
                remaining -= length;
            }
            return Point(PointCount - 1);
        }
    }

    [Serializable]
    public struct SavedUtilityAnchor
    {
        public UtilityAnchorKind Kind;
        public SavedId Entity;
        public int LineId;

        internal SavedUtilityAnchor(UtilityAnchor anchor) => (Kind, Entity, LineId) = (anchor.Kind, new SavedId(anchor.Entity), anchor.LineId);
        internal UtilityAnchor Value => new UtilityAnchor(Kind, Entity.Value, LineId);
    }

    [Serializable]
    public struct SavedUtilityLine
    {
        public int Id;
        public UtilityLineKind Kind;
        public SavedUtilityAnchor Start, End;
        public SavedPoint[] Points;
    }

    public sealed partial class UtilitiesV2
    {
        private const float TapTolerance = .35f;
        private readonly SortedList<int, UtilityLineV2> _lines = new SortedList<int, UtilityLineV2>();
        private readonly List<EntityId> _snapHits = new List<EntityId>(), _snapApproaches = new List<EntityId>();
        private int _nextLineId = 1;
        internal int LineVersion { get; private set; }
        internal int LineCount => _lines.Count;
        internal UtilityLineV2 LineAt(int index) => _lines.Values[index];
        internal void CopyLinesTo(UtilitiesV2 target)
        {
            target._lines.Clear();
            foreach (var line in _lines) target._lines.Add(line.Key, line.Value);
            target.LineVersion = LineVersion;
        }
        internal bool TryGetLine(int id, out UtilityLineV2 line) => _lines.TryGetValue(id, out line);

        internal bool TrySnapLine(UtilityLineKind kind, Vec3 near, float radius, out UtilityAnchor anchor, out Vec3 snapped)
        {
            var point = new Vec2(near.X, near.Z);
            var target = default(UtilityAnchor);
            var position = near;
            float best = radius * radius;
            var reach = new Vec2(radius, radius);
            _buildings.QueryBuildings(Bounds2D.FromCenterExtents(point, reach), _snapHits);
            foreach (var id in _snapHits)
            {
                ref var building = ref _buildings.GetSimulationRef(id);
                if (UtilityCatalog.Kind(Facts(building)) == UtilityKind.None) continue;
                Consider(new UtilityAnchor(UtilityAnchorKind.Building, id), building.Position,
                    building.Footprint.ContainsPoint(point) ? 0 : Vec2.DistanceSq(point, building.Footprint.Center));
            }
            for (int i = 0; i < LineCount; i++)
            {
                var line = LineAt(i);
                if (line.Kind != kind) continue;
                ConsiderPoint(new UtilityAnchor(UtilityAnchorKind.LineStart, lineId: line.Id), line.Point(0));
                ConsiderPoint(new UtilityAnchor(UtilityAnchorKind.LineEnd, lineId: line.Id), line.Point(line.PointCount - 1));
            }
            _roads.QueryNodesInRadius(point, radius, _snapHits);
            foreach (var id in _snapHits)
            {
                if (!_roads.TryGetNode(id, out var node)) continue;
                _roads.GetConnectedEdges(id, _snapApproaches);
                foreach (var approach in _snapApproaches)
                    if (_roads.TryGetEdge(approach, out var edge) && Conducts(edge.Kind))
                    {
                        ConsiderPoint(new UtilityAnchor(UtilityAnchorKind.RoadNode, id), node.Position);
                        break;
                    }
            }
            if (target.Kind == UtilityAnchorKind.None)
            {
                _roads.QueryEdgesInRadius(point, radius, _snapHits);
                foreach (var id in _snapHits)
                {
                    if (!_roads.TryGetEdge(id, out var edge) || !Conducts(edge.Kind) || edge.Elevation == RoadElevationMode.Tunnel) continue;
                    edge.Curve.ClosestPoint(point, out float t, out float distance);
                    Consider(new UtilityAnchor(UtilityAnchorKind.RoadEdge, id), edge.Curve.Evaluate(t), distance);
                }
            }
            anchor = target;
            snapped = new SavedPoint(position).Value;
            return target.Kind != UtilityAnchorKind.None;

            void ConsiderPoint(UtilityAnchor candidate, Vec3 p) => Consider(candidate, p, Vec2.DistanceSq(point, new Vec2(p.X, p.Z)));

            void Consider(UtilityAnchor candidate, Vec3 p, float distanceSquared)
            {
                if (distanceSquared >= best) return;
                best = distanceSquared;
                target = candidate;
                position = p;
            }
        }

        internal bool TryResolveAnchor(UtilityLineKind kind, UtilityAnchor anchor, Vec3 near, out Vec3 point)
        {
            point = default;
            switch (anchor.Kind)
            {
                case UtilityAnchorKind.RoadNode:
                    if (!_roads.TryGetNode(anchor.Entity, out var node) || !SameTap(node.Position, near)) return false;
                    point = node.Position;
                    return true;
                case UtilityAnchorKind.RoadEdge:
                    return TryRoadTap(anchor.Entity, near, out _, out point);
                case UtilityAnchorKind.Building:
                    if (!_buildings.TryGet(anchor.Entity, out var building) || UtilityCatalog.Kind(Facts(building)) == UtilityKind.None ||
                        !SameTap(building.Position, near)) return false;
                    point = building.Position;
                    return true;
                case UtilityAnchorKind.LineStart:
                case UtilityAnchorKind.LineEnd:
                    if (!TryGetLine(anchor.LineId, out var line) || line.Kind != kind) return false;
                    point = line.Point(anchor.Kind == UtilityAnchorKind.LineStart ? 0 : line.PointCount - 1);
                    return true;
                default:
                    return false;
            }
        }

        private static bool SameTap(Vec3 a, Vec3 b) =>
            Vec2.DistanceSq(new Vec2(a.X, a.Z), new Vec2(b.X, b.Z)) <= TapTolerance * TapTolerance;

        private bool TryRoadTap(EntityId id, Vec3 position, out RoadEdge edge, out Vec3 point)
        {
            var flat = new Vec2(position.X, position.Z);
            if (_roads.TryGetEdge(id, out edge) && Project(edge, out point)) return true;

            // An intersection can replace the original edge with children. The physical tap stays in place.
            _roads.QueryEdgesInRadius(flat, TapTolerance, _near);
            foreach (var candidate in _near)
                if (candidate != id && _roads.TryGetEdge(candidate, out edge) && Project(edge, out point) &&
                    MathF.Abs(point.Y - position.Y) <= TapTolerance) return true;
            edge = default;
            point = default;
            return false;

            bool Project(RoadEdge road, out Vec3 projected)
            {
                projected = default;
                if (!Conducts(road.Kind)) return false;
                road.Curve.ClosestPoint(flat, out float t, out float distance);
                if (distance > TapTolerance * TapTolerance) return false;
                projected = road.Curve.Evaluate(t);
                return true;
            }
        }

        internal UtilityLineV2 QuoteLine(UtilityLineKind kind, UtilityAnchor start, UtilityAnchor end, IReadOnlyList<Vec3> points)
        {
            if (_nextLineId == int.MaxValue || points == null || points.Count < 2 || !ValidKind(kind) ||
                !ValidAnchor(start, _nextLineId) || !ValidAnchor(end, _nextLineId) ||
                !ValidPoint(points[0]) || !ValidPoint(points[points.Count - 1]) ||
                !TryResolveAnchor(kind, start, points[0], out var from) ||
                !TryResolveAnchor(kind, end, points[points.Count - 1], out var to)) return null;
            var path = new Vec3[points.Count];
            path[0] = new SavedPoint(from).Value;
            for (int i = 1; i < path.Length - 1; i++)
            {
                if (!ValidPoint(points[i])) return null;
                path[i] = new SavedPoint(points[i]).Value;
            }
            path[path.Length - 1] = new SavedPoint(to).Value;
            return MakeLine(_nextLineId, kind, start, end, path);
        }

        internal bool AddLine(UtilityLineV2 line)
        {
            if (_lines.ContainsKey(line.Id)) return false;
            _lines.Add(line.Id, line);
            // A dangling reference in a loaded city must never pick up a newly built line.
            _nextLineId = Math.Max(_nextLineId, 1 + Math.Max(line.Id, Math.Max(line.Start.LineId, line.End.LineId)));
            LineVersion++;
            return true;
        }

        internal bool RemoveLine(UtilityLineV2 line)
        {
            if (!TryGetLine(line.Id, out var current) || current != line) return false;
            _lines.Remove(line.Id);
            LineVersion++;
            return true;
        }

        internal SavedUtilityLine[] CaptureLines()
        {
            var saves = new SavedUtilityLine[LineCount];
            for (int i = 0; i < saves.Length; i++)
            {
                var line = LineAt(i);
                var points = new SavedPoint[line.PointCount];
                for (int p = 0; p < points.Length; p++) points[p] = new SavedPoint(line.Point(p));
                saves[i] = new SavedUtilityLine { Id = line.Id, Kind = line.Kind, Points = points,
                    Start = new SavedUtilityAnchor(line.Start), End = new SavedUtilityAnchor(line.End) };
            }
            return saves;
        }

        internal bool RestoreLines(SavedUtilityLine[] saves)
        {
            foreach (var saved in saves ?? Array.Empty<SavedUtilityLine>())
            {
                var start = saved.Start.Value;
                var end = saved.End.Value;
                if (saved.Id <= 0 || saved.Id == int.MaxValue || !ValidKind(saved.Kind) || saved.Points == null ||
                    !ValidAnchor(start, saved.Id) || !ValidAnchor(end, saved.Id)) return false;
                var line = MakeLine(saved.Id, saved.Kind, start, end, Array.ConvertAll(saved.Points, p => p.Value));
                if (line == null || !AddLine(line)) return false;
            }
            for (int i = 0; i < LineCount; i++)
            {
                var line = LineAt(i);
                if ((TryGetLine(line.Start.LineId, out var start) && start.Kind != line.Kind) ||
                    (TryGetLine(line.End.LineId, out var end) && end.Kind != line.Kind)) return false;
            }
            return true;
        }

        private UtilityLineV2 MakeLine(int id, UtilityLineKind kind, UtilityAnchor start, UtilityAnchor end, Vec3[] path)
        {
            if (path.Length < 2 || !ValidPoint(path[0])) return null;
            float length = 0;
            for (int i = 1; i < path.Length; i++)
            {
                if (!ValidPoint(path[i])) return null;
                length += UtilityLineV2.Distance(path[i - 1], path[i]);
            }
            // Bound long or malicious paths before calculating a price or drawing their supports.
            return length >= UtilityLineV2.MinimumLength && length <= UtilityLineV2.MaximumLength
                ? new UtilityLineV2(id, kind, start, end, path, length) : null;
        }

        private bool ValidPoint(Vec3 p) => p.X >= 0 && p.X <= _buildings.Terrain.WorldSize &&
            p.Z >= 0 && p.Z <= _buildings.Terrain.WorldSize && float.IsFinite(p.Y);

        private static bool ValidKind(UtilityLineKind kind) => kind is UtilityLineKind.WaterPipe or UtilityLineKind.PowerLine;

        private static bool ValidAnchor(UtilityAnchor anchor, int owner) => anchor.Kind switch
        {
            UtilityAnchorKind.RoadNode or UtilityAnchorKind.RoadEdge or UtilityAnchorKind.Building => anchor.Entity.IsValid && anchor.LineId == 0,
            UtilityAnchorKind.LineStart or UtilityAnchorKind.LineEnd => !anchor.Entity.IsValid && anchor.LineId > 0 &&
                anchor.LineId < int.MaxValue && anchor.LineId != owner,
            _ => false
        };
    }
}
