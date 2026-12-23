using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using XCity.V2;

namespace XCity.EditModeTests
{
    public sealed class BuildingFacadeEditModeTests
    {
        [TestCase(BuildingModel.BusStop)]
        [TestCase(BuildingModel.MetroStation)]
        [TestCase(BuildingModel.Harbor)]
        [TestCase(BuildingModel.RiceFarm)]
        [TestCase(BuildingModel.VegetableFarm)]
        [TestCase(BuildingModel.ClockTower)]
        [TestCase(BuildingModel.SmallPark)]
        [TestCase(BuildingModel.Plaza)]
        public void FixedSitesFillTheLotWithoutCrossingTheCurb(BuildingModel model)
        {
            var size = BuildingManagerV2.ManualDimensions(model);
            var lot = new BuildingEntity
            {
                Model = model, Type = BuildingCatalog.Get(model).Type, Width = size.Width, Depth = size.Depth,
                Height = BuildingCatalog.Get(model).Height, Level = 1
            };
            foreach (bool full in new[] { false, true })
            {
                var points = Geometry(lot, full).Item1;
                Assert.That(points.Length, Is.GreaterThan(0));
                var bounds = new Bounds(points[0], Vector3.zero);
                foreach (var point in points)
                {
                    Assert.IsTrue(float.IsFinite(point.sqrMagnitude));
                    bounds.Encapsulate(point);
                }
                Assert.AreEqual(-size.Width / 2, bounds.min.x, .01f);
                Assert.AreEqual(size.Width / 2, bounds.max.x, .01f);
                Assert.AreEqual(size.Depth / 2, bounds.max.z, .01f);
                float pier = model == BuildingModel.Harbor ? 8 : 0;
                Assert.AreEqual(-size.Depth / 2 - pier, bounds.min.z, .01f);
            }
        }

        private static IEnumerable CommercialLots()
        {
            foreach (var model in new[] { BuildingModel.Market, BuildingModel.NightMarket })
            for (int style = 0; style < 3; style++)
            for (int level = 1; level <= 3; level++)
            {
                yield return new TestCaseData(model, style, level, 16, 20);
                yield return new TestCaseData(model, style, level, 24, model == BuildingModel.Market ? 32 : 40);
            }
        }

