using Xunit;
using XCity;
using XCity.V2;

public class StatisticsOverviewTests
{
    [Fact]
    public void UnemploymentUsesEconomyTarget()
    {
        Assert.Equal(StatisticsStatus.Unknown, StatisticsOverview.PopulationStatus(0, 0));
        Assert.Equal(StatisticsStatus.Good, StatisticsOverview.PopulationStatus(100, 15));
        Assert.Equal(StatisticsStatus.Warning, StatisticsOverview.PopulationStatus(100, 16));
        Assert.Equal(StatisticsStatus.Warning, StatisticsOverview.PopulationStatus(100, 25));
        Assert.Equal(StatisticsStatus.Danger, StatisticsOverview.PopulationStatus(100, 26));
    }

    [Fact]
    public void HappinessUsesEconomyAndHousingTargets()
    {
        Assert.Equal(StatisticsStatus.Unknown, StatisticsOverview.HappinessStatus(0, 0));
        Assert.Equal(StatisticsStatus.Danger, StatisticsOverview.HappinessStatus(100, 39));
        Assert.Equal(StatisticsStatus.Warning, StatisticsOverview.HappinessStatus(100, 49));
        Assert.Equal(StatisticsStatus.Good, StatisticsOverview.HappinessStatus(100, 50));
    }

    [Fact]
    public void FinanceConsidersDebtAndRemainingRunway()
    {
        Assert.Equal(StatisticsStatus.Danger, StatisticsOverview.FinanceStatus(-1, 50, false));
        Assert.Equal(StatisticsStatus.Danger, StatisticsOverview.FinanceStatus(GameClock.TicksPerDay * 50, -50, false));
        Assert.Equal(StatisticsStatus.Warning, StatisticsOverview.FinanceStatus(GameClock.TicksPerDay * 50 + 1, -50, false));
        Assert.Equal(StatisticsStatus.Good, StatisticsOverview.FinanceStatus(0, 0, false));
        Assert.Equal(StatisticsStatus.Unknown, StatisticsOverview.FinanceStatus(-100, -50, true));
    }

    [Fact]
    public void ServiceReasonUsesWeakestEligibleService()
    {
        Assert.Equal((StatisticsService.Water, 74), StatisticsOverview.WeakestService(-1, 99, 74, 75));
        Assert.Equal((StatisticsService.Health, 0), StatisticsOverview.WeakestService(-1, -1, -1, 0));
        Assert.Equal(StatisticsStatus.Unknown, StatisticsOverview.ServiceStatus(-1));
        Assert.Equal(StatisticsStatus.Danger, StatisticsOverview.ServiceStatus(74));
        Assert.Equal(StatisticsStatus.Warning, StatisticsOverview.ServiceStatus(75));
        Assert.Equal(StatisticsStatus.Good, StatisticsOverview.ServiceStatus(90));
        Assert.Equal(100, StatisticsOverview.PercentServed(12, 10));
        Assert.Equal(99, StatisticsOverview.PercentServed(long.MaxValue - 1, long.MaxValue));
        Assert.Equal(-1, StatisticsOverview.PercentServed(0, 0));
    }

    [Fact]
    public void TrafficAndMilestoneUseTheirProgressThresholds()
    {
        Assert.Equal(StatisticsStatus.Danger, StatisticsOverview.TrafficStatus(44));
        Assert.Equal(StatisticsStatus.Warning, StatisticsOverview.TrafficStatus(45));
        Assert.Equal(StatisticsStatus.Good, StatisticsOverview.TrafficStatus(70));
        Assert.Equal(StatisticsStatus.Danger, StatisticsOverview.MilestoneStatus(1, 999));
        Assert.Equal(StatisticsStatus.Warning, StatisticsOverview.MilestoneStatus(1, 1000));
        Assert.Equal(StatisticsStatus.Good, StatisticsOverview.MilestoneStatus(1, 1401));
        Assert.Equal(StatisticsStatus.Good, StatisticsOverview.MilestoneStatus(CityMilestoneV2.MaxTier, 0));
    }

    [Fact]
    public void TrafficAndHappinessReasonsPreferHighestImpact()
    {
        Assert.False(StatisticsOverview.IsWorseTraffic(0, 1, 0, 0));
        Assert.True(StatisticsOverview.IsWorseTraffic(2, 3, 3, 5));
        Assert.False(StatisticsOverview.IsWorseTraffic(2, 4, 3, 6));
        Assert.True(StatisticsOverview.IsWorseTraffic(3, 6, 2, 4));
        Assert.Equal(-1, StatisticsOverview.DominantPenalty(new[] { 0, 0 }));
        Assert.Equal(1, StatisticsOverview.DominantPenalty(new[] { 1, 50, 20, 50 }));
    }

    [Fact]
    public void WeekDirectionUsesCalendarDaysInWrappedHistory()
    {
        var history = new DailyHistoryV2();
        for (int i = 0; i < 35; i++)
            history.Record(new DailyHistorySampleV2 { Day = i, Funds = -i });
        Assert.Equal(-1, StatisticsOverview.WeekDirection(history, DailyHistoryV2.MetricFunds));
        Assert.Equal(0, StatisticsOverview.WeekDirection(history, DailyHistoryV2.MetricPopulation));
        history.Record(new DailyHistorySampleV2 { Day = 100, Funds = 555 });
        Assert.Null(StatisticsOverview.WeekDirection(history, DailyHistoryV2.MetricFunds));
    }

    [Fact]
    public void SessionTrendsHandleMissingAndSparseSamples()
    {
        var history = new DayHistory<CityDaySample>();
        history.Add(new CityDaySample { day = 2, population = 5, happiness = 70 });
        history.Add(new CityDaySample { day = 7, population = 9, happiness = 88, serviceCoverage = 99 });
        history.Add(new CityDaySample { day = 9, population = 7, happiness = 75, serviceCoverage = 10 });
        Assert.Equal(1, StatisticsOverview.WeekDirection(history, services: false));
        Assert.Null(StatisticsOverview.WeekDirection(history, services: true));
    }
}
