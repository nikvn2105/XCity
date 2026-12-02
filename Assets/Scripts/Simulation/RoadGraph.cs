using System;
using System.Collections.Generic;

namespace XCity
{
    [Flags]
    public enum RoadConnections : byte
    {
        None = 0,
        West = 1,
        East = 2,
        South = 4,
        North = 8,
        All = West | East | South | North
    }

    public sealed class RoadGraph
    {
        private readonly RoadConnections[,] _allowed;
        private readonly RoadConnections[,] _connections;
        private readonly RoadConnections[,] _oneWayExits;
        private readonly int _size;
        private readonly bool[,] _avenues;
        private readonly HashSet<int> _highwayRoads = new HashSet<int>();
        private readonly HashSet<int> _pedestrianRoads = new HashSet<int>();
        private readonly Func<int, int, RoadConnections> _getTwin;
        private int[,] _twinVersion;
        private RoadConnections[,] _twins;
        private int _avenueCount;
        private int _oneWayCount;

        public RoadGraph(int size) : this(size, null) { }

        internal RoadGraph(int size, Func<int, int, RoadConnections> getTwin)
        {
            _getTwin = getTwin;
            if (getTwin != null) _avenues = new bool[size, size];
            _size = size;
            _allowed = new RoadConnections[size, size];
            _connections = new RoadConnections[size, size];
            _oneWayExits = new RoadConnections[size, size];
        }

        public int Version { get; private set; }
        internal bool HasPedestrianRoads => _pedestrianRoads.Count != 0;
        internal bool HasVehicleRestrictions => _oneWayCount != 0 || _avenueCount != 0 || HasPedestrianRoads || UsesDirectedRoads;
        internal int TopologyVersion { get; private set; }

        internal void InvalidateAvenuePairing()
        {
            Version++;
            TopologyVersion++;
        }
        public RoadConnections GetConnections(int x, int z) => _connections[x, z];

        public RoadConnections GetVehicleExits(int x, int z)
        {
            RoadConnections exits = _connections[x, z];
            RoadConnections oneWay = _oneWayExits[x, z];
            if (IsHighway(x, z)) return exits & oneWay;
            if (oneWay != RoadConnections.None) exits &= oneWay;
            // A one-way tile accepts a turning approach, but never an entry from its exit side.
            if ((exits & RoadConnections.West) != 0 && _oneWayExits[x - 1, z] == RoadConnections.East) exits &= ~RoadConnections.West;
            if ((exits & RoadConnections.East) != 0 && _oneWayExits[x + 1, z] == RoadConnections.West) exits &= ~RoadConnections.East;
            if ((exits & RoadConnections.South) != 0 && _oneWayExits[x, z - 1] == RoadConnections.North) exits &= ~RoadConnections.South;
            if ((exits & RoadConnections.North) != 0 && _oneWayExits[x, z + 1] == RoadConnections.South) exits &= ~RoadConnections.North;
            if (_avenueCount == 0) return exits;

            RoadConnections twin = GetAvenueMedian(x, z);
            if (twin != RoadConnections.None)
            {
                RoadConnections backward = Opposite(AvenueForward(twin));
                var (bx, bz) = Offset(backward);
                bool crossing = IsAvenueCrossing(x, z);
                if (!crossing || GetAvenueMedian(x + bx, z + bz) == twin) exits &= ~backward;
                if (!crossing) exits &= ~twin;
            }

            CheckEntry(-1, 0, RoadConnections.West);
            CheckEntry(1, 0, RoadConnections.East);
            CheckEntry(0, -1, RoadConnections.South);
            CheckEntry(0, 1, RoadConnections.North);
            return exits;

            void CheckEntry(int dx, int dz, RoadConnections direction)
            {
                if ((exits & direction) == 0 || !_avenues[x + dx, z + dz]) return;
                int nx = x + dx, nz = z + dz;
                RoadConnections median = GetAvenueMedian(nx, nz);
                if (median == RoadConnections.None) return;
                RoadConnections forward = AvenueForward(median);
                // At an end a single-width continuation may enter the outgoing half to
                // reach the opposite half through the opening. Interior lanes stay directional.
                if ((direction == Opposite(forward) && (twin == median || !IsAvenueEnd(nx, nz, median) ||
                    !IsAvenueCrossing(nx, nz))) ||
                    (direction == Opposite(median) && !IsAvenueCrossing(nx, nz)))
                    exits &= ~direction;
            }
        }

