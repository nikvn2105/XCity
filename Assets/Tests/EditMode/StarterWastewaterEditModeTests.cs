using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using XCity.V2;

namespace XCity.EditModeTests
{
    public sealed class StarterWastewaterEditModeTests
    {
        private const BindingFlags StaticMethods = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void OnlyTheTwoOutfallsCrossTheBank(bool full, bool upgraded)
        {
            var station = new BuildingEntity
            {
                Model = BuildingModel.SewagePlant, Type = CellType.CivicService, Level = 1,
                Width = 16, Depth = 12, Height = 5, HasUtilityModule = upgraded
            };
            var renderer = Type.GetType("XCity.V2.BuildingRendererV2, Assembly-CSharp", true);
            var metric = renderer.GetMethod("UsesMetricUtilityMesh", StaticMethods);
            Assert.That(metric.Invoke(null, new object[] { station }), Is.True);
            var fixedMesh = Vertices(station, full, false);
            CheckOutfalls(fixedMesh);
            var rotatingMesh = Vertices(station, full, true);
            CheckOutfalls(rotatingMesh);
            Assert.That(rotatingMesh.Length, Is.LessThan(fixedMesh.Length), "The animated scraper must replace the fixed arm.");
        }

        [TestCase(4, true)]
        [TestCase(4, false)]
        [TestCase(8, true)]
        [TestCase(8, false)]
        public void PumpAnnexStaysOnItsOwnParcel(int size, bool full)
        {
            var child = new BuildingEntity
            {
                Model = BuildingModel.SewagePlant, Type = CellType.BuildingPart, Level = 1,
                ExtensionKind = BuildingExtensionKind.PumpModule, ParentBuildingId = new V2.EntityId(1, 1),
                Width = size, Depth = size, Height = 4
            };
            var vertices = Vertices(child, full, false);
            Assert.That(vertices, Is.Not.Empty);
            float half = size * .5f + .01f;
            foreach (var point in vertices)
                if (!(Mathf.Abs(point.x) <= half && Mathf.Abs(point.z) <= half && point.y <= 4.01f))
                    Assert.Fail($"Pump module exceeds {size} m parcel at {point}");
        }

        [TestCase(BuildingModel.SewagePlant, 16, 1)]
        [TestCase(BuildingModel.SewagePlant, 24, 2)]
        [TestCase(BuildingModel.WastewaterWorks, 48, 4)]
        public void ScraperSweepStaysInsideTheTankYard(BuildingModel model, int width, int count)
        {
            var factory = Type.GetType("XCity.BuildingMeshFactory, Assembly-CSharp", true);
            var lookup = factory.GetMethod("TryUtilityScraper", StaticMethods);
            float depth = width == 16 ? 12 : width == 24 ? 16 : 36;
            for (int i = 0; i <= count; i++)
            {
                object[] args = { model, (float)width, i, null, null };
                Assert.That(lookup.Invoke(null, args), Is.EqualTo(i < count));
                if (i == count) break;
                var pivot = (Vector3)args[3];
                float radius = (float)args[4];
                Assert.That(radius, Is.Positive);
                Assert.That(Mathf.Abs(pivot.x) + radius, Is.LessThan(width * .5f));
                Assert.That(Mathf.Abs(pivot.z) + radius, Is.LessThan(depth * .5f));
            }
        }

        private static Vector3[] Vertices(BuildingEntity station, bool full, bool animate)
        {
            var renderer = Type.GetType("XCity.V2.BuildingRendererV2, Assembly-CSharp", true);
            var builderType = Type.GetType("XCity.MeshBuilder, Assembly-CSharp", true);
            var builder = Activator.CreateInstance(builderType, true, false);
            var build = renderer.GetMethod("BuildLocal", StaticMethods);
            build.Invoke(null, new object[] { builder, station, full, animate, true, null, null });
            var mesh = new Mesh();
            try
            {
                builderType.GetMethod("ApplyTo").Invoke(builder, new object[] { mesh });
                return mesh.vertices;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        private static void CheckOutfalls(Vector3[] vertices)
        {
            const BuildingModel model = BuildingModel.SewagePlant;
            const float bank = -6f, tolerance = .01f, pipeEnvelope = .6f;
            const float mouth = bank - BuildingCatalog.UtilityPipeReach;
            float left = BuildingCatalog.UtilityPipeOffset(model, 0);
            float right = BuildingCatalog.UtilityPipeOffset(model, 1);
            bool leftSubmerged = false, rightSubmerged = false;
            foreach (var point in vertices)
            {
                if (!(Mathf.Abs(point.x) <= 8 + tolerance && point.z <= 6 + tolerance && point.z >= mouth - pipeEnvelope))
                    Assert.Fail($"Vertex outside station or outfall reach: {point}");
                if (point.z >= bank - tolerance) continue;
                bool first = Mathf.Abs(point.x - left) <= pipeEnvelope;
                bool second = Mathf.Abs(point.x - right) <= pipeEnvelope;
                if (!first && !second) Assert.Fail($"Unexpected bank crossing: {point}");
                if (point.z > mouth + tolerance || point.y >= 0) continue;
                leftSubmerged |= first;
                rightSubmerged |= second;
            }
            Assert.That(leftSubmerged && rightSubmerged, Is.True, "Both pipes must reach the water on local -Z.");
        }
    }
}
