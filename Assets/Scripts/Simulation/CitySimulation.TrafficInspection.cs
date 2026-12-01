using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum TrafficInspectionStatus { Unavailable, Updating, Ready }

    internal sealed class TrafficFlowPair
    {
        internal readonly int Origin, Destination;
        internal int Trips { get; private set; }
        internal int[] Route { get; private set; }

        // Only paths for the inspected tile are compared. Count identical paths once.
        private List<(int[] Path, int Trips)> _routes = new List<(int[], int)>();
        private int _bestTrips;

        internal TrafficFlowPair(int origin, int destination)
        {
            Origin = origin;
            Destination = destination;
        }

        internal void Add(List<int> path, int trips)
        {
            Trips += trips;
            for (int i = 0; i < _routes.Count; i++)
            {
                var variant = _routes[i];
                if (variant.Path.Length != path.Count) continue;
                int step = 0;
                while (step < path.Count && path[step] == variant.Path[step]) step++;
                if (step != path.Count) continue;
                variant.Trips += trips;
                _routes[i] = variant;
                ChooseRoute(variant.Path, variant.Trips);
                return;
            }
            int[] copy = path.ToArray();
            _routes.Add((copy, trips));
            ChooseRoute(copy, trips);
        }

        private void ChooseRoute(int[] path, int trips)
        {
            if (trips <= _bestTrips) return;
            _bestTrips = trips;
            Route = path;
        }

        internal void Publish() => _routes = null;
    }

    internal sealed class TrafficDirectionFlow
    {
        internal int CarTrips, TruckTrips, UnpairedCarTrips;
        internal int CarLoad, TruckLoad, BusLoad;
        internal TrafficFlowPair[] Commuters = Array.Empty<TrafficFlowPair>();
        internal TrafficFlowPair[] Trucks = Array.Empty<TrafficFlowPair>();
        internal long TotalLoad => (long)CarLoad + TruckLoad + BusLoad;
        internal double TruckLoadShare => TotalLoad == 0 ? 0 : 100d * TruckLoad / TotalLoad;
    }

    internal sealed class TrafficFlowSnapshot
    {
        internal readonly int Road;
        internal readonly int UnitsPerCar;
        internal readonly long Tick;
        internal readonly RoadConnections Directions;
        private readonly TrafficDirectionFlow[] _flows = new TrafficDirectionFlow[4];
        private readonly Dictionary<(int Heading, bool Truck, int Origin, int Destination), TrafficFlowPair> _pairs =
            new Dictionary<(int, bool, int, int), TrafficFlowPair>();

        internal TrafficFlowSnapshot(int road, RoadConnections directions, int scale, long tick = 0)
        {
            Road = road;
            Directions = directions;
            UnitsPerCar = scale;
            Tick = tick;
            for (int i = 0; i < _flows.Length; i++) _flows[i] = new TrafficDirectionFlow();
        }

        internal TrafficDirectionFlow Flow(int heading) => _flows[heading];

        internal void AddRoute(List<int> path, int origin, int destination, int trips, int load, bool truck)
        {
            int countedHeadings = 0;
            for (int i = 0; i < path.Count; i++)
            {
                if (path[i] != Road) continue;
                int next = i + 1 < path.Count ? path[i + 1] : -1;
                int previous = i > 0 ? path[i - 1] : -1;
                int heading = Heading(previous, next);
                if (heading < 0) continue;
                var flow = _flows[heading];
                if (truck) flow.TruckLoad += load;
                else flow.CarLoad += load;
                int bit = 1 << heading;
                if ((countedHeadings & bit) != 0) continue;
                countedHeadings |= bit;
                if (truck) flow.TruckTrips += trips;
                else flow.CarTrips += trips;
                var key = (heading, truck, origin, destination);
                if (!_pairs.TryGetValue(key, out var pair))
                    _pairs.Add(key, pair = new TrafficFlowPair(origin, destination));
                pair.Add(path, trips);
            }
        }

        internal void AddLocal(int previous, int next, int trips, int load)
        {
            int heading = Heading(previous, next);
            if (heading < 0) return;
            var flow = _flows[heading];
            flow.CarTrips += trips;
            flow.UnpairedCarTrips += trips;
            flow.CarLoad += load;
        }

        internal void AddBus(int heading, int load)
        {
            if (Allows(heading)) _flows[heading].BusLoad += load;
        }

        private bool Allows(int heading) => (Directions & (RoadConnections)(1 << heading)) != 0;

        private int Heading(int previous, int next)
        {
            int step = next >= 0 ? next - Road : previous >= 0 ? Road - previous : 0;
            int heading = step switch
            {
                -CitySimulation.GridSize => 0,
                CitySimulation.GridSize => 1,
                -1 => 2,
                1 => 3,
                _ => -1
            };
            return heading >= 0 && Allows(heading) ? heading : -1;
        }

        internal void Publish()
        {
            foreach (var entry in _pairs)
            {
                var (heading, truck, _, _) = entry.Key;
                var pair = entry.Value;
                pair.Publish();
                var flow = _flows[heading];
                if (truck) Insert(ref flow.Trucks, pair);
                else Insert(ref flow.Commuters, pair);
            }
            _pairs.Clear();
        }

        private static void Insert(ref TrafficFlowPair[] top, TrafficFlowPair pair)
        {
            int index = 0;
            while (index < top.Length && Before(top[index], pair)) index++;
            if (index >= 3) return;
            if (top.Length < 3) Array.Resize(ref top, top.Length + 1);
            for (int i = top.Length - 1; i > index; i--) top[i] = top[i - 1];
            top[index] = pair;
        }

        private static bool Before(TrafficFlowPair a, TrafficFlowPair b) =>
            a.Trips > b.Trips || a.Trips == b.Trips &&
            (a.Origin < b.Origin || a.Origin == b.Origin && a.Destination < b.Destination);
    }

    public sealed partial class CitySimulation
    {
        private int _inspectedTrafficRoad = -1, _inspectionWorkRoad = -1;
        private TrafficFlowSnapshot _publishedTrafficInspection;

        internal void InspectTrafficRoad(int road) => _inspectedTrafficRoad = road;

        internal RoadConnections TrafficInspectionDirections(int road)
        {
            if ((uint)road >= GridSize * GridSize) return RoadConnections.None;
            int x = road / GridSize, z = road % GridSize;
            CityCell cell = _cells[x, z];
            if (cell.Type != CellType.Road) return RoadConnections.None;
            if (cell.RoadType == RoadType.OneWay) return cell.OneWayExit;
            RoadConnections directions = Roads.GetVehicleExits(x, z);
            RoadConnections neighbors = Roads.GetConnections(x, z);
            int connected = (int)neighbors;
            // A dead end can have traffic arriving even when there is no onward movement.
            if ((connected & (connected - 1)) != 0) return directions;
            for (int i = 0; i < 4; i++)
            {
                RoadConnections bit = (RoadConnections)(1 << i);
                RoadConnections intoRoad = (RoadConnections)(1 << (i ^ 1));
                if ((neighbors & bit) == 0) continue;
                var (dx, dz) = RoadGraph.Offset(bit);
                if ((Roads.GetVehicleExits(x + dx, z + dz) & intoRoad) != 0)
                    directions |= intoRoad;
            }
            return directions;
        }

        internal TrafficInspectionStatus TrafficInspection(int road, out TrafficFlowSnapshot snapshot)
        {
            snapshot = null;
            if ((uint)road >= GridSize * GridSize || _cells[road / GridSize, road % GridSize].Type != CellType.Road)
                return TrafficInspectionStatus.Unavailable;
            if (_trafficDirty || _publishedTrafficInspection?.Road != road)
                return _inspectedTrafficRoad == road ? TrafficInspectionStatus.Updating : TrafficInspectionStatus.Unavailable;
            snapshot = _publishedTrafficInspection;
            return TrafficInspectionStatus.Ready;
        }

        private sealed partial class TrafficCalculation
        {
            private readonly List<int> _inspectedPath = new List<int>();
            private TrafficFlowSnapshot Inspection => _pass == 1 ? _result.Inspection : null;

            private void ObserveCommute(int state, Cluster source, Cluster target, int trips, int load)
            {
                var inspection = Inspection;
                if (inspection == null) return;
                _inspectedPath.Clear();
                for (int route = state; route >= 0; route = _parent[route])
                    _inspectedPath.Add(StateRoad(route));
                _inspectedPath.Reverse();
                inspection.AddRoute(_inspectedPath, source.WorkerPoint - 1, target.JobPoint - 1, trips, load, truck: false);
            }

            private void ObserveCargo(int origin, int destination, int start, int join, int state, int joinState,
                int trips, bool localHit)
            {
                var inspection = Inspection;
                if (inspection == null || !localHit && !_cargoJoins.ContainsKey(inspection.Road)) return;
                _inspectedPath.Clear();
                for (int index = start; index != join; index = _localParent[index])
                    _inspectedPath.Add(index);
                int offset = _inspectedPath.Count;
                for (int cursor = state; ; cursor = _parent[cursor])
                {
                    _inspectedPath.Add(StateRoad(cursor));
                    if (cursor == joinState) break;
                }
                _inspectedPath.Reverse(offset, _inspectedPath.Count - offset);
                inspection.AddRoute(_inspectedPath, origin, destination, trips, trips * TruckCarEquivalent * _trafficScale, truck: true);
            }

            private void ObserveTruckLeg(int origin, int destination, int[] roads, int start, int localStart = -1)
            {
                var inspection = Inspection;
                if (inspection == null) return;
                int join = roads[start];
                bool found = Array.IndexOf(roads, inspection.Road, start) >= 0;
                for (int i = localStart; !found && i >= 0 && i != join; i = _localParent[i])
                    found = i == inspection.Road;
                if (!found) return;
                _inspectedPath.Clear();
                for (int i = localStart; i >= 0 && i != join; i = _localParent[i]) _inspectedPath.Add(i);
                for (int i = start; i < roads.Length; i++) _inspectedPath.Add(roads[i]);
                inspection.AddRoute(_inspectedPath, origin, destination, 1, TruckCarEquivalent * _trafficScale, truck: true);
            }
        }
    }
}
