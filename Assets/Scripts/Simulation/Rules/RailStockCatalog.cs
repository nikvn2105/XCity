using System;
using System.Collections.Generic;
using XCity.V2;

namespace XCity
{
    public enum RailStockCategory : byte
    {
        Locomotive = 0,
        PassengerCar = 1,
        FreightCar = 2
    }

    public enum RailStockId : byte
    {
        LocomotiveShunter = 0,
        LocomotiveDiesel = 1,
        LocomotiveElectric = 2,
        PassengerHardSeat = 3,
        PassengerSoftAc = 4,
        PassengerSleeper = 5,
        FreightOpen = 6,
        FreightTanker = 7,
        FreightContainer = 8,
        Count = 9
    }

    public readonly struct RailStockSpec
    {
        public readonly RailStockId Id;
        public readonly RailStockCategory Category;
        public readonly float Length;
        public readonly float Width;
        public readonly int MaxCars;
        public readonly float MaxSpeedKmh;
        public readonly int PassengerCapacity;
        public readonly int CargoCapacity;
        public readonly float FareMultiplier;
        public readonly int Cost;
        public readonly int Upkeep;

        public RailStockSpec(
            RailStockId id,
            RailStockCategory category,
            float length,
            float width,
            int maxCars,
            float maxSpeedKmh,
            int passengerCapacity,
            int cargoCapacity,
            float fareMultiplier,
            int cost,
            int upkeep)
        {
            Id = id;
            Category = category;
            Length = length;
            Width = width;
            MaxCars = maxCars;
            MaxSpeedKmh = maxSpeedKmh;
            PassengerCapacity = passengerCapacity;
            CargoCapacity = cargoCapacity;
            FareMultiplier = fareMultiplier;
            Cost = cost;
            Upkeep = upkeep;
        }

        public float MaxSpeedMps => MaxSpeedKmh / 3.6f;
    }

    public static class RailStockCatalog
    {
        public const int ModelCount = (int)RailStockId.Count;
        public const int MaxCarsPerTrain = 10;
        public const float CouplerGap = 1.0f;
        public const int SellRefundPercent = 50;

        private static readonly RailStockSpec[] Specs =
        {
            new RailStockSpec(RailStockId.LocomotiveShunter, RailStockCategory.Locomotive, 14.0f, 3.0f, 3, 70f, 0, 0, 0f, 1800, 35),
            new RailStockSpec(RailStockId.LocomotiveDiesel, RailStockCategory.Locomotive, 19.0f, 3.0f, 6, 100f, 0, 0, 0f, 4200, 85),
            new RailStockSpec(RailStockId.LocomotiveElectric, RailStockCategory.Locomotive, 20.0f, 3.0f, 10, 140f, 0, 0, 0f, 9000, 180),
            new RailStockSpec(RailStockId.PassengerHardSeat, RailStockCategory.PassengerCar, 23.0f, 3.0f, 0, 0f, 64, 0, 1.0f, 700, 12),
            new RailStockSpec(RailStockId.PassengerSoftAc, RailStockCategory.PassengerCar, 23.0f, 3.0f, 0, 0f, 56, 0, 1.4f, 1200, 20),
            new RailStockSpec(RailStockId.PassengerSleeper, RailStockCategory.PassengerCar, 23.0f, 3.0f, 0, 0f, 40, 0, 2.5f, 2000, 32),
            new RailStockSpec(RailStockId.FreightOpen, RailStockCategory.FreightCar, 15.0f, 3.0f, 0, 0f, 0, 8, 0f, 600, 10),
            new RailStockSpec(RailStockId.FreightTanker, RailStockCategory.FreightCar, 17.0f, 3.0f, 0, 0f, 0, 10, 0f, 900, 14),
            new RailStockSpec(RailStockId.FreightContainer, RailStockCategory.FreightCar, 20.0f, 3.0f, 0, 0f, 0, 12, 0f, 1300, 20),
        };

        public static bool IsValid(RailStockId id) => (uint)id < (uint)Specs.Length;

        public static ref readonly RailStockSpec Spec(RailStockId id) => ref Get(id);

        public static ref readonly RailStockSpec Get(RailStockId id)
        {
            if (!IsValid(id)) throw new ArgumentOutOfRangeException(nameof(id));
            return ref Specs[(int)id];
        }

        public static bool TryGet(RailStockId id, out RailStockSpec spec)
        {
            if (!IsValid(id))
            {
                spec = default;
                return false;
            }
            spec = Specs[(int)id];
            return true;
        }

        public static bool IsLocomotive(RailStockId id) =>
            IsValid(id) && Specs[(int)id].Category == RailStockCategory.Locomotive;

        public static float Length(RailStockId id) => IsValid(id) ? Specs[(int)id].Length : 0f;

        internal static float BogieSpacing(RailStockId id) => Get(id).Length * .6f;

        public static int MaxCars(RailStockId loco) => IsLocomotive(loco) ? Specs[(int)loco].MaxCars : 0;

        public static float MaxSpeedKmh(RailStockId loco) => IsLocomotive(loco) ? Specs[(int)loco].MaxSpeedKmh : 0f;

