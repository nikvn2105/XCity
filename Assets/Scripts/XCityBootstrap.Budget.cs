using System;
using UnityEngine;
using UnityEngine.UIElements;
using Button = UnityEngine.UIElements.Button;

namespace XCity
{
    // Budget panel, opened by tapping the money stat: income per zone with its tax rate, spending per
    // line with service funding. Changes apply from the next tick.
    public partial class XCityBootstrap
    {
        private const int AccountsPage = 0, PolicyPage = 1, StatisticsPage = 2, TransitPage = 3;
        private ModalScreen _budgetScreen;
        private Segmented _budgetTabs;
        private readonly VisualElement[] _budgetPages = new VisualElement[UiText.BudgetTabs.Length];
        private int _budgetPage;
        private VisualElement _budgetSummary;
        private Label _budgetIncome, _budgetSpending, _budgetNet;
        private Label _budgetBalance, _budgetAverage, _budgetCapital, _budgetWarning, _budgetCostsTitle;
        private readonly Label[] _budgetLargestCosts = new Label[3];
        private Label _busFareIncome, _metroFareIncome, _railFareIncome, _ferryFareIncome;
        private Label _cargoExportIncome, _farmIncome, _tourismIncome, _taxIncentiveLoss;
        private Label _powerFeeIncome, _waterFeeIncome, _utilityExportIncome, _governmentSubsidy, _parkingIncome;
        private Label _powerFeeRate, _waterFeeRate;
        private long _budgetShownTick = -1;
        private int _budgetShownCash;
        private V2.CityWorldV2 _budgetShownCity;
        private readonly Label[] _taxRateTexts = new Label[3];
        private readonly Label[] _taxAmountTexts = new Label[3];
        private readonly XSlider[] _taxSliders = new XSlider[3];
        private const string BudgetDayTabLabel = "Ngày";
        private const string BudgetNightTabLabel = "Đêm";
        private static readonly string[] BudgetPeriodTabs = { BudgetDayTabLabel, BudgetNightTabLabel };
        private static readonly string[] ExtraFundedServiceLabels = { "Rác thải", "Điện", "Nước", "Giao thông công cộng" };

        private readonly Label[] _spendingTexts = new Label[UiText.SpendingLines.Length];
        private readonly Label[] _fundingRateTexts = new Label[V2.CityEconomyV2.BudgetServiceCount];
        private Segmented _fundingPeriodTabs;
        private bool _fundingNightTab;
        private readonly Label[] _logisticsTexts = new Label[6];
        private readonly Label[] _supplyChainTexts = new Label[UiText.SupplyChainLines.Length];
        private static readonly string[] SupplySectorLabels = { "Nông sản – Thực phẩm", "Dệt may – Tiêu dùng", "Cơ khí – Điện tử" };
        private readonly Label[] _supplySectorTexts = new Label[V2.SupplyChainReport.SectorCount];
        private Label _supplyChainHubStatus;
        private Label _loanBalanceText;
        private readonly Label[] _loanTierMeta = new Label[V2.CityLoanCatalogV2.TierCount];
        private readonly Button[] _loanBorrowButtons = new Button[V2.CityLoanCatalogV2.TierCount];
        private readonly Button[] _loanRepayButtons = new Button[V2.CityLoanCatalogV2.TierCount];

        private bool BudgetOpen => _budgetScreen != null && _budgetScreen.Shown;

        private void ToggleBudget()
        {
            CloseTrainBuilder();
            CancelGesture();
            CloseBuildPicker();
            if (_budgetScreen == null) BuildBudgetPanel();
            if (BudgetOpen) _budgetScreen.Hide();
            else _budgetScreen.Show();
            _audio?.PlayPanel(BudgetOpen);
            _toastRoot?.BringToFront();
            if (!BudgetOpen) return;
            if (_budgetPage == StatisticsPage) ShowStatisticsTab();
            else if (_budgetPage == TransitPage) RefreshTransitManagerPage(force: true);
            else RefreshBudgetPanel();
        }