        internal RoadConnections GetAvenueMedian(int x, int z)
        {
            if (_getTwin == null || (uint)x >= _size || (uint)z >= _size || !_avenues[x, z])
                return RoadConnections.None;
            if (_twins == null)
            {
                _twins = new RoadConnections[_size, _size];
                _twinVersion = new int[_size, _size];
            }
            int stamp = TopologyVersion + 1;
            if (_twinVersion[x, z] != stamp)
            {
                _twins[x, z] = _getTwin(x, z);
                _twinVersion[x, z] = stamp;
            }
            return _twins[x, z];
        }

        private readonly Dictionary<int, RoadConnections> _overpassCrossings = new Dictionary<int, RoadConnections>();

        internal RoadConnections OverpassCrossing(int x, int z) =>
            (uint)x < _size && (uint)z < _size && _overpassCrossings.TryGetValue(x * _size + z, out var axis) ?
                axis : RoadConnections.None;

        internal void SetOverpassCrossing(int x, int z, RoadConnections axis)
        {
            if (OverpassCrossing(x, z) == axis) return;
            if (axis == RoadConnections.None) _overpassCrossings.Remove(x * _size + z);
            else _overpassCrossings[x * _size + z] = axis;
            InvalidateAvenuePairing();
        }

        internal Dictionary<int, RoadConnections>.KeyCollection OverpassCrossings => _overpassCrossings.Keys;
        internal bool UsesDirectedRoads => HasTurnEdits || _overpassCrossings.Count != 0;
        internal RoadConnections SurfaceConnections(int x, int z) => GetConnections(x, z) & ~OverpassCrossing(x, z);

        private readonly Dictionary<int, int> _edits = new Dictionary<int, int>();
        private int _turnEdits;
        internal bool HasTurnEdits => _turnEdits != 0;
        internal int GetEdit(int x, int z) => _edits.TryGetValue(x * _size + z, out int flags) ? flags : 0;
        internal IEnumerable<KeyValuePair<int, int>> Edits => _edits;

        internal void SetEdit(int x, int z, int flags)
        {
            int old = GetEdit(x, z);
            if (old == flags) return;
            if (ChangesTurns(old)) _turnEdits--;
            if (ChangesTurns(flags)) _turnEdits++;
            int key = x * _size + z;
            if (flags == 0) _edits.Remove(key);
            else _edits[key] = flags;
            Version++;
        }

        internal static bool ChangesTurns(int flags) =>
            (flags & RoadEditRules.TurnMask) != 0 || (flags & RoadEditRules.MarkingMask) == RoadEditRules.Solid;

        internal RoadConnections GetVehicleTurns(int x, int z, int arrival)
        {
            var exits = GetVehicleExits(x, z);
            var upper = OverpassCrossing(x, z);
            if (upper != RoadConnections.None)
                return arrival >= 0 && arrival < 4 ? exits & (RoadConnections)(1 << arrival) : exits & ~upper;
            if (!HasTurnEdits || arrival < 0 || arrival == RoadEditRules.NoHeading) return exits;
            var median = GetAvenueMedian(x, z);
            int heading = ArrivalHeading(x, z, arrival);
            int flags = GetEdit(x, z);
            if (median == RoadConnections.None && (flags & RoadEditRules.MarkingMask) == RoadEditRules.Solid)
                exits &= ~(RoadConnections)(1 << (heading ^ 1));
            if ((flags & RoadEditRules.TurnMask) != 0 && IsJunction(x, z))
            {
                bool compound = (MedianManeuver(x, z) >> 2) == heading + 1;
                exits = RoadEditRules.Filter(exits, flags, heading, compound);
                if (compound && (exits & median) != 0)
                {
                    var (dx, dz) = Offset(median);
                    if (CompleteMedianTurn(GetVehicleExits(x + dx, z + dz), Opposite(median), flags) == RoadConnections.None)
                        exits &= ~median;
                }
            }

            if (arrival == RoadEditRules.ViaMedian && median != RoadConnections.None)
            {
                var (dx, dz) = Offset(median);
                exits = CompleteMedianTurn(exits, median, GetEdit(x + dx, z + dz));
            }
            return exits;
        }

