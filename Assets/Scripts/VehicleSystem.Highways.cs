using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal sealed partial class VehicleSystem
    {
        internal void PreviewHighwayTraffic(int highwayId)
        {
            HighwayGeometry highway = _city.Highways[highwayId];
            int added = 0;
            for (int side = -1; side <= 1; side += 2)
            for (int lane = 0; lane < 2; lane++)
            {
                float parameter = side > 0 ? .31f + lane * .16f : .68f - lane * .17f;
                float best = float.PositiveInfinity;
                int start = -1, end = -1;
                int inDir = -1;
                foreach (var entry in highway.Lanes)
                {
                    var cell = entry.Value;
                    if (cell.Side != side) continue;
                    if (cell.Exit == RoadConnections.None) end = entry.Key;
                    if (cell.Entry == RoadConnections.None || cell.Exit == RoadConnections.None) continue;
                    float gap = Mathf.Abs((cell.Start + cell.End) * .5f - parameter);
                    if (gap >= best) continue;
                    start = entry.Key;
                    best = gap;
                    for (int heading = 0; heading < 4; heading++)
                        if ((int)cell.Entry == 1 << (heading ^ 1)) inDir = heading;
                }
                if (start < 0 || end < 0) continue;
                const int grid = CitySimulation.GridSize;
                var route = new List<int>();
                if (!_city.Roads.TryFindPath(start / grid, start % grid, end / grid, end % grid, route) || route.Count == 0)
                    continue;
                var template = VehicleMeshFactory.PickOrdinary(_rng, VehicleCategory.Residential);
                var vehicle = new Vehicle
                {
                    Cell = new Vector2Int(start / grid, start % grid), InDir = inDir, OutDir = route[0],
                    Template = template, Id = ++_nextVehicleId, Phase = lane * 4f,
                    Route = route, Speed = template.Speed, CurrentSpeed = template.Speed, T = .5f
                };
                if (!TryHighwayMotion(vehicle, out _, out _, out _)) continue;
                _vehicles.Add(vehicle);
                added++;
            }

            if (added != 4)
                throw new System.InvalidOperationException($"The highway preview only found {added} of 4 main-lane routes.");
            _topologyDirty = true;
            Update(0f);
            Debug.Log($"XCITY_HIGHWAY_PREVIEW mainLaneVehicles={added} cells={highway.Tiles.Count}");
        }
    }
}
