using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum LanePreference : byte
    {
        Neutral = 0,
        InnerLane = 1,
        OuterLane = 2
    }

    // Lane IDs belong to one built graph version.
    public readonly struct LaneId : IEquatable<LaneId>
    {
        private readonly int _value;
        internal LaneId(int index, bool connector) => _value = (connector ? -1 : 1) * (index + 1);
        public static LaneId Invalid => default;
        public bool IsValid => _value != 0;
        public bool IsConnector => _value < 0;
        public int Index => Math.Abs(_value) - 1;
        public bool Equals(LaneId other) => _value == other._value;
        public override bool Equals(object obj) => obj is LaneId id && Equals(id);
        public override int GetHashCode() => _value;
        public static bool operator ==(LaneId a, LaneId b) => a.Equals(b);
        public static bool operator !=(LaneId a, LaneId b) => !a.Equals(b);
    }

    // Distance on a bend differs between the inner and outer lanes. Invert a table
    // for the offset curve, then evaluate the actual offset and its derivative.
    internal sealed class OffsetLaneCurve
    {
        private readonly CubicBezier3D _curve;
        private readonly float _offset, _start, _end;
        private readonly float[] _lengths;
        internal readonly Bounds2D Bounds;
        public float Length => _lengths[_lengths.Length - 1];
        public OffsetLaneCurve(RoadEdge edge, float offset, float startTrim, float endTrim, bool forward)
        {
            _curve = edge.Curve;
            _offset = offset;
            Bounds = _curve.ComputeBounds2D(Math.Abs(offset));
            float a = _curve.ParameterAtDistance(startTrim), b = _curve.ParameterAtDistance(edge.Length - endTrim);
            _start = forward ? a : b;
            _end = forward ? b : a;
            int steps = Math.Max(32, (int)Math.Ceiling((edge.Length - startTrim - endTrim) / 2f));
            _lengths = new float[steps + 1];
            Evaluate(_start, out var last, out _);
            for (int i = 1; i <= steps; i++)
            {
                Evaluate(Parameter(i), out var point, out _);
                _lengths[i] = _lengths[i - 1] + (point - last).Length;
                last = point;
            }
        }
        private float Parameter(float step) => _start + (_end - _start) * (step / (_lengths.Length - 1));
        private void Evaluate(float t, out Vec3 pos, out Vec3 tangent)
        {
            var d = _curve.Derivative(t);
            var horizontal = new Vec2(d.X, d.Z);
            var right = (horizontal.LengthSq > 0 ? horizontal : new Vec2(_curve.Tangent(t).X, _curve.Tangent(t).Z)).Normalized.PerpRight;
            pos = _curve.Evaluate(t) + new Vec3(right.X, 0, right.Z) * _offset;
            var second = _curve.SecondDerivative(t);
            var dr = new Vec2(second.Z, -second.X);
            if (horizontal.Length > 1e-6f)
                dr = (dr - right * Vec2.Dot(right, dr)) / horizontal.Length;
            tangent = horizontal.Length > 1e-6f ? (d + new Vec3(dr.X, 0, dr.Z) * _offset).Normalized : _curve.Tangent(t);
            if (_start > _end) tangent = tangent * -1;
        }
        // Convert a roadside anchor on the centre spline to directed offset-lane metres.
        internal float DistanceAtReference(float distance)
        {
            if (distance < 0 || distance > _curve.Length) return -1;
            return DistanceAtParameter(_curve.ParameterAtDistance(distance));
        }
        // A gate on the trimmed part of this road uses the nearest directed lane end.
        // Keep the usual 2 m clearance there, without moving gates already on the lane.
        internal float DistanceAtGate(float distance)
        {
            if (!(distance >= 0 && distance <= _curve.Length)) return -1;
            float t = _curve.ParameterAtDistance(distance);
            float at = DistanceAtParameter(t);
            if (at >= 0) return at;
            if (Length < 4) return -1;
            return (_start < _end ? t < _start : t > _start) ? 2 : Length - 2;
        }

        internal float DistanceAtParameter(float t)
        {
            float span = _end - _start;
            if (MathF.Abs(span) < 1e-6f) return 0f;
            float f = (t - _start) / span;
            if (!(f >= 0 && f <= 1)) return -1;
            float index = f * (_lengths.Length - 1);
            int lower = Math.Min((int)index, _lengths.Length - 2);
            return _lengths[lower] + (index - lower) * (_lengths[lower + 1] - _lengths[lower]);
        }
        public void Sample(float s, out Vec3 pos, out Vec3 tangent) => Evaluate(ParameterAt(s), out pos, out tangent);
        internal float ParameterAt(float s)
        {
            if (s <= 0) return _start;
            if (s >= Length) return _end;
            int lo = 0, hi = _lengths.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (_lengths[mid] <= s) lo = mid; else hi = mid;
            }
            float span = _lengths[hi] - _lengths[lo];
            return Parameter(lo + (span > 0 ? (s - _lengths[lo]) / span : 0));
        }
    }

    public sealed class EdgeLane
    {
        public LaneId Id { get; internal set; }
        public LaneId LeftAdjacentLane { get; internal set; }
        public LaneId RightAdjacentLane { get; internal set; }
        public readonly EntityId EdgeId, FromNode, ToNode;
        public readonly int LaneIndex;
        public readonly bool Forward;
        public readonly RoadLaneAgents AllowedAgents;
        public readonly float LateralOffset, Width, SpeedLimit, StartTrim, EndTrim, Length;
        public readonly Vec3 StartPos, StartTangent, EndPos, EndTangent;
        internal readonly OffsetLaneCurve Geometry;
        internal readonly Vec2[] SearchPoints;
        internal readonly float BaseSeconds;
        internal float Seconds;
        internal const float FreeFlowLoadThreshold = 0.35f;
        internal static float ComputeCongestedSeconds(float baseSeconds, float trafficLoad)
        {
            if (!(trafficLoad > FreeFlowLoadThreshold)) return baseSeconds;
            float excess = trafficLoad - FreeFlowLoadThreshold;
            // Steep quadratic congestion penalty above free-flow threshold so parallel uncongested roads
            // become cheaper for A* while keeping heuristic admissible (multiplier >= 1).
            return baseSeconds * (1f + excess * 2f + excess * excess * 8f);
        }
        internal EdgeLane(RoadEdge edge, RoadProfile profile, int index, float startTrim, float endTrim)
        {
            var spec = profile.Lanes[index];
            EdgeId = edge.Id;
            LaneIndex = index;
            Forward = spec.Forward ^ edge.RunsInReverse;
            FromNode = Forward ? edge.StartNode : edge.EndNode;
            ToNode = Forward ? edge.EndNode : edge.StartNode;
            LateralOffset = spec.LateralOffset;
            Width = spec.Width;
            SpeedLimit = profile.SpeedLimit;
            AllowedAgents = spec.AllowedAgents;
            StartTrim = startTrim;
            EndTrim = endTrim;
            Geometry = new OffsetLaneCurve(edge, LateralOffset, startTrim, endTrim, Forward);
            Length = Geometry.Length;
            Geometry.Sample(0, out StartPos, out StartTangent);
            Geometry.Sample(Length, out EndPos, out EndTangent);
            // FindNearestLane uses the same 4 m polyline until the graph is rebuilt.
            int steps = Math.Max(1, (int)Math.Ceiling(Length / 4));
            SearchPoints = new Vec2[steps];
            for (int i = 1; i <= steps; i++)
            {
                Geometry.Sample(Length * i / steps, out var point, out _);
                SearchPoints[i - 1] = new Vec2(point.X, point.Z);
            }
            BaseSeconds = Length * 3.6f / SpeedLimit;
            Seconds = ComputeCongestedSeconds(BaseSeconds, edge.TrafficLoad);
        }
    }

    public sealed class ConnectorLane
    {
        public LaneId Id { get; internal set; }
        public EntityId NodeId { get; internal set; }
        public LaneId Incoming { get; internal set; }
        public LaneId Outgoing { get; internal set; }
        internal LaneTurnMask Turn { get; set; }
        private CubicBezier3D _curve;
        internal Bounds2D Bounds { get; private set; }
        // A cubic representation for geometric queries. Bend travel uses Sample and Length.
        public CubicBezier3D Curve
        {
            get => _curve;
            internal set
            {
                _curve = value;
                Bounds = value.ComputeBounds2D(0.002f);
            }
        }
        public RoadLaneAgents AllowedAgents { get; internal set; }
        private RoadBend _bend;
        private float _offset;
        private bool _reverse;
        private float[] _bendDistances;
        public float Length => _bendDistances == null ? Curve.Length : _bendDistances[_bendDistances.Length - 1];

        internal void SetBend(RoadBend bend, float offset, bool reverse)
        {
            _bend = bend; _offset = offset; _reverse = reverse;
            _bendDistances = new float[bend.Segments(Math.Abs(offset)) + 1];
            var previous = bend.Point(reverse ? 1 : 0, offset);
            for (int i = 1; i < _bendDistances.Length; i++)
            {
                float fraction = i / (float)(_bendDistances.Length - 1);
                var point = bend.Point(reverse ? 1 - fraction : fraction, offset);
                _bendDistances[i] = _bendDistances[i - 1] + (point - previous).Length;
                previous = point;
            }
        }

        internal void Sample(float distance, out Vec3 position, out Vec3 tangent)
        {
            if (_bendDistances == null)
            {
                Curve.SampleAtDistance(distance, out position, out tangent);
                return;
            }
            distance = Math.Clamp(distance, 0, Length);
            int lo = 0, hi = _bendDistances.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (_bendDistances[mid] <= distance) lo = mid;
                else hi = mid;
            }
            float seg = _bendDistances[hi] - _bendDistances[lo];
            float fraction = (lo + (seg > 1e-6f ? (distance - _bendDistances[lo]) / seg : 0f)) / (_bendDistances.Length - 1);
            _bend.Sample(_reverse ? 1 - fraction : fraction, _offset, out position, out tangent);
            if (_reverse) tangent = tangent * -1;
        }
        // Global connector indices, including indices above 63 at busy junctions.
        internal readonly List<int> Conflicts = new List<int>();
        public IReadOnlyList<int> ConflictIndices => Conflicts;
    }

    // A search owns its heap and predecessor table. Link tags identify the
    // traversed lane or sidewalk even when several links join the same nodes.
    internal sealed class RouteGraph
    {
        private readonly List<Vec3> _positions = new List<Vec3>();
        private readonly List<List<(int To, int Tag, float Cost, RoadLaneAgents Agents)>> _links =
            new List<List<(int, int, float, RoadLaneAgents)>>();
        private (int Vertex, float Priority, float Cost)[] _heap = Array.Empty<(int, float, float)>();
        private int _heapCount;
        private float[] _cost = Array.Empty<float>();
        private int[] _prev = Array.Empty<int>(), _tag = Array.Empty<int>();
        private uint[] _costGeneration = Array.Empty<uint>();
        private uint _generation;
        public int Add(Vec3 p)
        {
            _positions.Add(p);
            _links.Add(new List<(int, int, float, RoadLaneAgents)>());
            return _positions.Count - 1;
        }
        public void Link(int from, int to, int tag, float cost, RoadLaneAgents agents) =>
            _links[from].Add((to, tag, cost, agents));
        internal void UpdateEdgeLaneCosts(List<EdgeLane> lanes)
        {
            int laneCount = lanes.Count;
            int vertexCount = _links.Count;
            for (int v = laneCount; v < vertexCount; v++)
            {
                var list = _links[v];
                int count = list.Count;
                for (int j = 0; j < count; j++)
                {
                    var link = list[j];
                    if ((uint)link.To < (uint)laneCount)
                    {
                        float newCost = lanes[link.To].Seconds;
                        if (link.Cost != newCost)
                            list[j] = (link.To, link.Tag, newCost, link.Agents);
                    }
                }
            }
        }
        private void Push(int vertex, float estimate)
        {
            float cost = _cost[vertex];
            float priority = cost + estimate;
            if (_heapCount == _heap.Length)
                Array.Resize(ref _heap, Math.Max(64, _heapCount * 2));
            int i = _heapCount++;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (_heap[parent].Priority <= priority) break;
                _heap[i] = _heap[parent];
                i = parent;
            }
            _heap[i] = (vertex, priority, cost);
        }
        private (int Vertex, float Priority, float Cost) Pop()
        {
            var first = _heap[0];
            int count = --_heapCount;
            var last = _heap[count];
            if (count == 0) return first;
            int i = 0;
            while (2 * i + 1 < count)
            {
                int child = 2 * i + 1;
                if (child + 1 < count && _heap[child + 1].Priority < _heap[child].Priority) child++;
                if (_heap[child].Priority >= last.Priority) break;
                _heap[i] = _heap[child];
                i = child;
            }
            _heap[i] = last;
            return first;
        }
        public bool Find(
            int start,
            int goal,
            RoadLaneAgents agent,
            float maxSpeed,
            List<int> tags,
            bool loop = false,
            int laneCount = 0,
            HashSet<int> excluded = null,
            LanePreference lanePreference = LanePreference.Neutral,
            byte[] laneKinds = null,
            bool[] innerRightTurnConnectors = null)
        {
            tags.Clear();
            if ((uint)start >= _positions.Count || (uint)goal >= _positions.Count) return false;
            int seed = loop ? _positions.Count : start;
            if (_costGeneration.Length <= _positions.Count)
            {
                _cost = new float[_positions.Count + 1];
                _prev = new int[_cost.Length];
                _tag = new int[_cost.Length];
                _costGeneration = new uint[_cost.Length];
            }
            // Zero marks unused slots, including the new slots after graph growth.
            if (unchecked(++_generation) == 0)
            {
                Array.Clear(_costGeneration, 0, _costGeneration.Length);
                _generation = 1;
            }
            uint generation = _generation;
            _heapCount = 0;
            _cost[seed] = 0;
            _costGeneration[seed] = generation;
            Push(seed, Estimate(seed));
            while (_heapCount > 0)
            {
                var current = Pop();
                int from = current.Vertex;
                // Compare stored costs. Recomputing the priority can round differently on Mono.
                if (current.Cost > _cost[from]) continue;
                if (from == goal)
                {
                    for (int i = goal; i != seed; i = _prev[i]) tags.Add(_tag[i]);
                    tags.Reverse();
                    return true;
                }
                foreach (var link in _links[from == _positions.Count ? start : from])
                {
                    if (excluded != null && excluded.Contains(link.Tag)) continue;
                    if (loop && from == seed && start < laneCount && link.To < laneCount) continue;
                    float cost = link.Cost;
                    if (lanePreference != LanePreference.Neutral)
                    {
                        if (link.To < laneCount)
                        {
                            if (link.To != start && link.To != goal && laneKinds != null)
                            {
                                byte kind = laneKinds[link.To];
                                if (from >= laneCount)
                                {
                                    if (lanePreference == LanePreference.InnerLane && kind == 2)
                                        cost = cost * 1.65f + 2.5f;
                                    else if (lanePreference == LanePreference.OuterLane && kind == 1)
                                        cost = cost * 1.45f + 1.5f;
                                }
                                else
                                {
                                    if (lanePreference == LanePreference.InnerLane && kind == 2)
                                        cost += 1.5f;
                                    else if (lanePreference == LanePreference.OuterLane && kind == 1)
                                        cost += 1.5f;
                                }
                            }
                        }
                        else if (lanePreference == LanePreference.InnerLane && innerRightTurnConnectors != null)
                        {
                            int connectorIndex = link.To - laneCount;
                            if ((uint)connectorIndex < (uint)innerRightTurnConnectors.Length && innerRightTurnConnectors[connectorIndex])
                                cost += 6f;
                        }
                    }
                    float next = _cost[from] + cost;
                    if ((link.Agents & agent) == 0) continue;
                    int to = link.To;
                    float previous = _costGeneration[to] == generation ? _cost[to] : float.PositiveInfinity;
                    if (next >= previous) continue;
                    _cost[to] = next;
                    _costGeneration[to] = generation;
                    _prev[to] = from;
                    _tag[to] = link.Tag;
                    Push(to, Estimate(to));
                }
            }
            return false;
            float Estimate(int vertex) => (_positions[vertex == _positions.Count ? start : vertex] - _positions[goal]).Length / maxSpeed;
        }
    }

    public readonly struct SidewalkNode
    {
        public readonly int Id;
        public readonly Vec3 Position;
        internal SidewalkNode(int id, Vec3 position) => (Id, Position) = (id, position);
    }

    public sealed class SidewalkEdge
    {
        public int From { get; internal set; }
        public int To { get; internal set; }
        public bool IsCrosswalk { get; internal set; }
        public bool IsOverpass { get; internal set; }
        public bool IsStaircase { get; internal set; }
        public EntityId JunctionNodeId { get; internal set; }
        public bool IsFillet { get; internal set; }
        public EntityId RoadEdgeId { get; internal set; }
        public IReadOnlyList<Vec3> Points { get; internal set; }
        public float Length { get; internal set; }
    }

    public sealed class SidewalkGraph
    {
        private readonly RouteGraph _routes = new RouteGraph();
        private readonly List<SidewalkNode> _nodes = new List<SidewalkNode>();
        private readonly List<SidewalkEdge> _edges = new List<SidewalkEdge>();
        private readonly Dictionary<(EntityId Node, EntityId Edge, bool Right), int> _mouths =
            new Dictionary<(EntityId, EntityId, bool), int>();
        public IReadOnlyList<SidewalkNode> Nodes => _nodes;
        public IReadOnlyList<SidewalkEdge> Edges => _edges;
        private int Mouth(EntityId node, EntityId edge, bool right, Vec3 p)
        {
            int id = _routes.Add(p);
            _nodes.Add(new SidewalkNode(id, p));
            _mouths.Add((node, edge, right), id);
            return id;
        }
        private void Join(int from, int to, Vec3[] points, bool crossing, bool fillet, EntityId edge, EntityId junction = default,
            bool overpass = false, bool staircase = false)
        {
            float length = 0;
            for (int i = 1; i < points.Length; i++) length += (points[i] - points[i - 1]).Length;
            int id = _edges.Count;
            _edges.Add(new SidewalkEdge
            {
                From = from,
                To = to,
                Points = points,
                IsCrosswalk = crossing,
                IsOverpass = overpass,
                IsStaircase = staircase,
                IsFillet = fillet,
                Length = length,
                RoadEdgeId = edge,
                JunctionNodeId = junction
            });
            _routes.Link(from, to, id, length, RoadLaneAgents.Pedestrian);
            _routes.Link(to, from, id, length, RoadLaneAgents.Pedestrian);
        }
        internal void AddRoad(RoadEdge edge, RoadProfile profile, float startTrim, float endTrim)
        {
            if (profile.SidewalkWidth <= 0) return;
            float lateralOffset = RoadProfile.SidewalkCenterOffset(profile);
            for (int side = -1; side <= 1; side += 2)
            {
                var curve = new OffsetLaneCurve(edge, side * lateralOffset, startTrim, endTrim, true);
                int segments = Math.Max(1, (int)Math.Ceiling(curve.Length / 3));
                var points = new Vec3[segments + 1];
                for (int i = 0; i <= segments; i++) curve.Sample(curve.Length * i / segments, out points[i], out _);
                int from = Mouth(edge.StartNode, edge.Id, side > 0, points[0]);
                int to = Mouth(edge.EndNode, edge.Id, side < 0, points[segments]);
                Join(from, to, points, false, false, edge.Id);
            }
        }
        internal void AddJunction(JunctionGeometry junction)
        {
            var arms = junction.Arms;
            for (int i = 0; i < arms.Length && arms.Length > 1; i++)
            {
                var a = arms[i];
                var b = arms[(i + 1) % arms.Length];
                if (!_mouths.TryGetValue((junction.NodeId, a.EdgeId, true), out int from) ||
                    !_mouths.TryGetValue((junction.NodeId, b.EdgeId, false), out int to)) continue;
                bool hasFillet = junction.Kind != JunctionKind.StraightThrough && i < junction.Fillets.Length &&
                    junction.Fillets[i].OuterPoints != null && junction.Fillets[i].OuterPoints.Length >= 2;
                Vec3[] points;
                if (hasFillet)
                {
                    var fillet = junction.Fillets[i];
                    var outerPts = fillet.OuterPoints;
                    var roadPts = fillet.RoadwayPoints;
                    points = new Vec3[outerPts.Length];
                    points[0] = _nodes[from].Position;
                    points[points.Length - 1] = _nodes[to].Position;
                    bool canLerp = roadPts != null && roadPts.Length == outerPts.Length;
                    for (int k = 1; k < points.Length - 1; k++)
                    {
                        points[k] = canLerp
                            ? Vec3.Lerp(roadPts[k], outerPts[k], RoadProfile.SidewalkCenterFraction)
                            : outerPts[k];
                    }
                }
                else
                {
                    points = new[] { _nodes[from].Position, _nodes[to].Position };
                }
                Join(from, to, points, false, hasFillet, default);
            }
            foreach (var walk in junction.Crosswalks)
            {
                int left = _mouths[(junction.NodeId, walk.EdgeId, false)];
                int right = _mouths[(junction.NodeId, walk.EdgeId, true)];
                if (walk.IsOverpass)
                {
                    if (walk.HasBuiltInBridge)
                    {
                        var lift = new Vec3(0f, JunctionSolver.PedestrianOverpassClearance, 0f);
                        Join(left, right, new[] { _nodes[left].Position, walk.Left + lift, walk.Right + lift, _nodes[right].Position },
                            crossing: false, fillet: false, edge: walk.EdgeId, junction: junction.NodeId, overpass: true, staircase: false);
                    }
                    continue;
                }
                Join(left, right, new[] { _nodes[left].Position, walk.Left, walk.Right, _nodes[right].Position },
                    true, false, walk.EdgeId, junction.NodeId);
            }
        }

        internal void ConnectElevatedPedestrianOverpasses(RoadNetworkV2 network)
        {
            if (network == null || _nodes.Count == 0) return;
            var edgeIds = new List<EntityId>(16);
            network.CopyEdgeIds(edgeIds);
            var elevatedPedEdges = new List<RoadEdge>(4);
            for (int i = 0; i < edgeIds.Count; i++)
            {
                if (!network.TryGetEdge(edgeIds[i], out var e)) continue;
                if (e.IsElevatedPedestrian) elevatedPedEdges.Add(e);
            }
            if (elevatedPedEdges.Count == 0) return;

            var elevatedNodes = new HashSet<int>();
            for (int i = 0; i < elevatedPedEdges.Count; i++)
            {
                var e = elevatedPedEdges[i];
                if (_mouths.TryGetValue((e.StartNode, e.Id, false), out int sl)) elevatedNodes.Add(sl);
                if (_mouths.TryGetValue((e.StartNode, e.Id, true), out int sr)) elevatedNodes.Add(sr);
                if (_mouths.TryGetValue((e.EndNode, e.Id, false), out int el)) elevatedNodes.Add(el);
                if (_mouths.TryGetValue((e.EndNode, e.Id, true), out int er)) elevatedNodes.Add(er);
            }

            const float maxHorizontalSq = JunctionSolver.PedestrianOverpassCoverRadius * JunctionSolver.PedestrianOverpassCoverRadius;
            for (int i = 0; i < elevatedPedEdges.Count; i++)
            {
                var e = elevatedPedEdges[i];
                ConnectEndpoint(e.StartNode, e.Id);
                ConnectEndpoint(e.EndNode, e.Id);
            }

            void ConnectEndpoint(EntityId nodeId, EntityId pedEdgeId)
            {
                bool hasLeft = _mouths.TryGetValue((nodeId, pedEdgeId, false), out int leftId);
                bool hasRight = _mouths.TryGetValue((nodeId, pedEdgeId, true), out int rightId);
                if (hasLeft && hasRight)
                    Join(leftId, rightId, new[] { _nodes[leftId].Position, _nodes[rightId].Position },
                        crossing: false, fillet: false, edge: pedEdgeId, junction: nodeId, overpass: true, staircase: false);

                if (network.HasElevatedPedestrianContinuation(nodeId, pedEdgeId)) return;
                if (hasLeft) ConnectMouthToGround(leftId, pedEdgeId);
                if (hasRight) ConnectMouthToGround(rightId, pedEdgeId);
            }

            void ConnectMouthToGround(int elevNodeId, EntityId pedEdgeId)
            {
                var ep = _nodes[elevNodeId].Position;
                int bestGround = -1;
                float bestDistSq = maxHorizontalSq;
                for (int n = 0; n < _nodes.Count; n++)
                {
                    if (elevatedNodes.Contains(n)) continue;
                    var gp = _nodes[n].Position;
                    if (ep.Y - gp.Y < 1.5f) continue;
                    float dx = ep.X - gp.X;
                    float dz = ep.Z - gp.Z;
                    float dSq = dx * dx + dz * dz;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestGround = n;
                    }
                }
                if (bestGround >= 0)
                {
                    var gp = _nodes[bestGround].Position;
                    var landing = new Vec3((ep.X + gp.X) * 0.5f, (ep.Y + gp.Y) * 0.5f, (ep.Z + gp.Z) * 0.5f);
                    Join(elevNodeId, bestGround, new[] { ep, landing, gp },
                        crossing: false, fillet: false, edge: pedEdgeId, junction: default, overpass: true, staircase: true);
                }
            }
        }
        // Result contains traversed sidewalk edge indices in walking order.
        public bool FindPedestrianPath(int start, int goal, List<int> edges) =>
            _routes.Find(start, goal, RoadLaneAgents.Pedestrian, 1, edges);
    }

    public sealed class LaneGraph
    {
        private readonly List<EdgeLane> _lanes = new List<EdgeLane>();
        private readonly List<ConnectorLane> _connectors = new List<ConnectorLane>();
        private readonly Dictionary<EntityId, int> _first = new Dictionary<EntityId, int>();
        private readonly List<int> _path = new List<int>();
        private byte[] _laneKinds = Array.Empty<byte>();
        private bool[] _innerRightTurnConnectors = Array.Empty<bool>();
        private readonly List<bool> _innerRightTurnBuild = new List<bool>();
        private RouteGraph _routes;
        private RoadNetworkV2 _network;
        private ContinuousHeightmap _terrain;
        internal RoadNetworkV2 SourceNetwork => _network;
        public int BuiltNetworkVersion { get; private set; } = -1;
        public IReadOnlyList<EdgeLane> EdgeLanes => _lanes;
        public IReadOnlyList<ConnectorLane> Connectors => _connectors;
        internal int FirstLaneIndex(EntityId edgeId) => _first.TryGetValue(edgeId, out int first) ? first : _lanes.Count;
        public SidewalkGraph Sidewalks { get; private set; }
        public void Build(RoadNetworkV2 network, ContinuousHeightmap terrain = null)
        {
            if (network == null) throw new ArgumentNullException(nameof(network));
            if (_network == network && _terrain == terrain && network.Version == BuiltNetworkVersion) return;
            BuiltNetworkVersion = -1;
            _network = network;
            _terrain = terrain;
            _lanes.Clear();
            _connectors.Clear();
            _first.Clear();
            _innerRightTurnBuild.Clear();
            _routes = new RouteGraph();
            Sidewalks = new SidewalkGraph();
            var ids = new List<EntityId>();
            var junctions = new List<(JunctionGeometry Traffic, JunctionGeometry Walk)>();
            var trims = new Dictionary<(EntityId, EntityId), (float Traffic, float Walk)>();
            network.CopyNodeIds(ids);
            foreach (var id in ids)
            {
                var junction = JunctionSolver.Solve(network, id, terrain);
                // Ring shoulders can extend past the vehicle stop line. Use the visible
                // curb for both sidewalk endpoints and the path joining them.
                var walk = junction.Roundabout ? JunctionSolver.SolveForRendering(network, id, terrain) : junction;
                junctions.Add((junction, walk));
                for (int i = 0; i < junction.Arms.Length; i++)
                {
                    var arm = junction.Arms[i];
                    trims.Add((id, arm.EdgeId), (arm.TrimDistance, walk.Arms[i].TrimDistance));
                }
            }
            network.CopyEdgeIds(ids);
            List<(RoadProfile Profile, int First, float CutStart, float CutEnd)> medianOpenings = null;
            foreach (var id in ids)
            {
                network.TryGetEdge(id, out var edge);
                var profile = RoadProfile.Get(edge);
                int first = _lanes.Count;
                _first.Add(id, first);
                var start = trims[(edge.StartNode, id)];
                var end = trims[(edge.EndNode, id)];
                var (a, b) = FitTrims(start.Traffic, end.Traffic, edge.Length);
                for (int i = 0; i < profile.Lanes.Length; i++)
                {
                    var lane = new EdgeLane(edge, profile, i, a, b) { Id = new LaneId(first + i, false) };
                    _lanes.Add(lane);
                    int vertex = _routes.Add(lane.EndPos);
                    System.Diagnostics.Debug.Assert(vertex == lane.Id.Index);
                    if (i == 0 || _lanes[first + i - 1].Forward != lane.Forward) continue;
                    var previous = _lanes[first + i - 1];
                    if (lane.Forward) { lane.LeftAdjacentLane = previous.Id; previous.RightAdjacentLane = lane.Id; }
                    else { lane.RightAdjacentLane = previous.Id; previous.LeftAdjacentLane = lane.Id; }
                    float seconds = 2 + (lane.EndPos - previous.EndPos).Length / (profile.SpeedLimit / 3.6f);
                    var agents = lane.AllowedAgents & previous.AllowedAgents;
                    _routes.Link(lane.Id.Index, previous.Id.Index, previous.Id.Index, seconds, agents);
                    _routes.Link(previous.Id.Index, lane.Id.Index, lane.Id.Index, seconds, agents);
                }
                if (RoadProfile.TryGetMedianOpeningSpan(edge, a, b, out float cutStart, out float cutEnd))
                {
                    medianOpenings ??= new List<(RoadProfile, int, float, float)>();
                    medianOpenings.Add((profile, first, cutStart, cutEnd));
                }
                var (walkStart, walkEnd) = FitTrims(start.Walk, end.Walk, edge.Length);
                Sidewalks.AddRoad(edge, profile, walkStart, walkEnd);
            }
            static (float, float) FitTrims(float a, float b, float length)
            {
                float maxTrimSum = MathF.Max(0f, length - 0.1f);
                if (a + b <= maxTrimSum || a + b <= 1e-5f) return (a, b);
                float scale = maxTrimSum / (a + b);
                return (a * scale, b * scale);
            }
            // Route vertices are ordered by all edge lanes first, then all connectors.
            if (medianOpenings != null)
                foreach (var opening in medianOpenings)
                    AddMedianOpeningUTurns(opening.Profile, opening.First, opening.CutStart, opening.CutEnd);
            var hits = new List<CurveIntersection>();
            foreach (var junction in junctions)
            {
                AddConnectors(junction.Traffic, hits);
                Sidewalks.AddJunction(junction.Walk);
            }
            Sidewalks.ConnectElevatedPedestrianOverpasses(network);
            _laneKinds = new byte[_lanes.Count];
            for (int i = 0; i < _lanes.Count; i++)
            {
                var lane = _lanes[i];
                if (lane.RightAdjacentLane.IsValid)
                    _laneKinds[i] = 1; // inner/middle lane on multi-lane carriageway
                else if (lane.LeftAdjacentLane.IsValid)
                    _laneKinds[i] = 2; // outermost curb lane on multi-lane carriageway
            }
            _innerRightTurnConnectors = _innerRightTurnBuild.Count > 0 ? _innerRightTurnBuild.ToArray() : Array.Empty<bool>();
            BuiltNetworkVersion = network.Version;
        }
        private static Vec2 XZ(Vec3 d) => new Vec2(d.X, d.Z);
        private void AddMedianOpeningUTurns(RoadProfile profile, int firstLaneIndex, float cutStart, float cutEnd)
        {
            EdgeLane fwdInner = null, revInner = null;
            int count = profile.Lanes.Length;
            for (int i = 0; i < count; i++)
            {
                var lane = _lanes[firstLaneIndex + i];
                if (lane.LeftAdjacentLane.IsValid) continue;
                if (lane.Forward) fwdInner = lane;
                else revInner = lane;
            }
            if (fwdInner == null || revInner == null) return;
            float mid = (cutStart + cutEnd) * 0.5f;
            float fwdDist = fwdInner.Geometry.DistanceAtReference(mid);
            float revDist = revInner.Geometry.DistanceAtReference(mid);
            if (fwdDist < 0f || revDist < 0f) return;

            fwdInner.Geometry.Sample(fwdDist, out var fwdPos, out var fwdTan);
            revInner.Geometry.Sample(revDist, out var revPos, out var revTan);

            int first = _connectors.Count;
            AddMidblockUTurnConnector(fwdInner, revInner, fwdPos, fwdTan, revPos, revTan);
            AddMidblockUTurnConnector(revInner, fwdInner, revPos, revTan, fwdPos, fwdTan);
            if (_connectors.Count == first + 2)
            {
                _connectors[first].Conflicts.Add(first + 1);
                _connectors[first + 1].Conflicts.Add(first);
            }
        }

        private void AddMidblockUTurnConnector(EdgeLane from, EdgeLane to, Vec3 startPos, Vec3 startTan, Vec3 endPos, Vec3 endTan)
        {
            var agents = from.AllowedAgents & to.AllowedAgents;
            if (agents == RoadLaneAgents.None) return;
            float dist = (endPos - startPos).Length;
            if (!float.IsFinite(dist) || dist < 0.25f) return;
            float handle = MathF.Max(1.5f, dist * 0.65f);
            var curve = new CubicBezier3D(startPos, startPos + startTan * handle, endPos - endTan * handle, endPos);
            float length = curve.Length;
            if (!float.IsFinite(length) || length <= 0.1f) return;

            int vertex = _routes.Add(endPos);
            var id = new LaneId(_connectors.Count, true);
            var connector = new ConnectorLane
            {
                Id = id,
                Incoming = from.Id,
                Outgoing = to.Id,
                NodeId = EntityId.Invalid,
                AllowedAgents = agents,
                Curve = curve
            };
            _connectors.Add(connector);
            _innerRightTurnBuild.Add(false);
            float speedLimit = MathF.Max(1f, Math.Min(from.SpeedLimit, to.SpeedLimit) * 0.5f);
            float seconds = length * 3.6f / speedLimit + 1.5f;
            if (!float.IsFinite(seconds) || seconds < 0f) seconds = 1.5f;
            _routes.Link(from.Id.Index, vertex, vertex, seconds, agents);
            _routes.Link(vertex, to.Id.Index, to.Id.Index, to.Seconds, agents);
        }

        private static bool Divided(RoadKind kind) => kind == RoadKind.Highway || kind == RoadKind.Avenue;
        private bool IsClosedDivided(JunctionArm arm) =>
            Divided(arm.Kind) && (!_network.TryGetEdge(arm.EdgeId, out var e) || !e.OpenMedian);
        private void CollectDirectedLanes(EntityId edgeId, int laneCount, EntityId nodeId, bool incoming, List<EdgeLane> result)
        {
            result.Clear();
            int baseIdx = _first[edgeId];
            EdgeLane inner = null;
            for (int i = 0; i < laneCount; i++)
            {
                var lane = _lanes[baseIdx + i];
                if (incoming ? lane.ToNode != nodeId : lane.FromNode != nodeId) continue;
                if (!lane.LeftAdjacentLane.IsValid) { inner = lane; break; }
            }
            if (inner != null)
            {
                var cur = inner;
                while (cur != null)
                {
                    result.Add(cur);
                    cur = cur.RightAdjacentLane.IsValid ? _lanes[cur.RightAdjacentLane.Index] : null;
                }
                return;
            }
            for (int i = 0; i < laneCount; i++)
            {
                var lane = _lanes[baseIdx + i];
                if (incoming ? lane.ToNode == nodeId : lane.FromNode == nodeId)
                    result.Add(lane);
            }
        }

        internal static LaneTurnMask ClassifyTurn(float cross, float dot)
        {
            bool isRight = cross < -0.35f || (dot < -0.5f && cross < 0f);
            if (isRight) return LaneTurnMask.Right;
            bool isLeft = cross > 0.35f || (dot < -0.5f && cross >= 0f);
            if (isLeft) return LaneTurnMask.Left;
            return LaneTurnMask.Straight;
        }

        private bool IsTurnAllowed(EdgeLane from, LaneTurnMask turn) =>
            (_network.GetLaneTurnMask(from.EdgeId, from.LaneIndex) & turn) != 0;

        private void AddMultiLaneConnectors(JunctionGeometry junction, List<EdgeLane> inLanes, List<EdgeLane> outLanes, float cross, LaneTurnMask turn)
        {
            int inCount = inLanes.Count;
            int outCount = outLanes.Count;
            RoadLaneAgents availableIn = RoadLaneAgents.None, availableOut = RoadLaneAgents.None;
            bool hasCustomMask = false;
            for (int i = 0; i < inCount; i++)
            {
                var mask = _network.GetLaneTurnMask(inLanes[i].EdgeId, inLanes[i].LaneIndex);
                if (mask != LaneTurnMask.All) hasCustomMask = true;
                if ((mask & turn) != 0) availableIn |= inLanes[i].AllowedAgents;
            }
            for (int j = 0; j < outCount; j++) availableOut |= outLanes[j].AllowedAgents;
            RoadLaneAgents targetAgents = availableIn & availableOut;
            if (targetAgents == RoadLaneAgents.None) return;

            bool isRight = turn == LaneTurnMask.Right;
            bool isLeft = turn == LaneTurnMask.Left;

            ulong addedMask = 0;
            RoadLaneAgents covered = RoadLaneAgents.None;
            void TryPair(int i, int j)
            {
                if (hasCustomMask && !IsTurnAllowed(inLanes[i], turn)) return;
                int bit = i * 8 + j;
                if (bit < 64)
                {
                    ulong flag = 1UL << bit;
                    if ((addedMask & flag) != 0) return;
                    addedMask |= flag;
                }
                var agents = inLanes[i].AllowedAgents & outLanes[j].AllowedAgents;
                if (agents == RoadLaneAgents.None) return;
                covered |= agents;
                AddConnector(junction, inLanes[i], outLanes[j], cross, turn);
            }

            if (isRight)
            {
                TryPair(inCount - 1, outCount - 1);
                if (hasCustomMask)
                {
                    for (int i = inCount - 2; i >= 0; i--)
                    {
                        var mask = _network.GetLaneTurnMask(inLanes[i].EdgeId, inLanes[i].LaneIndex);
                        if (mask != LaneTurnMask.All && (mask & LaneTurnMask.Right) != 0)
                            TryPair(i, outCount - 1);
                    }
                }
            }
            else if (isLeft)
            {
                TryPair(0, 0);
                if (hasCustomMask)
                {
                    for (int i = 1; i < inCount; i++)
                    {
                        var mask = _network.GetLaneTurnMask(inLanes[i].EdgeId, inLanes[i].LaneIndex);
                        if (mask != LaneTurnMask.All && (mask & LaneTurnMask.Left) != 0)
                            TryPair(i, 0);
                    }
                }
            }
            else
            {
                if (inCount >= 2 && outCount >= 2)
                {
                    for (int i = 0; i < inCount; i++)
                    {
                        int j = inCount == outCount ? i : (int)MathF.Round((float)i * (outCount - 1) / (inCount - 1));
                        TryPair(i, j);
                    }
                }
                else if (inCount == 1)
                {
                    TryPair(0, outCount - 1);
                }
                else
                {
                    TryPair(inCount - 1, 0);
                }
            }

            // Guarantee every agent class supported by both arms (e.g. Car on a bus-lane road) remains reachable.
            if ((covered & targetAgents) != targetAgents)
            {
                int iStart = isLeft ? 0 : inCount - 1;
                int iStep = isLeft ? 1 : -1;
                int jStart = isLeft ? 0 : outCount - 1;
                int jStep = isLeft ? 1 : -1;
                for (int ii = 0; ii < inCount && (covered & targetAgents) != targetAgents; ii++)
                {
                    int i = iStart + ii * iStep;
                    if (hasCustomMask && !IsTurnAllowed(inLanes[i], turn)) continue;
                    for (int jj = 0; jj < outCount && (covered & targetAgents) != targetAgents; jj++)
                    {
                        int j = jStart + jj * jStep;
                        var agents = inLanes[i].AllowedAgents & outLanes[j].AllowedAgents;
                        if ((agents & ~covered) != RoadLaneAgents.None)
                            TryPair(i, j);
                    }
                }
            }
        }

        private void AddConnectors(JunctionGeometry junction, List<CurveIntersection> hits)
        {
            int first = _connectors.Count;
            var inLanes = new List<EdgeLane>(4);
            var outLanes = new List<EdgeLane>(4);
            if (junction.Arms.Length == 1 && _network.TryGetEdge(junction.Arms[0].EdgeId, out var deadEndEdge) && deadEndEdge.HasTramTrack)
            {
                int deadCount = RoadProfile.Get(deadEndEdge).Lanes.Length;
                CollectDirectedLanes(deadEndEdge.Id, deadCount, junction.NodeId, incoming: true, inLanes);
                CollectDirectedLanes(deadEndEdge.Id, deadCount, junction.NodeId, incoming: false, outLanes);
                EdgeLane inTram = null, outTram = null;
                for (int i = 0; i < inLanes.Count; i++)
                    if ((inLanes[i].AllowedAgents & RoadLaneAgents.Tram) != 0) { inTram = inLanes[i]; break; }
                for (int i = 0; i < outLanes.Count; i++)
                    if ((outLanes[i].AllowedAgents & RoadLaneAgents.Tram) != 0) { outTram = outLanes[i]; break; }
                if (inTram != null && outTram != null)
                {
                    var p0 = inTram.EndPos;
                    var p3 = outTram.StartPos;
                    float turnLen = MathF.Max(3f, (p3 - p0).Length * 0.75f);
                    var curve = new CubicBezier3D(p0, p0 + inTram.EndTangent * turnLen, p3 - outTram.StartTangent * turnLen, p3);
                    float length = curve.Length;
                    float speed = MathF.Max(8f, MathF.Min(inTram.SpeedLimit, outTram.SpeedLimit) * 0.5f / 3.6f);
                    int id = _connectors.Count;
                    var conn = new ConnectorLane
                    {
                        Id = new LaneId(id, true),
                        NodeId = junction.NodeId,
                        Incoming = inTram.Id,
                        Outgoing = outTram.Id,
                        Curve = curve,
                        AllowedAgents = RoadLaneAgents.Tram
                    };
                    _connectors.Add(conn);
                    _innerRightTurnBuild.Add(false);
                    int vertex = _routes.Add(p3);
                    _routes.Link(inTram.Id.Index, vertex, vertex, length / speed, RoadLaneAgents.Tram);
                    _routes.Link(vertex, outTram.Id.Index, outTram.Id.Index, 0f, RoadLaneAgents.Tram);
                }
                return;
            }
            foreach (var a in junction.Arms)
            {
                _network.TryGetEdge(a.EdgeId, out var edge);
                var profileA = RoadProfile.Get(edge);
                var ban = a.IsStartOfEdge ? RoadEditFlags.NoLeftTurnStart : RoadEditFlags.NoLeftTurnEnd;
                foreach (var b in junction.Arms)
                {
                    if (a.EdgeId == b.EdgeId || junction.Kind == JunctionKind.HighwayTaper &&
                        a.Kind == RoadKind.HighwayRamp && b.Kind == RoadKind.HighwayRamp) continue;
                    var incoming = XZ(a.OutwardTangent).Normalized * -1;
                    var outgoing = XZ(b.OutwardTangent).Normalized;
                    float cross = Vec2.Cross(incoming, outgoing);
                    float dot = Vec2.Dot(incoming, outgoing);
                    LaneTurnMask turn = ClassifyTurn(cross, dot);
                    if (turn == LaneTurnMask.Left && (edge.EditFlags & ban) != 0) continue;
                    if (cross > .05f && junction.Arms.Length > 2 && (IsClosedDivided(a) || IsClosedDivided(b))) continue;
                    if (junction.Kind != JunctionKind.Bend && (a.Kind == RoadKind.Highway || b.Kind == RoadKind.Highway) &&
                        dot < 0) continue;
                    if (CrossesMedian(junction, a, b)) continue;
                    int countA = profileA.Lanes.Length;
                    int countB = _network.TryGetEdge(b.EdgeId, out var edgeB) ? RoadProfile.Get(edgeB).Lanes.Length : RoadProfile.Get(b.Kind).Lanes.Length;
                    CollectDirectedLanes(a.EdgeId, countA, junction.NodeId, incoming: true, inLanes);
                    CollectDirectedLanes(b.EdgeId, countB, junction.NodeId, incoming: false, outLanes);
                    if (inLanes.Count == 0 || outLanes.Count == 0) continue;

                    bool offsetMatched = junction.Kind is JunctionKind.StraightThrough or JunctionKind.Bend ||
                        junction.Kind == JunctionKind.HighwayTaper && a.Kind == RoadKind.Highway && b.Kind == RoadKind.Highway;
                    bool highwayToRamp = a.Kind == RoadKind.Highway && b.Kind == RoadKind.HighwayRamp;
                    bool rampToHighway = a.Kind == RoadKind.HighwayRamp && b.Kind == RoadKind.Highway;
                    if (offsetMatched || highwayToRamp || rampToHighway || (inLanes.Count == 1 && outLanes.Count == 1))
                    {
                        for (int i = 0; i < inLanes.Count; i++)
                            for (int j = 0; j < outLanes.Count; j++)
                            {
                                var from = inLanes[i];
                                var to = outLanes[j];
                                if (!IsTurnAllowed(from, turn)) continue;
                                // Join a ramp at the outside of the carriageway. Inner lanes
                                // reach the exit via the regular lane-change links.
                                if ((highwayToRamp && from.RightAdjacentLane.IsValid) ||
                                    (rampToHighway && to.RightAdjacentLane.IsValid)) continue;
                                if (offsetMatched &&
                                    Math.Abs((from.Forward ? 1 : -1) * from.LateralOffset -
                                        (to.Forward ? 1 : -1) * to.LateralOffset) > .01f) continue;
                                AddConnector(junction, from, to, cross, turn);
                            }
                    }
                    else
                    {
                        AddMultiLaneConnectors(junction, inLanes, outLanes, cross, turn);
                    }
                }
            }
            // The bend connects matching offsets along concentric lanes.
            if (junction.Kind == JunctionKind.Bend) return;
            for (int i = first; i < _connectors.Count; i++)
                for (int j = i + 1; j < _connectors.Count; j++)
                {
                    var a = _connectors[i];
                    var b = _connectors[j];
                    // Diverging connectors from the same incoming lane are already serialized by single-file car-following.
                    bool conflicts = a.Outgoing == b.Outgoing;
                    if (!conflicts && a.Incoming != b.Incoming)
                    {
                        RoadIntersectionMath.FindIntersectionsXZ(a.Curve, b.Curve, hits);
                        conflicts = hits.Count > 0;
                    }
                    if (!conflicts) continue;
                    a.Conflicts.Add(j);
                    b.Conflicts.Add(i);
                }
        }
        private bool CrossesMedian(JunctionGeometry junction, JunctionArm from, JunctionArm to)
        {
            foreach (var arm in junction.Arms)
            {
                if (!IsClosedDivided(arm) || arm.EdgeId == from.EdgeId || arm.EdgeId == to.EdgeId) continue;
                var axis = XZ(arm.OutwardTangent).Normalized;
                foreach (var opposite in junction.Arms)
                {
                    if (!IsClosedDivided(opposite) || opposite.EdgeId == from.EdgeId || opposite.EdgeId == to.EdgeId ||
                        Vec2.Dot(axis, XZ(opposite.OutwardTangent).Normalized) > -.95f) continue;
                    if (Vec2.Cross(axis, XZ(from.OutwardTangent)) * Vec2.Cross(axis, XZ(to.OutwardTangent)) < 0)
                        return true;
                }
            }
            return false;
        }
        private void AddConnector(JunctionGeometry junction, EdgeLane from, EdgeLane to, float cross, LaneTurnMask turn)
        {
            var agents = from.AllowedAgents & to.AllowedAgents;
            if (agents == RoadLaneAgents.None) return;
            int vertex = _routes.Add(to.StartPos);
            var id = new LaneId(_connectors.Count, true);
            var connector = new ConnectorLane
            {
                Id = id,
                Incoming = from.Id,
                Outgoing = to.Id,
                NodeId = junction.NodeId,
                Turn = turn,
                AllowedAgents = agents
            };
            float dist = (to.StartPos - from.EndPos).Length;
            float handle = dist / 3;
            float inHandle = handle, outHandle = handle;
            if (from.EdgeId == to.EdgeId)
            {
                float uHandle = MathF.Max(1.5f, dist * 0.65f);
                inHandle = uHandle;
                outHandle = uHandle;
            }
            else if (junction.Kind == JunctionKind.Bend)
            {
                bool reverse = from.EdgeId != junction.Arms[0].EdgeId;
                float offset = from.LateralOffset * (from.Forward == reverse ? -1 : 1);
                connector.SetBend(junction.Bend, offset, reverse);
                float horizontalHandle = 4f / 3 * junction.Bend.RadiusAt(offset) * MathF.Tan(MathF.Abs(junction.Bend.Sweep) / 4);
                inHandle = horizontalHandle / MathF.Max(1e-4f, XZ(from.EndTangent).Length);
                outHandle = horizontalHandle / MathF.Max(1e-4f, XZ(to.StartTangent).Length);
            }
            connector.Curve = new CubicBezier3D(from.EndPos, from.EndPos + from.EndTangent * inHandle,
                to.StartPos - to.StartTangent * outHandle, to.StartPos);
            _connectors.Add(connector);
            bool innerRightTurn = junction.Kind != JunctionKind.Bend && turn == LaneTurnMask.Right && from.RightAdjacentLane.IsValid;
            _innerRightTurnBuild.Add(innerRightTurn);
            float speedLimit = MathF.Max(1f, Math.Min(from.SpeedLimit, to.SpeedLimit));
            float seconds = connector.Length * 3.6f / speedLimit + MathF.Abs(cross);
            if (!float.IsFinite(seconds) || seconds < 0f) seconds = 0f;
            _routes.Link(from.Id.Index, vertex, vertex, seconds, agents);
            _routes.Link(vertex, to.Id.Index, to.Id.Index, to.Seconds, agents);
        }
        public void RefreshDynamicCosts(RoadNetworkV2 roads)
        {
            if (roads == null || _routes == null || _lanes.Count == 0) return;
            int laneCount = _lanes.Count;
            for (int i = 0; i < laneCount; i++)
            {
                var lane = _lanes[i];
                float load = roads.TryGetEdge(lane.EdgeId, out var edge) ? edge.TrafficLoad : 0f;
                lane.Seconds = EdgeLane.ComputeCongestedSeconds(lane.BaseSeconds, load);
            }
            _routes.UpdateEdgeLaneCosts(_lanes);
        }
        public void SampleLane(LaneId laneId, float distance, out Vec3 position, out Vec3 tangent)
        {
            if (!laneId.IsConnector) { _lanes[laneId.Index].Geometry.Sample(distance, out position, out tangent); return; }
            var c = _connectors[laneId.Index];
            c.Sample(distance, out position, out tangent);
            if (c.Length < 1e-5f) tangent = _lanes[c.Incoming.Index].EndTangent;
        }
        private int Vertex(LaneId id) => id.IsConnector ? _lanes.Count + id.Index : id.Index;
        private bool Supports(LaneId id, RoadLaneAgents mask) => id.IsValid && (id.IsConnector
            ? id.Index < _connectors.Count && (_connectors[id.Index].AllowedAgents & mask) != 0
            : id.Index < _lanes.Count && (_lanes[id.Index].AllowedAgents & mask) != 0);
        public bool FindVehiclePath(LaneId start, LaneId goal, RoadLaneAgents agentMask, List<LaneId> result, LanePreference lanePreference = LanePreference.Neutral) =>
            FindPath(start, goal, agentMask, result, false, lanePreference);
        internal bool FindPath(LaneId start, LaneId goal, RoadLaneAgents agentMask, List<LaneId> result, bool loop, LanePreference lanePreference = LanePreference.Neutral)
        {
            result.Clear();
            if (!Supports(start, agentMask) || !Supports(goal, agentMask) ||
                !_routes.Find(Vertex(start), Vertex(goal), agentMask, RoadProfile.Get(RoadKind.Highway).SpeedLimit / 3.6f, _path, loop, _lanes.Count,
                    lanePreference: lanePreference, laneKinds: _laneKinds, innerRightTurnConnectors: _innerRightTurnConnectors))
                return false;
            result.Add(start);
            foreach (int v in _path) result.Add(v < _lanes.Count ? _lanes[v].Id : _connectors[v - _lanes.Count].Id);
            return true;
        }
        public bool FindPedestrianPath(int start, int goal, List<int> result) => Sidewalks.FindPedestrianPath(start, goal, result);
        public bool FindVehiclePath(Vec2 from, Vec2 to, RoadLaneAgents mask, List<LaneId> result, LanePreference lanePreference = LanePreference.Neutral)
        {
            result.Clear();
            if (!FindNearestLane(from, mask, out var a, out float start) || !FindNearestLane(to, mask, out var b, out float end))
                return false;
            // Going upstream on the same directed lane requires leaving it and returning.
            if (a == b && end < start)
                return FindPath(a, b, mask, result, true, lanePreference);
            return FindVehiclePath(a, b, mask, result, lanePreference);
        }
        // The outermost lane on a building's side of its access road, at its gate (kept 2 m inside the lane ends).
        internal bool TryFindAccessLane(RoadAccessPoint access, RoadLaneAgents mask, out LaneId laneId, out float laneDistance)
        {
            laneId = default;
            laneDistance = 0;
            if (!access.IsValid || Math.Abs((int)access.Side) != 1 || !_first.TryGetValue(access.EdgeId, out int first)) return false;
            float outside = 0;
            for (int i = first; i < _lanes.Count && _lanes[i].EdgeId == access.EdgeId; i++)
            {
                var lane = _lanes[i];
                float lateral = access.Side * lane.LateralOffset;
                if ((lane.AllowedAgents & mask) == 0 || lateral <= outside || lane.Length < 4) continue;
                float at = lane.Geometry.DistanceAtGate(access.Distance);
                if (at < 0) continue;
                outside = lateral;
                laneId = lane.Id;
                laneDistance = Math.Clamp(at, 2, lane.Length - 2);
            }
            return laneId.IsValid;
        }

        internal bool TryFindBusStopLane(SavedBusStop stop, out LaneId laneId, out float laneDistance)
        {
            laneId = default;
            laneDistance = 0;
            if (Math.Abs((int)stop.Side) != 1 || !_first.TryGetValue(stop.EdgeId.Value, out int first)) return false;
            var edgeId = stop.EdgeId.Value;
            float outside = 0;
            for (int i = first; i < _lanes.Count && _lanes[i].EdgeId == edgeId; i++)
            {
                var lane = _lanes[i];
                float lateral = stop.Side * lane.LateralOffset;
                if ((lane.AllowedAgents & RoadLaneAgents.Bus) == 0 || lateral <= outside) continue;
                float distance = lane.Geometry.DistanceAtReference(stop.Distance);
                if (distance < 9 || distance > lane.Length - 9) continue;
                outside = lateral;
                laneId = lane.Id;
                laneDistance = distance;
            }
            return laneId.IsValid;
        }

        internal bool TryFindTramStopLane(SavedBusStop stop, out LaneId laneId, out float laneDistance)
        {
            laneId = default;
            laneDistance = 0;
            if (Math.Abs((int)stop.Side) != 1 || !_first.TryGetValue(stop.EdgeId.Value, out int first)) return false;
            var edgeId = stop.EdgeId.Value;
            float bestInner = float.PositiveInfinity;
            for (int i = first; i < _lanes.Count && _lanes[i].EdgeId == edgeId; i++)
            {
                var lane = _lanes[i];
                if ((lane.AllowedAgents & RoadLaneAgents.Tram) == 0) continue;
                float lateral = stop.Side * lane.LateralOffset;
                if (lateral <= 0f || lateral >= bestInner) continue;
                float distance = lane.Geometry.DistanceAtReference(stop.Distance);
                if (lane.Length >= 20f)
                {
                    if (distance < 9f || distance > lane.Length - 9f) continue;
                }
                else
                {
                    distance = Math.Clamp(distance, 2f, MathF.Max(2f, lane.Length - 2f));
                }
                bestInner = lateral;
                laneId = lane.Id;
                laneDistance = distance;
            }
            return laneId.IsValid;
        }

        private static float DistanceToBox(Vec2 p, Bounds2D box)
        {
            float dx = Math.Max(0, Math.Max(box.MinX - p.X, p.X - box.MaxX));
            float dz = Math.Max(0, Math.Max(box.MinZ - p.Z, p.Z - box.MaxZ));
            return dx * dx + dz * dz;
        }
        // Distance is arc distance from the start of the returned directed lane.
        public bool FindNearestLane(Vec2 worldPos, RoadLaneAgents agentMask, out LaneId lane, out float distance)
        {
            lane = default;
            distance = 0;
            float best = float.PositiveInfinity;
            foreach (var edge in _lanes)
            {
                if ((edge.AllowedAgents & agentMask) == 0 || DistanceToBox(worldPos, edge.Geometry.Bounds) > best) continue;
                int steps = edge.SearchPoints.Length;
                Vec2 last = XZ(edge.StartPos);
                for (int i = 1; i <= steps; i++)
                {
                    var next = edge.SearchPoints[i - 1];
                    var segment = next - last;
                    float fraction = segment.LengthSq == 0 ? 0 :
                        Math.Clamp(Vec2.Dot(worldPos - last, segment) / segment.LengthSq, 0, 1);
                    float d = (last + segment * fraction - worldPos).LengthSq;
                    if (d < best) { best = d; lane = edge.Id; distance = edge.Length * (i - 1 + fraction) / steps; }
                    last = next;
                }
            }
            foreach (var c in _connectors)
            {
                if ((c.AllowedAgents & agentMask) == 0 || DistanceToBox(worldPos, c.Bounds) > best) continue;
                float s = c.Curve.ClosestPoint(worldPos, out _, out float d);
                if (d < best) { best = d; lane = c.Id; distance = s; }
            }
            return lane.IsValid;
        }
    }
}
