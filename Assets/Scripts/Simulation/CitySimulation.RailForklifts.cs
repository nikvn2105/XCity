using System;
using System.Collections.Generic;

namespace XCity
{
    internal readonly struct RailYardSlot : IEquatable<RailYardSlot>
    {
        internal readonly int Cell, Layer;
        internal RailYardSlot(int cell, int layer) { Cell = cell; Layer = layer; }
        public bool Equals(RailYardSlot other) => Cell == other.Cell && Layer == other.Layer;
    }

    internal readonly struct RailForkliftJob
    {
        internal readonly RailShipment Shipment;
        internal readonly RailYardSlot Slot;
        internal readonly int Station;
        internal readonly bool Loading;
        internal readonly byte Consist;

        internal RailForkliftJob(RailShipment item, RailYardSlot slot, int station, bool loading, byte consist)
        {
            Shipment = item;
            Slot = slot;
            Station = station;
            Loading = loading;
            Consist = consist;
        }
    }

    public sealed partial class CitySimulation
    {
        private const int RailForkliftSchemaVersion = FreeRampSchemaVersion + 1;

        internal event Action<int> RailYardChanged, RailYardLayoutChanged;
        internal Dictionary<int, SortedSet<int>>.KeyCollection RailYardStations => _railYards.Keys;
        internal SortedSet<int> RailYardAnchors(int station) => _railYards[station];
        internal static RailYardSlot RailYardSlotAt(int anchor, int ordinal) =>
            new RailYardSlot(anchor + ordinal / 4 * GridSize + ordinal / 2 % 2, ordinal % 2);

        internal int FirstRailYard(int station) => _railYards.TryGetValue(station, out var yards) ? yards.Min : -1;

        internal bool TryRailYardSlot(int station, int ordinal, out RailYardSlot slot)
        {
            slot = default;
            if (ordinal < 0 || !_railYards.TryGetValue(station, out var yards)) return false;
            foreach (int anchor in yards)
            {
                if (ordinal < RailYardCapacity)
                {
                    slot = RailYardSlotAt(anchor, ordinal);
                    return true;
                }
                ordinal -= RailYardCapacity;
            }
            return false;
        }

        internal bool RailYardOwnsSlot(int station, RailYardSlot slot)
        {
            var tile = _cells[slot.Cell / GridSize, slot.Cell % GridSize];
            return tile.Type == CellType.RailYard && tile.RailStationOwner == station + 1;
        }

        internal bool TryPlanRailForklift(RailRoute route, int stop, int direction, int capacity,
            out RailForkliftJob job, byte consist = 0)
        {
            job = default;
            if ((consist == 0 ? !route.Active : consist != 1 || !route.SecondActive) || direction is not (1 or -1) || !UsesManagedRailFreight(route)) return false;
            int station = route.Stations[stop];
            int stock = RailYardUsed(station, includeReservations: false);
            bool canLoad = RailTrainLoad(route.Id, consist) < capacity;
            RailShipment load = null;
            foreach (var item in _railShipments)
            {
                if (item.route != route.Id) continue;
                if (item.phase == RailShipmentPhase.OnTrain && item.consist == consist && item.destination == station)
                {
                    if (!TryRailYardSlot(station, stock, out var unloadSlot)) return false;
                    job = new RailForkliftJob(item, unloadSlot, station, loading: false, consist);
                    return true;
                }
                if (load == null && canLoad && item.phase == RailShipmentPhase.Waiting && item.origin == station &&
                    RailYardRoom(item.destination) && IsAhead(route, stop, direction, item.destination)) load = item;
            }
            if (load == null || !TryRailYardSlot(station, stock - 1, out var loadSlot)) return false;
            job = new RailForkliftJob(load, loadSlot, station, loading: true, consist);
            return true;
        }

        private static bool IsAhead(RailRoute route, int stop, int direction, int station)
        {
            for (int i = stop + direction; i >= 0 && i < route.Stations.Count; i += direction)
                if (route.Stations[i] == station) return true;
            return false;
        }

        internal bool TryPlaceRailForklift(RailForkliftJob job)
        {
            var item = job.Shipment;
            if (item == null || !RailYardOwnsSlot(job.Station, job.Slot) || !_railShipments.Contains(item)) return false;
            if (job.Loading)
            {
                if (item.phase != RailShipmentPhase.Waiting || item.origin != job.Station ||
                    !RailYardRoom(item.destination)) return false;
                item.phase = RailShipmentPhase.OnTrain;
                item.consist = job.Consist;
            }
            else
            {
                if (item.phase != RailShipmentPhase.OnTrain || item.consist != job.Consist || item.destination != job.Station) return false;
                item.phase = RailShipmentPhase.AtDestination;
                item.consist = 0;
            }
            NotifyRailYards(job.Station);
            return true;
        }

        // Only travel on this station's platforms and connected yard tiles.
        internal bool FindRailForkliftPath(int station, int start, int end, List<int> path,
            Dictionary<int, int> previous, Queue<int> frontier)
        {
            path.Clear();
            previous.Clear();
            frontier.Clear();
            previous.Add(start, -1);
            frontier.Enqueue(start);
            while (frontier.Count != 0)
            {
                int current = frontier.Dequeue();
                if (current == end)
                {
                    for (; current != -1; current = previous[current]) path.Add(current);
                    path.Reverse();
                    return true;
                }
                int x = current / GridSize, z = current % GridSize;
                for (int d = 0; d < 4; d++)
                {
                    var (dx, dz) = RoadGraph.Offset((RoadConnections)(1 << d));
                    int tx = x + dx, tz = z + dz;
                    if (!IsInBounds(tx, tz)) continue;
                    int next = CellIndex(tx, tz);
                    var tile = _cells[tx, tz];
                    if (!(tile.Type == CellType.RailYard && tile.RailStationOwner == station + 1) &&
                        ResolveRailStation(next) != station) continue;
                    if (previous.TryAdd(next, current)) frontier.Enqueue(next);
                }
            }
            return false;
        }
    }
}
