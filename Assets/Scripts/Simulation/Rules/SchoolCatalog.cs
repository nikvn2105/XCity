using System;

namespace XCity.V2
{
    internal readonly struct SchoolSpec
    {
        internal readonly BuildingModel Model;
        internal readonly EducationTierV2 Tier;
        internal readonly int Rank, Width, Depth, Seats, Cost, Upkeep;
        internal readonly float Height;

        internal SchoolSpec(BuildingModel model, EducationTierV2 tier, int rank,
            int width, int depth, int seats, int cost, int upkeep, float height)
        {
            Model = model;
            Tier = tier;
            Rank = rank;
            Width = width;
            Depth = depth;
            Seats = seats;
            Cost = cost;
            Upkeep = upkeep;
            Height = height;
        }

        internal int UnlockPopulation => Tier switch
        {
            EducationTierV2.MiddleSchool or EducationTierV2.HighSchool => 500,
            EducationTierV2.University => 4000,
            _ => 200
        };

        internal float BaseRadiusMeters => Tier switch
        {
            EducationTierV2.Preschool => 1000,
            EducationTierV2.Primary => 1100,
            EducationTierV2.MiddleSchool or EducationTierV2.HighSchool => 1300,
            _ => 1600
        };
        internal float RadiusScale => Rank == 3 ? 1.3f : Rank == 2 ? 1.15f : 1f;
        internal float Radius => BaseRadiusMeters * RadiusScale;
        internal int LandValueBonus => 5 * (Rank - 1);
        internal byte HappinessBonus => Rank == 3 ? (byte)4 : (byte)0;

        // Preserve public-school staffing and demand, scaling with the expanded tiers' seats.
        internal EducationTierV2 DesignTier => Tier == EducationTierV2.MiddleSchool ? EducationTierV2.HighSchool : Tier;
        private int PublicSeats => SchoolCatalog.All[(int)DesignTier * 3].Seats;
        private int ScaleBySeats(int amount) => (amount * Seats + PublicSeats / 2) / PublicSeats;
        internal int Jobs => ScaleBySeats(Tier switch
        {
            EducationTierV2.Preschool => 14,
            EducationTierV2.Primary => 28,
            EducationTierV2.MiddleSchool or EducationTierV2.HighSchool => 52,
            _ => 120
        });
        internal int PowerKw => ScaleBySeats(Tier switch
        {
            EducationTierV2.MiddleSchool or EducationTierV2.HighSchool => 65,
            EducationTierV2.University => 120,
            _ => 35
        });
        internal int WaterM3h => ScaleBySeats(Tier switch
        {
            EducationTierV2.MiddleSchool or EducationTierV2.HighSchool => 12,
            EducationTierV2.University => 24,
            _ => 6
        });
    }

    internal static class SchoolCatalog
    {
        private static readonly SchoolSpec[] Models =
        {
            new SchoolSpec(BuildingModel.Preschool, EducationTierV2.Preschool, 1, 32, 24, 120, 350, 4, 7),
            new SchoolSpec(BuildingModel.UrbanPreschool, EducationTierV2.Preschool, 2, 44, 32, 240, 800, 10, 8),
            new SchoolSpec(BuildingModel.ModernPreschool, EducationTierV2.Preschool, 3, 56, 40, 380, 1550, 20, 9),
            new SchoolSpec(BuildingModel.PrimarySchool, EducationTierV2.Primary, 1, 48, 36, 360, 700, 12, 9),
            new SchoolSpec(BuildingModel.UrbanPrimarySchool, EducationTierV2.Primary, 2, 64, 48, 680, 1600, 26, 11),
            new SchoolSpec(BuildingModel.ModernPrimarySchool, EducationTierV2.Primary, 3, 80, 56, 1100, 3100, 48, 12),
            new SchoolSpec(BuildingModel.HighSchool, EducationTierV2.HighSchool, 1, 64, 48, 720, 1250, 24, 14),
            new SchoolSpec(BuildingModel.UrbanHighSchool, EducationTierV2.HighSchool, 2, 88, 64, 1350, 2800, 52, 14),
            new SchoolSpec(BuildingModel.ModernHighSchool, EducationTierV2.HighSchool, 3, 112, 72, 2200, 5200, 95, 16),
            new SchoolSpec(BuildingModel.University, EducationTierV2.University, 1, 88, 64, 1600, 2400, 52, 19),
            new SchoolSpec(BuildingModel.UrbanUniversity, EducationTierV2.University, 2, 120, 80, 3000, 5600, 115, 20),
            new SchoolSpec(BuildingModel.ModernUniversity, EducationTierV2.University, 3, 152, 96, 4800, 10500, 210, 23),
            new SchoolSpec(BuildingModel.MiddleSchool, EducationTierV2.MiddleSchool, 1, 56, 40, 480, 900, 16, 11),
            new SchoolSpec(BuildingModel.UrbanMiddleSchool, EducationTierV2.MiddleSchool, 2, 76, 52, 900, 2000, 35, 13)
        };

        internal static ReadOnlySpan<SchoolSpec> All => Models;
        internal static SchoolSpec Get(BuildingModel model) => TryGet(model, out var school) ? school : default;

        internal static bool TryGet(BuildingModel model, out SchoolSpec school)
        {
            int index = model switch
            {
                BuildingModel.Preschool => 0, BuildingModel.UrbanPreschool => 1, BuildingModel.ModernPreschool => 2,
                BuildingModel.PrimarySchool => 3, BuildingModel.UrbanPrimarySchool => 4, BuildingModel.ModernPrimarySchool => 5,
                BuildingModel.HighSchool => 6, BuildingModel.UrbanHighSchool => 7, BuildingModel.ModernHighSchool => 8,
                BuildingModel.University => 9, BuildingModel.UrbanUniversity => 10, BuildingModel.ModernUniversity => 11,
                BuildingModel.MiddleSchool => 12, BuildingModel.UrbanMiddleSchool => 13,
                _ => -1
            };
            school = index >= 0 ? Models[index] : default;
            return index >= 0;
        }
    }
}
