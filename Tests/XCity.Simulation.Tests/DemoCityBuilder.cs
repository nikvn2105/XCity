using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using Xunit.Abstractions;

namespace XCity.Tests
{
    // Builds the bundled sample city (Resources/XCityDemoCity.json) on a hilly Continent map:
    // a downtown of towers and landmarks, apartment and row-house rings, villas on the edge,
    // an industrial quarter, boulevard spines, parks and services spread by coverage radius,
    // pumps along the river. Run with XCITY_WRITE_DEMO_CITY=1; otherwise it only checks the build.
    [Collection("WorldMap")]
    public sealed class DemoCityBuilder
    {
        private const int Seed = 3;
        private const int Radius = 46;
        private const int Block = 4;
        private readonly ITestOutputHelper _output;

        public DemoCityBuilder(ITestOutputHelper output) => _output = output;

        [Fact]
        public void BuildSampleCity()
        {
            bool write = Environment.GetEnvironmentVariable("XCITY_WRITE_DEMO_CITY") == "1";
            if (!write) return;
            var spec = new MapSpec(MapStyle.Continent, Seed);
            WorldTerrain.Use(spec);
            try
            {
                var city = new CitySimulation { Sandbox = true };
                var (cx, cz) = WorldTerrain.Start;

                // Streets every 4 cells; every 4th line is a tree-lined boulevard.
                for (int k = -Radius / Block; k <= Radius / Block; k++)
                {
                    RoadType type = k % 4 == 0 ? RoadType.Boulevard : RoadType.Street;
                    BuildLine(city, cx + k * Block, cz - Radius, cx + k * Block, cz + Radius, type);
                    BuildLine(city, cx - Radius, cz + k * Block, cx + Radius, cz + k * Block, type);
                }

                var lots = new List<(int X, int Z)>();
                for (int x = cx - Radius; x <= cx + Radius; x++)
                for (int z = cz - Radius; z <= cz + Radius; z++)
                    if (city.GetCell(x, z).Type == CellType.Empty && city.Roads.HasRoadAccess(x, z) &&
                        CitySimulation.IsBuildable(x, z, CellType.Residential))
                        lots.Add((x, z));
                var used = new HashSet<(int, int)>();
                int Ring((int X, int Z) p) => Math.Max(Math.Abs(p.X - cx), Math.Abs(p.Z - cz));
                bool Industrial((int X, int Z) p) => p.X - cx > 18 && p.Z - cz < -18;

                bool Place((int X, int Z) p, BuildingModel model)
                {
                    if (used.Contains(p)) return false;
                    var type = model == BuildingModel.GasPlant || model == BuildingModel.WindPlant ? CellType.PowerPlant
                        : BuildingCatalog.Get(model).Type;
                    if (!city.TrySetCell(p.X, p.Z, type, model)) return false;
                    used.Add(p);
                    return true;
                }

                // Pumps on the upstream reach, sewage far down the river so its waste flows away from the intakes.
                var river = new List<((int X, int Z) Lot, int Mouth)>();
                foreach (var p in lots.Where(p => city.CanPlaceWaterfront(p.X, p.Z, BuildingModel.WaterPump)))
                {
                    CitySimulation.TryHarborFacing(p.X, p.Z, out _, out int wx, out int wz, seaOnly: false);
                    if (WorldTerrain.WaterKind(wx, wz) == WaterKind.River) river.Add((p, StepsToMouth(wx, wz)));
                }
                river.Sort((a, b) => b.Mouth.CompareTo(a.Mouth));
                int reach = river.Count * 2 / 5;
                for (int i = 0; i < reach; i++)
                {
                    Place(river[i].Lot, BuildingModel.WaterPump);
                    Place(river[river.Count - 1 - i].Lot, BuildingModel.SewagePlant);
                }
                var center = lots.OrderBy(Ring).Take(12).ToList();
                foreach (var model in new[] { BuildingModel.ClockTower, BuildingModel.CityTheatre, BuildingModel.HistoryMuseum,
                    BuildingModel.Plaza, BuildingModel.Plaza })
                    foreach (var p in center) if (Place(p, model)) break;

                var services = new (BuildingModel Model, int Spacing)[]
                {
                    (BuildingModel.PrimarySchool, 10), (BuildingModel.HighSchool, 16), (BuildingModel.University, 40),
                    (BuildingModel.PoliceStation, 14), (BuildingModel.FireStation, 14), (BuildingModel.Hospital, 18),
                    (BuildingModel.SmallPark, 7), (BuildingModel.LargePark, 22), (BuildingModel.BotanicalGarden, 40),
                };
                foreach (var (model, spacing) in services)
                {
                    var placed = new List<(int X, int Z)>();
                    foreach (var p in lots.OrderBy(p => (p.X * 7919 + p.Z * 104729) % 9973))
                    {
                        if (Industrial(p) || placed.Any(q => Math.Abs(q.X - p.X) + Math.Abs(q.Z - p.Z) < spacing)) continue;
                        if (Place(p, model)) placed.Add(p);
                    }
                }

                // Industry: power, garbage and factories in one quarter.
                var industry = lots.Where(Industrial).ToList();
                int consumers = lots.Count;
                int plants = consumers / 160 + 3, garbage = consumers / 360 + 1;
                foreach (var p in industry)
                {
                    if (plants > 0 && Place(p, plants % 3 == 0 ? BuildingModel.WindPlant : BuildingModel.GasPlant)) plants--;
                    else if (garbage > 0 && Place(p, garbage % 2 == 0 ? BuildingModel.RecyclingCentre : BuildingModel.Incinerator)) garbage--;
                }
                var factories = new[] { BuildingModel.Factory, BuildingModel.Warehouse, BuildingModel.Workshop };
                for (int i = 0; i < industry.Count; i++) Place(industry[i], factories[i % 3]);

                // Zoning rings.
                for (int i = 0; i < lots.Count; i++)
                {
                    var p = lots[i];
                    int r = Ring(p);
                    BuildingModel model = r < 9 ? new[] { BuildingModel.OfficeTower, BuildingModel.ShoppingMall, BuildingModel.Office, BuildingModel.HighStreet }[i % 4]
                        : r < 20 ? (i % 4 == 0 ? BuildingModel.HighStreet : i % 7 == 0 ? BuildingModel.NightMarket : BuildingModel.Apartment)
                        : r < 34 ? (i % 6 == 0 ? BuildingModel.Market : i % 9 == 0 ? BuildingModel.Workshop : BuildingModel.RowHouse)
                        : (i % 8 == 0 ? BuildingModel.Market : BuildingModel.Villa);
                    Place(p, model);
                }

                int ticks = 0;
                while (city.Population < 10000 && ticks < 6000) { city.Tick(); ticks++; }
                _output.WriteLine($"Seed {Seed}: {lots.Count} lots, {used.Count} built, {ticks} ticks, {city.Population} people, " +
                    $"happiness {city.AverageHappiness}, river lots {river.Count}, pumps/sewage {reach}, unpowered {city.UnpoweredZones}");

                CitySnapshot snapshot = city.CreateSnapshot();
                string path = System.IO.Path.Combine(AppContext.BaseDirectory, "../../../../../Assets/Resources/XCityDemoCity.json");
                System.IO.File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(snapshot,
                    new System.Text.Json.JsonSerializerOptions { IncludeFields = true }));
                Assert.True(city.Population > 5000);
            }
            finally { WorldTerrain.Use(MapSpec.Classic); }
        }

        private static int StepsToMouth(int x, int z)
        {
            int steps = 0;
            for (int next = WorldTerrain.Downstream(x, z); next >= 0 && steps < 4096; steps++)
                next = WorldTerrain.Downstream(next / CitySimulation.GridSize, next % CitySimulation.GridSize);
            return steps;
        }

        private static void BuildLine(CitySimulation city, int x0, int z0, int x1, int z1, RoadType type)
        {
            // Build in runs so water or cliffs split the street instead of stopping it.
            var run = new List<(int X, int Z)>();
            int dx = Math.Sign(x1 - x0), dz = Math.Sign(z1 - z0);
            for (int x = x0, z = z0; ; x += dx, z += dz)
            {
                if (CitySimulation.IsBuildable(x, z, CellType.Road)) run.Add((x, z));
                else Flush();
                if (x == x1 && z == z1) break;
            }
            Flush();

            void Flush()
            {
                if (run.Count > 0) city.TryBuildRoad(run, type);
                run.Clear();
            }
        }
    }
}
