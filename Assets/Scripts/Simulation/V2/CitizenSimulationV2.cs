using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public sealed class CitizenSimulationV2
    {
        private sealed class Walker
        {
            internal readonly List<int> Route = new List<int>();
            internal int Index, Node, Waypoint;
            internal float Distance, Speed, Phase;
            internal bool Forward, Entered;
            internal byte Archetype;
            internal Vec3[] Park;
        }

        private readonly EntityPool<Walker> _walkers = new EntityPool<Walker>();
        private readonly List<EntityId> _ids = new List<EntityId>();
        private readonly SidewalkGraph _walks;
        private readonly TrafficSignalSystemV2 _signals;

        public CitizenSimulationV2(LaneGraph graph, TrafficSignalSystemV2 signals)
        {
            if (signals.Graph != graph) throw new ArgumentException("Mismatched sidewalk and signal graphs.");
            _walks = graph.Sidewalks;
            _signals = signals;
        }

        public IReadOnlyList<EntityId> Citizens => _ids;
        public byte GetArchetype(EntityId id) => _walkers.GetRef(id).Archetype;

        public EntityId Spawn(int start, int goal, byte archetype, float speed = 1.4f)
        {
            if (!_signals.IsCurrent || (uint)start >= _walks.Nodes.Count || (uint)goal >= _walks.Nodes.Count ||
                archetype >= 18 || !float.IsFinite(speed) || speed <= 0) return default;
            var walker = new Walker { Node = start, Speed = speed, Archetype = archetype };
            if (!_walks.FindPedestrianPath(start, goal, walker.Route)) return default;
            var id = _walkers.Allocate(walker);
            _ids.Add(id);
            return id;
        }

        public bool Remove(EntityId id)
        {
            if (!_walkers.TryGet(id, out var walker)) return false;
            if (walker.Entered)
            {
                var edge = _walks.Edges[walker.Route[walker.Index]];
                if (edge.IsCrosswalk) _signals.ChangePedestrians(edge.JunctionNodeId, edge.RoadEdgeId, -1);
            }
            _walkers.Release(id);
            _ids.Remove(id);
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
            foreach (var id in _ids)
            {
                var walker = _walkers.GetRef(id);
                float budget = walker.Speed * dt;
                while (budget > 0 && walker.Index < walker.Route.Count)
                {
                    var edge = _walks.Edges[walker.Route[walker.Index]];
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
                    walker.Index++;
                    walker.Entered = false;
                }
                if (walker.Index != walker.Route.Count || walker.Park == null) continue;
                while (budget > 0 && walker.Waypoint < walker.Park.Length)
                {
                    var start = walker.Waypoint == 0 ? _walks.Nodes[walker.Node].Position : walker.Park[walker.Waypoint - 1];
                    if (!Advance(walker, (walker.Park[walker.Waypoint] - start).Length, ref budget)) break;
                    walker.Waypoint++;
                }
            }
        }

        private static bool Advance(Walker walker, float length, ref float budget)
        {
            float move = Math.Min(budget, length - walker.Distance);
            walker.Distance += move;
            walker.Phase = (walker.Phase + move * 8) % (2 * MathF.PI);
            budget -= move;
            if (walker.Distance < length) return false;
            walker.Distance = 0;
            return true;
        }

        public bool SampleCitizenPose(EntityId id, out Vec3 pos, out Vec3 forward, out float walkPhase)
        {
            pos = default;
            forward = new Vec3(0, 0, 1);
            walkPhase = 0;
            if (!_signals.IsCurrent || !_walkers.TryGet(id, out var walker)) return false;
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
