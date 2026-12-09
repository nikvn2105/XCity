using System;
using System.Collections.Generic;
using UnityEngine;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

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
        private EntityId _disasterFireBuilding, _extinguishedDisasterFire;
        private EntityId _airIncident, _airStation;
        private EmergencyServiceV2 _airService;
        private int _airSerial;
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

        internal bool TryAirCall(out int serial, out EntityId station, out EntityId incident, out EmergencyServiceV2 service)
        {
            (serial, station, incident, service) = (_airSerial, _airStation, _airIncident, _airService);
            return station.IsValid && (service != EmergencyServiceV2.Fire || HasActiveFire);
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
            bool groundOnScene = false;
            var crews = dispatch.Responses;
            for (int i = 0; i < crews.Count; i++)
                if (crews[i].Incident == _fire && crews[i].Service == EmergencyServiceV2.Fire && crews[i].OnScene)
                    groundOnScene = true;
            _remaining -= dt * (1f + (groundOnScene ? 1.8f : 0f) + (_airResponderPulse > 0f ? 1.8f : 0f));
            if (_remaining <= 0f || !dispatch.TryGetHelicopterTarget(_fire, out var target))
            {
                if (_fire.IsValid && _fire == _disasterFireBuilding)
                {
                    _extinguishedDisasterFire = _fire;
                    _disasterFireBuilding = default;
                }
                _fire = default;
                _fireResponse = null;
                _go.SetActive(false);
                return;
            }
            FireWorldPos = new Vector3(target.Position.X, target.Position.Y, target.Position.Z);
            FireHeight = target.Height;
            if (_fireResponse?.Waiting == true && _airIncident != _fire)
                RequestAir(dispatch, EmergencyServiceV2.Fire, _fire, _fireResponse);
        }

        internal void Draw(Vector3 view, EmergencyDispatchV2 dispatch)
        {
            const float DetailedDistanceSq = 120 * 120;
            _builder.Clear();
            var responses = dispatch.Responses;
            if (HasActiveFire)
                BuildFireMesh((FireWorldPos - view).sqrMagnitude < DetailedDistanceSq, responses);
            for (int i = 0; i < responses.Count; i++)
            {
                var response = responses[i];
                if (!response.OnScene || response.Service == EmergencyServiceV2.Fire ||
                    !_buildings.TryGet(response.Incident, out var building)) continue;
                var van = RoadRibbonRenderer.Vector(response.Position);
                if ((view - van).sqrMagnitude >= DetailedDistanceSq) continue;
                var door = RoadRibbonRenderer.Vector(building.Access.RoadPoint + building.Access.OutwardNormal * 2);
                DrawCrew(response, door, van);
            }
            bool visible = _builder.VertexCount > 0;
            if (_go.activeSelf != visible) _go.SetActive(visible);
            if (visible) _builder.ApplyTo(_mesh);
        }

        private void DrawCrew(EmergencyDispatchV2.Response response, Vector3 door, Vector3 van)
        {
            bool medical = response.Service == EmergencyServiceV2.Medical;
            float t = 1 - Mathf.Clamp01(response.Timer / EmergencyDispatchV2.ServiceSeconds(response.Service));
            var direction = Vector3.ProjectOnPlane(van - door, Vector3.up).normalized;
            if (direction.sqrMagnitude < .1f) direction = Vector3.forward;
            _builder.SetFrame(Vector3.Lerp(door, van, t), Mathf.RoundToInt(Mathf.Atan2(direction.x, direction.z) * (2f / Mathf.PI)));
            var clothing = medical ? new Color32(42, 148, 115, 255) : new Color32(42, 58, 88, 255);
            var passenger = new Color32(186, 90, 57, 255);
            CrewPerson(-.43f, clothing);
            if (medical)
            {
                CrewPerson(.43f, clothing);
                _builder.AddBox(new Vector3(0, .8f, 0), new Vector3(.57f, .12f, 1.55f), WaterSpray, WaterSpray);
                _builder.AddBox(new Vector3(0, .97f, -.09f), new Vector3(.37f, .21f, .96f), passenger, passenger);
            }
            else CrewPerson(.35f, passenger);
        }

        private void CrewPerson(float x, Color32 clothing)
        {
            var skin = new Color32(220, 177, 144, 255);
            _builder.AddBox(new Vector3(x, 1.13f, 0), new Vector3(.31f, .53f, .23f), clothing, clothing);
            _builder.AddBox(new Vector3(x, 1.54f, 0), new Vector3(.25f, .28f, .24f), skin, skin);
            float stride = Mathf.Sin(_time * 13) * .19f;
            _builder.AddBox(new Vector3(x - .085f, .45f, stride), new Vector3(.13f, .83f, .16f), clothing, clothing);
            _builder.AddBox(new Vector3(x + .085f, .45f, -stride), new Vector3(.13f, .83f, .16f), clothing, clothing);
        }

        private void RequestAir(EmergencyDispatchV2 dispatch, EmergencyServiceV2 service, EntityId location,
            EmergencyDispatchV2.Response response, bool priorityAir = false)
        {
            var station = dispatch.HelicopterStation(service, location, response, priorityAir);
            if (!station.IsValid) return;
            (_airStation, _airIncident, _airService) = (station, location, service);
            _airSerial++;
        }

        internal void TriggerDisasterFire(EntityId location, EmergencyDispatchV2 dispatch)
        {
            if (dispatch == null || !_buildings.TryGet(location, out var target)) return;
            FireWorldPos = new Vector3(target.Position.X, target.Position.Y, target.Position.Z);
            FireHeight = target.Height;
            _fire = location;
            _disasterFireBuilding = location;
            _fireResponse = dispatch.DispatchDisasterFire(location);
            RequestAir(dispatch, EmergencyServiceV2.Fire, location, _fireResponse, priorityAir: true);
            _remaining = BaseFireDuration * 1.35f;
            FireSerial++;
            _go.SetActive(true);
        }

        internal bool TryConsumeExtinguishedDisasterFire(out EntityId buildingId)
        {
            buildingId = _extinguishedDisasterFire;
            if (!buildingId.IsValid) return false;
            _extinguishedDisasterFire = default;
            return true;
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
                if (building.Level <= 0 ||
                    building.Type is not (CellType.Residential or CellType.Commercial or CellType.Industrial)) continue;
                if (service == EmergencyServiceV2.Police && building.Type == CellType.Residential) continue;
                if (_random.Next(++eligible) == 0) location = id;
            }
            if (!location.IsValid) return;
            var response = dispatch.Dispatch(service, location);
            RequestAir(dispatch, service, location, response);
            if (service != EmergencyServiceV2.Fire) return;
            _fire = location;
            _fireResponse = response;
            _remaining = BaseFireDuration;
            FireSerial++;
            _go.SetActive(true);
        }

