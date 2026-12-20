using System;
using UnityEngine;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    internal sealed class CityEmergencySystem : IDisposable
    {
        private const float BaseFireDuration = 24f;

        private static readonly Color32 Stretcher = new Color32(156, 224, 255, 255);

        private readonly MeshBuilder _builder = new MeshBuilder();
        private readonly BuildingManagerV2 _buildings;
        private readonly CityIncidentsV2 _incidents;
        private readonly FireVfx _fireVfx;
        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private EmergencyDispatchV2.Response _fireResponse;
        private EntityId _fire;
        private EntityId _disasterFireBuilding, _extinguishedDisasterFire;
        private EntityId _airIncident, _airStation;
        private EmergencyServiceV2 _airService;
        private int _airSerial;
        private float _remaining, _time, _airResponderPulse, _fireVisualWork;
        private EntityId _airVisualTarget;
        internal bool HasActiveFire => _fire.IsValid;
#if XCITY_CAPTURE_PREVIEW
        internal EntityId TrailerRoofFire { get; set; }
#endif
        internal int FireSerial { get; private set; }
        internal Vector3 FireWorldPos { get; private set; }
        internal float FireHeight { get; private set; }

        internal CityEmergencySystem(BuildingManagerV2 buildings, CityIncidentsV2 incidents, Material material, Transform parent)
        {
            _buildings = buildings;
            _incidents = incidents;
            _go = new GameObject("Emergency crews");
            _go.transform.SetParent(parent, false);
            _mesh = new Mesh { name = "Emergency crews" };
            _mesh.MarkDynamic();
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _go.AddComponent<MeshRenderer>().sharedMaterial = material;
            _go.SetActive(false);
            _fireVfx = new FireVfx(buildings, parent);
        }

        internal void NotifyAirResponder(EntityId target, Vector3 position)
        {
            _airVisualTarget = target;
            _airResponderPulse = .6f;
        }

        /// <summary>Called every frame by fire engines and aircraft while their water reaches a burning site. Visual only.</summary>
        internal void ApplyWater(EntityId site, Vector3 worldHit, float strength)
        {
            if (!float.IsFinite(strength) || strength <= 0f ||
                !float.IsFinite(worldHit.x) || !float.IsFinite(worldHit.y) || !float.IsFinite(worldHit.z) ||
                !_buildings.IsAlive(site)) return;
            ref var building = ref _buildings.GetSimulationRef(site);
            if (building.Collapsed || (site != _fire && building.FireRemaining <= 0f)) return;
            _fireVfx.ApplyWater(site, worldHit, Mathf.Clamp01(strength), _time);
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

            if (!_fire.IsValid) return;
            bool groundOnScene = false;
            var crews = dispatch.Responses;
            for (int i = 0; i < crews.Count; i++)
                if (crews[i].Incident == _fire && crews[i].Service == EmergencyServiceV2.Fire && crews[i].OnScene)
                    groundOnScene = true;
            bool airOnScene = _airResponderPulse > 0f && _airVisualTarget == _fire;
            _remaining -= dt * (1f + (groundOnScene ? 1.8f : 0f) + (airOnScene ? 1.8f : 0f));
            if (groundOnScene || airOnScene)
                _fireVisualWork = Mathf.MoveTowards(_fireVisualWork, 0f, dt / 6f);
            if (_remaining <= 0f || !dispatch.TryGetHelicopterTarget(_fire, out var target))
            {
                if (_fire.IsValid && _fire == _disasterFireBuilding)
                {
                    _extinguishedDisasterFire = _fire;
                    _disasterFireBuilding = default;
                }
                CancelPendingEngine();
                _fire = default;
                _fireResponse = null;
                return;
            }
            FireWorldPos = new Vector3(target.Position.X, target.Position.Y, target.Position.Z);
            FireHeight = target.Height;
            if (_fireResponse?.Waiting == true && _airIncident != _fire)
                RequestAir(dispatch, EmergencyServiceV2.Fire, _fire, _fireResponse);
        }

        internal void Draw(Vector3 view, EmergencyDispatchV2 dispatch, float detailDistance = 120f)
        {
            float detailed = Mathf.Max(120f, detailDistance);
            float detailedDistanceSq = detailed * detailed;
            _fireVfx.BeginFrame(_time);
            if (HasActiveFire)
            {
                float duration = _fire == _disasterFireBuilding ? BaseFireDuration * 1.35f : BaseFireDuration;
                float elapsed = 1f - Mathf.Clamp01(_remaining / duration);
                float work = Mathf.Min(_fireVisualWork, Mathf.Clamp01(_remaining / (duration * .16f)));
                _fireVfx.Register(_fire, elapsed, work, IsRoofPreview(_fire));
            }
            var active = _incidents.ActiveSites;
            float fireWork = EmergencyDispatchV2.ServiceSeconds(EmergencyServiceV2.Fire);
            for (int i = 0; i < active.Count; i++)
            {
                var id = active[i];
                if (id == _fire || !_buildings.IsAlive(id)) continue;
                ref var b = ref _buildings.GetSimulationRef(id);
                if (b.FireRemaining <= 0f || b.Collapsed) continue;
                float elapsed = Mathf.Clamp01(1f - b.FireRemaining / CityIncidentsV2.FireSeconds);
                _fireVfx.Register(id, elapsed, b.FireWorkRemaining / fireWork, IsRoofPreview(id));
            }
            var camera = Camera.main;
            _fireVfx.Draw(camera != null ? camera.transform.position : view, detailDistance);

            _builder.Clear();
            var responses = dispatch.Responses;
            for (int i = 0; i < responses.Count; i++)
            {
                var response = responses[i];
                if (!response.OnScene || response.Service == EmergencyServiceV2.Fire ||
                    !_buildings.TryGet(response.Incident, out var building)) continue;
                var van = RoadRibbonRenderer.Vector(response.Position);
                if ((view - van).sqrMagnitude >= detailedDistanceSq) continue;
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
                _builder.AddBox(new Vector3(0, .8f, 0), new Vector3(.57f, .12f, 1.55f), Stretcher, Stretcher);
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

        private void CancelPendingEngine()
        {
            if (_fireResponse != null && !_fireResponse.ManagedIncident) _fireResponse.SecondEngineRetry = 0;
        }

        internal void TriggerDisasterFire(EntityId location, EmergencyDispatchV2 dispatch)
        {
            if (dispatch == null || !_buildings.TryGet(location, out var target)) return;
            if (_fire != location) CancelPendingEngine();
            FireWorldPos = new Vector3(target.Position.X, target.Position.Y, target.Position.Z);
            FireHeight = target.Height;
            _fire = location;
            _disasterFireBuilding = location;
            _fireResponse = dispatch.DispatchDisasterFire(location);
            RequestAir(dispatch, EmergencyServiceV2.Fire, location, _fireResponse, priorityAir: true);
            _remaining = BaseFireDuration * 1.35f;
            _fireVisualWork = 1f;
            FireSerial++;
        }

        internal bool TryConsumeExtinguishedDisasterFire(out EntityId buildingId)
        {
            buildingId = _extinguishedDisasterFire;
            if (!buildingId.IsValid) return false;
            _extinguishedDisasterFire = default;
            return true;
        }

#if XCITY_CAPTURE_PREVIEW
        internal void StartEvidenceFire(EntityId location, EmergencyDispatchV2 dispatch)
        {
            if (_fire != location) CancelPendingEngine();
            _fire = location;
            _fireResponse = dispatch.Dispatch(EmergencyServiceV2.Fire, location);
            _remaining = BaseFireDuration;
            _fireVisualWork = 1f;
            FireSerial++;
        }
#endif

        private bool IsRoofPreview(EntityId site)
        {
#if XCITY_CAPTURE_PREVIEW
            return site == TrailerRoofFire;
#else
            return false;
#endif
        }

        public void Dispose()
        {
            _fireVfx.Dispose();
            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_go);
        }
    }
}
