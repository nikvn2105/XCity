using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    internal sealed partial class HelicopterSystem : IDisposable
    {
        private const MeshUpdateFlags DynamicMeshFlags =
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
        private const int MaxVisibleParked = 12;
        private const float SkidClearance = 1.15f;
        private const float StrobeFreq = 5f;
        private const float MainRotorDegPerSec = 980f;
        private const float TailRotorDegPerSec = 1480f;

        private const byte PartFuselage = 0;
        private const byte PartMainRotor = 1;
        private const byte PartTailRotor = 2;
        private const byte PartStrobeL = 3;
        private const byte PartStrobeR = 4;
        private const int PartCount = 5;

        private enum HeliRole
        {
            FireRescue,
            MedEvac,
            Police
        }

        private sealed class HeliTemplate
        {
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public Color32[] Colors;
            public int[] Triangles;
            public byte[] PartIds;
            public Vector3[] PartPivots;
            public float CruiseSpeed;
            public Color32 StrobeLeftColor;
            public Color32 StrobeRightColor;
        }

        private enum FlightStage { Parked, Outbound, Fighting, Returning, FetchingWater, FillingBucket, ApproachingFire, DroppingWater }

        private sealed class Helicopter
        {
            public Vector3 Position;
            public Vector3 Target;
            public Vector3 Start;
            public float FlightProgress;
            public float FlightLength;
            public float Yaw;
            public float Pitch;
            public float Roll;
            public float MainRotorAngle;
            public float TailRotorAngle;
            public EntityId Home, Incident;
            public HeliRole Role;
            public int FireSerial;
            public bool Managed;
            public float SceneSeconds;
            public FlightStage Stage;
            public HeliTemplate Template;
        }

        private static readonly Color32 RotorDark = new Color32(42, 46, 52, 255);
        private static readonly Color32 RotorTipYellow = new Color32(246, 206, 44, 255);
        private static readonly Color32 GlassTinted = new Color32(38, 56, 76, 255);
        private static readonly Color32 SkidSteel = new Color32(62, 68, 76, 255);
        private static readonly Color32 Chrome = new Color32(196, 204, 214, 255);
        private static readonly Color32 StrobeDim = new Color32(42, 34, 42, 255);
        private static readonly Color32 StrobeRed = new Color32(255, 48, 48, 0);
        private static readonly Color32 StrobeBlue = new Color32(45, 138, 255, 0);
        private static readonly Color32 StrobeWhite = new Color32(246, 250, 255, 0);

        private static HeliTemplate[] _templates;

        private readonly BuildingManagerV2 _buildings;
        private readonly List<EntityId> _helipads = new List<EntityId>(32);
        private Vector3 _view;
        private readonly float _span;
        private readonly List<Helicopter> _helicopters = new List<Helicopter>(MaxVisibleParked + 1);
        private readonly Helicopter[] _parked = new Helicopter[MaxVisibleParked];
        private Helicopter _mission;

        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private readonly Bounds _mapBounds;

        private readonly Vector3[] _renderVertices;
        private readonly Vector3[] _renderNormals;
        private readonly Color32[] _renderColors;
        private readonly int[] _renderTriangles;
        private int _vertexCount;
        private int _triangleCount;

        private bool _fleetDirty = true;
        private bool _topologyDirty = true;
        private bool _visible = true;
        private int _lastDispatchedCall;
        private int _lastStrobeStep = -1;
        private float _time;
        private readonly CityEmergencySystem _emergency;
        private readonly CityIncidentsV2 _incidents;
        private readonly Helicopter _missionInstance = new Helicopter();

        public int ActiveCount => _mission == null ? 0 : 1;


        public bool TryPickHelicopter(Ray ray, out int index, out float nearest)
        {
            index = -1;
            nearest = float.PositiveInfinity;
            if (!_visible || _mission == null) return false;
            var bounds = new Bounds(_mission.Position, new Vector3(11.5f, 3.8f, 11.5f));
            if (!bounds.IntersectRay(ray, out float distance)) return false;
            nearest = distance;
            index = 0;
            return true;
        }

        public bool TryGetHelicopterFocus(int index, out Vector3 worldPos, out string displayName)
        {
            if (index == 0 && _mission != null)
            {
                worldPos = _mission.Position;
                displayName = _mission.Role switch
                {
                    HeliRole.MedEvac => UiText.HeliMedical,
                    HeliRole.Police => UiText.HeliPolice,
                    _ => UiText.HeliFireRescue
                };
                return true;
            }
            worldPos = default;
            displayName = null;
            return false;
        }

        public HelicopterSystem(BuildingManagerV2 buildings, CityEmergencySystem emergency, Material material, Transform parent, CityIncidentsV2 incidents)
        {
            _buildings = buildings;
            _emergency = emergency;
            _incidents = incidents;
            _span = buildings.Terrain.WorldSize;
            _mapBounds = new Bounds(new Vector3(_span * 0.5f, 224f, _span * 0.5f), new Vector3(_span, 576f, _span));

            EnsureTemplates();
            EnsureFireAttachments();
            int maxVertices = 0, maxIndices = 0;
            foreach (HeliTemplate template in _templates)
            {
                maxVertices = Mathf.Max(maxVertices, template.Vertices.Length);
                maxIndices = Mathf.Max(maxIndices, template.Triangles.Length);
            }
            int vertices = (MaxVisibleParked + 1) * maxVertices +
                _cable.Vertices.Length + _bucket.Vertices.Length + _cistern.Vertices.Length;
            _renderVertices = new Vector3[vertices];
            _renderNormals = new Vector3[vertices];
            _renderColors = new Color32[vertices];
            _renderTriangles = new int[(MaxVisibleParked + 1) * maxIndices +
                _cable.Triangles.Length + _bucket.Triangles.Length + _cistern.Triangles.Length];
            for (int i = 0; i < _parked.Length; i++) _parked[i] = new Helicopter();
            _waterVfx = new HelicopterWaterVfx(buildings.Terrain, parent);

            _mesh = new Mesh { name = "CityHelicopters" };
            _mesh.MarkDynamic();
            _mesh.bounds = _mapBounds;

            _go = new GameObject("Helicopters");
            _go.transform.SetParent(parent, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer renderer = _go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;

            var sites = new List<EntityId>();
            _buildings.CopyIds(sites);
            foreach (EntityId id in sites) OnBuildingChanged(id);
            _buildings.BuildingChanged += OnBuildingChanged;
        }

        private void OnBuildingChanged(EntityId id)
        {
            int index = _helipads.BinarySearch(id);
            if (TryHelipad(id, out _, out _, out _))
            {
                if (index < 0) _helipads.Insert(~index, id);
            }
            else if (index >= 0)
            {
                _helipads.RemoveAt(index);
            }
            _fleetDirty = true;
        }

        public void Update(float dt, Vector3 target)
        {
            _effectsView = target;
            if ((target - _view).sqrMagnitude > 24f * 24f)
            {
                _view = target;
                _fleetDirty = true;
            }
            if (dt > 0f)
            {
                _time += dt;
                if (_mission == null) TryDispatch();
                if (_mission != null) AdvanceMission(dt);
                if (_waterVfx.AdvanceDrops(dt, out Vector3 impact) &&
                    _mission?.Role == HeliRole.FireRescue && IsFireBurning(_mission))
                    _emergency.ApplyWater(_mission.Incident, impact, 1f);
            }
            _waterVfx.Update(dt, target, _visible);
            if (!_visible) return;
            if (_fleetDirty) RebuildVisibleFleet();
            if (_mission != null || _topologyDirty) RenderHelicopters();
        }

        private void TryDispatch()
        {
            bool managed = _incidents.AirStation.IsValid && !_incidents.AirReturning;
            EntityId home, incident;
            EmergencyServiceV2 service;
            if (managed)
                (home, incident, service) = (_incidents.AirStation, _incidents.AirTarget, _incidents.AirService);
            else
            {
                if (!_emergency.TryAirCall(out int serial, out home, out incident, out service) ||
                    serial == _lastDispatchedCall) return;
                _lastDispatchedCall = serial;
            }
            if (!TryHelipad(home, out var position, out float yaw, out var role) ||
                !_buildings.TryGet(incident, out var building)) return;
            _mission = _missionInstance;
            _mission.Home = home;
            _mission.Incident = incident;
            _mission.Position = position;
            _mission.Yaw = yaw;
            _mission.Pitch = _mission.Roll = 0;
            _mission.Role = role;
            _mission.Template = _templates[(int)role];
            _mission.Managed = managed;
            _mission.FireSerial = _emergency.FireSerial;
            _mission.SceneSeconds = EmergencyDispatchV2.ServiceSeconds(service);
            Vector3 target = RoadRibbonRenderer.Vector(building.Position) + Vector3.up * (building.Height + 5.5f);
            if (role == HeliRole.FireRescue)
            {
                BeginFireMission(_mission, in building, target);
                _fleetDirty = true;
                return;
            }
            SetLeg(_mission, target, FlightStage.Outbound);
            if (managed)
            {
                if (_incidents.AirSeconds <= 0)
                {
                    _mission.Position = target;
                    _mission.Stage = FlightStage.Fighting;
                }
                else _mission.FlightLength = _mission.Template.CruiseSpeed * _incidents.AirSeconds;
            }
            _fleetDirty = true;
        }

        private void AdvanceMission(float dt)
        {
            Helicopter h = _mission;
            if (h.Stage != FlightStage.Returning &&
                (!_buildings.IsAlive(h.Incident) || (h.Managed
                    ? _incidents.AirTarget != h.Incident || _incidents.AirReturning
                    : h.Role == HeliRole.FireRescue && (!_emergency.HasActiveFire || _emergency.FireSerial != h.FireSerial))))
            {
                StartReturn(h);
                if (_mission == null) return;
            }

            h.MainRotorAngle = Mathf.Repeat(h.MainRotorAngle + MainRotorDegPerSec * dt, 360f);
            h.TailRotorAngle = Mathf.Repeat(h.TailRotorAngle + TailRotorDegPerSec * dt, 360f);
            if (h.Role == HeliRole.FireRescue)
            {
                AdvanceFireMission(h, dt);
                return;
            }
            if (h.Stage == FlightStage.Fighting)
            {
                h.Pitch = Mathf.MoveTowards(h.Pitch, 0f, 26f * dt);
                h.Roll = Mathf.MoveTowards(h.Roll, 0f, 26f * dt);
                if (!h.Managed && (h.SceneSeconds -= dt) <= 0) StartReturn(h);
                return;
            }

            if (AdvanceFlightLeg(h, dt)) FinishLeg(h);
        }

        private bool AdvanceFlightLeg(Helicopter h, float dt)
        {
            h.FlightProgress = Mathf.Clamp01(h.FlightProgress + h.Template.CruiseSpeed * dt / h.FlightLength);
            float t = h.FlightProgress;
            float travel = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.82f, t));
            Vector3 position = Vector3.Lerp(h.Start, h.Target, travel);
            float cruise = Mathf.Max(h.Start.y, h.Target.y) + 17f;
            cruise = Mathf.Max(cruise, _buildings.Terrain.SampleHeight(position.x, position.z) + 17f);
            position.y = t < 0.23f ? Mathf.SmoothStep(h.Start.y, cruise, t / 0.23f) :
                Mathf.SmoothStep(cruise, h.Target.y, Mathf.InverseLerp(0.77f, 1f, t));
            h.Position = position;
            Vector3 heading = h.Target - h.Start;
            if (heading.x * heading.x + heading.z * heading.z > 0.04f)
            {
                float yaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
                h.Roll = Mathf.MoveTowards(h.Roll, Mathf.Clamp(-Mathf.DeltaAngle(h.Yaw, yaw) * 0.3f, -12f, 12f), 35f * dt);
                h.Yaw = Mathf.MoveTowardsAngle(h.Yaw, yaw, 110f * dt);
            }
            h.Pitch = 7f * Mathf.Sin(travel * Mathf.PI);
            return t >= 1f;
        }

        private void FinishLeg(Helicopter h)
        {
            if (h.Stage == FlightStage.Outbound)
            {
                h.Stage = FlightStage.Fighting;
            }
            else if (TryHelipad(h.Home, out Vector3 home, out _, out HeliRole role) &&
                role == h.Role && (home - h.Position).sqrMagnitude < 0.01f)
                FinishMission();
            else
                StartReturn(h);
        }

        private static void SetLeg(Helicopter h, Vector3 target, FlightStage stage)
        {
            h.Stage = stage;
            h.Start = h.Position;
            h.Target = target;
            h.FlightLength = Mathf.Max(28f, Vector3.Distance(h.Start, target));
            h.FlightProgress = 0f;
        }

        private void StartReturn(Helicopter h)
        {
            if (!TryHelipad(h.Home, out Vector3 home, out _, out HeliRole role) || role != h.Role)
            {
                h.Home = FindHelipad(h.Position, h.Role);
                if (!h.Home.IsValid || !TryHelipad(h.Home, out home, out _, out _))
                {
                    FinishMission();
                    return;
                }
                _fleetDirty = true;
            }
            SetLeg(h, home, FlightStage.Returning);
        }

        private void FinishMission()
        {
            _mission = null;
            _fleetDirty = true;
        }

        private EntityId FindHelipad(Vector3 target, HeliRole requiredRole)
        {
            EntityId nearest = default;
            float best = float.PositiveInfinity;
            foreach (var id in _helipads)
            {
                if (!TryHelipad(id, out var position, out _, out var role) || role != requiredRole) continue;
                float distance = (position - target).sqrMagnitude;
                if (distance >= best) continue;
                nearest = id;
                best = distance;
            }
            return nearest;
        }

        private bool TryHelipad(EntityId id, out Vector3 position, out float yaw, out HeliRole role)
        {
            position = default;
            yaw = 0f;
            role = default;
            if (!_buildings.TryGet(id, out var building)) return false;
            if (!building.RoofUpgraded || !ServiceCatalog.HasHelipad(building.Model) || building.Level <= 0) return false;
            var roof = building.Footprint.Center - building.Footprint.Axis.PerpLeft * (building.Depth * .14f);
            position = new Vector3(roof.X,building.Position.Y + building.Height + .4f + SkidClearance,roof.Z);
            yaw = building.YawRadians * Mathf.Rad2Deg;
            role = ServiceCatalog.Get(building.Model).Coverage switch
            {
                ServiceCoverage.Fire => HeliRole.FireRescue,
                ServiceCoverage.Health => HeliRole.MedEvac,
                _ => HeliRole.Police
            };
            return true;
        }

        private void RebuildVisibleFleet()
        {
            _fleetDirty = false;
            _topologyDirty = true;
            _helicopters.Clear();
            if (_mission != null) _helicopters.Add(_mission);
            int parkedCount = 0;
            foreach (var id in _helipads)
            {
                if (parkedCount == MaxVisibleParked) break;
                if (_mission?.Home == id || !TryHelipad(id, out var position, out float yaw, out HeliRole role) ||
                    (position - _view).sqrMagnitude > 190f * 190f) continue;
                Helicopter parked = _parked[parkedCount];
                parkedCount++;
                parked.Position = position;
                parked.Role = role;
                parked.Yaw = yaw;
                parked.Template = _templates[(int)role];
                _helicopters.Add(parked);
            }
        }


        private void RenderHelicopters()
        {
            int count = _helicopters.Count;
            if (_topologyDirty)
            {
                int vOffset = 0;
                int tOffset = 0;
                for (int i = 0; i < count; i++)
                {
                    HeliTemplate tpl = _helicopters[i].Template;
                    Array.Copy(tpl.Colors, 0, _renderColors, vOffset, tpl.Colors.Length);
                    int[] srcTris = tpl.Triangles;
                    for (int t = 0; t < srcTris.Length; t++)
                        _renderTriangles[tOffset + t] = srcTris[t] + vOffset;

                    vOffset += tpl.Vertices.Length;
                    tOffset += srcTris.Length;
                }
                if (_mission?.Role == HeliRole.FireRescue)
                {
                    AppendAttachment(_cable, ref vOffset, ref tOffset);
                    AppendAttachment(_bucket, ref vOffset, ref tOffset);
                    if (_usesCistern) AppendAttachment(_cistern, ref vOffset, ref tOffset);
                }
                _vertexCount = vOffset;
                _triangleCount = tOffset;
                _lastStrobeStep = -1;
            }
            int strobeStep = (int)(_time * StrobeFreq) & 1;
            bool updateColors = _topologyDirty || strobeStep != _lastStrobeStep;
            _lastStrobeStep = strobeStep;

            int vertCursor = 0;
            for (int i = 0; i < count; i++)
            {
                Helicopter h = _helicopters[i];
                HeliTemplate tpl = h.Template;

                bool enginesRunning = h.Stage != FlightStage.Parked;
                float hoverBob = h.Stage == FlightStage.Fighting ? Mathf.Sin(_time * 2.5f) * 0.09f : 0f;
                Vector3 basePos = h.Position + new Vector3(0f, hoverBob, 0f);
                Quaternion bodyRot = Quaternion.Euler(h.Pitch, h.Yaw, h.Roll);
                Quaternion mainRotorRot = bodyRot * Quaternion.Euler(0f, h.MainRotorAngle, 0f);
                Quaternion tailRotorRot = bodyRot * Quaternion.Euler(h.TailRotorAngle, 0f, 0f);

                Vector3 mainPivot = tpl.PartPivots[PartMainRotor];
                Vector3 tailPivot = tpl.PartPivots[PartTailRotor];
                Vector3 worldMainPivot = basePos + bodyRot * mainPivot;
                Vector3 worldTailPivot = basePos + bodyRot * tailPivot;

                Vector3[] srcV = tpl.Vertices;
                Vector3[] srcN = tpl.Normals;
                byte[] partIds = tpl.PartIds;

                for (int k = 0; k < srcV.Length; k++)
                {
                    byte partId = partIds[k];
                    if (partId == PartMainRotor)
                    {
                        _renderVertices[vertCursor] = worldMainPivot + mainRotorRot * (srcV[k] - mainPivot);
                        _renderNormals[vertCursor] = mainRotorRot * srcN[k];
                    }
                    else if (partId == PartTailRotor)
                    {
                        _renderVertices[vertCursor] = worldTailPivot + tailRotorRot * (srcV[k] - tailPivot);
                        _renderNormals[vertCursor] = tailRotorRot * srcN[k];
                    }
                    else
                    {
                        _renderVertices[vertCursor] = basePos + bodyRot * srcV[k];
                        _renderNormals[vertCursor] = bodyRot * srcN[k];

                        if (updateColors)
                        {
                            if (partId == PartStrobeL)
                                _renderColors[vertCursor] = enginesRunning && strobeStep == 0 ? tpl.StrobeLeftColor : StrobeDim;
                            else if (partId == PartStrobeR)
                                _renderColors[vertCursor] = enginesRunning && strobeStep == 1 ? tpl.StrobeRightColor : StrobeDim;
                        }
                    }
                    vertCursor++;
                }
            }

            if (_mission?.Role == HeliRole.FireRescue) RenderFireAttachments(vertCursor);
            if (_topologyDirty)
            {
                _mesh.Clear();
                if (_vertexCount > 0)
                {
                    _mesh.SetVertices(_renderVertices, 0, _vertexCount, DynamicMeshFlags);
                    _mesh.SetNormals(_renderNormals, 0, _vertexCount, DynamicMeshFlags);
                    _mesh.SetColors(_renderColors, 0, _vertexCount, DynamicMeshFlags);
                    _mesh.SetTriangles(_renderTriangles, 0, _triangleCount, 0, false, 0);
                }
                _mesh.bounds = _mapBounds;
                _topologyDirty = false;
            }
            else if (_vertexCount > 0)
            {
                _mesh.SetVertices(_renderVertices, 0, _vertexCount, DynamicMeshFlags);
                _mesh.SetNormals(_renderNormals, 0, _vertexCount, DynamicMeshFlags);
                if (updateColors) _mesh.SetColors(_renderColors, 0, _vertexCount, DynamicMeshFlags);
            }
        }

        private static void EnsureTemplates()
        {
            if (_templates != null) return;
            _templates = new[]
            {
                BuildTemplate(HeliRole.FireRescue,
                    new Color32(178, 39, 36, 255),
                    new Color32(225, 192, 72, 255),
                    new Color32(184, 96, 46, 255),
                    StrobeRed, StrobeWhite, 23f),
                BuildTemplate(HeliRole.MedEvac,
                    new Color32(244, 246, 248, 255),
                    new Color32(210, 44, 44, 255),
                    new Color32(56, 136, 134, 255),
                    StrobeRed, StrobeWhite, 8.6f),
                BuildTemplate(HeliRole.Police,
                    new Color32(36, 56, 88, 255),
                    new Color32(240, 242, 246, 255),
                    new Color32(58, 128, 212, 255),
                    StrobeBlue, StrobeRed, 8.8f)
            };
        }

        private static HeliTemplate BuildTemplate(
            HeliRole role,
            Color32 primary,
            Color32 secondary,
            Color32 accent,
            Color32 strobeL,
            Color32 strobeR,
            float speed)
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var parts = new List<byte>(256);
            var pivots = new Vector3[PartCount];

            void MarkPart(int start, byte partId)
            {
                int end = b.VertexCount;
                while (parts.Count < end) parts.Add(partId);
                for (int i = start; i < end; i++) parts[i] = partId;
            }

            // Landing skids
            b.AddBox(new Vector3(-0.36f, -0.36f, 0.14f), new Vector3(0.06f, 0.05f, 1.48f), SkidSteel, SkidSteel);
            b.AddBox(new Vector3(0.36f, -0.36f, 0.14f), new Vector3(0.06f, 0.05f, 1.48f), SkidSteel, SkidSteel);
            b.AddBox(new Vector3(-0.32f, -0.22f, 0.44f), new Vector3(0.05f, 0.28f, 0.05f), SkidSteel, SkidSteel);
            b.AddBox(new Vector3(0.32f, -0.22f, 0.44f), new Vector3(0.05f, 0.28f, 0.05f), SkidSteel, SkidSteel);
            b.AddBox(new Vector3(-0.32f, -0.22f, -0.22f), new Vector3(0.05f, 0.28f, 0.05f), SkidSteel, SkidSteel);
            b.AddBox(new Vector3(0.32f, -0.22f, -0.22f), new Vector3(0.05f, 0.28f, 0.05f), SkidSteel, SkidSteel);

            // Cross-sections from the rear bulkhead to the nose fairing. Narrower
            // shoulder and belly rings bevel the silhouette without extra objects.
            Span<Vector4> sections = stackalloc Vector4[]
            {
                new Vector4(-.53f, .19f, -.08f, .29f),
                new Vector4(-.31f, .34f, -.14f, .42f),
                new Vector4(.48f, .34f, -.14f, .42f),
                new Vector4(.80f, .29f, -.11f, .31f),
                new Vector4(1.01f, .17f, -.04f, .13f)
            };
            var belly = new Color32(75, 82, 85, 255);
            AddShell(sections[0], sections[1], belly, primary, secondary);
            AddShell(sections[1], sections[2], belly, primary, secondary);
            AddShell(sections[2], sections[3], belly, primary, GlassTinted);
            AddShell(sections[3], sections[4], belly, primary, primary);
            CloseSection(sections[0], primary, Vector3.back);
            CloseSection(sections[4], primary, Vector3.forward);

            Vector3 cabinCenter = new Vector3(0f, .14f, .085f);
            Vector3 cabinSize = new Vector3(.68f, .56f, .79f);
            for (int face = 2; face <= 3; face++)
            {
                b.AddFacadeRect(cabinCenter, cabinSize, face, -.32f, -.08f, .11f, .22f, GlassTinted);
                b.AddFacadeRect(cabinCenter, cabinSize, face, -.043f, .32f, .11f, .22f, GlassTinted);
                if (role != HeliRole.MedEvac)
                    b.AddFacadeRect(cabinCenter, cabinSize, face, -.36f, .36f, -.012f, .018f, accent);
                b.AddFacadeRect(cabinCenter, cabinSize, face, -.22f, -.12f, .077f, .090f, Chrome);
            }

            void CloseSection(Vector4 section, Color32 color, Vector3 normal)
            {
                for (int i = 0; i < 8; i++)
                    b.AddTriangle(new Vector3(0f, (section.z + section.w) * .5f, section.x),
                        ShellPoint(section, i), ShellPoint(section, (i + 1) % 8), normal, color);
            }

            void AddShell(Vector4 back, Vector4 front, Color32 bottom, Color32 side, Color32 top)
            {
                for (int i = 0; i < 8; i++)
                {
                    int next = (i + 1) % 8;
                    float angle = (i + .5f) * Mathf.PI * .25f;
                    var color = i <= 2 ? top : i >= 4 && i <= 6 ? bottom : side;
                    // Keep the door face body-coloured. The windscreen occupies
                    // the sloped roof and shoulder faces across the nose.
                    b.AddQuad(ShellPoint(back, i), ShellPoint(front, i), ShellPoint(front, next), ShellPoint(back, next),
                        new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f), color);
                }
            }

            static Vector3 ShellPoint(Vector4 section, int i)
            {
                const float shoulder = .70710678f;
                float x = i == 0 || i == 7 ? 1f : i == 3 || i == 4 ? -1f : i <= 1 || i >= 6 ? shoulder : -shoulder;
                float height = i == 1 || i == 2 ? 1f : i == 5 || i == 6 ? 0f : i == 0 || i == 3 ? .72f : .22f;
                return new Vector3(section.y * x, Mathf.Lerp(section.z, section.w, height), section.x);
            }

            // Medical markings and police nose FLIR turret.
            if (role == HeliRole.MedEvac)
            {
                Color32 redCross = new Color32(215, 42, 42, 255);
                for (int face = 2; face <= 3; face++)
                {
                    b.AddFacadeRect(cabinCenter, cabinSize, face, -.11f, .11f, .032f, .082f, redCross);
                    b.AddFacadeRect(cabinCenter, cabinSize, face, -.026f, .026f, -.018f, .032f, redCross);
                    b.AddFacadeRect(cabinCenter, cabinSize, face, -.026f, .026f, .082f, .132f, redCross);
                }
            }
            else if (role == HeliRole.Police)
            {
                b.AddBox(new Vector3(0f, -0.16f, 0.88f), new Vector3(0.20f, 0.18f, 0.20f), RotorDark, Chrome);
            }

            // Twin turbine cowling & rotor mast
            b.AddBox(new Vector3(0f, 0.48f, 0.02f), new Vector3(0.42f, 0.16f, 0.78f), secondary, accent);
            b.AddCylinder(new Vector3(0f, 0.56f, 0.08f), 0.08f, 0.07f, 0.14f, 6, Chrome, true, RotorDark);

            // Tail boom, horizontal stabilizer & vertical tail fin
            var tailTip = new Vector4(-1.52f, .055f, .13f, .265f);
            AddShell(tailTip, new Vector4(-.49f, .145f, .06f, .32f), belly, primary, secondary);
            CloseSection(tailTip, primary, Vector3.back);
            b.AddBox(new Vector3(0f, 0.18f, -1.24f), new Vector3(0.62f, 0.05f, 0.18f), secondary, accent);
            b.AddBox(new Vector3(0f, 0.38f, -1.46f), new Vector3(0.10f, 0.44f, 0.26f), secondary, secondary);
            MarkPart(0, PartFuselage);

            // Navigation / anti-collision strobes
            int sL = b.VertexCount;
            b.AddBox(new Vector3(-0.36f, 0.16f, 0.04f), new Vector3(0.08f, 0.08f, 0.10f), strobeL, strobeL);
            MarkPart(sL, PartStrobeL);

            int sR = b.VertexCount;
            b.AddBox(new Vector3(0.0f, 0.62f, -1.46f), new Vector3(0.10f, 0.08f, 0.10f), strobeR, strobeR);
            MarkPart(sR, PartStrobeR);

            // 4-blade main rotor with yellow warning tips
            Vector3 mainPivot = new Vector3(0f, 0.72f, 0.08f);
            pivots[PartMainRotor] = mainPivot;
            int mainStart = b.VertexCount;
            b.AddBox(mainPivot, new Vector3(0.16f, 0.07f, 0.16f), Chrome, RotorDark);
            b.AddBox(mainPivot, new Vector3(2.58f, 0.03f, 0.11f), RotorDark, RotorDark);
            b.AddBox(mainPivot, new Vector3(0.11f, 0.03f, 2.58f), RotorDark, RotorDark);
            b.AddBox(mainPivot + new Vector3(-1.38f, 0f, 0f), new Vector3(0.22f, 0.035f, 0.115f), RotorTipYellow, RotorTipYellow);
            b.AddBox(mainPivot + new Vector3(1.38f, 0f, 0f), new Vector3(0.22f, 0.035f, 0.115f), RotorTipYellow, RotorTipYellow);
            b.AddBox(mainPivot + new Vector3(0f, 0f, -1.38f), new Vector3(0.115f, 0.035f, 0.22f), RotorTipYellow, RotorTipYellow);
            b.AddBox(mainPivot + new Vector3(0f, 0f, 1.38f), new Vector3(0.115f, 0.035f, 0.22f), RotorTipYellow, RotorTipYellow);
            MarkPart(mainStart, PartMainRotor);

            // Tail rotor spinning on +X plane
            Vector3 tailPivot = new Vector3(0.11f, 0.44f, -1.46f);
            pivots[PartTailRotor] = tailPivot;
            int tailStart = b.VertexCount;
            b.AddBox(tailPivot, new Vector3(0.06f, 0.08f, 0.08f), Chrome, Chrome);
            b.AddBox(tailPivot, new Vector3(0.035f, 0.56f, 0.07f), RotorDark, RotorDark);
            b.AddBox(tailPivot, new Vector3(0.035f, 0.07f, 0.56f), RotorDark, RotorDark);
            b.AddBox(tailPivot + new Vector3(0f, 0.28f, 0f), new Vector3(0.04f, 0.09f, 0.075f), RotorTipYellow, RotorTipYellow);
            b.AddBox(tailPivot + new Vector3(0f, -0.28f, 0f), new Vector3(0.04f, 0.09f, 0.075f), RotorTipYellow, RotorTipYellow);
            MarkPart(tailStart, PartTailRotor);

            var mesh = new Mesh();
            b.ApplyTo(mesh);
            Vector3[] verts = mesh.vertices;
            Vector3[] norms = mesh.normals;
            while (parts.Count < verts.Length) parts.Add(PartFuselage);
            byte[] partArray = parts.ToArray();

            // Measure unscaled fuselage bounds (excluding spinning blades) and total height.
            float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
            float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
            float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                if (v.y < minY) minY = v.y;
                if (v.y > maxY) maxY = v.y;
                byte pid = partArray[i];
                if (pid == PartMainRotor || pid == PartTailRotor) continue;
                if (v.x < minX) minX = v.x;
                if (v.x > maxX) maxX = v.x;
                if (v.z < minZ) minZ = v.z;
                if (v.z > maxZ) maxZ = v.z;
            }

            VehicleDimensions real = VehicleScaleCatalog.Get(VehicleModelKind.Helicopter);
            VehicleScaleCatalog.ComputeNonUniformScale(
                real.Width, real.Height, real.Length,
                maxX - minX, maxY - minY, maxZ - minZ,
                out float sx, out float sy, out float sz);
            var bodyScale = new Vector3(sx, sy, sz);
            var invBodyScale = new Vector3(1f / sx, 1f / sy, 1f / sz);

            // Keep spinning main rotor circular (~10.5m diameter, fits rooftop helipads cleanly)
            // and tail rotor circular around X.
            const float mainRotorHorizontalScale = 3.52f;
            var mainRotorScale = new Vector3(mainRotorHorizontalScale, sy, mainRotorHorizontalScale);
            var invMainRotorScale = new Vector3(1f / mainRotorHorizontalScale, 1f / sy, 1f / mainRotorHorizontalScale);
            var tailRotorScale = new Vector3(sx, sy, sy);
            var invTailRotorScale = new Vector3(1f / sx, 1f / sy, 1f / sy);

            Vector3 rawMainPivot = pivots[PartMainRotor];
            Vector3 rawTailPivot = pivots[PartTailRotor];
            Vector3 scaledMainPivot = Vector3.Scale(rawMainPivot, bodyScale);
            Vector3 scaledTailPivot = Vector3.Scale(rawTailPivot, bodyScale);

            // Align skids bottom flush with -SkidClearance so helipad resting height is exact.
            float yShift = -minY * sy - SkidClearance;
            scaledMainPivot.y += yShift;
            scaledTailPivot.y += yShift;
            pivots[PartMainRotor] = scaledMainPivot;
            pivots[PartTailRotor] = scaledTailPivot;

            for (int i = 0; i < verts.Length; i++)
            {
                byte pid = partArray[i];
                if (pid == PartMainRotor)
                {
                    verts[i] = scaledMainPivot + Vector3.Scale(verts[i] - rawMainPivot, mainRotorScale);
                    norms[i] = Vector3.Scale(norms[i], invMainRotorScale).normalized;
                }
                else if (pid == PartTailRotor)
                {
                    verts[i] = scaledTailPivot + Vector3.Scale(verts[i] - rawTailPivot, tailRotorScale);
                    norms[i] = Vector3.Scale(norms[i], invTailRotorScale).normalized;
                }
                else
                {
                    Vector3 scaled = Vector3.Scale(verts[i], bodyScale);
                    scaled.y += yShift;
                    verts[i] = scaled;
                    norms[i] = Vector3.Scale(norms[i], invBodyScale).normalized;
                }
            }

            var tpl = new HeliTemplate
            {
                Vertices = verts,
                Normals = norms,
                Colors = mesh.colors32,
                Triangles = mesh.triangles,
                PartIds = partArray,
                PartPivots = pivots,
                CruiseSpeed = speed,
                StrobeLeftColor = strobeL,
                StrobeRightColor = strobeR
            };
            UnityEngine.Object.Destroy(mesh);
            return tpl;
        }

        public void Dispose()
        {
            _buildings.BuildingChanged -= OnBuildingChanged;
            _waterVfx.Dispose();
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_go != null) UnityEngine.Object.Destroy(_go);
        }
    }
}
