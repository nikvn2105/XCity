using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2ZoneStripTests
    {
        [Fact]
        public void OverlappingStreetFrontagesPickTheLotUnderTheBrushAndInspector()
        {
            var roads = new RoadNetworkV2();
            AddRoad(roads, CubicBezier3D.Line(new Vec3(40, 0, 60), new Vec3(120, 0, 60)));
            var second = AddRoad(roads, CubicBezier3D.Line(new Vec3(41, 0, 83), new Vec3(121, 0, 83)));
            var zones = new ZoneStripSystem(roads);
            zones.SyncWithRoadNetwork();
            var selection = new HashSet<EntityId>();
            foreach (sbyte side in new sbyte[] { -1, 1 })
            {
                Assert.True(zones.TryGetSlot(second, side, 5, 0, out var frontage));
                var position = frontage.Footprint.Center;
                Assert.True(zones.TryPickSlot(position, 0, false, out var inspected));
                Assert.Equal(frontage.Id, inspected.Id);
                selection.Clear();
                zones.CollectPaintSlots(position, 1, false, selection);
                Assert.Equal(frontage.Id, Assert.Single(selection));
            }
        }

        [Fact]
        public void BrushSelectsTheRequestedDepthAtBothEndsAndSidesOfACurve()
        {
            var network = new RoadNetworkV2();
            var edge = AddRoad(network, QuarterTurn(75));
            var zones = new ZoneStripSystem(network);
            zones.SyncWithRoadNetwork();
            Assert.True(network.TryGetEdge(edge, out var road));
            ushort last = (ushort)(Math.Floor(road.Length / ZoneStripSystem.ZoneUnit) - 1);
            var selection = new HashSet<EntityId>();
            foreach (sbyte side in new sbyte[] { -1, 1 })
            foreach (ushort col in new ushort[] { 0, last })
            {
                Assert.True(zones.TryGetSlot(edge, side, col, 0, out var front));
                selection.Clear();
                zones.CollectPaintSlots(front.Footprint.Center, 1, false, selection);
                Assert.Equal(front.Id, Assert.Single(selection));
                zones.CollectPaintSlots(front.Footprint.Center, 4, false, selection);
                Assert.Equal(4, selection.Count);
                foreach (var id in selection)
                {
                    Assert.True(zones.TryGetSlot(id, out var lot));
                    Assert.Equal(col, lot.Col);
                    Assert.Equal(side, lot.Side);
                    Assert.Equal(ZoneCategory.None, lot.Category);
                }
                zones.CollectPaintSlots(front.Footprint.Center, 1, true, selection);
                Assert.Equal((last + 1) * ZoneStripSystem.MaxDepth, selection.Count);
            }
        }

        [Fact]
        public void StraightFortyMeterStreetHasTenColumnsOnEachSide()
        {
            var network = new RoadNetworkV2();
            var street = AddRoad(network, CubicBezier3D.Line(new Vec3(40, 0, 60), new Vec3(80, 0, 60)));
            var highway = AddRoad(network, CubicBezier3D.Line(new Vec3(40, 0, 120), new Vec3(80, 0, 120)), RoadKind.Highway);
            var elevated = AddRoad(network, CubicBezier3D.Line(new Vec3(40, 10, 160), new Vec3(80, 10, 160)),
                elevation: RoadElevationMode.Elevated);
            var zones = new ZoneStripSystem(network);
            zones.SyncWithRoadNetwork();

            Assert.Equal(20 * ZoneStripSystem.MaxDepth, zones.SlotCount);
            for (sbyte side = -1; side <= 1; side += 2)
            for (ushort col = 0; col < 10; col++)
            for (byte row = 0; row < ZoneStripSystem.MaxDepth; row++)
            {
                Assert.True(zones.TryGetSlot(street, side, col, row, out var slot));
                Assert.False(slot.Blocked);
                Assert.InRange(MathF.Abs(42f + col * 4 - slot.Footprint.Center.X), 0, .01f);
                Assert.Equal(60f - side * (RoadProfile.Get(RoadKind.Street).HalfWidth + (row + .5f) * 4), slot.Footprint.Center.Z, 3);
            }
            Assert.False(zones.TryGetSlot(highway, 1, 0, 0, out _));
            Assert.False(zones.TryGetSlot(elevated, 1, 0, 0, out _));
            AssertNoActiveOverlaps(zones);
        }

        [Fact]
        public void TightBendFansOutAndBlocksTheCompressedInside()
        {
            var network = new RoadNetworkV2();
            var arc = QuarterTurn(6.2f);
            float minimum = RoadProfile.Get(RoadKind.Street).MinTurnRadius;
            Assert.InRange(arc.MinHorizontalRadius(), minimum, minimum + .25f);
            var edge = AddRoad(network, arc);
            var zones = new ZoneStripSystem(network);
            zones.SyncWithRoadNetwork();

            Assert.True(zones.TryGetSlot(edge, 1, 0, 0, out var outerFirst));
            Assert.True(zones.TryGetSlot(edge, 1, 1, 0, out var outerNext));
            Assert.False(outerFirst.Blocked);
            Assert.False(outerNext.Blocked);
            Assert.True(Vec2.Distance(outerFirst.Footprint.Center, outerNext.Footprint.Center) > ZoneStripSystem.ZoneUnit);
            Assert.True(zones.TryGetSlot(edge, -1, 0, 0, out var innerFirst));
            Assert.True(zones.TryGetSlot(edge, -1, 1, 0, out var innerNext));
            Assert.True(innerFirst.Blocked || innerNext.Blocked);
            AssertNoActiveOverlaps(zones);
        }

        [Fact]
        public void ObliqueFourWayJunctionClearsItsSidewalkAndKeepsNonOverlappingSlots()
        {
            var network = new RoadNetworkV2();
            var center = new Vec3(180, 0, 180);
            var node = network.AddNode(center);
            var arms = new[]
            {
                new Vec3(70, 0, 16), new Vec3(28, 0, 58), new Vec3(-66, 0, -22), new Vec3(-24, 0, -60)
            };
            foreach (var arm in arms)
            {
                var end = center + arm;
                network.AddEdge(node, network.AddNode(end), CubicBezier3D.Line(center, end), RoadKind.Street);
            }
            var zones = new ZoneStripSystem(network);
            zones.SyncWithRoadNetwork();
            var outer = JunctionSolver.Solve(network, node).OuterPolygon;
            var outline = Array.ConvertAll(outer, p => new Vec2(p.X, p.Z));
            Assert.True(outline.Length > 4);
            var active = AssertNoActiveOverlaps(zones);
            Assert.NotEmpty(active);
            Assert.True(active.Count < zones.SlotCount);
            foreach (var slot in active) Assert.False(Geometry2D.OverlapsPolygon(slot.Footprint, outline));
        }

        [Theory]
        [InlineData(0, true)]
        [InlineData(1, false)]
        public void NearerFrontageThenLowerEdgeIdWinsAndAnObstacleCanRemoveTheWinner(byte lowerRow, bool lowerWins)
        {
            var network = new RoadNetworkV2();
            float halfWidth = RoadProfile.Get(RoadKind.Street).HalfWidth;
            float spacing = 2 * halfWidth + ZoneStripSystem.ZoneUnit * (lowerRow + 1);
            var lower = AddRoad(network, CubicBezier3D.Line(new Vec3(60, 0, 80), new Vec3(100, 0, 80)));
            var higher = AddRoad(network, CubicBezier3D.Line(new Vec3(60, 0, 80 + spacing), new Vec3(100, 0, 80 + spacing)));
            bool blocked = false;
            float contactZ = 80 + spacing - halfWidth - ZoneStripSystem.ZoneUnit / 2;
            var zones = new ZoneStripSystem(network, isObstacle: box => blocked &&
                Vec2.DistanceSq(box.Center, new Vec2(62, contactZ)) < .01f);
            zones.SyncWithRoadNetwork();

            Assert.True(zones.TryGetSlot(lower, -1, 0, lowerRow, out var first));
            Assert.True(zones.TryGetSlot(higher, 1, 0, 0, out var second));
            Assert.Equal(!lowerWins, first.Blocked);
            Assert.Equal(lowerWins, second.Blocked);
            blocked = true;
            zones.ResolveOverlaps();
            Assert.True(zones.TryGetSlot(first.Id, out first));
            Assert.True(zones.TryGetSlot(second.Id, out second));
            Assert.True(first.Blocked);
            Assert.True(second.Blocked);
            AssertNoActiveOverlaps(zones);
        }

        [Fact]
        public void NearbyGroundRoadBlocksSlotsWhileTheSameElevatedRoadLeavesThemUsable()
        {
            var network = new RoadNetworkV2();
            var street = AddRoad(network, CubicBezier3D.Line(new Vec3(40, 0, 60), new Vec3(80, 0, 60)));
            var obstruction = AddRoad(network, CubicBezier3D.Line(new Vec3(40, 0, 74), new Vec3(80, 0, 74)), RoadKind.Highway);
            var zones = new ZoneStripSystem(network);
            zones.SyncWithRoadNetwork();
            Assert.True(zones.TryGetSlot(street, -1, 0, 1, out var ground));
            Assert.True(ground.Blocked);

            Assert.True(network.RemoveEdge(obstruction));
            AddRoad(network, CubicBezier3D.Line(new Vec3(40, 10, 74), new Vec3(80, 10, 74)), RoadKind.Highway, RoadElevationMode.Elevated);
            zones.SyncWithRoadNetwork();
            Assert.True(zones.TryGetSlot(ground.Id, out var under));
            Assert.False(under.Blocked);
        }

        [Fact]
        public void TerrainBlocksWetCornersAndOversteepDrySlots()
        {
            var terrain = new ContinuousHeightmap(41);
            for (int x = 0; x < terrain.VertexResolution; x++)
            for (int z = 0; z < terrain.VertexResolution; z++)
            {
                float pointZ = z * terrain.VertexSpacing;
                float height = pointZ >= 76 ? -1f : 1f + Math.Max(0, 64 - pointZ);
                terrain.SetHeight(x * terrain.VertexResolution + z, height);
            }
            var network = new RoadNetworkV2(terrain.WorldSize);
            var edge = AddRoad(network, CubicBezier3D.Line(new Vec3(40, 1, 64), new Vec3(80, 1, 64)));
            var zones = new ZoneStripSystem(network, terrain);
            zones.SyncWithRoadNetwork();

            Assert.True(zones.TryGetSlot(edge, -1, 0, 0, out var wet));
            Assert.True(terrain.IsLand(wet.Footprint.Center.X, wet.Footprint.Center.Z));
            Assert.False(terrain.IsLand(wet.Footprint.Center.X, wet.Footprint.Center.Z + wet.Footprint.HalfDepth));
            Assert.True(wet.Blocked);
            Assert.True(zones.TryGetSlot(edge, 1, 0, 0, out var steep));
            Assert.True(terrain.IsLand(steep.Footprint.Center.X, steep.Footprint.Center.Z));
            Assert.True(terrain.SampleSlope(steep.Footprint.Center.X, steep.Footprint.Center.Z) > .5f);
            Assert.True(steep.Blocked);
            Assert.Equal(terrain.SampleHeight(steep.Footprint.Center.X, steep.Footprint.Center.Z), steep.GroundY);
        }

        [Fact]
        public void SplittingAndUndoingTransfersPaintAlongTheOriginalRoadAndReleasesOldParcels()
        {
            var network = new RoadNetworkV2();
            var original = AddRoad(network, CubicBezier3D.Line(new Vec3(60, 0, 100), new Vec3(140, 0, 100)));
            var unrelated = AddRoad(network, CubicBezier3D.Line(new Vec3(60, 0, 50), new Vec3(140, 0, 50)));
            var zones = new ZoneStripSystem(network);
            zones.SyncWithRoadNetwork();
            Assert.True(zones.TryGetSlot(unrelated, -1, 0, 0, out var unchanged));
            Assert.Equal(20 * ZoneStripSystem.MaxDepth, zones.FillEdgeSide(original, -1, ZoneCategory.Commercial, ZoneDensity.High));
            Assert.True(zones.TryAllocateParcel(original, -1, 0, 1, 1, new EntityId(7, 1), out var oldParcel));
            var req = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(new Vec3(100, 0, 70), new Vec3(100, 0, 135)), Kind = RoadKind.Street
            };
            Assert.True(RoadBuilderV2.QuoteRoad(network, null, req, out var plan), plan.Failure.ToString());
            Assert.Single(plan.SplitEdges);
            Assert.True(RoadBuilderV2.CommitRoad(network, null, plan, out var undo));
            zones.SyncWithRoadNetwork();

            Assert.False(network.TryGetEdge(original, out _));
            Assert.False(zones.TryGetParcel(oldParcel.Id, out _));
            Assert.True(zones.TryGetSlot(unchanged.Id, out _));
            int inherited = 0;
            var slotIds = new List<EntityId>();
            zones.CopySlotIds(slotIds);
            foreach (var id in slotIds)
            {
                Assert.True(zones.TryGetSlot(id, out var slot));
                Assert.True(network.TryGetEdge(slot.EdgeId, out var road));
                if (slot.EdgeId != unrelated && road.Curve.P0.Z == road.Curve.P3.Z && slot.Side < 0)
                {
                    Assert.Equal(ZoneCategory.Commercial, slot.Category);
                    Assert.Equal(ZoneDensity.High, slot.Density);
                    inherited++;
                }
                else Assert.Equal(ZoneCategory.None, slot.Category);
                Assert.False(slot.OccupyingBuilding.IsValid);
            }
            Assert.True(inherited > 0);
            Assert.True(undo.Undo());
            zones.SyncWithRoadNetwork();
            Assert.True(zones.TryGetSlot(original, -1, 1, 0, out var restored));
            Assert.Equal(ZoneCategory.Commercial, restored.Category);
            Assert.True(network.RemoveEdge(original));
            zones.SyncWithRoadNetwork();
            Assert.False(zones.TryGetSlot(restored.Id, out _));
            Assert.Equal(40 * ZoneStripSystem.MaxDepth, zones.SlotCount);
        }

        [Fact]
        public void BrushAndRotatedBoxPaintOnlyTheirActualFootprints()
        {
            var network = new RoadNetworkV2();
            var edge = AddRoad(network, QuarterTurn(48));
            var zones = new ZoneStripSystem(network);
            zones.SyncWithRoadNetwork();
            Assert.True(zones.TryGetSlot(edge, 1, 1, 0, out var a));
            Assert.True(zones.TryGetSlot(edge, 1, 3, 1, out var b));
            Assert.Equal(1, zones.AssignZoneInBrush(a.Footprint.Center, .2f, ZoneCategory.Residential, ZoneDensity.Low));
            var brush = Obb2D.FromAngle(b.Footprint.Center, .55f, .22f, .81f);
            Assert.Equal(1, zones.AssignZoneInObb(brush, ZoneCategory.Industrial, ZoneDensity.High));
            Assert.True(zones.TryGetSlot(a.Id, out a));
            Assert.True(zones.TryGetSlot(b.Id, out b));
            Assert.Equal(ZoneCategory.Residential, a.Category);
            Assert.Equal(ZoneDensity.Low, a.Density);
            Assert.Equal(ZoneCategory.Industrial, b.Category);
            Assert.Equal(ZoneDensity.High, b.Density);
            Assert.True(zones.FillEdgeSide(edge, 1, ZoneCategory.Commercial, ZoneDensity.Medium) > 2);
            Assert.True(zones.TryGetSlot(b.Id, out b));
            Assert.Equal(ZoneCategory.Commercial, b.Category);
        }

        [Theory]
        [InlineData(false, 1, 1)]
        [InlineData(false, 1, 2)]
        [InlineData(false, 2, 2)]
        [InlineData(false, 3, 3)]
        [InlineData(false, 4, 4)]
        [InlineData(true, 1, 1)]
        [InlineData(true, 1, 2)]
        [InlineData(true, 2, 2)]
        [InlineData(true, 3, 3)]
        [InlineData(true, 4, 4)]
        public void ParcelsKeepStandardDimensionsAndFaceTheRoad(bool curved, byte width, byte depth)
        {
            var network = new RoadNetworkV2();
            var curve = curved ? QuarterTurn(48) : CubicBezier3D.Line(new Vec3(50, 0, 100), new Vec3(110, 0, 100));
            var edge = AddRoad(network, curve);
            var zones = new ZoneStripSystem(network);
            Assert.True(zones.FillEdgeSide(edge, 1, ZoneCategory.Residential, ZoneDensity.Medium) > 0);
            var building = new EntityId(42, 1);

            Assert.True(zones.TryAllocateParcel(edge, 1, 2, width, depth, building, out var parcel));
            Assert.Equal(width * depth, parcel.SlotIds.Length);
            Assert.Equal(2f * width, parcel.Footprint.HalfWidth);
            Assert.Equal(2f * depth, parcel.Footprint.HalfDepth);
            curve.SampleAtDistance(parcel.FrontageDistance, out var road, out var tangent);
            var heading = new Vec2(tangent.X, tangent.Z).Normalized;
            var facing = new Vec2(MathF.Sin(parcel.YawRadians), MathF.Cos(parcel.YawRadians));
            Assert.InRange(MathF.Abs(Vec2.Dot(heading, facing)), 0, .00001f);
            Vec2 roadOffset = new Vec2(road.X, road.Z) - parcel.Footprint.Center;
            Assert.InRange(Vec2.Dot(roadOffset.Normalized, facing), .99999f, 1.00001f);
            foreach (var id in parcel.SlotIds)
            {
                Assert.True(zones.TryGetSlot(id, out var slot));
                Assert.Equal(building, slot.OccupyingBuilding);
                Assert.Equal(ZoneDensity.Medium, slot.Density);
            }
            Assert.False(zones.TryAllocateParcel(edge, 1, 2, width, depth, new EntityId(43, 1), out _));
            var first = parcel.SlotIds[0];
            parcel.SlotIds[0] = EntityId.Invalid;
            Assert.True(zones.ReleaseParcel(parcel.Id));
            Assert.True(zones.TryGetSlot(first, out var released));
            Assert.False(released.OccupyingBuilding.IsValid);
            Assert.True(zones.TryAllocateParcel(edge, 1, 2, width, depth, building, out _));
        }

        private static EntityId AddRoad(RoadNetworkV2 network, CubicBezier3D curve, RoadKind kind = RoadKind.Street,
            RoadElevationMode elevation = RoadElevationMode.Ground) =>
            network.AddEdge(network.AddNode(curve.P0), network.AddNode(curve.P3), curve, kind, elevation);

        private static CubicBezier3D QuarterTurn(float radius)
        {
            const float k = .55228475f;
            return new CubicBezier3D(new Vec3(100, 0, 100), new Vec3(100 + radius * k, 0, 100),
                new Vec3(100 + radius, 0, 100 + radius * (1 - k)), new Vec3(100 + radius, 0, 100 + radius));
        }

        private static List<ZoneSlot> AssertNoActiveOverlaps(ZoneStripSystem zones)
        {
            var ids = new List<EntityId>();
            var active = new List<ZoneSlot>();
            zones.CopySlotIds(ids);
            foreach (var id in ids)
            {
                Assert.True(zones.TryGetSlot(id, out var slot));
                if (slot.Blocked) continue;
                foreach (var other in active)
                    Assert.False(Geometry2D.Overlaps(slot.Footprint, other.Footprint),
                        $"Slot {slot.EdgeId}/{slot.Side}/{slot.Col}/{slot.Row} overlaps {other.EdgeId}/{other.Side}/{other.Col}/{other.Row}");
                active.Add(slot);
            }
            return active;
        }
    }
}
