using System;
using System.Collections.Generic;

namespace XCity
{
    internal sealed class BusDepotConnection
    {
        internal readonly int Depot, Gate, ReturnGate;
        internal readonly int[] Departure;

        internal BusDepotConnection(int depot, int gate, int returnGate, int[] departure)
        {
            Depot = depot;
            Gate = gate;
            ReturnGate = returnGate;
            Departure = departure;
        }
    }

    public sealed partial class CitySimulation
    {
        internal const int TransportLotsSchemaVersion = 29;
        internal const int BusDepotCost = 1200;
        internal const int BusDepotUpkeep = 20;
        internal const int BusDepotRouteCapacity = 6;
        internal const int ParkingLotCost = 400;
        internal const int ParkingLotUpkeep = 4;
        internal const int ParkingRadius = 6;
        internal const int ParkingTrafficDiscount = 15;
        internal const int ParkingTaxBonus = 5;

        private readonly SortedSet<int> _busDepots = new SortedSet<int>();
        private readonly HashSet<int> _parkingLots = new HashSet<int>();
        internal IEnumerable<int> ParkingLots => _parkingLots;
        private readonly Dictionary<int, ushort> _parkingCoverage = new Dictionary<int, ushort>();
        private readonly List<int> _depotPathScratch = new List<int>();

        internal static bool IsTransportLot(BuildingModel model) =>
            model is BuildingModel.BusDepot or BuildingModel.ParkingLot;

        private void TrackTransportLot(int x, int z, CityCell previous, CityCell current)
        {
            if (previous.Model == current.Model) return;
            int index = CellIndex(x, z);
            if (previous.Model == BuildingModel.BusDepot || current.Model == BuildingModel.BusDepot)
            {
                if (current.Model == BuildingModel.BusDepot)
                {
                    _busDepots.Add(index);
                    foreach (BusRoute route in _busRoutes) route.LegacyDepot = false;
                }
                else _busDepots.Remove(index);
                _busPathsDirty = true;
            }
            if (previous.Model == BuildingModel.ParkingLot)
            {
                _parkingLots.Remove(index);
                StampParking(x, z, previous, -1);
            }
            if (current.Model == BuildingModel.ParkingLot)
            {
                _parkingLots.Add(index);
                StampParking(x, z, current, 1);
            }
        }

        internal bool HasParking(int x, int z) => IsInBounds(x, z) && _parkingCoverage.ContainsKey(CellIndex(x, z));

        private static IEnumerable<int> ParkingArea(BuildingLot lot)
        {
            for (int x = Math.Max(0, lot.MinX - ParkingRadius); x <= Math.Min(GridSize - 1, lot.MaxX + ParkingRadius); x++)
            {
                int remaining = ParkingRadius - Math.Max(0, Math.Max(lot.MinX - x, x - lot.MaxX));
                for (int z = Math.Max(0, lot.MinZ - remaining); z <= Math.Min(GridSize - 1, lot.MaxZ + remaining); z++)
                    yield return CellIndex(x, z);
            }
        }

        private void StampParking(int x, int z, CityCell parking, int delta)
        {
            var lot = new BuildingLot(x, z, new BuildingFootprint(parking.LotWidth, parking.LotDepth), parking.LotTurns);
            foreach (int index in ParkingArea(lot))
            {
                _parkingCoverage.TryGetValue(index, out ushort count);
                if (count + delta == 0) _parkingCoverage.Remove(index);
                else _parkingCoverage[index] = (ushort)(count + delta);
            }
        }

        internal int ParkingEmployment(int x, int z)
        {
            int employment = 0, workplaces = 0;
            foreach (int index in ParkingArea(GetBuildingLot(x, z)))
            {
                CityCell cell = _cells[index / GridSize, index % GridSize];
                if (cell.Type != CellType.Commercial || cell.Level == 0) continue;
                int jobs = ServiceCatalog.Jobs(cell);
                workplaces += jobs;
                employment += jobs * EmploymentAt(index / GridSize, index % GridSize);
            }
            return workplaces == 0 ? 0 : employment / workplaces;
        }

