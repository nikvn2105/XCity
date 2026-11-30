using Xunit;

namespace XCity.Simulation.Tests
{
    public sealed class FarmHarvestProgressTests
    {
        [Fact]
        public void StageFromProgress_CoversAllFiveStagesInOrder()
        {
            Assert.Equal(CropGrowthStage.Prepared, FarmHarvestCycle.StageFromProgress(0.05f));
            Assert.Equal(CropGrowthStage.Seedling, FarmHarvestCycle.StageFromProgress(0.30f));
            Assert.Equal(CropGrowthStage.Growing, FarmHarvestCycle.StageFromProgress(0.55f));
            Assert.Equal(CropGrowthStage.Ripe, FarmHarvestCycle.StageFromProgress(0.82f));
            Assert.Equal(CropGrowthStage.Harvested, FarmHarvestCycle.StageFromProgress(0.96f));
        }

        [Fact]
        public void HarvestCycle_CutsRowByRow_LiftsHeaderAtHeadlandTurn_AndUnloads()
        {
            var cycle = new FarmHarvestCycle();
            cycle.Start(isRice: true, rowCount: 3);

            float previousFraction = 0f;
            bool sawHeadlandTurn = false;
            bool sawUnload = false;

            for (int step = 0; step < 300 && cycle.IsActive; step++)
            {
                cycle.Advance(0.05f, fieldValid: true, warehouseValid: true);
                Assert.True(cycle.HarvestedFraction >= previousFraction - 0.0001f);
                previousFraction = cycle.HarvestedFraction;

                if (cycle.Phase == HarvestPhase.HeadlandTurn)
                {
                    sawHeadlandTurn = true;
                    Assert.False(cycle.ReelOrConveyorActive);
                    Assert.False(cycle.HeaderLowered);
                }
                else if (cycle.Phase == HarvestPhase.HarvestingRow)
                {
                    Assert.True(cycle.ReelOrConveyorActive);
                    Assert.True(cycle.HeaderLowered);
                }
                else if (cycle.Phase == HarvestPhase.UnloadingToTrailer)
                {
                    sawUnload = true;
                    Assert.True(cycle.IsUnloading);
                    Assert.Equal(1f, cycle.HarvestedFraction, 3);
                }
            }

            Assert.True(sawHeadlandTurn);
            Assert.True(sawUnload);
            Assert.Equal(HarvestPhase.Completed, cycle.Phase);
            Assert.Equal(1f, cycle.HarvestedFraction, 3);
        }

        [Fact]
        public void HarvestCycle_CancelsGracefully_WhenFieldOrWarehouseLost()
        {
            var cycle = new FarmHarvestCycle();
            cycle.Start(isRice: false, rowCount: 4);
            cycle.Advance(1.5f, fieldValid: true, warehouseValid: true);
            Assert.True(cycle.IsActive);

            cycle.Advance(0.1f, fieldValid: false, warehouseValid: true);
            Assert.Equal(HarvestPhase.Cancelled, cycle.Phase);
            Assert.False(cycle.ReelOrConveyorActive);
        }

        [Fact]
        public void WarehouseStockTier_MapsMonotonicallyToFiveTiers()
        {
            Assert.Equal(0, FarmHarvestCycle.WarehouseStockTier(0, 96));
            Assert.Equal(1, FarmHarvestCycle.WarehouseStockTier(10, 96));
            Assert.Equal(2, FarmHarvestCycle.WarehouseStockTier(40, 96));
            Assert.Equal(3, FarmHarvestCycle.WarehouseStockTier(70, 96));
            Assert.Equal(4, FarmHarvestCycle.WarehouseStockTier(90, 96));
        }
    }
}
