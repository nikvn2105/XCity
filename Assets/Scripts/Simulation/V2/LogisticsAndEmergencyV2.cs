using System;
using System.Collections.Generic;

namespace XCity.V2
{
    internal sealed class AccessTrips
    {
        private const float NoHeavyTrafficPenalty = 100000f;
        private readonly LaneGraph _graph;
        private readonly VehicleSimulationV2 _vehicles;
        private readonly DistrictManagerV2 _districts;
        private readonly List<LaneId> _candidate = new List<LaneId>(), _best = new List<LaneId>();
        private readonly List<EntityId> _districtIds = new List<EntityId>();
        private int _cachedLaneCount = -1, _cachedConnCount = -1;
        private int[] _connHead = Array.Empty<int>(), _connNext = Array.Empty<int>();
        private float[] _dist = Array.Empty<float>();
        private int[] _prev = Array.Empty<int>();
        private int[] _heapVertex = Array.Empty<int>();
        private float[] _heapDist = Array.Empty<float>();
        private int _heapCount;

        internal AccessTrips(LaneGraph graph, VehicleSimulationV2 vehicles, DistrictManagerV2 districts = null) =>
            (_graph, _vehicles, _districts) = (graph, vehicles, districts);

        private bool HasNoHeavyTrafficDistrict()
        {
            if (_districts == null) return false;
            _districts.CopyDistrictIds(_districtIds);
            for (int i = 0; i < _districtIds.Count; i++)
                if (((CityPolicy)_districts.PolicyFlagsAt(_districtIds[i]) & CityPolicy.NoHeavyTraffic) != 0)
                    return true;
            return false;
        }

        private EntityId DistrictAt(Vec3 pos)
        {
            if (_districts != null && _districts.TryFindDistrictAt(new Vec2(pos.X, pos.Z), out var id))
                return id;
            return default;
        }

        private bool IsRestrictedLane(int laneIndex, EntityId startDistrict, EntityId endDistrict)
        {
            var lane = _graph.EdgeLanes[laneIndex];
            lane.Geometry.Sample(lane.Length * 0.5f, out var mid, out _);
            if (!_districts.TryFindDistrictAt(new Vec2(mid.X, mid.Z), out var district)) return false;
            if (district == startDistrict || district == endDistrict) return false;
            return ((CityPolicy)_districts.PolicyFlagsAt(district) & CityPolicy.NoHeavyTraffic) != 0;
        }

        private void EnsureRoutingBuffers()
        {
            int lanes = _graph.EdgeLanes.Count;
            int conns = _graph.Connectors.Count;
            int total = lanes + conns;
            if (_cachedLaneCount != lanes || _cachedConnCount != conns)
            {
                _cachedLaneCount = lanes;
                _cachedConnCount = conns;
                if (_connHead.Length < lanes) _connHead = new int[lanes];
                for (int i = 0; i < lanes; i++) _connHead[i] = -1;
                if (_connNext.Length < conns) _connNext = new int[conns];
                for (int c = 0; c < conns; c++)
                {
                    var incoming = _graph.Connectors[c].Incoming;
                    if (!incoming.IsValid || incoming.IsConnector || incoming.Index >= lanes)
                    {
                        _connNext[c] = -1;
                        continue;
                    }
                    _connNext[c] = _connHead[incoming.Index];
                    _connHead[incoming.Index] = c;
                }
            }
            if (_dist.Length < total)
            {
                _dist = new float[total];
                _prev = new int[total];
            }
        }

        private void HeapPush(int vertex, float d)
        {
            if (_heapCount == _heapVertex.Length)
            {
                int nextCap = Math.Max(64, _heapVertex.Length * 2);
                Array.Resize(ref _heapVertex, nextCap);
                Array.Resize(ref _heapDist, nextCap);
            }
            int i = _heapCount++;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (_heapDist[p] <= d) break;
                _heapVertex[i] = _heapVertex[p];
                _heapDist[i] = _heapDist[p];
                i = p;
            }
            _heapVertex[i] = vertex;
            _heapDist[i] = d;
        }

        private void HeapPop(out int vertex, out float d)
        {
            vertex = _heapVertex[0];
            d = _heapDist[0];
            int last = --_heapCount;
            if (last <= 0) return;
            int lv = _heapVertex[last];
            float ld = _heapDist[last];
            int i = 0;
            while (true)
            {
                int l = (i << 1) + 1;
                if (l >= last) break;
                int r = l + 1;
                int c = r < last && _heapDist[r] < _heapDist[l] ? r : l;
                if (ld <= _heapDist[c]) break;
                _heapVertex[i] = _heapVertex[c];
                _heapDist[i] = _heapDist[c];
                i = c;
            }
            _heapVertex[i] = lv;
            _heapDist[i] = ld;
        }

        private bool FindFreightPathAvoidingNoHeavyTraffic(LaneId start, LaneId goal, RoadLaneAgents mask,
            EntityId startDistrict, EntityId endDistrict, List<LaneId> result, bool loop, out float extraPenalty)
        {
            extraPenalty = 0f;
            result.Clear();
            int lanes = _graph.EdgeLanes.Count;
            int conns = _graph.Connectors.Count;
            int total = lanes + conns;
            if (!start.IsValid || start.IsConnector || !goal.IsValid || goal.IsConnector ||
                start.Index >= lanes || goal.Index >= lanes) return false;

            EnsureRoutingBuffers();
            for (int i = 0; i < total; i++)
            {
                _dist[i] = float.PositiveInfinity;
                _prev[i] = -1;
            }
            _heapCount = 0;

            int startV = start.Index;
            int goalV = goal.Index;
            if (!loop)
            {
                _dist[startV] = 0f;
                HeapPush(startV, 0f);
            }
            else
            {
                RelaxFromLane(startV, 0f, mask, lanes, startDistrict, endDistrict);
            }

            while (_heapCount > 0)
            {
                HeapPop(out int u, out float du);
                if (du > _dist[u]) continue;
                if (u == goalV && (!loop || _prev[u] >= 0)) break;

                if (u < lanes)
                {
                    RelaxFromLane(u, du, mask, lanes, startDistrict, endDistrict);
                }
                else
                {
                    int cIdx = u - lanes;
                    var conn = _graph.Connectors[cIdx];
                    var outId = conn.Outgoing;
                    if (!outId.IsValid || outId.IsConnector || outId.Index >= lanes) continue;
                    var outLane = _graph.EdgeLanes[outId.Index];
                    if ((outLane.AllowedAgents & mask) == 0) continue;
                    float step = outLane.Length;
                    if (IsRestrictedLane(outId.Index, startDistrict, endDistrict)) step += NoHeavyTrafficPenalty;
                    float nd = du + step;
                    if (nd < _dist[outId.Index])
                    {
                        _dist[outId.Index] = nd;
                        _prev[outId.Index] = u;
                        HeapPush(outId.Index, nd);
                    }
                }
            }

            if (!float.IsFinite(_dist[goalV])) return false;

            // Reconstruct path from goalV back to startV
            int cur = goalV;
            int guard = total + 2;
            while (cur >= 0 && guard-- > 0)
            {
                result.Add(cur < lanes ? _graph.EdgeLanes[cur].Id : _graph.Connectors[cur - lanes].Id);
                if (cur == startV && (!loop || result.Count > 1)) break;
                cur = _prev[cur];
            }
            if (cur != startV)
            {
                result.Clear();
                return false;
            }
            result.Reverse();
            for (int i = 0; i < result.Count; i++)
            {
                var lid = result[i];
                if (!lid.IsConnector && IsRestrictedLane(lid.Index, startDistrict, endDistrict))
                    extraPenalty += NoHeavyTrafficPenalty;
            }
            return true;
        }

        private void RelaxFromLane(int laneIdx, float du, RoadLaneAgents mask, int lanes,
            EntityId startDistrict, EntityId endDistrict)
        {
            var lane = _graph.EdgeLanes[laneIdx];
            // Outgoing connectors
            for (int c = _connHead[laneIdx]; c >= 0; c = _connNext[c])
            {
                var conn = _graph.Connectors[c];
                if ((conn.AllowedAgents & mask) == 0) continue;
                int v = lanes + c;
                float nd = du + conn.Length;
                if (nd < _dist[v])
                {
                    _dist[v] = nd;
                    _prev[v] = laneIdx;
                    HeapPush(v, nd);
                }
            }
            // Adjacent lane changes
            TryRelaxAdjacent(lane.LeftAdjacentLane, laneIdx, du, mask, lanes, startDistrict, endDistrict);
            TryRelaxAdjacent(lane.RightAdjacentLane, laneIdx, du, mask, lanes, startDistrict, endDistrict);
        }

        private void TryRelaxAdjacent(LaneId adj, int fromIdx, float du, RoadLaneAgents mask, int lanes,
            EntityId startDistrict, EntityId endDistrict)
        {
            if (!adj.IsValid || adj.IsConnector || adj.Index >= lanes) return;
            var other = _graph.EdgeLanes[adj.Index];
            if ((other.AllowedAgents & mask) == 0) return;
            float step = 4f + (IsRestrictedLane(adj.Index, startDistrict, endDistrict) ? NoHeavyTrafficPenalty : 0f);
            float nd = du + step;
            if (nd < _dist[adj.Index])
            {
                _dist[adj.Index] = nd;
                _prev[adj.Index] = fromIdx;
                HeapPush(adj.Index, nd);
            }
        }

        internal IReadOnlyList<LaneId> Route => _best;
        internal VehicleSimulationV2 Vehicles => _vehicles;

        // A route from a vehicle's pose to the nearest map gate, along any lane of the road it stands on.
        internal bool PlanExit(Vec3 position, VehicleRole role, RoadNetworkV2 roads, out float start, Vec3 forward = default, bool anyForwardLane = false)
        {
            start = 0;
            _best.Clear();
            var mask = Mask(role);
            if (!_vehicles.IsCurrent || !_graph.FindNearestLane(new Vec2(position.X, position.Z), mask, out var lane, out float s))
                return false;
            if (lane.IsConnector) { lane = _graph.Connectors[lane.Index].Outgoing; s = 0; }
            _graph.SampleLane(lane, s, out var onLane, out _);
            if (new Vec2(onLane.X - position.X, onLane.Z - position.Z).LengthSq > 64) return false;
            var here = _graph.EdgeLanes[lane.Index];
            float parameter = here.Geometry.ParameterAt(s);
            float best = float.PositiveInfinity;
            foreach (var a in _graph.EdgeLanes)
            {
                if (a.EdgeId != here.EdgeId || (a.AllowedAgents & mask) == 0) continue;
                float at = a.Geometry.DistanceAtParameter(parameter);
                if (at < 0) continue;
                if (forward.LengthSq > 0)
                {
                    a.Geometry.Sample(at, out _, out var direction);
                    if (Vec3.Dot(direction, forward) <= 0 || !anyForwardLane && a.Id != lane) continue;
                }
                foreach (var exit in _graph.EdgeLanes)
                {
                    if ((exit.AllowedAgents & mask) == 0 || !roads.TryGetNode(exit.ToNode, out var gate) || !gate.IsMapGate ||
                        !_graph.FindPath(a.Id, exit.Id, mask, _candidate, false)) continue;
                    float length = -at;
                    foreach (var step in _candidate)
                        length += step.IsConnector ? _graph.Connectors[step.Index].Length : _graph.EdgeLanes[step.Index].Length;
                    if (length >= best) continue;
                    best = length;
                    start = at;
                    _best.Clear();
                    _best.AddRange(_candidate);
                }
            }
            if (_best.Count == 0 && forward.LengthSq > 0)
                return anyForwardLane ? PlanExit(position, role, roads, out start)
                    : PlanExit(position, role, roads, out start, forward, true);
            return _best.Count > 0;
        }

        internal void HasMapGateLanes(RoadNetworkV2 roads, VehicleRole role, out bool hasEntry, out bool hasExit)
        {
            hasEntry = false;
            hasExit = false;
            if (roads == null || !_vehicles.IsCurrent) return;
            var mask = Mask(role);
            for (int i = 0; i < _graph.EdgeLanes.Count; i++)
            {
                var lane = _graph.EdgeLanes[i];
                if ((lane.AllowedAgents & mask) == 0) continue;
                if (!hasEntry && roads.TryGetNode(lane.FromNode, out var from) && from.IsMapGate) hasEntry = true;
                if (!hasExit && roads.TryGetNode(lane.ToNode, out var to) && to.IsMapGate) hasExit = true;
                if (hasEntry && hasExit) return;
            }
        }

        internal float PlanExitFromAccess(RoadAccessPoint from, VehicleRole role, RoadNetworkV2 roads, out float start)
        {
            start = 0f;
            _best.Clear();
            float best = float.PositiveInfinity;
            if (roads == null || !_vehicles.IsCurrent || !from.IsValid) return best;
            var mask = Mask(role);
            for (int i = 0; i < _graph.EdgeLanes.Count; i++)
            {
                var a = _graph.EdgeLanes[i];
                if (a.EdgeId != from.EdgeId || (a.AllowedAgents & mask) == 0) continue;
                float at = a.Geometry.DistanceAtGate(from.Distance);
                if (at < 0f) continue;
                for (int j = 0; j < _graph.EdgeLanes.Count; j++)
                {
                    var exit = _graph.EdgeLanes[j];
                    if ((exit.AllowedAgents & mask) == 0 || !roads.TryGetNode(exit.ToNode, out var gate) || !gate.IsMapGate ||
                        !_graph.FindPath(a.Id, exit.Id, mask, _candidate, false)) continue;
                    float length = -at;
                    for (int k = 0; k < _candidate.Count; k++)
                    {
                        var step = _candidate[k];
                        length += step.IsConnector ? _graph.Connectors[step.Index].Length : _graph.EdgeLanes[step.Index].Length;
                    }
                    if (length >= best) continue;
                    best = length;
                    start = at;
                    _best.Clear();
                    _best.AddRange(_candidate);
                }
            }
            return best;
        }

        internal float PlanEntryToAccess(RoadAccessPoint to, VehicleRole role, RoadNetworkV2 roads, out float start, out float end)
        {
            start = 0f;
            end = 0f;
            _best.Clear();
            float best = float.PositiveInfinity;
            if (roads == null || !_vehicles.IsCurrent || !to.IsValid) return best;
            var mask = Mask(role);
            for (int i = 0; i < _graph.EdgeLanes.Count; i++)
            {
                var entry = _graph.EdgeLanes[i];
                if ((entry.AllowedAgents & mask) == 0 || !roads.TryGetNode(entry.FromNode, out var gate) || !gate.IsMapGate) continue;
                float s = Math.Min(2f, entry.Length * 0.25f);
                Consider(entry.Id, s, to, mask, ref best, ref start, ref end);
            }
            return best;
        }

        internal EntityId DepartToExit(RoadAccessPoint from, VehicleRole role, RoadNetworkV2 roads, byte variant = 0)
        {
            if (PlanExit(from.RoadPoint, role, roads, out float start))
                return _vehicles.Spawn(role, _best, start, variant);
            return float.IsFinite(PlanExitFromAccess(from, role, roads, out start))
                ? _vehicles.Spawn(role, _best, start, variant) : default;
        }

        internal EntityId DepartFromEntry(RoadAccessPoint to, VehicleRole role, RoadNetworkV2 roads, byte variant = 0)
        {
            return float.IsFinite(PlanEntryToAccess(to, role, roads, out float start, out float end))
                ? _vehicles.Spawn(role, _best, start, variant, end) : default;
        }

        // A gate inside the junction trim can miss every service lane on a connected road.
        internal bool HasPatrolOrigin(RoadAccessPoint from)
        {
            if (!from.IsValid || !_vehicles.IsCurrent) return false;
            var lanes = _graph.EdgeLanes;
            for (int i = _graph.FirstLaneIndex(from.EdgeId); i < lanes.Count && lanes[i].EdgeId == from.EdgeId; i++)
            {
                var lane = lanes[i];
                if ((lane.AllowedAgents & Mask(VehicleRole.Emergency)) != 0 &&
                    lane.Geometry.DistanceAtGate(from.Distance) >= 0) return true;
            }
            return false;
        }

        internal float Plan(RoadAccessPoint from, RoadAccessPoint to, VehicleRole role, out float start, out float end)
        {
            start = end = 0;
            _best.Clear();
            float best = float.PositiveInfinity;
            if (!_vehicles.IsCurrent || !from.IsValid || !to.IsValid) return best;
            var mask = Mask(role);
            var lanes = _graph.EdgeLanes;
            for (int i = _graph.FirstLaneIndex(from.EdgeId); i < lanes.Count && lanes[i].EdgeId == from.EdgeId; i++)
            {
                var a = lanes[i];
                if ((a.AllowedAgents & mask) == 0) continue;
                float s = a.Geometry.DistanceAtGate(from.Distance);
                if (s >= 0) Consider(a.Id, s, to, mask, ref best, ref start, ref end);
            }
            return best;
        }

        // Plans from a vehicle's own pose; the nearest lane must lie under it (within 8 m), so a deleted road strands it.
        internal bool Redirect(EntityId vehicle, RoadAccessPoint destination, VehicleRole role)
        {
            if (!_vehicles.SampleVehiclePose(vehicle, out var position, out var forward, out _)) return false;
            _vehicles.ParkAtPose(vehicle, position, forward);
            return float.IsFinite(PlanFrom(position, destination, role, out float start, out float end)) &&
                _vehicles.UnparkAndRoute(vehicle, Route, start, end);
        }

        internal float PlanMoving(EntityId vehicle, RoadAccessPoint to, out float start, out float end)
        {
            start = end = 0;
            _best.Clear();
            float best = float.PositiveInfinity;
            if (to.IsValid && _vehicles.CanRedirect(vehicle) && _vehicles.TryGetVehicle(vehicle, out var car))
                Consider(car.CurrentLane, car.Distance, to, RoadLaneAgents.Service, ref best, ref start, ref end);
            return best;
        }

