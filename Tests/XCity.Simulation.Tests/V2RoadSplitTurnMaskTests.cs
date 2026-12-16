using System.Text.Json;
using System.Text.Json.Nodes;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2RoadSplitTurnMaskTests
    {
        [Theory]
        [InlineData(RoadKind.Street, false)]
        [InlineData(RoadKind.OneWay, false)]
        [InlineData(RoadKind.OneWay, true)]
        public void InsertingBranchKeepsMasksOnlyAtTheOriginalApproach(RoadKind kind, bool reverse)
        {
            var roads = new RoadNetworkV2();
            var curve = CubicBezier3D.Line(new Vec3(32, 0, 100), new Vec3(192, 0, 100));
            var old = AddMaskedRoad(roads, curve, kind, reverse);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(curve.Evaluate(.5f), new Vec3(112, 0, 150)),
                Kind = kind,
                StartSplitEdge = old.Id
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, null, request, out var plan), plan.Failure.ToString());
            Assert.Equal(old.Id, Assert.Single(plan.SplitEdges).Edge);
            Assert.True(RoadBuilderV2.CommitRoad(roads, null, plan, out var undo));
            Assert.Equal(3, roads.EdgeCount);

            var left = Assert.Single(roads.ConnectedEdges(old.StartNode));
            var right = Assert.Single(roads.ConnectedEdges(old.EndNode));
            Assert.NotEqual(left, right);
            AssertMasks(roads, kind == RoadKind.Street || reverse ? left : right, reverse ? left : right);

            Assert.True(undo.Undo());
            Assert.Equal(1, roads.EdgeCount);
            AssertMasks(roads, old.Id, old.Id);
            Assert.True(undo.Redo());
            Assert.Equal(3, roads.EdgeCount);
            AssertMasks(roads, kind == RoadKind.Street || reverse ? left : right, reverse ? left : right);
        }

        [Fact]
        public void TwoCrossingsKeepOnlyEndpointMasksAcrossSaveAndLoad()
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var curve = new CubicBezier3D(new Vec3(30, 0, 30), new Vec3(30, 0, 140),
                new Vec3(150, 0, 140), new Vec3(150, 0, 30));
            var old = AddMaskedRoad(roads, curve);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(new Vec3(10, 0, 80), new Vec3(180, 0, 80))
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, null, request, out var plan), plan.Failure.ToString());
            Assert.Equal(2, plan.SplitEdges.Count);
            Assert.True(RoadBuilderV2.CommitRoad(roads, null, plan, out _));
            Assert.Equal(6, roads.EdgeCount);
            var left = Assert.Single(roads.ConnectedEdges(old.StartNode));
            var right = Assert.Single(roads.ConnectedEdges(old.EndNode));
            AssertMasks(roads, left, right);

            var economy = new CityEconomyV2(new BuildingManagerV2(roads, terrain, 200000));
            var saved = CitySnapshotV2.Capture(economy, new MapSpec(MapStyle.RiverDelta, 1));
            var options = new JsonSerializerOptions { IncludeFields = true };
            var json = JsonSerializer.SerializeToNode(saved, options).AsObject();
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(json.Deserialize<CitySnapshotV2>(options), out var restored));
            AssertMasks(restored.Roads, left, right);

            Assert.True(json.Remove(nameof(CitySnapshotV2.LaneTurnMasks)));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(json.Deserialize<CitySnapshotV2>(options), out var legacy));
            Assert.True(RoadBuilderV2.TrySplitEdgeSpan(legacy.Roads, left, 0f, 20f, out var legacyPiece, out _));
            Assert.Empty(legacy.Roads.CaptureLaneTurnMasks());
            Assert.Equal(LaneTurnMask.All, legacy.Roads.GetLaneTurnMask(legacyPiece, 0));
        }

        [Theory]
        [InlineData(0f, 40f)]
        [InlineData(30f, 70f)]
        [InlineData(60f, 100f)]
        public void SplittingSpanKeepsMasksOnThePiecesThatReachTheOriginalNodes(float from, float to)
        {
            var roads = new RoadNetworkV2();
            var old = AddMaskedRoad(roads, CubicBezier3D.Line(new Vec3(40, 0, 100), new Vec3(140, 0, 100)));
            Assert.True(RoadBuilderV2.TrySplitEdgeSpan(roads, old.Id, from, to, out var piece, out var undo));
            var left = Assert.Single(roads.ConnectedEdges(old.StartNode));
            var right = Assert.Single(roads.ConnectedEdges(old.EndNode));
            Assert.Equal(from == 0f, piece == left);
            Assert.Equal(to == 100f, piece == right);
            AssertMasks(roads, left, right);
            Assert.True(undo.Undo());
            AssertMasks(roads, old.Id, old.Id);
            Assert.True(undo.Redo());
            AssertMasks(roads, left, right);
        }

        [Theory]
        [InlineData(0f, 40f)]
        [InlineData(30f, 70f)]
        [InlineData(60f, 100f)]
        public void BulldozingSpanDropsTheMasksForAnyRemovedApproach(float from, float to)
        {
            var roads = new RoadNetworkV2();
            var old = AddMaskedRoad(roads, CubicBezier3D.Line(new Vec3(40, 0, 100), new Vec3(140, 0, 100)));
            Assert.True(RoadBuilderV2.TryRemoveRoadSegment(roads, null, old.Id, from, to, out var undo));
            var left = from == 0f ? default : Assert.Single(roads.ConnectedEdges(old.StartNode));
            var right = to == 100f ? default : Assert.Single(roads.ConnectedEdges(old.EndNode));
            AssertMasks(roads, left, right);
            Assert.True(undo.Undo());
            AssertMasks(roads, old.Id, old.Id);
            Assert.True(undo.Redo());
            AssertMasks(roads, left, right);
        }

        private static RoadEdge AddMaskedRoad(RoadNetworkV2 roads, CubicBezier3D curve, RoadKind kind = RoadKind.Street, bool reverse = false)
        {
            var id = roads.AddEdge(roads.AddNode(curve.P0), roads.AddNode(curve.P3), curve, kind,
                editFlags: reverse ? RoadEditFlags.ReverseOneWay : RoadEditFlags.None);
            Assert.True(roads.SetLaneTurnMask(id, 0, LaneTurnMask.Left));
            Assert.True(roads.SetLaneTurnMask(id, 1, LaneTurnMask.None));
            Assert.True(roads.TryGetEdge(id, out var edge));
            return edge;
        }

        private static void AssertMasks(RoadNetworkV2 roads, EntityId laneZeroEdge, EntityId laneOneEdge)
        {
            var masks = roads.CaptureLaneTurnMasks();
            Assert.Equal((laneZeroEdge.IsValid ? 1 : 0) + (laneOneEdge.IsValid ? 1 : 0), masks.Length);
            if (laneZeroEdge.IsValid) Assert.Equal(LaneTurnMask.Left, roads.GetLaneTurnMask(laneZeroEdge, 0));
            if (laneOneEdge.IsValid) Assert.Equal(LaneTurnMask.None, roads.GetLaneTurnMask(laneOneEdge, 1));
        }
    }
}
