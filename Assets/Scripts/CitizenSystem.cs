using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed partial class CitizenSystem : IDisposable
    {
        private const int MaxWalkCells = 600;
        private const int DaytimeCitizens = 90;
        private const int MaxCitizens = 117;
        private const float RecountInterval = 1.0f;
        private const float SpawnInterval = 0.25f;
        private const float CurbY = 0.106f;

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

        private struct CandidateCell
        {
            public Vector2Int Cell;
            public CitizenGroup Group;
        }

        private sealed class Citizen
        {
            public Vector2Int Cell;
            public int InDir;
            public int OutDir;
            public int SideSign;
            public float T;
            public float Phase;
            public float SeedPhase;
            public float PauseTimer;
            public float PauseYaw;
            public CitizenTemplate Template;
            public List<int> Route; // directions to the destination; null while strolling
            public int RouteStep;
            public RoutedStreetLane JunctionLane;
            public int WalkStepsLeft;
        }

        private readonly CitySimulation _city;
        private readonly float _cellSize;
        private readonly System.Random _rng = new System.Random(5678);
        private readonly List<Citizen> _citizens = new List<Citizen>(MaxCitizens);
        private readonly List<CandidateCell> _nightCandidates = new List<CandidateCell>(128);
        private readonly List<CandidateCell> _candidates = new List<CandidateCell>(256);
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
        private int _targetCount;
        private float _clockMinutes = 600f;
        private bool _topologyDirty = true;

        public CitizenSystem(CitySimulation city, float cellSize, Material material, Transform parent)
        {
            _city = city;
            _cellSize = cellSize;

            float span = CitySimulation.GridSize * cellSize;
            _mapBounds = new Bounds(new Vector3(span * 0.5f, (3f + BridgeProfile.MaxRise + WorldTerrain.MaxSurfaceY) * 0.5f, span * 0.5f), new Vector3(span, 3f + BridgeProfile.MaxRise + WorldTerrain.MaxSurfaceY, span));

            _mesh = new Mesh { name = "CityCitizens" };
            _mesh.MarkDynamic();

            _go = new GameObject("Citizens");
            _go.transform.SetParent(parent, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer renderer = _go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }

        public void Prewarm(float seconds)
        {
            Recount();
            int target = VisibleTarget;
            for (int i = _citizens.Count; i < target; i++)
                if (!TrySpawn()) break;

            const float step = 0.15f;
            int steps = Mathf.CeilToInt(seconds / step);
            for (int i = 0; i < steps; i++)
                Update(step);
        }

        private WorldView _view;

        public void SetView(WorldView view)
        {
            if (_view.SameAnchor(view)) return;
            _view = view;
            CullParkVisitors();
            _recountTimer = RecountInterval;
            for (int i = _citizens.Count - 1; i >= 0; i--)
            {
                var cell = _citizens[i].Cell;
                if (view.Contains(cell.x, cell.y)) continue;
                _citizens.RemoveAt(i);
                _topologyDirty = true;
            }
        }

        public void SetVisible(bool visible)
        {
            if (_go.activeSelf != visible) _go.SetActive(visible);
        }

        private int _renderedTerrainVersion;

        internal bool HasPedestrianInSignal(int anchor)
        {
            foreach (var citizen in _citizens)
                if (_city.TrafficLightAnchor(citizen.Cell.x, citizen.Cell.y) == anchor) return true;
            return false;
        }

        internal void SyncClock(float minutes) => _clockMinutes = minutes;

        private int VisibleTarget =>
            Mathf.RoundToInt(_targetCount * StreetActivity.Factor(_clockMinutes, pedestrian: true));

        public void Update(float dt)
        {
            bool terrainChanged = _renderedTerrainVersion != _city.TerrainVersion;
            _renderedTerrainVersion = _city.TerrainVersion;
            if (dt <= 0f)
            {
                CullParkVisitors();
                if (terrainChanged || _topologyDirty) RenderCitizens();
                return;
            }
            _animTime += dt;

            int roadVersion = _city.Roads.Version;
            if (roadVersion != _lastRoadVersion)
            {
                _lastRoadVersion = roadVersion;
                ValidateCitizens();
                _recountTimer = RecountInterval;
            }

            _recountTimer += dt;
            if (_recountTimer >= RecountInterval)
            {
                _recountTimer = 0f;
                Recount();
            }

            if (_citizens.Count < VisibleTarget)
            {
                _spawnTimer += dt;
                if (_spawnTimer >= SpawnInterval)
                {
                    _spawnTimer = 0f;
                    TrySpawn();
                }
            }

            for (int i = _citizens.Count - 1; i >= 0; i--)
            {
                Citizen c = _citizens[i];
                if (c.PauseTimer > 0f)
                {
                    c.PauseTimer -= dt;
                    continue;
                }

                float length = CitizenPathLength(c);
                bool hasCurve = _city.SegmentAt(c.Cell.x, c.Cell.y) != 0;
                float stride = c.Template.WalkSpeed * dt / Mathf.Max(length, 0.1f);
                Vector2Int next = c.Cell + Dir2D[c.OutDir];
                int signal = _city.TrafficLightAnchor(next.x, next.y);
                if (signal >= 0 && _city.TrafficLightAnchor(c.Cell.x, c.Cell.y) != signal &&
                    !TrafficLightRules.CanWalk(_city.GetSignalPhase(signal), c.OutDir))
                    stride = Mathf.Min(stride, Mathf.Max(0f, TrafficLightRules.StopProgress - c.T));
                if (stride > 0f) c.Phase += dt * c.Template.StrideFreq;
                c.T += stride;

                if (c.T >= 1f)
                {
                    c.Cell += Dir2D[c.OutDir];
                    c.InDir = c.OutDir;
                    c.T -= 1f;

                    if (!_view.Contains(c.Cell.x, c.Cell.y) || !IsWalkTile(c.Cell.x, c.Cell.y))
                    {
                        _citizens.RemoveAt(i);
                        _topologyDirty = true;
                        continue;
                    }

                    if (c.Route != null ? ++c.RouteStep >= c.Route.Count : --c.WalkStepsLeft <= 0)
                    {
                        // Arrived: the walker goes inside and frees a slot for a new trip.
                        _citizens.RemoveAt(i);
                        _topologyDirty = true;
                        continue;
                    }
                    c.OutDir = c.Route != null ? c.Route[c.RouteStep] : ChooseOutDir(c.Cell.x, c.Cell.y, c.InDir);
                    if (!_city.Roads.CanWalkBetween(c.Cell.x, c.Cell.y, c.OutDir) ||
                        !_city.Roads.CanWalkTurn(c.Cell.x, c.Cell.y, c.InDir, c.OutDir) ||
                        (c.OutDir == (c.InDir ^ 1) && !CanReverse(c.Cell, c.OutDir)))
                    {
                        // End the walk at this verge instead of traversing the carriageway.
                        _citizens.RemoveAt(i);
                        _topologyDirty = true;
                        continue;
                    }
                    if (hasCurve || _city.SegmentAt(c.Cell.x, c.Cell.y) != 0)
                        c.T = Mathf.Min(1f, c.T * length / CitizenPathLength(c));
                    if (_rng.Next(100) < 12 && _city.TrafficLightAnchor(c.Cell.x, c.Cell.y) < 0 &&
                        TryPickAdjacentBuildingYaw(c.Cell.x, c.Cell.y, out float yaw))
                    {
                        c.PauseTimer = 2.0f + (float)_rng.NextDouble() * 1.8f;
                        c.PauseYaw = yaw;
                    }
                }
            }

            UpdateParkVisitors(dt);
            RenderCitizens();
        }

        private void Recount()
        {
            _candidates.Clear();
            _nightCandidates.Clear();
            _parkCandidates.Clear();
            int developed = 0, extra = 0;

            for (int x = _view.MinX; x <= _view.MaxX; x++)
            {
                for (int z = _view.MinZ; z <= _view.MaxZ; z++)
                {
                    CityCell cell = _city.GetCell(x, z);
                    if (cell.Type is CellType.Road or CellType.Sidewalk)
                    {
                        if (_city.Roads.GetWalkConnections(x, z) != RoadConnections.None)
                        {
                            CitizenGroup group = DetectGroup(x, z, out bool nightlife);
                            var candidate = new CandidateCell { Cell = new Vector2Int(x, z), Group = group };
                            _candidates.Add(candidate);
                            if (nightlife) _nightCandidates.Add(candidate);
                            if (cell.Type == CellType.Sidewalk || cell.RoadType == RoadType.Pedestrian)
                            {
                                _candidates.Add(candidate);
                                extra++;
                            }
                        }
                    }
                    else if (cell.Type >= CellType.Residential && cell.Type <= CellType.Industrial && cell.Level > 0)
                    {
                        developed++;
                    }
                    else if (TryParkCandidate(x, z, cell, out ParkCandidate park)) _parkCandidates.Add(park);
                }
            }

            _targetCount = _candidates.Count < 2 || developed == 0
                ? 0
                : Mathf.Clamp(developed * 2 + (int)(developed * 2L * extra / (_candidates.Count - extra)) +
                    _candidates.Count / 4, 0, DaytimeCitizens);
        }

        private CitizenGroup DetectGroup(int x, int z, out bool nightlife)
        {
            nightlife = false;
            CitizenGroup group = CitizenGroup.Civic;
            for (int d = 0; d < 4; d++)
            {
                int nx = x + Dir2D[d].x;
                int nz = z + Dir2D[d].y;
                if (nx < 0 || nz < 0 || nx >= CitySimulation.GridSize || nz >= CitySimulation.GridSize) continue;
                int anchor = _city.BuildingAnchorIndex(nx, nz);
                CityCell cell = _city.GetCell(anchor / CitySimulation.GridSize, anchor % CitySimulation.GridSize);
                if (cell.Model is BuildingModel.BusStop or BuildingModel.MetroStation || cell.Type == CellType.Commercial && cell.Level > 0)
                    nightlife = true;
                if (group != CitizenGroup.Civic) continue;
                if (cell.Type == CellType.Commercial) group = CitizenGroup.Commercial;
                else if (cell.Type == CellType.Industrial || cell.Type == CellType.PowerPlant) group = CitizenGroup.Industrial;
                else if (cell.Type == CellType.Residential) group = CitizenGroup.Residential;
            }
            return group;
        }

        private List<CandidateCell> WalkCandidates() =>
            StreetActivity.NightWalking(_clockMinutes) && _nightCandidates.Count > 0 && _rng.Next(5) != 0
                ? _nightCandidates : _candidates;

        private bool TrySpawn()
        {
            if (_candidates.Count == 0 || _citizens.Count >= MaxCitizens) return false;

            var candidates = WalkCandidates();
            CandidateCell candidate = candidates[_rng.Next(candidates.Count)];
            if (_city.TrafficLightAnchor(candidate.Cell.x, candidate.Cell.y) >= 0) return false;
            RoadConnections conns = _city.Roads.GetWalkConnections(candidate.Cell.x, candidate.Cell.y);
            int count = 0;
            for (int d = 0; d < 4; d++)
            {
                if (((int)conns & (1 << d)) != 0 && _city.Roads.CanWalkBetween(candidate.Cell.x, candidate.Cell.y, d))
                    _dirScratch[count++] = d;
            }
            if (count == 0) return false;

            List<int> route = PlanWalk(candidate.Cell);
            int outDir = route != null ? route[0] : _dirScratch[_rng.Next(count)];
            CitizenTemplate tpl = CitizenMeshFactory.PickForGroup(_rng, candidate.Group);
            _citizens.Add(new Citizen
            {
                Route = route,
                WalkStepsLeft = _rng.Next(4, 10),
                Cell = candidate.Cell,
                InDir = outDir,
                OutDir = outDir,
                SideSign = _rng.Next(2) == 0 ? 1 : -1,
                T = (float)_rng.NextDouble(),
                Phase = (float)_rng.NextDouble() * 6.283f,
                SeedPhase = (float)_rng.NextDouble() * 6.283f,
                Template = tpl
            });
            _topologyDirty = true;
            return true;
        }

        // Walk to nearby shops, workplaces or services; walks are short, so the search stops early.
        private List<int> PlanWalk(Vector2Int origin)
        {
            Vector2Int goal = origin;
            var candidates = WalkCandidates();
            for (int attempt = 0; attempt < 8; attempt++)
            {
                CandidateCell cand = candidates[_rng.Next(candidates.Count)];
                if (cand.Cell == origin) continue;
                goal = cand.Cell;
                if (cand.Group != CitizenGroup.Residential) break;
            }
            var route = new List<int>();
            return goal != origin && _city.Roads.TryFindWalkPath(origin.x, origin.y, goal.x, goal.y, route, MaxWalkCells) &&
                route.Count > 0 ? route : null;
        }

        private void ValidateCitizens()
        {
            for (int i = _citizens.Count - 1; i >= 0; i--)
            {
                Citizen c = _citizens[i];
                if (!_view.Contains(c.Cell.x, c.Cell.y) || !IsWalkTile(c.Cell.x, c.Cell.y))
                {
                    _citizens.RemoveAt(i);
                    _topologyDirty = true;
                    continue;
                }

                RoadConnections conns = _city.Roads.GetWalkConnections(c.Cell.x, c.Cell.y);
                c.Route = null; // the road network changed, so the planned walk may be cut; stroll instead
                if (((int)conns & (1 << c.OutDir)) == 0 || !_city.Roads.CanWalkTurn(c.Cell.x, c.Cell.y, c.InDir, c.OutDir))
                    c.OutDir = ChooseOutDir(c.Cell.x, c.Cell.y, c.InDir);
                if (_city.Roads.CanWalkBetween(c.Cell.x, c.Cell.y, c.OutDir)) continue;
                _citizens.RemoveAt(i);
                _topologyDirty = true;
            }
        }

        private int ChooseOutDir(int x, int z, int inDir)
        {
            RoadConnections conns = _city.Roads.GetWalkConnections(x, z);
            int reverse = inDir ^ 1;
            int count = 0;

            for (int d = 0; d < 4; d++)
            {
                if (d == reverse) continue;
                if (((int)conns & (1 << d)) == 0 || !_city.Roads.CanWalkBetween(x, z, d) ||
                    !_city.Roads.CanWalkTurn(x, z, inDir, d)) continue;

                _dirScratch[count++] = d;
                if (d == inDir)
                    _dirScratch[count++] = d;
            }

            if (_city.HasCrosswalk(x, z) && _city.Roads.GetAvenueMedian(x, z) == RoadConnections.None &&
                _rng.Next(4) == 0) return reverse;
            return count == 0 ? reverse : _dirScratch[_rng.Next(count)];
        }

        private bool TryPickAdjacentBuildingYaw(int x, int z, out float yaw)
        {
            for (int d = 0; d < 4; d++)
            {
                int nx = x + Dir2D[d].x;
                int nz = z + Dir2D[d].y;
                if (nx < 0 || nz < 0 || nx >= CitySimulation.GridSize || nz >= CitySimulation.GridSize) continue;
                CityCell c = _city.GetCell(nx, nz);
                if ((c.Type >= CellType.Residential && c.Type <= CellType.Industrial && c.Level > 0) ||
                    c.Type == CellType.PowerPlant)
                {
                    yaw = Mathf.Atan2(Dir3D[d].x, Dir3D[d].z) * Mathf.Rad2Deg;
                    return true;
                }
            }
            yaw = 0f;
            return false;
        }

        private float CurvedSidewalk(Vector2Int cell, int sign) =>
            sign * (_city.GetCell(cell.x, cell.y).RoadType switch
            {
                RoadType.Avenue => 0.475f,
                RoadType.Pedestrian when _city.SegmentAt(cell.x, cell.y) == 0 => 0.24f,
                _ => 0.39f
            });

        private bool TryCurvedMotion(Citizen citizen, out CurvedRoadMotion motion)
        {
            motion = default;
            var cell = citizen.Cell;
            float legacySide = citizen.SideSign * 0.39f;
            return _city.SegmentAt(cell.x, cell.y) != 0 &&
                !IsSidewalkAt(cell - Dir2D[citizen.InDir]) && !IsSidewalkAt(cell + Dir2D[citizen.OutDir]) &&
                CurvedRoadMotion.TryCreate(_city, cell, citizen.InDir, citizen.OutDir,
                    CurvedSidewalk(cell, citizen.SideSign), legacySide, legacySide, _cellSize,
                    citizen.Route, citizen.RouteStep, ref citizen.JunctionLane, out motion);
        }

        private float CitizenPathLength(Citizen citizen)
        {
            if (TryCurvedMotion(citizen, out var motion)) return Mathf.Max(0.1f, motion.Length);
            ComputeSidewalkCurve(citizen.Cell, citizen.InDir, citizen.OutDir, citizen.SideSign,
                out Vector3 p0, out Vector3 p1, out Vector3 p2);
            if (IsZebraTurn(citizen)) return _cellSize + Vector3.Distance(p0, p2);
            if (IsOuterTurn(citizen)) return Vector3.Distance(p0, p1) + Vector3.Distance(p1, p2);
            return Mathf.Max(0.1f, (Vector3.Distance(p1, p0) + Vector3.Distance(p2, p1) + Vector3.Distance(p2, p0)) * 0.5f);
        }

        private void SampleCitizen(Citizen citizen, out Vector3 pos, out Vector3 tangent)
        {
            if (TryCurvedMotion(citizen, out var motion))
            {
                motion.Evaluate(citizen.T, CurbY, out pos, out tangent);
                return;
            }

            ComputeSidewalkCurve(citizen.Cell, citizen.InDir, citizen.OutDir, citizen.SideSign,
                out Vector3 p0, out Vector3 p1, out Vector3 p2);
            if (IsOuterTurn(citizen))
            {
                // Walk to the far corner and turn there, so the walker crosses each side street on its
                // crossing instead of cutting diagonally through the middle of the junction.
                float first = Vector3.Distance(p0, p1);
                float along = citizen.T * (first + Vector3.Distance(p1, p2));
                if (along < first) { tangent = p1 - p0; pos = Vector3.Lerp(p0, p1, along / Mathf.Max(first, 1e-4f)); }
                else
                {
                    tangent = p2 - p1;
                    pos = Vector3.Lerp(p1, p2, (along - first) / Mathf.Max(Vector3.Distance(p1, p2), 1e-4f));
                }
                CityChunkRenderer.ApplyRoadGrade(_city, citizen.Cell, _cellSize, ref pos, ref tangent);
                return;
            }
            if (IsZebraTurn(citizen))
            {
                SampleZebraTurn(citizen, p0, p2, out pos, out tangent);
                CityChunkRenderer.ApplyRoadGrade(_city, citizen.Cell, _cellSize, ref pos, ref tangent);
                return;
            }
            float t = citizen.T, u = 1f - t;
            pos = u * u * p0 + 2f * u * t * p1 + t * t * p2;
            tangent = 2f * u * (p1 - p0) + 2f * t * (p2 - p1);
            if (citizen.InDir == citizen.OutDir)
            {
                int side = VehicleLaneRules.RightOf(citizen.InDir);
                if (citizen.SideSign < 0) side ^= 1;
                if (_city.BusBaySide(citizen.Cell.x, citizen.Cell.y) == (RoadConnections)(1 << side))
                    pos += Dir3D[side] * (_cellSize * 0.08f * VehicleLaneRules.BusBayDepthAt(t));
            }
            if (tangent.sqrMagnitude < 1e-6f) tangent = p2 - p0;
            CityChunkRenderer.ApplyRoadGrade(_city, citizen.Cell, _cellSize, ref pos, ref tangent);
        }

        // A turn away from the walker's sidewalk (e.g. left turn while on the right) goes round the outer
        // corner; its straight legs follow the junction crossings.
        private bool IsOuterTurn(Citizen citizen) =>
            citizen.OutDir != citizen.InDir && citizen.OutDir != (citizen.InDir ^ 1) &&
            Vector3.Dot(Dir3D[citizen.OutDir], Right3D[citizen.InDir] * citizen.SideSign) < 0f;

        private bool IsZebraTurn(Citizen citizen) => citizen.OutDir == (citizen.InDir ^ 1) &&
            !IsSidewalkAt(citizen.Cell + Dir2D[citizen.OutDir]) &&
            _city.HasCrosswalk(citizen.Cell.x, citizen.Cell.y) &&
            _city.Roads.GetAvenueMedian(citizen.Cell.x, citizen.Cell.y) == RoadConnections.None;

        private void SampleZebraTurn(Citizen citizen, Vector3 start, Vector3 end, out Vector3 pos, out Vector3 tangent)
        {
            float half = _cellSize * 0.5f;
            float width = Vector3.Distance(start, end);
            float distance = citizen.T * (_cellSize + width);
            Vector3 heading = Dir3D[citizen.InDir];
            if (distance < half)
            {
                tangent = heading;
                pos = start + heading * distance;
            }
            else if (distance < half + width)
            {
                tangent = (end - start).normalized;
                pos = start + heading * half + tangent * (distance - half);
            }
            else
            {
                tangent = -heading;
                pos = end + heading * (_cellSize + width - distance);
            }
        }

        private static Vector3 TwinVector(RoadConnections side) => side switch
        {
            RoadConnections.West => Vector3.left,
            RoadConnections.East => Vector3.right,
            RoadConnections.South => Vector3.back,
            _ => Vector3.forward
        };

        private void ComputeSidewalkCurve(Vector2Int cell, int inDir, int outDir, int sideSign, out Vector3 p0, out Vector3 p1, out Vector3 p2)
        {
            float half = _cellSize * 0.5f;
            // Avenues have no sidewalk on the median: walk the outer side of this tile instead.
            RoadConnections twin = _city.AvenueTwin(cell.x, cell.y);
            if (twin != RoadConnections.None && Vector3.Dot(Right3D[inDir] * sideSign, TwinVector(twin)) > 0f)
                sideSign = -sideSign;
            float offset = CurvedSidewalk(cell, sideSign) * _cellSize;
            Vector3 center = new Vector3((cell.x + 0.5f) * _cellSize, CurbY, (cell.y + 0.5f) * _cellSize);

            bool onSidewalk = IsSidewalkAt(cell);
            bool entersFromSidewalk = IsSidewalkAt(cell - Dir2D[inDir]);
            bool exitsToSidewalk = IsSidewalkAt(cell + Dir2D[outDir]);
            Vector3 sideIn = onSidewalk || entersFromSidewalk ? Vector3.zero : Right3D[inDir] * offset;
            Vector3 sideOut = onSidewalk || exitsToSidewalk ? Vector3.zero : Right3D[outDir] * offset;
            p0 = center - Dir3D[inDir] * half + sideIn;
            p2 = center + Dir3D[outDir] * half + sideOut;

            if (inDir == outDir)
                p1 = (p0 + p2) * 0.5f;
            else if (outDir == (inDir ^ 1))
                p1 = center + sideIn * 0.4f;
            else
                p1 = center + sideIn + sideOut;
            if (!onSidewalk && !entersFromSidewalk)
                CurvedRoadMotion.MatchNeighbor(_city, cell, inDir, true, CurvedSidewalk(cell, sideSign), _cellSize, ref p0);
            if (!onSidewalk && !exitsToSidewalk)
                CurvedRoadMotion.MatchNeighbor(_city, cell, outDir, false, CurvedSidewalk(cell, sideSign), _cellSize, ref p2);

        }

        private Citizen RenderActor(int index) => index < _citizens.Count
            ? _citizens[index] : _parkVisitors[index - _citizens.Count].Actor;

        private void RenderCitizens()
        {
            int streetCount = _citizens.Count;
            int count = streetCount + _parkVisitors.Count;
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
                for (int i = 0; i < count; i++)
                {
                    CitizenTemplate tpl = RenderActor(i).Template;
                    totalVerts += tpl.Vertices.Length;
                    totalTris += tpl.Triangles.Length;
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
                    CitizenTemplate tpl = RenderActor(i).Template;
                    Array.Copy(tpl.Colors, 0, _renderColors, vOffset, tpl.Colors.Length);
                    int[] srcTris = tpl.Triangles;
                    for (int t = 0; t < srcTris.Length; t++)
                        _renderTriangles[tOffset + t] = srcTris[t] + vOffset;

                    vOffset += tpl.Vertices.Length;
                    tOffset += srcTris.Length;
                }
            }

            int vertCursor = 0;
            for (int i = 0; i < count; i++)
            {
                Citizen c = RenderActor(i);
                CitizenTemplate tpl = c.Template;
                Vector3 pos, tangent;
                if (i < streetCount) SampleCitizen(c, out pos, out tangent);
                else
                {
                    ParkVisitor visitor = _parkVisitors[i - streetCount];
                    pos = visitor.Position;
                    tangent = visitor.Tangent;
                }

                Quaternion rootRot = c.PauseTimer > 0f
                    ? Quaternion.Euler(0f, c.PauseYaw, 0f)
                    : (tangent.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(tangent.normalized, Vector3.up) : Quaternion.identity);

                float bobY;
                float torsoPitch = tpl.BaseTorsoPitch;
                float headYaw = 0f;
                float headPitch = 0f;
                float leftLegDeg = 0f;
                float rightLegDeg = 0f;
                float leftArmDeg = 0f;
                float rightArmDeg = 0f;

                if (c.PauseTimer > 0f)
                {
                    bobY = Mathf.Sin(_animTime * 2.6f + c.SeedPhase) * 0.006f;
                    headYaw = Mathf.Sin(_animTime * 2.0f + c.SeedPhase) * 20f;
                    rightArmDeg = tpl.UsesCane
                        ? -10f
                        : -35f + Mathf.Sin(_animTime * 5.5f + c.SeedPhase) * 20f;
                }
                else
                {
                    float stride = Mathf.Sin(c.Phase);
                    bobY = Mathf.Abs(Mathf.Cos(c.Phase)) * 0.022f;
                    headPitch = Mathf.Abs(stride) * 2.5f;
                    headYaw = Mathf.Sin(c.Phase * 0.5f) * 4f;
                    leftLegDeg = stride * tpl.LegSwingDeg;
                    rightLegDeg = -stride * tpl.LegSwingDeg;
                    leftArmDeg = -stride * tpl.ArmSwingDeg;
                    rightArmDeg = tpl.UsesCane
                        ? -14f + stride * 18f
                        : stride * tpl.ArmSwingDeg * tpl.RightArmSwingScale;
                }

                Vector3 bob = new Vector3(0f, bobY, 0f);
                Quaternion torsoRot = rootRot * Quaternion.Euler(torsoPitch, 0f, 0f);
                Quaternion headRot = torsoRot * Quaternion.Euler(headPitch, headYaw, 0f);
                Quaternion leftArmRot = torsoRot * Quaternion.Euler(leftArmDeg, 0f, 0f);
                Quaternion rightArmRot = torsoRot * Quaternion.Euler(rightArmDeg, 0f, 0f);
                Quaternion leftLegRot = rootRot * Quaternion.Euler(leftLegDeg, 0f, 0f);
                Quaternion rightLegRot = rootRot * Quaternion.Euler(rightLegDeg, 0f, 0f);

                Vector3[] pivots = tpl.Pivots;
                Vector3 hipPivot = pivots[CitizenMeshFactory.PartTorso];
                Vector3 neckOffset = torsoRot * (pivots[CitizenMeshFactory.PartHead] - hipPivot);
                Vector3 lShoulderOffset = torsoRot * (pivots[CitizenMeshFactory.PartLeftArm] - hipPivot);
                Vector3 rShoulderOffset = torsoRot * (pivots[CitizenMeshFactory.PartRightArm] - hipPivot);

                Vector3 torsoWorldPivot = pos + bob + rootRot * hipPivot;
                Vector3 headWorldPivot = torsoWorldPivot + neckOffset;
                Vector3 lArmWorldPivot = torsoWorldPivot + lShoulderOffset;
                Vector3 rArmWorldPivot = torsoWorldPivot + rShoulderOffset;
                Vector3 lLegWorldPivot = pos + bob + rootRot * pivots[CitizenMeshFactory.PartLeftLeg];
                Vector3 rLegWorldPivot = pos + bob + rootRot * pivots[CitizenMeshFactory.PartRightLeg];

                Vector3[] srcV = tpl.Vertices;
                Vector3[] srcN = tpl.Normals;
                byte[] partIds = tpl.PartIds;

                for (int k = 0; k < srcV.Length; k++)
                {
                    byte partId = partIds[k];
                    switch (partId)
                    {
                        case CitizenMeshFactory.PartTorso:
                            _renderVertices[vertCursor] = torsoWorldPivot + torsoRot * (srcV[k] - hipPivot);
                            _renderNormals[vertCursor] = torsoRot * srcN[k];
                            break;
                        case CitizenMeshFactory.PartHead:
                            _renderVertices[vertCursor] = headWorldPivot + headRot * (srcV[k] - pivots[CitizenMeshFactory.PartHead]);
                            _renderNormals[vertCursor] = headRot * srcN[k];
                            break;
                        case CitizenMeshFactory.PartLeftArm:
                            _renderVertices[vertCursor] = lArmWorldPivot + leftArmRot * (srcV[k] - pivots[CitizenMeshFactory.PartLeftArm]);
                            _renderNormals[vertCursor] = leftArmRot * srcN[k];
                            break;
                        case CitizenMeshFactory.PartRightArm:
                            _renderVertices[vertCursor] = rArmWorldPivot + rightArmRot * (srcV[k] - pivots[CitizenMeshFactory.PartRightArm]);
                            _renderNormals[vertCursor] = rightArmRot * srcN[k];
                            break;
                        case CitizenMeshFactory.PartLeftLeg:
                            _renderVertices[vertCursor] = lLegWorldPivot + leftLegRot * (srcV[k] - pivots[CitizenMeshFactory.PartLeftLeg]);
                            _renderNormals[vertCursor] = leftLegRot * srcN[k];
                            break;
                        case CitizenMeshFactory.PartRightLeg:
                            _renderVertices[vertCursor] = rLegWorldPivot + rightLegRot * (srcV[k] - pivots[CitizenMeshFactory.PartRightLeg]);
                            _renderNormals[vertCursor] = rightLegRot * srcN[k];
                            break;
                        default: // GroundShadow
                            _renderVertices[vertCursor] = pos + rootRot * srcV[k];
                            _renderNormals[vertCursor] = srcN[k];
                            break;
                    }
                    vertCursor++;
                }
            }

            if (_topologyDirty)
            {
                _mesh.Clear();
                _mesh.indexFormat = vertCursor > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            }
            _mesh.SetVertices(_renderVertices, 0, vertCursor);
            _mesh.SetNormals(_renderNormals, 0, vertCursor);
            if (_topologyDirty)
            {
                _mesh.SetColors(_renderColors, 0, vertCursor);
                _mesh.SetTriangles(_renderTriangles, 0, _renderIndexCount, 0, calculateBounds: false);
                _topologyDirty = false;
            }
            _mesh.bounds = _mapBounds;
        }

        private bool IsSidewalkAt(Vector2Int tile) => _city.Roads.IsSidewalk(tile.x, tile.y);

        private bool IsWalkTile(int x, int z) => IsRoad(x, z) || _city.Roads.IsSidewalk(x, z);

        private bool CanReverse(Vector2Int tile, int direction) => IsSidewalkAt(tile) ||
            IsSidewalkAt(tile + Dir2D[direction]) || _city.Roads.CanPedestrianCross(tile.x, tile.y);

        private bool IsRoad(int x, int z) =>
            x >= 0 && z >= 0 && x < CitySimulation.GridSize && z < CitySimulation.GridSize &&
            _city.GetCell(x, z).Type == CellType.Road;

        public void Dispose()
        {
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_go != null) UnityEngine.Object.Destroy(_go);
        }
    }
}
