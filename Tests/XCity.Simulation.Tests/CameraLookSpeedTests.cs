using Xunit;

namespace XCity.Tests
{
    public class CameraLookSpeedTests
    {
        [Theory]
        [InlineData(125)]
        [InlineData(175)]
        [InlineData(225)]
        public void NormalCameraHoldsTurnTwiceAsFast(int sensitivity)
        {
            Assert.Equal(2f * sensitivity / 100f, CameraLookSpeed.HoldScale(sensitivity, false, false));
            Assert.Equal(2f * sensitivity / CameraLookSpeed.DefaultSensitivity,
                CameraLookSpeed.StepScale(sensitivity, false, false));
        }

        [Theory]
        [InlineData(125, false)]
        [InlineData(225, false)]
        [InlineData(125, true)]
        [InlineData(225, true)]
        public void SlowMotionKeepsLegacyHoldAndTapSpeeds(int sensitivity, bool driverView)
        {
            Assert.Equal(1f, CameraLookSpeed.HoldScale(sensitivity, true, driverView));
            Assert.Equal(1f, CameraLookSpeed.StepScale(sensitivity, true, driverView));
        }

        [Theory]
        [InlineData(125)]
        [InlineData(225)]
        public void DriverViewKeepsItsSensitivityAndEdgeTap(int sensitivity)
        {
            Assert.Equal(sensitivity / 100f, CameraLookSpeed.HoldScale(sensitivity, false, true));
            Assert.Equal(1f, CameraLookSpeed.StepScale(sensitivity, false, true));
        }
    }
}
