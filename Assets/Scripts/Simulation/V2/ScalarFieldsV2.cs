using System;
using System.Collections.Generic;

namespace XCity.V2
{
    [Flags]
    public enum CoverageV2 : byte { None = 0, Education = 1, Health = 2, Police = 4, Fire = 8, Park = 16, Garbage = 32, Deathcare = 64 }

    public enum EducationTierV2 : byte
    {
        Preschool = 0,
        Primary = 1,
        HighSchool = 2,
        University = 3,
        MiddleSchool = 4
    }

    // Counts are projected from the registry, never serialized. A household can use several schools.
    internal struct SchoolDemandV2
    {
        private ushort _preschool, _primary, _middle, _high, _university;

        internal SchoolDemandV2(int[] ages)
        {
            _preschool = (ushort)ages[(int)ResidentAgeGroup.Age3To5];
            _primary = (ushort)ages[(int)ResidentAgeGroup.Age6To11];
            _middle = (ushort)ages[(int)ResidentAgeGroup.Age12To14];
            _high = (ushort)ages[(int)ResidentAgeGroup.Age15To17];
            _university = (ushort)ages[(int)ResidentAgeGroup.Age18To24];
        }

        internal int Mask => (_preschool > 0 ? 1 : 0) | (_primary > 0 ? 2 : 0) | (_high > 0 ? 4 : 0) |
            (_university > 0 ? 8 : 0) | (_middle > 0 ? 16 : 0);

        internal int Count(EducationTierV2 tier) => tier switch
        {
            EducationTierV2.Preschool => _preschool,
            EducationTierV2.Primary => _primary,
            EducationTierV2.MiddleSchool => _middle,
            EducationTierV2.HighSchool => _high,
            _ => _university
        };

        internal int Take(EducationTierV2 tier, int seats)
        {
            int taken = Math.Min(Count(tier), seats);
            switch (tier)
            {
                case EducationTierV2.Preschool: _preschool -= (ushort)taken; break;
                case EducationTierV2.Primary: _primary -= (ushort)taken; break;
                case EducationTierV2.MiddleSchool: _middle -= (ushort)taken; break;
                case EducationTierV2.HighSchool: _high -= (ushort)taken; break;
                case EducationTierV2.University: _university -= (ushort)taken; break;
            }
            return taken;
        }
    }

    public sealed class ServiceCoverageV2
    {
        public const int EducationTierCount = 5;

        private readonly List<EntityId> _sources = new List<EntityId>();
        private readonly List<EntityId> _hits = new List<EntityId>();
        private readonly SpatialHash2D _index = new SpatialHash2D(bucketSize: 128f);
        private readonly List<ServiceRoadDistanceV2> _routePool = new List<ServiceRoadDistanceV2>();
        private readonly Dictionary<EntityId, Station> _stations = new Dictionary<EntityId, Station>();
        private readonly List<ServiceTrip> _trips = new List<ServiceTrip>();

        private struct Station
        {
            internal ServiceRoadDistanceV2 Routes;
            internal int Capacity, Served;
            // The neighborhood bonus has its own reach. It must never reserve student seats.
            internal int SchoolBenefitLoad;
        }

        private struct ServiceTrip : IComparable<ServiceTrip>
        {
            internal EntityId Source, Target;
            internal float Distance;
            internal CoverageV2 Kind;
            internal int Load;

            public int CompareTo(ServiceTrip other)
            {
                int order = Distance.CompareTo(other.Distance);
                if (order != 0) return order;
                order = Target.CompareTo(other.Target);
                return order != 0 ? order : Source.CompareTo(other.Source);
            }
        }

        // Only geometry and ordering survive a refresh. Recompute demand and capacity every tick.
        private struct Catchment
        {
            internal RoadAccessPoint Access;
            internal Vec2 Center;
            internal bool Park, Ruined, Active;
            internal int Children, Workers, Jobs, Waste;
        }

        private BuildingManagerV2 _owner;
        private Catchment[] _catchments = Array.Empty<Catchment>();
        private readonly List<ServiceTrip> _reachable = new List<ServiceTrip>();

        // Refilled for every source on each pass, before any target queries the index.
        private (CoverageV2 Kind, float Radius, int ParkRadius)[] _reach =
            Array.Empty<(CoverageV2, float, int)>();
        private SchoolDemandV2[] _remaining = Array.Empty<SchoolDemandV2>();
        private readonly int[] _educationSeats = new int[EducationTierCount];
        private readonly int[] _educationEnrolled = new int[EducationTierCount];
        private int _version = -1, _fundingVersion = -1, _roadVersion = -1;

        public int GarbageProduced { get; private set; }
        public int GarbageCollected { get; private set; }

        public int GetEducationSeats(EducationTierV2 tier)
        {
            int idx = (int)tier;
            return (uint)idx < EducationTierCount ? _educationSeats[idx] : 0;
        }

        public int GetEducationEnrolled(EducationTierV2 tier)
        {
            int idx = (int)tier;
            return (uint)idx < EducationTierCount ? _educationEnrolled[idx] : 0;
        }

        public int TotalEducationSeats =>
            _educationSeats[0] + _educationSeats[1] + _educationSeats[2] + _educationSeats[3] + _educationSeats[4];

        public int TotalEducationEnrolled =>
            _educationEnrolled[0] + _educationEnrolled[1] + _educationEnrolled[2] + _educationEnrolled[3] + _educationEnrolled[4];

        internal static (CoverageV2 Kind, float Radius) Source(BuildingEntity b)
        {
            if (b.Collapsed) return default;
            if (b.ExtensionKind == BuildingExtensionKind.CommunityAmenityWing)
                return (CoverageV2.Education | CoverageV2.Health, 600);
            if (SchoolCatalog.TryGet(b.Model, out var school))
                return b.ParentBuildingId.IsValid ? (CoverageV2.None, 0f) : (CoverageV2.Education, school.Radius);
            if (b.Model is BuildingModel.HistoryMuseum or BuildingModel.CityMuseum)
                return (CoverageV2.Park | CoverageV2.Education, ParkRadius(b.Model));
            if (ParkRadius(b.Model) > 0) return (CoverageV2.Park, ParkRadius(b.Model));
            if (GarbageCatalog.IsFacility(b.Model)) return (CoverageV2.Garbage, GarbageCatalog.Get(b.Model).RadiusMeters);
            if (b.Model == BuildingModel.EmergencyShelter) return (CoverageV2.None, CityDisasterSystemV2.ShelterProtectionRadius);
            var service = ServiceCatalog.Get(b.Model);
            var coverage = service.Coverage == ServiceCoverage.Deathcare ? CoverageV2.Deathcare : (CoverageV2)service.Coverage;
            return (coverage, service.Radius);
        }

        private static int ParkRadius(BuildingModel model) => model switch
        {
            BuildingModel.VnMegaUrban => 800,
            BuildingModel.CityMuseum => 700,
            _ when BuildingRules.IsUniqueLandmark(model) => 650,
            _ => ParkCatalog.Get(model).Radius
        };

