using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Button = UnityEngine.UIElements.Button;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const int StatisticsTileCount = (int)StatisticsView.Milestone;
        private const int HappinessChartMetric = 2;
        private StatisticsView _statisticsView;
        private readonly VisualElement[] _statisticsPages = new VisualElement[(int)StatisticsView.Count];
        private readonly (Button Button, Label Value, Label Trend, Label Reason)[] _statisticsTiles =
            new (Button, Label, Label, Label)[StatisticsTileCount];
        private Button _statisticsDistrictsButton, _statisticsServiceMap;
        private Label _statAge, _statEducation, _statTourism;
        private Label _statIncome, _statSpending, _statNet;
        private Label _statHappinessCause, _statHappinessAffected, _statJams, _statRiders;
        private readonly Label[] _statServiceValues = new Label[UiText.StatsServiceNames.Length];
        private StatisticsService _weakestStatisticsService;
        private Label _statMilestoneTier, _statMilestoneSummary, _statMilestonePerk;
        private VisualElement _statMilestoneFill;
        private LineChart _statisticsChart;
        private Label _statSelection;
        private readonly Label[] _statDays = new Label[3], _statAxis = new Label[3];
        private readonly (TrendBarChart Chart, Label Info)[] _statisticsBars =
            new (TrendBarChart, Label)[V2.DailyHistoryV2.MetricCount];

        private (V2.CityWorldV2 World, long Tick, int Money, int Buildings, int Roads, int Districts)? _shownStatisticsV2;
        private (V2.CityWorldV2 World, StatisticsView View, long Day, int Count) _shownStatisticsChart;

        private V2.CityWorldV2 _statisticsWorldV2;
        private DayHistory<CityDaySample> _historyV2 = new DayHistory<CityDaySample>();
        private readonly List<V2.EntityId> _statBuildingsV2 = new List<V2.EntityId>();
        private readonly List<V2.EntityId> _statRoadsV2 = new List<V2.EntityId>();
        private long _lastStatisticsDayV2;
        private (int Bus, int Metro, int Rail, int Ferry) _lastTransitPassengers;

        private void BuildStatisticsPage(VisualElement parent)
        {
            BuildStatisticsOverview(parent);
            BuildPopulationStatistics(parent);
            BuildFinanceStatistics(parent);
            BuildHappinessStatistics(parent);
            BuildTrafficStatistics(parent);
            BuildServiceStatistics(parent);
            BuildMilestoneStatistics(parent);
            BuildDistrictStatistics(BuildStatisticsView(parent, StatisticsView.Districts));
            BuildHousingStatistics(parent);
            _statisticsPages[(int)StatisticsView.Housing] = _housingPage;

            foreach (var page in _statisticsPages)
                PanelKit.Show(page, page == _statisticsPages[(int)StatisticsView.Overview]);
        }

        private void BuildStatisticsOverview(VisualElement parent)
        {
            var page = _statisticsPages[(int)StatisticsView.Overview] = PanelKit.Box("x-page");
            parent.Add(page);
            var header = PanelKit.Box("x-stats__header");
            header.Add(XUi.Text(UiText.StatsOverview, XUi.DialogTitle));
            header.Add(XUi.Styled(new Label(UiText.StatsWeekTrend), XUi.Caption, "x-stats__trend-key"));
            _statisticsDistrictsButton = XUi.Button(UiText.District, () => ShowStatisticsView(StatisticsView.Districts), ButtonKind.Secondary);
            _statisticsDistrictsButton.AddToClassList("x-stats__districts");
            header.Add(_statisticsDistrictsButton);
            page.Add(header);

            var grid = PanelKit.Box("x-stats__grid");
            page.Add(grid);
            VisualElement row = null;
            for (int i = 0; i < StatisticsTileCount; i++)
            {
                if (i % 3 == 0)
                {
                    row = PanelKit.Box("x-stats__tile-row");
                    grid.Add(row);
                }
                var view = (StatisticsView)(i + 1);
                var button = XUi.Styled(new Button(() => ShowStatisticsView(view)), "x-card", "x-stats__tile");
                button.name = "statistics-tile-" + view;
                button.Add(XUi.Text(UiText.StatsViewTitles[(int)view], XUi.Body));
                var reading = PanelKit.Box("x-stats__reading");
                var value = XUi.Styled(new Label(), XUi.Number, "x-stats__value");
                var trend = XUi.Styled(new Label(), XUi.Body, "x-stats__arrow");
                reading.Add(value);
                reading.Add(trend);
                button.Add(reading);
                var reason = XUi.Styled(new Label(), XUi.Caption, "x-stats__reason");
                button.Add(reason);
                row.Add(button);
                _statisticsTiles[i] = (button, value, trend, reason);
            }
        }

        private VisualElement BuildStatisticsView(VisualElement parent, StatisticsView view, string actionText = null, Action action = null)
        {
            var page = _statisticsPages[(int)view] = PanelKit.Box("x-page");
            parent.Add(page);
            var header = PanelKit.Box("x-stats__header");
            var back = XUi.IconButton(UiIcon.ArrowBack, () => ShowStatisticsView(StatisticsView.Overview));
            back.AddToClassList("x-stats__back");
            back.tooltip = UiText.StatsBack;
            header.Add(back);
            header.Add(XUi.Styled(new Label(UiText.StatsViewTitles[(int)view]), XUi.DialogTitle, "x-stats__title"));
            if (action != null) header.Add(XUi.Button(actionText, action, ButtonKind.Secondary));
            page.Add(header);
            return page;
        }

        private static VisualElement BuildStatisticsBody(VisualElement parent)
        {
            var scroll = PanelKit.Scroll("x-page");
            var body = PanelKit.Box("x-stats__body");
            scroll.Add(body);
            parent.Add(scroll);
            return body;
        }

        private void BuildPopulationStatistics(VisualElement parent)
        {
            var page = BuildStatisticsView(parent, StatisticsView.Population, UiText.StatsHousing, () => ShowHousing(true));
            var body = BuildStatisticsBody(page);
            BuildStatisticsBars(body, V2.DailyHistoryV2.MetricPopulation, UiText.StatsMetrics[0]);
            var facts = PanelKit.Box("x-card", "x-stats__facts");
            _statAge = BuildStatisticsFact(facts, UiText.StatsAgeTitle);
            _statEducation = BuildStatisticsFact(facts, UiText.StatsEducationTitle);
            _statTourism = BuildStatisticsFact(facts, UiText.StatsTourismTitle);
            body.Add(facts);
        }

        private void BuildFinanceStatistics(VisualElement parent)
        {
            var page = BuildStatisticsView(parent, StatisticsView.Finance, UiText.StatsOpenBudget, () => ShowBudgetTab(false));
            var body = BuildStatisticsBody(page);
            BuildStatisticsBars(body, V2.DailyHistoryV2.MetricFunds, UiText.StatsCash);
            var facts = PanelKit.Box("x-card", "x-stats__facts");
            _statIncome = PanelKit.ValueRow(facts, UiText.StatsIncomePerTick);
            _statSpending = PanelKit.ValueRow(facts, UiText.StatsSpendingPerTick);
            _statNet = PanelKit.ValueRow(facts, UiText.StatsNetPerTick);
            body.Add(facts);
        }

        private void BuildHappinessStatistics(VisualElement parent)
        {
            var page = BuildStatisticsView(parent, StatisticsView.Happiness, UiText.StatsHappinessMap,
                () => OpenStatisticsOverlay(CityOverlayMode.Happiness));
            var body = BuildStatisticsBody(page);
            var chart = PanelKit.Box("x-card", "x-stats__chart");
            chart.Add(XUi.Text(UiText.StatsHistoryTitle(UiText.Happiness), XUi.Caption));
            BuildHappinessChart(chart);
            body.Add(chart);
            var facts = PanelKit.Box("x-card", "x-stats__facts");
            _statHappinessCause = BuildStatisticsFact(facts, UiText.StatsHappinessCause);
            _statHappinessAffected = BuildStatisticsFact(facts, UiText.StatsAffectedResidents);
            body.Add(facts);
        }

        private void BuildTrafficStatistics(VisualElement parent)
        {
            var page = BuildStatisticsView(parent, StatisticsView.Traffic, UiText.StatsTrafficMap,
                () => OpenStatisticsOverlay(CityOverlayMode.Traffic));
            var body = BuildStatisticsBody(page);
            BuildStatisticsBars(body, V2.DailyHistoryV2.MetricTrafficFlow, UiText.StatsTrafficFlow);
            var facts = PanelKit.Box("x-card", "x-stats__facts");
            _statJams = PanelKit.ValueRow(facts, UiText.StatsJammedRoads);
            _statRiders = BuildStatisticsFact(facts, UiText.StatsTransitYesterday);
            body.Add(facts);
        }

        private void BuildServiceStatistics(VisualElement parent)
        {
            var page = BuildStatisticsView(parent, StatisticsView.Services);
            var header = page.Q<VisualElement>(className: "x-stats__header");
            _statisticsServiceMap = XUi.Button(UiText.StatsServiceMap, OpenWeakestServiceOverlay, ButtonKind.Secondary);
            header.Add(_statisticsServiceMap);
            var scroll = PanelKit.Scroll("x-page");
            var facts = PanelKit.Box("x-card");
            for (int i = 0; i < _statServiceValues.Length; i++)
                _statServiceValues[i] = PanelKit.ValueRow(facts, UiText.StatsServiceCoverageNames[i]);
            scroll.Add(facts);
            page.Add(scroll);
        }

        private void BuildMilestoneStatistics(VisualElement parent)
        {
            var page = BuildStatisticsView(parent, StatisticsView.Milestone, UiText.StatsMilestoneRoadmap, OpenMilestoneRoadmap);
            var scroll = PanelKit.Scroll("x-page");
            var milestone = PanelKit.Box("x-card", "x-milestone");
            milestone.Add(_statMilestoneTier = XUi.Text("", XUi.Title));
            var track = PanelKit.Box("x-milestone__track");
            track.Add(_statMilestoneFill = PanelKit.Box("x-milestone__fill"));
            milestone.Add(track);
            milestone.Add(_statMilestoneSummary = XUi.Styled(new Label(), XUi.Secondary, "x-milestone__summary"));
            milestone.Add(_statMilestonePerk = XUi.Styled(new Label(), XUi.Caption, "x-milestone__perk"));
            scroll.Add(milestone);
            page.Add(scroll);
        }

        private void BuildStatisticsBars(VisualElement body, int metric, string title)
        {
            var card = PanelKit.Box("x-card", "x-stats__chart");
            card.Add(XUi.Text(UiText.StatsHistoryTitle(title), XUi.Caption));
            var bars = new TrendBarChart(metric);
            card.Add(bars);
            var info = PanelKit.Line(card, "", XUi.Secondary);
            _statisticsBars[metric] = (bars, info);
            body.Add(card);
        }

        private void BuildHappinessChart(VisualElement parent)
        {
            var chartRow = PanelKit.Box("x-chart-row");
            var axis = PanelKit.Box("x-chart__axis");
            var plot = PanelKit.Box("x-chart__plot");
            var days = PanelKit.Box("x-chart__days");
            _statisticsChart = new LineChart { Selected = SelectStatisticsPoint };
            for (int i = 0; i < 3; i++)
            {
                axis.Add(_statAxis[i] = XUi.Styled(new Label(), XUi.Caption, "x-chart__value"));
                _statAxis[i].style.top = Length.Percent(100f - i * 50f);
                days.Add(_statDays[i] = XUi.Styled(new Label(), XUi.Caption, "x-chart__day"));
            }
            plot.Add(_statisticsChart);
            plot.Add(days);
            chartRow.Add(axis);
            chartRow.Add(plot);
            parent.Add(chartRow);
            _statSelection = PanelKit.Line(parent, "", XUi.Secondary);
        }

        private static Label BuildStatisticsFact(VisualElement parent, string name)
        {
            var fact = PanelKit.Box("x-stats__fact");
            fact.Add(XUi.Text(name, XUi.Caption));
            var value = PanelKit.Line(fact, "", XUi.Body);
            parent.Add(fact);
            return value;
        }

        private void ShowStatisticsView(StatisticsView view)
        {
            if (_statisticsView != view)
            {
                PanelKit.Show(_statisticsPages[(int)_statisticsView], false);
                _statisticsView = view;
                PanelKit.Show(_statisticsPages[(int)view], true);
            }
            RefreshStatisticsPage(force: true);
        }

        private void OpenStatisticsOverlay(CityOverlayMode overlay)
        {
            ToggleBudget();
            SetBuildBarOverlay(overlay);
        }

        private void OpenWeakestServiceOverlay() => OpenStatisticsOverlay(_weakestStatisticsService switch
        {
            StatisticsService.Garbage => CityOverlayMode.Garbage,
            StatisticsService.Power => CityOverlayMode.Power,
            StatisticsService.Water => CityOverlayMode.Water,
            _ => CityOverlayMode.Services
        });

        private void RecordStatisticsV2()
        {
            var economy = _worldV2.City.Economy;
            long day = GameClock.DayAt(economy.TickCount);
            if (_statisticsWorldV2 != _worldV2)
            {
                _statisticsWorldV2 = _worldV2;
                _historyV2 = new DayHistory<CityDaySample>();
                _lastStatisticsDayV2 = day;
                _lastTransitPassengers = ReadStatisticsPassengers();
                return;
            }
            if (day == _lastStatisticsDayV2) return;

            var passengers = ReadStatisticsPassengers();
            var service = ReadStatisticsServices(economy).Weakest;
            _historyV2.Add(new CityDaySample
            {
                day = _lastStatisticsDayV2,
                population = economy.Population,
                happiness = economy.Happiness,
                busRiders = Math.Max(0, passengers.Bus - _lastTransitPassengers.Bus),
                metroRiders = Math.Max(0, passengers.Metro - _lastTransitPassengers.Metro),
                railRiders = Math.Max(0, passengers.Rail - _lastTransitPassengers.Rail),
                ferryRiders = Math.Max(0, passengers.Ferry - _lastTransitPassengers.Ferry),
                serviceCoverage = service.Coverage < 0 ? null : service.Coverage
            });
            _lastStatisticsDayV2 = day;
            _lastTransitPassengers = passengers;
        }

        private (int Bus, int Metro, int Rail, int Ferry) ReadStatisticsPassengers()
        {
            var transit = _worldV2.TransitOperations;
            return (transit.Delivered(V2.TransitModeV2.Bus) + transit.Delivered(V2.TransitModeV2.Tram),
                transit.Delivered(V2.TransitModeV2.Metro), transit.Delivered(V2.TransitModeV2.RailPassenger),
                transit.Delivered(V2.TransitModeV2.Ferry));
        }

        private void RefreshStatisticsPage(bool force = false)
        {
            if (_worldV2 == null) return;
            var city = _worldV2.City;
            var economy = city.Economy;
            var state = (_worldV2, (long)economy.TickCount, economy.Money, city.Buildings.Version, city.Roads.Version, city.Districts.Version);
            if (!force && _shownStatisticsV2 == state) return;
            _shownStatisticsV2 = state;

            switch (_statisticsView)
            {
                case StatisticsView.Overview:
                    RefreshStatisticsOverview(economy);
                    break;
                case StatisticsView.Population:
                    RefreshStatisticsBars(V2.DailyHistoryV2.MetricPopulation);
                    _statAge.text = UiText.AgeCityBreakdown(economy.Children, economy.Workers, economy.Seniors);
                    _statEducation.text = UiText.StatsEducation(economy.EducatedResidents, economy.UniversityResidents, economy.Population);
                    _statTourism.text = UiText.StatsTourismSummary(economy.DailyTourists, economy.TouristAttractiveness);
                    break;
                case StatisticsView.Finance:
                    RefreshStatisticsBars(V2.DailyHistoryV2.MetricFunds);
                    _statIncome.text = HudFormat.Money(economy.Budget.Income);
                    _statSpending.text = HudFormat.Money(economy.Budget.Spending);
                    _statNet.text = UiText.StatsSignedMoney(economy.Budget.Net);
                    break;
                case StatisticsView.Happiness:
                    RefreshHappinessChart();
                    var (penalty, residents) = ReadHappinessCause();
                    _statHappinessCause.text = UiText.StatsHappinessReason(penalty, economy.Population);
                    _statHappinessAffected.text = economy.Population > 0 ? HudFormat.Count(residents) : UiText.StatsMissing;
                    break;
                case StatisticsView.Traffic:
                    RefreshStatisticsBars(V2.DailyHistoryV2.MetricTrafficFlow);
                    _districtTotalsV2.Clear();
                    CollectDistrictTraffic();
                    _statJams.text = UiText.StatsRoadsJammed(_statisticsJammedRoads, _statRoadsV2.Count);
                    _statRiders.text = _historyV2.Count > 0 ? HudFormat.Count(_historyV2[_historyV2.Count - 1].PublicTransportRiders) : UiText.StatsMissing;
                    break;
                case StatisticsView.Services:
                    var services = ReadStatisticsServices(economy);
                    _statServiceValues[0].text = UiText.StatsServicePercent(services.Garbage);
                    _statServiceValues[1].text = UiText.StatsServicePercent(services.Power);
                    _statServiceValues[2].text = UiText.StatsServicePercent(services.Water);
                    _statServiceValues[3].text = UiText.StatsServicePercent(services.Health);
                    var weakest = services.Weakest;
                    _weakestStatisticsService = weakest.Service;
                    _statisticsServiceMap.SetEnabled(weakest.Coverage >= 0);
                    break;
                case StatisticsView.Milestone:
                    RefreshMilestoneBreakdown(economy);
                    break;
                case StatisticsView.Districts:
                    RefreshDistrictStatisticsV2();
                    break;
                case StatisticsView.Housing:
                    RefreshHousingStatistics();
                    break;
            }
        }

        private void RefreshStatisticsOverview(V2.CityEconomyV2 economy)
        {
            var history = economy.DailyHistory;
            int? populationTrend = StatisticsOverview.WeekDirection(history, V2.DailyHistoryV2.MetricPopulation);
            int population = economy.Population;
            int unemployment = economy.UnemploymentPercent;
            var populationStatus = StatisticsOverview.PopulationStatus(population, unemployment);
            SetStatisticsTile(StatisticsView.Population, HudFormat.Count(population), populationStatus, populationTrend,
                StatisticsOverview.PopulationReason(populationStatus, unemployment));

            int funds = economy.Money, net = economy.Budget.Net;
            var financeStatus = StatisticsOverview.FinanceStatus(funds, net, economy.Sandbox);
            SetStatisticsTile(StatisticsView.Finance, HudFormat.Money(funds), financeStatus,
                StatisticsOverview.WeekDirection(history, V2.DailyHistoryV2.MetricFunds),
                StatisticsOverview.FinanceReason(financeStatus, funds, net));

            var happinessStatus = StatisticsOverview.HappinessStatus(population, economy.Happiness);
            var (penalty, affected) = StatisticsOverview.NeedsAttention(happinessStatus)
                ? ReadHappinessCause() : (StatisticsOverview.Missing, 0);
            SetStatisticsTile(StatisticsView.Happiness, population > 0 ? HudFormat.Percent(economy.Happiness) : UiText.StatsMissing,
                happinessStatus,
                population == 0 ? null : StatisticsOverview.WeekDirection(_historyV2, services: false),
                StatisticsOverview.HappinessReason(happinessStatus, penalty, affected));

            var roads = _worldV2.City.Roads;
            int flow = roads.EdgeCount == 0 ? StatisticsOverview.Missing : economy.EffectiveTrafficFlowPercent;
            var trafficStatus = StatisticsOverview.TrafficStatus(flow);
            string district = null;
            int jammed = 0, roadCount = roads.EdgeCount;
            if (StatisticsOverview.NeedsAttention(trafficStatus))
            {
                _districtTotalsV2.Clear();
                CollectDistrictTraffic();
                (district, jammed, roadCount) = WorstTrafficDistrict();
            }
            SetStatisticsTile(StatisticsView.Traffic, UiText.StatsServicePercent(flow), trafficStatus,
                flow < 0 ? null : StatisticsOverview.WeekDirection(history, V2.DailyHistoryV2.MetricTrafficFlow),
                StatisticsOverview.TrafficReason(trafficStatus, jammed, roadCount, district));

            var service = ReadStatisticsServices(economy).Weakest;
            var serviceStatus = StatisticsOverview.ServiceStatus(service.Coverage);
            SetStatisticsTile(StatisticsView.Services, UiText.StatsServicePercent(service.Coverage), serviceStatus,
                service.Coverage < 0 ? null : StatisticsOverview.WeekDirection(_historyV2, services: true),
                StatisticsOverview.ServiceReason(serviceStatus, service.Service, service.Coverage));

            int tier = economy.HighestMilestoneReached;
            bool hasNext = V2.CityMilestoneV2.TryGetNextTier(tier, out var next);
            int? remaining = hasNext ? Math.Max(0, next.Population - population) : null;
            SetStatisticsTile(StatisticsView.Milestone, HudFormat.Count(tier + 1),
                StatisticsOverview.MilestoneStatus(tier, population), hasNext ? populationTrend : populationTrend.HasValue ? 0 : null,
                StatisticsOverview.MilestoneReason(tier, remaining));
        }

        private void SetStatisticsTile(StatisticsView view, string value, StatisticsStatus status, int? direction, string reason)
        {
            var tile = _statisticsTiles[(int)view - 1];
            tile.Value.text = value;
            tile.Trend.text = direction.HasValue ? UiText.StatsTrend(direction.Value) : UiText.StatsMissing;
            tile.Reason.text = reason;
            tile.Button.tooltip = UiText.StatsTileTooltip(reason, status, direction.HasValue, view);
            tile.Button.EnableInClassList("x-stats__tile--good", status == StatisticsStatus.Good);
            tile.Button.EnableInClassList("x-stats__tile--warning", status == StatisticsStatus.Warning);
            tile.Button.EnableInClassList("x-stats__tile--danger", status == StatisticsStatus.Danger);
        }

        private (int Penalty, int Residents) ReadHappinessCause()
        {
            if (_worldV2.City.Economy.Population == 0) return (StatisticsOverview.Missing, 0);
            var city = _worldV2.City;
            Span<int> residents = stackalloc int[UiText.StatsHappinessPenalties.Length];
            residents.Clear();
            city.Buildings.CopyIds(_statBuildingsV2);
            foreach (var id in _statBuildingsV2)
            {
                ref var home = ref city.Buildings.GetSimulationRef(id);
                if (home.Type != CellType.Residential || home.ResidentCount <= 0) continue;
                city.Economy.HomeHappiness(home, out var penalties);
                for (int i = 0; i < residents.Length; i++)
                    if (((int)penalties & (1 << i)) != 0) residents[i] += home.ResidentCount;
            }
            int dominant = StatisticsOverview.DominantPenalty(residents);
            return (dominant, dominant < 0 ? 0 : residents[dominant]);
        }

        private readonly struct StatisticsServiceCoverage
        {
            internal readonly int Garbage, Power, Water, Health;

            internal StatisticsServiceCoverage(int garbage, int power, int water, int health) =>
                (Garbage, Power, Water, Health) = (garbage, power, water, health);

            internal (StatisticsService Service, int Coverage) Weakest =>
                StatisticsOverview.WeakestService(Garbage, Power, Water, Health);
        }

        private StatisticsServiceCoverage ReadStatisticsServices(V2.CityEconomyV2 economy)
        {
            var utility = economy.Utilities;
            int garbage = economy.UnlockPopulation >= BuildingCatalog.UnlockPopulation(BuildingModel.Landfill)
                ? StatisticsOverview.PercentServed(economy.Services.GarbageCollected, economy.Services.GarbageProduced)
                : StatisticsOverview.Missing;
            int health = StatisticsOverview.Missing;
            if (economy.Population > 0 && (V2.CityEconomyV2.UnlockedResidentialServices(economy.UnlockPopulation) & V2.CoverageV2.Health) != 0)
            {
                var buildings = _worldV2.City.Buildings;
                buildings.CopyIds(_statBuildingsV2);
                int residents = 0, covered = 0;
                foreach (var id in _statBuildingsV2)
                {
                    ref var home = ref buildings.GetSimulationRef(id);
                    if (home.Type != CellType.Residential || home.ResidentCount <= 0) continue;
                    residents += home.ResidentCount;
                    if ((home.Coverage & V2.CoverageV2.Health) != 0) covered += home.ResidentCount;
                }
                health = StatisticsOverview.PercentServed(covered, residents);
            }
            return new StatisticsServiceCoverage(garbage,
                StatisticsOverview.PercentServed(utility.ServedPowerKw, utility.PowerDemandKw),
                StatisticsOverview.PercentServed(utility.ServedWaterM3h, utility.WaterDemandM3h), health);
        }

        private void RefreshMilestoneBreakdown(V2.CityEconomyV2 economy)
        {
            int tier = economy.HighestMilestoneReached;
            _statMilestoneTier.text = UiText.CityMilestoneTierLabel(tier);
            _statMilestoneSummary.text = UiText.MilestoneProgressSummary(tier, economy.Population);
            _statMilestonePerk.text = UiText.MilestoneNextPerk(tier);
            _statMilestoneFill.style.width = Length.Percent(V2.CityMilestoneV2.ProgressToNext(tier, economy.Population) * 100f);
        }

        private bool StatisticsChartChanged(long day, int count)
        {
            var state = (_worldV2, _statisticsView, day, count);
            if (_shownStatisticsChart == state) return false;
            _shownStatisticsChart = state;
            return true;
        }

        private void RefreshStatisticsBars(int metric)
        {
            var history = _worldV2.City.Economy.DailyHistory;
            if (!StatisticsChartChanged(history.Latest.Day, history.Count)) return;
            var (chart, info) = _statisticsBars[metric];
            chart.Refresh(history);
            if (history.Count == 0)
            {
                info.text = UiText.StatsNoHistory;
                return;
            }
            history.GetMinMaxLatest(metric, out int min, out int max, out _);
            info.text = UiText.StatsHistoryRange(history[0].Day, history.Latest.Day, min, max, metric);
        }

        private void RefreshHappinessChart()
        {
            int count = _historyV2.Count;
            if (!StatisticsChartChanged(count == 0 ? 0 : _historyV2[count - 1].day, count)) return;
            _statisticsChart.SetSamples(_historyV2, HappinessChartMetric);
            for (int i = 0; i < 3; i++)
            {
                _statAxis[i].text = count == 0 ? "" : UiText.StatsAxisValue(_statisticsChart.AxisValue(i / 2f), HappinessChartMetric);
                int index = ChartScale.DayLabelSample(i, count);
                _statDays[i].text = index < 0 ? "" : UiText.StatsDay(_historyV2[index].day);
                if (index >= 0) _statDays[i].style.left = Length.Percent(ChartScale.X(index, count) * 100f);
            }
            SelectStatisticsPoint(count - 1);
        }

        private void SelectStatisticsPoint(int index)
        {
            _statisticsChart.Select(index);
            _statSelection.text = index < 0 ? UiText.StatsNoHistory : UiText.StatsPoint(_historyV2[index], HappinessChartMetric);
        }
    }
}
