using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum ResidentTripPurposeV2 : byte { School, Work, Shopping, Health, Leisure }

    public readonly struct ResidentTripV2
    {
        public long ResidentId { get; }
        public EntityId Origin { get; }
        public EntityId Destination { get; }
        public int Hour { get; }
        public ResidentTripPurposeV2 Purpose { get; }
        public bool ReturningHome { get; }

        internal ResidentTripV2(long resident, EntityId origin, EntityId destination, int hour,
            ResidentTripPurposeV2 purpose, bool returningHome) =>
            (ResidentId, Origin, Destination, Hour, Purpose, ReturningHome) =
                (resident, origin, destination, hour, purpose, returningHome);
    }

    public sealed class ResidentTripsV2
    {
        private const float ErrandRadius = 1200f;
        private const int UnassignedAreaWidth = 256;
        private readonly ResidentRegistryV2 _residents;
        private readonly CitizenAssignmentsV2 _assignments;
        private readonly BuildingManagerV2 _buildings;
        private readonly List<long> _people = new List<long>();
        private readonly List<EntityId> _nearby = new List<EntityId>();
        private readonly Dictionary<(EntityId Home, ResidentTripPurposeV2 Purpose), EntityId> _errands =
            new Dictionary<(EntityId, ResidentTripPurposeV2), EntityId>();
        private readonly Dictionary<(Area From, Area To, int Hour, ResidentTripPurposeV2 Purpose, bool Return), int> _groups =
            new Dictionary<(Area, Area, int, ResidentTripPurposeV2, bool), int>();
        private readonly List<TripGroup>[] _hours = new List<TripGroup>[24];
        private long _day;

        private readonly struct Area : IEquatable<Area>
        {
            internal readonly EntityId District;
            internal readonly int X, Z;
            internal Area(in BuildingEntity building)
            {
                District = building.DistrictId;
                X = District.IsValid ? 0 : (int)MathF.Floor(building.Position.X / UnassignedAreaWidth);
                Z = District.IsValid ? 0 : (int)MathF.Floor(building.Position.Z / UnassignedAreaWidth);
            }
            public bool Equals(Area other) => District == other.District && X == other.X && Z == other.Z;
            public override bool Equals(object obj) => obj is Area other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(District, X, Z);
        }

        public readonly struct TripGroup
        {
            public ResidentTripV2 Sample { get; }
            public int Count { get; }
            internal readonly uint Rank;
            internal TripGroup(ResidentTripV2 sample, int count, uint rank) => (Sample, Count, Rank) = (sample, count, rank);
        }

        internal ResidentTripsV2(ResidentRegistryV2 residents, CitizenAssignmentsV2 assignments, BuildingManagerV2 buildings)
        {
            (_residents, _assignments, _buildings) = (residents, assignments, buildings);
            for (int i = 0; i < _hours.Length; i++) _hours[i] = new List<TripGroup>();
        }

        public int GroupCount(int hour) => _hours[hour].Count;
        public TripGroup GetGroup(int hour, int index) => _hours[hour][index];

        internal void Rebuild(long day)
        {
            _day = day;
            foreach (var hour in _hours) hour.Clear();
            _groups.Clear();
            _errands.Clear();
            _residents.CopyResidentIds(_people);
            foreach (long id in _people)
            {
                if (!_residents.TryGetResident(id, out var person) || IsInfant(person, day, _residents.DaysPerYear) ||
                    !_buildings.TryGet(person.Home, out var home) || !CanVisit(in home)) continue;

                int busyStart = -1, busyEnd = -1;
                if (_assignments.TryGetResident(id, out var assignment))
                {
                    if (assignment.School.IsValid)
                    {
                        int end = assignment.EnrolledTier == EducationTierV2.University ? 15 : 16;
                        AddVisit(id, in home, assignment.School, 7, end, ResidentTripPurposeV2.School);
                        (busyStart, busyEnd) = (7, end);
                    }
                    if (assignment.Workplace.IsValid && assignment.WorkStartHour != assignment.WorkEndHour)
                    {
                        int start = (assignment.WorkStartHour + 23) % 24;
                        AddVisit(id, in home, assignment.Workplace, start, assignment.WorkEndHour, ResidentTripPurposeV2.Work);
                        if (busyStart < 0) (busyStart, busyEnd) = (start, assignment.WorkEndHour);
                        else busyEnd = Math.Max(busyEnd, assignment.WorkEndHour);
                    }
                }

                uint choice = ResidentRegistryV2.Key(_residents.Seed, id, (uint)day);
                if (person.Health != ResidentHealth.Healthy)
                    AddErrand(id, in home, 10 + (int)(choice % 5), busyStart, busyEnd, ResidentTripPurposeV2.Health);
                else if (person.Age >= 12 && choice % 4 == 0)
                    AddErrand(id, in home, 12 + (int)(choice % 7), busyStart, busyEnd, ResidentTripPurposeV2.Shopping);
                else if (person.Age >= 6 && choice % 3 == 1)
                    AddErrand(id, in home, 14 + (int)(choice % 5), busyStart, busyEnd, ResidentTripPurposeV2.Leisure);
            }
        }

        private void AddErrand(long resident, in BuildingEntity home, int hour, int busyStart, int busyEnd,
            ResidentTripPurposeV2 purpose)
        {
            if (busyStart >= 0 && (hour - busyStart + 24) % 24 <= (busyEnd - busyStart + 24) % 24)
                hour = busyEnd + 1;
            if (hour >= 22) return;
            var key = (home.Id, purpose);
            if (!_errands.TryGetValue(key, out var destination))
            {
                destination = FindErrand(in home, purpose);
                _errands.Add(key, destination);
            }
            AddVisit(resident, in home, destination, hour, hour + 1, purpose);
        }

        private EntityId FindErrand(in BuildingEntity home, ResidentTripPurposeV2 purpose)
        {
            Vec2 origin = ServiceRoadDistanceV2.Gate(in home.Access);
            _nearby.Clear();
            _buildings.QueryBuildings(Bounds2D.FromCenterExtents(origin, new Vec2(ErrandRadius, ErrandRadius)), _nearby);
            float best = ErrandRadius * ErrandRadius;
            EntityId result = default;
            foreach (var id in _nearby)
            {
                if (!_buildings.TryGet(id, out var site) || !CanVisit(in site) || site.NetworkId != home.NetworkId ||
                    !MatchesErrand(in site, purpose)) continue;
                float distance = Vec2.DistanceSq(ServiceRoadDistanceV2.Gate(in site.Access), origin);
                if (distance > best || distance == best && result.IsValid && id.CompareTo(result) >= 0) continue;
                best = distance;
                result = id;
            }
            return result;
        }

        private static bool MatchesErrand(in BuildingEntity site, ResidentTripPurposeV2 purpose) => purpose switch
        {
            ResidentTripPurposeV2.Health => site.Powered && ServiceCatalog.Get(site.Model).Coverage == ServiceCoverage.Health,
            ResidentTripPurposeV2.Shopping => site.Powered && site.Type == CellType.Commercial,
            ResidentTripPurposeV2.Leisure => ParkCatalog.IsPark(site.Model),
            _ => false
        };

        internal static bool CanVisit(in BuildingEntity site) => site.Level > 0 && site.Access.IsValid &&
            site.NetworkId != 0 && !site.Collapsed && !site.Abandoned && !site.ParentBuildingId.IsValid;

        private void AddVisit(long resident, in BuildingEntity home, EntityId destination, int start, int end,
            ResidentTripPurposeV2 purpose)
        {
            if (home.Id == destination || !_buildings.TryGet(destination, out var site) || !CanVisit(in site) ||
                home.NetworkId != site.NetworkId) return;
            AddLeg(new ResidentTripV2(resident, home.Id, destination, start, purpose, false), new Area(in home), new Area(in site));
            AddLeg(new ResidentTripV2(resident, destination, home.Id, end, purpose, true), new Area(in site), new Area(in home));
        }

        private void AddLeg(in ResidentTripV2 trip, Area from, Area to)
        {
            var key = (from, to, trip.Hour, trip.Purpose, trip.ReturningHome);
            var hour = _hours[trip.Hour];
            uint rank = ResidentRegistryV2.Key(_residents.Seed, trip.ResidentId, (uint)_day + 241u);
            if (_groups.TryGetValue(key, out int index))
            {
                var previous = hour[index];
                hour[index] = rank < previous.Rank ? new TripGroup(trip, previous.Count + 1, rank)
                    : new TripGroup(previous.Sample, previous.Count + 1, previous.Rank);
            }
            else
            {
                _groups.Add(key, hour.Count);
                hour.Add(new TripGroup(trip, 1, rank));
            }
        }

        internal static bool IsInfant(in ResidentViewV2 resident, long day, int daysPerYear) =>
            day - resident.BirthDay < daysPerYear;

        internal static byte Appearance(in ResidentViewV2 resident, in ResidentAssignmentV2 assignment,
            BuildingModel workplace = BuildingModel.Default)
        {
            int look = (int)(resident.AppearanceKey & 1u);
            if (resident.Age < 6) return 18;
            if (resident.Age < 12) return (byte)look;
            if (resident.Age < 18) return 19;
            if (resident.Age >= 65) return (byte)(resident.AppearanceKey % 3u == 0 ? 20 : 4 + look);
            if (assignment.EnrolledTier == EducationTierV2.University && !assignment.Workplace.IsValid) return 3;
            if (assignment.Workplace.IsValid)
            {
                var service = ServiceCatalog.Get(workplace).Coverage;
                if (service == ServiceCoverage.Police) return (byte)(look == 0 ? 10 : 27);
                if (service == ServiceCoverage.Fire) return (byte)(look == 0 ? 11 : 28);
                if (workplace == BuildingModel.NightMarket) return (byte)(look == 0 ? 12 : 29);
            }
            return assignment.Occupation switch
            {
                CitizenOccupationV2.Teacher or CitizenOccupationV2.TeachingAssistant
                    or CitizenOccupationV2.SchoolAssistant => (byte)(look == 0 ? 21 : 33),
                CitizenOccupationV2.Clinician => (byte)(look == 0 ? 9 : 26),
                CitizenOccupationV2.CareAssistant or CitizenOccupationV2.MedicalTechnician => (byte)(look == 0 ? 22 : 34),
                CitizenOccupationV2.Driver => (byte)(look == 0 ? 23 : 35),
                CitizenOccupationV2.LogisticsAssistant => (byte)(look == 0 ? 14 : 31),
                CitizenOccupationV2.ConstructionWorker or CitizenOccupationV2.ConstructionTechnician => (byte)(look == 0 ? 8 : 25),
                CitizenOccupationV2.UtilityTechnician => (byte)(look == 0 ? 24 : 36),
                CitizenOccupationV2.SalesAssistant or CitizenOccupationV2.SalesSpecialist => (byte)(look == 0 ? 13 : 30),
                CitizenOccupationV2.StoreManager or CitizenOccupationV2.OfficeAssistant => (byte)(look == 0 ? 6 : 37),
                CitizenOccupationV2.SoftwareDeveloper or CitizenOccupationV2.ItTechnician => (byte)(look == 0 ? 7 : 38),
                CitizenOccupationV2.IndustrialEngineer or CitizenOccupationV2.CivilEngineer
                    or CitizenOccupationV2.ConstructionEngineer => (byte)(look == 0 ? 15 : 32),
                CitizenOccupationV2.None when resident.AppearanceKey % 8u == 0 => 2,
                _ => (byte)(16 + look)
            };
        }
    }
}
