using System;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Button _logisticsTab, _logisticsPin, _logisticsFocus;
        private Text _logisticsFocusLabel;
        private RectTransform _logisticsPage;
        private Text _logisticsPeriod, _logisticsFarmSupply;
        private readonly Text[] _logisticsValues = new Text[UiText.LogisticsMetrics.Length];
        private readonly Text[] _logisticsChanges = new Text[UiText.LogisticsMetrics.Length];
        private LogisticsReport _logisticsBaseline;
        private CitySimulation _logisticsShownCity;
        private long _logisticsShownTick = -1;
        private int _logisticsShownRoadVersion, _logisticsShownEndpointVersion;

        private void OpenLogisticsReport()
        {
            CancelGesture();
            CloseBuildPicker();
            if (_budgetPanel == null) BuildBudgetPanel();
            _budgetPanel.SetActive(true);
            FitBudgetPanel();
            _budgetPanel.transform.SetAsLastSibling();
            ShowLogisticsTab();
            _audio?.PlayPanel(true);
        }

        private void ShowLogisticsTab()
        {
            if (_logisticsPage == null) BuildLogisticsTab();
            _logisticsPage.gameObject.SetActive(true);
            _budgetAccounts.gameObject.SetActive(false);
            _budgetSummary.gameObject.SetActive(false);
            if (_statisticsPage != null) _statisticsPage.gameObject.SetActive(false);
            if (_policyPage != null) _policyPage.gameObject.SetActive(false);
            _budgetTab.image.color = _policyTab.image.color = _statisticsTab.image.color = UiTheme.Button;
            _logisticsTab.image.color = UiTheme.Active;
            RefreshLogisticsTab();
        }

        private void HideLogisticsTab()
        {
            if (_logisticsPage != null) _logisticsPage.gameObject.SetActive(false);
            _logisticsTab.image.color = UiTheme.Button;
        }

        private void BuildLogisticsTab()
        {
            _logisticsPage = BuildRect(_budgetPanel.transform, "Logistics", Vector2.zero, Vector2.one,
                new Vector2(20, 10), new Vector2(-20, -110));
            var top = new Vector2(0, 1);
            _logisticsPeriod = BuildLabel(_logisticsPage, "", UiTheme.SmallSize, top, Vector2.one,
                new Vector2(5, -46), new Vector2(-180, -4), TextAnchor.MiddleLeft);
            _logisticsPin = DistrictButton(_logisticsPage, UiText.LogisticsPin, () =>
            {
                _logisticsBaseline = _city.RecentLogistics;
                _logisticsShownTick = -1;
                RefreshLogisticsTab();
            });
            Place((RectTransform)_logisticsPin.transform, Vector2.one, Vector2.one,
                new Vector2(-170, -46), new Vector2(-4, -2));

            var viewport = BuildRect(_logisticsPage, "LogisticsScroll", Vector2.zero, Vector2.one,
                Vector2.zero, new Vector2(0, -54));
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.viewport = viewport;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.content = CreateInspectorContent(viewport, "LogisticsRows");
            var content = scroll.content;
            _logisticsFocus = AddInspectorButton(content, "LogisticsFocus", FocusLogisticsIssue, out _logisticsFocusLabel);
            _logisticsFarmSupply = AddInspectorText(content);
            AddLogisticsRow(content, "", UiText.LogisticsCurrent, UiText.LogisticsChange);
            for (int i = 0; i < _logisticsValues.Length; i++)
                (_logisticsValues[i], _logisticsChanges[i]) = AddLogisticsRow(content, UiText.LogisticsMetrics[i], "", "");
            Text note = AddInspectorText(content);
            note.text = UiText.LogisticsMetricsNote;
            note.color = UiTheme.TextMuted;
        }

        private void FocusLogisticsIssue()
        {
            if (!_city.TryFindLogisticsIssue(out int anchor, out _)) return;
            if (BudgetOpen) ToggleBudget();
            if (TryGetInfoActionCell(out var point)) RememberInspectorTarget(point);
            ApplyMapOverlay(CityOverlayMode.None);
            if (!ViewingMap) SelectTool(BuildTool.Pan);
            ClearTrafficRoad();
            int x = anchor / GridSize, z = anchor % GridSize;
            _inspectedCell = new Vector2Int(x, z);
            _inspectedOverpassUpper = false;
            FocusCamera(new Vector3((x + .5f) * CellSize, WorldTerrain.SurfaceY(x, z), (z + .5f) * CellSize));
            RefreshHUD();
        }

        private static (Text Value, Text Change) AddLogisticsRow(Transform parent, string name, string value, string change)
        {
            var row = BuildRect(parent, "LogisticsRow", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            row.gameObject.AddComponent<LayoutElement>().minHeight = 27f;
            BuildLabel(row, name, UiTheme.SmallSize, Vector2.zero, new Vector2(.54f, 1),
                new Vector2(4, 0), Vector2.zero, TextAnchor.MiddleLeft);
            Text number = BuildLabel(row, value, UiTheme.SmallSize, new Vector2(.55f, 0), new Vector2(.76f, 1),
                Vector2.zero, Vector2.zero, TextAnchor.MiddleRight);
            Text difference = BuildLabel(row, change, UiTheme.SmallSize, new Vector2(.77f, 0), Vector2.one,
                Vector2.zero, new Vector2(-4, 0), TextAnchor.MiddleRight);
            difference.color = UiTheme.TextSoft;
            return (number, difference);
        }

        private void RefreshLogisticsTab()
        {
            if (_logisticsShownCity == _city && _logisticsShownTick == _city.TickCount &&
                _logisticsShownRoadVersion == _city.Roads.Version &&
                _logisticsShownEndpointVersion == _city.FarmDeliveryEndpointVersion) return;
            if (_logisticsShownCity != _city) _logisticsBaseline = default;
            _logisticsShownCity = _city;
            _logisticsShownTick = _city.TickCount;
            _logisticsShownRoadVersion = _city.Roads.Version;
            _logisticsShownEndpointVersion = _city.FarmDeliveryEndpointVersion;

            _logisticsFocus.interactable = _city.TryFindLogisticsIssue(out int hub, out var issue);
            _logisticsFocusLabel.text = _logisticsFocus.interactable
                ? UiText.LogisticsFocusIssue(issue, hub / GridSize, hub % GridSize) : UiText.LogisticsNoIssue;
            LogisticsReport report = _city.RecentLogistics;
            var farmSupply = _city.FarmSupplyTotals();
            _logisticsFarmSupply.text = UiText.LogisticsFarmSupply(farmSupply.RawStock, farmSupply.MilledStock,
                farmSupply.Received, farmSupply.Demand, farmSupply.HasDispatch);
            _logisticsPin.interactable = report.Ticks > 0;
            _logisticsPeriod.text = report.Ticks == 0 ? UiText.LogisticsWaiting : UiText.LogisticsTime(report.Ticks, _logisticsBaseline.Ticks);
            Span<long> current = stackalloc long[_logisticsValues.Length], baseline = stackalloc long[_logisticsValues.Length];
            CopyLogisticsTotals(report.Totals, current);
            CopyLogisticsTotals(_logisticsBaseline.Totals, baseline);
            for (int i = 0; i < _logisticsValues.Length; i++)
            {
                bool currency = i >= _logisticsValues.Length - 3;
                string prefix = currency ? "$" : "";
                decimal average = report.Ticks == 0 ? 0 : (decimal)current[i] / report.Ticks;
                _logisticsValues[i].text = report.Ticks == 0 ? "—" : prefix + average.ToString("N2");
                if (report.Ticks == 0 || _logisticsBaseline.Ticks == 0) _logisticsChanges[i].text = "—";
                else
                {
                    decimal change = average - (decimal)baseline[i] / _logisticsBaseline.Ticks;
                    _logisticsChanges[i].text = change.ToString(currency ? "+$#,##0.00;−$#,##0.00;$0.00" : "+#,##0.00;−#,##0.00;0.00");
                }
            }
        }

        private static void CopyLogisticsTotals(LogisticsTotals totals, Span<long> values)
        {
            values[0] = totals.roadAllocated;
            values[1] = totals.railAllocated;
            values[2] = totals.railWaiting;
            values[3] = totals.railMoving;
            values[4] = totals.railReceived;
            values[5] = totals.portRoadHandoffs;
            values[6] = totals.farmUnits;
            values[7] = totals.milledRiceUnits;
            values[8] = totals.truckLegs;
            values[9] = totals.roadTileTrips;
            values[10] = totals.exports;
            values[11] = totals.exportIncome;
            values[12] = totals.freightRailCost;
            values[13] = totals.cargoPortCost;
        }
    }
}
