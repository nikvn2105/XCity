using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum SignalAspect : byte { Red, Green, Yellow }

    // A controller and its lane indices belong to a single topology snapshot.
    public sealed class TrafficSignalSystemV2
    {
        public const float YellowDuration = .5f, AllRedDuration = 1f;
        public readonly float GreenDuration;
        internal readonly LaneGraph Graph;
        private readonly RoadNetworkV2 _network;
        private readonly int _version;
        private sealed class Junction
        {
            internal int Count;
            internal double Clock;
            internal int Phase;
            internal SignalAspect Aspect = SignalAspect.Green;
        }
        private readonly Dictionary<EntityId, Junction> _junctions = new Dictionary<EntityId, Junction>();
        private readonly Junction[] _owners;
        private readonly int[] _phase, _crossingUsers, _pedestrianUsers;
        internal void ChangeCrossingUsers(int turn, int delta) => _crossingUsers[turn] += delta;
        private readonly List<int>[] _outgoing;
        private readonly Dictionary<(EntityId, EntityId), List<int>> _crossings = new Dictionary<(EntityId, EntityId), List<int>>();
        public bool IsCurrent => Graph.SourceNetwork == _network && Graph.BuiltNetworkVersion == _version && _network.Version == _version;
        public TrafficSignalSystemV2(RoadNetworkV2 network, LaneGraph graph, float greenDuration = 10)
        {
            if (graph.SourceNetwork != network || graph.BuiltNetworkVersion != network.Version || !float.IsFinite(greenDuration) || greenDuration <= 0)
                throw new ArgumentException("Build the lane graph first and supply a positive green duration.");
            _network = network;
            Graph = graph;
            _version = network.Version;
            GreenDuration = greenDuration;
            _owners = new Junction[graph.Connectors.Count];
            _phase = new int[_owners.Length];
            _crossingUsers = new int[_owners.Length];
            _pedestrianUsers = new int[_owners.Length];
            _outgoing = new List<int>[graph.EdgeLanes.Count];
            var used = new bool[_phase.Length + 1];
            var byNode = new Dictionary<EntityId, List<int>>();
            for (int i = 0; i < _owners.Length; i++)
            {
                var connector = graph.Connectors[i];
                (_outgoing[connector.Incoming.Index] ??= new List<int>()).Add(i);
                network.TryGetNode(connector.NodeId, out var node);
                if (!byNode.TryGetValue(node.Id, out var junctionTurns)) byNode.Add(node.Id, junctionTurns = new List<int>());
                junctionTurns.Add(i);
                if (!node.HasTrafficLight) continue;
                if (!_junctions.TryGetValue(node.Id, out var junction))
                {
                    _junctions.Add(node.Id, junction = new Junction());
                }
                Array.Clear(used, 0, junction.Count);
                foreach (int other in connector.Conflicts)
                    if (other < i) used[_phase[other]] = true;
                int color = 0;
                while (color < junction.Count && used[color]) color++;
                _phase[i] = color;
                _owners[i] = junction;
                junction.Count = Math.Max(junction.Count, color + 1);
            }
            var hits = new List<CurveIntersection>();
            foreach (var pair in byNode)
                foreach (var walk in JunctionSolver.Solve(network, pair.Key).Crosswalks)
                {
                    var blocking = new List<int>();
                    var line = CubicBezier3D.Line(walk.Left, walk.Right);
                    foreach (int i in pair.Value)
                    {
                        var c = graph.Connectors[i];
                        if (graph.EdgeLanes[c.Incoming.Index].EdgeId != walk.EdgeId && graph.EdgeLanes[c.Outgoing.Index].EdgeId != walk.EdgeId)
                        {
                            RoadIntersectionMath.FindIntersectionsXZ(c.Curve, line, hits);
                            if (hits.Count == 0) continue;
                        }
                        blocking.Add(i);
                    }
                    _crossings.Add((pair.Key, walk.EdgeId), blocking);
                }
        }
        public int GetPhaseCount(EntityId nodeId) => _junctions.TryGetValue(nodeId, out var j) ? j.Count : 0;
        public void Step(float dt)
        {
            if (!(dt > 0) || !float.IsFinite(dt) || !IsCurrent) return;
            double period = (double)GreenDuration + YellowDuration + AllRedDuration;
            foreach (var j in _junctions.Values)
            {
                j.Clock = (j.Clock + dt) % (j.Count * period);
                j.Phase = (int)(j.Clock / period);
                double t = j.Clock - j.Phase * period;
                j.Aspect = t < GreenDuration ? SignalAspect.Green :
                    t < GreenDuration + YellowDuration ? SignalAspect.Yellow : SignalAspect.Red;
            }
        }
        public SignalAspect GetConnectorAspect(LaneId connectorLane)
        {
            int i = connectorLane.Index;
            if (!IsCurrent || !connectorLane.IsConnector || (uint)i >= _owners.Length) return SignalAspect.Red;
            var j = _owners[i];
            return j == null ? SignalAspect.Green : j.Phase == _phase[i] ? j.Aspect : SignalAspect.Red;
        }
        public SignalAspect GetIncomingLaneAspect(LaneId incomingEdgeLane)
        {
            if (!IsCurrent || incomingEdgeLane.IsConnector || (uint)incomingEdgeLane.Index >= _outgoing.Length) return SignalAspect.Red;
            var options = _outgoing[incomingEdgeLane.Index];
            var aspect = SignalAspect.Red;
            if (options != null)
                foreach (int i in options)
                {
                    var a = GetConnectorAspect(Graph.Connectors[i].Id);
                    if (a == SignalAspect.Green) return a;
                    if (a == SignalAspect.Yellow) aspect = a;
                }
            return aspect;
        }
        internal bool PedestriansOccupy(int connector) => _pedestrianUsers[connector] > 0;

        internal void ChangePedestrians(EntityId node, EntityId road, int delta)
        {
            if (_crossings.TryGetValue((node, road), out var connectors))
                foreach (int connector in connectors) _pedestrianUsers[connector] += delta;
        }

        internal bool CanStartCrossing(EntityId node, EntityId road)
        {
            if (_junctions.ContainsKey(node)) return IsPedestrianCrosswalkGreen(node, road);
            if (_crossings.TryGetValue((node, road), out var turns))
                foreach (int turn in turns)
                    if (_crossingUsers[turn] > 0) return false;
            return true;
        }

        public bool IsPedestrianCrosswalkGreen(EntityId nodeId, EntityId roadEdgeId)
        {
            if (!IsCurrent || !_crossings.TryGetValue((nodeId, roadEdgeId), out var turns) ||
                !_junctions.TryGetValue(nodeId, out var signal) || signal.Aspect == SignalAspect.Red) return false;
            foreach (int i in turns)
                if (_crossingUsers[i] > 0 || GetConnectorAspect(Graph.Connectors[i].Id) != SignalAspect.Red) return false;
            return true;
        }
    }
}
