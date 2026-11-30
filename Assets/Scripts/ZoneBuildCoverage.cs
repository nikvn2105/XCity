using System;

namespace XCity
{
    internal static class ZoneBuildCoverage
    {
        // Distance through uninterrupted buildable, empty tiles from a valid frontage.
        // Depth one is the current 1x1 tool. Wider tools may display deeper rows.
        internal static int Distance(int x, int z, int depth, Func<int, int, bool> open, Func<int, int, bool> frontage)
        {
            if (depth < 1 || !open(x, z)) return 0;
            if (frontage(x, z)) return 1;

            int best = depth + 1;
            Trace(1, 0);
            Trace(-1, 0);
            Trace(0, 1);
            Trace(0, -1);
            return best <= depth ? best : 0;

            void Trace(int dx, int dz)
            {
                for (int step = 1; step < depth && step + 1 < best; step++)
                {
                    int tx = x + dx * step, tz = z + dz * step;
                    if (!open(tx, tz)) return;
                    if (!frontage(tx, tz)) continue;
                    best = step + 1;
                    return;
                }
            }
        }
    }
}
