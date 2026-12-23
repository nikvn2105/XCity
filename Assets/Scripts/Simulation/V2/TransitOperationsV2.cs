using System;
using System.Collections.Generic;

namespace XCity.V2
{
    internal enum BusDepotStatus : byte { Assigned, NoDepot, Waiting }

    internal sealed class TransitOperationsV2
    {
        internal const int BusCapacity = 40;
        internal const int TramCapacity = 80;
        internal const int MetroCarCapacity = 40;
        internal const int MetroCars = 3;
        internal const int MetroCapacity = MetroCars * MetroCarCapacity;

        private enum YardPhase : byte { None, Leaving, Returning }

        private sealed class RouteGroup
        {
            internal SavedTransitRoute Route;
            internal readonly List<Service> Units = new List<Service>();
            internal int TotalRidership, TotalRevenue;
            internal int CarTripsShiftedToBus;
            internal BusLeg[] BusLegs = Array.Empty<BusLeg>();
        }

        private sealed class BusLeg
        {
            internal double ServedUntil;
            internal readonly Queue<BusReservation> Reservations = new Queue<BusReservation>(BusCapacity);
        }

        internal sealed class BusTrip
        {
            internal int Version;
            internal bool Pending;
            internal ResidentTripV2 Resident;
            internal EntityId Walker;
            internal int GoalNode;
            internal byte Archetype;
            internal float Speed;
            internal CitizenSimulationV2 Walkers;
            internal double WaitingUntil;

            internal void Cancel()
            {
                Version++;
                Pending = false;
                if (Walker.IsValid) Walkers.Remove(Walker);
            }
        }

        private readonly struct BusReservation
        {
            internal readonly int Destination;
            internal readonly double Expires;

            private readonly BusTrip _trip;
            private readonly int _version;
            internal BusTrip Trip => _trip;

            internal BusReservation(int destination, double expires, BusTrip trip)
                => (Destination, Expires, _trip, _version) = (destination, expires, trip, trip.Version);

            internal bool Active => _trip.Pending && _trip.Version == _version;

            internal void Finish(bool delivered = false)
            {
                if (_trip.Version != _version) return;
                _trip.Pending = false;
                if (!delivered && _trip.Walker.IsValid) _trip.Walkers.Remove(_trip.Walker);
            }
        }

        private readonly struct ShiftedBusRider
        {
            internal readonly BusReservation Reservation;
            internal readonly int Fare;
            internal readonly bool Free;
            internal readonly EntityId Sponsor;

            internal ShiftedBusRider(BusReservation reservation, int fare, bool free, EntityId sponsor)
                => (Reservation, Fare, Free, Sponsor) = (reservation, fare, free, sponsor);
        }

        private sealed class Service
        {
            internal RouteGroup Group;
            internal SavedTransitRoute Route;
            internal EntityId Vehicle;
            internal int Stop, Next, Payload, FareRevenue, FareSubsidy;
            internal EntityId SubsidyDistrict;
            internal int Direction = 1;
            internal float DepartureDelay;
            internal bool HasConsist;
            internal SavedTrainConsist Consist;
            // Buses: the depot that owns the route's bus, whether the bus waits parked between legs, and where it is.
            internal EntityId Depot;
            internal bool Docked, Homebound;
            internal YardPhase Yard;
            internal Vec3 GatePoint, YardEnd, AisleGate, AisleBay;
            internal EntityId BayOwner;
            internal int BayIndex, YardLeg;
            internal bool AtDepot, MetricYard, CrossingYard;
            internal LaneId DepartureLane;
            internal float DepartureDistance;
            internal Vec3 Position, Forward = new Vec3(1, 0, 0);
            internal byte BusVariant;
            internal List<ShiftedBusRider> ShiftedRiders;
            internal int Onboard => Payload + (ShiftedRiders?.Count ?? 0);
        }

        private sealed class StopQueue
        {
            internal EntityId StopId;
            internal TransitModeV2 Mode;
            internal Vec3 WaitAnchor;
            internal Vec3 Facing = new Vec3(0, 0, 1);
            internal Vec3 Tangent = new Vec3(1, 0, 0);
            internal int SidewalkNode = -1;
            internal float CurbReach = 1f;
            internal float PriceElasticity = 1f;
            internal int WaitingCount;
            internal int MaxWaiting;
            internal float SpawnTimer;
            internal bool Active;
            internal readonly List<EntityId> ApproachingWalkers = new List<EntityId>(16);
            internal readonly List<EntityId> WaitingWalkers = new List<EntityId>(16);
            internal readonly List<EntityId> RouteIds = new List<EntityId>(4);
            internal readonly List<StopQueue> TransferTargets = new List<StopQueue>(4);

            internal void Reset(EntityId stopId, TransitModeV2 mode, int maxWaiting)
            {
                StopId = stopId;
                Mode = mode;
                WaitAnchor = default;
                Facing = new Vec3(0, 0, 1);
                Tangent = new Vec3(1, 0, 0);
                SidewalkNode = -1;
                PriceElasticity = 1f;
                WaitingCount = 0;
                MaxWaiting = maxWaiting;
                SpawnTimer = 0f;
                Active = true;
                ApproachingWalkers.Clear();
                WaitingWalkers.Clear();
                RouteIds.Clear();
                TransferTargets.Clear();
            }
        }

        private const float CatchmentRadius = 100, StopDwellSeconds = 8, StopOvershoot = 10;
        private const float BusServiceRecencySeconds = 180f;
        private const float BusModeShiftWalkRadius = 160f;
        internal const float RailStationDwellSeconds = 20f;
        internal const float HubTransferMaxDistanceMeters = 80f;
        private const int HubTransferSharePercent = 35;
        private const int RailDefaultMaxWaiting = 240;
        private const int MaxVisibleWaitingPerStop = 12;
        private const int MaxTransitWalkers = 192;
        private const int MaxAlightingVisualsPerArrival = 6;
        internal const int MaxTotalCitizensForAlighting = 320;
        private const float BusSpawnInterval = 2.0f;
        private const float TramSpawnInterval = 1.6f;
        private const float MetroSpawnInterval = 1.5f;
        private const float RailSpawnInterval = 1.2f;

        private enum RegionalTrainPhase : byte { Arriving, Dwelling, Departing }

        private sealed class RegionalTrainService
        {
            internal EntityId GateNode;
            internal EntityId StationId;
            internal EntityId StationNode;
            internal EntityId TrainId;
            internal RegionalTrainPhase Phase;
            internal float DwellTimer;
            internal int Passengers;
        }

        private const int MaxRegionalTrains = 4;
        private const float RegionalTrainDayInterval = 12f;
        private const float RegionalTrainNightInterval = 25f;
        private const float RegionalTrainSpeedMps = 22f;
        private const int RegionalTrainCars = 3;

        private readonly RestoredCityV2 _city;
        private readonly Dictionary<EntityId, RouteGroup> _services = new Dictionary<EntityId, RouteGroup>();
        private readonly Dictionary<EntityId, StopQueue> _stopQueues = new Dictionary<EntityId, StopQueue>(32);
        private readonly Stack<StopQueue> _stopQueuePool = new Stack<StopQueue>(16);
        private readonly List<StopQueue> _activeStopsScratch = new List<StopQueue>(32);
        private readonly List<int> _sidewalkPathScratch = new List<int>(64);
        private readonly List<EntityId> _nearby = new List<EntityId>(64);
        private readonly List<EntityId> _candidateBuildings = new List<EntityId>(64);
        private readonly List<EntityId> _removed = new List<EntityId>(16);
        private readonly List<EntityId> _removedStops = new List<EntityId>(16);
        private readonly List<Service> _retiring = new List<Service>();
        private readonly List<EntityId> _yardModules = new List<EntityId>();
        private readonly List<EntityId> _depots = new List<EntityId>();
        private readonly List<LaneId> _path = new List<LaneId>();
        private readonly List<SavedTrainConsist> _consistsBuffer = new List<SavedTrainConsist>(8);
        private readonly List<RegionalTrainService> _regionalTrains = new List<RegionalTrainService>(MaxRegionalTrains);
        private readonly Stack<RegionalTrainService> _regionalTrainPool = new Stack<RegionalTrainService>(MaxRegionalTrains);
        private readonly List<EntityId> _railGateNodes = new List<EntityId>(8);
        private readonly List<(EntityId StationId, EntityId StationNode, EntityId GateNode, bool IsLarge)> _regionalStations =
            new List<(EntityId, EntityId, EntityId, bool)>(8);
        private (int Rails, int Buildings, int Terrain) _regionalRailVersion = (-1, -1, -1);
        private float _regionalSpawnTimer;
        private int _regionalStationCursor;
        private int _regionalPassengersArrived, _regionalPassengersDeparted;
        private int _regionalTrainArrivals, _regionalTrainDepartures;
        private readonly int[] _delivered = new int[6];
        private VehicleSimulationV2 _fleet;
        private FreightLogisticsV2 _freight;
        private CitizenSimulationV2 _walkers;
        private int _version = -1;
        private readonly Dictionary<(EntityId Stop, bool Road), Vec2> _servedStops =
            new Dictionary<(EntityId, bool), Vec2>();
        private (int Routes, int Roads, int Rails, int Terrain) _serviceCoverageVersion;
        private uint _rng = 0x7BA1517u;
        private int _totalAlightedPedestriansSpawned;
        private int _totalHubTransfers;
        private int _activeHubStopCount;
        private int _nonBusHubStopCount, _nonBusHubTransfers;
        private double _serviceTime;
        private bool _busRunsAtCurrentTime;

        internal TransitOperationsV2(RestoredCityV2 city)
        {
            _city = city;
            city.Economy.TransitOperations = this;
        }

        private (int, int, int, int) ServiceCoverageVersion =>
            (_city.Transit.Version, _city.Roads.Version, _city.Rails.Version, _city.Terrain.Version);

        private void RecordPassengerLeg(EntityId from, Vec2 fromPos, EntityId to, Vec2 toPos, bool road)
        {
            // Confirm the stop pair only after dispatch succeeds. Keep coverage between departures,
            // including overnight, and discard it when the network that was used changes.
            var version = ServiceCoverageVersion;
            if (_serviceCoverageVersion != version)
            {
                _servedStops.Clear();
                _serviceCoverageVersion = version;
            }
            _servedStops[(from, road)] = fromPos;
            _servedStops[(to, road)] = toPos;
        }

        internal bool ServesHome(EntityId district, Vec2 home, bool citywide = false)
        {
            if (_serviceCoverageVersion != ServiceCoverageVersion) return false;
            var districts = _city.Districts;
            foreach (var stop in _servedStops)
            {
                if ((home - stop.Value).LengthSq > CatchmentRadius * CatchmentRadius) continue;
                if (!stop.Key.Road && !_city.Buildings.TryGet(stop.Key.Stop, out _)) continue;
                if (citywide || (districts != null && districts.TryFindDistrictAt(stop.Value, out var servedDistrict) && servedDistrict == district))
                    return true;
            }
            return false;
        }

        internal int Delivered(TransitModeV2 mode) => _delivered[(int)mode];
        internal int TotalAlightedPedestriansSpawned => _totalAlightedPedestriansSpawned;
        internal int TotalHubTransfers => _totalHubTransfers;
        internal int ActiveHubStopCount => _activeHubStopCount;
        internal int RegionalTrainCount => _regionalTrains.Count;
        internal int RegionalPassengersArrived => _regionalPassengersArrived;
        internal int RegionalPassengersDeparted => _regionalPassengersDeparted;
        internal int RegionalTrainArrivals => _regionalTrainArrivals;
        internal int RegionalTrainDepartures => _regionalTrainDepartures;

        internal int RouteCarTripsShiftedToBus(EntityId routeId) =>
            _services.TryGetValue(routeId, out var group) ? group.CarTripsShiftedToBus : 0;

        internal void GetNonBusRoadDemand(out int hubs, out int riders)
        {
            hubs = _nonBusHubStopCount;
            riders = _nonBusHubTransfers + Delivered(TransitModeV2.Tram) + RegionalTrainCount * 30;
            foreach (var queue in _stopQueues.Values)
                if (queue.Mode != TransitModeV2.Bus) riders += queue.WaitingCount;
            foreach (var group in _services.Values)
            {
                if (group.Route.Mode == (int)TransitModeV2.Bus || group.Route.Mode == (int)TransitModeV2.RailFreight) continue;
                for (int i = 0; i < group.Units.Count; i++) riders += group.Units[i].Payload;
            }
        }

        internal bool TryShiftCarTripToBus(Vec2 origin, Vec2 destination, List<LaneId> carPath, BusTrip trip)
        {
            if (carPath.Count == 0 || trip.Pending) return false;
            if (!FindBusTrip(origin, destination, resident: false, out var leg, out _, out int stop, out _)) return false;
            Reserve(leg, stop, trip);
            return true;
        }

