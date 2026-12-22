#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const int BuildArtPageSize = 2048;
        private const int BuildArtTile = 160;
        private const int BuildArtPadding = 2;

        private void CaptureBuildCardArt()
        {
            const int columns = BuildArtPageSize / BuildArtTile;
            const int pageCapacity = columns * columns;
            const int tileSize = BuildArtTile - 2 * BuildArtPadding;
            var entries = new List<BuildArtEntry>();
            var builder = new MeshBuilder(buildingSurfaces: true);
            var mesh = new Mesh { name = "BuildCardPreview" };
            var stage = new GameObject("BuildCardStage") { layer = 31 };
            stage.AddComponent<MeshFilter>().sharedMesh = mesh;
            var stageRenderer = stage.AddComponent<MeshRenderer>();
            stageRenderer.sharedMaterial = _buildingMaterial;
            var cameraHost = new GameObject("BuildCardCamera");
            var camera = cameraHost.AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.cullingMask = 1 << stage.layer;
            camera.orthographic = true;
            camera.allowHDR = false;
            camera.nearClipPlane = .1f;
            camera.transform.rotation = Quaternion.LookRotation(new Vector3(-.75f, -.85f, -1f), Vector3.up);
            var target = new RenderTexture(tileSize, tileSize, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = target;
            var tile = new Texture2D(tileSize, tileSize, TextureFormat.RGBA32, false);
            var atlas = new Texture2D(BuildArtPageSize, BuildArtPageSize, TextureFormat.RGBA32, false);
            var clearPage = new Color32[BuildArtPageSize * BuildArtPageSize];
            atlas.SetPixels32(clearPage);
            RenderTexture previous = RenderTexture.active;
            bool fog = RenderSettings.fog;
            int pages = 0;

            try
            {
                _weatherPreview = WeatherKind.Sunny;
                SyncWeatherAndClock();
                _dayNight.SetMode(LightingMode.Day);
                Shader.SetGlobalFloat("_XCityNight", 0f);
                RenderSettings.fog = false;

                foreach (BuildingModel model in Enum.GetValues(typeof(BuildingModel)))
                {
                    if (model == BuildingModel.Default) continue;
                    var info = BuildingCatalog.Get(model);
                    if (string.IsNullOrEmpty(info.Name))
                        throw new InvalidOperationException($"No building catalog data for {model}.");
                    var cell = new BuildingVisual { Type = info.Type, Model = model, Level = 1, Height = info.Height };
                    BuildNamed(cell);
                    Capture("model/" + (int)model);
                    int styles = BuildingStyleCatalog.Count(cell.Type, model, BuildingCatalog.DensityOf(model));
                    for (int style = 1; style <= styles; style++)
                    {
                        cell.Style = (byte)style;
                        BuildNamed(cell);
                        Capture($"model/{(int)model}/{style}");
                    }
                    if (model == BuildingModel.RailStation)
                    {
                        BuildNamed(cell, freight: true);
                        Capture("tool/rail-freight-station");
                    }
                }

                foreach (CellType type in new[] { CellType.Residential, CellType.Commercial, CellType.Industrial })
                foreach (Density density in Enum.GetValues(typeof(Density)))
                {
                    int variants = BuildingStyleCatalog.Count(type, BuildingModel.Default, density);
                    for (int size = 1; size <= 4; size++)
                    {
                        if (size > 1 && !CityBuildRules.IsZoneLotSize(type, density, size)) continue;
                        int count = size == 1 ? variants : BuildingStyleCatalog.ZoneLotStyleCount(type, size);
                        var cell = new BuildingVisual { Type = type, Level = type == CellType.Residential ? (int)density + 1 : 1, Height = BuildingRules.ZoneLotHeight(type, density) };
                        for (int style = 0; style < count; style++)
                        {
                            if (size == 1)
                                BuildingStyleMeshes.Build(builder, cell, density, style, detailed: true);
                            else
                            {
                                cell.LotWidth = cell.LotDepth = (byte)size;
                                cell.Style = BuildingStyleCatalog.ZoneLotStyleId(type, size, style + 1);
                                BuildingMeshFactory.BuildZoneLot(builder, cell, style, Vector3.zero, CellSize, detail: true);
                            }
                            Capture($"zone/{(int)type}/{(int)density}/{size}/{style}");
                        }
                    }
                }

                CaptureMeshToolDioramas();
                CaptureRoadToolDioramas();
                CaptureDiamond();

                if (entries.Count % pageCapacity != 0) SavePage();
                var index = new BuildArtIndex { pageSize = BuildArtPageSize, tileSize = BuildArtTile, pages = pages, entries = entries.ToArray() };
                File.WriteAllText(Path.Combine(_previewOutput, "build-card-art.json"), JsonUtility.ToJson(index, true));
                Debug.Log($"XCITY_BUILD_CARD_ART entries={entries.Count} pages={pages}");
            }
            finally
            {
                RenderSettings.fog = fog;
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                Destroy(target);
                Destroy(tile);
                Destroy(atlas);
                Destroy(stage);
                Destroy(cameraHost);
                Destroy(mesh);
            }

            void BuildNamed(BuildingVisual cell, bool freight = false)
            {
                BuildingFootprint footprint = BuildingCatalog.Footprint(cell.Model);
                float widthM = footprint.Width * CellSize;
                float depthM = footprint.Depth * CellSize;
                var site = BuildingManagerV2.ExpandedSite(cell.Model);
                if (site.Width > 0)
                {
                    BuildingMeshFactory.BuildMetricSite(builder, cell.Model, site.Width, site.Depth, true);
                    return;
                }
                if (cell.Type == CellType.School || cell.Model is BuildingModel.Clinic or BuildingModel.PolicePost or BuildingModel.FireStationSmall or
                    BuildingModel.SmallPark or BuildingModel.FestivalStage || ParkCatalog.HasExpandedFootprint(cell.Model) ||
                    ParkCatalog.IsCulturalVenue(cell.Model))
                {
                    if (CampusCatalog.TryGet(cell.Model, out var campus))
                        (widthM, depthM) = (campus.WidthM, campus.DepthM);

                    var building = new BuildingEntity
                    {
                        Model = cell.Model, Type = cell.Type, Width = widthM, Depth = depthM,
                        Height = cell.Height * BuildingManagerV2.CatalogHeightScale(cell.Model, cell.Type),
                        Level = (byte)cell.Level
                    };
                    BuildingRendererV2.BuildLocal(builder, building, full: false);
                    ValidateCivicFootprint(building);
                    builder.Clear();
                    BuildingRendererV2.BuildLocal(builder, building, full: true);
                    ValidateCivicFootprint(building);
                }
                else if (BuildingCatalog.MetricUtilityHeight(cell.Model) > 0)
                    BuildingMeshFactory.BuildMetricUtility(builder, cell.Model, widthM, depthM, full: true);
                else if (cell.Model is BuildingModel.ParkingLot or BuildingModel.ParkingGarage or BuildingModel.ForestryDepot or BuildingModel.TubeHouse or
                    BuildingModel.Market or BuildingModel.NightMarket ||
                    BuildingRules.IsDeathcare(cell.Model) || BuildingRules.IsAirport(cell.Model) ||
                    BuildingRules.IsUniqueLandmark(cell.Model) || BuildingRules.IsEmergencyShelter(cell.Model))
                {
                    (widthM, depthM) = BuildingManagerV2.ManualDimensions(cell.Model);
                    BuildingRendererV2.BuildLocal(builder, new BuildingEntity
                    {
                        Model = cell.Model, Type = cell.Type, Width = widthM, Depth = depthM,
                        Height = cell.Height * BuildingManagerV2.CatalogHeightScale(cell.Model, cell.Type),
                        Level = (byte)cell.Level, Style = (byte)Math.Max(0, cell.Style - 1)
                    }, full: true);
                }
                else if (BuildingRules.IsVietnamIndustrial(cell.Model))
                    BuildingMeshFactory.BuildVietnamIndustrial(builder, cell.Model,
                        widthM, depthM, cell.Height, detail: true);
                else if (BuildingRules.IsVietnamCommercial(cell.Model))
                    BuildingMeshFactory.BuildVietnamCommercial(builder, cell.Model,
                        widthM, depthM, cell.Height, detail: true, level: cell.Level);
                else if (BuildingRules.IsVietnamResidential(cell.Model))
                    BuildingMeshFactory.BuildVietnamResidential(builder, cell.Model,
                        widthM, depthM, cell.Height, cell.Style > 0 ? cell.Style - 1 : 0, detail: true);
                else if (BuildingRules.IsMarinePort(cell.Model))
                {
                    BuildingMeshFactory.BuildMarinePort(builder, cell.Model, Vector3.zero, 0, CellSize, detail: true);
                    float halfWidth = widthM * .5f;
                    float quay = depthM * .5f;
                    float waterExtend = cell.Model switch
                    {
                        BuildingModel.CargoPort => 26f,
                        BuildingModel.FerryTerminal => 20f,
                        BuildingModel.Marina => 36f,
                        _ => 8f
                    };
                    builder.AddFlatQuad(-halfWidth, quay, halfWidth, quay + waterExtend,
                        WaterSurface.SeaLevel - .05f, new Color32(55, 120, 143, 255));
                }
                else if (BuildingRules.IsRailStation(cell.Model))
                {
                    if (CampusCatalog.TryGet(cell.Model, out var station))
                        (widthM, depthM) = (station.WidthM, station.DepthM);
                    bool large = cell.Model == BuildingModel.LargeRailStation;
                    float trackA = large ? 2f : 0f, trackB = large ? -2f : float.NaN;
                    BuildingMeshFactory.BuildMetricRailStation(builder, cell.Model, widthM, depthM,
                        full: false, freight: freight, trackA: trackA, trackB: trackB);
                    ValidateRailStationGeometry(cell.Model, triangleLimit: 800);
                    builder.Clear();
                    BuildingMeshFactory.BuildMetricRailStation(builder, cell.Model, widthM, depthM,
                        full: true, freight: freight, trackA: trackA, trackB: trackB);
                    ValidateRailStationGeometry(cell.Model, triangleLimit: 2400);
                    builder.Clear();
                    BuildingMeshFactory.BuildMetricRailStation(builder, cell.Model, widthM, depthM,
                        full: true, freight: freight, trackA: depthM * .5f - 1.9f, trackB: trackB);
                    ValidateRailStationGeometry(cell.Model, triangleLimit: 2400);
                    builder.Clear();
                    BuildingMeshFactory.BuildMetricRailStation(builder, cell.Model, widthM, depthM,
                        full: true, freight: freight, trackA: trackA, trackB: trackB, includePlatformTails: false);
                    AddCardTracks(builder, widthM * .5f, trackA, trackB);
                }
                else if (BuildingRules.IsFarm(cell.Model) || BuildingRules.IsFarmFreightBuilding(cell.Model))
                    BuildingMeshFactory.BuildFarmBuilding(builder, cell.Model, Vector3.zero, 0, detail: true);
                else
                    BuildingMeshFactory.Build(builder, 0, 0, cell, 0, Vector3.zero);
            }

            void ValidateCivicFootprint(in BuildingEntity building)
            {
                if (builder.TriangleCount == 0)
                    throw new InvalidOperationException($"Empty civic mesh for {building.Model}.");
                for (int i = 0; i < builder.VertexCount; i++)
                {
                    var vertex = builder.VertexAt(i);
                    if (!float.IsFinite(vertex.sqrMagnitude) || Mathf.Abs(vertex.x) > building.Width * .5f + .03f ||
                        Mathf.Abs(vertex.z) > building.Depth * .5f + .03f)
                        throw new InvalidOperationException($"{building.Model} vertex {vertex} leaves its lot.");
                }
            }

            void CaptureMeshToolDioramas()
            {
                // 1. Rail track
                {
                    builder.AddSimpleBox(new Vector3(0f, .05f, 0f), new Vector3(14f, .1f, 5.2f),
                        new Color32(118, 112, 102, 255), new Color32(142, 136, 124, 255));
                    var curve = new CubicBezier3D(
                        new Vec3(-6.8f, .14f, -1.4f), new Vec3(-2.2f, .14f, -1.4f),
                        new Vec3(2.2f, .14f, 1.4f), new Vec3(6.8f, .14f, 1.4f));
                    RailAndLogisticsRendererV2.AddTrackMesh(builder, curve);
                    Capture("tool/rail-track");
                }

                // 2. Bus route
                {
                    builder.AddSimpleBox(new Vector3(0f, .06f, 0f), new Vector3(14f, .12f, 6.2f),
                        new Color32(72, 76, 82, 255), new Color32(84, 88, 95, 255));
                    builder.AddFlatQuad(-6.8f, 2.2f, 6.8f, 3.1f, .14f, new Color32(198, 196, 188, 255));
                    builder.AddFlatQuad(-6.8f, -3.1f, 6.8f, -2.2f, .14f, new Color32(198, 196, 188, 255));
                    builder.AddFlatQuad(-6.4f, -.42f, 6.4f, .42f, .16f, new Color32(28, 188, 176, 255));
                    // Bus body
                    builder.AddSimpleBox(new Vector3(-.6f, 1.15f, -.65f), new Vector3(4.6f, 1.8f, 1.65f),
                        new Color32(26, 152, 196, 255), new Color32(236, 242, 246, 255));
                    builder.AddSimpleBox(new Vector3(1.55f, 1.32f, -.65f), new Vector3(.45f, .9f, 1.52f),
                        new Color32(168, 224, 248, 255), new Color32(168, 224, 248, 255));
                    // Two bus stop signs
                    builder.AddCylinder(new Vector3(-4.2f, .14f, 2.55f), .12f, .12f, 2.2f, 8,
                        new Color32(214, 218, 222, 255), true, new Color32(28, 188, 176, 255));
                    builder.AddSimpleBox(new Vector3(-4.2f, 2.15f, 2.55f), new Vector3(1.1f, .7f, .2f),
                        new Color32(28, 188, 176, 255), new Color32(60, 216, 204, 255));
                    builder.AddCylinder(new Vector3(4.2f, .14f, 2.55f), .12f, .12f, 2.2f, 8,
                        new Color32(214, 218, 222, 255), true, new Color32(28, 188, 176, 255));
                    builder.AddSimpleBox(new Vector3(4.2f, 2.15f, 2.55f), new Vector3(1.1f, .7f, .2f),
                        new Color32(28, 188, 176, 255), new Color32(60, 216, 204, 255));
                    Capture("tool/bus-route");
                }

                // 3. Rail passenger route
                {
                    builder.AddSimpleBox(new Vector3(0f, .05f, 0f), new Vector3(15f, .1f, 5.4f),
                        new Color32(114, 110, 102, 255), new Color32(138, 134, 124, 255));
                    RailAndLogisticsRendererV2.AddTrackMesh(builder,
                        CubicBezier3D.Line(new Vec3(-7.2f, .12f, 0f), new Vec3(7.2f, .12f, 0f)));
                    builder.AddFlatQuad(-7.1f, 1.45f, 7.1f, 2.2f, .14f, new Color32(46, 134, 222, 255));
                    // Passenger train (2 cars)
                    builder.AddSimpleBox(new Vector3(-2.6f, 1.25f, 0f), new Vector3(4.8f, 1.85f, 1.75f),
                        new Color32(236, 240, 245, 255), new Color32(46, 134, 222, 255));
                    builder.AddSimpleBox(new Vector3(2.8f, 1.25f, 0f), new Vector3(4.8f, 1.85f, 1.75f),
                        new Color32(236, 240, 245, 255), new Color32(46, 134, 222, 255));
                    builder.AddSimpleBox(new Vector3(0.1f, 1.25f, 0f), new Vector3(10.4f, .45f, 1.82f),
                        new Color32(46, 134, 222, 255), new Color32(46, 134, 222, 255));
                    Capture("tool/rail-passenger-route");
                }

                // 4. Rail freight route
                {
                    builder.AddSimpleBox(new Vector3(0f, .05f, 0f), new Vector3(15f, .1f, 5.4f),
                        new Color32(114, 110, 102, 255), new Color32(138, 134, 124, 255));
                    RailAndLogisticsRendererV2.AddTrackMesh(builder,
                        CubicBezier3D.Line(new Vec3(-7.2f, .12f, 0f), new Vec3(7.2f, .12f, 0f)));
                    builder.AddFlatQuad(-7.1f, 1.45f, 7.1f, 2.2f, .14f, new Color32(228, 142, 38, 255));
                    // Locomotive + 2 container wagons
                    builder.AddSimpleBox(new Vector3(4.1f, 1.28f, 0f), new Vector3(3.4f, 1.95f, 1.8f),
                        new Color32(204, 72, 46, 255), new Color32(236, 152, 48, 255));
                    builder.AddSimpleBox(new Vector3(.1f, 1.15f, 0f), new Vector3(3.6f, 1.55f, 1.72f),
                        new Color32(36, 134, 148, 255), new Color32(52, 162, 176, 255));
                    builder.AddSimpleBox(new Vector3(-4.0f, 1.15f, 0f), new Vector3(3.6f, 1.55f, 1.72f),
                        new Color32(214, 162, 42, 255), new Color32(238, 190, 68, 255));
                    Capture("tool/rail-freight-route");
                }

                // 5. Metro route
                {
                    builder.AddSimpleBox(new Vector3(0f, .15f, 0f), new Vector3(14f, .3f, 7.6f),
                        new Color32(42, 48, 62, 255), new Color32(56, 64, 82, 255));
                    builder.AddFlatQuad(-6.6f, -1.9f, 6.6f, -1.15f, .34f, new Color32(172, 74, 214, 255));
                    builder.AddFlatQuad(-6.6f, 1.15f, 6.6f, 1.9f, .34f, new Color32(172, 74, 214, 255));
                    // Streamlined metro car + station nodes
                    builder.AddSimpleBox(new Vector3(0f, 1.2f, 0f), new Vector3(6.8f, 1.65f, 1.7f),
                        new Color32(226, 232, 240, 255), new Color32(172, 74, 214, 255));
                    builder.AddCylinder(new Vector3(-5.0f, .32f, 0f), .95f, .95f, .45f, 14,
                        new Color32(172, 74, 214, 255), true, new Color32(246, 248, 252, 255));
                    builder.AddCylinder(new Vector3(5.0f, .32f, 0f), .95f, .95f, .45f, 14,
                        new Color32(172, 74, 214, 255), true, new Color32(246, 248, 252, 255));
                    Capture("tool/metro-route");
                }

                // 6. Ferry route
                {
                    builder.AddSimpleBox(new Vector3(0f, .05f, 0f), new Vector3(14f, .1f, 10f),
                        new Color32(36, 98, 128, 255), new Color32(48, 124, 156, 255));
                    for (int i = -2; i <= 2; i++)
                        builder.AddFlatQuad(i * 2.4f - .75f, 1.6f, i * 2.4f + .75f, 2.35f, .14f,
                            new Color32(142, 234, 246, 255));
                    // Ferry hull & cabin
                    builder.AddSimpleBox(new Vector3(-.4f, .65f, -.8f), new Vector3(5.4f, .95f, 2.4f),
                        new Color32(236, 240, 244, 255), new Color32(44, 118, 192, 255));
                    builder.AddSimpleBox(new Vector3(-.1f, 1.55f, -.8f), new Vector3(3.2f, .9f, 1.8f),
                        new Color32(244, 248, 252, 255), new Color32(226, 122, 46, 255));
                    builder.AddCylinder(new Vector3(4.6f, .1f, 2.0f), .5f, .35f, 1.3f, 10,
                        new Color32(232, 112, 42, 255), true, new Color32(252, 224, 88, 255));
                    Capture("tool/ferry-route");
                }

                // 7. District tool
                {
                    builder.AddSimpleBox(new Vector3(0f, .06f, 0f), new Vector3(12.5f, .12f, 12.5f),
                        new Color32(92, 146, 86, 255), new Color32(114, 174, 104, 255));
                    // Glowing teal district perimeter border
                    var border = new Color32(38, 198, 184, 255);
                    builder.AddSimpleBox(new Vector3(0f, .35f, 5.4f), new Vector3(11.4f, .45f, .7f), border, border);
                    builder.AddSimpleBox(new Vector3(0f, .35f, -5.4f), new Vector3(11.4f, .45f, .7f), border, border);
                    builder.AddSimpleBox(new Vector3(5.4f, .35f, 0f), new Vector3(.7f, .45f, 11.4f), border, border);
                    builder.AddSimpleBox(new Vector3(-5.4f, .35f, 0f), new Vector3(.7f, .45f, 11.4f), border, border);
                    // Miniature neighborhood buildings inside
                    builder.AddSimpleBox(new Vector3(-2.4f, 1.25f, -2.2f), new Vector3(2.6f, 2.2f, 2.6f),
                        new Color32(226, 214, 194, 255), new Color32(198, 114, 84, 255));
                    builder.AddSimpleBox(new Vector3(2.2f, 1.85f, -1.8f), new Vector3(2.4f, 3.4f, 2.4f),
                        new Color32(194, 212, 228, 255), new Color32(124, 166, 204, 255));
                    builder.AddSimpleBox(new Vector3(-1.8f, 1.55f, 2.3f), new Vector3(2.8f, 2.8f, 2.2f),
                        new Color32(236, 226, 198, 255), new Color32(218, 168, 76, 255));
                    builder.AddSimpleBox(new Vector3(2.4f, 1.05f, 2.4f), new Vector3(2.2f, 1.8f, 2.2f),
                        new Color32(218, 206, 192, 255), new Color32(176, 98, 74, 255));
                    Capture("tool/district");
                }

                // 8. Power line
                {
                    builder.AddSimpleBox(new Vector3(0f, .06f, 0f), new Vector3(14f, .12f, 6.6f),
                        new Color32(96, 146, 84, 255), new Color32(118, 174, 102, 255));
                    var steel = new Color32(156, 168, 178, 255);
                    var steelTop = new Color32(198, 208, 218, 255);
                    foreach (float px in new[] { -4.4f, 4.4f })
                    {
                        builder.AddCylinder(new Vector3(px, .12f, 0f), .95f, .32f, 6.2f, 4, steel, true, steelTop);
                        builder.AddSimpleBox(new Vector3(px, 4.3f, 0f), new Vector3(.4f, .35f, 3.8f), steel, steelTop);
                        builder.AddSimpleBox(new Vector3(px, 5.5f, 0f), new Vector3(.35f, .3f, 2.8f), steel, steelTop);
                    }
                    var wire = new Color32(246, 204, 58, 255);
                    foreach (float wz in new[] { -1.5f, 0f, 1.5f })
                        builder.AddSimpleBox(new Vector3(0f, 4.35f, wz), new Vector3(8.8f, .16f, .16f), wire, wire);
                    Capture("tool/power-line");
                }

                // 9. Water pipe
                {
                    builder.AddSimpleBox(new Vector3(0f, .12f, 0f), new Vector3(12.6f, .24f, 12.6f),
                        new Color32(98, 78, 60, 255), new Color32(124, 98, 76, 255));
                    var water = new Color32(44, 146, 224, 255);
                    var waterHi = new Color32(98, 188, 248, 255);
                    var flange = new Color32(186, 198, 210, 255);
                    // Main horizontal blue water pipe + T branch
                    builder.AddSimpleBox(new Vector3(0f, 1.35f, -1.2f), new Vector3(11.4f, 1.5f, 1.5f), water, waterHi);
                    builder.AddSimpleBox(new Vector3(0f, 1.35f, 2.0f), new Vector3(1.5f, 1.5f, 6.4f), water, waterHi);
                    builder.AddSimpleBox(new Vector3(-3.6f, 1.35f, -1.2f), new Vector3(.55f, 2.05f, 2.05f), flange, flange);
                    builder.AddSimpleBox(new Vector3(3.6f, 1.35f, -1.2f), new Vector3(.55f, 2.05f, 2.05f), flange, flange);
                    builder.AddSimpleBox(new Vector3(0f, 1.35f, 3.2f), new Vector3(2.05f, 2.05f, .55f), flange, flange);
                    // Secondary parallel sewage pipe
                    builder.AddSimpleBox(new Vector3(0f, 1.05f, -3.7f), new Vector3(11.4f, 1.05f, 1.05f),
                        new Color32(142, 108, 64, 255), new Color32(174, 136, 86, 255));
                    Capture("tool/water-pipe");
                }

                // 9b. Raise terrain 3D
                {
                    var dirt = new Color32(138, 108, 78, 255);
                    var grass = new Color32(106, 174, 88, 255);
                    var peak = new Color32(138, 206, 114, 255);
                    builder.AddSimpleBox(new Vector3(0f, .55f, 0f), new Vector3(12f, 1.1f, 12f), dirt, grass);
                    builder.AddCylinder(new Vector3(0f, 1.1f, 0f), 4.6f, 2.8f, 1.7f, 12, dirt, true, grass);
                    builder.AddCylinder(new Vector3(0f, 2.8f, 0f), 2.8f, .9f, 1.6f, 12, grass, true, peak);
                    // Subtle upward chevron arrow above peak
                    var arrow = new Color32(252, 232, 92, 255);
                    builder.AddCylinder(new Vector3(0f, 4.65f, 0f), .38f, .38f, 1.15f, 8, arrow, true, arrow);
                    builder.AddCylinder(new Vector3(0f, 5.75f, 0f), 1.15f, .06f, 1.25f, 4, arrow, true, arrow);
                    Capture("tool/raise-terrain-3d");
                }

                // 9c. Lower terrain 3D
                {
                    var dirt = new Color32(134, 104, 76, 255);
                    var deepDirt = new Color32(104, 80, 58, 255);
                    var grass = new Color32(108, 176, 90, 255);
                    // Four raised rim walls around a sunken basin
                    builder.AddSimpleBox(new Vector3(0f, .6f, 0f), new Vector3(12f, 1.2f, 12f), deepDirt, deepDirt);
                    builder.AddSimpleBox(new Vector3(0f, 1.85f, -4.3f), new Vector3(12f, 1.5f, 3.4f), dirt, grass);
                    builder.AddSimpleBox(new Vector3(0f, 1.85f, 4.3f), new Vector3(12f, 1.5f, 3.4f), dirt, grass);
                    builder.AddSimpleBox(new Vector3(-4.3f, 1.85f, 0f), new Vector3(3.4f, 1.5f, 5.2f), dirt, grass);
                    builder.AddSimpleBox(new Vector3(4.3f, 1.85f, 0f), new Vector3(3.4f, 1.5f, 5.2f), dirt, grass);
                    // Downward chevron arrow pointing into the basin
                    var arrow = new Color32(246, 146, 78, 255);
                    builder.AddCylinder(new Vector3(0f, 3.35f, 0f), .38f, .38f, 1.15f, 8, arrow, true, arrow);
                    builder.AddCylinder(new Vector3(0f, 2.15f, 0f), .06f, 1.15f, 1.25f, 4, arrow, true, arrow);
                    Capture("tool/lower-terrain-3d");
                }

                // 9d. Level terrain 3D
                {
                    var dirt = new Color32(138, 108, 78, 255);
                    var grass = new Color32(110, 180, 92, 255);
                    var accent = new Color32(146, 214, 124, 255);
                    builder.AddSimpleBox(new Vector3(0f, 1.1f, 0f), new Vector3(12.2f, 2.2f, 12.2f), dirt, grass);
                    builder.AddSimpleBox(new Vector3(0f, 2.26f, 0f), new Vector3(9.6f, .14f, 9.6f), accent, accent);
                    // Clean horizontal leveling plane bar
                    var bar = new Color32(236, 244, 250, 255);
                    builder.AddSimpleBox(new Vector3(0f, 3.25f, 0f), new Vector3(8.4f, .32f, 1.1f), bar, bar);
                    Capture("tool/level-terrain-3d");
                }

                // 10. Slope terrain
                {
                    var dirt = new Color32(138, 108, 78, 255);
                    var grass = new Color32(106, 174, 88, 255);
                    const int steps = 8;
                    for (int i = 0; i < steps; i++)
                    {
                        float t = (i + .5f) / steps;
                        float h = .6f + t * 4.2f;
                        float x = -5.6f + t * 11.2f;
                        builder.AddSimpleBox(new Vector3(x, h * .5f, 0f), new Vector3(11.4f / steps + .06f, h, 9.6f),
                            dirt, grass);
                    }
                    Capture("tool/slope-terrain");
                }

                // 11. Soften terrain
                {
                    var dirt = new Color32(134, 106, 78, 255);
                    var grass = new Color32(114, 184, 96, 255);
                    builder.AddSimpleBox(new Vector3(0f, .55f, 0f), new Vector3(12f, 1.1f, 12f), dirt, grass);
                    builder.AddCylinder(new Vector3(-1.8f, 1.0f, -1.2f), 4.2f, 2.4f, 1.6f, 16, grass, true, grass);
                    builder.AddCylinder(new Vector3(-1.8f, 2.5f, -1.2f), 2.4f, .6f, .9f, 16, grass, true,
                        new Color32(134, 202, 114, 255));
                    builder.AddCylinder(new Vector3(2.4f, 1.0f, 1.8f), 3.4f, 1.7f, 1.2f, 16, grass, true,
                        new Color32(126, 194, 106, 255));
                    Capture("tool/soften-terrain");
                }

                // 12. Water source 3D (elevated mountain lake basin)
                {
                    var dirt = new Color32(134, 104, 76, 255);
                    var grass = new Color32(106, 174, 88, 255);
                    var water = new Color32(42, 146, 210, 255);
                    var waterTop = new Color32(82, 194, 242, 255);
                    var glow = new Color32(182, 244, 255, 255);
                    builder.AddSimpleBox(new Vector3(0f, .85f, 0f), new Vector3(12.2f, 1.7f, 12.2f), dirt, grass);
                    builder.AddSimpleBox(new Vector3(0f, 2.25f, -4.6f), new Vector3(12.2f, 1.2f, 3.0f), dirt, grass);
                    builder.AddSimpleBox(new Vector3(0f, 2.25f, 4.6f), new Vector3(12.2f, 1.2f, 3.0f), dirt, grass);
                    builder.AddSimpleBox(new Vector3(-4.6f, 2.25f, 0f), new Vector3(3.0f, 1.2f, 6.4f), dirt, grass);
                    builder.AddSimpleBox(new Vector3(4.6f, 2.25f, 0f), new Vector3(3.0f, 1.2f, 6.4f), dirt, grass);
                    builder.AddSimpleBox(new Vector3(0f, 2.15f, 0f), new Vector3(6.6f, .7f, 6.6f), water, waterTop);
                    builder.AddCylinder(new Vector3(0f, 2.55f, 0f), 1.05f, .35f, 1.55f, 12, waterTop, true, glow);
                    Capture("tool/water-source-3d");
                }
            }

            void CaptureRoadToolDioramas()
            {
                stageRenderer.enabled = false;
                camera.transform.rotation = Quaternion.LookRotation(new Vector3(-.46f, -1.45f, -1f), Vector3.up);

                CaptureRoadScene("tool/road-street", new Bounds(new Vector3(64f, 1.5f, 64f), new Vector3(54f, 6f, 30f)),
                    (network, map) =>
                    {
                        var a = new Vec3(36, 0, 56);
                        var b = new Vec3(92, 0, 72);
                        var curve = new CubicBezier3D(a, new Vec3(56, 0, 54), new Vec3(72, 0, 74), b);
                        byte flags = RoadProfile.EncodeLaneFlags(0, 2, true);
                        network.AddEdge(network.AddNode(a), network.AddNode(b), curve, RoadKind.Street,
                            RoadElevationMode.Ground, flags);
                    });

                CaptureRoadScene("tool/road-oneway", new Bounds(new Vector3(64f, 1.5f, 64f), new Vector3(54f, 6f, 30f)),
                    (network, map) =>
                    {
                        var a = new Vec3(36, 0, 60);
                        var b = new Vec3(92, 0, 68);
                        var curve = new CubicBezier3D(a, new Vec3(54, 0, 58), new Vec3(74, 0, 70), b);
                        byte flags = RoadProfile.EncodeLaneFlags(0, 2, false);
                        network.AddEdge(network.AddNode(a), network.AddNode(b), curve, RoadKind.OneWay,
                            RoadElevationMode.Ground, flags);
                    });

                CaptureRoadScene("tool/road-highway", new Bounds(new Vector3(64f, 1.5f, 64f), new Vector3(64f, 6f, 36f)),
                    (network, map) =>
                    {
                        var a = new Vec3(30, 0, 56);
                        var b = new Vec3(98, 0, 72);
                        var curve = new CubicBezier3D(a, new Vec3(54, 0, 54), new Vec3(74, 0, 74), b);
                        byte flags = RoadProfile.EncodeLaneFlags(0, 4, false);
                        network.AddEdge(network.AddNode(a), network.AddNode(b), curve, RoadKind.Highway,
                            RoadElevationMode.Ground, flags);
                    });

                CaptureRoadScene("tool/road-pedestrian", new Bounds(new Vector3(64f, 1.5f, 64f), new Vector3(54f, 6f, 30f)),
                    (network, map) =>
                    {
                        var a = new Vec3(36, 0, 56);
                        var b = new Vec3(92, 0, 72);
                        var curve = new CubicBezier3D(a, new Vec3(56, 0, 54), new Vec3(72, 0, 74), b);
                        byte flags = RoadProfile.EncodeLaneFlags(0, 0, true, widePedestrian: true);
                        network.AddEdge(network.AddNode(a), network.AddNode(b), curve, RoadKind.Pedestrian,
                            RoadElevationMode.Ground, flags);
                    });

                CaptureRoadScene("tool/road-roundabout", new Bounds(new Vector3(64f, 1.5f, 64f), new Vector3(72f, 6f, 72f)),
                    (network, map) =>
                    {
                        var center = network.AddNode(new Vec3(64, 0, 64));
                        var arms = new[] { new Vec3(24, 0, 64), new Vec3(104, 0, 64), new Vec3(64, 0, 24), new Vec3(64, 0, 104) };
                        foreach (var pt in arms)
                            network.AddEdge(center, network.AddNode(pt), CubicBezier3D.Line(new Vec3(64, 0, 64), pt), RoadKind.Street);
                        if (!RoadBuilderV2.TryConvertJunctionToRoundabout(network, map, center, 16f, out _, out var failure))
                            throw new InvalidOperationException($"V2 card roundabout: {failure}");
                    });
            }

            void CaptureRoadScene(string key, Bounds bounds, Action<RoadNetworkV2, ContinuousHeightmap> build)
            {
                var map = new ContinuousHeightmap(33, 4);
                var network = new RoadNetworkV2(128);
                build(network, map);
                var ribbonRoot = new GameObject("BuildCardRoad_" + key);
                using var ribbon = new RoadRibbonRenderer(ribbonRoot.transform, network, map,
                    _vertexColorMat, _vertexColorMat, _waterMat, _waterMat, roadsOnly: true);
                try
                {
                    CaptureMesh(key, bounds, () =>
                    {
                        ribbon.Refresh(camera, int.MaxValue);
                        foreach (var filter in ribbonRoot.GetComponentsInChildren<MeshFilter>())
                            filter.gameObject.layer = stage.layer;
                    });
                }
                finally { Destroy(ribbonRoot); }
            }

            void CaptureDiamond()
            {
                var map = new ContinuousHeightmap(65, 4);
                var network = new RoadNetworkV2(256);
                var a = new Vec3(8, 0, 128);
                var b = new Vec3(248, 0, 128);
                var highway = network.AddEdge(network.AddNode(a), network.AddNode(b), CubicBezier3D.Line(a, b),
                    RoadKind.Highway);
                if (!RoadBuilderV2.TryPlaceDiamondInterchange(network, map, highway, .5f, 70, RoadKind.Street,
                    out _, out var failure))
                    throw new InvalidOperationException($"V2 card interchange: {failure}");

                var ribbonRoot = new GameObject("Build card interchange");
                using var ribbon = new RoadRibbonRenderer(ribbonRoot.transform, network, map,
                    _vertexColorMat, _vertexColorMat, _waterMat, _waterMat, roadsOnly: true);
                camera.transform.rotation = Quaternion.LookRotation(new Vector3(-.42f, -1.5f, -1f), Vector3.up);
                stageRenderer.enabled = false;
                try
                {
                    var bounds = new Bounds(new Vector3(128, 3, 128), new Vector3(240, 10, 152));
                    CaptureMesh("tool/diamond-interchange", bounds, () =>
                    {
                        ribbon.Refresh(camera, int.MaxValue);
                        foreach (var filter in ribbonRoot.GetComponentsInChildren<MeshFilter>())
                            filter.gameObject.layer = stage.layer;
                    });
                }
                finally { Destroy(ribbonRoot); }
            }

            void ValidateRailStationGeometry(BuildingModel model, int triangleLimit)
            {
                float half = BuildingRules.RailPlatformLength(model) * .5f;
                float minPaint = float.PositiveInfinity, maxPaint = float.NegativeInfinity;
                int paintVertexCount = 0;
                Color32 yellow = BuildingMeshFactory.PlatformYellow;
                for (int i = 0; i < builder.VertexCount; i++)
                {
                    var vertex = builder.VertexAt(i);
                    if (!float.IsFinite(vertex.x) || !float.IsFinite(vertex.y) || !float.IsFinite(vertex.z))
                        throw new InvalidOperationException($"Non-finite railway platform vertex for {model}.");
                    var color = builder.VertexColorAt(i);
                    if (color.r != yellow.r || color.g != yellow.g || color.b != yellow.b || color.a != yellow.a) continue;
                    minPaint = Mathf.Min(minPaint, vertex.x);
                    maxPaint = Mathf.Max(maxPaint, vertex.x);
                    paintVertexCount++;
                }
                for (int i = 0; i < builder.TriangleCount; i++)
                {
                    builder.GetTriangle(i, out var a, out var b, out var c);
                    if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-12f)
                        throw new InvalidOperationException($"Degenerate railway platform triangle for {model}.");
                }
                int expectedPaintVertices = model == BuildingModel.LargeRailStation ? 8 : 4;
                if (paintVertexCount != expectedPaintVertices || Mathf.Abs(minPaint + half) > .001f ||
                    Mathf.Abs(maxPaint - half) > .001f || builder.TriangleCount > triangleLimit)
                    throw new InvalidOperationException($"Unexpected railway platform bounds or complexity for {model}.");
            }

            void AddCardTracks(MeshBuilder destination, float half, float trackA, float trackB)
            {
                RailAndLogisticsRendererV2.AddTrackMesh(destination,
                    CubicBezier3D.Line(new Vec3(-half, .07f, trackA), new Vec3(half, .07f, trackA)));
                if (!float.IsNaN(trackB))
                    RailAndLogisticsRendererV2.AddTrackMesh(destination,
                        CubicBezier3D.Line(new Vec3(-half, .07f, trackB), new Vec3(half, .07f, trackB)));
            }

            void Capture(string key)
            {
                builder.ApplyTo(mesh);
                builder.Clear();
                CaptureMesh(key);
            }

            void CaptureMesh(string key, Bounds? customBounds = null, Action prepare = null)
            {
                if (customBounds == null && mesh.vertexCount == 0) throw new InvalidOperationException($"Empty build-card mesh: {key}.");
                Vector3 right = camera.transform.right, up = camera.transform.up, forward = camera.transform.forward;
                if (customBounds == null)
                {
                    Vector3[] vertices = mesh.vertices;
                    float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
                    float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
                    float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        Vector3 v = vertices[i];
                        float px = Vector3.Dot(v, right);
                        float py = Vector3.Dot(v, up);
                        float pz = Vector3.Dot(v, forward);
                        if (px < minX) minX = px;
                        if (px > maxX) maxX = px;
                        if (py < minY) minY = py;
                        if (py > maxY) maxY = py;
                        if (pz < minZ) minZ = pz;
                        if (pz > maxZ) maxZ = pz;
                    }
                    float spanX = maxX - minX;
                    float spanY = maxY - minY;
                    float spanZ = maxZ - minZ;
                    float margin = Mathf.Max(spanX, spanY) >= 48f ? 1.08f : 1.12f;
                    camera.orthographicSize = Mathf.Max(0.5f, Mathf.Max(spanX, spanY) * 0.5f * margin);
                    Vector3 visualCenter = right * ((minX + maxX) * 0.5f)
                        + up * ((minY + maxY) * 0.5f)
                        + forward * ((minZ + maxZ) * 0.5f);
                    float distance = spanZ + 12f;
                    camera.transform.position = visualCenter - forward * distance;
                    camera.nearClipPlane = 0.1f;
                    camera.farClipPlane = distance + spanZ + 12f;
                }
                else
                {
                    Bounds bounds = customBounds.Value;
                    Vector3 e = bounds.extents;
                    float halfWidth = Mathf.Abs(right.x) * e.x + Mathf.Abs(right.y) * e.y + Mathf.Abs(right.z) * e.z;
                    float halfHeight = Mathf.Abs(up.x) * e.x + Mathf.Abs(up.y) * e.y + Mathf.Abs(up.z) * e.z;
                    camera.orthographicSize = Mathf.Max(halfWidth, halfHeight) * 1.14f;
                    float distance = e.magnitude * 2f + 8f;
                    camera.transform.position = bounds.center - forward * distance;
                    camera.nearClipPlane = 0.1f;
                    camera.farClipPlane = distance + e.magnitude + 4f;
                }

                prepare?.Invoke();
                camera.Render();
                RenderTexture.active = target;
                tile.ReadPixels(new Rect(0, 0, tileSize, tileSize), 0, 0, false);
                Color32[] pixels = tile.GetPixels32();
                if (Array.FindIndex(pixels, pixel => pixel.a > 0) < 0)
                    throw new InvalidOperationException($"No visible pixels for {key}.");

                int slot = entries.Count % pageCapacity;
                int x = (slot % columns) * BuildArtTile + BuildArtPadding;
                int y = BuildArtPageSize - ((slot / columns) + 1) * BuildArtTile + BuildArtPadding;
                atlas.SetPixels32(x, y, tileSize, tileSize, pixels);
                entries.Add(new BuildArtEntry { key = key, page = pages, x = x, y = y, width = tileSize, height = tileSize });
                if (entries.Count % pageCapacity == 0)
                {
                    SavePage();
                    atlas.SetPixels32(clearPage);
                }
            }

            void SavePage()
            {
                atlas.Apply(false);
                File.WriteAllBytes(Path.Combine(_previewOutput, $"build-card-art-{pages}.png"), atlas.EncodeToPNG());
                pages++;
            }
        }
    }
}
#endif
