using System;
using System.Collections.Generic;

namespace XCity.V2
{
    /// <summary>Summary of road freight, farm deliveries and emergency trips shown on the logistics page.</summary>
    public readonly struct LogisticsReportV2
    {
        public readonly int FarmTrucks, FarmDeliveries, FarmUnits, FreightJobs, ExportedUnits, EmergencyResponses;

        public LogisticsReportV2(int farmTrucks, int farmDeliveries, int farmUnits, int freightJobs, int exportedUnits, int emergencyResponses)
        {
            FarmTrucks = farmTrucks;
            FarmDeliveries = farmDeliveries;
            FarmUnits = farmUnits;
            FreightJobs = freightJobs;
            ExportedUnits = exportedUnits;
            EmergencyResponses = emergencyResponses;
        }

        public static LogisticsReportV2 Capture(FarmLogisticsV2 farm, FreightLogisticsV2 freight, EmergencyDispatchV2 emergency) =>
            new LogisticsReportV2(farm?.PendingCount ?? 0, farm?.DeliveredShipments ?? 0, farm?.DeliveredUnits ?? 0,
                freight?.Active.Count ?? 0, freight?.ExportedUnits ?? 0, emergency?.ActiveResponses ?? 0);
    }

    public enum RegionalMapPixel : byte { Water, Land, Road, ElevatedRoad, Building, MapGate, River }

    /// <summary>Unity-free raster of the regional map: terrain, roads, buildings and map gates.</summary>
    public static class RegionalMapV2
    {
        public static void Rasterize(ContinuousHeightmap terrain, RoadNetworkV2 roads, BuildingManagerV2 buildings,
            int resolution, RegionalMapPixel[] pixels, List<EntityId> scratch)
        {
            if (terrain == null || pixels == null || scratch == null || resolution <= 0 || pixels.Length < resolution * resolution)
                throw new ArgumentException("Invalid regional map target.");
            float size = terrain.WorldSize, cell = size / resolution;
            for (int py = 0; py < resolution; py++)
                for (int px = 0; px < resolution; px++)
                {
                    float x = (px + .5f) * cell, z = (py + .5f) * cell;
                    var kind = RegionalMapPixel.Land;
                    if (!terrain.IsLand(x, z))
                    {
                        int vx = Math.Min(terrain.VertexResolution - 1, (int)(x / terrain.VertexSpacing + .5f));
                        int vz = Math.Min(terrain.VertexResolution - 1, (int)(z / terrain.VertexSpacing + .5f));
                        kind = terrain.VertexWaterKind(vx * terrain.VertexResolution + vz) == WaterKind.River
                            ? RegionalMapPixel.River : RegionalMapPixel.Water;
                    }
                    pixels[py * resolution + px] = kind;
                }
            if (roads != null)
            {
                roads.CopyEdgeIds(scratch);
                foreach (var id in scratch)
                {
                    if (!roads.TryGetEdge(id, out var edge)) continue;
                    var kind = edge.Elevation == RoadElevationMode.Ground || edge.Elevation == RoadElevationMode.Tunnel
                        ? RegionalMapPixel.Road : RegionalMapPixel.ElevatedRoad;
                    int steps = Math.Max(1, (int)Math.Ceiling(edge.Length / Math.Max(1f, cell * .5f)));
                    for (int i = 0; i <= steps; i++)
                    {
                        edge.Curve.SampleAtDistance(edge.Length * i / steps, out var p, out _);
                        Paint(p.X, p.Z, kind, false);
                    }
                }
                roads.CopyNodeIds(scratch);
                foreach (var id in scratch)
                    if (roads.TryGetNode(id, out var node) && node.IsMapGate)
                        for (int dz = -1; dz <= 1; dz++)
                            for (int dx = -1; dx <= 1; dx++)
                                Paint(node.Position.X + dx * cell, node.Position.Z + dz * cell, RegionalMapPixel.MapGate, true);
            }
            if (buildings != null)
            {
                buildings.CopyIds(scratch);
                foreach (var id in scratch)
                    if (buildings.TryGet(id, out var b))
                        Paint(b.Footprint.Center.X, b.Footprint.Center.Z, RegionalMapPixel.Building, false);
            }

            void Paint(float x, float z, RegionalMapPixel kind, bool force)
            {
                if (x < 0 || z < 0 || x > size || z > size) return;
                int px = Math.Min(resolution - 1, (int)(x / cell));
                int py = Math.Min(resolution - 1, (int)(z / cell));
                ref var pixel = ref pixels[py * resolution + px];
                if (force || pixel != RegionalMapPixel.MapGate) pixel = kind;
            }
        }
    }
}
