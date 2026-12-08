using Xunit;

namespace XCity.Tests
{
    public sealed class ConstructionDurationTests
    {
        [Fact]
        public void SmallResidentialLotsStartImmediatelyWithSingleTruckAndNoHalfwayWave()
        {
            float smallHome = BuildingRules.ConstructionDurationSeconds(4f, 8f, 4f);
            Assert.Equal(BuildingRules.MinConstructionDurationSeconds, smallHome, precision: 3);
            Assert.Equal(1, BuildingRules.ConstructionTruckCount(4f, 8f, 4f));
            Assert.Equal(0, BuildingRules.ConstructionHalfwayTruckCount(4f, 8f, 4f));
            Assert.False(BuildingRules.RequiresConstructionDeliveryToStart(4f, 8f, 4f));
        }

        [Fact]
        public void MidLargeBuildingsUseSingleInitialWaveWhileMegaComplexesDispatchSecondWaveAtHalfway()
        {
            float midLarge = BuildingRules.ConstructionDurationSeconds(20f, 20f, 16f);
            float industrialComplex = BuildingRules.ConstructionDurationSeconds(32f, 24f, 16f);
            float giantComplex = BuildingRules.ConstructionDurationSeconds(40f, 32f, 24f);
            float maxComplex = BuildingRules.ConstructionDurationSeconds(60f, 60f, 60f);

            Assert.InRange(midLarge, 28f, 35f);
            Assert.Equal(2, BuildingRules.ConstructionTruckCount(20f, 20f, 16f));
            Assert.Equal(0, BuildingRules.ConstructionHalfwayTruckCount(20f, 20f, 16f));
            Assert.True(BuildingRules.RequiresConstructionDeliveryToStart(20f, 20f, 16f));

            Assert.True(industrialComplex >= 48f);
            Assert.Equal(3, BuildingRules.ConstructionTruckCount(32f, 24f, 16f));
            Assert.Equal(2, BuildingRules.ConstructionHalfwayTruckCount(32f, 24f, 16f));

            Assert.True(giantComplex >= 68f);
            Assert.Equal(3, BuildingRules.ConstructionTruckCount(40f, 32f, 24f));
            Assert.Equal(3, BuildingRules.ConstructionHalfwayTruckCount(40f, 32f, 24f));

            Assert.Equal(BuildingRules.MaxConstructionDurationSeconds, maxComplex, precision: 3);
        }

        [Fact]
        public void CustomPolygonParksStartImmediatelyWithNoHalfwayWave()
        {
            float park = BuildingRules.ConstructionDurationSeconds(24f, 24f, 1.5f, isCustomPolygon: true);
            float mall = BuildingRules.ConstructionDurationSeconds(24f, 24f, 18f, isCustomPolygon: false);

            Assert.InRange(park, 4.0f, 18.0f);
            Assert.True(park < mall);
            Assert.False(BuildingRules.RequiresConstructionDeliveryToStart(24f, 24f, 1.5f, isCustomPolygon: true));
            Assert.Equal(0, BuildingRules.ConstructionHalfwayTruckCount(24f, 24f, 1.5f, isCustomPolygon: true));
        }
    }
}
