using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    public sealed class SchoolTiersOverhaulTests
    {
        [Theory]
        [InlineData(BuildingModel.Preschool, EducationTierV2.Preschool, 1, 32, 24, 120, 350, 4, 200)]
        [InlineData(BuildingModel.UrbanPreschool, EducationTierV2.Preschool, 2, 44, 32, 240, 800, 10, 200)]
        [InlineData(BuildingModel.ModernPreschool, EducationTierV2.Preschool, 3, 56, 40, 380, 1550, 20, 200)]
        [InlineData(BuildingModel.PrimarySchool, EducationTierV2.Primary, 1, 48, 36, 360, 700, 12, 200)]
        [InlineData(BuildingModel.UrbanPrimarySchool, EducationTierV2.Primary, 2, 64, 48, 680, 1600, 26, 200)]
        [InlineData(BuildingModel.ModernPrimarySchool, EducationTierV2.Primary, 3, 80, 56, 1100, 3100, 48, 200)]
        [InlineData(BuildingModel.HighSchool, EducationTierV2.HighSchool, 1, 64, 48, 720, 1250, 24, 500)]
        [InlineData(BuildingModel.UrbanHighSchool, EducationTierV2.HighSchool, 2, 88, 64, 1350, 2800, 52, 500)]
        [InlineData(BuildingModel.ModernHighSchool, EducationTierV2.HighSchool, 3, 112, 72, 2200, 5200, 95, 500)]
        [InlineData(BuildingModel.University, EducationTierV2.University, 1, 88, 64, 1600, 2400, 52, 4000)]
        [InlineData(BuildingModel.UrbanUniversity, EducationTierV2.University, 2, 120, 80, 3000, 5600, 115, 4000)]
        [InlineData(BuildingModel.ModernUniversity, EducationTierV2.University, 3, 152, 96, 4800, 10500, 210, 4000)]
        [InlineData(BuildingModel.MiddleSchool, EducationTierV2.MiddleSchool, 1, 56, 40, 480, 900, 16, 500)]
        [InlineData(BuildingModel.UrbanMiddleSchool, EducationTierV2.MiddleSchool, 2, 76, 52, 900, 2000, 35, 500)]
        public void SchoolCatalogMatchesApprovedMetricsAndSurvivesSaving(
            BuildingModel model, EducationTierV2 tier, int rank, int width, int depth,
            int seats, int cost, int upkeep, int unlock)
        {
            Assert.Equal(14, SchoolCatalog.All.Length);
            Assert.True(SchoolCatalog.TryGet(model, out var spec));
            Assert.Equal((model, tier, rank, width, depth, seats, cost, upkeep, unlock),
                (spec.Model, spec.Tier, spec.Rank, spec.Width, spec.Depth, spec.Seats, spec.Cost, spec.Upkeep, spec.UnlockPopulation));
            Assert.Equal(width / 4, (int)BuildingCatalog.Footprint(model).Width);
            Assert.Equal(depth / 4, (int)BuildingCatalog.Footprint(model).Depth);
            Assert.Equal((int)tier, BuildingCatalog.EducationTierOf(model));
            Assert.Equal(upkeep, BuildingCatalog.ServiceUpkeep(model));
            Assert.Equal(unlock, BuildingCatalog.UnlockPopulation(model));

            var city = TestCity();
            var id = Place(city, model, 144);
            Assert.True(city.Buildings.TryGet(id, out var school));
            Assert.Equal((float)width, school.Width);
            Assert.Equal((float)depth, school.Depth);
            Assert.True(school.Access.IsValid);
            Assert.Equal(100000 - cost, city.Buildings.Money);
            ref var source = ref city.Buildings.GetSimulationRef(id);
            source.Powered = true;
            var (kind, radius) = ServiceCoverageV2.Source(school);
            Assert.Equal(CoverageV2.Education, kind);
            float baseRadius = tier switch
            {
                EducationTierV2.Preschool => 1000,
                EducationTierV2.Primary => 1100,
                EducationTierV2.HighSchool or EducationTierV2.MiddleSchool => 1300,
                _ => 1600
            };
            Assert.Equal(baseRadius * (1f + (rank - 1) * .15f), radius, 3);
            city.Economy.Services.Refresh(city.Buildings);
            Assert.Equal(seats, city.Economy.Services.GetEducationSeats(tier));

            Assert.True(CampusCatalog.TryLayout(school, out var campus));
            Assert.True(campus.Slots.Length >= 1);
            string slot = campus.Slots[0].Name;
            Assert.True(city.Buildings.TryAttachExtension(id, slot, BuildingExtensionKind.SchoolWing, out var wing));
            city.Economy.Services.Refresh(city.Buildings);
            Assert.Equal(seats + BuildingRules.SchoolWing(model).Seats, city.Economy.Services.GetEducationSeats(tier));

            var snapshot = CitySnapshotV2.Capture(city);
            UnityJsonSaveTests.LikeJsonUtility(snapshot);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.True(restored.Buildings.TryGet(id, out var savedSchool));
            Assert.Equal(model, savedSchool.Model);
            Assert.Equal(school.Width, savedSchool.Width);
            Assert.Equal(school.Depth, savedSchool.Depth);
            Assert.Equal(school.Access.EdgeId, savedSchool.Access.EdgeId);
            Assert.Equal(city.Buildings.Money, restored.Buildings.Money);
            Assert.True(restored.Buildings.TryGet(wing.BuildingId, out var savedWing));
            Assert.Equal(id, savedWing.ParentBuildingId);
            Assert.Equal(model, savedWing.Model);
            Assert.Equal(slot, savedWing.SlotName);
        }

        [Theory]
        [InlineData(BuildingModel.MiddleSchool, 99, 160, 550, 5)]
        [InlineData(BuildingModel.UrbanMiddleSchool, 100, 300, 1100, 10)]
        public void MiddleSchoolWingsFaceRoadOnBothSidesAndUndo(BuildingModel model, int code, int seats, int cost, int upkeep)
        {
            Assert.Equal(code, (int)model);
            var wing = BuildingRules.SchoolWing(model);
            Assert.Equal((20, seats, cost, upkeep), (wing.Length * 4, wing.Seats, wing.Cost, wing.Upkeep));
            foreach (float z in new[] { 114f, 144f })
            {
                var city = TestCity();
                var buildings = city.Buildings;
                Assert.True(buildings.TryPlaceManual(model, new Vec2(244, z), 0, 1, out var body));
                var id = body.BuildingId;
                Assert.True(buildings.TryGet(id, out var school));
                Assert.True(System.Math.Cos(school.YawRadians) * (128 - z) > 0);
                Assert.True(buildings.TryAttachExtension(id, "T", BuildingExtensionKind.SchoolWing, out var left));
                Assert.True(buildings.TryAttachExtension(id, "P", BuildingExtensionKind.SchoolWing, out var right));
                Assert.Equal(SchoolCatalog.Get(model).Seats + 2 * seats, ServiceCoverageV2.Capacity(buildings, school, CoverageV2.Education));
                Assert.True(right.Undo());
                Assert.True(left.Undo());
                Assert.True(body.Undo());
                Assert.Equal(100000, buildings.Money);
            }
        }

        [Fact]
        public void MiddleSchoolMenuNamesAndAgeLabelsAreDistinct()
        {
            Assert.Equal("THPT", UiText.HighSchoolLevel);
            Assert.Equal("Thiếu trường THCS", UiText.MissingSchoolNames(1 << (int)EducationTierV2.MiddleSchool));
            Assert.Equal("Thiếu trường THCS, THPT", UiText.MissingSchoolNames(20));
            Assert.Equal(new[] { EducationTierV2.Preschool, EducationTierV2.Primary, EducationTierV2.MiddleSchool,
                EducationTierV2.HighSchool, EducationTierV2.University }, UiText.SchoolOrder);
            Assert.Contains("THCS", UiText.SchoolName(BuildingModel.MiddleSchool));
            Assert.Contains("THCS", UiText.SchoolName(BuildingModel.UrbanMiddleSchool));
            Assert.Equal(new[] { "Chưa hoàn thành cấp học", "Mầm non", "Tiểu học", "THCS", "THPT", "Đại học" },
                UiText.ResidentCredentialNames);
            Assert.Equal("12–14", UiText.ResidentAgeRanges[3]);
            Assert.Equal("15–17", UiText.ResidentAgeRanges[4]);
        }

        [Fact]
        public void ModernSchoolImprovesHappinessBeyondLandValueAndUrbanSchoolRaisesLandValue()
        {
            var standard = SchoolEffects(BuildingModel.PrimarySchool);
            var urban = SchoolEffects(BuildingModel.UrbanPrimarySchool);
            var modern = SchoolEffects(BuildingModel.ModernPrimarySchool);
            Assert.True(urban.Land > standard.Land);
            Assert.True(modern.Land > urban.Land);
            Assert.Equal(0, standard.SchoolBonus);
            Assert.Equal(0, urban.SchoolBonus);
            Assert.True(modern.SchoolBonus > 0);
            Assert.True(modern.HappinessWithoutLand > urban.HappinessWithoutLand);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void PrimaryCoverageRemainsAvailableToChildrenInEducatedHouseholds(byte educationLevel)
        {
            var city = TestCity();
            var schoolId = Place(city, BuildingModel.PrimarySchool, 144);
            var homeId = Place(city, BuildingModel.RowHouse, 114);
            ref var school = ref city.Buildings.GetSimulationRef(schoolId);
            school.Powered = true;
            school.NetworkId = 1;
            ref var home = ref city.Buildings.GetSimulationRef(homeId);
            home.NetworkId = 1;
            home.ResidentCount = 12;
            home.EducationLevel = educationLevel;
            Assert.True(HousingRules.DivideAges(home.Model, home.ResidentCount, false, home.AgeShift).Children > 0);

            city.Economy.Services.Refresh(city.Buildings);

            Assert.True((home.Coverage & CoverageV2.Education) != 0);
            Assert.Equal(0, home.EducationTierMask);
            Assert.Equal(0, city.Economy.Services.GetEducationEnrolled(EducationTierV2.Primary));
        }

        [Fact]
        public void PrimaryGraduateWithoutChildrenDoesNotNeedALockedHighSchool()
        {
            var city = TestCity();
            var snapshot = CitySnapshotV2.Capture(city);
            snapshot.PeakPopulation = 264;
            city.Economy.RestoreState(snapshot);

            var schoolId = Place(city, BuildingModel.PrimarySchool, 144);
            var homeId = Place(city, BuildingModel.RowHouse, 114);
            ref var school = ref city.Buildings.GetSimulationRef(schoolId);
            school.Powered = true;
            school.NetworkId = 1;
            ref var home = ref city.Buildings.GetSimulationRef(homeId);
            home.NetworkId = 1;
            home.ResidentCount = 3;
            Assert.Equal(0, HousingRules.DivideAges(home.Model, home.ResidentCount, false).Children);

            city.Economy.Services.Refresh(city.Buildings);
            Assert.True((home.Coverage & CoverageV2.Education) != 0);

            home.EducationLevel = 1;
            city.Economy.Services.Refresh(city.Buildings);
            Assert.Equal(CoverageV2.None, home.Coverage & CoverageV2.Education);
            city.Economy.HomeHappiness(home, out var penalties);
            Assert.Equal(HomeHappinessPenalty.None, penalties & HomeHappinessPenalty.Education);

            var missing = CityEconomyV2.MissingResidentialServices(in home, city.Economy.UnlockPopulation);
            Assert.Equal(CoverageV2.None, missing & CoverageV2.Education);
        }

        [Theory]
        [InlineData(1, 499, 3, false, false)]
        [InlineData(1, 500, 3, true, false)]
        [InlineData(2, 3999, 3, false, false)]
        [InlineData(2, 4000, 3, true, false)]
        [InlineData(2, 264, 12, true, true)]
        [InlineData(3, 264, 3, true, false)]
        [InlineData(3, 264, 12, true, true)]
        public void UncoveredHomesExpectOnlyUnlockedSchools(byte educationLevel, int population, ushort residents,
            bool missingEducation, bool penalized)
        {
            var city = TestCity();
            var snapshot = CitySnapshotV2.Capture(city);
            snapshot.PeakPopulation = population;
            city.Economy.RestoreState(snapshot);

            var home = new BuildingEntity
            {
                Type = CellType.Residential, Model = BuildingModel.RowHouse,
                ResidentCount = residents, EducationLevel = educationLevel
            };
            var missing = CityEconomyV2.MissingResidentialServices(in home, city.Economy.UnlockPopulation);
            Assert.Equal(missingEducation, (missing & CoverageV2.Education) != 0);
            city.Economy.HomeHappiness(home, out var penalties);
            Assert.Equal(penalized, (penalties & HomeHappinessPenalty.Education) != 0);
        }

        private static (float Land, int SchoolBonus, int HappinessWithoutLand) SchoolEffects(BuildingModel model)
        {
            var city = TestCity();
            var schoolId = Place(city, model, 144);
            var homeId = Place(city, BuildingModel.RowHouse, 114);
            ref var school = ref city.Buildings.GetSimulationRef(schoolId);
            school.Powered = true;
            school.NetworkId = 1;
            ref var home = ref city.Buildings.GetSimulationRef(homeId);
            home.NetworkId = 1;
            home.Powered = home.Watered = home.Sewered = true;
            home.ResidentCount = 12;
            city.Economy.Services.Refresh(city.Buildings);
            city.Economy.Fields.RefreshTerrainFields(city.Terrain);
            city.Economy.Fields.RefreshLand(city.Buildings);
            Assert.True((home.Coverage & CoverageV2.Education) != 0);
            float land = city.Economy.Fields.SampleLandValue(home.Footprint.Center);
            return (land, home.SchoolHappinessBonus, city.Economy.HomeHappiness(home) - ((int)land - 40) / 5);
        }

        private static EntityId Place(RestoredCityV2 city, BuildingModel model, float z)
        {
            Assert.True(city.Buildings.TryPlaceManual(model, new Vec2(244, z), 0, 1, out var command), model.ToString());
            return command.BuildingId;
        }

        private static RestoredCityV2 TestCity()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(30, 0, 128);
            var b = new Vec3(470, 0, 128);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 100000, districts: districts);
            return new RestoredCityV2(new CityEconomyV2(buildings, districts), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);
        }
    }
}
