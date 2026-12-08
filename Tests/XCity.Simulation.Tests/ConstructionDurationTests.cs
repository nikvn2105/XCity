using Xunit;

namespace XCity.Tests
{
    public sealed class ConstructionDurationTests
    {
        [Fact]
        public void SmallResidentialLotsStayAtBaselineDuration()
        {
            float smallHome = BuildingRules.ConstructionDurationSeconds(4f, 8f, 4f);
            Assert.Equal(BuildingRules.MinConstructionDurationSeconds, smallHome, precision: 3);
        }

        [Fact]
        public void LargerAndTallerBuildingsTakeProgressivelyLongerUpToCap()
        {
            float smallHome = BuildingRules.ConstructionDurationSeconds(4f, 8f, 4f);
            float midSchool = BuildingRules.ConstructionDurationSeconds(12f, 12f, 12f);
            float largeMall = BuildingRules.ConstructionDurationSeconds(20f, 20f, 16f);
            float tallTower = BuildingRules.ConstructionDurationSeconds(20f, 20f, 36f);
            float megaComplex = BuildingRules.ConstructionDurationSeconds(60f, 60f, 60f);

            Assert.True(midSchool > smallHome + 2f);
            Assert.True(largeMall > midSchool + 2f);
            Assert.True(tallTower > largeMall + 3f);
            Assert.Equal(BuildingRules.MaxConstructionDurationSeconds, megaComplex, precision: 3);
        }

        [Fact]
        public void CustomPolygonParksBuildFasterThanEquallyWideTallBuildings()
        {
            float park = BuildingRules.ConstructionDurationSeconds(24f, 24f, 1.5f, isCustomPolygon: true);
            float mall = BuildingRules.ConstructionDurationSeconds(24f, 24f, 18f, isCustomPolygon: false);

            Assert.InRange(park, 3.0f, 9.0f);
            Assert.True(park < mall);
        }
    }
}
