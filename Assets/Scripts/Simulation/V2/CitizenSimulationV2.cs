using System;
using System.Collections.Generic;

namespace XCity.V2
{
    internal enum CitizenTransitState : byte
    {
        None = 0,
        WalkingToStop = 1,
        WaitingAtStop = 2,
        AlightingWalk = 3,
        ApproachingSlot = 4,
        Boarding = 5
    }

    public sealed class CitizenSimulationV2
    {
        public const float DefaultRoamingSpeed = 2.8f;
        public const int DefaultRoamingTarget = 64;

        private sealed class Walker
        {
            internal readonly List<int> Route = new List<int>(16);
            internal int Index, Node, Waypoint, LastEdge = -1;
            internal float Distance, Speed, Phase, IdleTimer, DespawnTimer;
            internal bool Forward, Entered, Roaming, Walking;
            internal byte Archetype;
            internal ResidentTripV2 Trip;
            internal Vec3[] Park;
            internal CitizenTransitState TransitState;
            internal EntityId TransitStopId;
            internal Vec3 StopPosition;
            internal Vec3 StopFacing = new Vec3(0, 0, 1);
            // Straight walk between the sidewalk graph and a stop slot or vehicle door, so nobody teleports.
            internal Vec3 LegFrom, LegTo;
            internal float LegLength, LegDistance, StartDelay;
            internal bool LegLeadIn;

            internal void Reset(int node, float speed, byte archetype, bool roaming)
            {
                Route.Clear();
                Index = 0;
                Node = node;
                Waypoint = 0;
                LastEdge = -1;
                Distance = 0f;
                Speed = speed;
                Phase = 0f;
                IdleTimer = 0f;
                DespawnTimer = 0f;
                Forward = false;
                Entered = false;
                Roaming = roaming;
                Walking = false;
                Archetype = archetype;
                Trip = default;
                Park = null;
                TransitState = CitizenTransitState.None;
                TransitStopId = default;
                StopPosition = default;
                StopFacing = new Vec3(0, 0, 1);
                LegFrom = LegTo = default;
                LegLength = LegDistance = StartDelay = 0f;
                LegLeadIn = false;
            }
        }

        private readonly EntityPool<Walker> _walkers = new EntityPool<Walker>(256);
        private readonly List<EntityId> _ids = new List<EntityId>(256);
        private readonly Stack<Walker> _walkerPool = new Stack<Walker>(128);
        private readonly List<EntityId> _expired = new List<EntityId>(32);
        private readonly List<int> _trialRoute = new List<int>();
        private readonly SidewalkGraph _walks;
        private readonly SpatialHash2D _sidewalkNodes;
        private readonly TrafficSignalSystemV2 _signals;
        private readonly int[] _adjOffset;
        private readonly int[] _adjEdges;
        private readonly int[] _roamingSpawnEdges;
        private int _roamingSpawnCursor;
        private float _roamingSyncTimer;
        private uint _rng = 0xC1712E11u;

