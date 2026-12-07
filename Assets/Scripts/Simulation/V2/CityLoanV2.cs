using System;

namespace XCity.V2
{
    public enum LoanTierV2 : byte
    {
        Small = 0,
        Development = 1,
        Infrastructure = 2
    }

    public readonly struct LoanOfferV2
    {
        public readonly LoanTierV2 Tier;
        public readonly int Principal;
        public readonly int InterestPercent;
        public readonly int TermDays;

        public LoanOfferV2(LoanTierV2 tier, int principal, int interestPercent, int termDays)
        {
            Tier = tier;
            Principal = principal;
            InterestPercent = interestPercent;
            TermDays = termDays;
        }

        public int InterestAmount => (int)((long)Principal * InterestPercent / 100L);
        public int TotalRepayment => Principal + InterestAmount;
        public int DailyPayment => TermDays <= 0 ? TotalRepayment : (TotalRepayment + TermDays - 1) / TermDays;
    }

    public static class CityLoanCatalogV2
    {
        public const int TierCount = 3;

        public static readonly LoanOfferV2 Small = new LoanOfferV2(LoanTierV2.Small, 20000, 5, 15);
        public static readonly LoanOfferV2 Development = new LoanOfferV2(LoanTierV2.Development, 60000, 7, 25);
        public static readonly LoanOfferV2 Infrastructure = new LoanOfferV2(LoanTierV2.Infrastructure, 150000, 9, 40);

        public static LoanOfferV2 GetOffer(LoanTierV2 tier) => tier switch
        {
            LoanTierV2.Small => Small,
            LoanTierV2.Development => Development,
            LoanTierV2.Infrastructure => Infrastructure,
            _ => Small
        };
    }

    [Serializable]
    public struct CityLoanV2
    {
        public LoanTierV2 Tier;
        public int Principal;
        public int InterestPercent;
        public int TermDays;
        public int RemainingPrincipal;
        public int RemainingBalance;
        public int DailyPayment;
        public int DaysRemaining;

        public bool IsActive => RemainingBalance > 0 && RemainingPrincipal > 0;
        public int EarlyPayoffCost => RemainingPrincipal > 0 ? RemainingPrincipal : 0;

        public static CityLoanV2 Create(LoanTierV2 tier)
        {
            var offer = CityLoanCatalogV2.GetOffer(tier);
            return new CityLoanV2
            {
                Tier = offer.Tier,
                Principal = offer.Principal,
                InterestPercent = offer.InterestPercent,
                TermDays = offer.TermDays,
                RemainingPrincipal = offer.Principal,
                RemainingBalance = offer.TotalRepayment,
                DailyPayment = offer.DailyPayment,
                DaysRemaining = offer.TermDays
            };
        }

        /// <summary>Applies one scheduled daily payment and returns the exact amount due.</summary>
        public int ApplyDailyRepayment()
        {
            if (!IsActive) return 0;
            int daysLeft = DaysRemaining > 0 ? DaysRemaining : 1;
            int payment = daysLeft <= 1 ? RemainingBalance : Math.Min(RemainingBalance, DailyPayment);
            int principalPortion = daysLeft <= 1
                ? RemainingPrincipal
                : Math.Min(RemainingPrincipal, (RemainingPrincipal + daysLeft - 1) / daysLeft);
            RemainingBalance = Math.Max(0, RemainingBalance - payment);
            RemainingPrincipal = Math.Max(0, RemainingPrincipal - principalPortion);
            DaysRemaining = Math.Max(0, daysLeft - 1);
            if (RemainingBalance <= 0 || RemainingPrincipal <= 0)
            {
                RemainingBalance = 0;
                RemainingPrincipal = 0;
                DaysRemaining = 0;
            }
            return payment;
        }

        internal CityLoanV2 Sanitize()
        {
            if ((int)Tier < 0 || (int)Tier >= CityLoanCatalogV2.TierCount) return default;
            var offer = CityLoanCatalogV2.GetOffer(Tier);
            int maxTotal = offer.TotalRepayment;
            int remBal = Math.Clamp(RemainingBalance, 0, maxTotal);
            int remPrin = Math.Clamp(RemainingPrincipal, 0, offer.Principal);
            if (remBal <= 0 || remPrin <= 0) return default;
            int days = Math.Clamp(DaysRemaining, 1, offer.TermDays);
            int daily = DailyPayment > 0 ? Math.Clamp(DailyPayment, 1, maxTotal) : offer.DailyPayment;
            return new CityLoanV2
            {
                Tier = offer.Tier,
                Principal = offer.Principal,
                InterestPercent = offer.InterestPercent,
                TermDays = offer.TermDays,
                RemainingPrincipal = remPrin,
                RemainingBalance = remBal,
                DailyPayment = daily,
                DaysRemaining = days
            };
        }
    }
}
