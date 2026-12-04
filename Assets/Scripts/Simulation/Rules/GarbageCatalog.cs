using System;
using System.Collections.Generic;

namespace XCity
{
    internal static class GarbageCatalog
    {
        public const int MaxRadius = 16;
        public const float IncineratorChimneyHeight = 3.9f;

        public static bool IsFacility(BuildingModel model) =>
            model == BuildingModel.Landfill || NeedsPower(model);

        public static bool NeedsPower(BuildingModel model) =>
            model is BuildingModel.Incinerator or BuildingModel.RecyclingCentre;

        public static (string Name, int Cost, float Height, int Upkeep, int Radius, int Capacity, int Unlock) Get(BuildingModel model) =>
            model switch
            {
                BuildingModel.Landfill => (UiText.Landfill, 450, 1.6f, 18, 12, 120, 0),
                BuildingModel.Incinerator => (UiText.Incinerator, 3200, IncineratorChimneyHeight, 65, MaxRadius, 360, 2000),
                BuildingModel.RecyclingCentre => (UiText.RecyclingCentre, 4000, 2.8f, 70, MaxRadius, 360, 5000),
                _ => default
            };

        public static (CellType Type, string Name, int Cost, float Height, int Seats) Building(BuildingModel model)
        {
            var facility = Get(model);
            return (CellType.CivicService, facility.Name, facility.Cost, facility.Height, 0);
        }
    }
}
