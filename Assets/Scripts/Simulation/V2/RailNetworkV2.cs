using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public struct RailNode
    {
        public EntityId Id;
        public Vec3 Position;
        internal int Vertex;
    }

    public struct RailEdge
    {
        public EntityId Id, Start, End;
        public CubicBezier3D Curve;
    }

    public struct RailStationAccess
    {
        public EntityId BuildingId, RailNodeId;
        public RoadAccessPoint Road;
    }

    public sealed class RailNetworkV2
    {
        private sealed class Train
        {
            internal RailEdge[] Route;
            internal bool[] Forward;
            internal float[] Stations;
            internal float Distance, Speed;
            internal int Cars;
            internal bool Freight, Shuttle, Returning, Second;
            internal RailEngine Engine = RailEngine.Legacy;
            internal EntityId Origin, Destination;
        }

        internal static int TrackCost(float length) => (int)Math.Ceiling(length / CityBuildRules.MetersPerCell * CityBuildRules.RailTileCost);

        public const float CarSpacing = 12, BogieSpacing = 7;
        private readonly EntityPool<RailNode> _nodes = new EntityPool<RailNode>();
        private readonly EntityPool<RailEdge> _edges = new EntityPool<RailEdge>();
        private readonly EntityPool<Train> _trains = new EntityPool<Train>();
        private readonly SpatialHash2D _index;
        private RouteGraph _routes = new RouteGraph();
        private readonly List<EntityId> _edgeIds = new List<EntityId>(), _trainIds = new List<EntityId>();
        private readonly List<int> _path = new List<int>();
        public IReadOnlyList<EntityId> Edges => _edgeIds;
        public IReadOnlyList<EntityId> Trains => _trainIds;
        public int Version { get; private set; }

        public RailNetworkV2(float worldSize = 2048) => _index = new SpatialHash2D(worldSize, 16);

        public void CopyNodeIds(List<EntityId> ids) => _nodes.CopyAliveIds(ids);
        public bool TryGetNode(EntityId id, out RailNode node) => _nodes.TryGet(id, out node);

        internal void RestoreNode(EntityId id, Vec3 position)
        {
            if (!id.IsValid || _nodes.IsIndexOccupied(id.Index) || !float.IsFinite(position.LengthSq))
                throw new ArgumentException("Invalid saved rail node.");
            _nodes.RestoreAt(id, new RailNode { Id = id, Position = position, Vertex = _routes.Add(position) });
        }

        public EntityId AddNode(Vec3 position)
        {
            if (!float.IsFinite(position.LengthSq)) throw new ArgumentException("Invalid rail position.");
            var id = _nodes.Allocate();
            _nodes.GetRef(id) = new RailNode { Id = id, Position = position, Vertex = _routes.Add(position) };
            return id;
        }

        internal event Action<Bounds2D> TrackAdded;
        public EntityId AddEdge(EntityId from, EntityId to, CubicBezier3D curve)
        {
            return AddTrackedEdge(default, from, to, curve);
        }

        internal EntityId AddTrackedEdge(EntityId id, EntityId from, EntityId to, CubicBezier3D curve)
        {
            id = RestoreEdge(id, from, to, curve);
            TrackAdded?.Invoke(curve.ComputeBounds2D(4));
            return id;
        }

        internal EntityId RestoreEdge(EntityId id, EntityId from, EntityId to, CubicBezier3D curve)
        {
            if (!_nodes.TryGet(from, out var a) || !_nodes.TryGet(to, out var b) || from == to ||
                !(curve.Length > 0) || !float.IsFinite(curve.Length) ||
                Vec3.DistanceSq(a.Position, curve.P0) > 1e-8f || Vec3.DistanceSq(b.Position, curve.P3) > 1e-8f)
                throw new ArgumentException("Invalid rail endpoints or curve.");
            if (!id.IsValid) id = _edges.Allocate();
            else if (_edges.IsIndexOccupied(id.Index)) throw new ArgumentException("Duplicate rail edge.");
            _edges.RestoreAt(id, new RailEdge { Id = id, Start = from, End = to, Curve = curve });
            _routes.Link(a.Vertex, b.Vertex, _edgeIds.Count, curve.Length, RoadLaneAgents.Freight);
            _routes.Link(b.Vertex, a.Vertex, _edgeIds.Count, curve.Length, RoadLaneAgents.Freight);
            Version++;
            _edgeIds.Add(id);
            _index.Insert(id, curve.ComputeBounds2D());
            return id;
        }

        // Graph tags are positions in _edgeIds. Rebuild only on topology edits.
        private void RebuildGraph()
        {
            _routes = new RouteGraph();
            var nodes = new List<EntityId>();
            CopyNodeIds(nodes);
            foreach (var id in nodes)
            {
                ref var node = ref _nodes.GetRef(id);
                node.Vertex = _routes.Add(node.Position);
            }
            for (int i = 0; i < _edgeIds.Count; i++)
            {
                var edge = _edges.GetRef(_edgeIds[i]);
                int a = _nodes.GetRef(edge.Start).Vertex, b = _nodes.GetRef(edge.End).Vertex;
                _routes.Link(a, b, i, edge.Curve.Length, RoadLaneAgents.Freight);
                _routes.Link(b, a, i, edge.Curve.Length, RoadLaneAgents.Freight);
            }
        }

        private readonly Dictionary<EntityId, (RailEdge Original, EntityId Tail)> _splits = new Dictionary<EntityId, (RailEdge, EntityId)>();

        internal bool IsPlatformSplit(EntityId node) => _splits.ContainsKey(node);

        internal void UndoPlatformSplit(EntityId middle)
        {
            if (!_splits.TryGetValue(middle, out var split) ||
                !_edges.TryGet(split.Original.Id, out var left) || !_edges.TryGet(split.Tail, out var right) ||
                left.End != middle || right.Start != middle || right.End != split.Original.End) return;
            foreach (var id in _edgeIds)
            {
                var edge = _edges.GetRef(id);
                if (id != left.Id && id != right.Id && (edge.Start == middle || edge.End == middle)) return;
            }
            foreach (var id in _trainIds)
            {
                var train = _trains.GetRef(id);
                int i = Array.FindIndex(train.Route, part => part.Id == left.Id || part.Id == right.Id);
                if (i < 0) continue;
                int cost = train.Shuttle ? OperatingCost(train) : 0;
                var route = new List<RailEdge>(train.Route);
                var directions = new List<bool>(train.Forward);
                route[i] = split.Original;
                route.RemoveAt(i + 1);
                directions.RemoveAt(i + 1);
                UpdateRoute(train, route, directions, cost);
            }
            _edges.GetRef(left.Id) = split.Original;
            _index.Update(left.Id, split.Original.Curve.ComputeBounds2D());
            _index.Remove(right.Id);
            Version++;
            _edgeIds.Remove(right.Id);
            _edges.Release(right.Id);
            _nodes.Release(middle);
            _splits.Remove(middle);
            RebuildGraph();
        }

        internal EntityId SplitPlatform(RailEdge edge, float t)
        {
            edge.Curve.Split(t, out var left, out var right);
            var middle = AddNode(left.P3);
            var first = new RailEdge { Id = edge.Id, Start = edge.Start, End = middle, Curve = left };
            _edges.GetRef(first.Id) = first;
            _index.Update(first.Id, left.ComputeBounds2D());
            var secondId = RestoreEdge(default, middle, edge.End, right);
            var second = _edges.GetRef(secondId);
            _splits[middle] = (edge, secondId);
            RebuildGraph();
            foreach (var id in _trainIds)
            {
                var train = _trains.GetRef(id);
                int i = Array.FindIndex(train.Route, part => part.Id == edge.Id);
                if (i < 0) continue;
                int cost = train.Shuttle ? OperatingCost(train) : 0;
                var route = new List<RailEdge>(train.Route);
                var directions = new List<bool>(train.Forward);
                bool forward = directions[i];
                route[i] = forward ? first : second;
                route.Insert(i + 1, forward ? second : first);
                directions.Insert(i + 1, forward);
                UpdateRoute(train, route, directions, cost);
            }
            return middle;
        }

        private void UpdateRoute(Train train, List<RailEdge> route, List<bool> directions, int cost)
        {
            train.Route = route.ToArray();
            train.Forward = directions.ToArray();
            train.Stations = new float[route.Count + 1];
            for (int j = 0; j < route.Count; j++)
                train.Stations[j + 1] = train.Stations[j] + route[j].Curve.Length;
            if (train.Shuttle) PassengerOperatingCost += OperatingCost(train) - cost;
        }

        internal Func<bool> RemoveStationTrains(EntityId node) =>
            DetachTrains(train => Group(train.Origin) == Group(node) || Group(train.Destination) == Group(node));

        private Func<bool> DetachTrains(Predicate<Train> match)
        {
            var removed = new List<(EntityId Id, Train Value)>();
            for (int i = _trainIds.Count - 1; i >= 0; i--)
            {
                var id = _trainIds[i];
                var train = _trains.GetRef(id);
                if (!match(train)) continue;
                removed.Add((id, train));
                RemoveTrain(id);
            }
            return () =>
            {
                foreach (var entry in removed)
                {
                    if (_trains.IsIndexOccupied(entry.Id.Index)) return false;
                    foreach (var edge in entry.Value.Route)
                        if (!_edges.TryGet(edge.Id, out var current) || current.End != edge.End || current.Start != edge.Start) return false;
                }
                for (int i = removed.Count - 1; i >= 0; i--)
                {
                    var entry = removed[i];
                    _trains.RestoreAt(entry.Id, entry.Value);
                    _trainIds.Add(entry.Id);
                    if (entry.Value.Shuttle) PassengerOperatingCost += OperatingCost(entry.Value);
                }
                return true;
            };
        }

        internal bool TryRemoveTrack(EntityId id, out Func<bool> undo, out Func<bool> redo)
        {
            undo = redo = null;
            if (!_edges.TryGet(id, out var track)) return false;
            Func<bool> restoreTrains = null;
            if (!Remove()) return false;
            undo = () =>
            {
                if (_edges.IsIndexOccupied(id.Index) || !_nodes.IsAlive(track.Start) || !_nodes.IsAlive(track.End)) return false;
                RestoreEdge(id, track.Start, track.End, track.Curve);
                if (restoreTrains()) return true;
                RemoveEdge(id);
                return false;
            };
            redo = Remove;
            return true;

            bool Remove()
            {
                if (!_edges.IsAlive(id)) return false;
                restoreTrains = DetachTrains(train =>
                {
                    foreach (var edge in train.Route) if (edge.Id == id) return true;
                    return false;
                });
                return RemoveEdge(id);
            }
        }

        public bool RemoveEdge(EntityId id)
        {
            if (!_edges.TryGet(id, out _)) return false;
            for (int i = _trainIds.Count - 1; i >= 0; i--)
                foreach (var track in _trains.GetRef(_trainIds[i]).Route)
                    if (track.Id == id) { RemoveTrain(_trainIds[i]); break; }
            _index.Remove(id);
            _edges.Release(id);
            Version++;
            _edgeIds.Remove(id);
            RebuildGraph();
            return true;
        }

        public bool RemoveNode(EntityId id)
        {
            if (!_nodes.IsAlive(id)) return false;
            for (int i = _edgeIds.Count - 1; i >= 0; i--)
            {
                var edge = _edges.GetRef(_edgeIds[i]);
                if (edge.Start == id || edge.End == id) RemoveEdge(edge.Id);
            }
            _nodes.Release(id);
            return true;
        }

        public bool TryGetEdge(EntityId id, out RailEdge edge) => _edges.TryGet(id, out edge);
        public void QueryRails(Bounds2D bounds, List<EntityId> results) => _index.QueryBounds(bounds, results);
        public int CarCount(EntityId id) => _trains.GetRef(id).Cars;
        public bool IsFreight(EntityId id) => _trains.GetRef(id).Freight;

        private readonly HashSet<int> _excludedTracks = new HashSet<int>();
        internal RailEngine EngineOf(EntityId id) => _trains.GetRef(id).Engine;

        internal int PassengerOperatingCost { get; private set; }
        private static int OperatingCost(Train t)
        {
            int length = (int)Math.Ceiling(t.Stations[t.Route.Length] / 4);
            return TransportRules.PassengerOperations(t.Engine, t.Cars - 1, length);
        }

        private readonly Dictionary<EntityId, EntityId> _platformGroups = new Dictionary<EntityId, EntityId>();
        internal void BindPlatform(EntityId primary, EntityId alternate)
        {
            if (primary != alternate) _platformGroups[alternate] = primary;
        }
        private EntityId Group(EntityId node) => _platformGroups.TryGetValue(node, out var primary) ? primary : node;

        private Train Shuttle(EntityId start, EntityId end, bool second)
        {
            foreach (var id in _trainIds)
            {
                var train = _trains.GetRef(id);
                if (train.Shuttle && train.Second == second &&
                    ((Group(train.Origin) == Group(start) && Group(train.Destination) == Group(end)) ||
                     (Group(train.Origin) == Group(end) && Group(train.Destination) == Group(start)))) return train;
            }
            return null;
        }

        internal RailTrainQuote QuotePassenger(EntityId start, EntityId end, RailEngine engine, int wagons,
            bool second, int funds, out RailEngine existingEngine)
        {
            var existing = Shuttle(start, end, second);
            existingEngine = existing?.Engine ?? RailEngine.None;
            if (wagons < 1 || wagons > TransportRules.RailWagonLimit(engine))
                return new RailTrainQuote(RailPurchaseIssue.Wagons);
            if (start == end || !_nodes.TryGet(start, out var a) || !_nodes.TryGet(end, out var b))
                return new RailTrainQuote(RailPurchaseIssue.Route);
            float length;
            if (existing != null) length = existing.Stations[existing.Route.Length];
            else
            {
                _excludedTracks.Clear();
                if (second)
                {
                    var first = Shuttle(start, end, false);
                    if (first == null) return new RailTrainQuote(RailPurchaseIssue.FirstTrain);
                    foreach (var track in first.Route) _excludedTracks.Add(_edgeIds.IndexOf(track.Id));
                }
                if (!_routes.Find(a.Vertex, b.Vertex, RoadLaneAgents.Freight, 1, _path, excluded: _excludedTracks))
                    return new RailTrainQuote(second ? RailPurchaseIssue.SecondTrack : RailPurchaseIssue.Route);
                length = 0;
                foreach (int tag in _path) length += _edges.GetRef(_edgeIds[tag]).Curve.Length;
            }
            int price = TransportRules.RailTrainCost(engine, wagons, false);
            float required = (wagons + 1) * CarSpacing;
            return new RailTrainQuote(length <= required ? RailPurchaseIssue.Platform :
                funds < price ? RailPurchaseIssue.Funds : RailPurchaseIssue.Ready,
                price, operating: TransportRules.PassengerOperations(engine, wagons, (int)Math.Ceiling(length / 4)), capacity: wagons * 40, length: required, platform: length);
        }

        internal bool SetPassenger(EntityId start, EntityId end, RailEngine engine, int wagons, bool second,
            int funds, out int price, float distance = -1, bool returning = false)
        {
            var quote = QuotePassenger(start, end, engine, wagons, second, funds, out _);
            price = quote.Price;
            if (quote.Issue != RailPurchaseIssue.Ready) return false;
            var train = Shuttle(start, end, second);
            int existingCost = train == null ? 0 : OperatingCost(train);
            if (train == null)
            {
                var id = DispatchPath(start, wagons + 1, 12, false);
                if (!id.IsValid) return false;
                train = _trains.GetRef(id);
                train.Shuttle = true;
                train.Second = second;
                train.Origin = start;
                train.Destination = end;
            }
            if (existingCost != 0) PassengerOperatingCost -= existingCost;
            train.Engine = engine;
            train.Cars = wagons + 1;
            train.Distance = Math.Clamp(distance >= 0 ? distance : train.Distance,
                (train.Cars - .5f) * CarSpacing, train.Stations[train.Route.Length] - .5f * CarSpacing);
            PassengerOperatingCost += OperatingCost(train);
            if (distance >= 0) train.Returning = returning;
            return true;
        }

        internal SavedShuttle[] SaveShuttles()
        {
            var saved = new List<SavedShuttle>();
            foreach (var id in _trainIds)
            {
                var t = _trains.GetRef(id);
                if (!t.Shuttle) continue;
                var trackIds = new SavedId[t.Route.Length];
                for (int i = 0; i < trackIds.Length; i++) trackIds[i] = new SavedId(t.Route[i].Id);
                saved.Add(new SavedShuttle { Start = new SavedId(t.Origin), End = new SavedId(t.Destination), Track = trackIds,
                    Engine = (byte)t.Engine, Wagons = (byte)(t.Cars - 1), Second = t.Second,
                    Distance = CitySnapshotV2.Quantize(t.Distance), Returning = t.Returning });
            }
            return saved.ToArray();
        }

        internal bool RestoreShuttle(in SavedShuttle saved, bool deferPairCheck = false)
        {
            var start = saved.Start.Value;
            var end = saved.End.Value;
            var engine = (RailEngine)saved.Engine;
            if (start == end || saved.Track == null || saved.Track.Length == 0 ||
                saved.Wagons < 1 || saved.Wagons > TransportRules.RailWagonLimit(engine) ||
                !float.IsFinite(saved.Distance) || saved.Distance < 0 || Shuttle(start, end, saved.Second) != null) return false;
            _path.Clear();
            _excludedTracks.Clear();
            var first = Shuttle(start, end, false);
            if (saved.Second && first == null && !deferPairCheck) return false;
            if (saved.Second && first != null) foreach (var track in first.Route) _excludedTracks.Add(_edgeIds.IndexOf(track.Id));
            var node = start;
            foreach (var track in saved.Track)
            {
                if (!_edges.TryGet(track.Value, out var edge) || (edge.Start != node && edge.End != node)) return false;
                int tag = _edgeIds.IndexOf(track.Value);
                if (!_excludedTracks.Add(tag)) return false;
                _path.Add(tag);
                node = node == edge.Start ? edge.End : edge.Start;
            }
            if (node != end) return false;
            var id = DispatchPath(start, saved.Wagons + 1, 12, false);
            if (!id.IsValid) return false;
            var t = _trains.GetRef(id);
            t.Origin = start;
            t.Destination = end;
            t.Shuttle = true;
            t.Second = saved.Second;
            t.Engine = engine;
            t.Distance = Math.Clamp(saved.Distance, (t.Cars - .5f) * CarSpacing, t.Stations[t.Route.Length] - .5f * CarSpacing);
            t.Returning = saved.Returning;
            PassengerOperatingCost += OperatingCost(t);
            return true;
        }

        internal bool ValidShuttlePairs()
        {
            foreach (var id in _trainIds)
            {
                var train = _trains.GetRef(id);
                if (!train.Second) continue;
                var first = Shuttle(train.Origin, train.Destination, false);
                if (first == null) return false;
                foreach (var a in first.Route)
                    foreach (var b in train.Route)
                        if (a.Id == b.Id) return false;
            }
            return true;
        }

        internal float RouteLength(EntityId start, EntityId end)
        {
            if (!_nodes.TryGet(start, out var from) || !_nodes.TryGet(end, out var to) ||
                !_routes.Find(from.Vertex, to.Vertex, RoadLaneAgents.Freight, 1, _path)) return float.PositiveInfinity;
            float length = 0;
            foreach (int edge in _path) length += _edges.GetRef(_edgeIds[edge]).Curve.Length;
            return length;
        }

        public EntityId DispatchTrain(EntityId start, EntityId end, int cars, float speed, bool freight = false)
        {
            if (cars <= 0 || !float.IsFinite(speed) || speed <= 0 ||
                !_nodes.TryGet(start, out var from) || !_nodes.TryGet(end, out var to) ||
                !_routes.Find(from.Vertex, to.Vertex, RoadLaneAgents.Freight, 1, _path) || _path.Count == 0) return default;
            return DispatchPath(start, cars, speed, freight);
        }

        private EntityId DispatchPath(EntityId start, int cars, float speed, bool freight)
        {
            var origin = start;
            var train = new Train
            {
                Route = new RailEdge[_path.Count],
                Forward = new bool[_path.Count],
                Stations = new float[_path.Count + 1],
                Cars = cars,
                Speed = speed,
                Freight = freight
            };
            for (int i = 0; i < _path.Count; i++)
            {
                var edge = _edges.GetRef(_edgeIds[_path[i]]);
                train.Route[i] = edge;
                train.Forward[i] = edge.Start == start;
                start = train.Forward[i] ? edge.End : edge.Start;
                train.Stations[i + 1] = train.Stations[i] + edge.Curve.Length;
            }
            train.Origin = origin;
            train.Destination = start;
            train.Distance = (cars - .5f) * CarSpacing;
            if (train.Distance >= train.Stations[_path.Count] - CarSpacing * .5f) return default;
            var id = _trains.Allocate(train);
            _trainIds.Add(id);
            return id;
        }

        internal bool HasTrain(EntityId id) => _trains.IsAlive(id);

        public bool HasArrived(EntityId id) => _trains.TryGet(id, out var train) &&
            train.Distance >= train.Stations[train.Route.Length] - CarSpacing * .5f;

        public bool RemoveTrain(EntityId id)
        {
            if (!_trains.TryGet(id, out var t)) return false;
            if (t.Shuttle) PassengerOperatingCost -= OperatingCost(t);
            _trains.Release(id);
            _trainIds.Remove(id);
            return true;
        }

        public void StepTrains(float dt)
        {
            if (!float.IsFinite(dt) || dt <= 0) return;
            foreach (var id in _trainIds)
            {
                var train = _trains.GetRef(id);
                float far = train.Stations[train.Route.Length] - CarSpacing * .5f;
                if (!train.Shuttle) { train.Distance = Math.Min(far, train.Distance + train.Speed * dt); continue; }
                float near = (train.Cars - .5f) * CarSpacing, span = far - near;
                double phase = train.Returning ? 2d * span - (train.Distance - near) : train.Distance - near;
                phase = (phase + train.Speed * (double)dt) % (2d * span);
                train.Returning = phase >= span;
                train.Distance = near + (float)(train.Returning ? 2d * span - phase : phase);
            }
        }

        private static Vec3 Sample(Train train, float distance)
        {
            int i = Array.BinarySearch(train.Stations, distance);
            i = Math.Clamp(i < 0 ? ~i - 1 : i, 0, train.Route.Length - 1);
            var curve = train.Route[i].Curve;
            float local = distance - train.Stations[i];
            curve.SampleAtDistance(train.Forward[i] ? local : curve.Length - local, out var p, out _);
            return p;
        }

        public bool SampleCar(EntityId id, int car, out Vec3 frontBogie, out Vec3 rearBogie,
            out Vec3 frontCoupler, out Vec3 rearCoupler)
        {
            frontBogie = rearBogie = frontCoupler = rearCoupler = default;
            if (!_trains.TryGet(id, out var train) || (uint)car >= train.Cars) return false;
            float station = train.Distance - car * CarSpacing;
            rearBogie = Sample(train, station - BogieSpacing * .5f);
            // Fit the wheelbase as a chord, so the rigid body does not shrink on bends.
            float lo = station + BogieSpacing * .5f, hi = station + CarSpacing * .5f;
            for (int i = 0; i < 16; i++)
            {
                float mid = (lo + hi) * .5f;
                if (Vec3.DistanceSq(Sample(train, mid), rearBogie) < BogieSpacing * BogieSpacing) lo = mid;
                else hi = mid;
            }
            frontBogie = Sample(train, (lo + hi) * .5f);
            frontCoupler = Sample(train, station + CarSpacing * .5f);
            rearCoupler = Sample(train, station - CarSpacing * .5f);
            return true;
        }
    }
}
