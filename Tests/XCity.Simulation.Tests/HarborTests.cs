using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class HarborTests : IDisposable
    {
        public HarborTests() => WorldTerrain.Use(MapSpec.Classic);
        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Theory]
        [InlineData(40)]
        [InlineData(CitySimulation.CurrentSchemaVersion)]
        public void CargoPortFacesSeaAndRoundTripsItsFootprintAndManifest(int schema)
        {
            var city = new CitySimulation { Sandbox = true };
            var site = PlacePort(city, BuildingModel.CargoPort, mustFitSuper: true);
            int anchor = CitySimulation.CellIndex(site.X, site.Z);
            BuildingLot lot = city.GetBuildingLot(site.X, site.Z);
            Assert.Equal(site.Turns, lot.QuarterTurns);
            Assert.Equal(12, lot.Width * lot.Depth);
            Assert.True(city.PortAcceptsSuperShip(anchor));
            Assert.Equal(site.Road, city.BuildingAccessRoad(site.X, site.Z));
            HarborWater water = city.PortWater(site.X, site.Z, BuildingModel.CargoPort, site.Turns, true);
            Assert.Equal(27, (water.MaxX - water.MinX + 1) * (water.MaxZ - water.MinZ + 1));
            Assert.All(city.MarinePorts, i => Assert.Equal(anchor, i));

            var snapshot = city.CreateSnapshot();
            snapshot.schemaVersion = schema;
            snapshot.harborManifests = new[] { new SavedHarborManifest { anchor = anchor, remaining = 8 } };
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            Assert.Equal(8, loaded.GetHarborManifest(anchor).Remaining);
            Assert.Equal(BuildingModel.CargoPort, loaded.GetCell(site.X, site.Z).Model);
            Assert.Equal(site.Turns, loaded.GetBuildingLot(site.X, site.Z).QuarterTurns);
            Assert.Equal(anchor, loaded.BuildingAnchorIndex(lot.MinX, lot.MinZ));
            Assert.True(loaded.TrySetCell(lot.MinX, lot.MinZ, CellType.Empty));
            Assert.Empty(loaded.MarinePorts);
            Assert.True(loaded.TryUndoBuild());
            Assert.Equal(BuildingModel.CargoPort, loaded.GetCell(site.X, site.Z).Model);
        }

        [Theory]
        [InlineData(CellType.Industrial)]
        [InlineData(CellType.Commercial)]
        public void CargoPortMovesOnlyTwentyFourUnitsAndReportsWaitingCargo(CellType customer)
        {
            const int streetLength = 17;
            var city = new CitySimulation { Sandbox = true };
            var site = PlacePort(city, BuildingModel.CargoPort, mustFitSuper: true,
                acceptRoad: (rx, rz, dx, dz) =>
                {
                    for (int i = 1; i <= streetLength; i++)
                    for (int side = -1; side <= 1; side++)
                        if (!CitySimulation.IsBuildable(rx - dx * i + dz * side, rz - dz * i - dx * side,
                            side == 0 ? CellType.Road : customer)) return false;
                    return true;
                });

            int anchor = CitySimulation.CellIndex(site.X, site.Z);
            var (dx, dz) = CitySimulation.PortFacing(site.Turns);
            int rx = site.Road / CitySimulation.GridSize, rz = site.Road % CitySimulation.GridSize;
            var snapshot = city.CreateSnapshot();
            var added = new SortedDictionary<int, CityCell>();
            for (int i = 0; i < snapshot.cells.Length; i++) added.Add(snapshot.cellIndices[i], snapshot.cells[i]);
            for (int i = 1; i <= streetLength; i++)
            for (int side = -1; side <= 1; side++)
            {
                int tile = CitySimulation.CellIndex(rx - dx * i + dz * side, rz - dz * i - dx * side);
                added.Add(tile, side == 0 ? NetworkTests.Road : new CityCell { Type = customer, Level = 1, Height = 4f });
            }
            snapshot.cellIndices = added.Keys.ToArray();
            snapshot.cells = added.Values.ToArray();
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            HarborTrade trade = loaded.GetHarborTrade(anchor);
            Assert.Equal(customer == CellType.Commercial ? 24 : 0, trade.Imported);
            Assert.Equal(customer == CellType.Industrial ? 24 : 0, trade.Exported);
            Assert.Equal(10, loaded.GetHarborWaiting(anchor));
            loaded.Tick();
            Assert.Equal(8, loaded.GetHarborManifest(anchor).Remaining);
            loaded.Tick();
            Assert.Equal(0, loaded.GetHarborManifest(anchor).Remaining);
        }

        [Fact]
        public void SharedHandlingLimitCarriesAnUnfinishedSuperVisit()
        {
            HarborManifest first = CitySimulation.PlanHarborManifest(24, 8, true, 0);
            Assert.Equal(2, first.SuperVisits);
            Assert.Equal(8, first.Remaining);
            HarborManifest second = CitySimulation.PlanHarborManifest(24, 0, true, first.Remaining);
            Assert.Equal(2, second.SuperVisits);
            Assert.Equal(0, second.Remaining);
            HarborManifest standard = CitySimulation.PlanHarborManifest(24, 8, false, 0);
            Assert.Equal(3, standard.StandardVisits);
            Assert.Equal(0, standard.SuperVisits);
            Assert.Equal(0, standard.Remaining);
        }

        [Theory]
        [InlineData(40)]
        [InlineData(CitySimulation.CurrentSchemaVersion)]
        public void FerryRouteStoresTerminalsAndPausesWithoutRoadAccess(int schema)
        {
            var city = new CitySimulation { Sandbox = true };
            var first = PlacePort(city, BuildingModel.FerryTerminal);
            var second = PlacePort(city, BuildingModel.FerryTerminal, near: (first.X, first.Z));
            int a = CitySimulation.CellIndex(first.X, first.Z), b = CitySimulation.CellIndex(second.X, second.Z);
            Assert.False(city.TryCreateFerryRoute(a, a));
            Assert.True(city.TryCreateFerryRoute(a, b));
            Assert.False(city.TryCreateFerryRoute(b, a));
            FerryRoute route = Assert.Single(city.FerryRoutes);
            Assert.All(route.Path, tile => Assert.True(city.IsSeaNavigationCell(tile / CitySimulation.GridSize, tile % CitySimulation.GridSize)));
            Assert.True(city.TrySetCell(first.Road / CitySimulation.GridSize, first.Road % CitySimulation.GridSize, CellType.Empty));
            Assert.Null(Assert.Single(city.FerryRoutes).Path);
            Assert.True(city.TryUndoBuild());
            Assert.NotNull(Assert.Single(city.FerryRoutes).Path);
            var snapshot = city.CreateSnapshot();
            snapshot.schemaVersion = schema;
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            route = Assert.Single(loaded.FerryRoutes);
            Assert.Equal(a, route.A);
            Assert.Equal(b, route.B);
            Assert.NotNull(route.Path);
            Assert.True(loaded.TryRemoveFerryRoute(route));
            Assert.Empty(loaded.FerryRoutes);
        }

        [Fact]
        public void FerryCarriesPassengersAndAccountsForFaresAndOperatingCost()
        {
            var city = new CitySimulation { Sandbox = true };
            var first = PlacePort(city, BuildingModel.FerryTerminal);
            var second = PlacePort(city, BuildingModel.FerryTerminal, near: (first.X, first.Z));
            int a = CitySimulation.CellIndex(first.X, first.Z), b = CitySimulation.CellIndex(second.X, second.Z);
            Assert.True(city.TryCreateFerryRoute(a, b));
            var snapshot = city.CreateSnapshot();
            var cells = new SortedDictionary<int, CityCell>();
            for (int i = 0; i < snapshot.cells.Length; i++) cells.Add(snapshot.cellIndices[i], snapshot.cells[i]);
            AddNear(first, NetworkTests.Apartment(3));
            AddNear(second, new CityCell { Type = CellType.Commercial, Model = BuildingModel.Market, Level = 1, Height = 4f });
            snapshot.cellIndices = cells.Keys.ToArray();
            snapshot.cells = cells.Values.ToArray();
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            loaded.Tick();
            FerryRoute line = Assert.Single(loaded.FerryRoutes);
            Assert.InRange(line.Riders, 1, CitySimulation.FerryCapacity);
            Assert.Equal(line.Riders, loaded.LastBudget.FerryFares);
            Assert.Equal(10, loaded.LastBudget.FerryOperations);
            Assert.Equal(loaded.LastBudget.Income - loaded.LastBudget.Spending, loaded.LastNetIncome);

            void AddNear((int X, int Z, int Road, int Turns) port, CityCell cell)
            {
                var (dx, dz) = CitySimulation.PortFacing(port.Turns);
                for (int depth = 3; depth <= 5; depth++)
                for (int along = 0; along <= 2; along++)
                {
                    int x = port.X - depth * dx + along * dz, z = port.Z - depth * dz - along * dx;
                    if (depth + along > 6 || !CitySimulation.IsBuildable(x, z, cell.Type)) continue;
                    if (cells.TryAdd(CitySimulation.CellIndex(x, z), cell)) return;
                }
                throw new InvalidOperationException("No room for the ferry passenger fixture.");
            }
        }

        [Theory]
        [InlineData(38)]
        [InlineData(39)]
        public void InlandPortNeedsWaterAndOlderSchemasLoad(int schema)
        {
            var city = new CitySimulation { Sandbox = true };
            var (x, z) = WorldTerrain.Start;
            Assert.Equal(LotIssue.HarborBerth,
                city.QuoteBuildingLot(x, z, CellType.CivicService, BuildingModel.CargoPort,
                    BuildingCatalog.Footprint(BuildingModel.CargoPort), out _, out _));
            var snapshot = city.CreateSnapshot();
            snapshot.schemaVersion = schema;
            Assert.True(CitySimulation.TryRestore(snapshot, out var old));
            Assert.Empty(old.MarinePorts);
            Assert.Empty(old.FerryRoutes);
        }

        private static (int X, int Z, int Road, int Turns) PlacePort(CitySimulation city, BuildingModel model,
            bool mustFitSuper = false, (int X, int Z)? near = null, Func<int, int, int, int, bool> acceptRoad = null)
        {
            BuildingFootprint size = BuildingCatalog.Footprint(model);
            for (int x = 8; x < CitySimulation.GridSize - 8; x++)
            for (int z = 8; z < CitySimulation.GridSize - 8; z++)
            {
                if (near is { } origin && (Math.Abs(x - origin.X) + Math.Abs(z - origin.Z) is < 16 or > 70)) continue;
                if (!WorldTerrain.IsLand(x, z) || city.GetCell(x, z).Type != CellType.Empty) continue;
                for (int turns = 0; turns < 4; turns++)
                {
                    var (dx, dz) = CitySimulation.PortFacing(turns);
                    if (WorldTerrain.WaterKind(x + dx, z + dz) != WaterKind.Sea ||
                        !city.TryPortApproach(x, z, model, turns, mustFitSuper, out _, out _)) continue;
                    int rx = x - dx * size.Depth + dz, rz = z - dz * size.Depth - dx;
                    if (acceptRoad?.Invoke(rx, rz, dx, dz) == false || !city.TrySetCell(rx, rz, CellType.Road)) continue;
                    LotIssue issue = city.QuoteBuildingLot(x, z, CellType.CivicService, model, size, out BuildingLot lot, out _);
                    if (issue == LotIssue.None && lot.QuarterTurns == turns)
                    {
                        Assert.True(city.TrySetCell(x, z, CellType.CivicService, model));
                        return (x, z, CitySimulation.CellIndex(rx, rz), turns);
                    }
                    Assert.True(city.TryUndoBuild());
                }
            }
            throw new InvalidOperationException("The classic map needs a usable waterfront site.");
        }
    }
}
