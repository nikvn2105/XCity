using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace XCity.V2
{
    public sealed class TrafficCalculationV2
    {
        private readonly RoadNetworkV2 _roads;
        private readonly BuildingManagerV2 _buildings;
        private readonly Assignment _sync = new Assignment();
        private int _request;
        public bool HasTrafficJam { get; private set; }
        public float TripsPerTick { get; private set; }
        public int TrafficFlowPercent { get; private set; } = 100;

        public TrafficCalculationV2(BuildingManagerV2 buildings)
        {
            _buildings = buildings;
            _roads = buildings.Roads;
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
            float load = 0, delay = 0;
            bool jammed = false;
            for (int i = 0; i < work.EdgeIds.Count; i++)
            {
                float value = (work.First[i] + work.Second[i]) * .5f / work.Lanes[i];
                _roads.SetTrafficLoad(work.EdgeIds[i], value);
                jammed |= value >= 1;
                load += value;
                delay += value * Math.Min(value, 4);
            }
            HasTrafficJam = jammed;
            TripsPerTick = work.Trips;
            TrafficFlowPercent = load == 0 ? 100 : (int)Math.Round(100 * load / (load + delay));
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
            internal int[] Lanes = Array.Empty<int>();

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
                    _seconds = new float[m]; First = new float[m]; Second = new float[m]; Lanes = new int[m];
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
                    Lanes[i] = Math.Max(1, lanes);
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
                        float cost = best.Cost + _seconds[a.Edge] * (congested ? 1 + First[a.Edge] / Lanes[a.Edge] : 1);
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