#if XCITY_CAPTURE_PREVIEW
        internal void StartEvidenceFire(EntityId location, EmergencyDispatchV2 dispatch)
        {
            _fire = location;
            _fireResponse = dispatch.Dispatch(EmergencyServiceV2.Fire, location);
            _remaining = BaseFireDuration;
            FireSerial++;
        }
#endif

        private void BuildFireMesh(bool detailed, IReadOnlyList<EmergencyDispatchV2.Response> crews)
        {
            _builder.SetFrame(FireWorldPos, 0);

            float intensity = Mathf.Clamp01(_remaining / BaseFireDuration + 0.25f);
            float topY = FireHeight * 0.72f;

            // 7 flickering flame cones around roof / upper windows
            for (int i = 0; i < (detailed ? 7 : 3); i++)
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

            if (detailed)
            {
                var roof = new Vector3(0, topY + .4f, 0);
                for (int i = 0; i < crews.Count; i++)
                {
                    var crew = crews[i];
                    if (!crew.OnScene || crew.Incident != _fire || crew.Service != EmergencyServiceV2.Fire) continue;
                    var source = RoadRibbonRenderer.Vector(crew.Position) - FireWorldPos + Vector3.up * 2.3f;
                    for (int drop = 0; drop < 9; drop++)
                    {
                        float t = Mathf.Repeat(_time * 2.2f + drop / 9f, 1);
                        var point = Vector3.Lerp(source, roof, t) + Vector3.up * (2.5f * Mathf.Sin(Mathf.PI * t));
                        _builder.AddBox(point, new Vector3(.20f, .20f, .24f), WaterSpray, WaterSpray);
                    }
                }
            }

            if (detailed && _airResponderPulse > 0f)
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
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_go);
        }
    }
}
