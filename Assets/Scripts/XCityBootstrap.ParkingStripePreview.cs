#if XCITY_CAPTURE_PREVIEW
using System.Collections;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureParkingStripeEvidence()
        {
            Application.runInBackground = true;
            Application.logMessageReceived += StopOnParkingStripeException;
            var terrain = new ContinuousHeightmap(257, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 100000, districts: districts);
            var city = new RestoredCityV2(new CityEconomyV2(buildings, districts), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);
            AddRoad(new Vec3(218, 0, 110), new Vec3(218, 0, 390), 4);
            AddRoad(new Vec3(294, 0, 110), new Vec3(294, 0, 390), 6);

            var joint = new Vec3(640, 0, 650);
            var node = roads.AddNode(joint);
            var south = new Vec3(640, 0, 550);
            var northeast = new Vec3(735, 0, 713);
            roads.AddEdge(roads.AddNode(south), node, CubicBezier3D.Line(south, joint), RoadKind.Street, laneFlags: 4);
            roads.AddEdge(node, roads.AddNode(northeast), CubicBezier3D.Line(joint, northeast), RoadKind.Street,
                laneFlags: 4, editFlags: RoadEditFlags.NoCurbParking);
            Expect(JunctionSolver.Solve(roads, node).Kind == JunctionKind.Bend, "The parking fixture needs a smooth bend.");

            Expect(TryEnterV2(city, 0, "Parking marking evidence", false), "The parking marking evidence scene did not open.");
            _simSpeed = 0f;
            _camPitch = 65f;
            _camYaw = 0f;
            _dayNight.SetMode(LightingMode.Day);

            yield return CaptureAt(new Vector3(256, 0, 248), 113f, "four-vs-six");
            yield return CaptureAt(new Vector3(645, 0, 647), 105f, "bend-and-no-parking");

            Application.logMessageReceived -= StopOnParkingStripeException;
            Debug.Log("XCITY_PARKING_STRIPE_EVIDENCE pass");
            Application.Quit();

            void AddRoad(Vec3 first, Vec3 last, byte lanes) =>
                roads.AddEdge(roads.AddNode(first), roads.AddNode(last), CubicBezier3D.Line(first, last), RoadKind.Street,
                    laneFlags: lanes);

            IEnumerator CaptureAt(Vector3 target, float distance, string label)
            {
                _camTarget = target;
                _camDistance = distance;
                UpdateCameraTransform();
                DrawWorldV2();
                for (int frame = 0; frame < 10; frame++) yield return null;
                yield return new WaitForSecondsRealtime(.45f);
                yield return new WaitForEndOfFrame();
                WriteUiKitPreviewFrame(label + ".png");
            }
        }

        private static void StopOnParkingStripeException(string message, string stackTrace, LogType type)
        {
            if (type == LogType.Exception) Application.Quit(1);
        }
    }
}
#endif
