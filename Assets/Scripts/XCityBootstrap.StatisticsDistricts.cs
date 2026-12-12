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
        private ScrollView _districtTable;
        private VisualElement _housingPage;
        private readonly List<Button> _statDistrictRows = new List<Button>();
        private readonly List<Label[]> _statDistrictText = new List<Label[]>();
        private readonly List<VisualElement> _statDistrictColors = new List<VisualElement>();
        private Label _statNoDistricts;
        private readonly Button[] _statHeaders = new Button[DistrictStatColumns];
        private int _statColumn;
        private bool _statDescending;
        private Comparison<V2.EntityId> _compareDistricts;
        private V2.EntityId _housingDistrict;
        private readonly int[] _blockedHomes = new int[(int)HousingIssue.Count];
        private readonly V2.EntityId[] _exampleHomes = new V2.EntityId[(int)HousingIssue.Count];
        private readonly Button[] _reasonButtons = new Button[(int)HousingIssue.Count];
        private Label _housingDistrictLabel, _housingSummary;
        private readonly List<V2.EntityId> _statDistrictsV2 = new List<V2.EntityId>();
        private readonly Dictionary<V2.EntityId, (int population, long happiness, int jammed, int roads)> _districtTotalsV2 =
            new Dictionary<V2.EntityId, (int, long, int, int)>();
        private readonly List<V2.EntityId> _districtRowsV2 = new List<V2.EntityId>();
        private int _statisticsJammedRoads;

        private void BuildDistrictStatistics(VisualElement parent)
        {
            var header = PanelKit.Box("x-table__head");
            for (int i = 0; i < DistrictStatColumns; i++)
            {
                int column = i;
                header.Add(_statHeaders[i] = XUi.Styled(new Button(() => SortDistricts(column)) { text = UiText.StatsColumns[i] },
                    "x-table__sort", i == 0 ? "x-table__name" : "x-table__cell"));
            }
            parent.Add(header);
            parent.Add(_districtTable = PanelKit.Scroll("x-page"));
            _statNoDistricts = PanelKit.Line(_districtTable, UiText.StatsNoDistricts, XUi.Secondary);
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
                label.AddToClassList(col == 0 ? "x-district__name" : "x-table__cell");
                (col == 0 ? name : button).Add(label);
            }
            _districtTable.Add(button);
            _statDistrictRows.Add(button);
            _statDistrictText.Add(labels);
            _statDistrictColors.Add(color);
            _districtRowsV2.Add(default);
        }

        private void FocusDistrictRow(int row)
        {
            if ((uint)row >= (uint)_districtRowsV2.Count ||
                !_worldV2.City.Districts.TryGetSummary(_districtRowsV2[row], out var district)) return;
            FocusStatisticsDistrict(district);
        }

        private void FocusStatisticsDistrict(V2.DistrictPolygon district)
        {
            ToggleBudget();
            SelectTool(BuildTool.Pan);
            var p = district.LabelAnchor;
            FocusCamera(new Vector3(p.X, _worldV2.City.Terrain.SampleHeight(p.X, p.Z), p.Z));
            _inspectBuildingV2 = _inspectRoadV2 = _inspectZoneV2 = default;
            _inspectBusStopV2 = default;
            _inspectDistrictV2 = district.Id;
            RefreshInspectorV2();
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
            CollectDistrictTraffic();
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

        private void CollectDistrictTraffic()
        {
            var city = _worldV2.City;
            _statisticsJammedRoads = 0;
            city.Roads.CopyEdgeIds(_statRoadsV2);
            foreach (var edgeId in _statRoadsV2)
            {
                if (!city.Roads.TryGetEdge(edgeId, out var road)) continue;
                bool jammed = road.TrafficLoad >= 1;
                if (jammed) _statisticsJammedRoads++;
                if (!city.Districts.HasDistricts || !city.Districts.TryFindDistrictAt(V2.CityWorldV2.Flat(road.Curve.Evaluate(.5f)), out var district)) continue;
                _districtTotalsV2.TryGetValue(district, out var totals);
                totals.roads++;
                if (jammed) totals.jammed++;
                _districtTotalsV2[district] = totals;
            }
        }

        private (string District, int Jammed, int Roads) WorstTrafficDistrict()
        {
            var districts = _worldV2.City.Districts;
            districts.CopyDistrictIds(_statDistrictsV2);
            V2.EntityId worst = default;
            int worstJammed = 0, worstRoads = 0;
            foreach (var id in _statDistrictsV2)
            {
                if (!_districtTotalsV2.TryGetValue(id, out var totals) ||
                    !StatisticsOverview.IsWorseTraffic(totals.jammed, totals.roads, worstJammed, worstRoads)) continue;
                worst = id;
                worstJammed = totals.jammed;
                worstRoads = totals.roads;
            }
            return districts.TryGetSummary(worst, out var district)
                ? (district.Name, worstJammed, worstRoads)
                : (null, _statisticsJammedRoads, _statRoadsV2.Count);
        }

        private void BuildHousingStatistics(VisualElement page)
        {
            _housingPage = PanelKit.Box("x-page", "x-housing");
            var bar = PanelKit.Box("x-housing__bar");
            bar.Add(XUi.Button(UiText.StatsHousingBack, () => ShowHousing(false), ButtonKind.Secondary));
            bar.Add(XUi.IconButton(UiIcon.ChevronLeft, () => ChangeHousingDistrict(-1)));
            bar.Add(_housingDistrictLabel = XUi.Text("", XUi.Title));
            _housingDistrictLabel.AddToClassList("x-housing__district");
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
            page.Add(_housingPage);
        }

        private void ShowHousing(bool shown) =>
            ShowStatisticsView(shown ? StatisticsView.Housing : StatisticsView.Population);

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
            city.Districts.CopyDistrictIds(_statDistrictsV2);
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
