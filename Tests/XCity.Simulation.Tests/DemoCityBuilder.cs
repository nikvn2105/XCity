using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;
using Xunit.Abstractions;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed partial class DemoCityBuilder
    {
        private const int TargetPopulation = 10_000;
        private const int Radius = 42;
        private const int Grid = CitySimulation.GridSize;
        private static readonly MapSpec DemoMap = new MapSpec(MapStyle.Continent, 3);
        private static readonly CellType[] Zones = { CellType.Residential, CellType.Commercial, CellType.Industrial };
        private static readonly BuildingModel[] ShoreModels =
        {
            BuildingModel.Harbor, BuildingModel.CargoPort, BuildingModel.FerryTerminal, BuildingModel.Marina,
            BuildingModel.WaterPump, BuildingModel.LargeWaterPump, BuildingModel.SewagePlant
        };

        private static readonly JsonSerializerOptions Format = new JsonSerializerOptions
        {
            IncludeFields = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault
        };
        private static string AssetPath => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "../../../../../Assets/Resources/XCityDemoCityLegacy.json"));

        private readonly ITestOutputHelper _output;
        private CitySimulation _city;
        private int _centerX, _centerZ;
        private readonly HashSet<int> _localRoads = new HashSet<int>();
        private readonly Dictionary<int, (CityCell Cell, byte Style)> _developed = new Dictionary<int, (CityCell, byte)>();
        private (int X, int Z)[] _frontage;

        public DemoCityBuilder(ITestOutputHelper output) => _output = output;

        // XCITY_WRITE_DEMO_CITY=1 regenerates the asset. Normal CI reads the shipped file.
        [Fact]
        public void BundledSampleCityHasEveryModelAndOpensAtTenThousandResidents()
        {
            try
            {
                if (Environment.GetEnvironmentVariable("XCITY_WRITE_DEMO_CITY") == "1") Regenerate();
                var snapshot = JsonSerializer.Deserialize<CitySnapshot>(File.ReadAllText(AssetPath), Format);
                UnityJsonSaveTests.LikeJsonUtility(snapshot);
                Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
                VerifyCity(loaded);
            }
            finally { WorldTerrain.Use(MapSpec.Classic); }
        }

        private void Regenerate()
        {
            WorldTerrain.Use(DemoMap);
            _city = new CitySimulation { Sandbox = true };
            (_centerX, _centerZ) = WorldTerrain.Start;
            _output.WriteLine($"City centre: {_centerX},{_centerZ}");
            Check(_city.TryGenerateStarterHighway(), "starter highway and map gates");
            BuildStreetGrid();
            BuildHighwayShowcase();
            BuildRailDistrict();
            BuildFarms();
            BuildCoast();
            BuildWaterUtilities();
            BuildOtherRoads();
            PrepareFrontage();
            BuildCivicBuildings();
            BuildTransitStops();
            BuildZonedShowcases();
            FillNeighborhoods();
            NameDistricts();
            var snapshot = SeedDevelopedBuildings();
            Assert.True(CitySimulation.TryRestore(snapshot, out var seeded, deferTraffic: true));
            VerifyCity(seeded);
            File.WriteAllText(AssetPath, JsonSerializer.Serialize(seeded.CreateSnapshot(), Format) + "\n");
        }

        private void BuildStreetGrid()
        {
            const int block = 6;
            for (int k = -Radius / block; k <= Radius / block; k++)
            {
                RoadType kind = k % 3 == 0 ? RoadType.Boulevard : RoadType.Street;
                BuildStreetRuns(Line(_centerX - Radius, _centerZ + k * block, Radius * 2 + 1), kind);
                BuildStreetRuns(Line(_centerX + k * block, _centerZ - Radius, Radius * 2 + 1, vertical: true), kind);
            }
            foreach (int road in _city.OccupiedIndices)
            {
                var (x, z) = Tile(road);
                if (_city.GetCell(x, z).Type == CellType.Road && !_city.Roads.IsHighway(x, z)) _localRoads.Add(road);
            }
        }

        private void BuildStreetRuns(IEnumerable<(int X, int Z)> points, RoadType kind)
        {
            var run = new List<(int, int)>();
            foreach (var (x, z) in points)
            {
                if (CitySimulation.IsBuildable(x, z, CellType.Road) &&
                    !_city.Roads.IsHighway(x, z) && _city.GetCell(x, z).Type is CellType.Empty or CellType.Road)
                    run.Add((x, z));
                else Flush();
            }
            Flush();

            void Flush()
            {
                if (run.Count > 0) _city.TryBuildRoad(run, kind);
                run.Clear();
            }
        }

        private void PrepareFrontage()
        {
            _frontage = Nearby(Radius).Where(p => _city.GetCell(p.X, p.Z).Type == CellType.Empty &&
                _city.BuildingAccessRoad(p.X, p.Z) >= 0 &&
                CitySimulation.IsBuildable(p.X, p.Z, CellType.Residential)).ToArray();
            _output.WriteLine($"{_frontage.Length} developable roadside tiles");
        }

        private void BuildCivicBuildings()
        {
            var buildings = Enum.GetValues<BuildingModel>().Where(model =>
                BuildingCatalog.Get(model).Type is CellType.PowerPlant or CellType.CivicService or CellType.School &&
                model is not (BuildingModel.RailStation or BuildingModel.MetroStation or BuildingModel.BusStop or
                    BuildingModel.RiceFarm or BuildingModel.VegetableFarm or BuildingModel.FarmWarehouse or BuildingModel.RiceMill) &&
                !ShoreModels.Contains(model))
                .OrderByDescending(model => BuildingCatalog.Footprint(model).Width * BuildingCatalog.Footprint(model).Depth);

            foreach (var model in buildings)
            {
                var type = BuildingCatalog.Get(model).Type;
                var place = PlaceFrontage(type, model, type == CellType.PowerPlant || GarbageCatalog.IsFacility(model)
                    ? CellType.Industrial : CellType.Empty);
                if (model == BuildingModel.WastewaterWorks)
                {
                    Check(_city.TryInstallUtilityModule(place.X, place.Z), "wastewater module");
                    _city.TrySetUtilityOutput(place.X, place.Z, 160);
                }
                if (type != CellType.School) continue;
                Check(ExtendSchool(place), $"school wing {model}");
            }

            foreach (var model in new[] { BuildingModel.SmallPark, BuildingModel.Plaza })
            {
                var p = _frontage.First(p => _city.GetCell(p.X, p.Z).Type == CellType.Empty &&
                    _city.GetCell(p.X + 1, p.Z).Type == CellType.Empty &&
                    CitySimulation.IsBuildable(p.X + 1, p.Z, CellType.CivicService) &&
                    _city.QuoteCustomPark(new[] { Index(p.X, p.Z), Index(p.X + 1, p.Z) }, model).Issue == CustomParkIssue.None);
                Check(_city.TryBuildCustomPark(new[] { Index(p.X, p.Z), Index(p.X + 1, p.Z) }, model), $"custom {model}");
            }
        }

        private bool ExtendSchool((int X, int Z) campus)
        {
            var lot = _city.GetBuildingLot(campus.X, campus.Z);
            for (int x = lot.MinX - 1; x <= lot.MaxX + 1; x++)
            for (int z = lot.MinZ - 1; z <= lot.MaxZ + 1; z++)
                if (_city.TryExtendSchool(campus.X, campus.Z, x, z)) return true;
            return false;
        }

        private (int X, int Z) PlaceFrontage(CellType type, BuildingModel model, CellType neighborhood, int size = 1,
            byte style = 0, Density density = Density.Low)
        {
            foreach (var p in Frontage(neighborhood))
            {
                if (_city.GetCell(p.X, p.Z).Type != CellType.Empty) continue;
                bool placed = size > 1
                    ? _city.TryBuildLot(p.X, p.Z, type, model, new BuildingFootprint(size, size), style, density)
                    : _city.TrySetCell(p.X, p.Z, type, model);
                if (placed) return p;
            }
            throw new InvalidOperationException($"No site for {type}/{model}, {density}, {size}×{size}, style {style}.");
        }

        private IEnumerable<(int X, int Z)> Frontage(CellType quarter) => quarter switch
        {
            CellType.Industrial => _frontage.OrderBy(p => Distance(p, (_centerX + 28, _centerZ - 24))),
            CellType.Commercial => _frontage.OrderBy(p => Distance(p, (_centerX - 12, _centerZ - 10))),
            CellType.Residential => _frontage.OrderBy(p => Distance(p, (_centerX + 7, _centerZ + 17))),
            _ => _frontage
        };

        private void BuildZonedShowcases()
        {
            foreach (CellType type in Zones)
            for (int size = 4; size >= 2; size--)
            foreach (Density density in Enum.GetValues<Density>())
            {
                if (!CitySimulation.IsZoneLotSize(type, density, size)) continue;
                for (int choice = 1; choice <= BuildingStyleCatalog.ZoneLotStyleCount(type, size); choice++)
                    PlaceFrontage(type, BuildingModel.Default, type, size,
                        BuildingStyleCatalog.ZoneLotStyleId(type, size, choice), density);
            }

            foreach (BuildingModel model in Enum.GetValues<BuildingModel>().Skip(1))
            {
                CellType type = BuildingCatalog.Get(model).Type;
                if (!Zones.Contains(type)) continue;
                Density density = BuildingCatalog.DensityOf(model);
                for (byte style = 1; style <= BuildingStyleCatalog.Count(type, model, density); style++)
                    SeedOneTile(PlaceFrontage(type, model, type), type, model, density, style);
            }
            foreach (CellType type in Zones)
            foreach (Density density in Enum.GetValues<Density>())
            {
                if (type == CellType.Industrial && density != Density.Low) continue;
                for (byte style = 1; style <= BuildingStyleCatalog.Count(type, BuildingModel.Default, density); style++)
                    SeedOneTile(PlaceFrontage(type, BuildingModel.Default, type), type, BuildingModel.Default, density, style);
            }
            BuildNarrowHousing();
        }

        private void BuildNarrowHousing()
        {
            var plan = new List<ZonedPlot>();
            var issues = new Dictionary<int, ResidentialBrushIssue>();
            foreach (Density density in new[] { Density.Low, Density.Medium })
            for (byte style = 1; style <= BuildingStyleCatalog.Count(CellType.Residential, BuildingModel.Default, density); style++)
            {
                bool placed = false;
                foreach (var p in Frontage(CellType.Residential))
                {
                    if (_city.GetCell(p.X, p.Z).Type != CellType.Empty) continue;
                    foreach (var (dx, dz) in new[] { (0, -1), (0, 1), (1, 0), (-1, 0) })
                    {
                        _city.PlanResidentialZone(p.X, p.Z, p.X + dx, p.Z + dz, density, plan, issues);
                        if (plan.Count != 1 || plan[0].Lot.Width * plan[0].Lot.Depth != 2) continue;
                        Check(_city.TryPaintResidentialZone(p.X, p.Z, p.X + dx, p.Z + dz, density, plan, issues),
                            $"narrow housing {density}/{style}");
                        var plot = plan[0];
                        var cell = _city.GetCell(plot.X, plot.Z);
                        var developed = CitySimulation.ZoneLotModel(CellType.Residential, density);
                        cell.Level = developed.Level;
                        cell.Height = developed.Height;
                        _developed.Add(Index(plot.X, plot.Z), (cell, style));
                        placed = true;
                        break;
                    }
                    if (placed) break;
                }
                Check(placed, $"narrow housing {density}/{style}");
            }
        }

        private void FillNeighborhoods()
        {
            int population = _city.Population + _developed.Values
                .Where(entry => entry.Cell.Type == CellType.Residential).Sum(entry => BuildingCatalog.Residents(entry.Cell));
            var residential = Frontage(CellType.Residential).Concat(_frontage).Distinct().ToArray();
            int ordinal = 0;
            foreach (var p in residential)
            {
                if (population >= TargetPopulation) break;
                if (_city.GetCell(p.X, p.Z).Type != CellType.Empty) continue;
                int distance = Distance(p, (_centerX + 6, _centerZ + 8));
                BuildingModel model = distance < 22 || population < TargetPopulation - 1300 && ordinal % 4 != 0
                    ? BuildingModel.Apartment : ordinal % 3 == 0 ? BuildingModel.Villa : BuildingModel.RowHouse;
                if (!_city.TrySetCell(p.X, p.Z, CellType.Residential, model)) continue;
                Density density = BuildingCatalog.DensityOf(model);
                population += SeedOneTile(p, CellType.Residential, model, density, 0);
                ordinal++;
            }
            Check(population >= TargetPopulation, "enough housing for 10,000 residents");
            for (int i = 0; i < 100; i++)
            {
                CellType type = i % 3 == 0 ? CellType.Industrial : CellType.Commercial;
                BuildingModel model = type == CellType.Industrial ? BuildingModel.Factory :
                    i % 3 == 1 ? BuildingModel.OfficeTower : BuildingModel.Market;
                SeedOneTile(PlaceFrontage(type, model, type), type, model, BuildingCatalog.DensityOf(model), 0);
            }
        }

        private int SeedOneTile((int X, int Z) p, CellType type, BuildingModel model, Density density, byte style)
        {
            var cell = CitySimulation.ZoneLotModel(type, density);
            cell.Model = model;
            if (model != BuildingModel.Default) cell.Height = BuildingCatalog.Get(model).Height;
            _developed.Add(Index(p.X, p.Z), (cell, style));
            return BuildingCatalog.Residents(cell);
        }

        private CitySnapshot SeedDevelopedBuildings()
        {
            var snapshot = _city.CreateSnapshot();
            var styles = (snapshot.buildingStyles ?? Array.Empty<SavedBuildingStyle>()).ToDictionary(s => s.index);
            for (int i = 0; i < snapshot.cells.Length; i++)
            {
                int index = snapshot.cellIndices[i];
                if (!_developed.TryGetValue(index, out var entry)) continue;
                snapshot.cells[i] = entry.Cell;
                if (entry.Style != 0) styles[index] = new SavedBuildingStyle { index = index, style = entry.Style };
            }
            snapshot.buildingStyles = styles.Values.OrderBy(style => style.index).ToArray();
            SeedCargo(snapshot);
            return snapshot;
        }

        private void SeedCargo(CitySnapshot snapshot)
        {
            int port = _city.MarinePorts.Single(_city.HasPortYards);
            snapshot.portYardStock = new[] { new PortYardStock { port = port, imports = 12, exports = 4 } };
            var line = _city.RailRoutes.Single(r => r.Freight);
            int a = line.Stations[0], b = line.Stations[1];
            int[] factories = _developed.Where(p => p.Value.Cell.Model == BuildingModel.Factory)
                .Select(p => p.Key).OrderBy(i => Distance(Tile(i), Tile(a))).Take(6).ToArray();
            int[] stores = _developed.Where(p => p.Value.Cell.Model == BuildingModel.Market)
                .Select(p => p.Key).OrderBy(i => Distance(Tile(i), Tile(b))).Take(6).ToArray();
            snapshot.railShipments = Enumerable.Range(0, Math.Min(factories.Length, stores.Length)).Select(i =>
            {
                int from = i < 3 ? a : b, to = i < 3 ? b : a;
                var factory = Tile(factories[i]);
                var shop = Tile(stores[i]);
                return new RailShipment
                {
                    route = line.Id, factory = factories[i], shop = stores[i], origin = from, destination = to,
                    firstRoad = _city.BuildingAccessRoad(factory.X, factory.Z),
                    lastRoad = _city.BuildingAccessRoad(shop.X, shop.Z),
                    phase = RailShipmentPhase.Waiting
                };
            }).ToArray();
        }

        private void NameDistricts()
        {
            var center = (_centerX, _centerZ);
            var residential = (_centerX + 8, _centerZ + 20);
            var industry = (_centerX + 28, _centerZ - 24);
            var core = Nearby(Radius).Where(p => _city.GetCell(p.X, p.Z).Type != CellType.Empty).ToArray();
            Paint("Trung tâm", core.Where(p => Distance(p, center) <= Distance(p, residential) &&
                Distance(p, center) <= Distance(p, industry)));
            Paint("Khu dân cư", core.Where(p => Distance(p, residential) < Distance(p, center) &&
                Distance(p, residential) <= Distance(p, industry)));
            Paint("Khu công nghiệp", core.Where(p => Distance(p, industry) < Distance(p, center) &&
                Distance(p, industry) < Distance(p, residential)));

            var port = Tile(_city.MarinePorts.Single(_city.HasPortYards));
            var coast = Nearby(500).Where(p => Distance(p, port) <= 8 &&
                _city.GetCell(p.X, p.Z).Type != CellType.Empty);
            Paint("Cảng hàng", coast);

            void Paint(string name, IEnumerable<(int X, int Z)> points)
            {
                int district = _city.CreateDistrict();
                Check(district > 0 && _city.RenameDistrict(district, name) &&
                    _city.TryPaintDistrict(points.Select(p => Index(p.X, p.Z)), district), $"district {name}");
            }
        }

        private void VerifyCity(CitySimulation city)
        {
            Assert.True(city.Sandbox);
            Assert.Equal(DemoMap, city.Map);
            Assert.Equal(0, city.DroppedCellsOnLoad);
            Assert.InRange(city.Population, TargetPopulation, TargetPopulation + 59);
            var cells = city.OccupiedIndices.Select(i => { var (x, z) = Tile(i); return city.GetCell(x, z); }).ToArray();
            foreach (BuildingModel model in Enum.GetValues<BuildingModel>().Skip(1))
            {
                var examples = cells.Where(c => c.Model == model).ToArray();
                Assert.NotEmpty(examples);
                CellType type = BuildingCatalog.Get(model).Type;
                Density density = BuildingCatalog.DensityOf(model);
                for (int style = 1; style <= BuildingStyleCatalog.Count(type, model, density); style++)
                    Assert.Contains(examples, c => c.Style == style && c.Level > 0);
            }
            foreach (CellType type in Zones)
            foreach (Density density in Enum.GetValues<Density>())
            {
                if (type != CellType.Industrial || density == Density.Low)
                    for (int style = 1; style <= BuildingStyleCatalog.Count(type, BuildingModel.Default, density); style++)
                        Assert.Contains(cells, c => c.Type == type && c.Model == BuildingModel.Default && !c.HasBuildingLot &&
                            c.Style == style && BuildingStyleCatalog.DensityFor(c) == density);
                for (int size = 2; size <= 4; size++)
                {
                    if (!CitySimulation.IsZoneLotSize(type, density, size)) continue;
                    for (int choice = 1; choice <= BuildingStyleCatalog.ZoneLotStyleCount(type, size); choice++)
                    {
                        byte style = BuildingStyleCatalog.ZoneLotStyleId(type, size, choice);
                        Assert.Contains(cells, c => c.Type == type && c.LotWidth == size && c.LotDepth == size &&
                            c.Style == style && CitySimulation.ZoneLotDensity(c) == density);
                    }
                }
            }
            foreach (var density in new[] { Density.Low, Density.Medium })
            for (int style = 1; style <= BuildingStyleCatalog.Count(CellType.Residential, BuildingModel.Default, density); style++)
                Assert.Contains(cells, c => c.Type == CellType.Residential && c.LotWidth == 1 && c.LotDepth == 2 &&
                    c.Style == style && CitySimulation.ZoneLotDensity(c) == density);
            foreach (BuildingModel school in new[] { BuildingModel.Preschool, BuildingModel.PrimarySchool,
                BuildingModel.HighSchool, BuildingModel.University })
                Assert.Contains(cells, c => c.Model == school && c.HasSchoolWing);
            foreach (RoadType road in Enum.GetValues<RoadType>())
                Assert.Contains(cells, c => c.Type == CellType.Road && c.RoadType == road);
            Assert.Contains(cells, c => c.Type == CellType.Sidewalk);
            Assert.Contains(cells, c => c.IsBridge);
            Assert.Contains(cells, c => c.AvenueOverpassStep != 0);
            Assert.Equal(2, city.MapGates.Count);
            Assert.NotEmpty(city.ElevatedHighways);
            Assert.NotEmpty(city.HighwayRamps);
            Assert.Contains(city.BusRoutes, r => r.Path != null);
            Assert.Contains(city.MetroRoutes, r => r.Path != null);
            Assert.Contains(city.RailRoutes, r => r.Active && r.SecondActive && !r.Freight);
            Assert.Contains(city.RailRoutes, r => r.Active && r.SecondActive && r.Freight);
            Assert.NotEmpty(city.RailShipments);
            Assert.Contains(city.FerryRoutes, r => r.Path != null);
            Assert.Contains(cells, c => c.Type == CellType.RailYard);
            Assert.Contains(cells, c => c.Type == CellType.PortYard);
            var snapshot = city.CreateSnapshot();
            Assert.NotEmpty(snapshot.farmFields);
            Assert.Equal(2, snapshot.highwayRamps.Length);
            Assert.NotEmpty(snapshot.diamondInterchanges);
            Assert.NotEmpty(snapshot.trafficLights);
            Assert.NotEmpty(snapshot.districts);
            Assert.Equal(0, city.UnpoweredZones);
            foreach (int index in city.OccupiedIndices)
            {
                var (x, z) = Tile(index);
                if (city.GetCell(x, z).Type != CellType.Residential) continue;
                Check(city.HasWater(x, z) && city.HasSewage(x, z), $"water and sewage at {x},{z}");
            }
            _output.WriteLine($"Sample restored with {city.Population:N0} people, {cells.Length:N0} occupied tiles, " +
                $"{city.RailRoutes.Count} rail lines, {city.ElevatedHighways.Count} elevated highway spans, " +
                $"{city.UnpoweredZones} zones without power. Water: {city.WaterNetworkTotals()}.");
        }

        private IEnumerable<(int X, int Z)> Nearby(int radius)
        {
            var points = new List<(int X, int Z)>();
            for (int x = Math.Max(5, _centerX - radius); x <= Math.Min(Grid - 6, _centerX + radius); x++)
            for (int z = Math.Max(5, _centerZ - radius); z <= Math.Min(Grid - 6, _centerZ + radius); z++)
                points.Add((x, z));
            return points.OrderBy(p => Distance(p, (_centerX, _centerZ)));
        }

        private static int Distance((int X, int Z) a, (int X, int Z) b) =>
            Math.Abs(a.X - b.X) + Math.Abs(a.Z - b.Z);
        private static int Index(int x, int z) => CitySimulation.CellIndex(x, z);
        private static (int X, int Z) Tile(int index) => (index / Grid, index % Grid);
        private static IEnumerable<(int X, int Z)> Line(int x, int z, int length, bool vertical = false) =>
            Enumerable.Range(0, length).Select(i => vertical ? (x, z + i) : (x + i, z));
        private static void Check(bool condition, string feature) => Assert.True(condition, $"Could not build {feature}.");
    }
}
