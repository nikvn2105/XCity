using Xunit;

namespace XCity.Tests
{
    public sealed class RailForkliftTransferTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TruckContainerHasOneHolderUntilPlacement(bool accepted)
        {
            var transfer = new RailForkliftTransfer();
            transfer.StartTruckUnload(4f, 4f);
            transfer.Advance(.5f);
            Assert.Equal(RailContainerHolder.Truck, transfer.Holder);
            transfer.Advance(1f);
            Assert.Equal(RailContainerHolder.Forklift, transfer.Holder);
            transfer.Advance(10f);
            Assert.Equal(RailForkliftStage.Place, transfer.Stage);
            Assert.Equal(RailContainerHolder.Forklift, transfer.Holder);
            transfer.Place(accepted);
            Assert.Equal(accepted ? RailContainerHolder.Yard : RailContainerHolder.Truck, transfer.Holder);
            Assert.False(transfer.Active);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TransferOnlyChangesHolderAtPickupAndPlacement(bool loading)
        {
            var transfer = new RailForkliftTransfer();
            transfer.Start(loading, 4f, 4f);
            transfer.Advance(.5f);
            Assert.Equal(loading ? RailContainerHolder.Yard : RailContainerHolder.Train, transfer.Holder);
            transfer.Advance(.6f);
            Assert.Equal(RailForkliftStage.Lift, transfer.Stage);
            Assert.Equal(RailContainerHolder.Forklift, transfer.Holder);
            transfer.Advance(10f);
            Assert.Equal(RailForkliftStage.Place, transfer.Stage);
            Assert.Equal(RailContainerHolder.Forklift, transfer.Holder);
            transfer.Place(true);
            transfer.Cancel();
            Assert.Equal(loading ? RailContainerHolder.Train : RailContainerHolder.Yard, transfer.Holder);
            Assert.False(transfer.Active);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void RejectedPlacementReturnsTheLoadToItsSource(bool loading)
        {
            var transfer = new RailForkliftTransfer();
            transfer.Start(loading, 4f, 4f);
            transfer.Advance(10f);
            transfer.Place(false);
            Assert.Equal(loading ? RailContainerHolder.Yard : RailContainerHolder.Train, transfer.Holder);
            Assert.Equal(RailForkliftStage.Cancelled, transfer.Stage);
        }
    }
}
