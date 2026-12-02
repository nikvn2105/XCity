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
        private long _riceShownTick = -1;
        private int _riceShownEndpoints = -1;
        private readonly Vehicle _ricePoseProbe = new Vehicle();

        internal void SetFarmTruckQuality(int level)
        {
            _riceShownTick = -1;
            _farmTruckLimit = level switch { 0 => 2, 1 => 3, 2 => 5, _ => 8 };
            for (int i = _vehicles.Count - 1; i >= 0 && _activeFarmTrucks > _farmTruckLimit; i--)
                if (_vehicles[i].FarmDelivery && !IsFollowed(_vehicles[i])) RemoveVehicleAt(i);
        }

        private void ResetFarmTruckView()
        {
            _farmShipmentCursor = 0;
            _riceShownTick = -1;
        }

        private void UpdateFarmTrucks(float dt)
        {
            SyncRiceTrucks();
            if (_activeFarmTrucks > 0)
                for (int i = _vehicles.Count - 1; i >= 0; i--)
                {
                    var vehicle = _vehicles[i];
                    if (!vehicle.FarmDelivery || vehicle.RiceTrip != null || (vehicle.FarmRoadVersion == _city.Roads.Version &&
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
            if (shipment.Simulated || _vehicles.Count >= MaxVehicles || _activeFarmTrucks >= _farmTruckLimit ||
                shipment.Directions.Count == 0 || !_city.FarmShipmentEndpointsExist(shipment.Warehouse, shipment.Market))
                return false;
            var cell = new Vector2Int(shipment.Road / CitySimulation.GridSize, shipment.Road % CitySimulation.GridSize);
            if (!_view.Contains(cell.x, cell.y) || !IsRoad(cell.x, cell.y)) return false;
            if (IsSpawnOccupied(cell)) return false;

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
            vehicle.RiceTrip = null;
            vehicle.RiceTripLabel = null;
            _activeFarmTrucks--;
            _farmTruckPool.Push(vehicle);
        }

        private void SyncRiceTrucks()
        {
            if (_riceShownTick == _city.TickCount && _riceShownEndpoints == _city.FarmDeliveryEndpointVersion) return;
            _riceShownTick = _city.TickCount;
            _riceShownEndpoints = _city.FarmDeliveryEndpointVersion;
            var trips = _city.RiceTrucks;
            for (int i = _vehicles.Count - 1; i >= 0; i--)
            {
                var vehicle = _vehicles[i];
                if (vehicle.RiceTrip == null) continue;
                int origin = vehicle.RiceTrip.State.origin;
                if (trips == null || !trips.TryGetValue(origin, out var active) || active != vehicle.RiceTrip)
                {
                    RemoveVehicleAt(i);
                    continue;
                }
                SetRiceVehicleCell(vehicle, active);
                if (!_view.Contains(vehicle.Cell.x, vehicle.Cell.y) && !IsFollowed(vehicle)) RemoveVehicleAt(i);
            }
            if (trips == null || trips.Count == 0) return;
            foreach (var trip in trips.Values)
            {
                if (_activeFarmTrucks >= _farmTruckLimit || _vehicles.Count >= MaxVehicles) break;
                var cell = RiceRoadCell(trip.State.road);
                if (!_view.Contains(cell.x, cell.y)) continue;
                bool visible = false;
                foreach (var existing in _vehicles)
                    if (existing.RiceTrip == trip) { visible = true; break; }
                if (visible) continue;
                var truck = _farmTruckPool.Count == 0 ? new Vehicle() : _farmTruckPool.Pop();
                truck.RiceTrip = trip;
                truck.FarmDelivery = true;
                truck.Template = VehicleMeshFactory.FarmTruck;
                truck.Id = ++_nextVehicleId;
                truck.Pitch = truck.Roll = truck.Phase = truck.T = truck.WheelAngle = 0f;
                SetRiceVehicleCell(truck, trip);
                _vehicles.Add(truck);
                _activeFarmTrucks++;
                _topologyDirty = true;
            }
        }

        private static Vector2Int RiceRoadCell(int road) => new Vector2Int(road / CitySimulation.GridSize, road % CitySimulation.GridSize);

        private void SetRiceVehicleCell(Vehicle vehicle, RiceTruckTrip trip)
        {
            vehicle.Cell = RiceRoadCell(trip.State.road);
            vehicle.InDir = vehicle.OutDir = Mathf.Max(0, _city.RiceTruckHeading(trip));
            vehicle.CurrentSpeed = trip.PreviousRoad != trip.State.road ? _cellSize / GameClock.TickSeconds : 0f;
            vehicle.RiceTripLabel = UiText.RiceTruckStatus(trip);
            if (trip.PreviousRoad != trip.State.road) vehicle.WheelAngle =
                Mathf.Repeat(vehicle.WheelAngle + _cellSize / Mathf.Max(.08f, vehicle.Template.WheelRadius) * Mathf.Rad2Deg, 360f);
        }

        private void SampleRiceTruck(Vehicle vehicle, out Vector3 pos, out Vector3 tangent)
        {
            var trip = vehicle.RiceTrip;
            var state = trip.State;
            float fraction = Mathf.Clamp01((float)(_city.SignalClock / GameClock.TickSeconds - _city.TickCount));
            int heading = vehicle.InDir;
            if (trip.PreviousRoad != state.road)
            {
                int enter = trip.PreviousHeading >= 0 ? trip.PreviousHeading : heading;
                if (fraction < .5f)
                    SampleRiceRoad(trip, trip.PreviousRoad, trip.Step - 1, enter, heading, .5f + fraction, out pos, out tangent);
                else
                {
                    int exit = trip.Step < trip.Path.Count ? trip.Path[trip.Step] : heading;
                    SampleRiceRoad(trip, state.road, trip.Step, heading, exit, fraction - .5f, out pos, out tangent);
                }
                return;
            }

            SampleRiceRoad(trip, state.road, trip.Step, heading, heading, .5f, out pos, out tangent);
            int dock = state.phase is RiceTruckPhase.Loading or RiceTruckPhase.LeavingMill or RiceTruckPhase.Parking ? state.origin :
                state.phase is RiceTruckPhase.Docking or RiceTruckPhase.Unloading or RiceTruckPhase.LeavingMarket ? state.market : -1;
            if (dock < 0) return;
            var cell = RiceRoadCell(dock);
            var lot = _city.GetBuildingLot(cell.x, cell.y);
            Vector3 bay = new Vector3(Mathf.Clamp(pos.x, (lot.MinX + .3f) * _cellSize, (lot.MaxX + .7f) * _cellSize),
                CityChunkRenderer.LotTopY(cell.x, cell.y), Mathf.Clamp(pos.z, (lot.MinZ + .3f) * _cellSize, (lot.MaxZ + .7f) * _cellSize));
            bool leaving = state.phase is RiceTruckPhase.LeavingMill or RiceTruckPhase.LeavingMarket;
            tangent = leaving ? pos - bay : bay - pos;
            float blend = state.phase is RiceTruckPhase.Loading or RiceTruckPhase.Unloading ? 1f :
                leaving ? 1f - fraction : fraction;
            pos = Vector3.Lerp(pos, bay, Mathf.SmoothStep(0f, 1f, blend));
        }

        private void SampleRiceRoad(RiceTruckTrip trip, int road, int step, int arrival, int exit, float progress, out Vector3 pos, out Vector3 tangent)
        {
            var probe = _ricePoseProbe;
            probe.Cell = RiceRoadCell(road);
            probe.InDir = arrival;
            probe.OutDir = exit;
            probe.T = progress;
            probe.Route = trip.Path;
            probe.RouteStep = Mathf.Max(0, step);
            probe.EntryOuter = true;
            probe.OnAvenueOverpass = arrival == exit && IsRiceAvenueThrough(trip, probe.Cell, step, exit);
            PlanAvenueLane(probe);
            SampleRoadVehicle(probe, out pos, out tangent);
        }

        private bool IsRiceAvenueThrough(RiceTruckTrip trip, Vector2Int cell, int step, int direction)
        {
            if (!_city.TryGetAvenueOverpassProfile(cell.x, cell.y, out _)) return false;
            int at = step;
            var entrance = cell;
            while (at > 0 && at <= trip.Path.Count && trip.Path[at - 1] == direction && step - at < CitySimulation.OverpassLength)
            {
                at--;
                entrance -= Dir2D[direction];
                if (CitySimulation.AvenueOverpassApproach(_city.GetCell(entrance.x, entrance.y), direction))
                    return CitySimulation.FollowsAvenueOverpass(trip.Path, at, direction);
            }
            return false;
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
