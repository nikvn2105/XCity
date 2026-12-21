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
