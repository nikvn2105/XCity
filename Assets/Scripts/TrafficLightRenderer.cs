using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed class TrafficLightRenderer : IDisposable
    {
        private readonly CitySimulation _city;
        private readonly float _size;
        private readonly GameObject _root;
        private readonly Mesh _mesh, _glow;
        private readonly Material _glowMaterial;
        private readonly MeshBuilder _geometry = new MeshBuilder(), _halos = new MeshBuilder();
        private readonly List<Head> _heads = new List<Head>();
        private WorldView _view;
        private int _revision = -1, _terrain = -1;

        private static readonly Color32 Pole = new Color32(54, 63, 69, 255);
        // Alpha 3 (< 0.025) makes XCity/VertexColor treat the lit lens as always emissive.
        private static readonly Color32[] Lit =
        {
            new Color32(255, 58, 45, 3), new Color32(255, 188, 50, 3), new Color32(77, 246, 125, 3)
        };
        private static readonly Color32[] Unlit =
        {
            new Color32(88, 35, 31, 255), new Color32(76, 60, 26, 255), new Color32(29, 73, 48, 255)
        };
        private static readonly Color32 NoGlow = new Color32(0, 0, 0, 0);
        private static readonly Vector3[] HeadAxis = { Vector3.forward, Vector3.right };

        private struct Head
        {
            public int Anchor, LastLamp, Vertex, GlowVertex;
            public bool EastWest;
        }

        internal TrafficLightRenderer(CitySimulation city, float size, Material material, Transform parent)
        {
            _city = city;
            _size = size;
            _root = new GameObject("TrafficSignals");
            _root.transform.SetParent(parent, false);
            _mesh = CreateLayer("Signals", material);
            var shader = Resources.Load<Shader>("XCityGlow");
            if (shader != null)
            {
                _glowMaterial = new Material(shader);
                _glow = CreateLayer("SignalGlow", _glowMaterial);
            }
        }

        private Mesh CreateLayer(string name, Material material)
        {
            var layer = new GameObject(name);
            layer.transform.SetParent(_root.transform, false);
            var mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            layer.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = layer.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return mesh;
        }

        internal void Update(WorldView view)
        {
            int revision = _city.TrafficLightVersion, terrain = _city.TerrainVersion;
            if (revision != _revision || terrain != _terrain || !_view.SameAnchor(view))
            {
                _revision = revision;
                _terrain = terrain;
                _view = view;
                Rebuild();
            }

            bool changed = false;
            for (int i = 0; i < _heads.Count; i++)
            {
                Head head = _heads[i];
                SignalPhase phase = _city.GetSignalPhase(head.Anchor);
                int lamp = head.EastWest
                    ? phase == SignalPhase.EastWest ? 2 : phase == SignalPhase.EastWestYellow ? 1 : 0
                    : phase == SignalPhase.NorthSouth ? 2 : phase == SignalPhase.NorthSouthYellow ? 1 : 0;
                if (lamp == head.LastLamp) continue;
                for (int color = 0; color < 3; color++)
                {
                    _geometry.SetVertexColor(head.Vertex + color * 24, 24, color == lamp ? Lit[color] : Unlit[color]);
                    if (_glow != null)
                    {
                        Color32 tint = Lit[color];
                        tint.a = 255;
                        int glowStart = head.GlowVertex + color * 24;
                        for (int triangle = 0; triangle < 8; triangle++)
                            _halos.SetVertexColor(glowStart + triangle * 3, 1, color == lamp ? tint : NoGlow);
                    }
                }
                head.LastLamp = lamp;
                _heads[i] = head;
                changed = true;
            }
            if (!changed) return;
            _geometry.ApplyColors(_mesh);
            if (_glow != null) _halos.ApplyColors(_glow);
        }

        private void Rebuild()
        {
            _heads.Clear();
            _geometry.Clear();
            _halos.Clear();
            var lights = _city.ActiveLights();
            while (lights.MoveNext())
            {
                int tile = lights.Current.Key, anchor = lights.Current.Value;
                if (tile != anchor) continue;
                int x = tile / CitySimulation.GridSize, z = tile % CitySimulation.GridSize;
                int minX = x, minZ = z, maxX = x, maxZ = z;
                for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (_city.TrafficLightAnchor(x + dx, z + dz) != anchor) continue;
                    minX = Math.Min(minX, x + dx); maxX = Math.Max(maxX, x + dx);
                    minZ = Math.Min(minZ, z + dz); maxZ = Math.Max(maxZ, z + dz);
                }
                if (!_view.Contains(minX, minZ) && !_view.Contains(maxX, maxZ)) continue;
                AddCorner(minX + 0.08f, minZ + 0.08f, anchor, 1, 1);
                AddCorner(maxX + 0.92f, minZ + 0.08f, anchor, -1, 1);
                AddCorner(minX + 0.08f, maxZ + 0.92f, anchor, 1, -1);
                AddCorner(maxX + 0.92f, maxZ + 0.92f, anchor, -1, -1);
                for (int ix = minX; ix <= maxX; ix++)
                for (int iz = minZ; iz <= maxZ; iz++)
                    if (_city.TrafficLightAnchor(ix, iz) == anchor) AddStopLines(ix, iz, anchor);
            }

            _geometry.ApplyTo(_mesh);
            if (_glow != null) _halos.ApplyTo(_glow);
        }

        private void AddCorner(float x, float z, int anchor, int signX, int signZ)
        {
            float wx = x * _size, wz = z * _size;
            var foot = new Vector3(wx, WorldTerrain.SurfaceY(wx, wz, _size) + 0.04f, wz);
            _geometry.AddBox(foot + Vector3.up * 0.85f, new Vector3(0.08f, 1.70f, 0.08f), Pole, Pole);
            for (int axis = 0; axis < 2; axis++)
            {
                Vector3 toward = HeadAxis[axis] * (axis == 0 ? -signZ : -signX);
                Vector3 boxOffset = toward * 0.13f;
                Vector3 body = foot + Vector3.up * 1.51f + boxOffset;
                _geometry.AddBox(body, new Vector3(0.23f, 0.55f, 0.23f), Pole, Pole);
                _heads.Add(new Head { Anchor = anchor, EastWest = axis == 1, LastLamp = -1,
                    Vertex = _geometry.VertexCount, GlowVertex = _halos.VertexCount });
                for (int color = 0; color < 3; color++)
                {
                    // Faces point toward the approaching car, with a narrow rim visible from above.
                    Vector3 lens = body + toward * 0.116f + Vector3.up * (0.17f - color * 0.17f);
                    _geometry.AddBox(lens, new Vector3(0.13f, 0.13f, 0.13f), Unlit[color], Unlit[color], bottom: true);
                    if (_glow == null) continue;
                    Halo(lens, Vector3.right);
                    Halo(lens, Vector3.forward);
                }
            }
        }

        private void Halo(Vector3 center, Vector3 side)
        {
            Vector3 h = side * 0.22f, v = Vector3.up * 0.22f;
            Vector3 outward = Vector3.Cross(side, v);
            _halos.AddTriangle(center, center - h - v, center - h + v, outward, NoGlow);
            _halos.AddTriangle(center, center - h + v, center + h + v, outward, NoGlow);
            _halos.AddTriangle(center, center + h + v, center + h - v, outward, NoGlow);
            _halos.AddTriangle(center, center + h - v, center - h - v, outward, NoGlow);
        }

        private void AddStopLines(int x, int z, int anchor)
        {
            int size = CitySimulation.GridSize;
            for (int d = 0; d < 4; d++)
            {
                int nx = x + (d == 0 ? -1 : d == 1 ? 1 : 0), nz = z + (d == 2 ? -1 : d == 3 ? 1 : 0);
                if ((uint)nx >= size || (uint)nz >= size || _city.TrafficLightAnchor(nx, nz) == anchor ||
                    ((int)_city.Roads.GetVehicleExits(nx, nz) & (1 << (d ^ 1))) == 0) continue;
                Vector3 outward = d switch { 0 => Vector3.left, 1 => Vector3.right, 2 => Vector3.back, _ => Vector3.forward };
                Vector3 right = new Vector3(-outward.z, 0f, outward.x);
                Vector3 center = new Vector3((x + 0.5f) * _size, 0f, (z + 0.5f) * _size) +
                    outward * ((1.5f - TrafficLightRules.StopProgress) * _size);
                bool avenue = _city.Roads.GetAvenueMedian(nx, nz) != RoadConnections.None;
                float from = (avenue ? -0.39f : 0.045f) * _size, to = (avenue ? 0.39f : 0.30f) * _size;
                Vector3 a = center + right * from - outward * 0.04f, b = center + right * to - outward * 0.04f;
                Vector3 c = center + right * to + outward * 0.04f, e = center + right * from + outward * 0.04f;
                var paint = new Color32(234, 233, 216, 255);
                _geometry.AddQuad(Grade(a), Grade(b), Grade(c), Grade(e), Vector3.up, paint);
            }

            Vector3 Grade(Vector3 p)
            {
                p.y = _city.RoadSurfaceY(p.x, p.z, _size) + CityChunkRenderer.RoadY + 0.022f;
                return p;
            }
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_mesh);
            if (_glow != null) UnityEngine.Object.Destroy(_glow);
            if (_glowMaterial != null) UnityEngine.Object.Destroy(_glowMaterial);
            UnityEngine.Object.Destroy(_root);
        }
    }

    public partial class XCityBootstrap
    {
        private TrafficLightRenderer _trafficLightRenderer;

        private void UpdateTrafficLightVisuals()
        {
            if (_trafficLightRenderer == null && _city.TrafficLightVersion != 0)
                _trafficLightRenderer = new TrafficLightRenderer(_city, CellSize, _vertexColorMat, transform);
            _trafficLightRenderer?.Update(LocalView);
        }

        private void ToggleTrafficLight(Vector2Int cell)
        {
            SignalQuote quote = _city.QuoteTrafficLight(cell.x, cell.y);
            if (!_city.TryToggleTrafficLight(cell.x, cell.y))
            {
                ShowToast(quote == SignalQuote.NotJunction ? UiText.TrafficLightNeedsJunction : UiText.TrafficLightNeedsMoney,
                    UiTheme.Warning, UiIcon.Info);
                return;
            }
            _cityDirty = true;
            if (quote == SignalQuote.Install) _audio?.PlayBuild();
            else _audio?.PlayBulldoze();
            ShowToast(quote == SignalQuote.Install ? UiText.TrafficLightInstalled : UiText.TrafficLightRemoved,
                UiTheme.Active, UiIcon.Road);
            RefreshHUD();
        }
    }
}
