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
            Assert.Equal(CitySnapshotV2.CurrentFormat, snapshot.FormatVersion);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var city));
            Assert.Equal(snapshot.Statistics.Population, city.Economy.Population);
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
    }
}
