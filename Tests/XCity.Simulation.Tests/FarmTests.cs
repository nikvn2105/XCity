using System;
using System.Collections.Generic;
using System.Text.Json;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class FarmTests : IDisposable
    {
        private readonly int _x, _z;
        private readonly List<int> _selection = new List<int>();

        public FarmTests()
        {
            WorldTerrain.Use(MapSpec.Classic);
            (_x, _z) = FindFlatPatch();
        }

        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Fact]
        public void FieldsAreContiguousAndCappedAtSixteen()
        {
            CitySimulation city = Create();
            int owner = BuildFarm(city, _x, BuildingModel.RiceFarm);
            Assert.Equal(LotIssue.Disconnected, city.QuoteFarmFields(owner, _x, _z + 2, _x, _z + 2, _selection));
            Assert.Equal(LotIssue.Occupied, city.QuoteFarmFields(owner, _x, _z - 1, _x, _z - 1, _selection));
            Assert.Equal(LotIssue.OutsideMap, city.QuoteFarmFields(owner, -1, _z, -1, _z, _selection));
            int before = city.Money;
            Assert.True(city.TryAddFarmFields(owner, _x, _z + 1, _x + 3, _z + 4, _selection));
            Assert.Equal(16, city.GetFarmReport(_x, _z + 4).Fields);
            Assert.Equal(11, city.GetFarmReport(_x, _z).Jobs);
            Assert.Equal(before - 16 * CitySimulation.FarmFieldCost, city.Money);
            Assert.Equal(LotIssue.FarmLimit, city.QuoteFarmFields(owner, _x, _z + 5, _x, _z + 5, _selection));
            Assert.Equal(LotIssue.NoFarmFields, city.QuoteFarmFields(owner, _x, _z + 1, _x + 3, _z + 4, _selection));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(0, city.GetFarmReport(_x, _z).Fields);
            Assert.Equal(before, city.Money);
        }

        [Fact]
        public void AnotherFarmCannotClaimAnOccupiedField()
        {
            CitySimulation city = Create();
            int rice = BuildFarm(city, _x, BuildingModel.RiceFarm);
            int vegetables = BuildFarm(city, _x + 2, BuildingModel.VegetableFarm);
            Assert.True(city.TryAddFarmFields(rice, _x, _z + 1, _x + 1, _z + 2, _selection));
            Assert.Equal(LotIssue.Occupied, city.QuoteFarmFields(vegetables, _x + 1, _z + 1, _x + 2, _z + 1, _selection));
        }

        [Fact]
        public void RemovingConnectingFieldCascadesAndRestoresInOneUndo()
        {
            CitySimulation city = Create();
            int owner = BuildFarm(city, _x, BuildingModel.VegetableFarm);
            Assert.True(city.TryAddFarmFields(owner, _x, _z + 1, _x, _z + 3, _selection));
            var pending = new HashSet<int>();
            Assert.True(city.TryQuoteCell(_x, _z + 2, CellType.Empty, BuildingModel.Default, out int single, out _));
            int stroke = city.QuoteFarmDemolition(owner, CitySimulation.CellIndex(_x, _z + 2), city.Money, pending);
            Assert.Equal(single, stroke);
            Assert.Equal(0, city.QuoteFarmDemolition(owner, CitySimulation.CellIndex(_x, _z + 3), city.Money, pending));
            Assert.True(city.TrySetCell(_x, _z + 2, CellType.Empty));
            Assert.Equal(1, city.GetFarmReport(_x, _z).Fields);
            Assert.Equal(CellType.Empty, city.GetCell(_x, _z + 3).Type);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(owner, city.BuildingAnchorIndex(_x, _z + 3));
            Assert.Equal(3, city.GetFarmReport(_x, _z).Fields);
            Assert.True(city.TrySetCell(_x, _z, CellType.Empty));
            Assert.Equal(CellType.Empty, city.GetCell(_x, _z + 1).Type);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(3, city.GetFarmReport(_x, _z).Fields);
        }

        [Fact]
        public void TwoFarmsShareAConnectedWarehouseWithoutIncomeBeforeMarketDelivery()
        {
            CitySimulation city = Create();
            int rice = BuildFarm(city, _x, BuildingModel.RiceFarm);
            int vegetables = BuildFarm(city, _x + 4, BuildingModel.VegetableFarm);
            Assert.True(city.TryAddFarmFields(rice, _x, _z + 1, _x + 3, _z + 4, _selection));
            Assert.True(city.TryAddFarmFields(vegetables, _x + 4, _z + 1, _x + 7, _z + 4, _selection));
            Assert.True(city.GetFarmReport(_x, _z).Produced > 0);
            Assert.Equal(0, city.GetFarmReport(_x, _z).Accepted);
            Assert.Equal(-1, city.GetFarmReport(_x, _z).Warehouse);

            int warehouseX = _x + 11;
            int warehouse = CitySimulation.CellIndex(warehouseX, _z);
            Assert.True(city.TrySetCell(warehouseX, _z, CellType.CivicService, BuildingModel.FarmWarehouse));
            BuildingLot footprint = city.GetBuildingLot(warehouseX, _z);
            Assert.Equal(2, footprint.Width);
            Assert.Equal(2, footprint.Depth);
            Assert.Equal(0, city.GetFarmWarehouseReport(warehouse).Stock);
            city.Tick();
            FarmReport a = city.GetFarmReport(_x, _z), b = city.GetFarmReport(_x + 4, _z);
            Assert.Equal(warehouse, a.Warehouse);
            Assert.Equal(warehouse, b.Warehouse);
            Assert.True(a.Accepted > 0);
            Assert.True(b.Accepted > 0);
            int delivered = Math.Min(a.Produced + b.Produced, CitySimulation.FarmWarehouseCapacity);
            Assert.Equal(delivered, a.Accepted + b.Accepted);
            Assert.Equal(delivered, city.GetFarmWarehouseReport(warehouse).Stock);
            Assert.Equal(delivered, city.GetFarmWarehouseReport(warehouse).Received);
            Assert.Equal(0, city.LastBudget.FarmIncome);

            Assert.True(city.TrySetCell(_x + 8, _z - 1, CellType.Empty));
            Assert.True(city.GetFarmReport(_x, _z).Produced > 0);
            Assert.Equal(FarmDeliveryIssue.NoWarehouse, city.GetFarmReport(_x, _z).Issue);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(warehouse, city.GetFarmReport(_x, _z).Warehouse);

            Assert.True(city.TrySetCell(_x, _z - 2, CellType.Empty));
            Assert.Equal(0, city.GetFarmReport(_x, _z).Produced);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(a.Produced, city.GetFarmReport(_x, _z).Produced);
        }

        [Fact]
        public void SaveRoundTripPreservesFieldsAndRestoresSoilsFromTheMap()
        {
            CitySimulation city = Create();
            var old = city.CreateSnapshot();
            old.schemaVersion = 35;
            Assert.True(CitySimulation.TryRestore(old, out _));
            int farm = BuildFarm(city, _x, BuildingModel.RiceFarm);
            Assert.True(city.TryAddFarmFields(farm, _x, _z + 1, _x + 2, _z + 2, _selection));
            Assert.True(city.TrySetCell(_x + 11, _z, CellType.CivicService, BuildingModel.FarmWarehouse));
            FarmReport before = city.GetFarmReport(_x, _z);
            FarmSoil soil = city.GetFarmSoil(_x, _z + 1);
            var options = new JsonSerializerOptions { IncludeFields = true };
            var save = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), options), options);
            Assert.Equal(CitySimulation.CurrentSchemaVersion, save.schemaVersion);
            Assert.Equal(6, save.farmFields.Length);
            Assert.DoesNotContain(save.cells, cell => cell.Type == CellType.FarmField);
            Assert.True(CitySimulation.TryRestore(save, out CitySimulation restored));
            Assert.Equal(soil, restored.GetFarmSoil(_x, _z + 1));
            Assert.Equal(farm, restored.BuildingAnchorIndex(_x, _z + 1));
            FarmReport after = restored.GetFarmReport(_x, _z);
            Assert.Equal(before.Potential, after.Potential);
            Assert.Equal(before.Accepted, after.Accepted);
            Assert.Equal(before.Warehouse, after.Warehouse);
            save.farmFields[0].owner = -1;
            Assert.False(CitySimulation.TryRestore(save, out _));
        }

        [Fact]
        public void FarmFieldsAndCustomParkTilesSurviveTheSameSave()
        {
            CitySimulation city = Create();
            int owner = BuildFarm(city, _x, BuildingModel.RiceFarm);
            Assert.True(city.TryAddFarmFields(owner, _x, _z + 1, _x + 1, _z + 2, _selection));
            int parkX = _x + 9;
            int[] park = { CitySimulation.CellIndex(parkX, _z), CitySimulation.CellIndex(parkX, _z + 1) };
            Assert.True(city.TryBuildCustomPark(park, BuildingModel.SmallPark));
            CitySnapshot save = city.CreateSnapshot();
            Assert.Equal(CitySimulation.CurrentSchemaVersion, save.schemaVersion);
            save.schemaVersion = 37;

            Assert.True(CitySimulation.TryRestore(save, out CitySimulation restored));
            Assert.Equal(owner, restored.BuildingAnchorIndex(_x + 1, _z + 2));
            Assert.Equal(4, restored.GetFarmReport(_x, _z).Fields);
            Assert.Equal(park, restored.CustomParkAt(parkX, _z + 1).Tiles);

            save.schemaVersion = 36;
            Assert.True(CitySimulation.TryRestore(save, out restored));
            Assert.Equal(4, restored.GetFarmReport(_x, _z).Fields);
            Assert.Equal(park, restored.CustomParkAt(parkX, _z + 1).Tiles);
        }

        [Fact]
        public void FarmersChooseCropsAccordingToTheSoilYield()
        {
            Assert.True(CitySimulation.FieldYield(BuildingModel.RiceFarm, FarmSoil.Alluvial) >
                CitySimulation.FieldYield(BuildingModel.VegetableFarm, FarmSoil.Alluvial));
            Assert.True(CitySimulation.FieldYield(BuildingModel.VegetableFarm, FarmSoil.Loam) >
                CitySimulation.FieldYield(BuildingModel.RiceFarm, FarmSoil.Loam));
            Assert.Equal(1, CitySimulation.FieldYield(BuildingModel.RiceFarm, FarmSoil.Poor));
            Assert.Equal(1, CitySimulation.FieldYield(BuildingModel.VegetableFarm, FarmSoil.Poor));
        }

        private CitySimulation Create()
        {
            var city = new CitySimulation();
            var road = new List<(int, int)>();
            for (int x = _x; x <= _x + 13; x++) road.Add((x, _z - 1));
            Assert.True(city.TryBuildRoad(road, RoadType.Street));
            Assert.True(city.TrySetCell(_x, _z - 2, CellType.PowerPlant));
            return city;
        }

        private int BuildFarm(CitySimulation city, int x, BuildingModel model)
        {
            Assert.True(city.TrySetCell(x, _z, CellType.CivicService, model));
            return CitySimulation.CellIndex(x, _z);
        }

        private static (int X, int Z) FindFlatPatch()
        {
            var start = WorldTerrain.Start;
            for (int x = start.X; x < CitySimulation.GridSize - 15; x++)
            for (int z = start.Z; z < CitySimulation.GridSize - 6; z++)
            {
                bool flat = true;
                float height = WorldTerrain.SurfaceY(x, z - 2);
                for (int dx = 0; dx < 14 && flat; dx++)
                for (int dz = -2; dz < 6 && flat; dz++)
                {
                    TerrainPatch surface = WorldTerrain.GetSurface(x + dx, z + dz);
                    flat = WorldTerrain.IsLand(x + dx, z + dz) && surface.MinY == height && surface.MaxY == height;
                }
                if (flat) return (x, z);
            }
            throw new InvalidOperationException("Farm fixture needs flat land");
        }
    }
}