        internal BusTrip TryStartResidentBusTrip(in ResidentTripV2 profile, Vec2 origin, Vec2 destination,
            int startNode, int goalNode, byte archetype, float speed)
        {
            if (_walkers == null || startNode < 0 || goalNode < 0 || _walkers.Citizens.Count >= MaxTotalCitizensForAlighting ||
                !FindBusTrip(origin, destination, resident: true, out var leg, out var board, out int stop, out var alight) ||
                !_walkers.CanWalk(alight.SidewalkNode, goalNode))
                return null;
            var waiting = ComputeWaitingSlot(board, board.WaitingWalkers.Count + board.ApproachingWalkers.Count + leg.Reservations.Count);
            var walker = _walkers.SpawnToTransitStop(startNode, board.SidewalkNode, board.StopId,
                waiting, board.Facing, archetype, speed, profile);
            if (!walker.IsValid) return null;
            var trip = new BusTrip
            {
                Resident = profile, Walker = walker, GoalNode = goalNode,
                Archetype = archetype, Speed = speed, Walkers = _walkers, WaitingUntil = _serviceTime + BusServiceRecencySeconds
            };
            Reserve(leg, stop, trip);
            return trip;
        }

        internal void ExpireResidentWait(BusTrip trip)
        {
            if (trip.Pending && trip.Walker.IsValid && trip.WaitingUntil <= _serviceTime) trip.Cancel();
        }

        private void Reserve(BusLeg leg, int stop, BusTrip trip)
        {
            trip.Version++;
            trip.Pending = true;
            leg.Reservations.Enqueue(new BusReservation(stop, _serviceTime + BusServiceRecencySeconds, trip));
        }

        private bool FindBusTrip(Vec2 origin, Vec2 destination, bool resident,
            out BusLeg bestLeg, out StopQueue bestBoard, out int bestDestination, out StopQueue bestAlight)
        {
            bestLeg = null;
            bestBoard = null;
            bestAlight = null;
            bestDestination = -1;
            if (!_busRunsAtCurrentTime || _version != _city.Transit.Version || _fleet?.IsCurrent != true) return false;
            const float radiusSq = BusModeShiftWalkRadius * BusModeShiftWalkRadius;
            float directDistance = Vec2.Distance(origin, destination);
            float bestWalk = directDistance;
            foreach (var group in _services.Values)
            {
                if (group.BusLegs.Length == 0) continue;
                var stops = group.Route.Stops;
                bool loop = _city.Transit.IsRouteLoop(group.Route.Id.Value);
                for (int start = 0; start < stops.Length; start++)
                {
                    if (!_stopQueues.TryGetValue(stops[start].Value, out var board) || resident && board.SidewalkNode < 0) continue;
                    var boardPosition = Flat(board.WaitAnchor);
                    float walkToBoard = (origin - boardPosition).LengthSq;
                    if (walkToBoard > radiusSq) continue;
                    for (int direction = 1; direction >= (loop ? 1 : -1); direction -= 2)
                    {
                        var boardingLeg = group.BusLegs[BusLegIndex(start, direction)];
                        ExpireReservations(boardingLeg);
                        if (boardingLeg.Reservations.Count >= BusCapacity) continue;
                        int from = start;
                        for (int step = 1; step < stops.Length; step++)
                        {
                            int next = NextBusStop(from, direction, stops.Length, loop);
                            if ((uint)next >= (uint)stops.Length) break;
                            var leg = group.BusLegs[BusLegIndex(from, direction)];
                            if (leg.ServedUntil <= _serviceTime) break;
                            from = next;
                            if (!_stopQueues.TryGetValue(stops[next].Value, out var alight) || resident && alight.SidewalkNode < 0) continue;
                            var alightPosition = Flat(alight.WaitAnchor);
                            float walkFromAlight = (destination - alightPosition).LengthSq;
                            if (walkFromAlight > radiusSq) continue;
                            float walk = MathF.Sqrt(walkToBoard) + MathF.Sqrt(walkFromAlight);
                            if (walk >= bestWalk) continue;
                            bestWalk = walk;
                            bestLeg = boardingLeg;
                            bestBoard = board;
                            bestAlight = alight;
                            bestDestination = next;
                        }
                    }
                }
            }
            return bestLeg != null;
        }

        private void ExpireReservations(BusLeg leg)
        {
            while (leg.Reservations.TryPeek(out var rider) && (rider.Expires <= _serviceTime || !rider.Active))
                leg.Reservations.Dequeue().Finish();
        }

        private BusLeg DepartureBusLeg(Service service, int next) =>
            service.Group.BusLegs[BusLegIndex(service.Stop,
                next > service.Stop || _city.Transit.IsRouteLoop(service.Route.Id.Value) ? 1 : -1)];

        private void BoardShiftedRiders(Service service, Vec2 origin, int fare)
        {
            if (!_busRunsAtCurrentTime) return;
            var leg = DepartureBusLeg(service, service.Next);
            ExpireReservations(leg);
            int candidates = leg.Reservations.Count;
            while (candidates-- > 0 && service.Onboard < BusCapacity && leg.Reservations.TryDequeue(out var rider))
            {
                if (!rider.Active) continue;
                if (rider.Expires <= _serviceTime)
                {
                    rider.Finish();
                    continue;
                }
                var stopId = service.Route.Stops[rider.Destination].Value;
                if (!_stopQueues.TryGetValue(stopId, out var stop))
                {
                    rider.Finish();
                    continue;
                }
                var trip = rider.Trip;
                if (trip.Resident.ResidentId != 0)
                {
                    if (!_walkers.IsAlive(trip.Walker))
                    {
                        rider.Finish();
                        continue;
                    }
                    if (!_stopQueues.TryGetValue(service.Route.Stops[service.Stop].Value, out var board) ||
                        !_walkers.BeginBoarding(trip.Walker, DoorPoint(board, service.Position, service.Vehicle.IsValid, 0)))
                    {
                        leg.Reservations.Enqueue(rider);
                        continue;
                    }
                    trip.Walker = default;
                }
                bool free = TryGetFreeTransitSponsor(origin, Flat(stop.WaitAnchor), out var sponsor);
                service.ShiftedRiders.Add(new ShiftedBusRider(rider, fare, free, sponsor));
            }
        }

        private static void ClearReservations(BusLeg leg)
        {
            leg.ServedUntil = 0;
            while (leg.Reservations.TryDequeue(out var reservation)) reservation.Finish();
        }

        private static void ClearShiftedRiders(Service service)
        {
            if (service.ShiftedRiders == null) return;
            foreach (var rider in service.ShiftedRiders) rider.Reservation.Finish();
            service.ShiftedRiders.Clear();
        }

        private static int BusLegIndex(int stop, int direction) => stop * 2 + (direction < 0 ? 1 : 0);
        private static int NextBusStop(int stop, int direction, int stopCount, bool loop) =>
            loop ? (stop + 1) % stopCount : stop + direction;

        private void RecordBusLeg(Service service)
        {
            int index = BusLegIndex(service.Stop, service.Direction);
            var leg = service.Group.BusLegs[index];
            leg.ServedUntil = _serviceTime + BusServiceRecencySeconds;
        }

        internal int HubTransferTargetCount(EntityId stopId) =>
            _stopQueues.TryGetValue(stopId, out var queue) ? queue.TransferTargets.Count : 0;

        internal bool HasHubTransferLink(EntityId fromStopId, EntityId toStopId)
        {
            if (!_stopQueues.TryGetValue(fromStopId, out var queue)) return false;
            for (int i = 0; i < queue.TransferTargets.Count; i++)
                if (queue.TransferTargets[i].StopId == toStopId) return true;
            return false;
        }

        internal int WaitingAtStop(EntityId stopId)
        {
            if (!_stopQueues.TryGetValue(stopId, out var queue)) return 0;
            int total = queue.WaitingCount;
            if (queue.Mode != TransitModeV2.Bus) return total;
            foreach (var routeId in queue.RouteIds)
            {
                var group = _services[routeId];
                if (group.BusLegs.Length == 0) continue;
                var stops = group.Route.Stops;
                for (int i = 0; i < stops.Length; i++)
                {
                    if (stops[i].Value != stopId) continue;
                    total += group.BusLegs[BusLegIndex(i, 1)].Reservations.Count;
                    total += group.BusLegs[BusLegIndex(i, -1)].Reservations.Count;
                }
            }
            return total;
        }

        internal int VisibleWaitingWalkersAtStop(EntityId stopId) =>
            _stopQueues.TryGetValue(stopId, out var queue) ? queue.WaitingWalkers.Count : 0;

        internal int TotalWaitingRiders
        {
            get
            {
                int total = 0;
                foreach (var pair in _stopQueues) total += pair.Value.WaitingCount;
                foreach (var group in _services.Values)
                    foreach (var leg in group.BusLegs) total += leg.Reservations.Count;
                return total;
            }
        }

        internal int TotalOnboardRiders
        {
            get
            {
                int total = 0;
                foreach (var group in _services.Values)
                {
                    if (group.Route.Mode == (int)TransitModeV2.RailFreight) continue;
                    for (int i = 0; i < group.Units.Count; i++) total += group.Units[i].Onboard;
                }
                return total;
            }
        }

        internal int RouteWaitingRiders(EntityId routeId)
        {
            if (!_services.TryGetValue(routeId, out var group) || group.Route.Stops == null) return 0;
            int total = 0;
            var stops = group.Route.Stops;
            for (int i = 0; i < stops.Length; i++)
                if (_stopQueues.TryGetValue(stops[i].Value, out var queue)) total += queue.WaitingCount;
            foreach (var leg in group.BusLegs) total += leg.Reservations.Count;
            return total;
        }

        internal int RouteOnboardRiders(EntityId routeId)
        {
            if (!_services.TryGetValue(routeId, out var group)) return 0;
            int total = 0;
            for (int i = 0; i < group.Units.Count; i++) total += group.Units[i].Onboard;
            return total;
        }

        internal static int FarePerRider(TransitModeV2 mode) => TransitSystemV2.DefaultTicketPrice(mode);

        internal static float ComputeTicketPriceElasticity(TransitModeV2 mode, int ticketPrice)
        {
            int defaultFare = FarePerRider(mode);
            if (defaultFare <= 0) return 1f;
            if (ticketPrice <= 0) return 1.25f;
            if (ticketPrice == defaultFare) return 1f;
            float ratio = (float)ticketPrice / defaultFare;
            if (ratio < 1f)
                return 1f + (1f - ratio) * 0.25f;
            return Math.Max(0.35f, 1f / (1f + (ratio - 1f) * 0.45f));
        }

        internal static float EffectiveFarePerRider(TransitModeV2 mode, in SavedTrainConsist consist, bool hasConsist) =>
            EffectiveFarePerRider(mode, FarePerRider(mode), in consist, hasConsist);

        internal static float EffectiveFarePerRider(TransitModeV2 mode, int ticketPrice, in SavedTrainConsist consist, bool hasConsist)
        {
            float baseFare = ticketPrice >= 0 ? ticketPrice : FarePerRider(mode);
            if (mode != TransitModeV2.RailPassenger || !hasConsist || consist.Cars == null || consist.Cars.Length == 0)
                return baseFare;
            return baseFare * RailStockCatalog.ComputeWeightedFareMultiplier(consist.Cars);
        }

        // A road edit rebuilds the fleet: each bus reappears parked where it was and carries on from the nearest lane.
        internal void BindFleet(VehicleSimulationV2 fleet, FreightLogisticsV2 freight)
        {
            _fleet = fleet;
            _freight = freight;
            foreach (var group in _services.Values)
            {
                if (!TransitSystemV2.IsRoadTransit((TransitModeV2)group.Route.Mode)) continue;
                for (int i = 0; i < group.BusLegs.Length; i++)
                    ClearReservations(group.BusLegs[i]);
                for (int i = 0; i < group.Units.Count; i++) Respawn(group.Units[i]);
            }
            for (int i = _retiring.Count - 1; i >= 0; i--)
            {
                Respawn(_retiring[i]);
                if (!_retiring[i].Vehicle.IsValid) _retiring.RemoveAt(i);
            }
            freight.ServeFerryRoutes(_city.Transit);
            freight.LoadFerry = LoadFerry;
            freight.DeliverFerry = DeliverFerry;
        }

