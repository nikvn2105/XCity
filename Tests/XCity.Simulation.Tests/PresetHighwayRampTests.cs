using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class PresetHighwayRampTests
    {
        [Theory]
        [InlineData(0, false)]
        [InlineData(2, true)]
        public void MergeMarkingUsesThePavedRibbonAndStopsBeforeTheLanding(int level, bool entrance)
        {
            var city = MakeFixture(level, out int x, out int z);
            Assert.Equal(RampQuote.Ready, city.QuotePresetRamp(x, z, level > 0, entrance, out var ramp, out _));
            var center = ramp.SampleOutward(.8f * ramp.TaperLength, out var bearing, out _, out _);
            var outside = center + bearing.Right * (HighwayRamp.HalfWidth + .1f);
            var landing = ramp.SampleOutward(ramp.Length - .5f, out _, out _, out _);

            Assert.True(ramp.CoversSurface(Tile(center), center, 0f, ramp.FlatStart));
            Assert.False(ramp.CoversSurface(Tile(outside), outside, 0f, ramp.FlatStart));
            Assert.False(ramp.CoversSurface(Tile(landing), landing, 0f, ramp.FlatStart));

            static int Tile(RoadPoint p) => CitySimulation.CellIndex((int)p.X, (int)p.Z);
        }

        [Fact]
        public void DiagonalRampCutsOnlyTheIntersectingSectionOfACurb()
        {
            Span<RoadPoint> ramp = stackalloc RoadPoint[]
            {
                new RoadPoint(0f, 0f), new RoadPoint(1f, 0f),
                new RoadPoint(3f, 2f), new RoadPoint(2f, 2f)
            };
            var a = new RoadPoint(0f, 1f);
            var b = new RoadPoint(4f, 1f);
            float start = 0f, end = 1f;
            Assert.True(RoadRibbonClip.ClipSegment(ramp, a, b, ref start, ref end));
            Assert.Equal(.25f, start, 4);
            Assert.Equal(.50f, end, 4);
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(0, true)]
        [InlineData(1, false)]
        [InlineData(2, false)]
        [InlineData(3, false)]
        [InlineData(3, true)]
        public void RampJoinsParallelLanesAndHasAContinuousBoundedGrade(int level, bool entrance)
        {
            var city = MakeFixture(level, out int x, out int z);
            Assert.Equal(RampQuote.Ready, city.QuotePresetRamp(x, z, level > 0, entrance, out var shape, out int cost));
            Assert.True(cost > 0);
            Assert.True(city.TryBuildPresetRamp(x, z, level > 0, entrance));
            shape = Assert.Single(city.HighwayRamps).Value;
            Assert.Equal(1, shape.Heading);
            Assert.Equal(entrance, shape.Saved.entrance);

            float high = shape.Height(0f), low = shape.Height(shape.Length);
            Assert.Equal(level * ElevatedHighway.LevelRise, high - low, 2);
            Assert.Equal(high, shape.Height(shape.FlatStart), 4);
            Assert.Equal(low, shape.Height(shape.FlatEnd), 4);
            var begin = shape.SampleOutward(0f, out var atHighway, out _, out float startGrade);
            var end = shape.SampleOutward(shape.Length, out var atRoad, out _, out float endGrade);
            Assert.True(RoadPoint.Dot(atHighway, atRoad) > .999f);
            Assert.Equal(0f, startGrade);
            Assert.Equal(0f, endGrade);
            Assert.True(end.Z < begin.Z);
            for (float m = 0f; m <= shape.Length; m += .25f)
            {
                shape.SampleOutward(m, out _, out _, out float grade);
                Assert.InRange(grade, -HighwayRamp.MaximumGrade - .001f, .001f);
            }

            var geometry = level > 0 ? city.ElevatedHighways[shape.Parent].Geometry : city.Highways[shape.Parent];
            var route = new List<HighwayLeg>();
            var endpoint = geometry.Offset(entrance ? 1f : 0f, 0f, out _);
            Assert.True(city.TryFindPresetRampRoute(shape, endpoint, route));
            Assert.Equal(2, route.Count);
            Assert.Same(shape, route[entrance ? 0 : 1].Preset);
            var from = route[0].Sample(route[0].Length, true, out float y, out var first, out float grade1);
            var to = route[1].Sample(0f, true, out float y2, out var second, out float grade2);
            Assert.InRange((from - to).Length, 0f, .003f);
            Assert.InRange(Math.Abs(y - y2), 0f, .002f);
            Assert.Equal(grade1, grade2, 3);
            Assert.True(RoadPoint.Dot(first, second) > .999f);

            if (level >= 2) Assert.NotEmpty(shape.Piers);
            foreach (int key in shape.Piers.Keys)
                Assert.Equal(CellType.Empty, city.GetCell(key / CitySimulation.GridSize, key % CitySimulation.GridSize).Type);
        }

        [Fact]
        public void WrongWayCollectorIsRejected()
        {
            var city = MakeFixture(0, out int x, out int z, roadType: RoadType.OneWay, reverse: true);
            Assert.Equal(RampQuote.Direction, city.QuotePresetRamp(x, z, false, false, out _, out _));
            Assert.Empty(city.HighwayRamps);
        }

        [Fact]
        public void HighRampNeedsAFlatTakeoffAndRoomToReachGrade()
        {
            var city = MakeFixture(3, out int x, out int z, collectorLength: 61);
            Assert.Equal(RampQuote.Level, city.QuotePresetRamp(x - 30, z, true, false, out _, out _));
            Assert.Equal(RampQuote.Length, city.QuotePresetRamp(x, z, true, false, out _, out _));
        }

        [Fact]
        public void SaveReloadAndDemolitionPreserveRoadsAndPiers()
        {
            var city = MakeFixture(2, out int x, out int z);
            Assert.True(city.TryBuildPresetRamp(x, z, true, false));
            var prior = Assert.Single(city.HighwayRamps).Value;
            var save = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(save);
            Assert.True(CitySimulation.TryRestore(save, out var restored));
            var ramp = Assert.Single(restored.HighwayRamps).Value;
            Assert.Equal(prior.Piers.OrderBy(pair => pair.Key), ramp.Piers.OrderBy(pair => pair.Key));
            Assert.False(restored.RemoveElevatedHighway(ramp.Parent));
            Assert.True(restored.TryRemovePresetRamp(x, z));
            Assert.Empty(restored.HighwayRamps);
            Assert.Single(restored.ElevatedHighways);
            Assert.Equal(CellType.Road, restored.GetCell(ramp.Saved.road / CitySimulation.GridSize,
                ramp.Saved.road % CitySimulation.GridSize).Type);
            Assert.True(restored.TryUndoBuild());
            Assert.Single(restored.HighwayRamps);
        }

        [Fact]
        public void ElevatedBranchCanCrossRailWithoutPlacingAPierOnIt()
        {
            var city = MakeFixture(3, out int x, out int z);
            Assert.Equal(RampQuote.Ready, city.QuotePresetRamp(x, z, true, false, out var plan, out _));
            int overRail = plan.Piers.Keys.First(key => plan.Height(plan.Piers[key]) > ElevatedHighway.RailClearance + .7f);
            int rx = overRail / CitySimulation.GridSize, rz = overRail % CitySimulation.GridSize;
            Assert.True(city.TryBuildRail(new[] { (rx, rz), (rx + 1, rz) }));
            Assert.True(city.TryBuildPresetRamp(x, z, true, false));
            var installed = Assert.Single(city.HighwayRamps).Value;
            Assert.Contains(overRail, installed.Tiles.Keys);
            Assert.DoesNotContain(overRail, installed.Piers.Keys);
            Assert.Equal(CellType.Rail, city.GetCell(rx, rz).Type);
        }

        [Theory]
        [InlineData(0, false, 16, 34)]
        [InlineData(0, true, -16, -34)]
        [InlineData(3, false, 22, 43)]
        public void FreeRampJoinsAnSLaneAndAcceptsVehicleTravel(int level, bool entrance, int bend, int reach)
        {
            var city = MakeFixture(level, out int x, out int z);
            int gx = x + bend, gz = z - 3, tx = x + reach, tz = z - 6;
            Assert.Equal(RampQuote.Ready, city.QuoteFreeRamp(x, z, level > 0, entrance, gx, gz, tx, tz,
                out var plan, out int cost));
            Assert.True(cost > 0);
            Assert.True(city.TryBuildFreeRamp(x, z, level > 0, entrance, gx, gz, tx, tz));
            var ramp = Assert.Single(city.HighwayRamps).Value;
            Assert.Equal(CitySimulation.CellIndex(gx, gz) + 1, ramp.Saved.guidePlusOne);
            Assert.Equal(CitySimulation.CellIndex(tx, tz), ramp.Saved.road);
            Assert.Equal(1, ramp.Heading);
            Assert.Equal(0f, GradeAt(0f));
            Assert.Equal(0f, GradeAt(ramp.Length));
            Assert.All(Enumerable.Range(0, 101), i =>
                Assert.InRange(Math.Abs(GradeAt(ramp.Length * i / 100f)), 0f, HighwayRamp.MaximumGrade + .001f));
            RoadPoint end = ramp.SampleOutward(ramp.Length, out var facing, out _, out _);
            Assert.Equal(tx + .5f, end.X, 3);
            Assert.Equal(tz + .5f - HighwayRamp.StreetLane, end.Z, 3);
            Assert.Equal(entrance ? -1f : 1f, facing.X, 3);

            var legs = new List<HighwayLeg>();
            var geometry = level > 0 ? city.ElevatedHighways[ramp.Parent].Geometry : city.Highways[ramp.Parent];
            Assert.True(city.TryFindPresetRampRoute(ramp, geometry.Offset(entrance ? 1f : 0f, 0f, out _), legs));
            var branch = legs[entrance ? 0 : legs.Count - 1];
            Assert.Same(ramp, branch.Preset);
            var prior = branch.Sample(0f, true, out _, out var previousDirection, out _);
            for (int i = 1; i <= 96; i++)
            {
                var point = branch.Sample(branch.Length * i / 96f, true, out _, out var heading, out _);
                Assert.True(RoadPoint.Dot(point - prior, previousDirection) > 0f);
                Assert.True(RoadPoint.Dot(heading, previousDirection) > .97f);
                prior = point;
                previousDirection = heading;
            }

            var streetPath = new List<int>();
            Assert.True(city.Roads.TryFindPath(entrance ? tx - 1 : tx, tz, entrance ? tx : tx + 1, tz, streetPath));
            Assert.Equal(1, Assert.Single(streetPath));
            float GradeAt(float s)
            {
                ramp.SampleOutward(s, out _, out _, out float grade);
                return grade;
            }
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(2, false)]
        [InlineData(0, true)]
        public void FreeRampConnectsToAOneWayDeadEndAndSurvivesReload(int level, bool entrance)
        {
            var city = MakeFixture(level, out int x, out int z, roadType: RoadType.OneWay,
                collectorStart: entrance ? 0 : 79, collectorLength: entrance ? 12 : 15);
            int targetX = x + (entrance ? -34 : 34), targetZ = z - 6;
            Assert.Equal(entrance ? RoadConnections.West : RoadConnections.East,
                city.Roads.SurfaceConnections(targetX, targetZ));
            Assert.Equal(RampQuote.Ready, city.QuoteAutomaticFreeRamp(x, z, level > 0, entrance, targetX, targetZ,
                out var preview, out _));
            Assert.True(city.TryBuildAutomaticFreeRamp(x, z, level > 0, entrance, targetX, targetZ));
            var ramp = Assert.Single(city.HighwayRamps).Value;
            Assert.Equal(preview.Saved.guidePlusOne, ramp.Saved.guidePlusOne);
            Assert.Equal(1, ramp.Heading);
            var directions = new List<int>();
            Assert.True(city.Roads.TryFindPath(entrance ? targetX - 1 : targetX, targetZ,
                entrance ? targetX : targetX + 1, targetZ, directions));
            Assert.Equal(1, Assert.Single(directions));
            var legs = new List<HighwayLeg>();
            var highway = level > 0 ? city.ElevatedHighways[ramp.Parent].Geometry : city.Highways[ramp.Parent];
            Assert.True(city.TryFindPresetRampRoute(ramp, highway.Offset(entrance ? 1f : 0f, 0f, out _), legs));
            Assert.Same(ramp, legs[entrance ? 0 : legs.Count - 1].Preset);
            var snapshot = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(snapshot);
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            Assert.Equal(ramp.Saved.road, Assert.Single(loaded.HighwayRamps).Value.Saved.road);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void FreeRampRejectsADeadEndWithTheWrongOneWayFlow(bool entrance)
        {
            var city = MakeFixture(0, out int x, out int z, roadType: RoadType.OneWay, reverse: true,
                collectorStart: entrance ? 0 : 79, collectorLength: entrance ? 12 : 15);
            Assert.Equal(RampQuote.Direction, city.QuoteAutomaticFreeRamp(x, z, false, entrance,
                x + (entrance ? -34 : 34), z - 6, out _, out _));
        }

        [Fact]
        public void AutomaticRampDistinguishesInvalidTargetsAndObstructions()
        {
            var city = MakeFixture(0, out int x, out int z);
            Assert.Equal(RampQuote.Road, Quote(x + 34, z - 5));
            Assert.Equal(RampQuote.Side, Quote(x - 24, z - 6));

            var clear = city.QuoteAutomaticFreeRamp(x, z, false, false, x + 34, z - 6, out _, out _);
            Assert.Equal(RampQuote.Ready, clear);
            int barrierX = x + 18;
            Assert.True(city.TryBuildRoad(Enumerable.Range(z - 6, 6).Select(zz => (barrierX, zz)), RoadType.Street));
            Assert.Equal(RampQuote.RoadBlocked, Quote(x + 34, z - 6));
            Assert.Empty(city.HighwayRamps);

            RampQuote Quote(int tx, int tz) =>
                city.QuoteAutomaticFreeRamp(x, z, false, false, tx, tz, out _, out _);
        }

        [Fact]
        public void AutomaticRampExplainsExcessiveRangeAndGrade()
        {
            var city = MakeFixture(3, out int x, out int z, collectorLength: 112);
            Assert.Equal(RampQuote.TooFar, city.QuoteAutomaticFreeRamp(x, z, true, false, x + 66, z - 6,
                out _, out _));
            Assert.Equal(RampQuote.Grade, city.QuoteAutomaticFreeRamp(x, z, true, false, x + 21, z - 6,
                out _, out _));
        }

        [Fact]
        public void AutomaticRampFindsADifferentBendForTheSameRoadEnd()
        {
            var city = MakeFixture(0, out int x, out int z);
            Assert.Equal(RampQuote.Curvature, city.QuoteFreeRamp(x, z, false, false, x + 5, z - 4,
                x + 24, z - 6, out _, out _));
            Assert.Equal(RampQuote.Ready, city.QuoteAutomaticFreeRamp(x, z, false, false, x + 24, z - 6,
                out _, out _));
        }

        [Fact]
        public void FreeRampRejectsWrongWayCollectorAndTightCurve()
        {
            var wrongWay = MakeFixture(0, out int x, out int z, roadType: RoadType.OneWay, reverse: true);
            Assert.Equal(RampQuote.Direction, wrongWay.QuoteFreeRamp(x, z, false, false, x + 16, z - 3, x + 34, z - 6,
                out var invalidDirection, out _));
            Assert.NotNull(invalidDirection);
            Assert.Empty(wrongWay.HighwayRamps);

            var city = MakeFixture(0, out x, out z);
            Assert.Equal(RampQuote.Curvature, city.QuoteFreeRamp(x, z, false, false, x + 5, z - 4, x + 24, z - 6,
                out var tight, out _));
            Assert.InRange(tight.BadCurveStart, 0f, tight.BadCurveEnd);
            Assert.True(tight.BadCurveEnd > tight.BadCurveStart);
            Assert.False(city.TryBuildFreeRamp(x, z, false, false, x + 5, z - 4, x + 24, z - 6));
        }

        [Fact]
        public void FreeRampRejectsGradeThatCannotFitBetweenTheFlatEnds()
        {
            var city = MakeFixture(3, out int x, out int z);
            Assert.Equal(RampQuote.Grade, city.QuoteFreeRamp(x, z, true, false, x + 10, z - 3, x + 21, z - 6,
                out var steep, out _));
            Assert.NotNull(steep);
            Assert.False(steep.FitsGrade);
            Assert.Empty(city.HighwayRamps);
        }

        [Fact]
        public void FreeGeometryRoundTripsAndSchema56StillLoadsPresetRamps()
        {
            var city = MakeFixture(2, out int x, out int z);
            Assert.True(city.TryBuildFreeRamp(x, z, true, false, x + 16, z - 3, x + 34, z - 6));
            var save = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(save);
            Assert.True(CitySimulation.TryRestore(save, out var restored));
            var prior = Assert.Single(city.HighwayRamps).Value;
            var ramp = Assert.Single(restored.HighwayRamps).Value;
            Assert.Equal(prior.Saved.guidePlusOne, ramp.Saved.guidePlusOne);
            Assert.Equal(prior.Piers.OrderBy(p => p.Key), ramp.Piers.OrderBy(p => p.Key));
            Assert.Equal(prior.Length, ramp.Length);
            for (int i = 0; i <= 8; i++)
                Assert.Equal(prior.SampleOutward(prior.Length * i / 8f, out _, out _, out _),
                    ramp.SampleOutward(ramp.Length * i / 8f, out _, out _, out _));
            save.schemaVersion = 56;
            Assert.False(CitySimulation.TryRestore(save, out _));

            var legacy = MakeFixture(1, out x, out z);
            Assert.True(legacy.TryBuildPresetRamp(x, z, true, false));
            var legacySave = legacy.CreateSnapshot();
            legacySave.schemaVersion = 56;
            Assert.True(CitySimulation.TryRestore(legacySave, out restored));
            Assert.Equal(0, Assert.Single(restored.HighwayRamps).Value.Saved.guidePlusOne);

            legacySave.highwayRamps = null;
            UnityJsonSaveTests.LikeJsonUtility(legacySave);
            Assert.True(CitySimulation.TryRestore(legacySave, out restored));
            Assert.Empty(restored.HighwayRamps);
        }

        [Theory]
        [InlineData(false, 0)]
        [InlineData(true, 2)]
        public void UnifiedTapOrderJoinsTheOneWayDeadEndAndBuildsOnlyOnConfirmation(bool entrance, int level)
        {
            var city = MakeFixture(level, out int x, out int z, roadType: RoadType.OneWay,
                collectorStart: entrance ? 0 : 79, collectorLength: entrance ? 12 : 15);
            int tx = x + (entrance ? -34 : 34), tz = z - 6;
            int balance = city.Money;
            RampQuote quote = entrance
                ? city.QuoteUnifiedRamp(tx, tz, false, x, z, level > 0, out var ramp, out int cost)
                : city.QuoteUnifiedRamp(x, z, level > 0, tx, tz, false, out ramp, out cost);
            Assert.Equal(RampQuote.Ready, quote);
            Assert.True(cost > 0);
            Assert.Equal(entrance, ramp.Saved.entrance);
            Assert.Equal(1, ramp.Heading);
            Assert.Empty(city.HighwayRamps);
            Assert.Equal(balance, city.Money);
            Assert.True(city.TryBuildUnifiedRamp(ramp, 0));

            var installed = Assert.Single(city.HighwayRamps).Value;
            var road = new List<int>();
            Assert.True(city.Roads.TryFindPath(entrance ? tx - 1 : tx, tz, entrance ? tx : tx + 1, tz, road));
            Assert.Equal(1, Assert.Single(road));
            var highway = level > 0 ? city.ElevatedHighways[ramp.Parent].Geometry : city.Highways[ramp.Parent];
            var legs = new List<HighwayLeg>();
            Assert.True(city.TryFindPresetRampRoute(installed, highway.Offset(entrance ? 1f : 0f, 0f, out _), legs));
            Assert.Same(installed, legs[entrance ? 0 : legs.Count - 1].Preset);
            Assert.Equal(RampQuote.RampBlocked, city.QuoteUnifiedRampStart(x, z, level > 0, out _));
            Assert.True(city.TryUndoBuild());
            Assert.Empty(city.HighwayRamps);
            Assert.Equal(balance, city.Money);
        }

        [Fact]
        public void CurveAdjustsTheGuideButKeepsBothLanesAndRoundTrips()
        {
            var city = MakeFixture(0, out int x, out int z);
            Assert.Equal(RampQuote.Ready, city.QuoteUnifiedRamp(x, z, false, x + 34, z - 6, false, out var original, out _));
            int bend = Enumerable.Range(-4, 9).First(offset => offset != 0 &&
                city.QuoteUnifiedRampCurve(original, offset, out _, out _) == RampQuote.Ready);
            Assert.Equal(RampQuote.Ready, city.QuoteUnifiedRampCurve(original, bend, out var adjusted, out _));
            Assert.NotEqual(original.Saved.guidePlusOne, adjusted.Saved.guidePlusOne);
            Assert.Equal(original.Saved.attachment, adjusted.Saved.attachment);
            Assert.Equal(original.Saved.road, adjusted.Saved.road);
            Assert.Equal(original.Saved.forward, adjusted.Saved.forward);
            Assert.Equal(original.Heading, adjusted.Heading);
            Assert.Equal(original.SampleOutward(0, out _, out _, out _), adjusted.SampleOutward(0, out _, out _, out _));
            var originalEnd = original.SampleOutward(original.Length, out _, out _, out _);
            var adjustedEnd = adjusted.SampleOutward(adjusted.Length, out _, out _, out _);
            Assert.InRange((originalEnd - adjustedEnd).Length, 0f, .001f);
            Assert.Equal(RampQuote.Ready, city.QuoteUnifiedRampCurve(original, 0, out var reset, out _));
            Assert.Equal(original.Saved.guidePlusOne, reset.Saved.guidePlusOne);
            Assert.True(city.TryBuildUnifiedRamp(original, bend));
            var save = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(save);
            Assert.True(CitySimulation.TryRestore(save, out var restored));
            Assert.Equal(adjusted.Saved.guidePlusOne, Assert.Single(restored.HighwayRamps).Value.Saved.guidePlusOne);
        }

        [Fact]
        public void UnifiedRampFollowsTheNearestValidHighwayTileAndRejectsReverseTraffic()
        {
            var city = MakeFixture(0, out int x, out int z, roadType: RoadType.OneWay,
                reverse: true, collectorStart: 79, collectorLength: 15);
            Assert.Equal(RampQuote.Direction, city.QuoteUnifiedRamp(x, z, false, x + 34, z - 6, false, out _, out _));
            city = MakeFixture(0, out x, out z, roadType: RoadType.OneWay, collectorStart: 79, collectorLength: 15);
            Assert.Equal(RampQuote.Ready, city.QuoteUnifiedRamp(x, z + 2, false, x + 34, z - 6, false, out var ramp, out _));
            Assert.Equal(CitySimulation.CellIndex(x, z + 1), ramp.Saved.attachment);
            Assert.Equal(1, ramp.Heading);
        }

        [Fact]
        public void UnifiedRampCanTurnIntoAPerpendicularStreet()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (left, bottom) = NetworkTests.FindLand(183, 80, 21);
            var city = new CitySimulation { Sandbox = true };
            int x = left + 35, z = bottom + 17;
            Assert.True(city.TryBuildRoad(Enumerable.Range(left, 78).Select(col => (col, z + 1)), RoadType.Highway));
            int tx = x + 30, start = z - 15;
            Assert.True(city.TryBuildRoad(Enumerable.Range(start, 7).Select(row => (tx, row)), RoadType.Street));
            Assert.Equal(RampQuote.Ready, city.QuoteUnifiedRamp(x, z, false, tx, start + 2, false, out var plan, out _));
            Assert.Equal(2, plan.Heading);
            Assert.True(city.TryBuildUnifiedRamp(plan, 0));
        }

        private static CitySimulation MakeFixture(int level, out int x, out int z,
            RoadType roadType = RoadType.Street, bool reverse = false, int collectorLength = 110, int collectorStart = 0)
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (left, bottom) = NetworkTests.FindLand(183, 112, 12);
            var city = new CitySimulation { Sandbox = true };
            int center = bottom + 9;
            x = left + 45;
            z = center - 1;
            if (level > 0)
            {
                var segment = new RoadSegment(left + .5f, center + .5f,
                    left + 44.5f, center + .5f, left + 88.5f, center + .5f, RoadType.Highway);
                Assert.True(city.TryBuildElevatedHighway(segment, (byte)level, out _));
            }
            else Assert.True(city.TryBuildRoad(Enumerable.Range(left, 89).Select(i => (i, center)), RoadType.Highway));
            var collector = Enumerable.Range(left + collectorStart, collectorLength).Select(i => (i, bottom + 2));
            Assert.True(city.TryBuildRoad(reverse ? collector.Reverse() : collector, roadType));
            return city;
        }
    }
}
