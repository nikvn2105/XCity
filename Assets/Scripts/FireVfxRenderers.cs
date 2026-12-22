using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace XCity
{
    internal sealed class FireVfxRenderers : IDisposable
    {
        private static readonly int DestinationBlend = Shader.PropertyToID("_DstBlend");

        private readonly GameObject _root;
        private readonly Material _fireMaterial, _smokeMaterial, _sparkMaterial;
        private readonly Mesh _facade;
        private readonly MeshRenderer _facadeRenderer;
        private readonly Vector3[] _vertices;
        private readonly Vector2[] _uvs;
        private readonly Color32[] _colors;
        private readonly int[] _indices;
        private readonly Light _light;
        private int _quadCount;

        internal readonly ParticleBatch Flames, Plumes, Sparks;
        internal bool IsReady => _root != null;

        internal FireVfxRenderers(Transform parent, int flames, int plumes, int sparks, int quads)
        {
            var shader = Resources.Load<Shader>("XCityFireVfx");
            if (shader == null)
            {
                Debug.LogError("Could not load the fire effects shader.");
                return;
            }

            _root = new GameObject("Fire effects");
            _root.transform.SetParent(parent, false);
            _fireMaterial = CreateMaterial(shader, FireVfxTextures.Flames, BlendMode.One, 3002);
            _smokeMaterial = CreateMaterial(shader, FireVfxTextures.Puff, BlendMode.OneMinusSrcAlpha, 3001);
            _sparkMaterial = CreateMaterial(shader, FireVfxTextures.Puff, BlendMode.One, 3002);
            Flames = new ParticleBatch(_root.transform, "Flames", _fireMaterial, flames, FireVfxTextures.FlameTiles);
            Plumes = new ParticleBatch(_root.transform, "Smoke and steam", _smokeMaterial, plumes, sort: true);
            Sparks = new ParticleBatch(_root.transform, "Embers", _sparkMaterial, sparks);

            var walls = new GameObject("Burning windows and soot");
            walls.transform.SetParent(_root.transform, false);
            _facade = new Mesh { name = "Fire facade overlays" };
            _facade.MarkDynamic();
            walls.AddComponent<MeshFilter>().sharedMesh = _facade;
            _facadeRenderer = walls.AddComponent<MeshRenderer>();
            _facadeRenderer.sharedMaterial = _smokeMaterial;
            DisableShadows(_facadeRenderer);
            _facadeRenderer.sortingOrder = -1;
            _facadeRenderer.enabled = false;
            _vertices = new Vector3[quads * 4];
            _uvs = new Vector2[quads * 4];
            _colors = new Color32[quads * 4];
            _indices = new int[quads * 6];
            for (int i = 0; i < quads; i++)
            {
                int vertex = i * 4;
                int index = i * 6;
                _indices[index] = vertex;
                _indices[index + 1] = vertex + 1;
                _indices[index + 2] = vertex + 2;
                _indices[index + 3] = vertex;
                _indices[index + 4] = vertex + 2;
                _indices[index + 5] = vertex + 3;
            }

            var lamp = new GameObject("Nearest fire light");
            lamp.transform.SetParent(_root.transform, false);
            _light = lamp.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.color = new Color(1f, .38f, .10f);
            _light.shadows = LightShadows.None;
            _light.enabled = false;
        }

        internal void BeginFrame()
        {
            Flames.Count = Plumes.Count = Sparks.Count = 0;
            _quadCount = 0;
        }

        internal void AddFacade(Vector3 center, Vector3 halfWidth, float halfHeight, Color color, bool window)
        {
            int i = _quadCount++ * 4;
            Vector3 up = Vector3.up * halfHeight;
            _vertices[i] = center - halfWidth - up;
            _vertices[i + 1] = center + halfWidth - up;
            _vertices[i + 2] = center + halfWidth + up;
            _vertices[i + 3] = center - halfWidth + up;
            float left = window ? 2f : 0f;
            _uvs[i] = new Vector2(left, 0f);
            _uvs[i + 1] = new Vector2(left + 1f, 0f);
            _uvs[i + 2] = new Vector2(left + 1f, 1f);
            _uvs[i + 3] = new Vector2(left, 1f);
            _colors[i] = _colors[i + 1] = _colors[i + 2] = _colors[i + 3] = color;
        }

        internal void EndFrame(Vector3 lightPosition, float range, float intensity)
        {
            Flames.Flush();
            Plumes.Flush();
            Sparks.Flush();
            _light.enabled = intensity > .015f;
            if (_light.enabled)
            {
                _light.transform.position = lightPosition;
                _light.range = range;
                _light.intensity = intensity;
            }

            _facadeRenderer.enabled = _quadCount > 0;
            if (_quadCount == 0) return;
            int vertices = _quadCount * 4;
            // Old triangles can reference removed vertices, even across hidden frames.
            if (vertices < _facade.vertexCount) _facade.Clear();
            _facade.SetVertices(_vertices, 0, vertices);
            _facade.SetUVs(0, _uvs, 0, vertices);
            _facade.SetColors(_colors, 0, vertices);
            _facade.SetTriangles(_indices, 0, _quadCount * 6, 0);
        }

        private static Material CreateMaterial(Shader shader, Texture2D texture, BlendMode blend, int queue)
        {
            var material = new Material(shader) { mainTexture = texture, renderQueue = queue };
            material.SetFloat(DestinationBlend, (float)blend);
            return material;
        }

        private static void DisableShadows(Renderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        public void Dispose()
        {
            if (!IsReady) return;
            Object.Destroy(_root);
            Object.Destroy(_facade);
            Object.Destroy(_fireMaterial);
            Object.Destroy(_smokeMaterial);
            Object.Destroy(_sparkMaterial);
        }

        internal sealed class ParticleBatch
        {
            private readonly ParticleSystem _system;
            private readonly ParticleSystemRenderer _renderer;
            private readonly ParticleSystem.Particle[] _particles;

            internal int Count;

            internal ParticleBatch(Transform parent, string name, Material material, int capacity, int tiles = 1, bool sort = false)
            {
                var go = new GameObject(name);
                go.SetActive(false);
                go.transform.SetParent(parent, false);
                _system = go.AddComponent<ParticleSystem>();
                _system.useAutoRandomSeed = false;
                _system.randomSeed = 1;
                var main = _system.main;
                main.playOnAwake = false;
                main.maxParticles = capacity;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.simulationSpeed = 0f;
                var emission = _system.emission;
                emission.enabled = false;
                var shape = _system.shape;
                shape.enabled = false;
                if (tiles > 1)
                {
                    var animation = _system.textureSheetAnimation;
                    animation.enabled = true;
                    animation.numTilesX = animation.numTilesY = tiles;
                    animation.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, .999f));
                }

                _renderer = go.GetComponent<ParticleSystemRenderer>();
                _renderer.sharedMaterial = material;
                _renderer.renderMode = ParticleSystemRenderMode.Billboard;
                _renderer.sortMode = sort ? ParticleSystemSortMode.Distance : ParticleSystemSortMode.None;
                DisableShadows(_renderer);
                _renderer.enabled = false;
                _particles = new ParticleSystem.Particle[capacity];
                go.SetActive(true);
                _system.Play(false);
            }

            // The caller supplies position and lifetime phase from the incident clock.
            internal void Add(Vector3 position, float size, Color color, float angle, float age = 0f)
            {
                ref var particle = ref _particles[Count++];
                particle.position = position;
                particle.startSize = size;
                particle.startColor = color;
                particle.rotation = angle;
                particle.startLifetime = 1f;
                particle.remainingLifetime = 1f - Mathf.Min(age, .999f);
                particle.randomSeed = (uint)Count;
            }

            internal void Flush()
            {
                if (Count == 0 && !_renderer.enabled) return;
                _system.SetParticles(_particles, Count);
                _renderer.enabled = Count > 0;
            }
        }
    }
}
