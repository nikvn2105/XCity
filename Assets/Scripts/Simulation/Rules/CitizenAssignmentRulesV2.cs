using System;

namespace XCity.V2
{
    public enum EducationCredentialV2 : byte { None, Preschool, Primary, HighSchool, University, MiddleSchool }

    public enum JobIndustryV2 : byte
    {
        None, Commerce, Manufacturing, Transport, Office, Education, Healthcare, PublicInfrastructure
    }

    public enum CitizenOccupationV2 : byte
    {
        None, SalesAssistant, SalesSpecialist, StoreManager, ProductionWorker, ManufacturingTechnician,
        IndustrialEngineer, LogisticsAssistant, Driver, LogisticsPlanner, OfficeAssistant, ItTechnician,
        SoftwareDeveloper, SchoolAssistant, TeachingAssistant, Teacher, CareAssistant, MedicalTechnician,
        Clinician, PublicWorksAssistant, UtilityTechnician, CivilEngineer, ConstructionWorker,
        ConstructionTechnician, ConstructionEngineer, MortuaryAssistant, FuneralDirector, DeathcareManager
    }

    public enum JobSkillV2 : byte { Entry, Skilled, Professional }
    public enum JobWageBandV2 : byte { Entry, Skilled, Professional }
    public enum JobShiftV2 : byte { None, Day, Evening, Night }

    internal static class CitizenAssignmentRulesV2
    {
        internal const int RetirementAge = 65;
        internal const float WorkRadius = 2400f;

        internal static EducationTierV2? SchoolTier(int age) => age switch
        {
            >= 3 and < 6 => EducationTierV2.Preschool,
            >= 6 and < 12 => EducationTierV2.Primary,
            >= 12 and < 15 => EducationTierV2.MiddleSchool,
            >= 15 and < 18 => EducationTierV2.HighSchool,
            >= 18 and < 25 => EducationTierV2.University,
            _ => null
        };

        // Saved codes are append-only. Graduation and display order are independent of them.
        internal static int Grade(EducationCredentialV2 credential) => credential switch
        {
            EducationCredentialV2.MiddleSchool => 3,
            EducationCredentialV2.HighSchool => 4,
            EducationCredentialV2.University => 5,
            _ => (int)credential
        };

        internal static EducationCredentialV2 Credential(EducationTierV2 tier) =>
            (EducationCredentialV2)((int)tier + 1);

        internal static bool InLaborForce(int age, EducationTierV2? enrollment, bool employed) =>
            age >= 18 && age < RetirementAge && (enrollment != EducationTierV2.University || employed);

        internal static JobIndustryV2 Industry(in BuildingFacts building) => building.Model switch
        {
            BuildingModel.Office or BuildingModel.OfficeTower or BuildingModel.VnGradeATower => JobIndustryV2.Office,
            BuildingModel.Warehouse or BuildingModel.VnLogisticsCenter or BuildingModel.FarmWarehouse or
            BuildingModel.BusStop or BuildingModel.BusDepot or BuildingModel.MetroStation or BuildingModel.RailStation or
            BuildingModel.LargeRailStation or BuildingModel.ParkingLot or BuildingModel.ParkingGarage or BuildingModel.Harbor or
            BuildingModel.CargoPort or BuildingModel.RegionalAirport or BuildingModel.FerryTerminal or BuildingModel.Marina => JobIndustryV2.Transport,
            BuildingModel.Clinic or BuildingModel.Hospital or BuildingModel.ProvincialHospital or BuildingModel.Cemetery or
            BuildingModel.Crematorium => JobIndustryV2.Healthcare,
            BuildingModel.CityMuseum or BuildingModel.HistoryMuseum => JobIndustryV2.Education,
            BuildingModel.RiceFarm or BuildingModel.VegetableFarm or BuildingModel.ForestryDepot or BuildingModel.RiceMill => JobIndustryV2.Manufacturing,
            _ when SchoolCatalog.TryGet(building.Model, out _) => JobIndustryV2.Education,
            _ => building.Type switch
            {
                CellType.Residential or CellType.Commercial => JobIndustryV2.Commerce,
                CellType.Industrial => JobIndustryV2.Manufacturing,
                _ => JobIndustryV2.PublicInfrastructure
            }
        };

        internal static CitizenOccupationV2 Occupation(JobIndustryV2 industry, BuildingModel model, JobSkillV2 skill)
        {
            var first = industry switch
            {
                JobIndustryV2.Commerce => CitizenOccupationV2.SalesAssistant,
                JobIndustryV2.Manufacturing when model is BuildingModel.Workshop or BuildingModel.VnMechanicalPlant =>
                    CitizenOccupationV2.ConstructionWorker,
                JobIndustryV2.Manufacturing => CitizenOccupationV2.ProductionWorker,
                JobIndustryV2.Transport => CitizenOccupationV2.LogisticsAssistant,
                JobIndustryV2.Office => CitizenOccupationV2.OfficeAssistant,
                JobIndustryV2.Education => CitizenOccupationV2.SchoolAssistant,
                JobIndustryV2.Healthcare when model is BuildingModel.Cemetery or BuildingModel.Crematorium =>
                    CitizenOccupationV2.MortuaryAssistant,
                JobIndustryV2.Healthcare => CitizenOccupationV2.CareAssistant,
                JobIndustryV2.PublicInfrastructure => CitizenOccupationV2.PublicWorksAssistant,
                _ => CitizenOccupationV2.None
            };
            return first == CitizenOccupationV2.None ? first : (CitizenOccupationV2)((int)first + (int)skill);
        }

        // Each slot is counted once, including campus and lot bonuses from the capacity provider.
        internal static int Slots(int capacity, JobIndustryV2 industry, JobSkillV2 skill, bool partTime)
        {
            int professional = capacity / (industry is JobIndustryV2.Office or JobIndustryV2.Education or JobIndustryV2.Healthcare ? 4 : 8);
            int skilled = capacity / 4;
            int entry = capacity - skilled - professional;
            int student = industry is JobIndustryV2.Commerce or JobIndustryV2.Transport or JobIndustryV2.Office or
                JobIndustryV2.Education ? entry / 4 : 0;
            return skill switch
            {
                JobSkillV2.Entry => partTime ? student : entry - student,
                JobSkillV2.Skilled => partTime ? 0 : skilled,
                JobSkillV2.Professional => partTime ? 0 : professional,
                _ => 0
            };
        }

        internal static JobSkillV2 Skill(EducationCredentialV2 credential, JobSkillV2 experience) =>
            credential == EducationCredentialV2.University ? JobSkillV2.Professional :
            credential == EducationCredentialV2.HighSchool || experience >= JobSkillV2.Skilled ? JobSkillV2.Skilled : JobSkillV2.Entry;

        internal static JobShiftV2 Shift(JobIndustryV2 industry, bool partTime, int slot)
        {
            if (partTime) return JobShiftV2.Evening;
            if (industry is JobIndustryV2.Manufacturing or JobIndustryV2.Transport or JobIndustryV2.Healthcare)
                return (JobShiftV2)(1 + slot % 3);
            return industry == JobIndustryV2.Commerce && slot % 4 == 3 ? JobShiftV2.Evening : JobShiftV2.Day;
        }

        internal static int DailyWage(JobWageBandV2 band, JobShiftV2 shift, bool partTime)
        {
            int wage = band switch { JobWageBandV2.Professional => 100, JobWageBandV2.Skilled => 68, _ => 44 };
            if (shift == JobShiftV2.Night) wage += 8;
            return partTime ? wage / 2 : wage;
        }
    }
}
