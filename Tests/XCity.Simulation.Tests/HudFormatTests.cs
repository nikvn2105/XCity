using System.Globalization;
using System.Threading;
using XCity;
using Xunit;

public class HudFormatTests
{
    public HudFormatTests() => Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;

    [Fact]
    public void MoneyAndNetUseThousandsAndSign()
    {
        Assert.Equal("$12,500", HudFormat.Money(12500));
        Assert.Equal("+340/lượt", HudFormat.Net(340, "/lượt"));
        Assert.Equal("-1,200/lượt", HudFormat.Net(-1200, "/lượt"));
        Assert.Equal("0/lượt", HudFormat.Net(0, "/lượt"));
    }

    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(9 * 60 + 59, "09:50")]
    [InlineData(23 * 60 + 5, "23:00")]
    public void ClockStepsByTenMinutes(int minutes, string expected) => Assert.Equal(expected, HudFormat.Clock(minutes));

    [Fact]
    public void DayCountsFromOne() => Assert.Equal("Ngày 1", HudFormat.Day("Ngày ", 0));

    [Theory]
    [InlineData(-100, 0f)]
    [InlineData(0, .5f)]
    [InlineData(100, 1f)]
    [InlineData(250, 1f)]
    public void DemandFillMapsToBar(int demand, float fill) => Assert.Equal(fill, HudFormat.DemandFill(demand), 3);

    [Fact]
    public void OfficeFillStartsAtZero()
    {
        Assert.Equal(0f, HudFormat.OfficeFill(-40));
        Assert.Equal(.25f, HudFormat.OfficeFill(25), 3);
    }

    [Fact]
    public void CanvasUnitsFollowScreenWidth()
    {
        // iPhone 12 landscape: 2532 px wide, 3 px per point; the canvas is 1280 units wide.
        Assert.Equal(1280f * 3f * 74f / 2532f, HudFormat.CanvasUnits(74f, 3f, 2532f, 1280f), 3);
        Assert.Equal(74f, HudFormat.CanvasUnits(74f, 3f, 0f, 1280f));
    }
}
