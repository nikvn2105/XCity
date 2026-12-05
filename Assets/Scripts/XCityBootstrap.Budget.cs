using System;
using UnityEngine;
using UnityEngine.UIElements;
using Button = UnityEngine.UIElements.Button;

namespace XCity
{
    // Budget panel, opened by tapping the money stat: income per zone with its tax rate, spending per
    // line with funding for the four services. Changes apply from the next tick. Policies and statistics are its
    // other two tabs.
    public partial class XCityBootstrap
    {
        private const int AccountsPage = 0, PolicyPage = 1, StatisticsPage = 2;
        private ModalScreen _budgetScreen;
        private Segmented _budgetTabs;
        private readonly VisualElement[] _budgetPages = new VisualElement[UiText.BudgetTabs.Length];
        private int _budgetPage;
        private VisualElement _budgetSummary;
        private Label _budgetIncome, _budgetSpending, _budgetNet;
        private Label _budgetBalance, _budgetAverage, _budgetCapital, _budgetWarning, _budgetCostsTitle;
        private readonly Label[] _budgetLargestCosts = new Label[3];
        private Label _busFareIncome, _metroFareIncome, _railFareIncome, _ferryFareIncome;
        private Label _cargoExportIncome, _farmIncome, _taxIncentiveLoss;
        private long _budgetShownTick = -1;
        private int _budgetShownCash;
        private V2.CityWorldV2 _budgetShownCity;
        private readonly Label[] _taxRateTexts = new Label[3];
        private readonly Label[] _taxAmountTexts = new Label[3];
        private readonly Label[] _spendingTexts = new Label[UiText.SpendingLines.Length];
        private readonly Label[] _fundingRateTexts = new Label[4];
        private readonly Label[] _logisticsTexts = new Label[6];
        private Label _loanBalanceText;
        private Button _loanButton;

        private bool BudgetOpen => _budgetScreen != null && _budgetScreen.Shown;

        private void ToggleBudget()
        {
            CancelGesture();
            CloseBuildPicker();
            if (_budgetScreen == null) BuildBudgetPanel();
            if (BudgetOpen) _budgetScreen.Hide();
            else _budgetScreen.Show();
            _audio?.PlayPanel(BudgetOpen);
            _toastRoot?.BringToFront();
            if (!BudgetOpen) return;
            if (_budgetPage == StatisticsPage) RefreshStatisticsPage(force: true);
            else RefreshBudgetPanel();
        }

        private void BuildBudgetPanel()
        {
            _budgetScreen = new ModalScreen(_ui, "x-budget", ToggleBudget);
            var panel = _budgetScreen.Panel;
            _budgetTabs = PanelKit.Choices(UiText.BudgetTabs, SelectBudgetPage, "x-budget__tabs");
            _budgetSummary = PanelKit.Box("x-budget__summary");
            _budgetIncome = SummaryValue();
            _budgetSpending = SummaryValue();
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

            PanelKit.Section(income, UiText.BudgetCashAndDebtHeader);
            _budgetBalance = PanelKit.Line(income, "", XUi.Body);
            _budgetAverage = PanelKit.Line(income, "", XUi.Secondary);
            _budgetCapital = PanelKit.Line(income, "", XUi.Secondary);
            _budgetWarning = PanelKit.Line(income, "", XUi.Secondary);
            _budgetWarning.AddToClassList("x-text--warning");
            _budgetCostsTitle = PanelKit.Line(income, UiText.BudgetLargestCosts, XUi.Caption);
            for (int i = 0; i < _budgetLargestCosts.Length; i++)
                _budgetLargestCosts[i] = PanelKit.Line(income, "", XUi.Secondary);

            PanelKit.Section(income, UiText.Income);
            for (int i = 0; i < 3; i++)
            {
                var zone = (TaxZone)i;
                _taxAmountTexts[i] = AddStepperRow(income, UiText.TaxZones[i],
                    () => ChangeTax(zone, -1), () => ChangeTax(zone, 1), out _taxRateTexts[i]);
            }
            _taxIncentiveLoss = PanelKit.Line(income, "", XUi.Secondary);
            _taxIncentiveLoss.AddToClassList("x-line--end");
            _busFareIncome = PanelKit.ValueRow(income, UiText.BusFares);
            _metroFareIncome = PanelKit.ValueRow(income, UiText.MetroFares);
            _railFareIncome = PanelKit.ValueRow(income, UiText.RailFares);
            _ferryFareIncome = PanelKit.ValueRow(income, UiText.FerryFares);
            _farmIncome = PanelKit.ValueRow(income, UiText.FarmIncome);
            _cargoExportIncome = PanelKit.ValueRow(income, UiText.CargoExportIncome);

            PanelKit.Section(income, UiText.LoanHeader);
            PanelKit.Line(income, UiText.LoanTerms(V2.CityEconomyV2.LoanAmount, V2.CityEconomyV2.LoanRepaid,
                V2.CityEconomyV2.LoanRepayment), XUi.Secondary);
            _loanBalanceText = PanelKit.Line(income, "", XUi.Body);
            _loanButton = XUi.Button(UiText.TakeLoan, TakeLoanV2, ButtonKind.Secondary);
            _loanButton.AddToClassList("x-budget__loan");
            income.Add(_loanButton);

            PanelKit.Section(income, UiText.LogisticsReportHeader);
            for (int i = 0; i < _logisticsTexts.Length; i++)
                _logisticsTexts[i] = PanelKit.ValueRow(income, UiText.LogisticsReportLines[i]);

            PanelKit.Section(spending, UiText.Spending);
            for (int i = 0; i < _spendingTexts.Length; i++)
                _spendingTexts[i] = PanelKit.ValueRow(spending, UiText.SpendingLines[i]);
            PanelKit.Section(spending, UiText.ServiceFundingHeader);
            for (int i = 0; i < _fundingRateTexts.Length; i++)
            {
                var service = (BudgetService)i;
                AddStepperRow(spending, UiText.FundedServices[i],
                    () => ChangeFunding(service, -V2.CityEconomyV2.FundingStep),
                    () => ChangeFunding(service, V2.CityEconomyV2.FundingStep), out _fundingRateTexts[i]);
            }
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
            else ShowBudgetTab(page == PolicyPage);
        }