        private void BuildBudgetPanel()
        {
            _budgetScreen = new ModalScreen(_ui, "x-budget", ToggleBudget);
            var panel = _budgetScreen.Panel;
            _budgetTabs = PanelKit.Choices(UiText.BudgetTabs, SelectBudgetPage, "x-budget__tabs");
            _budgetSummary = PanelKit.Box("x-budget__summary");
            _budgetIncome = SummaryValue();
            _budgetIncome.AddToClassList("x-text--good");
            _budgetSpending = SummaryValue();
            _budgetSpending.AddToClassList("x-text--danger");
            _budgetNet = SummaryValue();
            panel.Add(PanelKit.Header(_budgetTabs, ToggleBudget, _budgetSummary));
            var pages = PanelKit.Box("x-budget__pages");
            panel.Add(pages);
            _budgetPages[AccountsPage] = BuildAccountsPage();
            for (int i = 0; i < _budgetPages.Length; i++)
            {
                _budgetPages[i] ??= PanelKit.Box("x-page");
                pages.Add(_budgetPages[i]);
            }
            BuildPolicyPage(_budgetPages[PolicyPage]);
            BuildStatisticsPage(_budgetPages[StatisticsPage]);
            BuildTransitManagerPage(_budgetPages[TransitPage]);
            ShowBudgetPage(AccountsPage);

            Label SummaryValue()
            {
                var label = XUi.Text("", XUi.Body);
                label.AddToClassList("x-budget__total");
                _budgetSummary.Add(label);
                return label;
            }
        }

