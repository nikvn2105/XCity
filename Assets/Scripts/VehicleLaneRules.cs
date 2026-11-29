using System;

namespace XCity
{
    internal static class VehicleLaneRules
    {
        internal const float BusTurnEntry = 0.22f;
        internal const float BusTurnExit = 0.78f;

        // Direction indices are W, E, S, N. The right lane is nearest the curb.
        internal static bool AvenueOuterLane(bool current, int heading, int turn) => turn switch
        {
            -1 => current,
            _ when turn == heading => current,
            _ when turn == (heading ^ 1) => false,
            _ => turn == (heading switch { 0 => 3, 1 => 2, 2 => 0, _ => 1 })
        };

        internal static bool IsUTurn(int enter, int exit) => exit == (enter ^ 1);

        internal static float BusStopProgress(int enter, int exit) => IsUTurn(enter, exit) ? 0.12f : 0.5f;

        internal static bool BusCrossing(float progress) => progress >= BusTurnEntry && progress < BusTurnExit;

        internal static bool YieldsToCrossingBus(bool sameCell, float approachingProgress) =>
            sameCell ? approachingProgress < BusTurnEntry : approachingProgress >= 0.60f;

        // Before and after the crossing the bus occupies only its respective lane.
        internal static int BusLaneHeading(int enter, int exit, float progress) =>
            progress < BusTurnEntry ? enter : exit;

        internal static bool BusWaitsForTraffic(bool sameCell, bool exitCell, int exitHeading, int otherHeading,
            float otherProgress, float exitClearance) =>
            (sameCell && BusCrossing(otherProgress)) ||
            (exitCell && otherHeading == exitHeading && otherProgress < exitClearance);

        internal static int VisibleCarCount(int roadCount, int developed, long summedTraffic, int limit)
        {
            if (roadCount < 2 || limit <= 0) return 0;
            int ambient = Math.Min(8, (developed + 7) / 8);
            long commuters = (summedTraffic + 224) / 450;
            return (int)Math.Min(Math.Min(roadCount, limit), ambient + commuters);
        }

        internal static int CarSpawnWeight(int traffic) => 1 + Math.Min(20, traffic / 20);

        // In/Out encode travel headings, not the sides of the square tile.
        public static bool BlocksAcrossCell(int exit, int otherEnter, int otherExit, float progress, float otherProgress) =>
            otherExit != exit && otherEnter != (exit ^ 1) &&
            progress < 0.42f && otherProgress >= 0.25f && otherProgress <= 0.78f;

        // In a two-leg bend, a car leaving toward the approach uses the other lane.
        public static bool BlocksEntry(int approach, int otherEnter, int otherExit, float progress, float otherProgress, int connections) =>
            otherEnter != approach && otherEnter != (approach ^ 1) &&
            !(otherExit == (approach ^ 1) && connections == ((1 << (otherEnter ^ 1)) | (1 << otherExit))) &&
            1f - progress < 0.38f && otherProgress >= 0.12f && otherProgress <= 0.88f;

        // Spawn on the bend itself using the heading from its other connected side.
        public static int SpawnHeading(int exit, int connections, int degree)
        {
            if (degree != 2) return exit;
            for (int side = 0; side < 4; side++)
                if (side != exit && (connections & (1 << side)) != 0)
                    return side ^ 1;
            return exit;
        }
    }
}
