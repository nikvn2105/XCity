using System;

namespace XCity
{
    internal static class VehicleLaneRules
    {
        internal const float BusTurnEntry = 0.22f;
        internal const float BusTurnExit = 0.78f;
        internal const float BusBayCurb = 0.447f;
        internal const float BusBayParkingOffset = 0.313f;
        internal const float BusBayPassingOffset = 0.065f;
        internal const float BusBayTaperStart = 0.08f;
        internal const float BusBayFullStart = 0.14f;

        internal static bool IsBusBayOnRight(RoadConnections side, int heading) =>
            side == (RoadConnections)(1 << RightOf(heading));

        internal static float BusBayDepthAt(float progress) =>
            Math.Max(0f, Math.Min(1f, (Math.Min(progress, 1f - progress) - BusBayTaperStart) /
                (BusBayFullStart - BusBayTaperStart)));

        internal static (float Offset, float Slope) BusBayLane(float t, float entry, float exit, bool parking)
        {
            float edge = t < 0.5f ? entry : exit;
            float target = parking ? BusBayParkingOffset : BusBayPassingOffset;
            float direction = t < 0.5f ? 1f : -1f;
            float ramp = Math.Max(0f, Math.Min(1f, 2f * Math.Min(t, 1f - t)));
            float change = target - edge;
            return (edge + change * ramp * ramp * (3f - 2f * ramp),
                change * 12f * direction * ramp * (1f - ramp));
        }

        internal static bool BlocksLaneWhileBoarding(bool parkedInBay) => !parkedInBay;

        internal const float AvenuePassEnd = 0.86f;

        internal static bool CanStartAvenuePass(float progress) => progress <= 0.55f;

        internal static int RightOf(int heading) => heading switch { 0 => 3, 1 => 2, 2 => 0, _ => 1 };

        internal static float AvenuePassProgress(float progress, float start) =>
            Math.Max(0f, Math.Min(1f, (progress - start) / (AvenuePassEnd - start)));

        // Offsets are fractions of a tile. The rightmost street position keeps the bus inside the curb.
        internal static float StreetBusCurbBlend(float progress, float stop)
        {
            float ramp = progress <= stop ? progress / stop : (1f - progress) / (1f - stop);
            ramp = Math.Max(0f, Math.Min(1f, ramp));
            return ramp * ramp * (3f - 2f * ramp);
        }

        internal static bool IsAvenuePassGapClear(float gap, float clearance) => Math.Abs(gap) >= clearance;

        // Direction indices are W, E, S, N. The right lane is nearest the curb.
        internal static bool AvenueOuterLane(bool current, int heading, int turn) => turn switch
        {
            -1 => current,
            _ when turn == heading => current,
            _ when turn == (heading ^ 1) => false,
            _ => turn == RightOf(heading)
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
