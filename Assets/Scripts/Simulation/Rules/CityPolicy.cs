using System;
using System.Collections.Generic;

namespace XCity
{
    [Flags]
    public enum CityPolicy : byte
    {
        None = 0,
        /// <summary>Commercial and industrial tax 3 points lower in scope; local growth gets the matching demand.</summary>
        TaxIncentive = 1,
        /// <summary>Garbage from buildings in scope is 20% lower, for a fee per 100 units of unsorted garbage.</summary>
        Recycling = 2,
    }
}
