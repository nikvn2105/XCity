using System;

namespace XCity
{
    internal readonly struct AgeGroups
    {
        internal readonly int Children, Workers, Seniors;

        internal AgeGroups(int children, int workers, int seniors)
        {
            Children = children;
            Workers = workers;
            Seniors = seniors;
        }
    }

    internal static class HousingRules
    {
        internal static int Capacity(BuildingFacts building) =>
            building.Type == CellType.Residential ? BuildingCatalog.Residents(building) : 0;

        internal const int HousingInterval = 20;

        internal const int MissingSchoolPenalty = 6;

        internal const int MissingHealthcarePenalty = 6;

        internal static AgeGroups DivideAges(BuildingModel model, int residents, bool healthcare)
        {
            int childPercent = model switch
            {
                BuildingModel.RowHouse or BuildingModel.Villa or BuildingModel.TubeHouse or
                    BuildingModel.VnRuralHome or BuildingModel.VnTownhouseRow or BuildingModel.VnVillaCompound => 30,
                BuildingModel.VnMiniApartment => 12,
                BuildingModel.VnSocialHousing or BuildingModel.VnMidriseCondo => 24,
                BuildingModel.VnLuxuryCondo or BuildingModel.VnMegaUrban => 22,
                BuildingModel.Apartment => 18,
                _ => StudentPercent
            };
            int seniorPercent = healthcare ? 20 : 15;
            // The remaining residents make up the workforce, so small homes still add up exactly.
            int children = residents * childPercent / 100;
            int seniors = (residents * seniorPercent + 50) / 100;
            return new AgeGroups(children, residents - children - seniors, seniors);
        }

        internal const int BaseHappiness = 40;

        internal const int HappinessPerService = 15;

        internal const int MissingUtilityPenalty = 10;

        internal const int StudentPercent = 25;

        public const int ResidentsPerLevel = 12;
    }
}