        private static RoadConnections CompleteMedianTurn(RoadConnections exits, RoadConnections median, int flags)
        {
            var originalForward = AvenueForward(Opposite(median));
            int heading = DirectionIndex(originalForward);
            if ((flags & RoadEditRules.LeftBan(heading)) != 0) exits &= ~Opposite(median);
            if ((flags & RoadEditRules.UTurnBan(heading)) != 0) exits &= ~Opposite(originalForward);
            return exits & ~median;
        }

        // A left turn and a U-turn share the first lateral step. Preserve the original approach
        // only at the opposite half of that marked crossing, where the two maneuvers diverge.
        internal int MedianManeuver(int x, int z)
        {
            if (_turnEdits == 0) return 0;
            int flags = GetEdit(x, z);
            if ((flags & RoadEditRules.TurnMask) == 0 || !IsJunction(x, z)) return 0;
            var median = GetAvenueMedian(x, z);
            if (median == RoadConnections.None) return 0;
            int heading = DirectionIndex(AvenueForward(median));
            if ((flags & (RoadEditRules.LeftBan(heading) | RoadEditRules.UTurnBan(heading))) == 0) return 0;
            var (dx, dz) = Offset(median);
            return GetAvenueMedian(x + dx, z + dz) == Opposite(median) ?
                EncodeManeuver(heading, DirectionIndex(median)) : 0;
        }

        private static int DirectionIndex(RoadConnections link) => link switch
        {
            RoadConnections.West => 0, RoadConnections.East => 1, RoadConnections.South => 2, _ => 3
        };

        internal static int EncodeManeuver(int heading, int exit) => ((heading + 1) << 2) | exit;

        internal int ArrivalHeading(int x, int z, int arrival) =>
            arrival == RoadEditRules.ViaMedian ? DirectionIndex(Opposite(GetAvenueMedian(x, z))) : arrival;

        internal int NextArrival(int x, int z, int heading, int exit) =>
            HasTurnEdits && heading >= 0 && MedianManeuver(x, z) == EncodeManeuver(heading, exit) ?
                RoadEditRules.ViaMedian : exit;

        internal bool HasVehicleApproach(int x, int z, int heading)
        {
            var approach = (RoadConnections)(1 << (heading ^ 1));
            if ((GetConnections(x, z) & ~GetAvenueMedian(x, z) & approach) == 0) return false;
            var (dx, dz) = Offset(approach);
            return ((int)GetVehicleExits(x + dx, z + dz) & (1 << heading)) != 0;
        }

        internal bool IsStraight(int x, int z)
        {
            var links = SurfaceConnections(x, z) & ~GetAvenueMedian(x, z);
            return links == (RoadConnections.West | RoadConnections.East) ||
                links == (RoadConnections.North | RoadConnections.South);
        }

        internal bool IsJunction(int x, int z)
        {
            int links = (int)(SurfaceConnections(x, z) & ~GetAvenueMedian(x, z));
            links &= links - 1;
            links &= links - 1;
            return links != 0;
        }

        internal bool CanPedestrianCross(int x, int z) =>
            ((GetEdit(x, z) & RoadEditRules.Crosswalk) != 0 && IsStraight(x, z)) || IsJunction(x, z);

        internal bool CanWalkBetween(int x, int z, int direction)
        {
            var (hx, hz) = Offset((RoadConnections)(1 << direction));
            if (IsHighway(x, z) || IsHighway(x + hx, z + hz)) return false;
            var link = (RoadConnections)(1 << direction);
            if (_overpassCrossings.Count != 0)
            {
                var (ox, oz) = Offset(link);
                if ((OverpassCrossing(x, z) & link) != 0 || (OverpassCrossing(x + ox, z + oz) & Opposite(link)) != 0)
                    return false;
            }
            var median = GetAvenueMedian(x, z);
            if ((GetConnections(x, z) & link) == 0) return ConnectsSidewalk(x, z, link);
            if (link != median) return true;
            var (dx, dz) = Offset(link);
            if (IsPedestrianRoad(x, z))
                return CanPedestrianCross(x, z) || CanPedestrianCross(x + dx, z + dz);
            return (CanPedestrianCross(x, z) && CanPedestrianCross(x + dx, z + dz)) ||
                IsJunction(x, z) || IsJunction(x + dx, z + dz);
        }

