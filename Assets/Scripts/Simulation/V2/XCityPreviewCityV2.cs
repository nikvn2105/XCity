using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public static class XCityPreviewCityV2
    {
        public static RestoredCityV2 BuildDemoCity() => new DemoLayout().Build();

        private sealed class DemoLayout
        {
            private readonly ContinuousHeightmap _terrain = new ContinuousHeightmap(641, 8);
            private readonly RoadNetworkV2 _roads;
            private readonly DistrictManagerV2 _districts;
            private readonly ZoneStripSystem _zones;
            private readonly BuildingManagerV2 _buildings;
            private readonly CityEconomyV2 _economy;
            private readonly RailNetworkV2 _rail;
            private readonly List<EntityId> _nodes = new List<EntityId>();
            private readonly List<EntityId> _edges = new List<EntityId>();
            private readonly List<string> _failed = new List<string>();
            private readonly HashSet<BuildingModel> _placed = new HashSet<BuildingModel>();

            public DemoLayout()
            {
                _roads = new RoadNetworkV2(_terrain.WorldSize);
                _districts = new DistrictManagerV2(_terrain.WorldSize);
                _zones = new ZoneStripSystem(_roads, _terrain);
                _buildings = new BuildingManagerV2(_roads, _terrain, 5_000_000, _zones, _districts);
                _economy = new CityEconomyV2(_buildings, _districts, 18513);
                _rail = new RailNetworkV2(_terrain.WorldSize);
            }

            public RestoredCityV2 Build()
            {
                BuildRiver();
                BuildRoads(out var tramStreet, out var busStreet);
                BuildDistricts();
                BuildUtilities();
                BuildHomes();
                BuildCivicCenter();
                BuildIndustry();
                Place(BuildingModel.RegionalAirport, 3850, 1812);
                var westFerry = Shore(BuildingModel.FerryTerminal, 2399, 1380);
                var eastFerry = Shore(BuildingModel.FerryTerminal, 2505, 1380);
                Shore(BuildingModel.Marina, 2399, 1060);
                Shore(BuildingModel.Harbor, 2399, 780);
                Shore(BuildingModel.CargoPort, 2505, 1640);

                var metroA = Place(BuildingModel.MetroStation, 1020, 408);
                var metroB = Place(BuildingModel.MetroStation, 1460, 990);
                var passengerA = Place(BuildingModel.RailStation, 630, 592);
                var passengerB = Place(BuildingModel.LargeRailStation, 1790, 1192);
                var freightA = Place(BuildingModel.RailStation, 3040, 1820, freight: true);
                var freightB = Place(BuildingModel.RailStation, 3520, 2020, freight: true);
                AddStationNeighborhoods();
                Require(_buildings.TryAttachExtension(freightA.Id, "T", BuildingExtensionKind.ContainerYard, out _),
                    "freight station yard");
                if (_failed.Count > 0) throw new InvalidOperationException(string.Join("\n", _failed));
                foreach (BuildingModel model in Enum.GetValues(typeof(BuildingModel)))
                    if (!BuildingRules.NeedsRealTerrain(model) && !_placed.Contains(model))
                        throw new InvalidOperationException("Sample city is missing building " + model);

                AddNeighborhoodServices();
                Track(metroA, metroB, underground: true);
                Track(passengerA, passengerB, doubleTrack: true);
                Track(freightA, freightB);
                var city = new RestoredCityV2(_economy, MapSpec.Classic, _rail, null, null,
                    new SavedGameClock { Speed = 1 })
                {
                    Camera = SavedCamera.Create(new Vec3(1250, 0, 940), 26, 54, 540)
                };
                AddRoadRoute(city, TransitModeV2.Bus, "Buýt Trung Tâm", busStreet);
                AddRoadRoute(city, TransitModeV2.Tram, "Xe Điện Bờ Tây", tramStreet);
                var ferry = new[] { new SavedId(westFerry.Id), new SavedId(eastFerry.Id) };
                Require(city.Transit.TryCreateRoute(TransitModeV2.Ferry, ferry, "Phà Hai Bờ", out _), "ferry route");
                AddRailRoute(city, TransitModeV2.Metro, "Metro Bờ Tây", metroA, metroB);
                AddRailRoute(city, TransitModeV2.RailPassenger, "Tàu Khách Trung Tâm", passengerA, passengerB);
                AddRailRoute(city, TransitModeV2.RailFreight, "Tàu Hàng Cửa Sông", freightA, freightB);

                _zones.SyncWithRoadNetwork();
                Require(_zones.AssignZoneInBrush(new Vec2(1465, 1780), 16, ZoneCategory.Residential, ZoneDensity.AutomaticResidential) > 0,
                    "residential frontage");
                Require(_zones.AssignZoneInBrush(new Vec2(2020, 1580), 12, ZoneCategory.Commercial, ZoneDensity.Medium) > 0,
                    "commercial frontage");
                Require(_zones.AssignZoneInBrush(new Vec2(3290, 2224), 16, ZoneCategory.Industrial, ZoneDensity.Medium) > 0,
                    "industrial frontage");
                _economy.SetTaxRate(TaxZone.Residential, 10);
                _economy.SetTaxRate(TaxZone.Commercial, 14);
                _economy.SetTaxRate(TaxZone.Industrial, 14);
                // The opening sample is a stable, incident-free starting point. Live simulation starts when it is played.
                for (int i = 0; i < 140; i++) _economy.StepTick(simulateIncidents: false);
                if (_economy.Population < 10_000 || _economy.Money <= 0 || _economy.Utilities.UnpoweredZones != 0 ||
                    _economy.Utilities.UnwateredZones != 0)
                    throw new InvalidOperationException($"Sample city population {_economy.Population}, cash {_economy.Money}, " +
                        $"unpowered {_economy.Utilities.UnpoweredZones}, unwatered {_economy.Utilities.UnwateredZones}; " +
                        $"water {_economy.Utilities.WaterCapacityM3h}/{_economy.Utilities.WaterDemandM3h}, " +
                        $"sewage {_economy.Utilities.SewageCapacityM3h}/{_economy.Utilities.SewageLoadM3h}.");
                return city;
            }

            private void BuildRiver()
            {
                var edits = new List<HeightEdit>();
                int size = _terrain.VertexResolution;
                for (int z = 0; z < size; z++)
                {
                    float worldZ = z * _terrain.VertexSpacing;
                    // The lower reaches broaden near the northern crossing. Two narrows have shorter spans.
                    float halfWidth = worldZ < 3100 ? 6 : worldZ < 3540 ? 3.5f : worldZ < 3910 ? 1.5f : 10;
                    int center = 306 + (worldZ > 2920 ? 2 : 0);
                    for (int x = center - (int)halfWidth; x <= center + (int)halfWidth; x++)
                        edits.Add(new HeightEdit(x * size + z, 0, -6));
                }
                new TerrainPatchDiff(edits).Apply(_terrain);
            }

            private void BuildRoads(out EntityId tramStreet, out EntityId busStreet)
            {
                int[] westRows = { 200, 400, 600, 800, 1000, 1200, 1400, 1600 };
                int[] westColumns = { 220, 790, 1340, 1890, 2358 };
                tramStreet = busStreet = default;
                for (int row = 0; row < westRows.Length; row++)
                {
                    int z = westRows[row];
                    for (int column = 0; column < westColumns.Length - 1; column++)
                    {
                        var kind = row == 2 || row == 5 ? RoadKind.Avenue : RoadKind.Street;
                        var road = Road(westColumns[column], z, westColumns[column + 1], z, kind);
                        if (row == 2)
                            Edit(road, kind, RoadEditFlags.TramTrack | RoadEditFlags.BikeLane);
                        if (row == 5)
                            Edit(road, kind, RoadEditFlags.BusLane);
                        if (column == 1 && row == 2) tramStreet = road;
                        if (column == 1 && row == 5) busStreet = road;
                    }
                    if (row == 0) continue;
                    foreach (int x in westColumns)
                        Road(x, westRows[row - 1], x, z, x == 1890 ? RoadKind.Boulevard : RoadKind.Street);
                }

                foreach (int z in new[] { 800, 1000, 1200, 1400, 1600, 1800, 2000, 2240 })
                {
                    Road(2552, z, 2780, z);
                    Road(2780, z, 3680, z, z == 1200 ? RoadKind.Avenue : RoadKind.Street);
                }
                Road(3680, 1800, 4150, 1800);
                for (int z = 800; z < 2000; z += 200)
                {
                    Road(2552, z, 2552, z + 200);
                    Road(2780, z, 2780, z + 200, RoadKind.Avenue);
                    Road(3680, z, 3680, z + 200);
                }
                Road(2552, 2000, 2552, 2240);
                Road(2780, 2000, 2780, 2240, RoadKind.Avenue);
                Road(3680, 2000, 3680, 2240);
                Road(1890, 1600, 1890, 2530, RoadKind.Avenue);
                Road(2780, 2240, 2780, 2530, RoadKind.Avenue);
                Road(1890, 2530, 2780, 2530, RoadKind.Avenue, bridge: RoadBridgeStyle.SteelArch);
                Road(220, 200, 220, 100);
                Road(220, 100, 1890, 100);
                Road(1890, 100, 1890, 200);
                Road(1890, 1860, 340, 1860, splitStart: true);
                BuildGateway();
                BuildUpstreamCrossings();
            }

            private void BuildUpstreamCrossings()
            {
                int previousWest = 2530, previousEast = 2910;
                foreach (var crossing in new[]
                {
                    (Z: 3320, Style: RoadBridgeStyle.SteelTruss),
                    (Z: 3720, Style: RoadBridgeStyle.ConcreteGirder),
                    (Z: 4200, Style: RoadBridgeStyle.TwinTowerCableStayed)
                })
                {
                    Road(1890, previousWest, 1890, crossing.Z);
                    Road(2780, previousEast, 2780, crossing.Z);
                    Road(1890, crossing.Z, 2780, crossing.Z, bridge: crossing.Style);
                    previousWest = previousEast = crossing.Z;
                }
            }

            private void BuildGateway()
            {
                Road(2780, 2530, 2780, 2760, RoadKind.Avenue);
                Road(2780, 2760, 3200, 2760, RoadKind.Avenue, lanes: 6);
                Road(2780, 2760, 2780, 2910);
                Road(2780, 2760, 2630, 2760, RoadKind.Boulevard);
                Road(3200, 2760, 3200, 2580);
                Road(3200, 2760, 3200, 2910);

                var highway = Road(2900, 3020, _terrain.WorldSize, 3020, RoadKind.Highway);
                Require(_economy.TryPlaceDiamond(highway, .5f, RoadKind.Street, out _, out var diamond),
                    $"regional highway interchange: {diamond}");
                float junctionX = (2900 + _terrain.WorldSize) * .5f;
                Road(3200, 2760, junctionX, 2760);
                Road(junctionX, 2760, junctionX, 2940);
                Require(RoadBuilderV2.TryConvertJunctionToRoundabout(_roads, _terrain,
                    FindNode(new Vec3(3200, 0, 2760)), 28, out _, out var roundabout), $"gateway roundabout: {roundabout}");
                Require(_economy.TrySpend(RoadBuilderV2.QuoteRoundaboutCost(28)), "roundabout budget");
                Road(1450, 1600, 1450, 1810, RoadKind.Pedestrian, splitStart: true);
                Road(1450, 1810, 1740, 1810, RoadKind.OneWay);
                Edit(Road(2780, 2910, 3050, 2910), RoadKind.Street, RoadEditFlags.NoCurbParking);
                Require(_roads.SetJunctionSignalConfig(FindNode(new Vec3(1340, 0, 600)),
                    SignalPhaseMode.SplitLeftTurn, 14, 10), "central signal");
            }

            private void BuildDistricts()
            {
                var west = new[] { new Vec2(150, 140), new Vec2(2380, 140), new Vec2(2380, 1670),
                    new Vec2(1000, 1670), new Vec2(1000, 1710), new Vec2(150, 1710) };
                var east = new[] { new Vec2(2520, 1280), new Vec2(4210, 1280),
                    new Vec2(4210, 2320), new Vec2(2520, 2320) };
                Require(_districts.CreateDistrict("Bờ Tây", 2, west, (uint)CityPolicy.Recycling, DistrictSpecialization.EcoUrban).IsValid, "west district");
                Require(_districts.CreateDistrict("Cửa Sông", 4, east,
                    specialization: DistrictSpecialization.HighTechIndustry).IsValid, "east district");
                Require(_districts.CreateDistrict("Đồng Bãi", 3, new[] { new Vec2(2600, 950),
                    new Vec2(3670, 950), new Vec2(3670, 1275), new Vec2(2600, 1275) },
                    specialization: DistrictSpecialization.Agriculture).IsValid, "farm district");
            }

            private void BuildUtilities()
            {
                Place(BuildingModel.WindPlant, 2870, 818);
                PlaceRow(800, 2900, true, BuildingModel.FusionPlant, BuildingModel.CoalPlant,
                    BuildingModel.GasPlant, BuildingModel.DieselPlant);
                foreach (int z in new[] { 265, 335, 465, 535, 865, 1130, 1530 })
                    Shore(BuildingModel.LargeWaterPump, 2399, z);
                foreach (int z in new[] { 1500, 1725, 1860, 1935, 2065, 2140 })
                    Shore(BuildingModel.WastewaterWorks, 2505, z);
                Shore(BuildingModel.WaterPump, 2399, 945);
                Shore(BuildingModel.SewagePlant, 2505, 2190);
                for (int i = 0; i < 8; i++)
                {
                    Place(BuildingModel.RecyclingCentre, 370 + 160 * i, 88);
                    Place(BuildingModel.RecyclingCentre, 450 + 160 * i, 1872);
                }
            }

            private void BuildHomes()
            {
                PlaceRow(200, 300, true, BuildingModel.Default, BuildingModel.RowHouse, BuildingModel.Villa,
                    BuildingModel.TubeHouse, BuildingModel.VnRuralHome, BuildingModel.VnTownhouseRow, BuildingModel.VnMiniApartment,
                    BuildingModel.VnVillaCompound);
                PlaceRow(400, 310, true, BuildingModel.VnSocialHousing, BuildingModel.VnMidriseCondo,
                    BuildingModel.VnLuxuryCondo, BuildingModel.VnMegaUrban);
                for (int z = 600; z <= 1400; z += 200)
                {
                    for (int x = 290; x < 1830; x += 215)
                    {
                        if (Math.Abs(x - 790) < 108 || Math.Abs(x - 1340) < 108) continue;
                        var model = z is 800 or 1400 && (x == 505 || x == 1150)
                            ? BuildingModel.VnMidriseCondo : BuildingModel.VnMegaUrban;
                        Place(model, x == 290 ? 330 : x == 1795 ? 1760 : x, z + 11);
                    }
                }
            }

            private void BuildCivicCenter()
            {
                PlaceRow(200, 850, true, BuildingModel.Office, BuildingModel.OfficeTower, BuildingModel.Market,
                    BuildingModel.ShoppingMall, BuildingModel.HighStreet, BuildingModel.NightMarket);
                PlaceRow(400, 1405, true, BuildingModel.VnWholesaleMarket, BuildingModel.VnSupermarket,
                    BuildingModel.VnShophouseRow, BuildingModel.VnShoppingPlaza);
                PlaceRow(600, 1965, false, BuildingModel.VnMegaMall, BuildingModel.VnGradeATower,
                    BuildingModel.ParkingGarage);
                PlaceRow(800, 290, false, BuildingModel.Preschool, BuildingModel.PrimarySchool, BuildingModel.HighSchool,
                    BuildingModel.University, BuildingModel.Clinic, BuildingModel.PolicePost);
                PlaceRow(1000, 290, false, BuildingModel.UrbanPreschool, BuildingModel.UrbanPrimarySchool, BuildingModel.UrbanHighSchool,
                    BuildingModel.UrbanUniversity, BuildingModel.Hospital, BuildingModel.FireStationSmall);
                PlaceRow(1200, 290, false, BuildingModel.ModernPreschool, BuildingModel.ModernPrimarySchool, BuildingModel.ModernHighSchool, BuildingModel.ProvincialHospital, BuildingModel.ProvincialPolice);
                Place(BuildingModel.ModernUniversity, 1090, 1614);
                PlaceRow(1400, 855, false, BuildingModel.PoliceStation, BuildingModel.FireStation, BuildingModel.ProvincialFireStation);
                Place(BuildingModel.BusDepot, 1275, 1186);
                PlaceRow(1400, 1150, false, BuildingModel.BusStop, BuildingModel.ParkingLot);
                PlaceRow(1600, 290, false, BuildingModel.ClockTower, BuildingModel.CityTheatre, BuildingModel.HistoryMuseum,
                    BuildingModel.ObservationTower, BuildingModel.CityMuseum, BuildingModel.GrandOperaHouse);
                PlaceRow(1600, 895, false, BuildingModel.HeritageSquare, BuildingModel.EmergencyShelter);
                PlaceRow(1800, 2880, false, BuildingModel.Cemetery, BuildingModel.Crematorium);
                PlaceRow(1000, 1940, true, BuildingModel.SmallPark, BuildingModel.Plaza,
                    BuildingModel.LargePark, BuildingModel.BotanicalGarden);
                Place(BuildingModel.Apartment, 590, 390);
                PlaceRow(200, 284, false, BuildingModel.ProvincialHospital, BuildingModel.FireStation, BuildingModel.PoliceStation,
                    BuildingModel.PrimarySchool);
                PlaceRow(400, 396, false, BuildingModel.ProvincialHospital, BuildingModel.ProvincialFireStation,
                    BuildingModel.ProvincialPolice);
                PlaceRow(800, 930, false, BuildingModel.ProvincialHospital, BuildingModel.ProvincialFireStation,
                    BuildingModel.ProvincialPolice);
                PlaceRow(1000, 980, false, BuildingModel.ProvincialHospital, BuildingModel.ProvincialFireStation,
                    BuildingModel.ProvincialPolice, BuildingModel.PrimarySchool);
                PlaceRow(1400, 1500, false, BuildingModel.ProvincialHospital, BuildingModel.ProvincialFireStation,
                    BuildingModel.ProvincialPolice, BuildingModel.PrimarySchool);
                Require(_buildings.TryPlaceCustomPark(new[] { new Vec2(2050, 1532), new Vec2(2235, 1520),
                    new Vec2(2250, 1575), new Vec2(2065, 1590) }, out _), "riverside park");
                Require(_buildings.TryPlaceCustomPlaza(new[] { new Vec2(1490, 1630), new Vec2(1580, 1625),
                    new Vec2(1580, 1720), new Vec2(1490, 1700) }, out _), "pedestrian plaza");
            }

            private void BuildIndustry()
            {
                var rice = Place(BuildingModel.RiceFarm, 2870, 1014);
                var vegetables = Place(BuildingModel.VegetableFarm, 3035, 1014);
                PlaceRow(1000, 3220, true, BuildingModel.FarmWarehouse, BuildingModel.RiceMill);
                AddFarmField(rice);
                AddFarmField(vegetables);
                PlaceRow(1400, 2875, true, BuildingModel.Workshop, BuildingModel.Warehouse,
                    BuildingModel.Factory, BuildingModel.VnLogisticsCenter);
                PlaceRow(1600, 2875, true, BuildingModel.VnMechanicalPlant, BuildingModel.VnGarmentFactory,
                    BuildingModel.VnFoodFactory, BuildingModel.VnElectronicsPlant);
                PlaceRow(2000, 2860, false, BuildingModel.VnIndustrialComplex, BuildingModel.Landfill,
                    BuildingModel.Incinerator, BuildingModel.RecyclingCentre);
            }

            private void AddStationNeighborhoods()
            {
                PlaceRow(400, 1000, false, BuildingModel.Apartment, BuildingModel.VnMiniApartment, BuildingModel.Clinic,
                    BuildingModel.PolicePost, BuildingModel.FireStationSmall);
                PlaceRow(1000, 1500, false, BuildingModel.Apartment, BuildingModel.Market,
                    BuildingModel.Clinic, BuildingModel.FireStationSmall);
                PlaceRow(600, 550, false, BuildingModel.Apartment, BuildingModel.Market, BuildingModel.Clinic);
                PlaceRow(1200, 1680, false, BuildingModel.Apartment, BuildingModel.Market, BuildingModel.Clinic);
                PlaceRow(1400, 2260, false, BuildingModel.Clinic, BuildingModel.Apartment);
                PlaceRow(1400, 2190, true, BuildingModel.Market, BuildingModel.FireStationSmall, BuildingModel.PolicePost);
                PlaceRow(1400, 2575, false, BuildingModel.Apartment, BuildingModel.Clinic,
                    BuildingModel.FireStationSmall, BuildingModel.PolicePost);
                PlaceRow(1800, 3075, true, BuildingModel.Factory, BuildingModel.Warehouse);
                PlaceRow(2000, 3535, true, BuildingModel.Warehouse, BuildingModel.Factory);
            }

            private void AddNeighborhoodServices()
            {
                var homes = new List<EntityId>();
                _buildings.CopyIds(homes);
                homes.Sort();
                var services = new[]
                {
                    (CoverageV2.Education, BuildingModel.HighSchool, BuildingModel.PrimarySchool, BudgetService.Education),
                    (CoverageV2.Health, BuildingModel.ProvincialHospital, BuildingModel.Hospital, BudgetService.Health),
                    (CoverageV2.Fire, BuildingModel.ProvincialFireStation, BuildingModel.FireStation, BudgetService.Fire),
                    (CoverageV2.Police, BuildingModel.ProvincialPolice, BuildingModel.PoliceStation, BudgetService.Police)
                };
                foreach (var (_, _, _, funding) in services)
                {
                    _economy.SetFunding(funding, 130, night: false);
                    _economy.SetFunding(funding, 130, night: true);
                }
                RefreshCoverage();
                foreach (var id in homes)
                {
                    if (!_buildings.TryGet(id, out var home) || home.Type != CellType.Residential ||
                        !_roads.TryGetEdge(home.Access.EdgeId, out var street)) continue;
                    foreach (var (coverage, larger, smaller, _) in services)
                    {
                        if ((home.Coverage & coverage) != 0) continue;
                        if (!AddNearFrontage(home, street, larger, coverage))
                            AddNearFrontage(home, street, smaller, coverage);
                        _buildings.TryGet(id, out home);
                    }
                }
            }

            private bool AddNearFrontage(BuildingEntity home, RoadEdge street, BuildingModel model, CoverageV2 coverage)
            {
                for (int step = 0; step <= 18; step++)
                {
                    int offset = (step + 1) / 2 * (step % 2 == 0 ? -8 : 8);
                    float distance = home.Access.Distance + offset;
                    if (distance < 16 || distance > street.Length - 16) continue;
                    street.Curve.SampleAtDistance(distance, out var p, out var tangent);
                    var normal = new Vec2(tangent.X, tangent.Z).PerpRight;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var point = new Vec2(p.X, p.Z) + normal * (side * home.Access.Side * 14);
                        if (!_buildings.TryQuoteManualPlacement(model, point, 0, 1, out var site) ||
                            site.Access.EdgeId != street.Id ||
                            !_buildings.TryPlaceManual(model, point, 0, 1, out var command)) continue;
                        RefreshCoverage();
                        if (_buildings.TryGet(home.Id, out var updated) && (updated.Coverage & coverage) != 0) return true;
                        Require(command.Undo(), "neighborhood service cleanup");
                        RefreshCoverage();
                    }
                }
                return false;
            }

            private void RefreshCoverage()
            {
                _economy.Utilities.RefreshUtilities(12);
                _economy.Services.Refresh(_buildings, _districts);
            }

            private void AddFarmField(BuildingEntity farm)
            {
                float x = farm.Position.X, z = farm.Position.Z + farm.Footprint.HalfDepth + 2;
                Require(_buildings.TryAttachFarmField(farm.Id, new[] { new Vec2(x - 38, z),
                    new Vec2(x + 46, z), new Vec2(x + 46, z + 44), new Vec2(x + 18, z + 68),
                    new Vec2(x - 38, z + 68) }, out _), "farm field " + farm.Model);
            }

            private void PlaceRow(int z, float start, bool south, params BuildingModel[] models)
            {
                float x = start;
                foreach (var model in models)
                {
                    var footprint = BuildingCatalog.Footprint(model);
                    float halfWidth = Math.Max(12, footprint.Width * 2);
                    var building = Place(model, x + halfWidth, z + (south ? 14 : -14), search: 140);
                    x = Math.Max(x + 2 * halfWidth, building.Position.X + building.Width * .5f) + 14;
                }
            }

            private BuildingEntity Place(BuildingModel model, float x, float z, bool freight = false, int search = 0)
            {
                for (int shift = 0; shift <= search; shift += 4)
                {
                    var point = new Vec2(x + shift, z);
                    if (!_buildings.TryPlaceManual(model, point, 0, 1, out var command, freight)) continue;
                    _buildings.TryGet(command.BuildingId, out var building);
                    if (building.Access.IsValid && Math.Abs(building.Access.RoadPoint.Z - z) > 26)
                    {
                        Require(command.Undo(), "placement cleanup");
                        continue;
                    }
                    _placed.Add(model);
                    return building;
                }
                _failed.Add($"{model} at ({x}, {z})");
                return default;
            }

            private BuildingEntity Shore(BuildingModel model, float x, float z)
            {
                bool west = x < 2450;
                float pointX = west ? 2370 : 2540;
                float yaw = (west ? -1 : 1) * MathF.PI / 2;
                for (int setback = 1; setback <= 32; setback++)
                {
                    var point = new Vec2(pointX, z);
                    if (!_buildings.TryPlaceManual(model, point, yaw, setback, out var command)) continue;
                    _buildings.TryGet(command.BuildingId, out var building);
                    if (!building.Access.IsValid)
                    {
                        Require(command.Undo(), "shore cleanup");
                        continue;
                    }
                    _placed.Add(model);
                    return building;
                }
                _failed.Add($"shore {model} at ({x}, {z})");
                return default;
            }

            private EntityId Road(float x, float z, float endX, float endZ, RoadKind kind = RoadKind.Street,
                RoadBridgeStyle bridge = RoadBridgeStyle.Automatic, int lanes = 0, bool splitStart = false)
            {
                var start = new Vec3(x, z >= 2580 ? .35f : 0, z);
                var end = new Vec3(endX, endZ >= 2580 ? .35f : 0, endZ);
                var startNode = FindNode(start);
                var endNode = FindNode(end);
                if (_roads.TryGetNode(startNode, out var existingStart)) start = existingStart.Position;
                if (_roads.TryGetNode(endNode, out var existingEnd)) end = existingEnd.Position;
                var request = new RoadBuildRequest
                {
                    Curve = CubicBezier3D.Line(start, end), Kind = kind, Budget = _economy.Money,
                    StartNode = startNode, EndNode = endNode, BridgeStyle = bridge,
                    LaneFlags = lanes == 0 ? (byte)0 : RoadProfile.EncodeLaneFlags(0, lanes, false)
                };
                if (splitStart)
                {
                    _roads.CopyEdgeIds(_edges);
                    foreach (var id in _edges)
                        if (_roads.TryGetEdge(id, out var candidate) &&
                            IsInteriorPoint(candidate.Curve, new Vec2(x, z)))
                        {
                            request.StartSplitEdge = id;
                            break;
                        }
                }
                Require(RoadBuilderV2.QuoteRoad(_roads, _terrain, request, out var plan) && _economy.TryBuildRoad(plan),
                    $"road ({x}, {z}) to ({endX}, {endZ}): {plan.Failure}");
                startNode = FindNode(start);
                endNode = FindNode(end);
                _roads.CopyEdgeIds(_edges);
                foreach (var id in _edges)
                    if (_roads.TryGetEdge(id, out var edge) && edge.StartNode == startNode && edge.EndNode == endNode)
                        return id;
                return default;
            }

            private static bool IsInteriorPoint(CubicBezier3D curve, Vec2 position)
            {
                curve.ClosestPoint(position, out float t, out float distance);
                return distance < .01f && t > .001f && t < .999f;
            }

            private EntityId FindNode(Vec3 position)
            {
                _roads.QueryNodesInRadius(new Vec2(position.X, position.Z), .2f, _nodes);
                return _nodes.Count == 0 ? default : _nodes[0];
            }

            private void Edit(EntityId edge, RoadKind kind, RoadEditFlags flags) =>
                Require(_economy.TryEditRoad(edge, kind, flags, out _, out var issue), $"road edit {flags}: {issue}");

            private void Track(BuildingEntity a, BuildingEntity b, bool underground = false, bool doubleTrack = false)
            {
                float depth = underground ? RailNetworkV2.UndergroundDepthMeters : .08f;
                var start = a.Position + new Vec3(0, depth, 0);
                var end = b.Position + new Vec3(0, depth, 0);
                Require(_economy.TrySpend(RailNetworkV2.TrackCost((end - start).Length, doubleTrack)),
                    "track budget");
                Require(_rail.AddEdge(_rail.AddNode(start, isUnderground: underground),
                    _rail.AddNode(end, isUnderground: underground), CubicBezier3D.Line(start, end),
                    doubleTrack, underground).IsValid, $"track from {a.Model} to {b.Model}");
            }

            private void AddRailRoute(RestoredCityV2 city, TransitModeV2 mode, string name, BuildingEntity a, BuildingEntity b)
            {
                var stops = new List<SavedId>();
                Require(city.TryBuildRailRouteWithIntermediates(new[] { a.Id, b.Id }, mode, stops, null, out var issue),
                    $"{name}: {issue}");
                Require(city.Transit.TryCreateRoute(mode, stops, name, out var route), name);
                if (mode == TransitModeV2.RailFreight || mode == TransitModeV2.RailPassenger)
                {
                    var car = mode == TransitModeV2.RailFreight ? RailStockId.FreightContainer : RailStockId.PassengerHardSeat;
                    Require(_economy.TryBuyTrainConsist(city.Transit, route.Value, RailStockId.LocomotiveDiesel,
                        new[] { car, car }, out _, out _, out _), name + " rolling stock");
                }
            }

            private void AddRoadRoute(RestoredCityV2 city, TransitModeV2 mode, string name, EntityId road)
            {
                Require(_roads.TryGetEdge(road, out var edge), name + " road");
                var first = city.Transit.FindOrAddStop(road, edge.Length * .24f, 1, out _);
                var second = city.Transit.FindOrAddStop(road, edge.Length * .76f, 1, out _);
                Require(city.Transit.TryCreateRoute(mode, new[] { first, second }, name, out _), name);
            }

            private static void Require(bool ok, string action)
            {
                if (!ok) throw new InvalidOperationException("Sample city: " + action);
            }
        }
    }
}
