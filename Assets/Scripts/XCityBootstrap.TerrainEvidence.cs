#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static bool TerrainEvidencePreview => HasTerrainArg("-xcityTerrainEvidence");
        private Vector2Int _terrainEvidenceSite;

        private static bool HasTerrainArg(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;

        private CitySimulation PrepareTerrainEvidenceCity(CitySimulation city)
        {
            city.Sandbox = true;
            _terrainEvidenceSite = FindTerrainEvidenceSite(city);
            int x = _terrainEvidenceSite.x, z = _terrainEvidenceSite.y;
            city.TryTerraform(Rectangle(x - 12, z - 7, 26, 15), TerrainTool.Level, 0);
            CheckReview(city.TryTerraform(Rectangle(x + 2, z - 4, 10, 9), TerrainTool.Level, 1),
                "could not form the terrain evidence hillside");

            var road = TerrainEvidenceRoad();
            CheckReview(city.TryBuildSegment(road, out _), "could not place the evidence road on the slope");
            CheckReview(WorldTerrain.IsSlope(x + 2, z), "the evidence road must cross a slope");
            CheckReview(city.TrySetCell(x + 6, z - 2, CellType.PowerPlant, BuildingModel.DieselPlant),
                "could not place the evidence building");

            string[] args = Environment.GetCommandLineArgs();
            int save = Array.IndexOf(args, "-xcityTerrainSave");
            if (save < 0) return city;
            CheckReview(save + 1 < args.Length, "missing terrain save path");
            string baseline = args[save + 1];
            var before = JsonUtility.FromJson<CitySnapshot>(File.ReadAllText(Path.Combine(baseline, "city.json")));
            var loaded = ReadTerrainSlot(Path.Combine(baseline, "save"), before);
            string resave = Path.Combine(_previewOutput, "roundtrip-save");
            WriteTerrainSlot(resave, loaded);
            loaded = ReadTerrainSlot(resave, before);
            Debug.Log("XCITY_TERRAIN_SAVE old=pass resave=pass roads=pass buildings=pass tiers=pass");
            return loaded;
        }

        private static CitySave TerrainSlot(string folder) =>
            new CitySave(folder, JsonUtility.ToJson, JsonUtility.FromJson, tick => (int)GameClock.DayAt(tick),
                message => Debug.LogWarning(message));

        private static void WriteTerrainSlot(string folder, CitySimulation city) =>
            CheckReview(TerrainSlot(folder).Write(3, "Terrain evidence", city), "could not write terrain evidence save slot");

        private static CitySimulation ReadTerrainSlot(string folder, CitySnapshot snapshot)
        {
            CheckReview(TerrainSlot(folder).TryLoad(3, out var city, out var summary) && summary != null &&
                city.DroppedCellsOnLoad == 0,
                "could not load the terrain evidence save");
            var actual = city.CreateSnapshot();
            CheckReview(snapshot.cellIndices.OrderBy(i => i).SequenceEqual(actual.cellIndices.OrderBy(i => i)) &&
                snapshot.roadSegments.SequenceEqual(actual.roadSegments) &&
                snapshot.terrainIndices.Zip(snapshot.terrainTiers, (index, tier) => (index, tier))
                    .OrderBy(item => item.index).SequenceEqual(actual.terrainIndices.Zip(actual.terrainTiers,
                        (index, tier) => (index, tier)).OrderBy(item => item.index)), "save changed roads, lots or terrain");
            var expectedCells = snapshot.cellIndices.Zip(snapshot.cells, (index, cell) => (index, cell));
            foreach (var (index, expected) in expectedCells)
            {
                var current = city.GetCell(index / GridSize, index % GridSize);
                CheckReview(current.Type == expected.Type && current.Model == expected.Model &&
                    current.LotTurns == expected.LotTurns, $"save changed cell {index}");
            }
            return city;
        }

        private static Vector2Int FindTerrainEvidenceSite(CitySimulation city)
        {
            var (startX, startZ) = WorldTerrain.Start;
            for (int range = 1; range <= 8; range++)
            for (int dx = -range; dx <= range; dx++)
            for (int dz = -range; dz <= range; dz++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != range) continue;
                int x = (startX / ChunkRenderScheduler.Size + dx) * ChunkRenderScheduler.Size;
                int z = startZ + dz * ChunkRenderScheduler.Size;
                if (Rectangle(x - 13, z - 8, 28, 17).All(p =>
                    WorldTerrain.IsLand(p.X, p.Z) &&
                    city.GetCell(p.X, p.Z).Type == CellType.Empty && city.ElevatedHighwayAt(p.X, p.Z) == 0))
                    return new Vector2Int(x, z);
            }
            throw new InvalidOperationException("No clear terrain evidence site near the start area.");
        }

        private static IEnumerable<(int X, int Z)> Rectangle(int x, int z, int width, int depth)
        {
            for (int a = x; a < x + width; a++)
            for (int b = z; b < z + depth; b++)
                yield return (a, b);
        }

        private RoadSegment TerrainEvidenceRoad()
        {
            int x = _terrainEvidenceSite.x, z = _terrainEvidenceSite.y;
            return RoadSegment.FromBend(new RoadPoint(x - 2.4f, z + .42f), new RoadPoint(x + 10.6f, z + 1.37f),
                RoadType.Street, 1.6f);
        }

        private IEnumerator CaptureTerrainEvidence()
        {
            Application.runInBackground = true;
            _simSpeed = 0f;
            yield return null;
            try
            {
                _graphicsLevel = 3;
                ApplyDisplaySettings();
                _weatherPreview = WeatherKind.Sunny;
                _dayNight.SetMode(LightingMode.Day);
                SyncWeatherAndClock();
                Shader.SetGlobalFloat("_XCityTime", 12.5f);
                Time.timeScale = 0f; // freeze sway on both revisions

                int x = _terrainEvidenceSite.x, z = _terrainEvidenceSite.y;
                var meadow = CenterAt(x - 9, z + 4);
                var construction = CenterAt(x + 4, z);
                var hill = FindHill();
                Vector3 river = default, coast = default;
                float riverYaw = 35f, coastYaw = 35f;
                foreach (var deck in _city.ElevatedHighways.Values)
                {
                    foreach (int tile in deck.Geometry.Tiles.Keys)
                    {
                        if (WorldTerrain.WaterKind(tile / GridSize, tile % GridSize) != WaterKind.River) continue;
                        river = new Vector3((tile / GridSize + .5f) * CellSize, deck.Datum, (tile % GridSize + .5f) * CellSize);
                        break;
                    }
                    if (river != default) break;
                }
                foreach (var gate in _city.MapGates.Values)
                {
                    var deck = _city.ElevatedHighways[gate.Segment];
                    bool first = (deck.Geometry.Offset(0f, 0f, out _) - gate.Position).LengthSquared < 1e-6f;
                    var p = deck.Geometry.Offset(first ? .45f : .55f, 0f, out var tangent);
                    if (!first) tangent *= -1f;
                    coast = new Vector3(p.X * CellSize, deck.Datum, p.Z * CellSize);
                    coastYaw = Mathf.Atan2(tangent.X, tangent.Z) * Mathf.Rad2Deg + 150f;
                    break;
                }
                CheckReview(river != default && coast != default, "terrain seed needs both river and coastal crossings");

                File.WriteAllText(Path.Combine(_previewOutput, "city.json"), JsonUtility.ToJson(_city.CreateSnapshot()));
                WriteTerrainSlot(Path.Combine(_previewOutput, "save"), _city);
                using var capture = new StarterPreviewCapture(_cam);
                var positions = new List<string> { "shot,x,y,z,distance,pitch,yaw" };
                Pair("meadow", meadow, 34f);
                Pair("slope", hill, 20f);
                Pair("river", river, riverYaw);
                Pair("coast", coast, coastYaw);
                Pair("construction", construction, 155f);

                VerifyTerrainGhost(construction, capture, positions);

                var terrain = CenterAt(x - 8, z - 3);
                int before = _city.TerrainVersion;
                var edits = Rectangle(x - 10, z - 5, 6, 5).ToArray(); // straddles the preceding chunk boundary
                var plan = new TerraformPlan();
                _city.QuoteTerraform(edits, TerrainTool.Raise, null, plan);
                float original = WorldTerrain.SurfaceY(x - 8, z - 3);
                float proposed = plan.SurfaceAt(x - 8, z - 3).Sample(.5f, .5f);
                CheckReview(_city.ApplyTerraform(plan) && _city.TerrainVersion == before + 1 &&
                    Mathf.Approximately(WorldTerrain.SurfaceY(x - 8, z - 3), proposed) && proposed > original,
                    "terrain evidence preview did not match application");
                Pair("terraform", terrain, 36f);
                CheckReview(_city.TryUndoBuild() && Mathf.Approximately(WorldTerrain.SurfaceY(x - 8, z - 3), original),
                    "terrain evidence undo did not restore height");

                if (HasTerrainArg("-xcityTerrainVideo"))
                {
                    string frames = Path.Combine(_previewOutput, "zoom");
                    Directory.CreateDirectory(frames);
                    for (int i = 0; i < 48; i++)
                    {
                        float t = i / 47f, zoom = Mathf.Sin(t * Mathf.PI);
                        Frame(meadow + new Vector3(t * 88f - 24f, 0f, -t * 23f), 14f + zoom * 278f,
                            32f + zoom * 44f, 34f + t * 42f, bulk: false);
                        _cityRenderer.UpdateFades(1f / 12f, 0.25f);
                        _buildingRenderer.UpdateFades(1f / 12f, 0.25f);
                        capture.Write(Path.Combine(frames, $"frame-{i:000}.png"));
                    }
                }

                File.WriteAllLines(Path.Combine(_previewOutput, "camera.csv"), positions);
                Debug.Log($"XCITY_TERRAIN_EVIDENCE {Screen.width}x{Screen.height} scenes=6 apply=match undo=pass");
                Application.Quit();

                void Pair(string name, Vector3 target, float yaw)
                {
                    Shot(name + "-near", target, 13f, 23f, yaw);
                    Shot(name + "-wide", target, 255f, 72f, yaw);
                }

                void Shot(string name, Vector3 target, float distance, float pitch, float yaw)
                {
                    Frame(target, distance, pitch, yaw);
                    positions.Add(FormattableString.Invariant($"{name},{target.x},{target.y},{target.z},{distance},{pitch},{yaw}"));
                    capture.Write(Path.Combine(_previewOutput, name + ".png"));
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Application.Quit(1);
            }
        }

        private void VerifyTerrainGhost(Vector3 target, StarterPreviewCapture capture, List<string> positions)
        {
            var segment = TerrainEvidenceRoad();
            EnsureConstructionGhost();
            _activeTool = BuildTool.Road;
            _activeRoadType = RoadType.Street;
            _roadAnchor = _terrainEvidenceSite + new Vector2Int(-3, 0);
            _curvePreviewEnd = _terrainEvidenceSite + new Vector2Int(10, 1);
            _streetAnchor = new RoadPoint(segment.ax, segment.az);
            _streetEnd = new RoadPoint(segment.bx, segment.bz);
            _roadBendAmount = 1.6f;
            ShowConstructionDirections(true);

            float maxError = 0f;
            int checkedVertices = 0;
            Color32 valid = UiTheme.Valid;
            var vertices = _constructionGhostMesh.vertices;
            var colors = _constructionGhostMesh.colors32;
            for (int i = 0; i < vertices.Length; i++)
            {
                if (colors[i].r != valid.r || colors[i].g != valid.g || colors[i].b != valid.b) continue;
                Vector3 point = vertices[i];
                float terrain = WorldTerrain.SurfaceY(point.x, point.z, CellSize);
                maxError = Mathf.Max(maxError, Mathf.Abs(point.y - .32f - terrain));
                checkedVertices++;
            }
            CheckReview(checkedVertices > 0, "the road construction ghost has no terrain samples");
            if (HasTerrainArg("-xcityTerrainSave"))
                CheckReview(maxError < .001f, "road ghost disagrees with the built road height sampler");
            Debug.Log(FormattableString.Invariant($"XCITY_TERRAIN_GHOST samples={checkedVertices} maxError={maxError:F4}"));
            Frame(target, 28f, 42f, 155f);
            positions.Add(FormattableString.Invariant($"construction-ghost,{target.x},{target.y},{target.z},28,42,155"));
            capture.Write(Path.Combine(_previewOutput, "construction-ghost.png"));
            _constructionGhostRenderer.enabled = false;
        }

        private static Vector3 CenterAt(int x, int z) =>
            new Vector3((x + .5f) * CellSize, WorldTerrain.SurfaceY(x, z) + .4f, (z + .5f) * CellSize);

        private Vector3 FindHill()
        {
            var (sx, sz) = WorldTerrain.Start;
            float steepest = 0f;
            Vector3 center = default;
            for (int x = Math.Max(1, sx - 92); x < Math.Min(GridSize - 1, sx + 92); x++)
            for (int z = Math.Max(1, sz - 92); z < Math.Min(GridSize - 1, sz + 92); z++)
            {
                if (!WorldTerrain.IsLand(x, z) || WorldTerrain.Tier(x, z) < 1) continue;
                float rise = WorldTerrain.SlopeRise(x, z);
                if (rise <= steepest) continue;
                steepest = rise;
                center = CenterAt(x, z);
            }
            CheckReview(steepest > .5f, "terrain seed lacks a hillside");
            return center;
        }

        private void Frame(Vector3 center, float distance, float pitch, float yaw, bool bulk = true)
        {
            _camTarget = center;
            _camDistance = distance;
            _camPitch = pitch;
            _camYaw = yaw;
            UpdateCameraTransform();
            RefreshSceneDetail(bulk ? int.MaxValue : 32);
            _cityRenderer.RebuildDirtyChunks(bulk ? int.MaxValue : 32);
            _buildingRenderer.RebuildDirtyChunks(bulk ? int.MaxValue : 32);
        }
    }
}
#endif