        private void LoadFerry(FreightLogisticsV2.Export voyage, HarborDockV2 from, HarborDockV2 to, int ticketPrice)
        {
            var fromPos = Flat(from.Land);
            var toPos = Flat(to.Land);
            RecordPassengerLeg(from.TerminalId, fromPos, to.TerminalId, toPos, false);
            bool free = TryGetFreeTransitSponsor(fromPos, toPos, out voyage.SubsidyDistrict);
            voyage.Units = PassengerPayload(TransitModeV2.Ferry, fromPos, toPos, 60, FarePerRider(TransitModeV2.Ferry), free);
            voyage.FareSubsidy = free ? voyage.Units * ticketPrice : 0;
        }

        private void DeliverFerry(FreightLogisticsV2.Export voyage)
        {
            _delivered[(int)TransitModeV2.Ferry] += voyage.Units;
            _city.Economy.RecordFreeTransitSubsidy(voyage.SubsidyDistrict, voyage.FareSubsidy);
        }

        internal void RedirectToMovedDepot(EntityId id)
        {
            if (_fleet == null || !_city.Buildings.TryGet(id, out var depot) || depot.Model != BuildingModel.BusDepot)
                return;
            foreach (var group in _services.Values)
                foreach (var service in group.Units) Redirect(service);
            foreach (var service in _retiring) Redirect(service);

            void Redirect(Service service)
            {
                if (service.Depot != id || !service.Vehicle.IsValid) return;
                if (service.AtDepot || service.Yard != YardPhase.None)
                {
                    if (!FindBay(service, depot, out var bay))
                        bay = YardGate(depot, CampusCatalog.TryLayout(depot, out var layout) ? layout : default, false);
                    service.Position = bay;
                    service.Forward = YardFront(depot);
                    _fleet.ParkAtPose(service.Vehicle, bay, service.Forward);
                    service.Docked = service.AtDepot = true;
                    service.Homebound = service.CrossingYard = false;
                    service.Yard = YardPhase.None;
                    return;
                }
                if (!service.Homebound) return; // keep the current passenger leg and use the new depot on its return
                Track(service);
                if (TryHeadHome(service)) return;
                _fleet.ParkAtPose(service.Vehicle, service.Position, service.Forward);
                service.Docked = true;
                service.DepartureDelay = 2;
            }
        }

        internal void BindWalkers(CitizenSimulationV2 walkers)
        {
            _walkers = walkers;
            foreach (var pair in _stopQueues)
            {
                var queue = pair.Value;
                queue.ApproachingWalkers.Clear();
                queue.WaitingWalkers.Clear();
                queue.SidewalkNode = _walkers != null ? _walkers.FindNearestNode(Flat(queue.WaitAnchor)) : -1;
            }
            RebuildHubTransferLinks();
        }

        internal bool HasDepot(EntityId route)
        {
            if (!_services.TryGetValue(route, out var group)) return false;
            for (int i = 0; i < group.Units.Count; i++)
                if (_city.Buildings.TryGet(group.Units[i].Depot, out _)) return true;
            return false;
        }

        internal int ActiveVehicles(EntityId route)
        {
            if (!_services.TryGetValue(route, out var group)) return 0;
            int count = 0;
            for (int i = 0; i < group.Units.Count; i++)
                if (group.Units[i].Vehicle.IsValid) count++;
            return count;
        }

        internal float ServiceDepartureDelay(EntityId route, int unitIndex) =>
            _services.TryGetValue(route, out var group) && (uint)unitIndex < (uint)group.Units.Count
                ? group.Units[unitIndex].DepartureDelay
                : 0f;

        internal int ServiceStopIndex(EntityId route, int unitIndex) =>
            _services.TryGetValue(route, out var group) && (uint)unitIndex < (uint)group.Units.Count
                ? group.Units[unitIndex].Stop
                : -1;

        internal int ServiceCapacity(EntityId route, int unitIndex)
        {
            if (!_services.TryGetValue(route, out var group) || (uint)unitIndex >= (uint)group.Units.Count) return 0;
            var service = group.Units[unitIndex];
            var mode = (TransitModeV2)service.Route.Mode;
            if (mode == TransitModeV2.Bus) return BusCapacity;
            if (mode == TransitModeV2.Tram) return TramCapacity;
            var stops = service.Route.Stops;
            EntityId from = stops != null && stops.Length > 0 ? stops[Math.Clamp(service.Stop, 0, stops.Length - 1)].Value : default;
            EntityId to = stops != null && stops.Length > 1 ? stops[PeekNextStop(service)].Value : from;
            return ConsistCapacity(mode, in service.Consist, service.HasConsist, from, to);
        }

        internal int DepotRoutes(EntityId depot)
        {
            int count = 0;
            foreach (var group in _services.Values)
                for (int i = 0; i < group.Units.Count; i++)
                    if (group.Units[i].Depot == depot) count++;
            foreach (var service in _retiring) if (service.Depot == depot) count++;
            return count;
        }

        internal void Step(float dt, float clockMinutes = 720)
        {
            if (_version != _city.Transit.Version) SyncRoutes();
            bool night = clockMinutes >= 22 * 60 + 30 || clockMinutes < 5 * 60;
            _serviceTime += dt;
            _busRunsAtCurrentTime = !night;
            foreach (var group in _services.Values)
                foreach (var leg in group.BusLegs) ExpireReservations(leg);
            if (_walkers != null) StepStopQueues(dt, night);
            for (int i = _retiring.Count - 1; i >= 0; i--)
                if (!StepRetiring(_retiring[i], dt)) _retiring.RemoveAt(i);
            foreach (var group in _services.Values)
            {
                var mode = (TransitModeV2)group.Route.Mode;
                for (int u = 0; u < group.Units.Count; u++)
                {
                    var service = group.Units[u];
                    if (TransitSystemV2.IsRoadTransit(mode))
                    {
                        StepBus(service, dt, night);
                        continue;
                    }
                    if (service.Vehicle.IsValid)
                    {
                        if (_city.Rails.HasTrain(service.Vehicle))
                        {
                            if (!_city.Rails.HasArrived(service.Vehicle)) continue;
                            _city.Rails.RemoveTrain(service.Vehicle);
                            int alighted = service.Payload;
                            _delivered[(int)mode] += alighted;
                            RecordDelivery(service);
                            if (alighted > 0 && service.Route.Stops != null && (uint)service.Next < (uint)service.Route.Stops.Length)
                            {
                                var destStopId = service.Route.Stops[service.Next].Value;
                                if (mode == TransitModeV2.Metro || mode == TransitModeV2.RailPassenger)
                                {
                                    if (_walkers != null)
                                        SpawnAlightingPedestrians(destStopId, alighted, default, false);
                                    else
                                        TransferAlightingRiders(destStopId, alighted);
                                }
                                else if (mode == TransitModeV2.RailFreight)
                                {
                                    bool isExport = _city.Buildings.TryGet(destStopId, out var destStation) &&
                                        destStation.Model == BuildingModel.CargoPort;
                                    if (_freight != null)
                                        _freight.RecordRailFreightDelivery(alighted, isExport);
                                    else
                                        _city.Economy.RecordHeadlessRailFreightDelivery(alighted, isExport);
                                }
                            }
                        }
                        service.Vehicle = default;
                        service.Payload = 0;
                        service.FareRevenue = service.FareSubsidy = 0;
                        service.Stop = service.Next;
                        service.DepartureDelay = (mode == TransitModeV2.RailPassenger || mode == TransitModeV2.RailFreight)
                            ? RailStationDwellSeconds
                            : StopDwellSeconds;
                    }
                    if (_walkers != null && mode == TransitModeV2.RailPassenger &&
                        service.DepartureDelay > 0f && service.DepartureDelay <= RailStationDwellSeconds)
                    {
                        BoardRailAtDwellingStation(service);
                    }
                    service.DepartureDelay -= dt;
                    if (service.DepartureDelay <= 0) Depart(service, mode);
                }
            }
            StepRegionalRail(dt, night);
        }

        private void RefreshRegionalStations()
        {
            var version = (_city.Rails.Version, _city.Buildings.Version, _city.Terrain.Resources == null ? 0 : _city.Terrain.Version);
            if (version == _regionalRailVersion) return;
            _regionalRailVersion = version;
            _regionalStations.Clear();
            _city.Rails.CopyMapGateNodeIds(_railGateNodes);
            if (_railGateNodes.Count == 0) return;

            _city.Buildings.CopyIds(_candidateBuildings);
            float minLength = (RegionalTrainCars + 1) * RailNetworkV2.CarSpacing;
            for (int i = 0; i < _candidateBuildings.Count; i++)
            {
                var id = _candidateBuildings[i];
                if (!_city.Buildings.TryGet(id, out var b) || b.Level == 0 || b.FreightStation) continue;
                if (b.Model != BuildingModel.RailStation && b.Model != BuildingModel.LargeRailStation) continue;
                var stationNode = _city.StationNode(id);
                if (!stationNode.IsValid) continue;

                EntityId bestGate = default;
                float bestLen = float.PositiveInfinity;
                for (int g = 0; g < _railGateNodes.Count; g++)
                {
                    var gate = _railGateNodes[g];
                    if (gate == stationNode) continue;
                    if (_city.Terrain.Resources != null &&
                        (!_city.Rails.TryGetNode(gate, out var edgeNode) ||
                         !_city.Rails.IsBoundaryPosition(edgeNode.Position, _city.Terrain)))
                        continue;
                    float len = _city.Rails.RouteLength(gate, stationNode);
                    if (len < minLength || len >= bestLen) continue;
                    bestLen = len;
                    bestGate = gate;
                }
                if (bestGate.IsValid)
                    _regionalStations.Add((id, stationNode, bestGate, b.Model == BuildingModel.LargeRailStation));
            }
        }

        private void StepRegionalRail(float dt, bool night)
        {
            RefreshRegionalStations();

            for (int i = _regionalTrains.Count - 1; i >= 0; i--)
            {
                var rt = _regionalTrains[i];
                if (rt.Phase == RegionalTrainPhase.Arriving)
                {
                    if (!_city.Rails.HasTrain(rt.TrainId))
                    {
                        RetireRegionalTrain(i, rt);
                        continue;
                    }
                    if (!_city.Rails.HasArrived(rt.TrainId)) continue;
                    _city.Rails.RemoveTrain(rt.TrainId);
                    rt.TrainId = default;
                    _regionalTrainArrivals++;
                    _regionalPassengersArrived += rt.Passengers;
                    _delivered[(int)TransitModeV2.RailPassenger] += rt.Passengers;
                    if (rt.Passengers > 0)
                    {
                        if (_walkers != null)
                            SpawnAlightingPedestrians(rt.StationId, rt.Passengers, default, false);
                        else
                            TransferAlightingRiders(rt.StationId, rt.Passengers);
                    }
                    rt.Phase = RegionalTrainPhase.Dwelling;
                    rt.DwellTimer = RailStationDwellSeconds;
                }
                else if (rt.Phase == RegionalTrainPhase.Dwelling)
                {
                    rt.DwellTimer -= dt;
                    if (rt.DwellTimer > 0f) continue;
                    var trainId = _city.Rails.DispatchTrain(rt.StationNode, rt.GateNode, RegionalTrainCars, RegionalTrainSpeedMps, freight: false);
                    if (!trainId.IsValid)
                    {
                        RetireRegionalTrain(i, rt);
                        continue;
                    }
                    rt.TrainId = trainId;
                    rt.Phase = RegionalTrainPhase.Departing;
                    rt.Passengers = Math.Max(15, rt.Passengers * 3 / 4);
                }
                else
                {
                    if (!_city.Rails.HasTrain(rt.TrainId))
                    {
                        RetireRegionalTrain(i, rt);
                        continue;
                    }
                    if (!_city.Rails.HasArrived(rt.TrainId)) continue;
                    _city.Rails.RemoveTrain(rt.TrainId);
                    rt.TrainId = default;
                    _regionalTrainDepartures++;
                    _regionalPassengersDeparted += rt.Passengers;
                    RetireRegionalTrain(i, rt);
                }
            }

            if (_regionalStations.Count == 0 || _regionalTrains.Count >= MaxRegionalTrains) return;
            _regionalSpawnTimer -= dt;
            if (_regionalSpawnTimer > 0f) return;
            _regionalSpawnTimer = night ? RegionalTrainNightInterval : RegionalTrainDayInterval;

            int count = _regionalStations.Count;
            for (int k = 0; k < count; k++)
            {
                var entry = _regionalStations[(_regionalStationCursor + k) % count];
                bool busy = false;
                for (int r = 0; r < _regionalTrains.Count; r++)
                    if (_regionalTrains[r].StationId == entry.StationId) { busy = true; break; }
                if (busy) continue;

                var trainId = _city.Rails.DispatchTrain(entry.GateNode, entry.StationNode, RegionalTrainCars, RegionalTrainSpeedMps, freight: false);
                if (!trainId.IsValid) continue;

                var rt = _regionalTrainPool.Count > 0 ? _regionalTrainPool.Pop() : new RegionalTrainService();
                rt.GateNode = entry.GateNode;
                rt.StationId = entry.StationId;
                rt.StationNode = entry.StationNode;
                rt.TrainId = trainId;
                rt.Phase = RegionalTrainPhase.Arriving;
                rt.DwellTimer = 0f;
                rt.Passengers = entry.IsLarge ? 80 : 45;
                _regionalTrains.Add(rt);
                _regionalStationCursor = (_regionalStationCursor + k + 1) % count;
                break;
            }
        }

