#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using UnityEngine;

namespace XCity.V2
{
    internal sealed class RoadRibbonPreviewV2 : MonoBehaviour
    {
        private string _directory;
        private Camera _camera;
        private RoadRibbonRenderer _renderer;
        private Material _surface, _glow, _water, _fresh;
        private GameObject _world;
        private Vector3 _viewOffset = new Vector3(0, 84, -49);
        internal static bool TryStart()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-xcityRoadRibbonV2");
            if (i < 0 || i + 1 >= args.Length) return false;
            var capture = new GameObject("V2 ribbon evidence").AddComponent<RoadRibbonPreviewV2>();
            capture._directory = args[i + 1];
            return true;
        }

        private IEnumerator Start()
        {
            Directory.CreateDirectory(_directory);
            Application.runInBackground = true;
            _camera = gameObject.AddComponent<Camera>(); _camera.orthographic = true; _camera.orthographicSize = 59;
            _camera.farClipPlane = 320; _camera.clearFlags = CameraClearFlags.SolidColor; _camera.backgroundColor = new Color(.53f, .72f, .81f);
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(48, -28, 0); sun.intensity = 1.05f;
            RenderSettings.ambientLight = new Color(.64f, .68f, .73f); RenderSettings.sun = sun;
            _surface = Material("XCityVertexColor"); _water = Material("XCityWater"); _glow = Material("XCityGlow");
            _fresh = new Material(_water); _fresh.SetFloat("_XCityFreshWater", 1);
            Shader.SetGlobalFloat("_XCityQuality", 2); Shader.SetGlobalFloat("_XCityNight", 0);
            Shader.SetGlobalColor("_XCitySkyHorizon", new Color(.56f, .72f, .8f));
            Shader.SetGlobalColor("_XCitySkyZenith", new Color(.28f, .47f, .67f));
            Shader.SetGlobalVector("_XCitySunDir", -sun.transform.forward);
            var map = new ContinuousHeightmap(257, 4);
            for (int x = 0; x < 257; x++)
                for (int z = 0; z < 257; z++)
                {
                    // Carry both banks through the camera frustum. Upstream the river
                    // bends west of the ground-level junction fixtures.
                    float along = z * map.VertexSpacing;
                    float river = Mathf.SmoothStep(15, 200, Mathf.InverseLerp(250, 450, along))
                        + 12 * Mathf.Sin((along - 490) / 45);
                    float bed = Mathf.Lerp(-5, 4, Mathf.InverseLerp(25, 46, Mathf.Abs(x * map.VertexSpacing - river)));
                    map.SetHeight(x * 257 + z, bed);
                }
            Shader.SetGlobalTexture("_XCityTerrainField", Texture2D.blackTexture);
            Shader.SetGlobalTexture("_XCityShoreTex", Texture2D.blackTexture);
            Shader.SetGlobalVector("_XCityTerrainParams", new Vector4(1 / map.WorldSize, 0, 0, 0));
            var net = new RoadNetworkV2(map.WorldSize);
            EntityId schoolStreet = default;
            for (int degree = 3; degree <= 5; degree++)
            {
                var p = new Vec3(140 + (degree - 3) * 220, 4, 175);
                var id = net.AddNode(p, hasTrafficLight: degree == 5);
                for (int j = 0; j < degree; j++)
                {
                    float a = (j * 360f / degree + 12 + (j == 1 ? 14 : 0)) * Mathf.Deg2Rad;
                    var end = p + new Vec3(Mathf.Sin(a) * 64, 0, Mathf.Cos(a) * 64);
                    var arm = net.AddEdge(id, net.AddNode(end), CubicBezier3D.Line(p, end), j == 1 ? RoadKind.Avenue : RoadKind.Street);
                    if (degree == 4 && j == 0) schoolStreet = arm;
                }
            }
            var bend = new Vec3(785, 4, 175); var mid = net.AddNode(bend);
            var from = bend + new Vec3(-76, 0, -35); var to = bend + new Vec3(64, 0, 22);
            net.AddEdge(net.AddNode(from), mid, new CubicBezier3D(from, from + new Vec3(16, 0, 40), bend + new Vec3(-26, 0, 4), bend), RoadKind.Avenue);
            net.AddEdge(mid, net.AddNode(to), CubicBezier3D.Line(bend, to), RoadKind.Street);
            var left = new Vec3(110, 9, 490); var right = new Vec3(290, 9, 490);
            var leftId = net.AddNode(left); var rightId = net.AddNode(right);
            var approachLeft = left - new Vec3(55, 5, 27.5f); var approachRight = right + new Vec3(55, -5, 23);
            net.AddEdge(net.AddNode(approachLeft), leftId, CubicBezier3D.Line(approachLeft, left), RoadKind.Street, RoadElevationMode.Elevated);
            net.AddEdge(rightId, net.AddNode(approachRight), CubicBezier3D.Line(right, approachRight), RoadKind.Street, RoadElevationMode.Elevated);
            net.AddEdge(leftId, rightId, new CubicBezier3D(left, left + new Vec3(52, 0, 26),
                right + new Vec3(-60, 0, -25), right), RoadKind.Street, RoadElevationMode.Bridge);
            Diamond(545, RoadElevationMode.Ground); Diamond(816, RoadElevationMode.Elevated);
            var portal = new Vec3(520, 4, 765); var exit = portal + new Vec3(85, 0, 0);
            var entranceId = net.AddNode(portal); var exitId = net.AddNode(exit);
            var approach = portal - new Vec3(50, 0, 0); var departure = exit + new Vec3(50, 0, 0);
            net.AddEdge(net.AddNode(approach), entranceId, CubicBezier3D.Line(approach, portal), RoadKind.Street);
            net.AddEdge(entranceId, exitId, new CubicBezier3D(portal, portal + new Vec3(25, -9, 0), exit + new Vec3(-25, -9, 0), exit), RoadKind.Street, RoadElevationMode.Tunnel);
            net.AddEdge(exitId, net.AddNode(departure), CubicBezier3D.Line(exit, departure), RoadKind.Street);
            var buildings = new BuildingManagerV2(net,map,100000);
            Open(net, map, buildings);
            yield return Shot("01-three", 140, 175);
            yield return Shot("02-four", 360, 175);
            yield return Shot("03-five", 580, 175);
            yield return Shot("04-taper", 785, 175);
            _viewOffset = new Vector3(35, 70, -156);
            _camera.orthographicSize = 46;
            yield return Shot("05-bridge", 200, 490);
            _viewOffset = new Vector3(0, 84, -49);
            _camera.orthographicSize = 83;
            yield return Shot("06-diamond-ground", 545, 510);
            yield return Shot("07-diamond-elevated", 816, 510);
            yield return Shot("08-tunnel", 560, 765);
            yield return TrafficShot(net, map);
            yield return RailShot(map.WorldSize);
            _renderer.UndergroundOverlay = true;
            yield return Shot("09-tunnel-overlay", 560, 765);
            _renderer.UndergroundOverlay = false;
            net.TryGetEdge(schoolStreet, out var frontage);
            frontage.Curve.SampleAtDistance(frontage.Length * .65f, out var station, out var heading);
            var pointer = new Vec2(station.X,station.Z) + new Vec2(heading.X,heading.Z).Normalized.PerpRight * 12;
            if (!buildings.TryPlaceManual(BuildingModel.PrimarySchool, pointer, 0, 2, out var school) ||
                !buildings.TryGet(school.BuildingId, out var entity))
                throw new InvalidOperationException("Could not place the gridless construction fixture.");
            _camera.orthographicSize = 22;
            yield return Shot("10-building-site",entity.Position.X,entity.Position.Z);
            float finish = Time.unscaledTime + 3.6f;
            while (Time.unscaledTime < finish)
            {
                _renderer.Refresh(_camera);
                yield return null;
            }
            yield return Shot("11-building-complete",entity.Position.X,entity.Position.Z);
            Debug.Log("Ribbon fixture peak vertices/page " + _renderer.PeakPageVertices);
            Close();
            StressPages();
            yield return Benchmark();
            Debug.Log("XCITY_RIBBON_EVIDENCE pass");
            Application.Quit(0);

            void Diamond(float x, RoadElevationMode mode)
            {
                float y = mode == RoadElevationMode.Ground ? 4 : 10;
                var a = new Vec3(x - 120, y, 510); var b = new Vec3(x + 120, y, 510);
                var edge = net.AddEdge(net.AddNode(a), net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Highway, mode);
                if (!RoadBuilderV2.TryPlaceDiamondInterchange(net, map, edge, .5f, 70, RoadKind.Street, out _, out var failure))
                    throw new InvalidOperationException("Preview interchange: " + failure);
            }
        }

