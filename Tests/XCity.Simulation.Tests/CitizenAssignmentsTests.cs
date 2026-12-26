using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace XCity.V2.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class CitizenAssignmentsTests
    {
        [Fact]
        public void AssignmentInputsMatchFullResidentViewsAfterEnrollmentAndHiring()
        {
            var city = new Fixture(8 * 30, 25 * 30, 70 * 30);
            city.AddBuilding(city.Road, BuildingModel.PrimarySchool, 130);
            city.AddBuilding(city.Road, BuildingModel.Market, 160);
            city.Refresh();
            var rows = new List<CitizenAssignmentsV2.Resident>();
            city.People.CopyAssignmentResidents(rows);
            Assert.Equal(city.People.Count, rows.Count);
            Assert.Contains(rows, r => r.School.IsValid);
            Assert.Contains(rows, r => r.Workplace.IsValid);
            foreach (var r in rows)
            {
                Assert.True(city.People.TryGetResident(r.Id, out var view));
                Assert.Equal((view.HouseholdId, view.Home, view.Age, view.School, view.Workplace),
                    (r.HouseholdId, r.Home, r.Age, r.School, r.Workplace));
                Assert.False(r.AssignmentChanged);
            }
        }

        [Fact]
        public void RetainedSchoolUsesCurrentHomeGateAndRoadConnectivity()
        {
            var city = new Fixture(8 * 30);
            var other = city.AddRoad(170, out var junction);
            var school = city.AddBuilding(city.Road, BuildingModel.PrimarySchool, 145);
            city.Refresh();
            city.Refresh();
            Assert.Equal(school, city.Assignment(1).School);
            city.Buildings.GetSimulationRef(city.Home).Access.EdgeId = other;
            city.Refresh();
            Assert.False(city.Assignment(1).School.IsValid);
            city.Connect(city.Start, junction);
            city.Refresh();
            Assert.Equal(school, city.Assignment(1).School);
            city.Refresh();
            city.Buildings.GetSimulationRef(city.Home).Access.RoadPoint = new Vec3(5000, 0, 170);
            city.Refresh();
            Assert.False(city.Assignment(1).School.IsValid);
        }

        [Fact]
        public void CapacityAndRoadAccessLimitBothAssignmentsUntilAConnectionOpens()
        {
            var city = new Fixture();
            var otherRoad = city.AddRoad(150, out var otherStart);
            var school = city.AddBuilding(city.Road, BuildingModel.PrimarySchool, 130);
            var otherSchool = city.AddBuilding(otherRoad, BuildingModel.PrimarySchool, 130);
            var market = city.AddBuilding(city.Road, BuildingModel.Market, 160);
            var otherMarket = city.AddBuilding(otherRoad, BuildingModel.Market, 160);
            city.Buildings.SetServiceEfficiencyPercent(BudgetService.Education, 5);
            city.Refresh(false);
            city.People.AddResidents(city.Home, new AgeGroups(160, 50, 3));

            city.Refresh(false);
            Assert.Equal(18, city.Assignments.Enrollment(school));
            Assert.Equal(0, city.Assignments.Enrollment(otherSchool));
            Assert.True(city.Assignments.TryGetCapacity(school, out int jobs, out var tier, out int seats));
            Assert.Equal((28, EducationTierV2.Primary, 18), (jobs, tier, seats));
            Assert.Equal(4, city.Assignments.StaffedJobs(market));
            Assert.Equal(0, city.Assignments.StaffedJobs(otherMarket));
            Assert.Equal(50, city.Assignments.LaborForce);
            Assert.Equal(70, city.Assignments.UnemploymentPercent);

            city.Connect(city.Start, otherStart);
            city.Refresh(false);
            Assert.Equal(18, city.Assignments.Enrollment(school));
            Assert.True(city.Assignments.Enrollment(otherSchool) > 0);
            Assert.Equal(4, city.Assignments.StaffedJobs(market));
            Assert.Equal(4, city.Assignments.StaffedJobs(otherMarket));
        }

        [Fact]
        public void ClosureAndDemolitionReleasePositionsAndIncome()
        {
            var city = new Fixture();
            var school = city.AddBuilding(city.Road, BuildingModel.University, 130);
            var market = city.AddBuilding(city.Road, BuildingModel.Market, 120);
            city.People.AddResidents(city.Home, new AgeGroups(0, 60, 2));
            city.Refresh();
            var student = city.Residents().First(person => city.Assignment(person.Id).PartTime && person.Workplace == market);
            var first = city.Assignment(student.Id);
            Assert.Equal(school, first.School);
            Assert.Equal(EducationTierV2.University, first.EnrolledTier);
            Assert.Equal(EducationCredentialV2.None, first.Credential);
            Assert.Equal(JobShiftV2.Evening, first.Shift);
            Assert.Equal(market, first.Workplace);
            Assert.True(city.People.TryGetHousehold(student.HouseholdId, out var household));
            city.People.CopyHouseholdMembers(household.Id, city.Ids);
            Assert.Equal(city.Ids.Sum(id => city.Assignment(id).DailyWage), household.Income);
            city.Refresh();
            Assert.Equal(first, city.Assignment(student.Id));

            city.Buildings.GetSimulationRef(school).Powered = false;
            city.Refresh(false);
            Assert.Equal(0, city.Assignments.Enrollment(school));
            Assert.False(city.Assignment(student.Id).School.IsValid);
            Assert.False(city.Assignment(student.Id).PartTime);

            city.Buildings.GetSimulationRef(school).Powered = true;
            city.Refresh(false);
            Assert.True(city.Assignments.Enrollment(school) > 0);
            Assert.True(city.Buildings.RemoveBuilding(school));
            city.Refresh(false);
            Assert.Equal(0, city.Assignments.Enrollment(school));
            Assert.False(city.Assignments.TryGetCapacity(school, out _, out _, out _));

            city.Buildings.GetSimulationRef(market).Watered = false;
            city.Refresh(false);
            Assert.Equal(0, city.Assignments.StaffedJobs(market));
            city.Buildings.GetSimulationRef(market).Watered = true;
            city.Refresh(false);
            Assert.True(city.Assignments.StaffedJobs(market) > 0);
            Assert.True(city.Buildings.RemoveBuilding(market));
            city.Refresh(false);
            Assert.Equal(100, city.Assignments.UnemploymentPercent);
            Assert.Equal(CitizenEmploymentV2.SeekingWork, city.Assignment(student.Id).Employment);
            Assert.True(city.People.TryGetHousehold(student.HouseholdId, out household));
            Assert.Equal(0, household.Income);
            Assert.Equal(100, city.Assignments.HousingPressure(household.Id));
        }

        [Fact]
        public void LargeCampusAndFactoryClosuresReconcilePublishedCapacityAndAssignments()
        {
            var city = new Fixture();
            var campus = city.AddBuilding(city.Road, BuildingModel.ModernUniversity, 130);
            var factory = city.AddBuilding(city.Road, BuildingModel.VnIndustrialComplex, 185);
            city.People.AddResidents(city.Home, new AgeGroups(500, 8_000, 500));
            city.Refresh();

            Assert.True(city.Assignments.TryGetCapacity(campus, out int campusJobs, out var tier, out int seats));
            Assert.True(city.Assignments.TryGetCapacity(factory, out int factoryJobs, out _, out _));
            Assert.Equal(EducationTierV2.University, tier);
            Assert.True(seats >= 1_000);
            Assert.Equal(520, factoryJobs);
            var residents = city.Residents().ToArray();
            int enrolled = residents.Count(person => person.School == campus);
            int staffed = residents.Count(person => person.Workplace == factory);
            Assert.InRange(enrolled, 200, seats);
            Assert.InRange(staffed, 100, factoryJobs);
            Assert.Equal(enrolled, city.Assignments.Enrollment(campus));
            Assert.Equal(enrolled, city.Assignments.Enrollment(tier));
            Assert.Equal(seats, city.Assignments.SchoolSeats(tier));
            Assert.Equal(staffed, city.Assignments.StaffedJobs(factory));
            Assert.Equal(campusJobs + factoryJobs, city.Assignments.JobCapacityTotal);
            Assert.Equal(residents.Count(person => person.Workplace.IsValid), city.Assignments.Employed);

            city.Buildings.GetSimulationRef(campus).Powered = false;
            city.Refresh(false);
            Assert.Equal(0, city.Assignments.Enrollment(tier));
            Assert.Equal(0, city.Assignments.SchoolSeats(tier));
            Assert.Equal(factoryJobs, city.Assignments.JobCapacityTotal);
            Assert.All(city.Residents(), person => Assert.False(person.School.IsValid));

            Assert.True(city.Buildings.RemoveBuilding(factory));
            city.Refresh(false);
            Assert.Equal(0, city.Assignments.JobCapacityTotal);
            Assert.Equal(0, city.Assignments.Employed);
            Assert.All(city.Residents(), person => Assert.False(person.Workplace.IsValid));
            Assert.Equal(residents.Length, city.People.HousedCount);
        }

        [Fact]
        public void AgeChangesAwardCredentialSeparatelyFromEnrollmentAndReleaseRetirees()
        {
            var city = new Fixture();
            var primary = city.AddBuilding(city.Road, BuildingModel.PrimarySchool, 130);
            var middleSchool = city.AddBuilding(city.Road, BuildingModel.MiddleSchool, 155);
            var market = city.AddBuilding(city.Road, BuildingModel.Market, 185);
            city.People.AddResidents(city.Home, new AgeGroups(150, 40, 0));
            city.Refresh();
            var pupil = city.Residents().First(person => person.Age <= 10 && city.Assignment(person.Id).School == primary);
            var worker = city.Residents().First(person => city.Assignment(person.Id).Workplace == market);
            city.People.StepAges(pupil.BirthDay + 12L * city.People.DaysPerYear, int.MaxValue);
            city.Refresh(false);
            var assignment = city.Assignment(pupil.Id);
            Assert.Equal(middleSchool, assignment.School);
            Assert.Equal(EducationTierV2.MiddleSchool, assignment.EnrolledTier);
            Assert.Equal(EducationCredentialV2.Primary, assignment.Credential);
            city.People.StepAges(worker.BirthDay + 65L * city.People.DaysPerYear, int.MaxValue);
            city.Refresh(false);
            Assert.False(city.Assignment(worker.Id).Workplace.IsValid);
            Assert.Equal(CitizenEmploymentV2.Retired, city.Assignment(worker.Id).Employment);
        }

        [Fact]
        public void SavedSlotsAndSchoolProgressSurviveReload()
        {
            var city = new Fixture();
            city.AddBuilding(city.Road, BuildingModel.PrimarySchool, 130);
            city.AddBuilding(city.Road, BuildingModel.Factory, 155);
            city.People.AddResidents(city.Home, new AgeGroups(50, 40, 0));
            city.Refresh();
            city.People.StepAges(city.People.Day + 1, int.MaxValue);
            city.Refresh(false);
            var expected = city.Residents().ToDictionary(person => person.Id, person => city.Assignment(person.Id));
            var saved = city.Assignments.Capture();
            Assert.Contains(saved, state => state.StudyDays == 1);
            Assert.Contains(saved, state => state.WorkDays == 1);
            Assert.Contains(expected.Values, assignment => assignment.Shift == JobShiftV2.Night);

            var options = new JsonSerializerOptions { IncludeFields = true };
            saved = JsonSerializer.Deserialize<SavedResidentAssignmentV2[]>(JsonSerializer.Serialize(saved, options), options);
            var restored = city.CreateAssignments();
            restored.Restore(saved);
            var buildings = new List<EntityId>();
            city.Buildings.CopyIds(buildings);
            restored.Refresh(buildings, true);
            Assert.Equal(saved, restored.Capture());
            foreach (var pair in expected)
            {
                Assert.True(restored.TryGetResident(pair.Key, out var assignment));
                Assert.Equal(pair.Value, assignment);
            }
        }

        [Theory]
        [InlineData(29, EducationCredentialV2.None)]
        [InlineData(30, EducationCredentialV2.University)]
        public void DemoGraduationCountsOnlyDaysWithASeatBeforeAge25(int days, EducationCredentialV2 expected)
        {
            // At 5% capacity the 80 older students occupy every seat until they turn 25.
            var ages = Enumerable.Repeat(750 + days, 80).Append(750).ToArray();
            var city = new Fixture(ages);
            city.AddBuilding(city.Road, BuildingModel.University, 130);
            city.Buildings.SetServiceEfficiencyPercent(BudgetService.Education, 5);
            city.Assignments.ReplayDemoHistory();

            Assert.Equal(80, city.Assignments.SchoolSeats(EducationTierV2.University));
            Assert.Equal(expected, city.Assignment(81).Credential);
            Assert.False(city.Assignment(81).School.IsValid);
            Assert.Equal(80 + (days == 30 ? 1 : 0), city.Assignments.UniversityGraduates);
        }

        [Fact]
        public void DemoHistoryCrossesDayZeroWithoutPrematureGraduationOrWorkBeforeBirth()
        {
            var city = new Fixture(570, 541, 0);
            var campus = city.AddBuilding(city.Road, BuildingModel.University, 130);
            city.Assignments.ReplayDemoHistory();

            Assert.Equal(1, city.People.Day);
            var states = city.Assignments.Capture().ToDictionary(s => s.ResidentId);
            Assert.Equal(30, states[1].StudyDays);
            Assert.Equal(EducationCredentialV2.None, city.Assignment(1).Credential);
            Assert.Equal(campus, city.Assignment(1).School);
            Assert.Equal(1, states[2].StudyDays);
            Assert.Equal(1, states[2].WorkDays);
            Assert.True(city.Assignment(2).PartTime);
            Assert.False(states.ContainsKey(3));
            Assert.Equal(CitizenEmploymentV2.Underage, city.Assignment(3).Employment);
            Assert.False(city.Assignment(3).School.IsValid);
        }

        [Fact]
        public void DemoExperienceRequiresWorkAndRetirementReleasesTheJob()
        {
            var city = new Fixture(569, 570, 1950);
            city.AddBuilding(city.Road, BuildingModel.Factory, 150);
            city.AddBuilding(city.AddRoad(170, out _), BuildingModel.University, 140);
            city.Assignments.ReplayDemoHistory();

            var states = city.Assignments.Capture().ToDictionary(s => s.ResidentId);
            Assert.True(states.ContainsKey(1));
            Assert.Equal(29, states[1].WorkDays);
            Assert.Equal(30, states[2].WorkDays);
            Assert.Equal(JobSkillV2.Entry, city.Assignment(1).Skill);
            Assert.Equal(JobSkillV2.Skilled, city.Assignment(2).Skill);
            Assert.Equal(JobSkillV2.Entry, states[2].JobGrade);
            Assert.Equal(30, states[3].WorkDays);
            Assert.Equal(CitizenEmploymentV2.Retired, city.Assignment(3).Employment);
            Assert.Equal(2, city.Assignments.Employed);
            Assert.Equal(0, city.Assignments.Enrollment(EducationTierV2.University));
            Assert.Equal(0, city.Assignments.UniversityGraduates);
        }

        [Fact]
        public void DemoHistoryMatchesDailyRefreshFromBirthOnAPositiveCalendar()
        {
            var replay = new Fixture(Enumerable.Repeat(750, 100).ToArray());
            var daily = new Fixture(new int[100]);
            foreach (var city in new[] { replay, daily })
            {
                city.AddBuilding(city.Road, BuildingModel.University, 130);
                city.Buildings.SetServiceEfficiencyPercent(BudgetService.Education, 5);
                city.Refresh();
            }
            replay.Assignments.ReplayDemoHistory();
            for (int day = 2; day <= 751; day++)
            {
                daily.People.StepAges(day, int.MaxValue);
                daily.Refresh();
            }

            Assert.Equal(80, replay.Assignments.UniversityGraduates);
            Assert.Equal(daily.Assignments.Capture(), replay.Assignments.Capture());
            Assert.Equal(daily.People.Capture().Households, replay.People.Capture().Households);
            foreach (var person in daily.Residents())
                Assert.Equal(daily.Assignment(person.Id), replay.Assignment(person.Id));
            replay.Refresh();
            Assert.Equal(daily.Assignments.Capture(), replay.Assignments.Capture());
        }

        [Fact]
        public void StableTicksReuseAssignmentBuffers()
        {
            var city = new Fixture();
            city.AddBuilding(city.Road, BuildingModel.PrimarySchool, 130);
            city.AddBuilding(city.Road, BuildingModel.Factory, 155);
            city.People.AddResidents(city.Home, new AgeGroups(50, 40, 0));
            city.Refresh();
            city.Refresh(false);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int tick = 0; tick < 50; tick++) city.Refresh(tick % 20 == 0);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        [Fact]
        public void MiddleSchoolDoesNotBorrowHighSchoolSeats()
        {
            var city = new Fixture(Enumerable.Repeat(13 * 30, 481).Append(15 * 30).ToArray());
            var high = city.AddBuilding(city.Road, BuildingModel.HighSchool, 130);
            city.Refresh();
            Assert.Equal(1, city.Assignments.Enrollment(high));
            var middle = city.AddBuilding(city.Road, BuildingModel.MiddleSchool, 160);
            city.Refresh();
            Assert.Equal(480, city.Assignments.Enrollment(middle));
            Assert.Equal(1, city.Assignments.Enrollment(high));
            Assert.Single(city.Residents().Where(p => !p.School.IsValid));
        }

        [Fact]
        public void MiddleSchoolGraduatesReleaseEveryPreviousSeat()
        {
            var city = new Fixture(11 * 30);
            var schools = new[] { BuildingModel.PrimarySchool, BuildingModel.MiddleSchool, BuildingModel.HighSchool,
                BuildingModel.University }.Select((model, i) => city.AddBuilding(city.Road, model, 125 + 25 * i)).ToArray();
            int index = 0;
            foreach (int age in new[] { 11, 12, 15, 18 })
            {
                city.People.StepAges(1 + (age - 11) * 30, int.MaxValue);
                city.Refresh();
                Assert.Equal(schools[index++], city.Assignment(1).School);
                Assert.Equal(1, schools.Sum(city.Assignments.Enrollment));
            }
            Assert.Equal(EducationCredentialV2.HighSchool, city.Assignment(1).Credential);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MiddleSchoolReassignsLegacyHighSchoolPupil(bool available)
        {
            var city = new Fixture(13 * 30);
            var high = city.AddBuilding(city.Road, BuildingModel.HighSchool, 130);
            var middle = available ? city.AddBuilding(city.Road, BuildingModel.MiddleSchool, 160) : default;
            Assert.True(city.People.TrySetAssignments(1, high, default));
            var saved = new[] { new SavedResidentAssignmentV2 { ResidentId = 1, StudyTier = 3,
                StudyDays = 30, Credential = EducationCredentialV2.Primary } };
            var ids = new List<EntityId>();
            city.Buildings.CopyIds(ids);
            for (int i = 0; i < 2; i++)
            {
                var assignments = city.CreateAssignments();
                assignments.Restore(saved);
                assignments.Refresh(ids, true);
                Assert.True(assignments.TryGetResident(1, out var pupil));
                Assert.Equal(middle, pupil.School);
                Assert.Equal(0, assignments.Enrollment(high));
                Assert.Equal(EducationCredentialV2.Primary, pupil.Credential);
                saved = assignments.Capture();
            }
        }

        internal sealed class Fixture
        {
            private int _nextBuilding;
            private readonly List<EntityId> _buildings = new List<EntityId>();
            internal readonly List<long> Ids = new List<long>();
            internal readonly ResidentRegistryV2 People = new ResidentRegistryV2(145, daysPerYear: 2);
            internal readonly BuildingManagerV2 Buildings;
            internal readonly CitizenAssignmentsV2 Assignments;
            internal readonly EntityId Start, Road, Home;

            internal Fixture(params int[] agesInDays)
            {
                var terrain = new ContinuousHeightmap(129, 4);
                Buildings = new BuildingManagerV2(new RoadNetworkV2(terrain.WorldSize), terrain, 500000);
                Road = AddRoad(130, out Start);
                Home = AddBuilding(Road, BuildingModel.RowHouse, 100);
                if (agesInDays.Length > 0)
                {
                    var saved = new SavedPopulationV2
                    {
                        Seed = 145, DaysPerYear = 30, NextResidentId = agesInDays.Length + 1,
                        Households = new[] { new SavedHouseholdV2 { Id = 1, Home = new SavedId(Home) } },
                        Residents = agesInDays.Select((age, i) => new SavedResidentV2
                        {
                            Id = i + 1, HouseholdId = 1, SurnameKey = 1, BirthDay = 1 - age,
                            TrackedAgeGroup = ResidentRegistryV2.GroupAtAge(age / 30)
                        }).ToArray()
                    };
                    People = ResidentRegistryV2.Restore(saved, 1, id => id == Home);
                }
                Assignments = CreateAssignments();
            }

            private static int Capacity(in BuildingEntity building, in BuildingFacts facts) => ServiceCatalog.Jobs(facts);

            internal CitizenAssignmentsV2 CreateAssignments() => new CitizenAssignmentsV2(Buildings, People, Capacity, _ => 64);

            internal EntityId AddRoad(float z, out EntityId start)
            {
                var roads = Buildings.Roads;
                start = roads.AddNode(new Vec3(110, 0, z));
                return Connect(start, roads.AddNode(new Vec3(280, 0, z)));
            }

            internal EntityId Connect(EntityId start, EntityId end)
            {
                var roads = Buildings.Roads;
                Assert.True(roads.TryGetNode(start, out var a));
                Assert.True(roads.TryGetNode(end, out var b));
                return roads.AddEdge(start, end, CubicBezier3D.Line(a.Position, b.Position), RoadKind.Street);
            }

            internal EntityId AddBuilding(EntityId edge, BuildingModel model, float x)
            {
                Assert.True(Buildings.Roads.TryGetEdge(edge, out var road));
                var id = new EntityId(_nextBuilding++, 1);
                float z = road.Curve.P0.Z;
                var center = new Vec2(x, z + 8);
                Buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = id, Model = model, Type = BuildingCatalog.Get(model).Type, Width = 4, Depth = 8, Height = 5, Level = 1,
                    Powered = true, Watered = true, Sewered = true, NetworkId = 1, Position = new Vec3(x, 0, center.Z),
                    Footprint = Obb2D.FromAngle(center, 2, 4, 0), Access = new RoadAccessPoint
                    {
                        EdgeId = edge, Distance = Math.Max(0, x - road.Curve.P0.X), RoadPoint = new Vec3(Math.Max(x, road.Curve.P0.X), 0, z), Side = 1
                    }
                });
                return id;
            }

            internal void Refresh(bool populationBatch = true)
            {
                Buildings.CopyIds(_buildings);
                Assignments.Refresh(_buildings, populationBatch);
            }

            internal ResidentAssignmentV2 Assignment(long resident)
            {
                Assert.True(Assignments.TryGetResident(resident, out var assignment));
                return assignment;
            }

            internal IEnumerable<ResidentViewV2> Residents()
            {
                var ids = new List<long>();
                People.CopyResidentIds(ids);
                foreach (long id in ids)
                {
                    Assert.True(People.TryGetResident(id, out var person));
                    yield return person;
                }
            }
        }
    }
}
