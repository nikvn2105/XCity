using System.Collections.Generic;
using Xunit;

namespace XCity.Tests
{
    public sealed class StreetActivityTests
    {
        [Theory]
        [InlineData(-60, .15f)]
        [InlineData(0, .15f)]
        [InlineData(299, .15f)]
        [InlineData(300, .15f)]
        [InlineData(360, .575f)]
        [InlineData(420, 1f)]
        [InlineData(427.5, 1.125f)]
        [InlineData(480, 1.25f)]
        [InlineData(532.5, 1.075f)]
        [InlineData(540, .9f)]
        [InlineData(780, .9f)]
        [InlineData(982.5, 1.1f)]
        [InlineData(990, 1.3f)]
        [InlineData(1050, 1.3f)]
        [InlineData(1132.5, 1.05f)]
        [InlineData(1140, .8f)]
        [InlineData(1260, .475f)]
        [InlineData(1380, .15f)]
        [InlineData(1440, .15f)]
        public void CarDensitySmoothsTransitionsAndWraps(float minutes, float expected)
        {
            Assert.Equal(expected, StreetActivity.Factor(minutes), 4);
        }

        [Fact]
        public void RampEasesInAndOut()
        {
            Assert.InRange(StreetActivity.Factor(315), .18f, .20f);
            Assert.InRange(StreetActivity.Factor(405), .95f, .98f);
            Assert.True(StreetActivity.Factor(1160) > StreetActivity.Factor(1300));
        }

        [Fact]
        public void PedestriansThinEarlierAndBusRestHasItsOwnSchedule()
        {
            Assert.Equal(.225f, StreetActivity.Factor(1305, pedestrian: true), 4);
            Assert.Equal(.15f, StreetActivity.Factor(1320, pedestrian: true), 4);
            Assert.Equal(.15f, StreetActivity.Factor(180, pedestrian: true), 4);
            Assert.True(StreetActivity.Factor(1320) > .15f);
            Assert.False(StreetActivity.NightWalking(1319));
            Assert.True(StreetActivity.NightWalking(1320));
            Assert.False(StreetActivity.BusesResting(1349));
            Assert.True(StreetActivity.BusesResting(1350));
            Assert.True(StreetActivity.BusesResting(299));
            Assert.False(StreetActivity.BusesResting(300));
            Assert.True(StreetActivity.CarsGoingHome(1140));
            Assert.False(StreetActivity.CarsGoingHome(1139));
        }

        [Fact]
        public void FartherCarParkBeatsNearerCurbUntilAllSixteenSpacesAreReserved()
        {
            var reserved = new HashSet<ParkingSpot>();
            Assert.True(ParkingSpot.TryFindFree(11, 3, 1, false, reserved, out var curb));
            for (int i = 0; i < 16; i++)
            {
                Assert.True(ParkingSpot.TryFindFree(20, 0, 8, true, reserved, out var lot));
                Assert.Equal(i, lot.Slot);
                var candidates = new List<ParkingSpot> { curb, lot };
                candidates.Sort();
                Assert.Equal(lot, candidates[0]);
                Assert.True(reserved.Add(lot));
            }
            Assert.False(ParkingSpot.TryFindFree(20, 0, 8, true, reserved, out _));
            Assert.True(ParkingSpot.TryFindFree(11, 3, 1, false, reserved, out curb));
            Assert.Equal(0, curb.Slot);
            reserved.Add(curb);
            Assert.True(ParkingSpot.TryFindFree(11, 3, 1, false, reserved, out curb));
            Assert.Equal(1, curb.Slot);
            reserved.Add(curb);
            Assert.False(ParkingSpot.TryFindFree(11, 3, 1, false, reserved, out _));
            Assert.True(ParkingSpot.TryFindFree(11, 2, 1, false, reserved, out _));
        }

        [Theory]
        [InlineData(RoadType.Street, true, false, false, false, false, false, true)]
        [InlineData(RoadType.OneWay, true, false, false, false, false, false, true)]
        [InlineData(RoadType.Boulevard, true, false, false, false, false, false, true)]
        [InlineData(RoadType.Avenue, true, false, false, false, false, false, false)]
        [InlineData(RoadType.Pedestrian, true, false, false, false, false, false, false)]
        [InlineData(RoadType.Street, true, true, false, false, false, false, false)]
        [InlineData(RoadType.Street, true, false, true, false, false, false, false)]
        [InlineData(RoadType.Street, true, false, false, true, false, false, false)]
        [InlineData(RoadType.Street, true, false, false, false, true, false, false)]
        [InlineData(RoadType.Street, true, false, false, false, false, true, false)]
        [InlineData(RoadType.Street, false, false, false, false, false, false, false)]
        public void CurbRejectsRestrictedRoads(RoadType type, bool straight, bool bridge, bool busBay, bool crossing,
            bool junction, bool curve, bool expected)
        {
            Assert.Equal(expected, ParkingSpot.CurbAllowed(type, straight, bridge, busBay, crossing, junction, curve));
        }
    }
}
