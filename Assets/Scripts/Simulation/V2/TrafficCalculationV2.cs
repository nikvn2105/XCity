using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace XCity.V2
{
    public sealed class TrafficCalculationV2
    {
        public const float JamLoadThreshold = 0.85f;
        public const int JamMinSlowVehicles = 4;
        public const float SlowSpeedRatioThreshold = 0.35f;
        public const float MaxPhysicalTrafficLoad = 2.0f;
        // The headless assignment uses synthetic trips per economy tick. Calibrate its
        // per-lane capacity separately from the measured lane occupancy of the fleet.
        private const float AssignedTripsPerLaneCapacity = 8f;
        private const float GateSpawnGraceSeconds = 2f;
        private const double GateJamConfirmationSeconds = 3.5;

        private readonly RoadNetworkV2 _roads;
        private readonly BuildingManagerV2 _buildings;
        private readonly Assignment _sync = new Assignment();
        private int _request;

        // Bound physical fleet for 1:1 real-time traffic load & jam synchronization (0-alloc steady state).
        private LaneGraph _boundLanes;
        private VehicleSimulationV2 _boundFleet;
        private int _physRoadVersion = -1;
        private readonly List<EntityId> _physEdges = new List<EntityId>();
        private readonly Dictionary<EntityId, int> _physEdgeIndex = new Dictionary<EntityId, int>();
        private int[] _physDriveLanes = Array.Empty<int>();
        private float[] _physEdgeLength = Array.Empty<float>();
        private int[] _physVehCount = Array.Empty<int>();
        private int[] _physSlowCount = Array.Empty<int>();
        private float[] _physOccupied = Array.Empty<float>();
        private float[] _physSpeedRatioSum = Array.Empty<float>();
        private float[] _physMaxLaneDensity = Array.Empty<float>();
        private bool[] _physEdgeJammed = Array.Empty<bool>();
        private bool[] _physMapGateEdge = Array.Empty<bool>();
        private double[] _gateQueueSince = Array.Empty<double>();
        private float[] _laneOccupied = Array.Empty<float>();

        public bool HasTrafficJam { get; private set; }
        public float TripsPerTick { get; private set; }
        public int TrafficFlowPercent { get; private set; } = 100;
        public int CongestedRoadCount { get; private set; }
        public bool HasPhysicalFleet => _boundFleet != null && _boundLanes != null && _boundFleet.IsCurrent;

        public TrafficCalculationV2(BuildingManagerV2 buildings)
        {
            _buildings = buildings;
            _roads = buildings.Roads;
        }

        public void BindPhysicalFleet(LaneGraph lanes, VehicleSimulationV2 fleet)
        {
            lock (_roads.TrafficSync)
            {
                _boundLanes = lanes;
                _boundFleet = fleet;
                _physRoadVersion = -1;
                fleet?.BindTraffic(this);
                if (lanes != null && fleet != null && fleet.IsCurrent)
                    SyncFromPhysicalFleetLocked(lanes, fleet);
            }
        }

        public bool SyncPhysicalTraffic()
        {
            var lanes = _boundLanes;
            var fleet = _boundFleet;
            if (lanes == null || fleet == null || !fleet.IsCurrent) return false;
            lock (_roads.TrafficSync)
            {
                if (_boundLanes != lanes || _boundFleet != fleet || !fleet.IsCurrent) return false;
                SyncFromPhysicalFleetLocked(lanes, fleet);
                return true;
            }
        }

        public bool RefreshBoundDynamicCosts()
        {
            var lanes = _boundLanes;
            if (lanes == null || _boundFleet == null || !_boundFleet.IsCurrent) return false;
            lanes.RefreshDynamicCosts(_roads);
            return true;
        }

        public void SyncFromPhysicalFleet(LaneGraph lanes, VehicleSimulationV2 fleet)
        {
            if (lanes == null || fleet == null || !fleet.IsCurrent) return;
            lock (_roads.TrafficSync)
            {
                SyncFromPhysicalFleetLocked(lanes, fleet);
            }
        }

        public bool IsEdgeJammed(EntityId edgeId)
        {
            if (!edgeId.IsValid) return false;
            lock (_roads.TrafficSync)
            {
                if (HasPhysicalFleet && _physRoadVersion == _roads.Version)
                    return _physEdgeIndex.TryGetValue(edgeId, out int ei) &&
                        (uint)ei < (uint)_physEdgeJammed.Length && _physEdgeJammed[ei];
                return _roads.TryGetEdge(edgeId, out var edge) && edge.TrafficLoad >= 1f;
            }
        }

        // Estimated extra travel time as a multiple of free-flow time. The curve
        // starts at the routing free-flow threshold and tapers as queues grow.
        public static float DelayRatio(float load)
        {
            float excess = Math.Max(0f, load - EdgeLane.FreeFlowLoadThreshold);
            return 2f * (excess / (1f + excess));
        }

        private static float FlowRatio(float load) => 1f / (1f + DelayRatio(load));

        internal bool TryGetFrontageFlow(EntityId edgeId, out float flowPercent)
        {
            flowPercent = 100f;
            if (!_roads.TryGetEdge(edgeId, out var edge) || edge.Kind == RoadKind.Pedestrian) return false;
            flowPercent = 100f * FlowRatio(edge.TrafficLoad);
            return true;
        }

        private void EnsurePhysicalRoadCache()
        {
            if (_physRoadVersion == _roads.Version) return;
            _physRoadVersion = _roads.Version;
            _roads.CopyEdgeIds(_physEdges);
            int m = _physEdges.Count;
            if (_physDriveLanes.Length < m)
            {
                _physDriveLanes = new int[m];
                _physEdgeLength = new float[m];
                _physVehCount = new int[m];
                _physSlowCount = new int[m];
                _physOccupied = new float[m];
                _physSpeedRatioSum = new float[m];
                _physMaxLaneDensity = new float[m];
                _physEdgeJammed = new bool[m];
                _physMapGateEdge = new bool[m];
                _gateQueueSince = new double[m];
            }
            Array.Fill(_gateQueueSince, double.NaN, 0, m);
            _physEdgeIndex.Clear();
            for (int i = 0; i < m; i++)
            {
                var id = _physEdges[i];
                _physEdgeIndex[id] = i;
                _roads.TryGetEdge(id, out var edge);
                _physMapGateEdge[i] = IsMapGate(edge.StartNode) || IsMapGate(edge.EndNode);
                var profile = RoadProfile.Get(edge);
                int driveLanes = 0;
                for (int l = 0; l < profile.Lanes.Length; l++)
                {
                    if ((profile.Lanes[l].AllowedAgents & (RoadLaneAgents.Car | RoadLaneAgents.Freight)) != 0)
                        driveLanes++;
                }
                _physDriveLanes[i] = Math.Max(1, driveLanes);
                _physEdgeLength[i] = Math.Max(1f, edge.Length);
            }

            bool IsMapGate(EntityId node) => _roads.TryGetNode(node, out var roadNode) && roadNode.IsMapGate;
        }

        private void SyncFromPhysicalFleetLocked(LaneGraph lanes, VehicleSimulationV2 fleet)
        {
            EnsurePhysicalRoadCache();
            int edgeCount = _physEdges.Count;
            var edgeLanes = lanes.EdgeLanes;
            int laneCount = edgeLanes.Count;
            if (_laneOccupied.Length < laneCount)
                _laneOccupied = new float[laneCount];

            if (edgeCount > 0)
            {
                Array.Clear(_physVehCount, 0, edgeCount);
                Array.Clear(_physSlowCount, 0, edgeCount);
                Array.Clear(_physOccupied, 0, edgeCount);
                Array.Clear(_physSpeedRatioSum, 0, edgeCount);
                Array.Clear(_physMaxLaneDensity, 0, edgeCount);
                Array.Clear(_physEdgeJammed, 0, edgeCount);
            }
            if (laneCount > 0)
                Array.Clear(_laneOccupied, 0, laneCount);

            int fleetCount = fleet.Count;
            for (int i = 0; i < fleetCount; i++)
            {
                var v = fleet.GetVehicle(i);
                if (!v.Active || v.Parked || !v.CurrentLane.IsValid || v.CurrentLane.IsConnector) continue;
                int laneIdx = v.CurrentLane.Index;
                if ((uint)laneIdx >= (uint)laneCount) continue;
                var edgeLane = edgeLanes[laneIdx];
                if (!_physEdgeIndex.TryGetValue(edgeLane.EdgeId, out int ei)) continue;

                float headway = Math.Clamp(v.Length * 0.35f, 1.5f, 3.0f);
                float footprint = v.Length + headway;
                _physVehCount[ei]++;
                _physOccupied[ei] += footprint;
                _laneOccupied[laneIdx] += footprint;

                float speedLimitMps = Math.Max(1f, edgeLane.SpeedLimit / 3.6f);
                bool entering = _physMapGateEdge[ei] && v.SpawnAge < GateSpawnGraceSeconds;
                float speedRatio = entering ? 1f : Math.Clamp(v.Speed / speedLimitMps, 0f, 1f);
                _physSpeedRatioSum[ei] += speedRatio;
                if (speedRatio < SlowSpeedRatioThreshold)
                    _physSlowCount[ei]++;
            }

            for (int l = 0; l < laneCount; l++)
            {
                float occ = _laneOccupied[l];
                if (occ <= 0f) continue;
                var edgeLane = edgeLanes[l];
                if (!_physEdgeIndex.TryGetValue(edgeLane.EdgeId, out int ei)) continue;
                float laneDensity = occ / Math.Max(12f, edgeLane.Length);
                if (laneDensity > _physMaxLaneDensity[ei])
                    _physMaxLaneDensity[ei] = laneDensity;
            }

            int vehicles = 0;
            float weightedFlow = 0f;
            int jammedCount = 0;
            for (int i = 0; i < edgeCount; i++)
            {
                int count = _physVehCount[i];
                float value;
                bool edgeJammed;
                if (count == 0)
                {
                    value = 0f;
                    edgeJammed = false;
                }
                else
                {
                    float usableLaneMeters = Math.Max(12f, _physEdgeLength[i] * _physDriveLanes[i]);
                    float edgeDensity = _physOccupied[i] / usableLaneMeters;
                    float effectiveDensity = count >= JamMinSlowVehicles
                        ? Math.Max(edgeDensity, _physMaxLaneDensity[i] * 0.80f)
                        : edgeDensity;
                    float avgSpeedRatio = _physSpeedRatioSum[i] / count;
                    float slowness = 1f - avgSpeedRatio;
                    float queueWeight = Math.Clamp((_physSlowCount[i] - 1) / 3f, 0f, 1f);
                    float speedMultiplier = 0.85f + 0.35f * slowness + 0.65f * slowness * queueWeight;
                    value = Math.Clamp(effectiveDensity * speedMultiplier, 0f, MaxPhysicalTrafficLoad);
                    edgeJammed = value >= JamLoadThreshold && _physSlowCount[i] >= JamMinSlowVehicles;
                }

                if (_physMapGateEdge[i])
                {
                    if (!edgeJammed) _gateQueueSince[i] = double.NaN;
                    else
                    {
                        double now = fleet.SimulatedSeconds;
                        if (double.IsNaN(_gateQueueSince[i]) || now < _gateQueueSince[i]) _gateQueueSince[i] = now;
                        edgeJammed = now - _gateQueueSince[i] >= GateJamConfirmationSeconds;
                    }
                    if (!edgeJammed) value = Math.Min(value, JamLoadThreshold * .85f);
                }
                _roads.SetTrafficLoad(_physEdges[i], value);
                _physEdgeJammed[i] = edgeJammed;
                if (edgeJammed) jammedCount++;
                vehicles += count;
                weightedFlow += count * FlowRatio(value);
            }

            CongestedRoadCount = jammedCount;
            HasTrafficJam = jammedCount > 0;
            TrafficFlowPercent = vehicles == 0 ? 100 : (int)MathF.Round(100f * weightedFlow / vehicles);
        }

        public void Compute()
        {
            lock (_roads.TrafficSync)
            {
                _request++;
                _sync.Capture(_roads, _buildings);
                _sync.Route();
                Publish(_sync);
            }
        }

        public Task<bool> ComputeAsync()
        {
            var work = new Assignment();
            int request, version, buildingsVersion;
            lock (_roads.TrafficSync)
            {
                request = ++_request;
                version = _roads.Version;
                buildingsVersion = _buildings.Version;
                work.Capture(_roads, _buildings);
            }
            return Task.Run(() =>
            {
                work.Route();
                lock (_roads.TrafficSync)
                {
                    if (request != _request || version != _roads.Version || buildingsVersion != _buildings.Version) return false;
                    Publish(work);
                    return true;
                }
            });
        }

        private void Publish(Assignment work)
        {
            TripsPerTick = work.Trips;
            if (_boundFleet != null && _boundLanes != null && _boundFleet.IsCurrent)
            {
                SyncFromPhysicalFleetLocked(_boundLanes, _boundFleet);
                return;
            }

            float totalTrips = 0f, weightedFlow = 0f;
            int jammedCount = 0;
            for (int i = 0; i < work.EdgeIds.Count; i++)
            {
                float trips = (work.First[i] + work.Second[i]) * .5f;
                float value = trips / work.Capacity[i];
                _roads.SetTrafficLoad(work.EdgeIds[i], value);
                if (value >= 1) jammedCount++;
                totalTrips += trips;
                weightedFlow += trips * FlowRatio(value);
            }
            CongestedRoadCount = jammedCount;
            HasTrafficJam = jammedCount > 0;
            TrafficFlowPercent = totalTrips == 0f ? 100 : (int)MathF.Round(100f * weightedFlow / totalTrips);
        }

        private sealed class Assignment
        {
            private struct Arc { internal int From, To, Edge, Next; }
            private struct Visit { internal int Node; internal float Cost; }
            private readonly List<EntityId> _nodes = new List<EntityId>(), _buildings = new List<EntityId>();
            internal readonly List<EntityId> EdgeIds = new List<EntityId>();
            private readonly Dictionary<EntityId, int> _nodeIndex = new Dictionary<EntityId, int>(), _edgeIndex = new Dictionary<EntityId, int>();
            private readonly List<Arc> _arcs = new List<Arc>();
            private readonly List<Visit> _heap = new List<Visit>();
            private int[] _heads = Array.Empty<int>(), _previous = Array.Empty<int>(), _groups = Array.Empty<int>();
            private int[] _retail = Array.Empty<int>(), _industry = Array.Empty<int>();
            private (int X, int Z)[] _cells = Array.Empty<(int, int)>();
            private float[] _homes = Array.Empty<float>(), _distance = Array.Empty<float>(), _seconds = Array.Empty<float>();
            internal float[] First = Array.Empty<float>(), Second = Array.Empty<float>();
            internal float Trips;
            internal float[] Capacity = Array.Empty<float>();

            private int Group(int i)
            {
                while (i != _groups[i]) { _groups[i] = _groups[_groups[i]]; i = _groups[i]; }
                return i;
            }

            internal void Capture(RoadNetworkV2 roads, BuildingManagerV2 buildings)
            {
                roads.CopyNodeIds(_nodes);
                roads.CopyEdgeIds(EdgeIds);
                buildings.CopyIds(_buildings);
                int n = _nodes.Count, m = EdgeIds.Count;
                if (_heads.Length < n)
                {
                    _heads = new int[n]; _previous = new int[n]; _groups = new int[n];
                    _retail = new int[n]; _industry = new int[n]; _homes = new float[n]; _distance = new float[n];
                    _cells = new (int, int)[n];
                }
                if (_seconds.Length < m)
                {
                    _seconds = new float[m]; First = new float[m]; Second = new float[m]; Capacity = new float[m];
                }
                _nodeIndex.Clear(); _edgeIndex.Clear(); _arcs.Clear();
                Array.Clear(_homes, 0, n); Array.Clear(_retail, 0, n); Array.Clear(_industry, 0, n);
                Array.Clear(First, 0, m); Array.Clear(Second, 0, m);
                bool cluster = n > 2000;
                for (int i = 0; i < n; i++)
                {
                    _nodeIndex.Add(_nodes[i], i);
                    _heads[i] = -1; _groups[i] = i;
                    if (!cluster) continue;
                    roads.TryGetNode(_nodes[i], out var node);
                    _cells[i] = ((int)MathF.Floor(node.Position.X / 32), (int)MathF.Floor(node.Position.Z / 32));
                }
                for (int i = 0; i < m; i++)
                {
                    _edgeIndex.Add(EdgeIds[i], i);
                    roads.TryGetEdge(EdgeIds[i], out var edge);
                    var profile = RoadProfile.Get(edge);
                    bool forward = false, reverse = false;
                    int lanes = 0;
                    foreach (var lane in profile.Lanes)
                    {
                        if ((lane.AllowedAgents & (RoadLaneAgents.Car | RoadLaneAgents.Freight)) == 0) continue;
                        if (lane.Forward ^ edge.RunsInReverse) forward = true;
                        else reverse = true;
                        lanes++;
                    }
                    Capacity[i] = Math.Max(1, lanes) * AssignedTripsPerLaneCapacity;
                    _seconds[i] = edge.Length * 3.6f / profile.SpeedLimit;
                    int a = _nodeIndex[edge.StartNode], b = _nodeIndex[edge.EndNode];
                    if (forward) AddArc(a, b, i);
                    if (reverse) AddArc(b, a, i);
                    // Aggregate trips only across two-way roads inside a cell. Routing still traverses
                    // the real edges, preserving one-way roads, disconnected decks and junctions.
                    if (cluster && forward && reverse && _cells[a] == _cells[b])
                    {
                        int ga = Group(a), gb = Group(b);
                        _groups[Math.Max(ga, gb)] = Math.Min(ga, gb);
                    }
                }
                foreach (var id in _buildings)
                {
                    ref var building = ref buildings.GetSimulationRef(id);
                    if (!UtilitiesV2.IsZone(building.Type) || !_edgeIndex.TryGetValue(building.Access.EdgeId, out int edgeIndex)) continue;
                    roads.TryGetEdge(building.Access.EdgeId, out var edge);
                    if (edge.Kind == RoadKind.Pedestrian) continue;
                    int at = Group(_nodeIndex[building.Access.Distance < edge.Length / 2 ? edge.StartNode : edge.EndNode]);
                    if (building.Type == CellType.Residential)
                    {
                        float trips = Math.Max((int)building.ResidentCount, 1) / 32f;
                        _homes[at] += trips;
                        // Frontage traffic exists even when both access points use the same junction.
                        First[edgeIndex] += trips;
                        Second[edgeIndex] += trips;
                    }
                    else if (building.Type == CellType.Commercial) _retail[at] += ServiceCatalog.Jobs(UtilitiesV2.Facts(building));
                    else _industry[at] += ServiceCatalog.Jobs(UtilitiesV2.Facts(building));
                }
            }

            private void AddArc(int from, int to, int edge)
            {
                _arcs.Add(new Arc { From = from, To = to, Edge = edge, Next = _heads[to] });
                _heads[to] = _arcs.Count - 1;
            }

            internal void Route()
            {
                Trips = 0;
                Assign(_retail, First, false);
                Assign(_industry, First, false);
                Assign(_retail, Second, true);
                Assign(_industry, Second, true);
            }

            private void Assign(int[] destinations, float[] loads, bool congested)
            {
                for (int i = 0; i < _nodes.Count; i++)
                {
                    _previous[i] = -1;
                    _distance[i] = float.PositiveInfinity;
                    if (destinations[i] <= 0) continue;
                    _distance[i] = 0;
                    Push(new Visit { Node = i });
                }
                while (_heap.Count != 0)
                {
                    var best = Pop();
                    if (best.Cost != _distance[best.Node]) continue;
                    for (int arc = _heads[best.Node]; arc >= 0; arc = _arcs[arc].Next)
                    {
                        var a = _arcs[arc];
                        float cost = best.Cost + _seconds[a.Edge] * (congested ? 1f + DelayRatio(First[a.Edge] / Capacity[a.Edge]) : 1);
                        if (cost >= _distance[a.From]) continue;
                        _distance[a.From] = cost;
                        _previous[a.From] = arc;
                        Push(new Visit { Node = a.From, Cost = cost });
                    }
                }
                for (int i = 0; i < _nodes.Count; i++)
                {
                    if (_homes[i] <= 0) continue;
                    if (congested && !float.IsPositiveInfinity(_distance[i])) Trips += _homes[i] * .5f;
                    int node = i;
                    while (_previous[node] >= 0)
                    {
                        var a = _arcs[_previous[node]];
                        loads[a.Edge] += _homes[i] * .5f;
                        // The next node is the destination of this incoming arc.
                        node = a.To;
                    }
                }
            }

            private void Push(Visit visit)
            {
                int i = _heap.Count;
                _heap.Add(visit);
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (_heap[parent].Cost <= visit.Cost) break;
                    _heap[i] = _heap[parent];
                    i = parent;
                }
                _heap[i] = visit;
            }

            private Visit Pop()
            {
                var result = _heap[0];
                int count = _heap.Count - 1;
                var last = _heap[count];
                _heap.RemoveAt(count);
                if (count == 0) return result;
                int i = 0;
                while (i * 2 + 1 < count)
                {
                    int child = i * 2 + 1;
                    if (child + 1 < count && _heap[child + 1].Cost < _heap[child].Cost) child++;
                    if (_heap[child].Cost >= last.Cost) break;
                    _heap[i] = _heap[child];
                    i = child;
                }
                _heap[i] = last;
                return result;
            }
        }
    }
}
