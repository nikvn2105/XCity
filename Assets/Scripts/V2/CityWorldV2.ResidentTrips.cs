using System.Collections.Generic;

namespace XCity.V2
{
    internal sealed partial class CityWorldV2
    {
        private const int MaxResidentTripVisuals = 12;
        private const float MaxWalkDistance = 600f;
        private readonly Dictionary<long, (EntityId Walker, TransitOperationsV2.BusTrip Bus)> _residentWalkerTrips =
            new Dictionary<long, (EntityId, TransitOperationsV2.BusTrip)>();
        private readonly List<long> _finishedResidentTrips = new List<long>();
        private int _residentTripHour = -1, _residentTripCursor, _residentTripBuildingVersion = -1, _residentTripDistrictVersion = -1;
        private long _residentTripDay;
        private float _residentTripDelay;

        internal bool TryResidentTrip(EntityId walker, out ResidentTripV2 trip) => _walkers.TryGetResidentTrip(walker, out trip);

        private void StepResidentTrips(float dt, float clockHour)
        {
            int hour = (int)clockHour;
            var economy = City.Economy;
            long day = GameClock.DayAt(economy.TickCount);
            var schedule = economy.ResidentTrips;
            if (hour != _residentTripHour || day != _residentTripDay)
            {
                if (day != _residentTripDay || City.Buildings.Version != _residentTripBuildingVersion ||
                    City.Districts.Version != _residentTripDistrictVersion)
                {
                    schedule.Rebuild(day);
                    _residentTripBuildingVersion = City.Buildings.Version;
                    _residentTripDistrictVersion = City.Districts.Version;
                }
                _residentTripDay = day;
                _residentTripHour = hour;
                _residentTripCursor = 0;
                _residentTripDelay = 0;
            }
            _residentTripDelay -= dt;
            if (_residentTripDelay > 0) return;
            _residentTripDelay = 1f;

            _finishedResidentTrips.Clear();
            foreach (var pair in _residentWalkerTrips)
            {
                var active = pair.Value;
                if (active.Bus != null) TransitOperations.ExpireResidentWait(active.Bus);
                if (!economy.Residents.TryGetResident(pair.Key, out _))
                {
                    if (active.Bus?.Pending == true) active.Bus.Cancel();
                    if (active.Bus?.Walker.IsValid == true) _walkers.Remove(active.Bus.Walker);
                    if (active.Walker.IsValid) _walkers.Remove(active.Walker);
                }
                else if (active.Bus?.Pending == true || _walkers.IsAlive(active.Bus?.Walker ?? active.Walker)) continue;
                _finishedResidentTrips.Add(pair.Key);
            }
            foreach (long id in _finishedResidentTrips) _residentWalkerTrips.Remove(id);

            int groups = schedule.GroupCount(hour);
            if (_residentTripCursor >= groups || _residentWalkerTrips.Count >= MaxResidentTripVisuals ||
                _walkers.Citizens.Count >= TransitOperationsV2.MaxTotalCitizensForAlighting) return;
            int firstGroup = (int)(ResidentRegistryV2.Key(economy.Residents.Seed, day, (uint)hour) % (uint)groups);
            var trip = schedule.GetGroup(hour, (firstGroup + _residentTripCursor++) % groups).Sample;
            if (_residentWalkerTrips.ContainsKey(trip.ResidentId) ||
                !economy.Residents.TryGetResident(trip.ResidentId, out var person) ||
                ResidentTripsV2.IsInfant(person, day, economy.Residents.DaysPerYear) ||
                !City.Buildings.TryGet(trip.Origin, out var origin) || !ResidentTripsV2.CanVisit(in origin) ||
                !City.Buildings.TryGet(trip.Destination, out var destination) || !ResidentTripsV2.CanVisit(in destination) ||
                origin.NetworkId != destination.NetworkId ||
                person.Home != (trip.ReturningHome ? trip.Destination : trip.Origin)) return;
            economy.Assignments.TryGetResident(trip.ResidentId, out var assignment);
            var visited = trip.ReturningHome ? trip.Origin : trip.Destination;
            if (trip.Purpose == ResidentTripPurposeV2.School && assignment.School != visited ||
                trip.Purpose == ResidentTripPurposeV2.Work && assignment.Workplace != visited) return;
            Vec2 from = SidewalkAccess(in origin.Access);
            Vec2 to = SidewalkAccess(in destination.Access);
            int start = _walkers.FindNearestNode(from, 160f * 160f);
            int goal = _walkers.FindNearestNode(to, 160f * 160f);
            if (start < 0 || goal < 0 || start == goal) return;
            City.Buildings.TryGet(assignment.Workplace, out var workplace);
            byte archetype = ResidentTripsV2.Appearance(person, assignment, workplace.Model);
            float speed = person.Age < 12 || person.Age >= 65 ? 1.8f : CitizenSimulationV2.DefaultRoamingSpeed;
            var bus = TransitOperations.TryStartResidentBusTrip(in trip, from, to, start, goal, archetype, speed);
            if (bus != null) _residentWalkerTrips.Add(trip.ResidentId, (default, bus));
            else if (Vec2.DistanceSq(from, to) <= MaxWalkDistance * MaxWalkDistance)
            {
                var walker = _walkers.SpawnTrip(start, goal, archetype, speed, trip);
                if (walker.IsValid) _residentWalkerTrips.Add(trip.ResidentId, (walker, null));
            }
        }

        private Vec2 SidewalkAccess(in RoadAccessPoint access)
        {
            var gate = ServiceRoadDistanceV2.Gate(in access);
            if (!City.Roads.TryGetEdge(access.EdgeId, out var edge)) return gate;
            var profile = RoadProfile.Get(edge);
            var outward = new Vec2(access.OutwardNormal.X, access.OutwardNormal.Z).Normalized;
            var offset = RoadProfile.SidewalkCenterOffset(profile);
            // RoadPoint is already at the outer edge. Preserve the legacy fallback on roads without walks.
            if (profile.SidewalkWidth > 0f) offset -= profile.HalfWidth;
            return gate + outward * offset;
        }
    }
}
