using System;
using Xunit;

namespace XCity.Tests
{
    public sealed class ParkVisitorRulesTests
    {
        [Fact]
        public void PlazaStaysBusierThanParkInTheEveningAndBothQuietDownOvernight()
        {
            Assert.Equal(5, ParkVisitorRules.Target(16, plaza: false, 16 * 60 + 30));
            Assert.Equal(6, ParkVisitorRules.Target(16, plaza: true, 19 * 60));
            Assert.True(ParkVisitorRules.Target(16, plaza: true, 21 * 60) >
                ParkVisitorRules.Target(16, plaza: false, 21 * 60));
            Assert.Equal(0, ParkVisitorRules.Target(16, plaza: true, 2 * 60));
            Assert.Equal(0, ParkVisitorRules.Target(16, plaza: false, 2 * 60));
            Assert.Equal(ParkVisitorRules.Target(9, plaza: true, 1020), ParkVisitorRules.Target(9, plaza: true, 2460));
        }

        [Fact]
        public void VisitorFollowsTheLShapeWithoutSteppingOutsideThePark()
        {
            int gate = CitySimulation.CellIndex(20, 20);
            int corner = CitySimulation.CellIndex(20, 21);
            int far = CitySimulation.CellIndex(21, 21);
            var park = new CustomPark(gate, RoadConnections.West, BuildingModel.SmallPark, new[] { gate, corner, far });
            Span<int> path = stackalloc int[CitySimulation.MaxCustomParkArea];
            int count = ParkVisitorRules.FindPath(park, far, path);
            Assert.Equal(new[] { gate, corner, far }, path[..count].ToArray());
            Assert.Equal(1, ParkVisitorRules.FindPath(park, gate, path));
            Assert.Equal(0, ParkVisitorRules.FindPath(park, CitySimulation.CellIndex(19, 20), path));
            Assert.Equal(0, ParkVisitorRules.FindPath(park, CitySimulation.CellIndex(21, 20), path));
        }
    }
}
