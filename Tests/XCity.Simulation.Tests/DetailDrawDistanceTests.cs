using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    public sealed class DetailDrawDistanceTests
    {
        [Theory]
        [InlineData(0.5f, 0.75f)]
        [InlineData(0.75f, 0.75f)]
        [InlineData(1f, 1f)]
        [InlineData(2.2f, 2.2f)]
        [InlineData(3f, 2.2f)]
        public void DetailScaleChangesCullDistancesWithoutChangingAgentCaps(float scale, float expectedScale)
        {
            const float cameraDistance = 200f;
            const int population = 110_000, vehicles = 3000, citizens = 1000;

            for (int graphics = 0; graphics <= 3; graphics++)
            {
                var baseline = AdaptiveAgentBudget.Evaluate(cameraDistance, population, vehicles, citizens, graphics);
                var result = AdaptiveAgentBudget.Evaluate(cameraDistance, population, vehicles, citizens, graphics, scale);

                Assert.Equal(baseline.VehicleCullDistance * expectedScale, result.VehicleCullDistance);
                Assert.Equal(baseline.CitizenCullDistance * expectedScale, result.CitizenCullDistance);
                Assert.Equal(baseline.MaxVisibleVehicles, result.MaxVisibleVehicles);
                Assert.Equal(baseline.MaxVisibleCitizens, result.MaxVisibleCitizens);
                Assert.Equal(baseline.VehicleSampleStride, result.VehicleSampleStride);
                Assert.Equal(baseline.CitizenSampleStride, result.CitizenSampleStride);
            }
        }

        [Fact]
        public void LodThresholdsLeaveRoomForHysteresisAcrossTheWholeRange()
        {
            for (int meters = DetailDrawDistances.Minimum; meters <= DetailDrawDistances.Maximum; meters++)
            {
                var distances = new DetailDrawDistances(meters);
                Assert.Equal(meters, distances.FullEnter);
                Assert.Equal(meters * 1.12f, distances.FullExit);
                Assert.True(distances.FullEnter < distances.FullExit);
                Assert.True(distances.FullExit < distances.OverviewEnter);
                Assert.Equal(distances.OverviewEnter * 1.10f, distances.OverviewExit);
                Assert.True(distances.OverviewEnter < distances.OverviewExit);
            }
        }

        [Theory]
        [InlineData(60f, 80f, 250f)]
        [InlineData(120f, 120f, 264f)]
        [InlineData(380f, 360f, 792f)]
        public void LodThresholdsClampFullDistanceAndKeepOverviewFloor(float input, float full, float overview)
        {
            var distances = new DetailDrawDistances(input);
            Assert.Equal(full, distances.FullEnter);
            Assert.Equal(overview, distances.OverviewEnter, precision: 3);
        }

        [Fact]
        public void ChunksInsideTheDetailRadiusStayFullWithHysteresis()
        {
            var distances = new DetailDrawDistances(200f);
            float Sq(float d) => d * d;
            Assert.True(distances.KeepsFull(Sq(199f), wasFull: false));
            Assert.False(distances.KeepsFull(Sq(210f), wasFull: false));
            Assert.True(distances.KeepsFull(Sq(210f), wasFull: true));
            Assert.False(distances.KeepsFull(Sq(225f), wasFull: true));
        }
    }
}
