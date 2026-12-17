using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace XCity.V2.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class ResidentStatisticsAndTripsTests
    {
        [Fact]
        public void DistrictFiltersResidentHomeAndLocalCapacityAndSavesRecordedFlows()
        {
            var city = new CitizenAssignmentsTests.Fixture();
            var school = city.AddBuilding(city.Road, BuildingModel.PrimarySchool, 150);
            var market = city.AddBuilding(city.Road, BuildingModel.Market, 170);
            city.People.AddResidents(city.Home, new AgeGroups(100, 50, 2));
            city.Refresh();
            var districts = new DistrictManagerV2(512);
            var housing = districts.CreateDistrict("Nhà", 0, new[] { new Vec2(80, 125), new Vec2(125, 125), new Vec2(125, 150), new Vec2(80, 150) });
            var services = districts.CreateDistrict("Dịch vụ", 1, new[] { new Vec2(130, 125), new Vec2(250, 125), new Vec2(250, 150), new Vec2(130, 150) });
            Assert.True(housing.IsValid && services.IsValid);
            var stats = new ResidentStatisticsV2(city.People, city.Assignments, city.Buildings, districts);
            Assert.Equal(city.People.Count, stats.Read(housing).Population);
            Assert.Equal(0, stats.Read(services).Population);
            var all = stats.Read();
            int pyramidTotal = 0;
            foreach (ResidentAgeGroup age in Enum.GetValues(typeof(ResidentAgeGroup)))
                foreach (ResidentGender gender in Enum.GetValues(typeof(ResidentGender)))
                    pyramidTotal += all.AgeCount(age, gender);
            Assert.Equal(city.People.Count, pyramidTotal);
            Assert.Equal(4, all.IndustryCount(JobIndustryV2.Commerce));
            Assert.Equal(0, stats.Read(housing).JobCapacity);
            Assert.Equal(all.JobCapacity, stats.Read(services).JobCapacity);
            var seats = stats.Read(services).SchoolSeats(EducationTierV2.Primary);
            Assert.Equal(city.Assignments.Enrollment(school), seats.Used);
            Assert.True(seats.Capacity >= seats.Used);
            var people = new List<long>();
            stats.CopyBuildingResidents(market, people);
            Assert.Equal(city.Assignments.StaffedJobs(market), people.Count);

            stats.Record(housing, births: 2, deaths: 1, arrivals: 3, departures: 4);
            stats.Record(default, departures: 1);
            var buildings = new List<EntityId>();
            city.Buildings.CopyIds(buildings);
            stats.FinishDay(1, buildings);
            stats.Record(services, arrivals: 1);
            var options = new JsonSerializerOptions { IncludeFields = true };
            var saved = JsonSerializer.Deserialize<ResidentTrendSampleV2[]>(JsonSerializer.Serialize(stats.CaptureHistory(), options), options);
            var restored = new ResidentStatisticsV2(city.People, city.Assignments, city.Buildings, districts);
            restored.Restore(saved, stats.CaptureToday(), 2);
            var history = new List<ResidentTrendSampleV2>();
            restored.CopyHistory(housing, history);
            var sample = Assert.Single(history);
            Assert.Equal((1L, city.People.Count, 2, 1, 3, 4),
                (sample.Day, sample.Population, sample.Births, sample.Deaths, sample.Arrivals, sample.Departures));
            restored.CopyHistory(default, history);
            Assert.Equal(5, Assert.Single(history).Departures);
            Assert.Equal(1, restored.Today(services).Arrivals);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int day = 2; day <= 40; day++) restored.FinishDay(day, buildings);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
            restored.CopyHistory(housing, history);
            Assert.Equal(DailyHistoryV2.Capacity, history.Count);
            Assert.Equal((11L, 40L), (history[0].Day, history[history.Count - 1].Day));
            var longHistory = restored.CaptureHistory();
            restored.Restore(longHistory, restored.CaptureToday(), 41);
            Assert.Equal(longHistory, restored.CaptureHistory());
        }

        [Fact]
        public void RecordedDeathsRollOverAndSurviveTheFullCitySnapshot()
        {
            var fixture = new CitizenAssignmentsTests.Fixture();
            fixture.Buildings.GetSimulationRef(fixture.Home).ResidentCount = 12;
            var economy = new CityEconomyV2(fixture.Buildings);
            var input = CitySnapshotV2.Capture(economy, MapSpec.Classic);
            input.TickCount = GameClock.FirstMidnightTick - 1;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(input, out var beforeMidnight));
            Assert.Equal(12, beforeMidnight.Economy.Residents.Count);
            ref var home = ref beforeMidnight.Buildings.GetSimulationRef(fixture.Home);
            home.SevereIllnessCount = 1;
            Assert.Equal(1, beforeMidnight.Economy.RecordIncidentDeaths(ref home));
            Assert.Equal(1, beforeMidnight.Economy.ResidentStatistics.Today().Deaths);
            beforeMidnight.Economy.StepTick(simulateIncidents: false);

            var saved = CitySnapshotV2.Capture(beforeMidnight);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var restored));
            var history = new List<ResidentTrendSampleV2>();
            restored.Economy.ResidentStatistics.CopyHistory(default, history);
            var yesterday = Assert.Single(history);
            Assert.Equal((1L, 11, 1), (yesterday.Day, yesterday.Population, yesterday.Deaths));
            Assert.Equal(restored.Economy.TodayDeaths, restored.Economy.ResidentStatistics.Today().Deaths);
        }

        [Fact]
        public void DemandGroupsKeepCountsAndUseRealSchoolsShiftsAndNearbyErrands()
        {
            var city = new CitizenAssignmentsTests.Fixture();
            var school = city.AddBuilding(city.Road, BuildingModel.PrimarySchool, 140);
            city.AddBuilding(city.Road, BuildingModel.Factory, 167);
            var market = city.AddBuilding(city.Road, BuildingModel.Market, 180);
            var park = city.AddBuilding(city.Road, BuildingModel.SmallPark, 205);
            var clinic = city.AddBuilding(city.Road, BuildingModel.Clinic, 230);
            city.People.AddResidents(city.Home, new AgeGroups(120, 100, 2));
            city.People.Births(city.Home, 10, 0);
            city.Refresh();
            var trips = new ResidentTripsV2(city.People, city.Assignments, city.Buildings);
            trips.Rebuild(city.People.Day);
            var first = Groups(trips).ToArray();
            var enrolment = first.Where(g => g.Sample.Purpose == ResidentTripPurposeV2.School && g.Sample.Destination == school).ToArray();
            Assert.Equal(city.Assignments.Enrollment(school), enrolment.Sum(g => g.Count));
            Assert.All(enrolment, g => Assert.Equal(7, g.Sample.Hour));
            Assert.Contains(first, g => !g.Sample.ReturningHome && g.Sample.Purpose == ResidentTripPurposeV2.Work && g.Sample.Hour == 21);
            Assert.Contains(first, g => g.Sample.Purpose == ResidentTripPurposeV2.Shopping && g.Sample.Destination == market);
            Assert.Contains(first, g => g.Sample.Purpose == ResidentTripPurposeV2.Leisure && g.Sample.Destination == park);
            Assert.DoesNotContain(first, g => g.Sample.Destination == clinic);
            foreach (var group in first)
            {
                Assert.True(city.People.TryGetResident(group.Sample.ResidentId, out var person));
                Assert.False(ResidentTripsV2.IsInfant(person, city.People.Day, city.People.DaysPerYear));
                var assignment = city.Assignment(person.Id);
                Assert.InRange(ResidentTripsV2.Appearance(person, assignment), (byte)0, (byte)38);
            }
            trips.Rebuild(city.People.Day);
            Assert.Equal(first.Select(g => (g.Sample.ResidentId, g.Sample.Destination, g.Count)),
                Groups(trips).Select(g => (g.Sample.ResidentId, g.Sample.Destination, g.Count)));
            city.People.SetPatients(city.Home, 14, 0);
            trips.Rebuild(city.People.Day);
            Assert.Contains(Groups(trips), g => g.Sample.Purpose == ResidentTripPurposeV2.Health && g.Sample.Destination == clinic);
        }

        private static IEnumerable<ResidentTripsV2.TripGroup> Groups(ResidentTripsV2 trips)
        {
            for (int hour = 0; hour < 24; hour++)
                for (int i = 0; i < trips.GroupCount(hour); i++)
                    yield return trips.GetGroup(hour, i);
        }
    }
}