        public static bool IsCarAllowedForMode(TransitModeV2 mode, RailStockId car)
        {
            if (!IsValid(car)) return false;
            var category = Specs[(int)car].Category;
            return mode switch
            {
                TransitModeV2.RailPassenger => category == RailStockCategory.PassengerCar,
                TransitModeV2.RailFreight => category == RailStockCategory.FreightCar,
                _ => false
            };
        }

        public static float ComputeTrainLength(RailStockId loco, IReadOnlyList<RailStockId> cars)
        {
            if (!IsLocomotive(loco)) return 0f;
            float total = Specs[(int)loco].Length;
            if (cars == null) return total;
            for (int i = 0; i < cars.Count; i++)
            {
                var car = cars[i];
                if (!IsValid(car) || Specs[(int)car].Category == RailStockCategory.Locomotive) continue;
                total += CouplerGap + Specs[(int)car].Length;
            }
            return total;
        }

        public static int ComputeTrainCost(RailStockId loco, IReadOnlyList<RailStockId> cars)
        {
            if (!IsLocomotive(loco)) return 0;
            int total = Specs[(int)loco].Cost;
            if (cars == null) return total;
            for (int i = 0; i < cars.Count; i++)
                if (IsValid(cars[i]) && Specs[(int)cars[i]].Category != RailStockCategory.Locomotive)
                    total += Specs[(int)cars[i]].Cost;
            return total;
        }

        public static int ComputeTrainPrice(RailStockId loco, IReadOnlyList<RailStockId> cars) =>
            ComputeTrainCost(loco, cars);

        public static int ComputeTrainPrice(in SavedTrainConsist consist) =>
            ComputeTrainCost(consist.Locomotive, consist.Cars);

        public static float ComputeTrainLength(in SavedTrainConsist consist) =>
            ComputeTrainLength(consist.Locomotive, consist.Cars);

        public static int ComputeTrainSellRefund(RailStockId loco, IReadOnlyList<RailStockId> cars) =>
            ComputeTrainCost(loco, cars) * SellRefundPercent / 100;

        public static int ComputeTrainSellRefund(in SavedTrainConsist consist) =>
            ComputeTrainSellRefund(consist.Locomotive, consist.Cars);

        public static int ClampCarsForLocomotive(RailStockId loco, List<RailStockId> cars)
        {
            if (cars == null) return 0;
            int maxCars = Math.Min(MaxCarsPerTrain, MaxCars(loco));
            int removed = 0;
            while (cars.Count > maxCars)
            {
                cars.RemoveAt(cars.Count - 1);
                removed++;
            }
            return removed;
        }

        public static int ComputeTrainUpkeep(RailStockId loco, IReadOnlyList<RailStockId> cars)
        {
            if (!IsLocomotive(loco)) return 0;
            int total = Specs[(int)loco].Upkeep;
            if (cars == null) return total;
            for (int i = 0; i < cars.Count; i++)
                if (IsValid(cars[i]) && Specs[(int)cars[i]].Category != RailStockCategory.Locomotive)
                    total += Specs[(int)cars[i]].Upkeep;
            return total;
        }

        public static int ComputePassengerCapacity(ReadOnlySpan<RailStockId> cars)
        {
            int total = 0;
            for (int i = 0; i < cars.Length; i++)
                if (IsValid(cars[i])) total += Specs[(int)cars[i]].PassengerCapacity;
            return total;
        }

        public static int ComputePassengerCapacity(List<RailStockId> cars)
        {
            if (cars == null) return 0;
            int total = 0;
            for (int i = 0; i < cars.Count; i++)
                if (IsValid(cars[i])) total += Specs[(int)cars[i]].PassengerCapacity;
            return total;
        }

        public static int ComputeTrainUpkeep(in SavedTrainConsist consist) =>
            ComputeTrainUpkeep(consist.Locomotive, consist.Cars);

        public static int ComputeCargoCapacity(ReadOnlySpan<RailStockId> cars)
        {
            int total = 0;
            for (int i = 0; i < cars.Length; i++)
                if (IsValid(cars[i])) total += Specs[(int)cars[i]].CargoCapacity;
            return total;
        }

        public static int ComputeCargoCapacity(List<RailStockId> cars)
        {
            if (cars == null) return 0;
            int total = 0;
            for (int i = 0; i < cars.Count; i++)
                if (IsValid(cars[i])) total += Specs[(int)cars[i]].CargoCapacity;
            return total;
        }

        public static float ComputeWeightedFareMultiplier(ReadOnlySpan<RailStockId> cars)
        {
            float weightedSum = 0f;
            int totalCapacity = 0;
            for (int i = 0; i < cars.Length; i++)
            {
                if (!IsValid(cars[i])) continue;
                ref readonly var spec = ref Specs[(int)cars[i]];
                if (spec.PassengerCapacity <= 0) continue;
                weightedSum += spec.PassengerCapacity * spec.FareMultiplier;
                totalCapacity += spec.PassengerCapacity;
            }
            return totalCapacity > 0 ? weightedSum / totalCapacity : 1f;
        }

        public static string DisplayName(RailStockId id) => UiText.RailStockName(id);
        public static string DisplayNameEnglish(RailStockId id) => UiText.RailStockNameEnglish(id);
    }
}
