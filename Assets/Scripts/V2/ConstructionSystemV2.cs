using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity.V2
{
    // Construction geometry has its own pages so moving cranes never rebuild a city chunk.
    internal sealed class ConstructionSystemV2 : IDisposable
    {
        // Same concrete, scaffold and tower-crane palette as the original construction sites.
        private static readonly Color32 Concrete = new Color32(175, 178, 182, 255), Slab = new Color32(198, 200, 202, 255),
            Scaffold = new Color32(190, 178, 154, 255), Crane = new Color32(236, 178, 36, 255), Steel = new Color32(82, 86, 92, 255);

        private readonly struct Site
        {
            internal readonly float OpenedAt;
            internal readonly float Start;
            internal readonly float Duration;
            internal readonly bool WaitingForDelivery;
            internal readonly int HalfwayTruckCount;
            internal readonly bool HalfwayDispatched;
            internal readonly ConstructionEnvelope Shape;
            internal readonly Vec3 Position;
            internal readonly RoadPoint Facing;

            internal Site(float openedAt, float start, float duration, bool waitingForDelivery, int halfwayTruckCount, bool halfwayDispatched, ConstructionEnvelope shape, Vec3 position, RoadPoint facing)
            {
                OpenedAt = openedAt;
                Start = start;
                Duration = duration;
                WaitingForDelivery = waitingForDelivery;
                HalfwayTruckCount = halfwayTruckCount;
                HalfwayDispatched = halfwayDispatched;
                Shape = shape;
                Position = position;
                Facing = facing;
            }

            internal Site BeginBuild(float now) =>
                new Site(OpenedAt, now, Duration, false, HalfwayTruckCount, HalfwayDispatched, Shape, Position, Facing);

            internal Site MarkHalfwayDispatched() =>
                new Site(OpenedAt, Start, Duration, WaitingForDelivery, HalfwayTruckCount, true, Shape, Position, Facing);
        }

        private readonly BuildingManagerV2 _manager;
        private readonly RibbonChunkPages _pages;
        private readonly Dictionary<EntityId, Site> _sites = new Dictionary<EntityId, Site>();
        private readonly List<EntityId> _ids = new List<EntityId>();
        // Buildings already standing; a change to one (capacity, level, module) redraws it without a new site.
        private readonly HashSet<EntityId> _standing = new HashSet<EntityId>();
        private readonly MeshBuilder _local = new MeshBuilder(true);
        private float _time;
        internal event Action<EntityId> Finished;
        internal event Action<EntityId, int> HalfwayReached;

        internal ConstructionSystemV2(BuildingManagerV2 manager, Transform root, Material material)
        {
            _manager = manager;
            _pages = new RibbonChunkPages(root, material, null, null, null);
            manager.CopyIds(_ids);
            _standing.UnionWith(_ids);
            manager.BuildingChanged += Changed;
        }

        internal bool Active(EntityId id) => _sites.ContainsKey(id);

        internal void NotifyDeliveryArrived(EntityId id)
        {
            if (_sites.TryGetValue(id, out var site) && site.WaitingForDelivery)
                _sites[id] = site.BeginBuild(_time);
        }

        private void Changed(EntityId id)
        {
            if (_manager.TryGet(id, out var b))
            {
                // A site already running keeps its start time; only a building new to the city opens one.
                Site current = default;
                bool existing = _sites.TryGetValue(id, out current);
                if (!_standing.Add(id) && !existing) return;
                float openedAt = existing ? current.OpenedAt : _time;
                float start = existing ? current.Start : _time;
                if (b.CustomPolygon != null && b.CustomPolygon.Length > 0)
                {
                    float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
                    float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
                    for (int i = 0; i < b.CustomPolygon.Length; i++)
                    {
                        float x = b.CustomPolygon[i].X - b.Position.X;
                        float z = b.CustomPolygon[i].Z - b.Position.Z;
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (z < minZ) minZ = z;
                        if (z > maxZ) maxZ = z;
                    }
                    float lotW = Mathf.Max(1f, maxX - minX);
                    float lotD = Mathf.Max(1f, maxZ - minZ);
                    var origin = new Vector3((minX + maxX) * .5f, 0f, (minZ + maxZ) * .5f);
                    float height = b.Height > 0 ? b.Height : 1.5f;
                    var shape = new ConstructionEnvelope(origin, lotW, lotD, lotW, lotD, 0f, 0f, height, 0, 0, 0, 0, 0);
                    float duration = BuildingRules.ConstructionDurationSeconds(lotW, lotD, height, isCustomPolygon: true);
                    bool waiting = existing && current.WaitingForDelivery;
                    _sites[id] = new Site(openedAt, start, duration, waiting, 0, existing && current.HalfwayDispatched, shape, b.Position, new RoadPoint(0f, 1f));
                }
                else
                {
                    _local.Clear();
                    BuildingRendererV2.BuildLocal(_local, b, true, includePlatformTails: false);
                    _local.TryComputeLocalBounds(0, Vector3.zero, 0, .14f, out var min, out var max, out var height);
                    var center = (min + max) * .5f;
                    float buildHeight = height > 0 ? height : b.Height;
                    var shape = new ConstructionEnvelope(Vector3.zero, b.Width, b.Depth,
                        max.x - min.x, max.z - min.z, center.x, center.z, buildHeight, 0, 0, 0, 0, 0);
                    float duration = BuildingRules.ConstructionDurationSeconds(b.Width, b.Depth, buildHeight);
                    bool requiresDelivery = b.Access.IsValid && BuildingRules.RequiresConstructionDeliveryToStart(b.Width, b.Depth, buildHeight);
                    bool waiting = existing ? current.WaitingForDelivery : requiresDelivery;
                    int halfwayTrucks = b.Access.IsValid ? BuildingRules.ConstructionHalfwayTruckCount(b.Width, b.Depth, buildHeight) : 0;
                    _sites[id] = new Site(openedAt, start, duration, waiting, halfwayTrucks, existing && current.HalfwayDispatched, shape, b.Position, BuildingRendererV2.Facing(b));
                }
            }
            else
            {
                _standing.Remove(id);
                if (_sites.Remove(id)) Clear(id);
            }
        }

        private void Clear(EntityId id)
        {
            _pages.Begin(id.Index, false);
            _pages.End();
        }

        internal void Tick(float simDt, float fadeDt, Func<Vec3, ChunkDetail> detail)
        {
            _time += Mathf.Max(0, simDt);
            _ids.Clear();
            foreach (var key in _sites.Keys) _ids.Add(key);
            for (int i = 0; i < _ids.Count; i++)
            {
                var id = _ids[i];
                var site = _sites[id];
                float progress;
                if (site.WaitingForDelivery)
                {
                    if (_time - site.OpenedAt >= BuildingRules.MaxConstructionDeliveryWaitSeconds)
                    {
                        site = site.BeginBuild(_time);
                        _sites[id] = site;
                        progress = 0f;
                    }
                    else
                    {
                        progress = 0f;
                    }
                }
                else
                {
                    progress = (_time - site.Start) / site.Duration;
                    if (!site.HalfwayDispatched && site.HalfwayTruckCount > 0 && progress >= 0.5f)
                    {
                        site = site.MarkHalfwayDispatched();
                        _sites[id] = site;
                        HalfwayReached?.Invoke(id, site.HalfwayTruckCount);
                    }
                }
                if (!site.WaitingForDelivery && progress >= 1)
                {
                    Clear(id);
                    _sites.Remove(id);
                    Finished?.Invoke(id);
                    continue;
                }
                _pages.Begin(id.Index, false);
                if (detail(site.Position) != ChunkDetail.Hidden)
                {
                    _local.Clear();
                    DrawSite(site.Shape, progress, id.Index);
                    _local.RotateHorizontal(0, Vector3.zero, site.Facing);
                    _pages.AppendModel(_local, RoadRibbonRenderer.Vector(site.Position));
                }
                _pages.End();
            }
            _pages.Tick(fadeDt);
        }

        private void DrawSite(ConstructionEnvelope shape, float progress, int phase)
        {
            float maxW = Mathf.Max(.6f, shape.LotWidth - .4f);
            float maxD = Mathf.Max(.6f, shape.LotDepth - .4f);
            float w = Mathf.Clamp(shape.BodyWidth, Mathf.Min(1f, maxW), maxW);
            float d = Mathf.Clamp(shape.BodyDepth, Mathf.Min(1f, maxD), maxD);
            float h = Mathf.Max(.4f, shape.Height * Mathf.SmoothStep(.05f, 1f, progress));
            var origin = shape.Origin;
            var center = origin + new Vector3(shape.BodyOffsetX, 0, shape.BodyOffsetZ);
            _local.AddBox(origin + Vector3.up * .05f, new Vector3(shape.LotWidth, .1f, shape.LotDepth), Concrete, Slab);
            _local.AddBox(center + Vector3.up * (h / 2), new Vector3(w * .7f, h, d * .7f), Concrete, Slab);
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    _local.AddBox(center + new Vector3(x * w * .5f, h * .5f, z * d * .5f), new Vector3(.12f, h + .3f, .12f), Scaffold, Steel);
            for (float floor = .5f; floor <= h; floor += 1.6f)
                _local.AddBox(center + Vector3.up * floor, new Vector3(w + .2f, .12f, d + .2f), Scaffold, Slab);
            float mast = Mathf.Max(3, shape.Height + 1.5f);
            var basePoint = origin + new Vector3(-shape.LotWidth * .43f, 0, -shape.LotDepth * .43f);
            _local.AddBox(basePoint + Vector3.up * (mast / 2), new Vector3(.25f, mast, .25f), Crane, Crane);
            float reach = Mathf.Max(2f, Mathf.Sqrt(w * w + d * d) * .65f);
            int jib = _local.VertexCount;
            var pivot = basePoint + Vector3.up * mast;
            _local.AddBox(pivot + Vector3.forward * (reach * .35f), new Vector3(.22f, .22f, reach * 1.3f), Crane, Crane);
            float hook = .35f + .55f * (1 + Mathf.Sin(_time * 2 + phase));
            _local.AddBox(pivot + new Vector3(0, -hook / 2, reach * .8f), new Vector3(.04f, hook, .04f), Steel, Steel);
            float yaw = phase + Mathf.Sin(_time + phase) * .85f;
            _local.RotateHorizontal(jib, pivot, new RoadPoint(Mathf.Sin(yaw), Mathf.Cos(yaw)));
        }

        public void Dispose()
        {
            _manager.BuildingChanged -= Changed;
            _pages.Dispose();
        }
    }
}
