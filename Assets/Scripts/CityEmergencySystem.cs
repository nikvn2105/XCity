using System;
using System.Collections.Generic;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    internal sealed class CityEmergencySystem : IDisposable
    {
        private const float BaseFireDuration = 24f;

        private static readonly Color32 FlameOrange = new Color32(255, 118, 28, 3);
        private static readonly Color32 FlameGold = new Color32(255, 206, 48, 3);
        private static readonly Color32 SootSmoke = new Color32(54, 58, 66, 255);
        private static readonly Color32 WaterSpray = new Color32(156, 224, 255, 255);

        private readonly MeshBuilder _builder = new MeshBuilder();
        private readonly BuildingManagerV2 _buildings;
        private readonly List<EntityId> _sites = new List<EntityId>();
        private readonly System.Random _random = new System.Random(9011);
        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private EmergencyDispatchV2.Response _fireResponse;
        private EntityId _fire;
        private float _remaining, _time, _airResponderPulse;
        private float _fireClock = 180f, _medicalClock = 225f, _policeClock = 270f;
        private Vector3 _airResponder;
        internal bool HasActiveFire => _fire.IsValid;
        internal int FireSerial { get; private set; }
        internal Vector3 FireWorldPos { get; private set; }
        internal float FireHeight { get; private set; }

        internal CityEmergencySystem(BuildingManagerV2 buildings, Material material, Transform parent)
        {
            _buildings = buildings;
            _go = new GameObject("Emergency effects");
            _go.transform.SetParent(parent, false);
            _mesh = new Mesh { name = "Fire and smoke" };
            _mesh.MarkDynamic();
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _go.AddComponent<MeshRenderer>().sharedMaterial = material;
            _go.SetActive(false);
        }

        internal void NotifyAirResponder(Vector3 position)
        {
            _airResponder = position;
            _airResponderPulse = .6f;
        }

        internal void Update(float dt, EmergencyDispatchV2 dispatch)
        {
            if (dt <= 0) return;
            _time += dt;
            _airResponderPulse -= dt;
            Dispatch(dt, ref _fireClock, EmergencyServiceV2.Fire, dispatch);
            Dispatch(dt, ref _medicalClock, EmergencyServiceV2.Medical, dispatch);
            Dispatch(dt, ref _policeClock, EmergencyServiceV2.Police, dispatch);
            if (!_fire.IsValid) return;
            _remaining -= dt * (1f + (_fireResponse?.OnScene == true ? 1.8f : 0f) + (_airResponderPulse > 0f ? 1.8f : 0f));
            if (_remaining <= 0f || !dispatch.TryGetHelicopterTarget(_fire, out var target))
            {
                _fire = default;
                _fireResponse = null;
                _go.SetActive(false);
                return;
            }
            FireWorldPos = new Vector3(target.Position.X, target.Position.Y, target.Position.Z);
            FireHeight = target.Height;
            RebuildFireMesh();
        }

        private void Dispatch(float dt, ref float clock, EmergencyServiceV2 service, EmergencyDispatchV2 dispatch)
        {
            clock -= dt;
            if (clock > 0) return;
            clock = 180f + (float)_random.NextDouble() * 180f;
            if (service == EmergencyServiceV2.Fire && HasActiveFire) return;
            _buildings.CopyIds(_sites);
            EntityId location = default;
            int eligible = 0;
            foreach (var id in _sites)
            {
                ref var building = ref _buildings.GetSimulationRef(id);
                if (building.Level <= 0 || !building.Access.IsValid ||
                    building.Type is not (CellType.Residential or CellType.Commercial or CellType.Industrial)) continue;
                if (service == EmergencyServiceV2.Police && building.Type == CellType.Residential) continue;
                if (_random.Next(++eligible) == 0) location = id;
            }
            if (!location.IsValid) return;
            var response = dispatch.Dispatch(service, location);
            if (service != EmergencyServiceV2.Fire) return;
            _fire = location;
            _fireResponse = response;
            _remaining = BaseFireDuration;
            FireSerial++;
            _go.SetActive(true);
        }

        private void RebuildFireMesh()
        {
            _builder.Clear();
            _builder.SetFrame(FireWorldPos, 0);

            float intensity = Mathf.Clamp01(_remaining / BaseFireDuration + 0.25f);
            float topY = FireHeight * 0.72f;

            // 7 flickering flame cones around roof / upper windows
            for (int i = 0; i < 7; i++)
            {
                float angle = i * 0.90f;
                float r = (i == 0) ? 0f : 0.62f + (i % 2) * 0.28f;
                float fx = Mathf.Cos(angle) * r;
                float fz = Mathf.Sin(angle) * r;
                float pulse = 0.72f + 0.38f * Mathf.Sin(_time * (8f + i * 1.3f) + i * 1.7f);
                float flameH = (0.85f + (i % 3) * 0.35f) * pulse * intensity;
                float baseR = 0.34f * (0.8f + 0.25f * intensity);
                Color32 col = (i & 1) == 0 ? FlameOrange : FlameGold;
                _builder.AddCylinder(new Vector3(fx, topY, fz), baseR, 0.03f, flameH, 5, col, col, true, FlameGold);
            }

            // 4 dark soot smoke puffs drifting upward
            for (int s = 0; s < 4; s++)
            {
                float age = Mathf.Repeat(_time * 0.48f + s * 0.25f, 1f);
                float sy = topY + 0.8f + age * 4.8f;
                float sx = Mathf.Sin(_time * 1.5f + s) * 0.28f + age * 0.9f;
                float sz = Mathf.Cos(_time * 1.2f + s) * 0.22f + age * 0.4f;
                float sr = (0.34f + age * 0.52f) * intensity;
                _builder.AddBox(new Vector3(sx, sy, sz), new Vector3(sr, sr * 0.85f, sr), SootSmoke, SootSmoke);
            }

            // Animated water spray jets when fire units are on scene
            if (_fireResponse != null && _fireResponse.OnScene)
            {
                for (int j = 0; j < 5; j++)
                {
                    float t = Mathf.Repeat(_time * 2.2f + j * 0.2f, 1f);
                    float y = Mathf.Lerp(1.1f, topY + 0.4f, Mathf.Sin(t * Mathf.PI * 0.75f));
                    float x = Mathf.Lerp(2.4f, 0.1f, t);
                    float z = Mathf.Lerp(2.1f, -0.1f, t);
                    _builder.AddBox(new Vector3(x, y, z), new Vector3(0.20f, 0.20f, 0.24f), WaterSpray, WaterSpray);
                }
            }

            if (_airResponderPulse > 0f)
            {
                Vector3 source = _airResponder - FireWorldPos - Vector3.up * 0.35f;
                var roof = new Vector3(0f, topY + 0.1f, 0f);
                for (int j = 0; j < 9; j++)
                {
                    float t = Mathf.Repeat(_time * 2.8f + j / 9f, 1f);
                    Vector3 drop = Vector3.Lerp(source, roof, t);
                    drop.x += Mathf.Sin(j * 2.4f) * t * 0.62f;
                    drop.z += Mathf.Cos(j * 2.4f) * t * 0.62f;
                    _builder.AddBox(drop, new Vector3(0.17f, 0.26f, 0.17f), WaterSpray, WaterSpray);
                }
            }
            _builder.ApplyTo(_mesh);
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_go);
        }
    }
}
