using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum RoadUpgradeIssue { None, Changed, Unsupported, Unchanged, Funds }

    internal enum RoadEditStatus { Ready, Mixed, Unsupported, DifferentSignals, Changed }

    internal readonly struct RoadEditOptionState : IEquatable<RoadEditOptionState>
    {
        internal readonly RoadEditStatus Status;
        internal readonly int Value, Signal;

        internal RoadEditOptionState(RoadEditStatus status, int value = 0, int signal = -1)
        {
            Status = status;
            Value = value;
            Signal = signal;
        }

        public bool Equals(RoadEditOptionState other) => Status == other.Status && Value == other.Value && Signal == other.Signal;
        public override bool Equals(object other) => other is RoadEditOptionState state && Equals(state);
        public override int GetHashCode() => (int)Status ^ (Value << 4) ^ Signal;
    }

    internal readonly struct RoadEditTarget
    {
        internal readonly int Index;
        private readonly int _segment;
        private readonly RoadType _type;
        private readonly RoadConnections _connections, _median, _bridge, _oneWay;

        internal RoadEditTarget(CitySimulation city, int index)
        {
            Index = index;
            int x = index / CitySimulation.GridSize, z = index % CitySimulation.GridSize;
            var tile = city.GetCell(x, z);
            _type = tile.RoadType;
            _bridge = tile.BridgeAxis;
            _oneWay = tile.OneWayExit;
            _segment = city.SegmentAt(x, z);
            _connections = city.Roads.SurfaceConnections(x, z);
            _median = city.Roads.GetAvenueMedian(x, z);
        }

        internal bool IsCurrent(CitySimulation city)
        {
            int x = Index / CitySimulation.GridSize, z = Index % CitySimulation.GridSize;
            var tile = city.GetCell(x, z);
            return tile.Type == CellType.Road && _type == tile.RoadType && _bridge == tile.BridgeAxis &&
                _oneWay == tile.OneWayExit && _segment == city.SegmentAt(x, z) &&
                _connections == city.Roads.SurfaceConnections(x, z) && _median == city.Roads.GetAvenueMedian(x, z);
        }
    }

    internal sealed class RoadEditSelection
    {
        private const int Size = CitySimulation.GridSize;
        private readonly List<RoadEditTarget> _targets = new List<RoadEditTarget>();
        private readonly HashSet<int> _visited = new HashSet<int>();
        private int _last = -1;
        private bool _offRoad;

        internal IReadOnlyList<RoadEditTarget> Targets => _targets;

        internal void Clear()
        {
            _targets.Clear();
            _visited.Clear();
            _last = -1;
            _offRoad = false;
        }

        internal void RefreshTargets(CitySimulation city)
        {
            for (int i = 0; i < _targets.Count; i++) _targets[i] = new RoadEditTarget(city, _targets[i].Index);
        }

        internal void Visit(CitySimulation city, int index)
        {
            if ((uint)index >= Size * Size || city.GetCell(index / Size, index % Size).Type != CellType.Road)
            {
                _offRoad = true;
                return;
            }
            if (index == _last)
            {
                _offRoad = false;
                return;
            }
            if (_offRoad) return;
            if (_last < 0)
            {
                Add(city, index);
                return;
            }

            int dx = index / Size - _last / Size, dz = index % Size - _last % Size;
            if (dx != 0 && dz != 0)
            {
                _offRoad = true;
                return;
            }
            int step = Math.Sign(dx) * Size + Math.Sign(dz);
            RoadConnections direction = step switch
            {
                -Size => RoadConnections.West,
                Size => RoadConnections.East,
                -1 => RoadConnections.South,
                _ => RoadConnections.North
            };
            // Sparse input can skip samples on a fast straight swipe. Check every intervening road.
            while (_last != index)
            {
                int x = _last / Size, z = _last % Size;
                if ((city.Roads.SurfaceConnections(x, z) & direction) == 0 ||
                    city.Roads.GetAvenueMedian(x, z) == direction ||
                    (city.Roads.SurfaceConnections((_last + step) / Size, (_last + step) % Size) &
                        RoadGraph.Opposite(direction)) == 0)
                {
                    _offRoad = true;
                    return;
                }
                Add(city, _last + step);
            }
        }

        private void Add(CitySimulation city, int index)
        {
            _last = index;
            if (_visited.Add(index)) _targets.Add(new RoadEditTarget(city, index));
        }
    }

    public sealed partial class CitySimulation
    {
        internal const int SignalRoadEdit = 0;
        internal int RoadUpgradeVersion { get; private set; }

        internal bool RoadEditTargetsCurrent(IReadOnlyList<RoadEditTarget> targets)
        {
            if (targets.Count == 0) return false;
            for (int i = 0; i < targets.Count; i++)
                if (!targets[i].IsCurrent(this)) return false;
            return true;
        }

        internal RoadUpgradeIssue QuoteRoadUpgrade(IReadOnlyList<RoadEditTarget> targets, RoadType target, out int cost)
        {
            cost = 0;
            if (!RoadEditTargetsCurrent(targets)) return RoadUpgradeIssue.Changed;
            if (target is not (RoadType.Street or RoadType.Boulevard)) return RoadUpgradeIssue.Unsupported;
            bool changes = false;
            var counted = targets.Count > 1 ? new HashSet<int>() : null;
            foreach (RoadEditTarget entry in targets)
            {
                if (counted != null && !counted.Add(entry.Index)) continue;
                int x = entry.Index / GridSize, z = entry.Index % GridSize;
                CityCell cell = _cells[x, z];
                if (cell.RoadType is not (RoadType.Street or RoadType.Boulevard) || cell.IsBridge ||
                    cell.OverpassAxis != RoadConnections.None || cell.AvenueOverpassStep != 0 ||
                    SegmentAt(x, z) != 0 || DiamondAt(x, z) != null || PresetRampAt(x, z) != null)
                    return RoadUpgradeIssue.Unsupported;
                if (cell.RoadType == target) continue;
                changes = true;
                cost += RoadCatalog.UpgradeCost(cell.RoadType, target);
            }

            if (!changes) return RoadUpgradeIssue.Unchanged;
            return IsBankrupt || Money < cost ? RoadUpgradeIssue.Funds : RoadUpgradeIssue.None;
        }

        internal bool TryApplyRoadUpgrade(IReadOnlyList<RoadEditTarget> targets, RoadType target, int expectedCost)
        {
            if (QuoteRoadUpgrade(targets, target, out int cost) != RoadUpgradeIssue.None || cost != expectedCost) return false;
            var changed = new List<(int X, int Z, CityCell Cell)>(targets.Count);
            foreach (RoadEditTarget entry in targets)
            {
                int x = entry.Index / GridSize, z = entry.Index % GridSize;
                ref CityCell cell = ref _cells[x, z];
                if (cell.RoadType == target) continue;
                changed.Add((x, z, cell));
                cell.RoadType = target;
            }
            foreach (var (x, z, previous) in changed)
                TrackCell(x, z, CellType.Road, previous, preserveRoadEdits: true);
            Money -= cost;
            PushUndo(changed, cost);
            _undoSteps[_undoSteps.Count - 1].RoadTypeUpgrade = true;
            RoadUpgradeVersion++;
            foreach (var (x, z, _) in changed) CellChanged?.Invoke(x, z);
            return true;
        }

        internal RoadEditOptionState InspectRoadEdit(IReadOnlyList<RoadEditTarget> targets, int option)
        {
            if (!RoadEditTargetsCurrent(targets)) return new RoadEditOptionState(RoadEditStatus.Changed);
            return InspectCurrentRoadEdit(targets, option);
        }

        internal RoadEditOptionState InspectCurrentRoadEdit(IReadOnlyList<RoadEditTarget> targets, int option)
        {
            int value = 0, signal = -1;
            bool mixed = false;
            for (int i = 0; i < targets.Count; i++)
            {
                int index = targets[i].Index, x = index / GridSize, z = index % GridSize;
                int current;
                if (option == SignalRoadEdit)
                {
                    int anchor = TrafficLightAnchor(x, z);
                    if (anchor < 0) return new RoadEditOptionState(RoadEditStatus.Unsupported);
                    if (signal >= 0 && anchor != signal) mixed = true;
                    signal = anchor;
                    current = GetSignalSplit(anchor);
                }
                else
                {
                    if (!SupportsRoadEditOption(x, z, option)) return new RoadEditOptionState(RoadEditStatus.Unsupported);
                    current = option == RoadEditRules.MarkingMask ? RoadMarkingAt(x, z) : Roads.GetEdit(x, z) & option;
                }
                if (i == 0) value = current;
                else if (current != value) mixed = true;
            }
            return mixed ? new RoadEditOptionState(option == SignalRoadEdit ? RoadEditStatus.DifferentSignals : RoadEditStatus.Mixed) :
                new RoadEditOptionState(RoadEditStatus.Ready, value, signal);
        }

        internal bool TryApplyRoadEdit(IReadOnlyList<RoadEditTarget> targets, int option, int value,
            RoadEditOptionState expected, out RoadEditStatus status)
        {
            var current = InspectRoadEdit(targets, option);
            status = current.Status;
            if (current.Status != RoadEditStatus.Ready) return false;
            if (!current.Equals(expected))
            {
                status = RoadEditStatus.Changed;
                return false;
            }
            if (current.Value == value) return false;
            if (option == SignalRoadEdit)
                return TrySetSignalSplit(targets[0].Index / GridSize, targets[0].Index % GridSize, value);

            bool marking = option == RoadEditRules.MarkingMask;
            if (marking ? (uint)value > RoadEditRules.Dashed : value != 0 && value != option) return false;
            var changes = new Dictionary<int, int>();
            for (int i = 0; i < targets.Count; i++)
            {
                int index = targets[i].Index;
                if (changes.ContainsKey(index)) continue; // Both halves use one marking.
                int x = index / GridSize, z = index % GridSize;
                int flags = (Roads.GetEdit(x, z) & ~option) | value;
                if (!CanSetRoadEdit(x, z, flags)) return false;
                PlanRoadEdit(changes, x, z, flags, marking);
            }
            return ApplyRoadEdits(changes);
        }

        private bool SupportsRoadEditOption(int x, int z, int option)
        {
            if (option == RoadEditRules.MarkingMask) return true;
            if (option == RoadEditRules.Crosswalk) return CanMarkCrosswalk(x, z);
            if (option == RoadEditRules.DisableBusBay) return BusBaySide(x, z, ignoreDisabled: true) != RoadConnections.None;
            for (int heading = 0; heading < 4; heading++)
                if (option == RoadEditRules.LeftBan(heading) || option == RoadEditRules.UTurnBan(heading))
                    return Roads.IsJunction(x, z) && Roads.HasVehicleApproach(x, z, heading);
            return false;
        }
    }
}
