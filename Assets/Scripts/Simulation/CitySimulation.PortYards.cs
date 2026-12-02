using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal struct PortYardStock
    {
        public int port, imports, exports;
        internal int Total => imports + exports;
    }

    public sealed partial class CitySimulation
    {
        private const int PortYardSchemaVersion = 47;
        private const int PortYardDemolitionOffset = 3 * GridSize * GridSize;
        internal const int PortYardSize = 3, PortYardCapacity = 32, PortYardCost = 2400;

        private readonly SortedDictionary<int, SortedSet<int>> _portYards = new SortedDictionary<int, SortedSet<int>>();
        private readonly Dictionary<int, PortYardStock> _portStocks = new Dictionary<int, PortYardStock>();
        private readonly Dictionary<int, HarborTrade> _portSeaTrade = new Dictionary<int, HarborTrade>();
        private int _portExportsBySea;

        internal bool HasPortYards(int port) => _portYards.ContainsKey(port);

        internal SortedDictionary<int, SortedSet<int>>.KeyCollection PortYardPorts => _portYards.Keys;
        internal int PortYardLayoutVersion { get; private set; }
        internal event Action<int, HarborTrade> PortSeaHandoff;

        internal bool TryPortForkliftYard(int port, out int yard, out int gate, out int entrance)
        {
            yard = gate = entrance = -1;
            if (!_portYards.TryGetValue(port, out var yards) || !IsCargoPort(port)) return false;

            int best = int.MaxValue;
            foreach (int anchor in yards)
            foreach (int neighbor in YardNeighbors(anchor))
            {
                int x = neighbor / GridSize, z = neighbor % GridSize;
                if (BuildingAnchorIndex(x, z) != port) continue;
                int gx = Math.Clamp(x, anchor / GridSize, anchor / GridSize + PortYardSize - 1);
                int gz = Math.Clamp(z, anchor % GridSize, anchor % GridSize + PortYardSize - 1);
                int distance = Math.Abs(x - port / GridSize) + Math.Abs(z - port % GridSize);
                if (distance >= best) continue;
                best = distance;
                yard = anchor;
                gate = CellIndex(gx, gz);
                entrance = neighbor;
            }
            return yard >= 0;
        }

        private bool IsCargoPort(int index) => (uint)index < GridSize * GridSize &&
            _cells[index / GridSize, index % GridSize].Model == BuildingModel.CargoPort;

        private static IEnumerable<int> YardNeighbors(int anchor)
        {
            int x = anchor / GridSize, z = anchor % GridSize;
            for (int i = 0; i < PortYardSize; i++)
            {
                if (x > 0) yield return CellIndex(x - 1, z + i);
                if (x + PortYardSize < GridSize) yield return CellIndex(x + PortYardSize, z + i);
                if (z > 0) yield return CellIndex(x + i, z - 1);
                if (z + PortYardSize < GridSize) yield return CellIndex(x + i, z + PortYardSize);
            }
        }

        internal void PortYardOwners(int x, int z, List<int> owners)
        {
            owners.Clear();
            if (!IsInBounds(x, z) || !IsInBounds(x + PortYardSize - 1, z + PortYardSize - 1)) return;
            float elevation = WorldTerrain.SurfaceY(x, z);
            for (int dx = 0; dx < PortYardSize; dx++)
            for (int dz = 0; dz < PortYardSize; dz++)
            {
                int tx = x + dx, tz = z + dz;
                if (_cells[tx, tz].Type != CellType.Empty || !WorldTerrain.IsLand(tx, tz) ||
                    WorldTerrain.IsSlope(tx, tz) || WorldTerrain.SurfaceY(tx, tz) != elevation) return;
            }

            foreach (int neighbor in YardNeighbors(CellIndex(x, z)))
            {
                int nx = neighbor / GridSize, nz = neighbor % GridSize;
                CityCell tile = _cells[nx, nz];
                int port = tile.Type == CellType.PortYard ? tile.PortOwner - 1 : BuildingAnchorIndex(nx, nz);
                if (IsCargoPort(port) && !owners.Contains(port)) owners.Add(port);
            }
            owners.Sort();
        }

        internal bool TryBuildPortYard(int x, int z, int port)
        {
            if (IsBankrupt || Money < PortYardCost) return false;
            var owners = new List<int>();
            PortYardOwners(x, z, owners);
            if (!owners.Contains(port)) return false;

            int anchor = CellIndex(x, z);
            var changed = new List<(int X, int Z, CityCell Cell)>(PortYardSize * PortYardSize);
            SetPortYardTiles(anchor, new CityCell { Type = CellType.PortYard, PortOwner = port + 1, PortYardAnchor = anchor + 1 }, changed);
            Money -= PortYardCost;
            PushUndo(changed, PortYardCost);
            NotifyPortYards(port);
            return true;
        }

        private void SetPortYardTiles(int anchor, CityCell cell, List<(int X, int Z, CityCell Cell)> changed)
        {
            for (int dx = 0; dx < PortYardSize; dx++)
            for (int dz = 0; dz < PortYardSize; dz++)
            {
                int x = anchor / GridSize + dx, z = anchor % GridSize + dz;
                CityCell previous = _cells[x, z];
                changed.Add((x, z, previous));
                _cells[x, z] = cell;
                TrackCell(x, z, cell.Type, previous);
                CellChanged?.Invoke(x, z);
            }
        }

        private void TrackPortYard(int index, CityCell previous, CityCell current)
        {
            if (previous.Type == CellType.PortYard && previous.PortYardAnchor == index + 1 &&
                _portYards.TryGetValue(previous.PortOwner - 1, out var old))
            {
                old.Remove(index);
                PortYardLayoutVersion++;
                if (old.Count == 0)
                {
                    _portYards.Remove(previous.PortOwner - 1);
                    _portStocks.Remove(previous.PortOwner - 1);
                    _portSeaTrade.Remove(previous.PortOwner - 1);
                }
            }
            if (current.Type != CellType.PortYard || current.PortYardAnchor != index + 1) return;
            int port = current.PortOwner - 1;
            if (!_portYards.TryGetValue(port, out var yards))
                _portYards.Add(port, yards = new SortedSet<int>());
            if (yards.Add(index)) PortYardLayoutVersion++;
        }

        private bool CanRemovePortYard(int port, int anchor) =>
            _portYards.TryGetValue(port, out var yards) && yards.Contains(anchor) &&
            _portStocks.GetValueOrDefault(port).Total <= (yards.Count - 1) * PortYardCapacity &&
            PortYardsConnected(port, yards, anchor);

        private bool RemovePortYard(int anchor, int cost, List<(int X, int Z, CityCell Cell)> changed)
        {
            int port = _cells[anchor / GridSize, anchor % GridSize].PortOwner - 1;
            if (!CanRemovePortYard(port, anchor)) return false;
            SetPortYardTiles(anchor, default, changed);
            Money -= cost;
            NotifyPortYards(port);
            return true;
        }

        private bool PortYardsConnected(int port, SortedSet<int> yards, int removed = -1)
        {
            var connected = new HashSet<int>();
            var queue = new Queue<int>();
            foreach (int yard in yards)
            {
                if (yard == removed) continue;
                foreach (int neighbor in YardNeighbors(yard))
                {
                    if (BuildingAnchorIndex(neighbor / GridSize, neighbor % GridSize) != port) continue;
                    connected.Add(yard);
                    queue.Enqueue(yard);
                    break;
                }
            }

            while (queue.Count != 0)
            foreach (int neighbor in YardNeighbors(queue.Dequeue()))
            {
                CityCell cell = _cells[neighbor / GridSize, neighbor % GridSize];
                int yard = cell.PortYardAnchor - 1;
                if (cell.Type == CellType.PortYard && cell.PortOwner == port + 1 && yard != removed &&
                    yards.Contains(yard) && connected.Add(yard)) queue.Enqueue(yard);
            }
            return connected.Count == yards.Count - (removed >= 0 ? 1 : 0);
        }

        private bool CanUndoPortYards(UndoStep step)
        {
            if (step.Cells == null) return true;
            foreach (var (x, z, prior) in step.Cells)
            {
                CityCell current = _cells[x, z];
                int index = CellIndex(x, z);
                if (current.Type == CellType.PortYard && prior.Type != CellType.PortYard && current.PortYardAnchor == index + 1 &&
                    !CanRemovePortYard(current.PortOwner - 1, index)) return false;
                if (current.Model == BuildingModel.CargoPort && prior.Model != BuildingModel.CargoPort && HasPortYards(index))
                    return false;
            }
            return true;
        }

        internal int CargoPortRoad(int port) => IsCargoPort(port) ? BuildingAccessRoad(port / GridSize, port % GridSize) : -1;

        private int PortYardRoad(int port, int network)
        {
            if (!_portYards.TryGetValue(port, out var yards)) return -1;
            var footprint = new BuildingFootprint(PortYardSize, PortYardSize);
            foreach (int yard in yards)
            {
                // An unrotated lot starts from its north frontage. A yard is keyed by its minimum corner.
                var site = new BuildingLot(yard / GridSize, yard % GridSize + PortYardSize - 1, footprint, 0);
                int road = FirstLotRoad(site, network: network, vehicleRoad: true);
                if (road >= 0) return road;
            }
            return -1;
        }

        internal (int Imports, int Exports, int Capacity) PortYardInventory(int port)
        {
            PortYardStock stock = _portStocks.GetValueOrDefault(port);
            return (stock.imports, stock.exports, _portYards.TryGetValue(port, out var yards) ? yards.Count * PortYardCapacity : 0);
        }

        private int ReservedPortRailImports(int port)
        {
            int count = 0;
            foreach (RailShipment item in _railShipments)
                if (item.portOrigin && !item.portPickedUp && item.factory == port) count++;
            return count;
        }

        private void SetPortStock(PortYardStock stock)
        {
            PortYardStock previous = _portStocks.GetValueOrDefault(stock.port);
            if (previous.imports == stock.imports && previous.exports == stock.exports) return;
            if (stock.Total == 0) _portStocks.Remove(stock.port);
            else _portStocks[stock.port] = stock;
            InvalidateTraffic();
            NotifyPortYards(stock.port);
        }

        internal bool StartPortRailPickup(RailShipment shipment)
        {
            if (!shipment.portOrigin || shipment.portPickedUp) return true;
            PortYardStock stock = _portStocks.GetValueOrDefault(shipment.factory);
            if (stock.imports == 0 || !_railShipments.Contains(shipment)) return false;
            shipment.portPickedUp = true;
            stock.imports--;
            SetPortStock(stock);
            return true;
        }

        private HarborTrade AdvancePortYard(int port, HarborTrade road, bool berthOpen)
        {
            int capacity = _portYards[port].Count * PortYardCapacity;
            PortYardStock stock = _portStocks.GetValueOrDefault(port);
            stock.port = port;

            // A unit can use one sea handoff and one road handoff. Existing exports sail before
            // new truck arrivals are added. Sea imports wait for the next route calculation.
            int exports = berthOpen ? Math.Min(stock.exports, CargoPortRate) : 0;
            stock.exports -= exports;
            int reserved = ReservedPortRailImports(port);
            int truckImports = Math.Min(road.Imported, Math.Max(0, stock.imports - reserved));
            stock.imports -= truckImports;
            int truckExports = Math.Min(road.Exported, capacity - stock.Total);
            stock.exports += truckExports;
            _freightPortHandoffs[port] = (truckImports, truckExports);
            _portRoadDeliveries += truckImports;

            int waiting = _trafficResult?.HarborImportWaiting.GetValueOrDefault(port) ?? 0;
            int needed = Math.Max(0, waiting + truckImports - (stock.imports - reserved));
            int imports = berthOpen ? Math.Min(needed, Math.Min(CargoPortRate - exports, capacity - stock.Total)) : 0;
            stock.imports += imports;
            SetPortStock(stock);
            _portExportsBySea += exports;
            var handoff = new HarborTrade(imports, exports);
            _portSeaTrade[port] = handoff;
            if (imports != 0 || exports != 0) PortSeaHandoff?.Invoke(port, handoff);
            return handoff;
        }

        private readonly HashSet<int> _portTruckContainerHidden = new HashSet<int>();

        internal void ShowPortTruckUnloading(int port, bool unloading)
        {
            if (unloading ? _portTruckContainerHidden.Add(port) : _portTruckContainerHidden.Remove(port))
                NotifyPortYards(port);
        }

#if XCITY_CAPTURE_PREVIEW
        internal void SeedPortTruckPreviewStock(int port)
        {
            if (!HasPortYards(port)) throw new InvalidOperationException("Preview port has no yard.");
            SetPortStock(new PortYardStock { port = port, exports = 1 });
        }
#endif

        internal bool TryPortTruckDrop(int port, int road, out RailYardSlot slot)
        {
            slot = default;
            if (!_portYards.TryGetValue(port, out var yards)) return false;
            PortYardStock stock = _portStocks.GetValueOrDefault(port);
            if (stock.exports > 0)
            {
                int ordinal = stock.Total - 1;
                foreach (int yard in yards)
                {
                    if (ordinal < PortYardCapacity)
                    {
                        int tile = ordinal / 4;
                        if (tile >= 4) tile++;
                        slot = new RailYardSlot(yard + tile / PortYardSize * GridSize + tile % PortYardSize, ordinal % 4);
                        return true;
                    }
                    ordinal -= PortYardCapacity;
                }
            }

            // An already-accounted shipment can have sailed before its display truck arrives.
            // In that case animate the handoff at the yard entrance without adding inventory.
            int rx = road / GridSize, rz = road % GridSize, best = int.MaxValue;
            foreach (int yard in yards)
            for (int dx = 0; dx < PortYardSize; dx++)
            for (int dz = 0; dz < PortYardSize; dz++)
            {
                int x = yard / GridSize + dx, z = yard % GridSize + dz;
                int distance = Math.Abs(rx - x) + Math.Abs(rz - z);
                if (distance >= best) continue;
                best = distance;
                slot = new RailYardSlot(CellIndex(x, z), 0);
            }
            return best != int.MaxValue;
        }

        internal int PortYardTileContainers(int x, int z, CityCell tile)
        {
            int port = tile.PortOwner - 1;
            if (!_portYards.TryGetValue(port, out var yards)) return 0;
            PortYardStock stock = _portStocks.GetValueOrDefault(port);
            int remaining = stock.Total - (stock.exports > 0 && _portTruckContainerHidden.Contains(port) ? 1 : 0);
            int anchor = tile.PortYardAnchor - 1;
            foreach (int yard in yards)
            {
                if (yard != anchor) { remaining -= PortYardCapacity; continue; }
                int ordinal = (x - anchor / GridSize) * PortYardSize + z - anchor % GridSize;
                if (ordinal == 4) return 0;
                if (ordinal > 4) ordinal--;
                return Math.Clamp(remaining - 4 * ordinal, 0, 4);
            }
            return 0;
        }

        private void NotifyPortYards(int port)
        {
            CellChanged?.Invoke(port / GridSize, port % GridSize);
            if (!_portYards.TryGetValue(port, out var yards)) return;
            foreach (int anchor in yards)
            for (int dx = 0; dx < PortYardSize; dx++)
            for (int dz = 0; dz < PortYardSize; dz++)
                CellChanged?.Invoke(anchor / GridSize + dx, anchor % GridSize + dz);
        }

        private void WritePortStocks(CitySnapshot snapshot)
        {
            if (_portStocks.Count == 0) return;
            var saved = new List<PortYardStock>(_portStocks.Count);
            foreach (int port in _portYards.Keys)
                if (_portStocks.TryGetValue(port, out var stock)) saved.Add(stock);
            snapshot.portYardStock = saved.ToArray();
        }

        private bool RestorePortStocks(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < PortYardSchemaVersion) return snapshot.portYardStock == null;
            int yardTiles = 0;
            foreach (int index in _occupied)
                if (_cells[index / GridSize, index % GridSize].Type == CellType.PortYard) yardTiles++;
            foreach (var pair in _portYards)
            {
                if (!IsCargoPort(pair.Key) || !PortYardsConnected(pair.Key, pair.Value)) return false;
                foreach (int anchor in pair.Value)
                {
                    float elevation = WorldTerrain.SurfaceY(anchor / GridSize, anchor % GridSize);
                    for (int dx = 0; dx < PortYardSize; dx++)
                    for (int dz = 0; dz < PortYardSize; dz++)
                    {
                        int x = anchor / GridSize + dx, z = anchor % GridSize + dz;
                        if (!IsInBounds(x, z)) return false;
                        CityCell tile = _cells[x, z];
                        if (tile.Type != CellType.PortYard || tile.PortOwner != pair.Key + 1 || tile.PortYardAnchor != anchor + 1 ||
                            WorldTerrain.IsSlope(x, z) || WorldTerrain.SurfaceY(x, z) != elevation) return false;
                        yardTiles--;
                    }
                }
            }
            if (yardTiles != 0) return false;

            if (snapshot.portYardStock != null)
            foreach (var stock in snapshot.portYardStock)
            {
                int capacity = PortYardInventory(stock.port).Capacity;
                if (stock.imports < 0 || stock.exports < 0 || stock.imports > capacity ||
                    stock.exports > capacity - stock.imports || stock.Total == 0 || !_portStocks.TryAdd(stock.port, stock)) return false;
            }
            return true;
        }
    }
}
