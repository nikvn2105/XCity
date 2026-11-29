using System.Collections.Generic;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    public sealed class AgeEducationTests
    {
        [Fact]
        public void EachHousingTypeHasItsOwnAgeMixAndHealthcareShiftsFivePoints()
        {
            var row = CitySimulation.DivideAges(BuildingModel.RowHouse, 100, false);
            var villa = CitySimulation.DivideAges(BuildingModel.Villa, 100, false);
            var apartment = CitySimulation.DivideAges(BuildingModel.Apartment, 100, false);
            var zone = CitySimulation.DivideAges(BuildingModel.Default, 100, false);
            Assert.Equal(row, villa);
            Assert.Equal(new AgeGroups(30, 55, 15), row);
            Assert.Equal(new AgeGroups(18, 67, 15), apartment);
            Assert.Equal(new AgeGroups(25, 60, 15), zone);
            foreach (var model in new[] { BuildingModel.RowHouse, BuildingModel.Apartment, BuildingModel.Default })
            {
                var bare = CitySimulation.DivideAges(model, 100, false);
                var served = CitySimulation.DivideAges(model, 100, true);
                Assert.Equal(100, bare.Children + bare.Workers + bare.Seniors);
                Assert.Equal(bare.Children, served.Children);
                Assert.Equal(bare.Workers - 5, served.Workers);
                Assert.Equal(bare.Seniors + 5, served.Seniors);
            }
        }

        [Fact]
        public void HealthcareCoverageReallyChangesTheHomeAndRemovesThePenalty()
        {
            var bare = Setup(out int x, out int z);
            var served = Setup(out _, out _, clinic: true);
            var ages = bare.HomeAges(x, z);
            var healthy = served.HomeAges(x, z);
            Assert.Equal(ages.Children, healthy.Children);
            Assert.Equal(ages.Seniors + 3, healthy.Seniors);
            Assert.Equal(healthy.Workers, served.Workers);
            Assert.Equal(ages.Workers - 3, healthy.Workers);
            Assert.Equal(CitySimulation.MissingSchoolPenalty + CitySimulation.MissingHealthcarePenalty,
                bare.AgeNeedsPenalty(x, z, bare.GetCoverage(x, z)));
            Assert.Equal(CitySimulation.MissingSchoolPenalty,
                served.AgeNeedsPenalty(x, z, served.GetCoverage(x, z)));
            Assert.Equal(CitySimulation.HappinessPerService + CitySimulation.MissingHealthcarePenalty,
                served.GetHappiness(x, z) - bare.GetHappiness(x, z));
        }

        [Fact]
        public void OnlyAnEligibleSchoolSeatCanAdvanceEducationAtMidnight()
        {
            var bare = Setup(out int x, out int z);
            var nursery = Setup(out _, out _, school: BuildingModel.Preschool);
            var university = Setup(out _, out _, school: BuildingModel.University);
            var primary = Setup(out _, out _, school: BuildingModel.PrimarySchool);
            bare.Tick();
            nursery.Tick();
            university.Tick();
            primary.Tick();
            Assert.Equal(0, bare.EducationAt(x, z));
            Assert.Equal(0, nursery.EducationAt(x, z));
            Assert.Equal(0, university.EducationAt(x, z));
            Assert.Equal(1, primary.EducationAt(x, z));
            Assert.Equal(CitySimulation.MissingHealthcarePenalty,
                primary.AgeNeedsPenalty(x, z, primary.GetCoverage(x, z)));
            Assert.Equal(CitySimulation.HappinessPerService + CitySimulation.MissingSchoolPenalty,
                primary.GetHappiness(x, z) - bare.GetHappiness(x, z));

            var snapshot = university.CreateSnapshot();
            snapshot.homeEducation = primary.CreateSnapshot().homeEducation;
            snapshot.tick = GameClock.FirstMidnightTick + GameClock.TicksPerDay - 1;
            snapshot.randomState = 1;
            Assert.True(CitySimulation.TryRestore(snapshot, out var secondary));
            secondary.Tick();
            Assert.Equal(2, secondary.EducationAt(x, z));
            Assert.Equal(100, secondary.CityHistory[secondary.CityHistory.Count - 1].universityPercent);
        }

        [Fact]
        public void OfficeNeedsUniversityWorkersAndSchoolingDoesNotChangeResidentialTax()
        {
            var uneducated = Setup(out int x, out int z, office: true);
            Assert.Equal(0, uneducated.OfficeDemand);
            Assert.Equal(0, uneducated.QualificationFill(BuildingModel.Office, CellType.Commercial));
            var snapshot = uneducated.CreateSnapshot();
            snapshot.homeEducation = new[] { new HomeEducationData { index = CitySimulation.CellIndex(x, z), level = 2 } };
            Assert.True(CitySimulation.TryRestore(snapshot, out var graduates));
            Assert.Equal(100, graduates.QualificationFill(BuildingModel.Office, CellType.Commercial));

            uneducated.Tick();
            graduates.Tick();
            Assert.Equal(uneducated.LastBudget.ResidentialTax, graduates.LastBudget.ResidentialTax);
            Assert.Equal(0, uneducated.LastBudget.CommercialTax);
            Assert.True(graduates.LastBudget.CommercialTax > uneducated.LastBudget.CommercialTax);
            Assert.Equal(60, graduates.UniversityResidents);
        }

        [Fact]
        public void SaveKeepsOnlyEducationAboveZeroAndLegacySaveStartsUneducated()
        {
            var city = Setup(out int x, out int z, school: BuildingModel.HighSchool);
            city.Tick();
            var snapshot = city.CreateSnapshot();
            Assert.Equal(CitySimulation.CurrentSchemaVersion, snapshot.schemaVersion);
            var entry = Assert.Single(snapshot.homeEducation);
            Assert.Equal(CitySimulation.CellIndex(x, z), entry.index);
            Assert.Equal(1, entry.level);
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            Assert.Equal(1, restored.EducationAt(x, z));
            Assert.True(restored.TrySetCell(x, z, CellType.Empty));
            Assert.Equal(0, restored.EducationAt(x, z));
            Assert.True(restored.TryUndoBuild());
            Assert.Equal(1, restored.EducationAt(x, z));
            Assert.True(restored.TrySetCell(x, z, CellType.Empty));
            Assert.True(restored.TrySetCell(x, z, CellType.Residential, BuildingModel.RowHouse));
            Assert.Equal(0, restored.EducationAt(x, z));

            snapshot.schemaVersion = 28;
            Assert.True(CitySimulation.TryRestore(snapshot, out var educationSave));
            Assert.Equal(1, educationSave.EducationAt(x, z));
            Assert.False(educationSave.GetCell(x, z).HasBuildingLot);

            snapshot.schemaVersion = 27;
            Assert.True(CitySimulation.TryRestore(snapshot, out var old));
            Assert.Equal(0, old.EducationAt(x, z));
            Assert.Null(old.CreateSnapshot().homeEducation);
        }

        private static CitySimulation Setup(out int x, out int z, BuildingModel school = BuildingModel.Default,
            bool clinic = false, bool office = false)
        {
            (x, z) = FindLand(196, 5, 8);
            var cells = new Dictionary<(int, int), CityCell>
            {
                [(x, z)] = Apartment(3),
                [(x + 2, z)] = Plant
            };
            for (int dz = 0; dz < 7; dz++) cells[(x + 1, z + dz)] = Road;
            if (school != BuildingModel.Default) cells[(x, z + 2)] = Service(school);
            if (clinic) cells[(x, z + 3)] = Service(BuildingModel.Clinic);
            if (office) cells[(x + 2, z + 1)] = Service(BuildingModel.Office);
            var snapshot = City(cells).CreateSnapshot();
            snapshot.tick = GameClock.FirstMidnightTick - 1;
            snapshot.randomState = 1;
            Assert.True(CitySimulation.TryRestore(snapshot, out var city));
            return city;

            static CityCell Service(BuildingModel model)
            {
                var option = BuildingCatalog.Get(model);
                return new CityCell { Type = option.Type, Model = model, Level = 1, Height = option.Height };
            }
        }
    }
}
