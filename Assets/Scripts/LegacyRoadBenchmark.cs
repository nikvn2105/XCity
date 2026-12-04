#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    // The matched evidence capture still needs a baseline until the V1 capture is retired.
    internal static class LegacyRoadBenchmark
    {
        internal static CityChunkRenderer Create(MapSpec spec, Material surface, Material water, Transform root)
        {
            WorldTerrain.Use(spec);
            var city = new CitySimulation();
            var start = WorldTerrain.Start;
            var path = new List<(int, int)>();
            for (int x = start.X - 4; x <= start.X + 4; x++) path.Add((x, start.Z));
            if (!city.TryBuildRoad(path, RoadType.Street)) throw new InvalidOperationException("Baseline street rejected");
            return new CityChunkRenderer(city, 4, surface, water, root);
        }
    }
}
#endif
