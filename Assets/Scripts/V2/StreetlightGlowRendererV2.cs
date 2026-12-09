using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace XCity.V2
{
    // Batched additive night streetlight glow: emissive lamp heads + halos at 5.5m and
    // warm golden radial ground pools on road & sidewalk surfaces. Rebuilds only on road edits (0 per-frame allocs).
    internal sealed class StreetlightGlowRendererV2 : IDisposable
    {
        private const float LampSpacing = 18f;
        private const float LampEndMargin = 5f;
        private const float PoleHeight = 5.5f;
        private const float CurbHeight = 0.12f;
        private const float PoolLift = 0.14f;
        private const int PoolSegments = 12;

        private static readonly Color32 LampHeadCore = new Color32(255, 228, 154, 255);
        private static readonly Color32 LampHaloCenter = new Color32(255, 208, 118, 220);
        private static readonly Color32 LampHaloEdge = new Color32(255, 190, 92, 0);
        private static readonly Color32 PoolCenter = new Color32(255, 198, 108, 215);
        private static readonly Color32 PoolMid = new Color32(255, 186, 94, 110);
        private static readonly Color32 PoolEdge = new Color32(255, 174, 82, 0);
        private static readonly Color32 SpillCenter = new Color32(255, 198, 114, 128);
        private static readonly Color32 SpillSide = new Color32(255, 190, 102, 72);
        private static readonly Color32 SpillEdge = new Color32(255, 176, 84, 0);

        internal readonly struct ExtraLamp
        {
            internal readonly Vector3 HeadPosition;
            internal readonly Vector3 GroundCenter;
            internal readonly Vector3 Right;
            internal readonly Vector3 Forward;
            internal readonly float SurfaceY;
            internal readonly float InnerRadius;
            internal readonly float OuterRadius;

            internal ExtraLamp(Vector3 headPosition, Vector3 groundCenter, Vector3 right, Vector3 forward,
                float surfaceY, float innerRadius = 2.6f, float outerRadius = 5.8f)
            {
                HeadPosition = headPosition;
                GroundCenter = groundCenter;
                Right = right;
                Forward = forward;
                SurfaceY = surfaceY;
                InnerRadius = innerRadius;
                OuterRadius = outerRadius;
            }
        }

        private readonly RoadNetworkV2 _roads;
        private readonly ContinuousHeightmap _terrain;
        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private readonly MeshBuilder _builder = new MeshBuilder();
        private readonly List<EntityId> _edgeIds = new List<EntityId>(128);
        private readonly List<EntityId> _neighborIds = new List<EntityId>(8);
        private readonly List<EntityId> _buildingIds = new List<EntityId>(256);
        private readonly Dictionary<EntityId, List<ExtraLamp>> _parkLamps = new Dictionary<EntityId, List<ExtraLamp>>();
        private readonly List<ExtraLamp> _quayLamps = new List<ExtraLamp>();
        private readonly Vector2[] _ringDir = new Vector2[PoolSegments];
        private BuildingManagerV2 _buildings;
        private Func<EntityId, bool> _underConstruction;
        internal void SetConstructionCheck(Func<EntityId, bool> check) => _underConstruction = check;
        internal void InvalidateBuildings() => _dirty = true;
        private bool _dirty = true;

        internal StreetlightGlowRendererV2(Transform parent, RoadNetworkV2 roads, ContinuousHeightmap terrain,
            Material glowMaterial, BuildingManagerV2 buildings = null)
        {
            _roads = roads;
            _terrain = terrain;

            for (int i = 0; i < PoolSegments; i++)
            {
                float a = i * (Mathf.PI * 2f / PoolSegments);
                _ringDir[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            }

            _go = new GameObject("V2 streetlight glow");
            _go.transform.SetParent(parent, false);
            _mesh = new Mesh { name = "Streetlight glow", indexFormat = IndexFormat.UInt32 };
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = _go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = glowMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            _roads.EdgeChanged += OnEdgeChanged;
            SetBuildings(buildings);
        }

        internal void SetBuildings(BuildingManagerV2 buildings)
        {
            if (ReferenceEquals(_buildings, buildings)) return;
            if (_buildings != null) _buildings.BuildingChanged -= OnBuildingChanged;
            _buildings = buildings;
            if (_buildings != null) _buildings.BuildingChanged += OnBuildingChanged;
            _dirty = true;
        }

        private void OnEdgeChanged(EntityId _) => _dirty = true;
        private void OnBuildingChanged(EntityId _) => _dirty = true;

        internal void SetParkLamps(EntityId buildingId, List<ExtraLamp> lamps)
        {
            if (lamps == null || lamps.Count == 0)
            {
                RemoveParkLamps(buildingId);
                return;
            }
            if (!_parkLamps.TryGetValue(buildingId, out var list))
                _parkLamps.Add(buildingId, list = new List<ExtraLamp>(lamps.Count));
            else
                list.Clear();
            for (int i = 0; i < lamps.Count; i++) list.Add(lamps[i]);
            _dirty = true;
        }

        internal void RemoveParkLamps(EntityId buildingId)
        {
            if (_parkLamps.Remove(buildingId)) _dirty = true;
        }

        internal void SetQuayLamps(List<ExtraLamp> lamps)
        {
            _quayLamps.Clear();
            if (lamps != null)
                for (int i = 0; i < lamps.Count; i++) _quayLamps.Add(lamps[i]);
            _dirty = true;
        }

        private int _terrainVersion = -1;

        internal void Refresh()
        {
            if (!_dirty && _terrainVersion == _terrain.Version) return;
            _terrainVersion = _terrain.Version;
            _dirty = false;

            _builder.Clear();
            _edgeIds.Clear();
            _roads.QueryEdgesInBounds(new Bounds2D(0f, 0f, _roads.WorldSize, _roads.WorldSize), _edgeIds);

            for (int i = 0; i < _edgeIds.Count; i++)
            {
                if (!_roads.TryGetEdge(_edgeIds[i], out var edge)) continue;
                if (edge.Elevation == RoadElevationMode.Tunnel) continue;
                var profile = RoadProfile.Get(edge);
                bool divided = RoadProfile.UsesCenterMedianStreetlights(profile, edge);
                if (!divided && profile.SidewalkWidth <= 0f) continue;

                JunctionSolver.GetRenderEdgeTrims(_roads, edge.Id, out float startTrim, out float endTrim, out bool throughStart, out bool throughEnd);
                if (startTrim + endTrim > edge.Length)
                {
                    float scale = (startTrim + endTrim) > 1e-5f ? edge.Length / (startTrim + endTrim) : 0f;
                    startTrim *= scale;
                    endTrim *= scale;
                }
                float runStart = startTrim;
                float runEnd = edge.Length - endTrim;
                if (runEnd <= runStart) continue;

                float medianStart = float.NegativeInfinity, medianEnd = float.PositiveInfinity;
                float cutStart = 0f, cutEnd = 0f;
                bool hasCut = false;
                if (divided)
                {
                    _roads.GetConnectedEdges(edge.StartNode, _neighborIds);
                    if (_neighborIds.Count >= 3 && !throughStart) medianStart = runStart + 2.5f;
                    _roads.GetConnectedEdges(edge.EndNode, _neighborIds);
                    if (_neighborIds.Count >= 3 && !throughEnd) medianEnd = runEnd - 2.5f;
                    hasCut = RoadProfile.TryGetMedianOpeningSpan(edge, medianStart, edge.Length - medianEnd, out cutStart, out cutEnd);
                }

                float r = profile.RoadwayHalfWidth;
                float offset = RoadProfile.StreetlightLateralOffset(profile, divided);
                float armReach = divided ? 0f : RoadProfile.StreetlightArmReach;
                float inwardShift = divided ? 0f : -(offset - r + Mathf.Min(r * 0.55f, 2.4f));
                float innerRadius = divided ? 3.8f : 3.0f;
                float outerRadius = divided ? 8.2f : 6.8f;

                for (int mark = Mathf.CeilToInt(runStart / LampSpacing); mark * LampSpacing < runEnd; mark++)
                {
                    float s = mark * LampSpacing;
                    if (s < LampEndMargin || s > edge.Length - LampEndMargin) continue;
                    if (divided && (s < medianStart || s > medianEnd)) continue;
                    if (hasCut && s >= cutStart - 2f && s <= cutEnd + 2f) continue;
                    if (!(mark % 2 == 0 || !profile.HasTreesDecoration || edge.Kind == RoadKind.Highway || edge.Elevation != RoadElevationMode.Ground))
                        continue;

                    edge.Curve.SampleAtDistance(s, out var pos, out var tan);
                    var right2 = new Vec2(tan.X, tan.Z).Normalized.PerpRight;
                    var right = new Vector3(right2.X, 0f, right2.Z);
                    var fwd = new Vector3(tan.X, 0f, tan.Z);
                    if (fwd.sqrMagnitude > 1e-5f) fwd.Normalize();
                    else fwd = Vector3.forward;

                    var roadCenter = new Vector3(pos.X, pos.Y, pos.Z);
                    var foot = roadCenter + right * offset + Vector3.up * (divided ? 0.20f : CurbHeight);
                    var headPos = foot + Vector3.up * PoleHeight - right * armReach;

                    AddLampHeadAndHalo(headPos, right, fwd);
                    AddGroundPool(foot + right * inwardShift, roadCenter.y, edge.Elevation != RoadElevationMode.Ground, innerRadius, outerRadius);
                }
            }

            foreach (var pair in _parkLamps)
            {
                if (_underConstruction?.Invoke(pair.Key) == true) continue;
                var list = pair.Value;
                for (int i = 0; i < list.Count; i++)
                {
                    var lamp = list[i];
                    AddLampHeadAndHalo(lamp.HeadPosition, lamp.Right, lamp.Forward);
                    AddGroundPool(lamp.GroundCenter, lamp.SurfaceY, false, lamp.InnerRadius, lamp.OuterRadius);
                }
            }

            for (int i = 0; i < _quayLamps.Count; i++)
            {
                var lamp = _quayLamps[i];
                AddLampHeadAndHalo(lamp.HeadPosition, lamp.Right, lamp.Forward);
                AddGroundPool(lamp.GroundCenter, lamp.SurfaceY, true, lamp.InnerRadius, lamp.OuterRadius);
            }

            if (_buildings != null)
            {
                _buildingIds.Clear();
                _buildings.CopyIds(_buildingIds);
                for (int i = 0; i < _buildingIds.Count; i++)
                {
                    if (_underConstruction?.Invoke(_buildingIds[i]) == true || !_buildings.TryGet(_buildingIds[i], out var b)) continue;
                    if (IsCommercialSpillBuilding(in b))
                        AddCommercialSidewalkSpill(in b);
                    else if (BuildingMeshFactory.TryWorkshopYardLamp(b, out var lamp))
                    {
                        // Place the pool inward from the pole so it fits the smallest apron.
                        var rotation = Quaternion.Euler(0, b.YawRadians * Mathf.Rad2Deg, 0);
                        var center = RoadRibbonRenderer.Vector(b.Position) + rotation * new Vector3(lamp.x + 1.35f, 0, lamp.z);
                        AddGroundPool(center, b.Position.Y, true, .45f, 1.08f);
                    }
                }
            }

            _builder.ApplyTo(_mesh);
            _go.SetActive(_mesh.vertexCount > 0);
        }

        private static bool IsCommercialSpillBuilding(in BuildingEntity b)
        {
            if (b.Width < 2f || b.Depth < 2f) return false;
            if (b.Type == CellType.Commercial) return true;
            return b.Model == BuildingModel.VnShophouseRow
                || b.Model == BuildingModel.VnTownhouseRow
                || b.Model == BuildingModel.VnMiniApartment;
        }

        private void AddCommercialSidewalkSpill(in BuildingEntity b)
        {
            Vec2 right2 = b.Footprint.Axis;
            Vec2 fwd2 = right2.PerpLeft;
            Vec2 center2 = b.Footprint.Center;
            float baseY = b.Position.Y;

            float halfSpan = Mathf.Min(b.Width * 0.45f, 24f);
            float innerSpan = halfSpan * 0.65f;
            float nearZ = b.Depth * 0.46f;
            float reach = b.Type == CellType.Commercial || b.Model == BuildingModel.VnShophouseRow ? 4.2f : 3.0f;
            float farZ = b.Depth * 0.5f + reach;
            float farSpan = halfSpan + 1.1f;

            Vector3 nL = SpillPoint(center2, right2, fwd2, -halfSpan, nearZ, baseY);
            Vector3 nIL = SpillPoint(center2, right2, fwd2, -innerSpan, nearZ, baseY);
            Vector3 nIR = SpillPoint(center2, right2, fwd2, innerSpan, nearZ, baseY);
            Vector3 nR = SpillPoint(center2, right2, fwd2, halfSpan, nearZ, baseY);

            Vector3 fL = SpillPoint(center2, right2, fwd2, -farSpan, farZ, baseY);
            Vector3 fIL = SpillPoint(center2, right2, fwd2, -innerSpan, farZ, baseY);
            Vector3 fIR = SpillPoint(center2, right2, fwd2, innerSpan, farZ, baseY);
            Vector3 fR = SpillPoint(center2, right2, fwd2, farSpan, farZ, baseY);

            // Soft 3-strip warm ground spill fading from storefront apron across the sidewalk.
            _builder.AddQuadColors(nL, nIL, fIL, fL, SpillSide, SpillCenter, SpillEdge, SpillEdge, Vector3.up);
            _builder.AddQuadColors(nIL, nIR, fIR, fIL, SpillCenter, SpillCenter, SpillEdge, SpillEdge, Vector3.up);
            _builder.AddQuadColors(nIR, nR, fR, fIR, SpillCenter, SpillSide, SpillEdge, SpillEdge, Vector3.up);
        }

        private Vector3 SpillPoint(Vec2 center, Vec2 right, Vec2 fwd, float localX, float localZ, float baseY)
        {
            float wx = center.X + right.X * localX + fwd.X * localZ;
            float wz = center.Z + right.Z * localX + fwd.Z * localZ;
            return new Vector3(wx, SampleSurfaceY(wx, wz, baseY, false), wz);
        }

        private void AddLampHeadAndHalo(Vector3 headPos, Vector3 right, Vector3 fwd)
        {
            // Glowing fixture core enveloping the streetlamp head box.
            _builder.AddBox(headPos, new Vector3(0.62f, 0.24f, 0.38f), LampHeadCore, LampHeadCore);

            // Soft radial halo (two crossed vertical quads + one horizontal quad) around the lamp head.
            const float haloR = 1.55f;
            var center = headPos - Vector3.up * 0.06f;
            AddRadialCrossQuad(center, right * haloR, Vector3.up * (haloR * 0.78f), fwd);
            AddRadialCrossQuad(center, fwd * haloR, Vector3.up * (haloR * 0.78f), right);
            AddRadialCrossQuad(center, right * (haloR * 0.9f), fwd * (haloR * 0.9f), Vector3.up);
        }

        private void AddRadialCrossQuad(Vector3 center, Vector3 u, Vector3 v, Vector3 normal)
        {
            var c0 = center - u - v;
            var c1 = center - u + v;
            var c2 = center + u + v;
            var c3 = center + u - v;
            _builder.AddTriangleColors(center, c0, c1, LampHaloCenter, LampHaloEdge, LampHaloEdge, normal);
            _builder.AddTriangleColors(center, c1, c2, LampHaloCenter, LampHaloEdge, LampHaloEdge, normal);
            _builder.AddTriangleColors(center, c2, c3, LampHaloCenter, LampHaloEdge, LampHaloEdge, normal);
            _builder.AddTriangleColors(center, c3, c0, LampHaloCenter, LampHaloEdge, LampHaloEdge, normal);
        }

        private void AddGroundPool(Vector3 center, float roadY, bool elevated, float innerR, float outerR)
        {
            float cy = SampleSurfaceY(center.x, center.z, roadY, elevated);
            var c = new Vector3(center.x, cy, center.z);

            for (int i = 0; i < PoolSegments; i++)
            {
                int next = (i + 1) % PoolSegments;
                Vector2 d0 = _ringDir[i];
                Vector2 d1 = _ringDir[next];

                float i0x = center.x + d0.x * innerR;
                float i0z = center.z + d0.y * innerR;
                float i1x = center.x + d1.x * innerR;
                float i1z = center.z + d1.y * innerR;

                float o0x = center.x + d0.x * outerR;
                float o0z = center.z + d0.y * outerR;
                float o1x = center.x + d1.x * outerR;
                float o1z = center.z + d1.y * outerR;

                var pIn0 = new Vector3(i0x, SampleSurfaceY(i0x, i0z, roadY, elevated), i0z);
                var pIn1 = new Vector3(i1x, SampleSurfaceY(i1x, i1z, roadY, elevated), i1z);
                var pOut0 = new Vector3(o0x, SampleSurfaceY(o0x, o0z, roadY, elevated), o0z);
                var pOut1 = new Vector3(o1x, SampleSurfaceY(o1x, o1z, roadY, elevated), o1z);

                // Inner bright cone
                _builder.AddTriangleColors(c, pIn0, pIn1, PoolCenter, PoolMid, PoolMid, Vector3.up);
                // Outer smooth falloff skirt
                _builder.AddTriangleColors(pIn0, pOut0, pOut1, PoolMid, PoolEdge, PoolEdge, Vector3.up);
                _builder.AddTriangleColors(pIn0, pOut1, pIn1, PoolMid, PoolEdge, PoolMid, Vector3.up);
            }
        }

        private float SampleSurfaceY(float x, float z, float roadY, bool elevated)
        {
            if (elevated) return roadY + PoolLift;
            float groundY = _terrain.SampleHeight(x, z);
            return Mathf.Max(roadY, groundY) + PoolLift;
        }

        public void Dispose()
        {
            _roads.EdgeChanged -= OnEdgeChanged;
            if (_buildings != null) _buildings.BuildingChanged -= OnBuildingChanged;
            Object.Destroy(_mesh);
            Object.Destroy(_go);
        }
    }
}