        private IEnumerator TrafficShot(RoadNetworkV2 network, ContinuousHeightmap map)
        {
            var graph = new LaneGraph();
            graph.Build(network, map);
            var signals = new TrafficSignalSystemV2(network, graph);
            var vehicles = new VehicleSimulationV2(network, graph, signals);
            var citizens = new CitizenSimulationV2(graph, signals);
            using var pedestrians = new CitizenRendererV2(_world.transform, citizens, _surface);
            byte archetype = 0;
            foreach (var walk in graph.Sidewalks.Edges)
            {
                var p = graph.Sidewalks.Nodes[walk.From].Position;
                if (walk.IsCrosswalk && Math.Abs(p.X - 580) < 60 && Math.Abs(p.Z - 175) < 60)
                    citizens.Spawn(walk.From, walk.To, archetype++);
            }
            using var lights = new TrafficLightRendererV2(network, graph, signals, _world.transform);
            using var fleet = new VehicleRendererV2(vehicles, _world.transform);
            var used = new HashSet<LaneId>();
            foreach (var turn in graph.Connectors)
            {
                if (signals.GetPhaseCount(turn.NodeId) == 0 || !used.Add(turn.Incoming)) continue;
                vehicles.Spawn(VehicleRole.Car, new[] { turn.Incoming, turn.Id, turn.Outgoing },
                    graph.EdgeLanes[turn.Incoming.Index].Length - 14, (byte)used.Count);
            }
            for (int step = 0; step < 45; step++) { signals.Step(.05f); citizens.Step(.05f); vehicles.Step(.05f); }
            lights.Update(); fleet.Update(); pedestrians.UpdateMesh();
            float size = _camera.orthographicSize;
            _camera.orthographicSize = 32;
            yield return Shot("12-traffic-signals", 580, 175);
            _camera.orthographicSize = size;
        }

