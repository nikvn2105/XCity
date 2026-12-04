using System;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    // Budget panel, opened by tapping the money stat: income per zone with its tax rate, spending per
    // line with funding for the five services. Changes apply from the next tick.
    public partial class XCityBootstrap
    {
        private const int FundingStep = 10;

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
        private CitySimulation _budgetShownCity;
        private readonly Text[] _taxRateTexts = new Text[3];
        private readonly Text[] _taxAmountTexts = new Text[3];
        private readonly Text[] _fundingTexts = new Text[5];
        private readonly Text[] _spendingTexts = new Text[UiText.SpendingLines.Length];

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
            RefreshMetroPanel();
            RefreshRailPanel();
            RefreshFerryPanel();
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
            _logisticsTab = DistrictButton(_budgetPanel.transform, UiText.LogisticsTab, ShowLogisticsTab);
            Place((RectTransform)_logisticsTab.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(416f, -99f), new Vector2(540f, -99f + UiTheme.MinTouch));
            if (_worldV2 != null)
            {
                _policyTab.gameObject.SetActive(false);
                _logisticsTab.gameObject.SetActive(false);
            }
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

            _loanButton = DistrictButton(income, UiText.TakeLoan, () =>
            {
                _cityDirty |= _city.TryTakeLoan();
                RefreshHUD();
            });
            _loanButton.gameObject.SetActive(_worldV2 == null);
            _loanButton.interactable = _worldV2 == null && _city.CanTakeLoan;

            for (int i = 0; i < _spendingTexts.Length; i++)
            {
                int service = i - 2; // lines 2-6 are the funded services
                bool funded = _worldV2 == null && service >= 0 && service < _fundingTexts.Length;
                Text rate = null;
                _spendingTexts[i] = funded
                    ? AddBudgetRow(spending, service == (int)BudgetService.Garbage ? UiText.GarbageBulkOutput : UiText.SpendingLines[i],
                        () => ChangeFunding((BudgetService)service, -FundingStep),
                        () => ChangeFunding((BudgetService)service, FundingStep), out rate)
                    : AddBudgetRow(spending, UiText.SpendingLines[i], null, null, out rate);
                if (funded) _fundingTexts[service] = rate;
            }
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
            HideLogisticsTab();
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
            HideLogisticsTab();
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
            if (_worldV2 != null)
            {
                var economy = _worldV2.City.Economy;
                economy.SetTaxRate(zone, economy.GetTaxRate(zone) + delta);
            }
            else _city.SetTaxRate(zone, _city.GetTaxRate(zone) + delta);
            _budgetShownTick = -1;
            _cityDirty = true;
            _audio?.PlayBuild();
            RefreshBudgetPanel();
        }

        private void ChangeFunding(BudgetService service, int delta)
        {
            _city.SetFunding(service, _city.GetFunding(service) + delta);
            _budgetShownTick = -1;
            _cityDirty = true;
            _audio?.PlayBuild();
            RefreshHUD(); // reach changed: refresh overlays and the info panel too
        }

        private void RefreshBudgetPanel()
        {
            if (!BudgetOpen) return;
            if (_logisticsPage != null && _logisticsPage.gameObject.activeSelf)
            {
                RefreshLogisticsTab();
                return;
            }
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
            if (_budgetShownCity == _city && _budgetShownTick == DisplayTick && _budgetShownCash == (_worldV2?.City.Economy.Money ?? _city.Money)) return;
            _budgetShownCity = _city;
            _budgetShownTick = DisplayTick;
            _budgetShownCash = _worldV2?.City.Economy.Money ?? _city.Money;
            BudgetReport budget = _worldV2?.City.Economy.Budget ?? _city.LastBudget;
            Span<int> taxes = stackalloc int[] { budget.ResidentialTax, budget.CommercialTax, budget.IndustrialTax };
            for (int i = 0; i < 3; i++)
            {
                _taxRateTexts[i].text = $"{(_worldV2?.City.Economy.GetTaxRate((TaxZone)i) ?? _city.GetTaxRate((TaxZone)i))}%";
                _taxAmountTexts[i].text = $"${taxes[i]:N0}";
            }
            for (int i = 0; i < _fundingTexts.Length; i++)
                if (_fundingTexts[i] != null) _fundingTexts[i].text = $"{_city.GetFunding((BudgetService)i)}%";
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
            var economy = _worldV2?.City.Economy;
            if (economy != null)
            {
                _budgetBalance.text = UiText.BudgetBalance(economy.Money, 0);
                _budgetAverage.text = economy.TickCount == 0 ? UiText.BudgetWaitingForTicks :
                    UiText.BudgetOperatingAverage((decimal)economy.CumulativeOperatingResult / economy.TickCount, (int)System.Math.Min(economy.TickCount, int.MaxValue));
                _budgetCapital.text = UiText.TotalConstructionSpending(economy.CumulativeCapex);
                _budgetWarning.gameObject.SetActive(false);
                _budgetCostsTitle.gameObject.SetActive(budget.Spending > 0);
            }
            else
            {
                _budgetBalance.text = _city.Sandbox ? UiText.BudgetSandbox : UiText.BudgetBalance(_budgetShownCash, _worldV2 == null ? _city.LoanBalance : 0);
                _budgetAverage.text = _city.BudgetSampleCount == 0 ? UiText.BudgetWaitingForTicks :
                    UiText.BudgetOperatingAverage(_city.AverageOperatingNet, _city.BudgetSampleCount);
                _budgetCapital.text = _city.Sandbox ? "" : UiText.BudgetCapitalAndBorrowing(_city.BudgetCapitalSpendingToday, _city.BudgetBorrowedToday);
                long? runway = _city.TicksUntilCashShortfall();
                bool inDebt = !_city.Sandbox && _city.Money < 0;
                _budgetWarning.color = inDebt ? new Color(1f, .48f, .48f) : UiTheme.Gold;
                _budgetWarning.text = inDebt ? UiText.BudgetDebtCountdown(CitySimulation.BankruptcyTicks - _city.TicksInDebt) :
                    runway.HasValue ? UiText.BudgetRunway(runway.Value) : "";
                _budgetWarning.gameObject.SetActive(_budgetWarning.text.Length > 0);
                _budgetCostsTitle.gameObject.SetActive(_city.BudgetSampleCount > 0 && budget.Spending > 0);
            }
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
            _budgetCapital.gameObject.SetActive(economy != null || !_city.Sandbox);

            int net = budget.Net;
            string netColor = net < 0 ? "#ff7a7a" : "#5fe09a";
            _budgetSummary.text = $"{UiText.Income} ${budget.Income:N0} · {UiText.Spending} ${budget.Spending:N0} · " +
                $"<color={netColor}><b>{net:+#,##0;-#,##0;0}</b></color>{UiText.PerTick}";
        }
    }
}
