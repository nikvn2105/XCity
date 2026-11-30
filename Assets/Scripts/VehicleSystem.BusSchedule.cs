using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal sealed partial class VehicleSystem
    {
        private const float BusDepartureGap = 2.5f;

        private readonly Dictionary<int, (int Depot, int Slot, int VehicleId)> _parkedBuses =
            new Dictionary<int, (int, int, int)>(CitySimulation.MaxBusRoutes);
        private readonly List<int> _retiredBusRoutes = new List<int>(CitySimulation.MaxBusRoutes);
        private bool _busRest;
        private bool _busScheduleInitialized;
        private bool _staggerBusDepartures;
        private float _nextBusDeparture;

        private void UpdateBusSchedule(float dt)
        {
            bool rest = StreetActivity.BusesResting(_clockMinutes);
            if (!_busScheduleInitialized)
            {
                _busScheduleInitialized = true;
                _staggerBusDepartures = _clockMinutes >= StreetActivity.MorningStart && _clockMinutes < 7 * 60;
            }
            if (rest)
            {
                if (!_busRest)
                    foreach (Vehicle bus in _routeVehicles.Values)
                        if (bus.BusPath.LoopStart >= 0) bus.NightReturnRequested = true;
                _nextBusDeparture = 0f;
                _staggerBusDepartures = true;
            }
            else
            {
                if (_nextBusDeparture > 0f) _nextBusDeparture -= dt;
                if (_clockMinutes >= 7 * 60) _staggerBusDepartures = false;
            }
            _busRest = rest;
        }

        private static int DepotSlot(IReadOnlyList<BusRoute> routes, BusRoute target)
        {
            int slot = 0;
            foreach (BusRoute route in routes)
            {
                if (route.Id == target.Id) break;
                if (route.Depot?.Depot == target.Depot.Depot) slot++;
            }
            return slot;
        }

        private void SyncParkedBuses(IReadOnlyList<BusRoute> routes)
        {
            _retiredBusRoutes.Clear();
            foreach (var entry in _parkedBuses)
            {
                BusRoute assigned = null;
                foreach (BusRoute route in routes)
                    if (route.Id == entry.Key)
                    {
                        assigned = route;
                        break;
                    }
                if (assigned?.Depot?.Depot != entry.Value.Depot || DepotSlot(routes, assigned) != entry.Value.Slot)
                    _retiredBusRoutes.Add(entry.Key);
            }
            foreach (int id in _retiredBusRoutes) RemoveParkedBus(id);
        }

        private void ParkBus(int id, int depot, int slot, int vehicleId = 0)
        {
            if (_parkedBuses.ContainsKey(id)) return;
            _parkedBuses.Add(id, (depot, slot, vehicleId));
            _parkedRenderer.Mark(depot);
        }

        private void RemoveParkedBus(int id)
        {
            if (_parkedBuses.Remove(id, out var parked))
                _parkedRenderer.Mark(parked.Depot);
        }

        private void FinishDepotDrive(Vehicle bus, int index)
        {
            int depot = bus.Depot.Depot;
            if (bus.ParkingForNight)
                ParkBus(bus.BusRouteId, depot, bus.DepotSlot, bus.Id);
            RemoveVehicleAt(index, bus.ParkingForNight ? depot : -1, BusPose(depot, bus.DepotSlot));
        }

        private bool FinishVirtualBusAtStop(Vehicle bus, int index)
        {
            if (IsFollowed(bus) || !bus.NightReturnRequested || bus.Depot != null || bus.BusDwell > 0f ||
                bus.BusPath.StopSteps.Length == 0 || bus.NextBusStop != 0 ||
                bus.RouteStep != bus.BusPath.StopSteps[bus.BusPath.StopSteps.Length - 1])
                return false;
            RemoveVehicleAt(index);
            return true;
        }

        private bool ReturnAfterBusLoop(Vehicle bus)
        {
            int road = CitySimulation.CellIndex(bus.Cell.x, bus.Cell.y);
            if (!_city.TryReturnBus(bus.Depot.Depot, bus.Depot.ReturnGate, road, VehicleArrival(bus),
                out _, out int[] directions)) return false;
            bus.NightReturnRequested = false;
            bus.ParkingForNight = true;
            bus.BusDwell = 0f;
            if (directions.Length == 0)
            {
                bus.Drive = DepotDrive.Entering;
                bus.DriveProgress = 0f;
                return true;
            }
            bus.BusPath = BuildReturnPath(road, directions);
            bus.RouteStep = 0;
            bus.OutDir = directions[0];
            return true;
        }

        private static BusPath BuildReturnPath(int start, int[] directions)
        {
            var roads = new int[directions.Length];
            int road = start;
            for (int i = 0; i < directions.Length; i++)
            {
                roads[i] = road;
                road += Dir2D[directions[i]].x * CitySimulation.GridSize + Dir2D[directions[i]].y;
            }
            return new BusPath(roads, directions, Array.Empty<int>(), loopStart: -1);
        }

        private ParkedVehiclePose BusPose(int depot, int slot)
        {
            var (x, z) = BuildingMeshFactory.DepotParkingPosition(slot);
            return LotPose(depot, x, z, reverse: false, VehicleMeshFactory.RouteBus);
        }

        private void AppendParkedBuses(int chunk, Vector3 origin, MeshBuilder mesh)
        {
            foreach (var entry in _parkedBuses)
            {
                var parked = entry.Value;
                if ((parked.VehicleId == 0 || parked.VehicleId != _followedVehicleId) &&
                    ParkedVehicleRenderer.ChunkAt(parked.Depot) == chunk)
                    ParkedVehicleRenderer.Append(mesh, origin, BusPose(parked.Depot, parked.Slot));
            }
        }
    }
}
