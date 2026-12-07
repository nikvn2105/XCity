using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum SignalAspect : byte { Red, Green, Yellow }

    // A controller and its lane indices belong to a single topology snapshot.
    public sealed class TrafficSignalSystemV2
    {
        public const float YellowDuration = .5f, AllRedDuration = 1f;
        public const float EarlyAdvanceIdleSeconds = 1.5f;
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
            internal int[] PhaseDemand;
            internal float IdleGreenTimer;
            internal bool HasAnyDemand;
        }
        private readonly Dictionary<EntityId, Junction> _junctions = new Dictionary<EntityId, Junction>();
        private readonly Junction[] _junctionList;
        private readonly Junction[] _owners;
        private readonly int[] _phase, _crossingUsers, _pedestrianUsers;
        internal void ChangeCrossingUsers(int turn, int delta) => _crossingUsers[turn] += delta;
        private readonly List<int>[] _outgoing;
        private readonly Dictionary<(EntityId, EntityId), List<int>> _crossings = new Dictionary<(EntityId, EntityId), List<int>>();
        public bool IsCurrent => Graph.SourceNetwork == _network && Graph.BuiltNetworkVersion == _version && _network.Version == _version;
        public TrafficSignalSystemV2(RoadNetworkV2 network, LaneGraph graph, float greenDuration = 7f)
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
            var byNode = new Dictionary<EntityId, List<int>>();
            for (int i = 0; i < _owners.Length; i++)
            {
                var connector = graph.Connectors[i];
                (_outgoing[connector.Incoming.Index] ??= new List<int>()).Add(i);
                if (!network.TryGetNode(connector.NodeId, out var node)) continue;
                if (!byNode.TryGetValue(node.Id, out var junctionTurns)) byNode.Add(node.Id, junctionTurns = new List<int>());
                junctionTurns.Add(i);
                if (!node.HasTrafficLight) continue;
                if (!_junctions.TryGetValue(node.Id, out var junction))
                    _junctions.Add(node.Id, junction = new Junction());
                _owners[i] = junction;
            }

            // Assign approach-grouped conflict-free phases per signalized junction so all movements from the same
            // incoming arm stay in the same green phase whenever they have no internal conflict.
            var armIndexByEdge = new Dictionary<EntityId, int>();
            var armBuckets = new List<List<int>>();
            var groups = new List<List<int>>();
            var groupColors = new List<int>();
            var used = new bool[Math.Max(8, _phase.Length + 1)];
            foreach (var pair in _junctions)
            {
                var junction = pair.Value;
                var turns = byNode[pair.Key];
                armIndexByEdge.Clear();
                armBuckets.Clear();
                groups.Clear();
                groupColors.Clear();

                for (int k = 0; k < turns.Count; k++)
                {
                    int connIdx = turns[k];
                    var edgeId = graph.EdgeLanes[graph.Connectors[connIdx].Incoming.Index].EdgeId;
                    if (!armIndexByEdge.TryGetValue(edgeId, out int bucketIdx))
                    {
                        bucketIdx = armBuckets.Count;
                        armIndexByEdge.Add(edgeId, bucketIdx);
                        armBuckets.Add(new List<int>());
                    }
                    armBuckets[bucketIdx].Add(connIdx);
                }

                // Split each arm bucket only if it has internal conflicts (normally 0 internal conflicts -> 1 group per arm).
                for (int b = 0; b < armBuckets.Count; b++)
                {
                    var bucket = armBuckets[b];
                    if (!HasInternalConflict(graph, bucket))
                    {
                        groups.Add(bucket);
                        continue;
                    }
                    int startGroup = groups.Count;
                    for (int k = 0; k < bucket.Count; k++)
                    {
                        int connIdx = bucket[k];
                        bool placed = false;
                        for (int g = startGroup; g < groups.Count; g++)
                        {
                            if (!ConflictsWithGroup(graph, connIdx, groups[g]))
                            {
                                groups[g].Add(connIdx);
                                placed = true;
                                break;
                            }
                        }
                        if (!placed)
                            groups.Add(new List<int> { connIdx });
                    }
                }

                // Pack compatible whole arm groups into the same phase via greedy graph coloring over arm groups.
                for (int g = 0; g < groups.Count; g++)
                {
                    Array.Clear(used, 0, junction.Count);
                    for (int prev = 0; prev < g; prev++)
                    {
                        if (GroupsConflict(graph, groups[g], groups[prev]))
                            used[groupColors[prev]] = true;
                    }
                    int color = 0;
                    while (color < junction.Count && used[color]) color++;
                    groupColors.Add(color);
                    junction.Count = Math.Max(junction.Count, color + 1);
                    var grp = groups[g];
                    for (int k = 0; k < grp.Count; k++)
                        _phase[grp[k]] = color;
                }
                junction.PhaseDemand = new int[junction.Count];
            }

            _junctionList = new Junction[_junctions.Count];
            int jIdx = 0;
            foreach (var j in _junctions.Values) _junctionList[jIdx++] = j;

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

        private static bool Conflicts(LaneGraph graph, int a, int b)
        {
            var list = graph.Connectors[a].Conflicts;
            for (int i = 0; i < list.Count; i++)
                if (list[i] == b) return true;
            return false;
        }

        private static bool HasInternalConflict(LaneGraph graph, List<int> bucket)
        {
            for (int i = 0; i < bucket.Count; i++)
                for (int j = i + 1; j < bucket.Count; j++)
                    if (Conflicts(graph, bucket[i], bucket[j])) return true;
            return false;
        }

        private static bool ConflictsWithGroup(LaneGraph graph, int connIdx, List<int> group)
        {
            for (int i = 0; i < group.Count; i++)
                if (Conflicts(graph, connIdx, group[i])) return true;
            return false;
        }

        private static bool GroupsConflict(LaneGraph graph, List<int> a, List<int> b)
        {
            for (int i = 0; i < a.Count; i++)
                if (ConflictsWithGroup(graph, a[i], b)) return true;
            return false;
        }

        private static bool HasOtherPhaseDemand(Junction j, int currentPhase)
        {
            for (int p = 0; p < j.Count; p++)
                if (p != currentPhase && j.PhaseDemand[p] > 0) return true;
            return false;
        }

        private static int FindNextDemandedPhase(Junction j, int startPhase)
        {
            for (int offset = 0; offset < j.Count; offset++)
            {
                int p = (startPhase + offset) % j.Count;
                if (j.PhaseDemand[p] > 0) return p;
            }
            return -1;
        }

        internal void ResetDemand()
        {
            for (int i = 0; i < _junctionList.Length; i++)
            {
                var j = _junctionList[i];
                if (j.HasAnyDemand)
                {
                    Array.Clear(j.PhaseDemand, 0, j.Count);
                    j.HasAnyDemand = false;
                }
            }
        }

        internal void ReportConnectorDemand(int connectorIndex)
        {
            if ((uint)connectorIndex >= (uint)_owners.Length) return;
            var j = _owners[connectorIndex];
            if (j == null) return;
            j.PhaseDemand[_phase[connectorIndex]]++;
            j.HasAnyDemand = true;
        }

        public int GetPhaseCount(EntityId nodeId) => _junctions.TryGetValue(nodeId, out var j) ? j.Count : 0;
        public void Step(float dt)
        {
            if (!(dt > 0) || !float.IsFinite(dt) || !IsCurrent) return;
            double period = (double)GreenDuration + YellowDuration + AllRedDuration;
            for (int i = 0; i < _junctionList.Length; i++)
            {
                var j = _junctionList[i];
                if (j.Count <= 0) continue;
                int prevPhase = j.Phase;
                double cycle = j.Count * period;
                bool earlyAdvance = false;
                if (j.Count > 1 && j.HasAnyDemand && j.Aspect == SignalAspect.Green)
                {
                    if (j.PhaseDemand[j.Phase] == 0 && HasOtherPhaseDemand(j, j.Phase))
                    {
                        j.IdleGreenTimer += dt;
                        if (j.IdleGreenTimer >= EarlyAdvanceIdleSeconds)
                        {
                            double phaseEndGreen = j.Phase * period + GreenDuration;
                            if (j.Clock < phaseEndGreen)
                            {
                                j.Clock = phaseEndGreen;
                                earlyAdvance = true;
                            }
                            j.IdleGreenTimer = 0f;
                        }
                    }
                    else
                    {
                        j.IdleGreenTimer = 0f;
                    }
                }
                else
                {
                    j.IdleGreenTimer = 0f;
                }

                if (!earlyAdvance)
                    j.Clock = (j.Clock + dt) % cycle;

                int nextPhase = (int)(j.Clock / period);
                if (nextPhase >= j.Count) nextPhase = 0;
                double t = j.Clock - nextPhase * period;

                if (nextPhase != prevPhase && j.Count > 1 && j.HasAnyDemand && j.PhaseDemand[nextPhase] == 0)
                {
                    int chosen = FindNextDemandedPhase(j, nextPhase);
                    if (chosen >= 0 && chosen != nextPhase)
                    {
                        nextPhase = chosen;
                        j.Clock = nextPhase * period + t;
                    }
                }

                if (nextPhase != prevPhase)
                    j.IdleGreenTimer = 0f;

                j.Phase = nextPhase;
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
            for (int k = 0; k < turns.Count; k++)
            {
                int i = turns[k];
                if (_crossingUsers[i] > 0) return false;
                var c = Graph.Connectors[i];
                if (Graph.EdgeLanes[c.Incoming.Index].EdgeId == roadEdgeId &&
                    Graph.EdgeLanes[c.Outgoing.Index].EdgeId != roadEdgeId)
                    continue;
                if (GetConnectorAspect(c.Id) != SignalAspect.Red) return false;
            }
            return true;
        }
    }
}
