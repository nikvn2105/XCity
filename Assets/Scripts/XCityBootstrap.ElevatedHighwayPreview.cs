#if XCITY_CAPTURE_PREVIEW
using System;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Vector3 BuildElevatedHighwayPreview(bool water, out int id)
        {
            bool sandbox = _city.Sandbox;
            _city.Sandbox = true;
            try
            {
                if (water)
                {
                    // Same Classic-map crossing checked by ElevatedHighwayTests.
                    var segment = new RoadSegment(342.5f, 48.5f, 368.5f, 48.5f, 394.5f, 48.5f, RoadType.Highway);
                    if (_city.TryBuildElevatedHighway(segment, 2, out id))
                        return HighwayPreviewTarget(id, .48f);
                }
                else
                {
                    for (int x = 152; x < GridSize - 33; x++)
                    for (int z = 174; z < GridSize - 33; z++)
                    {
                        bool clear = true;
                        float height = WorldTerrain.SurfaceY(x, z);
                        for (int i = 0; i < 33 && clear; i++)
                        for (int j = 0; j < 33 && clear; j++)
                            clear = _city.GetCell(x + i, z + j).Type == CellType.Empty &&
                                WorldTerrain.IsLand(x + i, z + j) && !WorldTerrain.IsSlope(x + i, z + j) &&
                                WorldTerrain.SurfaceY(x + i, z + j) == height;
                        if (!clear) continue;

                        var curve = new RoadSegment(x + 3.5f, z + 5.5f, x + 29.5f, z + 5.5f, x + 29.5f, z + 29.5f, RoadType.Highway);
                        var road = new (int X, int Z)[15];
                        var track = new (int X, int Z)[15];
                        for (int i = 0; i < road.Length; i++)
                        {
                            road[i] = (x + 13, z + 1 + i);
                            track[i] = (x + 21, z + 4 + i);
                        }
                        if (!_city.TryBuildRoad(road, RoadType.Street) || !_city.TryBuildRail(track) ||
                            !_city.TryBuildElevatedHighway(curve, 3, out id))
                            throw new InvalidOperationException("Cannot build the elevated preview over the road and rail.");
                        return HighwayPreviewTarget(id, .49f);
                    }
                }
            }
            finally { _city.Sandbox = sandbox; }
            throw new InvalidOperationException("Cannot place the elevated-highway preview.");
        }

        private Vector3 HighwayPreviewTarget(int id, float parameter)
        {
            var deck = _city.ElevatedHighways[id];
            var p = deck.Geometry.Offset(parameter, 0f, out _);
            int offset = CitySimulation.LegacyOffset;
            return new Vector3((p.X - offset) * CellSize, deck.Height(parameter) * .55f, (p.Z - offset) * CellSize);
        }
    }
}
#endif
