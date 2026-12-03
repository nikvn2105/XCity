using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity.V2
{
    // Construction geometry has its own pages so moving cranes never rebuild a city chunk.
    internal sealed class ConstructionSystemV2 : IDisposable
    {
        private const float BuildDuration = 3.2f;
        // Same concrete, scaffold and tower-crane palette as the original construction sites.
        private static readonly Color32 Concrete = new Color32(175, 178, 182, 255), Slab = new Color32(198, 200, 202, 255),
            Scaffold = new Color32(190, 178, 154, 255), Crane = new Color32(236, 178, 36, 255), Steel = new Color32(82, 86, 92, 255);

        private readonly BuildingManagerV2 _manager;
        private readonly RibbonChunkPages _pages;
        private readonly Dictionary<EntityId, (float Start, ConstructionEnvelope Shape)> _sites = new Dictionary<EntityId, (float, ConstructionEnvelope)>();
        private readonly List<EntityId> _ids = new List<EntityId>();
        private readonly MeshBuilder _local = new MeshBuilder(true);
        private float _time;
        internal event Action<EntityId> Finished;

        internal ConstructionSystemV2(BuildingManagerV2 manager, Transform root, Material material)
        {
            _manager = manager;
            _pages = new RibbonChunkPages(root, material, null, null, null);
            manager.BuildingChanged += Changed;
        }

        internal bool Active(EntityId id) => _sites.ContainsKey(id);

        private void Changed(EntityId id)
        {
            if (_manager.TryGet(id, out var b) && b.CustomPolygon == null)
            {
                _local.Clear();
                BuildingRendererV2.BuildLocal(_local, b, true);
                _local.TryComputeLocalBounds(0, Vector3.zero, 0, .14f, out var min, out var max, out var height);
                var center = (min + max) * .5f;
                _sites[id] = (_time, new ConstructionEnvelope(Vector3.zero, b.Width, b.Depth,
                    max.x - min.x, max.z - min.z, center.x, center.z, height > 0 ? height : b.Height, 0, 0, 0, 0, 0));
            }
            else if (_sites.Remove(id)) Clear(id);
        }

        private void Clear(EntityId id)
        {
            _pages.Begin(id.Index, false);
            _pages.End();
        }

        internal void Tick(float dt, Func<Vec3, ChunkDetail> detail)
        {
            _time += Mathf.Max(0, dt);
            _ids.Clear();
            _ids.AddRange(_sites.Keys);
            foreach (var id in _ids)
            {
                var site = _sites[id];
                float progress = (_time - site.Start) / BuildDuration;
                if (progress >= 1)
                {
                    Clear(id);
                    _sites.Remove(id);
                    Finished?.Invoke(id);
                    continue;
                }
                _manager.TryGet(id, out var b);
                _pages.Begin(id.Index, false);
                if (detail(b.Position) != ChunkDetail.Hidden)
                {
                    _local.Clear();
                    DrawSite(site.Shape, progress, id.Index);
                    _local.RotateHorizontal(0, Vector3.zero, BuildingRendererV2.Facing(b));
                    _pages.AppendModel(_local, RoadRibbonRenderer.Vector(b.Position));
                }
                _pages.End();
            }
            _pages.Tick(dt);
        }

        private void DrawSite(ConstructionEnvelope shape, float progress, int phase)
        {
            float w = Mathf.Clamp(shape.BodyWidth, 1, shape.LotWidth - .4f);
            float d = Mathf.Clamp(shape.BodyDepth, 1, shape.LotDepth - .4f);
            float h = Mathf.Max(.4f, shape.Height * Mathf.SmoothStep(.05f, 1f, progress));
            var center = new Vector3(shape.BodyOffsetX, 0, shape.BodyOffsetZ);
            _local.AddBox(Vector3.up * .05f, new Vector3(shape.LotWidth, .1f, shape.LotDepth), Concrete, Slab);
            _local.AddBox(center + Vector3.up * (h / 2), new Vector3(w * .7f, h, d * .7f), Concrete, Slab);
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    _local.AddBox(center + new Vector3(x * w * .5f, h * .5f, z * d * .5f), new Vector3(.12f, h + .3f, .12f), Scaffold, Steel);
            for (float floor = .5f; floor <= h; floor += 1.6f)
                _local.AddBox(center + Vector3.up * floor, new Vector3(w + .2f, .12f, d + .2f), Scaffold, Slab);
            float mast = Mathf.Max(3, shape.Height + 1.5f);
            var basePoint = new Vector3(-shape.LotWidth * .43f, 0, -shape.LotDepth * .43f);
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
