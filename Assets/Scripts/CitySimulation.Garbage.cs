using System;
using System.Collections.Generic;

namespace XCity
{
    internal static class GarbageCatalog
    {
        public const int MaxRadius = 16;
        public const float IncineratorChimneyHeight = 3.9f;

        public static bool IsFacility(BuildingModel model) =>
            model == BuildingModel.Landfill || NeedsPower(model);

        public static bool NeedsPower(BuildingModel model) =>
            model is BuildingModel.Incinerator or BuildingModel.RecyclingCentre;

        public static (string Name, int Cost, float Height, int Upkeep, int Radius, int Capacity, int Unlock) Get(BuildingModel model) =>
            model switch
            {
                BuildingModel.Landfill => (UiText.Landfill, 450, 1.6f, 18, 12, 120, 0),
                BuildingModel.Incinerator => (UiText.Incinerator, 3200, IncineratorChimneyHeight, 65, MaxRadius, 360, 2000),
                BuildingModel.RecyclingCentre => (UiText.RecyclingCentre, 4000, 2.8f, 70, MaxRadius, 360, 5000),
                _ => default
            };

        public static (CellType Type, string Name, int Cost, float Height, int Seats) Building(BuildingModel model)
        {
            var facility = Get(model);
            return (CellType.CivicService, facility.Name, facility.Cost, facility.Height, 0);
        }
    }

    public sealed partial class CitySimulation
    {
        internal const int GarbageGracePopulation = 300;
        private static readonly (int X, int Z, int Distance)[] GarbageOffsets = CreateGarbageOffsets();

        private readonly SortedSet<int> _garbageFacilities = new SortedSet<int>();
        private readonly List<int> _garbageAssignments = new List<int>();
        private readonly Dictionary<int, int> _garbageUsed = new Dictionary<int, int>();
        private readonly Dictionary<int, (int Pending, bool Blocked)> _garbageRouteReports =
            new Dictionary<int, (int, bool)>();
        private readonly List<int> _garbageReportRoute = new List<int>();
        private readonly Dictionary<int, List<int>> _garbagePickupRoads = new Dictionary<int, List<int>>();
        private readonly List<int> _garbageOutbound = new List<int>(), _garbageReturn = new List<int>();
        private Func<int, bool> _canDriveGarbageRoad;
        private byte[] _garbageDemand;
        private bool[] _garbageServed;
        private bool _garbageDirty = true;
        private int _garbageRoadVersion = -1;
        private bool _garbageTickSnapshot;
        private int _garbageDemandTotal;
        private int _garbageProduced;
        private int _garbageCollected;

        public int GarbageProduced { get { RefreshGarbage(); return _garbageProduced; } }
        public int GarbageCollected { get { RefreshGarbage(); return _garbageCollected; } }

        public bool HasGarbageService(int x, int z)
        {
            if (!IsInBounds(x, z)) return false;
            RefreshGarbage();
            return _garbageServed != null && _garbageServed[CellIndex(x, z)];
        }

        internal bool ProducesGarbage(int x, int z) =>
            IsInBounds(x, z) && _garbageDemand != null && _garbageDemand[CellIndex(x, z)] > 0;

        internal bool NeedsGarbageCollection(int x, int z) =>
            Population >= GarbageGracePopulation && ProducesGarbage(x, z) && !HasGarbageService(x, z);

        internal (int Used, int Capacity) GarbageFacilityAt(int x, int z)
        {
            if (!IsInBounds(x, z)) return default;
            RefreshGarbage();
            int index = CellIndex(x, z);
            _garbageUsed.TryGetValue(index, out int used);
            return (used, UtilityCatalog.Capacity(_cells[x, z]));
        }

        internal (int Pending, bool Blocked) GarbageRouteReport(int facility)
        {
            RefreshGarbage();
            if (_garbageRouteReports.TryGetValue(facility, out var report)) return report;

            int fx = facility / GridSize, fz = facility % GridSize;
            int radius = GarbageCatalog.Get(_cells[fx, fz].Model).Radius;
            int home = GarbageRoad(fx, fz);
            int network = home < 0 ? 0 : _roadComponent[home];
            bool canOperate = network != 0 && GarbageTruckCanOperate(facility);
            if (_garbageDemand != null)
                foreach (var offset in GarbageOffsets)
                {
                    if (offset.Distance > radius * radius) break;
                    int x = fx + offset.X, z = fz + offset.Z;
                    if (!IsInBounds(x, z)) continue;
                    int index = CellIndex(x, z);
                    int demand = _garbageDemand[index];
                    if (demand == 0 || (_garbageServed != null && _garbageServed[index])) continue;
                    report.Pending += demand;
                    if (!canOperate || report.Blocked) continue;
                    int road = GarbageRoad(x, z);
                    report.Blocked = road < 0 || _roadComponent[road] != network ||
                        (road != home && Roads.HasVehicleRestrictions && !TryFindGarbageRoundTrip(home, road));
                }
            if (canOperate && !report.Blocked && _garbageUsed[facility] > 0)
                report.Blocked = !TryPlanGarbageTrip(facility, 0, _garbageReportRoute, out _, out _, out _);
            _garbageRouteReports.Add(facility, report);
            return report;
        }

