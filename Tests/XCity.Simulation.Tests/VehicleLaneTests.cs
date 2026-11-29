using Xunit;

namespace XCity.Tests
{
    public class VehicleLaneTests
    {
        private const int W = 0, E = 1, S = 2, N = 3;

        [Theory]
        [InlineData(S, E, N)] // southbound on the north arm, with an east-to-north car in the bend
        [InlineData(E, S, W)] // eastbound on the west arm, with a south-to-west car in the bend
        public void Bend_DoesNotBlockAnApproachingCarFromTheOppositeLane(int approach, int enter, int exit)
        {
            // These headings and progress values satisfy the old broad crossing check.
            Assert.NotEqual(approach ^ 1, enter);
            Assert.False(VehicleLaneRules.BlocksEntry(approach, enter, exit, 0.84f, 0.55f, (1 << W) | (1 << N)));
        }

        [Fact]
        public void BusBayLaneMatchesPedestrianBoundaryAndCentersTheNewBusAtTheStop()
        {
            const float pedestrianOffset = -0.25f;
            float typical = VehicleLaneRules.BusBayPassingOffset;
            Assert.Equal(pedestrianOffset, VehicleLaneRules.BusBayLane(0f, pedestrianOffset, typical, true).Offset);
            Assert.Equal(typical, VehicleLaneRules.BusBayLane(1f, pedestrianOffset, typical, true).Offset);
            var (parked, slope) = VehicleLaneRules.BusBayLane(0.5f, pedestrianOffset, typical, true);
            Assert.Equal(0f, slope);
            Assert.Equal(typical, VehicleLaneRules.BusBayLane(0.5f, pedestrianOffset, typical, false).Offset, 5);
            // The low-floor bus mirrors reach 0.525 m from the center, and the bumper reaches 1.43 m forward.
            Assert.True(parked * 4f + 0.525f < VehicleLaneRules.BusBayCurb * 4f);
            Assert.True(parked * 4f - 0.525f > typical * 4f + 0.45f);
            Assert.True((0.5f - VehicleLaneRules.BusBayFullStart) * 4f >= 1.43f);
        }

        [Fact]
        public void Bend_ReversePathsDoNotCrossInsideTheSameTile()
        {
            Assert.False(VehicleLaneRules.BlocksAcrossCell(N, S, W, 0.35f, 0.35f));
            Assert.False(VehicleLaneRules.BlocksAcrossCell(W, E, N, 0.35f, 0.35f));
        }

        [Fact]
        public void CrossingTrafficStillBlocksAndSameLaneUsesFollowingDistance()
        {
            Assert.True(VehicleLaneRules.BlocksEntry(N, E, E, 0.84f, 0.55f, 15));
            Assert.True(VehicleLaneRules.BlocksEntry(S, E, N, 0.84f, 0.55f, 15));
            Assert.True(VehicleLaneRules.BlocksAcrossCell(N, E, E, 0.35f, 0.55f));
            Assert.False(VehicleLaneRules.BlocksEntry(N, N, E, 0.84f, 0.55f, 15));
        }

        [Theory]
        [InlineData(N, E)]
        [InlineData(W, S)]
        public void Bend_SpawnStartsOnTheCorrectLane(int exit, int expectedHeading)
        {
            Assert.Equal(expectedHeading, VehicleLaneRules.SpawnHeading(exit, (1 << W) | (1 << N), 2));
        }

        [Fact]
        public void BusDwellsInItsInboundLaneBeforeStartingAReversal()
        {
            float stop = VehicleLaneRules.BusStopProgress(N, S);
            Assert.False(VehicleLaneRules.BusCrossing(stop));
            Assert.True(stop < VehicleLaneRules.BusTurnEntry);
            Assert.Equal(N, VehicleLaneRules.BusLaneHeading(N, S, stop));
            Assert.Equal(S, VehicleLaneRules.BusLaneHeading(N, S, VehicleLaneRules.BusTurnExit));
            Assert.Equal(0.5f, VehicleLaneRules.BusStopProgress(N, N));
        }

        [Fact]
        public void TurnaroundLetsCommittedTrafficClearAndYieldsOnlyWhileCrossing()
        {
            Assert.True(VehicleLaneRules.BusWaitsForTraffic(true, false, S, E, 0.5f, 0.35f));
            Assert.False(VehicleLaneRules.BusWaitsForTraffic(true, false, S, N, 0.12f, 0.35f));
            Assert.True(VehicleLaneRules.BusWaitsForTraffic(false, true, S, S, 0.2f, 0.35f));
            Assert.False(VehicleLaneRules.BusWaitsForTraffic(false, true, S, N, 0.8f, 0.35f));
            Assert.True(VehicleLaneRules.YieldsToCrossingBus(true, 0.12f));
            Assert.False(VehicleLaneRules.YieldsToCrossingBus(true, 0.6f));
            Assert.True(VehicleLaneRules.YieldsToCrossingBus(false, 0.8f));
            Assert.False(VehicleLaneRules.YieldsToCrossingBus(false, 0.3f));
        }

        [Theory]
        [InlineData(0.12f)]
        [InlineData(0.5f)]
        public void BusReachesTheCurbAtBoardingAndJoinsItsLaneAtTileBoundaries(float stop)
        {
            Assert.Equal(0f, VehicleLaneRules.StreetBusCurbBlend(0f, stop));
            Assert.InRange(VehicleLaneRules.StreetBusCurbBlend(stop * 0.5f, stop), 0.49f, 0.51f);
            Assert.Equal(1f, VehicleLaneRules.StreetBusCurbBlend(stop, stop));
            Assert.Equal(0f, VehicleLaneRules.StreetBusCurbBlend(1f, stop));
        }

        [Fact]
        public void AvenuePassNeedsRoomInFrontAndBehindAndCompletesBeforeTheBusTile()
        {
            const float start = 0.5f;
            Assert.True(VehicleLaneRules.CanStartAvenuePass(start));
            Assert.False(VehicleLaneRules.CanStartAvenuePass(0.6f));
            Assert.Equal(0f, VehicleLaneRules.AvenuePassProgress(start, start));
            Assert.Equal(1f, VehicleLaneRules.AvenuePassProgress(VehicleLaneRules.AvenuePassEnd, start));
            Assert.False(VehicleLaneRules.IsAvenuePassGapClear(0.2f, 0.7f));
            Assert.False(VehicleLaneRules.IsAvenuePassGapClear(-0.2f, 0.7f));
            Assert.True(VehicleLaneRules.IsAvenuePassGapClear(-0.8f, 0.7f));
        }

        [Fact]
        public void FewerPrivateTripsMeanFewerVisibleCarsWithinTheCameraBudget()
        {
            Assert.Equal(12, VehicleLaneRules.VisibleCarCount(40, 16, 4500, 76));
            Assert.Equal(4, VehicleLaneRules.VisibleCarCount(40, 16, 900, 76));
            Assert.Equal(0, VehicleLaneRules.VisibleCarCount(40, 0, 0, 76));
            Assert.Equal(6, VehicleLaneRules.VisibleCarCount(40, 16, 4500, 6));
            Assert.True(VehicleLaneRules.CarSpawnWeight(80) > VehicleLaneRules.CarSpawnWeight(20));
        }
    }
}
