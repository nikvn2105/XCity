#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureDiamondRoadEvidence()
        {
            _simSpeed = 0f;
            _graphicsLevel = 3;
            ApplyDisplaySettings();
            bool elevated = HasTerrainArg("-elevated");
            DiamondInterchange diamond;
            try
            {
                var site = PrepareReviewSite(60, 18);
                int x = site.x + 30, z = site.y + 9;
                var segment = RoadSegment.FromBend(x - 27, z, x + 27, z, RoadType.Highway, 0f);
                CheckReview(elevated ? _city.TryBuildElevatedHighway(segment, 1, out _) : _city.TryBuildSegment(segment, out _), "highway failed");
                CheckReview(_city.TryBuildDiamond(x, z), "diamond failed");
                diamond = _city.DiamondAt(x, z);
                foreach (int side in new[] { -1, 1 })
                {
                    var path = new (int, int)[4];
                    for (int i = 0; i < path.Length; i++) path[i] = (x, z + side * (6 + i));
                    CheckReview(_city.TryBuildRoad(path, RoadType.Street), "approach failed");
                }
                _vehicles.PreviewDiamondTraffic(diamond);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }
            foreach (float pitch in new[] { 79f, 24f })
            for (int i = 0; i < diamond.Ramps.Length; i++)
            {
                var ramp = diamond.Ramps[i];
                for (int end = 0; end < 2; end++)
                {
                    var p = ramp.Sample(end * ramp.Length, out var tangent, out float y, out _);
                    _camTarget = new Vector3(p.X * CellSize, y, p.Z * CellSize);
                    _camPitch = pitch;
                    _camYaw = 33f + 180f * (i / 2);
                    _camDistance = pitch > 70f ? 50f : 27f;
                    UpdateCameraTransform();
                    RefreshSceneDetail(int.MaxValue);
                    _cityRenderer.RebuildDirtyChunks(int.MaxValue);
                    yield return new WaitForEndOfFrame();
                    WriteUiKitPreviewFrame($"ramp-{i}-{end}-{pitch:0}.png");
                }
            }
            Debug.Log($"XCITY_DIAMOND_DONE elevated={elevated} seed=611068 entries=4");
            Application.Quit();
        }
    }
}
#endif
