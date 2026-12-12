using System;
using System.Collections.Generic;

namespace XCity.V2
{
    [Flags]
    public enum LaneTurnMask : byte
    {
        None = 0,
        Straight = 1,
        Left = 2,
        Right = 4,
        All = Straight | Left | Right
    }

    [Serializable]
    public struct SavedLaneTurnMask
    {
        public SavedId EdgeId;
        public int LaneIndex;
        public LaneTurnMask Mask;
    }

    public struct RoadNode
    {
        public EntityId Id;
        public Vec3 Position;
        public bool HasTrafficLight, IsMapGate;
    }
    public struct RoadEdge
    {
        public EntityId Id, StartNode, EndNode;
        public CubicBezier3D Curve;
        public float Length;
        public RoadKind Kind;
        public RoadElevationMode Elevation;
        public byte LaneFlags;
        public RoadEditFlags EditFlags;
        public RoadBridgeDesign Bridge;
        public float TrafficLoad;
        internal bool RunsInReverse => Kind == RoadKind.OneWay && (EditFlags & RoadEditFlags.ReverseOneWay) != 0;
        public bool OpenMedian => (EditFlags & RoadEditFlags.OpenMedian) != 0;
        public bool HasYieldStart => (EditFlags & RoadEditFlags.YieldStart) != 0;
        public bool HasYieldEnd => (EditFlags & RoadEditFlags.YieldEnd) != 0;
        public bool HasYieldAt(EntityId nodeId) =>
            nodeId == StartNode ? HasYieldStart : nodeId == EndNode && HasYieldEnd;
        public bool HasTramTrack => (EditFlags & RoadEditFlags.TramTrack) != 0 && RoadProfile.SupportsTramTrack(Kind);
        public bool HasPedestrianOverpassStart => (EditFlags & RoadEditFlags.PedestrianOverpassStart) != 0;
        public bool HasPedestrianOverpassEnd => (EditFlags & RoadEditFlags.PedestrianOverpassEnd) != 0;
        internal bool IsElevatedPedestrian => Kind == RoadKind.Pedestrian &&
            Elevation is RoadElevationMode.Elevated or RoadElevationMode.Bridge;
        public bool HasPedestrianOverpassAt(EntityId nodeId) =>
            nodeId == StartNode ? HasPedestrianOverpassStart : nodeId == EndNode && HasPedestrianOverpassEnd;
    }

    public sealed class RoadNetworkV2
    {
        private readonly EntityPool<RoadNode> _nodes = new EntityPool<RoadNode>();
        private readonly EntityPool<RoadEdge> _edges = new EntityPool<RoadEdge>();
        private readonly EntityPool<EntityId> _chunks = new EntityPool<EntityId>();
        private readonly Dictionary<EntityId, List<EntityId>> _adjacent = new Dictionary<EntityId, List<EntityId>>();
        private readonly Dictionary<EntityId, List<EntityId>> _edgeChunks = new Dictionary<EntityId, List<EntityId>>();
        private readonly Dictionary<(EntityId EdgeId, int LaneIndex), LaneTurnMask> _laneTurnMasks =
            new Dictionary<(EntityId, int), LaneTurnMask>();
        private readonly Dictionary<EntityId, JunctionSignalConfig> _signalConfigs =
            new Dictionary<EntityId, JunctionSignalConfig>();
        private readonly SpatialHash2D _nodeIndex, _edgeChunkIndex;
        private readonly List<EntityId> _hits = new List<EntityId>();
        private int[] _stamps = Array.Empty<int>();
        private int _stamp;
        public TrafficSignalSystemV2 ActiveSignals { get; internal set; }
        public VehicleSimulationV2 ActiveFleet { get; internal set; }
        public void CopyNodeIds(List<EntityId> results) => _nodes.CopyAliveIds(results);
        public void CopyEdgeIds(List<EntityId> results) => _edges.CopyAliveIds(results);
        public int NodeCount => _nodes.Count;
        public int EdgeCount => _edges.Count;
        internal readonly object TrafficSync = new object();

