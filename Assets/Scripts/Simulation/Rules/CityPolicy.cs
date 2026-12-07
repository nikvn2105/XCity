using System;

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
        /// <summary>Reduces power and water demand by 15% inside the district and adds +5 land value and +5 happiness for a small upkeep.</summary>
        GreenConservation = 1 << 5,
        /// <summary>Caps Residential and Commercial buildings inside the district at Level 2 while adding +5 happiness and +5 land value.</summary>
        HighRiseBan = 1 << 6,
        /// <summary>Boosts Commercial tax revenue inside the district by 15% for a modest per-building policy subsidy.</summary>
        SmallBusinessBoost = 1 << 7,
    }

    /// <summary>
    /// Per-district urban policy bitmask mapped directly onto <c>DistrictPolygon.PolicyFlags</c> (<c>uint</c>).
    /// Shares non-overlapping bit positions with <see cref="CityPolicy"/> so existing policies and save data stay 100% compatible.
    /// </summary>
    [Flags]
    public enum DistrictPolicyFlags : uint
    {
        None = 0u,
        /// <summary>Cấm xe tải nặng / Heavy Traffic Ban: cuts noise &amp; air pollution, +4 land value, reroutes through-freight, -8% industrial tax trade-off.</summary>
        BanHeavyTrucks = (uint)CityPolicy.NoHeavyTraffic,
        /// <summary>Xe buýt miễn phí / Free Public Transit: zero fares &amp; +25% ridership, +5 happiness, modest per-district operating subsidy.</summary>
        FreePublicTransit = (uint)CityPolicy.FreePublicTransit,
        /// <summary>Quận Xanh tiết kiệm / Green Conservation: -15% power &amp; water demand, +5 land value &amp; +5 happiness, small per-building upkeep.</summary>
        GreenConservation = (uint)CityPolicy.GreenConservation,
        /// <summary>Hạn chế cao tầng / High-Rise Ban: caps Residential/Commercial at Level 2 while adding +5 happiness &amp; +5 land value.</summary>
        HighRiseBan = (uint)CityPolicy.HighRiseBan,
        /// <summary>Hỗ trợ kinh doanh / Small Business Boost: +15% Commercial tax revenue inside district for a modest per-building subsidy.</summary>
        SmallBusinessBoost = (uint)CityPolicy.SmallBusinessBoost,
    }
}