        private VisualElement BuildAccountsPage()
        {
            var scroll = PanelKit.Scroll("x-page");
            var columns = PanelKit.Box("x-budget__columns");
            scroll.Add(columns);
            var income = PanelKit.Box("x-budget__column");
            var spending = PanelKit.Box("x-budget__column");
            columns.Add(income);
            columns.Add(spending);

            var cashCard = PanelKit.Box("x-budget__card"); income.Add(cashCard);
            PanelKit.Section(cashCard, UiText.BudgetCashAndDebtHeader);
            _budgetBalance = PanelKit.Line(cashCard, "", XUi.Body);
            _budgetAverage = PanelKit.Line(cashCard, "", XUi.Secondary);
            _budgetCapital = PanelKit.Line(cashCard, "", XUi.Secondary);
            _budgetWarning = PanelKit.Line(cashCard, "", XUi.Secondary);
            _budgetWarning.AddToClassList("x-text--warning");
            _budgetCostsTitle = PanelKit.Line(cashCard, UiText.BudgetLargestCosts, XUi.Caption);
            for (int i = 0; i < _budgetLargestCosts.Length; i++)
                _budgetLargestCosts[i] = PanelKit.Line(cashCard, "", XUi.Secondary);

            var utilityFeesCard = PanelKit.Box("x-budget__card"); income.Add(utilityFeesCard);
            PanelKit.Section(utilityFeesCard, UiText.UtilityFees);
            AddStepperRow(utilityFeesCard, UiText.BudgetPowerRate,
                () => ChangeUtilityFee(true, -V2.CityEconomyV2.UtilityFeeStep),
                () => ChangeUtilityFee(true, V2.CityEconomyV2.UtilityFeeStep), out _powerFeeRate).RemoveFromHierarchy();
            AddStepperRow(utilityFeesCard, UiText.BudgetWaterRate,
                () => ChangeUtilityFee(false, -V2.CityEconomyV2.UtilityFeeStep),
                () => ChangeUtilityFee(false, V2.CityEconomyV2.UtilityFeeStep), out _waterFeeRate).RemoveFromHierarchy();

            var incomeCard = PanelKit.Box("x-budget__card"); income.Add(incomeCard);
            PanelKit.Section(incomeCard, UiText.Income);
            PanelKit.Line(incomeCard, UiText.TaxRangeHint, XUi.Caption);
            for (int i = 0; i < 3; i++)
            {
                var zone = (TaxZone)i;
                _taxAmountTexts[i] = AddStepperRow(incomeCard, UiText.TaxZones[i],
                    () => ChangeTax(zone, -1), () => ChangeTax(zone, 1), out _taxRateTexts[i]);
                var slider = new XSlider(TaxRules.MinTaxRate, TaxRules.MaxTaxRate, TaxRules.DefaultTaxRate,
                    whole: true, value => SetTaxRateDirect(zone, Mathf.RoundToInt(value)));
                slider.AddToClassList("x-tax-slider");
                incomeCard.Add(slider);
                _taxSliders[i] = slider;
            }
            _taxIncentiveLoss = PanelKit.Line(incomeCard, "", XUi.Secondary);
            _taxIncentiveLoss.AddToClassList("x-line--end");
            _busFareIncome = PanelKit.ValueRow(incomeCard, UiText.BusFares);
            _metroFareIncome = PanelKit.ValueRow(incomeCard, UiText.MetroFares);
            _railFareIncome = PanelKit.ValueRow(incomeCard, UiText.RailFares);
            _ferryFareIncome = PanelKit.ValueRow(incomeCard, UiText.FerryFares);
            _farmIncome = PanelKit.ValueRow(incomeCard, UiText.FarmIncome);
            _cargoExportIncome = PanelKit.ValueRow(incomeCard, UiText.CargoExportIncome);
            _tourismIncome = PanelKit.ValueRow(incomeCard, UiText.TourismIncome);
            _powerFeeIncome = PanelKit.ValueRow(incomeCard, UiText.PowerFeeIncome);
            _waterFeeIncome = PanelKit.ValueRow(incomeCard, UiText.WaterFeeIncome);
            _utilityExportIncome = PanelKit.ValueRow(incomeCard, UiText.UtilityExportIncome);
            _governmentSubsidy = PanelKit.ValueRow(incomeCard, UiText.GovernmentSubsidy);
            _parkingIncome = PanelKit.ValueRow(incomeCard, UiText.ParkingIncome);

            var loanCard = PanelKit.Box("x-budget__card"); income.Add(loanCard);
            PanelKit.Section(loanCard, UiText.BankLoansHeader);
            _loanBalanceText = PanelKit.Line(loanCard, "", XUi.Body);
            for (int i = 0; i < V2.CityLoanCatalogV2.TierCount; i++)
            {
                var tier = (V2.LoanTierV2)i;
                var tierBox = PanelKit.Box("x-loan-tier");
                tierBox.Add(XUi.Text(UiText.BankLoanTierName(tier), XUi.Body));
                _loanTierMeta[i] = PanelKit.Line(tierBox, "", XUi.Secondary);
                var actions = PanelKit.Box("x-loan-tier__actions");
                var borrow = XUi.Button(UiText.BankLoanBorrow, () => TakeBankLoanV2(tier), ButtonKind.Secondary);
                borrow.AddToClassList("x-loan-tier__btn");
                var repay = XUi.Button("", () => RepayBankLoanEarlyV2(tier), ButtonKind.Secondary);
                repay.AddToClassList("x-loan-tier__btn");
                actions.Add(borrow);
                actions.Add(repay);
                tierBox.Add(actions);
                loanCard.Add(tierBox);
                _loanBorrowButtons[i] = borrow;
                _loanRepayButtons[i] = repay;
            }

            var logCard = PanelKit.Box("x-budget__card"); income.Add(logCard);
            PanelKit.Section(logCard, UiText.LogisticsReportHeader);
            for (int i = 0; i < _logisticsTexts.Length; i++)
                _logisticsTexts[i] = PanelKit.ValueRow(logCard, UiText.LogisticsReportLines[i]);

            var spendCard = PanelKit.Box("x-budget__card"); spending.Add(spendCard);
            PanelKit.Section(spendCard, UiText.Spending);
            for (int i = 0; i < _spendingTexts.Length; i++)
                _spendingTexts[i] = PanelKit.ValueRow(spendCard, UiText.SpendingLines[i]);

            var fundCard = PanelKit.Box("x-budget__card"); spending.Add(fundCard);
            PanelKit.Section(fundCard, UiText.ServiceFundingHeader);
            _fundingPeriodTabs = PanelKit.Choices(BudgetPeriodTabs, SelectFundingPeriod, "x-budget__period-tabs");
            fundCard.Add(_fundingPeriodTabs);
            for (int i = 0; i < _fundingRateTexts.Length; i++)
            {
                var service = (BudgetService)i;
                AddStepperRow(fundCard, FundedServiceLabel(i),
                    () => ChangeFunding(service, -V2.CityEconomyV2.FundingStep),
                    () => ChangeFunding(service, V2.CityEconomyV2.FundingStep), out _fundingRateTexts[i]);
            }

            var supplyCard = PanelKit.Box("x-budget__card"); spending.Add(supplyCard);
            PanelKit.Section(supplyCard, UiText.SupplyChainHeader);
            _supplyChainHubStatus = PanelKit.Line(supplyCard, "", XUi.Secondary);
            for (int i = 0; i < _supplyChainTexts.Length; i++)
                _supplyChainTexts[i] = PanelKit.ValueRow(supplyCard, UiText.SupplyChainLines[i]);
            for (int i = 0; i < _supplySectorTexts.Length; i++)
                _supplySectorTexts[i] = PanelKit.ValueRow(supplyCard, SupplySectorLabels[i]);
            return scroll;
        }

