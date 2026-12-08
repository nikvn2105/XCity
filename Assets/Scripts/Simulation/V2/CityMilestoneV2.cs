using System;

namespace XCity.V2
{
    public readonly struct CityMilestoneTier
    {
        public readonly int Tier;
        public readonly int Population;
        public readonly int Reward;
        public readonly int TileUnlockCount;

        public CityMilestoneTier(int tier, int population, int reward, int tileUnlockCount = 1)
        {
            Tier = tier;
            Population = population;
            Reward = reward;
            TileUnlockCount = tileUnlockCount;
        }
    }

    // 7-tier Vietnamese urban classification (Làng nhỏ -> Đô thị đặc biệt).
    // Thresholds align with existing building unlocks (500, 1500 Cemetery, 4000 Crematorium, 8000 Provincial services).
    public static class CityMilestoneV2
    {
        public const int TierCount = 7;
        public const int MaxTier = TierCount - 1;
        public const int MapTileGridSize = 3;
        public const int TotalMapTiles = MapTileGridSize * MapTileGridSize;

        private static readonly CityMilestoneTier[] Tiers =
        {
            new CityMilestoneTier(0, 0, 0, 1),
            new CityMilestoneTier(1, 500, 15_000, 2),
            new CityMilestoneTier(2, 1_500, 35_000, 3),
            new CityMilestoneTier(3, 4_000, 75_000, 5),
            new CityMilestoneTier(4, 8_000, 150_000, 6),
            new CityMilestoneTier(5, 15_000, 300_000, 8),
            new CityMilestoneTier(6, 25_000, 600_000, TotalMapTiles),
        };

        public static int Count => Tiers.Length;

        public static CityMilestoneTier GetTier(int tier) =>
            Tiers[Math.Clamp(tier, 0, MaxTier)];

        public static int TierForPopulation(int population)
        {
            for (int i = MaxTier; i >= 0; i--)
                if (population >= Tiers[i].Population)
                    return i;
            return 0;
        }

        public static bool TryGetNextTier(int currentTier, out CityMilestoneTier next)
        {
            int clamped = Math.Clamp(currentTier, 0, MaxTier);
            if (clamped >= MaxTier)
            {
                next = default;
                return false;
            }
            next = Tiers[clamped + 1];
            return true;
        }

        public static float ProgressToNext(int currentTier, int population)
        {
            int clamped = Math.Clamp(currentTier, 0, MaxTier);
            if (clamped >= MaxTier) return 1f;
            int floor = Tiers[clamped].Population;
            int target = Tiers[clamped + 1].Population;
            int span = Math.Max(1, target - floor);
            return Math.Clamp((float)(population - floor) / span, 0f, 1f);
        }
    }
}
