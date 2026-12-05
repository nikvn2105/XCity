#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using Unity.Profiling;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureFleetEvidence()
        {
            Application.runInBackground = true;
            Application.logMessageReceived += StopOnFailure;
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000);
            var a = new Vec3(20, 0, 90);
            var b = new Vec3(420, 0, 90);
            var c = new Vec3(420, 0, 445);
            var d = new Vec3(20, 0, 445);
            var na = roads.AddNode(a);
            var nb = roads.AddNode(b);
            var nc = roads.AddNode(c);
            var nd = roads.AddNode(d);
            var street = roads.AddEdge(na, nb, CubicBezier3D.Line(a, b), RoadKind.Street);
            roads.AddEdge(nb, nc, CubicBezier3D.Line(b, c), RoadKind.Street);
            roads.AddEdge(nc, nd, CubicBezier3D.Line(c, d), RoadKind.Street);
            roads.AddEdge(nd, na, CubicBezier3D.Line(d, a), RoadKind.Street);
            var depot = Place(BuildingModel.BusDepot, 330);
            var station = Place(BuildingModel.FireStationSmall, 115);
            var otherStation = Place(BuildingModel.FireStationSmall, 195);
            var factory = Place(BuildingModel.Factory, 155);
            var scene = new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic,
                new RailNetworkV2(512), null, null, default);
            var stops = new[] { scene.Transit.FindOrAddStop(street, 100, 1, out _), scene.Transit.FindOrAddStop(street, 205, 1, out _) };
            if (!scene.Transit.TryCreateRoute(TransitModeV2.Bus, stops, "", out var route))
                throw new InvalidOperationException("Could not set up the bus evidence route.");
            Enter(scene);
            _worldV2.Step(.1f);
            if (!_worldV2.TransitOperations.HasDepot(route.Value))
                throw new InvalidOperationException("The evidence bus did not leave a depot.");
            yield return Photograph("bus-departure", depot.Position, 75);

            if (!scene.Transit.RemoveRoute(route)) throw new InvalidOperationException("The bus route was not removed.");
            var entrance = _worldV2.TransitOperations.Gate(depot, false);
            bool approachingDepot = false;
            for (int i = 0; i < 8000 && !approachingDepot; i++)
            {
                _worldV2.Step(.1f);
                if (_worldV2.TryEvidenceBus(out var bus) &&
                    Math.Abs(bus.X - (a.X + entrance.Distance)) < 4 && Math.Abs(bus.Z - a.Z) < 12 && i > 150)
                    approachingDepot = true;
            }
            if (!approachingDepot) throw new InvalidOperationException("The returning bus did not reach its entrance.");
            yield return Photograph("bus-return", depot.Position, 75);

            _worldV2.StartEvidenceFire(factory.Id);
            var dispatch = _worldV2.Emergency;
            bool both = false;
            for (int i = 0; i < 650 && !both; i++)
            {
                _worldV2.Step(.05f);
                bool first = false, second = false;
                for (int j = 0; j < dispatch.Responses.Count; j++)
                {
                    var unit = dispatch.Responses[j];
                    first |= unit.OnScene && unit.Station == station.Id;
                    second |= unit.OnScene && unit.Station == otherStation.Id;
                }
                both = first && second;
            }
            if (!both) throw new InvalidOperationException("Both fire crews must reach the incident.");
            yield return Photograph("fire-two-crews-curb", factory.Position, 88);
            if (!roads.RemoveEdge(street)) throw new InvalidOperationException("Could not cut the evidence street.");
            for (int i = 0; i < 100 && dispatch.Notice(station.Id) == EmergencyFleetNotice.None; i++) _worldV2.Step(.1f);
            InspectV2(station.Footprint.Center);
            if (dispatch.Notice(station.Id) == EmergencyFleetNotice.None)
                throw new InvalidOperationException("Inspector fixture never reached the blocked route state.");
            yield return Photograph("road-cut-inspector", station.Position, 106);

            Enter(XCityPreviewCityV2.BuildDemoCity());
            _camTarget = new Vector3(515, 0, 550);
            _camDistance = 115;
            UpdateCameraTransform();
            _worldV2.MeasureTick = true;
            _simSpeed = 1;
            using var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
            for (int quality = 0; quality < 4; quality++)
            {
                _graphicsLevel = quality;
                ApplyDisplaySettings();
                for (int i = 0; i < 80; i++) yield return null;
                const int frames = 120;
                float elapsed = 0, slowest = 0;
                for (int i = 0; i < frames; i++)
                {
                    yield return null;
                    elapsed += Time.unscaledDeltaTime;
                    slowest = Mathf.Max(slowest, Time.unscaledDeltaTime);
                }
                Debug.Log($"XCITY_FLEET_METRIC quality={quality} fps={frames / elapsed:F1} worstMs={1000 * slowest:F1} " +
                    $"vehicles={_worldV2.VehicleCount} draws={draws.LastValue} tickMs={_worldV2.TickMilliseconds:F2}");
            }
            Application.logMessageReceived -= StopOnFailure;
            Debug.Log("XCITY_FLEET_EVIDENCE pass");
            Application.Quit();

            BuildingEntity Place(BuildingModel model, float x)
            {
                if (!buildings.TryPlaceManual(model, new Vec2(x, 112), 0, 1, out var command) ||
                    !buildings.TryGet(command.BuildingId, out var entity))
                    throw new InvalidOperationException($"Could not place {model} in the fleet evidence scene.");
                return entity;
            }

            void Enter(RestoredCityV2 city)
            {
                TryEnterV2(city, 0, "Fleet evidence", false);
                _simSpeed = 0;
                _dayNight.SetMode(LightingMode.Day);
            }

            IEnumerator Photograph(string name, Vec3 focus, float distance)
            {
                _camTarget = RoadRibbonRenderer.Vector(focus);
                _camDistance = distance;
                _camPitch = 62;
                _camYaw = 0;
                UpdateCameraTransform();
                foreach (Vector2Int size in new[] { new Vector2Int(2000, 923), new Vector2Int(1120, 840) })
                {
                    Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
                    for (int i = 0; i < 20; i++) yield return null;
                    yield return new WaitForEndOfFrame();
                    WriteUiKitPreviewFrame($"{name}-{size.x}x{size.y}.png");
                }
            }

            void StopOnFailure(string message, string stack, LogType type)
            {
                if (type == LogType.Exception) Application.Quit(1);
            }
        }
    }
}
#endif
