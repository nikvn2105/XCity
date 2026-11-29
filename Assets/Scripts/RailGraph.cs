using System;
using System.Collections.Generic;

namespace XCity
{
    internal static class RailGraph
    {
        internal const float PlatformOffset = 0.75f;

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
