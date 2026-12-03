#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private string _previewOutput;
        private static bool DemoCityPreview => Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityDemoCityPreview") >= 0;
        private static bool OpeningPreview => Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityOpeningPreview") >= 0;
        private static bool StarterHighwayPreview => Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityStarterPreview") >= 0;

        private static string GetPreviewOutputArg()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-xcityPreview" && !string.IsNullOrEmpty(args[i + 1]))
                    return args[i + 1];
            }
            return null;
        }

        private IEnumerator CapturePreviewShots()
        {
            Debug.Log("XCITY_PREVIEW_START");
            Directory.CreateDirectory(_previewOutput);
            if (HasTerrainArg("-xcityGridlessSaveEvidence"))
            {
                yield return CaptureGridlessCity();
                yield break;
            }
            if (HasTerrainArg("-xcityDiamondRoadEvidence"))
            {
                yield return CaptureDiamondRoadEvidence();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityBuildCardArt") >= 0)
            {
                try
                {
                    CaptureBuildCardArt();
                    Application.Quit();
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    Application.Quit(1);
                }
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityStatisticsPreview") >= 0)
            {
                try
                {
                    VerifyStatisticsChartPreview();
                    Application.Quit();
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    Application.Quit(1);
                }
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityTruckUnloadingPreview") >= 0)
            {
                try
                {
                    CaptureTruckUnloadingPreview();
                    Application.Quit();
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    Application.Quit(1);
                }
                yield break;
            }
            if (OpeningPreview)
            {
                yield return CaptureOpeningPreview();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityUiKitPreview") >= 0)
            {
                yield return CaptureUiKitPreview();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-xcitySettingsPreview") >= 0)
            {
                yield return CaptureSettingsPreview();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityHudPreview") >= 0)
            {
                yield return CaptureHudPreview();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityManagementPreview") >= 0)
            {
                yield return CaptureManagementPreview();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityBuildBarPreview") >= 0)
            {
                yield return CaptureBuildBarPreview();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityRoadJoinValidation") >= 0)
            {
                yield return RoadJoinValidation();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityFreeStreetPreview") >= 0)
            {
                yield return CaptureFreeStreetPreview();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityBuildReviewPreview") >= 0)
            {
                yield return CaptureBuildReviewPreview();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityCurveSliderPreview") >= 0)
            {
                yield return CaptureCurveSliderPreview();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityUnifiedRampPreview") >= 0)
            {
                _simSpeed = 0f;
                yield return null;
                try { PrepareUnifiedRampPreview(); }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    Application.Quit(1);
                    yield break;
                }
                yield return new WaitForEndOfFrame();
                try
                {
                    CaptureUnifiedRampPreview();
                    Application.Quit();
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    Application.Quit(1);
                }
                yield break;
            }
            if (LightingEvidencePreview)
            {
                yield return RunLightingEvidence();
                yield break;
            }
            if (DemoCityPreview)
            {
                _simSpeed = 0f;
                yield return null;
                CaptureDemoCityPreview();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityCameraControlsPreview") >= 0)
            {
                yield return CaptureCameraControlsPreview();
                yield break;
            }
            if (StarterHighwayPreview)
            {
                _simSpeed = 0f;
                yield return null;
                CaptureStarterHighwayPreview();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityTerrainPreview") >= 0)
            {
                yield return CaptureTerrainPreview();
                yield break;
            }
            if (TerrainEvidencePreview)
            {
                yield return CaptureTerrainEvidence();
                yield break;
            }
            VerifyBuildingVarietyMeshes();

            _weatherPreview = WeatherKind.Sunny;
            SyncWeatherAndClock();
            Shader.SetGlobalFloat("_XCityTime", 12.5f);
            _dayNight?.SetMode(LightingMode.Day);
            _construction?.SeedPreviewSites();
            var previewCenter = Vector3.one * ((CitySimulation.LegacyOffset + 16) * CellSize);
            _camTarget = new Vector3(previewCenter.x, 0f, previewCenter.z);
            UpdateCameraTransform();
            RefreshSceneDetail(int.MaxValue);
            _industrialSmoke?.Prewarm(15f);
            _construction?.Update(0.05f, true, LocalView);
            _vehicles?.Prewarm(20f);
            _helicopters?.Prewarm();
            _watercraft?.Prewarm(8f);
            _citizens?.Prewarm(18f);
            RefreshWorldMap();
            File.WriteAllBytes(Path.Combine(_previewOutput, "world-map.png"), _worldMapTexture.EncodeToPNG());

            Vector3 schools = BuildSchoolPreview();
            Vector3[] parks = BuildCustomParkPreview();
            Vector3 farms = BuildFarmPreview();
            Vector3 sidewalks;
            try { sidewalks = BuildSidewalkPreview(); }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }
            // Publish the delivery routes after all preview streets are built.
            Vector3 overpass = BuildOverpassPreview();
            Vector3 produce = BuildFarmDeliveryPreview(out int warehouse, out int market);
            (int Anchor, Vector3 Target, float Yaw) cargoPort = default, ferry = default, marina = default;
            var shots = new (string Name, Vector3 Target, float Distance, float Pitch, float Yaw)[]
            {
                ("catalog", new Vector3(38f, 0f, 34f), 29f, 48f, 180f),
                ("overview", new Vector3(54f, 0f, 54f), 136f, 54f, 45f),
                ("residential", new Vector3(34f, 0f, 34f), 30f, 35f, 30f),
                ("high-rises", new Vector3(74f, 2.3f, 41f), 20.0f, 19f, 180f),
                ("commercial", new Vector3(85f, 0.6f, 48f), 34f, 48f, 210f),
                ("public-services", new Vector3(109f, 0.6f, 49f), 40f, 52f, 155f),
                ("industry", new Vector3(34f, 0f, 94f), 25f, 36f, 135f),
                ("street", new Vector3(50f, 0.8f, 38f), 13.5f, 20f, 0f),
                ("waterfront", new Vector3(842f, 0.2f, 511f), 54f, 49f, 210f),
                ("bridge-clearance", new Vector3(850f, 0.45f, 518f), 29f, 14f, 90f),
                ("coast", new Vector3(-708f, 0f, -566f), 139f, 57f, 225f),
                ("night", new Vector3(78f, 1.2f, 44f), 28f, 34f, 200f),
                ("weather-rain-night", new Vector3(50f, 0.8f, 38f), 15f, 25f, 0f),
                ("weather-clouds", new Vector3(50f, 2.8f, 38f), 19f, 16f, 0f),
                ("weather-mist", new Vector3(50f, 1f, 38f), 25f, 24f, 0f),
                ("variety-residential", new Vector3(40f, .8f, 55f), 27f, 43f, 38f),
                ("variety-commercial", new Vector3(84f, 1.2f, 16f), 30f, 43f, 218f),
                ("variety-industry", new Vector3(34f, .3f, 94f), 30f, 41f, 135f),
                ("variety-factory-roof", FactoryRoofPreviewTarget(), 12f, 43f, 135f),
                ("school-campuses", schools, 99f, 56f, 180f),
                ("school-wing", schools + new Vector3(27f, 0f, -3f), 32f, 40f, 155f),
                ("custom-park-l", parks[0], 21f, 68f, 26f),
                ("custom-park-strip", parks[1], 29f, 67f, 0f),
                ("custom-plaza", parks[2], 23f, 68f, 28f),
                ("farm-delivery", produce, 29f, 64f, 18f),
                ("farm-district", farms, 62f, 50f, 180f),
                ("farm-tractor", farms + new Vector3(-16f, .5f, 7.5f), 15f, 29f, 150f),
                ("park-visitors-afternoon", parks[0], 16f, 57f, 26f),
                ("plaza-visitors-evening", parks[2], 19f, 57f, 28f),
                ("plaza-visitors-night", parks[2], 19f, 57f, 28f),
                ("sidewalk-frontage", sidewalks, 31f, 55f, 155f),
                ("road-overpass", overpass, 44f, 27f, 18f),
                ("farm-delivery-overlay", produce + Vector3.right * 3f, 31f, 62f, 18f),
                ("farm-delivery-disconnected", produce + Vector3.right * 3f, 31f, 62f, 18f),
                ("batch-road-edit", produce - Vector3.right * (4.5f * CellSize) - Vector3.forward * CellSize, 35f, 60f, 18f),
                ("cargo-port", Vector3.zero, 39f, 57f, 0f),
                ("ferry-terminal", Vector3.zero, 27f, 50f, 0f),
                ("marina", Vector3.zero, 23f, 55f, 0f),
                ("vessel-showcase", Vector3.zero, 68f, 44f, 22f),
                ("emergency-two-fire-trucks", Vector3.zero, 22f, 57f, 192f),
                ("emergency-ambulance-transport", Vector3.zero, 29f, 58f, 192f),
                ("driver-view", new Vector3(50f, 0.8f, 38f), 13.5f, 20f, 0f),
                ("driver-view-left", new Vector3(50f, 0.8f, 38f), 13.5f, 20f, 0f),
                ("driver-view-right", new Vector3(50f, 0.8f, 38f), 13.5f, 20f, 0f),
                ("rail-network", Vector3.zero, 76f, 63f, 15f),
                ("driver-view-SchoolBus", new Vector3(50f, .8f, 38f), 13.5f, 20f, 0f),
                ("driver-view-Sedan", new Vector3(50f, .8f, 38f), 13.5f, 20f, 0f),
                ("driver-view-Suv", new Vector3(50f, .8f, 38f), 13.5f, 20f, 0f),
                ("driver-view-Van", new Vector3(50f, .8f, 38f), 13.5f, 20f, 0f),
                ("driver-view-ContainerTruck", new Vector3(50f, .8f, 38f), 13.5f, 20f, 0f),
                ("driver-view-FireEngine", new Vector3(50f, .8f, 38f), 13.5f, 20f, 0f),
                ("driver-view-Scooter", new Vector3(50f, .8f, 38f), 13.5f, 20f, 0f),
                ("freight-market-unloading", Vector3.zero, 19f, 49f, 32f),
                ("freight-port-departure", Vector3.zero, 28f, 52f, 18f),
                ("highway-curve", Vector3.zero, 77f, 61f, 27f),
                ("elevated-highway-curve", Vector3.zero, 69f, 37f, 32f),
                ("elevated-highway-water", Vector3.zero, 106f, 39f, 14f),
                ("diamond-interchange", Vector3.zero, 77f, 59f, 24f),
                ("preset-ground-ramp", Vector3.zero, 60f, 58f, 24f),
                ("preset-elevated-ramp", Vector3.zero, 94f, 25f, 330f),
                ("free-ramp-review", Vector3.zero, 138f, 68f, 14f),
                ("free-ramp-traffic", Vector3.zero, 110f, 35f, 330f),
                ("rail-forklift-loading", Vector3.zero, 22f, 54f, 328f),
                ("rail-forklift-unloading", Vector3.zero, 22f, 53f, 32f),
                ("rail-two-passenger-trains", Vector3.zero, 26f, 49f, 20f),
                ("rail-two-freight-trains", Vector3.zero, 26f, 48f, 330f),
                ("rail-stock-passenger", Vector3.zero, 13.2f, 42f, 208f),
                ("rail-stock-freight", Vector3.zero, 13.2f, 42f, 208f),
                ("rail-stock-passenger-detail", Vector3.zero, 3.8f, 29f, 219f),
                ("rail-stock-freight-detail", Vector3.zero, 3.9f, 29f, 222f),
                ("port-forklift-transfer", Vector3.zero, 32f, 62f, 315f),
                ("industrial-lots-2x2", Vector3.zero, 39f, 47f, 194f),
                ("industrial-lots-3x3", Vector3.zero, 54f, 48f, 193f),
                ("industrial-lots-4x4", Vector3.zero, 46f, 49f, 194f),
                ("industrial-lots-detail", Vector3.zero, 16f, 37f, 213f)
            };

            const int width = 1280;
            const int height = 720;
            const int wideWidth = 1560; // 19.5:9 phone display
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            var wideRt = new RenderTexture(wideWidth, height, 24, RenderTextureFormat.ARGB32);
            var wideTex = new Texture2D(wideWidth, height, TextureFormat.RGB24, false);
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture prevCamTarget = _cam.targetTexture;
            WorldView lastPrewarmed = LocalView;
            bool previewSandbox = _city.Sandbox;
            (int Origin, int Destination) forkliftStations = default;
            int forkliftPort = -1;

            try
            {
                _cam.targetTexture = rt;
                for (int i = 0; i < shots.Length; i++)
                {
                    var shot = shots[i];
                    bool driverShot = shot.Name.StartsWith("driver-view", StringComparison.Ordinal);
                    if (driverShot)
                    {
                        _cam.targetTexture = wideRt;
                        _cam.aspect = (float)wideWidth / height;
                    }
                    if (shot.Name.StartsWith("rail-stock-", StringComparison.Ordinal))
                        shot.Target = StageRailStockPreview(shot.Name.Contains("freight"), shot.Name.EndsWith("-detail", StringComparison.Ordinal));
                    bool industrialLotShot = shot.Name.StartsWith("industrial-lots-", StringComparison.Ordinal);
                    if (industrialLotShot)
                        shot.Target = shot.Name switch
                        {
                            "industrial-lots-2x2" => StageIndustrialLotPreview(2),
                            "industrial-lots-3x3" => StageIndustrialLotPreview(3),
                            "industrial-lots-4x4" => StageIndustrialLotPreview(4),
                            _ => _industrialLotDetailTarget
                        };
                    int highway = 0, deck = 0;
                    DiamondInterchange diamond = null;
                    HighwayRamp ramp = null;
                    if (shot.Name is "preset-ground-ramp" or "preset-elevated-ramp")
                        shot.Target = BuildPresetRampPreview(shot.Name == "preset-elevated-ramp", out ramp);
                    if (shot.Name == "free-ramp-review")
                    {
                        _city.Sandbox = true;
                        shot.Target = BuildPresetRampPreview(elevated: true, out _, free: true);
                    }
                    else if (shot.Name == "free-ramp-traffic")
                    {
                        ConfirmFreeRamp();
                        ramp = _city.PresetRampAt(_freeRampScene.x, _freeRampScene.y);
                        if (ramp == null || ramp.Saved.guidePlusOne == 0)
                            throw new InvalidOperationException("The free ramp review did not build a ramp.");
                        shot.Target = RampPreviewFocus(ramp);
                        SelectTool(BuildTool.Pan);
                    }
                    if (shot.Name is "rail-forklift-loading" or "rail-forklift-unloading")
                    {
                        try
                        {
                            bool loading = shot.Name == "rail-forklift-loading";
                            if (loading) forkliftStations = BuildRailForkliftPreview();
                            shot.Target = StageRailForkliftPreview(loading ? forkliftStations.Origin :
                                forkliftStations.Destination, loading);
                        }
                        catch (InvalidOperationException error)
                        {
                            Debug.LogException(error);
                            Application.Quit(1);
                            yield break;
                        }
                    }
                    if (shot.Name is "rail-two-passenger-trains" or "rail-two-freight-trains")
                    {
                        try
                        {
                            bool freight = shot.Name == "rail-two-freight-trains";
                            shot.Target = StageRailPairPreview(freight);
                        }
                        catch (InvalidOperationException error)
                        {
                            Debug.LogException(error);
                            Application.Quit(1);
                            yield break;
                        }
                    }
                    if (shot.Name == "port-forklift-transfer")
                    {
                        var order = BuildPortFreightPreviewOrder();
                        forkliftPort = order.Origin;
                        int x = forkliftPort / GridSize, z = forkliftPort % GridSize;
                        var portLot = _city.GetBuildingLot(x, z);
                        int origin = CitySimulation.LegacyOffset;
                        shot.Target = new Vector3(portLot.MinX + portLot.Width * .5f - origin, 0f,
                            portLot.MinZ + portLot.Depth * .5f - origin) * CellSize;
                        shot.Yaw = _city.GetCell(x, z).LotTurns * 90f + 315f;
                    }
                    if (shot.Name == "diamond-interchange") shot.Target = BuildDiamondPreview(out diamond);
                    if (shot.Name is "elevated-highway-curve" or "elevated-highway-water")
                        shot.Target = BuildElevatedHighwayPreview(shot.Name == "elevated-highway-water", out deck);
                    if (shot.Name == "highway-curve")
                    {
                        _cam.targetTexture = rt;
                        _cam.ResetAspect();
                        shot.Target = BuildHighwayPreview(out highway);
                    }
                    if (shot.Name is "freight-market-unloading" or "freight-port-departure")
                    {
                        _cam.targetTexture = rt;
                        _cam.ResetAspect();
                        bool marketShot = shot.Name == "freight-market-unloading";
                        FreightOrder order = marketShot ? MarketFreightPreviewOrder() : BuildPortFreightPreviewOrder();
                        Vector3 freightPosition = _vehicles.PreviewFreightMission(order, unloading: marketShot);
                        shot.Target = freightPosition - new Vector3(CitySimulation.LegacyOffset * CellSize, 0f,
                            CitySimulation.LegacyOffset * CellSize);
                    }
                    if (shot.Name == "rail-network")
                    {
                        _cam.targetTexture = rt;
                        _cam.ResetAspect();
                        try { shot.Target = BuildRailNetworkPreview(); }
                        catch (InvalidOperationException error)
                        {
                            Debug.LogException(error);
                            Application.Quit(1);
                            yield break;
                        }
                    }
                    if (shot.Name is "cargo-port" or "ferry-terminal" or "marina")
                    {
                        // Adding roads invalidates farm deliveries. Build the harbor fixtures after
                        // the existing produce and road-edit shots finish using their routes.
                        if (shot.Name == "cargo-port")
                        {
                            cargoPort = BuildMarinePreview(BuildingModel.CargoPort, super: true);
                            ferry = BuildMarinePreview(BuildingModel.FerryTerminal);
                            var other = BuildMarinePreview(BuildingModel.FerryTerminal, near: ferry.Anchor);
                            marina = BuildMarinePreview(BuildingModel.Marina);
                            if (!_city.TryCreateFerryRoute(ferry.Anchor, other.Anchor))
                                throw new InvalidOperationException("Cannot connect preview ferry terminals.");
                        }
                        var site = shot.Name == "cargo-port" ? cargoPort : shot.Name == "ferry-terminal" ? ferry : marina;
                        shot.Target = site.Target;
                        shot.Yaw = site.Yaw;
                    }
                    bool emergencyShot = shot.Name is "emergency-two-fire-trucks" or "emergency-ambulance-transport";
                    if (emergencyShot)
                    {
                        try { shot.Target = StageEmergencyPreview(shot.Name == "emergency-two-fire-trucks"); }
                        catch (InvalidOperationException error)
                        {
                            Debug.LogException(error);
                            Application.Quit(1);
                            yield break;
                        }
                    }
                    _weatherPreview = shot.Name switch
                    {
                        "weather-rain-night" => WeatherKind.Rain,
                        "weather-clouds" => WeatherKind.Cloudy,
                        "weather-mist" => WeatherKind.MorningMist,
                        _ => WeatherKind.Sunny
                    };
                    _dayNight.SetMode(shot.Name.EndsWith("night", StringComparison.Ordinal) ? LightingMode.Night : LightingMode.Day);
                    float offset = CitySimulation.LegacyOffset * CellSize;
                    _camTarget = shot.Target + new Vector3(offset, 0f, offset);
                    _camDistance = shot.Distance;
                    _camPitch = shot.Pitch;
                    _camYaw = shot.Yaw;
                    UpdateCameraTransform();
                    bool farmShot = shot.Name == "farm-delivery";
                    if (farmShot || emergencyShot || industrialLotShot)
                        _construction.Update(4f, draw: false, LocalView);
                    RefreshSceneDetail(int.MaxValue);
                    if (emergencyShot) _buildingRenderer.RebuildDirtyChunks(int.MaxValue);
                    SyncWeatherAndClock();
                    if (!farmShot && _chunkScheduler.ShowEffects && !LocalView.SameAnchor(lastPrewarmed))
                    {
                        lastPrewarmed = LocalView;
                        _vehicles?.Prewarm(8f);
                        _watercraft?.Prewarm(5f);
                        _citizens?.Prewarm(6f);
                    }
                    if (emergencyShot)
                    {
                        _vehicles.SetVisible(true);
                        _emergencies.SetVisible(true);
                        _vehicles.Update(0f);
                    }
                    if (shot.Name == "cargo-port") _watercraft.PreviewDockedCargo(cargoPort.Anchor); 
                    if (shot.Name == "port-forklift-transfer")
                    {
                        if (!_watercraft.PreviewPortForkliftCarry(forkliftPort, out var load))
                        {
                            Debug.LogError($"No port forklift handoff at {forkliftPort}.");
                            Application.Quit(1);
                            yield break;
                        }
                        _camTarget = Vector3.Lerp(_camTarget, load, .72f);
                        UpdateCameraTransform();
                        Debug.Log("XCITY_PORT_FORKLIFT carrying a sea container");
                    }
                    if (shot.Name == "vessel-showcase")
                    {
                        Vector3 showcaseWorld = _camTarget;
                        for (int sx = 24; sx < GridSize - 24; sx += 8)
                            for (int sz = 24; sz < GridSize - 24; sz += 8)
                            {
                                bool openSea = true;
                                for (int dx = -8; dx <= 8 && openSea; dx += 4)
                                    for (int dz = -8; dz <= 8 && openSea; dz += 4)
                                        openSea = WorldTerrain.WaterKind(sx + dx, sz + dz) == WaterKind.Sea;
                                if (!openSea) continue;
                                showcaseWorld = new Vector3((sx + 0.5f) * CellSize, 0f, (sz + 0.5f) * CellSize);
                                sx = GridSize;
                                break;
                            }
                        _camTarget = showcaseWorld;
                        UpdateCameraTransform();
                        RefreshSceneDetail(int.MaxValue);
                        _watercraft.PreviewVesselShowcase(showcaseWorld);
                    }
                    if (farmShot)
                    {
                        if (!_vehicles.PreviewFarmTruck(warehouse, market))
                            throw new InvalidOperationException("The produce truck did not move on its published delivery route.");
                        Debug.Log($"XCITY_FARM_TRUCK_MOVED warehouse={warehouse} market={market}");
                    }
                    if (shot.Name is "park-visitors-afternoon" or "plaza-visitors-evening" or "plaza-visitors-night")
                    {
                        bool quiet = shot.Name == "plaza-visitors-night";
                        float minutes = quiet ? 120f : shot.Name == "plaza-visitors-evening" ? 1140f : 990f;
                        int visitors = _citizens.PrewarmParkVisitors(minutes, 19f);
                        if (quiet ? visitors != 0 : visitors == 0)
                            throw new InvalidOperationException($"Unexpected park attendance in {shot.Name}: {visitors}.");
                        Debug.Log($"XCITY_PARK_VISITORS {shot.Name} minute={minutes} count={visitors}");
                    }
                    if (_weatherPreview == WeatherKind.Rain)
                        _weather.SimulateRainPreview(.9f, restart: true);
                    var counts = _chunkScheduler.GetChunkCounts();
                    Debug.Log($"XCITY_PREVIEW_LOD {shot.Name} full={counts.Full} overview={counts.Overview} hidden={counts.Hidden} effects={_chunkScheduler.ShowEffects}");

                    bool deliveryInspectorShot = shot.Name is "farm-delivery-overlay" or "farm-delivery-disconnected";
                    if (deliveryInspectorShot)
                    {
                        bool disconnected = shot.Name == "farm-delivery-disconnected";
                        RenderFarmDeliveryInspectorPreview(warehouse, market, disconnected);
                    }
                    else if (shot.Name == "batch-road-edit")
                        RenderBatchRoadEditPreview(warehouse);
                    else if (shot.Name == "free-ramp-review")
                        RenderFreeRampReview();
                    else if (driverShot)
                    {
                        float yaw = shot.Name == "driver-view-left" ? -DriverLookYawLimit :
                            shot.Name == "driver-view-right" ? DriverLookYawLimit : 0f;
                        DriverCabinKind kind = Enum.TryParse(shot.Name.Substring("driver-view".Length).TrimStart('-'), out DriverCabinKind parsed)
                            ? parsed : DriverCabinKind.CityBus;
                        try { RenderDriverViewPreview(kind, yaw); }
                        catch (InvalidOperationException error)
                        {
                            Debug.LogException(error);
                            Application.Quit(1);
                            yield break;
                        }
                    }
                    else
                    {
                        if (highway != 0) _vehicles.PreviewHighwayTraffic(highway);
                        if (deck != 0) _vehicles.PreviewElevatedHighwayTraffic(deck);
                        if (diamond != null) _vehicles.PreviewDiamondTraffic(diamond);
                        if (ramp != null) _vehicles.PreviewPresetRampTraffic(ramp);
                        _cam.Render();
                    }
                    RenderTexture.active = driverShot ? wideRt : rt;
                    Texture2D shotTexture = driverShot ? wideTex : tex;
                    shotTexture.ReadPixels(new Rect(0, 0, shotTexture.width, height), 0, 0);
                    shotTexture.Apply();

                    string path = Path.Combine(_previewOutput, $"{i:00}-{shot.Name}.png");
                    File.WriteAllBytes(path, shotTexture.EncodeToPNG());
                    Debug.Log($"XCITY_PREVIEW_SHOT {path}");
                    _vehicles.ClearPreviewFreightTruck();
                    if (shot.Name == "emergency-ambulance-transport")
                    {
                        _emergencies.Dispatch.Update(20f, patrol: false);
                        _emergencies.Dispatch.Update(2f, patrol: false);
                        _vehicles.Update(0f);
                    }
                }
            }
            finally
            {
                _city.Sandbox = previewSandbox;
                _cam.targetTexture = prevCamTarget;
                _cam.ResetAspect();
                RenderTexture.active = prevActive;
                Destroy(rt);
                Destroy(tex);
                Destroy(wideRt);
                Destroy(wideTex);
            }

            MeasureWeatherPreview(width, height);
            Debug.Log("XCITY_PREVIEW_DONE");
            Application.Quit();
            yield break;
        }

        private Vector3 BuildDiamondPreview(out DiamondInterchange diamond)
        {
            bool sandbox = _city.Sandbox;
            _city.Sandbox = true;
            try
            {
                for (int x = 280; x < GridSize - 20; x++)
                for (int z = 160; z < GridSize - 20; z++)
                {
                    if (!WorldTerrain.IsLand(x - 17, z) || !WorldTerrain.IsLand(x + 17, z)) continue;
                    var segment = new RoadSegment(x - 16.5f, z + .5f, x + .5f, z + .5f,
                        x + 17.5f, z + .5f, RoadType.Highway);
                    if (!_city.TryBuildSegment(segment, out _)) continue;
                    if (!_city.TryBuildDiamond(x, z))
                    {
                        _city.TryUndoBuild();
                        continue;
                    }
                    diamond = _city.DiamondAt(x, z);
                    var approaches = new (int, int)[4];
                    for (int side = -1; side <= 1; side += 2)
                    {
                        for (int i = 0; i < approaches.Length; i++) approaches[i] = (x, z + side * (i + 6));
                        _city.TryBuildRoad(approaches, RoadType.Street);
                    }
                    float offset = CitySimulation.LegacyOffset;
                    return new Vector3((x + .5f - offset) * CellSize, diamond.Height, (z + .5f - offset) * CellSize);
                }
            }
            finally { _city.Sandbox = sandbox; }
            throw new InvalidOperationException("Could not place the diamond interchange preview.");
        }

        private void CaptureDemoCityPreview()
        {
            _weatherPreview = WeatherKind.Sunny;
            _dayNight.SetMode(LightingMode.Day);
            SyncWeatherAndClock();
            RefreshWorldMap();
            File.WriteAllBytes(Path.Combine(_previewOutput, "demo-city-map.png"), _worldMapTexture.EncodeToPNG());

            var start = WorldTerrain.Start;
            using var capture = new StarterPreviewCapture(_cam);
            Capture("demo-city-overview.png", start.X, start.Z, 320f, 76f, 12f);
            Capture("demo-city-centre.png", start.X + 2, start.Z + 2, 106f, 55f, 315f);

            foreach (int index in _city.OccupiedIndices)
            {
                int x = index / GridSize, z = index % GridSize;
                if (_city.GetCell(x, z).Model != BuildingModel.CargoPort) continue;
                _camTarget = new Vector3((x + .5f) * CellSize, WorldTerrain.SurfaceY(x, z), (z + .5f) * CellSize);
                _camDistance = 52f;
                _camPitch = 57f;
                _camYaw = _city.GetCell(x, z).LotTurns * 90f + 315f;
                UpdateCameraTransform();
                RefreshSceneDetail(int.MaxValue);
                _watercraft.PreviewDockedCargo(index);
                capture.Write(Path.Combine(_previewOutput, "demo-city-port.png"));
                break;
            }

            Debug.Log($"XCITY_DEMO_CITY population={_city.Population} sandbox={_city.Sandbox}");
            Application.Quit();

            void Capture(string name, int x, int z, float distance, float pitch, float yaw)
            {
                _camTarget = new Vector3((x + .5f) * CellSize, WorldTerrain.SurfaceY(x, z), (z + .5f) * CellSize);
                _camDistance = distance;
                _camPitch = pitch;
                _camYaw = yaw;
                UpdateCameraTransform();
                RefreshSceneDetail(int.MaxValue);
                capture.Write(Path.Combine(_previewOutput, name));
            }
        }

        private void CaptureStarterHighwayPreview()
        {
            _weatherPreview = WeatherKind.Sunny;
            _dayNight.SetMode(LightingMode.Day);
            SyncWeatherAndClock();
            RefreshWorldMap();
            File.WriteAllBytes(Path.Combine(_previewOutput, "starter-highway-map.png"), _worldMapTexture.EncodeToPNG());

            // Frame the generated bridge that crosses the river and a coastal gate.
            Vector3 crossing = default, gateTarget = default;
            foreach (var deck in _city.ElevatedHighways.Values)
            {
                foreach (int tile in deck.Geometry.Tiles.Keys)
                {
                    int x = tile / GridSize, z = tile % GridSize;
                    if (WorldTerrain.WaterKind(x, z) != WaterKind.River) continue;
                    crossing = new Vector3((x + .5f) * CellSize, deck.Datum, (z + .5f) * CellSize);
                    break;
                }
                if (crossing != default) break;
            }
            float gateYaw = 0f;
            foreach (var gate in _city.MapGates.Values)
            {
                var deck = _city.ElevatedHighways[gate.Segment];
                bool atStart = (deck.Geometry.Offset(0f, 0f, out _) - gate.Position).LengthSquared < 1e-6f;
                var point = deck.Geometry.Offset(atStart ? .45f : .55f, 0f, out var direction);
                if (!atStart) direction *= -1f;
                gateTarget = new Vector3(point.X * CellSize, deck.Datum, point.Z * CellSize);
                gateYaw = Mathf.Atan2(direction.X, direction.Z) * Mathf.Rad2Deg + 150f;
                break;
            }
            if (crossing == default || gateTarget == default)
                throw new InvalidOperationException("The preview seed must have a river crossing and a sea gate.");

            using var capture = new StarterPreviewCapture(_cam);
            Capture("starter-highway-river.png", crossing, 105f, 59f, 35f);
            Capture("starter-highway-gate.png", gateTarget, 67f, 48f, gateYaw);
            CaptureOutsidePreview(capture);
            Debug.Log("XCITY_STARTER_HIGHWAY_PREVIEW_DONE");
            Application.Quit();

            void Capture(string name, Vector3 target, float distance, float pitch, float yaw)
            {
                _camTarget = target;
                _camDistance = distance;
                _camPitch = pitch;
                _camYaw = yaw;
                UpdateCameraTransform();
                RefreshSceneDetail(int.MaxValue);
                _vehicles.PreviewMapGateTraffic();
                capture.Write(Path.Combine(_previewOutput, name));
            }
        }

        private sealed class StarterPreviewCapture : IDisposable
        {
            private readonly Camera _camera;
            private readonly RenderTexture _previous, _active;
            private readonly RenderTexture _target = new RenderTexture(1280, 720, 24);
            private readonly Texture2D _texture = new Texture2D(1280, 720, TextureFormat.RGB24, false);

            internal StarterPreviewCapture(Camera camera)
            {
                _camera = camera;
                _previous = camera.targetTexture;
                _active = RenderTexture.active;
                if (LightingEvidencePreview)
                    _target.antiAliasing = Mathf.Max(1, QualitySettings.antiAliasing);
                camera.targetTexture = _target;
            }

            internal void Write(string path)
            {
                _camera.Render();
                RenderTexture.active = _target;
                _texture.ReadPixels(new Rect(0, 0, _texture.width, _texture.height), 0, 0);
                _texture.Apply();
                File.WriteAllBytes(path, _texture.EncodeToPNG());
            }

            public void Dispose()
            {
                _camera.targetTexture = _previous;
                RenderTexture.active = _active;
                Destroy(_target);
                Destroy(_texture);
            }
        }

        private Vector2Int? _emergencyPreviewStreet;

        private Vector3 StageEmergencyPreview(bool fire)
        {
            var dispatch = _emergencies.Dispatch;
            Vector2Int street = _emergencyPreviewStreet ??= BuildEmergencyPreviewStreet();
            int x = street.x, z = street.y;
            if (fire)
            {
                var site = new Vector2Int(x + 6, z + 1);
                if (_city.GetCell(site.x, site.y).Level == 0)
                    throw new InvalidOperationException("The emergency preview needs a developed workshop.");
                _emergencies.PreviewFire(site);
                for (int frame = 0; frame < 240; frame++)
                {
                    dispatch.Update(.10f, patrol: false);
                    int responders = 0;
                    for (int i = 0; i < dispatch.Active.Count; i++)
                        if (dispatch.Active[i].Kind == EmergencyKind.Fire &&
                            dispatch.Active[i].State == EmergencyTripState.OnScene) responders++;
                    if (responders != 2) continue;
                    _emergencies.RenderPreviewFire();
                    Debug.Log("XCITY_EMERGENCY_PREVIEW two fire trucks at the industrial fire");
                    return Center(x + 6, z + .5f);
                }
            }
            else
            {
                _emergencies.ClearPreviewFire();
                int origin = CitySimulation.CellIndex(x + 11, z + 1);
                dispatch.Report(EmergencyKind.Medical, origin);
                for (int frame = 0; frame < 400; frame++)
                {
                    dispatch.Update(.10f, patrol: false);
                    for (int i = 0; i < dispatch.Active.Count; i++)
                    {
                        var unit = dispatch.Active[i];
                        if (unit.Kind != EmergencyKind.Medical || !unit.CarryingPatient || unit.InBay ||
                            unit.Home.Site != CitySimulation.CellIndex(x + 3, z - 1) ||
                            unit.Road / GridSize > x + 6) continue;
                        Debug.Log("XCITY_EMERGENCY_PREVIEW ambulance returning to clinic with patient");
                        return Center(x + 4.5f, z - .4f);
                    }
                }
            }
            throw new InvalidOperationException("Emergency dispatch did not reach the preview checkpoint.");

            Vector3 Center(float tx, float tz) => new Vector3((tx - CitySimulation.LegacyOffset + .5f) * CellSize,
                WorldTerrain.SurfaceY((int)tx, (int)tz), (tz - CitySimulation.LegacyOffset + .5f) * CellSize);
        }

        private Vector2Int BuildEmergencyPreviewStreet()
        {
            int offset = CitySimulation.LegacyOffset;
            for (int x = offset; x < offset + 130; x++)
            for (int z = offset + 28; z < offset + 130; z++)
            {
                bool clear = true;
                for (int dx = -1; dx <= 13 && clear; dx++)
                for (int dz = -2; dz <= 2 && clear; dz++)
                    clear = _city.GetCell(x + dx, z + dz).Type == CellType.Empty &&
                        CitySimulation.IsBuildable(x + dx, z + dz, CellType.Residential) &&
                        !WorldTerrain.IsSlope(x + dx, z + dz);
                if (!clear) continue;

                bool sandbox = _city.Sandbox;
                _city.Sandbox = true;
                try
                {
                    var street = new List<(int X, int Z)>();
                    for (int dx = 0; dx <= 12; dx++) street.Add((x + dx, z));
                    if (!_city.TryBuildRoad(street, RoadType.Street) ||
                        !_city.TrySetCell(x + 2, z - 1, CellType.CivicService, BuildingModel.FireStationSmall) ||
                        !_city.TrySetCell(x + 9, z - 1, CellType.CivicService, BuildingModel.FireStationSmall) ||
                        !_city.TryBuildLot(x + 6, z + 1, CellType.Industrial, BuildingModel.Default, new BuildingFootprint(2, 2)) ||
                        !_city.TrySetCell(x + 3, z - 1, CellType.CivicService, BuildingModel.Clinic) ||
                        !_city.TryBuildLot(x + 11, z + 1, CellType.Residential, BuildingModel.Default, new BuildingFootprint(2, 2)))
                        throw new InvalidOperationException("Cannot build the emergency preview street.");
                    return new Vector2Int(x, z);
                }
                finally { _city.Sandbox = sandbox; }
            }
            throw new InvalidOperationException("No empty site for the emergency preview street.");
        }

        private Vector3 BuildHighwayPreview(out int id)
        {
            bool sandbox = _city.Sandbox;
            _city.Sandbox = true;
            try
            {
                for (int x = 128; x < GridSize - 27; x++)
                for (int z = 148; z < GridSize - 27; z++)
                {
                    var center = new RoadSegment(x + 2.5f, z + 2.5f, x + 22.5f, z + 2.5f,
                        x + 22.5f, z + 22.5f, RoadType.Highway);
                    bool clear = true;
                    float height = WorldTerrain.SurfaceY(x, z);
                    for (int i = 0; i < 25 && clear; i++)
                    for (int j = 0; j < 25 && clear; j++)
                        clear = WorldTerrain.IsLand(x + i, z + j) && !WorldTerrain.IsSlope(x + i, z + j) &&
                            WorldTerrain.SurfaceY(x + i, z + j) == height &&
                            _city.GetCell(x + i, z + j).Type == CellType.Empty;
                    if (!clear || !_city.TryBuildSegment(center, out id)) continue;
                    int offset = CitySimulation.LegacyOffset;
                    var point = center.At(.51f);
                    return new Vector3((point.X - offset) * CellSize, height, (point.Z - offset) * CellSize);
                }
            }
            finally { _city.Sandbox = sandbox; }
            throw new InvalidOperationException("Cannot place the preview highway on this map.");
        }

        private (int Origin, int Destination) BuildRailForkliftPreview(bool freight = true, bool parallel = false, bool incomingTruck = false)
        {
            const int width = 18, depth = 8;
            for (int x = 165; x < GridSize - width; x++)
            for (int z = 350; z < GridSize - depth; z++)
            {
                float elevation = WorldTerrain.SurfaceY(x, z);
                bool flat = true;
                for (int dx = 0; dx < width && flat; dx++)
                for (int dz = 0; dz < depth && flat; dz++)
                {
                    int tx = x + dx, tz = z + dz;
                    flat = WorldTerrain.IsLand(tx, tz) && !WorldTerrain.IsSlope(tx, tz) &&
                        WorldTerrain.SurfaceY(tx, tz) == elevation && _city.GetCell(tx, tz).Type == CellType.Empty &&
                        _city.ElevatedHighwayAt(tx, tz) == 0 && _city.PresetRampAt(tx, tz) == null;
                }
                if (!flat) continue;

                int sx = x + 3, sz = z + 3;
                int origin = CitySimulation.CellIndex(sx, sz);
                int destination = CitySimulation.CellIndex(sx + 10, sz);
                var road = new (int, int)[width];
                var rail = new (int, int)[9];
                for (int i = 0; i < road.Length; i++) road[i] = (x + i, sz + 2);
                for (int i = 0; i < rail.Length; i++) rail[i] = (sx + i + 1, sz + 1);
                if (!_city.TryBuildRoad(road, RoadType.Street) ||
                    !_city.TryBuildThroughRailStation(sx, sz, freight) ||
                    !_city.TryBuildThroughRailStation(sx + 10, sz, freight) ||
                    freight && (!_city.TryBuildRailYard(sx - 1, sz - 2, origin) ||
                        !_city.TryBuildRailYard(sx + 9, sz - 2, destination)) ||
                    !_city.TryBuildRail(rail) || !_city.TryCreateRailRoute(new[] { origin, destination }, freight))
                    throw new InvalidOperationException("Could not build the rail forklift preview site.");
                // Add the separate yard road after the stations have picked their orientation.
                if (incomingTruck && (!_city.TryBuildRoad(new[] { (x + 1, sz + 2), (x + 1, sz + 1),
                        (x + 1, sz), (x + 1, sz - 1), (x + 1, sz - 2) }, RoadType.Street) || _city.RailYardRoad(origin) < 0))
                    throw new InvalidOperationException("Could not connect the preview rail yard to its truck road.");

                var routes = _city.RailRoutes;
                int route = routes[routes.Count - 1].Id;
                if (!_city.TryBuyRailTrain(origin, route, RailEngine.Standard, 4))
                    throw new InvalidOperationException("Could not buy the rail forklift preview train.");
                if (parallel)
                {
                    for (int i = 0; i < rail.Length; i++) rail[i] = (sx + i + 1, sz);
                    if (!_city.TryBuildRail(rail) || !_city.TryBuyRailTrain(origin, route, RailEngine.Light, 2, extra: true))
                        throw new InvalidOperationException("Could not buy a second train on a separate track.");
                    return (origin, destination);
                }

                var arrivals = new List<RailShipment>();
                for (int i = 0; i < (incomingTruck ? 1 : 3); i++)
                {
                    int factory = CitySimulation.CellIndex(x + i, sz + 2);
                    int shop = CitySimulation.CellIndex(x + width - 1 - i, sz + 2);
                    arrivals.Add(new RailShipment
                    {
                        route = route, origin = origin, destination = destination,
                        factory = factory, shop = shop, firstRoad = factory, lastRoad = shop
                    });
                }
                _city.QueueRailShipments(arrivals);
                if (incomingTruck) return (origin, destination);
                foreach (var item in arrivals) _city.RailTruckArrived(item);
                if (_city.RailYardInventory(origin).Stock != arrivals.Count)
                    throw new InvalidOperationException("The preview yard did not receive its truck containers.");
                return (origin, destination);
            }
            throw new InvalidOperationException("No flat rail forklift preview site.");
        }

        private Vector3 StageRailPairPreview(bool freight)
        {
            var site = BuildRailForkliftPreview(freight, parallel: true);
            var routes = _city.RailRoutes;
            var route = routes[routes.Count - 1];
            if (!route.SecondActive || route.Stations[0] != site.Origin)
                throw new InvalidOperationException("The preview's second rail consist is inactive.");
            for (int i = 0; i < 500; i++)
            {
                _trains.Update(.05f);
                if (!_trains.TryPreviewRailPair(route.Id, out var pair)) continue;
                Debug.Log($"XCITY_RAIL_PAIR freight={freight}");
                float offset = CitySimulation.LegacyOffset * CellSize;
                return pair - new Vector3(offset, 0f, offset);
            }
            throw new InvalidOperationException("The two trains did not pass on the preview's separate tracks.");
        }

        private Vector3 StageRailForkliftPreview(int station, bool loading, bool worldCoordinates = false)
        {
            for (int i = 0; i < 1800; i++)
            {
                _trains.Update(.05f);
                // Wait until the forklift is out from under the platform canopy
                // and far enough into the yard for both the forks and load to show.
                if (!_trains.TryPreviewForklift(station, loading, out var crate)) continue;
                int x = Mathf.FloorToInt(crate.x / CellSize), z = Mathf.FloorToInt(crate.z / CellSize);
                var cell = _city.GetCell(x, z);
                if (cell.Type != CellType.RailYard || cell.RailStationOwner != station + 1) continue;
                int anchorZ = (cell.RailYardAnchor - 1) % GridSize;
                if (crate.z > (anchorZ + 2) * CellSize - 1.6f) continue;
                Debug.Log($"XCITY_RAIL_FORKLIFT loading={loading} station={station}");
                if (worldCoordinates) return crate;
                float offset = CitySimulation.LegacyOffset * CellSize;
                return crate - new Vector3(offset, 0f, offset);
            }
            throw new InvalidOperationException($"No rail forklift cargo movement at station {station}.");
        }

        private Vector3 BuildRailNetworkPreview()
        {
            const int width = 21, depth = 16;
            for (int x = 195; x < GridSize - width; x++)
            for (int z = 135; z < GridSize - depth; z++)
            {
                float elevation = WorldTerrain.SurfaceY(x, z);
                bool flat = true;
                for (int dx = 0; dx < width && flat; dx++)
                for (int dz = 0; dz < depth && flat; dz++)
                    flat = _city.GetCell(x + dx, z + dz).Type == CellType.Empty &&
                        WorldTerrain.IsLand(x + dx, z + dz) && !WorldTerrain.IsSlope(x + dx, z + dz) &&
                        WorldTerrain.SurfaceY(x + dx, z + dz) == elevation;
                if (!flat) continue;

                var accessRoad = new (int X, int Z)[17];
                for (int i = 0; i < accessRoad.Length; i++) accessRoad[i] = (x + 2 + i, z + 5);
                if (!_city.TryBuildRoad(accessRoad, RoadType.Street))
                    throw new InvalidOperationException("Could not build the road to the station entrances.");

                _camTarget = new Vector3((x + 10.5f) * CellSize, elevation, (z + 7.5f) * CellSize);
                _camDistance = 91f;
                _camPitch = 72f;
                _camYaw = 0f;
                UpdateCameraTransform();
                Canvas.ForceUpdateCanvases();
                bool wasCurved = _curveRails;
                _activeBuildingModel = BuildingModel.Default;
                SelectTool(BuildTool.Rail);
                if (!_curveRails) PreviewDeliveryClick(_railCurveToggle);
                Tap(x + 3, z + 7);
                Tap(x + 10, z + 7);
                Tap(x + 10, z + 14);
                _curveRails = wasCurved;
                if (_city.GetCell(x + 3, z + 7).RailCurve.IsDefault || _city.GetCell(x + 10, z + 14).RailCurve.IsDefault)
                    throw new InvalidOperationException("Three map taps did not place the curved rail.");

                _activeBuildingModel = BuildingModel.RailStation;
                SelectTool(BuildTool.CivicService);
                Tap(x + 5, z + 3);
                SelectTool(BuildTool.RailFreightStation);
                Tap(x + 15, z + 3);
                SelectTool(BuildTool.Pan);
                if (_city.GetCell(x + 5, z + 3).RailStationLayout != 1 || _city.GetCell(x + 15, z + 3).RailStationLayout != 2)
                    throw new InvalidOperationException("Map taps did not place both through stations.");
                var throughTrack = new (int X, int Z)[9];
                for (int i = 0; i < throughTrack.Length; i++) throughTrack[i] = (x + 6 + i, z + 4);
                var stops = new[] { CitySimulation.CellIndex(x + 5, z + 3), CitySimulation.CellIndex(x + 15, z + 3) };
                if (!_city.TryBuildRail(throughTrack) || !_city.TryPlanRailRoute(stops, out var route) ||
                    route.Cells[0] != CitySimulation.CellIndex(x + 5, z + 4) ||
                    route.Cells[route.Cells.Length - 1] != CitySimulation.CellIndex(x + 15, z + 4))
                    throw new InvalidOperationException("Connected platform selection failed.");
                Debug.Log("XCITY_RAIL_NETWORK curve and both stations built through map taps; connected platforms verified");
                int offset = CitySimulation.LegacyOffset;
                return _camTarget - new Vector3(offset * CellSize, 0f, offset * CellSize);

                void Tap(int tx, int tz)
                {
                    Vector3 point = _cam.WorldToScreenPoint(new Vector3((tx + .5f) * CellSize, elevation, (tz + .5f) * CellSize));
                    BeginGesture(point);
                    EndGesture(point);
                    if (_pendingBuild != PendingBuild.None) ConfirmBuildReview();
                }
            }
            throw new InvalidOperationException("No flat rail preview site.");
        }

        private void RenderDriverViewPreview(DriverCabinKind kind, float yaw)
        {
            int nearestIndex = -1;
            float nearestDistance = float.PositiveInfinity;
            for (int i = 0; i < _vehicles.ActiveCount; i++)
            {
                if (!_vehicles.TryGetVehicleFocus(_vehicles.VehicleIdAt(i), out var position, out _)) continue;
                float distance = (position - _camTarget).sqrMagnitude;
                if (distance >= nearestDistance) continue;
                nearestIndex = i;
                nearestDistance = distance;
            }
            VehicleTemplate template = VehicleMeshFactory.PreviewDriverCabinTemplate(kind);
            if (nearestIndex < 0 || template == null)
                throw new InvalidOperationException($"No preview vehicle for {kind}.");

            int id = _vehicles.VehicleIdAt(nearestIndex);
            VehicleTemplate original = _vehicles.UseDriverCabinPreviewTemplate(nearestIndex, template);
            try
            {
                SetFollowTarget(FollowKind.Vehicle, nearestIndex);
                _followButton.onClick.Invoke();
                if (!_driverView || !_vehicles.TryGetDriverPose(id, out _, out var eye, out var heading, out var installedKind) ||
                    _driverCabin == null || !_driverCabin.gameObject.activeSelf || installedKind != kind ||
                    _driverCabinMaterial == null || !_driverCabinMaterial.shader.isSupported ||
                    _driverCabinFilter.sharedMesh.vertexCount == 0)
                    throw new InvalidOperationException($"The selected {kind} did not show its shaded driver cabin.");

                // Over-rotate at both ends and supply a large pitch input to check the locked axis.
                TurnInPlace(yaw * 2f, 60f);
                ApplyDriverCamera(_camTarget, eye);
                Quaternion expected = heading * Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(DriverViewPitch, 0f, 0f);
                if ((_cam.transform.position - eye).sqrMagnitude > 1e-6f || Quaternion.Angle(_cam.transform.rotation, expected) > .1f)
                    throw new InvalidOperationException("Driver view did not keep its seat, yaw limit and locked pitch.");

                RefreshSceneDetail(int.MaxValue);
                _vehicles.Update(0f);
                _cam.Render();

                _followButton.onClick.Invoke();
                if (_driverView || _driverCabin.gameObject.activeSelf || _followKind != FollowKind.None || _followIndex != -1 ||
                    (_cam.transform.position - eye).sqrMagnitude < 1f)
                    throw new InvalidOperationException("Driver view exit did not hide the cabin and restore the free camera.");
                _vehicles.Update(0f);
                Debug.Log($"XCITY_DRIVER_CABIN kind={kind} yaw={yaw} vertices={_driverCabinFilter.sharedMesh.vertexCount}");
                if (kind == DriverCabinKind.CityBus && yaw == 0f)
                {
                    _vehicles.VerifyFollowRetention();
                    foreach (DriverCabinKind model in Enum.GetValues(typeof(DriverCabinKind)))
                    {
                        if (model == DriverCabinKind.None) continue;
                        VehicleTemplate entry = VehicleMeshFactory.PreviewDriverCabinTemplate(model);
                        ShowDriverCabin(model);
                        if (entry == null || entry.DriverCabin != model || _driverCabinFilter.sharedMesh.vertexCount is <= 0 or > 48000)
                            throw new InvalidOperationException($"Missing template or mesh budget exceeded for {model}.");
                        Debug.Log($"XCITY_DRIVER_CABIN_COVERAGE kind={model} vertices={_driverCabinFilter.sharedMesh.vertexCount}");
                    }
                    ShowDriverCabin(DriverCabinKind.None);
                }
            }
            finally
            {
                ClearFollow();
                ShowDriverCabin(DriverCabinKind.None);
                for (int i = 0; i < _vehicles.ActiveCount; i++)
                {
                    if (_vehicles.VehicleIdAt(i) != id) continue;
                    _vehicles.UseDriverCabinPreviewTemplate(i, original);
                    break;
                }
            }
        }

        private void RenderBatchRoadEditPreview(int warehouse)
        {
            int startX = warehouse / GridSize - 5, z = warehouse % GridSize - 1;
            for (int i = 0; i < 6; i++)
                if (!_city.TrySetRoadMarking(startX + i, z, i < 4 ? RoadEditRules.Dashed : RoadEditRules.Solid))
                    throw new InvalidOperationException("Cannot set the mixed markings for the road edit preview.");

            var canvas = _safeAreaRoot.GetComponentInParent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _cam;
            canvas.planeDistance = 1f;
            try
            {
                SelectTool(BuildTool.RoadEdit);
                // This capture runs in one frame, so finish hiding the previous shot's sliding panel.
                if (!_infoOpen) _infoPanel.gameObject.SetActive(false);
                Canvas.ForceUpdateCanvases();
                Vector2 first = _cam.WorldToScreenPoint(RoutePoint(CitySimulation.CellIndex(startX, z)));
                Vector2 last = _cam.WorldToScreenPoint(RoutePoint(CitySimulation.CellIndex(startX + 5, z)));
                BeginGesture(first);
                EndGesture(first);
                if (_roadEditSelection.Targets.Count != 1 || !_roadEditMarkings[1].interactable)
                    throw new InvalidOperationException("Tapping a road did not open single-tile editing.");
                PreviewDeliveryClick(_roadEditWidenSidewalk.Button);
                if (!UsingSidewalkTool || _sidewalkRoad != new Vector2Int(startX, z))
                    throw new InvalidOperationException("Widening did not open from single-tile road editing.");
                CancelSidewalkPlacement();
                BeginGesture(first);
                ContinueGesture(Vector2.Lerp(first, last, .5f));
                if (_roadEditStroke.Targets.Count <= 1 || !_roadEditHighlightRenderer.enabled)
                    throw new InvalidOperationException("The drag did not highlight its intermediate cells.");
                ContinueGesture(last);
                EndGesture(last);

                if (_roadEditSelection.Targets.Count != 6 || _roadEditMarkings[1].interactable ||
                    !_roadEditMarkingReason.gameObject.activeSelf || !_roadEditCrosswalk.Button.interactable)
                    throw new InvalidOperationException("The road edit panel did not lock only the mixed marking.");

                PreviewDeliveryClick(_roadEditWidenSidewalk.Button);
                if (_roadEditWidenSidewalk.Button.interactable || !_roadEditWidenSidewalk.Note.gameObject.activeSelf ||
                    UsingSidewalkTool || _roadEditSelection.Targets.Count != 6)
                    throw new InvalidOperationException("Widening must stay locked while multiple roads are selected.");
                Debug.Log("XCITY_SIDEWALK_ROAD_EDIT single=enabled batch=locked");

                var target = _camTarget;
                float distance = _camDistance;
                var touch1 = new Touch { position = first };
                var touch2 = new Touch { position = first + Vector2.right * 60f };
                CancelGesture();
                BeginTwoFingerGesture(touch1, touch2);
                touch2.position += Vector2.right * 20f;
                ContinueTwoFingerGesture(touch1, touch2);
                if (Mathf.Abs(distance - _camDistance) < .1f || _roadEditSelection.Targets.Count != 6)
                    throw new InvalidOperationException("Pinch zoom did not preserve the road selection.");
                _camTarget = target;
                _camDistance = distance;
                StopCameraInertia();
                UpdateCameraTransform();

                int money = _city.Money;
                PreviewDeliveryClick(_roadUpgradeBoulevard);
                if (_pendingBuild != PendingBuild.RoadUpgrade || !_confirmBuild.interactable || _city.Money != money)
                    throw new InvalidOperationException("Same-width upgrade did not stage a quote.");
                PreviewDeliveryClick(_confirmBuild);
                if (_city.GetCell(startX, z).RoadType != RoadType.Boulevard || _city.Money >= money ||
                    _city.RoadMarkingAt(startX, z) != RoadEditRules.Dashed)
                    throw new InvalidOperationException("Same-width upgrade lost the road markings or price.");
                if (!_city.TryUndoBuild() || _city.GetCell(startX, z).RoadType != RoadType.Street || _city.Money != money)
                    throw new InvalidOperationException("Same-width upgrade did not restore the road in one undo.");
                _roadEditSelection.RefreshTargets(_city);
                RefreshHUD();
                Debug.Log("XCITY_ROAD_UPGRADE quote=ok applied=ok markings=retained undo=ok");

                RefreshSceneDetail(int.MaxValue);
                Canvas.ForceUpdateCanvases();
                var busBayButton = (RectTransform)_roadEditBusBay.Button.transform;
                var busBayNote = _roadEditBusBay.Note.rectTransform;
                if (_roadEditBusBay.Button.interactable || _roadEditBusBay.Button.image.color != UiTheme.ButtonLocked ||
                    !busBayNote.gameObject.activeSelf || _roadEditBusBay.Note.fontSize >= _roadEditBusBay.Label.fontSize ||
                    _roadEditBusBay.Root.InverseTransformPoint(busBayNote.position).y >=
                    _roadEditBusBay.Root.InverseTransformPoint(busBayButton.position).y)
                    throw new InvalidOperationException("The locked bus bay must show its smaller note below the button.");
                var crosswalk = (RectTransform)_roadEditCrosswalk.Button.transform;
                var crosswalkCenter = crosswalk.TransformPoint(crosswalk.rect.center);
                Vector3 viewportPoint = _roadEditScroll.viewport.InverseTransformPoint(crosswalkCenter);
                if (!_roadEditScroll.viewport.rect.Contains((Vector2)viewportPoint))
                    Debug.LogWarning($"XCITY_ROAD_EDIT_VIEWPORT crosswalk={viewportPoint} viewport={_roadEditScroll.viewport.rect}");
                _cam.Render();
                Debug.Log("XCITY_BATCH_ROAD_EDIT tap drag pinch selected=6 marking=mixed crosswalk=enabled");
            }
            finally
            {
                CloseRoadEdit();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = null;
            }
        }

        private void RenderFarmDeliveryInspectorPreview(int warehouse, int market, bool disconnected)
        {
            var canvas = _safeAreaRoot.GetComponentInParent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _cam;
            canvas.planeDistance = 1f;
            try
            {
                if (!disconnected)
                {
                    SelectTool(BuildTool.Pan);
                    _inspectedCell = new Vector2Int(warehouse / GridSize, warehouse % GridSize);
                    RefreshInfoViewHUD();
                    if (_infoSlide != null)
                    {
                        StopCoroutine(_infoSlide);
                        _infoSlide = null;
                    }
                    _infoPanel.anchoredPosition = new Vector2(-InfoPanelWidth * _infoPanel.pivot.x, _infoPanel.anchoredPosition.y);
                    PreviewDeliveryClick(_infoPrimaryButton);
                    Canvas.ForceUpdateCanvases();
                    PreviewDeliveryClick(_farmDeliveryButtons[0].Button);
                    if (_farmDeliveryInspection.Selected?.Market != market || !_farmDeliveryLine.enabled)
                        throw new InvalidOperationException("The delivery inspector did not show the published route.");
                    VerifyFarmDeliveryGestures();
                    Debug.Log($"XCITY_FARM_INSPECTOR_ACTIVE delivered={_farmDeliveryInspection.Units}");
                }
                else
                {
                    SelectTool(BuildTool.Road);
                    int gapX = (warehouse / GridSize + market / GridSize) / 2;
                    if (!_city.TrySetCell(gapX, market % GridSize - 1, CellType.Empty))
                        throw new InvalidOperationException("Cannot cut the produce road for the preview.");
                    RefreshInfoViewHUD();
                    if (_farmDeliveryInspection.Status != FarmDeliveryStatus.Updating || _farmDeliveryLine.enabled)
                        throw new InvalidOperationException("The delivery inspector kept a stale route after a road edit.");
                    _city.Tick();
                    RefreshInfoViewHUD();
                    RefreshSceneDetail(int.MaxValue);
                    if (_farmDeliveryInspection.Status != FarmDeliveryStatus.NoRoute || _farmDeliveryLine.enabled)
                        throw new InvalidOperationException("The delivery inspector did not show the disconnected warehouse.");
                    Debug.Log("XCITY_FARM_INSPECTOR_DISCONNECTED");
                }

                Canvas.ForceUpdateCanvases();
                _cam.Render();
                if (disconnected)
                {
                    CloseInfoView();
                    if (_farmDeliveryInspection.IsOpen || _infoPrimaryAction != InspectorAction.Delivery || !_infoPrimaryButton.gameObject.activeSelf)
                        throw new InvalidOperationException("Closing the delivery inspector did not restore building information.");
                }
            }
            finally
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = null;
            }
        }

        private void VerifyFarmDeliveryGestures()
        {
            Vector3 initialTarget = _camTarget;
            float initialDistance = _camDistance;
            var start = new Vector2(Screen.width * .32f, Screen.height * .53f);
            var end = start + Vector2.right * (Screen.width * .06f);
            if (IsPointerOverUI(start) || IsPointerOverUI(end))
                throw new InvalidOperationException("The map gesture positions are covered by the HUD.");
            BeginGesture(start);
            EndGesture(start);
            BeginGesture(start);
            ContinueGesture(end);
            EndGesture(end);
            if (Vector3.Distance(initialTarget, _camTarget) < .1f)
                throw new InvalidOperationException("The camera could not drag while the delivery inspector was open.");

            var first = new Touch { position = start };
            var second = new Touch { position = end };
            BeginTwoFingerGesture(first, second);
            first.position -= Vector2.right * 12f;
            second.position += Vector2.right * 12f;
            ContinueTwoFingerGesture(first, second);
            if (!_farmDeliveryInspection.IsOpen || Mathf.Abs(initialDistance - _camDistance) < .1f)
                throw new InvalidOperationException("The camera could not pinch while the delivery inspector was open.");
            _camTarget = initialTarget;
            _camDistance = initialDistance;
            StopCameraInertia();
            UpdateCameraTransform();
            Debug.Log("XCITY_FARM_INSPECTOR_GESTURES tap drag pinch");
        }

        private static void PreviewDeliveryClick(UnityEngine.UI.Button button)
        {
            var click = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
            button.OnPointerClick(click);
        }

        private (int Anchor, Vector3 Target, float Yaw) BuildMarinePreview(BuildingModel model, bool super = false, int near = -1, bool freight = false)
        {
            BuildingFootprint size = BuildingCatalog.Footprint(model);
            bool sandbox = _city.Sandbox;
            _city.Sandbox = true;
            try
            {
                for (int x = 12; x < GridSize - 12; x++)
                for (int z = 12; z < GridSize - 12; z++)
                {
                    if (near >= 0 && (Math.Abs(x - near / GridSize) + Math.Abs(z - near % GridSize) is < 16 or > 80)) continue;
                    if (!WorldTerrain.IsLand(x, z) || _city.GetCell(x, z).Type != CellType.Empty) continue;
                    for (int turns = 0; turns < 4; turns++)
                    {
                        var (dx, dz) = CitySimulation.PortFacing(turns);
                        if (WorldTerrain.WaterKind(x + dx, z + dz) != WaterKind.Sea ||
                            !_city.TryPortApproach(x, z, model, turns, super, out _, out _)) continue;
                        int rx = x - dx * size.Depth + dz, rz = z - dz * size.Depth - dx;
                        if (freight && !FitsFreightPortPreview(rx, rz, dx, dz)) continue;
                        bool addRoad = _city.GetCell(rx, rz).Type != CellType.Road;
                        if (addRoad && !_city.TrySetCell(rx, rz, CellType.Road)) continue;
                        LotIssue issue = _city.QuoteBuildingLot(x, z, CellType.CivicService, model, size, out BuildingLot lot, out _);
                        if (issue == LotIssue.None && lot.QuarterTurns == turns && _city.TrySetCell(x, z, CellType.CivicService, model))
                        {
                            int offset = CitySimulation.LegacyOffset;
                            var center = new Vector3(lot.MinX + lot.Width * 0.5f - offset, 0f, lot.MinZ + lot.Depth * 0.5f - offset)
                                * CellSize;
                            center += new Vector3(dx, 0f, dz) * CellSize * (size.Depth * 0.5f - 0.05f);
                            return (CitySimulation.CellIndex(x, z), center, turns * 90f + 146f);
                        }
                        if (addRoad) _city.TryUndoBuild();
                    }
                }
            }
            finally { _city.Sandbox = sandbox; }
            throw new InvalidOperationException($"No preview site for {model}.");
        }

        private static FreightOrder MarketFreightPreviewOrder()
        {
            int legacy = CitySimulation.LegacyOffset;
            return new FreightOrder(FreightSource.Industry, CitySimulation.CellIndex(legacy + 11, legacy + 8),
                CitySimulation.CellIndex(legacy + 10, legacy + 7));
        }

        private bool FitsFreightPortPreview(int rx, int rz, int dx, int dz)
        {
            float height = WorldTerrain.SurfaceY(rx, rz);
            for (int u = -2; u <= 4; u++)
            for (int v = 0; v <= 6; v++)
            {
                int x = rx + dz * u - dx * v, z = rz - dx * u - dz * v;
                if (!CitySimulation.IsInBounds(x, z) || !WorldTerrain.IsLand(x, z) ||
                    WorldTerrain.IsSlope(x, z) || WorldTerrain.SurfaceY(x, z) != height ||
                    _city.GetCell(x, z).Type != CellType.Empty) return false;
            }
            return true;
        }

        private FreightOrder BuildPortFreightPreviewOrder()
        {
            var port = BuildMarinePreview(BuildingModel.CargoPort, freight: true);
            int x = port.Anchor / GridSize, z = port.Anchor % GridSize;
            CityCell cell = _city.GetCell(x, z);
            var (dx, dz) = CitySimulation.PortFacing(cell.LotTurns);
            int depth = BuildingCatalog.Footprint(cell.Model).Depth;
            int rx = x - dx * depth + dz, rz = z - dz * depth - dx;
            (int X, int Z) At(int u, int v) => (rx + dz * u - dx * v, rz - dx * u - dz * v);
            var a = At(1, 0);
            var b = At(3, 2);
            if (!_city.TryBuildPortYard(Math.Min(a.X, b.X), Math.Min(a.Z, b.Z), port.Anchor))
                throw new InvalidOperationException("Cannot build the preview container yard.");
            var road = new (int X, int Z)[6];
            for (int i = 0; i < road.Length; i++) road[i] = At(0, i);
            var shop = At(-1, 5);
            var power = At(-1, 2);
            if (!_city.TryBuildRoad(road, RoadType.Street) || !_city.TrySetCell(power.X, power.Z, CellType.PowerPlant) ||
                !_city.TrySetCell(shop.X, shop.Z, CellType.Commercial))
                throw new InvalidOperationException("Cannot connect the preview yard to its customer.");
            for (int i = 0; i < 40 && _city.GetCell(shop.X, shop.Z).Level == 0; i++) _city.Tick();
            return new FreightOrder(FreightSource.PortYard, port.Anchor, CitySimulation.CellIndex(shop.X, shop.Z));
        }

        private Vector3 BuildSchoolPreview()
        {
            const int span = 25, clearance = 6;
            int x = 0, z = 0;
            bool found = false;
            for (int tx = 150; tx <= GridSize - span && !found; tx++)
            for (int tz = 180; tz < GridSize - clearance && !found; tz++)
            {
                bool fits = true;
                for (int dx = 0; dx < span && fits; dx++)
                for (int dz = 0; dz < clearance && fits; dz++)
                    fits = _city.GetCell(tx + dx, tz + dz).Type == CellType.Empty &&
                        WorldTerrain.IsLand(tx + dx, tz + dz) && !WorldTerrain.IsSlope(tx + dx, tz + dz);
                if (!fits) continue;
                x = tx;
                z = tz;
                found = true;
            }
            if (!found) throw new InvalidOperationException("No flat school preview site.");

            var road = new (int X, int Z)[span];
            for (int i = 0; i < span; i++) road[i] = (x + i, z + clearance - 1);
            if (!_city.TryApplyBuild(road, CellType.Road)) throw new InvalidOperationException("Cannot build the school preview road.");

            BuildingModel[] schools = { BuildingModel.Preschool, BuildingModel.PrimarySchool, BuildingModel.HighSchool, BuildingModel.University };
            int[] offsets = { 2, 6, 12, 19 };
            for (int i = 0; i < schools.Length; i++)
            {
                int ax = x + offsets[i], az = z + clearance - 2;
                if (!_city.TrySetCell(ax, az, CellType.School, schools[i]))
                    throw new InvalidOperationException($"Cannot build preview campus {schools[i]}.");
                BuildingLot campus = _city.GetBuildingLot(ax, az);
                if (!_city.TryExtendSchool(ax, az, campus.MaxX + 1, campus.MinZ))
                    throw new InvalidOperationException($"Cannot build preview wing {schools[i]}.");
            }

            int legacy = CitySimulation.LegacyOffset;
            return new Vector3((x + span * .5f - legacy) * CellSize, .4f, (z + clearance * .58f - legacy) * CellSize);
        }

        private Vector3[] BuildCustomParkPreview()
        {
            const int span = 30, depth = 5;
            int x = 0, z = 0;
            for (int tx = 160; tx < GridSize - span && x == 0; tx++)
            for (int tz = 170; tz < GridSize - depth && x == 0; tz++)
            {
                // The L shape crosses a chunk boundary so this image also checks per-tile meshing.
                if (tx % ChunkRenderScheduler.Size != ChunkRenderScheduler.Size - 3) break;
                bool fits = true;
                for (int dx = 0; dx < span && fits; dx++)
                for (int dz = 0; dz < depth && fits; dz++)
                    fits = _city.GetCell(tx + dx, tz + dz).Type == CellType.Empty &&
                        WorldTerrain.IsLand(tx + dx, tz + dz) && !WorldTerrain.IsSlope(tx + dx, tz + dz);
                if (fits) (x, z) = (tx, tz);
            }
            if (x == 0) throw new InvalidOperationException("No flat custom park preview site.");
            var road = new (int X, int Z)[span];
            for (int i = 0; i < span; i++) road[i] = (x + i, z);
            if (!_city.TryApplyBuild(road, CellType.Road)) throw new InvalidOperationException("Cannot build the custom park preview road.");

            var result = new Vector3[3];
            Capture(0, x + 2, BuildTool.CustomPark, new[]
            {
                (0, 0), (1, 0), (2, 0), (1, 0), (1, 1), (0, 1), (0, 2)
            }, 6, 22f);
            Capture(1, x + 10, BuildTool.CustomPark, new[]
            {
                (0, 0), (7, 0)
            }, 8, 44f);
            Capture(2, x + 23, BuildTool.CustomPlaza, new[]
            {
                (0, 0), (2, 0), (2, 1), (0, 1), (0, 2), (2, 2)
            }, 9, 24f);
            SelectTool(BuildTool.Pan);
            return result;

            void Capture(int entry, int left, BuildTool tool, (int X, int Z)[] stroke, int area, float distance)
            {
                int bottom = z + 1;
                Vector3 target = new Vector3((left + (entry == 1 ? 4f : 1.5f)) * CellSize,
                    WorldTerrain.SurfaceY(left, bottom), (bottom + (entry == 1 ? .5f : 1.5f)) * CellSize);
                _camTarget = target;
                _camPitch = 72f;
                _camYaw = 0f;
                _camDistance = distance;
                UpdateCameraTransform();
                SelectTool(tool);
                var model = CustomParkModel(tool);
                int cash = _city.Money;
                BeginGesture(Screen(stroke[0]));
                for (int i = 1; i < stroke.Length; i++) ContinueGesture(Screen(stroke[i]));
                EndGesture(Screen(stroke[stroke.Length - 1]));
                if (!_parkConfirm.interactable || _parkTiles.Count != area || _city.Money != cash)
                    throw new InvalidOperationException($"Custom park preview brush selected {_parkTiles.Count}/{area} cells.");
                _parkConfirm.onClick.Invoke();
                CustomPark park = _city.CustomParkAt(left, bottom);
                if (park == null || park.Tiles.Length != area || _city.Money != cash - area * ParkCatalog.Get(model).Cost)
                    throw new InvalidOperationException("Custom park preview confirmation did not build the selected area.");
                float offset = CitySimulation.LegacyOffset * CellSize;
                result[entry] = target - new Vector3(offset, 0f, offset);
                Debug.Log($"XCITY_PARK_GESTURE_CONFIRMED {model} tiles={area}");

                Vector2 Screen((int X, int Z) tile) => _cam.WorldToScreenPoint(new Vector3(
                    (left + tile.X + .5f) * CellSize, target.y, (bottom + tile.Z + .5f) * CellSize));
            }
        }

        private Vector3 BuildFarmPreview()
        {
            const int width = 14, depth = 7;
            for (int x = 150; x <= GridSize - width; x++)
            for (int z = 180; z <= GridSize - depth; z++)
            {
                bool fits = true;
                for (int dx = 0; dx < width && fits; dx++)
                for (int dz = 0; dz < depth && fits; dz++)
                    fits = _city.GetCell(x + dx, z + dz).Type == CellType.Empty &&
                        WorldTerrain.IsLand(x + dx, z + dz) && !WorldTerrain.IsSlope(x + dx, z + dz);
                if (!fits) continue;

                var road = new (int X, int Z)[width];
                for (int i = 0; i < width; i++) road[i] = (x + i, z + 5);
                var fields = new System.Collections.Generic.List<int>(CitySimulation.MaxFarmFields);
                int riceX = x + 2, vegetableX = x + 7, warehouseX = x + 11, farmZ = z + 4;
                if (!_city.TryBuildRoad(road, RoadType.Street) ||
                    !_city.TrySetCell(riceX, farmZ, CellType.CivicService, BuildingModel.RiceFarm) ||
                    !_city.TrySetCell(vegetableX, farmZ, CellType.CivicService, BuildingModel.VegetableFarm) ||
                    !_city.TrySetCell(warehouseX, farmZ, CellType.CivicService, BuildingModel.FarmWarehouse) ||
                    !_city.TryAddFarmFields(CitySimulation.CellIndex(riceX, farmZ), x + 1, z, x + 4, z + 3, fields) ||
                    !_city.TryAddFarmFields(CitySimulation.CellIndex(vegetableX, farmZ), x + 6, z, x + 9, z + 3, fields))
                    throw new InvalidOperationException("Cannot build the farm preview.");

                int legacy = CitySimulation.LegacyOffset;
                return new Vector3((x + 6.8f - legacy) * CellSize, WorldTerrain.SurfaceY(x, z),
                    (z + 2.9f - legacy) * CellSize);
            }
            throw new InvalidOperationException("No flat farm preview site.");
        }

        private Vector3 BuildOverpassPreview()
        {
            const int width = 15, depth = 11;
            for (int x = 322; x < GridSize - width; x++)
            for (int z = 148; z < GridSize - depth; z++)
            {
                float elevation = WorldTerrain.SurfaceY(x, z);
                bool fits = true;
                for (int dx = 0; dx < width && fits; dx++)
                for (int dz = 0; dz < depth && fits; dz++)
                    fits = _city.GetCell(x + dx, z + dz).Type == CellType.Empty &&
                        WorldTerrain.IsLand(x + dx, z + dz) && !WorldTerrain.IsSlope(x + dx, z + dz) &&
                        WorldTerrain.SurfaceY(x + dx, z + dz) == elevation;
                if (!fits) continue;

                int cx = x + 7, cz = z + 5;
                var upper = new (int X, int Z)[13];
                var lower = new (int X, int Z)[9];
                for (int i = 0; i < upper.Length; i++) upper[i] = (cx - 6 + i, cz);
                for (int i = 0; i < lower.Length; i++) lower[i] = (cx, cz - 4 + i);
                if (!_city.TryBuildRoad(upper, RoadType.Street) || !_city.TryBuildRoad(lower, RoadType.Street) ||
                    !_city.TryBuildOverpass(cx - 5, cz, cx + 5, cz))
                    throw new InvalidOperationException("Could not build the overpass preview.");
                var path = new List<int>();
                if (!_city.Roads.TryFindPath(cx - 6, cz, cx + 6, cz, path) ||
                    !_city.Roads.TryFindPath(cx, cz - 4, cx, cz + 4, path) ||
                    _city.Roads.TryFindPath(cx - 6, cz, cx, cz + 4, path))
                    throw new InvalidOperationException("The overpass preview connected the wrong lanes.");
                var ray = new Ray(new Vector3((cx + .5f) * CellSize, elevation + 15f, (cz + .5f) * CellSize), Vector3.down);
                if (!new Plane(Vector3.up, new Vector3(0f, BridgeProfile.WaterSurface, 0f)).Raycast(ray, out float distance) ||
                    !TryPickBridge(ray, distance, out var deck, out _) || deck != new Vector2Int(cx, cz))
                    throw new InvalidOperationException("Could not pick the upper road deck.");
                var rampRay = new Ray(new Vector3((cx - 3 + .25f) * CellSize, elevation + 15f, (cz + .5f) * CellSize), Vector3.down);
                if (!_city.TryGetOverpassProfile(cx - 3, cz, out var profile) ||
                    !TryPickBridge(rampRay, distance, out var ramp, out float rampDistance) ||
                    ramp != new Vector2Int(cx - 3, cz) || Mathf.Abs(rampRay.GetPoint(rampDistance).y -
                        (profile.HeightAt(.25f) + CityChunkRenderer.RoadY)) > .001f)
                    throw new InvalidOperationException("The ramp pick did not match the curved road surface.");
                Debug.Log("XCITY_OVERPASS separate traffic paths, upper deck and curved ramp picks");
                int offset = CitySimulation.LegacyOffset;
                return new Vector3((cx + .5f - offset) * CellSize, elevation + 1f, (cz + .5f - offset) * CellSize);
            }
            throw new InvalidOperationException("No flat overpass preview site.");
        }

        private Vector3 BuildFarmDeliveryPreview(out int warehouse, out int market)
        {
            const int span = 16, depth = 6;
            int x = 0, z = 0;
            for (int tx = 305; tx < GridSize - span && x == 0; tx++)
            for (int tz = 140; tz < GridSize - depth && x == 0; tz++)
            {
                bool fits = true;
                float height = WorldTerrain.SurfaceY(tx, tz);
                for (int dx = 0; dx < span && fits; dx++)
                for (int dz = 0; dz < depth && fits; dz++)
                    fits = _city.GetCell(tx + dx, tz + dz).Type == CellType.Empty &&
                        WorldTerrain.IsLand(tx + dx, tz + dz) && !WorldTerrain.IsSlope(tx + dx, tz + dz) &&
                        WorldTerrain.SurfaceY(tx + dx, tz + dz) == height;
                if (fits) (x, z) = (tx, tz);
            }
            if (x == 0) throw new InvalidOperationException("No flat farm delivery preview site.");

            var road = new (int X, int Z)[span];
            for (int i = 0; i < span; i++) road[i] = (x + i, z + 1);
            int farm = CitySimulation.CellIndex(x + 2, z + 2);
            warehouse = CitySimulation.CellIndex(x + 6, z + 2);
            market = CitySimulation.CellIndex(x + 12, z + 2);
            if (!_city.TryBuildRoad(road, RoadType.Street) ||
                !_city.TrySetCell(x + 1, z, CellType.PowerPlant) ||
                !_city.TrySetCell(x + 2, z + 2, CellType.CivicService, BuildingModel.VegetableFarm) ||
                !_city.TryAddFarmFields(farm, x + 1, z + 3, x + 4, z + 5, new List<int>()) ||
                !_city.TrySetCell(x + 6, z + 2, CellType.CivicService, BuildingModel.FarmWarehouse) ||
                !_city.TrySetCell(x + 12, z + 2, CellType.Commercial, BuildingModel.Market))
                throw new InvalidOperationException("Cannot place the farm delivery preview.");

            for (int i = 0; i < 45 && _city.GetCell(x + 12, z + 2).Level == 0; i++) _city.Tick();
            _city.Tick();
            int received = _city.ProduceMarketReceived(market);
            if (received <= 0 || _city.GetFarmWarehouseReport(warehouse).Delivered != received)
                throw new InvalidOperationException("The Unity preview did not publish a delivery to the market.");
            Debug.Log($"XCITY_FARM_DELIVERY_RECEIVED units={received}");
            int legacy = CitySimulation.LegacyOffset;
            return new Vector3((x + 9.5f - legacy) * CellSize,
                WorldTerrain.SurfaceY(x + 9, z + 2), (z + 2.2f - legacy) * CellSize);
        }

        private Vector3 BuildSidewalkPreview()
        {
            const int width = 12, depth = 8;
            for (int x = 150; x < GridSize - width; x++)
            for (int z = 190; z < GridSize - depth; z++)
            {
                bool fits = true;
                for (int dx = 0; dx < width && fits; dx++)
                for (int dz = 0; dz < depth && fits; dz++)
                    fits = _city.GetCell(x + dx, z + dz).Type == CellType.Empty &&
                        WorldTerrain.IsLand(x + dx, z + dz) && !WorldTerrain.IsSlope(x + dx, z + dz);
                if (!fits) continue;
                int street = z + 3;
                var road = new (int X, int Z)[width];
                for (int i = 0; i < width; i++) road[i] = (x + i, street);
                if (!_city.TryBuildRoad(road, RoadType.Street))
                    throw new InvalidOperationException($"Cannot build the sidewalk preview road (cash: {_city.Money}).");

                _camTarget = new Vector3((x + 5.5f) * CellSize, WorldTerrain.SurfaceY(x, z), (street + .5f) * CellSize);
                _camPitch = 72f;
                _camYaw = 0f;
                _camDistance = 42f;
                UpdateCameraTransform();

                SelectTool(BuildTool.Sidewalk);
                int cash = _city.Money;
                Drag(x + 1, x + 5, street + 1);
                if (!_sidewalkConfirm.interactable || _sidewalkTiles.Count != 5 || _city.Money != cash)
                    throw new InvalidOperationException($"Manual sidewalk preview selected {_sidewalkTiles.Count}/5 cells. {_sidewalkHint?.text}");
                _sidewalkConfirm.onClick.Invoke();
                if (_city.GetCell(x + 5, street + 1).Type != CellType.Sidewalk ||
                    _city.Money != cash - 5 * CitySimulation.SidewalkCost)
                    throw new InvalidOperationException("Manual sidewalk confirmation did not charge for five cells.");
                Debug.Log("XCITY_SIDEWALK_MANUAL tiles=5");

                SelectTool(BuildTool.RoadEdit);
                Drag(x + 6, x + 6, street);
                PreviewDeliveryClick(_roadEditWidenSidewalk.Button);
                Drag(x + 6, x + 9, street);
                _sidewalkSideButtons[2].onClick.Invoke();
                if (!_sidewalkConfirm.interactable || _sidewalkTiles.Count != 8)
                    throw new InvalidOperationException("Road edit did not select four tiles per side.");
                _sidewalkConfirm.onClick.Invoke();
                if (_city.GetCell(x + 9, street - 1).Type != CellType.Sidewalk ||
                    _city.GetCell(x + 9, street + 1).Type != CellType.Sidewalk)
                    throw new InvalidOperationException("Road edit did not build sidewalks on both sides.");
                Debug.Log("XCITY_SIDEWALK_WIDEN tiles=8");

                var houseSize = new BuildingFootprint(2, 2);
                if (!_city.TryBuildLot(x + 2, street + 2, CellType.Residential, BuildingModel.Default, houseSize) ||
                    !_city.TryBuildLot(x + 8, street + 2, CellType.Residential, BuildingModel.Default, houseSize) ||
                    !_city.TrySetCell(x + 4, street - 1, CellType.School, BuildingModel.PrimarySchool))
                    throw new InvalidOperationException("Cannot build the frontage or blocked sidewalk preview lots.");
                int frontage = _city.BuildingAccessRoad(x + 2, street + 2);
                if (frontage != CitySimulation.CellIndex(x + 1, street) &&
                    frontage != CitySimulation.CellIndex(x + 2, street))
                    throw new InvalidOperationException("Preview house did not get frontage through either edge cell.");
                Debug.Log("XCITY_SIDEWALK_FRONTAGE lot=2x2");

                CloseRoadEdit();
                Drag(x + 4, x + 4, street);
                PreviewDeliveryClick(_roadEditWidenSidewalk.Button);
                _sidewalkSideButtons[1].onClick.Invoke();
                if (_sidewalkConfirm.interactable || _blockedSidewalkLots.Count != 4)
                    throw new InvalidOperationException("Road edit did not highlight the full blocked 2×2 lot.");
                Debug.Log("XCITY_SIDEWALK_BLOCKED lot=2x2");

                SelectTool(BuildTool.Pan);
                float offset = CitySimulation.LegacyOffset * CellSize;
                return _camTarget + new Vector3(0f, 0f, 4f) - new Vector3(offset, 0f, offset);

                void Drag(int startX, int endX, int row)
                {
                    Vector2 start = ScreenPoint(startX, row), end = ScreenPoint(endX, row);
                    BeginGesture(start);
                    if (startX != endX) ContinueGesture(end);
                    EndGesture(end);
                }

                Vector2 ScreenPoint(int column, int row) => _cam.WorldToScreenPoint(
                    new Vector3((column + .5f) * CellSize, WorldTerrain.SurfaceY(column, row), (row + .5f) * CellSize));
            }
            throw new InvalidOperationException("No flat sidewalk preview site.");
        }

        private Vector3 FactoryRoofPreviewTarget()
        {
            int origin = CitySimulation.LegacyOffset;
            int bestDistance = int.MaxValue;
            Vector3 target = new Vector3(34f, .3f, 94f);
            for (int x = 4; x <= 13; x++)
            for (int z = 19; z <= 28; z++)
            {
                int worldX = origin + x, worldZ = origin + z;
                CityCell cell = _city.GetCell(worldX, worldZ);
                if (cell.Type != CellType.Industrial || _construction.IsSiteActive(worldX, worldZ) ||
                    BuildingChunkRenderer.PickZonedStyle(_city, worldX, worldZ, cell) != (int)ZonedIndustrialStyle.PitchedRoofPlant)
                    continue;
                int distance = (x - 8) * (x - 8) + (z - 23) * (z - 23);
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                target = new Vector3((x + .5f) * CellSize, cell.Height * .5f, (z + .5f) * CellSize);
            }
            return target;
        }

        private void VerifyStatisticsChartPreview()
        {
            ToggleBudget();
            _statisticsTab.onClick.Invoke();
            var renderer = _statisticsChart.GetComponent<CanvasRenderer>();
            if (renderer == null || _statSelection.text != UiText.StatsNoHistory)
                throw new InvalidOperationException("The statistics tab did not open with a renderer and an empty history.");

            Canvas.ForceUpdateCanvases();
            if (renderer.materialCount == 0)
                throw new InvalidOperationException("The statistics chart could not rebuild with an empty history.");

            _city.CityHistory.Add(new CityDaySample { day = 1, population = 100, money = 50000 });
            var latest = new CityDaySample { day = 2, population = 150, money = 51000 };
            _city.CityHistory.Add(latest);
            _statMetrics[1].onClick.Invoke();
            Canvas.ForceUpdateCanvases();
            if (renderer.materialCount == 0 || _statSelection.text != UiText.StatsPoint(latest, 1) ||
                _statAxis[2].text != UiText.StatsAxisValue(latest.money, 1))
                throw new InvalidOperationException("The statistics chart could not rebuild with the populated money series.");

            _budgetTab.onClick.Invoke();
            _statisticsTab.onClick.Invoke();
            Canvas.ForceUpdateCanvases();
            if (_statisticsChart.GetComponent<CanvasRenderer>() != renderer || !renderer.gameObject.activeInHierarchy)
                throw new InvalidOperationException("The statistics chart lost its renderer when reopening the tab.");

            Debug.Log("XCITY_STATISTICS_CHART empty=pass populated=pass reopened=pass");
        }

        private void VerifyBuildingVarietyMeshes()
        {
            var mesh = new MeshBuilder(buildingSurfaces: true);
            int maxDetailed = 0, maxOverview = 0;
            foreach (CellType type in new[] { CellType.Residential, CellType.Commercial, CellType.Industrial })
            for (int tier = 0; tier < (type == CellType.Industrial ? 1 : 3); tier++)
            {
                var density = (Density)tier;
                var cell = new CityCell { Type = type, Level = tier + 1, Height = 4.5f + tier * 1.3f };
                int count = BuildingStyleCatalog.Count(type, cell.Model, density);
                for (int style = 0; style < count; style++)
                {
                    mesh.Clear();
                    BuildingStyleMeshes.Build(mesh, cell, density, style, detailed: true);
                    maxDetailed = Math.Max(maxDetailed, mesh.TriangleCount);
                    mesh.Clear();
                    BuildingStyleMeshes.Build(mesh, cell, density, style, detailed: false);
                    maxOverview = Math.Max(maxOverview, mesh.TriangleCount);
                }
            }
            string report = $"1x1 triangle maxima: detailed={maxDetailed}, overview={maxOverview}";
            File.WriteAllText(Path.Combine(_previewOutput, "variety-mesh-budgets.txt"), report);
            if (maxDetailed > 600 || maxOverview > 60) throw new InvalidOperationException(report);
        }

        // Profile the camera at a fixed viewport. Read back one pixel to wait for each render on headless runners.
        private void MeasureWeatherPreview(int width, int height)
        {
            const int maxFrames = 120;
            const double maxSeconds = 10.0;
            float offset = CitySimulation.LegacyOffset * CellSize;
            _camTarget = new Vector3(offset + 50f, .8f, offset + 38f);
            _camPitch = 25f;
            _camYaw = 0f;
            _camDistance = 15f;
            _dayNight.SetMode(LightingMode.Night);
            UpdateCameraTransform();

            var samples = new (int Quality, WeatherKind Weather)[]
            {
                (2, WeatherKind.Sunny), (2, WeatherKind.Rain), (1, WeatherKind.Rain), (0, WeatherKind.Rain)
            };
            var times = new float[maxFrames];
            var lines = new string[samples.Length + 1];
            lines[0] = $"{Application.platform} · {SystemInfo.graphicsDeviceName} · {width}×{height} · camera render + readback";
            var pixel = new Texture2D(1, 1, TextureFormat.RGB24, false);
            var pixelRect = new Rect(0f, 0f, 1f, 1f);
            var previousTarget = _cam.targetTexture;
            var previousActive = RenderTexture.active;
            float phase = 15f;
            try
            {
                for (int i = 0; i < samples.Length; i++)
                {
                    var sample = samples[i];
                    _graphicsLevel = sample.Quality;
                    _weatherPreview = sample.Weather;
                    ApplyDisplaySettings();
                    RefreshSceneDetail(int.MaxValue);
                    SyncWeatherAndClock();
                    if (sample.Weather == WeatherKind.Rain)
                        _weather.SimulateRainPreview(.9f, restart: true);

                    var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
                    {
                        antiAliasing = Mathf.Max(1, QualitySettings.antiAliasing)
                    };
                    _cam.targetTexture = target;
                    try
                    {
                        for (int warmup = 0; warmup < 3; warmup++) RenderFrame(target);
                        double start = Time.realtimeSinceStartupAsDouble, lastFrame = start;
                        int frames = 0;
                        do
                        {
                            RenderFrame(target);
                            double now = Time.realtimeSinceStartupAsDouble;
                            times[frames++] = (float)((now - lastFrame) * 1000.0);
                            lastFrame = now;
                        } while (frames < maxFrames && lastFrame - start < maxSeconds);

                        double fps = frames / (lastFrame - start);
                        Array.Sort(times, 0, frames);
                        float p95 = times[Mathf.CeilToInt(frames * .95f) - 1];
                        lines[i + 1] = $"Quality={sample.Quality} Weather={sample.Weather} Night " +
                            $"FPS={fps:F1} P95={p95:F1}ms Frames={frames} RainParticles={_weather.RainParticles}";
                        Debug.Log("XCITY_WEATHER_BENCHMARK " + lines[i + 1]);
                    }
                    finally
                    {
                        RenderTexture.active = previousActive;
                        _cam.targetTexture = previousTarget;
                        target.Release();
                        Destroy(target);
                    }
                }
                File.WriteAllLines(Path.Combine(_previewOutput, "weather-fps.txt"), lines);
            }
            finally
            {
                Destroy(pixel);
            }

            void RenderFrame(RenderTexture target)
            {
                if (_weatherPreview == WeatherKind.Rain)
                    _weather.SimulateRainPreview(1f / 30f, restart: false);
                phase += 1f / 30f;
                Shader.SetGlobalFloat("_XCityTime", phase);
                _cam.Render();
                RenderTexture.active = target;
                pixel.ReadPixels(pixelRect, 0, 0, recalculateMipMaps: false);
            }
        }
    }
}
#endif
