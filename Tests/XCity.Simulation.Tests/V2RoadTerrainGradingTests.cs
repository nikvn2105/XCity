using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2RoadTerrainGradingTests
    {
        private const float GroundLift = 0.09f;

        private static ContinuousHeightmap CreateCrossSlopeTerrain(int resolution = 65, float spacing = 4f, float baseHeight = 8f, float slopeZ = 0.12f)
        {
            var map = new ContinuousHeightmap(resolution, spacing);
            float centerZ = map.WorldSize * 0.5f;
            for (int x = 0; x < resolution; x++)
                for (int z = 0; z < resolution; z++)
                {
                    float wz = z * spacing;
                    map.SetHeight(x * resolution + z, baseHeight + (wz - centerZ) * slopeZ);
                }
            return map;
        }

        [Fact]
        public void HighwayExitGradesAcrossItsPavementWithoutChangingHighwayBed()
        {
            var map = CreateCrossSlopeTerrain(129, slopeZ: -.12f);
            var roads = new RoadNetworkV2(map.WorldSize);
            var highway = CubicBezier3D.Line(new Vec3(24, 8, 256), new Vec3(488, 8, 256));
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, new RoadBuildRequest
            {
                Curve = highway, Kind = RoadKind.Highway
            }, out var main));
            Assert.True(RoadBuilderV2.CommitRoad(roads, map, main, out _));
            var ids = new List<EntityId>();
            roads.CopyEdgeIds(ids);
            var anchor = new Vec3(180, 8, 256);
            var foot = new Vec3(390, 8, 190);
            var streetNode = roads.AddNode(foot);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(anchor, foot), Kind = RoadKind.OneWay,
                StartSplitEdge = Assert.Single(ids), EndNode = streetNode
            };
            float mainHalf = RoadProfile.Get(RoadKind.Highway).HalfWidth;
            var highwayBed = new List<(int Vertex, float Height)>();
            for (int x = 20; x <= 115; x++)
                for (int z = 0; z < map.VertexResolution; z++)
                    if (Math.Abs(z * map.VertexSpacing - 256f) <= mainHalf)
                    {
                        int index = x * map.VertexResolution + z;
                        highwayBed.Add((index, map.Height(index)));
                    }

            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var ramp), ramp.Failure.ToString());
            Assert.True(RoadBuilderV2.CommitRoad(roads, map, ramp, out _));
            foreach (var curve in ramp.NewEdges)
            {
                int steps = (int)Math.Ceiling(curve.Length / 2);
                float half = RoadProfile.Get(RoadKind.HighwayRamp).RoadwayHalfWidth;
                for (int i = 0; i <= steps; i++)
                {
                    float distance = curve.Length * i / steps;
                    curve.SampleAtDistance(distance, out var center, out var tangent);
                    var right = new Vec2(tangent.Z, -tangent.X).Normalized;
                    for (int j = -4; j <= 4; j++)
                    {
                        var q = new Vec2(center.X, center.Z) + right * (half * j / 4);
                        float above = map.SampleHeight(q.X, q.Z) - (center.Y + GroundLift);
                        Assert.True(above <= .05f, $"Terrain buries ramp by {above:F3} m at {distance:F2} m, offset {j * half / 4:F2} m");
                    }
                }
            }
            foreach (var (vertex, height) in highwayBed)
                Assert.Equal(height, map.Height(vertex));
        }

        [Fact]
        public void ParallelRoadUndoAndRedoRestoreGradingOnBothRoads()
        {
            var map = CreateCrossSlopeTerrain();
            var roads = new RoadNetworkV2(map.WorldSize);
            const float centerZ = 128f;
            const float sampleX = 100f;
            var curve = CubicBezier3D.Line(new Vec3(40f, 8f, centerZ), new Vec3(160f, 8f, centerZ));
            var request = new RoadBuildRequest { Curve = curve, Kind = RoadKind.Street };
            const float primaryZ = 112f, secondaryZ = 144f;
            float primaryBefore = map.SampleHeight(sampleX, primaryZ);
            float secondaryBefore = map.SampleHeight(sampleX, secondaryZ);
            Assert.True(RoadBuilderV2.QuoteParallelRoad(roads, map, request, 24f, false, out var plan), plan.Failure.ToString());
            Assert.True(RoadBuilderV2.CommitParallelRoad(roads, map, plan, out var undo));
            float primaryAfter = map.SampleHeight(sampleX, primaryZ);
            float secondaryAfter = map.SampleHeight(sampleX, secondaryZ);
            Assert.NotEqual(primaryBefore, primaryAfter);
            Assert.NotEqual(secondaryBefore, secondaryAfter);

            Assert.True(undo.Undo());
            Assert.Equal(primaryBefore, map.SampleHeight(sampleX, primaryZ));
            Assert.Equal(secondaryBefore, map.SampleHeight(sampleX, secondaryZ));
            Assert.True(undo.Redo());
            Assert.Equal(primaryAfter, map.SampleHeight(sampleX, primaryZ));
            Assert.Equal(secondaryAfter, map.SampleHeight(sampleX, secondaryZ));
        }

        [Fact]
        public void GroundRoadWithParkingOnCrossSlopeGradesFullVisualWidthBelowSurface()
        {
            var map = CreateCrossSlopeTerrain();
            var roads = new RoadNetworkV2(map.WorldSize);
            float z = map.WorldSize * 0.5f;
            var start = new Vec3(40f, map.SampleHeight(40f, z), z);
            var end = new Vec3(160f, map.SampleHeight(160f, z), z);

            var req = new RoadBuildRequest { Curve = CubicBezier3D.Line(start, end), Kind = RoadKind.Street };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, req, out var plan));
            Assert.Equal(RoadElevationMode.Ground, plan.Elevation);
            Assert.True(RoadBuilderV2.CommitRoad(roads, map, plan, out _));

            var profile = RoadProfile.Get(RoadKind.Street);
            float roadwayHalf = profile.RoadwayHalfWidth;
            float outerSidewalk = profile.HalfWidth;
            float[] offsets = { -outerSidewalk, -roadwayHalf, 0f, roadwayHalf, outerSidewalk };

            for (float x = 44f; x <= 156f; x += 4f)
            {
                float roadY = start.Y;
                foreach (float offset in offsets)
                {
                    float terrainY = map.SampleHeight(x, z + offset);
                    Assert.True(terrainY < roadY + GroundLift,
                        $"Terrain ({terrainY:F3}) protruded into road surface ({roadY + GroundLift:F3}) at x={x}, offset={offset:F2}");
                }
            }
        }

        [Fact]
        public void TJunctionAcrossHillStaysGroundAndGradesFullCorridor()
        {
            var map = new ContinuousHeightmap(65, 4f);
            float mid = map.WorldSize * 0.5f;
            for (int x = 0; x < map.VertexResolution; x++)
                for (int z = 0; z < map.VertexResolution; z++)
                {
                    float wx = x * map.VertexSpacing;
                    float wz = z * map.VertexSpacing;
                    // Gentle cross-slope plus a 3.2m mound south of the T-junction (previously triggered Tunnel at -2m)
                    float dx = (wx - mid) / 28f;
                    float dz = (wz - (mid - 36f)) / 22f;
                    float mound = 3.2f * MathF.Exp(-(dx * dx + dz * dz));
                    float slope = (wx - mid) * 0.04f;
                    map.SetHeight(x * map.VertexResolution + z, 6f + slope + mound);
                }

            var roads = new RoadNetworkV2(map.WorldSize);
            var mainStart = new Vec3(mid - 64f, map.SampleHeight(mid - 64f, mid), mid);
            var mainEnd = new Vec3(mid + 64f, map.SampleHeight(mid + 64f, mid), mid);
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(mainStart, mainEnd),
                Kind = RoadKind.Street
            }, out var mainPlan));
            Assert.True(RoadBuilderV2.CommitRoad(roads, map, mainPlan, out _));

            var edgeIds = new List<EntityId>();
            roads.QueryEdgesInBounds(new Bounds2D(0, 0, map.WorldSize, map.WorldSize), edgeIds);
            Assert.Single(edgeIds);
            EntityId mainEdge = edgeIds[0];

            // Branch southward across the 3.2m hill crest with ElevationOffset = 0
            var branchStart = new Vec3(mid, map.SampleHeight(mid, mid), mid);
            var branchEnd = new Vec3(mid, map.SampleHeight(mid, mid - 72f), mid - 72f);
            var branchReq = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(branchStart, branchEnd),
                Kind = RoadKind.Street,
                StartSplitEdge = mainEdge,
                ElevationOffset = 0f
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, branchReq, out var branchPlan));
            Assert.Equal(RoadElevationMode.Ground, branchPlan.Elevation);
            Assert.True(RoadBuilderV2.CommitRoad(roads, map, branchPlan, out _));

            var profile = RoadProfile.Get(RoadKind.Street);
            float roadwayHalf = profile.RoadwayHalfWidth;
            float outerSidewalk = profile.HalfWidth;
            float[] offsets = { -outerSidewalk, -roadwayHalf, 0f, roadwayHalf, outerSidewalk };

            for (int step = 0; step <= 18; step++)
            {
                float t = step / 18f;
                var p = branchReq.Curve.Evaluate(t);
                foreach (float offset in offsets)
                {
                    float terrainY = map.SampleHeight(p.X + offset, p.Z);
                    Assert.True(terrainY < p.Y + GroundLift,
                        $"T-junction stem terrain ({terrainY:F3}) above road ({p.Y + GroundLift:F3}) at t={t:F2}, offset={offset:F2}");
                }
            }
        }

        [Fact]
        public void ElevatedRoadOverHillCutsTerrainBelowDeckWithoutFillingValley()
        {
            var map = new ContinuousHeightmap(65, 4f);
            float mid = map.WorldSize * 0.5f;
            for (int x = 0; x < map.VertexResolution; x++)
                for (int z = 0; z < map.VertexResolution; z++)
                {
                    float dx = (x * map.VertexSpacing - mid) / 20f;
                    map.SetHeight(x * map.VertexResolution + z, 8f + 7f * MathF.Exp(-dx * dx));
                }
            var roads = new RoadNetworkV2(map.WorldSize);
            float z0 = mid;
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(new Vec3(40f, 8f, z0), new Vec3(216f, 8f, z0)),
                Kind = RoadKind.Street,
                ElevationOffset = 4f
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var plan), plan.Failure.ToString());
            Assert.Equal(RoadElevationMode.Elevated, plan.Elevation);
            Assert.True(RoadBuilderV2.CommitRoad(roads, map, plan, out _));

            float deckY = 12f;
            float half = RoadProfile.Get(RoadKind.Street).HalfWidth;
            for (float x = 44f; x <= 212f; x += 2f)
                foreach (float offset in new[] { -half, 0f, half })
                {
                    float terrainY = map.SampleHeight(x, z0 + offset);
                    Assert.True(terrainY < deckY + GroundLift,
                        $"Terrain ({terrainY:F3}) buries elevated deck ({deckY + GroundLift:F3}) at x={x}, offset={offset:F2}");
                }
            // Low ground under the deck keeps its natural height: the deck is not turned into an embankment.
            Assert.Equal(8f, map.SampleHeight(48f, z0), 2);
        }

        [Fact]
        public void SampleCityDeckRoadsAreNotBuriedByTerrain()
        {
            // Ground ribbons are clamped onto the terrain by the renderer; elevated and bridge decks are drawn exactly
            // on their curve, so a hill between the deck's end points hid the road under the grass (sample city).
            // Junction ends are left out: there the junction mesh and neighbouring grading take over. The starter
            // interchange is a preset with its own grading and is not built through QuoteRoad.
            const float Tolerance = 0.1f;
            string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory,
                "../../../../../Assets/Resources/XCityDemoCityV2.json"));
            var snapshot = System.Text.Json.JsonSerializer.Deserialize<CitySnapshotV2>(System.IO.File.ReadAllText(path),
                new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var city));
            var ids = new List<EntityId>();
            city.Roads.CopyEdgeIds(ids);
            var buried = new List<string>();
            int decks = 0;
            foreach (var id in ids)
            {
                Assert.True(city.Roads.TryGetEdge(id, out var edge));
                if (edge.Elevation is not (RoadElevationMode.Elevated or RoadElevationMode.Bridge) ||
                    edge.Kind is RoadKind.Highway or RoadKind.HighwayRamp) continue;
                decks++;
                var profile = RoadProfile.Get(edge);
                float half = profile.RoadwayHalfWidth;
                float junction = profile.HalfWidth + RoadProfile.DefaultGradingEmbankment;
                int steps = Math.Max(8, (int)MathF.Ceiling(edge.Length / 2f));
                for (int i = 0; i <= steps; i++)
                {
                    float s = edge.Length * i / steps;
                    if (s < junction || s > edge.Length - junction) continue;
                    edge.Curve.SampleAtDistance(s, out var p, out var tangent);
                    var right = new Vec2(tangent.Z, -tangent.X).Normalized;
                    foreach (float offset in new[] { -half, 0f, half })
                    {
                        var q = new Vec2(p.X, p.Z) + right * offset;
                        if (!city.Terrain.IsLand(q.X, q.Z)) continue;
                        float above = city.Terrain.SampleHeight(q.X, q.Z) - (p.Y + GroundLift);
                        if (above > Tolerance)
                            buried.Add($"{edge.Kind} {edge.Elevation} edge {id} buried {above:F2} m at ({q.X:F0}, {q.Z:F0})");
                    }
                }
            }
            Assert.True(decks >= 8, $"Only {decks} elevated or bridge roads in the sample city");
            Assert.True(buried.Count == 0, string.Join("\n", buried));
        }

        [Fact]
        public void EditingGroundRoadToWiderProfileRegradesTerrainAndNotifiesChunks()
        {
            var map = CreateCrossSlopeTerrain(slopeZ: 0.10f);
            var roads = new RoadNetworkV2(map.WorldSize);
            float z = map.WorldSize * 0.5f;
            var start = new Vec3(40f, map.SampleHeight(40f, z), z);
            var end = new Vec3(160f, map.SampleHeight(160f, z), z);

            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(start, end),
                Kind = RoadKind.Street
            }, out var plan));
            Assert.True(RoadBuilderV2.CommitRoad(roads, map, plan, out _));

            var edgeIds = new List<EntityId>();
            roads.QueryEdgesInBounds(new Bounds2D(0, 0, map.WorldSize, map.WorldSize), edgeIds);
            EntityId streetId = edgeIds[0];

            var avenueProfile = RoadProfile.Get(RoadKind.Avenue);
            float avenueOuter = avenueProfile.HalfWidth;

            // Before upgrade, terrain at the outer Avenue edge on the uphill side is still above the road
            float uphillBefore = map.SampleHeight(100f, z + avenueOuter);
            Assert.True(uphillBefore > start.Y + GroundLift);

            int changedVertices = 0;
            map.VertexChanged += _ => changedVertices++;

            Assert.True(RoadBuilderV2.TryEditEdge(roads, map, streetId, RoadKind.Avenue, 0, RoadEditFlags.None,
                out var undo, out var failure), failure.ToString());
            Assert.True(changedVertices > 0);

            for (float x = 44f; x <= 156f; x += 4f)
            {
                float leftY = map.SampleHeight(x, z - avenueOuter);
                float rightY = map.SampleHeight(x, z + avenueOuter);
                Assert.True(leftY < start.Y + GroundLift, $"Left avenue edge buried at x={x}: {leftY:F3} vs {start.Y + GroundLift:F3}");
                Assert.True(rightY < start.Y + GroundLift, $"Right avenue edge buried at x={x}: {rightY:F3} vs {start.Y + GroundLift:F3}");
            }

            Assert.True(undo.Undo());
            Assert.Equal(uphillBefore, map.SampleHeight(100f, z + avenueOuter), 3);
        }
    }
}
