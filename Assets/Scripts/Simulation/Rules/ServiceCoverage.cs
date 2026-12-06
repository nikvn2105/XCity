using System;
using System.Collections.Generic;

namespace XCity
{
    [Flags]
    public enum ServiceCoverage : byte
    {
        None = 0,
        Education = 1,
        Health = 2,
        Police = 4,
        Fire = 8,
        Deathcare = 16
    }
}