        [TestCaseSource(nameof(CommercialLots))]
        public void CommercialOverviewRetainsRoofAndNightIdentityWithinLot(BuildingModel model, int style,
            int level, int width, int depth)
        {
            var lot = new BuildingEntity
            {
                Model = model, Type = CellType.Commercial, Density = BuildingCatalog.DensityOf(model),
                Width = width, Depth = depth, Style = (byte)style, Level = (byte)level,
                Height = 2.3f * BuildingManagerV2.CatalogHeightScale(model, CellType.Commercial) +
                    BuildingManagerV2.CommercialStorey * (level - 1)
            };
            var (near, nearIndices, _) = Geometry(lot, true);
            var (far, farIndices, colors) = Geometry(lot, false);
            float roof = CheckLot(near);
            // Legacy snapshots may supply a multi-storey height. Both LODs must ignore it.
            Assert.That(farIndices.Length / 3, Is.LessThanOrEqualTo(style == 2 ? 68 : 62));
            Assert.That(roof, Is.LessThanOrEqualTo(5.76f));
            Assert.That(roof, Is.GreaterThan(2.5f));
            lot.Height = 5.75f;
            CollectionAssert.AreEqual(near, Geometry(lot, true).Item1);
            CollectionAssert.AreEqual(far, Geometry(lot, false).Item1);
            if (level > 1)
            {
                lot.Level--;
                var previous = Geometry(lot, true);
                Assert.That(nearIndices.Length, Is.GreaterThan(previous.Item2.Length),
                    "Upgrades should add ground-level detail");
            }
            Assert.That(CheckLot(far), Is.EqualTo(roof).Within(.5f));
            Assert.That(farIndices.Length, Is.LessThan(nearIndices.Length));
            Assert.That(farIndices.Length / 3, Is.LessThanOrEqualTo(150));
            Assert.That(Array.Exists(far, p => p.y > 1f && p.y < roof - .15f), Is.True, "missing eave or setback");
            if (model == BuildingModel.NightMarket)
                Assert.That(Array.Exists(colors, c => c.a == 0), Is.True, "no night emission");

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

        [TestCase(true, 1)]
        [TestCase(true, 2)]
        [TestCase(true, 3)]
        [TestCase(false, 1)]
        [TestCase(false, 2)]
        [TestCase(false, 3)]
        public void WholesaleServiceFacesHaveReliefAndKeepDockClear(bool full, int level)
        {
            var lot = new BuildingEntity
            {
                Model = BuildingModel.VnWholesaleMarket, Type = CellType.Commercial,
                Width = 48, Depth = 36, Level = (byte)level, Height = 11.5f
            };
            var (points, indices, _) = Geometry(lot, full);
            CheckAccess(points, indices);
            // The lower core extends 12 cm beyond the rear slab. Exclude the old yard shed and pallets.
            Assert.That(HasPanel(Vector3.back, -7f, -3f, 9.60f, 10.06f, 2f), Is.True, "west receiving bay");
            Assert.That(HasPanel(Vector3.back, -3f, 3f, 9.60f, 10.06f, 2f), Is.True, "centre bay");
            Assert.That(HasPanel(Vector3.back, 4f, 12f, 9.60f, 10.06f, 2f), Is.True, "east bay");
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * 16.41f;
                Assert.That(HasPanel(Vector3.forward, x - 2.2f, x + 2.2f, 5.49f, 6.4f, 2f), Is.True, $"front kiosk {side}");
                Assert.That(HasPanel(Vector3.back, x - 2.2f, x + 2.2f, 8.37f, 9.2f, 2f), Is.True, $"rear kiosk {side}");
                Assert.That(HasPanel(Vector3.right * side, -8f, 5f, 12.59f, 13f, 5.2f), Is.True, $"high vent {side}");
            }

            lot.UpgradeFlags = BuildingUpgradeFlags.ParkingOrDockBoost;
            var (upgraded, boostedIndices, _) = Geometry(lot, full);
            CheckAccess(upgraded, boostedIndices);
            foreach (int side in new[] { -1, 1 })
                Assert.That(Array.Exists(upgraded, p => Mathf.Abs(p.x - side * 4.5f) < .02f &&
                    Mathf.Abs(p.z + 12.88f) < .04f && Mathf.Abs(p.y - 4.785f) < .02f),
                    Is.True, $"dock roof corner {side}");

            lot.UpgradeFlags |= BuildingUpgradeFlags.SolarRoof | BuildingUpgradeFlags.EfficiencyOrGlow;
            var combined = Geometry(lot, full);
            CheckAccess(combined.Item1, combined.Item2);

            void CheckAccess(Vector3[] vertices, int[] triangles)
            {
                // Conservative triangle bounds against the swept lane and the marked apron.
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                    Vector3 lo = Vector3.Min(a, Vector3.Min(b, c)), hi = Vector3.Max(a, Vector3.Max(b, c));
                    if (hi.y <= .08f || lo.y >= 3.2f) continue;
                    if (hi.x > -23.2f && lo.x < -19.2f && hi.z > -16.56f && lo.z < 17.9f ||
                        hi.x > -20.16f && lo.x < -1.92f && hi.z > -16.56f && lo.z < -10.08f)
                        Assert.Fail($"Blocked delivery route {lo} to {hi}");
                }

                // Cast from the yard along +Z. Include backfaces so reversed winding fails too.
                foreach (float center in new[] { -12.75f, -9.33f })
                for (int column = -5; column <= 5; column++)
                for (int row = 0; row < 11; row++)
                {
                    float x = center + column * .24f, y = .55f + row * .24f;
                    float first = float.PositiveInfinity, facing = 0f;
                    for (int i = 0; i < triangles.Length; i += 3)
                    {
                        Vector3 a = vertices[triangles[i]];
                        Vector3 u = vertices[triangles[i + 1]] - a, v = vertices[triangles[i + 2]] - a;
                        Vector3 n = Vector3.Cross(u, v);
                        if (Mathf.Abs(n.z) < 1e-6f) continue;
                        float r = ((x - a.x) * v.y - (y - a.y) * v.x) / n.z;
                        float t = ((y - a.y) * u.x - (x - a.x) * u.y) / n.z;
                        if (r < -.0001f || t < -.0001f || r + t > 1.0001f) continue;
                        float z = a.z + r * u.z + t * v.z;
                        if (z >= first) continue;
                        first = z;
                        facing = n.normalized.z;
                    }
                    Assert.That(first, Is.InRange(-9.75f, -9.60f), $"shutter at {x}, {y}");
                    Assert.That(facing, Is.LessThan(-.99f), $"shutter winding at {x}, {y}");
                }
            }

