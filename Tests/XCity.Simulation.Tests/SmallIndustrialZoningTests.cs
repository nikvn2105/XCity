using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class SmallIndustrialZoningTests
    {
        [Theory]
        [InlineData(ZoneDensity.Medium, 0, BuildingModel.VnMechanicalPlant)]
        [InlineData(ZoneDensity.Medium, 1, BuildingModel.VnGarmentFactory)]
        [InlineData(ZoneDensity.Medium, 2, BuildingModel.VnLogisticsCenter)]
        [InlineData(ZoneDensity.High, 0, BuildingModel.VnFoodFactory)]
        [InlineData(ZoneDensity.High, 1, BuildingModel.VnElectronicsPlant)]
        [InlineData(ZoneDensity.High, 2, BuildingModel.VnIndustrialComplex)]
        public void IndustrialCampusUsesPaintedDepthAndFullMetricFootprint(ZoneDensity density,
            int variant, BuildingModel expected)
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            for (int i = 0; i < 129 * 129; i++) terrain.SetHeight(i, 3);
            var roads = new RoadNetworkV2(512);
            var from = new Vec3(24, 3, 246);
            var to = new Vec3(480, 3, 246);
            var edge = roads.AddEdge(roads.AddNode(from), roads.AddNode(to), CubicBezier3D.Line(from, to), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, 500000, zones);
            zones.SyncWithRoadNetwork();
            Assert.True(zones.TryGetSlot(edge, 1, 12, 0, out var frontage));
            var selection = new HashSet<EntityId>();
            zones.CollectIndustrialPaintSlots(frontage.Footprint.Center, density, true, selection);
            foreach (var id in selection) zones.TryAssignZone(id, ZoneCategory.Industrial, density);
            Assert.True(zones.TryGetSlot(edge, 1, 12, 0, out frontage));
            Assert.True(zones.TryGetSlot(edge, 1, 12, 10, out var deep), $"selection={selection.Count}");
            Assert.Equal(ZoneCategory.Industrial, deep.Category);
            var planned = BuildingCatalog.Footprint(expected);
            for (ushort col = 12; col < 12 + planned.Width; col++)
            for (byte row = 0; row < planned.Depth; row++)
            {
                Assert.True(zones.TryGetSlot(edge, 1, col, row, out var cell));
                Assert.True(!cell.Blocked && cell.Category == ZoneCategory.Industrial, $"col={col} row={row} blocked={cell.Blocked} category={cell.Category}");
            }
            Assert.True(zones.TryPlanParcel(edge, 1, 12, (byte)planned.Width, (byte)planned.Depth, out _), $"width={planned.Width}, depth={planned.Depth}");
            if (density == ZoneDensity.High)
                Assert.False(buildings.TryDevelopIndustrialCampus(frontage, variant, 0));
            Assert.True(buildings.TryDevelopIndustrialCampus(frontage, variant, int.MaxValue));
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            Assert.True(buildings.TryGet(Assert.Single(ids), out var building));
            var size = BuildingCatalog.Footprint(expected);
            Assert.Equal(expected, building.Model);
            Assert.Equal(size.Width * ZoneStripSystem.ZoneUnit, building.Width);
            Assert.Equal(size.Depth * ZoneStripSystem.ZoneUnit, building.Depth);
            Assert.True(building.OwnerParcel.IsValid);
        }

        [Fact]
        public void PaintedCurvedFrontageDevelopsAllNineWorkshops()
        {
            var site = new IndustrialSite();
            int variants = 0;
            ushort column = 4;
            for (int variant = 0; variant < 9; variant++)
            {
                BuildingEntity workshop = default;
                while (column < IndustrialSite.PaintedColumns && !site.TryDevelop(column++, variant, out workshop))
                {
                    // Some tangent-aligned rectangles on the bend overlap the road.
                }
                Assert.True(workshop.Id.IsValid, $"No buildable frontage for variant {variant}.");
                column += 4;
                Assert.True(workshop.IsSmallIndustrialWorkshop && workshop.Access.IsValid);
                Assert.Equal(CellType.Industrial, workshop.Type);
                Assert.Equal(1, workshop.Level);
                Assert.InRange(workshop.Width, 8, 16);
                Assert.InRange(workshop.Depth, 8, 16);
                Assert.InRange(workshop.Style, 0, 2);
                variants |= 1 << (3 * workshop.Style + IndustryIndex(workshop.Model));
            }
            Assert.Equal(0x1ff, variants);
        }

        [Fact]
        public void TwoPaintedRowsAreEnoughForAnEightMetreWorkshop()
        {
            var site = new IndustrialSite(paintedDepth: 2);
            var workshop = site.Develop(4, 0);
            Assert.Equal(8, workshop.Width);
            Assert.Equal(8, workshop.Depth);
        }

        [Theory]
        [InlineData(0, BuildingModel.Workshop, SupplySectorKind.MachineryElectronics)]
        [InlineData(1, BuildingModel.Factory, SupplySectorKind.AgriFood)]
        [InlineData(2, BuildingModel.Warehouse, SupplySectorKind.TextileConsumer)]
        public void EachWorkshopSuppliesItsOwnSectorAndImprovesAcrossThreeLevels(
            int variant, BuildingModel model, SupplySectorKind sector)
        {
            var site = new IndustrialSite();
            var placed = site.Develop(4, variant);
            ref var workshop = ref site.Buildings.GetSimulationRef(placed.Id);
            Assert.Equal(model, workshop.Model);
            workshop.NetworkId = 1;
            workshop.Powered = workshop.Watered = workshop.Sewered = true;

            var ids = new List<EntityId> { workshop.Id };
            var supply = new SupplyChainV2();
            var report = supply.Evaluate(site.Buildings, ids, null, null, starterTown: false);
            // Machinery InputUnits records production before the export throughput cap.
            Assert.Equal(sector == SupplySectorKind.MachineryElectronics, report.MachineryElectronics.InputUnits > 0);
            Assert.Equal(sector == SupplySectorKind.AgriFood, report.AgriFood.OutputUnits > 0);
            Assert.Equal(sector == SupplySectorKind.TextileConsumer, report.TextileConsumer.OutputUnits > 0);
            Assert.InRange(ServiceCatalog.Jobs(UtilitiesV2.Facts(workshop)), 8, 14);

            for (int i = 0; i < 8; i++)
                supply.Evaluate(site.Buildings, ids, null, null, starterTown: false);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 32; i++)
                supply.Evaluate(site.Buildings, ids, null, null, starterTown: false);
            Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());

            var pollution = new ScalarFieldsV2(site.Terrain.WorldSize);
            pollution.RefreshPollution(site.Roads, site.Buildings);
            float initialAir = pollution.SampleAirPollution(placed.Footprint.Center);
            Assert.True(initialAir > 0);
            site.Buildings.Upgrade(ref workshop);
            Assert.Equal(2, workshop.Level);
            Assert.InRange(ServiceCatalog.Jobs(UtilitiesV2.Facts(workshop)), 16, 26);
            site.Buildings.Upgrade(ref workshop);
            site.Buildings.Upgrade(ref workshop);
            Assert.Equal(3, workshop.Level);
            Assert.InRange(ServiceCatalog.Jobs(UtilitiesV2.Facts(workshop)), 28, 40);
            Assert.Equal(placed.Model, workshop.Model);
            Assert.Equal(placed.Style, workshop.Style);
            Assert.Equal(placed.Footprint, workshop.Footprint);
            pollution.RefreshPollution(site.Roads, site.Buildings);
            Assert.InRange(pollution.SampleAirPollution(placed.Footprint.Center) / initialAir, .63f, .67f);
        }

        [Fact]
        public void ExistingDemoSnapshotLoadsWithoutAnIndustrialMigration()
        {
            string path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
                "../../../../../Assets/Resources/XCityDemoCityV2.json"));
            var snapshot = JsonSerializer.Deserialize<CitySnapshotV2>(File.ReadAllText(path),
                new JsonSerializerOptions { IncludeFields = true });
            Assert.InRange(snapshot.FormatVersion, 4, CitySnapshotV2.CurrentFormat);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var city));
            Assert.Equal(snapshot.Statistics.Population, city.Economy.Population);

            var found = new HashSet<BuildingModel>();
            foreach (var saved in snapshot.Buildings)
            {
                if (!BuildingRules.IsSmallIndustrial(saved.Model) || saved.OwnerParcel.Value.IsValid) continue;
                Assert.True(city.Buildings.TryGet(saved.Id.Value, out var building));
                Assert.Equal(saved.Model, building.Model);
                Assert.Equal(saved.Style, building.Style);
                Assert.Equal(saved.Width, building.Width);
                Assert.Equal(saved.Depth, building.Depth);
                Assert.False(building.IsSmallIndustrialWorkshop);
                Assert.Equal(0, UtilitiesV2.Facts(building).WorkshopAreaCells);
                found.Add(building.Model);
            }
            Assert.Equal(3, found.Count);
        }

        [Fact]
        public void PaintedCurvedRoadGrowsAllNineWorkshopsAndPersistsThem()
        {
            var city = new WorkshopCity();
            var selection = new HashSet<EntityId>();
            foreach (sbyte side in new sbyte[] { -1, 1 })
            {
                Assert.True(city.Zones.TryGetSlot(city.CurveEdge, side, 60, 0, out var frontage));
                city.Zones.CollectWorkshopPaintSlots(frontage.Footprint.Center, wholeSide: true, selection);
            }
            Assert.NotEmpty(selection);
            foreach (var id in selection)
            {
                Assert.True(city.Zones.TryGetSlot(id, out var slot));
                Assert.InRange(slot.Row, (byte)0, (byte)3);
                if (!slot.Blocked) Assert.True(city.Zones.TryAssignZone(id, ZoneCategory.Industrial, ZoneDensity.Low));
            }

            var ids = new List<EntityId>();
            var variants = new HashSet<(BuildingModel Model, byte Style)>();
            for (int tick = 0; tick < 360 && variants.Count < 9; tick++)
            {
                city.Economy.Tick();
                if ((tick + 1) % CityEconomyV2.GrowthInterval != 0) continue;
                city.Buildings.CopyIds(ids);
                foreach (var id in ids)
                {
                    Assert.True(city.Buildings.TryGet(id, out var building));
                    if (building.Type != CellType.Industrial) continue;
                    Assert.True(building.IsSmallIndustrialWorkshop);
                    Assert.InRange(building.Style, (byte)0, (byte)2);
                    Assert.InRange(building.Width, 8f, 16f);
                    Assert.InRange(building.Depth, 8f, 16f);
                    Assert.Equal(city.CurveEdge, building.Access.EdgeId);
                    Assert.True(city.Zones.TryGetParcel(building.OwnerParcel, out var parcel));
                    Assert.Equal(building.Footprint, parcel.Footprint);
                    city.Curve.SampleAtDistance(parcel.FrontageDistance, out _, out var tangent);
                    Assert.InRange(MathF.Abs(tangent.X * building.Access.OutwardNormal.X +
                        tangent.Z * building.Access.OutwardNormal.Z), 0f, .0001f);
                    variants.Add((building.Model, building.Style));
                }
            }

            foreach (var model in new[] { BuildingModel.Workshop, BuildingModel.Factory, BuildingModel.Warehouse })
                for (byte style = 0; style < 3; style++)
                    Assert.Contains((model, style), variants);

            var fields = new JsonSerializerOptions { IncludeFields = true };
            var checkpoint = CitySnapshotV2.Capture(city.Economy, MapSpec.Classic);
            var decoded = JsonSerializer.Deserialize<CitySnapshotV2>(JsonSerializer.Serialize(checkpoint, fields), fields);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var restored));
            foreach (var id in ids)
            {
                Assert.True(city.Buildings.TryGet(id, out var original));
                if (!original.IsSmallIndustrialWorkshop) continue;
                Assert.True(restored.Buildings.TryGet(id, out var saved));
                Assert.True(saved.IsSmallIndustrialWorkshop);
                Assert.Equal(original.Model, saved.Model);
                Assert.Equal(original.Style, saved.Style);
                Assert.Equal(original.Level, saved.Level);
                Assert.Equal(original.OwnerParcel, saved.OwnerParcel);
                Assert.Equal(original.Width, saved.Width);
                Assert.Equal(original.Depth, saved.Depth);
                Assert.InRange((original.Footprint.Center - saved.Footprint.Center).Length, 0f, .001f);
                Assert.InRange(MathF.Abs(original.YawRadians - saved.YawRadians), 0f, .0001f);
            }
        }

        [Fact]
        public void WorkshopGrowsThroughEveryLevelAndCutsPollutionWithoutAFreightHub()
        {
            var city = new WorkshopCity();
            city.PaintTwoByTwo();
            var ids = new List<EntityId>();
            var levels = new List<byte>();
            var pollution = new List<float>();
            EntityId workshop = default;
            for (int tick = 0; tick < 360 && levels.Count < 3; tick++)
            {
                city.Economy.Tick();
                if (!workshop.IsValid)
                {
                    city.Buildings.CopyIds(ids);
                    workshop = ids.Find(id => city.Buildings.GetSimulationRef(id).IsSmallIndustrialWorkshop);
                }
                if (!workshop.IsValid || !city.Buildings.TryGet(workshop, out var building) ||
                    (levels.Count > 0 && building.Level == levels[levels.Count - 1])) continue;

                levels.Add(building.Level);
                int jobs = ServiceCatalog.Jobs(UtilitiesV2.Facts(building));
                Assert.Equal(building.Level == 1 ? 8 : building.Level == 2 ? 16 : 28, jobs);
                city.Economy.Fields.RefreshPollution(city.Roads, city.Buildings);
                pollution.Add(city.Economy.Fields.SampleAirPollution(building.Footprint.Center));
            }

            Assert.False(city.Economy.SupplyChain.HasPortOrRailTradeHub);
            Assert.Equal(new byte[] { 1, 2, 3 }, levels);
            Assert.True(pollution[0] > 0f);
            Assert.InRange(pollution[1], pollution[2], pollution[0]);
            Assert.Equal(.65f, pollution[2] / pollution[0], precision: 4);
        }

        [Fact]
        public void ExplicitOneTileIndustrialParcelKeepsLegacyJobs()
        {
            var city = new WorkshopCity();
            var frontage = city.PaintTwoByTwo();
            Assert.True(city.Buildings.TryPlaceOnParcel(frontage.EdgeId, frontage.Side, frontage.Col,
                1, 1, BuildingModel.Factory, out var placement));
            Assert.True(city.Buildings.TryGet(placement.BuildingId, out var building));
            Assert.False(building.IsSmallIndustrialWorkshop);
            Assert.Equal(24, ServiceCatalog.Jobs(UtilitiesV2.Facts(building)));
        }

        private static int IndustryIndex(BuildingModel model) => model switch
        {
            BuildingModel.Workshop => 0,
            BuildingModel.Factory => 1,
            BuildingModel.Warehouse => 2,
            _ => throw new InvalidOperationException($"Unexpected zoned industrial model {model}.")
        };

        private sealed class IndustrialSite
        {
            internal const int PaintedColumns = 105;
            internal readonly ContinuousHeightmap Terrain = new ContinuousHeightmap(257, 2f);
            internal readonly RoadNetworkV2 Roads = new RoadNetworkV2(512f);
            internal readonly ZoneStripSystem Zones;
            internal readonly BuildingManagerV2 Buildings;
            internal readonly EntityId Edge;

            internal IndustrialSite(int paintedDepth = 4)
            {
                for (int i = 0; i < 257 * 257; i++) Terrain.SetHeight(i, 3f);
                var start = new Vec3(20, 3, 120);
                var end = new Vec3(472, 3, 159);
                var curve = new CubicBezier3D(start, new Vec3(165, 3, 107), new Vec3(324, 3, 176), end);
                Edge = Roads.AddEdge(Roads.AddNode(start), Roads.AddNode(end), curve, RoadKind.Street);
                Zones = new ZoneStripSystem(Roads, Terrain);
                Buildings = new BuildingManagerV2(Roads, Terrain, 1_000_000, Zones);
                Zones.SyncWithRoadNetwork();
                for (ushort column = 0; column < PaintedColumns; column++)
                for (byte row = 0; row < paintedDepth; row++)
                    if (Zones.TryGetSlot(Edge, 1, column, row, out var slot))
                        Zones.TryAssignZone(slot.Id, ZoneCategory.Industrial, ZoneDensity.Low);
            }

            internal BuildingEntity Develop(ushort column, int variant)
            {
                Assert.True(TryDevelop(column, variant, out var placed), $"No parcel at column {column}.");
                return placed;
            }

            internal bool TryDevelop(ushort column, int variant, out BuildingEntity placed)
            {
                placed = default;
                if (!Zones.TryGetSlot(Edge, 1, column, 0, out var frontage) ||
                    !ZoneStripSystem.UsesSmallIndustrialLots(frontage.Category, frontage.Density) ||
                    !Buildings.TryDevelopSmallIndustrial(frontage, variant)) return false;
                Assert.True(Zones.TryGetSlot(frontage.Id, out var occupied));
                Assert.True(Buildings.TryGet(occupied.OccupyingBuilding, out placed));
                return true;
            }
        }

        private sealed class WorkshopCity
        {
            internal readonly RoadNetworkV2 Roads = new RoadNetworkV2(1024);
            internal readonly ZoneStripSystem Zones;
            internal readonly BuildingManagerV2 Buildings;
            internal readonly CityEconomyV2 Economy;
            internal readonly EntityId CurveEdge;
            internal readonly CubicBezier3D Curve;

            internal WorkshopCity()
            {
                var terrain = new ContinuousHeightmap(257, 4);
                for (int x = 0; x < 257; x++)
                    for (int z = 0; z < 257; z++)
                        terrain.SetHeight(x * 257 + z, Math.Min(2f, (756 + RoadProfile.Get(RoadKind.Street).HalfWidth +
                            2 + (x * 4 < 200 ? 24 : 36) - z * 4f) * .025f));

                var start = new Vec3(200, 2, 300);
                var end = new Vec3(960, 2, 460);
                var west = new Vec3(40, 2, 300);
                var shore = new Vec3(200, 2, 756);
                var shoreWest = new Vec3(80, 2, 756);
                var shoreEast = new Vec3(320, 2, 756);
                var startId = Roads.AddNode(start);
                var shoreId = Roads.AddNode(shore);
                Curve = new CubicBezier3D(start, new Vec3(465, 2, 300), new Vec3(695, 2, 460), end);
                CurveEdge = Roads.AddEdge(startId, Roads.AddNode(end), Curve, RoadKind.Street);
                Roads.AddEdge(Roads.AddNode(west), startId, CubicBezier3D.Line(west, start), RoadKind.Street);
                Roads.AddEdge(startId, shoreId, CubicBezier3D.Line(start, shore), RoadKind.Street);
                Roads.AddEdge(Roads.AddNode(shoreWest), shoreId, CubicBezier3D.Line(shoreWest, shore), RoadKind.Street);
                Roads.AddEdge(shoreId, Roads.AddNode(shoreEast), CubicBezier3D.Line(shore, shoreEast), RoadKind.Street);

                Zones = new ZoneStripSystem(Roads, terrain);
                Buildings = new BuildingManagerV2(Roads, terrain, 5_000_000, Zones) { BypassPollutionSeparation = true };
                Place(BuildingModel.FusionPlant, 100, 280);
                Place(BuildingModel.LargeWaterPump, 140, 776);
                Place(BuildingModel.WastewaterWorks, 260, 781.9f);
                var homes = Place(BuildingModel.VnMegaUrban, 210, 544);
                Buildings.GetSimulationRef(homes).ResidentCount = 1200;
                Economy = new CityEconomyV2(Buildings, seed: 42);
            }

            internal ZoneSlot PaintTwoByTwo()
            {
                for (ushort col = 60; col < 62; col++)
                    for (byte row = 0; row < 2; row++)
                    {
                        Assert.True(Zones.TryGetSlot(CurveEdge, 1, col, row, out var slot));
                        Assert.True(Zones.TryAssignZone(slot.Id, ZoneCategory.Industrial, ZoneDensity.Low));
                    }
                Assert.True(Zones.TryGetSlot(CurveEdge, 1, 60, 0, out var frontage));
                return frontage;
            }

            private EntityId Place(BuildingModel model, float x, float z)
            {
                Assert.True(Buildings.TryPlaceManual(model, new Vec2(x, z), 0, 1, out var placement),
                    $"Could not place {model} at ({x}, {z}).");
                return placement.BuildingId;
            }
        }
    }
}
