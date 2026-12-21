using System;
using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class Wave4AirportTests
    {
        private static readonly JsonSerializerOptions JsonFields = new JsonSerializerOptions { IncludeFields = true };

        private sealed class AirportTestCity
        {
            internal readonly ContinuousHeightmap Terrain = new ContinuousHeightmap(257, 4);
            internal readonly RoadNetworkV2 Roads = new RoadNetworkV2(1024);
            internal readonly ZoneStripSystem Zones;
            internal readonly BuildingManagerV2 Buildings;
            internal readonly DistrictManagerV2 Districts = new DistrictManagerV2();
            internal readonly CityEconomyV2 Economy;

            internal AirportTestCity(bool sandbox = false)
            {
                // Flat land for z <= 800, water for z > 800 so shore utilities place cleanly.
                for (int x = 0; x < 257; x++)
                {
                    for (int z = 0; z < 257; z++)
                    {
                        float wz = z * 4f;
                        float h = Math.Min(2f, (756 + RoadProfile.Get(RoadKind.Street).HalfWidth +
                            2 + (x * 4 < 480 ? 24 : 36) - wz) * .025f);
                        Terrain.SetHeight(x * 257 + z, h);
                    }
                }

                var w0 = Roads.AddNode(new Vec3(60, 2f, 300));
                var mid = Roads.AddNode(new Vec3(480, 2f, 300));
                var e0 = Roads.AddNode(new Vec3(940, 2f, 300));
                var sMid = Roads.AddNode(new Vec3(480, 2f, 540));
                var sEast = Roads.AddNode(new Vec3(940, 2f, 540));
                var shoreMid = Roads.AddNode(new Vec3(480, 2f, 756));
                var shoreWest = Roads.AddNode(new Vec3(360, 2f, 756));
                var shoreEast = Roads.AddNode(new Vec3(600, 2f, 756));

                Roads.AddEdge(w0, mid, CubicBezier3D.Line(new Vec3(60, 2f, 300), new Vec3(480, 2f, 300)), RoadKind.Street);
                Roads.AddEdge(mid, e0, CubicBezier3D.Line(new Vec3(480, 2f, 300), new Vec3(940, 2f, 300)), RoadKind.Street);
                Roads.AddEdge(mid, sMid, CubicBezier3D.Line(new Vec3(480, 2f, 300), new Vec3(480, 2f, 540)), RoadKind.Street);
                Roads.AddEdge(sMid, sEast, CubicBezier3D.Line(new Vec3(480, 2f, 540), new Vec3(940, 2f, 540)), RoadKind.Street);
                Roads.AddEdge(sMid, shoreMid, CubicBezier3D.Line(new Vec3(480, 2f, 540), new Vec3(480, 2f, 756)), RoadKind.Street);
                Roads.AddEdge(shoreWest, shoreMid, CubicBezier3D.Line(new Vec3(360, 2f, 756), new Vec3(480, 2f, 756)), RoadKind.Street);
                Roads.AddEdge(shoreMid, shoreEast, CubicBezier3D.Line(new Vec3(480, 2f, 756), new Vec3(600, 2f, 756)), RoadKind.Street);

                Zones = new ZoneStripSystem(Roads, Terrain);
                Buildings = new BuildingManagerV2(Roads, Terrain, 5_000_000, Zones, Districts, sandbox: sandbox) { BypassPollutionSeparation = true };
                Economy = new CityEconomyV2(Buildings, Districts, seed: 4042);

                Place(BuildingModel.CoalPlant, 110, 275);
                Place(BuildingModel.LargeWaterPump, 420, 776);
                Place(BuildingModel.WastewaterWorks, 540, 781.9f);
            }

            internal EntityId Place(BuildingModel model, float x, float z)
            {
                Assert.True(Buildings.TryPlaceManual(model, new Vec2(x, z), 0f, 1, out var cmd),
                    $"Failed to place {model} at ({x}, {z})");
                return cmd.BuildingId;
            }

            internal void Tick(int count)
            {
                for (int i = 0; i < count; i++) Economy.Tick();
            }
        }

        [Fact]
        public void RegionalAirport_EnumAppendedAtEndAndCatalogSpecsValid()
        {
            Assert.Equal((int)BuildingModel.LargeRailStation + 1, (int)BuildingModel.RegionalAirport);

            var footprint = BuildingCatalog.Footprint(BuildingModel.RegionalAirport);
            Assert.Equal(36, footprint.Width);
            Assert.Equal(18, footprint.Depth);

            var spec = BuildingCatalog.Get(BuildingModel.RegionalAirport);
            Assert.Equal(CellType.CivicService, spec.Type);
            Assert.Equal(UiText.RegionalAirport, spec.Name);
            Assert.Equal(CityBuildRules.RegionalAirportCost, spec.Cost);
            Assert.True(spec.Height >= 15f);

            Assert.Equal(CityBuildRules.RegionalAirportUpkeep, BuildingCatalog.ServiceUpkeep(BuildingModel.RegionalAirport));
            Assert.Equal(CityBuildRules.RegionalAirportUnlockPopulation, BuildingCatalog.UnlockPopulation(BuildingModel.RegionalAirport));
            Assert.Equal(CityBuildRules.RegionalAirportPassengerCapacity, BuildingCatalog.AirportPassengerCapacity(BuildingModel.RegionalAirport));
            Assert.Equal(CityBuildRules.RegionalAirportCargoCapacity, BuildingCatalog.AirportCargoCapacity(BuildingModel.RegionalAirport));
            Assert.True(BuildingRules.IsAirport(BuildingModel.RegionalAirport));
            Assert.False(BuildingRules.IsAirport(BuildingModel.CargoPort));
        }

        [Fact]
        public void RegionalAirport_PlacementSnapsToRoadAndUsesExpectedDimensions()
        {
            var city = new AirportTestCity();
            int fundsBefore = city.Buildings.Money;

            var airportId = city.Place(BuildingModel.RegionalAirport, 700, 255);
            Assert.True(city.Buildings.TryGet(airportId, out var airport));
            Assert.Equal(BuildingModel.RegionalAirport, airport.Model);
            Assert.Equal(144f, airport.Width);
            Assert.Equal(72f, airport.Depth);
            Assert.True(airport.Access.IsValid);
            Assert.Equal(fundsBefore - CityBuildRules.RegionalAirportCost, city.Buildings.Money);
        }

        [Fact]
        public void RegionalAirport_BoostsCommercialTourismPassengersAndHighValueExports()
        {
            var city = new AirportTestCity();

            // Place residential, nearby commercial, and high-tech electronics plant.
            var homes = city.Place(BuildingModel.VnMegaUrban, 300, 320);
            city.Buildings.GetSimulationRef(homes).ResidentCount = 1_150;
            city.Place(BuildingModel.VnShoppingPlaza, 650, 320);
            city.Place(BuildingModel.VnElectronicsPlant, 760, 560);

            city.Tick(6);
            int commercialTaxBefore = city.Economy.Budget.CommercialTax;
            int goodsExportBefore = city.Economy.SupplyChain.GoodsExportRevenue;
            Assert.Equal(0, city.Economy.ActiveAirports);
            Assert.Equal(0, city.Economy.AirportPassengers);
            Assert.Equal(0, city.Economy.Budget.AirportRevenue);
            Assert.False(city.Economy.SupplyChain.HasAirTradeHub);

            // Place RegionalAirport on the north side of the east road, close to the commercial plaza.
            city.Place(BuildingModel.RegionalAirport, 700, 255);
            city.Tick(2);

            Assert.Equal(1, city.Economy.ActiveAirports);
            Assert.True(city.Economy.AirportPassengers > 0, "Active airport should attract regional/tourism passengers.");
            Assert.True(city.Economy.Budget.AirportRevenue > 0, "Active airport should generate aviation revenue.");
            Assert.True(city.Economy.Budget.AirportUpkeep > 0, "Active airport should record upkeep.");
            Assert.True(city.Economy.Budget.CommercialTax > commercialTaxBefore,
                $"Expected airport tourism & catchment to boost commercial tax ({city.Economy.Budget.CommercialTax} vs {commercialTaxBefore}).");
            Assert.True(city.Economy.SupplyChain.HasAirTradeHub);
            Assert.True(city.Economy.SupplyChain.HasPortOrRailTradeHub);
            Assert.True(city.Economy.SupplyChain.AirFreightBonus > 0, "Air trade hub should grant high-value air freight export bonus.");
            Assert.True(city.Economy.SupplyChain.GoodsExportRevenue > goodsExportBefore,
                $"Expected airport to increase goods export revenue ({city.Economy.SupplyChain.GoodsExportRevenue} vs {goodsExportBefore}).");
        }

        [Fact]
        public void AircraftSimulationV2_CyclesTakeoffClimbApproachLandingAndZeroAllocSteadyState()
        {
            var city = new AirportTestCity();
            city.Place(BuildingModel.RegionalAirport, 700, 255);
            city.Tick(1);

            var sim = new AircraftSimulationV2(city.Buildings);
            sim.Tick(0.1f);
            Assert.Equal(1, sim.AirportCount);
            Assert.Equal(AircraftSimulationV2.SlotsPerAirport, sim.ActiveCount);

            bool sawClimb = false;
            bool sawApproach = false;
            bool sawLanding = false;
            float maxAltitude = 0f;

            // Step through 90 simulated seconds at 0.25s increments.
            for (int step = 0; step < 360; step++)
            {
                sim.Tick(0.25f);
                for (int i = 0; i < sim.ActiveCount; i++)
                {
                    var a = sim.GetAgent(i);
                    if (a.Phase == AircraftPhase.ClimbOut) sawClimb = true;
                    if (a.Phase == AircraftPhase.Approach) sawApproach = true;
                    if (a.Phase == AircraftPhase.LandingRoll) sawLanding = true;
                    if (a.Position.Y > maxAltitude) maxAltitude = a.Position.Y;
                }
            }

            Assert.True(sawClimb, "Expected aircraft to enter ClimbOut phase.");
            Assert.True(sawApproach, "Expected aircraft to enter Approach phase.");
            Assert.True(sawLanding, "Expected aircraft to enter LandingRoll phase.");
            Assert.True(maxAltitude > 120f, $"Expected aircraft to climb high toward sky edge (maxY={maxAltitude}).");
            Assert.True(sim.CompletedFlights > 0, "Expected at least one completed takeoff/landing flight cycle.");

            // Verify zero allocations in steady-state hot loop.
            sim.Tick(0.016f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++)
                sim.Tick(0.016f);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0L, allocated);
        }

        [Fact]
        public void RegionalAirport_CitySnapshotV2RoundTripPreservesBuildingAndEconomy()
        {
            var city = new AirportTestCity();
            var airportId = city.Place(BuildingModel.RegionalAirport, 700, 255);
            var homes = city.Place(BuildingModel.VnMegaUrban, 300, 320);
            city.Buildings.GetSimulationRef(homes).ResidentCount = 1_150;
            city.Place(BuildingModel.VnShoppingPlaza, 650, 320);
            city.Place(BuildingModel.VnElectronicsPlant, 760, 560);
            city.Tick(4);

            var snapshot = CitySnapshotV2.Capture(city.Economy, MapSpec.Classic);
            string json = JsonSerializer.Serialize(snapshot, JsonFields);
            var decoded = JsonSerializer.Deserialize<CitySnapshotV2>(json, JsonFields);
            UnityJsonSaveTests.LikeJsonUtility(decoded);

            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var restored));
            Assert.True(restored.Buildings.TryGet(airportId, out var restoredAirport));
            Assert.Equal(BuildingModel.RegionalAirport, restoredAirport.Model);
            Assert.Equal(144f, restoredAirport.Width);
            Assert.Equal(72f, restoredAirport.Depth);
            Assert.Equal(city.Economy.Budget.AirportRevenue, restored.Economy.Budget.AirportRevenue);
            Assert.Equal(city.Economy.Budget.AirportUpkeep, restored.Economy.Budget.AirportUpkeep);
            Assert.True(restored.Economy.SupplyChain.HasAirTradeHub);
            Assert.Equal(city.Economy.SupplyChain.AirFreightBonus, restored.Economy.SupplyChain.AirFreightBonus);

            // Verify restored city continues ticking cleanly with airport economy active.
            restored.Economy.Tick();
            Assert.Equal(1, restored.Economy.ActiveAirports);
            Assert.True(restored.Economy.AirportPassengers > 0);
        }
    }
}
