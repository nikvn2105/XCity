#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static bool DemoTrailerPreview => HasTerrainArg("-xcityDemoTrailer");
        private float _demoTrailerStep;
        private double _demoTrailerCycle;
        private Vector3 _demoDriverBlendEye;
        private Quaternion _demoDriverBlendRotation;
        private float _demoDriverBlendRemaining;
        private float DemoTrailerUnscaledStep => _demoTrailerStep > 0f ? _demoTrailerStep : Time.unscaledDeltaTime;

        private IEnumerator RunDemoTrailer()
        {
            var steps = CaptureDemoTrailer();
            while (true)
            {
                try
                {
                    if (!steps.MoveNext()) yield break;
                }
                catch (Exception error)
                {
                    (steps as IDisposable)?.Dispose();
                    Debug.LogError($"XCITY_DEMO_TRAILER fail {error}");
                    Application.Quit(1);
                    yield break;
                }
                yield return steps.Current;
            }
        }

        private IEnumerator CaptureDemoTrailer()
        {
            const int duration = 28;
            int fps = ReadTrailerFrameRate();
            int total = duration * fps;
            bool showHud = !HasTerrainArg("-xcityTrailerNoHud");
            string frames = Path.Combine(_previewOutput, "frames");
            Directory.CreateDirectory(frames);
            if (Directory.GetFiles(frames, "frame_*.jpg").Length != 0)
                throw new InvalidOperationException("The trailer frames directory already contains a capture.");

            Application.runInBackground = true;
            Time.timeScale = 1f;
            _demoTrailerStep = Time.captureDeltaTime = 1f / fps;
            _weatherPreview = WeatherKind.Sunny;
            _dayNight.SetMode(LightingMode.AutoCycle);
            _demoTrailerCycle = 7.5 / 24d;
            if (!TryEnterV2(XCityPreviewCityV2.BuildDemoCity(), 0, UiText.SampleCity, false))
                throw new InvalidOperationException("Could not load the sample city.");
            _graphicsLevel = DefaultGraphics;
            ApplyDisplaySettings();
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            _simSpeed = 1f;
            _photoMode = true;
            _photoCapturing = true;
            SetShown(_questCard, false);
            SetShown(_fpsText, false);
            _hud.style.opacity = 0f;
            Debug.Log($"XCITY_DEMO_TRAILER start frames={total} fps={fps} resolution={Screen.width}x{Screen.height}");

            var endOfFrame = new WaitForEndOfFrame();
            var city = _worldV2.City;
            var roadIds = new List<EntityId>();
            var buildingIds = new List<EntityId>();
            city.Roads.CopyEdgeIds(roadIds);
            city.Buildings.CopyIds(buildingIds);
            var avenue = FindTrailerAvenue(city, roadIds, buildingIds, out var landmark);
            var center = RoadRibbonRenderer.Vector(avenue.Curve.Evaluate(.5f));
            var bridge = FindTrailerBridge(city, roadIds, center, out var river);
            var riverBank = RoadRibbonRenderer.Vector(bridge.Curve.P0);
            var oppositeBank = RoadRibbonRenderer.Vector(bridge.Curve.P3);
            if ((oppositeBank - center).sqrMagnitude < (riverBank - center).sqrMagnitude)
                (riverBank, oppositeBank) = (oppositeBank, riverBank);
            var riverDirection = Vector3.ProjectOnPlane(riverBank - river, Vector3.up).normalized;
            var riverSide = Vector3.Cross(Vector3.up, riverDirection);
            var roadDirection = RoadRibbonRenderer.Vector(avenue.Curve.Tangent(.5f)).normalized;
            var avenueSide = Vector3.Cross(Vector3.up, roadDirection);
            Vector3 landmarkPosition = landmark.Id.IsValid ? RoadRibbonRenderer.Vector(landmark.Position) : center + avenueSide * 25f;
            if (Vector3.Dot(landmarkPosition - center, avenueSide) < 0f) avenueSide = -avenueSide;

            // The opening pose is also used while traffic, LOD meshes, shadows and signals warm up.
            TrailerCamera(river - riverDirection * 82f + riverSide * 100f, 140f, river + riverDirection * 18f);
            // Gate traffic needs time to reach the town on a 5 km map. Run fixed substeps before rendering the warm-up.
            for (int i = 0; i < 450; i++)
                _worldV2.Step(.1f);
            for (int i = 0; i < fps * 7; i++)
                yield return null;

            var incident = FindTrailerFireSite(city, buildingIds, center);
            if (!incident.Id.IsValid)
                Debug.LogWarning("XCITY_DEMO_TRAILER fallback fire: no occupied site with fire service");
            var fireFocus = incident.Id.IsValid ? RoadRibbonRenderer.Vector(incident.Position) : center;
            var fireRoad = incident.Id.IsValid ? RoadRibbonRenderer.Vector(incident.Access.RoadPoint) : fireFocus;
            var fireFraming = Vector3.Lerp(fireRoad, fireFocus, .65f) + Vector3.up * (incident.Height * .46f + 1f);
            var fireOut = incident.Id.IsValid
                ? RoadRibbonRenderer.Vector(incident.Access.OutwardNormal).normalized
                : avenueSide;
            if (fireOut.sqrMagnitude < .1f) fireOut = avenueSide;
            var fireSide = Vector3.Cross(Vector3.up, fireOut);
            var endCenter = Vector3.Lerp(center, riverBank, .20f);

            int scene = 0, drivingFrames = 0, fireFrames = 0, responseFrames = 0, airFrames = 0;
            float stopped = 0f, rawMin = float.PositiveInfinity, rawMax = 0f, deltaError = 0f;
            double rawSum = 0d;
            float lastWallTime = Time.realtimeSinceStartup;
            double wallSum = 0d;
            bool ignitionAttempted = false;
            bool driverStagingAttempted = false;
            EntityId stagedDriver = default;
            var driverFallback = false;
            Texture2D pixel = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            try
            {
                for (int frame = 0; frame < total; frame++)
                {
                    float second = frame / (float)fps;
                    int next = second < 5f ? 1 : second < 10f ? 2 : second < 16f ? 3 : second < 21f ? 4 : second < 26f ? 5 : 6;
                    if (next != scene)
                    {
                        if (scene == 3) ClearFollow();
                        scene = next;
                        Debug.Log($"XCITY_DEMO_TRAILER scene={scene} frame={frame + 1}");
                    }
                    if (!ignitionAttempted && second >= 7f)
                    {
                        ignitionAttempted = true;
                        if (incident.Id.IsValid && city.Economy.Incidents.Ignite(incident.Id))
                        {
                            _worldV2.FrameTrailerRoofFire(incident.Id);
                            Debug.Log($"XCITY_DEMO_TRAILER ignite site={incident.Id}");
                        }
                        else Debug.LogWarning("XCITY_DEMO_TRAILER fallback fire: ignition was unavailable");
                    }
                    if (!driverStagingAttempted && second >= 7f)
                    {
                        driverStagingAttempted = true;
                        if (!TryTrailerDriver(city, avenue.Id, center, default, true, out _, urbanOnly: true))
                            stagedDriver = StageTrailerDriver(city, avenue.Id, center);
                    }

                    switch (scene)
                    {
                        case 1:
                        {
                            float t = TrailerEase(second / 5f);
                            _demoTrailerCycle = 7.5 / 24d;
                            TrailerCamera(river - riverDirection * Mathf.Lerp(82f, 16f, t) + riverSide * Mathf.Lerp(100f, 68f, t),
                                Mathf.Lerp(140f, 110f, t), river + riverDirection * Mathf.Lerp(18f, 45f, t));
                            break;
                        }
                        case 2:
                        {
                            float t = TrailerEase((second - 5f) / 5f);
                            _demoTrailerCycle = 10.5 / 24d;
                            var at = RoadRibbonRenderer.Vector(avenue.Curve.Evaluate(Mathf.Lerp(.12f, .86f, t)));
                            var forward = RoadRibbonRenderer.Vector(avenue.Curve.Tangent(Mathf.Lerp(.12f, .86f, t))).normalized;
                            var streetView = TrailerGround(at + forward * 55f + avenueSide * 16f) + Vector3.up * 20f;
                            var facade = landmarkPosition + Vector3.up * Mathf.Clamp(landmark.Height * .45f, 18f, 32f);
                            TrailerCamera(at - avenueSide * 4f, Mathf.Lerp(10f, 16f, t), Vector3.Lerp(streetView, facade, .45f * t));
                            break;
                        }
                        case 3:
                        {
                            _demoTrailerCycle = 15.5 / 24d;
                            bool moving = _driverView && _worldV2.TryGetVehicle(_followTarget, out var driver) &&
                                driver.Active && !driver.Parked && driver.Speed > 1f;
                            stopped = moving ? 0f : stopped + _demoTrailerStep;
                            bool valid = _driverView && _worldV2.TryVehiclePose(_followTarget, out _, out _);
                            EntityId car = default;
                            if (!valid && stagedDriver.IsValid && _worldV2.TryGetVehicle(stagedDriver, out var staged) &&
                                staged.Active && !staged.Parked && staged.Speed > 3f)
                                car = stagedDriver;
                            else if (!valid || stopped >= 1.5f)
                                TryTrailerDriver(city, avenue.Id, _driverView ? _camTarget : center, _followTarget, !valid, out car);
                            if (car.IsValid)
                            {
                                if (_driverView)
                                {
                                    _demoDriverBlendEye = _cam.transform.position;
                                    _demoDriverBlendRotation = _cam.transform.rotation;
                                    _demoDriverBlendRemaining = .32f;
                                }
                                StartFollowingVehicle(car);
                                ToggleFollowPerspective();
                                Debug.Log($"XCITY_DEMO_TRAILER driver car={car} frame={frame + 1}");
                                stopped = 0f;
                            }
                            if (_driverView)
                                _driverLookYaw = Mathf.Sin((second - 10f) * 1.4f) * 3f;
                            else
                            {
                                if (!driverFallback)
                                {
                                    Debug.LogWarning("XCITY_DEMO_TRAILER fallback driver: no moving car yet");
                                    driverFallback = true;
                                }
                                TrailerCamera(center - roadDirection * 36f, 14f, TrailerGround(center + roadDirection * 55f) + Vector3.up * 18f);
                            }
                            break;
                        }
                        case 4:
                        {
                            float t = TrailerEase((second - 16f) / 5f);
                            _demoTrailerCycle = 16.75 / 24d;
                            var offset = -fireOut * 54f + fireSide * Mathf.Lerp(-38f, 30f, t);
                            TrailerCamera(fireFraming + offset, Mathf.Lerp(46f, 36f, t), fireFraming);
                            break;
                        }
                        case 5:
                        {
                            float t = TrailerEase((second - 21f) / 5f);
                            _demoTrailerCycle = Mathf.Lerp(17.5f, 20.75f, (second - 21f) / 5f) / 24d;
                            TrailerCamera(endCenter - roadDirection * Mathf.Lerp(82f, 158f, t) - avenueSide * 74f,
                                Mathf.Lerp(75f, 125f, t), endCenter + roadDirection * 32f);
                            break;
                        }
                        default:
                        {
                            float t = TrailerEase((second - 26f) / 2f);
                            _demoTrailerCycle = 20.75 / 24d;
                            TrailerCamera(endCenter - roadDirection * Mathf.Lerp(158f, 173f, t) - avenueSide * 74f,
                                Mathf.Lerp(125f, 132f, t), endCenter + roadDirection * 32f);
                            break;
                        }
                    }
                    _photoMode = !(showHud && second >= 24f && scene == 5);
                    _hud.style.opacity = _photoMode ? 0f : TrailerEase((second - 24f) / .7f);
                    Shader.SetGlobalFloat("_XCityTime", second + 7f);

                    yield return endOfFrame;
                    if (Screen.width != pixel.width || Screen.height != pixel.height)
                        throw new InvalidOperationException("The viewport changed during the trailer capture.");
                    if (scene == 3 && _driverView && _worldV2.TryGetVehicle(_followTarget, out var followed) && followed.Speed > 1f)
                        drivingFrames++;
                    if (scene == 4 && incident.Id.IsValid && city.Buildings.TryGet(incident.Id, out var site))
                    {
                        if (site.FireRemaining > 0f) fireFrames++;
                        foreach (var response in _worldV2.Emergency.Responses)
                        {
                            if (response.Incident != incident.Id || response.Service != EmergencyServiceV2.Fire || response.Resolved)
                                continue;
                            var projected = _cam.WorldToViewportPoint(RoadRibbonRenderer.Vector(response.Position));
                            if (projected.z <= 0f || projected.x < 0f || projected.x > 1f || projected.y < 0f || projected.y > 1f)
                                continue;
                            responseFrames++;
                            break;
                        }
                        if (city.Economy.Incidents.AirOnScene(EmergencyServiceV2.Fire, incident.Id)) airFrames++;
                    }
                    float raw = Time.unscaledDeltaTime;
                    rawMin = Mathf.Min(rawMin, raw);
                    rawMax = Mathf.Max(rawMax, raw);
                    rawSum += raw;
                    deltaError = Mathf.Max(deltaError, Mathf.Abs(Time.deltaTime - _demoTrailerStep));
                    float wall = Time.realtimeSinceStartup;
                    wallSum += wall - lastWallTime;
                    lastWallTime = wall;
                    pixel.ReadPixels(new Rect(0, 0, pixel.width, pixel.height), 0, 0, false);
                    pixel.Apply(false);
                    var jpg = pixel.EncodeToJPG(92);
                    if (jpg == null || jpg.Length == 0) throw new IOException($"Could not encode frame {frame + 1}.");
                    File.WriteAllBytes(Path.Combine(frames, $"frame_{frame + 1:D5}.jpg"), jpg);
                    if ((frame + 1) % 60 == 0)
                        Debug.Log($"XCITY_DEMO_TRAILER progress frame={frame + 1}/{total}");
                    yield return null;
                }
            }
            finally { Destroy(pixel); }

            Debug.Log(FormattableString.Invariant(
                $"XCITY_DEMO_TRAILER timing fixed_ms={1000f / fps:F3} raw_unscaled_min_ms={rawMin * 1000f:F3} raw_unscaled_mean_ms={rawSum * 1000d / total:F3} raw_unscaled_max_ms={rawMax * 1000f:F3} wall_mean_ms={wallSum * 1000d / total:F3} max_delta_error_ms={deltaError * 1000f:F3}"));
            Debug.Log($"XCITY_DEMO_TRAILER footage driving_frames={drivingFrames} fire_frames={fireFrames} response_in_view_frames={responseFrames} air_on_scene_frames={airFrames}");
            if (drivingFrames < fps * 4) throw new InvalidOperationException("The driver shot had less than four seconds of moving gameplay.");
            if (incident.Id.IsValid && (fireFrames == 0 || responseFrames + airFrames == 0))
                throw new InvalidOperationException("The fire shot did not capture both a fire and an emergency response.");
            Debug.Log($"XCITY_DEMO_TRAILER pass frames={total} fps={fps}");
            Application.Quit(0);
        }

        private void BlendTrailerDriverPose(ref Vector3 eye, ref Quaternion rotation)
        {
            if (_demoDriverBlendRemaining <= 0f) return;
            _demoDriverBlendRemaining = Mathf.Max(0f, _demoDriverBlendRemaining - _demoTrailerStep);
            float t = TrailerEase(1f - _demoDriverBlendRemaining / .32f);
            eye = Vector3.Lerp(_demoDriverBlendEye, eye, t);
            rotation = Quaternion.Slerp(_demoDriverBlendRotation, rotation, t);
        }

        private static int ReadTrailerFrameRate()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-xcityTrailerFps");
            if (index < 0) return 30;
            if (index + 1 < args.Length && int.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int fps) &&
                fps >= 10 && fps <= 60) return fps;
            throw new ArgumentException("-xcityTrailerFps requires an integer between 10 and 60.");
        }

        private static float TrailerEase(float t) => Mathf.SmoothStep(0f, 1f, t);

        private Vector3 TrailerGround(Vector3 point)
        {
            var terrain = _worldV2.City.Terrain;
            point.y = Mathf.Max(terrain.SampleHeight(point.x, point.z), terrain.SampleWaterElevation(point.x, point.z));
            return point;
        }

        private void TrailerCamera(Vector3 horizontalPosition, float height, Vector3 focus)
        {
            var eye = TrailerGround(horizontalPosition) + Vector3.up * height;
            _camTarget = focus;
            _camDistance = Vector3.Distance(eye, focus);
            _appliedCameraHeight = 0f;
            _cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye, Vector3.up));
            UpdateAtmosphereRanges();
        }

        private static RoadEdge FindTrailerAvenue(RestoredCityV2 city, List<EntityId> roads, List<EntityId> buildings,
            out BuildingEntity landmark)
        {
            RoadEdge pick = default, fallback = default;
            landmark = default;
            float score = float.NegativeInfinity;
            foreach (var id in roads)
            {
                if (!city.Roads.TryGetEdge(id, out var edge) || edge.Elevation != RoadElevationMode.Ground ||
                    edge.Kind is RoadKind.Highway or RoadKind.HighwayRamp or RoadKind.Pedestrian) continue;
                if (edge.Length > fallback.Length) fallback = edge;
                if (RoadProfile.Get(edge).Lanes.Length < 4 || edge.Length < 55f) continue;
                int frontage = 0;
                BuildingEntity nearest = default;
                float nearestMetres = float.PositiveInfinity;
                foreach (var buildingId in buildings)
                {
                    ref var b = ref city.Buildings.GetSimulationRef(buildingId);
                    if (b.ParentBuildingId.IsValid || !b.Access.IsValid) continue;
                    if (b.Access.EdgeId == id) frontage++;
                    if (!BuildingRules.IsUniqueLandmark(b.Model)) continue;
                    edge.Curve.ClosestPoint(RoadIntersectionMath.XZ(b.Position), out _, out float distanceSq);
                    if (distanceSq >= nearestMetres * nearestMetres) continue;
                    nearest = b;
                    nearestMetres = Mathf.Sqrt(distanceSq);
                }
                float rank = Mathf.Min(edge.Length, 190f) + Mathf.Min(frontage, 20) * 5f - Mathf.Min(400f, nearestMetres) * 1.8f;
                if (rank <= score) continue;
                score = rank;
                pick = edge;
                landmark = nearest;
            }
            if (!pick.Id.IsValid) { Debug.LogWarning("XCITY_DEMO_TRAILER fallback avenue: longest ground street"); pick = fallback; }
            if (!pick.Id.IsValid) throw new InvalidOperationException("The sample city has no ground street.");
            if (!landmark.Id.IsValid) Debug.LogWarning("XCITY_DEMO_TRAILER fallback landmark: avenue frontage");
            return pick;
        }

        private static RoadEdge FindTrailerBridge(RestoredCityV2 city, List<EntityId> roads, Vector3 center, out Vector3 water)
        {
            RoadEdge pick = default;
            water = center;
            float score = float.PositiveInfinity;
            foreach (var id in roads)
            {
                if (!city.Roads.TryGetEdge(id, out var edge) || edge.Elevation != RoadElevationMode.Bridge) continue;
                // An edge can include long dry approaches. Find its actual crossing before framing the river.
                var crossing = edge.Curve.Evaluate(.5f);
                float depth = 0f;
                for (int i = 1; i < 20; i++)
                {
                    var sample = edge.Curve.Evaluate(i / 20f);
                    float sampleDepth = city.Terrain.WaterDepth(sample.X, sample.Z);
                    if (sampleDepth <= depth) continue;
                    depth = sampleDepth;
                    crossing = sample;
                }
                var p = RoadRibbonRenderer.Vector(crossing);
                float distance = (p - center).magnitude + (depth > .3f ? 0f : city.Terrain.WorldSize * 2f);
                if (edge.Kind == RoadKind.Highway) distance -= 110f;
                if (distance >= score) continue;
                score = distance;
                pick = edge;
                water = p;
            }
            if (pick.Id.IsValid)
            {
                if (city.Terrain.WaterDepth(water.x, water.z) <= .3f)
                    Debug.LogWarning("XCITY_DEMO_TRAILER fallback bridge: no bridge spanning water");
                else Debug.Log($"XCITY_DEMO_TRAILER bridge={pick.Id} water_depth={city.Terrain.WaterDepth(water.x, water.z):F1}");
                return pick;
            }
            Debug.LogWarning("XCITY_DEMO_TRAILER fallback bridge: main road nearest the center");
            foreach (var id in roads)
            {
                if (!city.Roads.TryGetEdge(id, out var edge) || edge.Kind == RoadKind.Pedestrian) continue;
                var p = RoadRibbonRenderer.Vector(edge.Curve.Evaluate(.5f));
                var distance = (p - center).sqrMagnitude;
                if (distance >= score) continue;
                score = distance;
                pick = edge;
                water = p;
            }
            return pick;
        }

        private static BuildingEntity FindTrailerFireSite(RestoredCityV2 city, List<EntityId> buildingIds, Vector3 center)
        {
            BuildingEntity pick = default;
            float score = float.PositiveInfinity;
            foreach (var stationId in buildingIds)
            {
                ref var station = ref city.Buildings.GetSimulationRef(stationId);
                if (station.Model is not (BuildingModel.FireStationSmall or BuildingModel.FireStation or BuildingModel.ProvincialFireStation) ||
                    !station.Access.IsValid || station.Collapsed) continue;
                foreach (var id in buildingIds)
                {
                    ref var b = ref city.Buildings.GetSimulationRef(id);
                    if (!b.Access.IsValid || (b.Coverage & CoverageV2.Fire) == 0 || b.Collapsed || b.ParentBuildingId.IsValid ||
                        b.Type is not (CellType.Residential or CellType.Commercial or CellType.Industrial) ||
                        b.NetworkId != station.NetworkId) continue;
                    float distance = (RoadRibbonRenderer.Vector(b.Access.RoadPoint - station.Access.RoadPoint)).magnitude;
                    if (distance < 32f || distance > 155f) continue;
                    float rank = Mathf.Abs(distance - 68f) * 2f + (RoadRibbonRenderer.Vector(b.Position) - center).magnitude * .09f +
                        (b.Access.EdgeId == station.Access.EdgeId ? 0f : 22f) + Mathf.Abs(b.Height - 14f) * 4f;
                    if (rank >= score) continue;
                    score = rank;
                    pick = b;
                }
            }
            return pick;
        }

        private bool TryTrailerDriver(RestoredCityV2 city, EntityId preferred, Vector3 focus, EntityId ignore,
            bool initial, out EntityId pick, bool urbanOnly = false)
        {
            pick = default;
            float best = float.NegativeInfinity;
            int cursor = 0, count = _worldV2.VehicleCount;
            var lanes = city.Lanes.EdgeLanes;
            for (int i = 0; i < count && _worldV2.TryNextVehicle(ref cursor, out var id); i++)
            {
                if (id == ignore || !_worldV2.TryGetVehicle(id, out var car) || !car.Active || car.Parked ||
                    car.PullingOver || car.ConcealedInParking || car.DwellTimer > 0f ||
                    car.Role is not (VehicleRole.Car or VehicleRole.OutsideTraffic) ||
                    (car.Role == VehicleRole.Car ? VehicleScaleCatalog.IsResidentScooterVariant(car.VisualVariant) :
                        car.VisualVariant == VehicleScaleCatalog.OutsideCoachVariant) || car.Speed < 4f ||
                    !car.CurrentLane.IsValid || car.CurrentLane.IsConnector || (uint)car.CurrentLane.Index >= (uint)lanes.Count)
                    continue;
                var lane = lanes[car.CurrentLane.Index];
                if (!city.Roads.TryGetEdge(lane.EdgeId, out var edge) || edge.Elevation == RoadElevationMode.Tunnel) continue;
                bool highway = edge.Kind is RoadKind.Highway or RoadKind.HighwayRamp;
                if (urbanOnly && highway) continue;
                float remaining = lane.Length - car.Distance;
                if (remaining < Mathf.Max(12f, car.Speed * (initial ? 2.4f : 1.4f))) continue;
                if (!_worldV2.TryVehiclePose(id, out var pos, out _)) continue;
                float rank = car.Speed * 3f + Mathf.Min(160f, remaining) * .65f -
                    (pos - focus).magnitude * (initial ? .14f : 1.9f) - edge.TrafficLoad * 50f;
                if (highway) rank -= 60f;
                if (initial)
                {
                    if (RoadProfile.Get(edge).Lanes.Length >= 4) rank += lane.EdgeId == preferred ? 48f : 24f;
                    if (remaining >= car.Speed * 6f) rank += 40f;
                }
                if (rank <= best) continue;
                best = rank;
                pick = id;
            }
            return pick.IsValid;
        }

        private EntityId StageTrailerDriver(RestoredCityV2 city, EntityId preferred, Vector3 focus)
        {
            // Use an ordinary sedan and the same lane/traffic simulation as ambient drivers.
            const float start = 8f, runway = 130f;
            var pick = default(LaneId);
            float best = float.NegativeInfinity;
            foreach (var lane in city.Lanes.EdgeLanes)
            {
                if (lane.Length < start + runway || (lane.AllowedAgents & RoadLaneAgents.Car) == 0 ||
                    _worldV2.TrailerLaneEntryClearance(lane.Id) < start + runway ||
                    !city.Roads.TryGetEdge(lane.EdgeId, out var edge) ||
                    edge.Elevation == RoadElevationMode.Tunnel || edge.Kind == RoadKind.HighwayRamp) continue;
                float rank = (lane.EdgeId == preferred ? 120f : 0f) + RoadProfile.Get(edge).Lanes.Length * 10f -
                    (RoadRibbonRenderer.Vector(lane.StartPos) - focus).magnitude * .35f -
                    (edge.Kind == RoadKind.Highway ? 150f : 0f);
                if (rank <= best) continue;
                best = rank;
                pick = lane.Id;
            }
            if (!pick.IsValid) return default;
            var car = _worldV2.StageTrailerCar(pick, start);
            if (car.IsValid) Debug.Log($"XCITY_DEMO_TRAILER fallback driver: staged sedan={car} lane={pick}");
            return car;
        }
    }
}
#endif