        internal void SetTrafficLoad(EntityId id, float load)
        {
            if (_edges.IsAlive(id)) _edges.GetRef(id).TrafficLoad = load;
        }

        public int Version { get; private set; }
        public event Action<EntityId> NodeChanged, EdgeChanged;

        public LaneTurnMask GetLaneTurnMask(EntityId edgeId, int laneIndex)
        {
            if (!edgeId.IsValid || laneIndex < 0) return LaneTurnMask.All;
            return _laneTurnMasks.TryGetValue((edgeId, laneIndex), out var mask) ? mask : LaneTurnMask.All;
        }

        public bool SetLaneTurnMask(EntityId edgeId, int laneIndex, LaneTurnMask mask)
        {
            bool changed;
            lock (TrafficSync)
            {
                if (!_edges.IsAlive(edgeId) || laneIndex < 0) return false;
                mask &= LaneTurnMask.All;
                var key = (edgeId, laneIndex);
                var current = _laneTurnMasks.TryGetValue(key, out var existing) ? existing : LaneTurnMask.All;
                if (current == mask) return false;
                if (_recording != null)
                {
                    Record(new Change { MaskEdge = edgeId, MaskLane = laneIndex, OldMask = current, NewMask = mask });
                    return true;
                }
                ApplyLaneMask(edgeId, laneIndex, mask);
                Version++;
                changed = true;
            }
            if (changed) EdgeChanged?.Invoke(edgeId);
            return changed;
        }

        private void ApplyLaneMask(EntityId edgeId, int laneIndex, LaneTurnMask mask)
        {
            var key = (edgeId, laneIndex);
            if (mask == LaneTurnMask.All) _laneTurnMasks.Remove(key);
            else _laneTurnMasks[key] = mask;
        }

        public SavedLaneTurnMask[] CaptureLaneTurnMasks()
        {
            lock (TrafficSync)
            {
                if (_laneTurnMasks.Count == 0) return Array.Empty<SavedLaneTurnMask>();
                var list = new List<SavedLaneTurnMask>(_laneTurnMasks.Count);
                foreach (var pair in _laneTurnMasks)
                {
                    if (!_edges.IsAlive(pair.Key.EdgeId) || pair.Value == LaneTurnMask.All) continue;
                    list.Add(new SavedLaneTurnMask
                    {
                        EdgeId = new SavedId(pair.Key.EdgeId),
                        LaneIndex = pair.Key.LaneIndex,
                        Mask = pair.Value
                    });
                }
                return list.Count == 0 ? Array.Empty<SavedLaneTurnMask>() : list.ToArray();
            }
        }

        public void RestoreLaneTurnMasks(SavedLaneTurnMask[] masks)
        {
            lock (TrafficSync)
            {
                _laneTurnMasks.Clear();
                if (masks == null || masks.Length == 0) return;
                bool any = false;
                for (int i = 0; i < masks.Length; i++)
                {
                    var m = masks[i];
                    var edgeId = m.EdgeId.Value;
                    var clean = m.Mask & LaneTurnMask.All;
                    if (!_edges.IsAlive(edgeId) || m.LaneIndex < 0 || clean == LaneTurnMask.All) continue;
                    _laneTurnMasks[(edgeId, m.LaneIndex)] = clean;
                    any = true;
                }
                if (any) Version++;
            }
        }

        public JunctionSignalConfig GetJunctionSignalConfig(EntityId nodeId, float defaultGreen = 7f)
        {
            if (nodeId.IsValid && _signalConfigs.TryGetValue(nodeId, out var cfg)) return cfg;
            return JunctionSignalConfig.Default(defaultGreen);
        }

        internal bool TryGetStoredJunctionSignalConfig(EntityId nodeId, out JunctionSignalConfig config) =>
            _signalConfigs.TryGetValue(nodeId, out config);

        internal void StoreJunctionSignalConfig(EntityId nodeId, JunctionSignalConfig config, float defaultGreen)
        {
            lock (TrafficSync)
            {
                if (!_nodes.IsAlive(nodeId)) return;
                if (config.IsDefault(defaultGreen)) _signalConfigs.Remove(nodeId);
                else _signalConfigs[nodeId] = config;
            }
        }

