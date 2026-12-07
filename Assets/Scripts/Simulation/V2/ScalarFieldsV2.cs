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
        private readonly Dictionary<EntityId, int> _garbageCapacity = new Dictionary<EntityId, int>();
        private readonly Dictionary<EntityId, int> _schoolSeats = new Dictionary<EntityId, int>();
        private readonly int[] _educationSeats = new int[EducationTierCount];
        private readonly int[] _educationEnrolled = new int[EducationTierCount];
        private readonly Dictionary<EntityId, float> _distances = new Dictionary<EntityId, float>();
        private readonly List<EntityId> _frontier = new List<EntityId>(), _connected = new List<EntityId>();
        private int _version = -1, _fundingVersion = -1;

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
            if (ParkCatalog.IsPark(b.Model)) return (CoverageV2.Park, 48);
            if (b.Model == BuildingModel.VnMegaUrban) return (CoverageV2.Park, 140);
            if (GarbageCatalog.IsFacility(b.Model)) return (CoverageV2.Garbage, GarbageCatalog.Get(b.Model).Radius * 4);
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
            if ((kind & CoverageV2.Garbage) != 0) return buildings.ServiceEfficiency(BudgetService.Garbage);
            return 1f;
        }

        public void Refresh(BuildingManagerV2 buildings, DistrictManagerV2 districts = null)
        {
            buildings.CopyIds(_sources);
            _sources.Sort();
            if (_version != buildings.Version || _fundingVersion != buildings.FundingVersion)
            {
                _index.Clear();
                foreach (var id in _sources)
                {
                    ref var b = ref buildings.GetSimulationRef(id);
                    float radius = EffectiveRadius(buildings, in b, out var kind);
                    if (kind == CoverageV2.None) continue;
                    var p = b.Footprint.Center;
                    _index.Insert(id, Bounds2D.FromCenterExtents(p, new Vec2(radius, radius)));
                }
                _version = buildings.Version;
                _fundingVersion = buildings.FundingVersion;
            }
            GarbageProduced = GarbageCollected = 0;
            _garbageCapacity.Clear();
            _schoolSeats.Clear();
            Array.Clear(_educationSeats, 0, EducationTierCount);
            Array.Clear(_educationEnrolled, 0, EducationTierCount);
            int wasteEff = buildings.ServiceEfficiencyPercent(BudgetService.Garbage);
            int eduEff = buildings.ServiceEfficiencyPercent(BudgetService.Education);
            foreach (var id in _sources)
            {
                ref var b = ref buildings.GetSimulationRef(id);
                if (GarbageCatalog.IsFacility(b.Model) && b.Powered)
                {
                    int cap = UtilityCatalog.Capacity(UtilitiesV2.Facts(b));
                    if (wasteEff != 100 && cap > 0) cap = Math.Max(1, (cap * wasteEff + 50) / 100);
                    _garbageCapacity.Add(id, cap);
                }
                if (!b.ParentBuildingId.IsValid && b.Powered)
                {
                    int eduTier = BuildingCatalog.EducationTierOf(b.Model);
                    if (eduTier >= 0)
                    {
                        int rawSeats = BuildingCatalog.Get(b.Model).Seats;
                        int wings = buildings.CountExtensions(b.Id, BuildingExtensionKind.SchoolWing);
                        if (wings > 0) rawSeats += wings * BuildingRules.SchoolWing(b.Model).Seats;
                        if (rawSeats > 0)
                        {
                            int cap = eduEff == 100 ? rawSeats : Math.Max(1, (rawSeats * eduEff + 50) / 100);
                            _schoolSeats[id] = cap;
                            _educationSeats[eduTier] += cap;
                        }
                    }
                }
            }
            foreach (var id in _sources)
            {
                ref var b = ref buildings.GetSimulationRef(id);
                var p = b.Footprint.Center;
                _index.QueryBounds(new Bounds2D(p.X, p.Z, p.X, p.Z), _hits);
                int units = b.Type == CellType.Residential ? (b.ResidentCount + 3) / 4 :
                    (ServiceCatalog.Jobs(UtilitiesV2.Facts(b)) + 2) / 3;
                if (((CityPolicy)(districts?.PolicyFlagsAt(b.DistrictId) ?? 0) & CityPolicy.Recycling) != 0)
                    units = (units * 80 + 50) / 100;
                GarbageProduced += units;
                b.Coverage = CoverageV2.None;
                b.EducationTierMask = 0;
                bool isOccupiedHome = b.Type == CellType.Residential && b.ResidentCount > 0;
                AgeGroups ages = isOccupiedHome ? HousingRules.DivideAges(b.Model, b.ResidentCount, false, b.AgeShift) : default;
                foreach (var sourceId in _hits)
                {
                    ref var s = ref buildings.GetSimulationRef(sourceId);
                    float radius = EffectiveRadius(buildings, in s, out var kind);
                    bool park = kind == CoverageV2.Park;
                    int eduTier = isOccupiedHome && (kind & CoverageV2.Education) != 0 && !s.ParentBuildingId.IsValid
                        ? BuildingCatalog.EducationTierOf(s.Model) : -1;
                    bool wantsEduSeat = eduTier >= 0 && WantsEducationTier(b.EducationLevel, b.EducationTierMask, eduTier);
                    if ((b.Coverage & kind) == kind && !wantsEduSeat) continue;
                    if ((!park && (!s.Powered || s.NetworkId == 0 || s.NetworkId != b.NetworkId)) ||
                        Vec2.DistanceSq(s.Footprint.Center, p) > radius * radius ||
                        (!park && !WithinRoadDistance(buildings.Roads, s, b, radius))) continue;
                    if (kind == CoverageV2.Garbage)
                    {
                        if (_garbageCapacity[sourceId] < units) continue;
                        _garbageCapacity[sourceId] -= units;
                        GarbageCollected += units;
                    }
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
        private bool WithinRoadDistance(RoadNetworkV2 roads, BuildingEntity source, BuildingEntity target, float radius)
        {
            if (!roads.TryGetEdge(source.Access.EdgeId, out var from) || !roads.TryGetEdge(target.Access.EdgeId, out var to))
                return false;
            float curbWalk = Vec2.Distance(source.Footprint.Center, new Vec2(source.Access.RoadPoint.X, source.Access.RoadPoint.Z)) +
                Vec2.Distance(target.Footprint.Center, new Vec2(target.Access.RoadPoint.X, target.Access.RoadPoint.Z));
            radius -= curbWalk;
            if (from.Id == to.Id && Math.Abs(source.Access.Distance - target.Access.Distance) <= radius) return true;
            _distances.Clear();
            _frontier.Clear();
            Offer(from.StartNode, source.Access.Distance);
            Offer(from.EndNode, from.Length - source.Access.Distance);
            while (_frontier.Count > 0)
            {
                int best = 0;
                for (int i = 1; i < _frontier.Count; i++)
                    if (_distances[_frontier[i]] < _distances[_frontier[best]]) best = i;
                var node = _frontier[best];
                float distance = _distances[node];
                _frontier[best] = _frontier[_frontier.Count - 1];
                _frontier.RemoveAt(_frontier.Count - 1);
                if ((node == to.StartNode && distance + target.Access.Distance <= radius) ||
                    (node == to.EndNode && distance + to.Length - target.Access.Distance <= radius)) return true;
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
        private readonly float[] _land, _air, _noise, _water;
        // Shore bonus depends only on terrain, so it is rebuilt when heights or water change, not every tick.
        private readonly byte[] _shore;
        private int _shoreHeights = -1, _shoreWater = -1;
        private readonly List<EntityId> _ids = new List<EntityId>();

        public ScalarFieldsV2(float worldSize = 2048f)
        {
            Resolution = Math.Max(2, (int)MathF.Ceiling(worldSize / CellSize));
            int count = checked(Resolution * Resolution);
            _land = new float[count];
            _air = new float[count];
            _noise = new float[count];
            _water = new float[count];
            _shore = new byte[count];
        }

        internal int PollutionVersion { get; private set; }

        public float SampleLandValue(Vec2 p) => Sample(_land, p);
        public float SampleAirPollution(Vec2 p) => Sample(_air, p);
        public float SampleNoisePollution(Vec2 p) => Sample(_noise, p);
        public float SampleWaterPollution(Vec2 p) => Sample(_water, p);

        private float Sample(float[] field, Vec2 p)
        {
            float x = Math.Clamp(p.X / CellSize - .5f, 0, Resolution - 1);
            float z = Math.Clamp(p.Z / CellSize - .5f, 0, Resolution - 1);
            int i = Math.Min((int)x, Resolution - 2), j = Math.Min((int)z, Resolution - 2);
            int a = i * Resolution + j, b = a + Resolution;
            float u = x - i, v = z - j;
            return (field[a] * (1 - u) + field[b] * u) * (1 - v) + (field[a + 1] * (1 - u) + field[b + 1] * u) * v;
        }

        internal void RefreshPollution(RoadNetworkV2 roads, BuildingManagerV2 buildings)
        {
            PollutionVersion++;
            Array.Clear(_air, 0, _air.Length);
            Array.Clear(_noise, 0, _noise.Length);
            Array.Clear(_water, 0, _water.Length);
            var terrain = buildings.Terrain;
            buildings.CopyIds(_ids);
            foreach (var id in _ids)
            {
                ref var b = ref buildings.GetSimulationRef(id);
                var p = b.Footprint.Center;
                bool industry = b.Type == CellType.Industrial;
                bool fossil = b.Type == CellType.PowerPlant && b.Model != BuildingModel.WindPlant && b.Model != BuildingModel.FusionPlant;
                float indFactor = 1f;
                if (industry)
                {
                    int eco = buildings.CountExtensions(b.Id, BuildingExtensionKind.EcoTreatmentWing);
                    if (eco > 0) indFactor = MathF.Pow(0.6f, eco);
                    if (b.Level >= 3) indFactor *= 0.50f;
                    else if (b.Level == 2) indFactor *= 0.75f;
                }
                if (industry || fossil) Add(_air, p, 64, fossil ? 36 : 22f * indFactor);
                if (industry) Add(_noise, p, 48, 18f * indFactor);
                if (b.Model is BuildingModel.SewagePlant or BuildingModel.WastewaterWorks)
                {
                    if (!b.Powered) Add(_water, p, 72, 52);
                    else Add(_water, p, 48, 10);
                }
                if (industry && NearWater(terrain, p)) Add(_water, p, 48, 28f * indFactor);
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
        }

        internal void RefreshLand(BuildingManagerV2 buildings)
        {
            var terrain = buildings.Terrain;
            if (_shoreHeights != terrain.Version || _shoreWater != terrain.WaterVersion)
            {
                _shoreHeights = terrain.Version;
                _shoreWater = terrain.WaterVersion;
                for (int x = 0; x < Resolution; x++)
                    for (int z = 0; z < Resolution; z++)
                    {
                        var p = new Vec2((x + .5f) * CellSize, (z + .5f) * CellSize);
                        _shore[x * Resolution + z] = (byte)(p.X <= terrain.WorldSize && p.Z <= terrain.WorldSize &&
                            terrain.IsLand(p.X, p.Z) && NearWater(terrain, p) ? 12 : 0);
                    }
            }
            for (int i = 0; i < _land.Length; i++)
                _land[i] = 45 + _shore[i] - _air[i] * .5f - _noise[i] * .4f - _water[i] * .25f;
            buildings.CopyIds(_ids);
            foreach (var id in _ids)
            {
                ref var b = ref buildings.GetSimulationRef(id);
                var (kind, radius) = ServiceCoverageV2.Source(b);
                if (kind == CoverageV2.Park || (kind != CoverageV2.None && kind != CoverageV2.Garbage && b.Powered))
                    Add(_land, b.Footprint.Center, radius, kind == CoverageV2.Park ? 18 : 8);
                if ((b.UpgradeFlags & BuildingUpgradeFlags.EfficiencyOrGlow) != 0)
                    Add(_land, b.Footprint.Center, 36, 8);
                if (b.ExtensionKind is BuildingExtensionKind.ParkingTowerAnnex or BuildingExtensionKind.RetailAnnex)
                    Add(_land, b.Footprint.Center, 72, 10);
                else if (b.ExtensionKind is BuildingExtensionKind.FerryStagingLot or BuildingExtensionKind.MarinaPierWing)
                    Add(_land, b.Footprint.Center, 96, 14);
            }
            for (int i = 0; i < _land.Length; i++) _land[i] = Math.Clamp(_land[i], 0, 100);
        }

        private static bool NearWater(ContinuousHeightmap terrain, Vec2 p) =>
            !terrain.IsLand(p.X + 16, p.Z) || !terrain.IsLand(p.X - 16, p.Z) ||
            !terrain.IsLand(p.X, p.Z + 16) || !terrain.IsLand(p.X, p.Z - 16);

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
