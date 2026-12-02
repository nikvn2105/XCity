using System.Collections.Generic;
using System.Linq;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    public sealed class StatisticsTests
    {
        [Fact]
        public void TickTimerKeepsPauseAndTrafficBackpressureIndependentOfFrameRate()
        {
            var timer = new SimulationTickTimer();
            Assert.False(timer.Advance(9f, 0f, trafficReady: true));
            Assert.Equal(0f, timer.Remainder);
            Assert.False(timer.Advance(.25f, 3f, trafficReady: true));
            Assert.Equal(.75f, timer.Remainder);
            Assert.False(timer.Advance(9f, 3f, trafficReady: false));
            Assert.Equal(GameClock.TickSeconds, timer.Remainder);
            Assert.True(timer.Advance(.25f, 3f, trafficReady: true));
            Assert.Equal(.75f, timer.Remainder);
        }

        [Fact]
        public void HistoryKeepsThirtyNewestSamplesInChronologicalOrder()
        {
            var history = new DayHistory<CityDaySample>();
            for (int day = 1; day <= 45; day++) history.Add(new CityDaySample { day = day });
            Assert.Equal(30, history.Count);
            Assert.Equal(Enumerable.Range(16, 30).Select(day => (long)day), history.Snapshot().Select(sample => sample.day));
        }

        [Fact]
        public void GameClockUsesTwentyFourMinuteDaysAlignedToStartTime()
        {
            Assert.Equal(1440f, GameClock.CycleSeconds);
            Assert.Equal(960, GameClock.TicksPerDay);
            Assert.Equal(GameClock.StartTime, (float)GameClock.TimeAt(0, 0f), 6);
            Assert.Equal(1, GameClock.DayAt(0));
            Assert.Equal(1, GameClock.DayAt(GameClock.FirstMidnightTick - 1));
            Assert.Equal(2, GameClock.DayAt(GameClock.FirstMidnightTick));
        }

        [Fact]
        public void SamplesFollowTheGameClockAndAverageAllTicksThatWereRecorded()
        {
            const int midnight = GameClock.FirstMidnightTick;
            Assert.Equal(1, GameClock.DayAt(midnight - 1));
            Assert.Equal(2, GameClock.DayAt(midnight));
            Assert.Equal(2, GameClock.DayAt(midnight + GameClock.TicksPerDay - 1));
            Assert.Equal(3, GameClock.DayAt(midnight + GameClock.TicksPerDay));
            var city = CityBeforeMidnight(ticksLeft: 2);
            city.Tick();
            int first = city.LastNetIncome;
            Assert.Equal(0, city.CityHistory.Count);
            city.Tick();
            var sample = Assert.Single(city.CityHistory.Snapshot());
            Assert.Equal(1, sample.day);
            Assert.Equal((first + city.LastNetIncome) / 2, sample.netPerTick);
            Assert.Equal(city.Population, sample.population);
            Assert.Equal(city.Money, sample.money);
            Assert.Equal(city.AverageHappiness, sample.happiness);
            Assert.Equal(city.Jobs, sample.employed + sample.vacant);
            Assert.Equal(city.GarbageProduced, sample.garbageProduced);
            Assert.Equal(city.GarbageCollected, sample.garbageCollected);
        }

        [Fact]
        public void DistrictsPartitionTheOccupiedCellsAndAllocateExactBudgetTotals()
        {
            var city = CityBeforeMidnight(ticksLeft: 1);
            int a = city.CreateDistrict(), b = city.CreateDistrict();
            var cells = city.CreateSnapshot().cellIndices;
            Assert.True(city.TryPaintDistrict(cells.Where((_, index) => index % 2 == 0), a));
            Assert.True(city.TryPaintDistrict(cells.Where((_, index) => index % 2 != 0), b));
            city.Tick();
            var sample = city.CityHistory[0];
            var first = Assert.Single(city.DistrictHistory(a).Snapshot());
            var second = Assert.Single(city.DistrictHistory(b).Snapshot());
            Assert.Equal(sample.population, first.population + second.population);
            Assert.Equal(sample.employed + sample.vacant, first.jobs + second.jobs);
            Assert.Equal(sample.roads, first.roads + second.roads);
            Assert.Equal(sample.jammed, first.jammed + second.jammed);
            Assert.Equal(city.LastBudget.TaxIncome, first.tax + second.tax);
            BudgetReport budget = city.LastBudget;
            Assert.Equal(budget.Education + budget.Health + budget.Police + budget.Fire + budget.Garbage + budget.Other,
                first.serviceSpending + second.serviceSpending);
            Assert.True(budget.Education + budget.Other > 0);
        }

        [Fact]
        public void RoundTripPreservesHistoryAndUnfinishedDayAndOldSaveStartsEmpty()
        {
            var city = CityBeforeMidnight(ticksLeft: 1);
            int id = city.CreateDistrict();
            Assert.True(city.TryPaintDistrict(city.CreateSnapshot().cellIndices, id));
            city.Tick();
            city.Tick();
            var saved = city.CreateSnapshot();
            Assert.Equal(CitySimulation.CurrentSchemaVersion, saved.schemaVersion);
            Assert.Equal(1, saved.dayNetTicks);
            Assert.True(CitySimulation.TryRestore(saved, out var restored));
            var roundTrip = restored.CreateSnapshot();
            Assert.Equal(saved.cityHistory, roundTrip.cityHistory);
            Assert.Equal(saved.districtHistory[0].samples, roundTrip.districtHistory[0].samples);
            Assert.Equal(saved.dayNetSum, roundTrip.dayNetSum);
            Assert.Equal(saved.dayNetTicks, roundTrip.dayNetTicks);
            Assert.True(restored.DeleteDistrict(id));
            Assert.Equal(id, restored.CreateDistrict());
            Assert.Null(restored.DistrictHistory(id));

            saved.schemaVersion = 26;
            Assert.True(CitySimulation.TryRestore(saved, out var old));
            Assert.Equal(0, old.CityHistory.Count);
            Assert.Equal(id, old.GetDistrict(id).id);
            Assert.Null(old.DistrictHistory(id));
            Assert.Equal(0, old.CreateSnapshot().dayNetTicks);
        }

        [Fact]
        public void TakingAMidnightSampleLeavesSimulationResultsIdentical()
        {
            var boundary = CityBeforeMidnight(ticksLeft: 1);
            var snapshot = boundary.CreateSnapshot();
            snapshot.tick--;
            Assert.True(CitySimulation.TryRestore(snapshot, out var regular));
            boundary.Tick();
            regular.Tick();
            Assert.Equal(1, boundary.CityHistory.Count);
            Assert.Equal(0, regular.CityHistory.Count);
            Assert.Equal(regular.Money, boundary.Money);
            Assert.Equal(regular.Population, boundary.Population);
            Assert.Equal(regular.AverageHappiness, boundary.AverageHappiness);
            Assert.Equal(regular.LastBudget, boundary.LastBudget);
            var after = boundary.CreateSnapshot();
            var other = regular.CreateSnapshot();
            Assert.Equal(other.cells, after.cells);
            Assert.Equal(other.randomState, after.randomState);
        }

        private static CitySimulation CityBeforeMidnight(int ticksLeft)
        {
            var (x, z) = FindLand(196, 5, 8);
            var cells = new Dictionary<(int, int), CityCell>();
            for (int i = 0; i < 8; i++) cells[(x + 2, z + i)] = Road;
            cells[(x + 1, z + 1)] = Apartment(2);
            cells[(x + 3, z + 2)] = Factory();
            cells[(x + 3, z + 3)] = Plant;
            cells[(x + 1, z + 4)] = new CityCell { Type = CellType.School,
                Model = BuildingModel.Preschool, Level = 1, Height = BuildingCatalog.Get(BuildingModel.Preschool).Height };
            cells[(x + 1, z + 6)] = new CityCell { Type = CellType.Commercial,
                Model = BuildingModel.Market, Level = 1, Height = 4f };
            var snapshot = City(cells).CreateSnapshot();
            snapshot.tick = GameClock.FirstMidnightTick - ticksLeft;
            Assert.True(CitySimulation.TryRestore(snapshot, out var city));
            return city;
        }
    }
}
