using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    // Shared positioning rules for cars and walkers. Their route and occupancy remain cell based.
    internal readonly struct CurvedRoadMotion
    {
        private readonly RoadCurveCell _span;
        private readonly StreetPass _pass;
        private readonly RoadEndPass _end;
        private readonly bool _reverse, _joinStart, _joinEnd;
        private readonly float _offset, _startOffset, _endOffset, _cellSize;

        private CurvedRoadMotion(RoadCurveCell span, bool reverse, bool joinStart, bool joinEnd, float offset, float enterOffset, float exitOffset, float cellSize)
        {
            _pass = default;
            _end = default;
            _span = span; _reverse = reverse; _joinStart = joinStart; _joinEnd = joinEnd;
            _offset = reverse ? -offset : offset;
            _startOffset = reverse ? -exitOffset : enterOffset;
            _endOffset = reverse ? -enterOffset : exitOffset;
            _cellSize = cellSize;
        }

        private CurvedRoadMotion(RoadEndPass end, float cellSize) : this()
        {
            _end = end;
            _cellSize = cellSize;
        }

        internal bool OnEndJoin => _end.Join != null;
        internal string Kind => _end.Join != null ? "end" : _pass.First != null ? "street" : _cellSize > 0f ? "span" : "none";
        internal RoadEndPass EndPass => _end;

        // A vehicle crossing a tile of a shared road-end surface.
        internal static CurvedRoadMotion ForEndPass(RoadEndPass pass, float cellSize) =>
            new CurvedRoadMotion(pass, cellSize);

        private CurvedRoadMotion(StreetPass pass, float offset, float cellSize) : this()
        {
            _pass = pass;
            _offset = offset;
            _cellSize = cellSize;
        }

        internal float Length => (_end.Join != null ? _end.Length :
            _pass.First != null ? _pass.Length : _span.End - _span.Start) * _cellSize;

        internal static bool TryCreate(CitySimulation city, Vector2Int cell, int incoming, int outgoing,
            float side, float enterSide, float exitSide, float cellSize, IReadOnlyList<int> route,
            int routeIndex, ref RoutedStreetLane cached, out CurvedRoadMotion motion,
            RoadPoint? gridEnter = null, RoadPoint? gridExit = null,
            RoadPoint? backEdge = null, RoadPoint? aheadEdge = null)
        {
            TryCreateOrdinary(city, cell, incoming, outgoing, side, enterSide, exitSide, cellSize, route,
                routeIndex, ref cached, out motion, out _);
            // A road-end tile carries the shared tapered surface; the car follows it and meets the
            // ordinary lane exactly where the tile hands over to a neighbour outside the join.
            int before = -1, after = -1;
            if (route != null && routeIndex >= 1 && routeIndex < route.Count && route[routeIndex - 1] == incoming &&
                route[routeIndex] == outgoing)
            {
                if (routeIndex >= 2) before = route[routeIndex - 2];
                if (routeIndex + 1 < route.Count) after = route[routeIndex + 1];
            }
            if (city.RoadCurves.TryEndPass(cell.x, cell.y, incoming, outgoing, side > RoadEndPass.StreetLane + .05f,
                before, after, out var end))
            {
                if (motion.HasPath) end = end.WithEnds(motion.TilePoint(0f), motion.TilePoint(1f));
                // An old grid road hands over to the plain grid lane where the patch ends.
                else if (gridEnter.HasValue && gridExit.HasValue) end = end.WithEnds(gridEnter.Value, gridExit.Value);
                // When the neighbouring tile uses grid motion, its edge can differ from this tile's spline.
                if (!motion.HasPath || backEdge.HasValue || aheadEdge.HasValue) end = city.RoadCurves.MatchNeighbourEnds(end, cell.x, cell.y, incoming, outgoing, side,
                    enterSide, exitSide, route, routeIndex, backEdge, aheadEdge);
                motion = ForEndPass(end, cellSize);
                return true;
            }
            return motion.HasPath;
        }

        private bool HasPath => _end.Join != null || _pass.First != null || _cellSize > 0f;

        private static bool TryCreateOrdinary(CitySimulation city, Vector2Int cell, int incoming, int outgoing,
            float side, float enterSide, float exitSide, float cellSize, IReadOnlyList<int> route,
            int routeIndex, ref RoutedStreetLane cached, out CurvedRoadMotion motion, out bool found)
        {
            motion = default;
            found = false;
            var geometry = city.RoadCurves;
            if (city.SegmentAt(cell.x, cell.y) == 0 || !geometry.TryGet(cell.x, cell.y, out var span)) return false;
            found = true;
            bool streetSurface = geometry.HasStreetSurface(cell.x, cell.y);
            if (streetSurface &&
                (geometry.TryThroughLane(cell.x, cell.y, incoming, outgoing, route, routeIndex, ref cached, out var pass) ||
                 geometry.TryStreetPass(cell.x, cell.y, incoming, outgoing, out pass)))
            {
                motion = new CurvedRoadMotion(pass, side, cellSize);
                return true;
            }
            if (!streetSurface && geometry.IsJunction(cell.x, cell.y)) return false;

            RoadPoint comeFrom = span.Center - RoadCurveGeometry.Step(incoming);
            RoadPoint goTo = span.Center + RoadCurveGeometry.Step(outgoing);
            bool forward = Matches(comeFrom, span.Previous, span.HasPrevious) && Matches(goTo, span.Next, span.HasNext);
            bool reverse = Matches(comeFrom, span.Next, span.HasNext) && Matches(goTo, span.Previous, span.HasPrevious);
            if (!forward && !reverse) return false;

            motion = new CurvedRoadMotion(span, !forward, geometry.JoinsGrid(span, span.Previous, span.HasPrevious),
                geometry.JoinsGrid(span, span.Next, span.HasNext), side, enterSide, exitSide, cellSize);
            return true;

            static bool Matches(RoadPoint expected, RoadPoint other, bool exists) =>
                !exists || (expected - other).LengthSquared == 0f;
        }

        internal void Evaluate(float progress, float lift, out Vector3 position, out Vector3 tangent)
        {
            progress = Mathf.Clamp01(progress);
            position = Point(progress, lift);
            tangent = Point(Mathf.Min(1f, progress + 0.02f), lift) -
                Point(Mathf.Max(0f, progress - 0.02f), lift);
        }

        internal RoadPoint TilePoint(float t) => _end.Join != null ? _end.Sample(t, out _) :
            _pass.First != null ? _pass.Sample(t, _offset) :
            _span.Sample(_reverse ? 1f - t : t, _offset, _joinStart, _joinEnd, _startOffset, _endOffset);

        private Vector3 Point(float t, float lift)
        {
            RoadPoint point = TilePoint(t);
            float x = point.X * _cellSize, z = point.Z * _cellSize;
            return new Vector3(x, WorldTerrain.SurfaceY(x, z, _cellSize) + lift, z);
        }

        // Join an in-cell arc to the same lane at the neighboring spline exit.
        internal static void MatchNeighbor(CitySimulation city, Vector2Int cell, int direction, bool entering,
            float laneOffset, float cellSize, ref Vector3 endpoint)
        {
            var geometry = city.RoadCurves;
            RoadPoint step = RoadCurveGeometry.Step(direction) * (entering ? -1f : 1f);
            if (geometry.IsJunction(cell.x, cell.y) && !geometry.HasStreetSurface(cell.x, cell.y))
            {
                RoadPoint shift = geometry.JunctionApproachShift(cell.x, cell.y, (int)step.X, (int)step.Z);
                if (shift.X != 0f)
                    endpoint.x = Mathf.Clamp(endpoint.x + shift.X * cellSize, cell.x * cellSize, (cell.x + 1) * cellSize);
                if (shift.Z != 0f)
                    endpoint.z = Mathf.Clamp(endpoint.z + shift.Z * cellSize, cell.y * cellSize, (cell.y + 1) * cellSize);
                return;
            }
            if (city.SegmentAt(cell.x, cell.y) == 0) return;
            int x = cell.x + (int)step.X, z = cell.y + (int)step.Z;
            if (!geometry.TryGet(x, z, out var span) || geometry.IsJunction(x, z) && !geometry.HasStreetSurface(x, z)) return;
            var center = new RoadPoint(cell.x + 0.5f, cell.y + 0.5f);
            bool atStart = span.HasPrevious && (span.Previous - center).LengthSquared == 0f;
            if (!atStart && (!span.HasNext || (span.Next - center).LengthSquared != 0f)) return;
            bool forward = entering != atStart;
            RoadPoint point = span.Sample(atStart ? 0f : 1f, forward ? laneOffset : -laneOffset, false, false);
            endpoint.x = point.X * cellSize;
            endpoint.z = point.Z * cellSize;
        }
    }
}
