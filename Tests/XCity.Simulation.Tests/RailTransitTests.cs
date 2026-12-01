using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class RailTransitTests
    {
        [Fact]
        public void ALongRailTurnCanJoinTwoGentleCurvesAtTheSameTrackCenter()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = FindLand(190, 14, 21);
            var city = new CitySimulation();
            var first = new RoadSegment(x + .5f, z + .5f, x + 7.5f, z + .5f, x + 7.5f, z + 8.5f, RoadType.Street);
            var second = new RoadSegment(x + 7.5f, z + 8.5f, x + 7.5f, z + 15.5f, x + .5f, z + 15.5f, RoadType.Street);
            Assert.True(city.TryBuildRailCurve(first));
            var before = city.GetCell(x + 7, z + 8).RailCurve;
            Assert.True(city.TryBuildRailCurve(second));
            var joined = city.GetCell(x + 7, z + 8).RailCurve;
            Assert.Equal(RoadConnections.North | RoadConnections.South, joined.Links);
            Assert.Equal(before.ax, joined.ax);
            Assert.Equal(before.az, joined.az);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(before, city.GetCell(x + 7, z + 8).RailCurve);
        }

        [Fact]
        public void AdjacentRailYardClustersKeepSeparateOwners()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = FindLand(190, 19, 10);
            x += 2;
            z += 4;
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(0, 11).Select(i => (x + i, z + 2)), RoadType.Street));
            Assert.True(city.TryBuildThroughRailStation(x + 2, z, freight: true));
            Assert.True(city.TryBuildThroughRailStation(x + 7, z, freight: true));
            int first = CitySimulation.CellIndex(x + 2, z), second = CitySimulation.CellIndex(x + 7, z);
            Assert.True(city.TryBuildRailYard(x + 2, z - 2, first));
            Assert.True(city.TryBuildRailYard(x + 6, z - 2, second));
            var choices = new List<int>();
            city.RailYardOwners(x + 4, z - 2, choices);
            Assert.Equal(new[] { first, second }, choices);
            Assert.True(city.TryBuildRailYard(x + 4, z - 2, second));
            Assert.Equal(8, city.RailYardInventory(first).Capacity);
            Assert.Equal(16, city.RailYardInventory(second).Capacity);
            Assert.Equal(second + 1, city.GetCell(x + 4, z - 2).RailStationOwner);
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var loaded, deferTraffic: true));
            Assert.Equal(8, loaded.RailYardInventory(first).Capacity);
            Assert.Equal(16, loaded.RailYardInventory(second).Capacity);
        }

        [Fact]
        public void TrainPurchaseChecksEngineStationAndPlatformAndSurvivesSaveAndUndo()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = FindLand(190, 23, 12);
            x += 4;
            z += 4;
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(-3, 17).Select(i => (x + i, z + 2)), RoadType.Street));
            Assert.True(city.TryBuildThroughRailStation(x, z, freight: false));
            Assert.True(city.TryBuildThroughRailStation(x + 10, z, freight: false));
            int first = CitySimulation.CellIndex(x, z), last = CitySimulation.CellIndex(x + 10, z);
            Assert.True(city.TryBuildRail(Enumerable.Range(1, 9).Select(i => (x + i, z + 1)).ToArray()));
            Assert.False(city.TryCreateRailRoute(new[] { first, last }, freight: true));
            Assert.True(city.TryCreateRailRoute(new[] { first, last }, freight: false));
            var route = Assert.Single(city.RailRoutes);
            Assert.False(route.Active);
            Assert.Equal(0, route.Capacity);
            Assert.Equal(RailPurchaseIssue.Route, city.QuoteRailTrain(first + 1, route.Id, RailEngine.Heavy, 6).Issue);
            Assert.Equal(RailPurchaseIssue.Wagons, city.QuoteRailTrain(first, route.Id, RailEngine.Light, 3).Issue);
            var offer = city.QuoteRailTrain(first, route.Id, RailEngine.Heavy, 6);
            Assert.Equal(RailPurchaseIssue.Ready, offer.Issue);
            Assert.Equal(240, offer.Capacity);
            Assert.True(offer.Length <= offer.Platform);
            int balance = city.Money;
            Assert.True(city.TryBuyRailTrain(first, route.Id, RailEngine.Heavy, 6));
            Assert.Equal(balance - offer.Price, city.Money);
            Assert.True(route.Active);
            Assert.Equal(offer.OperatingCost, CitySimulation.RailOperations(route));
            Assert.Equal(0f, route.Path.StopPositions[0]);
            Assert.Equal(route.Path.Length, route.Path.StopPositions[1]);

            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var loaded, deferTraffic: true));
            Assert.Equal(RailEngine.Heavy, loaded.RailRoutes.Single().Engine);
            Assert.Equal(6, loaded.RailRoutes.Single().Wagons);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(balance, city.Money);
            Assert.False(route.Active);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TwoConsistsNeedDisjointTracksAndResumeAfterTheSecondTrackIsRepaired(bool freight)
        {
            var city = FleetCorridor(freight, out int x, out int z, out int first, out _);
            var line = city.RailRoutes.Single();
            Assert.Equal(RailPurchaseIssue.FirstTrain, city.QuoteRailTrain(first, line.Id, RailEngine.Light, 2,
                extra: true).Issue);
            Assert.True(city.TryBuyRailTrain(first, line.Id, RailEngine.Standard, 4));
            Assert.Equal(RailPurchaseIssue.SecondTrack, city.QuoteRailTrain(first, line.Id, RailEngine.Light, 2,
                extra: true).Issue);
            var oldSave = city.CreateSnapshot();
            oldSave.schemaVersion = 58;
            UnityJsonSaveTests.LikeJsonUtility(oldSave);
            Assert.True(CitySimulation.TryRestore(oldSave, out var oldCity, deferTraffic: true));
            Assert.False(oldCity.RailRoutes.Single().HasSecond);

            AddParallel(city, x, z);
            var offer = city.QuoteRailTrain(first, line.Id, RailEngine.Light, 2, extra: true);
            Assert.Equal(RailPurchaseIssue.Ready, offer.Issue);
            int balance = city.Money, capacity = line.Capacity, operation = CitySimulation.RailOperations(line);
            Assert.True(city.TryBuyRailTrain(first, line.Id, RailEngine.Light, 2, extra: true));
            Assert.Equal(balance - offer.Price, city.Money);
            Assert.True(city.RailRoutes.Single().SecondActive);
            Assert.Empty(line.Path.Cells.Intersect(line.SecondPath.Cells));
            Assert.Equal(capacity + offer.Capacity, line.Capacity);
            Assert.Equal(operation + offer.OperatingCost, CitySimulation.RailOperations(line));
            Assert.True(city.TryUndoBuild());
            Assert.False(city.RailRoutes.Single().SecondActive);
            Assert.Equal(balance, city.Money);
            Assert.True(city.TryBuyRailTrain(first, line.Id, RailEngine.Light, 2, extra: true));
            var active = city.RailRoutes.Single();
            int cut = active.SecondPath.Cells[4];
            Assert.True(city.TrySetCell(cut / CitySimulation.GridSize, cut % CitySimulation.GridSize, CellType.Empty));
            Assert.False(city.RailRoutes.Single().SecondActive);
            Assert.True(line.Active);
            Assert.Equal(capacity, line.Capacity);
            Assert.True(line.HasSecond);
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var cutCity, deferTraffic: true));
            Assert.True(cutCity.RailRoutes.Single().HasSecond);
            Assert.False(cutCity.RailRoutes.Single().SecondActive);
            Assert.True(city.TryUndoBuild());
            Assert.True(city.RailRoutes.Single().SecondActive);
        }

        [Fact]
        public void EachFreightConsistUnloadsOnlyItsOwnContainersAfterRestore()
        {
            var city = FleetCorridor(freight: true, out int x, out int z, out int first, out int last);
            AddParallel(city, x, z);
            int id = city.RailRoutes.Single().Id;
            Assert.True(city.TryBuyRailTrain(first, id, RailEngine.Light, 2));
            Assert.True(city.TryBuyRailTrain(first, id, RailEngine.Standard, 2, extra: true));
            var snapshot = city.CreateSnapshot();
            snapshot.railShipments = Enumerable.Range(0, 2).Select(i => new RailShipment
            {
                route = id, factory = i, shop = 24 + i, origin = first, destination = last,
                firstRoad = city.RailStationRoad(first), lastRoad = city.RailStationRoad(last),
                phase = RailShipmentPhase.Waiting
            }).ToArray();
            Assert.True(CitySimulation.TryRestore(snapshot, out city, deferTraffic: true));
            var line = city.RailRoutes.Single();
            for (byte slot = 0; slot < 2; slot++)
            {
                Assert.True(city.TryPlanRailForklift(line, 0, 1, 6, out var load, slot));
                Assert.True(city.TryPlaceRailForklift(load));
                Assert.Equal(1, city.RailTrainLoad(id, slot));
            }
            var save = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(save);
            Assert.True(CitySimulation.TryRestore(save, out var restored, deferTraffic: true));
            line = restored.RailRoutes.Single();
            Assert.True(line.SecondActive);
            Assert.True(restored.TryPlanRailForklift(line, 1, -1, 6, out var unload, consist: 1));
            Assert.Equal(1, unload.Shipment.factory);
            Assert.True(restored.TryPlaceRailForklift(unload));
            Assert.False(restored.TryPlanRailForklift(line, 1, -1, 6, out _, consist: 1));
            Assert.Equal(1, restored.RailTrainLoad(id));
            Assert.Equal(0, restored.RailTrainLoad(id, 1));
            Assert.True(restored.TryPlanRailForklift(line, 1, -1, 6, out unload));
            Assert.Equal(0, unload.Shipment.factory);
            Assert.True(restored.TryPlaceRailForklift(unload));
            Assert.Equal((2, 8), restored.RailYardInventory(last));
        }

        private static CitySimulation FleetCorridor(bool freight, out int x, out int z, out int first, out int last)
        {
            WorldTerrain.Use(MapSpec.Classic);
            var site = FindLand(190, 23, 12);
            int sx = x = site.X + 4, sz = z = site.Z + 4;
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(-3, 17).Select(i => (sx + i, sz + 2)), RoadType.Street));
            Assert.True(city.TryBuildThroughRailStation(x, z, freight));
            Assert.True(city.TryBuildThroughRailStation(x + 10, z, freight));
            first = CitySimulation.CellIndex(x, z);
            last = CitySimulation.CellIndex(x + 10, z);
            if (freight)
            {
                Assert.True(city.TryBuildRailYard(x - 1, z - 2, first));
                Assert.True(city.TryBuildRailYard(x + 9, z - 2, last));
            }
            Assert.True(city.TryBuildRail(Enumerable.Range(1, 9).Select(i => (sx + i, sz + 1)).ToArray()));
            Assert.True(city.TryCreateRailRoute(new[] { first, last }, freight));
            return city;
        }

        private static void AddParallel(CitySimulation city, int x, int z) =>
            Assert.True(city.TryBuildRail(Enumerable.Range(1, 9).Select(i => (x + i, z)).ToArray()));

        [Fact]
        public void RailYardsKeepOwnershipAndReserveDestinationCapacityAcrossHandoffs()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = FindLand(190, 23, 12);
            x += 4;
            z += 4;
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(-3, 17).Select(i => (x + i, z + 2)), RoadType.Street));
            Assert.True(city.TryBuildThroughRailStation(x, z, freight: true));
            Assert.True(city.TryBuildThroughRailStation(x + 10, z, freight: true));
            int first = CitySimulation.CellIndex(x, z), last = CitySimulation.CellIndex(x + 10, z);
            Assert.True(city.TryBuildRailYard(x - 1, z - 2, first));
            Assert.True(city.TryBuildRailYard(x - 1, z - 4, first));
            Assert.False(city.TrySetCell(x - 1, z - 2, CellType.Empty));
            Assert.True(city.TryBuildRailYard(x + 9, z - 2, last));
            Assert.False(city.TryBuildRailYard(x + 5, z - 2, first));
            Assert.True(city.TryBuildRail(Enumerable.Range(1, 9).Select(i => (x + i, z + 1)).ToArray()));
            Assert.True(city.TryCreateRailRoute(new[] { first, last }, freight: true));
            int route = city.RailRoutes.Single().Id;
            Assert.True(city.TryBuyRailTrain(first, route, RailEngine.Standard, 4));
            var snapshot = city.CreateSnapshot();
            snapshot.railShipments = Enumerable.Range(0, 9).Select(i => new RailShipment
            {
                route = route, factory = i, shop = 24 + i, origin = first, destination = last,
                firstRoad = city.RailStationRoad(first), lastRoad = city.RailStationRoad(last)
            }).ToArray();
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded, deferTraffic: true));
            Assert.Equal((0, 16), loaded.RailYardInventory(first));
            foreach (RailShipment shipment in loaded.RailShipments) loaded.RailTruckArrived(shipment);
            Assert.Equal((9, 16), loaded.RailYardInventory(first));
            var staged = loaded.ReadRailDispatch(first);
            Assert.Equal((9, 0, 0), (staged.Waiting, staged.Moving, staged.Delivered));
            var service = loaded.RailRoutes.Single();
            while (loaded.TryPlanRailForklift(service, 0, 1, 12, out var load))
                Assert.True(loaded.TryPlaceRailForklift(load));
            Assert.Equal(8, loaded.RailTrainLoad(route));
            Assert.Equal((1, 16), loaded.RailYardInventory(first));
            Assert.Equal((0, 8), loaded.RailYardInventory(last));
            Assert.False(loaded.TrySetCell(x + 9, z - 2, CellType.Empty));

            var previousSave = loaded.CreateSnapshot();
            previousSave.schemaVersion = 57;
            UnityJsonSaveTests.LikeJsonUtility(previousSave);
            Assert.True(CitySimulation.TryRestore(previousSave, out var inTransit, deferTraffic: true));
            Assert.Equal(CitySimulation.CurrentSchemaVersion, inTransit.CreateSnapshot().schemaVersion);
            int unloaded = 0;
            service = inTransit.RailRoutes.Single();
            Assert.True(inTransit.TryPlanRailForklift(service, 1, -1, 12, out var cancelled));
            var transfer = new RailForkliftTransfer();
            transfer.Start(cancelled.Loading, 4f, 4f);
            transfer.Advance(1.6f);
            Assert.Equal(RailContainerHolder.Forklift, transfer.Holder);
            Assert.Equal(8, inTransit.RailTrainLoad(route));
            Assert.Equal((0, 8), inTransit.RailYardInventory(last));
            var riding = inTransit.ReadRailDispatch(first);
            Assert.Equal((1, 8, 0), (riding.Waiting, riding.Moving, riding.Delivered));
            var duringTrip = inTransit.CreateSnapshot();
            transfer.Cancel();
            Assert.Equal(RailContainerHolder.Train, transfer.Holder);
            Assert.True(inTransit.TryPlanRailForklift(service, 1, -1, 12, out var retry));
            Assert.Same(cancelled.Shipment, retry.Shipment);
            UnityJsonSaveTests.LikeJsonUtility(duringTrip);
            Assert.True(CitySimulation.TryRestore(duringTrip, out inTransit, deferTraffic: true));
            service = inTransit.RailRoutes.Single();
            while (inTransit.TryPlanRailForklift(service, 1, -1, 12, out var unload))
            {
                Assert.False(unload.Loading);
                Assert.Equal(unloaded / 4 * CitySimulation.GridSize + unloaded / 2 % 2,
                    unload.Slot.Cell - CitySimulation.CellIndex(x + 9, z - 2));
                Assert.Equal(unloaded % 2, unload.Slot.Layer);
                transfer.Start(unload.Loading, 4f, 4f);
                transfer.Advance(5f);
                Assert.Equal(RailForkliftStage.Place, transfer.Stage);
                transfer.Place(inTransit.TryPlaceRailForklift(unload));
                Assert.Equal(RailContainerHolder.Yard, transfer.Holder);
                Assert.False(inTransit.TryPlaceRailForklift(unload));
                unloaded++;
            }
            Assert.Equal(8, unloaded);
            Assert.Equal(0, inTransit.RailTrainLoad(route));
            Assert.Equal((8, 8), inTransit.RailYardInventory(last));
            Assert.True(inTransit.TryFindLogisticsIssue(out int atCapacity, out var issue));
            Assert.Equal((last, LogisticsIssue.Full), (atCapacity, issue));
            Assert.Equal(9, inTransit.ReadRailDispatch(last).Waiting);
            var pickup = inTransit.RailShipments.First(item => item.phase == RailShipmentPhase.AtDestination);
            Assert.True(inTransit.StartRailPickup(pickup));
            Assert.Equal((7, 8), inTransit.RailYardInventory(last));
            inTransit.RailTruckArrived(pickup);
            Assert.DoesNotContain(pickup, inTransit.RailShipments);
            Assert.Equal(0, inTransit.CreateSnapshot().logisticsPendingRail);
        }

        [Fact]
        public void CurvedRailsShareContinuousSpansAndPersistThroughSaveAndUndo()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = FindLand(190, 14, 14);
            var city = new CitySimulation();
            var curve = new RoadSegment(x + .5f, z + .5f, x + 7.5f, z + .5f, x + 7.5f, z + 8.5f, RoadType.Street);
            Assert.True(city.TryQuoteRailCurve(curve, out var path, out var cost));
            int balance = city.Money;
            Assert.True(city.TryBuildRailCurve(curve));
            Assert.Equal(balance - cost, city.Money);
            for (int i = 0; i < path.Count - 1; i++)
            {
                var a = path[i];
                var b = path[i + 1];
                var first = city.GetCell(a.X, a.Z).RailCurve;
                var second = city.GetCell(b.X, b.Z).RailCurve;
                Assert.False(first.IsDefault);
                Assert.Equal(first.bx + a.X, second.ax + b.X, 3);
                Assert.Equal(first.bz + a.Z, second.az + b.Z, 3);
            }
            var tooSharp = new RoadSegment(x + .5f, z + .5f, x + 1.5f, z + .5f, x + .5f, z + 1.5f, RoadType.Street);
            Assert.False(city.TryBuildRailCurve(tooSharp));
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var loaded, deferTraffic: true));
            Assert.Equal(city.GetCell(path[0].X, path[0].Z).RailCurve, loaded.GetCell(path[0].X, path[0].Z).RailCurve);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(balance, city.Money);
            Assert.Equal(CellType.Empty, city.GetCell(path[0].X, path[0].Z).Type);
        }

        [Fact]
        public void ThroughStationsUseTheConnectedPlatformEvenWhenTheFirstHasADeadEnd()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = FindLand(190, 25, 10);
            x += 4;
            z += 2;
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(-1, 19).Select(i => (x + i, z + 2)), RoadType.Street));
            foreach (int d in new[] { 0, 8, 16 })
                Assert.True(city.TryBuildThroughRailStation(x + d, z, freight: true));
            Assert.True(city.TryBuildRail(Enumerable.Range(-3, 3).Select(i => (x + i, z)).ToArray()));
            Assert.True(city.TryBuildRail(Enumerable.Range(1, 7).Select(i => (x + i, z + 1)).ToArray()));
            Assert.True(city.TryBuildRail(Enumerable.Range(9, 7).Select(i => (x + i, z + 1)).ToArray()));
            int CityIndex(int d, int row = 0) => CitySimulation.CellIndex(x + d, z + row);
            var stops = new[] { CityIndex(0), CityIndex(8), CityIndex(16) };
            Assert.Equal(CityIndex(0), city.RailStationTrack(stops[0]));
            Assert.True(city.TryPlanRailRoute(stops, out var path));
            Assert.Equal(new[] { CityIndex(0, 1), CityIndex(8, 1), CityIndex(16, 1) },
                path.StationSteps.Select(i => path.Cells[i]));
            Assert.True(city.TryCreateRailRoute(stops, freight: true));
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var loaded, deferTraffic: true));
            Assert.NotNull(loaded.RailRoutes.Single().Path);
            Assert.True(loaded.TrySetCell(x + 11, z + 1, CellType.Empty));
            Assert.Null(loaded.RailRoutes.Single().Path);
        }

        [Fact]
        public void TrackCanFollowTerracedLandAndParallelTrackFollowsACorner()
        {
            var (x, z) = FindLand(196, 18, 18);
            var city = City(new Dictionary<(int, int), CityCell>());
            Assert.True(city.TryTerraform(new[] { (x + 6, z + 5) }, TerrainTool.Raise));
            var track = Enumerable.Range(2, 12).Select(i => (X: x + i, Z: z + 5))
                .Concat(Enumerable.Range(6, 6).Select(i => (X: x + 13, Z: z + i))).ToArray();
            Assert.Contains(track, pt => WorldTerrain.IsSlope(pt.X, pt.Z));
            var parallel = new List<(int X, int Z)>();
            Assert.True(RailGraph.TryParallel(track, parallel));
            Assert.True(city.TryQuoteRail(track, out int quote, paired: true));
            int before = city.Money;
            Assert.True(city.TryBuildRail(track, paired: true));
            Assert.Equal(quote, before - city.Money);
            foreach (var pt in track.Concat(parallel)) Assert.Equal(CellType.Rail, city.GetCell(pt.X, pt.Z).Type);
            Assert.Equal(RoadConnections.East | RoadConnections.West, city.RailExits(CitySimulation.CellIndex(x + 7, z + 5)));
            Assert.Equal(RoadConnections.East | RoadConnections.West, city.RailExits(CitySimulation.CellIndex(x + 7, z + 6)));
        }

        [Fact]
        public void BothServicesCanCrossADiamondAndMustClearItBeforeTheOtherEnters()
        {
            var (x, z) = FindLand(196, 23, 23);
            var city = City(new Dictionary<(int, int), CityCell>
            {
                [(x + 13, z + 2)] = Road, [(x + 13, z + 18)] = Road,
                [(x + 2, z + 13)] = Road, [(x + 18, z + 13)] = Road,
            });
            Assert.True(city.TryBuildRail(Enumerable.Range(0, 21).Select(i => (x + 10, z + i)).ToArray()));
            Assert.True(city.TryBuildRail(Enumerable.Range(0, 21).Select(i => (x + i, z + 10)).ToArray()));
            int a = PlaceStation(city, x + 11, z + 2), b = PlaceStation(city, x + 11, z + 18);
            int c = PlaceStation(city, x + 2, z + 11), d = PlaceStation(city, x + 18, z + 11);
            Assert.True(city.TryCreateRailRoute(new[] { a, b }, false));
            Assert.True(city.TryCreateRailRoute(new[] { c, d }, true));
            int diamond = CitySimulation.CellIndex(x + 10, z + 10);
            Assert.True(city.IsSharedRailCrossing(diamond));
            Assert.All(city.RailRoutes, route => Assert.Contains(diamond, route.Path.Cells));
            Assert.False(city.TryCreateRailRoute(new[] { b, a }, true));
            int[] crossings = { 8 };
            float holdForward = RailGraph.StopBeforeCrossing(crossings, 6f, 9f);
            float holdBackward = RailGraph.StopBeforeCrossing(crossings, 10f, 7f);
            Assert.InRange(holdForward, 6f, 7f);
            Assert.InRange(holdBackward, 9f, 10f);
            Assert.False(RailGraph.TouchesCrossing(crossings, holdForward, holdForward));
            Assert.False(RailGraph.TouchesCrossing(crossings, holdBackward, holdBackward));
            Assert.True(RailGraph.TouchesCrossing(crossings, 6f, 10f));
        }

        [Fact]
        public void StationOccupiesSixTilesAndCanBeRemovedFromTheRoadSideAndUndone()
        {
            var city = Corridor(24, out int x, out int z);
            int a = Station(city, x, z + 4);
            Assert.Equal(RoadConnections.East, city.GetCell(x + 3, z + 4).RailStationFacing);
            for (int dx = 3; dx <= 4; dx++)
            for (int dz = 3; dz <= 5; dz++)
                Assert.Equal(a, city.ResolveRailStation(CitySimulation.CellIndex(x + dx, z + dz)));
            Assert.False(city.TrySetCell(x + 4, z + 3, CellType.Road));
            Assert.True(city.TrySetCell(x + 4, z + 5, CellType.Empty));
            Assert.False(city.IsRailStation(a));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(a, city.ResolveRailStation(CitySimulation.CellIndex(x + 4, z + 5)));
        }

        [Fact]
        public void RouteChoosesTheShortestLinkedTrack()
        {
            var city = Corridor(24, out int x, out int z);
            // Use the other side of the corridor so the extra rail never occupies road or station tiles.
            var detour = new[] { (x + 2, z + 6), (x + 1, z + 6), (x, z + 6) }
                .Concat(Enumerable.Range(7, 12).Select(i => (x, z + i)))
                .Concat(new[] { (x + 1, z + 18), (x + 2, z + 18) }).ToArray();
            Assert.True(city.TryBuildRail(detour));
            int a = Station(city, x, z + 3), b = Station(city, x, z + 20);
            Assert.True(city.TryCreateRailRoute(new[] { a, b }, false));
            Assert.Equal(17, Assert.Single(city.RailRoutes).Path.Length);
            Assert.DoesNotContain(CitySimulation.CellIndex(x, z + 12), Assert.Single(city.RailRoutes).Path.Cells);
        }

        [Fact]
        public void TrackBuildIsAtomicAndAdjacentParallelTracksDoNotLink()
        {
            var (x, z) = FindLand(196, 8, 12);
            var city = City(new Dictionary<(int, int), CityCell> { [(x + 3, z + 3)] = Road });
            int cash = city.Money;
            Assert.False(city.TryBuildRail(new[] { (x + 3, z + 2), (x + 3, z + 3), (x + 3, z + 4) }));
            Assert.Equal(cash, city.Money);
            Assert.Equal(CellType.Empty, city.GetCell(x + 3, z + 2).Type);
            Assert.True(city.TryBuildRail(Enumerable.Range(0, 10).Select(i => (x, z + i)).ToArray()));
            Assert.True(city.TryBuildRail(Enumerable.Range(0, 10).Select(i => (x + 1, z + i)).ToArray()));
            Assert.Equal(RoadConnections.South | RoadConnections.North, city.RailExits(CitySimulation.CellIndex(x, z + 4)));
            Assert.False(city.TrySetCell(x, z + 4, CellType.Road));
            Assert.False(city.TrySetCell(x, z + 4, CellType.Residential));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(CellType.Empty, city.GetCell(x + 1, z + 4).Type);
            Assert.Equal(cash - 10 * CitySimulation.RailTileCost, city.Money);
        }

        [Fact]
        public void ARouteNeedsBothKindsOfAccessAPlatformAndItsOwnTrack()
        {
            var city = Corridor(24, out int x, out int z);
            Assert.False(city.TrySetCell(x + 6, z + 3, CellType.CivicService, BuildingModel.RailStation));
            Assert.False(city.TrySetCell(x + 1, z + 3, CellType.CivicService, BuildingModel.RailStation));
            int a = Station(city, x, z + 3), b = Station(city, x, z + 20);
            Assert.False(city.TrySetCell(x + 3, z + 4, CellType.CivicService, BuildingModel.RailStation));
            Assert.False(city.TryCreateRailRoute(new[] { a, a }, false));

            Assert.True(city.TryCreateRailRoute(new[] { a, b }, false));
            Assert.False(city.TryCreateRailRoute(new[] { b, a }, true));
            var route = Assert.Single(city.RailRoutes);
            Assert.Equal(0.75f, route.Path.StopPositions[0]);
            Assert.Equal(route.Path.Length - 0.75f, route.Path.StopPositions[1]);
            Assert.True(city.TrySetCell(x + 2, z + 10, CellType.Empty));
            Assert.Null(Assert.Single(city.RailRoutes).Path);
            Assert.True(city.TryUndoBuild());
            Assert.NotNull(Assert.Single(city.RailRoutes).Path);
            Assert.True(city.TryRemoveRailRoute(route.Id));
            Assert.Empty(city.RailRoutes);
            Assert.True(city.TryUndoBuild());
            Assert.Same(route, Assert.Single(city.RailRoutes));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PassengerTrainCarriesCommutersInEitherDirectionAndReducesCarLoad(bool reverse)
        {
            var city = Corridor(34, out int x, out int z, freight: false, populated: true);
            int noRail = city.GetPrivateTrafficLoad(x + 5, z + 17);
            int a = Station(city, x, z + 4), b = Station(city, x, z + 29);
            Assert.True(city.TryCreateRailRoute(reverse ? new[] { b, a } : new[] { a, b }, false));
            int cash = city.Money;
            city.Tick();
            var route = Assert.Single(city.RailRoutes);
            Assert.Equal(CitySimulation.RailPassengerCapacity, city.RailRiders(route.Id));
            Assert.InRange(city.GetPrivateTrafficLoad(x + 5, z + 17), 0, noRail - 1);
            Assert.Equal(CitySimulation.RailPassengerCapacity * CitySimulation.RailFare, city.LastBudget.RailFares);
            Assert.Equal(CitySimulation.RailOperations(route), city.LastBudget.RailOperations);
            Assert.Equal(city.LastBudget.Income - city.LastBudget.Spending, city.Money - cash);
        }

        [Fact]
        public void MetroAndSurfaceRailShareTheSameWorkersAndJobs()
        {
            var city = Corridor(34, out int x, out int z, populated: true);
            int a = Station(city, x, z + 4), b = Station(city, x, z + 29);
            Assert.True(city.TryCreateRailRoute(new[] { a, b }, false));
            Assert.True(city.TrySetCell(x + 4, z + 2, CellType.CivicService, BuildingModel.MetroStation));
            Assert.True(city.TrySetCell(x + 4, z + 31, CellType.CivicService, BuildingModel.MetroStation));
            Assert.True(city.TryCreateMetroRoute(new[] { CitySimulation.CellIndex(x + 4, z + 2), CitySimulation.CellIndex(x + 4, z + 31) }));
            city.Tick();
            int rail = city.RailRiders(Assert.Single(city.RailRoutes).Id);
            int metro = city.MetroRiders(Assert.Single(city.MetroRoutes).Id);
            Assert.InRange(rail, 1, CitySimulation.RailPassengerCapacity);
            Assert.InRange(metro, 1, CitySimulation.MetroCapacity);
            Assert.InRange(rail + metro, 1, Math.Min(city.Workers, city.Jobs));
        }

        [Fact]
        public void FreightUsesBothTruckLegsReplacesLongHaulAndFallsBackAfterTrackCut()
        {
            var city = Corridor(54, out int x, out int z, freight: true, populated: true);
            int without = city.GetCargoTraffic(x + 5, z + 27);
            Assert.Equal(14, without);
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var roadOnly));
            roadOnly.Tick();
            LogisticsTotals before = roadOnly.RecentLogistics.Totals;
            int a = Station(city, x, z + 4), b = Station(city, x, z + 49);
            Assert.True(city.TryCreateRailRoute(new[] { b, a }, freight: true));
            city.Tick();
            var route = Assert.Single(city.RailRoutes);
            int shifted = city.RailDeliveries(route.Id);
            Assert.InRange(shifted, 1, CitySimulation.RailFreightCapacity);
            Assert.Equal(without - shifted, city.GetCargoTraffic(x + 5, z + 27));
            Assert.True(city.GetCargoTraffic(x + 5, z + 4) > 0);
            Assert.True(city.GetCargoTraffic(x + 5, z + 49) > 0);
            Assert.Equal(0, city.RailRiders(route.Id));
            Assert.Equal(0, city.LastBudget.RailFares);
            LogisticsTotals after = city.RecentLogistics.Totals;
            Assert.Equal(shifted, after.railDeliveries);
            Assert.Equal(before.roadDeliveries, after.roadDeliveries + after.railDeliveries);
            Assert.True(after.roadTileTrips < before.roadTileTrips);
            Assert.Equal(CitySimulation.RailOperations(route), after.freightRailCost);
            Assert.Equal(city.LastBudget.Income - city.LastBudget.Spending, city.LastNetIncome);
            for (int i = 1; i <= 14; i++) Assert.False(city.NeedsCargoDelivery(x + 6, z + 53 - i));

            Assert.True(city.TrySetCell(x + 2, z + 27, CellType.Empty));
            city.Tick();
            Assert.Equal(0, city.RailDeliveries(route.Id));
            Assert.Equal(0, city.LastBudget.RailOperations);
            Assert.Equal(without, city.GetCargoTraffic(x + 5, z + 27));
        }

        [Fact]
        public void RailReceivesTheReservedLoadEvenWhenTheDirectTruckIsCheaper()
        {
            var city = Corridor(16, out int x, out int z);
            int a = Station(city, x, z + 2), b = Station(city, x, z + 13);
            CitySnapshot snapshot = city.CreateSnapshot();
            var cells = new SortedDictionary<int, CityCell>();
            for (int i = 0; i < snapshot.cells.Length; i++) cells.Add(snapshot.cellIndices[i], snapshot.cells[i]);
            cells.Add(CitySimulation.CellIndex(x + 6, z + 7), Factory());
            cells.Add(CitySimulation.CellIndex(x + 6, z + 8),
                new CityCell { Type = CellType.Commercial, Model = BuildingModel.Market, Level = 1, Height = 3.4f });
            snapshot.cellIndices = cells.Keys.ToArray();
            snapshot.cells = cells.Values.ToArray();
            Assert.True(CitySimulation.TryRestore(snapshot, out city));
            Assert.False(city.NeedsCargoDelivery(x + 6, z + 8));
            Assert.Equal(1, city.GetCargoTraffic(x + 5, z + 8));

            Assert.True(city.TryCreateRailRoute(new[] { a, b }, freight: true));
            city.Tick();
            Assert.Equal(1, city.RailDeliveries(Assert.Single(city.RailRoutes).Id));
            Assert.False(city.NeedsCargoDelivery(x + 6, z + 8));
        }

        [Fact]
        public void FreightCannotDeliverWithoutTheLastMileAndCanBridgeDisconnectedTruckNetworks()
        {
            var city = Corridor(54, out int x, out int z, freight: true, populated: true);
            int a = Station(city, x, z + 4), b = Station(city, x, z + 49);
            Assert.True(city.TryCreateRailRoute(new[] { a, b }, freight: true));
            Assert.True(city.TrySetCell(x + 5, z + 27, CellType.Empty));
            city.Tick();
            var route = Assert.Single(city.RailRoutes);
            Assert.Equal(CitySimulation.RailFreightCapacity, city.RailDeliveries(route.Id));
            Assert.True(city.TryApplyBuild(Enumerable.Range(48, 3).Select(i => (x + 5, z + i)), CellType.Empty));
            city.Tick();
            Assert.Equal(0, city.RailDeliveries(route.Id));
            Assert.Null(Assert.Single(city.RailRoutes).Path);
        }

        [Fact]
        public void RouteUsesExplicitTrackThroughABend()
        {
            var (x, z) = FindLand(196, 12, 12);
            var city = City(new Dictionary<(int, int), CityCell> { [(x + 5, z + 1)] = Road, [(x + 10, z + 11)] = Road });
            var track = Enumerable.Range(1, 8).Select(i => (x + 2, z + i))
                .Concat(Enumerable.Range(3, 8).Select(i => (x + i, z + 8))).ToArray();
            Assert.True(city.TryBuildRail(track));
            Assert.True(city.TrySetCell(x + 3, z + 1, CellType.CivicService, BuildingModel.RailStation));
            Assert.True(city.TrySetCell(x + 10, z + 9, CellType.CivicService, BuildingModel.RailStation));
            Assert.True(city.TryCreateRailRoute(new[] { CitySimulation.CellIndex(x + 3, z + 1),
                CitySimulation.CellIndex(x + 10, z + 9) }, false));
            var path = Assert.Single(city.RailRoutes).Path;
            Assert.Equal(track.Select(tile => CitySimulation.CellIndex(tile.Item1, tile.Item2)), path.Cells);
        }

        [Fact]
        public void Schema27OneTileStationsStillLoadAndKeepTheirServices()
        {
            var (x, z) = FindLand(196, 8, 16);
            var cells = new Dictionary<(int, int), CityCell>();
            for (int i = 0; i < 16; i++) cells[(x + 4, z + i)] = Road;
            foreach (int dz in new[] { 3, 12 })
                cells[(x + 3, z + dz)] = new CityCell
                {
                    Type = CellType.CivicService, Model = BuildingModel.RailStation, Level = 1, Height = 1.55f
                };
            var city = City(cells);
            Assert.True(city.TryBuildRail(Enumerable.Range(0, 16).Select(i => (x + 2, z + i)).ToArray()));
            int a = CitySimulation.CellIndex(x + 3, z + 3), b = CitySimulation.CellIndex(x + 3, z + 12);
            Assert.True(city.TryCreateRailRoute(new[] { a, b }, false));
            var save = city.CreateSnapshot();
            EncodePreviousRailSave(save, 27);
            Assert.True(CitySimulation.TryRestore(save, out var loaded));
            Assert.Equal(new[] { a, b }, Assert.Single(loaded.RailRoutes).Stations);
            Assert.NotNull(Assert.Single(loaded.RailRoutes).Path);
            Assert.Equal(RoadConnections.None, loaded.GetCell(x + 3, z + 3).RailStationFacing);
        }

        [Fact]
        public void PreviousRailSaveKeepsLargeStationsAndRoutes()
        {
            var city = Corridor(24, out int x, out int z);
            int a = Station(city, x, z + 3), b = Station(city, x, z + 20);
            Assert.True(city.TryCreateRailRoute(new[] { a, b }, true));
            var save = city.CreateSnapshot();
            EncodePreviousRailSave(save, 29);
            Assert.True(CitySimulation.TryRestore(save, out var loaded));
            Assert.Equal(a, loaded.ResolveRailStation(CitySimulation.CellIndex(x + 4, z + 4)));
            Assert.NotNull(Assert.Single(loaded.RailRoutes).Path);
            Assert.True(CitySimulation.TryRestore(loaded.CreateSnapshot(), out var roundTrip));
            Assert.NotNull(Assert.Single(roundTrip.RailRoutes).Path);
        }

        private static void EncodePreviousRailSave(CitySnapshot snapshot, int version)
        {
            snapshot.schemaVersion = version;
            foreach (ref CityCell cell in snapshot.cells.AsSpan())
            {
                if (cell.Type == CellType.Rail) cell.Type = (CellType)8;
                else if (cell.Type == CellType.RailPlatform) cell.Type = (CellType)9;
                if (cell.Model == BuildingModel.RailStation) cell.Model = BuildingModel.BusDepot;
            }
        }

        [Fact]
        public void SavePreservesTrackLinksAndAnInterruptedFreightRoute()
        {
            var city = Corridor(24, out int x, out int z);
            int a = Station(city, x, z + 3), b = Station(city, x, z + 20);
            Assert.True(city.TryCreateRailRoute(new[] { a, b }, true));
            Assert.True(city.TrySetCell(x + 2, z + 10, CellType.Empty));
            var options = new JsonSerializerOptions { IncludeFields = true };
            var snapshot = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), options), options);
            Assert.Equal(CitySimulation.CurrentSchemaVersion, snapshot.schemaVersion);
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            var route = Assert.Single(loaded.RailRoutes);
            Assert.True(route.Freight);
            Assert.Null(route.Path);
            Assert.Equal(new[] { a, b }, route.Stations);
            Assert.True(loaded.TryBuildRail(new[] { (x + 2, z + 9), (x + 2, z + 10), (x + 2, z + 11) }));
            Assert.NotNull(Assert.Single(loaded.RailRoutes).Path);
            snapshot.schemaVersion = 26;
            Assert.False(CitySimulation.TryRestore(snapshot, out _));

            var oldSave = new CitySimulation().CreateSnapshot();
            oldSave.schemaVersion = 26;
            Assert.True(CitySimulation.TryRestore(oldSave, out var old));
            Assert.Empty(old.RailRoutes);
        }

        private static CitySimulation Corridor(int length, out int x, out int z, bool freight = false, bool populated = false)
        {
            (x, z) = FindLand(196, 8, length);
            int railX = x + 2, start = z;
            var cells = new Dictionary<(int, int), CityCell>();
            for (int i = 0; i < length; i++) cells[(x + 5, z + i)] = Road;
            if (populated)
            {
                cells[(x + 6, z)] = Plant;
                for (int i = 1; i <= (freight ? 14 : 8); i++)
                {
                    cells[(x + 6, z + i)] = freight ? Factory() : Apartment(3);
                    cells[(x + 6, z + length - 1 - i)] = freight
                        ? new CityCell { Type = CellType.Commercial, Model = BuildingModel.Market, Level = 1, Height = 3.4f }
                        : Factory();
                }
            }
            var city = City(cells);
            Assert.True(city.TryBuildRail(Enumerable.Range(0, length).Select(i => (railX, start + i)).ToArray()));
            return city;
        }

        private static int Station(CitySimulation city, int x, int z)
            => PlaceStation(city, x + 3, z);

        private static int PlaceStation(CitySimulation city, int x, int z)
        {
            Assert.True(city.TrySetCell(x, z, CellType.CivicService, BuildingModel.RailStation));
            return CitySimulation.CellIndex(x, z);
        }
    }
}
