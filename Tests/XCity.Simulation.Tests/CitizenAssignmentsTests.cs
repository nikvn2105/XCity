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
            var highSchool = city.AddBuilding(city.Road, BuildingModel.HighSchool, 155);
            var market = city.AddBuilding(city.Road, BuildingModel.Market, 185);
            city.People.AddResidents(city.Home, new AgeGroups(150, 40, 0));
            city.Refresh();
            var pupil = city.Residents().First(person => person.Age <= 10 && city.Assignment(person.Id).School == primary);
            var worker = city.Residents().First(person => city.Assignment(person.Id).Workplace == market);
            city.People.StepAges(pupil.BirthDay + 12L * city.People.DaysPerYear, int.MaxValue);
            city.Refresh(false);
            var assignment = city.Assignment(pupil.Id);
            Assert.Equal(highSchool, assignment.School);
            Assert.Equal(EducationTierV2.HighSchool, assignment.EnrolledTier);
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

        internal sealed class Fixture
        {
            private int _nextBuilding;
            private readonly List<EntityId> _buildings = new List<EntityId>();
            internal readonly List<long> Ids = new List<long>();
            internal readonly ResidentRegistryV2 People = new ResidentRegistryV2(145, daysPerYear: 2);
            internal readonly BuildingManagerV2 Buildings;
            internal readonly CitizenAssignmentsV2 Assignments;
            internal readonly EntityId Start, Road, Home;

            internal Fixture()
            {
                var terrain = new ContinuousHeightmap(129, 4);
                Buildings = new BuildingManagerV2(new RoadNetworkV2(terrain.WorldSize), terrain, 500000);
                Assignments = CreateAssignments();
                Road = AddRoad(130, out Start);
                Home = AddBuilding(Road, BuildingModel.RowHouse, 100);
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
