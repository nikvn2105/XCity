using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum EmergencyKind { Fire, Medical, Police }
    internal enum EmergencyTripState { AtBase, Outbound, OnScene, Returning }

    // Transient display state. The simulation supplies roads and buildings, and receives no mutations.
    internal sealed class EmergencyDispatch
    {
        internal const int MaxVisible = 12;
        internal static int FireResponders(CellType type, float height) => type == CellType.Industrial || height >= 4f ? 2 : 1;
        private const float BaySeconds = .65f;
        private const float CellsPerSecond = 1.6f;

        internal sealed class Station
        {
            internal int Site, Capacity, Radius, Busy;
            internal EmergencyKind Kind;
            internal bool Closed;
        }

        internal sealed class Incident
        {
            internal int Site, Required, Assigned;
            internal EmergencyKind Kind;
            internal bool Closed;
        }

        internal sealed class Unit
        {
            internal int Slot, Id, Road, RecoveryOrigin, Heading, Arrival, Goal, Waypoint, SceneSlot;
            internal int RouteStep;
            internal float Progress, Dwell, BayProgress;
            internal bool InBay, Waiting, Patrol, CarryingPatient;
            internal EmergencyTripState State;
            internal Station Home;
            internal Incident Incident;
            internal readonly List<int> Route = new List<int>(64);
            internal EmergencyKind Kind => Home.Kind;
            internal bool Visible => State != EmergencyTripState.AtBase && Road >= 0;
            internal bool Siren => State == EmergencyTripState.Outbound && Incident != null && !Waiting;
            internal bool Moving => Visible && !Waiting && State != EmergencyTripState.OnScene;
            internal int NextDirection => RouteStep < Route.Count ? Route[RouteStep] : -1;
            internal int FollowingDirection => RouteStep + 1 < Route.Count ? Route[RouteStep + 1] : -1;
        }

        private readonly RoadGraph _roads;
        private readonly int _size;
        private readonly Func<int, int> _accessRoad;
        private readonly Func<int, bool> _isRoad;
        private readonly List<Station> _stations = new List<Station>();
        private readonly List<Incident> _incidents = new List<Incident>();
        private readonly List<Unit> _active = new List<Unit>(MaxVisible + 1);
        private readonly Stack<Unit> _pool = new Stack<Unit>(MaxVisible + 1);
        private readonly List<int> _candidate = new List<int>(64);
        private readonly List<int> _bestRoute = new List<int>(64);
        private readonly List<int> _returnCheck = new List<int>(64);
        private readonly Random _random = new Random(7001);
        private int _version = -1, _nextId, _followedId, _inService;
        private bool _dispatchPending = true;

        internal EmergencyDispatch(RoadGraph roads, int size, Func<int, int> accessRoad, Func<int, bool> isRoad)
        {
            _roads = roads;
            _size = size;
            _accessRoad = accessRoad;
            _isRoad = isRoad;
            for (int i = 0; i <= MaxVisible; i++) _pool.Push(new Unit { Slot = i });
        }

        internal IReadOnlyList<Unit> Active => _active;
        internal int VisibleCount => _inService;

        internal static int FleetSize(EmergencyKind kind, int tier) => tier switch
        {
            1 => kind == EmergencyKind.Police ? 2 : 1,
            2 => kind == EmergencyKind.Police ? 4 : 3,
            3 => kind == EmergencyKind.Police ? 8 : 6,
            _ => 0
        };

        internal void SetStation(int site, EmergencyKind kind, int tier, int radius)
        {
            int capacity = FleetSize(kind, tier);
            bool changed = false;
            for (int i = 0; i < _stations.Count; i++)
            {
                Station station = _stations[i];
                if (station.Site != site) continue;
                if (station.Kind == kind && station.Capacity == capacity && station.Radius == radius) return;
                station.Closed = true;
                _stations.RemoveAt(i);
                changed = true;
                break;
            }
            if (capacity > 0)
                _stations.Add(new Station { Site = site, Kind = kind, Capacity = capacity, Radius = radius });
            _dispatchPending |= changed || capacity > 0;
        }

        internal void CancelSite(int site)
        {
            for (int i = _incidents.Count - 1; i >= 0; i--)
                if (_incidents[i].Site == site) Close(_incidents[i]);
        }

        internal Incident Report(EmergencyKind kind, int site, int responders = 1)
        {
            foreach (Incident incident in _incidents)
                if (!incident.Closed && incident.Kind == kind && incident.Site == site) return incident;
            var report = new Incident { Kind = kind, Site = site, Required = responders };
            _incidents.Add(report);
            _dispatchPending = true;
            return report;
        }

        internal void Close(Incident incident)
        {
            if (incident == null || incident.Closed) return;
            incident.Closed = true;
            _incidents.Remove(incident);
            _dispatchPending = true;
        }

        internal void SetFollowed(int id)
        {
            if (_followedId == id) return;
            _followedId = id;
            for (int i = _active.Count - 1; i >= 0; i--)
                if (_active[i].State == EmergencyTripState.AtBase && _active[i].Id != id)
                    Release(_active[i], i);
        }

        internal void Update(float dt, bool patrol = true)
        {
            bool changed = _version != _roads.Version;
            _version = _roads.Version;
            if (changed) _dispatchPending = true;

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                Unit unit = _active[i];
                if (unit.State == EmergencyTripState.AtBase)
                {
                    if (changed && !unit.InBay && !ValidRoad(unit.Road))
                        unit.Road = ClosestRoad(unit.RecoveryOrigin);
                    continue;
                }
                if (unit.Incident?.Closed == true && unit.State != EmergencyTripState.Returning)
                    StartReturn(unit);
                if (unit.Home.Closed && unit.State == EmergencyTripState.Returning)
                    Finish(unit, i);
                else
                {
                    if (changed) CheckRoute(unit);
                    Advance(unit, i, dt);
                }
            }

            if (!_dispatchPending) return;
            _dispatchPending = false;
            foreach (Incident incident in _incidents)
            {
                while (incident.Assigned < incident.Required && Assign(incident)) { }
            }
            if (patrol) StartPatrols();
        }

        private bool Assign(Incident incident)
        {
            int goal = _accessRoad(incident.Site);
            if (!ValidRoad(goal)) return false;
            Unit patroller = null;
            float bestLength = float.PositiveInfinity;
            Station station = null;
            if (incident.Kind == EmergencyKind.Police)
            {
                foreach (Unit unit in _active)
                {
                    if (!unit.Patrol || unit.Home.Closed || unit.Incident != null || !unit.Visible || unit.InBay ||
                        Distance(unit.Road, goal) - unit.Progress >= bestLength ||
                        !TryRoute(unit.Road, unit.Arrival, goal, _candidate)) continue;
                    float length = _candidate.Count;
                    if (_candidate.Count > 0 && _candidate[0] == unit.NextDirection) length -= unit.Progress;
                    if (length >= bestLength) continue;
                    bestLength = length;
                    patroller = unit;
                    SaveBest();
                }
            }
            if (patroller == null)
            {
                if (_inService >= MaxVisible) return false;
                foreach (Station candidate in _stations)
                {
                    if (candidate.Kind != incident.Kind || candidate.Busy >= candidate.Capacity) continue;
                    int start = _accessRoad(candidate.Site);
                    if (!ValidRoad(start) || Distance(start, goal) >= bestLength ||
                        !TryRoute(start, -1, goal, _candidate) || _candidate.Count >= bestLength) continue;
                    int arrival = FinalArrival(start, _candidate);
                    if (incident.Kind == EmergencyKind.Medical && !TryRoute(goal, arrival, start, _returnCheck)) continue;
                    bestLength = _candidate.Count;
                    station = candidate;
                    SaveBest();
                }
                if (station == null) return false;
            }

            int usedSlots = 0;
            foreach (Unit active in _active)
                if (active.Incident == incident) usedSlots |= 1 << active.SceneSlot;
            int sceneSlot = (usedSlots & 1) == 0 ? 0 : 1;
            Unit responder = patroller ?? Start(station, _accessRoad(station.Site));
            responder.Incident = incident;
            incident.Assigned++;
            responder.SceneSlot = sceneSlot;
            responder.Patrol = false;
            responder.State = EmergencyTripState.Outbound;
            SetRoute(responder, goal, _bestRoute);
            return true;
        }

        private Unit Start(Station home, int road)
        {
            Unit unit = _pool.Pop();
            unit.Id = ++_nextId;
            unit.Home = home;
            unit.Road = unit.RecoveryOrigin = road;
            unit.Route.Clear();
            unit.RouteStep = 0;
            unit.Progress = 0f;
            unit.Waiting = false;
            unit.Heading = unit.Arrival = -1;
            unit.State = EmergencyTripState.Outbound;
            unit.InBay = true;
            unit.BayProgress = 0f;
            unit.CarryingPatient = false;
            unit.Waypoint = -1;
            home.Busy++;
            _inService++;
            _active.Add(unit);
            return unit;
        }

        private void StartPatrols()
        {
            foreach (Station station in _stations)
            {
                if (_inService >= MaxVisible) return;
                if (station.Kind != EmergencyKind.Police) continue;
                int activePatrols = 0;
                foreach (Unit unit in _active)
                    if (unit.Home == station && unit.Patrol) activePatrols++;
                int goalCount = (station.Capacity + 1) / 2;
                int start = _accessRoad(station.Site);
                while (_inService < MaxVisible && station.Busy < station.Capacity && activePatrols < goalCount &&
                    TryPatrol(station, start)) activePatrols++;
            }
        }

        private bool TryPatrol(Station station, int start)
        {
            if (!ValidRoad(start)) return false;
            int x = station.Site / _size, z = station.Site % _size;
            int radius = station.Radius;
            for (int i = 0; i < 32; i++)
            {
                int dx = _random.Next(-radius, radius + 1), dz = _random.Next(-radius, radius + 1);
                if (Math.Abs(dx) + Math.Abs(dz) > radius || !InBounds(x + dx, z + dz)) continue;
                int goal = (x + dx) * _size + z + dz;
                if (goal == start || !TryRoute(start, -1, goal, _candidate) || !Inside(station, start, _candidate)) continue;
                int arriving = FinalArrival(start, _candidate);
                if (!TryRoute(goal, arriving, start, _returnCheck) || !Inside(station, goal, _returnCheck)) continue;

                Unit unit = Start(station, start);
                unit.Patrol = true;
                unit.Waypoint = goal;
                SetRoute(unit, goal, _candidate);
                return true;
            }
            return false;
        }

        private bool Inside(Station station, int road, List<int> route)
        {
            foreach (int direction in route)
            {
                road = Step(road, direction);
                if (Distance(road, station.Site) > station.Radius) return false;
            }
            return true;
        }

        private void Advance(Unit unit, int index, float dt)
        {
            if (unit.Waiting) return;
            if (unit.State == EmergencyTripState.OnScene)
            {
                if (unit.Kind == EmergencyKind.Fire) return;
                unit.Dwell -= dt;
                if (unit.Dwell > 0f) return;
                unit.CarryingPatient = unit.Kind == EmergencyKind.Medical;
                StartReturn(unit);
                return;
            }
            if (unit.InBay)
            {
                if (unit.State == EmergencyTripState.Returning)
                {
                    unit.BayProgress -= dt / BaySeconds;
                    if (unit.BayProgress <= 0f)
                    {
                        unit.BayProgress = 0f;
                        Finish(unit, index);
                    }
                    return;
                }

                float untilExit = (1f - unit.BayProgress) * BaySeconds;
                if (dt < untilExit)
                {
                    unit.BayProgress += dt / BaySeconds;
                    return;
                }
                dt -= untilExit;
                unit.BayProgress = 1f;
                unit.InBay = false;
            }

            float remaining = dt * CellsPerSecond;
            while (unit.NextDirection >= 0)
            {
                float needed = 1f - unit.Progress;
                if (remaining < needed)
                {
                    unit.Progress += remaining;
                    return;
                }
                remaining -= needed;
                int direction = unit.NextDirection;
                unit.Arrival = NextArrival(unit.Road, unit.Arrival, direction);
                unit.Road = unit.RecoveryOrigin = Step(unit.Road, direction);
                unit.Heading = direction;
                unit.RouteStep++;
                unit.Progress = 0f;
            }

            if (unit.State == EmergencyTripState.Returning)
            {
                if (unit.Home.Closed) Finish(unit, index);
                else
                {
                    unit.InBay = true;
                    unit.BayProgress = 1f;
                }
            }
            else if (unit.Patrol) StartReturn(unit);
            else
            {
                unit.State = EmergencyTripState.OnScene;
                unit.Dwell = unit.Kind == EmergencyKind.Medical ? 10f : 15f;
            }
        }

        private void CheckRoute(Unit unit)
        {
            if (!ValidRoad(unit.Road))
            {
                unit.Road = ClosestRoad(unit.RecoveryOrigin);
                if (unit.Road >= 0) unit.RecoveryOrigin = unit.Road;
                unit.Heading = unit.Arrival = -1;
                unit.InBay = false;
                unit.Progress = 0f;
                unit.Waiting = true;
            }
            if (unit.State == EmergencyTripState.OnScene && !unit.Waiting &&
                unit.Incident != null && unit.Road == _accessRoad(unit.Incident.Site)) return;

            int goal = unit.State == EmergencyTripState.Returning ? _accessRoad(unit.Home.Site) :
                unit.Patrol ? unit.Waypoint : unit.Incident == null ? -1 : _accessRoad(unit.Incident.Site);
            if (unit.InBay && unit.State == EmergencyTripState.Returning && goal == unit.Road) return;
            if (!unit.Waiting && goal == unit.Goal && RouteStillOpen(unit)) return;

            unit.InBay = unit.InBay && unit.State == EmergencyTripState.Outbound && unit.Road == _accessRoad(unit.Home.Site);
            if (TryRoute(unit.Road, unit.Arrival, goal, _candidate))
            {
                SetRoute(unit, goal, _candidate);
                if (unit.State == EmergencyTripState.OnScene) unit.State = EmergencyTripState.Outbound;
                return;
            }

            // Before leaving the base, release the reserved vehicle and keep the incident queued.
            if (unit.InBay && unit.State == EmergencyTripState.Outbound)
            {
                Detach(unit);
                unit.State = EmergencyTripState.Returning;
                unit.Goal = unit.Road;
                unit.Route.Clear();
                unit.RouteStep = 0;
                return;
            }
            if (unit.State == EmergencyTripState.Returning)
            {
                WaitForRoad(unit, goal);
                return;
            }

            if (unit.Home.Closed)
            {
                Detach(unit);
                unit.State = EmergencyTripState.Returning;
                return;
            }
            int homeRoad = _accessRoad(unit.Home.Site);
            if (TryRoute(unit.Road, unit.Arrival, homeRoad, _candidate))
            {
                Detach(unit);
                unit.State = EmergencyTripState.Returning;
                SetRoute(unit, homeRoad, _candidate);
            }
            else
            {
                // Keep the call while isolated. Reconnect the scene first, or turn back if only the base is reachable.
                unit.State = EmergencyTripState.Outbound;
                WaitForRoad(unit, goal);
            }
        }

        private bool RouteStillOpen(Unit unit)
        {
            int road = unit.Road, arrival = unit.Arrival;
            for (int i = unit.RouteStep; i < unit.Route.Count; i++)
            {
                int direction = unit.Route[i];
                if ((_roads.GetVehicleTurns(road / _size, road % _size, arrival) & (RoadConnections)(1 << direction)) == 0)
                    return false;
                arrival = NextArrival(road, arrival, direction);
                road = Step(road, direction);
            }
            return road == unit.Goal;
        }

        private void StartReturn(Unit unit)
        {
            if (unit.Kind == EmergencyKind.Fire) Detach(unit);
            unit.State = EmergencyTripState.Returning;
            int goal = unit.Home.Closed ? -1 : _accessRoad(unit.Home.Site);
            if (TryRoute(unit.Road, unit.Arrival, goal, _candidate)) SetRoute(unit, goal, _candidate);
            else WaitForRoad(unit, goal);
        }

        private static void WaitForRoad(Unit unit, int goal)
        {
            unit.Goal = goal;
            unit.Waiting = true;
            unit.Progress = 0f;
            unit.InBay = false;
            unit.Route.Clear();
            unit.RouteStep = 0;
        }

        private void Finish(Unit unit, int index)
        {
            if (unit.Incident != null && unit.Kind != EmergencyKind.Fire) Close(unit.Incident);
            Detach(unit);
            _inService--;
            unit.Home.Busy--;
            _dispatchPending = true;
            if (unit.Id != _followedId)
            {
                Release(unit, index);
                return;
            }
            unit.State = EmergencyTripState.AtBase;
            unit.Waiting = false;
            unit.Patrol = false;
            unit.Route.Clear();
            unit.RouteStep = 0;
            unit.Progress = 0f;
        }

        private void Release(Unit unit, int index)
        {
            _active.RemoveAt(index);
            unit.Incident = null;
            unit.Patrol = false;
            _pool.Push(unit);
            _dispatchPending = true;
        }

        private void Detach(Unit unit)
        {
            if (unit.Incident == null) return;
            unit.Incident.Assigned--;
            unit.Incident = null;
            _dispatchPending = true;
        }

        private void SaveBest()
        {
            _bestRoute.Clear();
            _bestRoute.AddRange(_candidate);
        }

        private void SetRoute(Unit unit, int goal, List<int> route)
        {
            int first = unit.NextDirection;
            if (route.Count == 0 || route[0] != first) unit.Progress = 0f;
            unit.Route.Clear();
            unit.Route.AddRange(route);
            unit.RouteStep = 0;
            unit.Goal = goal;
            unit.Waiting = false;
        }

        private bool TryRoute(int start, int arrival, int goal, List<int> route)
        {
            route.Clear();
            if (!ValidRoad(start) || !ValidRoad(goal)) return false;
            if (start == goal) return true;

            int x = start / _size, z = start % _size;
            RoadConnections exits = _roads.GetVehicleTurns(x, z, arrival);
            var upper = _roads.OverpassCrossing(x, z);
            if (arrival >= 0 && arrival < 4 && (upper & exits) != 0)
            {
                // The route search starts on the surface. A unit already on the upper crossing must continue straight.
                int following = Step(start, arrival);
                if (!TryRoute(following, arrival, goal, route)) return false;
                route.Insert(0, arrival);
                return true;
            }

            return _roads.TryFindPath(x, z, goal / _size, goal % _size, route, exits, RoadConnections.All);
        }

        private int FinalArrival(int road, List<int> route)
        {
            int arrival = -1;
            foreach (int direction in route)
            {
                arrival = NextArrival(road, arrival, direction);
                road = Step(road, direction);
            }
            return arrival;
        }

        private int NextArrival(int road, int arrival, int direction)
        {
            int x = road / _size, z = road % _size;
            return _roads.NextArrival(x, z, _roads.ArrivalHeading(x, z, arrival), direction);
        }

        private int ClosestRoad(int road)
        {
            if (ValidRoad(road)) return road;
            if (road < 0) return -1;
            int x = road / _size, z = road % _size;
            for (int distance = 1; distance < _size * 2; distance++)
            for (int dx = -distance; dx <= distance; dx++)
            {
                int dz = distance - Math.Abs(dx);
                if (InBounds(x + dx, z + dz) && ValidRoad((x + dx) * _size + z + dz)) return (x + dx) * _size + z + dz;
                if (dz != 0 && InBounds(x + dx, z - dz) && ValidRoad((x + dx) * _size + z - dz)) return (x + dx) * _size + z - dz;
            }
            return -1;
        }

        internal int Step(int road, int direction) => road + (direction == 0 ? -_size : direction == 1 ? _size : direction == 2 ? -1 : 1);
        private bool ValidRoad(int road) => road >= 0 && road < _size * _size && _isRoad(road);
        private bool InBounds(int x, int z) => (uint)x < _size && (uint)z < _size;
        private int Distance(int a, int b) => Math.Abs(a / _size - b / _size) + Math.Abs(a % _size - b % _size);
    }
}
