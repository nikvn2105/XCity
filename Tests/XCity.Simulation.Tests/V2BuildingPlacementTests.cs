using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public class V2BuildingPlacementTests
    {
        private const int Budget = 1000000;

        private static EntityId Street(RoadNetworkV2 roads, float z)
        {
            var a = new Vec3(12, 1, z);
            var b = new Vec3(180, 1, z);
            return roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
        }
        private const float Angle = 37f * MathF.PI / 180;

        [Fact]
        public void EveryRoadsideModelCanBePickedAtItsSnappedCenter()
        {
            // Keep land cover for the forestry depot, but remove slope and water as variables.
            var terrain = ContinuousHeightmap.FromMapSpec(new MapSpec(MapStyle.CoastalBay, 4,
                generatorVersion: RealTerrainCatalog.Revision));
            var origin = ForestClearing();
            int cx = (int)(origin.X / terrain.VertexSpacing), cz = (int)(origin.Z / terrain.VertexSpacing);
            for (int x = cx - 60; x <= cx + 60; x++)
            for (int z = cz - 60; z <= cz + 60; z++)
                terrain.SetHeight(x * terrain.VertexResolution + z, 10);
            var failures = new List<string>();
            foreach (var kind in Enum.GetValues<RoadKind>())
            {
                if (!RoadProfile.Get(kind).AllowsZoning) continue;
                byte widest = RoadProfile.EncodeLaneFlags(0, kind == RoadKind.OneWay ? 3 : 6,
                    hasTrees: true, widePedestrian: kind == RoadKind.Pedestrian);
                foreach (byte flags in new byte[] { 0, widest })
                {
                    var roads = new RoadNetworkV2(terrain.WorldSize);
                    var buildings = new BuildingManagerV2(roads, terrain, Budget);
                    var a = new Vec3(origin.X - 200, 10, origin.Z);
                    var b = new Vec3(origin.X + 200, 10, origin.Z);
                    var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), kind, laneFlags: flags);
                    float halfWidth = RoadProfile.Get(kind, flags).HalfWidth;
                    foreach (int side in new[] { -1, 1 })
                    {
                        var near = new Vec2(origin.X, origin.Z + side * (halfWidth + 1));
                        int checkedCount = 0;
                        var failed = new List<string>();
                        foreach (var model in Enum.GetValues<BuildingModel>())
                        {
                            if (model == BuildingModel.Default || !BuildingManagerV2.NeedsRoad(model) ||
                                BuildingManagerV2.NeedsShore(model) || BuildingRules.IsRailStation(model)) continue;
                            if (!buildings.TryQuoteManualPlacement(model, near, 0, 1, out var first, out var nearIssue))
                            {
                                failed.Add($"{model}(curb:{nearIssue})");
                                continue;
                            }
                            checkedCount++;
                            Assert.Equal(edge, first.Access.EdgeId);
                            var center = first.Footprint.Center;
                            if (!buildings.TryQuoteManualPlacement(model, center, 0, 1, out var second, out var reason))
                                failed.Add($"{model}({reason})");
                            else if (!center.Equals(second.Footprint.Center) || second.Access.EdgeId != edge)
                                failed.Add($"{model}(moved)");
                        }
                        Assert.True(checkedCount > 0);
                        if (failed.Count > 0)
                            failures.Add($"{kind}/{flags}/{side} width={halfWidth} checked={checkedCount} {string.Join(",", failed)}");
                    }
                }
            }
            Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));

            Vec2 ForestClearing()
            {
                for (float x = 288; x < terrain.WorldSize - 288; x += 64)
                for (float z = 288; z < terrain.WorldSize - 288; z += 64)
                {
                    var point = new Vec2(x, z);
                    if (terrain.Resources.ForestNear(point) >= 0 &&
                        terrain.Resources.ForestNear(point + new Vec2(0, 24)) >= 0 &&
                        terrain.Resources.ForestNear(point - new Vec2(0, 24)) >= 0) return point;
                }
                throw new InvalidOperationException("No inland forest in fixture");
            }
        }

        [Fact]
        public void DeepSiteStillSnapsToTheNearestEligibleRoad()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, Budget);
            Street(roads, 175);
            var closer = Street(roads, 230);
            Assert.True(buildings.TryQuoteManualPlacement(BuildingModel.BusDepot, new Vec2(96, 202.6f), 0, 1, out var site));
            Assert.Equal(closer, site.Access.EdgeId);
        }

        [Fact]
        public void WideRoadGateAndPolygonUseTheBoundaryNotTheBuildingCenter()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, Budget);
            var a = new Vec3(40, 0, 200);
            var b = new Vec3(460, 0, 200);
            byte flags = RoadProfile.EncodeLaneFlags(0, 6, true);
            var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Avenue, laneFlags: flags);
            float front = 200 + RoadProfile.Get(RoadKind.Avenue, flags).HalfWidth + 3;
            var footprint = Obb2D.FromAngle(new Vec2(250, front + 20), 16, 20, MathF.PI);
            var utility = new BuildingEntity { Model = BuildingModel.WindPlant, Footprint = footprint };
            Assert.True(buildings.ReattachStaleRoadAccess(ref utility, updateParent: false));
            Assert.Equal(edge, utility.Access.EdgeId);
            var corners = new Vec2[4];
            footprint.GetCorners(corners);
            Assert.Equal(edge, buildings.FindPolygonAccess(corners).EdgeId);
            Assert.False(buildings.TryQuoteManualPlacement(BuildingModel.BusDepot, footprint.Center, 0, 1, out _, out var failure));
            Assert.Equal(BuildingPlacementFailure.NeedsRoad, failure);
        }

        [Theory]
        [InlineData(BuildingModel.LargePark, 24, 24, 1.5f, 1250)]
        [InlineData(BuildingModel.BotanicalGarden, 36, 28, 1.5f, 2000)]
        [InlineData(BuildingModel.CityTheatre, 32, 24, 12f, 6000)]
        [InlineData(BuildingModel.HistoryMuseum, 28, 24, 10f, 5000)]
        public void FixedCivicQuoteAndPlacementUseRotatedCatalogFootprint(BuildingModel model, int width, int depth, float height, int cost)
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var buildings = new BuildingManagerV2(new RoadNetworkV2(terrain.WorldSize), terrain, Budget);
            var center = new Vec2(128, 128);
            const float yaw = MathF.PI / 2;
            var catalog = BuildingCatalog.Footprint(model);
            Assert.Equal(width, catalog.Width * ZoneStripSystem.ZoneUnit);
            Assert.Equal(depth, catalog.Depth * ZoneStripSystem.ZoneUnit);

            float x = center.X + depth / 2f + RoadProfile.Get(RoadKind.Street).HalfWidth + 1;
            var a = new Vec3(x, 1, 50);
            var b = new Vec3(x, 1, 200);
            var roads = buildings.Roads;
            var street = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            Assert.True(buildings.TryQuoteManualPlacement(model, center, yaw, 1, out var quote));
            Assert.Equal(width, quote.Width);
            Assert.Equal(depth, quote.Depth);
            Assert.Equal(height, quote.Height);
            Assert.Equal(yaw, quote.YawRadians);
            Assert.Equal(street, quote.Access.EdgeId);
            Assert.Equal(Budget, buildings.AvailableFunds);
            var bounds = quote.Footprint.GetBounds();
            var snapped = quote.Footprint.Center;
            Assert.Equal(snapped.X - depth / 2f, bounds.MinX, 4);
            Assert.Equal(snapped.X + depth / 2f, bounds.MaxX, 4);
            Assert.Equal(snapped.Z - width / 2f, bounds.MinZ, 4);
            Assert.Equal(snapped.Z + width / 2f, bounds.MaxZ, 4);

            Assert.True(buildings.TryPlaceManual(model, center, yaw, 1, out var placement));
            Assert.True(buildings.TryGet(placement.BuildingId, out var placed));
            Assert.Equal(quote.Footprint, placed.Footprint);
            Assert.Equal(quote.Position, placed.Position);
            Assert.Equal(quote.YawRadians, placed.YawRadians);
            Assert.Equal(quote.Height, placed.Height);
            Assert.Equal(Budget - cost, buildings.AvailableFunds);

            var overlap = center + new Vec2(depth / 2f - 1f, 0);
            Assert.False(buildings.TryQuoteManualPlacement(BuildingModel.SmallPark, overlap, 0, 1, out _));
            Assert.False(buildings.TryPlaceManual(BuildingModel.SmallPark, overlap, 0, 1, out _));
            Assert.Equal(Budget - cost, buildings.AvailableFunds);
            var clear = center + new Vec2(0, width / 2f + 9f);
            Assert.True(buildings.TryQuoteManualPlacement(BuildingModel.SmallPark, clear, 0, 1, out _));
        }

        [Fact]
        public void BuildingRaySelectsNearestRotatedTowerAboveGround()
        {
            var map = new ContinuousHeightmap(129, 4);
            var buildings = new BuildingManagerV2(new RoadNetworkV2(map.WorldSize), map, Budget);
            var tower = Restore(2, 104f, 68f);
            Restore(1, 142f, 56f);
            var origin = new Vec3(70, 97, 120);
            var direction = new Vec3(1, -1, 0).Normalized;
            Assert.False(tower.Footprint.ContainsPoint(new Vec2(167, 120)));
            Assert.True(buildings.FindAlongRay(origin, direction, 140, out var picked));
            Assert.Equal(tower.Id, picked.Id);
            Assert.False(buildings.FindAlongRay(origin, direction, 32, out _));

            BuildingEntity Restore(int index, float x, float height)
            {
                var b = new BuildingEntity
                {
                    Id = new EntityId(index, 1), Model = BuildingModel.VnMidriseCondo, Type = CellType.Residential,
                    Position = new Vec3(x, 0, 120), Width = 16, Depth = 10, Height = height, YawRadians = Angle,
                    Footprint = Obb2D.FromAngle(new Vec2(x, 120), 8, 5, Angle)
                };
                buildings.RestoreBuilding(b);
                return b;
            }
        }

        [Fact]
        public void BuildingRayUsesPolygonInsteadOfPickingItsEmptyBoundingCorner()
        {
            var map = new ContinuousHeightmap(129, 4);
            var buildings = new BuildingManagerV2(new RoadNetworkV2(map.WorldSize), map, Budget);
            var park = new BuildingEntity
            {
                Id = new EntityId(1, 1), Model = BuildingModel.SmallPark, Type = CellType.CivicService,
                Position = new Vec3(110, 0, 110), Width = 20, Depth = 20, Height = 2,
                Footprint = Obb2D.FromAngle(new Vec2(110, 110), 10, 10, 0),
                CustomPolygon = new[] { new Vec2(100, 100), new Vec2(120, 100), new Vec2(100, 120) }
            };
            buildings.RestoreBuilding(park);
            var down = new Vec3(0, -1, 0);
            Assert.True(buildings.FindAlongRay(new Vec3(104, 40, 104), down, 40, out var picked));
            Assert.Equal(park.Id, picked.Id);
            Assert.False(buildings.FindAlongRay(new Vec3(117, 40, 117), down, 40, out _));
        }

        [Theory]
        [InlineData(CellType.Residential, Density.High)]
        [InlineData(CellType.Commercial, Density.Medium)]
        [InlineData(CellType.Industrial, Density.Low)]
        public void DefaultBuildingHasInspectorTitleWithDensity(CellType type, Density density)
        {
            var b = new BuildingEntity { Type = type, Model = BuildingModel.Default, Density = density };
            Assert.Equal($"{UiText.InspectorBuildingType(type)} · {UiText.Density((ZoneDensity)density)}", UiText.InspectorBuildingName(b));
        }

        [Fact]
        public void RoadDemolitionRefundUsesTheBuiltLaneProfile()
        {
            var map = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(map.WorldSize);
            var economy = new CityEconomyV2(new BuildingManagerV2(roads, map, Budget));
            var edge = new RoadEdge
            {
                Length = 100f,
                Kind = RoadKind.Street,
                LaneFlags = 4
            };
            Assert.NotEqual(RoadProfile.Get(edge.Kind).CostPerMeter, RoadProfile.Get(edge).CostPerMeter);
            Assert.Equal((int)Math.Ceiling(edge.Length * RoadProfile.Get(edge).CostPerMeter) / 2,
                economy.QuoteRoadDemolitionRefund(edge));
        }

        [Fact]
        public void RedoCannotReplaceAnEntityThatReusedThePlacementIndex()
        {
            var map = new ContinuousHeightmap(129, 4);
            var buildings = new BuildingManagerV2(new RoadNetworkV2(map.WorldSize), map, Budget);
            Street(buildings.Roads, 110);
            Assert.True(buildings.TryPlaceManual(BuildingModel.SmallPark, new Vec2(96, 120), 0, 1, out var placement));
            Assert.True(buildings.TryGet(placement.BuildingId, out var saved));
            Assert.True(placement.Undo());

            saved.Id = new EntityId(saved.Id.Index, (ushort)(saved.Id.Generation + 1));
            saved.Position += new Vec3(64, 0, 0);
            var oldBox = saved.Footprint;
            saved.Footprint = new Obb2D(oldBox.Center + new Vec2(64, 0), oldBox.HalfWidth,
                oldBox.HalfDepth, oldBox.Cos, oldBox.Sin);
            buildings.RestoreBuilding(saved);
            int money = buildings.AvailableFunds;
            Assert.False(placement.Redo());
            Assert.True(buildings.TryGet(saved.Id, out _));
            Assert.Equal(money, buildings.AvailableFunds);
        }

        [Fact]
        public void GradeATowerUsesFullCommercialParcelAndRetainsHighDensity()
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            for (int i = 0; i < 129 * 129; i++) terrain.SetHeight(i, 3);
            var roads = new RoadNetworkV2(512);
            var from = new Vec3(24, 3, 246);
            var to = new Vec3(480, 3, 246);
            var edge = roads.AddEdge(roads.AddNode(from), roads.AddNode(to), CubicBezier3D.Line(from, to), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, Budget, zones);
            zones.SyncWithRoadNetwork();
            Assert.True(zones.TryGetSlot(edge, 1, 12, 0, out var frontage));
            var selection = new System.Collections.Generic.HashSet<EntityId>();
            zones.CollectCommercialPaintSlots(frontage.Footprint.Center, ZoneDensity.High, true, selection);
            foreach (var id in selection) zones.TryAssignZone(id, ZoneCategory.Commercial, ZoneDensity.High);
            Assert.True(zones.TryGetSlot(edge, 1, 12, 0, out frontage));
            Assert.True(buildings.TryDevelopCommercialModel(frontage, BuildingModel.VnGradeATower, out var placement));
            Assert.True(buildings.TryGet(placement.BuildingId, out var tower));
            Assert.Equal(80, tower.Width);
            Assert.Equal(64, tower.Depth);
            Assert.Equal(Density.High, tower.Density);
            Assert.Equal(Density.High, BuildingCatalog.DensityOf(tower.Model));
        }

        [Theory]
        [InlineData(BuildingModel.Market, 24, 32, 60)]
        [InlineData(BuildingModel.NightMarket, 24, 40, 60)]
        [InlineData(BuildingModel.VnWholesaleMarket, 48, 36, 2400)]
        public void MarketPlacementMatchesQuoteAndSurvivesUndoAndLoad(BuildingModel model, int width, int depth, int price)
        {
            var terrain = new ContinuousHeightmap(129, 4);
            for (int i = 0; i < 129 * 129; i++) terrain.SetHeight(i, 3);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(40, 3, 160);
            var b = new Vec3(470, 3, 160);
            var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, Budget);
            var site = new Vec2(250, 172);
            Assert.True(buildings.TryQuoteManualPlacement(model, site, 0, 1, out var preview));
            Assert.Equal(width, preview.Width);
            Assert.Equal(depth, preview.Depth);
            Assert.Equal(width, 4 * BuildingCatalog.Footprint(model).Width);
            Assert.Equal(depth, 4 * BuildingCatalog.Footprint(model).Depth);
            Assert.Equal(price, BuildingCatalog.Get(model).Cost);
            Assert.Equal(Budget, buildings.AvailableFunds);
            Assert.True(buildings.TryPlaceManual(model, site, 0, 1, out var cmd));
            Assert.False(buildings.TryPlaceManual(model, site, 0, 1, out _));
            Assert.True(cmd.Undo());
            Assert.Equal(Budget, buildings.AvailableFunds);
            Assert.True(cmd.Redo());
            Assert.Equal(Budget - price, buildings.AvailableFunds);
            Assert.True(buildings.TryGet(cmd.BuildingId, out var lot));
            Assert.Equal(preview.Footprint, lot.Footprint);
            Assert.Equal(preview.Access, lot.Access);
            Assert.Equal(edge, lot.Access.EdgeId);
            var snapshot = CitySnapshotV2.Capture(new CityEconomyV2(buildings), MapSpec.Classic);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var city));
            Assert.True(city.Buildings.TryGet(cmd.BuildingId, out var loaded));
            Assert.Equal(lot.Model, loaded.Model);
            Assert.Equal(new SavedFootprint(lot.Footprint).Value, loaded.Footprint);
            Assert.Equal(edge, loaded.Access.EdgeId);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CommercialBrushSupportsTenRowsWithoutExtendingLegacyPaint(bool wholeSide)
        {
            var terrain = new ContinuousHeightmap(129, 4);
            for (int i = 0; i < 129 * 129; i++) terrain.SetHeight(i, 3);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(40, 3, 160);
            var b = new Vec3(470, 3, 160);
            var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, Budget, zones);
            zones.SyncWithRoadNetwork();
            Assert.Equal(8, ZoneStripSystem.MaxDepth);
            var selection = new HashSet<EntityId>();
            for (ushort col = 20; col < (wholeSide ? 21 : 26); col++)
            {
                Assert.True(zones.TryGetSlot(edge, 1, col, 0, out var slot));
                zones.CollectCommercialPaintSlots(slot.Footprint.Center, ZoneDensity.Low, wholeSide, selection);
            }
            if (wholeSide) Assert.True(selection.Count > 60);
            else Assert.Equal(60, selection.Count);
            Assert.False(zones.TryGetSlot(edge, -1, 20, 9, out _));
            foreach (var id in selection)
            {
                Assert.True(zones.TryGetSlot(id, out var slot));
                Assert.InRange(slot.Row, (byte)0, (byte)9);
                if (slot.Row < 9) Assert.True(zones.TryAssignZone(id, ZoneCategory.Commercial, ZoneDensity.Low));
            }
            var save = CitySnapshotV2.Capture(new CityEconomyV2(buildings), MapSpec.Classic);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(save, out var city));
            Assert.True(city.Zones.TryGetSlot(edge, 1, 20, 0, out var front));
            Assert.False(city.Buildings.TryDevelopCommercialModel(front, BuildingModel.NightMarket, out _));
            Assert.False(city.Buildings.TryPlaceOnParcel(edge, 1, 20, 6, 9, BuildingModel.NightMarket, out _));
            foreach (var id in selection)
            {
                Assert.True(zones.TryGetSlot(id, out var slot));
                if (slot.Row == 9) Assert.True(zones.TryAssignZone(id, ZoneCategory.Commercial, ZoneDensity.Low));
            }
            Assert.True(zones.TryGetSlot(edge, 1, 20, 0, out front));
            Assert.True(buildings.TryDevelopCommercialModel(front, BuildingModel.NightMarket, out var cmd));
            var current = CitySnapshotV2.Capture(new CityEconomyV2(buildings), MapSpec.Classic);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(current, out var loaded));
            Assert.True(loaded.Buildings.TryGet(cmd.BuildingId, out var market));
            Assert.True(loaded.Zones.TryGetParcel(market.OwnerParcel, out var claimed));
            Assert.Equal(60, claimed.SlotIds.Length);
            Assert.Equal(edge, market.Access.EdgeId);
        }

        [Theory]
        [InlineData(BuildingModel.Market, 24, 32, 1)]
        [InlineData(BuildingModel.NightMarket, 24, 40, -1)]
        [InlineData(BuildingModel.Office, 24, 28, 1)]
        [InlineData(BuildingModel.OfficeTower, 24, 28, -1)]
        [InlineData(BuildingModel.ShoppingMall, 24, 28, 1)]
        [InlineData(BuildingModel.HighStreet, 20, 24, -1)]
        public void LowCommercialGrowthClaimsFullTemplateOnlyWhenItFits(BuildingModel model, int width, int depth, sbyte side)
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            for (int i = 0; i < 129 * 129; i++) terrain.SetHeight(i, 3);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var from = new Vec3(246, 3, 24);
            var to = new Vec3(246, 3, 480);
            var edge = roads.AddEdge(roads.AddNode(from), roads.AddNode(to), CubicBezier3D.Line(from, to), RoadKind.Street);
            var obstacle = default(Obb2D);
            bool blocked = false;
            var zones = new ZoneStripSystem(roads, terrain, box => blocked && Geometry2D.Overlaps(box, obstacle));
            var buildings = new BuildingManagerV2(roads, terrain, Budget, zones);
            zones.SyncWithRoadNetwork();
            const ushort start = 12;
            int columns = (int)(width / ZoneStripSystem.ZoneUnit);
            int rows = (int)(depth / ZoneStripSystem.ZoneUnit);
            Assert.True(zones.TryGetSlot(edge, side, start, 0, out var frontage));

            for (ushort col = start; col < start + columns - 1; col++) PaintColumn(col);
            AssertRejected();
            PaintColumn((ushort)(start + columns - 1));
            Assert.True(zones.TryGetSlot(edge, side, start, (byte)(rows - 1), out var rear));
            Assert.True(zones.TryAssignZone(rear.Id, ZoneCategory.None, ZoneDensity.Low));
            AssertRejected();
            Assert.True(zones.TryAssignZone(rear.Id, ZoneCategory.Commercial, ZoneDensity.Low));

            obstacle = rear.Footprint;
            blocked = true;
            zones.ResolveOverlaps();
            AssertRejected();
            blocked = false;
            zones.ResolveOverlaps();

            Assert.True(zones.TryGetSlot(edge, side, start, 0, out frontage));
            Assert.True(buildings.TryDevelopCommercialModel(frontage, model, out var placement));
            Assert.True(buildings.TryGet(placement.BuildingId, out var building));
            Assert.Equal(model, building.Model);
            Assert.Equal(Density.Low, building.Density);
            Assert.Equal((float)width, building.Width);
            Assert.Equal((float)depth, building.Depth);
            Assert.Equal(1, building.RuleLotWidth);
            Assert.Equal(1, building.RuleLotDepth);
            var bounds = building.Footprint.GetBounds();
            Assert.Equal(depth, bounds.Width, 3);
            Assert.Equal(width, bounds.Depth, 3);
            Assert.Equal(-side, MathF.Sin(building.YawRadians), 3);
            Assert.True(zones.TryGetParcel(building.OwnerParcel, out var parcel));
            Assert.Equal(columns, parcel.WidthCols);
            Assert.Equal(rows, parcel.DepthRows);
            Assert.Equal(columns * rows, parcel.SlotIds.Length);

            void PaintColumn(ushort col)
            {
                Assert.True(zones.TryGetSlot(edge, side, col, 0, out var slot));
                var selection = new HashSet<EntityId>();
                zones.CollectCommercialPaintSlots(slot.Footprint.Center, ZoneDensity.Low, false, selection);
                foreach (var id in selection)
                    Assert.True(zones.TryAssignZone(id, ZoneCategory.Commercial, ZoneDensity.Low));
            }

            void AssertRejected()
            {
                Assert.True(zones.TryGetSlot(edge, side, start, 0, out var slot));
                Assert.False(buildings.TryDevelopCommercialModel(slot, model, out var placement));
                Assert.Null(placement);
                Assert.Equal(0, zones.ParcelCount);
            }
        }

        [Fact]
        public void UndoOfAlreadyDemolishedPlacementCannotRefundAgain()
        {
            var map = new ContinuousHeightmap(129, 4);
            var buildings = new BuildingManagerV2(new RoadNetworkV2(map.WorldSize), map, Budget);
            Street(buildings.Roads, 110);
            Assert.True(buildings.TryPlaceManual(BuildingModel.SmallPark, new Vec2(96, 120), 0, 1, out var placement));
            Assert.True(buildings.RemoveBuilding(placement.BuildingId));
            int money = buildings.AvailableFunds;
            Assert.False(placement.Undo());
            Assert.Equal(money, buildings.AvailableFunds);
        }

        [Fact]
        public void DemolitionRefundTracksRemovalUndoAndRedo()
        {
            var map = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(map.WorldSize);
            var buildings = new BuildingManagerV2(roads, map, Budget);
            var economy = new CityEconomyV2(buildings);
            Street(buildings.Roads, 110);
            Assert.True(buildings.TryPlaceManual(BuildingModel.SmallPark, new Vec2(96, 120), 0, 1, out var placement));
            var id = placement.BuildingId;
            int builtMoney = economy.Money;
            long builtCapex = economy.CumulativeCapex;
            int refund = buildings.QuoteDemolitionRefund(id);
            Assert.Equal((Budget - builtMoney) / 2, refund);
            Assert.True(refund > 0);

            Assert.True(buildings.TryRemoveBuilding(id, out var undo, out var redo));
            var removal = economy.CreditDemolitionRefund(refund, undo, redo);
            Assert.False(buildings.TryGet(id, out _));
            Assert.Equal(builtMoney + refund, economy.Money);
            Assert.Equal(builtCapex - refund, economy.CumulativeCapex);

            Assert.True(removal.Undo());
            Assert.True(buildings.TryGet(id, out _));
            Assert.Equal(builtMoney, economy.Money);
            Assert.Equal(builtCapex, economy.CumulativeCapex);
            Assert.False(removal.Undo());
            Assert.Equal(builtMoney, economy.Money);

            Assert.True(removal.Redo());
            Assert.False(buildings.TryGet(id, out _));
            Assert.Equal(builtMoney + refund, economy.Money);
            Assert.False(removal.Redo());
            Assert.Equal(builtMoney + refund, economy.Money);
        }

        [Fact]
        public void DetachedPlacementCostsOnlyTheBuildingAndHistoryNeverCreatesRoads()
        {
            const BuildingModel model = BuildingModel.WindPlant;
            int cost = BuildingCatalog.Get(model).Cost;
            var map = new ContinuousHeightmap(65, 4);
            for (int i = 0; i < map.VertexResolution * map.VertexResolution; i++) map.SetHeight(i, 1);
            var roads = new RoadNetworkV2(map.WorldSize);
            var buildings = new BuildingManagerV2(roads, map, cost - 1);
            var economy = new CityEconomyV2(buildings);
            var site = new Vec2(96, 120);

            Assert.False(economy.TryBuildDetachedBuilding(model, site, false, out _, out _));
            Assert.Equal(cost - 1, economy.Money);
            buildings.ApplyOperatingResult(1);
            Assert.True(economy.QuoteDetachedBuilding(model, site, false, out var preview, out int price));
            Assert.Equal(0, roads.EdgeCount);
            Assert.Equal(0, roads.NodeCount);
            Assert.Equal(cost, price);
            Assert.False(preview.Access.IsValid);
            Assert.Equal(cost, economy.Money);
            Assert.True(economy.TryBuildDetachedBuilding(model, site, false, out var undo, out var redo));
            Assert.Equal(0, economy.Money);
            Assert.Equal(0, roads.EdgeCount);
            Assert.Equal(0, roads.NodeCount);
            Assert.True(undo());
            Assert.False(undo());
            Assert.Equal(cost, economy.Money);
            Assert.True(redo());
            Assert.False(redo());
            Assert.Equal(0, economy.Money);
            Assert.Equal(0, roads.EdgeCount);
            Assert.Equal(0, roads.NodeCount);
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            var id = Assert.Single(ids);
            economy.Utilities.RefreshUtilities(12);
            Assert.True(buildings.TryGet(id, out var placed));
            Assert.Equal(preview.Footprint, placed.Footprint);
            Assert.False(placed.Access.IsValid);
            Assert.Equal(0, placed.NetworkId);
            Assert.Equal(0, economy.Utilities.PowerCapacityKw);

            var restored = ReloadTwice(economy);
            Assert.Equal(0, restored.Roads.EdgeCount);
            Assert.Equal(0, restored.Roads.NodeCount);
            Assert.True(restored.Buildings.TryGet(id, out var loaded));
            Assert.False(loaded.Access.IsValid);
            Assert.Equal(model, loaded.Model);
            Assert.Equal(placed.Footprint, loaded.Footprint);
        }

        [Theory]
        [InlineData(BuildingModel.WindPlant)]
        [InlineData(BuildingModel.WaterPump)]
        public void DetachedPlacementWaitsForPlayerRoadAndDisconnectsOnRemoval(BuildingModel model)
        {
            bool shore = model == BuildingModel.WaterPump;
            var map = shore ? Hillside() : new ContinuousHeightmap(65, 4);
            if (!shore)
                for (int i = 0; i < map.VertexResolution * map.VertexResolution; i++) map.SetHeight(i, 1);
            var roads = new RoadNetworkV2(map.WorldSize);
            var a = new Vec3(20, map.SampleHeight(20, 24), 24);
            var b = new Vec3(160, map.SampleHeight(160, 24), 24);
            var existing = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, map, Budget);
            var economy = new CityEconomyV2(buildings);
            var site = shore ? new Vec2(90, 153.75f) : new Vec2(96, 120);
            Assert.True(economy.TryBuildDetachedBuilding(model, site, false, out _, out _));
            Assert.False(economy.TryBuildDetachedBuilding(model, site, false, out _, out _));
            Assert.Equal(Budget - BuildingCatalog.Get(model).Cost, economy.Money);
            Assert.Equal(1, roads.EdgeCount);
            Assert.Equal(2, roads.NodeCount);
            Assert.True(roads.TryGetEdge(existing, out _));
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            var id = Assert.Single(ids);
            var placed = CheckConnection(false);

            var lot = placed.Footprint;
            var center = lot.Center + lot.Axis.PerpLeft * (lot.HalfDepth + RoadProfile.Get(RoadKind.Street).HalfWidth + 1f);
            if (shore) Assert.True(center.Z < lot.Center.Z);
            var start = center - lot.Axis * 32f;
            var end = center + lot.Axis * 32f;
            var request = new RoadBuildRequest
            {
                Kind = RoadKind.Street,
                Curve = CubicBezier3D.Line(new Vec3(start.X, map.SampleHeight(start.X, start.Z), start.Z),
                    new Vec3(end.X, map.SampleHeight(end.X, end.Z), end.Z))
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var plan), plan.Failure.ToString());
            Assert.True(economy.TryBuildRoad(plan, out var remove, out var rebuild));
            Assert.NotEqual(existing, CheckConnection(true).Access.EdgeId);
            Assert.True(remove());
            CheckConnection(false);
            Assert.True(rebuild());
            CheckConnection(true);

            BuildingEntity CheckConnection(bool connected)
            {
                economy.Utilities.RefreshUtilities(12);
                Assert.True(buildings.TryGet(id, out var building));
                Assert.Equal(connected, building.Access.IsValid);
                Assert.Equal(connected, building.NetworkId != 0);
                if (shore)
                {
                    // A road alone cannot power the pump.
                    Assert.False(building.Powered);
                    Assert.Equal(0, economy.Utilities.WaterCapacityM3h);
                }
                else Assert.Equal(connected, economy.Utilities.PowerCapacityKw > 0);
                return building;
            }
        }

        [Theory]
        [InlineData(BuildingModel.VnMiniApartment, 3)]
        [InlineData(BuildingModel.TubeHouse, 4)]
        public void ChosenResidentialStyleSurvivesRoadsidePreviewAndPlacement(BuildingModel model, byte choice)
        {
            var map = new ContinuousHeightmap(65, 4);
            for (int i = 0; i < map.VertexResolution * map.VertexResolution; i++)
                map.SetHeight(i, 1f + .08f * (i / map.VertexResolution));
            var roads = new RoadNetworkV2(map.WorldSize);
            var buildings = new BuildingManagerV2(roads, map, Budget);
            var economy = new CityEconomyV2(buildings);
            var point = new Vec2(96, 120);

            Assert.False(buildings.TryQuoteManualPlacement(model, point, 0, 1, out _, out var failure,
                residentialStyleChoice: choice));
            Assert.Equal(BuildingPlacementFailure.NeedsRoad, failure);
            Assert.False(economy.QuoteDetachedBuilding(model, point, false, out _, out _, residentialStyleChoice: choice));
            var a = new Vec3(20, 1, 110);
            var b = new Vec3(190, 1, 110);
            var street = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            Assert.True(buildings.TryQuoteManualPlacement(model, point, 0, 1, out var preview, out _,
                residentialStyleChoice: choice));
            Assert.Equal(choice - 1, preview.Style);
            Assert.Equal(street, preview.Access.EdgeId);
            Assert.Equal(Budget, economy.Money);
            Assert.True(buildings.TryPlaceManual(model, point, 0, 1, out _, residentialStyleChoice: choice));
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            Assert.True(buildings.TryGet(Assert.Single(ids), out var placed));
            Assert.Equal(preview.Style, placed.Style);
            Assert.Equal(preview.Height, placed.Height);
            Assert.Equal(preview.Footprint, placed.Footprint);
            Assert.Equal(street, placed.Access.EdgeId);
            Assert.Equal(1, roads.EdgeCount);
            Assert.Equal(2, roads.NodeCount);
        }

        [Fact]
        public void LegacyDetachedRoadSurvivesReloadAndWaitsUntilTheMainNetworkIsConnected()
        {
            var map = new ContinuousHeightmap(65, 4);
            for (int i = 0; i < map.VertexResolution * map.VertexResolution; i++) map.SetHeight(i, 1);
            var roads = new RoadNetworkV2(map.WorldSize);
            var mainA = new Vec3(20, 1, 210);
            var mainB = new Vec3(220, 1, 210);
            var main = roads.AddEdge(roads.AddNode(mainA), roads.AddNode(mainB), CubicBezier3D.Line(mainA, mainB), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, map, Budget);
            var economy = new CityEconomyV2(buildings);
            var site = new Vec2(96, 120);

            // Recreate the old saved street explicitly. New placements never create this edge.
            var size = BuildingManagerV2.ManualDimensions(BuildingModel.DieselPlant);
            var lot = Obb2D.FromAngle(site, size.Width / 2, size.Depth / 2, 0);
            var center = lot.Center + lot.Axis.PerpLeft * (lot.HalfDepth + RoadProfile.Get(RoadKind.Street).HalfWidth + 1);
            float half = Math.Max(12, lot.HalfWidth + 4);
            var start = new Vec3(center.X - half, 1, center.Z);
            var end = new Vec3(center.X + half, 1, center.Z);
            var street = roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end),
                RoadKind.Street, editFlags: RoadEditFlags.DetachedAccess);
            Assert.True(buildings.TryPlaceManual(BuildingModel.DieselPlant, site, 0, 1, out var placement));
            Assert.True(placement.Undo());
            Assert.True(placement.Redo());
            Assert.Equal(2, roads.EdgeCount);
            Assert.True(roads.TryGetEdge(street, out _));

            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            var buildingId = Assert.Single(ids);
            Assert.True(buildings.TryGet(buildingId, out var building));
            Assert.True(roads.TryGetEdge(building.Access.EdgeId, out var stub));
            Assert.NotEqual(RoadEditFlags.None, stub.EditFlags & RoadEditFlags.DetachedAccess);
            Assert.True(stub.Length >= 24);
            var profile = RoadProfile.Get(stub);
            Assert.Equal(2, profile.Lanes.Length);
            Assert.Equal(3f, profile.Lanes[0].Width);
            Assert.NotEqual(profile.Lanes[0].Forward, profile.Lanes[1].Forward);
            Assert.NotEqual(stub.StartNode, stub.EndNode);
            economy.Utilities.RefreshUtilities(12);
            Assert.True(buildings.TryGet(buildingId, out building));
            Assert.Equal(0, building.NetworkId);
            Assert.Equal(0, economy.Utilities.PowerCapacityKw);

            var restored = ReloadTwice(economy);
            Assert.True(restored.Roads.TryGetEdge(stub.Id, out var restoredStub));
            Assert.NotEqual(RoadEditFlags.None, restoredStub.EditFlags & RoadEditFlags.DetachedAccess);
            Assert.True(restored.Buildings.TryGet(buildingId, out var restoredBuilding));
            Assert.Equal(stub.Id, restoredBuilding.Access.EdgeId);
            Assert.Equal(0, restoredBuilding.NetworkId);

            var corner = new Vec3(stub.Curve.P3.X, 1, 170);
            var firstLink = new RoadBuildRequest
            {
                StartNode = stub.EndNode, Kind = RoadKind.Street, Curve = CubicBezier3D.Line(stub.Curve.P3, corner)
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, firstLink, out var extension), extension.Failure.ToString());
            Assert.True(economy.TryBuildRoad(extension));
            economy.Utilities.RefreshUtilities(12);
            Assert.True(buildings.TryGet(buildingId, out building));
            Assert.Equal(0, building.NetworkId);

            roads.CopyEdgeIds(ids);
            var extensionId = ids[ids.Count - 1];
            Assert.True(roads.TryGetEdge(extensionId, out var added));
            var link = new RoadBuildRequest
            {
                StartNode = added.EndNode, EndSplitEdge = main, Kind = RoadKind.Street,
                Curve = CubicBezier3D.Line(corner, new Vec3(corner.X, 1, 210))
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, link, out var connection), connection.Failure.ToString());
            Assert.True(economy.TryBuildRoad(connection, out var disconnect));
            economy.Utilities.RefreshUtilities(12);
            Assert.True(buildings.TryGet(buildingId, out building));
            Assert.NotEqual(0, building.NetworkId);
            Assert.True(economy.Utilities.PowerCapacityKw > 0);
            Assert.True(disconnect());
            economy.Utilities.RefreshUtilities(12);
            Assert.True(buildings.TryGet(buildingId, out building));
            Assert.Equal(0, building.NetworkId);
        }

        [Theory]
        [InlineData(14.1f)]
        [InlineData(17f)]
        [InlineData(19.9f)]
        [InlineData(3.5f)]
        public void DetachedPlacementCannotUseUtilitiesAcrossAGapOrObstructedEntrance(float gap)
        {
            var map = new ContinuousHeightmap(65, 4);
            for (int i = 0; i < map.VertexResolution * map.VertexResolution; i++) map.SetHeight(i, 1);
            var roads = new RoadNetworkV2(map.WorldSize);
            var buildings = new BuildingManagerV2(roads, map, Budget);
            var economy = new CityEconomyV2(buildings);
            var site = new Vec2(96, 120);
            Assert.True(economy.TryBuildDetachedBuilding(BuildingModel.WindPlant, site, false, out _, out _));
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            var id = Assert.Single(ids);
            Assert.True(buildings.TryGet(id, out var plant));
            var gate = site + plant.Footprint.Axis.PerpLeft * plant.Footprint.HalfDepth;
            if (gap < 4)
            {
                var obstacle = gate + new Vec2(0, gap / 2);
                buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = new EntityId(1, 1), Model = BuildingModel.SmallPark, Type = CellType.CivicService,
                    Position = new Vec3(obstacle.X, 1, obstacle.Z), Width = 2, Depth = 2, Height = 1, Level = 1,
                    Footprint = new Obb2D(obstacle, 1, 1, 1, 0)
                });
            }
            float z = gate.Z + gap + RoadProfile.Get(RoadKind.Street).HalfWidth;
            var a = new Vec3(20, 1, z);
            var b = new Vec3(190, 1, z);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            economy.Utilities.RefreshUtilities(12);
            Assert.True(buildings.TryGet(id, out plant));
            AssertWaiting(plant);
            Assert.Equal(0, economy.Utilities.PowerCapacityKw);
            if (gap > 4)
            {
                var loaded = ReloadTwice(economy);
                loaded.Economy.Utilities.RefreshUtilities(12);
                Assert.True(loaded.Buildings.TryGet(id, out plant));
                AssertWaiting(plant);
            }
        }

        private static void AssertWaiting(BuildingEntity building)
        {
            Assert.False(building.Access.IsValid);
            Assert.Equal(0, building.NetworkId);
            Assert.False(building.Powered);
            Assert.False(building.Watered);
            Assert.False(building.Sewered);
        }

        [Fact]
        public void DetachedPlacementPumpSuppliesWaterOnlyWithPowerAndANetwork()
        {
            var map = new ContinuousHeightmap(257, 2);
            for (int x = 0; x < 257; x++)
                for (int z = 0; z < 257; z++)
                    map.SetHeight(x * 257 + z, (160 - z * 2) * .03f);
            var roads = new RoadNetworkV2(map.WorldSize);
            var buildings = new BuildingManagerV2(roads, map, Budget);
            var economy = new CityEconomyV2(buildings);
            Assert.False(economy.TryBuildDetachedBuilding(BuildingModel.WaterPump, new Vec2(100, 40), false, out _, out _));
            Assert.True(economy.TryBuildDetachedBuilding(BuildingModel.WaterPump, new Vec2(360, 153.75f), false, out _, out _));
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            var id = Assert.Single(ids);
            Assert.True(buildings.TryGet(id, out var pump));
            var lot = pump.Footprint;
            float zRoad = lot.Center.Z - lot.HalfDepth - RoadProfile.Get(RoadKind.Street).HalfWidth - 1;
            float y = map.SampleHeight(50, zRoad);
            var a = new Vec3(25, y, zRoad);
            var b = new Vec3(120, y, zRoad);
            var main = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            Assert.True(buildings.TryPlaceManual(BuildingModel.DieselPlant, new Vec2(70, zRoad - 10), 0, 1, out var plant));
            Assert.Equal(1, roads.EdgeCount);
            Assert.Equal(2, roads.NodeCount);
            var routes = new ServiceRoadDistanceV2();
            var source = buildings.GetSimulationRef(plant.BuildingId).Access;
            Assert.Equal(main, source.EdgeId);
            Assert.False(routes.WithinRoute(roads, source, pump.Access, 500));
            economy.Utilities.RefreshUtilities(12);
            AssertWaiting(buildings.GetSimulationRef(id));
            Assert.True(roads.TryGetEdge(main, out var street));
            var request = new RoadBuildRequest
            {
                StartNode = street.EndNode, Kind = RoadKind.Street,
                Curve = CubicBezier3D.Line(b, new Vec3(400, y, zRoad))
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var plan), plan.Failure.ToString());
            Assert.True(economy.TryBuildRoad(plan, out var disconnect));
            CheckWater(economy);
            Assert.True(routes.WithinRoute(roads, source, buildings.GetSimulationRef(id).Access, 500));
            CheckWater(ReloadTwice(economy).Economy);
            Assert.True(disconnect());
            economy.Utilities.RefreshUtilities(12);
            AssertWaiting(buildings.GetSimulationRef(id));
            Assert.False(routes.WithinRoute(roads, source, buildings.GetSimulationRef(id).Access, 500));
            var loaded = ReloadTwice(economy);
            loaded.Economy.Utilities.RefreshUtilities(12);
            AssertWaiting(loaded.Buildings.GetSimulationRef(id));
            Assert.Equal(0, loaded.Economy.Utilities.WaterCapacityM3h);

            var tap = new UtilityAnchor(UtilityAnchorKind.RoadEdge, main);
            var port = new UtilityAnchor(UtilityAnchorKind.Building, id);
            var points = new[] { b, pump.Position };
            Assert.True(economy.TryBuildUtilityLine(UtilityLineKind.PowerLine, tap, port, points, out _, out _, out _));
            economy.Utilities.RefreshUtilities(12);
            Assert.True(buildings.GetSimulationRef(id).Powered);
            Assert.Equal(0, economy.Utilities.WaterCapacityM3h);
            Assert.True(economy.TryBuildUtilityLine(UtilityLineKind.WaterPipe, tap, port, points, out _, out _, out _));
            economy.Utilities.RefreshUtilities(12);
            Assert.False(buildings.GetSimulationRef(id).Access.IsValid);
            Assert.Equal(0, buildings.GetSimulationRef(id).NetworkId);
            Assert.True(economy.Utilities.WaterCapacityM3h > 0);

            void CheckWater(CityEconomyV2 city)
            {
                city.Utilities.RefreshUtilities(12);
                Assert.True(city.Buildings.TryGet(id, out var current));
                Assert.True(current.Access.IsValid);
                Assert.NotEqual(0, current.NetworkId);
                Assert.True(current.Powered);
                Assert.True(city.Utilities.WaterCapacityM3h > 0);
            }
        }

        [Fact]
        public void ShorePumpFacesInlandWithoutAddingARoad()
        {
            var map = Hillside();
            var roads = new RoadNetworkV2(map.WorldSize);
            var buildings = new BuildingManagerV2(roads, map, Budget);
            var economy = new CityEconomyV2(buildings);
            var point = new Vec2(90f, 153.75f);
            Assert.True(economy.QuoteDetachedBuilding(BuildingModel.WaterPump, point, false, out var planned, out _));
            Assert.True(planned.Footprint.Axis.PerpLeft.Z < 0);
            Assert.False(planned.Access.IsValid);
            Assert.True(economy.TryBuildDetachedBuilding(BuildingModel.WaterPump, point, false, out _, out _));
        }

        [Fact]
        public void RoadMeasurementsFollowThePlannedCurveAndReferenceDirection()
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var request = new RoadBuildRequest
            {
                Kind = RoadKind.Street,
                Curve = new CubicBezier3D(new Vec3(48, 0, 100), new Vec3(80, 0, 130), new Vec3(112, 0, 130), new Vec3(144, 0, 100))
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, terrain, request, out var plan), plan.Failure.ToString());
            Assert.True(plan.MeasuredLength > 96);
            Assert.Equal(plan.NewEdges[0].Length, plan.MeasuredLength, 3);
            Assert.Equal(0f, RoadBuilderV2.ConnectionAngle(new Vec2(1, 0), new Vec2(-1, 0), false), 3);
            Assert.Equal(90f, RoadBuilderV2.ConnectionAngle(new Vec2(1, 0), new Vec2(0, 1), true), 3);
            Assert.Equal(180f, RoadBuilderV2.ConnectionAngle(new Vec2(1, 0), new Vec2(1, 0), false), 3);
            var end = RoadBuilderV2.PointAtLockedLength(terrain, new Vec3(48, 0, 100), new Vec2(144, 100), 0, 80);
            Assert.Equal(128f, end.X, 2);
            Assert.Equal(100f, end.Z, 2);
        }

        [Fact]
        public void ParkingPolicyPreservesPaintParcelBuildingAndTerrainThroughUndoRedo()
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var start = new Vec3(32, 0, 96);
            var end = new Vec3(224, 0, 96);
            var edge = roads.AddEdge(roads.AddNode(start), roads.AddNode(end),
                CubicBezier3D.Line(start, end), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, Budget, zones);
            zones.FillEdgeSide(edge, 1, ZoneCategory.Residential, ZoneDensity.Low);
            Assert.True(zones.TryGetSlot(edge, 1, 8, 0, out var originalSlot));
            Assert.True(buildings.TryDevelop(originalSlot, out var placement));
            Assert.True(buildings.TryGet(placement.BuildingId, out var original));
            terrain.SetHeight(20 * terrain.VertexResolution + 24, 0.5f);
            int terrainVersion = terrain.Version;

            Assert.True(RoadBuilderV2.TryEditEdge(roads, terrain, edge, RoadKind.Street, 0,
                RoadEditFlags.NoCurbParking, out var policy, out _));
            VerifyFrontage();
            Assert.True(policy.Undo());
            VerifyFrontage();
            Assert.True(policy.Redo());
            VerifyFrontage();

            void VerifyFrontage()
            {
                zones.SyncWithRoadNetwork();
                Assert.Equal(terrainVersion, terrain.Version);
                Assert.True(zones.TryGetSlot(edge, 1, 8, 0, out var slot));
                Assert.Equal(originalSlot.Id, slot.Id);
                Assert.Equal(originalSlot.Footprint, slot.Footprint);
                Assert.Equal(originalSlot.Category, slot.Category);
                Assert.True(buildings.TryGet(original.Id, out var current));
                Assert.Equal(original.OwnerParcel, current.OwnerParcel);
                Assert.Equal(original.Position, current.Position);
                Assert.Equal(original.Access.RoadPoint, current.Access.RoadPoint);
            }
        }

        [Theory]
        [InlineData(ZoneCategory.Residential, ZoneDensity.Low, 8, 20)]
        [InlineData(ZoneCategory.Residential, ZoneDensity.Medium, 16, 24)]
        [InlineData(ZoneCategory.Residential, ZoneDensity.High, 20, 28)]
        [InlineData(ZoneCategory.Commercial, ZoneDensity.Low, 16, 20)]
        [InlineData(ZoneCategory.Commercial, ZoneDensity.Medium, 20, 24)]
        [InlineData(ZoneCategory.Commercial, ZoneDensity.High, 24, 28)]
        [InlineData(ZoneCategory.Industrial, ZoneDensity.Low, 16, 20)]
        [InlineData(ZoneCategory.Industrial, ZoneDensity.Medium, 20, 24)]
        [InlineData(ZoneCategory.Industrial, ZoneDensity.High, 24, 28)]
        public void DevelopmentUsesMetreSizedLots(ZoneCategory category, ZoneDensity density, float width, float depth)
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var start = new Vec3(32, 0, 96);
            var end = new Vec3(224, 0, 96);
            var edge = roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, Budget, zones);
            zones.FillEdgeSide(edge, 1, category, density);
            Assert.True(zones.TryGetSlot(edge, 1, 2, 0, out var frontage));
            Assert.True(buildings.TryDevelop(frontage, out var command));
            Assert.True(buildings.TryGet(command.BuildingId, out var building));
            Assert.Equal(width, building.Width);
            Assert.Equal(depth, building.Depth);
            Assert.Equal(width / 2, building.Footprint.HalfWidth);
            Assert.Equal(depth / 2, building.Footprint.HalfDepth);
            Assert.True(zones.TryGetParcel(building.OwnerParcel, out var parcel));
            Assert.Equal((int)(width * depth / 16), parcel.SlotIds.Length);
            var facts = UtilitiesV2.Facts(building);
            Assert.Equal(1, facts.LotWidth);
            Assert.Equal(1, facts.LotDepth);
            if (category == ZoneCategory.Residential)
                Assert.InRange(building.Height / (density == ZoneDensity.Low ? 2 : BuildingManagerV2.ZoneStoreys(building.Density)), 3f, 3.3f);
            else if (category == ZoneCategory.Commercial)
                Assert.InRange((building.Height - 4.5f) / (BuildingManagerV2.ZoneStoreys(building.Density) - 1), 3.5f, 4f);
        }

        [Theory]
        [InlineData(BuildingModel.DieselPlant, 24, 16)]
        [InlineData(BuildingModel.WindPlant, 16, 16)]
        [InlineData(BuildingModel.GasPlant, 48, 32)]
        [InlineData(BuildingModel.CoalPlant, 64, 48)]
        [InlineData(BuildingModel.FusionPlant, 80, 64)]
        [InlineData(BuildingModel.WaterPump, 16, 12)]
        [InlineData(BuildingModel.LargeWaterPump, 32, 24)]
        [InlineData(BuildingModel.SewagePlant, 24, 16)]
        [InlineData(BuildingModel.WastewaterWorks, 48, 36)]
        [InlineData(BuildingModel.Landfill, 48, 36)]
        [InlineData(BuildingModel.Incinerator, 40, 32)]
        [InlineData(BuildingModel.RecyclingCentre, 36, 28)]
        public void UtilityParcelsAndExtensionsUseExactMetres(BuildingModel model, int width, int depth)
        {
            var map = Hillside();
            var roads = new RoadNetworkV2(map.WorldSize);
            bool shore = BuildingCatalog.HasShoreUtilityPipes(model);
            float streetZ = shore ? 159.5f - depth - RoadProfile.Get(RoadKind.Street).HalfWidth - 1 : 55;
            var start = new Vec3(12, 0, streetZ);
            var end = new Vec3(180, 0, streetZ);
            roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, map, Budget);
            var tap = new Vec2(96, shore ? 159.5f - depth * .5f : 71);
            Assert.True(buildings.TryPlaceManual(model, tap, 0, 1, out var command));
            Assert.True(buildings.TryGet(command.BuildingId, out var building));
            Assert.Equal(width / 4, BuildingCatalog.Footprint(model).Width);
            Assert.Equal(depth / 4, BuildingCatalog.Footprint(model).Depth);
            Assert.Equal((float)width, building.Width);
            Assert.Equal((float)depth, building.Depth);
            Assert.Equal(width * .5f, building.Footprint.HalfWidth);
            Assert.Equal(depth * .5f, building.Footprint.HalfDepth);
            var box = building.Footprint;
            for (int i = 0; i < BuildingCatalog.UtilityPipeCount(model); i++)
            {
                var outlet = box.Center + box.Axis.PerpRight * (box.HalfDepth + BuildingCatalog.UtilityPipeReach)
                    + box.Axis * BuildingCatalog.UtilityPipeOffset(model, i);
                Assert.True(map.WaterDepth(outlet.X, outlet.Z) > 0);
            }
            if (!CampusCatalog.TryLayout(building, out var campus)) return;
            Assert.Equal(width, campus.WidthM);
            Assert.Equal(depth, campus.DepthM);
            foreach (var slot in campus.Slots)
            {
                Assert.True(buildings.TryAttachExtension(building.Id, slot.Name, slot.Kind, out var annex));
                Assert.True(buildings.TryGet(annex.BuildingId, out var wing));
                float clearance = MathF.Abs(Vec2.Dot(wing.Footprint.Center - box.Center, box.Axis))
                    - box.HalfWidth - wing.Footprint.HalfWidth;
                Assert.InRange(clearance, -.001f, .001f);
                if (slot.Kind == BuildingExtensionKind.PumpModule)
                {
                    Assert.True(buildings.GetSimulationRef(building.Id).HasUtilityModule);
                    Assert.True(annex.Undo());
                    Assert.False(buildings.GetSimulationRef(building.Id).HasUtilityModule);
                }
            }
        }

        private static RestoredCityV2 ReloadTwice(CityEconomyV2 economy)
        {
            var snapshot = CitySnapshotV2.Capture(economy, new MapSpec(MapStyle.RiverDelta, 1));
            var options = new System.Text.Json.JsonSerializerOptions { IncludeFields = true };
            for (int i = 0; ; i++)
            {
                string json = System.Text.Json.JsonSerializer.Serialize(snapshot, options);
                var decoded = System.Text.Json.JsonSerializer.Deserialize<CitySnapshotV2>(json, options);
                UnityJsonSaveTests.LikeJsonUtility(decoded);
                Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var city));
                if (i == 1) return city;
                snapshot = CitySnapshotV2.Capture(city);
            }
        }

        private static ContinuousHeightmap Hillside()
        {
            var map = new ContinuousHeightmap(97, 2);
            for (int x = 0; x < 97; x++)
                for (int z = 0; z < 97; z++)
                    map.SetHeight(x * 97 + z, (160 - z * 2) * .03f);
            return map;
        }

        [Fact]
        public void ValidShorePumpIsRejectedNearLandfill()
        {
            var terrain = Hillside();
            var roads = new RoadNetworkV2(terrain.WorldSize);
            float streetZ = 159.5f - 12 - RoadProfile.Get(RoadKind.Street).HalfWidth - 1;
            var start = new Vec3(20, 1, streetZ);
            var end = new Vec3(160, 1, streetZ);
            roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            var manager = new BuildingManagerV2(roads, terrain, Budget);
            var target = new Vec2(90, 153);
            Assert.True(manager.TryQuoteManualPlacement(BuildingModel.WaterPump, target, 0, 1, out _));
            manager.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(0, 1), Model = BuildingModel.Landfill, Type = CellType.CivicService,
                Position = new Vec3(90, 1, 105), Width = 4, Depth = 4, Height = 3, Level = 1,
                Footprint = new Obb2D(new Vec2(90, 105), 2, 2, 1, 0)
            });
            Assert.False(manager.TryQuoteManualPlacement(BuildingModel.WaterPump, target, 0, 1, out _, out var failure));
            Assert.Equal(BuildingPlacementFailure.PollutedSite, failure);
            Assert.False(new CityEconomyV2(manager).TryBuildDetachedBuilding(BuildingModel.WaterPump, target, false, out _, out _));
        }

        private static int[] Heights(ContinuousHeightmap map)
        {
            var bits = new int[map.VertexResolution * map.VertexResolution];
            for (int i = 0; i < bits.Length; i++) bits[i] = BitConverter.SingleToInt32Bits(map.Height(i));
            return bits;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void EveryModelGradesRotatedFoundationAndRoundTripsExactly(bool curved)
        {
            var map = Hillside();
            var network = new RoadNetworkV2(map.WorldSize);
            var start = new Vec3(48, 3, 36);
            var end = start + new Vec3(MathF.Cos(Angle) * 110, 0, MathF.Sin(Angle) * 88);
            var curve = curved ? new CubicBezier3D(start, start + new Vec3(31, 0, 14), end - new Vec3(27, 0, 18), end) : CubicBezier3D.Line(start, end);
            var edge = network.AddEdge(network.AddNode(start), network.AddNode(end), curve, RoadKind.Street);
            var zones = new ZoneStripSystem(network, map);
            var manager = new BuildingManagerV2(network, map, Budget, zones);
            int[] before = Heights(map);
            var models = (BuildingModel[])Enum.GetValues(typeof(BuildingModel));
            foreach (var model in models)
            {
                if (BuildingRules.NeedsRealTerrain(model)) continue; // This fixture has a synthetic hillside.
                if (SchoolCatalog.TryGet(model, out _) || BuildingRules.IsVietnamIndustrial(model) || BuildingRules.IsVietnamCommercial(model) || BuildingRules.IsVietnamResidential(model) || BuildingRules.IsMarinePort(model) || BuildingRules.IsAirport(model)) continue;
                var size = model == BuildingModel.RailStation ? new BuildingFootprint(3, 2) : BuildingCatalog.Footprint(model);
                float rotatedExtent = 2 * (MathF.Abs(MathF.Sin(Angle)) * size.Width + MathF.Abs(MathF.Cos(Angle)) * size.Depth);
                var mid = curve.Evaluate(.5f);
                var target = BuildingManagerV2.NeedsRoad(model) ? new Vec2(mid.X - 6, mid.Z + 8) :
                    BuildingManagerV2.NeedsShore(model) ? new Vec2(110, BuildingCatalog.HasShoreUtilityPipes(model) ? 159.75f - size.Depth * 2 : 159.9f - rotatedExtent) : new Vec2(50, 125);
                float yaw = BuildingCatalog.HasShoreUtilityPipes(model) ? 0 : Angle;
                bool shoreRoad = BuildingManagerV2.NeedsRoad(model) && BuildingManagerV2.NeedsShore(model);
                var frontage = edge;
                var frontageCurve = curve;
                if (shoreRoad)
                {
                    float z = 159.5f - BuildingManagerV2.ManualDimensions(model).Depth - RoadProfile.Get(RoadKind.Street).HalfWidth - 2;
                    // Keep the test frontage shorter than the venue to prevent a second, shifted site.
                    var left = new Vec3(88, 1, z);
                    var right = new Vec3(92, 1, z);
                    frontage = network.AddEdge(network.AddNode(left), network.AddNode(right), CubicBezier3D.Line(left, right), RoadKind.Street);
                    Assert.True(network.TryGetEdge(frontage, out var street));
                    frontageCurve = street.Curve;
                    target = new Vec2(90, z + 10);
                }
                Assert.True(manager.TryPlaceManual(model, target, yaw, 2, out var placed), model.ToString());
                Assert.True(manager.TryGet(placed.BuildingId, out var b));
                Assert.True(b.Width >= size.Width * 4);
                Assert.True(b.Depth >= size.Depth * 4);
                Assert.Equal(b.Width / 2, b.Footprint.HalfWidth);
                Assert.Equal(b.Depth / 2, b.Footprint.HalfDepth);
                Assert.False(zones.IntersectsRoad(b.Footprint, null));
                if (BuildingManagerV2.NeedsRoad(model))
                {
                    Assert.Equal(frontage, b.Access.EdgeId);
                    Assert.True(b.Access.IsValid);
                    frontageCurve.SampleAtDistance(b.Access.Distance, out var center, out _);
                    var curb = new Vec2(b.Access.RoadPoint.X, b.Access.RoadPoint.Z);
                    Assert.Equal(RoadProfile.Get(RoadKind.Street).HalfWidth, Vec2.Distance(curb, new Vec2(center.X, center.Z)), 3);
                    if (CampusCatalog.TryGet(model, out var campus) && campus.Entrance != CampusGate.Middle)
                    {
                        var gate = b.Footprint.Center + b.Footprint.Axis.PerpLeft * b.Footprint.HalfDepth +
                            b.Footprint.Axis * ((int)campus.Entrance * b.Width * .325f);
                        Assert.InRange(Vec2.Distance(curb, gate), 0, 4);
                    }
                    else if (curved && BuildingCatalog.MetricUtilityHeight(model) > 0)
                        Assert.InRange(Vec2.Distance(curb, b.Footprint.Center) - b.Depth / 2, 1.999f, 5.001f);
                    else Assert.Equal(2 + b.Depth / 2, Vec2.Distance(curb, b.Footprint.Center), 3);
                }
                else if (!BuildingManagerV2.NeedsShore(model)) Assert.Equal(Angle, b.YawRadians);
                Assert.False(manager.TryPlaceManual(model, target, yaw, 2, out _));
                Assert.True(manager.Money < Budget);
                int count = 0;
                for (int i = 0; i < before.Length; i++)
                {
                    if (!b.Footprint.ContainsPoint(new Vec2((i / 97) * 2, (i % 97) * 2))) continue;
                    Assert.Equal(b.Position.Y, map.Height(i)); count++;
                }
                Assert.True(count > 0);
                int[] after = Heights(map);
                Assert.True(placed.Undo());
                Assert.Equal(Budget, manager.Money);
                Assert.Equal(before, Heights(map));
                Assert.False(manager.TryGet(placed.BuildingId, out _));
                Assert.True(manager.TryQuoteManualPlacement(model, target, yaw, 2, out _));
                Assert.True(placed.Redo());
                Assert.True(manager.TryGet(placed.BuildingId, out _));
                Assert.Equal(after, Heights(map));
                Assert.True(placed.Undo());
                if (shoreRoad) Assert.True(network.RemoveEdge(frontage));
            }
        }

        [Theory]
        [InlineData(BuildingModel.Harbor)]
        [InlineData(BuildingModel.CargoPort)]
        [InlineData(BuildingModel.FerryTerminal)]
        [InlineData(BuildingModel.Marina)]
        [InlineData(BuildingModel.FestivalStage)]
        [InlineData(BuildingModel.WaterPump)]
        [InlineData(BuildingModel.LargeWaterPump)]
        [InlineData(BuildingModel.SewagePlant)]
        [InlineData(BuildingModel.WastewaterWorks)]
        public void ShoreBuildingSnapsToTheCurbAndFacesTheRoad(BuildingModel model)
        {
            var map = Hillside();
            var roads = new RoadNetworkV2(map.WorldSize);
            float depth = BuildingManagerV2.ManualDimensions(model).Depth;
            float streetZ = 159.5f - depth - RoadProfile.Get(RoadKind.Street).HalfWidth - 1;
            var start = new Vec3(20, 1, streetZ);
            var end = new Vec3(160, 1, streetZ);
            var edge = roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            var manager = new BuildingManagerV2(roads, map, Budget);
            var target = new Vec2(90, 159 - depth / 2);

            Assert.True(manager.TryQuoteManualPlacement(model, target, 0, 1, out var preview));
            Assert.True(manager.TryPlaceManual(model, target, 0, 1, out var placed));
            Assert.True(manager.TryGet(placed.BuildingId, out var b));
            Assert.Equal(edge, b.Access.EdgeId);
            Assert.Equal(preview.Footprint, b.Footprint);
            Assert.Equal(159.5f - depth / 2, b.Position.Z, 3);
            Assert.InRange(MathF.Cos(b.YawRadians), -1, -.999f);
            Assert.True(map.IsLand(b.Position.X, b.Position.Z + depth / 2));
            Assert.False(map.IsLand(b.Position.X, b.Position.Z + depth / 2 + map.VertexSpacing));
        }

        [Fact]
        public void ShoreSnapSlidesAlongTheSameRoadWhenTheClosestCurbIsInland()
        {
            var map = Hillside();
            var roads = new RoadNetworkV2(map.WorldSize);
            var inland = new Vec3(.1f, 0, -1).Normalized * RoadProfile.Get(RoadKind.Street).ParkingShoulder;
            var start = new Vec3(20, 1, 133) + inland;
            var end = new Vec3(140, 1, 145) + inland;
            var curve = CubicBezier3D.Line(start, end);
            var edge = roads.AddEdge(roads.AddNode(start), roads.AddNode(end), curve, RoadKind.Street);
            var manager = new BuildingManagerV2(roads, map, Budget);
            var target = new Vec2(65 + inland.X, 147 + inland.Z);
            float closest = curve.ClosestPoint(target, out _, out _);

            Assert.True(manager.TryQuoteManualPlacement(BuildingModel.WaterPump, target, 0, 1, out var b));
            Assert.Equal(edge, b.Access.EdgeId);
            Assert.InRange(b.Access.Distance - closest, 1, 24);

            for (int i = 0; i < 64; i++)
                manager.TryQuoteManualPlacement(BuildingModel.WaterPump, target, 0, 1, out _);
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20; i++)
                manager.TryQuoteManualPlacement(BuildingModel.WaterPump, target, 0, 1, out _);
            Assert.Equal(allocated, GC.GetAllocatedBytesForCurrentThread());
        }

        [Theory]
        [InlineData(126)] // Outside the 24 m search radius.
        [InlineData(133)] // Inside the radius, but every snapped pose is too far inland.
        public void ShorePlacementFacesAwayFromWaterWhenTheRoadCannotBeUsed(float streetZ)
        {
            var map = Hillside();
            var roads = new RoadNetworkV2(map.WorldSize);
            var start = new Vec3(20, 1, streetZ);
            var end = new Vec3(160, 1, streetZ);
            roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            var manager = new BuildingManagerV2(roads, map, Budget);
            var target = new Vec2(90, 153.75f);

            Assert.True(manager.TryPlaceManual(BuildingModel.WaterPump, target, 0, 1, out var placed));
            Assert.True(manager.TryGet(placed.BuildingId, out var b));
            Assert.False(b.Access.IsValid);
            Assert.Equal(target, b.Footprint.Center);
            Assert.InRange(MathF.Cos(b.YawRadians), -1, -.999f);
        }

        [Fact]
        public void PlacementQuoteDistinguishesMissingShoreAndMissingRoad()
        {
            var map = Hillside();
            var roads = new RoadNetworkV2(map.WorldSize);
            var start = new Vec3(20, 1, 50);
            var end = new Vec3(160, 1, 50);
            roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            var manager = new BuildingManagerV2(roads, map, Budget);

            Assert.False(manager.TryQuoteManualPlacement(BuildingModel.WaterPump, new Vec2(90, 60), 0, 1, out _, out var failure));
            Assert.Equal(BuildingPlacementFailure.NeedsShore, failure);
            Assert.False(manager.TryQuoteManualPlacement(BuildingModel.RowHouse, new Vec2(90, 100), 0, 1, out _, out failure));
            Assert.Equal(BuildingPlacementFailure.NeedsRoad, failure);
        }

        [Theory]
        [InlineData(2, ZoneCategory.Residential)]
        [InlineData(2, ZoneCategory.Commercial)]
        [InlineData(3, ZoneCategory.Industrial)]
        [InlineData(4, ZoneCategory.Residential)]
        public void ParcelReleasesAllSlots(byte size, ZoneCategory category)
        {
            var map = Hillside();
            var network = new RoadNetworkV2(map.WorldSize);
            var a = new Vec3(20, 2, 80); var b = new Vec3(140, 2, 80);
            var edge = network.AddEdge(network.AddNode(a), network.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var zones = new ZoneStripSystem(network, map);
            zones.FillEdgeSide(edge, 1, category, ZoneDensity.Medium);
            var manager = new BuildingManagerV2(network, map, Budget, zones);
            Assert.True(manager.TryPlaceOnParcel(edge, 1, 3, size, size, BuildingModel.Default, out var command));
            Assert.True(manager.TryGet(command.BuildingId, out var original));
            Assert.True(command.Undo()); Assert.True(command.Redo());
            Assert.True(manager.TryGet(command.BuildingId, out var building));
            Assert.Equal(original.OwnerParcel, building.OwnerParcel);
            Assert.True(zones.TryGetParcel(building.OwnerParcel, out var parcel));
            Assert.Equal(parcel.Footprint, building.Footprint);
            Assert.Equal(parcel.YawRadians, building.YawRadians);
            Assert.Equal(parcel.FrontageDistance, building.Access.Distance);
            Assert.True(manager.RemoveBuilding(command.BuildingId));
            foreach (var slotId in parcel.SlotIds)
            {
                Assert.True(zones.TryGetSlot(slotId, out var slot));
                Assert.False(slot.OccupyingBuilding.IsValid);
            }
        }

        [Fact]
        public void RoadJunctionWaterSlopeAndFundsRejectPlacementWithoutSideEffects()
        {
            var map = Hillside();
            var roads = new RoadNetworkV2(map.WorldSize);
            var center = new Vec3(80, 2, 80);
            var junction = roads.AddNode(center);
            foreach (var end in new[] { new Vec3(30, 2, 80), new Vec3(130, 2, 80), new Vec3(103, 2, 130) })
                roads.AddEdge(junction, roads.AddNode(end), CubicBezier3D.Line(center, end), RoadKind.Street);
            var manager = new BuildingManagerV2(roads, map, Budget);
            Assert.False(manager.TryPlaceManual(BuildingModel.WindPlant, new Vec2(80, 80), Angle, 0, out _));
            Assert.False(manager.TryPlaceManual(BuildingModel.WindPlant, new Vec2(8, 180), Angle, 0, out _));
            Assert.False(manager.TryPlaceManual(BuildingModel.Harbor, new Vec2(145, 110), Angle, 0, out _));
            Assert.False(manager.TryPlaceManual(BuildingModel.WindPlant, new Vec2(0, 0), Angle, 0, out _));
            map.SetHeight(10 * 97 + 10, 12);
            Assert.False(manager.TryPlaceManual(BuildingModel.WindPlant, new Vec2(20, 20), 0, 0, out _));
            var broke = new BuildingManagerV2(roads, map, 0);
            Assert.False(broke.TryPlaceManual(BuildingModel.WindPlant, new Vec2(120, 140), 0, 0, out _));
            Assert.Equal(Budget, manager.Money);
            Assert.Equal(0, manager.Version);
        }

        [Fact]
        public void NearbyHousesAlongDiagonalStreetSelectDifferentStyles()
        {
            var map = Hillside();
            var roads = new RoadNetworkV2(map.WorldSize);
            var a = new Vec3(30, 2, 40);
            var direction = new Vec3(MathF.Cos(Angle), 0, MathF.Sin(Angle));
            var b = a + direction * 90;
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var manager = new BuildingManagerV2(roads, map, Budget);
            Assert.True(manager.TryPlaceManual(BuildingModel.RowHouse, new Vec2(55, 65), 0, 1, out var first));
            Assert.True(manager.TryPlaceManual(BuildingModel.RowHouse, new Vec2(55 + direction.X * 18, 65 + direction.Z * 18), 0, 1, out var second));
            Assert.True(manager.TryGet(first.BuildingId, out var house1));
            Assert.True(manager.TryGet(second.BuildingId, out var house2));
            Assert.NotEqual(house1.Style, house2.Style);
            Assert.False(Geometry2D.Overlaps(house1.Footprint, house2.Footprint));
        }

        [Fact]
        public void ExtensionsAndConcaveParksRespectParentsAndRoadSurfaces()
        {
            var map = new ContinuousHeightmap(97, 2);
            var network = new RoadNetworkV2(map.WorldSize);
            var a = new Vec3(35, 3, 50); var b = a + new Vec3(80, 0, 80 * MathF.Tan(Angle));
            network.AddEdge(network.AddNode(a), network.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var manager = new BuildingManagerV2(network, map, Budget);
            Assert.True(manager.TryPlaceManual(BuildingModel.PrimarySchool, new Vec2(60, 80), 0, 1, out var school));
            Assert.True(manager.TryGet(school.BuildingId, out var campus));
            Assert.True(CampusCatalog.TryLayout(campus, out var schoolLayout));
            var slot = schoolLayout.Slots[1];
            var wingPoint = slot.Footprint(campus.Footprint).Center;
            Assert.True(manager.TryAttachSchoolWing(school.BuildingId, wingPoint, campus.YawRadians, out var wing),
                manager.SlotIssue(campus, slot).ToString());
            Assert.True(manager.TryGet(wing.BuildingId, out var annex));
            Assert.Equal(school.BuildingId, annex.ParentBuildingId);
            Assert.NotEqual(campus.Style, annex.Style);
            int afterWing = manager.Money;
            Assert.True(wing.Undo());
            Assert.Equal(afterWing + BuildingRules.SchoolWing(campus.Model).Cost, manager.Money);
            Assert.True(wing.Redo());
            Assert.Equal(afterWing, manager.Money);
            Street(network, 127 - RoadProfile.Get(RoadKind.Street).HalfWidth - 1);
            Assert.True(manager.TryPlaceManual(BuildingModel.RiceFarm, new Vec2(30, 130), Angle, 1, out var farm));
            var polygon = new[] { new Vec2(43, 127), new Vec2(55, 127), new Vec2(55, 131), new Vec2(48, 131), new Vec2(48, 137), new Vec2(43, 137) };
            Assert.True(manager.TryAttachFarmField(farm.BuildingId, polygon, out var field));
            Assert.False(manager.TryPlaceCustomPark(polygon, out _));
            Assert.True(manager.TryGet(field.BuildingId, out var land));
            Assert.Equal(farm.BuildingId, land.ParentBuildingId);
            int afterField = manager.Money;
            Assert.True(field.Undo());
            Assert.Equal(afterField + BuildingRules.FarmFieldCost, manager.Money);
            Assert.True(field.Redo());
            Assert.Equal(afterField, manager.Money);
            Assert.True(field.Undo());
            Assert.True(manager.TryPlaceCustomPark(polygon, out _));
            Assert.False(manager.TryPlaceCustomPark(new[] { new Vec2(32, 49), new Vec2(39, 49), new Vec2(39, 54) }, out _));
        }
    
        [Fact]
        public void CustomPlazaUsesPlazaModelAndCannotOverlapParks()
        {
            var map = Hillside();
            var network = new RoadNetworkV2(map.WorldSize);
            var a = new Vec3(35, 3, 50); var b = a + new Vec3(80, 0, 80 * MathF.Tan(Angle));
            network.AddEdge(network.AddNode(a), network.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var manager = new BuildingManagerV2(network, map, Budget);
            Street(network, 127 - RoadProfile.Get(RoadKind.Street).HalfWidth - 1);
            var park = new[] { new Vec2(43, 127), new Vec2(55, 127), new Vec2(55, 137), new Vec2(43, 137) };
            Assert.True(manager.TryPlaceCustomPark(park, out _));
            Assert.False(manager.TryPlaceCustomPlaza(park, out _));
            var plaza = new[] { new Vec2(63, 127), new Vec2(75, 127), new Vec2(75, 131), new Vec2(69, 131), new Vec2(69, 137), new Vec2(63, 137) };
            int before = manager.Money;
            Assert.True(manager.TryPlaceCustomPlaza(plaza, out var command));
            Assert.True(manager.Money <= before);
            Assert.True(manager.TryGet(command.BuildingId, out var built));
            Assert.Equal(BuildingModel.Plaza, built.Model);
            Assert.Equal(CellType.CivicService, built.Type);
            Assert.Equal(6, built.CustomPolygon.Length);
            Assert.True(command.Undo());
            Assert.False(manager.TryGet(command.BuildingId, out _));
            Assert.False(manager.TryPlaceCustomPlaza(new[] { new Vec2(1, 1), new Vec2(2, 2) }, out _));
        }

        [Fact]
        public void OfficeDemandFollowsGraduatesNotRetail()
        {
            Assert.True(CityEconomyV2.ComputeOfficeDemand(100, 100, 0, 0) > 0);
            Assert.True(CityEconomyV2.ComputeOfficeDemand(0, 0, 0, 0) < 0);
            Assert.True(CityEconomyV2.ComputeOfficeDemand(10, 10, 200, 0) < 0);
            Assert.Equal(CityEconomyV2.ComputeOfficeDemand(50, 50, 30, 0) + 6, CityEconomyV2.ComputeOfficeDemand(50, 50, 30, 6));
            Assert.InRange(CityEconomyV2.ComputeOfficeDemand(int.MaxValue / 200, 0, 0, 0), -100, 100);
        }

        [Theory]
        [InlineData(BuildingModel.RowHouse, 50, 0)]
        [InlineData(BuildingModel.Villa, 100, 0)]
        [InlineData(BuildingModel.Apartment, 130, 500)]
        public void ResidentialModelsPlaceChargeAndUndoThroughV2(BuildingModel model, int expectedCost, int expectedUnlock)
        {
            var map = Hillside();
            var roads = new RoadNetworkV2(map.WorldSize);
            var a = new Vec3(30, 2, 60);
            var b = new Vec3(130, 2, 60);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var manager = new BuildingManagerV2(roads, map, Budget);
            var changed = new List<EntityId>();
            manager.BuildingChanged += changed.Add;

            Assert.Equal(expectedCost, BuildingCatalog.Get(model).Cost);
            Assert.Equal(expectedUnlock, BuildingCatalog.UnlockPopulation(model));

            Assert.True(manager.TryPlaceManual(model, new Vec2(80, 72), 0, 1, out var placed));
            Assert.Equal(Budget - expectedCost, manager.Money);
            Assert.Contains(placed.BuildingId, changed);
            Assert.True(manager.TryGet(placed.BuildingId, out var entity));
            Assert.Equal(model, entity.Model);
            Assert.Equal(CellType.Residential, entity.Type);

            changed.Clear();
            Assert.True(placed.Undo());
            Assert.Equal(Budget, manager.Money);
            Assert.False(manager.TryGet(placed.BuildingId, out _));
            Assert.Contains(placed.BuildingId, changed);

            changed.Clear();
            Assert.True(placed.Redo());
            Assert.Equal(Budget - expectedCost, manager.Money);
            Assert.True(manager.TryGet(placed.BuildingId, out _));
            Assert.Contains(placed.BuildingId, changed);

            var shortFunds = new BuildingManagerV2(roads, map, expectedCost - 1);
            Assert.False(shortFunds.TryPlaceManual(model, new Vec2(80, 72), 0, 1, out _));
            Assert.Equal(expectedCost - 1, shortFunds.Money);
        }

        [Fact]
        public void AllNewBuildingPathsEmitBuildingChangedWhileRestoreDoesNot()
        {
            var map = Hillside();
            var roads = new RoadNetworkV2(map.WorldSize);
            var a = new Vec3(20, 2, 60);
            var b = new Vec3(150, 2, 60);
            var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, map);
            zones.FillEdgeSide(edge, 1, ZoneCategory.Residential, ZoneDensity.Low);
            var manager = new BuildingManagerV2(roads, map, Budget, zones);
            var changed = new List<EntityId>();
            manager.BuildingChanged += changed.Add;

            Assert.True(manager.TryPlaceManual(BuildingModel.RowHouse, new Vec2(40, 48), 0, 1, out var manual));
            Assert.Contains(manual.BuildingId, changed);

            changed.Clear();
            Assert.False(manager.TryPlaceOnParcel(edge, 1, 12, 1, 1, BuildingModel.Default, out _));
            Assert.Empty(changed);
            Assert.True(manager.TryPlaceOnParcel(edge, 1, 12, 2, 5, BuildingModel.Default, out var grown));
            Assert.Contains(grown.BuildingId, changed);

            changed.Clear();
            Assert.True(manager.TryPlaceManual(BuildingModel.PrimarySchool, new Vec2(105, 72), 0, 1, out var school));
            Assert.True(manager.TryGet(school.BuildingId, out var campus));
            Assert.True(CampusCatalog.TryLayout(campus, out var layout));
            var wingCenter = layout.Slots[1].Footprint(campus.Footprint).Center;
            changed.Clear();
            Assert.True(manager.TryAttachSchoolWing(school.BuildingId, wingCenter, campus.YawRadians, out var wing));
            Assert.Contains(wing.BuildingId, changed);

            Street(roads, 115 - RoadProfile.Get(RoadKind.Street).HalfWidth - 1);
            var parkPoly = new[] { new Vec2(30, 115), new Vec2(44, 115), new Vec2(44, 127), new Vec2(30, 127) };
            changed.Clear();
            Assert.True(manager.TryPlaceCustomPark(parkPoly, out var park));
            Assert.Contains(park.BuildingId, changed);

            var plazaPoly = new[] { new Vec2(54, 115), new Vec2(68, 115), new Vec2(68, 127), new Vec2(54, 127) };
            changed.Clear();
            Assert.True(manager.TryPlaceCustomPlaza(plazaPoly, out var plaza));
            Assert.Contains(plaza.BuildingId, changed);

            Assert.True(manager.TryPlaceManual(BuildingModel.RiceFarm, new Vec2(85, 120), 0, 0, out var farm));
            var fieldPoly = new[] { new Vec2(99, 115), new Vec2(113, 115), new Vec2(113, 127), new Vec2(99, 127) };
            changed.Clear();
            Assert.True(manager.TryAttachFarmField(farm.BuildingId, fieldPoly, out var field));
            Assert.Contains(field.BuildingId, changed);

            var restoredManager = new BuildingManagerV2(roads, map, Budget, zones);
            var restoredEvents = new List<EntityId>();
            restoredManager.BuildingChanged += restoredEvents.Add;
            Assert.True(manager.TryGet(park.BuildingId, out var savedPark));
            restoredManager.RestoreBuilding(savedPark);
            Assert.Empty(restoredEvents);
            Assert.True(restoredManager.TryGet(savedPark.Id, out _));
        }

        [Fact]
        public void LegacyParkingLotRetainsSavedDimensions()
        {
            var map = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(map.WorldSize);
            var buildings = new BuildingManagerV2(roads, map, Budget);
            var saved = new SavedBuildingEntity(new BuildingEntity
            {
                Id = new EntityId(1, 1),
                Model = BuildingModel.ParkingLot,
                Type = CellType.CivicService,
                Position = new Vec3(72, 0, 72),
                Footprint = new Obb2D(new Vec2(72, 72), 10, 6, 1, 0),
                Width = 20,
                Depth = 12,
                Height = 1.8f,
                RuleLotWidth = 5,
                RuleLotDepth = 3,
                Level = 1
            });
            buildings.RestoreBuilding(saved.Value);
            Assert.True(buildings.TryGet(saved.Id.Value, out var restored));
            Assert.Equal(20f, restored.Width);
            Assert.Equal(12f, restored.Depth);
            Assert.Equal(10f, restored.Footprint.HalfWidth);
            Assert.Equal(6f, restored.Footprint.HalfDepth);
        }

        [Fact]
        public void ParkingLotPlacesNextToStraightAndCurvedRoadsAndReportsInsufficientFunds()
        {
            var map = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(map.WorldSize);
            // Straight street
            var a = roads.AddNode(new Vec3(30, 0, 60));
            var b = roads.AddNode(new Vec3(180, 0, 60));
            roads.AddEdge(a, b, CubicBezier3D.Line(new Vec3(30, 0, 60), new Vec3(180, 0, 60)), RoadKind.Street);
            // Gently curved street (concave bend where a 24m-wide lot clips the curb at base setback = 1m)
            var c = roads.AddNode(new Vec3(40, 0, 140));
            var d = roads.AddNode(new Vec3(180, 0, 140));
            var curved = new CubicBezier3D(new Vec3(40, 0, 140), new Vec3(85, 0, 165), new Vec3(135, 0, 165), new Vec3(180, 0, 140));
            roads.AddEdge(c, d, curved, RoadKind.Street);

            var zones = new ZoneStripSystem(roads, map);
            var manager = new BuildingManagerV2(roads, map, Budget, zones);

            // 1. Straight road placement succeeds at true 24m x 24m scale.
            Assert.True(manager.TryQuoteManualPlacement(BuildingModel.ParkingLot, new Vec2(100, 72), 0, 1, out var straightQuote));
            Assert.Equal(24f, straightQuote.Width);
            Assert.Equal(24f, straightQuote.Depth);
            Assert.True(manager.TryPlaceManual(BuildingModel.ParkingLot, new Vec2(100, 72), 0, 1, out var placedStraight));
            Assert.True(manager.TryGet(placedStraight.BuildingId, out var lot));
            Assert.Equal(BuildingModel.ParkingLot, lot.Model);
            Assert.Equal(24f, lot.Width);
            Assert.Equal(24f, lot.Depth);

            // 2. Concave side of curved road succeeds cleanly via curved-road setback clearance.
            Assert.True(manager.TryPlaceManual(BuildingModel.ParkingLot, new Vec2(110, 144), 0, 1, out var placedCurved));
            Assert.True(manager.TryGet(placedCurved.BuildingId, out var curvedLot));
            Assert.False(zones.IntersectsRoad(curvedLot.Footprint, null));

            // 3. Insufficient funds reports InsufficientFunds rather than generic InvalidSite.
            var broke = new BuildingManagerV2(roads, map, CityBuildRules.ParkingLotCost - 1, zones);
            Assert.False(broke.TryQuoteManualPlacement(BuildingModel.ParkingLot, new Vec2(100, 72), 0, 1, out var brokeQuote, out var failure));
            Assert.Equal(BuildingPlacementFailure.InsufficientFunds, failure);
            Assert.True(brokeQuote.Access.IsValid);
        }
    }
}