        // A value row with − rate + in front of the value.
        private static Label AddStepperRow(VisualElement column, string name, Action minus, Action plus, out Label rate)
        {
            var amount = PanelKit.ValueRow(column, name);
            var row = amount.parent;
            var less = XUi.IconButton(UiIcon.Remove, minus);
            less.AddToClassList("x-stepper");
            rate = XUi.Text("", XUi.Number);
            rate.AddToClassList("x-rate");
            var more = XUi.IconButton(UiIcon.Add, plus);
            more.AddToClassList("x-stepper");
            row.Insert(1, less);
            row.Insert(2, rate);
            row.Insert(3, more);
            return amount;
        }

        private void SelectBudgetPage(int page)
        {
            if (page == StatisticsPage) ShowStatisticsTab();
            else if (page == TransitPage) ShowTransitTab();
            else ShowBudgetTab(page == PolicyPage);
        }

        private void ShowBudgetPage(int page)
        {
            _budgetPage = page;
            for (int i = 0; i < _budgetPages.Length; i++) PanelKit.Show(_budgetPages[i], i == page);
            PanelKit.Show(_budgetSummary, page == AccountsPage);
            _budgetTabs.Selected = page;
        }

        private void OpenStatisticsOverview()
        {
            ClosePopover();
            if (_budgetScreen == null) BuildBudgetPanel();
            if (BudgetOpen) ShowStatisticsTab();
            else
            {
                ShowBudgetPage(StatisticsPage);
                ToggleBudget();
            }
        }

        private void ShowStatisticsTab()
        {
            ShowBudgetPage(StatisticsPage);
            ShowStatisticsView(StatisticsView.Overview);
        }

        private void ShowTransitTab()
        {
            ShowBudgetPage(TransitPage);
            RefreshTransitManagerPage(force: true);
        }

        private void ShowBudgetTab(bool policies)
        {
            ShowBudgetPage(policies ? PolicyPage : AccountsPage);
            RefreshBudgetPanel();
        }

        private static string FundedServiceLabel(int index) =>
            index < UiText.FundedServices.Length
                ? UiText.FundedServices[index]
                : ExtraFundedServiceLabels[index - UiText.FundedServices.Length];

        private void SelectFundingPeriod(int period)
        {
            _fundingNightTab = period != 0;
            if (_fundingPeriodTabs != null) _fundingPeriodTabs.Selected = _fundingNightTab ? 1 : 0;
            _budgetShownTick = -1;
            RefreshBudgetPanel();
        }

