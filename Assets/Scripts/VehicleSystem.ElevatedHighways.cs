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
            internal OutsideTrip Outside;
            internal FreightOrder Freight;
            internal readonly List<int> Streets = new List<int>();
            internal int OutsideLot, StreetStart, StreetVersion, BankHeading;
            internal bool StreetActive, StreetPassed;
            internal float Dwell, StreetOffset;
        }

        private readonly Stack<Vehicle> _highwayDrivers = new Stack<Vehicle>(8);
        private int _activeHighwayDrivers;
        private readonly List<HighwayLeg> _outboundGateRoute = new List<HighwayLeg>();
        private readonly List<HighwayLeg> _inboundGateRoute = new List<HighwayLeg>();
        private int _gateRouteVersion = -1, _gateTrafficSequence;
        private float _gateDepartureTimer;
        private bool _seededGateTraffic;
        private readonly List<(int Bank, RoadConnections Inward, List<HighwayLeg> Legs)> _junctionTraffic = new List<(int, RoadConnections, List<HighwayLeg>)>();
        private int _junctionRouteVersion = -1, _junctionTrafficIndex;
        private float _junctionDepartureTimer;

        private Vehicle CreateHighwayDriver(RoadPoint start, RoadPoint end, bool outer, List<HighwayLeg> route = null, VehicleTemplate template = null)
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
            drive.Outside = OutsideTrip.None;
            drive.StreetActive = drive.StreetPassed = false;
            drive.Dwell = 0f;
            vehicle.Id = ++_nextVehicleId;
            vehicle.Template = template ?? VehicleMeshFactory.PickOrdinary(_rng, VehicleCategory.Residential);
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

        private void UpdateJunctionTraffic(float dt)
        {
            if (_junctionRouteVersion != _city.HighwayNetworkVersion)
            {
                _junctionRouteVersion = _city.HighwayNetworkVersion;
                _junctionTraffic.Clear();
                foreach (var diamond in _city.DiamondInterchanges.Values)
                {
                    var shape = diamond.Elevated ? _city.ElevatedHighways[diamond.Highway].Geometry : _city.Highways[diamond.Highway];
                    foreach (var ramp in diamond.Ramps)
                    {
                        var endpoint = shape.Offset(ramp.Entrance == ramp.Forward ? 1f : 0f, 0f, out _);
                        var route = new List<HighwayLeg>();
                        int bx = ramp.Bank / CitySimulation.GridSize, bz = ramp.Bank % CitySimulation.GridSize;
                        var inward = RoadCatalog.Direction(System.Math.Sign(diamond.Saved.x - bx), System.Math.Sign(diamond.Saved.z - bz));
                        foreach (var gate in _city.MapGates.Values)
                            if (_city.TryFindDiamondRoute(diamond, ramp, gate.Position, route)) break;
                        if (route.Count != 0 || _city.TryFindDiamondRoute(diamond, ramp, endpoint, route))
                            _junctionTraffic.Add((ramp.Bank, inward, route));
                    }
                }
                foreach (var ramp in _city.HighwayRamps.Values)
                {
                    var saved = ramp.Saved;
                    var shape = saved.elevated ? _city.ElevatedHighways[ramp.Parent].Geometry : _city.Highways[ramp.Parent];
                    var endpoint = shape.Offset(saved.entrance == saved.forward ? 1f : 0f, 0f, out _);
                    var route = new List<HighwayLeg>();
                    foreach (var gate in _city.MapGates.Values)
                        if (_city.TryFindPresetRampRoute(ramp, gate.Position, route)) break;
                    if (route.Count != 0 || _city.TryFindPresetRampRoute(ramp, endpoint, route))
                        _junctionTraffic.Add((saved.road, RoadConnections.None, route));
                }
            }
            if (_junctionTraffic.Count == 0 || _activeHighwayDrivers >= 24) return;
            _junctionDepartureTimer -= dt;
            if (_junctionDepartureTimer > 0f) return;
            _junctionDepartureTimer = 5.5f;
            for (int i = 0; i < _junctionTraffic.Count; i++)
            {
                if (_junctionTrafficIndex >= _junctionTraffic.Count) _junctionTrafficIndex = 0;
                var route = _junctionTraffic[_junctionTrafficIndex++];
                int x = route.Bank / CitySimulation.GridSize, z = route.Bank % CitySimulation.GridSize;
                if (!_view.Contains(x, z) || (_city.Roads.GetConnections(x, z) & ~route.Inward) == RoadConnections.None)
                    continue;
                CreateHighwayDriver(default, default, true, route.Legs);
                break;
            }
        }

        private void UpdateHighwayDrives(float dt)
        {
            UpdateMapGateTraffic(dt);
            UpdateJunctionTraffic(dt);
            if (_activeHighwayDrivers == 0)
            {
                UpdateMoveInTraffic(dt);
                return;
            }
            for (int i = _vehicles.Count - 1; i >= 0; i--)
            {
                Vehicle vehicle = _vehicles[i];
                HighwayDrive drive = vehicle.Highway;
                if (drive == null) continue;
                if (drive.Finished)
                {
                    drive.Dwell -= dt;
                    if (drive.Dwell <= 0f && !IsFollowed(vehicle)) RemoveVehicleAt(i);
                    continue;
                }
                if (drive.Outside != OutsideTrip.None && !IsOutsideTripStillValid(vehicle))
                {
                    FinishOutsideTrip(vehicle, arrived: false);
                    continue;
                }
                if (drive.Version != _city.HighwayNetworkVersion &&
                    !(drive.StreetActive && drive.Outside is OutsideTrip.MoveIn or OutsideTrip.Import))
                {
                    drive.Version = _city.HighwayNetworkVersion;
                    foreach (var leg in drive.Legs)
                    {
                        if (HighwayLegStillExists(leg)) continue;
                        if (drive.Outside != OutsideTrip.None) FinishOutsideTrip(vehicle, arrived: false);
                        else
                        {
                            drive.Finished = true;
                            vehicle.CurrentSpeed = 0f;
                        }
                        break;
                    }
                }
                if (drive.Finished) continue;
                if (drive.StreetActive)
                {
                    AdvanceOutsideStreet(vehicle, dt);
                    continue;
                }
                AdvanceOutsideHighway(vehicle, dt);
            }
            UpdateMoveInTraffic(dt);
        }

        private bool HighwayLegStillExists(HighwayLeg leg)
        {
            if (leg.Preset != null)
                return _city.HighwayRamps.TryGetValue(leg.Preset.Saved.attachment, out var preset) && preset == leg.Preset;
            if (leg.Diamond != null)
                return _city.DiamondAt(leg.Diamond.Saved.x, leg.Diamond.Saved.z) == leg.Diamond;
            return leg.Deck == null
                ? _city.Highways.TryGetValue(leg.Id, out var geometry) && geometry == leg.Geometry
                : _city.ElevatedHighways.TryGetValue(leg.Id, out var deck) && deck == leg.Deck;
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
            if (drive.StreetActive)
            {
                SampleOutsideStreet(vehicle, out position, out tangent);
                return;
            }
            RoadPoint point = drive.Legs[drive.Leg].Sample(drive.Distance, drive.Outer,
                out float y, out var bearing, out float grade);
            position = new Vector3(point.X * _cellSize, y + .05f, point.Z * _cellSize);
            tangent = new Vector3(bearing.X, grade, bearing.Z);
        }

        private void ReturnHighwayDriver(Vehicle vehicle)
        {
            if (vehicle.Highway.Outside != OutsideTrip.None && !vehicle.Highway.Finished)
                FinishOutsideTrip(vehicle, arrived: false);
            vehicle.Highway.Legs.Clear();
            vehicle.Highway.Streets.Clear();
            vehicle.Route = null;
            _highwayDrivers.Push(vehicle);
            _activeHighwayDrivers--;
        }

        internal void PreviewDiamondTraffic(DiamondInterchange diamond)
        {
            var shape = diamond.Elevated ? _city.ElevatedHighways[diamond.Highway].Geometry : _city.Highways[diamond.Highway];
            var route = new List<HighwayLeg>();
            foreach (var ramp in diamond.Ramps)
            {
                var endpoint = shape.Offset(ramp.Entrance == ramp.Forward ? 1f : 0f, 0f, out _);
                if (!_city.TryFindDiamondRoute(diamond, ramp, endpoint, route))
                    throw new System.InvalidOperationException("Diamond interchange branch is not connected.");
                var vehicle = CreateHighwayDriver(default, default, true, route);
                if (vehicle == null) throw new System.InvalidOperationException("Could not stage diamond traffic.");
                AdvanceHighwayDriver(vehicle, (ramp.Entrance ? 0f : route[0].Length) + ramp.Length * .45f);
            }
            Update(0f);
            Debug.Log("XCITY_DIAMOND_PREVIEW traffic=4");
        }

        internal void PreviewPresetRampTraffic(HighwayRamp ramp)
        {
            var saved = ramp.Saved;
            var geometry = saved.elevated ? _city.ElevatedHighways[ramp.Parent].Geometry : _city.Highways[ramp.Parent];
            var endpoint = geometry.Offset(saved.entrance == saved.forward ? 1f : 0f, 0f, out _);
            var route = new List<HighwayLeg>();
            if (!_city.TryFindPresetRampRoute(ramp, endpoint, route))
                throw new System.InvalidOperationException("The preset ramp is missing its highway connection.");
            Vehicle vehicle = CreateHighwayDriver(default, default, true, route);
            if (vehicle == null) throw new System.InvalidOperationException("Could not spawn preset ramp traffic.");
            if (!saved.entrance) AdvanceHighwayDriver(vehicle, route[0].Length);
            AdvanceHighwayDriver(vehicle, ramp.Length * .44f);
            if (!ReferenceEquals(vehicle.Highway.Legs[vehicle.Highway.Leg].Preset, ramp))
                throw new System.InvalidOperationException("The preset vehicle did not advance onto the branch.");
            Update(0f);
            Debug.Log($"XCITY_PRESET_RAMP elevated={saved.elevated} entrance={saved.entrance} piers={ramp.Piers.Count} traffic=1");
        }

        internal void PreviewMapGateTraffic()
        {
            UpdateMapGateTraffic(.1f);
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
