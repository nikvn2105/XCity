using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum SignalPhase : byte
    {
        NorthSouth, NorthSouthYellow, AllRedBeforeEastWest,
        EastWest, EastWestYellow, AllRedBeforeNorthSouth
    }

    internal enum SignalQuote : byte { Install, Remove, NotJunction, InsufficientFunds }

    internal static class TrafficLightRules
    {
        internal const double GreenSeconds = 6d;
        internal const double YellowSeconds = 0.5d;
        internal const double HalfCycle = 7d;
        internal const double Cycle = 2d * HalfCycle;
        internal const float StopProgress = 0.78f;

        internal static SignalPhase PhaseAt(int anchor, double seconds, int split = 0)
        {
            uint hash = unchecked((uint)anchor * 2654435761u);
            double time = (seconds + hash * (Cycle / 4294967296d)) % Cycle;
            double northGreen = split == 1 ? 7.8d : split == 2 ? 4.2d : GreenSeconds;
            double boundary = northGreen + 1d;
            bool eastWest = time >= boundary;
            if (eastWest) time -= boundary;
            double green = eastWest ? GreenSeconds * 2d - northGreen : northGreen;
            if (time < green) return eastWest ? SignalPhase.EastWest : SignalPhase.NorthSouth;
            if (time < green + YellowSeconds) return eastWest ? SignalPhase.EastWestYellow : SignalPhase.NorthSouthYellow;
            return eastWest ? SignalPhase.AllRedBeforeNorthSouth : SignalPhase.AllRedBeforeEastWest;
        }

        internal static bool CanDrive(SignalPhase phase, int approach, bool rightTurn, bool clear)
        {
            bool eastWest = approach < 2;
            if (!clear) return false;
            if (eastWest ? phase == SignalPhase.EastWest : phase == SignalPhase.NorthSouth) return true;
            // The all-red clears the junction. Yellow on the approach never grants entry.
            return rightTurn && (eastWest ? phase == SignalPhase.NorthSouth || phase == SignalPhase.NorthSouthYellow :
                phase == SignalPhase.EastWest || phase == SignalPhase.EastWestYellow);
        }

        internal static bool CanWalk(SignalPhase phase, int heading) =>
            heading < 2 ? phase == SignalPhase.NorthSouth : phase == SignalPhase.EastWest;

        internal static bool IsRightTurn(int heading, int exit) =>
            exit == (heading switch { 0 => 3, 1 => 2, 2 => 0, _ => 1 });

        // Capacity is represented in quarters to keep the base load ratios byte-for-byte identical.
        internal static byte CapacityUnits(int capacity, bool signaled) => (byte)(capacity * (signaled ? 5 : 4));
        internal static int WaitDecitiles(int x, int z) => 1 + ((x ^ z) & 1);
        internal static int SignalPreference(int split) => split == 1 ? 1 : split == 2 ? -1 : 0;

        internal static int WaitForApproach(int average, int preference, int heading)
        {
            if ((uint)heading >= 4) return average;
            return Math.Max(0, average + (heading < 2 ? preference : -preference));
        }
    }

    public sealed partial class CitySimulation
    {
        internal const int TrafficLightCost = 120;
        private readonly HashSet<int> _lightTiles = new HashSet<int>();
        private readonly Dictionary<int, int> _lightAnchors = new Dictionary<int, int>();
        private List<int> _droppedLights;
        private int _lightRoadVersion = -1, _lightRevision;
        private bool _lightsDirty = true;

        internal double SignalClock { get; set; }
        internal int TrafficLightVersion { get { RefreshLightAnchors(); return _lightRevision; } }
        internal Dictionary<int, int>.Enumerator ActiveLights()
        {
            RefreshLightAnchors();
            return _lightAnchors.GetEnumerator();
        }

        internal int TrafficLightAnchor(int x, int z)
        {
            if (_lightTiles.Count == 0 || !IsInBounds(x, z)) return -1;
            RefreshLightAnchors();
            return _lightAnchors.TryGetValue(CellIndex(x, z), out int anchor) ? anchor : -1;
        }

        internal SignalQuote QuoteTrafficLight(int x, int z)
        {
            if (!IsInBounds(x, z)) return SignalQuote.NotJunction;
            Span<int> junction = stackalloc int[4];
            int count = FindLightJunction(x, z, junction);
            if (IsBankrupt) return SignalQuote.InsufficientFunds;
            if (_lightTiles.Contains(CellIndex(x, z))) return SignalQuote.Remove;
            for (int i = 0; i < count; i++)
                if (_lightTiles.Contains(junction[i])) return SignalQuote.Remove;
            if (count == 0) return SignalQuote.NotJunction;
            return Money < TrafficLightCost ? SignalQuote.InsufficientFunds : SignalQuote.Install;
        }

        internal bool TryToggleTrafficLight(int x, int z)
        {
            SignalQuote quote = QuoteTrafficLight(x, z);
            if (IsBankrupt || quote == SignalQuote.NotJunction || quote == SignalQuote.InsufficientFunds) return false;
            Span<int> junction = stackalloc int[4];
            int count = FindLightJunction(x, z, junction);
            if (count == 0) { junction[0] = CellIndex(x, z); count = 1; }

            bool installed = quote == SignalQuote.Install;
            if (!installed)
            {
                int anchor = TrafficLightAnchor(x, z);
                if (anchor >= 0) SetSignalSplit(anchor, 0);
            }
            var changed = new List<int>(count);
            for (int i = 0; i < count; i++)
                if (installed ? _lightTiles.Add(junction[i]) : _lightTiles.Remove(junction[i]))
                    changed.Add(junction[i]);
            int spent = installed ? TrafficLightCost : 0;
            Money -= spent;
            PushUndo(new List<(int, int, CityCell)>(0), spent, lights: changed, installedLights: installed);
            OnSignalTopologyChanged();
            return true;
        }

        private void TrackSignalRoad(int x, int z, CellType type)
        {
            if (type == CellType.Road || _lightTiles.Count == 0) return;
            int key = CellIndex(x, z);
            if (!_lightTiles.Remove(key)) return;
            // Drop a ratio owned by a removed anchor. Undo restores it with the road.
            SetSignalSplit(key, 0);
            (_droppedLights ??= new List<int>()).Add(key);
            _lightsDirty = true;
        }

        private List<int> TakeDroppedLights()
        {
            var removed = _droppedLights;
            _droppedLights = null;
            return removed;
        }

        private void UndoTrafficLights(UndoStep step)
        {
            if (step.Lights == null && step.DroppedLights == null) return;
            if (step.Lights != null)
                foreach (int key in step.Lights)
                {
                    if (step.InstalledLights) _lightTiles.Remove(key);
                    else _lightTiles.Add(key);
                }
            if (step.DroppedLights != null)
                foreach (int key in step.DroppedLights) _lightTiles.Add(key);
            OnSignalTopologyChanged();
        }

        private void OnSignalTopologyChanged()
        {
            _lightsDirty = true;
            InvalidateTraffic();
        }

        private void RefreshLightAnchors()
        {
            if (!_lightsDirty && _lightRoadVersion == Roads.TopologyVersion) return;
            _lightsDirty = false;
            _lightRoadVersion = Roads.TopologyVersion;
            if (_lightTiles.Count == 0 && _lightAnchors.Count == 0) return;
            _lightRevision++;
            _lightAnchors.Clear();
            Span<int> junction = stackalloc int[4];
            foreach (int key in _lightTiles)
            {
                if (_lightAnchors.ContainsKey(key)) continue;
                int count = FindLightJunction(key / GridSize, key % GridSize, junction);
                int anchor = key;
                for (int i = 0; i < count; i++) anchor = Math.Min(anchor, junction[i]);
                for (int i = 0; i < count; i++) _lightAnchors[junction[i]] = anchor;
            }
        }

        private int FindLightJunction(int x, int z, Span<int> result)
        {
            if (_cells[x, z].Type != CellType.Road || _cells[x, z].IsBridge) return 0;
            RoadConnections median = Roads.GetAvenueMedian(x, z);
            RoadConnections links = Roads.SurfaceConnections(x, z);
            result[0] = CellIndex(x, z);
            if (RoadCatalog.IsPaired(_cells[x, z].RoadType) && TryWideSignalSquare(x, z, result)) return 4;
            if (median == RoadConnections.None)
            {
                int degree = 0;
                for (int d = 0; d < 4; d++) if (((int)links & (1 << d)) != 0) degree++;
                return degree >= 3 ? 1 : 0;
            }

            var (dx, dz) = SignalOffset(median);
            int tx = x + dx, tz = z + dz;
            if (!Roads.IsDefaultAvenueCrossing(x, z)) return 0;
            var outside = SignalDirection(-dx, -dz);
            RoadConnections twinLinks = Roads.GetConnections(tx, tz);
            if ((links & outside) == 0 && (twinLinks & median) == 0) return 0;
            result[1] = CellIndex(tx, tz);

            return 2;
        }

        private bool TryWideSignalSquare(int x, int z, Span<int> result)
        {
            // A real two-row crossing has at least three paired approaches surrounding its 2x2 center.
            // This also handles the four center cells inferring different median axes.
            for (int bx = x - 1; bx <= x; bx++)
            for (int bz = z - 1; bz <= z; bz++)
            {
                if (!WideTile(bx, bz) || !WideTile(bx + 1, bz) || !WideTile(bx, bz + 1) || !WideTile(bx + 1, bz + 1))
                    continue;
                int arms = 0;
                if (WideTile(bx - 1, bz) && WideTile(bx - 1, bz + 1)) arms++;
                if (WideTile(bx + 2, bz) && WideTile(bx + 2, bz + 1)) arms++;
                if (WideTile(bx, bz - 1) && WideTile(bx + 1, bz - 1)) arms++;
                if (WideTile(bx, bz + 2) && WideTile(bx + 1, bz + 2)) arms++;
                if (arms < 3 || !(Roads.IsDefaultAvenueCrossing(bx, bz) || Roads.IsDefaultAvenueCrossing(bx + 1, bz) ||
                    Roads.IsDefaultAvenueCrossing(bx, bz + 1) || Roads.IsDefaultAvenueCrossing(bx + 1, bz + 1))) continue;
                result[0] = CellIndex(bx, bz);
                result[1] = CellIndex(bx, bz + 1);
                result[2] = CellIndex(bx + 1, bz);
                result[3] = CellIndex(bx + 1, bz + 1);
                return true;
            }
            return false;

            bool WideTile(int ax, int az) => IsInBounds(ax, az) && _cells[ax, az].Type == CellType.Road &&
                RoadCatalog.IsPaired(_cells[ax, az].RoadType) && !_cells[ax, az].IsBridge && SegmentAt(ax, az) == 0;
        }

        private static (int X, int Z) SignalOffset(RoadConnections direction) => direction switch
        {
            RoadConnections.West => (-1, 0), RoadConnections.East => (1, 0),
            RoadConnections.South => (0, -1), _ => (0, 1)
        };

        private static RoadConnections SignalDirection(int dx, int dz) => RoadCatalog.Direction(dx, dz);

        private void WriteTrafficLights(CitySnapshot snapshot)
        {
            if (_lightTiles.Count == 0) return;
            snapshot.trafficLights = new int[_lightTiles.Count];
            _lightTiles.CopyTo(snapshot.trafficLights);
            Array.Sort(snapshot.trafficLights);
        }

        private bool RestoreTrafficLights(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion <= 20 || snapshot.trafficLights == null) return true;
            int previous = -1;
            foreach (int key in snapshot.trafficLights)
            {
                if (key <= previous || key >= GridSize * GridSize) return false;
                previous = key;
                if (_cells[key / GridSize, key % GridSize].Type == CellType.Road) _lightTiles.Add(key);
            }
            return true;
        }
    }
}