        public int ServedBy(EntityId id) => _stations.TryGetValue(id, out var station) ? station.Served : 0;

        internal static CoverageV2 PlacementForecastKind(BuildingModel model)
        {
            if (SchoolCatalog.TryGet(model, out _)) return CoverageV2.Education;
            var kind = ServiceCatalog.Get(model).Coverage;
            return kind is ServiceCoverage.Health or ServiceCoverage.Police or ServiceCoverage.Fire
                ? (CoverageV2)kind : CoverageV2.None;
        }

        private PlacementForecast _placementForecast;

        internal static int ForecastAdditionalResidents(CityEconomyV2 city, BuildingEntity candidate)
        {
            var kind = PlacementForecastKind(candidate.Model);
            // A site without road access cannot serve existing homes.
            if (kind == CoverageV2.None || !candidate.Access.IsValid) return 0;
            var forecast = city.Services._placementForecast ??= new PlacementForecast(city);
            return forecast.Compare(city, candidate, kind);
        }

        private sealed class PlacementForecast
        {
            private struct Target
            {
                internal CoverageV2 Coverage;
                internal byte Education;
                internal SchoolDemandV2 Remaining;
            }

            private struct ForecastStation
            {
                internal int Before, After;
            }

            private struct Provider
            {
                internal EntityId Id;
                internal RoadAccessPoint Access;
                internal int Network;
                internal float Radius;
                internal CoverageV2 Kind;
                internal bool PoweredBefore, PoweredAfter, Affected;
            }

            private readonly UtilitiesV2.PowerForecast _power;
            private readonly List<Provider> _providers = new List<Provider>();
            private readonly List<int> _affected = new List<int>();
            private readonly List<ServiceTrip> _trips = new List<ServiceTrip>();
            private readonly List<ServiceRoadDistanceV2> _routes = new List<ServiceRoadDistanceV2>();
            private ForecastStation[] _stations = Array.Empty<ForecastStation>();
            private Target[] _before = Array.Empty<Target>(), _after = Array.Empty<Target>();
            private int _routeCount;

            internal PlacementForecast(CityEconomyV2 city) => _power = new UtilitiesV2.PowerForecast(city);

            internal int Compare(CityEconomyV2 city, BuildingEntity candidate, CoverageV2 kind)
            {
                var buildings = city.Buildings;
                candidate.Id = buildings.NextBuildingId;
                BuildingManagerV2.RefreshDistrict(ref candidate, buildings.Districts);
                if (!_power.Compare(city, ref candidate, out bool candidatePowered)) return 0;

                var ids = _power.Ids;
                _providers.Clear();
                _affected.Clear();
                for (int i = 0; i < ids.Count; i++)
                {
                    var (before, after) = _power.Powered(i);
                    if (!before && !after) continue;
                    ref var source = ref buildings.GetSimulationRef(ids[i]);
                    AddProvider(in source, _power.Access(i), _power.RoadNetwork(i), before, after);
                }
                if (candidatePowered)
                    AddProvider(in candidate, candidate.Access, candidate.NetworkId, false, true);
                if (_affected.Count == 0) return 0;

                // Capacity can pass from depot to depot when their routes share targets.
                // A pair can only share a target when its gate lies inside both radii.
                for (int i = 0; i < _affected.Count && _affected.Count < _providers.Count; i++)
                {
                    var affected = _providers[_affected[i]];
                    var origin = ServiceRoadDistanceV2.Gate(in affected.Access);
                    for (int j = 0; j < _providers.Count; j++)
                    {
                        var other = _providers[j];
                        if (other.Affected || other.Network != affected.Network) continue;
                        float reach = affected.Radius + other.Radius + Geometry2D.Tolerance;
                        if (Vec2.DistanceSq(origin, ServiceRoadDistanceV2.Gate(in other.Access)) > reach * reach)
                            continue;
                        other.Affected = true;
                        _providers[j] = other;
                        _affected.Add(j);
                    }
                }

                int length = Math.Max(ids.Count == 0 ? 0 : ids[ids.Count - 1].Index, candidate.Id.Index) + 1;
                if (_stations.Length < length)
                {
                    Array.Resize(ref _stations, length);
                    Array.Resize(ref _before, length);
                    Array.Resize(ref _after, length);
                }
                Array.Clear(_before, 0, length);
                Array.Clear(_after, 0, length);
                _trips.Clear();
                _routeCount = 0;
                if (kind == CoverageV2.Education)
                    foreach (var id in ids)
                        _before[id.Index].Remaining = _after[id.Index].Remaining = buildings.GetSimulationRef(id).Pupils;
                foreach (int index in _affected)
                {
                    var provider = _providers[index];
                    ref readonly var source = ref (provider.Id == candidate.Id
                        ? ref candidate : ref buildings.GetSimulationRef(provider.Id));
                    AddTrips(buildings, in source, in provider, kind);
                }

                _trips.Sort();
                int change = 0;
                for (int i = 0; i < ids.Count; i++)
                {
                    var id = ids[i];
                    bool before = (_before[id.Index].Coverage & kind) != 0;
                    bool after = (_after[id.Index].Coverage & kind) != 0;
                    if (before != after && kind != CoverageV2.Education)
                        change += (after ? 1 : -1) * buildings.GetSimulationRef(id).ResidentCount;
                }
                foreach (var trip in _trips)
                {
                    ref var target = ref buildings.GetSimulationRef(trip.Target);
                    ref var from = ref _stations[trip.Source.Index];
                    var model = trip.Source == candidate.Id ? candidate.Model : buildings.GetSimulationRef(trip.Source).Model;
                    bool school = SchoolCatalog.TryGet(model, out var spec);
                    ref var before = ref _before[trip.Target.Index];
                    ref var after = ref _after[trip.Target.Index];
                    if (kind == CoverageV2.Education && target.HasPupilProfile)
                    {
                        if (!school) continue;
                        if (from.Before > 0)
                        {
                            int used = before.Remaining.Take(spec.Tier, from.Before);
                            from.Before -= used;
                            change -= used;
                        }
                        if (from.After > 0)
                        {
                            int used = after.Remaining.Take(spec.Tier, from.After);
                            from.After -= used;
                            change += used;
                        }
                        continue;
                    }
                    if (from.Before >= trip.Load)
                        change -= Apply(ref before, ref from.Before, in trip, in target, school, spec.Tier);
                    if (from.After >= trip.Load)
                        change += Apply(ref after, ref from.After, in trip, in target, school, spec.Tier);
                }
                return change;

                void AddProvider(in BuildingEntity source, RoadAccessPoint access, int network, bool before, bool after)
                {
                    if (network == 0 || !access.IsValid || source.Level == 0 || buildings.IsRuined(in source)) return;
                    float radius = EffectiveRadius(buildings, in source, out var coverage);
                    coverage &= ~CoverageV2.Park;
                    if ((coverage & kind) == 0) return;
                    if (before != after) _affected.Add(_providers.Count);
                    _providers.Add(new Provider
                    {
                        Id = source.Id, Access = access, Network = network, Radius = radius, Kind = coverage,
                        PoweredBefore = before, PoweredAfter = after, Affected = before != after
                    });
                }

                int Apply(ref Target state, ref int available, in ServiceTrip trip, in BuildingEntity target,
                    bool school, EducationTierV2 tier)
                {
                    bool covered = (state.Coverage & kind) != 0;
                    if (!AcceptsTrip(in trip, in target, state.Coverage, state.Education, school, tier, out bool enrollment))
                        return 0;
                    available -= trip.Load;
                    state.Coverage |= trip.Kind;
                    if (enrollment) state.Education |= (byte)(1 << (int)tier);
                    return !covered && target.Type == CellType.Residential ? target.ResidentCount : 0;
                }
            }

