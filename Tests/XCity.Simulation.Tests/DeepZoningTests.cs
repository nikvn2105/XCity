using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class DeepZoningTests : IDisposable
    {
        private readonly List<ZonedPlot> _plan = new List<ZonedPlot>();

        public DeepZoningTests() => WorldTerrain.Use(MapSpec.Classic);
        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Fact]
        public void AFrontagePlotDevelopsWithoutChangingItsBakedPosition()
        {
            var (x, z) = FindWaterfront();
            var city = new CitySimulation();
            Assert.True(city.TryApplyBuild(Enumerable.Range(0, 7).Select(i => (x, z + i)), CellType.Road));
            Assert.True(city.TrySetCell(x + 1, z + 1, CellType.PowerPlant));
            Assert.True(city.TrySetCell(x + 1, z, CellType.CivicService, BuildingModel.WaterPump));
            Assert.True(city.TryPaintFrontageZone(x - 1, z + 3, x - 1, z + 3, CellType.Residential, 1,
                Density.Low, _plan, new Dictionary<int, ResidentialBrushIssue>()));
            ZonedPlot plot = Assert.Single(_plan);
            for (int i = 0; i < 150 && city.GetCell(plot.X, plot.Z).Level == 0; i++) city.Tick();
            Assert.Equal(ZoneStatus.Developed, city.GetZoneStatus(plot.X, plot.Z));
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var restored));
            Assert.Equal(ZoneStatus.Developed, restored.GetZoneStatus(plot.X, plot.Z));
            Assert.Equal(plot.Frontage, restored.GetCell(plot.X, plot.Z).Roadside);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        public void QuoteAndPaintShareTheFootprintsAndUndoTheWholeStroke(int depth)
        {
            var (x, z) = WorldTerrain.Start;
            var city = new CitySimulation();
            Assert.True(city.TryApplyBuild(Enumerable.Range(0, 7).Select(i => (x - 1, z + i)), CellType.Road));
            int price = city.PlanDeepZone(x + depth - 1, z + 6, x, z, CellType.Commercial, depth, _plan);
            Assert.Contains(_plan, plot => plot.Lot.Width == depth);
            Assert.Equal(_plan.Sum(p => p.Lot.Width * p.Lot.Depth) * CitySimulation.ZoneCost, price);
            if (depth == 1) Assert.Equal(7, _plan.Count);
            Assert.All(_plan, plot => Assert.Equal(3, plot.Lot.QuarterTurns));
            int before = city.Money;
            var quote = _plan.Select(plot => (plot.X, plot.Z, plot.Lot.Width)).ToArray();
            Assert.True(city.TryPaintDeepZone(x, z, x + depth - 1, z + 6, CellType.Commercial, depth, _plan));
            Assert.Equal(quote, _plan.Select(plot => (plot.X, plot.Z, plot.Lot.Width)));
            Assert.Equal(before - price, city.Money);
            Assert.Equal(0, city.Jobs);
            foreach (ZonedPlot lot in _plan)
            {
                int anchor = CitySimulation.CellIndex(lot.X, lot.Z);
                for (int tx = lot.Lot.MinX; tx <= lot.Lot.MaxX; tx++)
                for (int tz = lot.Lot.MinZ; tz <= lot.Lot.MaxZ; tz++)
                    Assert.Equal(anchor, city.BuildingAnchorIndex(tx, tz));
                Assert.Equal(ZoneStatus.NeedsPower, city.GetZoneStatus(lot.X, lot.Z));
            }

            Assert.True(city.TryUndoBuild());
            Assert.Equal(before, city.Money);
            Assert.All(quote, plot => Assert.Equal(CellType.Empty, city.GetCell(plot.X, plot.Z).Type));
        }

        [Fact]
        public void CannotZoneThroughAnExistingBuildingOrWithoutPaintedFrontage()
        {
            var (x, z) = WorldTerrain.Start;
            var city = new CitySimulation();
            Assert.True(city.TrySetCell(x - 1, z, CellType.Road));
            Assert.True(city.TrySetCell(x - 1, z + 1, CellType.Road));
            Assert.True(city.TrySetCell(x + 1, z, CellType.PowerPlant));
            Assert.Equal(0, city.PlanDeepZone(x + 1, z, x + 3, z + 2, CellType.Industrial, 4, _plan));
            Assert.Equal(CitySimulation.ZoneCost * 5, city.PlanDeepZone(x, z, x + 2, z + 2, CellType.Industrial, 4, _plan));
            Assert.Contains(_plan, plot => plot.Lot.Width == 1);
            Assert.Contains(_plan, plot => plot.Lot.Width == 2);
            Assert.All(_plan, plot => Assert.True(plot.Lot.MaxX < x + 1 || plot.Lot.MinZ > z));
        }

        [Theory]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        public void PaintedIndustrialLotKeepsItsAutomaticStyleThroughGrowthAndSave(int size)
        {
            const CellType type = CellType.Industrial;
            var (x, z) = FindWaterfront();
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 7).Select(i => (x, z + i)), RoadType.Street));
            Assert.True(city.TrySetCell(x + 1, z + 1, CellType.PowerPlant));
            Assert.True(city.TrySetCell(x + 1, z, CellType.CivicService, BuildingModel.WaterPump));
            Assert.True(city.TryPaintDeepZone(x - size, z + 2, x - 1, z + size + 1, type, size, _plan));
            ZonedPlot plot = Assert.Single(_plan);
            byte style = city.GetCell(plot.X, plot.Z).Style;
            Assert.InRange(BuildingStyleCatalog.ZoneLotChoice(type, size, style),
                1, BuildingStyleCatalog.ZoneLotStyleCount(type, size));
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out city));
            for (int i = 0; i < 150 && city.GetCell(plot.X, plot.Z).Level == 0; i++) city.Tick();
            Assert.Equal(ZoneStatus.Developed, city.GetZoneStatus(plot.X, plot.Z));
            Assert.Equal(style, city.GetCell(plot.X, plot.Z).Style);
        }

        [Fact]
        public void ConstructionWaitsForWaterResumesAfterReloadAndUsesOneFrontage()
        {
            var (x, z) = FindWaterfront();
            var city = new CitySimulation();
            Assert.True(city.TryApplyBuild(Enumerable.Range(0, 7).Select(i => (x, z + i)), CellType.Road));
            Assert.True(city.TrySetCell(x + 1, z + 1, CellType.PowerPlant));
            Assert.True(city.TryPaintDeepZone(x - 4, z + 2, x - 1, z + 5, CellType.Residential, 4, _plan));
            ZonedPlot plot = Assert.Single(_plan);
            Assert.Equal(4, plot.Lot.Width);
            Assert.Equal(0, city.Population);
            Assert.Equal(ZoneStatus.NeedsWater, city.GetZoneStatus(x - 4, z + 4));
            Assert.Equal(ResidentialGrowthStatus.NeedsWater, city.GetResidentialGrowthStatus(x - 4, z + 4));
            for (int i = 0; i < 30; i++) city.Tick();
            Assert.Equal(0, city.GetCell(plot.X, plot.Z).ZoneConstruction);

            Assert.True(city.TrySetCell(x + 1, z, CellType.CivicService, BuildingModel.WaterPump));
            Assert.Equal(ResidentialGrowthStatus.Ready, city.GetResidentialGrowthStatus(plot.X, plot.Z));
            for (int i = 0; i < 100 && city.GetZoneStatus(plot.X, plot.Z) != ZoneStatus.UnderConstruction; i++) city.Tick();
            Assert.Equal(ZoneStatus.UnderConstruction, city.GetZoneStatus(x - 4, z + 4));
            Assert.Equal(ResidentialGrowthStatus.Building, city.GetResidentialGrowthStatus(x - 4, z + 4));
            Assert.Equal(0, city.Population);
            Assert.Equal(1, city.GetCell(plot.X, plot.Z).ZoneConstruction);

            Assert.True(city.TrySetCell(x + 1, z, CellType.Empty));
            for (int i = 0; i < 10; i++) city.Tick();
            Assert.Equal(1, city.GetCell(plot.X, plot.Z).ZoneConstruction);
            Assert.Equal(ZoneStatus.NeedsWater, city.GetZoneStatus(plot.X, plot.Z));
            Assert.Equal(ResidentialGrowthStatus.NeedsWater, city.GetResidentialGrowthStatus(plot.X, plot.Z));
            Assert.True(city.TryUndoBuild());

            var json = new JsonSerializerOptions { IncludeFields = true };
            CitySnapshot snapshot = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), json), json);
            Assert.Equal(CitySimulation.CurrentSchemaVersion, snapshot.schemaVersion);
            Assert.True(CitySimulation.TryRestore(snapshot, out CitySimulation restored));
            Assert.Equal(ZoneStatus.UnderConstruction, restored.GetZoneStatus(x - 4, z + 4));
            Assert.Equal(0, restored.Population);
            int road = CitySimulation.CellIndex(x, z + 2);
            Assert.Equal(road, restored.BuildingAccessRoad(plot.X, plot.Z));
            for (int i = 0; i < CitySimulation.ZoneConstructionDuration; i++) restored.Tick();
            CityCell result = restored.GetCell(plot.X, plot.Z);
            Assert.Equal(ZoneStatus.Developed, restored.GetZoneStatus(x - 4, z + 4));
            Assert.Equal((int)plot.Density + 1, result.Level);
            Assert.Equal((0, 633), restored.HousingAt(plot.X, plot.Z));
            Assert.Equal(0, restored.Population);
            Assert.True(restored.TrySetCell(x - 4, z + 4, CellType.Empty));
            Assert.Equal(0, restored.Population);
            Assert.True(restored.TryUndoBuild());
            Assert.Equal(result.Level, restored.GetCell(plot.X, plot.Z).Level);
        }

        [Fact]
        public void ResidentialBrushKeepsANarrowLotThroughConstructionAndSave()
        {
            var (x, z) = FindWaterfront();
            var city = new CitySimulation();
            Assert.True(city.TryApplyBuild(Enumerable.Range(0, 7).Select(i => (x, z + i)), CellType.Road));
            Assert.True(city.TrySetCell(x + 1, z + 1, CellType.PowerPlant));
            Assert.True(city.TrySetCell(x + 1, z, CellType.CivicService, BuildingModel.WaterPump));
            var issues = new Dictionary<int, ResidentialBrushIssue>();
            Assert.True(city.TryPaintResidentialZone(x - 1, z + 2, x - 2, z + 2, Density.Medium, _plan, issues));
            Assert.Empty(issues);
            ZonedPlot plot = Assert.Single(_plan);
            for (int i = 0; i < 100 && city.GetCell(plot.X, plot.Z).Level == 0; i++) city.Tick();

            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out CitySimulation loaded));
            CityCell home = loaded.GetCell(plot.X, plot.Z);
            Assert.Equal(ZoneStatus.Developed, loaded.GetZoneStatus(x - 2, z + 2));
            Assert.Equal(ResidentialGrowthStatus.None, loaded.GetResidentialGrowthStatus(x - 2, z + 2));
            Assert.Equal((1, 2, 2), ((int)home.LotWidth, (int)home.LotDepth, home.Level));
            Assert.Equal((0, 52), loaded.HousingAt(plot.X, plot.Z));
            Assert.Equal(0, loaded.Population);
        }

        [Fact]
        public void WithUtilitiesButNoDemandAPlotStaysVacant()
        {
            var (x, z) = FindWaterfront();
            var city = new CitySimulation();
            Assert.True(city.TryApplyBuild(Enumerable.Range(0, 7).Select(i => (x, z + i)), CellType.Road));
            Assert.True(city.TrySetCell(x + 1, z + 1, CellType.PowerPlant));
            Assert.True(city.TrySetCell(x + 1, z, CellType.CivicService, BuildingModel.WaterPump));
            Assert.True(city.TryPaintDeepZone(x - 2, z + 2, x - 1, z + 3, CellType.Residential, 2, _plan));
            ZonedPlot plot = Assert.Single(_plan);
            city.SetTaxRate(TaxZone.Residential, CitySimulation.MaxTaxRate);
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out city));
            Assert.True(city.ResidentialDemand <= 0);
            for (int i = 0; i < 35; i++) city.Tick();
            Assert.Equal(ZoneStatus.WaitingForDevelopment, city.GetZoneStatus(plot.X, plot.Z));
            Assert.Equal(ResidentialGrowthStatus.WaitingForDemand, city.GetResidentialGrowthStatus(plot.X, plot.Z));
            Assert.Equal(0, city.Population);
        }

        [Fact]
        public void InsufficientBudgetRejectsTheWholeBrush()
        {
            var (x, z) = WorldTerrain.Start;
            var city = new CitySimulation();
            Assert.True(city.TrySetCell(x - 1, z, CellType.Road));
            CitySnapshot snapshot = city.CreateSnapshot();
            snapshot.schemaVersion = 33;
            snapshot.money = CitySimulation.ZoneCost - 1;
            Assert.True(CitySimulation.TryRestore(snapshot, out city));
            Assert.False(city.TryPaintDeepZone(x, z, x + 1, z + 1, CellType.Industrial, 4, _plan));
            Assert.Equal(snapshot.money, city.Money);
            Assert.Equal(CellType.Empty, city.GetCell(x, z).Type);
        }

        private static (int X, int Z) FindWaterfront()
        {
            for (int x = 5; x < CitySimulation.GridSize - 2; x++)
            for (int z = 0; z < CitySimulation.GridSize - 7; z++)
            {
                if (WorldTerrain.IsLand(x + 2, z)) continue;
                bool fits = true;
                for (int tx = x - 4; tx <= x + 1 && fits; tx++)
                for (int dz = 0; dz < 7 && fits; dz++)
                    fits = CitySimulation.IsBuildable(tx, z + dz) && !WorldTerrain.IsSlope(tx, z + dz);
                if (fits) return (x, z);
            }
            throw new InvalidOperationException("No waterfront for a deep zoning test.");
        }
    }
}
