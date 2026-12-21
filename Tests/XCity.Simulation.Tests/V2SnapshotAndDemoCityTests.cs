using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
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
        public void OfficeAndMigrationStatisticsSurviveSaveRestore()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, 80000);
            var snapshot = CitySnapshotV2.Capture(city);
            snapshot.Statistics.UniversityResidents = 123;
            snapshot.Statistics.OfficeDemand = 47;
            snapshot.Statistics.OfficeJobs = 85;
            snapshot.Statistics.TodayArrivals = 18;
            snapshot.Statistics.YesterdayArrivals = 29;
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Equal(123, restored.Economy.UniversityResidents);
            Assert.Equal(47, restored.Economy.OfficeDemand);
            Assert.Equal(85, restored.Economy.OfficeJobs);
            Assert.Equal(18, restored.Economy.TodayArrivals);
            Assert.Equal(29, restored.Economy.YesterdayArrivals);
            RoundTrip(CitySnapshotV2.Capture(restored));
        }

        [Fact]
        public void TransitBookingsSurviveCheckpointAndPostOnce()
        {
            var districts = new DistrictManagerV2(128);
            var economy = new CityEconomyV2(new BuildingManagerV2(
                new RoadNetworkV2(128), new ContinuousHeightmap(33, 4), 50000, districts: districts), districts);
            var district = districts.CreateDistrict("Transit", 0, new[]
            {
                new Vec2(10, 10), new Vec2(50, 10), new Vec2(50, 50), new Vec2(10, 50)
            });
            Assert.True(district.IsValid);
            economy.CreditRailFareRevenue(120);
            economy.RecordFreeTransitSubsidy(district, 50);
            economy.RecordFreeTransitSubsidy(default, 15);

            var snapshot = RoundTrip(CitySnapshotV2.Capture(economy, MapSpec.Classic));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            for (int i = 0; i < 2; i++)
            {
                economy.Tick();
                restored.Economy.Tick();
                Assert.Equal(i == 0 ? 120 : 0, restored.Economy.Budget.RailFares);
                Assert.Equal(i == 0 ? 65 : 0, restored.Economy.Budget.Policies);
                Assert.Equal(i == 0 ? -50 : 0, restored.Economy.DistrictOperatingNet(district));
                Assert.Equal(economy.Money, restored.Economy.Money);
            }
        }

        [Fact]
        public void PausedNightCheckpointUsesNightFundingBeforeNextTick()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(20, 0, 160);
            var b = new Vec3(260, 0, 160);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 500000, sandbox: true);
            Assert.True(buildings.TryPlaceManual(BuildingModel.DieselPlant, new Vec2(60, 174), 0, 1, out _));
            var economy = new CityEconomyV2(buildings);
            while (economy.Hour != 23) economy.Tick();
            economy.SetFunding(BudgetService.Power, 150, night: false);
            economy.SetFunding(BudgetService.Power, 50, night: true);
            economy.SetTimeOfDay(23);
            economy.Utilities.RefreshUtilities(23);
            Assert.True(economy.Utilities.PowerCapacityKw > 0);

            var snapshot = CitySnapshotV2.Capture(economy, MapSpec.Classic, clock: new SavedGameClock { Speed = 0 });
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Equal(0, restored.Clock.Speed);
            Assert.True(restored.Economy.IsNightBudgetActive);
            Assert.Equal(economy.Utilities.PowerCapacityKw, restored.Economy.Utilities.PowerCapacityKw);
        }

        [Fact]
        public void MiddayCheckpointRetainsTrafficSamplesForDailyHistory()
        {
            var economy = new CityEconomyV2(new BuildingManagerV2(
                new RoadNetworkV2(128), new ContinuousHeightmap(33, 4), 50000, sandbox: true));
            economy.Events.TriggerEvent(CityEventKind.Storm, CityEventSystemV2.DefaultStormDuration);
            while (economy.Events.ActiveEvent != CityEventKind.None) economy.Tick();

            var snapshot = RoundTrip(CitySnapshotV2.Capture(economy, MapSpec.Classic));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            while (economy.DailyHistory.Count == 0)
            {
                economy.Tick();
                restored.Economy.Tick();
            }
            Assert.InRange(economy.DailyHistory[0].TrafficFlowPercent, 1, 99);
            Assert.Equal(economy.DailyHistory[0].TrafficFlowPercent, restored.Economy.DailyHistory[0].TrafficFlowPercent);
        }

        [Fact]
        public void CheckpointKeepsBothMigrationDaysAndDepartureCauses()
        {
            var districts = new DistrictManagerV2(128);
            var economy = new CityEconomyV2(new BuildingManagerV2(
                new RoadNetworkV2(128), new ContinuousHeightmap(33, 4), 50000, districts: districts), districts);
            var district = districts.CreateDistrict("Homes", 0, new[]
            {
                new Vec2(10, 10), new Vec2(50, 10), new Vec2(50, 50), new Vec2(10, 50)
            });
            Assert.True(district.IsValid);
            var snapshot = CitySnapshotV2.Capture(economy, MapSpec.Classic);
            var restored = (CitySnapshotV2)Decode(Encode(snapshot), typeof(CitySnapshotV2));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(restored, out var legacy));
            Assert.False(legacy.Economy.HasPreviousMigrationDay);

            snapshot.TodayMigration = new[] { new SavedDistrictMigration { District = new SavedId(district), Arrived = 12, LowDemand = 3 } };
            snapshot.YesterdayMigration = new[] { new SavedDistrictMigration { District = new SavedId(district), Arrived = 7, Power = 2 } };
            snapshot.HasPreviousMigrationDay = true;
            snapshot = RoundTrip(snapshot);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var city));
            Assert.True(city.Economy.HasPreviousMigrationDay);
            Assert.Equal(12, city.Economy.DistrictMigration(district, yesterday: false).arrived);
            Assert.Equal(3, city.Economy.DistrictMigration(district, yesterday: false).ByCause(HousingIssue.Demand));
            Assert.Equal(7, city.Economy.DistrictMigration(district, yesterday: true).arrived);
            Assert.Equal(2, city.Economy.DistrictMigration(district, yesterday: true).ByCause(HousingIssue.Power));
        }

        [Theory]
        [InlineData(0, 120_000)]
        [InlineData(1, 80_000)]
        [InlineData(2, 40_000)]
        public void NewCityBudgetPersistsInExistingSaveFields(int tier, int expected)
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, CityBuildRules.StartingBudget((StartingBudgetTier)tier));
            Assert.Equal(expected, city.Economy.Money);
            Assert.Equal(expected, city.Economy.StartingCash);
            var restored = RoundTrip(CitySnapshotV2.Capture(city));
            Assert.Equal(expected, restored.Money);
            Assert.Equal(expected, restored.StartingCash);
        }

        [Theory]
        [InlineData(false, 8, 20)]
        [InlineData(true, 4, 4)]
        public void LegacyParcelsConvertOnceAndOnlyExpandWhenThereIsRoom(bool adjacentHome, float width, float depth)
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var start = new Vec3(32, 0, 96);
            var end = new Vec3(224, 0, 96);
            var edge = roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, 10000, zones);
            zones.FillEdgeSide(edge, 1, ZoneCategory.Residential, ZoneDensity.Low);
            Assert.True(buildings.TryPlaceOnParcel(edge, 1, 2, 1, 1, BuildingModel.Default, out var home));
            if (adjacentHome)
                Assert.True(buildings.TryPlaceOnParcel(edge, 1, 3, 1, 1, BuildingModel.Default, out _));

            var legacy = CitySnapshotV2.Capture(new CityEconomyV2(buildings), MapSpec.Classic);
            legacy.BuildingScaleVersion = 0;
            legacy.ZoneSlots = Array.FindAll(legacy.ZoneSlots, slot => slot.Row < 4);
            for (int i = 0; i < legacy.Buildings.Length; i++) legacy.Buildings[i].Height = 2;
            var json = Encode(legacy).Replace("\"BuildingScaleVersion\":0,", "");
            var decoded = (CitySnapshotV2)Decode(json, typeof(CitySnapshotV2));
            UnityJsonSaveTests.LikeJsonUtility(decoded);

            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var city));
            Assert.True(city.Buildings.TryGet(home.BuildingId, out var migrated));
            Assert.Equal(width, migrated.Width);
            Assert.Equal(depth, migrated.Depth);
            Assert.Equal(6.4f, migrated.Height);
            Assert.True(city.Zones.TryGetParcel(migrated.OwnerParcel, out var parcel));
            Assert.Equal(migrated.Footprint, parcel.Footprint);
            Assert.Equal((int)(width * depth / 16), parcel.SlotIds.Length);
            Assert.Equal(1, UtilitiesV2.Facts(migrated).LotWidth);
            Assert.Equal(1, UtilitiesV2.Facts(migrated).LotDepth);
            var current = CitySnapshotV2.Capture(city);
            Assert.Equal(1, current.BuildingScaleVersion);
            RoundTrip(current);
        }

        [Theory]
        [InlineData(BuildingModel.LargePark, 0)]
        [InlineData(BuildingModel.LargePark, 1)]
        [InlineData(BuildingModel.BotanicalGarden, 0)]
        [InlineData(BuildingModel.BotanicalGarden, 1)]
        public void LegacyFixedParksRetainTheirFourMetreLots(BuildingModel model, int scaleVersion)
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 10000);
            var id = new EntityId(1, 1);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = id, Type = CellType.CivicService, Model = model, Level = 1,
                Position = new Vec3(128, 0, 128), YawRadians = .5f, Width = 4, Depth = 4, Height = 1.5f,
                RuleLotWidth = 1, RuleLotDepth = 1,
                Footprint = Obb2D.FromAngle(new Vec2(128, 128), 2, 2, -.5f)
            });
            var snapshot = CitySnapshotV2.Capture(new CityEconomyV2(buildings), MapSpec.Classic);
            snapshot.BuildingScaleVersion = scaleVersion;
            snapshot = (CitySnapshotV2)Decode(Encode(snapshot), typeof(CitySnapshotV2));
            var saved = Assert.Single(snapshot.Buildings).Value;

            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var city));
            Assert.True(city.Buildings.TryGet(id, out var restored));
            Assert.Equal(model, restored.Model);
            Assert.Equal(4, restored.Width);
            Assert.Equal(4, restored.Depth);
            Assert.Equal(saved.Footprint, restored.Footprint);
            Assert.Equal(saved.Position, restored.Position);
            Assert.Equal(1, restored.RuleLotWidth);
            Assert.Equal(1, restored.RuleLotDepth);
            RoundTrip(CitySnapshotV2.Capture(city));
            Assert.Empty(snapshot.RoadEdges);
            Assert.False(restored.Access.IsValid);
            Assert.False(city.Buildings.TryQuoteManualPlacement(BuildingModel.BusStop, new Vec2(135, 128), 0, 1, out _));
            float z = 128 + RoadProfile.Get(RoadKind.Street).HalfWidth + 3;
            var start = new Vec3(90, 0, z);
            var end = new Vec3(175, 0, z);
            city.Roads.AddEdge(city.Roads.AddNode(start), city.Roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            Assert.True(city.Buildings.TryQuoteManualPlacement(BuildingModel.BusStop, new Vec2(135, 128), 0, 1, out var next));
            Assert.Equal(128, next.Position.Z, 3);
            city.Economy.Utilities.RefreshUtilities(12);
            RoundTrip(CitySnapshotV2.Capture(city));
        }

        [Theory]
        [InlineData(BuildingModel.CityTheatre, 0, 2.8f)]
        [InlineData(BuildingModel.CityTheatre, 1, 2.8f)]
        [InlineData(BuildingModel.HistoryMuseum, 0, 3.1f)]
        [InlineData(BuildingModel.HistoryMuseum, 1, 3.1f)]
        public void LegacyCulturalVenuesKeepTheirFourMetreLotsAndRoadAccess(BuildingModel model, int scaleVersion, float height)
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(64, 0, 140);
            var b = new Vec3(192, 0, 140);
            var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 10000);
            var access = buildings.FindNearbyRoadAccess(new Vec2(128, 135), 8);
            Assert.Equal(edge, access.EdgeId);
            var center = new Vec2(access.RoadPoint.X, access.RoadPoint.Z - 3f);
            var id = new EntityId(1, 1);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = id, Type = CellType.CivicService, Model = model, Level = 1,
                Position = new Vec3(center.X, 0, center.Z), Width = 4, Depth = 4, Height = height,
                RuleLotWidth = 1, RuleLotDepth = 1, Footprint = Obb2D.FromAngle(center, 2, 2, 0), Access = access
            });
            var snapshot = CitySnapshotV2.Capture(new CityEconomyV2(buildings), MapSpec.Classic);
            snapshot.BuildingScaleVersion = scaleVersion;
            snapshot = (CitySnapshotV2)Decode(Encode(snapshot), typeof(CitySnapshotV2));
            var saved = Assert.Single(snapshot.Buildings).Value;

            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var city));
            Assert.True(city.Buildings.TryGet(id, out var restored));
            Assert.Equal(model, restored.Model);
            Assert.Equal(4, restored.Width);
            Assert.Equal(4, restored.Depth);
            Assert.Equal(height, restored.Height);
            Assert.Equal(1, restored.RuleLotWidth);
            Assert.Equal(1, restored.RuleLotDepth);
            Assert.Equal(saved.Position, restored.Position);
            Assert.Equal(saved.Footprint, restored.Footprint);
            Assert.Equal(saved.Access, restored.Access);
            Assert.True(city.Buildings.TryQuoteManualPlacement(BuildingModel.BusStop, center + new Vec2(7, 0), 0, 1, out _));
            RoundTrip(CitySnapshotV2.Capture(city));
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
        public void EmergencyUnitsRideAlongInTheSaveAndOlderSavesHaveNone()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, 0, sandbox: true);
            var unit = new SavedEmergencyUnit { Service = 2, Phase = 1, Timer = 3.5f, Patrolling = true };
            city.CaptureEmergencyUnits = () => new[] { unit };
            var saved = RoundTrip(CitySnapshotV2.Capture(city));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var restored));
            Assert.Equal(unit, Assert.Single(restored.EmergencyUnits));

            var older = (CitySnapshotV2)Decode(Encode(CitySnapshotV2.Capture(RestoredCityV2.Create(MapSpec.Classic, 0)))
                .Replace(",\"EmergencyUnits\":[]", ""), typeof(CitySnapshotV2));
            UnityJsonSaveTests.LikeJsonUtility(older);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(older, out var ordinary));
            Assert.Empty(ordinary.EmergencyUnits);
        }

        [Fact]
        public void SavedCameraRoundTripsWithQuantizedValuesAndLegacySavesDefaultToInvalid()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, 0, sandbox: true);
            city.Camera = SavedCamera.Create(new Vec3(612.3456f, 14.9876f, 488.1234f), 127.6543f, 38.4321f, 94.8764f);

            var saved = RoundTrip(CitySnapshotV2.Capture(city));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var restored));
            Assert.True(restored.Camera.Valid);
            Assert.True(restored.Camera.IsFinite);
            Assert.Equal(612.346f, restored.Camera.Target.X);
            Assert.Equal(14.988f, restored.Camera.Target.Y);
            Assert.Equal(488.123f, restored.Camera.Target.Z);
            Assert.Equal(127.654f, restored.Camera.Yaw);
            Assert.Equal(38.432f, restored.Camera.Pitch);
            Assert.Equal(94.876f, restored.Camera.Distance);

            var legacyNode = System.Text.Json.Nodes.JsonNode.Parse(Encode(CitySnapshotV2.Capture(RestoredCityV2.Create(MapSpec.Classic, 0)))).AsObject();
            Assert.True(legacyNode.Remove(nameof(CitySnapshotV2.Camera)));
            var older = (CitySnapshotV2)Decode(legacyNode.ToJsonString(), typeof(CitySnapshotV2));
            UnityJsonSaveTests.LikeJsonUtility(older);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(older, out var ordinary));
            Assert.False(ordinary.Camera.Valid);

            city.Camera = new SavedCamera { Valid = true, Target = new SavedPoint { X = float.NaN, Y = 0f, Z = 500f }, Yaw = 45f, Pitch = 48f, Distance = 42f };
            var sanitized = CitySnapshotV2.Capture(city);
            Assert.False(sanitized.Camera.Valid);
        }

        [Fact]
        public void SandboxBuildsForFreeAndSurvivesReload()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, 0, sandbox: true);
            var p = city.Terrain.StartPosition;
            Assert.True(city.Buildings.TryPlaceManual(BuildingModel.WindPlant, p, 0, 1, out var turbine));
            Assert.True(city.Economy.TrySpend(int.MaxValue));
            Assert.Equal(0, city.Economy.Money);
            Assert.True(turbine.Undo());
            Assert.True(turbine.Redo());
            Assert.Equal(0, city.Economy.Money);
            var saved = RoundTrip(CitySnapshotV2.Capture(city));
            Assert.True(saved.Sandbox);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var restored));
            Assert.True(restored.Economy.Sandbox);
            Assert.Equal(int.MaxValue, restored.Economy.UnlockPopulation);
            Assert.True(restored.Economy.TrySpend(1000));

            var older = (CitySnapshotV2)Decode(Encode(CitySnapshotV2.Capture(RestoredCityV2.Create(MapSpec.Classic, 0)))
                .Replace("\"Sandbox\":false,", ""), typeof(CitySnapshotV2));
            UnityJsonSaveTests.LikeJsonUtility(older);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(older, out var ordinary));
            Assert.False(ordinary.Economy.Sandbox);
            Assert.False(ordinary.Economy.TrySpend(1));
        }

        [Fact]
        public void UnlockPopulationRetainsThePeakAfterResidentsLeaveAndReload()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic);
            var older = CitySnapshotV2.Capture(city);
            older.FormatVersion = 4;
            older.ResidentPopulation = null;
            older.Statistics.Population = 800;
            UnityJsonSaveTests.LikeJsonUtility(older);
            city.Economy.RestoreState(older);
            Assert.Equal(800, city.Economy.UnlockPopulation);
            city.Economy.Tick();
            Assert.Equal(0, city.Economy.Population);
            Assert.Equal(800, city.Economy.UnlockPopulation);
            var saved = RoundTrip(CitySnapshotV2.Capture(city));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var restored));
            Assert.Equal(800, restored.Economy.UnlockPopulation);
        }

        [Fact]
        public void BankruptcyCountsContinuousDebtAndLoanResetsTheWarning()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, 0);
            var a = new Vec3(500, 0, 500);
            var b = new Vec3(600, 0, 500);
            city.Roads.AddEdge(city.Roads.AddNode(a), city.Roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            for (int i = 0; i < CityBuildRules.BankruptcyTicks - 1; i++) city.Economy.Tick();
            Assert.True(city.Economy.Money < 0);
            Assert.Equal(CityBuildRules.BankruptcyTicks - 1, city.Economy.TicksInDebt);
            Assert.False(city.Economy.IsBankrupt);
            var saved = RoundTrip(CitySnapshotV2.Capture(city));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var rescued));
            Assert.True(rescued.Economy.TryTakeLoan());
            Assert.True(rescued.Economy.Money > 0);
            Assert.Equal(0, rescued.Economy.TicksInDebt);
            rescued.Economy.Tick();
            Assert.False(rescued.Economy.IsBankrupt);
            city.Economy.Tick();
            Assert.True(city.Economy.IsBankrupt);
            long finalTick = city.Economy.TickCount;
            city.Economy.Tick();
            Assert.Equal(finalTick, city.Economy.TickCount);
            Assert.False(city.Economy.TryTakeLoan());

            var sandbox = RestoredCityV2.Create(MapSpec.Classic, 0, sandbox: true);
            for (int i = 0; i < CityBuildRules.BankruptcyTicks + 1; i++) sandbox.Economy.Tick();
            Assert.Equal(0, sandbox.Economy.TicksInDebt);
            Assert.False(sandbox.Economy.IsBankrupt);
        }

        [Fact]
        public void TrafficLightNeedsAJunctionAndReplaysTheExactCharge()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, 1000);
            var p = new Vec3(500, 0, 500);
            var center = city.Roads.AddNode(p);
            var endpoints = new[] { new Vec3(400, 0, 500), new Vec3(600, 0, 500), new Vec3(500, 0, 600) };
            Assert.False(city.Economy.TryToggleTrafficLight(center, out _, out _));
            foreach (var end in endpoints)
                city.Roads.AddEdge(center, city.Roads.AddNode(end), CubicBezier3D.Line(p, end), RoadKind.Street);
            Assert.True(city.Economy.QuoteTrafficLight(center, out int quote));
            Assert.Equal(120, quote);
            Assert.True(city.Economy.TryToggleTrafficLight(center, out var undo, out var redo));
            Assert.Equal(880, city.Economy.Money);
            Assert.True(city.Roads.TryGetNode(center, out var node) && node.HasTrafficLight);
            Assert.True(undo());
            Assert.Equal(1000, city.Economy.Money);
            Assert.True(city.Roads.TryGetNode(center, out node) && !node.HasTrafficLight);
            Assert.True(redo());
            Assert.Equal(880, city.Economy.Money);
            Assert.True(city.Economy.TryToggleTrafficLight(center, out _, out _));
            Assert.Equal(880, city.Economy.Money);
            Assert.True(city.Roads.TryGetNode(center, out node) && !node.HasTrafficLight);
        }

        [Fact]
        public void DemolitionReplaysResidentsParcelAndCustomPolygon()
        {
            var terrain = new ContinuousHeightmap(257, 8);
            var roads = new RoadNetworkV2();
            var zones = new ZoneStripSystem(roads, terrain);
            var buildings = new BuildingManagerV2(roads, terrain, 50000, zones);
            var a = new Vec3(100, 0, 100);
            var b = new Vec3(220, 0, 100);
            var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            zones.FillEdgeSide(edge, 1, ZoneCategory.Residential, ZoneDensity.Low);
            Assert.True(buildings.TryPlaceOnParcel(edge, 1, 4, 1, 1, BuildingModel.Default, out var home));
            ref var resident = ref buildings.GetSimulationRef(home.BuildingId);
            resident.Level = 3;
            resident.ResidentCount = 12;
            var parcel = resident.OwnerParcel;
            Assert.True(buildings.TryRemoveBuilding(home.BuildingId, out var restoreHome, out var removeHome));
            Assert.False(buildings.TryGet(home.BuildingId, out _));
            Assert.True(restoreHome());
            Assert.True(buildings.TryGet(home.BuildingId, out var restored));
            Assert.Equal(parcel, restored.OwnerParcel);
            Assert.Equal(3, restored.Level);
            Assert.Equal(12, restored.ResidentCount);
            Assert.True(removeHome());
            Assert.False(buildings.TryGet(home.BuildingId, out _));

            var ring = new[] { new Vec2(300, 300), new Vec2(328, 300), new Vec2(320, 324), new Vec2(300, 320) };
            float z = 299 - RoadProfile.Get(RoadKind.Street).HalfWidth;
            var plazaStart = new Vec3(280, 0, z);
            var plazaEnd = new Vec3(360, 0, z);
            buildings.Roads.AddEdge(buildings.Roads.AddNode(plazaStart), buildings.Roads.AddNode(plazaEnd),
                CubicBezier3D.Line(plazaStart, plazaEnd), RoadKind.Street);
            Assert.True(buildings.TryPlaceCustomPlaza(ring, out var plaza));
            Assert.True(buildings.TryRemoveBuilding(plaza.BuildingId, out var restorePlaza, out var removePlaza));
            Assert.True(restorePlaza());
            Assert.True(buildings.TryGet(plaza.BuildingId, out var square));
            Assert.Equal(ring, square.CustomPolygon);
            Assert.True(removePlaza());
            Assert.False(buildings.TryGet(plaza.BuildingId, out _));
        }

        [Fact]
        public void RemovingABusStopReplaysTheStopAndDependentRouteIds()
        {
            var transit = new TransitSystemV2(null, null);
            var edge = new EntityId(10, 1);
            var a = transit.FindOrAddStop(edge, 10, 1, out _);
            var b = transit.FindOrAddStop(edge, 32, 1, out _);
            Assert.True(transit.TryCreateRoute(TransitModeV2.Bus, new[] { a, b }, "Bus", out var route));
            Assert.True(transit.TryRemoveStop(a, out var restore, out var remove));
            Assert.False(transit.HasStop(a));
            Assert.Empty(transit.Routes);
            Assert.True(restore());
            Assert.True(transit.TryGetStop(a, out var stop));
            Assert.Equal(10f, stop.Distance);
            Assert.Equal(route.Value, Assert.Single(transit.Routes).Id.Value);
            Assert.True(remove());
            Assert.False(transit.HasStop(a));
            Assert.Empty(transit.Routes);
            Assert.True(restore());
            Assert.True(transit.TryRemoveRoute(route, out var restoreRoute, out _));
            Assert.True(transit.HasStop(a));
            Assert.True(restoreRoute());
            Assert.Equal(route.Value, Assert.Single(transit.Routes).Id.Value);
        }

        [Fact]
        public void EmptyAndLegacy()
        {
            var blank = RestoredCityV2.Create(MapSpec.Classic);
            int expectedNodes = blank.Roads.NodeCount;
            int expectedEdges = blank.Roads.EdgeCount;
            int expectedGates = UnityJsonSaveTests.CountMapGates(blank.Roads);
            int expectedMoney = blank.Economy.Money;
            Assert.True(expectedNodes > 0);
            Assert.True(expectedEdges > 0);
            Assert.Equal(1, expectedGates);

            var empty = RoundTrip(CitySnapshotV2.Capture(blank));
            Assert.Empty(empty.Buildings);
            Assert.Equal(expectedNodes, empty.RoadNodes.Length);
            Assert.Equal(expectedEdges, empty.RoadEdges.Length);
            Assert.Equal(expectedGates, Array.FindAll(empty.RoadNodes, n => n.IsMapGate).Length);
            Assert.Equal(expectedMoney, empty.Money);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(empty, out var restored));
            Assert.Equal(expectedNodes, restored.Roads.NodeCount);
            Assert.Equal(expectedEdges, restored.Roads.EdgeCount);
            Assert.Equal(expectedGates, UnityJsonSaveTests.CountMapGates(restored.Roads));
            Assert.Equal(expectedMoney, restored.Economy.Money);

            var route = new SavedTransitRoute { Stops = null };
            var snapshot = CitySnapshotV2.Capture(blank.Economy, blank.Map, routes: new[] { route });
            Assert.Equal("", RoundTrip(snapshot).TransitRoutes[0].Name);
            Assert.Equal(SnapshotLoadResult.Incompatible, CitySnapshotV2.Restore(new CitySnapshotV2 { FormatVersion = 2 }, out _));
            Assert.Equal(SnapshotLoadResult.Incompatible, CitySnapshotV2.Restore(new CitySnapshotV2 { FormatVersion = 1 }, out _));
        }

        [Fact]
        public void InspectorUtilityChangesReachTheNextTickAndSurviveReload()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var manager = new BuildingManagerV2(new RoadNetworkV2(terrain.WorldSize), terrain, 5000,
                districts: new DistrictManagerV2(terrain.WorldSize));
            var city = new RestoredCityV2(new CityEconomyV2(manager, manager.Districts), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);
            var p = new Vec3(160, 0, 174);
            var q = new Vec3(215, 0, 174);
            city.Roads.AddEdge(city.Roads.AddNode(p), city.Roads.AddNode(q), CubicBezier3D.Line(p,q), RoadKind.Street);
            city.Buildings.RestoreBuilding(new BuildingEntity { Id = new EntityId(1, 1), Type = CellType.PowerPlant,
                Model = BuildingModel.WindPlant, Width = 8, Depth = 8, Position = new Vec3(200, 0, 187),
                YawRadians = MathF.PI, Footprint = Obb2D.FromAngle(new Vec2(200, 187), 4, 4, -MathF.PI) });
            var id = new EntityId(0, 1);
            city.Buildings.RestoreBuilding(new BuildingEntity { Id = id, Model = BuildingModel.LargeWaterPump,
                Width = 8, Depth = 8, Position = new Vec3(180, 0, 186),
                YawRadians = MathF.PI, Footprint = Obb2D.FromAngle(new Vec2(180, 186), 4, 4, -MathF.PI) });
            city.Economy.Tick();
            int money = city.Economy.Money;
            Assert.True(city.Buildings.InstallUtilityModule(id));
            Assert.False(city.Buildings.InstallUtilityModule(id));
            Assert.Equal(money - 1600, city.Economy.Money);
            Assert.True(city.Buildings.SetUtilityOutput(id, 130));
            Assert.False(city.Buildings.SetUtilityOutput(id, 130));
            city.Economy.Tick();
            Assert.Equal((2400 + UtilityCatalog.ModuleCapacity) * 130 / 100, city.Economy.Utilities.WaterCapacityM3h);
            var save = RoundTrip(CitySnapshotV2.Capture(city));
            Assert.True(save.Buildings[0].HasUtilityModule);
            Assert.Equal(130, save.Buildings[0].UtilityOutput);
        }

        [Fact]
        public void LegacyFormatV3SnapshotWithPurchasedShuttlesDropsShuttlesAndPreservesTracksAndStations()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, 20000);
            var a = new Vec3(100, 0, 100);
            var b = new Vec3(260, 0, 100);
            var startStation = Station(0, a);
            var endStation = Station(1, b);
            var from = city.Rails.AddNode(a);
            var to = city.Rails.AddNode(b);
            var track = city.Rails.AddEdge(from, to, CubicBezier3D.Line(a, b));

            string currentJson = Encode(CitySnapshotV2.Capture(city));
            string legacyPayload = @",""PurchasedShuttles"":[{""Start"":{""Index"":0,""Generation"":1},""End"":{""Index"":1,""Generation"":1},""Distance"":42.5,""Returning"":true,""Second"":false,""Engine"":2,""Wagons"":2,""Track"":[{""Index"":0,""Generation"":1}]}]";
            string downgraded = currentJson.Replace($"\"FormatVersion\":{CitySnapshotV2.CurrentFormat}", "\"FormatVersion\":3");
            string legacyJson = downgraded.Insert(downgraded.Length - 1, legacyPayload);

            var decoded = (CitySnapshotV2)Decode(legacyJson, typeof(CitySnapshotV2));
            UnityJsonSaveTests.LikeJsonUtility(decoded);
            Assert.Equal(3, decoded.FormatVersion);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var restored));
            Assert.Empty(restored.Rails.Trains);
            Assert.Equal(track, Assert.Single(restored.Rails.Edges));
            Assert.True(restored.Rails.TryGetNode(from, out _));
            Assert.True(restored.Rails.TryGetNode(to, out _));
            Assert.True(restored.Buildings.TryGet(startStation, out var restoredStart));
            Assert.True(restored.Buildings.TryGet(endStation, out var restoredEnd));
            Assert.Equal(BuildingModel.RailStation, restoredStart.Model);
            Assert.Equal(BuildingModel.RailStation, restoredEnd.Model);
            Assert.Equal(CitySnapshotV2.CurrentFormat, CitySnapshotV2.Capture(restored).FormatVersion);
            Assert.Equal(SnapshotLoadResult.Incompatible,
                CitySnapshotV2.Restore(new CitySnapshotV2 { FormatVersion = CitySnapshotV2.CurrentFormat + 1 }, out _));

            EntityId Station(int i, Vec3 p)
            {
                var id = new EntityId(i, 1);
                city.Buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = id,
                    Model = BuildingModel.RailStation,
                    Width = 12,
                    Depth = 10,
                    Position = p,
                    Footprint = Obb2D.FromAngle(new Vec2(p.X, p.Z), 6, 5, 0)
                });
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
        public void RemovingTrackCancelsFreightTrainAndSplitUndoRestoresOriginalEdge()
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
            Assert.True(rail.RemoveEdge(id));
            Assert.Empty(rail.Trains);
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
            Assert.True(city.Buildings.TryPlaceManual(BuildingModel.SmallPark, new Vec2(170, 250), .31f, 1, out var park));
            Assert.True(city.Buildings.TryGet(park.BuildingId, out var placedPark));
            Assert.Equal(ground, placedPark.Access.EdgeId);
            Assert.NotEqual(0, placedPark.YawRadians);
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
            Assert.Contains(decoded.Buildings, building => building.Id.Value == park.BuildingId && building.YawRadians == new SavedBuildingEntity(placedPark).YawRadians);
        }

        private static void CompareSavedFields(object expected, object actual, Type type)
        {
            if (type == typeof(float))
                Assert.InRange(Math.Abs((double)(float)expected - (float)actual), 0, .00101);
            else if (type.IsPrimitive || type.IsEnum || type == typeof(string))
                Assert.Equal(expected, actual);
            else if (type.IsArray)
            {
                if (expected == null || actual == null)
                {
                    Assert.Same(expected, actual);
                    return;
                }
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
        public void LegacyUtilityFeesDefaultToStandardAndExplicitZeroSurvivesJson()
        {
            var city = RestoredCityV2.Create(MapSpec.Classic, CityBuildRules.StartingMoney);
            var snapshot = CitySnapshotV2.Capture(city);
            Assert.False(snapshot.UtilityFeesConfigured);
            Assert.Equal(0, snapshot.PowerFeePercent);
            Assert.Equal(0, snapshot.WaterFeePercent);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Equal(100, restored.Economy.PowerFeePercent);
            Assert.Equal(100, restored.Economy.WaterFeePercent);

            city.Economy.SetPowerFeePercent(0);
            city.Economy.SetWaterFeePercent(154);
            city.Economy.RecordMunicipalParkingVisit();
            snapshot = CitySnapshotV2.Capture(city);
            var decoded = (CitySnapshotV2)Decode(Encode(snapshot), typeof(CitySnapshotV2));
            UnityJsonSaveTests.LikeJsonUtility(decoded);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out restored));
            Assert.Equal(0, restored.Economy.PowerFeePercent);
            Assert.Equal(150, restored.Economy.WaterFeePercent);
            Assert.Equal(2, restored.Economy.PendingParkingIncome);
        }

        [Fact]
        public void DemoMetricSitesKeepTheirRoadsFieldsAndTransitConnections()
        {
            string path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../Assets/Resources/XCityDemoCityV2.json"));
            var asset = (CitySnapshotV2)Decode(File.ReadAllText(path), typeof(CitySnapshotV2));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(asset, out var city));
            var walkers = new CitizenSimulationV2(city.Lanes, new TrafficSignalSystemV2(city.Roads, city.Lanes));
            int sites = 0, fields = 0;
            foreach (var saved in asset.Buildings)
            {
                var size = BuildingManagerV2.ExpandedSite(saved.Model);
                if (size.Width == 0) continue;
                Assert.True(city.Buildings.TryGet(saved.Id.Value, out var site));
                if (site.Type == CellType.FarmField)
                {
                    fields++;
                    Assert.True(city.Buildings.TryGet(site.ParentBuildingId, out var farm));
                    Assert.Equal(site.Model, farm.Model);
                    Assert.False(Geometry2D.OverlapsPolygon(farm.Footprint, site.CustomPolygon));
                    continue;
                }
                sites++;
                Assert.Equal(size, (site.Width, site.Depth));
                Assert.True(city.Roads.TryGetEdge(site.Access.EdgeId, out _));
                Assert.Contains(city.Lanes.Sidewalks.Edges, edge => edge.RoadEdgeId == site.Access.EdgeId);
                var curb = new Vec2(site.Access.RoadPoint.X, site.Access.RoadPoint.Z);
                Assert.True(walkers.FindNearestNode(curb, 100f * 100f) >= 0, site.Model.ToString());
                if (site.Model == BuildingModel.MetroStation) Assert.True(city.StationNode(site.Id).IsValid);
                if (site.Model != BuildingModel.Harbor) continue;
                var dock = HarborDockV2.FromTerminal(city.Buildings, site.Id);
                Assert.NotNull(dock);
                Assert.True(city.Terrain.WaterDepth(dock.Berth.X, dock.Berth.Z) >= HarborDockV2.NavigationDepth);
            }
            Assert.Equal(11, sites);
            Assert.Equal(2, fields);
        }

        [Fact]
        public void DemoAssetHasStablePopulationAndMatchesGenerator()
        {
            string path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../Assets/Resources/XCityDemoCityV2.json"));
            var generated = CitySnapshotV2.Capture(XCityPreviewCityV2.BuildDemoCity());
            Assert.Contains(generated.ResidentAssignments, a => a.StudyDays > 0);
            Assert.Contains(generated.ResidentAssignments, a => a.WorkDays > 0 && a.JobGrade == JobSkillV2.Skilled);
            Assert.Contains(generated.ResidentAssignments, a => a.WorkDays > 0 && a.JobGrade == JobSkillV2.Professional &&
                a.Credential == EducationCredentialV2.University);
            if (Environment.GetEnvironmentVariable("XCITY_REGENERATE_DEMO_V2") == "1")
                File.WriteAllText(path, Encode(generated));
            var asset = (CitySnapshotV2)Decode(File.ReadAllText(path), typeof(CitySnapshotV2));
            Assert.InRange(asset.FormatVersion, 4, CitySnapshotV2.CurrentFormat);
            Assert.InRange(asset.Statistics.Population, 18_000, 22_000);
            Assert.Equal(RealTerrainCatalog.Revision, asset.TerrainRevision);
            if (asset.FormatVersion == CitySnapshotV2.CurrentFormat)
                CompareSavedFields(generated, asset, typeof(CitySnapshotV2));
            else
            {
                CompareSavedFields(generated.RoadEdges, asset.RoadEdges, typeof(SavedRoadEdge[]));
                CompareSavedFields(generated.RailEdges, asset.RailEdges, typeof(SavedRailEdge[]));
            }
            Assert.Equal(6, asset.TransitRoutes.Length);
            foreach (TransitModeV2 mode in Enum.GetValues<TransitModeV2>())
                Assert.Contains(asset.TransitRoutes, route => route.Mode == (int)mode);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(asset, out var city));
            if (asset.FormatVersion == CitySnapshotV2.CurrentFormat)
            {
                Assert.Equal(generated.ResidentAssignments, city.Economy.Assignments.Capture());
                Assert.Equal(generated.ResidentPopulation.Households, city.Economy.Residents.Capture().Households);
            }
            foreach (var model in new[] { BuildingModel.CityTheatre, BuildingModel.HistoryMuseum })
            {
                var saved = Assert.Single(asset.Buildings, building => building.Model == model).Value;
                Assert.True(city.Buildings.TryGet(saved.Id, out var venue));
                Assert.Equal(saved.Footprint, venue.Footprint);
                Assert.Equal(saved.Access, venue.Access);
                Assert.True(venue.Access.IsValid);
            }
            RoundTrip(CitySnapshotV2.Capture(city));
            Assert.Equal(MapStyle.CoastalBay, city.Map.Style);
            Assert.Equal("lang-co", city.Terrain.TerrainTileId);
            Assert.Equal(TerrainClimate.Tropical, city.Terrain.Climate);
            Assert.Equal(asset.Statistics.Population, city.Economy.Population);
            Assert.Equal(asset.Statistics.Population, city.Economy.Residents.Count);
            foreach (var saved in asset.Buildings)
                if (saved.Type == CellType.Residential)
                    Assert.Equal(saved.ResidentCount, city.Economy.Residents.AtHome(saved.Id.Value));
            var roadGate = Assert.Single(asset.RoadNodes, node => node.IsMapGate).Id.Value;
            var pathToCity = new System.Collections.Generic.List<LaneId>();
            bool reachesCity = false, reachesGate = false;
            foreach (var outside in city.Lanes.EdgeLanes)
            {
                if (outside.FromNode != roadGate && outside.ToNode != roadGate) continue;
                foreach (var local in city.Lanes.EdgeLanes)
                {
                    if (!city.Roads.TryGetEdge(local.EdgeId, out var edge) || edge.Kind != RoadKind.Avenue ||
                        (edge.LaneFlags & RoadNetworkV2.StarterRoadFlag) != 0 || edge.Curve.P0.X < 3800) continue;
                    if (!reachesCity && outside.FromNode == roadGate)
                        reachesCity = city.Lanes.FindVehiclePath(outside.Id, local.Id, RoadLaneAgents.Car, pathToCity);
                    if (!reachesGate && outside.ToNode == roadGate)
                        reachesGate = city.Lanes.FindVehiclePath(local.Id, outside.Id, RoadLaneAgents.Car, pathToCity);
                    if (reachesCity && reachesGate) break;
                }
            }
            Assert.True(reachesCity && reachesGate, "The demo's map gate must connect to its downtown roads in both directions.");
            foreach (var id in city.Rails.Edges)
            {
                Assert.True(city.Rails.TryGetEdge(id, out var rail));
                if (!rail.IsUnderground) Assert.InRange(rail.Curve.MaxGrade(), 0f, .0501f);
            }
            var railGates = new System.Collections.Generic.List<EntityId>();
            city.Rails.CopyMapGateNodeIds(railGates);
            Assert.NotEmpty(railGates);
            foreach (var id in railGates)
            {
                Assert.True(city.Rails.TryGetNode(id, out var gate));
                var point = new Vec2(gate.Position.X, gate.Position.Z);
                Assert.True(city.Terrain.Resources.TrySnapRailApproach(point, out var expected));
                Assert.Equal(expected, point);
            }
            Assert.Equal(0, city.Economy.Utilities.UnpoweredZones);
            var demoModels = new System.Collections.Generic.HashSet<BuildingModel>(Array.ConvertAll(asset.Buildings, b => b.Model));
            foreach (BuildingModel model in Enum.GetValues<BuildingModel>())
                Assert.Contains(model, demoModels);
            Assert.Equal(3, Array.FindAll(asset.Buildings, b => b.Model == BuildingModel.WindPlant).Length);
            foreach (var saved in asset.Buildings)
            {
                if (saved.Type is not (CellType.Commercial or CellType.Industrial)) continue;
                Assert.True(city.Buildings.TryGet(saved.Id.Value, out var building));
                var center = building.Footprint.Center;
                float ground = city.Terrain.SampleHeight(center.X, center.Z);
                var origin = new Vec3(center.X, building.Position.Y + building.Height + 50f, center.Z);
                Assert.True(city.Buildings.FindAlongRay(origin, new Vec3(0f, -1f, 0f), origin.Y - ground + .1f,
                    out var picked), building.Model.ToString());
                Assert.Equal(building.Id, picked.Id);
            }
            int cash = city.Economy.Money;
            for (int i = 0; i < 48; i++) city.Economy.Tick();
            Assert.True(city.Economy.Money > cash);
            Assert.InRange(city.Economy.Population, 18_000, 22_000);
            Assert.Equal(0, city.Economy.Utilities.UnpoweredZones);
            Assert.Equal(0, city.Economy.Utilities.UnwateredZones);
            var ids = new System.Collections.Generic.List<EntityId>();
            city.Buildings.CopyIds(ids);
            foreach (var id in ids)
            {
                Assert.True(city.Buildings.TryGet(id, out var building));
                if (building.Type == CellType.FarmField) continue;
                Assert.True(building.NetworkId != 0 && building.Powered && building.Watered &&
                    building.Sewered && !building.DirtyWater, building.Model.ToString());
                Assert.False(building.Abandoned, building.Model.ToString());
                Assert.True(building.Access.IsValid, building.Model.ToString());
                if (building.Model == BuildingModel.ForestryDepot)
                    Assert.True(city.Terrain.Resources.ForestNear(building.Footprint.Center) >= 0);
                if (building.Model == BuildingModel.WindPlant)
                    Assert.True(UtilitiesV2.WindCapacityAt(city.Terrain, building.Footprint.Center) > BuildingRules.PowerCapacity(BuildingModel.WindPlant));
                if (building.Model == BuildingModel.CargoPort)
                    Assert.NotNull(HarborDockV2.FromTerminal(city.Buildings, id)?.ExportCourse);
                if (building.Model is BuildingModel.RiceFarm or BuildingModel.VegetableFarm)
                    Assert.True(city.Terrain.FarmSuitability(building.Footprint) > 0, building.Model.ToString());
            }
        }

        [Fact]
        public void SampleCityRoutesActuallyCarryPassengersAndFreight()
        {
            string path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../Assets/Resources/XCityDemoCityV2.json"));
            var asset = (CitySnapshotV2)Decode(File.ReadAllText(path), typeof(CitySnapshotV2));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(asset, out var city));
            var signals = new TrafficSignalSystemV2(city.Roads, city.Lanes);
            var fleet = new VehicleSimulationV2(city.Roads, city.Lanes, signals);
            var freight = new FreightLogisticsV2(city.Buildings, city.Lanes, fleet, city.Rails);
            var transit = new TransitOperationsV2(city);
            transit.BindFleet(fleet, freight);
            var aircraft = new AircraftSimulationV2(city.Buildings);
            var modes = Enum.GetValues<TransitModeV2>();
            city.Economy.Tick();
            // The ferry crosses the natural inlet at 5 m/s. Give it time to clear the channel and reach the other bank.
            for (int i = 0; i < 9000; i++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                city.Rails.StepTrains(.1f);
                freight.Step(.1f);
                transit.Step(.1f);
                aircraft.Tick(.1f);
                if (i % 100 != 99 || aircraft.CompletedFlights == 0) continue;
                bool allModesDelivered = true;
                foreach (var mode in modes) allModesDelivered &= transit.Delivered(mode) > 0;
                if (allModesDelivered) break;
            }

            var failures = new System.Collections.Generic.List<string>();
            foreach (var mode in modes)
                if (transit.Delivered(mode) == 0) failures.Add(mode.ToString());
            if (aircraft.CompletedFlights == 0 || city.Economy.AirportPassengers == 0) failures.Add("airport");
            Assert.Empty(failures);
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
        public void NewlyBuiltDistrictAndTransitContinueAcrossCheckpoint()
        {
            var terrain = new ContinuousHeightmap(257, 8);
            for (int x = 90; x <= 102; x++)
                for (int z = 41; z <= 44; z++) terrain.SetHeight(x * terrain.VertexResolution + z, -.5f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 1500000, districts: districts) { BypassPollutionSeparation = true };
            var city = new RestoredCityV2(new CityEconomyV2(buildings, districts), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);
            EntityId Build(float x, float z, float endX, float endZ, RoadKind kind)
            {
                var request = new RoadBuildRequest
                {
                    Curve = CubicBezier3D.Line(new Vec3(x, 0, z), new Vec3(endX, 0, endZ)),
                    Kind = kind, Budget = city.Economy.Money
                };
                Assert.True(RoadBuilderV2.QuoteRoad(roads, terrain, request, out var quote), quote.Failure.ToString());
                Assert.True(city.Economy.TryBuildRoad(quote));
                var matches = new System.Collections.Generic.List<EntityId>();
                roads.QueryEdgesInRadius(new Vec2((x + endX) / 2, (z + endZ) / 2), 2, matches);
                return Assert.Single(matches);
            }

            var street = Build(100, 300, 820, 300, RoadKind.Street);
            var highway = Build(100, 700, 820, 700, RoadKind.Highway);
            Assert.True(city.Economy.TryPlaceDiamond(highway, .5f, RoadKind.Street, out _, out var failure), failure.ToString());
            city.Zones.SyncWithRoadNetwork();
            Assert.True(city.Zones.FillEdgeSide(street, 1, ZoneCategory.Residential, ZoneDensity.Low) > 0);
            Assert.True(city.Zones.AssignZoneInBrush(new Vec2(520, 309), 40, ZoneCategory.Commercial, ZoneDensity.Low) > 0);
            Assert.True(city.Zones.AssignZoneInBrush(new Vec2(680, 309), 40, ZoneCategory.Industrial, ZoneDensity.Low) > 0);

            var district = city.Districts.CreateDistrict("Ven phố", 2, new[] { new Vec2(95, 260), new Vec2(825, 260),
                new Vec2(825, 330), new Vec2(95, 330) });
            Assert.True(district.IsValid);
            Assert.True(city.Districts.UpdateMetadata(district, "Ven phố", 2, (uint)CityPolicy.Recycling));
            Assert.True(city.Economy.TryTakeLoan());
            city.Economy.SetTaxRate(TaxZone.Commercial, 11);
            Place(BuildingModel.FusionPlant, 180, 310);
            Place(BuildingModel.WaterPump, 775, 320);
            Place(BuildingModel.Clinic, 275, 310);
            Place(BuildingModel.Market, 320, 310);
            Place(BuildingModel.Factory, 375, 310);
            Place(BuildingModel.Office, 420, 310);
            for (int i = 0; i < 6; i++)
            {
                var home = Place(BuildingModel.Apartment, 470 + i * 30, 285);
                ref var occupied = ref buildings.GetSimulationRef(home);
                occupied.ResidentCount = 12;
            }
            var stopA = city.Transit.FindOrAddStop(street, 40, 1, out _);
            var stopB = city.Transit.FindOrAddStop(street, 500, 1, out _);
            Assert.True(city.Economy.TryBuildTransitRoute(city.Transit, TransitModeV2.Bus, new[] { stopA, stopB }, "Tuyến phố", out _));

            city.Lanes.Build(roads, terrain);
            Assert.True(city.Transit.TryGetStop(stopA, out var from));
            Assert.True(city.Transit.TryGetStop(stopB, out var to));
            Assert.True(city.Lanes.TryFindBusStopLane(from, out var startLane, out float startDistance));
            Assert.True(city.Lanes.TryFindBusStopLane(to, out var endLane, out _));
            Assert.True(city.Lanes.EdgeLanes[startLane.Index].Forward);
            Assert.Equal(startLane, endLane);
            var route = new System.Collections.Generic.List<LaneId>();
            Assert.True(city.Lanes.FindVehiclePath(startLane, endLane, RoadLaneAgents.Bus, route));
            var signals = new TrafficSignalSystemV2(roads, city.Lanes);
            var fleet = new VehicleSimulationV2(roads, city.Lanes, signals);
            var bus = fleet.Spawn(VehicleRole.Bus, route, startDistance);
            Assert.True(bus.IsValid);
            Assert.True(fleet.SetBusStop(bus, new BusStopV2(street, to.Distance, to.Side), 4));
            bool stopped = false;
            for (int i = 0; i < 1200 && !stopped; i++)
            {
                signals.Step(.1f);
                fleet.Step(.1f);
                stopped = fleet.TryGetVehicle(bus, out var vehicle) && vehicle.DwellTimer > 0;
            }
            Assert.True(stopped);

            buildings.BypassPollutionSeparation = false;
            for (int i = 0; i < 200; i++) city.Economy.Tick();
            var copy = (CitySnapshotV2)Decode(Encode(CitySnapshotV2.Capture(city)), typeof(CitySnapshotV2));
            UnityJsonSaveTests.LikeJsonUtility(copy);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(copy, out var resumed));
            for (int i = 0; i < 50; i++)
            {
                city.Economy.Tick();
                resumed.Economy.Tick();
            }
            Assert.True(resumed.Economy.Population > 0);
            Assert.Single(resumed.Transit.Routes);
            CompareSavedFields(CitySnapshotV2.Capture(city), CitySnapshotV2.Capture(resumed), typeof(CitySnapshotV2));

            EntityId Place(BuildingModel model, float x, float z)
            {
                Assert.True(buildings.TryPlaceManual(model, new Vec2(x, z), 0, 1, out var placed), model.ToString());
                return placed.BuildingId;
            }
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
            var preview = RoadBuilderV2.MakePreview(plan, out var context);
            Assert.NotNull(preview);
            Assert.Null(context);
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
        public async Task BackgroundSaveWritesTheCityAsCapturedEvenIfItKeepsRunning()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                var store = new CitySnapshotStoreV2(Path.Combine(directory, "slot-1.v2.json"), Encode, Decode);
                var city = RestoredCityV2.Create(MapSpec.Classic);
                var document = store.Capture(city, "Chụp");
                long captured = city.Economy.TickCount;
                var write = Task.Run(() => store.Persist(document));
                for (int i = 0; i < 3; i++) city.Economy.Tick();
                await write;
                Assert.Equal(SnapshotLoadResult.Success, store.Load(out var restored));
                Assert.Equal(captured, restored.Economy.TickCount);
                Assert.Equal("Chụp", store.ReadSummary().name);
            }
            finally { Directory.Delete(directory, true); }
        }

        [Fact]
        public void VersionTwoSlotsKeepTheirOwnSummaryAndBackupWhenAnotherSlotIsDeleted()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                string firstPath = Path.Combine(directory, "slot-1.v2.json");
                var first = new CitySnapshotStoreV2(firstPath, Encode, Decode);
                var second = new CitySnapshotStoreV2(Path.Combine(directory, "slot-2.v2.json"), Encode, Decode);
                var city = RestoredCityV2.Create(MapSpec.Classic);
                first.Write(city, "Một");
                second.Write(city, "Hai");
                city.Economy.Tick();
                first.Write(city, "Ngày mới");
                Assert.True(File.Exists(firstPath + ".bak"));
                Assert.Equal("Ngày mới", first.ReadSummary().name);
                Assert.Equal(CitySnapshotV2.CurrentFormat, first.ReadSummary().FormatVersion);
                File.WriteAllText(firstPath + ".tmp", "{");
                first.Delete();
                Assert.False(first.Exists);
                Assert.Single(Directory.GetFiles(directory));
                Assert.Equal("Hai", second.ReadSummary().name);
                Assert.Equal(SnapshotLoadResult.Success, second.Load(out var untouched));
                Assert.Equal(0, untouched.Economy.TickCount);
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Fact]
        public void CorruptPrimaryRecoversValidatedBackup()
        {
            const int savedCash = 50_000;
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "city.json");
            try
            {
                var store = new CitySnapshotStoreV2(path, Encode, Decode);
                var city = RestoredCityV2.Create(MapSpec.Classic, savedCash);
                store.Write(city, "");
                city.Economy.Tick();
                store.Write(city, "Second save");
                File.WriteAllText(path, "{ invalid");
                Assert.Equal(SnapshotLoadResult.RecoveredBackup, store.Load(out var backup));
                Assert.Equal(0, backup.Economy.TickCount);
                store.Write(city, "After recovery");
                Assert.Equal(SnapshotLoadResult.Success, store.Load(out var restored));
                Assert.Equal(1, restored.Economy.TickCount);
                Assert.Equal(savedCash, backup.Economy.Money);
                File.WriteAllText(path, "{\"summary\":{\"FormatVersion\":1}}");
                Assert.Equal(SnapshotLoadResult.Incompatible, store.Load(out _));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Fact]
        public void WriteRetriesUntilWindowsSaveLockIsReleased()
        {
            if (!OperatingSystem.IsWindows()) return;

            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "city.json");
            try
            {
                var store = new CitySnapshotStoreV2(path, Encode, Decode);
                var city = RestoredCityV2.Create(MapSpec.Classic);
                store.Write(city, "Original");
                string original = File.ReadAllText(path);
                city.Economy.Tick();

                using var saveLock = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                using var releaseLock = new Timer(_ => saveLock.Dispose(), null, Timeout.Infinite, Timeout.Infinite);
                var retryingStore = new CitySnapshotStoreV2(path, value =>
                {
                    string json = Encode(value);
                    releaseLock.Change(100, Timeout.Infinite);
                    return json;
                }, Decode);

                retryingStore.Write(city, "Updated");

                Assert.Equal(SnapshotLoadResult.Success, store.Load(out var restored));
                Assert.Equal(1, restored.Economy.TickCount);
                Assert.Equal("Updated", store.ReadSummary().name);
                Assert.Equal(original, File.ReadAllText(path + ".bak"));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Fact]
        public void WriteWithPersistentWindowsSaveLockPreservesOriginalAndCleansUpTempFile()
        {
            if (!OperatingSystem.IsWindows()) return;

            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "city.json");
            try
            {
                var store = new CitySnapshotStoreV2(path, Encode, Decode, retryDelayMilliseconds: 1);
                var city = RestoredCityV2.Create(MapSpec.Classic);
                store.Write(city, "Original");
                string original = File.ReadAllText(path);

                using (var saveLock = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    Assert.ThrowsAny<IOException>(() => store.Write(city, "Updated"));
                    Assert.False(File.Exists(path + ".tmp"));
                }

                Assert.Equal(original, File.ReadAllText(path));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
    }
}