            private void AddTrips(BuildingManagerV2 buildings, in BuildingEntity source, in Provider provider,
                CoverageV2 requested)
            {
                float radius = provider.Radius;
                var kind = provider.Kind;
                var access = provider.Access;
                int capacity = Capacity(buildings, in source, kind);
                _stations[source.Id.Index] = new ForecastStation
                {
                    Before = provider.PoweredBefore ? capacity : -1,
                    After = provider.PoweredAfter ? capacity : -1
                };
                if (_routeCount == _routes.Count) _routes.Add(new ServiceRoadDistanceV2());
                var routes = _routes[_routeCount++];
                bool school = SchoolCatalog.TryGet(source.Model, out var spec);
                bool civic = ServiceCatalog.CivicTier(source.Model) != 0;
                var center = ServiceRoadDistanceV2.Gate(in access);
                float radiusSquared = radius * radius;
                var ids = _power.Ids;
                for (int i = 0; i < ids.Count; i++)
                {
                    if (_power.RoadNetwork(i) != provider.Network) continue;
                    ref var target = ref buildings.GetSimulationRef(ids[i]);
                    bool home = target.Type == CellType.Residential;
                    bool jobsSite = target.Type is CellType.Commercial or CellType.Industrial;
                    // Only civic police/fire trips can spend capacity on non-residential targets.
                    if (!home && (!civic || requested == CoverageV2.Health ||
                        !jobsSite && !(target.Type == CellType.PowerPlant && requested == CoverageV2.Fire))) continue;
                    var gate = _power.Access(i);
                    if (!gate.IsValid || Vec2.DistanceSq(center,
                        ServiceRoadDistanceV2.Gate(in gate)) > radiusSquared || buildings.IsRuined(in target)) continue;
                    var ages = home ? target.ResidentAges(healthcare: false) : default;
                    int jobs = civic && !home ? ServiceCatalog.Jobs(UtilitiesV2.Facts(target)) : 0;
                    int load = ServiceLoad(in target, kind, school, spec.Tier, civic, home, jobsSite,
                        ages.Children, ages.Workers, jobs, 0);
                    if (load < 0 || load > capacity && !(school && target.HasPupilProfile)) continue;
                    float distance = routes.GateDistance(buildings.Roads, in access, in gate, radius);
                    if (!float.IsFinite(distance)) continue;
                    if (load == 0 && !school)
                    {
                        if (provider.PoweredBefore) _before[target.Id.Index].Coverage |= kind;
                        if (provider.PoweredAfter) _after[target.Id.Index].Coverage |= kind;
                        continue;
                    }
                    _trips.Add(new ServiceTrip { Source = source.Id, Target = target.Id, Kind = kind,
                        Distance = distance, Load = load });
                }
            }
        }

        internal static int Capacity(BuildingManagerV2 buildings, in BuildingEntity source, CoverageV2 kind)
        {
            if (kind == CoverageV2.Garbage)
            {
                int raw = UtilityCatalog.Capacity(UtilitiesV2.Facts(source)) *
                    buildings.CapacityPercent(source.Id, BuildingExtensionKind.ProcessingHall) / 100;
                return (raw * GarbageEfficiencyPercent(buildings) + 50) / 100;
            }
            if (kind == CoverageV2.Education && SchoolCatalog.TryGet(source.Model, out var school))
            {
                int seats = school.Seats + buildings.CountExtensions(source.Id, BuildingExtensionKind.SchoolWing) *
                    BuildingRules.SchoolWing(source.Model).Seats;
                return (seats * buildings.ServiceEfficiencyPercent(BudgetService.Education) + 50) / 100;
            }
            int tier = ServiceCatalog.CivicTier(source.Model);
            if (tier == 0) return 0;
            bool health = kind == CoverageV2.Health;
            int garages = buildings.CountExtensions(source.Id, BuildingExtensionKind.Garage);
            int rawCapacity = tier switch
            {
                1 => (health ? 500 : 600) * (source.RoofUpgraded ? 3 : 2) / 2,
                2 => health ? 2500 + garages * 750 : 3000 + garages * 900,
                _ => health ? 7500 + garages * 2000 : 9000 + garages * 2500
            };
            return (int)MathF.Round(rawCapacity * RadiusScale(buildings, kind));
        }

        internal static float EffectiveRadius(BuildingManagerV2 buildings, in BuildingEntity source, out CoverageV2 kind)
        {
            var (k, radius) = Source(source);
            kind = k;
            if (buildings == null || k == CoverageV2.None || k == CoverageV2.Park) return radius;
            float scale = RadiusScale(buildings, k);
            return scale == 1f ? radius : radius * scale;
        }

        private static float RadiusScale(BuildingManagerV2 buildings, CoverageV2 kind)
        {
            if (kind == (CoverageV2.Education | CoverageV2.Health))
            {
                int edu = buildings.ServiceEfficiencyPercent(BudgetService.Education);
                float health = HealthcareCoveragePercent(buildings);
                return edu == 100 && health == 100 ? 1f : (edu + health) * 0.005f;
            }
            if ((kind & CoverageV2.Education) != 0) return buildings.ServiceEfficiency(BudgetService.Education);
            if ((kind & CoverageV2.Health) != 0) return HealthcareCoveragePercent(buildings) * .01f;
            if ((kind & CoverageV2.Deathcare) != 0) return buildings.ServiceEfficiency(BudgetService.Health);
            if ((kind & CoverageV2.Police) != 0) return buildings.ServiceEfficiency(BudgetService.Police);
            if ((kind & CoverageV2.Fire) != 0) return buildings.ServiceEfficiency(BudgetService.Fire);
            if ((kind & CoverageV2.Garbage) != 0) return GarbageEfficiencyPercent(buildings) * .01f;
            return 1f;
        }

        // Match the half-point gain per funding point above 100% on the low side too.
        // Radius and patient capacity share this scale; service upkeep uses the actual grant.
        private static float HealthcareCoveragePercent(BuildingManagerV2 buildings)
        {
            int efficiency = buildings.ServiceEfficiencyPercent(BudgetService.Health);
            return efficiency < 100 ? (100 + efficiency) * .5f : efficiency;
        }

