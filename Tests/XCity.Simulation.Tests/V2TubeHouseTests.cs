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

        internal static (ContinuousHeightmap Terrain, RoadNetworkV2 Roads, ZoneStripSystem Zones,
            BuildingManagerV2 Buildings, EntityId Street) CreateCorridor(float length = 160f, int budget = 500_000,
                float angle = 0f)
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
            var buildings = new BuildingManagerV2(roads, terrain, budget, zones) { BypassPollutionSeparation = true };

            // Both waterfront sites face a connected street, one for each plant depth.
            float curb = RoadProfile.Get(RoadKind.Street).HalfWidth + 1;
            var pumpRoad = new Vec3(41 + 24 + curb, .2f, 174);
            var sewageRoad = new Vec3(41 + 36 + curb, .2f, 234);
            var utilityStart = new Vec3(41 + 36 + curb, 0.2f, 200);
            var streetStart = new Vec3(200, 0.2f, 200);
            var streetEnd = streetStart + new Vec3(length * MathF.Cos(angle), 0, length * MathF.Sin(angle));
            var n0 = roads.AddNode(utilityStart);
            var corner = new Vec3(pumpRoad.X, .2f, 200);
            var turn = roads.AddNode(corner);
            roads.AddEdge(roads.AddNode(pumpRoad), turn, CubicBezier3D.Line(pumpRoad, corner), RoadKind.Street);
            roads.AddEdge(turn, n0, CubicBezier3D.Line(corner, utilityStart), RoadKind.Street);
            roads.AddEdge(n0, roads.AddNode(sewageRoad), CubicBezier3D.Line(utilityStart, sewageRoad), RoadKind.Street);
            var n1 = roads.AddNode(streetStart);
            var n2 = roads.AddNode(streetEnd);
            roads.AddEdge(n0, n1, CubicBezier3D.Line(utilityStart, streetStart), RoadKind.Street);
            var street = roads.AddEdge(n1, n2, CubicBezier3D.Line(streetStart, streetEnd), RoadKind.Street);
            zones.SyncWithRoadNetwork();
            return (terrain, roads, zones, buildings, street);
        }

        internal static void SupplyUtilitiesAndJobs(BuildingManagerV2 buildings)
        {
            Assert.True(buildings.TryPlaceManual(BuildingModel.FusionPlant, new Vec2(125, 185), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.LargeWaterPump, new Vec2(53, 174), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.WastewaterWorks, new Vec2(59, 234), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(174, 190), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(191, 190), 0, 1, out _));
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
        public void PreviewComparesRoadAccessWithoutAllocating()
        {
            var current = new RoadAccessPoint
            {
                EdgeId = new EntityId(12, 1), Side = 1, Distance = 32f,
                RoadPoint = new Vec3(32, 1, 6), OutwardNormal = new Vec3(0, 0, 1)
            };
            var previous = current;
            Assert.True(current.Equals(previous));
            long before = GC.GetAllocatedBytesForCurrentThread();
            int matches = 0;
            for (int i = 0; i < 256; i++)
                if (current.Equals(previous)) matches++;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(256, matches);
            Assert.Equal(0, bytes);
            previous.RoadPoint = new Vec3(32, 2, 6);
            Assert.False(current.Equals(previous));
            previous = current;
            previous.OutwardNormal = new Vec3(0, 0, -1);
            Assert.False(current.Equals(previous));
        }

        [Fact]
        public void MovingShopAcrossStreetPreservesStyleAndUpdatesAccessUntilUndo()
        {
            var (_, _, _, buildings, _) = CreateCorridor();
            Assert.True(buildings.TryPlaceManual(BuildingModel.TubeHouse, new Vec2(260, 210), 0, 1,
                out var placed, residentialStyleChoice: 4));
            Assert.True(buildings.TryGet(placed.BuildingId, out var original));
            var target = new Vec2(300, 190);
            Assert.True(buildings.TryQuoteMove(original.Id, target, 0, out var quote));
            Assert.Equal(-original.Access.Side, quote.Building.Access.Side);
            Assert.True(buildings.TryMove(original.Id, target, 0, out var moved));
            Assert.True(buildings.TryGet(original.Id, out var result));
            Assert.Equal(3, result.Style);
            Assert.Equal(quote.Building.Access, result.Access);
            Assert.Equal(quote.Building.Footprint, result.Footprint);
            Assert.True(buildings.Undo(moved));
            Assert.True(buildings.TryGet(original.Id, out var restored));
            Assert.Equal(original.Access, restored.Access);
            Assert.Equal(original.Footprint, restored.Footprint);
        }

        [Fact]
        public void OnlyLiveTubeHouseReattachmentNotifiesTheRenderer()
        {
            var (_, roads, _, buildings, street) = CreateCorridor();
            Assert.True(buildings.TryPlaceManual(BuildingModel.TubeHouse, new Vec2(260f, 210f), 0f, 1f, out var placed));
            Assert.True(roads.RemoveEdge(street));
            var a = new Vec3(200f, .2f, 198f);
            var b = new Vec3(360f, .2f, 198f);
            var replacement = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var changed = new List<EntityId>();
            buildings.BuildingChanged += changed.Add;

            Assert.True(buildings.TryGet(placed.BuildingId, out var preview));
            Assert.True(buildings.ReattachStaleRoadAccess(ref preview, updateParent: false));
            Assert.Equal(replacement, preview.Access.EdgeId);

            var childPreview = new BuildingEntity { ParentBuildingId = placed.BuildingId };
            Assert.True(buildings.ReattachStaleRoadAccess(ref childPreview, updateParent: false));
            Assert.Equal(preview.Access, childPreview.Access);
            Assert.True(buildings.TryGet(placed.BuildingId, out var stored));
            Assert.Equal(street, stored.Access.EdgeId);
            Assert.Empty(changed);

            var ids = new List<EntityId> { placed.BuildingId };
            buildings.RefreshStaleRoadAccess(ids);
            Assert.Equal(placed.BuildingId, Assert.Single(changed));
            Assert.True(buildings.TryGet(placed.BuildingId, out var updated));
            Assert.Equal(preview.Access, updated.Access);
            buildings.RefreshStaleRoadAccess(ids);
            Assert.Single(changed);
        }

        [Theory]
        [InlineData(1, 0)]
        [InlineData(4, 3)]
        public void ManualFacadeChoiceSurvivesPreviewCommitUndoUpgradeAndSave(byte choice, byte style)
        {
            var (_, _, _, buildings, street) = CreateCorridor(160f, budget: 10_000);
            int before = buildings.Money;
            int expectedCost = BuildingCatalog.Get(BuildingModel.TubeHouse).Cost;
            var point = new Vec2(260, 210);
            Assert.True(buildings.TryQuoteManualPlacement(BuildingModel.TubeHouse, point, 0, 1, out var preview, out _,
                residentialStyleChoice: choice));
            Assert.Equal(style, preview.Style);
            Assert.Equal(before, buildings.Money);
            Assert.False(buildings.TryGet(preview.Id, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.TubeHouse, point, 0, 1, out var placed,
                residentialStyleChoice: choice));
            Assert.Equal(before - expectedCost, buildings.Money);
            Assert.True(buildings.TryGet(placed.BuildingId, out var house));
            Assert.Equal(BuildingModel.TubeHouse, house.Model);
            Assert.Equal(CellType.Residential, house.Type);
            Assert.Equal(street, house.Access.EdgeId);
            Assert.Equal(4f, house.Width);
            Assert.Equal(20f, house.Depth);
            Assert.Equal(style, house.Style);
            Assert.Equal(preview.Footprint, house.Footprint);
            Assert.False(buildings.TryPlaceManual(BuildingModel.TubeHouse, point, 0, 1, out _, residentialStyleChoice: choice));
            Assert.Equal(before - expectedCost, buildings.Money);
            Assert.Equal(1, house.Level);
            Assert.Equal(3 * BuildingManagerV2.ResidentialStorey, house.Height, 3);

            Assert.True(placed.Undo());
            Assert.Equal(before, buildings.Money);
            Assert.False(buildings.TryGet(placed.BuildingId, out _));

            Assert.True(placed.Redo());
            Assert.Equal(before - expectedCost, buildings.Money);
            Assert.True(buildings.TryGet(placed.BuildingId, out var restored));
            Assert.Equal(BuildingModel.TubeHouse, restored.Model);
            Assert.Equal(style, restored.Style);

            ref var upgraded = ref buildings.GetSimulationRef(placed.BuildingId);
            foreach (int capacity in new[] { 7, 9 })
            {
                buildings.Upgrade(ref upgraded);
                Assert.Equal(style, upgraded.Style);
                Assert.Equal(capacity, HousingRules.Capacity(UtilitiesV2.Facts(upgraded)));
                Assert.Equal(0, ServiceCatalog.Jobs(UtilitiesV2.Facts(upgraded)));
            }

            var saved = CitySnapshotV2.Capture(new CityEconomyV2(buildings, seed: 314), MapSpec.Classic);
            for (int roundTrip = 0; roundTrip < 2; roundTrip++)
            {
                var decoded = JsonSerializer.Deserialize<CitySnapshotV2>(JsonSerializer.Serialize(saved, Fields), Fields);
                Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var city));
                Assert.True(city.Buildings.TryGet(placed.BuildingId, out var loaded));
                Assert.Equal(style, loaded.Style);
                Assert.Equal(3, loaded.Level);
                Assert.Equal(new SavedFootprint(house.Footprint).Value, loaded.Footprint);
                Assert.Equal(house.Access.EdgeId, loaded.Access.EdgeId);
                Assert.Equal(new SavedRoadAccess(house.Access).Value.RoadPoint, loaded.Access.RoadPoint);
                Assert.Equal(before - expectedCost, city.Buildings.Money);
                saved = CitySnapshotV2.Capture(city);
            }
        }

        [Fact]
        public void SavedTubeHouseFootprintAndAccessSurviveLoadAndUpgrade()
        {
            var (_, _, _, buildings, _) = CreateCorridor();
            Assert.True(buildings.TryPlaceManual(BuildingModel.TubeHouse, new Vec2(260, 210), 0, 1, out var placed,
                residentialStyleChoice: 4));
            var snapshot = CitySnapshotV2.Capture(new CityEconomyV2(buildings, seed: 314), MapSpec.Classic);
            var legacy = Assert.Single(snapshot.Buildings);
            // A saved lot can differ from the dimensions currently quoted for manual placement.
            legacy.Width = 4.5f;
            legacy.Depth = 18f;
            var lot = legacy.Footprint.Value;
            legacy.Footprint = new SavedFootprint(new Obb2D(lot.Center, legacy.Width * .5f, legacy.Depth * .5f, lot.Cos, lot.Sin));
            snapshot.Buildings[0] = legacy;

            ReloadAndCheck(snapshot, 1, out var city);
            ref var house = ref city.Buildings.GetSimulationRef(placed.BuildingId);
            city.Buildings.Upgrade(ref house);
            ReloadAndCheck(CitySnapshotV2.Capture(city), 2, out _);

            void ReloadAndCheck(CitySnapshotV2 save, byte level, out RestoredCityV2 restored)
            {
                var decoded = JsonSerializer.Deserialize<CitySnapshotV2>(JsonSerializer.Serialize(save, Fields), Fields);
                Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out restored));
                Assert.True(restored.Buildings.TryGet(placed.BuildingId, out var loaded));
                Assert.Equal(BuildingModel.TubeHouse, loaded.Model);
                Assert.Equal(legacy.Width, loaded.Width);
                Assert.Equal(legacy.Depth, loaded.Depth);
                Assert.Equal(legacy.Footprint.Value, loaded.Footprint);
                Assert.Equal(legacy.Position.Value, loaded.Position);
                Assert.Equal(legacy.YawRadians, loaded.YawRadians);
                Assert.Equal(legacy.Access.Value, loaded.Access);
                Assert.Equal(3, loaded.Style);
                Assert.Equal(level, loaded.Level);
            }
        }

        [Theory]
        [InlineData(4)]
        [InlineData(5)]
        public void GrowthKeepsAdjacentLotsOnBothSidesOfARotatedStreet(byte depth)
        {
            var (_, _, zones, buildings, street) = CreateCorridor(angle: .65f);
            int funds = buildings.Money;
            foreach (sbyte side in new sbyte[] { -1, 1 })
            {
                var styles = new HashSet<byte>();
                for (ushort col = 8; col <= 12; col++)
                {
                    for (byte row = 0; row < depth; row++)
                    {
                        Assert.True(zones.TryGetSlot(street, side, col, row, out var slot));
                        Assert.True(zones.TryAssignZone(slot.Id, ZoneCategory.Residential, ZoneDensity.Medium));
                    }
                    Assert.True(zones.TryGetSlot(street, side, col, 0, out var frontage));
                    Assert.True(buildings.TryDevelopTubeHouse(frontage, 1, out var placed));
                    Assert.True(buildings.TryGet(placed.BuildingId, out var house));
                    Assert.Equal(4f, house.Width);
                    Assert.Equal(depth * 4f, house.Depth);
                    Assert.Equal(side, house.Access.Side);
                    Assert.True(zones.TryGetParcel(house.OwnerParcel, out var parcel));
                    Assert.Equal(col, parcel.StartCol);
                    Assert.Equal(1, parcel.WidthCols);
                    Assert.Equal(depth, parcel.DepthRows);
                    styles.Add(house.Style);
                }
                Assert.Contains((byte)3, styles);
                Assert.Contains(styles, style => style < 3);
            }
            Assert.Equal(funds, buildings.Money);

            var saved = CitySnapshotV2.Capture(new CityEconomyV2(buildings, seed: 314), MapSpec.Classic);
            var decoded = JsonSerializer.Deserialize<CitySnapshotV2>(JsonSerializer.Serialize(saved, Fields), Fields);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var city));
            Assert.Equal(10, saved.Buildings.Length);
            foreach (var savedHouse in saved.Buildings)
            {
                var expected = savedHouse.Value;
                Assert.True(city.Buildings.TryGet(expected.Id, out var loaded));
                Assert.Equal(expected.Style, loaded.Style);
                Assert.Equal(expected.Position, loaded.Position);
                Assert.Equal(expected.YawRadians, loaded.YawRadians);
                Assert.Equal(expected.Footprint, loaded.Footprint);
                Assert.Equal(expected.Access, loaded.Access);
                Assert.Equal(expected.OwnerParcel, loaded.OwnerParcel);
                Assert.True(city.Zones.TryGetParcel(loaded.OwnerParcel, out var parcel));
                Assert.Equal(depth, parcel.DepthRows);
            }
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
        public void ApartmentZoningBelowFiveHundredResidentsGrowsMiniApartmentsAndRelievesDemand()
        {
            var (_, _, zones, buildings, street) = CreateCorridor();
            Assert.True(buildings.TryPlaceManual(BuildingModel.DieselPlant, new Vec2(109, 185), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.LargeWaterPump, new Vec2(53, 174), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.WastewaterWorks, new Vec2(59, 234), 0, 1, out _));
            Assert.True(buildings.TryPlaceManual(BuildingModel.SmallPark, new Vec2(184, 215), 0, 1, out _));
            var economy = new CityEconomyV2(buildings, seed: 2026);
            economy.Tick();
            Assert.Equal(0, economy.Population);
            int demandBefore = economy.ResidentialDemand;
            Assert.True(demandBefore > 0);
            for (ushort col = 0; col < 6; col++)
            for (byte row = 0; row < 6; row++)
            {
                Assert.True(zones.TryGetSlot(street, 1, col, row, out var slot));
                Assert.True(zones.TryAssignZone(slot.Id, ZoneCategory.Residential, ZoneDensity.High));
            }
            for (int tick = 0; tick < 60; tick++) economy.Tick();
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            var grown = Assert.Single(ids, id => buildings.GetSimulationRef(id).OwnerParcel.IsValid);
            Assert.True(buildings.TryGet(grown, out var apartment));
            Assert.Equal(BuildingModel.VnMiniApartment, apartment.Model);
            Assert.Equal(24f, apartment.Width);
            Assert.Equal(24f, apartment.Depth);
            Assert.Equal(1, apartment.Level);
            Assert.Equal(64, HousingRules.Capacity(UtilitiesV2.Facts(apartment)));
            Assert.InRange(economy.Population, 1, 64);
            Assert.True(economy.ResidentialDemand < demandBefore,
                $"Demand before zoning {demandBefore}, after move-in {economy.ResidentialDemand}.");
        }

        [Theory]
        [InlineData(Density.Low, 1, 1, 8)]
        [InlineData(Density.Medium, 1, 1, 24)]
        [InlineData(Density.High, 1, 1, 64)]
        [InlineData(Density.High, 2, 3, 422)]
        public void LegacyResidentialCapacityUsesSavedDensityAndRuleLotSize(Density density, byte width, byte depth, int capacity)
        {
            var home = new BuildingEntity
            {
                Type = CellType.Residential, Model = BuildingModel.Default, Density = density,
                Level = 1, RuleLotWidth = width, RuleLotDepth = depth
            };
            var saved = new SavedBuildingEntity(home);
            Assert.Equal(capacity, HousingRules.Capacity(UtilitiesV2.Facts(saved.Value)));
        }

        [Theory]
        [InlineData(false, BuildingModel.VnSocialHousing)]
        [InlineData(true, BuildingModel.VnMiniApartment)]
        public void LargeApartmentParcelRespectsUnlockAndHighRiseBan(bool highRiseBan, BuildingModel expected)
        {
            var (_, _, zones, buildings, street) = CreateCorridor(220);
            SupplyUtilitiesAndJobs(buildings);
            var economy = new CityEconomyV2(buildings, seed: 2026);
            economy.Tick();
            var snapshot = CitySnapshotV2.Capture(economy, MapSpec.Classic);
            snapshot.PeakPopulation = 500;
            economy.RestoreState(snapshot);
            economy.GlobalPolicies = CityPolicy.HighTechFocus | CityPolicy.GreenConservation |
                (highRiseBan ? CityPolicy.HighRiseBan : CityPolicy.None);
            Assert.True(zones.TryGetSlot(street, 1, 0, 0, out var frontage));
            var selection = new HashSet<EntityId>();
            zones.CollectUrbanApartmentSlots(frontage.Footprint.Center, wholeSide: true, selection);
            foreach (var id in selection)
            {
                Assert.True(zones.TryGetSlot(id, out var slot));
                if (slot.Col < 16 && slot.Row < 12)
                    Assert.True(zones.TryAssignZone(id, ZoneCategory.Residential, ZoneDensity.High));
            }
            Assert.True(zones.TryPlanParcel(street, 1, 0, 16, 12, out var plan));
            Assert.Equal(64f, plan.Footprint.HalfWidth * 2);
            Assert.Equal(48f, plan.Footprint.HalfDepth * 2);
            Assert.True(zones.TryGetSlot(frontage.Id, out frontage));
            Assert.True(economy.TryDevelopUrbanApartment(frontage));
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            var grown = Assert.Single(ids, id => buildings.GetSimulationRef(id).OwnerParcel.IsValid);
            Assert.True(buildings.TryGet(grown, out var apartment));
            Assert.Equal(expected, apartment.Model);
            Assert.Equal(highRiseBan ? 64 : 180, HousingRules.Capacity(UtilitiesV2.Facts(apartment)));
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

        [Theory]
        [InlineData(1, 0f)]
        [InlineData(2, .60f)]
        [InlineData(5, 0f)]
        [InlineData(8, 0f)]
        [InlineData(25, 0f)]
        public void ResidentialFloorPlatesFollowLevelAreaTargets(int baseStoreys, float originalSetback)
        {
            float baseArea = baseStoreys + originalSetback;
            for (byte level = 1; level <= 3; level++)
            {
                var floor = ResidentialFloorPlan.ForLevel(baseStoreys, level, originalSetback);
                Assert.Equal(baseArea * BuildingCatalog.LevelScale(100, level) / 100f, floor.FloorPlates, 4);
                Assert.InRange(floor.SetbackPlate, 0f, .85001f);
                Assert.Equal(baseStoreys, floor.MainStoreys);
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void ArchitectureHasDistinctFootprintsAndKeepsEachStoreyInsideItsEnvelope(byte level)
        {
            var floors = ResidentialFloorPlan.ForLevel(5, level);
            var widths = new HashSet<float>();
            for (int style = 0; style < 3; style++)
            {
                var shaft = ResidentialFloorPlan.Shaft(0, 0, 18, 14, style);
                Assert.True(widths.Add(shaft.Width));
                Assert.InRange(Math.Abs(shaft.X) + shaft.Width / 2, 0, 9f);
                Assert.InRange(Math.Abs(shaft.Z) + shaft.Depth / 2, 0, 7f);
                var cap = floors.Setback(shaft, style);
                Assert.InRange(Math.Abs(cap.X - shaft.X) + cap.Width / 2, 0, shaft.Width / 2 + .001f);
                Assert.InRange(Math.Abs(cap.Z - shaft.Z) + cap.Depth / 2, 0, shaft.Depth / 2 + .001f);
                if (floors.SetbackStoreys > 0)
                    Assert.Equal(shaft.Width * shaft.Depth * floors.SetbackPlate, cap.Width * cap.Depth, 3);
            }
        }

        [Fact]
        public void EveryResidentialModelOffersThreeDistinctStableStyleChoices()
        {
            foreach (BuildingModel model in Enum.GetValues(typeof(BuildingModel)))
            {
                if (model == BuildingModel.Default || BuildingCatalog.Get(model).Type != CellType.Residential) continue;
                var names = new HashSet<string>();
                int count = BuildingStyleCatalog.ResidentialCount(model);
                Assert.True(count >= 3, model.ToString());
                for (byte choice = 1; choice <= count; choice++)
                {
                    Assert.True(BuildingStyleCatalog.TryGetResidentialStyle(model, choice, out byte style));
                    Assert.Equal(choice - 1, style);
                    Assert.True(names.Add(BuildingStyleCatalog.Name(CellType.Residential, model, BuildingCatalog.DensityOf(model), style)));
                }
                Assert.False(BuildingStyleCatalog.TryGetResidentialStyle(model, 0, out _));
                Assert.False(BuildingStyleCatalog.TryGetResidentialStyle(model, (byte)(count + 1), out _));
            }
        }

        [Fact]
        public void ManualChoiceAndUpgradePreserveStyleResidentsAndFundsThroughUndoAndSave()
        {
            var (_, _, _, buildings, _) = CreateCorridor();
            SupplyUtilitiesAndJobs(buildings);
            var point = new Vec2(275, 219);
            Assert.True(buildings.TryQuoteManualPlacement(BuildingModel.VnMiniApartment, point, 0, 1,
                out var preview, out _, residentialStyleChoice: 3));
            Assert.Equal(2, preview.Style);
            Assert.True(buildings.TryPlaceManual(BuildingModel.VnMiniApartment, point, 0, 1, out var placement,
                residentialStyleChoice: 3));
            var id = placement.BuildingId;
            var economy = new CityEconomyV2(buildings, seed: 2026);
            economy.Tick();

            ref var home = ref buildings.GetSimulationRef(id);
            Assert.Equal(preview.Style, home.Style);
            home.Coverage = CoverageV2.Education | CoverageV2.Health | CoverageV2.Police | CoverageV2.Fire | CoverageV2.Park;
            Assert.Equal(ResidentialUpgradeIssue.Occupancy, economy.QuoteResidentialUpgrade(id, out _, out _, out _));
            home.ResidentCount = 64;
            int funds = buildings.Money;

            Assert.Equal(ResidentialUpgradeIssue.None, economy.QuoteResidentialUpgrade(id, out byte next, out int cost, out int extra));
            Assert.Equal(2, next);
            Assert.True(cost > 0 && extra > 0);
            buildings.ApplyOperatingResult(cost - 1 - funds);
            Assert.Equal(ResidentialUpgradeIssue.Funds, economy.QuoteResidentialUpgrade(id, out _, out _, out _));
            Assert.False(economy.TryUpgradeResidential(id, next, out _, out _));
            Assert.Equal(1, home.Level);
            Assert.Equal(cost - 1, buildings.Money);
            buildings.ApplyOperatingResult(funds - buildings.Money);
            Assert.True(economy.TryUpgradeResidential(id, next, out var undo, out var redo));
            Assert.Equal(funds - cost, buildings.Money);
            Assert.Equal(2, home.Level);
            Assert.Equal(2, home.Style);
            Assert.Equal(64, home.ResidentCount);
            Assert.False(economy.TryUpgradeResidential(id, next, out _, out _));
            Assert.True(undo());
            Assert.Equal(1, home.Level);
            Assert.Equal(funds, buildings.Money);
            Assert.False(undo());
            Assert.True(redo());
            Assert.Equal(funds - cost, buildings.Money);

            var saved = CitySnapshotV2.Capture(economy, new MapSpec(MapStyle.RiverDelta, 1));
            var reopened = JsonSerializer.Deserialize<CitySnapshotV2>(JsonSerializer.Serialize(saved, Fields), Fields);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(reopened, out var city));
            Assert.True(city.Buildings.TryGet(id, out var loaded));
            Assert.Equal(2, loaded.Level);
            Assert.Equal(2, loaded.Style);
            Assert.Equal(64, loaded.ResidentCount);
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
