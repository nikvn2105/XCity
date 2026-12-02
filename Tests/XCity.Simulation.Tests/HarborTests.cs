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
        [InlineData(MapStyle.Continent, 9)]
        [InlineData(MapStyle.Islands, 17)]
        [InlineData(MapStyle.RiverDelta, 42)]
        [InlineData(MapStyle.CoastalBay, -715)]
        [InlineData(MapStyle.HighlandValley, 294)]
        public void SeededBeachesHaveAtLeastTenSolidTilesInlandAndRoomAlongTheCoast(MapStyle style, int seed)
        {
            var map = new MapSpec(style, seed, wideBeaches: true);
            WorldTerrain.Use(map);
            var city = new CitySimulation { Sandbox = true };
            var port = PlacePort(city, BuildingModel.CargoPort, mustFitSuper: true,
                acceptRoad: (x, z, _, _) => WorldTerrain.SurfaceY(x, z) >= WorldTerrain.TerraceStep);
            Assert.Equal(0, WorldTerrain.SandCoverage(port.X, port.Z));

            const int size = CitySimulation.GridSize;
            var rows = new HashSet<(int X, int Z, int Facing)>();
            int deepRows = 0;
            for (int x = 1; x < size - 1; x++)
            for (int z = 1; z < size - 1; z++)
            {
                if (!WorldTerrain.IsLand(x, z) || WorldTerrain.SandCoverage(x, z) != 255) continue;
                for (int facing = 0; facing < 4; facing++)
                {
                    var (dx, dz) = CitySimulation.PortFacing(facing);
                    if (WorldTerrain.WaterKind(x + dx, z + dz) != WaterKind.Sea) continue;
                    if (!Enumerable.Range(0, 10).All(i => WorldTerrain.IsLand(x - dx * i, z - dz * i) &&
                        WorldTerrain.SandCoverage(x - dx * i, z - dz * i) == 255)) continue;
                    rows.Add((x, z, facing));
                    if (WorldTerrain.SandCoverage(x - dx * 10, z - dz * 10) == 255) deepRows++;
                }
            }
            Assert.True(rows.Count >= 20);
            Assert.True(rows.Any(row => ConnectedShoreRows(row) >= 20), "needs at least 20 connected wide rows");
            Assert.True(deepRows > 0, "some rows should extend beyond the minimum inland width");

            var save = city.CreateSnapshot();
            Assert.True(save.wideBeaches);
            var sample = rows.First();
            WorldTerrain.Use(new MapSpec(style, seed, coastalProfiles: true));
            Assert.Equal(0, WorldTerrain.SandCoverage(sample.X, sample.Z));
            Assert.True(CitySimulation.TryRestore(save, out var restored));
            Assert.Equal(map, restored.Map);
            Assert.Equal(255, WorldTerrain.SandCoverage(sample.X, sample.Z));
            Assert.True(restored.PortAcceptsSuperShip(CitySimulation.CellIndex(port.X, port.Z)));

            int ConnectedShoreRows((int X, int Z, int Facing) start)
            {
                var (dx, dz) = CitySimulation.PortFacing(start.Facing);
                var frontier = new HashSet<(int X, int Z)> { (start.X, start.Z) };
                int length = 1;
                for (; frontier.Count != 0 && length < 20; length++)
                {
                    var next = new HashSet<(int X, int Z)>();
                    foreach (var (x, z) in frontier)
                    for (int offset = -2; offset <= 2; offset++)
                    {
                        var row = (X: x + dz + dx * offset, Z: z - dx + dz * offset);
                        if (rows.Contains((row.X, row.Z, start.Facing))) next.Add(row);
                    }
                    if (next.Count == 0) break;
                    frontier = next;
                }
                return length;
            }
        }

        [Theory]
        [InlineData(MapStyle.Continent, 9)]
        [InlineData(MapStyle.Islands, 17)]
        [InlineData(MapStyle.RiverDelta, 42)]
        [InlineData(MapStyle.CoastalBay, -715)]
        [InlineData(MapStyle.HighlandValley, 294)]
        public void GeneratedCoastHasGentleBeachesAndAnElevatedCargoPort(MapStyle style, int seed)
        {
            var map = new MapSpec(style, seed, coastalProfiles: true);
            WorldTerrain.Use(map);
            var city = new CitySimulation { Sandbox = true };
            var port = PlacePort(city, BuildingModel.CargoPort, mustFitSuper: true,
                acceptRoad: (x, z, dx, dz) => WorldTerrain.SurfaceY(x, z) >= WorldTerrain.TerraceStep &&
                    WorldTerrain.SurfaceY(x + dx * 3 - dz, z + dz * 3 + dx) >= WorldTerrain.TerraceStep);
            Assert.True(WorldTerrain.SurfaceY(port.X, port.Z) >= WorldTerrain.TerraceStep);
            Assert.True(city.PortAcceptsSuperShip(CitySimulation.CellIndex(port.X, port.Z)));

            const int size = CitySimulation.GridSize;
            int beach = 0;
            for (int x = 1; x < size - 1; x++)
            for (int z = 1; z < size - 1; z++)
            {
                if (!WorldTerrain.IsLand(x, z) || WorldTerrain.WaterKind(x + 1, z) != WaterKind.Sea ||
                    WorldTerrain.HasPortDepth(x + 1, z)) continue;
                var surface = WorldTerrain.GetSurface(x, z);
                if (surface.Sample(1f, .5f) >= -.3f) continue;
                Assert.False(city.TryPortApproach(x, z, BuildingModel.CargoPort, 1, false, out _, out _));
                Assert.InRange(surface.Sample(1f, .5f), BridgeProfile.WaterSurface, -.3f);
                beach++;
            }
            Assert.True(beach > 20);

            var save = city.CreateSnapshot();
            Assert.True(save.coastalProfiles);
            WorldTerrain.Use(new MapSpec(style, seed));
            Assert.False(WorldTerrain.Current.CoastalProfiles);
            Assert.True(CitySimulation.TryRestore(save, out var loaded));
            Assert.Equal(map, loaded.Map);
            Assert.Equal(BuildingModel.CargoPort, loaded.GetCell(port.X, port.Z).Model);
            Assert.True(loaded.PortAcceptsSuperShip(CitySimulation.CellIndex(port.X, port.Z)));
        }

        [Fact]
        public void LegacySeededSaveKeepsItsShorelineAndPortRules()
        {
            var original = new MapSpec(MapStyle.RiverDelta, 42);
            WorldTerrain.Use(original);
            var city = new CitySimulation { Sandbox = true };
            var port = PlacePort(city, BuildingModel.CargoPort);
            float elevation = WorldTerrain.SurfaceY(port.X, port.Z);
            var snapshot = city.CreateSnapshot();
            snapshot.schemaVersion = CitySimulation.RoadsideStationSchemaVersion;

            WorldTerrain.Use(new MapSpec(original.Style, original.Seed, coastalProfiles: true));
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            Assert.Equal(original, loaded.Map);
            Assert.Equal(elevation, WorldTerrain.SurfaceY(port.X, port.Z));
            Assert.Equal(BuildingModel.CargoPort, loaded.GetCell(port.X, port.Z).Model);
            Assert.True(loaded.TryPortApproach(port.X, port.Z, BuildingModel.CargoPort, port.Turns, false, out _, out _));
        }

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

        [Fact]
        public void PortYardsExpandBySharedEdgeAndKeepStockAndGateOnLoad()
        {
            var city = new CitySimulation { Sandbox = true };
            var site = PlacePort(city, BuildingModel.CargoPort, acceptRoad: FlatCargoSite);
            int port = CitySimulation.CellIndex(site.X, site.Z);
            var first = RectAnchor(site.Road, site.Turns, 1, 0, 3);
            var second = RectAnchor(site.Road, site.Turns, 1, 3, 3);
            Assert.False(city.TryBuildPortYard(second.X, second.Z, port));
            Assert.True(city.TryBuildPortYard(first.X, first.Z, port));
            Assert.Equal((0, 0, 32), city.PortYardInventory(port));
            Assert.True(city.TryBuildPortYard(second.X, second.Z, port));
            Assert.True(city.TryPortForkliftYard(port, out int forkliftYard, out int staging, out int entrance));
            Assert.Equal(CitySimulation.CellIndex(first.X, first.Z), forkliftYard);
            Assert.Equal(port, city.BuildingAnchorIndex(entrance / CitySimulation.GridSize, entrance % CitySimulation.GridSize));
            Assert.Equal(port + 1, city.GetCell(staging / CitySimulation.GridSize, staging % CitySimulation.GridSize).PortOwner);
            Assert.Equal(1, System.Math.Abs(staging / CitySimulation.GridSize - entrance / CitySimulation.GridSize) +
                System.Math.Abs(staging % CitySimulation.GridSize - entrance % CitySimulation.GridSize));
            Assert.False(city.TrySetCell(first.X + 1, first.Z + 1, CellType.Empty));
            Assert.False(city.TrySetCell(site.X, site.Z, CellType.Empty));

            var (gx, gz) = Inland(site.Road, site.Turns, 4, 1);
            Assert.True(city.TrySetCell(gx, gz, CellType.Road));
            Assert.True(city.TrySetCell(site.Road / CitySimulation.GridSize, site.Road % CitySimulation.GridSize, CellType.Empty));
            Assert.Equal(CitySimulation.CellIndex(gx, gz), city.CargoPortRoad(port));
            var snapshot = city.CreateSnapshot();
            snapshot.portYardStock = new[] { new PortYardStock { port = port, imports = 32, exports = 1 } };
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            Assert.Equal((32, 1, 64), loaded.PortYardInventory(port));
            Assert.True(loaded.TryPortTruckDrop(port, CitySimulation.CellIndex(gx, gz), out var slot));
            int sx = slot.Cell / CitySimulation.GridSize, sz = slot.Cell % CitySimulation.GridSize;
            CityCell drop = loaded.GetCell(sx, sz);
            int visibleContainers = loaded.PortYardTileContainers(sx, sz, drop);
            Assert.Equal(slot.Layer + 1, visibleContainers);
            loaded.ShowPortTruckUnloading(port, true);
            Assert.Equal(visibleContainers - 1, loaded.PortYardTileContainers(sx, sz, drop));
            Assert.Equal((32, 1, 64), loaded.PortYardInventory(port));
            loaded.ShowPortTruckUnloading(port, false);
            Assert.Equal(visibleContainers, loaded.PortYardTileContainers(sx, sz, drop));
            Assert.Equal(CitySimulation.CellIndex(gx, gz), loaded.CargoPortRoad(port));
            Assert.False(loaded.TrySetCell(second.X, second.Z, CellType.Empty));
            snapshot.portYardStock[0].imports = 64;
            Assert.False(CitySimulation.TryRestore(snapshot, out _));
        }

        [Fact]
        public void PortImportsCrossTheTwoRailYardsWhenRoadNetworksAreSeparate()
        {
            var city = new CitySimulation { Sandbox = true };
            var site = PlacePort(city, BuildingModel.CargoPort, acceptRoad: FlatCargoSite);
            int port = CitySimulation.CellIndex(site.X, site.Z);
            var yard = RectAnchor(site.Road, site.Turns, 1, 0, 3);
            Assert.True(city.TryBuildPortYard(yard.X, yard.Z, port));

            (int X, int Z) At(int u, int v) => Inland(site.Road, site.Turns, u, v);
            Assert.True(city.TryBuildRoad(Enumerable.Range(1, 7).Select(v => At(0, v)), RoadType.Street));
            var exitRoad = At(10, 7);
            Assert.True(city.TrySetCell(exitRoad.X, exitRoad.Z, CellType.Road));
            var first = At(0, 9);
            var last = At(10, 9);
            Assert.True(city.TryBuildThroughRailStation(first.X, first.Z, freight: true));
            Assert.True(city.TryBuildThroughRailStation(last.X, last.Z, freight: true));
            int firstStation = CitySimulation.CellIndex(first.X, first.Z), lastStation = CitySimulation.CellIndex(last.X, last.Z);
            foreach (var (offset, station) in new[] { (0, firstStation), (10, lastStation) })
            {
                var railYard = RectAnchor(site.Road, site.Turns, offset - 1, 10, 2);
                Assert.True(city.TryBuildRailYard(railYard.X, railYard.Z, station));
            }
            Assert.True(city.TryBuildRail(Enumerable.Range(1, 9).Select(u => At(u, 9)).ToArray()));
            Assert.True(city.TryCreateRailRoute(new[] { firstStation, lastStation }, freight: true));
            int route = Assert.Single(city.RailRoutes).Id;
            Assert.True(city.TryBuyRailTrain(firstStation, route, RailEngine.Standard, 2));

            var store = At(10, 6);
            var otherStore = At(11, 7);
            var shops = new[] { CitySimulation.CellIndex(store.X, store.Z), CitySimulation.CellIndex(otherStore.X, otherStore.Z) };
            var snapshot = city.CreateSnapshot();
            var cells = new SortedDictionary<int, CityCell>();
            for (int i = 0; i < snapshot.cells.Length; i++) cells.Add(snapshot.cellIndices[i], snapshot.cells[i]);
            foreach (int shop in shops) cells.Add(shop, new CityCell { Type = CellType.Commercial, Level = 1, Height = 4f });
            snapshot.cellIndices = cells.Keys.ToArray();
            snapshot.cells = cells.Values.ToArray();
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            Assert.Empty(loaded.RailShipments);
            Assert.True(loaded.NeedsCargoDelivery(store.X, store.Z));

            loaded.Tick();
            Assert.Equal(2, loaded.GetHarborTrade(port).Imported);
            Assert.Equal((2, 0, 32), loaded.PortYardInventory(port));
            Assert.Equal(shops.OrderBy(shop => shop), loaded.RailShipments.Select(item => item.shop).OrderBy(shop => shop));
            Assert.All(loaded.RailShipments, item =>
            {
                Assert.True(item.portOrigin);
                Assert.Equal((port, firstStation, lastStation), (item.factory, item.origin, item.destination));
            });

            Assert.True(CitySimulation.TryRestore(loaded.CreateSnapshot(), out var reloaded, deferTraffic: true));
            var shipments = reloaded.RailShipments.ToArray();
            foreach (RailShipment item in shipments)
            {
                Assert.True(reloaded.StartPortRailPickup(item));
                Assert.True(reloaded.StartPortRailPickup(item));
                reloaded.RailTruckArrived(item);
            }
            Assert.Equal((0, 0, 32), reloaded.PortYardInventory(port));
            Assert.Equal((2, 8), reloaded.RailYardInventory(firstStation));
            var service = reloaded.RailRoutes.Single(r => r.Id == route);
            while (reloaded.TryPlanRailForklift(service, 0, 1, 8, out var load))
                Assert.True(reloaded.TryPlaceRailForklift(load));
            while (reloaded.TryPlanRailForklift(service, 1, -1, 8, out var unload))
            {
                Assert.Equal(lastStation, unload.Station);
                Assert.True(reloaded.TryPlaceRailForklift(unload));
            }
            Assert.Equal((2, 8), reloaded.RailYardInventory(lastStation));
            Assert.Equal(0, reloaded.RecentLogistics.Totals.railDeliveries);
            foreach (RailShipment item in shipments)
            {
                Assert.True(reloaded.StartRailPickup(item));
                reloaded.RailTruckArrived(item);
                reloaded.RailTruckArrived(item);
            }
            Assert.Empty(reloaded.RailShipments);
            var afterDelivery = reloaded.CreateSnapshot();
            Assert.Equal(2, afterDelivery.logisticsPendingRail);
            UnityJsonSaveTests.LikeJsonUtility(afterDelivery);
            Assert.True(CitySimulation.TryRestore(afterDelivery, out var afterReload));
            afterReload.Tick();
            Assert.Equal(2, afterReload.RecentLogistics.Totals.railDeliveries);
            afterReload.Tick();
            Assert.Equal(2, afterReload.RecentLogistics.Totals.railDeliveries);
            Assert.Equal(0, afterReload.RecentLogistics.Totals.exportIncome);
        }

        [Fact]
        public void TwoPortImportsQueueTwoTrucksEvenWhenSeaRestocksTheYard()
        {
            var city = new CitySimulation { Sandbox = true };
            var site = PlacePort(city, BuildingModel.CargoPort, acceptRoad: FlatCargoSite);
            int port = CitySimulation.CellIndex(site.X, site.Z);
            var yard = RectAnchor(site.Road, site.Turns, 1, 0, 3);
            Assert.True(city.TryBuildPortYard(yard.X, yard.Z, port));
            Assert.True(city.TryBuildRoad(Enumerable.Range(1, 5)
                .Select(v => Inland(site.Road, site.Turns, 0, v)), RoadType.Street));
            var first = Inland(site.Road, site.Turns, -1, 3);
            var second = Inland(site.Road, site.Turns, -1, 4);
            int[] shops = { CitySimulation.CellIndex(first.X, first.Z), CitySimulation.CellIndex(second.X, second.Z) };
            var snapshot = city.CreateSnapshot();
            var cells = new SortedDictionary<int, CityCell>();
            for (int i = 0; i < snapshot.cells.Length; i++) cells.Add(snapshot.cellIndices[i], snapshot.cells[i]);
            foreach (int shop in shops) cells.Add(shop, new CityCell { Type = CellType.Commercial, Level = 1, Height = 4f });
            snapshot.cellIndices = cells.Keys.ToArray();
            snapshot.cells = cells.Values.ToArray();
            snapshot.portYardStock = new[] { new PortYardStock { port = port, imports = 2 } };
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            loaded.Tick();

            Assert.Equal(2, loaded.FreightMissions.PendingCount);
            var received = new List<int>();
            while (loaded.FreightMissions.TryDispatch(_ => true, out var order))
            {
                Assert.Equal(FreightSource.PortYard, order.Source);
                Assert.Equal(port, order.Origin);
                received.Add(order.Destination);
            }
            Assert.Equal(shops.OrderBy(x => x), received.OrderBy(x => x));
        }

        [Theory]
        [InlineData(true, 10)]
        [InlineData(false, 10)]
        [InlineData(true, 0)]
        public void ImportShareUsesPortStockOnlyWhileThePortCanReachTheShop(bool connected, int stock)
        {
            var city = new CitySimulation { Sandbox = true };
            var site = PlacePort(city, BuildingModel.CargoPort, acceptRoad: FlatCargoSite);
            int port = CitySimulation.CellIndex(site.X, site.Z);
            var yard = RectAnchor(site.Road, site.Turns, 1, 0, 3);
            Assert.True(city.TryBuildPortYard(yard.X, yard.Z, port));
            Assert.True(city.TryBuildRoad(Enumerable.Range(1, 6)
                .Select(v => Inland(site.Road, site.Turns, 0, v)), RoadType.Street));
            if (!connected)
            {
                var gap = Inland(site.Road, site.Turns, 0, 3);
                Assert.True(city.TrySetCell(gap.X, gap.Z, CellType.Empty));
            }
            var shop = Inland(site.Road, site.Turns, -1, 4);
            var factory = Inland(site.Road, site.Turns, -1, 5);
            CitySnapshot snapshot = city.CreateSnapshot();
            var cells = new SortedDictionary<int, CityCell>();
            for (int i = 0; i < snapshot.cells.Length; i++) cells.Add(snapshot.cellIndices[i], snapshot.cells[i]);
            cells.Add(CitySimulation.CellIndex(shop.X, shop.Z), new CityCell { Type = CellType.Commercial, Level = 1, Height = 4f });
            cells.Add(CitySimulation.CellIndex(factory.X, factory.Z), NetworkTests.Factory());
            snapshot.cellIndices = cells.Keys.ToArray();
            snapshot.cells = cells.Values.ToArray();
            if (stock > 0) snapshot.portYardStock = new[] { new PortYardStock { port = port, imports = stock } };
            Assert.True(CitySimulation.TryRestore(snapshot, out city));
            HarborTrade notified = default;
            city.PortSeaHandoff += (anchor, trade) =>
            {
                Assert.Equal(port, anchor);
                notified = trade;
            };
            city.Tick();

            if (stock == 0)
            {
                // A nearby factory cannot take the reserved load. The empty yard books a sea delivery first.
                Assert.True(city.NeedsCargoDelivery(shop.X, shop.Z));
                Assert.Equal(1, city.GetHarborTrade(port).Imported);
                Assert.Equal(1, notified.Imported);
                Assert.Equal(1, city.PortYardInventory(port).Imports);
                Assert.True(city.GetHarborManifest(port).StandardVisits + city.GetHarborManifest(port).SuperVisits > 0);
                city.Tick();
            }
            else Assert.Equal(connected ? stock - 1 : stock, city.PortYardInventory(port).Imports);
            Assert.False(city.NeedsCargoDelivery(shop.X, shop.Z));
            Assert.True(city.FreightMissions.TryDispatch(order => !order.PortExport, out var delivery));
            Assert.Equal(connected ? FreightSource.PortYard : FreightSource.Industry, delivery.Source);
            Assert.Equal(CitySimulation.CellIndex(shop.X, shop.Z), delivery.Destination);
        }

        [Fact]
        public void ThreeOfTenConnectedShopsUseImportsAndTheReservedGroupRotates()
        {
            var city = new CitySimulation { Sandbox = true };
            var site = PlacePort(city, BuildingModel.CargoPort, acceptRoad: FlatCargoSite);
            int port = CitySimulation.CellIndex(site.X, site.Z);
            var yard = RectAnchor(site.Road, site.Turns, 1, 0, 3);
            Assert.True(city.TryBuildPortYard(yard.X, yard.Z, port));
            Assert.True(city.TryBuildRoad(Enumerable.Range(1, 12)
                .Select(v => Inland(site.Road, site.Turns, 0, v)), RoadType.Street));
            CitySnapshot snapshot = city.CreateSnapshot();
            var cells = new SortedDictionary<int, CityCell>();
            for (int i = 0; i < snapshot.cells.Length; i++) cells.Add(snapshot.cellIndices[i], snapshot.cells[i]);
            for (int v = 3; v <= 12; v++)
            {
                var shop = Inland(site.Road, site.Turns, -1, v);
                var factory = Inland(site.Road, site.Turns, 1, v);
                cells.Add(CitySimulation.CellIndex(shop.X, shop.Z), new CityCell { Type = CellType.Commercial, Level = 1, Height = 4f });
                cells.Add(CitySimulation.CellIndex(factory.X, factory.Z), NetworkTests.Factory());
            }
            snapshot.cellIndices = cells.Keys.ToArray();
            snapshot.cells = cells.Values.ToArray();
            snapshot.portYardStock = new[] { new PortYardStock { port = port, imports = 15 } };
            var first = ImportsAt(0);
            var second = ImportsAt(30);
            Assert.Equal(3, first.Count);
            Assert.Equal(3, second.Count);
            Assert.Empty(first.Intersect(second));

            List<int> ImportsAt(int tick)
            {
                snapshot.tick = tick;
                Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
                restored.Tick();
                var destinations = new List<int>();
                while (restored.FreightMissions.TryDispatch(order => order.Source == FreightSource.PortYard, out var shipment))
                    destinations.Add(shipment.Destination);
                return destinations;
            }
        }

        [Fact]
        public void ExportsWaitInTheYardAndEarnIncomeWhenShipped()
        {
            var city = new CitySimulation { Sandbox = true };
            var site = PlacePort(city, BuildingModel.CargoPort, acceptRoad: FlatCargoSite);
            int port = CitySimulation.CellIndex(site.X, site.Z);
            var yard = RectAnchor(site.Road, site.Turns, 1, 0, 3);
            Assert.True(city.TryBuildPortYard(yard.X, yard.Z, port));

            var maker = Inland(site.Road, site.Turns, 0, 1);
            var snapshot = city.CreateSnapshot();
            var cells = new SortedDictionary<int, CityCell>();
            for (int i = 0; i < snapshot.cells.Length; i++) cells.Add(snapshot.cellIndices[i], snapshot.cells[i]);
            cells.Add(CitySimulation.CellIndex(maker.X, maker.Z), new CityCell { Type = CellType.Industrial, Level = 1, Height = 4f });
            snapshot.cellIndices = cells.Keys.ToArray();
            snapshot.cells = cells.Values.ToArray();
            snapshot.portYardStock = new[] { new PortYardStock { port = port, exports = 32 } };
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            Assert.True(loaded.CannotShipCargo(maker.X, maker.Z));
            Assert.Equal(0, loaded.CargoExports);

            loaded.Tick();
            Assert.Equal((0, 8, 32), loaded.PortYardInventory(port));
            Assert.Equal(0, loaded.FreightMissions.PendingCount);
            Assert.Equal(24, loaded.CargoExports);
            Assert.Equal(24 * CitySimulation.CargoExportIncome, loaded.LastBudget.CargoExportIncome);
            Assert.Equal(24, loaded.RecentLogistics.Totals.exports);
            loaded.Tick();
            Assert.Equal((0, 1, 32), loaded.PortYardInventory(port));
            Assert.True(loaded.FreightMissions.TryDispatch(_ => true, out var order));
            Assert.True(order.PortExport);
            Assert.Equal((CitySimulation.CellIndex(maker.X, maker.Z), port), (order.Origin, order.Destination));
            Assert.False(loaded.FreightMissions.TryDispatch(_ => true, out _));
            Assert.Equal(8, loaded.CargoExports);
            Assert.Equal(32, loaded.RecentLogistics.Totals.exports);
            Assert.Equal(32 * CitySimulation.CargoExportIncome, loaded.RecentLogistics.Totals.exportIncome);
            Assert.Equal(loaded.LastBudget.CargoPortUpkeep * 2, loaded.RecentLogistics.Totals.cargoPortCost);
        }

        [Fact]
        public void CargoPortWithoutAYardBillsExportOnTheSimulatedSeaHandoff()
        {
            var city = new CitySimulation { Sandbox = true };
            var site = PlacePort(city, BuildingModel.CargoPort, acceptRoad: FlatCargoSite);
            var maker = Inland(site.Road, site.Turns, 0, 1);
            var snapshot = city.CreateSnapshot();
            var cells = new SortedDictionary<int, CityCell>();
            for (int i = 0; i < snapshot.cells.Length; i++) cells.Add(snapshot.cellIndices[i], snapshot.cells[i]);
            cells.Add(CitySimulation.CellIndex(maker.X, maker.Z), NetworkTests.Factory());
            snapshot.cellIndices = cells.Keys.ToArray();
            snapshot.cells = cells.Values.ToArray();
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            Assert.Equal(0, loaded.CargoExports);
            loaded.Tick();
            Assert.Equal(1, loaded.CargoExports);
            Assert.Equal(CitySimulation.CargoExportIncome, loaded.LastBudget.CargoExportIncome);
            Assert.Equal(1, loaded.RecentLogistics.Totals.exports);
        }

        private static bool FlatCargoSite(int rx, int rz, int dx, int dz)
        {
            float y = WorldTerrain.SurfaceY(rx, rz);
            for (int u = -2; u <= 12; u++)
            for (int v = 0; v <= 12; v++)
            {
                int x = rx + dz * u - dx * v, z = rz - dx * u - dz * v;
                if (!CitySimulation.IsInBounds(x, z) || !WorldTerrain.IsLand(x, z) || WorldTerrain.IsSlope(x, z) ||
                    WorldTerrain.SurfaceY(x, z) != y) return false;
            }
            return true;
        }

        private static (int X, int Z) Inland(int road, int turns, int u, int v)
        {
            var (dx, dz) = CitySimulation.PortFacing(turns);
            return (road / CitySimulation.GridSize + dz * u - dx * v, road % CitySimulation.GridSize - dx * u - dz * v);
        }

        private static (int X, int Z) RectAnchor(int road, int turns, int u, int v, int size)
        {
            var a = Inland(road, turns, u, v);
            var b = Inland(road, turns, u + size - 1, v + size - 1);
            return (Math.Min(a.X, b.X), Math.Min(a.Z, b.Z));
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
