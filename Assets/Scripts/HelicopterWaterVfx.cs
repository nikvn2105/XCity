using System;
using UnityEngine;
using UnityEngine.Rendering;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    internal sealed class HelicopterWaterVfx : IDisposable
    {
        internal const float DetailDistanceSquared = 240f * 240f;
        private const int MaxDrops = 112;
        private const float Gravity = 9.81f;
        private static Texture2D _mistTexture;

        private struct Drop
        {
            public Vector3 Position, Velocity;
            public float Age, Size;
            public bool Released;
        }

        private readonly Drop[] _drops = new Drop[MaxDrops];
        private readonly ParticleSystem.Particle[] _visibleDrops = new ParticleSystem.Particle[MaxDrops];
        private readonly ParticleSystem _streaks, _spray, _ripples;
        private readonly ParticleSystemRenderer _sprayRenderer, _rippleRenderer;
        private readonly Material _streakMaterial, _sprayMaterial;
        private readonly Mesh _rippleMesh;
        private readonly GameObject _root;
        private readonly ContinuousHeightmap _terrain;
        private Obb2D _roof;
        private Vector3 _sprayCenter, _rippleCenter;
        private float _roofY, _missionSeconds, _dropBudget, _dripBudget, _washBudget;
        private int _dropCount;
        private uint _missionSeed, _dropSample, _ambientSample;

        internal HelicopterWaterVfx(ContinuousHeightmap terrain, Transform parent)
        {
            _terrain = terrain;
            Shader shader = Resources.Load<Shader>("XCityRainStreak");
            if (shader == null) return;

            _root = new GameObject("Fire helicopter water");
            _root.transform.SetParent(parent, false);
            _streakMaterial = new Material(shader);
            _streaks = CreateSystem("Water curtain and drips", MaxDrops, ParticleSystemRenderMode.Stretch, out var streakRenderer);
            streakRenderer.sharedMaterial = _streakMaterial;
            streakRenderer.lengthScale = 2.1f;
            streakRenderer.velocityScale = .045f;

            _spray = CreateSystem("Spray and rotor wash", 44, ParticleSystemRenderMode.Billboard, out _sprayRenderer);
            Material particleMaterial = _sprayRenderer.sharedMaterial;
            if (particleMaterial == null || !particleMaterial.HasProperty("_MainTex"))
                particleMaterial = Resources.GetBuiltinResource<Material>("Default-ParticleSystem.mat");
            if (particleMaterial != null && particleMaterial.HasProperty("_MainTex"))
            {
                _sprayMaterial = new Material(particleMaterial) { mainTexture = GetMistTexture() };
                _sprayRenderer.sharedMaterial = _sprayMaterial;
            }
            else
            {
                _sprayRenderer.sharedMaterial = _streakMaterial;
            }
            var fade = _spray.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .12f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            var grow = _spray.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .35f, 1f, 1f));

            _ripples = CreateSystem("Bucket ripples", 3, ParticleSystemRenderMode.Mesh, out _rippleRenderer);
            _rippleMesh = BuildRipple();
            _rippleRenderer.mesh = _rippleMesh;
            _rippleRenderer.alignment = ParticleSystemRenderSpace.World;
            _rippleRenderer.sharedMaterial = _streakMaterial;
            var rippleFade = _ripples.colorOverLifetime;
            rippleFade.enabled = true;
            rippleFade.color = gradient;
            var expand = _ripples.sizeOverLifetime;
            expand.enabled = true;
            expand.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .16f, 1f, 1f));
        }

        private ParticleSystem CreateSystem(string name, int capacity, ParticleSystemRenderMode mode,
            out ParticleSystemRenderer renderer)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(_root.transform, false);
            var system = go.AddComponent<ParticleSystem>();
            system.useAutoRandomSeed = false;
            system.randomSeed = 1;
            var main = system.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = capacity;
            main.startSpeed = 0f;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = mode;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.SetActive(true);
            system.Pause(false);
            return system;
        }

        private static Texture2D GetMistTexture()
        {
            if (_mistTexture != null) return _mistTexture;
            const int size = 32;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) * 2f / size - 1f, v = (y + .5f) * 2f / size - 1f;
                    float opacity = Mathf.Clamp01(1f - u * u - v * v);
                    float noise = .83f + .17f * Mathf.Sin(u * 13f + v * 7f) * Mathf.Cos(v * 11f - u * 6f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * opacity * opacity * noise));
                }
            _mistTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Fire helicopter mist",
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            _mistTexture.SetPixels32(pixels);
            _mistTexture.Apply(false, true);
            return _mistTexture;
        }

        private static Mesh BuildRipple()
        {
            // The streak shader fades UV edges. Map that falloff across the ring's width.
            var builder = new MeshBuilder();
            const int sides = 32;
            var uv = new Vector2[sides * 4];
            for (int i = 0; i < sides; i++)
            {
                float a = i * (2f * Mathf.PI / sides), b = (i + 1) * (2f * Mathf.PI / sides);
                Vector3 p = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * .5f;
                Vector3 q = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b)) * .5f;
                builder.AddQuad(p * .89f, q * .89f, q, p, Vector3.up, Color.white);
                uv[i * 4] = uv[i * 4 + 1] = new Vector2(.5f, 0f);
                uv[i * 4 + 2] = uv[i * 4 + 3] = new Vector2(.5f, 1f);
            }
            var mesh = new Mesh { name = "Fire helicopter ripple" };
            builder.ApplyTo(mesh);
            mesh.uv = uv;
            return mesh;
        }

        internal void BeginMission(EntityId site)
        {
            _missionSeed = unchecked((uint)site.GetHashCode());
            _dropSample = _ambientSample = 0;
            _dropCount = 0;
            _missionSeconds = _dropBudget = _dripBudget = _washBudget = 0f;
            if (_spray != null) _spray.Clear(false);
            if (_ripples != null) _ripples.Clear(false);
        }

        internal void Release(Vector3 outlet, Vector3 helicopterVelocity, Vector3 forward, in Obb2D roof,
            float roofY, float dt)
        {
            _roof = roof;
            _roofY = roofY;
            Vector3 lateral = Vector3.Cross(Vector3.up, forward);
            _dropBudget += 155f * dt;
            int count = Mathf.FloorToInt(_dropBudget);
            _dropBudget -= count;
            count = Mathf.Min(count, MaxDrops - _dropCount);
            for (int i = 0; i < count; i++)
            {
                float across = Sample(ref _dropSample) * 2f - 1f;
                float length = Sample(ref _dropSample) * 2f - 1f;
                _drops[_dropCount++] = new Drop
                {
                    Position = outlet + lateral * (across * .59f) + forward * (length * .38f) -
                        helicopterVelocity * (dt * i / count),
                    Velocity = helicopterVelocity * .74f + lateral * (across * (1.0f + Sample(ref _dropSample) * 1.7f)) +
                        forward * (length * .95f) - Vector3.up * (2.4f + Sample(ref _dropSample) * 4.3f),
                    Size = .16f + Sample(ref _dropSample) * .21f,
                    Released = true
                };
            }
        }

        internal void Drip(Vector3 outlet, Vector3 helicopterVelocity, float dt)
        {
            _dripBudget += 15f * dt;
            int count = Mathf.FloorToInt(_dripBudget);
            _dripBudget -= count;
            count = Mathf.Min(count, MaxDrops - _dropCount);
            for (int i = 0; i < count; i++)
            {
                _drops[_dropCount++] = new Drop
                {
                    Position = outlet + new Vector3(Ambient() - .5f, 0f, Ambient() - .5f) * .75f,
                    Velocity = helicopterVelocity * .65f - Vector3.up * (1f + Ambient()),
                    Size = .07f + Ambient() * .06f
                };
            }
        }

        internal bool AdvanceDrops(float dt, out Vector3 averageHit)
        {
            _missionSeconds += dt;
            averageHit = default;
            int hits = 0, remaining = 0;
            for (int i = 0; i < _dropCount; i++)
            {
                Drop drop = _drops[i];
                Vector3 next = drop.Position + drop.Velocity * dt - Vector3.up * (.5f * Gravity * dt * dt);
                if (drop.Released && drop.Position.y >= _roofY && next.y <= _roofY)
                {
                    float fallTime = (drop.Velocity.y +
                        Mathf.Sqrt(drop.Velocity.y * drop.Velocity.y + 2f * Gravity * (drop.Position.y - _roofY))) / Gravity;
                    Vector3 hit = drop.Position + drop.Velocity * fallTime;
                    if (_roof.ContainsPoint(new Vec2(hit.x, hit.z)))
                    {
                        averageHit += new Vector3(hit.x, _roofY, hit.z);
                        hits++;
                        continue;
                    }
                }
                drop.Age += dt;
                if (drop.Age > (drop.Released ? 1.55f : .85f) ||
                    next.y < _terrain.SampleHeight(next.x, next.z)) continue;
                drop.Position = next;
                drop.Velocity.y -= Gravity * dt;
                _drops[remaining++] = drop;
            }
            _dropCount = remaining;
            if (hits == 0) return false;
            averageHit /= hits;
            return true;
        }

        internal void Splash(Vector3 center, bool cistern)
        {
            if (_spray == null) return;
            _rippleCenter = _sprayCenter = center;
            for (int i = 0; i < 18; i++)
            {
                Vector3 direction = Direction();
                Emit(_spray, center + Vector3.up * .12f, direction * (.5f + Ambient() * 3f) +
                    Vector3.up * (1.6f + Ambient() * 3.4f), .32f + Ambient() * .41f, .35f + Ambient() * .52f,
                    new Color32(218, 240, 249, 160));
            }
            Emit(_ripples, center + Vector3.up * .055f, Vector3.zero, 1.05f, cistern ? 2.65f : 7.5f,
                new Color32(197, 231, 246, 175));
            Emit(_ripples, center + Vector3.up * .065f, Vector3.zero, .83f, cistern ? 1.9f : 4.8f,
                new Color32(228, 245, 251, 145));
        }

        internal void RotorWash(Vector3 center, bool smoke, float dt)
        {
            if (_spray == null) return;
            _sprayCenter = center;
            _washBudget += 18f * dt;
            int count = Mathf.FloorToInt(_washBudget);
            _washBudget -= count;
            count = Mathf.Min(count, 10);
            Color32 color = smoke ? new Color32(114, 112, 110, 122) : new Color32(208, 229, 236, 102);
            for (int i = 0; i < count; i++)
            {
                Vector3 radial = Direction();
                Emit(_spray, center + radial * (1f + Ambient() * 2f), radial * (4.5f + Ambient() * 4f) +
                    Vector3.up * .6f, .55f + Ambient() * .45f, 1.4f + Ambient() * 1.4f, color);
            }
        }

        private void Emit(ParticleSystem system, Vector3 position, Vector3 velocity, float life, float size, Color32 color)
        {
            var particle = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startLifetime = life,
                startSize = size,
                startColor = color,
                randomSeed = ++_ambientSample
            };
            system.Emit(particle, 1);
        }

        private Vector3 Direction()
        {
            float angle = Ambient() * 2f * Mathf.PI;
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        }

        private float Ambient() => Sample(ref _ambientSample);

        private float Sample(ref uint index)
        {
            uint frame = (uint)Mathf.FloorToInt(_missionSeconds * 30f);
            uint bits = unchecked((_missionSeed ^ frame * 0x85EBCA6Bu) + ++index * 0x9E3779B9u);
            bits = unchecked((bits ^ (bits >> 16)) * 0x7FEB352Du);
            bits = unchecked((bits ^ (bits >> 15)) * 0x846CA68Bu);
            return ((bits ^ (bits >> 16)) & 0xffffu) * (1f / 65535f);
        }

        internal void Update(float dt, Vector3 view, bool visible)
        {
            if (_streaks == null) return;
            _sprayRenderer.enabled = visible && (_sprayCenter - view).sqrMagnitude <= DetailDistanceSquared;
            _rippleRenderer.enabled = visible && (_rippleCenter - view).sqrMagnitude <= DetailDistanceSquared;
            if (dt > 0f)
            {
                if (_spray.particleCount > 0) _spray.Simulate(dt, false, false, false);
                if (_ripples.particleCount > 0) _ripples.Simulate(dt, false, false, false);
            }
            int count = 0;
            if (visible)
            {
                for (int i = 0; i < _dropCount; i++)
                {
                    Drop drop = _drops[i];
                    if ((drop.Position - view).sqrMagnitude > DetailDistanceSquared) continue;
                    float age = Mathf.Clamp01(drop.Age / .85f);
                    _visibleDrops[count++] = new ParticleSystem.Particle
                    {
                        position = drop.Position,
                        velocity = drop.Velocity,
                        startColor = new Color32(180, 223, 246, (byte)Mathf.Lerp(220f, 75f, age)),
                        startSize = drop.Size * Mathf.Lerp(1f, .65f, age),
                        startLifetime = 1f,
                        remainingLifetime = 1f,
                        randomSeed = (uint)(i + 1)
                    };
                }
            }
            if (count > 0 || _streaks.particleCount > 0) _streaks.SetParticles(_visibleDrops, count);
        }

        public void Dispose()
        {
            if (_root != null) UnityEngine.Object.Destroy(_root);
            if (_streakMaterial != null) UnityEngine.Object.Destroy(_streakMaterial);
            if (_sprayMaterial != null) UnityEngine.Object.Destroy(_sprayMaterial);
            if (_rippleMesh != null) UnityEngine.Object.Destroy(_rippleMesh);
        }
    }
}
