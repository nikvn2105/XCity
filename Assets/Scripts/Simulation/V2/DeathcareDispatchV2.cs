using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public sealed class DeathcareDispatchV2
    {
        public const int HearseCapacity = 2;
        private const float DispatchInterval = 4f;
        private const float RetryInterval = 2f;

        private sealed class Trip
        {
            internal EntityId Facility, Vehicle, Target;
            internal Vec3 Position, Forward;
            internal float Retry;
            internal int Carrying;
            internal bool Returning;
        }

        private readonly BuildingManagerV2 _buildings;
        private readonly List<EntityId> _allIds = new List<EntityId>(128);
        private readonly List<EntityId> _facilities = new List<EntityId>(16);
        private readonly List<EntityId> _pendingHomes = new List<EntityId>(64);
        private readonly List<Trip> _active = new List<Trip>(32);
        private readonly Stack<Trip> _freePool = new Stack<Trip>(32);
        private AccessTrips _trips;
        private float _dispatchClock;

        public int ActiveHearses => _active.Count;
        public int CompletedPickups { get; private set; }

        public DeathcareDispatchV2(BuildingManagerV2 buildings, LaneGraph graph, VehicleSimulationV2 fleet)
        {
            _buildings = buildings ?? throw new ArgumentNullException(nameof(buildings));
            _trips = new AccessTrips(graph, fleet, buildings.Districts);
        }

        public static int CemeteryCapacity(BuildingManagerV2 buildings, EntityId cemeteryId)
        {
            int extensions = buildings != null ? buildings.CountExtensions(cemeteryId, BuildingExtensionKind.Garage) : 0;
            return BuildingRules.CemeteryBaseCapacity + extensions * BuildingRules.CemeteryExtensionCapacity;
        }

        public static int CrematoriumCapacity(BuildingManagerV2 buildings, EntityId crematoriumId)
        {
            int extensions = buildings != null ? buildings.CountExtensions(crematoriumId, BuildingExtensionKind.Garage) : 0;
            int baseCap = BuildingRules.CrematoriumDailyCapacity + extensions * BuildingRules.CrematoriumExtensionCapacity;
            if (buildings == null) return baseCap;
            int eff = buildings.ServiceEfficiencyPercent(BudgetService.Health);
            return eff == 100 ? baseCap : Math.Max(1, (baseCap * eff + 50) / 100);
        }

        public void Rebind(LaneGraph graph, VehicleSimulationV2 fleet)
        {
            _trips = new AccessTrips(graph, fleet, _buildings.Districts);
            for (int i = 0; i < _active.Count; i++)
            {
                var trip = _active[i];
                trip.Vehicle = fleet.SpawnParked(VehicleRole.Hearse, 0, trip.Position, trip.Forward);
                trip.Retry = 0f;
            }
        }

        internal void RedirectToMovedBuilding(EntityId id)
        {
            if (!_buildings.TryGet(id, out var building)) return;
            foreach (var trip in _active)
            {
                if (trip.Target != id) continue;
                if (_trips.Vehicles.SampleVehiclePose(trip.Vehicle, out var position, out var forward, out _))
                    (trip.Position, trip.Forward) = (position, forward);
                _trips.Vehicles.ParkAtPose(trip.Vehicle, trip.Position, trip.Forward);
                if (!Head(trip, building.Access)) trip.Retry = RetryInterval;
            }
        }

        public int Deployed(EntityId facilityId)
        {
            int count = 0;
            for (int i = 0; i < _active.Count; i++)
                if (_active[i].Facility == facilityId) count++;
            return count;
        }

        private int ReservedCapacity(EntityId facilityId)
        {
            int count = 0;
            for (int i = 0; i < _active.Count; i++)
            {
                var trip = _active[i];
                if (trip.Facility == facilityId)
                    count += trip.Returning ? trip.Carrying : HearseCapacity;
            }
            return count;
        }

        private bool IsTargetReserved(EntityId buildingId)
        {
            for (int i = 0; i < _active.Count; i++)
                if (!_active[i].Returning && _active[i].Target == buildingId) return true;
            return false;
        }

        public void Step(float dt)
        {
            if (dt <= 0f) return;

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var trip = _active[i];
                if (!_trips.Vehicles.TryGetVehicle(trip.Vehicle, out var hearse))
                {
                    RecycleTrip(i, despawn: false);
                    continue;
                }
                if (!trip.Returning && _buildings.IsAlive(trip.Target) &&
                    _buildings.IsRuined(in _buildings.GetSimulationRef(trip.Target)))
                {
                    RecycleTrip(i, despawn: true);
                    continue;
                }
                if (_trips.Vehicles.SampleVehiclePose(trip.Vehicle, out var position, out var forward, out _))
                    (trip.Position, trip.Forward) = (position, forward);

                if (hearse.Active && !hearse.Parked) continue;

                if (hearse.Parked)
                {
                    if ((trip.Retry -= dt) > 0f) continue;
                    trip.Retry = RetryInterval;
                    if (_buildings.TryGet(trip.Target, out var target))
                        Head(trip, target.Access);
                    else if (_buildings.TryGet(trip.Facility, out var home) && Head(trip, home.Access))
                    {
                        trip.Target = trip.Facility;
                        trip.Returning = true;
                    }
                    else if (!_buildings.TryGet(trip.Facility, out _))
                    {
                        RecycleTrip(i, despawn: true);
                    }
                    continue;
                }

                // Arrived at destination
                if (trip.Returning || trip.Target == trip.Facility || !_buildings.TryGet(trip.Facility, out var facility))
                {
                    if (trip.Carrying > 0 && _buildings.TryGet(trip.Facility, out _))
                    {
                        ref var facRef = ref _buildings.GetSimulationRef(trip.Facility);
                        if (facRef.Model == BuildingModel.Cemetery)
                        {
                            int cap = CemeteryCapacity(_buildings, facRef.Id);
                            facRef.BuriedCount = (ushort)Math.Min(cap, facRef.BuriedCount + trip.Carrying);
                        }
                        else if (facRef.Model == BuildingModel.Crematorium)
                        {
                            facRef.DailyProcessed = (ushort)Math.Min(ushort.MaxValue, facRef.DailyProcessed + trip.Carrying);
                        }
                        CompletedPickups += trip.Carrying;
                    }
                    RecycleTrip(i, despawn: true);
                    continue;
                }

                // Arrived at residential building: pick up pending deceased
                if (_buildings.TryGet(trip.Target, out _))
                {
                    ref var home = ref _buildings.GetSimulationRef(trip.Target);
                    int picked = Math.Min(HearseCapacity, (int)home.PendingDeceased);
                    if (picked > 0)
                    {
                        home.PendingDeceased = (ushort)(home.PendingDeceased - picked);
                        if (home.PendingDeceased == 0) home.DeceasedWaitTicks = 0;
                        trip.Carrying = picked;
                    }
                }

                trip.Returning = true;
                trip.Target = trip.Facility;
                _trips.Vehicles.ParkAtPose(trip.Vehicle, trip.Position, trip.Forward);
                if (!Head(trip, facility.Access))
                    trip.Retry = RetryInterval;
            }

            if ((_dispatchClock -= dt) > 0f) return;
            _dispatchClock = DispatchInterval;
            DispatchPending();
        }

        private void DispatchPending()
        {
            if (!_trips.Vehicles.HasRoomFor(VehicleRole.Hearse)) return;

            _allIds.Clear();
            _facilities.Clear();
            _pendingHomes.Clear();
            _buildings.CopyIds(_allIds);

            for (int i = 0; i < _allIds.Count; i++)
            {
                var id = _allIds[i];
                ref var b = ref _buildings.GetSimulationRef(id);
                if (b.ParentBuildingId.IsValid || !b.Access.IsValid || _buildings.IsRuined(in b)) continue;
                if (BuildingRules.IsDeathcare(b.Model))
                {
                    if (b.Powered && HasFacilityCapacity(b)) _facilities.Add(id);
                }
                else if (b.Type == CellType.Residential && b.PendingDeceased > 0 && !IsTargetReserved(id))
                {
                    _pendingHomes.Add(id);
                }
            }

            if (_facilities.Count == 0 || _pendingHomes.Count == 0) return;

            for (int h = 0; h < _pendingHomes.Count; h++)
            {
                if (!_trips.Vehicles.HasRoomFor(VehicleRole.Hearse)) break;
                var homeId = _pendingHomes[h];
                if (!_buildings.TryGet(homeId, out var home) || home.PendingDeceased == 0) continue;

                EntityId bestFacility = default;
                float bestDistSq = float.PositiveInfinity;
                for (int f = 0; f < _facilities.Count; f++)
                {
                    var facId = _facilities[f];
                    if (!_buildings.TryGet(facId, out var fac)) continue;
                    if (Deployed(facId) >= _buildings.MaxVehicles(facId)) continue;
                    if (!HasFacilityCapacity(fac)) continue;

                    float distSq = Vec2.DistanceSq(fac.Footprint.Center, home.Footprint.Center);
                    if (distSq >= bestDistSq) continue;

                    // Verify round-trip reachability
                    if (!float.IsFinite(_trips.Plan(fac.Access, home.Access, VehicleRole.Hearse, out _, out _))) continue;
                    if (!float.IsFinite(_trips.Plan(home.Access, fac.Access, VehicleRole.Hearse, out _, out _))) continue;

                    bestDistSq = distSq;
                    bestFacility = facId;
                }

                if (!bestFacility.IsValid) continue;
                _buildings.TryGet(bestFacility, out var chosen);
                var hearse = _trips.Depart(chosen.Access, home.Access, VehicleRole.Hearse);
                if (!hearse.IsValid) continue;

                var trip = _freePool.Count > 0 ? _freePool.Pop() : new Trip();
                trip.Facility = bestFacility;
                trip.Vehicle = hearse;
                trip.Target = homeId;
                trip.Retry = 0f;
                trip.Carrying = 0;
                trip.Returning = false;
                _trips.Vehicles.SampleVehiclePose(hearse, out trip.Position, out trip.Forward, out _);
                _active.Add(trip);
            }
        }

        private bool HasFacilityCapacity(in BuildingEntity fac)
        {
            if (fac.Model == BuildingModel.Cemetery)
                return fac.BuriedCount + ReservedCapacity(fac.Id) < CemeteryCapacity(_buildings, fac.Id);
            if (fac.Model == BuildingModel.Crematorium)
                return fac.DailyProcessed + ReservedCapacity(fac.Id) < CrematoriumCapacity(_buildings, fac.Id);
            return false;
        }

        private bool Head(Trip trip, RoadAccessPoint access) =>
            float.IsFinite(_trips.PlanFrom(trip.Position, access, VehicleRole.Hearse, out float start, out float end)) &&
            _trips.Vehicles.UnparkAndRoute(trip.Vehicle, _trips.Route, start, end);

        private void RecycleTrip(int index, bool despawn)
        {
            var trip = _active[index];
            if (despawn && trip.Vehicle.IsValid) _trips.Vehicles.Despawn(trip.Vehicle);
            _active.RemoveAt(index);
            trip.Facility = default;
            trip.Vehicle = default;
            trip.Target = default;
            trip.Carrying = 0;
            trip.Returning = false;
            _freePool.Push(trip);
        }
    }
}
