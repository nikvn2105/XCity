using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Simulation.Tests
{
    public sealed class V2RailOverhaulStep3Tests
    {
        private static Vec3 P(float x, float z) => new Vec3(x, 0, z);

        private static (BuildingManagerV2 Buildings, RailNetworkV2 Rails, TransitSystemV2 Transit) CreateTestWorld(int grid = 129)
        {
            var terrain = new ContinuousHeightmap(grid, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = P(20, 120);
            var b = P(terrain.WorldSize - 20f, 120);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 1000000);
            var rails = new RailNetworkV2(terrain.WorldSize);
            var transit = new TransitSystemV2(null, null) { Buildings = buildings };
            return (buildings, rails, transit);
        }

        [Fact]
        public void TryBuildRailRouteWithIntermediates_AutoInsertsIntermediateStationInExactPathOrder()
        {
            var (buildings, rails, transit) = CreateTestWorld();

            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(100, 132), 0, 1, out var cmdA));
            Assert.True(buildings.TryPlaceManual(BuildingModel.LargeRailStation, new Vec2(250, 132), 0, 1, out var cmdB));
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(400, 132), 0, 1, out var cmdC));

            var nA = rails.AddNode(P(100, 132));
            var nB = rails.AddNode(P(250, 132));
            var nC = rails.AddNode(P(400, 132));
            rails.AddEdge(nA, nB, CubicBezier3D.Line(P(100, 132), P(250, 132)));
            rails.AddEdge(nB, nC, CubicBezier3D.Line(P(250, 132), P(400, 132)));

            var resolved = new List<SavedId>();
            var preview = new List<Vec3>();

            bool ok = transit.TryBuildRailRouteWithIntermediates(
                rails,
                null,
                new[] { cmdA.BuildingId, cmdC.BuildingId },
                TransitModeV2.RailPassenger,
                resolved,
                preview,
                out var issue);

            Assert.True(ok);
            Assert.Equal(RailRoutePlanIssue.None, issue);
            Assert.Equal(3, resolved.Count);
            Assert.Equal(cmdA.BuildingId, resolved[0].Value);
            Assert.Equal(cmdB.BuildingId, resolved[1].Value);
            Assert.Equal(cmdC.BuildingId, resolved[2].Value);
            Assert.True(preview.Count >= 4);
            Assert.True(transit.CanCreateRoute(TransitModeV2.RailPassenger, resolved));
        }

        [Fact]
        public void TryBuildRailRouteWithIntermediates_RejectsDisconnectedStationsWithNoRailConnection()
        {
            var (buildings, rails, transit) = CreateTestWorld();

            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(100, 132), 0, 1, out var cmdA));
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(400, 132), 0, 1, out var cmdB));

            var nA1 = rails.AddNode(P(80, 132));
            var nA2 = rails.AddNode(P(120, 132));
            rails.AddEdge(nA1, nA2, CubicBezier3D.Line(P(80, 132), P(120, 132)));

            var nB1 = rails.AddNode(P(380, 132));
            var nB2 = rails.AddNode(P(420, 132));
            rails.AddEdge(nB1, nB2, CubicBezier3D.Line(P(380, 132), P(420, 132)));

            var resolved = new List<SavedId>();
            var preview = new List<Vec3>();

            bool ok = transit.TryBuildRailRouteWithIntermediates(
                rails,
                null,
                new[] { cmdA.BuildingId, cmdB.BuildingId },
                TransitModeV2.RailPassenger,
                resolved,
                preview,
                out var issue);

            Assert.False(ok);
            Assert.Equal(RailRoutePlanIssue.NoRailConnection, issue);
            Assert.False(string.IsNullOrWhiteSpace(UiText.RailRouteIssue(issue)));
            Assert.False(string.IsNullOrWhiteSpace(UiText.RailRouteIssueEnglish(issue)));
        }

        [Fact]
        public void TryBuildRailRouteWithIntermediates_RejectsWhenTotalStationsExceedMaxStopsPerRoute()
        {
            var (buildings, rails, transit) = CreateTestWorld(257);

            var stationIds = new EntityId[13];
            EntityId prevNode = default;
            Vec3 prevPos = default;
            for (int i = 0; i < 13; i++)
            {
                float x = 50f + i * 70f;
                Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(x, 132), 0, 1, out var cmd));
                stationIds[i] = cmd.BuildingId;
                var pos = P(x, 132);
                var node = rails.AddNode(pos);
                if (i > 0) rails.AddEdge(prevNode, node, CubicBezier3D.Line(prevPos, pos));
                prevNode = node;
                prevPos = pos;
            }

            var resolved = new List<SavedId>();
            var preview = new List<Vec3>();

            bool ok = transit.TryBuildRailRouteWithIntermediates(
                rails,
                null,
                new[] { stationIds[0], stationIds[12] },
                TransitModeV2.RailPassenger,
                resolved,
                preview,
                out var issue);

            Assert.False(ok);
            Assert.Equal(RailRoutePlanIssue.TooManyStops, issue);
            Assert.Equal(13, resolved.Count);
            Assert.False(string.IsNullOrWhiteSpace(UiText.RailRouteIssue(issue)));
            Assert.False(string.IsNullOrWhiteSpace(UiText.RailRouteIssueEnglish(issue)));
        }

        [Fact]
        public void TryBuildRailRouteWithIntermediates_PreviewPolylineFollowsCurvedRailSegments()
        {
            var (buildings, rails, transit) = CreateTestWorld();

            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(100, 132), 0, 1, out var cmdA));
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(400, 132), 0, 1, out var cmdB));

            var p0 = P(100, 132);
            var p3 = P(400, 132);
            var curved = new CubicBezier3D(p0, P(160, 260), P(340, 260), p3);
            var nA = rails.AddNode(p0);
            var nB = rails.AddNode(p3);
            rails.AddEdge(nA, nB, curved);

            var resolved = new List<SavedId>();
            var preview = new List<Vec3>();

            bool ok = transit.TryBuildRailRouteWithIntermediates(
                rails,
                null,
                new[] { cmdA.BuildingId, cmdB.BuildingId },
                TransitModeV2.RailPassenger,
                resolved,
                preview,
                out var issue);

            Assert.True(ok);
            Assert.Equal(RailRoutePlanIssue.None, issue);
            Assert.True(preview.Count > 4);

            float maxZ = float.MinValue;
            for (int i = 0; i < preview.Count; i++)
                if (preview[i].Z > maxZ) maxZ = preview[i].Z;

            Assert.True(maxZ > 200f, $"Expected curved preview to bow above Z=200, got maxZ={maxZ}");
            Assert.Equal(p0.X, preview[0].X, 2);
            Assert.Equal(p0.Z, preview[0].Z, 2);
            Assert.Equal(p3.X, preview[preview.Count - 1].X, 2);
            Assert.Equal(p3.Z, preview[preview.Count - 1].Z, 2);
        }
    }
}
