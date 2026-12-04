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

    public sealed partial class CitySimulation
    {
        private const int RailStockSchemaVersion = 45;
        private const int RailSecondConsistSchemaVersion = RailForkliftSchemaVersion + 1;
        internal const float RailCarSpacing = TransportRules.RailCarSpacing;
        internal const int CargoPerRailWagon = TransportRules.CargoPerRailWagon;

        internal static int RailWagonLimit(RailEngine engine) => engine switch
        {
            RailEngine.Light => 2,
            RailEngine.Standard => 4,
            RailEngine.Heavy => 6,
            _ => 0
        };

        internal static int RailTrainCapacity(RailEngine engine, int wagons, bool freight) =>
            engine == RailEngine.Legacy ? freight ? RailFreightCapacity : RailPassengerCapacity :
            engine == RailEngine.None ? 0 : wagons * (freight ? CargoPerRailWagon : 40);

        internal static int RailTrainOperations(RailEngine engine, int wagons, bool freight, int length) => engine switch
        {
            RailEngine.None => 0,
            RailEngine.Legacy => (freight ? 90 : 155) + 2 * length,
            RailEngine.Light => 40 + 12 * wagons + length,
            RailEngine.Standard => 65 + 12 * wagons + 2 * length,
            _ => 105 + 12 * wagons + 3 * length
        };

        private static int RailTrainCost(RailEngine engine, int wagons, bool freight) =>
            (engine == RailEngine.Light ? 950 : engine == RailEngine.Standard ? 1650 : 2700) +
            wagons * (freight ? 245 : 315);

        internal RailTrainQuote QuoteRailTrain(int station, int routeId, RailEngine engine, int wagons, bool extra = false)
        {
            RefreshRailRoutes();
            var route = _railRoutes.Find(candidate => candidate.Id == routeId);
            if (route?.Path == null || !IsRailStation(station) || !RailRouteStopsAt(route, station))
                return new RailTrainQuote(RailPurchaseIssue.Route);
            if (extra && route.Engine == RailEngine.None) return new RailTrainQuote(RailPurchaseIssue.FirstTrain);
            RailPath path = route.Path;
            if (extra)
            {
                path = route.SecondPath;
                if (path == null)
                {
                    if (route.SecondQuoteVersion != _railRouteVersion)
                    {
                        TryPlanRailPath(route.Stations, out route.SecondQuote, route.Path);
                        route.SecondQuoteVersion = _railRouteVersion;
                    }
                    path = route.SecondQuote;
                    if (path == null) return new RailTrainQuote(RailPurchaseIssue.SecondTrack);
                }
            }
            if (wagons < 1 || wagons > RailWagonLimit(engine))
                return new RailTrainQuote(RailPurchaseIssue.Wagons);

            float length = (wagons + 1) * RailCarSpacing;
            float platform = float.PositiveInfinity;
            foreach (int stop in route.Stations)
            {
                CityCell cell = _cells[stop / GridSize, stop % GridSize];
                platform = Math.Min(platform, cell.RailStationFacing == RoadConnections.None ? 3.55f : 11.6f);
            }
            int cost = RailTrainCost(engine, wagons, route.Freight);
            int capacity = RailTrainCapacity(engine, wagons, route.Freight);
            int operation = RailTrainOperations(engine, wagons, route.Freight, path.Length);
            RailPurchaseIssue issue = length > platform ? RailPurchaseIssue.Platform :
                RailTrainLoad(route.Id, extra ? (byte)1 : (byte)0) != 0 ? RailPurchaseIssue.CargoOnTrain :
                IsBankrupt || Money < cost ? RailPurchaseIssue.Funds : RailPurchaseIssue.Ready;
            return new RailTrainQuote(issue, cost, operation, capacity, length, platform);
        }

        internal bool TryBuyRailTrain(int station, int routeId, RailEngine engine, int wagons, bool extra = false)
        {
            var quote = QuoteRailTrain(station, routeId, engine, wagons, extra);
            if (quote.Issue != RailPurchaseIssue.Ready) return false;
            var route = _railRoutes.Find(candidate => candidate.Id == routeId);
            if (_undoSteps.Count == MaxUndoSteps) _undoSteps.RemoveAt(0);
            _undoSteps.Add(new UndoStep
            {
                RailPurchase = route, ExtraRailPurchase = extra, Spent = quote.Price,
                PriorRailEngine = extra ? route.SecondEngine : route.Engine,
                PriorRailWagons = extra ? route.SecondWagons : route.Wagons
            });
            Money -= quote.Price;
            SetRailTrain(route, engine, (byte)wagons, extra);
            return true;
        }

        private bool UndoRailTrain(UndoStep step)
        {
            SetRailTrain(step.RailPurchase, step.PriorRailEngine, step.PriorRailWagons, step.ExtraRailPurchase);
            Money += step.Spent;
            return true;
        }

        private void SetRailTrain(RailRoute route, RailEngine engine, byte wagons, bool extra)
        {
            if (extra)
            {
                route.SecondEngine = engine;
                route.SecondWagons = wagons;
                _railDirty = true;
            }
            else
            {
                route.Engine = engine;
                route.Wagons = wagons;
            }
            _railRouteVersion++;
            InvalidateTraffic();
        }

        internal static bool RailRouteStopsAt(RailRoute route, int station)
        {
            foreach (int stop in route.Stations)
                if (stop == station) return true;
            return false;
        }

        private RailEngine InitialRailEngine(int[] stations)
        {
            foreach (int station in stations)
                if (_cells[station / GridSize, station % GridSize].RailStationLayout != 0) return RailEngine.None;
            return RailEngine.Legacy;
        }
    }
}
