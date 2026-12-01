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
        [InlineData(900, 200, 5, 576)]
        [InlineData(900, 800, 5, 800)]
        [InlineData(500, 200, 5, 500)]
        public void PickerFitsTheTabsAndRespectsTheSafeWidth(float available, float cards, int tabs, float expected)
        {
            Assert.Equal(expected, BuildPickerLayout.PanelWidth(available, cards, tabs));
        }
    }
}
