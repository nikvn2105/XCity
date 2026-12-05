using Xunit;

namespace XCity.Tests
{
    public class UiScaleTests
    {
        [Fact]
        public void IPhone12IsOnePointPerUnit() =>
            Assert.Equal(3f, UiScale.PixelsPerUnit(2532, 1170, 2532, 460f, true), 3);

        [Fact]
        public void LowRenderScaleKeepsTheSameLayout() =>
            Assert.InRange(1519 / UiScale.PixelsPerUnit(1519, 702, 2532, 460f, true), 843f, 845f);

        [Fact]
        public void IPadUnitIsAsLargeAsOnIPhone() =>
            Assert.Equal(3f / 460f, UiScale.PixelsPerUnit(2360, 1640, 2360, 264f, true) / 264f, 5);

        [Fact]
        public void SmallPhoneKeepsTheLayoutWidth() =>
            Assert.Equal(1334f / 800f, UiScale.PixelsPerUnit(1334, 750, 1334, 326f, true), 4);

        [Fact]
        public void CaptureAndDesktopFitTheDesignSize()
        {
            Assert.Equal(923f / 390f, UiScale.PixelsPerUnit(2000, 923, 2000, 96f, false), 4);
            Assert.Equal(1120f / 844f, UiScale.PixelsPerUnit(1120, 840, 1120, 0f, false), 4);
        }

        [Fact]
        public void UnknownDpiFallsBackToTheDesignSize()
        {
            Assert.Equal(1080f / 390f, UiScale.PixelsPerUnit(2400, 1080, 2400, 0f, true), 4);
            Assert.Equal(1080f / 390f, UiScale.PixelsPerUnit(2400, 1080, 2400, 2000f, true), 4);
        }

        [Fact]
        public void EmptyScreenStillHasAScale() => Assert.Equal(1f, UiScale.PixelsPerUnit(0, 0, 0, 460f, true));

        [Fact]
        public void NotchInsetsBecomePoints() =>
            Assert.Equal((47f, 0f, 47f, 21f), UiScale.SafeInsets(141, 63, 2250, 1107, 2532, 1170, 3f));

        [Fact]
        public void MirroredCutoutSwapsInsets()
        {
            Assert.Equal((50f, 0f, 0f, 0f), UiScale.SafeInsets(100, 0, 2300, 1080, 2400, 1080, 2f));
            Assert.Equal((0f, 0f, 50f, 0f), UiScale.SafeInsets(0, 0, 2300, 1080, 2400, 1080, 2f));
        }
    }
}
