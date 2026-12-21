using System;
using System.Reflection;
using System.Runtime.Serialization;
using NUnit.Framework;
using UnityEngine;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity.EditModeTests
{
    public sealed class RailClearanceEditModeTests
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly Type World = Type.GetType("XCity.V2.CityWorldV2, Assembly-CSharp", true);

        // Exercise the actual tool commands without creating the world renderer, audio or scene.
        // Only the city, endpoint scratch buffers and command history participate in this path.
        private static object TrackTool(RestoredCityV2 city)
        {
            var world = FormatterServices.GetUninitializedObject(World);
            World.GetField("<City>k__BackingField", Instance).SetValue(world, city);
            foreach (string name in new[] { "_hits", "_stationSnapScratch", "_undo", "_redo" })
            {
                var field = World.GetField(name, Instance);
                field.SetValue(world, Activator.CreateInstance(field.FieldType));
            }
            return world;
        }

        private static int Quote(object world, Vec3 a, Vec3 b, bool pair, bool metro)
        {
            var curve = typeof(CubicBezier3D).MakeByRefType();
            var method = World.GetMethod("QuoteTrack", Instance, null,
                new[] { typeof(Vec3), typeof(Vec3), typeof(bool), curve, curve, typeof(bool) }, null);
            return (int)method.Invoke(world, new object[] { a, b, pair, null, null, metro });
        }

        private static bool Run(object world, string method, params object[] args) =>
            (bool)World.GetMethod(method, Instance).Invoke(world, args);

        private static Mesh AtSite(BuildingManagerV2 buildings, BuildingEntity wing, bool full)
        {
            var type = Type.GetType("XCity.MeshBuilder, Assembly-CSharp", true);
            var builder = Activator.CreateInstance(type, true, false);
            var renderer = Type.GetType("XCity.V2.BuildingRendererV2, Assembly-CSharp", true);
            renderer.GetMethod("BuildAtSite", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { builder, wing, full, buildings,
                    new System.Collections.Generic.List<EntityId>(), false, true, buildings.Roads, buildings.Terrain });
            var mesh = new Mesh();
            type.GetMethod("ApplyTo").Invoke(builder, new object[] { mesh });
            return mesh;
        }

        // Intersect the actual walking surface, including the low-detail inclined flights.
        private static float Surface(Vector3[] vertices, int[] indices, float x, float z)
        {
            float y = float.NegativeInfinity;
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = vertices[indices[i]];
                var u = vertices[indices[i + 1]] - a;
                var v = vertices[indices[i + 2]] - a;
                float det = u.x * v.z - u.z * v.x;
                if (Mathf.Abs(det) < 1e-6f) continue;
                float s = ((x - a.x) * v.z - (z - a.z) * v.x) / det;
                float t = ((z - a.z) * u.x - (x - a.x) * u.z) / det;
                if (s >= -.0001f && t >= -.0001f && s + t <= 1.0001f)
                    y = Mathf.Max(y, a.y + u.y * s + v.y * t);
            }
            return y;
        }

        [TestCase(true, true, 0f)]
        [TestCase(false, true, .025f)]
        [TestCase(true, false, 0f)]
        [TestCase(false, false, .025f)]
        public void SmallFreightYard_ConnectsSillsToStation(bool full, bool tracks, float slope)
        {
            var terrain = new ContinuousHeightmap(129, 4);
            for (int i = 0; i < 129 * 129; i++)
                terrain.SetHeight(i, 5 + slope * Mathf.Max(0, (tracks ? i / 129 : i % 129) * 4 - 216));
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(20, 5, 200);
            var b = new Vec3(490, 5, 200);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            var rail = new RailNetworkV2(terrain.WorldSize);
            var city = new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic, rail, null, null, default);
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(250, 208), 0, 1, out var placed));
            Assert.True(buildings.TryGet(placed.BuildingId, out var station));
            if (tracks)
            {
                float z = station.Position.Z + 2;
                Assert.True(Run(TrackTool(city), "TryBuildTrack", new Vec3(50, 5, z), new Vec3(450, 5, z), true, false));
            }
            const BuildingExtensionKind shed = BuildingExtensionKind.FreightPlatformWing;
            int cash = buildings.Money;
            Assert.True(buildings.TryQuoteExtension(station.Id, "P", shed, out var quote, out _));
            Check(buildings, quote);
            Assert.AreEqual(cash, buildings.Money);
            Assert.True(buildings.TryAttachExtension(station.Id, "P", shed, out var buy));
            Assert.True(buildings.TryGet(buy.BuildingId, out var wing));
            Check(buildings, wing);
            int paid = buildings.Money;
            Assert.AreEqual(CampusCatalog.ExtensionCost(shed), cash - paid);
            Assert.True(buy.Undo());
            Assert.False(buildings.TryGet(wing.Id, out _));
            Assert.AreEqual(cash, buildings.Money);
            Assert.True(buy.Redo());
            Assert.AreEqual(SnapshotLoadResult.Success, CitySnapshotV2.Restore(CitySnapshotV2.Capture(city), out var restored));
            Assert.True(restored.Buildings.TryGet(wing.Id, out var loaded));
            Assert.AreEqual(paid, restored.Buildings.Money);
            Check(restored.Buildings, loaded);
            Assert.True(buildings.TryRemoveBuilding(wing.Id, out var restore, out _));
            Assert.AreEqual(0, buildings.CountExtensions(station.Id));
            Assert.True(restore());
            Check(buildings, wing);

            if (!tracks)
            {
                Assert.True(buildings.TryPlaceCustomPark(new[] { new Vec2(232, 209), new Vec2(241, 209),
                    new Vec2(241, 225), new Vec2(232, 225) }, out var park));
                CheckBlocked();
                Assert.True(park.Undo());
                Check(buildings, wing);
            }
            var left = new Vec3(210, 5, 221);
            var right = new Vec3(280, 5, 221);
            roads.AddEdge(roads.AddNode(left), roads.AddNode(right), CubicBezier3D.Line(left, right), RoadKind.Pedestrian);
            CheckBlocked();

            void CheckBlocked()
            {
                var mesh = AtSite(buildings, wing, full);
                try { Assert.LessOrEqual(mesh.bounds.max.z, 4.01f, "No path through another lot or road"); }
                finally { UnityEngine.Object.DestroyImmediate(mesh); }
            }

            void Check(BuildingManagerV2 manager, BuildingEntity part)
            {
                Assert.AreEqual(1, manager.Roads.EdgeCount);
                var mesh = AtSite(manager, part, full);
                try
                {
                    var vertices = mesh.vertices;
                    var indices = mesh.triangles;
                    float offset = part.Position.Y - station.Position.Y;
                    foreach (float x in new[] { -3.24f, 0, 3.24f })
                        Assert.AreEqual(.82f, Surface(vertices, indices, x, 1.15f), .025f, "Level apron at each sill");
                    float previous = .82f;
                    float end = tracks ? 24.62f : 21.68f;
                    for (float z = 1.25f; z < end; z += .09f)
                        Step(3.6f, z);
                    if (tracks)
                    {
                        for (float x = 3.58f; x > -4; x -= .09f)
                            Step(x, end);
                        // The rails stay level at Y=5 even when the station lot is higher.
                        Assert.AreEqual(5f + 1.67f, previous + part.Position.Y, .02f, "Meet the existing boarding strip");
                    }
                    else Assert.AreEqual(1.74f, previous + offset, .03f, "No bridge without tracks");
                    Assert.Less(mesh.bounds.max.z, 25f, "Stay inside the curb");
                    if (!tracks) return;
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        var p = vertices[indices[i]];
                        var q = vertices[indices[i + 1]];
                        var r = vertices[indices[i + 2]];
                        if (Mathf.Max(p.z, Mathf.Max(q.z, r.z)) < 16.45f ||
                            Mathf.Min(p.z, Mathf.Min(q.z, r.z)) > 23.55f) continue;
                        Assert.Greater(Mathf.Min(p.y, Mathf.Min(q.y, r.y)) + part.Position.Y, 5f + 4.9f, "Car clearance");
                    }

                    void Step(float x, float z)
                    {
                        float y = Surface(vertices, indices, x, z);
                        Assert.LessOrEqual(Mathf.Abs(y - previous), .20f, $"Discontinuity at {x},{z}");
                        previous = y;
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(mesh); }
            }
        }

        // Cut the actual triangles at body height. On this flat, axis-aligned site
        // the proposed track spans the entire wing along X. A roof above the slice
        // and paving below it cannot produce a hit, unlike a mesh bounds check.
        private static float WallOverlap(BuildingEntity wing, float trackZ)
        {
            var builderType = Type.GetType("XCity.MeshBuilder, Assembly-CSharp", true);
            var builder = Activator.CreateInstance(builderType, true, false);
            var renderer = Type.GetType("XCity.V2.BuildingRendererV2, Assembly-CSharp", true);
            renderer.GetMethod("BuildLocal", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { builder, wing, true, false, true, null, null });
            var mesh = new Mesh();
            try
            {
                builderType.GetMethod("ApplyTo").Invoke(builder, new object[] { mesh });
                var vertices = mesh.vertices;
                var indices = mesh.triangles;
                float height = 2.36f - wing.Position.Y;
                float halfWidth = RailStockCatalog.Get(RailStockId.PassengerHardSeat).Width * .5f - .1f;
                float maxOverlap = 0;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
                    for (int j = 0; j < 3; j++)
                    {
                        var a = vertices[indices[i + j]];
                        var b = vertices[indices[i + (j + 1) % 3]];
                        if ((a.y < height) == (b.y < height)) continue;
                        var p = Vector3.Lerp(a, b, (height - a.y) / (b.y - a.y));
                        float z = wing.Position.Z + p.x * wing.Footprint.Sin + p.z * wing.Footprint.Cos;
                        lo = Mathf.Min(lo, z);
                        hi = Mathf.Max(hi, z);
                    }
                    float overlap = Mathf.Min(hi, trackZ + halfWidth) - Mathf.Max(lo, trackZ - halfWidth);
                    maxOverlap = Mathf.Max(maxOverlap, overlap);
                }
                return maxOverlap;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [TestCase(BuildingModel.RailStation, false, false)]
        [TestCase(BuildingModel.RailStation, true, false)]
        [TestCase(BuildingModel.LargeRailStation, false, false)]
        [TestCase(BuildingModel.LargeRailStation, true, false)]
        [TestCase(BuildingModel.RailStation, false, true)]
        [TestCase(BuildingModel.LargeRailStation, false, true)]
        public void PaidFreightWing_TrackQuoteAndCommitAgreeWithoutPartialCharges(
            BuildingModel model, bool secondOnly, bool metro)
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var left = new Vec3(20, 0, 200);
            var right = new Vec3(490, 0, 200);
            roads.AddEdge(roads.AddNode(left), roads.AddNode(right), CubicBezier3D.Line(left, right), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            var rail = new RailNetworkV2(terrain.WorldSize);
            var city = new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic, rail, null, null, default);
            var world = TrackTool(city);
            var point = new Vec2(250, model == BuildingModel.RailStation ? 208 : 212);
            Assert.IsTrue(buildings.TryPlaceManual(model, point, 0, 1, out var station));
            Assert.IsTrue(buildings.TryAttachExtension(station.BuildingId, "P",
                BuildingExtensionKind.FreightPlatformWing, out var purchase));
            Assert.IsTrue(buildings.TryGet(purchase.BuildingId, out var wing));
            World.GetMethod("RememberChange", Instance).Invoke(world,
                new object[] { new Func<bool>(purchase.Undo), new Func<bool>(purchase.Redo) });

            // Along +X the second player-drawn edge is 4 m towards -Z. Aim at the shed,
            // even if the slot moves later. With secondOnly the first track misses the entire lot.
            float z = wing.Position.Z + (secondOnly ? wing.Depth * .5f + 1.8f : 2f);
            var a = new Vec3(50, 0, z);
            var b = new Vec3(450, 0, z);
            int paid = buildings.Money;
            float overlap = WallOverlap(wing, secondOnly ? z - TransportRules.ParallelRailSpacing : z);
            Assert.Greater(overlap, 0f, "The surface control must cross the actual freight wall.");
            TestContext.WriteLine($"Surface wall overlap on one triangle at y=2.36 m: {overlap:F3} m");
            if (secondOnly) Assert.Greater(Quote(world, a, b, false, false), 0);
            int price = Quote(world, a, b, true, metro);
            Assert.AreEqual(paid, buildings.Money);
            Assert.IsEmpty(rail.Edges);
            bool built = Run(world, "TryBuildTrack", a, b, true, metro);
            Assert.AreEqual(metro, built, $"price={price}, edges={rail.Edges.Count}, charged={paid - buildings.Money}");
            if (metro)
            {
                Assert.Greater(price, 0);
                Assert.AreEqual(paid - price, buildings.Money);
                Assert.AreEqual(1, rail.Edges.Count);
                Assert.IsTrue(rail.TryGetEdge(rail.Edges[0], out var tunnel));
                Assert.IsTrue(tunnel.IsUnderground);
                Assert.IsTrue(Run(world, "UndoTerrain"));
                Assert.IsEmpty(rail.Edges);
                Assert.AreEqual(paid, buildings.Money);
                Assert.IsTrue(Run(world, "RedoBuild"));
                Assert.AreEqual(paid - price, buildings.Money);
                Assert.IsTrue(rail.TryGetEdge(tunnel.Id, out _));
            }
            else
            {
                Assert.Less(price, 0);
                Assert.AreEqual(paid, buildings.Money);
                Assert.IsEmpty(rail.Edges);
                var nodes = new System.Collections.Generic.List<EntityId>();
                rail.CopyNodeIds(nodes);
                Assert.IsEmpty(nodes);
                // A rejected drag must not consume the previous undo entry.
                Assert.IsTrue(Run(world, "UndoTerrain"));
                Assert.IsFalse(buildings.TryGet(purchase.BuildingId, out _));
                Assert.IsTrue(Run(world, "RedoBuild"));
                Assert.AreEqual(paid, buildings.Money);
            }
            Assert.IsTrue(buildings.TryGet(purchase.BuildingId, out var restored));
            Assert.AreEqual(wing.Position, restored.Position);
            Assert.AreEqual(station.BuildingId, restored.ParentBuildingId);
        }

    }
}
