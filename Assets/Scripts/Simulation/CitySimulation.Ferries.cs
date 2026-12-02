using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal struct FerryRouteData
    {
        public int a, b;
    }

    internal sealed class FerryRoute
    {
        internal readonly int A, B;
        internal int[] Path;
        internal int Riders;

        internal FerryRoute(int a, int b, int[] path) { A = a; B = b; Path = path; }
    }

    public sealed partial class CitySimulation
    {
        internal const int FerryCapacity = 60, MaxFerryRoutes = 24;
        private readonly List<FerryRoute> _ferryRoutes = new List<FerryRoute>();
        private readonly Queue<int> _ferryFrontier = new Queue<int>();
        private readonly HashSet<int> _ferryQuays = new HashSet<int>();
        private int _ferryQuayVersion = -1;
        private readonly Dictionary<int, int> _ferryParents = new Dictionary<int, int>();
        private int _ferryMarineVersion = -1, _ferryRoadVersion = -1, _ferryTerrainVersion = -1;
        private int _ferryRouteVersion;
        internal int FerryRouteVersion { get { RefreshFerryRoutes(); return _ferryRouteVersion; } }
        internal IReadOnlyList<FerryRoute> FerryRoutes { get { RefreshFerryRoutes(); return _ferryRoutes; } }

        internal bool IsFerryTerminal(int anchor) => (uint)anchor < GridSize * GridSize &&
            _cells[anchor / GridSize, anchor % GridSize].Model == BuildingModel.FerryTerminal;

        private int FerryBerth(int anchor)
        {
            int x = anchor / GridSize, z = anchor % GridSize;
            var (dx, dz) = RoadGraph.Offset(BuildingFronts[_cells[x, z].LotTurns]);
            return CellIndex(x + dx * 2 + dz, z + dz * 2 - dx);
        }

        internal bool TryPlanFerryRoute(int a, int b, out int[] path)
        {
            path = null;
            if (a == b || !CanUseFerryTerminal(a) || !CanUseFerryTerminal(b)) return false;
            RefreshFerryQuays();

            int start = FerryBerth(a), end = FerryBerth(b);
            if (!IsSeaNavigationCell(start / GridSize, start % GridSize) ||
                !IsSeaNavigationCell(end / GridSize, end % GridSize)) return false;
            _ferryFrontier.Clear();
            _ferryParents.Clear();
            _ferryParents.Add(start, -1);
            _ferryFrontier.Enqueue(start);
            while (_ferryFrontier.Count != 0)
            {
                int current = _ferryFrontier.Dequeue();
                if (current == end)
                {
                    int length = 0;
                    for (int index = end; index >= 0; index = _ferryParents[index]) length++;
                    path = new int[length];
                    for (int index = end; index >= 0; index = _ferryParents[index]) path[--length] = index;
                    return true;
                }

                foreach (RoadConnections side in BuildingFronts)
                {
                    var (dx, dz) = RoadGraph.Offset(side);
                    int x = current / GridSize + dx, z = current % GridSize + dz;
                    int next = CellIndex(x, z);
                    if (_ferryParents.ContainsKey(next) || _ferryQuays.Contains(next) ||
                        !CanSailFerryAcross(current / GridSize, current % GridSize, x, z, side)) continue;
                    _ferryParents.Add(next, current);
                    _ferryFrontier.Enqueue(next);
                }
            }
            return false;
        }

        private bool CanUseFerryTerminal(int anchor)
        {
            if (!IsFerryTerminal(anchor)) return false;
            int x = anchor / GridSize, z = anchor % GridSize;
            BuildingLot lot = GetBuildingLot(x, z);
            return PortRoad(lot) >= 0 &&
                TryPortApproach(x, z, BuildingModel.FerryTerminal, lot.QuarterTurns, false, out _, out _);
        }

        internal const float FerryBridgeClearance = 2.35f;

        private bool CanSailFerryAcross(int fromX, int fromZ, int x, int z, RoadConnections heading)
        {
            if (!IsSeaNavigationCell(x, z)) return false;
            return Open(fromX, fromZ) && Open(x, z);

            bool Open(int tileX, int tileZ) =>
                !TryGetBridgeProfile(tileX, tileZ, out BridgeProfile bridge) ||
            (bridge.Axis & heading) == 0 && bridge.Middle - BridgeProfile.DeckThickness - BridgeProfile.WaterSurface >= FerryBridgeClearance;
        }

        private void RefreshFerryQuays()
        {
            if (_ferryQuayVersion == MarineVersion) return;
            _ferryQuayVersion = MarineVersion;
            _ferryQuays.Clear();
            foreach (int anchor in _marinePorts)
            {
                int x = anchor / GridSize, z = anchor % GridSize;
                CityCell cell = _cells[x, z];
                HarborWater water = PortWater(x, z, cell.Model, cell.LotTurns);
                var (dx, dz) = PortFacing(cell.LotTurns);
                for (int rx = water.MinX; rx <= water.MaxX; rx++)
                for (int rz = water.MinZ; rz <= water.MaxZ; rz++)
                {
                    int depth = (rx - x) * dx + (rz - z) * dz;
                    if (IsInBounds(rx, rz) && (depth == 1 || cell.Model != BuildingModel.FerryTerminal))
                        _ferryQuays.Add(CellIndex(rx, rz));
                }
            }
        }

        internal bool TryCreateFerryRoute(int a, int b)
        {
            if (IsBankrupt || _ferryRoutes.Count >= MaxFerryRoutes) return false;
            foreach (FerryRoute line in FerryRoutes)
                if (line.A == a && line.B == b || line.A == b && line.B == a) return false;
            if (!TryPlanFerryRoute(a, b, out int[] path)) return false;
            _ferryRoutes.Add(new FerryRoute(a, b, path));
            _ferryRouteVersion++;
            return true;
        }

        internal bool TryRemoveFerryRoute(FerryRoute line)
        {
            if (!_ferryRoutes.Remove(line)) return false;
            _ferryRouteVersion++;
            return true;
        }

        private void RefreshFerryRoutes()
        {
            if (_ferryMarineVersion == MarineVersion && _ferryRoadVersion == Roads.TopologyVersion &&
                _ferryTerrainVersion == TerrainVersion) return;
            _ferryMarineVersion = MarineVersion;
            _ferryRoadVersion = Roads.TopologyVersion;
            _ferryTerrainVersion = TerrainVersion;
            foreach (FerryRoute line in _ferryRoutes)
            {
                TryPlanFerryRoute(line.A, line.B, out line.Path);
                if (line.Path == null) line.Riders = 0;
            }
            _ferryRouteVersion++;
        }

        private void AddFerryBudget(ref BudgetReport budget)
        {
            foreach (FerryRoute line in FerryRoutes)
            {
                if (line.Path == null) continue;
                var (homesA, jobsA) = FerryCatchment(line.A, line.B);
                var (homesB, jobsB) = FerryCatchment(line.B, line.A);
                line.Riders = Math.Min(FerryCapacity, Math.Min(homesA / 4, jobsB) + Math.Min(homesB / 4, jobsA));
                budget.FerryFares += line.Riders;
                budget.FerryOperations += 10;
            }
        }

        private (int homes, int jobs) FerryCatchment(int anchor, int other)
        {
            const int radius = 6;
            int homes = 0, jobs = 0;
            int originX = anchor / GridSize, originZ = anchor % GridSize;
            for (int dx = -radius; dx <= radius; dx++)
            for (int dz = -radius; dz <= radius; dz++)
            {
                int x = originX + dx, z = originZ + dz;
                int distance = Math.Abs(dx) + Math.Abs(dz);
                if (distance > radius || !IsInBounds(x, z)) continue;
                int otherDistance = Math.Abs(x - other / GridSize) + Math.Abs(z - other % GridSize);
                if (otherDistance < distance || otherDistance == distance && other < anchor) continue;
                CityCell cell = _cells[x, z];
                if (cell.Type == CellType.Residential) homes += OccupiedResidents(cell);
                if (cell.Type is CellType.Commercial or CellType.Industrial) jobs += ServiceCatalog.Jobs(cell);
            }
            return (homes, jobs);
        }

        private void WriteFerryRoutes(CitySnapshot snapshot)
        {
            snapshot.ferryRoutes = new FerryRouteData[_ferryRoutes.Count];
            for (int i = 0; i < _ferryRoutes.Count; i++)
                snapshot.ferryRoutes[i] = new FerryRouteData { a = _ferryRoutes[i].A, b = _ferryRoutes[i].B };
        }

        private bool RestoreFerryRoutes(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < HarborSchemaVersion || snapshot.ferryRoutes == null) return true;
            if (snapshot.ferryRoutes.Length > MaxFerryRoutes) return false;
            foreach (FerryRouteData saved in snapshot.ferryRoutes)
            {
                if (saved.a == saved.b || (uint)saved.a >= GridSize * GridSize || (uint)saved.b >= GridSize * GridSize)
                    return false;
                foreach (FerryRoute line in _ferryRoutes)
                    if (line.A == saved.a && line.B == saved.b || line.A == saved.b && line.B == saved.a) return false;
                _ferryRoutes.Add(new FerryRoute(saved.a, saved.b, null));
            }
            return true;
        }
    }
}
