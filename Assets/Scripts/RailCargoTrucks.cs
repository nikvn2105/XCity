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
            internal readonly List<int> Directions = new List<int>();
            internal int Road, Step, RoadVersion, Goal, GateCell;
            internal float Progress, GateProgress;
            internal bool LeavingYard;
        }

        private const int MaxTrucks = 20;
        private readonly CitySimulation _city;
        private readonly float _cellSize;
        private readonly Material _material;
        private readonly Transform _parent;
        private readonly List<Trip> _trips = new List<Trip>();
        private readonly List<int> _route = new List<int>();
        private Mesh _mesh;
        private float _dispatchTimer;

        internal RailCargoTrucks(CitySimulation city, float cellSize, Material material, Transform parent)
        {
            _city = city;
            _cellSize = cellSize;
            _material = material;
            _parent = parent;
        }

        internal void Update(float dt)
        {
            if (dt <= 0f) return;
            for (int i = _trips.Count - 1; i >= 0; i--)
            {
                Trip trip = _trips[i];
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
                    if (trip.Shipment.phase == RailShipmentPhase.TruckToOrigin && trip.GateCell != trip.Goal)
                    {
                        trip.GateProgress += dt * 4f / _cellSize;
                        if (trip.GateProgress < 1f)
                        {
                            PlaceGate(trip, leaving: false);
                            continue;
                        }
                    }
                    Remove(i);
                    _city.RailTruckArrived(trip.Shipment);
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
                if (!Path(start, goal, _route))
                {
                    if (!collecting || !item.portOrigin || loadingAtPort) continue;
                    start = _city.CargoPortRoad(item.factory);
                    if (_trips.Exists(t => t.Road == start && t.Progress < .8f) || !Path(start, goal, _route)) continue;
                }
                if (loadingAtPort && !_city.StartPortRailPickup(item)) continue;
                if (collecting && item.portOrigin) item.firstRoad = start;
                if (!collecting && !_city.StartRailPickup(item)) continue;
                int gateCell = _city.RailStationGateCell(collecting ? item.origin : item.destination, gate);
                if (_route.Count == 0 && gateCell == gate)
                {
                    _city.RailTruckArrived(item);
                    return;
                }
                string name = !collecting ? "Rail cargo delivery" : item.portOrigin ? "Port cargo to freight station" : "Rail cargo inbound";
                var truck = new GameObject(name);
                truck.transform.SetParent(_parent, false);
                truck.AddComponent<MeshFilter>().sharedMesh = _mesh ??= BuildMesh();
                truck.AddComponent<MeshRenderer>().sharedMaterial = _material;
                var trip = new Trip
                {
                    Shipment = item, Truck = truck.transform, Road = start,
                    Goal = goal, RoadVersion = _city.Roads.Version, GateCell = gateCell, LeavingYard = !collecting && gateCell != gate
                };
                trip.Directions.AddRange(_route);
                _trips.Add(trip);
                if (trip.LeavingYard || trip.Directions.Count == 0) PlaceGate(trip, trip.LeavingYard);
                else Place(trip);
                return;
            }
        }

        private bool Replan(Trip trip)
        {
            if (trip.Shipment.phase == RailShipmentPhase.TruckToOrigin)
            {
                trip.Goal = _city.RailStationRoad(trip.Shipment.origin);
                if (trip.Goal >= 0) trip.GateCell = _city.RailStationGateCell(trip.Shipment.origin, trip.Goal);
            }
            if (!Path(trip.Road, trip.Goal, trip.Directions)) return false;
            trip.Step = 0;
            trip.RoadVersion = _city.Roads.Version;
            return true;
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
            Vector3 direction = leaving ? road - yard : yard - road;
            if (direction.sqrMagnitude <= .01f) return;
            Vector3 position = leaving ? Vector3.Lerp(yard, road, trip.GateProgress) :
                Vector3.Lerp(road, yard, trip.GateProgress);
            position.y = WorldTerrain.SurfaceY(position.x, position.z, _cellSize) + .055f;
            trip.Truck.SetPositionAndRotation(position, Quaternion.LookRotation(direction));

            Vector3 Center(int tile) => new Vector3((tile / CitySimulation.GridSize + .5f) * _cellSize, 0f,
                (tile % CitySimulation.GridSize + .5f) * _cellSize);
        }

        private static Mesh BuildMesh()
        {
            var model = VehicleMeshFactory.FarmTruck;
            var mesh = new Mesh { name = "Rail container truck", vertices = model.Vertices, normals = model.Normals,
                colors32 = model.Colors, triangles = model.Triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        private void Remove(int index)
        {
            UnityEngine.Object.Destroy(_trips[index].Truck.gameObject);
            _trips.RemoveAt(index);
        }

        public void Dispose()
        {
            for (int i = _trips.Count - 1; i >= 0; i--) Remove(i);
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
        }
    }
}
