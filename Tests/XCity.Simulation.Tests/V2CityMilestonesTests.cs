using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2CityMilestonesTests
    {
        private static (RoadNetworkV2 Roads, ContinuousHeightmap Terrain, BuildingManagerV2 Buildings, CityEconomyV2 Economy, EntityId Edge) CreateEmptyCity(int budget = 50_000)
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var n0 = roads.AddNode(new Vec3(32, 0, 64));
            var n1 = roads.AddNode(new Vec3(224, 0, 64));
            var edge = roads.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(32, 0, 64), new Vec3(224, 0, 64)), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, terrain);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, budget, zones, districts);
            var economy = new CityEconomyV2(buildings, districts, seed: 42);
            return (roads, terrain, buildings, economy, edge);
        }

        private static EntityId AddResidential(BuildingManagerV2 buildings, EntityId edge, int index, ushort residents)
        {
            var center = new Vec2(48 + (index % 16) * 10, 74 + (index / 16) * 10);
            var id = new EntityId(index + 1, 1);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = id,
                Type = CellType.Residential,
                Model = BuildingModel.Apartment,
                Level = 3,
                ResidentCount = residents,
                Width = 6,
                Depth = 6,
                Height = 12,
                Position = new Vec3(center.X, 0, center.Z),
                Footprint = Obb2D.FromAngle(center, 3, 3, 0),
                Access = new RoadAccessPoint
                {
                    EdgeId = edge,
                    Distance = 16,
                    Side = 1,
                    RoadPoint = new Vec3(center.X, 0, 68),
                    OutwardNormal = new Vec3(0, 0, 1)
                }
            });
            return id;
        }

        [Fact]
        public void AllSevenTiersHaveStrictlyIncreasingPopulationAndNonDecreasingRewards()
        {
            Assert.Equal(7, CityMilestoneV2.TierCount);
            Assert.Equal(7, CityMilestoneV2.Count);

            int prevPop = -1;
            int prevReward = -1;
            for (int i = 0; i < CityMilestoneV2.Count; i++)
            {
                var tier = CityMilestoneV2.GetTier(i);
                Assert.Equal(i, tier.Tier);
                Assert.True(tier.Population > prevPop, $"Tier {i} population {tier.Population} must exceed {prevPop}.");
                Assert.True(tier.Reward >= prevReward, $"Tier {i} reward {tier.Reward} must be >= {prevReward}.");
                Assert.False(string.IsNullOrWhiteSpace(UiText.CityMilestoneName(i)));
                Assert.False(string.IsNullOrWhiteSpace(UiText.CityMilestoneShortName(i)));
                Assert.False(string.IsNullOrWhiteSpace(UiText.CityMilestoneNameEn(i)));
                Assert.False(string.IsNullOrWhiteSpace(UiText.CityMilestonePerk(i)));
                prevPop = tier.Population;
                prevReward = tier.Reward;
            }

            // Tier 0 starts at 0 population with $0 reward so starting-cash tests remain untouched.
            Assert.Equal(0, CityMilestoneV2.GetTier(0).Population);
            Assert.Equal(0, CityMilestoneV2.GetTier(0).Reward);
            // Alignment with key existing unlock thresholds (500, 1500 Cemetery, 4000 Crematorium, 8000 Provincial).
            Assert.Equal(500, CityMilestoneV2.GetTier(1).Population);
            Assert.Equal(1_500, CityMilestoneV2.GetTier(2).Population);
            Assert.Equal(4_000, CityMilestoneV2.GetTier(3).Population);
            Assert.Equal(8_000, CityMilestoneV2.GetTier(4).Population);
            Assert.Equal(15_000, CityMilestoneV2.GetTier(5).Population);
            Assert.Equal(25_000, CityMilestoneV2.GetTier(6).Population);

            Assert.True(CityMilestoneV2.TryGetNextTier(0, out var next1));
            Assert.Equal(1, next1.Tier);
            Assert.False(CityMilestoneV2.TryGetNextTier(CityMilestoneV2.MaxTier, out _));
            Assert.Equal(0.5f, CityMilestoneV2.ProgressToNext(0, 250), 3);
            Assert.Equal(1f, CityMilestoneV2.ProgressToNext(CityMilestoneV2.MaxTier, 30_000), 3);

            string summary = UiText.MilestoneProgressSummary(1, 620);
            Assert.Contains("Thị trấn", summary);
            Assert.Contains("620", summary);
            Assert.Contains("1,500", summary.Replace('.', ','));
            string toast = UiText.MilestoneReachedToast(1, 15_000);
            Assert.Contains("Thị trấn", toast);
            Assert.Contains("Township", toast);
        }

        [Fact]
        public void ReachingThresholdAwardsGrantOnceAndNeverDoubleAwardsAfterPopulationDip()
        {
            var (_, _, buildings, economy, edge) = CreateEmptyCity(budget: 50_000);
            Assert.Equal(0, economy.HighestMilestoneReached);
            Assert.Equal(-1, economy.PendingMilestoneReached);

            // Below Tier 1 (400 < 500): no grant.
            var home = AddResidential(buildings, edge, 0, 400);
            economy.Tick();
            Assert.Equal(0, economy.HighestMilestoneReached);
            Assert.False(economy.TryConsumePendingMilestone(out _, out _));

            // Cross Tier 1 (550 >= 500): award +$15,000 once.
            int cashBefore = economy.Money;
            buildings.GetSimulationRef(home).ResidentCount = 550;
            economy.Tick();
            int expectedNet = economy.Budget.OperatingNet;
            Assert.Equal(1, economy.HighestMilestoneReached);
            Assert.Equal(cashBefore + expectedNet + 15_000, economy.Money);
            Assert.Equal(economy.Money, economy.StartingCash + economy.CumulativeOperatingResult - economy.CumulativeCapex);
            Assert.True(economy.TryConsumePendingMilestone(out var reached, out int reward));
            Assert.Equal(1, reached.Tier);
            Assert.Equal(15_000, reward);
            Assert.False(economy.TryConsumePendingMilestone(out _, out _));

            // Population dips below 500, then recovers above 500: must NOT double-award.
            buildings.GetSimulationRef(home).ResidentCount = 300;
            economy.Tick();
            Assert.Equal(1, economy.HighestMilestoneReached);
            Assert.False(economy.TryConsumePendingMilestone(out _, out _));

            int cashBeforeRecover = economy.Money;
            buildings.GetSimulationRef(home).ResidentCount = 600;
            economy.Tick();
            Assert.Equal(1, economy.HighestMilestoneReached);
            Assert.Equal(cashBeforeRecover + economy.Budget.OperatingNet, economy.Money);
            Assert.False(economy.TryConsumePendingMilestone(out _, out _));
        }

        [Fact]
        public void JumpingAcrossMultipleTiersInOneTickAwardsAllIntermediateGrantsCleanly()
        {
            var (_, _, buildings, economy, edge) = CreateEmptyCity(budget: 50_000);
            Assert.Equal(0, economy.HighestMilestoneReached);

            // Jump straight from 0 to 4,200 population (crosses Tier 1: 500, Tier 2: 1,500, Tier 3: 4,000).
            AddResidential(buildings, edge, 0, 4_200);
            int cashBefore = economy.Money;
            economy.Tick();

            int expectedGrant = 15_000 + 35_000 + 75_000;
            Assert.Equal(3, economy.HighestMilestoneReached);
            Assert.Equal(cashBefore + economy.Budget.OperatingNet + expectedGrant, economy.Money);
            Assert.Equal(economy.Money, economy.StartingCash + economy.CumulativeOperatingResult - economy.CumulativeCapex);
            Assert.True(economy.TryConsumePendingMilestone(out var reached, out int totalReward));
            Assert.Equal(3, reached.Tier);
            Assert.Equal(expectedGrant, totalReward);
            Assert.False(economy.TryConsumePendingMilestone(out _, out _));
        }

        [Fact]
        public void SnapshotRoundTripPreservesHighestMilestoneAndLegacySavesInitializeSilently()
        {
            var (_, _, buildings, economy, edge) = CreateEmptyCity(budget: 50_000);
            var home = AddResidential(buildings, edge, 0, 1_600);
            economy.Tick();
            Assert.Equal(2, economy.HighestMilestoneReached);
            Assert.True(economy.TryConsumePendingMilestone(out _, out _));

            // Dip population below Tier 2 before saving to verify persisted tier is kept.
            buildings.GetSimulationRef(home).ResidentCount = 900;
            economy.Tick();
            Assert.Equal(2, economy.HighestMilestoneReached);

            var snapshot = CitySnapshotV2.Capture(economy, MapSpec.Classic);
            Assert.Equal(2, snapshot.HighestMilestoneReached);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Equal(2, restored.Economy.HighestMilestoneReached);
            Assert.Equal(-1, restored.Economy.PendingMilestoneReached);

            // Recovering above 1,500 after reload must NOT re-grant Tier 2.
            int cashBefore = restored.Economy.Money;
            var ids = new List<EntityId>();
            restored.Buildings.CopyIds(ids);
            restored.Buildings.GetSimulationRef(ids[0]).ResidentCount = 1_700;
            restored.Economy.Tick();
            Assert.Equal(2, restored.Economy.HighestMilestoneReached);
            Assert.Equal(cashBefore + restored.Economy.Budget.OperatingNet, restored.Economy.Money);
            Assert.False(restored.Economy.TryConsumePendingMilestone(out _, out _));

            // Legacy save compatibility: HighestMilestoneReached == 0 with 4,500 population initializes silently to Tier 3 without granting cash.
            snapshot.HighestMilestoneReached = 0;
            snapshot.Statistics.Population = 4_500;
            snapshot.PeakPopulation = 4_500;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var legacy));
            Assert.Equal(3, legacy.Economy.HighestMilestoneReached);
            Assert.Equal(-1, legacy.Economy.PendingMilestoneReached);
            Assert.Equal(snapshot.Money, legacy.Economy.Money);
        }
    }
}