        private void RetireRegionalTrain(int index, RegionalTrainService rt)
        {
            if (rt.TrainId.IsValid) _city.Rails.RemoveTrain(rt.TrainId);
            rt.TrainId = default;
            _regionalTrains.RemoveAt(index);
            if (_regionalTrainPool.Count < MaxRegionalTrains) _regionalTrainPool.Push(rt);
        }

        private void RecordDelivery(Service service)
        {
            if (service.Group == null || service.Payload <= 0) return;
            _city.Economy.RecordFreeTransitSubsidy(service.SubsidyDistrict, service.FareSubsidy);
            service.Group.TotalRidership += service.Payload;
            service.Group.TotalRevenue += service.FareRevenue;
            _city.Transit.RecordRouteStats(service.Route.Id.Value, service.Group.TotalRidership, service.Group.TotalRevenue);
            if (service.Route.Mode == (int)TransitModeV2.RailPassenger && service.FareRevenue > 0)
                _city.Economy.CreditRailFareRevenue(service.FareRevenue);
        }

        private void SyncRoutes()
        {
            _version = _city.Transit.Version;
            _removed.Clear();
            foreach (var pair in _services)
            {
                bool found = false;
                foreach (var route in _city.Transit.Routes)
                    if (route.Id.Value == pair.Key) { found = true; break; }
                if (found) continue;
                // A bus finishes its leg to the next stop, then drives back to its depot.
                foreach (var leg in pair.Value.BusLegs) ClearReservations(leg);
                for (int i = 0; i < pair.Value.Units.Count; i++)
                {
                    var unit = pair.Value.Units[i];
                    ClearShiftedRiders(unit);
                    if (TransitSystemV2.IsRoadTransit((TransitModeV2)unit.Route.Mode))
                    {
                        if (unit.Vehicle.IsValid) _retiring.Add(unit);
                    }
                    else _city.Rails.RemoveTrain(unit.Vehicle);
                }
                _removed.Add(pair.Key);
            }
            foreach (var id in _removed) _services.Remove(id);

            foreach (var pair in _stopQueues)
            {
                var q = pair.Value;
                q.Active = false;
                q.PriceElasticity = 1f;
                q.RouteIds.Clear();
                q.TransferTargets.Clear();
            }

            foreach (var route in _city.Transit.Routes)
            {
                if (route.Stops?.Length < 2 || route.Mode == (int)TransitModeV2.Ferry) continue;
                if (!_services.TryGetValue(route.Id.Value, out var group))
                {
                    group = new RouteGroup { Route = route };
                    _services.Add(route.Id.Value, group);
                }
                else
                {
                    group.Route = route;
                    for (int i = 0; i < group.Units.Count; i++)
                    {
                        var unit = group.Units[i];
                        unit.Route = route;
                        byte nextVariant = ResolveRoadTransitVariant(route, i);
                        if (unit.BusVariant != nextVariant)
                        {
                            unit.BusVariant = nextVariant;
                            if (_fleet != null && unit.Vehicle.IsValid)
                                _fleet.SetVisualVariant(unit.Vehicle, nextVariant);
                        }
                    }
                }
                var routeMode = (TransitModeV2)route.Mode;
                if (routeMode == TransitModeV2.Bus)
                {
                    int legs = route.Stops.Length * 2;
                    foreach (var leg in group.BusLegs) ClearReservations(leg);
                    if (group.BusLegs.Length != legs)
                    {
                        group.BusLegs = new BusLeg[legs];
                        for (int i = 0; i < legs; i++) group.BusLegs[i] = new BusLeg();
                    }
                }
                bool isRail = routeMode == TransitModeV2.RailPassenger || routeMode == TransitModeV2.RailFreight;
                _consistsBuffer.Clear();
                if (isRail) _city.Transit.GetConsistsForRoute(route.Id.Value, _consistsBuffer);
                bool useConsists = isRail && _consistsBuffer.Count > 0;
                int desired = useConsists
                    ? _consistsBuffer.Count
                    : (route.TargetVehicles > 0
                        ? Math.Clamp(route.TargetVehicles, 1, TransitSystemV2.MaxTargetVehicles)
                        : 1);
                float headway = useConsists ? ComputeEvenRailHeadway(route, _consistsBuffer) : 4f;
                while (group.Units.Count < desired)
                {
                    int idx = group.Units.Count;
                    group.Units.Add(new Service
                    {
                        Group = group,
                        Route = route,
                        BusVariant = ResolveRoadTransitVariant(route, idx),
                        ShiftedRiders = routeMode == TransitModeV2.Bus ? new List<ShiftedBusRider>(BusCapacity) : null,
                        DepartureDelay = idx == 0 ? 0f : idx * headway
                    });
                }
                while (group.Units.Count > desired)
                {
                    int last = group.Units.Count - 1;
                    var unit = group.Units[last];
                    group.Units.RemoveAt(last);
                    ClearShiftedRiders(unit);
                    if (TransitSystemV2.IsRoadTransit((TransitModeV2)unit.Route.Mode))
                    {
                        if (unit.Vehicle.IsValid) _retiring.Add(unit);
                    }
                    else _city.Rails.RemoveTrain(unit.Vehicle);
                }
                for (int u = 0; u < group.Units.Count; u++)
                {
                    if (useConsists && u < _consistsBuffer.Count)
                    {
                        group.Units[u].HasConsist = true;
                        group.Units[u].Consist = _consistsBuffer[u];
                    }
                    else
                    {
                        group.Units[u].HasConsist = false;
                        group.Units[u].Consist = default;
                    }
                }

                var mode = (TransitModeV2)route.Mode;
                if (mode == TransitModeV2.Bus || mode == TransitModeV2.Tram || mode == TransitModeV2.Metro || mode == TransitModeV2.RailPassenger)
                {
                    int stopMaxWaiting = mode == TransitModeV2.Metro ? MetroCapacity * 2 :
                        mode == TransitModeV2.Tram ? TramCapacity * 2 : BusCapacity * 2;
                    if (mode == TransitModeV2.RailPassenger)
                    {
                        int maxConsistCap = 0;
                        for (int u = 0; u < group.Units.Count; u++)
                        {
                            var unit = group.Units[u];
                            int cap = unit.HasConsist && unit.Consist.Cars != null && unit.Consist.Cars.Length > 0
                                ? RailStockCatalog.ComputePassengerCapacity(unit.Consist.Cars)
                                : 4 * MetroCarCapacity;
                            if (cap > maxConsistCap) maxConsistCap = cap;
                        }
                        stopMaxWaiting = Math.Max(RailDefaultMaxWaiting, maxConsistCap * 2);
                    }
                    int ticketPrice = _city.Transit.GetRouteTicketPrice(route.Id.Value);
                    float priceElasticity = ComputeTicketPriceElasticity(mode, ticketPrice);
                    for (int s = 0; s < route.Stops.Length; s++)
                        EnsureStopQueue(route.Stops[s], mode, stopMaxWaiting, route.Id.Value, priceElasticity);
                }
            }

            _removedStops.Clear();
            foreach (var pair in _stopQueues)
                if (!pair.Value.Active) _removedStops.Add(pair.Key);
            for (int i = 0; i < _removedStops.Count; i++)
            {
                var stopId = _removedStops[i];
                var queue = _stopQueues[stopId];
                if (_walkers != null)
                {
                    for (int w = 0; w < queue.ApproachingWalkers.Count; w++) _walkers.Remove(queue.ApproachingWalkers[w]);
                    for (int w = 0; w < queue.WaitingWalkers.Count; w++) _walkers.Remove(queue.WaitingWalkers[w]);
                }
                queue.ApproachingWalkers.Clear();
                queue.WaitingWalkers.Clear();
                queue.RouteIds.Clear();
                queue.TransferTargets.Clear();
                _stopQueues.Remove(stopId);
                _stopQueuePool.Push(queue);
            }

            RebuildHubTransferLinks();
        }

        private void RebuildHubTransferLinks()
        {
            _activeStopsScratch.Clear();
            foreach (var pair in _stopQueues)
            {
                var q = pair.Value;
                q.TransferTargets.Clear();
                if (q.Active && q.RouteIds.Count > 0)
                    _activeStopsScratch.Add(q);
            }

            int count = _activeStopsScratch.Count;
            for (int i = 0; i < count; i++)
            {
                var a = _activeStopsScratch[i];
                for (int j = i + 1; j < count; j++)
                {
                    var b = _activeStopsScratch[j];
                    bool aToB = ServesAdditionalRoute(b, a);
                    bool bToA = ServesAdditionalRoute(a, b);
                    if (!aToB && !bToA) continue;
                    if (!IsWithinHubTransferWalkDistance(a, b)) continue;
                    if (aToB) a.TransferTargets.Add(b);
                    if (bToA) b.TransferTargets.Add(a);
                }
            }

            int hubStops = 0;
            int nonBusHubStops = 0;
            for (int i = 0; i < count; i++)
            {
                var queue = _activeStopsScratch[i];
                if (queue.TransferTargets.Count > 0) hubStops++;
                if (queue.Mode == TransitModeV2.Bus) continue;
                for (int j = 0; j < queue.TransferTargets.Count; j++)
                {
                    if (queue.TransferTargets[j].Mode == TransitModeV2.Bus) continue;
                    nonBusHubStops++;
                    break;
                }
            }
            _activeHubStopCount = hubStops;
            _nonBusHubStopCount = nonBusHubStops;
        }

        private static bool ServesAdditionalRoute(StopQueue candidateTarget, StopQueue source)
        {
            for (int i = 0; i < candidateTarget.RouteIds.Count; i++)
            {
                var routeId = candidateTarget.RouteIds[i];
                bool shared = false;
                for (int j = 0; j < source.RouteIds.Count; j++)
                {
                    if (source.RouteIds[j] == routeId) { shared = true; break; }
                }
                if (!shared) return true;
            }
            return false;
        }

        private bool IsWithinHubTransferWalkDistance(StopQueue a, StopQueue b)
        {
            var posA = Flat(a.WaitAnchor);
            var posB = Flat(b.WaitAnchor);
            float euclidSq = (posA - posB).LengthSq;
            if (euclidSq >= HubTransferMaxDistanceMeters * HubTransferMaxDistanceMeters)
                return false;

            var sidewalks = _city.Lanes?.Sidewalks;
            if (sidewalks != null && a.SidewalkNode >= 0 && b.SidewalkNode >= 0 &&
                a.SidewalkNode < sidewalks.Nodes.Count && b.SidewalkNode < sidewalks.Nodes.Count)
            {
                if (a.SidewalkNode == b.SidewalkNode)
                    return true;

                _sidewalkPathScratch.Clear();
                if (sidewalks.FindPedestrianPath(a.SidewalkNode, b.SidewalkNode, _sidewalkPathScratch))
                {
                    float pathLen = 0f;
                    var edges = sidewalks.Edges;
                    for (int k = 0; k < _sidewalkPathScratch.Count; k++)
                    {
                        int edgeIdx = _sidewalkPathScratch[k];
                        if ((uint)edgeIdx < (uint)edges.Count)
                            pathLen += edges[edgeIdx].Length;
                    }
                    if (pathLen < HubTransferMaxDistanceMeters)
                        return true;
                    // Mouth-to-mouth sidewalk distance can exceed actual mid-block walking distance when stops sit far from junctions.
                    float nodeOffsetA = (posA - Flat(sidewalks.Nodes[a.SidewalkNode].Position)).Length;
                    float nodeOffsetB = (posB - Flat(sidewalks.Nodes[b.SidewalkNode].Position)).Length;
                    if (nodeOffsetA + nodeOffsetB > 20f)
                        return true;
                    return false;
                }
            }

            return true;
        }

