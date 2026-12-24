using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace XCity.V2
{
    // Presented by the V2 world owner. No GameObject or material per road vehicle.
    internal sealed class VehicleRendererV2 : IDisposable
    {
        private const int MaxBatchSize = 1023;
        private const MeshUpdateFlags DynamicMeshFlags =
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
        private static readonly Bounds CityBounds = new Bounds(
            new Vector3(MapGenerator.Size * 2f, 224f, MapGenerator.Size * 2f),
            new Vector3(MapGenerator.Size * 4f, 576f, MapGenerator.Size * 4f));
        private static readonly int InstanceStrobePropId = Shader.PropertyToID("_InstanceStrobe");

        private static bool _warnedMissingInstancedMaterial;

        private sealed class TemplateBatch
        {
            public readonly bool Flashing;
            public readonly Mesh Mesh;
            public readonly List<Matrix4x4> Matrices = new List<Matrix4x4>(64);

            public TemplateBatch(bool flashing, Mesh mesh)
            {
                Flashing = flashing;
                Mesh = mesh;
            }
        }

        private const float ApproachDistance = 108f, ApproachDuration = 3.2f, DepartureSpeed = 29f;
        private static readonly int FadePropId = Shader.PropertyToID("_XCityFade");

        private struct GateVehicle
        {
            public VehicleAgent Agent;
            public RoadRibbonRenderer.OutsideHighway Road;
            public float Offset, StartTime;
        }

        private readonly VehicleSimulationV2 _simulation;
        private readonly RoadRibbonRenderer _roads;
        private readonly Dictionary<EntityId, GateVehicle> _entering = new Dictionary<EntityId, GateVehicle>(64);
        private readonly List<EntityId> _finishedEntries = new List<EntityId>(64);
        private readonly GateVehicle[] _departing = new GateVehicle[128];
        private readonly MaterialPropertyBlock _gateProps = new MaterialPropertyBlock();
        private int _departureCursor;
        private float _outsideTime;
        private readonly GameObject _root, _cabin, _headlights;
        private readonly Mesh _fleet, _headlightMesh;
        private readonly MeshRenderer _fleetRenderer;
        private readonly MeshFilter _interior;
        private readonly Material _paint, _interiorMaterial, _headlightMaterial;
        private readonly List<Vector3> _beamPositions = new List<Vector3>();
        private readonly List<Color32> _beamColors = new List<Color32>();
        private readonly List<int> _beamTriangles = new List<int>();
        private readonly Dictionary<DriverCabinKind, Mesh> _cabins = new Dictionary<DriverCabinKind, Mesh>();
        private readonly Dictionary<(VehicleTemplate, bool), TemplateBatch> _batches = new Dictionary<(VehicleTemplate, bool), TemplateBatch>();
        private readonly List<TemplateBatch> _batchList = new List<TemplateBatch>(16);
        private readonly Matrix4x4[] _drawMatrices = new Matrix4x4[MaxBatchSize];
        private readonly MaterialPropertyBlock _strobeProps = new MaterialPropertyBlock();
        private readonly List<Vector3> _positions = new List<Vector3>(), _normals = new List<Vector3>();
        private readonly List<Color32> _colors = new List<Color32>();
        private readonly List<int> _triangles = new List<int>();
        private const int SpeedCacheSize = 4096;
        private readonly int[] _speedIds = new int[SpeedCacheSize];
        private readonly float[] _prevSpeeds = new float[SpeedCacheSize];
        private readonly float[] _brakeHold = new float[SpeedCacheSize];
        private EntityId _driver;
        private int _version = -1;
        private int _lastBeamVertexCount = -1;
        private int _lastCpuDrawnCount = -1;
        internal int LastRenderedCount { get; private set; }

        internal VehicleRendererV2(VehicleSimulationV2 simulation, Transform parent, RoadRibbonRenderer roads = null)
        {
            for (int i = 0; i < SpeedCacheSize; i++) _speedIds[i] = -1;
            _simulation = simulation;
            _roads = roads;
            if (roads != null)
            {
                simulation.EnteredGate += EnteredGate;
                simulation.ExitedGate += ExitedGate;
            }
            _root = new GameObject("V2 vehicles");
            _root.transform.SetParent(parent, false);
            _fleet = new Mesh { name = "V2 fleet", indexFormat = IndexFormat.UInt32 };
            _fleet.MarkDynamic();
            _fleet.bounds = CityBounds;
            _root.AddComponent<MeshFilter>().sharedMesh = _fleet;
            // Strip Unused needs the Resources material to retain the INSTANCING_ON variant in player builds.
            var instanced = Resources.Load<Material>("XCityVertexColorInstanced");
            if (instanced != null)
                _paint = new Material(instanced);
            else
            {
                if (!_warnedMissingInstancedMaterial)
                {
                    Debug.LogWarning("Missing Resources/XCityVertexColorInstanced.mat. Player builds may strip GPU instancing.");
                    _warnedMissingInstancedMaterial = true;
                }
                _paint = new Material(Resources.Load<Shader>("XCityVertexColor"));
            }
            _paint.enableInstancing = true;
            _fleetRenderer = _root.AddComponent<MeshRenderer>();
            _fleetRenderer.sharedMaterial = _paint;
            _fleetRenderer.enabled = !SystemInfo.supportsInstancing;
            _cabin = new GameObject("Driver cabin");
            _cabin.transform.SetParent(_root.transform, false);
            _interior = _cabin.AddComponent<MeshFilter>();
            _interiorMaterial = new Material(Resources.Load<Shader>("XCityVehicleInterior"));
            _cabin.AddComponent<MeshRenderer>().sharedMaterial = _interiorMaterial;
            _cabin.SetActive(false);
            _headlights = new GameObject("V2 vehicle headlights");
            _headlights.transform.SetParent(_root.transform, false);
            _headlightMesh = new Mesh { name = "V2 vehicle headlights", indexFormat = IndexFormat.UInt32 };
            _headlightMesh.MarkDynamic();
            _headlightMesh.bounds = CityBounds;
            _headlights.AddComponent<MeshFilter>().sharedMesh = _headlightMesh;
            Shader glow = Resources.Load<Shader>("XCityGlow");
            _headlightMaterial = new Material(glow ?? Shader.Find("Sprites/Default") ?? Resources.Load<Shader>("XCityVertexColor"));
            if (glow != null) _headlightMaterial.SetFloat("_XCityHeadlightBeam", 1f);
            var beamRenderer = _headlights.AddComponent<MeshRenderer>();
            beamRenderer.sharedMaterial = _headlightMaterial;
            beamRenderer.shadowCastingMode = ShadowCastingMode.Off;
            beamRenderer.receiveShadows = false;
            _headlights.SetActive(false);
        }

        // Cabin meshes are authored in camera space, like the V1 driver view.
        internal void SetDriverView(EntityId vehicle, Transform camera)
        {
            _driver = camera == null ? default : vehicle;
            _cabin.transform.SetParent(camera == null ? _root.transform : camera, false);
            _cabin.transform.localPosition = Vector3.zero;
            _cabin.transform.localRotation = Quaternion.identity;
            _version = -1;
        }

        private static VehicleTemplate Template(VehicleAgent vehicle) => vehicle.Role switch
        {
            VehicleRole.Car => VehicleMeshFactory.ResidentVehicle(vehicle.VisualVariant, vehicle.Id.Index),
            VehicleRole.Bus => VehicleMeshFactory.BusVariant(vehicle.VisualVariant),
            VehicleRole.Tram => VehicleMeshFactory.Tram(vehicle.VisualVariant),
            VehicleRole.Garbage => VehicleMeshFactory.GarbageTruck,
            VehicleRole.Hearse => VehicleMeshFactory.Hearse,
            VehicleRole.Freight => VehicleMeshFactory.FreightVehicle(vehicle.VisualVariant, vehicle.Id.Index),
            VehicleRole.OutsideTraffic when vehicle.VisualVariant == VehicleScaleCatalog.OutsideCoachVariant =>
                VehicleMeshFactory.IntercityCoach(vehicle.Id.Index),
            VehicleRole.Emergency => VehicleMeshFactory.PreviewDriverCabinTemplate((EmergencyServiceV2)vehicle.VisualVariant switch
            {
                EmergencyServiceV2.Fire => DriverCabinKind.FireEngine,
                EmergencyServiceV2.Medical => DriverCabinKind.Ambulance,
                _ => DriverCabinKind.Police
            }),
            _ => VehicleMeshFactory.ParkedCar(vehicle.VisualVariant)
        };

        private TemplateBatch GetOrCreateBatch(VehicleTemplate template, bool flashing = false)
        {
            if (_batches.TryGetValue((template, flashing), out var batch)) return batch;
            var mesh = new Mesh { name = template.DisplayName ?? "V2 vehicle template" };
            mesh.vertices = template.Vertices;
            mesh.normals = template.Normals;
            mesh.colors32 = template.Colors;
            if (template.HasEmergencyLights)
            {
                var uvs = new Vector2[template.Vertices.Length];
                for (int v = 0; v < template.PartIds.Length; v++)
                {
                    byte part = template.PartIds[v];
                    if (part == VehicleMeshFactory.PartStrobeL) uvs[v] = new Vector2(1f, 0f);
                    else if (part == VehicleMeshFactory.PartStrobeR) uvs[v] = new Vector2(2f, 0f);
                }
                mesh.SetUVs(1, uvs);
            }
            mesh.triangles = template.Triangles;
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            batch = new TemplateBatch(flashing, mesh);
            _batches.Add((template, flashing), batch);
            _batchList.Add(batch);
            return batch;
        }

        private void AddHeadlightBeam(Vector3 origin, Quaternion rotation, VehicleTemplate model, Color32 beamNear, Color32 beamFar)
        {
            Vector3 fwd = rotation * Vector3.forward;
            Vector3 right = rotation * Vector3.right;
            float front = model.RealLength * .5f + .1f;
            float reach = front + (model.IsTwoWheeler ? 4.8f : 6.5f);
            float lens = model.RealWidth * (model.IsTwoWheeler ? .22f : .38f);
            float spread = lens + (model.IsTwoWheeler ? .62f : .85f);
            Vector3 yOff = Vector3.up * .22f;
            int b0 = _beamPositions.Count;
            _beamPositions.Add(origin + yOff + fwd * front - right * lens);
            _beamPositions.Add(origin + yOff + fwd * front + right * lens);
            _beamPositions.Add(origin + yOff + fwd * reach + right * spread);
            _beamPositions.Add(origin + yOff + fwd * reach - right * spread);
            _beamColors.Add(beamNear); _beamColors.Add(beamNear);
            _beamColors.Add(beamFar); _beamColors.Add(beamFar);
            _beamTriangles.Add(b0); _beamTriangles.Add(b0 + 2); _beamTriangles.Add(b0 + 1);
            _beamTriangles.Add(b0); _beamTriangles.Add(b0 + 3); _beamTriangles.Add(b0 + 2);
        }

        private bool IsBraking(in VehicleAgent vehicle, float dt)
        {
            if (vehicle.Parked) return false;
            int id = vehicle.Id.Index;
            int slot = id & (SpeedCacheSize - 1);
            float hold = 0f;
            if (_speedIds[slot] == id)
            {
                float prev = _prevSpeeds[slot];
                hold = Mathf.Max(0f, _brakeHold[slot] - dt);
                if (vehicle.Speed < prev - 0.08f)
                    hold = 0.25f;
                else if (vehicle.Speed > prev + 0.08f)
                    hold = 0f;
            }
            else
            {
                _speedIds[slot] = id;
            }
            _prevSpeeds[slot] = vehicle.Speed;
            _brakeHold[slot] = hold;
            return vehicle.Speed < 0.45f || hold > 0f;
        }

        private void AddBrakeLights(Vector3 origin, Quaternion rotation, VehicleTemplate model, float night)
        {
            Vector3 fwd = rotation * Vector3.forward;
            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;
            float rear = model.RealLength * 0.5f + 0.04f;
            float lightY = Mathf.Clamp(model.RealHeight * 0.36f, 0.42f, 1.05f);
            Vector3 rearCenter = origin - fwd * rear + up * lightY;

            var core = new Color32(255, 22, 18, 245);
            if (model.IsTwoWheeler)
            {
                AddBrakeQuad(rearCenter, right * 0.11f, up * 0.08f, core);
            }
            else
            {
                float xOff = model.RealWidth * 0.32f;
                Vector3 hw = right * 0.15f;
                Vector3 hh = up * 0.09f;
                AddBrakeQuad(rearCenter - right * xOff, hw, hh, core);
                AddBrakeQuad(rearCenter + right * xOff, hw, hh, core);
            }

            // Soft red rear glow apron on the road behind braking/stopped vehicles
            byte glowAlpha = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(78f, 155f, night)), 0, 255);
            var glowNear = new Color32(255, 20, 14, glowAlpha);
            var glowFar = new Color32(255, 20, 14, 0);
            float lens = model.RealWidth * (model.IsTwoWheeler ? 0.22f : 0.40f);
            float reach = rear + (model.IsTwoWheeler ? 0.9f : 1.4f);
            float spread = lens + (model.IsTwoWheeler ? 0.22f : 0.35f);
            Vector3 yOff = Vector3.up * 0.18f;
            int b0 = _beamPositions.Count;
            _beamPositions.Add(origin + yOff - fwd * rear - right * lens);
            _beamPositions.Add(origin + yOff - fwd * rear + right * lens);
            _beamPositions.Add(origin + yOff - fwd * reach + right * spread);
            _beamPositions.Add(origin + yOff - fwd * reach - right * spread);
            _beamColors.Add(glowNear); _beamColors.Add(glowNear);
            _beamColors.Add(glowFar); _beamColors.Add(glowFar);
            _beamTriangles.Add(b0); _beamTriangles.Add(b0 + 1); _beamTriangles.Add(b0 + 2);
            _beamTriangles.Add(b0); _beamTriangles.Add(b0 + 2); _beamTriangles.Add(b0 + 3);
        }

        private void AddBrakeQuad(Vector3 center, Vector3 halfW, Vector3 halfH, Color32 color)
        {
            int b0 = _beamPositions.Count;
            _beamPositions.Add(center - halfW - halfH);
            _beamPositions.Add(center + halfW - halfH);
            _beamPositions.Add(center + halfW + halfH);
            _beamPositions.Add(center - halfW + halfH);
            _beamColors.Add(color); _beamColors.Add(color);
            _beamColors.Add(color); _beamColors.Add(color);
            _beamTriangles.Add(b0); _beamTriangles.Add(b0 + 1); _beamTriangles.Add(b0 + 2);
            _beamTriangles.Add(b0); _beamTriangles.Add(b0 + 2); _beamTriangles.Add(b0 + 3);
        }

        private void UpdateHeadlightsAndCabin(bool driverVisible)
        {
            if (_cabin.activeSelf != driverVisible) _cabin.SetActive(driverVisible);
            bool showBeams = _beamPositions.Count > 0;
            if (_headlights.activeSelf != showBeams) _headlights.SetActive(showBeams);
            if (!showBeams) return;
            bool beamDirty = _beamPositions.Count != _lastBeamVertexCount;
            if (beamDirty) _headlightMesh.Clear();
            _headlightMesh.SetVertices(_beamPositions, 0, _beamPositions.Count, DynamicMeshFlags);
            _headlightMesh.SetColors(_beamColors, 0, _beamColors.Count, DynamicMeshFlags);
            if (beamDirty)
            {
                _headlightMesh.SetTriangles(_beamTriangles, 0, false);
                _headlightMesh.bounds = CityBounds;
                _lastBeamVertexCount = _beamPositions.Count;
            }
        }

        private void EnteredGate(VehicleAgent agent, EdgeLane lane)
        {
            if (_entering.Count >= 64 || !_roads.TryOutsideHighway(lane.FromNode, lane.EdgeId, out var road)) return;
            _entering[agent.Id] = new GateVehicle { Agent = agent, Road = road,
                Offset = lane.LateralOffset * road.OffsetSign, StartTime = _outsideTime };
        }

        private void ExitedGate(VehicleAgent agent, EdgeLane lane)
        {
            _entering.Remove(agent.Id);
            if (!_roads.TryOutsideHighway(lane.ToNode, lane.EdgeId, out var road)) return;
            _departing[_departureCursor] = new GateVehicle { Agent = agent, Road = road,
                Offset = lane.LateralOffset * road.OffsetSign, StartTime = _outsideTime };
            _departureCursor = (_departureCursor + 1) % _departing.Length;
        }

        private void DrawGateVehicles()
        {
            _finishedEntries.Clear();
            foreach (var pair in _entering)
            {
                var arrival = pair.Value;
                float age = _outsideTime - arrival.StartTime;
                if (age >= ApproachDuration || !_simulation.SampleVehiclePose(pair.Key, out var live, out var tangent, out _))
                {
                    _finishedEntries.Add(pair.Key);
                    continue;
                }
                float progress = age / ApproachDuration;
                float distance = ApproachDistance * Mathf.Max(0, 1 - progress * 1.55f);
                arrival.Road.Sample(distance, arrival.Offset, out var p, out var f);
                float handoff = Mathf.SmoothStep(0, 1, (progress - .52f) / .48f);
                DrawGateVehicle(arrival.Agent, Vector3.Lerp(p, RoadRibbonRenderer.Vector(live), handoff),
                    Vector3.Lerp(-f, RoadRibbonRenderer.Vector(tangent), handoff), Mathf.Clamp01(progress * 7));
            }
            foreach (var id in _finishedEntries) _entering.Remove(id);

            for (int i = 0; i < _departing.Length; i++)
            {
                var departure = _departing[i];
                if (departure.Road == null) continue;
                float distance = (_outsideTime - departure.StartTime) * DepartureSpeed;
                if (distance >= RoadRibbonRenderer.OutsideHighwayLength)
                {
                    _departing[i] = default;
                    continue;
                }
                departure.Road.Sample(distance, departure.Offset, out var position, out var forward);
                float fade = Mathf.Clamp01((RoadRibbonRenderer.OutsideHighwayLength - distance) / 180f);
                DrawGateVehicle(departure.Agent, position, forward, fade);
            }
        }

        private void DrawGateVehicle(VehicleAgent agent, Vector3 position, Vector3 forward, float fade)
        {
            if (fade <= 0 || forward.sqrMagnitude < .001f) return;
            var model = Template(agent);
            var batch = GetOrCreateBatch(model);
            var matrix = Matrix4x4.TRS(position, Quaternion.LookRotation(forward), model.RealScale);
            if (SystemInfo.supportsInstancing && fade >= .999f)
            {
                batch.Matrices.Add(matrix);
                return;
            }
            _gateProps.SetFloat(FadePropId, fade);
            Graphics.DrawMesh(batch.Mesh, matrix, _paint, 0, null, 0, _gateProps,
                ShadowCastingMode.Off, false);
        }

        internal void Update() => Update(Vector3.zero, 0f, 0, 3);

        internal void Update(Vector3 focusPoint, float cameraDistance, int population, int graphicsLevel = 2, float detailScale = 1f)
        {
            if (!_simulation.IsCurrent)
            {
                _fleet.Clear();
                _fleet.bounds = CityBounds;
                _cabin.SetActive(false);
                _headlights.SetActive(false);
                _version = -1;
                _lastCpuDrawnCount = -1;
                LastRenderedCount = 0;
                return;
            }

            var budget = AdaptiveAgentBudget.Evaluate(cameraDistance, population, _simulation.Count, 0, graphicsLevel, detailScale);
            bool useBudget = cameraDistance > 0f;
            float dt = Time.deltaTime;
            if (_roads != null) _outsideTime += dt;
            float night = Shader.GetGlobalFloat("_XCityNight");
            bool drawLights = !useBudget || budget.DrawVehicleLights;
            bool beamsOn = drawLights && night > 0.35f;
            _beamPositions.Clear(); _beamColors.Clear(); _beamTriangles.Clear();
            byte beamAlpha = (byte)Mathf.Clamp(Mathf.RoundToInt((night - 0.35f) / 0.65f * 135f), 0, 135);
            var beamNear = new Color32(255, 246, 200, beamAlpha);
            var beamFar = new Color32(255, 246, 200, 0);
            bool driverVisible = false;
            int flash = (int)(Time.time * 6) & 1;

            if (SystemInfo.supportsInstancing)
            {
                if (_fleetRenderer.enabled) _fleetRenderer.enabled = false;
                for (int b = 0; b < _batchList.Count; b++)
                    _batchList[b].Matrices.Clear();
                if (_roads != null) DrawGateVehicles();

                int drawnVehicles = 0;
                int totalVehicles = _simulation.Count;
                for (int i = 0; i < totalVehicles; i++)
                {
                    var vehicle = _simulation.GetVehicle(i);
                    if (!vehicle.Active || vehicle.ConcealedInParking || _entering.ContainsKey(vehicle.Id) || !_simulation.SampleVehiclePose(vehicle.Id, out var pos, out var forward, out _)) continue;
                    if (vehicle.Id == _driver)
                    {
                        var driverModel = Template(vehicle);
                        if (!_cabins.TryGetValue(driverModel.DriverCabin, out var mesh))
                            _cabins.Add(driverModel.DriverCabin, mesh = DriverCabinMeshFactory.Build(driverModel.DriverCabin));
                        _interior.sharedMesh = mesh;
                        driverVisible = true;
                        continue;
                    }
                    if (useBudget)
                    {
                        int stride = vehicle.Role == VehicleRole.Emergency ? 1 : budget.VehicleSampleStride;
                        if (!AdaptiveAgentBudget.ShouldRenderAgent(
                            vehicle.Id.Index,
                            pos.X - focusPoint.x,
                            pos.Z - focusPoint.z,
                            budget.VehicleCullDistanceSq,
                            stride,
                            drawnVehicles,
                            budget.MaxVisibleVehicles))
                            continue;
                    }
                    var model = Template(vehicle);
                    var dimensions = model.RealScale;
                    var rotation = Quaternion.LookRotation(RoadRibbonRenderer.Vector(forward));
                    var origin = RoadRibbonRenderer.Vector(pos);
                    GetOrCreateBatch(model, vehicle.HasPriority).Matrices.Add(Matrix4x4.TRS(origin, rotation, dimensions));
                    drawnVehicles++;
                    if (beamsOn && !vehicle.Parked)
                        AddHeadlightBeam(origin, rotation, model, beamNear, beamFar);
                    if (drawLights && IsBraking(in vehicle, dt))
                        AddBrakeLights(origin, rotation, model, night);
                }
                LastRenderedCount = drawnVehicles;

                UpdateHeadlightsAndCabin(driverVisible);

                for (int b = 0; b < _batchList.Count; b++)
                {
                    var batch = _batchList[b];
                    int total = batch.Matrices.Count;
                    if (total == 0) continue;
                    MaterialPropertyBlock props = null;
                    if (batch.Flashing)
                    {
                        _strobeProps.SetFloat(InstanceStrobePropId, flash == 0 ? 1f : 2f);
                        props = _strobeProps;
                    }
                    int offset = 0;
                    while (offset < total)
                    {
                        int count = Math.Min(MaxBatchSize, total - offset);
                        batch.Matrices.CopyTo(offset, _drawMatrices, 0, count);
                        Graphics.DrawMeshInstanced(batch.Mesh, 0, _paint, _drawMatrices, count, props, ShadowCastingMode.Off, false);
                        offset += count;
                    }
                }
                _version = _simulation.FleetVersion;
                return;
            }

            if (!_fleetRenderer.enabled) _fleetRenderer.enabled = true;
            if (_roads != null) DrawGateVehicles();
            // The CPU fallback also changes topology when an approach takes over a live car,
            // hands it back, or adaptive culling changes the active subset.
            bool dirty = _version != _simulation.FleetVersion || _entering.Count != 0 || _finishedEntries.Count != 0 || useBudget;
            if (dirty) { _triangles.Clear(); _fleet.Clear(); }
            _positions.Clear(); _normals.Clear(); _colors.Clear();
            int cpuDrawn = 0;
            int cpuTotal = _simulation.Count;
            for (int i = 0; i < cpuTotal; i++)
            {
                var vehicle = _simulation.GetVehicle(i);
                if (!vehicle.Active || vehicle.ConcealedInParking || _entering.ContainsKey(vehicle.Id) || !_simulation.SampleVehiclePose(vehicle.Id, out var pos, out var forward, out _)) continue;
                if (vehicle.Id == _driver)
                {
                    var driverModel = Template(vehicle);
                    if (!_cabins.TryGetValue(driverModel.DriverCabin, out var mesh))
                        _cabins.Add(driverModel.DriverCabin, mesh = DriverCabinMeshFactory.Build(driverModel.DriverCabin));
                    _interior.sharedMesh = mesh;
                    driverVisible = true;
                    continue;
                }
                if (useBudget)
                {
                    int stride = vehicle.Role == VehicleRole.Emergency ? 1 : budget.VehicleSampleStride;
                    if (!AdaptiveAgentBudget.ShouldRenderAgent(
                        vehicle.Id.Index,
                        pos.X - focusPoint.x,
                        pos.Z - focusPoint.z,
                        budget.VehicleCullDistanceSq,
                        stride,
                        cpuDrawn,
                        budget.MaxVisibleVehicles))
                        continue;
                }
                var model = Template(vehicle);
                int first = _positions.Count;
                if (dirty)
                {
                    var tris = model.Triangles;
                    for (int t = 0; t < tris.Length; t++) _triangles.Add(first + tris[t]);
                }
                var dimensions = model.RealScale;
                var inverse = new Vector3(1f / dimensions.x, 1f / dimensions.y, 1f / dimensions.z);
                var rotation = Quaternion.LookRotation(RoadRibbonRenderer.Vector(forward));
                var origin = RoadRibbonRenderer.Vector(pos);
                var spin = Quaternion.AngleAxis(vehicle.Travelled * Mathf.Rad2Deg / (model.WheelRadius * dimensions.z), Vector3.right);
                for (int v = 0; v < model.Vertices.Length; v++)
                {
                    byte part = model.PartIds[v];
                    var point = model.Vertices[v]; var normal = model.Normals[v]; var color = model.Colors[v];
                    if (part >= VehicleMeshFactory.PartWheelFL && part <= VehicleMeshFactory.PartWheelRR ||
                        part == VehicleMeshFactory.PartWheelML || part == VehicleMeshFactory.PartWheelMR ||
                        part >= VehicleMeshFactory.PartTrailerWheelFL)
                    {
                        var pivot = model.PartPivots[part];
                        point = pivot + spin * (point - pivot);
                        normal = spin * normal;
                    }
                    if (vehicle.HasPriority && part == VehicleMeshFactory.PartStrobeL && flash == 0) color = model.StrobeLeftColor;
                    if (vehicle.HasPriority && part == VehicleMeshFactory.PartStrobeR && flash == 1) color = model.StrobeRightColor;
                    _positions.Add(origin + rotation * Vector3.Scale(point, dimensions));
                    _normals.Add(rotation * Vector3.Scale(normal, inverse).normalized);
                    _colors.Add(color);
                }
                cpuDrawn++;
                if (beamsOn && !vehicle.Parked)
                    AddHeadlightBeam(origin, rotation, model, beamNear, beamFar);
                if (drawLights && IsBraking(in vehicle, dt))
                    AddBrakeLights(origin, rotation, model, night);
            }
            LastRenderedCount = cpuDrawn;
            _lastCpuDrawnCount = cpuDrawn;
            UpdateHeadlightsAndCabin(driverVisible);
            _fleet.SetVertices(_positions, 0, _positions.Count, DynamicMeshFlags);
            _fleet.SetNormals(_normals, 0, _normals.Count, DynamicMeshFlags);
            _fleet.SetColors(_colors, 0, _colors.Count, DynamicMeshFlags);
            if (dirty)
            {
                _fleet.SetTriangles(_triangles, 0, false);
                _fleet.bounds = CityBounds;
            }
            _version = _simulation.FleetVersion;
        }

        public void Dispose()
        {
            if (_roads != null)
            {
                _simulation.EnteredGate -= EnteredGate;
                _simulation.ExitedGate -= ExitedGate;
            }
            for (int b = 0; b < _batchList.Count; b++) Object.Destroy(_batchList[b].Mesh);
            _batchList.Clear();
            _batches.Clear();
            foreach (var mesh in _cabins.Values) Object.Destroy(mesh);
            Object.Destroy(_cabin); Object.Destroy(_fleet); Object.Destroy(_paint);
            Object.Destroy(_interiorMaterial); Object.Destroy(_headlightMesh);
            Object.Destroy(_headlightMaterial); Object.Destroy(_headlights); Object.Destroy(_root);
        }
    }
}