        internal bool CanWalkTurn(int x, int z, int arrival, int direction)
        {
            if (!HasSidewalks || arrival < 0 || IsSidewalk(x, z) || IsPedestrianRoad(x, z)) return true;
            var (dx, dz) = Offset((RoadConnections)(1 << direction));
            if (arrival == (direction ^ 1))
                return IsSidewalk(x + dx, z + dz) || CanPedestrianCross(x, z);
            return arrival != direction || !IsSidewalk(x - dx, z - dz) ||
                !IsSidewalk(x + dx, z + dz) || CanPedestrianCross(x, z);
        }

        internal int AvenueMarking(int x, int z, RoadConnections median)
        {
            if (_edits.Count == 0) return 0;
            var (dx, dz) = Offset(median);
            int here = GetEdit(x, z) & RoadEditRules.MarkingMask;
            int there = GetEdit(x + dx, z + dz) & RoadEditRules.MarkingMask;
            if (here == RoadEditRules.Solid || there == RoadEditRules.Solid) return RoadEditRules.Solid;
            return here | there;
        }

        private bool IsPedestrianRoad(int x, int z) => _pedestrianRoads.Contains(x * _size + z);

        internal bool IsAvenueCrossing(int x, int z)
        {
            RoadConnections median = GetAvenueMedian(x, z);
            if (median == RoadConnections.None) return false;
            if ((_connections[x, z] & median) == 0) return false;
            int marking = AvenueMarking(x, z, median);
            if (marking != 0) return marking == RoadEditRules.Dashed;
            return IsDefaultAvenueCrossing(x, z);
        }

        internal bool IsDefaultAvenueCrossing(int x, int z)
        {
            var median = GetAvenueMedian(x, z);
            if (median == RoadConnections.None || (_connections[x, z] & median) == 0) return false;
            if (IsPedestrianRoad(x, z)) return true;
            var (dx, dz) = Offset(median);
            int tx = x + dx, tz = z + dz;
            return (IsAvenueEnd(x, z, median) || IsAvenueEnd(tx, tz, Opposite(median)) ||
                 (_connections[x, z] & Opposite(median)) != 0 || (_connections[tx, tz] & median) != 0);
        }

        private bool IsAvenueEnd(int x, int z, RoadConnections median)
        {
            var (dx, dz) = Offset(AvenueForward(median));
            return GetAvenueMedian(x + dx, z + dz) != median || GetAvenueMedian(x - dx, z - dz) != median;
        }

        internal static RoadConnections AvenueForward(RoadConnections median) => median switch
        {
            RoadConnections.West => RoadConnections.North,
            RoadConnections.East => RoadConnections.South,
            RoadConnections.South => RoadConnections.West,
            RoadConnections.North => RoadConnections.East,
            _ => RoadConnections.None
        };

        internal static RoadConnections Opposite(RoadConnections bit) => bit switch
        {
            RoadConnections.West => RoadConnections.East, RoadConnections.East => RoadConnections.West,
            RoadConnections.South => RoadConnections.North, _ => RoadConnections.South
        };

        internal static (int X, int Z) Offset(RoadConnections bit) => bit switch
        {
            RoadConnections.West => (-1, 0), RoadConnections.East => (1, 0),
            RoadConnections.South => (0, -1), _ => (0, 1)
        };

        private readonly HashSet<int> _sidewalks = new HashSet<int>();
        internal bool HasSidewalks => _sidewalks.Count != 0;
        internal bool IsSidewalk(int x, int z) => HasSidewalks &&
            (uint)x < (uint)_size && (uint)z < (uint)_size && _sidewalks.Contains(x * _size + z);

        internal void SetSidewalk(int x, int z, bool present)
        {
            if (present ? _sidewalks.Add(x * _size + z) : _sidewalks.Remove(x * _size + z)) Version++;
        }

        internal int FrontageRoad(int x, int z, RoadConnections side)
        {
            var (dx, dz) = Offset(side);
            RoadConnections face = Opposite(side);
            int nx = x + dx, nz = z + dz;
            if (ProvidesFrontage(nx, nz, face)) return nx * _size + nz;
            if (!IsSidewalk(nx, nz)) return -1;
            nx += dx;
            nz += dz;
            return ProvidesFrontage(nx, nz, face) && !IsPedestrianRoad(nx, nz) ? nx * _size + nz : -1;
        }

