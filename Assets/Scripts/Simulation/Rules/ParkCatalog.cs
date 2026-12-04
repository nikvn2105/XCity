using System;
using System.Collections.Generic;

namespace XCity
{
    internal static class ParkCatalog
    {
        internal readonly struct Park
        {
            public readonly string Name;
            public readonly int Cost;
            public readonly int Upkeep;
            public readonly int Radius;
            public readonly int Bonus;
            public readonly int UnlockPopulation;

            public Park(string name, int cost, int upkeep, int radius, int bonus, int unlockPopulation)
            {
                Name = name;
                Cost = cost;
                Upkeep = upkeep;
                Radius = radius;
                Bonus = bonus;
                UnlockPopulation = unlockPopulation;
            }
        }

        public static Park Get(BuildingModel model) => model switch
        {
            BuildingModel.SmallPark => new Park(UiText.SmallPark, 250, 5, 4, 4, 0),
            BuildingModel.Plaza => new Park(UiText.Plaza, 600, 12, 7, 7, 500),
            BuildingModel.LargePark => new Park(UiText.LargePark, 1250, 24, 10, 10, 2000),
            BuildingModel.BotanicalGarden => new Park(UiText.BotanicalGarden, 2000, 8, 6, 6, 1000),
            BuildingModel.ClockTower => new Park(UiText.ClockTower, 4000, 10, 8, 8, 5000),
            BuildingModel.CityTheatre => new Park(UiText.CityTheatre, 6000, 40, 10, 10, 8000),
            BuildingModel.HistoryMuseum => new Park(UiText.HistoryMuseum, 5000, 30, 8, 8, 8000),
            _ => default
        };

        public static bool IsPark(BuildingModel model) =>
            (model >= BuildingModel.SmallPark && model <= BuildingModel.LargePark) ||
            model == BuildingModel.BotanicalGarden || IsLandmark(model);

        public static bool IsLandmark(BuildingModel model) =>
            model is BuildingModel.ClockTower or BuildingModel.CityTheatre or BuildingModel.HistoryMuseum;

        public static (CellType Type, string Name, int Cost, float Height, int Seats) Building(BuildingModel model)
        {
            Park park = Get(model);
            float height = model switch
            {
                BuildingModel.ClockTower => 4.7f,
                BuildingModel.CityTheatre => 2.8f,
                BuildingModel.HistoryMuseum => 3.1f,
                _ => 1.5f
            };
            return (CellType.CivicService, park.Name, park.Cost, height, 0);
        }
    }
}
