using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public struct RailNode
    {
        public EntityId Id;
        public Vec3 Position;
        public bool IsMapGate;
        public bool IsUnderground;
        internal int Vertex;
    }

    public struct RailEdge
    {
        public EntityId Id, Start, End;
        public CubicBezier3D Curve;
        public bool IsDoubleTrack;
        public bool IsUnderground;
    }

    public struct RailStationAccess
    {
        public EntityId BuildingId, RailNodeId;
        public RoadAccessPoint Road;
    }

    public enum RailSignalAspect : byte
    {
        Green = 0,
        Yellow = 1,
        Red = 2
    }

    public sealed partial class RailNetworkV2
    {
        private sealed class Train
        {
            internal RailEdge[] Route;
            internal bool[] Forward;
            internal float[] Stations;
            internal RailStockId[] UnitStockIds;
            internal float[] UnitLengths;
            internal float[] UnitCenterOffsets;
            internal float[] UnitBogieSpacings;
            internal float Distance, CurrentSpeed, MaxSpeed, FrontHalfLength, TailOffsetFromFront, TotalLength;
            internal int Cars;
            internal bool Freight, Metro, WaitingForEntry, BlockedBySignal;
            internal EntityId Origin, Destination;
        }

        internal static int TrackCost(float length) => (int)Math.Ceiling(length * CityBuildRules.RailCostPerMeter);
        internal static int TrackCost(float length, bool isDoubleTrack) => TrackCost(length) * (isDoubleTrack ? 2 : 1);

        public const float CarSpacing = 12, BogieSpacing = 7;
        public const float UndergroundDepthMeters = -8f;
        public const float MapGateBoundaryMargin = 24f;
        public const float DefaultAcceleration = 6.0f;
        public const float DefaultBraking = 8.0f;
        public const float CurveLateralAcceleration = 4.0f;
        public const float MinCurveSpeed = 4.5f;
        public const float SafeFollowingGap = 18.0f;
        private const float CurveLookaheadDistance = 40.0f;
        private int[] _blockCountForward = Array.Empty<int>();
        private int[] _blockCountReverse = Array.Empty<int>();
        private int[] _singleTrackReservedBy = Array.Empty<int>();
        private int _blockCapacity;
        private int _undergroundEdgeCount;
        private readonly EntityPool<RailNode> _nodes = new EntityPool<RailNode>();
        private readonly EntityPool<RailEdge> _edges = new EntityPool<RailEdge>();
        private readonly EntityPool<Train> _trains = new EntityPool<Train>();
        private readonly SpatialHash2D _index;
        private RouteGraph _routes = new RouteGraph();
        private readonly List<EntityId> _edgeIds = new List<EntityId>(), _trainIds = new List<EntityId>();
        private readonly List<EntityId> _nodeScratch = new List<EntityId>();
        private readonly List<int> _path = new List<int>();
        public IReadOnlyList<EntityId> Edges => _edgeIds;
        public IReadOnlyList<EntityId> Trains => _trainIds;
        public float WorldSize { get; }
        public int Version { get; private set; }
        public int UndergroundEdgeCount => _undergroundEdgeCount;
        public bool HasUndergroundEdges => _undergroundEdgeCount > 0;

        public static Vec3 ToUndergroundPosition(Vec3 surfacePoint, ContinuousHeightmap terrain = null)
        {
            float groundY = terrain != null ? terrain.SampleHeight(surfacePoint.X, surfacePoint.Z) : surfacePoint.Y;
            return new Vec3(surfacePoint.X, groundY + UndergroundDepthMeters, surfacePoint.Z);
        }

        public RailNetworkV2(float worldSize = MapGenerator.Size * 4f)
        {
            WorldSize = worldSize;
            _index = new SpatialHash2D(worldSize, 16);
        }

        public bool IsBoundaryPosition(Vec3 position, ContinuousHeightmap terrain = null)
        {
            if (!float.IsFinite(position.X) || !float.IsFinite(position.Z) || !(WorldSize > 0f)) return false;
            if (position.X < 0f || position.Z < 0f || position.X > WorldSize || position.Z > WorldSize) return false;
            bool nearEdge = position.X <= MapGateBoundaryMargin || position.Z <= MapGateBoundaryMargin ||
                position.X >= WorldSize - MapGateBoundaryMargin || position.Z >= WorldSize - MapGateBoundaryMargin;
            if (!nearEdge) return false;
            return terrain == null || terrain.IsLand(position.X, position.Z);
        }

        public void CopyNodeIds(List<EntityId> ids) => _nodes.CopyAliveIds(ids);
        public bool TryGetNode(EntityId id, out RailNode node) => _nodes.TryGet(id, out node);

        public void CopyMapGateNodeIds(List<EntityId> results)
        {
            results.Clear();
            _nodes.CopyAliveIds(_nodeScratch);
            for (int i = 0; i < _nodeScratch.Count; i++)
            {
                var id = _nodeScratch[i];
                if (_nodes.TryGet(id, out var node) && node.IsMapGate)
                    results.Add(id);
            }
        }

        public bool TryRegisterMapGate(EntityId nodeId, ContinuousHeightmap terrain = null)
        {
            if (!_nodes.TryGet(nodeId, out var node) || !IsBoundaryPosition(node.Position, terrain)) return false;
            if (!node.IsMapGate)
            {
                _nodes.GetRef(nodeId).IsMapGate = true;
                Version++;
            }
            return true;
        }

        internal void RestoreNode(EntityId id, Vec3 position, bool isUnderground = false)
        {
            if (!id.IsValid || _nodes.IsIndexOccupied(id.Index) || !float.IsFinite(position.LengthSq))
                throw new ArgumentException("Invalid saved rail node.");
            _nodes.RestoreAt(id, new RailNode
            {
                Id = id,
                Position = position,
                IsMapGate = !isUnderground && IsBoundaryPosition(position),
                IsUnderground = isUnderground,
                Vertex = _routes.Add(position)
            });
        }

        public EntityId AddNode(Vec3 position, bool isMapGate = false, bool isUnderground = false)
        {
            if (!float.IsFinite(position.LengthSq)) throw new ArgumentException("Invalid rail position.");
            var id = _nodes.Allocate();
            _nodes.GetRef(id) = new RailNode
            {
                Id = id,
                Position = position,
                IsMapGate = !isUnderground && (isMapGate || IsBoundaryPosition(position)),
                IsUnderground = isUnderground,
                Vertex = _routes.Add(position)
            };
            return id;
        }

        internal BuildingManagerV2 StationBuildings { get; set; }
        internal event Action<Bounds2D> TrackAdded;
        public EntityId AddEdge(EntityId from, EntityId to, CubicBezier3D curve, bool isDoubleTrack = false, bool isUnderground = false)
        {
            return AddTrackedEdge(default, from, to, curve, isDoubleTrack, isUnderground);
        }

        internal EntityId AddTrackedEdge(EntityId id, EntityId from, EntityId to, CubicBezier3D curve, bool isDoubleTrack = false, bool isUnderground = false)
        {
            id = RestoreEdge(id, from, to, curve, isDoubleTrack, isUnderground);
            TrackAdded?.Invoke(curve.ComputeBounds2D(4));
            return id;
        }

        internal EntityId RestoreEdge(EntityId id, EntityId from, EntityId to, CubicBezier3D curve, bool isDoubleTrack = false, bool isUnderground = false)
        {
            if (!_nodes.TryGet(from, out var a) || !_nodes.TryGet(to, out var b) || from == to ||
                !(curve.Length > 0) || !float.IsFinite(curve.Length) ||
                Vec3.DistanceSq(a.Position, curve.P0) > 1e-8f || Vec3.DistanceSq(b.Position, curve.P3) > 1e-8f)
                throw new ArgumentException("Invalid rail endpoints or curve.");
            if (a.IsUnderground != b.IsUnderground)
                throw new ArgumentException("Cannot connect surface and underground rail nodes.");
            bool underground = isUnderground || a.IsUnderground;
            if (!id.IsValid) id = _edges.Allocate();
            else if (_edges.IsIndexOccupied(id.Index)) throw new ArgumentException("Duplicate rail edge.");
            _edges.RestoreAt(id, new RailEdge { Id = id, Start = from, End = to, Curve = curve, IsDoubleTrack = isDoubleTrack, IsUnderground = underground });
            if (underground) _undergroundEdgeCount++;
            _routes.Link(a.Vertex, b.Vertex, _edgeIds.Count, curve.Length, RoadLaneAgents.Freight);
            _routes.Link(b.Vertex, a.Vertex, _edgeIds.Count, curve.Length, RoadLaneAgents.Freight);
            Version++;
            EnsureBlockCapacity(id.Index + 1);
            _edgeIds.Add(id);
            _index.Insert(id, curve.ComputeBounds2D());
            return id;
        }

        /// <summary>
        /// Validates whether a rail or underground metro tunnel segment can be placed.
        /// Underground metro tunnels run at -8m on an independent layer and never collide with surface roads,
        /// rivers/sea, or surface rail tracks.
        /// </summary>
        public bool CanPlaceTrack(CubicBezier3D curve, bool isUnderground, ContinuousHeightmap terrain = null,
            RoadNetworkV2 roads = null, List<EntityId> scratch = null)
        {
            float length = curve.Length;
            if (!float.IsFinite(length) || length < 2f) return false;
            if (!InWorldBounds(curve.P0) || !InWorldBounds(curve.P3)) return false;
            if (isUnderground) return true;
            if (StationBuildings != null && !StationBuildings.ClearsStationAnnexes(new RailEdge { Curve = curve })) return false;

            int samples = Math.Clamp((int)Math.Ceiling(length / 4f), 2, 64);
            if (terrain != null)
            {
                for (int i = 0; i <= samples; i++)
                {
                    var p = curve.Evaluate(i / (float)samples);
                    if (!terrain.IsLand(p.X, p.Z)) return false;
                }
            }

            var hits = scratch ?? _nodeScratch;
            if (roads != null)
            {
                roads.QueryEdgesInBounds(curve.ComputeBounds2D(6f), hits);
                for (int i = 0; i < hits.Count; i++)
                {
                    if (!roads.TryGetEdge(hits[i], out var road) || road.Elevation != RoadElevationMode.Ground) continue;
                    float clearance = RoadProfile.Get(road.Kind).HalfWidth + 1.5f;
                    float clearanceSq = clearance * clearance;
                    int roadSamples = Math.Max(samples, (int)Math.Ceiling(length / 4f));
                    for (int s = 0; s <= roadSamples; s++)
                    {
                        var p = curve.Evaluate(s / (float)roadSamples);
                        road.Curve.ClosestPoint(new Vec2(p.X, p.Z), out float t, out float dSq);
                        if (dSq < clearanceSq && Math.Abs(p.Y - road.Curve.Evaluate(t).Y) < 5f) return false;
                    }
                }
            }

            QueryRails(curve.ComputeBounds2D(3f), hits);
            for (int i = 0; i < hits.Count; i++)
            {
                if (!_edges.TryGet(hits[i], out var other) || other.IsUnderground) continue;
                for (int s = 1; s < samples; s++)
                {
                    var p = curve.Evaluate(s / (float)samples);
                    other.Curve.ClosestPoint(new Vec2(p.X, p.Z), out float t, out float dSq);
                    if (t > 0.05f && t < 0.95f && dSq < 2.25f &&
                        Math.Abs(p.Y - other.Curve.Evaluate(t).Y) < 5f) return false;
                }
            }
            return true;
        }

        private bool InWorldBounds(Vec3 p) =>
            float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z) &&
            p.X >= 0f && p.Z >= 0f && p.X <= WorldSize && p.Z <= WorldSize;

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
            for (int t = _trainIds.Count - 1; t >= 0; t--)
            {
                var id = _trainIds[t];
                var train = _trains.GetRef(id);
                if (train.Origin == middle || train.Destination == middle)
                {
                    RemoveTrain(id);
                    continue;
                }
                int i = Array.FindIndex(train.Route, part => part.Id == left.Id || part.Id == right.Id);
                if (i < 0) continue;
                bool forward = train.Forward[i];
                var first = forward ? left.Id : right.Id;
                var second = forward ? right.Id : left.Id;
                if (i + 1 >= train.Route.Length || train.Route[i].Id != first ||
                    train.Route[i + 1].Id != second || train.Forward[i + 1] != forward)
                {
                    RemoveTrain(id);
                    continue;
                }
                var route = new List<RailEdge>(train.Route);
                var directions = new List<bool>(train.Forward);
                route[i] = split.Original;
                route.RemoveAt(i + 1);
                directions.RemoveAt(i + 1);
                UpdateRoute(train, route, directions);
            }
            _edges.GetRef(left.Id) = split.Original;
            _index.Update(left.Id, split.Original.Curve.ComputeBounds2D());
            _index.Remove(right.Id);
            if (right.IsUnderground && _undergroundEdgeCount > 0) _undergroundEdgeCount--;
            Version++;
            _edgeIds.Remove(right.Id);
            _edges.Release(right.Id);
            _nodes.Release(middle);
            _signalBoundaries.Remove(middle);
            _splits.Remove(middle);
            RebuildGraph();
            RefreshBlockOccupancy();
        }

        internal EntityId SplitPlatform(RailEdge edge, float t)
        {
            edge.Curve.Split(t, out var left, out var right);
            var middle = AddNode(left.P3, isUnderground: edge.IsUnderground);
            var first = new RailEdge { Id = edge.Id, Start = edge.Start, End = middle, Curve = left, IsDoubleTrack = edge.IsDoubleTrack, IsUnderground = edge.IsUnderground };
            _edges.GetRef(first.Id) = first;
            _index.Update(first.Id, left.ComputeBounds2D());
            var secondId = RestoreEdge(default, middle, edge.End, right, edge.IsDoubleTrack, edge.IsUnderground);
            var second = _edges.GetRef(secondId);
            _splits[middle] = (edge, secondId);
            RebuildGraph();
            foreach (var id in _trainIds)
            {
                var train = _trains.GetRef(id);
                int i = Array.FindIndex(train.Route, part => part.Id == edge.Id);
                if (i < 0) continue;
                var route = new List<RailEdge>(train.Route);
                var directions = new List<bool>(train.Forward);
                bool forward = directions[i];
                route[i] = forward ? first : second;
                route.Insert(i + 1, forward ? second : first);
                directions.Insert(i + 1, forward);
                UpdateRoute(train, route, directions);
            }
            return middle;
        }

        private void UpdateRoute(Train train, List<RailEdge> route, List<bool> directions)
        {
            train.Route = route.ToArray();
            train.Forward = directions.ToArray();
            train.Stations = new float[route.Count + 1];
            for (int j = 0; j < route.Count; j++)
                train.Stations[j + 1] = train.Stations[j] + route[j].Curve.Length;
            train.TotalLength = train.Stations[route.Count];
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
                }
                _blockOccupancyDirty = true;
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
                RestoreEdge(id, track.Start, track.End, track.Curve, track.IsDoubleTrack, track.IsUnderground);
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
            if (!_edges.TryGet(id, out var removed)) return false;
            for (int i = _trainIds.Count - 1; i >= 0; i--)
                foreach (var track in _trains.GetRef(_trainIds[i]).Route)
                    if (track.Id == id) { RemoveTrain(_trainIds[i]); break; }
            _index.Remove(id);
            if (removed.IsUnderground && _undergroundEdgeCount > 0) _undergroundEdgeCount--;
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
            if (_signalBoundaries.Remove(id)) _blockTopologyDirty = true;
            return true;
        }

        public bool TryGetEdge(EntityId id, out RailEdge edge) => _edges.TryGet(id, out edge);
        public void QueryRails(Bounds2D bounds, List<EntityId> results) => _index.QueryBounds(bounds, results);

        private struct TrackJoint
        {
            internal int Count;
            internal Vec2 First, Second;
            internal EntityId FirstEdge, SecondEdge;
            internal bool CanMiter => Count == 2 && Vec2.Dot(First, Second) <= -.1f;
        }

        private readonly Dictionary<EntityId, TrackJoint> _trackJoints = new Dictionary<EntityId, TrackJoint>();
        private readonly Dictionary<EntityId, bool> _reverseParallelSide = new Dictionary<EntityId, bool>();
        private int _trackLayoutVersion = -1;

        internal static Vec2 HorizontalTrackRight(Vec3 tangent)
        {
            var right = new Vec2(tangent.Z, -tangent.X);
            return right.LengthSq > 0f ? right.Normalized : new Vec2(1f, 0f);
        }

        internal Vec2 ParallelTrackOffset(RailEdge edge, bool atStart)
        {
            var layout = TrackLayout(edge);
            return edge.IsDoubleTrack ? (atStart ? layout.StartRight : layout.EndRight) *
                (layout.ReverseSide ? -TransportRules.ParallelRailSpacing : TransportRules.ParallelRailSpacing) : default;
        }

        internal (Vec2 StartRight, Vec2 EndRight, bool ReverseSide) TrackLayout(RailEdge edge)
        {
            // A proposed second track inherits its side from the connected double-track chain.
            bool preview = edge.IsDoubleTrack && _edges.TryGet(edge.Id, out var existing) && !existing.IsDoubleTrack;
            EnsureTrackLayout(preview ? edge.Id : default);
            return (JoinTrackRight(edge.Start, HorizontalTrackRight(edge.Curve.Tangent(0))),
                JoinTrackRight(edge.End, HorizontalTrackRight(edge.Curve.Tangent(1))),
                _reverseParallelSide.TryGetValue(edge.Id, out bool reverse) && reverse);
        }

        internal (bool Left, bool Right) PhysicalParallelNeighbors(RailEdge edge, List<EntityId> scratch)
        {
            if (!TryStraightTrackRight(edge, out var right)) return default;
            return (HasUniqueParallelNeighbor(edge, right * -1f, scratch), HasUniqueParallelNeighbor(edge, right, scratch));
        }

        private bool HasUniqueParallelNeighbor(RailEdge edge, Vec2 side, List<EntityId> scratch)
        {
            var twin = FindPhysicalParallelNeighbor(edge, side, scratch);
            return twin.Id.IsValid && FindPhysicalParallelNeighbor(twin, side * -1f, scratch).Id == edge.Id;
        }

        private RailEdge FindPhysicalParallelNeighbor(RailEdge edge, Vec2 side, List<EntityId> scratch)
        {
            const float tolerance = .006f;
            var delta = new Vec3(side.X, 0f, side.Z) * TransportRules.ParallelRailSpacing;
            var center = edge.Curve.Evaluate(.5f) + delta;
            QueryRails(new Bounds2D(center.X - tolerance, center.Z - tolerance, center.X + tolerance, center.Z + tolerance), scratch);
            RailEdge twin = default;
            for (int i = 0; i < scratch.Count; i++)
            {
                if (scratch[i] == edge.Id || !_edges.TryGet(scratch[i], out var other) || other.IsUnderground != edge.IsUnderground) continue;
                var a = edge.Curve;
                var b = other.Curve;
                bool same = Matches(a.P0, b.P0) && Matches(a.P3, b.P3) && Matches(a.P1, b.P1) && Matches(a.P2, b.P2);
                bool reverse = Matches(a.P0, b.P3) && Matches(a.P3, b.P0) && Matches(a.P1, b.P2) && Matches(a.P2, b.P1);
                if (!(same || reverse) || !TryStraightTrackRight(other, out _)) continue;
                if (twin.Id.IsValid) return default;
                twin = other;
            }
            return twin;

            bool Matches(Vec3 first, Vec3 second) => Vec3.DistanceSq(first + delta, second) <= tolerance * tolerance;
        }

        private bool TryStraightTrackRight(RailEdge edge, out Vec2 right)
        {
            var curve = edge.Curve;
            right = HorizontalTrackRight(curve.P3 - curve.P0);
            const float alignmentToleranceSq = .001f * .001f;
            if (Vec3.DistanceSq(curve.P1, Vec3.Lerp(curve.P0, curve.P3, 1f / 3f)) > alignmentToleranceSq ||
                Vec3.DistanceSq(curve.P2, Vec3.Lerp(curve.P0, curve.P3, 2f / 3f)) > alignmentToleranceSq) return false;
            var layout = TrackLayout(edge);
            return Vec2.DistanceSq(layout.StartRight, right) <= alignmentToleranceSq &&
                Vec2.DistanceSq(layout.EndRight, right) <= alignmentToleranceSq;
        }

        private void EnsureTrackLayout(EntityId preview)
        {
            if (!preview.IsValid && _trackLayoutVersion == Version) return;
            _trackLayoutVersion = preview.IsValid ? -1 : Version;
            _trackJoints.Clear();
            _reverseParallelSide.Clear();
            for (int i = 0; i < _edgeIds.Count; i++)
            {
                var edge = _edges.GetRef(_edgeIds[i]);
                RecordTrackEnd(edge.Start, edge.Id, HorizontalTrackRight(edge.Curve.Tangent(0)));
                RecordTrackEnd(edge.End, edge.Id, HorizontalTrackRight(edge.Curve.Tangent(1)) * -1f);
            }
            for (int i = 0; i < _edgeIds.Count; i++)
            {
                var edge = _edges.GetRef(_edgeIds[i]);
                if (!(edge.IsDoubleTrack || edge.Id == preview) || _reverseParallelSide.ContainsKey(edge.Id)) continue;
                _reverseParallelSide.Add(edge.Id, false);
                FollowParallelSide(edge.Id, edge.Start, true, preview);
                FollowParallelSide(edge.Id, edge.End, false, preview);
            }
        }

        private void RecordTrackEnd(EntityId node, EntityId edge, Vec2 outwardRight)
        {
            _trackJoints.TryGetValue(node, out var joint);
            if (joint.Count == 0) (joint.First, joint.FirstEdge) = (outwardRight, edge);
            else if (joint.Count == 1) (joint.Second, joint.SecondEdge) = (outwardRight, edge);
            joint.Count++;
            _trackJoints[node] = joint;
        }

        private Vec2 JoinTrackRight(EntityId node, Vec2 right)
        {
            if (!_trackJoints.TryGetValue(node, out var joint) || !joint.CanMiter) return right;
            var miter = (joint.First - joint.Second).Normalized;
            return miter / Vec2.Dot(right, miter);
        }

        private void FollowParallelSide(EntityId edgeId, EntityId node, bool atStart, EntityId preview)
        {
            bool reversed = false;
            // Adjacent curves can be stored in either direction. Their extra track still meets on the same side.
            while (_trackJoints.TryGetValue(node, out var joint) && joint.CanMiter)
            {
                var other = edgeId == joint.FirstEdge ? joint.SecondEdge : joint.FirstEdge;
                if (_reverseParallelSide.ContainsKey(other) || !_edges.TryGet(other, out var edge) ||
                    !edge.IsDoubleTrack && other != preview) return;
                bool otherAtStart = edge.Start == node;
                reversed ^= atStart == otherAtStart;
                _reverseParallelSide.Add(other, reversed);
                edgeId = other;
                node = otherAtStart ? edge.End : edge.Start;
                atStart = !otherAtStart;
            }
        }

        public int CarCount(EntityId id) => _trains.GetRef(id).Cars;
        public bool IsFreight(EntityId id) => _trains.GetRef(id).Freight;
        public bool IsMetro(EntityId id) => _trains.TryGet(id, out var train) && train.Metro;
        public bool IsTrainUnderground(EntityId id) => _trains.TryGet(id, out var train) && train.Route != null && train.Route.Length > 0 && train.Route[0].IsUnderground;

        public float CarLength(EntityId id, int car)
        {
            if (!_trains.TryGet(id, out var train) || (uint)car >= (uint)train.Cars) return 0f;
            return train.UnitLengths != null ? train.UnitLengths[car] : CarSpacing;
        }

        public bool TryGetUnitStockId(EntityId id, int car, out RailStockId stockId)
        {
            if (_trains.TryGet(id, out var train) && train.UnitStockIds != null && (uint)car < (uint)train.UnitStockIds.Length)
            {
                stockId = train.UnitStockIds[car];
                return true;
            }
            stockId = default;
            return false;
        }

        private bool ParallelTrackFits(RailEdge edge)
        {
            edge.IsDoubleTrack = true;
            return StationBuildings == null || StationBuildings.ClearsStationAnnexes(edge);
        }

        public int UpgradeToDoubleTrackCost(EntityId id) =>
            _edges.TryGet(id, out var edge) && !edge.IsDoubleTrack && ParallelTrackFits(edge) ? TrackCost(edge.Curve.Length) : 0;

        public bool TryUpgradeEdgeToDoubleTrack(EntityId id) =>
            TryUpgradeEdgeToDoubleTrack(id, out _, out _);

        internal bool TryUpgradeEdgeToDoubleTrack(EntityId id, out Func<bool> undo, out Func<bool> redo)
        {
            undo = redo = null;
            if (!_edges.TryGet(id, out var edge) || edge.IsDoubleTrack) return false;
            if (!SetDoubleTrack(true)) return false;
            undo = () => SetDoubleTrack(false);
            redo = () => SetDoubleTrack(true);
            return true;

            bool SetDoubleTrack(bool state)
            {
                if (!_edges.TryGet(id, out var current) || current.IsDoubleTrack == state) return false;
                if (state && !ParallelTrackFits(current)) return false;
                _edges.GetRef(id).IsDoubleTrack = state;
                foreach (var trainId in _trainIds)
                {
                    var route = _trains.GetRef(trainId).Route;
                    for (int i = 0; i < route.Length; i++)
                        if (route[i].Id == id) route[i].IsDoubleTrack = state;
                }
                RefreshBlockOccupancy();
                Version++;
                return true;
            }
        }

        private readonly Dictionary<EntityId, EntityId> _platformGroups = new Dictionary<EntityId, EntityId>();
        internal void BindPlatform(EntityId primary, EntityId alternate)
        {
            if (primary != alternate) _platformGroups[alternate] = primary;
        }
        private EntityId Group(EntityId node) => _platformGroups.TryGetValue(node, out var primary) ? primary : node;
        internal EntityId PrimaryPlatformNode(EntityId node) => Group(node);

        internal bool TryFindShortestPath(EntityId startNode, EntityId endNode,
            List<RailEdge> edges, List<bool> forward, List<EntityId> nodes)
        {
            edges.Clear();
            forward.Clear();
            nodes.Clear();
            if (!_nodes.TryGet(startNode, out var from) || !_nodes.TryGet(endNode, out var to)) return false;
            if (startNode == endNode)
            {
                nodes.Add(startNode);
                return true;
            }
            if (!_routes.Find(from.Vertex, to.Vertex, RoadLaneAgents.Freight, 1, _path) || _path.Count == 0)
                return false;
            var current = startNode;
            nodes.Add(current);
            for (int i = 0; i < _path.Count; i++)
            {
                var edge = _edges.GetRef(_edgeIds[_path[i]]);
                bool isForward = edge.Start == current;
                edges.Add(edge);
                forward.Add(isForward);
                current = isForward ? edge.End : edge.Start;
                nodes.Add(current);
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

        public EntityId DispatchTrain(EntityId start, EntityId end, int cars, float speed, bool freight = false, bool metro = false)
        {
            if (cars <= 0 || !float.IsFinite(speed) || speed <= 0 ||
                !_nodes.TryGet(start, out var from) || !_nodes.TryGet(end, out var to) ||
                !_routes.Find(from.Vertex, to.Vertex, RoadLaneAgents.Freight, 1, _path) || _path.Count == 0) return default;
            return DispatchPath(start, cars, speed, freight, metro, default, null);
        }

        public EntityId DispatchTrain(EntityId start, EntityId end, RailStockId locomotive,
            IReadOnlyList<RailStockId> cars, float speed, bool freight = false)
        {
            if (!RailStockCatalog.IsLocomotive(locomotive) || cars == null || cars.Count <= 0 ||
                cars.Count > RailStockCatalog.MaxCars(locomotive) || cars.Count > RailStockCatalog.MaxCarsPerTrain ||
                !float.IsFinite(speed) || speed <= 0)
                return default;
            var expectedCategory = freight ? RailStockCategory.FreightCar : RailStockCategory.PassengerCar;
            for (int i = 0; i < cars.Count; i++)
                if (!RailStockCatalog.IsValid(cars[i]) || RailStockCatalog.Get(cars[i]).Category != expectedCategory)
                    return default;
            if (!_nodes.TryGet(start, out var from) || !_nodes.TryGet(end, out var to) ||
                !_routes.Find(from.Vertex, to.Vertex, RoadLaneAgents.Freight, 1, _path) || _path.Count == 0)
                return default;
            return DispatchPath(start, 1 + cars.Count, speed, freight, false, locomotive, cars);
        }

        private EntityId DispatchPath(EntityId start, int cars, float speed, bool freight, bool metro,
            RailStockId locomotive, IReadOnlyList<RailStockId> consistCars)
        {
            var origin = start;
            var train = new Train
            {
                Route = new RailEdge[_path.Count],
                Forward = new bool[_path.Count],
                Stations = new float[_path.Count + 1],
                Cars = cars,
                MaxSpeed = speed,
                CurrentSpeed = 0f,
                Freight = freight,
                Metro = metro
            };
            if (consistCars != null)
            {
                var ids = new RailStockId[cars];
                var lengths = new float[cars];
                var offsets = new float[cars];
                var bogies = new float[cars];
                ids[0] = locomotive;
                lengths[0] = RailStockCatalog.Length(locomotive);
                offsets[0] = 0f;
                bogies[0] = RailStockCatalog.BogieSpacing(locomotive);
                for (int k = 1; k < cars; k++)
                {
                    var carId = consistCars[k - 1];
                    ids[k] = carId;
                    lengths[k] = RailStockCatalog.Length(carId);
                    offsets[k] = offsets[k - 1] + lengths[k - 1] * 0.5f + RailStockCatalog.CouplerGap + lengths[k] * 0.5f;
                    bogies[k] = RailStockCatalog.BogieSpacing(carId);
                }
                train.UnitStockIds = ids;
                train.UnitLengths = lengths;
                train.UnitCenterOffsets = offsets;
                train.UnitBogieSpacings = bogies;
                train.FrontHalfLength = lengths[0] * 0.5f;
                train.TailOffsetFromFront = offsets[cars - 1] + lengths[cars - 1] * 0.5f;
            }
            else
            {
                train.FrontHalfLength = CarSpacing * 0.5f;
                train.TailOffsetFromFront = (cars - 0.5f) * CarSpacing;
            }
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
            train.TotalLength = train.Stations[_path.Count];
            if (train.TailOffsetFromFront >= train.TotalLength - train.FrontHalfLength) return default;
            RefreshBlockOccupancy();
            train.WaitingForEntry = !CanEnterRoute(default, train);
            train.Distance = train.WaitingForEntry ? 0f : train.TailOffsetFromFront;
            var id = _trains.Allocate(train);
            _trainIds.Add(id);
            _blockOccupancyDirty = true;
            RefreshBlockOccupancy();
            return id;
        }

        internal bool HasTrain(EntityId id) => _trains.IsAlive(id);

        public bool HasArrived(EntityId id) => _trains.TryGet(id, out var train) &&
            !train.WaitingForEntry && train.Distance >= train.TotalLength - train.FrontHalfLength;

        public float GetTrainSpeed(EntityId id) => _trains.TryGet(id, out var train) ? train.CurrentSpeed : 0f;
        public float GetTrainDistance(EntityId id) => _trains.TryGet(id, out var train) ? train.Distance : 0f;
        public bool IsTrainWaitingAtSignal(EntityId id) => _trains.TryGet(id, out var train) && (train.WaitingForEntry || train.BlockedBySignal);

        public bool IsBlockOccupied(EntityId edgeId, bool forward)
        {
            if (!_edges.TryGet(edgeId, out var edge) || (uint)edgeId.Index >= (uint)_blockCapacity) return false;
            if (!edge.IsDoubleTrack)
                return _blockCountForward[edgeId.Index] > 0 || _blockCountReverse[edgeId.Index] > 0;
            return (forward ? _blockCountForward[edgeId.Index] : _blockCountReverse[edgeId.Index]) > 0;
        }

        public RailSignalAspect GetBlockSignalAspect(EntityId edgeId, bool forward)
        {
            if (!_edges.TryGet(edgeId, out var edge) || (uint)edgeId.Index >= (uint)_blockCapacity)
                return RailSignalAspect.Green;
            if (IsBlockOccupied(edgeId, forward))
                return RailSignalAspect.Red;
            if (!edge.IsDoubleTrack && _singleTrackReservedBy[edgeId.Index] != 0)
                return RailSignalAspect.Red;
            return RailSignalAspect.Green;
        }

        internal bool CanEnterSingleTrackBlock(EntityId startNode, EntityId endNode)
        {
            if (!_nodes.TryGet(startNode, out var from) || !_nodes.TryGet(endNode, out var to) ||
                !_routes.Find(from.Vertex, to.Vertex, RoadLaneAgents.Freight, 1, _path) || _path.Count == 0)
                return false;
            RefreshBlockOccupancy();
            for (int i = 0; i < _path.Count; i++)
            {
                var edge = _edges.GetRef(_edgeIds[_path[i]]);
                if (edge.IsDoubleTrack) break;
                int idx = edge.Id.Index;
                if ((uint)idx >= (uint)_blockCapacity) continue;
                if (_blockCountForward[idx] > 0 || _blockCountReverse[idx] > 0 || _singleTrackReservedBy[idx] != 0)
                    return false;
            }
            return true;
        }

        private void EnsureBlockCapacity(int needed)
        {
            if (needed <= _blockCapacity) return;
            int next = Math.Max(needed, Math.Max(16, _blockCapacity * 2));
            Array.Resize(ref _blockCountForward, next);
            Array.Resize(ref _blockCountReverse, next);
            Array.Resize(ref _singleTrackReservedBy, next);
            _blockCapacity = next;
        }

        private void RefreshBlockOccupancy()
        {
            if (_blockCapacity <= 0) return;
            Array.Clear(_blockCountForward, 0, _blockCapacity);
            Array.Clear(_blockCountReverse, 0, _blockCapacity);
            Array.Clear(_singleTrackReservedBy, 0, _blockCapacity);
            for (int t = 0; t < _trainIds.Count; t++)
            {
                var id = _trainIds[t];
                var train = _trains.GetRef(id);
                if (train.WaitingForEntry) continue;
                for (int e = 0; e < train.Route.Length; e++)
                {
                    float entryDistance = train.Stations[e] - train.FrontHalfLength;
                    float tailClearDistance = train.Stations[e + 1] + train.TailOffsetFromFront;
                    if (train.Distance > entryDistance && train.Distance < tailClearDistance)
                    {
                        int edgeIdx = train.Route[e].Id.Index;
                        if ((uint)edgeIdx < (uint)_blockCapacity)
                        {
                            if (train.Forward[e]) _blockCountForward[edgeIdx]++;
                            else _blockCountReverse[edgeIdx]++;
                            if (!train.Route[e].IsDoubleTrack)
                            {
                                _singleTrackReservedBy[edgeIdx] = id.Index + 1;
                                if (e == 0 || train.Route[e - 1].IsDoubleTrack ||
                                    train.Distance >= train.Stations[e] + train.TailOffsetFromFront)
                                    ReserveSingleTrackSection(train.Route, e, id.Index + 1);
                            }
                        }
                    }
                }
            }
        }

        private void ReserveSingleTrackSection(RailEdge[] route, int firstEdge, int owner)
        {
            for (int e = firstEdge; e < route.Length && !route[e].IsDoubleTrack; e++)
            {
                int edgeIdx = route[e].Id.Index;
                if ((uint)edgeIdx < (uint)_blockCapacity && _singleTrackReservedBy[edgeIdx] == 0)
                    _singleTrackReservedBy[edgeIdx] = owner;
            }
        }

        private void ReserveEnteredSingleTrackSections(EntityId id, Train train, float previousDistance)
        {
            int firstEdge = FindEdgeIndex(train.Stations, train.Route.Length, previousDistance + train.FrontHalfLength);
            for (int e = firstEdge; e < train.Route.Length; e++)
            {
                float entryDistance = train.Stations[e] - train.FrontHalfLength;
                if (entryDistance >= train.Distance) break;
                if (previousDistance <= entryDistance && !train.Route[e].IsDoubleTrack &&
                    (e == 0 || train.Route[e - 1].IsDoubleTrack))
                    ReserveSingleTrackSection(train.Route, e, id.Index + 1);
            }
        }

        private bool IsSingleTrackBlockBusyFor(EntityId selfId, RailEdge[] route, int startEdgeIdx)
        {
            int selfOwner = selfId.IsValid ? selfId.Index + 1 : -1;
            for (int e = startEdgeIdx; e < route.Length; e++)
            {
                if (route[e].IsDoubleTrack) break;
                int edgeIdx = route[e].Id.Index;
                if ((uint)edgeIdx >= (uint)_blockCapacity) continue;
                if (_blockCountForward[edgeIdx] > 0 || _blockCountReverse[edgeIdx] > 0)
                    return true;
                int reservedBy = _singleTrackReservedBy[edgeIdx];
                if (reservedBy != 0 && reservedBy != selfOwner)
                    return true;
            }
            return false;
        }

        private bool CanEnterRoute(EntityId selfId, Train train)
        {
            if (train.Route == null || train.Route.Length == 0) return false;
            if (SingleTrackStopDistance(selfId, train, 0, train.TailOffsetFromFront) < train.TailOffsetFromFront)
                return false;
            var first = train.Route[0];
            if (!first.IsDoubleTrack) return true;

            bool dir = train.Forward[0];
            float entryClearance = train.TailOffsetFromFront + SafeFollowingGap;
            for (int t = 0; t < _trainIds.Count; t++)
            {
                var otherId = _trainIds[t];
                if (otherId == selfId) continue;
                var other = _trains.GetRef(otherId);
                if (other.WaitingForEntry) continue;
                for (int oe = 0; oe < other.Route.Length; oe++)
                {
                    if (other.Route[oe].Id != first.Id || other.Forward[oe] != dir) continue;
                    float otherTailLocal = (other.Distance - other.TailOffsetFromFront) - other.Stations[oe];
                    if (otherTailLocal < entryClearance) return false;
                }
            }
            return true;
        }

        private float SingleTrackStopDistance(EntityId selfId, Train train, int firstEdge, float limit)
        {
            for (int e = firstEdge; e < train.Route.Length; e++)
            {
                float entryDistance = train.Stations[e] - train.FrontHalfLength;
                if (entryDistance >= limit) break;
                if (!train.Route[e].IsDoubleTrack && (e == 0 || train.Route[e - 1].IsDoubleTrack) &&
                    IsSingleTrackBlockBusyFor(selfId, train.Route, e)) return entryDistance;
            }
            return limit;
        }

        private float ComputeStopDistance(EntityId selfId, Train train)
        {
            float far = train.TotalLength - train.FrontHalfLength;
            float headPos = Math.Min(train.TotalLength - 1e-4f, train.Distance + train.FrontHalfLength);
            int headEdge = FindEdgeIndex(train.Stations, train.Route.Length, headPos);
            // At an exact boundary the train is still waiting outside the next section.
            int firstAhead = train.Distance <= train.Stations[headEdge] - train.FrontHalfLength ? headEdge : headEdge + 1;
            float stop = SingleTrackStopDistance(selfId, train, firstAhead, far);
            bool blocked = stop < far;

            int checkEnd = Math.Min(headEdge + 1, train.Route.Length - 1);
            for (int t = 0; t < _trainIds.Count; t++)
            {
                var otherId = _trainIds[t];
                if (otherId == selfId) continue;
                var other = _trains.GetRef(otherId);
                if (other.WaitingForEntry) continue;
                for (int e = headEdge; e <= checkEnd; e++)
                {
                    var edgeId = train.Route[e].Id;
                    bool dir = train.Forward[e];
                    float trainNoseLocal = (train.Distance + train.FrontHalfLength) - train.Stations[e];
                    for (int oe = 0; oe < other.Route.Length; oe++)
                    {
                        if (other.Route[oe].Id != edgeId || other.Forward[oe] != dir) continue;
                        float otherNoseLocal = (other.Distance + other.FrontHalfLength) - other.Stations[oe];
                        if (otherNoseLocal <= trainNoseLocal) continue;
                        float otherTailLocal = (other.Distance - other.TailOffsetFromFront) - other.Stations[oe];
                        float allowedDist = train.Stations[e] + (otherTailLocal - SafeFollowingGap) - train.FrontHalfLength;
                        if (allowedDist < stop)
                        {
                            stop = allowedDist;
                            blocked = true;
                        }
                    }
                }
            }

            train.BlockedBySignal = blocked;
            return Math.Max(train.Distance, stop);
        }

        private static int FindEdgeIndex(float[] stations, int routeLength, float distance)
        {
            int i = Array.BinarySearch(stations, distance);
            return Math.Clamp(i < 0 ? ~i - 1 : i, 0, routeLength - 1);
        }

        private static float ComputeCurveSpeedLimit(Train train, float maxLookaheadDist)
        {
            float limit = train.MaxSpeed;
            float endDist = Math.Min(maxLookaheadDist, train.Distance + CurveLookaheadDistance);
            const float step = 10f;
            for (float s = train.Distance; s <= endDist; s += step)
            {
                int e = FindEdgeIndex(train.Stations, train.Route.Length, s);
                float local = s - train.Stations[e];
                var curve = train.Route[e].Curve;
                float curveS = train.Forward[e] ? local : curve.Length - local;
                float k = curve.HorizontalCurvatureAtDistance(curveS);
                if (k > 1e-5f)
                {
                    float vCurve = Math.Max(MinCurveSpeed, MathF.Sqrt(CurveLateralAcceleration / k));
                    if (vCurve < limit) limit = vCurve;
                }
            }
            return limit;
        }

        public bool RemoveTrain(EntityId id)
        {
            if (!_trains.TryGet(id, out _)) return false;
            _trains.Release(id);
            _trainIds.Remove(id);
            _blockOccupancyDirty = true;
            RefreshBlockOccupancy();
            return true;
        }

        internal event Action<EntityId> TrainDeparted;

        public void StepTrains(float dt)
        {
            if (!float.IsFinite(dt) || dt <= 0) return;
            RefreshBlockOccupancy();
            for (int t = 0; t < _trainIds.Count; t++)
            {
                var id = _trainIds[t];
                var train = _trains.GetRef(id);
                float far = train.TotalLength - train.FrontHalfLength;
                if (train.WaitingForEntry)
                {
                    if (!CanEnterRoute(id, train))
                    {
                        train.CurrentSpeed = 0f;
                        continue;
                    }
                    train.WaitingForEntry = false;
                    train.BlockedBySignal = false;
                    train.Distance = train.TailOffsetFromFront;
                    _blockOccupancyDirty = true;
                    ReserveEnteredSingleTrackSections(id, train, -train.FrontHalfLength);
                }
                if (train.Distance >= far)
                {
                    train.CurrentSpeed = 0f;
                    train.BlockedBySignal = false;
                    continue;
                }

                float stopDistance = ComputeStopDistance(id, train);
                float rem = stopDistance - train.Distance;
                if (rem <= 1e-5f)
                {
                    train.Distance = stopDistance;
                    train.CurrentSpeed = 0f;
                    continue;
                }

                float targetSpeed = ComputeCurveSpeedLimit(train, stopDistance);
                float vBrake = MathF.Sqrt(2f * DefaultBraking * rem);
                if (vBrake < targetSpeed) targetSpeed = vBrake;

                bool departing = train.CurrentSpeed == 0f && train.Distance == train.TailOffsetFromFront;
                if (train.CurrentSpeed < targetSpeed)
                    train.CurrentSpeed = Math.Min(targetSpeed, train.CurrentSpeed + DefaultAcceleration * dt);
                else if (train.CurrentSpeed > targetSpeed)
                    train.CurrentSpeed = Math.Max(targetSpeed, train.CurrentSpeed - DefaultBraking * dt);

                float previousDistance = train.Distance;
                if (departing && train.CurrentSpeed > 0f && !train.Metro) TrainDeparted?.Invoke(id);
                float nextDist = previousDistance + train.CurrentSpeed * dt;
                _blockOccupancyDirty = true;
                if (nextDist >= stopDistance)
                {
                    train.Distance = stopDistance;
                    train.CurrentSpeed = 0f;
                }
                else
                {
                    train.Distance = nextDist;
                }
                // Later trains in this tick must see every section crossed by this train.
                ReserveEnteredSingleTrackSections(id, train, previousDistance);
            }
            RefreshBlockOccupancy();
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
            float halfLen = train.UnitLengths != null ? train.UnitLengths[car] * 0.5f : CarSpacing * 0.5f;
            float bogie = train.UnitBogieSpacings != null ? train.UnitBogieSpacings[car] : BogieSpacing;
            float offset = train.UnitCenterOffsets != null ? train.UnitCenterOffsets[car] : car * CarSpacing;
            float station = train.Distance - offset;
            rearBogie = Sample(train, station - bogie * .5f);
            // Fit the wheelbase as a chord, so the rigid body does not shrink on bends.
            float lo = station + bogie * .5f, hi = station + halfLen;
            for (int i = 0; i < 16; i++)
            {
                float mid = (lo + hi) * .5f;
                if (Vec3.DistanceSq(Sample(train, mid), rearBogie) < bogie * bogie) lo = mid;
                else hi = mid;
            }
            frontBogie = Sample(train, (lo + hi) * .5f);
            frontCoupler = Sample(train, station + halfLen);
            rearCoupler = Sample(train, station - halfLen);
            return true;
        }
    }
}
