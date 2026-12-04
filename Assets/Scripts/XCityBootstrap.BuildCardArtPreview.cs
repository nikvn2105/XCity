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
                    if (model == BuildingModel.RailStation)
                    {
                        cell.RailStationFacing = RoadConnections.North;
                        cell.RailStationLayout = 1;
                    }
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
                        cell.RailStationLayout = 2;
                        BuildNamed(cell);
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

            void BuildNamed(BuildingVisual cell)
            {
                BuildingFootprint footprint = BuildingCatalog.Footprint(cell.Model);
                if (cell.Type == CellType.School)
                    BuildingMeshFactory.BuildSchoolCampus(builder, cell, Vector3.zero, 0,
                        footprint.Width * CellSize, footprint.Depth * CellSize, detailed: true);
                else if (BuildingRules.IsMarinePort(cell.Model))
                {
                    BuildingMeshFactory.BuildMarinePort(builder, cell.Model, Vector3.zero, 0, CellSize, detail: true);
                    float halfWidth = footprint.Width * CellSize * .5f;
                    float quay = footprint.Depth * CellSize * .5f;
                    builder.AddFlatQuad(-halfWidth, quay, halfWidth, quay + 4f,
                        WaterSurface.SeaLevel - .05f, new Color32(55, 120, 143, 255));
                }
                else if (BuildingRules.IsFarm(cell.Model) || BuildingRules.IsFarmFreightBuilding(cell.Model))
                    BuildingMeshFactory.BuildFarmBuilding(builder, cell.Model, Vector3.zero, 0, detail: true);
                else
                {
                    BuildingMeshFactory.Build(builder, 0, 0, cell, 0, Vector3.zero);
                    if (cell.Model == BuildingModel.RailStation)
                        AddCardTracks(builder);
                }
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

            void AddCardTracks(MeshBuilder destination)
            {
                for (int row = 0; row < 2; row++)
                {
                    float z = row * CellSize;
                    float half = CellSize * 1.5f;
                    RailAndLogisticsRendererV2.AddTrackMesh(destination,
                        CubicBezier3D.Line(new Vec3(-half, .07f, z), new Vec3(half, .07f, z)));
                }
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
                Bounds bounds = customBounds ?? mesh.bounds;
                Vector3 e = bounds.extents;
                Vector3 right = camera.transform.right, up = camera.transform.up;
                float halfWidth = Mathf.Abs(right.x) * e.x + Mathf.Abs(right.y) * e.y + Mathf.Abs(right.z) * e.z;
                float halfHeight = Mathf.Abs(up.x) * e.x + Mathf.Abs(up.y) * e.y + Mathf.Abs(up.z) * e.z;
                camera.orthographicSize = Mathf.Max(halfWidth, halfHeight) * 1.14f;
                float distance = e.magnitude * 2f + 8f;
                camera.transform.position = bounds.center - camera.transform.forward * distance;
                camera.farClipPlane = distance + e.magnitude + 4f;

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
