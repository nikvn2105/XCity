using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed class HelicopterSystem : IDisposable
    {
        private const int MaxVisibleParked = 12;
        private const float SkidClearance = 0.39f;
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

        private enum FlightStage { Parked, Outbound, Fighting, Returning }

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
            public int Home;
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

        private readonly CitySimulation _city;
        private readonly float _cellSize;
        private readonly List<Helicopter> _helicopters = new List<Helicopter>(MaxVisibleParked + 1);
        private readonly Helicopter[] _parked = new Helicopter[MaxVisibleParked];
        private Helicopter _mission;

        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private readonly Bounds _mapBounds;

        private Vector3[] _renderVertices = Array.Empty<Vector3>();
        private Vector3[] _renderNormals = Array.Empty<Vector3>();
        private Color32[] _renderColors = Array.Empty<Color32>();
        private int[] _renderTriangles = Array.Empty<int>();

        private WorldView _view;
        private bool _hasView;
        private bool _fleetDirty = true;
        private bool _topologyDirty = true;
        private bool _visible = true;
        private int _lastDispatchedFire;
        private int _lastAttemptedFire;
        private int _lastStrobeStep = -1;
        private float _time;
        private CityEmergencySystem _emergency;

        public int ActiveCount => _mission == null ? 0 : 1;

        public void SetEmergencySystem(CityEmergencySystem emergency) => _emergency = emergency;

        public bool TryPickHelicopter(Ray ray, out int index, out float nearest)
        {
            index = -1;
            nearest = float.PositiveInfinity;
            if (!_visible || _mission == null) return false;
            var bounds = new Bounds(_mission.Position, new Vector3(2.8f, 1.4f, 2.8f));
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
                displayName = UiText.HeliFireRescue;
                return true;
            }
            worldPos = default;
            displayName = null;
            return false;
        }

        public HelicopterSystem(CitySimulation city, float cellSize, Material material, Transform parent)
        {
            _city = city;
            _cellSize = cellSize;

            float span = CitySimulation.GridSize * cellSize;
            _mapBounds = new Bounds(new Vector3(span * 0.5f, 12f, span * 0.5f), new Vector3(span, 30f + 2f * WorldTerrain.MaxSurfaceY, span));

            _mesh = new Mesh { name = "CityHelicopters" };
            _mesh.MarkDynamic();

            _go = new GameObject("Helicopters");
            _go.transform.SetParent(parent, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer renderer = _go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;

            _city.CellChanged += OnCellChanged;
        }

        private void OnCellChanged(int x, int z)
        {
            _lastAttemptedFire = 0;
            if (!_hasView || _view.Contains(x, z))
                _fleetDirty = true;
        }

        public void SetView(WorldView view)
        {
            if (_hasView && _view.SameAnchor(view)) return;
            _hasView = true;
            _view = view;
            _fleetDirty = true;
        }

        public void SetVisible(bool visible)
        {
            _visible = visible;
            if (_go.activeSelf != visible) _go.SetActive(visible);
        }

        public void Prewarm()
        {
            if (!_hasView) SetView(new WorldView(CitySimulation.LegacyOffset + 16, CitySimulation.LegacyOffset + 16));
            Update(0f);
        }

        public void Update(float dt)
        {
            if (dt > 0f)
            {
                _time += dt;
                if (_mission == null) TryDispatch();
                if (_mission != null) AdvanceMission(dt);
            }
            if (!_visible) return;
            if (_fleetDirty) RebuildVisibleFleet();
            if (_mission != null || _topologyDirty) RenderHelicopters();
        }

        private void TryDispatch()
        {
            if (_emergency == null || !_emergency.HasActiveFire ||
                _lastDispatchedFire == _emergency.FireSerial || _lastAttemptedFire == _emergency.FireSerial) return;
            _lastAttemptedFire = _emergency.FireSerial;
            int home = _city.FindFireHelipad(_emergency.FireCell.x, _emergency.FireCell.y);
            if (home < 0 || !TryHelipad(home, out var position, out float yaw, out _)) return;
            _lastDispatchedFire = _emergency.FireSerial;
            _emergency.AirResponderDispatched = true;
            EnsureTemplates();
            _mission = new Helicopter
            {
                Home = home, Position = position, Yaw = yaw, Template = _templates[(int)HeliRole.FireRescue]
            };
            SetLeg(_mission, FireApproach(), FlightStage.Outbound);
            _fleetDirty = true;
        }

        private Vector3 FireApproach() => _emergency.FireWorldPos + Vector3.up * (_emergency.FireHeight + 3.6f);

        private void AdvanceMission(float dt)
        {
            Helicopter h = _mission;
            if (h.Stage != FlightStage.Returning &&
                (!_emergency.HasActiveFire || _emergency.FireSerial != _lastDispatchedFire))
            {
                StartReturn(h);
                if (_mission == null) return;
            }

            h.MainRotorAngle = Mathf.Repeat(h.MainRotorAngle + MainRotorDegPerSec * dt, 360f);
            h.TailRotorAngle = Mathf.Repeat(h.TailRotorAngle + TailRotorDegPerSec * dt, 360f);
            if (h.Stage == FlightStage.Fighting)
            {
                h.Pitch = Mathf.MoveTowards(h.Pitch, 0f, 26f * dt);
                h.Roll = Mathf.MoveTowards(h.Roll, 0f, 26f * dt);
                _emergency.NotifyAirResponder(h.Position);
                return;
            }

            h.FlightProgress = Mathf.Clamp01(h.FlightProgress + h.Template.CruiseSpeed * dt / h.FlightLength);
            float t = h.FlightProgress;
            float travel = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.82f, t));
            Vector3 position = Vector3.Lerp(h.Start, h.Target, travel);
            float cruise = Mathf.Max(Mathf.Max(h.Start.y, h.Target.y) + 4f, WorldTerrain.MaxSurfaceY + 17f);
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

            if (t < 1f) return;
            if (h.Stage == FlightStage.Outbound)
            {
                h.Stage = FlightStage.Fighting;
                _emergency.NotifyAirResponder(h.Position);
            }
            else if (TryHelipad(h.Home, out Vector3 home, out _, out HeliRole role) &&
                role == HeliRole.FireRescue && (home - h.Position).sqrMagnitude < 0.01f)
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
            if (!TryHelipad(h.Home, out Vector3 home, out _, out HeliRole role) || role != HeliRole.FireRescue)
            {
                h.Home = _city.FindFireHelipad(Mathf.FloorToInt(h.Position.x / _cellSize), Mathf.FloorToInt(h.Position.z / _cellSize));
                if (h.Home < 0 || !TryHelipad(h.Home, out home, out _, out _))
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

        private bool TryHelipad(int index, out Vector3 position, out float yaw, out HeliRole role)
        {
            int x = index / CitySimulation.GridSize, z = index % CitySimulation.GridSize;
            CityCell cell = _city.GetCell(x, z);
            position = default;
            yaw = 0f;
            role = default;
            if (!ServiceCatalog.HasHelipad(cell.Model) || cell.Level <= 0) return false;
            BuildingLot lot = _city.GetBuildingLot(x, z);
            var surface = WorldTerrain.GetSurface(x, z);
            float baseY = cell.HasBuildingLot ? lot.SurfaceTop() : surface.IsSlope ?
                surface.MaxY - BuildingVisual.BaseHeight : surface.MaxY;
            position = new Vector3((lot.MinX + lot.Width * 0.5f) * _cellSize,
                baseY + BuildingVisual.BaseHeight + cell.Height + ServiceCatalog.HelipadDeckHeight + SkidClearance,
                (lot.MinZ + lot.Depth * 0.5f) * _cellSize);
            yaw = PickQuarterTurns(_city, x, z) * 90f;
            role = ServiceCatalog.Get(cell.Model).Coverage switch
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
            if (!_hasView) return;
            int parkedCount = 0;
            for (int x = _view.MinX; x <= _view.MaxX && parkedCount < MaxVisibleParked; x++)
            for (int z = _view.MinZ; z <= _view.MaxZ && parkedCount < MaxVisibleParked; z++)
            {
                int index = CitySimulation.CellIndex(x, z);
                if (_mission?.Home == index || !TryHelipad(index, out var position, out float yaw, out HeliRole role)) continue;
                EnsureTemplates();
                Helicopter parked = _parked[parkedCount] ??= new Helicopter();
                parkedCount++;
                parked.Position = position;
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
                int totalVerts = 0;
                int totalTris = 0;
                for (int i = 0; i < count; i++)
                {
                    HeliTemplate tpl = _helicopters[i].Template;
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
                    HeliTemplate tpl = _helicopters[i].Template;
                    Array.Copy(tpl.Colors, 0, _renderColors, vOffset, tpl.Colors.Length);
                    int[] srcTris = tpl.Triangles;
                    for (int t = 0; t < srcTris.Length; t++)
                        _renderTriangles[tOffset + t] = srcTris[t] + vOffset;

                    vOffset += tpl.Vertices.Length;
                    tOffset += srcTris.Length;
                }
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

        private static void EnsureTemplates()
        {
            if (_templates != null) return;
            _templates = new[]
            {
                BuildTemplate(HeliRole.FireRescue,
                    new Color32(212, 38, 34, 255),
                    new Color32(246, 202, 38, 255),
                    new Color32(236, 118, 32, 255),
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

            // Main cabin & bubble nose
            Vector3 cabinCenter = new Vector3(0f, 0.14f, 0.14f);
            Vector3 cabinSize = new Vector3(0.68f, 0.56f, 1.18f);
            b.AddBox(cabinCenter, cabinSize, primary, secondary);
            b.AddBox(new Vector3(0f, 0.04f, 0.84f), new Vector3(0.56f, 0.34f, 0.34f), primary, GlassTinted);

            // Side windows, windshield & role markings
            b.AddFacadeRect(cabinCenter, cabinSize, 0, -0.28f, 0.28f, 0.16f, 0.38f, GlassTinted);
            b.AddFacadeRect(cabinCenter, cabinSize, 2, 0.08f, 0.52f, 0.14f, 0.38f, GlassTinted);
            b.AddFacadeRect(cabinCenter, cabinSize, 3, 0.08f, 0.52f, 0.14f, 0.38f, GlassTinted);
            b.AddFacadeRect(cabinCenter, cabinSize, 2, -0.52f, 0.48f, -0.02f, 0.08f, accent);
            b.AddFacadeRect(cabinCenter, cabinSize, 3, -0.52f, 0.48f, -0.02f, 0.08f, accent);

            // Role-specific attachments (belly water tank / red cross / nose FLIR turret)
            if (role == HeliRole.FireRescue)
            {
                b.AddBox(new Vector3(0f, -0.20f, 0.08f), new Vector3(0.48f, 0.18f, 0.86f), accent, accent);
            }
            else if (role == HeliRole.MedEvac)
            {
                Color32 redCross = new Color32(215, 42, 42, 255);
                b.AddFacadeRect(cabinCenter, cabinSize, 2, -0.38f, -0.06f, 0.16f, 0.24f, redCross);
                b.AddFacadeRect(cabinCenter, cabinSize, 2, -0.26f, -0.18f, 0.06f, 0.34f, redCross);
                b.AddFacadeRect(cabinCenter, cabinSize, 3, -0.38f, -0.06f, 0.16f, 0.24f, redCross);
                b.AddFacadeRect(cabinCenter, cabinSize, 3, -0.26f, -0.18f, 0.06f, 0.34f, redCross);
            }
            else if (role == HeliRole.Police)
            {
                b.AddBox(new Vector3(0f, -0.16f, 0.88f), new Vector3(0.20f, 0.18f, 0.20f), RotorDark, Chrome);
            }

            // Twin turbine cowling & rotor mast
            b.AddBox(new Vector3(0f, 0.48f, 0.02f), new Vector3(0.42f, 0.16f, 0.78f), secondary, accent);
            b.AddCylinder(new Vector3(0f, 0.56f, 0.08f), 0.08f, 0.07f, 0.14f, 6, Chrome, true, RotorDark);

            // Tail boom, horizontal stabilizer & vertical tail fin
            b.AddBox(new Vector3(0f, 0.18f, -0.96f), new Vector3(0.16f, 0.18f, 1.12f), primary, secondary);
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
            while (parts.Count < verts.Length) parts.Add(PartFuselage);

            var tpl = new HeliTemplate
            {
                Vertices = verts,
                Normals = mesh.normals,
                Colors = mesh.colors32,
                Triangles = mesh.triangles,
                PartIds = parts.ToArray(),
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
            _city.CellChanged -= OnCellChanged;
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_go != null) UnityEngine.Object.Destroy(_go);
        }
        private static int PickQuarterTurns(CitySimulation city, int x, int z)
        {
            CityCell cell = city.GetCell(x, z);
            if (cell.HasBuildingLot || CitySimulation.HasManualFacing(cell)) return cell.LotTurns;
            if (cell.RailStationFacing != RoadConnections.None)
                return cell.RailStationFacing switch
                {
                    RoadConnections.East => 1, RoadConnections.South => 2, RoadConnections.West => 3, _ => 0
                };
            if (cell.Model == BuildingModel.Harbor &&
                CitySimulation.TryHarborFacing(x, z, out int towardWater, out _, out _))
                return towardWater;
            int facing = city.FindAdjacentBuildingFacing(x, z);
            return facing >= 0 ? facing : (int)(BuildingMeshFactory.Hash(x, z, 99) & 3u);
        }

    }
}
