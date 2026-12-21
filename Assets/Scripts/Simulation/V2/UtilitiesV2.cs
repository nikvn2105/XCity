using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public sealed partial class UtilitiesV2
    {
        private struct Supply
        {
            internal int Power, Clean, Dirty, Sewage, OutsidePower, OutsideWater, OutsideSewage;
            internal byte PowerFailedTier, WaterFailedTier, SewageFailedTier;
        }
        private struct Load
        {
            internal UtilityKind Kind;
            internal int Power, Water, Sewage, Capacity, RoadNetwork, PowerNetwork, WaterNetwork, Tier;
            internal bool Polluted;
        }

        private readonly RoadNetworkV2 _roads;
        private readonly BuildingManagerV2 _buildings;
        private readonly ScalarFieldsV2 _fields;
        private readonly List<EntityId> _ids = new List<EntityId>(), _nodes = new List<EntityId>(), _edges = new List<EntityId>(),
            _near = new List<EntityId>();
        private readonly Dictionary<EntityId, int> _nodeIndex = new Dictionary<EntityId, int>();
        private readonly Dictionary<EntityId, int> _buildingPorts = new Dictionary<EntityId, int>();
        private int[] _roadParents = Array.Empty<int>(), _powerParents = Array.Empty<int>(), _waterParents = Array.Empty<int>();
        private Supply[] _supplies = Array.Empty<Supply>();
        private Load[] _loads = Array.Empty<Load>();
        private int _roadVersion = -1, _buildingVersion = -1, _lineVersion = -1;
        private int _terrainVersion = -1;
        private float _maxHeight;

        internal static int WindCapacityAt(ContinuousHeightmap terrain, Vec2 point) =>
            (BuildingRules.PowerCapacity(BuildingModel.WindPlant) * (100 + (terrain.Resources?.WindBonus(point) ?? 0)) + 50) / 100;

        public long PowerCapacityKw { get; private set; }
        public long PowerDemandKw { get; private set; }
        public long WaterCapacityM3h { get; private set; }
        public long WaterDemandM3h { get; private set; }
        public long SewageCapacityM3h { get; private set; }
        public long SewageLoadM3h { get; private set; }
        internal long ServedPowerKw { get; private set; }
        internal long ServedWaterM3h { get; private set; }
        internal long ServedSewageM3h { get; private set; }
        internal long SurplusPowerKw { get; private set; }
        internal long SurplusCleanWaterM3h { get; private set; }
        public const int OutsidePowerLimitKw = 3000;
        public const int OutsideWaterLimitM3h = 600;
        public long ImportedPowerKw { get; private set; }
        public long ImportedWaterM3h { get; private set; }
        public long ExportedSewageM3h { get; private set; }
        // Rates in tenths of a cent per unit of hourly load, charged every turn.
        internal int OutsidePowerCost => (int)((ImportedPowerKw * 16 + 999) / 1000);
        internal int OutsideWaterCost => (int)((ImportedWaterM3h * 24 + ExportedSewageM3h * 30 + 999) / 1000);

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
            Model = b.Type == CellType.BuildingPart ? BuildingModel.Default : b.Model,
            Level = b.Collapsed ? (byte)0 : b.Level,
            Height = b.Height / BuildingManagerV2.CatalogHeightScale(b.Model, b.Type),
            // The legacy utility and capacity rules count gameplay tiles, independent of the metric footprint.
            LotWidth = b.CustomPolygon != null ? (byte)0 : b.RuleLotWidth != 0 ? b.RuleLotWidth : (byte)(b.Width / ZoneStripSystem.ZoneUnit),
            LotDepth = b.CustomPolygon != null ? (byte)0 : b.RuleLotDepth != 0 ? b.RuleLotDepth : (byte)(b.Depth / ZoneStripSystem.ZoneUnit),
            PlannedZoneDensity = b.OwnerParcel.IsValid || b.Type == CellType.Residential && b.Model == BuildingModel.Default
                ? (byte)(1 + (int)b.Density) : (byte)0,
            CommercialAreaCells = b.Type == CellType.Commercial && b.Model == BuildingModel.Default
                ? (ushort)Math.Clamp(MathF.Round(b.Width * b.Depth / (ZoneStripSystem.ZoneUnit * ZoneStripSystem.ZoneUnit)), 0, ushort.MaxValue) : (ushort)0,
            WorkshopAreaCells = b.IsSmallIndustrialWorkshop
                ? (byte)MathF.Round(b.Width * b.Depth / (ZoneStripSystem.ZoneUnit * ZoneStripSystem.ZoneUnit)) : (byte)0,
            UtilityOutput = b.UtilityOutput,
            UpgradeFlags = (byte)b.UpgradeFlags,
            HasUtilityModule = b.HasUtilityModule,
            ResidentCountPlusOne = (ushort)Math.Min(ushort.MaxValue, b.ResidentCount + 1)
        };

        internal static bool IsZone(CellType type) => type is CellType.Residential or CellType.Commercial or CellType.Industrial;
        private static bool Conducts(RoadKind kind) => kind is not (RoadKind.Highway or RoadKind.HighwayRamp);

        private static int Root(int[] parents, int node)
        {
            while (node != parents[node])
            {
                parents[node] = parents[parents[node]];
                node = parents[node];
            }
            return node;
        }

        private static void Join(int[] parents, int a, int b)
        {
            a = Root(parents, a);
            b = Root(parents, b);
            parents[Math.Max(a, b)] = Math.Min(a, b);
        }

        private int[] _drivableParents = Array.Empty<int>();
        private bool[] _hasOrdinaryRoad = Array.Empty<bool>(), _drivableGate = Array.Empty<bool>();
        private bool[] _exportPower = Array.Empty<bool>(), _exportWater = Array.Empty<bool>();
        private bool _hasDetachedRoads;

        private void Prepare(PowerForecast forecast = null)
        {
            bool roadChanged = _roadVersion != _roads.Version;
            bool buildingsChanged = _buildingVersion != _buildings.Version;
            if (roadChanged)
            {
                _roads.CopyNodeIds(_nodes);
                _roads.CopyEdgeIds(_edges);
                if (_roadParents.Length < _nodes.Count + 1) _roadParents = new int[_nodes.Count + 1];
                _nodeIndex.Clear();
                for (int i = 1; i <= _nodes.Count; i++) { _nodeIndex.Add(_nodes[i - 1], i); _roadParents[i] = i; }
                foreach (var id in _edges)
                {
                    _roads.TryGetEdge(id, out var edge);
                    if (!Conducts(edge.Kind)) continue;
                    Join(_roadParents, _nodeIndex[edge.StartNode], _nodeIndex[edge.EndNode]);
                }
                PrepareDrivableRoads();
                _roadVersion = _roads.Version;
            }
            if (roadChanged || buildingsChanged)
            {
                _buildings.CopyIds(_ids);
                _ids.Sort();
                if (_loads.Length < _ids.Count) _loads = new Load[_ids.Count];
                for (int i = 0; i < _ids.Count; i++)
                {
                    ref var b = ref _buildings.GetSimulationRef(_ids[i]);
                    if (forecast == null)
                    {
                        _buildings.ReattachStaleRoadAccess(ref b);
                        _loads[i].RoadNetwork = b.NetworkId = FindNetwork(in b);
                    }
                    else
                    {
                        var copy = b;
                        _buildings.ReattachStaleRoadAccess(ref copy, updateParent: false);
                        _loads[i].RoadNetwork = FindNetwork(in copy);
                        forecast.SetAccess(i, _ids.Count, copy.Access);
                    }
                }
                _buildingVersion = _buildings.Version;
            }
            if (roadChanged || buildingsChanged || _lineVersion != LineVersion)
            {
                PrepareLineNetworks();
                PrepareExportNetworks();
                _lineVersion = LineVersion;
            }
        }

        private float MaxTerrainHeight()
        {
            var map = _buildings.Terrain;
            if (_terrainVersion != map.Version)
            {
                _maxHeight = .1f;
                for (int i = 0; i < map.VertexResolution * map.VertexResolution; i++)
                    _maxHeight = Math.Max(_maxHeight, map.Height(i));
                _terrainVersion = map.Version;
            }
            return _maxHeight;
        }

        private void PrepareDrivableRoads()
        {
            int count = _nodes.Count + 1;
            if (_drivableParents.Length < count)
            {
                _drivableParents = new int[count];
                _hasOrdinaryRoad = new bool[count];
                _drivableGate = new bool[count];
            }
            Array.Clear(_hasOrdinaryRoad, 0, count);
            Array.Clear(_drivableGate, 0, count);
            for (int i = 1; i < count; i++) _drivableParents[i] = i;
            foreach (var id in _edges)
                if (_roads.TryGetEdge(id, out var edge) && edge.Kind != RoadKind.Pedestrian)
                    Join(_drivableParents, _nodeIndex[edge.StartNode], _nodeIndex[edge.EndNode]);
            _hasDetachedRoads = false;
            foreach (var id in _edges)
            {
                if (!_roads.TryGetEdge(id, out var edge)) continue;
                if ((edge.EditFlags & RoadEditFlags.DetachedAccess) != 0) _hasDetachedRoads = true;
                else if (edge.Kind != RoadKind.Pedestrian) _hasOrdinaryRoad[Root(_drivableParents, _nodeIndex[edge.StartNode])] = true;
            }
            for (int i = 1; i < count; i++)
                if (_roads.TryGetNode(_nodes[i - 1], out var node) && node.IsMapGate)
                    _drivableGate[Root(_drivableParents, i)] = true;
        }

        private void PrepareExportNetworks()
        {
            if (_exportPower.Length < _supplies.Length)
            {
                _exportPower = new bool[_supplies.Length];
                _exportWater = new bool[_supplies.Length];
            }
            Array.Clear(_exportPower, 0, _exportPower.Length);
            Array.Clear(_exportWater, 0, _exportWater.Length);
            for (int i = 1; i <= _nodes.Count; i++)
            {
                if (!_drivableGate[Root(_drivableParents, i)]) continue;
                _exportPower[Root(LineCount == 0 ? _roadParents : _powerParents, i)] = true;
                _exportWater[Root(LineCount == 0 ? _roadParents : _waterParents, i)] = true;
            }
        }

        private bool WaitingForRoadConnection(in RoadEdge edge) =>
            _hasDetachedRoads && (edge.EditFlags & RoadEditFlags.DetachedAccess) != 0 &&
            !_hasOrdinaryRoad[Root(_drivableParents, _nodeIndex[edge.StartNode])];

        private void PrepareLineNetworks()
        {
            int roadCount = _nodes.Count + 1;
            int firstPort = roadCount + LineCount;
            int count = LineCount == 0 ? roadCount : firstPort + _ids.Count;
            if (_supplies.Length < count) _supplies = new Supply[count];
            if (LineCount == 0)
            {
                for (int i = 0; i < _ids.Count; i++)
                    _loads[i].PowerNetwork = _loads[i].WaterNetwork = _loads[i].RoadNetwork;
                return;
            }

            if (_powerParents.Length < count)
            {
                _powerParents = new int[count];
                _waterParents = new int[count];
            }
            Array.Copy(_roadParents, _powerParents, roadCount);
            Array.Copy(_roadParents, _waterParents, roadCount);
            for (int i = roadCount; i < count; i++) _powerParents[i] = _waterParents[i] = i;

            // Keep the road network ID on the building for traffic and service coverage.
            _buildingPorts.Clear();
            for (int i = 0; i < _ids.Count; i++)
            {
                ref var building = ref _buildings.GetSimulationRef(_ids[i]);
                if (UtilityCatalog.Kind(Facts(building)) == UtilityKind.None) continue;
                int port = firstPort + i;
                _buildingPorts.Add(_ids[i], port);
                int road = _loads[i].RoadNetwork;
                if (road == 0) continue;
                Join(_powerParents, port, road);
                Join(_waterParents, port, road);
            }
            for (int i = 0; i < LineCount; i++)
            {
                var line = LineAt(i);
                var parents = line.Kind == UtilityLineKind.PowerLine ? _powerParents : _waterParents;
                int start = AnchorNode(line.Kind, line.Start, line.Point(0), roadCount);
                int end = AnchorNode(line.Kind, line.End, line.Point(line.PointCount - 1), roadCount);
                if (start != 0) Join(parents, roadCount + i, start);
                if (end != 0) Join(parents, roadCount + i, end);
            }
            for (int i = 0; i < _ids.Count; i++)
            {
                int road = _loads[i].RoadNetwork;
                bool hasPort = _buildingPorts.TryGetValue(_ids[i], out int port);
                int node = hasPort ? port : road;
                int power = Root(_powerParents, node), water = Root(_waterParents, node);
                // An isolated port is only a utility network once a line is attached to it.
                _loads[i].PowerNetwork = hasPort && power == port ? 0 : power;
                _loads[i].WaterNetwork = hasPort && water == port ? 0 : water;
            }
        }

        private int AnchorNode(UtilityLineKind kind, UtilityAnchor anchor, Vec3 position, int roadCount)
        {
            switch (anchor.Kind)
            {
                case UtilityAnchorKind.RoadNode:
                    return _nodeIndex.TryGetValue(anchor.Entity, out int node) &&
                        _roads.TryGetNode(anchor.Entity, out var roadNode) && SameTap(roadNode.Position, position) ? node : 0;
                case UtilityAnchorKind.RoadEdge:
                    return TryRoadTap(anchor.Entity, position, out var edge, out _) ? _nodeIndex[edge.StartNode] : 0;
                case UtilityAnchorKind.Building:
                    return _buildingPorts.TryGetValue(anchor.Entity, out int port) &&
                        SameTap(_buildings.GetSimulationRef(anchor.Entity).Position, position) ? port : 0;
                case UtilityAnchorKind.LineStart:
                case UtilityAnchorKind.LineEnd:
                    int index = _lines.IndexOfKey(anchor.LineId);
                    return index >= 0 && LineAt(index).Kind == kind ? roadCount + index : 0;
                default:
                    return 0;
            }
        }

        private int FindNetwork(in BuildingEntity b)
        {
            if (b.Access.IsValid && _roads.TryGetEdge(b.Access.EdgeId, out var edge))
                return Conducts(edge.Kind) && !WaitingForRoadConnection(edge) ? Root(_roadParents, _nodeIndex[edge.StartNode]) : 0;
            // Explicit wires and pipes are resolved separately by PrepareLineNetworks.
            if (b.PlacedWithoutRoad) return 0;
            const float MaxBoundaryDistance = 20f;
            float best = MaxBoundaryDistance * MaxBoundaryDistance;
            int network = 0;
            _roads.QueryEdgesInBounds(b.Footprint.GetBounds().Expand(MaxBoundaryDistance), _near);
            _near.Sort();
            foreach (var id in _near)
            {
                _roads.TryGetEdge(id, out var nearby);
                if (!Conducts(nearby.Kind) || nearby.Elevation != RoadElevationMode.Ground || WaitingForRoadConnection(nearby)) continue;
                nearby.Curve.ClosestPoint(b.Footprint.Center, out float t, out _);
                var pt = nearby.Curve.Evaluate(t);
                var tangent = nearby.Curve.Tangent(t);
                var road2D = new Vec2(pt.X, pt.Z);
                var right = new Vec2(tangent.X, tangent.Z).Normalized.PerpRight;
                float side = Vec2.Dot(b.Footprint.Center - road2D, right) >= 0f ? 1f : -1f;
                var curb2D = road2D + right * (side * RoadProfile.Get(nearby).HalfWidth);
                float distance = b.Footprint.DistanceSqToPoint(curb2D);
                if (distance >= best) continue;
                best = distance;
                network = Root(_roadParents, _nodeIndex[nearby.StartNode]);
            }
            return network;
        }

        public void RefreshUtilities(int hour, CityPolicy globalPolicies = CityPolicy.None,
            float powerDemandMultiplier = 1f, float waterDemandMultiplier = 1f)
        {
            Prepare();
            Array.Clear(_supplies, 0, _supplies.Length);
            PowerCapacityKw = PowerDemandKw = WaterCapacityM3h = WaterDemandM3h = SewageCapacityM3h = SewageLoadM3h = 0;
            ServedPowerKw = ServedWaterM3h = ServedSewageM3h = 0;
            SurplusPowerKw = SurplusCleanWaterM3h = 0;
            ImportedPowerKw = ImportedWaterM3h = ExportedSewageM3h = 0;
            for (int i = 1; i < _supplies.Length; i++)
            {
                if (_exportPower[i]) _supplies[i].OutsidePower = OutsidePowerLimitKw;
                if (!_exportWater[i]) continue;
                _supplies[i].OutsideWater = _supplies[i].OutsideSewage = OutsideWaterLimitM3h;
            }
            UnpoweredZones = UnwateredZones = 0;
            var districts = _buildings.Districts;
            bool hasDistricts = districts != null && districts.HasDistricts;
            for (int i = 0; i < _ids.Count; i++)
            {
                ref var b = ref _buildings.GetSimulationRef(_ids[i]);
                if (_buildings.IsRuined(in b) ||
                    b.PlacedWithoutRoad && b.NetworkId == 0 && _loads[i].PowerNetwork == 0 && _loads[i].WaterNetwork == 0 ||
                    b.NetworkId == 0 && b.Access.IsValid && _roads.TryGetEdge(b.Access.EdgeId, out var accessRoad) &&
                    WaitingForRoadConnection(accessRoad))
                {
                    _loads[i].Tier = 0;
                    b.Powered = b.Watered = b.Sewered = b.DirtyWater = false;
                    continue;
                }
                var cell = Facts(b);
                var kind = UtilityCatalog.Kind(cell);
                int capacity = UtilityCatalog.Capacity(cell);
                if (kind == UtilityKind.Garbage)
                    capacity = capacity * _buildings.CapacityPercent(b.Id,BuildingExtensionKind.ProcessingHall) / 100;
                capacity = FundedCapacity(in b, kind, capacity);
                int power = UtilityCatalog.PowerDemandKw(cell, hour);
                int water = UtilityCatalog.WaterDemandM3h(cell, hour);
                if (ConservesUtilities(in b, districts, hasDistricts, globalPolicies))
                {
                    power = (power * 85 + 50) / 100;
                    water = (water * 85 + 50) / 100;
                }
                power = AdjustDemand(power, powerDemandMultiplier);
                water = AdjustDemand(water, waterDemandMultiplier);
                var load = new Load
                {
                    Kind = kind,
                    Capacity = capacity,
                    RoadNetwork = _loads[i].RoadNetwork,
                    PowerNetwork = _loads[i].PowerNetwork,
                    WaterNetwork = _loads[i].WaterNetwork,
                    Power = power,
                    Water = water,
                    Sewage = UtilityCatalog.SewageDemandM3h(cell, water),
                    Tier = UtilityTier(b.Type, kind),
                    Polluted = kind == UtilityKind.Water && _fields.SampleWaterPollution(b.Footprint.Center) >= DirtyWaterThreshold
                };
                _loads[i] = load;
                PowerDemandKw += load.Power;
                WaterDemandM3h += load.Water;
                SewageLoadM3h += load.Sewage;
                if (kind != UtilityKind.Power) continue;
                PowerCapacityKw += capacity;
                if (load.PowerNetwork != 0) _supplies[load.PowerNetwork].Power += capacity;
            }
            long importedPower = 0, importedWater = 0, exportedSewage = 0;
            for (byte tier = 1; tier <= 4; tier++)
                for (int i = 0; i < _ids.Count; i++)
                {
                    ref var load = ref _loads[i];
                    if (load.Tier != tier) continue;
                    ref var b = ref _buildings.GetSimulationRef(_ids[i]);
                    ref var power = ref _supplies[load.PowerNetwork];
                    b.Powered = Allocate(load.PowerNetwork, load.Power, ref power.Power, ref power.OutsidePower,
                        ref power.PowerFailedTier, tier, out int powerFromOutside);
                    importedPower += powerFromOutside;
                    if (b.Powered) ServedPowerKw += load.Power;
                    b.DirtyWater = load.Polluted && b.Powered;
                    if (!b.Powered || load.WaterNetwork == 0) continue;
                    ref var supply = ref _supplies[load.WaterNetwork];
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
                    ref var supply = ref _supplies[load.WaterNetwork];
                    // Use clean local water first, then outside water, and fall back to dirty water last.
                    int clean = supply.Clean + supply.OutsideWater;
                    b.Watered = Allocate(load.WaterNetwork, load.Water, ref clean, ref supply.Dirty,
                        ref supply.WaterFailedTier, tier, out int dirtyWaterUsed);
                    if (b.Watered && load.Water > 0)
                    {
                        int cleanUsed = supply.Clean + supply.OutsideWater - clean;
                        int local = Math.Min(supply.Clean, cleanUsed);
                        supply.Clean -= local;
                        supply.OutsideWater -= cleanUsed - local;
                        importedWater += cleanUsed - local;
                        b.DirtyWater = dirtyWaterUsed != 0;
                    }
                    b.Sewered = Allocate(load.WaterNetwork, load.Sewage, ref supply.Sewage, ref supply.OutsideSewage,
                        ref supply.SewageFailedTier, tier, out int sewageTreatedOutside);
                    exportedSewage += sewageTreatedOutside;
                    if (b.Watered)
                    {
                        ServedWaterM3h += load.Water;
                        if (b.Sewered) ServedSewageM3h += load.Sewage;
                    }
                    if (!IsZone(b.Type)) continue;
                    if (!b.Powered) UnpoweredZones++;
                    if (!b.Watered) UnwateredZones++;
                }
            ImportedPowerKw = importedPower;
            ImportedWaterM3h = importedWater;
            ExportedSewageM3h = exportedSewage;
            for (int i = 1; i < _supplies.Length; i++)
            {
                if (_exportPower[i]) SurplusPowerKw += _supplies[i].Power;
                if (_exportWater[i]) SurplusCleanWaterM3h += _supplies[i].Clean;
            }
        }

        private int FundedCapacity(in BuildingEntity b, UtilityKind kind, int capacity)
        {
            if (b.Model == BuildingModel.WindPlant)
            {
                var terrain = _buildings.Terrain;
                if (terrain.Resources != null) capacity = WindCapacityAt(terrain, b.Footprint.Center);
                else
                {
                    float height = terrain.SampleHeight(b.Position.X, b.Position.Z);
                    int bonus = (int)Math.Round(Math.Clamp(height / MaxTerrainHeight(), 0, 1) * 30);
                    capacity = (capacity * (100 + bonus) + 50) / 100;
                }
            }
            // Keep part of the supply online while protected equipment is isolated from the fire.
            if (b.FireRemaining > 0 && CityIncidentsV2.HasProtectedUtilityEquipment(in b))
                capacity /= 2;
            int fundingEff = kind switch
            {
                UtilityKind.Power => _buildings.ServiceEfficiencyPercent(BudgetService.Power),
                UtilityKind.Water or UtilityKind.Sewage => _buildings.ServiceEfficiencyPercent(BudgetService.Water),
                UtilityKind.Garbage => _buildings.ServiceEfficiencyPercent(BudgetService.Garbage),
                _ => 100
            };
            if (fundingEff != 100 && capacity > 0)
                capacity = Math.Max(1, (capacity * fundingEff + 50) / 100);
            return capacity;
        }

        private static byte UtilityTier(CellType type, UtilityKind kind) =>
            kind is UtilityKind.Water or UtilityKind.Sewage ? (byte)1 :
            type == CellType.Residential ? (byte)3 : IsZone(type) ? (byte)4 : (byte)2;

        private static bool ConservesUtilities(in BuildingEntity b, DistrictManagerV2 districts,
            bool hasDistricts, CityPolicy globalPolicies)
        {
            uint policyFlags = (uint)globalPolicies;
            if (hasDistricts)
                policyFlags |= b.DistrictId.IsValid
                    ? districts.PolicyFlagsAt(b.DistrictId)
                    : (uint)districts.GetPolicyFlagsAt(b.Footprint.Center);
            return ((CityPolicy)policyFlags & CityPolicy.GreenConservation) != 0;
        }

        private static int AdjustDemand(int demand, float multiplier) =>
            multiplier == 1f ? demand : (int)Math.Ceiling(demand * (double)multiplier);

        // A placement can only change power on its electrical network. Share topology
        // and load rules with RefreshUtilities, using separate buffers for the forecast.
        internal sealed class PowerForecast
        {
            private readonly UtilitiesV2 _utility;
            private RoadAccessPoint[] _access = Array.Empty<RoadAccessPoint>();
            private byte[] _powered = Array.Empty<byte>();

            internal PowerForecast(CityEconomyV2 city) => _utility = new UtilitiesV2(city.Buildings, city.Fields);

            internal IReadOnlyList<EntityId> Ids => _utility._ids;
            internal int RoadNetwork(int index) => _utility._loads[index].RoadNetwork;
            internal RoadAccessPoint Access(int index) => _access[index];
            internal (bool Before, bool After) Powered(int index) =>
                ((_powered[index] & 1) != 0, (_powered[index] & 2) != 0);

            internal void SetAccess(int index, int count, RoadAccessPoint access)
            {
                if (_access.Length < count) Array.Resize(ref _access, count);
                _access[index] = access;
            }

            internal bool Compare(CityEconomyV2 city, ref BuildingEntity candidate, out bool candidatePowered)
            {
                var utility = _utility;
                if (utility.LineVersion != city.Utilities.LineVersion)
                    city.Utilities.CopyLinesTo(utility);
                utility.Prepare(this);
                candidate.NetworkId = utility.FindNetwork(in candidate);
                candidatePowered = false;
                if (candidate.NetworkId == 0) return false;
                int network = utility.LineCount == 0 ? candidate.NetworkId : Root(utility._powerParents, candidate.NetworkId);

                var ids = utility._ids;
                var loads = utility._loads;
                if (_powered.Length < ids.Count) Array.Resize(ref _powered, ids.Count);
                Array.Clear(_powered, 0, ids.Count);
                var buildings = city.Buildings;
                var districts = buildings.Districts;
                bool hasDistricts = districts != null && districts.HasDistricts;
                var before = new Supply { OutsidePower = utility._exportPower[network] ? OutsidePowerLimitKw : 0 };
                for (int i = 0; i < ids.Count; i++)
                {
                    ref var load = ref loads[i];
                    load.Tier = 0;
                    if (load.PowerNetwork != network) continue;
                    ref var b = ref buildings.GetSimulationRef(ids[i]);
                    if (buildings.IsRuined(in b) ||
                        load.RoadNetwork == 0 && _access[i].IsValid &&
                        utility._roads.TryGetEdge(_access[i].EdgeId, out var edge) && utility.WaitingForRoadConnection(edge))
                        continue;
                    var facts = Facts(b);
                    var kind = UtilityCatalog.Kind(facts);
                    load.Tier = UtilityTier(b.Type, kind);
                    load.Power = Demand(in b, facts);
                    if (kind == UtilityKind.Power)
                        before.Power += utility.FundedCapacity(in b, kind, UtilityCatalog.Capacity(facts));
                }

                var after = before;
                int candidateDemand = Demand(in candidate, Facts(candidate));
                // Manual placement may reuse a lower entity slot. Insert the load at that
                // position, so a new civic building can displace an existing one.
                int position = ~ids.BinarySearch(candidate.Id);
                for (byte tier = 1; tier <= 4; tier++)
                {
                    for (int i = 0; i <= ids.Count; i++)
                    {
                        if (tier == 2 && i == position)
                            candidatePowered = AllocatePower(ref after, candidateDemand, tier);
                        if (i == ids.Count || loads[i].Tier != tier) continue;
                        int power = loads[i].Power;
                        if (AllocatePower(ref before, power, tier)) _powered[i] |= 1;
                        if (AllocatePower(ref after, power, tier)) _powered[i] |= 2;
                    }
                }
                return true;

                int Demand(in BuildingEntity building, BuildingFacts facts)
                {
                    int demand = UtilityCatalog.PowerDemandKw(facts, city.Hour);
                    if (ConservesUtilities(in building, districts, hasDistricts, city.GlobalPolicies))
                        demand = (demand * 85 + 50) / 100;
                    return AdjustDemand(demand, city.Events.PowerDemandMultiplier);
                }

                bool AllocatePower(ref Supply supply, int demand, byte tier) =>
                    Allocate(network, demand, ref supply.Power, ref supply.OutsidePower,
                        ref supply.PowerFailedTier, tier, out _);
            }
        }

        private static readonly (int Power, int Water, int Sewage)[] DevelopmentDemand =
        {
            default, PeakDemand(CellType.Residential), PeakDemand(CellType.Commercial), PeakDemand(CellType.Industrial)
        };

        private static (int Power, int Water, int Sewage) PeakDemand(CellType type)
        {
            return PeakDemand(new BuildingFacts { Level = 1, Type = type });
        }

        private static (int Power, int Water, int Sewage) PeakDemand(BuildingFacts cell)
        {
            int power = 0, water = 0;
            for (int hour = 0; hour < 24; hour++)
            {
                power = Math.Max(power, UtilityCatalog.PowerDemandKw(cell, hour));
                water = Math.Max(water, UtilityCatalog.WaterDemandM3h(cell, hour));
            }
            return (power, water, UtilityCatalog.SewageDemandM3h(cell, water));
        }

        internal ZoneGrowthReason DevelopmentIssue(EntityId edgeId, ZoneCategory category) =>
            DevelopmentIssue(edgeId, DevelopmentDemand[(int)category]);

        private ZoneGrowthReason DevelopmentIssue(EntityId edgeId, (int Power, int Water, int Sewage) demand, bool reserve = false)
        {
            Prepare();
            if (!_roads.TryGetEdge(edgeId, out var edge) || !Conducts(edge.Kind) ||
                !_nodeIndex.TryGetValue(edge.StartNode, out int node)) return ZoneGrowthReason.NoPower;
            ref var power = ref _supplies[Root(LineCount == 0 ? _roadParents : _powerParents, node)];
            ref var water = ref _supplies[Root(LineCount == 0 ? _roadParents : _waterParents, node)];
            if (power.Power + power.OutsidePower < demand.Power) return ZoneGrowthReason.NoPower;
            if (water.Clean + water.OutsideWater < demand.Water) return ZoneGrowthReason.NoWater;
            if (water.Sewage + water.OutsideSewage < demand.Sewage) return ZoneGrowthReason.NoSewage;
            if (reserve)
            {
                Consume(demand.Power, ref power.Power, ref power.OutsidePower);
                Consume(demand.Water, ref water.Clean, ref water.OutsideWater);
                Consume(demand.Sewage, ref water.Sewage, ref water.OutsideSewage);
            }
            return ZoneGrowthReason.Waiting;
        }

        internal bool HasResidentialHeadroom(in BuildingEntity building, bool upgrade, bool reserve = false)
        {
            var facts = Facts(building);
            facts.ResidentCountPlusOne = (ushort)(HousingRules.Capacity(facts) + 1);
            var current = upgrade ? PeakDemand(facts) : default;
            if (upgrade)
            {
                facts.Level++;
                facts.ResidentCountPlusOne = (ushort)(HousingRules.Capacity(facts) + 1);
            }
            var next = PeakDemand(facts);
            return DevelopmentIssue(building.Access.EdgeId, (Math.Max(0, next.Power - current.Power),
                Math.Max(0, next.Water - current.Water), Math.Max(0, next.Sewage - current.Sewage)), reserve) ==
                ZoneGrowthReason.Waiting;
        }

        internal bool HasDevelopmentHeadroom(EntityId edgeId, ZoneCategory category) =>
            DevelopmentIssue(edgeId, category) == ZoneGrowthReason.Waiting;

        private static int Consume(int load, ref int local, ref int backup)
        {
            int primary = Math.Min(load, local);
            local -= primary;
            backup -= load - primary;
            return load - primary;
        }

        private static bool Allocate(int network, int load, ref int available, ref int backup,
            ref byte failedTier, byte tier, out int backupUsed)
        {
            backupUsed = 0;
            if (load == 0) return true;
            if (network == 0 || (failedTier != 0 && failedTier < tier)) return false;
            if (available + backup >= load)
            {
                backupUsed = Consume(load, ref available, ref backup);
                return true;
            }
            failedTier = tier;
            return false;
        }
    }
}
