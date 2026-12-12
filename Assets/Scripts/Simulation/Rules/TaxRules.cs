namespace XCity
{
    internal static class TaxRules
    {
        public const int MinTaxRate = 5;

        public const int DefaultTaxRate = 10;

        public const int MaxTaxRate = 20;

        internal const int DemandPerTaxPoint = 3;

        internal const int DemandPerTaxPointAbove = 4;

        internal static int ResidentialHappinessAdjustment(int rate) => DefaultTaxRate - rate;

        internal const int FullYieldTaxRate = 12;

        internal static int EffectiveTaxRate(int rate)
        {
            return rate <= FullYieldTaxRate ? rate * 2 : FullYieldTaxRate * 2 + (rate - FullYieldTaxRate);
        }

        internal const int TaxIncentivePoints = 3;

        internal const int RecyclingFeePer100Units = 25;
    }
}