        private float ComputeEvenRailHeadway(SavedTransitRoute route, List<SavedTrainConsist> consists)
        {
            int count = consists.Count;
            if (count <= 1 || route.Stops == null || route.Stops.Length < 2) return 0f;
            float oneWayLength = 0f;
            bool connected = true;
            for (int i = 0; i < route.Stops.Length - 1; i++)
            {
                var a = _city.StationNode(route.Stops[i].Value);
                var b = _city.StationNode(route.Stops[i + 1].Value);
                if (!a.IsValid || !b.IsValid) { connected = false; break; }
                float leg = _city.Rails.RouteLength(a, b);
                if (!float.IsFinite(leg) || leg <= 0f) { connected = false; break; }
                oneWayLength += leg;
            }
            if (!connected || oneWayLength <= 0f) return 15f;
            float avgSpeed = RailStockCatalog.Spec(consists[0].Locomotive).MaxSpeedMps * 0.75f;
            if (avgSpeed <= 1f) avgSpeed = 14f;
            float cycleSeconds = (2f * oneWayLength) / avgSpeed + 2f * (route.Stops.Length - 1) * RailStationDwellSeconds;
            return Math.Max(2f, cycleSeconds / count);
        }

        private void EnsureStopQueue(SavedId savedStopId, TransitModeV2 mode, int maxWaiting, EntityId routeId, float priceElasticity)
        {
            var stopId = savedStopId.Value;
            if (!stopId.IsValid) return;
            if (!_stopQueues.TryGetValue(stopId, out var queue))
            {
                queue = _stopQueuePool.Count > 0 ? _stopQueuePool.Pop() : new StopQueue();
                queue.Reset(stopId, mode, maxWaiting);
                queue.PriceElasticity = priceElasticity;
                _stopQueues.Add(stopId, queue);
            }
            else if (!queue.Active)
            {
                queue.Active = true;
                queue.Mode = mode;
                queue.MaxWaiting = maxWaiting;
                queue.PriceElasticity = priceElasticity;
            }
            else
            {
                if (maxWaiting > queue.MaxWaiting) queue.MaxWaiting = maxWaiting;
                if (priceElasticity > queue.PriceElasticity) queue.PriceElasticity = priceElasticity;
            }
            bool hasRoute = false;
            for (int i = 0; i < queue.RouteIds.Count; i++)
                if (queue.RouteIds[i] == routeId) { hasRoute = true; break; }
            if (!hasRoute) queue.RouteIds.Add(routeId);
            ResolveStopGeometry(savedStopId, mode, queue);
        }

        private void ResolveStopGeometry(SavedId savedStopId, TransitModeV2 mode, StopQueue queue)
        {
            if (TransitSystemV2.IsRoadTransit(mode))
            {
                if (_city.Transit.TryGetStop(savedStopId, out var stop) &&
                    _city.Roads.TryGetEdge(stop.EdgeId.Value, out var edge))
                {
                    float t = edge.Curve.ParameterAtDistance(stop.Distance);
                    var d = edge.Curve.Derivative(t);
                    var horizontal = new Vec2(d.X, d.Z);
                    var tan2 = (horizontal.LengthSq > 1e-6f ? horizontal : new Vec2(edge.Curve.Tangent(t).X, edge.Curve.Tangent(t).Z)).Normalized;
                    if (tan2.LengthSq <= 1e-6f) tan2 = new Vec2(1, 0);
                    var right2 = tan2.PerpRight;
                    var profile = RoadProfile.Get(edge);
                    float offset = profile.SidewalkWidth > 0 ? RoadProfile.SidewalkCenterOffset(profile) : profile.HalfWidth + 1.0f;
                    int side = stop.Side == 0 ? 1 : stop.Side;
                    queue.WaitAnchor = edge.Curve.Evaluate(t) + new Vec3(right2.X, 0, right2.Z) * (side * offset);
                    queue.Facing = new Vec3(-right2.X * side, 0, -right2.Z * side);
                    queue.Tangent = new Vec3(tan2.X, 0, tan2.Z);
                    queue.CurbReach = Math.Max(0.4f, offset - profile.RoadwayHalfWidth + 0.2f);
                }
            }
            else if (_city.Buildings.TryGet(savedStopId.Value, out var station))
            {
                if (station.Access.IsValid)
                {
                    var outward = new Vec2(station.Access.OutwardNormal.X, station.Access.OutwardNormal.Z);
                    if (outward.LengthSq <= 1e-6f) outward = new Vec2(0, 1);
                    else outward = outward.Normalized;
                    var tan2 = outward.PerpRight;
                    queue.WaitAnchor = station.Access.RoadPoint + new Vec3(outward.X, 0, outward.Z) * 2.5f;
                    queue.Facing = new Vec3(-outward.X, 0, -outward.Z);
                    queue.Tangent = new Vec3(tan2.X, 0, tan2.Z);
                    queue.CurbReach = 2f;
                }
                else
                {
                    queue.WaitAnchor = station.Position;
                    queue.Facing = new Vec3(0, 0, 1);
                    queue.Tangent = new Vec3(1, 0, 0);
                    queue.CurbReach = 0.5f;
                }
            }
            queue.SidewalkNode = _walkers != null ? _walkers.FindNearestNode(Flat(queue.WaitAnchor)) : -1;
        }

        private void StepStopQueues(float dt, bool night)
        {
            if (_stopQueues.Count == 0) return;

            int totalVisible = 0;
            foreach (var pair in _stopQueues)
            {
                var q = pair.Value;
                for (int i = q.ApproachingWalkers.Count - 1; i >= 0; i--)
                {
                    var wid = q.ApproachingWalkers[i];
                    if (!_walkers.IsAlive(wid))
                    {
                        q.ApproachingWalkers.RemoveAt(i);
                        continue;
                    }
                    if (_walkers.IsWaitingAtStop(wid))
                    {
                        q.ApproachingWalkers.RemoveAt(i);
                        q.WaitingWalkers.Add(wid);
                        if (q.WaitingCount < q.MaxWaiting) q.WaitingCount++;
                    }
                }
                for (int i = q.WaitingWalkers.Count - 1; i >= 0; i--)
                {
                    if (!_walkers.IsAlive(q.WaitingWalkers[i])) q.WaitingWalkers.RemoveAt(i);
                }
                totalVisible += q.ApproachingWalkers.Count + q.WaitingWalkers.Count;
            }

            foreach (var pair in _stopQueues)
            {
                var queue = pair.Value;
                if (night && queue.Mode == TransitModeV2.Bus) continue;

                queue.SpawnTimer -= dt;
                if (queue.SpawnTimer > 0f) continue;
                queue.SpawnTimer = queue.Mode switch
                {
                    TransitModeV2.RailPassenger => RailSpawnInterval,
                    TransitModeV2.Metro => MetroSpawnInterval,
                    TransitModeV2.Tram => TramSpawnInterval,
                    _ => BusSpawnInterval
                };

                int effectiveQueue = queue.WaitingCount + queue.ApproachingWalkers.Count;
                if (effectiveQueue >= queue.MaxWaiting) continue;

                var anchor2 = Flat(queue.WaitAnchor);
                int demand = CollectStopDemand(anchor2, _candidateBuildings);
                if (demand <= 0) continue;

                int maxPerBurst = queue.Mode switch
                {
                    TransitModeV2.RailPassenger => 8,
                    TransitModeV2.Metro => 6,
                    TransitModeV2.Tram => 5,
                    _ => 3
                };
                int arrivals = Math.Clamp(1 + demand / 20, 1, maxPerBurst);
                if (((CityPolicy)_city.Economy.EffectivePolicyFlagsAt(anchor2) & CityPolicy.FreePublicTransit) != 0) arrivals = (arrivals * 125 + 50) / 100;
                else if (queue.PriceElasticity != 1f) arrivals = Math.Max(1, (int)MathF.Round(arrivals * queue.PriceElasticity));
                arrivals = Math.Min(arrivals, queue.MaxWaiting - effectiveQueue);

                for (int k = 0; k < arrivals; k++)
                {
                    bool canSpawnVisible = queue.SidewalkNode >= 0 &&
                        queue.WaitingWalkers.Count + queue.ApproachingWalkers.Count < MaxVisibleWaitingPerStop &&
                        totalVisible < MaxTransitWalkers;

                    if (canSpawnVisible)
                    {
                        int originNode = PickOriginSidewalkNode(queue.SidewalkNode);
                        int slotIndex = queue.WaitingWalkers.Count + queue.ApproachingWalkers.Count;
                        var waitPos = ComputeWaitingSlot(queue, slotIndex);
                        byte archetype = (byte)(NextUInt() % 18u);
                        float speed = 2.2f + (NextUInt() % 5u) * 0.2f;
                        var wid = _walkers.SpawnToTransitStop(originNode, queue.SidewalkNode, queue.StopId,
                            waitPos, queue.Facing, archetype, speed);
                        if (wid.IsValid)
                        {
                            totalVisible++;
                            if (_walkers.IsWaitingAtStop(wid))
                            {
                                queue.WaitingWalkers.Add(wid);
                                if (queue.WaitingCount < queue.MaxWaiting) queue.WaitingCount++;
                            }
                            else
                            {
                                queue.ApproachingWalkers.Add(wid);
                            }
                            continue;
                        }
                    }

                    if (queue.WaitingCount < queue.MaxWaiting) queue.WaitingCount++;
                }
            }
        }

        private int CollectStopDemand(Vec2 center, List<EntityId> candidates)
        {
            candidates.Clear();
            const float radius = CatchmentRadius;
            float radiusSq = radius * radius;
            _city.Buildings.QueryBuildings(new Bounds2D(center.X - radius, center.Z - radius, center.X + radius, center.Z + radius), _nearby);
            int demand = 0;
            for (int i = 0; i < _nearby.Count; i++)
            {
                var id = _nearby[i];
                ref var b = ref _city.Buildings.GetSimulationRef(id);
                if (!b.Access.IsValid || b.Level == 0) continue;
                var pos = Flat(b.Position);
                if ((pos - center).LengthSq > radiusSq) continue;
                int weight = 0;
                if (b.Type == CellType.Residential) weight = b.ResidentCount;
                else if (b.Type is CellType.Commercial or CellType.Industrial) weight = b.Level * 4;
                if (weight <= 0) continue;
                demand += weight;
                candidates.Add(id);
            }
            return demand;
        }

        private int PickOriginSidewalkNode(int fallbackNode)
        {
            if (_candidateBuildings.Count == 0 || _walkers == null) return fallbackNode;
            int idx = (int)(NextUInt() % (uint)_candidateBuildings.Count);
            ref var b = ref _city.Buildings.GetSimulationRef(_candidateBuildings[idx]);
            var point = b.Access.IsValid ? Flat(b.Access.RoadPoint) : Flat(b.Position);
            int node = _walkers.FindNearestNode(point, CatchmentRadius * CatchmentRadius);
            return node >= 0 ? node : fallbackNode;
        }

        private static Vec3 ComputeWaitingSlot(StopQueue queue, int slotIndex)
        {
            int col = slotIndex % 6;
            int row = (slotIndex / 6) % 2;
            float along = (col - 2.5f) * 0.85f;
            float back = row * 0.65f;
            return queue.WaitAnchor + queue.Tangent * along - queue.Facing * back;
        }

        private void BoardFromStop(Service service, EntityId stopId, TransitModeV2 mode, int capacity)
        {
            if (!_stopQueues.TryGetValue(stopId, out var queue)) return;
            int space = capacity - service.Payload;
            if (space <= 0 || queue.WaitingCount <= 0) return;
            int boarded = Math.Min(space, queue.WaitingCount);
            queue.WaitingCount -= boarded;

            if (_walkers != null)
            {
                int targetVisuals = Math.Min(queue.WaitingCount, MaxVisibleWaitingPerStop);
                bool hasVehicle = TransitSystemV2.IsRoadTransit(mode) && service.Vehicle.IsValid;
                // Front of the queue boards first and walks to the door; the walker removes itself there.
                while (queue.WaitingWalkers.Count > targetVisuals)
                {
                    var wid = queue.WaitingWalkers[0];
                    queue.WaitingWalkers.RemoveAt(0);
                    if (!_walkers.BeginBoarding(wid, DoorPoint(queue, service.Position, hasVehicle, 0f)))
                        _walkers.Remove(wid);
                }
            }

            service.Payload += boarded;
        }

        private void LoadPassengerLeg(Service service, TransitModeV2 mode, EntityId from, Vec2 fromPos,
            EntityId to, Vec2 toPos, int capacity, int ticketPrice)
        {
            RecordPassengerLeg(from, fromPos, to, toPos, TransitSystemV2.IsRoadTransit(mode));
            bool free = TryGetFreeTransitSponsor(fromPos, toPos, out service.SubsidyDistrict);
            if (_walkers == null)
                service.Payload = capacity > 0 ? PassengerPayload(mode, fromPos, toPos, capacity, ticketPrice, free) : 0;
            else
                BoardFromStop(service, from, mode, capacity);

            float fare = EffectiveFarePerRider(mode, ticketPrice, in service.Consist, service.HasConsist);
            int totalFare = (int)MathF.Round(service.Payload * fare);
            service.FareRevenue = free ? 0 : totalFare;
            service.FareSubsidy = free ? totalFare : 0;
        }

