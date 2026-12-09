using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum TransitModeV2 : byte { Bus, Metro, Ferry, RailPassenger, RailFreight, Tram }

    public enum RailConsistIssue : byte
    {
        None = 0,
        RouteNotFound = 1,
        NotRailRoute = 2,
        InvalidLocomotive = 3,
        NoCars = 4,
        TooManyCars = 5,
        CarModeMismatch = 6,
        ExceedsPlatformLength = 7,
        InsufficientFunds = 8
    }

    public enum RailRoutePlanIssue : byte
    {
        None = 0,
        TooFewStops = 1,
        InvalidMode = 2,
        NoRailConnection = 3,
        TooManyStops = 4
    }

    [Serializable]
    public struct SavedYard
    {
        public SavedId Owner;
        public int Count;
    }

    // Player-editable public transport: road stops, routes of every mode and freight yards.
    // Bus routes list stop ids; the other modes list the station buildings they serve.
    public sealed class TransitSystemV2
    {
        public const int MaxStopsPerRoute = 12, MaxYardsPerOwner = 4, MaxRoutesPerMode = 16, MaxTargetVehicles = 12, MaxTicketPrice = 20;
        public const int RailYardCost = 850, PortYardCost = 2400, StopCost = 60;

        private struct RouteSettings
        {
            public bool IsLoop;
            public int TicketPrice;
            public bool HasCustomTicketPrice;
        }

        private readonly List<SavedBusStop> _stops;
        private readonly List<SavedTransitRoute> _routes;
        private readonly List<SavedYard> _yards;
        private readonly List<SavedTrainConsist> _consists;
        private readonly Dictionary<EntityId, RouteSettings> _routeSettings = new Dictionary<EntityId, RouteSettings>();
        private int _nextId;
        internal BuildingManagerV2 Buildings;

        public TransitSystemV2(SavedBusStop[] stops, SavedTransitRoute[] routes, SavedYard[] yards = null, SavedTrainConsist[] consists = null)
        {
            _stops = new List<SavedBusStop>(stops ?? Array.Empty<SavedBusStop>());
            _routes = new List<SavedTransitRoute>(routes ?? Array.Empty<SavedTransitRoute>());
            _yards = new List<SavedYard>(yards ?? Array.Empty<SavedYard>());
            _consists = new List<SavedTrainConsist>(consists ?? Array.Empty<SavedTrainConsist>());
            _nextId = 1048000;
            foreach (var stop in _stops) _nextId = Math.Max(_nextId, stop.Id.Index + 1);
            foreach (var route in _routes)
            {
                _nextId = Math.Max(_nextId, route.Id.Index + 1);
                if (route.IsLoop || route.HasCustomTicketPrice || route.TicketPrice > 0)
                {
                    _routeSettings[route.Id.Value] = new RouteSettings
                    {
                        IsLoop = route.IsLoop,
                        TicketPrice = Math.Clamp(route.TicketPrice, 0, MaxTicketPrice),
                        HasCustomTicketPrice = route.HasCustomTicketPrice || route.TicketPrice > 0
                    };
                }
            }
            foreach (var consist in _consists) _nextId = Math.Max(_nextId, consist.Id.Index + 1);
        }

        public int Version { get; private set; }
        public IReadOnlyList<SavedBusStop> Stops => _stops;
        public IReadOnlyList<SavedTransitRoute> Routes => _routes;
        public IReadOnlyList<SavedYard> Yards => _yards;
        public IReadOnlyList<SavedTrainConsist> Consists => _consists;
        public SavedBusStop[] StopArray() => _stops.ToArray();
        public SavedTransitRoute[] RouteArray()
        {
            var result = _routes.ToArray();
            for (int i = 0; i < result.Length; i++)
            {
                var id = result[i].Id.Value;
                if (_routeSettings.TryGetValue(id, out var settings))
                {
                    result[i].IsLoop = settings.IsLoop;
                    result[i].TicketPrice = settings.HasCustomTicketPrice ? settings.TicketPrice : 0;
                    result[i].HasCustomTicketPrice = settings.HasCustomTicketPrice;
                }
            }
            return result;
        }
        public SavedYard[] YardArray() => _yards.ToArray();
        public SavedTrainConsist[] ConsistArray() => _consists.ToArray();

        public static bool IsRoadTransit(TransitModeV2 mode) => mode == TransitModeV2.Bus || mode == TransitModeV2.Tram;

        public static int DefaultTicketPrice(TransitModeV2 mode) => mode switch
        {
            TransitModeV2.Bus => 2,
            TransitModeV2.Tram => 3,
            TransitModeV2.Metro => 4,
            TransitModeV2.Ferry => 3,
            TransitModeV2.RailPassenger => 5,
            _ => 0
        };

        public static int RouteCost(TransitModeV2 mode, int stops) => mode switch
        {
            TransitModeV2.Bus => 300 + 40 * stops,
            TransitModeV2.Tram => 900 + 180 * stops,
            TransitModeV2.Metro => 4000 + 900 * stops,
            TransitModeV2.Ferry => 1500 + 300 * stops,
            TransitModeV2.RailPassenger => 2500 + 500 * stops,
            _ => 2000 + 400 * stops
        };

        public static int MonthlyCost(TransitModeV2 mode, int stops) => RouteCost(mode, stops) / 20;

        public int CountRoutes(TransitModeV2 mode)
        {
            int count = 0;
            foreach (var route in _routes) if (route.Mode == (int)mode) count++;
            return count;
        }

        // Reuses a stop on the same edge within 12 m, otherwise creates one.
        public SavedId FindOrAddStop(EntityId edge, float distance, sbyte side, out bool created)
        {
            created = false;
            if (TryFindNearbyStop(edge, distance, side, out var existing)) return existing;
            var id = new SavedId(new EntityId(_nextId++, 1));
            _stops.Add(new SavedBusStop { Id = id, EdgeId = new SavedId(edge), Distance = distance, Side = side });
            created = true;
            Version++;
            return id;
        }

        internal bool TryFindNearbyStop(EntityId edge, float distance, sbyte side, out SavedId id)
        {
            foreach (var stop in _stops)
            {
                if (stop.EdgeId.Value != edge || stop.Side != side || Math.Abs(stop.Distance - distance) >= 12) continue;
                id = stop.Id;
                return true;
            }
            id = default;
            return false;
        }

        public bool HasStop(SavedId id)
        {
            foreach (var stop in _stops) if (Same(stop.Id, id)) return true;
            return false;
        }

        public bool TryGetStop(SavedId id, out SavedBusStop result)
        {
            foreach (var stop in _stops)
                if (Same(stop.Id, id)) { result = stop; return true; }
            result = default;
            return false;
        }

        public bool CanCreateRoute(TransitModeV2 mode, IReadOnlyList<SavedId> stops)
        {
            if (stops == null || stops.Count < 2 || stops.Count > MaxStopsPerRoute || CountRoutes(mode) >= MaxRoutesPerMode) return false;
            for (int i = 0; i < stops.Count; i++)
            {
                if (stops[i].Generation == 0 || (IsRoadTransit(mode) && !HasStop(stops[i]))) return false;
                for (int j = 0; j < i; j++) if (Same(stops[i], stops[j])) return false;
            }
            return true;
        }

        public bool TryCreateRoute(TransitModeV2 mode, IReadOnlyList<SavedId> stops, string name, out SavedId id)
        {
            id = default;
            if (!CanCreateRoute(mode, stops)) return false;
            var copy = new SavedId[stops.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = stops[i];
            id = new SavedId(new EntityId(_nextId++, 1));
            _routes.Add(new SavedTransitRoute { Id = id, Name = name ?? "", Mode = (int)mode, Stops = copy, ColorIndex = _routes.Count, TargetVehicles = 0 });
            Version++;
            return true;
        }

        public bool RemoveRoute(SavedId id)
        {
            for (int i = 0; i < _routes.Count; i++)
            {
                if (!Same(_routes[i].Id, id)) continue;
                _routes.RemoveAt(i);
                _routeSettings.Remove(id.Value);
                for (int j = _consists.Count - 1; j >= 0; j--)
                    if (Same(_consists[j].RouteId, id)) _consists.RemoveAt(j);
                Version++;
                return true;
            }
            return false;
        }

        public bool TryGetRoute(EntityId routeId, out SavedTransitRoute route)
        {
            for (int i = 0; i < _routes.Count; i++)
            {
                if (_routes[i].Id.Value == routeId)
                {
                    route = _routes[i];
                    return true;
                }
            }
            route = default;
            return false;
        }

        public bool IsRouteLoop(EntityId routeId) =>
            _routeSettings.TryGetValue(routeId, out var settings) && settings.IsLoop;

        public bool TrySetRouteLoop(EntityId routeId, bool isLoop)
        {
            if (!TryGetRoute(routeId, out _)) return false;
            _routeSettings.TryGetValue(routeId, out var settings);
            if (settings.IsLoop != isLoop)
            {
                settings.IsLoop = isLoop;
                _routeSettings[routeId] = settings;
                Version++;
            }
            return true;
        }

        public bool HasCustomRouteTicketPrice(EntityId routeId) =>
            _routeSettings.TryGetValue(routeId, out var settings) && settings.HasCustomTicketPrice;

        public int GetRouteTicketPrice(EntityId routeId)
        {
            if (_routeSettings.TryGetValue(routeId, out var settings) && settings.HasCustomTicketPrice)
                return settings.TicketPrice;
            if (TryGetRoute(routeId, out var route))
                return DefaultTicketPrice((TransitModeV2)route.Mode);
            return 0;
        }

        public bool TrySetRouteTicketPrice(EntityId routeId, int ticketPrice)
        {
            if (ticketPrice < 0 || ticketPrice > MaxTicketPrice) return false;
            if (!TryGetRoute(routeId, out var route)) return false;
            if ((TransitModeV2)route.Mode == TransitModeV2.RailFreight) return false;
            _routeSettings.TryGetValue(routeId, out var settings);
            if (!settings.HasCustomTicketPrice || settings.TicketPrice != ticketPrice)
            {
                settings.TicketPrice = ticketPrice;
                settings.HasCustomTicketPrice = true;
                _routeSettings[routeId] = settings;
                Version++;
            }
            return true;
        }

        public bool TrySetRouteColor(EntityId routeId, int colorIndex)
        {
            if (colorIndex < 0) return false;
            for (int i = 0; i < _routes.Count; i++)
            {
                if (_routes[i].Id.Value != routeId) continue;
                var route = _routes[i];
                if (route.ColorIndex != colorIndex)
                {
                    route.ColorIndex = colorIndex;
                    _routes[i] = route;
                    Version++;
                }
                return true;
            }
            return false;
        }

        public bool TrySetRouteVehicles(EntityId routeId, int targetVehicles)
        {
            if (targetVehicles < 0 || targetVehicles > MaxTargetVehicles) return false;
            for (int i = 0; i < _routes.Count; i++)
            {
                if (_routes[i].Id.Value != routeId) continue;
                var route = _routes[i];
                if (route.TargetVehicles != targetVehicles)
                {
                    route.TargetVehicles = targetVehicles;
                    _routes[i] = route;
                    Version++;
                }
                return true;
            }
            return false;
        }

        public bool RecordRouteStats(EntityId routeId, int ridership, int revenue)
        {
            for (int i = 0; i < _routes.Count; i++)
            {
                if (_routes[i].Id.Value != routeId) continue;
                var route = _routes[i];
                route.LastRidership = Math.Max(0, ridership);
                route.LastRevenue = Math.Max(0, revenue);
                _routes[i] = route;
                return true;
            }
            return false;
        }

        internal bool TryRemoveStop(SavedId id, out Func<bool> undo, out Func<bool> redo)
        {
            undo = redo = null;
            if (!TryGetStop(id, out _)) return false;
            undo = DetachStops(stop => Same(stop.Id, id));
            redo = () => DetachStops(stop => Same(stop.Id, id)) != null;
            return true;
        }

        internal bool TryRemoveRoute(SavedId id, out Func<bool> undo, out Func<bool> redo)
        {
            redo = null;
            undo = DetachRoutes(route => Same(route.Id, id));
            if (undo == null) return false;
            redo = () => RemoveRoute(id);
            return true;
        }

        internal Func<bool> DetachRoadStops(EntityId edge) => DetachStops(stop => stop.EdgeId.Value == edge);

        internal Func<bool> DetachStationRoutes(EntityId station) =>
            DetachRoutes(route => !IsRoadTransit((TransitModeV2)route.Mode) && UsesStop(route, new SavedId(station)));

        private static bool UsesStop(SavedTransitRoute route, SavedId stop)
        {
            foreach (var id in route.Stops ?? Array.Empty<SavedId>())
                if (Same(id, stop)) return true;
            return false;
        }

        private Func<bool> DetachStops(Predicate<SavedBusStop> match)
        {
            var removed = new List<(int Index, SavedBusStop Stop)>();
            for (int i = _stops.Count - 1; i >= 0; i--)
            {
                var stop = _stops[i];
                if (!match(stop)) continue;
                removed.Add((i, stop));
                _stops.RemoveAt(i);
            }
            if (removed.Count == 0) return null;
            var routes = DetachRoutes(route =>
            {
                if (!IsRoadTransit((TransitModeV2)route.Mode)) return false;
                foreach (var stop in removed)
                    if (UsesStop(route, stop.Stop.Id)) return true;
                return false;
            });
            Version++;
            return () =>
            {
                foreach (var entry in removed) if (HasStop(entry.Stop.Id)) return false;
                if (routes != null && !routes()) return false;
                for (int i = removed.Count - 1; i >= 0; i--)
                    _stops.Insert(Math.Min(removed[i].Index, _stops.Count), removed[i].Stop);
                Version++;
                return true;
            };
        }

        private Func<bool> DetachRoutes(Predicate<SavedTransitRoute> match)
        {
            var removed = new List<(int Index, SavedTransitRoute Route, bool HasSettings, RouteSettings Settings)>();
            var removedConsists = new List<(int Index, SavedTrainConsist Consist)>();
            for (int i = _routes.Count - 1; i >= 0; i--)
            {
                var route = _routes[i];
                if (!match(route)) continue;
                bool hasSettings = _routeSettings.TryGetValue(route.Id.Value, out var settings);
                if (hasSettings) _routeSettings.Remove(route.Id.Value);
                removed.Add((i, route, hasSettings, settings));
                _routes.RemoveAt(i);
                for (int j = _consists.Count - 1; j >= 0; j--)
                {
                    if (!Same(_consists[j].RouteId, route.Id)) continue;
                    removedConsists.Add((j, _consists[j]));
                    _consists.RemoveAt(j);
                }
            }
            if (removed.Count == 0) return null;
            Version++;
            return () =>
            {
                foreach (var entry in removed)
                    foreach (var route in _routes)
                        if (Same(route.Id, entry.Route.Id)) return false;
                for (int i = removed.Count - 1; i >= 0; i--)
                {
                    var entry = removed[i];
                    _routes.Insert(Math.Min(entry.Index, _routes.Count), entry.Route);
                    if (entry.HasSettings) _routeSettings[entry.Route.Id.Value] = entry.Settings;
                }
                for (int i = removedConsists.Count - 1; i >= 0; i--)
                    _consists.Insert(Math.Min(removedConsists[i].Index, _consists.Count), removedConsists[i].Consist);
                Version++;
                return true;
            };
        }

        public int YardCount(EntityId owner)
        {
            int attached = Buildings == null ? 0 :
                Buildings.CountExtensions(owner, BuildingExtensionKind.ContainerYard) +
                Buildings.CountExtensions(owner, BuildingExtensionKind.FreightPlatformWing);
            foreach (var yard in _yards) if (yard.Owner.Value == owner) return yard.Count + attached;
            return attached;
        }

        public bool AddYard(EntityId owner)
        {
            if (!owner.IsValid) return false;
            for (int i = 0; i < _yards.Count; i++)
            {
                if (_yards[i].Owner.Value != owner) continue;
                if (_yards[i].Count >= MaxYardsPerOwner) return false;
                var yard = _yards[i];
                yard.Count++;
                _yards[i] = yard;
                Version++;
                return true;
            }
            _yards.Add(new SavedYard { Owner = new SavedId(owner), Count = 1 });
            Version++;
            return true;
        }

        public bool RemoveYard(EntityId owner)
        {
            for (int i = 0; i < _yards.Count; i++)
            {
                if (_yards[i].Owner.Value != owner) continue;
                var yard = _yards[i];
                if (--yard.Count <= 0) _yards.RemoveAt(i); else _yards[i] = yard;
                Version++;
                return true;
            }
            return false;
        }

        // Freight trains gain two cars per yard at either end, capped for the iPhone 11 budget.
        public int FreightCars(EntityId from, EntityId to) => Math.Min(12, 4 + 2 * (YardCount(from) + YardCount(to)));

        public float ShortestPlatformLength(EntityId routeId)
        {
            if (!TryGetRoute(routeId, out var route) || route.Stops == null || route.Stops.Length == 0 || Buildings == null)
                return float.PositiveInfinity;
            float shortest = float.PositiveInfinity;
            for (int i = 0; i < route.Stops.Length; i++)
            {
                if (!Buildings.TryGet(route.Stops[i].Value, out var station)) continue;
                float len = BuildingRules.RailPlatformLength(station.Model);
                if (len > 0f && len < shortest) shortest = len;
            }
            return shortest;
        }

        public bool CanAddConsist(EntityId routeId, RailStockId locomotive, IReadOnlyList<RailStockId> cars, out RailConsistIssue issue)
        {
            issue = RailConsistIssue.None;
            if (!TryGetRoute(routeId, out var route)) { issue = RailConsistIssue.RouteNotFound; return false; }
            var mode = (TransitModeV2)route.Mode;
            if (mode != TransitModeV2.RailPassenger && mode != TransitModeV2.RailFreight && mode != TransitModeV2.Metro)
            {
                issue = RailConsistIssue.NotRailRoute;
                return false;
            }
            if (!RailStockCatalog.IsLocomotive(locomotive))
            {
                issue = RailConsistIssue.InvalidLocomotive;
                return false;
            }
            if (cars == null || cars.Count <= 0)
            {
                issue = RailConsistIssue.NoCars;
                return false;
            }
            int maxCars = Math.Min(RailStockCatalog.MaxCarsPerTrain, RailStockCatalog.MaxCars(locomotive));
            if (cars.Count > maxCars)
            {
                issue = RailConsistIssue.TooManyCars;
                return false;
            }
            for (int i = 0; i < cars.Count; i++)
            {
                if (!RailStockCatalog.IsCarAllowedForMode(mode, cars[i]))
                {
                    issue = RailConsistIssue.CarModeMismatch;
                    return false;
                }
            }
            float shortestPlatform = ShortestPlatformLength(routeId);
            if (float.IsFinite(shortestPlatform) && RailStockCatalog.ComputeTrainLength(locomotive, cars) > shortestPlatform)
            {
                issue = RailConsistIssue.ExceedsPlatformLength;
                return false;
            }
            return true;
        }

        public bool TryAddConsist(EntityId routeId, RailStockId locomotive, IReadOnlyList<RailStockId> cars, out SavedId consistId)
            => TryAddConsist(routeId, locomotive, cars, out consistId, out _);

        public bool TryAddConsist(EntityId routeId, RailStockId locomotive, IReadOnlyList<RailStockId> cars,
            out SavedId consistId, out RailConsistIssue issue)
        {
            consistId = default;
            if (!CanAddConsist(routeId, locomotive, cars, out issue)) return false;
            var copy = new RailStockId[cars.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = cars[i];
            consistId = new SavedId(new EntityId(_nextId++, 1));
            _consists.Add(new SavedTrainConsist
            {
                Id = consistId,
                Locomotive = locomotive,
                Cars = copy,
                RouteId = new SavedId(routeId)
            });
            Version++;
            return true;
        }

        public bool TryGetConsist(SavedId consistId, out SavedTrainConsist consist)
        {
            for (int i = 0; i < _consists.Count; i++)
            {
                if (Same(_consists[i].Id, consistId))
                {
                    consist = _consists[i];
                    return true;
                }
            }
            consist = default;
            return false;
        }

        public void GetConsistsForRoute(EntityId routeId, List<SavedTrainConsist> results)
        {
            results.Clear();
            for (int i = 0; i < _consists.Count; i++)
                if (_consists[i].RouteId.Value == routeId)
                    results.Add(_consists[i]);
        }

        public bool TrySellConsist(SavedId consistId, out int refund)
        {
            refund = 0;
            for (int i = 0; i < _consists.Count; i++)
            {
                if (!Same(_consists[i].Id, consistId)) continue;
                var consist = _consists[i];
                refund = RailStockCatalog.ComputeTrainSellRefund(consist.Locomotive, consist.Cars);
                _consists.RemoveAt(i);
                Version++;
                return true;
            }
            return false;
        }

        public bool TryBuildRailRouteWithIntermediates(
            RailNetworkV2 rails,
            Func<EntityId, EntityId> resolveStationNode,
            IReadOnlyList<EntityId> pickedStations,
            TransitModeV2 mode,
            List<SavedId> resolvedStops,
            List<Vec3> previewPoints,
            out RailRoutePlanIssue issue)
        {
            var outputStops = resolvedStops ?? new List<SavedId>();
            outputStops.Clear();
            previewPoints?.Clear();

            if (mode != TransitModeV2.RailPassenger && mode != TransitModeV2.RailFreight && mode != TransitModeV2.Metro)
            {
                issue = RailRoutePlanIssue.InvalidMode;
                return false;
            }
            if (pickedStations == null || pickedStations.Count < 2)
            {
                issue = RailRoutePlanIssue.TooFewStops;
                return false;
            }
            if (rails == null || Buildings == null)
            {
                issue = RailRoutePlanIssue.NoRailConnection;
                return false;
            }

            var nodeResolver = resolveStationNode ?? (id => FallbackStationNode(rails, Buildings, id));
            var allBuildingIds = new List<EntityId>();
            Buildings.CopyIds(allBuildingIds);
            var nodeToStation = new Dictionary<EntityId, EntityId>();
            for (int i = 0; i < allBuildingIds.Count; i++)
            {
                var bid = allBuildingIds[i];
                if (!Buildings.TryGet(bid, out var b) || !IsEligibleRailStop(b.Model, mode)) continue;
                var sNode = nodeResolver(bid);
                if (!sNode.IsValid) continue;
                var primary = rails.PrimaryPlatformNode(sNode);
                if (!nodeToStation.ContainsKey(primary))
                    nodeToStation.Add(primary, bid);
            }

            var segEdges = new List<RailEdge>();
            var segForward = new List<bool>();
            var segNodes = new List<EntityId>();

            for (int i = 0; i < pickedStations.Count - 1; i++)
            {
                var stationA = pickedStations[i];
                var stationB = pickedStations[i + 1];
                if (!Buildings.TryGet(stationA, out var bA) || !IsEligibleRailStop(bA.Model, mode) ||
                    !Buildings.TryGet(stationB, out var bB) || !IsEligibleRailStop(bB.Model, mode))
                {
                    issue = RailRoutePlanIssue.NoRailConnection;
                    return false;
                }

                var nodeA = nodeResolver(stationA);
                var nodeB = nodeResolver(stationB);
                if (!nodeA.IsValid || !nodeB.IsValid ||
                    !rails.TryFindShortestPath(nodeA, nodeB, segEdges, segForward, segNodes))
                {
                    issue = RailRoutePlanIssue.NoRailConnection;
                    return false;
                }

                AddUniqueStop(outputStops, stationA);

                for (int n = 1; n < segNodes.Count - 1; n++)
                {
                    var primary = rails.PrimaryPlatformNode(segNodes[n]);
                    if (nodeToStation.TryGetValue(primary, out var midStation) &&
                        midStation != stationA && midStation != stationB)
                    {
                        AddUniqueStop(outputStops, midStation);
                    }
                }

                if (previewPoints != null)
                {
                    for (int e = 0; e < segEdges.Count; e++)
                    {
                        var curve = segEdges[e].Curve;
                        bool fwd = segForward[e];
                        int steps = Math.Clamp((int)Math.Ceiling(curve.Length / 8f), 2, 16);
                        for (int s = 0; s <= steps; s++)
                        {
                            if (s == 0 && previewPoints.Count > 0) continue;
                            float t = fwd ? (float)s / steps : 1f - (float)s / steps;
                            previewPoints.Add(curve.Evaluate(t));
                        }
                    }
                }
            }

            AddUniqueStop(outputStops, pickedStations[pickedStations.Count - 1]);

            if (outputStops.Count > MaxStopsPerRoute)
            {
                issue = RailRoutePlanIssue.TooManyStops;
                return false;
            }

            issue = RailRoutePlanIssue.None;
            return true;
        }

        private static bool IsEligibleRailStop(BuildingModel model, TransitModeV2 mode) => mode switch
        {
            TransitModeV2.RailFreight => BuildingRules.IsRailStation(model) || model == BuildingModel.CargoPort,
            TransitModeV2.RailPassenger => BuildingRules.IsRailStation(model),
            TransitModeV2.Metro => model == BuildingModel.MetroStation,
            _ => false
        };

        private static void AddUniqueStop(List<SavedId> stops, EntityId stationId)
        {
            var saved = new SavedId(stationId);
            for (int i = 0; i < stops.Count; i++)
                if (Same(stops[i], saved)) return;
            stops.Add(saved);
        }

        private static EntityId FallbackStationNode(RailNetworkV2 rails, BuildingManagerV2 buildings, EntityId stationId)
        {
            if (!buildings.TryGet(stationId, out var b)) return default;
            var nodeIds = new List<EntityId>();
            rails.CopyNodeIds(nodeIds);
            var box = Obb2D.FromAngle(b.Footprint.Center, b.Footprint.HalfWidth + 4f, b.Footprint.HalfDepth + 4f, -b.YawRadians);
            if (b.Model == BuildingModel.MetroStation)
            {
                var underground = FindFallbackNodeOnLayer(rails, nodeIds, box, b.Position.Y + RailNetworkV2.UndergroundDepthMeters, 6f, true);
                if (underground.IsValid) return underground;
            }
            return FindFallbackNodeOnLayer(rails, nodeIds, box, b.Position.Y, 4f, false);
        }

        private static EntityId FindFallbackNodeOnLayer(RailNetworkV2 rails, List<EntityId> nodeIds, Obb2D box,
            float targetY, float maxDeltaY, bool underground)
        {
            EntityId best = default;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < nodeIds.Count; i++)
            {
                if (!rails.TryGetNode(nodeIds[i], out var node) || node.IsUnderground != underground) continue;
                var pt = new Vec2(node.Position.X, node.Position.Z);
                float d = Vec2.DistanceSq(pt, box.Center);
                if (!box.ContainsPoint(pt) || d >= nearest || Math.Abs(node.Position.Y - targetY) > maxDeltaY) continue;
                best = nodeIds[i];
                nearest = d;
            }
            return best;
        }

        private static bool Same(SavedId a, SavedId b) => a.Index == b.Index && a.Generation == b.Generation;
    }
}
