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
            // The software renderer can stall when this scene is recaptured after a camera change.
            bool oblique = HasTerrainArg("-oblique");
            _camTarget = new Vector3((diamond.Saved.x + .5f) * CellSize, diamond.Height,
                (diamond.Saved.z + .5f) * CellSize);
            _camPitch = oblique ? 28f : 76f;
            _camYaw = 32f;
            _camDistance = oblique ? 80f : 120f;
            UpdateCameraTransform();
            RefreshSceneDetail(int.MaxValue);
            _cityRenderer.RebuildDirtyChunks(int.MaxValue);
            yield return null;
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame($"diamond-{_camPitch:0}.png");
            Debug.Log($"XCITY_DIAMOND_DONE elevated={elevated} seed=611068 entries=4");
            Application.Quit();
        }
    }
}
#endif