        private void BoardRailAtDwellingStation(Service service)
        {
            if (_walkers == null || service.Route.Stops == null || service.Route.Stops.Length < 2) return;
            if ((uint)service.Stop >= (uint)service.Route.Stops.Length) return;
            int next = PeekNextStop(service);
            var fromId = service.Route.Stops[service.Stop];
            var toId = service.Route.Stops[next];
            if (!_city.Buildings.TryGet(fromId.Value, out _) || !_city.Buildings.TryGet(toId.Value, out _)) return;
            int capacity = ConsistCapacity(TransitModeV2.RailPassenger, in service.Consist, service.HasConsist, fromId.Value, toId.Value);
            BoardFromStop(service, fromId.Value, TransitModeV2.RailPassenger, capacity);
        }

        private int ConsistCapacity(TransitModeV2 mode, in SavedTrainConsist consist, bool hasConsist, EntityId from, EntityId to)
        {
            bool freight = mode == TransitModeV2.RailFreight;
            if (hasConsist && RailStockCatalog.IsLocomotive(consist.Locomotive) &&
                consist.Cars != null && consist.Cars.Length > 0)
            {
                return freight
                    ? RailStockCatalog.ComputeCargoCapacity(consist.Cars)
                    : RailStockCatalog.ComputePassengerCapacity(consist.Cars);
            }
            int cars = freight ? _city.Transit.FreightCars(from, to) : mode == TransitModeV2.Metro ? MetroCars : 4;
            return cars * (freight ? 8 : MetroCarCapacity);
        }

        private void BoardBusAtDockedStop(Service service)
        {
            if (_walkers == null || service.Route.Stops == null || service.Route.Stops.Length < 2) return;
            if ((uint)service.Stop >= (uint)service.Route.Stops.Length) return;
            int next = PeekNextStop(service);
            var fromId = service.Route.Stops[service.Stop];
            var toId = service.Route.Stops[next];
            if (!_city.Transit.TryGetStop(fromId, out var a) || !_city.Transit.TryGetStop(toId, out var b) ||
                !_city.Roads.TryGetEdge(a.EdgeId.Value, out _) || !_city.Roads.TryGetEdge(b.EdgeId.Value, out _))
                return;
            var mode = (TransitModeV2)service.Route.Mode;
            int capacity = TramCapacity;
            if (mode == TransitModeV2.Bus)
            {
                var leg = DepartureBusLeg(service, next);
                ExpireReservations(leg);
                capacity = BusCapacity - service.ShiftedRiders.Count - leg.Reservations.Count;
            }
            BoardFromStop(service, fromId.Value, mode, capacity);
        }

        private int PeekNextStop(Service service)
        {
            int count = service.Route.Stops.Length;
            if (count <= 1) return 0;
            if (_city.Transit.IsRouteLoop(service.Route.Id.Value))
                return (service.Stop + 1) % count;
            int next = service.Stop + service.Direction;
            if (next < 0 || next >= count)
                next = service.Stop - service.Direction;
            return Math.Clamp(next, 0, count - 1);
        }

        private void AlightBus(Service service)
        {
            int alighted = service.Payload, shifted = 0, profiled = 0, deliveredProfiles = 0;
            var mode = (TransitModeV2)service.Route.Mode;
            RecordDelivery(service);
            if (mode == TransitModeV2.Bus && service.ShiftedRiders.Count > 0)
            {
                var riders = service.ShiftedRiders;
                for (int i = riders.Count - 1; i >= 0; i--)
                {
                    var rider = riders[i];
                    if (rider.Reservation.Destination != service.Next) continue;
                    riders.RemoveAt(i);
                    if (!rider.Reservation.Active) continue;
                    rider.Reservation.Finish(delivered: true);
                    if (rider.Free) _city.Economy.RecordFreeTransitSubsidy(rider.Sponsor, rider.Fare);
                    else service.Group.TotalRevenue += rider.Fare;
                    if (rider.Reservation.Trip.Resident.ResidentId == 0) shifted++;
                    else
                    {
                        profiled++;
                        var trip = rider.Reservation.Trip;
                        if (deliveredProfiles < MaxAlightingVisualsPerArrival && _walkers != null &&
                            _walkers.Citizens.Count < MaxTotalCitizensForAlighting &&
                            _stopQueues.TryGetValue(service.Route.Stops[service.Next].Value, out var stop) && stop.SidewalkNode >= 0)
                        {
                            var door = DoorPoint(stop, service.Position, service.Vehicle.IsValid, deliveredProfiles * 0.35f);
                            trip.Walker = _walkers.SpawnAlightingWalker(stop.SidewalkNode, trip.Archetype, trip.Speed,
                                BusServiceRecencySeconds, door, true, deliveredProfiles * 0.45f, trip.Resident, trip.GoalNode);
                            if (trip.Walker.IsValid)
                            {
                                deliveredProfiles++;
                                _totalAlightedPedestriansSpawned++;
                            }
                        }
                    }
                }
                if (shifted + profiled > 0)
                {
                    service.Group.CarTripsShiftedToBus += shifted;
                    service.Group.TotalRidership += shifted + profiled;
                    _city.Transit.RecordRouteStats(service.Route.Id.Value, service.Group.TotalRidership, service.Group.TotalRevenue);
                    alighted += shifted;
                }
            }
            if (alighted + profiled <= 0) return;
            _delivered[(int)mode] += alighted + profiled;
            if (service.Route.Stops != null && (uint)service.Next < (uint)service.Route.Stops.Length)
            {
                var stopId = service.Route.Stops[service.Next].Value;
                if (_walkers != null)
                    SpawnAlightingPedestrians(stopId, alighted, service.Position, service.Vehicle.IsValid, shifted, deliveredProfiles);
                else
                    TransferAlightingRiders(stopId, alighted - shifted);
            }
            service.Payload = 0;
            service.FareRevenue = service.FareSubsidy = 0;
        }

        /// <summary>Curb-side door point: level with the docked vehicle when known, else in front of the stop.</summary>
        private static Vec3 DoorPoint(StopQueue queue, Vec3 vehiclePosition, bool hasVehicle, float lateral)
        {
            float along = lateral;
            if (hasVehicle && float.IsFinite(vehiclePosition.X + vehiclePosition.Z))
                along += Math.Clamp(Vec3.Dot(vehiclePosition - queue.WaitAnchor, queue.Tangent), -8f, 8f);
            return queue.WaitAnchor + queue.Tangent * along + queue.Facing * queue.CurbReach;
        }

        private int TransferAlightingRiders(EntityId stopId, int alightedCount)
        {
            if (alightedCount <= 0 || !_stopQueues.TryGetValue(stopId, out var queue)) return 0;
            int targetCount = queue.TransferTargets.Count;
            if (targetCount == 0) return 0;

            int transferBudget = Math.Min(alightedCount, Math.Max(1, (alightedCount * HubTransferSharePercent + 50) / 100));
            int startIdx = targetCount > 1 ? (int)(NextUInt() % (uint)targetCount) : 0;
            int moved = 0;
            int perTarget = Math.Max(1, (transferBudget + targetCount - 1) / targetCount);

            for (int i = 0; i < targetCount && moved < transferBudget; i++)
            {
                var target = queue.TransferTargets[(startIdx + i) % targetCount];
                int space = target.MaxWaiting - target.WaitingCount;
                if (space <= 0) continue;
                int share = Math.Min(Math.Min(perTarget, transferBudget - moved), space);
                target.WaitingCount += share;
                moved += share;
                if (queue.Mode != TransitModeV2.Bus && target.Mode != TransitModeV2.Bus) _nonBusHubTransfers += share;
            }

            if (moved > 0) _totalHubTransfers += moved;
            return moved;
        }

        private void SpawnAlightingPedestrians(EntityId stopId, int alightedCount, Vec3 vehiclePosition, bool hasVehicle,
            int ridersAtDestination = 0, int visualsAlreadySpawned = 0)
        {
            if (alightedCount <= 0) return;
            TransferAlightingRiders(stopId, alightedCount - ridersAtDestination);
            if (_walkers == null) return;
            if (!_stopQueues.TryGetValue(stopId, out var queue) || queue.SidewalkNode < 0) return;
            int room = MaxTotalCitizensForAlighting - _walkers.Citizens.Count;
            if (room <= 0) return;
            int visuals = Math.Min(Math.Min(alightedCount, MaxAlightingVisualsPerArrival - visualsAlreadySpawned), room);
            for (int i = 0; i < visuals; i++)
            {
                byte archetype = (byte)(NextUInt() % 18u);
                float speed = 2.2f + (NextUInt() % 5u) * 0.2f;
                // Riders step out one after another, spread a little along the curb.
                var door = DoorPoint(queue, vehiclePosition, hasVehicle, (i - (visuals - 1) * 0.5f) * 0.35f);
                var id = _walkers.SpawnAlightingWalker(queue.SidewalkNode, archetype, speed, 16f, door, true, i * 0.45f);
                if (id.IsValid) _totalAlightedPedestriansSpawned++;
            }
        }

        private uint NextUInt()
        {
            _rng ^= _rng << 13;
            _rng ^= _rng >> 17;
            _rng ^= _rng << 5;
            return _rng;
        }

        private void Depart(Service service, TransitModeV2 mode)
        {
            service.DepartureDelay = 1;
            var stops = service.Route.Stops;
            int direction = service.Direction;
            int next;
            if (_city.Transit.IsRouteLoop(service.Route.Id.Value))
            {
                direction = 1;
                next = (service.Stop + 1) % stops.Length;
            }
            else
            {
                next = service.Stop + direction;
                if (next < 0 || next >= stops.Length)
                {
                    direction = -direction;
                    next = service.Stop + direction;
                }
            }
            var from = stops[service.Stop];
            var to = stops[next];
            if (!service.AtDepot)
            {
                service.Direction = direction;
                service.Next = next;
            }
            int ticketPrice = _city.Transit.GetRouteTicketPrice(service.Route.Id.Value);
            if (TransitSystemV2.IsRoadTransit(mode))
            {
                bool isTram = mode == TransitModeV2.Tram;
                if (!_city.Transit.TryGetStop(from, out var a) || !_city.Transit.TryGetStop(to, out var b) ||
                    !_city.Roads.TryGetEdge(a.EdgeId.Value, out var edgeA) || !_city.Roads.TryGetEdge(b.EdgeId.Value, out var edgeB))
                    return;
                if (!isTram)
                {
                    if (service.AtDepot && _city.Buildings.TryGet(service.Depot, out var parkedDepot))
                    {
                        LeaveDepot(service, parkedDepot, a);
                        return;
                    }
                    if (!service.Vehicle.IsValid)
                    {
                        service.Depot = FindDepot(a, out bool reachable);
                        if (service.Depot.IsValid)
                        {
                            if (_city.Buildings.TryGet(service.Depot, out var depot) && LeaveDepot(service, depot, a))
                            {
                                service.Payload = 0;
                                service.FareRevenue = service.FareSubsidy = 0;
                            }
                            return;
                        }
                        if (reachable) return;
                    }
                }
                LaneId start;
                float startDistance;
                if (service.Vehicle.IsValid)
                {
                    if (!Locate(service.Position, isTram ? RoadLaneAgents.Tram : RoadLaneAgents.Bus, out start, out startDistance)) { Despawn(service); return; }
                }
                else if (!(isTram ? _city.Lanes.TryFindTramStopLane(a, out start, out startDistance) : _city.Lanes.TryFindBusStopLane(a, out start, out startDistance))) return;
                if (!(isTram ? DriveTram(service, start, startDistance, b) : DriveBus(service, start, startDistance, b))) return;
                var fromPos = Flat(edgeA.Curve.Evaluate(edgeA.Curve.ParameterAtDistance(a.Distance)));
                var toPos = Flat(edgeB.Curve.Evaluate(edgeB.Curve.ParameterAtDistance(b.Distance)));
                int roadCapacity = TramCapacity;
                if (!isTram)
                {
                    RecordBusLeg(service);
                    BoardShiftedRiders(service, fromPos, ticketPrice);
                    roadCapacity = BusCapacity - service.ShiftedRiders.Count;
                }
                LoadPassengerLeg(service, mode, from.Value, fromPos, to.Value, toPos, roadCapacity, ticketPrice);
                return;
            }
            if (!_city.Buildings.TryGet(from.Value, out var origin) || !_city.Buildings.TryGet(to.Value, out var destination)) return;
            var startNode = _city.StationNode(from.Value);
            var endNode = _city.StationNode(to.Value);
            if (!startNode.IsValid || !endNode.IsValid) return;
            bool freight = mode == TransitModeV2.RailFreight;
            if ((mode == TransitModeV2.RailPassenger || mode == TransitModeV2.RailFreight) &&
                !_city.Rails.CanEnterSingleTrackBlock(startNode, endNode))
            {
                service.Next = service.Stop;
                service.DepartureDelay = 0.5f;
                return;
            }
            int capacity = ConsistCapacity(mode, in service.Consist, service.HasConsist, from.Value, to.Value);
            if (service.HasConsist && RailStockCatalog.IsLocomotive(service.Consist.Locomotive) &&
                service.Consist.Cars != null && service.Consist.Cars.Length > 0)
            {
                float topSpeed = RailStockCatalog.Spec(service.Consist.Locomotive).MaxSpeedKmh / 3.6f;
                service.Vehicle = _city.Rails.DispatchTrain(startNode, endNode, service.Consist.Locomotive, service.Consist.Cars, topSpeed, freight);
            }
            else
            {
                bool isMetro = mode == TransitModeV2.Metro;
                int cars = freight ? _city.Transit.FreightCars(from.Value, to.Value) : isMetro ? MetroCars : 4;
                bool undergroundMetro = isMetro && _city.Rails.TryGetNode(startNode, out var startRailNode) && startRailNode.IsUnderground;
                float speed = freight ? 10f : undergroundMetro ? 18f : 14f;
                service.Vehicle = _city.Rails.DispatchTrain(startNode, endNode, cars, speed, freight, isMetro);
            }
            if (service.Vehicle.IsValid)
            {
                var fromPos = Flat(origin.Position);
                var toPos = Flat(destination.Position);
                if (freight)
                {
                    service.Payload = Payload(mode, fromPos, toPos, capacity);
                    service.FareRevenue = service.Payload * SupplyChainV2.HubGoodsExportPrice;
                }
                else
                    LoadPassengerLeg(service, mode, from.Value, fromPos, to.Value, toPos, capacity, ticketPrice);
            }
        }