        public CitizenSimulationV2(LaneGraph graph, TrafficSignalSystemV2 signals)
        {
            if (signals.Graph != graph) throw new ArgumentException("Mismatched sidewalk and signal graphs.");
            _walks = graph.Sidewalks;
            _signals = signals;

            int nodeCount = _walks.Nodes.Count;
            int edgeCount = _walks.Edges.Count;
            float worldSize = graph.SourceNetwork.WorldSize;
            _sidewalkNodes = new SpatialHash2D(worldSize, bucketSize: Math.Max(64f, worldSize / 128f));
            for (int i = 0; i < nodeCount; i++)
            {
                var p = _walks.Nodes[i].Position;
                if (float.IsFinite(p.X) && float.IsFinite(p.Z))
                    _sidewalkNodes.Insert(new EntityId(i, 1), new Bounds2D(p.X, p.Z, p.X, p.Z));
            }
            _adjOffset = new int[nodeCount + 1];
            for (int i = 0; i < edgeCount; i++)
            {
                var e = _walks.Edges[i];
                if ((uint)e.From < (uint)nodeCount) _adjOffset[e.From + 1]++;
                if ((uint)e.To < (uint)nodeCount) _adjOffset[e.To + 1]++;
            }
            for (int i = 0; i < nodeCount; i++) _adjOffset[i + 1] += _adjOffset[i];
            _adjEdges = new int[_adjOffset[nodeCount]];
            var cursor = new int[nodeCount];
            Array.Copy(_adjOffset, 0, cursor, 0, nodeCount);
            int spawnEdgeCount = 0;
            for (int i = 0; i < edgeCount; i++)
            {
                var e = _walks.Edges[i];
                if ((uint)e.From < (uint)nodeCount) _adjEdges[cursor[e.From]++] = i;
                if ((uint)e.To < (uint)nodeCount) _adjEdges[cursor[e.To]++] = i;
                if (!e.IsCrosswalk && !e.IsFillet && e.Length >= 8f) spawnEdgeCount++;
            }
            _roamingSpawnEdges = spawnEdgeCount > 0 ? new int[spawnEdgeCount] : Array.Empty<int>();
            int sIdx = 0;
            for (int i = 0; i < edgeCount; i++)
            {
                var e = _walks.Edges[i];
                if (!e.IsCrosswalk && !e.IsFillet && e.Length >= 8f) _roamingSpawnEdges[sIdx++] = i;
            }
        }