        internal RoadConnections GetFrontageAccess(int x, int z)
        {
            RoadConnections access = GetAccess(x, z);
            if (!HasSidewalks) return access;
            for (int d = 0; d < 4; d++)
            {
                var side = (RoadConnections)(1 << d);
                if ((access & side) == 0 && FrontageRoad(x, z, side) >= 0) access |= side;
            }
            return access;
        }

        internal RoadConnections GetWalkConnections(int x, int z)
        {
            if (IsHighway(x, z)) return RoadConnections.None;
            RoadConnections links = _connections[x, z];
            if (!HasSidewalks) return links;
            for (int d = 0; d < 4; d++)
            {
                var link = (RoadConnections)(1 << d);
                if ((links & link) == 0 && ConnectsSidewalk(x, z, link)) links |= link;
            }
            return links;
        }

        private bool ConnectsSidewalk(int x, int z, RoadConnections link)
        {
            if (!HasSidewalks) return false;
            var (dx, dz) = Offset(link);
            int nx = x + dx, nz = z + dz;
            bool here = IsSidewalk(x, z), there = IsSidewalk(nx, nz);
            return (here && (there || ProvidesFrontage(nx, nz, Opposite(link)))) ||
                (there && ProvidesFrontage(x, z, link));
        }

        public bool HasRoadAccess(int x, int z) => GetAccess(x, z) != RoadConnections.None;

        internal RoadConnections GetAccess(int x, int z)
        {
            RoadConnections access = RoadConnections.None;
            if (ProvidesFrontage(x - 1, z, RoadConnections.East)) access |= RoadConnections.West;
            if (ProvidesFrontage(x + 1, z, RoadConnections.West)) access |= RoadConnections.East;
            if (ProvidesFrontage(x, z - 1, RoadConnections.North)) access |= RoadConnections.South;
            if (ProvidesFrontage(x, z + 1, RoadConnections.South)) access |= RoadConnections.North;
            return access;
        }

        internal void SetRoad(int x, int z, bool present, RoadConnections directions = RoadConnections.All,
            RoadConnections oneWayExit = RoadConnections.None, bool avenue = false, bool pedestrian = false, bool highway = false)
        {
            RoadConnections allowed = present ? directions : RoadConnections.None;
            RoadConnections exit = present ? oneWayExit : RoadConnections.None;
            RoadConnections previousExit = _oneWayExits[x, z];
            if (previousExit == RoadConnections.None && exit != RoadConnections.None) _oneWayCount++;
            else if (previousExit != RoadConnections.None && exit == RoadConnections.None) _oneWayCount--;
            int key = x * _size + z;
            bool highwayChanged = present && highway ? _highwayRoads.Add(key) : _highwayRoads.Remove(key);
            bool pedestrianChanged = present && pedestrian ? _pedestrianRoads.Add(key) : _pedestrianRoads.Remove(key);
            bool avenueChanged = _avenues != null && _avenues[x, z] != avenue;
            if (avenueChanged)
            {
                _avenues[x, z] = avenue;
                _avenueCount += avenue ? 1 : -1;
            }
            if (_allowed[x, z] == allowed && !highwayChanged)
            {
                if (_oneWayExits[x, z] != exit || avenueChanged || pedestrianChanged)
                {
                    _oneWayExits[x, z] = exit;
                    InvalidateAvenuePairing();
                }
                return;
            }
            _oneWayExits[x, z] = exit;

            _allowed[x, z] = allowed;
            _connections[x, z] = RoadConnections.None;
            UpdateEdge(x, z, x - 1, z, RoadConnections.West, RoadConnections.East);
            UpdateEdge(x, z, x + 1, z, RoadConnections.East, RoadConnections.West);
            UpdateEdge(x, z, x, z - 1, RoadConnections.South, RoadConnections.North);
            UpdateEdge(x, z, x, z + 1, RoadConnections.North, RoadConnections.South);
            InvalidateAvenuePairing();
        }

        private readonly Queue<int> _frontier = new Queue<int>();
        private int[] _visited;
        private byte[] _arrivedBy;
        private int _search;

        /// <summary>
        /// Shortest route over connected road cells, as direction indices (0=W, 1=E, 2=S, 3=N, matching the
        /// RoadConnections bits) leaving each cell from the start. Tiles cost the same, so breadth-first is optimal.
        /// </summary>
        // shortcut: gives up after maxCells visited cells, so very distant goals fall back to wandering; add A* if cities outgrow it.
        public bool TryFindPath(int startX, int startZ, int goalX, int goalZ, List<int> route, int maxCells = 20000) =>
            TryFindPath(startX, startZ, goalX, goalZ, route, RoadConnections.All, RoadConnections.All, maxCells);

