using System;

namespace XCity.V2
{
    internal readonly struct DetailDrawDistances
    {
        internal const int Minimum = 80;
        internal const int Default = 120;
        internal const int Maximum = 360;

        // Above the tallest generated roof (VnMegaUrban towers ~198 m). Visibility boxes must reach it.
        internal const float TallestStructure = 480f;

        internal readonly float FullEnter, FullExit, OverviewEnter, OverviewExit;

        internal DetailDrawDistances(float meters)
        {
            FullEnter = Math.Clamp(meters, Minimum, Maximum);
            FullExit = FullEnter * 1.12f;
            OverviewEnter = Math.Max(250f, FullEnter * 2.2f);
            OverviewExit = OverviewEnter * 1.10f;
        }

        // Inside the detail radius a chunk stays Full whether or not it is in the frustum:
        // turning the camera must not rebuild or crossfade anything the player can see.
        internal bool KeepsFull(float distanceSq, bool wasFull)
        {
            float limit = wasFull ? FullExit : FullEnter;
            return distanceSq < limit * limit;
        }
    }
}
