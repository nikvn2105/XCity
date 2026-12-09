using System.Collections.Generic;
using NUnit.Framework;
using XCity.V2;

namespace XCity.EditModeTests
{
    public sealed class BuildingGrowthEditModeTests
    {
        [Test]
        public void ApartmentZoningBelowFiveHundredResidentsGrowsAMiniApartmentAndRelievesDemand()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            // The utility corridor meets a shallow river beside the water and wastewater sites.
            for (int x = 0; x < terrain.VertexResolution; x++)
            {
                float height = x <= 10 ? (x * 4f - 40f) * .05f : .2f;
                for (int z = 0; z < terrain.VertexResolution; z++)
                    terrain.SetHeight(x * terrain.VertexResolution + z, height);
            }
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var zones = new ZoneStripSystem(roads, terrain);
            // This compact fixture isolates apartment growth from utility placement rules.
            var buildings = new BuildingManagerV2(roads, terrain, 500_000, zones) { BypassPollutionSeparation = true };
            var utilityStart = new Vec3(67, .2f, 200);
            var streetStart = new Vec3(200, .2f, 200);
            var streetEnd = new Vec3(360, .2f, 200);
            var from = roads.AddNode(utilityStart);
            var junction = roads.AddNode(streetStart);
            var to = roads.AddNode(streetEnd);
            roads.AddEdge(from, junction, CubicBezier3D.Line(utilityStart, streetStart), RoadKind.Street);
            var street = roads.AddEdge(junction, to, CubicBezier3D.Line(streetStart, streetEnd), RoadKind.Street);
            zones.SyncWithRoadNetwork();
            Assert.That(buildings.TryPlaceManual(BuildingModel.DieselPlant, new Vec2(109, 185), 0, 1, out _), Is.True);
            Assert.That(buildings.TryPlaceManual(BuildingModel.LargeWaterPump, new Vec2(53, 174), 0, 1, out _), Is.True);
            Assert.That(buildings.TryPlaceManual(BuildingModel.WastewaterWorks, new Vec2(59, 234), 0, 1, out _), Is.True);
            Assert.That(buildings.TryPlaceManual(BuildingModel.SmallPark, new Vec2(184, 215), 0, 1, out _), Is.True);
            var economy = new CityEconomyV2(buildings, seed: 2026);
            economy.Tick();
            Assert.That(economy.Population, Is.Zero);
            int demandBefore = economy.ResidentialDemand;
            Assert.That(demandBefore, Is.Positive);

            for (ushort col = 0; col < 6; col++)
                for (byte row = 0; row < 6; row++)
                {
                    Assert.That(zones.TryGetSlot(street, 1, col, row, out var slot), Is.True);
                    Assert.That(zones.TryAssignZone(slot.Id, ZoneCategory.Residential, ZoneDensity.High), Is.True);
                }
            for (int tick = 0; tick < 60; tick++) economy.Tick();

            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            var developed = new List<BuildingEntity>();
            foreach (var id in ids)
                if (buildings.TryGet(id, out var building) && building.OwnerParcel.IsValid) developed.Add(building);
            Assert.That(developed, Has.Count.EqualTo(1));
            var apartment = developed[0];
            Assert.That(apartment.Model, Is.EqualTo(BuildingModel.VnMiniApartment));
            Assert.That(apartment.Width, Is.EqualTo(24f).Within(.002f));
            Assert.That(apartment.Depth, Is.EqualTo(24f).Within(.002f));
            Assert.That(HousingRules.Capacity(UtilitiesV2.Facts(apartment)), Is.EqualTo(64));
            Assert.That(economy.Population, Is.InRange(1, 64));
            Assert.That(economy.ResidentialDemand, Is.LessThan(demandBefore));
        }

        [TestCase(1, 1, 64)]
        [TestCase(2, 3, 422)]
        public void LegacyDefaultHighDensityKeepsTheSavedRuleLotCapacity(int width, int depth, int capacity)
        {
            var saved = new SavedBuildingEntity(new BuildingEntity
            {
                Type = CellType.Residential, Model = BuildingModel.Default, Density = Density.High,
                Level = 1, RuleLotWidth = (byte)width, RuleLotDepth = (byte)depth,
            });

            Assert.That(HousingRules.Capacity(UtilitiesV2.Facts(saved.Value)), Is.EqualTo(capacity));
        }
    }
}
