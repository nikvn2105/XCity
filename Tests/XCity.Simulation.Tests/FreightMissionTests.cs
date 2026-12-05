using System.Collections.Generic;
using XCity;
using Xunit;

namespace XCity.Tests
{
    public sealed class FreightMissionTests
    {
        private static readonly FreightOrder Shop = new FreightOrder(FreightSource.Industry, 10, 20);
        private static readonly FreightOrder Import = new FreightOrder(FreightSource.PortYard, 30, 20);

        [Fact]
        public void UnassignedStockedShopDoesNotDispatchAndShortageQueuesOnlyOnce()
        {
            var queue = new FreightMissionQueue();
            queue.EnqueueShop(Shop, needsDelivery: false, assigned: false);
            Assert.Equal(0, queue.PendingCount);

            queue.EnqueueShop(Shop, needsDelivery: true, assigned: false);
            queue.EnqueueShop(Shop, needsDelivery: true, assigned: true);
            Assert.Equal(1, queue.PendingCount);
            Assert.True(queue.TryDispatch(_ => true, out var order));
            Assert.Equal((10, 20), (order.Origin, order.Destination));
            queue.EnqueueShop(Shop, needsDelivery: false, assigned: true);
            Assert.Equal(0, queue.PendingCount);
        }

        [Fact]
        public void TwoLandedImportsScheduleTwoOutboundTrucks()
        {
            var queue = new FreightMissionQueue();
            queue.EnqueueContainer(Import, 0);
            Assert.Equal(0, queue.PendingCount);
            queue.EnqueueContainer(Import, 2);
            for (int i = 0; i < 2; i++)
            {
                Assert.True(queue.TryDispatch(_ => true, out var order));
                Assert.Equal(FreightSource.PortYard, order.Source);
                Assert.Equal((30, 20), (order.Origin, order.Destination));
            }
            Assert.False(queue.TryDispatch(_ => true, out _));
        }

        [Fact]
        public void DispatchesSixteenThenResumesWithOldestWaitingOrder()
        {
            var queue = new FreightMissionQueue();
            for (int i = 0; i < 18; i++)
                queue.EnqueueContainer(new FreightOrder(FreightSource.PortYard, 30, i), 1);

            for (int i = 0; i < 16; i++)
            {
                Assert.True(queue.TryDispatch(_ => true, out var order));
                Assert.Equal(i, order.Destination);
            }
            Assert.False(queue.TryDispatch(_ => true, out _));
            Assert.Equal(2, queue.PendingCount);
            queue.Complete(Import);
            Assert.True(queue.TryDispatch(_ => true, out var next));
            Assert.Equal(16, next.Destination);
        }

        [Fact]
        public void RoadClosureKeepsPendingTripAndResumesAfterReconnection()
        {
            var queue = new FreightMissionQueue();
            queue.EnqueueShop(Shop, needsDelivery: false, assigned: true);
            Assert.False(queue.TryDispatch(_ => false, out _));
            Assert.Equal(1, queue.PendingCount);
            Assert.True(queue.TryDispatch(_ => true, out var order));
            Assert.Equal(20, order.Destination);
        }

        [Fact]
        public void ActiveTruckTriesAlternativeThenHomeThenWaitsUntilRoadOpens()
        {
            var itinerary = new FreightItinerary();
            bool outbound = true, home = true;
            bool Route(bool returning, List<int> directions)
            {
                if (returning ? !home : !outbound) return false;
                directions.Add(returning ? 2 : 1);
                return true;
            }

            Assert.True(itinerary.Plan(Route));
            Assert.Equal(FreightLeg.Outbound, itinerary.Leg);
            Assert.Equal(1, Assert.Single(itinerary.Directions));

            outbound = false;
            Assert.True(itinerary.Plan(Route));
            Assert.Equal(FreightLeg.Returning, itinerary.Leg);
            Assert.Equal(2, Assert.Single(itinerary.Directions));

            home = false;
            Assert.False(itinerary.Plan(Route));
            Assert.Equal(FreightLeg.Waiting, itinerary.Leg);
            Assert.Empty(itinerary.Directions);

            home = true;
            Assert.True(itinerary.Plan(Route));
            itinerary.Arrive();
            Assert.Equal(FreightLeg.Complete, itinerary.Leg);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void OnlyTrackedTruckStaysAfterCompletingItsReturn(bool followed)
        {
            var itinerary = new FreightItinerary();
            Assert.False(itinerary.CanRecycle(followed));
            itinerary.ReturnHome();
            Assert.True(itinerary.Plan((returning, _) => returning));
            itinerary.Arrive();
            Assert.Equal(!followed, itinerary.CanRecycle(followed));
        }

        [Fact]
        public void DuplicateCompleteKeepsActiveCountAtZeroAndAllowsNextDispatch()
        {
            var queue = new FreightMissionQueue();
            queue.EnqueueShop(Shop, needsDelivery: true, assigned: true);
            Assert.True(queue.TryDispatch(_ => true, out var order));
            Assert.Equal(1, queue.ActiveCount);

            queue.Complete(order);
            queue.Complete(order);
            Assert.Equal(0, queue.ActiveCount);

            var nextOrder = new FreightOrder(FreightSource.Industry, 11, 21);
            queue.EnqueueShop(nextOrder, needsDelivery: true, assigned: true);
            Assert.True(queue.TryDispatch(_ => true, out var dispatched));
            Assert.Equal(nextOrder, dispatched);
            Assert.Equal(1, queue.ActiveCount);
        }
    }
}
