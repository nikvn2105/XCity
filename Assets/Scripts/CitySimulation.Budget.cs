using System;

namespace XCity
{
    public enum TaxZone
    {
        Residential,
        Commercial,
        Industrial
    }

    public enum BudgetService
    {
        Education,
        Health,
        Police,
        Fire,
        Garbage
    }

    /// <summary>Last tick's income and spending by line, for the budget panel.</summary>
    public struct BudgetReport
    {
        public int ResidentialTax, CommercialTax, IndustrialTax;
        public int Roads, Power, Education, Health, Police, Fire, Garbage, Other, Admin, Loan;
        public int BusFares, BusOperations, CargoExportIncome, FarmIncome;
        public int MetroFares, MetroOperations;
        public int RailFares, RailOperations, FerryFares, FerryOperations;
        /// <summary>Recycling fees. TaxIncentiveLoss is informational: tax not collected because of incentives.</summary>
        public int Policies, TaxIncentiveLoss;

        public int TaxIncome => ResidentialTax + CommercialTax + IndustrialTax;
        public int Income => TaxIncome + BusFares + MetroFares + RailFares + FerryFares + CargoExportIncome + FarmIncome;
        public int Spending => Roads + Power + Education + Health + Police + Fire + Garbage + Other + Admin + Loan +
            BusOperations + MetroOperations + RailOperations + FerryOperations + Policies;
    }

    // Tax rates per zone and funding per service. 10% tax and 100% funding reproduce the old fixed economy.
    public sealed partial class CitySimulation
    {
        public const int DefaultTaxRate = 10;
        public const int MaxTaxRate = 20;
        public const int DefaultFunding = 100;
        public const int MinFunding = 50;
        public const int MaxFunding = 150;
        // Raising tax hurts more than cutting it helps (balance report, phase 2e): per point above the
        // default demand drops 4 and resident happiness 2; per point below, demand rises 3 and happiness 1.
        internal const int DemandPerTaxPoint = 3;
        internal const int DemandPerTaxPointAbove = 4;
        internal const int HappinessPerTaxPointAbove = 2;
        // Above this rate each extra point only brings in half as much.
        internal const int FullYieldTaxRate = 12;

        private readonly int[] _taxRates = { DefaultTaxRate, DefaultTaxRate, DefaultTaxRate };
        private readonly int[] _funding = { DefaultFunding, DefaultFunding, DefaultFunding, DefaultFunding, DefaultFunding };

        public BudgetReport LastBudget { get; private set; }

        // City administration grows with the square of the population up to 10,000 people: negligible
        // in a small town (300: 4 per tick), noticeable mid-game (3,700: 684), half a coin per resident
        // at 10,000. Beyond that it stays half a coin per resident (continuous), so big cities remain
        // solvable and money cannot overflow. The 10,000-person report city went bankrupt at 1 per resident.
        internal const int AdministrationThreshold = 10000;

        public static int AdministrationCost(int population) => population >= AdministrationThreshold
            ? AdministrationThreshold / 2 + (population - AdministrationThreshold) * 6 / 5 : (int)((long)population * population / (2 * AdministrationThreshold));

        public int GetTaxRate(TaxZone zone) => _taxRates[(int)zone];

        public void SetTaxRate(TaxZone zone, int rate) => _taxRates[(int)zone] = Math.Max(0, Math.Min(MaxTaxRate, rate));

        public int GetFunding(BudgetService service) => _funding[(int)service];

        public void SetFunding(BudgetService service, int percent)
        {
            if (service == BudgetService.Garbage)
            {
                int output = UtilityCatalog.ClampOutput(percent);
                _funding[(int)service] = output;
                SetGarbageOutput(output);
                return;
            }
            int clamped = Math.Max(MinFunding, Math.Min(MaxFunding, percent));
            if (clamped == _funding[(int)service]) return;
            _funding[(int)service] = clamped;
            _coverageDirty = true; // funding changes service reach
        }

        internal int TaxDemandShift(TaxZone zone)
        {
            int delta = DefaultTaxRate - _taxRates[(int)zone];
            return delta * (delta < 0 ? DemandPerTaxPointAbove : DemandPerTaxPoint);
        }

        internal int TaxHappinessShift
        {
            get
            {
                int delta = DefaultTaxRate - _taxRates[(int)TaxZone.Residential];
                return delta < 0 ? delta * HappinessPerTaxPointAbove : delta;
            }
        }

        // Rate actually collected, in tenths of the base: diminishing above FullYieldTaxRate.
        internal int EffectiveTaxRate(TaxZone zone) => EffectiveTaxRate(_taxRates[(int)zone]);

        internal static int EffectiveTaxRate(int rate)
        {
            return rate <= FullYieldTaxRate ? rate * 2 : FullYieldTaxRate * 2 + (rate - FullYieldTaxRate);
        }

        internal static BudgetService? ServiceOf(BuildingModel model) => GarbageCatalog.IsFacility(model)
            ? BudgetService.Garbage : ParkCatalog.IsPark(model) ? null : ServiceCatalog.Get(model).Coverage switch
        {
            ServiceCoverage.Education => BudgetService.Education,
            ServiceCoverage.Health => BudgetService.Health,
            ServiceCoverage.Police => BudgetService.Police,
            ServiceCoverage.Fire => BudgetService.Fire,
            _ => null
        };

        // 50% funding reaches 75% as far, 150% reaches 125%.
        internal int FundedRadius(BuildingModel model, int radius)
        {
            BudgetService? service = ServiceOf(model);
            return service == null || service == BudgetService.Garbage ? radius : radius * (200 + _funding[(int)service.Value]) / 300;
        }

        internal int FundedUpkeep(BuildingModel model, int upkeep)
        {
            BudgetService? service = ServiceOf(model);
            return service == null ? upkeep : upkeep * _funding[(int)service.Value] / 100;
        }

        private void RestoreBudget(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < 11) return;
            if (snapshot.taxRates != null && snapshot.taxRates.Length == _taxRates.Length)
                for (int i = 0; i < _taxRates.Length; i++) SetTaxRate((TaxZone)i, snapshot.taxRates[i]);
            if (snapshot.serviceFunding != null && (snapshot.serviceFunding.Length == _funding.Length ||
                (snapshot.schemaVersion < 13 && snapshot.serviceFunding.Length == (int)BudgetService.Garbage)))
                for (int i = 0; i < snapshot.serviceFunding.Length; i++)
                {
                    if (i == (int)BudgetService.Garbage && snapshot.schemaVersion >= UtilitySchemaVersion)
                        _funding[i] = UtilityCatalog.ClampOutput(snapshot.serviceFunding[i]);
                    else SetFunding((BudgetService)i, snapshot.serviceFunding[i]);
                }
        }
    }
}