            bool HasPanel(Vector3 normal, float start, float end, float near, float far, float cut)
            {
                for (int i = 0; i < indices.Length; i += 3)
                {
                    Vector3 a = points[indices[i]], b = points[indices[i + 1]], c = points[indices[i + 2]];
                    float d = Vector3.Dot(a, normal);
                    if (d < near || d > far || Mathf.Abs(Vector3.Dot(b - a, normal)) > .01f ||
                        Mathf.Abs(Vector3.Dot(c - a, normal)) > .01f) continue;
                    if (Mathf.Min(a.y, Mathf.Min(b.y, c.y)) >= cut || Mathf.Max(a.y, Mathf.Max(b.y, c.y)) <= cut) continue;
                    float u = normal.x == 0 ? a.x : a.z;
                    float v = normal.x == 0 ? b.x : b.z;
                    float w = normal.x == 0 ? c.x : c.z;
                    float lo = Mathf.Min(u, Mathf.Min(v, w)), hi = Mathf.Max(u, Mathf.Max(v, w));
                    if (lo >= start && hi <= end && hi - lo > .14f) return true;
                }
                return false;
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WholesaleHallKeepsItsVaultAtEveryLevel(bool full)
        {
            var lot = new BuildingEntity
            {
                Model = BuildingModel.VnWholesaleMarket, Type = CellType.Commercial,
                Width = 48, Depth = 36, Level = 1, Height = 11.5f
            };
            float top = Top(lot);
            int indices = Geometry(lot, full).Item2.Length;
            for (byte level = 2; level <= 3; level++)
            {
                lot.Level = level;
                lot.Height += BuildingManagerV2.CommercialStorey;
                Assert.That(Top(lot), Is.EqualTo(top).Within(.01f));
                int next = Geometry(lot, full).Item2.Length;
                if (full) Assert.That(next, Is.GreaterThan(indices));
                else Assert.That(next, Is.EqualTo(indices));
                indices = next;
            }

            float Top(BuildingEntity building)
            {
                float result = 0;
                foreach (var point in Geometry(building, full).Item1) result = Mathf.Max(result, point.y);
                return result;
            }
        }

        private static IEnumerable RetailBlocks()
        {
            foreach (var model in new[] { BuildingModel.HighStreet, BuildingModel.ShoppingMall })
            for (int style = 0; style < 3; style++)
            for (int level = 1; level <= 3; level++)
                yield return new TestCaseData(model, style, level);
        }

        [TestCaseSource(nameof(RetailBlocks))]
        public void RetailServiceEntrancesAndRoofFitTheirLot(BuildingModel model, int style, int level)
        {
            bool mall = model == BuildingModel.ShoppingMall;
            var size = BuildingManagerV2.ManualDimensions(model);
            var lot = new BuildingEntity
            {
                Model = model, Type = CellType.Commercial, Density = BuildingCatalog.DensityOf(model),
                Width = size.Width, Depth = size.Depth, Style = (byte)style, Level = (byte)level,
                Height = BuildingCatalog.Get(model).Height * BuildingManagerV2.CatalogHeightScale(model, CellType.Commercial)
                    + (level - 1) * BuildingManagerV2.CommercialStorey
            };
            var (points, triangles, _) = Geometry(lot, true, out var surfaces);
            Assert.That(triangles.Length / 3, Is.InRange(1, 740));
            Assert.That(Geometry(lot, false).Item2.Length / 3, Is.EqualTo(10));
            Assert.That(surfaces.Length, Is.EqualTo(points.Length));

            float side = mall ? 10.26f : 7.825f;
            float back = mall ? -11.27f : -7.95f;
            bool left = false, right = false, loading = false;
            foreach (var p in points)
            {
                Assert.That(Mathf.Abs(p.x), Is.LessThanOrEqualTo(lot.Width * .5f + .001f));
                Assert.That(Mathf.Abs(p.z), Is.LessThanOrEqualTo(lot.Depth * .5f + .001f));
                if (p.y < 2 || p.y > 3 || p.z >= 0) continue;
                left |= p.x < -side - .24f;
                right |= p.x > side + .24f;
                loading |= p.z < back - .35f;
            }
            Assert.That(left && right && loading, Is.True, "Missing side exit or covered loading area");

            // Surface 3 triggers the window lighting shader. A sloped roof must never carry it.
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i];
                if (surfaces[a].x != 3f) continue;
                var normal = Vector3.Cross(points[triangles[i + 1]] - points[a], points[triangles[i + 2]] - points[a]);
                Assert.That(Mathf.Abs(normal.normalized.y), Is.LessThan(.001f), "Glazing on a roof");
            }
            AssertNoDuplicatePanels(points, triangles);
            if (!mall)
            {
                // The blade sign is the projecting panel above the fascia. Its inner edge
                // must meet the upper wall, including the recessed third storefront style.
                float wallZ = (style == 2 ? .22f : .725f) * lot.Depth / 4f;
                float inner = float.PositiveInfinity;
                for (int i = 0; i < points.Length; i++)
                    if (surfaces[i].x == 4f && points[i].z > 0f && points[i].y > 3.3f && points[i].y < 4.8f)
                        inner = Mathf.Min(inner, points[i].z);
                Assert.That(inner, Is.EqualTo(wallZ).Within(.001f), "Detached blade sign");
            }
        }

