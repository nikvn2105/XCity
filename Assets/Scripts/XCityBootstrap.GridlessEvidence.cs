#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureGridlessCity()
        {
            Application.runInBackground = true;
            var asset = Resources.Load<TextAsset>("XCityDemoCity");
            var snapshot = JsonUtility.FromJson<CitySnapshotV2>(asset.text);
            if (CitySnapshotV2.Restore(snapshot, out var city) != SnapshotLoadResult.Success || city.Economy.Population < 10000)
                throw new InvalidOperationException("Unity JsonUtility could not restore the V2 demo.");
            var canonical = JsonUtility.ToJson(CitySnapshotV2.Capture(city));
            if (CitySnapshotV2.Restore(JsonUtility.FromJson<CitySnapshotV2>(canonical), out var clone) != SnapshotLoadResult.Success ||
                canonical != JsonUtility.ToJson(CitySnapshotV2.Capture(clone)))
                throw new InvalidOperationException("Unity snapshot round trip changed the city.");
            TryEnterV2(city, 0, "V2 preview", false);
            _simSpeed = 0;
            _camTarget = new Vector3(515, 0, 550);
            _camDistance = 115;
            UpdateCameraTransform();
            yield return CaptureSize(1280, 590, "v2-phone");
            yield return CaptureSize(1120, 840, "v2-tablet");

            var start = new Vec3(810, 0, 1290);
            var end = new Vec3(965, 0, 1310);
            _activeTool = BuildTool.Road;
            _gestureToolV2 = _activeTool;
            _activeRoadType = RoadType.Street;
            _startV2 = start;
            _endV2 = end;
            _bendV2 = .13f;
            RequoteRoadV2();
            if (_roadPlanV2?.IsValid != true) throw new InvalidOperationException($"V2 road quote failed: {_roadPlanV2?.Failure}");
            ShowRoadReviewV2();
            _camTarget = new Vector3(890, 0, 1320);
            _camDistance = 80;
            UpdateCameraTransform();
            yield return CaptureSize(1120, 840, "v2-road-review");
            int before = city.Roads.EdgeCount;
            ConfirmRoadV2();
            if (city.Roads.EdgeCount <= before) throw new InvalidOperationException("V2 build review did not commit.");
            var point = new Vec2(970, 1320);
            var previous = city.Terrain.SampleHeight(point.X, point.Z);
            _worldV2.Terraform(point, 14, BuildTool.RaiseTerrain, 0);
            if (city.Terrain.SampleHeight(point.X, point.Z) <= previous || !_worldV2.UndoTerrain() ||
                city.Terrain.SampleHeight(point.X, point.Z) != previous)
                throw new InvalidOperationException("V2 continuous terrain undo changed the field.");
            Debug.Log("XCITY_GRIDLESS_SAVE_EVIDENCE pass");
            Application.Quit();

            IEnumerator CaptureSize(int width, int height, string name)
            {
                Screen.SetResolution(width, height, FullScreenMode.Windowed);
                for (int i = 0; i < 20; i++) yield return null;
                yield return new WaitForEndOfFrame();
                var image = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(_previewOutput, name + ".png"), image.EncodeToPNG());
                Destroy(image);
            }
        }
    }
}
#endif
