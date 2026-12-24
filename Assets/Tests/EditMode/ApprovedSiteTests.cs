using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using XCity.V2;

namespace XCity.EditModeTests
{
    public sealed class ApprovedSiteTests
    {
        [TestCase(BuildingModel.CityTheatre, 32, 24, 12f)]
        [TestCase(BuildingModel.HistoryMuseum, 28, 24, 10f)]
        public void VenueHasReliefBelowTheEavesOnBothSidesAndBack(BuildingModel model, int width, int depth, float height)
        {
            var venue = new BuildingEntity
            {
                Type = CellType.CivicService, Model = model, Width = width, Depth = depth, Height = height, Level = 1
            };
            var (v, indices) = Geometry(venue, true);
            bool theatre = model == BuildingModel.CityTheatre;
            float half = theatre ? 12f : 11.2f;
            const float rear = 10.5f, projection = .12f;
            Assert.That(HasProjection(Vector3.left, half), Is.True, "-X wall");
            Assert.That(HasProjection(Vector3.right, !theatre ? 11.85f : half), Is.True, "+X wall");
            Assert.That(HasProjection(Vector3.back, rear), Is.True, "rear wall");

            bool HasProjection(Vector3 normal, float wall)
            {
                // Sample a horizontal cut through the occupied storey, away from roof caps, trees and the lobby.
                const float cut = 2f;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    Vector3 a = v[indices[i]], b = v[indices[i + 1]], c = v[indices[i + 2]];
                    if (Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > cut || Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < cut) continue;
                    if (Mathf.Max(a.z, Mathf.Max(b.z, c.z)) > 3f) continue;
                    float d = Vector3.Dot(normal, a);
                    if (d >= wall + projection && Mathf.Abs(Vector3.Dot(normal, b) - d) < .001f &&
                        Mathf.Abs(Vector3.Dot(normal, c) - d) < .001f) return true;
                }
                return false;
            }
        }

        private static IEnumerable OfficeLots()
        {
            for (int style = 0; style < 3; style++)
            for (int level = 1; level <= 3; level++)
            {
                yield return new TestCaseData(style, level, 24, 28);
                if (level > 1) yield return new TestCaseData(style, level, 16, 20);
            }
        }

        [TestCaseSource(nameof(OfficeLots))]
        public void OfficeKeepsPodiumAndRoofAtBothDetailLevels(int style, int level, int width, int depth)
        {
            const BuildingModel model = BuildingModel.Office;
            int initialLevel = width == 16 ? 2 : 1;
            float height = BuildingCatalog.Get(model).Height;
            var lot = new BuildingEntity
            {
                Model = model, Type = CellType.Commercial, Density = BuildingCatalog.DensityOf(model),
                Width = width, Depth = depth, Style = (byte)style, Level = (byte)level,
                Height = height * BuildingManagerV2.CatalogHeightScale(model, CellType.Commercial) +
                    BuildingManagerV2.CommercialStorey * (level - initialLevel)
            };
            var (near, nearIndices) = Geometry(lot, true);
            var (far, farIndices) = Geometry(lot, false);
            float roof = CheckLot(near);
            Assert.That(Array.Exists(far, p => Mathf.Abs(p.y - BuildingManagerV2.CommercialGround) < .05f),
                Is.True, "missing office podium");
            Assert.That(Array.Exists(far, p => p.y > roof - .05f && Mathf.Abs(p.x) < width * .3f),
                Is.True, "missing recessed roof");
            Assert.That(CheckLot(far), Is.EqualTo(roof).Within(.5f));
            Assert.That(farIndices.Length, Is.LessThan(nearIndices.Length));
            Assert.That(farIndices.Length / 3, Is.LessThanOrEqualTo(150));
            Assert.That(Array.Exists(far, p => p.y > 1f && p.y < roof - .15f), Is.True, "missing eave or setback");

            float CheckLot(Vector3[] points)
            {
                float top = 0;
                foreach (var p in points)
                {
                    if (!float.IsFinite(p.sqrMagnitude) || Mathf.Abs(p.x) > width * .5f + .001f ||
                        Mathf.Abs(p.z) > depth * .5f + .001f) Assert.Fail($"Outside lot at {p}");
                    top = Mathf.Max(top, p.y);
                }
                return top;
            }
        }

        [TestCase(BuildingModel.LargePark, 24, 24)]
        [TestCase(BuildingModel.BotanicalGarden, 36, 28)]
        public void ExpandedParkHasShelterBeyondBothSidesOfLoop(BuildingModel model, int width, int depth)
        {
            var lot = new BuildingEntity
            {
                Model = model, Type = CellType.CivicService, Width = width, Depth = depth, Level = 1, Height = 1.5f
            };
            foreach (bool full in new[] { true, false })
            {
                var (points, _) = Geometry(lot, full);
                foreach (int side in new[] { -1, 1 })
                    Assert.That(Array.Exists(points, p => p.x * side > width * .5f - 3f && p.y > 2f),
                        Is.True, $"Unshaded edge {side}, full={full}");
            }
        }

        private static (Vector3[], int[]) Geometry(BuildingEntity building, bool full)
        {
            var type = Type.GetType("XCity.MeshBuilder, Assembly-CSharp", true);
            var builder = Activator.CreateInstance(type, true, false);
            var renderer = Type.GetType("XCity.V2.BuildingRendererV2, Assembly-CSharp", true);
            renderer.GetMethod("BuildLocal", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { builder, building, full, false, true, null, null });
            var mesh = new Mesh();
            try
            {
                type.GetMethod("ApplyTo").Invoke(builder, new object[] { mesh });
                return (mesh.vertices, mesh.triangles);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
    }
}
