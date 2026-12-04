using System;
using System.IO;
using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2SnapshotAndDemoCityTests
    {
        private static readonly JsonSerializerOptions Fields = new JsonSerializerOptions { IncludeFields = true };
        private static string Encode(object value) => JsonSerializer.Serialize(value, value.GetType(), Fields);
        private static object Decode(string json, Type type)
        {
            try { return JsonSerializer.Deserialize(json, type, Fields); }
            catch (JsonException ex) { throw new FormatException("Invalid save JSON.", ex); }
        }

        private static CitySnapshotV2 RoundTrip(CitySnapshotV2 snapshot)
        {
            string json = Encode(snapshot);
            var decoded = (CitySnapshotV2)Decode(json, typeof(CitySnapshotV2));
            UnityJsonSaveTests.LikeJsonUtility(decoded);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var city));
            Assert.Equal(json, Encode(CitySnapshotV2.Capture(city)));
            return decoded;
        }

        [Fact]
        public void PlayerFacingEnumsHaveVietnameseLabels()
        {
            Check<RoadKind>(UiText.RoadKind);
            Check<RoadElevationMode>(UiText.Elevation);
            Check<ZoneCategory>(UiText.ZoneCategory);
            Check<ZoneDensity>(UiText.Density);
            Check<RoadBuildFailure>(UiText.RoadFailure);
            Check<RoadSnapKind>(UiText.Snap);

            static void Check<T>(Func<T, string> translate) where T : struct, Enum
            {
                foreach (T value in Enum.GetValues<T>())
                {
                    string label = translate(value);
                    Assert.False(string.IsNullOrWhiteSpace(label));
                    Assert.NotEqual(value.ToString(), label);

                }
            }
        }

        [Fact]
        public void EmptyAndLegacy()
        {
            var blank = RestoredCityV2.Create(MapSpec.Classic);
            var empty = RoundTrip(CitySnapshotV2.Capture(blank));
            Assert.Empty(empty.Buildings);
            Assert.Empty(empty.RoadNodes);
            var route = new SavedTransitRoute { Stops = null };
            var snapshot = CitySnapshotV2.Capture(blank.Economy, blank.Map, routes: new[] { route });
            Assert.Equal("", RoundTrip(snapshot).TransitRoutes[0].Name);
            Assert.Equal(SnapshotLoadResult.Incompatible, CitySnapshotV2.Restore(new CitySnapshotV2 { FormatVersion = 1 }, out _));
        }

        [Fact]
        public void InspectorUtilityChangesReachTheNextTickAndSurviveReload()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, 5000);
            var p = new Vec3(160, 0, 174);
            var q = new Vec3(215, 0, 174);
            city.Roads.AddEdge(city.Roads.AddNode(p), city.Roads.AddNode(q), CubicBezier3D.Line(p,q), RoadKind.Street);
            city.Buildings.RestoreBuilding(new BuildingEntity { Id = new EntityId(1, 1), Type = CellType.PowerPlant,
                Model = BuildingModel.WindPlant, Width = 8, Depth = 8, Position = new Vec3(200, 0, 182),
                Footprint = Obb2D.FromAngle(new Vec2(200, 182), 4, 4, 0) });
            var id = new EntityId(0, 1);
            city.Buildings.RestoreBuilding(new BuildingEntity { Id = id, Model = BuildingModel.LargeWaterPump,
                Width = 8, Depth = 8, Position = new Vec3(180, 0, 180),
                Footprint = Obb2D.FromAngle(new Vec2(180, 180), 4, 4, 0) });
            city.Economy.Tick();
            int money = city.Economy.Money;
            Assert.True(city.Buildings.InstallUtilityModule(id));
            Assert.False(city.Buildings.InstallUtilityModule(id));
            Assert.Equal(money - 1600, city.Economy.Money);
            Assert.True(city.Buildings.SetUtilityOutput(id, 130));
            Assert.False(city.Buildings.SetUtilityOutput(id, 130));
            city.Economy.Tick();
            Assert.Equal((1080 + UtilityCatalog.ModuleCapacity) * 130 / 100, city.Economy.Utilities.WaterCapacityM3h);
            var save = RoundTrip(CitySnapshotV2.Capture(city));
            Assert.True(save.Buildings[0].HasUtilityModule);
            Assert.Equal(130, save.Buildings[0].UtilityOutput);
        }

        [Fact]
        public void ConnectedPassengerStationsPurchaseOneReturningShuttleAndRestoreItsProgress()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, 2000);
            var a = new Vec3(100, 0, 100);
            var b = new Vec3(220, 0, 100);
            var start = Station(0, a);
            var end = Station(1, b);
            var from = city.Rails.AddNode(a);
            var to = city.Rails.AddNode(b);
            Assert.False(city.TryBuyPassengerTrain(start, end));
            Assert.False(city.TryBuyPassengerTrain(start, start));
            Assert.Equal(2000, city.Economy.Money);
            city.Rails.AddEdge(from, to, CubicBezier3D.Line(a, b));
            Assert.True(city.TryBuyPassengerTrain(start, end));
            Assert.Equal(420, city.Economy.Money);
            Assert.False(city.TryBuyPassengerTrain(start, end));
            city.Rails.StepTrains(8);
            var saved = RoundTrip(CitySnapshotV2.Capture(city));
            var shuttle = Assert.Single(saved.PurchasedShuttles);
            Assert.True(shuttle.Returning);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var restored));
            Assert.Single(restored.Rails.Trains);
            Assert.Equal(420, restored.Economy.Money);
            restored.Rails.StepTrains(1);
            Assert.True(Assert.Single(CitySnapshotV2.Capture(restored).PurchasedShuttles).Distance < shuttle.Distance);

            var rich = CitySnapshotV2.Capture(city);
            rich.Money = 50000;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(rich, out var configured));
            var first = Assert.Single(configured.Rails.Trains);
            Assert.Equal(RailPurchaseIssue.SecondTrack, configured.QuotePassengerTrain(start, end, RailEngine.Heavy,
                6, true, out _).Issue);
            Assert.False(configured.TryBuyPassengerTrain(start, end, RailEngine.Standard, 5));
            Assert.True(configured.TryBuyPassengerTrain(end, start, RailEngine.Heavy, 6));
            Assert.Equal(first, Assert.Single(configured.Rails.Trains));
            Assert.Equal(7, configured.Rails.CarCount(first));
            Assert.Equal(RailEngine.Heavy, configured.Rails.EngineOf(first));
            Assert.Equal(50000 - (2700 + 6 * 315), configured.Economy.Money);
            var mid = new Vec3(160, 0, 140);
            var alternate = configured.Rails.AddNode(mid);
            configured.Rails.AddEdge(from, alternate, CubicBezier3D.Line(a, mid));
            configured.Rails.AddEdge(alternate, to, CubicBezier3D.Line(mid, b));
            Assert.True(configured.TryBuyPassengerTrain(start, end, RailEngine.Standard, 4, true));
            var both = RoundTrip(CitySnapshotV2.Capture(configured));
            Assert.Equal(2, both.PurchasedShuttles.Length);
            Assert.Contains(both.PurchasedShuttles, t => t.Second && t.Wagons == 4);
            Assert.Contains(both.PurchasedShuttles, t => !t.Second && t.Wagons == 6);

            EntityId Station(int i, Vec3 p)
            {
                var id = new EntityId(i, 1);
                city.Buildings.RestoreBuilding(new BuildingEntity { Id = id, Model = BuildingModel.RailStation,
                    Width = 12, Depth = 10, Position = p,
                    Footprint = Obb2D.FromAngle(new Vec2(p.X, p.Z), 6, 5, 0) });
                return id;
            }
        }

        [Fact]
        public void LegacyStationsInsideLongTrackPreserveExistingServiceAndCanPurchaseAndUndoDemolition()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, 100000);
            var a = new Vec3(500, 0, 850);
            var b = new Vec3(1300, 0, 850);
            var from = city.Rails.AddNode(a);
            var to = city.Rails.AddNode(b);
            city.Rails.AddEdge(from, to, CubicBezier3D.Line(a, b));
            Assert.True(city.Rails.SetPassenger(from, to, RailEngine.Light, 2, false, 100000, out _));
            city.Rails.StepTrains(7);
            var first = Put(1, 680);
            var second = Put(2, 1020);
            var save = CitySnapshotV2.Capture(city);
            Assert.Single(save.RailEdges);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(save, out var loaded));
            Assert.Equal(3, loaded.Rails.Edges.Count);
            Assert.Equal(save.PurchasedShuttles[0].Distance, CitySnapshotV2.Capture(loaded).PurchasedShuttles[0].Distance);
            Assert.True(loaded.TryBuyPassengerTrain(first, second));
            var local = loaded.Rails.Trains[1];
            loaded.Rails.StepTrains(9);
            Assert.True(loaded.Rails.SampleCar(local, 0, out var head, out _, out _, out _));
            Assert.InRange(head.X, 680f, 1020f);
            int cost = loaded.Rails.PassengerOperatingCost;
            Assert.True(loaded.RemoveStation(first, out var undo));
            Assert.Single(loaded.Rails.Trains);
            Assert.True(loaded.Rails.PassengerOperatingCost < cost);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(RoundTrip(CitySnapshotV2.Capture(loaded)), out var demolished));
            Assert.Single(demolished.Rails.Trains);
            Assert.True(undo());
            Assert.Equal(cost, loaded.Rails.PassengerOperatingCost);
            Assert.Contains(local, loaded.Rails.Trains);

            EntityId Put(int i, float x)
            {
                var id = new EntityId(i, 1);
                city.Buildings.RestoreBuilding(new BuildingEntity { Id = id, Model = BuildingModel.RailStation,
                    Width = 12, Depth = 10, Position = new Vec3(x, 0, 850),
                    Footprint = Obb2D.FromAngle(new Vec2(x, 850), 6, 5, 0) });
                return id;
            }
        }

        [Fact]
        public void PlacingTwoTrackStationSplitsBothTracksAndUndoReturnsBothOriginalIds()
        {
            var terrain = new ContinuousHeightmap(257, 4);
            var roads = new RoadNetworkV2(1024);
            var a = new Vec3(40, 0, 90);
            var b = new Vec3(930, 0, 90);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 100000);
            var rails = new RailNetworkV2(1024);
            var city = new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic, rails,
                Array.Empty<SavedBusStop>(), Array.Empty<SavedTransitRoute>(), default);
            var site = new Vec2(340, 105);
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, site, 0, 1, out var probe));
            Assert.True(buildings.TryGet(probe.BuildingId, out var platform));
            Assert.True(probe.Undo());
            var original = new EntityId[2];
            for (int i = 0; i < 2; i++)
            {
                var start = new Vec3(80, platform.Position.Y, platform.Position.Z + 2 * i);
                var end = new Vec3(880, start.Y, start.Z);
                original[i] = rails.AddEdge(rails.AddNode(start), rails.AddNode(end), CubicBezier3D.Line(start, end));
            }
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, site, 0, 1, out var station));
            Assert.Equal(4, rails.Edges.Count);
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(650, 105), 0, 1, out var destination));
            Assert.Equal(6, rails.Edges.Count);
            Assert.True(city.TryBuyPassengerTrain(station.BuildingId, destination.BuildingId));
            Assert.True(city.TryBuyPassengerTrain(station.BuildingId, destination.BuildingId, RailEngine.Light, 2, true));
            Assert.True(destination.Undo());
            Assert.Empty(rails.Trains);
            Assert.Equal(0, city.Economy.Budget.RailOperations);
            Assert.True(station.Undo());
            Assert.Equal(original, rails.Edges);
            foreach (var id in original)
            {
                Assert.True(rails.TryGetEdge(id, out var edge));
                Assert.Equal(800f, edge.Curve.Length, 2);
            }
        }

        [Fact]
        public void RemovingTrackCancelsBothFreightAndPassengerAndSplitUndoRestoresOriginalEdge()
        {
            var rail = new RailNetworkV2();
            var a = new Vec3(0, 0, 0);
            var b = new Vec3(800, 0, 0);
            var from = rail.AddNode(a);
            var to = rail.AddNode(b);
            var id = rail.AddEdge(from, to, CubicBezier3D.Line(a, b));
            Assert.True(rail.TryGetEdge(id, out var edge));
            var middle = rail.SplitPlatform(edge, .4f);
            rail.UndoPlatformSplit(middle);
            Assert.Equal(id, Assert.Single(rail.Edges));
            Assert.True(rail.TryGetEdge(id, out var restored));
            Assert.Equal(to, restored.End);
            Assert.True(rail.DispatchTrain(from, to, 2, 12, true).IsValid);
            Assert.True(rail.SetPassenger(from, to, RailEngine.Light, 2, false, 10000, out _));
            Assert.True(rail.RemoveEdge(id));
            Assert.Empty(rail.Trains);
            Assert.Equal(0, rail.PassengerOperatingCost);
        }

        [Fact]
        public void ComplexRoundTripPreservesStableIds()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000, districts: new DistrictManagerV2(terrain.WorldSize));
            var city = new RestoredCityV2(new CityEconomyV2(buildings), MapSpec.Classic, new RailNetworkV2(terrain.WorldSize),
                Array.Empty<SavedBusStop>(), Array.Empty<SavedTransitRoute>(), default);
            var p = new Vec3(110, 6, 100);
            var q = new Vec3(230, 6, 125);
            var old = city.Roads.AddNode(new Vec3(98, 6, 98));
            city.Roads.RemoveNode(old);
            var a = city.Roads.AddNode(p, true, true);
            var b = city.Roads.AddNode(q);
            city.Roads.AddEdge(a, b, new CubicBezier3D(p, p + new Vec3(30,0,0), q - new Vec3(44,0,0), q),
                RoadKind.Street, RoadElevationMode.Bridge, 2, RoadEditFlags.NoLeftTurnStart);
            var s = city.Rails.AddNode(p);
            var t = city.Rails.AddNode(q);
            city.Rails.AddEdge(s, t, CubicBezier3D.Line(p,q));
            city.Districts.CreateDistrict("Khu phố", 3, new[] { new Vec2(40,40),new Vec2(65,40),new Vec2(49,49),
                new Vec2(65,65),new Vec2(40,65) }, 2);
            var groundStart = new Vec3(105, 0, 225);
            var groundEnd = new Vec3(240, 0, 245);
            var ground = city.Roads.AddEdge(city.Roads.AddNode(groundStart), city.Roads.AddNode(groundEnd),
                CubicBezier3D.Line(groundStart, groundEnd), RoadKind.Street);
            city.Zones.SyncWithRoadNetwork();
            Assert.True(city.Zones.FillEdgeSide(ground, 1, ZoneCategory.Residential, ZoneDensity.Medium) > 0);
            Assert.True(city.Buildings.TryPlaceOnParcel(ground, 1, 5, 2, 2, BuildingModel.Apartment, out var lot));
            Assert.True(city.Buildings.TryPlaceManual(BuildingModel.SmallPark, new Vec2(170, 300), .31f, 1, out var park));
            city.Terrain.SetHeight(125, 4.125f);
            var decoded = RoundTrip(CitySnapshotV2.Capture(city));
            Assert.Contains(decoded.RoadNodes, n => n.Id.Value == a && n.HasTrafficLight && n.IsMapGate);
            Assert.Contains(decoded.HeightDeltas, h => h.Index == 125);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var restored));
            Span<Vec2> corners = stackalloc Vec2[4];
            int verified = 0;
            foreach (var saved in decoded.Buildings)
            {
                if (!saved.OwnerParcel.Value.IsValid) continue;
                Assert.True(restored.Buildings.TryGet(saved.Id.Value, out var building));
                Assert.True(restored.Zones.TryGetParcel(building.OwnerParcel, out var parcel));
                // Allow one millimetre at boundaries shared by the two rotated boxes.
                var box = parcel.Footprint;
                var boundary = new Obb2D(box.Center, box.HalfWidth + .001f, box.HalfDepth + .001f, box.Cos, box.Sin);
                building.Footprint.GetCorners(corners);
                foreach (var corner in corners) Assert.True(boundary.ContainsPoint(corner));
                verified++;
            }
            Assert.Equal(decoded.Parcels.Length, verified);
            Assert.True(verified > 0);
            Assert.Single(decoded.Parcels);
            Assert.Contains(decoded.ZoneSlots, slot => slot.OccupyingBuilding.Value == lot.BuildingId);
            Assert.NotEmpty(decoded.ZoneSlots);
            Assert.All(decoded.ZoneSlots, slot => Assert.Equal(ZoneCategory.Residential, slot.Category));
            Assert.Contains(decoded.Buildings, building => building.Id.Value == park.BuildingId && building.YawRadians == .31f);
        }

        private static void CompareSavedFields(object expected, object actual, Type type)
        {
            if (type == typeof(float))
                Assert.InRange(Math.Abs((double)(float)expected - (float)actual), 0, .00101);
            else if (type.IsPrimitive || type.IsEnum || type == typeof(string))
                Assert.Equal(expected, actual);
            else if (type.IsArray)
            {
                var a = (Array)expected;
                var b = (Array)actual;
                Assert.Equal(a.Length, b.Length);
                for (int i = 0; i < a.Length; i++)
                    CompareSavedFields(a.GetValue(i), b.GetValue(i), type.GetElementType());
            }
            else
                foreach (var field in type.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
                    CompareSavedFields(field.GetValue(expected), field.GetValue(actual), field.FieldType);
        }

        [Fact]
        public void DemoAssetHasStablePopulationAndMatchesGenerator()
        {
            string path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../Assets/Resources/XCityDemoCityV2.json"));
            var generated = CitySnapshotV2.Capture(XCityPreviewCityV2.BuildDemoCity());
            if (Environment.GetEnvironmentVariable("XCITY_REGENERATE_DEMO_V2") == "1")
                File.WriteAllText(path, Encode(generated));
            var asset = (CitySnapshotV2)Decode(File.ReadAllText(path), typeof(CitySnapshotV2));
            Assert.Equal(2, asset.FormatVersion);
            Assert.True(asset.Statistics.Population >= 10000);
            CompareSavedFields(generated, asset, typeof(CitySnapshotV2));
            Assert.Single(asset.TransitRoutes);
            RoundTrip(asset);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(asset, out var city));
            Assert.Equal(0, city.Economy.Utilities.UnpoweredZones);
            Assert.Equal(Enum.GetValues<BuildingModel>().Length, new System.Collections.Generic.HashSet<BuildingModel>(
                Array.ConvertAll(asset.Buildings, b => b.Model)).Count);
            int cash = city.Economy.Money;
            for (int i = 0; i < 48; i++) city.Economy.Tick();
            Assert.True(city.Economy.Money > cash);
            Assert.True(city.Economy.Population >= 10000);
            Assert.Equal(0, city.Economy.Utilities.UnpoweredZones);
        }

        [Fact]
        public void DemoEconomyContinuesAfterCheckpointLikeUninterruptedRun()
        {
            string path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
                "../../../../../Assets/Resources/XCityDemoCityV2.json"));
            var demo = (CitySnapshotV2)Decode(File.ReadAllText(path), typeof(CitySnapshotV2));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(demo, out var uninterrupted));
            for (int tick = 0; tick < 200; tick++) uninterrupted.Economy.Tick();

            var checkpoint = CitySnapshotV2.Capture(uninterrupted);
            var decoded = (CitySnapshotV2)Decode(Encode(checkpoint), typeof(CitySnapshotV2));
            UnityJsonSaveTests.LikeJsonUtility(decoded);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var restored));
            for (int tick = 0; tick < 50; tick++)
            {
                uninterrupted.Economy.Tick();
                restored.Economy.Tick();
            }

            Assert.True(restored.Economy.Population > 0);
            Assert.Equal(uninterrupted.Economy.TickCount, restored.Economy.TickCount);
            Assert.Equal(uninterrupted.Economy.Population, restored.Economy.Population);
            Assert.Equal(uninterrupted.Economy.Money, restored.Economy.Money);
            CompareSavedFields(CitySnapshotV2.Capture(uninterrupted), CitySnapshotV2.Capture(restored), typeof(CitySnapshotV2));
        }

        [Fact]
        public void RoadGhostUsesTheSameSplitAndJunctionAsCommit()
        {
            var roads = new RoadNetworkV2();
            var a = new Vec3(90, 0, 150);
            var b = new Vec3(230, 0, 150);
            var sourceEdge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(new Vec3(140, 0, 240), new Vec3(150, 0, 150)),
                EndSplitEdge = sourceEdge,
                Kind = RoadKind.Street
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, null, request, out var plan));
            var preview = RoadBuilderV2.MakePreview(plan);
            Assert.NotNull(preview);
            Assert.Equal(1, roads.EdgeCount);
            Assert.Equal(3, preview.EdgeCount);
            Assert.True(RoadBuilderV2.CommitRoad(roads, null, plan, out _));
            Assert.Equal(roads.EdgeCount, preview.EdgeCount);
            var hits = new System.Collections.Generic.List<EntityId>();
            preview.QueryNodesInRadius(new Vec2(150, 150), .05f, hits);
            var ghost = JunctionSolver.Solve(preview, Assert.Single(hits));
            roads.QueryNodesInRadius(new Vec2(150, 150), .05f, hits);
            var built = JunctionSolver.Solve(roads, Assert.Single(hits));
            Assert.Equal(JunctionKind.Intersection, ghost.Kind);
            Assert.Equal(Encode(Array.ConvertAll(built.OuterPolygon, p => new SavedPoint(p))),
                Encode(Array.ConvertAll(ghost.OuterPolygon, p => new SavedPoint(p))));
        }

        [Fact]
        public void LegacyHeaderAndDamagedSlotAreSafeToInspectAndDelete()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string path = Path.Combine(directory, "slot-1.json");
                var slot = new CitySnapshotStoreV2(path, Encode, Decode);
                File.WriteAllText(path, "{\"summary\":{},\"city\":{}}");
                Assert.Equal(SnapshotLoadResult.Incompatible, slot.Load(out _));
                foreach (string suffix in new[] { "", ".tmp", ".bak" }) File.WriteAllText(path + suffix, "{");
                Assert.Equal(SnapshotLoadResult.Invalid, slot.Load(out _));
                Assert.Null(slot.ReadSummary());
                slot.Delete();
                Assert.Empty(Directory.GetFiles(directory));
            }
            finally { Directory.Delete(directory, true); }
        }

        [Fact]
        public void CorruptPrimaryRecoversValidatedBackup()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "city.json");
            try
            {
                var store = new CitySnapshotStoreV2(path, Encode, Decode);
                var city = RestoredCityV2.Create(MapSpec.Classic);
                store.Write(city, "");
                city.Economy.Tick();
                store.Write(city, "Second save");
                File.WriteAllText(path, "{ invalid");
                Assert.Equal(SnapshotLoadResult.RecoveredBackup, store.Load(out var backup));
                Assert.Equal(0, backup.Economy.TickCount);
                store.Write(city, "After recovery");
                Assert.Equal(SnapshotLoadResult.Success, store.Load(out var restored));
                Assert.Equal(1, restored.Economy.TickCount);
                Assert.Equal(50000, backup.Economy.Money);
                File.WriteAllText(path, "{\"summary\":{\"FormatVersion\":1}}");
                Assert.Equal(SnapshotLoadResult.Incompatible, store.Load(out _));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
    }
}
