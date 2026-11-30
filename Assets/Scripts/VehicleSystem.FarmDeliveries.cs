using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal sealed partial class VehicleSystem
    {
        private readonly Stack<Vehicle> _farmTruckPool = new Stack<Vehicle>(8);
        private int _activeFarmTrucks, _farmTruckLimit = 3, _farmShipmentCursor;
        private long _farmShipmentTick = -1;
        private float _farmTruckTimer;

        internal void SetFarmTruckQuality(int level)
        {
            _farmTruckLimit = level switch { 0 => 2, 1 => 3, 2 => 5, _ => 8 };
            for (int i = _vehicles.Count - 1; i >= 0 && _activeFarmTrucks > _farmTruckLimit; i--)
                if (_vehicles[i].FarmDelivery && !IsFollowed(_vehicles[i])) RemoveVehicleAt(i);
        }

        private void ResetFarmTruckView()
        {
            _farmShipmentCursor = 0;
        }

        private void UpdateFarmTrucks(float dt)
        {
            if (_activeFarmTrucks > 0)
                for (int i = _vehicles.Count - 1; i >= 0; i--)
                {
                    var vehicle = _vehicles[i];
                    if (!vehicle.FarmDelivery || (vehicle.FarmRoadVersion == _city.Roads.Version &&
                        _city.FarmShipmentEndpointsExist(vehicle.FarmWarehouse, vehicle.FarmMarket))) continue;
                    if (IsFollowed(vehicle) && IsRoad(vehicle.Cell.x, vehicle.Cell.y)) ContinueFollowedTrip(vehicle);
                    else RemoveVehicleAt(i);
                }
            if (dt <= 0f || _activeFarmTrucks >= _farmTruckLimit || _vehicles.Count >= MaxVehicles ||
                _city.FarmShipmentRoadVersion != _city.Roads.Version) return;
            var shipments = _city.FarmShipments;
            if (shipments == null || shipments.Count == 0) return;
            if (_farmShipmentTick != _city.TickCount)
            {
                _farmShipmentTick = _city.TickCount;
                _farmShipmentCursor = 0;
            }
            _farmTruckTimer = Mathf.Max(0f, _farmTruckTimer - dt);
            if (_farmTruckTimer > 0f) return;
            while (_farmShipmentCursor < shipments.Count)
            {
                var shipment = shipments[_farmShipmentCursor++];
                if (!TrySpawnFarmTruck(shipment)) continue;
                _farmTruckTimer = .25f;
                break;
            }
        }

        private bool TrySpawnFarmTruck(FarmShipment shipment)
        {
            if (_vehicles.Count >= MaxVehicles || _activeFarmTrucks >= _farmTruckLimit ||
                shipment.Directions.Count == 0 || !_city.FarmShipmentEndpointsExist(shipment.Warehouse, shipment.Market))
                return false;
            var cell = new Vector2Int(shipment.Road / CitySimulation.GridSize, shipment.Road % CitySimulation.GridSize);
            if (!_view.Contains(cell.x, cell.y) || !IsRoad(cell.x, cell.y)) return false;
            foreach (var active in _vehicles)
                if (active.Cell == cell) return false;

            Vehicle truck = _farmTruckPool.Count == 0 ? new Vehicle() : _farmTruckPool.Pop();
            truck.FarmDelivery = true;
            truck.FarmWarehouse = shipment.Warehouse;
            truck.FarmMarket = shipment.Market;
            truck.FarmRoadVersion = _city.FarmShipmentRoadVersion;
            truck.Route = shipment.Directions;
            truck.RouteStep = 0;
            truck.Cell = cell;
            truck.InDir = truck.OutDir = shipment.Directions[0];
            truck.T = .5f;
            truck.WheelAngle = truck.Pitch = truck.Roll = truck.TrailerYaw = truck.Phase = 0f;
            truck.EnteredThroughMedian = truck.EntryOuter = truck.ExitOuter = false;
            truck.BusPassRoad = truck.NextAvenueExit = truck.SignalTurn = truck.SignalApproach = -1;
            truck.Template = VehicleMeshFactory.FarmTruck;
            truck.Speed = truck.CurrentSpeed = truck.Template.Speed;
            truck.Id = ++_nextVehicleId;
            PlanAvenueLane(truck);
            _vehicles.Add(truck);
            _activeFarmTrucks++;
            _topologyDirty = true;
            return true;
        }

        private void ReturnFarmTruck(Vehicle vehicle)
        {
            foreach (var other in _vehicles)
                if (other.BlockedBy == vehicle) other.BlockedBy = null;
            vehicle.Route = null;
            _activeFarmTrucks--;
            _farmTruckPool.Push(vehicle);
        }

        internal bool PreviewFarmTruck(int warehouse, int market)
        {
            var shipments = _city.FarmShipments;
            if (shipments == null) return false;
            foreach (var shipment in shipments)
            {
                if (shipment.Warehouse != warehouse || shipment.Market != market || !TrySpawnFarmTruck(shipment))
                    continue;
                for (int frame = 0; frame < 5; frame++) Update(.1f);
                foreach (var vehicle in _vehicles)
                    if (vehicle.FarmDelivery && vehicle.FarmWarehouse == warehouse && vehicle.FarmMarket == market &&
                        (vehicle.T > .5f || vehicle.RouteStep > 0)) return true;
                return false;
            }
            return false;
        }
    }
}