        internal bool TryFindWalkPath(int startX, int startZ, int goalX, int goalZ, List<int> route, int maxCells) =>
            TryFindPath(startX, startZ, goalX, goalZ, route, RoadConnections.All, RoadConnections.All, maxCells, pedestrian: true);

        internal bool TryFindPath(int startX, int startZ, int goalX, int goalZ, List<int> route,
            RoadConnections departures, RoadConnections arrivals, int maxCells = 20000, bool pedestrian = false,
            Func<int, bool> canDrive = null, int startArrival = -1)
        {
            route.Clear();
            if ((pedestrian ? GetWalkConnections(startX, startZ) : _connections[startX, startZ]) == RoadConnections.None ||
                (pedestrian ? GetWalkConnections(goalX, goalZ) : _connections[goalX, goalZ]) == RoadConnections.None)
                return false;
            if (pedestrian && HasSidewalks)
                return FindSidewalkWalkPath(startX * _size + startZ, goalX * _size + goalZ, route,
                    departures, arrivals, maxCells);
            if (!pedestrian && UsesDirectedRoads)
                return FindDirectedPath(startX * _size + startZ, goalX * _size + goalZ, route, departures, arrivals, maxCells, canDrive, startArrival);
            if (_visited == null)
            {
                _visited = new int[_size * _size];
                _arrivedBy = new byte[_size * _size];
            }
            if (++_search == int.MaxValue)
            {
                Array.Clear(_visited, 0, _visited.Length);
                _search = 1;
            }

            int start = startX * _size + startZ, goal = goalX * _size + goalZ;
            Queue<int> frontier = _frontier;
            frontier.Clear();
            frontier.Enqueue(start);
            _visited[start] = _search;
            int seen = 1;
            while (frontier.Count > 0 && _visited[goal] != _search && seen < maxCells)
            {
                int cell = frontier.Dequeue();
                int x = cell / _size, z = cell % _size;
                RoadConnections edges = pedestrian ? GetWalkConnections(x, z) : GetVehicleExits(x, z);
                if (cell == start) edges &= departures;
                for (int d = 0; d < 4; d++)
                {
                    if (((int)edges & (1 << d)) == 0 || (pedestrian && !CanWalkBetween(x, z, d))) continue;
                    int next = cell + Step(d);
                    if (canDrive != null && !canDrive(next)) continue;
                    if (next == goal && ((int)arrivals & (1 << d)) == 0) continue;
                    if (_visited[next] == _search) continue;
                    _visited[next] = _search;
                    _arrivedBy[next] = (byte)d;
                    frontier.Enqueue(next);
                    seen++;
                }
            }
            if (_visited[goal] != _search) return false;

            for (int cell = goal; cell != start; cell -= Step(_arrivedBy[cell]))
                route.Add(_arrivedBy[cell]);
            route.Reverse();
            return true;

            int Step(int d) => d == 0 ? -_size : d == 1 ? _size : d == 2 ? -1 : 1;
        }

        private Dictionary<int, int> _walkParents;

        // A road tile must remember the direction of arrival to enforce crosswalks between two sidewalks.
        // Keep only visited states, since a visual walking trip searches a small part of the map.
        private bool FindSidewalkWalkPath(int start, int goal, List<int> route,
            RoadConnections departures, RoadConnections arrivals, int maxCells)
        {
            if (start == goal) return true;
            _walkParents ??= new Dictionary<int, int>();
            _walkParents.Clear();
            _frontier.Clear();
            _frontier.Enqueue(~start);
            while (_frontier.Count != 0 && _walkParents.Count < maxCells)
            {
                int state = _frontier.Dequeue();
                bool origin = state < 0;
                int cell = origin ? ~state : state / 4;
                int arrival = origin ? -1 : state % 4;
                int x = cell / _size, z = cell % _size;
                var exits = GetWalkConnections(x, z);
                if (origin) exits &= departures;
                for (int d = 0; d < 4; d++)
                {
                    var side = (RoadConnections)(1 << d);
                    if ((exits & side) == 0 || !CanWalkBetween(x, z, d) || !CanWalkTurn(x, z, arrival, d))
                        continue;
                    var (dx, dz) = Offset(side);
                    int next = cell + dx * _size + dz;
                    if (next == goal && (arrivals & side) == 0) continue;
                    int child = next * 4 + d;
                    if (!_walkParents.TryAdd(child, state)) continue;
                    if (next == goal)
                    {
                        for (int cursor = child; cursor >= 0; cursor = _walkParents[cursor]) route.Add(cursor % 4);
                        route.Reverse();
                        return true;
                    }
                    _frontier.Enqueue(child);
                }
            }
            return false;
        }

