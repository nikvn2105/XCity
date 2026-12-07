using System;
using System.Collections.Generic;
using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2TubeHouseTests
    {
        private static readonly JsonSerializerOptions Fields = new JsonSerializerOptions { IncludeFields = true };

        private static (ContinuousHeightmap Terrain, RoadNetworkV2 Roads, ZoneStripSystem Zones,
            BuildingManagerV2 Buildings, EntityId Street) CreateCorridor(float length = 160f, int budget = 500_000)
        {
            var terrain = new ContinuousHeightmap(129, 4);
            // Gentle riverbank at x <= 40 so water pump & wastewater works sit cleanly on flat shoreline.
            for (int x = 0; x < terrain.VertexResolution; x++)
            {
                float h = x <= 10 ? (x * 4f - 40f) * 0.05f : 0.2f;
                for (int z = 0; z < terrain.VertexResolution; z++)
                    terrain.SetHeight(x * terrain.VertexResolution + z, h);
            }
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, budget, zones);

            var utilityStart = new Vec3(67, 0.2f, 200);
            var streetStart = new Vec3(200, 0.2f, 200);
            var streetEnd = new Vec3(200 + length, 0.2f, 200);
            var n0 = roads.AddNode(utilityStart);
            var n1 = roads.AddNode(streetStart);
            var n2 = roads.AddNode(streetEnd);
            roads.AddEdge(n0, n1, CubicBezier3D.Line(utilityStart, streetStart), RoadKind.Street);
            var street = roads.AddEdge(n1, n2, CubicBezier3D.Line(streetStart, streetEnd), RoadKind.Street);
            zones.SyncWithRoadNetwork();
            return (terrain, roads, zones, buildings, street);
        }

        private static void SupplyUtilitiesAndJobs(BuildingManagerV2 buildings)
        {
            Assert.True(buildings.TryPlaceManual(BuildingModel.FusionPlant, new Vec2(109, 185), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.LargeWaterPump, new Vec2(53, 174), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.WastewaterWorks, new Vec2(59, 234), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(158, 190), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(180, 190), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Market, new Vec2(125, 210), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Market, new Vec2(160, 210), 0, 1, out _));
        }

        [Fact]
        public void CatalogEntryMatchesAreaAndLowDensityUnlock()
        {
            Assert.Equal(58, (int)BuildingModel.TubeHouse);
            var info = BuildingCatalog.Get(BuildingModel.TubeHouse);
            Assert.Equal(CellType.Residential, info.Type);
            Assert.Equal("Nhà ống", info.Name);
            Assert.Equal(25, info.Cost);
            Assert.Equal(9.6f, info.Height);
            Assert.Equal(Density.Low, BuildingCatalog.DensityOf(BuildingModel.TubeHouse));
            Assert.Equal(0, BuildingCatalog.UnlockPopulation(BuildingModel.TubeHouse));

            var tubeFacts = new BuildingFacts { Type = CellType.Residential, Model = BuildingModel.TubeHouse, Level = 1 };
            var rowFacts = new BuildingFacts { Type = CellType.Residential, Model = BuildingModel.RowHouse, Level = 1 };
            Assert.Equal(5, BuildingCatalog.Residents(tubeFacts));
            Assert.Equal(10, BuildingCatalog.Residents(rowFacts));
        }

        [Fact]
        public void ManualPlacementSucceedsDeductsExactCostAndUndoes()
        {
            var (_, _, _, buildings, street) = CreateCorridor(160f, budget: 10_000);
            int before = buildings.Money;
            int expectedCost = BuildingCatalog.Get(BuildingModel.TubeHouse).Cost;

            Assert.True(buildings.TryPlaceManual(BuildingModel.TubeHouse, new Vec2(260, 210), 0, 1, out var placed));
            Assert.Equal(before - expectedCost, buildings.Money);
            Assert.True(buildings.TryGet(placed.BuildingId, out var house));
            Assert.Equal(BuildingModel.TubeHouse, house.Model);
            Assert.Equal(CellType.Residential, house.Type);
            Assert.Equal(street, house.Access.EdgeId);
            Assert.InRange(house.Width, 4f, 5f);
            Assert.InRange(house.Depth, 15f, 20f);
            Assert.Equal(1, house.Level);
            Assert.Equal(3 * BuildingManagerV2.ResidentialStorey, house.Height, 3);

            Assert.True(placed.Undo());
            Assert.Equal(before, buildings.Money);
            Assert.False(buildings.TryGet(placed.BuildingId, out _));

            Assert.True(placed.Redo());
            Assert.Equal(before - expectedCost, buildings.Money);
            Assert.True(buildings.TryGet(placed.BuildingId, out var restored));
            Assert.Equal(BuildingModel.TubeHouse, restored.Model);
        }

        [Fact]
        public void UpgradeAddsStoreysUpToFiveMaximum()
        {
            var (_, _, _, buildings, _) = CreateCorridor(160f, budget: 10_000);
            Assert.True(buildings.TryPlaceManual(BuildingModel.TubeHouse, new Vec2(260, 210), 0, 1, out var placed));
            ref var house = ref buildings.GetSimulationRef(placed.BuildingId);
            Assert.Equal(1, house.Level);
            Assert.Equal(9.6f, house.Height, 3);

            buildings.Upgrade(ref house);
            Assert.Equal(2, house.Level);
            Assert.Equal(12.8f, house.Height, 3);

            buildings.Upgrade(ref house);
            Assert.Equal(3, house.Level);
            Assert.Equal(16.0f, house.Height, 3);

            // Capped at 5 storeys (Level 3).
            buildings.Upgrade(ref house);
            Assert.Equal(3, house.Level);
            Assert.Equal(16.0f, house.Height, 3);
        }

        [Fact]
        public void MediumDensity160mStreetGrowsTightNonOverlappingTubeHousesDeterministically()
        {
            var firstRun = SimulateStreet(ZoneDensity.Medium, seed: 2026);
            var secondRun = SimulateStreet(ZoneDensity.Medium, seed: 2026);

            Assert.NotEmpty(firstRun.Grown);
            Assert.Equal(firstRun.Grown.Count, secondRun.Grown.Count);
            for (int i = 0; i < firstRun.Grown.Count; i++)
            {
                Assert.Equal(firstRun.Grown[i].Model, secondRun.Grown[i].Model);
                Assert.Equal(firstRun.Grown[i].Level, secondRun.Grown[i].Level);
                Assert.Equal(firstRun.Grown[i].Style, secondRun.Grown[i].Style);
                Assert.Equal(firstRun.Grown[i].Width, secondRun.Grown[i].Width);
                Assert.Equal(firstRun.Grown[i].Depth, secondRun.Grown[i].Depth);
                Assert.Equal(firstRun.Grown[i].Height, secondRun.Grown[i].Height);
                Assert.Equal(firstRun.Grown[i].Access.Distance, secondRun.Grown[i].Access.Distance, 3);
            }

            // No two buildings on the street overlap.
            for (int i = 0; i < firstRun.Grown.Count; i++)
            {
                var a = firstRun.Grown[i].Footprint;
                var insetA = new Obb2D(a.Center, Math.Max(0, a.HalfWidth - .01f), Math.Max(0, a.HalfDepth - .01f), a.Cos, a.Sin);
                for (int j = i + 1; j < firstRun.Grown.Count; j++)
                    Assert.False(Geometry2D.Overlaps(insetA, firstRun.Grown[j].Footprint));
            }

            // Check adjacent TubeHouses still stand tightly together after development.
            firstRun.Grown.Sort((a, b) => a.Access.Distance.CompareTo(b.Access.Distance));
            int tubeCount = 0;
            int adjacentTubePairs = 0;
            for (int i = 0; i < firstRun.Grown.Count; i++)
            {
                var cur = firstRun.Grown[i];
                if (cur.Model != BuildingModel.TubeHouse) continue;
                tubeCount++;
                Assert.InRange(cur.Width, 4f, 5f);
                Assert.InRange(cur.Depth, 15f, 20f);
                int storeys = (int)MathF.Round(cur.Height / BuildingManagerV2.ResidentialStorey);
                Assert.InRange(storeys, 3, 5);

                if (i + 1 < firstRun.Grown.Count && firstRun.Grown[i + 1].Model == BuildingModel.TubeHouse)
                {
                    var next = firstRun.Grown[i + 1];
                    float gap = (next.Access.Distance - cur.Access.Distance) - (cur.Width + next.Width) * 0.5f;
                    Assert.True(gap >= -0.001f);
                    if (gap <= 0.3f) adjacentTubePairs++;
                }
            }

            Assert.True(tubeCount > 0, "Expected tube houses to grow on a 160 m medium-density residential street.");
            Assert.True(adjacentTubePairs > 0, "Expected adjacent tube houses along the 160 m street.");
        }

        [Fact]
        public void MediumResidentialGrowsTubeHousesAndLowResidentialGrowsRuralHomes()
        {
            var medium = SimulateStreet(ZoneDensity.Medium, seed: 100);
            Assert.NotEmpty(medium.Grown);
            foreach (var b in medium.Grown)
                Assert.Equal(BuildingModel.TubeHouse, b.Model);

            var low = SimulateStreet(ZoneDensity.Low, seed: 100);
            Assert.NotEmpty(low.Grown);
            foreach (var b in low.Grown)
                Assert.Equal(BuildingModel.VnRuralHome, b.Model);
        }

        [Fact]
        public void CommercialIndustrialAndHighResidentialDoNotGrowTubeHouses()
        {
            var (_, _, zones, buildings, street) = CreateCorridor(160f);
            SupplyUtilitiesAndJobs(buildings);
            zones.FillEdgeSide(street, 1, ZoneCategory.Residential, ZoneDensity.High);
            zones.FillEdgeSide(street, -1, ZoneCategory.Commercial, ZoneDensity.Low);
            var economy = new CityEconomyV2(buildings, seed: 77);
            for (int tick = 0; tick < 500; tick++) economy.Tick();

            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            foreach (var id in ids)
            {
                Assert.True(buildings.TryGet(id, out var b));
                if (b.OwnerParcel.IsValid)
                    Assert.NotEqual(BuildingModel.TubeHouse, b.Model);
            }
        }

        [Fact]
        public void TubeHouseSurvivesSnapshotSaveAndReload()
        {
            var (_, roads, zones, buildings, street) = CreateCorridor(160f);
            SupplyUtilitiesAndJobs(buildings);
            zones.FillEdgeSide(street, 1, ZoneCategory.Residential, ZoneDensity.Medium);
            Assert.True(buildings.TryPlaceManual(BuildingModel.TubeHouse, new Vec2(240, 190), 0, 1, out var manual));
            ref var upgraded = ref buildings.GetSimulationRef(manual.BuildingId);
            buildings.Upgrade(ref upgraded);
            upgraded.ResidentCount = 10;

            var economy = new CityEconomyV2(buildings, seed: 314);
            for (int tick = 0; tick < 600; tick++) economy.Tick();

            var city = new RestoredCityV2(economy, MapSpec.Classic, new RailNetworkV2(roads.WorldSize),
                Array.Empty<SavedBusStop>(), Array.Empty<SavedTransitRoute>(), default);
            var snapshot = CitySnapshotV2.Capture(city);
            string json = JsonSerializer.Serialize(snapshot, typeof(CitySnapshotV2), Fields);
            var decoded = (CitySnapshotV2)JsonSerializer.Deserialize(json, typeof(CitySnapshotV2), Fields);
            UnityJsonSaveTests.LikeJsonUtility(decoded);

            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var restored));
            Assert.True(restored.Buildings.TryGet(manual.BuildingId, out var manualRestored));
            Assert.Equal(BuildingModel.TubeHouse, manualRestored.Model);
            Assert.Equal(2, manualRestored.Level);
            Assert.Equal(12.8f, manualRestored.Height, 3);
            Assert.Equal(4f, manualRestored.Width, 3);
            Assert.Equal(20f, manualRestored.Depth, 3);

            int tubeCount = 0;
            var ids = new List<EntityId>();
            restored.Buildings.CopyIds(ids);
            foreach (var id in ids)
            {
                Assert.True(restored.Buildings.TryGet(id, out var b));
                if (b.Model == BuildingModel.TubeHouse && b.OwnerParcel.IsValid)
                    tubeCount++;
            }
            Assert.True(tubeCount > 0, "Expected auto-grown tube houses to survive save and reload.");
        }

        [Theory]
        [InlineData(1, BuildingModel.TubeHouse)]
        [InlineData(8, BuildingModel.VnTownhouseRow)]
        public void AutomaticHousingChoosesModelsThatFitAndStartsAtLevelOne(int width, BuildingModel expected)
        {
            var (_, _, zones, buildings, street) = CreateCorridor();
            SupplyUtilitiesAndJobs(buildings);
            for (ushort col = 0; col < width; col++)
            for (byte row = 0; row < 5; row++)
            {
                Assert.True(zones.TryGetSlot(street, 1, col, row, out var slot));
                Assert.True(zones.TryAssignZone(slot.Id, ZoneCategory.Residential, ZoneDensity.AutomaticResidential));
            }
            var economy = new CityEconomyV2(buildings, seed: 2026);
            var ids = new List<EntityId>();
            for (int tick = 0; tick < 50; tick++)
            {
                economy.Tick();
                buildings.CopyIds(ids);
                foreach (var id in ids)
                {
                    Assert.True(buildings.TryGet(id, out var building));
                    if (!building.OwnerParcel.IsValid) continue;
                    Assert.Equal(expected, building.Model);
                    Assert.Equal(1, building.Level);
                    return;
                }
            }
            Assert.Fail("No residential building grew on the painted lot.");
        }

        [Fact]
        public void ResidentialUpgradeWaitsForDemandOccupancyAndUtilitiesAndStopsAtLevelThree()
        {
            var (_, _, _, buildings, _) = CreateCorridor();
            SupplyUtilitiesAndJobs(buildings);
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnMiniApartment, new Vec2(275, 219), 0, 1, out var command));
            var economy = new CityEconomyV2(buildings, seed: 2026);
            economy.Tick();
            ref var home = ref buildings.GetSimulationRef(command.BuildingId);
            home.Powered = home.Watered = home.Sewered = true;
            home.DirtyWater = false;
            home.Coverage = CoverageV2.Education | CoverageV2.Health | CoverageV2.Police | CoverageV2.Fire | CoverageV2.Park;
            home.ResidentCount = 64;
            Assert.False(economy.TryAdvanceResidentialLevel(home.Id, sustainedDemand: 49));
            home.ResidentCount = 0;
            Assert.False(economy.TryAdvanceResidentialLevel(home.Id, sustainedDemand: 100));
            home.ResidentCount = 64;
            home.Watered = false;
            Assert.False(economy.TryAdvanceResidentialLevel(home.Id, sustainedDemand: 100));
            home.Watered = true;
            Assert.True(economy.TryAdvanceResidentialLevel(home.Id, sustainedDemand: 100));
            Assert.Equal(2, home.Level);
            Assert.Equal(64, home.ResidentCount);
            home.ResidentCount = (ushort)HousingRules.Capacity(UtilitiesV2.Facts(home));
            Assert.True(economy.TryAdvanceResidentialLevel(home.Id, sustainedDemand: 100));
            Assert.Equal(3, home.Level);
            Assert.False(economy.TryAdvanceResidentialLevel(home.Id, sustainedDemand: 100));
        }

        [Fact]
        public void WholeSidePaintCanPlanLargestLotAndRestoresDeepAddresses()
        {
            var (_, _, zones, _, street) = CreateCorridor(220);
            Assert.True(zones.TryGetSlot(street, 1, 0, 0, out var frontage));
            var selected = new HashSet<EntityId>();
            zones.CollectAutomaticResidentialSlots(frontage.Footprint.Center, wholeSide: true, selected);
            var saves = new List<SavedZoneStripSlot>();
            foreach (var id in selected)
            {
                Assert.True(zones.TryGetSlot(id, out var slot));
                if (slot.Blocked) continue;
                Assert.True(zones.TryAssignZone(id, ZoneCategory.Residential, ZoneDensity.AutomaticResidential));
                Assert.True(zones.TryGetSlot(id, out slot));
                saves.Add(new SavedZoneStripSlot(slot));
            }

            var (_, _, restored, _, restoredStreet) = CreateCorridor(220);
            restored.RestoreSlots(saves.ToArray());
            Assert.True(restored.TryGetSlot(restoredStreet, 1, 0, 29, out var deep));
            Assert.Equal(ZoneDensity.AutomaticResidential, deep.Density);
            Assert.True(restored.TryPlanParcel(restoredStreet, 1, 0, 40, 30, out var lot));
            Assert.Equal(160f, 2 * lot.Footprint.HalfWidth);
            Assert.Equal(120f, 2 * lot.Footprint.HalfDepth);
        }

        private static (List<BuildingEntity> Grown, CityEconomyV2 Economy) SimulateStreet(ZoneDensity density, uint seed)
        {
            var (_, _, zones, buildings, street) = CreateCorridor(160f);
            SupplyUtilitiesAndJobs(buildings);
            zones.FillEdgeSide(street, 1, ZoneCategory.Residential, density);
            var economy = new CityEconomyV2(buildings, seed: seed);
            for (int tick = 0; tick < 1800; tick++) economy.Tick();

            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            var grown = new List<BuildingEntity>();
            foreach (var id in ids)
                if (buildings.TryGet(id, out var b) && b.OwnerParcel.IsValid && b.Access.EdgeId == street)
                    grown.Add(b);
            return (grown, economy);
        }
    }
}
