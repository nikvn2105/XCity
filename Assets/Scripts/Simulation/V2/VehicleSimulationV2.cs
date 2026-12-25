using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum VehicleRole : byte { Car, Bus, Garbage, Freight, Emergency, OutsideTraffic, Hearse, Tram }

    public struct VehicleAgent
    {
        public EntityId Id;
        public VehicleRole Role;
        public LaneId CurrentLane;
        // Metres to the centre of the vehicle, m/s and metres respectively.
        public float Distance, Speed, MaxSpeed, Length, Travelled, SpawnAge;
        public byte VisualVariant;
        public bool PullingOver, Active, Parked;
        public bool HasPriority { get; internal set; }
        public bool ConcealedInParking;
        public float LateralPullOffset, DwellTimer;
    }

    public readonly struct BusStopV2
    {
        public readonly EntityId EdgeId;
        // Metres from RoadEdge.StartNode on the reference spline; side faces increasing spline distance.
        public readonly float Distance;
        public readonly sbyte Side;
        public BusStopV2(EntityId edgeId, float distance, sbyte side) =>
            (EdgeId, Distance, Side) = (edgeId, distance, side);
    }

    public readonly struct RoadsideParkingSlot
    {
        public readonly LaneId Lane;
        public readonly float Distance, Length, LateralOffset;
        internal RoadsideParkingSlot(LaneId lane, float distance, float lateralOffset) =>
            (Lane, Distance, Length, LateralOffset) = (lane, distance, 5.5f, lateralOffset);
    }

    public sealed class VehicleSimulationV2
    {
        // The paint sits just upstream of the crosswalk in RoadRibbonRenderer.
        public const float StopLineNear = 2.2f, StopLineFar = 2.4f;
        public const float StopMargin = StopLineFar + .5f;
        internal event Action<EntityId> BusArrived;
        public int FleetVersion { get; private set; }
        public const float VisualSpeedScale = 1.6f;
        public const float BaseAcceleration = 6.5f;
        public const float BaseBraking = 8.5f;
        public const float RerouteCooldownSeconds = 8f;
        private const float Gap = 1f;
        private const float PullWidth = 2.5f, PullRoll = 1.75f;
        // Reserve the swept length for both strokes before committing to the curb.
        private static bool InPullPath(float delta) => delta > -6f && delta < 6f + 2 * PullRoll;
        private const float LaneChangeLength = 10f;
        // One returned route per fleet suffices for repeated equal-length trips.
        private LaneId[] _spareRoute;
        private Trip _spareGarbageTrip;
        private sealed class Trip
        {
            internal VehicleAgent Agent;
            internal LaneId[] Route;
            internal int RouteCount, Index, HoldCount;
            internal ConnectorHold[] Holds = new ConnectorHold[4];
            internal readonly Entry Body = new Entry(), Shadow = new Entry();
            internal float Destination = float.PositiveInfinity;
            internal float ChangeOffset, ChangeStart, ChangeLength, ChangeAtStop;
            internal int StopIndex = -1;
            internal float StopDistance, Dwell, CurbOffset;
            internal bool Departing, CustomParked;
            internal int ParkedSlot = -1;
            internal Vec3 ParkedPosition, ParkedForward;
            internal LaneId StopSignYieldedLane;
            internal float RerouteCooldown;
            internal float JunctionWait;
            internal Trip YieldTo;
            internal Trip Helping, HelpedBy;
            internal float PullProgress, PullRate, PullSteer, PullLimit, DepartureWidth, DepartureRun;
            internal LaneId RequestedLane;
            internal float RequestedDistance;
            internal Trip NextFree;

            internal void ResetGarbageTrip()
            {
                NextFree = null;
                Index = 0;
                StopIndex = ParkedSlot = -1;
                ChangeOffset = ChangeStart = ChangeLength = StopDistance = Dwell = CurbOffset = RerouteCooldown = JunctionWait = 0f;
                Departing = CustomParked = false;
                ParkedPosition = ParkedForward = default;
                StopSignYieldedLane = default;
            }
        }
        // Only a responder passing a stationary car fully on the shoulder
        // may change the longitudinal order. Keep both entries throughout.
        // A lane-changing vehicle occupies both lists until its lateral blend completes.
        private sealed class Entry
        {
            internal Trip Trip;
            internal Entry Ahead, Behind;
            internal LaneId Lane;
            internal float Distance;
        }
        private struct ConnectorHold { internal int ConnectorIndex; internal float Until; }
        private readonly LaneGraph _graph;
        private readonly TrafficSignalSystemV2 _signals;
        private TrafficCalculationV2 _traffic;
        private readonly List<LaneId> _rerouteBuffer = new List<LaneId>(64);
        private readonly Entry[] _first, _last;
        private readonly Trip[] _mergeRequest;
        private readonly (Entry Follower, float At)[] _mergeTurn;
        private readonly int _edgeLaneCount;
        private readonly int[] _connectorHoldCount;
        private readonly bool[] _roundaboutLane;
        private readonly LaneId[] _roundaboutContinuation;
        private readonly List<ConnectorLane>[] _laneConnectors;
        private readonly Dictionary<EntityId, List<LaneId>> _roundaboutIncoming = new Dictionary<EntityId, List<LaneId>>();
        private const float RoundaboutWaitSeconds = 4f;
        private readonly EntityPool<Trip> _pool = new EntityPool<Trip>();
        private readonly List<Trip> _trips = new List<Trip>();
        private readonly List<RoadsideParkingSlot> _slots = new List<RoadsideParkingSlot>();
        private readonly EntityId[] _parked;
        internal event Action<VehicleAgent, EdgeLane> EnteredGate, ExitedGate;

        public IReadOnlyList<RoadsideParkingSlot> ParkingSlots => _slots;
        public bool IsCurrent => _signals.IsCurrent;
        public int Count => _trips.Count;
        public int RerouteCount { get; private set; }
        internal double SimulatedSeconds { get; private set; }
        internal void BindTraffic(TrafficCalculationV2 traffic) => _traffic = traffic;
        public bool TryCopyVehicleRoute(EntityId id, List<LaneId> destination)
        {
            if (destination == null) return false;
            destination.Clear();
            if (!_pool.TryGet(id, out var t) || t.Route == null) return false;
            for (int i = t.Index; i < t.RouteCount; i++) destination.Add(t.Route[i]);
            return true;
        }
        public bool TryGetVehicleEndpoints(EntityId id, out LaneId originLane, out LaneId destinationLane)
        {
            originLane = default;
            destinationLane = default;
            if (!_pool.TryGet(id, out var t) || t.Route == null || t.RouteCount <= 0) return false;
            originLane = t.Route[0];
            destinationLane = t.Route[t.RouteCount - 1];
            return true;
        }
        // An explicitly limited fleet reserves room for buses and freight. Normal city fleets are unlimited.
        public int Budget { get; set; } = int.MaxValue;
        public static int BudgetForGraphics(int level) => level <= 0 ? 400 : level == 1 ? 700 : level == 2 ? 1000 : 1400;
        public bool HasRoomFor(VehicleRole role) => role == VehicleRole.Emergency ||
            Budget == int.MaxValue ||
            _trips.Count < (role == VehicleRole.Car || role == VehicleRole.OutsideTraffic ? Budget - Budget / 10 : Budget);
        public VehicleAgent GetVehicle(int index) => _trips[index].Agent;
        public VehicleSimulationV2(RoadNetworkV2 network, LaneGraph graph, TrafficSignalSystemV2 signals)
        {
            if (signals.Graph != graph || !signals.IsCurrent || graph.SourceNetwork != network)
                throw new ArgumentException("Vehicle and signal graphs must share a topology.");
            _graph = graph;
            _signals = signals;
            _edgeLaneCount = graph.EdgeLanes.Count;
            _first = new Entry[_edgeLaneCount + graph.Connectors.Count];
            _last = new Entry[_first.Length];
            _mergeRequest = new Trip[_edgeLaneCount];
            _mergeTurn = new (Entry, float)[_edgeLaneCount];
            _connectorHoldCount = new int[graph.Connectors.Count];
            _roundaboutLane = new bool[_edgeLaneCount];
            _roundaboutContinuation = new LaneId[_edgeLaneCount];
            _laneConnectors = new List<ConnectorLane>[_edgeLaneCount];
            foreach (var lane in graph.EdgeLanes)
            {
                if (!network.TryGetEdge(lane.EdgeId, out var road)) continue;
                if (JunctionSolver.TryGetRoundaboutCenter(network, road, out _))
                {
                    _roundaboutLane[lane.Id.Index] = true;
                    if (!_roundaboutIncoming.TryGetValue(lane.ToNode, out var incoming))
                        _roundaboutIncoming.Add(lane.ToNode, incoming = new List<LaneId>(3));
                    incoming.Add(lane.Id);
                }
                var profile = RoadProfile.Get(road);
                if (!profile.CurbParkingAllowed) continue;
                bool rightCurb = !lane.RightAdjacentLane.IsValid;
                bool leftCurb = road.Kind == RoadKind.OneWay && !lane.LeftAdjacentLane.IsValid;
                if (!rightCurb && !leftCurb) continue;
                // Center the parked vehicle inside the dedicated parking shoulder, completely outside the driving lane.
                float shoulderCenter = lane.Width * 0.5f + profile.ParkingShoulder * 0.5f;
                if (rightCurb)
                {
                    for (float center = 8.75f; center + 2.75f <= lane.Length - 6; center += 5.5f)
                        _slots.Add(new RoadsideParkingSlot(lane.Id, center, shoulderCenter));
                }
                if (leftCurb)
                {
                    for (float center = 8.75f; center + 2.75f <= lane.Length - 6; center += 5.5f)
                        _slots.Add(new RoadsideParkingSlot(lane.Id, center, -shoulderCenter));
                }
            }
            foreach (var turn in graph.Connectors)
            {
                (_laneConnectors[turn.Incoming.Index] ??= new List<ConnectorLane>(2)).Add(turn);
                (_laneConnectors[turn.Outgoing.Index] ??= new List<ConnectorLane>(2)).Add(turn);
                if (!IsRoundaboutLane(turn.Incoming) || !IsRoundaboutLane(turn.Outgoing)) continue;
                var incoming = graph.EdgeLanes[turn.Incoming.Index];
                var outgoing = graph.EdgeLanes[turn.Outgoing.Index];
                var previous = _roundaboutContinuation[incoming.Id.Index];
                if (!previous.IsValid || incoming.LaneIndex == outgoing.LaneIndex)
                    _roundaboutContinuation[incoming.Id.Index] = turn.Id;
            }
            _parked = new EntityId[_slots.Count];
            network.ActiveFleet = this;
        }
        public bool IsParkingSlotFree(int slot) => (uint)slot < (uint)_parked.Length && !_parked[slot].IsValid;

        public bool ParkAtSlot(EntityId id, int slot)
        {
            if (!_signals.IsCurrent || !_pool.TryGet(id, out var t) || (uint)slot >= (uint)_parked.Length) return false;
            if (t.ParkedSlot != slot && !TryReserveParkingSlot(id, slot)) return false;
            if (t.ParkedSlot >= 0 && t.ParkedSlot != slot) ReleaseParkingSlot(id, t.ParkedSlot);
            Remove(t.Body); Remove(t.Shadow); ReleaseCleared(t, true);
            if (t.Agent.HasPriority) SetPriority(id, false);
            ClearRequests(t);
            t.YieldTo = null;
            t.PullProgress = t.PullSteer = t.PullRate = 0;
            var curb = _slots[slot];
            t.ParkedSlot = slot;
            t.CustomParked = false;
            t.Agent.CurrentLane = curb.Lane;
            t.Agent.Distance = curb.Distance;
            t.Agent.Speed = 0;
            t.Agent.DwellTimer = 0;
            t.Agent.PullingOver = true;
            t.Agent.Parked = true;
            t.Agent.Active = true;
            t.Agent.LateralPullOffset = curb.LateralOffset;
            FleetVersion++;
            return true;
        }

        public bool ParkAtPose(EntityId id, Vec3 position, Vec3 forward)
        {
            if (!_signals.IsCurrent || !_pool.TryGet(id, out var t)) return false;
            if (t.ParkedSlot >= 0) { ReleaseParkingSlot(id, t.ParkedSlot); t.ParkedSlot = -1; }
            Remove(t.Body); Remove(t.Shadow); ReleaseCleared(t, true);
            if (t.Agent.HasPriority) SetPriority(id, false);
            ClearRequests(t);
            t.YieldTo = null;
            t.PullProgress = t.PullSteer = t.PullRate = 0;
            t.CustomParked = true;
            t.ParkedPosition = position;
            t.ParkedForward = forward.LengthSq > 1e-6f ? forward.Normalized : new Vec3(1, 0, 0);
            t.Agent.Speed = 0;
            t.Agent.DwellTimer = 0;
            t.Agent.PullingOver = true;
            t.Agent.Parked = true;
            t.Agent.Active = true;
            t.Agent.LateralPullOffset = 0;
            FleetVersion++;
            return true;
        }

        internal void SetParkingVisibility(EntityId id, bool visible)
        {
            if (!_pool.TryGet(id, out var trip) || !trip.CustomParked || trip.Agent.ConcealedInParking == !visible) return;
            trip.Agent.ConcealedInParking = !visible;
            FleetVersion++;
        }

        internal void MoveParkedPose(EntityId id, Vec3 position, Vec3 forward, float travelled)
        {
            if (!_pool.TryGet(id, out var trip) || !trip.CustomParked) return;
            trip.ParkedPosition = position;
            trip.ParkedForward = forward;
            trip.Agent.Travelled += travelled;
        }

        internal bool CanRedirect(EntityId id) =>
            _signals.IsCurrent && _pool.TryGet(id, out var t) && t.Agent.Active && !t.Agent.Parked &&
            !t.Agent.CurrentLane.IsConnector && !t.Shadow.Lane.IsValid && !t.Agent.PullingOver;

        // Only replace the remaining path. Keep the body, speed and rear clearance at junctions.
        internal void RedirectEmergency(EntityId id, IReadOnlyList<LaneId> route, float destination)
        {
            _pool.TryGet(id, out var t);
            ClearRequests(t);
            if (t.Route.Length < route.Count) t.Route = new LaneId[route.Count];
            for (int i = 0; i < route.Count; i++) t.Route[i] = route[i];
            t.RouteCount = route.Count;
            t.Index = 0;
            t.Destination = destination;
            t.RerouteCooldown = t.JunctionWait = 0;
        }

        internal bool LeaveScene(EntityId id, IReadOnlyList<LaneId> route, float start, float destination,
            Vec3 position, Vec3 forward)
        {
            var first = route[0];
            if (!CanMergeFromParking(id, first, start)) return false;
            _graph.SampleLane(first, start, out var point, out var tangent);
            float offset = Vec3.Dot(position - point, new Vec3(tangent.Z, 0, -tangent.X).Normalized);
            if (!UnparkAndRoute(id, route, start, destination)) return false;
            if (Vec3.Dot(forward, tangent) <= 0)
            {
                OppositeDepartures++;
                return true;
            }
            if (Math.Abs(offset) < .001f) return true;
            _pool.TryGet(id, out var trip);
            trip.Agent.LateralPullOffset = trip.DepartureWidth = offset;
            trip.Agent.PullingOver = true;
            trip.PullProgress = 1;
            trip.DepartureRun = 0;
            trip.PullLimit = Math.Min(Length(first) - trip.Agent.Length * .5f - StopMargin,
                route.Count == 1 ? destination : route[1].IsConnector ? float.PositiveInfinity : MergeLimit(trip));
            return true;
        }

        internal int OppositeDepartures { get; private set; }

        public bool UnparkAndRoute(EntityId id, IReadOnlyList<LaneId> route, float startDistance = 0, float destination = float.PositiveInfinity)
        {
            if (!_signals.IsCurrent || !_pool.TryGet(id, out var t) || route == null || route.Count == 0 || !float.IsFinite(startDistance))
                return false;
            for (int i = 0; i < route.Count; i++)
            {
                var lane = route[i];
                if (!lane.IsValid || (lane.IsConnector ? lane.Index >= _graph.Connectors.Count : lane.Index >= _graph.EdgeLanes.Count))
                    return false;
                var allowed = lane.IsConnector ? _graph.Connectors[lane.Index].AllowedAgents : _graph.EdgeLanes[lane.Index].AllowedAgents;
                if ((allowed & Mask(t.Agent.Role)) == 0 || i > 0 && !Connected(route[i - 1], lane)) return false;
            }
            var first = route[0];
            if (first.IsConnector || startDistance < 0 || startDistance > Length(first))
                return false;
            if (float.IsNaN(destination) || destination < 0 ||
                destination < float.PositiveInfinity && (destination > Length(route[route.Count - 1]) ||
                    route.Count == 1 && destination < startDistance)) return false;
            if (!RoomToStart(route, startDistance, t.Agent.Length, destination, t)) return false;
            if (!t.Agent.Parked)
            {
                ClearRequests(t);
                Remove(t.Body);
                Remove(t.Shadow);
                ReleaseCleared(t, true);
            }
            if (t.ParkedSlot >= 0) { ReleaseParkingSlot(id, t.ParkedSlot); t.ParkedSlot = -1; }
            t.CustomParked = false;
            t.Agent.ConcealedInParking = false;
            if (t.Route == null || t.Route.Length < route.Count) t.Route = new LaneId[route.Count];
            t.RouteCount = route.Count;
            for (int i = 0; i < route.Count; i++) t.Route[i] = route[i];
            t.Index = 0; t.StopIndex = -1; t.Departing = false; t.Destination = destination; t.RerouteCooldown = 0f;
            t.JunctionWait = 0f;
            t.YieldTo = null;
            t.PullProgress = t.PullSteer = t.PullRate = 0;
            t.Agent.CurrentLane = first;
            t.Agent.Distance = startDistance;
            t.Agent.Speed = 0;
            t.Agent.DwellTimer = 0;
            t.Agent.PullingOver = false;
            t.Agent.Parked = false;
            t.Agent.Active = true;
            t.Agent.LateralPullOffset = 0;
            Insert(t.Body, first, startDistance);
            FleetVersion++;
            return true;
        }

        public bool TryReserveParkingSlot(EntityId vehicle, int slot)
        {
            if (!_signals.IsCurrent || !_pool.IsAlive(vehicle) || (uint)slot >= _parked.Length || _parked[slot].IsValid) return false;
            var curb = _slots[slot];
            for (var e = _first[Key(curb.Lane)]; e != null; e = e.Ahead)
                if (e.Trip.YieldTo != null && InPullPath(curb.Distance - e.Distance)) return false;
            _parked[slot] = vehicle;
            return true;
        }
        public bool ReleaseParkingSlot(EntityId vehicle, int slot)
        {
            if (!vehicle.IsValid || (uint)slot >= _parked.Length || _parked[slot] != vehicle) return false;
            _parked[slot] = default;
            return true;
        }
        private int Key(LaneId lane) => lane.Index + (lane.IsConnector ? _edgeLaneCount : 0);
        private bool IsRoundaboutLane(LaneId lane) => lane.IsValid && !lane.IsConnector && _roundaboutLane[lane.Index];
        private float Length(LaneId lane) => lane.IsConnector ? _graph.Connectors[lane.Index].Length : _graph.EdgeLanes[lane.Index].Length;
        private bool Adjacent(LaneId a, LaneId b) => !a.IsConnector && !b.IsConnector &&
            (_graph.EdgeLanes[a.Index].RightAdjacentLane == b || _graph.EdgeLanes[a.Index].LeftAdjacentLane == b);
        private bool Connected(LaneId a, LaneId b) => a.IsConnector ? _graph.Connectors[a.Index].Outgoing == b :
            b.IsConnector ? _graph.Connectors[b.Index].Incoming == a : Adjacent(a, b);
        private static RoadLaneAgents Mask(VehicleRole role) => role switch
        {
            VehicleRole.Bus => RoadLaneAgents.Bus,
            VehicleRole.Tram => RoadLaneAgents.Tram,
            VehicleRole.Emergency or VehicleRole.Garbage or VehicleRole.Hearse => RoadLaneAgents.Service,
            VehicleRole.Freight => RoadLaneAgents.Freight,
            _ => RoadLaneAgents.Car
        };
        public static float VehicleLength(VehicleRole role, byte visualVariant = 0) => role switch
        {
            VehicleRole.Car => VehicleScaleCatalog.Get(VehicleScaleCatalog.ResolveResidentVehicleKind(visualVariant)).Length,
            VehicleRole.Bus => VehicleScaleCatalog.Get(VehicleScaleCatalog.ResolveBusKind(visualVariant)).Length,
            VehicleRole.Garbage => VehicleScaleCatalog.Get(VehicleModelKind.GarbageTruck).Length,
            VehicleRole.Hearse => VehicleScaleCatalog.Get(VehicleModelKind.Hearse).Length,
            VehicleRole.Freight => VehicleScaleCatalog.Get(VehicleScaleCatalog.ResolveFreightKind(visualVariant)).Length,
            VehicleRole.Emergency => VehicleScaleCatalog.Get((EmergencyServiceV2)visualVariant switch
            {
                EmergencyServiceV2.Fire => VehicleModelKind.FireTruck,
                EmergencyServiceV2.Medical => VehicleModelKind.Ambulance,
                _ => VehicleModelKind.Police
            }).Length,
            VehicleRole.OutsideTraffic => VehicleScaleCatalog.Get(VehicleScaleCatalog.ResolveOutsideKind(visualVariant)).Length,
            VehicleRole.Tram => VehicleScaleCatalog.Get(VehicleModelKind.Tram).Length,
            _ => VehicleScaleCatalog.Get(VehicleModelKind.Sedan).Length
        };

        public void SetVisualVariant(EntityId id, byte visualVariant)
        {
            if (!_pool.TryGet(id, out var t) || t.Agent.VisualVariant == visualVariant) return;
            t.Agent.VisualVariant = visualVariant;
            t.Agent.Length = VehicleLength(t.Agent.Role, visualVariant);
            FleetVersion++;
        }

        private static float DefaultMaxSpeed(VehicleRole role) => role switch
        {
            VehicleRole.Bus => 34f,
            VehicleRole.Tram => 42f,
            VehicleRole.Garbage or VehicleRole.Freight => 40f,
            VehicleRole.Hearse => 42f,
            _ => 48f
        };

        private static float GateEntrySpeed(float maxSpeed, EdgeLane lane) => .75f * Math.Min(maxSpeed, lane.SpeedLimit / 3.6f);

        public EntityId Spawn(VehicleRole role, IReadOnlyList<LaneId> route, float distance = 0, byte visualVariant = 0, float destination = float.PositiveInfinity)
        {
            if (!_signals.IsCurrent || route == null || route.Count == 0 || !float.IsFinite(distance) || !HasRoomFor(role)) return default;
            for (int i = 0; i < route.Count; i++)
            {
                var lane = route[i];
                if (!lane.IsValid || (lane.IsConnector ? lane.Index >= _graph.Connectors.Count : lane.Index >= _graph.EdgeLanes.Count))
                    return default;
                var allowed = lane.IsConnector ? _graph.Connectors[lane.Index].AllowedAgents : _graph.EdgeLanes[lane.Index].AllowedAgents;
                if ((allowed & Mask(role)) == 0 || i > 0 && !Connected(route[i - 1], lane)) return default;
            }
            float length = VehicleLength(role, visualVariant);
            var first = route[0];
            if (first.IsConnector || distance < 0 || distance > Length(first)) return default;
            if (float.IsNaN(destination) || destination < 0 ||
                destination < float.PositiveInfinity && (destination > Length(route[route.Count - 1]) ||
                    route.Count == 1 && destination < distance)) return default;
            if (!RoomToStart(route, distance, length, destination)) return default;
            var trip = role == VehicleRole.Garbage ? _spareGarbageTrip : null;
            if (trip == null) trip = new Trip();
            else
            {
                _spareGarbageTrip = trip.NextFree;
                trip.ResetGarbageTrip();
            }
            if (trip.Route == null || trip.Route.Length < route.Count)
            {
                var buffer = _spareRoute;
                if (buffer != null && buffer.Length >= route.Count) _spareRoute = null;
                else buffer = new LaneId[route.Count];
                trip.Route = buffer;
            }
            trip.RouteCount = route.Count;
            trip.Destination = destination;
            for (int i = 0; i < route.Count; i++) trip.Route[i] = route[i];
            var id = _pool.Allocate(trip);
            trip.Agent = new VehicleAgent
            {
                Id = id,
                Role = role,
                VisualVariant = visualVariant,
                Active = true,
                CurrentLane = first,
                Length = length,
                Distance = distance,
                MaxSpeed = DefaultMaxSpeed(role)
            };
            trip.Body.Trip = trip.Shadow.Trip = trip;
            Insert(trip.Body, first, distance);
            var firstLane = _graph.EdgeLanes[first.Index];
            bool atGate = _graph.SourceNetwork.TryGetNode(firstLane.FromNode, out var gate) && gate.IsMapGate;
            if (atGate)
            {
                float speed = GateEntrySpeed(trip.Agent.MaxSpeed, firstLane);
                var leader = trip.Body.Ahead;
                if (leader != null && GapTo(trip, leader, -distance) < speed * 2f)
                    speed = Math.Min(speed, leader.Trip.Agent.Speed);
                trip.Agent.Speed = speed;
            }
            _trips.Add(trip); FleetVersion++;
            if (atGate) EnteredGate?.Invoke(trip.Agent, firstLane);
            return id;
        }

        internal float EntryClearance(LaneId lane)
        {
            var first = _first[Key(lane)];
            return first == null ? float.PositiveInfinity : first.Distance - first.Trip.Agent.Length * .5f;
        }

        internal bool HasGateEntryRoom(VehicleRole role, EdgeLane lane, float distance, byte variant)
        {
            float length = VehicleLength(role, variant);
            float speed = GateEntrySpeed(DefaultMaxSpeed(role), lane);
            float headway = Math.Max(6f, speed * .6f);
            for (var e = _first[Key(lane.Id)]; e != null; e = e.Ahead)
            {
                float clearance = (length + e.Trip.Agent.Length) * .5f + Gap + headway;
                float gap = e.Distance - distance;
                if (Math.Abs(gap) < clearance) return false;
                if (gap > 0f) break;
            }
            return true;
        }
        // Recreates a vehicle at a pose it held before the lane graph was rebuilt; it stays parked off the lanes until routed.
        public EntityId SpawnParked(VehicleRole role, byte visualVariant, Vec3 position, Vec3 forward)
        {
            if (!_signals.IsCurrent || !float.IsFinite(position.X + position.Y + position.Z)) return default;
            var trip = new Trip { Route = Array.Empty<LaneId>() };
            var id = _pool.Allocate(trip);
            trip.Agent = new VehicleAgent
            {
                Id = id,
                Role = role,
                VisualVariant = visualVariant,
                Length = VehicleLength(role, visualVariant),
                MaxSpeed = DefaultMaxSpeed(role)
            };
            trip.Body.Trip = trip.Shadow.Trip = trip;
            _trips.Add(trip);
            ParkAtPose(id, position, forward);
            return id;
        }
        internal bool CanMergeFromParking(EntityId id, LaneId lane, float distance)
        {
            if (!_signals.IsCurrent || !_pool.TryGet(id, out var trip) || !trip.CustomParked) return false;
            for (var entry = _first[Key(lane)]; entry != null; entry = entry.Ahead)
            {
                float clearance = (trip.Agent.Length + entry.Trip.Agent.Length) * .5f + Gap;
                float gap = distance - entry.Distance;
                // Leave extra time for vehicles approaching the driveway from behind.
                if (gap >= 0 ? gap < clearance + entry.Trip.Agent.Speed * 1.5f : -gap < clearance) return false;
            }
            return true;
        }

        private bool RoomToStart(IReadOnlyList<LaneId> route, float distance, float length, float destination, Trip ignore = null)
        {
            var first = route[0];
            if (!Room(first, distance, length, ignore) || ReservedForMerge(first, distance, length, ignore)) return false;
            // On a roundabout a blocked exit can continue around the ring.
            if (route.Count < 2 || route[1].IsConnector || IsRoundaboutLane(first)) return true;

            // A pull-out can start inside the gap SwapStopRoom would have preserved.
            // For a reciprocal merge at least one vehicle must still be able to pass.
            var source = _graph.EdgeLanes[first.Index].Geometry;
            var target = _graph.EdgeLanes[route[1].Index].Geometry;
            float stop = Length(first) - length * .5f - StopMargin;
            float reach = target.DistanceAtParameter(source.ParameterAt(Math.Max(distance, stop)));
            if (route.Count == 2 && destination < reach && source.DistanceAtParameter(target.ParameterAt(destination)) >= distance)
                reach = destination;
            for (var entry = _last[Key(route[1])]; entry != null; entry = entry.Behind)
            {
                var other = entry.Trip;
                if (other == ignore || entry != other.Body || other.Index + 1 >= other.RouteCount ||
                    other.Route[other.Index + 1] != first) continue;
                float gap = (length + other.Agent.Length) * .5f + Gap;
                if (reach - entry.Distance < gap && SwapReach(other, first) - distance < gap) return false;
            }
            return true;
        }

        private bool Room(LaneId lane, float s, float length, Trip ignore = null)
        {
            for (var e = _first[Key(lane)]; e != null; e = e.Ahead)
                if (e.Trip != ignore && Math.Abs(s - e.Distance) < (length + e.Trip.Agent.Length) * .5f + Gap) return false;
            // A vehicle centred on a connector can still occupy the end of this lane.
            // Check before inserting a body; braking afterwards cannot restore a lost gap.
            var turns = _laneConnectors[lane.Index];
            if (turns == null) return true;
            foreach (var turn in turns)
            {
                bool ahead = turn.Incoming == lane;
                var nearest = ahead ? _first[Key(turn.Id)] : _last[Key(turn.Id)];
                if (nearest == null || nearest.Trip == ignore) continue;
                float separation = ahead ? Length(lane) - s + nearest.Distance : s + turn.Length - nearest.Distance;
                if (separation < (length + nearest.Trip.Agent.Length) * .5f + Gap) return false;
            }
            return true;
        }
        private void Insert(Entry entry, LaneId lane, float s)
        {
            int k = Key(lane);
            var next = _first[k];
            Entry prev = null;
            while (next != null && next.Distance < s) { prev = next; next = next.Ahead; }
            entry.Lane = lane; entry.Distance = s; entry.Ahead = next; entry.Behind = prev;
            if (prev == null) _first[k] = entry; else prev.Ahead = entry;
            if (next != null) next.Behind = entry; else _last[k] = entry;
        }
        // A through turn survives a red light or a queue, but not a stop
        // to merge elsewhere, serve passengers or yield on the shoulder.
        private void EndMergeTurn(Entry entry)
        {
            if (!entry.Lane.IsConnector && _mergeTurn[entry.Lane.Index].Follower == entry)
                _mergeTurn[entry.Lane.Index] = default;
        }
        private void Remove(Entry entry)
        {
            if (!entry.Lane.IsValid) return;
            EndMergeTurn(entry);
            if (entry.Behind == null) _first[Key(entry.Lane)] = entry.Ahead; else entry.Behind.Ahead = entry.Ahead;
            if (entry.Ahead != null) entry.Ahead.Behind = entry.Behind; else _last[Key(entry.Lane)] = entry.Behind;
            entry.Ahead = entry.Behind = null; entry.Lane = default;
        }
        public bool TryGetVehicle(EntityId id, out VehicleAgent agent)
        {
            bool exists = _pool.TryGet(id, out var t);
            agent = exists ? t.Agent : default;
            return exists;
        }
        internal void SetPriority(EntityId id, bool active)
        {
            if (!_pool.TryGet(id, out var t) || t.Agent.Role != VehicleRole.Emergency) return;
            ClearRequests(t);
            t.Agent.HasPriority = active && t.Agent.Active && !t.Agent.Parked;
            t.Agent.MaxSpeed = t.Agent.HasPriority ? 56f : DefaultMaxSpeed(t.Agent.Role);
        }

        public bool Despawn(EntityId id)
        {
            if (!_pool.TryGet(id, out var trip)) return false;
            if (trip.Agent.HasPriority) SetPriority(id, false);
            ClearRequests(trip);
            Remove(trip.Body); Remove(trip.Shadow);
            for (int i = 0; i < _parked.Length; i++) if (_parked[i] == id) _parked[i] = default;
            ReleaseCleared(trip, true);
            _trips.Remove(trip); FleetVersion++;
            trip.RouteCount = 0;
            if (!_pool.Release(id)) return false;
            if (trip.Agent.Role == VehicleRole.Garbage)
            {
                trip.NextFree = _spareGarbageTrip;
                _spareGarbageTrip = trip;
            }
            else
            {
                if (trip.Route != null && trip.Route.Length > 0) _spareRoute = trip.Route;
                trip.Route = null;
            }
            return true;
        }
        public bool SetBusStop(EntityId id, BusStopV2 stop, float dwellSeconds)
        {
            if (!_signals.IsCurrent || !_pool.TryGet(id, out var t) || !t.Agent.Active || t.Agent.Role != VehicleRole.Bus ||
                Math.Abs((int)stop.Side) != 1 || !float.IsFinite(stop.Distance) || !float.IsFinite(dwellSeconds) || dwellSeconds <= 0) return false;
            for (int i = t.Index; i < t.RouteCount; i++)
            {
                var idLane = t.Route[i];
                if (idLane.IsConnector) continue;
                var lane = _graph.EdgeLanes[idLane.Index];
                if (lane.EdgeId != stop.EdgeId) continue;
                if (Math.Sign(lane.LateralOffset) != stop.Side &&
                    !(lane.LateralOffset == 0f && _graph.SourceNetwork.TryGetEdge(lane.EdgeId, out var edge) &&
                        edge.Kind == RoadKind.OneWay)) continue;
                float s = lane.Geometry.DistanceAtReference(stop.Distance);
                if (s < 9 || s > lane.Length - 9 || i == t.Index && s < t.Agent.Distance) continue;
                t.StopIndex = i; t.StopDistance = s; t.Dwell = dwellSeconds; t.Departing = false;
                t.CurbOffset = stop.Side * (lane.Forward ? 1 : -1) * lane.Width * .45f;
                return true;
            }
            return false;
        }
        public bool SampleVehiclePose(EntityId id, out Vec3 position, out Vec3 forward, out float pitch)
        {
            position = forward = default; pitch = 0;
            if (!_signals.IsCurrent || !_pool.TryGet(id, out var t)) return false;
            if (t.CustomParked)
            {
                position = t.ParkedPosition;
                forward = t.ParkedForward;
                return true;
            }
            _graph.SampleLane(t.Agent.CurrentLane, t.Agent.Distance, out position, out forward);
            var right = new Vec2(forward.X, forward.Z).Normalized.PerpRight;
            var lateral = new Vec3(right.X, 0, right.Z);
            position += lateral * t.Agent.LateralPullOffset;
            if (t.PullSteer != 0) forward = (forward + lateral * t.PullSteer).Normalized;
            pitch = MathF.Atan2(forward.Y, new Vec2(forward.X, forward.Z).Length); // radians
            return true;
        }
        public bool TryPickVehicle(Vec3 rayOrigin, Vec3 rayDirection, float maxDistance,
            out EntityId vehicleId, out float hitScore, out float rayDistance)
        {
            vehicleId = default;
            hitScore = float.PositiveInfinity;
            rayDistance = float.PositiveInfinity;
            if (!_signals.IsCurrent || !(maxDistance > 0f) ||
                !float.IsFinite(rayOrigin.X + rayOrigin.Y + rayOrigin.Z + rayDirection.X + rayDirection.Y + rayDirection.Z))
                return false;
            float dirLenSq = rayDirection.LengthSq;
            if (dirLenSq <= 1e-8f) return false;
            var dir = rayDirection / MathF.Sqrt(dirLenSq);
            for (int i = 0; i < _trips.Count; i++)
            {
                var agent = _trips[i].Agent;
                if (!agent.Active || agent.ConcealedInParking || !SampleVehiclePose(agent.Id, out var pos, out _, out _)) continue;
                float centerY = agent.Role is VehicleRole.Bus or VehicleRole.Freight or VehicleRole.Garbage or VehicleRole.Emergency or VehicleRole.Hearse
                    ? 1.35f : 0.9f;
                var toCenter = new Vec3(pos.X - rayOrigin.X, pos.Y + centerY - rayOrigin.Y, pos.Z - rayOrigin.Z);
                float t = Vec3.Dot(toCenter, dir);
                if (t <= 0.1f || t > maxDistance) continue;
                float perpSq = toCenter.LengthSq - t * t;
                if (perpSq < 0f) perpSq = 0f;
                float baseRadius = Math.Max(2.2f, agent.Length * 0.55f);
                float pickRadius = Math.Clamp(Math.Max(baseRadius, t * 0.045f), baseRadius, 6.5f);
                if (perpSq > pickRadius * pickRadius) continue;
                float score = MathF.Sqrt(perpSq) / pickRadius;
                if (score < hitScore - 0.05f || (MathF.Abs(score - hitScore) <= 0.05f && t < rayDistance))
                {
                    vehicleId = agent.Id;
                    hitScore = score;
                    rayDistance = t;
                }
            }
            return vehicleId.IsValid;
        }
        private static bool IsHeldBy(Trip t, int connectorIndex)
        {
            for (int i = 0; i < t.HoldCount; i++)
                if (t.Holds[i].ConnectorIndex == connectorIndex) return true;
            return false;
        }
        private void Hold(Trip t, LaneId turn, float remaining)
        {
            if (IsHeldBy(t, turn.Index)) return;
            if (t.HoldCount == t.Holds.Length) Array.Resize(ref t.Holds, t.Holds.Length * 2);
            t.Holds[t.HoldCount++] = new ConnectorHold
            {
                ConnectorIndex = turn.Index,
                Until = t.Agent.Travelled + remaining + Length(turn) + t.Agent.Length * .5f + Gap
            };
            _connectorHoldCount[turn.Index]++;
            _signals.ChangeCrossingUsers(turn.Index, 1);
        }
        private void ReleaseCleared(Trip t, bool all)
        {
            for (int i = t.HoldCount - 1; i >= 0; i--)
            {
                if (all || t.Agent.Travelled >= t.Holds[i].Until)
                {
                    int idx = t.Holds[i].ConnectorIndex;
                    _connectorHoldCount[idx]--;
                    _signals.ChangeCrossingUsers(idx, -1);
                    t.Holds[i] = t.Holds[--t.HoldCount];
                }
            }
        }
        private bool HasStopSign(EdgeLane lane)
        {
            if (!_graph.SourceNetwork.TryGetEdge(lane.EdgeId, out var road)) return false;
            return lane.ToNode == road.EndNode
                ? (road.EditFlags & RoadEditFlags.StopSignEnd) != 0
                : (road.EditFlags & RoadEditFlags.StopSignStart) != 0;
        }

        private bool HasYield(EdgeLane lane)
        {
            if (!_graph.SourceNetwork.TryGetEdge(lane.EdgeId, out var road)) return false;
            return road.HasYieldAt(lane.ToNode);
        }

        private bool CanEnter(Trip t, LaneId turn)
        {
            if (IsHeldBy(t, turn.Index)) return true;
            if (_signals.PedestriansOccupy(turn.Index) || _signals.GetConnectorAspect(turn) != SignalAspect.Green) return false;
            var c = _graph.Connectors[turn.Index];
            bool unsignalized = _signals.GetPhaseCount(c.NodeId) == 0;
            var inLane = _graph.EdgeLanes[c.Incoming.Index];
            bool ringOrigin = unsignalized && IsRoundaboutLane(c.Incoming);
            bool ringEntry = unsignalized && !ringOrigin && IsRoundaboutLane(c.Outgoing);
            if (ringEntry && !t.Agent.HasPriority && CirculatingVehicleApproaching(c)) return false;
            bool hasStopSign = unsignalized && !t.Agent.HasPriority && HasStopSign(inLane);
            bool hasYield = unsignalized && !t.Agent.HasPriority && !hasStopSign && HasYield(inLane);
            if (hasStopSign && t.StopSignYieldedLane != c.Incoming)
            {
                float distToStop = Length(c.Incoming) - t.Agent.Distance - t.Agent.Length * .5f - StopMargin;
                if (distToStop > 1.2f || t.Agent.Speed > 0.6f) return false;
                t.StopSignYieldedLane = c.Incoming;
            }
            // Non-conflicting connectors (e.g. 2-arm bends, straight-through joints) never require 1-by-1 exclusivity;
            // vehicles flow continuously using normal car-following spacing.
            var conflicts = c.Conflicts;
            int conflictCount = conflicts.Count;
            if (conflictCount == 0)
                return !unsignalized || ringOrigin || ringEntry || !_signals.CrossesWalk(turn.Index) || HasExitSpace(t, c);
            bool yieldToEmergency = !t.Agent.HasPriority && unsignalized && !ringOrigin;
            for (int ci = 0; ci < conflictCount; ci++)
            {
                int i = conflicts[ci];
                int selfHold = IsHeldBy(t, i) ? 1 : 0;
                if (_connectorHoldCount[i] > selfHold &&
                    !(ringOrigin && t.JunctionWait >= RoundaboutWaitSeconds && OnlyStalledRoundaboutTails(t, i))) return false;
                if (!yieldToEmergency && !hasStopSign && !hasYield) continue;
                var other = _graph.Connectors[i];
                var leader = _last[Key(other.Incoming)]?.Trip;
                if (leader == null || leader.Index + 1 >= leader.RouteCount || leader.Route[leader.Index + 1] != other.Id) continue;
                float otherRemaining = Length(other.Incoming) - leader.Agent.Distance;
                if (yieldToEmergency && leader.Agent.HasPriority && otherRemaining < 12f &&
                    HasExitSpace(leader, other)) return false;
                if (hasStopSign && !HasStopSign(_graph.EdgeLanes[other.Incoming.Index]) && otherRemaining < 16f) return false;
                // Ring approaches are covered by CirculatingVehicleApproaching above.
                // A generic yield check would otherwise put stalled traffic back in priority.
                if (hasYield && !(ringEntry && IsRoundaboutLane(other.Incoming)))
                {
                    var otherLane = _graph.EdgeLanes[other.Incoming.Index];
                    if (!HasYield(otherLane) && !HasStopSign(otherLane) && otherRemaining < 16f) return false;
                }
            }
            // Preserve the circulation rule on short roundabout segments.
            if (ringOrigin || ringEntry)
            {
                var queue = _first[Key(c.Outgoing)];
                return queue == null || queue.Trip.Agent.Speed >= 2f ||
                    queue.Distance + (ringOrigin && t.JunctionWait >= RoundaboutWaitSeconds ? c.Length : 0f) >=
                        (queue.Trip.Agent.Length + t.Agent.Length) * .5f + Gap;
            }
            return HasExitSpace(t, c);
        }

        private bool HasExitSpace(Trip t, ConnectorLane c)
        {
            var queue = _first[Key(c.Outgoing)];
            if (queue == null) return true;
            // A moving queue can stop before this platoon crosses. Leave a gap at
            // both ends so the last vehicle can release its conflict reservation.
            float free = queue.Distance - queue.Trip.Agent.Length * .5f;
            for (var e = _first[Key(c.Id)]; e != null; e = e.Ahead)
                free -= e.Trip.Agent.Length + Gap;
            // A short vehicle may have committed before its centre enters the turn.
            for (var e = t.Body.Ahead; e != null && IsHeldBy(e.Trip, c.Id.Index); e = e.Ahead)
                free -= e.Trip.Agent.Length + Gap;
            return free >= t.Agent.Length + 2f * Gap;
        }

        private bool CirculatingVehicleApproaching(ConnectorLane entry)
        {
            if (!_roundaboutIncoming.TryGetValue(entry.NodeId, out var lanes)) return false;
            foreach (var lane in lanes)
            {
                var nearest = _last[Key(lane)];
                var leader = nearest?.Trip;
                if (leader == null || !leader.Agent.Active || leader.Agent.DwellTimer > 0f ||
                    leader.JunctionWait >= RoundaboutWaitSeconds || Length(lane) - nearest.Distance >= 16f) continue;
                var edge = _graph.EdgeLanes[lane.Index].EdgeId;
                for (int i = leader.Index + 1; i < leader.RouteCount; i++)
                {
                    var next = leader.Route[i];
                    if (next.IsConnector)
                    {
                        var turn = _graph.Connectors[next.Index];
                        if (turn.NodeId == entry.NodeId &&
                            (IsRoundaboutLane(turn.Outgoing) || entry.Conflicts.Contains(next.Index))) return true;
                        break;
                    }
                    if (_graph.EdgeLanes[next.Index].EdgeId != edge) break;
                }
            }
            return false;
        }

        private bool OnlyStalledRoundaboutTails(Trip entering, int connectorIndex)
        {
            var connector = _graph.Connectors[connectorIndex].Id;
            if (_first[Key(connector)] != null) return false;
            foreach (var other in _trips)
            {
                if (other == entering || !IsHeldBy(other, connectorIndex)) continue;
                if (!IsRoundaboutLane(other.Agent.CurrentLane) || other.JunctionWait < RoundaboutWaitSeconds ||
                    other.Index + 1 < other.RouteCount && other.Route[other.Index + 1] == connector)
                    return false;
            }
            // The connector is clear. The current lane and the next lane still enforce bumper spacing.
            return true;
        }
        private static float Smooth(float f)
        {
            f = Math.Clamp(f, 0, 1);
            return f * f * (3 - 2 * f);
        }
        public void Step(float dt)
        {
            if (!(dt > 0) || !float.IsFinite(dt) || !_signals.IsCurrent) return;
            SimulatedSeconds += dt;
            while (dt > 0)
            {
                float h = Math.Min(dt, .1f);
                for (int i = 0; i < _trips.Count; i++)
                {
                    _trips[i].Agent.SpawnAge += h;
                    if (_trips[i].Agent.Active && !_trips[i].Agent.Parked) Advance(_trips[i], h);
                }
                dt -= h;
            }
            ReportSignalDemand();
        }

        // Stopped cars leave Gap between bumpers. Allow one more metre for
        // creeping. A trip can appear on two curved lanes, so bound the walk by count.
        private Trip QueueHead(Trip unit)
        {
            var head = unit;
            for (int remaining = _trips.Count; remaining > 0; remaining--)
            {
                var next = head.Index + 1 < head.RouteCount ? head.Route[head.Index + 1] : default;
                if (!head.Shadow.Lane.IsValid && next.IsValid && !next.IsConnector)
                {
                    // A gap cannot open while the target queue is stopped at red.
                    // Serve that turn first, then give the request back to the merger.
                    var front = _last[Key(next)]?.Trip;
                    if (front == null || front.Agent.HasPriority || front.YieldTo != null ||
                        front.Index + 1 >= front.RouteCount || front.Agent.CurrentLane != next) return head;
                    var turn = front.Route[front.Index + 1];
                    if (!turn.IsConnector ||
                        _signals.GetConnectorAspect(turn) == SignalAspect.Green &&
                        (unit.Helping != front || front.Agent.Speed >= .4f)) return head;
                    var from = _graph.EdgeLanes[head.Agent.CurrentLane.Index].Geometry;
                    float at = _graph.EdgeLanes[next.Index].Geometry.DistanceAtParameter(from.ParameterAt(head.Agent.Distance));
                    // The target light matters only if its queue reaches this gap.
                    for (var e = front.Body; e != null; e = e.Behind)
                    {
                        float gap = (head.Agent.Length + e.Trip.Agent.Length) * .5f + Gap;
                        if (Math.Abs(e.Distance - at) < gap) return front;
                        if (e.Distance < at || e.Behind == null ||
                            GapTo(e.Behind.Trip, e, -e.Behind.Distance) > Gap) break;
                    }
                    return head;
                }
                var ahead = head.Body.Ahead;
                while (ahead != null && ahead.Trip.YieldTo == unit) ahead = ahead.Ahead;
                float distance = head.Agent.Distance;
                if (head.Shadow.Ahead != null &&
                    GapTo(head, head.Shadow.Ahead, -head.Shadow.Distance) < GapTo(head, ahead, -distance))
                {
                    ahead = head.Shadow.Ahead;
                    distance = head.Shadow.Distance;
                }
                if (ahead == null || ahead.Trip.YieldTo != null || ahead.Trip.Agent.DwellTimer > 0) return head;
                // Anticipate the first obstruction two seconds ahead of the moving
                // responder. Inside the queue only bumper-to-bumper links count.
                float reach = head == unit ? Math.Max(Gap, 2f * unit.Agent.Speed) : Gap;
                if (GapTo(head, ahead, -distance) > reach) return head;
                // The front responder already requests its own movement. A lower
                // ID behind it cannot clear this queue by holding a different turn.
                if (ahead.Trip.Agent.HasPriority) return null;
                head = ahead.Trip;
            }
            return null;
        }

        private void ClearRequests(Trip t)
        {
            StopHelping(t);
            if (t.HelpedBy != null) StopHelping(t.HelpedBy);
            ReleaseMerge(t);
        }

        private void StopHelping(Trip unit)
        {
            var head = unit.Helping;
            if (head == null) return;
            unit.Helping = null;
            if (head.HelpedBy != unit) return;
            head.HelpedBy = null;
            // An open gap stays with the merger while the responder clears
            // the red light ahead of it. Only the priority is withdrawn.
        }

        private void ReportPriority(Trip unit)
        {
            var head = QueueHead(unit);
            if (unit.Helping != head) StopHelping(unit);
            if (head == null) return;
            if (head != unit)
            {
                ReleaseMerge(unit);
                if (head.HelpedBy != null && head.HelpedBy != unit)
                {
                    if (head.HelpedBy.Agent.Id.CompareTo(unit.Agent.Id) < 0) return;
                    StopHelping(head.HelpedBy);
                }
                unit.Helping = head;
                head.HelpedBy = unit;
            }
            if (head.Index + 1 >= head.RouteCount) return;
            var next = head.Route[head.Index + 1];
            if (!next.IsConnector || Length(head.Agent.CurrentLane) - head.Agent.Distance > 65f) return;
            _signals.RequestGreen(next.Index, unit.Agent.Id, IsHeldBy(head, next.Index));
            _signals.ReportConnectorDemand(next.Index);
        }

        private void ReportSignalDemand()
        {
            _signals.ResetDemand();
            for (int i = 0; i < _trips.Count; i++)
            {
                var t = _trips[i];
                if (!t.Agent.Active || t.Agent.Parked) continue;
                var current = t.Agent.CurrentLane;
                if (current.IsConnector)
                {
                    _signals.ReportConnectorDemand(current.Index);
                    if (t.Agent.HasPriority)
                    {
                        StopHelping(t);
                        _signals.RequestGreen(current.Index, t.Agent.Id, true);
                    }
                    continue;
                }
                if (t.Agent.HasPriority) ReportPriority(t);
                int nextIndex = t.Index + 1;
                if (nextIndex >= t.RouteCount) continue;
                var next = t.Route[nextIndex];
                if (!next.IsConnector && nextIndex + 1 < t.RouteCount && t.Route[nextIndex + 1].IsConnector)
                    next = t.Route[nextIndex + 1];
                if (!next.IsConnector) continue;
                float remaining = Length(current) - t.Agent.Distance;
                if (remaining <= 45f || t.Agent.Speed < 2f)
                    _signals.ReportConnectorDemand(next.Index);
            }
        }
        private static float GapTo(Trip t, Entry leader, float offset) => leader == null ? float.PositiveInfinity :
            offset + leader.Distance - (t.Agent.Length + leader.Trip.Agent.Length) * .5f - Gap;
        // A merging follower must leave its leader room to join the same lane.
        private float MergeRoom(Trip t, Entry ahead, LaneId target, float distance)
        {
            var leader = ahead?.Trip;
            if (leader == null || ahead != leader.Body || leader.Index + 1 >= leader.RouteCount ||
                leader.Route[leader.Index + 1] != target) return float.PositiveInfinity;
            var source = _graph.EdgeLanes[ahead.Lane.Index].Geometry;
            float projected = _graph.EdgeLanes[target.Index].Geometry.DistanceAtParameter(source.ParameterAt(ahead.Distance));
            return projected - distance - ((t.Agent.Length + leader.Agent.Length) * .5f + Gap);
        }
        // Near the line a second lane change can trap a car coming into the
        // middle lane from the other side. Let it through if we cannot pass it.
        private bool BlocksThroughMerge(Trip t, EdgeLane middle, float s)
        {
            if (t.Index + 2 >= t.RouteCount) return false;
            var last = t.Route[t.Index + 2];
            if (last == t.Agent.CurrentLane || !Adjacent(middle.Id, last)) return false;
            float stop = middle.Length - t.Agent.Length * .5f - StopMargin;
            if (stop - s >= LaneChangeLength) return false;
            var entry = _last[Key(last)];
            var other = entry?.Trip;
            if (other == null || entry != other.Body || other.Index + 1 >= other.RouteCount ||
                other.Route[other.Index + 1] != middle.Id ||
                other.Index + 2 < other.RouteCount && !other.Route[other.Index + 2].IsConnector) return false;
            float at = middle.Geometry.DistanceAtParameter(_graph.EdgeLanes[last.Index].Geometry.ParameterAt(entry.Distance));
            float gap = (t.Agent.Length + other.Agent.Length) * .5f + Gap;
            return stop - at < gap && at - s < gap;
        }
        private void ReleaseMerge(Trip t)
        {
            if (!t.RequestedLane.IsValid) return;
            if (_mergeRequest[t.RequestedLane.Index] == t) _mergeRequest[t.RequestedLane.Index] = null;
            t.RequestedLane = default;
        }

        private bool ReservedForMerge(LaneId lane, float s, float length, Trip self)
        {
            var owner = _mergeRequest[lane.Index];
            return owner != null && owner != self && Math.Abs(s - owner.RequestedDistance) <
                (length + owner.Agent.Length) * .5f + Gap;
        }

        private static bool PriorityMerge(Trip t) =>
            t.Agent.HasPriority && t.Helping == null || t.HelpedBy != null;

        private void ChangeLane(Trip t, LaneId next)
        {
            ref var a = ref t.Agent;
            var from = _graph.EdgeLanes[a.CurrentLane.Index];
            var to = _graph.EdgeLanes[next.Index];
            float s = to.Geometry.DistanceAtParameter(from.Geometry.ParameterAt(a.Distance));
            bool priority = PriorityMerge(t);
            var owner = _mergeRequest[next.Index];
            if (owner == t) t.RequestedDistance = s;
            if (MergeRoom(t, t.Body.Ahead, next, s) < 0f || BlocksThroughMerge(t, to, s))
            {
                ReleaseMerge(t);
                return;
            }
            // A following driver's promise cannot block its own leader. Use
            // queue order even when projecting the two centres rounds the gap down.
            if (owner != null && owner.Body.Ahead == t.Body && ReservedForMerge(next, s, a.Length, t))
            {
                ReleaseMerge(owner);
                owner = null;
            }
            if (owner != t && (owner == null || priority && !PriorityMerge(owner)) &&
                (priority || t.JunctionWait >= 10f && t.HoldCount == 0 && !IsRoundaboutLane(from.Id)))
            {
                // After admitting one waiting driver let the first through car
                // reach that position before asking this lane for another gap.
                var turn = _mergeTurn[next.Index];
                if (priority || turn.Follower == null || turn.Follower.Lane != next ||
                    turn.Follower.Distance >= turn.At)
                {
                    if (owner != null) ReleaseMerge(owner);
                    _mergeRequest[next.Index] = t;
                    t.RequestedLane = next;
                    t.RequestedDistance = s;
                }
            }
            if (ReservedForMerge(next, s, a.Length, t) || !Room(next, s, a.Length)) return;
            bool reserved = t.RequestedLane.IsValid;
            ReleaseMerge(t);
            Remove(t.Body);
            Insert(t.Shadow, from.Id, a.Distance);
            Insert(t.Body, next, s);
            if (reserved && t.Body.Behind is Entry follower && follower == follower.Trip.Body)
                _mergeTurn[next.Index] = (follower, Math.Min(s, to.Length - follower.Trip.Agent.Length * .5f - StopMargin - .01f));
            t.JunctionWait = 0;
            a.CurrentLane = next; a.Distance = s; t.Index++;
            t.ChangeOffset = (from.LateralOffset - to.LateralOffset) * (from.Forward ? 1 : -1);
            t.ChangeStart = t.Agent.Travelled;
            t.ChangeLength = Math.Clamp(to.Length - s, .01f, LaneChangeLength);
            t.ChangeAtStop = 0;
        }
        // A final merge may have to stop at the destination before the junction.
        private float MergeLimit(Trip t)
        {
            if (t.Index + 2 != t.RouteCount || !float.IsFinite(t.Destination)) return float.PositiveInfinity;
            var target = _graph.EdgeLanes[t.Route[t.Index + 1].Index].Geometry;
            var source = _graph.EdgeLanes[t.Agent.CurrentLane.Index].Geometry;
            float goal = source.DistanceAtParameter(target.ParameterAt(t.Destination));
            return goal >= t.Agent.Distance ? goal : float.PositiveInfinity;
        }
        private float SwapStop(Trip t) => Math.Min(MergeLimit(t),
            Length(t.Agent.CurrentLane) - t.Agent.Length * .5f - StopMargin);

        // Measure each vehicle's furthest possible centre in the lane it wants to enter.
        private float SwapReach(Trip trip, LaneId target)
        {
            var source = _graph.EdgeLanes[trip.Agent.CurrentLane.Index].Geometry;
            float stop = Math.Max(trip.Agent.Distance, SwapStop(trip));
            return _graph.EdgeLanes[target.Index].Geometry.DistanceAtParameter(source.ParameterAt(stop));
        }

        // Both drivers must agree on who can pull ahead, even if the lower ID is slightly behind.
        private Trip SwapPriority(Trip a, Trip b, float gap)
        {
            if (a.Agent.Id.CompareTo(b.Agent.Id) > 0) (a, b) = (b, a);
            bool aFits = SwapReach(a, b.Agent.CurrentLane) - b.Agent.Distance >= gap;
            float bReach = SwapReach(b, a.Agent.CurrentLane);
            if (bReach - a.Agent.Distance < gap) return aFits ? a : null;
            if (!aFits) return b;

            // A lower-ID follower cannot pass if its leader is itself yielding to the other lane.
            var ahead = a.Body.Ahead;
            var leader = ahead?.Trip;
            if (leader != null && ahead == leader.Body && !leader.Shadow.Lane.IsValid &&
                leader.Index + 1 < leader.RouteCount &&
                leader.Route[leader.Index + 1] == b.Agent.CurrentLane)
            {
                var source = _graph.EdgeLanes[a.Agent.CurrentLane.Index].Geometry;
                var target = _graph.EdgeLanes[b.Agent.CurrentLane.Index].Geometry;
                float at = target.DistanceAtParameter(source.ParameterAt(ahead.Distance));
                float clearance = (b.Agent.Length + leader.Agent.Length) * .5f + Gap;
                if (Math.Abs(at - b.Agent.Distance) < clearance && bReach - ahead.Distance >= clearance)
                {
                    // A leader stopped at a mid-lane destination cannot pull past b,
                    // regardless of which vehicle was spawned first.
                    if (SwapReach(leader, b.Agent.CurrentLane) - b.Agent.Distance < clearance) return b;
                    if (leader.Agent.Id.CompareTo(b.Agent.Id) > 0 &&
                        a.Agent.Distance < source.DistanceAtParameter(target.ParameterAt(b.Agent.Distance))) return b;
                }
            }
            return a;
        }

        private float LaneSwapRoom(Trip trip, LaneId target)
        {
            float room = SwapStopRoom(trip, target);
            // The two outside lanes can need to swap via the same busy middle lane.
            // Preserve the gap before either car can get into the middle.
            if (trip.Index + 2 < trip.RouteCount)
            {
                var last = trip.Route[trip.Index + 2];
                if (last != trip.Agent.CurrentLane && Adjacent(target, last))
                    room = Math.Min(room, SwapStopRoom(trip, last, target));
            }
            return room;
        }
        private float SwapStopRoom(Trip trip, LaneId target, LaneId via = default)
        {
            // Once the other leader reaches the stop line it cannot pull ahead.
            // Preserve an existing gap before the following vehicle closes it.
            var front = _last[Key(target)];
            if (front == null) return float.PositiveInfinity;
            var source = _graph.EdgeLanes[trip.Agent.CurrentLane.Index].Geometry;
            var destination = _graph.EdgeLanes[target.Index].Geometry;
            float s = destination.DistanceAtParameter(source.ParameterAt(trip.Agent.Distance));
            // A through car can still be ahead of the opposing merge.
            float room = float.PositiveInfinity;
            for (; front != null; front = front.Behind)
            {
                var other = front.Trip;
                if (front != other.Body || other.Index + 1 >= other.RouteCount ||
                    other.Route[other.Index + 1] != (via.IsValid ? via : trip.Agent.CurrentLane) ||
                    via.IsValid && (other.Index + 2 >= other.RouteCount ||
                        other.Route[other.Index + 2] != trip.Agent.CurrentLane)) continue;
                float clearance = (trip.Agent.Length + other.Agent.Length) * .5f + Gap;
                if (Math.Abs(front.Distance - s) < clearance)
                {
                    if (SwapPriority(trip, other, clearance) != other) continue;
                    // A vehicle already crossing the middle lane needs to finish its first change.
                    if (!via.IsValid && !trip.Shadow.Lane.IsValid && !other.Shadow.Lane.IsValid) return 0f;
                }
                else if (front.Distance < s) continue;
                float separation = SwapReach(other, trip.Agent.CurrentLane) - trip.Agent.Distance;
                // Reserve one extra millimetre so rounding cannot put the centre inside the required gap.
                if (separation >= clearance) room = Math.Min(room, separation - clearance - .001f);
            }
            return room;
        }

        private bool IsEdgeJammedOrCongested(EntityId edgeId)
        {
            if (_traffic != null && _traffic.IsEdgeJammed(edgeId)) return true;
            return _graph.SourceNetwork.TryGetEdge(edgeId, out var edge) &&
                edge.TrafficLoad >= TrafficCalculationV2.JamLoadThreshold;
        }

        private bool ContinueAroundRoundabout(Trip t)
        {
            var turn = _roundaboutContinuation[t.Agent.CurrentLane.Index];
            if (!turn.IsValid || t.StopIndex == t.Index && !t.Departing) return false;
            var connector = _graph.Connectors[turn.Index];
            bool pendingStop = t.StopIndex > t.Index && !t.Departing;
            int goalIndex = pendingStop ? t.StopIndex : t.RouteCount - 1;
            var goal = t.Route[goalIndex];
            var mask = Mask(t.Agent.Role);
            if ((connector.AllowedAgents & mask) == 0 ||
                !_graph.FindVehiclePath(connector.Outgoing, goal, mask, _rerouteBuffer)) return false;

            int prefixCount = _rerouteBuffer.Count + 2;
            int suffixCount = t.RouteCount - goalIndex - 1;
            int count = prefixCount + suffixCount;
            if (t.Route.Length < count) Array.Resize(ref t.Route, Math.Max(count, t.Route.Length * 2));
            if (suffixCount > 0) Array.Copy(t.Route, goalIndex + 1, t.Route, prefixCount, suffixCount);
            t.Route[0] = t.Agent.CurrentLane;
            t.Route[1] = turn;
            for (int i = 0; i < _rerouteBuffer.Count; i++) t.Route[i + 2] = _rerouteBuffer[i];
            t.RouteCount = count;
            t.Index = 0;
            t.StopIndex = pendingStop ? prefixCount - 1 : -1;
            t.RerouteCooldown = RerouteCooldownSeconds;
            RerouteCount++;
            return true;
        }
        private void TryRerouteIfUpcomingJammed(Trip t)
        {
            ref var a = ref t.Agent;
            if (t.RerouteCooldown > 0f || a.CurrentLane.IsConnector || t.Shadow.Lane.IsValid ||
                t.HoldCount > 0 || t.StopIndex >= 0 || t.Index + 2 >= t.RouteCount)
                return;

            var currentEdgeId = _graph.EdgeLanes[a.CurrentLane.Index].EdgeId;
            var goalLane = t.Route[t.RouteCount - 1];
            var goalEdgeId = goalLane.IsConnector ? default : _graph.EdgeLanes[goalLane.Index].EdgeId;

            bool upcomingJammed = false;
            int checkedEdges = 0;
            EntityId lastCheckedEdge = currentEdgeId;
            for (int k = t.Index + 1; k < t.RouteCount && checkedEdges < 2; k++)
            {
                var cand = t.Route[k];
                if (cand.IsConnector) continue;
                var candEdgeId = _graph.EdgeLanes[cand.Index].EdgeId;
                if (candEdgeId == lastCheckedEdge) continue;
                lastCheckedEdge = candEdgeId;
                if (candEdgeId == goalEdgeId) break;
                checkedEdges++;
                if (IsEdgeJammedOrCongested(candEdgeId))
                {
                    upcomingJammed = true;
                    break;
                }
            }
            if (!upcomingJammed) return;

            t.RerouteCooldown = RerouteCooldownSeconds;
            var lanePref = AmbientTrafficV2.ResolveLanePreference(a.Role, a.VisualVariant);
            if (!_graph.FindVehiclePath(a.CurrentLane, goalLane, Mask(a.Role), _rerouteBuffer, lanePref))
                return;
            int newCount = _rerouteBuffer.Count;
            if (newCount < 2 || _rerouteBuffer[0] != a.CurrentLane || _rerouteBuffer[newCount - 1] != goalLane)
                return;

            int remainingCount = t.RouteCount - t.Index;
            bool same = remainingCount == newCount;
            if (same)
            {
                for (int i = 0; i < remainingCount; i++)
                {
                    if (t.Route[t.Index + i] != _rerouteBuffer[i])
                    {
                        same = false;
                        break;
                    }
                }
            }
            if (same) return;

            // A late detour must not replace a reachable turn with a blocked
            // merge when there is no longer a full lane change before the stop line.
            var next = _rerouteBuffer[1];
            if (t.Route[t.Index + 1].IsConnector && !next.IsConnector)
            {
                // A follower already straddling these lanes could not reserve space
                // for a merge that was absent from our route when it moved.
                var behind = t.Body.Behind;
                bool straddling = behind != null && behind == behind.Trip.Shadow && behind.Trip.Agent.CurrentLane == next;
                if (straddling || Length(a.CurrentLane) - a.Distance - a.Length * .5f - StopMargin < LaneChangeLength)
                {
                    var source = _graph.EdgeLanes[a.CurrentLane.Index].Geometry;
                    var target = _graph.EdgeLanes[next.Index].Geometry;
                    if (!Room(next, target.DistanceAtParameter(source.ParameterAt(a.Distance)), a.Length)) return;
                }
            }

            if (t.Route.Length < newCount)
                t.Route = new LaneId[Math.Max(newCount, t.Route.Length * 2)];
            for (int i = 0; i < newCount; i++)
                t.Route[i] = _rerouteBuffer[i];
            t.RouteCount = newCount;
            t.Index = 0;
            RerouteCount++;
        }
        // The parking shoulder adds 2.2 m outside a lane at least 3 m wide.
        // A stopped passenger vehicle (width <= 2 m) at +2.5 m leaves
        // >= 25 cm beside even the 2.5 m fire engine. Never split two lanes.
        private bool CanPullAside(Entry e)
        {
            var car = e.Trip;
            ref var a = ref car.Agent;
            if (a.Role != VehicleRole.Car || a.Speed >= .4f || car.Shadow.Lane.IsValid ||
                car.StopIndex >= 0 || car.HoldCount > 0 || car.YieldTo != null) return false;
            var lane = _graph.EdgeLanes[e.Lane.Index];
            if (lane.RightAdjacentLane.IsValid || IsRoundaboutLane(e.Lane) || e.Distance < 10 ||
                lane.Length - e.Distance < 10 || !_graph.SourceNetwork.TryGetEdge(lane.EdgeId, out var road) ||
                !RoadProfile.SupportsCurbParking(road.Kind) || RoadProfile.Get(road).HasBikeLane) return false;
            var curve = road.Curve;
            var axis = new Vec2(curve.P3.X - curve.P0.X, curve.P3.Z - curve.P0.Z).Normalized.PerpRight;
            float Side(Vec3 d) => axis.X * d.X + axis.Z * d.Z;
            if (Math.Abs(Side(curve.P1 - curve.P0)) > .01f || Math.Abs(Side(curve.P2 - curve.P0)) > .01f) return false;
            // Include reserved bays and vehicles parked at arbitrary poses.
            for (int i = 0; i < _slots.Count; i++)
                if (_parked[i].IsValid && _slots[i].Lane == e.Lane && InPullPath(_slots[i].Distance - e.Distance)) return false;
            _graph.SampleLane(e.Lane, e.Distance, out var pos, out var forward);
            var right = new Vec3(forward.Z, 0, -forward.X).Normalized;
            foreach (var other in _trips)
            {
                if (!other.CustomParked || other.Agent.ConcealedInParking) continue;
                var delta = other.ParkedPosition - pos;
                float radius = other.Agent.Length * .5f + 1f;
                if (Math.Abs(Vec3.Dot(delta, forward) - PullRoll) < radius + a.Length * .5f + PullRoll &&
                    Math.Abs(Vec3.Dot(delta, right) - 2f) < radius + 2f && Math.Abs(delta.Y) < 3f) return false;
            }
            return true;
        }

        private Entry PriorityLeader(Trip t, Entry leader, float remaining)
        {
            for (var e = leader; e != null && e.Distance - t.Agent.Distance <= 45f; e = e.Ahead)
            {
                var car = e.Trip;
                if (car.YieldTo != t)
                {
                    float limit = t.Agent.Distance + remaining - (car.Agent.Length + t.Agent.Length) * .5f - Gap;
                    if (e.Distance > limit || !CanPullAside(e)) break;
                    car.YieldTo = t;
                    car.PullLimit = Math.Min(limit, Length(e.Lane) - car.Agent.Length * .5f - StopMargin);
                    if (car.Index + 1 == car.RouteCount) car.PullLimit = Math.Min(car.PullLimit, car.Destination);
                    else if (!car.Route[car.Index + 1].IsConnector) car.PullLimit = Math.Min(car.PullLimit, MergeLimit(car));
                }
                if (leader == e && car.PullProgress >= 1f) leader = e.Ahead;
            }
            return leader;
        }

        private void YieldOnShoulder(Trip t, float dt)
        {
            EndMergeTurn(t.Body);
            ref var a = ref t.Agent;
            ref var unit = ref t.YieldTo.Agent;
            float separation = (unit.Length + a.Length) * .5f + Gap;
            bool waiting = unit.Active && !unit.Parked && unit.CurrentLane == a.CurrentLane &&
                unit.Distance - a.Distance < separation &&
                (unit.HasPriority || t.PullProgress == 1 && a.Distance - unit.Distance < separation);
            // A truck can pull out between the responder and a yielding row.
            // Release the row from the back so the truck can move forward.
            if (waiting && a.Distance - unit.Distance >= separation)
            {
                var behind = t.Body.Behind?.Trip;
                waiting = behind == t.YieldTo || behind?.YieldTo == t.YieldTo;
            }
            if (waiting && t.PullProgress == 1) { a.Speed = 0; return; }
            MoveOnShoulder(t, dt, waiting, PullWidth);
        }

        private void MoveOnShoulder(Trip t, float dt, bool waiting, float width)
        {
            ref var a = ref t.Agent;
            float room = Math.Min(GapTo(t, t.Body.Ahead, -a.Distance), t.PullLimit - a.Distance);
            if (t.Index + 1 < t.RouteCount && !t.Route[t.Index + 1].IsConnector)
                room = Math.Min(room, LaneSwapRoom(t, t.Route[t.Index + 1]));
            var owner = _mergeRequest[a.CurrentLane.Index];
            if (owner != null)
            {
                float back = owner.RequestedDistance - (a.Length + owner.Agent.Length) * .5f - Gap - a.Distance;
                if (back >= 0) room = Math.Min(room, back - .001f);
            }
            if (t.YieldTo == null)
            {
                if (t.PullProgress == 1 && room >= 9f) t.DepartureRun = Math.Min(room, 12f);
                if (t.DepartureRun > 0)
                {
                    // Ease the lateral offset over distance, with a rolling exit at the lane tangent.
                    float run = t.DepartureRun;
                    if (dt < 1e-6f) return;
                    float elapsed = Math.Min(1f, t.PullRate + dt / 2.1f);
                    if (elapsed > .99999f) elapsed = 1f;
                    float remaining = 1f - elapsed * elapsed;
                    float advance = run * (t.PullProgress - remaining);
                    if (advance <= room + .0001f)
                    {
                        t.PullRate = elapsed;
                        t.PullProgress = remaining;
                        // A quarter of the run to steer in, half at steady heading, a quarter to straighten.
                        float ramp = Math.Min(remaining, 1 - remaining);
                        float blend = ramp < .25f ? 2 * ramp * ramp : ramp - .125f;
                        blend /= .75f;
                        float lateral = width * (remaining > .5f ? 1 - blend : blend);
                        float delta = lateral - a.LateralPullOffset;
                        a.Distance += advance;
                        t.Body.Distance = a.Distance;
                        float arc = MathF.Sqrt(advance * advance + delta * delta);
                        a.Travelled += arc;
                        a.Speed = arc / dt;
                        a.LateralPullOffset = lateral;
                        t.PullSteer = -width * Math.Min(1, 4 * ramp) / (.75f * run);
                        a.PullingOver = remaining > 0;
                        return;
                    }
                    // A new obstruction leaves only the short manoeuvre.
                    t.DepartureRun = t.PullRate = 0;
                }
            }
            // The front car rolls first. A boxed-in follower eases sideways until
            // its leader makes space. Ease the rate through zero on cancellation.
            float rate = waiting ? 1f : -1f;
            t.PullRate += Math.Clamp(rate - t.PullRate, -5 * dt, 5 * dt);
            float duration = room > .01f ? 2.05f : 2.4f;
            float p = t.PullProgress = Math.Clamp(t.PullProgress + dt * t.PullRate / duration, 0, 1);
            if (p == 1 || p == 0) t.PullRate = 0;
            float offset = width * Smooth(p);
            float sideways = offset - a.LateralPullOffset;
            float move = Math.Min(Math.Max(0, room), Math.Abs(sideways) * (PullRoll / PullWidth));
            a.Distance += move;
            t.Body.Distance = a.Distance;
            bool departing = t.YieldTo == null;
            float travelled = departing ? MathF.Sqrt(move * move + sideways * sideways) : move;
            a.Travelled += travelled;
            a.Speed = travelled / dt;
            a.LateralPullOffset = offset;
            // Bound the swept corners of the longest resident pickup (5.35 x 1.90 m)
            // inside the narrowest half-lane plus parking strip (1.5 + 2.2 m).
            float limit = .24f * 4 * p * (1 - p);
            if (departing) limit *= Math.Min(1, 5.35f / a.Length);
            float steer = MathF.Atan2(sideways, move) * (.04f + .22f * Math.Min(1, a.Speed));
            t.PullSteer = Math.Clamp(t.PullSteer + Math.Clamp(steer - t.PullSteer, -.5f * dt, .5f * dt), -limit, limit);
            a.PullingOver = p > 0;
            if (!a.PullingOver) t.YieldTo = null;
        }

        private void Advance(Trip t, float dt)
        {
            ref var a = ref t.Agent;
            if (t.YieldTo != null) { YieldOnShoulder(t, dt); return; }
            if (t.PullProgress > 0)
            {
                EndMergeTurn(t.Body);
                MoveOnShoulder(t, dt, false, t.DepartureWidth);
                return;
            }
            if (t.RerouteCooldown > 0f)
                t.RerouteCooldown = Math.Max(0f, t.RerouteCooldown - dt);
            if (a.DwellTimer > 0)
            {
                EndMergeTurn(t.Body);
                t.JunctionWait = 0;
                a.DwellTimer = Math.Max(0, a.DwellTimer - dt);
                if (a.DwellTimer == 0) t.Departing = true;
                return;
            }
            if (!a.HasPriority || t.Body.Ahead?.Trip.YieldTo != t && t.Body.Behind?.Trip.YieldTo != t)
                TryRerouteIfUpcomingJammed(t);
            LaneId next = t.Index + 1 < t.RouteCount ? t.Route[t.Index + 1] : default;
            if (t.RequestedLane.IsValid && t.RequestedLane != next) ReleaseMerge(t);
            if (next.IsValid && Adjacent(a.CurrentLane, next) && !t.Shadow.Lane.IsValid)
            {
                ChangeLane(t, next);
                if (!a.Active) return;
                next = t.Index + 1 < t.RouteCount ? t.Route[t.Index + 1] : default;
            }
            float remaining = Math.Max(0, (next.IsValid ? Length(a.CurrentLane) : Math.Min(Length(a.CurrentLane), t.Destination)) - a.Distance);
            var leader = t.Body.Ahead;
            if (a.HasPriority && leader != null && !a.CurrentLane.IsConnector && !t.Shadow.Lane.IsValid &&
                (!next.IsValid || next.IsConnector)) leader = PriorityLeader(t, leader, remaining);
            // A cancelled call may finish an already overlapping pass, but cannot start another.
            else if (leader != null && leader.Trip.YieldTo == t && leader.Trip.PullProgress == 1 &&
                GapTo(t, leader, -a.Distance) < 0) leader = leader.Ahead;
            float room = GapTo(t, leader, -a.Distance);
            if (t.Shadow.Lane.IsValid)
            {
                // The leader in our new lane may need to cross our shadow. Reserve its gap
                // on the old lane too, before rounding our position can trap both vehicles.
                float stop = Math.Min(GapTo(t, t.Shadow.Ahead, 0), MergeRoom(t, t.Body.Ahead, t.Shadow.Lane, 0) - .001f);
                if (float.IsFinite(stop))
                {
                    var shadow = _graph.EdgeLanes[t.Shadow.Lane.Index];
                    float at = _graph.EdgeLanes[a.CurrentLane.Index].Geometry.DistanceAtParameter(shadow.Geometry.ParameterAt(Math.Max(0, stop)));
                    room = Math.Min(room, at - a.Distance);
                }
                // Projecting the stop and projecting the leader differ on bends and at float boundaries.
                // Keep both limits until the shadow clears, reserving a millimetre for rounding.
                room = Math.Min(room, MergeRoom(t, t.Shadow.Ahead, a.CurrentLane, a.Distance) - .001f);
            }
            bool changePending = next.IsValid && Adjacent(a.CurrentLane, next);
            if (changePending && IsRoundaboutLane(a.CurrentLane) &&
                remaining <= a.Length * .5f + StopMargin + 3f && ContinueAroundRoundabout(t))
            {
                next = t.Route[1];
                changePending = false;
            }
            if (changePending)
                room = Math.Min(room, t.Shadow.Lane.IsValid ? SwapStopRoom(t, next) : LaneSwapRoom(t, next));
            // Reciprocal lane changes are already ordered by SwapPriority.
            // Let vehicles already inside the gap clear it. Stop the first
            // upstream follower before it can replace them.
            if (!a.CurrentLane.IsConnector && !changePending && !t.Shadow.Lane.IsValid &&
                t.HoldCount == 0 && !a.HasPriority && !IsRoundaboutLane(a.CurrentLane))
            {
                var owner = _mergeRequest[a.CurrentLane.Index];
                if (owner != null)
                {
                    float back = owner.RequestedDistance - (a.Length + owner.Agent.Length) * .5f - Gap - a.Distance;
                    if (back >= 0f) room = Math.Min(room, back - .001f);
                }
            }
            if (next.IsValid && !changePending)
            {
                var nextLeader = _first[Key(next)];
                if (nextLeader != null)
                    room = Math.Min(room, GapTo(t, nextLeader, remaining));
                else if (next.IsConnector && t.Index + 2 < t.RouteCount)
                    room = Math.Min(room, GapTo(t, _first[Key(t.Route[t.Index + 2])], remaining + Length(next)));
            }
            float half = a.Length * .5f;
            bool blocked = next.IsConnector && !CanEnter(t, next);
            float toStopLine = remaining - half - StopMargin;
            if (blocked || changePending) room = Math.Min(room, toStopLine);
            float mergeLimit = changePending ? MergeLimit(t) : float.PositiveInfinity;
            if (changePending) room = Math.Min(room, mergeLimit - a.Distance);
            if (t.StopIndex == t.Index && !t.Departing) room = Math.Min(room, t.StopDistance - a.Distance);
            bool scheduledStop = t.StopIndex == t.Index && !t.Departing;
            bool gateExit = !next.IsValid && !a.CurrentLane.IsConnector && !scheduledStop &&
                (!float.IsFinite(t.Destination) || t.Destination >= Length(a.CurrentLane) - .01f) &&
                _graph.SourceNetwork.TryGetNode(_graph.EdgeLanes[a.CurrentLane.Index].ToNode, out var exitNode) && exitNode.IsMapGate;
            if (!next.IsValid && !gateExit) room = Math.Min(room, remaining);
            var roadLane = a.CurrentLane.IsConnector ? _graph.Connectors[a.CurrentLane.Index].Incoming : a.CurrentLane;
            var lane = _graph.EdgeLanes[roadLane.Index];
            float limit = (lane.SpeedLimit / 3.6f) * VisualSpeedScale;
            if (_graph.SourceNetwork.TryGetEdge(lane.EdgeId, out var road))
            {
                bool dedicatedBusLane = a.Role == VehicleRole.Bus && (lane.AllowedAgents & RoadLaneAgents.Car) == 0;
                float loadFactor = dedicatedBusLane ? 0.15f : 1f;
                // Keep speed modulation gentle so real car-following & signals govern congestion without locking empty lanes into a crawl.
                limit /= 1f + Math.Clamp(road.TrafficLoad, 0f, 1.5f) * 0.45f * loadFactor;
            }
            bool isBicycle = a.Role == VehicleRole.Car &&
                (AmbientTrafficV2.IsBicycleVariant(a.VisualVariant) || VehicleScaleCatalog.IsResidentBicycleVariant(a.VisualVariant));
            bool isScooter = a.Role == VehicleRole.Car && !isBicycle && VehicleScaleCatalog.IsResidentScooterVariant(a.VisualVariant);
            float accel = BaseAcceleration;
            float brake = BaseBraking;
            if (a.HasPriority)
            {
                limit *= 1.30f;
                accel = BaseAcceleration * 1.25f;
                brake = BaseBraking * 1.20f;
            }
            else if (isBicycle)
            {
                limit = Math.Min(limit * 0.38f, (20f / 3.6f) * VisualSpeedScale);
                accel = BaseAcceleration * 0.45f;
            }
            else if (isScooter)
            {
                limit *= 1.08f;
                accel = BaseAcceleration * 1.20f;
            }
            else if (a.Role == VehicleRole.Bus || a.Role == VehicleRole.Garbage || a.Role == VehicleRole.Freight || a.Role == VehicleRole.Hearse ||
                (a.Role == VehicleRole.OutsideTraffic && a.VisualVariant == VehicleScaleCatalog.OutsideCoachVariant))
            {
                limit *= 0.92f;
                accel = BaseAcceleration * 0.85f;
            }
            room = Math.Max(0, room);
            float desired = Math.Min(Math.Min(a.MaxSpeed, limit), MathF.Sqrt(2f * brake * room));
            if (leader != null) desired = Math.Min(desired, leader.Trip.Agent.Speed + room / .8f);
            float speed = Math.Clamp(desired, Math.Max(0f, a.Speed - brake * dt), a.Speed + accel * dt);
            // At sub-millimetre range following speed can round to no motion on Mono.
            // Finish only if all spacing, shadow and signal limits allow the full distance.
            float toGoal = scheduledStop ? t.StopDistance - a.Distance : remaining;
            float move = (scheduledStop || !next.IsValid) && toGoal >= 0 && toGoal < .001f && toGoal <= room && toGoal <= remaining
                ? toGoal : Math.Min(Math.Min(room, remaining), speed * dt);
            if (!blocked && next.IsConnector && remaining - move <= half + StopMargin)
                Hold(t, next, remaining);
            a.Distance += move; t.Agent.Travelled += move; t.Body.Distance = a.Distance;
            if (leader != t.Body.Ahead && t.Body.Ahead != null && t.Body.Ahead.Distance < a.Distance)
            {
                Remove(t.Body);
                Insert(t.Body, a.CurrentLane, a.Distance);
            }
            ReleaseCleared(t, false);
            a.Speed = room <= move ? 0 : speed;
            if (changePending && a.Speed < .4f) EndMergeTurn(t.Body);
            t.JunctionWait = a.Speed < .4f && !scheduledStop &&
                (changePending && !t.Shadow.Lane.IsValid && !IsRoundaboutLane(a.CurrentLane) ||
                remaining <= half + StopMargin + 4f &&
                (changePending || next.IsConnector && _signals.GetPhaseCount(_graph.Connectors[next.Index].NodeId) == 0))
                ? t.JunctionWait + dt : 0f;
            a.LateralPullOffset = 0;
            if (t.Shadow.Lane.IsValid)
            {
                float parameter = _graph.EdgeLanes[a.CurrentLane.Index].Geometry.ParameterAt(a.Distance);
                t.Shadow.Distance = _graph.EdgeLanes[t.Shadow.Lane.Index].Geometry.DistanceAtParameter(parameter);
                // Successive merges can run out of road at a destination or stop line.
                // Keep both lanes occupied while finishing laterally. Smooth has
                // peak second derivative 6, so a shift of width w takes sqrt(6w/a).
                bool finalMerge = !next.IsValid && float.IsFinite(t.Destination) &&
                    t.Index >= 2 && Adjacent(t.Route[t.Index - 2], t.Shadow.Lane);
                float progress = (t.Agent.Travelled - t.ChangeStart) / t.ChangeLength;
                if (a.Distance == mergeLimit || finalMerge && move >= remaining || changePending && move >= toStopLine)
                {
                    t.ChangeAtStop = Math.Max(t.ChangeAtStop, progress) +
                        dt * MathF.Sqrt(accel / (6 * Math.Abs(t.ChangeOffset)));
                    progress = t.ChangeAtStop;
                }
                float blend = Smooth(progress);
                a.LateralPullOffset = t.ChangeOffset * (1 - blend);
                if (blend >= 1) Remove(t.Shadow);
                else if (finalMerge && move >= remaining) return;
            }
            if (t.StopIndex == t.Index)
            {
                float blend = Smooth(1 - Math.Abs(t.StopDistance - a.Distance) / 9);
                a.LateralPullOffset += t.CurbOffset * blend;
                a.PullingOver = blend > 0;
                if (!t.Departing && a.Distance >= t.StopDistance)
                {
                    a.Speed = 0;
                    a.DwellTimer = t.Dwell;
                    if (a.Role == VehicleRole.Bus && t.Dwell > 0) BusArrived?.Invoke(a.Id);
                    return;
                }
                if (t.Departing && blend == 0) { t.StopIndex = -1; a.PullingOver = false; }
            }
            if (move < remaining || blocked || changePending) return;
            Remove(t.Body); Remove(t.Shadow);
            a.PullingOver = false; a.LateralPullOffset = 0;
            if (!next.IsValid)
            {
                if (gateExit) ExitedGate?.Invoke(a, _graph.EdgeLanes[a.CurrentLane.Index]);
                if (a.HasPriority) SetPriority(a.Id, false);
                if (t.HelpedBy != null) StopHelping(t.HelpedBy);
                a.Active = false; a.Speed = 0; ReleaseCleared(t, true); FleetVersion++;
                return;
            }
            t.Index++; a.CurrentLane = next; a.Distance = 0;
            Insert(t.Body, next, 0);
        }
    }
}
