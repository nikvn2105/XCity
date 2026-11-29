using System;
using System.Collections.Generic;

namespace XCity
{
    internal static class RailGraph
    {
        internal const float PlatformOffset = 0.75f;
        internal const float CrossingClearance = 1.23f;

        internal static int FirstCrossingStep(float position) => (int)Math.Ceiling(position - CrossingClearance);
        internal static int LastCrossingStep(float position) => (int)Math.Floor(position + CrossingClearance);

        internal static RoadConnections Direction(int from, int to, int size) =>
            Direction(to / size - from / size, to % size - from % size);

        internal static bool TryParallel(IReadOnlyList<(int X, int Z)> track, List<(int X, int Z)> parallel)
        {
            parallel.Clear();
            if (track == null || track.Count < 2) return false;
            var primary = new HashSet<(int, int)>(track);
            var seen = new HashSet<(int, int)>();
            for (int i = 1; i < track.Count; i++)
            {
                var start = track[i - 1];
                var end = track[i];
                int dx = end.X - start.X, dz = end.Z - start.Z;
                if (Direction(dx, dz) == RoadConnections.None) return false;
                var a = (X: start.X - dz, Z: start.Z + dx);
                var b = (X: end.X - dz, Z: end.Z + dx);
                if (i > 1)
                {
                    var before = track[i - 2];
                    int prevX = start.X - before.X, prevZ = start.Z - before.Z;
                    if (prevX != dx || prevZ != dz) a = (a.X - prevZ, a.Z + prevX);
                }
                if (i + 1 < track.Count)
                {
                    var after = track[i + 1];
                    int nextX = after.X - end.X, nextZ = after.Z - end.Z;
                    if (nextX != dx || nextZ != dz) b = (b.X - nextZ, b.Z + nextX);
                }
                int length = (b.X - a.X) * dx + (b.Z - a.Z) * dz;
                if (length < 0 || (parallel.Count > 0 && parallel[parallel.Count - 1] != a)) return false;
                for (int step = parallel.Count == 0 ? 0 : 1; step <= length; step++)
                {
                    var tile = (a.X + step * dx, a.Z + step * dz);
                    if (primary.Contains(tile) || !seen.Add(tile)) return false;
                    parallel.Add(tile);
                }
            }
            return parallel.Count >= 2;
        }

        internal static bool TouchesCrossing(IReadOnlyList<int> crossings, float start, float end)
        {
            int min = FirstCrossingStep(Math.Min(start, end)), max = LastCrossingStep(Math.Max(start, end));
            foreach (int tile in crossings)
                if (tile >= min && tile <= max) return true;
            return false;
        }

        internal static float StopBeforeCrossing(IReadOnlyList<int> crossings, float start, float end)
        {
            bool forward = end >= start;
            foreach (int junction in crossings)
            {
                if (forward && junction >= start)
                    end = Math.Max(start, Math.Min(end, junction - CrossingClearance - 0.001f));
                else if (!forward && junction <= start)
                    end = Math.Min(start, Math.Max(end, junction + CrossingClearance + 0.001f));
            }
            return end;
        }

        internal static RoadConnections Direction(int dx, int dz) => (dx, dz) switch
        {
            (-1, 0) => RoadConnections.West,
            (1, 0) => RoadConnections.East,
            (0, -1) => RoadConnections.South,
            (0, 1) => RoadConnections.North,
            _ => RoadConnections.None
        };

        internal static int Step(int direction, int size) =>
            direction switch { 0 => -size, 1 => size, 2 => -1, _ => 1 };

        internal static RoadConnections Opposite(RoadConnections direction) =>
            (RoadConnections)((((int)direction & 5) << 1) | (((int)direction & 10) >> 1));

        internal static bool TryAppendPath(int from, int to, int size, Func<int, RoadConnections> links,
            HashSet<int> unavailable, List<int> path, int limit)
        {
            if (from == to || unavailable.Contains(to)) return false;
            var previous = new Dictionary<int, int> { [from] = -1 };
            var queue = new Queue<int>();
            queue.Enqueue(from);
            while (queue.Count != 0 && previous.Count <= 20000)
            {
                int cell = queue.Dequeue();
                var exits = links(cell);
                for (int d = 0; d < 4; d++)
                {
                    if (((int)exits & (1 << d)) == 0) continue;
                    int next = cell + Step(d, size);
                    if (unavailable.Contains(next) || !previous.TryAdd(next, cell)) continue;
                    if (next != to) { queue.Enqueue(next); continue; }
                    int start = path.Count;
                    for (int at = to; at != from; at = previous[at])
                    {
                        if (path.Count >= limit) return false;
                        path.Add(at);
                    }
                    path.Reverse(start, path.Count - start);
                    return true;
                }
            }
            return false;
        }
    }
}
