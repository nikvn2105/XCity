using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum RailShipmentPhase : byte { TruckToOrigin, Waiting, OnTrain, AtDestination, TruckToShop }

    [Serializable]
    internal sealed class RailShipment
    {
        public int route, factory, shop, origin, destination, firstRoad, lastRoad;
        public RailShipmentPhase phase;
        public bool portOrigin, portPickedUp;

        internal RailShipment Copy() => (RailShipment)MemberwiseClone();
    }

    public sealed partial class CitySimulation
    {
        private const int RailLogisticsSchemaVersion = 44;
        private const int RailYardDemolitionOffset = 2 * GridSize * GridSize;
        private const int MaxRailShipments = 256;
        internal const int RailYardCost = 850;
        internal const int RailYardCapacity = 8;

        private readonly Dictionary<int, SortedSet<int>> _railYards = new Dictionary<int, SortedSet<int>>();
        private readonly List<RailShipment> _railShipments = new List<RailShipment>();
        internal IReadOnlyList<RailShipment> RailShipments => _railShipments;

        internal bool IsFreightRailStation(int id) => IsRailStation(id) &&
            _cells[id / GridSize, id % GridSize].RailStationLayout == 2;

        internal bool HasRailYards(int station) => _railYards.TryGetValue(station, out var yards) && yards.Count > 0;

        internal void RailYardOwners(int x, int z, List<int> owners)
        {
            owners.Clear();
            if (!IsInBounds(x, z) || !IsInBounds(x + 1, z + 1)) return;
            float elevation = WorldTerrain.SurfaceY(x, z);
            for (int dx = 0; dx < 2; dx++)
            for (int dz = 0; dz < 2; dz++)
            {
                int tx = x + dx, tz = z + dz;
                if (_cells[tx, tz].Type != CellType.Empty || !WorldTerrain.IsLand(tx, tz) ||
                    WorldTerrain.IsSlope(tx, tz) || WorldTerrain.SurfaceY(tx, tz) != elevation) return;
            }
            for (int i = 0; i < 2; i++)
            {
                Add(x - 1, z + i); Add(x + 2, z + i);
                Add(x + i, z - 1); Add(x + i, z + 2);
            }
            owners.Sort();

            void Add(int tx, int tz)
            {
                if (!IsInBounds(tx, tz)) return;
                CityCell tile = _cells[tx, tz];
                int station = tile.Type == CellType.RailYard ? tile.RailStationOwner - 1 : ResolveRailStation(CellIndex(tx, tz));
                if (IsFreightRailStation(station) && !owners.Contains(station)) owners.Add(station);
            }
        }

        internal bool TryBuildRailYard(int x, int z, int station)
        {
            if (IsBankrupt || Money < RailYardCost) return false;
            var owners = new List<int>();
            RailYardOwners(x, z, owners);
            if (!owners.Contains(station)) return false;

            int anchor = CellIndex(x, z);
            var changes = new List<(int X, int Z, CityCell Cell)>(4);
            for (int dx = 0; dx < 2; dx++)
            for (int dz = 0; dz < 2; dz++)
                SetRailStationCell(x + dx, z + dz, new CityCell
                {
                    Type = CellType.RailYard,
                    RailStationOwner = station + 1,
                    RailYardAnchor = anchor + 1
                }, changes);
            Money -= RailYardCost;
            PushUndo(changes, RailYardCost);
            NotifyRailYards(station);
            return true;
        }

        private void TrackRailYard(int index, CityCell previous, CityCell current)
        {
            if (previous.Type == CellType.RailYard && previous.RailYardAnchor == index + 1 &&
                _railYards.TryGetValue(previous.RailStationOwner - 1, out var old))
            {
                old.Remove(index);
                if (old.Count == 0) _railYards.Remove(previous.RailStationOwner - 1);
            }
            if (current.Type == CellType.RailYard && current.RailYardAnchor == index + 1)
            {
                int station = current.RailStationOwner - 1;
                if (!_railYards.TryGetValue(station, out var yards))
                    _railYards.Add(station, yards = new SortedSet<int>());
                yards.Add(index);
            }
        }

        private bool CanRemoveRailYard(int station, int anchor) =>
            _railYards.TryGetValue(station, out var yards) &&
            RailYardUsed(station, includeReservations: true) <= (yards.Count - 1) * RailYardCapacity &&
            YardsConnected(station, yards, anchor);

        private bool RemoveRailYard(int anchor, int cost, List<(int X, int Z, CityCell Cell)> changes)
        {
            int x = anchor / GridSize, z = anchor % GridSize;
            int station = _cells[x, z].RailStationOwner - 1;
            if (!CanRemoveRailYard(station, anchor)) return false;
            for (int dx = 0; dx < 2; dx++)
            for (int dz = 0; dz < 2; dz++)
            {
                SetRailStationCell(x + dx, z + dz, default, changes);
                CellChanged?.Invoke(x + dx, z + dz);
            }
            Money -= cost;
            NotifyRailYards(station);
            return true;
        }

        private bool YardsConnected(int station, SortedSet<int> yards, int removed = -1)
        {
            int x = station / GridSize, z = station % GridSize;
            var facing = _cells[x, z].RailStationFacing;
            var connected = new HashSet<int>();
            var queue = new Queue<int>();
            for (int i = 0; i < 6; i++)
            {
                var tile = RailStationTile(x, z, facing, i);
                CheckNeighbors(tile.X, tile.Z);
            }
            while (queue.Count > 0)
            {
                int next = queue.Dequeue();
                for (int dx = 0; dx < 2; dx++)
                for (int dz = 0; dz < 2; dz++)
                    CheckNeighbors(next / GridSize + dx, next % GridSize + dz);
            }
            return connected.Count == yards.Count - (removed >= 0 ? 1 : 0);

            void CheckNeighbors(int tx, int tz)
            {
                for (int d = 0; d < 4; d++)
                {
                    var (dx, dz) = RoadGraph.Offset((RoadConnections)(1 << d));
                    if (!IsInBounds(tx + dx, tz + dz)) continue;
                    CityCell tile = _cells[tx + dx, tz + dz];
                    int anchor = tile.RailYardAnchor - 1;
                    if (tile.Type == CellType.RailYard && tile.RailStationOwner == station + 1 &&
                        anchor != removed && connected.Add(anchor)) queue.Enqueue(anchor);
                }
            }
        }

        private int RailYardRoad(int station)
        {
            if (!_railYards.TryGetValue(station, out var yards)) return -1;
            foreach (int anchor in yards)
            for (int dx = 0; dx < 2; dx++)
            for (int dz = 0; dz < 2; dz++)
            {
                int x = anchor / GridSize + dx, z = anchor % GridSize + dz;
                for (int d = 0; d < 4; d++)
                    if (((int)Roads.GetAccess(x, z) & (1 << d)) != 0)
                        return CellIndex(x, z) + RailGraph.Step(d, GridSize);
            }
            return -1;
        }

        internal int RailStationGateCell(int station, int road)
        {
            int x = road / GridSize, z = road % GridSize;
            for (int d = 0; d < 4; d++)
            {
                var (dx, dz) = RoadGraph.Offset((RoadConnections)(1 << d));
                if (!IsInBounds(x + dx, z + dz)) continue;
                int index = CellIndex(x + dx, z + dz);
                CityCell tile = _cells[x + dx, z + dz];
                if ((tile.Type == CellType.RailYard && tile.RailStationOwner == station + 1) ||
                    ResolveRailStation(index) == station) return index;
            }
            return road;
        }

        internal (int Stock, int Capacity) RailYardInventory(int station) =>
            (RailYardUsed(station, includeReservations: false), _railYards.TryGetValue(station, out var yards)
                ? yards.Count * RailYardCapacity : 0);

        internal int YardTileContainers(int x, int z, CityCell tile)
        {
            int station = tile.RailStationOwner - 1;
            if (!_railYards.TryGetValue(station, out var yards)) return 0;
            int stock = RailYardUsed(station, includeReservations: false);
            int own = tile.RailYardAnchor - 1;
            foreach (int anchor in yards)
            {
                if (anchor != own) { stock -= RailYardCapacity; continue; }
                int ordinal = (x - anchor / GridSize) * 2 + z - anchor % GridSize;
                return Math.Max(0, Math.Min(2, stock - 2 * ordinal));
            }
            return 0;
        }

        private int RailYardUsed(int station, bool includeReservations)
        {
            int count = 0;
            foreach (var item in _railShipments)
            {
                if (item.origin == station && (item.phase == RailShipmentPhase.Waiting ||
                    includeReservations && item.phase == RailShipmentPhase.TruckToOrigin)) count++;
                if (item.destination == station && (item.phase == RailShipmentPhase.AtDestination ||
                    includeReservations && item.phase == RailShipmentPhase.OnTrain)) count++;
            }
            return count;
        }

        private bool RailYardRoom(int station) => _railYards.TryGetValue(station, out var yards) &&
            RailYardUsed(station, includeReservations: true) < yards.Count * RailYardCapacity;

        private void NotifyRailYards(int station)
        {
            if (IsRailStation(station)) CellChanged?.Invoke(station / GridSize, station % GridSize);
            if (!_railYards.TryGetValue(station, out var yards)) return;
            foreach (int anchor in yards)
            for (int dx = 0; dx < 2; dx++)
            for (int dz = 0; dz < 2; dz++)
                CellChanged?.Invoke(anchor / GridSize + dx, anchor % GridSize + dz);
        }

        internal bool UsesManagedRailFreight(RailRoute route)
        {
            if (!route.Freight) return false;
            foreach (int station in route.Stations)
                if (!IsFreightRailStation(station)) return false;
            return true;
        }

        private void QueueRailShipments(List<RailShipment> offers)
        {
            foreach (var item in offers)
            {
                if (_railShipments.Count >= MaxRailShipments) break;
                if (!RailYardRoom(item.origin) || !HasRailYards(item.destination) || !_railRoutes.Exists(r => r.Id == item.route && r.Active) ||
                    _railShipments.Exists(existing => (!item.portOrigin && existing.factory == item.factory) || existing.shop == item.shop))
                    continue;
                if (item.portOrigin && (!HasPortYards(item.factory) ||
                    _portStocks.GetValueOrDefault(item.factory).imports <= ReservedPortRailImports(item.factory))) continue;
                _railShipments.Add(item);
            }
        }

        internal bool CanPlanManagedFreight(int station) => IsFreightRailStation(station) && HasRailYards(station);

        internal void RailTruckArrived(RailShipment shipment)
        {
            if (!_railShipments.Contains(shipment)) return;
            if (shipment.phase == RailShipmentPhase.TruckToOrigin)
            {
                if (!StartPortRailPickup(shipment)) return;
                shipment.phase = RailShipmentPhase.Waiting;
                NotifyRailYards(shipment.origin);
            }
            else if (shipment.phase == RailShipmentPhase.TruckToShop)
            {
                if (_trafficResult != null)
                {
                    _trafficResult.CargoStatus[shipment.shop] = CargoServed;
                    if (!shipment.portOrigin) _trafficResult.CargoStatus[shipment.factory] = CargoServed;
                    _trafficResult.RailDeliveries.TryGetValue(shipment.route, out int count);
                    _trafficResult.RailDeliveries[shipment.route] = count + 1;
                }
                _railShipments.Remove(shipment);
                if (shipment.portOrigin) InvalidateTraffic();
            }
        }

        internal bool StartRailPickup(RailShipment shipment)
        {
            if (shipment.phase == RailShipmentPhase.TruckToShop) return _railShipments.Contains(shipment);
            if (shipment.phase != RailShipmentPhase.AtDestination || !_railShipments.Contains(shipment)) return false;
            shipment.phase = RailShipmentPhase.TruckToShop;
            NotifyRailYards(shipment.destination);
            return true;
        }

        internal void RailTrainDeparted(int routeId, int stop, int direction, int capacity)
        {
            RefreshRailRoutes();
            var route = _railRoutes.Find(item => item.Id == routeId);
            if (route == null || !route.Active || !UsesManagedRailFreight(route)) return;
            int station = route.Stations[stop];
            int load = RailTrainLoad(routeId);
            int previousLoad = load;
            foreach (var item in _railShipments)
            {
                if (load >= capacity) break;
                if (item.route != routeId || item.origin != station || item.phase != RailShipmentPhase.Waiting ||
                    !RailYardRoom(item.destination)) continue;
                int target = stop + direction;
                while (target >= 0 && target < route.Stations.Count && route.Stations[target] != item.destination)
                    target += direction;
                if (target < 0 || target >= route.Stations.Count) continue;
                item.phase = RailShipmentPhase.OnTrain;
                load++;
            }
            if (load != previousLoad) NotifyRailYards(station);
        }

        internal void RailTrainArrived(int routeId, int station)
        {
            bool unloaded = false;
            foreach (var item in _railShipments)
            {
                if (item.route != routeId || item.destination != station || item.phase != RailShipmentPhase.OnTrain) continue;
                item.phase = RailShipmentPhase.AtDestination;
                unloaded = true;
            }
            if (unloaded) NotifyRailYards(station);
        }

        internal int RailTrainLoad(int route)
        {
            int count = 0;
            foreach (var item in _railShipments)
                if (item.route == route && item.phase == RailShipmentPhase.OnTrain) count++;
            return count;
        }

        internal bool HasRailShipments(int route) => _railShipments.Exists(item => item.route == route);

        private bool CanUndoRailLogistics(UndoStep step)
        {
            if (step.RailRoute != null && !step.RemovedRailRoute && HasRailShipments(step.RailRoute.Id)) return false;
            if (step.Cells == null) return true;
            foreach (var (x, z, prior) in step.Cells)
            {
                CityCell current = _cells[x, z];
                if (prior.Type != CellType.RailYard && current.Type == CellType.RailYard &&
                    current.RailYardAnchor == CellIndex(x, z) + 1 &&
                    !CanRemoveRailYard(current.RailStationOwner - 1, current.RailYardAnchor - 1)) return false;
            }
            return true;
        }

        private void WriteRailLogistics(CitySnapshot snapshot)
        {
            if (_railShipments.Count == 0) return;
            snapshot.railShipments = new RailShipment[_railShipments.Count];
            for (int i = 0; i < _railShipments.Count; i++) snapshot.railShipments[i] = _railShipments[i].Copy();
        }

        private bool RestoreRailLogistics(CitySnapshot snapshot)
        {
            int yardTiles = 0;
            foreach (int index in _occupied)
                if (_cells[index / GridSize, index % GridSize].Type == CellType.RailYard) yardTiles++;
            foreach (var pair in _railYards)
            {
                if (!IsFreightRailStation(pair.Key) || !YardsConnected(pair.Key, pair.Value)) return false;
                foreach (int anchor in pair.Value)
                for (int dx = 0; dx < 2; dx++)
                for (int dz = 0; dz < 2; dz++)
                {
                    int x = anchor / GridSize + dx, z = anchor % GridSize + dz;
                    if (!IsInBounds(x, z)) return false;
                    CityCell tile = _cells[x, z];
                    if (tile.Type != CellType.RailYard || tile.RailYardAnchor != anchor + 1 ||
                        tile.RailStationOwner != pair.Key + 1) return false;
                    yardTiles--;
                }
            }
            if (yardTiles != 0) return false;
            if (snapshot.railShipments == null) return true;
            if (snapshot.schemaVersion < RailLogisticsSchemaVersion || snapshot.railShipments.Length > MaxRailShipments) return false;
            foreach (var item in snapshot.railShipments)
            {
                if (item == null || item.phase > RailShipmentPhase.TruckToShop ||
                    !HasRailYards(item.origin) || !HasRailYards(item.destination) || item.origin == item.destination ||
                    (uint)item.firstRoad >= GridSize * GridSize || (uint)item.lastRoad >= GridSize * GridSize ||
                    (uint)item.factory >= GridSize * GridSize || (uint)item.shop >= GridSize * GridSize ||
                    !_railRoutes.Exists(r => r.Id == item.route && r.Freight && ContainsStation(r, item.origin) &&
                        ContainsStation(r, item.destination))) return false;
                if (item.portPickedUp && !item.portOrigin || item.portOrigin && (snapshot.schemaVersion < PortYardSchemaVersion ||
                    !item.portPickedUp && (item.phase != RailShipmentPhase.TruckToOrigin || !HasPortYards(item.factory)))) return false;
                _railShipments.Add(item.Copy());
            }
            foreach (int port in _portYards.Keys)
                if (ReservedPortRailImports(port) > _portStocks.GetValueOrDefault(port).imports) return false;
            foreach (var pair in _railYards)
                if (RailYardUsed(pair.Key, includeReservations: true) > pair.Value.Count * RailYardCapacity) return false;
            return true;

            static bool ContainsStation(RailRoute route, int station)
            {
                foreach (int id in route.Stations)
                    if (id == station) return true;
                return false;
            }
        }
    }
}
