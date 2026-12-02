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
            if (HasTerrainArg("-xcityFlatTriangle"))
            {
                CheckReview(city.TryTerraform(Rectangle(x - 12, z - 8, 26, 17), TerrainTool.Level, 0),
                    "could not flatten the triangle site");
                CheckReview(!WorldTerrain.IsSlope(x + 4, z - 7), "the right angle must be on flat land");
            }
            else
            {
                city.TryTerraform(Rectangle(x - 12, z - 7, 26, 15), TerrainTool.Level, 0);
                CheckReview(city.TryTerraform(Rectangle(x + 2, z - 4, 10, 9), TerrainTool.Level, 1),
                    "could not form the terrain evidence hillside");
            }

            if (HasTerrainArg("-xcityTriangleRoad"))
            {
                var a = new RoadPoint(x - 9.6f, z - 6.6f);
                var b = new RoadPoint(x + 4.4f, z - 6.6f);
                var c = new RoadPoint(x + 4.4f, z + 7.4f);
                CheckReview(city.TryBuildSliderRoad(Side(a, b)) && city.TryBuildSliderRoad(Side(b, c)) &&
                    city.TryBuildSliderRoad(Side(c, a)), "could not close the triangle road");
                CheckReview(city.RoadCurves.TryGetStreetCorner(x + 4, z + 7, out _) &&
                    city.RoadCurves.TryGetStreetCorner(x - 10, z - 7, out _), "triangle must use geometric joins at both acute corners");
                bool squareCorner = city.RoadCurves.TryGetStreetCorner(x + 4, z - 7, out var square);
                CheckReview(squareCorner == HasTerrainArg("-xcityRequireRightAngleCorner") &&
                    (!squareCorner || (square.Point - b).LengthSquared < 1e-6f), "right-angle road uses the wrong joint");
                Debug.Log($"XCITY_TRIANGLE junction={city.RoadCurves.IsJunction(x + 4, z + 7)} " +
                    $"diagonalApproachJunction={city.RoadCurves.IsJunction(x + 3, z + 7)} rightAngle={squareCorner}");
                return city;

                static RoadSegment Side(RoadPoint start, RoadPoint end) =>
                    RoadSegment.FromBend(start, end, RoadType.Street, 0f);
            }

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

                if (HasTerrainArg("-xcityTriangleRoad"))
                {
                    int siteX = _terrainEvidenceSite.x, siteZ = _terrainEvidenceSite.y;
                    using var triangleCapture = new StarterPreviewCapture(_cam);
                    Frame(CenterAt(siteX - 2, siteZ), 83f, 61f, 193f);
                    triangleCapture.Write(Path.Combine(_previewOutput, "triangle.png"));
                    Vector3 rightAngle = new Vector3((siteX + 4.4f) * CellSize, 0f, (siteZ - 6.6f) * CellSize);
                    rightAngle.y = WorldTerrain.SurfaceY(rightAngle.x, rightAngle.z, CellSize);
                    Frame(rightAngle, 38f, 56f, 193f);
                    triangleCapture.Write(Path.Combine(_previewOutput, "right-angle-oblique.png"));
                    Frame(rightAngle + new Vector3(-6f, 0f, 6f), 70f, 90f, 0f);
                    _cam.orthographic = true;
                    _cam.orthographicSize = 12f;
                    _cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                    triangleCapture.Write(Path.Combine(_previewOutput, "right-angle-plan.png"));
                    Application.Quit();
                    yield break;
                }

                if (HasTerrainArg("-xcityCoastProfiles"))
                {
                    CaptureCoastProfiles();
                    Application.Quit();
                    yield break;
                }

                int x = _terrainEvidenceSite.x, z = _terrainEvidenceSite.y;
                var meadow = FindMeadow();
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
                    var p = deck.Geometry.Offset(first ? .45f : .55f, 0f, out _);
                    (coast, coastYaw) = FindCoast(p);
                    break;
                }
                CheckReview(river != default && coast != default, "terrain seed needs both river and coastal crossings");

                File.WriteAllText(Path.Combine(_previewOutput, "city.json"), JsonUtility.ToJson(_city.CreateSnapshot()));
                WriteTerrainSlot(Path.Combine(_previewOutput, "save"), _city);
                using var capture = new StarterPreviewCapture(_cam);
                var positions = new List<string> { "shot,x,y,z,distance,pitch,yaw" };
                Pair("meadow", meadow, 34f, near: 9f, wide: 138f);
                Pair("slope", hill, 20f, near: 14f, wide: 215f);
                Pair("river", river, riverYaw, near: 13f, wide: 180f);
                Pair("coast", coast, coastYaw, near: 12f, wide: 175f);
                Pair("construction", construction, 155f, near: 13f, wide: 92f);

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
                Pair("terraform", terrain, 36f, near: 14f, wide: 72f);
                CheckReview(_city.TryUndoBuild() && Mathf.Approximately(WorldTerrain.SurfaceY(x - 8, z - 3), original),
                    "terrain evidence undo did not restore height");

                var elbow = new RoadPoint(x - 4.64f, z + 1.62f);
                CheckReview(_city.TryBuildSliderRoad(RoadSegment.FromBend(
                    new RoadPoint(x - 10.5f, elbow.Z), elbow, RoadType.Street, 0f)) &&
                    _city.TryBuildSliderRoad(RoadSegment.FromBend(
                        elbow, new RoadPoint(elbow.X, z + 6.5f), RoadType.Street, 0f)),
                    "could not build the road elbow and its dead ends");
                Shot("road-elbow", CenterAt(x - 7, z + 3), 44f, 56f, 195f);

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
                Debug.Log($"XCITY_TERRAIN_EVIDENCE {Screen.width}x{Screen.height} scenes=7 apply=match undo=pass");
                Application.Quit();

                void Pair(string name, Vector3 target, float yaw, float near, float wide)
                {
                    Shot(name + "-near", target, near, 23f, yaw);
                    Shot(name + "-wide", target, wide, 72f, yaw);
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

        private void CaptureCoastProfiles()
        {
            _city.Sandbox = true;
            using var capture = new StarterPreviewCapture(_cam);
            bool beach = false, cargoPort = false;
            int beachWidth = 0;
            var footprint = BuildingCatalog.Footprint(BuildingModel.CargoPort);
            for (int x = 8; x < GridSize - 8 && !(beach && cargoPort); x++)
            for (int z = 8; z < GridSize - 8 && !(beach && cargoPort); z++)
            {
                if (!WorldTerrain.IsLand(x, z)) continue;
                for (int turns = 0; turns < 4; turns++)
                {
                    var (dx, dz) = CitySimulation.PortFacing(turns);
                    if (WorldTerrain.WaterKind(x + dx, z + dz) != WaterKind.Sea) continue;
                    float depth = -WorldTerrain.LandHeight(x + dx, z + dz);
                    float lip = WorldTerrain.GetSurface(x, z).Sample(.5f + .5f * dx, .5f + .5f * dz);
                    if (!beach && depth < 1f && lip < -.3f &&
                        MeasureBeachWidth(x, z, dx, dz) >= 10 &&
                        MeasureBeachWidth(x + dz * 4, z - dx * 4, dx, dz) >= 10 &&
                        MeasureBeachWidth(x - dz * 4, z + dx * 4, dx, dz) >= 10)
                    {
                        beachWidth = MeasureBeachWidth(x, z, dx, dz);
                        Shot("sand-beach", x - dx * 3, z - dz * 3, .25f, dx, dz, 47f, 162f);
                        beach = true;
                    }
                    if (cargoPort || lip < 1.8f ||
                        !_city.TryPortApproach(x, z, BuildingModel.CargoPort, turns, true, out _, out _))
                        continue;
                    int rx = x - dx * footprint.Depth + dz, rz = z - dz * footprint.Depth - dx;
                    if (_city.GetCell(rx, rz).Type != CellType.Empty || !_city.TrySetCell(rx, rz, CellType.Road))
                        continue;
                    LotIssue issue = _city.QuoteBuildingLot(x, z, CellType.CivicService, BuildingModel.CargoPort,
                        footprint, out BuildingLot lot, out _);
                    if (issue != LotIssue.None || lot.QuarterTurns != turns ||
                        !_city.TrySetCell(x, z, CellType.CivicService, BuildingModel.CargoPort))
                    {
                        _city.TryUndoBuild();
                        continue;
                    }
                    CheckReview(_city.PortAcceptsSuperShip(CitySimulation.CellIndex(x, z)),
                        "the generated cargo port needs a super ship approach");
                    Shot("deep-cargo-port", x + dz * 1.5f, z - dx * 1.5f, lip, dx, dz);
                    cargoPort = true;
                }
            }
            CheckReview(beach && cargoPort, "generated coast needs a sandy beach and a buildable deep-water quay");
            Debug.Log("XCITY_COAST_PROFILES beach=pass cargoPort=pass superShip=pass");
            Debug.Log($"XCITY_BEACH_WIDTH tiles={beachWidth}");

            void Shot(string name, float x, float z, float y, int dx, int dz, float near = 26f, float wide = 115f)
            {
                float yaw = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg + 45f;
                var target = new Vector3((x + .5f) * CellSize, y, (z + .5f) * CellSize);
                Frame(target, near, 32f, yaw);
                capture.Write(Path.Combine(_previewOutput, name + "-near.png"));
                Frame(target, wide, 69f, yaw);
                capture.Write(Path.Combine(_previewOutput, name + "-wide.png"));
            }
        }

        private static int MeasureBeachWidth(int x, int z, int dx, int dz)
        {
            int width = 0;
#if !XCITY_LEGACY_COAST_EVIDENCE
            while (WorldTerrain.IsLand(x, z) && WorldTerrain.SandCoverage(x, z) == 255)
            {
                width++;
                x -= dx;
                z -= dz;
            }
#endif
            return width;
        }

        private Vector3 FindHill()
        {
            var (sx, sz) = WorldTerrain.Start;
            float steepest = 0f;
            Vector3 center = default;
            for (int x = Math.Max(1, sx - 92); x < Math.Min(GridSize - 1, sx + 92); x++)
            for (int z = Math.Max(1, sz - 92); z < Math.Min(GridSize - 1, sz + 92); z++)
            {
                if (Math.Abs(x - _terrainEvidenceSite.x) <= 18 && Math.Abs(z - _terrainEvidenceSite.y) <= 12) continue;
                if (!WorldTerrain.IsLand(x, z) || WorldTerrain.Tier(x, z) < 1) continue;
                float rise = WorldTerrain.SlopeRise(x, z);
                if (rise <= steepest) continue;
                steepest = rise;
                center = CenterAt(x, z);
            }
            CheckReview(steepest > .5f, "terrain seed lacks a hillside");
            return center;
        }

        private Vector3 FindMeadow()
        {
            var (sx, sz) = WorldTerrain.Start;
            float best = 0f;
            Vector3 center = default;
            int salt = WorldTerrain.Current.Seed & 1023;
            for (int x = sx - 72; x < sx + 72; x++)
            for (int z = sz - 72; z < sz + 72; z++)
            {
                if (Math.Abs(x - _terrainEvidenceSite.x) <= 21 && Math.Abs(z - _terrainEvidenceSite.y) <= 15) continue;
                float flowers = WorldTerrain.Noise(x + salt, z, 7);
                float forest = .62f * WorldTerrain.Noise(x + salt, z, 19) + .38f * WorldTerrain.Noise(x, z + salt, 6);
                if (forest > .52f || flowers <= best || !Rectangle(x - 3, z - 3, 7, 7).All(p =>
                    WorldTerrain.IsLand(p.X, p.Z) && WorldTerrain.SlopeRise(p.X, p.Z) < .12f &&
                    _city.GetCell(p.X, p.Z).Type == CellType.Empty && _city.ElevatedHighwayAt(p.X, p.Z) == 0))
                    continue;
                best = flowers;
                center = CenterAt(x, z);
            }
            CheckReview(best > .60f, "terrain seed lacks an open meadow");
            return center;
        }

        private static (Vector3 Target, float Yaw) FindCoast(RoadPoint near)
        {
            float best = float.PositiveInfinity, yaw = 0f;
            Vector3 center = default;
            for (int x = (int)near.X - 52; x <= (int)near.X + 52; x++)
            for (int z = (int)near.Z - 52; z <= (int)near.Z + 52; z++)
            {
                if (!CitySimulation.IsInBounds(x, z) || !WorldTerrain.IsLand(x, z)) continue;
                Test(0, 1);
                Test(1, 0);
                Test(0, -1);
                Test(-1, 0);

                void Test(int dx, int dz)
                {
                    if (WorldTerrain.WaterKind(x + dx, z + dz) != WaterKind.Sea) return;
                    var p = new RoadPoint(x + .5f + .5f * dx, z + .5f + .5f * dz);
                    float distance = (p - near).LengthSquared;
                    if (distance >= best) return;
                    best = distance;
                    yaw = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg + 32f;
                    center = new Vector3(p.X * CellSize, .16f, p.Z * CellSize);
                }
            }
            return (center, yaw);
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