        private IEnumerable<int> DepotRoads(int depot)
        {
            BuildingLot lot = GetBuildingLot(depot / GridSize, depot % GridSize);
            for (int x = lot.MinX; x <= lot.MaxX; x++)
            for (int z = lot.MinZ; z <= lot.MaxZ; z++)
            {
                RoadConnections edge = LotEdgeAccess(lot, x, z);
                if (edge == RoadConnections.None) continue;
                RoadConnections access = Roads.GetAccess(x, z) & edge;
                for (int direction = 0; direction < 4; direction++)
                    if (((int)access & (1 << direction)) != 0)
                        yield return CellIndex(x, z) + BusRoadStep(direction);
            }
        }

        private BusDepotConnection FindDepot(BusPath path, Dictionary<int, int> routesPerDepot)
        {
            BusDepotConnection best = null;
            int bestDistance = int.MaxValue;
            int start = path.Roads[0], firstExit = path.Directions[0];
            int last = path.Roads[path.Roads.Length - 1], lastExit = path.Directions[path.Directions.Length - 1];
            int arrival = Roads.NextArrival(last / GridSize, last % GridSize,
                path.Directions[path.Directions.Length - 2], lastExit);
            RoadConnections arrivals = RoadConnections.None;
            for (int heading = 0; heading < 4; heading++)
                if (((int)Roads.GetVehicleTurns(start / GridSize, start % GridSize, heading) & (1 << firstExit)) != 0)
                    arrivals |= (RoadConnections)(1 << heading);

            foreach (int depot in _busDepots)
            {
                if (routesPerDepot.TryGetValue(depot, out int used) && used >= BusDepotRouteCapacity) continue;
                // A one-way block can have a different entrance and exit.
                int returnGate = -1;
                foreach (int gate in DepotRoads(depot))
                {
                    if (returnGate < 0 && !TryFindDepotReturnGate(depot, start, arrival, gate, out returnGate)) break;
                    int minimumDistance = Math.Abs(gate / GridSize - start / GridSize) + Math.Abs(gate % GridSize - start % GridSize);
                    if (minimumDistance >= bestDistance || !TryDepotLeg(gate, start, RoadEditRules.NoHeading, arrivals) ||
                        _depotPathScratch.Count >= bestDistance) continue;
                    best = new BusDepotConnection(depot, gate, returnGate, _depotPathScratch.ToArray());
                    bestDistance = best.Departure.Length;
                }
            }
            return best;
        }

        internal bool TryReturnBus(int depot, int preferredGate, int road, int arrival, out int gate, out int[] directions)
        {
            directions = null;
            gate = -1;
            if (!_busDepots.Contains(depot) || !IsInBounds(road / GridSize, road % GridSize) ||
                !TryFindDepotReturnGate(depot, road, arrival, preferredGate, out gate))
                return false;
            directions = _depotPathScratch.ToArray();
            return true;
        }

        private bool TryFindDepotReturnGate(int depot, int road, int arrival, int preferredGate, out int gate)
        {
            gate = -1;
            foreach (int entrance in DepotRoads(depot))
            {
                if (entrance != preferredGate || !TryDepotLeg(road, entrance, arrival, RoadConnections.All)) continue;
                gate = entrance;
                return true;
            }
            foreach (int entrance in DepotRoads(depot))
            {
                if (entrance == preferredGate || !TryDepotLeg(road, entrance, arrival, RoadConnections.All)) continue;
                gate = entrance;
                return true;
            }
            return false;
        }

        private bool TryDepotLeg(int from, int to, int arrival, RoadConnections arrivals)
        {
            RoadConnections exits = Roads.GetVehicleTurns(from / GridSize, from % GridSize, arrival);
            return Roads.TryFindPath(from / GridSize, from % GridSize, to / GridSize, to % GridSize,
                _depotPathScratch, exits, arrivals, maxCells: GridSize * GridSize * RoadEditRules.NoHeading);
        }
    }
}