        public bool SetJunctionSignalConfig(EntityId nodeId, SignalPhaseMode mode, float greenA, float greenB)
        {
            if (!_nodes.IsAlive(nodeId)) return false;
            var signals = ActiveSignals;
            if (signals != null && signals.IsCurrent)
                return signals.SetJunctionSignalConfig(nodeId, mode, greenA, greenB);
            float defaultGreen = 7f;
            var config = JunctionSignalConfig.Sanitize(mode, greenA, greenB, defaultGreen);
            StoreJunctionSignalConfig(nodeId, config, defaultGreen);
            return true;
        }

        public SavedJunctionSignalConfig[] CaptureJunctionSignalConfigs()
        {
            lock (TrafficSync)
            {
                if (_signalConfigs.Count == 0) return Array.Empty<SavedJunctionSignalConfig>();
                var list = new List<SavedJunctionSignalConfig>(_signalConfigs.Count);
                foreach (var pair in _signalConfigs)
                {
                    if (!_nodes.IsAlive(pair.Key)) continue;
                    list.Add(new SavedJunctionSignalConfig
                    {
                        NodeId = new SavedId(pair.Key),
                        Mode = pair.Value.Mode,
                        GreenA = pair.Value.GreenA,
                        GreenB = pair.Value.GreenB
                    });
                }
                return list.Count == 0 ? Array.Empty<SavedJunctionSignalConfig>() : list.ToArray();
            }
        }

        public void RestoreJunctionSignalConfigs(SavedJunctionSignalConfig[] configs)
        {
            lock (TrafficSync)
            {
                _signalConfigs.Clear();
                if (configs == null || configs.Length == 0) return;
                for (int i = 0; i < configs.Length; i++)
                {
                    var c = configs[i];
                    var nodeId = c.NodeId.Value;
                    if (!_nodes.IsAlive(nodeId)) continue;
                    var clean = JunctionSignalConfig.Sanitize(c.Mode, c.GreenA, c.GreenB, 7f);
                    if (!clean.IsDefault(7f)) _signalConfigs[nodeId] = clean;
                }
            }
            var signals = ActiveSignals;
            if (signals != null && signals.IsCurrent)
                signals.RestoreSignalConfigs(configs);
        }

        private struct Change
        {
            public bool IsEdge;
            public EntityId MaskEdge;
            public int MaskLane;
            public LaneTurnMask OldMask, NewMask;
            public RoadNode OldNode, NewNode;
            public RoadEdge OldEdge, NewEdge;
            public List<(int Lane, LaneTurnMask Mask)> RemovedLaneMasks;
            public JunctionSignalConfig? RemovedSignalConfig;
        }
        private sealed class RoadNetworkDiff : List<Change>
        {
            internal TerrainPatchDiff Grading;
            internal ContinuousHeightmap Terrain;
        }
        public float WorldSize { get; }
        internal const byte StarterRoadFlag = 1 << 7;
        internal const byte HighwayTaperFlag = 1 << 6;
        internal object ActiveCommand => _recording;
        internal bool UndoCommand(object token) => _undo.Count > 0 && _undo.Peek() == token && Undo();
        internal bool RedoCommand(object token) => _redo.Count > 0 && _redo.Peek() == token && Redo();
        internal void ClearHistory()
        {
            lock (TrafficSync)
            {
                _undo.Clear();
                _redo.Clear();
            }
        }
        internal void AttachGrading(ContinuousHeightmap terrain, TerrainPatchDiff patch)
        {
            _recording.Grading = patch;
            _recording.Terrain = terrain;
        }
        private readonly Stack<RoadNetworkDiff> _undo = new Stack<RoadNetworkDiff>(), _redo = new Stack<RoadNetworkDiff>();
        private RoadNetworkDiff _recording;

