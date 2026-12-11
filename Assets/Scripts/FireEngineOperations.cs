using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using XCity.V2;
using EntityId = XCity.V2.EntityId;
using Object = UnityEngine.Object;

namespace XCity
{
    internal sealed class FireEngineOperations : IDisposable
    {
        private const int MaxScenes = 12;
        private const int JetCount = 28, MistCount = 10;
        private const float DeploySeconds = 2f, PackSeconds = 1.5f, Gravity = 9.81f;
        private static readonly Color32 Steel = new Color32(167, 181, 188, 255);
        private static readonly Color32 Dark = new Color32(46, 54, 62, 255);
        private static readonly Color32 Red = new Color32(173, 34, 30, 255);
        private static readonly Color32 Coat = new Color32(67, 57, 41, 255);
        private static readonly Color32 Reflective = new Color32(236, 219, 93, 255);
        private static readonly Color32 Helmet = new Color32(251, 193, 56, 255);
        private static readonly Color32 Hose = new Color32(172, 109, 43, 255);
        private static readonly Color32 BeaconRed = new Color32(255, 39, 24, 0);
        private static readonly Color32 BeaconBlue = new Color32(52, 122, 255, 0);
        private static Texture2D s_waterTexture;

        private struct Scene
        {
            public EmergencyDispatchV2.Response Response;
            public Vector3 Origin, Forward;
            public float DistanceSq;
        }

        private struct Facade
        {
            public Vector3 Center, Normal, Along;
            public float HalfSpan;

            public Vector3 At(Vector3 observer, float height, float lateral = 0f)
            {
                float limit = Mathf.Max(0f, HalfSpan - .25f);
                float offset = Mathf.Clamp(Vector3.Dot(observer - Center, Along) + lateral, -limit, limit);
                return Center + Along * offset + Vector3.up * height;
            }
        }

        private readonly BuildingManagerV2 _buildings;
        private readonly CityIncidentsV2 _incidents;
        private readonly CityEmergencySystem _fires;
        private readonly Vector3 _truckScale;
        private readonly Scene[] _scenes = new Scene[MaxScenes];
        private readonly MeshBuilder _builder = new MeshBuilder();
        private readonly GameObject _root;
        private readonly Mesh _mesh;
        private readonly Material _waterMaterial;
        private readonly ParticleSystem _jet, _mist;
        private readonly ParticleSystem.Particle[] _jetParticles = new ParticleSystem.Particle[MaxScenes * JetCount];
        private readonly ParticleSystem.Particle[] _mistParticles = new ParticleSystem.Particle[MaxScenes * MistCount];
        private int _sceneCount, _jetUsed, _mistUsed;
        private float _time;

        internal FireEngineOperations(BuildingManagerV2 buildings, CityIncidentsV2 incidents,
            CityEmergencySystem fires, Material material, Transform parent)
        {
            _buildings = buildings;
            _incidents = incidents;
            _fires = fires;
            _truckScale = VehicleMeshFactory.PreviewDriverCabinTemplate(DriverCabinKind.FireEngine).RealScale;
            _root = new GameObject("Fire engine operations");
            _root.transform.SetParent(parent, false);
            _mesh = new Mesh { name = "Fire engine equipment and crews" };
            _mesh.MarkDynamic();
            _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = _root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            // Reserve the largest scene batch up front. Each equipment piece takes at most six quads.
            for (int i = 0; i < MaxScenes * 120; i++)
                _builder.AddBox(Vector3.zero, Vector3.one, Steel, Steel, bottom: true);
            _builder.Clear();

            // The built-in canvas material already supports a vertex tint and alpha texture.
            _waterMaterial = new Material(Graphic.defaultGraphicMaterial) { mainTexture = WaterTexture() };
            _jet = CreateParticles("Water jets", _jetParticles.Length, ParticleSystemRenderMode.Stretch);
            _mist = CreateParticles("Water mist", _mistParticles.Length, ParticleSystemRenderMode.Billboard);
        }

