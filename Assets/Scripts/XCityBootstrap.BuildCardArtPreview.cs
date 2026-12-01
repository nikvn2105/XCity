using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const int BuildArtPageSize = 2048;
        private const int BuildArtTile = 160;
        private const int BuildArtPadding = 2;

        [Serializable]
        private sealed class BuildArtIndex
        {
            public int version = 1;
            public int pageSize = BuildArtPageSize;
            public int tileSize = BuildArtTile;
            public int pages;
            public BuildArtEntry[] entries;
        }

        [Serializable]
        private struct BuildArtEntry
        {
            public string key;
            public int page, x, y, width, height;
        }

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
                    var cell = new CityCell { Type = info.Type, Model = model, Level = 1, Height = info.Height };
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
                        if (size > 1 && !CitySimulation.IsZoneLotSize(type, density, size)) continue;
                        int count = size == 1 ? variants : BuildingStyleCatalog.ZoneLotStyleCount(type, size);
                        var cell = CitySimulation.ZoneLotModel(type, density);
                        for (int style = 0; style < count; style++)
                        {
                            if (size == 1)
                                BuildingStyleCatalog.Build(builder, cell, density, style, detailed: true);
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

                BuildDiamondPreview(out var diamond);
                _cityRenderer.BuildCardDiamond(mesh, diamond);
                stageRenderer.sharedMaterial = _vertexColorMat;
                camera.transform.rotation = Quaternion.LookRotation(new Vector3(-.42f, -1.5f, -1f), Vector3.up);
                CaptureMesh("tool/diamond-interchange");

                if (entries.Count % pageCapacity != 0) SavePage();
                var index = new BuildArtIndex { pages = pages, entries = entries.ToArray() };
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

            void BuildNamed(CityCell cell)
            {
                BuildingFootprint footprint = BuildingCatalog.Footprint(cell.Model);
                if (cell.Type == CellType.School)
                    BuildingMeshFactory.BuildSchoolCampus(builder, cell, Vector3.zero, 0,
                        footprint.Width * CellSize, footprint.Depth * CellSize, detailed: true);
                else if (CitySimulation.IsMarinePort(cell.Model))
                {
                    BuildingMeshFactory.BuildMarinePort(builder, cell.Model, Vector3.zero, 0, CellSize, detail: true);
                    float halfWidth = footprint.Width * CellSize * .5f;
                    float quay = footprint.Depth * CellSize * .5f;
                    builder.AddFlatQuad(-halfWidth, quay, halfWidth, quay + 4f,
                        BridgeProfile.WaterSurface - .05f, new Color32(55, 120, 143, 255));
                }
                else if (CitySimulation.IsFarm(cell.Model) || cell.Model == BuildingModel.FarmWarehouse)
                    BuildingMeshFactory.BuildFarmBuilding(builder, cell.Model, Vector3.zero, 0, detail: true);
                else
                {
                    BuildingMeshFactory.Build(builder, 0, 0, cell, 0, Vector3.zero);
                    if (cell.Model == BuildingModel.RailStation)
                        _cityRenderer.AddBuildCardTracks(builder);
                }
            }

            void Capture(string key)
            {
                builder.ApplyTo(mesh);
                builder.Clear();
                CaptureMesh(key);
            }

            void CaptureMesh(string key)
            {
                if (mesh.vertexCount == 0) throw new InvalidOperationException($"Empty build-card mesh: {key}.");
                Bounds bounds = mesh.bounds;
                Vector3 e = bounds.extents;
                Vector3 right = camera.transform.right, up = camera.transform.up;
                float halfWidth = Mathf.Abs(right.x) * e.x + Mathf.Abs(right.y) * e.y + Mathf.Abs(right.z) * e.z;
                float halfHeight = Mathf.Abs(up.x) * e.x + Mathf.Abs(up.y) * e.y + Mathf.Abs(up.z) * e.z;
                camera.orthographicSize = Mathf.Max(halfWidth, halfHeight) * 1.14f;
                float distance = e.magnitude * 2f + 8f;
                camera.transform.position = bounds.center - camera.transform.forward * distance;
                camera.farClipPlane = distance + e.magnitude + 4f;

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