        public RoadNetworkV2(float worldSize = MapGenerator.Size * 4f, float bucketSize = 16)
        {
            WorldSize = worldSize;
            _nodeIndex = new SpatialHash2D(worldSize, bucketSize);
            _edgeChunkIndex = new SpatialHash2D(worldSize, bucketSize);
        }
        public bool TryGetNode(EntityId id, out RoadNode node) => _nodes.TryGet(id, out node);
        public bool TryGetEdge(EntityId id, out RoadEdge edge) => _edges.TryGet(id, out edge);

        public bool TrySetMedianOpen(EntityId edgeId, bool open)
        {
            if (!TryGetEdge(edgeId, out var edge)) return false;
            if (RoadProfile.Get(edge).MedianHalfWidth <= 0f) return false;
            RoadEditFlags nextFlags = open
                ? (edge.EditFlags | RoadEditFlags.OpenMedian)
                : (edge.EditFlags & ~(RoadEditFlags.OpenMedian | RoadEditFlags.OpenMedianFull));
            if (nextFlags == edge.EditFlags) return true;
            edge.EditFlags = nextFlags;
            Execute(n => n.UpdateEdge(edge));
            return true;
        }

        // Commands can group several ordinary edits. Observers see the finished topology once.
        public void Execute(Action<RoadNetworkV2> command)
        {
            lock (TrafficSync)
            {
                if (command == null) throw new ArgumentNullException(nameof(command));
                if (_recording != null) throw new InvalidOperationException("Nested road command.");
                var diff = new RoadNetworkDiff();
                _recording = diff;
                try { command(this); }
                catch { Replay(diff, false); throw; }
                finally { _recording = null; }
                Commit(diff);
            }
        }

