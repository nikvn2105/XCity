#if XCITY_CAPTURE_PREVIEW
using System;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Vector3? _previewPassengerStock, _previewFreightStock;

        private Vector3 StageRailStockPreview(bool freight, bool detail)
        {
            ref Vector3? firstTrack = ref (freight ? ref _previewFreightStock : ref _previewPassengerStock);
            if (!firstTrack.HasValue)
            {
                _trains.VerifyRailStockMeshes();
                firstTrack = BuildRailStockSiding(freight);
                _trains.CreateRailStockPreview(firstTrack.Value, freight);
            }
            Vector3 target = firstTrack.Value;
            target.x += (detail ? 2f : 1f) * CellSize;
            target.z += detail ? .24f : -2.7f;
            target.y += detail ? .45f : .20f;
            float legacy = CitySimulation.LegacyOffset * CellSize;
            return target - new Vector3(legacy, 0f, legacy);
        }

        private Vector3 BuildRailStockSiding(bool freight)
        {
            for (int x = freight ? 245 : 224; x < GridSize - 5; x++)
            for (int z = 205; z < GridSize - 9; z++)
            {
                bool clear = true;
                float height = WorldTerrain.SurfaceY(x, z);
                for (int dx = 0; dx < 5 && clear; dx++)
                for (int dz = 0; dz < 9 && clear; dz++)
                {
                    int tx = x + dx, tz = z + dz;
                    clear = WorldTerrain.IsLand(tx, tz) && !WorldTerrain.IsSlope(tx, tz) &&
                        Mathf.Abs(WorldTerrain.SurfaceY(tx, tz) - height) < .02f &&
                        _city.GetCell(tx, tz).Type == CellType.Empty &&
                        _city.ElevatedHighwayAt(tx, tz) == 0 && _city.PresetRampAt(tx, tz) == null &&
                        _city.DiamondAt(tx, tz) == null;
                }
                if (!clear) continue;

                var row = new (int X, int Z)[8];
                for (int track = 0; track < 3; track++)
                {
                    for (int tile = 0; tile < row.Length; tile++) row[tile] = (x + track + 1, z + tile);
                    if (!_city.TryBuildRail(row)) throw new InvalidOperationException("Could not place the preview track.");
                }

                return new Vector3((x + 1.5f) * CellSize, height, (z + 5.5f) * CellSize);
            }
            throw new InvalidOperationException("No buildable site for the rail stock preview.");
        }
    }
}
#endif
