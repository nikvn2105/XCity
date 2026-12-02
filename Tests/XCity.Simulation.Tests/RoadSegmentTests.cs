using System;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    public class RoadSegmentTests
    {
        private static RoadSegment Curve(int x, int z) =>
            new RoadSegment(x + 0.5f, z + 0.5f, x + 10.5f, z + 0.5f, x + 10.5f, z + 10.5f, RoadType.Street);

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
