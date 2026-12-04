using System;

namespace XCity
{
    internal enum RailEngine : byte { None, Legacy, Light, Standard, Heavy }

    internal enum RailPurchaseIssue { Ready, Route, Wagons, Platform, CargoOnTrain, Funds, SecondTrack, FirstTrain }

    internal readonly struct RailTrainQuote
    {
        internal readonly RailPurchaseIssue Issue;
        internal readonly int Price, OperatingCost, Capacity;
        internal readonly float Length, Platform;

        internal RailTrainQuote(RailPurchaseIssue issue, int price = 0, int operating = 0,
            int capacity = 0, float length = 0, float platform = 0)
        {
            Issue = issue;
            Price = price;
            OperatingCost = operating;
            Capacity = capacity;
            Length = length;
            Platform = platform;
        }
    }

    internal static class TransportRules
    {
        internal static int RailWagonLimit(RailEngine engine) => engine switch
        {
            RailEngine.Light => 2,
            RailEngine.Standard => 4,
            RailEngine.Heavy => 6,
            _ => 0
        };

        internal static int PassengerOperations(RailEngine engine, int wagons, int length) =>
            (engine == RailEngine.Light ? 40 : engine == RailEngine.Standard ? 65 : 105) + 12 * wagons +
            (engine == RailEngine.Light ? 1 : engine == RailEngine.Standard ? 2 : 3) * length;

        internal static int RailTrainCost(RailEngine engine, int wagons, bool freight) =>
            (engine == RailEngine.Light ? 950 : engine == RailEngine.Standard ? 1650 : 2700) +
            wagons * (freight ? 245 : 315);

        internal const int CargoPerRailWagon = 3;
        internal const float ParallelRailSpacing = CityBuildRules.MetersPerCell;
        internal const float RailCarSpacing = 1.16f;
    }
}