        private void ShowBudgetPage(int page)
        {
            _budgetPage = page;
            for (int i = 0; i < _budgetPages.Length; i++) PanelKit.Show(_budgetPages[i], i == page);
            PanelKit.Show(_budgetSummary, page == AccountsPage);
            _budgetTabs.Selected = page;
        }

        private void ShowStatisticsTab()
        {
            ShowBudgetPage(StatisticsPage);
            RefreshStatisticsPage(force: true);
        }

        private void ShowBudgetTab(bool policies)
        {
            ShowBudgetPage(policies ? PolicyPage : AccountsPage);
            RefreshBudgetPanel();
        }

        private void ChangeFunding(BudgetService service, int delta)
        {
            if (_worldV2 == null) return;
            var economy = _worldV2.City.Economy;
            economy.SetFunding(service, economy.GetFunding(service) + delta);
            _budgetShownTick = -1;
            _cityDirty = true;
            _audio?.PlayBuild();
            RefreshBudgetPanel();
        }

        private void TakeLoanV2()
        {
            if (_worldV2 == null) return;
            if (!_worldV2.City.Economy.TryTakeLoan())
            {
                ShowToast(UiText.LoanLimitReached, ChipKind.Warning, UiIcon.Info);
                return;
            }
            ShowToast(UiText.LoanTaken, ChipKind.Good, UiIcon.Info);
            _budgetShownTick = -1;
            _cityDirty = true;
            _audio?.PlayBuild();
            RefreshBudgetPanel();
        }

        private void ChangeTax(TaxZone zone, int delta)
        {
            if (_worldV2 == null) return;
            var economy = _worldV2.City.Economy;
            economy.SetTaxRate(zone, economy.GetTaxRate(zone) + delta);
            _budgetShownTick = -1;
            _cityDirty = true;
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
            var economy = _worldV2.City.Economy;
            if (_budgetShownCity == _worldV2 && _budgetShownTick == economy.TickCount && _budgetShownCash == economy.Money) return;
            _budgetShownCity = _worldV2;
            _budgetShownTick = economy.TickCount;
            _budgetShownCash = economy.Money;
            BudgetReport budget = economy.Budget;
            Span<int> taxes = stackalloc int[] { budget.ResidentialTax, budget.CommercialTax, budget.IndustrialTax };
            for (int i = 0; i < 3; i++)
            {
                _taxRateTexts[i].text = HudFormat.Percent(economy.GetTaxRate((TaxZone)i));
                _taxAmountTexts[i].text = HudFormat.Money(taxes[i]);
            }
            _busFareIncome.text = HudFormat.Money(budget.BusFares);
            _metroFareIncome.text = HudFormat.Money(budget.MetroFares);
            _railFareIncome.text = HudFormat.Money(budget.RailFares);
            _ferryFareIncome.text = HudFormat.Money(budget.FerryFares);
            _farmIncome.text = HudFormat.Money(budget.FarmIncome);
            _cargoExportIncome.text = HudFormat.Money(budget.CargoExportIncome);
            PanelKit.Show(_taxIncentiveLoss, budget.TaxIncentiveLoss > 0);
            _taxIncentiveLoss.text = UiText.TaxIncentiveLoss(budget.TaxIncentiveLoss);
            Span<int> lines = stackalloc int[] { budget.Roads, budget.Power, budget.Education, budget.Health, budget.Police, budget.Fire,
                budget.Garbage, budget.Other, budget.Admin, budget.Loan, budget.BusOperations, budget.MetroOperations,
                budget.RailOperations, budget.FerryOperations, budget.Policies, budget.WaterAndSewage };
            for (int i = 0; i < lines.Length; i++)
                _spendingTexts[i].text = HudFormat.Money(lines[i]);
            for (int i = 0; i < _fundingRateTexts.Length; i++)
                _fundingRateTexts[i].text = HudFormat.Percent(economy.GetFunding((BudgetService)i));
            _loanBalanceText.text = UiText.LoanBalance(economy.LoanBalance);
            _loanButton.SetEnabled(economy.CanTakeLoan);
            var logistics = _worldV2.Logistics;
            _logisticsTexts[0].text = HudFormat.Count(logistics.FarmTrucks);
            _logisticsTexts[1].text = HudFormat.Count(logistics.FarmDeliveries);
            _logisticsTexts[2].text = HudFormat.Count(logistics.FarmUnits);
            _logisticsTexts[3].text = HudFormat.Count(logistics.FreightJobs);
            _logisticsTexts[4].text = HudFormat.Count(logistics.ExportedUnits);
            _logisticsTexts[5].text = HudFormat.Count(logistics.EmergencyResponses);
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
