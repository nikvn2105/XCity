using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    public enum CityOverlayMode
    {
        None,
        Power,
        Services,
        Education,
        Age,
        Environment,
        Happiness,
        LandValue,
        Garbage,
        Water,
        // Always on, separate instance: tints dirty river and lake water. Not in the overlay cycle.
        PollutedWater,
        Traffic,
        District,
        PublicTransit,
        FarmSoil,
        ResidentialGrowth
    }

    internal sealed class CityOverlaySystem : IDisposable
    {
        private const float OverlayY = 0.135f;

        private readonly CitySimulation _city;
        private readonly float _cellSize;
        private readonly MeshBuilder _builder = new MeshBuilder();
        private readonly List<Vector2Int> _polluters = new List<Vector2Int>(64);
        private readonly Dictionary<int, (Color32 Color, float Height)> _residentialTiles =
            new Dictionary<int, (Color32, float)>();

        private readonly GameObject _go;
        private readonly Material _material;
        internal DistrictOverlayLayer DistrictLayer { get; private set; }
        private ZoneBuildOverlay _zoneBuild;
        private readonly Mesh _mesh;

        private WorldView _view;
        private bool _dirty = true;
        private long _lastTick = -1;

        public CityOverlayMode Mode { get; private set; } = CityOverlayMode.None;

        public CityOverlaySystem(CitySimulation city, float cellSize, Material material, Transform parent)
        {
            _city = city;
            _cellSize = cellSize;
            _material = material;

            _mesh = new Mesh { name = "CityOverlay" };
            _mesh.MarkDynamic();

            _go = new GameObject("CityOverlay");
            _go.transform.SetParent(parent, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer renderer = _go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _go.SetActive(false);

            _city.CellChanged += OnCellChanged;
        }

        internal void ShowZoneBuild(CellType type, int depth, Color tint, Density? density = null)
        {
            _zoneBuild ??= new ZoneBuildOverlay(_city, _cellSize, _material, _go.transform.parent);
            _zoneBuild.Configure(type, depth, tint, density);
        }

        internal void HideZoneBuild() => _zoneBuild?.SetVisible(false);
        internal void UpdateZoneBuild() => _zoneBuild?.Update(_view);

        private void OnCellChanged(int x, int z) => _dirty = true;

        public void SetMode(CityOverlayMode mode)
        {
            if (Mode == mode) return;
            Mode = mode;
            _dirty = true;
            if (mode == CityOverlayMode.District && DistrictLayer == null)
                DistrictLayer = new DistrictOverlayLayer(_city, _cellSize, _material, _go.transform.parent);
            DistrictLayer?.SetVisible(mode == CityOverlayMode.District);
            // These views tint the existing chunk geometry, including in the far view.
            _go.SetActive(mode is not (CityOverlayMode.None or CityOverlayMode.Happiness or CityOverlayMode.Traffic or
                CityOverlayMode.District or CityOverlayMode.PublicTransit));
            if (mode == CityOverlayMode.None)
                _mesh.Clear();
        }

        public void CycleMode()
        {
            CityOverlayMode next = Mode switch
            {
                CityOverlayMode.None => CityOverlayMode.Power,
                CityOverlayMode.Power => CityOverlayMode.Services,
                CityOverlayMode.Services => CityOverlayMode.Education,
                CityOverlayMode.Education => CityOverlayMode.Age,
                CityOverlayMode.Age => CityOverlayMode.Environment,
                CityOverlayMode.Environment => CityOverlayMode.Happiness,
                CityOverlayMode.Happiness => CityOverlayMode.LandValue,
                CityOverlayMode.LandValue => CityOverlayMode.Garbage,
                CityOverlayMode.Garbage => CityOverlayMode.Water,
                CityOverlayMode.Water => CityOverlayMode.Traffic,
                CityOverlayMode.Traffic => CityOverlayMode.PublicTransit,
                CityOverlayMode.PublicTransit => CityOverlayMode.District,
                CityOverlayMode.District => CityOverlayMode.FarmSoil,
                CityOverlayMode.FarmSoil => CityOverlayMode.ResidentialGrowth,
                _ => CityOverlayMode.None
            };
            SetMode(next);
        }

        public string GetModeLabel() => Mode switch
        {
            CityOverlayMode.Power => "Điện",
            CityOverlayMode.Services => "Dịch vụ",
            CityOverlayMode.Education => "Giáo dục",
            CityOverlayMode.Age => UiText.AgeOverlay,
            CityOverlayMode.Environment => "Môi trường",
            CityOverlayMode.Happiness => UiText.Happiness,
            CityOverlayMode.LandValue => UiText.LandValue,
            CityOverlayMode.Garbage => UiText.Garbage,
            CityOverlayMode.Water => UiText.WaterSupply,
            CityOverlayMode.Traffic => UiText.Traffic,
            CityOverlayMode.District => UiText.District,
            CityOverlayMode.FarmSoil => UiText.FarmSoils,
            CityOverlayMode.ResidentialGrowth => UiText.ResidentialGrowthMap,
            CityOverlayMode.PublicTransit => UiText.PublicTransit,
            _ => "Tắt"
        };

        internal static Color32 ResidentialGrowthColor(ResidentialGrowthStatus status) => status switch
        {
            ResidentialGrowthStatus.NeedsRoad => new Color32(243, 77, 72, 255),
            ResidentialGrowthStatus.NoPowerSource => new Color32(162, 106, 246, 255),
            ResidentialGrowthStatus.PowerCapacity => new Color32(242, 130, 213, 255),
            ResidentialGrowthStatus.NeedsWater => new Color32(67, 171, 255, 255),
            ResidentialGrowthStatus.WaitingForDemand => new Color32(249, 193, 62, 255),
            ResidentialGrowthStatus.NeedsLandValue => new Color32(232, 139, 74, 255),
            ResidentialGrowthStatus.Ready => new Color32(207, 220, 227, 255),
            ResidentialGrowthStatus.Building => new Color32(64, 210, 132, 255),
            _ => new Color32(0, 0, 0, 0)
        };

        public void SetView(WorldView view)
        {
            if (_view.SameAnchor(view)) return;
            _view = view;
            _dirty = true;
        }

        public void Update()
        {
            if (Mode == CityOverlayMode.District)
            {
                DistrictLayer.Update();
                return;
            }
            if (Mode is CityOverlayMode.None or CityOverlayMode.Happiness or CityOverlayMode.Traffic or CityOverlayMode.PublicTransit) return;
            // Pollution only moves when something is built or removed (CellChanged), not every tick.
            if (Mode is not (CityOverlayMode.PollutedWater or CityOverlayMode.FarmSoil) && _lastTick != _city.TickCount)
            {
                _lastTick = _city.TickCount;
                _dirty = true;
            }
            if (!_dirty) return;
            Rebuild();
        }

        private void Rebuild()
        {
            _dirty = false;
            _builder.Clear();
            _polluters.Clear();
            if (Mode == CityOverlayMode.ResidentialGrowth)
            {
                RebuildResidentialGrowth();
                _builder.ApplyTo(_mesh);
                return;
            }

            int scanMinX = Mathf.Max(0, _view.MinX - 18);
            int scanMaxX = Mathf.Min(CitySimulation.GridSize - 1, _view.MaxX + 18);
            int scanMinZ = Mathf.Max(0, _view.MinZ - 18);
            int scanMaxZ = Mathf.Min(CitySimulation.GridSize - 1, _view.MaxZ + 18);

            if (Mode == CityOverlayMode.Environment)
            {
                foreach (int idx in _city.OccupiedIndices)
                {
                    int x = idx / CitySimulation.GridSize;
                    int z = idx % CitySimulation.GridSize;
                    if (x < scanMinX || x > scanMaxX || z < scanMinZ || z > scanMaxZ) continue;
                    CityCell cell = _city.GetCell(x, z);
                    if (CitySimulation.EmitsIndustrialPollution(cell))
                        _polluters.Add(new Vector2Int(x, z));
                }
            }

            float half = _cellSize * 0.45f;
            for (int x = _view.MinX; x <= _view.MaxX; x++)
            {
                for (int z = _view.MinZ; z <= _view.MaxZ; z++)
                {
                    CityCell cell = _city.GetCell(x, z);
                    Color32 color;
                    float size = half;
                    if (!WorldTerrain.IsLand(x, z))
                    {
                        if (Mode != CityOverlayMode.PollutedWater || !_city.IsPollutedWater(x, z)) continue;
                        color = new Color32(92, 98, 58, 255); // Murky brown-green, whole cell so tiles join.
                        if (WorldTerrain.IsFreshWater(x, z))
                        {
                            // The pollution material depth-tests against banks and bridges. Match the
                            // exact water triangles with a small depth offset on all tiers.
                            _builder.SetFrame(new Vector3((x + 0.5f) * _cellSize, 0f, (z + 0.5f) * _cellSize), 0);
                            FreshWaterMesh.AddSurface(_builder, x, z, _cellSize, color);
                            continue;
                        }
                        if (cell.IsBridge) continue;
                        size = _cellSize * 0.5f;
                    }
                    else if (Mode == CityOverlayMode.PollutedWater || cell.Type == CellType.Road ||
                        !TryPickOverlayColor(x, z, cell, out color)) continue;

                    Vector3 center = new Vector3((x + 0.5f) * _cellSize, WorldTerrain.SurfaceY(x, z), (z + 0.5f) * _cellSize);
                    float y = cell.Type == CellType.FarmField ? .22f : OverlayY;
                    _builder.SetFrame(center, 0);
                    TerrainPatch surface = WorldTerrain.GetSurface(x, z);
                    bool onFoundation = surface.IsSlope && cell.Type is not (CellType.Empty or CellType.Road or CellType.FarmField);
                    _builder.AddQuad(Point(-size, -size), Point(-size, size), Point(size, size), Point(size, -size), Vector3.up, color);

                    Vector3 Point(float localX, float localZ) => new Vector3(localX,
                        y + (onFoundation ? surface.MaxY :
                            surface.Sample(localX / _cellSize + 0.5f, localZ / _cellSize + 0.5f)) - center.y, localZ);
                }
            }

            _builder.ApplyTo(_mesh);
        }

        private void RebuildResidentialGrowth()
        {
            _residentialTiles.Clear();
            float half = _cellSize * .48f;
            _builder.SetFrame(Vector3.zero, 0);
            for (int x = _view.MinX; x <= _view.MaxX; x++)
            for (int z = _view.MinZ; z <= _view.MaxZ; z++)
            {
                CityCell cell = _city.GetCell(x, z);
                if (cell.Type != CellType.Residential && !cell.IsBuildingPart) continue;
                int anchor = _city.BuildingAnchorIndex(x, z);
                if (!_residentialTiles.TryGetValue(anchor, out var tile))
                {
                    int ax = anchor / CitySimulation.GridSize, az = anchor % CitySimulation.GridSize;
                    var status = _city.GetResidentialGrowthStatus(ax, az);
                    tile = (ResidentialGrowthColor(status), status == ResidentialGrowthStatus.None ? 0f :
                        _city.GetBuildingLot(ax, az).SurfaceTop() + CityChunkRenderer.BuildingBase + .11f);
                    _residentialTiles.Add(anchor, tile);
                }
                if (tile.Color.a == 0) continue;

                float cx = (x + .5f) * _cellSize, cz = (z + .5f) * _cellSize;
                _builder.AddFlatQuad(cx - half, cz - half, cx + half, cz + half, tile.Height, tile.Color);
            }
        }

        private bool TryPickOverlayColor(int x, int z, CityCell cell, out Color32 color)
        {
            color = default;
            switch (Mode)
            {
                case CityOverlayMode.FarmSoil:
                    color = _city.GetFarmSoil(x, z) switch
                    {
                        FarmSoil.Alluvial => new Color32(42, 184, 126, 255),
                        FarmSoil.Loam => new Color32(229, 185, 66, 255),
                        _ => new Color32(158, 96, 64, 255)
                    };
                    return true;
                case CityOverlayMode.Water:
                    if (cell.IsBuildingPart)
                    {
                        int anchor = _city.BuildingAnchorIndex(x, z);
                        CityCell owner = _city.GetCell(anchor / CitySimulation.GridSize, anchor % CitySimulation.GridSize);
                        if (owner.Model is BuildingModel.LargeWaterPump or BuildingModel.WastewaterWorks) cell = owner;
                    }
                    if (cell.Model is BuildingModel.WaterPump or BuildingModel.LargeWaterPump)
                    {
                        color = _city.PumpOnPollutedWater(x, z) ? new Color32(214, 150, 52, 255) : new Color32(52, 150, 245, 255);
                        return true;
                    }
                    if (cell.Model is BuildingModel.SewagePlant or BuildingModel.WastewaterWorks)
                    {
                        color = new Color32(150, 100, 220, 255);
                        return true;
                    }
                    if (cell.Type != CellType.Residential && cell.Type != CellType.Commercial && cell.Type != CellType.Industrial)
                        return false;
                    color = !_city.HasWater(x, z) ? new Color32(236, 56, 86, 255) :
                        _city.HasDirtyWater(x, z) ? new Color32(240, 196, 52, 255) : new Color32(58, 206, 108, 255);
                    return true;

                case CityOverlayMode.Power:
                    if (cell.Type == CellType.PowerPlant)
                    {
                        color = new Color32(52, 214, 245, 0);
                        return true;
                    }
                    ZoneStatus status = _city.GetZoneStatus(x, z);
                    if (status == ZoneStatus.NotZoned) return false;
                    color = status switch
                    {
                        ZoneStatus.Developed or ZoneStatus.WaitingForDevelopment or ZoneStatus.UnderConstruction or ZoneStatus.NeedsWater => new Color32(58, 206, 108, 255),
                        ZoneStatus.NeedsPower or ZoneStatus.DevelopedWithoutPower => new Color32(236, 56, 86, 0),
                        _ => new Color32(240, 146, 44, 255)
                    };
                    return true;

                case CityOverlayMode.Services:
                    if (ServiceCatalog.Get(cell.Model).Coverage is ServiceCoverage.Health or ServiceCoverage.Police or ServiceCoverage.Fire)
                    {
                        color = new Color32(58, 174, 252, 0);
                        return true;
                    }
                    if (cell.Type == CellType.Empty && !_city.Roads.HasRoadAccess(x, z)) return false;
                    // Same coverage the simulation uses: real radii, and only from stations with road and power.
                    ServiceCoverage reach = _city.GetCoverage(x, z) & (ServiceCoverage.Health | ServiceCoverage.Police | ServiceCoverage.Fire);
                    int cov = ServiceCatalog.Count(reach);
                    if (cov >= 2) color = new Color32(52, 198, 122, 255);
                    else if (cov == 1) color = new Color32(158, 208, 86, 255);
                    else if (cell.Height > 0f) color = new Color32(232, 82, 58, 255);
                    else return false;
                    return true;

                case CityOverlayMode.Education:
                    if (cell.Type == CellType.School)
                    {
                        color = new Color32(66, 176, 248, 0);
                        return true;
                    }
                    if (cell.Type != CellType.Residential) return false;
                    color = _city.EducationAt(x, z) switch
                    {
                        1 => UiTheme.EducationSecondary,
                        2 => UiTheme.EducationUniversity,
                        _ => UiTheme.EducationNone
                    };
                    return true;

                case CityOverlayMode.Age:
                    if (cell.Type == CellType.School)
                    {
                        color = new Color32(79, 195, 247, 0);
                        return true;
                    }
                    if (cell.Model is BuildingModel.Clinic or BuildingModel.Hospital or BuildingModel.ProvincialHospital)
                    {
                        color = new Color32(245, 196, 82, 0);
                        return true;
                    }
                    if (cell.Type != CellType.Residential || cell.Level <= 0) return false;
                    AgeGroups ages = _city.HomeAges(x, z);
                    int ageTotal = ages.Children + ages.Workers + ages.Seniors;
                    if (ageTotal <= 0) return false;
                    if (ages.Children * 100 >= ageTotal * 26) color = UiTheme.Sky;
                    else if (ages.Seniors * 100 >= ageTotal * 19) color = UiTheme.Gold;
                    else color = UiTheme.Positive;
                    return true;

                case CityOverlayMode.Garbage:
                    color = !_city.ProducesGarbage(x, z) ? new Color32(125, 134, 145, 255) :
                        _city.HasGarbageService(x, z) ? new Color32(66, 204, 112, 255) : new Color32(232, 73, 68, 255);
                    return true;

                case CityOverlayMode.LandValue:
                    float value = _city.GetLandValue(x, z) / 100f;
                    var poor = new Color32(227, 69, 62, 255);
                    var fair = new Color32(237, 190, 66, 255);
                    var rich = new Color32(65, 209, 118, 255);
                    color = value < 0.5f ? Color32.Lerp(poor, fair, value * 2f) :
                        Color32.Lerp(fair, rich, (value - 0.5f) * 2f);
                    return true;

                case CityOverlayMode.Environment:
                    if (CitySimulation.EmitsIndustrialPollution(cell))
                    {
                        color = new Color32(182, 94, 42, 255);
                        return true;
                    }
                    int dirty = CountWithin(_polluters, x, z, 8);
                    if (dirty > 0)
                    {
                        color = dirty >= 3 ? new Color32(216, 114, 48, 255) : new Color32(226, 186, 68, 255);
                        return true;
                    }
                    if (cell.Height > 0f || _city.Roads.HasRoadAccess(x, z))
                    {
                        color = new Color32(76, 194, 114, 255);
                        return true;
                    }
                    return false;
            }
            return false;
        }

        private static int CountWithin(List<Vector2Int> sites, int x, int z, int radius)
        {
            int rSq = radius * radius;
            int hits = 0;
            for (int i = 0; i < sites.Count; i++)
            {
                int dx = sites[i].x - x;
                int dz = sites[i].y - z;
                if (dx * dx + dz * dz <= rSq) hits++;
            }
            return hits;
        }

        public void Dispose()
        {
            _city.CellChanged -= OnCellChanged;
            DistrictLayer?.Dispose();
            _zoneBuild?.Dispose();
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_go != null) UnityEngine.Object.Destroy(_go);
        }
    }
}
