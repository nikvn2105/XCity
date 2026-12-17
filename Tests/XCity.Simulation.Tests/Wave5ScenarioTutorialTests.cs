using System;
using System.IO;
using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class Wave5ScenarioTutorialTests
    {
        private static readonly JsonSerializerOptions SnapshotJsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true
        };

        private static (RoadNetworkV2 Roads, ContinuousHeightmap Terrain, BuildingManagerV2 Buildings, CityEconomyV2 Economy, EntityId EdgeId) CreateFlatRoadCity(int budget = 200000)
        {
            var roads = new RoadNetworkV2();
            var terrain = new ContinuousHeightmap(129, 8);
            EntityId edgeId = default;
            roads.Execute(net =>
            {
                var a = net.AddNode(new Vec3(100, 0, 200));
                var b = net.AddNode(new Vec3(360, 0, 200));
                edgeId = net.AddEdge(a, b, CubicBezier3D.Line(new Vec3(100, 0, 200), new Vec3(360, 0, 200)), RoadKind.Avenue);
            });
            var buildings = new BuildingManagerV2(roads, terrain, budget);
            var economy = new CityEconomyV2(buildings);
            return (roads, terrain, buildings, economy, edgeId);
        }

        [Fact]
        public void TutorialExtendedToTenSteps_WithSewageGarbageBudgetDistrictAndTransit()
        {
            Assert.Equal(10, UiText.QuestTitles.Length);
            Assert.Equal(10, UiText.QuestBodies.Length);
            for (int i = 0; i < 10; i++)
            {
                Assert.False(string.IsNullOrWhiteSpace(UiText.QuestTitles[i]));
                Assert.False(string.IsNullOrWhiteSpace(UiText.QuestBodies[i]));
            }

            Assert.Contains("nước thải", UiText.QuestTitles[5], StringComparison.OrdinalIgnoreCase);
            Assert.Contains("rác", UiText.QuestTitles[6], StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Ngân sách", UiText.QuestTitles[7], StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Quận", UiText.QuestTitles[8], StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Giao thông công cộng", UiText.QuestTitles[9], StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void TrafficRescue_WinsWhenTrafficFlowAndPopulationStable_AndLosesOnTimeLimit()
        {
            var city = ScenarioFactoryV2.CreateCity(ScenarioKindV2.TrafficRescue);
            var economy = city.Economy;

            Assert.Equal(ScenarioKindV2.TrafficRescue, economy.Scenario.Kind);
            Assert.Equal(ScenarioStatusV2.Active, economy.Scenario.Status);
            Assert.Equal(ScenarioCatalogV2.TrafficRescueTimeLimitDays, economy.Scenario.TimeLimitDays);
            Assert.Equal(ScenarioCatalogV2.TrafficRescue.StartingMoney, economy.Money);

            // Simulate a winning state on a clean wide-avenue city with stable population.
            var (roads, terrain, buildings, winEco, edgeId) = CreateFlatRoadCity(50000);
            for (int i = 0; i < 4; i++)
            {
                var pos = new Vec2(130 + i * 28, 216);
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = new EntityId(10 + i, 1),
                    Type = CellType.Residential,
                    Model = BuildingModel.Apartment,
                    Level = 2,
                    ResidentCount = 8, // light enough that one avenue stays free-flowing
                    Width = 14,
                    Depth = 14,
                    Height = 14,
                    Position = new Vec3(pos.X, 0, pos.Z),
                    Footprint = Obb2D.FromAngle(pos, 7, 7, 0),
                    Access = new RoadAccessPoint
                    {
                        EdgeId = edgeId,
                        Distance = 30 + i * 28,
                        Side = -1,
                        RoadPoint = new Vec3(pos.X, 0, 206),
                        OutwardNormal = new Vec3(0, 0, 1)
                    }
                });
            }

            winEco.Tick();
            int pop = winEco.Population;
            Assert.True(pop > 0);

            winEco.Scenario.Start(ScenarioKindV2.TrafficRescue, winEco.TickCount, pop, customTimeLimitDays: 10);
            winEco.Tick();

            Assert.True(winEco.EffectiveTrafficFlowPercent >= ScenarioCatalogV2.TrafficRescueTargetFlowPercent);
            Assert.Equal(ScenarioStatusV2.Won, winEco.Scenario.Status);
            Assert.True(winEco.Scenario.TryConsumeOutcome(out var winOutcome));
            Assert.Equal(ScenarioStatusV2.Won, winOutcome);
            Assert.False(winEco.Scenario.TryConsumeOutcome(out _));

            // Lose condition: population drops below required threshold until day limit expires.
            var (_, _, _, loseEco, _) = CreateFlatRoadCity(50000);
            loseEco.Scenario.Start(ScenarioKindV2.TrafficRescue, loseEco.TickCount, baselinePopulation: 1000, customTimeLimitDays: 1);
            for (int i = 0; i < GameClock.TicksPerDay + 5 && loseEco.Scenario.IsActive; i++)
                loseEco.Tick();

            Assert.Equal(ScenarioStatusV2.Lost, loseEco.Scenario.Status);
            Assert.True(loseEco.Scenario.TryConsumeOutcome(out var loseOutcome));
            Assert.Equal(ScenarioStatusV2.Lost, loseOutcome);
        }

        [Fact]
        public void IslandMetropolis_StartsOnIslands_RequiresPopWaterLinkAndPositiveBudget()
        {
            var islandCity = ScenarioFactoryV2.CreateCity(ScenarioKindV2.IslandMetropolis);
            Assert.Equal(MapStyle.Islands, islandCity.Map.Style);
            Assert.Equal(ScenarioKindV2.IslandMetropolis, islandCity.Economy.Scenario.Kind);
            Assert.Equal(ScenarioStatusV2.Active, islandCity.Economy.Scenario.Status);
            Assert.Equal(ScenarioCatalogV2.IslandMetropolis.StartingMoney, islandCity.Economy.Money);

            // Verify win condition requires Population >= 5000, water link (Bridge or Ferry), and Budget.Net > 0.
            var (roads, terrain, buildings, economy, edgeId) = CreateFlatRoadCity(100000);
            var home = new Vec2(140, 132);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(0, 1), Type = CellType.Residential, Model = BuildingModel.Apartment,
                Level = 3, Width = 8, Depth = 8, Height = 12, Position = new Vec3(home.X, 0, home.Z),
                Footprint = Obb2D.FromAngle(home, 4, 4, 0), ResidentCount = 5200
            });
            var snapshot = CitySnapshotV2.Capture(economy, new MapSpec(MapStyle.Islands, 4201, coastalProfiles: true));
            snapshot.Statistics.Budget.ResidentialTax = 1500;
            snapshot.Statistics.Budget.CommercialTax = 800;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));

            restored.Economy.Scenario.Start(ScenarioKindV2.IslandMetropolis, restored.Economy.TickCount, 0, customTimeLimitDays: 10);
            // No bridge and no ferry yet -> cannot win.
            Assert.False(restored.Economy.Scenario.IsWinConditionMet(restored.Economy));
            Assert.False(restored.Economy.Scenario.HasWaterLink);

            // Add a bridge road edge -> water link becomes true and win condition is satisfied.
            restored.Roads.Execute(net =>
            {
                var a = net.AddNode(new Vec3(400, 3, 200));
                var b = net.AddNode(new Vec3(520, 3, 200));
                net.AddEdge(a, b, CubicBezier3D.Line(new Vec3(400, 3, 200), new Vec3(520, 3, 200)), RoadKind.Street, RoadElevationMode.Bridge);
            });

            Assert.True(restored.Economy.Scenario.IsWinConditionMet(restored.Economy));
            Assert.True(restored.Economy.Scenario.HasWaterLink);

            // Lose condition: time limit expires with 0 population.
            var (_, _, _, loseEco, _) = CreateFlatRoadCity(50000);
            loseEco.Scenario.Start(ScenarioKindV2.IslandMetropolis, loseEco.TickCount, 0, customTimeLimitDays: 1);
            for (int i = 0; i < GameClock.TicksPerDay + 5 && loseEco.Scenario.IsActive; i++)
                loseEco.Tick();

            Assert.Equal(ScenarioStatusV2.Lost, loseEco.Scenario.Status);
        }

        [Fact]
        public void DebtRecovery_StartsInHeavyDebt_WinsWhenDebtClearedAndCashTargetMet_LosesOnBankruptcy()
        {
            var debtCity = ScenarioFactoryV2.CreateCity(ScenarioKindV2.DebtRecovery);
            var economy = debtCity.Economy;

            Assert.Equal(ScenarioKindV2.DebtRecovery, economy.Scenario.Kind);
            Assert.Equal(ScenarioStatusV2.Active, economy.Scenario.Status);
            Assert.Equal(ScenarioCatalogV2.DebtRecovery.StartingMoney, economy.Money);
            Assert.True(economy.LoanBalance > 0);
            Assert.False(economy.Scenario.IsWinConditionMet(economy));

            // Inject cash to pay off both bank loans and reach Cash >= 30,000.
            debtCity.Buildings.ApplyOperatingResult(200000);
            Assert.True(economy.TryRepayLoanEarly(LoanTierV2.Development));
            Assert.True(economy.TryRepayLoanEarly(LoanTierV2.Small));
            Assert.Equal(0, economy.LoanBalance);
            Assert.True(economy.Money >= ScenarioCatalogV2.DebtRecoveryTargetCash);

            economy.Tick();
            Assert.Equal(ScenarioStatusV2.Won, economy.Scenario.Status);
            Assert.True(economy.Scenario.TryConsumeOutcome(out var outcome));
            Assert.Equal(ScenarioStatusV2.Won, outcome);

            // Bankruptcy triggers immediate scenario loss.
            var bankruptCity = ScenarioFactoryV2.CreateCity(ScenarioKindV2.DebtRecovery);
            bankruptCity.Buildings.ApplyOperatingResult(-bankruptCity.Economy.Money - 5000);
            for (int i = 0; i < CityBuildRules.BankruptcyTicks + 2 && bankruptCity.Economy.Scenario.IsActive; i++)
                bankruptCity.Economy.Tick();

            Assert.True(bankruptCity.Economy.IsBankrupt);
            Assert.Equal(ScenarioStatusV2.Lost, bankruptCity.Economy.Scenario.Status);
        }

        [Fact]
        public void SnapshotRoundTrip_PreservesScenarioState_AndRemainsBackwardCompatibleWithDemoCity()
        {
            // 1. Active scenario round-trips cleanly through CitySnapshotV2.
            var debtCity = ScenarioFactoryV2.CreateCity(ScenarioKindV2.DebtRecovery);
            debtCity.Economy.Tick();
            var captured = CitySnapshotV2.Capture(debtCity);
            Assert.Equal((int)ScenarioKindV2.DebtRecovery, captured.Scenario.Kind);
            Assert.Equal((int)ScenarioStatusV2.Active, captured.Scenario.Status);

            string json = JsonSerializer.Serialize(captured, SnapshotJsonOptions);
            var decoded = JsonSerializer.Deserialize<CitySnapshotV2>(json, SnapshotJsonOptions);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var restored));
            Assert.Equal(ScenarioKindV2.DebtRecovery, restored.Economy.Scenario.Kind);
            Assert.Equal(ScenarioStatusV2.Active, restored.Economy.Scenario.Status);
            Assert.Equal(captured.Scenario.TimeLimitDays, restored.Economy.Scenario.TimeLimitDays);
            Assert.Equal(captured.Scenario.StartTick, restored.Economy.Scenario.StartTick);

            // 2. Normal city without scenario captures all-zero SavedScenarioState.
            var normalCity = RestoredCityV2.Create(MapSpec.Classic);
            var normalSnap = CitySnapshotV2.Capture(normalCity);
            Assert.Equal(default(SavedScenarioState), normalSnap.Scenario);
            Assert.Equal(ScenarioKindV2.None, normalCity.Economy.Scenario.Kind);

            // 3. Bundled XCityDemoCityV2.json loads cleanly with Scenario = None and untouched default state.
            string demoPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../Assets/Resources/XCityDemoCityV2.json"));
            var demoSnapshot = JsonSerializer.Deserialize<CitySnapshotV2>(File.ReadAllText(demoPath), SnapshotJsonOptions);
            Assert.Equal(default(SavedScenarioState), demoSnapshot.Scenario);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(demoSnapshot, out var demoCity));
            Assert.Equal(ScenarioKindV2.None, demoCity.Economy.Scenario.Kind);
            Assert.Equal(ScenarioStatusV2.Inactive, demoCity.Economy.Scenario.Status);
            Assert.Equal(default(SavedScenarioState), demoCity.Economy.Scenario.Capture());
        }
    }
}