        private IEnumerator RailShot(float worldSize)
        {
            var rail = new RailNetworkV2(worldSize);
            var start = new Vec3(450, 4.12f, 347);
            var end = new Vec3(635, 4.12f, 374);
            var from = rail.AddNode(start);
            var to = rail.AddNode(end);
            rail.AddEdge(from, to,
                new CubicBezier3D(start, new Vec3(507, 4.12f, 304), new Vec3(576, 4.12f, 414), end));
            if (!rail.DispatchTrain(from, to, 4, 12, true).IsValid)
                throw new InvalidOperationException("Could not dispatch the V2 preview train.");
            using var renderer = new RailAndLogisticsRendererV2(_world.transform, rail, _surface);
            rail.StepTrains(4);
            renderer.Refresh();
            float size = _camera.orthographicSize;
            _camera.orthographicSize = 37;
            yield return Shot("13-curved-freight-rail", 530, 350);
            _camera.orthographicSize = size;

        }

        private void Open(RoadNetworkV2 n, ContinuousHeightmap map, BuildingManagerV2 buildings = null)
        {
            _world = new GameObject("Gridless map");
            _renderer = new RoadRibbonRenderer(_world.transform, n, map, _surface, _glow, _water, _fresh, buildings: buildings);
        }
        private void Close()
        {
            _renderer.Dispose(); _renderer = null;
            _world.SetActive(false); Destroy(_world);
        }
        private static Material Material(string name) => new Material(Resources.Load<Shader>(name));
        private void Aim(float x, float z)
        {
            var target = new Vector3(x, 4, z);
            _camera.transform.position = target + _viewOffset; _camera.transform.LookAt(target);
        }
        private IEnumerator Shot(string name, float x, float z)
        {
            Aim(x, z); _renderer.Refresh(_camera, int.MaxValue);
            yield return null;
            yield return new WaitForEndOfFrame();
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(_directory, name + ".png"), image.EncodeToPNG());
            Destroy(image);
        }

        private void StressPages()
        {
            var root = new GameObject("Page limit probe");
            using (var pages = new RibbonChunkPages(root.transform, _surface, _glow, _water, _fresh))
            {
                pages.Begin(0, false);
                for (int i = 0; i < 18000; i++)
                    pages.Reserve(4).AddQuad(Vector3.zero, Vector3.right, Vector3.right + Vector3.forward, Vector3.forward, Vector3.up, Color.white);
                pages.End();
                int total = 0;
                var filters = root.GetComponentsInChildren<MeshFilter>();
                foreach (var filter in filters)
                {
                    int vertices = filter.sharedMesh.vertexCount;
                    if (vertices >= 65000) throw new InvalidOperationException("Oversize page");
                    total += vertices;
                }
                if (filters.Length != 2 || total != 72000) throw new InvalidOperationException("Page split lost geometry");
                Debug.Log("Ribbon page stress: 72000 vertices, 2 pages, largest " + pages.PeakPageVertices);
            }
            root.SetActive(false); Destroy(root);
        }

        private IEnumerator Benchmark()
        {
            // Same straight street, map seed, fixed camera, resolution, and per-tile detail on both paths.
            WorldTerrain.Use(MapSpec.Classic);
            var city = new CitySimulation(); var start = WorldTerrain.Start;
            var path = new List<(int, int)>();
            for (int x = start.X - 4; x <= start.X + 4; x++) path.Add((x, start.Z));
            if (!city.TryBuildRoad(path, RoadType.Street)) throw new InvalidOperationException("Baseline street rejected");
            var map = ContinuousHeightmap.FromMapSpec(MapSpec.Classic);
            var net = new RoadNetworkV2();
            float cx = (start.X + .5f) * 4, cz = (start.Z + .5f) * 4;
            var a = new Vec3(cx - 16, map.SampleHeight(cx - 16, cz), cz); var b = new Vec3(cx + 16, map.SampleHeight(cx + 16, cz), cz);
            net.AddEdge(net.AddNode(a), net.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var legacyRoot = new GameObject("Baseline map");
            var baseline = new CityChunkRenderer(city, 4, _surface, _water, legacyRoot.transform);
            legacyRoot.SetActive(false);
            Open(net, map); _camera.orthographicSize = 45; Aim(cx, cz); _renderer.Refresh(_camera, int.MaxValue);
            for (int x = 0; x < 64; x++) for (int z = 0; z < 64; z++) baseline.SetDetail(x, z, _renderer.DetailAt(x, z), false);
            baseline.FlushUrgentFarBlocks(); baseline.RebuildDirtyChunks(int.MaxValue);
            var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
            var medians = new long[2]; var counts = new long[9];
            for (int mode = 0; mode < 2; mode++)
            {
                _world.SetActive(mode == 1); legacyRoot.SetActive(mode == 0);
                for (int i = 0; i < 12; i++)
                {
                    yield return null; yield return new WaitForEndOfFrame();
                    if (i >= 3) counts[i - 3] = recorder.Valid ? recorder.LastValue : 0;
                }
                Array.Sort(counts); medians[mode] = counts[4];
            }
            recorder.Dispose();
            if (medians[0] <= 0 || medians[1] <= 0 || medians[1] > medians[0])
                throw new InvalidOperationException($"Matched draw call check failed: {medians[0]} -> {medians[1]}");
            string report = $"matched street draw calls (median of 9 frames): v1={medians[0]}, v2={medians[1]}, peak vertices/page={_renderer.PeakPageVertices}, screen={Screen.width}x{Screen.height}, gpu={SystemInfo.graphicsDeviceName}";
            File.WriteAllText(Path.Combine(_directory, "benchmark.txt"), report); Debug.Log(report);
            baseline.Dispose(); Destroy(legacyRoot); Close();
        }
    }
}
#endif
