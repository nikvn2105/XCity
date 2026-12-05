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
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000, districts: districts);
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
            var scene = new RestoredCityV2(new CityEconomyV2(buildings, districts), MapSpec.Classic,
                new RailNetworkV2(512), null, null, default);
            Enter(scene);
            yield return null;
            if (!CampusCatalog.TryGet(depot.Model, out var layout) || !layout.Exit.HasValue)
                throw new InvalidOperationException("The depot needs two gates.");
            var operations = _worldV2.TransitOperations;
            var exit = operations.Gate(depot, true);
            var entrance = operations.Gate(depot, false);
            bool forward = entrance.Distance > exit.Distance;
            int stopSide = 0;
            foreach (var lane in scene.Lanes.EdgeLanes)
                if (lane.EdgeId == street && lane.Forward == forward && (lane.AllowedAgents & RoadLaneAgents.Bus) != 0)
                    stopSide = Math.Sign(lane.LateralOffset);
            if (stopSide == 0) throw new InvalidOperationException("The fixture has no bus lane beside the depot.");
            float sign = forward ? 1 : -1;
            var stops = new[]
            {
                scene.Transit.FindOrAddStop(street, exit.Distance + sign * 3, (sbyte)stopSide, out _),
                scene.Transit.FindOrAddStop(street, exit.Distance + sign * 45, (sbyte)stopSide, out _)
            };
            if (!scene.Transit.TryCreateRoute(TransitModeV2.Bus, stops, "", out var route))
                throw new InvalidOperationException("Could not set up the bus evidence route.");
            for (int i = 0; i < 60 && !_worldV2.TryEvidenceBus(out _); i++)
                _worldV2.Step(.1f);
            if (!_worldV2.TransitOperations.HasDepot(route.Value))
                throw new InvalidOperationException($"The evidence bus did not leave a depot. Stops={scene.Transit.Stops.Count} " +
                    $"depot={operations.DepotStatus(scene.Transit.Routes[0])} access={depot.Access.IsValid} " +
                    $"edge={street} exit={exit.Distance:F2} entrance={entrance.Distance:F2} side={stopSide}.");
            AdvanceToGate(layout.Exit.Value);
            yield return Photograph("bus-departure", depot.Position, 75);
            for (int i = 0; i < 50; i++) _worldV2.Step(.1f);

            if (!scene.Transit.RemoveRoute(route)) throw new InvalidOperationException("The bus route was not removed.");
            AdvanceToGate(layout.Entrance);
            yield return Photograph("bus-return", depot.Position, 75);
            for (int i = 0; i < 40; i++) _worldV2.Step(.1f);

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

            using var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
            for (int quality = 0; quality < 4; quality++)
            {
                Enter(XCityPreviewCityV2.BuildDemoCity());
                _camTarget = new Vector3(515, 0, 550);
                _camDistance = 115;
                UpdateCameraTransform();
                _worldV2.MeasureTick = true;
                _graphicsLevel = quality;
                ApplyDisplaySettings();
                _simSpeed = 1;
                long until = _worldV2.City.Economy.TickCount + 2;
                while (_worldV2.City.Economy.TickCount < until) yield return null;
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

            void AdvanceToGate(CampusGate side)
            {
                var gate = CampusCatalog.GatePoint(depot.Footprint, side);
                for (int i = 0; i < 8000; i++)
                {
                    _worldV2.Step(.1f);
                    if (_worldV2.TryEvidenceBus(out var bus) &&
                        (new Vec2(bus.X, bus.Z) - gate).LengthSq < 1.44f) return;
                }
                throw new InvalidOperationException($"The bus did not reach the {side} gate.");
            }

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
