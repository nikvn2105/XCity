using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed partial class VehicleSystem : IDisposable
    {
        private const float DeadlockSeconds = 4f;
        private const float StoppedSpeed = 0.05f;
        private const int DaytimeVehicles = 76;
        private const int MaxVehicles = 100 + CitySimulation.MaxBusRoutes;
        private const float RecountInterval = 1.0f;
        private const float SpawnInterval = 0.20f;
        private static readonly Color32 StrobeDim = new Color32(42, 34, 42, 255);

        // Direction indices: 0=W(-1,0), 1=E(+1,0), 2=S(0,-1), 3=N(0,+1)
        private static readonly Vector2Int[] Dir2D =
        {
            new Vector2Int(-1, 0),
            new Vector2Int(1, 0),
            new Vector2Int(0, -1),
            new Vector2Int(0, 1)
        };

        private static readonly Vector3[] Dir3D =
        {
            new Vector3(-1f, 0f, 0f),
            new Vector3(1f, 0f, 0f),
            new Vector3(0f, 0f, -1f),
            new Vector3(0f, 0f, 1f)
        };

        private static readonly Vector3[] Right3D =
        {
            new Vector3(0f, 0f, 1f),
            new Vector3(0f, 0f, -1f),
            new Vector3(-1f, 0f, 0f),
            new Vector3(1f, 0f, 0f)
        };

        private struct RoadCandidate
        {
            public Vector2Int Cell;
            public VehicleCategory District;
            public int Weight;
        }

        private enum DepotDrive { None, Leaving, Entering }
        private enum CarParkingMotion { None, PullingIn, PullingOut }

        private sealed class Vehicle
        {
            public int Id; // stable handle for camera follow; list indices shift when vehicles despawn
            public Vector2Int Cell;
            public int InDir;
            public bool EnteredThroughMedian;
            public int OutDir;
            public float T;
            public float Speed;
            public float CurrentSpeed;
            public Vehicle BlockedBy;
            public float WaitSeconds;
            public float WheelAngle;
            public float Pitch;
            public float Roll;
            public float TrailerYaw;
            public float Phase;
            public VehicleTemplate Template;
            public List<int> Route; // directions to the destination; null while wandering
            public int RouteStep;
            public RoutedStreetLane JunctionLane;
            public bool CarriesCargo, FarmDelivery;
            public HighwayDrive Highway;
            public int FarmWarehouse, FarmMarket, FarmRoadVersion;
            public RiceTruckTrip RiceTrip;
            public string RiceTripLabel;
            public int BusRouteId;
            public int GarbageFacility = -1, GarbagePickupStep, GarbageSecondPickupStep;
            public float GarbageDwell;
            public BusPath BusPath;
            public BusPath ServicePath;
            public BusDepotConnection Depot;
            public DepotDrive Drive;
            public int DepotSlot;
            public bool NightReturnRequested;
            public bool ParkingForNight;
            public Vector2Int HomeRoad;
            public int LeftToWander;
            public ParkingSpot? Parking;
            public CarParkingMotion ParkingMotion;
            public float ParkingProgress;
            public ParkedVehiclePose ParkingPose;
            public float DriveProgress;
            public IReadOnlyList<int> BusStops;
            public int NextBusStop;
            public float BusDwell;
            public bool PullToCurb, PullIntoBay, ParkedInBay;
            public int BusPassRoad = -1;
            public float PassStart;
            public int SignalTurn = -1;
            public int SignalApproach = -1;
            public bool EntryOuter, ExitOuter;
            public bool OnAvenueOverpass, EnteringAvenueOverpass;
            public int NextAvenueExit = -1;
            public EmergencyDispatch.Unit Emergency;
            public int EmergencyId;
            public bool EmergencyVisible;
            public string EmergencyStatus, EmergencyLabel;
        }

        private readonly CitySimulation _city;
        internal CitizenSystem SignalPedestrians { get; set; }
        private readonly float _cellSize;
        private readonly System.Random _rng = new System.Random(1234);
        private readonly List<Vehicle> _vehicles = new List<Vehicle>(MaxVehicles + EmergencyDispatch.MaxVisible + 1);
        private readonly Dictionary<int, Vehicle> _routeVehicles = new Dictionary<int, Vehicle>();
        private int _lastBusRouteVersion = -1;
        private readonly List<RoadCandidate> _candidates = new List<RoadCandidate>(512);
        private readonly HashSet<Vector2Int> _occupied = new HashSet<Vector2Int>();
        private readonly int[] _dirScratch = new int[8];

        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private readonly Bounds _mapBounds;

        private Vector3[] _renderVertices = Array.Empty<Vector3>();
        private Vector3[] _renderNormals = Array.Empty<Vector3>();
        private Color32[] _renderColors = Array.Empty<Color32>();
        private int[] _renderTriangles = Array.Empty<int>();
        private int _renderIndexCount;

        private int _lastRoadVersion = -1;
        private float _recountTimer = RecountInterval;
        private float _spawnTimer;
        private float _animTime;
        private int _lastStrobeStep = -1;
        private int _targetCount;
        private int _candidateWeight;
        private bool _topologyDirty = true;
        private bool _hasEmergencyVehicles;
        private WorldView _view;
        private CityEmergencySystem _emergency;

        public int ActiveCount => _vehicles.Count;

        public void SetEmergencySystem(CityEmergencySystem emergency)
        {
            _emergency = emergency;
            for (int i = 0; i < _emergencyModels.Length; i++) _emergencyModels[i] = new Vehicle();
        }

        public bool TryPickVehicle(Ray ray, out int index, out float nearest)
        {
            index = -1;
            nearest = float.PositiveInfinity;
            for (int i = 0; i < _vehicles.Count; i++)
            {
                if (_vehicles[i].Emergency != null && !_vehicles[i].EmergencyVisible) continue;
                Vector3 pos = ComputeWorldPos(_vehicles[i]);
                float r = Mathf.Max(0.8f, _vehicles[i].Template.Length * 0.55f);
                var bounds = new Bounds(pos + Vector3.up * 0.45f, new Vector3(r * 1.4f, 1.3f, r * 1.4f));
                if (bounds.IntersectRay(ray, out float dist) && dist < nearest)
                {
                    nearest = dist;
                    index = i;
                }
            }
            return index >= 0;
        }

        internal event Action<Vector3> BusStopped;

        internal int SampleAudio(Vector3 focus, out Vector3 heardPosition, out CitySound siren, out bool emergency)
        {
            heardPosition = default;
            siren = default;
            emergency = false;
            if (!_streetEffectsVisible) return 0;

            int count = 0;
            float nearest = 65f * 65f, nearestEmergency = nearest;
            foreach (var vehicle in _vehicles)
            {
                float dx = (vehicle.Cell.x + .5f) * _cellSize - focus.x;
                float dz = (vehicle.Cell.y + .5f) * _cellSize - focus.z;
                float distance = dx * dx + dz * dz;
                if (distance > 65f * 65f || vehicle.Emergency != null && !vehicle.Emergency.Visible) continue;
                count++;
                if (!emergency && distance < nearest)
                {
                    nearest = distance;
                    heardPosition = ComputeWorldPos(vehicle);
                }
                if (vehicle.Emergency?.Siren != true || distance >= nearestEmergency) continue;
                nearestEmergency = distance;
                heardPosition = ComputeWorldPos(vehicle);
                emergency = true;
                siren = vehicle.Emergency.Kind == EmergencyKind.Fire ? CitySound.Fire :
                    vehicle.Emergency.Kind == EmergencyKind.Police ? CitySound.Police : CitySound.Ambulance;
            }
            return count;
        }

        private int _nextVehicleId;
        private int _driverViewVehicleId, _followedVehicleId;
        private Vehicle _stoppedFollowVehicle;
        private Vector3 _followPosition, _followTangent;
        private int _followParkingCell = -1;

        /// <summary>Stable id of the vehicle at this list index, for following it while others come and go.</summary>
        public int VehicleIdAt(int index) => index >= 0 && index < _vehicles.Count ? _vehicles[index].Id : 0;

        public bool TryGetVehicleFocus(int id, out Vector3 worldPos, out string displayName)
        {
            if (TryReadVehiclePose(id, out var vehicle, out worldPos, out _))
            {
                displayName = vehicle.Emergency != null ? EmergencyFollowLabel(vehicle) :
                    vehicle.RiceTripLabel ?? OutsideTripLabel(vehicle.Highway?.Outside ?? OutsideTrip.None) ?? vehicle.Template.DisplayName;
                return true;
            }
            displayName = null;
            return false;
        }


        internal bool TryGetDriverPose(int id, out Vector3 roadPosition, out Vector3 eye, out Quaternion heading,
            out DriverCabinKind driverCabin)
        {
            if (TryReadVehiclePose(id, out var vehicle, out roadPosition, out var tangent))
            {
                if (tangent.sqrMagnitude < 1e-6f) tangent = Dir3D[vehicle.InDir];
                heading = Quaternion.LookRotation(tangent, Vector3.up);
                eye = roadPosition + heading * vehicle.Template.DriverEye;
                driverCabin = vehicle.Template.DriverCabin;
                return true;
            }
            roadPosition = eye = default;
            heading = Quaternion.identity;
            driverCabin = DriverCabinKind.None;
            return false;
        }

        private bool TryReadVehiclePose(int id, out Vehicle vehicle, out Vector3 position, out Vector3 tangent)
        {
            if (_stoppedFollowVehicle != null && _stoppedFollowVehicle.Id == id)
            {
                vehicle = _stoppedFollowVehicle;
                position = _followPosition;
                tangent = _followTangent;
                return true;
            }
            foreach (Vehicle active in _vehicles)
            {
                if (active.Id != id) continue;
                vehicle = active;
                SampleVehicle(active, out position, out tangent);
                if (IsFollowed(active))
                {
                    _followPosition = position;
                    _followTangent = tangent;
                }
                return true;
            }
            vehicle = null;
            position = tangent = default;
            return false;
        }

        private bool IsFollowed(Vehicle vehicle) => _followedVehicleId != 0 && vehicle.Id == _followedVehicleId;

        internal void SetFollowedVehicle(int id)
        {
            if (_followedVehicleId == id) return;
            ReleaseStoppedFollowVehicle();
            _followedVehicleId = id;
            int emergencyId = 0;
            foreach (Vehicle vehicle in _vehicles)
                if (vehicle.Id == id) emergencyId = vehicle.EmergencyId;
            _emergency?.Dispatch.SetFollowed(emergencyId);
            _topologyDirty = true;
            if (id != 0) TryReadVehiclePose(id, out _, out _, out _);
        }

        private void ReleaseStoppedFollowVehicle()
        {
            if (_stoppedFollowVehicle == null) return;
            if (_followParkingCell >= 0) _parkedRenderer.Mark(_followParkingCell);
            _followParkingCell = -1;
            _stoppedFollowVehicle = null;
            _topologyDirty = true;
        }

        internal VehicleTemplate UseDriverCabinPreviewTemplate(int index, VehicleTemplate template)
        {
            Vehicle vehicle = _vehicles[index];
            VehicleTemplate previous = vehicle.Template;
            vehicle.Template = template;
            _topologyDirty = true;
            return previous;
        }

        internal void SetDriverViewVehicle(int id)
        {
            if (_driverViewVehicleId == id) return;
            _driverViewVehicleId = id;
            _topologyDirty = true; // Opaque exterior models have no cockpit or transparent windshield.
        }

        private Vector3 ComputeWorldPos(Vehicle v)
        {
            SampleVehicle(v, out Vector3 pos, out _);
            return pos;
        }

        public VehicleSystem(CitySimulation city, float cellSize, Material material, Transform parent)
        {
            _city = city;
            _cellSize = cellSize;
            _parkedRenderer = new ParkedVehicleRenderer(cellSize, material, parent);
            _city.CellChanged += OnParkingCellChanged;

            float span = CitySimulation.GridSize * cellSize;
            _mapBounds = new Bounds(new Vector3(span * 0.5f, (5f + BridgeProfile.MaxRise + WorldTerrain.MaxSurfaceY) * 0.5f, span * 0.5f), new Vector3(span, 5f + BridgeProfile.MaxRise + WorldTerrain.MaxSurfaceY, span));

            _mesh = new Mesh { name = "CityVehicles" };
            _mesh.MarkDynamic();

            _go = new GameObject("Vehicles");
            _go.transform.SetParent(parent, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer renderer = _go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }

        public void Prewarm(float seconds)
        {
            Recount();
            int target = VisibleOrdinaryTarget();
            for (int i = _vehicles.Count; i < target; i++)
                if (!TrySpawn()) break;

            const float step = 0.1f;
            int steps = Mathf.CeilToInt(seconds / step);
            for (int i = 0; i < steps; i++)
                Update(step);
        }

        public void SetView(WorldView view)
        {
            if (_view.SameAnchor(view)) return;
            _view = view;
            ResetFarmTruckView();
            _recountTimer = RecountInterval;
            for (int i = _vehicles.Count - 1; i >= 0; i--)
            {
                var cell = _vehicles[i].Cell;
                if (_vehicles[i].Highway != null || _vehicles[i].Emergency != null || _vehicles[i].BusRouteId != 0 || IsFollowed(_vehicles[i]) || view.Contains(cell.x, cell.y)) continue;
                RemoveVehicleAt(i);
            }
        }

        public void SetVisible(bool visible)
        {
            bool showVehicles = visible || _followedVehicleId != 0;
            if (_go.activeSelf != showVehicles) _go.SetActive(showVehicles);
            if (_followedVehicleId != 0 && visible != _streetEffectsVisible) _topologyDirty = true;
            _streetEffectsVisible = visible;
            _parkedRenderer.SetVisible(visible && _nightParking);
        }

        private int _renderedTerrainVersion;

        public void Update(float dt)
        {
            bool terrainChanged = _renderedTerrainVersion != _city.TerrainVersion;
            _renderedTerrainVersion = _city.TerrainVersion;
            UpdateBusSchedule(dt);
            SyncRouteVehicles();
            UpdateParkedCars(dt);
            SyncEmergencyVehicles(dt);
            if (dt <= 0f)
            {
                UpdateFarmTrucks(0f);
                if (terrainChanged || _topologyDirty) RenderVehicles();
                if (_nightParking) _parkedRenderer.Rebuild(this, 2);
                return;
            }
            _animTime += dt;
            UpdateHighwayDrives(dt);

            int roadVersion = _city.Roads.Version;
            if (roadVersion != _lastRoadVersion)
            {
                _lastRoadVersion = roadVersion;
                ValidateRoadVehicles();
                _recountTimer = RecountInterval;
            }

            _recountTimer += dt;
            if (_recountTimer >= RecountInterval)
            {
                _recountTimer = 0f;
                Recount();
            }

            UpdateFarmTrucks(dt);
            UpdateFreightMissions(dt);
            UpdateGarbageTrucks(dt);
            int ordinaryTarget = VisibleOrdinaryTarget();
            if (_vehicles.Count - _routeVehicles.Count - (_emergency?.Dispatch.Active.Count ?? 0) < ordinaryTarget)
            {
                _spawnTimer += dt;
                if (_spawnTimer >= SpawnInterval)
                {
                    _spawnTimer = 0f;
                    TrySpawn();
                }
            }

            for (int i = _vehicles.Count - 1; i >= 0; i--)
            {
                Vehicle v = _vehicles[i];
                if (v.Emergency != null || v.Highway != null || v.RiceTrip != null) continue;
                if (v.GarbageDwell > 0f)
                {
                    v.GarbageDwell -= dt;
                    continue;
                }
                if (AdvanceParking(v, dt, i) || FinishVirtualBusAtStop(v, i)) continue;
                if (AdvanceDepotDrive(v, dt))
                {
                    if (v.Drive == DepotDrive.Entering && v.DriveProgress >= 1f) FinishDepotDrive(v, i);
                    continue;
                }
                if (WaitAtBusStop(v, dt) || !TryLeaveBusBay(v)) continue;
                bool followsCurve = TryCurvedMotion(v, out var motion);
                bool highway = _city.Roads.IsHighway(v.Cell.x, v.Cell.y);
                float desiredSpeed = highway ? v.Speed * 1.45f : !followsCurve && v.InDir != v.OutDir ? v.Speed * 0.78f : v.Speed;
                if (!OnAvenueDeck(v) && _city.HasCrosswalk(v.Cell.x, v.Cell.y) &&
                    (_city.Roads.OverpassCrossing(v.Cell.x, v.Cell.y) & (RoadConnections)(1 << v.InDir)) == 0)
                    desiredSpeed *= RoadEditRules.CrosswalkSpeed;
                Vehicle blocker = null;
                bool reversingBus = IsReversingBus(v);
                bool busInTurn = reversingBus && v.T < VehicleLaneRules.BusTurnExit;
                bool busApproachingTurn = busInTurn && !VehicleLaneRules.BusCrossing(v.T);
                bool holdBusTurn = false, waitForBay = false;
                Vector2Int nextCell = v.Cell + Dir2D[v.OutDir];
                RoadConnections median = _city.Roads.GetAvenueMedian(v.Cell.x, v.Cell.y);
                TryPlanBusPass(v, nextCell, median);
                bool straightAvenue = IsStableAvenueLane(v, median);
                for (int j = 0; j < _vehicles.Count; j++)
                {
                    if (j == i) continue;
                    Vehicle other = _vehicles[j];
                    if (other.Emergency != null || other.Highway != null || other.RiceTrip != null) continue;
                    bool sameCell = other.Cell == v.Cell, exitCell = other.Cell == nextCell;
                    if (!sameCell && !exitCell) continue;
                    if ((sameCell ? OnAvenueDeck(v) : ApproachesAvenueDeck(v, nextCell)) != OnAvenueDeck(other))
                        continue;
                    if (((sameCell ? v.InDir : v.OutDir) >> 1) != (other.InDir >> 1) &&
                        _city.Roads.OverpassCrossing(other.Cell.x, other.Cell.y) != RoadConnections.None) continue;
                    if (!VehicleLaneRules.BlocksLaneWhileBoarding(other.ParkedInBay))
                    {
                        if (exitCell && ApproachesSameBay(v, other))
                        {
                            waitForBay = true;
                            LimitSpeed(0f, other);
                        }
                        continue;
                    }
                    if (exitCell && v.BusPassRoad >= 0 && v.BusPassRoad == CitySimulation.CellIndex(nextCell.x, nextCell.y) &&
                        other.BusPath != null && other.InDir == v.OutDir && other.EntryOuter && other.ExitOuter &&
                        IsStableAvenueLane(other, median) && HasRoomToPassBus(v, other)) continue;
                    if (followsCurve && motion.OnEndJoin && YieldsAtLaneDrop(v, motion, other))
                    {
                        LimitSpeed(0f, other);
                        continue;
                    }
                    if (straightAvenue && other.OutDir == v.OutDir && other.ExitOuter != v.ExitOuter &&
                        (sameCell || _city.Roads.GetAvenueMedian(other.Cell.x, other.Cell.y) == median) &&
                        IsStableAvenueLane(other, median)) continue;
                    float minGapSame = Mathf.Clamp((v.Template.Length + other.Template.Length) * 0.5f / _cellSize + 0.14f, 0.42f, 0.96f);
                    if (busInTurn)
                    {
                        int otherHeading = IsReversingBus(other)
                            ? VehicleLaneRules.BusLaneHeading(other.InDir, other.OutDir, other.T) : other.InDir;
                        if (busApproachingTurn)
                        {
                            if (VehicleLaneRules.BusWaitsForTraffic(sameCell, exitCell, v.OutDir, otherHeading,
                                other.T, minGapSame - 0.04f))
                            {
                                holdBusTurn = true;
                                LimitSpeed(0f, other);
                            }
                            float gap = other.T - v.T;
                            if (sameCell && otherHeading == v.InDir && gap > 0f && gap < minGapSame)
                                LimitSpeed(gap < minGapSame * 0.6f ? 0f : other.CurrentSpeed * 0.82f, other);
                        }
                        // Once the bus enters the crossing, approaching cars wait for it to clear.
                        continue;
                    }
                    if (IsReversingBus(other))
                    {
                        if (VehicleLaneRules.BusCrossing(other.T))
                        {
                            if (VehicleLaneRules.YieldsToCrossingBus(sameCell, v.T)) LimitSpeed(0f, other);
                        }
                        else
                        {
                            int busLane = VehicleLaneRules.BusLaneHeading(other.InDir, other.OutDir, other.T);
                            int approach = sameCell && v.T < 0.5f ? v.InDir : v.OutDir;
                            float gap = sameCell ? other.T - v.T : 1f - v.T + other.T;
                            if (approach == busLane && gap > 0f && gap < minGapSame)
                                LimitSpeed(gap < minGapSame * 0.6f ? 0f : other.CurrentSpeed * 0.82f, other);
                        }
                        continue;
                    }
                    if (sameCell)
                    {
                        if (other.OutDir == v.OutDir && other.T > v.T)
                        {
                            float gap = other.T - v.T;
                            if (gap < minGapSame)
                                LimitSpeed(gap < minGapSame * 0.60f ? 0f : other.CurrentSpeed * 0.82f, other);
                        }
                        else if (VehicleLaneRules.BlocksAcrossCell(v.OutDir, other.InDir, other.OutDir, v.T, other.T))
                        {
                            LimitSpeed(0f, other);
                        }
                    }
                    else
                    {
                        if (other.InDir == v.OutDir)
                        {
                            float gap = (1f - v.T) + other.T;
                            float minGapNext = minGapSame - 0.04f;
                            if (gap < minGapNext)
                                LimitSpeed(gap < minGapNext * 0.60f ? 0f : other.CurrentSpeed * 0.82f, other);
                        }
                        else if (VehicleLaneRules.BlocksEntry(v.OutDir, other.InDir, other.OutDir, v.T, other.T,
                            (int)_city.Roads.GetConnections(nextCell.x, nextCell.y)))
                        {
                            LimitSpeed(0f, other);
                        }
                    }
                }

                bool holdSignal = HoldsAtSignal(v, nextCell);
                if (holdSignal)
                {
                    float distance = Mathf.Max(0f, TrafficLightRules.StopProgress - v.T) * _cellSize;
                    desiredSpeed = Mathf.Min(desiredSpeed, Mathf.Sqrt(18f * distance));
                }

                float prevSpeed = v.CurrentSpeed;
                v.CurrentSpeed = Mathf.MoveTowards(v.CurrentSpeed, desiredSpeed, 9f * dt);
                v.BlockedBy = blocker;
                v.WaitSeconds = !holdBusTurn && !holdSignal && blocker != null && v.CurrentSpeed <= StoppedSpeed ? v.WaitSeconds + dt : 0f;
                if (!IsFollowed(v) && v.WaitSeconds >= DeadlockSeconds && IsWaitingInCycle(v))
                {
                    // shortcut: clear one vehicle in a closed wait cycle; normal spawning fills the slot.
                    // Never force a car through a blocker or remove traffic that's merely queued.
                    RemoveVehicleAt(i);
                    continue;
                }
                float accel = (v.CurrentSpeed - prevSpeed) / dt;

                void LimitSpeed(float limit, Vehicle other)
                {
                    if (limit >= desiredSpeed) return;
                    desiredSpeed = limit;
                    blocker = other;
                }

                float length = followsCurve ? Mathf.Max(0.1f, motion.Length) : GridPathLength(v);
                bool hasCurve = _city.SegmentAt(v.Cell.x, v.Cell.y) != 0;
                float distMoved = v.CurrentSpeed * dt;
                if (waitForBay) distMoved = Mathf.Min(distMoved, Mathf.Max(0f, 0.58f - v.T) * length);
                if (holdSignal)
                    distMoved = Mathf.Min(distMoved, Mathf.Max(0f, TrafficLightRules.StopProgress - v.T) * length);
                distMoved = AdvanceVehicleProgress(v, distMoved, length, holdBusTurn);
                v.WheelAngle = Mathf.Repeat(v.WheelAngle + (distMoved / Mathf.Max(0.08f, v.Template.WheelRadius)) * Mathf.Rad2Deg, 360f);

                int turnSign = GetTurnSign(v.InDir, v.OutDir);
                float turnWeight = Mathf.Sin(Mathf.Clamp01(v.T) * Mathf.PI);
                float targetRoll = v.Template.IsTwoWheeler
                    ? -turnSign * 14f * turnWeight
                    : turnSign * 3.0f * turnWeight;
                v.Roll = Mathf.MoveTowards(v.Roll, targetRoll, 45f * dt);

                float targetPitch = Mathf.Clamp(-accel * 0.45f, -3.0f, 3.0f);
                v.Pitch = Mathf.MoveTowards(v.Pitch, targetPitch, 22f * dt);

                float targetTrailerYaw = v.Template.HasTrailer ? -turnSign * 19f * turnWeight : 0f;
                v.TrailerYaw = Mathf.MoveTowards(v.TrailerYaw, targetTrailerYaw, 55f * dt);

                if (v.T >= 1f)
                {
                    int plannedExit = v.SignalTurn >= 0 ? v.SignalTurn : v.NextAvenueExit;
                    v.SignalTurn = v.SignalApproach = -1;
                    v.EntryOuter = v.ExitOuter;
                    v.EnteredThroughMedian = ArrivalAtNextCell(v) == RoadEditRules.ViaMedian;
                    v.Cell += Dir2D[v.OutDir];
                    v.OnAvenueOverpass = ApproachesAvenueDeck(v, v.Cell);
                    v.InDir = v.OutDir;
                    v.T -= 1f;

                    if (v.BusPath != null)
                    {
                        if (!AdvanceBusPath(v)) continue;
                        PlanAvenueLane(v);
                        if (hasCurve || _city.SegmentAt(v.Cell.x, v.Cell.y) != 0)
                            v.T = Mathf.Min(1f, v.T * length / VehiclePathLength(v));
                        continue;
                    }

                    if ((!IsFollowed(v) && !_view.Contains(v.Cell.x, v.Cell.y)) || !IsRoad(v.Cell.x, v.Cell.y))
                    {
                        RemoveVehicleAt(i);
                        continue;
                    }

                    bool finished = v.CarriesCargo ? ++v.RouteStep >= CitySimulation.CargoMaxRoadTiles :
                        v.Route != null ? ++v.RouteStep >= v.Route.Count : --v.LeftToWander <= 0;
                    if (v.GarbageFacility >= 0)
                    {
                        if (finished)
                        {
                            RemoveVehicleAt(i);
                            continue;
                        }
                        if (v.RouteStep == v.GarbagePickupStep || v.RouteStep == v.GarbageSecondPickupStep) v.GarbageDwell = 1.1f;
                    }
                    if (finished && IsFollowed(v) && !v.Parking.HasValue)
                        ContinueFollowedTrip(v);
                    else if (finished)
                    {
                        if (v.FarmDelivery)
                            RemoveVehicleAt(i);
                        else if (v.Parking.HasValue)
                        {
                            if (ParkingRoad(v.Parking.Value) == CitySimulation.CellIndex(v.Cell.x, v.Cell.y))
                                StartParking(v);
                            else RemoveVehicleAt(i);
                        }
                        else if (TryPark(v))
                        {
                            PlanAvenueLane(v);
                        }
                        else RemoveVehicleAt(i);
                        continue;
                    }
                    int arrival = VehicleArrival(v);
                    v.OutDir = OnAvenueDeck(v) ? v.InDir : v.Route != null ? v.Route[v.RouteStep] :
                        plannedExit >= 0 ? plannedExit :
                        v.CarriesCargo ? ChooseCargoExit(v.Cell, v.InDir, arrival) :
                        ChooseOutDir(v.Cell.x, v.Cell.y, v.InDir, arrival);
                    if (v.OutDir < 0) RemoveVehicleAt(i);
                    else
                    {
                        PlanAvenueLane(v);
                        if (hasCurve || _city.SegmentAt(v.Cell.x, v.Cell.y) != 0)
                            v.T = Mathf.Min(1f, v.T * length / VehiclePathLength(v));
                    }
                }
            }

            if (_nightParking) _parkedRenderer.Rebuild(this, 2);
            RenderVehicles();
        }

        internal void UpdateHiddenBusRoutes(float dt)
        {
            if (dt > 0f) UpdateHighwayDrives(dt);
            SyncEmergencyVehicles(dt);
            UpdateBusSchedule(dt);
            SyncRouteVehicles();
            UpdateParkedCars(dt);
            if (dt <= 0f) return;
            for (int i = _vehicles.Count - 1; i >= 0; i--)
            {
                Vehicle bus = _vehicles[i];
                if (bus.BusRouteId == 0 || FinishVirtualBusAtStop(bus, i)) continue;
                if (AdvanceDepotDrive(bus, dt))
                {
                    if (bus.Drive == DepotDrive.Entering && bus.DriveProgress >= 1f) FinishDepotDrive(bus, i);
                    continue;
                }
                if (WaitAtBusStop(bus, dt) || !TryLeaveBusBay(bus, busesOnly: true)) continue;
                float length = VehiclePathLength(bus);
                bus.CurrentSpeed = Mathf.MoveTowards(bus.CurrentSpeed, bus.Speed, 9f * dt);
                Vector2Int next = bus.Cell + Dir2D[bus.OutDir];
                float distance = bus.CurrentSpeed * dt;
                if (!OnAvenueDeck(bus) && _city.HasCrosswalk(bus.Cell.x, bus.Cell.y)) distance *= RoadEditRules.CrosswalkSpeed;
                foreach (Vehicle other in _routeVehicles.Values)
                    if (!ApproachesAvenueDeck(bus, next) && other.ParkedInBay && other.Cell == next && ApproachesSameBay(bus, other))
                        distance = Mathf.Min(distance, Mathf.Max(0f, 0.58f - bus.T) * length);
                if (HoldsAtSignal(bus, next, busesOnly: true))
                {
                    distance = Mathf.Min(distance, Mathf.Max(0f, TrafficLightRules.StopProgress - bus.T) * length);
                    if (distance == 0f) bus.CurrentSpeed = 0f;
                }
                AdvanceVehicleProgress(bus, distance, length);
                if (bus.T < 1f) continue;
                bus.EntryOuter = bus.ExitOuter;
                bus.EnteredThroughMedian = ArrivalAtNextCell(bus) == RoadEditRules.ViaMedian;
                bus.Cell += Dir2D[bus.OutDir];
                bus.OnAvenueOverpass = ApproachesAvenueDeck(bus, bus.Cell);
                bus.InDir = bus.OutDir;
                bus.T -= 1f;
                if (!AdvanceBusPath(bus)) continue;
                PlanAvenueLane(bus);
                bus.T = Mathf.Min(1f, bus.T * length / VehiclePathLength(bus));
            }
        }

        private bool HoldsAtSignal(Vehicle v, Vector2Int next, bool busesOnly = false)
        {
            if (ApproachesAvenueDeck(v, next)) return false;
            int anchor = _city.TrafficLightAnchor(next.x, next.y);
            if (anchor < 0 || _city.TrafficLightAnchor(v.Cell.x, v.Cell.y) == anchor) return false;
            int turn = NextSignalTurn(v, next);
            bool right = turn >= 0 && TrafficLightRules.IsRightTurn(v.OutDir, turn) &&
                _city.TrafficLightAnchor(next.x + Dir2D[turn].x, next.y + Dir2D[turn].y) != anchor;
            var phase = _city.GetSignalPhase(anchor);
            if (!TrafficLightRules.CanDrive(phase, v.OutDir, right, clear: true)) return true;
            if (!busesOnly && right && SignalPedestrians?.HasPedestrianInSignal(anchor) == true) return true;

            int ax = anchor / CitySimulation.GridSize, az = anchor % CitySimulation.GridSize;
            foreach (Vehicle other in _vehicles)
            {
                if (other == v || other.Highway != null || other.ParkedInBay || OnAvenueDeck(other) ||
                    busesOnly && other.BusPath == null) continue;
                if (_city.TrafficLightAnchor(other.Cell.x, other.Cell.y) == anchor) return true;
                if (other.T >= 0.38f || Mathf.Abs(other.Cell.x - ax) > 2 || Mathf.Abs(other.Cell.y - az) > 2) continue;
                Vector2Int from = other.Cell - Dir2D[other.InDir];
                // A queue spilling back from an exit must clear before any car can enter.
                if (_city.TrafficLightAnchor(from.x, from.y) == anchor) return true;
                if (right && other.Cell == next + Dir2D[turn]) return true;
            }
            return false;
        }

        private int NextSignalTurn(Vehicle v, Vector2Int next)
        {
            if (v.BusPath != null)
                return NextBusExit(v);
            if (v.Route != null)
                return v.RouteStep + 1 < v.Route.Count ? v.Route[v.RouteStep + 1] : -1;
            if (v.NextAvenueExit >= 0) return v.NextAvenueExit;
            int key = CitySimulation.CellIndex(next.x, next.y);
            if (v.SignalApproach == key) return v.SignalTurn;
            v.SignalApproach = key;
            int arrival = ArrivalAtNextCell(v);
            v.SignalTurn = v.CarriesCargo ? ChooseCargoExit(next, v.OutDir, arrival) :
                ChooseOutDir(next.x, next.y, v.OutDir, arrival: arrival);
            return v.SignalTurn;
        }

        private static bool WaitAtBusStop(Vehicle vehicle, float dt)
        {
            if (vehicle.BusDwell <= 0f) return false;
            vehicle.BusDwell = Mathf.Max(0f, vehicle.BusDwell - dt);
            return true;
        }

        private bool TryLeaveBusBay(Vehicle bus, bool busesOnly = false)
        {
            if (!bus.ParkedInBay) return true;
            Vector2Int step = Dir2D[bus.InDir];
            foreach (Vehicle other in _vehicles)
            {
                if (other == bus || other.Highway != null || other.ParkedInBay || (busesOnly && other.BusPath == null)) continue;
                if (other.InDir != bus.InDir && other.OutDir != bus.InDir) continue;
                int offset;
                if (other.Cell == bus.Cell) offset = 0;
                else if (other.Cell == bus.Cell - step) offset = -1;
                else if (other.Cell == bus.Cell + step) offset = 1;
                else continue;
                float gap = offset + other.T - bus.T;
                float clearance = (bus.Template.Length + other.Template.Length) * 0.5f / _cellSize + 0.1f;
                if (!VehicleLaneRules.IsAvenuePassGapClear(gap, clearance)) return false;
            }
            bus.ParkedInBay = false;
            return true;
        }

        private static bool ApproachesSameBay(Vehicle vehicle, Vehicle parked)
        {
            if (vehicle.BusPath == null || vehicle.OutDir != parked.InDir) return false;
            int next = NextBusStep(vehicle.BusPath, vehicle.RouteStep);
            return next >= 0 && vehicle.BusPath.StopSteps.Length != 0 && vehicle.BusPath.StopSteps[vehicle.NextBusStop] == next &&
                vehicle.BusPath.Directions[next] == parked.InDir;
        }

        private static bool IsReversingBus(Vehicle vehicle) =>
            vehicle.BusPath != null && VehicleLaneRules.IsUTurn(vehicle.InDir, vehicle.OutDir);

        private static bool IsBusBoardingHere(Vehicle bus, int step)
        {
            if (bus.BusPath == null || bus.BusPath.StopSteps.Length == 0) return false;
            return step == bus.BusPath.StopSteps[bus.NextBusStop] ||
                (bus.BusDwell > 0f && step == bus.RouteStep);
        }

        private float AdvanceVehicleProgress(Vehicle vehicle, float distance, float length, bool holdBusTurn = false)
        {
            bool stoppedAtBusStop = false;
            float travel = distance / Mathf.Max(length, 0.1f);
            if (holdBusTurn)
                travel = Mathf.Min(travel, Mathf.Max(0f, VehicleLaneRules.BusTurnEntry - 0.001f - vehicle.T));
            BusPath path = vehicle.BusPath;
            float stop = VehicleLaneRules.BusStopProgress(vehicle.InDir, vehicle.OutDir);
            bool atStop = path != null && path.StopSteps.Length != 0 && vehicle.RouteStep == path.StopSteps[vehicle.NextBusStop];
            bool beforeSignal = path != null && !atStop && BoardsBeforeSignal(vehicle, vehicle.RouteStep);
            if (beforeSignal) stop = TrafficLightRules.StopProgress;
            if ((atStop || beforeSignal) && vehicle.T + travel >= stop)
            {
                vehicle.NextBusStop = (vehicle.NextBusStop + 1) % path.StopSteps.Length;
                if (atStop && SignalAnchorForRoad(path.Roads[vehicle.RouteStep]) >= 0)
                {
                    // A signal may have been installed while the bus was already in the junction.
                    vehicle.T += travel;
                    return travel * length;
                }
                travel = Mathf.Max(0f, stop - vehicle.T);
                vehicle.ParkedInBay = atStop && vehicle.PullIntoBay &&
                    _city.CanBoardInBusBay(vehicle.Cell.x, vehicle.Cell.y, vehicle.InDir);
                vehicle.BusDwell = 0.9f;
                stoppedAtBusStop = true;
                vehicle.CurrentSpeed = 0f;
                vehicle.WaitSeconds = 0f;
                vehicle.BlockedBy = null;
            }
            vehicle.T += travel;
            if (stoppedAtBusStop && BusStopped != null) BusStopped(ComputeWorldPos(vehicle));
            return travel * length;
        }

        private bool BoardsBeforeSignal(Vehicle bus, int fromStep)
        {
            BusPath path = bus.BusPath;
            if (path.StopSteps.Length == 0) return false;
            int target = path.StopSteps[bus.NextBusStop];
            int anchor = SignalAnchorForRoad(path.Roads[target]);
            if (target == fromStep || anchor < 0 || SignalAnchorForRoad(path.Roads[fromStep]) == anchor) return false;
            int step = fromStep;
            for (int ahead = 0; ahead < 4; ahead++)
            {
                step = NextBusStep(path, step);
                if (step < 0 || SignalAnchorForRoad(path.Roads[step]) != anchor) return false;
                if (step == target) return true;
            }
            return false;
        }

        private int SignalAnchorForRoad(int road) =>
            _city.TrafficLightAnchor(road / CitySimulation.GridSize, road % CitySimulation.GridSize);

        private static int NextBusStep(BusPath path, int step) =>
            step + 1 < path.Directions.Length ? step + 1 : path.LoopStart;

        private static int NextBusExit(Vehicle bus)
        {
            int step = NextBusStep(bus.BusPath, bus.RouteStep);
            return step < 0 ? -1 : bus.BusPath.Directions[step];
        }

        private bool AdvanceBusPath(Vehicle bus)
        {
            int step = NextBusStep(bus.BusPath, bus.RouteStep);
            bus.PullToCurb = bus.PullIntoBay = false;
            if (step < 0)
            {
                bus.Drive = DepotDrive.Entering;
                bus.DriveProgress = 0f;
                return false;
            }
            bool finishedLoop = bus.RouteStep == bus.BusPath.Directions.Length - 1 &&
                bus.BusPath.LoopStart == step;
            bus.RouteStep = step;
            bus.OutDir = bus.BusPath.Directions[step];
            if (bus.NightReturnRequested && finishedLoop && bus.Depot != null && ReturnAfterBusLoop(bus))
                return bus.Drive == DepotDrive.None;
            return true;
        }

        private static bool AdvanceDepotDrive(Vehicle bus, float dt)
        {
            if (bus.Drive == DepotDrive.None) return false;
            bus.DriveProgress = Mathf.Min(1f, bus.DriveProgress + dt * 1.2f);
            if (bus.DriveProgress >= 1f && bus.Drive == DepotDrive.Leaving) bus.Drive = DepotDrive.None;
            return true;
        }

        private static int GetTurnSign(int inDir, int outDir)
        {
            if (inDir == outDir) return 0;
            if (outDir == (inDir ^ 1)) return -1;
            return Vector3.Dot(Right3D[inDir], Dir3D[outDir]) > 0f ? 1 : -1;
        }

        private int VisibleOrdinaryTarget() =>
            Mathf.RoundToInt(_targetCount * StreetActivity.Factor(_clockMinutes));

        private void Recount()
        {
            _candidates.Clear();
            _candidateWeight = 0;
            int developed = 0;
            long summedTraffic = 0;

            for (int x = _view.MinX; x <= _view.MaxX; x++)
            {
                for (int z = _view.MinZ; z <= _view.MaxZ; z++)
                {
                    CityCell cell = _city.GetCell(x, z);
                    if (cell.Type == CellType.Road)
                    {
                        if (cell.RoadType != RoadType.Highway && _city.Roads.GetConnections(x, z) != RoadConnections.None &&
                            _city.Roads.OverpassCrossing(x, z) == RoadConnections.None)
                        {
                            int load = _city.GetPrivateTrafficLoad(x, z);
                            int weight = VehicleLaneRules.CarSpawnWeight(load);
                            summedTraffic += load;
                            _candidateWeight += weight;
                            _candidates.Add(new RoadCandidate
                            {
                                Cell = new Vector2Int(x, z),
                                District = DetectDistrict(x, z),
                                Weight = weight
                            });
                        }
                    }
                    else if (cell.Type != CellType.Empty && !CitySimulation.IsTransitStop(cell.Model) && cell.Height > 0f)
                    {
                        developed++;
                    }
                }
            }

            _targetCount = VehicleLaneRules.VisibleCarCount(_candidates.Count, developed, summedTraffic,
                DaytimeVehicles);
        }

        private VehicleCategory DetectDistrict(int x, int z)
        {
            VehicleCategory fallback = VehicleCategory.Any;
            for (int dx = -2; dx <= 2; dx++)
            {
                int nx = x + dx;
                if (nx < 0 || nx >= CitySimulation.GridSize) continue;
                for (int dz = -2; dz <= 2; dz++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int nz = z + dz;
                    if (nz < 0 || nz >= CitySimulation.GridSize) continue;
                    CityCell c = _city.GetCell(nx, nz);
                    if (c.Type == CellType.CivicService || c.Type == CellType.School)
                        return VehicleCategory.Civic;
                    if (c.Type == CellType.Industrial || c.Type == CellType.PowerPlant)
                        return VehicleCategory.Industrial;
                    if (c.Type == CellType.Commercial)
                        fallback = VehicleCategory.Commercial;
                    else if (c.Type == CellType.Residential && fallback == VehicleCategory.Any)
                        fallback = VehicleCategory.Residential;
                }
            }
            return fallback;
        }

        private void ContinueFollowedTrip(Vehicle vehicle)
        {
            // Once the visual delivery or commute ends, use the same rules as ordinary wandering traffic.
            if (vehicle.FarmDelivery) _activeFarmTrucks--;
            vehicle.FarmDelivery = vehicle.CarriesCargo = false;
            vehicle.Route = null;
            vehicle.RouteStep = 0;
            vehicle.LeftToWander = 9;
        }

        private void RemoveVehicleAt(int index, int parkingCell = -1, ParkedVehiclePose? parked = null)
        {
            Vehicle vehicle = _vehicles[index];
            if (IsFollowed(vehicle))
            {
                if (parked is ParkedVehiclePose pose)
                {
                    _followPosition = pose.Position;
                    _followTangent = Quaternion.Euler(0f, pose.Turns * 90f, 0f) * Vector3.forward;
                }
                else if (vehicle.Highway != null || (uint)vehicle.OutDir < 4 && IsRoad(vehicle.Cell.x, vehicle.Cell.y))
                    SampleVehicle(vehicle, out _followPosition, out _followTangent);
                // A stopped target stays visible and selectable by the camera without blocking live traffic.
                _stoppedFollowVehicle = new Vehicle
                {
                    Id = vehicle.Id,
                    Template = vehicle.Template,
                    InDir = vehicle.InDir,
                    OutDir = vehicle.InDir,
                    WheelAngle = vehicle.WheelAngle,
                    TrailerYaw = vehicle.TrailerYaw
                };
                _followParkingCell = parkingCell;
            }
            if (vehicle.BusRouteId != 0) _routeVehicles.Remove(vehicle.BusRouteId);
            ReleaseParking(vehicle);
            vehicle.BlockedBy = null;
            vehicle.WaitSeconds = 0f;
            _vehicles.RemoveAt(index);
            if (vehicle.FarmDelivery) ReturnFarmTruck(vehicle);
            if (vehicle.Highway != null) ReturnHighwayDriver(vehicle);
            _topologyDirty = true;
        }

        private void SyncRouteVehicles()
        {
            var routes = _city.BusRoutes;
            if (_lastBusRouteVersion != _city.BusRouteVersion)
            {
                _lastBusRouteVersion = _city.BusRouteVersion;
                SyncParkedBuses(routes);
                for (int i = _vehicles.Count - 1; i >= 0; i--)
                {
                    Vehicle bus = _vehicles[i];
                    if (bus.BusRouteId == 0) continue;
                    BusRoute route = null;
                    foreach (var candidate in routes)
                        if (candidate.Id == bus.BusRouteId)
                        {
                            route = candidate;
                            break;
                        }
                    if (route == null && TrySendBusToDepot(bus))
                    {
                        bus.NightReturnRequested = false;
                        bus.ParkingForNight = false;
                        continue;
                    }
                    if (route?.Active == true && route.Path == bus.ServicePath && route.Depot == bus.Depot)
                    {
                        if (route.Depot != null) bus.DepotSlot = DepotSlot(routes, route);
                        continue;
                    }
                    if (!IsFollowed(bus) || !TryContinueFormerRouteBus(bus)) RemoveVehicleAt(i);
                }
            }
            for (int i = 0; i < routes.Count; i++)
            {
                BusRoute route = routes[i];
                if (!route.Active || _routeVehicles.ContainsKey(route.Id)) continue;
                if (_busRest)
                {
                    if (route.Depot != null) ParkBus(route.Id, route.Depot.Depot, DepotSlot(routes, route));
                    continue;
                }
                if (_staggerBusDepartures && _nextBusDeparture > 0f) break;
                if (route.Depot != null)
                {
                    int gate = route.Depot.Gate;
                    if (IsSpawnOccupied(new Vector2Int(gate / CitySimulation.GridSize, gate % CitySimulation.GridSize))) continue;
                }
                BusPath path = DeparturePath(route);
                int step = 0;
                int startAnchor = SignalAnchorForRoad(path.Roads[0]);
                if (route.Depot == null && startAnchor >= 0)
                {
                    int previous = path.Roads.Length - 1;
                    while (previous > 0 && SignalAnchorForRoad(path.Roads[previous]) == startAnchor) previous--;
                    step = previous;
                }
                int road = path.Roads[step];
                var cell = new Vector2Int(road / CitySimulation.GridSize, road % CitySimulation.GridSize);
                if (IsSpawnOccupied(cell)) continue;
                VehicleTemplate template = VehicleMeshFactory.RouteBus;
                var bus = new Vehicle
                {
                    BusRouteId = route.Id,
                    BusPath = path,
                    ServicePath = route.Path,
                    Depot = route.Depot,
                    DepotSlot = route.Depot == null ? 0 : DepotSlot(routes, route),
                    BusStops = route.Stops,
                    Cell = cell,
                    RouteStep = step,
                    InDir = route.Depot == null ? path.Directions[(step + path.Directions.Length - 1) % path.Directions.Length]
                        : DepotExitHeading(route.Depot),
                    OutDir = path.Directions[step],
                    Drive = route.Depot == null ? DepotDrive.None : DepotDrive.Leaving,
                    Speed = template.Speed,
                    Template = template
                };
                bus.EntryOuter = (int)RoadGraph.AvenueForward(_city.Roads.GetAvenueMedian(cell.x, cell.y)) ==
                    1 << bus.InDir;
                PlanAvenueLane(bus);
                bus.Id = _parkedBuses.TryGetValue(route.Id, out var parked) && parked.VehicleId != 0
                    ? parked.VehicleId : ++_nextVehicleId;
                if (IsFollowed(bus)) ReleaseStoppedFollowVehicle();
                _vehicles.Add(bus);
                _routeVehicles.Add(route.Id, bus);
                RemoveParkedBus(route.Id);
                _topologyDirty = true;
                if (_staggerBusDepartures)
                {
                    _nextBusDeparture = BusDepartureGap;
                    break;
                }
            }
        }

        private bool TryContinueFormerRouteBus(Vehicle bus)
        {
            if (bus.Drive != DepotDrive.None || !IsRoad(bus.Cell.x, bus.Cell.y)) return false;
            int arrival = VehicleArrival(bus);
            var exits = _city.Roads.GetVehicleTurns(bus.Cell.x, bus.Cell.y, arrival);
            if ((exits & (RoadConnections)(1 << bus.OutDir)) == 0)
            {
                int exit = ChooseOutDir(bus.Cell.x, bus.Cell.y, bus.InDir, arrival: arrival);
                if (exit < 0) return false;
                bus.OutDir = exit;
            }
            _routeVehicles.Remove(bus.BusRouteId);
            bus.BusRouteId = 0;
            bus.BusPath = bus.ServicePath = null;
            bus.Depot = null;
            bus.NightReturnRequested = bus.ParkingForNight = false;
            bus.PullToCurb = bus.PullIntoBay = bus.ParkedInBay = false;
            bus.BusDwell = 0f;
            bus.SignalTurn = bus.SignalApproach = bus.BusPassRoad = -1;
            ContinueFollowedTrip(bus);
            PlanAvenueLane(bus);
            return true;
        }

        private static BusPath DeparturePath(BusRoute route)
        {
            int[] departure = route.Depot?.Departure;
            if (departure == null || departure.Length == 0) return route.Path;
            BusPath loop = route.Path;
            int prefix = departure.Length;
            var directions = new int[prefix + loop.Directions.Length];
            var roads = new int[directions.Length];
            var stops = new int[loop.StopSteps.Length];
            Array.Copy(departure, directions, prefix);
            Array.Copy(loop.Directions, 0, directions, prefix, loop.Directions.Length);
            Array.Copy(loop.Roads, 0, roads, prefix, loop.Roads.Length);
            int road = route.Depot.Gate;
            for (int i = 0; i < prefix; i++)
            {
                roads[i] = road;
                road += Dir2D[departure[i]].x * CitySimulation.GridSize + Dir2D[departure[i]].y;
            }
            for (int i = 0; i < stops.Length; i++) stops[i] = loop.StopSteps[i] + prefix;
            return new BusPath(roads, directions, stops, prefix);
        }

        private bool TrySendBusToDepot(Vehicle bus)
        {
            if (bus.Depot == null || _city.GetCell(bus.Depot.Depot / CitySimulation.GridSize,
                bus.Depot.Depot % CitySimulation.GridSize).Model != BuildingModel.BusDepot)
                return false;
            if (bus.Drive == DepotDrive.Entering) return true;
            if (bus.Drive == DepotDrive.Leaving)
            {
                bus.DriveProgress = 1f - bus.DriveProgress;
                bus.Drive = DepotDrive.Entering;
                return true;
            }

            // Finish the current road segment and respect the approach heading at the next junction.
            Vector2Int next = bus.Cell + Dir2D[bus.OutDir];
            int nextRoad = CitySimulation.CellIndex(next.x, next.y);
            if (!IsRoad(bus.Cell.x, bus.Cell.y) || !IsRoad(next.x, next.y) ||
                ((int)_city.Roads.GetVehicleTurns(bus.Cell.x, bus.Cell.y, VehicleArrival(bus)) & (1 << bus.OutDir)) == 0 ||
                !_city.TryReturnBus(bus.Depot.Depot, bus.Depot.ReturnGate, nextRoad, ArrivalAtNextCell(bus),
                    out _, out int[] returnDirections))
                return false;
            var directions = new int[returnDirections.Length + 1];
            directions[0] = bus.OutDir;
            Array.Copy(returnDirections, 0, directions, 1, returnDirections.Length);
            bus.BusPath = BuildReturnPath(CitySimulation.CellIndex(bus.Cell.x, bus.Cell.y), directions);
            bus.RouteStep = 0;
            bus.BusDwell = 0f;
            PlanAvenueLane(bus);
            return true;
        }

        private Vector2Int DepotTile(int depot, int gate)
        {
            int x = gate / CitySimulation.GridSize, z = gate % CitySimulation.GridSize;
            BuildingLot lot = _city.GetBuildingLot(depot / CitySimulation.GridSize, depot % CitySimulation.GridSize);
            return new Vector2Int(Mathf.Clamp(x, lot.MinX, lot.MaxX), Mathf.Clamp(z, lot.MinZ, lot.MaxZ));
        }

        private int DepotExitHeading(BusDepotConnection depot)
        {
            Vector2Int tile = DepotTile(depot.Depot, depot.Gate);
            int dx = depot.Gate / CitySimulation.GridSize - tile.x;
            int dz = depot.Gate % CitySimulation.GridSize - tile.y;
            return dx < 0 ? 0 : dx > 0 ? 1 : dz < 0 ? 2 : 3;
        }

        private bool IsSpawnOccupied(Vector2Int cell)
        {
            foreach (var vehicle in _vehicles)
                if (vehicle.Highway == null && vehicle.Cell == cell) return true;
            return false;
        }

        private static bool IsWaitingInCycle(Vehicle start)
        {
            Vehicle current = start.BlockedBy;
            for (int i = 0; i < MaxVehicles && current != null && current.WaitSeconds > 0f; i++)
            {
                if (current == start) return true;
                current = current.BlockedBy;
            }
            return false;
        }

        private bool TrySpawn()
        {
            if (_candidates.Count == 0 || _vehicles.Count >= MaxVehicles) return false;

            _occupied.Clear();
            for (int i = 0; i < _vehicles.Count; i++)
                if (_vehicles[i].Highway == null && _vehicles[i].Emergency?.Visible != false) _occupied.Add(_vehicles[i].Cell);

            int roll = _rng.Next(_candidateWeight), start = 0;
            while (roll >= _candidates[start].Weight) roll -= _candidates[start++].Weight;
            for (int offset = 0; offset < _candidates.Count; offset++)
            {
                RoadCandidate cand = _candidates[(start + offset) % _candidates.Count];
                Vector2Int cell = cand.Cell;
                if (_occupied.Contains(cell) || _city.TrafficLightAnchor(cell.x, cell.y) >= 0) continue;

                RoadConnections conns = _city.Roads.GetVehicleExits(cell.x, cell.y);
                int count = 0;
                for (int d = 0; d < 4; d++)
                {
                    if (((int)conns & (1 << d)) != 0)
                        _dirScratch[count++] = d;
                }
                if (count == 0) continue;

                List<int> route = PlanTrip(cell);
                int outDir = route != null ? route[0] : _dirScratch[_rng.Next(count)];
                VehicleTemplate tpl = VehicleMeshFactory.PickOrdinary(_rng, cand.District);
                var vehicle = new Vehicle
                {
                    Route = route,
                    HomeRoad = cell,
                    LeftToWander = _rng.Next(8, 18),
                    Cell = cell,
                    InDir = SpawnHeading(cell, outDir),
                    OutDir = outDir,
                    T = 0.5f,
                    Speed = tpl.Speed,
                    CurrentSpeed = tpl.Speed,
                    Phase = (float)_rng.NextDouble() * 6.283f,
                    Template = tpl
                };
                vehicle.EntryOuter = vehicle.Phase >= Mathf.PI;
                PlanAvenueLane(vehicle);
                vehicle.Id = ++_nextVehicleId;
                _vehicles.Add(vehicle);
                _topologyDirty = true;
                return true;
            }

            return false;
        }

        private static int VehicleArrival(Vehicle v) => v.EnteredThroughMedian ? RoadEditRules.ViaMedian : v.InDir;

        private int ArrivalAtNextCell(Vehicle v) => _city.Roads.NextArrival(v.Cell.x, v.Cell.y, v.InDir, v.OutDir);

        private int ChooseCargoExit(Vector2Int cell, int incoming, int arrival = -1)
        {
            int exits = (int)(_city.GetCargoExits(cell.x, cell.y, out _) &
                _city.Roads.GetVehicleTurns(cell.x, cell.y, arrival < 0 ? incoming : arrival));
            int reverse = incoming < 0 ? 0 : 1 << (incoming ^ 1);
            exits &= ~reverse;
            int count = 0, chosen = -1;
            for (int i = 0; i < 4; i++)
                if ((exits & (1 << i)) != 0 && _rng.Next(++count) == 0)
                    chosen = i;
            return chosen;
        }

        // Commute from the spawn road to a road beside jobs (shops, industry, services) when one is reachable.
        private List<int> PlanTrip(Vector2Int origin)
        {
            if (_candidates.Count < 2) return null;
            Vector2Int goal = origin;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                RoadCandidate cand = _candidates[_rng.Next(_candidates.Count)];
                if (cand.Cell == origin) continue;
                goal = cand.Cell;
                if (cand.District != VehicleCategory.Residential && cand.District != VehicleCategory.Any) break;
            }
            var route = new List<int>();
            return goal != origin && _city.Roads.TryFindPath(origin.x, origin.y, goal.x, goal.y, route) && route.Count > 0
                ? route : null;
        }

        private void ValidateRoadVehicles()
        {
            for (int i = _vehicles.Count - 1; i >= 0; i--)
            {
                Vehicle v = _vehicles[i];
                if (v.Emergency != null || v.Highway != null || v.BusRouteId != 0 || v.RiceTrip != null) continue;
                if (v.GarbageFacility >= 0)
                {
                    RemoveVehicleAt(i);
                    continue;
                }
                if (v.FarmDelivery)
                {
                    if (v.FarmRoadVersion == _city.Roads.Version) continue;
                    if (!IsFollowed(v))
                    {
                        RemoveVehicleAt(i);
                        continue;
                    }
                    ContinueFollowedTrip(v);
                }
                if ((!IsFollowed(v) && !_view.Contains(v.Cell.x, v.Cell.y)) || !IsRoad(v.Cell.x, v.Cell.y))
                {
                    RemoveVehicleAt(i);
                    continue;
                }

                RoadConnections conns = _city.Roads.GetVehicleTurns(v.Cell.x, v.Cell.y, VehicleArrival(v));
                v.BlockedBy = null;
                v.WaitSeconds = 0f;
                v.SignalTurn = v.SignalApproach = -1;
                v.BusPassRoad = -1;
                ReleaseParking(v);
                if (v.ParkingMotion == CarParkingMotion.PullingIn) v.ParkingMotion = CarParkingMotion.None;
                v.Route = null; // the road network changed, so the planned route may be cut; wander instead
                if (OnAvenueDeck(v)) v.OutDir = v.InDir;
                else if (v.CarriesCargo) v.OutDir = ChooseCargoExit(v.Cell, v.InDir, VehicleArrival(v));
                else if (((int)conns & (1 << v.OutDir)) == 0)
                    v.OutDir = ChooseOutDir(v.Cell.x, v.Cell.y, v.InDir, arrival: VehicleArrival(v));
                if (v.OutDir < 0) RemoveVehicleAt(i);
                else PlanAvenueLane(v);
            }
        }

        private int ChooseOutDir(int x, int z, int inDir, int arrival = -1)
        {
            RoadConnections conns = _city.Roads.GetVehicleTurns(x, z, arrival < 0 ? inDir : arrival);
            int reverse = inDir ^ 1;
            int count = 0;

            for (int d = 0; d < 4; d++)
            {
                if (d == reverse) continue;
                if (((int)conns & (1 << d)) == 0) continue;

                _dirScratch[count++] = d;
                if (d == inDir)
                    _dirScratch[count++] = d;
            }

            return count != 0 ? _dirScratch[_rng.Next(count)] : ((int)conns & (1 << reverse)) != 0 ? reverse : -1;
        }

        private int SpawnHeading(Vector2Int cell, int exit)
        {
            RoadConnections forward = RoadGraph.AvenueForward(_city.Roads.GetAvenueMedian(cell.x, cell.y));
            if (forward != RoadConnections.None)
            {
                for (int d = 0; d < 4; d++)
                    if ((int)forward == 1 << d) return d;
            }
            RoadConnections links = _city.Roads.GetConnections(cell.x, cell.y);
            int degree = 0;
            for (int direction = 0; direction < 4; direction++)
                if (((int)links & (1 << direction)) != 0) degree++;
            return VehicleLaneRules.SpawnHeading(exit, (int)links, degree);
        }

        private float LaneOffset(Vehicle vehicle, Vector2Int neighbor) =>
            IsAvenue(vehicle.Cell) && IsAvenue(neighbor) ? AvenueLane(vehicle) : 0.17f;

        private bool IsStableAvenueLane(Vehicle vehicle, RoadConnections median)
        {
            if (vehicle.EntryOuter != vehicle.ExitOuter &&
                (vehicle.BusPassRoad < 0 || vehicle.T < VehicleLaneRules.AvenuePassEnd))
                return false;
            return HasContinuousAvenueLanes(vehicle, median);
        }

        private bool HasContinuousAvenueLanes(Vehicle vehicle, RoadConnections median)
        {
            int heading = vehicle.OutDir;
            if (median == RoadConnections.None || vehicle.InDir != heading ||
                (int)RoadGraph.AvenueForward(median) != 1 << heading) return false;
            Vector2Int step = Dir2D[heading], cell = vehicle.Cell;
            // A pedestrian pair also has a seam, but only avenues have an inner passing lane.
            return IsAvenue(cell) && IsAvenue(cell - step) && IsAvenue(cell + step) &&
                _city.SegmentAt(cell.x, cell.y) == 0 &&
                _city.Roads.GetAvenueMedian(cell.x - step.x, cell.y - step.y) == median &&
                _city.Roads.GetAvenueMedian(cell.x + step.x, cell.y + step.y) == median;
        }

        private void TryPlanBusPass(Vehicle car, Vector2Int next, RoadConnections median)
        {
            if (_city.GetCell(car.Cell.x, car.Cell.y).AvenueOverpassStep != 0 ||
                car.BusPath != null || car.BusPassRoad >= 0 || !car.EntryOuter || !car.ExitOuter ||
                !VehicleLaneRules.CanStartAvenuePass(car.T) || !HasContinuousAvenueLanes(car, median) ||
                _city.Roads.IsAvenueCrossing(car.Cell.x, car.Cell.y)) return;

            Vehicle bus = null;
            foreach (Vehicle other in _routeVehicles.Values)
                if (other.Cell == next && IsBusBoardingHere(other, other.RouteStep) &&
                    other.InDir == car.OutDir && other.EntryOuter && other.ExitOuter &&
                    HasContinuousAvenueLanes(other, median) && HasRoomToPassBus(car, other) &&
                    !_city.Roads.IsAvenueCrossing(next.x, next.y) &&
                    !_city.HasCrosswalk(next.x, next.y))
                {
                    bus = other;
                    break;
                }
            if (bus == null) return;

            int turn = car.Route == null ? car.NextAvenueExit :
                car.RouteStep + 1 < car.Route.Count ? car.Route[car.RouteStep + 1] : -1;
            if (turn != car.OutDir) return;
            Vector2Int step = Dir2D[car.OutDir];
            foreach (Vehicle other in _vehicles)
            {
                if (other == car || other == bus || other.Highway != null) continue;
                Vector2Int delta = other.Cell - car.Cell;
                int along = delta.x * step.x + delta.y * step.y;
                if (along < -1 || along > 2 || delta != step * along) continue;
                if (other.InDir != car.InDir || other.OutDir != car.OutDir ||
                    !other.EntryOuter || !other.ExitOuter)
                {
                    float clearance = (car.Template.Length + other.Template.Length) * 0.5f / _cellSize + 0.35f;
                    if (!VehicleLaneRules.IsAvenuePassGapClear(along + other.T - car.T, clearance)) return;
                    // A car already in the inner lane beside the bus can complete its pass first.
                    if (along > 0 && along + other.T <= 1f + bus.T + clearance) return;
                }
            }
            car.BusPassRoad = CitySimulation.CellIndex(next.x, next.y);
            car.PassStart = car.T;
            car.ExitOuter = false;
        }

        private bool HasRoomToPassBus(Vehicle car, Vehicle bus)
        {
            float clearance = (car.Template.Length + bus.Template.Length) * 0.5f / _cellSize + 0.04f;
            return 1f - VehicleLaneRules.AvenuePassEnd + bus.T >= clearance;
        }

        private void PlanAvenueLane(Vehicle vehicle)
        {
            vehicle.ExitOuter = vehicle.EntryOuter;
            vehicle.EnteringAvenueOverpass = false;
            vehicle.NextAvenueExit = -1;
            if (vehicle.BusPassRoad >= 0 && CitySimulation.CellIndex(vehicle.Cell.x, vehicle.Cell.y) != vehicle.BusPassRoad)
                vehicle.BusPassRoad = -1;
            vehicle.PullToCurb = ShouldPullToStreetCurb(vehicle);
            vehicle.PullIntoBay = vehicle.PullToCurb && vehicle.InDir == vehicle.OutDir &&
                _city.CanBoardInBusBay(vehicle.Cell.x, vehicle.Cell.y, vehicle.InDir);
            int heading = vehicle.OutDir;
            if (heading < 0) return;
            Vector2Int next = vehicle.Cell + Dir2D[heading];
            RoadConnections median = _city.Roads.GetAvenueMedian(next.x, next.y);
            if (!IsAvenue(next) || (int)RoadGraph.AvenueForward(median) != 1 << heading) return;

            CityCell here = _city.GetCell(vehicle.Cell.x, vehicle.Cell.y);
            bool onDeck = OnAvenueDeck(vehicle);
            bool onSpan = _city.TryGetAvenueOverpassProfile(next.x, next.y, out _);
            if (onDeck || onSpan)
            {
                vehicle.EnteringAvenueOverpass = onSpan && (onDeck ||
                    CitySimulation.AvenueOverpassApproach(here, heading) && PlansAvenueOverpass(vehicle, heading));
                vehicle.ExitOuter = !vehicle.EnteringAvenueOverpass && !onDeck;
                return;
            }

            int turn;
            if (vehicle.BusPath != null)
            {
                int nextStep = NextBusStep(vehicle.BusPath, vehicle.RouteStep);
                turn = nextStep < 0 ? -1 : vehicle.BusPath.Directions[nextStep];
                bool nextCurb = turn == heading &&
                    (IsBusBoardingHere(vehicle, nextStep) || BoardsBeforeSignal(vehicle, nextStep));
                bool currentCurb = vehicle.InDir == heading && vehicle.EntryOuter &&
                    (IsBusBoardingHere(vehicle, vehicle.RouteStep) || BoardsBeforeSignal(vehicle, vehicle.RouteStep));
                if (nextCurb || currentCurb)
                {
                    vehicle.ExitOuter = true;
                    return;
                }
            }
            else if (vehicle.Route != null)
                turn = vehicle.RouteStep + 1 < vehicle.Route.Count ? vehicle.Route[vehicle.RouteStep + 1] : -1;
            else
            {
                turn = vehicle.CarriesCargo ? ChooseCargoExit(next, heading) :
                    ChooseOutDir(next.x, next.y, heading);
                vehicle.NextAvenueExit = turn;
            }
            vehicle.ExitOuter = vehicle.BusPassRoad < 0 &&
                VehicleLaneRules.AvenueOuterLane(vehicle.EntryOuter, heading, turn);
        }

        private bool OnAvenueDeck(Vehicle vehicle) =>
            vehicle.OnAvenueOverpass && _city.TryGetAvenueOverpassProfile(vehicle.Cell.x, vehicle.Cell.y, out _);

        private bool ApproachesAvenueDeck(Vehicle vehicle, Vector2Int next) =>
            vehicle.EnteringAvenueOverpass && _city.TryGetAvenueOverpassProfile(next.x, next.y, out _);

        private bool PlansAvenueOverpass(Vehicle vehicle, int heading)
        {
            if (vehicle.NightReturnRequested || vehicle.Drive != DepotDrive.None) return false;
            if (vehicle.BusPath != null)
            {
                if (!CitySimulation.FollowsAvenueOverpass(vehicle.BusPath.Directions, vehicle.RouteStep, heading))
                    return false;
                for (int i = 0; i <= CitySimulation.OverpassLength; i++)
                    if (IsBusBoardingHere(vehicle, vehicle.RouteStep + i)) return false;
                return true;
            }
            if (vehicle.Route != null)
                return CitySimulation.FollowsAvenueOverpass(vehicle.Route, vehicle.RouteStep, heading);

            // Unrouted cars choose a through trip at the ramp entrance; turning traffic keeps the surface lane.
            if (vehicle.CarriesCargo || vehicle.LeftToWander <= CitySimulation.OverpassLength ||
                vehicle.Parking.HasValue || vehicle.ParkingForNight) return false;
            Vector2Int step = Dir2D[heading];
            for (int i = 1; i < CitySimulation.OverpassLength; i++)
            {
                Vector2Int tile = vehicle.Cell + step * i;
                if (((int)_city.Roads.GetVehicleTurns(tile.x, tile.y, heading) & (1 << heading)) == 0)
                    return false;
            }
            return true;
        }

        private bool ShouldPullToStreetCurb(Vehicle bus)
        {
            if (bus.BusPath == null || !IsBusBoardingHere(bus, bus.RouteStep) ||
                bus.InDir != bus.OutDir && !IsReversingBus(bus)) return false;
            Vector2Int cell = bus.Cell, right = cell + Dir2D[VehicleLaneRules.RightOf(bus.InDir)];
            int stop = bus.BusStops[bus.NextBusStop];
            if (right.x != stop / CitySimulation.GridSize || right.y != stop % CitySimulation.GridSize ||
                _city.Roads.GetAvenueMedian(cell.x, cell.y) != RoadConnections.None ||
                _city.HasCrosswalk(cell.x, cell.y) || _city.SegmentAt(cell.x, cell.y) != 0) return false;
            return (int)_city.Roads.GetConnections(cell.x, cell.y) == (3 << (bus.InDir & 2));
        }

        private float GridLaneOffset(Vehicle vehicle, Vector2Int neighbor, int direction, bool entering) =>
            GridLaneOffset(vehicle, vehicle.Cell, neighbor, direction, entering);

        private float GridLaneOffset(Vehicle vehicle, Vector2Int at, Vector2Int neighbor, int direction, bool entering)
        {
            if (IsPedestrian(at) || IsPedestrian(neighbor))
            {
                bool here = IsPedestrian(at);
                Vector2Int pedestrian = here ? at : neighbor;
                Vector2Int other = here ? neighbor : at;
                RoadConnections seam = _city.Roads.GetAvenueMedian(pedestrian.x, pedestrian.y);
                if (seam != RoadConnections.None)
                {
                    var (dx, dz) = RoadGraph.Offset(seam);
                    float towardSeam = Right3D[direction].x * dx + Right3D[direction].z * dz;
                    if (towardSeam != 0f) return towardSeam * 0.25f;
                    if (other.x == pedestrian.x + dx && other.y == pedestrian.y + dz) return 0f;
                }
                return _city.SegmentAt(pedestrian.x, pedestrian.y) != 0 ? 0.125f : 0.17f;
            }
            if (_city.CanBoardInBusBay(at.x, at.y, direction) ||
                _city.CanBoardInBusBay(neighbor.x, neighbor.y, direction))
                return VehicleLaneRules.BusBayPassingOffset;
            if (!IsAvenue(at) || !IsAvenue(neighbor)) return 0.17f;
            RoadConnections median = _city.Roads.GetAvenueMedian(at.x, at.y);
            RoadConnections nextMedian = _city.Roads.GetAvenueMedian(neighbor.x, neighbor.y);
            if (median == RoadConnections.None || median != nextMedian)
                return AvenueLane(vehicle);
            if ((int)RoadGraph.AvenueForward(median) != 1 << direction) return AvenueLane(vehicle);
            return (entering ? vehicle.EntryOuter : vehicle.ExitOuter) ? 0.25f : -0.20f;
        }

        private static float AvenueLane(Vehicle vehicle) => vehicle.Phase < Mathf.PI ? 0.10f : 0.29f;

        private bool IsAvenue(Vector2Int cell) => (uint)cell.x < CitySimulation.GridSize &&
            (uint)cell.y < CitySimulation.GridSize && _city.GetCell(cell.x, cell.y).RoadType == RoadType.Avenue;

        private bool IsPedestrian(Vector2Int cell) => (uint)cell.x < CitySimulation.GridSize &&
            (uint)cell.y < CitySimulation.GridSize && _city.GetCell(cell.x, cell.y).RoadType == RoadType.Pedestrian;

        private bool TryCurvedMotion(Vehicle vehicle, out CurvedRoadMotion motion)
        {
            motion = default;
            if (IsReversingBus(vehicle)) return false;
            var cell = vehicle.Cell;
            RoadPoint? gridEnter = null, gridExit = null;
            if (_city.SegmentAt(cell.x, cell.y) == 0)
            {
                // Old grid roads only curve where they share a road-end surface with an authored road.
                if (!_city.RoadCurves.TryEndTile(cell.x, cell.y, out _)) return false;
                ComputeCurve(vehicle, out var p0, out _, out var p2);
                gridEnter = new RoadPoint(p0.x / _cellSize, p0.z / _cellSize);
                gridExit = new RoadPoint(p2.x / _cellSize, p2.z / _cellSize);
            }
            RoadPoint? backEdge = null, aheadEdge = null;
            if (_city.RoadCurves.TryEndTile(cell.x, cell.y, out _))
            {
                // A neighbouring tile can use grid motion even when it belongs to an authored segment.
                backEdge = GridLaneEdge(vehicle, cell - Dir2D[vehicle.InDir], vehicle.InDir, atExit: true);
                aheadEdge = GridLaneEdge(vehicle, cell + Dir2D[vehicle.OutDir], vehicle.OutDir, atExit: false);
            }
            return CurvedRoadMotion.TryCreate(_city, cell, vehicle.InDir, vehicle.OutDir,
                    IsAvenue(cell) ? AvenueLane(vehicle) : IsPedestrian(cell) ? 0.125f : 0.17f, LaneOffset(vehicle, cell - Dir2D[vehicle.InDir]),
                    LaneOffset(vehicle, cell + Dir2D[vehicle.OutDir]), _cellSize,
                    vehicle.Route, vehicle.RouteStep, ref vehicle.JunctionLane, out motion, gridEnter, gridExit,
                    backEdge, aheadEdge);
        }

        // Grid fallback at the neighbouring tile, in cell units. The road curve code uses this
        // only when that tile has no ordinary spline for the routed move.
        private RoadPoint? GridLaneEdge(Vehicle vehicle, Vector2Int neighbour, int direction, bool atExit)
        {
            if ((uint)neighbour.x >= CitySimulation.GridSize || (uint)neighbour.y >= CitySimulation.GridSize ||
                _city.RoadCurves.TryEndTile(neighbour.x, neighbour.y, out _) ||
                _city.Roads.GetConnections(neighbour.x, neighbour.y) == RoadConnections.None) return null;
            float half = _cellSize * 0.5f;
            float offset = GridLaneOffset(vehicle, neighbour, vehicle.Cell, direction, entering: atExit);
            var center = new Vector3((neighbour.x + 0.5f) * _cellSize, 0.05f, (neighbour.y + 0.5f) * _cellSize);
            var point = center + Dir3D[direction] * (atExit ? half : -half) + Right3D[direction] * (offset * _cellSize);
            CurvedRoadMotion.MatchNeighbor(_city, neighbour, direction, entering: !atExit, offset, _cellSize, ref point);
            return new RoadPoint(point.x / _cellSize, point.z / _cellSize);
        }

        // Where four lanes close to two, the two avenue lanes funnel into one; one car gives way.
        private bool YieldsAtLaneDrop(Vehicle vehicle, CurvedRoadMotion motion, Vehicle other)
        {
            var pass = motion.EndPass;
            if (!pass.Merging || !TryCurvedMotion(other, out var otherMotion) || !otherMotion.OnEndJoin) return false;
            var otherPass = otherMotion.EndPass;
            if (otherPass.Join != pass.Join || !otherPass.Merging || otherPass.Outer == pass.Outer) return false;
            float clearance = Mathf.Clamp((vehicle.Template.Length + other.Template.Length) * 0.5f / _cellSize + 0.14f, 0.42f, 0.96f);
            return RoadEndMergeRules.Yields(pass.Remaining(vehicle.T), pass.Outer, pass.Committed(vehicle.T), vehicle.Id,
                otherPass.Remaining(other.T), otherPass.Outer, otherPass.Committed(other.T), other.Id, clearance);
        }

        private float VehiclePathLength(Vehicle vehicle)
        {
            return TryCurvedMotion(vehicle, out var motion) ? Mathf.Max(0.1f, motion.Length) : GridPathLength(vehicle);
        }

        private float GridPathLength(Vehicle vehicle)
        {
            if (TryHighwayMotion(vehicle, out _, out _, out float highwayLength)) return highwayLength;
            ComputeCurve(vehicle, out Vector3 p0, out Vector3 p1, out Vector3 p2);
            if (IsReversingBus(vehicle))
            {
                Vector3 handle = Dir3D[vehicle.InDir] * (_cellSize * 0.57f);
                return Mathf.Max(0.1f, (2f * handle.magnitude + 2f * Vector3.Distance(p0, p2)) * 0.5f);
            }
            return Mathf.Max(0.1f, (Vector3.Distance(p1, p0) + Vector3.Distance(p2, p1) + Vector3.Distance(p2, p0)) * 0.5f);
        }

        private void SampleVehicle(Vehicle vehicle, out Vector3 pos, out Vector3 tangent)
        {
            if (vehicle.RiceTrip != null)
            {
                SampleRiceTruck(vehicle, out pos, out tangent);
                return;
            }
            if (vehicle.Highway != null)
            {
                SampleHighwayDriver(vehicle, out pos, out tangent);
                return;
            }
            if (vehicle.Emergency != null)
            {
                SampleEmergencyVehicle(vehicle, out pos, out tangent);
                return;
            }
            if (vehicle.ParkingMotion != CarParkingMotion.None)
            {
                SampleParkingManeuver(vehicle, out pos, out tangent);
                return;
            }
            if (vehicle.Drive != DepotDrive.None)
            {
                Vector3 driveway = BusPose(vehicle.Depot.Depot, vehicle.DepotSlot).Position;
                ComputeCurve(vehicle, out Vector3 curb, out _, out _);
                Vector3 drivewayTangent = curb - driveway;
                CityChunkRenderer.ApplyRoadGrade(_city, vehicle.Cell, _cellSize, ref curb, ref drivewayTangent);
                bool leaving = vehicle.Drive == DepotDrive.Leaving;
                pos = Vector3.Lerp(driveway, curb, leaving ? vehicle.DriveProgress : 1f - vehicle.DriveProgress);
                tangent = leaving ? curb - driveway : driveway - curb;
                return;
            }
            SampleRoadVehicle(vehicle, out pos, out tangent);
        }

        private bool TryHighwayMotion(Vehicle vehicle, out Vector3 position, out Vector3 tangent, out float length)
        {
            position = tangent = default;
            length = 0f;
            if (!_city.Roads.IsHighway(vehicle.Cell.x, vehicle.Cell.y) ||
                !_city.TryHighwayMotion(vehicle.Cell.x, vehicle.Cell.y, vehicle.InDir, vehicle.OutDir, vehicle.T,
                    vehicle.Phase >= Mathf.PI, out var point, out var forward, out float cells)) return false;
            float x = point.X * _cellSize, z = point.Z * _cellSize;
            position = new Vector3(x, WorldTerrain.SurfaceY(x, z, _cellSize) + .05f, z);
            tangent = new Vector3(forward.X, 0f, forward.Z);
            length = Mathf.Max(.1f, cells * _cellSize);
            return true;
        }

        private void SampleRoadVehicle(Vehicle vehicle, out Vector3 pos, out Vector3 tangent)
        {
            if (TryHighwayMotion(vehicle, out pos, out tangent, out _)) return;
            if (TryCurvedMotion(vehicle, out var motion))
            {
                motion.Evaluate(vehicle.T, 0.05f, out pos, out tangent);
                return;
            }
            ComputeCurve(vehicle, out Vector3 p0, out Vector3 p1, out Vector3 p2);
            float t = vehicle.T, u = 1f - t;
            bool bayLane = vehicle.InDir == vehicle.OutDir &&
                (vehicle.ParkedInBay || _city.CanBoardInBusBay(vehicle.Cell.x, vehicle.Cell.y, vehicle.InDir));
            if (IsReversingBus(vehicle))
            {
                // A cubic enters and leaves along the lanes instead of pointing across the road at the stop.
                Vector3 handle = Dir3D[vehicle.InDir] * (_cellSize * 0.57f);
                Vector3 first = p0 + handle, second = p2 + handle;
                pos = u * u * u * p0 + 3f * u * u * t * first + 3f * u * t * t * second + t * t * t * p2;
                tangent = 3f * u * u * (first - p0) + 6f * u * t * (second - first) + 3f * t * t * (p2 - second);
            }
            else if (vehicle.InDir == vehicle.OutDir &&
                _city.Roads.GetAvenueMedian(vehicle.Cell.x, vehicle.Cell.y) != RoadConnections.None)
            {
                Vector3 forward = Dir3D[vehicle.InDir] * _cellSize;
                Vector3 lateral = p2 - p0 - forward;
                bool passing = vehicle.BusPassRoad >= 0 && vehicle.EntryOuter != vehicle.ExitOuter;
                float laneT = passing ? VehicleLaneRules.AvenuePassProgress(t, vehicle.PassStart) : t;
                float rate = passing ? 1f / (VehicleLaneRules.AvenuePassEnd - vehicle.PassStart) : 1f;
                pos = p0 + forward * t + lateral * (laneT * laneT * (3f - 2f * laneT));
                tangent = forward + lateral * (6f * laneT * (1f - laneT) * rate);
            }
            else if (bayLane)
            {
                // Match the shared edge, including a mouth from a pedestrian street, and align
                // the bus and the passing lane by the middle of the bay.
                Vector3 forward = Dir3D[vehicle.InDir] * _cellSize;
                Vector3 right = Right3D[vehicle.InDir] * _cellSize;
                var center = new Vector3((vehicle.Cell.x + 0.5f) * _cellSize, p0.y,
                    (vehicle.Cell.y + 0.5f) * _cellSize);
                float entry = Vector3.Dot(p0 - center, right) / (_cellSize * _cellSize);
                float exit = Vector3.Dot(p2 - center, right) / (_cellSize * _cellSize);
                var (offset, slope) = VehicleLaneRules.BusBayLane(t, entry, exit, vehicle.PullIntoBay);
                pos = center + forward * (t - 0.5f) + right * offset;
                tangent = forward + right * slope;
            }
            else
            {
                pos = u * u * p0 + 2f * u * t * p1 + t * t * p2;
                tangent = 2f * u * (p1 - p0) + 2f * t * (p2 - p1);
            }
            if (vehicle.PullToCurb && !bayLane)
            {
                const float curbShift = 0.055f;
                float stop = VehicleLaneRules.BusStopProgress(vehicle.InDir, vehicle.OutDir);
                float blend = VehicleLaneRules.StreetBusCurbBlend(t, stop);
                Vector3 curb = Right3D[vehicle.InDir] * (_cellSize * curbShift);
                pos += curb * blend;
                tangent += curb * (VehicleLaneRules.StreetBusCurbBlend(t + 0.001f, stop) -
                    VehicleLaneRules.StreetBusCurbBlend(t - 0.001f, stop)) / 0.002f;
            }
            if (tangent.sqrMagnitude < 1e-6f) tangent = p2 - p0;
            CityChunkRenderer.ApplyRoadGrade(_city, vehicle.Cell, _cellSize, ref pos, ref tangent, vehicle.InDir, OnAvenueDeck(vehicle));
        }

        private void ComputeCurve(Vehicle vehicle, out Vector3 p0, out Vector3 p1, out Vector3 p2)
        {
            Vector2Int cell = vehicle.Cell;
            int inDir = vehicle.InDir, outDir = vehicle.OutDir;
            float half = _cellSize * 0.5f;
            float enterOffset = GridLaneOffset(vehicle, cell - Dir2D[inDir], inDir, entering: true) * _cellSize;
            float exitOffset = GridLaneOffset(vehicle, cell + Dir2D[outDir], outDir, entering: false) * _cellSize;
            Vector3 center = new Vector3((cell.x + 0.5f) * _cellSize, 0.05f, (cell.y + 0.5f) * _cellSize);

            p0 = center - Dir3D[inDir] * half + Right3D[inDir] * enterOffset;
            p2 = center + Dir3D[outDir] * half + Right3D[outDir] * exitOffset;

            if (inDir == outDir)
                p1 = (p0 + p2) * 0.5f;
            else if (outDir == (inDir ^ 1))
                p1 = center;
            else
                p1 = center + Right3D[inDir] * enterOffset + Right3D[outDir] * exitOffset;
            CurvedRoadMotion.MatchNeighbor(_city, cell, inDir, true, enterOffset / _cellSize, _cellSize, ref p0);
            CurvedRoadMotion.MatchNeighbor(_city, cell, outDir, false, exitOffset / _cellSize, _cellSize, ref p2);



        }

        private void RenderVehicles()
        {
            int activeCount = _vehicles.Count;
            int count = activeCount + (_stoppedFollowVehicle != null ? 1 : 0);
            if (count == 0)
            {
                if (_topologyDirty)
                {
                    _mesh.Clear();
                    _topologyDirty = false;
                }
                return;
            }

            if (_topologyDirty)
            {
                int totalVerts = 0;
                int totalTris = 0;
                _hasEmergencyVehicles = false;
                for (int i = 0; i < count; i++)
                {
                    Vehicle vehicle = RenderVehicleAt(i);
                    if (!ShouldRender(vehicle)) continue;
                    VehicleTemplate tpl = vehicle.Template;
                    totalVerts += tpl.Vertices.Length;
                    totalTris += tpl.Triangles.Length;
                    if (tpl.HasEmergencyLights) _hasEmergencyVehicles = true;
                }

                if (totalVerts == 0)
                {
                    _mesh.Clear();
                    _topologyDirty = false;
                    return;
                }

                if (_renderVertices.Length < totalVerts)
                {
                    int capacity = Math.Max(totalVerts, _renderVertices.Length + _renderVertices.Length / 2);
                    _renderVertices = new Vector3[capacity];
                    _renderNormals = new Vector3[capacity];
                    _renderColors = new Color32[capacity];
                }
                if (_renderTriangles.Length < totalTris)
                    _renderTriangles = new int[Math.Max(totalTris, _renderTriangles.Length + _renderTriangles.Length / 2)];
                _renderIndexCount = totalTris;

                int vOffset = 0;
                int tOffset = 0;
                for (int i = 0; i < count; i++)
                {
                    Vehicle vehicle = RenderVehicleAt(i);
                    if (!ShouldRender(vehicle)) continue;
                    VehicleTemplate tpl = vehicle.Template;
                    Array.Copy(tpl.Colors, 0, _renderColors, vOffset, tpl.Colors.Length);
                    int[] srcTris = tpl.Triangles;
                    for (int t = 0; t < srcTris.Length; t++)
                        _renderTriangles[tOffset + t] = srcTris[t] + vOffset;

                    vOffset += tpl.Vertices.Length;
                    tOffset += srcTris.Length;
                }
                _lastStrobeStep = -1;
            }

            int strobeStep = (int)(_animTime * 6f);
            bool updateColors = _topologyDirty || (_hasEmergencyVehicles && strobeStep != _lastStrobeStep);
            if (_hasEmergencyVehicles) _lastStrobeStep = strobeStep;

            int vertCursor = 0;
            for (int i = 0; i < count; i++)
            {
                Vehicle v = RenderVehicleAt(i);
                if (!ShouldRender(v)) continue;
                VehicleTemplate tpl = v.Template;
                bool stopped = i == activeCount;
                Vector3 pos = _followPosition, tangent = _followTangent;
                if (!stopped) SampleVehicle(v, out pos, out tangent);
                if (stopped && tangent.sqrMagnitude < 1e-6f) tangent = Dir3D[v.InDir];
                Quaternion pathRot = tangent.sqrMagnitude > 1e-6f
                    ? Quaternion.LookRotation(tangent.normalized, Vector3.up)
                    : Quaternion.identity;

                Quaternion bodyRot = pathRot * Quaternion.Euler(v.Pitch, 0f, v.Roll);
                float bobY = stopped ? 0f : Mathf.Sin(_animTime * 15f + v.Phase) * (0.008f + 0.006f * (v.CurrentSpeed / 6f));
                Vector3 bodyOffset = new Vector3(0f, bobY, 0f);

                int turnSign = GetTurnSign(v.InDir, v.OutDir);
                float steerDeg = turnSign * 22f * Mathf.Sin(Mathf.Clamp01(v.T) * Mathf.PI);
                Quaternion spinRot = Quaternion.Euler(v.WheelAngle, 0f, 0f);
                Quaternion wheelRotFront = pathRot * Quaternion.Euler(0f, steerDeg, 0f) * spinRot;
                Quaternion wheelRotRear = pathRot * spinRot;

                Vector3[] srcV = tpl.Vertices;
                Vector3[] srcN = tpl.Normals;
                byte[] partIds = tpl.PartIds;
                Vector3[] pivots = tpl.PartPivots;
                bool pulseStrobes = updateColors && tpl.HasEmergencyLights;
                bool activeLights = v.Emergency == null || v.Emergency.Siren || v.Emergency.State == EmergencyTripState.OnScene;
                int flash = activeLights ? strobeStep & 1 : (strobeStep & 3) >> 1;

                Vector3 kingpinLocal = tpl.HasTrailer ? pivots[VehicleMeshFactory.PartTrailer] : Vector3.zero;
                Vector3 worldKingpin = tpl.HasTrailer ? pos + pathRot * kingpinLocal : Vector3.zero;
                Quaternion trailerPathRot = tpl.HasTrailer ? pathRot * Quaternion.Euler(0f, v.TrailerYaw, 0f) : Quaternion.identity;
                Quaternion trailerBodyRot = tpl.HasTrailer ? trailerPathRot * Quaternion.Euler(v.Pitch * 0.4f, 0f, v.Roll * 0.6f) : Quaternion.identity;
                Quaternion trailerWheelRot = tpl.HasTrailer ? trailerPathRot * spinRot : Quaternion.identity;

                for (int k = 0; k < srcV.Length; k++)
                {
                    byte partId = partIds[k];
                    if ((partId >= VehicleMeshFactory.PartWheelFL && partId <= VehicleMeshFactory.PartWheelRR) ||
                        partId == VehicleMeshFactory.PartWheelML || partId == VehicleMeshFactory.PartWheelMR)
                    {
                        Vector3 pivot = pivots[partId];
                        Quaternion wRot = partId <= VehicleMeshFactory.PartWheelFR ? wheelRotFront : wheelRotRear;
                        Vector3 worldPivot = pos + pathRot * pivot;
                        _renderVertices[vertCursor] = worldPivot + wRot * (srcV[k] - pivot);
                        _renderNormals[vertCursor] = wRot * srcN[k];
                    }
                    else if (partId == VehicleMeshFactory.PartTrailer)
                    {
                        _renderVertices[vertCursor] = worldKingpin + bodyOffset + trailerBodyRot * (srcV[k] - kingpinLocal);
                        _renderNormals[vertCursor] = trailerBodyRot * srcN[k];
                    }
                    else if (partId >= VehicleMeshFactory.PartTrailerWheelFL && partId <= VehicleMeshFactory.PartTrailerWheelRR)
                    {
                        Vector3 pivot = pivots[partId];
                        Vector3 worldPivot = worldKingpin + trailerPathRot * (pivot - kingpinLocal);
                        _renderVertices[vertCursor] = worldPivot + trailerWheelRot * (srcV[k] - pivot);
                        _renderNormals[vertCursor] = trailerWheelRot * srcN[k];
                    }
                    else
                    {
                        _renderVertices[vertCursor] = pos + bodyOffset + bodyRot * srcV[k];
                        _renderNormals[vertCursor] = bodyRot * srcN[k];

                        if (pulseStrobes)
                        {
                            if (partId == VehicleMeshFactory.PartStrobeL)
                                _renderColors[vertCursor] = flash == 0 ? EmergencyFlash(tpl.StrobeLeftColor, activeLights) : StrobeDim;
                            else if (partId == VehicleMeshFactory.PartStrobeR)
                                _renderColors[vertCursor] = flash == 1 ? EmergencyFlash(tpl.StrobeRightColor, activeLights) : StrobeDim;
                        }
                    }
                    vertCursor++;
                }
            }

            if (_topologyDirty)
            {
                _mesh.Clear();
                _mesh.indexFormat = vertCursor > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            }
            if (vertCursor == 0) return;
            _mesh.SetVertices(_renderVertices, 0, vertCursor);
            _mesh.SetNormals(_renderNormals, 0, vertCursor);
            if (updateColors) _mesh.SetColors(_renderColors, 0, vertCursor);
            if (_topologyDirty)
            {
                _mesh.SetTriangles(_renderTriangles, 0, _renderIndexCount, 0, calculateBounds: false);
                _topologyDirty = false;
            }
            _mesh.bounds = _mapBounds;

            Vehicle RenderVehicleAt(int index) => index < activeCount ? _vehicles[index] : _stoppedFollowVehicle;
            bool ShouldRender(Vehicle vehicle) => vehicle.Id != _driverViewVehicleId &&
                (vehicle.Emergency == null || vehicle.Emergency.Visible && (vehicle.EmergencyVisible || IsFollowed(vehicle))) &&
                (_streetEffectsVisible || _followedVehicleId == 0 || IsFollowed(vehicle));
        }

        private bool IsRoad(int x, int z) =>
            x >= 0 && z >= 0 && x < CitySimulation.GridSize && z < CitySimulation.GridSize &&
            (_city.GetCell(x, z).Type == CellType.Road || _city.Roads.IsDiamondDeck(x, z));

        internal void VerifyFollowRetention()
        {
            foreach (Vehicle sample in _vehicles)
            {
                int direction = sample.OutDir;
                Vector2Int next = sample.Cell + Dir2D[direction];
                if (!IsRoad(next.x, next.y) || _city.Roads.GetVehicleTurns(next.x, next.y, direction) == RoadConnections.None)
                    continue;

                using var preview = new VehicleSystem(_city, _cellSize, _go.GetComponent<MeshRenderer>().sharedMaterial, _go.transform);
                var vehicle = new Vehicle
                {
                    Id = ++preview._nextVehicleId,
                    Cell = sample.Cell,
                    InDir = sample.InDir,
                    OutDir = direction,
                    Template = sample.Template,
                    T = 1f,
                    Speed = sample.Speed,
                    LeftToWander = 1
                };
                // The camera is well outside the normal vehicle area, and the trip ends on the next tile.
                preview.SyncClock(120f);
                preview._lastBusRouteVersion = _city.BusRouteVersion;
                preview._lastRoadVersion = _city.Roads.Version;
                preview._view = new WorldView(sample.Cell.x, sample.Cell.y);
                preview._vehicles.Add(vehicle);
                preview.SetFollowedVehicle(vehicle.Id);
                int farX = next.x < CitySimulation.GridSize / 2 ? CitySimulation.GridSize - 1 : 0;
                preview.SetView(new WorldView(farX, 0));
                preview.Update(.1f);
                if (preview._vehicles.Count != 1 || preview._vehicles[0] != vehicle || vehicle.Cell != next || vehicle.LeftToWander <= 0)
                    throw new InvalidOperationException("The followed vehicle did not survive culling and trip completion.");

                // Forced retirement must preserve both camera poses through the time spent stopped.
                preview.RemoveVehicleAt(0);
                preview.Update(0f);
                if (!preview.TryGetVehicleFocus(vehicle.Id, out var position, out _) ||
                    !preview.TryGetDriverPose(vehicle.Id, out var driverRoad, out _, out _, out _) || position != driverRoad ||
                    preview._mesh.vertexCount == 0)
                    throw new InvalidOperationException("The stopped vehicle was lost by the camera or renderer.");
                preview.SetFollowedVehicle(0);
                preview.Update(0f);
                if (preview.TryGetVehicleFocus(vehicle.Id, out _, out _) || preview._mesh.vertexCount != 0)
                    throw new InvalidOperationException("The stopped vehicle was not released when follow ended.");
                Debug.Log("XCITY_FOLLOW_RETENTION culling, trip completion, stopped pose and release verified");
                return;
            }
            throw new InvalidOperationException("No usable vehicle for the follow retention preview.");
        }

        public void Dispose()
        {
            foreach (Vehicle vehicle in _vehicles)
                if (vehicle.Highway is { Outside: not OutsideTrip.None, Finished: false })
                    FinishOutsideTrip(vehicle, arrived: false);
            _city.CellChanged -= OnParkingCellChanged;
            _parkedRenderer.Dispose();
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_go != null) UnityEngine.Object.Destroy(_go);
        }
    }
}
