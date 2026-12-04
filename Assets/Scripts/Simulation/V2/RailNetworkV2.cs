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
            internal bool Freight, Shuttle, Returning;
            internal EntityId Origin, Destination;
        }

        public const float CarSpacing = 12, BogieSpacing = 7;
        private readonly EntityPool<RailNode> _nodes = new EntityPool<RailNode>();
        private readonly EntityPool<RailEdge> _edges = new EntityPool<RailEdge>();
        private readonly EntityPool<Train> _trains = new EntityPool<Train>();
        private readonly SpatialHash2D _index;
        private readonly RouteGraph _routes = new RouteGraph();
        private readonly List<EntityId> _edgeIds = new List<EntityId>(), _trainIds = new List<EntityId>();
        private readonly List<int> _path = new List<int>();
        public IReadOnlyList<EntityId> Edges => _edgeIds;
        public IReadOnlyList<EntityId> Trains => _trainIds;
        public int Version => _edgeIds.Count;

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

        public EntityId AddEdge(EntityId from, EntityId to, CubicBezier3D curve) => RestoreEdge(default, from, to, curve);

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
            _edgeIds.Add(id);
            _index.Insert(id, curve.ComputeBounds2D());
            return id;
        }

        public bool TryGetEdge(EntityId id, out RailEdge edge) => _edges.TryGet(id, out edge);
        public void QueryRails(Bounds2D bounds, List<EntityId> results) => _index.QueryBounds(bounds, results);
        public int CarCount(EntityId id) => _trains.GetRef(id).Cars;
        public bool IsFreight(EntityId id) => _trains.GetRef(id).Freight;

        internal bool CanRunPassenger(EntityId start, EntityId end)
        {
            if (!_nodes.TryGet(start, out var a) || !_nodes.TryGet(end, out var b) ||
                !_routes.Find(a.Vertex, b.Vertex, RoadLaneAgents.Freight, 1, _path)) return false;
            float length = 0;
            foreach (int e in _path) length += _edges.GetRef(_edgeIds[e]).Curve.Length;
            return length > CarSpacing * PassengerCars;
        }

        internal const int PassengerCars = 3;
        internal const int PassengerPrice = 950 + 2 * 315;
        internal bool AddShuttle(EntityId start, EntityId end, float distance = -1, bool returning = false)
        {
            var id = DispatchTrain(start, end, PassengerCars, 12);
            if (!id.IsValid) return false;
            var t = _trains.GetRef(id);
            t.Shuttle = true;
            t.Origin = start;
            t.Destination = end;
            t.Returning = returning;
            if (distance >= 0) t.Distance = Math.Clamp(distance, (PassengerCars - .5f) * CarSpacing, t.Stations[t.Route.Length] - .5f * CarSpacing);
            return true;
        }

        internal SavedShuttle[] SaveShuttles()
        {
            var saved = new List<SavedShuttle>();
            foreach (var id in _trainIds)
            {
                var t = _trains.GetRef(id);
                if (t.Shuttle) saved.Add(new SavedShuttle { Start = new SavedId(t.Origin), End = new SavedId(t.Destination),
                    Distance = CitySnapshotV2.Quantize(t.Distance), Returning = t.Returning });
            }
            return saved.ToArray();
        }

        public EntityId DispatchTrain(EntityId start, EntityId end, int cars, float speed, bool freight = false)
        {
            if (cars <= 0 || !float.IsFinite(speed) || speed <= 0 ||
                !_nodes.TryGet(start, out var from) || !_nodes.TryGet(end, out var to) ||
                !_routes.Find(from.Vertex, to.Vertex, RoadLaneAgents.Freight, 1, _path) || _path.Count == 0) return default;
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
            train.Distance = (cars - .5f) * CarSpacing;
            if (train.Distance >= train.Stations[_path.Count] - CarSpacing * .5f) return default;
            var id = _trains.Allocate(train);
            _trainIds.Add(id);
            return id;
        }

        public bool HasArrived(EntityId id) => _trains.TryGet(id, out var train) &&
            train.Distance >= train.Stations[train.Route.Length] - CarSpacing * .5f;

        public bool RemoveTrain(EntityId id)
        {
            if (!_trains.Release(id)) return false;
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
