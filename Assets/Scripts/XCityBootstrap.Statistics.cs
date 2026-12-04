using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private RectTransform _statisticsPage;
        private Button _statisticsTab;
        private readonly Text[] _statCards = new Text[4];
        private readonly Button[] _statMetrics = new Button[UiText.StatsMetrics.Length], _statHeaders = new Button[5];
        private readonly Text[] _statHeaderText = new Text[5];
        private readonly Text[] _statDays = new Text[3], _statAxis = new Text[3];
        private readonly Button[] _statDistrictRows = new Button[CitySimulation.MaxDistricts];
        private readonly Text[,] _statDistrictText = new Text[CitySimulation.MaxDistricts, 5];
        private readonly Image[] _statDistrictColors = new Image[CitySimulation.MaxDistricts];
        private readonly int[] _statDistrictIds = new int[CitySimulation.MaxDistricts];
        private XCityStatisticsChart _statisticsChart;
        private Text _statSelection, _statNoDistricts;
        private int _statMetric, _statColumn, _statSelected = -1;
        private bool _statDescending;
        private long _statsShownDay = -1;
        private GameObject _housingStatsPanel;
        private Text _housingDistrictLabel, _housingSummary;
        private readonly Text[] _housingReasonLabels = new Text[(int)HousingIssue.Count];
        private readonly Button[] _housingReasonButtons = new Button[(int)HousingIssue.Count];
        private int _housingStatsDistrict;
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
                bool available = _worldV2 == null || metric is 0 or 1 or 2 or 3 or 6 or 7;
                var button = _statMetrics[i] = DistrictButton(page, UiText.StatsMetrics[i], () =>
                {
                    _statMetric = metric;
                    RefreshStatisticsChart();
                });
                button.gameObject.SetActive(available);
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
            var ageOverlayBtn = DistrictButton(ageCard.transform, UiText.StatsAgeOverlay, () =>
            {
                ToggleBudget();
                SelectTool(BuildTool.Pan);
                SetBuildBarOverlay(CityOverlayMode.Age);
            });
            Place((RectTransform)ageOverlayBtn.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f),
                new Vector2(-120f, -19f), new Vector2(-6f, 19f));

            if (_worldV2 != null) ageOverlayBtn.gameObject.SetActive(false);

            var columns = BuildRect(page, "DistrictStatColumns", new Vector2(0, 1), Vector2.one,
                new Vector2(0, -370f), new Vector2(0, -326f));
            for (int i = 0; i < _statHeaders.Length; i++)
            {
                int column = i;
                var button = _statHeaders[i] = DistrictButton(columns, UiText.StatsColumns[i], () => SortDistrictStatistics(column));
                _statHeaderText[i] = button.GetComponentInChildren<Text>();
                if (_worldV2 != null) button.interactable = false;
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
                    if (_worldV2 == null) FocusStatisticsDistrict(_statDistrictIds[row]);
                    else if (_worldV2.City.Districts.TryGetSummary(_districtRowsV2[row], out var district))
                    {
                        ToggleBudget();
                        SelectTool(BuildTool.Pan);
                        var p = district.LabelAnchor;
                        FocusCamera(new Vector3(p.X, _worldV2.City.Terrain.SampleHeight(p.X,p.Z), p.Z));
                    }
                });
                var swatch = _statDistrictColors[i] = BuildRect(button.transform, "DistrictColor",
                    new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(8, -8), new Vector2(24, 8))
                    .gameObject.AddComponent<Image>();
                swatch.raycastTarget = false;
                for (int col = 0; col < _statHeaders.Length; col++)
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
        private readonly Dictionary<V2.EntityId, int> _districtPopulationV2 = new Dictionary<V2.EntityId, int>();
        private readonly V2.EntityId[] _districtRowsV2 = new V2.EntityId[CitySimulation.MaxDistricts];
        private long _lastStatisticsDayV2, _lastChartDayV2 = -1;
        private readonly List<V2.EntityId> _statRoadsV2 = new List<V2.EntityId>();
        private DayHistory<CityDaySample> StatisticsHistory => _worldV2 != null ? _historyV2 : _city.CityHistory;

        private void RecordStatisticsV2()
        {
            var economy = _worldV2.City.Economy;
            long day = GameClock.DayAt(economy.TickCount);
            if (_statisticsWorldV2 != _worldV2)
            {
                _statisticsWorldV2 = _worldV2;
                _historyV2 = new DayHistory<CityDaySample>();
                _lastStatisticsDayV2 = day;
            }
            if (day == _lastStatisticsDayV2) return;
            int divisor = Math.Max(1, economy.Population), jammed = 0;
            var roads = _worldV2.City.Roads;
            roads.CopyEdgeIds(_statRoadsV2);
            foreach (var id in _statRoadsV2)
                if (roads.TryGetEdge(id, out var edge) && edge.TrafficLoad >= 1) jammed++;
            _historyV2.Add(new CityDaySample
            {
                day = _lastStatisticsDayV2,
                population = economy.Population, money = economy.Money,
                netPerTick = economy.Budget.Net, happiness = economy.Happiness,
                roads = _statRoadsV2.Count, jammed = jammed, demographicsRecorded = true,
                childrenPercent = economy.Children * 100 / divisor,
                seniorsPercent = economy.Seniors * 100 / divisor
            });
            _lastStatisticsDayV2 = day;
        }

        private void RefreshDistrictStatisticsV2()
        {
            var city = _worldV2.City;
            city.Districts.CopyDistrictIds(_statDistrictsV2);
            city.Buildings.CopyIds(_statBuildingsV2);
            _districtPopulationV2.Clear();
            foreach (var id in _statBuildingsV2)
            {
                ref var building = ref city.Buildings.GetSimulationRef(id);
                if (building.Type != CellType.Residential || !building.DistrictId.IsValid) continue;
                _districtPopulationV2.TryGetValue(building.DistrictId, out int population);
                _districtPopulationV2[building.DistrictId] = population + building.ResidentCount;
            }
            _statNoDistricts.gameObject.SetActive(_statDistrictsV2.Count == 0);
            for (int i = 0; i < _statDistrictRows.Length; i++)
            {
                bool visible = i < _statDistrictsV2.Count;
                _statDistrictRows[i].gameObject.SetActive(visible);
                if (!visible || !city.Districts.TryGetSummary(_statDistrictsV2[i], out var district)) continue;
                _districtRowsV2[i] = district.Id;
                _districtPopulationV2.TryGetValue(district.Id, out int population);
                _statDistrictColors[i].color = DistrictOverlayLayer.DistrictColor(district.ColorIndex);
                _statDistrictText[i, 0].text = district.Name;
                _statDistrictText[i, 1].text = population.ToString("N0");
                for (int col = 2; col < _statHeaders.Length; col++) _statDistrictText[i, col].text = UiText.StatsMissing;
                _statDistrictRows[i].interactable = true;
            }
        }

        private void RefreshStatisticsPage(bool force = false)
        {
            if (_worldV2 != null)
            {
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
                return;
            }
            if (_housingStatsPanel.activeSelf) RefreshHousingStatistics();
            var history = _city.CityHistory;
            long day = history.Count == 0 ? 0 : history[history.Count - 1].day;
            if (!force && _statsShownDay == day) return;
            _statsShownDay = day;
            CityDaySample latest = history.Count > 0 ? history[history.Count - 1] : new CityDaySample
            {
                population = _city.Population, money = _city.Money, netPerTick = _city.LastNetIncome, happiness = _city.AverageHappiness
            };
            CityDaySample weekAgo = default;
            for (int i = history.Count - 1; i >= 0; i--)
                if (history[i].day == day - 7) { weekAgo = history[i]; break; }
            for (int i = 0; i < _statCards.Length; i++)
            {
                int value = CardValue(latest, i);
                int trend = weekAgo.day == 0 ? 0 : value.CompareTo(CardValue(weekAgo, i));
                _statCards[i].text = UiText.StatsCardValue(value, i) + " " +
                    (weekAgo.day == 0 ? "" : TrendMarkup(trend));
            }
            RefreshStatisticsChart();
            RefreshAgeBreakdown();
            RefreshDistrictStatistics();
        }

        private void RefreshAgeBreakdown()
        {
            if (_statAgeSummary == null) return;
            int children = _worldV2?.City.Economy.Children ?? _city.Children;
            int workers = _worldV2?.City.Economy.Workers ?? _city.Workers;
            int seniors = _worldV2?.City.Economy.Seniors ?? _city.Seniors;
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

        private static string TrendMarkup(int trend)
        {
            var tint = trend > 0 ? UiTheme.Positive : trend < 0 ? UiTheme.Demolish : UiTheme.TextMuted;
            return $"<color=#{ColorUtility.ToHtmlStringRGB(tint)}>{UiText.StatsTrend(trend)}</color>";
        }

        private void RefreshStatisticsChart()
        {
            for (int i = 0; i < _statMetrics.Length; i++)
                _statMetrics[i].image.color = i == _statMetric ? UiTheme.Active : UiTheme.Button;
            var history = StatisticsHistory;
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
                UiText.StatsPoint(StatisticsHistory[index], _statMetric);
        }

        private void SortDistrictStatistics(int column)
        {
            if (_worldV2 != null) return;
            _statDescending = column == _statColumn ? !_statDescending : column != 0;
            _statColumn = column;
            RefreshDistrictStatistics();
        }

        private DistrictDaySample LatestDistrictStats(int id)
        {
            var history = _city.DistrictHistory(id);
            return history == null || history.Count == 0 ? default : history[history.Count - 1];
        }

        private int CompareStatDistricts(int a, int b)
        {
            DistrictDaySample left = LatestDistrictStats(a), right = LatestDistrictStats(b);
            if (_statColumn != 0 && (left.day == 0 || right.day == 0) && left.day != right.day)
                return left.day == 0 ? 1 : -1;
            int order = _statColumn switch
            {
                0 => string.Compare(_city.GetDistrict(a).name, _city.GetDistrict(b).name, StringComparison.CurrentCultureIgnoreCase),
                1 => left.population.CompareTo(right.population), 2 => left.happiness.CompareTo(right.happiness),
                3 => left.Net.CompareTo(right.Net), _ => left.JamRate.CompareTo(right.JamRate)
            };
            return order == 0 ? a.CompareTo(b) : _statDescending ? -order : order;
        }

        private void RefreshDistrictStatistics()
        {
            for (int col = 0; col < _statHeaders.Length; col++)
            {
                _statHeaderText[col].text = UiText.StatsColumns[col] +
                    (col == _statColumn ? " " + UiText.StatsTrend(_statDescending ? -1 : 1) : "");
                _statHeaders[col].image.color = col == _statColumn ? UiTheme.Active : UiTheme.Button;
            }
            int count = 0;
            for (int id = 1; id <= CitySimulation.MaxDistricts; id++)
            {
                if (_city.GetDistrict(id).id == 0) continue;
                int place = count++;
                while (place > 0 && CompareStatDistricts(id, _statDistrictIds[place - 1]) < 0)
                {
                    _statDistrictIds[place] = _statDistrictIds[place - 1];
                    place--;
                }
                _statDistrictIds[place] = id;
            }
            _statNoDistricts.gameObject.SetActive(count == 0);
            for (int i = 0; i < _statDistrictRows.Length; i++)
            {
                _statDistrictRows[i].gameObject.SetActive(i < count);
                if (i >= count) continue;
                int id = _statDistrictIds[i];
                DistrictData district = _city.GetDistrict(id);
                DistrictDaySample data = LatestDistrictStats(id);
                _statDistrictColors[i].color = DistrictOverlayLayer.DistrictColor(district.color);
                _statDistrictText[i, 0].text = district.name;
                _statDistrictText[i, 1].text = data.day == 0 ? UiText.StatsMissing : data.population.ToString("N0");
                _statDistrictText[i, 2].text = data.day == 0 ? UiText.StatsMissing : UiText.StatsPercent(data.happiness);
                _statDistrictText[i, 3].text = data.day == 0 ? UiText.StatsMissing : UiText.StatsCardValue(data.Net, 2);
                _statDistrictText[i, 4].text = data.day == 0 ? UiText.StatsMissing : UiText.StatsPercent(data.JamRate);
                _statDistrictRows[i].interactable = _city.DistrictCenter(id) >= 0;
            }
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
            Place((RectTransform)previous.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(-154, -102), new Vector2(-110, -58));
            Place((RectTransform)next.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(110, -102), new Vector2(154, -58));
            if (_worldV2 != null)
            {
                previous.gameObject.SetActive(false);
                next.gameObject.SetActive(false);
            }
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
            for (int i = 1; i < _housingReasonLabels.Length; i++)
            {
                HousingIssue issue = (HousingIssue)i;
                _housingReasonButtons[i] = AddInspectorButton(content, issue.ToString(), () => FocusHousingIssue(issue),
                    out _housingReasonLabels[i]);
            }
            panel.SetActive(false);
        }

        private void ChangeHousingDistrict(int direction)
        {
            if (_worldV2 != null) return;
            do
            {
                _housingStatsDistrict = (_housingStatsDistrict + direction + CitySimulation.MaxDistricts + 1) %
                    (CitySimulation.MaxDistricts + 1);
            }
            while (_housingStatsDistrict != 0 && _city.GetDistrict(_housingStatsDistrict).id == 0);
            RefreshHousingStatistics();
        }

        private void RefreshHousingStatistics()
        {
            if (_worldV2 != null)
            {
                var buildings = _worldV2.City.Buildings;
                buildings.CopyIds(_statBuildingsV2);
                int capacity = 0, ready = 0;
                foreach (var id in _statBuildingsV2)
                {
                    ref var building = ref buildings.GetSimulationRef(id);
                    if (building.Type != CellType.Residential) continue;
                    int homes = HousingRules.Capacity(V2.UtilitiesV2.Facts(building));
                    capacity += homes;
                    if (building.Access.IsValid && building.Powered && building.Watered && building.Sewered)
                        ready += Math.Max(0, homes - building.ResidentCount);
                }
                _housingDistrictLabel.text = UiText.Statistics;
                _housingSummary.text = UiText.HousingOccupancy(_worldV2.City.Economy.Population,capacity) + "\n" +
                    UiText.HousingReady(ready) + "\n" + UiText.HousingNoHistory;
                for (int i = 1; i < _housingReasonButtons.Length; i++) _housingReasonButtons[i].gameObject.SetActive(false);
                return;
            }
            int district = _housingStatsDistrict;
            if (district != 0 && _city.GetDistrict(district).id == 0) district = _housingStatsDistrict = 0;
            _housingDistrictLabel.text = district == 0 ? UiText.DistrictUnassigned : _city.GetDistrict(district).name;
            DistrictHousing housing = _city.HousingInDistrict(district);
            MigrationCounts today = _city.HousingMigrationToday(district);
            CityDaySample lastCity = _city.CityHistory.Count == 0 ? default : _city.CityHistory[_city.CityHistory.Count - 1];
            DistrictDaySample lastDistrict = district == 0 ? default : LatestDistrictStats(district);
            bool hasHistory = district == 0 ? lastCity.housingRecorded : lastDistrict.housingRecorded;
            MigrationCounts yesterday = district == 0 ? lastCity.unassignedMigration : lastDistrict.migration;
            _housingSummary.text = UiText.HousingOccupancy(housing.Residents, housing.Capacity) + "\n" +
                UiText.HousingReady(housing.ReadyVacancies) + "\n" + UiText.HousingMigrationLine(UiText.HousingToday, today) +
                (today.displaced > 0 ? "\n" + UiText.HousingDisplaced(today.displaced) : "") + "\n" +
                (hasHistory ? UiText.HousingMigrationLine(UiText.HousingYesterday, yesterday) : UiText.HousingNoHistory) +
                "\n" + UiText.HousingFocusHint;
            for (int i = 1; i < _housingReasonLabels.Length; i++)
            {
                HousingIssue issue = (HousingIssue)i;
                var blocked = _city.HousingBlocker(district, issue);
                int departed = today.ByCause(issue);
                var row = _housingReasonButtons[i];
                row.gameObject.SetActive(blocked.Vacancies > 0 || departed > 0);
                row.interactable = blocked.Example >= 0;
                _housingReasonLabels[i].text = UiText.HousingReasonCounts(issue, blocked.Vacancies, departed);
            }
        }

        private void FocusHousingIssue(HousingIssue issue)
        {
            int index = _city.HousingBlocker(_housingStatsDistrict, issue).Example;
            if (index < 0) return;
            ToggleBudget();
            SelectTool(BuildTool.Pan);
            BeginCameraFlight(new Vector2Int(index / GridSize, index % GridSize), requireInspection: false);
        }

        private void FocusStatisticsDistrict(int id)
        {
            int center = _city.DistrictCenter(id);
            if (center < 0) return;
            ToggleBudget();
            SelectTool(BuildTool.Pan);
            BeginCameraFlight(new Vector2Int(center / GridSize, center % GridSize), requireInspection: false);
        }
    }
}