        // A depleted city still has the same minimum service funding as the budget controls.
        private static int GarbageEfficiencyPercent(BuildingManagerV2 buildings) =>
            Math.Max(CityEconomyV2.FundingEfficiencyPercent(CityEconomyV2.MinFunding),
                buildings.ServiceEfficiencyPercent(BudgetService.Garbage));

        internal static bool NeedsGarbageService(in BuildingEntity building) =>
            !building.Collapsed && !GarbageCatalog.IsFacility(building.Model) && !ParkCatalog.IsPark(building.Model) &&
            building.Type != CellType.FarmField;

        internal static bool HasGarbageService(in BuildingEntity building) =>
            !NeedsGarbageService(building) || (building.Coverage & CoverageV2.Garbage) != 0;

        internal static bool CanOperateGarbageFacility(in BuildingEntity building) =>
            GarbageCatalog.IsFacility(building.Model) && building.Level != 0 && building.Access.IsValid &&
            !building.ParentBuildingId.IsValid && (!GarbageCatalog.NeedsPower(building.Model) || building.Powered);

        public void Refresh(BuildingManagerV2 buildings, DistrictManagerV2 districts = null,
            CityPolicy globalPolicies = CityPolicy.None, int unlockPopulation = int.MaxValue)
        {
            buildings.CopyIds(_sources);
            bool rebuild = _owner != buildings || _version != buildings.Version ||
                _fundingVersion != buildings.FundingVersion || _roadVersion != buildings.Roads.Version;
            if (rebuild)
            {
                _owner = buildings;
                _index.Clear();
                foreach (var id in _sources)
                {
                    ref var source = ref buildings.GetSimulationRef(id);
                    if (buildings.IsRuined(in source)) continue;
                    float radius = EffectiveRadius(buildings, in source, out var kind);
                    if (kind == CoverageV2.None) continue;
                    var center = source.Footprint.Center;
                    var gate = source.Access.IsValid ? Gate(in source) : center;
                    var extents = new Vec2(radius, radius);
                    var bounds = Bounds2D.FromCenterExtents(gate, extents);
                    if ((kind & CoverageV2.Park) != 0)
                    {
                        extents = new Vec2(ParkRadius(source.Model), ParkRadius(source.Model));
                        bounds = bounds.Encapsulate(center - extents).Encapsulate(center + extents);
                    }
                    _index.Insert(id, bounds);
                }
                _version = buildings.Version;
                _fundingVersion = buildings.FundingVersion;
                _roadVersion = buildings.Roads.Version;
            }

            GarbageProduced = GarbageCollected = 0;
            _stations.Clear();
            _trips.Clear();
            Array.Clear(_educationSeats, 0, EducationTierCount);
            Array.Clear(_educationEnrolled, 0, EducationTierCount);
            foreach (var id in _sources)
            {
                ref var source = ref buildings.GetSimulationRef(id);
                float radius = EffectiveRadius(buildings, in source, out var kind);
                if (_reach.Length <= id.Index) Array.Resize(ref _reach, Math.Max(id.Index + 1, _reach.Length * 2));
                if (_catchments.Length <= id.Index) Array.Resize(ref _catchments, _reach.Length);
                ref var area = ref _catchments[id.Index];
                var center = source.Footprint.Center;
                bool ruined = buildings.IsRuined(in source);
                int parkRadius = (kind & CoverageV2.Park) != 0 ? ParkRadius(source.Model) : 0;
                var prior = _reach[id.Index];
                rebuild |= prior.Kind != kind || prior.Radius != radius || prior.ParkRadius != parkRadius ||
                    area.Ruined != ruined || !area.Access.Equals(source.Access) ||
                    area.Center.X != center.X || area.Center.Z != center.Z;
                area.Access = source.Access;
                area.Center = center;
                area.Ruined = ruined;
                _reach[id.Index] = (kind, radius, parkRadius);
                kind &= ~CoverageV2.Park;
                bool ready = kind != CoverageV2.None && source.Level != 0 && source.Access.IsValid &&
                    (kind == CoverageV2.Garbage ? CanOperateGarbageFacility(in source) : source.Powered);
                bool active = ready && (kind == CoverageV2.Garbage || source.NetworkId != 0);
                rebuild |= area.Active != active;
                area.Active = active;
                if (!ready) continue;
                int cap = Capacity(buildings, in source, kind);
                if (kind == CoverageV2.Education && SchoolCatalog.TryGet(source.Model, out var school))
                    _educationSeats[(int)school.Tier] += cap;
                if (!active) continue;
                int routeIndex = _stations.Count;
                if (routeIndex == _routePool.Count) _routePool.Add(new ServiceRoadDistanceV2());
                _stations.Add(id, new Station { Capacity = cap, Routes = _routePool[routeIndex] });
            }

            if (rebuild) _reachable.Clear();
            foreach (var id in _sources)
            {
                ref var target = ref buildings.GetSimulationRef(id);
                ref var area = ref _catchments[id.Index];
                if (rebuild) area.Park = false;
                target.Coverage = area.Park ? CoverageV2.Park : CoverageV2.None;
                target.EducationTierMask = 0;
                if (_remaining.Length <= id.Index) Array.Resize(ref _remaining, Math.Max(id.Index + 1, _remaining.Length * 2));
                _remaining[id.Index] = target.Pupils;
                target.SchoolHappinessBonus = target.HealthcareTier = 0;
                if (area.Ruined) continue;
                bool home = target.Type == CellType.Residential;
                var ages = home ? target.ResidentAges(healthcare: false) : default;
                int jobs = ServiceCatalog.Jobs(UtilitiesV2.Facts(target));
                bool needsGarbage = NeedsGarbageService(in target);
                int waste = needsGarbage ? (home ? (target.ResidentCount + 3) / 4 : (jobs + 2) / 3) : 0;
                var policy = globalPolicies | (CityPolicy)(districts?.PolicyFlagsAt(target.DistrictId) ?? 0);
                if ((policy & CityPolicy.Recycling) != 0) waste = (waste * 80 + 50) / 100;
                GarbageProduced += waste;
                area.Children = ages.Children;
                area.Workers = ages.Workers;
                area.Jobs = jobs;
                area.Waste = waste;
                if (!rebuild) continue;

                var center = target.Footprint.Center;
                var gate = target.Access.IsValid ? Gate(in target) : center;
                _index.QueryBounds(new Bounds2D(center.X, center.Z, center.X, center.Z).Encapsulate(gate), _hits);
                foreach (var sourceId in _hits)
                {
                    ref var source = ref buildings.GetSimulationRef(sourceId);
                    var (kind, radius, parkRadius) = _reach[sourceId.Index];
                    if ((kind & CoverageV2.Park) != 0)
                    {
                        if (Vec2.DistanceSq(source.Footprint.Center, center) <= parkRadius * parkRadius)
                        {
                            target.Coverage |= CoverageV2.Park;
                            area.Park = true;
                        }
                        kind &= ~CoverageV2.Park;
                    }
                    if (kind == CoverageV2.None || !_stations.TryGetValue(sourceId, out var station)) continue;
                    float distance = station.Routes.GateDistance(buildings.Roads, source.Access, target.Access, radius);
                    if (float.IsFinite(distance))
                        _reachable.Add(new ServiceTrip { Source = sourceId, Target = id, Distance = distance, Kind = kind });
                }
            }

            if (rebuild) _reachable.Sort();
            foreach (var pair in _reachable)
            {
                ref var source = ref buildings.GetSimulationRef(pair.Source);
                ref var target = ref buildings.GetSimulationRef(pair.Target);
                if (pair.Kind == CoverageV2.Garbage ? !NeedsGarbageService(in target) : source.NetworkId != target.NetworkId)
                    continue;
                ref var area = ref _catchments[pair.Target.Index];
                bool school = SchoolCatalog.TryGet(source.Model, out var spec);
                int load = ServiceLoad(in target, pair.Kind, school, spec.Tier, ServiceCatalog.CivicTier(source.Model) != 0,
                    target.Type == CellType.Residential, target.Type is CellType.Commercial or CellType.Industrial,
                    area.Children, area.Workers, area.Jobs, area.Waste);
                if (load < 0 || load > _stations[pair.Source].Capacity && !(school && target.HasPupilProfile)) continue;
                if (load == 0 && !school) target.Coverage |= pair.Kind;
                else
                {
                    var request = pair;
                    request.Load = load;
                    _trips.Add(request);
                }
            }
            foreach (var trip in _trips)
            {
                ref var target = ref buildings.GetSimulationRef(trip.Target);
                ref var source = ref buildings.GetSimulationRef(trip.Source);
                bool school = SchoolCatalog.TryGet(source.Model, out var spec);
                int tier = (int)spec.Tier;
                if (school && target.HasPupilProfile && target.Type == CellType.Residential)
                {
                    var provider = _stations[trip.Source];
                    int available = provider.Capacity - provider.Served;
                    if (available <= 0) continue;
                    ref var remaining = ref _remaining[trip.Target.Index];
                    int used = remaining.Take(spec.Tier, available);
                    provider.Served += used;
                    _educationEnrolled[tier] += used;
                    // Seats follow age. Household benefits still follow the nearest eligible service
                    // and the next education milestone, even between cohorts.
                    var ages = target.ResidentAges(false);
                    int load = HouseholdSchoolLoad(target.EducationLevel, spec.Tier, ages.Children, ages.Workers);
                    if (load > 0 && load <= provider.Capacity - provider.SchoolBenefitLoad &&
                        ((target.Coverage & CoverageV2.Education) == 0 ||
                         WantsEducationTier(target.EducationLevel, target.EducationTierMask, tier)))
                    {
                        provider.SchoolBenefitLoad += load;
                        target.SchoolHappinessBonus = Math.Max(target.SchoolHappinessBonus, spec.HappinessBonus);
                        target.Coverage |= CoverageV2.Education;
                    }
                    // Several campuses can cover siblings even when none can serve the entire home alone.
                    if (used > 0 && used < trip.Load && remaining.Count(spec.Tier) == 0)
                        target.Coverage |= CoverageV2.Education;
                    _stations[trip.Source] = provider;
                    if (remaining.Count(spec.Tier) == 0) target.EducationTierMask |= (byte)(1 << tier);
                    continue;
                }
                if (!AcceptsTrip(in trip, in target, target.Coverage, target.EducationTierMask, school, spec.Tier,
                    out bool enrollment)) continue;
                var station = _stations[trip.Source];
                if (station.Capacity - station.Served < trip.Load) continue;
                station.Served += trip.Load;
                if (school) station.SchoolBenefitLoad += trip.Load;
                _stations[trip.Source] = station;
                if (trip.Kind == CoverageV2.Garbage) GarbageCollected += trip.Load;
                if (school)
                {
                    if (enrollment)
                    {
                        _educationEnrolled[tier] += trip.Load;
                        target.EducationTierMask |= (byte)(1 << tier);
                    }
                    if (target.Type == CellType.Residential && spec.HappinessBonus > target.SchoolHappinessBonus)
                        target.SchoolHappinessBonus = spec.HappinessBonus;
                }
                if (trip.Kind == CoverageV2.Health)
                    target.HealthcareTier = (byte)ServiceCatalog.CivicTier(source.Model);
                target.Coverage |= trip.Kind;
            }

            // Multiple schools may share a cohort. Only decide after the last seat is assigned,
            // so a museum or a partly served household cannot mask an unlocked shortage.
            foreach (var id in _sources)
            {
                ref var home = ref buildings.GetSimulationRef(id);
                if (!home.HasPupilProfile || !home.HasUnservedPupils(unlockPopulation)) continue;
                home.Coverage &= ~CoverageV2.Education;
                home.SchoolHappinessBonus = 0;
            }
        }