        internal float PlanFrom(Vec3 position, RoadAccessPoint to, VehicleRole role, out float start, out float end, Vec3 forward = default)
        {
            start = end = 0;
            _best.Clear();
            float best = float.PositiveInfinity;
            var mask = Mask(role);
            if (!_vehicles.IsCurrent || !to.IsValid || !_graph.FindNearestLane(new Vec2(position.X, position.Z), mask, out var lane, out float s))
                return best;
            if (lane.IsConnector) { lane = _graph.Connectors[lane.Index].Outgoing; s = 0; }
            _graph.SampleLane(lane, s, out var onLane, out var tangent);
            if (new Vec2(onLane.X - position.X, onLane.Z - position.Z).LengthSq > 64) return best;
            // Keep the arrival lane and let pathfinding handle legal lane changes and turns.
            if (Vec3.Dot(tangent, forward) > 0)
            {
                Consider(lane, s, to, mask, ref best, ref start, ref end);
                if (float.IsFinite(best)) return best;
            }
            var here = _graph.EdgeLanes[lane.Index];
            float parameter = here.Geometry.ParameterAt(s);
            var lanes = _graph.EdgeLanes;
            for (int i = _graph.FirstLaneIndex(here.EdgeId); i < lanes.Count && lanes[i].EdgeId == here.EdgeId; i++)
            {
                var a = lanes[i];
                if ((a.AllowedAgents & mask) == 0) continue;
                float at = a.Geometry.DistanceAtParameter(parameter);
                if (at < 0) continue;
                if (forward.LengthSq > 0)
                {
                    if (a.Id == lane) continue;
                    a.Geometry.Sample(at, out _, out var direction);
                    if (Vec3.Dot(direction, forward) <= 0) continue;
                }
                Consider(a.Id, at, to, mask, ref best, ref start, ref end);
            }
            if (forward.LengthSq > 0 && !float.IsFinite(best))
                return PlanFrom(position, to, role, out start, out end);
            return best;
        }

        private static RoadLaneAgents Mask(VehicleRole role) => role == VehicleRole.Freight ? RoadLaneAgents.Freight : RoadLaneAgents.Service;

        private void Consider(LaneId a, float s, RoadAccessPoint to, RoadLaneAgents mask, ref float best, ref float start, ref float end)
        {
            bool avoidHeavy = mask == RoadLaneAgents.Freight && HasNoHeavyTrafficDistrict();
            EntityId startDistrict = default, endDistrict = default;
            if (avoidHeavy)
            {
                _graph.SampleLane(a, s, out var startPos, out _);
                startDistrict = DistrictAt(startPos);
                endDistrict = DistrictAt(to.RoadPoint);
            }
            var lanes = _graph.EdgeLanes;
            for (int laneIndex = _graph.FirstLaneIndex(to.EdgeId);
                laneIndex < lanes.Count && lanes[laneIndex].EdgeId == to.EdgeId;
                laneIndex++)
            {
                var b = lanes[laneIndex];
                if ((b.AllowedAgents & mask) == 0) continue;
                float t = b.Geometry.DistanceAtGate(to.Distance);
                if (t < 0) continue;
                float penalty = 0f;
                bool found = avoidHeavy
                    ? FindFreightPathAvoidingNoHeavyTraffic(a, b.Id, mask, startDistrict, endDistrict, _candidate, a == b.Id && t < s, out penalty)
                    : _graph.FindPath(a, b.Id, mask, _candidate, a == b.Id && t < s);
                if (!found) continue;
                float length = t - s + penalty;
                for (int i = 0; i < _candidate.Count - 1; i++)
                {
                    var lane = _candidate[i];
                    length += lane.IsConnector ? _graph.Connectors[lane.Index].Length : _graph.EdgeLanes[lane.Index].Length;
                }
                if (length >= best) continue;
                best = length;
                start = s;
                end = t;
                _best.Clear();
                _best.AddRange(_candidate);
            }
        }

        internal EntityId Depart(RoadAccessPoint from, RoadAccessPoint to, VehicleRole role, byte variant = 0)
        {
            return float.IsFinite(Plan(from, to, role, out float start, out float end))
                ? _vehicles.Spawn(role, _best, start, variant, end) : default;
        }