        private static void AssertNoDuplicatePanels(Vector3[] points, int[] indices)
        {
            // MeshBuilder emits two triangles per quad. Compare only axis-aligned rectangles
            // with the same outward direction, excluding edge contact and opposing faces.
            var panels = new System.Collections.Generic.List<(Vector3 normal, Vector3 min, Vector3 max)>();
            for (int i = 0; i + 5 < indices.Length; i += 3)
            {
                if (indices[i] != indices[i + 3] || indices[i + 2] != indices[i + 4]) continue;
                var a = points[indices[i]];
                var b = points[indices[i + 1]];
                var c = points[indices[i + 2]];
                var d = points[indices[i + 5]];
                i += 3;
                var normal = Vector3.Cross(b - a, c - a).normalized;
                int axis = Mathf.Abs(normal.x) > .999999f ? 0 : Mathf.Abs(normal.y) > .999999f ? 1 : 2;
                if (Mathf.Abs(normal[axis]) < .999999f || (b + d - a - c).sqrMagnitude > 1e-8f) continue;
                var min = Vector3.Min(a, c);
                var max = Vector3.Max(a, c);
                int u = (axis + 1) % 3, v = (axis + 2) % 3;
                foreach (var other in panels)
                {
                    if (Vector3.Dot(normal, other.normal) < .999999f ||
                        Mathf.Abs(other.min[axis] - min[axis]) > .0001f) continue;
                    var overlap = Vector3.Min(max, other.max) - Vector3.Max(min, other.min);
                    if (overlap[u] > .001f && overlap[v] > .001f)
                        Assert.Fail($"Overlapping faces {normal} at {min:F3} and {other.min:F3}");
                }
                panels.Add((normal, min, max));
            }
        }

        private static (Vector3[], int[], Color32[]) Geometry(BuildingEntity building, bool full) =>
            Geometry(building, full, out _);

        private static (Vector3[], int[], Color32[]) Geometry(BuildingEntity building, bool full, out Vector2[] surfaces)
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
                surfaces = mesh.uv2;
                return (mesh.vertices, mesh.triangles, mesh.colors32);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
    }
}
