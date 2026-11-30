using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal sealed partial class VehicleSystem
    {
        private const int MaxParkedCars = 400 - CitySimulation.MaxBusRoutes;
        private const float ParkingManeuverSeconds = 1.25f;
        private const float MorningCarGap = .8f;

        private readonly struct ParkedCar
        {
            internal readonly int Id;
            internal readonly ParkingSpot Spot;
            internal readonly VehicleTemplate Template;
            internal readonly int ReleaseMinute;

            internal ParkedCar(int id, ParkingSpot spot, VehicleTemplate template, int releaseMinute)
            {
                Id = id;
                Spot = spot;
                Template = template;
                ReleaseMinute = releaseMinute;
            }
        }

        internal event System.Action<int, int> NightLotOccupancyChanged;
        private readonly Dictionary<int, int> _nightLotCounts = new Dictionary<int, int>();
        private readonly List<ParkedCar> _parkedCars = new List<ParkedCar>(MaxParkedCars);
        private readonly HashSet<ParkingSpot> _parkingReservations = new HashSet<ParkingSpot>(MaxParkedCars);
        private readonly List<ParkingSpot> _parkingCandidates = new List<ParkingSpot>(512);
        private ParkedVehicleRenderer _parkedRenderer;
        private float _clockMinutes = 600f;
        private bool _nightParking = true;
        private bool _parkingNeedsValidation;
        private float _nextCarDeparture;
        private int _parkingWindow = -1;
        private bool _streetEffectsVisible;
        private int _previousTerrainVersion = -1;

        internal bool ShowDaytimeParking => !_nightParking ||
            (_clockMinutes >= StreetActivity.MorningEnd && _clockMinutes < StreetActivity.ParkingStart);

        internal bool HasOvernightCars(int x, int z) => _nightLotCounts.ContainsKey(CitySimulation.CellIndex(x, z));

        internal void SyncClock(float minutes) => _clockMinutes = minutes;

        internal void SetNightParking(bool enabled)
        {
            if (_nightParking == enabled) return;
            _nightParking = enabled;
            _parkedRenderer.SetVisible(enabled && _streetEffectsVisible);
            if (enabled) return;
            for (int i = _parkedCars.Count - 1; i >= 0; i--) TakeParkedCar(i);
            foreach (Vehicle vehicle in _vehicles)
            {
                if (!vehicle.Parking.HasValue) continue;
                ReleaseParking(vehicle);
                if (vehicle.ParkingMotion == CarParkingMotion.None) vehicle.Route = null;
            }
        }

        private void OnParkingCellChanged(int x, int z) => _parkingNeedsValidation = true;

        private void UpdateParkedCars(float dt)
        {
            int window = (int)_clockMinutes / StreetActivity.ParkingInterval;
            bool changedWindow = _parkingWindow != window;
            _parkingWindow = window;
            bool goingHome = StreetActivity.CarsGoingHome(_clockMinutes);
            if (_parkingNeedsValidation || _previousTerrainVersion != _city.TerrainVersion)
            {
                bool terrainChanged = _previousTerrainVersion != _city.TerrainVersion;
                _previousTerrainVersion = _city.TerrainVersion;
                _parkingNeedsValidation = false;
                for (int i = _parkedCars.Count - 1; i >= 0; i--)
                {
                    ParkingSpot spot = _parkedCars[i].Spot;
                    if (!ParkingAvailable(spot)) TakeParkedCar(i);
                    else if (terrainChanged) _parkedRenderer.Mark(spot.Cell);
                }
                if (terrainChanged)
                    foreach (var parked in _parkedBuses.Values) _parkedRenderer.Mark(parked.Depot);
            }
            if (dt <= 0f || !_nightParking || goingHome) return;
            if (changedWindow)
            {
                for (int i = _parkedCars.Count - 1; i >= 0; i--)
                {
                    ParkedCar car = _parkedCars[i];
                    if (window * StreetActivity.ParkingInterval < car.ReleaseMinute) continue;
                    int road = ParkingRoad(car.Spot);
                    if (!_streetEffectsVisible || road < 0 || !_view.Contains(road / CitySimulation.GridSize, road % CitySimulation.GridSize))
                        TakeParkedCar(i);
                }
            }
            if (!_streetEffectsVisible) return;
            _nextCarDeparture -= dt;
            if (_nextCarDeparture > 0f || _vehicles.Count >= MaxVehicles) return;
            for (int i = 0; i < _parkedCars.Count; i++)
            {
                ParkedCar car = _parkedCars[i];
                if (window * StreetActivity.ParkingInterval < car.ReleaseMinute) continue;
                int road = ParkingRoad(car.Spot);
                if (road < 0) continue;
                var cell = new Vector2Int(road / CitySimulation.GridSize, road % CitySimulation.GridSize);
                if (!_view.Contains(cell.x, cell.y) || IsSpawnOccupied(cell)) continue;
                var route = PlanTrip(cell);
                int exit = car.Spot.IsLot ? (route != null ? route[0] : ChooseParkingExit(cell)) : car.Spot.Heading;
                if (exit < 0) continue;
                var vehicle = new Vehicle
                {
                    Id = car.Id,
                    Template = car.Template,
                    Speed = car.Template.Speed,
                    Cell = cell,
                    HomeRoad = cell,
                    InDir = exit,
                    OutDir = exit,
                    LeftToWander = 9,
                    ParkingMotion = CarParkingMotion.PullingOut
                };
                // Pull into the curb-side lane before starting a normal commute.
                CaptureParkingManeuver(vehicle, car.Spot);
                if (car.Spot.IsLot) vehicle.Route = route;
                PlanAvenueLane(vehicle);
                TakeParkedCar(i);
                if (IsFollowed(vehicle)) ReleaseStoppedFollowVehicle();
                _vehicles.Add(vehicle);
                _topologyDirty = true;
                _nextCarDeparture = MorningCarGap;
                return;
            }
            // Retry a blocked departure without scanning all parked cars every frame.
            _nextCarDeparture = MorningCarGap;
        }

        private int ChooseParkingExit(Vector2Int cell)
        {
            int exits = (int)_city.Roads.GetVehicleExits(cell.x, cell.y);
            for (int heading = 0; heading < 4; heading++)
                if ((exits & (1 << heading)) != 0) return heading;
            return -1;
        }

        private bool TryPark(Vehicle vehicle)
        {
            if (!_nightParking || !StreetActivity.CarsGoingHome(_clockMinutes) || !vehicle.Template.CanPark ||
                _parkingReservations.Count >= MaxParkedCars || !TryFindHome(vehicle.HomeRoad, vehicle.Cell, out var home))
                return false;

            GatherParking(home);
            _parkingCandidates.Sort();
            var path = vehicle.Route ?? new List<int>(32);
            var spotFrom = vehicle.Cell;
            var departures = _city.Roads.GetVehicleTurns(spotFrom.x, spotFrom.y, VehicleArrival(vehicle));
            foreach (ParkingSpot spot in _parkingCandidates)
            {
                int road = ParkingRoad(spot);
                if (road < 0) continue;
                int x = road / CitySimulation.GridSize, z = road % CitySimulation.GridSize;
                var arrivals = spot.IsLot ? RoadConnections.All : (RoadConnections)(1 << spot.Heading);
                if (!_city.Roads.TryFindPath(spotFrom.x, spotFrom.y, x, z, path, departures, arrivals, 768)) continue;
                if (path.Count == 0 && !spot.IsLot && vehicle.InDir != spot.Heading) continue;

                vehicle.Parking = spot;
                _parkingReservations.Add(spot);
                vehicle.Route = path;
                vehicle.RouteStep = 0;
                if (path.Count > 0) vehicle.OutDir = path[0];
                else StartParking(vehicle);
                return true;
            }
            return false;
        }

        private bool TryFindHome(Vector2Int origin, Vector2Int current, out Vector2Int home)
        {
            Vector2Int homeCandidate = default;
            int best = ParkingSpot.Radius + 1;
            CheckAround(origin);
            if (best > ParkingSpot.Radius && current != origin) CheckAround(current);
            home = homeCandidate;
            return best <= ParkingSpot.Radius;

            void CheckAround(Vector2Int road)
            {
                for (int dx = -ParkingSpot.Radius; dx <= ParkingSpot.Radius; dx++)
                {
                    int limit = ParkingSpot.Radius - Mathf.Abs(dx);
                    for (int dz = -limit; dz <= limit; dz++)
                    {
                        int distance = Mathf.Abs(dx) + Mathf.Abs(dz);
                        if (distance >= best) continue;
                        int x = road.x + dx, z = road.y + dz;
                        if ((uint)x >= CitySimulation.GridSize || (uint)z >= CitySimulation.GridSize) continue;
                        int anchor = _city.BuildingAnchorIndex(x, z);
                        CityCell cell = _city.GetCell(anchor / CitySimulation.GridSize, anchor % CitySimulation.GridSize);
                        if (cell.Type != CellType.Residential || cell.Level == 0) continue;
                        best = distance;
                        homeCandidate = new Vector2Int(x, z);
                    }
                }
            }
        }

        private void GatherParking(Vector2Int home)
        {
            _parkingCandidates.Clear();
            for (int dx = -ParkingSpot.Radius; dx <= ParkingSpot.Radius; dx++)
            {
                int limit = ParkingSpot.Radius - Mathf.Abs(dx);
                for (int dz = -limit; dz <= limit; dz++)
                {
                    int x = home.x + dx, z = home.y + dz;
                    if ((uint)x >= CitySimulation.GridSize || (uint)z >= CitySimulation.GridSize) continue;
                    if (!_view.Contains(x, z)) continue;
                    int cell = CitySimulation.CellIndex(x, z), distance = Mathf.Abs(dx) + Mathf.Abs(dz);
                    int anchor = _city.BuildingAnchorIndex(x, z);
                    if (_city.GetCell(anchor / CitySimulation.GridSize, anchor % CitySimulation.GridSize).Model == BuildingModel.ParkingLot)
                    {
                        // Consider one representative tile per lot, even if its anchor is outside the radius.
                        BuildingLot lot = _city.GetBuildingLot(x, z);
                        if (x == Mathf.Clamp(home.x, lot.MinX, lot.MaxX) && z == Mathf.Clamp(home.y, lot.MinZ, lot.MaxZ))
                            AddFreeSlot(anchor, 0, distance, isLot: true);
                    }
                    else if (CurbAllowed(x, z))
                    {
                        int exits = (int)CurbExits(x, z);
                        for (int direction = 0; direction < 4; direction++)
                            if ((exits & (1 << direction)) != 0 && _city.Roads.HasVehicleApproach(x, z, direction))
                                AddFreeSlot(cell, direction, distance, isLot: false);
                    }
                }
            }
        }

        private void AddFreeSlot(int cell, int direction, int distance, bool isLot)
        {
            if (ParkingSpot.TryFindFree(cell, direction, distance, isLot, _parkingReservations, out var spot))
                _parkingCandidates.Add(spot);
        }

        private bool CurbAllowed(int x, int z)
        {
            CityCell road = _city.GetCell(x, z);
            return road.Type == CellType.Road && ParkingSpot.CurbAllowed(road.RoadType, _city.Roads.IsStraight(x, z),
                road.IsBridge, _city.BusBaySide(x, z, ignoreDisabled: true) != RoadConnections.None,
                _city.HasCrosswalk(x, z), _city.Roads.IsJunction(x, z) || _city.TrafficLightAnchor(x, z) >= 0,
                _city.SegmentAt(x, z) != 0 || _city.RoadCurves.IsJunction(x, z));
        }

        private RoadConnections CurbExits(int x, int z) =>
            _city.Roads.GetVehicleExits(x, z) & ~_city.Roads.OverpassCrossing(x, z);

        private bool ParkingAvailable(ParkingSpot spot) => ParkingRoad(spot) >= 0;

        private int ParkingRoad(ParkingSpot spot)
        {
            int x = spot.Cell / CitySimulation.GridSize, z = spot.Cell % CitySimulation.GridSize;
            if (spot.IsLot)
                return _city.GetCell(x, z).Model == BuildingModel.ParkingLot ? _city.BuildingAccessRoad(x, z) : -1;
            return CurbAllowed(x, z) && ((int)CurbExits(x, z) & (1 << spot.Heading)) != 0 ? spot.Cell : -1;
        }

        private void StartParking(Vehicle vehicle)
        {
            vehicle.OutDir = vehicle.InDir;
            vehicle.ParkingMotion = CarParkingMotion.PullingIn;
            vehicle.T = 0f;
            CaptureParkingManeuver(vehicle, vehicle.Parking.Value);
        }

        private void CaptureParkingManeuver(Vehicle vehicle, ParkingSpot spot)
        {
            vehicle.ParkingPose = CarPose(spot, vehicle.Template);
            vehicle.ParkingProgress = 0f;
        }

        private bool AdvanceParking(Vehicle vehicle, float dt, int index)
        {
            if (vehicle.ParkingMotion == CarParkingMotion.None) return false;
            vehicle.ParkingProgress = Mathf.Min(1f, vehicle.ParkingProgress + dt / ParkingManeuverSeconds);
            if (vehicle.ParkingProgress < 1f) return true;
            if (vehicle.ParkingMotion == CarParkingMotion.PullingOut)
            {
                vehicle.ParkingMotion = CarParkingMotion.None;
                return true;
            }
            if (vehicle.Parking is ParkingSpot spot && ParkingAvailable(spot))
            {
                uint seed = BuildingMeshFactory.Hash(spot.Cell, spot.Slot, spot.Heading + 71);
                int periods = (StreetActivity.MorningEnd - StreetActivity.MorningStart) / StreetActivity.ParkingInterval;
                int release = StreetActivity.MorningStart + (int)(seed % periods) * StreetActivity.ParkingInterval;
                _parkedCars.Add(new ParkedCar(vehicle.Id, spot, vehicle.Template, release));
                ChangeLotOccupancy(spot, 1);
                _parkedRenderer.Mark(spot.Cell);
                vehicle.Parking = null; // The parked car now owns the reservation.
                RemoveVehicleAt(index, spot.Cell, vehicle.ParkingPose);
            }
            else RemoveVehicleAt(index);
            return true;
        }

        private void ReleaseParking(Vehicle vehicle)
        {
            if (!vehicle.Parking.HasValue) return;
            _parkingReservations.Remove(vehicle.Parking.Value);
            vehicle.Parking = null;
        }

        private void TakeParkedCar(int index)
        {
            ParkingSpot spot = _parkedCars[index].Spot;
            _parkingReservations.Remove(spot);
            _parkedCars.RemoveAt(index);
            ChangeLotOccupancy(spot, -1);
            _parkedRenderer.Mark(spot.Cell);
        }

        private void ChangeLotOccupancy(ParkingSpot spot, int delta)
        {
            if (!spot.IsLot) return;
            _nightLotCounts.TryGetValue(spot.Cell, out int before);
            int after = before + delta;
            if (after == 0) _nightLotCounts.Remove(spot.Cell);
            else _nightLotCounts[spot.Cell] = after;
            if (before == 0 || after == 0)
                NightLotOccupancyChanged?.Invoke(spot.Cell / CitySimulation.GridSize, spot.Cell % CitySimulation.GridSize);
        }

        private ParkedVehiclePose CarPose(ParkingSpot spot, VehicleTemplate template)
        {
            int x = spot.Cell / CitySimulation.GridSize, z = spot.Cell % CitySimulation.GridSize;
            if (spot.IsLot)
            {
                var (localX, localZ) = ParkingSpot.LotPosition(spot.Slot);
                return LotPose(spot.Cell, localX, localZ, spot.Slot >= ParkingSpot.SpacesPerRow, template);
            }

            Vector3 pos = new Vector3((x + 0.5f) * _cellSize, 0.05f, (z + 0.5f) * _cellSize);
            Vector3 tangent = Dir3D[spot.Heading];
            pos += Right3D[spot.Heading] * (_cellSize * 0.375f) +
                tangent * (_cellSize * (spot.Slot == 0 ? -0.25f : 0.25f));
            CityChunkRenderer.ApplyRoadGrade(_city, new Vector2Int(x, z), _cellSize, ref pos, ref tangent);
            int turns = spot.Heading switch { 0 => 3, 1 => 1, 2 => 2, _ => 0 };
            return new ParkedVehiclePose(pos, turns, template);
        }

        private ParkedVehiclePose LotPose(int anchor, float x, float z, bool reverse, VehicleTemplate template)
        {
            BuildingLot lot = _city.GetBuildingLot(anchor / CitySimulation.GridSize, anchor % CitySimulation.GridSize);
            CityCell cell = _city.GetCell(anchor / CitySimulation.GridSize, anchor % CitySimulation.GridSize);
            var center = new Vector3((lot.MinX + lot.Width * .5f) * _cellSize,
                lot.SurfaceTop() + CityChunkRenderer.BuildingBase + .06f, (lot.MinZ + lot.Depth * .5f) * _cellSize);
            Vector3 offset = Quaternion.Euler(0f, lot.QuarterTurns * 90f, 0f) *
                new Vector3(x * cell.LotWidth, 0f, z * cell.LotDepth);
            return new ParkedVehiclePose(center + offset, lot.QuarterTurns + (reverse ? 2 : 0), template);
        }

        private void SampleParkingManeuver(Vehicle vehicle, out Vector3 pos, out Vector3 tangent)
        {
            ComputeCurve(vehicle, out Vector3 lane, out _, out _);
            Vector3 roadTangent = Dir3D[vehicle.InDir];
            CityChunkRenderer.ApplyRoadGrade(_city, vehicle.Cell, _cellSize, ref lane, ref roadTangent);
            var pose = vehicle.ParkingPose;
            float t = Mathf.SmoothStep(0f, 1f, vehicle.ParkingProgress);
            Vector3 parkedHeading = Quaternion.Euler(0f, pose.Turns * 90f, 0f) * Vector3.forward;
            if (vehicle.ParkingMotion == CarParkingMotion.PullingIn)
            {
                pos = Vector3.Lerp(lane, pose.Position, t);
                tangent = Vector3.Slerp(roadTangent, parkedHeading, t);
            }
            else
            {
                pos = Vector3.Lerp(pose.Position, lane, t);
                tangent = Vector3.Slerp(parkedHeading, roadTangent, t);
            }
        }

        internal void AppendParkedVehicles(int chunk, Vector3 origin, MeshBuilder mesh)
        {
            foreach (ParkedCar car in _parkedCars)
                if (car.Id != _followedVehicleId && ParkedVehicleRenderer.ChunkAt(car.Spot.Cell) == chunk)
                    ParkedVehicleRenderer.Append(mesh, origin, CarPose(car.Spot, car.Template));
            AppendParkedBuses(chunk, origin, mesh);
        }
    }
}
