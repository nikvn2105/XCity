using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed partial class WatercraftSystem : IDisposable
    {
        private const int MaxVessels = 10;
        private const float WaterY = BridgeProfile.WaterSurface;

        private const byte PartHull = 0;
        private const byte PartWake = 1;
        private const byte PartStrobe = 2;
        private const byte PartCargoLift = 3;

        private enum VesselKind
        {
            CargoShip,
            Ferry,
            Tugboat,
            CoastGuard,
            Yacht,
            SuperContainer
        }

        private sealed class VesselTemplate
        {
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public Color32[] Colors;
            public int[] Triangles;
            public byte[] PartIds;
            public VesselKind Kind;
            public string DisplayName;
            public float Speed;
            public float Radius;
            public float Length;
            public Color32 StrobeColor;
        }

        private struct ChannelGate
        {
            public Vector3 Center;
            public RoadConnections BridgeAxis;
        }

        private sealed class Vessel
        {
            public int Id; // stable handle for camera follow; list indices shift when vessels leave
            public Vector3 Start;
            public Vector3 End;
            public Vector3 Position;
            public float Progress;
            public float Distance;
            public float PauseTimer;
            public float Yaw;
            public float CurrentSpeed;
            public float Phase;
            public bool ChannelRunner;
            public VesselTemplate Template;
            public int MarineAnchor = -1;
            public FerryRoute Ferry;
            public int[] FerryPath;
            public int PathIndex, PathStep;
            public Vector3 Dock, Approach, Offshore, Crane;
            public int ApproachSide, Visit;
            public bool Returning;
            public float DockYaw;
            public Vessel Escort;
            public PortCargoTransfer CargoTransfer;
            public PortStackerPath ForkliftPath;
            public bool CargoHandled;
            public bool Managed => MarineAnchor >= 0 || Ferry != null;
        }

        private static readonly Color32 WakeFoam = new Color32(232, 246, 252, 255);
        private static readonly Color32 GlassDark = new Color32(36, 54, 72, 0);
        private static readonly Color32 NavGlowWhite = new Color32(246, 250, 255, 0);
        private static readonly Color32 StrobeDim = new Color32(42, 42, 48, 255);

        private static VesselTemplate[] _templates;

        private readonly CitySimulation _city;
        private readonly float _cellSize;
        private readonly System.Random _rng = new System.Random(4242);
        private readonly List<Vessel> _vessels = new List<Vessel>(MaxVessels);
        private readonly List<Vector3> _openWater = new List<Vector3>(256);
        private readonly List<Vector3> _harborBerths = new List<Vector3>(8);
        private readonly List<ChannelGate> _channelGates = new List<ChannelGate>(8);

        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private readonly Bounds _mapBounds;

        private Vector3[] _renderVertices = Array.Empty<Vector3>();
        private Vector3[] _renderNormals = Array.Empty<Vector3>();
        private Color32[] _renderColors = Array.Empty<Color32>();
        private int[] _renderTriangles = Array.Empty<int>();

        private WorldView _view;
        private bool _hasView;
        private bool _waterDirty = true;
        private bool _topologyDirty = true;
        private int _lastRoadVersion = -1;
        private int _targetCount;
        private int _lastStrobeStep = -1;
        private float _time;

        public int ActiveCount => _vessels.Count;

        public WatercraftSystem(CitySimulation city, float cellSize, Material material, Transform parent)
        {
            _city = city;
            _cellSize = cellSize;
            _forkliftMaterial = material;

            float span = CitySimulation.GridSize * cellSize;
            _mapBounds = new Bounds(new Vector3(span * 0.5f, 0f, span * 0.5f), new Vector3(span, 12f, span));

            _mesh = new Mesh { name = "CityWatercraft" };
            _mesh.indexFormat = IndexFormat.UInt32;
            _mesh.MarkDynamic();

            _go = new GameObject("Watercraft");
            _go.transform.SetParent(parent, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer renderer = _go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;

            _city.CellChanged += OnCellChanged;
            _city.PortSeaHandoff += QueueForkliftHandoff;
        }

        private void OnCellChanged(int x, int z)
        {
            if (!_hasView || (x >= _view.MinX - 10 && x <= _view.MaxX + 10 && z >= _view.MinZ - 10 && z <= _view.MaxZ + 10))
                _waterDirty = true;
        }

        public void SetView(WorldView view)
        {
            if (_hasView && _view.SameAnchor(view)) return;
            _hasView = true;
            _view = view;
            _forkliftViewDirty = true;
            _waterDirty = true;
            TrimOutOfView();
        }

        public void SetVisible(bool visible)
        {
            if (_go.activeSelf != visible) _go.SetActive(visible);
        }

        public void Prewarm(float seconds)
        {
            if (!_hasView) SetView(new WorldView(CitySimulation.LegacyOffset + 16, CitySimulation.LegacyOffset + 16));
            RebuildWaterGraph();
            SyncFleet();

            const float step = 0.1f;
            int steps = Mathf.CeilToInt(seconds / step);
            for (int i = 0; i < steps; i++)
                Update(step);
        }

        public bool TryPickVessel(Ray ray, out int index, out float nearest)
        {
            index = -1;
            nearest = float.PositiveInfinity;
            for (int i = 0; i < _vessels.Count; i++)
            {
                Vessel v = _vessels[i];
                Quaternion rotation = Quaternion.Euler(0f, -v.Yaw, 0f);
                var localRay = new Ray(rotation * (ray.origin - v.Position), rotation * ray.direction);
                var bounds = new Bounds(Vector3.up, new Vector3(v.Template.Radius + 0.3f, 3.3f, v.Template.Length));
                if (bounds.IntersectRay(localRay, out float dist) && dist < nearest)
                {
                    nearest = dist;
                    index = i;
                }
            }
            return index >= 0;
        }

        private int _nextVesselId;

        public int VesselIdAt(int index) => index >= 0 && index < _vessels.Count ? _vessels[index].Id : 0;

        public bool TryGetVesselFocus(int id, out Vector3 worldPos, out string displayName)
        {
            foreach (Vessel v in _vessels)
            {
                if (v.Id != id) continue;
                worldPos = new Vector3(v.Position.x, WaterY + 0.6f, v.Position.z);
                displayName = v.Template.DisplayName;
                return true;
            }
            worldPos = default;
            displayName = null;
            return false;
        }

        public void Update(float dt)
        {
            SyncPortForklifts();
            if (dt <= 0f) return;
            _time += dt;

            int roadVersion = _city.Roads.Version;
            if (roadVersion != _lastRoadVersion)
            {
                _lastRoadVersion = roadVersion;
                _waterDirty = true;
            }

            if (_waterDirty)
            {
                RebuildWaterGraph();
                RefreshServiceVessels();
            }
            else if (_serviceFerryVersion != _city.FerryRouteVersion)
                RefreshServiceVessels();

            SyncFleet();
            if (_vessels.Count == 0)
            {
                FinishPortForklifts();
                if (_topologyDirty)
                {
                    _mesh.Clear();
                    _topologyDirty = false;
                }
                return;
            }

            for (int i = 0; i < _vessels.Count; i++)
                UpdateVessel(_vessels[i], dt);

            RenderFleet();
        }

        private void UpdateVessel(Vessel v, float dt)
        {
            if (v.Managed) { UpdateServiceVessel(v, dt); return; }
            if (v.PauseTimer > 0f)
            {
                v.PauseTimer -= dt;
                v.CurrentSpeed = Mathf.MoveTowards(v.CurrentSpeed, 0f, 3.5f * dt);
                if (v.PauseTimer <= 0f)
                    AssignNextLeg(v);
                return;
            }

            float targetSpeed = v.Template.Speed;
            v.CurrentSpeed = Mathf.MoveTowards(v.CurrentSpeed, targetSpeed, 2.5f * dt);

            float step = v.CurrentSpeed * dt / Mathf.Max(4f, v.Distance);
            v.Progress = Mathf.Clamp01(v.Progress + step);
            float t = v.Progress * v.Progress * (3f - 2f * v.Progress);
            v.Position = Vector3.Lerp(v.Start, v.End, t);

            Vector3 dir = v.End - v.Start;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f)
            {
                float targetYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                v.Yaw = Mathf.MoveTowardsAngle(v.Yaw, targetYaw, 85f * dt);
            }

            if (v.Progress >= 1f)
            {
                v.Position = v.End;
                v.PauseTimer = v.ChannelRunner ? 1.2f : 2.5f + (float)_rng.NextDouble() * 2.5f;
            }
        }

        private void TrimOutOfView()
        {
            int minX = Mathf.Max(0, _view.MinX - 12);
            int maxX = Mathf.Min(CitySimulation.GridSize - 1, _view.MaxX + 12);
            int minZ = Mathf.Max(0, _view.MinZ - 12);
            int maxZ = Mathf.Min(CitySimulation.GridSize - 1, _view.MaxZ + 12);
            for (int i = _vessels.Count - 1; i >= 0; i--)
            {
                Vector3 pos = _vessels[i].Position;
                int tx = Mathf.FloorToInt(pos.x / _cellSize);
                int tz = Mathf.FloorToInt(pos.z / _cellSize);
                if (tx < minX || tx > maxX || tz < minZ || tz > maxZ)
                {
                    _vessels.RemoveAt(i);
                    _topologyDirty = true;
                }
            }
        }

        private void RebuildWaterGraph()
        {
            _waterDirty = false;
            _openWater.Clear();
            _harborBerths.Clear();
            _channelGates.Clear();

            int minX = Mathf.Max(0, (_hasView ? _view.MinX : 0) - 10);
            int maxX = Mathf.Min(CitySimulation.GridSize - 1, (_hasView ? _view.MaxX : CitySimulation.GridSize - 1) + 10);
            int minZ = Mathf.Max(0, (_hasView ? _view.MinZ : 0) - 10);
            int maxZ = Mathf.Min(CitySimulation.GridSize - 1, (_hasView ? _view.MaxZ : CitySimulation.GridSize - 1) + 10);

            int waterCount = 0;
            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    CityCell cell = _city.GetCell(x, z);
                    if (cell.Model == BuildingModel.Harbor &&
                        CitySimulation.TryHarborFacing(x, z, out int turn, out _, out _))
                    {
                        int dx = turn == 1 ? 1 : turn == 3 ? -1 : 0;
                        int dz = turn == 0 ? 1 : turn == 2 ? -1 : 0;
                        int bx = x + dx * 2;
                        int bz = z + dz * 2;
                        if (IsNavigableWater(bx, bz))
                            _harborBerths.Add(CellWaterCenter(bx, bz));
                    }

                    if (!IsNavigableWater(x, z)) continue;
                    waterCount++;

                    if (_city.TryGetBridgeProfile(x, z, out BridgeProfile bridge) &&
                        bridge.HasNavigationOpening &&
                        Mathf.Abs(bridge.Index + 0.5f - bridge.Count * 0.5f) <= 0.55f)
                    {
                        _channelGates.Add(new ChannelGate
                        {
                            Center = CellWaterCenter(x, z),
                            BridgeAxis = bridge.Axis
                        });
                    }

                    if ((x % 2 == 0) && (z % 2 == 0) && IsClearFromCoast(x, z))
                        _openWater.Add(CellWaterCenter(x, z));
                }
            }

            _targetCount = (waterCount < 24 || (_openWater.Count < 4 && _channelGates.Count == 0))
                ? 0
                : Mathf.Clamp(2 + waterCount / 140 + _harborBerths.Count * 2 + _channelGates.Count * 2, 2, MaxVessels);
        }

        private void SyncFleet()
        {
            int ambient = 0;
            foreach (Vessel vessel in _vessels)
                if (!vessel.Managed) ambient++;
            for (int i = _vessels.Count - 1; i >= 0 && ambient > _targetCount; i--)
            {
                if (_vessels[i].Managed) continue;
                _vessels.RemoveAt(i);
                ambient--;
                _topologyDirty = true;
            }

            if (ambient >= _targetCount) return;
            EnsureTemplates();
            while (ambient < _targetCount)
            {
                int idx = ambient++;
                VesselKind kind = idx % 3 == 0 ? VesselKind.CoastGuard : idx % 3 == 1 ? VesselKind.Tugboat : VesselKind.Yacht;
                VesselTemplate tpl = Template(kind, idx / 3);
                var v = new Vessel
                {
                    Phase = (float)_rng.NextDouble() * 6.283f,
                    Template = tpl,
                    CurrentSpeed = tpl.Speed * 0.7f
                };

                if (_channelGates.Count > 0 && idx < Mathf.Min(2, _channelGates.Count * 2) &&
                    TryBuildChannelLeg(_channelGates[idx % _channelGates.Count], idx % 2 == 0, out Vector3 s, out Vector3 e))
                {
                    v.ChannelRunner = true;
                    v.Start = s;
                    v.End = e;
                    v.Progress = 0.22f + 0.35f * (idx % 2);
                }
                else
                {
                    v.ChannelRunner = false;
                    AssignFreshOpenLeg(v);
                    v.Progress = (float)_rng.NextDouble() * 0.6f;
                }

                v.Distance = Mathf.Max(4f, Vector3.Distance(v.Start, v.End));
                v.Position = Vector3.Lerp(v.Start, v.End, v.Progress);
                Vector3 dir = v.End - v.Start;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                    v.Yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;

                v.Id = ++_nextVesselId;
                _vessels.Add(v);
                _topologyDirty = true;
            }
        }

        private void AssignNextLeg(Vessel v)
        {
            if (v.ChannelRunner)
            {
                Vector3 tmp = v.Start;
                v.Start = v.End;
                v.End = tmp;
                v.Progress = 0f;
                v.Distance = Mathf.Max(4f, Vector3.Distance(v.Start, v.End));
                return;
            }

            if (_harborBerths.Count > 0 && _rng.Next(100) < 35)
            {
                Vector3 berth = _harborBerths[_rng.Next(_harborBerths.Count)];
                if (IsPathNavigable(v.Position, berth))
                {
                    v.Start = v.Position;
                    v.End = berth;
                    v.Progress = 0f;
                    v.Distance = Mathf.Max(4f, Vector3.Distance(v.Start, v.End));
                    return;
                }
            }

            if (_openWater.Count > 0)
            {
                for (int attempt = 0; attempt < 16; attempt++)
                {
                    Vector3 candidate = _openWater[_rng.Next(_openWater.Count)];
                    float dist = Vector3.Distance(v.Position, candidate);
                    if (dist < 10f || dist > 64f) continue;
                    if (!IsPathNavigable(v.Position, candidate)) continue;
                    v.Start = v.Position;
                    v.End = candidate;
                    v.Progress = 0f;
                    v.Distance = dist;
                    return;
                }
            }

            Vector3 swap = v.Start;
            v.Start = v.End;
            v.End = swap;
            v.Progress = 0f;
            v.Distance = Mathf.Max(4f, Vector3.Distance(v.Start, v.End));
        }

        private void AssignFreshOpenLeg(Vessel v)
        {
            if (_openWater.Count >= 2)
            {
                for (int attempt = 0; attempt < 24; attempt++)
                {
                    Vector3 a = _openWater[_rng.Next(_openWater.Count)];
                    Vector3 b = _openWater[_rng.Next(_openWater.Count)];
                    float dist = Vector3.Distance(a, b);
                    if (dist < 12f || dist > 64f) continue;
                    if (!IsPathNavigable(a, b)) continue;
                    v.Start = a;
                    v.End = b;
                    return;
                }
            }

            if (_harborBerths.Count > 0)
            {
                Vector3 berth = _harborBerths[0];
                v.Start = berth;
                v.End = berth;
                return;
            }

            Vector3 origin = _openWater.Count > 0 ? _openWater[0] : Vector3.zero;
            v.Start = origin;
            v.End = origin;
        }

        private bool TryBuildChannelLeg(ChannelGate gate, bool forward, out Vector3 start, out Vector3 end)
        {
            Vector3 axisDir = gate.BridgeAxis == CitySimulation.BridgeAlongZ ? Vector3.right : Vector3.forward;
            if (!forward) axisDir = -axisDir;

            Vector3 reachA = gate.Center;
            Vector3 reachB = gate.Center;
            for (int step = 1; step <= 6; step++)
            {
                Vector3 probeA = gate.Center - axisDir * (step * _cellSize);
                if (IsWorldPointNavigable(probeA) && IsClearFromCoastPoint(probeA)) reachA = probeA;
                else break;
            }
            for (int step = 1; step <= 6; step++)
            {
                Vector3 probeB = gate.Center + axisDir * (step * _cellSize);
                if (IsWorldPointNavigable(probeB) && IsClearFromCoastPoint(probeB)) reachB = probeB;
                else break;
            }

            start = reachA;
            end = reachB;
            return Vector3.Distance(start, end) >= _cellSize * 3f;
        }

        private bool IsPathNavigable(Vector3 a, Vector3 b)
        {
            float dist = Vector3.Distance(a, b);
            int samples = Mathf.Max(3, Mathf.CeilToInt(dist / (_cellSize * 0.6f)));
            for (int i = 1; i < samples; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)samples);
                if (!IsWorldPointNavigable(p)) return false;
            }
            return true;
        }

        private bool IsWorldPointNavigable(Vector3 p)
        {
            int x = Mathf.FloorToInt(p.x / _cellSize);
            int z = Mathf.FloorToInt(p.z / _cellSize);
            return IsNavigableWater(x, z);
        }

        private bool IsNavigableWater(int x, int z)
        {
            if (x < 0 || z < 0 || x >= CitySimulation.GridSize || z >= CitySimulation.GridSize) return false;
            if (WorldTerrain.WaterKind(x, z) != WaterKind.Sea) return false;
            if (_city.TryGetBridgeProfile(x, z, out BridgeProfile bp))
                return bp.HasNavigationOpening;
            return true;
        }

        private bool IsClearFromCoastPoint(Vector3 p)
        {
            int x = Mathf.FloorToInt(p.x / _cellSize);
            int z = Mathf.FloorToInt(p.z / _cellSize);
            return IsClearFromCoast(x, z);
        }

        private bool IsClearFromCoast(int x, int z)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    int nx = x + dx;
                    int nz = z + dz;
                    if (nx < 0 || nz < 0 || nx >= CitySimulation.GridSize || nz >= CitySimulation.GridSize)
                        return false;
                    if (WorldTerrain.WaterKind(nx, nz) != WaterKind.Sea) return false;
                    if (_city.TryGetBridgeProfile(nx, nz, out BridgeProfile bp) && !bp.HasNavigationOpening)
                        return false;
                }
            }
            return true;
        }

        private Vector3 CellWaterCenter(int x, int z) =>
            new Vector3((x + 0.5f) * _cellSize, WaterY, (z + 0.5f) * _cellSize);

        private void RenderFleet()
        {
            int count = _vessels.Count;
            if (_topologyDirty)
            {
                int totalVerts = 0;
                int totalTris = 0;
                for (int i = 0; i < count; i++)
                {
                    VesselTemplate tpl = _vessels[i].Template;
                    totalVerts += tpl.Vertices.Length;
                    totalTris += tpl.Triangles.Length;
                }

                if (_renderVertices.Length != totalVerts)
                {
                    _renderVertices = new Vector3[totalVerts];
                    _renderNormals = new Vector3[totalVerts];
                    _renderColors = new Color32[totalVerts];
                }
                if (_renderTriangles.Length != totalTris)
                    _renderTriangles = new int[totalTris];

                int vOffset = 0;
                int tOffset = 0;
                for (int i = 0; i < count; i++)
                {
                    VesselTemplate tpl = _vessels[i].Template;
                    Array.Copy(tpl.Colors, 0, _renderColors, vOffset, tpl.Colors.Length);
                    int[] srcTris = tpl.Triangles;
                    for (int t = 0; t < srcTris.Length; t++)
                        _renderTriangles[tOffset + t] = srcTris[t] + vOffset;

                    vOffset += tpl.Vertices.Length;
                    tOffset += srcTris.Length;
                }
                _lastStrobeStep = -1;
            }

            int strobeStep = (int)(_time * 4f) & 1;
            bool updateColors = _topologyDirty || strobeStep != _lastStrobeStep;
            _lastStrobeStep = strobeStep;

            int vertCursor = 0;
            for (int i = 0; i < count; i++)
            {
                Vessel v = _vessels[i];
                VesselTemplate tpl = v.Template;
                float speedRatio = Mathf.Clamp01(v.CurrentSpeed / Mathf.Max(1f, tpl.Speed));
                float motionDamp = (v.CurrentSpeed < 0.25f && (v.PauseTimer > 0f || v.MarineAnchor >= 0)) ? 0.18f : 1f;
                
                float heave = Mathf.Sin(_time * 2.1f + v.Phase) * 0.025f * motionDamp;
                float roll = Mathf.Sin(_time * 1.7f + v.Phase) * 2.1f * motionDamp;
                float pitch = -Mathf.Clamp(v.CurrentSpeed * 0.25f, 0f, 1.4f) + Mathf.Sin(_time * 2.5f + v.Phase) * 0.7f * motionDamp;

                Vector3 basePos = new Vector3(v.Position.x, WaterY + heave, v.Position.z);
                Quaternion shipRot = Quaternion.Euler(pitch, v.Yaw, roll);
                Quaternion wakeRot = Quaternion.Euler(0f, v.Yaw, 0f);
                var transfer = v.CargoTransfer;
                bool handling = transfer != null && transfer.IsActive && v.PauseTimer > 0f && !v.Returning &&
                    ForkliftStillConnected(v);
                bool liftVisible = handling && (v.ForkliftPath == null || transfer.Holder != ContainerHolder.Yard);
                Vector3 liftPosition = liftVisible ? Vector(transfer.ContainerPosition) : basePos;
                Quaternion liftRotation = Quaternion.Euler(0f, v.DockYaw, 0f);
                if (handling)
                {
                    UpdatePortForklift(v, transfer);
                    if (transfer.Holder == ContainerHolder.ReachStacker && v.ForkliftPath != null)
                    {
                        Vector3 bearing = Vector(transfer.StackerBearing);
                        if (bearing.sqrMagnitude > .001f)
                            liftRotation = Quaternion.LookRotation(new Vector3(bearing.z, 0f, -bearing.x));
                    }
                }
                float wakeVis = Mathf.SmoothStep(0f, 1f, speedRatio * 1.4f); float wakeScale = (0.25f + 0.78f * speedRatio) * wakeVis;
                float wakeWidthPulse = (1f + Mathf.Sin(_time * 5.2f + v.Phase) * 0.08f) * wakeVis;

                Vector3[] srcV = tpl.Vertices;
                Vector3[] srcN = tpl.Normals;
                byte[] partIds = tpl.PartIds;

                for (int k = 0; k < srcV.Length; k++)
                {
                    byte partId = partIds[k];
                    if (partId == PartWake)
                    {
                        Vector3 p = srcV[k];
                        p.x *= wakeWidthPulse;
                        p.z *= wakeScale;
                        _renderVertices[vertCursor] = new Vector3(v.Position.x, WaterY + 0.02f, v.Position.z) + wakeRot * p;
                        _renderNormals[vertCursor] = Vector3.up;
                    }
                    else if (partId == PartCargoLift)
                    {
                        _renderVertices[vertCursor] = liftVisible ? liftPosition + liftRotation * srcV[k] : basePos;
                        _renderNormals[vertCursor] = liftRotation * srcN[k];
                    }
                    else
                    {
                        _renderVertices[vertCursor] = basePos + shipRot * srcV[k];
                        _renderNormals[vertCursor] = shipRot * srcN[k];
                        if (updateColors && partId == PartStrobe)
                            _renderColors[vertCursor] = strobeStep == 0 ? tpl.StrobeColor : StrobeDim;
                    }
                    vertCursor++;
                }
            }

            FinishPortForklifts();

            if (_topologyDirty)
            {
                _mesh.Clear();
                _mesh.vertices = _renderVertices;
                _mesh.normals = _renderNormals;
                _mesh.colors32 = _renderColors;
                _mesh.triangles = _renderTriangles;
                _mesh.bounds = _mapBounds;
                _topologyDirty = false;
            }
            else
            {
                _mesh.vertices = _renderVertices;
                _mesh.normals = _renderNormals;
                if (updateColors) _mesh.colors32 = _renderColors;
                _mesh.bounds = _mapBounds;
            }
        }

               public void PreviewVesselShowcase(Vector3 origin)
        {
            EnsureTemplates();
            _vessels.Clear();
            const int cols = 6;
            const float colSpacing = 14f;
            const float rowSpacing = 34f;
            for (int kind = 0; kind < 6; kind++)
            {
                for (int variant = 0; variant < 2; variant++)
                {
                    var tpl = Template((VesselKind)kind, variant);
                    float x = origin.x + (kind - (cols - 1) * 0.5f) * colSpacing;
                    float z = origin.z + (0.5f - variant) * rowSpacing;
                    _vessels.Add(new Vessel
                    {
                        Id = kind * 2 + variant + 1,
                        Position = new Vector3(x, WaterY, z),
                        Yaw = 0f,
                        CurrentSpeed = Mathf.Max(1.6f, tpl.Speed * 0.45f),
                        Phase = (kind * 2 + variant) * 0.55f,
                        Template = tpl,
                        MarineAnchor = -1
                    });
                }
            }
            _topologyDirty = true;
            RenderFleet();
        }

        private static void AddHullShape(MeshBuilder b, float width, float sternLen, float bowLen, float freeboard,
            Color32 bootTop, Color32 lowerHull, Color32 upperHull, Color32 deckColor)
        {
            const float keel = -0.16f;
            float bootTopY = Mathf.Min(freeboard * 0.34f, 0.24f);
            float gunwaleY = freeboard - 0.12f;
            float zShoulder = sternLen * 0.5f;
            float zMidBow = zShoulder + bowLen * 0.52f;
            float zBow = zShoulder + bowLen;
            float hw = width * 0.5f;
            float hwMid = hw * 0.56f;

            b.AddBox(new Vector3(0f, (keel + bootTopY) * 0.5f, 0f), new Vector3(width * 0.98f, bootTopY - keel, sternLen), bootTop, bootTop);
            b.AddBox(new Vector3(0f, (bootTopY + gunwaleY) * 0.5f, 0f), new Vector3(width, gunwaleY - bootTopY, sternLen), lowerHull, lowerHull);
            b.AddBox(new Vector3(0f, (gunwaleY + freeboard) * 0.5f, 0f), new Vector3(width + 0.04f, freeboard - gunwaleY, sternLen + 0.04f), upperHull, deckColor);

            void BowTier(float y0, float y1, Color32 col)
            {
                b.AddQuad(new Vector3(-hw, y1, zShoulder), new Vector3(-hwMid, y1, zMidBow),
                    new Vector3(-hwMid, y0, zMidBow), new Vector3(-hw, y0, zShoulder), Vector3.left, col);
                b.AddQuad(new Vector3(-hwMid, y1, zMidBow), new Vector3(0f, y1 + 0.02f, zBow),
                    new Vector3(0f, y0, zBow), new Vector3(-hwMid, y0, zMidBow), Vector3.left, col);
                b.AddQuad(new Vector3(0f, y1 + 0.02f, zBow), new Vector3(hwMid, y1, zMidBow),
                    new Vector3(hwMid, y0, zMidBow), new Vector3(0f, y0, zBow), Vector3.right, col);
                b.AddQuad(new Vector3(hwMid, y1, zMidBow), new Vector3(hw, y1, zShoulder),
                    new Vector3(hw, y0, zShoulder), new Vector3(hwMid, y0, zMidBow), Vector3.right, col);
            }

            BowTier(keel, bootTopY, bootTop);
            BowTier(bootTopY, gunwaleY, lowerHull);
            BowTier(gunwaleY, freeboard, upperHull);

            var deckL = new Vector3(-hw, freeboard, zShoulder);
            var deckR = new Vector3(hw, freeboard, zShoulder);
            var midL = new Vector3(-hwMid, freeboard, zMidBow);
            var midR = new Vector3(hwMid, freeboard, zMidBow);
            var bowTop = new Vector3(0f, freeboard + 0.06f, zBow);
            b.AddQuad(deckL, deckR, midR, midL, Vector3.up, deckColor);
            b.AddTriangle(midL, midR, bowTop, Vector3.up, deckColor);
        }

               private static void AddWakeFoam(MeshBuilder b, List<byte> parts, float sternZ, float halfBeam, float length, Action<int, byte> mark)
        {
            int start = b.VertexCount;
            Color32 foamBright = new Color32(236, 246, 252, 255);
            Color32 foamMid = new Color32(158, 206, 228, 255);
            Color32 seaSoft = new Color32(62, 122, 162, 255);

            const int steps = 3;
            for (int i = 0; i < steps; i++)
            {
                float t0 = i / (float)steps;
                float t1 = (i + 1) / (float)steps;
                float z0 = sternZ - length * t0;
                float z1 = sternZ - length * t1;
                Color32 c0 = Color32.Lerp(foamBright, i == 0 ? foamMid : seaSoft, t0);
                Color32 c1 = Color32.Lerp(foamBright, seaSoft, t1);

                float in0 = Mathf.Lerp(halfBeam * 0.35f, halfBeam * 0.72f, t0);
                float out0 = Mathf.Lerp(halfBeam * 0.85f, halfBeam * 1.75f, t0);
                float in1 = Mathf.Lerp(halfBeam * 0.35f, halfBeam * 0.72f, t1);
                float out1 = Mathf.Lerp(halfBeam * 0.85f, halfBeam * 1.75f, t1);

                b.AddQuadColors(
                    new Vector3(-out0, 0f, z0), new Vector3(-in0, 0f, z0),
                    new Vector3(-in1, 0f, z1), new Vector3(-out1, 0f, z1),
                    c0, c0, c1, c1, Vector3.up);
                b.AddQuadColors(
                    new Vector3(in0, 0f, z0), new Vector3(out0, 0f, z0),
                    new Vector3(out1, 0f, z1), new Vector3(in1, 0f, z1),
                    c0, c0, c1, c1, Vector3.up);
            }

            b.AddQuadColors(
                new Vector3(-halfBeam * 0.28f, 0.01f, sternZ), new Vector3(halfBeam * 0.28f, 0.01f, sternZ),
                new Vector3(halfBeam * 0.42f, 0.01f, sternZ - length * 0.65f), new Vector3(-halfBeam * 0.42f, 0.01f, sternZ - length * 0.65f),
                foamBright, foamBright, seaSoft, seaSoft, Vector3.up);

            mark(start, PartWake);
        }

        private static VesselTemplate Bake(MeshBuilder b, List<byte> parts, VesselKind kind, string name,
            float speed, float radius, Color32 strobeColor)
        {
            var mesh = new Mesh();
            b.ApplyTo(mesh);
            Vector3[] verts = mesh.vertices;
            while (parts.Count < verts.Length) parts.Add(PartHull);

            var tpl = new VesselTemplate
            {
                Vertices = verts,
                Normals = mesh.normals,
                Colors = mesh.colors32,
                Triangles = mesh.triangles,
                PartIds = parts.ToArray(),
                Kind = kind,
                DisplayName = name,
                Speed = speed,
                Radius = radius,
                StrobeColor = strobeColor
            };
            UnityEngine.Object.Destroy(mesh);
            return tpl;
        }

        public void Dispose()
        {
            _city.CellChanged -= OnCellChanged;
            _city.PortSeaHandoff -= QueueForkliftHandoff;
            if (_forkliftBody != null) UnityEngine.Object.Destroy(_forkliftBody);
            if (_forkliftForks != null) UnityEngine.Object.Destroy(_forkliftForks);
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_go != null) UnityEngine.Object.Destroy(_go);
        }
    }
}