        private static int HouseholdSchoolLoad(byte level, EducationTierV2 tier, int children, int workers)
        {
            bool needsPrimaryAccess = tier == EducationTierV2.Primary && level > 0 && children > 0;
            if (!WantsEducationTier(level, 0, (int)tier) && !needsPrimaryAccess &&
                !(level >= 3 && tier is EducationTierV2.Primary or EducationTierV2.Preschool))
                return -1;
            return tier == EducationTierV2.University ? Math.Max(1, (workers + 1) / 2) : Math.Max(1, children);
        }

        private static int ServiceLoad(in BuildingEntity target, CoverageV2 kind, bool school,
            EducationTierV2 tier, bool civic, bool home, bool jobsSite, int children, int workers, int jobs, int waste)
        {
            if (kind == CoverageV2.Garbage) return waste;
            if (school && home && target.ResidentCount > 0)
            {
                if (target.HasPupilProfile) return target.Pupils.Count(tier);
                return HouseholdSchoolLoad(target.EducationLevel, tier, children, workers);
            }
            if (!civic) return 0;
            if (home) return Math.Max(1, (int)target.ResidentCount);
            return (jobsSite || target.Type == CellType.PowerPlant && kind == CoverageV2.Fire) && kind != CoverageV2.Health
                ? Math.Max(1, jobs / 2) : -1;
        }

        private static bool AcceptsTrip(in ServiceTrip trip, in BuildingEntity target, CoverageV2 coverage,
            byte education, bool school, EducationTierV2 tier, out bool enrollment)
        {
            enrollment = school && trip.Load > 0 && WantsEducationTier(target.EducationLevel, education, (int)tier);
            return (coverage & trip.Kind) != trip.Kind || enrollment;
        }

