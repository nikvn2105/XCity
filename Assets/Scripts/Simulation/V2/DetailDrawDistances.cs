using System;

namespace XCity.V2
{
    internal readonly struct DetailDrawDistances
    {
        internal const int Minimum = 80;
        internal const int Default = 120;
        internal const int Maximum = 360;

        internal readonly float FullEnter, FullExit, OverviewEnter, OverviewExit;

        internal DetailDrawDistances(float meters)
        {
            FullEnter = Math.Clamp(meters, Minimum, Maximum);
            FullExit = FullEnter * 1.12f;
            OverviewEnter = Math.Max(250f, FullEnter * 2.2f);
            OverviewExit = OverviewEnter * 1.10f;
        }
    }
}
