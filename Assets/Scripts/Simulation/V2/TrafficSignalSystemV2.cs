using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum SignalAspect : byte { Red, Green, Yellow }

    public enum SignalPhaseMode : byte
    {
        Auto = 0,
        SplitLeftTurn = 1,
        PriorityMainAxis = 2
    }

    [Serializable]
    public struct JunctionSignalConfig : IEquatable<JunctionSignalConfig>
    {
        public SignalPhaseMode Mode;
        public float GreenA;
        public float GreenB;

        public const float MinGreenDuration = 2f;
        public const float MaxGreenDuration = 60f;

        public static JunctionSignalConfig Default(float defaultGreen = 7f) => new JunctionSignalConfig
        {
            Mode = SignalPhaseMode.Auto,
            GreenA = defaultGreen,
            GreenB = defaultGreen
        };

        public static JunctionSignalConfig Sanitize(SignalPhaseMode mode, float greenA, float greenB, float defaultGreen = 7f)
        {
            if ((byte)mode > (byte)SignalPhaseMode.PriorityMainAxis) mode = SignalPhaseMode.Auto;
            float a = float.IsFinite(greenA) && greenA > 0f ? Math.Clamp(greenA, MinGreenDuration, MaxGreenDuration) : defaultGreen;
            float b = float.IsFinite(greenB) && greenB > 0f ? Math.Clamp(greenB, MinGreenDuration, MaxGreenDuration) : defaultGreen;
            return new JunctionSignalConfig { Mode = mode, GreenA = a, GreenB = b };
        }

        public bool IsDefault(float defaultGreen = 7f) =>
            Mode == SignalPhaseMode.Auto &&
            MathF.Abs(GreenA - defaultGreen) < 1e-4f &&
            MathF.Abs(GreenB - defaultGreen) < 1e-4f;

        public bool Equals(JunctionSignalConfig other) =>
            Mode == other.Mode &&
            MathF.Abs(GreenA - other.GreenA) < 1e-4f &&
            MathF.Abs(GreenB - other.GreenB) < 1e-4f;
    }

    [Serializable]
    public struct SavedJunctionSignalConfig
    {
        public SavedId NodeId;
        public SignalPhaseMode Mode;
        public float GreenA;
        public float GreenB;
    }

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
            internal EntityId NodeId;
            internal int Count;
            internal double Clock;
            internal int Phase;
            internal SignalAspect Aspect = SignalAspect.Green;
            internal int[] PhaseDemand;
            internal float IdleGreenTimer;
            internal bool HasAnyDemand;
            internal EntityId Requester;
            internal int RequestedPhase, Resume;
            internal bool Committed, Serving, RegularDue;
            internal JunctionSignalConfig Config;
            internal float[] PhaseGreenDurations;
            internal double[] PhaseStartOffsets;
            internal List<int> Turns;
        }
        private readonly Dictionary<EntityId, Junction> _junctions = new Dictionary<EntityId, Junction>();
        private readonly Junction[] _junctionList;
        private readonly Junction[] _owners;
        private readonly int[] _phase, _crossingUsers, _pedestrianUsers;
        private readonly bool[] _crossesWalk;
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
            _crossesWalk = new bool[_owners.Length];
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
                    _junctions.Add(node.Id, junction = new Junction { NodeId = node.Id, Config = JunctionSignalConfig.Default(greenDuration) });
                _owners[i] = junction;
            }

            foreach (var pair in _junctions)
            {
                var junction = pair.Value;
                junction.Turns = byNode[pair.Key];
                var cfg = network.TryGetStoredJunctionSignalConfig(pair.Key, out var stored)
                    ? JunctionSignalConfig.Sanitize(stored.Mode, stored.GreenA, stored.GreenB, greenDuration)
                    : JunctionSignalConfig.Default(greenDuration);
                ApplyJunctionPhases(junction, cfg);
            }

            _junctionList = new Junction[_junctions.Count];
            int jIdx = 0;
            foreach (var j in _junctions.Values) _junctionList[jIdx++] = j;

            var hits = new List<CurveIntersection>();
            foreach (var pair in byNode)
                foreach (var walk in JunctionSolver.Solve(network, pair.Key).Crosswalks)
                {
                    if (walk.IsOverpass) continue;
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
                        _crossesWalk[i] = true;
                    }
                    _crossings.Add((pair.Key, walk.EdgeId), blocking);
                }

            network.ActiveSignals = this;
        }

        private bool IsLeftTurnConnector(int connIdx) => Graph.Connectors[connIdx].Turn == LaneTurnMask.Left;

        private void ApplyJunctionPhases(Junction junction, JunctionSignalConfig config)
        {
            junction.Config = config;
            junction.Count = 0;
            junction.Clock = 0d;
            junction.Phase = 0;
            junction.Aspect = SignalAspect.Green;
            junction.IdleGreenTimer = 0f;
            junction.HasAnyDemand = false;
            junction.Requester = default;
            junction.Committed = junction.Serving = junction.RegularDue = false;
            junction.Resume = 0;

            var turns = junction.Turns;
            var armIndexByEdge = new Dictionary<EntityId, int>();
            var armEdges = new List<EntityId>();
            var armBuckets = new List<List<int>>();
            for (int k = 0; k < turns.Count; k++)
            {
                int connIdx = turns[k];
                var edgeId = Graph.EdgeLanes[Graph.Connectors[connIdx].Incoming.Index].EdgeId;
                if (!armIndexByEdge.TryGetValue(edgeId, out int bucketIdx))
                {
                    bucketIdx = armBuckets.Count;
                    armIndexByEdge.Add(edgeId, bucketIdx);
                    armEdges.Add(edgeId);
                    armBuckets.Add(new List<int>());
                }
                armBuckets[bucketIdx].Add(connIdx);
            }

            if (config.Mode == SignalPhaseMode.PriorityMainAxis && armBuckets.Count > 1)
                PromoteMainAxisArms(armEdges, armBuckets);

            int splitBasePhase = 0;
            if (config.Mode == SignalPhaseMode.SplitLeftTurn)
            {
                var throughGroups = new List<List<int>>();
                var leftGroups = new List<List<int>>();
                for (int b = 0; b < armBuckets.Count; b++)
                {
                    var bucket = armBuckets[b];
                    var nonLeft = new List<int>();
                    var left = new List<int>();
                    for (int k = 0; k < bucket.Count; k++)
                    {
                        if (IsLeftTurnConnector(bucket[k])) left.Add(bucket[k]);
                        else nonLeft.Add(bucket[k]);
                    }
                    if (nonLeft.Count > 0) SplitBucketIntoConflictFreeGroups(nonLeft, throughGroups);
                    if (left.Count > 0) SplitBucketIntoConflictFreeGroups(left, leftGroups);
                }

                ColorGroups(junction, throughGroups, 0);
                splitBasePhase = junction.Count;
                ColorGroups(junction, leftGroups, splitBasePhase);
            }
            else
            {
                var groups = new List<List<int>>();
                for (int b = 0; b < armBuckets.Count; b++)
                    SplitBucketIntoConflictFreeGroups(armBuckets[b], groups);
                ColorGroups(junction, groups, 0);
            }

            junction.PhaseDemand = new int[junction.Count];
            if (config.IsDefault(GreenDuration))
            {
                junction.PhaseGreenDurations = null;
                junction.PhaseStartOffsets = null;
                return;
            }

            var greens = new float[junction.Count];
            var offsets = new double[junction.Count + 1];
            offsets[0] = 0d;
            for (int p = 0; p < junction.Count; p++)
            {
                float g = config.Mode == SignalPhaseMode.SplitLeftTurn && splitBasePhase > 0
                    ? (p < splitBasePhase ? config.GreenA : config.GreenB)
                    : (p == 0 ? config.GreenA : config.GreenB);
                greens[p] = g;
                offsets[p + 1] = offsets[p] + g + YellowDuration + AllRedDuration;
            }
            junction.PhaseGreenDurations = greens;
            junction.PhaseStartOffsets = offsets;
        }

        private void PromoteMainAxisArms(List<EntityId> armEdges, List<List<int>> armBuckets)
        {
            int count = armBuckets.Count;
            var weights = new float[count];
            var dirs = new Vec2[count];
            for (int i = 0; i < count; i++)
            {
                if (_network.TryGetEdge(armEdges[i], out var edge))
                {
                    var profile = RoadProfile.Get(edge);
                    weights[i] = profile.Lanes.Length * 100f + profile.RoadwayHalfWidth;
                }
                var firstLane = Graph.EdgeLanes[Graph.Connectors[armBuckets[i][0]].Incoming.Index];
                dirs[i] = new Vec2(firstLane.EndTangent.X, firstLane.EndTangent.Z).Normalized;
            }

            int bestA = 0, bestB = -1;
            float bestScore = weights[0];
            for (int i = 0; i < count; i++)
            {
                if (weights[i] > bestScore)
                {
                    bestScore = weights[i];
                    bestA = i;
                    bestB = -1;
                }
                for (int j = i + 1; j < count; j++)
                {
                    if (Vec2.Dot(dirs[i], dirs[j]) < -0.5f)
                    {
                        float pairScore = weights[i] + weights[j];
                        if (pairScore > bestScore)
                        {
                            bestScore = pairScore;
                            bestA = i;
                            bestB = j;
                        }
                    }
                }
            }

            if (bestA != 0)
            {
                (armEdges[0], armEdges[bestA]) = (armEdges[bestA], armEdges[0]);
                (armBuckets[0], armBuckets[bestA]) = (armBuckets[bestA], armBuckets[0]);
                if (bestB == 0) bestB = bestA;
            }
            if (bestB > 1)
            {
                (armEdges[1], armEdges[bestB]) = (armEdges[bestB], armEdges[1]);
                (armBuckets[1], armBuckets[bestB]) = (armBuckets[bestB], armBuckets[1]);
            }
        }

        private void SplitBucketIntoConflictFreeGroups(List<int> bucket, List<List<int>> groups)
        {
            if (!HasInternalConflict(Graph, bucket))
            {
                groups.Add(bucket);
                return;
            }
            int startGroup = groups.Count;
            for (int k = 0; k < bucket.Count; k++)
            {
                int connIdx = bucket[k];
                bool placed = false;
                for (int g = startGroup; g < groups.Count; g++)
                {
                    if (!ConflictsWithGroup(Graph, connIdx, groups[g]))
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

        private void ColorGroups(Junction junction, List<List<int>> groups, int basePhase)
        {
            if (groups.Count == 0) return;
            var groupColors = new List<int>(groups.Count);
            var used = new bool[Math.Max(8, groups.Count + basePhase + 1)];
            int localCount = 0;
            for (int g = 0; g < groups.Count; g++)
            {
                Array.Clear(used, 0, localCount);
                for (int prev = 0; prev < g; prev++)
                {
                    if (GroupsConflict(Graph, groups[g], groups[prev]))
                        used[groupColors[prev]] = true;
                }
                int color = 0;
                while (color < localCount && used[color]) color++;
                groupColors.Add(color);
                localCount = Math.Max(localCount, color + 1);
                int phase = basePhase + color;
                junction.Count = Math.Max(junction.Count, phase + 1);
                var grp = groups[g];
                for (int k = 0; k < grp.Count; k++)
                    _phase[grp[k]] = phase;
            }
        }

        public bool SetJunctionSignalConfig(EntityId nodeId, SignalPhaseMode mode, float greenA, float greenB)
        {
            var config = JunctionSignalConfig.Sanitize(mode, greenA, greenB, GreenDuration);
            _network.StoreJunctionSignalConfig(nodeId, config, GreenDuration);
            if (!_junctions.TryGetValue(nodeId, out var junction)) return false;
            ApplyJunctionPhases(junction, config);
            return true;
        }

        public JunctionSignalConfig GetJunctionSignalConfig(EntityId nodeId)
        {
            if (_junctions.TryGetValue(nodeId, out var junction)) return junction.Config;
            return _network.GetJunctionSignalConfig(nodeId, GreenDuration);
        }

        public SavedJunctionSignalConfig[] CaptureSignalConfigs() => _network.CaptureJunctionSignalConfigs();

        public void RestoreSignalConfigs(SavedJunctionSignalConfig[] configs)
        {
            foreach (var pair in _junctions)
                ApplyJunctionPhases(pair.Value, JunctionSignalConfig.Default(GreenDuration));
            if (configs == null || configs.Length == 0) return;
            for (int i = 0; i < configs.Length; i++)
            {
                var c = configs[i];
                var nodeId = c.NodeId.Value;
                if (!nodeId.IsValid) continue;
                var clean = JunctionSignalConfig.Sanitize(c.Mode, c.GreenA, c.GreenB, GreenDuration);
                _network.StoreJunctionSignalConfig(nodeId, clean, GreenDuration);
                if (_junctions.TryGetValue(nodeId, out var junction))
                    ApplyJunctionPhases(junction, clean);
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
                    j.Requester = default;
                    j.Committed = false;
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

        internal void RequestGreen(int turn, EntityId vehicle, bool committed)
        {
            var j = _owners[turn];
            if (j == null || j.Count < 2) return;
            if (j.Requester.IsValid && (j.Committed != committed ? j.Committed : j.Requester.CompareTo(vehicle) <= 0)) return;
            j.Requester = vehicle;
            j.RequestedPhase = _phase[turn];
            j.Committed = committed;
        }

        // Only divert a normal cycle at the end of all-red. A blocked approach
        // shares service with the next waiting arm after a full green.
        private bool StepPriority(Junction j, float dt, double period)
        {
            double start = j.PhaseStartOffsets?[j.Phase] ?? j.Phase * period;
            double green = j.PhaseGreenDurations?[j.Phase] ?? GreenDuration;
            double elapsed = j.Clock - start;
            if (j.Serving && !j.Committed && (!j.Requester.IsValid || elapsed >= green))
            {
                j.Serving = false;
                // Rotate independently of the preempted phase. Repeated calls
                // on one approach must not always give the same arm its turn.
                for (int n = 0; n < j.Count; n++)
                {
                    int phase = (j.Resume + n) % j.Count;
                    if (phase == j.Phase || j.PhaseDemand[phase] == 0) continue;
                    j.Resume = phase;
                    j.RegularDue = true;
                    break;
                }
            }
            if (j.RegularDue && j.Phase == j.Resume && j.Aspect == SignalAspect.Green)
            {
                if (elapsed < JunctionSignalConfig.MinGreenDuration && j.PhaseDemand[j.Phase] > 0) return false;
                j.RegularDue = false;
                j.Resume = (j.Resume + 1) % j.Count;
            }
            int target = j.RegularDue ? j.Resume : j.Requester.IsValid ? j.RequestedPhase : -1;
            if (target < 0) return false;
            j.IdleGreenTimer = 0;
            if (j.Aspect == SignalAspect.Green)
            {
                if (j.Phase == target)
                {
                    if (j.RegularDue) return false;
                    if (!j.Serving)
                    {
                        j.Serving = true;
                        j.Clock = start;
                    }
                    j.Clock = Math.Min(j.Clock + dt, start + green);
                    return true;
                }
                j.Clock = start + green;
                j.Aspect = SignalAspect.Yellow;
                j.Serving = false;
                return true;
            }
            double red = start + green + YellowDuration;
            if (j.Aspect == SignalAspect.Yellow)
            {
                j.Clock = Math.Min(red, j.Clock + dt);
                if (j.Clock >= red) j.Aspect = SignalAspect.Red;
                return true;
            }
            j.Clock = Math.Min(red + AllRedDuration, j.Clock + dt);
            if (j.Clock < red + AllRedDuration) return true;
            foreach (int turn in j.Turns)
                if (_crossingUsers[turn] > 0 || _pedestrianUsers[turn] > 0) return true;
            j.Phase = target;
            j.Clock = j.PhaseStartOffsets?[target] ?? target * period;
            j.Aspect = SignalAspect.Green;
            j.Serving = !j.RegularDue;
            return true;
        }

        public int GetPhaseCount(EntityId nodeId) => _junctions.TryGetValue(nodeId, out var j) ? j.Count : 0;

        public int GetConnectorPhase(LaneId connectorLane)
        {
            int i = connectorLane.Index;
            if (!IsCurrent || !connectorLane.IsConnector || (uint)i >= (uint)_owners.Length || _owners[i] == null) return -1;
            return _phase[i];
        }

        public void Step(float dt)
        {
            if (!(dt > 0) || !float.IsFinite(dt) || !IsCurrent) return;
            double defaultPeriod = (double)GreenDuration + YellowDuration + AllRedDuration;
            for (int i = 0; i < _junctionList.Length; i++)
            {
                var j = _junctionList[i];
                if (j.Count <= 0) continue;
                if ((j.Requester.IsValid || j.Serving || j.RegularDue) && StepPriority(j, dt, defaultPeriod)) continue;
                int prevPhase = j.Phase;
                var customGreens = j.PhaseGreenDurations;
                if (customGreens == null)
                {
                    double cycle = j.Count * defaultPeriod;
                    bool earlyAdvance = false;
                    if (j.Count > 1 && j.HasAnyDemand && j.Aspect == SignalAspect.Green)
                    {
                        if (j.PhaseDemand[j.Phase] == 0 && HasOtherPhaseDemand(j, j.Phase))
                        {
                            j.IdleGreenTimer += dt;
                            if (j.IdleGreenTimer >= EarlyAdvanceIdleSeconds)
                            {
                                double phaseEndGreen = j.Phase * defaultPeriod + GreenDuration;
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

                    int nextPhase = (int)(j.Clock / defaultPeriod);
                    if (nextPhase >= j.Count) nextPhase = 0;
                    double t = j.Clock - nextPhase * defaultPeriod;

                    if (nextPhase != prevPhase && j.Count > 1 && j.HasAnyDemand && j.PhaseDemand[nextPhase] == 0)
                    {
                        int chosen = FindNextDemandedPhase(j, nextPhase);
                        if (chosen >= 0 && chosen != nextPhase)
                        {
                            nextPhase = chosen;
                            j.Clock = nextPhase * defaultPeriod + t;
                        }
                    }

                    if (nextPhase != prevPhase)
                        j.IdleGreenTimer = 0f;

                    j.Phase = nextPhase;
                    j.Aspect = t < GreenDuration ? SignalAspect.Green :
                        t < GreenDuration + YellowDuration ? SignalAspect.Yellow : SignalAspect.Red;
                }
                else
                {
                    var offsets = j.PhaseStartOffsets;
                    double cycle = offsets[j.Count];
                    bool earlyAdvance = false;
                    if (j.Count > 1 && j.HasAnyDemand && j.Aspect == SignalAspect.Green)
                    {
                        if (j.PhaseDemand[j.Phase] == 0 && HasOtherPhaseDemand(j, j.Phase))
                        {
                            j.IdleGreenTimer += dt;
                            if (j.IdleGreenTimer >= EarlyAdvanceIdleSeconds)
                            {
                                double phaseEndGreen = offsets[j.Phase] + customGreens[j.Phase];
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

                    int nextPhase = 0;
                    for (int p = 0; p < j.Count; p++)
                    {
                        if (j.Clock < offsets[p + 1])
                        {
                            nextPhase = p;
                            break;
                        }
                    }
                    double t = j.Clock - offsets[nextPhase];

                    if (nextPhase != prevPhase && j.Count > 1 && j.HasAnyDemand && j.PhaseDemand[nextPhase] == 0)
                    {
                        int chosen = FindNextDemandedPhase(j, nextPhase);
                        if (chosen >= 0 && chosen != nextPhase)
                        {
                            nextPhase = chosen;
                            double clampedT = Math.Min(t, customGreens[nextPhase]);
                            j.Clock = offsets[nextPhase] + clampedT;
                            t = clampedT;
                        }
                    }

                    if (nextPhase != prevPhase)
                        j.IdleGreenTimer = 0f;

                    j.Phase = nextPhase;
                    double green = customGreens[nextPhase];
                    j.Aspect = t < green ? SignalAspect.Green :
                        t < green + YellowDuration ? SignalAspect.Yellow : SignalAspect.Red;
                }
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
        public bool HasPedestrianConflict(EntityId nodeId, EntityId roadEdgeId) =>
            _crossings.TryGetValue((nodeId, roadEdgeId), out var list) && list.Count > 0;

        public bool HasAnyPedestrianConflictAtJunction(EntityId nodeId)
        {
            foreach (var pair in _crossings)
                if (pair.Key.Item1 == nodeId && pair.Value.Count > 0) return true;
            return false;
        }

        internal bool PedestriansOccupy(int connector) => _pedestrianUsers[connector] > 0;
        internal bool CrossesWalk(int connector) => _crossesWalk[connector];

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
                !_junctions.TryGetValue(nodeId, out var signal) || signal.Aspect == SignalAspect.Red ||
                signal.Requester.IsValid && !signal.RegularDue) return false;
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