        private static Texture2D WaterTexture()
        {
            if (s_waterTexture != null) return s_waterTexture;
            const int size = 32;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = 2f * (x + .5f) / size - 1f;
                float v = 2f * (y + .5f) / size - 1f;
                float falloff = Mathf.Clamp01(1f - u * u - v * v);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * falloff * falloff));
            }

            s_waterTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Fire engine water",
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            s_waterTexture.SetPixels32(pixels);
            s_waterTexture.Apply(false, true);
            return s_waterTexture;
        }

        private ParticleSystem CreateParticles(string name, int capacity, ParticleSystemRenderMode mode)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(_root.transform, false);
            var system = go.AddComponent<ParticleSystem>();
            system.useAutoRandomSeed = false;
            system.randomSeed = 1u;
            var main = system.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = capacity;
            var emission = system.emission;
            emission.enabled = false;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _waterMaterial;
            renderer.renderMode = mode;
            renderer.lengthScale = 1.9f;
            renderer.velocityScale = .025f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.SetActive(true);
            // Draw supplies both positions and velocities from the same ballistic solution as the impact.
            system.Play(false);
            system.Pause(false);
            return system;
        }

        internal void Update(float dt) => _time += Mathf.Max(0f, dt);

        internal void Draw(Camera camera, Vector3 focus, VehicleSimulationV2 fleet, EmergencyDispatchV2 dispatch,
            float detailDistance)
        {
            _sceneCount = _jetUsed = _mistUsed = 0;
            _builder.Clear();
            float range = Mathf.Clamp(detailDistance, 120f, 1200f);
            Vector3 eye = camera != null ? camera.transform.position : focus;
            var responses = dispatch.Responses;
            for (int i = 0; i < responses.Count; i++)
            {
                var response = responses[i];
                if (!response.OnScene || response.Service != EmergencyServiceV2.Fire ||
                    !fleet.TryGetVehicle(response.Vehicle, out var vehicle) || !vehicle.Active || !vehicle.Parked ||
                    vehicle.ConcealedInParking ||
                    !fleet.SampleVehiclePose(response.Vehicle, out var position, out var forward, out _))
                    continue;
                var origin = RoadRibbonRenderer.Vector(position);
                float distanceSq = (origin - focus).sqrMagnitude;
                if (distanceSq > range * range || (origin - eye).sqrMagnitude > 1200f * 1200f) continue;
                AddScene(response, origin, RoadRibbonRenderer.Vector(forward), distanceSq);
            }

            for (int i = 0; i < _sceneCount; i++)
            {
                ref var scene = ref _scenes[i];
                if (_buildings.TryGet(scene.Response.Incident, out var building) && !building.Collapsed)
                    DrawScene(in scene, in building, dispatch);
            }
            Array.Clear(_scenes, 0, _sceneCount);

            bool visible = _builder.VertexCount > 0;
            if (visible || _mesh.vertexCount > 0) _builder.ApplyTo(_mesh);
            _jet.SetParticles(_jetParticles, _jetUsed);
            _mist.SetParticles(_mistParticles, _mistUsed);
        }

        private void AddScene(EmergencyDispatchV2.Response response, Vector3 origin, Vector3 forward, float distanceSq)
        {
            int index = _sceneCount;
            while (index > 0 && _scenes[index - 1].DistanceSq > distanceSq) index--;
            if (index == MaxScenes) return;
            _sceneCount = Mathf.Min(_sceneCount + 1, MaxScenes);
            for (int j = _sceneCount - 1; j > index; j--) _scenes[j] = _scenes[j - 1];
            _scenes[index].Response = response;
            _scenes[index].Origin = origin;
            _scenes[index].Forward = forward;
            _scenes[index].DistanceSq = distanceSq;
        }

        private void DrawScene(in Scene scene, in BuildingEntity building, EmergencyDispatchV2 dispatch)
        {
            var response = scene.Response;
            var truck = Quaternion.LookRotation(scene.Forward);
            var origin = scene.Origin;
            float elapsed = EmergencyDispatchV2.ServiceSeconds(EmergencyServiceV2.Fire) - response.Timer;
            float remaining = response.Timer;
            if (response.ManagedIncident)
            {
                bool fast = dispatch.Responders(EmergencyServiceV2.Fire, response.Incident, true) >= 2 ||
                    _incidents.AirOnScene(EmergencyServiceV2.Fire, response.Incident);
                remaining = building.FireWorkRemaining / (fast ? 2f : 1f);
            }

            bool burning = building.FireRemaining > 0f ||
                (!response.ManagedIncident && _fires.HasActiveFire &&
                    (_fires.FireWorldPos - RoadRibbonRenderer.Vector(building.Position)).sqrMagnitude < .01f);
            float settle = Ease(elapsed / DeploySeconds);
            float support = Mathf.Min(settle, Ease(remaining / .65f));
            DrawOutriggers(origin, truck, support);
            DrawBeacons(origin, truck, response.Vehicle);

            bool aerial = building.Height > 12f;
            Vector3 frontage = !aerial && building.Access.IsValid
                ? RoadRibbonRenderer.Vector(building.Access.RoadPoint) : origin;
            var facade = GetFacade(in building, frontage);
            var faceBase = facade.At(frontage, 0f);
            float side = Vector3.Dot(truck * Vector3.right, faceBase - origin) < 0f ? -1f : 1f;
            Vector3 outlet = origin + truck * Vector3.Scale(_truckScale, new Vector3(side * .48f, .38f, -.52f));
            Vector3 pump = Ground(outlet + truck * (Vector3.right * side * (1.8f + support)));
            float crewProgress = Mathf.Min(Ease((elapsed - .25f) / 1.1f), Ease(remaining / 1.1f));
            DrawFirefighter(Ground(Vector3.Lerp(origin, pump, crewProgress)), outlet - pump);

            float phase = Hash01(response.Vehicle, 0) * 6.283185f;
            float sway = Mathf.Sin(_time * 4.2f + phase) * (aerial ? .42f : .26f);
            float height = Mathf.Clamp(building.Height * (aerial ? .72f : .66f), .6f, 37f);
            Vector3 hit = facade.At(frontage, height + Mathf.Sin(_time * 3.1f + phase) * .18f, sway);
            Vector3 nozzle;
            float sprayStart;
            if (aerial)
            {
                Vector3 pivot = origin + truck * Vector3.Scale(_truckScale, new Vector3(0f, 1.03f, -.84f));
                Vector3 station = facade.At(origin, height - .7f) + facade.Normal * 3.6f;
                nozzle = DrawLadder(pivot, truck, station, elapsed, remaining);
                Vector3 spotter = Ground(pump - truck * Vector3.forward * 1.45f);
                DrawFirefighter(Ground(Vector3.Lerp(origin, spotter, crewProgress)), hit - spotter);
                sprayStart = 1.65f;
            }
            else
            {
                Vector3 nozzlePosition = Ground(faceBase + facade.Normal * 3.1f + facade.Along * .48f);
                Vector3 firefighter = Ground(Vector3.Lerp(pump, nozzlePosition, crewProgress));
                Vector3 direction = Vector3.ProjectOnPlane(hit - firefighter, Vector3.up).normalized;
                nozzle = firefighter + Vector3.up * 1.22f + direction * .52f;
                DrawFirefighter(firefighter, direction);
                Vector3 bend = Ground(Vector3.Lerp(pump, firefighter, .53f) + facade.Along * .65f) + Vector3.up * .07f;
                Beam(outlet, pump + Vector3.up * .07f, .12f, .12f, Hose, truck * Vector3.up);
                Beam(pump + Vector3.up * .07f, bend, .12f, .12f, Hose, Vector3.up);
                Vector3 heel = firefighter + Vector3.up * .08f;
                Beam(bend, heel, .11f, .11f, Hose, Vector3.up);
                Beam(heel, nozzle, .11f, .11f, Hose, Vector3.up);
                sprayStart = 1.45f;
            }

            Vector3 displacement = hit - nozzle;
            float flight = Mathf.Clamp(Vector3.ProjectOnPlane(displacement, Vector3.up).magnitude / (aerial ? 20f : 15f), .30f, 1.7f);
            Vector3 velocity = displacement / flight + Vector3.up * (.5f * Gravity * flight);
            Vector3 mouth = nozzle + velocity.normalized * .35f;
            Beam(nozzle, mouth, aerial ? .26f : .14f, aerial ? .24f : .14f, Dark, Vector3.up);

            // The source is outside the selected footprint plane, so the trajectory first reaches
            // that facade at its target. Aiming is disabled if a cramped site puts the nozzle inside.
            if (burning && remaining > PackSeconds && elapsed > sprayStart &&
                Vector3.Dot(mouth - hit, facade.Normal) > .05f)
            {
                velocity = (hit - mouth) / flight + Vector3.up * (.5f * Gravity * flight);
                float sprayAge = elapsed - sprayStart;
                DrawWater(mouth, velocity, flight, sprayAge, response.Vehicle, aerial);
                if (sprayAge >= flight) _fires.ApplyWater(response.Incident, hit, aerial ? 1f : .62f);
            }
        }

        private static Facade GetFacade(in BuildingEntity building, Vector3 observer)
        {
            var box = building.Footprint;
            Vector3 center = RoadRibbonRenderer.Vector(building.Position);
            center.x = box.Center.X;
            center.z = box.Center.Z;
            float width = Mathf.Max(.5f, box.HalfWidth);
            float depth = Mathf.Max(.5f, box.HalfDepth);
            Vector3 across = new Vector3(box.Cos, 0f, box.Sin);
            Vector3 along = new Vector3(-box.Sin, 0f, box.Cos);
            Vector3 offset = observer - center;
            float x = Vector3.Dot(offset, across);
            float z = Vector3.Dot(offset, along);
            bool end = Mathf.Abs(z) - depth >= Mathf.Abs(x) - width;
            Vector3 normal = end ? along * Mathf.Sign(z) : across * Mathf.Sign(x);
            return new Facade
            {
                Center = center + normal * (end ? depth : width),
                Normal = normal,
                Along = end ? across : along,
                HalfSpan = end ? width : depth
            };
        }

        private void DrawOutriggers(Vector3 origin, Quaternion rotation, float deployed)
        {
            for (int axle = -1; axle <= 1; axle += 2)
            for (int side = -1; side <= 1; side += 2)
            {
                var inner = origin + rotation * Vector3.Scale(_truckScale, new Vector3(side * .36f, .31f, axle * .61f));
                var slide = rotation * Vector3.right * side;
                Vector3 knee = inner + slide * Mathf.Lerp(.27f, 1.8f, Ease(deployed * 1.7f));
                Vector3 pad = Ground(knee) + Vector3.up * .09f;
                pad.y = Mathf.Min(knee.y - .10f, pad.y);
                Vector3 foot = Vector3.Lerp(knee - Vector3.up * .15f, pad, Ease((deployed - .42f) / .58f));
                Beam(inner, inner + slide * .53f, .24f, .23f, Red, rotation * Vector3.up);
                Beam(inner, knee, .15f, .16f, Steel, rotation * Vector3.up);
                Beam(knee + Vector3.up * .11f, foot, .18f, .18f, Steel, rotation * Vector3.forward);
                Box(foot, new Vector3(.43f, .14f, .39f), rotation, Dark);
            }
        }

        private void DrawBeacons(Vector3 origin, Quaternion rotation, EntityId vehicle)
        {
            bool alternate = Mathf.Repeat(Time.time * 3.2f + Hash01(vehicle, 1), 1f) >= .5f;
            for (int side = -1; side <= 1; side += 2)
            {
                var color = side < 0 ? BeaconRed : BeaconBlue;
                if (alternate != (side > 0)) color.a = 255;
                // The caps cover the stock red/white lamps while the engine is parked at the incident.
                Box(origin + rotation * Vector3.Scale(_truckScale, new Vector3(side * .22f, 1.005f, 1.16f)),
                    Vector3.Scale(_truckScale, new Vector3(.25f, .095f, .15f)), rotation, color);
                Box(origin + rotation * Vector3.Scale(_truckScale, new Vector3(side * .32f, .945f, -1.26f)),
                    Vector3.Scale(_truckScale, new Vector3(.15f, .095f, .13f)), rotation, color);
            }
        }

        private Vector3 DrawLadder(Vector3 pivot, Quaternion truck, Vector3 target, float elapsed, float remaining)
        {
            float swivel = Mathf.Min(Ease((elapsed - .44f) / 1.16f), Ease((remaining - .39f) / .70f));
            float elevation = Mathf.Min(Ease((elapsed - .35f) / 1.13f), Ease((remaining - .37f) / .73f));
            float extension = Mathf.Min(Ease((elapsed - .88f) / .94f), Ease((remaining - .77f) / .73f));
            Vector3 delta = target - pivot;
            Vector3 heading = Vector3.ProjectOnPlane(delta, Vector3.up);
            float yaw = Vector3.SignedAngle(truck * Vector3.forward, heading, Vector3.up) * swivel;
            Quaternion turntable = Quaternion.AngleAxis(yaw, Vector3.up) * truck;
            float pitch = Mathf.Clamp(Mathf.Atan2(delta.y, heading.magnitude) * Mathf.Rad2Deg, 10f, 79f);
            Quaternion ladder = turntable * Quaternion.AngleAxis(-pitch * elevation, Vector3.right);
            Vector3 forward = ladder * Vector3.forward;
            Box(pivot - Vector3.up * .10f, new Vector3(.92f, .24f, .82f), turntable, Dark);
            float baseLength = 1.72f * _truckScale.z;
            float extra = (Mathf.Clamp(delta.magnitude, baseLength, 29f) - baseLength) * extension;
            Vector3 start = pivot - forward * .37f;
            for (int stage = 0; stage < 3; stage++)
            {
                float slide = extra * stage / 3f;
                float length = baseLength + extra / 3f;
                float width = .74f - .13f * stage;
                Vector3 section = start + forward * slide + ladder * Vector3.up * (.09f + .07f * stage);
                DrawLadderSection(section, ladder, length, width);
            }

            Vector3 tip = start + forward * (baseLength + extra) + ladder * Vector3.up * .23f;
            Quaternion platform = Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, Vector3.up));
            Box(tip, new Vector3(.67f, .24f, .63f), platform, Red);
            return tip + Vector3.up * .22f;
        }

        private void DrawLadderSection(Vector3 start, Quaternion rotation, float length, float width)
        {
            Vector3 forward = rotation * Vector3.forward;
            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 edge = start + right * (side * width * .5f);
                Beam(edge, edge + forward * length, .09f, .12f, Steel, up);
                Beam(edge + up * .24f, edge + up * .24f + forward * length, .065f, .075f, Steel, up);
                for (int brace = 0; brace < 3; brace++)
                {
                    Vector3 a = edge + forward * (length * brace / 3f);
                    Vector3 b = edge + forward * (length * (brace + 1) / 3f);
                    Beam(a, b + up * .24f, .045f, .06f, Steel, right);
                }
            }
            int rungs = Mathf.Clamp(Mathf.CeilToInt(length / .65f), 5, 12);
            for (int rung = 0; rung <= rungs; rung++)
                Box(start + forward * (length * rung / rungs), new Vector3(width, .062f, .12f), rotation, Steel);
        }

        private void DrawFirefighter(Vector3 feet, Vector3 direction)
        {
            direction.y = 0f;
            Quaternion rotation = direction.sqrMagnitude > .001f ? Quaternion.LookRotation(direction) : Quaternion.identity;
            Box(feet + Vector3.up * 1.12f, new Vector3(.46f, .58f, .30f), rotation, Coat);
            Box(feet + Vector3.up * 1.03f, new Vector3(.47f, .085f, .31f), rotation, Reflective);
            Box(feet + Vector3.up * 1.59f, new Vector3(.32f, .25f, .32f), rotation, Helmet);
            Box(feet + Vector3.up * 1.53f, new Vector3(.39f, .075f, .38f), rotation, Helmet);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 leg = feet + rotation * new Vector3(side * .13f, .44f, side * .07f);
                Box(leg, new Vector3(.17f, .88f, .22f), rotation, Coat);
                Box(leg - Vector3.up * .27f, new Vector3(.18f, .075f, .23f), rotation, Reflective);
                Beam(feet + rotation * new Vector3(side * .24f, 1.39f, 0f),
                    feet + rotation * new Vector3(side * .14f, 1.17f, .42f), .14f, .16f, Coat, Vector3.up);
            }
        }

        private void DrawWater(Vector3 source, Vector3 velocity, float flight, float sprayAge, EntityId id, bool aerial)
        {
            Vector3 side = Vector3.Cross(Vector3.up, velocity).normalized;
            float phase = Hash01(id, 2);
            float stream = aerial ? 1f : .68f;
            for (int i = 0; i < JetCount; i++)
            {
                float fraction = Mathf.Repeat(sprayAge / flight + i / (float)JetCount, 1f);
                float age = fraction * flight;
                if (age > sprayAge) continue;
                float spread = fraction * fraction * (Hash01(id, i + 8) - .5f);
                Vector3 point = BallisticPoint(source, velocity, age) + side * (spread * .46f);
                Vector3 tangent = velocity - Vector3.up * (Gravity * age);
                WriteParticle(_jetParticles, _jetUsed++, point, tangent, (.14f + fraction * .12f) * stream,
                    (byte)Mathf.Lerp(227f, 109f, fraction));
            }

            for (int i = 0; i < MistCount; i++)
            {
                float fraction = .64f + .36f * Mathf.Repeat(sprayAge / flight * 1.27f + i / (float)MistCount + phase, 1f);
                float age = fraction * flight;
                if (age > sprayAge) continue;
                float spread = (fraction - .56f) * 2.4f * stream;
                Vector3 drift = side * (Hash01(id, i + 48) - .5f) + Vector3.up * (Hash01(id, i + 64) - .5f);
                Vector3 point = BallisticPoint(source, velocity, age) + drift * spread;
                WriteParticle(_mistParticles, _mistUsed++, point, Vector3.zero, (.26f + spread) * .68f,
                    (byte)Mathf.Lerp(84f, 28f, (fraction - .64f) / .36f));
            }
        }

        private static Vector3 BallisticPoint(Vector3 source, Vector3 velocity, float age) =>
            source + velocity * age - Vector3.up * (.5f * Gravity * age * age);

        private static void WriteParticle(ParticleSystem.Particle[] particles, int index,
            Vector3 point, Vector3 velocity, float size, byte opacity)
        {
            ref var particle = ref particles[index];
            particle.position = point;
            particle.velocity = velocity;
            particle.startSize = size;
            particle.startColor = new Color32(197, 232, 250, opacity);
            particle.startLifetime = particle.remainingLifetime = 1f;
            particle.randomSeed = (uint)index + 1u;
        }

        private Vector3 Ground(Vector3 point)
        {
            point.y = _buildings.Terrain.SampleHeight(point.x, point.z);
            return point;
        }

        private void Beam(Vector3 start, Vector3 end, float width, float height, Color32 color, Vector3 up)
        {
            Vector3 delta = end - start;
            if (delta.sqrMagnitude < .0001f) return;
            if (Vector3.Cross(delta, up).sqrMagnitude < .0001f)
                up = Mathf.Abs(delta.normalized.z) < .9f ? Vector3.forward : Vector3.right;
            Box((start + end) * .5f, new Vector3(width, height, delta.magnitude), Quaternion.LookRotation(delta, up), color);
        }

        private void Box(Vector3 center, Vector3 size, Quaternion rotation, Color32 color)
        {
            Vector3 x = rotation * Vector3.right * (size.x * .5f);
            Vector3 y = rotation * Vector3.up * (size.y * .5f);
            Vector3 z = rotation * Vector3.forward * (size.z * .5f);
            Face(center + x, y, z, x, color);
            Face(center - x, y, z, -x, color);
            Face(center + y, z, x, y, color);
            Face(center - y, z, x, -y, color);
            Face(center + z, x, y, z, color);
            Face(center - z, x, y, -z, color);
        }

        private void Face(Vector3 center, Vector3 u, Vector3 v, Vector3 normal, Color32 color) =>
            _builder.AddQuad(center - u - v, center + u - v, center + u + v, center - u + v, normal, color);

        private static float Ease(float t) => Mathf.SmoothStep(0f, 1f, t);

        private static float Hash01(EntityId id, int channel)
        {
            uint h = unchecked((uint)id.GetHashCode() * 747796405u + (uint)channel * 2891336453u);
            h = unchecked((h ^ (h >> 16)) * 2246822519u);
            return ((h ^ (h >> 13)) & 0xffff) / 65536f;
        }

        public void Dispose()
        {
            Object.Destroy(_root);
            Object.Destroy(_mesh);
            Object.Destroy(_waterMaterial);
        }
    }
}
