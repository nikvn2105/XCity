using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public sealed class UtilitiesV2
    {
        private struct Supply
        {
            internal int Power, Clean, Dirty, Sewage;
            internal byte PowerFailedTier, WaterFailedTier, SewageFailedTier;
        }
        private struct Load
        {
            internal UtilityKind Kind;
            internal int Power, Water, Sewage, Capacity, Network, Tier;
            internal bool Polluted;
        }

        private readonly RoadNetworkV2 _roads;
        private readonly BuildingManagerV2 _buildings;
        private readonly ScalarFieldsV2 _fields;
        private readonly List<EntityId> _ids = new List<EntityId>(), _nodes = new List<EntityId>(), _edges = new List<EntityId>(),
            _near = new List<EntityId>();
        private readonly Dictionary<EntityId, int> _nodeIndex = new Dictionary<EntityId, int>();
        private int[] _parents = Array.Empty<int>();
        private Supply[] _supplies = Array.Empty<Supply>();
        private Load[] _loads = Array.Empty<Load>();
        private int _roadVersion = -1, _buildingVersion = -1;
        private int _terrainVersion = -1;
        private float _maxHeight;

        public long PowerCapacityKw { get; private set; }
        public long PowerDemandKw { get; private set; }
        public long WaterCapacityM3h { get; private set; }
        public long WaterDemandM3h { get; private set; }
        public long SewageCapacityM3h { get; private set; }
        public long SewageLoadM3h { get; private set; }
        public int UnpoweredZones { get; private set; }
        public int UnwateredZones { get; private set; }
        public const float DirtyWaterThreshold = 20;

        public UtilitiesV2(BuildingManagerV2 buildings, ScalarFieldsV2 fields)
        {
            _buildings = buildings;
            _roads = buildings.Roads;
            _fields = fields;
        }

        public static int HourlyPowerPercent(CellType type, int hour) => UtilityCatalog.HourlyPowerPercent(type, hour);
        public static int HourlyWaterPercent(CellType type, int hour) => UtilityCatalog.HourlyWaterPercent(type, hour);

        internal static BuildingFacts Facts(BuildingEntity b) => new BuildingFacts
        {
            Type = b.Type,
            Model = b.Model,
            Level = b.Level,
            Height = b.Height / BuildingManagerV2.CatalogHeightScale(b.Model, b.Type),
            // The legacy utility and capacity rules count gameplay tiles, independent of the metric footprint.
            LotWidth = b.CustomPolygon != null ? (byte)0 : b.RuleLotWidth != 0 ? b.RuleLotWidth : (byte)(b.Width / ZoneStripSystem.ZoneUnit),
            LotDepth = b.CustomPolygon != null ? (byte)0 : b.RuleLotDepth != 0 ? b.RuleLotDepth : (byte)(b.Depth / ZoneStripSystem.ZoneUnit),
            PlannedZoneDensity = b.OwnerParcel.IsValid ? (byte)(1 + (int)b.Density) : (byte)0,
            UtilityOutput = b.UtilityOutput,
            HasUtilityModule = b.HasUtilityModule,
            ResidentCountPlusOne = (ushort)Math.Min(ushort.MaxValue, b.ResidentCount + 1)
        };

        internal static bool IsZone(CellType type) => type is CellType.Residential or CellType.Commercial or CellType.Industrial;
        private static bool Conducts(RoadKind kind) => kind is not (RoadKind.Highway or RoadKind.HighwayRamp);

        private int Root(int node)
        {
            while (node != _parents[node])
            {
                _parents[node] = _parents[_parents[node]];
                node = _parents[node];
            }
            return node;
        }

        private void Prepare()
        {
            bool roadChanged = _roadVersion != _roads.Version;
            if (roadChanged)
            {
                _roads.CopyNodeIds(_nodes);
                _roads.CopyEdgeIds(_edges);
                if (_parents.Length < _nodes.Count + 1)
                {
                    _parents = new int[_nodes.Count + 1];
                    _supplies = new Supply[_nodes.Count + 1];
                }
                _nodeIndex.Clear();
                for (int i = 1; i <= _nodes.Count; i++) { _nodeIndex.Add(_nodes[i - 1], i); _parents[i] = i; }
                foreach (var id in _edges)
                {
                    _roads.TryGetEdge(id, out var edge);
                    if (!Conducts(edge.Kind)) continue;
                    int a = Root(_nodeIndex[edge.StartNode]), b = Root(_nodeIndex[edge.EndNode]);
                    _parents[Math.Max(a, b)] = Math.Min(a, b);
                }
                _roadVersion = _roads.Version;
            }
            if (roadChanged || _buildingVersion != _buildings.Version)
            {
                _buildings.CopyIds(_ids);
                _ids.Sort();
                if (_loads.Length < _ids.Count) _loads = new Load[_ids.Count];
                foreach (var id in _ids)
                    _buildings.GetSimulationRef(id).NetworkId = FindNetwork(_buildings.GetSimulationRef(id));
                _buildingVersion = _buildings.Version;
            }
            var map = _buildings.Terrain;
            if (_terrainVersion != map.Version)
            {
                _maxHeight = .1f;
                for (int i = 0; i < map.VertexResolution * map.VertexResolution; i++) _maxHeight = Math.Max(_maxHeight, map.Height(i));
                _terrainVersion = map.Version;
            }
        }

        private int FindNetwork(BuildingEntity b)
        {
            if (b.Access.IsValid)
                return _roads.TryGetEdge(b.Access.EdgeId, out var edge) && Conducts(edge.Kind) ? Root(_nodeIndex[edge.StartNode]) : 0;
            float best = 24 * 24;
            int network = 0;
            _roads.QueryEdgesInRadius(b.Footprint.Center, 24, _near);
            _near.Sort();
            foreach (var id in _near)
            {
                _roads.TryGetEdge(id, out var nearby);
                if (!Conducts(nearby.Kind) || nearby.Elevation != RoadElevationMode.Ground) continue;
                nearby.Curve.ClosestPoint(b.Footprint.Center, out _, out float distance);
                if (distance >= best) continue;
                best = distance;
                network = Root(_nodeIndex[nearby.StartNode]);
            }
            return network;
        }

        public void RefreshUtilities(int hour)
        {
            Prepare();
            Array.Clear(_supplies, 0, _supplies.Length);
            PowerCapacityKw = PowerDemandKw = WaterCapacityM3h = WaterDemandM3h = SewageCapacityM3h = SewageLoadM3h = 0;
            UnpoweredZones = UnwateredZones = 0;
            for (int i = 0; i < _ids.Count; i++)
            {
                ref var b = ref _buildings.GetSimulationRef(_ids[i]);
                var cell = Facts(b);
                var kind = UtilityCatalog.Kind(cell);
                int capacity = UtilityCatalog.Capacity(cell);
                if (b.Model == BuildingModel.WindPlant)
                {
                    float height = _buildings.Terrain.SampleHeight(b.Position.X, b.Position.Z);
                    int bonus = (int)Math.Round(Math.Clamp(height / _maxHeight, 0, 1) * 30);
                    capacity = (capacity * (100 + bonus) + 50) / 100;
                }
                int water = UtilityCatalog.WaterDemandM3h(cell, hour);
                var load = new Load
                {
                    Kind = kind,
                    Capacity = capacity,
                    Network = b.NetworkId,
                    Power = UtilityCatalog.PowerDemandKw(cell, hour),
                    Water = water,
                    Sewage = UtilityCatalog.SewageDemandM3h(cell, water),
                    Tier = kind is UtilityKind.Water or UtilityKind.Sewage ? 1 :
                        b.Type == CellType.Residential ? 3 : IsZone(b.Type) ? 4 : 2,
                    Polluted = kind == UtilityKind.Water && _fields.SampleWaterPollution(b.Footprint.Center) >= DirtyWaterThreshold
                };
                _loads[i] = load;
                PowerDemandKw += load.Power;
                WaterDemandM3h += load.Water;
                SewageLoadM3h += load.Sewage;
                if (kind != UtilityKind.Power) continue;
                PowerCapacityKw += capacity;
                if (b.NetworkId != 0) _supplies[b.NetworkId].Power += capacity;
            }
            for (byte tier = 1; tier <= 4; tier++)
                for (int i = 0; i < _ids.Count; i++)
                {
                    ref var load = ref _loads[i];
                    if (load.Tier != tier) continue;
                    ref var b = ref _buildings.GetSimulationRef(_ids[i]);
                    ref var supply = ref _supplies[load.Network];
                    b.Powered = Allocate(load.Network, load.Power, ref supply.Power, ref supply.PowerFailedTier, tier);
                    b.DirtyWater = load.Polluted && b.Powered;
                    if (!b.Powered || load.Network == 0) continue;
                    if (load.Kind == UtilityKind.Water)
                    {
                        if (load.Polluted) supply.Dirty += load.Capacity;
                        else supply.Clean += load.Capacity;
                        WaterCapacityM3h += load.Capacity;
                    }
                    if (load.Kind == UtilityKind.Sewage)
                    {
                        supply.Sewage += load.Capacity;
                        SewageCapacityM3h += load.Capacity;
                    }
                }
            for (byte tier = 1; tier <= 4; tier++)
                for (int i = 0; i < _ids.Count; i++)
                {
                    ref var load = ref _loads[i];
                    if (load.Tier != tier) continue;
                    ref var b = ref _buildings.GetSimulationRef(_ids[i]);
                    ref var supply = ref _supplies[load.Network];
                    int water = supply.Clean + supply.Dirty;
                    b.Watered = Allocate(load.Network, load.Water, ref water, ref supply.WaterFailedTier, tier);
                    if (b.Watered && load.Water > 0)
                    {
                        int clean = Math.Min(supply.Clean, load.Water);
                        supply.Clean -= clean;
                        supply.Dirty -= load.Water - clean;
                        b.DirtyWater = clean < load.Water;
                    }
                    b.Sewered = Allocate(load.Network, load.Sewage, ref supply.Sewage, ref supply.SewageFailedTier, tier);
                    if (!IsZone(b.Type)) continue;
                    if (!b.Powered) UnpoweredZones++;
                    if (!b.Watered) UnwateredZones++;
                }
        }

        private static readonly (int Power, int Water, int Sewage)[] DevelopmentDemand =
        {
            default, PeakDemand(CellType.Residential), PeakDemand(CellType.Commercial), PeakDemand(CellType.Industrial)
        };

        private static (int Power, int Water, int Sewage) PeakDemand(CellType type)
        {
            var cell = new BuildingFacts { Level = 1, Type = type };
            int power = 0, water = 0;
            for (int hour = 0; hour < 24; hour++)
            {
                power = Math.Max(power, UtilityCatalog.PowerDemandKw(cell, hour));
                water = Math.Max(water, UtilityCatalog.WaterDemandM3h(cell, hour));
            }
            return (power, water, UtilityCatalog.SewageDemandM3h(cell, water));
        }

        internal ZoneGrowthReason DevelopmentIssue(EntityId edgeId, ZoneCategory category)
        {
            if (!_roads.TryGetEdge(edgeId, out var edge) || !Conducts(edge.Kind) ||
                !_nodeIndex.TryGetValue(edge.StartNode, out int node)) return ZoneGrowthReason.NoPower;
            ref var supply = ref _supplies[Root(node)];
            var demand = DevelopmentDemand[(int)category];
            if (supply.Power < demand.Power) return ZoneGrowthReason.NoPower;
            if (supply.Clean < demand.Water) return ZoneGrowthReason.NoWater;
            if (supply.Sewage < demand.Sewage) return ZoneGrowthReason.NoSewage;
            return ZoneGrowthReason.Waiting;
        }

        internal bool HasDevelopmentHeadroom(EntityId edgeId, ZoneCategory category) =>
            DevelopmentIssue(edgeId, category) == ZoneGrowthReason.Waiting;

        private static bool Allocate(int network, int load, ref int available, ref byte failedTier, byte tier)
        {
            if (load == 0) return true;
            if (network == 0 || (failedTier != 0 && failedTier < tier)) return false;
            if (available >= load) { available -= load; return true; }
            failedTier = tier;
            return false;
        }
    }
}
