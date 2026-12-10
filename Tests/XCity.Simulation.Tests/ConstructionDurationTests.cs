using Xunit;

namespace XCity.Tests
{
    public sealed class ConstructionDurationTests
    {
        [Fact]
        public void SmallResidentialLotsUseMinimumDuration()
        {
            float smallHome = BuildingRules.ConstructionDurationSeconds(4f, 8f, 4f);
            Assert.Equal(BuildingRules.MinConstructionDurationSeconds, smallHome, precision: 3);
        }

        [Theory]
        [InlineData(BuildingModel.WaterPump, 6f, 7f)]
        [InlineData(BuildingModel.SewagePlant, 7f, 8f)]
        [InlineData(BuildingModel.DieselPlant, 8f, 9f)]
        [InlineData(BuildingModel.Landfill, 10f, 10f)]
        public void StarterUtilitiesFinishSoonerUsingTheirActualDimensions(BuildingModel model, float low, float high)
        {
            Assert.Equal(model == BuildingModel.Landfill ? 200 : 0, BuildingCatalog.UnlockPopulation(model));
            var footprint = BuildingCatalog.Footprint(model);
            float width = footprint.Width * 4f;
            float depth = footprint.Depth * 4f;
            float height = BuildingCatalog.MetricUtilityHeight(model);
            float original = BuildingRules.ConstructionDurationSeconds(width, depth, height);
            float duration = BuildingRules.ConstructionDurationSeconds(width, depth, height, model: model);

            Assert.InRange(duration, BuildingRules.MinConstructionDurationSeconds, BuildingRules.StarterMaxConstructionDurationSeconds);
            Assert.InRange(duration, low, high);
            Assert.True(duration < original);
        }

        [Theory]
        [InlineData(BuildingModel.CoalPlant, 64f, 48f, 48f)]
        [InlineData(BuildingModel.GasPlant, 48f, 32f, 27f)]
        [InlineData(BuildingModel.VnIndustrialComplex, 32f, 24f, 16f)]
        [InlineData(BuildingModel.RegionalAirport, 60f, 60f, 20f)]
        [InlineData(BuildingModel.WastewaterWorks, 48f, 36f, 11f)]
        public void AdvancedBuildingsKeepOriginalConstructionDuration(BuildingModel model, float width, float depth, float height)
        {
            float original = BuildingRules.ConstructionDurationSeconds(width, depth, height);
            Assert.Equal(original, BuildingRules.ConstructionDurationSeconds(width, depth, height, model: model));
            Assert.True(original > BuildingRules.StarterMaxConstructionDurationSeconds);
        }

        [Fact]
        public void UnspecifiedModelKeepsOriginalScalingAndLargeBuildingCap()
        {
            float midLarge = BuildingRules.ConstructionDurationSeconds(20f, 20f, 16f);
            float industrialComplex = BuildingRules.ConstructionDurationSeconds(32f, 24f, 16f);
            float giantComplex = BuildingRules.ConstructionDurationSeconds(40f, 32f, 24f);
            float maxComplex = BuildingRules.ConstructionDurationSeconds(60f, 60f, 60f);

            Assert.InRange(midLarge, 28f, 35f);
            Assert.True(industrialComplex >= 48f);
            Assert.True(giantComplex >= 68f);
            Assert.Equal(BuildingRules.MaxConstructionDurationSeconds, maxComplex, precision: 3);
        }

        [Fact]
        public void StarterCustomParkUsesTheShorterPolygonDuration()
        {
            float original = BuildingRules.ConstructionDurationSeconds(24f, 24f, 1.5f, isCustomPolygon: true);
            float duration = BuildingRules.ConstructionDurationSeconds(24f, 24f, 1.5f, isCustomPolygon: true, model: BuildingModel.SmallPark);
            Assert.Equal(11.2f, original, precision: 3);
            Assert.InRange(duration, BuildingRules.MinConstructionDurationSeconds, BuildingRules.StarterMaxConstructionDurationSeconds);
            Assert.True(duration < original);
        }
    }
}
