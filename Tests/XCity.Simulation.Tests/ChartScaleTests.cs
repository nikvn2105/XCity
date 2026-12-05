using XCity;
using Xunit;

public class ChartScaleTests
{
    private static DayHistory<CityDaySample> History(params int[] populations)
    {
        var history = new DayHistory<CityDaySample>();
        for (int i = 0; i < populations.Length; i++)
            history.Add(new CityDaySample { day = i + 1, population = populations[i], happiness = 40 });
        return history;
    }

    [Fact]
    public void CountsFitTheRecordedValues() => Assert.Equal((100f, 250f), ChartScale.Range(History(100, 250, 180), 0));

    [Fact]
    public void SharesKeepAFullAxis() => Assert.Equal((0f, 100f), ChartScale.Range(History(100, 250), 2));

    [Fact]
    public void FlatAndEmptySeriesStillHaveHeight()
    {
        Assert.Equal((1000f, 1030f), ChartScale.Range(History(1000, 1000), 0));
        Assert.Equal((0f, 1f), ChartScale.Range(History(0), 0));
        Assert.Equal((0f, 1f), ChartScale.Range(History(), 0));
    }

    [Fact]
    public void AgeSharesSkipSamplesWithoutThem()
    {
        var history = History(10, 20);
        history.Add(new CityDaySample { day = 3, childrenPercent = 30, demographicsRecorded = true });
        Assert.False(ChartScale.Recorded(history[0], 6));
        Assert.True(ChartScale.Recorded(history[2], 6));
        Assert.True(ChartScale.Recorded(history[0], 0));
    }

    [Fact]
    public void GarbageShareHandlesNoGarbage()
    {
        Assert.Equal(0f, ChartScale.Value(new CityDaySample(), 4));
        Assert.Equal(75f, ChartScale.Value(new CityDaySample { garbageCollected = 3, garbageProduced = 4 }, 4));
    }

    [Theory]
    [InlineData(0, 1, .5f)]
    [InlineData(0, 3, 0f)]
    [InlineData(2, 3, 1f)]
    [InlineData(1, 5, .25f)]
    public void SamplesSpreadAcross(int index, int count, float x) => Assert.Equal(x, ChartScale.X(index, count));

    [Fact]
    public void HeightIsClampedAndSafeWhenFlat()
    {
        Assert.Equal(.5f, ChartScale.Y(150f, 100f, 200f));
        Assert.Equal(1f, ChartScale.Y(250f, 100f, 200f));
        Assert.Equal(0f, ChartScale.Y(5f, 5f, 5f));
    }

    [Theory]
    [InlineData(.49f, 3, 1)]
    [InlineData(-1f, 3, 0)]
    [InlineData(2f, 3, 2)]
    [InlineData(.5f, 1, 0)]
    [InlineData(.5f, 0, -1)]
    public void TapsPickTheNearestSample(float x, int count, int expected) => Assert.Equal(expected, ChartScale.Nearest(x, count));

    [Theory]
    [InlineData(0, new[] { -1, -1, -1 })]
    [InlineData(1, new[] { -1, 0, -1 })]
    [InlineData(2, new[] { 0, -1, 1 })]
    [InlineData(5, new[] { 0, 2, 4 })]
    [InlineData(30, new[] { 0, 14, 29 })]
    public void DayLabelsNameFirstMiddleAndLast(int count, int[] samples)
    {
        for (int label = 0; label < 3; label++) Assert.Equal(samples[label], ChartScale.DayLabelSample(label, count));
    }
}