        internal IEnumerable<int> GarbageFacilities => _garbageFacilities;

        internal int GarbageFleetSize(int facility) =>
            _cells[facility / GridSize, facility % GridSize].Model == BuildingModel.Landfill ? 1 : 2;

        internal bool GarbageTruckCanOperate(int facility)
        {
            int x = facility / GridSize, z = facility % GridSize;
            BuildingModel model = _cells[x, z].Model;
            RefreshPower();
            return GarbageCatalog.IsFacility(model) && GarbageRoad(x, z) >= 0 && _garbageUsed.ContainsKey(facility) &&
                (!GarbageCatalog.NeedsPower(model) || _powered[facility]);
        }

        internal bool TryPlanGarbageTrip(int facility, int rotation, List<int> directions, out int home,
            out int pickupStep, out int secondPickupStep)
        {
            directions.Clear();
            pickupStep = 0;
            secondPickupStep = -1;
            RefreshGarbage();
            home = GarbageRoad(facility / GridSize, facility % GridSize);
            if (home < 0 || !_garbagePickupRoads.TryGetValue(facility, out var roads) || roads.Count == 0) return false;
            int start = rotation % roads.Count;
            for (int i = 0; i < roads.Count; i++)
            {
                int stop = roads[(start + i) % roads.Count];
                if (stop == home)
                {
                    RoadConnections exits = Roads.GetVehicleExits(home / GridSize, home % GridSize);
                    for (int d = 0; d < 4; d++)
                    {
                        if (((int)exits & (1 << d)) == 0) continue;
                        var (dx, dz) = RoadGraph.Offset((RoadConnections)(1 << d));
                        int next = home + dx * GridSize + dz;
                        if (!IsFarmRoad(next) || !FindGarbageRoadPath(next, home, _garbageReturn,
                            Roads.GetVehicleTurns(next / GridSize, next % GridSize, d))) continue;
                        directions.Add(d);
                        directions.AddRange(_garbageReturn);
                        pickupStep = 1;
                        return true;
                    }
                    continue;
                }
                if (!TryFindGarbageRoundTrip(home, stop)) continue;
                directions.AddRange(_garbageOutbound);
                pickupStep = directions.Count;
                directions.AddRange(_garbageReturn);
                if (roads.Count > 1)
                    secondPickupStep = TryAddGarbageStop(home, stop, roads[(start + i + 1) % roads.Count], directions, pickupStep);
                return true;
            }
            return false;
        }

        private int TryAddGarbageStop(int home, int first, int second, List<int> directions, int firstStep)
        {
            if (second == home || second == first) return -1;
            RoadConnections departures = Roads.GetVehicleTurns(first / GridSize, first % GridSize, directions[firstStep - 1]);
            if (!FindGarbageRoadPath(first, second, _garbageOutbound, departures) || _garbageOutbound.Count == 0) return -1;
            int arrival = _garbageOutbound[_garbageOutbound.Count - 1];
            if (!FindGarbageRoadPath(second, home, _garbageReturn, Roads.GetVehicleTurns(second / GridSize, second % GridSize, arrival)) ||
                _garbageReturn.Count == 0) return -1;
            directions.RemoveRange(firstStep, directions.Count - firstStep);
            directions.AddRange(_garbageOutbound);
            int secondStep = directions.Count;
            directions.AddRange(_garbageReturn);
            return secondStep;
        }

        private int GarbageRoad(int x, int z)
        {
            int road = BuildingAccessRoad(x, z);
            return road >= 0 && IsFarmRoad(road) ? road : -1;
        }

        private bool FindGarbageRoadPath(int from, int to, List<int> path, RoadConnections departures = RoadConnections.All) =>
            Roads.TryFindPath(from / GridSize, from % GridSize, to / GridSize, to % GridSize, path,
                departures, RoadConnections.All, 2048, canDrive: _canDriveGarbageRoad ??= IsFarmRoad);

        private bool TryFindGarbageRoundTrip(int from, int to)
        {
            if (!FindGarbageRoadPath(from, to, _garbageOutbound) || _garbageOutbound.Count == 0) return false;
            int arrival = _garbageOutbound[_garbageOutbound.Count - 1];
            return FindGarbageRoadPath(to, from, _garbageReturn, Roads.GetVehicleTurns(to / GridSize, to % GridSize, arrival)) &&
                _garbageReturn.Count != 0;
        }