        private static Vec2 Flat(Vec3 p) => new Vec2(p.X, p.Z);

        private void StepBus(Service service, float dt, bool night)
        {
            if (service.Vehicle.IsValid && !_fleet.TryGetVehicle(service.Vehicle, out _))
            {
                service.Vehicle = default;
                ClearShiftedRiders(service);
            }
            if (service.AtDepot && (!_city.Buildings.TryGet(service.Depot, out _) ||
                !_city.Buildings.TryGet(service.BayOwner, out _)))
            {
                Despawn(service);
                service.AtDepot = false;
                service.BayOwner = default;
            }
            if (service.Yard != YardPhase.None)
            {
                if (!AdvanceYard(service, dt)) return;
                if (service.Yard == YardPhase.Returning) EndDepotReturn(service, keepParked: service.MetricYard);
                else if (night) service.Yard = YardPhase.None;
                else if ((service.DepartureDelay -= dt) <= 0)
                {
                    service.DepartureDelay = 2;
                    if (_city.Transit.TryGetStop(service.Route.Stops[service.Stop], out var stop) &&
                        DriveBus(service, service.DepartureLane, service.DepartureDistance, stop)) service.Yard = YardPhase.None;
                }
                return;
            }
            if (service.Vehicle.IsValid && !service.Docked)
            {
                _fleet.TryGetVehicle(service.Vehicle, out var bus);
                Track(service);
                if (bus.DwellTimer > 0 && (service.Payload > 0 || service.ShiftedRiders?.Count > 0))
                {
                    AlightBus(service);
                    service.Stop = service.Next;
                }
                if (bus.Active && !bus.Parked) return;
                if (service.Homebound)
                {
                    if (!EnterYard(service)) EndDepotReturn(service);
                    return;
                }
                AlightBus(service);
                // End of the leg, just past the stop: wait there, parked, for the next departure.
                _fleet.ParkAtPose(service.Vehicle, service.Position, service.Forward);
                service.Docked = true;
                service.Stop = service.Next;
                service.DepartureDelay = StopDwellSeconds;
                if (_walkers != null && !night) BoardBusAtDockedStop(service);
                return;
            }
            if (service.Homebound)
            {
                if ((service.DepartureDelay -= dt) <= 0f && !TryHeadHome(service)) service.DepartureDelay = 2f;
                return;
            }
            if (_walkers != null && service.Docked && !service.AtDepot && !service.Homebound && !night)
                BoardBusAtDockedStop(service);
            service.DepartureDelay -= dt;
            if (service.DepartureDelay > 0) return;
            var mode = (TransitModeV2)service.Route.Mode;
            if (!night || mode == TransitModeV2.Tram || service.ShiftedRiders?.Count > 0)
            {
                Depart(service, mode);
                return;
            }
            if (service.Vehicle.IsValid && !service.AtDepot)
            {
                if (!TryHeadHome(service) && !_city.Buildings.TryGet(service.Depot, out _)) Despawn(service);
                service.DepartureDelay = 2;
            }
        }

        private static byte ResolveRoadTransitVariant(SavedTransitRoute route, int unitIndex) =>
            route.Mode == (int)TransitModeV2.Tram
                ? (byte)(route.ColorIndex & 15)
                : ((route.Id.Index + unitIndex) & 1) == 1
                    ? VehicleScaleCatalog.ElectricBusVariant(route.ColorIndex)
                    : (byte)0;

        // Routes a tram along embedded TramTrack lanes from a lane position to a tram stop.
        private bool DriveTram(Service service, LaneId start, float startDistance, SavedBusStop stop)
        {
            if (!_city.Lanes.TryFindTramStopLane(stop, out var end, out float endDistance)) return false;
            float destination = Math.Min(endDistance + StopOvershoot, _city.Lanes.EdgeLanes[end.Index].Length);
            if (!_city.Lanes.FindPath(start, end, RoadLaneAgents.Tram, _path, start == end && destination < startDistance, LanePreference.InnerLane)) return false;
            bool spawned = !service.Vehicle.IsValid;
            if (spawned) service.Vehicle = _fleet.Spawn(VehicleRole.Tram, _path, startDistance, service.BusVariant, destination);
            else if (!_fleet.UnparkAndRoute(service.Vehicle, _path, startDistance, destination)) return false;
            if (!service.Vehicle.IsValid) return false;
            service.Docked = false;
            Track(service);
            return true;
        }

        // Routes the service's bus (spawning one if it has none) from a lane position to just past a stop.
        private bool DriveBus(Service service, LaneId start, float startDistance, SavedBusStop stop)
        {
            if (!_city.Lanes.TryFindBusStopLane(stop, out var end, out float endDistance)) return false;
            float destination = Math.Min(endDistance + StopOvershoot, _city.Lanes.EdgeLanes[end.Index].Length);
            if (!_city.Lanes.FindPath(start, end, RoadLaneAgents.Bus, _path, start == end && destination < startDistance, LanePreference.OuterLane)) return false;
            bool spawned = !service.Vehicle.IsValid;
            if (spawned) service.Vehicle = _fleet.Spawn(VehicleRole.Bus, _path, startDistance, service.BusVariant, destination);
            else if (!_fleet.UnparkAndRoute(service.Vehicle, _path, startDistance, destination)) return false;
            if (!service.Vehicle.IsValid) return false;
            if (!_fleet.SetBusStop(service.Vehicle, new BusStopV2(stop.EdgeId.Value, stop.Distance, stop.Side), 4) && spawned)
            {
                Despawn(service);
                return false;
            }
            service.Docked = false;
            Track(service);
            return true;
        }

        private bool StepRetiring(Service service, float dt)
        {
            if (!_fleet.TryGetVehicle(service.Vehicle, out var bus)) return false;
            if (service.AtDepot) { Despawn(service); return false; }
            if (service.Yard != YardPhase.None)
            {
                if (!AdvanceYard(service, dt)) return true;
                if (service.Yard == YardPhase.Returning)
                {
                    EndDepotReturn(service);
                    return false;
                }
                service.Yard = YardPhase.None;
            }
            if (!service.Docked)
            {
                Track(service);
                if (bus.Active && !bus.Parked) return true;
                if (service.Homebound)
                {
                    if (EnterYard(service)) return true;
                    EndDepotReturn(service);
                    return false;
                }
            }
            service.DepartureDelay -= dt;
            if (service.DepartureDelay > 0) return true;
            if (TryHeadHome(service)) return true;
            if (_city.Buildings.TryGet(service.Depot, out _))
            {
                if (!service.Docked) _fleet.ParkAtPose(service.Vehicle, service.Position, service.Forward);
                service.Docked = true;
                service.Homebound = false;
                service.DepartureDelay = 2;
                return true;
            }
            // A route that never had a depot ends at its last stop.
            Despawn(service);
            return false;
        }

        private bool TryHeadHome(Service service)
        {
            if (!_city.Buildings.TryGet(service.Depot, out var depot) ||
                !Locate(service.Position, out var start, out float distance)) return false;
            var gate = Gate(depot, false);
            if (!PathHome(gate, false, start, distance, out float end) &&
                !PathHome(gate, true, start, distance, out end)) return false;
            if (!service.Docked) _fleet.ParkAtPose(service.Vehicle, service.Position, service.Forward);
            if (!_fleet.UnparkAndRoute(service.Vehicle, _path, distance, end)) return false;
            service.Docked = false;
            service.Homebound = true;
            return true;
        }

        private EntityId FindDepot(SavedBusStop stop, out bool reachable)
        {
            reachable = false;
            EntityId nearest = default;
            if (!_city.Lanes.TryFindBusStopLane(stop, out var stopLane, out float distance)) return nearest;
            _city.Lanes.SampleLane(stopLane, distance, out var position, out _);
            float best = float.PositiveInfinity;
            _city.Buildings.CopyIds(_depots);
            foreach (var id in _depots)
            {
                if (!_city.Buildings.TryGet(id, out var b) || b.Model != BuildingModel.BusDepot ||
                    b.ParentBuildingId.IsValid || !b.Access.IsValid) continue;
                float separation = (Flat(b.Position) - Flat(position)).LengthSq;
                if (separation >= best) continue;
                var exit = Gate(b, true);
                if (!CanLeave(exit, false, stopLane, distance) && !CanLeave(exit, true, stopLane, distance)) continue;
                var entrance = Gate(b, false);
                if (!PathHome(entrance, false, stopLane, distance, out _) &&
                    !PathHome(entrance, true, stopLane, distance, out _)) continue;
                reachable = true;
                if (DepotRoutes(id) >= _city.Buildings.MaxVehicles(id)) continue;
                best = separation;
                nearest = id;
            }
            return nearest;
        }

        internal BusDepotStatus DepotStatus(in SavedTransitRoute route)
        {
            if (HasDepot(route.Id.Value)) return BusDepotStatus.Assigned;
            if (route.Stops == null || route.Stops.Length < 2 || !_city.Transit.TryGetStop(route.Stops[0], out var first))
                return BusDepotStatus.NoDepot;
            return FindDepot(first, out bool reachable).IsValid ? BusDepotStatus.Assigned :
                reachable ? BusDepotStatus.Waiting : BusDepotStatus.NoDepot;
        }

        private bool CanLeave(RoadAccessPoint exit, bool far, LaneId stop, float distance) =>
            DepotLane(exit, far, out var start, out float s) &&
            _city.Lanes.FindPath(start, stop, RoadLaneAgents.Bus, _path, start == stop && distance < s, LanePreference.OuterLane);

        internal RoadAccessPoint Gate(in BuildingEntity depot, bool exit)
        {
            if (!CampusCatalog.TryLayout(depot, out var campus)) return depot.Access;
            var point = Flat(YardGate(depot, campus, exit));
            if (CampusCatalog.HasMetricBusYard(depot))
            {
                var road = _city.Buildings.FindNearbyRoadAccess(point, 16);
                return road.IsValid && Vec3.Dot(road.OutwardNormal, YardFront(depot)) < -.5f ? road : default;
            }
            var gate = depot.Access;
            if (!_city.Roads.TryGetEdge(gate.EdgeId, out var edge)) return gate;
            gate.Distance = edge.Curve.ClosestPoint(point, out _, out _);
            return gate;
        }

        private static Vec3 YardGate(in BuildingEntity depot, CampusDefinition campus, bool exit)
        {
            var side = exit ? campus.Exit ?? campus.Entrance : campus.Entrance;
            var point = CampusCatalog.GatePoint(depot.Footprint, side);
            return new Vec3(point.X, depot.Position.Y + .12f, point.Z);
        }

        // The depot gate's own side first; on a dead-end street without a turn the far side is the only way out or in.
        private bool DepotLane(RoadAccessPoint access, bool far, out LaneId lane, out float distance)
        {
            if (far) access.Side = (sbyte)-access.Side;
            return _city.Lanes.TryFindAccessLane(access, RoadLaneAgents.Bus, out lane, out distance);
        }

