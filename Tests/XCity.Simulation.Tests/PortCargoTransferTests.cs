using System.Collections.Generic;
using Xunit;

namespace XCity.Simulation.Tests
{
    public sealed class PortCargoTransferTests
    {
        private static PortTransferAnchors SampleAnchors() => new PortTransferAnchors(
            stackerStandby: new PortPoint(-2f, 0.4f, -3f),
            yardSlot: new PortPoint(-4f, 0.4f, -1f),
            transferPad: new PortPoint(2.5f, 0.4f, 3.8f),
            shipSlot: new PortPoint(2.5f, 1.2f, 10.6f),
            clearanceY: 4.1f,
            boomY: 5.4f);

        [Fact]
        public void ExportHandover_FollowsExactSingleHolderSequence_AndClearsBeforeTraverse()
        {
            var transfer = new PortCargoTransfer();
            PortTransferAnchors anchors = SampleAnchors();
            transfer.Start(PortTransferDirection.Export, anchors);

            var holders = new List<ContainerHolder> { transfer.Holder };
            for (int step = 0; step < 300 && transfer.IsActive; step++)
            {
                transfer.Advance(0.05f, berthValid: true, shipDocked: true);
                if (transfer.Holder != holders[holders.Count - 1])
                    holders.Add(transfer.Holder);

                if (transfer.Stage == PortTransferStage.CraneTrolleyTraverse)
                {
                    Assert.Equal(ContainerHolder.CraneSpreader, transfer.Holder);
                    Assert.True(transfer.SpreaderPosition.Y >= anchors.ClearanceY - 0.001f);
                }
            }

            Assert.Equal(PortTransferStage.Completed, transfer.Stage);
            Assert.Equal(
                new[]
                {
                    ContainerHolder.Yard,
                    ContainerHolder.ReachStacker,
                    ContainerHolder.TransferPad,
                    ContainerHolder.CraneSpreader,
                    ContainerHolder.Ship
                },
                holders);
            Assert.True(transfer.ContainerPosition.DistanceTo(anchors.ShipSlot) < 0.01f);
        }

        [Fact]
        public void ImportHandover_RunsSymmetricReverseSequence()
        {
            var transfer = new PortCargoTransfer();
            PortTransferAnchors anchors = SampleAnchors();
            transfer.Start(PortTransferDirection.Import, anchors);

            var holders = new List<ContainerHolder> { transfer.Holder };
            for (int step = 0; step < 300 && transfer.IsActive; step++)
            {
                transfer.Advance(0.05f, berthValid: true, shipDocked: true);
                if (transfer.Holder != holders[holders.Count - 1])
                    holders.Add(transfer.Holder);
            }

            Assert.Equal(PortTransferStage.Completed, transfer.Stage);
            Assert.Equal(
                new[]
                {
                    ContainerHolder.Ship,
                    ContainerHolder.CraneSpreader,
                    ContainerHolder.TransferPad,
                    ContainerHolder.ReachStacker,
                    ContainerHolder.Yard
                },
                holders);
            Assert.True(transfer.ContainerPosition.DistanceTo(anchors.YardSlot) < 0.01f);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ForkliftUsesTheApronTurnAndReturnsEmptyAfterHandingOff(bool export)
        {
            var yard = new PortPoint(0, .4f, 0);
            var corner = new PortPoint(0, .4f, 4);
            var pad = new PortPoint(4, .4f, 4);
            var path = new PortStackerPath(new[] { yard, corner, pad });
            var anchors = new PortTransferAnchors(yard, yard, pad, new PortPoint(4, 1, 9), 3, 4, path);
            var transfer = new PortCargoTransfer();
            transfer.Start(export ? PortTransferDirection.Export : PortTransferDirection.Import, anchors);
            bool tookTurn = false, returnedEmpty = false;
            for (int i = 0; i < 300 && transfer.IsActive; i++)
            {
                transfer.Advance(.05f, berthValid: true, shipDocked: true);
                if (transfer.Stage == PortTransferStage.StackerTransport)
                {
                    Assert.Equal(ContainerHolder.ReachStacker, transfer.Holder);
                    PortPoint p = transfer.StackerPosition;
                    Assert.True(System.MathF.Abs(p.X) < .01f || System.MathF.Abs(p.Z - 4) < .01f);
                    tookTurn |= p.X > .5f;
                }
                if (transfer.Stage == PortTransferStage.StackerReturn)
                {
                    returnedEmpty = true;
                    Assert.Equal(export ? ContainerHolder.TransferPad : ContainerHolder.Yard, transfer.Holder);
                }
            }
            Assert.True(tookTurn && returnedEmpty);
            Assert.Equal(PortTransferStage.Completed, transfer.Stage);
        }

        [Fact]
        public void Advance_CancelsGracefully_WhenBerthDestroyedOrShipDeparts()
        {
            var transfer = new PortCargoTransfer();
            transfer.Start(PortTransferDirection.Export, SampleAnchors());
            transfer.Advance(2.0f, berthValid: true, shipDocked: true);
            Assert.True(transfer.IsActive);

            transfer.Advance(0.1f, berthValid: false, shipDocked: true);
            Assert.Equal(PortTransferStage.Cancelled, transfer.Stage);
            Assert.Equal(ContainerHolder.None, transfer.Holder);
            Assert.False(transfer.IsActive);

            transfer.Start(PortTransferDirection.Import, SampleAnchors());
            transfer.Advance(1.5f, berthValid: true, shipDocked: true);
            transfer.Advance(0.1f, berthValid: true, shipDocked: false);
            Assert.Equal(PortTransferStage.Cancelled, transfer.Stage);
            Assert.Equal(ContainerHolder.None, transfer.Holder);
        }
    }
}
