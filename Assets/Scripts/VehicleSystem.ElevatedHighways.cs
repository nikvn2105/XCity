using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal sealed partial class VehicleSystem
    {
        private sealed class HighwayDrive
        {
            internal readonly List<HighwayLeg> Legs = new List<HighwayLeg>();
            internal int Leg, Version;
            internal float Distance;
            internal bool Outer, Finished;
        }

        private readonly Stack<Vehicle> _highwayDrivers = new Stack<Vehicle>(8);
        private int _activeHighwayDrivers;
        private readonly List<HighwayLeg> _outboundGateRoute = new List<HighwayLeg>();
        private readonly List<HighwayLeg> _inboundGateRoute = new List<HighwayLeg>();
        private int _gateRouteVersion = -1, _gateTrafficSequence;
        private float _gateDepartureTimer;
        private bool _seededGateTraffic;

        private Vehicle CreateHighwayDriver(RoadPoint start, RoadPoint end, bool outer, List<HighwayLeg> route = null)
        {
            if (_vehicles.Count >= MaxVehicles) return null;
            Vehicle vehicle = _highwayDrivers.Count != 0 ? _highwayDrivers.Pop() : new Vehicle { Highway = new HighwayDrive() };
            HighwayDrive drive = vehicle.Highway;
            if (route != null) drive.Legs.AddRange(route);
            else if (!_city.TryFindHighwayRoute(start, end, drive.Legs))
            {
                _highwayDrivers.Push(vehicle);
                return null;
            }
            drive.Leg = 0;
            drive.Distance = 0f;
            drive.Version = _city.HighwayNetworkVersion;
            drive.Outer = outer;
            drive.Finished = false;
            vehicle.Id = ++_nextVehicleId;
            vehicle.Template = VehicleMeshFactory.PickOrdinary(_rng, VehicleCategory.Residential);
            vehicle.Speed = vehicle.Template.Speed * 1.45f;
            vehicle.CurrentSpeed = vehicle.Speed;
            vehicle.WheelAngle = 0f;
            LocateHighwayDriver(vehicle);
            _vehicles.Add(vehicle);
            _activeHighwayDrivers++;
            _topologyDirty = true;
            return vehicle;
        }

        private void UpdateMapGateTraffic(float dt)
        {
            if (_gateRouteVersion != _city.HighwayNetworkVersion)
            {
                _gateRouteVersion = _city.HighwayNetworkVersion;
                _outboundGateRoute.Clear();
                _inboundGateRoute.Clear();
                foreach (int a in _city.MapGates.Keys)
                {
                    foreach (int b in _city.MapGates.Keys)
                    {
                        if (b <= a) continue;
                        RoadPoint start = _city.MapGates[a].Position, end = _city.MapGates[b].Position;
                        if (_city.TryFindHighwayRoute(start, end, _outboundGateRoute) &&
                            _city.TryFindHighwayRoute(end, start, _inboundGateRoute))
                            break;
                        _outboundGateRoute.Clear();
                    }
                    if (_outboundGateRoute.Count != 0) break;
                }
            }

            if (_outboundGateRoute.Count == 0) return;
            if (!_seededGateTraffic)
            {
                _seededGateTraffic = true;
                SeedGateCarriageway(_outboundGateRoute, .08f);
                SeedGateCarriageway(_inboundGateRoute, .14f);
            }
            _gateDepartureTimer -= dt;
            if (_gateDepartureTimer > 0f || _activeHighwayDrivers >= 16) return;
            _gateDepartureTimer = 7f;
            int sequence = _gateTrafficSequence++;
            var route = (sequence & 1) == 0 ? _outboundGateRoute : _inboundGateRoute;
            CreateHighwayDriver(default, default, (sequence & 2) != 0, route);
        }

        private void SeedGateCarriageway(List<HighwayLeg> route, float offset)
        {
            float length = 0f;
            foreach (var leg in route) length += leg.Length;
            for (int i = 0; i < 4; i++)
            {
                Vehicle vehicle = CreateHighwayDriver(default, default, (i & 1) != 0, route);
                if (vehicle != null) AdvanceHighwayDriver(vehicle, length * (offset + i * .22f));
            }
        }

        private void UpdateHighwayDrives(float dt)
        {
            UpdateMapGateTraffic(dt);
            if (_activeHighwayDrivers == 0) return;
            for (int i = _vehicles.Count - 1; i >= 0; i--)
            {
                Vehicle vehicle = _vehicles[i];
                HighwayDrive drive = vehicle.Highway;
                if (drive == null) continue;
                if (drive.Version != _city.HighwayNetworkVersion)
                {
                    drive.Version = _city.HighwayNetworkVersion;
                    foreach (var leg in drive.Legs)
                    {
                        bool valid = leg.Deck == null
                            ? _city.Highways.TryGetValue(leg.Id, out var geometry) && geometry == leg.Geometry
                            : _city.ElevatedHighways.TryGetValue(leg.Id, out var deck) && deck == leg.Deck;
                        if (valid) continue;
                        drive.Finished = true;
                        vehicle.CurrentSpeed = 0f;
                        break;
                    }
                }
                if (drive.Finished)
                {
                    if (!IsFollowed(vehicle)) RemoveVehicleAt(i);
                    continue;
                }

                AdvanceHighwayDriver(vehicle, vehicle.Speed * dt);
            }
        }

        private void AdvanceHighwayDriver(Vehicle vehicle, float distance)
        {
            var drive = vehicle.Highway;
            drive.Distance += distance;
            while (drive.Distance >= drive.Legs[drive.Leg].Length)
            {
                float length = drive.Legs[drive.Leg].Length;
                if (drive.Leg == drive.Legs.Count - 1)
                {
                    drive.Distance = length;
                    drive.Finished = true;
                    vehicle.CurrentSpeed = 0f;
                    break;
                }
                drive.Distance -= length;
                drive.Leg++;
            }
            vehicle.WheelAngle = Mathf.Repeat(vehicle.WheelAngle + distance /
                Mathf.Max(vehicle.Template.WheelRadius, .08f) * Mathf.Rad2Deg, 360f);
            LocateHighwayDriver(vehicle);
        }

        private void LocateHighwayDriver(Vehicle vehicle)
        {
            SampleHighwayDriver(vehicle, out var p, out var direction);
            vehicle.Cell = new Vector2Int(Mathf.FloorToInt(p.x / _cellSize), Mathf.FloorToInt(p.z / _cellSize));
            vehicle.InDir = vehicle.OutDir = Mathf.Abs(direction.x) > Mathf.Abs(direction.z)
                ? direction.x > 0f ? 1 : 0 : direction.z > 0f ? 3 : 2;
        }

        private void SampleHighwayDriver(Vehicle vehicle, out Vector3 position, out Vector3 tangent)
        {
            var drive = vehicle.Highway;
            RoadPoint point = drive.Legs[drive.Leg].Sample(drive.Distance, drive.Outer,
                out float y, out var bearing, out float grade);
            position = new Vector3(point.X * _cellSize, y + .05f, point.Z * _cellSize);
            tangent = new Vector3(bearing.X, grade, bearing.Z);
        }

        private void ReturnHighwayDriver(Vehicle vehicle)
        {
            vehicle.Highway.Legs.Clear();
            _highwayDrivers.Push(vehicle);
            _activeHighwayDrivers--;
        }

        internal void PreviewMapGateTraffic()
        {
            UpdateHighwayDrives(.1f);
            Update(0f);
            if (_outboundGateRoute.Count == 0 || _inboundGateRoute.Count == 0 || _activeHighwayDrivers < 8)
                throw new System.InvalidOperationException("Starter gates lack bidirectional through traffic.");
            Debug.Log($"XCITY_MAP_GATE_TRAFFIC gates={_city.MapGates.Count} vehicles={_activeHighwayDrivers}");
        }

        internal void PreviewElevatedHighwayTraffic(int id)
        {
            var deck = _city.ElevatedHighways[id];
            var geometry = deck.Geometry;
            for (int side = 0; side < 2; side++)
            for (int lane = 0; lane < 2; lane++)
            {
                var a = geometry.Offset(side, 0f, out _);
                var b = geometry.Offset(1 - side, 0f, out _);
                Vehicle vehicle = CreateHighwayDriver(a, b, lane != 0);
                if (vehicle == null) throw new System.InvalidOperationException("The preview could not route across the elevated highway.");
                AdvanceHighwayDriver(vehicle, deck.Length * (side == 0 ? .29f + lane * .22f : .37f + lane * .20f));
            }
            Update(0f);
            Debug.Log($"XCITY_ELEVATED_HIGHWAY level={deck.Level} piers={deck.Piers.Count} length={deck.Length:F1} traffic=4");
        }
    }
}
