#if XCITY_CAPTURE_PREVIEW
using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using Button = UnityEngine.UIElements.Button;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureBudgetPreview()
        {
            yield return PreparePanelPreview();
            if (!PreviewStep(() =>
            {
                AddPreviewDistricts();
                ToggleBudget();
                Expect(BudgetOpen && _budgetPage == AccountsPage, "The budget did not open on its accounts.");
            })) yield break;
            yield return PanelShot(_budgetScreen.Panel, "budget");
            if (_panelPreviewFailed) yield break;

            if (!PreviewStep(() =>
            {
                var economy = _worldV2.City.Economy;
                PreviewClick(_powerFeeRate.parent[1]);
                PreviewClick(_waterFeeRate.parent[3]);
                Expect(economy.PowerFeePercent == 90 && _powerFeeRate.text == HudFormat.Percent(90) &&
                    economy.WaterFeePercent == 110 && _waterFeeRate.text == HudFormat.Percent(110),
                    "Utility fee steps did not independently update the displayed rates.");
                ((ScrollView)_budgetPages[AccountsPage]).ScrollTo(_waterFeeRate.parent);
            })) yield break;
            yield return PanelShot(_budgetScreen.Panel, "budget-utility-fees");
            if (_panelPreviewFailed) yield break;

            if (!PreviewStep(() =>
            {
                var economy = _worldV2.City.Economy;
                int rate = economy.GetTaxRate(TaxZone.Residential);
                var row = _taxRateTexts[0].parent;
                PreviewClick(row[3]);
                Expect(economy.GetTaxRate(TaxZone.Residential) == rate + 1 &&
                    _taxRateTexts[0].text == HudFormat.Percent(rate + 1), "The tax step did not raise the rate.");
                PreviewClick(row[1]);
                Expect(economy.GetTaxRate(TaxZone.Residential) == rate, "The tax step did not lower the rate.");
                ((ScrollView)_budgetPages[AccountsPage]).scrollOffset = new Vector2(0f, 100000f);
            })) yield break;
            yield return PanelShot(_budgetScreen.Panel, "budget-end");
            if (_panelPreviewFailed) yield break;

            if (!PreviewStep(() =>
            {
                PreviewClick(_budgetTabs[PolicyPage]);
                Expect(_budgetPage == PolicyPage && _policyIds.Count > 1 && _policyRows[0].Button.ClassListContains("x-district--selected"),
                    "The policy tab did not list the districts with the first selected.");
                PreviewClick(_policyRows[1].Button);
                var districts = _worldV2.City.Districts;
                districts.TryGetSummary(_selectedPolicyDistrict, out var before);
                Expect(before.Id == _policyIds[1], "Tapping a district did not select it.");
                PreviewClick(_policyToggles[0][1 - _policyToggles[0].Selected]);
                districts.TryGetSummary(_selectedPolicyDistrict, out var after);
                Expect(after.PolicyFlags == (before.PolicyFlags ^ (uint)Policies[0]), "The policy choice did not update the district.");
                RefreshBudgetPanel();
                PreviewClick(_policyToggles[0][1 - _policyToggles[0].Selected]);
                districts.TryGetSummary(_selectedPolicyDistrict, out after);
                Expect(after.PolicyFlags == before.PolicyFlags, "The policy choice did not switch back.");
            })) yield break;
            yield return PanelShot(_budgetScreen.Panel, "policies");
            if (_panelPreviewFailed) yield break;

            if (!PreviewStep(() =>
            {
                PreviewClick(_budgetScreen.Panel.Q<Button>(className: "x-close"));
                Expect(!BudgetOpen, "The close button did not close the budget.");
            })) yield break;
            Debug.Log($"XCITY_BUDGET {Screen.width}x{Screen.height} accounts=pass policies=pass layout=pass");
            Application.Quit();
        }

        private IEnumerator CaptureStatisticsPreview()
        {
            yield return PreparePanelPreview();
            if (!PreviewStep(() =>
            {
                AddPreviewDistricts();
                AddPreviewHistory();
                PreviewClick(_statisticsHudButton);
                var overview = _statisticsPages[(int)StatisticsView.Overview];
                Expect(BudgetOpen && _budgetPage == StatisticsPage && _statisticsView == StatisticsView.Overview &&
                    overview.Q<ScrollView>() == null, "The HUD did not open the statistics overview.");
            })) yield break;
            yield return PanelShot(_budgetScreen.Panel, "statistics");
            if (_panelPreviewFailed) yield break;

            if (!PreviewStep(() =>
            {
                var bounds = _statisticsPages[(int)StatisticsView.Overview].worldBound;
                foreach (var tile in _statisticsTiles)
                {
                    var tileBounds = tile.Button.worldBound;
                    Expect(tileBounds.height >= 44f && bounds.Contains(tileBounds.min) &&
                        tileBounds.xMax <= bounds.xMax && tileBounds.yMax <= bounds.yMax,
                        "A statistics tile did not fit in the overview.");
                }
                Expect(_statisticsDistrictsButton.resolvedStyle.whiteSpace == WhiteSpace.NoWrap &&
                    _statisticsTiles[(int)StatisticsView.Milestone - 1].Value.text ==
                    HudFormat.Count(_worldV2.City.Economy.HighestMilestoneReached + 1),
                    "The district button or milestone number did not use its single-line layout.");

                PreviewClick(_statisticsTiles[(int)StatisticsView.Finance - 1].Button);
                var funds = _worldV2.City.Economy.DailyHistory;
                funds.GetMinMaxLatest(V2.DailyHistoryV2.MetricFunds, out int min, out int max, out _);
                Expect(_statisticsView == StatisticsView.Finance &&
                    _statisticsBars[V2.DailyHistoryV2.MetricFunds].Info.text ==
                    UiText.StatsHistoryRange(funds[0].Day, funds.Latest.Day, min, max, V2.DailyHistoryV2.MetricFunds),
                    "The finance tile did not open its chart.");
            })) yield break;
            yield return PanelShot(_budgetScreen.Panel, "statistics-money");
            if (_panelPreviewFailed) yield break;

            if (!PreviewStep(() =>
            {
                PreviewClick(_statisticsPages[(int)StatisticsView.Finance].Q<Button>(className: "x-stats__back"));
                Expect(_statisticsView == StatisticsView.Overview, "The finance back button did not return to the overview.");
                PreviewClick(_statisticsTiles[(int)StatisticsView.Happiness - 1].Button);
                Expect(_statisticsChart.Count == _historyV2.Count, "The happiness chart did not receive the history.");
                _statisticsChart.Selected(10);
                Expect(_statSelection.text == UiText.StatsPoint(_historyV2[10], HappinessChartMetric),
                    "Picking a day did not show its happiness.");
            })) yield break;
            yield return PanelShot(_budgetScreen.Panel, "statistics-happiness");
            if (_panelPreviewFailed) yield break;

            if (!PreviewStep(() =>
            {
                PreviewClick(_statisticsPages[(int)StatisticsView.Happiness].Q<Button>(className: "x-stats__back"));
                PreviewClick(_statisticsDistrictsButton);
                PreviewClick(_statHeaders[1]);
                Expect(_statisticsView == StatisticsView.Districts && _statColumn == 1 && _statDescending &&
                    _statHeaders[1].text == UiText.StatsSorted(UiText.StatsColumns[1], true), "The population header did not sort.");
            })) yield break;
            yield return PanelShot(_budgetScreen.Panel, "statistics-districts");
            if (_panelPreviewFailed) yield break;

            if (!PreviewStep(() =>
            {
                PreviewClick(_statisticsPages[(int)StatisticsView.Districts].Q<Button>(className: "x-stats__back"));
                PreviewClick(_statisticsTiles[(int)StatisticsView.Population - 1].Button);
            })) yield break;
            yield return PanelShot(_budgetScreen.Panel, "statistics-population");
            if (_panelPreviewFailed) yield break;

            if (!PreviewStep(() =>
            {
                PreviewClick(_statisticsPages[(int)StatisticsView.Population], UiText.StatsHousing);
                Expect(_statisticsView == StatisticsView.Housing && _housingDistrictLabel.text.Length > 0, "The housing page did not open.");
            })) yield break;
            yield return PanelShot(_budgetScreen.Panel, "statistics-housing");
            if (_panelPreviewFailed) yield break;

            if (!PreviewStep(() =>
            {
                PreviewClick(_housingPage, UiText.StatsHousingBack);
                Expect(_statisticsView == StatisticsView.Population, "The housing page did not go back to population.");
                PreviewClick(_budgetTabs[AccountsPage]);
                PreviewClick(_budgetTabs[StatisticsPage]);
                Expect(_statisticsView == StatisticsView.Overview, "The statistics tab did not return to the same overview.");
            })) yield break;
            foreach (var (view, name) in new[]
            {
                (StatisticsView.Traffic, "statistics-traffic"),
                (StatisticsView.Services, "statistics-services"),
                (StatisticsView.Milestone, "statistics-milestone")
            })
            {
                if (!PreviewStep(() => PreviewClick(_statisticsTiles[(int)view - 1].Button))) yield break;
                yield return PanelShot(_budgetScreen.Panel, name);
                if (_panelPreviewFailed) yield break;
                if (!PreviewStep(() => PreviewClick(_statisticsPages[(int)view].Q<Button>(className: "x-stats__back"))))
                    yield break;
            }
            ToggleBudget();
            Debug.Log($"XCITY_STATISTICS {Screen.width}x{Screen.height} overview=pass chart=pass table=pass housing=pass layout=pass");
            Application.Quit();
        }

        // Exercise list scrolling and the layout of a long district name.
        private void AddPreviewDistricts()
        {
            var districts = _worldV2.City.Districts;
            for (int i = 0; i < 9; i++)
            {
                float x = 1300f + i % 3 * 120f, z = 1300f + i / 3 * 120f;
                string name = i == 0 ? "Khu Đô Thị Ven Sông Phía Đông Nam" : UiText.NewDistrictName(i + 2);
                districts.CreateDistrict(name, (byte)(i % 8), new[] { new V2.Vec2(x, z), new V2.Vec2(x + 100f, z),
                    new V2.Vec2(x + 100f, z + 100f), new V2.Vec2(x, z + 100f) });
            }
        }

        // A month of growth with a dip for the overview arrows and charts.
        private void AddPreviewHistory()
        {
            var economy = _worldV2.City.Economy;
            int days = V2.DailyHistoryV2.Capacity;
            for (int day = 0; day < days; day++)
            {
                float t = day / (days - 1f), wave = Mathf.Sin(day * .7f);
                int population = Mathf.RoundToInt(economy.Population * (.55f + .45f * t));
                economy.DailyHistory.Record(new V2.DailyHistorySampleV2
                {
                    Day = day + 1,
                    Population = population,
                    Funds = Mathf.RoundToInt(economy.Money * (.8f + .3f * t - .15f * Mathf.Exp(-Mathf.Pow((t - .5f) * 6f, 2f)))),
                    TrafficFlowPercent = Mathf.RoundToInt(80f - 15f * t - 5f * wave)
                });
                _historyV2.Add(new CityDaySample
                {
                    day = day + 1,
                    population = population,
                    happiness = Mathf.RoundToInt(62f + 12f * t + 4f * wave),
                    busRiders = 300 + day * 15, metroRiders = 200 + day * 10,
                    serviceCoverage = Mathf.RoundToInt(65f + 30f * t)
                });
            }
        }
    }
}
#endif
