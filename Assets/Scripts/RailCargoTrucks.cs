using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal sealed class RailCargoTrucks : IDisposable
    {
        private sealed class Trip
        {
            internal RailShipment Shipment;
            internal Transform Truck;
            internal MeshFilter Filter;
            internal TruckYardUnloader.Job Unloading;
            internal RailYardSlot DropSlot;
            internal int StartRoad;
            internal bool Empty;
            internal readonly List<int> Directions = new List<int>();
            internal int Road, Step, RoadVersion, Goal, GateCell;
            internal float Progress, GateProgress, EmptyWait;
            internal bool LeavingYard;
        }

        private const int MaxTrucks = 20;
        private readonly CitySimulation _city;
        private readonly float _cellSize;
        private readonly Material _material;
        private readonly Transform _parent;
        private readonly List<Trip> _trips = new List<Trip>();
        private readonly List<int> _route = new List<int>();
        private readonly Stack<Trip> _pool = new Stack<Trip>(MaxTrucks);
        private readonly TruckYardUnloader _unloader;
        private readonly Func<int, bool> _trainForkliftBusy;
        private Mesh _mesh, _emptyMesh;
        private float _dispatchTimer;

        internal RailCargoTrucks(CitySimulation city, float cellSize, Material material, Transform parent,
            Func<int, bool> trainForkliftBusy)
        {
            _city = city;
            _cellSize = cellSize;
            _material = material;
            _parent = parent;
            _trainForkliftBusy = trainForkliftBusy;
            _unloader = new TruckYardUnloader(cellSize, material, parent);
        }

        internal bool IsUnloadingAt(int station) => _unloader.Busy(station);

        internal void Update(float dt)
        {
            if (dt <= 0f) return;
            for (int i = _trips.Count - 1; i >= 0; i--)
            {
                Trip trip = _trips[i];
                if (trip.Unloading != null)
                {
                    if (FinishUnloading(trip, dt)) Remove(i);
                    continue;
                }
                if (trip.EmptyWait > 0f)
                {
                    trip.EmptyWait -= dt;
                    if (trip.EmptyWait <= 0f) Remove(i);
                    continue;
                }
                if (trip.RoadVersion != _city.Roads.Version && !Replan(trip))
                {
                    Remove(i);
                    continue;
                }
                if (trip.LeavingYard)
                {
                    trip.GateProgress += dt * 4f / _cellSize;
                    if (trip.GateProgress < 1f)
                    {
                        PlaceGate(trip, leaving: true);
                        continue;
                    }
                    trip.LeavingYard = false;
                    trip.GateProgress = 0f;
                }
                trip.Progress += dt * 4.5f / _cellSize;
                while (trip.Progress >= 1f && trip.Step < trip.Directions.Count)
                {
                    trip.Progress -= 1f;
                    trip.Road += RailGraph.Step(trip.Directions[trip.Step++], CitySimulation.GridSize);
                    if (trip.Shipment.portOrigin && trip.Shipment.phase == RailShipmentPhase.TruckToOrigin)
                        trip.Shipment.firstRoad = trip.Road;
                }
                if (trip.Step == trip.Directions.Count)
                {
                    if (!trip.Empty && trip.Shipment.phase == RailShipmentPhase.TruckToOrigin)
                    {
                        if (trip.GateCell != trip.Goal && trip.GateProgress < 1f)
                        {
                            trip.GateProgress = Mathf.Min(1f, trip.GateProgress + dt * 4f / _cellSize);
                            PlaceGate(trip, leaving: false);
                            if (trip.GateProgress < 1f) continue;
                        }
                        if (TryStartUnloading(trip)) continue;
                    }
                    if (!trip.Empty) _city.RailTruckArrived(trip.Shipment);
                    Remove(i);
                }
                else Place(trip);
            }

            _dispatchTimer -= dt;
            if (_dispatchTimer > 0f || _trips.Count >= MaxTrucks) return;
            _dispatchTimer = .30f;
            var pending = _city.RailShipments;
            for (int i = 0; i < pending.Count; i++)
            {
                RailShipment item = pending[i];
                if (item.phase is not (RailShipmentPhase.TruckToOrigin or RailShipmentPhase.AtDestination or RailShipmentPhase.TruckToShop) ||
                    _trips.Exists(t => t.Shipment == item)) continue;
                bool collecting = item.phase == RailShipmentPhase.TruckToOrigin;
                int gate = _city.RailStationRoad(collecting ? item.origin : item.destination);
                bool loadingAtPort = collecting && item.portOrigin && !item.portPickedUp;
                int start = loadingAtPort ? _city.CargoPortRoad(item.factory) : collecting ? item.firstRoad : gate;
                int goal = collecting ? gate : item.lastRoad;
                if (_trips.Exists(t => t.Road == start && t.Progress < .8f)) continue;
                if (!(collecting ? ArrivalPath(item.origin, start, out goal, _route) : Path(start, goal, _route)))
                {
                    if (!collecting || !item.portOrigin || loadingAtPort) continue;
                    start = _city.CargoPortRoad(item.factory);
                    if (_trips.Exists(t => t.Road == start && t.Progress < .8f) ||
                        !ArrivalPath(item.origin, start, out goal, _route)) continue;
                }
                if (collecting) gate = goal;
                if (loadingAtPort && !_city.StartPortRailPickup(item)) continue;
                if (collecting && item.portOrigin) item.firstRoad = start;
                if (!collecting && !_city.StartRailPickup(item)) continue;
                int gateCell = _city.RailStationGateCell(collecting ? item.origin : item.destination, gate);
                Trip trip = _pool.Count == 0 ? CreateTrip() : _pool.Pop();
                trip.Shipment = item;
                trip.Road = trip.StartRoad = start;
                trip.Goal = goal;
                trip.RoadVersion = _city.Roads.Version;
                trip.GateCell = gateCell;
                trip.LeavingYard = !collecting && gateCell != gate;
                trip.Progress = trip.GateProgress = trip.EmptyWait = 0f;
                trip.Step = 0;
                trip.Empty = false;
                trip.Filter.sharedMesh = _mesh ??= VehicleSystem.CreateFreightMesh(VehicleMeshFactory.FreightTruck(true));
                trip.Directions.Clear();
                trip.Directions.AddRange(_route);
                _trips.Add(trip);
                trip.Truck.gameObject.SetActive(true);
                if (trip.LeavingYard) PlaceGate(trip, leaving: true);
                else if (trip.Directions.Count > 0) Place(trip);
                else PlaceAtRoad(trip);
                return;
            }
        }

        private Trip CreateTrip()
        {
            var truck = new GameObject("Rail container truck");
            truck.transform.SetParent(_parent, false);
            var filter = truck.AddComponent<MeshFilter>();
            truck.AddComponent<MeshRenderer>().sharedMaterial = _material;
            return new Trip { Truck = truck.transform, Filter = filter };
        }

        private bool TryStartUnloading(Trip trip)
        {
            int station = trip.Shipment.origin;
            if (_unloader.Busy(station) || _trainForkliftBusy(station)) return true;
            if (!_city.TryRailYardSlot(station, _city.RailYardInventory(station).Stock, out trip.DropSlot)) return false;
            Vector3 drop = IntermodalContainerMesh.YardPosition(trip.DropSlot, _cellSize, port: false);
            trip.Unloading = _unloader.Start(station, trip.Truck, drop);
            return true;
        }

        private bool FinishUnloading(Trip trip, float dt)
        {
            var job = trip.Unloading;
            int station = trip.Shipment.origin;
            if (trip.Shipment.phase != RailShipmentPhase.TruckToOrigin ||
                !_city.RailYardOwnsSlot(station, trip.DropSlot)) return true;
            if (trip.RoadVersion != _city.Roads.Version)
            {
                if (_city.RailYardRoad(station) != trip.Goal && _city.RailStationRoad(station) != trip.Goal) return true;
                trip.RoadVersion = _city.Roads.Version;
            }
            _unloader.Update(job, dt, visible: true);
            if (job.Transfer.Holder == RailContainerHolder.Forklift)
                trip.Filter.sharedMesh = _emptyMesh ??= VehicleSystem.CreateFreightMesh(VehicleMeshFactory.EmptyContainerTruck);
            if (job.Transfer.Stage != RailForkliftStage.Place) return false;
            _city.RailTruckArrived(trip.Shipment);
            bool stored = trip.Shipment.phase == RailShipmentPhase.Waiting;
            _unloader.Finish(job, stored);
            trip.Unloading = null;
            if (!stored) return true;

            trip.Empty = true;
            trip.Goal = trip.StartRoad;
            trip.LeavingYard = trip.GateCell != trip.Road;
            trip.Progress = trip.GateProgress = 0f;
            if (!Replan(trip) || trip.Directions.Count == 0) trip.EmptyWait = 1f;
            return false;
        }

        private void PlaceAtRoad(Trip trip)
        {
            int exits = (int)_city.Roads.GetVehicleExits(trip.Road / CitySimulation.GridSize, trip.Road % CitySimulation.GridSize);
            int direction = 3;
            for (int i = 0; i < 4; i++)
                if ((exits & (1 << i)) != 0) { direction = i; break; }
            Vector3 heading = RailAlignment.Direction(direction);
            Vector3 center = CellCenter(trip.Road) + Vector3.Cross(Vector3.up, heading) * (.18f * _cellSize);
            trip.Truck.SetPositionAndRotation(center, Quaternion.LookRotation(heading));
        }

        private Vector3 CellCenter(int tile)
        {
            int x = tile / CitySimulation.GridSize, z = tile % CitySimulation.GridSize;
            return new Vector3((x + .5f) * _cellSize, WorldTerrain.SurfaceY(x, z) + .055f, (z + .5f) * _cellSize);
        }

        private bool Replan(Trip trip)
        {
            if (!trip.Empty && trip.Shipment.phase == RailShipmentPhase.TruckToOrigin)
            {
                if (!ArrivalPath(trip.Shipment.origin, trip.Road, out trip.Goal, trip.Directions)) return false;
                trip.GateCell = _city.RailStationGateCell(trip.Shipment.origin, trip.Goal);
            }
            else if (!Path(trip.Road, trip.Goal, trip.Directions)) return false;
            trip.Step = 0;
            trip.RoadVersion = _city.Roads.Version;
            return true;
        }

        private bool ArrivalPath(int station, int start, out int goal, List<int> route)
        {
            goal = _city.RailYardRoad(station);
            if (Path(start, goal, route)) return true;
            goal = _city.RailStationRoad(station);
            return Path(start, goal, route);
        }

        private bool Path(int start, int goal, List<int> route)
        {
            route.Clear();
            if (start < 0 || goal < 0) return false;
            int x = start / CitySimulation.GridSize, z = start % CitySimulation.GridSize;
            int gx = goal / CitySimulation.GridSize, gz = goal % CitySimulation.GridSize;
            if (_city.GetCell(x, z).Type != CellType.Road || _city.GetCell(gx, gz).Type != CellType.Road) return false;
            return start == goal || _city.Roads.TryFindPath(x, z, gx, gz, route, 4096);
        }

        private void Place(Trip trip)
        {
            int x = trip.Road / CitySimulation.GridSize, z = trip.Road % CitySimulation.GridSize;
            Vector3 heading = RailAlignment.Direction(trip.Directions[trip.Step]);
            Vector3 right = new Vector3(heading.z, 0f, -heading.x);
            Vector3 world = new Vector3((x + .5f) * _cellSize, .055f, (z + .5f) * _cellSize) +
                (heading * trip.Progress + right * .18f) * _cellSize;
            world.y += _city.RoadSurfaceY(world.x, world.z, _cellSize);
            trip.Truck.SetPositionAndRotation(world, Quaternion.LookRotation(heading));
        }

        private void PlaceGate(Trip trip, bool leaving)
        {
            Vector3 road = Center(trip.Road), yard = Center(trip.GateCell);
            CellType type = _city.GetCell(trip.GateCell / CitySimulation.GridSize, trip.GateCell % CitySimulation.GridSize).Type;
            // Stay outside the station canopy when its entrance is the only road connection.
            if (type != CellType.RailYard) yard = Vector3.Lerp(road, yard, .24f);
            Vector3 direction = leaving ? road - yard : yard - road;
            if (direction.sqrMagnitude <= .01f) return;
            Vector3 position = leaving ? Vector3.Lerp(yard, road, trip.GateProgress) :
                Vector3.Lerp(road, yard, trip.GateProgress);
            position.y = WorldTerrain.SurfaceY(position.x, position.z, _cellSize) + .055f;
            trip.Truck.SetPositionAndRotation(position, Quaternion.LookRotation(direction));

            Vector3 Center(int tile) => new Vector3((tile / CitySimulation.GridSize + .5f) * _cellSize, 0f,
                (tile % CitySimulation.GridSize + .5f) * _cellSize);
        }

#if XCITY_CAPTURE_PREVIEW
        internal Vector3 PreviewUnloadingPhase(int station, RailContainerHolder holder)
        {
            for (int frame = 0; frame < 800; frame++)
            {
                Update(.05f);
                foreach (var trip in _trips)
                {
                    if (trip.Shipment.origin != station) continue;
                    if (holder == RailContainerHolder.Yard && trip.Empty && trip.Filter.sharedMesh == _emptyMesh)
                        return (trip.Truck.position + IntermodalContainerMesh.YardPosition(trip.DropSlot, _cellSize, port: false)) * .5f;
                    var job = trip.Unloading;
                    if (job == null || job.Transfer.Holder != holder) continue;
                    if (holder == RailContainerHolder.Truck && trip.Filter.sharedMesh == _mesh)
                        return (trip.Truck.position + job.Drop) * .5f;
                    if (holder == RailContainerHolder.Forklift && job.Transfer.Stage == RailForkliftStage.Carry &&
                        job.Transfer.Progress > .35f && trip.Filter.sharedMesh == _emptyMesh)
                    {
                        IntermodalContainerMesh.VerifySize(job.Cargo, "rail truck forklift");
                        return (trip.Truck.position + job.Cargo.position) * .5f;
                    }
                }
            }
            throw new InvalidOperationException("The station truck did not reach " + holder);
        }
#endif

        private void Remove(int index)
        {
            Trip trip = _trips[index];
            if (trip.Unloading != null)
            {
                _unloader.Finish(trip.Unloading, applied: false);
                trip.Unloading = null;
            }
            trip.Truck.gameObject.SetActive(false);
            _trips.RemoveAt(index);
            _pool.Push(trip);
        }

        public void Dispose()
        {
            for (int i = _trips.Count - 1; i >= 0; i--) Remove(i);
            foreach (var trip in _pool) UnityEngine.Object.Destroy(trip.Truck.gameObject);
            _unloader.Dispose();
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_emptyMesh != null) UnityEngine.Object.Destroy(_emptyMesh);
        }
    }
}
