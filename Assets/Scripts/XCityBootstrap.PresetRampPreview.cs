using System;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Vector3 BuildPresetRampPreview(bool elevated, out HighwayRamp ramp)
        {
            bool sandbox = _city.Sandbox;
            _city.Sandbox = true;
            const int width = 107, depth = 12;
            try
            {
                for (int x = 128; x < GridSize - width - 2; x += 2)
                for (int z = elevated ? 286 : 239; z < GridSize - depth - 2; z += 2)
                {
                    bool clear = true;
                    float height = WorldTerrain.SurfaceY(x, z);
                    for (int dx = 0; dx < width && clear; dx++)
                    for (int dz = 0; dz < depth && clear; dz++)
                    {
                        int xx = x + dx, zz = z + dz;
                        clear = WorldTerrain.IsLand(xx, zz) && !WorldTerrain.IsSlope(xx, zz) &&
                            WorldTerrain.SurfaceY(xx, zz) == height && _city.GetCell(xx, zz).Type == CellType.Empty &&
                            _city.ElevatedHighwayAt(xx, zz) == 0 && _city.DiamondAt(xx, zz) == null &&
                            _city.PresetRampAt(xx, zz) == null;
                    }
                    if (!clear) continue;

                    int center = z + 9;
                    var highway = new RoadSegment(x + 1.5f, center + .5f, x + 43.5f, center + .5f,
                        x + 85.5f, center + .5f, RoadType.Highway);
                    var street = new (int, int)[104];
                    for (int i = 0; i < street.Length; i++) street[i] = (x + 1 + i, z + 2);
                    bool placed = elevated ? _city.TryBuildElevatedHighway(highway, 2, out _) :
                        _city.TryBuildSegment(highway, out _);
                    if (!placed || !_city.TryBuildRoad(street, RoadType.OneWay) ||
                        !_city.TryBuildPresetRamp(x + 43, center - 1, elevated, entrance: !elevated))
                        throw new InvalidOperationException("Could not build the preset highway ramp preview.");
                    ramp = _city.PresetRampAt(x + 43, center - 1);
                    var point = ramp.SampleOutward(ramp.Length * .55f, out _, out float y, out _);
                    float offset = CitySimulation.LegacyOffset;
                    return new Vector3((point.X - offset) * CellSize, y, (point.Z - offset) * CellSize);
                }
            }
            finally { _city.Sandbox = sandbox; }
            throw new InvalidOperationException("No clear corridor for highway ramp preview.");
        }
    }
}
