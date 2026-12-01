using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal sealed partial class VehicleSystem
    {
        private enum OutsideTrip { None, MoveIn, Import, Export }

        private readonly OutsideRoute _moveInRoute = new OutsideRoute();
        private readonly OutsideRoute _freightOutsideRoute = new OutsideRoute();
        private readonly HashSet<(int Road, bool Export)> _unreachableOutside = new HashSet<(int, bool)>();
        private int _outsideStreetVersion = -1, _outsideHighwayVersion = -1, _moveInSearches;
        private float _moveInTimer;
        private Func<int, bool> _canDispatchMoveIn;

        private bool PlanOutsideTrip(int lot, bool export, OutsideRoute result, out bool searched)
        {
            searched = false;
            int version = _city.Roads.Version, network = _city.HighwayNetworkVersion;
            if (_outsideStreetVersion != version || _outsideHighwayVersion != network)
            {
                _unreachableOutside.Clear();
                _outsideStreetVersion = version;
                _outsideHighwayVersion = network;
            }

            int road = _city.BuildingAccessRoad(lot / CitySimulation.GridSize, lot % CitySimulation.GridSize);
            if (road < 0 || _unreachableOutside.Contains((road, export))) return false;
            searched = true;
            if (_city.TryFindOutsideRoute(road, export, result)) return true;
            _unreachableOutside.Add((road, export));
            return false;
        }

        private void UpdateMoveInTraffic(float dt)
        {
            if (_city.PendingMoveIns == 0 || _city.ActiveMoveIns >= CitySimulation.MoveInLimit ||
                _city.MapGates.Count == 0 || (_city.DiamondInterchanges.Count == 0 && _city.HighwayRamps.Count == 0) || _vehicles.Count >= MaxVehicles) return;
            _moveInTimer -= dt;
            if (_moveInTimer > 0f) return;
            _moveInTimer = .4f;
            _moveInSearches = 0;
            _canDispatchMoveIn ??= CanDispatchMoveIn;
            if (_city.TryDispatchMoveIn(_canDispatchMoveIn, out int home))
                SpawnOutsideTrip(OutsideTrip.MoveIn, home, default, _moveInRoute);
        }

        private bool CanDispatchMoveIn(int home)
        {
            if (_moveInSearches >= 3) return false;
            bool ready = PlanOutsideTrip(home, false, _moveInRoute, out bool searched);
            if (searched) _moveInSearches++;
            return ready;
        }

        private void SpawnOutsideTrip(OutsideTrip kind, int lot, FreightOrder order, OutsideRoute route)
        {
            Vehicle vehicle = CreateHighwayDriver(default, default, outer: true, route: route.Highway,
                template: kind == OutsideTrip.MoveIn ? VehicleMeshFactory.MovingVan : VehicleMeshFactory.FreightTruck(false));
            if (vehicle == null)
            {
                if (kind == OutsideTrip.MoveIn) _city.FinishMoveIn(lot, false);
                else _city.FreightMissions.RetryOutside(order);
                return;
            }

            var drive = vehicle.Highway;
            drive.Outside = kind;
            drive.OutsideLot = lot;
            drive.Freight = order;
            drive.StreetVersion = _city.Roads.Version;
            drive.StreetStart = route.Road;
            drive.BankHeading = route.BankHeading;
            drive.StreetOffset = route.StreetOffset;
            drive.Streets.AddRange(route.Streets);
            if (kind == OutsideTrip.Export && drive.Streets.Count != 0) StartOutsideStreet(vehicle);
        }

        private void StartOutsideStreet(Vehicle vehicle)
        {
            var drive = vehicle.Highway;
            drive.StreetActive = true;
            drive.Finished = false;
            vehicle.Cell = ToFreightCell(drive.StreetStart);
            vehicle.Route = drive.Streets;
            vehicle.RouteStep = 0;
            vehicle.InDir = drive.Outside == OutsideTrip.Export ? drive.Streets[0] : drive.BankHeading;
            vehicle.EnteredThroughMedian = false;
            vehicle.OnAvenueOverpass = false;
            vehicle.EntryOuter = vehicle.ExitOuter = true;
            vehicle.BusPassRoad = vehicle.NextAvenueExit = vehicle.SignalTurn = vehicle.SignalApproach = -1;
            vehicle.T = .5f;
            SetOutsideStreetHeading(vehicle);
        }

        private void SetOutsideStreetHeading(Vehicle vehicle)
        {
            int step = vehicle.RouteStep;
            vehicle.OutDir = step < vehicle.Route.Count ? vehicle.Route[step] : vehicle.InDir;
            vehicle.SignalTurn = vehicle.SignalApproach = -1;
            PlanAvenueLane(vehicle);
        }

        private void AdvanceOutsideStreet(Vehicle vehicle, float dt)
        {
            var drive = vehicle.Highway;
            bool terminal = vehicle.RouteStep == vehicle.Route.Count;
            var next = vehicle.Cell + Dir2D[vehicle.OutDir];
            float target = terminal ? .5f : 1f;
            if (!terminal && FreightRoadOccupied(next, null, vehicle.OutDir)) target = .76f;
            if (!terminal && HoldsAtSignal(vehicle, next, busesOnly: !_streetEffectsVisible))
                target = Mathf.Min(target, TrafficLightRules.StopProgress);
            float length = VehiclePathLength(vehicle);
            float past = vehicle.T;
            vehicle.T = Mathf.MoveTowards(past, Mathf.Max(past, target), vehicle.Template.Speed * dt / length);
            float traveled = (vehicle.T - past) * length;
            vehicle.CurrentSpeed = dt > 0f ? traveled / dt : 0f;
            vehicle.WheelAngle = Mathf.Repeat(vehicle.WheelAngle + traveled /
                Mathf.Max(vehicle.Template.WheelRadius, .08f) * Mathf.Rad2Deg, 360f);
            if (terminal && vehicle.T >= .5f)
            {
                if (drive.Outside == OutsideTrip.Export)
                {
                    drive.StreetActive = false;
                    drive.StreetPassed = true;
                    vehicle.CurrentSpeed = vehicle.Speed;
                    LocateHighwayDriver(vehicle);
                }
                else FinishOutsideTrip(vehicle, arrived: true);
                return;
            }

            if (vehicle.T < 1f) return;
            vehicle.EnteredThroughMedian = ArrivalAtNextCell(vehicle) == RoadEditRules.ViaMedian;
            vehicle.Cell = next;
            vehicle.OnAvenueOverpass = ApproachesAvenueDeck(vehicle, next);
            vehicle.InDir = vehicle.OutDir;
            vehicle.EntryOuter = vehicle.ExitOuter;
            vehicle.RouteStep++;
            vehicle.T = 0f;
            SetOutsideStreetHeading(vehicle);
        }

        private bool SampleOutsideBank(Vehicle vehicle, out Vector3 position, out Vector3 tangent)
        {
            position = tangent = default;
            var drive = vehicle.Highway;
            bool export = drive.Outside == OutsideTrip.Export;
            if (export ? vehicle.RouteStep != vehicle.Route.Count : vehicle.RouteStep != 0) return false;

            Vector2Int tile = vehicle.Cell;
            int heading = drive.BankHeading;
            var center = new Vector3((tile.x + .5f) * _cellSize, WorldTerrain.SurfaceY(tile.x, tile.y) + .05f,
                (tile.y + .5f) * _cellSize);
            var rampLane = center + Right3D[heading] * (drive.StreetOffset * _cellSize);
            int street = export ? vehicle.InDir : vehicle.OutDir;
            Vector2Int neighbor = tile + Dir2D[street] * (export ? -1 : 1);
            float offset = GridLaneOffset(vehicle, neighbor, street, entering: export);
            var streetLane = center + Dir3D[street] * ((export ? -.5f : .5f) * _cellSize) +
                Right3D[street] * (offset * _cellSize);

            var a = export ? streetLane : rampLane;
            var d = export ? rampLane : streetLane;
            var b = a + Dir3D[export ? street : heading] * (.16f * _cellSize);
            var c = d - Dir3D[export ? heading : street] * (.16f * _cellSize);
            float t = Mathf.Clamp01(export ? 2f * vehicle.T : 2f * vehicle.T - 1f), r = 1f - t;
            position = a * (r * r * r) + b * (3f * r * r * t) + c * (3f * r * t * t) + d * (t * t * t);
            tangent = (b - a) * (3f * r * r) + (c - b) * (6f * r * t) + (d - c) * (3f * t * t);
            return true;
        }

        private void SampleOutsideStreet(Vehicle vehicle, out Vector3 position, out Vector3 tangent)
        {
            if (SampleOutsideBank(vehicle, out position, out tangent)) return;
            SampleRoadVehicle(vehicle, out position, out tangent);
            var drive = vehicle.Highway;
            if (drive.Outside == OutsideTrip.Export || vehicle.RouteStep != vehicle.Route.Count) return;
            var lot = ToFreightCell(drive.OutsideLot);
            Vector3 right = Right3D[vehicle.InDir];
            float side = Math.Sign(right.x * (lot.x - vehicle.Cell.x) + right.z * (lot.y - vehicle.Cell.y));
            float t = Mathf.Clamp01(2f * vehicle.T);
            position += right * (side * .20f * _cellSize * t * t * (3f - 2f * t));
        }

        private void AdvanceOutsideHighway(Vehicle vehicle, float dt)
        {
            var drive = vehicle.Highway;
            AdvanceHighwayDriver(vehicle, vehicle.Speed * dt);
            if (!drive.Finished || drive.Outside == OutsideTrip.None) return;
            if (drive.Outside != OutsideTrip.Export && drive.Streets.Count != 0) StartOutsideStreet(vehicle);
            else FinishOutsideTrip(vehicle, arrived: true);
        }

        private bool IsOutsideTripStillValid(Vehicle vehicle)
        {
            var drive = vehicle.Highway;
            if (drive.Outside == OutsideTrip.MoveIn ? !_city.IsActiveMoveIn(drive.OutsideLot) :
                !_city.FreightEndpointsExist(drive.Freight)) return false;
            if (drive.StreetPassed || drive.StreetVersion == _city.Roads.Version) return true;

            drive.StreetVersion = _city.Roads.Version;
            int start = drive.StreetActive ? CitySimulation.CellIndex(vehicle.Cell.x, vehicle.Cell.y) : drive.StreetStart;
            int heading = drive.StreetActive ? VehicleArrival(vehicle) :
                drive.Outside == OutsideTrip.Export ? RoadEditRules.NoHeading : drive.BankHeading;
            int step = drive.StreetActive ? vehicle.RouteStep : 0;
            return IsRoad(start / CitySimulation.GridSize, start % CitySimulation.GridSize) &&
                _city.IsOutsideStreetRouteValid(start, heading, drive.Streets, step);
        }

        private void FinishOutsideTrip(Vehicle vehicle, bool arrived)
        {
            var drive = vehicle.Highway;
            drive.Finished = true;
            drive.Dwell = arrived && drive.Outside != OutsideTrip.Export ? 4f : 0f;
            vehicle.CurrentSpeed = 0f;
            if (drive.Outside == OutsideTrip.MoveIn) _city.FinishMoveIn(drive.OutsideLot, arrived);
            else if (arrived || !_city.IsOutsideFreightEligible(drive.Freight)) _city.FreightMissions.Complete(drive.Freight);
            else _city.FreightMissions.RetryOutside(drive.Freight);
        }

        internal Vector3 PreviewMoveInOnRamp(int home)
        {
            _city.QueueMoveIn(home);
            if (!_city.TryDispatchMoveIn(lot => lot == home && PlanOutsideTrip(lot, false, _moveInRoute, out _), out int lot))
                throw new InvalidOperationException("Move-in preview has no gate-to-home path.");
            SpawnOutsideTrip(OutsideTrip.MoveIn, lot, default, _moveInRoute);
            Vehicle vehicle = _vehicles[_vehicles.Count - 1];
            for (int frame = 0; frame < 1800; frame++)
            {
                AdvanceOutsideHighway(vehicle, .5f);
                var drive = vehicle.Highway;
                if (drive.StreetActive) break;
                var leg = drive.Legs[drive.Leg];
                if (leg.Ramp == null || drive.Distance < leg.Length * .32f) continue;
                SampleVehicle(vehicle, out var position, out _);
                Debug.Log($"XCITY_MOVE_IN_ON_RAMP home={home}");
                return position;
            }
            throw new InvalidOperationException("Move-in preview did not reach the exit ramp.");
        }

        internal Vector3 PreviewOutsideImport()
        {
            Vehicle van = _vehicles[_vehicles.Count - 1];
            for (int frame = 0; frame < 600 && !van.Highway.Finished; frame++)
            {
                if (van.Highway.StreetActive) AdvanceOutsideStreet(van, .4f);
                else AdvanceOutsideHighway(van, .4f);
            }
            if (!van.Highway.Finished || _city.ActiveMoveIns != 0 || _city.PendingMoveIns != 0)
                throw new InvalidOperationException("Moving van did not finish its local street route.");

            _freightSearches = 0;
            if (!_city.FreightMissions.TryDispatch(order => order.IsOffMap && !order.IsOutsideExport &&
                CanDispatchFreight(order), out var delivery))
                throw new InvalidOperationException("Outside import preview has no gate-to-market path.");
            SpawnOutsideTrip(OutsideTrip.Import, delivery.Destination, delivery, _freightOutsideRoute);
            Vehicle truck = _vehicles[_vehicles.Count - 1];
            for (int frame = 0; frame < 1800 && !truck.Highway.Finished; frame++)
            {
                if (truck.Highway.StreetActive) AdvanceOutsideStreet(truck, .5f);
                else AdvanceOutsideHighway(truck, .5f);
            }
            if (!truck.Highway.Finished || truck.Highway.Dwell <= 0f)
                throw new InvalidOperationException("Outside import preview did not arrive at the market.");
            SampleVehicle(truck, out var position, out _);
            Debug.Log($"XCITY_OUTSIDE_FREIGHT_ARRIVED lot={delivery.Destination}");
            return position;
        }

        internal void RenderOutsidePreview() => RenderVehicles();

        private static string OutsideTripLabel(OutsideTrip trip) => trip switch
        {
            OutsideTrip.MoveIn => UiText.OutsideMovingVan,
            OutsideTrip.Import => UiText.OutsideImportTruck,
            OutsideTrip.Export => UiText.OutsideExportTruck,
            _ => null
        };
    }
}