        private static bool WantsEducationTier(byte educationLevel, byte tierMask, int tier) => educationLevel switch
        {
            0 => (tier == (int)EducationTierV2.Preschool || tier == (int)EducationTierV2.Primary) && (tierMask & 0b11) == 0,
            1 => (tier == (int)EducationTierV2.MiddleSchool || tier == (int)EducationTierV2.HighSchool) && (tierMask & (1 << tier)) == 0,
            2 => tier == (int)EducationTierV2.University && (tierMask & (1 << (int)EducationTierV2.University)) == 0,
            _ => false
        };
        private static Vec2 Gate(in BuildingEntity source) => ServiceRoadDistanceV2.Gate(in source.Access);

    }

    internal sealed class ServiceRoadDistanceV2
    {
        private readonly Dictionary<EntityId, float> _distances = new Dictionary<EntityId, float>();
        private readonly List<EntityId> _frontier = new List<EntityId>(), _connected = new List<EntityId>();
        private RoadNetworkV2 _cachedNetwork;
        private int _cachedVersion;
        private EntityId _cachedEdge;
        private float _cachedDistance, _cachedRadius;

        internal static Vec2 Gate(in RoadAccessPoint access) => new Vec2(access.RoadPoint.X, access.RoadPoint.Z);

        internal bool WithinRoute(RoadNetworkV2 roads, in RoadAccessPoint source, in RoadAccessPoint target, float radius)
        {
            if (!roads.TryGetEdge(source.EdgeId, out var from) || !roads.TryGetEdge(target.EdgeId, out var to)) return false;
            if (from.Id == to.Id && Math.Abs(source.Distance - target.Distance) <= radius) return true;
            _cachedNetwork = null;
            return Search(roads, from, source.Distance, radius, to, target.Distance);
        }

        internal float GateDistance(RoadNetworkV2 roads, in RoadAccessPoint source, in RoadAccessPoint target, float radius)
        {
            if (!source.IsValid || !target.IsValid || Vec2.DistanceSq(Gate(in source), Gate(in target)) > radius * radius ||
                !roads.TryGetEdge(source.EdgeId, out var from) || !roads.TryGetEdge(target.EdgeId, out var to) ||
                from.Kind is RoadKind.Highway or RoadKind.HighwayRamp ||
                to.Kind is RoadKind.Highway or RoadKind.HighwayRamp) return float.PositiveInfinity;
            if (from.Id == to.Id)
            {
                float direct = Math.Abs(source.Distance - target.Distance);
                if (direct <= radius) return direct;
            }

            // Every customer of one depot shares the same bounded road search.
            if (_cachedNetwork != roads || _cachedVersion != roads.Version || _cachedEdge != from.Id ||
                _cachedDistance != source.Distance || _cachedRadius != radius)
            {
                Search(roads, from, source.Distance, radius);
                (_cachedNetwork, _cachedVersion, _cachedEdge, _cachedDistance, _cachedRadius) =
                    (roads, roads.Version, from.Id, source.Distance, radius);
            }
            float distance = _distances.TryGetValue(to.StartNode, out float start) ? start + target.Distance : float.PositiveInfinity;
            if (_distances.TryGetValue(to.EndNode, out float end)) distance = Math.Min(distance, end + to.Length - target.Distance);
            return distance <= radius ? distance : float.PositiveInfinity;
        }

        private bool Search(RoadNetworkV2 roads, in RoadEdge from, float sourceDistance, float radius,
            in RoadEdge to = default, float targetDistance = 0)
        {
            _distances.Clear();
            _frontier.Clear();
            Offer(from.StartNode, sourceDistance);
            Offer(from.EndNode, from.Length - sourceDistance);
            while (_frontier.Count > 0)
            {
                int best = 0;
                for (int i = 1; i < _frontier.Count; i++)
                    if (_distances[_frontier[i]] < _distances[_frontier[best]]) best = i;
                var node = _frontier[best];
                float distance = _distances[node];
                _frontier[best] = _frontier[_frontier.Count - 1];
                _frontier.RemoveAt(_frontier.Count - 1);
                if ((node == to.StartNode && distance + targetDistance <= radius) ||
                    (node == to.EndNode && distance + to.Length - targetDistance <= radius)) return true;
                roads.GetConnectedEdges(node, _connected);
                foreach (var id in _connected)
                {
                    roads.TryGetEdge(id, out var edge);
                    if (edge.Kind is RoadKind.Highway or RoadKind.HighwayRamp) continue;
                    Offer(edge.StartNode == node ? edge.EndNode : edge.StartNode, distance + edge.Length);
                }
            }
            return false;

            void Offer(EntityId id, float distance)
            {
                if (distance > radius) return;
                if (_distances.TryGetValue(id, out float old))
                {
                    if (old > distance) _distances[id] = distance;
                    return;
                }
                _distances.Add(id, distance);
                _frontier.Add(id);
            }
        }

    }

    public sealed class ScalarFieldsV2
    {
        public const float CellSize = 16;
        public int Resolution { get; }
        private readonly float[] _land, _air, _noise, _water, _fertility, _greenBelt;
        // Shore & fertility depend only on terrain, so they are rebuilt when heights or water change, not every tick.
        private readonly byte[] _shore;
        private int _shoreHeights = -1, _shoreWater = -1;
        private readonly List<EntityId> _ids = new List<EntityId>();
        private readonly List<(EntityId Id, bool Powered)> _treatmentPower = new List<(EntityId, bool)>();

        public ScalarFieldsV2(float worldSize = 2048f)
        {
            Resolution = Math.Max(2, (int)MathF.Ceiling(worldSize / CellSize));
            int count = checked(Resolution * Resolution);
            _land = new float[count];
            _air = new float[count];
            _greenBelt = new float[count];
            _noise = new float[count];
            _water = new float[count];
            _fertility = new float[count];
            _shore = new byte[count];
        }

        internal int PollutionVersion { get; private set; }

        public float SampleLandValue(Vec2 p) => Sample(_land, p);
        public float SampleAirPollution(Vec2 p) => Sample(_air, p);
        public float SampleNoisePollution(Vec2 p) => Sample(_noise, p);
        public float SampleWaterPollution(Vec2 p) => Sample(_water, p);
        public float SampleFertility(Vec2 p) => Sample(_fertility, p);
        public float FertilityAt(int x, int z) =>
            (uint)x < (uint)Resolution && (uint)z < (uint)Resolution ? _fertility[x * Resolution + z] : 0f;

        private float Sample(float[] field, Vec2 p)
        {
            float x = Math.Clamp(p.X / CellSize - .5f, 0, Resolution - 1);
            float z = Math.Clamp(p.Z / CellSize - .5f, 0, Resolution - 1);
            int i = Math.Min((int)x, Resolution - 2), j = Math.Min((int)z, Resolution - 2);
            int a = i * Resolution + j, b = a + Resolution;
            float u = x - i, v = z - j;
            return (field[a] * (1 - u) + field[b] * u) * (1 - v) + (field[a + 1] * (1 - u) + field[b + 1] * u) * v;
        }

