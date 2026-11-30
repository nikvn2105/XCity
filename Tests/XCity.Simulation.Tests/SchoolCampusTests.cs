using System;
using System.Collections.Generic;
using System.Text.Json;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class SchoolCampusTests : IDisposable
    {
        public SchoolCampusTests() => WorldTerrain.Use(MapSpec.Classic);
        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Theory]
        [InlineData(BuildingModel.Preschool, 1, 1, 0, 60, 80)]
        [InlineData(BuildingModel.PrimarySchool, 2, 2, 3, 180, 240)]
        [InlineData(BuildingModel.HighSchool, 3, 2, 1, 360, 480)]
        [InlineData(BuildingModel.HighSchool, 3, 2, 2, 360, 480)]
        [InlineData(BuildingModel.University, 4, 3, 0, 700, 940)]
        [InlineData(BuildingModel.University, 4, 3, 3, 700, 940)]
        public void SchoolAndWingShareOneAnchorAndKeepTheOriginalFacing(BuildingModel model, int width, int depth,
            int facing, int seats, int expandedSeats)
        {
            var (x, z) = WorldTerrain.Start;
            var city = new CitySimulation { Sandbox = true };
            var (dx, dz) = facing switch { 1 => (1, 0), 2 => (0, -1), 3 => (-1, 0), _ => (0, 1) };
            Assert.True(city.TrySetCell(x + dx, z + dz, CellType.Road));
            Assert.True(city.TrySetCell(x, z, CellType.School, model));
            var campus = city.GetBuildingLot(x, z);
            Assert.Equal((facing & 1) == 0 ? width : depth, campus.Width);
            Assert.Equal((facing & 1) == 0 ? depth : width, campus.Depth);
            Assert.Equal(seats, CitySimulation.SchoolSeats(city.GetCell(x, z)));
            Assert.Equal(LotIssue.Frontage, city.QuoteSchoolWing(x, z, x + dx, z + dz, out _, out _));

            var (siteX, siteZ) = facing switch
            {
                0 => (campus.MinX, campus.MinZ - 1),
                1 => (campus.MinX - 1, campus.MinZ),
                2 => (campus.MaxX, campus.MaxZ + 1),
                _ => (campus.MaxX + 1, campus.MaxZ)
            };
            Assert.Equal(LotIssue.None, city.QuoteSchoolWing(x, z, siteX, siteZ, out BuildingLot wing, out _));
            Assert.True(city.TryExtendSchool(x, z, siteX, siteZ));
            CityCell school = city.GetCell(x, z);
            Assert.Equal(facing, city.SchoolFacing(x, z, school));
            Assert.Equal(expandedSeats, CitySimulation.SchoolSeats(school));
            Assert.Equal(BuildingCatalog.ServiceUpkeep(model) + CitySimulation.SchoolWing(model).Upkeep, city.BuildingServiceUpkeep(school));
            Assert.Equal(CitySimulation.CellIndex(x + dx, z + dz), city.BuildingAccessRoad(x, z));
            Assert.Equal(CitySimulation.CellIndex(x, z), city.BuildingAnchorIndex(siteX, siteZ));
            Assert.False(city.TrySetCell(siteX, siteZ, CellType.Road));
            Assert.False(city.TryExtendSchool(x, z, siteX, siteZ));
            Assert.Equal(CitySimulation.SchoolWing(model).Length, wing.Width * wing.Depth);

            var json = new JsonSerializerOptions { IncludeFields = true };
            CitySnapshot saved = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), json), json);
            Assert.Equal(CitySimulation.CurrentSchemaVersion, saved.schemaVersion);
            Assert.Equal(2, saved.cells.Length);
            Assert.True(CitySimulation.TryRestore(saved, out CitySimulation restored));
            Assert.Equal(CitySimulation.CellIndex(x, z), restored.BuildingAnchorIndex(siteX, siteZ));
            Assert.Equal((byte)(facing + 1), restored.GetCell(x, z).SchoolFront);
            saved.schemaVersion = 35;
            Assert.True(CitySimulation.TryRestore(saved, out var legacy));
            Assert.Equal(expandedSeats, CitySimulation.SchoolSeats(legacy.GetCell(x, z)));

            Assert.True(restored.TrySetCell(siteX, siteZ, CellType.Empty));
            Assert.Equal(CellType.Empty, restored.GetCell(siteX, siteZ).Type);
            Assert.Equal(seats, CitySimulation.SchoolSeats(restored.GetCell(x, z)));
            Assert.True(restored.TryUndoBuild());
            Assert.Equal(expandedSeats, CitySimulation.SchoolSeats(restored.GetCell(x, z)));

            Assert.True(restored.TrySetCell(x, z, CellType.Empty));
            Assert.Equal(CellType.Empty, restored.GetCell(x, z).Type);
            Assert.Equal(CellType.Empty, restored.GetCell(siteX, siteZ).Type);
            Assert.True(restored.TryUndoBuild());
            Assert.Equal(expandedSeats, CitySimulation.SchoolSeats(restored.GetCell(x, z)));
            Assert.Equal(CellType.BuildingPart, restored.GetCell(siteX, siteZ).Type);
        }

        [Fact]
        public void ExpansionAllocatesExtraSeatsAndKeepsExistingDeliveryRadius()
        {
            var (x, z) = NetworkTests.FindLand(190, 20, 20);
            x += 8;
            z += 8;
            var cells = new Dictionary<(int, int), CityCell>
            {
                [(x, z + 1)] = NetworkTests.Road,
                [(x - 1, z + 1)] = NetworkTests.Plant,
                [(x, z)] = new CityCell
                {
                    Type = CellType.School, Model = BuildingModel.PrimarySchool, Level = 1, Height = 3f,
                    LotWidth = 2, LotDepth = 2
                }
            };
            for (int dx = -5; dx < 0; dx++)
            for (int dz = -3; dz <= 3; dz++)
                if (!cells.ContainsKey((x + dx, z + dz)))
                    cells[(x + dx, z + dz)] = new CityCell { Type = CellType.Residential, Level = 3, Height = 5f };

            var city = NetworkTests.City(cells);
            int before = city.GetSchoolStudents(x, z), beforeUnplaced = city.GetSchoolUnplacedStudents(x, z);
            Assert.Equal(180, before);
            Assert.True(city.TryExtendSchool(x, z, x, z - 2));
            Assert.Equal(234, city.GetSchoolStudents(x, z));
            Assert.Equal(beforeUnplaced - 54, city.GetSchoolUnplacedStudents(x, z));
            city.Tick();
            Assert.Equal(city.BuildingServiceUpkeep(city.GetCell(x, z)), city.LastBudget.Education);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(before, city.GetSchoolStudents(x, z));
        }

        [Fact]
        public void LegacySchoolDoesNotClaimExistingNeighborsAndCanBeExpanded()
        {
            var (x, z) = WorldTerrain.Start;
            CitySimulation city = NetworkTests.City(new Dictionary<(int, int), CityCell>
            {
                [(x, z + 1)] = NetworkTests.Road,
                [(x + 1, z)] = NetworkTests.Plant,
                [(x, z)] = new CityCell { Type = CellType.School, Model = BuildingModel.University, Level = 1, Height = 5f }
            });
            CitySnapshot snapshot = city.CreateSnapshot();
            snapshot.schemaVersion = 34;
            Assert.True(CitySimulation.TryRestore(snapshot, out city));
            Assert.Equal(1, city.GetBuildingLot(x, z).Width);
            Assert.Equal(CellType.PowerPlant, city.GetCell(x + 1, z).Type);
            Assert.Equal(LotIssue.Adjacent, city.QuoteSchoolWing(x, z, x - 1, z - 1, out _, out _));
            Assert.Equal(LotIssue.Occupied, city.QuoteSchoolWing(x, z, x + 1, z, out _, out _));
            Assert.False(city.TryExtendSchool(x, z, -1, z));
            int before = city.Money;
            Assert.True(city.TryExtendSchool(x, z, x, z - 1));
            Assert.Equal(before - CitySimulation.SchoolWing(BuildingModel.University).Cost, city.Money);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(before, city.Money);
            Assert.Equal(CellType.Empty, city.GetCell(x, z - 1).Type);
            Assert.Equal(700, CitySimulation.SchoolSeats(city.GetCell(x, z)));
        }
    }
}
