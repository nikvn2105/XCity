using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2UtilityLineTests
    {
        private readonly ContinuousHeightmap _terrain = new ContinuousHeightmap(257, 2);
        private readonly RoadNetworkV2 _roads = new RoadNetworkV2(512);
        private readonly CityEconomyV2 _city;
        private readonly EntityId _home, _west, _east;

        public V2UtilityLineTests()
        {
            for (int x = 0; x < 257; x++)
                for (int z = 0; z < 257; z++)
                    _terrain.SetHeight(x * 257 + z, (80 + RoadProfile.Get(RoadKind.Street).HalfWidth +
                        2 + (x * 2 < 80 ? 24 : 36) - z * 2) * .015f);
            var westEnd = _roads.AddNode(new Vec3(140, .6f, 80));
            var eastStart = _roads.AddNode(new Vec3(270, .6f, 80));
            _west = Link(_roads.AddNode(new Vec3(20, .6f, 80)), westEnd, RoadKind.Street);
            Link(westEnd, eastStart, RoadKind.Highway);
            _east = Link(eastStart, _roads.AddNode(new Vec3(440, .6f, 80)), RoadKind.Street);
            var buildings = new BuildingManagerV2(_roads, _terrain, 3_000_000) { BypassPollutionSeparation = true };
            _city = new CityEconomyV2(buildings);
            Place(BuildingModel.GasPlant, 66, 70);
            Place(BuildingModel.LargeWaterPump, 58, 100);
            Place(BuildingModel.WastewaterWorks, 108, 106);
            _home = Place(BuildingModel.RowHouse, 300, 70);
        }

        [Theory]
        [InlineData(UtilityLineKind.PowerLine)]
        [InlineData(UtilityLineKind.WaterPipe)]
        public void DevelopmentQueryAfterFirstLineUsesInitializedNetwork(UtilityLineKind kind)
        {
            _city.Utilities.DevelopmentIssue(_east, ZoneCategory.Residential);
            var start = new Vec3(140, .6f, 80);
            var end = new Vec3(270, .6f, 80);
            Assert.True(_city.Utilities.AddLine(new UtilityLineV2(1, kind, default, default,
                new[] { start, end }, 130)));
            Assert.Equal(ZoneGrowthReason.NoPower, _city.Utilities.DevelopmentIssue(_east, ZoneCategory.Residential));
        }

        [Fact]
        public void HighwaySeparatesTheTwoUtilitiesAndOnlyTheMatchingLineCrossesIt()
        {
            AssertHome(_city, false, false);
            var (_, undoWire, _) = Build(UtilityLineKind.PowerLine);
            AssertHome(_city, true, false);
            Assert.True(undoWire());
            Build(UtilityLineKind.WaterPipe);
            AssertHome(_city, false, true);
            Build(UtilityLineKind.PowerLine);
            AssertHome(_city, true, true);
        }

        [Fact]
        public void DemolitionUndoAndRedoChangeServiceAndUpkeep()
        {
            _city.Tick();
            int baseWaterUpkeep = _city.Budget.WaterAndSewage;
            int streetPrice = (int)(200 * RoadProfile.Get(RoadKind.Street).CostPerMeter);
            int money = _city.Money;
            var (line, _, _) = Build(UtilityLineKind.WaterPipe);
            Assert.InRange(money - _city.Money, 1, streetPrice - 1);
            _city.Tick();
            Assert.InRange(_city.Budget.WaterAndSewage - baseWaterUpkeep, 1, 7);
            AssertHome(_city, false, true);
            Assert.True(_city.TryRemoveUtilityLine(line, out var undo, out var redo));
            AssertHome(_city, false, false);
            Assert.True(undo());
            AssertHome(_city, false, true);
            Assert.True(redo());
            AssertHome(_city, false, false);
        }

        [Fact]
        public void SnapshotRoundTripsBothLinesAndLoadsLegacyJsonWithoutThem()
        {
            var codec = new JsonSerializerOptions { IncludeFields = true, IgnoreReadOnlyProperties = true };
            var legacy = JsonSerializer.SerializeToNode(CitySnapshotV2.Capture(_city, MapSpec.Classic), codec).AsObject();
            Assert.True(legacy.Remove(nameof(CitySnapshotV2.UtilityLines)));
            var older = legacy.Deserialize<CitySnapshotV2>(codec);
            older.UtilityLines = null;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(older, out var missingArray));
            AssertHome(missingArray.Economy, false, false);
            UnityJsonSaveTests.LikeJsonUtility(older);
            Assert.Empty(older.UtilityLines);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(older, out var oldCity));
            AssertHome(oldCity.Economy, false, false);

            Build(UtilityLineKind.WaterPipe);
            Build(UtilityLineKind.PowerLine);
            var snapshot = CitySnapshotV2.Capture(_city, MapSpec.Classic);
            var copy = JsonSerializer.Deserialize<CitySnapshotV2>(JsonSerializer.Serialize(snapshot, codec), codec);
            UnityJsonSaveTests.LikeJsonUtility(copy);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(copy, out var restored));
            AssertHome(restored.Economy, true, true);
            Assert.Equal(2, restored.Economy.Utilities.LineCount);
            Assert.Equal(snapshot.Money, restored.Economy.Money);
            var recaptured = CitySnapshotV2.Capture(restored);
            Assert.Equal(JsonSerializer.Serialize(snapshot.UtilityLines, codec), JsonSerializer.Serialize(recaptured.UtilityLines, codec));
        }

        [Fact]
        public void RemotePumpNeedsPowerAndPipeEndsOnlyAcceptTheirOwnKind()
        {
            var pump = Place(BuildingModel.WaterPump, 480, 119.9f);
            var pumpPoint = _city.Buildings.GetSimulationRef(pump).Position;
            var pumpAnchor = new UtilityAnchor(UtilityAnchorKind.Building, pump);
            var westAnchor = new UtilityAnchor(UtilityAnchorKind.RoadEdge, _west);
            var eastAnchor = new UtilityAnchor(UtilityAnchorKind.RoadEdge, _east);
            var westPoint = new Vec3(100, .6f, 80);
            var eastPoint = new Vec3(300, .6f, 80);
            Assert.True(_city.TryBuildUtilityLine(UtilityLineKind.WaterPipe, pumpAnchor, eastAnchor,
                new[] { pumpPoint, eastPoint }, out int pipe, out _, out _));
            AssertHome(_city, false, false);

            var pipeEnd = new UtilityAnchor(UtilityAnchorKind.LineEnd, lineId: pipe);
            Assert.False(_city.TryBuildUtilityLine(UtilityLineKind.PowerLine, westAnchor, pipeEnd,
                new[] { westPoint, eastPoint }, out _, out _, out _));
            Assert.True(_city.TryBuildUtilityLine(UtilityLineKind.PowerLine, westAnchor, pumpAnchor,
                new[] { westPoint, pumpPoint }, out _, out _, out _));
            _city.Utilities.RefreshUtilities(_city.Hour);
            Assert.True(_city.Buildings.GetSimulationRef(_home).Watered);
            Assert.False(_city.Buildings.GetSimulationRef(_home).Powered);
            Assert.False(_city.Buildings.GetSimulationRef(_home).Sewered);

            Assert.True(_city.TryBuildUtilityLine(UtilityLineKind.WaterPipe, westAnchor, pipeEnd,
                new[] { westPoint, eastPoint }, out _, out _, out _));
            AssertHome(_city, false, true);
            Assert.True(_city.TryRemoveUtilityLine(pipe, out var restore, out _));
            AssertHome(_city, false, false);
            Assert.True(restore());
            AssertHome(_city, false, true);
        }

        [Fact]
        public void RoadBodyTapSurvivesAnIntersectionReplacingItsOriginalEdge()
        {
            Assert.True(_roads.TryGetEdge(_east, out var east));
            var spurEnd = _roads.AddNode(new Vec3(440, 2, 20));
            var spur = Link(east.EndNode, spurEnd, RoadKind.Street);
            var tap = new Vec3(440, 1.3f, 50);
            Assert.True(_city.TryBuildUtilityLine(UtilityLineKind.PowerLine, new UtilityAnchor(UtilityAnchorKind.RoadEdge, _west),
                new UtilityAnchor(UtilityAnchorKind.RoadEdge, spur), new[] { new Vec3(100, .6f, 80), tap }, out _, out _, out _));
            AssertHome(_city, true, false);

            _roads.Execute(roads =>
            {
                Assert.True(roads.RemoveEdge(spur, pruneOrphanNodes: false));
                var joint = roads.AddNode(new Vec3(440, 1.65f, 35));
                Link(east.EndNode, joint, RoadKind.Street);
                Link(joint, spurEnd, RoadKind.Street);
            });
            AssertHome(_city, true, false);
        }

        [Fact]
        public void RepeatedSnappingAndUtilityRefreshReuseBuffers()
        {
            Build(UtilityLineKind.WaterPipe);
            CheckSnappingAndRefresh();
            long before = GC.GetAllocatedBytesForCurrentThread();
            int snapped = CheckSnappingAndRefresh();
            Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
            Assert.Equal(512, snapped);

            int CheckSnappingAndRefresh()
            {
                int hits = 0;
                for (int i = 0; i < 128; i++)
                {
                    foreach (var point in SnapPoints)
                        if (_city.Utilities.TrySnapLine(UtilityLineKind.WaterPipe, point, 8, out _, out _)) hits++;
                    _city.Utilities.RefreshUtilities(_city.Hour);
                }
                return hits;
            }
        }

        private static readonly Vec3[] SnapPoints =
            { new Vec3(100, .6f, 80), new Vec3(140, .6f, 80), new Vec3(290, .6f, 80), new Vec3(58, .6f, 100) };

        private (int Id, System.Func<bool> Undo, System.Func<bool> Redo) Build(UtilityLineKind kind)
        {
            Assert.True(_city.TryBuildUtilityLine(kind, new UtilityAnchor(UtilityAnchorKind.RoadEdge, _west),
                new UtilityAnchor(UtilityAnchorKind.RoadEdge, _east),
                new[] { new Vec3(100, .6f, 80), new Vec3(200, .6f, 81), new Vec3(300, .6f, 80) },
                out int id, out var undo, out var redo));
            return (id, undo, redo);
        }

        private EntityId Link(EntityId a, EntityId b, RoadKind kind)
        {
            Assert.True(_roads.TryGetNode(a, out var start));
            Assert.True(_roads.TryGetNode(b, out var end));
            return _roads.AddEdge(a, b, CubicBezier3D.Line(start.Position, end.Position), kind);
        }

        private EntityId Place(BuildingModel model, float x, float z)
        {
            Assert.True(_city.Buildings.TryPlaceManual(model, new Vec2(x, z), 0, 1, out var command), model.ToString());
            return command.BuildingId;
        }

        private void AssertHome(CityEconomyV2 city, bool power, bool water)
        {
            city.Utilities.RefreshUtilities(city.Hour);
            var home = city.Buildings.GetSimulationRef(_home);
            Assert.Equal(power, home.Powered);
            Assert.Equal(water, home.Watered);
            Assert.Equal(water, home.Sewered);
        }
    }
}
