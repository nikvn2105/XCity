using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;
using Xunit.Abstractions;
using XCity.V2;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2EconomyUtilitiesTests
    {
        private readonly ITestOutputHelper _output;

        public V2EconomyUtilitiesTests(ITestOutputHelper output) => _output = output;

        [Fact]
        public void ServiceWarningsOnlyCountOccupiedHomesMissingAnUnlockedService()
        {
            const CoverageV2 all = CoverageV2.Education | CoverageV2.Health | CoverageV2.Police | CoverageV2.Fire;
            var unlocked = CityEconomyV2.UnlockedResidentialServices(int.MaxValue);
            Assert.Equal(all, unlocked);
            var early = CityEconomyV2.UnlockedResidentialServices(0);
            Assert.Equal(BuildingCatalog.UnlockPopulation(BuildingModel.PrimarySchool) == 0, (early & CoverageV2.Education) != 0);
            var home = new BuildingEntity { Type = CellType.Residential, Coverage = CoverageV2.Health | CoverageV2.Fire };
            Assert.Equal(CoverageV2.None, CityEconomyV2.MissingResidentialServices(in home, int.MaxValue));
            home.ResidentCount = 15;
            Assert.Equal(CoverageV2.Education | CoverageV2.Police, CityEconomyV2.MissingResidentialServices(in home, int.MaxValue));
            Assert.Equal(0, CityEconomyV2.ResidentialServiceWarningCount(0, 4, 4));
            Assert.Equal(0, CityEconomyV2.ResidentialServiceWarningCount(45, 5, 1));
            Assert.Equal(1, CityEconomyV2.ResidentialServiceWarningCount(45, 4, 1));
        }

        [Fact]
        public void HappinessBreakdownNamesThePenaltiesChargedToTheHome()
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var economy = new CityEconomyV2(new BuildingManagerV2(new RoadNetworkV2(terrain.WorldSize), terrain, 500000));
            var snapshot = CitySnapshotV2.Capture(economy, MapSpec.Classic);
            snapshot.PeakPopulation = 200;
            economy.RestoreState(snapshot);
            economy.ResidentialTaxRate = TaxRules.DefaultTaxRate + 5;
            var home = new BuildingEntity { Type = CellType.Residential, Model = BuildingModel.Apartment, ResidentCount = 50 };
            int score = economy.HomeHappiness(home, out var penalties);
            Assert.Equal(economy.HomeHappiness(home), score);
            var expected = HomeHappinessPenalty.Education | HomeHappinessPenalty.Healthcare |
                HomeHappinessPenalty.Taxes | HomeHappinessPenalty.Utilities;
            Assert.Equal(expected, penalties & expected);
            Assert.Contains(UiText.HudHealthcareWarning, UiText.HomeHappinessPenalties(penalties));
            home.Powered = home.Watered = home.Sewered = true;
            home.Coverage = CoverageV2.Education | CoverageV2.Health;
            Assert.True(economy.HomeHappiness(home, out penalties) > score);
            Assert.Equal(HomeHappinessPenalty.Taxes, penalties & expected);
        }

        [Theory]
        [InlineData(RoadKind.Street, 0, RoadEditFlags.None, .06f)]
        [InlineData(RoadKind.Street, 2 | RoadProfile.TreesFlag, RoadEditFlags.None, .16f)]
        [InlineData(RoadKind.Street, 4, RoadEditFlags.None, .24f)]
        [InlineData(RoadKind.Avenue, 0, RoadEditFlags.None, .30f)]
        [InlineData(RoadKind.Street, 6, RoadEditFlags.None, .36f)]
        [InlineData(RoadKind.Avenue, 6, RoadEditFlags.None, .44f)]
        [InlineData(RoadKind.OneWay, 0, RoadEditFlags.None, .07f)]
        [InlineData(RoadKind.OneWay, 3 | RoadProfile.TreesFlag, RoadEditFlags.None, .185f)]
        [InlineData(RoadKind.Pedestrian, 0, RoadEditFlags.None, .06f)]
        [InlineData(RoadKind.Pedestrian, RoadProfile.WidePedestrianFlag, RoadEditFlags.None, .10f)]
        [InlineData(RoadKind.Highway, 0, RoadEditFlags.None, .48f)]
        [InlineData(RoadKind.Highway, 6, RoadEditFlags.None, .65f)]
        [InlineData(RoadKind.Highway, 3 | RoadProfile.OneWayHighwayFlag, RoadEditFlags.None, .33f)]
        [InlineData(RoadKind.HighwayRamp, 0, RoadEditFlags.None, .18f)]
        [InlineData(RoadKind.HighwayRamp, 2, RoadEditFlags.None, .28f)]
        [InlineData(RoadKind.Avenue, 0, RoadEditFlags.TramTrack, .45f)]
        public void RoadUpkeepUsesReducedRateForEachProfile(RoadKind kind, byte flags, RoadEditFlags edits, float rate)
        {
            Assert.Equal(rate, RoadProfile.Get(kind, flags, edits).UpkeepPerMeter, 4);
        }

        [Theory]
        [InlineData(BuildingModel.Default, 55)]
        [InlineData(BuildingModel.DieselPlant, 28)]
        [InlineData(BuildingModel.WindPlant, 70)]
        [InlineData(BuildingModel.CoalPlant, 125)]
        [InlineData(BuildingModel.GasPlant, 180)]
        [InlineData(BuildingModel.FusionPlant, 400)]
        public void PowerFacilitiesUseReducedBaseUpkeep(BuildingModel model, int upkeep)
        {
            Assert.Equal(upkeep, BuildingRules.PowerUpkeep(model));
        }

        [Theory]
        [InlineData(BuildingModel.WaterPump, 12)]
        [InlineData(BuildingModel.SewagePlant, 15)]
        [InlineData(BuildingModel.LargeWaterPump, 45)]
        [InlineData(BuildingModel.WastewaterWorks, 40)]
        [InlineData(BuildingModel.Landfill, 10)]
        [InlineData(BuildingModel.Incinerator, 40)]
        [InlineData(BuildingModel.RecyclingCentre, 42)]
        [InlineData(BuildingModel.Clinic, 18)]
        [InlineData(BuildingModel.PolicePost, 10)]
        [InlineData(BuildingModel.FireStationSmall, 12)]
        [InlineData(BuildingModel.Hospital, 110)]
        [InlineData(BuildingModel.PoliceStation, 58)]
        [InlineData(BuildingModel.FireStation, 75)]
        [InlineData(BuildingModel.ProvincialPolice, 130)]
        [InlineData(BuildingModel.ProvincialHospital, 250)]
        [InlineData(BuildingModel.ProvincialFireStation, 170)]
        public void CivicFacilitiesUseReducedBaseUpkeep(BuildingModel model, int upkeep)
        {
            Assert.Equal(upkeep, BuildingCatalog.ServiceUpkeep(model));
        }

        [Fact]
        public void NewCityWithFiveHundredMetersOfStreetsKeepsCashForTwoHundredTicks()
        {
            const int ticks = 200;
            var city = RestoredCityV2.Create(MapSpec.Classic, CityBuildRules.StartingMoney);
            var economy = city.Economy;
            Assert.True(StarterHighwayV2.HasMapGate(city.Roads));
            // Price 500 m of ordinary streets on the mainland, away from the new navigable water.
            float x = city.Terrain.StartPosition.X, z0 = city.Terrain.StartPosition.Z - 250;
            var start = new Vec3(x, city.Terrain.SampleHeight(x, z0), z0);
            foreach (float z in new[] { z0 + 160, z0 + 330, z0 + 500 })
            {
                var end = new Vec3(x, city.Terrain.SampleHeight(x, z), z);
                var request = new RoadBuildRequest
                {
                    Curve = CubicBezier3D.Line(start, end), Kind = RoadKind.Street, Budget = economy.Money
                };
                Assert.True(RoadBuilderV2.QuoteRoad(city.Roads, city.Terrain, request, out var plan), plan.Failure.ToString());
                Assert.All(plan.NewEdgeElevations, mode => Assert.Equal(RoadElevationMode.Ground, mode));
                Assert.True(economy.TryBuildRoad(plan));
                start = end;
            }

            for (int t = 0; t < ticks; t++) economy.Tick();

            Assert.True(economy.Money > 0, $"Cash after {economy.TickCount} ticks: {economy.Money}");
            Assert.Equal(ticks, economy.TickCount);
            Assert.Equal(0, economy.Population);
            // A new city's three lengths are billed at 65% of $0.06/m, rounded up per edge.
            Assert.InRange(economy.Budget.Roads, 21, 23);
            Assert.True(economy.Budget.OperatingNet < 0);
            Assert.Equal(economy.Money, economy.StartingCash + economy.CumulativeOperatingResult - economy.CumulativeCapex);
        }

        private sealed class City
        {
            internal readonly ContinuousHeightmap Terrain = new ContinuousHeightmap(257, 2);
            internal readonly RoadNetworkV2 Roads = new RoadNetworkV2(512);
            internal readonly ZoneStripSystem Zones;
            internal readonly BuildingManagerV2 Buildings;
            internal readonly DistrictManagerV2 Districts = new DistrictManagerV2();
            internal readonly EntityId West, East;
            private readonly bool _wideBank;
            internal City(bool wideBank = false)
            {
                _wideBank = wideBank;
                for (int x = 0; x < 257; x++)
                {
                    // Vary the bank by plant depth. Each intake must reach water from the actual curb.
                    int metres = x * 2;
                    float depth = wideBank ? metres <= 56 ? 24 : 36 :
                        metres <= 54 ? 12 : metres <= 100 ? 16 : 36;
                    float shore = 80 + RoadProfile.Get(RoadKind.Street).HalfWidth + 2 + depth;
                    // Level the wide bank so grading a 32 m hall does not steepen its neighbour.
                    for (int z = 0; z < 257; z++)
                    {
                        float height = (shore - z * 2) * .015f + Math.Max(0, 60 - z * 2) * .05f;
                        Terrain.SetHeight(x * 257 + z, wideBank ? Math.Min(height, .7f) : height);
                    }
                }
                var middle = Roads.AddNode(new Vec3(220, .6f, 80));
                West = Link(Roads.AddNode(new Vec3(20, .6f, 80)), middle);
                East = Link(middle, Roads.AddNode(new Vec3(440, .6f, 80)));
                Zones = new ZoneStripSystem(Roads, Terrain);
                Buildings = new BuildingManagerV2(Roads, Terrain, 3_000_000, Zones, Districts) { BypassPollutionSeparation = true };
            }

            internal EntityId Link(EntityId start, EntityId end, RoadKind kind = RoadKind.Street)
            {
                Roads.TryGetNode(start, out var a); Roads.TryGetNode(end, out var b);
                return Roads.AddEdge(start, end, CubicBezier3D.Line(a.Position, b.Position), kind);
            }

            internal EntityId Place(BuildingModel model, float x, float z)
            {
                if (!_wideBank && model == BuildingModel.LargeWaterPump)
                {
                    float bank = 80 + RoadProfile.Get(RoadKind.Street).HalfWidth + 2 + 24;
                    for (int i = 58; i <= 82; i++)
                        for (int j = 0; j < 257; j++)
                            Terrain.SetHeight(i * 257 + j, (bank - j * 2) * .015f + Math.Max(0, 60 - j * 2) * .05f);
                }
                Assert.True(Buildings.TryPlaceManual(model, new Vec2(x, z), 0, 1, out var command), $"{model} at ({x}, {z})");
                return command.BuildingId;
            }

            internal void PlaceWaterWorks()
            {
                Place(BuildingModel.LargeWaterPump, _wideBank ? 40 : 145, 100);
                Place(BuildingModel.WastewaterWorks, _wideBank ? 83 : 195, 106);
            }
        }

        [Fact]
        public void MixedUsePodiumAddsJobsToTheCityLaborMarket()
        {
            var map = new City();
            map.PlaceWaterWorks();
            map.Place(BuildingModel.GasPlant, 245, 68);
            var economy = new CityEconomyV2(map.Buildings, map.Districts);
            economy.Tick();
            int initialJobs = economy.Jobs;
            var home = map.Place(BuildingModel.VnMidriseCondo, 347, 68);
            economy.Tick();
            Assert.True(economy.Assignments.TryGetCapacity(home, out int jobs, out _, out _));
            Assert.Equal(16, jobs);
            Assert.Equal(initialJobs + 16, economy.Jobs);
        }

        [Fact]
        public void ReloadKeepsSchoolAndWorkAssignmentsOfMixedUseHousing()
        {
            var map = new City();
            map.PlaceWaterWorks();
            map.Place(BuildingModel.GasPlant, 245, 68);
            var school = map.Place(BuildingModel.PrimarySchool, 100, 70);
            var homeId = map.Place(BuildingModel.VnMidriseCondo, 347, 68);
            map.Buildings.GetSimulationRef(homeId).ResidentCount = 280;
            var economy = new CityEconomyV2(map.Buildings, map.Districts);
            economy.Tick();
            Assert.True(map.Buildings.TryGet(homeId, out var home));
            Assert.True(home.Powered && home.Watered && home.Sewered && !home.DirtyWater);
            Assert.InRange(economy.UnemploymentPercent, 1, 99);
            Assert.True(ServiceCatalog.Jobs(UtilitiesV2.Facts(home)) > 0);

            var saved = CitySnapshotV2.Capture(economy, MapSpec.Classic);
            UnityJsonSaveTests.LikeJsonUtility(saved);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var restored));
            Assert.Equal(economy.UnemploymentPercent, restored.Economy.UnemploymentPercent);
            Assert.Equal(economy.Assignments.LaborForce, restored.Economy.Assignments.LaborForce);
            Assert.Equal(economy.Assignments.Employed, restored.Economy.Assignments.Employed);
            Assert.True(economy.Assignments.StaffedJobs(homeId) > 0);
            Assert.NotEmpty(saved.ResidentAssignments);
            Assert.True(economy.Assignments.Enrollment(school) > 0);
            Assert.Equal(economy.Assignments.Enrollment(school), restored.Economy.Assignments.Enrollment(school));
            var ids = new List<long>();
            economy.Residents.CopyResidentIds(ids);
            foreach (long id in ids)
            {
                Assert.True(economy.Assignments.TryGetResident(id, out var before));
                Assert.True(restored.Economy.Assignments.TryGetResident(id, out var after));
                Assert.Equal(before, after);
                Assert.True(economy.Residents.TryGetResident(id, out var person));
                Assert.True(economy.Residents.TryGetHousehold(person.HouseholdId, out var originalHousehold));
                Assert.True(restored.Economy.Residents.TryGetHousehold(person.HouseholdId, out var restoredHousehold));
                Assert.Equal(originalHousehold.Income, restoredHousehold.Income);
            }
        }

        private static void RestoreUtilityConsumer(City city, EntityId id, float x)
        {
            var center = new Vec2(x, 61);
            city.Buildings.RestoreBuilding(new BuildingEntity
            {
                Id = id, Model = BuildingModel.VnIndustrialComplex, Type = CellType.Industrial, Level = 1,
                Width = 16, Depth = 16, Height = 8, Position = new Vec3(x, 2, 61),
                Footprint = Obb2D.FromAngle(center, 8, 8, 0),
                Access = new RoadAccessPoint { EdgeId = city.East, RoadPoint = new Vec3(x, .6f, 76), Side = 1 }
            });
        }

        [Fact]
        public void ServiceFeesOnlyBillDeliveredLoadsAndRespectZeroAndMaximumRates()
        {
            var city = new City();
            RestoreUtilityConsumer(city, new EntityId(1, 1), 330);
            var economy = new CityEconomyV2(city.Buildings);
            economy.Tick();
            Assert.True(economy.Utilities.PowerDemandKw > 0 && economy.Utilities.WaterDemandM3h > 0);
            Assert.Equal(0, economy.Budget.PowerFeeIncome);
            Assert.Equal(0, economy.Budget.WaterFeeIncome);
            Assert.Equal(0, economy.Budget.UtilityExportIncome);
            Assert.Equal(0, economy.Budget.GovernmentSubsidy);

            city.Place(BuildingModel.GasPlant, 245, 68);
            city.PlaceWaterWorks();
            economy.Tick();
            var standard = economy.Budget;
            Assert.True(standard.PowerFeeIncome > 0 && standard.WaterFeeIncome > 0);
            economy.SetPowerFeePercent(0);
            economy.SetWaterFeePercent(500);
            economy.Tick();
            Assert.Equal(0, economy.Budget.PowerFeeIncome);
            Assert.Equal(200, economy.WaterFeePercent);
            Assert.True(economy.Budget.WaterFeeIncome >= standard.WaterFeeIncome);
            Assert.True(economy.Budget.WaterFeeIncome <= economy.Budget.WaterAndSewage * 85 / 100);
            Assert.Equal(0, economy.Budget.UtilityExportIncome); // no outside connection
        }

        [Fact]
        public void ExportsRequireConnectedSurplusAndSubsidyEndsWhenTheCityMatures()
        {
            var c = new City();
            c.Place(BuildingModel.DieselPlant, 30, 70);
            c.Place(BuildingModel.WaterPump, 45, 93.9f);
            c.Place(BuildingModel.SewagePlant, 71, 95.9f);
            var home = c.Place(BuildingModel.RowHouse, 180, 72);
            c.Buildings.GetSimulationRef(home).ResidentCount = 10;
            var economy = new CityEconomyV2(c.Buildings);
            var gate = c.Roads.AddNode(new Vec3(8, .6f, 80), isMapGate: true);
            economy.Tick();
            Assert.Equal(0, economy.Budget.UtilityExportIncome);
            Assert.True(economy.Budget.GovernmentSubsidy > 0);
            Assert.True(c.Roads.TryGetEdge(c.West, out var west));
            c.Link(gate, west.StartNode, RoadKind.Highway);
            economy.SetPowerFeePercent(200);
            economy.SetWaterFeePercent(200);
            economy.Tick();
            Assert.True(economy.Budget.UtilityExportIncome > 0);
            Assert.True(economy.Budget.PowerFeeIncome + economy.Budget.WaterFeeIncome + economy.Budget.UtilityExportIncome <=
                economy.Budget.Power + economy.Budget.WaterAndSewage);

            var snapshot = CitySnapshotV2.Capture(economy, MapSpec.Classic);
            snapshot.TickCount = GameClock.TicksPerDay * 7;
            economy.RestoreState(snapshot);
            economy.Tick();
            Assert.Equal(0, economy.Budget.GovernmentSubsidy);
        }

        [Theory]
        [InlineData(BuildingModel.WaterPump, 45, 93.9f)]
        [InlineData(BuildingModel.SewagePlant, 71, 95.9f)]
        public void SmallWaterFacilitiesCanAddOneCompactModule(BuildingModel model, float x, float z)
        {
            var city = new City();
            var id = city.Place(model, x, z);
            Assert.True(city.Buildings.InstallUtilityModule(id));
            Assert.False(city.Buildings.InstallUtilityModule(id));
            ref var facility = ref city.Buildings.GetSimulationRef(id);
            Assert.Equal(1350, UtilityCatalog.Capacity(UtilitiesV2.Facts(facility)));
        }

        [Fact]
        public void ConnectedGateImportsOnlyTheUtilityShortfallAndAddsExpenses()
        {
            var city = new City();
            var home = city.Place(BuildingModel.RowHouse, 180, 72);
            city.Buildings.GetSimulationRef(home).ResidentCount = 12;
            var economy = new CityEconomyV2(city.Buildings);
            var gate = city.Roads.AddNode(new Vec3(8, .6f, 80), isMapGate: true);
            economy.Tick();
            Assert.Equal(0, economy.Utilities.ImportedPowerKw);
            Assert.False(city.Buildings.GetSimulationRef(home).Powered);

            Assert.True(city.Roads.TryGetEdge(city.West, out var road));
            city.Link(gate, road.StartNode, RoadKind.Highway);
            economy.Tick();
            ref var resident = ref city.Buildings.GetSimulationRef(home);
            Assert.True(resident.Powered && resident.Watered && resident.Sewered);
            Assert.InRange(economy.Utilities.ImportedPowerKw, 1, UtilitiesV2.OutsidePowerLimitKw);
            Assert.InRange(economy.Utilities.ImportedWaterM3h, 1, UtilitiesV2.OutsideWaterLimitM3h);
            Assert.InRange(economy.Utilities.ExportedSewageM3h, 1, UtilitiesV2.OutsideWaterLimitM3h);
            Assert.Equal(economy.Utilities.OutsidePowerCost, economy.Budget.Power);
            Assert.Equal(economy.Utilities.OutsideWaterCost, economy.Budget.WaterAndSewage);

            city.Place(BuildingModel.DieselPlant, 30, 70);
            city.Place(BuildingModel.WaterPump, 45, 93.9f);
            city.Place(BuildingModel.SewagePlant, 71, 95.9f);
            economy.Tick();
            Assert.True(city.Buildings.GetSimulationRef(home).Watered);
            Assert.Equal(0, economy.Utilities.ImportedPowerKw);
            Assert.Equal(0, economy.Utilities.ImportedWaterM3h);
            Assert.Equal(0, economy.Utilities.ExportedSewageM3h);
        }

        [Fact]
        public void ParkingVisitsAreCappedAndSettledOnce()
        {
            var city = new City();
            var economy = new CityEconomyV2(city.Buildings);
            for (int i = 0; i < 100; i++) economy.RecordMunicipalParkingVisit();
            economy.Tick();
            Assert.Equal(50, economy.Budget.ParkingIncome);
            Assert.Equal(50, economy.Budget.Income);
            Assert.Equal(50 - economy.Budget.Spending, economy.Budget.Net);
            economy.Tick();
            Assert.Equal(0, economy.Budget.ParkingIncome);
        }

        [Theory]
        [InlineData(15)]
        [InlineData(30)]
        public void StarterTownWithActiveUtilitiesEarnsOperatingProfitWithoutSubsidy(int homes)
        {
            var c = new City();
            c.Place(BuildingModel.DieselPlant, 30, 70);
            c.Place(BuildingModel.WaterPump, 45, 93.9f);
            c.Place(BuildingModel.SewagePlant, 71, 95.9f);
            c.Place(BuildingModel.Market, 369, 92);
            c.Place(BuildingModel.VnMechanicalPlant, 393, 70);
            c.Place(BuildingModel.Clinic, 115, 91);
            c.Place(BuildingModel.PrimarySchool, 167, 94);
            c.Place(BuildingModel.Clinic, 267, 96);
            c.Place(BuildingModel.PrimarySchool, 315, 96);
            var district = c.Districts.CreateDistrict("Starter homes", 1,
                Rectangle(68, 57, 365, 75), (uint)(DistrictPolicyFlags.GreenConservation | DistrictPolicyFlags.HighRiseBan));
            Assert.True(c.Districts.SetSpecialization(district, DistrictSpecialization.EcoUrban));
            for (int i = 0; i < homes; i++)
            {
                float x = 90 + i * 9f;
                var center = new Vec2(x, 68);
                c.Buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = new EntityId(100 + i, 1), Model = BuildingModel.RowHouse, Type = CellType.Residential,
                    Level = 1, ResidentCount = 10, Width = 4, Depth = 8, Height = 5,
                    Position = new Vec3(x, 2, 68), Footprint = Obb2D.FromAngle(center, 2, 4, 0),
                    Access = new RoadAccessPoint { EdgeId = x < 220 ? c.West : c.East, RoadPoint = new Vec3(x, .6f, 76), Side = 1 }
                });
            }

            var economy = new CityEconomyV2(c.Buildings, seed: 42);
            economy.SetTaxRate(TaxZone.Residential, 5);
            long feeIncome = 0, utilityUpkeep = 0;
            int lowestNet = int.MaxValue;
            for (int t = 0; t < GameClock.TicksPerDay; t++)
            {
                economy.Tick();
                var budget = economy.Budget;
                Assert.True(budget.OperatingNet > budget.GovernmentSubsidy,
                    $"tick {t}, pop {economy.Population}, net {budget.OperatingNet}, subsidy {budget.GovernmentSubsidy}");
                lowestNet = Math.Min(lowestNet, budget.OperatingNet - budget.GovernmentSubsidy);
                feeIncome += budget.PowerFeeIncome + budget.WaterFeeIncome;
                utilityUpkeep += budget.Power + budget.WaterAndSewage;
            }
            int coverage = (int)(100 * feeIncome / utilityUpkeep);
            _output.WriteLine($"Starting residents {homes * 10}; final residents {economy.Population}; " +
                $"minimum operating net without subsidy {lowestNet}; utility upkeep recovered {coverage}%.");
            Assert.InRange(economy.Population, homes * 10 - 10, homes * 10 + 10);
            Assert.InRange(coverage, 60, 80);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void GlobalConservationReducesDemandOutsideDistrictAndDoesNotStack(bool districtConservation)
        {
            var city = new City();
            var economy = new CityEconomyV2(city.Buildings);
            RestoreUtilityConsumer(city, new EntityId(1, 1), 280);
            RestoreUtilityConsumer(city, new EntityId(2, 1), 360);
            economy.StepTick();
            long unitPower = economy.Utilities.PowerDemandKw / 2;
            long unitWater = economy.Utilities.WaterDemandM3h / 2;
            Assert.True(unitPower > 0 && unitWater > 0);
            if (districtConservation)
                Assert.True(city.Districts.CreateDistrict("District", 1,
                    new[] { new Vec2(260, 43), new Vec2(300, 43), new Vec2(300, 75), new Vec2(260, 75) },
                    (uint)DistrictPolicyFlags.GreenConservation).IsValid);

            economy.GlobalPolicies = CityPolicy.GreenConservation;
            economy.StepTick();
            Assert.Equal(2 * ((unitPower * 85 + 50) / 100), economy.Utilities.PowerDemandKw);
            Assert.Equal(2 * ((unitWater * 85 + 50) / 100), economy.Utilities.WaterDemandM3h);
        }

        [Fact]
        public void HeatwaveConsumesPowerAndWaterCapacityWithoutDoubleCountingDemand()
        {
            var city = new City();
            var consumer = new EntityId(1, 1);
            RestoreUtilityConsumer(city, consumer, 330);
            var generator = city.Place(BuildingModel.GasPlant, 245, 68);
            var pump = city.Place(BuildingModel.LargeWaterPump, 145, 111.9f);
            city.Buildings.GetSimulationRef(generator).UtilityOutput = 10; // 1000 kW
            city.Buildings.GetSimulationRef(pump).UtilityOutput = 4; // 96 m³/h
            var economy = new CityEconomyV2(city.Buildings);
            economy.StepTick();
            Assert.True(city.Buildings.GetSimulationRef(consumer).Powered);
            Assert.True(city.Buildings.GetSimulationRef(consumer).Watered);
            long baselinePower = economy.Utilities.PowerDemandKw;
            long baselineWater = economy.Utilities.WaterDemandM3h;
            Assert.True(baselinePower <= economy.Utilities.PowerCapacityKw);
            Assert.True(baselineWater <= economy.Utilities.WaterCapacityM3h);

            economy.Events.TriggerEvent(CityEventKind.Heatwave, 2);
            economy.StepTick();
            Assert.False(city.Buildings.GetSimulationRef(consumer).Powered);
            Assert.False(city.Buildings.GetSimulationRef(consumer).Watered);
            Assert.True(economy.Utilities.PowerDemandKw > economy.Utilities.PowerCapacityKw);
            Assert.True(economy.Utilities.WaterDemandM3h > economy.Utilities.WaterCapacityM3h);
            Assert.InRange(economy.Utilities.PowerDemandKw, (long)Math.Ceiling(baselinePower * 1.25), (long)Math.Ceiling(baselinePower * 1.25) + 1);
            Assert.Equal((long)Math.Ceiling(baselineWater * 1.25), economy.Utilities.WaterDemandM3h);
            Assert.Equal(economy.Utilities.PowerDemandKw, economy.EffectivePowerDemandKw);
            Assert.Equal(economy.Utilities.WaterDemandM3h, economy.EffectiveWaterDemandM3h);
        }

        [Fact]
        public void WorkersWithoutAnyJobsAreFullyUnemployedInTickAndAfterRestore()
        {
            var city = new City();
            var home = city.Place(BuildingModel.RowHouse, 100, 72);
            city.Buildings.GetSimulationRef(home).ResidentCount = 10;
            var economy = new CityEconomyV2(city.Buildings);
            economy.StepTick();
            Assert.True(economy.Workers > 0);

            var snapshot = CitySnapshotV2.Capture(economy, MapSpec.Classic);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Equal((100, 100), (economy.UnemploymentPercent, restored.Economy.UnemploymentPercent));
        }

        [Fact]
        public void TenEmptyFrontagesReportPowerThenWaterAndSewage()
        {
            var c = new City();
            var economy = new CityEconomyV2(c.Buildings);
            for (ushort col = 12; col < 22; col++)
            {
                c.Zones.SyncWithRoadNetwork();
                Assert.True(c.Zones.TryGetSlot(c.West, -1, col, 0, out var slot));
                Assert.True(c.Zones.TryAssignZone(slot.Id, ZoneCategory.Residential, ZoneDensity.Low));
            }
            economy.Tick();
            Assert.Equal(0, economy.Population);
            Assert.Equal(0, economy.Utilities.UnpoweredZones);
            Assert.Equal(10, economy.WaitingZones(ZoneGrowthReason.NoPower));

            c.Place(BuildingModel.GasPlant, 245, 68);
            economy.RefreshZoneGrowthReport(refreshUtilities: true);
            Assert.Equal(0, economy.WaitingZones(ZoneGrowthReason.NoPower));
            Assert.Equal(10, economy.WaitingZones(ZoneGrowthReason.NoWater));

            c.Place(BuildingModel.LargeWaterPump, 141, 109.9f);
            economy.RefreshZoneGrowthReport(refreshUtilities: true);
            Assert.Equal(10, economy.WaitingZones(ZoneGrowthReason.NoSewage));
            for (int i = 0; i < 2048; i++) economy.RefreshZoneGrowthReport();
            long baseline = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 256; i++) economy.RefreshZoneGrowthReport();
            Assert.Equal(baseline, GC.GetAllocatedBytesForCurrentThread());
        }

        [Fact]
        public void UnpoweredNetworkDoesNotBlockGrowthOnServedRoad()
        {
            var c = new City();
            var remote = c.Link(c.Roads.AddNode(new Vec3(20, 2, 35)), c.Roads.AddNode(new Vec3(200, 2, 35)));
            var disconnected = c.Place(BuildingModel.RowHouse, 90, 33);
            c.PlaceWaterWorks();
            c.Place(BuildingModel.GasPlant, 245, 68);
            c.Zones.FillEdgeSide(c.East, 1, ZoneCategory.Residential, ZoneDensity.Low);
            c.Zones.FillEdgeSide(remote, 1, ZoneCategory.Residential, ZoneDensity.Low);
            var economy = new CityEconomyV2(c.Buildings, seed: 42);
            var ids = new System.Collections.Generic.List<EntityId>();
            int last = 0;
            for (int tick = 1; tick <= 161; tick++)
            {
                economy.Tick();
                c.Buildings.CopyIds(ids);
                int grown = 0;
                foreach (var id in ids)
                {
                    ref var b = ref c.Buildings.GetSimulationRef(id);
                    if (!b.OwnerParcel.IsValid) continue;
                    Assert.Equal(c.East, b.Access.EdgeId);
                    grown++;
                }
                Assert.InRange(grown - last, 0,
                    (tick - 1) % CityEconomyV2.GrowthInterval == 0 ? CityEconomyV2.MaxPlacementsPerGrowth : 0);
                last = grown;
            }
            Assert.True(last > 0);
            Assert.False(c.Buildings.GetSimulationRef(disconnected).Powered);
            Assert.True(economy.WaitingZones(ZoneGrowthReason.NoPower) > 0);
        }

        [Fact]
        public void HourlyLoadsWindAndSeparateUtilityNetworks()
        {
            var c = new City();
            var far = c.Link(c.Roads.AddNode(new Vec3(20, 2, 35)), c.Roads.AddNode(new Vec3(200, 2, 35)));
            var pump = c.Place(BuildingModel.WaterPump, 35, 93.9f);
            float windZ = 80 - RoadProfile.Get(RoadKind.Street).HalfWidth - 9;
            var generator = c.Place(BuildingModel.WindPlant, 55, windZ);
            var home = c.Place(BuildingModel.Apartment, 80, 71);
            c.Buildings.GetSimulationRef(home).ResidentCount = 120;
            var disconnected = c.Place(BuildingModel.RowHouse, 90, 33);
            var fields = new ScalarFieldsV2();
            var utilities = new UtilitiesV2(c.Buildings, fields);
            utilities.RefreshUtilities(3);
            long night = utilities.PowerDemandKw, nightWater = utilities.WaterDemandM3h, baseWind = utilities.PowerCapacityKw;
            utilities.RefreshUtilities(19);
            Assert.True(utilities.PowerDemandKw > night);
            Assert.True(utilities.WaterDemandM3h > nightWater);
            Assert.Equal(900, utilities.WaterCapacityM3h);
            Assert.Equal(0, UtilityCatalog.WaterDemandM3h(UtilitiesV2.Facts(c.Buildings.GetSimulationRef(pump)), 19));
            Assert.True(c.Buildings.GetSimulationRef(home).Powered);
            Assert.False(c.Buildings.GetSimulationRef(disconnected).Powered);
            Assert.False(c.Buildings.GetSimulationRef(disconnected).Watered);
            c.Roads.TryGetEdge(c.West, out var road);
            c.Roads.TryGetEdge(far, out var remote);
            c.Link(road.StartNode, remote.StartNode, RoadKind.Highway);
            utilities.RefreshUtilities(19);
            Assert.NotEqual(c.Buildings.GetSimulationRef(home).NetworkId, c.Buildings.GetSimulationRef(disconnected).NetworkId);
            int windRow = (int)(windZ / c.Terrain.VertexSpacing);
            c.Terrain.SetHeight(27 * c.Terrain.VertexResolution + windRow, 20);
            c.Terrain.SetHeight(28 * c.Terrain.VertexResolution + windRow + 1, 20);
            utilities.RefreshUtilities(19);
            Assert.True(utilities.PowerCapacityKw > baseWind);
            for (int hour = 0; hour < 24; hour++)
            {
                Assert.Equal(UtilityCatalog.HourlyPowerPercent(CellType.Residential, hour), UtilitiesV2.HourlyPowerPercent(CellType.Residential, hour));
                Assert.Equal(UtilityCatalog.HourlyWaterPercent(CellType.Residential, hour), UtilitiesV2.HourlyWaterPercent(CellType.Residential, hour));
            }
            _ = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 256; i++) utilities.RefreshUtilities(i % 24);
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 512; i++) utilities.RefreshUtilities(i % 24);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - start);
            Assert.True(generator.IsValid);
        }

        [Fact]
        public void PowerShedsBusinessThenHomesThenServicesBeforeWaterWorks()
        {
            var c = new City();
            var plant = c.Place(BuildingModel.DieselPlant, 30, 70);
            var pump = c.Place(BuildingModel.WaterPump, 45, 93.9f);
            var school = c.Place(BuildingModel.PrimarySchool, 160, 70);
            var house = c.Place(BuildingModel.Apartment, 84, 70);
            var factory = c.Place(BuildingModel.Factory, 106, 70);
            c.Buildings.GetSimulationRef(house).ResidentCount = 120;
            var utilities = new UtilitiesV2(c.Buildings, new ScalarFieldsV2());
            var ids = new[] { pump, school, house, factory };
            int total = 0;
            for (int n = 0; n < ids.Length; n++)
                total += UtilityCatalog.PowerDemandKw(UtilitiesV2.Facts(c.Buildings.GetSimulationRef(ids[n])), 12);
            for (int served = ids.Length; served >= 1; served--)
            {
                int output = (total * 100 + BuildingRules.PowerPlantCapacity - 1) / BuildingRules.PowerPlantCapacity;
                c.Buildings.GetSimulationRef(plant).UtilityOutput = (byte)output;
                utilities.RefreshUtilities(12);
                for (int i = 0; i < ids.Length; i++) Assert.Equal(i < served, c.Buildings.GetSimulationRef(ids[i]).Powered);
                total -= UtilityCatalog.PowerDemandKw(UtilitiesV2.Facts(c.Buildings.GetSimulationRef(ids[served - 1])), 12);
            }
        }

        [Fact]
        public async Task TrafficLoadsThroughStreetAndRejectsStaleSnapshot()
        {
            var c = new City();
            c.Place(BuildingModel.Apartment, 110, 70);
            c.Place(BuildingModel.Factory, 340, 70);
            c.Place(BuildingModel.Market, 368, 70);
            var traffic = new TrafficCalculationV2(c.Buildings);
            int version = c.Roads.Version;
            traffic.Compute();
            c.Roads.TryGetEdge(c.East, out var edge);
            Assert.True(edge.TrafficLoad > 0);
            Assert.True(traffic.TripsPerTick > 0);
            Assert.Equal(version, c.Roads.Version);
            Assert.True(await traffic.ComputeAsync());
            Task<bool> stale;
            lock (c.Roads.TrafficSync)
            {
                stale = traffic.ComputeAsync();
                c.Roads.RemoveEdge(c.East);
            }
            Assert.False(await stale);
        }

        [Fact]
        public void UpgradingLoadedFrontageImprovesFlowAndRelievesOnlyItsHomes()
        {
            var city = new City();
            var homeId = city.Place(BuildingModel.Apartment, 110, 70);
            var quietHomeId = city.Place(BuildingModel.RowHouse, 320, 70);
            city.Place(BuildingModel.Market, 250, 70);
            city.Buildings.GetSimulationRef(homeId).ResidentCount = 512;
            city.Buildings.GetSimulationRef(quietHomeId).ResidentCount = 4;
            var economy = new CityEconomyV2(city.Buildings);
            economy.Traffic.Compute();
            var home = city.Buildings.GetSimulationRef(homeId);
            var quietHome = city.Buildings.GetSimulationRef(quietHomeId);
            Assert.Equal(city.West, home.Access.EdgeId);
            Assert.Equal(city.East, quietHome.Access.EdgeId);

            Assert.True(city.Roads.TryGetEdge(city.West, out var before));
            float trips = economy.Traffic.TripsPerTick;
            int flow = economy.EffectiveTrafficFlowPercent;
            int trafficPenalty = economy.HomeTrafficHappinessDelta(in home);
            int quietTraffic = economy.HomeTrafficHappinessDelta(in quietHome);
            economy.HomeHappiness(home, out var warnings);
            Assert.True(trafficPenalty < 0);
            Assert.True((warnings & HomeHappinessPenalty.Traffic) != 0);
            Assert.Equal(2, quietTraffic);

            Assert.True(economy.TryEditRoad(city.West, RoadKind.Avenue, RoadEditFlags.None, out var undo, out var failure),
                failure.ToString());
            economy.Traffic.Compute();
            Assert.True(city.Roads.TryGetEdge(city.West, out var upgraded));
            Assert.Equal(trips, economy.Traffic.TripsPerTick);
            Assert.True(upgraded.TrafficLoad < before.TrafficLoad);
            Assert.True(TrafficCalculationV2.DelayRatio(upgraded.TrafficLoad) < TrafficCalculationV2.DelayRatio(before.TrafficLoad));
            Assert.True(economy.EffectiveTrafficFlowPercent > flow);
            Assert.True(economy.HomeTrafficHappinessDelta(in home) > trafficPenalty);
            Assert.Equal(quietTraffic, economy.HomeTrafficHappinessDelta(in quietHome));

            Assert.True(undo());
            economy.Traffic.Compute();
            Assert.Equal(flow, economy.EffectiveTrafficFlowPercent);
            Assert.Equal(trafficPenalty, economy.HomeTrafficHappinessDelta(in home));
        }

        [Fact]
        public void ReversingOneWayChangesSimulatedTripsAndUndoRestoresThem()
        {
            var c = new City();
            c.Place(BuildingModel.Apartment, 110, 70);
            c.Place(BuildingModel.Factory, 340, 70);
            var traffic = new TrafficCalculationV2(c.Buildings);
            Assert.True(RoadBuilderV2.TryEditEdge(c.Roads, c.East, RoadKind.OneWay, RoadEditFlags.None, out _, out _));
            traffic.Compute();
            float initial = traffic.TripsPerTick;
            Assert.True(initial > 0);
            Assert.True(RoadBuilderV2.TryEditEdge(c.Roads, c.East, RoadKind.OneWay, RoadEditFlags.ReverseOneWay, out var change, out _));
            traffic.Compute();
            Assert.Equal(0, traffic.TripsPerTick);
            Assert.True(change.Undo());
            traffic.Compute();
            Assert.Equal(initial, traffic.TripsPerTick);
        }

        [Fact]
        public void LandValueInterpolatesAndDistrictCacheFollowsBoundary()
        {
            var c = new City();
            var house = c.Place(BuildingModel.RowHouse, 82, 70);
            c.Place(BuildingModel.SmallPark, 95, 65);
            var district = c.Districts.CreateDistrict("Local", 0, Rectangle(64, 48, 98, 79));
            var economy = new CityEconomyV2(c.Buildings, c.Districts);
            economy.Tick();
            Assert.Equal(district, c.Buildings.GetSimulationRef(house).DistrictId);
            Assert.True(c.Districts.UpdateBoundary(district, Rectangle(101, 60, 150, 79)));
            economy.Tick();
            Assert.False(c.Buildings.GetSimulationRef(house).DistrictId.IsValid);
            var field = economy.Fields;
            float a = field.SampleLandValue(new Vec2(72, 56)), b = field.SampleLandValue(new Vec2(88, 56));
            Assert.NotEqual(a, b);
            Assert.Equal((a + b) / 2, field.SampleLandValue(new Vec2(80, 56)), 4);
        }

        [Fact]
        public void WaterShortageShedsBusinessesBeforeHomesAndSchool()
        {
            var c = new City();
            c.Place(BuildingModel.GasPlant, 245, 68);
            var pump = c.Place(BuildingModel.WaterPump, 42, 93.9f);
            var school = c.Place(BuildingModel.PrimarySchool, 160, 70);
            var house = c.Place(BuildingModel.Apartment, 84, 70);
            var business = c.Place(BuildingModel.Factory, 106, 70);
            c.Buildings.GetSimulationRef(house).ResidentCount = 260;
            var u = new UtilitiesV2(c.Buildings, new ScalarFieldsV2());
            c.Buildings.GetSimulationRef(pump).UtilityOutput = 2;
            u.RefreshUtilities(12, waterDemandMultiplier: 1.2f);
            Assert.Equal(18, u.WaterCapacityM3h);
            Assert.True(c.Buildings.GetSimulationRef(pump).Watered);
            Assert.True(c.Buildings.GetSimulationRef(school).Watered);
            Assert.True(c.Buildings.GetSimulationRef(house).Watered);
            Assert.False(c.Buildings.GetSimulationRef(business).Watered);
            c.Buildings.GetSimulationRef(pump).UtilityOutput = 1;
            u.RefreshUtilities(12, waterDemandMultiplier: 1.2f);
            Assert.True(c.Buildings.GetSimulationRef(school).Watered);
            Assert.False(c.Buildings.GetSimulationRef(house).Watered);
            Assert.False(c.Buildings.GetSimulationRef(business).Watered);
        }

        [Fact]
        public void DirtyWaterFollowsPollutionIntoTheConnectedNetwork()
        {
            var c = new City();
            c.Place(BuildingModel.GasPlant, 245, 68);
            var pump = c.Place(BuildingModel.WaterPump, 66, 97.9f);
            var house = c.Place(BuildingModel.RowHouse, 101, 72);
            c.Place(BuildingModel.Factory, 45, 72);
            c.Place(BuildingModel.Factory, 64, 72);
            c.Place(BuildingModel.Factory, 84, 72);
            // Add a pond within the runoff radius of the deeper industrial lots.
            for (int x = 16; x <= 48; x++)
                for (int z = 22; z <= 25; z++) c.Terrain.SetHeight(x * c.Terrain.VertexResolution + z, -1);
            var fields = new ScalarFieldsV2();
            fields.RefreshPollution(c.Roads,c.Buildings);
            var utilities = new UtilitiesV2(c.Buildings,fields);
            utilities.RefreshUtilities(12);
            Assert.True(c.Buildings.GetSimulationRef(pump).DirtyWater);
            Assert.True(c.Buildings.GetSimulationRef(house).DirtyWater);
            Assert.True(c.Buildings.GetSimulationRef(house).Watered);
        }

        [Fact]
        public void ClusteredTrafficDoesNotConnectSeparateRoadsInTheSameCell()
        {
            var c = new City();
            c.Place(BuildingModel.RowHouse, 110, 70);
            var separate = c.Link(c.Roads.AddNode(new Vec3(20, 2, 48)), c.Roads.AddNode(new Vec3(220, 2, 48)));
            c.Place(BuildingModel.Market, 110, 42);
            c.Roads.Execute(network =>
            {
                for (int i = 0; i < 2001; i++) network.AddNode(new Vec3(300 + i%20, 2, 32 + i/20));
            });
            new TrafficCalculationV2(c.Buildings).Compute();
            c.Roads.TryGetEdge(separate,out var edge);
            Assert.Equal(0,edge.TrafficLoad);
        }

        [Fact]
        public void StableTicksReuseBuffersAcrossHourlyAndTrafficRefreshes()
        {
            var c = new City();
            c.PlaceWaterWorks();
            c.Place(BuildingModel.GasPlant, 245, 68);
            c.Place(BuildingModel.Clinic, 82, 70);
            c.Place(BuildingModel.Apartment, 104, 70);
            c.Place(BuildingModel.Factory, 282, 70);
            var economy = new CityEconomyV2(c.Buildings);
            _ = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 400; i++) economy.StepTick();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 240; i++) economy.StepTick();
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        [Fact]
        public void DistrictTaxPolicyAndConstructionUndoReconcileCash()
        {
            var c = new City();
            c.PlaceWaterWorks();
            c.Place(BuildingModel.GasPlant, 245, 68);
            c.Place(BuildingModel.Factory, 120, 70);
            var home = c.Place(BuildingModel.VnMiniApartment, 190, 70);
            c.Buildings.GetSimulationRef(home).ResidentCount = 50;
            var district = c.Districts.CreateDistrict("Local", 0, Rectangle(104, 60, 140, 79));
            var economy = new CityEconomyV2(c.Buildings);
            economy.Tick();
            int full = economy.Budget.IndustrialTax;
            Assert.True(full > 0);
            Assert.True(c.Districts.UpdateMetadata(district, "Local", 0, (uint)CityPolicy.TaxIncentive));
            economy.Tick();
            Assert.True(economy.Budget.IndustrialTax < full);
            Assert.Equal(full - economy.Budget.IndustrialTax, economy.Budget.TaxIncentiveLoss);
            Assert.True(c.Buildings.TryPlaceManual(BuildingModel.SmallPark, new Vec2(150, 60), 0, 0, out var park));
            Assert.True(economy.CumulativeCapex > 0);
            economy.Tick();
            Assert.True(park.Undo());
            Assert.Equal(0, economy.CumulativeCapex);
            Assert.Equal(economy.Money, economy.StartingCash+economy.CumulativeOperatingResult-economy.CumulativeCapex);
        }

        private static Vec2[] Rectangle(float x, float z, float a, float b) =>
            new[] { new Vec2(x, z), new Vec2(a, z), new Vec2(a, b), new Vec2(x, b) };

        [Theory]
        [InlineData("Starter", 2000, 4)]
        [InlineData("Growth", 3000, 8)]
        [InlineData("Metropolis", 4000, 14)]
        public void LongRunningCitiesStaySolventAndAuditable(string scenario, int ticks, int homes)
        {
            // Make room for metric lots on both banks of the same two-road network.
            var c = new City(wideBank: true);
            var economy = new CityEconomyV2(c.Buildings, seed: 42);
            c.PlaceWaterWorks();
            c.Place(BuildingModel.GasPlant, 390, 68);
            c.Place(BuildingModel.PrimarySchool, 73, 70);
            c.Place(BuildingModel.Clinic, 108, 70);
            c.Place(BuildingModel.PolicePost, 119, 70);
            c.Place(BuildingModel.FireStationSmall, 42, 70);
            // A second street supplies frontage behind the schools and homes.
            var westPark = c.Roads.AddNode(new Vec3(68, 2, 23));
            c.Link(westPark, c.Roads.AddNode(new Vec3(305, 2, 23)));
            c.Place(BuildingModel.SmallPark, 123, 34);
            for (int i = 0; i < homes; i++) c.Place(BuildingModel.RowHouse, 130 + i * 9, 72);
            // Keep the original ten markets (six in Metropolis) and ten factories on the same two streets.
            foreach (float x in new[] { 121, 146, 171 }) c.Place(BuildingModel.Market, x, 86);
            if (scenario != "Metropolis")
                foreach (float x in new[] { 196, 221, 246, 271 }) c.Place(BuildingModel.Market, x, 86);
            foreach (float x in new[] { 316, 342, 427 }) c.Place(BuildingModel.Market, x, 70);
            for (int i = 0; i < 10; i++) c.Place(BuildingModel.Factory, 292 + i * 16.1f, 86);
            if (scenario == "Metropolis")
            {
                c.Place(BuildingModel.PrimarySchool, 231, 86);
                c.Place(BuildingModel.Hospital, 284, 70);
                c.Place(BuildingModel.SmallPark, 165, 34);
                c.Place(BuildingModel.SmallPark, 213, 34);
                c.Place(BuildingModel.SmallPark, 289, 34);
            }
            else
            {
                c.Place(BuildingModel.Hospital, 263, 70);
                c.Place(BuildingModel.PrimarySchool, 225, 70);
                c.Place(BuildingModel.FireStation, 286, 70);
                c.Place(BuildingModel.SmallPark, 154, 34);
                c.Place(BuildingModel.SmallPark, 181, 34);
                // Keep the growing district livable while streets reserve larger school parcels.
                c.Districts.CreateDistrict("West residential", 0, Rectangle(20, 8, 218, 80),
                    (uint)DistrictPolicyFlags.GreenConservation);
                economy.SetTaxRate(TaxZone.Residential, 5);
                c.Zones.FillEdgeSide(c.West, 1, ZoneCategory.Residential, ZoneDensity.Medium);
                c.Zones.FillEdgeSide(c.East, 1, ZoneCategory.Commercial, ZoneDensity.Low);
            }
            int middle = 0;
            long firstDemand = 0;
            bool varies = false;
            for (int t = 1; t <= ticks; t++)
            {
                if (scenario == "Metropolis" && t == 501)
                    c.Zones.AssignZoneInObb(Obb2D.FromAngle(new Vec2(283, 66), 35, 13, 0),
                        ZoneCategory.Residential, ZoneDensity.Low);
                economy.Tick();
                Assert.True(economy.Money > 0, $"{scenario}, tick {t}, population {economy.Population}, " +
                    $"income {economy.Budget.Income}, spending {economy.Budget.Spending}, roads {economy.Budget.Roads}");
                Assert.Equal(economy.Money, economy.StartingCash + economy.CumulativeOperatingResult - economy.CumulativeCapex);
                Assert.Equal(0, economy.Utilities.UnpoweredZones);
                Assert.Equal(0, economy.Utilities.UnwateredZones);
                if (t == 500) { middle = economy.Population; firstDemand = economy.Utilities.PowerDemandKw; }
                if (t > 500 && economy.Utilities.PowerDemandKw != firstDemand) varies = true;
            }
            Assert.True(varies);
            Assert.True(economy.Population > 0);
            Assert.True(economy.Happiness >= 60, $"{scenario}, tick {ticks}, happiness {economy.Happiness}");
            if (scenario == "Metropolis")
            {
                Assert.True(economy.Population > middle, $"Population after expanding: {middle} to {economy.Population}");
            }
        }

        [Fact]
        public void PrivateZoneGrowthIsFreeAndRoadUpkeepIsBalanced()
        {
            Assert.Equal(6, CityEconomyV2.GrowthInterval);
            Assert.Equal(6, CityEconomyV2.MaxPlacementsPerGrowth);
            Assert.Equal(120, CityBuildRules.BankruptcyTicks);
            Assert.True(RoadProfile.Get(RoadKind.Street).UpkeepPerMeter <= .2f);
            Assert.True(RoadProfile.Get(RoadKind.Boulevard).UpkeepPerMeter <= .5f);
            Assert.True(RoadProfile.Get(RoadKind.Avenue).UpkeepPerMeter <= .8f);
            Assert.True(RoadProfile.Get(RoadKind.Highway).UpkeepPerMeter <= 1f);

            var c = new City();
            c.PlaceWaterWorks();
            c.Place(BuildingModel.GasPlant, 245, 68);
            c.Zones.FillEdgeSide(c.East, 1, ZoneCategory.Residential, ZoneDensity.Low);
            var economy = new CityEconomyV2(c.Buildings, seed: 99);
            // Drain cash to zero so any ZoneCost requirement would stall development.
            Assert.True(economy.TrySpend(economy.Money));
            Assert.Equal(0, economy.Money);
            long capexBefore = economy.CumulativeCapex;
            for (int tick = 0; tick < CityEconomyV2.GrowthInterval * 3; tick++)
                economy.Tick();
            var ids = new System.Collections.Generic.List<EntityId>();
            c.Buildings.CopyIds(ids);
            int grown = 0;
            foreach (var id in ids)
                if (c.Buildings.GetSimulationRef(id).OwnerParcel.IsValid) grown++;
            Assert.True(grown > 0, "Private zoned buildings should grow without requiring city treasury cash.");
            Assert.Equal(capexBefore, economy.CumulativeCapex);
            Assert.Equal(0, economy.WaitingZones(ZoneGrowthReason.NoMoney));
        }

        [Fact]
        public void StarterCityWithRciTurnsCashFlowPositiveEarly()
        {
            // A fresh starter city with basic power/water/sewage and one R+C+I cluster should reach
            // OperatingNet > 0 within the first half of Day 1 instead of staying negative until midnight.
            var c = new City();
            c.Place(BuildingModel.DieselPlant, 30, 70);
            c.Place(BuildingModel.WaterPump, 45, 93.9f);
            c.Place(BuildingModel.SewagePlant, 71, 95.9f);
            float zoningZ = 80 - RoadProfile.Get(RoadKind.Street).HalfWidth - 5.5f;
            Assert.True(c.Zones.AssignZoneInObb(Obb2D.FromAngle(new Vec2(120, zoningZ), 40, 12, 0),
                ZoneCategory.Residential, ZoneDensity.Low) > 0);
            Assert.True(c.Zones.AssignZoneInObb(Obb2D.FromAngle(new Vec2(190, zoningZ - 10.5f), 25, 16, 0),
                ZoneCategory.Commercial, ZoneDensity.Low) > 0);
            // Industrial uses manual Vietnam Industrial Park buildings rather than auto-grown industrial zones.
            c.Place(BuildingModel.VnMechanicalPlant, 310, 70);

            var economy = new CityEconomyV2(c.Buildings, seed: 42);
            int halfFirstDay = GameClock.FirstMidnightTick / 2;
            int firstPositiveTick = -1;
            for (int tick = 1; tick <= halfFirstDay; tick++)
            {
                economy.Tick();
                if (firstPositiveTick < 0 && economy.Budget.OperatingNet > 0)
                    firstPositiveTick = tick;
            }

            Assert.True(firstPositiveTick > 0 && firstPositiveTick <= halfFirstDay,
                $"Expected positive cash flow within first half of Day 1 (<= {halfFirstDay} ticks), " +
                $"got tick {firstPositiveTick}; pop={economy.Population}, income={economy.Budget.Income}, " +
                $"spending={economy.Budget.OperatingSpending}, net={economy.Budget.OperatingNet}");
            Assert.True(economy.Population > 0);
            Assert.True(economy.Budget.ResidentialTax > 0);
            Assert.True(economy.Budget.CommercialTax > 0);
            Assert.True(economy.Budget.IndustrialTax > 0);
            Assert.True(economy.Budget.OperatingNet > 0,
                $"OperatingNet at tick {halfFirstDay}: {economy.Budget.OperatingNet} " +
                $"(income={economy.Budget.Income}, spending={economy.Budget.OperatingSpending})");
            Assert.Equal(economy.Money, economy.StartingCash + economy.CumulativeOperatingResult - economy.CumulativeCapex);
        }
    }
}
