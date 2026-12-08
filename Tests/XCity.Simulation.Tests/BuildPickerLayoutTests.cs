using Xunit;

namespace XCity.Tests
{
    public sealed class BuildPickerLayoutTests
    {
        [Theory]
        [InlineData(300, 1000, 500, 300)]
        [InlineData(600, 1000, 500, 500)]
        [InlineData(300, 490, 500, 0)]
        [InlineData(-12, 1000, 500, 0)]
        public void RestoringScrollClampsTheRememberedPosition(float saved, float cards, float viewport, float expected)
        {
            Assert.Equal(expected, BuildPickerLayout.ClampOffset(saved, cards, viewport));
        }

        [Theory]
        [InlineData(1120, 840, 780, 230, 308, 44, 324, 768, 278, 320, 324)]
        [InlineData(844, 390, 521, 224, 308, 44, 324, 509, 8, 320, 212)]
        [InlineData(262, 300, 120, 175, 140, 44, 280, 8, 8, 246, 163)]
        public void BridgeMenuFitsBesideItsTriggerAndLeavesAVisibleScrollableArea(
            float width, float height, float anchorX, float anchorY, float anchorWidth, float anchorHeight,
            float desiredHeight, float left, float top, float menuWidth, float menuHeight)
        {
            var box = BuildPickerLayout.AnchoredMenuBounds(width, height, anchorX, anchorY,
                anchorWidth, anchorHeight, desiredHeight);
            Assert.Equal((left, top, menuWidth, menuHeight), box);
            Assert.True(box.Height >= 44);
            Assert.True(box.Top + box.Height < anchorY || box.Top > anchorY + anchorHeight);
        }

        [Theory]
        [InlineData(390, 340, 250)]
        [InlineData(540, 340, 340)]
        [InlineData(840, 340, 340)]
        [InlineData(390, 0, 250)]
        public void ReviewPanelHeightStaysWithinTheTopBarAndDock(float viewport, float preferred, float expected)
        {
            Assert.Equal(expected, BuildPickerLayout.HudPanelHeight(viewport, preferred));
        }

        [Theory]
        [InlineData(900, 200, 5, 576)]
        [InlineData(900, 800, 5, 800)]
        [InlineData(500, 200, 5, 500)]
        public void PickerFitsTheTabsAndRespectsTheSafeWidth(float available, float cards, int tabs, float expected)
        {
            Assert.Equal(expected, BuildPickerLayout.PanelWidth(available, cards, tabs));
        }
    }
}
