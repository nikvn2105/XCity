using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class ExportChannelsTests : IDisposable
    {
        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Fact]
        public void FarmWarehouseExportsSurplusViaMapGateWhenConnectedToHighway()
        {
            var city = StarterCity();
            var street = BuildInterchange(city, out var powerTile, out var warehouseTile, out var farmTile, out var fieldTile);
            Assert.True(city.TryBuildRoad(street, RoadType.Street));

            Assert.True(city.TrySetCell(powerTile.X, powerTile.Z, CellType.PowerPlant, BuildingModel.DieselPlant));
            Assert.True(city.TrySetCell(warehouseTile.X, warehouseTile.Z, CellType.CivicService, BuildingModel.FarmWarehouse));
            Assert.True(city.TrySetCell(farmTile.X, farmTile.Z, CellType.CivicService, BuildingModel.VegetableFarm));
            int farmAnchor = CitySimulation.CellIndex(farmTile.X, farmTile.Z);
            Assert.True(city.TryAddFarmFields(farmAnchor, fieldTile.X, fieldTile.Z, fieldTile.X, fieldTile.Z, new List<int>()));

            city.Tick();

            int accepted = city.GetFarmReport(farmTile.X, farmTile.Z).Accepted;
            Assert.True(accepted > 0);
            int expectedExport = Math.Min(accepted, CitySimulation.FarmGateExportRate);
            Assert.Equal(expectedExport, city.FarmGateExports);
            Assert.Equal(expectedExport, city.GateExports);
            Assert.Equal(expectedExport * CitySimulation.FarmUnitIncome, city.LastBudget.FarmIncome);

            int warehouseAnchor = CitySimulation.CellIndex(warehouseTile.X, warehouseTile.Z);
            var report = city.GetFarmWarehouseReport(warehouseAnchor);
            Assert.Equal(expectedExport, report.ExportedGate);
            Assert.Equal(0, report.ExportedPort);
        }

        private static CitySimulation StarterCity()
        {
            WorldTerrain.Use(new MapSpec(MapStyle.Continent, 9));
            var city = new CitySimulation { Sandbox = true };
            Assert.True(city.TryGenerateStarterHighway());
            return city;
        }

        private static (int X, int Z)[] BuildInterchange(CitySimulation city,
            out (int X, int Z) powerTile, out (int X, int Z) warehouseTile, out (int X, int Z) farmTile, out (int X, int Z) fieldTile)
        {
            foreach (var road in city.Highways.Values)
            foreach (int cell in road.Tiles.Keys)
            {
                if (city.QuoteDiamond(cell / CitySimulation.GridSize, cell % CitySimulation.GridSize, out var plan) != DiamondQuote.Ready)
                    continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    var street = Enumerable.Range(6, 12).Select(offset => plan.CrossSection(side * offset)).ToArray();
                    if (!street.All(p => WorldTerrain.IsLand(p.X, p.Z) && !WorldTerrain.IsSlope(p.X, p.Z))) continue;
                    var pwr = (X: street[0].X + plan.Dx, Z: street[0].Z + plan.Dz);
                    var wh = (X: street[3].X + plan.Dx, Z: street[3].Z + plan.Dz);
                    var fm = (X: street[8].X + plan.Dx, Z: street[8].Z + plan.Dz);
                    var fld = (X: fm.X + plan.Dx, Z: fm.Z + plan.Dz);
                    if (!AllFlatLand(pwr, wh, fm, fld)) continue;
                    // Ensure 2-tile footprints around warehouse/farm are also flat land.
                    var whNext = (X: street[4].X + plan.Dx, Z: street[4].Z + plan.Dz);
                    var fmNext = (X: street[9].X + plan.Dx, Z: street[9].Z + plan.Dz);
                    if (!AllFlatLand(whNext, fmNext)) continue;
                    Assert.True(city.TryBuildDiamond(cell / CitySimulation.GridSize, cell % CitySimulation.GridSize));
                    powerTile = pwr;
                    warehouseTile = wh;
                    farmTile = fm;
                    fieldTile = fld;
                    return street;
                }
            }
            throw new InvalidOperationException("No suitable flat diamond interchange site found on starter highway.");
        }

        private static bool AllFlatLand(params (int X, int Z)[] tiles)
        {
            foreach (var (x, z) in tiles)
                if (!WorldTerrain.IsLand(x, z) || WorldTerrain.IsSlope(x, z)) return false;
            return true;
        }
    }
}
