using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed class IndustrialSmokeSystem : IDisposable
    {
        private const int PuffsPerEmitter = 7;
        private const float RotorDegreesPerSecond = 72f; // 12 rpm at normal game speed.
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

        private readonly CitySimulation _city;
        private readonly ConstructionSystem _construction;
        private readonly BuildingChunkRenderer _buildings;
        private readonly float _cellSize;
        private readonly List<(Vector3 Origin, float Phase, Plume Profile)> _emitters = new List<(Vector3, float, Plume)>(32);
        private readonly List<(int X, int Z, Vector3 Hub, Quaternion Facing, float Phase)> _rotors =
            new List<(int, int, Vector3, Quaternion, float)>(16);
        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private readonly Mesh _rotorMesh;
        private readonly Material _smokeMaterial;
        private readonly Material _rotorMaterial;
        private readonly Bounds _mapBounds;

        private Vector3[] _centers = Array.Empty<Vector3>();
        private Vector2[] _offsets = Array.Empty<Vector2>();
        private Vector2[] _uv = Array.Empty<Vector2>();
        private Color32[] _colors = Array.Empty<Color32>();
        private int[] _triangles = Array.Empty<int>();

        private bool _dirty = true;
        private int _lastConstructionCount = -1;
        private int _lastRoadVersion = -1;
        private float _time;
        private WorldView _view;

        public IndustrialSmokeSystem(CitySimulation city, ConstructionSystem construction, BuildingChunkRenderer buildings,
            float cellSize, Material material, Transform parent)
        {
            _city = city;
            _construction = construction;
            _buildings = buildings;
            _cellSize = cellSize;
            _rotorMaterial = material;

            float span = CitySimulation.GridSize * cellSize;
            _mapBounds = new Bounds(new Vector3(span * 0.5f, 4f, span * 0.5f),
                new Vector3(span + 8f, 20f + 2f * WorldTerrain.MaxSurfaceY, span + 8f));
            _mesh = new Mesh { name = "IndustrialPlumes" };
            _mesh.MarkDynamic();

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

            _rotorMesh = new Mesh { name = "WindTurbineRotor" };
            var rotor = new MeshBuilder();
            rotor.SetFrame(Vector3.zero, 0);
            IndustrialMeshFactory.BuildWindRotor(rotor, Vector3.zero);
            rotor.ApplyTo(_rotorMesh);

            _city.CellChanged += OnCellChanged;
            _city.TerrainChanged += OnCellChanged;
        }

        private void OnCellChanged(int x, int z) => _dirty = true;

        public void Prewarm(float seconds) => Update(seconds);

        public void SetView(WorldView view)
        {
            if (_view.SameAnchor(view)) return;
            _view = view;
            _dirty = true;
        }

        public void SetVisible(bool visible)
        {
            if (_go.activeSelf != visible) _go.SetActive(visible);
        }

        public void DrawWindRotors()
        {
            if (!_go.activeSelf) return;
            Matrix4x4 world = _go.transform.localToWorldMatrix;
            foreach (var rotor in _rotors)
            {
                if (!_buildings.HasAnimatedWindAt(rotor.X, rotor.Z)) continue;
                Quaternion spin = Quaternion.AngleAxis(-(_time * RotorDegreesPerSecond + rotor.Phase), Vector3.forward);
                Matrix4x4 model = Matrix4x4.TRS(rotor.Hub, rotor.Facing * spin, Vector3.one);
                Graphics.DrawMesh(_rotorMesh, world * model, _rotorMaterial, _go.layer, null, 0, null, ShadowCastingMode.On, true);
            }
        }

        public void Update(float dt)
        {
            if (dt > 0f) _time += dt;
            int activeSites = _construction.ActiveSiteCount;
            int roadVersion = _city.Roads.Version;
            bool changed = _dirty || activeSites != _lastConstructionCount || roadVersion != _lastRoadVersion;
            if (changed)
            {
                RebuildSources();
                _lastConstructionCount = activeSites;
                _lastRoadVersion = roadVersion;
                _dirty = false;
                ResizePlumeMesh();
            }

            if (_emitters.Count == 0 || (!changed && dt <= 0f)) return;
            int vertex = 0;
            foreach (var emitter in _emitters)
            {
                Plume profile = emitter.Profile;
                for (int p = 0; p < PuffsPerEmitter; p++)
                {
                    float age = Mathf.Repeat(_time * profile.Rate + emitter.Phase + p / (float)PuffsPerEmitter, 1f);
                    float drift = age * age * profile.Drift;
                    float sway = Mathf.Sin(age * 5.1f + emitter.Phase * 6.28f + p * 1.29f) * age * 0.16f;
                    Vector3 center = emitter.Origin + new Vector3(drift, age * profile.Rise, drift * 0.58f + sway);
                    float radius = Mathf.Lerp(0.065f, profile.Radius, Mathf.Sqrt(age));
                    float fade = Mathf.Min(age * 14f, 1f) * (1f - age) * (1f - age);
                    Color32 color = profile.Color;
                    color.a = (byte)(color.a * fade);
                    for (int c = 0; c < Corners.Length; c++)
                    {
                        _centers[vertex] = center;
                        _offsets[vertex] = new Vector2(Corners[c].x * radius, Corners[c].y * radius * 0.86f);
                        _colors[vertex++] = color;
                    }
                }
            }

            _mesh.vertices = _centers;
            _mesh.colors32 = _colors;
            _mesh.uv2 = _offsets;
            if (changed)
            {
                _mesh.uv = _uv;
                _mesh.triangles = _triangles;
            }
            _mesh.bounds = _mapBounds;
        }

        private void ResizePlumeMesh()
        {
            int quads = _emitters.Count * PuffsPerEmitter;
            if (_centers.Length == quads * 4) return;
            _mesh.Clear();
            _mesh.indexFormat = quads * 4 > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            _centers = new Vector3[quads * 4];
            _offsets = new Vector2[quads * 4];
            _uv = new Vector2[quads * 4];
            _colors = new Color32[quads * 4];
            _triangles = new int[quads * 6];
            for (int q = 0; q < quads; q++)
            {
                int v = q * 4;
                int t = q * 6;
                for (int c = 0; c < 4; c++) _uv[v + c] = Corners[c];
                _triangles[t] = v;
                _triangles[t + 1] = v + 1;
                _triangles[t + 2] = v + 2;
                _triangles[t + 3] = v;
                _triangles[t + 4] = v + 2;
                _triangles[t + 5] = v + 3;
            }
        }

        private void RebuildSources()
        {
            _emitters.Clear();
            _rotors.Clear();
            for (int x = _view.MinX; x <= _view.MaxX; x++)
            for (int z = _view.MinZ; z <= _view.MaxZ; z++)
            {
                if (_construction.IsSiteActive(x, z)) continue;
                CityCell cell = _city.GetCell(x, z);
                if (cell.Level <= 0 || (cell.Model == BuildingModel.Incinerator &&
                    _city.GetZoneStatus(x, z) != ZoneStatus.Developed)) continue;

                BuildingLot? lot = cell.HasBuildingLot ? _city.GetBuildingLot(x, z) : (BuildingLot?)null;
                int turns = BuildingChunkRenderer.PickQuarterTurns(_city, x, z);
                float phase = (BuildingMeshFactory.Hash(x, z, 881) & 255u) / 255f;
                if (cell.Model == BuildingModel.WindPlant)
                {
                    Quaternion facing = Quaternion.AngleAxis(turns * 90f, Vector3.up);
                    var ground = new Vector3((x + 0.5f) * _cellSize, CityChunkRenderer.LotTopY(x, z), (z + 0.5f) * _cellSize);
                    if (lot is BuildingLot windLot)
                        ground = new Vector3((windLot.MinX + windLot.Width * 0.5f) * _cellSize,
                            windLot.SurfaceTop() + CityChunkRenderer.BuildingBase, (windLot.MinZ + windLot.Depth * 0.5f) * _cellSize);
                    _rotors.Add((x, z, ground + facing * IndustrialMeshFactory.WindHub, facing, phase * 360f));
                    continue;
                }

                int style = cell.Type == CellType.Industrial ? BuildingChunkRenderer.PickZonedStyle(_city, x, z, cell) : -1;
                if (IndustrialMeshFactory.TryGetPlumeEmitter(x, z, cell, turns, _cellSize, style,
                    out Vector3 position, out bool steam, lot))
                {
                    Plume profile = steam ? Steam : cell.Model == BuildingModel.CoalPlant ? Coal :
                        cell.Model is BuildingModel.DieselPlant or BuildingModel.GasPlant ? Diesel : Exhaust;
                    _emitters.Add((position, phase, profile));
                    if ((cell.Model == BuildingModel.DieselPlant || BuildingStyleCatalog.IndustrialLotModelIndex(cell, cell.Style) >= 0) &&
                        IndustrialMeshFactory.TryGetPlumeEmitter(x, z, cell, turns,
                        _cellSize, style, out Vector3 second, out _, lot, secondary: true))
                        _emitters.Add((second, phase + 0.41f, profile));
                }
            }
        }

        public void Dispose()
        {
            _city.CellChanged -= OnCellChanged;
            _city.TerrainChanged -= OnCellChanged;
            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_rotorMesh);
            UnityEngine.Object.Destroy(_smokeMaterial);
            UnityEngine.Object.Destroy(_go);
        }
    }
}
