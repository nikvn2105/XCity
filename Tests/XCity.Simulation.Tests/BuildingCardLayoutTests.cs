using Xunit;

namespace XCity.Tests
{
    public class BuildingCardLayoutTests
    {
        [Fact]
        public void ArtworkAndTextRowsFitWithoutOverlapping()
        {
            var layout = new BuildingCardLayout(176f, 44f, 8f);
            Assert.Equal(176f, layout.Width);
            Assert.Equal(layout.Inset + layout.ArtHeight + layout.Inset, layout.TitleTop);
            Assert.True(layout.SizeTop > layout.TitleTop);
            Assert.True(layout.PriceTop > layout.SizeTop);
            Assert.True(layout.LockTop > layout.PriceTop);
            Assert.Equal(36f, layout.Height - layout.Inset - layout.LockTop, 3);
        }

        [Fact]
        public void NarrowCardsKeepTheMinimumTouchWidth()
        {
            var layout = new BuildingCardLayout(24f, 44f, 8f);
            Assert.Equal(44f, layout.Width);
            Assert.True(layout.ArtHeight > 0f);
            Assert.True(layout.Height >= 44f);
        }
    }
}
