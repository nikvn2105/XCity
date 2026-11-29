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
        private readonly Func<int, int, RoadConnections> _getTwin;
        private int[,] _twinVersion;
        private RoadConnections[,] _twins;
        private int _avenueCount;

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
        internal void InvalidateAvenuePairing() => Version++;
        public RoadConnections GetConnections(int x, int z) => _connections[x, z];

        public RoadConnections GetVehicleExits(int x, int z)
        {
            RoadConnections exits = _connections[x, z];
            RoadConnections oneWay = _oneWayExits[x, z];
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
            int stamp = Version + 1;
            if (_twinVersion[x, z] != stamp)
            {
                _twins[x, z] = _getTwin(x, z);
                _twinVersion[x, z] = stamp;
            }
            return _twins[x, z];
        }

        internal bool IsAvenueCrossing(int x, int z)
        {
            RoadConnections median = GetAvenueMedian(x, z);
            if (median == RoadConnections.None) return false;
            var (dx, dz) = Offset(median);
            int tx = x + dx, tz = z + dz;
            return (_connections[x, z] & median) != 0 &&
                (IsAvenueEnd(x, z, median) || IsAvenueEnd(tx, tz, Opposite(median)) ||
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

        private static RoadConnections Opposite(RoadConnections bit) => bit switch
        {
            RoadConnections.West => RoadConnections.East, RoadConnections.East => RoadConnections.West,
            RoadConnections.South => RoadConnections.North, _ => RoadConnections.South
        };

        private static (int X, int Z) Offset(RoadConnections bit) => bit switch
        {
            RoadConnections.West => (-1, 0), RoadConnections.East => (1, 0),
            RoadConnections.South => (0, -1), _ => (0, 1)
        };

        public bool HasRoadAccess(int x, int z) => GetAccess(x, z) != RoadConnections.None;

        internal RoadConnections GetAccess(int x, int z)
        {
            RoadConnections access = RoadConnections.None;
            if (Allows(x - 1, z, RoadConnections.East)) access |= RoadConnections.West;
            if (Allows(x + 1, z, RoadConnections.West)) access |= RoadConnections.East;
            if (Allows(x, z - 1, RoadConnections.North)) access |= RoadConnections.South;
            if (Allows(x, z + 1, RoadConnections.South)) access |= RoadConnections.North;
            return access;
        }

        internal void SetRoad(int x, int z, bool present, RoadConnections directions = RoadConnections.All,
            RoadConnections oneWayExit = RoadConnections.None, bool avenue = false)
        {
            RoadConnections allowed = present ? directions : RoadConnections.None;
            RoadConnections exit = present ? oneWayExit : RoadConnections.None;
            bool avenueChanged = _avenues != null && _avenues[x, z] != avenue;
            if (avenueChanged)
            {
                _avenues[x, z] = avenue;
                _avenueCount += avenue ? 1 : -1;
            }
            if (_allowed[x, z] == allowed)
            {
                if (_oneWayExits[x, z] != exit || avenueChanged)
                {
                    _oneWayExits[x, z] = exit;
                    Version++;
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
            Version++;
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

        internal bool TryFindPath(int startX, int startZ, int goalX, int goalZ, List<int> route,
            RoadConnections departures, RoadConnections arrivals, int maxCells = 20000)
        {
            route.Clear();
            if (_connections[startX, startZ] == RoadConnections.None || _connections[goalX, goalZ] == RoadConnections.None)
                return false;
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
                RoadConnections edges = GetVehicleExits(cell / _size, cell % _size);
                if (cell == start) edges &= departures;
                for (int d = 0; d < 4; d++)
                {
                    if (((int)edges & (1 << d)) == 0) continue;
                    int next = cell + Step(d);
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

        private bool Allows(int x, int z, RoadConnections direction) =>
            x >= 0 && z >= 0 && x < _size && z < _size && (_allowed[x, z] & direction) != 0;

        private void UpdateEdge(int x, int z, int nx, int nz, RoadConnections direction, RoadConnections reverse)
        {
            if (nx < 0 || nz < 0 || nx >= _size || nz >= _size) return;
            if (Allows(x, z, direction) && Allows(nx, nz, reverse))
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
