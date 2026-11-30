using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum FarmSoil : byte { None, Alluvial, Loam, Poor }

    internal readonly struct FarmReport
    {
        internal readonly int Fields, Potential, Produced, Delivered, Warehouse, Jobs;
        internal int Income => Delivered * CitySimulation.FarmUnitIncome;

        internal FarmReport(int fields, int potential, int produced, int delivered, int warehouse, int jobs)
        {
            Fields = fields;
            Potential = potential;
            Produced = produced;
            Delivered = delivered;
            Warehouse = warehouse;
            Jobs = jobs;
        }
    }

    [Serializable]
    internal struct SavedFarmField
    {
        public int owner, index;
    }

    public sealed partial class CitySimulation
    {
        private const int FarmSchemaVersion = 36;
        internal const int MaxFarmFields = 16, FarmFieldCost = 25;
        internal const int FarmWarehouseCapacity = 96;
        internal const int FarmUnitIncome = 1;

        private sealed class Farm
        {
            internal readonly List<int> Fields = new List<int>(MaxFarmFields);
            internal readonly List<(int Warehouse, int Distance)> Warehouses = new List<(int, int)>();
            internal FarmReport Report;
        }

        private SortedDictionary<int, Farm> _farms;
        private SortedSet<int> _farmWarehouses;
        private List<int> _farmRouteScratch;
        private byte[] _farmSoils;
        private bool _farmRoutesDirty, _farmReportsDirty;
        private int _farmRoadVersion = -1;

        internal static bool IsFarm(BuildingModel model) => model is BuildingModel.RiceFarm or BuildingModel.VegetableFarm;

        internal FarmSoil GetFarmSoil(int x, int z)
        {
            if (!WorldTerrain.IsLand(x, z)) return FarmSoil.None;
            int index = CellIndex(x, z);
            _farmSoils ??= new byte[GridSize * GridSize];
            if (_farmSoils[index] != 0) return (FarmSoil)_farmSoils[index];

            const int reach = 4;
            bool nearFreshWater = false;
            for (int dx = -reach; dx <= reach && !nearFreshWater; dx++)
            for (int dz = -reach + Math.Abs(dx); dz <= reach - Math.Abs(dx) && !nearFreshWater; dz++)
                nearFreshWater = WorldTerrain.IsFreshWater(x + dx, z + dz);
            uint patch = ZoneLotHash(0, x / 6, z / 6, Map.Seed) % 100;
            var soil = nearFreshWater || patch < 20 ? FarmSoil.Alluvial :
                patch < 74 ? FarmSoil.Loam : FarmSoil.Poor;
            _farmSoils[index] = (byte)soil;
            return soil;
        }

        internal static int FieldYield(BuildingModel farm, FarmSoil soil) => (farm, soil) switch
        {
            (BuildingModel.RiceFarm, FarmSoil.Alluvial) => 4,
            (BuildingModel.RiceFarm, FarmSoil.Loam) => 2,
            (BuildingModel.VegetableFarm, FarmSoil.Loam) => 4,
            (BuildingModel.VegetableFarm, FarmSoil.Alluvial) => 3,
            (BuildingModel.RiceFarm or BuildingModel.VegetableFarm, FarmSoil.Poor) => 1,
            _ => 0
        };

        private void TrackFarm(int index, CityCell previous, CityCell current)
        {
            if (previous.Model != current.Model && (IsFarm(previous.Model) || IsFarm(current.Model)))
            {
                _farms ??= new SortedDictionary<int, Farm>();
                if (IsFarm(previous.Model)) _farms.Remove(index);
                if (IsFarm(current.Model)) _farms.Add(index, new Farm());
                _farmRoutesDirty = _farmReportsDirty = true;
            }
            if (previous.Model != current.Model &&
                (previous.Model == BuildingModel.FarmWarehouse || current.Model == BuildingModel.FarmWarehouse))
            {
                _farmWarehouses ??= new SortedSet<int>();
                if (previous.Model == BuildingModel.FarmWarehouse) _farmWarehouses.Remove(index);
                if (current.Model == BuildingModel.FarmWarehouse) _farmWarehouses.Add(index);
                _farmRoutesDirty = _farmReportsDirty = true;
            }
            if (previous.Type == CellType.FarmField && _farms != null && _farms.TryGetValue(previous.LotAnchor, out Farm former))
            {
                former.Fields.Remove(index);
                _farmReportsDirty = true;
            }
            if (current.Type == CellType.FarmField && _farms != null && _farms.TryGetValue(current.LotAnchor, out Farm farm))
            {
                int at = farm.Fields.BinarySearch(index);
                if (at < 0) farm.Fields.Insert(~at, index);
                _farmReportsDirty = true;
            }
        }

        internal IReadOnlyList<int> FarmFieldsAt(int owner) =>
            _farms != null && _farms.TryGetValue(owner, out Farm farm) ? farm.Fields : Array.Empty<int>();

        internal LotIssue QuoteFarmHouse(int x, int z, BuildingModel model)
        {
            if (!IsInBounds(x, z)) return LotIssue.OutsideMap;
            if (!WorldTerrain.IsLand(x, z)) return LotIssue.Water;
            if (!IsBuildable(x, z, CellType.CivicService)) return LotIssue.Slope;
            if (_cells[x, z].Type != CellType.Empty) return LotIssue.Occupied;
            if (FarmRoad(CellIndex(x, z)) < 0) return LotIssue.Road;
            return Money >= BuildingCatalog.Get(model).Cost ? LotIssue.None : LotIssue.Funds;
        }

        internal LotIssue QuoteFarmFields(int owner, int x0, int z0, int x1, int z1, List<int> added)
        {
            added.Clear();
            if (IsBankrupt || _farms == null || !_farms.TryGetValue(owner, out Farm farm)) return LotIssue.Unavailable;
            if (!IsInBounds(x0, z0) || !IsInBounds(x1, z1)) return LotIssue.OutsideMap;
            if (Math.Abs(x0 - x1) >= MaxFarmFields || Math.Abs(z0 - z1) >= MaxFarmFields) return LotIssue.FarmLimit;
            for (int x = Math.Min(x0, x1); x <= Math.Max(x0, x1); x++)
            for (int z = Math.Min(z0, z1); z <= Math.Max(z0, z1); z++)
            {
                int index = CellIndex(x, z);
                CityCell cell = _cells[x, z];
                if (index == owner || (cell.Type == CellType.FarmField && cell.LotAnchor == owner)) continue;
                if (!WorldTerrain.IsLand(x, z)) return LotIssue.Water;
                if (!IsBuildable(x, z, CellType.FarmField)) return LotIssue.Slope;
                if (cell.Type != CellType.Empty) return LotIssue.Occupied;
                added.Add(index);
                if (farm.Fields.Count + added.Count > MaxFarmFields) return LotIssue.FarmLimit;
            }
            if (added.Count == 0) return LotIssue.NoFarmFields;
            Span<int> all = stackalloc int[MaxFarmFields];
            int count = 0;
            foreach (int field in farm.Fields) all[count++] = field;
            foreach (int field in added) all[count++] = field;
            if (ReachableFarmFields(owner, all[..count]) != (1 << count) - 1) return LotIssue.Disconnected;
            return Money >= added.Count * FarmFieldCost ? LotIssue.None : LotIssue.Funds;
        }

        internal bool TryAddFarmFields(int owner, int x0, int z0, int x1, int z1, List<int> added)
        {
            if (QuoteFarmFields(owner, x0, z0, x1, z1, added) != LotIssue.None) return false;
            var changed = new List<(int X, int Z, CityCell Cell)>(added.Count);
            int cost = added.Count * FarmFieldCost;
            foreach (int field in added) SetFarmField(field, owner, changed);
            Money -= cost;
            NotifyFarmChange(owner, changed);
            PushUndo(changed, cost);
            return true;
        }

        private void SetFarmField(int index, int owner, List<(int X, int Z, CityCell Cell)> changed)
        {
            int x = index / GridSize, z = index % GridSize;
            CityCell previous = _cells[x, z];
            changed?.Add((x, z, previous));
            var next = owner < 0 ? default : new CityCell { Type = CellType.FarmField, LotAnchor = owner };
            _cells[x, z] = next;
            TrackCell(x, z, next.Type, previous);
        }

        private static int ReachableFarmFields(int owner, ReadOnlySpan<int> fields)
        {
            int reached = 0, prior;
            do
            {
                prior = reached;
                for (int i = 0; i < fields.Length; i++)
                {
                    if ((reached & (1 << i)) != 0) continue;
                    if (Adjacent(owner, fields[i])) reached |= 1 << i;
                    else
                        for (int j = 0; j < fields.Length; j++)
                            if ((reached & (1 << j)) != 0 && Adjacent(fields[i], fields[j]))
                            {
                                reached |= 1 << i;
                                break;
                            }
                }
            } while (prior != reached);
            return reached;

            static bool Adjacent(int a, int b) =>
                Math.Abs(a / GridSize - b / GridSize) + Math.Abs(a % GridSize - b % GridSize) == 1;
        }

        private int FarmDemolitionTiles(int owner, int selected, Span<int> removed, HashSet<int> pending = null)
        {
            if (pending != null && pending.Contains(selected)) return 0;
            Farm farm = _farms[owner];
            int count = 0;
            if (selected == owner)
            {
                foreach (int field in farm.Fields)
                    if (pending == null || !pending.Contains(field)) removed[count++] = field;
                removed[count++] = owner;
                return count;
            }
            Span<int> rest = stackalloc int[MaxFarmFields];
            int length = 0;
            foreach (int field in farm.Fields)
                if (field != selected && (pending == null || !pending.Contains(field))) rest[length++] = field;
            int reachable = ReachableFarmFields(owner, rest[..length]);
            removed[count++] = selected;
            for (int i = 0; i < length; i++)
                if ((reachable & (1 << i)) == 0) removed[count++] = rest[i];
            return count;
        }

        internal int QuoteFarmDemolition(int owner, int selected, int budget, HashSet<int> pending)
        {
            Span<int> removed = stackalloc int[MaxFarmFields + 1];
            int count = FarmDemolitionTiles(owner, selected, removed, pending);
            for (int i = 0; i < count; i++) pending.Add(removed[i]);
            return AffordableDemolition(count, budget);
        }

        private bool RemoveFarmTiles(int owner, int selected, int cost, List<(int X, int Z, CityCell Cell)> changed)
        {
            Span<int> removed = stackalloc int[MaxFarmFields + 1];
            int count = FarmDemolitionTiles(owner, selected, removed);
            int start = changed.Count;
            for (int i = 0; i < count; i++) SetFarmField(removed[i], -1, changed);
            Money -= cost;
            NotifyFarmChange(owner, changed, start);
            return true;
        }

        private void NotifyFarmChange(int owner, List<(int X, int Z, CityCell Cell)> changed, int start = 0)
        {
            CellChanged?.Invoke(owner / GridSize, owner % GridSize);
            for (int i = start; i < changed.Count; i++)
                if (CellIndex(changed[i].X, changed[i].Z) != owner) CellChanged?.Invoke(changed[i].X, changed[i].Z);
        }

        private void SaveFarmFields(CitySnapshot snapshot)
        {
            if (_farms == null) return;
            var fields = new List<SavedFarmField>();
            foreach (var pair in _farms)
                foreach (int field in pair.Value.Fields)
                    fields.Add(new SavedFarmField { owner = pair.Key, index = field });
            if (fields.Count > 0) snapshot.farmFields = fields.ToArray();
        }

        private bool RestoreFarmFields(CitySnapshot snapshot)
        {
            if (snapshot.farmFields == null || snapshot.farmFields.Length == 0) return true;
            if (snapshot.schemaVersion < FarmSchemaVersion || _farms == null ||
                snapshot.farmFields.Length > GridSize * GridSize) return false;
            foreach (var field in snapshot.farmFields)
            {
                if (!_farms.TryGetValue(field.owner, out Farm farm) || farm.Fields.Count >= MaxFarmFields ||
                    (uint)field.index >= (uint)(GridSize * GridSize)) return false;
                int x = field.index / GridSize, z = field.index % GridSize;
                if (_cells[x, z].Type != CellType.Empty || !IsBuildable(x, z, CellType.FarmField)) return false;
                SetFarmField(field.index, field.owner, null);
            }
            Span<int> fields = stackalloc int[MaxFarmFields];
            foreach (var pair in _farms)
            {
                int count = 0;
                foreach (int field in pair.Value.Fields) fields[count++] = field;
                if (ReachableFarmFields(pair.Key, fields[..count]) != (1 << count) - 1) return false;
            }
            return true;
        }

        private void RefreshFarmRoutes()
        {
            int version = Roads.Version;
            if (!_farmRoutesDirty && _farmRoadVersion == version) return;
            _farmRoutesDirty = false;
            _farmReportsDirty = true;
            _farmRoadVersion = version;

            Span<int> sources = stackalloc int[4];
            Span<int> destinations = stackalloc int[8];
            foreach (var pair in _farms)
            {
                var routes = pair.Value.Warehouses;
                routes.Clear();
                if (_farmWarehouses == null) continue;
                int sourceCount = CollectFarmRoads(pair.Key, sources);
                if (sourceCount == 0) continue;
                foreach (int warehouse in _farmWarehouses)
                {
                    int destinationCount = CollectFarmRoads(warehouse, destinations);
                    int distance = FarmRouteDistance(sources[..sourceCount], destinations[..destinationCount]);
                    if (distance < int.MaxValue) routes.Add((warehouse, distance));
                }
                routes.Sort(FarmRouteOrder);
            }
        }

        private static readonly Comparison<(int Warehouse, int Distance)> FarmRouteOrder = (a, b) =>
            a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : a.Warehouse.CompareTo(b.Warehouse);

        private int FarmRouteDistance(ReadOnlySpan<int> sources, ReadOnlySpan<int> destinations)
        {
            int nearest = int.MaxValue;
            foreach (int source in sources)
            foreach (int destination in destinations)
            {
                if (source == destination) return 0;
                if (_roadComponent[source] != _roadComponent[destination]) continue;
                _farmRouteScratch ??= new List<int>();
                if (Roads.TryFindPath(source / GridSize, source % GridSize,
                    destination / GridSize, destination % GridSize, _farmRouteScratch))
                    nearest = Math.Min(nearest, _farmRouteScratch.Count - 1);
            }
            return nearest;
        }

        private bool IsFarmRoad(int index) => _cells[index / GridSize, index % GridSize].RoadType != RoadType.Pedestrian;

        private int FarmRoad(int index, int network = 0) =>
            FirstLotRoad(GetBuildingLot(index / GridSize, index % GridSize), network: network, vehicleRoad: true);

        private int CollectFarmRoads(int index, Span<int> roads)
        {
            BuildingLot lot = GetBuildingLot(index / GridSize, index % GridSize);
            int count = 0;
            for (int tx = lot.MinX; tx <= lot.MaxX; tx++)
            for (int tz = lot.MinZ; tz <= lot.MaxZ; tz++)
            {
                RoadConnections access = Roads.GetAccess(tx, tz) & LotEdgeAccess(lot, tx, tz);
                foreach (RoadConnections side in BuildingFronts)
                {
                    int road = FirstAccessRoad(tx, tz, access & side);
                    if (road >= 0 && IsFarmRoad(road)) roads[count++] = road;
                }
            }
            return count;
        }

        private int FarmJobCapacity(int x, int z) => 3 + FarmFieldsAt(CellIndex(x, z)).Count / 2;

        private int FarmJobs(int x, int z)
        {
            return GetZoneStatus(x, z) == ZoneStatus.Developed ? FarmJobCapacity(x, z) : 0;
        }

        private void RefreshFarms()
        {
            if (_farms == null || _farms.Count == 0) return;
            RefreshPower();
            RefreshFarmRoutes();
            if (!_farmReportsDirty) return;
            _farmReportsDirty = false;

            if (_farmWarehouses != null)
            {
                _farmRemaining ??= new Dictionary<int, int>();
                _farmRemaining.Clear();
                foreach (int warehouse in _farmWarehouses) _farmRemaining.Add(warehouse, FarmWarehouseCapacity);
            }
            foreach (var pair in _farms)
            {
                int x = pair.Key / GridSize, z = pair.Key % GridSize;
                CityCell cell = _cells[x, z];
                Farm farm = pair.Value;
                int potential = 0;
                foreach (int field in farm.Fields)
                    potential += FieldYield(cell.Model, GetFarmSoil(field / GridSize, field % GridSize));
                int jobs = FarmJobs(x, z);
                int produced = jobs > 0 ? potential : 0, delivered = 0, warehouse = -1;
                foreach (var route in farm.Warehouses)
                {
                    if (warehouse < 0) warehouse = route.Warehouse;
                    int amount = Math.Min(produced - delivered, _farmRemaining[route.Warehouse]);
                    _farmRemaining[route.Warehouse] -= amount;
                    if (delivered == 0 && amount > 0) warehouse = route.Warehouse;
                    delivered += amount;
                    if (delivered == produced) break;
                }
                farm.Report = new FarmReport(farm.Fields.Count, potential, produced, delivered, warehouse, jobs);
            }
        }

        private Dictionary<int, int> _farmRemaining;

        internal int GetFarmWarehouseUsage(int index)
        {
            RefreshFarms();
            return _farms != null && _farms.Count > 0 && _farmRemaining != null &&
                _farmRemaining.TryGetValue(index, out int remaining) ? FarmWarehouseCapacity - remaining : 0;
        }

        internal FarmReport GetFarmReport(int x, int z)
        {
            if (!IsInBounds(x, z) || _farms == null || !_farms.TryGetValue(BuildingAnchorIndex(x, z), out Farm farm))
                return new FarmReport(0, 0, 0, 0, -1, 0);
            RefreshFarms();
            return farm.Report;
        }
    }
}
