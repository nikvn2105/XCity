using System;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class ManualPlacementTests : IDisposable
    {
        public ManualPlacementTests() => WorldTerrain.Use(MapSpec.Classic);
        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Fact]
        public void QuoteLeavesCityAloneAndConfirmedRotationSurvivesSaveAndUndo()
        {
            var city = new CitySimulation();
            var (x, z) = WorldTerrain.Start;
            int money = city.Money;
            Assert.Equal(LotIssue.None, city.QuoteManualPlacement(x, z, CellType.PowerPlant, BuildingModel.DieselPlant,
                2, out var lot, out int cost, out int facings));
            Assert.Equal(2, lot.QuarterTurns);
            Assert.Equal(15, facings);
            Assert.Equal(money, city.Money);
            Assert.Equal(CellType.Empty, city.GetCell(x, z).Type);
            Assert.False(city.CanUndoBuild);

            Assert.True(city.TryPlaceManualBuilding(x, z, CellType.PowerPlant, BuildingModel.DieselPlant, 2, false));
            Assert.Equal(money - cost, city.Money);
            var snapshot = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(snapshot);
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            Assert.True(CitySimulation.HasManualFacing(restored.GetCell(x, z)));
            Assert.Equal(2, restored.GetCell(x, z).LotTurns);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(money, city.Money);
            Assert.Equal(CellType.Empty, city.GetCell(x, z).Type);
        }

        [Fact]
        public void ChooseSecondStreetFrontForAnExistingBusStopTool()
        {
            var city = new CitySimulation();
            var (x, z) = WorldTerrain.Start;
            Assert.True(city.TrySetCell(x + 1, z, CellType.Road));
            Assert.True(city.TrySetCell(x, z + 1, CellType.Road));

            Assert.Equal(LotIssue.None, city.QuoteManualPlacement(x, z, CellType.CivicService, BuildingModel.BusStop,
                1, out var lot, out _, out int facings));
            Assert.Equal(3, facings);
            Assert.Equal(1, lot.QuarterTurns);
            Assert.True(city.TryPlaceManualBuilding(x, z, CellType.CivicService, BuildingModel.BusStop, 1, false));
            Assert.Equal(1, city.GetCell(x, z).LotTurns);
        }

        [Fact]
        public void AShopRequiresAnExistingRoadAndUsesItsFront()
        {
            var city = new CitySimulation();
            var (x, z) = WorldTerrain.Start;
            Assert.Equal(LotIssue.Road, city.QuoteManualPlacement(x, z, CellType.Commercial, BuildingModel.Market,
                -1, out _, out _, out _));
            Assert.True(city.TrySetCell(x - 1, z, CellType.Road));
            Assert.Equal(LotIssue.None, city.QuoteManualPlacement(x, z, CellType.Commercial, BuildingModel.Market,
                -1, out var lot, out _, out int facings));
            Assert.Equal(3, lot.QuarterTurns);
            Assert.Equal(8, facings);
            Assert.True(city.TryPlaceManualBuilding(x, z, CellType.Commercial, BuildingModel.Market, lot.QuarterTurns, false));
            Assert.Equal(3, city.GetCell(x, z).LotTurns);
        }

        [Fact]
        public void RevalidateAnOccupiedSiteBeforeCharging()
        {
            var city = new CitySimulation();
            var (x, z) = WorldTerrain.Start;
            Assert.True(city.TrySetCell(x, z, CellType.Road));
            int money = city.Money;
            Assert.Equal(LotIssue.Occupied, city.QuoteManualPlacement(x, z, CellType.PowerPlant, BuildingModel.DieselPlant,
                2, out _, out _, out _));
            Assert.False(city.TryPlaceManualBuilding(x, z, CellType.PowerPlant, BuildingModel.DieselPlant, 2, false));
            Assert.Equal(money, city.Money);
            Assert.Equal(CellType.Road, city.GetCell(x, z).Type);
        }
    }
}
