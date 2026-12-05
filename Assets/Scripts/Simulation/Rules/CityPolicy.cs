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
        /// <summary>Bans through-traffic heavy freight trucks from the district, lowering residential noise and air pollution.</summary>
        NoHeavyTraffic = 1 << 2,
        /// <summary>Zero transit fares for routes serving the district, +5 residential happiness and +25% transit ridership, funded via policy subsidy.</summary>
        FreePublicTransit = 1 << 3,
        /// <summary>Boosts land value by +10 and increases office/clean-industry tax revenue by 15%, for a district policy upkeep fee.</summary>
        HighTechFocus = 1 << 4,
    }
}
