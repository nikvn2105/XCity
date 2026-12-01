using System;
using System.Collections.Generic;

namespace XCity
{
    internal sealed class OutsideRoute
    {
        internal readonly List<HighwayLeg> Highway = new List<HighwayLeg>();
        internal readonly List<int> Streets = new List<int>();
        internal int Road, BankHeading, Gate;
        internal float StreetOffset;

        internal void Clear()
        {
            Highway.Clear();
            Streets.Clear();
        }
    }

    public sealed partial class CitySimulation
    {
        internal const int OutsideTrafficSchemaVersion = DiamondSchemaVersion + 1;
        internal const int MoveInLimit = 6;
        private readonly SortedSet<int> _moveInPending = new SortedSet<int>();
        private readonly HashSet<int> _moveInActive = new HashSet<int>();
        private readonly List<OutsideConnection> _outsideConnections = new List<OutsideConnection>();
        private readonly List<int> _outsideStreetScratch = new List<int>();
        private Func<int, bool> _outsideStreetFilter;
        private int _outsideNetwork = -1;

        internal int PendingMoveIns => _moveInPending.Count - _moveInActive.Count;
        internal int ActiveMoveIns => _moveInActive.Count;
        internal bool IsActiveMoveIn(int home) => _moveInActive.Contains(home);

        private sealed class OutsideConnection
        {
            internal int Gate, Bank, Heading;
            internal bool Export;
            internal float HighwayLength;
            internal float StreetOffset = .19f;
            internal readonly List<HighwayLeg> Highway = new List<HighwayLeg>();
        }

        private void RegisterMoveInFoundations(List<(int X, int Z, CityCell Cell)> changes)
        {
            if (changes == null) return;
            foreach (var (x, z, previous) in changes)
                if ((previous.Type != CellType.Residential || previous.IsBuildingPart) &&
                    IsMoveInHome(CellIndex(x, z)))
                    _moveInPending.Add(CellIndex(x, z));
        }

        internal bool IsMoveInHome(int lot) => (uint)lot < GridSize * GridSize &&
            _cells[lot / GridSize, lot % GridSize].Type == CellType.Residential &&
            !_cells[lot / GridSize, lot % GridSize].IsBuildingPart;

        private void ForgetRemovedFoundation(int lot, CityCell previous)
        {
            if (previous.Type == CellType.Residential && !previous.IsBuildingPart && !IsMoveInHome(lot))
            {
                _moveInPending.Remove(lot);
                _moveInActive.Remove(lot);
            }
        }

        internal bool TryDispatchMoveIn(Func<int, bool> ready, out int home)
        {
            home = -1;
            if (_moveInActive.Count >= MoveInLimit) return false;
            foreach (int candidate in _moveInPending)
            {
                if (_moveInActive.Contains(candidate) || !ready(candidate)) continue;
                _moveInActive.Add(candidate);
                home = candidate;
                return true;
            }
            return false;
        }

        internal void FinishMoveIn(int home, bool arrived)
        {
            if (!_moveInActive.Remove(home)) return;
            if (arrived) _moveInPending.Remove(home);
        }

        private void SaveMoveIns(CitySnapshot snapshot)
        {
            if (_moveInPending.Count == 0) return;
            snapshot.pendingMoveIns = new int[_moveInPending.Count];
            _moveInPending.CopyTo(snapshot.pendingMoveIns);
        }

        private bool RestoreMoveIns(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < OutsideTrafficSchemaVersion || snapshot.pendingMoveIns == null) return true;
            foreach (int lot in snapshot.pendingMoveIns)
                if (IsMoveInHome(lot)) _moveInPending.Add(lot);
            return true;
        }