        private void ChangeFunding(BudgetService service, int delta)
        {
            if (_worldV2 == null) return;
            var economy = _worldV2.City.Economy;
            economy.SetFunding(service, economy.GetFunding(service, _fundingNightTab) + delta, _fundingNightTab);
            _budgetShownTick = -1;
            _audio?.PlayBuild();
            RefreshBudgetPanel();
        }

        private void TakeBankLoanV2(V2.LoanTierV2 tier)
        {
            if (_worldV2 == null) return;
            if (!_worldV2.City.Economy.TryTakeBankLoan(tier))
            {
                ShowToast(UiText.BankLoanUnavailable, ChipKind.Warning, UiIcon.Info);
                return;
            }
            ShowToast(UiText.BankLoanTaken, ChipKind.Good, UiIcon.Info);
            _budgetShownTick = -1;
            _audio?.PlayBuild();
            RefreshBudgetPanel();
        }

        private void RepayBankLoanEarlyV2(V2.LoanTierV2 tier)
        {
            if (_worldV2 == null) return;
            if (!_worldV2.City.Economy.TryRepayLoanEarly(tier))
            {
                ShowToast(UiText.BankLoanNoFunds, ChipKind.Warning, UiIcon.Info);
                return;
            }
            ShowToast(UiText.BankLoanPaidOff, ChipKind.Good, UiIcon.Info);
            _budgetShownTick = -1;
            _audio?.PlayBuild();
            RefreshBudgetPanel();
        }

        private void ChangeTax(TaxZone zone, int delta)
        {
            if (_worldV2 == null) return;
            var economy = _worldV2.City.Economy;
            SetTaxRateDirect(zone, economy.GetTaxRate(zone) + delta);
        }

        private void SetTaxRateDirect(TaxZone zone, int rate)
        {
            if (_worldV2 == null) return;
            var economy = _worldV2.City.Economy;
            int clamped = Math.Clamp(rate, TaxRules.MinTaxRate, TaxRules.MaxTaxRate);
            if (economy.GetTaxRate(zone) == clamped) return;
            economy.SetTaxRate(zone, clamped);
            _budgetShownTick = -1;
            _audio?.PlayBuild();
            RefreshBudgetPanel();
        }

        private void ChangeUtilityFee(bool power, int delta)
        {
            if (_worldV2 == null) return;
            var economy = _worldV2.City.Economy;
            int current = power ? economy.PowerFeePercent : economy.WaterFeePercent;
            int updated = Math.Clamp(current + delta, 0, V2.CityEconomyV2.MaxUtilityFeePercent);
            if (current == updated) return;
            if (power) economy.SetPowerFeePercent(updated);
            else economy.SetWaterFeePercent(updated);
            _budgetShownTick = -1;
            _audio?.PlayBuild();
            RefreshBudgetPanel();
        }