        private void Commit(RoadNetworkDiff diff)
        {
            if (diff.Count == 0) return;
            _undo.Push(diff);
            _redo.Clear();
            Notify(diff);
        }
        private void Notify(RoadNetworkDiff diff)
        {
            Version++;
            var nodes = new HashSet<EntityId>();
            var edges = new HashSet<EntityId>();
            foreach (var change in diff)
            {
                if (change.MaskEdge.IsValid) edges.Add(change.MaskEdge);
                else if (change.IsEdge)
                {
                    var old = change.OldEdge; var next = change.NewEdge;
                    edges.Add(next.Id.IsValid ? next.Id : old.Id);
                    if (old.Id.IsValid) { nodes.Add(old.StartNode); nodes.Add(old.EndNode); }
                    if (next.Id.IsValid) { nodes.Add(next.StartNode); nodes.Add(next.EndNode); }
                }
                else nodes.Add(change.NewNode.Id.IsValid ? change.NewNode.Id : change.OldNode.Id);
            }
            foreach (var id in nodes) NodeChanged?.Invoke(id);
            foreach (var id in edges) EdgeChanged?.Invoke(id);
        }
        public bool Undo() => Transfer(_undo, _redo, false);
        public bool Redo() => Transfer(_redo, _undo, true);
        private bool Transfer(Stack<RoadNetworkDiff> from, Stack<RoadNetworkDiff> to, bool forward)
        {
            lock (TrafficSync)
            {
                if (_recording != null) throw new InvalidOperationException("Active road command.");
                if (from.Count == 0) return false;
                var diff = from.Pop();
                Replay(diff, forward);
                to.Push(diff);
                Notify(diff);
                return true;
            }
        }
        private void Replay(RoadNetworkDiff diff, bool forward)
        {
            for (int i = 0; i < diff.Count; i++)
                Apply(diff[forward ? i : diff.Count - 1 - i], forward);
            if (forward) diff.Grading?.Apply(diff.Terrain);
            else diff.Grading?.Revert(diff.Terrain);
        }
        private void Record(Change change)
        {
            Apply(change, true);
            if (_recording != null) _recording.Add(change);
            else Commit(new RoadNetworkDiff { change });
        }
        private void Apply(Change change, bool forward)
        {
            if (change.MaskEdge.IsValid)
            {
                ApplyLaneMask(change.MaskEdge, change.MaskLane, forward ? change.NewMask : change.OldMask);
                return;
            }
            if (change.IsEdge)
            {
                var old = forward ? change.OldEdge : change.NewEdge;
                var edge = forward ? change.NewEdge : change.OldEdge;
                if (old.Id.IsValid)
                {
                    _adjacent[old.StartNode].Remove(old.Id);
                    _adjacent[old.EndNode].Remove(old.Id);
                    foreach (var chunk in _edgeChunks[old.Id])
                    {
                        _edgeChunkIndex.Remove(chunk);
                        _chunks.Release(chunk);
                    }
                    _edgeChunks.Remove(old.Id);
                    if (!edge.Id.IsValid)
                    {
                        _edges.Release(old.Id);
                        RemoveLaneMasks(old.Id);
                    }
                }
                if (edge.Id.IsValid)
                {
                    _edges.RestoreAt(edge.Id, edge);
                    if (!forward && change.RemovedLaneMasks != null)
                        foreach (var entry in change.RemovedLaneMasks)
                            _laneTurnMasks[(edge.Id, entry.Lane)] = entry.Mask;
                    _adjacent[edge.StartNode].Add(edge.Id);
                    _adjacent[edge.EndNode].Add(edge.Id);
                    int count = Math.Max(1, (int)Math.Ceiling(edge.Length / 16));
                    var chunks = new List<EntityId>(count);
                    _edgeChunks.Add(edge.Id, chunks);
                    float from = 0, half = RoadProfile.Get(edge).HalfWidth;
                    for (int i = 1; i <= count; i++)
                    {
                        float to = i == count ? 1 : edge.Curve.ParameterAtDistance(edge.Length * (i / (float)count));
                        var chunk = _chunks.Allocate(edge.Id);
                        _edgeChunkIndex.Insert(chunk, edge.Curve.SectionBounds(from, to, half));
                        chunks.Add(chunk);
                        from = to;
                    }
                    if (_stamps.Length < _edges.Capacity) Array.Resize(ref _stamps, _edges.Capacity);
                    if (_hits.Capacity < _chunks.Count) _hits.Capacity = Math.Max(_chunks.Count, _hits.Capacity * 2);
                }
                return;
            }
            var previous = forward ? change.OldNode : change.NewNode;
            var node = forward ? change.NewNode : change.OldNode;
            if (previous.Id.IsValid) _nodeIndex.Remove(previous.Id);
            if (!node.Id.IsValid)
            {
                _signalConfigs.Remove(previous.Id);
                _nodes.Release(previous.Id);
                _adjacent.Remove(previous.Id);
                return;
            }
            _nodes.RestoreAt(node.Id, node);
            if (!forward && change.RemovedSignalConfig.HasValue)
                _signalConfigs[node.Id] = change.RemovedSignalConfig.Value;
            if (!previous.Id.IsValid) _adjacent.Add(node.Id, new List<EntityId>());
            _nodeIndex.Insert(node.Id, new Bounds2D(node.Position.X, node.Position.Z, node.Position.X, node.Position.Z));
        }

        private static bool Finite(Vec3 p) => Finite(p.X) && Finite(p.Y) && Finite(p.Z);
        private static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
        internal void RestoreNode(RoadNode node)
        {
            if (!node.Id.IsValid || _nodes.IsIndexOccupied(node.Id.Index) || !Finite(node.Position))
                throw new ArgumentException("Invalid saved road node.");
            Apply(new Change { NewNode = node }, true);
            Version++;
        }

        internal void RestoreEdge(RoadEdge edge)
        {
            if (!edge.Id.IsValid || _edges.IsIndexOccupied(edge.Id.Index)) throw new ArgumentException("Duplicate road edge.");
            Validate(edge);
            Apply(new Change { IsEdge = true, NewEdge = edge }, true);
            Version++;
        }

