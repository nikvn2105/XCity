using System;
using System.Collections.Generic;

namespace XCity
{
    internal static class StreetActivity
    {
        internal const int ParkingStart = 19 * 60;
        internal const int BusRestStart = 22 * 60 + 30;
        internal const int MorningStart = 5 * 60;
        internal const int MorningEnd = 9 * 60;
        internal const int ParkingInterval = 15;

        // Give the changes at the edges of the rush periods short ramps.
        private static readonly (float Minute, float Factor)[] CarDensity =
        {
            (0, .15f), (300, .15f), (420, 1f), (435, 1.25f), (525, 1.25f),
            (540, .9f), (975, .9f), (990, 1.3f), (1125, 1.3f), (1140, .8f),
            (1380, .15f), (1440, .15f)
        };

        private static readonly (float Minute, float Factor)[] PedestrianDensity =
        {
            (0, .15f), (300, .15f), (420, 1f), (435, 1.25f), (525, 1.25f),
            (540, .9f), (975, .9f), (990, 1.3f), (1125, 1.3f), (1140, .8f),
            (1290, .3f), (1320, .15f), (1440, .15f)
        };

        internal static float Factor(float minutes, bool pedestrian = false)
        {
            minutes = (minutes % 1440f + 1440f) % 1440f;
            var curve = pedestrian ? PedestrianDensity : CarDensity;
            for (int i = 1; i < curve.Length; i++)
            {
                var (end, high) = curve[i];
                if (minutes > end) continue;
                var (start, low) = curve[i - 1];
                float t = (minutes - start) / (end - start);
                return low + (high - low) * t * t * (3f - 2f * t);
            }
            return curve[0].Factor;
        }

        internal static bool CarsGoingHome(float minute) => minute >= ParkingStart || minute < MorningStart;
        internal static bool BusesResting(float minute) => minute >= BusRestStart || minute < MorningStart;
        internal static bool NightWalking(float minute) => minute >= 22 * 60 || minute < MorningStart;
    }

    internal readonly struct ParkingSpot : IEquatable<ParkingSpot>, IComparable<ParkingSpot>
    {
        internal const int SpacesPerRow = 8;
        internal const int LotCapacity = 2 * SpacesPerRow;
        internal const float SpaceWidth = .43f;
        internal const float RowLeft = -SpacesPerRow * SpaceWidth * .5f;

        internal static (float X, float Z) LotPosition(int slot) =>
            (RowLeft + (slot % SpacesPerRow + .5f) * SpaceWidth, slot >= SpacesPerRow ? 1.23f : -1.23f);
        internal const int CurbCapacityPerSide = 2;
        internal const int Radius = 8;

        internal readonly int Cell, Slot, Heading, Distance;
        internal readonly bool IsLot;

        internal ParkingSpot(int cell, int slot, int heading, int distance, bool isLot)
        {
            Cell = cell;
            Slot = slot;
            Heading = heading;
            Distance = distance;
            IsLot = isLot;
        }

        internal static bool TryFindFree(int cell, int heading, int distance, bool isLot,
            ISet<ParkingSpot> reserved, out ParkingSpot spot)
        {
            int capacity = isLot ? LotCapacity : CurbCapacityPerSide;
            for (int slot = 0; slot < capacity; slot++)
            {
                spot = new ParkingSpot(cell, slot, heading, distance, isLot);
                if (!reserved.Contains(spot)) return true;
            }
            spot = default;
            return false;
        }

        internal static bool CurbAllowed(RoadType type, bool straight, bool bridge, bool busBay, bool crossing, bool junction, bool curve) =>
            type is RoadType.Street or RoadType.OneWay or RoadType.Boulevard &&
            straight && !bridge && !busBay && !crossing && !junction && !curve;

        public int CompareTo(ParkingSpot other)
        {
            int order = other.IsLot.CompareTo(IsLot);
            if (order == 0) order = Distance.CompareTo(other.Distance);
            if (order == 0) order = Cell.CompareTo(other.Cell);
            if (order == 0) order = Heading.CompareTo(other.Heading);
            return order == 0 ? Slot.CompareTo(other.Slot) : order;
        }

        public bool Equals(ParkingSpot other) => Cell == other.Cell && Slot == other.Slot && Heading == other.Heading && IsLot == other.IsLot;
        public override bool Equals(object obj) => obj is ParkingSpot other && Equals(other);
        public override int GetHashCode() => unchecked(((Cell * 397 + Slot) * 397 + Heading) * 2 + (IsLot ? 1 : 0));
    }
}
