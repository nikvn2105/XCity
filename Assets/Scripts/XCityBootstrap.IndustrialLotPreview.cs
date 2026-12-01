#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Vector3 _industrialLotDetailTarget;

        private Vector3 StageIndustrialLotPreview(int size)
        {
            const CellType type = CellType.Industrial;
            int legacyCount = BuildingStyleCatalog.LegacyZoneLotStyleCount;
            int modelCount = BuildingStyleCatalog.ZoneLotStyleCount(type, size) - legacyCount;
            int streetLength = modelCount * (size + 1) + 1;
            var footprint = new BuildingFootprint(size, size);
            Density density = size == 2 ? Density.Low : size == 3 ? Density.Medium : Density.High;
            bool sandbox = _city.Sandbox;
            _city.Sandbox = true;
            try
            {
                for (int x = 64 + (size - 2) * 63; x < GridSize - streetLength; x++)
                for (int z = 64; z < GridSize - 2; z++)
                {
                    bool clear = true;
                    float height = WorldTerrain.SurfaceY(x, z);
                    for (int dx = 0; dx < streetLength && clear; dx++)
                    for (int dz = -size; dz <= 0 && clear; dz++)
                    {
                        int tx = x + dx, tz = z + dz;
                        clear = _city.GetCell(tx, tz).Type == CellType.Empty &&
                            WorldTerrain.IsLand(tx, tz) && !WorldTerrain.IsSlope(tx, tz) &&
                            Mathf.Abs(WorldTerrain.SurfaceY(tx, tz) - height) < .04f &&
                            _city.ElevatedHighwayAt(tx, tz) == 0 && _city.PresetRampAt(tx, tz) == null &&
                            _city.DiamondAt(tx, tz) == null;
                    }
                    if (!clear) continue;

                    var street = new List<(int X, int Z)>(streetLength);
                    for (int i = 0; i < streetLength; i++) street.Add((x + i, z));
                    if (!_city.TryBuildRoad(street, RoadType.Street))
                        throw new InvalidOperationException($"Could not build the street for the {size}×{size} lot preview.");
                    float offset = CitySimulation.LegacyOffset;
                    int nearMax = 0, farMax = 0;
                    var builder = new MeshBuilder(buildingSurfaces: true);
                    var mesh = new Mesh();
                    try
                    {
                        for (int i = 0; i < modelCount; i++)
                        {
                            int ax = x + 1 + i * (size + 1);
                            byte style = BuildingStyleCatalog.ZoneLotStyleId(type, size, legacyCount + i + 1);
                            if (!_city.TryBuildLot(ax, z - 1, type, BuildingModel.Default, footprint, style, density))
                                throw new InvalidOperationException($"Could not place industrial model {style} in the preview.");
                            CityCell cell = _city.GetCell(ax, z - 1);
                            nearMax = Math.Max(nearMax, CheckMesh(cell, detail: true));
                            farMax = Math.Max(farMax, CheckMesh(cell, detail: false));
                            if (size == 4 && i == 1)
                                _industrialLotDetailTarget = new Vector3((ax + size * .5f - offset) * CellSize,
                                    height + 2.7f, (z - size * .42f - offset) * CellSize);
                        }
                    }
                    finally { Destroy(mesh); }
                    if (nearMax > 2000 || farMax > 450)
                        throw new InvalidOperationException($"Industrial {size}×{size} mesh budget exceeded, near={nearMax}, far={farMax}.");
                    Debug.Log($"XCITY_INDUSTRIAL_LOTS size={size} models={modelCount} nearMax={nearMax} farMax={farMax}");
                    return new Vector3((x + streetLength * .5f - offset) * CellSize,
                        height + 1.5f, (z - size * .42f - offset) * CellSize);

                    int CheckMesh(CityCell cell, bool detail)
                    {
                        builder.Clear();
                        BuildingMeshFactory.BuildZoneLot(builder, cell, 0, Vector3.zero, CellSize, detail);
                        builder.ApplyTo(mesh);
                        Bounds bounds = mesh.bounds;
                        float halfSpan = size * CellSize * .5f;
                        if (builder.TriangleCount == 0 || bounds.min.x < -halfSpan || bounds.max.x > halfSpan ||
                            bounds.min.z < -halfSpan || bounds.max.z > halfSpan)
                            throw new InvalidOperationException($"Industrial mesh {cell.Style} exceeds its {size}×{size} lot.");
                        return builder.TriangleCount;
                    }
                }
            }
            finally { _city.Sandbox = sandbox; }
            throw new InvalidOperationException($"No flat site for a street of {size}×{size} industrial lots.");
        }
    }
}
#endif
