using Xunit;

namespace XCity.Tests
{
    public sealed class ConstructionDurationTests
    {
        [Fact]
        public void SmallResidentialLotsStartImmediatelyWithSingleTruck()
        {
            float smallHome = BuildingRules.ConstructionDurationSeconds(4f, 8f, 4f);
            Assert.Equal(BuildingRules.MinConstructionDurationSeconds, smallHome, precision: 3);
            Assert.Equal(1, BuildingRules.ConstructionTruckCount(4f, 8f, 4f));
            Assert.False(BuildingRules.RequiresConstructionDeliveryToStart(4f, 8f, 4f));
        }

        [Fact]
        public void LargerAndTallerBuildingsWaitForDeliveryAndTakeLongEnoughUpToCap()
        {
            float smallHome = BuildingRules.ConstructionDurationSeconds(4f, 8f, 4f);
            float midSchool = BuildingRules.ConstructionDurationSeconds(12f, 12f, 12f);
            float largeMall = BuildingRules.ConstructionDurationSeconds(20f, 20f, 16f);
            float tallTower = BuildingRules.ConstructionDurationSeconds(20f, 20f, 36f);
            float megaComplex = BuildingRules.ConstructionDurationSeconds(60f, 60f, 60f);

            Assert.True(midSchool > smallHome + 10f);
            Assert.True(largeMall >= 28f);
            Assert.True(tallTower >= 45f);
            Assert.Equal(BuildingRules.MaxConstructionDurationSeconds, megaComplex, precision: 3);

            Assert.Equal(2, BuildingRules.ConstructionTruckCount(20f, 20f, 16f));
            Assert.Equal(3, BuildingRules.ConstructionTruckCount(20f, 20f, 36f));
            Assert.True(BuildingRules.RequiresConstructionDeliveryToStart(20f, 20f, 16f));
            Assert.True(BuildingRules.RequiresConstructionDeliveryToStart(20f, 20f, 36f));
        }

        [Fact]
        public void CustomPolygonParksStartImmediatelyAndBuildFasterThanEquallyWideTallBuildings()
        {
            float park = BuildingRules.ConstructionDurationSeconds(24f, 24f, 1.5f, isCustomPolygon: true);
            float mall = BuildingRules.ConstructionDurationSeconds(24f, 24f, 18f, isCustomPolygon: false);

            Assert.InRange(park, 4.0f, 18.0f);
            Assert.True(park < mall);
            Assert.False(BuildingRules.RequiresConstructionDeliveryToStart(24f, 24f, 1.5f, isCustomPolygon: true));
        }
    }
}
