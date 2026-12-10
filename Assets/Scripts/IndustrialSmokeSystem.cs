using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    internal sealed class IndustrialSmokeSystem : IDisposable
    {
        private const MeshUpdateFlags DynamicMeshFlags =
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
        private const int PuffsPerEmitter = 7;
        private const int MaxWorkshopEmitters = 24;
        private const int InitialEmitterCapacity = 32 + MaxWorkshopEmitters;
        private const float WorkshopPlumeRange = 60f;
        private static readonly Vector2[] Corners =
        {
            new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(1f, 1f), new Vector2(-1f, 1f)
        };

        private readonly struct Plume
        {
            public readonly Color32 Color;
            public readonly float Rate, Rise, Drift, Radius;

            public Plume(Color32 color, float rate, float rise, float drift, float radius)
            {
                Color = color;
                Rate = rate;
                Rise = rise;
                Drift = drift;
                Radius = radius;
            }
        }

        private static readonly Plume Diesel = new Plume(new Color32(148, 151, 152, 112), 0.51f, 1.50f, 0.93f, 0.49f);
        private static readonly Plume Coal = new Plume(new Color32(71, 72, 76, 175), 0.26f, 3.04f, 2.25f, 0.93f);
        private static readonly Plume Steam = new Plume(new Color32(221, 229, 233, 104), 0.35f, 2.18f, 1.35f, 0.92f);
        private static readonly Plume Exhaust = new Plume(new Color32(110, 114, 117, 140), 0.36f, 1.95f, 1.34f, 0.62f);

        private static readonly Plume WorkshopExhaust = new Plume(new Color32(151, 153, 150, 67), .43f, 1.32f, .87f, .41f);
        private static readonly Plume Cremation = new Plume(new Color32(210, 217, 218, 70), .52f, 2.3f, .82f, .42f);

        private readonly BuildingManagerV2 _buildings;
        private readonly List<EntityId> _nearby = new List<EntityId>(1024);
        private readonly List<(Vector3 Origin, float Phase, Plume Profile, EntityId Facility)> _emitters = new List<(Vector3, float, Plume, EntityId)>(InitialEmitterCapacity);
        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private readonly Material _smokeMaterial;
        private readonly Bounds _mapBounds;

        private Vector3[] _centers = Array.Empty<Vector3>();
        private Vector2[] _offsets = Array.Empty<Vector2>();
        private Vector2[] _uv = Array.Empty<Vector2>();
        private Color32[] _colors = Array.Empty<Color32>();
        private int[] _triangles = Array.Empty<int>();
        private int _vertexCount;
        private int _triangleCount;
        private bool _topologyDirty;

        private float _time, _refresh;
        private int _buildingVersion = -1;
        private Vector2Int _view = new Vector2Int(int.MinValue, int.MinValue);

        internal IndustrialSmokeSystem(BuildingManagerV2 buildings, Transform parent)
        {
            _buildings = buildings;
            EnsurePlumeCapacity(InitialEmitterCapacity * PuffsPerEmitter);
            float span = buildings.Terrain.WorldSize;
            _mapBounds = new Bounds(new Vector3(span * 0.5f, 224f, span * 0.5f), new Vector3(span + 16f, 576f, span + 16f));
            _mesh = new Mesh { name = "IndustrialPlumes" };
            _mesh.MarkDynamic();
            _mesh.bounds = _mapBounds;

            _go = new GameObject("IndustrialPlumes");
            _go.transform.SetParent(parent, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer renderer = _go.AddComponent<MeshRenderer>();
            Shader smokeShader = Resources.Load<Shader>("XCityIndustrialPlume");
            if (smokeShader != null)
            {
                _smokeMaterial = new Material(smokeShader);
                renderer.sharedMaterial = _smokeMaterial;
            }
            else
            {
                Debug.LogError("Could not load the industrial plume shader.");
                renderer.enabled = false;
            }
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

        }

        internal void Update(float dt, Vector3 focus)
        {
            if (dt > 0f) _time += dt;
            _refresh -= Time.unscaledDeltaTime;
            var view = new Vector2Int(Mathf.FloorToInt(focus.x / 24f), Mathf.FloorToInt(focus.z / 24f));
            bool changed = view != _view || _buildings.Version != _buildingVersion;
            if (changed && _refresh <= 0f)
            {
                _view = view;
                _buildingVersion = _buildings.Version;
                _refresh = .2f;
                RebuildSources(focus);
                ResizePlumeMesh();
            }
            else changed = false;

            if (_emitters.Count == 0 || (!changed && dt <= 0f)) return;
            int vertex = 0;
            foreach (var emitter in _emitters)
            {
                Plume profile = emitter.Profile;
                bool visible = !emitter.Facility.IsValid ||
                    (_buildings.TryGet(emitter.Facility, out var facility) && facility.DailyProcessed > 0);
                for (int p = 0; p < PuffsPerEmitter; p++)
                {
                    float age = Mathf.Repeat(_time * profile.Rate + emitter.Phase + p / (float)PuffsPerEmitter, 1f);
                    float drift = age * age * profile.Drift;
                    float sway = Mathf.Sin(age * 5.1f + emitter.Phase * 6.28f + p * 1.29f) * age * 0.16f;
                    Vector3 center = emitter.Origin + new Vector3(drift, age * profile.Rise, drift * 0.58f + sway);
                    float radius = Mathf.Lerp(0.065f, profile.Radius, Mathf.Sqrt(age));
                    float fade = Mathf.Min(age * 14f, 1f) * (1f - age) * (1f - age);
                    Color32 color = profile.Color;
                    color.a = visible ? (byte)(color.a * fade) : (byte)0;
                    for (int c = 0; c < Corners.Length; c++)
                    {
                        _centers[vertex] = center;
                        _offsets[vertex] = new Vector2(Corners[c].x * radius, Corners[c].y * radius * 0.86f);
                        _colors[vertex++] = color;
                    }
                }
            }

            _mesh.SetVertices(_centers, 0, _vertexCount, DynamicMeshFlags);
            _mesh.SetColors(_colors, 0, _vertexCount, DynamicMeshFlags);
            _mesh.SetUVs(1, _offsets, 0, _vertexCount, DynamicMeshFlags);
            if (_topologyDirty)
            {
                _mesh.SetUVs(0, _uv, 0, _vertexCount, DynamicMeshFlags);
                _mesh.SetTriangles(_triangles, 0, _triangleCount, 0, false, 0);
                _mesh.bounds = _mapBounds;
                _topologyDirty = false;
            }
        }

        private void ResizePlumeMesh()
        {
            int quads = _emitters.Count * PuffsPerEmitter;
            int vertCount = quads * 4;
            int triCount = quads * 6;
            if (vertCount == _vertexCount) return;

            _vertexCount = vertCount;
            _triangleCount = triCount;
            _topologyDirty = true;
            _mesh.Clear();
            _mesh.bounds = _mapBounds;
            if (vertCount == 0) return;

            _mesh.indexFormat = vertCount > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            EnsurePlumeCapacity(quads);
        }

        private void EnsurePlumeCapacity(int quads)
        {
            int oldQuads = _centers.Length / 4;
            if (oldQuads >= quads) return;
            int capacity = Math.Max(quads, oldQuads * 2);
            Array.Resize(ref _centers, capacity * 4);
            Array.Resize(ref _offsets, capacity * 4);
            Array.Resize(ref _uv, capacity * 4);
            Array.Resize(ref _colors, capacity * 4);
            Array.Resize(ref _triangles, capacity * 6);
            for (int q = oldQuads; q < capacity; q++)
            {
                int v = q * 4;
                int t = q * 6;
                for (int c = 0; c < Corners.Length; c++) _uv[v + c] = Corners[c];
                _triangles[t] = v;
                _triangles[t + 1] = v + 1;
                _triangles[t + 2] = v + 2;
                _triangles[t + 3] = v;
                _triangles[t + 4] = v + 2;
                _triangles[t + 5] = v + 3;
            }
        }

        private void RebuildSources(Vector3 focus)
        {
            _emitters.Clear();
            const float radius = 124f;
            int workshopEmitters = 0;
            _buildings.QueryBuildings(new Bounds2D(focus.x - radius, focus.z - radius, focus.x + radius, focus.z + radius), _nearby);
            foreach (var id in _nearby)
            {
                ref var building = ref _buildings.GetSimulationRef(id);
                if (building.Level <= 0) continue;
                var origin = RoadRibbonRenderer.Vector(building.Position);
                var facing = Quaternion.Euler(0, building.YawRadians * Mathf.Rad2Deg, 0);
                float phase = (id.Index * .618034f) % 1;
                if (building.IsSmallIndustrialWorkshop)
                {
                    float dx = origin.x - focus.x, dz = origin.z - focus.z;
                    if (workshopEmitters < MaxWorkshopEmitters && dx * dx + dz * dz <= WorkshopPlumeRange * WorkshopPlumeRange &&
                        !building.Abandoned && BuildingMeshFactory.TrySmallIndustrialPlume(building, out var opening))
                    {
                        _emitters.Add((origin + facing * opening, phase, WorkshopExhaust, default));
                        workshopEmitters++;
                    }
                    continue;
                }
                if (building.Model == BuildingModel.Crematorium)
                {
                    var opening = BuildingMeshFactory.CrematoriumExhaust(building.Width, building.Depth);
                    _emitters.Add((origin + facing * opening, phase, Cremation, id));
                    continue;
                }
                var exhaust = building.Model == BuildingModel.CoalPlant ? Coal :
                    building.Model is BuildingModel.DieselPlant or BuildingModel.GasPlant ? Diesel : Exhaust;
                if (BuildingRendererV2.UsesMetricUtilityMesh(building))
                {
                    for (int i = 0; BuildingMeshFactory.TryMetricUtilityPlume(building.Model, i,
                        out var opening, out bool isSteam); i++)
                        _emitters.Add((origin + facing * opening, phase + i * .41f, isSteam ? Steam : exhaust, default));
                    continue;
                }
                var visual = BuildingRendererV2.VisualOf(building);
                int style = BuildingStyleCatalog.Applies(visual) ? building.Style : -1;
                if (!IndustrialMeshFactory.TryGetPlumeOffset(visual, 4, style, out var offset, out bool steam)) continue;
                var profile = steam ? Steam : exhaust;
                _emitters.Add((origin + facing * offset, phase, profile, default));
                if ((building.Model == BuildingModel.DieselPlant || BuildingStyleCatalog.IndustrialLotModelIndex(visual, visual.Style) >= 0) &&
                    IndustrialMeshFactory.TryGetPlumeOffset(visual, 4, style, out var secondary, out _, true))
                    _emitters.Add((origin + facing * secondary, phase + .41f, profile, default));
            }
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_smokeMaterial);
            UnityEngine.Object.Destroy(_go);
        }
    }
}
