using System;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    // Budget panel, opened by tapping the money stat: income per zone with its tax rate, spending per
    // line with funding for the five services. Changes apply from the next tick.
    public partial class XCityBootstrap
    {
        private GameObject _budgetPanel;
        private Text _budgetSummary, _budgetBalance, _budgetAverage, _budgetCapital, _budgetWarning;
        private Text _budgetCostsTitle;
        private readonly Text[] _budgetLargestCosts = new Text[3];
        private Text _busFareIncome, _metroFareIncome, _railFareIncome, _ferryFareIncome;
        private Text _cargoExportIncome, _farmIncome, _taxIncentiveLoss;
        private RectTransform _budgetAccounts;
        private Button _budgetTab, _policyTab;
        private long _budgetShownTick = -1;
        private int _budgetShownCash;
        private V2.CityWorldV2 _budgetShownCity;
        private readonly Text[] _taxRateTexts = new Text[3];
        private readonly Text[] _taxAmountTexts = new Text[3];
        private readonly Text[] _spendingTexts = new Text[UiText.SpendingLines.Length];
        private readonly Text[] _fundingRateTexts = new Text[4];
        private readonly Text[] _fundingAmountTexts = new Text[4];
        private readonly Text[] _logisticsTexts = new Text[6];
        private Text _loanBalanceText, _loanTermsText;
        private Button _loanButton;

        private bool BudgetOpen => _budgetPanel != null && _budgetPanel.activeSelf;

        private void ToggleBudget()
        {
            CancelGesture();
            CloseBuildPicker();
            if (_budgetPanel == null) BuildBudgetPanel();
            else _budgetPanel.SetActive(!_budgetPanel.activeSelf);
            _audio?.PlayPanel(BudgetOpen);
            if (BudgetOpen)
            {
                FitBudgetPanel();
                _budgetPanel.transform.SetAsLastSibling();
                if (_statisticsPage != null && _statisticsPage.gameObject.activeSelf) RefreshStatisticsPage(force: true);
                else RefreshBudgetPanel();
            }
        }

        private void BuildBudgetPanel()
        {
            Font font = UiTheme.Font;
            _budgetPanel = CreatePanel(_safeAreaRoot, "Budget", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-390, -320), new Vector2(390, 320), new Color(UiTheme.Panel.r, UiTheme.Panel.g, UiTheme.Panel.b, 0.94f));
            UiTheme.Float(_budgetPanel.GetComponent<Image>(), 18f);

            Text title = CreateLabel(_budgetPanel.transform, font, UiTheme.TitleSize, UiTheme.Text, TextAnchor.MiddleLeft);
            Place(title.rectTransform, new Vector2(0, 1), Vector2.one, new Vector2(20, -52), new Vector2(-70, -12));
            title.fontStyle = FontStyle.Bold;
            title.text = UiText.Budget;
            _budgetSummary = CreateLabel(_budgetPanel.transform, font, UiTheme.SmallSize, UiTheme.TextSoft, TextAnchor.MiddleRight);
            Place(_budgetSummary.rectTransform, new Vector2(0, 1), Vector2.one, new Vector2(150, -52), new Vector2(-70, -12));
            _budgetSummary.supportRichText = true;

            Button close = CreateIconButton(_budgetPanel.transform, UiIcon.Close, "CloseBudget", 20);
            Place((RectTransform)close.transform, Vector2.one, Vector2.one,
                new Vector2(-UiTheme.MinTouch - 12, -UiTheme.MinTouch - 10), new Vector2(-12, -10));
            close.onClick.AddListener(ToggleBudget);

            _budgetTab = AddBudgetTab(UiText.Budget, 20f, false);
            _policyTab = AddBudgetTab(UiText.Policies, 152f, true);
            _statisticsTab = DistrictButton(_budgetPanel.transform, UiText.Statistics, ShowStatisticsTab);
            Place((RectTransform)_statisticsTab.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(284f, -99f), new Vector2(408f, -99f + UiTheme.MinTouch));
            _budgetTab.image.color = UiTheme.Active;
            _budgetAccounts = BuildRect(_budgetPanel.transform, "Accounts", Vector2.zero, Vector2.one,
                new Vector2(20f, 10f), new Vector2(-20f, -110f));

            var viewport = _budgetAccounts;
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.viewport = viewport;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 25f;

            var columns = BuildRect(viewport, "BudgetColumns", new Vector2(0, 1), Vector2.one, Vector2.zero, Vector2.zero);
            columns.pivot = new Vector2(.5f, 1f);
            scroll.content = columns;
            var layout = columns.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 20f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
            columns.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Transform income = CreateBudgetColumn(columns, UiText.Income);
            Transform spending = CreateBudgetColumn(columns, UiText.Spending);


            AddBudgetLedger(income);
            for (int i = 0; i < 3; i++)
            {
                var zone = (TaxZone)i;
                _taxAmountTexts[i] = AddBudgetRow(income, UiText.TaxZones[i],
                    () => ChangeTax(zone, -1), () => ChangeTax(zone, 1), out _taxRateTexts[i]);
            }
            _taxIncentiveLoss = CreateLabel(income, font, UiTheme.TinySize, UiTheme.TextMuted, TextAnchor.MiddleRight);
            _taxIncentiveLoss.gameObject.AddComponent<LayoutElement>().minHeight = 20f;
            _busFareIncome = AddBudgetRow(income, UiText.BusFares, null, null, out _);
            _metroFareIncome = AddBudgetRow(income, UiText.MetroFares, null, null, out _);
            _railFareIncome = AddBudgetRow(income, UiText.RailFares, null, null, out _);
            _ferryFareIncome = AddBudgetRow(income, UiText.FerryFares, null, null, out _);
            _farmIncome = AddBudgetRow(income, UiText.FarmIncome, null, null, out _);
            _cargoExportIncome = AddBudgetRow(income, UiText.CargoExportIncome, null, null, out _);

            for (int i = 0; i < _spendingTexts.Length; i++)
                _spendingTexts[i] = AddBudgetRow(spending, UiText.SpendingLines[i], null, null, out _);

            AddLedgerLine(spending, UiText.ServiceFundingHeader, UiTheme.TextMuted, 24f).fontStyle = FontStyle.Bold;
            for (int i = 0; i < _fundingRateTexts.Length; i++)
            {
                var service = (BudgetService)i;
                _fundingAmountTexts[i] = AddBudgetRow(spending, UiText.FundedServices[i],
                    () => ChangeFunding(service, -V2.CityEconomyV2.FundingStep), () => ChangeFunding(service, V2.CityEconomyV2.FundingStep),
                    out _fundingRateTexts[i]);
            }

            AddLedgerLine(income, UiText.LoanHeader, UiTheme.TextMuted, 24f).fontStyle = FontStyle.Bold;
            _loanTermsText = AddLedgerLine(income, UiText.LoanTerms(V2.CityEconomyV2.LoanAmount, V2.CityEconomyV2.LoanRepaid,
                V2.CityEconomyV2.LoanRepayment), UiTheme.TextSoft, 20f);
            _loanBalanceText = AddLedgerLine(income, "", UiTheme.Text, 20f);
            _loanButton = CreateHudButton(income, UiTheme.Font, UiText.TakeLoan, "TakeLoan");
            _loanButton.gameObject.AddComponent<LayoutElement>().minHeight = UiTheme.MinTouch;
            _loanButton.onClick.AddListener(TakeLoanV2);

            AddLedgerLine(income, UiText.LogisticsReportHeader, UiTheme.TextMuted, 24f).fontStyle = FontStyle.Bold;
            for (int i = 0; i < _logisticsTexts.Length; i++)
                _logisticsTexts[i] = AddBudgetRow(income, UiText.LogisticsReportLines[i], null, null, out _);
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
                ShowToast(UiText.LoanLimitReached, UiTheme.Warning, UiIcon.Info);
                return;
            }
            ShowToast(UiText.LoanTaken, UiTheme.Positive, UiIcon.Info);
            _budgetShownTick = -1;
            _cityDirty = true;
            _audio?.PlayBuild();
            RefreshBudgetPanel();
        }

        private void FitBudgetPanel()
        {
            if (_budgetPanel == null) return;
            var rect = (RectTransform)_budgetPanel.transform;
            float height = _safeAreaRoot.rect.height;
            if (height > 24f) rect.sizeDelta = new Vector2(rect.sizeDelta.x, Mathf.Min(640f, height - 24f));
        }

        private void AddBudgetLedger(Transform column)
        {
            AddLedgerLine(column, UiText.BudgetCashAndDebtHeader, UiTheme.TextMuted, 22f).fontStyle = FontStyle.Bold;
            _budgetBalance = AddLedgerLine(column, "", UiTheme.Text, 20f);
            _budgetAverage = AddLedgerLine(column, "", UiTheme.TextSoft, 20f);
            _budgetCapital = AddLedgerLine(column, "", UiTheme.TextSoft, 20f);
            _budgetWarning = AddLedgerLine(column, "", UiTheme.Gold, 22f);
            _budgetCostsTitle = AddLedgerLine(column, UiText.BudgetLargestCosts, UiTheme.TextMuted, 22f);
            for (int i = 0; i < _budgetLargestCosts.Length; i++)
                _budgetLargestCosts[i] = AddLedgerLine(column, "", UiTheme.TextSoft, 20f);
        }

        private Text AddLedgerLine(Transform parent, string text, Color color, float height)
        {
            Text label = CreateLabel(parent, UiTheme.Font, UiTheme.SmallSize, color, TextAnchor.MiddleLeft);
            label.text = text;
            label.gameObject.AddComponent<LayoutElement>().minHeight = height;
            return label;
        }

        private Button AddBudgetTab(string title, float left, bool policies)
        {
            Button button = DistrictButton(_budgetPanel.transform, title, () => ShowBudgetTab(policies));
            Place((RectTransform)button.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(left, -99f), new Vector2(left + 124f, -99f + UiTheme.MinTouch));
            return button;
        }

        private void ShowStatisticsTab()
        {
            if (_statisticsPage == null) BuildStatisticsPage();
            _statisticsPage.gameObject.SetActive(true);
            _budgetAccounts.gameObject.SetActive(false);
            if (_policyPage != null) _policyPage.gameObject.SetActive(false);
            _budgetSummary.gameObject.SetActive(false);
            _budgetTab.image.color = _policyTab.image.color = UiTheme.Button;
            _statisticsTab.image.color = UiTheme.Active;
            RefreshStatisticsPage(force: true);
        }

        private void ShowBudgetTab(bool policies)
        {
            if (_statisticsPage != null) _statisticsPage.gameObject.SetActive(false);
            _statisticsTab.image.color = UiTheme.Button;
            if (policies && _policyPage == null) BuildPolicyPage();
            _budgetAccounts.gameObject.SetActive(!policies);
            if (_policyPage != null) _policyPage.gameObject.SetActive(policies);
            _budgetSummary.gameObject.SetActive(!policies);
            _budgetTab.image.color = policies ? UiTheme.Button : UiTheme.Active;
            _policyTab.image.color = policies ? UiTheme.Active : UiTheme.Button;
            RefreshBudgetPanel();
        }

        private Transform CreateBudgetColumn(Transform parent, string heading)
        {
            var column = new GameObject("Column", typeof(RectTransform));
            column.transform.SetParent(parent, false);
            var columnSize = column.AddComponent<LayoutElement>();
            columnSize.preferredWidth = 0;
            columnSize.flexibleWidth = 1;
            var layout = column.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 1;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            Text label = CreateLabel(column.transform, UiTheme.Font, UiTheme.TinySize, UiTheme.TextMuted, TextAnchor.MiddleLeft);
            label.fontStyle = FontStyle.Bold;
            label.text = heading;
            label.gameObject.AddComponent<LayoutElement>().minHeight = 24f;
            return column.transform;
        }

        private Text AddBudgetRow(Transform column, string name, Action minus, Action plus, out Text rate)
        {
            var row = new GameObject("Row", typeof(RectTransform));
            row.transform.SetParent(column, false);
            row.AddComponent<LayoutElement>().minHeight = minus != null ? UiTheme.MinTouch : 24f;
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 6;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;

            Text label = CreateLabel(row.transform, UiTheme.Font, UiTheme.SmallSize, UiTheme.Text, TextAnchor.MiddleLeft);
            label.text = name;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 12;
            label.resizeTextMaxSize = UiTheme.SmallSize;
            label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            rate = null;
            if (minus != null)
            {
                AddStepButton(row.transform, "−", minus);
                rate = CreateLabel(row.transform, UiTheme.Font, UiTheme.SmallSize, UiTheme.Text, TextAnchor.MiddleCenter);
                rate.fontStyle = FontStyle.Bold;
                rate.gameObject.AddComponent<LayoutElement>().preferredWidth = 48f;
                AddStepButton(row.transform, "+", plus);
            }

            Text amount = CreateLabel(row.transform, UiTheme.Font, UiTheme.SmallSize, UiTheme.TextSoft, TextAnchor.MiddleRight);
            amount.horizontalOverflow = HorizontalWrapMode.Wrap;
            amount.resizeTextForBestFit = true;
            amount.resizeTextMinSize = 12;
            amount.resizeTextMaxSize = UiTheme.SmallSize;
            amount.gameObject.AddComponent<LayoutElement>().preferredWidth = 92f;
            return amount;
        }

        private void AddStepButton(Transform row, string label, Action action)
        {
            Button button = CreateHudButton(row, UiTheme.Font, label, "Step");
            var size = button.gameObject.AddComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = UiTheme.MinTouch;
            size.minHeight = size.preferredHeight = UiTheme.MinTouch;
            button.onClick.AddListener(() => action());
        }

        private static void Place(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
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
            if (_statisticsPage != null && _statisticsPage.gameObject.activeSelf)
            {
                RefreshStatisticsPage();
                return;
            }
            if (!_budgetAccounts.gameObject.activeSelf)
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
                _taxRateTexts[i].text = $"{economy.GetTaxRate((TaxZone)i)}%";
                _taxAmountTexts[i].text = $"${taxes[i]:N0}";
            }
            _busFareIncome.text = $"${budget.BusFares:N0}";
            _metroFareIncome.text = $"${budget.MetroFares:N0}";
            _railFareIncome.text = $"${budget.RailFares:N0}";
            _ferryFareIncome.text = $"${budget.FerryFares:N0}";
            _farmIncome.text = $"${budget.FarmIncome:N0}";
            _cargoExportIncome.text = $"${budget.CargoExportIncome:N0}";
            _taxIncentiveLoss.gameObject.SetActive(budget.TaxIncentiveLoss > 0);
            _taxIncentiveLoss.text = $"{UiText.TaxIncentive} −${budget.TaxIncentiveLoss:N0}";
            Span<int> lines = stackalloc int[] { budget.Roads, budget.Power, budget.Education, budget.Health, budget.Police, budget.Fire,
                budget.Garbage, budget.Other, budget.Admin, budget.Loan, budget.BusOperations, budget.MetroOperations,
                budget.RailOperations, budget.FerryOperations, budget.Policies, budget.WaterAndSewage };
            for (int i = 0; i < lines.Length; i++)
                _spendingTexts[i].text = $"${lines[i]:N0}";
            for (int i = 0; i < _fundingRateTexts.Length; i++)
            {
                int percent = economy.GetFunding((BudgetService)i);
                _fundingRateTexts[i].text = $"{percent}%";
                _fundingAmountTexts[i].text = "";
            }
            _loanBalanceText.text = UiText.LoanBalance(economy.LoanBalance);
            _loanButton.interactable = economy.CanTakeLoan;
            var logistics = _worldV2.Logistics;
            _logisticsTexts[0].text = logistics.FarmTrucks.ToString("N0");
            _logisticsTexts[1].text = logistics.FarmDeliveries.ToString("N0");
            _logisticsTexts[2].text = logistics.FarmUnits.ToString("N0");
            _logisticsTexts[3].text = logistics.FreightJobs.ToString("N0");
            _logisticsTexts[4].text = logistics.ExportedUnits.ToString("N0");
            _logisticsTexts[5].text = logistics.EmergencyResponses.ToString("N0");
            _budgetBalance.text = UiText.BudgetBalance(economy.Money, economy.LoanBalance);
            _budgetAverage.text = economy.TickCount == 0 ? UiText.BudgetWaitingForTicks :
                UiText.BudgetOperatingAverage((decimal)economy.CumulativeOperatingResult / economy.TickCount, (int)System.Math.Min(economy.TickCount, int.MaxValue));
            _budgetCapital.text = UiText.TotalConstructionSpending(economy.CumulativeCapex);
            _budgetWarning.gameObject.SetActive(economy.TicksInDebt > 0);
            if (economy.TicksInDebt > 0)
                _budgetWarning.text = UiText.BudgetDebtCountdown(CityBuildRules.BankruptcyTicks - economy.TicksInDebt);
            _budgetCostsTitle.gameObject.SetActive(budget.Spending > 0);
            for (int rank = 0; rank < _budgetLargestCosts.Length; rank++)
            {
                int largest = 0;
                for (int i = 1; i < lines.Length; i++)
                    if (lines[i] > lines[largest]) largest = i;
                var label = _budgetLargestCosts[rank];
                label.gameObject.SetActive(lines[largest] > 0);
                if (lines[largest] > 0) label.text = UiText.BudgetLargestCost(UiText.SpendingLines[largest], lines[largest]);
                lines[largest] = 0;
            }

            int net = budget.Net;
            string netColor = net < 0 ? "#ff7a7a" : "#5fe09a";
            _budgetSummary.text = $"{UiText.Income} ${budget.Income:N0} · {UiText.Spending} ${budget.Spending:N0} · " +
                $"<color={netColor}><b>{net:+#,##0;-#,##0;0}</b></color>{UiText.PerTick}";
        }
    }
}
