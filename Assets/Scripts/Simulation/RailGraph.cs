using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    public struct RailCurveSpan
    {
        public float ax, az, cx, cz, bx, bz;
        public byte entry, exit;

        internal bool IsDefault => entry == 0 && exit == 0;
        internal RoadConnections Links => (RoadConnections)(entry | exit);

        internal bool IsValid(RoadConnections links) =>
            (entry == 0 || RoadCatalog.IsValid(RoadType.OneWay, (RoadConnections)entry)) &&
            (exit == 0 || RoadCatalog.IsValid(RoadType.OneWay, (RoadConnections)exit)) &&
            entry != exit && (Links & links) == Links &&
            Valid(ax) && Valid(az) && Valid(cx) && Valid(cz) && Valid(bx) && Valid(bz);

        private static bool Valid(float v) => v >= -0.75f && v <= 0.75f;

        internal (float X, float Z) At(float t)
        {
            float u = 1f - t;
            return (u * u * ax + 2 * u * t * cx + t * t * bx, u * u * az + 2 * u * t * cz + t * t * bz);
        }

        internal (float X, float Z) Tangent(float t) =>
            ((1 - t) * (cx - ax) + t * (bx - cx), (1 - t) * (cz - az) + t * (bz - cz));
    }

    internal static class RailGraph
    {
        // Split the same quadratic at actual grid boundaries so its render and motion spans meet exactly.
        internal static bool TryCurve(RoadSegment segment, int size,
            out List<(int X, int Z)> path, out RailCurveSpan[] spans)
        {
            path = new List<(int X, int Z)>();
            spans = null;
            if (!InMap(segment.ax, segment.az) || !InMap(segment.cx, segment.cz) ||
                !InMap(segment.bx, segment.bz) || !BendIsGentle(segment)) return false;
            if (!Split(segment, size, out path, out spans))
            {
                // A curve exactly through a grid corner needs a real middle cell for cardinal links.
                segment.cx += 0.035f;
                segment.cz -= 0.021f;
                if (!BendIsGentle(segment) || !Split(segment, size, out path, out spans)) return false;
            }
            return true;

            bool InMap(float x, float z) => x >= 0 && x < size && z >= 0 && z < size;
        }

        private static bool BendIsGentle(RoadSegment segment)
        {
            float ux = segment.cx - segment.ax, uz = segment.cz - segment.az;
            float vx = segment.bx - segment.cx, vz = segment.bz - segment.cz;
            float u2 = ux * ux + uz * uz, v2 = vx * vx + vz * vz;
            if (u2 < .25f || v2 < .25f) return false;
            float dot = ux * vx + uz * vz;
            float cross = Math.Abs(ux * vz - uz * vx);
            if (dot < -.35f * Math.Sqrt(u2 * v2)) return false;
            if (cross < .00001f) return true;
            float wx = vx - ux, wz = vz - uz;
            float w2 = wx * wx + wz * wz;
            float t = w2 > 0 ? Math.Max(0f, Math.Min(1f, -(ux * wx + uz * wz) / w2)) : 0f;
            float dx = ux + t * wx, dz = uz + t * wz;
            return 2f * Math.Pow(dx * dx + dz * dz, 1.5) / cross >= .85;
        }

        private static bool Split(RoadSegment segment, int size,
            out List<(int X, int Z)> path, out RailCurveSpan[] spans)
        {
            path = new List<(int X, int Z)>();
            spans = null;
            var cuts = new List<float> { 0f, 1f };
            AddCuts(segment.ax, segment.cx, segment.bx);
            AddCuts(segment.az, segment.cz, segment.bz);
            cuts.Sort();
            var starts = new List<float>();
            var ends = new List<float>();
            for (int i = 1; i < cuts.Count; i++)
            {
                float a = cuts[i - 1], b = cuts[i];
                if (b - a < .00001f) continue;
                var (x, z) = segment.At((a + b) * .5f);
                var cell = ((int)Math.Floor(x), (int)Math.Floor(z));
                if ((uint)cell.Item1 >= size || (uint)cell.Item2 >= size) return false;
                if (path.Count > 0)
                {
                    var prior = path[path.Count - 1];
                    if (prior == cell) { ends[ends.Count - 1] = b; continue; }
                    if (Direction(cell.Item1 - prior.X, cell.Item2 - prior.Z) == RoadConnections.None) return false;
                }
                path.Add(cell);
                starts.Add(a);
                ends.Add(b);
                if (path.Count > CitySimulation.MaxSegmentCells) return false;
            }
            if (path.Count < 2) return false;
            spans = new RailCurveSpan[path.Count];
            for (int i = 0; i < path.Count; i++)
            {
                var cell = path[i];
                float a = starts[i], b = ends[i];
                var p = segment.At(a);
                var q = segment.At(b);
                float tx = (1f - a) * (segment.cx - segment.ax) + a * (segment.bx - segment.cx);
                float tz = (1f - a) * (segment.cz - segment.az) + a * (segment.bz - segment.cz);
                float x = cell.X + .5f, z = cell.Z + .5f;
                var span = new RailCurveSpan
                {
                    ax = p.X - x, az = p.Z - z, bx = q.X - x, bz = q.Z - z,
                    cx = p.X + (b - a) * tx - x, cz = p.Z + (b - a) * tz - z,
                    entry = i == 0 ? (byte)0 : (byte)Direction(path[i - 1].X - cell.X, path[i - 1].Z - cell.Z),
                    exit = i == path.Count - 1 ? (byte)0 : (byte)Direction(path[i + 1].X - cell.X, path[i + 1].Z - cell.Z)
                };
                if (!span.IsValid(span.Links)) return false;
                spans[i] = span;
            }
            return true;

            void AddCuts(float a, float c, float b)
            {
                float aa = a - 2f * c + b, bb = 2f * (c - a);
                int low = (int)Math.Ceiling(Math.Min(a, Math.Min(c, b)));
                int high = (int)Math.Floor(Math.Max(a, Math.Max(c, b)));
                for (int edge = low; edge <= high; edge++)
                {
                    if (Math.Abs(aa) < .000001f)
                    {
                        if (Math.Abs(bb) > .000001f) Add((edge - a) / bb);
                        continue;
                    }
                    float discriminant = bb * bb - 4f * aa * (a - edge);
                    if (discriminant < 0f) continue;
                    float root = (float)Math.Sqrt(discriminant);
                    Add((-bb - root) / (2f * aa));
                    Add((-bb + root) / (2f * aa));
                }
                void Add(float t) { if (t > 0f && t < 1f) cuts.Add(t); }
            }
        }

        internal static bool TryJoinCurves(RailCurveSpan existing, RailCurveSpan next, out RailCurveSpan joined)
        {
            joined = default;
            if (existing.entry != 0 && existing.exit != 0 || next.entry != 0 && next.exit != 0) return false;
            if (existing.entry == 0) existing = Reverse(existing);
            if (next.exit == 0) next = Reverse(next);
            if (existing.entry == next.exit) return false;

            float ax = existing.bx - existing.cx, az = existing.bz - existing.cz;
            float bx = next.cx - next.ax, bz = next.cz - next.az;
            if (ax * bx + az * bz < .85f * Math.Sqrt((ax * ax + az * az) * (bx * bx + bz * bz))) return false;
            float ux = existing.cx - existing.ax, uz = existing.cz - existing.az;
            float vx = next.bx - next.cx, vz = next.bz - next.cz;
            float cross = ux * vz - uz * vx;
            float k = Math.Abs(cross) > .00001f ?
                ((next.bx - existing.ax) * vz - (next.bz - existing.az) * vx) / cross : 1f;
            joined = new RailCurveSpan
            {
                ax = existing.ax, az = existing.az, bx = next.bx, bz = next.bz,
                cx = Math.Abs(cross) > .00001f ? existing.ax + k * ux : (existing.ax + next.bx) * .5f,
                cz = Math.Abs(cross) > .00001f ? existing.az + k * uz : (existing.az + next.bz) * .5f,
                entry = existing.entry, exit = next.exit
            };
            return k > 0f && joined.IsValid(joined.Links);

            static RailCurveSpan Reverse(RailCurveSpan span)
            {
                (span.ax, span.bx) = (span.bx, span.ax);
                (span.az, span.bz) = (span.bz, span.az);
                (span.entry, span.exit) = (span.exit, span.entry);
                return span;
            }
        }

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
