using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity.EditModeTests
{
    public sealed class BuildingAccessEditModeTests
    {
        private const BindingFlags RuntimeStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        private static Type RuntimeType(string name) => Type.GetType(name + ", Assembly-CSharp", throwOnError: true);

        [Test]
        public void ObliqueRaySelectsTheRoofWhenTheGroundProjectionMissesTheLot()
        {
            var (buildings, _, _, _) = CreateStreet();
            Assert.That(buildings.TryPlaceManual(BuildingModel.VnMiniApartment, new Vec2(105, 110), 0, 1, out var placed), Is.True);
            Assert.That(buildings.TryGet(placed.BuildingId, out var apartment), Is.True);
            var roof = Position(apartment.Position) + Vector3.up * apartment.Height;
            var ray = new Ray(roof + new Vector3(0, 30, 30), new Vector3(0, -1, -1));
            float groundDistance = (apartment.Position.Y - ray.origin.y) / ray.direction.y;
            Vector3 ground = ray.GetPoint(groundDistance);
            Assert.That(apartment.Footprint.ContainsPoint(new Vec2(ground.x, ground.z)), Is.False);

            var pick = RuntimeType("XCity.V2.CityWorldV2").GetMethod("FindBuilding", RuntimeStatic, null,
                new[] { typeof(Ray), typeof(BuildingManagerV2), typeof(float), typeof(BuildingEntity).MakeByRefType() }, null);
            Assert.That(pick, Is.Not.Null);
            var args = new object[] { ray, buildings, groundDistance, default(BuildingEntity) };
            Assert.That(pick.Invoke(null, args), Is.True);
            Assert.That(((BuildingEntity)args[3]).Id, Is.EqualTo(apartment.Id));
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
                new[] { builderType, typeof(BuildingEntity), typeof(bool), typeof(bool), typeof(bool), typeof(RoadNetworkV2) }, null);
            Assert.That(build, Is.Not.Null);
            build.Invoke(null, new object[] { builder, building, true, false, true, roads });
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