        private bool LeaveDepot(Service service, in BuildingEntity depot, SavedBusStop stop)
        {
            var access = Gate(depot, true);
            if (!_fleet.HasRoomFor(VehicleRole.Bus) || !CampusCatalog.TryLayout(depot, out var campus) ||
                !_city.Lanes.TryFindBusStopLane(stop, out var end, out float target)) return false;
            if (!SelectLane(false, out var lane, out float distance) && !SelectLane(true, out lane, out distance)) return false;
            var gate = YardGate(depot, campus, true);
            var forward = access.OutwardNormal * -1;
            var start = gate - forward * 4;
            service.MetricYard = CampusCatalog.HasMetricBusYard(depot);
            if (service.MetricYard)
            {
                if (!FindBay(service, depot, out start)) return false;
                ConfigureAisle(service, depot, gate, start);
                forward = YardFront(depot);
            }
            if (!service.Vehicle.IsValid)
                service.Vehicle = _fleet.SpawnParked(VehicleRole.Bus, service.BusVariant, start, forward);
            else if (!_fleet.ParkAtPose(service.Vehicle, start, forward)) return false;
            if (!service.Vehicle.IsValid) return false;
            // Leaving the yard takes this bus to its own boarding stop, before the first passenger leg.
            service.Next = service.Stop;
            service.Docked = true;
            service.AtDepot = false;
            service.Position = start;
            service.Forward = forward;
            service.DepartureLane = lane;
            service.DepartureDistance = distance;
            service.DepartureDelay = 0;
            service.Yard = YardPhase.Leaving;
            service.GatePoint = gate;
            _city.Lanes.SampleLane(lane, distance, out service.YardEnd, out _);
            return true;

            bool SelectLane(bool far, out LaneId laneId, out float at) =>
                DepotLane(access, far, out laneId, out at) &&
                _city.Lanes.FindPath(laneId, end, RoadLaneAgents.Bus, _path, laneId == end && target < at, LanePreference.OuterLane);
        }

        private bool EnterYard(Service service)
        {
            if (!_city.Buildings.TryGet(service.Depot, out var depot) || !CampusCatalog.TryLayout(depot, out var campus) ||
                !_fleet.ParkAtPose(service.Vehicle, service.Position, service.Forward)) return false;
            service.Yard = YardPhase.Returning;
            service.GatePoint = YardGate(depot, campus, false);
            service.YardEnd = service.GatePoint + depot.Access.OutwardNormal * 4;
            service.MetricYard = CampusCatalog.HasMetricBusYard(depot);
            if (service.MetricYard)
            {
                if (!FindBay(service, depot, out service.YardEnd)) return false;
                ConfigureAisle(service, depot, service.GatePoint, service.YardEnd);
            }
            service.Docked = true;
            return true;
        }

        private static Vec3 YardFront(in BuildingEntity depot)
        {
            var axis = depot.Footprint.Axis.PerpLeft;
            return new Vec3(axis.X, 0, axis.Z);
        }

        private static void ConfigureAisle(Service service, in BuildingEntity depot, Vec3 gate, Vec3 bay)
        {
            var front = YardFront(depot);
            service.AisleGate = gate + front * (CampusCatalog.BusBayAisleZ - depot.Footprint.HalfDepth);
            float localBayZ = Vec3.Dot(bay - depot.Position, front);
            service.AisleBay = bay + front * (CampusCatalog.BusBayAisleZ - localBayZ);
            service.YardLeg = 0;
            service.CrossingYard = false;
        }

        private bool FindBay(Service service, in BuildingEntity depot, out Vec3 position)
        {
            if (_city.Buildings.TryGet(service.BayOwner, out var previous) &&
                (previous.Id == depot.Id || previous.ParentBuildingId == depot.Id) &&
                CampusCatalog.TryBusBay(previous, service.BayIndex, out position)) return true;
            if (FindLocalBay(depot, 10, out position)) return true;
            _city.Buildings.CopyIds(_yardModules);
            foreach (var id in _yardModules)
                if (_city.Buildings.TryGet(id, out var shed) && shed.ParentBuildingId == depot.Id &&
                    shed.ExtensionKind == BuildingExtensionKind.BusShed && FindLocalBay(shed, 6, out position))
                    return true;
            return false;

            bool FindLocalBay(in BuildingEntity owner, int count, out Vec3 point)
            {
                for (int bay = 0; bay < count; bay++)
                {
                    if (!CampusCatalog.TryBusBay(owner, bay, out point)) break;
                    if (BayInUse(owner.Id, bay, service)) continue;
                    service.BayOwner = owner.Id;
                    service.BayIndex = bay;
                    return true;
                }
                point = default;
                return false;
            }
        }

        private bool BayInUse(EntityId owner, int bay, Service self)
        {
            foreach (var group in _services.Values)
                foreach (var unit in group.Units)
                    if (unit != self && unit.BayOwner == owner && unit.BayIndex == bay) return true;
            foreach (var unit in _retiring)
                if (unit != self && unit.BayOwner == owner && unit.BayIndex == bay) return true;
            return false;
        }

        private bool YardOccupied(Service self)
        {
            foreach (var group in _services.Values)
                foreach (var unit in group.Units)
                    if (unit != self && unit.Depot == self.Depot && unit.CrossingYard && unit.Vehicle.IsValid) return true;
            foreach (var unit in _retiring)
                if (unit != self && unit.Depot == self.Depot && unit.CrossingYard && unit.Vehicle.IsValid) return true;
            return false;
        }

        private bool AdvanceYard(Service service, float dt)
        {
            if (!service.Vehicle.IsValid) { service.Yard = YardPhase.None; return false; }
            float remaining = dt * 6;
            if (service.MetricYard)
            {
                if (!service.CrossingYard)
                {
                    if (YardOccupied(service)) return false;
                    service.CrossingYard = true;
                }
                bool returning = service.Yard == YardPhase.Returning;
                while (service.YardLeg < 4)
                {
                    var target = service.YardLeg switch
                    {
                        0 => returning ? service.GatePoint : service.AisleBay,
                        1 => service.AisleGate,
                        2 => returning ? service.AisleBay : service.GatePoint,
                        _ => service.YardEnd
                    };
                    if (!MoveTowards(target, returning && service.YardLeg == 3)) return false;
                    service.YardLeg++;
                }
                service.CrossingYard = false;
                return true;
            }
            if (!MoveTowards(service.GatePoint)) return false;
            service.GatePoint = service.YardEnd;
            return MoveTowards(service.YardEnd);

            bool MoveTowards(Vec3 target, bool reverse = false)
            {
                var delta = target - service.Position;
                float distance = delta.Length;
                if (distance < .001f) return true;
                float step = Math.Min(remaining, distance);
                if (step <= 0) return false;
                var forward = delta / distance;
                if (new Vec2(forward.X, forward.Z).LengthSq > .01f) service.Forward = reverse ? forward * -1 : forward;
                service.Position += forward * step;
                remaining -= step;
                _fleet.MoveParkedPose(service.Vehicle, service.Position, service.Forward, step);
                return step == distance;
            }
        }

        private void EndDepotReturn(Service service, bool keepParked = false)
        {
            if (!keepParked) Despawn(service);
            service.AtDepot = keepParked;
            service.Yard = YardPhase.None;
            service.Homebound = false;
            service.Stop = 0;
            service.Direction = 1;
        }

        private bool PathHome(RoadAccessPoint access, bool far, LaneId start, float startDistance, out float endDistance) =>
            DepotLane(access, far, out var end, out endDistance) &&
            _city.Lanes.FindPath(start, end, RoadLaneAgents.Bus, _path, start == end && endDistance < startDistance, LanePreference.OuterLane);

        private bool Locate(Vec3 position, out LaneId lane, out float distance) =>
            Locate(position, RoadLaneAgents.Bus, out lane, out distance);

        private bool Locate(Vec3 position, RoadLaneAgents agent, out LaneId lane, out float distance)
        {
            distance = 0;
            if (!_city.Lanes.FindNearestLane(Flat(position), agent, out lane, out distance)) return false;
            if (lane.IsConnector) { lane = _city.Lanes.Connectors[lane.Index].Outgoing; distance = 0; }
            _city.Lanes.SampleLane(lane, distance, out var onLane, out _);
            return (Flat(onLane) - Flat(position)).LengthSq <= 64;
        }

        private void Track(Service service)
        {
            if (!_fleet.SampleVehiclePose(service.Vehicle, out var position, out var forward, out _)) return;
            service.Position = position;
            if (forward.LengthSq > 1e-6f) service.Forward = forward;
        }

        private void Respawn(Service service)
        {
            if (!service.Vehicle.IsValid) return;
            var role = service.Route.Mode == (int)TransitModeV2.Tram ? VehicleRole.Tram : VehicleRole.Bus;
            service.Vehicle = _fleet.SpawnParked(role, service.BusVariant, service.Position, service.Forward);
            if (service.Yard == YardPhase.Leaving)
            {
                if (_city.Buildings.TryGet(service.Depot, out var depot))
                {
                    var access = Gate(depot, true);
                    if (DepotLane(access, false, out service.DepartureLane, out service.DepartureDistance) ||
                         DepotLane(access, true, out service.DepartureLane, out service.DepartureDistance))
                        _city.Lanes.SampleLane(service.DepartureLane, service.DepartureDistance, out service.YardEnd, out _);
                    else service.Yard = YardPhase.None;
                }
                else service.Yard = YardPhase.None;
            }
            service.Docked = true;
            service.Homebound = false;
            service.DepartureDelay = 1;
            service.Payload = 0;
            ClearShiftedRiders(service);
            service.FareRevenue = service.FareSubsidy = 0;
        }

        private void Despawn(Service service)
        {
            _fleet.Despawn(service.Vehicle);
            service.Vehicle = default;
            service.Docked = false;
            service.CrossingYard = false;
            ClearShiftedRiders(service);
        }

        private bool TryGetFreeTransitSponsor(Vec2 from, Vec2 to, out EntityId sponsor)
        {
            var districts = _city.Districts;
            if (districts != null)
            {
                if (districts.TryFindDistrictAt(from, out sponsor) &&
                    ((CityPolicy)districts.PolicyFlagsAt(sponsor) & CityPolicy.FreePublicTransit) != 0)
                    return true;
                if (districts.TryFindDistrictAt(to, out sponsor) &&
                    ((CityPolicy)districts.PolicyFlagsAt(sponsor) & CityPolicy.FreePublicTransit) != 0)
                    return true;
            }
            sponsor = default;
            return (_city.Economy.GlobalPolicies & CityPolicy.FreePublicTransit) != 0;
        }

        private int PassengerPayload(TransitModeV2 mode, Vec2 from, Vec2 to, int capacity, int ticketPrice, bool free)
        {
            int riders = Payload(mode, from, to, capacity);
            if (free || ticketPrice == 0)
                return Math.Min(capacity, (riders * 125 + 50) / 100);
            if (ticketPrice != FarePerRider(mode) && riders > 0)
            {
                float elasticity = ComputeTicketPriceElasticity(mode, ticketPrice);
                riders = Math.Clamp((int)MathF.Round(riders * elasticity), 1, capacity);
            }
            return riders;
        }

        private int Payload(TransitModeV2 mode, Vec2 from, Vec2 to, int capacity)
        {
            bool freight = mode == TransitModeV2.RailFreight;
            int supply = Catchment(from, to, capacity, freight, true);
            return supply == 0 ? 0 : Catchment(to, from, supply, freight, false);
        }

        private int Catchment(Vec2 center, Vec2 other, int capacity, bool freight, bool origin)
        {
            const float radius = CatchmentRadius;
            _city.Buildings.QueryBuildings(new Bounds2D(center.X - radius, center.Z - radius, center.X + radius, center.Z + radius), _nearby);
            int amount = 0;
            foreach (var id in _nearby)
            {
                ref var b = ref _city.Buildings.GetSimulationRef(id);
                var position = Flat(b.Position);
                float distance = (position - center).LengthSq;
                if (!b.Access.IsValid || b.Level == 0 || distance > radius * radius ||
                    distance >= (position - other).LengthSq) continue;
                if (freight)
                {
                    if (b.Model == BuildingModel.CargoPort)
                        amount += capacity;
                    else if (b.Type == CellType.Industrial || (!origin && b.Type == CellType.Commercial))
                        amount += b.Level * (origin ? 4 : 8);
                    else if (origin && (BuildingRules.IsFarm(b.Model) || b.Model == BuildingModel.RiceMill || b.Model == BuildingModel.FarmWarehouse))
                        amount += 8;
                }
                else if (b.Type == CellType.Residential) amount += b.ResidentCount;
                else if (!origin && b.Type is CellType.Commercial or CellType.Industrial) amount += b.Level * 4;
                if (amount >= capacity) return capacity;
            }
            return amount;
        }
    }
}
