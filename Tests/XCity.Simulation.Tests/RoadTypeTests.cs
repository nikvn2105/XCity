using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public class RoadTypeTests
    {
        [Theory]
        [InlineData(RoadType.Street, 100, 2, 10)]
        [InlineData(RoadType.Avenue, 250, 4, 20)]
        [InlineData(RoadType.OneWay, 100, 2, 15)]
        [InlineData(RoadType.Boulevard, 200, 3, 10)]
        public void Roads_ChargePriceAndUpkeep(RoadType type, int price, int upkeep, int capacity)
        {
            var (x, z) = Inland();
            var city = new CitySimulation();
            int before = city.Money;
            Assert.True(city.TryBuildRoad(new[] { (x, z), (x + 1, z) }, type));
            int tiles = type == RoadType.Avenue ? 4 : 2;
            Assert.Equal(before - price * tiles, city.Money);
            Assert.Equal(capacity * tiles, city.RoadCapacityAt(x, z));
            city.Tick();
            Assert.Equal(upkeep * tiles, city.LastBudget.Roads);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void WideAvenue_BuildsBothRowsAtOnePriceAndUndo(bool alongZ)
        {
            var city = new CitySimulation();
            var (x, z) = Inland();
            // Building backwards still takes the positive perpendicular offset.
            int dx = alongZ ? 0 : 1, dz = alongZ ? 1 : 0;
            var path = Enumerable.Range(0, 3).Reverse().Select(i => (x + dx * i, z + dz * i)).ToArray();
            int money = city.Money;
            Assert.True(city.TryBuildRoad(path, RoadType.Avenue));
            foreach (var (px, pz) in path)
            {
                Assert.Equal(RoadType.Avenue, city.GetCell(px, pz).RoadType);
                Assert.Equal(RoadType.Avenue, city.GetCell(px + dz, pz + dx).RoadType);
                Assert.Equal(alongZ ? RoadConnections.East : RoadConnections.North, city.AvenueSeam(px, pz));
                Assert.Equal(alongZ ? RoadConnections.West : RoadConnections.South, city.AvenueSeam(px + dz, pz + dx));
                Assert.Equal(RoadConnections.None, city.GetCell(px, pz).OneWayExit);
            }
            Assert.Equal(money - 6 * RoadCatalog.Cost(RoadType.Avenue), city.Money);
            Assert.True(city.TryUndoBuild());
            Assert.Empty(city.OccupiedIndices);
            Assert.Equal(money, city.Money);
            Assert.False(city.CanUndoBuild);
        }

        [Theory]
        [InlineData(CellType.Residential)]
        [InlineData(CellType.PowerPlant)]
        public void WideAvenue_RejectsOccupiedCompanionWithoutChangingExistingRoad(CellType obstruction)
        {
            var city = new CitySimulation();
            var (x, z) = Inland();
            Assert.True(city.TrySetCell(x, z, CellType.Road));
            Assert.True(city.TrySetCell(x + 1, z + 1, obstruction));
            int money = city.Money;
            Assert.False(city.TryBuildRoad(new[] { (x, z), (x + 1, z) }, RoadType.Avenue));
            Assert.Equal(money, city.Money);
            Assert.Equal(RoadType.Street, city.GetCell(x, z).RoadType);
            Assert.Equal(CellType.Empty, city.GetCell(x + 1, z).Type);
            Assert.Equal(CellType.Empty, city.GetCell(x, z + 1).Type);
            Assert.Equal(obstruction, city.GetCell(x + 1, z + 1).Type);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(CellType.Empty, city.GetCell(x + 1, z + 1).Type);
        }

        [Fact]
        public void WideAvenue_RejectsWaterInCompanionRow()
        {
            var city = new CitySimulation();
            var (x, z) = (from px in Enumerable.Range(0, CitySimulation.GridSize - 1)
                          from pz in Enumerable.Range(0, CitySimulation.GridSize - 1)
                          where WorldTerrain.IsLand(px, pz) && WorldTerrain.IsLand(px + 1, pz) &&
                                !WorldTerrain.IsLand(px, pz + 1)
                          select (px, pz)).First();
            int money = city.Money;
            Assert.False(city.TryBuildRoad(new[] { (x, z), (x + 1, z) }, RoadType.Avenue));
            Assert.Equal(money, city.Money);
            Assert.Empty(city.OccupiedIndices);
            Assert.False(city.CanUndoBuild);
        }

        [Fact]
        public void WideAvenue_BuildsAcrossASlope()
        {
            var city = new CitySimulation();
            var (x, z) = Inland();
            try
            {
                Assert.True(city.TryTerraform(new[] { (x, z + 2) }, TerrainTool.Raise));
                Assert.False(WorldTerrain.IsSlope(x, z));
                Assert.True(WorldTerrain.IsSlope(x, z + 1));
                Assert.True(city.TryBuildRoad(new[] { (x, z), (x + 1, z) }, RoadType.Avenue));
                Assert.Equal(RoadType.Avenue, city.GetCell(x, z + 1).RoadType); // Twin row lies on the slope.
            }
            finally { WorldTerrain.Use(MapSpec.Classic); }
        }

        [Fact]
        public void WideAvenue_FindsItsTwinOnASlope()
        {
            var city = new CitySimulation();
            var (x, z) = Inland();
            try
            {
                Assert.True(city.TryTerraform(new[] { (x, z + 2), (x + 1, z + 2) }, TerrainTool.Raise));
                Assert.True(WorldTerrain.IsSlope(x, z + 1) && WorldTerrain.IsSlope(x + 1, z + 1));
                Assert.True(city.TryBuildRoad(new[] { (x, z - 2), (x, z - 1), (x, z), (x, z + 1) }, RoadType.Avenue));
                Assert.Equal(RoadConnections.East, city.AvenueTwin(x, z + 1));
                Assert.Equal(RoadConnections.West, city.AvenueTwin(x + 1, z + 1));
                Assert.Equal(RoadConnections.East, city.AvenueTwin(x, z - 2));
                Assert.Equal(RoadConnections.None, city.AvenueTwin(x - 1, z));
                Assert.Equal(RoadConnections.South, city.Roads.GetVehicleExits(x, z));
                Assert.Equal(RoadConnections.North, city.Roads.GetVehicleExits(x + 1, z));
                Assert.True(city.Roads.TryFindPath(x + 1, z - 1, x + 1, z + 1, new List<int>()));
            }
            finally { WorldTerrain.Use(MapSpec.Classic); }
        }

        [Fact]
        public void WideAvenue_UsesRightHandDirectionsAndClosesTheMedianMidBlock()
        {
            var (x, z) = Inland();
            var city = BuildAvenue(x, z);
            Assert.False(city.Roads.IsAvenueCrossing(x, z + 2));
            Assert.Equal(RoadConnections.South, city.Roads.GetVehicleExits(x, z + 2));
            Assert.Equal(RoadConnections.North, city.Roads.GetVehicleExits(x + 1, z + 2));
            Assert.True((city.Roads.GetConnections(x, z + 2) & RoadConnections.East) != 0);

            var route = new List<int>();
            Assert.True(city.Roads.TryFindPath(x + 1, z + 2, x, z + 2, route));
            Assert.Equal(new[] { 3, 3, 3, 0, 2, 2, 2 }, route);
        }

        [Fact]
        public void WideAvenue_IntersectionAllowsCrossingAndJoiningInTheCorrectDirection()
        {
            var (x, z) = Inland();
            var city = BuildAvenue(x, z);
            Assert.True(city.TrySetCell(x - 1, z + 2, CellType.Road));
            Assert.True(city.TrySetCell(x + 2, z + 2, CellType.Road));
            Assert.True(city.Roads.IsAvenueCrossing(x, z + 2));
            Assert.True(city.Roads.IsAvenueCrossing(x + 1, z + 2));

            var route = new List<int>();
            Assert.True(city.Roads.TryFindPath(x + 1, z + 1, x, z + 1, route));
            Assert.Equal(new[] { 3, 0, 2 }, route);
            Assert.True(city.Roads.TryFindPath(x - 1, z + 2, x, z + 1, route));
            Assert.Equal(new[] { 1, 2 }, route);
            Assert.True(city.Roads.TryFindPath(x - 1, z + 2, x + 1, z + 3, route));
            Assert.Equal(new[] { 1, 1, 3 }, route);

            Assert.True(city.TrySetCell(x - 1, z + 2, CellType.Empty));
            Assert.True(city.Roads.IsAvenueCrossing(x, z + 2)); // T-junction remains.
            Assert.True(city.TrySetCell(x + 2, z + 2, CellType.Empty));
            Assert.False(city.Roads.IsAvenueCrossing(x, z + 2));
            Assert.True(city.TryUndoBuild());
            Assert.True(city.Roads.IsAvenueCrossing(x, z + 2));
        }

        [Fact]
        public void WideAvenue_SingleWidthEndFeedsBothDirectionsThroughTheOpening()
        {
            var (x, z) = Inland();
            var city = BuildAvenue(x, z);
            Assert.True(city.TrySetCell(x + 1, z + 6, CellType.Road));
            var route = new List<int>();
            Assert.True(city.Roads.TryFindPath(x + 1, z + 6, x, z + 4, route));
            Assert.Equal(new[] { 2, 0, 2 }, route);
            Assert.True(city.Roads.TryFindPath(x + 1, z + 4, x + 1, z + 6, route));
            Assert.Equal(new[] { 3, 3 }, route);

            Assert.True(city.TrySetCell(x + 1, z + 6, CellType.Empty));
            Assert.True(city.TrySetCell(x, z + 6, CellType.Road));
            Assert.True(city.Roads.TryFindPath(x + 1, z + 4, x, z + 6, route));
            Assert.Equal(new[] { 3, 0, 3 }, route);
        }

        [Fact]
        public void ParallelSingleWidthAvenueSegmentsStayBidirectional()
        {
            var (x, z) = Inland();
            var city = new CitySimulation();
            for (int row = 0; row < 2; row++)
            {
                float cx = x + row + 0.5f;
                var segment = new RoadSegment(cx, z + 0.5f, cx, z + 2.5f, cx, z + 5.5f, RoadType.Avenue);
                Assert.True(city.TryBuildSegment(segment, out _));
            }
            Assert.Equal(RoadConnections.None, city.Roads.GetAvenueMedian(x, z + 2));
            var exits = city.Roads.GetVehicleExits(x, z + 2);
            Assert.True((exits & (RoadConnections.North | RoadConnections.South)) ==
                (RoadConnections.North | RoadConnections.South));
        }

        [Theory]
        [InlineData(false, 3, 3, false)]
        [InlineData(true, 3, 3, true)]
        [InlineData(false, 3, 1, true)]
        [InlineData(true, 3, 0, false)]
        [InlineData(true, 3, 2, false)]
        public void AvenueLane_StaysStraightOrMovesToTheCorrectTurnLane(bool outer, int heading, int turn, bool expected) =>
            Assert.Equal(expected, VehicleLaneRules.AvenueOuterLane(outer, heading, turn));

        private static CitySimulation BuildAvenue(int x, int z)
        {
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 6).Select(i => (x, z + i)), RoadType.Avenue));
            return city;
        }

        [Fact]
        public void WideAvenue_FillsCornerAndRoundTripsWithOrdinaryRoadCells()
        {
            var city = new CitySimulation();
            var (x, z) = Inland();
            int money = city.Money;
            // Both legs head away from the positive-offset corner tile.
            Assert.True(city.TryBuildRoad(new[] { (x - 1, z), (x, z), (x, z - 1) }, RoadType.Avenue));
            Assert.Equal(money - 8 * RoadCatalog.Cost(RoadType.Avenue), city.Money);
            var options = new JsonSerializerOptions { IncludeFields = true };
            var snapshot = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), options), options);
            Assert.Equal(CitySimulation.CurrentSchemaVersion, snapshot.schemaVersion);
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            Assert.Equal(city.Money, restored.Money);
            Assert.Equal(city.OccupiedIndices.OrderBy(i => i), restored.OccupiedIndices.OrderBy(i => i));
            for (int dx = 0; dx <= 1; dx++)
            for (int dz = 0; dz <= 1; dz++)
            {
                CityCell cell = restored.GetCell(x + dx, z + dz);
                Assert.Equal(CellType.Road, cell.Type);
                Assert.Equal(RoadType.Avenue, cell.RoadType);
                Assert.Equal(RoadConnections.None, cell.OneWayExit);
            }
        }

        [Fact]
        public void WideAvenue_BulldozingOneTileLeavesTheOtherAsSingleAvenue()
        {
            var city = new CitySimulation();
            var (x, z) = Inland();
            Assert.True(city.TryBuildRoad(new[] { (x, z), (x + 1, z), (x + 2, z) }, RoadType.Avenue));
            Assert.True(city.TrySetCell(x, z + 1, CellType.Empty));
            Assert.Equal(CellType.Empty, city.GetCell(x, z + 1).Type);
            Assert.Equal(RoadType.Avenue, city.GetCell(x, z).RoadType);
            Assert.Equal(RoadConnections.None, city.AvenueSeam(x, z));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(RoadConnections.North, city.AvenueSeam(x, z));
        }

        [Fact]
        public void CurvedAvenue_KeepsSingleTileFootprint()
        {
            var city = new CitySimulation();
            var (x, z) = Inland();
            var segment = new RoadSegment(x + .5f, z + .5f, x + 1.5f, z + .5f, x + 2.5f, z + 2.5f, RoadType.Avenue);
            var expected = CitySimulation.RasterizeSegment(segment).Select(p => CitySimulation.CellIndex(p.X, p.Z)).Distinct().OrderBy(i => i);
            Assert.True(city.TryBuildSegment(segment, out _));
            Assert.Equal(expected, city.OccupiedIndices.OrderBy(i => i));
        }

        [Fact]
        public void RoadCapacity_AddsMixedTilesAndRebuildsAfterUpgradeAndUndo()
        {
            var (x, z) = Inland();
            var city = new CitySimulation();
            Assert.True(city.TrySetCell(x, z, CellType.Road));
            Assert.True(city.TryBuildRoad(new[] { (x + 1, z), (x + 2, z) }, RoadType.OneWay));
            Assert.True(city.TryBuildRoad(new[] { (x + 3, z) }, RoadType.Boulevard));
            Assert.Equal(50, city.RoadCapacityAt(x, z));

            int money = city.Money;
            Assert.True(city.TryBuildRoad(new[] { (x + 1, z) }, RoadType.Avenue));
            Assert.Equal(money - 150, city.Money);
            Assert.Equal(55, city.RoadCapacityAt(x, z));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(money, city.Money);
            Assert.Equal(RoadType.OneWay, city.GetCell(x + 1, z).RoadType);
            Assert.Equal(RoadConnections.East, city.GetCell(x + 1, z).OneWayExit);
            Assert.Equal(50, city.RoadCapacityAt(x, z));
        }

        [Fact]
        public void AvenueNoiseIsResidentialAndBoulevardBenefitDoesNotStack()
        {
            var (x, z) = Inland();
            var city = new CitySimulation();
            Assert.True(city.TrySetCell(x, z, CellType.Residential));
            Assert.True(city.TrySetCell(x + 2, z, CellType.Commercial));
            int residential = city.GetLandValue(x, z), commercial = city.GetLandValue(x + 2, z);
            Assert.True(city.TryBuildRoad(new[] { (x + 1, z) }, RoadType.Avenue));
            Assert.Equal(residential - 5, city.GetLandValue(x, z));
            Assert.Equal(commercial, city.GetLandValue(x + 2, z));
            Assert.True(city.TryBuildRoad(new[] { (x, z + 1), (x, z - 1) }, RoadType.Boulevard));
            Assert.Equal(residential + 3, city.GetLandValue(x, z));
        }

        [Fact]
        public void OneWay_CornerWorksForwardAndPhysicalAccessRemainsBidirectional()
        {
            var (x, z) = Inland();
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(new[] { (x, z), (x + 1, z), (x + 1, z + 1) }, RoadType.OneWay));
            Assert.True(city.TrySetCell(x + 1, z + 2, CellType.Road));
            var route = new List<int>();
            Assert.True(city.Roads.TryFindPath(x, z, x + 1, z + 2, route));
            Assert.Equal(new[] { 1, 3, 3 }, route);
            Assert.False(city.Roads.TryFindPath(x + 1, z + 2, x, z, route));
            Assert.Equal(RoadConnections.West | RoadConnections.North, city.Roads.GetConnections(x + 1, z));
            Assert.True(city.Roads.HasRoadAccess(x + 2, z));
            // Power still crosses the same network in the direction forbidden to vehicles.
            Assert.True(city.TrySetCell(x + 2, z + 2, CellType.PowerPlant));
            Assert.True(city.TrySetCell(x, z - 1, CellType.Residential));
            Assert.Equal(ZoneStatus.WaitingForDevelopment, city.GetZoneStatus(x, z - 1));
        }

        [Theory]
        [InlineData(16)]
        [InlineData(17)]
        public void TypedRoadsRoundTripAndSave15LoadsRoadsAsStreet(int schema)
        {
            var (x, z) = Inland();
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(new[] { (x, z), (x + 1, z) }, RoadType.OneWay));
            Assert.True(city.TryBuildRoad(new[] { (x + 2, z) }, RoadType.Boulevard));
            Assert.True(city.TryBuildRoad(new[] { (x + 3, z) }, RoadType.Avenue));

            var options = new JsonSerializerOptions { IncludeFields = true };
            var snapshot = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), options), options);
            Assert.Equal(CitySimulation.CurrentSchemaVersion, snapshot.schemaVersion);
            snapshot.schemaVersion = schema;
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            Assert.Equal(RoadConnections.East, restored.GetCell(x, z).OneWayExit);
            Assert.Equal(RoadType.OneWay, restored.GetCell(x, z).RoadType);
            Assert.Equal(RoadType.Boulevard, restored.GetCell(x + 2, z).RoadType);
            Assert.Equal(RoadType.Avenue, restored.GetCell(x + 3, z).RoadType);

            snapshot.schemaVersion = 15;
            Assert.True(CitySimulation.TryRestore(snapshot, out var old));
            for (int i = 0; i < 4; i++)
            {
                Assert.Equal(RoadType.Street, old.GetCell(x + i, z).RoadType);
                Assert.Equal(RoadConnections.None, old.GetCell(x + i, z).OneWayExit);
            }
            Assert.True(old.Roads.TryFindPath(x + 3, z, x, z, new List<int>()));
        }

        [Fact]
        public void OneWayBridge_KeepsTypeAndDirection()
        {
            var crossing = (from bankX in Enumerable.Range(1, CitySimulation.GridSize - 14)
                                from bankZ in Enumerable.Range(1, CitySimulation.GridSize - 2)
                                where WorldTerrain.IsLand(bankX, bankZ) && !WorldTerrain.IsLand(bankX + 1, bankZ)
                                from distance in Enumerable.Range(2, 12)
                                where WorldTerrain.IsLand(bankX + distance, bankZ) &&
                                    Enumerable.Range(1, distance - 1).All(i => !WorldTerrain.IsLand(bankX + i, bankZ))
                                select (bankX, bankZ, distance)).First();
            var (x, z, span) = crossing;
            var city = new CitySimulation();
            Assert.True(city.TryBuildBridge(x, z, x + span, z, RoadType.OneWay));
            Assert.True(city.GetCell(x + 1, z).IsBridge);
            Assert.Equal(RoadType.OneWay, city.GetCell(x + 1, z).RoadType);
            Assert.True(city.Roads.TryFindPath(x, z, x + span, z, new List<int>()));
            Assert.False(city.Roads.TryFindPath(x + span, z, x, z, new List<int>()));
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var restored));
            Assert.Equal(RoadConnections.East, restored.GetCell(x + 1, z).OneWayExit);

            int money = restored.Money;
            Assert.True(restored.TryBuildBridge(x, z, x + span, z, RoadType.Avenue));
            Assert.Equal(money - 150 * (span + 1), restored.Money);
            Assert.Equal(RoadType.Avenue, restored.GetCell(x + 1, z).RoadType);
            Assert.True(restored.TryUndoBuild());
            Assert.Equal(RoadType.OneWay, restored.GetCell(x + 1, z).RoadType);
        }

        private static (int X, int Z) Inland() => WorldTerrain.Start;
    }
}