        public IReadOnlyList<EntityId> Citizens => _ids;
        public float TimeOfDayHours { get; set; } = -1f;
        public int BaseRoamingTarget { get; set; }
        public int TargetRoamingCount => ComputeTargetRoamingCount(BaseRoamingTarget > 0 ? BaseRoamingTarget : DefaultRoamingTarget);
        public int RoamingCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _ids.Count; i++)
                    if (_walkers.GetRef(_ids[i]).Roaming) count++;
                return count;
            }
        }
        public int ComputeTargetRoamingCount(int baseTarget)
        {
            if (baseTarget <= 0) return 0;
            if (TimeOfDayHours < 0f || !float.IsFinite(TimeOfDayHours)) return baseTarget;
            float mult = DayRhythmV2.PedestrianMultiplier(TimeOfDayHours);
            return Math.Max(1, (int)MathF.Round(baseTarget * mult));
        }
        internal Func<Vec3, EntityId, byte, bool, byte> SelectAppearance { get; set; }
        public byte GetArchetype(EntityId id) => _walkers.GetRef(id).Archetype;
        public bool TryGetResidentTrip(EntityId id, out ResidentTripV2 trip)
        {
            trip = _walkers.TryGet(id, out var walker) ? walker.Trip : default;
            return trip.ResidentId != 0;
        }

        internal bool IsAlive(EntityId id) => _walkers.IsAlive(id);
        internal bool CanWalk(int start, int goal) => start == goal || _walks.FindPedestrianPath(start, goal, _trialRoute);

        internal bool IsWaitingAtStop(EntityId id) =>
            _walkers.TryGet(id, out var walker) && walker.TransitState == CitizenTransitState.WaitingAtStop;

        /// <summary>Sends a waiting rider on a short walk to the vehicle door; they are removed on arrival.</summary>
        internal bool BeginBoarding(EntityId id, Vec3 door)
        {
            if (!_walkers.TryGet(id, out var walker) || walker.TransitState != CitizenTransitState.WaitingAtStop ||
                !float.IsFinite(door.X + door.Y + door.Z)) return false;
            var from = walker.StopPosition;
            if (!StartLeg(walker, from, new Vec3(door.X, from.Y, door.Z), MaxLegLength)) return false;
            walker.TransitState = CitizenTransitState.Boarding;
            return true;
        }

        private const float MaxLegLength = 30f;

        private static bool StartLeg(Walker walker, Vec3 from, Vec3 to, float maxLength)
        {
            float length = (to - from).Length;
            if (!(length > 0.05f) || length > maxLength) return false;
            walker.LegFrom = from;
            walker.LegTo = to;
            walker.LegLength = length;
            walker.LegDistance = 0f;
            return true;
        }

        private void BeginStopApproach(Walker walker)
        {
            if (StartLeg(walker, _walks.Nodes[walker.Node].Position, walker.StopPosition, MaxLegLength))
                walker.TransitState = CitizenTransitState.ApproachingSlot;
            else
                walker.TransitState = CitizenTransitState.WaitingAtStop;
        }

        private static bool AdvanceLeg(Walker walker, float budget)
        {
            float move = Math.Min(budget, walker.LegLength - walker.LegDistance);
            walker.Walking |= move > 0f;
            walker.LegDistance += move;
            walker.Phase = (walker.Phase + move * 8) % (2 * MathF.PI);
            return walker.LegDistance >= walker.LegLength - 1e-4f;
        }

        internal int FindNearestNode(Vec2 worldPos, float maxRadiusSq = float.PositiveInfinity)
        {
            if (!(maxRadiusSq > 0f) || !float.IsFinite(worldPos.X) || !float.IsFinite(worldPos.Z)) return -1;

            var nodes = _walks.Nodes;
            if (float.IsFinite(maxRadiusSq))
            {
                var nearest = new NearestSidewalkNode(nodes, worldPos, maxRadiusSq);
                // Round the broad-phase radius outward to cover float subtraction and squaring.
                float radius = MathF.Sqrt(maxRadiusSq) * 1.0000002f;
                _sidewalkNodes.VisitRadius(worldPos, radius, ref nearest);
                return nearest.Best;
            }

            int count = nodes.Count;
            int best = -1;
            float bestDistSq = maxRadiusSq;
            for (int i = 0; i < count; i++)
            {
                var p = nodes[i].Position;
                float dx = p.X - worldPos.X;
                float dz = p.Z - worldPos.Z;
                float distSq = dx * dx + dz * dz;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = i;
                }
            }
            return best;
        }

        private struct NearestSidewalkNode : SpatialHash2D.IQueryVisitor
        {
            private readonly IReadOnlyList<SidewalkNode> _nodes;
            private readonly Vec2 _point;
            private float _bestDistSq;
            internal int Best { get; private set; }

            internal NearestSidewalkNode(IReadOnlyList<SidewalkNode> nodes, Vec2 point, float maxRadiusSq)
            {
                _nodes = nodes;
                _point = point;
                _bestDistSq = maxRadiusSq;
                Best = -1;
            }

            public void Visit(EntityId id)
            {
                var p = _nodes[id.Index].Position;
                float distSq = Vec2.DistanceSq(new Vec2(p.X, p.Z), _point);
                if (distSq < _bestDistSq || (distSq == _bestDistSq && id.Index < Best))
                {
                    _bestDistSq = distSq;
                    Best = id.Index;
                }
            }
        }

        private Walker RentWalker(int node, float speed, byte archetype, bool roaming, ResidentTripV2 trip = default)
        {
            var walker = _walkerPool.Count > 0 ? _walkerPool.Pop() : new Walker();
            if (trip.ResidentId == 0)
                archetype = SelectAppearance?.Invoke(_walks.Nodes[node].Position, _walkers.NextId, archetype, roaming) ?? archetype;
            walker.Reset(node, speed, archetype, roaming);
            walker.Trip = trip;
            return walker;
        }

        private void ReturnWalker(Walker walker)
        {
            walker.Route.Clear();
            walker.Park = null;
            _walkerPool.Push(walker);
        }

        public EntityId Spawn(int start, int goal, byte archetype, float speed = 1.4f)
            => SpawnTrip(start, goal, archetype, speed, default);

        internal EntityId SpawnTrip(int start, int goal, byte archetype, float speed, ResidentTripV2 trip)
        {
            if (!_signals.IsCurrent || (uint)start >= _walks.Nodes.Count || (uint)goal >= _walks.Nodes.Count ||
                !ValidArchetype(archetype, trip) || !float.IsFinite(speed) || speed <= 0) return default;
            var walker = RentWalker(start, speed, archetype, roaming: false, trip);
            if (!_walks.FindPedestrianPath(start, goal, walker.Route))
            {
                ReturnWalker(walker);
                return default;
            }
            var id = _walkers.Allocate(walker);
            _ids.Add(id);
            return id;
        }

        public EntityId SpawnRoaming(int start, int goal, byte archetype, float speed = DefaultRoamingSpeed)
        {
            if (!_signals.IsCurrent || (uint)start >= _walks.Nodes.Count ||
                archetype >= 18 || !float.IsFinite(speed) || speed <= 0) return default;
            var walker = RentWalker(start, speed, archetype, roaming: true);
            bool hasRoute = (uint)goal < (uint)_walks.Nodes.Count && start != goal &&
                _walks.FindPedestrianPath(start, goal, walker.Route);
            if (!hasRoute && !BuildNextRoamingRoute(walker))
            {
                ReturnWalker(walker);
                return default;
            }
            var id = _walkers.Allocate(walker);
            _ids.Add(id);
            return id;
        }

        internal EntityId SpawnToTransitStop(int startNode, int stopNode, EntityId stopId,
            Vec3 waitPos, Vec3 waitFacing, byte archetype, float speed = DefaultRoamingSpeed, ResidentTripV2 trip = default)
        {
            int nodeCount = _walks.Nodes.Count;
            if (!_signals.IsCurrent || (uint)startNode >= (uint)nodeCount || (uint)stopNode >= (uint)nodeCount ||
                !ValidArchetype(archetype, trip) || !float.IsFinite(speed) || speed <= 0) return default;

            var walker = RentWalker(startNode, speed, archetype, roaming: false, trip);
            walker.TransitStopId = stopId;
            // Stand at sidewalk height: the anchor comes from the road centreline, below the curb.
            walker.StopPosition = new Vec3(waitPos.X, _walks.Nodes[stopNode].Position.Y, waitPos.Z);
            walker.StopFacing = waitFacing.LengthSq > 1e-6f ? waitFacing.Normalized : new Vec3(0, 0, 1);

            if (startNode == stopNode)
            {
                BeginStopApproach(walker);
            }
            else
            {
                if (!_walks.FindPedestrianPath(startNode, stopNode, walker.Route))
                {
                    ReturnWalker(walker);
                    return default;
                }
                walker.TransitState = CitizenTransitState.WalkingToStop;
            }

            var id = _walkers.Allocate(walker);
            _ids.Add(id);
            return id;
        }

        internal EntityId SpawnAlightingWalker(int startNode, byte archetype, float speed = DefaultRoamingSpeed, float maxLifetime = 18f)
            => SpawnAlightingWalker(startNode, archetype, speed, maxLifetime, default, false, 0f);

        /// <summary>Spawns a rider who steps out at <paramref name="door"/>, walks to the sidewalk, then strolls away.</summary>
        internal EntityId SpawnAlightingWalker(int startNode, byte archetype, float speed, float maxLifetime,
            Vec3 door, bool hasDoor, float startDelay, ResidentTripV2 trip = default, int goalNode = -1)
        {
            int nodeCount = _walks.Nodes.Count;
            if (!_signals.IsCurrent || (uint)startNode >= (uint)nodeCount ||
                !ValidArchetype(archetype, trip) || !float.IsFinite(speed) || speed <= 0) return default;

            var walker = RentWalker(startNode, speed, archetype, roaming: false, trip);
            walker.TransitState = CitizenTransitState.AlightingWalk;
            walker.StartDelay = float.IsFinite(startDelay) && startDelay > 0f ? startDelay : 0f;
            walker.DespawnTimer = (maxLifetime > 0f ? maxLifetime : 12f) + walker.StartDelay;
            bool hasRoute = trip.ResidentId == 0 ? BuildNextRoamingRoute(walker) :
                startNode == goalNode || _walks.FindPedestrianPath(startNode, goalNode, walker.Route);
            if (!hasRoute)
            {
                ReturnWalker(walker);
                return default;
            }
            if (hasDoor && float.IsFinite(door.X + door.Y + door.Z))
            {
                var node = _walks.Nodes[startNode].Position;
                if (StartLeg(walker, new Vec3(door.X, node.Y, door.Z), node, MaxLegLength)) walker.LegLeadIn = true;
            }
            var id = _walkers.Allocate(walker);
            _ids.Add(id);
            return id;
        }

        private static bool ValidArchetype(byte archetype, ResidentTripV2 trip) =>
            archetype < (trip.ResidentId == 0 ? 18 : 39);

        public bool Remove(EntityId id)
        {
            if (!_walkers.TryGet(id, out var walker)) return false;
            if (walker.Entered && walker.Index < walker.Route.Count)
            {
                var edge = _walks.Edges[walker.Route[walker.Index]];
                if (edge.IsCrosswalk) _signals.ChangePedestrians(edge.JunctionNodeId, edge.RoadEdgeId, -1);
            }
            _walkers.Release(id);
            _ids.Remove(id);
            ReturnWalker(walker);
            return true;
        }

        public EntityId VisitPark(int start, in BuildingEntity park, Vec3 gate, IReadOnlyList<Vec3> waypoints, byte archetype)
        {
            if (!ParkCatalog.IsPark(park.Model) || waypoints == null || waypoints.Count == 0 || _walks.Nodes.Count == 0) return default;
            int entrance = 0;
            for (int i = 1; i < _walks.Nodes.Count; i++)
                if (Vec3.DistanceSq(gate, _walks.Nodes[i].Position) < Vec3.DistanceSq(gate, _walks.Nodes[entrance].Position))
                    entrance = i;

            var path = new Vec3[2 * waypoints.Count + 2];
            path[0] = path[path.Length - 2] = gate;
            path[path.Length - 1] = _walks.Nodes[entrance].Position;
            var polygon = park.CustomPolygon;
            var gatePoint = new Vec2(gate.X, gate.Z);
            if (!float.IsFinite(gate.LengthSq) || (polygon == null ? !park.Footprint.ContainsPoint(gatePoint) :
                !Geometry2D.PointInPolygon(gatePoint, polygon))) return default;
            for (int i = 0; i < waypoints.Count; i++)
            {
                var p = new Vec2(waypoints[i].X, waypoints[i].Z);
                if (!float.IsFinite(waypoints[i].LengthSq) || (polygon == null ? !park.Footprint.ContainsPoint(p) : !Geometry2D.PointInPolygon(p, polygon))) return default;
                if (polygon != null)
                {
                    var previous = i == 0 ? gate : waypoints[i - 1];
                    for (int j = 0; j < polygon.Length; j++)
                        if (Geometry2D.SegmentsIntersect(new Vec2(previous.X, previous.Z), p,
                            polygon[j], polygon[(j + 1) % polygon.Length], out _, out float t, out _) && (i != 0 || t > 1e-5f)) return default;
                }
                path[i + 1] = path[path.Length - 3 - i] = waypoints[i];
            }
            var id = Spawn(start, entrance, archetype);
            if (id.IsValid) _walkers.GetRef(id).Park = path;
            return id;
        }

        public void Step(float dt)
        {
            if (!_signals.IsCurrent || !float.IsFinite(dt) || dt <= 0) return;
            _expired.Clear();
            for (int i = 0; i < _ids.Count; i++)
            {
                var id = _ids[i];
                var walker = _walkers.GetRef(id);
                walker.Walking = false;
                if (walker.StartDelay > 0f)
                {
                    walker.StartDelay -= dt;
                    if (walker.StartDelay > 0f) continue;
                }
                if (walker.TransitState == CitizenTransitState.WaitingAtStop)
                {
                    // Settle the stride into a standing pose instead of snapping it.
                    float rest = MathF.Round(walker.Phase / MathF.PI) * MathF.PI;
                    float settle = 6f * dt;
                    walker.Phase = Math.Abs(rest - walker.Phase) <= settle ? rest : walker.Phase + MathF.Sign(rest - walker.Phase) * settle;
                    continue;
                }
                if (walker.TransitState is CitizenTransitState.ApproachingSlot or CitizenTransitState.Boarding)
                {
                    if (!AdvanceLeg(walker, walker.Speed * dt)) continue;
                    if (walker.TransitState == CitizenTransitState.Boarding) _expired.Add(id);
                    else walker.TransitState = CitizenTransitState.WaitingAtStop;
                    continue;
                }
                if (walker.TransitState == CitizenTransitState.AlightingWalk)
                {
                    walker.DespawnTimer -= dt;
                    if (walker.DespawnTimer <= 0f)
                    {
                        _expired.Add(id);
                        continue;
                    }
                }
                if (walker.LegLeadIn)
                {
                    if (AdvanceLeg(walker, walker.Speed * dt)) walker.LegLeadIn = false;
                    continue;
                }
                if (walker.IdleTimer > 0f)
                {
                    walker.IdleTimer = Math.Max(0f, walker.IdleTimer - dt);
                    if (walker.IdleTimer > 0f) continue;
                }
                if (walker.Roaming && walker.Park == null && walker.Index >= walker.Route.Count)
                {
                    if (!BuildNextRoamingRoute(walker)) continue;
                }
                float budget = walker.Speed * dt;
                while (budget > 0 && walker.Index < walker.Route.Count)
                {
                    int edgeIndex = walker.Route[walker.Index];
                    var edge = _walks.Edges[edgeIndex];
                    if (!walker.Entered)
                    {
                        if (edge.IsCrosswalk && !_signals.CanStartCrossing(edge.JunctionNodeId, edge.RoadEdgeId)) break;
                        walker.Forward = edge.From == walker.Node;
                        walker.Entered = true;
                        if (edge.IsCrosswalk) _signals.ChangePedestrians(edge.JunctionNodeId, edge.RoadEdgeId, 1);
                    }
                    if (!Advance(walker, edge.Length, ref budget)) break;
                    if (edge.IsCrosswalk) _signals.ChangePedestrians(edge.JunctionNodeId, edge.RoadEdgeId, -1);
                    walker.Node = walker.Forward ? edge.To : edge.From;
                    walker.LastEdge = edgeIndex;
                    walker.Index++;
                    walker.Entered = false;
                }
                if (walker.Index == walker.Route.Count)
                {
                    if (walker.TransitState == CitizenTransitState.WalkingToStop)
                    {
                        BeginStopApproach(walker);
                        continue;
                    }
                    if (walker.TransitState == CitizenTransitState.AlightingWalk ||
                        (walker.Trip.ResidentId != 0 && walker.TransitState == CitizenTransitState.None &&
                         !walker.Roaming && walker.Park == null))
                    {
                        _expired.Add(id);
                        continue;
                    }
                    if (walker.Park == null && walker.Roaming)
                    {
                        // Short natural pause between multi-edge strolls so citizens stay lively across the neighborhood.
                        walker.IdleTimer = 0.35f + (NextUInt() % 9u) * 0.1f;
                        continue;
                    }
                }
                if (walker.Index != walker.Route.Count || walker.Park == null) continue;
                while (budget > 0 && walker.Waypoint < walker.Park.Length)
                {
                    var start = walker.Waypoint == 0 ? _walks.Nodes[walker.Node].Position : walker.Park[walker.Waypoint - 1];
                    if (!Advance(walker, (walker.Park[walker.Waypoint] - start).Length, ref budget)) break;
                    walker.Waypoint++;
                }
            }
            for (int i = 0; i < _expired.Count; i++) Remove(_expired[i]);
            SyncRoamingPopulation(dt);
        }

        private void SyncRoamingPopulation(float dt)
        {
            if (BaseRoamingTarget <= 0 || _roamingSpawnEdges.Length == 0) return;
            _roamingSyncTimer -= dt;
            if (_roamingSyncTimer > 0f) return;
            _roamingSyncTimer = 0.5f;
            int target = ComputeTargetRoamingCount(BaseRoamingTarget);
            int current = RoamingCount;
            if (current < target)
            {
                int toSpawn = Math.Min(2, target - current);
                for (int s = 0; s < toSpawn; s++)
                {
                    int edgeIdx = _roamingSpawnEdges[_roamingSpawnCursor % _roamingSpawnEdges.Length];
                    var edge = _walks.Edges[edgeIdx];
                    float walkSpeed = 2.4f + (_roamingSpawnCursor % 5) * 0.2f;
                    byte archetype = (byte)(_roamingSpawnCursor % 18);
                    _roamingSpawnCursor++;
                    SpawnRoaming(edge.From, edge.To, archetype, walkSpeed);
                }
            }
            else if (current > target)
            {
                int toRemove = Math.Min(2, current - target);
                for (int i = _ids.Count - 1; i >= 0 && toRemove > 0; i--)
                {
                    var id = _ids[i];
                    var w = _walkers.GetRef(id);
                    if (!w.Roaming || w.Park != null) continue;
                    if (w.Entered && w.Index < w.Route.Count && _walks.Edges[w.Route[w.Index]].IsCrosswalk) continue;
                    Remove(id);
                    toRemove--;
                }
            }
        }

        private bool BuildNextRoamingRoute(Walker walker)
        {
            walker.Route.Clear();
            walker.Index = 0;
            walker.Distance = 0f;
            walker.Entered = false;
            int nodeCount = _walks.Nodes.Count;
            if ((uint)walker.Node >= (uint)nodeCount) return false;

            int current = walker.Node;
            int prevEdge = walker.LastEdge;
            int steps = 3 + (int)(NextUInt() % 4u); // 3 to 6 connected sidewalk/fillet/crosswalk edges
            for (int s = 0; s < steps; s++)
            {
                int start = _adjOffset[current];
                int end = _adjOffset[current + 1];
                int degree = end - start;
                if (degree <= 0) break;

                int chosenEdge = -1;
                if (degree == 1)
                {
                    chosenEdge = _adjEdges[start];
                }
                else
                {
                    int pick = (int)(NextUInt() % (uint)degree);
                    for (int k = 0; k < degree; k++)
                    {
                        int candidate = _adjEdges[start + (pick + k) % degree];
                        if (candidate != prevEdge)
                        {
                            chosenEdge = candidate;
                            break;
                        }
                    }
                    if (chosenEdge < 0) chosenEdge = _adjEdges[start];
                }

                var edge = _walks.Edges[chosenEdge];
                walker.Route.Add(chosenEdge);
                current = edge.From == current ? edge.To : edge.From;
                prevEdge = chosenEdge;
            }
            return walker.Route.Count > 0;
        }

        private uint NextUInt()
        {
            _rng ^= _rng << 13;
            _rng ^= _rng >> 17;
            _rng ^= _rng << 5;
            return _rng;
        }

        private static bool Advance(Walker walker, float length, ref float budget)
        {
            float move = Math.Min(budget, length - walker.Distance);
            walker.Walking |= move > 0f;
            walker.Distance += move;
            walker.Phase = (walker.Phase + move * 8) % (2 * MathF.PI);
            budget -= move;
            if (walker.Distance < length) return false;
            walker.Distance = 0;
            return true;
        }

        internal float WalkingSpeed(EntityId id) =>
            _signals.IsCurrent && _walkers.TryGet(id, out var walker) && walker.Walking && walker.IdleTimer <= 0f &&
            walker.TransitState != CitizenTransitState.WaitingAtStop ? walker.Speed : 0f;

        public bool SampleCitizenPose(EntityId id, out Vec3 pos, out Vec3 forward, out float walkPhase)
        {
            pos = default;
            forward = new Vec3(0, 0, 1);
            walkPhase = 0;
            if (!_signals.IsCurrent || !_walkers.TryGet(id, out var walker)) return false;
            if (walker.StartDelay > 0f) return false;
            if (walker.TransitState == CitizenTransitState.WaitingAtStop)
            {
                pos = walker.StopPosition;
                forward = walker.StopFacing;
                walkPhase = walker.Phase;
                return true;
            }
            if (walker.LegLeadIn || walker.TransitState is CitizenTransitState.ApproachingSlot or CitizenTransitState.Boarding)
            {
                float t = walker.LegLength > 0f ? Math.Clamp(walker.LegDistance / walker.LegLength, 0f, 1f) : 1f;
                var delta = walker.LegTo - walker.LegFrom;
                pos = walker.LegFrom + delta * t;
                forward = walker.LegLength > 0f ? delta / walker.LegLength : walker.StopFacing;
                if (walker.TransitState == CitizenTransitState.ApproachingSlot)
                {
                    // Turn toward the street over the last 0.8 m so the rider ends facing the stop.
                    float turn = 1f - Math.Clamp((walker.LegLength - walker.LegDistance) / 0.8f, 0f, 1f);
                    turn = turn * turn * (3f - 2f * turn);
                    var blended = forward * (1f - turn) + walker.StopFacing * turn;
                    forward = blended.LengthSq > 1e-6f ? blended.Normalized : walker.StopFacing;
                }
                walkPhase = walker.Phase;
                return true;
            }
            pos = _walks.Nodes[walker.Node].Position;
            walkPhase = walker.Phase;
            if (walker.Index < walker.Route.Count)
            {
                var edge = _walks.Edges[walker.Route[walker.Index]];
                bool ahead = walker.Node == edge.From;
                float distance = walker.Distance;
                for (int i = 1; i < edge.Points.Count; i++)
                {
                    int index = ahead ? i : edge.Points.Count - 1 - i;
                    var end = edge.Points[index];
                    var start = edge.Points[index + (ahead ? -1 : 1)];
                    float length = (end - start).Length;
                    if (length > 0 && distance <= length)
                    {
                        forward = (end - start) / length;
                        pos = start + forward * distance;
                        break;
                    }
                    distance -= length;
                }
            }
            else if (walker.Park != null && walker.Waypoint < walker.Park.Length)
            {
                if (walker.Waypoint > 0) pos = walker.Park[walker.Waypoint - 1];
                var direction = (walker.Park[walker.Waypoint] - pos).Normalized;
                if (direction.LengthSq > 0) forward = direction;
                pos += forward * walker.Distance;
            }
            return true;
        }

        public bool TryPickCitizen(Vec3 rayOrigin, Vec3 rayDirection, float maxDistance,
            out EntityId citizenId, out float hitScore, out float rayDistance)
        {
            citizenId = default;
            hitScore = float.PositiveInfinity;
            rayDistance = float.PositiveInfinity;
            if (!_signals.IsCurrent || !(maxDistance > 0f) ||
                !float.IsFinite(rayOrigin.X + rayOrigin.Y + rayOrigin.Z + rayDirection.X + rayDirection.Y + rayDirection.Z))
                return false;
            float dirLenSq = rayDirection.LengthSq;
            if (dirLenSq <= 1e-8f) return false;
            var dir = rayDirection / MathF.Sqrt(dirLenSq);
            for (int i = 0; i < _ids.Count; i++)
            {
                var id = _ids[i];
                if (!SampleCitizenPose(id, out var pos, out _, out _)) continue;
                var toCenter = new Vec3(pos.X - rayOrigin.X, pos.Y + 1.05f - rayOrigin.Y, pos.Z - rayOrigin.Z);
                float t = Vec3.Dot(toCenter, dir);
                if (t <= 0.1f || t > maxDistance) continue;
                float perpSq = toCenter.LengthSq - t * t;
                if (perpSq < 0f) perpSq = 0f;
                const float baseRadius = 1.45f;
                float pickRadius = Math.Clamp(Math.Max(baseRadius, t * 0.040f), baseRadius, 4.5f);
                if (perpSq > pickRadius * pickRadius) continue;
                float score = MathF.Sqrt(perpSq) / pickRadius;
                if (score < hitScore - 0.05f || (MathF.Abs(score - hitScore) <= 0.05f && t < rayDistance))
                {
                    citizenId = id;
                    hitScore = score;
                    rayDistance = t;
                }
            }
            return citizenId.IsValid;
        }
    }
}
