#if XCITY_CAPTURE_PREVIEW
using System;
using System.IO;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private int _outsidePreviewHome;

        private CitySimulation PrepareOutsidePreview(CitySimulation city)
        {
            city.Sandbox = true;
            var street = new (int X, int Z)[5];
            foreach (var shape in city.Highways.Values)
            foreach (int tile in shape.Tiles.Keys)
            {
                int x = tile / GridSize, z = tile % GridSize;
                if (city.QuoteDiamond(x, z, out var diamond) != DiamondQuote.Ready) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    bool clear = true;
                    for (int i = 0; i < street.Length; i++)
                    {
                        street[i] = diamond.CrossSection(side * (i + 6));
                        clear &= Free(street[i].X, street[i].Z);
                    }
                    var home = (X: street[3].X + diamond.Dx, Z: street[3].Z + diamond.Dz);
                    var market = (X: street[4].X + diamond.Dx, Z: street[4].Z + diamond.Dz);
                    if (!clear || !Free(home.X, home.Z) || !Free(market.X, market.Z)) continue;
                    if (!city.TryBuildDiamond(x, z) || !city.TryBuildRoad(street, RoadType.Street) ||
                        !city.TrySetCell(home.X, home.Z, CellType.Residential) ||
                        !city.TrySetCell(market.X, market.Z, CellType.Commercial))
                        throw new InvalidOperationException("Outside traffic preview could not build the two destinations.");

                    _outsidePreviewHome = CitySimulation.CellIndex(home.X, home.Z);
                    int marketIndex = CitySimulation.CellIndex(market.X, market.Z);
                    var snapshot = city.CreateSnapshot();
                    int marketSlot = Array.IndexOf(snapshot.cellIndices, marketIndex);
                    snapshot.cells[marketSlot].Level = 1;
                    snapshot.cells[marketSlot].Height = 3.4f;
                    if (!CitySimulation.TryRestore(snapshot, out var restored))
                        throw new InvalidOperationException("Outside traffic preview save could not reload.");
                    return restored;
                }
            }
            throw new InvalidOperationException("Outside traffic preview requires an interchange near buildable land.");

            bool Free(int x, int z) => CitySimulation.IsBuildable(x, z) &&
                city.GetCell(x, z).Type == CellType.Empty && city.ElevatedHighwayAt(x, z) == 0;
        }

        private void CaptureOutsidePreview(StarterPreviewCapture capture)
        {
            _city.Tick();
            Vector3 ramp = _vehicles.PreviewMoveInOnRamp(_outsidePreviewHome);
            Capture("outside-moving-van.png", ramp, 31f, 47f, 31f);
            Vector3 arrival = _vehicles.PreviewOutsideImport();
            Capture("outside-delivery.png", arrival, 19f, 40f, 34f);

            void Capture(string file, Vector3 target, float distance, float pitch, float yaw)
            {
                _camTarget = target;
                _camDistance = distance;
                _camPitch = pitch;
                _camYaw = yaw;
                UpdateCameraTransform();
                RefreshSceneDetail(int.MaxValue);
                _buildingRenderer.RebuildDirtyChunks(int.MaxValue);
                _vehicles.RenderOutsidePreview();
                capture.Write(Path.Combine(_previewOutput, file));
            }
        }
    }
}
#endif