        private static int GarbageUnits(CityCell cell)
        {
            if (cell.Level == 0) return 0;
            return cell.Type == CellType.Residential
                ? (BuildingCatalog.Residents(cell) + 3) / 4
                : (ServiceCatalog.Jobs(cell) + 2) / 3;
        }

        private void TrackGarbageCell(int index, CityCell previous, CityCell current)
        {
            if (previous.Model != current.Model)
            {
                if (GarbageCatalog.IsFacility(previous.Model))
                {
                    _garbageFacilities.Remove(index);
                    _garbagePickupRoads.Remove(index);
                }
                if (GarbageCatalog.IsFacility(current.Model)) _garbageFacilities.Add(index);
                if (GarbageCatalog.IsFacility(previous.Model) || GarbageCatalog.IsFacility(current.Model))
                    _garbageDirty = true;
            }
            TrackGarbageDemand(index, current);
        }

        private void TrackGarbageDemand(int index, CityCell current)
        {
            int units = PolicyGarbageUnits(index, GarbageUnits(current));
            int previous = _garbageDemand == null ? 0 : _garbageDemand[index];
            if (previous == units) return;
            _garbageDemand ??= new byte[GridSize * GridSize];
            _garbageDemand[index] = (byte)units;
            _garbageDemandTotal += units - previous;
            _garbageDirty = true;
        }

        private void RefreshGarbage()
        {
            ApplyPolicyGarbage();
            // All reads within a tick share one assignment. Growth dirties the following refresh.
            if (_garbageTickSnapshot) return;
            if (_garbageFacilities.Count > 0) RefreshPower();
            if (!_garbageDirty && _garbageRoadVersion == Roads.Version) return;

            _garbageDirty = false;
            _garbageRoadVersion = Roads.Version;
            _garbageProduced = _garbageDemandTotal;
            _garbageCollected = 0;
            foreach (int index in _garbageAssignments) _garbageServed[index] = false;
            _garbageAssignments.Clear();
            _garbageUsed.Clear();
            _garbageRouteReports.Clear();
            foreach (var pickups in _garbagePickupRoads.Values) pickups.Clear();
            if (_garbageProduced == 0 || _garbageFacilities.Count == 0) return;

            _garbageServed ??= new bool[GridSize * GridSize];
            foreach (int facility in _garbageFacilities)
            {
                int fx = facility / GridSize, fz = facility % GridSize;
                CityCell source = _cells[fx, fz];
                BuildingModel model = source.Model;
                if (GarbageCatalog.NeedsPower(model) && !_powered[facility]) continue;
                int facilityRoad = GarbageRoad(fx, fz);
                if (facilityRoad < 0 || _roadComponent[facilityRoad] == 0) continue;
                if (!_garbagePickupRoads.TryGetValue(facility, out var pickups))
                    _garbagePickupRoads.Add(facility, pickups = new List<int>());

                int radius = GarbageCatalog.Get(model).Radius;
                int radiusSquared = radius * radius;
                int capacity = UtilityCatalog.Capacity(source);
                int remaining = capacity;
                foreach (var offset in GarbageOffsets)
                {
                    if (offset.Distance > radiusSquared || remaining == 0) break;
                    int x = fx + offset.X, z = fz + offset.Z;
                    if (!IsInBounds(x, z)) continue;
                    int index = CellIndex(x, z);
                    int demand = _garbageDemand[index];
                    if (demand == 0 || demand > remaining || _garbageServed[index]) continue;
                    int road = GarbageRoad(x, z);
                    if (road < 0 || _roadComponent[road] != _roadComponent[facilityRoad] ||
                        (road != facilityRoad && Roads.HasVehicleRestrictions &&
                            !pickups.Contains(road) && !TryFindGarbageRoundTrip(facilityRoad, road))) continue;

                    _garbageServed[index] = true;
                    _garbageAssignments.Add(index);
                    if (!pickups.Contains(road)) pickups.Add(road);
                    remaining -= demand;
                }
                int used = capacity - remaining;
                _garbageUsed[facility] = used;
                _garbageCollected += used;
            }
        }

        private static (int X, int Z, int Distance)[] CreateGarbageOffsets()
        {
            const int radius = GarbageCatalog.MaxRadius;
            var offsets = new List<(int X, int Z, int Distance)>();
            for (int x = -radius; x <= radius; x++)
            for (int z = -radius; z <= radius; z++)
            {
                int distance = x * x + z * z;
                if (distance <= radius * radius) offsets.Add((x, z, distance));
            }
            offsets.Sort((a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) :
                a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
            return offsets.ToArray();
        }
    }
}
