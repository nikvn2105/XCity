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
        private readonly Material _material;
        private readonly Mesh _mesh = new Mesh { name = "City information" };
        private readonly GameObject _root;
        private int _stopEdgesVersion = -1;
        private (CityOverlayMode Mode, long Tick, int Buildings, int Roads, int Transit, int Districts, int Terrain, int Zones, int UtilityLines, int X, int Z) _shown;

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
        }

        internal void Draw(CityOverlayMode mode, Vector3 target)
        {
            long revision = mode == CityOverlayMode.PollutedWater ? _city.Economy.Fields.PollutionVersion : _city.Economy.TickCount;
            int utilityLines = mode is CityOverlayMode.Power or CityOverlayMode.Water or CityOverlayMode.Sewage ? _city.Economy.Utilities.LineVersion : 0;
            var state = (mode, revision, _city.Buildings.Version, _city.Roads.Version, _city.Transit.Version, _city.Districts.Version, _city.Terrain.Version, _city.Zones.Version, utilityLines,
                Mathf.FloorToInt(target.x / 64), Mathf.FloorToInt(target.z / 64));
            if (state == _shown) return;
            _shown = state;
            bool visible = mode != CityOverlayMode.None;
            if (_root.activeSelf != visible) _root.SetActive(visible);
            if (!visible) return;
            _builder.Clear();
            var bounds = new Bounds2D((_shown.X - 6) * 64, (_shown.Z - 6) * 64, (_shown.X + 7) * 64, (_shown.Z + 7) * 64);
            bool pollutedWater = mode == CityOverlayMode.PollutedWater;
            _material.SetFloat("_OverlayZTest", (float)(pollutedWater ? CompareFunction.LessEqual : CompareFunction.Always));
            _material.SetFloat("_UseVertexAlpha", pollutedWater ? 1 : 0);
            if (pollutedWater) AddWaterPollution(bounds);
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
                        CityOverlayMode.Water => b.Watered && !b.DirtyWater ? 1 : 0,
                        CityOverlayMode.Sewage => b.Sewered ? 1 : 0,
                        CityOverlayMode.Garbage => (b.Coverage & CoverageV2.Garbage) != 0 ? 1 : 0,
                        CityOverlayMode.Education => (b.Coverage & CoverageV2.Education) != 0 ? 1 : 0,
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
                    bool missing = _city.Economy.GrowthReason(slot) == (mode == CityOverlayMode.Power ?
                        ZoneGrowthReason.NoPower : mode == CityOverlayMode.Water ? ZoneGrowthReason.NoWater : ZoneGrowthReason.NoSewage);
                    if (!missing) continue;
                    slot.Footprint.GetCorners(corners);
                    _builder.AddQuad(Point(corners[0], slot.GroundY + .2f), Point(corners[1], slot.GroundY + .2f),
                        Point(corners[2], slot.GroundY + .2f), Point(corners[3], slot.GroundY + .2f), Vector3.up, Tint(0));
                }
            }
            _builder.ApplyTo(_mesh);
        }

        private void AddWaterPollution(in Bounds2D bounds)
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
                    _builder.AddTriangleColors(Surface(p), Surface(q), Surface(r), TintWater(p), TintWater(q), TintWater(r), Vector3.up);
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
        }
    }
}