        private int[] _directionSeen;
        private int[] _directionParent;
        private int _directionSearch;

        private bool FindDirectedPath(int start, int goal, List<int> route,
            RoadConnections departures, RoadConnections arrivals, int maxCells, Func<int, bool> canDrive, int startArrival)
        {
            if (start == goal) return true;
            _directionSeen ??= new int[_size * _size * RoadEditRules.NoHeading];
            _directionParent ??= new int[_directionSeen.Length];
            if (++_directionSearch == int.MaxValue)
            {
                Array.Clear(_directionSeen, 0, _directionSeen.Length);
                _directionSearch = 1;
            }
            _frontier.Clear();
            int origin = ~start;
            _frontier.Enqueue(origin);
            int seen = 1;
            while (_frontier.Count != 0 && seen < maxCells)
            {
                int state = _frontier.Dequeue();
                int cell = state < 0 ? ~state : state / RoadEditRules.NoHeading;
                int x = cell / _size, z = cell % _size;
                int arrival = state < 0 ? startArrival : state % RoadEditRules.NoHeading;
                int heading = ArrivalHeading(x, z, arrival);
                var exits = state < 0 ? GetVehicleTurns(x, z, arrival) & departures : GetVehicleTurns(x, z, arrival);
                for (int d = 0; d < 4; d++)
                {
                    int bit = 1 << d;
                    if (((int)exits & bit) == 0) continue;
                    int next = cell + (d == 0 ? -_size : d == 1 ? _size : d == 2 ? -1 : 1);
                    if (canDrive != null && !canDrive(next)) continue;
                    int child = next * RoadEditRules.NoHeading + NextArrival(x, z, heading, d);
                    if (_directionSeen[child] == _directionSearch) continue;
                    _directionSeen[child] = _directionSearch;
                    _directionParent[child] = state;
                    if (next == goal && ((int)arrivals & bit) != 0)
                    {
                        for (int cursor = child; cursor >= 0; cursor = _directionParent[cursor])
                        {
                            int road = cursor / RoadEditRules.NoHeading;
                            route.Add(ArrivalHeading(road / _size, road % _size, cursor % RoadEditRules.NoHeading));
                        }
                        route.Reverse();
                        return true;
                    }
                    _frontier.Enqueue(child);
                    seen++;
                }
            }
            return false;
        }

        private bool Allows(int x, int z, RoadConnections direction) =>
            x >= 0 && z >= 0 && x < _size && z < _size && (_allowed[x, z] & direction) != 0;

        private readonly HashSet<int> _diamondDecks = new HashSet<int>();

        internal void SetDiamondDeck(int x, int z, bool present)
        {
            int key = x * _size + z;
            if (present) _diamondDecks.Add(key);
            else _diamondDecks.Remove(key);
        }

        internal bool IsDiamondDeck(int x, int z) =>
            _diamondDecks.Count != 0 && _diamondDecks.Contains(x * _size + z);

        internal bool IsHighway(int x, int z) => _highwayRoads.Count != 0 &&
            (uint)x < _size && (uint)z < _size && _highwayRoads.Contains(x * _size + z);

        private bool ProvidesFrontage(int x, int z, RoadConnections side) =>
            Allows(x, z, side) && !IsHighway(x, z) && !IsDiamondDeck(x, z);

        private void UpdateEdge(int x, int z, int nx, int nz, RoadConnections direction, RoadConnections reverse)
        {
            if (nx < 0 || nz < 0 || nx >= _size || nz >= _size) return;
            if (Allows(x, z, direction) && Allows(nx, nz, reverse) && IsHighway(x, z) == IsHighway(nx, nz))
            {
                _connections[x, z] |= direction;
                _connections[nx, nz] |= reverse;
            }
            else
            {
                _connections[nx, nz] &= ~reverse;
            }
        }
    }
}
