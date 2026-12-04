using System;

namespace XCity
{
    public enum RoadType : byte { Street, Avenue, OneWay, Boulevard, Pedestrian, Highway }

    public static class RoadCatalog
    {
        private const int AvenuePrice = 250, BoulevardPrice = 200;
        private const int AvenueUpkeep = 4, BoulevardUpkeep = 3;
        private const int AvenueCapacity = 20, OneWayCapacity = 15;
        internal const int HighwayUnlock = 4000, HighwayTravelCost = 6;
        internal const float StreetHalfWidth = 0.335f;
        internal const float StreetShoulder = StreetHalfWidth + .11f;
        internal const int AvenueResidentialNoise = 5, BoulevardLandBonus = 8;
        internal const int PedestrianHappinessBonus = 5, PedestrianLandBonus = 8;

        internal static bool IsPaired(RoadType type) => type is RoadType.Avenue or RoadType.Pedestrian or RoadType.Highway;
        internal static bool HasRoundedEnds(RoadType type) => type is RoadType.Street or RoadType.Boulevard or RoadType.OneWay;

        public static int Cost(RoadType type) => type switch
        {
            RoadType.Avenue => AvenuePrice,
            RoadType.Boulevard => BoulevardPrice,
            RoadType.Pedestrian => 220,
            RoadType.Highway => 320,
            _ => CityBuildRules.RoadCost
        };

        public static int Upkeep(RoadType type) => type switch
        {
            RoadType.Avenue => AvenueUpkeep,
            RoadType.Highway => 5,
            RoadType.Boulevard or RoadType.Pedestrian => BoulevardUpkeep,
            _ => CityBuildRules.RoadUpkeep
        };

        public static int Capacity(RoadType type) => type switch
        {
            RoadType.Avenue => AvenueCapacity,
            RoadType.Highway => AvenueCapacity * 2,
            RoadType.OneWay => OneWayCapacity,
            _ => CityBuildRules.CommutersPerRoad
        };

        internal static int UpgradeCost(RoadType previous, RoadType next) => Math.Max(0, Cost(next) - Cost(previous));

        internal static bool IsValid(RoadType type, RoadConnections exit) =>
            type == RoadType.OneWay
                ? exit is RoadConnections.West or RoadConnections.East or RoadConnections.South or RoadConnections.North
                : type <= RoadType.Highway && exit == RoadConnections.None;

        internal static RoadConnections Direction(int dx, int dz)
        {
            if (dz == 0) return dx == 1 ? RoadConnections.East : dx == -1 ? RoadConnections.West : RoadConnections.None;
            if (dx == 0) return dz == 1 ? RoadConnections.North : dz == -1 ? RoadConnections.South : RoadConnections.None;
            return RoadConnections.None;
        }

        internal static RoadConnections ExitForStep(RoadType type, int dx, int dz, RoadConnections fallback)
        {
            if (type != RoadType.OneWay) return RoadConnections.None;
            RoadConnections direction = Direction(dx, dz);
            return direction == RoadConnections.None ? fallback : direction;
        }
    }
}