        public EntityId AddNode(Vec3 position, bool hasTrafficLight = false, bool isMapGate = false)
        {
            lock (TrafficSync)
            {
                if (!Finite(position)) throw new ArgumentOutOfRangeException(nameof(position));
                var node = new RoadNode { Position = position, HasTrafficLight = hasTrafficLight, IsMapGate = isMapGate, Id = _nodes.Allocate() };
                Record(new Change { NewNode = node });
                return node.Id;
            }
        }
        public EntityId AddEdge(EntityId startNode, EntityId endNode, CubicBezier3D curve, RoadKind kind,
            RoadElevationMode elevation = RoadElevationMode.Ground, byte laneFlags = 0, RoadEditFlags editFlags = RoadEditFlags.None,
            RoadBridgeDesign bridge = default)
        {
            lock (TrafficSync)
            {
                var edge = new RoadEdge { StartNode = startNode, EndNode = endNode, Curve = curve, Kind = kind,
                    Elevation = elevation, LaneFlags = laneFlags, EditFlags = editFlags, Length = curve.Length,
                    Bridge = elevation == RoadElevationMode.Bridge ? bridge : default };
                Validate(edge);
                edge.Id = _edges.Allocate();
                Record(new Change { IsEdge = true, NewEdge = edge });
                return edge.Id;
            }
        }
        private void Validate(RoadEdge edge)
        {
            if (!_nodes.TryGet(edge.StartNode, out var start) || !_nodes.TryGet(edge.EndNode, out var end) ||
                start.Id == end.Id || (byte)edge.Kind > (byte)RoadKind.HighwayRamp ||
                (byte)edge.Elevation > (byte)RoadElevationMode.Tunnel || !Finite(edge.Curve.Length) ||
                edge.Curve.Length <= 0 || edge.Curve.Length / 16 >= int.MaxValue || !Finite(edge.TrafficLoad) ||
                !MatchesNode(start.Position, edge.Curve.P0, RoadEditFlags.HighwayRampShoulderStart) ||
                !MatchesNode(end.Position, edge.Curve.P3, RoadEditFlags.HighwayRampShoulderEnd))
                throw new ArgumentException("Invalid edge geometry, profile or endpoints.");

            bool MatchesNode(Vec3 node, Vec3 point, RoadEditFlags shoulder)
            {
                if (Vec3.DistanceSq(node, point) <= 1e-8f) return true;
                return edge.Kind == RoadKind.HighwayRamp && (edge.EditFlags & shoulder) != 0 &&
                    Math.Abs(node.Y - point.Y) <= .002f && Vec3.DistanceSq(node, point) <= 32f * 32f;
            }
        }
        public bool UpdateEdge(RoadEdge edge)
        {
            lock (TrafficSync)
            {
                if (!_edges.TryGet(edge.Id, out var old)) return false;
                Validate(edge);
                edge.Length = edge.Curve.Length;
                Record(new Change { IsEdge = true, OldEdge = old, NewEdge = edge });
                return true;
            }
        }
        public bool UpdateNode(RoadNode node)
        {
            lock (TrafficSync)
            {
                if (!_nodes.TryGet(node.Id, out var old)) return false;
                if (!Finite(node.Position)) throw new ArgumentOutOfRangeException(nameof(node));
                if (_recording == null) { Execute(n => n.UpdateNode(node)); return true; }
                var delta = node.Position - old.Position;
                Record(new Change { OldNode = old, NewNode = node });
                if (delta.LengthSq == 0) return true;
                foreach (var id in _adjacent[node.Id].ToArray())
                {
                    var edge = _edges.GetRef(id);
                    var c = edge.Curve;
                    var start = (edge.EditFlags & RoadEditFlags.HighwayRampShoulderStart) != 0 ? c.P0 + delta : node.Position;
                    var end = (edge.EditFlags & RoadEditFlags.HighwayRampShoulderEnd) != 0 ? c.P3 + delta : node.Position;
                    edge.Curve = edge.StartNode == node.Id
                        ? new CubicBezier3D(start, c.P1 + delta, c.P2, c.P3)
                        : new CubicBezier3D(c.P0, c.P1, c.P2 + delta, end);
                    UpdateEdge(edge);
                }
                return true;
            }
        }
        private readonly List<int> _laneMaskCleanup = new List<int>();

