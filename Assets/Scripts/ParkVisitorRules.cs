using System;

namespace XCity
{
    internal static class ParkVisitorRules
    {
        internal const int MaxVisitors = 18;
        internal const int LowQualityVisitors = 4;

        // Parks quiet down after dusk. Plazas remain active for longer.
        private static readonly (int Minute, float Park, float Plaza)[] Attendance =
        {
            (0, 0f, .06f), (360, 0f, .06f), (510, .58f, .38f), (780, .72f, .55f),
            (990, 1f, .88f), (1140, .76f, 1f), (1260, .30f, .66f), (1380, .04f, .19f), (1440, 0f, .06f)
        };

        internal static int Target(int area, bool plaza, float minutes)
        {
            minutes = (minutes % 1440f + 1440f) % 1440f;
            int i = 1;
            while (minutes > Attendance[i].Minute) i++;
            var (start, parkLow, plazaLow) = Attendance[i - 1];
            var (end, parkHigh, plazaHigh) = Attendance[i];
            float t = (minutes - start) / (end - start);
            float blend = t * t * (3f - 2f * t);
            float factor = plaza ? plazaLow + (plazaHigh - plazaLow) * blend : parkLow + (parkHigh - parkLow) * blend;
            int full = Math.Min(plaza ? 6 : 5, 2 + area / 4);
            return (int)(factor * full + .5f);
        }

        // Read the same path arms used by the building renderer. The outward gate arm leads to the road.
        internal static int FindPath(CustomPark park, int destination, Span<int> path)
        {
            int start = Array.BinarySearch(park.Tiles, park.Gate);
            int goal = Array.BinarySearch(park.Tiles, destination);
            if (goal < 0) return 0;
            Span<int> parents = stackalloc int[CitySimulation.MaxCustomParkArea];
            Span<int> queue = stackalloc int[CitySimulation.MaxCustomParkArea];
            parents.Fill(-1);
            parents[start] = start;
            queue[0] = start;
            int count = 1;
            for (int head = 0; head < count && parents[goal] < 0; head++)
            {
                int from = queue[head];
                for (int i = 0; i < 4; i++)
                {
                    var side = (RoadConnections)(1 << i);
                    if ((park.Paths[from] & side) == 0) continue;
                    int to = Array.BinarySearch(park.Tiles, CustomPark.Neighbor(park.Tiles[from], side));
                    if (to < 0 || parents[to] >= 0) continue;
                    parents[to] = from;
                    queue[count++] = to;
                }
            }
            if (parents[goal] < 0) return 0;

            int length = 0;
            for (int at = goal; ; at = parents[at])
            {
                path[length++] = park.Tiles[at];
                if (at == start) break;
            }
            for (int i = 0; i < length / 2; i++)
                (path[i], path[length - i - 1]) = (path[length - i - 1], path[i]);
            return length;
        }
    }
}