        internal bool TryFindOutsideRoute(int localRoad, bool export, OutsideRoute result)
        {
            result.Clear();
            if ((uint)localRoad >= GridSize * GridSize || _mapGates.Count == 0 || _diamonds.Count == 0 && _presetRamps.Count == 0) return false;
            RefreshOutsideConnections();

            _outsideStreetFilter ??= IsOutsideStreet;
            float bestLength = float.PositiveInfinity;
            foreach (var connection in _outsideConnections)
            {
                if (connection.Export != export || connection.HighwayLength >= bestLength) continue;
                int start = export ? localRoad : connection.Bank;
                int goal = export ? connection.Bank : localRoad;
                var bankTurns = RoadConnections.All & ~(RoadConnections)(1 << (connection.Heading ^ 1));
                _outsideStreetScratch.Clear();
                if (start != goal && !Roads.TryFindPath(start / GridSize, start % GridSize,
                    goal / GridSize, goal % GridSize, _outsideStreetScratch,
                    export ? RoadConnections.All : bankTurns, export ? bankTurns : RoadConnections.All,
                    canDrive: _outsideStreetFilter))
                    continue;
                float length = connection.HighwayLength + _outsideStreetScratch.Count * ElevatedHighway.TileSize;
                if (length >= bestLength) continue;
                bestLength = length;
                result.Clear();
                result.Highway.AddRange(connection.Highway);
                result.Streets.AddRange(_outsideStreetScratch);
                result.Road = start;
                result.BankHeading = connection.Heading;
                result.Gate = connection.Gate;
                result.StreetOffset = connection.StreetOffset;
            }
            return result.Highway.Count != 0;
        }

        private bool IsOutsideStreet(int cell) => !Roads.IsHighway(cell / GridSize, cell % GridSize);

        private void RefreshOutsideConnections()
        {
            if (_outsideNetwork == HighwayNetworkVersion) return;
            _outsideNetwork = HighwayNetworkVersion;
            _outsideConnections.Clear();
            foreach (var diamond in _diamonds.Values)
            foreach (var ramp in diamond.Ramps)
            foreach (var pair in _mapGates)
            {
                var connection = new OutsideConnection { Gate = pair.Key, Bank = ramp.Bank, Export = ramp.Entrance };
                if (!TryFindDiamondRoute(diamond, ramp, pair.Value.Position, connection.Highway)) continue;
                foreach (var leg in connection.Highway) connection.HighwayLength += leg.Length;
                ramp.Sample(ramp.Entrance ? 0f : ramp.Length, out RoadPoint bearing, out _, out _);
                connection.Heading = Math.Abs(bearing.X) > Math.Abs(bearing.Z)
                    ? (bearing.X > 0f ? 1 : 0) : (bearing.Z > 0f ? 3 : 2);
                _outsideConnections.Add(connection);
            }
            foreach (var ramp in _presetRamps.Values)
            foreach (var pair in _mapGates)
            {
                var connection = new OutsideConnection
                {
                    Gate = pair.Key, Bank = ramp.Saved.road, Export = ramp.Saved.entrance,
                    Heading = ramp.Heading, StreetOffset = HighwayRamp.StreetLane
                };
                if (!TryFindPresetRampRoute(ramp, pair.Value.Position, connection.Highway)) continue;
                foreach (var leg in connection.Highway) connection.HighwayLength += leg.Length;
                _outsideConnections.Add(connection);
            }
        }

        internal bool IsOutsideStreetRouteValid(int start, int initialHeading, IReadOnlyList<int> directions, int first)
        {
            for (int i = first; i < directions.Count; i++)
            {
                int direction = directions[i];
                int x = start / GridSize, z = start % GridSize;
                if ((Roads.GetVehicleTurns(x, z, initialHeading) & (RoadConnections)(1 << direction)) == 0) return false;
                start += direction == 0 ? -GridSize : direction == 1 ? GridSize : direction == 2 ? -1 : 1;
                initialHeading = Roads.NextArrival(x, z, initialHeading, direction);
                if (!IsOutsideStreet(start)) return false;
            }
            return true;
        }
    }
}
