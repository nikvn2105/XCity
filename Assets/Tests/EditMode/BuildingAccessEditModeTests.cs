using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity.EditModeTests
{
    public sealed class BuildingAccessEditModeTests
    {
        private const BindingFlags RuntimeStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        private static Type RuntimeType(string name) => Type.GetType(name + ", Assembly-CSharp", throwOnError: true);

        [TestCase(BuildingModel.LargePark, 24f, 24f)]
        [TestCase(BuildingModel.BotanicalGarden, 36f, 28f)]
        public void FixedParkMeshesFitTheirLotAtBothDetailLevels(BuildingModel model, float width, float depth)
        {
            int overviewCount = CheckMesh(full: false);
            Assert.That(CheckMesh(full: true), Is.GreaterThan(overviewCount));

            int CheckMesh(bool full)
            {
                var (vertices, _) = BuildFixedPark(model, width, depth, full, default);
                Assert.That(vertices, Is.Not.Empty);
                var min = Vector3.positiveInfinity;
                var max = Vector3.negativeInfinity;
                float outerPlantingX = 0f;
                foreach (var v in vertices)
                {
                    Assert.That(float.IsFinite(v.sqrMagnitude), Is.True);
                    min = Vector3.Min(min, v);
                    max = Vector3.Max(max, v);
                    if (v.y > .2f) outerPlantingX = Mathf.Max(outerPlantingX, Mathf.Abs(v.x));
                }
                // The legacy garden has a 3.7 m base within its 4 m lot.
                Assert.That(-min.x, Is.EqualTo(width * .5f).Within(.001f));
                Assert.That(max.x, Is.EqualTo(width * .5f).Within(.001f));
                Assert.That(-min.z, Is.EqualTo(depth * .5f).Within(.001f));
                Assert.That(max.z, Is.EqualTo(depth * .5f).Within(.001f));
                Assert.That(outerPlantingX, Is.GreaterThan(width * .18f));
                return vertices.Length;
            }
        }

        [TestCase(BuildingModel.LargePark, 24f, 24f)]
        [TestCase(BuildingModel.BotanicalGarden, 36f, 28f)]
        public void FixedParkRoadApronConnectsLotToCurbWithoutChangingPark(BuildingModel model, float width, float depth)
        {
            float front = depth * .5f;
            var access = new RoadAccessPoint
            {
                EdgeId = new EntityId(1, 1), RoadPoint = new Vec3(0, 0, front + 1f),
                OutwardNormal = new Vec3(0, 0, -1)
            };
            foreach (bool full in new[] { false, true })
            {
                var (park, indices) = BuildFixedPark(model, width, depth, full, default);
                var (connected, triangles) = BuildFixedPark(model, width, depth, full, access);
                // BuildLocal appends the walkway after the entire park, including its planting.
                int n = park.Length;
                Assert.That(connected.Length, Is.EqualTo(n + 4));
                Assert.That(connected[..n], Is.EqualTo(park));
                Assert.That(triangles[..indices.Length], Is.EqualTo(indices));
                Assert.That(triangles[indices.Length..], Is.EqualTo(new[] { n, n + 1, n + 2, n, n + 2, n + 3 }));
                CheckCorner(0, -1.1f, .055f, front);
                CheckCorner(1, -1.1f, .015f, access.RoadPoint.Z);
                CheckCorner(2, 1.1f, .015f, access.RoadPoint.Z);
                CheckCorner(3, 1.1f, .055f, front);

                void CheckCorner(int offset, float x, float y, float z) =>
                    Assert.That(Vector3.Distance(connected[n + offset], new Vector3(x, y, z)), Is.LessThanOrEqualTo(.001f));
            }
        }

        private static (Vector3[], int[]) BuildFixedPark(BuildingModel model, float width, float depth, bool full, RoadAccessPoint access)
        {
            var building = new BuildingEntity
            {
                Model = model, Type = CellType.CivicService, Width = width, Depth = depth, Height = 1.5f, Level = 1,
                Access = access
            };
            var builderType = RuntimeType("XCity.MeshBuilder");
            var builder = Activator.CreateInstance(builderType, true, false);
            var build = RuntimeType("XCity.V2.BuildingRendererV2").GetMethod("BuildLocal", RuntimeStatic);
            build.Invoke(null, new object[] { builder, building, full, false, true, null, null });
            var mesh = new Mesh();
            try
            {
                builderType.GetMethod("ApplyTo").Invoke(builder, new object[] { mesh });
                return (mesh.vertices, mesh.triangles);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [TestCase(BuildingModel.MiddleSchool)]
        [TestCase(BuildingModel.UrbanMiddleSchool)]
        public void MiddleSchoolCampusAndWingsFitAndReachRotatedCurb(BuildingModel model)
        {
            var spec = SchoolCatalog.Get(model);
            var builderType = RuntimeType("XCity.MeshBuilder");
            var builder = Activator.CreateInstance(builderType, true, false);
            var build = RuntimeType("XCity.V2.BuildingRendererV2").GetMethod("BuildLocal", RuntimeStatic);
            var mesh = new Mesh();
            try
            {
                foreach (bool full in new[] { false, true })
                foreach (string slot in new[] { "", "T", "P" })
                {
                    bool body = slot == "";
                    float w = body ? spec.Width : 20, d = body ? spec.Depth : 20;
                    var building = new BuildingEntity
                    {
                        Model = model, Type = CellType.School, Width = w, Depth = d, Level = 1, SlotName = slot,
                        ParentBuildingId = body ? default : new EntityId(1, 1)
                    };
                    var vertices = Build();
                    Assert.That(vertices.Length, Is.Positive);
                    foreach (var point in vertices)
                        if (!float.IsFinite(point.sqrMagnitude) || Mathf.Abs(point.x) > w / 2 + .001f ||
                            Mathf.Abs(point.z) > d / 2 + .001f) Assert.Fail($"{model} {slot} {point}");
                    if (!body) continue;
                    Assert.True(Array.Exists(vertices, p => Mathf.Abs(p.x - 3) < .001f && Mathf.Abs(p.z - d / 2) < .001f));
                    foreach (float yaw in new[] { 0, Mathf.PI / 4, Mathf.PI / 2, Mathf.PI, 1.5f * Mathf.PI })
                    {
                        building.YawRadians = yaw;
                        float distance = d / 2 + 1;
                        building.Access = new RoadAccessPoint
                        {
                            EdgeId = new EntityId(2, 1),
                            RoadPoint = new Vec3(distance * Mathf.Sin(yaw), 0, distance * Mathf.Cos(yaw)),
                            OutwardNormal = new Vec3(-Mathf.Sin(yaw), 0, -Mathf.Cos(yaw))
                        };
                        var connected = Build();
                        foreach (float x in new[] { -1.4f, 1.4f })
                            Assert.True(Array.Exists(connected, p => Mathf.Abs(p.x - x) < .001f && Mathf.Abs(p.z - distance) < .001f));
                    }

                    Vector3[] Build()
                    {
                        builderType.GetMethod("Clear").Invoke(builder, null);
                        build.Invoke(null, new object[] { builder, building, full, false, true, null, null });
                        builderType.GetMethod("ApplyTo").Invoke(builder, new object[] { mesh });
                        return mesh.vertices;
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }

        [TestCase(BuildingModel.CityTheatre, 32f, 24f, 12f)]
        [TestCase(BuildingModel.HistoryMuseum, 28f, 24f, 10f)]
        public void CulturalVenueMeshesFitTheirLotsAndKeepTheirApronsAtBothDetailLevels(
            BuildingModel model, float width, float depth, float height)
        {
            var building = new BuildingEntity
            {
                Model = model, Type = CellType.CivicService, Width = width, Depth = depth, Height = height, Level = 1
            };
            var builderType = RuntimeType("XCity.MeshBuilder");
            var builder = Activator.CreateInstance(builderType, true, false);
            var renderer = RuntimeType("XCity.V2.BuildingRendererV2");
            var build = renderer.GetMethod("BuildLocal", RuntimeStatic);
            var vertexAt = builderType.GetMethod("VertexAt", BindingFlags.Instance | BindingFlags.NonPublic);
            var vertexCount = builderType.GetProperty("VertexCount");
            float front = depth * .5f;
            var access = new RoadAccessPoint
            {
                EdgeId = new EntityId(1, 1), RoadPoint = new Vec3(0, 0, front + 1f),
                OutwardNormal = new Vec3(0, 0, -1)
            };

            foreach (bool full in new[] { false, true })
            {
                Build(default);
                int count = (int)vertexCount.GetValue(builder);
                Assert.That(count, Is.Positive);
                float roof = 0f;
                for (int i = 0; i < count; i++)
                {
                    var v = Vertex(i);
                    Assert.That(float.IsFinite(v.sqrMagnitude), Is.True);
                    Assert.That(Mathf.Abs(v.x), Is.LessThanOrEqualTo(width * .5f + .001f));
                    Assert.That(Mathf.Abs(v.z), Is.LessThanOrEqualTo(front + .001f));
                    roof = Mathf.Max(roof, v.y);
                }
                Assert.That(roof, Is.EqualTo(height).Within(.01f));

                Build(access);
                int connectedCount = (int)vertexCount.GetValue(builder);
                int atFront = 0, atCurb = 0;
                for (int i = count; i < connectedCount; i++)
                {
                    var v = Vertex(i);
                    if (Mathf.Abs(v.z - front) < .001f && Mathf.Abs(v.y - .055f) < .001f) atFront++;
                    if (Mathf.Abs(v.z - access.RoadPoint.Z) < .001f && Mathf.Abs(v.y - .015f) < .001f) atCurb++;
                }
                Assert.That(atFront, Is.GreaterThanOrEqualTo(2));
                Assert.That(atCurb, Is.GreaterThanOrEqualTo(2));

                void Build(RoadAccessPoint roadAccess)
                {
                    building.Access = roadAccess;
                    builderType.GetMethod("Clear").Invoke(builder, null);
                    build.Invoke(null, new object[] { builder, building, full, false, true, null, null });
                }
            }

            Vector3 Vertex(int index) => (Vector3)vertexAt.Invoke(builder, new object[] { index });
        }

        [TestCase(BuildingModel.TubeHouse, 4f, 20f, 4)]
        [TestCase(BuildingModel.TubeHouse, 4f, 16f, 4)]
        [TestCase(BuildingModel.VnTownhouseRow, 32f, 20f, 3)]
        public void TubeWallsHaveReliefWithinTheirLots(BuildingModel model, float width, float depth, int styles)
        {
            var builderType = RuntimeType("XCity.MeshBuilder");
            var builder = Activator.CreateInstance(builderType, true, false);
            var build = RuntimeType("XCity.V2.BuildingRendererV2").GetMethod("BuildLocal", RuntimeStatic);
            var mesh = new Mesh();
            try
            {
                for (byte style = 0; style < styles; style++)
                for (byte level = 1; level <= 3; level++)
                foreach (bool full in new[] { false, true })
                {
                    var b = new BuildingEntity { Model = model, Type = CellType.Residential, Width = width,
                        Depth = depth, Style = style, Level = level };
                    builderType.GetMethod("Clear").Invoke(builder, null);
                    build.Invoke(null, new object[] { builder, b, full, false, true, null, null });
                    builderType.GetMethod("ApplyTo").Invoke(builder, new object[] { mesh });
                    var v = mesh.vertices;
                    var n = mesh.normals;
                    var surfaces = mesh.uv2;
                    int left = 0, right = 0;
                    float rearPane = float.PositiveInfinity, rearTrim = float.PositiveInfinity;
                    for (int i = 0; i < v.Length; i++)
                    {
                        Assert.That(Mathf.Abs(v[i].x), Is.LessThanOrEqualTo(width * .5f + .001f));
                        Assert.That(Mathf.Abs(v[i].z), Is.LessThanOrEqualTo(depth * .5f + .001f));
                        // S1 and S2 set back in depth only. A flush terrace edge fights the upper wall.
                        if (model == BuildingModel.TubeHouse && (style == 1 || style == 2) &&
                            Mathf.Abs(n[i].x) > .99f && Mathf.Abs(v[i].y - 6.64f) < .001f)
                        {
                            float wallX = (width - .10f) * .5f * (style == 1 ? 1f : .92f);
                            Assert.That(Mathf.Abs(v[i].x), Is.GreaterThan(wallX + .01f), "Terrace edge");
                        }
                        if (surfaces[i].x == 3f)
                        {
                            Assert.That(Mathf.Abs(n[i].x), Is.LessThan(.01f), "No glazing on party walls");
                            if (n[i].z < -.99f) rearPane = Mathf.Min(rearPane, v[i].z);
                        }
                        if (n[i].z < -.99f && v[i].y > .5f && v[i].y < 3f) rearTrim = Mathf.Min(rearTrim, v[i].z);
                        if (surfaces[i].x != 4f || v[i].z >= 0 || v[i].y > 3f) continue;
                        if (n[i].x > .99f && v[i].x > width * .5f - 1.2f) left++;
                        if (n[i].x < -.99f && v[i].x < 1.2f - width * .5f) right++;
                    }
                    string sample = $"{model} S{style} L{level} full={full}";
                    Assert.That(Math.Min(left, right), Is.GreaterThanOrEqualTo(4), sample);
                    Assert.That(float.IsFinite(rearPane), Is.True, sample);
                    Assert.That(rearPane - rearTrim, Is.GreaterThan(.07f), sample);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }

        [TestCase(0f, 3, false)]
        [TestCase(10f, 3, true)]
        [TestCase(0f, 1, false)]
        public void TubeWallsRespectRotatedAndPartialNeighbours(float offset, int level, bool openBack)
        {
            var (manager, _, _, _) = CreateStreet();
            var home = new BuildingEntity { Id = new EntityId(33, 1), Type = CellType.Residential,
                Model = BuildingModel.TubeHouse, Level = 3, Width = 4, Depth = 20, YawRadians = .65f,
                Position = new Vec3(128, 0, 128), Footprint = Obb2D.FromAngle(new Vec2(128, 128), 2, 10, -.65f) };
            var other = home;
            other.Id = new EntityId(34, 1);
            other.Level = (byte)level;
            var axis = home.Footprint.Axis;
            var centre = home.Footprint.Center + axis * 4 + axis.PerpLeft * offset;
            other.Position = new Vec3(centre.X, 0, centre.Z);
            other.Footprint = Obb2D.FromAngle(centre, 2, 10, -.65f);
            manager.RestoreBuilding(home);
            manager.RestoreBuilding(other);
            var builderType = RuntimeType("XCity.MeshBuilder");
            var build = RuntimeType("XCity.V2.BuildingRendererV2").GetMethod("BuildAtSite", RuntimeStatic);
            var mesh = new Mesh();
            try
            {
                foreach (bool full in new[] { false, true })
                {
                    var builder = Activator.CreateInstance(builderType, true, false);
                    build.Invoke(null, new object[] { builder, home, full, manager, new List<EntityId>(), false, true, null, null });
                    builderType.GetMethod("ApplyTo").Invoke(builder, new object[] { mesh });
                    var v = mesh.vertices;
                    var normals = mesh.normals;
                    var surfaces = mesh.uv2;
                    bool opposite = false, rear = false, front = false, above = false;
                    float baseRear = 0;
                    for (int i = 0; i < v.Length; i++)
                    {
                        if (v[i].y == 0) baseRear = Mathf.Min(baseRear, v[i].z);
                        // The eaves and balcony rails are panels too, outside the two vent bays.
                        if (surfaces[i].x != 4 || v[i].z < -6.8f || v[i].z > 5) continue;
                        if (normals[i].x < -.99f) opposite = true;
                        if (normals[i].x < .99f) continue;
                        if (v[i].y > 10.62f) above = true;
                        else if (v[i].z < 0) rear = true;
                        else front = true;
                    }
                    Assert.That(opposite, Is.True);
                    Assert.That(front, Is.False);
                    Assert.That(rear, Is.EqualTo(openBack));
                    Assert.That(above, Is.EqualTo(openBack || level == 1));
                    // The 104 mm downpipe must touch the rear wall of the 20 m S0 house.
                    const float rearWall = -.40f - 18.6f * (.12f * .20f + .88f * .50f);
                    Assert.That(baseRear, Is.GreaterThanOrEqualTo(rearWall - .105f));
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }

        [UnityTest]
        public IEnumerator TubeWallsRefreshAcrossChunksWhenNeighboursChange()
        {
            yield return new EnterPlayMode();
            var (manager, _, _, _) = CreateStreet();
            var model = BuildingModel.TubeHouse;
            Assert.That(manager.TryPlaceManual(model, new Vec2(126, 110), 0, 1, out var first), Is.True);
            Assert.That(manager.TryGet(first.BuildingId, out var home), Is.True);
            var rendererType = RuntimeType("XCity.V2.BuildingRendererV2");
            var detailType = RuntimeType("XCity.ChunkDetail");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var detail = Expression.Lambda(typeof(Func<,,>).MakeGenericType(typeof(int), typeof(int), detailType),
                Expression.Constant(Enum.Parse(detailType, "Full")), Expression.Parameter(typeof(int)),
                Expression.Parameter(typeof(int))).Compile();
            var root = new GameObject("Tube wall neighbours");
            var material = new Material(Shader.Find("Hidden/InternalErrorShader"));
            try
            {
                var scenery = new List<Bounds2D>();
                using var renderer = (IDisposable)rendererType.GetConstructors(flags)[0].Invoke(
                    new object[] { manager, root.transform, material, detail, null, null, (Action<Bounds2D>)scenery.Add });
                var dirty = (HashSet<Vector2Int>)rendererType.GetField("_dirty", flags).GetValue(renderer);
                var tile = new Vector2Int(3, (int)(home.Position.Z / 32));
                int exposed = CountVents();
                Assert.That(exposed, Is.Positive);
                Assert.That(manager.TryPlaceManual(model, new Vec2(130, 110), 0, 1, out var other), Is.True);
                Assert.That(dirty, Does.Contain(tile));
                Assert.That(CountVents(), Is.Zero);
                var originalLot = manager.GetSimulationRef(other.BuildingId).Footprint.GetBounds();
                Assert.That(scenery, Does.Contain(originalLot));
                scenery.Clear();
                Assert.That(manager.TryMove(other.BuildingId, new Vec2(190, 110), 0, out var move), Is.True);
                Assert.That(scenery, Does.Contain(originalLot));
                var movedLot = manager.GetSimulationRef(other.BuildingId).Footprint.GetBounds();
                Assert.That(movedLot.Intersects(originalLot), Is.False);
                Assert.That(scenery, Does.Contain(movedLot));
                Assert.That(dirty, Does.Contain(tile));
                Assert.That(CountVents(), Is.EqualTo(exposed));
                Assert.That(move.Undo(), Is.True);
                Assert.That(CountVents(), Is.Zero);
                scenery.Clear();
                Assert.That(manager.RemoveBuilding(other.BuildingId), Is.True);
                Assert.That(scenery, Does.Contain(originalLot));
                Assert.That(dirty, Does.Contain(tile));
                Assert.That(CountVents(), Is.EqualTo(exposed));

                int CountVents()
                {
                    rendererType.GetMethod("Refresh", flags).Invoke(renderer, new object[] { 1f, 0f });
                    int count = 0;
                    foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
                    {
                        var v = filter.sharedMesh.vertices;
                        var n = filter.sharedMesh.normals;
                        var uv = filter.sharedMesh.uv2;
                        for (int i = 0; i < v.Length; i++)
                            if (uv[i].x == 4 && n[i].x > .99f && v[i].x > home.Position.X && v[i].x < 128.001f &&
                                v[i].z > home.Position.Z && v[i].y < 3f) count++;
                    }
                    return count;
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(root);
                UnityEngine.Object.Destroy(material);
            }
            yield return new ExitPlayMode();
        }


        [TestCase(BuildingModel.TubeHouse, "Residential", true, false)]
        [TestCase(BuildingModel.DieselPlant, "PowerPlant", true, false)]
        [TestCase(BuildingModel.WindPlant, "PowerPlant", false, false)]
        [TestCase(BuildingModel.WaterPump, "CivicService", false, true)]
        [TestCase(BuildingModel.LargeWaterPump, "CivicService", false, true)]
        [TestCase(BuildingModel.SewagePlant, "CivicService", false, true)]
        [TestCase(BuildingModel.WastewaterWorks, "CivicService", false, true)]
        [TestCase(BuildingModel.FestivalStage, "CivicService", true, true)]
        [TestCase(BuildingModel.CargoPort, "CivicService", true, true)]
        [TestCase(BuildingModel.SmallPark, "CustomPark", true, false)]
        [TestCase(BuildingModel.Plaza, "CustomPlaza", true, false)]
        [TestCase(BuildingModel.RiceFarm, "CivicService", true, false)]
        public void ManualCardShowsCatalogPriceAndRequirements(BuildingModel model, string toolName,
            bool requiresRoad, bool requiresShore)
        {
            var bootstrap = RuntimeType("XCity.XCityBootstrap");
            var tool = Enum.Parse(RuntimeType("XCity.BuildTool"), toolName);
            var option = bootstrap.GetMethod("ModelOption", RuntimeStatic).Invoke(null,
                new[] { tool, (object)model });
            var host = new GameObject("Manual building card test");
            host.SetActive(false);
            try
            {
                var instance = host.AddComponent(bootstrap);
                var stats = (string)bootstrap.GetMethod("BuildOptionStats", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(instance, new[] { option, (object)false });
                var details = (string)bootstrap.GetMethod("BuildCardRichDetails", RuntimeStatic)
                    .Invoke(null, new[] { option, stats });
                string price = UiText.Price(BuildingCatalog.Get(model).Cost, false);
                if (model == BuildingModel.TubeHouse) Assert.That(stats.Split('\n')[0], Is.EqualTo(price));
                var compact = (string)bootstrap.GetMethod("CompactCardPrice", RuntimeStatic)
                    .Invoke(null, new[] { option, stats });
                Assert.That(compact, Is.EqualTo(price.Substring(UiText.PricePrefix.Length)));
                Assert.That(details.Split('\n'), Does.Contain(price));
                Assert.That(details.Contains(UiText.BuildDetailRequiresRoad), Is.EqualTo(requiresRoad));
                Assert.That(details.Contains(UiText.BuildDetailRequiresShore), Is.EqualTo(requiresShore));
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        [UnityTest]
        public IEnumerator TerrainEditsRebuildOnlyTheTubeHouseChunkThatOwnsTheApron()
        {
            yield return new EnterPlayMode();

            var terrain = new ContinuousHeightmap(129, 4f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            float roadZ = 145f + RoadProfile.Get(RoadKind.Street).HalfWidth;
            var a = new Vec3(30f, 0f, roadZ);
            var b = new Vec3(360f, 0f, roadZ);
            var road = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street,
                editFlags: RoadEditFlags.DetachedAccess);
            var buildings = new BuildingManagerV2(roads, terrain, 500_000, new ZoneStripSystem(roads, terrain));
            var near = RestoreLegacyHouse(104f, 0);
            RestoreLegacyHouse(264f, 1);
            const float curbZ = 145f;
            int outerVertex = 26 * terrain.VertexResolution + 38;
            terrain.SetHeight(outerVertex - 2, .5f);
            terrain.SetHeight(outerVertex - 1, 1f);
            terrain.SetHeight(outerVertex, 1.5f);

            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var rendererType = RuntimeType("XCity.V2.BuildingRendererV2");
            var detailType = RuntimeType("XCity.ChunkDetail");
            var detail = Expression.Lambda(typeof(Func<,,>).MakeGenericType(typeof(int), typeof(int), detailType),
                Expression.Constant(Enum.Parse(detailType, "Full")), Expression.Parameter(typeof(int)),
                Expression.Parameter(typeof(int))).Compile();
            var root = new GameObject("TubeHouse terrain invalidation test");
            var material = new Material(Shader.Find("Hidden/InternalErrorShader"));
            try
            {
                using var renderer = (IDisposable)rendererType.GetConstructors(instance)[0].Invoke(
                    new object[] { buildings, root.transform, material, detail, null, null, null });
                var refresh = rendererType.GetMethod("Refresh", instance);
                var dirty = (HashSet<Vector2Int>)rendererType.GetField("_dirty", instance).GetValue(renderer);
                refresh.Invoke(renderer, new object[] { 1f, 0f });

                // A footprint-only index would miss this apron even with the interpolation margin.
                const float apronZ = 140f;
                float lotEdge = near.Footprint.GetBounds().MaxZ;
                Assert.That(apronZ - lotEdge, Is.GreaterThan(2f * terrain.VertexSpacing));
                float initialHeight = RenderedApronHeight(apronZ);
                var initialPages = root.GetComponentsInChildren<MeshFilter>();
                Assert.That(initialPages, Has.Length.EqualTo(2));

                terrain.SetHeight(26 * terrain.VertexResolution + 60, 1f);
                Assert.That(dirty, Is.Empty);
                refresh.Invoke(renderer, new object[] { 1f, 0f });
                Assert.That(root.GetComponentsInChildren<MeshFilter>(), Is.EquivalentTo(initialPages));
                Assert.That(RenderedApronHeight(apronZ), Is.EqualTo(initialHeight));

                // This vertex is beyond the lot and across the chunk boundary, on the apron.
                var patch = new TerrainPatchDiff(new List<HeightEdit> { new HeightEdit(26 * terrain.VertexResolution + 35, 0f, 1f) });
                patch.Apply(terrain);
                Assert.That(dirty, Is.EquivalentTo(new[] { new Vector2Int(3, 3) }));
                refresh.Invoke(renderer, new object[] { 1f, 0f });
                Assert.That(RenderedApronHeight(apronZ), Is.GreaterThan(initialHeight + .5f));
                patch.Revert(terrain);
                Assert.That(dirty, Is.EquivalentTo(new[] { new Vector2Int(3, 3) }));
                refresh.Invoke(renderer, new object[] { 1f, 0f });
                Assert.That(RenderedApronHeight(apronZ), Is.EqualTo(initialHeight));

                // z=152 is seven meters past the curb and still changes the tangent used at z=145.
                float curbHeight = RenderedApronHeight(curbZ);
                terrain.SetHeight(outerVertex, 1f);
                Assert.That(dirty, Is.EquivalentTo(new[] { new Vector2Int(3, 3) }));
                refresh.Invoke(renderer, new object[] { 1f, 0f });
                Assert.That(RenderedApronHeight(curbZ), Is.GreaterThan(curbHeight + .01f));

                float RenderedApronHeight(float z)
                {
                    float height = float.NegativeInfinity;
                    foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
                    foreach (var vertex in filter.sharedMesh.vertices)
                    {
                        if (Mathf.Abs(vertex.x - near.Position.X) < 2f && Mathf.Abs(vertex.z - z) < 1f)
                            height = Mathf.Max(height, vertex.y);
                    }
                    Assert.That(float.IsFinite(height), Is.True);
                    return height;
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(material);
                UnityEngine.Object.Destroy(root);
            }

            yield return new ExitPlayMode();

            BuildingEntity RestoreLegacyHouse(float x, int index)
            {
                // Load the original pose directly. New homes cannot be placed with this long apron.
                Assert.That(roads.TryGetEdge(road, out var street), Is.True);
                var preview = new BuildingEntity
                {
                    Id = new EntityId(index, 1), Model = BuildingModel.TubeHouse, Type = CellType.Residential,
                    Width = 4, Depth = 20, Height = BuildingCatalog.Get(BuildingModel.TubeHouse).Height, Level = 1,
                    Position = new Vec3(x, terrain.SampleHeight(x, 120f), 120f),
                    Footprint = Obb2D.FromAngle(new Vec2(x, 120f), 2, 10, 0)
                };
                preview.Access = BuildingManagerV2.DetachedRoadAccess(preview, street);
                buildings.RestoreBuilding(preview);
                Assert.That(buildings.TryGet(preview.Id, out var placed), Is.True);
                return placed;
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void TubeHouseFacadeAndApronFitTheLotAtBothDetailLevels(byte style)
        {
            var builderType = RuntimeType("XCity.MeshBuilder");
            var builder = Activator.CreateInstance(builderType, true, false);
            var renderer = RuntimeType("XCity.V2.BuildingRendererV2");
            var build = renderer.GetMethod("BuildLocal", RuntimeStatic);
            var appendApron = renderer.GetMethod("AppendRoadApron", RuntimeStatic);
            var facing = renderer.GetMethod("Facing", RuntimeStatic);
            var rotate = builderType.GetMethod("RotateHorizontal", BindingFlags.Instance | BindingFlags.NonPublic);
            var clear = builderType.GetMethod("Clear");
            var apply = builderType.GetMethod("ApplyTo");
            var mesh = new Mesh();
            const float groundY = .40f;
            var raisedTerrain = new ContinuousHeightmap(33, 4);
            for (int i = 0; i < raisedTerrain.VertexResolution * raisedTerrain.VertexResolution; i++)
                raisedTerrain.SetHeight(i, groundY);
            try
            {
                foreach (float depth in new[] { 16f, 20f })
                foreach (bool full in new[] { false, true })
                foreach (byte level in new byte[] { 1, 2, 3 })
                foreach (float yaw in new[] { .65f, .65f - Mathf.PI })
                foreach (float curbGap in new[] { 0f, 1f })
                {
                    float front = depth * .5f;
                    float curb = front + curbGap;
                    var rotation = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
                    var inverse = Quaternion.Inverse(rotation);
                    var origin = new Vector3(64f, 0f, 64f);
                    var roadPoint = origin + rotation * (Vector3.forward * curb);
                    var roadNormal = rotation * Vector3.back;
                    var building = new BuildingEntity
                    {
                        Model = BuildingModel.TubeHouse, Type = CellType.Residential, Width = 4f, Depth = depth,
                        Level = level, Style = style, YawRadians = yaw, Position = ToVec3(origin),
                        Footprint = Obb2D.FromAngle(new Vec2(origin.x, origin.z), 2f, front, -yaw)
                    };
                    Build();
                    var vertices = mesh.vertices;
                    var surfaces = mesh.uv2;
                    var normals = mesh.normals;
                    float pavingLeft = float.PositiveInfinity, pavingRight = float.NegativeInfinity;
                    float rightWall = float.NegativeInfinity;
                    int signs = 0, doors = 0, pavingAtFront = 0;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        var v = inverse * vertices[i];
                        Assert.That(Mathf.Abs(v.x), Is.LessThanOrEqualTo(2.001f));
                        Assert.That(Mathf.Abs(v.z), Is.LessThanOrEqualTo(front + .001f));
                        rightWall = Mathf.Max(rightWall, v.x);
                        if (Mathf.Abs(v.z - front) < .001f && Mathf.Abs(v.y - .04f) < .001f)
                        {
                            pavingLeft = Mathf.Min(pavingLeft, v.x);
                            pavingRight = Mathf.Max(pavingRight, v.x);
                            pavingAtFront++;
                        }
                        if (surfaces[i].x == 3f)
                            Assert.That(Mathf.Abs(Vector3.Dot(normals[i], roadNormal)), Is.GreaterThan(.99f));
                        bool door = surfaces[i].x == 3f && v.z > 0f && v.y < .11f;
                        bool sign = surfaces[i].x == 5f;
                        if (!door && !sign) continue;
                        Assert.That(v.z, Is.GreaterThan(0f));
                        Assert.That(Vector3.Dot(normals[i], -roadNormal), Is.GreaterThan(.99f));
                        if (door) doors++;
                        if (sign) signs++;
                    }
                    Assert.That(doors, Is.EqualTo(2));
                    Assert.That(signs, Is.EqualTo(style == 3 ? 4 : 0));
                    Assert.That(pavingAtFront, Is.EqualTo(2));

                    building.Style = style == 3 ? (byte)1 : (byte)3;
                    building.Position = ToVec3(origin + rotation * (Vector3.right * 4f));
                    Build();
                    foreach (var neighborVertex in mesh.vertices)
                        Assert.That((inverse * neighborVertex).x + 4f, Is.GreaterThanOrEqualTo(rightWall - .001f));
                    building.Style = style;
                    building.Position = ToVec3(origin);

                    const float grade = .05f;
                    Vector3 center = roadPoint - roadNormal * RoadProfile.Get(RoadKind.Street).HalfWidth;
                    Vector3 along = rotation * (Vector3.right * 12f) + Vector3.up * (12f * grade);
                    var plannedRoad = new RoadEdge
                    {
                        Kind = RoadKind.Street,
                        Curve = CubicBezier3D.Line(ToVec3(center - along), ToVec3(center + along))
                    };
                    var roads = new RoadNetworkV2(128f);
                    var roadId = roads.AddEdge(roads.AddNode(plannedRoad.Curve.P0), roads.AddNode(plannedRoad.Curve.P3),
                        plannedRoad.Curve, plannedRoad.Kind);
                    Assert.That(roads.TryGetEdge(roadId, out var road), Is.True);
                    building.Access = BuildingManagerV2.DetachedRoadAccess(building, road);
                    bool overlapsPaving = curbGap == 0f;
                    float lotZ = overlapsPaving ? front - .14f : front;
                    float lotY = overlapsPaving ? .044f : .04f;
                    float halfWidth = (pavingRight - pavingLeft) * .5f;
                    var terrain = overlapsPaving ? null : raisedTerrain;
                    Build(roads: roads, terrain: terrain);
                    AssertApron(.21f, followsTerrain: !overlapsPaving);
                    if (!overlapsPaving)
                    {
                        building.Access = BuildingManagerV2.DetachedRoadAccess(building, plannedRoad);
                        Build(plannedRoad: plannedRoad, plannedRoadLift: .07f, terrain: terrain);
                        AssertApron(.28f, followsTerrain: true);
                        plannedRoad.Elevation = RoadElevationMode.Elevated;
                        Build(plannedRoad: plannedRoad, plannedRoadLift: .07f, terrain: terrain);
                        AssertApron(.28f, followsTerrain: false);
                    }

                    void AssertApron(float sidewalkY, bool followsTerrain)
                    {
                        var connected = mesh.vertices;
                        if (followsTerrain) Assert.That(connected.Length, Is.GreaterThan(vertices.Length + 4));
                        else Assert.That(connected.Length, Is.EqualTo(vertices.Length + 4));
                        var apron = connected[vertices.Length..];
                        AssertCorner(new Vector3(pavingLeft, lotY, lotZ));
                        AssertCorner(new Vector3(pavingRight, lotY, lotZ));
                        var resolvedCurb = building.Access.RoadPoint;
                        var curbCenter = inverse * (new Vector3(resolvedCurb.X, resolvedCurb.Y, resolvedCurb.Z) - origin);
                        float rightY = sidewalkY + (followsTerrain ? groundY : curbCenter.y + halfWidth * grade);
                        float leftY = sidewalkY + (followsTerrain ? groundY : curbCenter.y - halfWidth * grade);
                        AssertCorner(new Vector3(curbCenter.x + halfWidth, rightY, curbCenter.z));
                        AssertCorner(new Vector3(curbCenter.x - halfWidth, leftY, curbCenter.z));

                        void AssertCorner(Vector3 expected) =>
                            Assert.That(Array.Exists(apron, v => Vector3.Distance(inverse * v, expected) < .001f), Is.True,
                                $"Apron corner {expected}, yaw {yaw}, curb gap {curbGap}");
                    }

                    void Build(RoadNetworkV2 roads = null, RoadEdge? plannedRoad = null, float plannedRoadLift = 0f,
                        ContinuousHeightmap terrain = null)
                    {
                        clear.Invoke(builder, null);
                        build.Invoke(null, new object[] { builder, building, full, false, true, roads, terrain });
                        if (plannedRoad.HasValue)
                            appendApron.Invoke(null, new object[] { builder, building, null, plannedRoad, plannedRoadLift, terrain });
                        rotate.Invoke(builder, new[] { (object)0, Vector3.zero, facing.Invoke(null, new object[] { building }) });
                        apply.Invoke(builder, new object[] { mesh });
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }

            static Vec3 ToVec3(Vector3 v) => new Vec3(v.x, v.y, v.z);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TubeHouseGroundApronClearsARidgeBetweenSamples(bool ridgeAlongRoadAccess)
        {
            var terrain = new ContinuousHeightmap(33, 4f);
            int n = terrain.VertexResolution;
            for (int i = 0; i < n; i++)
                if (ridgeAlongRoadAccess) terrain.SetHeight(16 * n + i, 5f);
                else terrain.SetHeight(i * n + 19, 1.6f);

            const float lotZ = 63.5f, ridgeZ = 76f;
            float lotX = ridgeAlongRoadAccess ? 63.75f : 64f;
            float streetZ = 80.5f + RoadProfile.Get(RoadKind.Street).HalfWidth;
            var road = new RoadEdge
            {
                Kind = RoadKind.Street,
                Curve = CubicBezier3D.Line(new Vec3(52f, 0f, streetZ), new Vec3(76f, 0f, streetZ))
            };
            var building = new BuildingEntity
            {
                Model = BuildingModel.TubeHouse, Type = CellType.Residential, Style = 3, Width = 4f, Depth = 16f,
                Position = new Vec3(lotX, 0f, lotZ), Footprint = Obb2D.FromAngle(new Vec2(lotX, lotZ), 2f, 8f, 0f), Level = 1
            };
            building.Access = BuildingManagerV2.DetachedRoadAccess(building, road);

            var builderType = RuntimeType("XCity.MeshBuilder");
            var builder = Activator.CreateInstance(builderType, true, false);
            var renderer = RuntimeType("XCity.V2.BuildingRendererV2");
            renderer.GetMethod("AppendRoadApron", RuntimeStatic).Invoke(null, new object[] { builder, building, null, road, 0f, terrain });
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var getTriangle = builderType.GetMethod("GetTriangle", instance);
            int count = (int)builderType.GetProperty("TriangleCount", instance).GetValue(builder);
            var ridge = new Vector3(64f - lotX, 0f, ridgeZ - lotZ);
            float surface = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                var args = new object[] { i, null, null, null };
                getTriangle.Invoke(builder, args);
                var origin = (Vector3)args[1];
                var a = (Vector3)args[2] - origin;
                var b = (Vector3)args[3] - origin;
                var p = ridge - origin;
                float determinant = a.x * b.z - a.z * b.x;
                float u = (p.x * b.z - p.z * b.x) / determinant;
                float v = (a.x * p.z - a.z * p.x) / determinant;
                if (u >= -.001f && v >= -.001f && u + v <= 1.001f)
                    surface = Mathf.Max(surface, origin.y + u * a.y + v * b.y);
            }
            Assert.That(surface, Is.GreaterThan(terrain.SampleHeight(64f, ridgeZ)));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void SchoolWingFacadesFaceTheCourtyardForEveryCampusFacing(int facing)
        {
            var wingFacing = RuntimeType("XCity.BuildingMeshFactory").GetMethod("SchoolWingFacing", RuntimeStatic);
            Assert.That(wingFacing, Is.Not.Null);
            for (int side = -1; side <= 1; side += 2)
            {
                int turns = (int)wingFacing.Invoke(null, new object[] { facing, side });
                var inward = Quaternion.Euler(0, facing * 90f, 0) * (Vector3.left * side);
                var facade = Quaternion.Euler(0, turns * 90f, 0) * Vector3.forward;
                Assert.That(Vector3.Dot(facade, inward), Is.EqualTo(1f).Within(.0001f));
            }
        }

        [Test]
        public void ObliqueRaysSelectRenderedDemoDrivewaysAndRoofButLeaveTheRoadPickable()
        {
            var previous = RealTerrainCatalog.Installed;
            try
            {
                RealTerrainCatalog.Installed = new RealTerrainCatalog(
                    JsonUtility.FromJson<RealTerrainManifest>(Resources.Load<TextAsset>("Terrain/catalog").text),
                    id => Resources.Load<TextAsset>("Terrain/" + id).bytes);
                var snapshot = JsonUtility.FromJson<CitySnapshotV2>(Resources.Load<TextAsset>("XCityDemoCityV2").text);
                Assert.That(CitySnapshotV2.Restore(snapshot, out var city), Is.EqualTo(SnapshotLoadResult.Success));

                var builderType = RuntimeType("XCity.MeshBuilder");
                var builder = Activator.CreateInstance(builderType, true, false);
                var rendererType = RuntimeType("XCity.V2.BuildingRendererV2");
                var build = rendererType.GetMethod("BuildLocal", RuntimeStatic);
                var pick = builderType.GetMethod("TryPickSurface", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(pick, Is.Not.Null);

                // Lăng Cô V7 assigns new IDs and moves the market uphill relative to its curb.
                const int marketIndex = 130;
                AssertPick(50, BuildingModel.Factory, new Vector3(.367f, .077f, 10.333f), new Vector3(0, -.574f, .819f));
                AssertPick(marketIndex, BuildingModel.VnWholesaleMarket, new Vector3(8.164f, -.326f, 18.333f), new Vector3(0, -.574f, -.819f));
                AssertPick(340, BuildingModel.VnMechanicalPlant, new Vector3(17.920f, 16.060f, -21.179f), new Vector3(0, -.574f, -.819f));

                city.Buildings.TryGet(new EntityId(marketIndex, 1), out var market);
                Vec3 road = market.Access.RoadPoint - market.Access.OutwardNormal * 3f;
                var marketRotation = Quaternion.Euler(0, -market.YawRadians * Mathf.Rad2Deg, 0);
                var localRoad = marketRotation * (Position(road) - Position(market.Position));
                Assemble(market);
                Assert.That(pick.Invoke(builder, new object[] { new Ray(localRoad + Vector3.up * 30f, Vector3.down), 30.1f }), Is.False);
                Assert.That(new RoadSnapEngine().TryPickRoad(city.Roads, road + new Vec3(0, 30, 0),
                    new Vec3(0, -1, 0), 30.1f, out var roadHit), Is.True);
                Assert.That(roadHit.TargetEdge, Is.EqualTo(market.Access.EdgeId));

                void AssertPick(int index, BuildingModel model, Vector3 local, Vector3 direction)
                {
                    var id = new EntityId(index, 1);
                    Assert.That(city.Buildings.TryGet(id, out var building), Is.True);
                    Assert.That(building.Model, Is.EqualTo(model));
                    var rotation = Quaternion.Euler(0, -building.YawRadians * Mathf.Rad2Deg, 0);
                    Vector3 localDirection = rotation * direction.normalized;
                    var ray = new Ray(local - localDirection * 80f, localDirection);
                    Assemble(building);
                    var pickArgs = new object[] { ray, 80.04f };
                    Assert.That(pick.Invoke(builder, pickArgs), Is.True, model.ToString());
                    Assert.That((float)pickArgs[1], Is.EqualTo(80f).Within(.02f));
                }

                void Assemble(BuildingEntity building)
                {
                    builderType.GetMethod("Clear").Invoke(builder, null);
                    build.Invoke(null, new object[] { builder, building, true, false, true, city.Roads, null });
                }
            }
            finally
            {
                RealTerrainCatalog.Installed = previous;
            }
        }

        [Test]
        public void LegacyDefaultBuildingUsesAResidentialDensityName()
        {
            var legacy = new BuildingEntity { Model = BuildingModel.Default, Type = CellType.Residential, Density = Density.High };

            Assert.That(UiText.InspectorBuildingName(legacy),
                Is.EqualTo(UiText.InspectorBuildingType(CellType.Residential) + " · " + UiText.Density(ZoneDensity.High)));
        }

        [TestCase(false, TestName = "ManualOneMetreSetbackHasAContinuousRoadApron")]
        [TestCase(true, TestName = "ZonedFrontageHasAContinuousRoadApron")]
        public void RoadApronConnectsTheActualFrontageToTheAccessPoint(bool zoned)
        {
            var (buildings, roads, zones, street) = CreateStreet();
            BuildingPlacementUndo placed;
            if (zoned)
            {
                Assert.That(zones.FillEdgeSide(street, 1, ZoneCategory.Residential, ZoneDensity.Low), Is.Positive);
                Assert.That(zones.TryGetSlot(street, 1, 8, 0, out var frontage), Is.True);
                Assert.That(buildings.TryDevelop(frontage, out placed), Is.True);
            }
            else
            {
                Assert.That(buildings.TryPlaceManual(BuildingModel.RowHouse, new Vec2(105, 110), 0, 1, out placed), Is.True);
            }
            Assert.That(buildings.TryGet(placed.BuildingId, out var building), Is.True);
            Assert.That(building.OwnerParcel.IsValid, Is.EqualTo(zoned));
            Assert.That(building.Access.EdgeId, Is.EqualTo(street));

            var rotation = Quaternion.Euler(0, building.YawRadians * Mathf.Rad2Deg, 0);
            var road = Quaternion.Inverse(rotation) * (Position(building.Access.RoadPoint) - Position(building.Position));
            float frontageZ = building.Depth * .5f;
            if (!zoned) Assert.That(road.z - frontageZ, Is.EqualTo(1f).Within(.002f));

            var builderType = RuntimeType("XCity.MeshBuilder");
            var builder = Activator.CreateInstance(builderType, true, false);
            var build = RuntimeType("XCity.V2.BuildingRendererV2").GetMethod("BuildLocal", RuntimeStatic, null,
                new[] { builderType, typeof(BuildingEntity), typeof(bool), typeof(bool), typeof(bool), typeof(RoadNetworkV2),
                    typeof(ContinuousHeightmap) }, null);
            Assert.That(build, Is.Not.Null);
            build.Invoke(null, new object[] { builder, building, true, false, true, roads, null });
            var mesh = new Mesh();
            try
            {
                builderType.GetMethod("ApplyTo").Invoke(builder, new object[] { mesh });
                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                int apronTriangles = 0;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    var a = vertices[triangles[i]];
                    var b = vertices[triangles[i + 1]];
                    var c = vertices[triangles[i + 2]];
                    float near = Mathf.Min(a.z, Mathf.Min(b.z, c.z));
                    float far = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                    bool meetsFrontage = zoned ? near >= Mathf.Min(frontageZ, road.z) - .2f && near <= frontageZ + .02f :
                        Mathf.Abs(near - frontageZ) <= .02f;
                    if (!meetsFrontage || Mathf.Abs(far - road.z) > .02f || far - near < .1f) continue;
                    if (AtCurb(a) || AtCurb(b) || AtCurb(c)) apronTriangles++;
                }
                Assert.That(apronTriangles, Is.GreaterThanOrEqualTo(2));

                bool AtCurb(Vector3 vertex) => Mathf.Abs(vertex.z - road.z) <= .02f && Mathf.Abs(vertex.y - road.y) <= .04f;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [TestCase(1)]
        [TestCase(-1)]
        public void PedestrianFrontageAcceptsTheSidewalkOnTheBuildingSide(int side)
        {
            var (buildings, roads, _, street) = CreateStreet();
            Assert.That(roads.TryGetEdge(street, out var road), Is.True);
            var access = buildings.FindNearbyRoadAccess(new Vec2(105, 100 + side * 10), 24f);
            Assert.That(access.EdgeId, Is.EqualTo(street));
            road.Curve.SampleAtDistance(access.Distance, out var center, out _);
            float sidewalkOffset = RoadProfile.SidewalkCenterOffset(RoadProfile.Get(road));
            var findsFrontage = RuntimeType("XCity.V2.CityWorldV2").GetMethod("IsOnFrontageSide", RuntimeStatic);

            Assert.That(findsFrontage.Invoke(null, new object[] { center + access.OutwardNormal * sidewalkOffset, access, roads }), Is.True);
            Assert.That(findsFrontage.Invoke(null, new object[] { center - access.OutwardNormal * sidewalkOffset, access, roads }), Is.False);
        }

        [TestCase(2, 1)]
        [TestCase(2, -1)]
        [TestCase(4, 1)]
        [TestCase(4, -1)]
        [TestCase(6, 1)]
        [TestCase(6, -1)]
        public void ResidentSidewalkAccessUsesWalkingCenterline(int lanes, int side)
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            var city = new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);
            var a = new Vec3(30, 0, 100);
            var b = new Vec3(360, 0, 100);
            var id = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b),
                RoadKind.Street, laneFlags: RoadProfile.EncodeLaneFlags(0, lanes, false));
            var access = city.Buildings.FindNearbyRoadAccess(new Vec2(105, 100 - side * 18), 30f);
            Assert.That(access.EdgeId, Is.EqualTo(id));
            Assert.That(access.Side, Is.EqualTo(side));
            Assert.That(roads.TryGetEdge(id, out var edge), Is.True);
            var profile = RoadProfile.Get(edge);
            Assert.That(profile.Lanes.Length, Is.EqualTo(lanes));
            edge.Curve.SampleAtDistance(access.Distance, out var center, out _);
            var expected = center + access.OutwardNormal * RoadProfile.SidewalkCenterOffset(profile);
            var actual = ResidentAccess(city, access);
            Assert.That(Vec2.Distance(actual, new Vec2(expected.X, expected.Z)), Is.LessThan(.01f));
        }

        private static Vec2 ResidentAccess(RestoredCityV2 city, RoadAccessPoint access)
        {
            // Supply only the restored city, without creating renderers or changing global shaders.
            var type = RuntimeType("XCity.V2.CityWorldV2");
            var world = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            type.GetField("<City>k__BackingField", flags).SetValue(world, city);
            return (Vec2)type.GetMethod("SidewalkAccess", flags).Invoke(world, new object[] { access });
        }

        private static Vector3 Position(Vec3 position) => new Vector3(position.X, position.Y, position.Z);

        private static (BuildingManagerV2 Buildings, RoadNetworkV2 Roads, ZoneStripSystem Zones, EntityId Street) CreateStreet()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(30, 0, 100);
            var b = new Vec3(360, 0, 100);
            var street = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, terrain);
            zones.SyncWithRoadNetwork();
            return (new BuildingManagerV2(roads, terrain, 500_000, zones), roads, zones, street);
        }
    }
}
