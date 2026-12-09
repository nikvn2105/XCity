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
        University = 3
    }

    public sealed class ServiceCoverageV2
    {
        internal const float CivicServiceMetersPerRadiusUnit = 5.5f;
        public const int EducationTierCount = 4;

        private readonly List<EntityId> _sources = new List<EntityId>();
        private readonly List<EntityId> _hits = new List<EntityId>();
        private readonly SpatialHash2D _index = new SpatialHash2D();
        // A 1.6 km service area would otherwise occupy tens of thousands of 16 m buckets.
        private readonly SpatialHash2D _garbageIndex = new SpatialHash2D(bucketSize: 128f);
        private readonly List<EntityId> _garbageHits = new List<EntityId>();
        private readonly List<ServiceRoadDistanceV2> _garbageRoutes = new List<ServiceRoadDistanceV2>();
        private readonly Dictionary<EntityId, (int Remaining, ServiceRoadDistanceV2 Routes)> _garbageCapacity =
            new Dictionary<EntityId, (int, ServiceRoadDistanceV2)>();
        private readonly Dictionary<EntityId, int> _schoolSeats = new Dictionary<EntityId, int>();
        private readonly int[] _educationSeats = new int[EducationTierCount];
        private readonly int[] _educationEnrolled = new int[EducationTierCount];
        private readonly ServiceRoadDistanceV2 _roadDistance = new ServiceRoadDistanceV2();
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
            _educationSeats[0] + _educationSeats[1] + _educationSeats[2] + _educationSeats[3];

        public int TotalEducationEnrolled =>
            _educationEnrolled[0] + _educationEnrolled[1] + _educationEnrolled[2] + _educationEnrolled[3];

        internal static (CoverageV2 Kind, float Radius) Source(BuildingEntity b)
        {
            if (b.ExtensionKind == BuildingExtensionKind.CommunityAmenityWing)
                return (CoverageV2.Education | CoverageV2.Health, 120);
            if (SchoolCatalog.TryGet(b.Model, out var school))
                return b.ParentBuildingId.IsValid ? (CoverageV2.None, 0f) : (CoverageV2.Education, school.Radius);
            if (ParkCatalog.IsPark(b.Model)) return (CoverageV2.Park, 48);
            if (b.Model == BuildingModel.VnMegaUrban) return (CoverageV2.Park, 140);
            if (BuildingRules.IsUniqueLandmark(b.Model))
                return b.Model == BuildingModel.CityMuseum
                    ? (CoverageV2.Education | CoverageV2.Park, 130f)
                    : (CoverageV2.Park, 120f);
            if (GarbageCatalog.IsFacility(b.Model)) return (CoverageV2.Garbage, GarbageCatalog.Get(b.Model).RadiusMeters);
            var service = ServiceCatalog.Get(b.Model);
            var coverage = service.Coverage == ServiceCoverage.Deathcare ? CoverageV2.Deathcare : (CoverageV2)service.Coverage;
            return (coverage, service.Radius * CivicServiceMetersPerRadiusUnit);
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
                int health = buildings.ServiceEfficiencyPercent(BudgetService.Health);
                return edu == 100 && health == 100 ? 1f : (edu + health) * 0.005f;
            }
            if ((kind & CoverageV2.Education) != 0) return buildings.ServiceEfficiency(BudgetService.Education);
            if ((kind & (CoverageV2.Health | CoverageV2.Deathcare)) != 0) return buildings.ServiceEfficiency(BudgetService.Health);
            if ((kind & CoverageV2.Police) != 0) return buildings.ServiceEfficiency(BudgetService.Police);
            if ((kind & CoverageV2.Fire) != 0) return buildings.ServiceEfficiency(BudgetService.Fire);
            if ((kind & CoverageV2.Garbage) != 0) return GarbageEfficiencyPercent(buildings) * .01f;
            return 1f;
        }

        // A depleted city still has the same minimum service funding as the budget controls.
        private static int GarbageEfficiencyPercent(BuildingManagerV2 buildings) =>
            Math.Max(CityEconomyV2.FundingEfficiencyPercent(CityEconomyV2.MinFunding),
                buildings.ServiceEfficiencyPercent(BudgetService.Garbage));

        internal static bool NeedsGarbageService(in BuildingEntity building) =>
            !GarbageCatalog.IsFacility(building.Model) && !ParkCatalog.IsPark(building.Model) &&
            building.Type != CellType.FarmField;

        internal static bool HasGarbageService(in BuildingEntity building) =>
            !NeedsGarbageService(building) || (building.Coverage & CoverageV2.Garbage) != 0;

        internal static bool CanOperateGarbageFacility(in BuildingEntity building) =>
            GarbageCatalog.IsFacility(building.Model) && building.Level != 0 && building.Access.IsValid &&
            !building.ParentBuildingId.IsValid && (!GarbageCatalog.NeedsPower(building.Model) || building.Powered);

        public void Refresh(BuildingManagerV2 buildings, DistrictManagerV2 districts = null, CityPolicy globalPolicies = CityPolicy.None)
        {
            buildings.CopyIds(_sources);
            _sources.Sort();
            if (_version != buildings.Version || _fundingVersion != buildings.FundingVersion ||
                _roadVersion != buildings.Roads.Version)
            {
                _index.Clear();
                _garbageIndex.Clear();
                foreach (var id in _sources)
                {
                    ref var b = ref buildings.GetSimulationRef(id);
                    float radius = EffectiveRadius(buildings, in b, out var kind);
                    if (kind == CoverageV2.None) continue;
                    var p = CoverageOrigin(in b);
                    var index = kind == CoverageV2.Garbage ? _garbageIndex : _index;
                    index.Insert(id, Bounds2D.FromCenterExtents(p, new Vec2(radius, radius)));
                }
                _version = buildings.Version;
                _fundingVersion = buildings.FundingVersion;
                _roadVersion = buildings.Roads.Version;
            }
            GarbageProduced = GarbageCollected = 0;
            _garbageCapacity.Clear();
            _schoolSeats.Clear();
            Array.Clear(_educationSeats, 0, EducationTierCount);
            Array.Clear(_educationEnrolled, 0, EducationTierCount);
            int wasteEff = GarbageEfficiencyPercent(buildings);
            int eduEff = buildings.ServiceEfficiencyPercent(BudgetService.Education);
            foreach (var id in _sources)
            {
                ref var b = ref buildings.GetSimulationRef(id);
                if (CanOperateGarbageFacility(b))
                {
                    int cap = UtilityCatalog.Capacity(UtilitiesV2.Facts(b)) *
                        buildings.CapacityPercent(b.Id, BuildingExtensionKind.ProcessingHall) / 100;
                    if (wasteEff != 100 && cap > 0) cap = Math.Max(1, (cap * wasteEff + 50) / 100);
                    int routeIndex = _garbageCapacity.Count;
                    if (routeIndex == _garbageRoutes.Count) _garbageRoutes.Add(new ServiceRoadDistanceV2());
                    _garbageCapacity.Add(id, (cap, _garbageRoutes[routeIndex]));
                }
                if (!b.ParentBuildingId.IsValid && b.Powered && SchoolCatalog.TryGet(b.Model, out var school))
                {
                    int wings = buildings.CountExtensions(b.Id, BuildingExtensionKind.SchoolWing);
                    int rawSeats = school.Seats + wings * BuildingRules.SchoolWing(b.Model).Seats;
                    int cap = eduEff == 100 ? rawSeats : Math.Max(1, (rawSeats * eduEff + 50) / 100);
                    _schoolSeats[id] = cap;
                    _educationSeats[(int)school.Tier] += cap;
                }
            }
            foreach (var id in _sources)
            {
                ref var b = ref buildings.GetSimulationRef(id);
                var p = b.Footprint.Center;
                var gate = b.Access.IsValid ? Gate(in b) : p;
                _index.QueryBounds(new Bounds2D(p.X, p.Z, p.X, p.Z).Encapsulate(gate), _hits);
                bool needsGarbage = NeedsGarbageService(in b);
                if (needsGarbage && b.Access.IsValid)
                {
                    _garbageIndex.QueryRadius(gate, 0, _garbageHits);
                    _hits.AddRange(_garbageHits);
                }
                int units = needsGarbage ? (b.Type == CellType.Residential ? (b.ResidentCount + 3) / 4 :
                    (ServiceCatalog.Jobs(UtilitiesV2.Facts(b)) + 2) / 3) : 0;
                var effectivePolicy = globalPolicies | (CityPolicy)(districts?.PolicyFlagsAt(b.DistrictId) ?? 0);
                if ((effectivePolicy & CityPolicy.Recycling) != 0)
                    units = (units * 80 + 50) / 100;
                GarbageProduced += units;
                b.Coverage = CoverageV2.None;
                b.EducationTierMask = 0;
                b.SchoolHappinessBonus = 0;
                bool isOccupiedHome = b.Type == CellType.Residential && b.ResidentCount > 0;
                AgeGroups ages = isOccupiedHome ? HousingRules.DivideAges(b.Model, b.ResidentCount, false, b.AgeShift) : default;
                foreach (var sourceId in _hits)
                {
                    ref var s = ref buildings.GetSimulationRef(sourceId);
                    float radius = EffectiveRadius(buildings, in s, out var kind);
                    bool park = kind == CoverageV2.Park;
                    var spec = kind == CoverageV2.Education ? SchoolCatalog.Get(s.Model) : default;
                    bool school = spec.Rank != 0;
                    int eduTier = isOccupiedHome && school ? (int)spec.Tier : -1;
                    bool wantsEduSeat = eduTier >= 0 && WantsEducationTier(b.EducationLevel, b.EducationTierMask, eduTier);
                    byte happinessBonus = b.Type == CellType.Residential && school ? spec.HappinessBonus : (byte)0;
                    if ((b.Coverage & kind) == kind && !wantsEduSeat && happinessBonus <= b.SchoolHappinessBonus) continue;
                    if (kind == CoverageV2.Garbage)
                    {
                        if (!needsGarbage || !_garbageCapacity.TryGetValue(sourceId, out var depot) || depot.Remaining < units ||
                            !float.IsFinite(depot.Routes.GateDistance(buildings.Roads, s.Access, b.Access, radius)))
                            continue;
                        _garbageCapacity[sourceId] = (depot.Remaining - units, depot.Routes);
                        GarbageCollected += units;
                    }
                    else
                    {
                        Vec2 origin = school ? Gate(in s) : s.Footprint.Center;
                        Vec2 destination = school ? gate : p;
                        if ((!park && (!s.Powered || s.NetworkId == 0 || s.NetworkId != b.NetworkId)) ||
                            Vec2.DistanceSq(origin, destination) > radius * radius) continue;
                        if (!park)
                        {
                            // School trips start and finish at the gates. Other services include the walk from the road.
                            float roadRadius = school ? radius : radius - Vec2.Distance(p, gate) -
                                Vec2.Distance(s.Footprint.Center, Gate(in s));
                            if (!_roadDistance.WithinRoute(buildings.Roads, s.Access, b.Access, roadRadius)) continue;
                        }
                    }
                    if (happinessBonus > b.SchoolHappinessBonus) b.SchoolHappinessBonus = happinessBonus;
                    if (wantsEduSeat && _schoolSeats.TryGetValue(sourceId, out int remaining))
                    {
                        int seatsNeeded = eduTier == (int)EducationTierV2.University
                            ? Math.Max(1, (ages.Workers + 1) / 2)
                            : Math.Max(1, ages.Children);
                        if (remaining >= seatsNeeded)
                        {
                            _schoolSeats[sourceId] = remaining - seatsNeeded;
                            _educationEnrolled[eduTier] += seatsNeeded;
                            b.EducationTierMask |= (byte)(1 << eduTier);
                        }
                    }
                    b.Coverage |= kind;
                }
            }
        }

        private static bool WantsEducationTier(byte educationLevel, byte tierMask, int tier) => educationLevel switch
        {
            0 => (tier == (int)EducationTierV2.Preschool || tier == (int)EducationTierV2.Primary) && (tierMask & 0b11) == 0,
            1 => tier == (int)EducationTierV2.HighSchool && (tierMask & (1 << (int)EducationTierV2.HighSchool)) == 0,
            2 => tier == (int)EducationTierV2.University && (tierMask & (1 << (int)EducationTierV2.University)) == 0,
            _ => false
        };
        private static Vec2 Gate(in BuildingEntity source) => ServiceRoadDistanceV2.Gate(in source.Access);

        private static Vec2 CoverageOrigin(in BuildingEntity source) =>
            source.Access.IsValid && (SchoolCatalog.TryGet(source.Model, out _) || GarbageCatalog.IsFacility(source.Model))
                ? Gate(in source) : source.Footprint.Center;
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
                !roads.TryGetEdge(source.EdgeId, out var from) || !roads.TryGetEdge(target.EdgeId, out var to)) return float.PositiveInfinity;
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

        internal void RefreshPollution(RoadNetworkV2 roads, BuildingManagerV2 buildings, DistrictManagerV2 districts = null)
        {
            PollutionVersion++;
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
                if (b.ParentBuildingId.IsValid || b.Level == 0) continue;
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
                if (b.Model is BuildingModel.SewagePlant or BuildingModel.WastewaterWorks)
                {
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
                if (b.Abandoned)
                {
                    Add(_land, b.Footprint.Center, 48f, -18f);
                    continue;
                }
                var (kind, radius) = ServiceCoverageV2.Source(b);
                if (kind == CoverageV2.Park || (kind != CoverageV2.None && kind != CoverageV2.Garbage && b.Powered))
                {
                    int strength = kind == CoverageV2.Park ? 18 : 8;
                    if (kind == CoverageV2.Education && SchoolCatalog.TryGet(b.Model, out var school))
                        strength += school.LandValueBonus;
                    Add(_land, b.Footprint.Center, radius, strength);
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
