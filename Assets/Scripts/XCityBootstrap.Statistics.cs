using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Button = UnityEngine.UIElements.Button;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const int DistrictStatColumns = 5;
        private VisualElement _statisticsMain, _housingPage;
        private bool _housingShown;
        private readonly Label[] _statCards = new Label[4];
        private Segmented _statMetrics;
        private LineChart _statisticsChart;
        private readonly Label[] _statDays = new Label[3], _statAxis = new Label[3];
        private readonly List<Button> _statDistrictRows = new List<Button>();
        private readonly List<Label[]> _statDistrictText = new List<Label[]>();
        private readonly List<VisualElement> _statDistrictColors = new List<VisualElement>();
        private Label _statSelection, _statNoDistricts;
        private readonly Button[] _statHeaders = new Button[DistrictStatColumns];
        private int _statColumn;
        private bool _statDescending;
        private Comparison<V2.EntityId> _compareDistricts;
        private int _statMetric, _statSelected = -1;
        private V2.EntityId _housingDistrict;
        private readonly int[] _blockedHomes = new int[(int)HousingIssue.Count];
        private readonly V2.EntityId[] _exampleHomes = new V2.EntityId[(int)HousingIssue.Count];
        private readonly Button[] _reasonButtons = new Button[(int)HousingIssue.Count];
        private Label _housingDistrictLabel, _housingSummary;
        private Label _statAgeSummary, _statTourismSummary;
        private VisualElement _statAgeChildrenBar, _statAgeWorkersBar, _statAgeSeniorsBar;
        private Label _statMilestoneTier, _statMilestoneSummary, _statMilestonePerk;
        private VisualElement _statMilestoneFill;
        private (int Tier, int Population)? _shownStatMilestone;
        private Label _trendDaysLabel;
        private readonly TrendBarChart[] _trendCharts = new TrendBarChart[V2.DailyHistoryV2.MetricCount];
        private readonly Label[] _trendLatest = new Label[V2.DailyHistoryV2.MetricCount];
        private readonly Label[] _trendRange = new Label[V2.DailyHistoryV2.MetricCount];
        private int _lastTrendCount = -1;
        private long _lastTrendDay = -1;

        private void BuildStatisticsPage(VisualElement page)
        {
            var main = _statisticsMain = PanelKit.Scroll("x-page");
            page.Add(main);
            var cards = PanelKit.Box("x-stats__cards");
            for (int i = 0; i < _statCards.Length; i++)
            {
                var card = PanelKit.Box("x-card", "x-stat-card");
                card.Add(XUi.Text(UiText.StatsCards[i], XUi.Caption));
                card.Add(_statCards[i] = XUi.Text("", XUi.Number));
                cards.Add(card);
            }
            main.Add(cards);
            var milestone = PanelKit.Box("x-card", "x-milestone");
            var milestoneHead = PanelKit.Box("x-row");
            milestoneHead.Add(XUi.Text(UiText.MilestoneTitle, XUi.Caption));
            milestoneHead.Add(_statMilestoneTier = XUi.Text("", XUi.Body));
            _statMilestoneTier.AddToClassList("x-milestone__tier");
            milestone.Add(milestoneHead);
            var milestoneTrack = PanelKit.Box("x-milestone__track");
            milestoneTrack.Add(_statMilestoneFill = PanelKit.Box("x-milestone__fill"));
            milestone.Add(milestoneTrack);
            milestone.Add(_statMilestoneSummary = XUi.Text("", XUi.Secondary));
            _statMilestoneSummary.AddToClassList("x-milestone__summary");
            milestone.Add(_statMilestonePerk = XUi.Text("", XUi.Caption));
            _statMilestonePerk.AddToClassList("x-milestone__perk");
            var statRoadmapBtn = XUi.Button("Xem lộ trình cấp đô thị", OpenMilestoneRoadmap, ButtonKind.Secondary);
            statRoadmapBtn.style.marginTop = 6f;
            milestone.Add(statRoadmapBtn);
            main.Add(milestone);
            main.Add(_statMetrics = PanelKit.Choices(UiText.StatsMetrics, SelectStatisticsMetric, "x-stats__metrics"));

            var chartRow = PanelKit.Box("x-chart-row");
            var axis = PanelKit.Box("x-chart__axis");
            var plot = PanelKit.Box("x-chart__plot");
            var days = PanelKit.Box("x-chart__days");
            _statisticsChart = new LineChart { Selected = SelectStatisticsPoint };
            for (int i = 0; i < 3; i++)
            {
                axis.Add(_statAxis[i] = XUi.Text("", XUi.Caption));
                _statAxis[i].AddToClassList("x-chart__value");
                _statAxis[i].style.top = Length.Percent(100f - i * 50f);
                days.Add(_statDays[i] = XUi.Text("", XUi.Caption));
                _statDays[i].AddToClassList("x-chart__day");
            }
            plot.Add(_statisticsChart);
            plot.Add(days);
            chartRow.Add(axis);
            chartRow.Add(plot);
            main.Add(chartRow);

            var selection = PanelKit.Box("x-row");
            selection.Add(_statSelection = XUi.Text("", XUi.Body));
            _statSelection.AddToClassList("x-row__name");
            selection.Add(XUi.Button(UiText.StatsHousing, () => ShowHousing(true), ButtonKind.Secondary));
            main.Add(selection);

            var age = PanelKit.Box("x-card", "x-age");
            var ageHead = PanelKit.Box("x-row");
            ageHead.Add(XUi.Text(UiText.StatsAgeTitle, XUi.Caption));
            ageHead.Add(_statAgeSummary = XUi.Text("", XUi.Secondary));
            _statAgeSummary.AddToClassList("x-age__summary");
            age.Add(ageHead);
            var track = PanelKit.Box("x-age__track");
            track.Add(_statAgeChildrenBar = PanelKit.Box("x-age__children"));
            track.Add(_statAgeWorkersBar = PanelKit.Box("x-age__workers"));
            track.Add(_statAgeSeniorsBar = PanelKit.Box("x-age__seniors"));
            age.Add(track);
            main.Add(age);

            var tourism = PanelKit.Box("x-card", "x-age");
            var tourismHead = PanelKit.Box("x-row");
            tourismHead.Add(XUi.Text(UiText.StatsTourismTitle, XUi.Caption));
            tourismHead.Add(_statTourismSummary = XUi.Text("", XUi.Secondary));
            _statTourismSummary.AddToClassList("x-age__summary");
            tourism.Add(tourismHead);
            main.Add(tourism);

            var trends = PanelKit.Box("x-card", "x-trends");
            var trendsHead = PanelKit.Box("x-row");
            trendsHead.Add(XUi.Text(UiText.TrendSectionTitle, XUi.Caption));
            trendsHead.Add(_trendDaysLabel = XUi.Text("", XUi.Secondary));
            _trendDaysLabel.AddToClassList("x-age__summary");
            trends.Add(trendsHead);
            var trendGrid = PanelKit.Box("x-trend-grid");
            for (int i = 0; i < V2.DailyHistoryV2.MetricCount; i++)
            {
                var card = PanelKit.Box("x-trend-card");
                var head = PanelKit.Box("x-trend-card__head");
                var title = XUi.Text(UiText.TrendChartTitles[i], XUi.Caption);
                title.AddToClassList("x-ellipsis");
                head.Add(title);
                var latest = XUi.Text(UiText.StatsMissing, XUi.Number);
                latest.AddToClassList("x-trend-card__latest");
                head.Add(latest);
                card.Add(head);
                var barChart = new TrendBarChart(i);
                card.Add(barChart);
                var range = XUi.Text(UiText.TrendNoData, XUi.Caption);
                range.AddToClassList("x-trend-card__range");
                card.Add(range);
                trendGrid.Add(card);
                _trendCharts[i] = barChart;
                _trendLatest[i] = latest;
                _trendRange[i] = range;
            }
            trends.Add(trendGrid);
            main.Add(trends);

            var header = PanelKit.Box("x-table__head");
            for (int i = 0; i < DistrictStatColumns; i++)
            {
                int column = i;
                header.Add(_statHeaders[i] = XUi.Styled(new Button(() => SortDistricts(column)) { text = UiText.StatsColumns[i] },
                    "x-table__sort", i == 0 ? "x-table__name" : "x-table__cell"));
            }
            main.Add(header);
            _statNoDistricts = PanelKit.Line(main, UiText.StatsNoDistricts, XUi.Secondary);
            BuildHousingStatistics(page);
        }

        private void SelectStatisticsMetric(int metric)
        {
            _statMetric = metric;
            RefreshStatisticsChart();
        }

        private void SortDistricts(int column)
        {
            _statDescending = column == _statColumn ? !_statDescending : column != 0;
            _statColumn = column;
            RefreshDistrictStatisticsV2();
        }

        private void AddDistrictStatRow()
        {
            int row = _statDistrictRows.Count;
            var button = XUi.Styled(new Button(() => FocusDistrictRow(row)), "x-district", "x-table__row");
            var name = PanelKit.Box("x-table__name");
            var color = PanelKit.Box("x-swatch");
            name.Add(color);
            button.Add(name);
            var labels = new Label[DistrictStatColumns];
            for (int col = 0; col < DistrictStatColumns; col++)
            {
                var label = labels[col] = XUi.Text("", XUi.Body);
                label.AddToClassList(col == 0 ? "x-ellipsis" : "x-table__cell");
                if (col == 0) label.AddToClassList("x-district__name");
                (col == 0 ? name : button).Add(label);
            }
            _statisticsMain.Add(button);
            _statDistrictRows.Add(button);
            _statDistrictText.Add(labels);
            _statDistrictColors.Add(color);
            _districtRowsV2.Add(default);
        }

        private void FocusDistrictRow(int row)
        {
            if ((uint)row >= (uint)_districtRowsV2.Count ||
                !_worldV2.City.Districts.TryGetSummary(_districtRowsV2[row], out var district)) return;
            ToggleBudget();
            SelectTool(BuildTool.Pan);
            var p = district.LabelAnchor;
            FocusCamera(new Vector3(p.X, _worldV2.City.Terrain.SampleHeight(p.X, p.Z), p.Z));
            _inspectBuildingV2 = _inspectRoadV2 = _inspectZoneV2 = default;
            _inspectBusStopV2 = default;
            _inspectDistrictV2 = district.Id;
            RefreshInspectorV2();
        }

        private (V2.CityWorldV2 World, long Tick, int Money)? _shownStatisticsV2;

        private V2.CityWorldV2 _statisticsWorldV2;
        private DayHistory<CityDaySample> _historyV2 = new DayHistory<CityDaySample>();
        private readonly List<V2.EntityId> _statBuildingsV2 = new List<V2.EntityId>();
        private readonly List<V2.EntityId> _statDistrictsV2 = new List<V2.EntityId>();
        private readonly Dictionary<V2.EntityId, (int population, long happiness, int jammed, int roads)> _districtTotalsV2 =
            new Dictionary<V2.EntityId, (int, long, int, int)>();
        private readonly List<V2.EntityId> _districtRowsV2 = new List<V2.EntityId>();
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
            int bus = transport.Delivered(V2.TransitModeV2.Bus) + transport.Delivered(V2.TransitModeV2.Tram), metro = transport.Delivered(V2.TransitModeV2.Metro);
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
                seniorsPercent = economy.Seniors * 100 / divisor,
                births = economy.YesterdayBirths,
                deaths = economy.YesterdayDeaths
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
                _statHeaders[col].EnableInClassList("x-table__sort--active", col == _statColumn);
                _statHeaders[col].text = col == _statColumn ?
                    UiText.StatsSorted(UiText.StatsColumns[col], _statDescending) : UiText.StatsColumns[col];
            }
            PanelKit.Show(_statNoDistricts, _statDistrictsV2.Count == 0);
            while (_statDistrictRows.Count < _statDistrictsV2.Count)
                AddDistrictStatRow();
            for (int i = 0; i < _statDistrictRows.Count; i++)
            {
                bool visible = i < _statDistrictsV2.Count;
                PanelKit.Show(_statDistrictRows[i], visible);
                if (!visible || !city.Districts.TryGetSummary(_statDistrictsV2[i], out var district)) continue;
                _districtRowsV2[i] = district.Id;
                _districtTotalsV2.TryGetValue(district.Id, out var totals);
                _statDistrictColors[i].style.backgroundColor = (Color)DistrictPalette.DistrictColor(district.ColorIndex);
                var cells = _statDistrictText[i];
                cells[0].text = district.Name;
                cells[1].text = totals.population.ToString("N0");
                cells[2].text = totals.population > 0 ?
                    UiText.StatsPercent(totals.happiness / (float)totals.population) : UiText.StatsMissing;
                cells[3].text = UiText.StatsMissing;
                cells[4].text = totals.roads > 0 ? UiText.StatsPercent(100f * totals.jammed / totals.roads) : UiText.StatsMissing;
                if (city.Economy.HasDistrictAccounts)
                    cells[3].text = city.Economy.DistrictOperatingNet(district.Id).ToString("+#,0;-#,0;0");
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
            RefreshMilestoneBreakdown(force);
            RefreshAgeBreakdown();
            if (_statTourismSummary != null)
                _statTourismSummary.text = UiText.StatsTourismSummary(economy.DailyTourists, economy.TouristAttractiveness, economy.ActiveLandmarkCount, economy.Budget.TourismIncome);
            RefreshTrendChartsV2(force);
            RefreshDistrictStatisticsV2();
            if (_housingShown) RefreshHousingStatistics();
        }

        private void RefreshMilestoneBreakdown(bool force)
        {
            if (_statMilestoneTier == null) return;
            var economy = _worldV2.City.Economy;
            var state = (economy.HighestMilestoneReached, economy.Population);
            if (!force && _shownStatMilestone == state) return;
            _shownStatMilestone = state;
            int tier = economy.HighestMilestoneReached;
            _statMilestoneTier.text = UiText.CityMilestoneTierLabel(tier);
            _statMilestoneTier.tooltip = UiText.CityMilestoneTierLabelEn(tier);
            _statMilestoneSummary.text = UiText.MilestoneProgressSummary(tier, economy.Population);
            _statMilestonePerk.text = UiText.MilestoneNextPerk(tier);
            float progress = V2.CityMilestoneV2.ProgressToNext(tier, economy.Population);
            _statMilestoneFill.style.width = Length.Percent(progress * 100f);
        }

        // The three bars share the track by head count.
        private void RefreshAgeBreakdown()
        {
            var economy = _worldV2.City.Economy;
            _statAgeSummary.text = UiText.AgeCityBreakdown(economy.Children, economy.Workers, economy.Seniors);
            _statAgeChildrenBar.style.flexGrow = economy.Children;
            _statAgeWorkersBar.style.flexGrow = economy.Workers;
            _statAgeSeniorsBar.style.flexGrow = economy.Seniors;
        }

        private void RefreshTrendChartsV2(bool force)
        {
            var history = _worldV2.City.Economy.DailyHistory;
            int count = history.Count;
            long latestDay = count > 0 ? history.Latest.Day : -1;
            if (!force && count == _lastTrendCount && latestDay == _lastTrendDay) return;
            _lastTrendCount = count;
            _lastTrendDay = latestDay;
            _trendDaysLabel.text = UiText.TrendDaysLabel(count);
            for (int i = 0; i < _trendCharts.Length; i++)
            {
                _trendCharts[i].Refresh(history);
                if (count == 0)
                {
                    _trendLatest[i].text = UiText.StatsMissing;
                    _trendRange[i].text = UiText.TrendNoData;
                }
                else
                {
                    history.GetMinMaxLatest(i, out int min, out int max, out int latest);
                    _trendLatest[i].text = UiText.TrendMetricValue(latest, i);
                    _trendRange[i].text = UiText.TrendMinMax(min, max, i);
                }
            }
        }

        private static int CardValue(CityDaySample sample, int index) => index switch
        { 0 => sample.population, 1 => sample.money, 2 => sample.netPerTick, _ => sample.happiness };

        private void RefreshStatisticsChart()
        {
            _statMetrics.Selected = _statMetric;
            var history = _historyV2;
            _statSelected = history.Count - 1;
            _statisticsChart.SetSamples(history, _statMetric);
            for (int i = 0; i < 3; i++)
            {
                _statAxis[i].text = history.Count == 0 ? "" :
                    UiText.StatsAxisValue(_statisticsChart.AxisValue(i / 2f), _statMetric);
                int index = ChartScale.DayLabelSample(i, history.Count);
                _statDays[i].text = index < 0 ? "" : UiText.StatsDay(history[index].day);
                if (index >= 0) _statDays[i].style.left = Length.Percent(ChartScale.X(index, history.Count) * 100f);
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

        private void BuildHousingStatistics(VisualElement page)
        {
            _housingPage = PanelKit.Box("x-page", "x-housing");
            var bar = PanelKit.Box("x-housing__bar");
            bar.Add(XUi.Button(UiText.StatsHousingBack, () => ShowHousing(false), ButtonKind.Secondary));
            bar.Add(XUi.IconButton(UiIcon.ChevronLeft, () => ChangeHousingDistrict(-1)));
            bar.Add(_housingDistrictLabel = XUi.Text("", XUi.Title));
            _housingDistrictLabel.AddToClassList("x-housing__district");
            _housingDistrictLabel.AddToClassList("x-ellipsis");
            bar.Add(XUi.IconButton(UiIcon.ChevronRight, () => ChangeHousingDistrict(1)));
            _housingPage.Add(bar);
            var scroll = PanelKit.Scroll("x-page");
            _housingSummary = PanelKit.Line(scroll, "", XUi.Body);
            for (int i = 1; i < _reasonButtons.Length; i++)
            {
                int cause = i;
                _reasonButtons[i] = XUi.Button("", () => FocusHousingIssue(cause), ButtonKind.Secondary);
                _reasonButtons[i].AddToClassList("x-reason");
                scroll.Add(_reasonButtons[i]);
            }
            _housingPage.Add(scroll);
            PanelKit.Show(_housingPage, false);
            page.Add(_housingPage);
        }

        private void ShowHousing(bool shown)
        {
            _housingShown = shown;
            PanelKit.Show(_housingPage, shown);
            PanelKit.Show(_statisticsMain, !shown);
            if (shown) RefreshHousingStatistics();
        }

        private void FocusHousingIssue(int cause)
        {
            if (!_worldV2.City.Buildings.TryGet(_exampleHomes[cause], out var b)) return;
            ToggleBudget();
            SelectTool(BuildTool.Pan);
            FocusCamera(V2.RoadRibbonRenderer.Vector(b.Position));
            InspectV2(b.Footprint.Center);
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
                PanelKit.Show(_reasonButtons[i], _blockedHomes[i] > 0 || departures > 0);
                _reasonButtons[i].SetEnabled(_exampleHomes[i].IsValid);
                _reasonButtons[i].text = UiText.HousingReasonCounts(cause, _blockedHomes[i], departures);
            }
        }
    }
}