        private void RemoveLaneMasks(EntityId edgeId)
        {
            _laneMaskCleanup.Clear();
            foreach (var pair in _laneTurnMasks)
                if (pair.Key.EdgeId == edgeId) _laneMaskCleanup.Add(pair.Key.LaneIndex);
            foreach (int lane in _laneMaskCleanup) _laneTurnMasks.Remove((edgeId, lane));
        }

        public bool RemoveNode(EntityId id)
        {
            lock (TrafficSync)
            {
                if (!_nodes.TryGet(id, out var node) || _adjacent[id].Count != 0) return false;
                Record(new Change { OldNode = node,
                    RemovedSignalConfig = _signalConfigs.TryGetValue(id, out var config) ? config : (JunctionSignalConfig?)null });
                return true;
            }
        }
        public bool RemoveEdge(EntityId id, bool pruneOrphanNodes = true)
        {
            lock (TrafficSync)
            {
                if (!_edges.TryGet(id, out var edge)) return false;
                if (_recording == null) { Execute(n => n.RemoveEdge(id, pruneOrphanNodes)); return true; }
                List<(int Lane, LaneTurnMask Mask)> masks = null;
                foreach (var pair in _laneTurnMasks)
                    if (pair.Key.EdgeId == id)
                    {
                        masks ??= new List<(int, LaneTurnMask)>();
                        masks.Add((pair.Key.LaneIndex, pair.Value));
                    }
                Record(new Change { IsEdge = true, OldEdge = edge, RemovedLaneMasks = masks });
                if (pruneOrphanNodes)
                {
                    if (!_nodes.GetRef(edge.StartNode).IsMapGate) RemoveNode(edge.StartNode);
                    if (!_nodes.GetRef(edge.EndNode).IsMapGate) RemoveNode(edge.EndNode);
                }
                return true;
            }
        }
        internal IReadOnlyList<EntityId> ConnectedEdges(EntityId nodeId) =>
            _adjacent.TryGetValue(nodeId, out var edges) ? edges : Array.Empty<EntityId>();

        internal bool HasElevatedPedestrianContinuation(EntityId nodeId, EntityId edgeId)
        {
            var connected = ConnectedEdges(nodeId);
            for (int i = 0; i < connected.Count; i++)
                if (connected[i] != edgeId && _edges.TryGet(connected[i], out var edge) && edge.IsElevatedPedestrian)
                    return true;
            return false;
        }

        public void GetConnectedEdges(EntityId nodeId, List<EntityId> results)
        {
            results.Clear();
            if (_adjacent.TryGetValue(nodeId, out var edges))
            {
                results.AddRange(edges);
                results.Sort();
            }
        }
        public void QueryNodesInRadius(Vec2 p, float radius, List<EntityId> results) => _nodeIndex.QueryRadius(p, radius, results);
        // Broad phase: query the width-expanded bounds of ~16 m sections, not the whole-edge AABB.
        // For exact placement use the returned curves. Pre-size the caller's result list for allocation-free queries.
        public void QueryEdgesInBounds(Bounds2D bounds, List<EntityId> results)
        {
            _edgeChunkIndex.QueryBounds(bounds, _hits);
            Collect(results);
        }
        public void QueryEdgesInRadius(Vec2 center, float radius, List<EntityId> results)
        {
            _edgeChunkIndex.QueryRadius(center, radius, _hits);
            Collect(results);
        }
        public void QueryEdgesInObb(in Obb2D box, List<EntityId> results)
        {
            _edgeChunkIndex.QueryObb(box, _hits);
            Collect(results);
        }
        private void Collect(List<EntityId> results)
        {
            results.Clear();
            if (_stamp == int.MaxValue) { Array.Clear(_stamps, 0, _stamps.Length); _stamp = 0; }
            ++_stamp;
            foreach (var chunk in _hits)
            {
                var edge = _chunks.GetRef(chunk);
                if (_stamps[edge.Index] == _stamp) continue;
                _stamps[edge.Index] = _stamp;
                results.Add(edge);
            }
        }
    }
}
