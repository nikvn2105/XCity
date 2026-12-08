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
                ToggleBudget();
                PreviewClick(_budgetTabs[StatisticsPage]);
                Expect(_budgetPage == StatisticsPage && _statisticsChart.Count == _historyV2.Count &&
                    _statSelection.text == UiText.StatsPoint(_historyV2[_historyV2.Count - 1], 0),
                    "The statistics tab did not chart the history.");
            })) yield break;
            yield return PanelShot(_budgetScreen.Panel, "statistics");
            if (_panelPreviewFailed) yield break;

            if (!PreviewStep(() =>
            {
                PreviewClick(_statMetrics[1]);
                float most = 0f;
                for (int i = 0; i < _historyV2.Count; i++) most = Mathf.Max(most, _historyV2[i].money);
                Expect(_statMetric == 1 && _statAxis[2].text == UiText.StatsAxisValue(most, 1),
                    "The money metric did not rescale the chart.");
                _statisticsChart.Selected(10);
                Expect(_statSelection.text == UiText.StatsPoint(_historyV2[10], 1), "Picking a day did not show its value.");
            })) yield break;
            yield return PanelShot(_budgetScreen.Panel, "statistics-money");
            if (_panelPreviewFailed) yield break;

            if (!PreviewStep(() =>
            {
                PreviewClick(_statHeaders[1]);
                Expect(_statColumn == 1 && _statDescending &&
                    _statHeaders[1].text == UiText.StatsSorted(UiText.StatsColumns[1], true), "The population header did not sort.");
                ((ScrollView)_statisticsMain).scrollOffset = new Vector2(0f, 100000f);
            })) yield break;
            yield return PanelShot(_budgetScreen.Panel, "statistics-districts");
            if (_panelPreviewFailed) yield break;

            if (!PreviewStep(() =>
            {
                PreviewClick(_statisticsMain.Query<Button>().Where(b => b.text == UiText.StatsHousing).First());
                Expect(_housingShown && _housingDistrictLabel.text.Length > 0, "The housing page did not open.");
            })) yield break;
            yield return PanelShot(_budgetScreen.Panel, "statistics-housing");
            if (_panelPreviewFailed) yield break;

            if (!PreviewStep(() =>
            {
                PreviewClick(_housingPage.Query<Button>().Where(b => b.text == UiText.StatsHousingBack).First());
                Expect(!_housingShown, "The housing page did not go back.");
                ToggleBudget();
            })) yield break;
            Debug.Log($"XCITY_STATISTICS {Screen.width}x{Screen.height} chart=pass table=pass housing=pass layout=pass");
            Application.Quit();
        }

        // More districts than fit, one with a long name, so the lists scroll and names are cut.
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

        // A month of growth with a dip, so every metric draws a line.
        private void AddPreviewHistory()
        {
            var economy = _worldV2.City.Economy;
            int days = DayHistory<CityDaySample>.Capacity;
            for (int day = 0; day < days; day++)
            {
                float t = day / (days - 1f), wave = Mathf.Sin(day * .7f);
                _historyV2.Add(new CityDaySample
                {
                    day = day + 1,
                    population = Mathf.RoundToInt(economy.Population * (.55f + .45f * t)),
                    money = Mathf.RoundToInt(economy.Money * (.8f + .3f * t - .15f * Mathf.Exp(-Mathf.Pow((t - .5f) * 6f, 2f)))),
                    netPerTick = Mathf.RoundToInt(900f * wave),
                    happiness = Mathf.RoundToInt(62f + 12f * t + 4f * wave),
                    averageCongestion = 20f + 15f * t + 5f * wave,
                    roadTrips = 4000 + day * 120,
                    garbageProduced = 1000 + day * 20, garbageCollected = 900 + day * 20,
                    busRiders = 300 + day * 15, metroRiders = 200 + day * 10,
                    childrenPercent = 22, seniorsPercent = 14 + day / 10, universityPercent = 9 + day / 6,
                    demographicsRecorded = true
                });
            }
        }
    }
}
#endif
