#if XCITY_CAPTURE_PREVIEW
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureJunctionCurbsEvidence()
        {
            Application.runInBackground = true;
            Application.logMessageReceived += StopOnJunctionException;
            var terrain = new ContinuousHeightmap(257, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 100000, districts: districts);
            var city = new RestoredCityV2(new CityEconomyV2(buildings, districts), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);
            var junctions = new List<(string Name, Vec3 Center)>();
            foreach (var (main, branch) in new[] { (2, 4), (4, 6), (2, 6) })
            {
                foreach (var angle in new[] { 60, 90, 120 })
                {
                    var (id, center) = AddCase($"t-{main}-{branch}-{angle}");
                    Arm(id, center, 0, main, 70);
                    Arm(id, center, 180, main, 70, reverse: true);
                    Arm(id, center, angle, branch, 50);
                }
            }
            foreach (bool reverse in new[] { false, true })
            {
                var (id, center) = AddCase(reverse ? "median-reversed" : "median");
                Arm(id, center, 0, 2, 70, !reverse);
                Arm(id, center, 110, 6, 70, reverse);
            }
            var (controlId, controlCenter) = AddCase("four-way-control");
            for (int i = 0; i < 4; i++) Arm(controlId, controlCenter, i * 90, 2, 70, i % 2 != 0);

            Expect(TryEnterV2(city, 0, "Junction curb evidence", false), "The junction evidence scene did not open.");
            _simSpeed = 0f;
            _camPitch = 70f;
            _camYaw = 0f;
            _camDistance = 91f;
            _dayNight.SetMode(LightingMode.Day);
            foreach (var (name, center) in junctions)
            {
                _camTarget = RoadRibbonRenderer.Vector(center);
                UpdateCameraTransform();
                DrawWorldV2();
                // Allow the terrain blocks and the road's detail transition to settle after the camera jump.
                for (int frame = 0; frame < 10; frame++) yield return null;
                yield return new WaitForSecondsRealtime(.45f);
                yield return new WaitForEndOfFrame();
                WriteUiKitPreviewFrame(name + ".png");
            }

            Application.logMessageReceived -= StopOnJunctionException;
            Debug.Log("XCITY_JUNCTION_CURBS_EVIDENCE pass");
            Application.Quit();

            (V2.EntityId Id, Vec3 Center) AddCase(string name)
            {
                int index = junctions.Count;
                var center = new Vec3(160 + 225 * (index % 4), 0, 160 + 225 * (index / 4));
                junctions.Add((name, center));
                return (roads.AddNode(center), center);
            }

            void Arm(V2.EntityId node, Vec3 center, float angle, int lanes, float length, bool reverse = false)
            {
                float radians = angle * Mathf.Deg2Rad;
                var end = center + new Vec3(Mathf.Sin(radians), 0, Mathf.Cos(radians)) * length;
                var edgeEnd = roads.AddNode(end);
                if (reverse)
                    roads.AddEdge(edgeEnd, node, CubicBezier3D.Line(end, center), RoadKind.Street, laneFlags: (byte)lanes);
                else
                    roads.AddEdge(node, edgeEnd, CubicBezier3D.Line(center, end), RoadKind.Street, laneFlags: (byte)lanes);
            }
        }

        private IEnumerator CaptureHighwayNodeEvidence()
        {
            Application.runInBackground = true;
            Application.logMessageReceived += StopOnJunctionException;
            var city = RestoredCityV2.Create(new MapSpec(MapStyle.RiverDelta, 720461, generatorVersion: RealTerrainCatalog.Revision), 80000);
            Expect(TryEnterV2(city, 0, "Highway node evidence", false), "The highway evidence scene did not open.");
            _simSpeed = 0f;
            _weatherPreview = WeatherKind.Sunny;
            _buildInfo.text = $"{UiText.MapStyleName((int)city.Map.Style)} #{city.Map.Seed}";
            _dayNight.SetMode(LightingMode.Day);
            _camPitch = 65f;
            _camYaw = 25f;
            _camDistance = 85f;

            var nodes = new List<V2.EntityId>();
            var edges = new List<V2.EntityId>();
            var anchors = new List<Vec3>();
            city.Roads.CopyNodeIds(nodes);
            foreach (var id in nodes)
            {
                city.Roads.GetConnectedEdges(id, edges);
                if (edges.Count != 4) continue;
                int highways = 0, ramps = 0;
                foreach (var edgeId in edges)
                {
                    if (!city.Roads.TryGetEdge(edgeId, out var edge)) continue;
                    if (edge.Kind == RoadKind.Highway) highways++;
                    if (edge.Kind == RoadKind.HighwayRamp && (edge.EditFlags & RoadEditFlags.ShapedHighwayRamp) != 0) ramps++;
                }
                if (highways == 2 && ramps == 2 && city.Roads.TryGetNode(id, out var node))
                    anchors.Add(node.Position);
            }
            Expect(anchors.Count == 2, "The starter diamond must have two highway anchors.");
            var start = city.Terrain.StartPosition;
            anchors.Sort((a, b) => (CityWorldV2.Flat(a) - start).LengthSq.CompareTo((CityWorldV2.Flat(b) - start).LengthSq));
            for (int i = 0; i < anchors.Count; i++)
                yield return CaptureAt(anchors[i], $"river-delta-720461-anchor-{i + 1}.png");

            // The elevated approach meets the short ground stub 19 m before the gate-side anchor.
            // Center the close-up on the landing and the deck immediately uphill of it.
            _camDistance = 52f;
            yield return CaptureAt(new Vec3(1746, 11, 2856), "river-delta-720461-landing.png");

            Application.logMessageReceived -= StopOnJunctionException;
            Debug.Log("XCITY_HIGHWAY_NODE_EVIDENCE pass");
            Application.Quit();

            IEnumerator CaptureAt(Vec3 target, string filename)
            {
                _camTarget = RoadRibbonRenderer.Vector(target);
                UpdateCameraTransform();
                DrawWorldV2();
                for (int frame = 0; frame < 10; frame++) yield return null;
                yield return new WaitForSecondsRealtime(.45f);
                yield return new WaitForEndOfFrame();
                WriteUiKitPreviewFrame(filename);
            }
        }

        private static void StopOnJunctionException(string message, string stackTrace, LogType type)
        {
            if (type == LogType.Exception) Application.Quit(1);
        }
    }
}
#endif
