using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const int DistrictStatColumns = 5;
        private const int VisibleDistrictRows = 16;
        private RectTransform _statisticsPage;
        private Button _statisticsTab;
        private readonly Text[] _statCards = new Text[4];
        private readonly Button[] _statMetrics = new Button[UiText.StatsMetrics.Length];
        private readonly Text[] _statDays = new Text[3], _statAxis = new Text[3];
        private readonly Button[] _statDistrictRows = new Button[VisibleDistrictRows];
        private readonly Text[,] _statDistrictText = new Text[VisibleDistrictRows, 5];
        private readonly Image[] _statDistrictColors = new Image[VisibleDistrictRows];
        private XCityStatisticsChart _statisticsChart;
        private Text _statSelection, _statNoDistricts;
        private readonly Button[] _statHeaders = new Button[DistrictStatColumns];
        private readonly Text[] _statHeaderText = new Text[DistrictStatColumns];
        private int _statColumn;
        private bool _statDescending;
        private Comparison<V2.EntityId> _compareDistricts;
        private int _statMetric, _statSelected = -1;
        private GameObject _housingStatsPanel;
        private V2.EntityId _housingDistrict;
        private readonly int[] _blockedHomes = new int[(int)HousingIssue.Count];
        private readonly V2.EntityId[] _exampleHomes = new V2.EntityId[(int)HousingIssue.Count];
        private readonly Button[] _reasonButtons = new Button[(int)HousingIssue.Count];
        private readonly Text[] _reasonLabels = new Text[(int)HousingIssue.Count];
        private Text _housingDistrictLabel, _housingSummary;
        private Text _statAgeSummary;
        private RectTransform _statAgeChildrenBar, _statAgeWorkersBar, _statAgeSeniorsBar;

        private void BuildStatisticsPage()
        {
            _statisticsPage = BuildRect(_budgetPanel.transform, "Statistics", Vector2.zero, Vector2.one,
                new Vector2(20f, 10f), new Vector2(-20f, -110f));
            var page = _statisticsPage;
            for (int i = 0; i < _statCards.Length; i++)
            {
                float left = i / 4f, right = (i + 1) / 4f;
                var card = CreatePanel(page, "StatCard", new Vector2(left, 1f), new Vector2(right, 1f),
                    new Vector2(3f, -64f), new Vector2(-3f, 0f), UiTheme.Inset);
                UiTheme.Round(card.GetComponent<Image>(), outline: false);
                BuildLabel(card.transform, UiText.StatsCards[i], UiTheme.TinySize, new Vector2(0, 0.62f),
                    Vector2.one, Vector2.zero, Vector2.zero);
                _statCards[i] = BuildLabel(card.transform, "", UiTheme.TitleSize, Vector2.zero,
                    new Vector2(1, 0.66f), Vector2.zero, Vector2.zero);
                _statCards[i].supportRichText = true;
            }
            for (int i = 0; i < _statMetrics.Length; i++)
            {
                int metric = i;
                var button = _statMetrics[i] = DistrictButton(page, UiText.StatsMetrics[i], () =>
                {
                    _statMetric = metric;
                    RefreshStatisticsChart();
                });
                Place((RectTransform)button.transform, new Vector2(i / (float)_statMetrics.Length, 1), new Vector2((i + 1) / (float)_statMetrics.Length, 1),
                    new Vector2(3, -114), new Vector2(-3, -114 + UiTheme.MinTouch));
            }

            const float chartBottom = -220f;
            const float chartTop = -122f;
            var chart = BuildRect(page, "StatisticsChart", new Vector2(0, 1), Vector2.one,
                new Vector2(63f, chartBottom), new Vector2(-32f, chartTop));
            _statisticsChart = chart.gameObject.AddComponent<XCityStatisticsChart>();
            _statisticsChart.OnSelect = SelectStatisticsPoint;
            for (int i = 0; i < 3; i++)
            {
                float at = i / 2f;
                float y = Mathf.Lerp(chartBottom, chartTop, at);
                _statAxis[i] = BuildLabel(page, "", UiTheme.TinySize, new Vector2(0, 1), new Vector2(0, 1),
                    new Vector2(0, y - 9f), new Vector2(58f, y + 9f), TextAnchor.MiddleRight);
                _statDays[i] = BuildLabel(chart, "", UiTheme.TinySize, new Vector2(at, 0), new Vector2(at, 0),
                    new Vector2(-38f, -22f), new Vector2(38f, -4f));
            }
            _statSelection = BuildLabel(page, "", UiTheme.SmallSize, new Vector2(0, 1), Vector2.one,
                new Vector2(0, -265f), new Vector2(-158f, -244f));
            var housing = DistrictButton(page, UiText.StatsHousing, () =>
            {
                _housingStatsPanel.SetActive(true);
                RefreshHousingStatistics();
            });
            Place((RectTransform)housing.transform, Vector2.one, Vector2.one, new Vector2(-156f, -269f), new Vector2(0, -231f));

            var ageCard = CreatePanel(page, "AgeBreakdown", new Vector2(0, 1), Vector2.one,
                new Vector2(0, -322f), new Vector2(0, -274f), UiTheme.Inset);
            UiTheme.Round(ageCard.GetComponent<Image>(), outline: false);
            var ageTitle = BuildLabel(ageCard.transform, UiText.StatsAgeTitle, UiTheme.TinySize, new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(10f, -22f), new Vector2(120f, -2f), TextAnchor.MiddleLeft);
            ageTitle.fontStyle = FontStyle.Bold;
            ageTitle.color = UiTheme.Text;
            _statAgeSummary = BuildLabel(ageCard.transform, "", UiTheme.TinySize, new Vector2(0, 1), Vector2.one,
                new Vector2(124f, -22f), new Vector2(-128f, -2f), TextAnchor.MiddleRight);
            _statAgeSummary.color = UiTheme.TextSoft;
            var ageTrack = BuildDecoration(ageCard.transform, "AgeTrack", new Vector2(0, 0), new Vector2(1, 0),
                new Vector2(10f, 9f), new Vector2(-128f, 19f), UiTheme.HudInset);
            UiTheme.Round(ageTrack, 4f, outline: false);
            ageTrack.raycastTarget = false;
            _statAgeChildrenBar = BuildDecoration(ageTrack.transform, "Children", Vector2.zero, Vector2.zero,
                Vector2.zero, Vector2.zero, UiTheme.Sky).rectTransform;
            _statAgeChildrenBar.GetComponent<Image>().raycastTarget = false;
            _statAgeWorkersBar = BuildDecoration(ageTrack.transform, "Workers", Vector2.zero, Vector2.zero,
                Vector2.zero, Vector2.zero, UiTheme.Positive).rectTransform;
            _statAgeWorkersBar.GetComponent<Image>().raycastTarget = false;
            _statAgeSeniorsBar = BuildDecoration(ageTrack.transform, "Seniors", Vector2.zero, Vector2.zero,
                Vector2.zero, Vector2.zero, UiTheme.Gold).rectTransform;
            _statAgeSeniorsBar.GetComponent<Image>().raycastTarget = false;
            var columns = BuildRect(page, "DistrictStatColumns", new Vector2(0, 1), Vector2.one,
                new Vector2(0, -370f), new Vector2(0, -326f));
            for (int i = 0; i < DistrictStatColumns; i++)
            {
                int column = i;
                var button = _statHeaders[i] = DistrictButton(columns, UiText.StatsColumns[i], () =>
                {
                    _statDescending = column == _statColumn ? !_statDescending : column != 0;
                    _statColumn = column;
                    RefreshDistrictStatisticsV2();
                });
                _statHeaderText[i] = UiButtonCaption(button);
                PlaceStatColumn((RectTransform)button.transform, column, 2f);
            }

            var viewport = BuildRect(page, "DistrictStatViewport", Vector2.zero, Vector2.one,
                Vector2.zero, new Vector2(0, -374f));
            viewport.gameObject.AddComponent<Image>().color = UiTheme.Inset;
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.viewport = viewport;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var content = BuildRect(viewport, "DistrictStatRows", new Vector2(0, 1), Vector2.one,
                Vector2.zero, Vector2.zero);
            content.pivot = new Vector2(0.5f, 1f);
            scroll.content = content;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 3f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            for (int i = 0; i < _statDistrictRows.Length; i++)
            {
                int row = i;
                var button = _statDistrictRows[i] = BuildButton(content, "DistrictStatistic", Vector2.zero, Vector2.one,
                    Vector2.zero, Vector2.zero);
                button.gameObject.AddComponent<LayoutElement>().minHeight = UiTheme.MinTouch;
                UiTheme.Round(button.image, outline: false);
                button.onClick.AddListener(() =>
                {
                    if (_worldV2.City.Districts.TryGetSummary(_districtRowsV2[row], out var district))
                    {
                        ToggleBudget();
                        SelectTool(BuildTool.Pan);
                        var p = district.LabelAnchor;
                        FocusCamera(new Vector3(p.X, _worldV2.City.Terrain.SampleHeight(p.X,p.Z), p.Z));
                        _inspectBuildingV2 = _inspectRoadV2 = _inspectZoneV2 = default;
                        _inspectBusStopV2 = default;
                        _inspectDistrictV2 = district.Id;
                        RefreshInspectorV2();
                    }
                });
                var swatch = _statDistrictColors[i] = BuildRect(button.transform, "DistrictColor",
                    new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(8, -8), new Vector2(24, 8))
                    .gameObject.AddComponent<Image>();
                swatch.raycastTarget = false;
                for (int col = 0; col < DistrictStatColumns; col++)
                {
                    var label = _statDistrictText[i, col] = BuildLabel(button.transform, "", UiTheme.SmallSize,
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                        col == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
                    label.supportRichText = false;
                    PlaceStatColumn(label.rectTransform, col, col == 0 ? 32f : 0f);
                }
            }
            _statNoDistricts = BuildLabel(viewport, UiText.StatsNoDistricts, UiTheme.SmallSize,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            BuildHousingStatistics(page);
        }

        private static void PlaceStatColumn(RectTransform rect, int column, float inset)
        {
            const float nameWidth = 0.32f;
            const float cellWidth = (1f - nameWidth) / 4f;
            float left = column == 0 ? 0f : nameWidth + (column - 1) * cellWidth;
            float right = column == 0 ? nameWidth : left + cellWidth;
            Place(rect, new Vector2(left, 0), new Vector2(right, 1), new Vector2(inset, 0), new Vector2(-2f, 0));
        }

        private (V2.CityWorldV2 World, long Tick, int Money)? _shownStatisticsV2;

        private V2.CityWorldV2 _statisticsWorldV2;
        private DayHistory<CityDaySample> _historyV2 = new DayHistory<CityDaySample>();
        private readonly List<V2.EntityId> _statBuildingsV2 = new List<V2.EntityId>();
        private readonly List<V2.EntityId> _statDistrictsV2 = new List<V2.EntityId>();
        private readonly Dictionary<V2.EntityId, (int population, long happiness, int jammed, int roads)> _districtTotalsV2 =
            new Dictionary<V2.EntityId, (int, long, int, int)>();
        private readonly V2.EntityId[] _districtRowsV2 = new V2.EntityId[VisibleDistrictRows];
        private long _lastStatisticsDayV2, _lastChartDayV2 = -1;
        private double _dayCongestionV2, _dayRoadTripsV2;
        private int _dayTrafficTicksV2;
        private int _lastBusPassengers, _lastMetroPassengers, _lastRailPassengers, _lastFerryPassengers;
        private readonly List<V2.EntityId> _statRoadsV2 = new List<V2.EntityId>();

        private void RecordStatisticsV2()
        {
            var economy = _worldV2.City.Economy;
            long day = GameClock.DayAt(economy.TickCount);
            if (_statisticsWorldV2 != _worldV2)
            {
                _statisticsWorldV2 = _worldV2;
                _historyV2 = new DayHistory<CityDaySample>();
                _lastStatisticsDayV2 = day;
                _dayCongestionV2 = _dayRoadTripsV2 = 0;
                _dayTrafficTicksV2 = 0;
                _lastChartDayV2 = -1;
                _lastBusPassengers = _lastMetroPassengers = _lastRailPassengers = _lastFerryPassengers = 0;
                return;
            }
            if (day != _lastStatisticsDayV2) CompleteStatisticsDayV2(economy, day);
            _dayCongestionV2 += 100 - economy.Traffic.TrafficFlowPercent;
            _dayRoadTripsV2 += economy.Traffic.TripsPerTick;
            _dayTrafficTicksV2++;
        }

        private void CompleteStatisticsDayV2(V2.CityEconomyV2 economy, long day)
        {
            int divisor = Math.Max(1, economy.Population), jammed = 0;
            var roads = _worldV2.City.Roads;
            roads.CopyEdgeIds(_statRoadsV2);
            foreach (var id in _statRoadsV2)
                if (roads.TryGetEdge(id, out var edge) && edge.TrafficLoad >= 1) jammed++;
            var transport = _worldV2.TransitOperations;
            int bus = transport.Delivered(V2.TransitModeV2.Bus), metro = transport.Delivered(V2.TransitModeV2.Metro);
            int rail = transport.Delivered(V2.TransitModeV2.RailPassenger), ferry = transport.Delivered(V2.TransitModeV2.Ferry);
            _historyV2.Add(new CityDaySample
            {
                day = _lastStatisticsDayV2,
                population = economy.Population, money = economy.Money,
                netPerTick = economy.Budget.Net, happiness = economy.Happiness,
                busRiders = bus - _lastBusPassengers, metroRiders = metro - _lastMetroPassengers,
                railRiders = rail - _lastRailPassengers, ferryRiders = ferry - _lastFerryPassengers,
                roads = _statRoadsV2.Count, jammed = jammed, demographicsRecorded = true,
                averageCongestion = _dayTrafficTicksV2 == 0 ? 0 : (float)(_dayCongestionV2 / _dayTrafficTicksV2),
                roadTrips = (int)Math.Min(int.MaxValue, Math.Round(_dayRoadTripsV2)),
                childrenPercent = economy.Children * 100 / divisor,
                garbageProduced = economy.Services.GarbageProduced, garbageCollected = economy.Services.GarbageCollected,
                universityPercent = economy.UniversityResidents * 100 / divisor,
                seniorsPercent = economy.Seniors * 100 / divisor
            });
            _lastStatisticsDayV2 = day;
            _dayCongestionV2 = _dayRoadTripsV2 = 0;
            _dayTrafficTicksV2 = 0;
            (_lastBusPassengers, _lastMetroPassengers, _lastRailPassengers, _lastFerryPassengers) = (bus, metro, rail, ferry);
        }

        private void RefreshDistrictStatisticsV2()
        {
            var city = _worldV2.City;
            city.Districts.CopyDistrictIds(_statDistrictsV2);
            city.Buildings.CopyIds(_statBuildingsV2);
            _districtTotalsV2.Clear();
            foreach (var id in _statBuildingsV2)
            {
                ref var building = ref city.Buildings.GetSimulationRef(id);
                if (building.Type != CellType.Residential || !building.DistrictId.IsValid) continue;
                _districtTotalsV2.TryGetValue(building.DistrictId, out var totals);
                totals.population += building.ResidentCount;
                totals.happiness += (long)city.Economy.HomeHappiness(building) * building.ResidentCount;
                _districtTotalsV2[building.DistrictId] = totals;
            }
            city.Roads.CopyEdgeIds(_statRoadsV2);
            foreach (var edgeId in _statRoadsV2)
            {
                if (!city.Roads.TryGetEdge(edgeId, out var road) ||
                    !city.Districts.TryFindDistrictAt(V2.CityWorldV2.Flat(road.Curve.Evaluate(.5f)), out var district)) continue;
                _districtTotalsV2.TryGetValue(district, out var totals);
                totals.roads++;
                if (road.TrafficLoad >= 1) totals.jammed++;
                _districtTotalsV2[district] = totals;
            }
            _statDistrictsV2.Sort(_compareDistricts ??= CompareDistrictsV2);
            for (int col = 0; col < DistrictStatColumns; col++)
            {
                _statHeaders[col].image.color = col == _statColumn ? UiTheme.Active : UiTheme.Button;
                _statHeaderText[col].text = UiText.StatsColumns[col] +
                    (col == _statColumn ? " " + UiText.StatsTrend(_statDescending ? -1 : 1) : "");
            }
            _statNoDistricts.gameObject.SetActive(_statDistrictsV2.Count == 0);
            for (int i = 0; i < _statDistrictRows.Length; i++)
            {
                bool visible = i < _statDistrictsV2.Count;
                _statDistrictRows[i].gameObject.SetActive(visible);
                if (!visible || !city.Districts.TryGetSummary(_statDistrictsV2[i], out var district)) continue;
                _districtRowsV2[i] = district.Id;
                _districtTotalsV2.TryGetValue(district.Id, out var totals);
                _statDistrictColors[i].color = DistrictPalette.DistrictColor(district.ColorIndex);
                _statDistrictText[i, 0].text = district.Name;
                _statDistrictText[i, 1].text = totals.population.ToString("N0");
                _statDistrictText[i, 2].text = totals.population > 0 ?
                    UiText.StatsPercent(totals.happiness / (float)totals.population) : UiText.StatsMissing;
                _statDistrictText[i, 3].text = UiText.StatsMissing;
                _statDistrictText[i, 4].text = totals.roads > 0 ? UiText.StatsPercent(100f * totals.jammed / totals.roads) : UiText.StatsMissing;
                if (city.Economy.HasDistrictAccounts)
                    _statDistrictText[i, 3].text = city.Economy.DistrictOperatingNet(district.Id).ToString("+#,0;-#,0;0");
                _statDistrictRows[i].interactable = true;
            }
        }

        private int CompareDistrictsV2(V2.EntityId a, V2.EntityId b)
        {
            var city = _worldV2.City;
            int order;
            if (_statColumn == 0)
            {
                city.Districts.TryGetSummary(a, out var left);
                city.Districts.TryGetSummary(b, out var right);
                order = string.Compare(left.Name, right.Name, StringComparison.CurrentCultureIgnoreCase);
            }
            else order = Value(a).CompareTo(Value(b));
            return order == 0 ? a.CompareTo(b) : _statDescending ? -order : order;

            double Value(V2.EntityId id)
            {
                _districtTotalsV2.TryGetValue(id, out var data);
                return _statColumn switch
                {
                    1 => data.population,
                    2 => data.happiness / (double)Math.Max(1, data.population),
                    3 => city.Economy.DistrictOperatingNet(id),
                    _ => data.jammed / (double)Math.Max(1, data.roads)
                };
            }
        }

        private void RefreshStatisticsPage(bool force = false)
        {
            if (_worldV2 == null) return;
            var economy = _worldV2.City.Economy;
            var state = (_worldV2, (long)economy.TickCount, economy.Money);
            if (!force && _shownStatisticsV2 == state) return;
            _shownStatisticsV2 = state;
            var sample = new CityDaySample { population = economy.Population, money = economy.Money,
                netPerTick = economy.Budget.Net, happiness = economy.Happiness };
            for (int i = 0; i < _statCards.Length; i++) _statCards[i].text = UiText.StatsCardValue(CardValue(sample, i), i);
            if (force || _lastChartDayV2 != _lastStatisticsDayV2)
            {
                _lastChartDayV2 = _lastStatisticsDayV2;
                RefreshStatisticsChart();
            }
            RefreshAgeBreakdown();
            RefreshDistrictStatisticsV2();
            if (_housingStatsPanel.activeSelf) RefreshHousingStatistics();
        }

        private void RefreshAgeBreakdown()
        {
            if (_statAgeSummary == null) return;
            int children = _worldV2.City.Economy.Children;
            int workers = _worldV2.City.Economy.Workers;
            int seniors = _worldV2.City.Economy.Seniors;
            int total = children + workers + seniors;
            _statAgeSummary.text = UiText.AgeCityBreakdown(children, workers, seniors);
            if (total <= 0)
            {
                _statAgeChildrenBar.anchorMin = _statAgeChildrenBar.anchorMax = Vector2.zero;
                _statAgeWorkersBar.anchorMin = _statAgeWorkersBar.anchorMax = Vector2.zero;
                _statAgeSeniorsBar.anchorMin = _statAgeSeniorsBar.anchorMax = Vector2.zero;
                return;
            }
            float cEnd = (float)children / total;
            float wEnd = Mathf.Clamp01(cEnd + (float)workers / total);
            _statAgeChildrenBar.anchorMin = Vector2.zero;
            _statAgeChildrenBar.anchorMax = new Vector2(cEnd, 1f);
            _statAgeWorkersBar.anchorMin = new Vector2(cEnd, 0f);
            _statAgeWorkersBar.anchorMax = new Vector2(wEnd, 1f);
            _statAgeSeniorsBar.anchorMin = new Vector2(wEnd, 0f);
            _statAgeSeniorsBar.anchorMax = Vector2.one;
        }

        private static int CardValue(CityDaySample sample, int index) => index switch
        { 0 => sample.population, 1 => sample.money, 2 => sample.netPerTick, _ => sample.happiness };

        private void RefreshStatisticsChart()
        {
            for (int i = 0; i < _statMetrics.Length; i++)
                _statMetrics[i].image.color = i == _statMetric ? UiTheme.Active : UiTheme.Button;
            var history = _historyV2;
            if (history.Count == 0) _statSelected = -1;
            else _statSelected = history.Count - 1;
            _statisticsChart.SetSamples(history, _statMetric);
            for (int i = 0; i < 3; i++)
            {
                _statAxis[i].text = history.Count == 0 ? "" :
                    UiText.StatsAxisValue(_statisticsChart.AxisValue(i / 2f), _statMetric);
                int index = history.Count == 0 ? -1 : (history.Count - 1) * i / 2;
                bool show = history.Count >= 3 || i == 0 && history.Count == 2 || i == 1 && history.Count == 1 ||
                    i == 2 && history.Count == 2;
                _statDays[i].text = show ? UiText.StatsDay(history[index].day) : "";
                if (show)
                {
                    float at = history.Count == 1 ? 0.5f : index / (float)(history.Count - 1);
                    var rect = _statDays[i].rectTransform;
                    rect.anchorMin = rect.anchorMax = new Vector2(at, 0f);
                }
            }
            SelectStatisticsPoint(_statSelected);
        }

        private void SelectStatisticsPoint(int index)
        {
            _statSelected = index;
            _statisticsChart.Select(index);
            _statSelection.text = index < 0 ? UiText.StatsNoHistory :
                UiText.StatsPoint(_historyV2[index], _statMetric);
        }

        private void BuildHousingStatistics(RectTransform page)
        {
            var panel = CreatePanel(page, "HousingStatistics", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, UiTheme.Panel);
            _housingStatsPanel = panel;
            Transform root = panel.transform;
            var back = DistrictButton(root, UiText.StatsHousingBack, () => panel.SetActive(false));
            Place((RectTransform)back.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -50), new Vector2(150, -6));
            var previous = DistrictButton(root, "‹", () => ChangeHousingDistrict(-1));
            var next = DistrictButton(root, "›", () => ChangeHousingDistrict(1));
            Place((RectTransform)previous.transform, new Vector2(.5f,1), new Vector2(.5f,1), new Vector2(-154,-102), new Vector2(-110,-58));
            Place((RectTransform)next.transform, new Vector2(.5f,1), new Vector2(.5f,1), new Vector2(110,-102), new Vector2(154,-58));
            _housingDistrictLabel = BuildLabel(root, "", UiTheme.SmallSize + 2, new Vector2(.5f, 1), new Vector2(.5f, 1),
                new Vector2(-106, -102), new Vector2(106, -58));
            var viewport = BuildRect(root, "HousingScroll", Vector2.zero, Vector2.one, new Vector2(12, 10), new Vector2(-12, -108));
            viewport.gameObject.AddComponent<Image>().color = UiTheme.Inset;
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.viewport = viewport;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var content = CreateInspectorContent(viewport, "HousingRows");
            scroll.content = content;
            _housingSummary = AddInspectorText(content);
            for (int i = 1; i < _reasonButtons.Length; i++)
            {
                int cause = i;
                _reasonButtons[i] = AddInspectorButton(content, ((HousingIssue)i).ToString(), () =>
                {
                    if (!_worldV2.City.Buildings.TryGet(_exampleHomes[cause], out var b)) return;
                    ToggleBudget();
                    SelectTool(BuildTool.Pan);
                    FocusCamera(V2.RoadRibbonRenderer.Vector(b.Position));
                    InspectV2(b.Footprint.Center);
                }, out _reasonLabels[i]);
            }
            panel.SetActive(false);
        }

        private void ChangeHousingDistrict(int direction)
        {
            var ids = _statDistrictsV2;
            int index = (ids.IndexOf(_housingDistrict) + 1 + direction + ids.Count + 1) % (ids.Count + 1);
            _housingDistrict = index == 0 ? default : ids[index - 1];
            RefreshHousingStatistics();
        }

        private void RefreshHousingStatistics()
        {
            var city = _worldV2.City;
            var economy = city.Economy;
            if (!city.Districts.TryGetSummary(_housingDistrict, out var district)) _housingDistrict = default;
            _housingDistrictLabel.text = _housingDistrict.IsValid ? district.Name : UiText.DistrictUnassigned;
            city.Buildings.CopyIds(_statBuildingsV2);
            Array.Clear(_blockedHomes, 0, _blockedHomes.Length);
            Array.Clear(_exampleHomes, 0, _exampleHomes.Length);
            int capacity = 0, residents = 0, ready = 0;
            foreach (var id in _statBuildingsV2)
            {
                ref var b = ref city.Buildings.GetSimulationRef(id);
                if (b.Type != CellType.Residential || b.DistrictId != _housingDistrict) continue;
                int homes = HousingRules.Capacity(V2.UtilitiesV2.Facts(b));
                capacity += homes;
                residents += b.ResidentCount;
                int vacancies = Math.Max(0, homes - b.ResidentCount);
                int issue = (int)economy.HousingObstacle(b, economy.HomeHappiness(b));
                if (issue == 0) ready += vacancies;
                else
                {
                    _blockedHomes[issue] += vacancies;
                    if (!_exampleHomes[issue].IsValid) _exampleHomes[issue] = id;
                }
            }
            var today = economy.DistrictMigration(_housingDistrict, false);
            var yesterday = economy.DistrictMigration(_housingDistrict, true);
            _housingSummary.text = UiText.HousingOccupancy(residents, capacity) + "\n" +
                UiText.HousingReady(ready) + "\n" + UiText.HousingMigrationLine(UiText.HousingToday, today) +
                "\n" + (economy.HasPreviousMigrationDay ? UiText.HousingMigrationLine(UiText.HousingYesterday, yesterday) +
                    "\n" + UiText.HousingDepartureBreakdown(yesterday) : UiText.HousingNoHistory) + "\n" + UiText.HousingFocusHint;
            for (int i = 1; i < _reasonButtons.Length; i++)
            {
                var cause = (HousingIssue)i;
                int departures = today.ByCause(cause);
                _reasonButtons[i].gameObject.SetActive(_blockedHomes[i] > 0 || departures > 0);
                _reasonButtons[i].interactable = _exampleHomes[i].IsValid;
                _reasonLabels[i].text = UiText.HousingReasonCounts(cause, _blockedHomes[i], departures);
            }
        }
    }
}
