using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Simulation.Tests
{
    public sealed class UiLabelsAndAutoZoningTests
    {
        [Theory]
        [InlineData(RoadKind.Street, 2, "Đường 2 làn")]
        [InlineData(RoadKind.Street, 4, "Đường 4 làn")]
        [InlineData(RoadKind.Avenue, 6, "Đại lộ 6 làn")]
        [InlineData(RoadKind.OneWay, 3, "Đường một chiều · 3 làn")]
        [InlineData(RoadKind.Highway, 4, "Đường cao tốc")]
        public void InspectorRoadTitleUsesTheActualLaneProfile(RoadKind kind, byte lanes, string title)
        {
            var road = new RoadEdge { Kind = kind, LaneFlags = lanes };
            Assert.Equal(title, UiText.InspectorRoadTitle(road));
        }

        [Fact]
        public void RoadAndPublicCategoryLabelsMatchVietnameseUiSpec()
        {
            Assert.Equal("Đường 2 chiều", UiText.RoadKind(RoadKind.Street));
            Assert.Equal("Đường 2 chiều", UiText.RoadName(RoadType.Street));
            Assert.Equal("Đường 1 chiều", UiText.RoadKind(RoadKind.OneWay));
            Assert.Equal("Đường 1 chiều", UiText.RoadName(RoadType.OneWay));

            Assert.Equal("Công cộng", UiText.Parks);
            Assert.Equal("Công viên", UiText.CustomPark);
        }

        [Fact]
        public void AutoAndManualZoneModeLabelsArePopulatedInUiText()
        {
            Assert.Equal("Tự động", UiText.AutoZoneMode);
            Assert.Equal("Thủ công", UiText.ManualPlopMode);
            Assert.Equal("Quay lại", UiText.PickerBack);
            Assert.Equal("Nhà ở › Thủ công", UiText.PickerBreadcrumb(UiText.Residential, UiText.ManualPlopMode));

            Assert.False(string.IsNullOrWhiteSpace(UiText.ZoneTubeHouse));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ZoneRuralHome));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ZoneUrbanApartment));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ZoneCommercialStreet));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ZoneCommercialPlaza));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ZoneCommercialTower));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ZoneIndustrialLight));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ZoneIndustrialHeavy));

            Assert.False(string.IsNullOrWhiteSpace(UiText.ManualResTownhouse));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ManualResVilla));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ManualResApartment));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ManualComMarket));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ManualComMall));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ManualComOffice));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ManualIndWorkshop));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ManualIndFactory));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ManualIndComplex));
            Assert.False(string.IsNullOrWhiteSpace(UiText.ManualIndAgri));
        }

        [Theory]
        [InlineData(BuildingModel.Market, "Chợ dân sinh")]
        [InlineData(BuildingModel.NightMarket, "Chợ đêm")]
        [InlineData(BuildingModel.VnWholesaleMarket, "Chợ trung tâm / Chợ đầu mối")]
        public void CommercialMarketCardsUseDistinctCatalogNames(BuildingModel model, string name)
        {
            Assert.Equal(name, BuildingCatalog.Get(model).Name);
        }

        [Fact]
        public void AutoZonePaintUsesFullStripDepthWithoutManualDepthPicker()
        {
            var terrain = new ContinuousHeightmap(65, 4f);
            for (int i = 0; i < 65 * 65; i++) terrain.SetHeight(i, 4f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(40, 4, 128);
            var b = new Vec3(200, 4, 128);
            var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, terrain);
            zones.SyncWithRoadNetwork();

            Assert.True(zones.TryGetSlot(edge, 1, 4, 0, out var frontage));
            var selection = new HashSet<EntityId>();
            zones.CollectPaintSlots(frontage.Footprint.Center, wholeSide: false, selection);

            Assert.Equal(ZoneStripSystem.AutoPaintDepth, selection.Count);
            Assert.Equal(ZoneStripSystem.MaxDepth, selection.Count);
        }

        [Theory]
        [InlineData(ZoneCategory.Residential, ZoneDensity.Low)]
        [InlineData(ZoneCategory.Residential, ZoneDensity.Medium)]
        [InlineData(ZoneCategory.Residential, ZoneDensity.High)]
        [InlineData(ZoneCategory.Commercial, ZoneDensity.Low)]
        [InlineData(ZoneCategory.Commercial, ZoneDensity.High)]
        [InlineData(ZoneCategory.Industrial, ZoneDensity.Low)]
        [InlineData(ZoneCategory.Industrial, ZoneDensity.High)]
        public void AutoPaintedZoneDevelopsMatchingBuildingWithoutManualLotSizeSelection(ZoneCategory category, ZoneDensity density)
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            for (int i = 0; i < 129 * 129; i++) terrain.SetHeight(i, 4f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(40, 4, 200);
            var b = new Vec3(360, 4, 200);
            var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, 500_000, zones);
            zones.SyncWithRoadNetwork();

            var selection = new HashSet<EntityId>();
            for (ushort col = 2; col < 12; col++)
            {
                Assert.True(zones.TryGetSlot(edge, 1, col, 0, out var slot));
                zones.CollectPaintSlots(slot.Footprint.Center, wholeSide: false, selection);
            }
            Assert.NotEmpty(selection);

            foreach (var id in selection)
                zones.TryAssignZone(id, category, density);

            Assert.True(zones.TryGetSlot(edge, 1, 2, 0, out var frontage));
            bool developed = category == ZoneCategory.Residential && density == ZoneDensity.Low
                ? buildings.TryDevelopRuralHome(frontage, BuildingManagerV2.RuralHomeMinWidthCells, out _)
                : category == ZoneCategory.Residential && density == ZoneDensity.Medium
                    ? buildings.TryDevelopTubeHouse(frontage, 1, out _)
                    : buildings.TryDevelop(frontage, out _);

            Assert.True(developed, $"Expected auto-painted {category}/{density} zone to develop without manual depth selection.");
        }
    }
}
