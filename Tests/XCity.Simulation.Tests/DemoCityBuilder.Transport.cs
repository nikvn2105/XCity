using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    public sealed partial class DemoCityBuilder
    {
        private (int X, int Z) FlatSite(int width, int depth, int radius = 140)
        {
            foreach (var p in Nearby(radius))
            {
                if (p.X + width >= Grid || p.Z + depth >= Grid) continue;
                float elevation = WorldTerrain.SurfaceY(p.X, p.Z);
                bool fits = true;
                for (int x = p.X; x < p.X + width && fits; x++)
                for (int z = p.Z; z < p.Z + depth && fits; z++)
                    fits = WorldTerrain.IsLand(x, z) && !WorldTerrain.IsSlope(x, z) &&
                        WorldTerrain.SurfaceY(x, z) == elevation && _city.GetCell(x, z).Type == CellType.Empty &&
                        _city.ElevatedHighwayAt(x, z) == 0 && _city.PresetRampAt(x, z) == null &&
                        _city.DiamondAt(x, z) == null;
                if (fits) return p;
            }
            throw new InvalidOperationException($"No clear, flat parcel of {width}×{depth}.");
        }

        private void BuildHighwayShowcase()
        {
            var (x, z) = FlatSite(61, 20, 240);
            int a = x + 1, b = x + 59, center = z + 9;
            Check(_city.TryBuildSegment(new RoadSegment(a + .5f, center + .5f, (a + b) * .5f + .5f,
                center + .5f, b + .5f, center + .5f, RoadType.Highway), out _), "highway showcase");
            Check(_city.TryBuildDiamond(x + 17, center),
                $"diamond interchange at {x + 17},{center}: {_city.QuoteDiamond(x + 17, center, out _)}");
            const int offset = CitySimulation.OverpassLength / 2;
            int road = center - 7, north = center + 7;
            Check(_city.TryBuildRoad(Line(x + 33, road, 26), RoadType.Street) &&
                _city.TryBuildRoad(Line(x + 33, north, 26), RoadType.Street), "collector roads");
            Check(_city.TryBuildAutomaticFreeRamp(x + 29, center - 1, false, false, x + 54, road),
                $"highway exit: {_city.QuoteAutomaticFreeRamp(x + 29, center - 1, false, false, x + 54, road, out _, out _)}");
            Check(_city.TryBuildAutomaticFreeRamp(x + 36, center + 1, false, true, x + 56, north),
                $"highway entrance: {_city.QuoteAutomaticFreeRamp(x + 36, center + 1, false, true, x + 56, north, out _, out _)}");
            ConnectRoad(x + 17, center - offset);
            ConnectRoad(x + 17, center + offset);
            ConnectRoad(x + 58, road);
            ConnectRoad(x + 58, north);
        }

        private void BuildRailDistrict()
        {
            foreach (bool freight in new[] { false, true })
            {
                var (x, z) = FlatSite(17, 9);
                z += 4;
                int a = x + 3, b = x + 13;
                Check(_city.TryBuildRoad(Line(x, z + 2, 17), RoadType.Street), "rail district road");
                Check(_city.TryBuildThroughRailStation(a, z, freight) &&
                    _city.TryBuildThroughRailStation(b, z, freight), "through rail stations");
                Check(_city.TryBuildRail(Line(a + 1, z + 1, 9).ToArray()) &&
                    _city.TryBuildRail(Line(a + 1, z, 9).ToArray()), "double rail corridor");
                int first = Index(a, z), second = Index(b, z);
                Check(_city.TryCreateRailRoute(new[] { first, second }, freight), "rail line");
                var line = _city.RailRoutes.Last();
                Check(_city.TryBuyRailTrain(first, line.Id, freight ? RailEngine.Heavy : RailEngine.Standard,
                    freight ? 6 : 4), "first train");
                Check(_city.TryBuyRailTrain(second, line.Id, RailEngine.Light, 2, extra: true), "second train");
                if (freight)
                {
                    Check(_city.TryBuildRailYard(a - 1, z - 2, first) && _city.TryBuildRailYard(b - 1, z - 2, second),
                        "freight rail yards");
                }
                ConnectRoad(x, z + 2);
            }

            var (curveX, curveZ) = FlatSite(14, 13);
            var curve = new RoadSegment(curveX + 2.5f, curveZ + 2.5f, curveX + 10.5f, curveZ + 2.5f,
                curveX + 10.5f, curveZ + 10.5f, RoadType.Street);
            Check(_city.TryBuildRailCurve(curve), "curved rail");
        }

        private void BuildFarms()
        {
            var (x, z) = FlatSite(15, 8);
            Check(_city.TryBuildRoad(Line(x, z + 5, 15), RoadType.Street), "farm access");
            var fields = new List<int>();
            foreach (var (model, at) in new[] { (BuildingModel.RiceFarm, x + 2), (BuildingModel.VegetableFarm, x + 7) })
            {
                Check(_city.TrySetCell(at, z + 4, CellType.CivicService, model), $"farm {model}");
                Check(_city.TryAddFarmFields(Index(at, z + 4), at - 1, z, at + 2, z + 3, fields), $"fields {model}");
            }
            Check(_city.TrySetCell(x + 11, z + 4, CellType.CivicService, BuildingModel.FarmWarehouse), "farm warehouse");
            Check(_city.TrySetCell(x + 14, z + 6, CellType.Commercial, BuildingModel.Market), "farm market");
            SeedOneTile((x + 14, z + 6), CellType.Commercial, BuildingModel.Market, Density.Low, 0);
            Check(_city.TrySetCell(x + 12, z + 6, CellType.CivicService, BuildingModel.RiceMill), "rice mill");
            ConnectRoad(x, z + 5);
        }

        private void BuildCoast()
        {
            int port = BuildMarinePort(BuildingModel.CargoPort);
            var (px, pz) = Tile(port);
            int first = BuildMarinePort(BuildingModel.FerryTerminal, (px, pz));
            int second = BuildMarinePort(BuildingModel.FerryTerminal, Tile(first));
            Check(_city.TryCreateFerryRoute(first, second), "ferry route");
            BuildMarinePort(BuildingModel.Marina, (px, pz));
        }

        private int BuildMarinePort(BuildingModel model, (int X, int Z)? near = null)
        {
            BuildingFootprint size = BuildingCatalog.Footprint(model);
            var points = Nearby(500);
            if (near is { } origin) points = points.Where(p => Distance(p, origin) is >= 12 and <= 95)
                .OrderBy(p => Distance(p, origin));
            foreach (var p in points)
            {
                if (!WorldTerrain.IsLand(p.X, p.Z) || _city.GetCell(p.X, p.Z).Type != CellType.Empty) continue;
                for (int turns = 0; turns < 4; turns++)
                {
                    var (dx, dz) = CitySimulation.PortFacing(turns);
                    if (WorldTerrain.WaterKind(p.X + dx, p.Z + dz) != WaterKind.Sea ||
                        !_city.TryPortApproach(p.X, p.Z, model, turns, false, out _, out _)) continue;
                    int rx = p.X - dx * size.Depth + dz, rz = p.Z - dz * size.Depth - dx;
                    (int X, int Z) Inland(int across, int depth) =>
                        (rx + dz * across - dx * depth, rz - dx * across - dz * depth);
                    if (_city.GetCell(rx, rz).Type != CellType.Empty ||
                        !CitySimulation.IsBuildable(rx, rz, CellType.Road)) continue;
                    if (model == BuildingModel.CargoPort &&
                        !Enumerable.Range(0, 3).All(v => Enumerable.Range(1, 3).All(u =>
                        {
                            var t = Inland(u, v);
                            return CitySimulation.IsInBounds(t.X, t.Z) && WorldTerrain.IsLand(t.X, t.Z) &&
                                !WorldTerrain.IsSlope(t.X, t.Z) && WorldTerrain.SurfaceY(t.X, t.Z) == WorldTerrain.SurfaceY(rx, rz) &&
                                _city.GetCell(t.X, t.Z).Type == CellType.Empty;
                        }))) continue;
                    if (!_city.TrySetCell(rx, rz, CellType.Road)) continue;
                    if (_city.QuoteBuildingLot(p.X, p.Z, CellType.CivicService, model, size, out var lot, out _) != LotIssue.None ||
                        lot.QuarterTurns != turns)
                    {
                        Check(_city.TryUndoBuild(), "undo unusable marine frontage");
                        continue;
                    }
                    Check(_city.TrySetCell(p.X, p.Z, CellType.CivicService, model), $"coast {model}");
                    int port = Index(p.X, p.Z);
                    if (model == BuildingModel.CargoPort)
                    {
                        var a = Inland(1, 0);
                        var b = Inland(3, 2);
                        Check(_city.TryBuildPortYard(Math.Min(a.X, b.X), Math.Min(a.Z, b.Z), port), "port container yard");
                    }
                    ConnectRoad(rx, rz);
                    return port;
                }
            }
            throw new InvalidOperationException($"No workable coastline for {model}.");
        }

        private void BuildWaterUtilities()
        {
            var bank = Nearby(Radius + 12).Where(p =>
                _city.GetCell(p.X, p.Z).Type == CellType.Empty && WorldTerrain.IsLand(p.X, p.Z) &&
                CitySimulation.TryHarborFacing(p.X, p.Z, out _, out _, out _, seaOnly: false)).ToArray();
            PlaceSmall(BuildingModel.WaterPump);
            var harbor = Nearby(260).First(p => _city.GetCell(p.X, p.Z).Type == CellType.Empty &&
                _city.CanPlaceWaterfront(p.X, p.Z, BuildingModel.Harbor));
            Check(_city.TrySetCell(harbor.X, harbor.Z, CellType.CivicService, BuildingModel.Harbor), "legacy coastal harbor");
            CitySimulation.TryHarborFacing(harbor.X, harbor.Z, out _, out int waterX, out int waterZ);
            int accessX = harbor.X * 2 - waterX, accessZ = harbor.Z * 2 - waterZ;
            if (_city.GetCell(accessX, accessZ).Type == CellType.Empty &&
                _city.TrySetCell(accessX, accessZ, CellType.Road)) ConnectRoad(accessX, accessZ);

            int smallTreatment = 0;
            foreach (var p in bank.OrderByDescending(p => Distance(p, (_centerX, _centerZ))))
            {
                if (_city.GetCell(p.X, p.Z).Type != CellType.Empty ||
                    !_city.TrySetCell(p.X, p.Z, CellType.CivicService, BuildingModel.SewagePlant)) continue;
                if (++smallTreatment >= 1) break;
            }
            Check(smallTreatment > 0, "sewage plant");
            int pumps = 0;
            foreach (var p in Nearby(Radius + 18))
            {
                if (_city.GetCell(p.X, p.Z).Type != CellType.Empty || _city.BuildingAccessRoad(p.X, p.Z) < 0 ||
                    !_city.TrySetCell(p.X, p.Z, CellType.CivicService, BuildingModel.LargeWaterPump)) continue;
                Check(_city.TryInstallUtilityModule(p.X, p.Z), "large pump module");
                _city.TrySetUtilityOutput(p.X, p.Z, 200);
                if (++pumps >= 3) break;
            }
            Check(pumps > 0, "large water pump");

            void PlaceSmall(BuildingModel model)
            {
                var choices = model == BuildingModel.WaterPump ? bank.Where(p => _city.BuildingAccessRoad(p.X, p.Z) >= 0) : bank;
                foreach (var p in choices.Concat(bank))
                    if (_city.TrySetCell(p.X, p.Z, CellType.CivicService, model)) return;
                Check(false, $"waterfront {model}");
            }
        }

        private void BuildOtherRoads()
        {
            var (x, z) = FlatSite(22, 17);
            Check(_city.TryBuildRoad(Line(x + 2, z + 2, 17), RoadType.Avenue), "avenue");
            Check(_city.TryBuildRoad(Line(x + 2, z + 7, 17), RoadType.Pedestrian), "pedestrian avenue");
            Check(_city.TryBuildRoad(Line(x + 2, z + 5, 17), RoadType.OneWay), "one-way street");
            var curve = new RoadSegment(x + 2.5f, z + 10.5f, x + 15.5f, z + 10.5f,
                x + 18.5f, z + 15.5f, RoadType.Street);
            Check(_city.TryBuildSegment(curve, out _), "curved street");
            Check(_city.TryBuildSidewalks(Line(x + 3, z + 4, 7).ToArray()), "sidewalk");
            ConnectRoad(x + 2, z + 2);
            ConnectRoad(x + 18, z + 5);
            ConnectRoad(x + 2, z + 10);

            var (bx, bz) = FlatSite(15, 13);
            Check(_city.TryBuildRoad(Line(bx + 1, bz + 6, 13), RoadType.Street) &&
                _city.TryBuildRoad(Line(bx + 7, bz + 1, 11, vertical: true), RoadType.Street) &&
                _city.TryBuildOverpass(bx + 2, bz + 6, bx + 12, bz + 6), "road overpass");
            ConnectRoad(bx + 1, bz + 6);
            ConnectRoad(bx + 7, bz + 1);

            var (ax, az) = FlatSite(16, 8);
            int crossing = ax + 7, lane = az + 3;
            Check(_city.TryBuildRoad(Line(ax + 1, lane, 13), RoadType.Avenue) &&
                _city.TryBuildRoad(Line(crossing, az, 7, vertical: true)
                    .Where(p => p.Z != lane && p.Z != lane + 1), RoadType.Street) &&
                _city.TryBuildAvenueOverpass(crossing - 5, lane, crossing + 5, lane), "avenue overpass");
            ConnectRoad(ax + 1, lane);
            ConnectRoad(crossing, az);

            bool bridge = false;
            foreach (var p in Nearby(30))
            {
                if (!WorldTerrain.IsLand(p.X, p.Z)) continue;
                foreach (bool vertical in new[] { false, true })
                {
                    int length = 1;
                    for (; length < 14; length++)
                    {
                        int ex = p.X + (vertical ? 0 : length), ez = p.Z + (vertical ? length : 0);
                        if (WorldTerrain.IsLand(ex, ez)) break;
                    }
                    if (length is < 2 or >= 14) continue;
                    int ex2 = p.X + (vertical ? 0 : length), ez2 = p.Z + (vertical ? length : 0);
                    if (!_city.TryBuildBridge(p.X, p.Z, ex2, ez2)) continue;
                    ConnectRoad(p.X, p.Z);
                    ConnectRoad(ex2, ez2);
                    bridge = true;
                    break;
                }
                if (bridge) break;
            }
            Check(bridge, "bridge across the river");
        }

        private void BuildTransitStops()
        {
            foreach (var (model, count) in new[] { (BuildingModel.BusStop, 4), (BuildingModel.MetroStation, 3) })
            {
                var stations = new List<int>();
                foreach (var p in _frontage)
                {
                    if (stations.Any(id => Distance(p, Tile(id)) < 7) || _city.GetCell(p.X, p.Z).Type != CellType.Empty ||
                        !_city.TrySetCell(p.X, p.Z, CellType.CivicService, model)) continue;
                    int index = Index(p.X, p.Z);
                    stations.Add(index);
                    if (stations.Count == count) break;
                }
                if (model == BuildingModel.MetroStation)
                    Check(_city.TryCreateMetroRoute(stations), "metro line");
                else
                {
                    bool connected = false;
                    foreach (int a in stations)
                    foreach (int b in stations)
                    {
                        if (!connected && a != b) connected = _city.TryCreateBusRoute(new[] { a, b });
                    }
                    Check(connected, "bus loop");
                }
            }

            int signals = 0;
            foreach (var p in Nearby(Radius))
                if (_city.QuoteTrafficLight(p.X, p.Z) == SignalQuote.Install &&
                    _city.TryToggleTrafficLight(p.X, p.Z) && ++signals == 6) break;
            Check(signals > 0, "traffic lights");
        }

        private void ConnectRoad(int x, int z)
        {
            var frontier = new Queue<int>();
            var links = new Dictionary<int, int>();
            int first = Index(x, z);
            links[first] = -1;
            frontier.Enqueue(first);
            while (frontier.Count != 0)
            {
                int here = frontier.Dequeue();
                if (_localRoads.Contains(here))
                {
                    var cells = new List<(int, int)>();
                    for (int selected = here; selected >= 0; selected = links[selected])
                    {
                        var point = Tile(selected);
                        if (_city.GetCell(point.X, point.Z).Type == CellType.Empty) cells.Add(point);
                    }
                    if (cells.Count > 0) Check(_city.TryBuildRoad(cells, RoadType.Street), "district road connection");
                    return;
                }

                var (cx, cz) = Tile(here);
                for (int direction = 0; direction < 4; direction++)
                {
                    var (dx, dz) = RoadGraph.Offset((RoadConnections)(1 << direction));
                    int nx = cx + dx, nz = cz + dz;
                    if (!CitySimulation.IsInBounds(nx, nz) || Math.Abs(nx - x) + Math.Abs(nz - z) > 200 ||
                        !CitySimulation.IsBuildable(nx, nz, CellType.Road) || _city.Roads.IsHighway(nx, nz)) continue;
                    int next = Index(nx, nz);
                    CityCell cell = _city.GetCell(nx, nz);
                    if (cell.Type is not (CellType.Empty or CellType.Road) ||
                        _city.ElevatedHighwayAt(nx, nz) != 0 && cell.Type == CellType.Empty ||
                        _city.PresetRampAt(nx, nz) != null && cell.Type == CellType.Empty ||
                        !links.TryAdd(next, here)) continue;
                    frontier.Enqueue(next);
                }
            }

            _output.WriteLine($"Local access only at {x},{z}");
        }
    }
}
