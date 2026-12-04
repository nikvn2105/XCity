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
        private readonly Material _material;
        private readonly Mesh _mesh = new Mesh { name = "City information" };
        private readonly GameObject _root;
        private (CityOverlayMode Mode, long Tick, int Buildings, int Roads, int Transit, int Districts, int Terrain, int Zones, int X, int Z) _shown;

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
            _mesh.MarkDynamic();
            _root.SetActive(false);
        }

        // Every overlay mode except PollutedWater, which is an always-on water tint and not in the overlay list.
        internal static bool Supports(CityOverlayMode mode) => mode != CityOverlayMode.PollutedWater;

        internal void Draw(CityOverlayMode mode, Vector3 target)
        {
            var state = (mode, _city.Economy.TickCount, _city.Buildings.Version, _city.Roads.Version, _city.Transit.Version, _city.Districts.Version, _city.Terrain.Version, _city.Zones.Version,
                Mathf.FloorToInt(target.x / 64), Mathf.FloorToInt(target.z / 64));
            if (state == _shown) return;
            _shown = state;
            bool visible = mode != CityOverlayMode.None;
            if (_root.activeSelf != visible) _root.SetActive(visible);
            if (!visible) return;
            _builder.Clear();
            var bounds = new Bounds2D((_shown.X - 6) * 64, (_shown.Z - 6) * 64, (_shown.X + 7) * 64, (_shown.Z + 7) * 64);
            if (mode == CityOverlayMode.Traffic)
            {
                _city.Roads.QueryEdgesInBounds(bounds, _hits);
                foreach (var id in _hits)
                {
                    if (!_city.Roads.TryGetEdge(id, out var edge)) continue;
                    var tint = Tint(1 - Mathf.Clamp01(edge.TrafficLoad));
                    float halfWidth = RoadProfile.Get(edge.Kind).RoadwayHalfWidth;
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

        private float WorkingAgeShare() => _city.Economy.Population == 0 ? 0 :
            Mathf.Clamp01((float)_city.Economy.Workers / _city.Economy.Population);

        private bool HasStop(EntityId edge)
        {
            if (!edge.IsValid) return false;
            var stops = _city.Transit.Stops;
            for (int i = 0; i < stops.Count; i++)
                if (stops[i].EdgeId.Value == edge) return true;
            return false;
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
