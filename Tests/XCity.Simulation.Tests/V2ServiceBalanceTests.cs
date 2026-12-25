using System;
using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2ServiceBalanceTests
    {
        [Fact]
        public void ServiceRadiusAndParkStatusFollowCurrentSourceOnEachRefresh()
        {
            var buildings = CreateCity(RoadKind.Street, out var road);
            Restore(buildings, road, 1, BuildingModel.Clinic, 120);
            var park = Restore(buildings, road, 2, BuildingModel.SmallPark, 1100);
            var home = Restore(buildings, road, 3, BuildingModel.RowHouse, 1110);
            var coverage = new ServiceCoverageV2();
            coverage.Refresh(buildings);
            Assert.True(Covered(buildings, home, CoverageV2.Health | CoverageV2.Park));
            buildings.SetServiceEfficiencyPercent(BudgetService.Health, 80);
            buildings.GetSimulationRef(park).Collapsed = true;
            coverage.Refresh(buildings);
            Assert.False(Covered(buildings, home, CoverageV2.Health));
            Assert.False(Covered(buildings, home, CoverageV2.Park));
            buildings.GetSimulationRef(park).Collapsed = false;
            buildings.SetServiceEfficiencyPercent(BudgetService.Health, 100);
            coverage.Refresh(buildings);
            Assert.True(Covered(buildings, home, CoverageV2.Health | CoverageV2.Park));
        }

        [Theory]
        [InlineData(17, CoverageV2.None)]
        [InlineData(199, CoverageV2.None)]
        [InlineData(200, CoverageV2.Education | CoverageV2.Health)]
        [InlineData(499, CoverageV2.Education | CoverageV2.Health)]
        [InlineData(500, CoverageV2.Education | CoverageV2.Health | CoverageV2.Fire | CoverageV2.Police)]
        public void MilestonesControlServiceExpectations(int population, CoverageV2 expected)
        {
            Assert.Equal(expected, CityEconomyV2.UnlockedResidentialServices(population));
            Assert.Equal(200, BuildingCatalog.UnlockPopulation(BuildingModel.Landfill));
            var buildings = CreateCity(RoadKind.Street, out _);
            var economy = new CityEconomyV2(buildings);
            var snapshot = CitySnapshotV2.Capture(economy, MapSpec.Classic);
            snapshot.PeakPopulation = population;
            economy.RestoreState(snapshot);
            var home = new BuildingEntity { Type = CellType.Residential, Model = BuildingModel.Apartment,
                ResidentCount = 50, Powered = true, Watered = true, Sewered = true };
            economy.HomeHappiness(home, out var penalties);
            const HomeHappinessPenalty gated = HomeHappinessPenalty.Education | HomeHappinessPenalty.Healthcare;
            Assert.Equal(population < 200 ? HomeHappinessPenalty.None : gated, penalties & gated);
        }

        [Fact]
        public void AvenueCoverageMeasuresGatesEvenForDeepBuildingsAndMuseums()
        {
            var buildings = CreateCity(RoadKind.Avenue, out var edge);
            var clinic = Restore(buildings, edge, 1, BuildingModel.Clinic, 120);
            Restore(buildings, edge, 2, BuildingModel.Landfill, 130);
            var close = Restore(buildings, edge, 3, BuildingModel.VnMegaUrban, 1119, 110);
            var far = Restore(buildings, edge, 4, BuildingModel.VnLuxuryCondo, 1121, 80);
            var wasteFar = Restore(buildings, edge, 5, BuildingModel.VnLuxuryCondo, 1629, 80);
            var museum = Restore(buildings, edge, 6, BuildingModel.HistoryMuseum, 1780);
            var coverage = new ServiceCoverageV2();
            coverage.Refresh(buildings);
            Assert.Equal(1000, ServiceCoverageV2.Source(buildings.GetSimulationRef(clinic)).Radius);
            Assert.True(Covered(buildings, close, CoverageV2.Health));
            Assert.False(Covered(buildings, far, CoverageV2.Health));
            Assert.True(Covered(buildings, wasteFar, CoverageV2.Garbage | CoverageV2.Park | CoverageV2.Education));
            buildings.GetSimulationRef(museum).Powered = false;
            coverage.Refresh(buildings);
            Assert.True(Covered(buildings, wasteFar, CoverageV2.Park));
            Assert.False(Covered(buildings, wasteFar, CoverageV2.Education));
            Assert.Equal(250, ParkCatalog.Get(BuildingModel.SmallPark).Radius);
            Assert.Equal(600, ParkCatalog.Get(BuildingModel.LargePark).Radius);
        }

        [Theory]
        [InlineData(BuildingModel.Clinic, CoverageV2.Health, 500)]
        [InlineData(BuildingModel.PolicePost, CoverageV2.Police, 600)]
        [InlineData(BuildingModel.FireStationSmall, CoverageV2.Fire, 600)]
        public void CapacityGoesToNearestAndRoofUpgradeAddsHalf(BuildingModel model, CoverageV2 kind, int cap)
        {
            var buildings = CreateCity(RoadKind.Street, out var edge);
            var provider = Restore(buildings, edge, 1, model, 200);
            var far = Restore(buildings, edge, 2, BuildingModel.Apartment, 310, residents: 250);
            var near = Restore(buildings, edge, 3, BuildingModel.Apartment, 220, residents: (ushort)(cap - 50));
            var coverage = new ServiceCoverageV2();
            coverage.Refresh(buildings);
            Assert.True(Covered(buildings, near, kind));
            Assert.False(Covered(buildings, far, kind));
            Assert.Equal(cap - 50, coverage.ServedBy(provider));

            Assert.True(buildings.TryUpgradeRoof(provider, out _, out _));
            coverage.Refresh(buildings);
            Assert.True(Covered(buildings, far, kind));
            Assert.Equal(cap + 200, coverage.ServedBy(provider));
        }

        [Fact]
        public void PreschoolSeatsGoToNearestAndFarHomeUsesAnotherSchool()
        {
            var buildings = CreateCity(RoadKind.Street, out var edge);
            var preschool = Restore(buildings, edge, 1, BuildingModel.Preschool, 180);
            var far = Restore(buildings, edge, 2, BuildingModel.Apartment, 300, residents: 320);
            var near = Restore(buildings, edge, 3, BuildingModel.Apartment, 220, residents: 460);
            var coverage = new ServiceCoverageV2();
            coverage.Refresh(buildings);
            Assert.True(Covered(buildings, near, CoverageV2.Education));
            Assert.False(Covered(buildings, far, CoverageV2.Education));
            Assert.InRange(coverage.ServedBy(preschool), 61, 120);
            var second = Restore(buildings, edge, 4, BuildingModel.Preschool, 380);
            coverage.Refresh(buildings);
            Assert.True(Covered(buildings, far, CoverageV2.Education));
            Assert.True(coverage.ServedBy(second) > 0);
        }

        [Theory]
        [InlineData(BuildingModel.Clinic, CoverageV2.Health, true, 300)]
        [InlineData(BuildingModel.Clinic, CoverageV2.Health, false, 0)]
        [InlineData(BuildingModel.FireStationSmall, CoverageV2.Fire, true, 300)]
        public void PlacementForecastAccountsForCapacityRoadConnectionAndPower(
            BuildingModel model, CoverageV2 kind, bool powered, int expected)
        {
            var buildings = CreateCity(RoadKind.Street, out var edge);
            var roads = buildings.Roads;
            var start = new Vec3(150, 0, 560);
            var end = new Vec3(500, 0, 560);
            var disconnected = roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            if (powered) Restore(buildings, edge, 1, BuildingModel.DieselPlant, 1000);
            var near = Restore(buildings, edge, 2, BuildingModel.Apartment, 220, residents: 300);
            var far = Restore(buildings, edge, 3, BuildingModel.Apartment, 285, residents: 350);
            var other = Restore(buildings, disconnected, 4, BuildingModel.Apartment, 205, residents: 100);
            var economy = new CityEconomyV2(buildings);
            var site = new Vec2(200, 490);
            Assert.True(buildings.TryQuoteManualPlacement(model, site, 0, 1, out var candidate, out var failure), failure.ToString());
            Assert.Equal(kind, ServiceCoverageV2.PlacementForecastKind(model));
            int beforeVersion = buildings.Version;
            int beforeFunds = buildings.Money;
            int beforeRoadVersion = roads.Version;

            Assert.Equal(expected, ServiceCoverageV2.ForecastAdditionalResidents(economy, candidate));
            Assert.Equal(beforeVersion, buildings.Version);
            Assert.Equal(beforeFunds, buildings.Money);
            Assert.Equal(beforeRoadVersion, roads.Version);
            Assert.False(Covered(buildings, near, kind));

            Assert.True(buildings.TryPlaceManual(candidate.Model, site, 0, 1, out _));
            economy.Utilities.RefreshUtilities(economy.Hour);
            economy.Services.Refresh(buildings);
            Assert.Equal(powered, Covered(buildings, near, kind));
            Assert.False(Covered(buildings, far, kind));
            Assert.False(Covered(buildings, other, kind));
        }

        [Fact]
        public void PlacementForecastIncludesResidentsFreedUpByReassignment()
        {
            var buildings = CreateCity(RoadKind.Street, out var edge);
            Restore(buildings, edge, 1, BuildingModel.DieselPlant, 80);
            Restore(buildings, edge, 2, BuildingModel.Clinic, 550);
            var near = Restore(buildings, edge, 3, BuildingModel.Apartment, 940, residents: 300);
            var far = Restore(buildings, edge, 4, BuildingModel.Apartment, 100, residents: 250);
            var economy = new CityEconomyV2(buildings);
            economy.Utilities.RefreshUtilities(economy.Hour);
            economy.Services.Refresh(buildings);
            Assert.True(Covered(buildings, near, CoverageV2.Health));
            Assert.False(Covered(buildings, far, CoverageV2.Health));

            // The far home is outside the candidate's radius and can only gain coverage
            // if the forecast includes households served by the overlapping older clinic.
            var site = new Vec2(1300, 490);
            Assert.True(buildings.TryQuoteManualPlacement(BuildingModel.Clinic, site, 0, 1, out var candidate));
            Assert.Equal(250, ServiceCoverageV2.ForecastAdditionalResidents(economy, candidate));

            Assert.True(buildings.TryPlaceManual(candidate.Model, site, 0, 1, out var placement));
            economy.Utilities.RefreshUtilities(economy.Hour);
            economy.Services.Refresh(buildings);
            Assert.Equal(300, economy.Services.ServedBy(placement.BuildingId));
            Assert.True(Covered(buildings, near, CoverageV2.Health));
            Assert.True(Covered(buildings, far, CoverageV2.Health));
        }

        [Fact]
        public void ForecastIncludesPowerDisplacementAcrossRoadNetworksAndTracksLineRemoval()
        {
            var buildings = CreateCity(RoadKind.Street, out var west);
            var roads = buildings.Roads;
            Assert.True(roads.TryGetEdge(west, out var westEdge));
            var eastStart = new Vec3(32, 0, 750);
            var eastEnd = new Vec3(500, 0, 750);
            var eastNode = roads.AddNode(eastStart);
            var east = roads.AddEdge(eastNode, roads.AddNode(eastEnd), CubicBezier3D.Line(eastStart, eastEnd), RoadKind.Street);
            Restore(buildings, west, 0, BuildingModel.DieselPlant, 80);
            var oldSlot = Restore(buildings, west, 1, BuildingModel.Clinic, 100);
            var clinic = Restore(buildings, east, 2, BuildingModel.Clinic, 180);
            var home = Restore(buildings, east, 3, BuildingModel.Apartment, 240, residents: 300);
            var economy = new CityEconomyV2(buildings);
            Assert.True(buildings.RemoveBuilding(oldSlot));
            var site = new Vec2(250, 490);
            Assert.True(buildings.TryQuoteManualPlacement(BuildingModel.Clinic, site, 0, 1, out var candidate));

            Assert.Equal(0, ServiceCoverageV2.ForecastAdditionalResidents(economy, candidate));
            Assert.True(economy.Utilities.AddLine(new UtilityLineV2(1, UtilityLineKind.PowerLine,
                new UtilityAnchor(UtilityAnchorKind.RoadNode, westEdge.StartNode),
                new UtilityAnchor(UtilityAnchorKind.RoadNode, eastNode),
                new[] { westEdge.Curve.P0, eastStart }, 250)));
            int demand = Math.Max(UtilityCatalog.PowerDemandKw(UtilitiesV2.Facts(candidate), economy.Hour),
                UtilityCatalog.PowerDemandKw(UtilitiesV2.Facts(buildings.GetSimulationRef(clinic)), economy.Hour));
            buildings.SetServiceEfficiencyPercent(BudgetService.Power,
                (demand * 100 + BuildingRules.PowerPlantCapacity - 1) / BuildingRules.PowerPlantCapacity);

            Refresh();
            Assert.True(Covered(buildings, home, CoverageV2.Health));
            Assert.Equal(-300, ServiceCoverageV2.ForecastAdditionalResidents(economy, candidate));
            Assert.True(Covered(buildings, home, CoverageV2.Health));
            Assert.True(buildings.TryPlaceManual(candidate.Model, site, 0, 1, out var built));
            Assert.Equal(oldSlot.Index, built.BuildingId.Index);
            Refresh();
            Assert.False(Covered(buildings, home, CoverageV2.Health));

            Assert.True(built.Undo());
            Assert.True(economy.TryRemoveUtilityLine(1, out _, out _));
            Assert.Equal(0, ServiceCoverageV2.ForecastAdditionalResidents(economy, candidate));

            void Refresh()
            {
                economy.Utilities.RefreshUtilities(economy.Hour);
                economy.Services.Refresh(buildings);
            }
        }

        [Fact]
        public void ForecastReusesBuffersAcrossDifferentLotsAfterWarmup()
        {
            var buildings = CreateCity(RoadKind.Street, out var edge);
            Restore(buildings, edge, 0, BuildingModel.DieselPlant, 80);
            Restore(buildings, edge, 1, BuildingModel.Clinic, 180);
            Restore(buildings, edge, 2, BuildingModel.Apartment, 240, residents: 300);
            Restore(buildings, edge, 3, BuildingModel.Apartment, 410, residents: 250);
            var economy = new CityEconomyV2(buildings);
            Assert.True(buildings.TryQuoteManualPlacement(BuildingModel.Clinic, new Vec2(250, 490), 0, 1, out var first));
            Assert.True(buildings.TryQuoteManualPlacement(BuildingModel.Clinic, new Vec2(460, 490), 0, 1, out var second));

            for (int i = 0; i < 32; i++) ForecastBoth();
            long min = long.MaxValue;
            for (int i = 0; i < 12; i++)
            {
                long bytes = GC.GetAllocatedBytesForCurrentThread();
                var residents = ForecastBoth();
                min = Math.Min(min, GC.GetAllocatedBytesForCurrentThread() - bytes);
                Assert.Equal((250, 250), residents);
            }
            Assert.Equal(0, min);

            (int, int) ForecastBoth() => (ServiceCoverageV2.ForecastAdditionalResidents(economy, first),
                ServiceCoverageV2.ForecastAdditionalResidents(economy, second));
        }

        [Fact]
        public void MiddleSchoolForecastCountsOnlyItsPupilsEvenWithHighSchoolCoverage()
        {
            var buildings = CreateCity(RoadKind.Street, out var edge);
            Restore(buildings, edge, 1, BuildingModel.DieselPlant, 1000);
            var id = Restore(buildings, edge, 2, BuildingModel.Apartment, 300, residents: 320);
            Restore(buildings, edge, 3, BuildingModel.HighSchool, 380);
            var economy = new CityEconomyV2(buildings);
            ref var home = ref buildings.GetSimulationRef(id);
            economy.Utilities.RefreshUtilities(economy.Hour);
            economy.Services.Refresh(buildings);
            int count = economy.Residents.HousedInAgeGroup(ResidentAgeGroup.Age12To14);
            Assert.True(count > 0);
            Assert.True(buildings.TryQuoteManualPlacement(BuildingModel.MiddleSchool, new Vec2(200, 490), 0, 1, out var candidate));
            Assert.Equal(count, ServiceCoverageV2.ForecastAdditionalResidents(economy, candidate));
            Assert.True((CityEconomyV2.MissingResidentialServices(home, 500) & CoverageV2.Education) != 0);
            Assert.False(Covered(buildings, id, CoverageV2.Education));
        }

        [Fact]
        public void PartialSeatsAndMuseumDoNotCoverTheWholeHousehold()
        {
            var buildings = CreateCity(RoadKind.Street, out var edge);
            var id = Restore(buildings, edge, 1, BuildingModel.Apartment, 300);
            Restore(buildings, edge, 2, BuildingModel.MiddleSchool, 380);
            Restore(buildings, edge, 3, BuildingModel.HistoryMuseum, 420);
            ref var home = ref buildings.GetSimulationRef(id);
            home.EducationLevel = 1;
            home.ProjectResidentAges(new AgeGroups(481, 1, 0));
            var ages = new int[Enum.GetValues<ResidentAgeGroup>().Length];
            ages[(int)ResidentAgeGroup.Age12To14] = 481;
            home.Pupils = new SchoolDemandV2(ages);
            var coverage = new ServiceCoverageV2();
            coverage.Refresh(buildings);
            Assert.Equal(480, coverage.GetEducationEnrolled(EducationTierV2.MiddleSchool));
            Assert.False(Covered(buildings, id, CoverageV2.Education));
            coverage.Refresh(buildings, unlockPopulation: 499);
            Assert.True(Covered(buildings, id, CoverageV2.Education));
            Restore(buildings, edge, 4, BuildingModel.MiddleSchool, 500);
            coverage.Refresh(buildings);
            Assert.Equal(481, coverage.GetEducationEnrolled(EducationTierV2.MiddleSchool));
            Assert.True(Covered(buildings, id, CoverageV2.Education));
        }

        [Fact]
        public void ModernSchoolOutsideHouseholdProgressionDoesNotGrantAnExtraBonus()
        {
            var buildings = CreateCity(RoadKind.Street, out var edge);
            var id = Restore(buildings, edge, 1, BuildingModel.Apartment, 300);
            Restore(buildings, edge, 2, BuildingModel.ModernHighSchool, 380);
            ref var home = ref buildings.GetSimulationRef(id);
            home.ProjectResidentAges(new AgeGroups(0, 2, 0));
            var coverage = new ServiceCoverageV2();
            coverage.Refresh(buildings);
            Assert.False(Covered(buildings, id, CoverageV2.Education));
            Assert.Equal(0, home.SchoolHappinessBonus);

            Restore(buildings, edge, 3, BuildingModel.PrimarySchool, 220);
            home.EducationLevel = 3;
            home.ProjectResidentAges(new AgeGroups(2, 2, 0));
            var ages = new int[Enum.GetValues<ResidentAgeGroup>().Length];
            ages[(int)ResidentAgeGroup.Age6To11] = ages[(int)ResidentAgeGroup.Age15To17] = 1;
            home.Pupils = new SchoolDemandV2(ages);
            coverage.Refresh(buildings);
            Assert.Equal(1, coverage.GetEducationEnrolled(EducationTierV2.HighSchool));
            Assert.True(Covered(buildings, id, CoverageV2.Education));
            Assert.Equal(0, home.SchoolHappinessBonus);
        }

        [Fact]
        public void AgeSpecificSeatsDoNotExtendModernSchoolBenefitsToMoreHomes()
        {
            var buildings = CreateCity(RoadKind.Street, out var edge);
            Restore(buildings, edge, 1, BuildingModel.ModernPreschool, 200);
            Restore(buildings, edge, 2, BuildingModel.UrbanPrimarySchool, 600);
            var near = Restore(buildings, edge, 3, BuildingModel.Apartment, 220);
            var far = Restore(buildings, edge, 4, BuildingModel.Apartment, 260);
            int capacity = SchoolCatalog.Get(BuildingModel.ModernPreschool).Seats;
            SetPrimaryPupils(near, capacity);
            SetPrimaryPupils(far, 1);

            var coverage = new ServiceCoverageV2();
            coverage.Refresh(buildings);
            Assert.Equal(0, coverage.GetEducationEnrolled(EducationTierV2.Preschool));
            Assert.Equal(capacity + 1, coverage.GetEducationEnrolled(EducationTierV2.Primary));
            Assert.Equal(4, buildings.GetSimulationRef(near).SchoolHappinessBonus);
            Assert.True(Covered(buildings, far, CoverageV2.Education));
            Assert.Equal(0, buildings.GetSimulationRef(far).SchoolHappinessBonus);

            void SetPrimaryPupils(EntityId id, int count)
            {
                ref var home = ref buildings.GetSimulationRef(id);
                home.EducationLevel = 3;
                home.ProjectResidentAges(new AgeGroups(count, 1, 0));
                var ages = new int[Enum.GetValues<ResidentAgeGroup>().Length];
                ages[(int)ResidentAgeGroup.Age6To11] = count;
                home.Pupils = new SchoolDemandV2(ages);
            }
        }

        [Fact]
        public void SchoolForecastCountsPreschoolersRegardlessOfHouseholdEducation()
        {
            var buildings = CreateCity(RoadKind.Street, out var edge);
            Restore(buildings, edge, 1, BuildingModel.DieselPlant, 1000);
            var near = Restore(buildings, edge, 2, BuildingModel.Apartment, 220, residents: 460);
            var far = Restore(buildings, edge, 3, BuildingModel.Apartment, 300, residents: 320);
            var universityAge = Restore(buildings, edge, 4, BuildingModel.Apartment, 205, residents: 30);
            buildings.GetSimulationRef(universityAge).EducationLevel = 2;
            var economy = new CityEconomyV2(buildings);
            var site = new Vec2(200, 490);
            Assert.True(buildings.TryQuoteManualPlacement(BuildingModel.Preschool, site, 0, 1, out var candidate));
            int children = economy.Residents.HousedInAgeGroup(ResidentAgeGroup.Age3To5);
            Assert.Equal(System.Math.Min(120, children), ServiceCoverageV2.ForecastAdditionalResidents(economy, candidate));

            Assert.True(buildings.TryPlaceManual(candidate.Model, site, 0, 1, out _));
            economy.Utilities.RefreshUtilities(economy.Hour);
            economy.Services.Refresh(buildings);
            Assert.False(Covered(buildings, near, CoverageV2.Education));
            Assert.Equal(System.Math.Min(120, children), economy.Services.GetEducationEnrolled(EducationTierV2.Preschool));
            Assert.InRange(economy.Services.GetEducationEnrolled(EducationTierV2.Preschool), 1, 120);
        }

        [Fact]
        public void CivicUpgradeKeepsEntityAndFrontageAndCanUndo()
        {
            var buildings = CreateCity(RoadKind.Street, out _);
            Assert.True(buildings.TryPlaceManual(BuildingModel.Clinic, new Vec2(120, 510), 0, 1, out var clinic));
            var before = buildings.GetSimulationRef(clinic.BuildingId);
            Assert.Equal(CampusIssue.Locked, buildings.QuoteCivicUpgrade(clinic.BuildingId, 1999, out _, out _));
            int money = buildings.Money;
            Assert.True(buildings.TryUpgradeCivic(clinic.BuildingId, 2000, out var undo, out var redo, out var issue),
                issue.ToString());
            var after = buildings.GetSimulationRef(clinic.BuildingId);
            Assert.Equal(BuildingModel.Hospital, after.Model);
            Assert.Equal(before.Access.EdgeId, after.Access.EdgeId);
            Assert.True(after.Width > before.Width);
            Assert.True(buildings.Money < money);
            Assert.True(undo());
            Assert.Equal(BuildingModel.Clinic, buildings.GetSimulationRef(clinic.BuildingId).Model);
            Assert.Equal(money, buildings.Money);
            Assert.True(redo());
            Assert.Equal(BuildingModel.Hospital, buildings.GetSimulationRef(clinic.BuildingId).Model);
        }

        [Fact]
        public void RefreshReusesStorageAcrossManyWideAreaProviders()
        {
            var terrain = new ContinuousHeightmap(513, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var sections = new EntityId[10];
            var start = new Vec3(32, 0, 500);
            var node = roads.AddNode(start);
            for (int i = 0; i < sections.Length; i++)
            {
                var end = start + new Vec3(196, 0, 0);
                var next = roads.AddNode(end);
                sections[i] = roads.AddEdge(node, next, CubicBezier3D.Line(start, end), RoadKind.Avenue);
                (node, start) = (next, end);
            }
            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            for (int i = 1; i <= 50; i++)
            {
                float x = 50 + 36 * i;
                Restore(buildings, sections[(int)((x - 32) / 196)], i,
                    i % 2 == 0 ? BuildingModel.ProvincialPolice : BuildingModel.Clinic, x);
            }
            for (int i = 51; i <= 550; i++)
            {
                float x = 42 + (i - 51) * 3.8f;
                Restore(buildings, sections[(int)((x - 32) / 196)], i, BuildingModel.Apartment, x, residents: 45);
            }
            var coverage = new ServiceCoverageV2();
            for (int i = 0; i < 8; i++) coverage.Refresh(buildings);
            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 5; i++) coverage.Refresh(buildings);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - allocatedBefore);
        }

        private static bool Covered(BuildingManagerV2 buildings, EntityId id, CoverageV2 kind) =>
            (buildings.GetSimulationRef(id).Coverage & kind) == kind;

        private static BuildingManagerV2 CreateCity(RoadKind road, out EntityId edge)
        {
            var terrain = new ContinuousHeightmap(513, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var start = new Vec3(32, 0, 500);
            var end = new Vec3(2020, 0, 500);
            edge = roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), road);
            return new BuildingManagerV2(roads, terrain, 500000);
        }

        private static EntityId Restore(BuildingManagerV2 buildings, EntityId edge, int index, BuildingModel model,
            float x, float offset = 20, ushort residents = 1)
        {
            Assert.True(buildings.Roads.TryGetEdge(edge, out var road));
            var id = new EntityId(index, 1);
            float roadZ = road.Curve.P0.Z;
            var center = new Vec2(x, roadZ + offset);
            var type = BuildingCatalog.Get(model).Type;
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = id, Model = model, Type = type, Width = 4, Depth = offset * 2, Height = 5, Level = 1,
                ResidentCount = type == CellType.Residential ? residents : (ushort)0, Powered = true, NetworkId = 1,
                Position = new Vec3(x, 0, center.Z), Footprint = Obb2D.FromAngle(center, 2, offset, 0),
                Access = new RoadAccessPoint { EdgeId = edge, Distance = x - road.Curve.P0.X, RoadPoint = new Vec3(x, 0, roadZ), Side = 1 }
            });
            return id;
        }
    }
}
