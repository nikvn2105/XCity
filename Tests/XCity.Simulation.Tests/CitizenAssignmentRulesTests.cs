using Xunit;

namespace XCity.V2.Tests
{
    public sealed class CitizenAssignmentRulesTests
    {
        [Theory]
        [InlineData(2, null)]
        [InlineData(3, EducationTierV2.Preschool)]
        [InlineData(5, EducationTierV2.Preschool)]
        [InlineData(6, EducationTierV2.Primary)]
        [InlineData(11, EducationTierV2.Primary)]
        [InlineData(12, EducationTierV2.MiddleSchool)]
        [InlineData(14, EducationTierV2.MiddleSchool)]
        [InlineData(15, EducationTierV2.HighSchool)]
        [InlineData(17, EducationTierV2.HighSchool)]
        [InlineData(18, EducationTierV2.University)]
        [InlineData(24, EducationTierV2.University)]
        [InlineData(25, null)]
        public void SchoolTierFollowsAge(int age, EducationTierV2? tier) =>
            Assert.Equal(tier, CitizenAssignmentRulesV2.SchoolTier(age));

        [Fact]
        public void OnlyWorkingStudentsEnterLaborForceAndRetireesLeaveIt()
        {
            Assert.False(CitizenAssignmentRulesV2.InLaborForce(17, null, false));
            Assert.False(CitizenAssignmentRulesV2.InLaborForce(18, EducationTierV2.University, false));
            Assert.True(CitizenAssignmentRulesV2.InLaborForce(18, EducationTierV2.University, true));
            Assert.True(CitizenAssignmentRulesV2.InLaborForce(64, null, false));
            Assert.False(CitizenAssignmentRulesV2.InLaborForce(65, null, false));
        }

        [Theory]
        [InlineData(BuildingModel.Market, CellType.Commercial, JobIndustryV2.Commerce, CitizenOccupationV2.SalesAssistant)]
        [InlineData(BuildingModel.Workshop, CellType.Industrial, JobIndustryV2.Manufacturing, CitizenOccupationV2.ConstructionWorker)]
        [InlineData(BuildingModel.CargoPort, CellType.CivicService, JobIndustryV2.Transport, CitizenOccupationV2.LogisticsAssistant)]
        [InlineData(BuildingModel.VnGradeATower, CellType.Commercial, JobIndustryV2.Office, CitizenOccupationV2.OfficeAssistant)]
        [InlineData(BuildingModel.ModernUniversity, CellType.School, JobIndustryV2.Education, CitizenOccupationV2.SchoolAssistant)]
        [InlineData(BuildingModel.Crematorium, CellType.CivicService, JobIndustryV2.Healthcare, CitizenOccupationV2.MortuaryAssistant)]
        [InlineData(BuildingModel.CoalPlant, CellType.CivicService, JobIndustryV2.PublicInfrastructure, CitizenOccupationV2.PublicWorksAssistant)]
        public void JobsUseCatalogCapacityAndKeepIndustrySeparateFromOccupation(BuildingModel model, CellType type,
            JobIndustryV2 industry, CitizenOccupationV2 occupation)
        {
            var building = new BuildingFacts { Model = model, Type = type, Level = 1 };
            int capacity = ServiceCatalog.Jobs(building);
            Assert.True(capacity > 0);
            Assert.Equal(industry, CitizenAssignmentRulesV2.Industry(in building));
            Assert.Equal(occupation, CitizenAssignmentRulesV2.Occupation(industry, model, JobSkillV2.Entry));
            Assert.Equal(capacity,
                CitizenAssignmentRulesV2.Slots(capacity, industry, JobSkillV2.Entry, false) +
                CitizenAssignmentRulesV2.Slots(capacity, industry, JobSkillV2.Entry, true) +
                CitizenAssignmentRulesV2.Slots(capacity, industry, JobSkillV2.Skilled, false) +
                CitizenAssignmentRulesV2.Slots(capacity, industry, JobSkillV2.Professional, false));
        }

        [Fact]
        public void SkillAndScheduleAffectDailyPay()
        {
            Assert.Equal(JobSkillV2.Skilled, CitizenAssignmentRulesV2.Skill(EducationCredentialV2.None, JobSkillV2.Skilled));
            Assert.Equal(JobSkillV2.Professional, CitizenAssignmentRulesV2.Skill(EducationCredentialV2.University, JobSkillV2.Entry));
            Assert.Equal(JobShiftV2.Evening, CitizenAssignmentRulesV2.Shift(JobIndustryV2.Commerce, true, 0));
            Assert.Equal(JobShiftV2.Night, CitizenAssignmentRulesV2.Shift(JobIndustryV2.Transport, false, 2));
            Assert.True(CitizenAssignmentRulesV2.DailyWage(JobWageBandV2.Entry, JobShiftV2.Evening, true) <
                CitizenAssignmentRulesV2.DailyWage(JobWageBandV2.Entry, JobShiftV2.Day, false));
            Assert.True(CitizenAssignmentRulesV2.DailyWage(JobWageBandV2.Professional, JobShiftV2.Night, false) >
                CitizenAssignmentRulesV2.DailyWage(JobWageBandV2.Entry, JobShiftV2.Day, false));
        }
    }
}
