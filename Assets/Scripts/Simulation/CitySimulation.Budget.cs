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
        public int Roads, Power, Education, Health, Police, Fire, Garbage, Other, Admin, Loan, WaterAndSewage;
        public int BusFares, BusOperations, CargoExportIncome, FarmIncome;
        public int MetroFares, MetroOperations;
        public int RailFares, RailOperations, FerryFares, FerryOperations;
        // These breakdowns are already included in RailOperations and Other.
        public int FreightRailOperations, CargoPortUpkeep;
        /// <summary>Recycling fees. TaxIncentiveLoss is informational: tax not collected because of incentives.</summary>
        public int Policies, TaxIncentiveLoss;

        public int TaxIncome => ResidentialTax + CommercialTax + IndustrialTax;
        public int Income => TaxIncome + BusFares + MetroFares + RailFares + FerryFares + CargoExportIncome + FarmIncome;
        public int OperatingSpending => Roads + Power + WaterAndSewage + Education + Health + Police + Fire + Garbage + Other + Admin +
            BusOperations + MetroOperations + RailOperations + FerryOperations + Policies;
        public int Spending => OperatingSpending + Loan;
        public int OperatingNet => Income - OperatingSpending;
        public int Net => OperatingNet - Loan;
    }

    // Tax rates per zone and funding per service. 10% tax and 100% funding reproduce the old fixed economy.
    public sealed partial class CitySimulation
    {
        public const int DefaultTaxRate = TaxRules.DefaultTaxRate;
        public const int MaxTaxRate = TaxRules.MaxTaxRate;
        public const int DefaultFunding = 100;
        public const int MinFunding = 50;
        public const int MaxFunding = 150;
        // Raising tax hurts more than cutting it helps (balance report, phase 2e): per point above the
        // default demand drops 4 and resident happiness 2; per point below, demand rises 3 and happiness 1.
        internal const int DemandPerTaxPoint = TaxRules.DemandPerTaxPoint;
        internal const int DemandPerTaxPointAbove = TaxRules.DemandPerTaxPointAbove;
        internal const int HappinessPerTaxPointAbove = TaxRules.HappinessPerTaxPointAbove;
        // Above this rate each extra point only brings in half as much.
        internal const int FullYieldTaxRate = TaxRules.FullYieldTaxRate;

        private readonly int[] _taxRates = { DefaultTaxRate, DefaultTaxRate, DefaultTaxRate };
        private readonly int[] _funding = { DefaultFunding, DefaultFunding, DefaultFunding, DefaultFunding, DefaultFunding };

        public BudgetReport LastBudget { get; private set; }

        internal const int AdministrationThreshold = 10000;
        private const int RegionalAdministrationStart = 3000;

        public static int AdministrationCost(int population)
        {
            // A quadratic base builds pressure gradually. Beyond 10,000 the marginal rate is constant.
            long baseCost = population <= AdministrationThreshold
                ? (long)population * population / (2 * AdministrationThreshold)
                : AdministrationThreshold / 2 + (population - (long)AdministrationThreshold) * 27 / 20;
            long regionalCost = Math.Max(0, population - RegionalAdministrationStart) / 10;
            return (int)Math.Min(int.MaxValue, baseCost + regionalCost);
        }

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

        internal static int EffectiveTaxRate(int rate) => TaxRules.EffectiveTaxRate(rate);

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

        internal const int BudgetOperatingWindow = 80;
        private readonly int[] _budgetOperating = new int[BudgetOperatingWindow];
        private int _budgetOperatingStart, _budgetOperatingCount;
        private long _budgetOperatingSum;
        private long _budgetCapitalBaseline = StartingMoney;
        private long _budgetBorrowedToday;

        internal int BudgetSampleCount => _budgetOperatingCount;
        internal decimal AverageOperatingNet => _budgetOperatingCount == 0 ? 0 :
            (decimal)_budgetOperatingSum / _budgetOperatingCount;
        internal long BudgetCapitalSpendingToday => Sandbox ? 0 : _budgetCapitalBaseline - Money;
        internal long BudgetBorrowedToday => Sandbox ? 0 : _budgetBorrowedToday;

        internal long? TicksUntilCashShortfall()
        {
            if (Sandbox || _budgetOperatingCount == 0) return null;
            if (Money < 0) return 0;
            decimal cash = Money, operating = AverageOperatingNet;
            int fullPayments = LoanBalance / LoanRepayment;
            decimal afterPayment = operating - LoanRepayment;
            if (fullPayments > 0 && afterPayment < 0 && cash + fullPayments * afterPayment < 0)
                return (long)decimal.Floor(cash / -afterPayment) + 1;
            cash += fullPayments * afterPayment;
            int finalPayment = LoanBalance % LoanRepayment;
            long elapsed = fullPayments;
            if (finalPayment > 0)
            {
                elapsed++;
                cash += operating - finalPayment;
                if (cash < 0) return elapsed;
            }
            return operating < 0 ? elapsed + (long)decimal.Floor(cash / -operating) + 1 : (long?)null;
        }

        private void RecordBudgetTick(BudgetReport budget, bool newDay)
        {
            AddBudgetOperatingSample(budget.OperatingNet);
            if (Sandbox) return;
            // Every non-recurring cash change other than a loan is a capital transaction.
            _budgetCapitalBaseline += budget.Net;
            if (newDay)
            {
                _budgetCapitalBaseline = Money;
                _budgetBorrowedToday = 0;
            }
        }

        private void RecordBudgetBorrowing(int amount)
        {
            if (Sandbox) return;
            _budgetCapitalBaseline += amount;
            _budgetBorrowedToday += amount;
        }

        private void AddBudgetOperatingSample(int sample)
        {
            if (_budgetOperatingCount == BudgetOperatingWindow)
            {
                _budgetOperatingSum -= _budgetOperating[_budgetOperatingStart];
                _budgetOperating[_budgetOperatingStart] = sample;
                _budgetOperatingStart = (_budgetOperatingStart + 1) % BudgetOperatingWindow;
            }
            else
            {
                _budgetOperating[_budgetOperatingCount] = sample;
                _budgetOperatingCount++;
            }
            _budgetOperatingSum += sample;
        }

        private void WriteBudgetLedger(CitySnapshot snapshot)
        {
            if (_budgetOperatingCount > 0)
            {
                snapshot.budgetOperatingSamples = new int[_budgetOperatingCount];
                for (int i = 0; i < _budgetOperatingCount; i++)
                    snapshot.budgetOperatingSamples[i] = _budgetOperating[(_budgetOperatingStart + i) % BudgetOperatingWindow];
            }
            snapshot.budgetCapitalSpending = BudgetCapitalSpendingToday;
            snapshot.budgetBorrowed = BudgetBorrowedToday;
        }

        private bool RestoreBudgetLedger(CitySnapshot snapshot)
        {
            _budgetCapitalBaseline = Money;
            if (snapshot.schemaVersion < BudgetLedgerSchemaVersion) return true;
            const long capitalLimit = (long)uint.MaxValue * GameClock.TicksPerDay;
            if (snapshot.budgetOperatingSamples?.Length > BudgetOperatingWindow || snapshot.budgetBorrowed < 0 ||
                snapshot.budgetBorrowed % LoanAmount != 0 || snapshot.budgetBorrowed > (long)LoanAmount * GameClock.TicksPerDay ||
                snapshot.budgetCapitalSpending < -capitalLimit || snapshot.budgetCapitalSpending > capitalLimit) return false;

            _budgetCapitalBaseline += snapshot.budgetCapitalSpending;
            _budgetBorrowedToday = snapshot.budgetBorrowed;
            if (snapshot.budgetOperatingSamples != null)
                foreach (int sample in snapshot.budgetOperatingSamples) AddBudgetOperatingSample(sample);
            return true;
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