        private void RefreshBudgetPanel()
        {
            if (!BudgetOpen || _worldV2 == null) return;
            if (_budgetPage == StatisticsPage)
            {
                RefreshStatisticsPage();
                return;
            }
            if (_budgetPage == PolicyPage)
            {
                RefreshPolicyPage();
                return;
            }
            if (_budgetPage == TransitPage)
            {
                RefreshTransitManagerPage();
                return;
            }
            var economy = _worldV2.City.Economy;
            if (_budgetShownCity == _worldV2 && _budgetShownTick == economy.TickCount && _budgetShownCash == economy.Money) return;
            _budgetShownCity = _worldV2;
            _budgetShownTick = economy.TickCount;
            _budgetShownCash = economy.Money;
            BudgetReport budget = economy.Budget;
            Span<int> taxes = stackalloc int[] { budget.ResidentialTax, budget.CommercialTax, budget.IndustrialTax };
            for (int i = 0; i < 3; i++)
            {
                int rate = economy.GetTaxRate((TaxZone)i);
                _taxRateTexts[i].text = HudFormat.Percent(rate);
                _taxAmountTexts[i].text = HudFormat.Money(taxes[i]);
                if (_taxSliders[i] != null) _taxSliders[i].Value = rate;
            }
            _busFareIncome.text = HudFormat.Money(budget.BusFares);
            _metroFareIncome.text = HudFormat.Money(budget.MetroFares);
            _railFareIncome.text = HudFormat.Money(budget.RailFares);
            _ferryFareIncome.text = HudFormat.Money(budget.FerryFares);
            _farmIncome.text = HudFormat.Money(budget.FarmIncome);
            _cargoExportIncome.text = HudFormat.Money(budget.CargoExportIncome);
            _tourismIncome.text = HudFormat.Money(budget.TourismIncome);
            _powerFeeIncome.text = HudFormat.Money(budget.PowerFeeIncome);
            _waterFeeIncome.text = HudFormat.Money(budget.WaterFeeIncome);
            _utilityExportIncome.text = HudFormat.Money(budget.UtilityExportIncome);
            _governmentSubsidy.text = HudFormat.Money(budget.GovernmentSubsidy);
            _parkingIncome.text = HudFormat.Money(budget.ParkingIncome);
            _powerFeeRate.text = HudFormat.Percent(economy.PowerFeePercent);
            _waterFeeRate.text = HudFormat.Percent(economy.WaterFeePercent);
            PanelKit.Show(_taxIncentiveLoss, budget.TaxIncentiveLoss > 0);
            _taxIncentiveLoss.text = UiText.TaxIncentiveLoss(budget.TaxIncentiveLoss);
            Span<int> lines = stackalloc int[] { budget.Roads, budget.Power, budget.Education, budget.Health, budget.Police, budget.Fire,
                budget.Garbage, budget.Other, budget.Admin, budget.Loan, budget.BusOperations, budget.MetroOperations,
                budget.RailOperations, budget.FerryOperations, budget.Policies, budget.WaterAndSewage, budget.TradeImportCost };
            for (int i = 0; i < lines.Length; i++)
                _spendingTexts[i].text = HudFormat.Money(lines[i]);
            if (_fundingPeriodTabs != null) _fundingPeriodTabs.Selected = _fundingNightTab ? 1 : 0;
            for (int i = 0; i < _fundingRateTexts.Length; i++)
                _fundingRateTexts[i].text = HudFormat.Percent(economy.GetFunding((BudgetService)i, _fundingNightTab));
            _loanBalanceText.text = UiText.BankLoanSummary(economy.LoanBalance, economy.DailyBankLoanPayment);
            for (int i = 0; i < V2.CityLoanCatalogV2.TierCount; i++)
            {
                var tier = (V2.LoanTierV2)i;
                var loan = economy.GetBankLoan(tier);
                if (loan.IsActive)
                {
                    _loanTierMeta[i].text = UiText.BankLoanActiveStatus(loan);
                    PanelKit.Show(_loanBorrowButtons[i], false);
                    PanelKit.Show(_loanRepayButtons[i], true);
                    _loanRepayButtons[i].text = UiText.BankLoanRepayEarly(loan.EarlyPayoffCost);
                    _loanRepayButtons[i].SetEnabled(economy.CanRepayLoanEarly(tier));
                }
                else
                {
                    _loanTierMeta[i].text = UiText.BankLoanOfferTerms(V2.CityLoanCatalogV2.GetOffer(tier));
                    PanelKit.Show(_loanBorrowButtons[i], true);
                    PanelKit.Show(_loanRepayButtons[i], false);
                    _loanBorrowButtons[i].SetEnabled(economy.CanTakeBankLoan(tier));
                }
            }
            var logistics = _worldV2.Logistics;
            _logisticsTexts[0].text = HudFormat.Count(logistics.FarmTrucks);
            _logisticsTexts[1].text = HudFormat.Count(logistics.FarmDeliveries);
            _logisticsTexts[2].text = HudFormat.Count(logistics.FarmUnits);
            _logisticsTexts[3].text = HudFormat.Count(logistics.FreightJobs);
            _logisticsTexts[4].text = HudFormat.Count(logistics.ExportedUnits);
            _logisticsTexts[5].text = HudFormat.Count(logistics.EmergencyResponses);
            var supply = economy.SupplyChain;
            _supplyChainHubStatus.text = supply.HasPortOrRailTradeHub ? UiText.SupplyChainHubActive : UiText.SupplyChainHubHighway;
            _supplyChainTexts[0].text = HudFormat.Count(supply.RawProduced);
            _supplyChainTexts[1].text = HudFormat.Count(supply.GoodsProduced);
            _supplyChainTexts[2].text = HudFormat.Count(supply.GoodsDemand);
            _supplyChainTexts[3].text = UiText.SupplyChainExport(supply.ExportRevenue);
            _supplyChainTexts[3].EnableInClassList("x-text--good", supply.ExportRevenue > 0);
            _supplyChainTexts[4].text = UiText.SupplyChainImport(supply.ImportCost);
            _supplyChainTexts[4].EnableInClassList("x-text--danger", supply.ImportCost > 0);
            _supplyChainTexts[5].text = UiText.SupplyChainBalance(supply.NetTradeBalance);
            _supplyChainTexts[5].EnableInClassList("x-text--good", supply.NetTradeBalance > 0);
            _supplyChainTexts[5].EnableInClassList("x-text--danger", supply.NetTradeBalance < 0);
            _supplyChainTexts[6].text = HudFormat.Percent(supply.SelfSufficiencyPercent);
            for (int i = 0; i < _supplySectorTexts.Length; i++)
            {
                var sector = supply.GetSector(i);
                _supplySectorTexts[i].text = sector.ValueAddedBonus > 0
                    ? $"{HudFormat.Percent(sector.SelfSufficiencyPercent)} ({UiText.SupplyChainExport(sector.ValueAddedBonus)})"
                    : HudFormat.Percent(sector.SelfSufficiencyPercent);
                _supplySectorTexts[i].EnableInClassList("x-text--good", sector.IsSelfSufficient);
            }
            _budgetBalance.text = UiText.BudgetBalance(economy.Money, economy.LoanBalance);
            _budgetAverage.text = economy.TickCount == 0 ? UiText.BudgetWaitingForTicks :
                UiText.BudgetOperatingAverage((decimal)economy.CumulativeOperatingResult / economy.TickCount, (int)Math.Min(economy.TickCount, int.MaxValue));
            _budgetCapital.text = UiText.TotalConstructionSpending(economy.CumulativeCapex);
            PanelKit.Show(_budgetWarning, economy.TicksInDebt > 0);
            if (economy.TicksInDebt > 0)
                _budgetWarning.text = UiText.BudgetDebtCountdown(CityBuildRules.BankruptcyTicks - economy.TicksInDebt);
            PanelKit.Show(_budgetCostsTitle, budget.Spending > 0);
            for (int rank = 0; rank < _budgetLargestCosts.Length; rank++)
            {
                int largest = 0;
                for (int i = 1; i < lines.Length; i++)
                    if (lines[i] > lines[largest]) largest = i;
                var label = _budgetLargestCosts[rank];
                PanelKit.Show(label, lines[largest] > 0);
                if (lines[largest] > 0) label.text = UiText.BudgetLargestCost(UiText.SpendingLines[largest], lines[largest]);
                lines[largest] = 0;
            }

            int net = budget.Net;
            _budgetIncome.text = UiText.BudgetTotal(UiText.Income, budget.Income);
            _budgetSpending.text = UiText.BudgetTotal(UiText.Spending, budget.Spending);
            _budgetNet.text = HudFormat.Net(net, UiText.PerTick);
            _budgetNet.EnableInClassList("x-text--good", net >= 0);
            _budgetNet.EnableInClassList("x-text--danger", net < 0);
        }
    }
}
