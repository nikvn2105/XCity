using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal struct SavedRoadEdit
    {
        public int index, flags;

        internal SavedRoadEdit(int index, int flags)
        {
            this.index = index;
            this.flags = flags;
        }
    }

    internal static class RoadEditRules
    {
        internal const int Solid = 1, Dashed = 2, MarkingMask = 3, Crosswalk = 4;
        internal const int TurnMask = 0xff << 3;
        internal const int DisableBusBay = 1 << 11;
        internal const int CrosswalkDelay = 1;
        internal const float CrosswalkSpeed = 0.75f;

        internal static int LeftBan(int heading) => 1 << (3 + heading);
        internal static int UTurnBan(int heading) => 1 << (7 + heading);

        internal const int ViaMedian = 4;
        internal const int NoHeading = 5;

        internal static RoadConnections Filter(RoadConnections exits, int flags, int heading, bool compoundTurn)
        {
            int left = heading switch { 0 => 2, 1 => 3, 2 => 1, _ => 0 };
            if (!compoundTurn && (flags & LeftBan(heading)) != 0) exits &= ~(RoadConnections)(1 << left);
            if ((flags & UTurnBan(heading)) != 0) exits &= ~(RoadConnections)(1 << (heading ^ 1));
            return exits;
        }
    }

    public sealed partial class CitySimulation
    {
        private readonly Dictionary<int, int> _signalSplits = new Dictionary<int, int>();
        private List<SavedRoadEdit> _droppedRoadEdits, _droppedSignalSplits;
        internal event Action<int, int> RoadEditChanged;

        internal bool CanMarkCrosswalk(int x, int z) =>
            !_cells[x, z].IsBridge && SegmentAt(x, z) == 0 && Roads.IsStraight(x, z);

        internal bool HasCrosswalk(int x, int z) =>
            (Roads.GetEdit(x, z) & RoadEditRules.Crosswalk) != 0 && CanMarkCrosswalk(x, z);

        internal int RoadMarkingAt(int x, int z)
        {
            var median = Roads.GetAvenueMedian(x, z);
            return median == RoadConnections.None ? Roads.GetEdit(x, z) & RoadEditRules.MarkingMask :
                Roads.AvenueMarking(x, z, median);
        }

        internal bool TrySetRoadMarking(int x, int z, int marking)
        {
            if ((uint)marking > RoadEditRules.Dashed || !IsInBounds(x, z) || _cells[x, z].Type != CellType.Road ||
                RoadMarkingAt(x, z) == marking) return false;
            int flags = (Roads.GetEdit(x, z) & ~RoadEditRules.MarkingMask) | marking;
            return TrySetRoadEdit(x, z, flags, chooseMarking: true);
        }

        internal bool TrySetRoadEdit(int x, int z, int flags, bool chooseMarking = false)
        {
            if (!IsInBounds(x, z) || !ValidRoadEdit(x, z, flags)) return false;
            int old = Roads.GetEdit(x, z);
            int added = flags & ~old;
            if ((added & RoadEditRules.DisableBusBay) != 0 && BusBaySide(x, z, ignoreDisabled: true) == RoadConnections.None)
                return false;
            if ((added & RoadEditRules.Crosswalk) != 0 && !CanMarkCrosswalk(x, z)) return false;
            if ((added & RoadEditRules.TurnMask) != 0)
            {
                if (!Roads.IsJunction(x, z)) return false;
                for (int heading = 0; heading < 4; heading++)
                    if ((added & (RoadEditRules.LeftBan(heading) | RoadEditRules.UTurnBan(heading))) != 0 &&
                        !Roads.HasVehicleApproach(x, z, heading)) return false;
            }
            if (old == flags && !chooseMarking) return false;
            _droppedRoadEdits = new List<SavedRoadEdit>();
            if (old != flags)
            {
                _droppedRoadEdits.Add(new SavedRoadEdit(CellIndex(x, z), old));
                SetRoadEdit(x, z, flags);
            }

            if (chooseMarking || ((old ^ flags) & RoadEditRules.MarkingMask) != 0)
            {
                var median = Roads.GetAvenueMedian(x, z);
                if (median != RoadConnections.None)
                {
                    var (dx, dz) = SignalOffset(median);
                    int twinFlags = Roads.GetEdit(x + dx, z + dz);
                    if ((twinFlags & RoadEditRules.MarkingMask) != 0)
                    {
                        _droppedRoadEdits.Add(new SavedRoadEdit(CellIndex(x + dx, z + dz), twinFlags));
                        SetRoadEdit(x + dx, z + dz, twinFlags & ~RoadEditRules.MarkingMask);
                    }
                }
            }
            PushUndo(new List<(int, int, CityCell)>(0), 0);
            return true;
        }

        private bool ValidRoadEdit(int x, int z, int flags) =>
            _cells[x, z].Type == CellType.Road &&
            (flags & ~(RoadEditRules.MarkingMask | RoadEditRules.Crosswalk | RoadEditRules.TurnMask | RoadEditRules.DisableBusBay)) == 0 &&
            (flags & RoadEditRules.MarkingMask) != RoadEditRules.MarkingMask;

        private void SetRoadEdit(int x, int z, int flags)
        {
            RoadConnections median = Roads.GetAvenueMedian(x, z);
            int old = Roads.GetEdit(x, z);
            Roads.SetEdit(x, z, flags);
            _busPathsDirty = true;
            InvalidateTraffic();
            RoadEditChanged?.Invoke(x, z);
            if (median != RoadConnections.None && ((old ^ flags) & RoadEditRules.MarkingMask) != 0)
            {
                var (dx, dz) = SignalOffset(median);
                RoadEditChanged?.Invoke(x + dx, z + dz);
            }
        }

        private void DropRoadEdit(int index)
        {
            int x = index / GridSize, z = index % GridSize;
            int old = Roads.GetEdit(x, z);
            if (old == 0) return;
            (_droppedRoadEdits ??= new List<SavedRoadEdit>()).Add(new SavedRoadEdit(index, old));
            SetRoadEdit(x, z, 0);
        }

        private void ClearEditsOnNewRibbon(List<int> roadCells)
        {
            foreach (int index in roadCells) DropRoadEdit(index);
            var changes = TakeChanges(ref _droppedRoadEdits);
            if (changes == null) return;
            var step = _undoSteps[_undoSteps.Count - 1];
            if (step.RoadEdits == null) step.RoadEdits = changes;
            else step.RoadEdits.AddRange(changes);
        }

        internal int GetSignalSplit(int anchor) => _signalSplits.TryGetValue(anchor, out int split) ? split : 0;
        internal SignalPhase GetSignalPhase(int anchor) => TrafficLightRules.PhaseAt(anchor, SignalClock, GetSignalSplit(anchor));

        internal bool TrySetSignalSplit(int x, int z, int split)
        {
            int anchor = TrafficLightAnchor(x, z);
            if (anchor < 0 || split < 0 || split > 2 || GetSignalSplit(anchor) == split) return false;
            SetSignalSplit(anchor, split);
            PushUndo(new List<(int, int, CityCell)>(0), 0);
            return true;
        }

        private void SetSignalSplit(int anchor, int split)
        {
            int old = GetSignalSplit(anchor);
            if (old == split) return;
            (_droppedSignalSplits ??= new List<SavedRoadEdit>()).Add(new SavedRoadEdit(anchor, old));
            if (split == 0) _signalSplits.Remove(anchor);
            else _signalSplits[anchor] = split;
        }

        private static List<SavedRoadEdit> TakeChanges(ref List<SavedRoadEdit> changes)
        {
            var previous = changes;
            changes = null;
            return previous;
        }

        private void UndoRoadEdits(UndoStep step)
        {
            _droppedRoadEdits = null;
            if (step.RoadEdits != null)
                for (int i = step.RoadEdits.Count - 1; i >= 0; i--)
                {
                    var edit = step.RoadEdits[i];
                    SetRoadEdit(edit.index / GridSize, edit.index % GridSize, edit.flags);
                }
            if (step.SignalSplits != null)
                for (int i = step.SignalSplits.Count - 1; i >= 0; i--)
                {
                    var edit = step.SignalSplits[i];
                    SetSignalSplit(edit.index, edit.flags);
                }
            _droppedSignalSplits = null;
        }

        private void WriteRoadEdits(CitySnapshot snapshot)
        {
            snapshot.roadEdits = WriteEdits(Roads.Edits);
            snapshot.signalSplits = WriteEdits(_signalSplits);
        }

        private static SavedRoadEdit[] WriteEdits(IEnumerable<KeyValuePair<int, int>> entries)
        {
            var list = new List<SavedRoadEdit>();
            foreach (var pair in entries) list.Add(new SavedRoadEdit(pair.Key, pair.Value));
            if (list.Count == 0) return null;
            list.Sort((a, b) => a.index.CompareTo(b.index));
            return list.ToArray();
        }

        private bool RestoreRoadEdits(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < 22) return true;
            if (snapshot.roadEdits != null)
            {
                int previous = -1;
                foreach (var entry in snapshot.roadEdits)
                {
                    if (entry.index <= previous || entry.index >= GridSize * GridSize) return false;
                    previous = entry.index;
                    int x = entry.index / GridSize, z = entry.index % GridSize;
                    int flags = snapshot.schemaVersion < 25 ? entry.flags & ~RoadEditRules.DisableBusBay : entry.flags;
                    if (ValidRoadEdit(x, z, flags)) Roads.SetEdit(x, z, flags);
                }
            }
            if (snapshot.signalSplits != null)
            {
                int previous = -1;
                foreach (var entry in snapshot.signalSplits)
                {
                    if (entry.index <= previous || entry.index >= GridSize * GridSize || entry.flags < 1 || entry.flags > 2)
                        return false;
                    previous = entry.index;
                    if (TrafficLightAnchor(entry.index / GridSize, entry.index % GridSize) == entry.index)
                        _signalSplits.Add(entry.index, entry.flags);
                }
            }
            return true;
        }
    }
}
