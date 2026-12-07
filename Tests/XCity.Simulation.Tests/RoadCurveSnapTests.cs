using Xunit;

namespace XCity.Tests
{
    public sealed class RoadCurveSnapTests
    {
        private const float MaxBend = 0.35f;

        [Theory]
        [InlineData(0f)]
        [InlineData(0.01f)]
        [InlineData(-0.01f)]
        [InlineData(0.021f)]
        [InlineData(-0.021f)]
        public void ApplyCenterSnap_WithinMagneticZone_LocksToZero(float rawValue)
        {
            float snapped = RoadCurveSnapHelper.ApplyCenterSnap(rawValue, MaxBend, out bool isCentered);

            Assert.True(isCentered);
            Assert.Equal(0f, snapped);
        }

        [Theory]
        [InlineData(0.025f, 0.025f)]
        [InlineData(-0.025f, -0.025f)]
        [InlineData(0.175f, 0.175f)]
        [InlineData(-0.35f, -0.35f)]
        [InlineData(0.50f, 0.35f)]
        [InlineData(-0.50f, -0.35f)]
        public void ApplyCenterSnap_OutsideMagneticZone_PreservesAndClampsValue(float rawValue, float expected)
        {
            float snapped = RoadCurveSnapHelper.ApplyCenterSnap(rawValue, MaxBend, out bool isCentered);

            Assert.False(isCentered);
            Assert.Equal(expected, snapped, 5);
        }

        [Fact]
        public void ShouldTriggerCenterHaptic_OnlyFiresOnEnteringCenter()
        {
            Assert.True(RoadCurveSnapHelper.ShouldTriggerCenterHaptic(wasCentered: false, isCentered: true));
            Assert.False(RoadCurveSnapHelper.ShouldTriggerCenterHaptic(wasCentered: true, isCentered: true));
            Assert.False(RoadCurveSnapHelper.ShouldTriggerCenterHaptic(wasCentered: true, isCentered: false));
            Assert.False(RoadCurveSnapHelper.ShouldTriggerCenterHaptic(wasCentered: false, isCentered: false));
        }

        [Theory]
        [InlineData(0f, 0)]
        [InlineData(0.175f, 50)]
        [InlineData(-0.175f, -50)]
        [InlineData(0.35f, 100)]
        [InlineData(-0.35f, -100)]
        [InlineData(0.50f, 100)]
        [InlineData(-0.50f, -100)]
        [InlineData(-0.1225f, -35)]
        public void ToPercent_NormalizesBendToSignedPercentage(float bend, int expectedPercent)
        {
            Assert.Equal(expectedPercent, RoadCurveSnapHelper.ToPercent(bend, MaxBend));
        }

        [Theory]
        [InlineData(-100, "-100%")]
        [InlineData(-35, "-35%")]
        [InlineData(-1, "-1%")]
        [InlineData(0, "0%")]
        [InlineData(1, "+1%")]
        [InlineData(50, "+50%")]
        [InlineData(100, "+100%")]
        [InlineData(-150, "-100%")]
        [InlineData(150, "+100%")]
        public void UiText_RoadCurvePercent_FormatsAndClampsCleanly(int percent, string expected)
        {
            Assert.Equal(expected, UiText.RoadCurvePercent(percent));
        }

        [Fact]
        public void UiText_RoadCurvePercent_UsesZeroAllocPreCachedStrings()
        {
            for (int p = -100; p <= 100; p++)
            {
                string first = UiText.RoadCurvePercent(p);
                string second = UiText.RoadCurvePercent(p);
                Assert.Same(first, second);
            }
        }

        [Fact]
        public void IsDoubleTap_RespectsTimeWindowAndDistance()
        {
            Assert.True(RoadCurveSnapHelper.IsDoubleTap(10.0f, 10.25f, 10f, -8f));
            Assert.False(RoadCurveSnapHelper.IsDoubleTap(-1f, 0.1f, 0f, 0f));
            Assert.False(RoadCurveSnapHelper.IsDoubleTap(10.0f, 10.40f, 0f, 0f));
            Assert.False(RoadCurveSnapHelper.IsDoubleTap(10.0f, 10.15f, 30f, 0f));
        }
    }
}
