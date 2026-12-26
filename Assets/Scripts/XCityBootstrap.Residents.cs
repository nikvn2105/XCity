using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;
using EntityId = XCity.V2.EntityId;
using XButton = UnityEngine.UIElements.Button;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const int ResidentPickerPageSize = 20;
        private readonly List<EntityId> _residentDistricts = new List<EntityId>();
        private readonly List<long> _residentPickerIds = new List<long>();
        private readonly List<ResidentTrendSampleV2> _residentTrend = new List<ResidentTrendSampleV2>();
        private readonly DailyHistoryV2 _districtPopulationTrend = new DailyHistoryV2();
        private readonly (VisualElement Female, VisualElement Male, Label FemaleCount, Label MaleCount, Label Other)[] _residentAgeRows =
            new (VisualElement, VisualElement, Label, Label, Label)[UiText.ResidentAgeRanges.Length];
        private readonly Label[] _residentGenders = new Label[UiText.ResidentGenderNames.Length];
        private readonly Label[] _residentCredentials = new Label[UiText.ResidentCredentialNames.Length];
        private readonly Label[] _residentIndustries = new Label[UiText.ResidentIndustryNames.Length];
        private readonly Label[] _residentSeats = new Label[ServiceCoverageV2.EducationTierCount];
        private Label _residentJobsUsed, _residentJobsFree, _residentToday, _residentYesterday, _residentUnknownEducation;
        private Label _residentPopulation, _residentDisplaced, _residentSeatsFree;
        private readonly Label[] _residentFlowHistory = new Label[7];
        private XButton _residentDistrictButton, _buildingResidentsButton;
        private EntityId _residentDistrict;
        private CityWorldV2 _residentStatisticsWorld;

        private void BuildResidentDistrictFilter(VisualElement body)
        {
            _residentDistrictButton = XUi.Button(UiText.ResidentAllDistricts, OpenResidentDistrictPicker, ButtonKind.Secondary);
            body.Add(_residentDistrictButton);
        }

        private void OpenResidentDistrictPicker()
        {
            var city = _worldV2.City;
            city.Districts.CopyDistrictIds(_residentDistricts);
            var menu = OpenDemolitionPickerV2(UiText.District);
            AddPickerOption(menu, UiText.ResidentAllDistricts, () => SelectResidentDistrict(default));
            foreach (var id in _residentDistricts)
                if (city.Districts.TryGetSummary(id, out var district))
                    AddPickerOption(menu, district.Name, () => SelectResidentDistrict(id));
        }

        private void SelectResidentDistrict(EntityId district)
        {
            CloseDemolitionPickerV2();
            _residentDistrict = district;
            RefreshStatisticsPage(force: true);
        }

        private void BuildResidentStatistics(VisualElement body)
        {
            var ages = PanelKit.Box("x-card", "x-stats__facts");
            _residentPopulation = PanelKit.ValueRow(ages, UiText.StatsMetrics[0]);
            _residentDisplaced = PanelKit.ValueRow(ages, UiText.ResidentDisplaced);
            PanelKit.Section(ages, UiText.StatsAgeTitle);
            for (int i = 0; i < _residentAgeRows.Length; i++)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                var left = AgeBarHalf(row, new Color(.93f, .56f, .73f), true);
                var age = XUi.Text(UiText.ResidentAgeRanges[i], XUi.Caption);
                age.style.width = 49;
                age.style.unityTextAlign = TextAnchor.MiddleCenter;
                row.Add(age);
                var right = AgeBarHalf(row, new Color(.46f, .72f, .92f), false);
                var other = XUi.Text("", XUi.Caption);
                other.style.width = 50;
                other.style.unityTextAlign = TextAnchor.MiddleRight;
                other.tooltip = UiText.ResidentNonBinary;
                row.Add(other);
                ages.Add(row);
                _residentAgeRows[i] = (left.Bar, right.Bar, left.Count, right.Count, other);
            }
            for (int i = 0; i < _residentGenders.Length; i++)
                _residentGenders[i] = PanelKit.ValueRow(ages, UiText.ResidentGenderNames[i]);
            body.Add(ages);

            var flows = PanelKit.Box("x-card", "x-stats__facts");
            PanelKit.Section(flows, UiText.ResidentFlow);
            _residentToday = PanelKit.Line(flows, "", XUi.Body);
            _residentYesterday = PanelKit.Line(flows, "", XUi.Body);
            for (int i = 0; i < _residentFlowHistory.Length; i++)
                _residentFlowHistory[i] = PanelKit.Line(flows, "", XUi.Secondary);
            body.Add(flows);

            var education = PanelKit.Box("x-card", "x-stats__facts");
            PanelKit.Section(education, UiText.ResidentEducation);
            for (int i = 0; i < _residentCredentials.Length; i++)
                _residentCredentials[i] = PanelKit.ValueRow(education, UiText.ResidentCredentialNames[i]);
            _residentUnknownEducation = PanelKit.ValueRow(education, UiText.ResidentUnknown);
            PanelKit.Section(education, UiText.ResidentLocalSeats);
            for (int i = 0; i < _residentSeats.Length; i++)
                _residentSeats[i] = PanelKit.ValueRow(education, UiText.ResidentCredentialNames[i + 1]);
            _residentSeatsFree = PanelKit.ValueRow(education, UiText.ResidentEmptySeats);
            body.Add(education);

            var work = PanelKit.Box("x-card", "x-stats__facts");
            PanelKit.Section(work, UiText.ResidentIndustries);
            for (int i = 0; i < _residentIndustries.Length; i++)
                _residentIndustries[i] = PanelKit.ValueRow(work, UiText.ResidentIndustryNames[i]);
            PanelKit.Section(work, UiText.ResidentLocalJobs);
            _residentJobsUsed = PanelKit.ValueRow(work, UiText.ResidentWorkStatus[(int)CitizenEmploymentV2.Employed]);
            _residentJobsFree = PanelKit.ValueRow(work, UiText.ResidentEmptyJobs);
            body.Add(work);
        }

        private static (VisualElement Bar, Label Count) AgeBarHalf(VisualElement parent, Color color, bool female)
        {
            var half = new VisualElement();
            half.style.flexDirection = female ? FlexDirection.Row : FlexDirection.RowReverse;
            half.style.flexGrow = 1;
            half.style.flexBasis = 0;
            half.style.alignItems = Align.Center;
            parent.Add(half);
            var count = XUi.Text("", XUi.Caption);
            count.style.minWidth = 43;
            count.style.unityTextAlign = female ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
            count.tooltip = UiText.ResidentGenderNames[female ? 0 : 1];
            half.Add(count);
            var track = new VisualElement();
            track.style.flexGrow = 1;
            track.style.alignItems = female ? Align.FlexEnd : Align.FlexStart;
            half.Add(track);
            var bar = new VisualElement();
            bar.style.backgroundColor = color;
            bar.style.height = 8;
            track.Add(bar);
            return (bar, count);
        }

        private void RefreshResidentStatistics(CityEconomyV2 economy)
        {
            if (_residentStatisticsWorld != _worldV2)
            {
                _residentStatisticsWorld = _worldV2;
                _residentDistrict = default;
            }
            if (_worldV2.City.Districts.TryGetSummary(_residentDistrict, out var district)) _residentDistrictButton.text = district.Name;
            else
            {
                _residentDistrict = default;
                _residentDistrictButton.text = UiText.ResidentAllDistricts;
            }
            var stats = economy.ResidentStatistics;
            var summary = stats.Read(_residentDistrict);
            _residentPopulation.text = HudFormat.Count(summary.Population);
            PanelKit.Show(_residentDisplaced.parent, !_residentDistrict.IsValid);
            _residentDisplaced.text = HudFormat.Count(summary.Displaced);
            int peak = 1;
            for (int i = 0; i < _residentAgeRows.Length; i++)
            {
                peak = Math.Max(peak, summary.AgeCount(UiText.ResidentAgeOrder[i], ResidentGender.Female));
                peak = Math.Max(peak, summary.AgeCount(UiText.ResidentAgeOrder[i], ResidentGender.Male));
            }
            for (int i = 0; i < _residentAgeRows.Length; i++)
            {
                var row = _residentAgeRows[i];
                int female = summary.AgeCount(UiText.ResidentAgeOrder[i], ResidentGender.Female);
                int male = summary.AgeCount(UiText.ResidentAgeOrder[i], ResidentGender.Male);
                row.Female.style.width = Length.Percent(100f * female / peak);
                row.Male.style.width = Length.Percent(100f * male / peak);
                row.FemaleCount.text = HudFormat.Count(female);
                row.MaleCount.text = HudFormat.Count(male);
                row.Other.text = HudFormat.Count(summary.AgeCount(UiText.ResidentAgeOrder[i], ResidentGender.NonBinary));
            }
            for (int i = 0; i < _residentGenders.Length; i++)
                _residentGenders[i].text = HudFormat.Count(summary.GenderCount((ResidentGender)i));
            for (int i = 0; i < _residentCredentials.Length; i++)
            {
                var credential = i == 0 ? EducationCredentialV2.None : CitizenAssignmentRulesV2.Credential(UiText.SchoolOrder[i - 1]);
                _residentCredentials[i].text = HudFormat.Count(summary.EducationCount(credential));
            }
            _residentUnknownEducation.text = HudFormat.Count(summary.UnknownEducation);
            for (int i = 0; i < _residentIndustries.Length; i++)
                _residentIndustries[i].text = HudFormat.Count(summary.IndustryCount((JobIndustryV2)i));
            int vacantSeats = 0;
            for (int i = 0; i < _residentSeats.Length; i++)
            {
                var seats = summary.SchoolSeats(UiText.SchoolOrder[i]);
                _residentSeats[i].text = ResidentCapacityText(seats.Used, seats.Capacity);
                vacantSeats += Math.Max(0, seats.Capacity - seats.Used);
            }
            _residentSeatsFree.text = HudFormat.Count(vacantSeats);
            _residentJobsUsed.text = ResidentCapacityText(summary.EmployedAtSites, summary.JobCapacity);
            _residentJobsFree.text = HudFormat.Count(Math.Max(0, summary.JobCapacity - summary.EmployedAtSites));
            RefreshResidentTrend(economy, stats);
        }

        private void RefreshResidentTrend(CityEconomyV2 economy, ResidentStatisticsV2 stats)
        {
            stats.CopyHistory(_residentDistrict, _residentTrend);
            long yesterday = GameClock.DayAt(economy.TickCount) - 1;
            var last = _residentTrend.Count > 0 ? _residentTrend[_residentTrend.Count - 1] : default;
            var today = stats.Today(_residentDistrict);
            _residentToday.text = $"{UiText.ResidentToday} · {UiText.ResidentFlowCounts(in today)}";
            _residentYesterday.text = last.Day == yesterday && yesterday > 0 ?
                $"{UiText.ResidentYesterday} · {UiText.ResidentFlowCounts(in last)}" : $"{UiText.ResidentYesterday} · {UiText.StatsMissing}";
            int index = _residentTrend.Count - (last.Day == yesterday ? 2 : 1);
            foreach (var label in _residentFlowHistory)
            {
                PanelKit.Show(label, index >= 0);
                if (index < 0) continue;
                var sample = _residentTrend[index--];
                label.text = $"{UiText.StatsDay(sample.Day)} · {UiText.ResidentFlowCounts(in sample)}";
            }
            var (chart, info) = _statisticsBars[DailyHistoryV2.MetricPopulation];
            var trend = economy.DailyHistory;
            if (_residentDistrict.IsValid || _residentTrend.Count > 0)
            {
                _districtPopulationTrend.Clear();
                if (!_residentDistrict.IsValid && _residentTrend.Count > 0)
                    for (int i = 0; i < trend.Count; i++)
                        if (trend[i].Day < _residentTrend[0].Day) _districtPopulationTrend.Record(trend[i]);
                foreach (var sample in _residentTrend)
                    _districtPopulationTrend.Record(new DailyHistorySampleV2 { Day = sample.Day, Population = sample.Population });
                trend = _districtPopulationTrend;
            }
            chart.Refresh(trend);
            trend.GetMinMaxLatest(DailyHistoryV2.MetricPopulation, out int min, out int max, out _);
            info.text = trend.Count == 0 ? UiText.StatsNoHistory :
                UiText.StatsHistoryRange(trend[0].Day, trend.Latest.Day, min, max, DailyHistoryV2.MetricPopulation);
        }

        private static string ResidentCapacityText(int used, int capacity) => $"{HudFormat.Count(used)} / {HudFormat.Count(capacity)}";

        private bool TryFollowedResident(out ResidentViewV2 resident, out ResidentTripV2 trip)
        {
            resident = default;
            trip = default;
            return _followKind == FollowKind.Citizen && _worldV2 != null && _followFleetRevision == _worldV2.FleetRevision &&
                _worldV2.TryResidentTrip(_followTarget, out trip) && _worldV2.City.Economy.Residents.TryGetResident(trip.ResidentId, out resident);
        }

        private void OpenFollowedResident()
        {
            if (TryFollowedResident(out var resident, out var trip))
                OpenResidentProfile(resident.Id, trip);
        }

        private void ActivateFollowTarget()
        {
            if (TryFollowedResident(out _, out _)) OpenFollowedResident();
            else ToggleFollowPerspective();
        }

        private void OpenBuildingResidents(EntityId building, int page = 0)
        {
            var world = _worldV2;
            var city = world.City;
            if (!city.Buildings.TryGet(building, out var site)) return;
            var list = OpenDemolitionPickerV2(UiText.InspectorBuildingName(site));
            var economy = city.Economy;
            if (economy.Assignments.TryGetCapacity(building, out int jobs, out _, out int seats))
            {
                if (jobs > 0) PanelKit.ValueRow(list, UiText.ResidentLocalJobs).text =
                    ResidentCapacityText(economy.Assignments.StaffedJobs(building), jobs);
                if (seats > 0) PanelKit.ValueRow(list, UiText.ResidentLocalSeats).text =
                    ResidentCapacityText(economy.Assignments.Enrollment(building), seats);
            }
            economy.ResidentStatistics.CopyBuildingResidents(building, _residentPickerIds);
            if (_residentPickerIds.Count == 0) PanelKit.Line(list, UiText.ResidentNoProfiles, XUi.Secondary);
            int start = Math.Min(page, Math.Max(0, (_residentPickerIds.Count - 1) / ResidentPickerPageSize)) * ResidentPickerPageSize;
            for (int i = start; i < Math.Min(start + ResidentPickerPageSize, _residentPickerIds.Count); i++)
            {
                long id = _residentPickerIds[i];
                if (economy.Residents.TryGetResident(id, out var person))
                    AddPickerOption(list, $"{person.Name} · {UiText.ResidentAge} {person.Age}", () =>
                    {
                        if (_worldV2 == world) OpenResidentProfile(id, default, () => OpenBuildingResidents(building, start / ResidentPickerPageSize));
                    });
            }
            if (start > 0) AddPickerOption(list, UiText.ResidentPreviousPage, () => OpenBuildingResidents(building, start / ResidentPickerPageSize - 1));
            if (start + ResidentPickerPageSize < _residentPickerIds.Count)
                AddPickerOption(list, UiText.ResidentNextPage, () => OpenBuildingResidents(building, start / ResidentPickerPageSize + 1));
        }

        private void OpenResidentProfile(long id, ResidentTripV2 trip = default, Action back = null)
        {
            var economy = _worldV2.City.Economy;
            if (!economy.Residents.TryGetResident(id, out var person)) return;
            var list = OpenDemolitionPickerV2(person.Name);
            if (back != null) AddPickerOption(list, UiText.StatsBack, back);
            PanelKit.Line(list, $"#{person.Id} · {UiText.ResidentAge} {person.Age} · {UiText.ResidentGenderNames[(int)person.Gender]}", XUi.Body);
            PanelKit.Line(list, $"{UiText.ResidentHealthNames[(int)person.Health]} · {UiText.Happiness} {person.Happiness}%", XUi.Body);
            AddResidentSiteLink(list, UiText.ResidentHome, person.Home);
            if (economy.Assignments.TryGetResident(id, out var assignment))
            {
                PanelKit.Line(list, UiText.ResidentCredentialNames[CitizenAssignmentRulesV2.Grade(assignment.Credential)], XUi.Body);
                if (assignment.EnrolledTier.HasValue)
                    PanelKit.Line(list, $"{UiText.ResidentSchool} · {UiText.SchoolLevelName(assignment.EnrolledTier.Value)}", XUi.Body);
                PanelKit.Line(list, UiText.ResidentWorkStatus[(int)assignment.Employment], XUi.Body);
                if (assignment.Occupation != CitizenOccupationV2.None)
                    PanelKit.Line(list, $"{UiText.ResidentJob} · {UiText.ResidentOccupationNames[(int)assignment.Occupation]} · " +
                        $"{assignment.WorkStartHour:00}:00–{assignment.WorkEndHour:00}:00", XUi.Body);
                AddResidentSiteLink(list, UiText.ResidentSchool, assignment.School);
                AddResidentSiteLink(list, UiText.ResidentWorkplace, assignment.Workplace);
            }
            if (trip.ResidentId == id)
            {
                string purpose = trip.ReturningHome ? UiText.ResidentReturnHome : UiText.ResidentTripPurposes[(int)trip.Purpose];
                PanelKit.Line(list, $"{purpose} · {trip.Hour:00}:00", XUi.Body);
                AddResidentSiteLink(list, UiText.ResidentDestination, trip.Destination);
            }
            AddPickerOption(list, $"{UiText.ResidentHousehold} #{person.HouseholdId}", () => OpenResidentHousehold(person.HouseholdId, id, trip));
        }

        private void OpenResidentHousehold(long household, long from, ResidentTripV2 trip)
        {
            var economy = _worldV2.City.Economy;
            if (!economy.Residents.TryGetHousehold(household, out var family)) return;
            var list = OpenDemolitionPickerV2($"{UiText.ResidentHousehold} #{family.Id}");
            AddPickerOption(list, UiText.StatsBack, () => OpenResidentProfile(from, trip));
            PanelKit.ValueRow(list, UiText.ResidentDailyIncome).text = HudFormat.Money(family.Income);
            AddResidentSiteLink(list, UiText.ResidentHome, family.Home);
            economy.Residents.CopyHouseholdMembers(household, _residentPickerIds);
            foreach (long id in _residentPickerIds)
                if (economy.Residents.TryGetResident(id, out var person))
                    AddPickerOption(list, $"{person.Name} · {UiText.ResidentAge} {person.Age}",
                        () => OpenResidentProfile(id, id == from ? trip : default, () => OpenResidentHousehold(household, from, trip)));
        }

        private void AddResidentSiteLink(VisualElement list, string label, EntityId id)
        {
            if (_worldV2.City.Buildings.TryGet(id, out var site))
                AddPickerOption(list, $"{label} · {UiText.InspectorBuildingName(site)}", () =>
                {
                    if (!_worldV2.City.Buildings.TryGet(id, out _)) return;
                    ClearFollow();
                    CloseDemolitionPickerV2();
                    _inspectDistrictV2 = default;
                    _inspectBusStopV2 = default;
                    SelectedTargetV2 = (id, default, default, default);
                    FocusEntityV2();
                    RefreshInspectorV2();
                });
            else if (label == UiText.ResidentHome)
                PanelKit.Line(list, UiText.ResidentMissingHome, XUi.Secondary);
            else if (label == UiText.ResidentDestination)
                PanelKit.Line(list, $"{label} · {UiText.ResidentUnknown}", XUi.Secondary);
        }
    }
}