        internal bool Arrived(ref EntityId vehicle)
        {
            if (!vehicle.IsValid || !_vehicles.TryGetVehicle(vehicle, out var agent) || agent.Active) return false;
            _vehicles.Despawn(vehicle);
            vehicle = default;
            return true;
        }
    }

    public sealed class FarmShipment
    {
        public EntityId Id { get; internal set; }
        public int Units { get; internal set; }
        public int CompletedLegs { get; internal set; }
        public EntityId Truck { get; internal set; }
        public bool Delivered => CompletedLegs == 3;
        internal EntityId[] Sites;
        internal Vec3 LoadingPosition, LoadingForward;
        internal float LoadingSeconds, Retry;
        internal bool Returning, Loading;
        internal EntityId RedirectTarget;
        public bool IsDockingAtCommercial { get; internal set; }
    }

    public sealed class FarmLogisticsV2
    {
        private readonly BuildingManagerV2 _buildings;
        private readonly AccessTrips _trips;
        private readonly EntityPool<FarmShipment> _pool = new EntityPool<FarmShipment>();
        private readonly List<FarmShipment> _pending = new List<FarmShipment>();
        private readonly List<EntityId> _scan = new List<EntityId>();
        /// <summary>iPhone 11 budget for simultaneous freight trucks.</summary>
        public const int MaxTrucks = 16;
        public const int UnitsPerHarvest = 10;
        public int PendingCount => _pending.Count;
        internal IReadOnlyList<FarmShipment> Active => _pending;
        public int DeliveredShipments { get; private set; }
        public int DeliveredUnits { get; private set; }
        public FarmLogisticsV2(BuildingManagerV2 buildings, LaneGraph graph, VehicleSimulationV2 vehicles)
        { _buildings = buildings; _trips = new AccessTrips(graph, vehicles, buildings.Districts); }

        private static bool IsMarketDestination(BuildingModel model) =>
            model == BuildingModel.Market || BuildingRules.IsVietnamCommercial(model);

        public FarmShipment Ship(EntityId farm, EntityId warehouse, EntityId mill, EntityId market, int units)
        {
            if (units <= 0 || !Site(farm, BuildingModel.RiceFarm) || !Site(warehouse, BuildingModel.FarmWarehouse) ||
                !Site(mill, BuildingModel.RiceMill) ||
                !(_buildings.TryGet(market, out var marketB) && IsMarketDestination(marketB.Model) && Access(marketB).IsValid)) return null;
            var shipment = new FarmShipment { Sites = new[] { farm, warehouse, mill, market }, Units = units };
            shipment.Id = _pool.Allocate(shipment);
            _pending.Add(shipment);
            return shipment;
        }

        /// <summary>
        /// Starts one harvest delivery (farm, warehouse, mill, market) for every rice farm that has no truck on the road yet.
        /// Uses the first reachable warehouse, mill and market. Returns how many deliveries started.
        /// </summary>
        public int DispatchHarvest()
        {
            _scan.Clear();
            _buildings.CopyIds(_scan);
            EntityId warehouse = default, mill = default, market = default;
            foreach (var id in _scan)
            {
                if (!_buildings.TryGet(id, out var b) || _buildings.IsRuined(in b) || b.ParentBuildingId.IsValid) continue;
                if (!warehouse.IsValid && b.Model == BuildingModel.FarmWarehouse && Access(b).IsValid) warehouse = id;
                else if (!mill.IsValid && b.Model == BuildingModel.RiceMill && Access(b).IsValid) mill = id;
                else if (!market.IsValid && IsMarketDestination(b.Model) && Access(b).IsValid) market = id;
            }
            if (!warehouse.IsValid || !mill.IsValid || !market.IsValid) return 0;
            int started = 0;
            foreach (var id in _scan)
            {
                if (_pending.Count >= MaxTrucks) break;
                if (!_buildings.TryGet(id, out var b) || b.Model != BuildingModel.RiceFarm || b.Type == CellType.FarmField ||
                    b.Collapsed || b.ParentBuildingId.IsValid || HasPending(id)) continue;
                if (Ship(id, warehouse, mill, market, UnitsPerHarvest) != null) started++;
            }
            return started;
        }

        private bool HasPending(EntityId farm)
        {
            for (int i = 0; i < _pending.Count; i++)
                if (_pending[i].Sites[0] == farm) return true;
            return false;
        }

        private bool Site(EntityId id, BuildingModel model) => _buildings.TryGet(id, out var b) && b.Model == model && !_buildings.IsRuined(in b) && Access(b).IsValid;

        private RoadAccessPoint Access(in BuildingEntity b) => b.Access.IsValid ? b.Access :
            _buildings.FindNearbyRoadAccess(new Vec2(b.Position.X, b.Position.Z), 32);

        internal void RedirectToMovedBuilding(EntityId id)
        {
            foreach (var shipment in _pending)
            {
                if (!shipment.Truck.IsValid || shipment.Loading) continue;
                var destination = shipment.Returning || shipment.Delivered ? shipment.Sites[0] : shipment.Sites[shipment.CompletedLegs + 1];
                if (destination != id) continue;
                shipment.RedirectTarget = id;
                shipment.Retry = 0f;
            }
        }

        public void Step(float dt = .1f)
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                var shipment = _pending[i];
                if (!_buildings.TryGet(shipment.Sites[0], out var farm))
                {
                    Finish(i, shipment);
                    continue;
                }
                if (!shipment.Truck.IsValid)
                {
                    if ((shipment.Retry -= dt) <= 0 && _buildings.TryGet(shipment.Sites[1], out var warehouse))
                    {
                        shipment.Retry = 2;
                        shipment.Truck = _trips.Depart(Access(farm), Access(warehouse), VehicleRole.Freight,
                            VehicleScaleCatalog.FreightVariant(shipment.Id.Index % 2 == 0 ? VehicleModelKind.BoxTruck : VehicleModelKind.Pickup));
                    }
                    continue;
                }
                if (shipment.RedirectTarget.IsValid)
                {
                    if (!_buildings.TryGet(shipment.RedirectTarget, out var target))
                    {
                        shipment.RedirectTarget = default;
                        continue;
                    }
                    if ((shipment.Retry -= dt) <= 0f)
                    {
                        shipment.Retry = 2f;
                        if (_trips.Redirect(shipment.Truck, Access(target), VehicleRole.Freight))
                            shipment.RedirectTarget = default;
                    }
                    continue;
                }
                if (!_trips.Vehicles.TryGetVehicle(shipment.Truck, out var truck) || truck.Active && !truck.Parked) continue;
                if (shipment.Returning)
                {
                    Finish(i, shipment);
                    continue;
                }
                if (!truck.Parked)
                {
                    _trips.Vehicles.SampleVehiclePose(shipment.Truck, out shipment.LoadingPosition, out shipment.LoadingForward, out _);
                    if (shipment.CompletedLegs == 2 && _buildings.TryGet(shipment.Sites[3], out var commercialDest) &&
                        BuildingRules.IsVietnamCommercial(commercialDest.Model))
                    {
                        VietnamCommercialLayout.ComputeDeliveryDockPose(commercialDest, out _, out var dockPos, out var dockFwd);
                        _trips.Vehicles.ParkAtPose(shipment.Truck, dockPos, dockFwd);
                        shipment.IsDockingAtCommercial = true;
                    }
                    else
                    {
                        var curb = new Vec3(shipment.LoadingForward.Z, 0, -shipment.LoadingForward.X) * 2;
                        _trips.Vehicles.ParkAtPose(shipment.Truck, shipment.LoadingPosition + curb, shipment.LoadingForward);
                        shipment.IsDockingAtCommercial = false;
                    }
                    shipment.Loading = true;
                    shipment.LoadingSeconds = 3;
                }
                if (shipment.Loading)
                {
                    if ((shipment.LoadingSeconds -= dt) > 0) continue;
                    shipment.Loading = false;
                    shipment.IsDockingAtCommercial = false;
                    shipment.Retry = 0;
                    if (++shipment.CompletedLegs == 3)
                    {
                        DeliveredShipments++;
                        DeliveredUnits += shipment.Units;
                    }
                }
                if ((shipment.Retry -= dt) > 0) continue;
                shipment.Retry = 2;
                bool home = shipment.Delivered || !_buildings.TryGet(shipment.Sites[shipment.CompletedLegs + 1], out _);
                var destination = home ? farm : _buildings.GetSimulationRef(shipment.Sites[shipment.CompletedLegs + 1]);
                if (float.IsFinite(_trips.PlanFrom(shipment.LoadingPosition, Access(destination), VehicleRole.Freight,
                        out float start, out float end)) && _trips.Vehicles.UnparkAndRoute(shipment.Truck, _trips.Route, start, end))
                    shipment.Returning = home;
            }
        }

        private void Finish(int index, FarmShipment shipment)
        {
            _trips.Vehicles.Despawn(shipment.Truck);
            _pending.RemoveAt(index);
            _pool.Release(shipment.Id);
            shipment.Truck = default;
        }
    }

    public sealed class HarborDockV2
    {
        public EntityId TerminalId { get; }
        public RoadAccessPoint Road { get; }
        public Vec3 Land { get; }
        public Vec3 Berth { get; }
        public Vec3 Offshore { get; }
        public Vec3 ExportGate { get; }
        public Vec3 Waterward { get; }
        public Vec3 QuayForward { get; }
        internal readonly Vec3[] ExportCourse;
        private readonly float[] _distanceToHorizon;
        private readonly int _exportGateIndex;
        private HarborDockV2(RoadAccessPoint road, Vec3 land, Vec3 berth, Vec3 offshore,
            Vec3[] exportCourse = null, Vec3 exportGate = default, EntityId terminalId = default,
            Vec3 waterward = default, Vec3 quayForward = default, int exportGateIndex = 0)
        {
            TerminalId = terminalId;
            Road = road;
            Land = land;
            Berth = berth;
            Offshore = offshore;
            ExportCourse = exportCourse;
            ExportGate = exportGate;
            _exportGateIndex = exportGateIndex;
            if (exportCourse != null)
            {
                _distanceToHorizon = new float[exportCourse.Length - exportGateIndex];
                for (int i = _distanceToHorizon.Length - 2; i >= 0; i--)
                    _distanceToHorizon[i] = _distanceToHorizon[i + 1] +
                        Vec3.Distance(exportCourse[exportGateIndex + i], exportCourse[exportGateIndex + i + 1]);
            }
            if (waterward.LengthSq <= 1e-6f)
            {
                var dir = new Vec2(berth.X - land.X, berth.Z - land.Z).Normalized;
                waterward = dir.LengthSq > 1e-6f ? new Vec3(dir.X, 0, dir.Z) : new Vec3(0, 0, 1);
            }
            Waterward = waterward;
            QuayForward = quayForward.LengthSq > 1e-6f ? quayForward : new Vec3(waterward.Z, 0, -waterward.X);
        }

        internal const float NavigationDepth = 2.5f;

        internal float ExteriorFade(Vec3 position, int waypoint, bool approaching)
        {
            if (_distanceToHorizon == null)
            {
                float legacyFadeLength = Math.Clamp(Vec3.Distance(Berth, Offshore), 1f, 48f);
                return Math.Clamp(Vec3.Distance(position, Offshore) / legacyFadeLength, 0f, 1f);
            }
            int outerPoint = approaching ? waypoint + 1 : waypoint;
            if (outerPoint <= _exportGateIndex) return 1f;
            if (outerPoint >= ExportCourse.Length) return 0f;
            float remaining = _distanceToHorizon[outerPoint - _exportGateIndex] +
                Vec3.Distance(position, ExportCourse[outerPoint]);
            float fadeLength = Math.Clamp(_distanceToHorizon[0], 1f, 150f);
            return Math.Clamp(remaining / fadeLength, 0f, 1f);
        }

        // A broad beach can put navigable depth 55 m beyond the passenger quay at Lang Co.
        internal static float ChannelReach(in BuildingEntity building) =>
            building.Model == BuildingModel.Harbor && building.Width == BuildingManagerV2.ExpandedSite(building.Model).Width
                ? 60f : 44f;

        internal static bool TryFindChannel(ContinuousHeightmap terrain, Vec2 shore, Vec2 outward, out Vec2 berth,
            float preferredOffset = 2f, float maximumOffset = 44f)
        {
            float start = Math.Max(2f, preferredOffset);
            for (float d = start; d <= maximumOffset; d += 2f)
            {
                if (TryAt(d, out berth)) return true;
            }
            if (start > 2f)
            {
                for (float d = start - 2f; d >= 2f; d -= 2f)
                {
                    if (TryAt(d, out berth)) return true;
                }
            }
            berth = default;
            return false;

            bool TryAt(float d, out Vec2 candidate)
            {
                candidate = shore + outward * d;
                var approach = candidate + outward * 8;
                if (!Inside(terrain, approach) || !Inside(terrain, candidate)) return false;
                if (!Navigable(terrain, candidate, approach)) return false;
                if (terrain.TerrainRevision == RealTerrainCatalog.Revision)
                {
                    bool water = false;
                    for (float along = 2f; along < d; along += 2f)
                    {
                        var sample = shore + outward * along;
                        if (!terrain.IsLand(sample.X, sample.Z)) water = true;
                        else if (water) return false;
                    }
                }
                var port = candidate + outward.PerpLeft * 3;
                var starboard = candidate + outward.PerpRight * 3;
                return Navigable(terrain, port, starboard);
            }
        }

        private static bool Inside(ContinuousHeightmap terrain, Vec2 p) =>
            p.X >= 0 && p.Z >= 0 && p.X <= terrain.WorldSize && p.Z <= terrain.WorldSize;

        public static HarborDockV2 Place(ContinuousHeightmap terrain, RoadAccessPoint road, Vec2 land, Vec2 berth, Vec2 offshore)
        {
            if (!road.IsValid || !float.IsFinite(land.LengthSq + berth.LengthSq + offshore.LengthSq) ||
                !Inside(land) || !Inside(berth) || !Inside(offshore) ||
                !terrain.IsLand(land.X, land.Z) || terrain.WaterDepth(berth.X, berth.Z) <= 0 ||
                !Navigable(terrain, berth, offshore)) return null;
            return new HarborDockV2(road, new Vec3(land.X, terrain.SampleHeight(land.X, land.Z), land.Z),
                new Vec3(berth.X, 0, berth.Z), new Vec3(offshore.X, 0, offshore.Z));

            bool Inside(Vec2 p) => p.X >= 0 && p.Z >= 0 && p.X <= terrain.WorldSize && p.Z <= terrain.WorldSize;
        }

        internal static HarborDockV2 FromTerminal(BuildingManagerV2 buildings, EntityId terminal, HarborDockV2 previous = null)
        {
            if (!buildings.TryGet(terminal, out var b) || !b.Access.IsValid || !buildings.Roads.TryGetEdge(b.Access.EdgeId, out _) ||
                !BuildingRules.IsMarinePort(b.Model) && b.Model != BuildingModel.Harbor) return null;
            var land = new Vec2(b.Position.X, b.Position.Z);
            var waterward = new Vec2(b.Access.OutwardNormal.X, b.Access.OutwardNormal.Z).Normalized;
            if (waterward.LengthSq == 0) return null;
            var waterward3 = new Vec3(waterward.X, 0, waterward.Z);
            var quayForward3 = new Vec3(waterward.Z, 0, -waterward.X);
            if (buildings.Terrain.TerrainRevision != 0)
            {
                var shore = land + waterward * b.Footprint.HalfDepth;
                float preferred = b.Model == BuildingModel.CargoPort ? 14f : 10f;
                if (!TryFindChannel(buildings.Terrain, shore, waterward, out var berth, preferred, ChannelReach(b))) return null;
                if (b.Model == BuildingModel.CargoPort)
                {
                    if (previous != null && previous.TerminalId == terminal && previous.Road.Equals(b.Access) &&
                        Vec3.DistanceSq(previous.Land, b.Position) == 0 && Vec3.DistanceSq(previous.Berth, OnWater(berth)) == 0)
                        return previous;
                    if (!TryCourse(buildings.Terrain, berth, null, out var course, out int gateIndex)) return null;
                    var gate = course[gateIndex];
                    if (buildings.Terrain.TerrainRevision != RealTerrainCatalog.Revision)
                        course = ExtendExportCourse(buildings.Terrain, course, gate);
                    return new HarborDockV2(b.Access, b.Position, OnWater(berth), course[course.Length - 1], course, gate,
                        terminal, waterward3, quayForward3, gateIndex);
                }
                return new HarborDockV2(b.Access, b.Position, OnWater(berth), OnWater(berth + waterward * 8),
                    null, default, terminal, waterward3, quayForward3);
            }
            float reach = Math.Max(b.Width, b.Depth) + 20;
            for (float distance = 2; distance <= reach; distance += 2)
            {
                var berth = land + waterward * distance;
                var dock = Place(buildings.Terrain, b.Access, land, berth, berth + waterward * 6);
                if (dock != null)
                    return new HarborDockV2(dock.Road, dock.Land, dock.Berth, dock.Offshore, null, default,
                        terminal, waterward3, quayForward3);
            }
            return null;
        }

        private const int OutsideVesselStep = 16;
        private const int OutsideVesselSteps = 40;

        private static Vec3[] ExtendExportCourse(ContinuousHeightmap terrain, Vec3[] course, Vec3 gate)
        {
            var extended = new List<Vec3>(course.Length + OutsideVesselSteps);
            extended.AddRange(course);
            var from = gate;
            for (int step = 1; step <= OutsideVesselSteps; step++)
            {
                if (!TryOutsideVesselStep(terrain, gate, from, step, out var next)) break;
                extended.Add(next);
                from = next;
            }
            return extended.ToArray();
        }

        private static bool TryOutsideVesselStep(ContinuousHeightmap terrain, Vec3 gate, Vec3 from, int step, out Vec3 point)
        {
            float size = terrain.WorldSize;
            var heading = gate.X <= 0 ? new Vec3(-1, 0, 0) : gate.X >= size ? new Vec3(1, 0, 0) :
                gate.Z <= 0 ? new Vec3(0, 0, -1) : new Vec3(0, 0, 1);
            var spec = terrain.SourceMap;
            bool eastWest = MapGenerator.RiverRunsEastWest(spec);
            point = gate + heading * (step * OutsideVesselStep);
            if ((eastWest ? heading.X != 0 : heading.Z != 0) && MapGenerator.BackdropLand(spec, gate.Z / 4) > .5f)
            {
                float gateAlong = (eastWest ? gate.X : gate.Z) / 4f;
                float along = (eastWest ? point.X : point.Z) / 4f;
                float gateOffset = (eastWest ? gate.Z : gate.X) - 4 * MapGenerator.V2RiverCenter(spec, gateAlong);
                float lateral = 4 * MapGenerator.V2RiverCenter(spec, along) + gateOffset * Math.Max(0, 1 - step / 4f);
                point = eastWest ? new Vec3(point.X, 0, lateral) : new Vec3(lateral, 0, point.Z);
            }

            // Never use a point or a chord that cuts across the meandering bank.
            for (int sample = 1; sample <= 8; sample++)
            {
                var p = Vec3.Lerp(from, point, sample / 8f);
                float edge = terrain.SampleHeight(Math.Clamp(p.X, 0, size), Math.Clamp(p.Z, 0, size));
                if (MapGenerator.OutsideHeight(spec, p.X, p.Z, edge) > -NavigationDepth) return false;
            }
            return true;
        }

        internal static bool TryPlanFerry(BuildingManagerV2 buildings, IReadOnlyList<SavedId> stops, List<HarborDockV2> berths) =>
            TryFerryBerths(buildings, stops, berths) && TryFerryCourses(buildings.Terrain, berths, null);

        internal static bool TryFerryBerths(BuildingManagerV2 buildings, IReadOnlyList<SavedId> stops, List<HarborDockV2> berths)
        {
            berths.Clear();
            if (stops == null || stops.Count < 2) return false;
            foreach (var stop in stops)
            {
                var dock = FromTerminal(buildings, stop.Value);
                if (dock == null) return false;
                berths.Add(dock);
            }
            return true;
        }

        internal static bool TryFerryCourses(ContinuousHeightmap terrain, List<HarborDockV2> berths, List<Vec3[]> courses)
        {
            courses?.Clear();
            for (int i = 1; i < berths.Count; i++)
            {
                var a = berths[i - 1].Berth;
                var b = berths[i].Berth;
                if (!TryCourse(terrain, new Vec2(a.X, a.Z), new Vec2(b.X, b.Z), out var course)) return false;
                courses?.Add(course);
            }
            return true;
        }

        internal static bool Navigable(ContinuousHeightmap terrain, Vec2 from, Vec2 to)
        {
            if (!Inside(terrain, from) || !Inside(terrain, to)) return false;
            float length = (to - from).Length;
            int steps = Math.Max(1, (int)Math.Ceiling(length / (terrain.VertexSpacing * .5f)));
            for (int i = 0; i <= steps; i++)
            {
                var p = Vec2.Lerp(from, to, i / (float)steps);
                if (terrain.WaterDepth(p.X, p.Z) < NavigationDepth) return false;
            }
            return true;
        }
        private static Vec3 OnWater(Vec2 p) => new Vec3(p.X, 0, p.Z);

        // Build a course only on route changes or dispatch. Agents follow the cached waypoints.
        internal static bool TryCourse(ContinuousHeightmap terrain, Vec2 from, Vec2? to, out Vec3[] course) =>
            TryCourse(terrain, from, to, out course, out _);

        internal static bool TryCourse(ContinuousHeightmap terrain, Vec2 from, Vec2? to, out Vec3[] course, out int gateIndex)
        {
            course = null;
            gateIndex = -1;
            if (to.HasValue && Navigable(terrain, from, to.Value)) return true;
            if (terrain.TerrainRevision == 0 || !Inside(terrain, from)) return false;
            bool realExport = !to.HasValue && terrain.TerrainRevision == RealTerrainCatalog.Revision;
            int innerSize = (terrain.VertexResolution + 1) / 2;
            float step = terrain.WorldSize / (innerSize - 1);
            // Give the course room to follow a river bend outside the playable square.
            const float outsideReach = 320f;
            int margin = realExport ? (int)Math.Ceiling(outsideReach / step) : 0;
            int n = innerSize + margin * 2;
            var previous = new int[n * n];
            Array.Fill(previous, -2);
            var queue = new int[previous.Length];
            int head = 0, tail = 0;
            int startX = (int)MathF.Round(from.X / step) + margin, startZ = (int)MathF.Round(from.Z / step) + margin;
            for (int x = Math.Max(margin, startX - 1); x <= Math.Min(n - margin - 1, startX + 1); x++)
            for (int z = Math.Max(margin, startZ - 1); z <= Math.Min(n - margin - 1, startZ + 1); z++)
                if (Navigable(terrain, from, GridPoint(x, z)))
                {
                    int entry = x * n + z;
                    previous[entry] = -1;
                    queue[tail++] = entry;
                }

            while (head < tail)
            {
                int index = queue[head++];
                int x = index / n, z = index % n;
                Vec2 point = GridPoint(x, z);
                bool outside = realExport && !Inside(terrain, point);
                bool exit = x == 0 || z == 0 || x == n - 1 || z == n - 1;
                if (to.HasValue ? (to.Value - point).LengthSq <= 4 * step * step && Navigable(terrain, point, to.Value) :
                    exit && (realExport ? IsThroughWater(point) : TryOutsideVesselStep(terrain, OnWater(point), OnWater(point), 1, out _)))
                {
                    var backward = new List<Vec3>();
                    if (to.HasValue) backward.Add(OnWater(to.Value));
                    while (index >= 0)
                    {
                        backward.Add(OnWater(GridPoint(index / n, index % n)));
                        index = previous[index];
                    }
                    backward.Add(OnWater(from));
                    backward.Reverse();
                    int gate = backward.Count - 1;
                    if (realExport)
                        for (int i = backward.Count - 2; i >= 0; i--)
                            if (Inside(terrain, XZ(backward[i])))
                            {
                                gate = i;
                                break;
                            }

                    // Keep the crossing at the playable boundary as a distinct waypoint.
                    int count = 1;
                    gateIndex = gate == 0 ? 0 : -1;
                    for (int anchor = 0, next = 1; next < backward.Count;)
                    {
                        int last = next++;
                        while (last != gate && next < backward.Count &&
                            CanSail(XZ(backward[anchor]), XZ(backward[next]))) last = next++;
                        anchor = last;
                        if (anchor == gate && !to.HasValue) gateIndex = count;
                        backward[count++] = backward[last];
                    }
                    course = backward.GetRange(0, count).ToArray();
                    return true;
                }

                for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    int nextX = x + dx, nextZ = z + dz;
                    if ((uint)nextX >= n || (uint)nextZ >= n || (dx == 0 && dz == 0)) continue;
                    int next = nextX * n + nextZ;
                    if (previous[next] != -2) continue;
                    Vec2 destination = GridPoint(nextX, nextZ);
                    if (outside && Inside(terrain, destination) || !CanSail(point, destination)) continue;
                    previous[next] = index;
                    queue[tail++] = next;
                }
            }
            return false;

            bool IsThroughWater(Vec2 point)
            {
                terrain.SampleSurroundings(point.X, point.Z, out var water, out _);
                return water is WaterKind.River or WaterKind.Sea;
            }

            Vec2 GridPoint(int x, int z) => new Vec2((x - margin) * step, (z - margin) * step);
            static Vec2 XZ(Vec3 p) => new Vec2(p.X, p.Z);

            bool CanSail(Vec2 a, Vec2 b)
            {
                if (Inside(terrain, a) && Inside(terrain, b)) return Navigable(terrain, a, b);
                if (!realExport) return false;
                int samples = Math.Max(1, (int)Math.Ceiling((b - a).Length / 2f));
                for (int i = 0; i <= samples; i++)
                {
                    var p = a + (b - a) * (i / (float)samples);
                    if (Inside(terrain, p))
                    {
                        if (terrain.WaterDepth(p.X, p.Z) < NavigationDepth) return false;
                    }
                    else if (terrain.SampleSurroundings(p.X, p.Z, out var water, out bool inSource) > -NavigationDepth ||
                        !inSource || water == WaterKind.Land)
                        return false;
                }
                return true;
            }
        }
    }

    public enum VesselVoyagePhase : byte
    {
        Approaching,
        Docking,
        Loading,
        Undocking,
        Departing,
        Completed
    }

    public struct CraneTransferState
    {
        public bool Active;
        public int ContainerIndex;
        public float Phase;
        public bool Carrying;
        public float Trolley01;
        public float Hoist01;
        public float Sway;
        internal bool HandedOver;
        internal float StartDelay;
    }

    public sealed class FreightLogisticsV2
    {
        public const int MaxPortCranes = 3;
        internal const float ShipCruiseSpeed = 10f;
        internal const float ShipDockingSeconds = 2.5f;
        internal const float ShipUndockingSeconds = 3.0f;
        internal const float CraneCycleSeconds = 3.2f;

        public sealed class Export
        {
            public int Units { get; internal set; }
            public bool Loaded { get; internal set; }
            public bool Exported { get; internal set; }
            public EntityId Train { get; internal set; }
            public Vec3 VesselPosition { get; internal set; }
            public VesselVoyagePhase Phase { get; internal set; }
            public bool IsImport { get; internal set; }
            public bool IsHighwayGate { get; internal set; }
            public int TransferredContainers { get; internal set; }
            public int DeckContainers { get; internal set; }
            public bool IsDockedAtBerth => Dock != null && !IsFerry && Phase == VesselVoyagePhase.Loading;
            public EntityId TerminalId => Dock?.TerminalId ?? default;
            internal int ClaimedContainers, FareSubsidy;
            internal EntityId SubsidyDistrict;
            internal float PhaseTimer;
            internal Vec3 PhaseStartForward, AlignedQuayForward;
            internal Vec3 CurrentForward;
            internal readonly CraneTransferState[] Cranes = new CraneTransferState[MaxPortCranes];
            internal EntityId Factory, Truck, RailExit, CommercialTarget, RedirectTarget;
            internal int ForestCell = -1;
            internal float WoodTripTime;
            internal bool CarriesWood => ForestCell >= 0;
            internal Vec3 LoadingPosition, LoadingForward;
            internal float LoadingSeconds, ReturnRetry, FactoryDockSeconds;
            internal bool Unloading, Returned, Returning, DockingAtCommercial, DockingAtFactory;
            public bool IsDockingAtCommercial => DockingAtCommercial;
            public bool IsCommercialDelivery => CommercialTarget.IsValid;
            public bool IsDockingAtFactory => DockingAtFactory;
            internal RailStationAccess Station;
            internal HarborDockV2 Dock;
            public bool IsFerry { get; internal set; }
            public bool IsOnWater => Dock != null && !Exported && (IsFerry || Loaded || Phase != VesselVoyagePhase.Completed);
            public float HorizonFade => IsFerry || Dock == null ? 1f : Phase switch
            {
                VesselVoyagePhase.Approaching => Dock.ExteriorFade(VesselPosition, Waypoint, true),
                VesselVoyagePhase.Departing => Dock.ExteriorFade(VesselPosition, Waypoint, false),
                VesselVoyagePhase.Completed => 0f,
                _ => 1f
            };
            public Vec3 VesselForward => CurrentForward.LengthSq > 1e-6f ? CurrentForward :
                (Destination - VesselPosition).Normalized;
            public CraneTransferState GetCraneState(int index) =>
                (uint)index < MaxPortCranes ? Cranes[index] : default;
            internal Vec3 Destination;
            internal Vec3[] Course;
            internal int Waypoint, WaypointStep;
        }

        private sealed class FerryService
        {
            internal readonly List<HarborDockV2> Berths = new List<HarborDockV2>();
            internal readonly List<Vec3[]> Courses = new List<Vec3[]>();
            internal Export Voyage;
            internal int Stop;
            internal int Direction = 1;
            internal bool Seen;
        }

        private readonly Dictionary<EntityId, FerryService> _ferries = new Dictionary<EntityId, FerryService>();
        private readonly List<HarborDockV2> _candidateBerths = new List<HarborDockV2>();
        private readonly List<Vec3[]> _candidateCourses = new List<Vec3[]>();
        private int _ferryWaterVersion = -1, _cargoWaterVersion = -1;
        private readonly List<EntityId> _staleFerries = new List<EntityId>();
        private TransitSystemV2 _transit;
        internal Action<Export, HarborDockV2, HarborDockV2, int> LoadFerry;
        internal Action<Export> DeliverFerry;
        private (int Routes, int Buildings, int Terrain, int Roads) _ferryVersion = (-1, -1, -1, -1);

        internal void ServeFerryRoutes(TransitSystemV2 transit) => _transit = transit;

        private bool SameWater(ref int validatedVersion)
        {
            int current = _buildings.Terrain.WaterVersion;
            bool unchanged = current == validatedVersion;
            validatedVersion = current;
            return unchanged;
        }

        private void UpdateFerryRoutes()
        {
            if (_transit == null) return;
            var version = (_transit.Version, _buildings.Version, _buildings.Terrain.Version, _buildings.Roads.Version);
            if (version != _ferryVersion)
            {
                int previousTerrainVersion = _ferryVersion.Terrain;
                bool sameWater = SameWater(ref _ferryWaterVersion);
                _ferryVersion = version;
                foreach (var service in _ferries.Values) service.Seen = false;
                foreach (var route in _transit.Routes)
                {
                    if (route.Mode != (int)TransitModeV2.Ferry ||
                        !HarborDockV2.TryFerryBerths(_buildings, route.Stops, _candidateBerths)) continue;
                    _ferries.TryGetValue(route.Id.Value, out var service);
                    bool unchanged = service != null && version.Item3 == previousTerrainVersion &&
                        service.Berths.Count == _candidateBerths.Count;
                    for (int i = 0; unchanged && i < _candidateBerths.Count; i++)
                        unchanged = Vec3.DistanceSq(service.Berths[i].Berth, _candidateBerths[i].Berth) == 0;
                    // Recheck local water changes at the same refresh as before, without restarting a valid voyage.
                    if ((!unchanged || !sameWater) &&
                        !HarborDockV2.TryFerryCourses(_buildings.Terrain, _candidateBerths, _candidateCourses)) continue;
                    if (service == null)
                    {
                        service = new FerryService();
                        _ferries.Add(route.Id.Value, service);
                    }
                    service.Seen = true;
                    if (unchanged) continue;
                    _active.Remove(service.Voyage);
                    service.Voyage = null;
                    service.Stop = 0;
                    service.Direction = 1;
                    service.Berths.Clear();
                    service.Berths.AddRange(_candidateBerths);
                    service.Courses.Clear();
                    service.Courses.AddRange(_candidateCourses);
                }
                _candidateCourses.Clear();
                _staleFerries.Clear();
                foreach (var pair in _ferries)
                {
                    if (pair.Value.Seen) continue;
                    _active.Remove(pair.Value.Voyage);
                    _staleFerries.Add(pair.Key);
                }
                foreach (var id in _staleFerries) _ferries.Remove(id);
            }

            foreach (var pair in _ferries)
            {
                var service = pair.Value;
                if (service.Voyage != null && !service.Voyage.Exported) continue;
                int next = service.Stop + service.Direction;
                if (next < 0 || next >= service.Berths.Count)
                {
                    service.Direction = -service.Direction;
                    next = service.Stop + service.Direction;
                }
                service.Voyage ??= new Export { IsFerry = true, Loaded = true };
                var from = service.Berths[service.Stop];
                var to = service.Berths[next];
                LaunchFerry(service.Voyage, from, to, service.Courses[Math.Min(next, service.Stop)], service.Direction);
                LoadFerry?.Invoke(service.Voyage, from, to, _transit.GetRouteTicketPrice(pair.Key));
                service.Stop = next;
            }
        }

        private const float TransferSeconds = 3;
        private readonly AccessTrips _trips;
        private readonly RailNetworkV2 _rail;
        internal Func<EntityId, EntityId> StationNode { get; set; }
        private readonly List<EntityId> _railNodes = new List<EntityId>();
        private readonly BuildingManagerV2 _buildings;
        private readonly List<Export> _active = new List<Export>();
        public IReadOnlyList<Export> Active => _active;
        public int ExportedUnits { get; private set; }
        public int ImportedUnits { get; private set; }
        public int DeliveredCommercialUnits { get; private set; }

        public void RecordRailFreightDelivery(int units, bool isExport)
        {
            if (units <= 0) return;
            if (isExport) ExportedUnits += units;
            else DeliveredCommercialUnits += units;
        }
        public FreightLogisticsV2(BuildingManagerV2 buildings, LaneGraph graph, VehicleSimulationV2 vehicles, RailNetworkV2 rail)
        { _buildings = buildings; _trips = new AccessTrips(graph, vehicles, buildings.Districts); _rail = rail; }

        private readonly List<EntityId> _cargoSites = new List<EntityId>();
        private readonly List<HarborDockV2> _cargoDocks = new List<HarborDockV2>();
        private readonly List<(RailStationAccess Station, EntityId Exit)> _railExports =
            new List<(RailStationAccess Station, EntityId Exit)>();
        private readonly List<EntityId> _woodSources = new List<EntityId>(), _woodReceivers = new List<EntityId>();
        private readonly List<EntityId> _commercialTargets = new List<EntityId>();
        private readonly List<EntityId> _highwayImportTargets = new List<EntityId>();
        private bool _hasHighwayEntryGate, _hasHighwayExitGate;
        private (int Buildings, int Roads, int Terrain, int Rail) _cargoVersion = (-1, -1, -1, -1);

        private (int Buildings, int Roads, int Terrain, int Rail) CargoVersion =>
            (_buildings.Version, _buildings.Roads.Version, _buildings.Terrain.Version, _rail.Version);

        internal bool HasSeaTradeRoute(EntityId terminal)
        {
            if (_cargoVersion != CargoVersion) return false;
            foreach (var dock in _cargoDocks)
                if (dock.TerminalId == terminal) return true;
            return false;
        }

        internal bool HasRailTradeRoute(EntityId terminal)
        {
            if (_cargoVersion != CargoVersion) return false;
            foreach (var route in _railExports)
                if (route.Station.BuildingId == terminal) return true;
            return false;
        }

        internal static bool IsWoodReceiver(in BuildingEntity b) =>
            b.Model == BuildingModel.Workshop && b.IsSmallIndustrialWorkshop && b.Style % 3 == 2;

        private bool CanReceiveWood(in BuildingEntity b) => IsWoodReceiver(in b) && b.Access.IsValid &&
            b.NetworkId != 0 && b.Powered && b.Watered && b.Sewered && !b.DirtyWater && !_buildings.IsRuined(in b);

        internal Export TryDispatchWood(EntityId source, EntityId receiver)
        {
            var resources = _buildings.Terrain.Resources;
            if (resources == null || _active.Count >= 16 || !_buildings.TryGet(source, out var depot) ||
                depot.Model != BuildingModel.ForestryDepot || !depot.Access.IsValid || _buildings.IsRuined(in depot) ||
                !_buildings.TryGet(receiver, out var mill) || !CanReceiveWood(in mill)) return null;
            int cell = resources.ForestNear(depot.Footprint.Center);
            if (!resources.CanHarvest(cell) || !resources.NeedsWood(receiver)) return null;
            foreach (var job in _active)
                if (job.CarriesWood && (job.Factory == source || job.CommercialTarget == receiver || job.ForestCell == cell))
                    return null;
            if (!float.IsFinite(_trips.Plan(depot.Access, mill.Access, VehicleRole.Freight, out _, out _)) ||
                !float.IsFinite(_trips.Plan(mill.Access, depot.Access, VehicleRole.Freight, out _, out _))) return null;
            var delivery = new Export { Factory = source, CommercialTarget = receiver, Units = MapResourcesV2.WoodShipment,
                ForestCell = cell };
            _active.Add(delivery);
            return delivery;
        }

        public int DispatchCargo()
        {
            var version = CargoVersion;
            if (version != _cargoVersion)
            {
                bool sameWater = SameWater(ref _cargoWaterVersion) && version.Terrain == _cargoVersion.Terrain;
                _cargoVersion = version;
                _buildings.CopyIds(_cargoSites);
                int dockCount = 0;
                _railExports.Clear();
                _commercialTargets.Clear();
                _woodSources.Clear();
                _woodReceivers.Clear();
                _highwayImportTargets.Clear();
                _rail.CopyNodeIds(_railNodes);
                _trips.HasMapGateLanes(_buildings.Roads, VehicleRole.Freight, out _hasHighwayEntryGate, out _hasHighwayExitGate);
                foreach (var id in _cargoSites)
                {
                    if (!_buildings.TryGet(id, out var terminal) || !terminal.Access.IsValid || terminal.Level == 0 || _buildings.IsRuined(in terminal)) continue;
                    if (terminal.Model == BuildingModel.ForestryDepot) _woodSources.Add(id);
                    if (IsWoodReceiver(in terminal)) _woodReceivers.Add(id);
                    if (terminal.Type == CellType.Commercial || terminal.Type == CellType.Industrial)
                        _highwayImportTargets.Add(id);
                    if (BuildingRules.IsVietnamCommercial(terminal.Model))
                        _commercialTargets.Add(id);
                    if (terminal.Model == BuildingModel.CargoPort && _buildings.Terrain.TerrainRevision != 0)
                    {
                        // Rebuild in place. If ports changed order, a mismatched slot just triggers a fresh search.
                        var previous = sameWater && dockCount < _cargoDocks.Count ? _cargoDocks[dockCount] : null;
                        var dock = HarborDockV2.FromTerminal(_buildings, id, previous);
                        if (dock == null) continue;
                        if (dockCount < _cargoDocks.Count) _cargoDocks[dockCount] = dock;
                        else _cargoDocks.Add(dock);
                        dockCount++;
                    }
                    if (!BuildingRules.IsRailStation(terminal.Model) || !CampusCatalog.TryLayout(terminal, out _)) continue;
                    bool handlesFreight = terminal.FreightStation ||
                        terminal.Model == BuildingModel.LargeRailStation ||
                        _buildings.CountExtensions(id, BuildingExtensionKind.FreightPlatformWing) > 0 ||
                        _buildings.CountExtensions(id, BuildingExtensionKind.ContainerYard) > 0;
                    if (!handlesFreight) continue;
                    var node = StationNode?.Invoke(id) ?? default;
                    if (!node.IsValid) continue;
                    var exit = FindRailExit(node);
                    if (exit.IsValid) _railExports.Add((new RailStationAccess
                        { BuildingId = id, RailNodeId = node, Road = terminal.Access }, exit));
                }
                _cargoDocks.RemoveRange(dockCount, _cargoDocks.Count - dockCount);
            }

            if (_active.Count >= 16) return 0;
            int dispatched = 0;
            foreach (var depot in _woodSources)
            {
                foreach (var mill in _woodReceivers)
                {
                    if (TryDispatchWood(depot, mill) == null) continue;
                    dispatched++;
                    break;
                }
                if (dispatched != 0) break;
            }
            foreach (var id in _cargoSites)
            {
                if ((_cargoDocks.Count == 0 && _railExports.Count == 0 && _commercialTargets.Count == 0 && !_hasHighwayExitGate) ||
                    _active.Count >= 16 || dispatched == 2) break;
                if (!_buildings.TryGet(id, out var factory) || factory.Type != CellType.Industrial || !factory.Access.IsValid) continue;
                bool busy = false;
                foreach (var existing in _active) busy |= existing.Factory == id;
                if (busy) continue;
                HarborDockV2 nearest = null;
                float distance = float.PositiveInfinity;
                foreach (var dock in _cargoDocks)
                {
                    float length = _trips.Plan(factory.Access, dock.Road, VehicleRole.Freight, out _, out _);
                    if (length >= distance) continue;
                    distance = length;
                    nearest = dock;
                }
                (RailStationAccess Station, EntityId Exit) rail = default;
                foreach (var candidate in _railExports)
                {
                    float length = _trips.Plan(factory.Access, candidate.Station.Road, VehicleRole.Freight, out _, out _);
                    if (length >= distance) continue;
                    distance = length;
                    rail = candidate;
                }
                EntityId commercial = default;
                foreach (var targetId in _commercialTargets)
                {
                    if (!_buildings.TryGet(targetId, out var target) || !target.Access.IsValid) continue;
                    float length = _trips.Plan(factory.Access, target.Access, VehicleRole.Freight, out _, out _);
                    if (length >= distance) continue;
                    distance = length;
                    commercial = targetId;
                }
                int freightUnits = 24;
                if (rail.Exit.IsValid && _buildings.TryGet(rail.Station.BuildingId, out var railStation))
                {
                    int freightWings = _buildings.CountExtensions(railStation.Id, BuildingExtensionKind.FreightPlatformWing);
                    int baseUnits = railStation.Model == BuildingModel.LargeRailStation ? 36 : 24;
                    freightUnits = baseUnits + freightWings * 12;
                }
                Export job = commercial.IsValid ? DeliverToCommercial(id, commercial, 18) :
                    rail.Exit.IsValid ? Ship(id, rail.Station, rail.Exit, freightUnits) :
                    nearest != null ? Ship(id, nearest, CityBuildRules.ContainerShipCapacity) :
                    _hasHighwayExitGate ? ExportByHighway(id, 18) : null;
                if (job != null) dispatched++;
            }

            if (dispatched < 2 && _hasHighwayEntryGate && _active.Count < 16)
            {
                for (int i = 0; i < _highwayImportTargets.Count && dispatched < 2 && _active.Count < 16; i++)
                {
                    var targetId = _highwayImportTargets[i];
                    bool busy = false;
                    for (int a = 0; a < _active.Count; a++)
                        if (_active[a].Factory == targetId) { busy = true; break; }
                    if (busy) continue;
                    if (ImportByHighway(targetId, 16) != null) dispatched++;
                }
            }
            return dispatched;
        }

        private EntityId FindRailExit(EntityId station)
        {
            float size = _buildings.Terrain.WorldSize;
            float shortest = float.PositiveInfinity;
            EntityId best = default;
            foreach (var id in _railNodes)
            {
                if (id == station || !_rail.TryGetNode(id, out var node)) continue;
                var p = node.Position;
                const float EdgeAccess = 24;
                if (_buildings.Terrain.Resources != null)
                {
                    if (!node.IsMapGate || !_rail.IsBoundaryPosition(p, _buildings.Terrain)) continue;
                }
                else if (!node.IsMapGate && p.X > EdgeAccess && p.Z > EdgeAccess && p.X < size - EdgeAccess && p.Z < size - EdgeAccess)
                    continue;
                float length = _rail.RouteLength(station, id);
                if (length < 3 * RailNetworkV2.CarSpacing || length >= shortest) continue;
                shortest = length;
                best = id;
            }
            return best;
        }

        public Export ExportByHighway(EntityId factory, int units)
        {
            if (units <= 0 || !_buildings.TryGet(factory, out var b) || b.Type != CellType.Industrial || !b.Access.IsValid)
                return null;
            if (!_trips.PlanExit(b.Access.RoadPoint, VehicleRole.Freight, _buildings.Roads, out _) &&
                !float.IsFinite(_trips.PlanExitFromAccess(b.Access, VehicleRole.Freight, _buildings.Roads, out _)))
                return null;
            var job = new Export { Factory = factory, Units = units, IsHighwayGate = true, IsImport = false };
            _active.Add(job);
            return job;
        }

        public Export ImportByHighway(EntityId targetBuilding, int units)
        {
            if (units <= 0 || !_buildings.TryGet(targetBuilding, out var b) ||
                (b.Type != CellType.Industrial && b.Type != CellType.Commercial) || !b.Access.IsValid)
                return null;
            if (!float.IsFinite(_trips.PlanEntryToAccess(b.Access, VehicleRole.Freight, _buildings.Roads, out _, out _)))
                return null;
            var job = new Export { Factory = targetBuilding, Units = units, IsHighwayGate = true, IsImport = true };
            _active.Add(job);
            return job;
        }

        public Export Ship(EntityId factory, RailStationAccess station, EntityId exit, int units)
        {
            if (!_buildings.TryGet(station.BuildingId, out var b) || !BuildingRules.IsRailStation(b.Model) || !station.Road.IsValid)
                return null;
            return Add(factory, units, new Export { Station = station, RailExit = exit });
        }

        public Export Ship(EntityId factory, HarborDockV2 dock, int units) =>
            Ship(factory, dock, units, false);

        public Export Ship(EntityId factory, HarborDockV2 dock, int units, bool isImport)
        {
            if (dock == null) return null;
            var course = dock.ExportCourse ?? new[] { dock.Berth, dock.Offshore };
            int last = course.Length - 1;
            var startPos = course[last];
            var nextPos = course[Math.Max(0, last - 1)];
            var initFwd = (nextPos - startPos).Normalized;
            if (initFwd.LengthSq <= 1e-6f) initFwd = dock.QuayForward;
            return Add(factory, units, new Export
            {
                Dock = dock,
                IsImport = isImport,
                DeckContainers = isImport ? units : 0,
                Phase = VesselVoyagePhase.Approaching,
                Course = course,
                VesselPosition = startPos,
                Waypoint = Math.Max(0, last - 1),
                WaypointStep = -1,
                Destination = nextPos,
                CurrentForward = initFwd
            });
        }

        public Export DeliverToCommercial(EntityId factory, EntityId commercial, int units)
        {
            if (units <= 0 || !_buildings.TryGet(factory, out var f) || f.Type != CellType.Industrial || !f.Access.IsValid)
                return null;
            if (!_buildings.TryGet(commercial, out var c) || !BuildingRules.IsVietnamCommercial(c.Model) || !c.Access.IsValid)
                return null;
            if (!float.IsFinite(_trips.Plan(f.Access, c.Access, VehicleRole.Freight, out _, out _)) ||
                !float.IsFinite(_trips.Plan(c.Access, f.Access, VehicleRole.Freight, out _, out _)))
                return null;
            var job = new Export { Factory = factory, CommercialTarget = commercial, Units = units };
            _active.Add(job);
            return job;
        }

        public Export SailFerry(HarborDockV2 from, HarborDockV2 to)
        {
            if (from == null || to == null || !HarborDockV2.TryCourse(_buildings.Terrain,
                new Vec2(from.Berth.X, from.Berth.Z), new Vec2(to.Berth.X, to.Berth.Z), out var course)) return null;
            var ferry = new Export { IsFerry = true, Loaded = true };
            LaunchFerry(ferry, from, to, course, 1);
            return ferry;
        }

        internal event Action<Vec3> FerryDeparted, CargoDeparted, ContainerTransferred;

        private void LaunchFerry(Export ferry, HarborDockV2 from, HarborDockV2 to, Vec3[] course, int direction)
        {
            ferry.Dock = from;
            ferry.VesselPosition = from.Berth;
            ferry.Course = course;
            ferry.WaypointStep = direction;
            ferry.Waypoint = direction > 0 ? 1 : (course?.Length ?? 2) - 2;
            ferry.Destination = course == null ? to.Berth : course[ferry.Waypoint];
            ferry.CurrentForward = (ferry.Destination - ferry.VesselPosition).Normalized;
            ferry.Phase = VesselVoyagePhase.Departing;
            ferry.Exported = false;
            _active.Add(ferry);
            FerryDeparted?.Invoke(ferry.VesselPosition);
        }

        private Export Add(EntityId factory, int units, Export job)
        {
            if (units <= 0 || !_buildings.TryGet(factory, out var b) || b.Type != CellType.Industrial || !b.Access.IsValid) return null;
            var transfer = job.Dock?.Road ?? job.Station.Road;
            if (!float.IsFinite(_trips.Plan(b.Access, transfer, VehicleRole.Freight, out _, out _)) ||
                !float.IsFinite(_trips.Plan(transfer, b.Access, VehicleRole.Freight, out _, out _))) return null;
            job.Factory = factory;
            job.Units = units;
            _active.Add(job);
            return job;
        }

        internal void RedirectToMovedBuilding(EntityId id)
        {
            foreach (var job in _active)
            {
                if (job.IsFerry) continue;
                if (job.DockingAtFactory && job.Factory == id && _buildings.TryGet(id, out var factory))
                {
                    VietnamIndustrialLayout.ComputeDockPose(factory, out _, out var bay, out var forward);
                    _trips.Vehicles.ParkAtPose(job.Truck, bay, forward);
                    continue;
                }
                if (!job.Loaded && job.Station.BuildingId == id && _buildings.TryGet(id, out var station))
                {
                    job.Station.Road = station.Access;
                    job.Station.RailNodeId = StationNode?.Invoke(id) ?? default;
                    job.RailExit = job.Station.RailNodeId.IsValid ? FindRailExit(job.Station.RailNodeId) : default;
                }
                bool toFactory = job.IsHighwayGate ? job.IsImport && !job.Returning && !job.Unloading : job.Returning;
                bool toReceiver = !job.IsHighwayGate && !job.Loaded && !job.Unloading &&
                    (job.CommercialTarget == id || job.Station.BuildingId == id);
                if (!job.Truck.IsValid || !(toFactory && job.Factory == id || toReceiver)) continue;
                job.RedirectTarget = id;
                job.ReturnRetry = 0;
            }
        }

        public void Step(float dt)
        {
            if (!float.IsFinite(dt) || dt <= 0) return;
            UpdateFerryRoutes();
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var job = _active[i];
                if (!job.IsFerry)
                {
                    if (!_buildings.TryGet(job.Factory, out var factory) ||
                        (job.CommercialTarget.IsValid && !_buildings.TryGet(job.CommercialTarget, out _)) ||
                        job.CarriesWood && ((job.WoodTripTime += dt) > 300f ||
                            !job.Truck.IsValid && !job.Loaded &&
                            _buildings.Terrain.Resources.ForestNear(factory.Footprint.Center) != job.ForestCell))
                    {
                        _trips.Vehicles.Despawn(job.Truck);
                        _rail.RemoveTrain(job.Train);
                        _active.RemoveAt(i);
                        continue;
                    }
                    if (job.RedirectTarget.IsValid)
                    {
                        if (!_buildings.TryGet(job.RedirectTarget, out var target)) job.RedirectTarget = default;
                        else if ((job.ReturnRetry -= dt) <= 0f)
                        {
                            job.ReturnRetry = 2f;
                            if (_trips.Redirect(job.Truck, target.Access, VehicleRole.Freight)) job.RedirectTarget = default;
                        }
                        continue;
                    }
                    if (job.IsHighwayGate)
                    {
                        AdvanceHighwayFreight(job, factory, dt);
                        if (job.Exported && job.Returned) _active.RemoveAt(i);
                        continue;
                    }
                    AdvanceTruck(job, factory, dt);
                    if (job.Exported)
                    {
                        if (job.Returned) _active.RemoveAt(i);
                        continue;
                    }
                    if (job.Dock == null && !job.Loaded) continue;
                }
                if (job.Dock != null)
                {
                    if (job.IsFerry) AdvanceFerryVessel(job, dt);
                    else AdvanceCargoVessel(job, dt);
                }
                else
                {
                    if (!job.Train.IsValid) job.Train = _rail.DispatchTrain(job.Station.RailNodeId, job.RailExit, 3, 16, true);
                    job.Exported = _rail.HasArrived(job.Train);
                    if (job.Exported) _rail.RemoveTrain(job.Train);
                }
                if (job.Exported)
                {
                    if (job.IsFerry) DeliverFerry?.Invoke(job);
                    else if (job.IsImport) ImportedUnits += job.Units;
                    else ExportedUnits += job.Units;
                    if (job.IsFerry || job.Returned) _active.RemoveAt(i);
                }
            }
        }

        private void AdvanceHighwayFreight(Export job, in BuildingEntity target, float dt)
        {
            if (!job.IsImport)
            {
                if (!job.Truck.IsValid)
                {
                    if ((job.ReturnRetry -= dt) > 0f) return;
                    job.ReturnRetry = 2f;
                    job.Truck = _trips.DepartToExit(target.Access, VehicleRole.Freight, _buildings.Roads);
                    return;
                }
                if (_trips.Arrived(ref job.Truck))
                {
                    job.Loaded = true;
                    job.Exported = true;
                    job.Returned = true;
                    ExportedUnits += job.Units;
                }
                return;
            }

            // Highway import: MapGate -> Industrial/Commercial building -> unload -> exit via MapGate.
            if (job.Returning)
            {
                if (_trips.Arrived(ref job.Truck))
                {
                    job.Exported = true;
                    job.Returned = true;
                }
                return;
            }
            if (!job.Truck.IsValid && !job.Loaded)
            {
                if ((job.ReturnRetry -= dt) > 0f) return;
                job.ReturnRetry = 2f;
                job.Truck = _trips.DepartFromEntry(target.Access, VehicleRole.Freight, _buildings.Roads);
                return;
            }
            if (!_trips.Vehicles.TryGetVehicle(job.Truck, out var truck) || (truck.Active && !truck.Parked)) return;
            if (!job.Unloading && !job.Loaded)
            {
                _trips.Vehicles.SampleVehiclePose(job.Truck, out job.LoadingPosition, out job.LoadingForward, out _);
                if (BuildingRules.IsVietnamCommercial(target.Model))
                {
                    VietnamCommercialLayout.ComputeDeliveryDockPose(target, out _, out var dockPos, out var dockFwd);
                    _trips.Vehicles.ParkAtPose(job.Truck, dockPos, dockFwd);
                    job.DockingAtCommercial = true;
                }
                else
                {
                    var curb = new Vec3(job.LoadingForward.Z, 0f, -job.LoadingForward.X) * 2f;
                    _trips.Vehicles.ParkAtPose(job.Truck, job.LoadingPosition + curb, job.LoadingForward);
                }
                job.Unloading = true;
                job.LoadingSeconds = TransferSeconds;
            }
            if (job.Unloading)
            {
                if ((job.LoadingSeconds -= dt) > 0f) return;
                job.Unloading = false;
                job.DockingAtCommercial = false;
                job.Loaded = true;
                ImportedUnits += job.Units;
                if (target.Type == CellType.Commercial) DeliveredCommercialUnits += job.Units;
                job.ReturnRetry = 0f;
            }
            if ((job.ReturnRetry -= dt) > 0f) return;
            job.ReturnRetry = 2f;
            if (_trips.PlanExit(job.LoadingPosition, VehicleRole.Freight, _buildings.Roads, out float start) &&
                _trips.Vehicles.UnparkAndRoute(job.Truck, _trips.Route, start))
            {
                job.Returning = true;
            }
            else if (float.IsFinite(_trips.PlanExitFromAccess(target.Access, VehicleRole.Freight, _buildings.Roads, out start)) &&
                _trips.Vehicles.UnparkAndRoute(job.Truck, _trips.Route, start))
            {
                job.Returning = true;
            }
            else
            {
                _trips.Vehicles.Despawn(job.Truck);
                job.Truck = default;
                job.Exported = true;
                job.Returned = true;
            }
        }

        private static float SmoothStep01(float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        private static Vec3 SteerForward(Vec3 current, Vec3 target, float blend)
        {
            if (target.LengthSq <= 1e-6f) return current;
            if (current.LengthSq <= 1e-6f) return target.Normalized;
            var c = current.Normalized;
            var t = target.Normalized;
            if (Vec3.Dot(c, t) < -0.99f)
            {
                var side = new Vec3(-c.Z, 0f, c.X);
                var nudged = (c + side * Math.Clamp(blend, 0f, 1f)).Normalized;
                return nudged.LengthSq > 1e-6f ? nudged : t;
            }
            var lerped = new Vec3(
                c.X + (t.X - c.X) * Math.Clamp(blend, 0f, 1f),
                0f,
                c.Z + (t.Z - c.Z) * Math.Clamp(blend, 0f, 1f)).Normalized;
            return lerped.LengthSq > 1e-6f ? lerped : t;
        }

        private static void AdvanceFerryVessel(Export job, float dt)
        {
            float move = 5f * dt;
            while (move > 0 && !job.Exported)
            {
                var delta = job.Destination - job.VesselPosition;
                float length = delta.Length;
                if (length > 1e-4f)
                    job.CurrentForward = SteerForward(job.CurrentForward, delta, Math.Min(1f, dt * 4f));
                if (length > move)
                {
                    job.VesselPosition += delta * (move / length);
                    break;
                }
                job.VesselPosition = job.Destination;
                move -= length;
                job.Waypoint += job.WaypointStep;
                job.Exported = job.Course == null || (uint)job.Waypoint >= job.Course.Length;
                if (!job.Exported) job.Destination = job.Course[job.Waypoint];
            }
            if (job.Exported) job.Phase = VesselVoyagePhase.Completed;
        }

        private void AdvanceCargoVessel(Export job, float dt)
        {
            float remaining = dt;
            int guard = 0;
            while (remaining > 1e-5f && !job.Exported && guard++ < 12)
            {
                switch (job.Phase)
                {
                    case VesselVoyagePhase.Approaching:
                    {
                        float distToBerth = Vec3.Distance(job.VesselPosition, job.Dock.Berth);
                        float speedFactor = SmoothStep01(distToBerth / 36f);
                        float speed = 2.8f + (ShipCruiseSpeed - 2.8f) * speedFactor;
                        float stepDist = speed * remaining;
                        var delta = job.Destination - job.VesselPosition;
                        float segLen = delta.Length;
                        if (segLen > 1e-4f)
                            job.CurrentForward = SteerForward(job.CurrentForward, delta, Math.Min(1f, remaining * 2.5f));
                        if (segLen > stepDist)
                        {
                            job.VesselPosition += delta * (stepDist / segLen);
                            remaining = 0f;
                        }
                        else
                        {
                            job.VesselPosition = job.Destination;
                            float used = speed > 0f ? segLen / speed : remaining;
                            remaining = Math.Max(0f, remaining - used);
                            if (job.Waypoint > 0)
                            {
                                job.Waypoint--;
                                job.Destination = job.Course[job.Waypoint];
                            }
                            else
                            {
                                job.Phase = VesselVoyagePhase.Docking;
                                job.PhaseTimer = 0f;
                                job.PhaseStartForward = job.VesselForward;
                                var quay = job.Dock.QuayForward;
                                job.AlignedQuayForward = Vec3.Dot(job.PhaseStartForward, quay) >= 0f ? quay : new Vec3(-quay.X, -quay.Y, -quay.Z);
                            }
                        }
                        break;
                    }
                    case VesselVoyagePhase.Docking:
                    {
                        float needed = ShipDockingSeconds - job.PhaseTimer;
                        float step = Math.Min(remaining, Math.Max(0f, needed));
                        job.PhaseTimer += step;
                        remaining -= step;
                        float t = SmoothStep01(job.PhaseTimer / ShipDockingSeconds);
                        job.VesselPosition = job.Dock.Berth;
                        job.CurrentForward = SteerForward(job.PhaseStartForward, job.AlignedQuayForward, t);
                        if (job.PhaseTimer >= ShipDockingSeconds - 1e-4f)
                        {
                            job.CurrentForward = job.AlignedQuayForward;
                            job.Phase = VesselVoyagePhase.Loading;
                            job.PhaseTimer = 0f;
                            InitializePortCranes(job);
                        }
                        break;
                    }
                    case VesselVoyagePhase.Loading:
                    {
                        job.VesselPosition = job.Dock.Berth;
                        job.CurrentForward = job.AlignedQuayForward;
                        if (!job.IsImport && !job.Loaded)
                        {
                            remaining = 0f;
                            break;
                        }
                        bool allDone = AdvancePortCranes(job, remaining, out float leftover);
                        remaining = leftover;
                        if (allDone)
                        {
                            job.Phase = VesselVoyagePhase.Undocking;
                            CargoDeparted?.Invoke(job.VesselPosition);
                            job.PhaseTimer = 0f;
                            job.PhaseStartForward = job.AlignedQuayForward;
                            job.Waypoint = Math.Min(1, job.Course.Length - 1);
                            job.WaypointStep = 1;
                            job.Destination = job.Course[job.Waypoint];
                        }
                        break;
                    }
                    case VesselVoyagePhase.Undocking:
                    {
                        float needed = ShipUndockingSeconds - job.PhaseTimer;
                        float step = Math.Min(remaining, Math.Max(0f, needed));
                        job.PhaseTimer += step;
                        remaining -= step;
                        float t = SmoothStep01(job.PhaseTimer / ShipUndockingSeconds);
                        var outbound = job.Destination - job.Dock.Berth;
                        float outLen = outbound.Length;
                        float pullDist = Math.Min(12f, outLen * 0.35f);
                        var targetFwd = outLen > 1e-4f ? outbound * (1f / outLen) : job.Dock.Waterward;
                        job.VesselPosition = outLen > 1e-4f
                            ? job.Dock.Berth + targetFwd * (pullDist * t)
                            : job.Dock.Berth;
                        job.CurrentForward = SteerForward(job.PhaseStartForward, targetFwd, t);
                        if (job.PhaseTimer >= ShipUndockingSeconds - 1e-4f)
                        {
                            job.CurrentForward = targetFwd;
                            job.Phase = VesselVoyagePhase.Departing;
                            job.PhaseTimer = 0f;
                        }
                        break;
                    }
                    case VesselVoyagePhase.Departing:
                    {
                        float distFromBerth = Vec3.Distance(job.VesselPosition, job.Dock.Berth);
                        float accel = SmoothStep01(distFromBerth / 32f);
                        float speed = 3.2f + (ShipCruiseSpeed - 3.2f) * accel;
                        float stepDist = speed * remaining;
                        var delta = job.Destination - job.VesselPosition;
                        float segLen = delta.Length;
                        if (segLen > 1e-4f)
                            job.CurrentForward = SteerForward(job.CurrentForward, delta, Math.Min(1f, remaining * 2.5f));
                        if (segLen > stepDist)
                        {
                            job.VesselPosition += delta * (stepDist / segLen);
                            remaining = 0f;
                        }
                        else
                        {
                            job.VesselPosition = job.Destination;
                            float used = speed > 0f ? segLen / speed : remaining;
                            remaining = Math.Max(0f, remaining - used);
                            job.Waypoint++;
                            if (job.Waypoint >= job.Course.Length)
                            {
                                job.VesselPosition = job.Dock.Offshore;
                                job.Phase = VesselVoyagePhase.Completed;
                                job.Exported = true;
                            }
                            else
                            {
                                job.Destination = job.Course[job.Waypoint];
                            }
                        }
                        break;
                    }
                    default:
                        remaining = 0f;
                        break;
                }
            }
        }

        private static void InitializePortCranes(Export job)
        {
            int activeCranes = Math.Min(MaxPortCranes, job.Units);
            for (int c = 0; c < MaxPortCranes; c++)
            {
                if (c < activeCranes && job.ClaimedContainers < job.Units)
                {
                    job.Cranes[c] = new CraneTransferState
                    {
                        Active = true,
                        ContainerIndex = job.ClaimedContainers++,
                        Phase = 0f,
                        HandedOver = false,
                        StartDelay = c * 0.45f,
                        Trolley01 = job.IsImport ? 1f : 0f,
                        Hoist01 = 1f
                    };
                }
                else
                {
                    job.Cranes[c] = default;
                }
            }
        }

        private bool AdvancePortCranes(Export job, float dt, out float leftover)
        {
            leftover = 0f;
            float maxUsed = 0f;
            bool anyActive = false;
            for (int c = 0; c < MaxPortCranes; c++)
            {
                ref var crane = ref job.Cranes[c];
                if (!crane.Active) continue;
                float timeLeft = dt;
                if (crane.StartDelay > 0f)
                {
                    float wait = Math.Min(timeLeft, crane.StartDelay);
                    crane.StartDelay -= wait;
                    timeLeft -= wait;
                }
                while (timeLeft > 1e-5f && crane.Active)
                {
                    float needed = (1f - crane.Phase) * CraneCycleSeconds;
                    float step = Math.Min(timeLeft, needed);
                    crane.Phase += step / CraneCycleSeconds;
                    timeLeft -= step;
                    if (!crane.HandedOver && crane.Phase >= 0.82f)
                    {
                        crane.HandedOver = true;
                        job.TransferredContainers++;
                        ContainerTransferred?.Invoke(job.VesselPosition);
                        job.DeckContainers = job.IsImport
                            ? Math.Max(0, job.DeckContainers - 1)
                            : Math.Min(job.Units, job.DeckContainers + 1);
                    }
                    if (crane.Phase >= 1f - 1e-5f)
                    {
                        if (job.ClaimedContainers < job.Units)
                        {
                            crane.ContainerIndex = job.ClaimedContainers++;
                            crane.Phase = 0f;
                            crane.HandedOver = false;
                        }
                        else
                        {
                            crane.Active = false;
                            crane.Carrying = false;
                            crane.Hoist01 = 1f;
                            crane.Sway = 0f;
                        }
                    }
                }
                float used = dt - timeLeft;
                if (used > maxUsed) maxUsed = used;
                if (crane.Active)
                {
                    EvaluateCraneKinematics(ref crane, job.IsImport);
                    anyActive = true;
                }
            }
            if (!anyActive && job.TransferredContainers >= job.Units)
            {
                leftover = Math.Max(0f, dt - maxUsed);
                return true;
            }
            return false;
        }

        private static void EvaluateCraneKinematics(ref CraneTransferState crane, bool isImport)
        {
            float p = Math.Clamp(crane.Phase, 0f, 1f);
            float startTrolley = isImport ? 1f : 0f;
            float endTrolley = isImport ? 0f : 1f;
            if (p < 0.15f)
            {
                float u = SmoothStep01(p / 0.15f);
                crane.Trolley01 = startTrolley;
                crane.Hoist01 = 1f - u;
                crane.Carrying = false;
                crane.Sway = 0f;
            }
            else if (p < 0.28f)
            {
                float u = SmoothStep01((p - 0.15f) / 0.13f);
                crane.Trolley01 = startTrolley;
                crane.Hoist01 = u;
                crane.Carrying = true;
                crane.Sway = 0f;
            }
            else if (p < 0.68f)
            {
                float u = (p - 0.28f) / 0.40f;
                float s = SmoothStep01(u);
                crane.Trolley01 = startTrolley + (endTrolley - startTrolley) * s;
                crane.Hoist01 = 1f;
                crane.Carrying = true;
                float velEnv = MathF.Sin(u * MathF.PI);
                crane.Sway = MathF.Sin(u * MathF.PI * 2f) * 0.48f * velEnv;
            }
            else if (p < 0.84f)
            {
                float u = SmoothStep01((p - 0.68f) / 0.16f);
                crane.Trolley01 = endTrolley;
                crane.Hoist01 = 1f - u;
                crane.Carrying = p < 0.82f;
                crane.Sway = MathF.Sin(u * MathF.PI) * 0.12f * (1f - u);
            }
            else
            {
                float u = SmoothStep01((p - 0.84f) / 0.16f);
                crane.Trolley01 = endTrolley;
                crane.Hoist01 = u;
                crane.Carrying = false;
                crane.Sway = 0f;
            }
        }

        // Commercial drops alternate DeliveryVan/BoxTruck; industrial/energy/port/rail exports use TankerSemi or ContainerSemi.
        private static byte ExportTruckVariant(Export job, in BuildingEntity factory, bool loaded = true)
        {
            if (job.CommercialTarget.IsValid)
            {
                var kind = ((factory.Id.Index + job.CommercialTarget.Index) & 1) == 0
                    ? VehicleModelKind.DeliveryVan
                    : VehicleModelKind.BoxTruck;
                return VehicleScaleCatalog.FreightVariant(kind);
            }
            if (factory.Model is BuildingModel.GasPlant or BuildingModel.DieselPlant or BuildingModel.CoalPlant ||
                (factory.Id.Index & 3) == 0)
                return VehicleScaleCatalog.FreightVariant(VehicleModelKind.TankerSemi);
            return VehicleScaleCatalog.FreightVariant(VehicleModelKind.ContainerSemi, factory.Id.Index, loaded);
        }

        private void AdvanceTruck(Export job, in BuildingEntity factory, float dt)
        {
            if (job.Returned) return;
            if (job.Returning)
            {
                if (job.DockingAtFactory)
                {
                    if ((job.FactoryDockSeconds -= dt) > 0) return;
                    job.DockingAtFactory = false;
                    _trips.Vehicles.Despawn(job.Truck);
                    job.Truck = default;
                    job.Returned = true;
                    return;
                }
                if (BuildingRules.IsVietnamIndustrial(factory.Model))
                {
                    if (!job.Truck.IsValid || !_trips.Vehicles.TryGetVehicle(job.Truck, out var returningTruck) || returningTruck.Active)
                        return;
                    VietnamIndustrialLayout.ComputeDockPose(factory, out _, out var dockPos, out var dockFwd);
                    _trips.Vehicles.ParkAtPose(job.Truck, dockPos, dockFwd);
                    job.DockingAtFactory = true;
                    job.FactoryDockSeconds = 1.5f;
                    return;
                }
                job.Returned = _trips.Arrived(ref job.Truck);
                return;
            }
            if (!job.Truck.IsValid)
            {
                if ((job.ReturnRetry -= dt) > 0) return;
                job.ReturnRetry = 2;
                RoadAccessPoint destRoad = job.CommercialTarget.IsValid && _buildings.TryGet(job.CommercialTarget, out var cDest)
                    ? cDest.Access
                    : job.Dock?.Road ?? job.Station.Road;
                job.Truck = _trips.Depart(factory.Access, destRoad, VehicleRole.Freight,
                    ExportTruckVariant(job, factory, loaded: !job.IsImport));
                return;
            }
            if (!_trips.Vehicles.TryGetVehicle(job.Truck, out var truck) || truck.Active && !truck.Parked) return;
            if (!job.Unloading && !job.Loaded)
            {
                _trips.Vehicles.SampleVehiclePose(job.Truck, out job.LoadingPosition, out job.LoadingForward, out _);
                if (!job.CarriesWood && job.CommercialTarget.IsValid && _buildings.TryGet(job.CommercialTarget, out var commercial))
                {
                    VietnamCommercialLayout.ComputeDeliveryDockPose(commercial, out _, out var dockPos, out var dockFwd);
                    _trips.Vehicles.ParkAtPose(job.Truck, dockPos, dockFwd);
                    job.DockingAtCommercial = true;
                }
                else
                {
                    var curb = new Vec3(job.LoadingForward.Z, 0, -job.LoadingForward.X) * 2;
                    _trips.Vehicles.ParkAtPose(job.Truck, job.LoadingPosition + curb, job.LoadingForward);
                }
                job.Unloading = true;
                job.LoadingSeconds = TransferSeconds;
            }
            if (job.Unloading)
            {
                if ((job.LoadingSeconds -= dt) > 0) return;
                job.Unloading = false;
                job.DockingAtCommercial = false;
                job.Loaded = true;
                _trips.Vehicles.SetVisualVariant(job.Truck, ExportTruckVariant(job, factory, loaded: job.IsImport));
                if (job.CommercialTarget.IsValid)
                {
                    job.Exported = true;
                    if (job.CarriesWood)
                    {
                        var resources = _buildings.Terrain.Resources;
                        if (_buildings.TryGet(job.CommercialTarget, out var receiver) && CanReceiveWood(in receiver) &&
                            resources.DeliverWood(job.ForestCell, receiver.Id))
                        {
                            // Wood replaces at most ten percent of the recipient's input value.
                            int input = Math.Max(1, ServiceCatalog.Jobs(UtilitiesV2.Facts(receiver)) / 2);
                            int credit = Math.Min(input, job.Units) * 2 / 10;
                            resources.WoodCredit = Math.Min(resources.WoodCredit, int.MaxValue - credit) + credit;
                        }
                    }
                    else
                        DeliveredCommercialUnits += job.Units;
                }
                job.ReturnRetry = 0;
            }
            if ((job.ReturnRetry -= dt) > 0) return;
            job.ReturnRetry = 2;
            job.Returning = float.IsFinite(_trips.PlanFrom(job.LoadingPosition, factory.Access, VehicleRole.Freight, out float start, out float end)) &&
                _trips.Vehicles.UnparkAndRoute(job.Truck, _trips.Route, start, end);
        }
    }

    public enum EmergencyServiceV2 : byte { Fire, Medical, Police }

    public readonly struct HelicopterTargetV2
    {
        public readonly EntityId BuildingId;
        public readonly Vec3 Position;
        public readonly float Height;
        public Vec3 Roof => Position + new Vec3(0, Height, 0);
        public HelicopterTargetV2(in BuildingEntity building) =>
            (BuildingId, Position, Height) = (building.Id, building.Position, building.Height);
    }

    public enum EmergencyFleetNotice : byte { None, RouteCut, ReturnCut }

    // Closed fleet: a unit leaves its station, parks at the curb on scene, and only disappears back at its station.
    public sealed class EmergencyDispatchV2
    {
        public const float RetrySeconds = 2, GiveUpSeconds = 20, StrandedRetrySeconds = 10, HospitalSeconds = 3, CurbOffset = 2.4f,
            PatrolSeconds = 15;
        internal enum Phase : byte { Driving, Parked, Waiting }

        public sealed class Response
        {
            public EntityId Station { get; internal set; }
            public EntityId Incident { get; internal set; }
            public EntityId Vehicle { get; internal set; }
            public bool OnScene => Phase == Phase.Parked && Target == Incident && !Resolved;
            public bool Resolved { get; internal set; }
            public bool Returned { get; internal set; }
            public bool Waiting => Phase == Phase.Waiting;
            public bool Stranded => Phase == Phase.Waiting && Target == Station;
            // Its station was demolished and no other has room: it drives off the map, unless an undo brings the station back.
            public bool Leaving { get; internal set; }
            // A police unit out on a round of its service area; the first call nearby takes it.
            public bool Patrolling { get; internal set; }
            internal bool ManagedIncident, ArrestReservation, CarryingDetainee, CarryingPatient, Reusable;
            internal EntityId Origin, LastPatrolEdge;
            internal EmergencyServiceV2 Service;
            internal EntityId Target;
            internal Phase Phase;
            internal float Timer, Waited, SecondEngineRetry, RoadsideOffset;
            internal Vec3 RoadPosition => Position - new Vec3(Forward.Z, 0, -Forward.X).Normalized * RoadsideOffset;
            internal Vec3 Position, Forward = new Vec3(1, 0, 0);
        }

        private readonly BuildingManagerV2 _buildings;
        private AccessTrips _trips;
        private LaneGraph _graph;
        internal CityIncidentsV2 Incidents;
        private readonly Stack<Response> _pool = new Stack<Response>(32);
        private readonly List<EntityId> _patrolBuildings = new List<EntityId>(64);
        private readonly List<EntityId> _ids = new List<EntityId>();
        private readonly List<EntityId> _stationIds = new List<EntityId>(32);
        private int _stationVersion = -1;

        private void RefreshStations()
        {
            if (_stationVersion == _buildings.Version) return;
            _buildings.CopyIds(_ids);
            _stationIds.Clear();
            foreach (var id in _ids)
            {
                ref var b = ref _buildings.GetSimulationRef(id);
                if (IsStation(b.Model) && !b.Collapsed) _stationIds.Add(id);
            }
            _stationVersion = _buildings.Version;
        }
        private readonly List<Response> _active = new List<Response>();
        private float _patrolClock = PatrolSeconds;
        private int _patrolPick;
        public int ActiveResponses => _active.Count;
        public EmergencyDispatchV2(BuildingManagerV2 buildings, LaneGraph graph, VehicleSimulationV2 vehicles)
        {
            _buildings = buildings;
            _graph = graph;
            _trips = new AccessTrips(graph, vehicles, buildings.Districts);
            for (int i = 0; i < 32; i++) _pool.Push(new Response());
        }

        private Response Rent()
        {
            var r = _pool.Count > 0 ? _pool.Pop() : new Response();
            r.Reusable = true;
            r.Station = r.Incident = r.Vehicle = r.Origin = r.Target = r.LastPatrolEdge = default;
            r.Resolved = r.Returned = r.Leaving = r.Patrolling = r.ManagedIncident =
                r.ArrestReservation = r.CarryingDetainee = r.CarryingPatient = false;
            r.Phase = Phase.Driving;
            r.Timer = r.Waited = r.SecondEngineRetry = r.RoadsideOffset = 0;
            r.Position = default;
            r.Forward = new Vec3(1, 0, 0);
            return r;
        }

        internal int Responders(EmergencyServiceV2 service, EntityId incident, bool onScene)
        {
            int count = 0;
            foreach (var r in _active)
                if (r.Service == service && r.Incident == incident && !r.Resolved && (!onScene || r.OnScene)) count++;
            return count;
        }

        internal Response FindResponse(EmergencyServiceV2 service, EntityId incident)
        {
            foreach (var r in _active)
                if (r.Service == service && r.Incident == incident && !r.Resolved) return r;
            return null;
        }

        internal Response DispatchIncident(EmergencyServiceV2 service, EntityId incident)
        {
            if (!_buildings.IsAlive(incident)) return null;
            ref var b = ref _buildings.GetSimulationRef(incident);
            if (b.Collapsed || !b.Access.IsValid) return null;
            return DispatchCall(service, in b, managed: true);
        }

        internal void Cancel(EmergencyServiceV2 service, EntityId incident)
        {
            foreach (var r in _active)
            {
                if (r.Service != service || r.Incident != incident || r.Resolved) continue;
                Track(r);
                r.ArrestReservation = r.CarryingDetainee = false;
                Home(r);
            }
        }

        private bool HasDetentionRoom(in BuildingEntity station, Response exclude = null)
        {
            int count = station.DetainedCount + (Incidents?.ReservesAirDetention(station.Id) == true ? 1 : 0);
            foreach (var r in _active)
                if (r != exclude && r.Station == station.Id && r.ArrestReservation) count++;
            return count < CityIncidentsV2.DetentionCapacity(_buildings, in station);
        }

        internal bool HasDetentionStation()
        {
            RefreshStations();
            foreach (var id in _stationIds)
            {
                ref var station = ref _buildings.GetSimulationRef(id);
                if (Serves(station.Model, EmergencyServiceV2.Police) &&
                    CityIncidentsV2.DetentionCapacity(_buildings, in station) > 0)
                    return true;
            }
            return false;
        }

        internal void CapturePatrolProgress(out float seconds, out int pick) => (seconds, pick) = (_patrolClock, _patrolPick);

        internal void RestorePatrolProgress(float seconds, int pick) => (_patrolClock, _patrolPick) = (seconds, pick);

        internal bool AdmitAirDetainee(EntityId preferred, EntityId incident)
        {
            if (_buildings.IsAlive(preferred))
            {
                ref var home = ref _buildings.GetSimulationRef(preferred);
                if (home.DetainedCount < CityIncidentsV2.DetentionCapacity(_buildings, in home))
                {
                    home.DetainedCount++;
                    return true;
                }
            }
            Vec3 from = _buildings.IsAlive(incident) ? _buildings.GetSimulationRef(incident).Position : default;
            RefreshStations();
            EntityId nearest = default;
            float best = float.PositiveInfinity;
            foreach (var id in _stationIds)
            {
                ref var station = ref _buildings.GetSimulationRef(id);
                if (!HasDetentionRoom(in station)) continue;
                float distance = Vec3.DistanceSq(from, station.Position);
                if (distance >= best) continue;
                nearest = id;
                best = distance;
            }
            if (!nearest.IsValid) return false;
            _buildings.GetSimulationRef(nearest).DetainedCount++;
            return true;
        }

        private bool TryDeliverDetainee(Response r)
        {
            if (!_buildings.IsAlive(r.Station)) return false;
            ref var station = ref _buildings.GetSimulationRef(r.Station);
            if (station.DetainedCount >= CityIncidentsV2.DetentionCapacity(_buildings, in station)) return false;
            station.DetainedCount++;
            return true;
        }

        private void WaitForDetention(Response r)
        {
            _trips.Vehicles.ParkAtPose(r.Vehicle, r.Position, r.Forward);
            r.Phase = Phase.Waiting;
            r.Timer = StrandedRetrySeconds;
            r.Waited = 0;
        }

        private EntityId DetentionStation(Response r)
        {
            if (_buildings.IsAlive(r.Station))
            {
                ref var home = ref _buildings.GetSimulationRef(r.Station);
                if (HasDetentionRoom(in home, r)) return home.Id;
            }
            RefreshStations();
            EntityId best = default;
            float distance = float.PositiveInfinity;
            foreach (var id in _stationIds)
            {
                ref var station = ref _buildings.GetSimulationRef(id);
                if (!HasDetentionRoom(in station, r)) continue;
                float length = _trips.PlanFrom(r.RoadPosition, station.Access, VehicleRole.Emergency, out _, out _, r.Forward);
                if (length >= distance) continue;
                distance = length;
                best = id;
            }
            return best;
        }

        private void PatrolPass(Response r)
        {
            if (Incidents == null || !r.Patrolling || !_trips.Vehicles.TryGetVehicle(r.Vehicle, out var agent)) return;
            var lane = agent.CurrentLane;
            if (!agent.Active || !lane.IsValid || lane.IsConnector || lane.Index >= _graph.EdgeLanes.Count) return;
            var edgeId = _graph.EdgeLanes[lane.Index].EdgeId;
            if (edgeId == r.LastPatrolEdge || !_buildings.Roads.TryGetEdge(edgeId, out var edge)) return;
            r.LastPatrolEdge = edgeId;
            _buildings.QueryBuildings(edge.Curve.ComputeBounds2D(64f), _patrolBuildings);
            foreach (var id in _patrolBuildings)
            {
                ref var b = ref _buildings.GetSimulationRef(id);
                if (b.Access.EdgeId == edgeId && CityIncidentsV2.CrimeSite(in b))
                    b.CrimeRisk = (byte)Math.Max(0, b.CrimeRisk - 8);
            }
        }

        internal void RedirectToMovedBuilding(EntityId id)
        {
            foreach (var response in _active)
            {
                if (response.Target != id || response.Leaving) continue;
                Track(response);
                Head(response, id);
            }
        }

        // The station's campus decides its fleet: base vehicles, garages, the roof upgrade and the capacity bar.
        public int FleetSize(EntityId station) =>
            _buildings.IsAlive(station) && IsStation(_buildings.GetSimulationRef(station).Model)
                ? _buildings.FleetLimits.MaxVehicles(station) : 0;

        public static float ServiceSeconds(EmergencyServiceV2 service) => service switch
        {
            EmergencyServiceV2.Fire => 8,
            EmergencyServiceV2.Medical => 6,
            _ => 5
        };

        public int Deployed(EntityId station)
        {
            int count = 0;
            foreach (var r in _active) if (r.Station == station) count++;
            return count;
        }

        public bool SoundsSiren(EntityId vehicle) =>
            _trips.Vehicles.TryGetVehicle(vehicle, out var agent) && agent.HasPriority;

        public int Patrols(EntityId station)
        {
            int count = 0;
            foreach (var r in _active) if (r.Station == station && r.Patrolling) count++;
            return count;
        }

        public EmergencyFleetNotice Notice(EntityId station)
        {
            var notice = EmergencyFleetNotice.None;
            foreach (var r in _active)
            {
                if (r.Station != station || r.Phase != Phase.Waiting) continue;
                if (r.Target == station) return EmergencyFleetNotice.ReturnCut;
                notice = EmergencyFleetNotice.RouteCut;
            }
            return notice;
        }

        public bool TryGetHelicopterTarget(EntityId id, out HelicopterTargetV2 target)
        {
            target = default;
            if (!_buildings.TryGet(id, out var b)) return false;
            target = new HelicopterTargetV2(b);
            return true;
        }

        internal IReadOnlyList<Response> Responses => _active;

        internal EntityId HelicopterStation(EmergencyServiceV2 service, EntityId incident, Response ground, bool priorityAir = false)
        {
            if (!_buildings.TryGet(incident, out var site)) return default;
            RefreshStations();
            EntityId closest = default;
            float best = float.PositiveInfinity;
            foreach (var id in _stationIds)
            {
                ref var station = ref _buildings.GetSimulationRef(id);
                if (!Serves(station.Model, service) || station.Collapsed ||
                    station.Level == 0 || !station.RoofUpgraded || !ServiceCatalog.HasHelipad(station.Model) ||
                    service == EmergencyServiceV2.Police && Incidents != null && !HasDetentionRoom(in station)) continue;
                float distance = Vec3.DistanceSq(station.Position, site.Position);
                if (distance >= best) continue;
                best = distance;
                closest = id;
            }
            if (!closest.IsValid || priorityAir || ground == null || ground.Waiting) return closest;
            if (!_buildings.TryGet(ground.Station, out var origin)) return closest;
            // Dispatch air support for a ground trip longer than one large civic service area.
            const float MaxGroundApproach = 240;
            return _trips.Plan(origin.Access, site.Access, VehicleRole.Emergency, out _, out _) > MaxGroundApproach
                ? closest : default;
        }

        // Large or tall fires get a second engine; the caller tracks the first.
        public Response Dispatch(EmergencyServiceV2 service, EntityId incident)
        {
            if (!_buildings.TryGet(incident, out var site) || !site.Access.IsValid) return null;
            return DispatchCall(service, in site);
        }

        // Priority wildfire dispatch always mobilizes two fire engines when available.
        public Response DispatchDisasterFire(EntityId incident)
        {
            if (!_buildings.TryGet(incident, out var site) || !site.Access.IsValid) return null;
            return DispatchCall(EmergencyServiceV2.Fire, in site, wildfire: true);
        }

        private Response DispatchCall(EmergencyServiceV2 service, in BuildingEntity site, bool managed = false, bool wildfire = false)
        {
            if (service != EmergencyServiceV2.Fire || !wildfire && site.Type != CellType.Industrial && site.Height < 24)
                return DispatchUnit(service, site.Id, site.Access, managed);
            var existing = FindResponse(service, site.Id);
            if (existing != null) return existing;
            var first = DispatchUnit(service, site.Id, site.Access, managed);
            // The first vehicle can still occupy the only safe departure point.
            // Keep the unfilled request on its leader, without reserving a vehicle.
            if (first != null && DispatchUnit(service, site.Id, site.Access, managed) == null)
                first.SecondEngineRetry = RetrySeconds;
            return first;
        }

        private void RetrySecondEngine(Response first)
        {
            first.SecondEngineRetry = 0;
            if (first.Resolved || first.Target != first.Incident ||
                !_buildings.TryGet(first.Incident, out var site) || site.Collapsed ||
                first.ManagedIncident && site.FireRemaining <= 0 ||
                Responders(EmergencyServiceV2.Fire, first.Incident, false) >= 2) return;
            if (site.Access.IsValid &&
                DispatchUnit(EmergencyServiceV2.Fire, first.Incident, site.Access, first.ManagedIncident) != null) return;
            first.SecondEngineRetry = RetrySeconds;
        }

        private Response DispatchUnit(EmergencyServiceV2 service, EntityId incident, RoadAccessPoint site, bool managed = false)
        {
            EntityId nearest = default;
            RoadAccessPoint access = default;
            float best = float.PositiveInfinity;
            RefreshStations();
            foreach (var id in _stationIds)
            {
                ref var b = ref _buildings.GetSimulationRef(id);
                if (!Serves(b.Model, service) || b.Collapsed || Deployed(id) >= FleetSize(id) ||
                    managed && service == EmergencyServiceV2.Police && !HasDetentionRoom(in b)) continue;
                float distance = _trips.Plan(b.Access, site, VehicleRole.Emergency, out _, out _);
                if (distance >= best || !float.IsFinite(_trips.Plan(site, b.Access, VehicleRole.Emergency, out _, out _))) continue;
                best = distance;
                nearest = id;
                access = b.Access;
            }
            int selected = -1;
            bool reserve = managed && service == EmergencyServiceV2.Police;
            for (int i = 0; i < _active.Count; i++)
            {
                var r = _active[i];
                if (r.Service != service || r.Phase != Phase.Driving || !r.Resolved || r.Leaving ||
                    r.CarryingPatient || r.CarryingDetainee || !r.Patrolling && r.Target != r.Station ||
                    !_buildings.IsAlive(r.Station)) continue;
                ref var station = ref _buildings.GetSimulationRef(r.Station);
                if (station.Collapsed || reserve && !HasDetentionRoom(in station)) continue;
                float distance = _trips.PlanMoving(r.Vehicle, site, out _, out _);
                // At equal distance a patrol at the gate already occupies the spawn slot.
                if (distance < best || r.Patrolling && selected < 0 && nearest.IsValid && distance == best)
                {
                    best = distance;
                    selected = i;
                }
            }
            if (selected >= 0)
            {
                var old = _active[selected];
                _trips.PlanMoving(old.Vehicle, site, out float at, out float stop);
                if (service == EmergencyServiceV2.Fire && FindResponse(service, incident) != null &&
                    !TrySpaceSecondEngine(at, ref stop)) return null;
                // Scene owners may still hold the completed call. Transfer only its vehicle.
                var next = managed ? Rent() : new Response();
                next.Station = old.Station;
                next.Incident = next.Target = incident;
                next.Vehicle = old.Vehicle;
                next.Service = service;
                next.ManagedIncident = managed;
                next.ArrestReservation = reserve;
                _trips.Vehicles.RedirectEmergency(next.Vehicle, _trips.Route, stop);
                _trips.Vehicles.SetPriority(next.Vehicle, true);
                Track(next);
                _active[selected] = next;
                old.Vehicle = default;
                old.Returned = true;
                if (old.Patrolling && old.Reusable) _pool.Push(old);
                return next;
            }
            if (!nearest.IsValid) return null;
            if (!float.IsFinite(_trips.Plan(access, site, VehicleRole.Emergency, out float start, out float end)))
                return null;
            if (service == EmergencyServiceV2.Fire && FindResponse(service, incident) != null &&
                !TrySpaceSecondEngine(start, ref end)) return null;
            var vehicle = _trips.Vehicles.Spawn(VehicleRole.Emergency, _trips.Route, start, (byte)service, end);
            if (!vehicle.IsValid) return null;
            var response = managed ? Rent() : new Response();
            response.Station = nearest;
            response.Incident = response.Target = incident;
            response.Vehicle = vehicle;
            response.Service = service;
            response.ManagedIncident = managed;
            response.ArrestReservation = managed && service == EmergencyServiceV2.Police;
            _trips.Vehicles.SetPriority(vehicle, true);
            Track(response);
            _active.Add(response);
            return response;
        }

        // Drive to a separate curb position. Never offset an already parked vehicle.
        private bool TrySpaceSecondEngine(float start, ref float end)
        {
            var route = _trips.Route;
            var lane = _graph.EdgeLanes[route[route.Count - 1].Index];
            float spacing = VehicleSimulationV2.VehicleLength(VehicleRole.Emergency, (byte)EmergencyServiceV2.Fire) + 1f;
            if (end - spacing >= (route.Count == 1 ? start + spacing : 0f)) end -= spacing;
            else if (end + spacing <= lane.Length) end += spacing;
            else return false;
            return true;
        }

        // Road edits rebuild the lane graph and fleet; units reappear where they were and re-route from there.
        public void Rebind(LaneGraph graph, VehicleSimulationV2 vehicles)
        {
            _graph = graph;
            _trips = new AccessTrips(graph, vehicles, _buildings.Districts);
            Respawn(vehicles);
        }

        public SavedEmergencyUnit[] Capture()
        {
            var units = new SavedEmergencyUnit[_active.Count];
            for (int i = 0; i < units.Length; i++)
            {
                var r = _active[i];
                units[i] = new SavedEmergencyUnit
                {
                    Station = new SavedId(r.Station), Incident = new SavedId(r.Incident), Target = new SavedId(r.Target),
                    Origin = new SavedId(r.Origin), Service = (byte)r.Service, Phase = (byte)r.Phase, Timer = r.Timer,
                    Waited = r.Waited, RoadsideOffset = r.RoadsideOffset, Position = new SavedPoint(r.Position), Forward = new SavedPoint(r.Forward),
                    // Visual fire calls don't persist their incident clock across loads.
                    SecondEngineRetry = r.ManagedIncident ? r.SecondEngineRetry : 0,
                    Resolved = r.Resolved, Leaving = r.Leaving, Patrolling = r.Patrolling,
                    ManagedIncident = r.ManagedIncident, ArrestReservation = r.ArrestReservation,
                    CarryingDetainee = r.CarryingDetainee, CarryingPatient = r.CarryingPatient, LastPatrolEdge = new SavedId(r.LastPatrolEdge)
                };
            }
            return units;
        }

        // Loaded units are untrusted: a bad id or value drops that unit, never the city.
        public void Restore(SavedEmergencyUnit[] units)
        {
            foreach (var unit in units ?? Array.Empty<SavedEmergencyUnit>())
            {
                try
                {
                    if (unit.Service > (byte)EmergencyServiceV2.Police || unit.Phase > (byte)Phase.Waiting ||
                        !float.IsFinite(unit.Timer) || !float.IsFinite(unit.Waited)) continue;
                    var forward = unit.Forward.Value;
                    _active.Add(new Response
                    {
                        Station = unit.Station.Value, Incident = unit.Incident.Value, Target = unit.Target.Value,
                        Origin = unit.Origin.Value, Service = (EmergencyServiceV2)unit.Service, Phase = (Phase)unit.Phase,
                        Timer = unit.Timer, Waited = unit.Waited, Position = unit.Position.Value,
                        RoadsideOffset = unit.Phase == (byte)Phase.Parked ? CurbOffset :
                            Math.Abs(unit.RoadsideOffset) <= CurbOffset + .1f ? unit.RoadsideOffset : 0,
                        SecondEngineRetry = unit.Service == (byte)EmergencyServiceV2.Fire && unit.ManagedIncident &&
                            float.IsFinite(unit.SecondEngineRetry) ? Math.Clamp(unit.SecondEngineRetry, 0, RetrySeconds) : 0,
                        Forward = forward.LengthSq > 1e-6f ? forward : new Vec3(1, 0, 0),
                        Resolved = unit.Resolved, Leaving = unit.Leaving, Patrolling = unit.Patrolling,
                        ManagedIncident = unit.ManagedIncident, ArrestReservation = unit.ArrestReservation,
                        CarryingPatient = unit.Service == (byte)EmergencyServiceV2.Medical && unit.Resolved &&
                            (unit.CarryingPatient || unit.Target.Value.IsValid && unit.Target.Value != unit.Station.Value),
                        CarryingDetainee = unit.CarryingDetainee, LastPatrolEdge = unit.LastPatrolEdge.Value,
                        Reusable = unit.ManagedIncident || unit.Patrolling
                    });
                }
                catch (ArgumentException) { }
            }
            Respawn(_trips.Vehicles);
        }

        private void Respawn(VehicleSimulationV2 vehicles)
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var r = _active[i];
                r.Vehicle = vehicles.SpawnParked(VehicleRole.Emergency, (byte)r.Service, r.Position, r.Forward);
                if (!r.Vehicle.IsValid) { r.Resolved = r.Returned = true; _active.RemoveAt(i); continue; }
                if (r.Phase == Phase.Parked) continue;
                float waited = r.Waited;
                if (r.Target == default) Leave(r);
                else Head(r, r.Target);
                r.Waited = waited;
            }
        }

        public void Step(float dt)
        {
            if (!float.IsFinite(dt) || dt <= 0) return;
            _patrolClock -= dt;
            if (_patrolClock <= 0)
            {
                _patrolClock = PatrolSeconds;
                StartPatrols();
            }
            var vehicles = _trips.Vehicles;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var r = _active[i];
                Track(r);
                PatrolPass(r);
                if (r.Leaving && _buildings.TryGet(r.Origin, out _))
                {
                    r.Leaving = false;
                    r.Station = r.Origin;
                    if (r.Target == default) Head(r, r.Station);
                }
                if (!r.Leaving && !_buildings.TryGet(r.Station, out _))
                {
                    var old = r.Station;
                    var next = NearestStation(r.Service, r.Position);
                    if (next.IsValid) r.Station = next;
                    else { r.Leaving = true; r.Origin = old; }
                    if (r.Target == old) Home(r);
                }
                if (r.Target != r.Station && r.Target != default && !_buildings.TryGet(r.Target, out _)) Home(r);
                switch (r.Phase)
                {
                    case Phase.Driving:
                        if (!vehicles.TryGetVehicle(r.Vehicle, out var agent) || agent.Active && !agent.Parked) break;
                        if (r.Target == r.Station || r.Target == default)
                        {
                            if (r.CarryingDetainee && r.Target.IsValid)
                            {
                                if (TryDeliverDetainee(r)) { Retire(i); continue; }
                                WaitForDetention(r);
                                continue;
                            }
                            Retire(i);
                            continue;
                        }
                        if (r.Patrolling) Home(r);
                        else Park(r);
                        break;
                    case Phase.Parked:
                        r.Timer -= dt;
                        if (r.Timer > 0) break;
                        if (r.Target != r.Incident) { Home(r); break; }
                        if (r.ManagedIncident && r.Service == EmergencyServiceV2.Fire && Incidents != null)
                            break; // The incident owns suppression time, including the benefit from multiple responders.
                        if (r.Service == EmergencyServiceV2.Medical)
                        {
                            Incidents?.FinishScene(r.Service, r.Incident);
                            r.Resolved = true;
                            var hospital = NearestHospital(r);
                            r.CarryingPatient = _buildings.TryGet(hospital, out var destination) &&
                                destination.Model is BuildingModel.Hospital or BuildingModel.ProvincialHospital;
                            Head(r, hospital);
                            break;
                        }
                        if (r.ArrestReservation && Incidents?.FinishScene(r.Service, r.Incident) == true)
                        {
                            var detention = DetentionStation(r);
                            r.CarryingDetainee = true;
                            if (!detention.IsValid)
                            {
                                r.Resolved = true;
                                r.Target = r.Station;
                                WaitForDetention(r);
                                break;
                            }
                            r.Leaving = false;
                            r.Station = detention;
                        }
                        else r.ArrestReservation = false;
                        Home(r);
                        break;
                    case Phase.Waiting:
                        r.Waited += dt;
                        r.Timer -= dt;
                        if (r.Timer > 0) break;
                        if (r.CarryingDetainee && r.Waited >= StrandedRetrySeconds)
                        {
                            var detention = DetentionStation(r);
                            if (!detention.IsValid)
                            {
                                if (HasDetentionStation()) { WaitForDetention(r); break; }
                                r.CarryingDetainee = r.ArrestReservation = false;
                                Retire(i);
                                continue;
                            }
                            r.Leaving = false;
                            r.Station = detention;
                            Head(r, detention);
                            break;
                        }
                        if (r.Target == default && r.Waited >= GiveUpSeconds) { Retire(i); continue; }
                        if (r.Target != r.Station && r.Target != default && r.Waited >= GiveUpSeconds) { Home(r); break; }
                        float waited = r.Waited;
                        if (r.Target == default) Leave(r);
                        else Head(r, r.Target);
                        r.Waited = waited;
                        break;
                }
                if (r.SecondEngineRetry > 0 && (r.SecondEngineRetry -= dt) <= 0)
                    RetrySecondEngine(r);
            }
        }

        private void Track(Response r)
        {
            if (!_trips.Vehicles.SampleVehiclePose(r.Vehicle, out var position, out var forward, out _)) return;
            r.Position = position;
            if (r.RoadsideOffset != 0 && _trips.Vehicles.TryGetVehicle(r.Vehicle, out var car) && !car.Parked)
            {
                r.RoadsideOffset = car.PullingOver ? car.LateralPullOffset : 0;
                // Reconstruct the lane centre on reload using its normal, independent of steering.
                if (r.RoadsideOffset != 0) _graph.SampleLane(car.CurrentLane, car.Distance, out _, out forward);
            }
            if (forward.LengthSq > 1e-6f) r.Forward = forward;
        }

        private void Park(Response r)
        {
            var right = new Vec2(r.Forward.X, r.Forward.Z).Normalized.PerpRight;
            r.RoadsideOffset = CurbOffset;
            r.Position += new Vec3(right.X, 0, right.Z) * CurbOffset;
            _trips.Vehicles.ParkAtPose(r.Vehicle, r.Position, r.Forward);
            r.Phase = Phase.Parked;
            r.Timer = r.Target == r.Incident ? ServiceSeconds(r.Service) : HospitalSeconds;
        }

        // Each police station with idle units sends one more on a round, up to half its fleet (rounded up).
        private void StartPatrols()
        {
            RefreshStations();
            if (_stationIds.Count == 0) return;
            _buildings.CopyIds(_ids);
            if (_ids.Count < 2) return;
            foreach (var id in _stationIds)
            {
                ref var station = ref _buildings.GetSimulationRef(id);
                if (!Serves(station.Model, EmergencyServiceV2.Police) || station.Collapsed) continue;
                int fleet = FleetSize(id);
                if (Deployed(id) >= fleet || Patrols(id) >= (fleet + 1) / 2) continue;
                float radius = ServiceCoverageV2.Source(station).Radius;
                bool canDepart = _trips.HasPatrolOrigin(station.Access);
                for (int tries = 0; tries < _ids.Count; tries++)
                {
                    var stopId = _ids[(_patrolPick++ & int.MaxValue) % _ids.Count];
                    if (!canDepart) continue; // Advance the cursor even when every destination would fail.
                    ref var stop = ref _buildings.GetSimulationRef(stopId);
                    if (stopId == id || stop.Collapsed || stop.ParentBuildingId.IsValid ||
                        !stop.Access.IsValid || Vec3.DistanceSq(stop.Position, station.Position) > radius * radius) continue;
                    var vehicle = _trips.Depart(station.Access, stop.Access, VehicleRole.Emergency, (byte)EmergencyServiceV2.Police);
                    if (!vehicle.IsValid) continue;
                    var patrol = Rent();
                    patrol.Station = id;
                    patrol.Vehicle = vehicle;
                    patrol.Service = EmergencyServiceV2.Police;
                    patrol.Target = stopId;
                    patrol.Patrolling = patrol.Resolved = true;
                    Track(patrol);
                    _active.Add(patrol);
                    break;
                }
            }
        }

        private void Home(Response r)
        {
            r.CarryingPatient = false;
            r.SecondEngineRetry = 0;
            if (!r.CarryingDetainee) r.ArrestReservation = false;
            if (r.Leaving) Leave(r);
            else Head(r, r.Station);
        }

        private void Leave(Response r)
        {
            _trips.Vehicles.SetPriority(r.Vehicle, false);
            r.Target = default;
            r.Waited = 0;
            r.Resolved = true;
            if (_trips.PlanExit(r.RoadPosition, VehicleRole.Emergency, _buildings.Roads, out float start, r.Forward) &&
                Depart(r, start, float.PositiveInfinity))
            {
                r.Phase = Phase.Driving;
                return;
            }
            r.Phase = Phase.Waiting;
            r.Timer = Moving(r) ? .1f : r.RoadsideOffset != 0 ? .5f : StrandedRetrySeconds;
        }

        private void Head(Response r, EntityId target)
        {
            r.Target = target;
            r.Waited = 0;
            if (target == r.Station) r.Resolved = true;
            if (TryRoute(r))
            {
                r.Phase = Phase.Driving;
                _trips.Vehicles.SetPriority(r.Vehicle, !r.Patrolling && (!r.Resolved || r.CarryingPatient));
                return;
            }
            _trips.Vehicles.SetPriority(r.Vehicle, false);
            r.Phase = Phase.Waiting;
            r.Timer = Moving(r) ? .1f : r.RoadsideOffset != 0 ? .5f : target == r.Station ? StrandedRetrySeconds : RetrySeconds;
        }

        private bool TryRoute(Response r)
        {
            if (!_buildings.TryGet(r.Target, out var b)) return false;
            float start, end;
            float length = Moving(r)
                ? _trips.PlanMoving(r.Vehicle, b.Access, out start, out end)
                : _trips.PlanFrom(r.RoadPosition, b.Access, VehicleRole.Emergency, out start, out end, r.Forward);
            if (!float.IsFinite(length)) return false;
            if (r.Service == EmergencyServiceV2.Fire && r.Target == r.Incident && !r.Resolved &&
                FindResponse(r.Service, r.Incident) != r && !TrySpaceSecondEngine(start, ref end)) return false;
            return Depart(r, start, end);
        }

        private Vec3 LaneHeading(LaneId lane, float at)
        {
            _graph.SampleLane(lane, at, out _, out var heading);
            return heading;
        }

        private bool Moving(Response r) =>
            _trips.Vehicles.TryGetVehicle(r.Vehicle, out var car) && car.Active && !car.Parked;

        private bool Depart(Response r, float start, float end)
        {
            var vehicles = _trips.Vehicles;
            if (Moving(r))
            {
                // Keep driving through a connector or a lane change until the path can be spliced.
                if (!vehicles.CanRedirect(r.Vehicle) || !vehicles.TryGetVehicle(r.Vehicle, out var car) ||
                    car.CurrentLane != _trips.Route[0]) return false;
                vehicles.RedirectEmergency(r.Vehicle, _trips.Route, end);
                return true;
            }
            vehicles.ParkAtPose(r.Vehicle, r.Position, r.Forward);
            if (r.RoadsideOffset != 0 || Vec3.Dot(r.Forward, LaneHeading(_trips.Route[0], start)) <= 0)
                return vehicles.LeaveScene(r.Vehicle, _trips.Route, start, end, r.Position, r.Forward);
            return vehicles.UnparkAndRoute(r.Vehicle, _trips.Route, start, end);
        }

        private void Retire(int index)
        {
            var r = _active[index];
            _trips.Vehicles.Despawn(r.Vehicle);
            r.Vehicle = default;
            r.Resolved = r.Returned = true;
            _active.RemoveAt(index);
            if (r.Reusable) _pool.Push(r);
        }

        private EntityId NearestHospital(Response r)
        {
            EntityId nearest = r.Station;
            float best = float.PositiveInfinity;
            RefreshStations();
            foreach (var id in _stationIds)
            {
                ref var b = ref _buildings.GetSimulationRef(id);
                if (b.Collapsed || b.Model is not (BuildingModel.Hospital or BuildingModel.ProvincialHospital)) continue;
                float distance = _trips.PlanFrom(r.RoadPosition, b.Access, VehicleRole.Emergency, out _, out _, r.Forward);
                if (distance < best) { best = distance; nearest = id; }
            }
            return nearest;
        }

        // Owner demolished: hand the unit to the closest station of the same service that has room for it.
        // shortcut: straight-line distance, not route distance; fine while stations of one service are few.
        private EntityId NearestStation(EmergencyServiceV2 service, Vec3 from)
        {
            EntityId nearest = default;
            float best = float.PositiveInfinity;
            RefreshStations();
            foreach (var id in _stationIds)
            {
                if (!_buildings.TryGet(id, out var b) || !Serves(b.Model, service) || Deployed(id) >= FleetSize(id)) continue;
                float d = new Vec2(b.Position.X - from.X, b.Position.Z - from.Z).LengthSq;
                if (d < best) { best = d; nearest = id; }
            }
            return nearest;
        }

        private static bool IsStation(BuildingModel model) => Serves(model, EmergencyServiceV2.Fire) ||
            Serves(model, EmergencyServiceV2.Medical) || Serves(model, EmergencyServiceV2.Police);

        private static bool Serves(BuildingModel model, EmergencyServiceV2 service) => service switch
        {
            EmergencyServiceV2.Fire => model is BuildingModel.FireStation or BuildingModel.FireStationSmall or BuildingModel.ProvincialFireStation,
            EmergencyServiceV2.Medical => model is BuildingModel.Clinic or BuildingModel.Hospital or BuildingModel.ProvincialHospital,
            EmergencyServiceV2.Police => model is BuildingModel.PolicePost or BuildingModel.PoliceStation or BuildingModel.ProvincialPolice,
            _ => false
        };
    }

    public struct AudioSpatialAnchors
    {
        internal bool HasFire, HasSchool, HasUtility, HasConstruction;
        internal Vec3 Construction;
        internal Vec3 Fire, School, Utility;
        public bool HasPort;
        public Vec2 PortPos;
        public bool HasIndustrial;
        public Vec2 IndustrialPos;
        public bool HasMarket;
        public Vec2 MarketPos;
        public bool HasEmergency;
        public Vec2 EmergencyPos;
        public bool HasTransit;
        public Vec2 TransitPos;
    }

    public struct AudioSourcesV2
    {
        public float Roads, Traffic, Industrial, Commercial, Greenery, Residential, RiverMeters, SeaMeters;
        public float Market, Rural, Port, Motorbikes, Reflections;
        public AudioSpatialAnchors Anchors;

        internal AmbienceSample ForMix(float hour, float height, float rain) => new AmbienceSample
        {
            Active = true,
            Hour = hour,
            Height = height,
            Rain = rain,
            Traffic = this.Traffic,
            Reflections = Math.Min(1f, Reflections) * Math.Clamp(1f - height / 65f, 0f, 1f),
            Commercial = Math.Min(1, Commercial + Industrial * .5f),
            Greenery = Greenery,
            Residential = Residential,
            RiverMeters = RiverMeters,
            SeaMeters = SeaMeters,
            Industrial = Industrial,
            Market = Market,
            Rural = Rural,
            Port = Port,
            Motorbikes = Motorbikes
        };
    }

    public sealed class AudioSamplerV2 : IDisposable
    {
        public const float AnchorRadius = 180f;
        // The shared traffic index is refreshed every quarter second. Check current poses within the wider query.
        private const float TyrePassIndexPadding = 60f;

        private readonly RoadNetworkV2 _roads;
        private readonly BuildingManagerV2 _buildings;
        private readonly SpatialHash2D _sites, _traffic, _scooters;
        private readonly List<EntityId> _hits = new List<EntityId>(), _vehicles = new List<EntityId>(), _scooterVehicles = new List<EntityId>();

        public AudioSamplerV2(RoadNetworkV2 roads, BuildingManagerV2 buildings)
        {
            _roads = roads;
            _buildings = buildings;
            _sites = new SpatialHash2D(roads.WorldSize, 16);
            _traffic = new SpatialHash2D(roads.WorldSize, 16);
            _scooters = new SpatialHash2D(roads.WorldSize, 16);
            buildings.CopyIds(_hits);
            foreach (var id in _hits) BuildingChanged(id);
            buildings.BuildingChanged += BuildingChanged;
        }

        private static Bounds2D Point(Vec3 p) => new Bounds2D(p.X, p.Z, p.X, p.Z);
        private void BuildingChanged(EntityId id)
        {
            _sites.Remove(id);
            if (_buildings.TryGetAudioSource(id, out var position, out _, out _)) _sites.Insert(id, Point(position));
        }

        public void SyncVehicles(VehicleSimulationV2 vehicles)
        {
            foreach (var id in _vehicles) _traffic.Remove(id);
            _vehicles.Clear();
            foreach (var id in _scooterVehicles) _scooters.Remove(id);
            _scooterVehicles.Clear();
            for (int i = 0; i < vehicles.Count; i++)
            {
                var agent = vehicles.GetVehicle(i);
                if (agent.Active && !agent.Parked && !agent.ConcealedInParking &&
                    !(agent.Role == VehicleRole.Car && VehicleScaleCatalog.IsResidentBicycleVariant(agent.VisualVariant)) &&
                    vehicles.SampleVehiclePose(agent.Id, out var p, out _, out _))
                {
                    var pt = Point(p);
                    _traffic.Insert(agent.Id, pt);
                    _vehicles.Add(agent.Id);
                    if (agent.Role == VehicleRole.Car && VehicleScaleCatalog.IsResidentScooterVariant(agent.VisualVariant) &&
                        !VehicleScaleCatalog.IsResidentBicycleVariant(agent.VisualVariant))
                    {
                        _scooters.Insert(agent.Id, pt);
                        _scooterVehicles.Add(agent.Id);
                    }
                }
            }
        }

        private struct TyrePassVisitor : SpatialHash2D.IQueryVisitor
        {
            internal VehicleSimulationV2 Fleet;
            internal Vec3 Listener, Right;
            internal EntityId Followed, Recent, Best;
            internal float Gain, Pan;

            public void Visit(EntityId id)
            {
                if (id == Followed || id == Recent || !Fleet.TryGetVehicle(id, out var vehicle) ||
                    !vehicle.Active || vehicle.Parked || vehicle.ConcealedInParking || vehicle.Speed < AudioAcoustics.TyrePassMinSpeedMps ||
                    vehicle.Role == VehicleRole.Tram ||
                    (vehicle.Role == VehicleRole.Car && VehicleScaleCatalog.IsResidentBicycleVariant(vehicle.VisualVariant)) ||
                    !Fleet.SampleVehiclePose(id, out var position, out var forward, out _)) return;

                var offset = position - Listener;
                float gain = AudioAcoustics.TyrePassGain(offset.LengthSq, -Vec3.Dot(offset, forward), vehicle.Speed);
                if (gain <= Gain) return;
                Best = id;
                Gain = gain;
                Pan = Math.Clamp(Vec3.Dot(offset, Right) / AudioAcoustics.TyrePassRangeMeters, -1f, 1f);
            }
        }

        internal bool TryTyrePass(VehicleSimulationV2 fleet, Vec3 listener, Vec3 right, EntityId followed, EntityId recent,
            out EntityId vehicle, out float gain, out float pan)
        {
            var visitor = new TyrePassVisitor { Fleet = fleet, Listener = listener, Right = right, Followed = followed, Recent = recent };
            _traffic.VisitRadius(new Vec2(listener.X, listener.Z), AudioAcoustics.TyrePassRangeMeters + TyrePassIndexPadding, ref visitor);
            vehicle = visitor.Best;
            gain = visitor.Gain;
            pan = visitor.Pan;
            return vehicle.IsValid;
        }

        internal void NearbyTraffic(Vec2 center, List<EntityId> result) =>
            _traffic.QueryRadius(center, AnchorRadius + TyrePassIndexPadding, result);

        public AudioSourcesV2 Sample(Vec2 camTarget, float radius, CitizenAssignmentsV2 assignments = null, Func<EntityId, bool> building = null)
        {
            var sample = new AudioSourcesV2 { RiverMeters = 200, SeaMeters = 200 };
            if (!float.IsFinite(camTarget.LengthSq) || !float.IsFinite(radius) || radius <= 0) return sample;
            _roads.QueryEdgesInRadius(camTarget, radius, _hits);
            foreach (var id in _hits)
            {
                if (!_roads.TryGetEdge(id, out var edge) || edge.Elevation == RoadElevationMode.Tunnel) continue;
                edge.Curve.ClosestPoint(camTarget, out _, out float d);
                sample.Roads += Weight(d, radius);
            }
            _traffic.QueryRadius(camTarget, radius, _hits);
            sample.Traffic = Math.Min(1, _hits.Count * .15f);
            _scooters.QueryRadius(camTarget, radius, _hits);
            float scooterTraffic = Math.Min(1f, _hits.Count * .20f);

            float queryRadius = Math.Max(radius, AnchorRadius);
            float radiusSq = radius * radius;
            float anchorRadiusSq = AnchorRadius * AnchorRadius;
            float constructionSq = anchorRadiusSq, fireSq = anchorRadiusSq, schoolSq = anchorRadiusSq, utilitySq = anchorRadiusSq;
            float bestPortSq = anchorRadiusSq;
            float bestIndSq = anchorRadiusSq;
            float bestMarketSq = anchorRadiusSq;
            float bestEmergencySq = anchorRadiusSq;
            float bestTransitSq = anchorRadiusSq;

            _sites.QueryRadius(camTarget, queryRadius, _hits);
            foreach (var id in _hits)
            {
                if (!_buildings.TryGetAudioSource(id, out var position, out var type, out bool park, out var model)) continue;
                var pos2 = new Vec2(position.X, position.Z);
                float distSq = Vec2.DistanceSq(camTarget, pos2);

                if (building?.Invoke(id) == true)
                {
                    if (distSq < constructionSq)
                    {
                        sample.Anchors.HasConstruction = true;
                        sample.Anchors.Construction = position;
                        constructionSq = distSq;
                    }
                    continue;
                }
                ref var site = ref _buildings.GetSimulationRef(id);
                if (site.FireRemaining > 0 && distSq < fireSq)
                {
                    sample.Anchors.HasFire = true;
                    sample.Anchors.Fire = position;
                    fireSq = distSq;
                }
                if (site.Collapsed || site.Abandoned || site.FireRemaining > 0) continue;
                if (type == CellType.School && distSq < schoolSq && assignments?.Enrollment(id) > 0)
                {
                    sample.Anchors.HasSchool = true;
                    sample.Anchors.School = position;
                    schoolSq = distSq;
                }
                if (distSq < utilitySq && site.Powered && model is BuildingModel.WaterPump or BuildingModel.LargeWaterPump
                    or BuildingModel.SewagePlant or BuildingModel.WastewaterWorks)
                {
                    sample.Anchors.HasUtility = true;
                    sample.Anchors.Utility = position;
                    utilitySq = distSq;
                }
                bool isPort = IsPortAudioModel(model, type);
                bool isIndustrial = type == CellType.Industrial || BuildingRules.IsVietnamIndustrial(model);
                bool isMarket = IsMarketAudioModel(model);
                bool isRural = IsRuralAudioModel(model, type);
                bool isEmergency = IsEmergencyAudioModel(model);
                bool isTransit = BuildingRules.IsTransitStop(model) || BuildingRules.IsTransportLot(model);

                if (distSq <= radiusSq)
                {
                    float w = Weight(distSq, radius);
                    if (site.Height > 6f && distSq < 3600f)
                        sample.Reflections += Math.Min(1f, site.Height / 30f) * (1f - distSq / 3600f) * .24f;
                    if (isIndustrial && (assignments == null || site.Powered)) sample.Industrial += w;
                    if (type == CellType.Commercial) sample.Commercial += w;
                    if (type == CellType.Residential && site.ResidentCount > 0) sample.Residential += w;
                    if (park) sample.Greenery += w;
                    if (isMarket) sample.Market += w;
                    if (isRural) sample.Rural += w;
                    if (isPort) sample.Port += w;
                }

                if (distSq <= anchorRadiusSq)
                {
                    if (isPort && (!sample.Anchors.HasPort || distSq < bestPortSq))
                    {
                        sample.Anchors.HasPort = true;
                        sample.Anchors.PortPos = pos2;
                        bestPortSq = distSq;
                    }
                    if (isIndustrial && (!sample.Anchors.HasIndustrial || distSq < bestIndSq))
                    {
                        sample.Anchors.HasIndustrial = true;
                        sample.Anchors.IndustrialPos = pos2;
                        bestIndSq = distSq;
                    }
                    if (isMarket && (!sample.Anchors.HasMarket || distSq < bestMarketSq))
                    {
                        sample.Anchors.HasMarket = true;
                        sample.Anchors.MarketPos = pos2;
                        bestMarketSq = distSq;
                    }
                    if (isEmergency && (!sample.Anchors.HasEmergency || distSq < bestEmergencySq))
                    {
                        sample.Anchors.HasEmergency = true;
                        sample.Anchors.EmergencyPos = pos2;
                        bestEmergencySq = distSq;
                    }
                    if (isTransit && (!sample.Anchors.HasTransit || distSq < bestTransitSq))
                    {
                        sample.Anchors.HasTransit = true;
                        sample.Anchors.TransitPos = pos2;
                        bestTransitSq = distSq;
                    }
                }
            }

            sample.Motorbikes = scooterTraffic;

            var terrain = _buildings.Terrain;
            float spacing = terrain.VertexSpacing;
            int max = terrain.VertexResolution - 1;
            int x0 = Math.Max(0, (int)Math.Ceiling((camTarget.X - radius) / spacing));
            int x1 = Math.Min(max, (int)Math.Floor((camTarget.X + radius) / spacing));
            int z0 = Math.Max(0, (int)Math.Ceiling((camTarget.Z - radius) / spacing));
            int z1 = Math.Min(max, (int)Math.Floor((camTarget.Z + radius) / spacing));
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    float d = Vec2.DistanceSq(camTarget, new Vec2(x * spacing, z * spacing));
                    if (d > radius * radius || terrain.WaterDepth(x * spacing, z * spacing) <= 0) continue;
                    if (terrain.VertexWaterKind(x * terrain.VertexResolution + z) == WaterKind.Sea)
                        sample.SeaMeters = Math.Min(sample.SeaMeters, MathF.Sqrt(d));
                    else sample.RiverMeters = Math.Min(sample.RiverMeters, MathF.Sqrt(d));
                }
            return sample;
        }

        private static bool IsPortAudioModel(BuildingModel model, CellType type) =>
            BuildingRules.IsMarinePort(model) || model == BuildingModel.Harbor || type == CellType.PortYard;

        private static bool IsMarketAudioModel(BuildingModel model) =>
            model is BuildingModel.Market or BuildingModel.NightMarket or
                BuildingModel.VnWholesaleMarket or BuildingModel.VnSupermarket or BuildingModel.VnShophouseRow;

        private static bool IsRuralAudioModel(BuildingModel model, CellType type) =>
            BuildingRules.IsFarm(model) || BuildingRules.IsFarmFreightBuilding(model) ||
            model == BuildingModel.VnRuralHome || type == CellType.FarmField;

        private static bool IsEmergencyAudioModel(BuildingModel model) =>
            model is BuildingModel.FireStation or BuildingModel.FireStationSmall or BuildingModel.ProvincialFireStation or
                BuildingModel.Clinic or BuildingModel.Hospital or BuildingModel.ProvincialHospital or
                BuildingModel.PolicePost or BuildingModel.PoliceStation or BuildingModel.ProvincialPolice;

        private static float Weight(float distanceSq, float radius) => Math.Max(0, 1 - MathF.Sqrt(distanceSq) / radius);
        public void Dispose() => _buildings.BuildingChanged -= BuildingChanged;
    }
}
