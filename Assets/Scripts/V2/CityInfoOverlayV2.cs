using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity.V2
{
    internal sealed class CityInfoOverlayV2 : IDisposable
    {
        private readonly RestoredCityV2 _city;
        private readonly MeshBuilder _builder = new MeshBuilder();
        private readonly List<EntityId> _hits = new List<EntityId>();
        private readonly HashSet<EntityId> _stopEdges = new HashSet<EntityId>();
        private readonly Dictionary<EntityId, int> _undergroundEdgeColors = new Dictionary<EntityId, int>();
        private readonly Dictionary<EntityId, int> _metroStationColors = new Dictionary<EntityId, int>();
        private readonly List<RailEdge> _routeEdgesScratch = new List<RailEdge>(16);
        private readonly List<bool> _routeForwardScratch = new List<bool>(16);
        private readonly List<EntityId> _routeNodesScratch = new List<EntityId>(16);
        private readonly Material _material;
        private readonly Material _bufferMaterial;
        private readonly Mesh _bufferMesh = new Mesh { name = "Pollution setbacks" };
        private readonly MeshBuilder _bufferBuilder = new MeshBuilder();
        private readonly GameObject _bufferRoot;
        private (bool Brush, Vec2 Center, float Hard, float Soft, int Buildings, int Districts, int Terrain) _bufferState;
        private readonly Mesh _mesh = new Mesh { name = "City information" };
        private readonly GameObject _root;
        // Combined water view: buildings (supply + sewage) on the main mesh, polluted surface on its own layer.
        private readonly MeshBuilder _pollutionBuilder = new MeshBuilder();
        private readonly Material _pollutionMaterial;
        private readonly Mesh _pollutionMesh = new Mesh { name = "City information water pollution" };
        private readonly GameObject _pollutionRoot;
        private int _stopEdgesVersion = -1;
        private (int Rails, int Transit) _metroColorVersion = (-1, -1);
        private (CityOverlayMode Mode, long Tick, int Buildings, int Roads, int Rails, int Transit, int Districts, int Terrain, int Zones, int UtilityLines, int X, int Z) _shown;

        internal CityInfoOverlayV2(Transform parent, RestoredCityV2 city)
        {
            _city = city;
            _material = new Material(Resources.Load<Shader>("XCityOverlay"));
            _root = new GameObject("City information");
            _root.transform.SetParent(parent, false);
            _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = _root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _mesh.indexFormat = IndexFormat.UInt32;
            _mesh.MarkDynamic();
            _root.SetActive(false);
            _bufferMaterial = new Material(_material);
            _bufferMaterial.SetFloat("_OverlayZTest", (float)CompareFunction.LessEqual);
            _bufferMaterial.SetFloat("_UseVertexAlpha", 1);
            _bufferRoot = new GameObject("Pollution setbacks");
            _bufferRoot.transform.SetParent(parent, false);
            _bufferRoot.AddComponent<MeshFilter>().sharedMesh = _bufferMesh;
            var bufferRenderer = _bufferRoot.AddComponent<MeshRenderer>();
            bufferRenderer.sharedMaterial = _bufferMaterial;
            bufferRenderer.shadowCastingMode = ShadowCastingMode.Off;
            bufferRenderer.receiveShadows = false;
            _bufferMesh.indexFormat = IndexFormat.UInt32;
            _bufferMesh.MarkDynamic();
            _bufferRoot.SetActive(false);

            _pollutionMaterial = new Material(_material);
            _pollutionMaterial.SetFloat("_OverlayZTest", (float)CompareFunction.LessEqual);
            _pollutionMaterial.SetFloat("_UseVertexAlpha", 1);
            _pollutionRoot = new GameObject("City information water pollution");
            _pollutionRoot.transform.SetParent(parent, false);
            _pollutionRoot.AddComponent<MeshFilter>().sharedMesh = _pollutionMesh;
            var pollutionRenderer = _pollutionRoot.AddComponent<MeshRenderer>();
            pollutionRenderer.sharedMaterial = _pollutionMaterial;
            pollutionRenderer.shadowCastingMode = ShadowCastingMode.Off;
            pollutionRenderer.receiveShadows = false;
            _pollutionMesh.indexFormat = IndexFormat.UInt32;
            _pollutionMesh.MarkDynamic();
            _pollutionRoot.SetActive(false);
        }

        internal void DrawPollutionBuffers(bool brush, in BuildingEntity preview, EntityId extensionOwner)
        {
            var buildings = _city.Buildings;
            var (hard, soft) = PollutionSeparationRules.PreviewBuffers(preview, buildings, _city.Districts, extensionOwner);
            bool visible = brush || hard > 0;
            if (_bufferRoot.activeSelf != visible) _bufferRoot.SetActive(visible);
            if (!visible) return;
            var state = (brush, preview.Footprint.Center, hard, soft, buildings.Version, _city.Districts.Version, _city.Terrain.Version);
            if (state.Equals(_bufferState)) return;
            _bufferState = state;
            _bufferBuilder.Clear();
            if (brush)
            {
                buildings.CopyIds(_hits);
                foreach (var id in _hits)
                {
                    if (!buildings.TryGet(id, out var b) || b.ParentBuildingId.IsValid) continue;
                    float inner = PollutionSeparationRules.GetHardBufferRadius(b, buildings, _city.Districts);
                    if (inner <= 0) continue;
                    AddBuffers(b.Footprint.Center, inner, PollutionSeparationRules.GetSoftBufferRadius(b, buildings, _city.Districts));
                }
            }
            if (hard > 0) AddBuffers(preview.Footprint.Center, hard, soft);
            _bufferBuilder.ApplyTo(_bufferMesh);
        }

        private void AddBuffers(Vec2 center, float hard, float soft)
        {
            AddRing(soft, new Color32(255, 177, 45, 200));
            AddRing(hard, new Color32(255, 60, 52, 225));

            void AddRing(float radius, Color32 tint)
            {
                Vector3 At(float r, float angle)
                {
                    var p = center + new Vec2(Mathf.Cos(angle), Mathf.Sin(angle)) * r;
                    return Point(p, _city.Terrain.SampleHeight(p.X, p.Z) + .18f);
                }

                const int segments = 96;
                const float turn = 2 * Mathf.PI / segments;
                var inner = At(radius - 1.1f, 0);
                var outer = At(radius + 1.1f, 0);
                for (int i = 1; i <= segments; i++)
                {
                    var nextInner = At(radius - 1.1f, i * turn);
                    var nextOuter = At(radius + 1.1f, i * turn);
                    _bufferBuilder.AddQuad(inner, outer, nextOuter, nextInner, Vector3.up, tint);
                    inner = nextInner;
                    outer = nextOuter;
                }
            }
        }

        internal void Draw(CityOverlayMode mode, Vector3 target)
        {
            bool naturalResources = mode == CityOverlayMode.OreSurvey ||
                mode == CityOverlayMode.FarmSoil && _city.Terrain.Resources != null;
            long revision = naturalResources ? 0 :
                mode == CityOverlayMode.PollutedWater ? _city.Economy.Fields.PollutionVersion : _city.Economy.TickCount;
            int utilityLines = mode is CityOverlayMode.Power or CityOverlayMode.Water or CityOverlayMode.Sewage ? _city.Economy.Utilities.LineVersion : 0;
            var state = (mode, revision, _city.Buildings.Version, _city.Roads.Version, _city.Rails.Version, _city.Transit.Version, _city.Districts.Version, _city.Terrain.Version, _city.Zones.Version, utilityLines,
                Mathf.FloorToInt(target.x / 64), Mathf.FloorToInt(target.z / 64));
            if (state == _shown) return;
            _shown = state;
            bool visible = mode != CityOverlayMode.None;
            if (_root.activeSelf != visible) _root.SetActive(visible);
            bool combinedWater = mode == CityOverlayMode.Water;
            if (_pollutionRoot.activeSelf != combinedWater) _pollutionRoot.SetActive(combinedWater);
            if (!visible) return;
            _builder.Clear();
            var bounds = new Bounds2D((_shown.X - 6) * 64, (_shown.Z - 6) * 64, (_shown.X + 7) * 64, (_shown.Z + 7) * 64);
            bool pollutedWater = mode == CityOverlayMode.PollutedWater;
            bool underground = mode == CityOverlayMode.Underground;
            _material.SetFloat("_OverlayZTest", (float)(pollutedWater || naturalResources ? CompareFunction.LessEqual : CompareFunction.Always));
            _material.SetFloat("_UseVertexAlpha", (pollutedWater || underground || naturalResources) ? 1 : 0);
            if (combinedWater)
            {
                _pollutionBuilder.Clear();
                AddWaterPollution(bounds, _pollutionBuilder);
                _pollutionBuilder.ApplyTo(_pollutionMesh);
            }
            if (naturalResources) AddNaturalResources(bounds, mode == CityOverlayMode.OreSurvey);
            else if (pollutedWater) AddWaterPollution(bounds, _builder);
            else if (underground) AddUndergroundMetroOverlay(bounds);
            else if (mode == CityOverlayMode.Traffic)
            {
                _city.Roads.QueryEdgesInBounds(bounds, _hits);
                foreach (var id in _hits)
                {
                    if (!_city.Roads.TryGetEdge(id, out var edge)) continue;
                    var tint = Tint(1 - Mathf.Clamp01(edge.TrafficLoad));
                    float halfWidth = RoadProfile.Get(edge).RoadwayHalfWidth;
                    int sections = Mathf.Max(1, Mathf.CeilToInt(edge.Length / 4));
                    Vector3 lastLeft = default, lastRight = default;
                    for (int i = 0; i <= sections; i++)
                    {
                        edge.Curve.SampleAtDistance(edge.Length * i / sections, out var p, out var tangent);
                        var normal = new Vector3(-tangent.Z, 0, tangent.X).normalized * halfWidth;
                        var center = RoadRibbonRenderer.Vector(p) + Vector3.up * .15f;
                        var left = center + normal;
                        var right = center - normal;
                        if (i > 0) _builder.AddQuad(lastLeft, left, right, lastRight, Vector3.up, tint);
                        lastLeft = left;
                        lastRight = right;
                    }
                }
            }
            else
            {
                Span<Vec2> corners = stackalloc Vec2[4];
                _city.Buildings.QueryBuildings(bounds, _hits);
                foreach (var id in _hits)
                {
                    ref var b = ref _city.Buildings.GetSimulationRef(id);
                    float score = mode switch
                    {
                        CityOverlayMode.Power => b.Powered ? 1 : 0,
                        // The combined water view: half the score for clean supply, half for sewage.
                        CityOverlayMode.Water => (b.Watered && !b.DirtyWater ? .5f : 0f) + (b.Sewered ? .5f : 0f),
                        CityOverlayMode.Sewage => b.Sewered ? 1 : 0,
                        CityOverlayMode.Garbage => !ServiceCoverageV2.NeedsGarbageService(in b) ? -1 :
                            ServiceCoverageV2.HasGarbageService(in b) ? 1 : 0,
                        CityOverlayMode.Education => b.MissingSchoolMask != 0 ? 0 : (b.Coverage & CoverageV2.Education) != 0 ? 1 : 0,
                        CityOverlayMode.Services => (b.Coverage & (CoverageV2.Fire | CoverageV2.Health | CoverageV2.Police)) != 0 ? 1 : 0,
                        CityOverlayMode.Environment => 1 - _city.Economy.Fields.SampleAirPollution(b.Footprint.Center) / 100,
                        // V2 has no per-building age record: tint homes by the city's working-age share.
                        CityOverlayMode.Age => b.Type == CellType.Residential ? WorkingAgeShare() : -1,
                        CityOverlayMode.Happiness => b.Type == CellType.Residential ? 1 - Mathf.Clamp01(b.HousingStress / 3f) :
                            _city.Economy.Fields.SampleLandValue(b.Footprint.Center) / 100,
                        CityOverlayMode.District => _city.Districts.TryFindDistrictAt(b.Footprint.Center, out _) ? 1 : 0,
                        CityOverlayMode.PublicTransit => HasStop(b.Access.EdgeId) ? 1 : 0,
                        CityOverlayMode.FarmSoil => 1 - Mathf.Clamp01(_city.Buildings.Terrain.SampleSlope(b.Footprint.Center.X, b.Footprint.Center.Z) * 2),
                        CityOverlayMode.ResidentialGrowth => b.Type == CellType.Residential ? Mathf.Clamp01(b.Level / 3f) : -1,
                        _ => _city.Economy.Fields.SampleLandValue(b.Footprint.Center) / 100
                    };
                    if (score < 0) continue;
                    b.Footprint.GetCorners(corners);
                    float y = b.Position.Y + .15f;
                    _builder.AddQuad(Point(corners[0], y), Point(corners[1], y), Point(corners[2], y), Point(corners[3], y), Vector3.up, Tint(score));
                }
            }
            if (mode is CityOverlayMode.Power or CityOverlayMode.Water or CityOverlayMode.Sewage)
            {
                Span<Vec2> corners = stackalloc Vec2[4];
                _city.Zones.QuerySlots(bounds, _hits);
                foreach (var id in _hits)
                {
                    if (!_city.Zones.TryGetSlot(id, out var slot) || slot.Category == ZoneCategory.None ||
                        slot.Blocked || slot.Row != 0 || slot.OccupyingBuilding.IsValid) continue;
                    var reason = _city.Economy.GrowthReason(slot);
                    bool missing = mode == CityOverlayMode.Power ? reason == ZoneGrowthReason.NoPower :
                        mode == CityOverlayMode.Water ? (reason == ZoneGrowthReason.NoWater || reason == ZoneGrowthReason.NoSewage) :
                        reason == ZoneGrowthReason.NoSewage;
                    if (!missing) continue;
                    slot.Footprint.GetCorners(corners);
                    _builder.AddQuad(Point(corners[0], slot.GroundY + .2f), Point(corners[1], slot.GroundY + .2f),
                        Point(corners[2], slot.GroundY + .2f), Point(corners[3], slot.GroundY + .2f), Vector3.up, Tint(0));
                }
            }
            _builder.ApplyTo(_mesh);
        }

        private void AddNaturalResources(in Bounds2D bounds, bool survey)
        {
            var terrain = _city.Terrain;
            if (terrain.Resources is not MapResourcesV2 resources) return;
            const int stride = 16;
            int end = Mathf.FloorToInt(terrain.WorldSize);
            for (int x = Math.Max(0, (int)bounds.MinX); x <= Math.Min(end, bounds.MaxX) - stride; x += stride)
            for (int z = Math.Max(0, (int)bounds.MinZ); z <= Math.Min(end, bounds.MaxZ) - stride; z += stride)
            {
                var center = new Vec2(x + stride * .5f, z + stride * .5f);
                if (!terrain.IsLand(center.X, center.Z)) continue;
                Color32 color;
                if (survey)
                {
                    if (!resources.OreSurvey(center)) continue;
                    color = new Color32(238, 158, 72, 146);
                }
                else
                {
                    float fertility = terrain.FarmSuitabilityAt(center);
                    if (fertility < .12f) continue;
                    color = new Color32(109, 202, 78, (byte)Mathf.RoundToInt(44 + fertility * 145));
                }
                for (int i = x; i < x + stride; i += 8)
                for (int j = z; j < z + stride; j += 8)
                    _builder.AddQuad(At(i, j), At(i, j + 8), At(i + 8, j + 8), At(i + 8, j), Vector3.up, color);
            }

            Vector3 At(int x, int z) => new Vector3(x, terrain.SampleHeight(x, z) + .19f, z);
        }

        private void AddWaterPollution(in Bounds2D bounds, MeshBuilder builder)
        {
            var terrain = _city.Terrain;
            var fields = _city.Economy.Fields;
            float step = terrain.VertexSpacing;
            int end = terrain.VertexResolution - 1;
            int x0 = Math.Max(0, Mathf.FloorToInt(bounds.MinX / step));
            int z0 = Math.Max(0, Mathf.FloorToInt(bounds.MinZ / step));
            int x1 = Math.Min(end, Mathf.CeilToInt(bounds.MaxX / step));
            int z1 = Math.Min(end, Mathf.CeilToInt(bounds.MaxZ / step));
            Span<Vector3> clipped = stackalloc Vector3[4];
            for (int x = x0; x < x1; x++)
            for (int z = z0; z < z1; z++)
            {
                int vertex = x * terrain.VertexResolution + z;
                if (terrain.VertexWaterKind(vertex) == WaterKind.Sea) continue;
                int next = vertex + terrain.VertexResolution;
                float h0 = terrain.Height(vertex), h1 = terrain.Height(vertex + 1);
                float h2 = terrain.Height(next + 1), h3 = terrain.Height(next);
                if (Mathf.Min(Mathf.Min(h0, h1), Mathf.Min(h2, h3)) >= 0) continue;
                float aX = x * step, aZ = z * step, bX = aX + step, bZ = aZ + step;
                var a = new Vector3(aX, h0, aZ);
                var b = new Vector3(aX, h1, bZ);
                var c = new Vector3(bX, h2, bZ);
                var d = new Vector3(bX, h3, aZ);
                AddTriangle(a, b, c, clipped);
                AddTriangle(a, c, d, clipped);
            }

            void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Span<Vector3> output)
            {
                int count = TerrainChunkRendererV2.ClipWaterTriangle(a, b, c, output);
                for (int i = 1; i < count - 1; i++)
                {
                    var p = output[0]; var q = output[i]; var r = output[i + 1];
                    builder.AddTriangleColors(Surface(p), Surface(q), Surface(r), TintWater(p), TintWater(q), TintWater(r), Vector3.up);
                }
            }

            Color32 TintWater(Vector3 p)
            {
                float level = Mathf.Clamp01(fields.SampleWaterPollution(new Vec2(p.x, p.z)) / 50f);
                var color = Color.Lerp(new Color(.22f, .77f, .91f, .24f), new Color(.83f, .24f, .09f, .90f), level);
                return color;
            }

            static Vector3 Surface(Vector3 p) => new Vector3(p.x, .04f, p.z);
        }

        private void RefreshMetroLineColors()
        {
            var version = (_city.Rails.Version, _city.Transit.Version);
            if (_metroColorVersion == version) return;
            _metroColorVersion = version;
            _undergroundEdgeColors.Clear();
            _metroStationColors.Clear();
            var routes = _city.Transit.Routes;
            for (int r = 0; r < routes.Count; r++)
            {
                var route = routes[r];
                if (route.Mode != (int)TransitModeV2.Metro || route.Stops == null || route.Stops.Length == 0) continue;
                int colorIdx = ((route.ColorIndex % 16) + 16) % 16;
                for (int s = 0; s < route.Stops.Length; s++)
                {
                    var stationId = route.Stops[s].Value;
                    if (stationId.IsValid && !_metroStationColors.ContainsKey(stationId))
                        _metroStationColors.Add(stationId, colorIdx);
                }
                for (int s = 0; s < route.Stops.Length - 1; s++)
                {
                    var nodeA = _city.StationNode(route.Stops[s].Value);
                    var nodeB = _city.StationNode(route.Stops[s + 1].Value);
                    if (!nodeA.IsValid || !nodeB.IsValid) continue;
                    if (!_city.Rails.TryFindShortestPath(nodeA, nodeB, _routeEdgesScratch, _routeForwardScratch, _routeNodesScratch))
                        continue;
                    for (int e = 0; e < _routeEdgesScratch.Count; e++)
                    {
                        var edge = _routeEdgesScratch[e];
                        if (edge.IsUnderground && !_undergroundEdgeColors.ContainsKey(edge.Id))
                            _undergroundEdgeColors.Add(edge.Id, colorIdx);
                    }
                }
            }
        }

        private static Color32 MetroLineColor(int colorIndex, byte alpha)
        {
            var baseColor = DistrictPalette.DistrictColor(((colorIndex % 16) + 16) % 16);
            return new Color32(baseColor.r, baseColor.g, baseColor.b, alpha);
        }

        private void AddUndergroundMetroOverlay(in Bounds2D bounds)
        {
            RefreshMetroLineColors();
            // Subtle subterranean dimming veil across visible bounds so glowing tunnels pop through terrain.
            var veil = new Color32(10, 20, 38, 108);
            float veilY = 0.08f;
            _builder.AddQuad(
                new Vector3(bounds.MinX, veilY, bounds.MinZ),
                new Vector3(bounds.MinX, veilY, bounds.MaxZ),
                new Vector3(bounds.MaxX, veilY, bounds.MaxZ),
                new Vector3(bounds.MaxX, veilY, bounds.MinZ),
                Vector3.up, veil);

            // Draw glowing underground Metro tunnels colored by assigned Metro route (or neon cyan if unassigned).
            var defaultGlow = new Color32(46, 213, 255, 220);
            var defaultHalo = new Color32(28, 160, 230, 110);
            var railEdges = _city.Rails.Edges;
            for (int e = 0; e < railEdges.Count; e++)
            {
                if (!_city.Rails.TryGetEdge(railEdges[e], out var edge) || !edge.IsUnderground) continue;
                var edgeBounds = edge.Curve.ComputeBounds2D(4f);
                if (!edgeBounds.Intersects(bounds)) continue;
                bool hasRoute = _undergroundEdgeColors.TryGetValue(edge.Id, out int colorIdx);
                Color32 coreColor = hasRoute ? MetroLineColor(colorIdx, 240) : defaultGlow;
                Color32 haloColor = hasRoute ? MetroLineColor(colorIdx, 115) : defaultHalo;

                float length = edge.Curve.Length;
                int sections = Mathf.Max(2, Mathf.CeilToInt(length / 5f));
                Vector3 prevCoreL = default, prevCoreR = default;
                Vector3 prevHaloL = default, prevHaloR = default;
                for (int i = 0; i <= sections; i++)
                {
                    edge.Curve.SampleAtDistance(length * i / sections, out var p, out var tangent);
                    var normal = new Vector3(-tangent.Z, 0f, tangent.X).normalized;
                    if (normal.sqrMagnitude < 1e-6f) normal = Vector3.right;
                    var center = RoadRibbonRenderer.Vector(p) + Vector3.up * 0.25f;
                    var coreL = center + normal * 1.35f;
                    var coreR = center - normal * 1.35f;
                    var haloL = center + normal * 2.85f;
                    var haloR = center - normal * 2.85f;
                    if (i > 0)
                    {
                        _builder.AddQuad(prevHaloL, haloL, haloR, prevHaloR, Vector3.up, haloColor);
                        _builder.AddQuad(prevCoreL, coreL, coreR, prevCoreR, Vector3.up, coreColor);
                    }
                    prevCoreL = coreL; prevCoreR = coreR;
                    prevHaloL = haloL; prevHaloR = haloR;
                }
            }

            // Highlight every MetroStation through terrain and buildings with a glowing subterranean beacon ring.
            _city.Buildings.QueryBuildings(bounds, _hits);
            for (int i = 0; i < _hits.Count; i++)
            {
                if (!_city.Buildings.TryGet(_hits[i], out var b) || b.Model != BuildingModel.MetroStation) continue;
                bool hasRoute = _metroStationColors.TryGetValue(b.Id, out int colorIdx);
                Color32 ringColor = hasRoute ? MetroLineColor(colorIdx, 245) : new Color32(64, 240, 255, 245);
                Color32 coreColor = new Color32(235, 252, 255, 255);
                float groundY = b.Position.Y + 0.35f;
                float underY = b.Position.Y + RailNetworkV2.UndergroundDepthMeters + 0.35f;
                var topCenter = new Vector3(b.Position.X, groundY, b.Position.Z);
                var subCenter = new Vector3(b.Position.X, underY, b.Position.Z);
                AddMarkerDisc(topCenter, 5.2f, ringColor);
                AddMarkerDisc(topCenter + Vector3.up * 0.05f, 2.4f, coreColor);
                AddMarkerDisc(subCenter, 4.4f, ringColor);
                // Vertical shaft ribbon connecting surface station entrance down to the -8m underground platform.
                var shaftSide = Vector3.right * 0.9f;
                var shaftFwd = Vector3.forward * 0.9f;
                _builder.AddQuad(subCenter - shaftSide, topCenter - shaftSide, topCenter + shaftSide, subCenter + shaftSide, Vector3.forward, ringColor);
                _builder.AddQuad(subCenter - shaftFwd, topCenter - shaftFwd, topCenter + shaftFwd, subCenter + shaftFwd, Vector3.right, ringColor);
            }
        }

        private void AddMarkerDisc(Vector3 center, float radius, Color32 color)
        {
            const int segments = 12;
            Vector3 prev = center + new Vector3(radius, 0f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float angle = i * (Mathf.PI * 2f / segments);
                Vector3 next = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                _builder.AddTriangle(center, next, prev, Vector3.up, color);
                prev = next;
            }
        }

        private float WorkingAgeShare() => _city.Economy.Population == 0 ? 0 :
            Mathf.Clamp01((float)_city.Economy.Workers / _city.Economy.Population);

        private bool HasStop(EntityId edge)
        {
            if (!edge.IsValid) return false;
            int version = _city.Transit.Version;
            if (_stopEdgesVersion != version)
            {
                _stopEdges.Clear();
                var stops = _city.Transit.Stops;
                for (int i = 0; i < stops.Count; i++)
                    _stopEdges.Add(stops[i].EdgeId.Value);
                _stopEdgesVersion = version;
            }
            return _stopEdges.Contains(edge);
        }

        private static Color32 Tint(float score) => Color.Lerp(new Color(.92f, .28f, .17f), new Color(.18f, .77f, .38f), score);
        private static Vector3 Point(Vec2 p, float y) => new Vector3(p.X, y, p.Z);

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_root);
            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_material);
            UnityEngine.Object.Destroy(_pollutionRoot);
            UnityEngine.Object.Destroy(_pollutionMesh);
            UnityEngine.Object.Destroy(_pollutionMaterial);
            UnityEngine.Object.Destroy(_bufferRoot);
            UnityEngine.Object.Destroy(_bufferMesh);
            UnityEngine.Object.Destroy(_bufferMaterial);
        }
    }
}
