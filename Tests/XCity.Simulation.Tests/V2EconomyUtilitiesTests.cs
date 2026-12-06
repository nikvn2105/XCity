using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2EconomyUtilitiesTests
    {
        [Fact]
        public void NewCityWithFiveHundredMetersOfStreetsKeepsCashForTwoHundredTicks()
        {
            const int ticks = 200;
            var city = RestoredCityV2.Create(MapSpec.Classic, CityBuildRules.StartingMoney);
            var economy = city.Economy;
            Assert.True(StarterHighwayV2.HasMapGate(city.Roads));
            // Price 500 m of ordinary streets on the mainland, away from the new navigable water.
            const int x = 600;
            var start = new Vec3(x, city.Terrain.SampleHeight(x, 740), 740);
            foreach (int z in new[] { 900, 1070, 1240 })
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
            Assert.True(economy.Budget.Roads > 0);
            Assert.Equal(economy.Money, economy.StartingCash + economy.CumulativeOperatingResult - economy.CumulativeCapex);
        }

        [Fact]
        public void NewCityCanConnectTwoLakesAndStartItsFirstNeighborhoods()
        {
            const int openingTicks = 240;
            const int expansionReserve = 10_000;
            // The two lakes and exact street coordinates below belong to the original seeded terrain.
            var city = RestoredCityV2.Create(new MapSpec(MapStyle.Continent, 7),
                CityBuildRules.StartingMoney, sandbox: false, terrainRevision: 0);
            var economy = city.Economy;
            var nodes = new List<EntityId>();
            Assert.True(StarterHighwayV2.HasMapGate(city.Roads));

            // A shared street and two branches reach the lake banks roughly 390 m and 550 m away.
            RunTo(40);
            BuildStreet(1312, 976, 1528, 976);
            BuildStreet(1528, 976, 1528, 832);
            BuildStreet(1528, 832, 1496, 832);
            RunTo(80);
            BuildStreet(1528, 976, 1676, 976);
            BuildStreet(1676, 976, 1676, 814);
            BuildStreet(1676, 814, 1648, 814);
            Place(BuildingModel.DieselPlant, 1344, 965);
            PlaceLakeside(BuildingModel.WaterPump, 1500, 809);
            PlaceLakeside(BuildingModel.SewagePlant, 1640, 795);

            RunTo(120);
            Place(BuildingModel.RowHouse, 1390, 994);
            Place(BuildingModel.RowHouse, 1402, 994);
            Place(BuildingModel.RowHouse, 1472, 962);
            Place(BuildingModel.RowHouse, 1484, 962);
            foreach (var center in new[] { new Vec2(1430, 990), new Vec2(1450, 962) })
                Assert.True(city.Zones.AssignZoneInObb(Obb2D.FromAngle(center, 12, 8, 0),
                    ZoneCategory.Residential, ZoneDensity.Low) > 0);

            RunTo(openingTicks);
            Assert.True(economy.Money >= expansionReserve,
                $"Cash after {economy.TickCount} ticks: {economy.Money}; capex: {economy.CumulativeCapex}");
            Assert.Equal(openingTicks, economy.TickCount);
            Assert.Equal(0, economy.LoanBalance);
            Assert.True(economy.Budget.ResidentialTax > 0);
            Assert.Equal(economy.Money, economy.StartingCash + economy.CumulativeOperatingResult - economy.CumulativeCapex);

            var buildings = new List<EntityId>();
            city.Buildings.CopyIds(buildings);
            int occupiedHomes = 0, developedHomes = 0;
            foreach (var id in buildings)
            {
                ref var home = ref city.Buildings.GetSimulationRef(id);
                if (home.Type != CellType.Residential || home.ResidentCount == 0) continue;
                Assert.True(home.Powered && home.Watered && home.Sewered && !home.DirtyWater);
                occupiedHomes++;
                if (home.OwnerParcel.IsValid) developedHomes++;
            }
            Assert.True(occupiedHomes >= 4);
            Assert.True(developedHomes > 0);

            void RunTo(int target)
            {
                while (economy.TickCount < target && !economy.IsBankrupt) economy.Tick();
            }

            void BuildStreet(int fromX, int fromZ, int toX, int toZ)
            {
                var start = new Vec3(fromX, city.Terrain.SampleHeight(fromX, fromZ), fromZ);
                var end = new Vec3(toX, city.Terrain.SampleHeight(toX, toZ), toZ);
                var request = new RoadBuildRequest
                {
                    Kind = RoadKind.Street, Budget = economy.Money
                };
                city.Roads.CopyNodeIds(nodes);
                foreach (var id in nodes)
                {
                    if (!city.Roads.TryGetNode(id, out var node) || node.Position.X != fromX || node.Position.Z != fromZ)
                        continue;
                    start = node.Position;
                    request.StartNode = id;
                    break;
                }
                request.Curve = CubicBezier3D.Line(start, end);
                Assert.True(RoadBuilderV2.QuoteRoad(city.Roads, city.Terrain, request, out var plan), plan.Failure.ToString());
                Assert.True(economy.TryBuildRoad(plan));
            }

            void PlaceLakeside(BuildingModel model, float x, float z)
            {
                // The original banks are irregular. Locate an actual full-sized dry site near each branch.
                for (int radius = 0; radius <= 36; radius += 2)
                    for (int dx = -radius; dx <= radius; dx += 2)
                        for (int dz = -radius; dz <= radius; dz += 2)
                        {
                            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != radius) continue;
                            var tap = new Vec2(x + dx, z + dz);
                            for (int angle = 0; angle < 4; angle++)
                                if (city.Buildings.TryPlaceManual(model, tap, angle * MathF.PI / 16, 1, out _)) return;
                        }
                Assert.Fail($"No lakeside site for {model} near ({x}, {z})");
            }

            void Place(BuildingModel model, float x, float z)
            {
                Assert.True(BuildingCatalog.UnlockPopulation(model) <= economy.UnlockPopulation);
                Assert.True(city.Buildings.TryPlaceManual(model, new Vec2(x, z), 0, 1, out _), $"{model} at ({x}, {z})");
            }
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
                    float shore = wideBank ? 128 + Math.Clamp((x * 2 - 112) * .5f, 0, 6) :
                        100 + Math.Clamp(x * 2 - 53, 0, 4) + Math.Clamp((x * 2 - 100) * 1.25f, 0, 20);
                    for (int z = 0; z < 257; z++) Terrain.SetHeight(x * 257 + z, (shore - z * 2) * .05f);
                }
                var middle = Roads.AddNode(new Vec3(220, .6f, 80));
                West = Link(Roads.AddNode(new Vec3(20, .6f, 80)), middle);
                East = Link(middle, Roads.AddNode(new Vec3(440, .6f, 80)));
                Zones = new ZoneStripSystem(Roads, Terrain);
                Buildings = new BuildingManagerV2(Roads, Terrain, 3_000_000, Zones, Districts);
            }

            internal EntityId Link(EntityId start, EntityId end, RoadKind kind = RoadKind.Street)
            {
                Roads.TryGetNode(start, out var a); Roads.TryGetNode(end, out var b);
                return Roads.AddEdge(start, end, CubicBezier3D.Line(a.Position, b.Position), kind);
            }

            internal EntityId Place(BuildingModel model, float x, float z)
            {
                Assert.True(Buildings.TryPlaceManual(model, new Vec2(x, z), 0, 1, out var command), $"{model} at ({x}, {z})");
                return command.BuildingId;
            }

            internal void PlaceWaterWorks()
            {
                Place(BuildingModel.LargeWaterPump, _wideBank ? 40 : 145, _wideBank ? 115.9f : 111.9f);
                Place(BuildingModel.WastewaterWorks, _wideBank ? 83 : 195, _wideBank ? 109.9f : 105.9f);
            }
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
            Assert.Equal(480, utilities.WaterCapacityM3h);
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
            var school = c.Place(BuildingModel.PrimarySchool, 64, 70);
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
                int output = (total * 100 + 1799) / 1800;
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
            c.Place(BuildingModel.Market, 358, 70);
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
            c.Place(BuildingModel.SmallPark, 83, 47);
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
            var school = c.Place(BuildingModel.PrimarySchool, 64, 70);
            var house = c.Place(BuildingModel.Apartment, 84, 70);
            var business = c.Place(BuildingModel.Factory, 106, 70);
            c.Buildings.GetSimulationRef(house).ResidentCount = 260;
            var u = new UtilitiesV2(c.Buildings, new ScalarFieldsV2());
            c.Buildings.GetSimulationRef(pump).UtilityOutput = 3;
            u.RefreshUtilities(12);
            Assert.Equal(14, u.WaterCapacityM3h);
            Assert.True(c.Buildings.GetSimulationRef(pump).Watered);
            Assert.True(c.Buildings.GetSimulationRef(school).Watered);
            Assert.True(c.Buildings.GetSimulationRef(house).Watered);
            Assert.False(c.Buildings.GetSimulationRef(business).Watered);
            c.Buildings.GetSimulationRef(pump).UtilityOutput = 2;
            u.RefreshUtilities(12);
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
            c.Place(BuildingModel.PrimarySchool, 80, 70);
            c.Place(BuildingModel.Clinic, 94, 70);
            c.Place(BuildingModel.PolicePost, 104, 70);
            c.Place(BuildingModel.FireStationSmall, 48, 70);
            c.Place(BuildingModel.SmallPark, 123, 49);
            for (int i = 0; i < homes; i++) c.Place(BuildingModel.RowHouse, 126 + i * 9, 72);
            c.Place(BuildingModel.Market, 116, 86);
            for (int i = 0; i < 9; i++)
                if (scenario != "Metropolis" || (i != 5 && i != 6)) c.Place(BuildingModel.Market, 134 + i * 17, 86);
            for (int i = 0; i < 10; i++) c.Place(BuildingModel.Factory, 287 + i * 16.1f, 86);
            if (scenario == "Metropolis")
            {
                c.Place(BuildingModel.University, 228, 86);
                c.Place(BuildingModel.Hospital, 284, 70);
                c.Place(BuildingModel.SmallPark, 165, 50);
                c.Place(BuildingModel.SmallPark, 213, 50);
                c.Place(BuildingModel.SmallPark, 289, 48);
            }
            else
            {
                c.Place(BuildingModel.Hospital, 250, 70);
                c.Place(BuildingModel.PrimarySchool, 215, 70);
                c.Place(BuildingModel.FireStation, 280, 70);
                c.Place(BuildingModel.SmallPark, 80, 50);
                c.Place(BuildingModel.SmallPark, 181, 49);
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
            Assert.True(c.Zones.AssignZoneInObb(Obb2D.FromAngle(new Vec2(190, zoningZ), 25, 12, 0),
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
