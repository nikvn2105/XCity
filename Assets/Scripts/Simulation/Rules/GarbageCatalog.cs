namespace XCity
{
    internal static class GarbageCatalog
    {
        public const int MaxRadiusMeters = 1800;
        public const float IncineratorChimneyHeight = 3.9f;

        public static bool IsFacility(BuildingModel model) =>
            model == BuildingModel.Landfill || NeedsPower(model);

        public static bool NeedsPower(BuildingModel model) =>
            model is BuildingModel.Incinerator or BuildingModel.RecyclingCentre;

        public static (string Name, int Cost, float Height, int Upkeep, int RadiusMeters, int Capacity, int Unlock) Get(BuildingModel model) =>
            model switch
            {
                BuildingModel.Landfill => (UiText.Landfill, 450, 1.6f, 10, 1500, 450, 200),
                BuildingModel.Incinerator => (UiText.Incinerator, 3200, IncineratorChimneyHeight, 40, MaxRadiusMeters, 1350, 2000),
                BuildingModel.RecyclingCentre => (UiText.RecyclingCentre, 4000, 2.8f, 42, MaxRadiusMeters, 1350, 5000),
                _ => default
            };

        public static (CellType Type, string Name, int Cost, float Height, int Seats) Building(BuildingModel model)
        {
            var facility = Get(model);
            return (CellType.CivicService, facility.Name, facility.Cost, facility.Height, 0);
        }
    }
}
