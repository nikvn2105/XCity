using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2SupplyChainTests
    {
        private sealed class SupplyCity
        {
            internal readonly ContinuousHeightmap Terrain = new ContinuousHeightmap(257, 2);
            internal readonly RoadNetworkV2 Roads = new RoadNetworkV2(512);
            internal readonly ZoneStripSystem Zones;
            internal readonly BuildingManagerV2 Buildings;
            internal readonly DistrictManagerV2 Districts = new DistrictManagerV2();
            internal readonly CityEconomyV2 Economy;

            internal SupplyCity(bool withWater = true)
            {
                for (int x = 0; x < 257; x++)
                {
                    float shore = 100f + Math.Clamp(x * 2f - 53f, 0f, 4f) + Math.Clamp((x * 2f - 100f) * 1.25f, 0f, 20f);
                    for (int z = 0; z < 257; z++)
                        Terrain.SetHeight(x * 257 + z, withWater ? (shore - z * 2f) * 0.05f : 2f);
                }
                var west = Roads.AddNode(new Vec3(20, 0.6f, 80));
                var mid = Roads.AddNode(new Vec3(220, 0.6f, 80));
                var east = Roads.AddNode(new Vec3(440, 0.6f, 80));
                Roads.AddEdge(west, mid, CubicBezier3D.Line(new Vec3(20, 0.6f, 80), new Vec3(220, 0.6f, 80)), RoadKind.Street);
                Roads.AddEdge(mid, east, CubicBezier3D.Line(new Vec3(220, 0.6f, 80), new Vec3(440, 0.6f, 80)), RoadKind.Street);
                Zones = new ZoneStripSystem(Roads, Terrain);
                Buildings = new BuildingManagerV2(Roads, Terrain, 5_000_000, Zones, Districts) { BypassPollutionSeparation = true };
                Economy = new CityEconomyV2(Buildings, Districts, seed: 42);

                // Provide ample power, water, and sewage so placed commercial/industrial/farm buildings are ready.
                Place(BuildingModel.CoalPlant, 40, 62);
                if (withWater)
                {
                    Place(BuildingModel.LargeWaterPump, 145, 111.9f);
                    Place(BuildingModel.WastewaterWorks, 195, 105.9f);
                }
            }

            internal EntityId Place(BuildingModel model, float x, float z)
            {
                Assert.True(Buildings.TryPlaceManual(model, new Vec2(x, z), 0f, 1, out var cmd),
                    $"Failed to place {model} at ({x}, {z})");
                return cmd.BuildingId;
            }

            internal void Tick(int count = 2)
            {
                for (int i = 0; i < count; i++) Economy.Tick();
            }
        }

        [Fact]
        public void AttachedFarmFieldAddsTwoRawUnits()
        {
            var city = new SupplyCity(withWater: false);
            var farm = city.Place(BuildingModel.RiceFarm, 250, 66);
            city.Tick();
            var ids = new List<EntityId>();
            var supply = new SupplyChainV2();
            city.Buildings.CopyIds(ids);
            int before = supply.Evaluate(city.Buildings, ids, null, null, starterTown: false).RawProduced;
            Assert.True(before > 0);
            var field = new[] { new Vec2(270, 59), new Vec2(282, 59), new Vec2(282, 69), new Vec2(270, 69) };
            Assert.True(city.Buildings.TryAttachFarmField(farm, field, out _));
            city.Buildings.CopyIds(ids);
            Assert.Equal(before + 2, supply.Evaluate(city.Buildings, ids, null, null, starterTown: false).RawProduced);
        }

        [Fact]
        public void FarmsAndIndustrySupplyCommercialDemandAndRaiseSelfSufficiency()
        {
            var city = new SupplyCity();
            city.Place(BuildingModel.HighStreet, 96, 68);
            city.Place(BuildingModel.HighStreet, 132, 68);
            city.Place(BuildingModel.ShoppingMall, 168, 68);
            city.Tick(2);

            var deficitReport = city.Economy.SupplyChain;
            Assert.True(deficitReport.GoodsDemand > 0);
            Assert.Equal(0, deficitReport.RawProduced);
            Assert.Equal(0, deficitReport.GoodsProduced);
            Assert.Equal(0, deficitReport.SelfSufficiencyPercent);
            Assert.Equal(deficitReport.GoodsDemand, deficitReport.ImportedUnits);
            Assert.True(deficitReport.ImportCost > 0);

            // Add Farms + RiceMill + Industrial processing to satisfy local commercial demand.
            city.Place(BuildingModel.RiceFarm, 250, 66);
            city.Place(BuildingModel.VegetableFarm, 274, 66);
            city.Place(BuildingModel.RiceMill, 300, 66);
            city.Place(BuildingModel.Factory, 330, 66);
            city.Place(BuildingModel.Factory, 360, 66);
            city.Tick(2);

            var suppliedReport = city.Economy.SupplyChain;
            Assert.True(suppliedReport.RawProduced > 0);
            Assert.True(suppliedReport.GoodsProduced > 0);
            Assert.True(suppliedReport.SelfSufficiencyPercent > deficitReport.SelfSufficiencyPercent);
            Assert.True(suppliedReport.ImportedUnits < deficitReport.ImportedUnits);
        }

        [Fact]
        public void SurplusProductionExportsAndGetsBoostedByCargoPortOrFreightRailStation()
        {
            var city = new SupplyCity();
            city.Place(BuildingModel.RiceFarm, 100, 66);
            city.Place(BuildingModel.RiceFarm, 124, 66);
            city.Place(BuildingModel.RiceMill, 150, 66);
            city.Place(BuildingModel.Factory, 230, 66);
            city.Place(BuildingModel.Factory, 260, 66);
            city.Place(BuildingModel.Factory, 290, 66);
            city.Tick(2);

            var highwayReport = city.Economy.SupplyChain;
            Assert.False(highwayReport.HasPortOrRailTradeHub);
            Assert.True(highwayReport.ExportedUnits > 0);
            Assert.True(highwayReport.ExportRevenue > 0);
            Assert.True(highwayReport.NetTradeBalance > 0);
            Assert.Equal(highwayReport.ExportRevenue, city.Economy.Budget.CargoExportIncome + city.Economy.Budget.FarmIncome);

            // Add a Freight Rail Station (LargeRailStation handles freight automatically) to unlock hub trade bonus.
            city.Place(BuildingModel.LargeRailStation, 360, 64);
            city.Tick(2);

            var hubReport = city.Economy.SupplyChain;
            Assert.True(hubReport.HasPortOrRailTradeHub);
            Assert.True(hubReport.ExportedUnits >= highwayReport.ExportedUnits);
            Assert.True(hubReport.ExportRevenue > highwayReport.ExportRevenue);
            Assert.True(hubReport.NetTradeBalance > highwayReport.NetTradeBalance);
            Assert.Equal(hubReport.ExportRevenue, city.Economy.Budget.CargoExportIncome + city.Economy.Budget.FarmIncome);
        }

        [Fact]
        public void DeficitCommercialDemandTriggersImportsAndHubLowersImportCost()
        {
            var city = new SupplyCity();
            city.Place(BuildingModel.HighStreet, 100, 68);
            city.Place(BuildingModel.ShoppingMall, 128, 68);
            city.Place(BuildingModel.ShoppingMall, 160, 68);
            city.Tick(2);

            var noHub = city.Economy.SupplyChain;
            Assert.False(noHub.HasPortOrRailTradeHub);
            Assert.Equal(0, noHub.GoodsProduced);
            Assert.True(noHub.GoodsDemand > 0);
            Assert.Equal(noHub.GoodsDemand, noHub.ImportedUnits);
            Assert.True(noHub.ImportCost > 0);
            Assert.Equal(-noHub.ImportCost, noHub.NetTradeBalance);
            Assert.Equal(noHub.ImportCost, city.Economy.Budget.TradeImportCost);

            // Adding a freight rail hub lowers per-unit import cost.
            city.Place(BuildingModel.LargeRailStation, 320, 64);
            city.Tick(2);

            var withHub = city.Economy.SupplyChain;
            Assert.True(withHub.HasPortOrRailTradeHub);
            Assert.Equal(noHub.ImportedUnits, withHub.ImportedUnits);
            Assert.True(withHub.ImportCost > 0);
            Assert.True(withHub.ImportCost < noHub.ImportCost);
        }

        [Fact]
        public void SteadyStateEconomyTickWithSupplyChainIsZeroAllocation()
        {
            var city = new SupplyCity();
            var home = city.Place(BuildingModel.RowHouse, 80, 68);
            ref var building = ref city.Buildings.GetSimulationRef(home);
            building.ResidentCount = (ushort)HousingRules.Capacity(UtilitiesV2.Facts(building));
            city.Place(BuildingModel.HighStreet, 104, 68);
            city.Place(BuildingModel.RiceFarm, 240, 66);
            city.Place(BuildingModel.RiceMill, 270, 66);
            city.Place(BuildingModel.Factory, 300, 66);
            city.Place(BuildingModel.LargeRailStation, 360, 64);

            // Warm up caches and internal buffers.
            city.Tick(12);
            Assert.True(city.Economy.SupplyChain.RawProduced > 0);
            Assert.True(city.Economy.SupplyChain.GoodsProduced > 0);
            Assert.True(city.Economy.SupplyChain.HasPortOrRailTradeHub);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 21; i++)
                city.Economy.Tick();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(0L, allocated);
        }

        [Fact]
        public void SnapshotRoundTripPreservesSupplyChainAndBilingualLabelsAreValid()
        {
            var city = new SupplyCity();
            city.Place(BuildingModel.RiceFarm, 100, 66);
            city.Place(BuildingModel.Factory, 240, 66);
            city.Place(BuildingModel.HighStreet, 280, 68);
            city.Tick(4);

            var before = city.Economy.SupplyChain;
            long cumExport = city.Economy.CumulativeExportRevenue;
            long cumImport = city.Economy.CumulativeImportCost;
            Assert.True(cumExport > 0);

            var snapshot = CitySnapshotV2.Capture(city.Economy, MapSpec.Classic);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Equal(before.RawProduced, restored.Economy.SupplyChain.RawProduced);
            Assert.Equal(before.GoodsProduced, restored.Economy.SupplyChain.GoodsProduced);
            Assert.Equal(before.GoodsDemand, restored.Economy.SupplyChain.GoodsDemand);
            Assert.Equal(before.ExportRevenue, restored.Economy.SupplyChain.ExportRevenue);
            Assert.Equal(before.ImportCost, restored.Economy.SupplyChain.ImportCost);
            Assert.Equal(before.NetTradeBalance, restored.Economy.SupplyChain.NetTradeBalance);
            Assert.Equal(before.SelfSufficiencyPercent, restored.Economy.SupplyChain.SelfSufficiencyPercent);
            Assert.Equal(cumExport, restored.Economy.CumulativeExportRevenue);
            Assert.Equal(cumImport, restored.Economy.CumulativeImportCost);

            // Verify bilingual UiText helpers.
            Assert.Equal(7, UiText.SupplyChainLines.Length);
            Assert.Equal("+$120", UiText.SupplyChainExport(120));
            Assert.Equal("-$45", UiText.SupplyChainImport(45));
            Assert.Equal("+$75", UiText.SupplyChainBalance(75));
            Assert.Equal("-$30", UiText.SupplyChainBalance(-30));
            Assert.Equal("$0", UiText.SupplyChainBalance(0));
        }
    }
}
