using System;
using System.Collections.Generic;

namespace XCity.V2
{
    internal struct RailBlockSignal
    {
        public EntityId EdgeId { get; internal set; }
        public bool Forward { get; internal set; }
        public bool IsOccupied { get; internal set; }
    }

    public sealed partial class RailNetworkV2
    {
        private readonly HashSet<EntityId> _signalBoundaries = new HashSet<EntityId>();
        private readonly Dictionary<EntityId, (EntityId First, EntityId Second, int Count)> _blockJunctions =
            new Dictionary<EntityId, (EntityId, EntityId, int)>();
        private readonly Dictionary<EntityId, int> _edgeBlocks = new Dictionary<EntityId, int>();
        private readonly List<bool> _occupiedBlocks = new List<bool>();
        private readonly List<RailBlockSignal> _blockSignals = new List<RailBlockSignal>();
        private int _blockNetworkVersion = -1;
        private bool _blockTopologyDirty, _blockOccupancyDirty;

        internal int BlockSignalLayoutVersion { get; private set; }
        internal IReadOnlyList<RailBlockSignal> BlockSignals
        {
            get
            {
                if (_blockNetworkVersion != Version || _blockTopologyDirty) BuildBlocks();
                if (_blockOccupancyDirty) UpdateBlockOccupancy();
                return _blockSignals;
            }
        }

        internal void SetPlatformSignalBoundary(EntityId node, bool enabled)
        {
            if (enabled ? _nodes.IsAlive(node) && _signalBoundaries.Add(node) : _signalBoundaries.Remove(node))
                _blockTopologyDirty = true;
        }

        private void BuildBlocks()
        {
            _blockNetworkVersion = Version;
            BlockSignalLayoutVersion++;
            _blockTopologyDirty = false;
            _blockOccupancyDirty = true;
            _blockJunctions.Clear();
            _edgeBlocks.Clear();
            _occupiedBlocks.Clear();
            _blockSignals.Clear();
            foreach (var id in _edgeIds)
            {
                var edge = _edges.GetRef(id);
                if (edge.IsUnderground) continue;
                CountBlockLink(edge.Start, id);
                CountBlockLink(edge.End, id);
            }
            foreach (var id in _edgeIds)
            {
                if (_edgeBlocks.ContainsKey(id)) continue;
                var edge = _edges.GetRef(id);
                if (edge.IsUnderground) continue;
                int block = _occupiedBlocks.Count;
                _occupiedBlocks.Add(false);
                _edgeBlocks.Add(id, block);
                FollowBlock(edge, edge.Start, block);
                FollowBlock(edge, edge.End, block);
            }
        }

        private void CountBlockLink(EntityId node, EntityId edge)
        {
            _blockJunctions.TryGetValue(node, out var links);
            if (links.Count == 0) links.First = edge;
            else if (links.Count == 1) links.Second = edge;
            links.Count++;
            _blockJunctions[node] = links;
        }

        private void FollowBlock(RailEdge edge, EntityId node, int block)
        {
            while (true)
            {
                var links = _blockJunctions[node];
                if (links.Count != 2 || _signalBoundaries.Contains(node))
                {
                    _blockSignals.Add(new RailBlockSignal { EdgeId = edge.Id, Forward = edge.Start == node });
                    return;
                }
                var next = links.First == edge.Id ? links.Second : links.First;
                if (_edgeBlocks.ContainsKey(next)) return; // Closed loop.
                _edgeBlocks.Add(next, block);
                edge = _edges.GetRef(next);
                node = edge.Start == node ? edge.End : edge.Start;
            }
        }

        private void UpdateBlockOccupancy()
        {
            _blockOccupancyDirty = false;
            for (int i = 0; i < _occupiedBlocks.Count; i++) _occupiedBlocks[i] = false;
            foreach (var id in _trainIds)
            {
                var train = _trains.GetRef(id);
                if (train.WaitingForEntry) continue;
                float tail = train.Distance - train.TailOffsetFromFront;
                float nose = train.Distance + train.FrontHalfLength;
                int first = Array.BinarySearch(train.Stations, tail);
                first = first < 0 ? Math.Max(0, ~first - 1) : first;
                for (int i = first; i < train.Route.Length && train.Stations[i] < nose; i++)
                    if (_edgeBlocks.TryGetValue(train.Route[i].Id, out int block)) _occupiedBlocks[block] = true;
            }
            for (int i = 0; i < _blockSignals.Count; i++)
            {
                var signal = _blockSignals[i];
                signal.IsOccupied = _occupiedBlocks[_edgeBlocks[signal.EdgeId]];
                _blockSignals[i] = signal;
            }
        }
    }
}
