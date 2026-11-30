using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class ResidentialZoningTests : IDisposable
    {
        private readonly List<ZonedPlot> _plan = new();
        private readonly Dictionary<int, ResidentialBrushIssue> _issues = new();

        public ResidentialZoningTests() => WorldTerrain.Use(MapSpec.Classic);
        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Theory]
        [InlineData(1, 0, 3)]
        [InlineData(0, -1, 0)]
        [InlineData(-1, 0, 1)]
        [InlineData(0, 1, 2)]
        public void ThreeDeepStrokeKeepsOneNarrowHouseAndLeavesThirdTileRed(int dx, int dz, int turns)
        {
            var city = new CitySimulation();
            var (x, z) = WorldTerrain.Start;
            Assert.True(city.TrySetCell(x - dx, z - dz, CellType.Road));
            int endX = x + dx * 2, endZ = z + dz * 2;
            int price = city.PlanResidentialZone(endX, endZ, x, z, null, _plan, _issues);
            Assert.Equal(2 * CitySimulation.ZoneCost, price);
            ZonedPlot preview = Assert.Single(_plan);
            Assert.Equal((x, z, turns), (preview.X, preview.Z, preview.Lot.QuarterTurns));
            Assert.Equal(LotIssue.Leftover, _issues[CitySimulation.CellIndex(endX, endZ)].Reason);

            int cash = city.Money;
            Assert.True(city.TryPaintResidentialZone(endX, endZ, x, z, null, _plan, _issues));
            Assert.Equal(cash - price, city.Money);
            Assert.Equal(CellType.Empty, city.GetCell(endX, endZ).Type);
            CityCell home = city.GetCell(x, z);
            Assert.Equal((1, 2, turns), ((int)home.LotWidth, (int)home.LotDepth, (int)home.LotTurns));
            Assert.Equal(CellType.BuildingPart, city.GetCell(x + dx, z + dz).Type);
            Assert.Equal(ZoneStatus.NeedsPower, city.GetZoneStatus(x + dx, z + dz));

            CitySnapshot save = city.CreateSnapshot();
            Assert.True(CitySimulation.TryRestore(save, out CitySimulation loaded));
            Assert.Equal(CitySimulation.CellIndex(x, z), loaded.BuildingAnchorIndex(x + dx, z + dz));
            save.schemaVersion = CitySimulation.ResidentialBrushSchemaVersion - 1;
            Assert.False(CitySimulation.TryRestore(save, out _));

            Assert.True(city.TryUndoBuild());
            Assert.Equal(cash, city.Money);
            Assert.Equal(CellType.Empty, city.GetCell(x, z).Type);
            Assert.Equal(CellType.Empty, city.GetCell(x + dx, z + dz).Type);
        }

        [Fact]
        public void OneDeepRoadsideStripBuildsIndividuallyAndHonorsRemainingBudget()
        {
            var (x, z) = WorldTerrain.Start;
            var city = new CitySimulation();
            Assert.True(city.TryApplyBuild(Enumerable.Range(0, 4).Select(i => (x + i, z + 1)), CellType.Road));
            CitySnapshot save = city.CreateSnapshot();
            save.money = 2 * CitySimulation.ZoneCost;
            Assert.True(CitySimulation.TryRestore(save, out city));

            Assert.True(city.TryPaintResidentialZone(x + 3, z, x, z, null, _plan, _issues));
            Assert.Equal(0, city.Money);
            Assert.Equal(2, _plan.Count);
            Assert.Equal(2, _issues.Count);
            Assert.All(_issues.Values, issue => Assert.Equal(LotIssue.Funds, issue.Reason));
            for (int i = 0; i < 2; i++)
            {
                CityCell cell = city.GetCell(x + i, z);
                Assert.True(cell.IsPlannedZone);
                Assert.False(cell.HasBuildingLot);
                Assert.Equal(CellType.Empty, city.GetCell(x + i + 2, z).Type);
            }
        }

        [Fact]
        public void ApartmentFootprintIsLockedUntilItsCatalogMilestone()
        {
            var (x, z) = WorldTerrain.Start;
            var city = new CitySimulation();
            Assert.True(city.TryApplyBuild(Enumerable.Range(0, 4).Select(i => (x + i, z + 1)), CellType.Road));
            Assert.Equal(0, city.PlanResidentialZone(x, z, x + 3, z - 3, Density.High, _plan, _issues));
            Assert.Equal(16, _issues.Count);
            Assert.All(_issues.Values, issue => Assert.Equal(LotIssue.Locked, issue.Reason));
            Assert.Empty(_plan);

            CitySnapshot save = city.CreateSnapshot();
            save.peakPopulation = BuildingCatalog.UnlockPopulation(BuildingModel.Apartment);
            Assert.True(CitySimulation.TryRestore(save, out city));
            Assert.True(city.TryPaintResidentialZone(x, z, x + 3, z - 3, Density.High, _plan, _issues));
            ZonedPlot plot = Assert.Single(_plan);
            Assert.Equal((4, 4, Density.High), (plot.Lot.Width, plot.Lot.Depth, plot.Density));
            Assert.Empty(_issues);
        }

        [Fact]
        public void UnlockedHighDensityCanUseASingleRoadsideTile()
        {
            var (x, z) = WorldTerrain.Start;
            var city = new CitySimulation();
            Assert.True(city.TrySetCell(x, z + 1, CellType.Road));
            Assert.Equal(0, city.PlanResidentialZone(x, z, x, z, Density.High, _plan, _issues));
            Assert.Equal(new ResidentialBrushIssue(LotIssue.Locked, 1, 1), Assert.Single(_issues).Value);

            CitySnapshot save = city.CreateSnapshot();
            save.peakPopulation = BuildingCatalog.UnlockPopulation(BuildingModel.Apartment);
            Assert.True(CitySimulation.TryRestore(save, out city));
            Assert.True(city.TryPaintResidentialZone(x, z, x, z, Density.High, _plan, _issues));
            Assert.Empty(_issues);
            Assert.Equal(Density.High, CitySimulation.ZoneLotDensity(city.GetCell(x, z)));
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out _));
        }

        [Fact]
        public void AConnectedSidewalkProvidesFrontage()
        {
            var (x, z) = WorldTerrain.Start;
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(new[] { (x, z + 2), (x + 1, z + 2), (x + 1, z + 3) }, RoadType.Street));
            Assert.True(city.TryBuildSidewalks(new[] { (x, z + 1) }));
            Assert.Equal(2, city.ResidentialBuildDistance(x + 1, z - 1));
            Assert.True(city.TryPaintResidentialZone(x, z, x + 1, z - 1, null, _plan, _issues));
            Assert.Equal(0, Assert.Single(_plan).Lot.QuarterTurns);
            Assert.Empty(_issues);
            Assert.Equal(ZoneStatus.NeedsPower, city.GetZoneStatus(x, z - 1));
        }

        [Fact]
        public void FourTilesNearARoadEndKeepTheThreeDirectlyFrontingHomes()
        {
            var city = new CitySimulation();
            var (x, z) = WorldTerrain.Start;
            Assert.True(city.TryApplyBuild(Enumerable.Range(0, 3).Select(i => (x + i, z + 1)), CellType.Road));
            Assert.True(city.TryPaintResidentialZone(x, z, x + 3, z, null, _plan, _issues));
            Assert.Equal(3, _plan.Count);
            Assert.All(_plan, plot => Assert.Equal((1, 1), (plot.Lot.Width, plot.Lot.Depth)));
            Assert.Equal(LotIssue.Leftover, Assert.Single(_issues).Value.Reason);
        }

        [Fact]
        public void TwoBuildableCellsCanStillBeTooSteepForTheSameLot()
        {
            WorldTerrain.Use(new MapSpec(MapStyle.Continent, 39359));
            var city = new CitySimulation { Sandbox = true };
            for (int x = 2; x < CitySimulation.GridSize - 2; x++)
            for (int z = 2; z < CitySimulation.GridSize - 2; z++)
            {
                if (!CitySimulation.IsBuildable(x, z, CellType.Residential) ||
                    !CitySimulation.IsBuildable(x, z - 1, CellType.Residential)) continue;
                var front = WorldTerrain.GetSurface(x, z);
                var rear = WorldTerrain.GetSurface(x, z - 1);
                float rise = Math.Max(front.MaxY, rear.MaxY) - Math.Min(front.MinY, rear.MinY);
                if (rise <= CitySimulation.MaxLotSlopeRise || !city.TrySetCell(x, z + 1, CellType.Road)) continue;

                Assert.Equal(1, city.ResidentialBuildDistance(x, z));
                Assert.Equal(0, city.ResidentialBuildDistance(x, z - 1));
                Assert.Equal(0, city.PlanResidentialZone(x, z, x, z - 1, null, _plan, _issues));
                Assert.Equal(2, _issues.Count);
                Assert.All(_issues.Values, issue => Assert.Equal(LotIssue.Slope, issue.Reason));
                return;
            }
            Assert.Fail("The Continent test map has no pair of buildable cells exceeding the combined slope limit.");
        }

        [Fact]
        public void ContinentCurveProvidesFrontageToEveryTileOfTheNarrowLot()
        {
            WorldTerrain.Use(new MapSpec(MapStyle.Continent, 39359));
            var city = new CitySimulation { Sandbox = true };
            var (startX, startZ) = WorldTerrain.Start;
            int x = startX - 5, z = startZ - 5;
            var curve = new RoadSegment(x + .5f, z + .5f, x + 10.5f, z + .5f,
                x + 10.5f, z + 10.5f, RoadType.Street);
            Assert.True(city.TryBuildSegment(curve, out int segment));

            var path = CitySimulation.RasterizeSegment(curve);
            foreach (var (rx, rz) in path.Skip(3).Take(path.Count - 6))
            {
                foreach (RoadConnections side in new[] { RoadConnections.North, RoadConnections.East,
                    RoadConnections.South, RoadConnections.West })
                {
                    var (dx, dz) = RoadGraph.Offset(side);
                    int frontX = rx + dx, frontZ = rz + dz;
                    int rearX = rx + dx * 2, rearZ = rz + dz * 2;
                    if (city.PlanResidentialZone(frontX, frontZ, rearX, rearZ, null, _plan, _issues) !=
                        2 * CitySimulation.ZoneCost || _plan.Count != 1) continue;
                    ZonedPlot plot = _plan[0];
                    Assert.Equal((frontX, frontZ), (plot.X, plot.Z));
                    Assert.True(city.TryPaintResidentialZone(frontX, frontZ, rearX, rearZ, null, _plan, _issues));
                    int road = city.BuildingAccessRoad(frontX, frontZ);
                    Assert.Equal(segment, city.SegmentAt(road / CitySimulation.GridSize, road % CitySimulation.GridSize));
                    Assert.Equal(ResidentialGrowthStatus.NoPowerSource, city.GetResidentialGrowthStatus(frontX, frontZ));
                    Assert.Equal(ResidentialGrowthStatus.NoPowerSource, city.GetResidentialGrowthStatus(rearX, rearZ));
                    return;
                }
            }
            Assert.Fail("No valid narrow residential lot along the curve on Continent.");
        }

        [Fact]
        public void UnattachedLandAndWaterHaveDifferentPlacementMessages()
        {
            var city = new CitySimulation();
            var (x, z) = WorldTerrain.Start;
            Assert.Equal(0, city.PlanResidentialZone(x, z, x, z, null, _plan, _issues));
            Assert.Equal(LotIssue.Road, Assert.Single(_issues).Value.Reason);
            var (wx, wz) = Enumerable.Range(0, CitySimulation.GridSize)
                .SelectMany(tx => Enumerable.Range(0, CitySimulation.GridSize).Select(tz => (tx, tz)))
                .First(p => !WorldTerrain.IsLand(p.tx, p.tz));
            Assert.Equal(0, city.PlanResidentialZone(wx, wz, wx, wz, null, _plan, _issues));
            Assert.Equal(LotIssue.Water, Assert.Single(_issues).Value.Reason);
        }

        [Fact]
        public void ContinentBrushAcceptsGentleRoadsideSlopeAndExplainsSteepAndOccupiedTiles()
        {
            WorldTerrain.Use(new MapSpec(MapStyle.Continent, 39359));
            var city = new CitySimulation { Sandbox = true };
            for (int x = 2; x < CitySimulation.GridSize - 2; x++)
            for (int z = 2; z < CitySimulation.GridSize - 2; z++)
            {
                if (!WorldTerrain.IsSlope(x, z) || !CitySimulation.IsBuildable(x, z, CellType.Residential) ||
                    !city.TrySetCell(x, z + 1, CellType.Road)) continue;

                Assert.Equal(1, city.ResidentialBuildDistance(x, z));
                Assert.Equal(CitySimulation.ZoneCost, city.PlanResidentialZone(x, z, x, z, null, _plan, _issues));
                Assert.Empty(_issues);
                Assert.True(city.TryPaintResidentialZone(x, z, x, z, null, _plan, _issues));
                Assert.Equal(0, city.PlanResidentialZone(x, z, x, z, null, _plan, _issues));
                Assert.Equal(LotIssue.Occupied, Assert.Single(_issues).Value.Reason);
                Assert.True(city.TryUndoBuild());

                for (int i = 0; i < 6 && CitySimulation.IsBuildable(x, z, CellType.Residential); i++)
                    Assert.True(city.TryTerraform(new[] { (x, z) }, TerrainTool.Raise));
                Assert.Equal(0, city.PlanResidentialZone(x, z, x, z, null, _plan, _issues));
                Assert.Equal(LotIssue.Slope, Assert.Single(_issues).Value.Reason);
                return;
            }
            Assert.Fail("The Continent test map has no buildable gentle slope beside a road.");
        }
    }
}