        internal void RefreshPollution(RoadNetworkV2 roads, BuildingManagerV2 buildings, DistrictManagerV2 districts = null,
            bool festivalStageLive = false)
        {
            PollutionVersion++;
            _treatmentPower.Clear();
            Array.Clear(_air, 0, _air.Length);
            Array.Clear(_noise, 0, _noise.Length);
            Array.Clear(_water, 0, _water.Length);
            var terrain = buildings.Terrain;
            bool hasDistricts = districts != null && districts.HasDistricts;
            buildings.CopyIds(_ids);
            foreach (var id in _ids)
            {
                ref var b = ref buildings.GetSimulationRef(id);
                var p = b.Footprint.Center;
                bool industry = b.Type == CellType.Industrial;
                if (b.ParentBuildingId.IsValid || b.Level == 0 || b.Collapsed) continue;
                float indFactor = 1f;
                if (industry)
                {
                    int eco = buildings.CountExtensions(b.Id, BuildingExtensionKind.EcoTreatmentWing);
                    if (eco > 0) indFactor = MathF.Pow(0.6f, eco);
                    if (b.IsSmallIndustrialWorkshop)
                        indFactor *= b.Level >= 3 ? .5f * .65f : b.Level == 2 ? .5f * .85f : .5f;
                    else if (b.Level >= 3) indFactor *= 0.50f;
                    else if (b.Level == 2) indFactor *= 0.75f;
                    if (hasDistricts)
                    {
                        var spec = districts.SpecializationAt(b.DistrictId);
                        if (spec == DistrictSpecialization.HighTechIndustry)
                            indFactor *= b.Model is BuildingModel.VnElectronicsPlant or BuildingModel.VnIndustrialComplex ? 0.55f : 0.80f;
                        else if (spec == DistrictSpecialization.EcoUrban)
                            indFactor *= 0.70f;
                    }
                }
                if (industry) Add(_air, p, 64, 22f * indFactor);
                switch (b.Model)
                {
                    case BuildingModel.Landfill:
                        Add(_air, p, 120, 42);
                        if (NearWater(terrain, p)) Add(_water, p, 72, 32);
                        break;
                    case BuildingModel.Incinerator:
                        Add(_air, p, 110, 38);
                        Add(_noise, p, 56, 14);
                        break;
                    case BuildingModel.Crematorium:
                        Add(_air, p, 72, 18);
                        break;
                    case BuildingModel.CoalPlant:
                    case BuildingModel.DieselPlant:
                        Add(_air, p, 96, 42);
                        break;
                    case BuildingModel.GasPlant:
                        Add(_air, p, 64, 22);
                        break;
                }
                if (industry) Add(_noise, p, 48, 18f * indFactor);
                if (b.Model == BuildingModel.RegionalAirport) Add(_noise, p, 96, 20f);
                if (b.Model == BuildingModel.FestivalStage && festivalStageLive && !b.Abandoned)
                    Add(_noise, p, ParkCatalog.FestivalStageNoiseRadius, 16f);
                if (b.Model is BuildingModel.SewagePlant or BuildingModel.WastewaterWorks)
                {
                    _treatmentPower.Add((id, b.Powered));
                    if (!b.Powered) Add(_water, p, 72, 52);
                    else Add(_water, p, 48, 10);
                }
                if (industry && NearWater(terrain, p)) Add(_water, p, 48, 28f * indFactor);
            }
            Array.Fill(_greenBelt, 1f);
            foreach (var id in _ids)
            {
                ref var green = ref buildings.GetSimulationRef(id);
                if (green.Level == 0 || green.Abandoned || green.ParentBuildingId.IsValid) continue;
                if (green.Model is BuildingModel.SmallPark or BuildingModel.Plaza)
                    FilterPollution(green.Footprint.Center, 36, .80f);
                else if (green.Model is BuildingModel.LargePark or BuildingModel.BotanicalGarden)
                    FilterPollution(green.Footprint.Center, 64, .65f);
            }

            roads.CopyEdgeIds(_ids);
            foreach (var id in _ids)
            {
                roads.TryGetEdge(id, out var edge);
                bool highway = edge.Kind is RoadKind.Highway or RoadKind.HighwayRamp;
                if (edge.Elevation == RoadElevationMode.Tunnel || (!highway && (edge.Kind != RoadKind.Avenue || edge.TrafficLoad < .5f))) continue;
                int sections = Math.Max(1, (int)MathF.Ceiling(edge.Length / CellSize));
                for (int i = 0; i < sections; i++)
                {
                    edge.Curve.SampleAtDistance(edge.Length * (i + .5f) / sections, out var p, out _);
                    Add(_noise, new Vec2(p.X, p.Z), 40, (highway ? 12 : 5) + 6 * Math.Min(edge.TrafficLoad, 2));
                }
            }
            for (int i = 0; i < _greenBelt.Length; i++)
            {
                _air[i] *= _greenBelt[i];
                _noise[i] *= _greenBelt[i];
            }
        }

        internal bool TreatmentPowerChanged(BuildingManagerV2 buildings)
        {
            foreach (var source in _treatmentPower)
                if (buildings.GetSimulationRef(source.Id).Powered != source.Powered) return true;
            return false;
        }

        private void FilterPollution(Vec2 center, float radius, float factor)
        {
            int x0 = Math.Max(0, (int)MathF.Floor((center.X - radius) / CellSize));
            int x1 = Math.Min(Resolution - 1, (int)MathF.Floor((center.X + radius) / CellSize));
            int z0 = Math.Max(0, (int)MathF.Floor((center.Z - radius) / CellSize));
            int z1 = Math.Min(Resolution - 1, (int)MathF.Floor((center.Z + radius) / CellSize));
            for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
            {
                if (Vec2.DistanceSq(center, new Vec2((x + .5f) * CellSize, (z + .5f) * CellSize)) > radius * radius) continue;
                int index = x * Resolution + z;
                _greenBelt[index] = Math.Max(.55f, _greenBelt[index] * factor);
            }
        }

        internal void RefreshTerrainFields(ContinuousHeightmap terrain)
        {
            if (terrain == null || (_shoreHeights == terrain.Version && _shoreWater == terrain.WaterVersion)) return;
            _shoreHeights = terrain.Version;
            _shoreWater = terrain.WaterVersion;
            int n = terrain.VertexResolution;
            float invSpacing = 1f / terrain.VertexSpacing;
            for (int x = 0; x < Resolution; x++)
                for (int z = 0; z < Resolution; z++)
                {
                    var p = new Vec2((x + .5f) * CellSize, (z + .5f) * CellSize);
                    int cellIdx = x * Resolution + z;
                    bool inBounds = p.X <= terrain.WorldSize && p.Z <= terrain.WorldSize;
                    bool land = inBounds && terrain.IsLand(p.X, p.Z);
                    bool nearWater = land && NearWater(terrain, p);
                    _shore[cellIdx] = (byte)(nearWater ? 12 : 0);
                    _fertility[cellIdx] = land ? ComputeFertility(terrain, p, nearWater, n, invSpacing) : 0f;
                }
        }

