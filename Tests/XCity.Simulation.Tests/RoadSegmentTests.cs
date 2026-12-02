using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    public class RoadSegmentTests
    {
        private static RoadSegment Curve(int x, int z) =>
            new RoadSegment(x + 0.5f, z + 0.5f, x + 10.5f, z + 0.5f, x + 10.5f, z + 10.5f, RoadType.Street);

        [Fact]
        public void SliderRoadQuotesArcLengthAndRefundsExactlyWhatItCharged()
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(20, 20);
            var start = new RoadPoint(x + 2.5f, z + 2.5f);
            foreach (int price in new[] { 370, 390, 410, 430 })
            {
                RoadPoint end = start + new RoadPoint(price / 100f, 0f);
                var street = RoadSegment.FromBend(start, end, RoadType.Street, 0f);
                Assert.Equal(price, city.QuoteRoadLength(street));
                int before = city.Money;
                Assert.True(city.TryBuildSliderRoad(street));
                Assert.Equal(price, before - city.Money);
                Assert.Equal(0, city.QuoteRoadLength(street));
                Assert.True(city.TryUndoBuild());
                Assert.Equal(before, city.Money);
            }

            var diagonal = RoadSegment.FromBend(start, start + new RoadPoint(3f, 4f), RoadType.Street, 0f);
            var straight = RoadSegment.FromBend(start, start + new RoadPoint(5f, 0f), RoadType.Street, 0f);
            var curved = RoadSegment.FromBend(start, start + new RoadPoint(5f, 0f), RoadType.Street, 2f);
            Assert.Equal(city.QuoteRoadLength(straight), city.QuoteRoadLength(diagonal));
            Assert.True(city.QuoteRoadLength(curved) > city.QuoteRoadLength(straight));

            var snapshot = city.CreateSnapshot();
            snapshot.money = city.QuoteRoadLength(straight) - 1;
            Assert.True(CitySimulation.TryRestore(snapshot, out var shortOfFunds));
            Assert.False(shortOfFunds.TryBuildSliderRoad(straight));
            Assert.Empty(shortOfFunds.RoadSegments);
            Assert.Equal(CellType.Empty, shortOfFunds.GetCell((int)start.X, (int)start.Z).Type);
            Assert.Equal(snapshot.money, shortOfFunds.Money);
        }

        [Fact]
        public void DrivewayMeetsTheTaperedEdgeAtTheEndOfAStreet()
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(20, 20);
            var end = new RoadPoint(x + 12.8f, z + 5.3f);
            var road = RoadSegment.FromBend(new RoadPoint(x + 2.15f, end.Z), end, RoadType.Street, 0f);
            Assert.True(city.TryBuildSliderRoad(road));
            Assert.Equal(LotIssue.None, city.QuoteFrontageBuilding(end + new RoadPoint(.3f, 1.4f),
                CellType.PowerPlant, BuildingModel.DieselPlant, default, out var pose, out _, out _));
            var edge = city.RoadCurves.FrontagePavingEdge(pose, 0f);
            Assert.True(city.RoadCurves.TryGet((int)end.X, (int)end.Z, out var terminal));
            float inset = RoadBend.CapInset(terminal.End - terminal.Start);
            var origin = terminal.Arc.Sample(terminal.End - inset, out var tangent);
            Assert.InRange(RoadPoint.Dot(edge - origin, tangent), 0f, inset + .001f);
            Assert.InRange(Math.Abs(edge.Z - origin.Z), 0f, RoadCatalog.StreetShoulder - .025f);
        }

        [Fact]
        public void DetachedBuildingReconnectsAtTheDrivewayTarget()
        {
            var city = new CitySimulation();
            var (x, z) = EconomyTests.FindLand(24, 24);
            var start = new RoadPoint(x + 2.5f, z + 9.5f);
            var oldRoad = RoadSegment.FromBend(start, start + new RoadPoint(15f, 0f), RoadType.Street, 0f);
            Assert.True(city.TryBuildSliderRoad(oldRoad));
            var pointer = start + new RoadPoint(6f, 1.4f);
            Assert.Equal(LotIssue.None, city.QuoteFrontageBuilding(pointer, CellType.PowerPlant, BuildingModel.DieselPlant,
                default, out var pose, out _, out _));
            Assert.True(city.TryPlaceFrontageBuilding(pointer, CellType.PowerPlant, BuildingModel.DieselPlant, default, 0));
            int ax = (pose.anchorPlusOne - 1) / CitySimulation.GridSize, az = (pose.anchorPlusOne - 1) % CitySimulation.GridSize;
            foreach (var (rx, rz) in CitySimulation.RasterizeSegment(oldRoad)) Assert.True(city.TrySetCell(rx, rz, CellType.Empty));
            Assert.Equal(-1, city.BuildingAccessRoad(ax, az));

            RoadPoint target = CitySimulation.DrivewayTarget(pose);
            RoadPoint approach = target + pose.Facing * 5f;
            Assert.True(city.TrySnapBuildingEntrance(target + pose.Facing.Right * .1f, approach, .5f, out var snapped));
            Assert.Equal(target, snapped);
            Assert.True(city.TryBuildSliderRoad(RoadSegment.FromBend(approach, snapped, RoadType.Street, 0f)));
            Assert.True(city.TryDrivewayRoad(pose, out int attached));
            Assert.Equal(attached, city.BuildingAccessRoad(ax, az));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(-1, city.BuildingAccessRoad(ax, az));
        }

        [Fact]
        public void ManualBuildingUsesTheCurveTangentAndKeepsItsAddressAfterReload()
        {
            var (x, z) = EconomyTests.FindLand(24, 22);
            var city = new CitySimulation();
            var street = RoadSegment.FromBend(new RoadPoint(x + 3.2f, z + 6.3f),
                new RoadPoint(x + 18.7f, z + 13.1f), RoadType.Street, 2.1f);
            var point = new RoadPoint(x + 12.1f, z + 9.2f);
            Assert.Equal(LotIssue.Road, city.QuoteFrontageBuilding(point, CellType.PowerPlant,
                BuildingModel.DieselPlant, default, out _, out _, out _));
            Assert.True(city.TryBuildSliderRoad(street));
            var arc = new RoadArc(street);
            RoadPoint road = arc.Sample(arc.Length * .6f, out var tangent);
            point = road - tangent.Right * 1.25f;
            Assert.Equal(LotIssue.None, city.QuoteFrontageBuilding(point, CellType.PowerPlant,
                BuildingModel.DieselPlant, default, out var pose, out _, out int cost));
            Assert.InRange(RoadPoint.Dot(tangent.Right, pose.Facing), .998f, 1.001f);
            Assert.InRange((road - (pose.Center + pose.Facing * pose.Setback)).Length, 0f, .025f);
            int index = pose.anchorPlusOne - 1, ax = index / CitySimulation.GridSize, az = index % CitySimulation.GridSize;
            int money = city.Money;
            Assert.True(city.TryPlaceFrontageBuilding(point, CellType.PowerPlant, BuildingModel.DieselPlant, default, 0));
            Assert.Equal(money - cost, city.Money);
            Assert.Equal(pose, city.GetCell(ax, az).Roadside);
            Assert.Equal(pose.roadPlusOne - 1, city.BuildingAccessRoad(ax, az));
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var restored));
            Assert.Equal(pose, restored.GetCell(ax, az).Roadside);
            Assert.Equal(pose.roadPlusOne - 1, restored.BuildingAccessRoad(ax, az));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(money, city.Money);
        }

        [Fact]
        public void TwoValidRoadFacesCanBeSelectedIndependently()
        {
            var (x, z) = EconomyTests.FindLand(16, 16);
            var city = new CitySimulation { Sandbox = true };
            Assert.True(city.TryBuildRoad(Enumerable.Range(1, 10).Select(i => (x + i, z + 1)), RoadType.Street));
            Assert.True(city.TryBuildRoad(Enumerable.Range(2, 10).Select(i => (x + 1, z + i)), RoadType.Street));
            var diagonal = new RoadPoint(1f, 1f).Unit;
            var curvePoint = new RoadPoint(x + 2f, z + 2f) - diagonal * .5f;
            Assert.True(city.RoadCurves.TryProjectFrontage(curvePoint - diagonal, 2f, default,
                out var closest, out var curveFacing, out _));
            Assert.InRange((closest - curvePoint).Length, 0f, .001f);
            Assert.InRange(RoadPoint.Dot(curveFacing, diagonal), .999f, 1.001f);
            var point = new RoadPoint(x + 3.1f, z + 2.9f);
            Assert.Equal(LotIssue.None, city.QuoteFrontageBuilding(point, CellType.PowerPlant,
                BuildingModel.DieselPlant, default, out var first, out var second, out _));
            Assert.True(second.Exists);
            Assert.InRange(Math.Abs(RoadPoint.Dot(first.Facing, second.Facing)), 0f, .01f);
            Assert.Equal(LotIssue.None, city.QuoteFrontageBuilding(point, CellType.PowerPlant,
                BuildingModel.DieselPlant, second.Facing, out var selected, out var alternate, out _));
            Assert.Equal(second, selected);
            Assert.Equal(first, alternate);
        }

        [Fact]
        public void DisjointFrontageBuildingsCanShareASpatialCellAndUndoSeparately()
        {
            var (x, z) = EconomyTests.FindLand(20, 15);
            var city = new CitySimulation();
            var road = RoadSegment.FromBend(new RoadPoint(x + 2.15f, z + 5.23f),
                new RoadPoint(x + 16.8f, z + 5.23f), RoadType.Street, 0f);
            Assert.True(city.TryBuildSliderRoad(road));
            const CellType type = CellType.PowerPlant;
            const BuildingModel model = BuildingModel.DieselPlant;
            var firstPointer = new RoadPoint(x + 5.10f, z + 6.25f);
            var secondPointer = new RoadPoint(x + 6.05f, z + 6.25f);
            Assert.Equal(LotIssue.None, city.QuoteFrontageBuilding(firstPointer, type, model, default, out var a, out _, out _));
            Assert.True(city.TryPlaceFrontageBuilding(firstPointer, type, model, default, 0));
            Assert.Equal(LotIssue.None, city.QuoteFrontageBuilding(secondPointer, type, model, default, out var b, out _, out _));
            Assert.False(a.Overlaps(b));
            Assert.True(a.OverlapsCell(x + 5, z + 6));
            Assert.True(b.OverlapsCell(x + 5, z + 6));
            Assert.True(city.TryPlaceFrontageBuilding(secondPointer, type, model, default, 0));
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out city));
            int first = a.anchorPlusOne - 1, second = b.anchorPlusOne - 1;
            Assert.True(city.TrySetCell(first / CitySimulation.GridSize, first % CitySimulation.GridSize, CellType.Empty));
            Assert.Equal(b, city.GetCell(second / CitySimulation.GridSize, second % CitySimulation.GridSize).Roadside);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(a, city.GetCell(first / CitySimulation.GridSize, first % CitySimulation.GridSize).Roadside);
        }

        [Theory]
        [InlineData(CellType.Residential)]
        [InlineData(CellType.Commercial)]
        [InlineData(CellType.Industrial)]
        public void FrontageBrushCommitsTheSameRotatedPlotsThatItPreviews(CellType type)
        {
            var (x, z) = EconomyTests.FindLand(24, 24);
            var city = new CitySimulation { Sandbox = true };
            var street = RoadSegment.FromBend(new RoadPoint(x + 2.2f, z + 4.7f),
                new RoadPoint(x + 18.8f, z + 9.1f), RoadType.Street, 1.8f);
            Assert.True(city.TryBuildSliderRoad(street));
            var plan = new List<ZonedPlot>();
            var issues = new Dictionary<int, ResidentialBrushIssue>();
            int cost = city.PlanFrontageZone(x + 3, z + 4, x + 17, z + 14, type, 3, null, plan, issues);
            Assert.True(cost > 0);
            Assert.Contains(plan, p => Math.Abs(p.Frontage.Facing.X) > .05f && Math.Abs(p.Frontage.Facing.Z) > .05f);
            Assert.Equal(plan.Count, plan.Select(p => p.Frontage.anchorPlusOne).Distinct().Count());
            var preview = plan.Select(p => p.Frontage).ToArray();
            Assert.True(city.TryPaintFrontageZone(x + 3, z + 4, x + 17, z + 14, type, 3, null, plan, issues));
            Assert.Equal(preview, plan.Select(p => p.Frontage));
            Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var restored));
            foreach (var plot in plan)
            {
                Assert.True(restored.GetCell(plot.X, plot.Z).IsPlannedZone);
                Assert.Equal(type, restored.GetCell(plot.X, plot.Z).Type);
                Assert.Equal(plot.Frontage, restored.GetCell(plot.X, plot.Z).Roadside);
                Assert.Equal(plot.Frontage.roadPlusOne - 1, restored.BuildingAccessRoad(plot.X, plot.Z));
            }
        }

        [Fact]
        public void Rasterize_IsFourConnectedFromStartToEnd()
        {
            var cells = CitySimulation.RasterizeSegment(Curve(100, 100));
            Assert.Equal((100, 100), cells[0]);
            Assert.Equal((110, 110), cells[cells.Count - 1]);
            for (int i = 1; i < cells.Count; i++)
                Assert.Equal(1, Math.Abs(cells[i].X - cells[i - 1].X) + Math.Abs(cells[i].Z - cells[i - 1].Z));
        }

        [Fact]
        public void BuildSegment_MakesRoadsOwnedByTheCurve_AndBulldozeDropsIt()
        {
            var (x, z) = EconomyTests.FindLand(12, 12);
            var city = new CitySimulation();
            Assert.True(city.TryBuildSegment(Curve(x, z), out int id));
            Assert.Equal(CellType.Road, city.GetCell(x + 10, z + 10).Type);
            Assert.Equal(id, city.SegmentAt(x, z));
            Assert.Single(city.RoadSegments);

            var mid = CitySimulation.RasterizeSegment(Curve(x, z))[8];
            Assert.True(city.TrySetCell(mid.X, mid.Z, CellType.Empty));
            Assert.Empty(city.RoadSegments);
            Assert.Equal(0, city.SegmentAt(x, z));

            Assert.True(city.TryUndoBuild()); // Undoing the bulldoze brings the curve back.
            Assert.Single(city.RoadSegments);
            Assert.NotEqual(0, city.SegmentAt(x, z));
        }

        [Fact]
        public void UndoOfASegment_RemovesRoadsAndCurve()
        {
            var (x, z) = EconomyTests.FindLand(12, 12);
            var city = new CitySimulation();
            int money = city.Money;
            Assert.True(city.TryBuildSegment(Curve(x, z), out _));
            Assert.True(city.TryUndoBuild());
            Assert.Empty(city.RoadSegments);
            Assert.Equal(CellType.Empty, city.GetCell(x, z).Type);
            Assert.Equal(money, city.Money);
        }

        [Fact]
        public void Segments_SurviveSaveAndLoad()
        {
            var (x, z) = EconomyTests.FindLand(12, 12);
            var city = new CitySimulation();
            Assert.True(city.TryBuildSegment(Curve(x, z), out _));
            CitySnapshot snapshot = city.CreateSnapshot();
            Assert.Equal(CitySimulation.CurrentSchemaVersion, snapshot.schemaVersion);
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            Assert.Single(restored.RoadSegments);
            var mid = CitySimulation.RasterizeSegment(Curve(x, z))[8];
            Assert.NotEqual(0, restored.SegmentAt(mid.X, mid.Z));

            snapshot.schemaVersion = 18;
            Assert.True(CitySimulation.TryRestore(snapshot, out var preBusCity));
            Assert.NotEqual(0, preBusCity.SegmentAt(mid.X, mid.Z));

            snapshot.schemaVersion = 17; // An older save has no curves; its roads load as plain grid road.
            snapshot.roadSegments = null;
            Assert.True(CitySimulation.TryRestore(snapshot, out var old));
            Assert.Empty(old.RoadSegments);
            Assert.Equal(CellType.Road, old.GetCell(x, z).Type);
        }

        [Fact]
        public void OffGridStreetJunctionAndRoadsideStationRouteSurviveReload()
        {
            var (x, z) = EconomyTests.FindLand(34, 25);
            var city = new CitySimulation();
            var start = new RoadPoint(x + 2.2f, z + 4.7f);
            var end = new RoadPoint(x + 27.8f, z + 13.1f);
            var street = RoadSegment.FromBend(start, end, RoadType.Street, 0f);
            Assert.True(city.TryBuildSliderRoad(street));

            var arc = new RoadArc(street);
            RoadPoint crossing = arc.Sample(arc.Length * .61f, out var tangent);
            Assert.True(city.RoadCurves.TryProjectStreet(crossing - tangent.Right * .3f, .6f,
                out var snapped, out _, out int junction));
            Assert.InRange((snapped - crossing).Length, 0f, .001f);
            var branchStart = new RoadPoint(x + 26.2f, z + 22.3f);
            var branch = RoadSegment.FromBend(branchStart, snapped, RoadType.Street, 1.5f);
            Assert.True(city.TryBuildSliderRoad(branch));
            Assert.True(city.RoadCurves.IsJunction(junction / CitySimulation.GridSize, junction % CitySimulation.GridSize));
            Assert.True(city.RoadCurves.TryGetStreetSurface(junction / CitySimulation.GridSize,
                junction % CitySimulation.GridSize, out var faces));
            Assert.Contains(faces, face => face.Road < 0 && face.Layer == StreetLayer.Curb);

            RoadPoint edge = arc.Sample(arc.Length * .30f, out tangent);
            RoadPoint request = edge + tangent.Right * 1.4f;
            Assert.Equal(LotIssue.None, city.QuoteRoadsideStation(request, out var pose, out var lot, out int cost));
            Assert.InRange(RoadPoint.Dot(pose.Facing, tangent.Right), -1.001f, -.995f);
            int before = city.Money;
            Assert.True(city.TryPlaceRoadsideStation(request));
            Assert.Equal(before - cost, city.Money);
            Assert.Equal(LotIssue.Occupied, city.QuoteRoadsideStation(request, out _, out _, out _));

            CitySnapshot snapshot = city.CreateSnapshot();
            Assert.Single(snapshot.roadsideStations);
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            Assert.Equal(street, restored.RoadSegments.Values.First());
            Assert.Contains(branch, restored.RoadSegments.Values);
            int size = CitySimulation.GridSize;
            int station = CitySimulation.CellIndex(lot.MinX, lot.MaxZ);
            Assert.Equal(pose, restored.GetCell(lot.MinX, lot.MaxZ).Roadside);
            Assert.Equal(pose.roadPlusOne - 1, restored.BuildingAccessRoad(lot.MinX, lot.MaxZ));

            int goalRoad = CitySimulation.CellIndex((int)branchStart.X, (int)branchStart.Z);
            const int incidentSite = 0;
            var dispatch = new EmergencyDispatch(restored.Roads, size,
                site => site == incidentSite ? goalRoad : restored.BuildingAccessRoad(site / size, site % size),
                index => restored.GetCell(index / size, index % size).Type == CellType.Road);
            dispatch.SetStation(station, EmergencyKind.Fire, 1, 20);
            var incident = dispatch.Report(EmergencyKind.Fire, incidentSite);
            dispatch.Update(.1f);
            var engine = Assert.Single(dispatch.Active);
            Assert.Equal(pose.roadPlusOne - 1, engine.Road);
            Assert.Same(incident, engine.Incident);
            Assert.NotEmpty(engine.Route);

            Assert.True(city.TryUndoBuild());
            Assert.Equal(before, city.Money);
            Assert.Empty(city.CreateSnapshot().roadsideStations ?? Array.Empty<SavedRoadsideStation>());
        }

        [Fact]
        public void RoadCenterSnapFindsLegacyRoadsOnlyWhenClose()
        {
            var (x, z) = EconomyTests.FindLand(10, 4);
            var city = new CitySimulation();
            Assert.True(city.TryBuildRoad(Enumerable.Range(x, 8).Select(i => (i, z + 1)), RoadType.Boulevard));

            var near = new RoadPoint(x + 3.27f, z + 1.72f);
            Assert.True(city.RoadCurves.TryProjectRoadCenter(near, .32f, RoadType.Street, false, out var center, out var tangent));
            Assert.Equal(near.X, center.X, 4);
            Assert.Equal(z + 1.5f, center.Z, 4);
            Assert.Equal(1f, Math.Abs(tangent.X));

            var far = new RoadPoint(near.X, z + 1.94f);
            Assert.False(city.RoadCurves.TryProjectRoadCenter(far, .32f, RoadType.Street, false, out _, out _));
        }
    }
}