        private static float ComputeFertility(ContinuousHeightmap terrain, Vec2 p, bool nearWater, int vertexRes, float invSpacing)
        {
            if (terrain.Resources != null) return terrain.FarmSuitabilityAt(p);
            float waterElev = terrain.SampleWaterElevation(p.X, p.Z);
            float elev = terrain.SampleHeight(p.X, p.Z) - waterElev;
            if (elev < 0f || elev > 16f) return 0f;
            float slope = terrain.SampleSlope(p.X, p.Z);
            if (slope >= 0.35f) return 0f;

            int vx = Math.Clamp((int)MathF.Round(p.X * invSpacing), 0, vertexRes - 1);
            int vz = Math.Clamp((int)MathF.Round(p.Z * invSpacing), 0, vertexRes - 1);
            float moisture = terrain.FloodplainMoisture(vx * vertexRes + vz);
            if (moisture < 0.85f && nearWater)
                moisture = 0.85f;
            else if (moisture < 0.5f && NearWaterRadius(terrain, p, 32f))
                moisture = 0.5f;
            if (moisture <= 0f) return 0f;

            float elevFactor = elev <= 8f ? 1f : Math.Clamp((16f - elev) / 8f, 0f, 1f);
            float slopeFactor = slope <= 0.12f ? 1f : Math.Clamp((0.35f - slope) / 0.23f, 0f, 1f);
            return Math.Clamp(moisture * elevFactor * slopeFactor, 0f, 1f);
        }

        internal void RefreshLand(BuildingManagerV2 buildings, TransitSystemV2 transit = null)
        {
            var terrain = buildings.Terrain;
            RefreshTerrainFields(terrain);
            for (int i = 0; i < _land.Length; i++)
                _land[i] = 45 + _shore[i] - _air[i] * .5f - _noise[i] * .4f - _water[i] * .25f;
            buildings.CopyIds(_ids);
            foreach (var id in _ids)
            {
                ref var b = ref buildings.GetSimulationRef(id);
                if (b.Collapsed)
                {
                    Add(_land, b.Footprint.Center, 40f, -9f);
                    continue;
                }
                if (buildings.IsRuined(in b)) continue;
                if (b.CrimeLossTicks > 0 || b.CrimeRisk >= CityIncidentsV2.MinorCrime)
                    Add(_land, b.Footprint.Center, b.CrimeLossTicks > 0 ? 60f : 30f,
                        b.CrimeLossTicks > 0 ? -15f : -(2f + (b.CrimeRisk - 25) * .1f));
                if (b.Abandoned)
                {
                    Add(_land, b.Footprint.Center, 48f, -18f);
                    continue;
                }
                var (kind, _) = ServiceCoverageV2.Source(b);
                bool park = (kind & CoverageV2.Park) != 0;
                if (park || b.Powered && kind != CoverageV2.None && kind != CoverageV2.Garbage)
                {
                    float radius = b.ExtensionKind == BuildingExtensionKind.CommunityAmenityWing
                        ? 120f : ServiceCatalog.LandValueRadius(b.Model);
                    int strength = park ? 18 : 8;
                    if (kind == CoverageV2.Education && SchoolCatalog.TryGet(b.Model, out var school))
                        strength += school.LandValueBonus;
                    if (radius > 0) Add(_land, b.Footprint.Center, radius, strength);
                }
                if ((b.UpgradeFlags & BuildingUpgradeFlags.EfficiencyOrGlow) != 0)
                    Add(_land, b.Footprint.Center, 36, 8);
                if (b.ExtensionKind is BuildingExtensionKind.ParkingTowerAnnex or BuildingExtensionKind.RetailAnnex)
                    Add(_land, b.Footprint.Center, 72, 10);
                else if (b.ExtensionKind is BuildingExtensionKind.FerryStagingLot or BuildingExtensionKind.MarinaPierWing)
                    Add(_land, b.Footprint.Center, 96, 14);
                if (b.Model == BuildingModel.MetroStation)
                    Add(_land, b.Footprint.Center, 96f, 16f);
                else if (b.Model == BuildingModel.LargeRailStation)
                    Add(_land, b.Footprint.Center, 112f, 16f);
                else if (b.Model == BuildingModel.RailStation)
                    Add(_land, b.Footprint.Center, 88f, 12f);
                else if (b.Model == BuildingModel.FerryTerminal)
                    Add(_land, b.Footprint.Center, 80f, 10f);
                else if (b.Model == BuildingModel.RegionalAirport)
                    Add(_land, b.Footprint.Center, 140f, 18f);
                if (BuildingRules.IsUniqueLandmark(b.Model))
                {
                    var spec = BuildingCatalog.Landmark(b.Model);
                    float boost = b.Powered ? spec.LandValueBoost : spec.LandValueBoost * 0.6f;
                    Add(_land, b.Footprint.Center, spec.LandValueRadius, boost);
                }
            }
            if (transit != null)
            {
                var stops = transit.Stops;
                var roads = buildings.Roads;
                for (int i = 0; i < stops.Count; i++)
                {
                    var stop = stops[i];
                    if (!roads.TryGetEdge(stop.EdgeId.Value, out var edge)) continue;
                    edge.Curve.SampleAtDistance(stop.Distance, out var pt, out _);
                    Add(_land, new Vec2(pt.X, pt.Z), 40f, 6f);
                }
            }
            for (int i = 0; i < _land.Length; i++) _land[i] = Math.Clamp(_land[i], 0, 100);
        }

        private static bool NearWater(ContinuousHeightmap terrain, Vec2 p) =>
            !terrain.IsLand(p.X + 16, p.Z) || !terrain.IsLand(p.X - 16, p.Z) ||
            !terrain.IsLand(p.X, p.Z + 16) || !terrain.IsLand(p.X, p.Z - 16);

        private static bool NearWaterRadius(ContinuousHeightmap terrain, Vec2 p, float r) =>
            !terrain.IsLand(p.X + r, p.Z) || !terrain.IsLand(p.X - r, p.Z) ||
            !terrain.IsLand(p.X, p.Z + r) || !terrain.IsLand(p.X, p.Z - r);

        private void Add(float[] field, Vec2 p, float radius, float strength)
        {
            int x0 = Math.Max(0, (int)MathF.Floor((p.X - radius) / CellSize));
            int z0 = Math.Max(0, (int)MathF.Floor((p.Z - radius) / CellSize));
            int x1 = Math.Min(Resolution - 1, (int)MathF.Floor((p.X + radius) / CellSize));
            int z1 = Math.Min(Resolution - 1, (int)MathF.Floor((p.Z + radius) / CellSize));
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    float distance = Vec2.Distance(p, new Vec2((x + .5f) * CellSize, (z + .5f) * CellSize));
                    if (distance < radius) field[x * Resolution + z] += strength * (1 - distance / radius);
                }
        }
    }
}
