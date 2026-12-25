using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public static class XCityPreviewCityV2
    {
        public static RestoredCityV2 BuildDemoCity() => new DemoLayout().Build();

        private sealed class DemoLayout
        {
            private static readonly MapSpec Map = new MapSpec(MapStyle.CoastalBay, 4,
                generatorVersion: RealTerrainCatalog.Revision);
            private readonly ContinuousHeightmap _terrain = ContinuousHeightmap.FromMapSpec(Map);
            private readonly RoadNetworkV2 _roads;
            private readonly DistrictManagerV2 _districts;
            private readonly ZoneStripSystem _zones;
            private readonly BuildingManagerV2 _buildings;
            private readonly CityEconomyV2 _economy;
            private readonly RailNetworkV2 _rail;
            private readonly List<EntityId> _nodes = new List<EntityId>();
            private readonly List<EntityId> _edges = new List<EntityId>();
            private readonly List<EntityId> _nearRails = new List<EntityId>();
            private readonly HashSet<BuildingModel> _placed = new HashSet<BuildingModel>();
            private readonly HashSet<EntityId> _towerStreets = new HashSet<EntityId>();
            private readonly List<Frontage> _frontages = new List<Frontage>();

            private readonly struct Frontage
            {
                public readonly Vec2 Point, Normal;
                public readonly EntityId Edge;

                public readonly float Distance;
                public readonly sbyte Side;

                public Frontage(Vec2 point, Vec2 normal, EntityId edge, float distance, sbyte side) =>
                    (Point, Normal, Edge, Distance, Side) = (point, normal, edge, distance, side);
            }

            public DemoLayout()
            {
                _roads = new RoadNetworkV2(_terrain.WorldSize);
                _districts = new DistrictManagerV2(_terrain.WorldSize);
                _zones = new ZoneStripSystem(_roads, _terrain);
                _buildings = new BuildingManagerV2(_roads, _terrain, 5_000_000, _zones, _districts);
                _economy = new CityEconomyV2(_buildings, _districts, 18513, (uint)Map.Seed);
                _rail = new RailNetworkV2(_terrain.WorldSize);
            }

            public RestoredCityV2 Build()
            {
                Require(_terrain.TerrainTileId == "lang-co" && _terrain.Climate == TerrainClimate.Tropical,
                    "Lăng Cô terrain");
                Require(StarterHighwayV2.TryInstall(Map, _terrain, _roads, _buildings, _zones, _rail), "starter highway");
                BuildRoads(out var tramSouth, out var tramWest, out var busStreet, out var tramEast);
                CollectFrontages();
                BuildDistricts();
                Shore(BuildingModel.CargoPort, 3074, 3814);
                BuildUtilities();
                var westFerry = Shore(BuildingModel.FerryTerminal, 1610, 3180);
                var eastFerry = Shore(BuildingModel.FerryTerminal, 3180, 3810);
                Shore(BuildingModel.Marina, 3430, 4320);
                Shore(BuildingModel.Harbor, 3480, 4530);
                var metroA = Place(BuildingModel.MetroStation, 3950, 4060);
                var metroB = Place(BuildingModel.MetroStation, 4474, 4432);
                var passengerA = Place(BuildingModel.RailStation, 3670, 4250);
                var passengerB = Place(BuildingModel.LargeRailStation, 4730, 4510);
                var freightA = Place(BuildingModel.RailStation, 2830, 3260, freight: true);
                var freightB = Place(BuildingModel.RailStation, 3290, 3600, freight: true);
                Track(metroA, metroB, underground: true);
                Track(passengerA, passengerB, doubleTrack: true, bends: new[]
                {
                    new Vec2(3780, 4440), new Vec2(3780, 4672), new Vec2(3820, 4744),
                    new Vec2(4360, 4720), new Vec2(4640, 4712), new Vec2(4742, 4600)
                });
                var buffer = RailSurface(PlatformEnd(freightA, false));
                var platform = freightA.Position + new Vec3(0, .08f, 0);
                LayTrack(TrackNode(buffer, false), buffer, TrackNode(platform, false), platform,
                    false, false, Array.Empty<Vec2>());
                Track(freightA, freightB, bends: new[] { new Vec2(3008, 3416) });
                ConnectOutsideRail(passengerB, 5104, 4256, new Vec2(4785, 4470), new Vec2(4968, 4450),
                    new Vec2(5080, 4336));
                Track(freightB, passengerA, doubleTrack: true, bends: new[]
                {
                    new Vec2(3380, 3720), new Vec2(3490, 3810), new Vec2(3650, 3950),
                    new Vec2(3584, 4030), new Vec2(3560, 4160)
                });
                BuildIndustry();
                Place(BuildingModel.ModernUniversity, 3860, 3820);
                Place(BuildingModel.UrbanUniversity, 4710, 4640);
                Place(BuildingModel.University, 4060, 3820);
                Place(BuildingModel.VnMegaMall, 4030, 4200);
                BuildHomes();
                BuildCivicCenter();
                BuildFerryNeighborhoods(westFerry, eastFerry);
                Place(BuildingModel.WindPlant, 3870, 4660);
                Place(BuildingModel.WindPlant, 3824, 4648);
                BuildWoodWorkshop();
                BuildPromenades();
                Shore(BuildingModel.FestivalStage, 3490, 4560);

                BuildStationAndWaterfrontBlocks();
                AddNeighborhoodServices();
                BuildSideStreets();
                Place(BuildingModel.MiddleSchool, 1740, 3170);
                Place(BuildingModel.UrbanMiddleSchool, 4120, 4240);
                foreach (BuildingModel model in Enum.GetValues(typeof(BuildingModel)))
                    Require(_placed.Contains(model), "missing building " + model);
                var city = new RestoredCityV2(_economy, Map, _rail, null, null,
                    new SavedGameClock { Speed = 1 })
                {
                    Camera = SavedCamera.Create(new Vec3(3920, 14, 4250), 66, 35, 650)
                };
                AddBusLoop(city, "Buýt Trung Tâm",
                    (3840, 4240), (4140, 4240), (4460, 4240), (4760, 4240), (4760, 4400), (4760, 4560),
                    (4460, 4560), (4140, 4560), (3840, 4560), (3840, 4400));
                AddBusLoop(city, "Buýt Phố Vịnh",
                    (3424, 4240), (3840, 4240), (3840, 4400), (4140, 4400), (4140, 4560),
                    (3840, 4560), (3490, 4560), (3456, 4400));
                AddBusLoop(city, "Buýt Đại Học",
                    (3840, 4080), (3860, 3896), (4140, 3896), (4460, 3896), (4460, 4080),
                    (4460, 4240), (4140, 4240), (3840, 4240));
                AddTramLoop(city, tramSouth, tramWest, busStreet, tramEast);
                var westDock = HarborDockV2.FromTerminal(_buildings, westFerry.Id);
                var eastDock = HarborDockV2.FromTerminal(_buildings, eastFerry.Id);
                Require(westDock != null && eastDock != null && HarborDockV2.TryCourse(_terrain,
                    new Vec2(westDock.Berth.X, westDock.Berth.Z), new Vec2(eastDock.Berth.X, eastDock.Berth.Z), out _),
                    "navigable ferry crossing");
                var ferry = new[] { new SavedId(westFerry.Id), new SavedId(eastFerry.Id) };
                Require(city.Transit.TryCreateRoute(TransitModeV2.Ferry, ferry, "Phà Vịnh Lăng Cô", out _), "ferry route");
                AddRailRoute(city, TransitModeV2.Metro, "Metro Ven Vịnh", metroA, metroB);
                AddRailRoute(city, TransitModeV2.RailPassenger, "Tàu Khách Lăng Cô", passengerA, passengerB);
                AddRailRoute(city, TransitModeV2.RailFreight, "Tàu Hàng Cửa Vịnh", freightA, freightB);

                // Keep the original planting sequence outside the nine central blocks.
                var trees = new SortedDictionary<(int x, int z), List<SavedPropInstance>>();
                PlantGreenBelts(trees, central: false);
                BuildCentralBlocks(city.Transit.Stops);
                PlantGreenBelts(trees, central: true);
                _zones.SyncWithRoadNetwork();
                _economy.SetTaxRate(TaxZone.Residential, 10);
                _economy.SetTaxRate(TaxZone.Commercial, 14);
                _economy.SetTaxRate(TaxZone.Industrial, 14);
                for (int i = 0; i < 140; i++) _economy.StepTick(simulateIncidents: false);
                Require(_economy.Population >= 10_491 && _economy.Population <= 13_113 && _economy.Money > 0 &&
                    _economy.Utilities.UnpoweredZones == 0 && _economy.Utilities.UnwateredZones == 0,
                    $"population {_economy.Population}, cash {_economy.Money}, " +
                    $"unpowered {_economy.Utilities.UnpoweredZones}, unwatered {_economy.Utilities.UnwateredZones}; " +
                    $"water {_economy.Utilities.WaterCapacityM3h}/{_economy.Utilities.WaterDemandM3h}, " +
                    $"sewage {_economy.Utilities.SewageCapacityM3h}/{_economy.Utilities.SewageLoadM3h}");
                city.PropChunks = new SavedPropChunk[trees.Count];
                int chunk = 0;
                foreach (var pair in trees)
                    city.PropChunks[chunk++] = new SavedPropChunk
                        { ChunkX = pair.Key.x, ChunkZ = pair.Key.z, Props = pair.Value.ToArray() };
                _economy.Assignments.ReplayDemoHistory();
                return city;
            }

            private void PlantGreenBelts(SortedDictionary<(int x, int z), List<SavedPropInstance>> chunks, bool central)
            {
                // Use the same 32 m chunks and prop kinds as the in-game landscape brush.
                var nearby = new List<EntityId>();
                var random = new Random(18513);
                var planted = new HashSet<(int, int)>();
                // The zoning surface index omits viaducts. Keep mature crowns below the deck clear too.
                bool UnderDeck(Vec2 point)
                {
                    _roads.QueryEdgesInRadius(point, 24, nearby);
                    foreach (var id in nearby)
                    {
                        if (!_roads.TryGetEdge(id, out var edge) || edge.Elevation != RoadElevationMode.Elevated) continue;
                        edge.Curve.ClosestPoint(point, out _, out float distanceSq);
                        float margin = RoadProfile.Get(edge).HalfWidth + 6;
                        if (distanceSq < margin * margin) return true;
                    }
                    return false;
                }

                void Grove(int x, int z, int length, int width, int heading, BrushedPropKind tree)
                {
                    float angle = heading * (MathF.PI / 180f);
                    var axis = new Vec2(MathF.Cos(angle), MathF.Sin(angle));
                    // Scatter small groups along the belt, with glades between them.
                    for (int group = 0; group < length * width / (central ? 160 : 480); group++)
                    {
                        var hub = new Vec2(x, z) + axis * random.Next(length) + axis.PerpLeft * random.Next(width);
                        int count = random.Next(5, 11);
                        for (int n = 0; n < count; n++)
                        {
                            var center = hub + new Vec2(random.Next(-15, 16), random.Next(-13, 14));
                            if (!planted.Add(((int)center.X / 6, (int)center.Z / 6))) continue;
                            var crown = Obb2D.FromAngle(center, 6, 6, 0);
                            if (!_terrain.IsLand(center.X, center.Z) || _zones.IntersectsRoad(crown, null) ||
                                IntersectsSurfaceRail(crown)) continue;
                            _buildings.QueryBuildings(crown.GetBounds(), nearby);
                            if (nearby.Count > 0) continue;
                            var treeProp = new SavedPropInstance
                            {
                                X = center.X, Z = center.Z, Y = _terrain.SampleHeight(center.X, center.Z),
                                Yaw = random.Next(360), Scale = random.Next(320, 491) * .01f,
                                Kind = (byte)(random.Next(5) == 0 ? BrushedPropKind.BirchTree : tree)
                            };
                            bool downtown = center.X > 3840 && center.X < 4760 && center.Z > 3896 && center.Z < 4400;
                            if (central != downtown || central && UnderDeck(center)) continue;
                            var key = ((int)center.X / 32, (int)center.Z / 32);
                            if (!chunks.TryGetValue(key, out var props))
                                chunks.Add(key, props = new List<SavedPropInstance>());
                            props.Add(treeProp);
                        }
                    }
                }

                if (central)
                {
                    // Shelter the sunken ground west of the tram and frame the lawns behind each row.
                    Grove(3985, 3920, 284, 62, 86, BrushedPropKind.OakTree);
                    Grove(3914, 3980, 93, 38, 12, BrushedPropKind.PoplarTree);
                    Grove(3966, 4188, 76, 40, -12, BrushedPropKind.OakTree);
                    Grove(3985, 4272, 59, 38, 11, BrushedPropKind.PoplarTree);
                    Grove(3908, 4012, 72, 34, 8, BrushedPropKind.OakTree);
                    Grove(4320, 4126, 60, 28, 37, BrushedPropKind.OakTree);
                    Grove(3950, 4270, 102, 46, 17, BrushedPropKind.PoplarTree);
                    Grove(3990, 3955, 80, 58, 12, BrushedPropKind.OakTree);
                    Grove(4000, 4140, 64, 48, 16, BrushedPropKind.PoplarTree);
                    Grove(4240, 3960, 112, 54, 8, BrushedPropKind.OakTree);
                    Grove(4190, 4158, 128, 38, -8, BrushedPropKind.PoplarTree);
                    Grove(4205, 4300, 160, 40, 4, BrushedPropKind.OakTree);
                    Grove(4520, 3970, 158, 56, 8, BrushedPropKind.OakTree);
                    Grove(4550, 4150, 130, 42, -9, BrushedPropKind.PoplarTree);
                    Grove(4590, 4305, 72, 34, 12, BrushedPropKind.OakTree);
                    return;
                }

                // Follow the lagoon and seaside contours, leaving breaks at the ferry and station.
                Grove(3330, 4040, 240, 44, 70, BrushedPropKind.PoplarTree);
                Grove(3440, 4320, 290, 44, 78, BrushedPropKind.OakTree);
                Grove(3610, 3155, 440, 55, 35, BrushedPropKind.PoplarTree);
                Grove(4030, 3440, 420, 44, 32, BrushedPropKind.OakTree);
                Grove(4410, 3650, 380, 44, 34, BrushedPropKind.PoplarTree);

                // Shelter the freight yards, then shade the backs of the inland blocks.
                Grove(2660, 3120, 340, 88, 33, BrushedPropKind.OakTree);
                Grove(2940, 3270, 350, 88, 31, BrushedPropKind.PoplarTree);
                Grove(3090, 3570, 290, 66, 21, BrushedPropKind.OakTree);
                Grove(3520, 4290, 290, 55, 0, BrushedPropKind.PoplarTree);
                Grove(3840, 3950, 710, 88, 0, BrushedPropKind.OakTree);
                Grove(3930, 4130, 860, 55, 0, BrushedPropKind.PoplarTree);
                Grove(3850, 4295, 840, 55, 0, BrushedPropKind.OakTree);
                Grove(3930, 4455, 720, 55, 0, BrushedPropKind.PoplarTree);
                Grove(3920, 4610, 910, 77, 0, BrushedPropKind.OakTree);
                Grove(2760, 3105, 310, 77, 5, BrushedPropKind.PoplarTree);
                Grove(3330, 3860, 420, 70, 22, BrushedPropKind.OakTree);
                Grove(3510, 4115, 270, 85, 0, BrushedPropKind.OakTree);
                Grove(3510, 4440, 310, 76, 0, BrushedPropKind.PoplarTree);
                Grove(3400, 4760, 350, 55, 10, BrushedPropKind.OakTree);
                Grove(4570, 4000, 290, 55, 0, BrushedPropKind.PoplarTree);
                Grove(4800, 4150, 230, 33, 28, BrushedPropKind.OakTree);
                Grove(4840, 4330, 190, 44, 0, BrushedPropKind.PoplarTree);
                Grove(1670, 3070, 190, 55, 14, BrushedPropKind.OakTree);
                // Shade the courtyards facing the elevated tram and the gaps behind the station streets.
                Grove(3860, 4170, 565, 26, 0, BrushedPropKind.OakTree);
                Grove(3600, 4310, 190, 36, 0, BrushedPropKind.PoplarTree);
                Grove(4490, 4490, 210, 24, 0, BrushedPropKind.OakTree);
                foreach (var f in _frontages)
                {
                    if (f.Point.X < 3550 || f.Point.X > 4800 || f.Point.Z < 4050 || f.Point.Z > 4580 ||
                        random.Next(9) != 0) continue;
                    var p = f.Point + f.Normal * 10;
                    Grove((int)p.X, (int)p.Z, 24, 20, 0, BrushedPropKind.OakTree);
                }
            }

            private void BuildRoads(out EntityId tramSouth, out EntityId tramWest, out EntityId busStreet, out EntityId tramEast)
            {
                // The city approach leads to the bay through the low foothills.
                BuildCorridor(RoadKind.Avenue, new Vec2(1500, 2138), new Vec2(1704, 2240), new Vec2(1880, 2424),
                    new Vec2(2072, 2600), new Vec2(2280, 2792), new Vec2(2496, 3008), new Vec2(2704, 3200),
                    new Vec2(2928, 3376), new Vec2(3152, 3520), new Vec2(3376, 3696), new Vec2(3600, 3888),
                    new Vec2(3840, 4080));
                ConnectStarterRoad(FindNode(Surface(1500, 2138)));

                // Extend the waterfront roads independently of the residential street network.
                BuildCorridor(RoadKind.Street, new Vec2(2704, 3200), new Vec2(2552, 3264), new Vec2(2696, 3400),
                    new Vec2(2896, 3504), new Vec2(3152, 3520));
                BuildCorridor(RoadKind.Boulevard, new Vec2(3376, 3696), new Vec2(3024, 3696), new Vec2(3136, 3824),
                    new Vec2(3296, 3992), new Vec2(3360, 4080), new Vec2(3424, 4240), new Vec2(3456, 4400),
                    new Vec2(3490, 4560), new Vec2(3520, 4720), new Vec2(3550, 4864));

                int[] rows = { 4080, 4240, 4400, 4560 };
                int[] columns = { 3840, 4140, 4460, 4760, 4912 };
                int[] waterfront = { 3360, 3424, 3456, 3490 };
                tramSouth = tramWest = busStreet = tramEast = default;
                for (int row = 0; row < rows.Length; row++)
                {
                    // Let traffic turn at intersections. Midblock U-turns on the short
                    // north-south blocks can queue across both directions of the tram loop.
                    var kind = row == 0 ? RoadKind.Avenue : RoadKind.Boulevard;
                    Road(waterfront[row], rows[row], columns[0], rows[row], kind, lanes: row == 3 ? 2 : 4);
                    for (int col = 0; col < columns.Length - 1; col++)
                    {
                        var edge = Road(columns[col], rows[row], columns[col + 1], rows[row], kind,
                            lanes: row == 0 || (row == 1 && col == 1) ? 6 : 4);
                        if (col == 1 && row == 0)
                        {
                            tramSouth = edge;
                            Edit(edge, kind, RoadEditFlags.TramTrack | RoadEditFlags.BikeLane);
                        }
                        if (col == 1 && row == 1)
                        {
                            busStreet = edge;
                            Edit(edge, kind, RoadEditFlags.BusLane | RoadEditFlags.TramTrack);
                        }
                    }
                    if (row == 0) continue;
                    foreach (int x in columns)
                    {
                        bool tramSide = row == 1 && (x == 4140 || x == 4460);
                        var street = x == 4912 ? RoadKind.Street : RoadKind.Boulevard;
                        var edge = Road(x, rows[row - 1], x, rows[row], street, lanes: x == 4912 ? 2 : 4);
                        if (!tramSide) continue;
                        Edit(edge, street, RoadEditFlags.TramTrack);
                        if (x == 4140) tramWest = edge;
                        else tramEast = edge;
                    }
                }
                BuildCorridor(RoadKind.Street, new Vec2(3840, 4560), new Vec2(3840, 4680), new Vec2(3656, 4720),
                    new Vec2(3520, 4720));
                BuildCorridor(RoadKind.Street, new Vec2(4912, 4240), new Vec2(5064, 4240), new Vec2(5064, 4440),
                    new Vec2(4912, 4400));
                BuildCorridor(RoadKind.Street, new Vec2(2280, 2792), new Vec2(2256, 2912), new Vec2(2400, 3064),
                    new Vec2(2552, 3264));
                BuildCorridor(RoadKind.Street, new Vec2(2928, 3376), new Vec2(3120, 3360));

                BuildCorridor(RoadKind.Avenue, new Vec2(3152, 3520), new Vec2(3248, 3104), new Vec2(3450, 3078),
                    new Vec2(3632, 3196), new Vec2(3824, 3338), new Vec2(4020, 3460), new Vec2(4216, 3550),
                    new Vec2(4400, 3675), new Vec2(4580, 3785), new Vec2(4752, 3924), new Vec2(4760, 4080));

                BuildCorridor(RoadKind.Avenue, new Vec2(3600, 3888), new Vec2(3860, 3896), new Vec2(4140, 3896),
                    new Vec2(4460, 3896), new Vec2(4460, 4080));
                Road(4140, 3896, 4140, 4080, RoadKind.Avenue);
                Road(3860, 3896, 3840, 4080, RoadKind.Boulevard);
                Road(4460, 3896, 4752, 3924, RoadKind.Avenue);
                Road(4020, 3460, 4140, 3896, RoadKind.Boulevard);
                Road(4400, 3675, 4460, 3896, RoadKind.Boulevard);

                BuildCorridor(RoadKind.Street, new Vec2(4912, 4560), new Vec2(5056, 4610),
                    new Vec2(5064, 4440));

                BuildCorridor(RoadKind.Street, new Vec2(2552, 3264), new Vec2(2352, 3184), new Vec2(2000, 3256),
                    new Vec2(1536, 3168));

                // Two approaches to the ferry and a return lane around the farm district.
                BuildCorridor(RoadKind.Street, new Vec2(1536, 3168), new Vec2(1640, 3016),
                    new Vec2(1856, 3032), new Vec2(1952, 3168));
                BuildCorridor(RoadKind.Boulevard, new Vec2(1952, 3168), new Vec2(2184, 3064), new Vec2(2256, 2912));
                BuildCorridor(RoadKind.Street, new Vec2(3550, 4864), new Vec2(3744, 4864), new Vec2(3840, 4680));
                Road(2896, 3504, 3024, 3696, RoadKind.Boulevard);

                // Keep through freight on the coastal side of the factories, south of the tram loop.
                BuildCorridor(RoadKind.Avenue, new Vec2(1544, 2020), new Vec2(1800, 2176),
                    new Vec2(2040, 2384), new Vec2(2304, 2592), new Vec2(2520, 2784),
                    new Vec2(2752, 2952), new Vec2(3032, 3104), new Vec2(3248, 3104));
                Road(1880, 2424, 2040, 2384);
                Road(2280, 2792, 2304, 2592, RoadKind.Boulevard);
                Road(2704, 3200, 2752, 2952, RoadKind.Boulevard);
                Road(3120, 3360, 3032, 3104, RoadKind.Avenue);
                Road(4752, 3924, 4912, 4080, RoadKind.Avenue);
                // End the highway at a two-arm transition before the downtown junction.
                Road(4912, 4080, 5024, 4080, RoadKind.Avenue);
                var gate = Road(5024, 4080, 5118, 4080, RoadKind.Highway);
                Require(RoadBuilderV2.IsMapGateEdge(_roads, gate), "east gate");

                // A closed divider also prohibits crossing turns at the ends of an avenue.
                _roads.CopyEdgeIds(_edges);
                foreach (var id in _edges)
                    if (_roads.TryGetEdge(id, out var edge) && edge.Kind == RoadKind.Avenue &&
                        (_roads.ConnectedEdges(edge.StartNode).Count > 2 || _roads.ConnectedEdges(edge.EndNode).Count > 2))
                        Require(_roads.TrySetMedianOpen(id, true), "avenue crossing");

                foreach (var p in new[] { new Vec2(3840, 4080), new Vec2(3840, 4240),
                    new Vec2(4140, 4240), new Vec2(4140, 4400) })
                {
                    var junction = FindNode(Surface(p.X, p.Z));
                    Require(_economy.TryToggleTrafficLight(junction, out _, out _) &&
                        _roads.SetJunctionSignalConfig(junction, SignalPhaseMode.SplitLeftTurn, 14, 10), "central signal");
                }
            }

            private void ConnectStarterRoad(EntityId target)
            {
                Require(_roads.TryGetNode(target, out var destination), "city approach");
                var candidates = new List<RoadNode>();
                _roads.CopyEdgeIds(_edges);
                foreach (var id in _edges)
                {
                    if (!_roads.TryGetEdge(id, out var edge) || (edge.LaneFlags & RoadNetworkV2.StarterRoadFlag) == 0 ||
                        edge.Kind is not (RoadKind.Street or RoadKind.Avenue) || edge.Elevation != RoadElevationMode.Ground)
                        continue;
                    if (edge.StartNode == target || edge.EndNode == target) return;
                    if (edge.Kind == RoadKind.Street) Edit(id, RoadKind.Avenue, edge.EditFlags);
                    AddEndpoint(edge.StartNode);
                    AddEndpoint(edge.EndNode);
                }
                candidates.Sort((a, b) =>
                {
                    int byDistance = Vec3.DistanceSq(a.Position, destination.Position)
                        .CompareTo(Vec3.DistanceSq(b.Position, destination.Position));
                    return byDistance == 0 ? a.Id.CompareTo(b.Id) : byDistance;
                });
                foreach (var node in candidates)
                {
                    var request = new RoadBuildRequest
                    {
                        Curve = CubicBezier3D.Line(node.Position, destination.Position),
                        Kind = RoadKind.Avenue,
                        StartNode = node.Id,
                        EndNode = target,
                        Budget = _economy.Money
                    };
                    if (RoadBuilderV2.QuoteRoad(_roads, _terrain, request, out var plan) && _economy.TryBuildRoad(plan))
                        return;
                }
                Require(false, "connection from starter road to city");

                void AddEndpoint(EntityId id)
                {
                    if (_roads.ConnectedEdges(id).Count == 1 && _roads.TryGetNode(id, out var node))
                        candidates.Add(node);
                }
            }

            private void BuildCorridor(RoadKind kind, params Vec2[] points)
            {
                for (int i = 1; i < points.Length; i++)
                    Road(points[i - 1].X, points[i - 1].Z, points[i].X, points[i].Z, kind);
            }

            private void BuildDistricts()
            {
                Require(_districts.CreateDistrict("Phố Vịnh", 2, new[] { new Vec2(3330, 3850), new Vec2(5090, 3850),
                    new Vec2(5090, 4700), new Vec2(3410, 4630) }, (uint)CityPolicy.Recycling,
                    DistrictSpecialization.TourismLeisure).IsValid, "bay district");
                Require(_districts.CreateDistrict("Cửa Đầm", 4, new[] { new Vec2(2290, 2970), new Vec2(2720, 3010),
                    new Vec2(3450, 3530), new Vec2(3410, 3830), new Vec2(2840, 3590), new Vec2(2440, 3330) },
                    specialization: DistrictSpecialization.HighTechIndustry).IsValid, "port district");
                Require(_districts.CreateDistrict("Chân Núi", 3, new[] { new Vec2(3580, 4640), new Vec2(3910, 4650),
                    new Vec2(4250, 4820), new Vec2(4220, 5020), new Vec2(3620, 5020) },
                    specialization: DistrictSpecialization.Agriculture).IsValid, "foothills district");
            }

            private void BuildUtilities()
            {
                Place(BuildingModel.FusionPlant, 3220, 3450);
                Place(BuildingModel.CoalPlant, 2290, 2810);
                Place(BuildingModel.GasPlant, 2350, 3000);
                Place(BuildingModel.DieselPlant, 2480, 3040);
                Place(BuildingModel.WindPlant, 3850, 4670);
                Shore(BuildingModel.WaterPump, 3490, 4630);
                foreach (int z in new[] { 4130, 4250, 4400, 4550 })
                    Shore(BuildingModel.LargeWaterPump, 3480, z);
                Shore(BuildingModel.SewagePlant, 3450, 3080);
                foreach (var site in new[] { new Vec2(3600, 3190), new Vec2(3820, 3330), new Vec2(4050, 3470),
                    new Vec2(4630, 3825) })
                    Shore(BuildingModel.WastewaterWorks, site.X, site.Z);
                Place(BuildingModel.Landfill, 2630, 2850);
                Place(BuildingModel.Incinerator, 2850, 3020);
                foreach (var p in new[] { new Vec2(3180, 3600), new Vec2(3370, 3500), new Vec2(3850, 4370),
                    new Vec2(4120, 4530), new Vec2(4350, 4150), new Vec2(4570, 4480), new Vec2(5070, 4436) })
                    Place(BuildingModel.RecyclingCentre, p.X, p.Z);
            }

            private void BuildIndustry()
            {
                var rice = Place(BuildingModel.RiceFarm, 3680, 4733);
                var vegetables = Place(BuildingModel.VegetableFarm, 3640, 4738);
                PlaceGroup(3750, 4660, BuildingModel.FarmWarehouse, BuildingModel.RiceMill, BuildingModel.ForestryDepot);
                Place(BuildingModel.Market, 3810, 4580);
                AddFarmField(rice);
                AddFarmField(vegetables);
                PlaceGroup(2900, 3350, BuildingModel.VnIndustrialComplex, BuildingModel.VnLogisticsCenter,
                    BuildingModel.VnFoodFactory, BuildingModel.Factory, BuildingModel.Warehouse, BuildingModel.Workshop);
                Place(BuildingModel.Factory, 3110, 3770);
                PlaceGroup(3310, 3600, BuildingModel.VnMechanicalPlant, BuildingModel.VnElectronicsPlant,
                    BuildingModel.VnGarmentFactory);
                Place(BuildingModel.RegionalAirport, 4820, 4220);
            }

            private void BuildCivicCenter()
            {
                PlaceGroup(3840, 4340, BuildingModel.ModernHighSchool, BuildingModel.HighSchool,
                    BuildingModel.UrbanHighSchool, BuildingModel.ModernPrimarySchool, BuildingModel.PrimarySchool,
                    BuildingModel.UrbanPrimarySchool, BuildingModel.ModernPreschool, BuildingModel.Preschool,
                    BuildingModel.UrbanPreschool);
                Place(BuildingModel.VnShoppingPlaza, 4870, 4590);
                PlaceGroup(4000, 4180, BuildingModel.VnGradeATower,
                    BuildingModel.OfficeTower, BuildingModel.VnSupermarket, BuildingModel.VnWholesaleMarket,
                    BuildingModel.VnShophouseRow, BuildingModel.ParkingGarage);
                PlaceGroup(4520, 4450, BuildingModel.ShoppingMall, BuildingModel.Office,
                    BuildingModel.HighStreet, BuildingModel.NightMarket, BuildingModel.ParkingLot,
                    BuildingModel.BusDepot, BuildingModel.BusStop);
                Place(BuildingModel.CityMuseum, 3630, 4740);
                Place(BuildingModel.GrandOperaHouse, 4860, 4460);
                PlaceGroup(3680, 4490, BuildingModel.HeritageSquare, BuildingModel.HistoryMuseum, BuildingModel.CityTheatre,
                    BuildingModel.ObservationTower);
                Place(BuildingModel.ClockTower, 3546, 4546);
                Place(BuildingModel.EmergencyShelter, 3680, 4490);
                Place(BuildingModel.BotanicalGarden, 3990, 4540);
                Place(BuildingModel.LargePark, 4670, 4340);
                Place(BuildingModel.Plaza, 4164, 4472);
                Place(BuildingModel.SmallPark, 3912, 4544);
                foreach (var p in new[] { new Vec2(3360, 4050), new Vec2(3430, 4250), new Vec2(3470, 4440),
                    new Vec2(3800, 4210), new Vec2(4300, 3900), new Vec2(4820, 4570) })
                    Place(BuildingModel.SmallPark, p.X, p.Z);
                PlaceGroup(4340, 4110, BuildingModel.ProvincialHospital, BuildingModel.Hospital, BuildingModel.Clinic,
                    BuildingModel.ProvincialPolice, BuildingModel.PoliceStation, BuildingModel.PolicePost);
                var fireStation = Place(BuildingModel.ProvincialFireStation, 4340, 4110);
                // Provide air support when engines cannot reach the industrial waterfront in time.
                Require(_buildings.TryUpgradeRoof(fireStation.Id, out _, out _), "fire station helipad");
                PlaceGroup(4340, 4110, BuildingModel.FireStation, BuildingModel.FireStationSmall);
                Place(BuildingModel.Cemetery, 3670, 3910);
                Place(BuildingModel.Crematorium, 3220, 3650);
                Place(BuildingModel.Cemetery, 4730, 4550);
                PlaceGroup(2460, 3020, BuildingModel.FireStation, BuildingModel.PoliceStation);
                // Shorten industrial sorties so the aircraft can return for a concurrent city fire.
                var industrialFireStation = Place(BuildingModel.FireStation, 3210, 3630);
                Require(_buildings.TryUpgradeRoof(industrialFireStation.Id, out _, out _), "industrial fire station helipad");
                PlaceGroup(3210, 3630, BuildingModel.Clinic, BuildingModel.PolicePost);
                Place(BuildingModel.FireStationSmall, 4910, 4300);
                foreach (var p in new[] { new Vec2(3620, 4380), new Vec2(4790, 4480) })
                    PlaceGroup(p.X, p.Z, BuildingModel.ProvincialHospital, BuildingModel.ProvincialPolice,
                        BuildingModel.ProvincialFireStation, BuildingModel.ModernPrimarySchool);
                foreach (var p in new[] { new Vec2(3560, 4310), new Vec2(3780, 4550), new Vec2(4810, 4380), new Vec2(4930, 4610) })
                    Place(BuildingModel.ModernPreschool, p.X, p.Z);
            }

            private void BuildFerryNeighborhoods(BuildingEntity west, BuildingEntity east)
            {
                foreach (var terminal in new[] { west, east })
                {
                    var center = terminal.Footprint.Center;
                    PlaceByFrontage(BuildingModel.RowHouse, center, false, false, maximumDistance: 86);
                    PlaceByFrontage(BuildingModel.Market, center, false, false, maximumDistance: 86);
                    var park = terminal.Id == west.Id ? new Vec2(1616, 3184) : new Vec2(3208, 3877);
                    Place(BuildingModel.SmallPark, park.X, park.Z);
                }
                PlaceGroup(1740, 3170, BuildingModel.University, BuildingModel.HighSchool, BuildingModel.Preschool, BuildingModel.PrimarySchool,
                    BuildingModel.Clinic, BuildingModel.PolicePost, BuildingModel.FireStationSmall,
                    BuildingModel.RecyclingCentre, BuildingModel.Cemetery);
            }

            private void BuildHomes()
            {
                PlaceGroup(3660, 4490, BuildingModel.Default, BuildingModel.RowHouse, BuildingModel.Villa,
                    BuildingModel.TubeHouse, BuildingModel.VnRuralHome, BuildingModel.VnTownhouseRow,
                    BuildingModel.VnMiniApartment, BuildingModel.VnVillaCompound, BuildingModel.Apartment);
                // The tallest block sits inland. Smaller courtyards step down towards the bay.
                Place(BuildingModel.VnMegaUrban, 4300, 4310);
                foreach (var p in new[] { new Vec2(3990, 4110), new Vec2(4530, 4240), new Vec2(4340, 4510) })
                    Place(BuildingModel.VnLuxuryCondo, p.X, p.Z);

                foreach (var p in new[] { new Vec2(3910, 3930), new Vec2(4200, 3900), new Vec2(4490, 3980),
                    new Vec2(3980, 4270), new Vec2(4220, 4130), new Vec2(4580, 4100),
                    new Vec2(3920, 4450), new Vec2(4170, 4440), new Vec2(4460, 4390),
                    new Vec2(4670, 4500), new Vec2(4780, 4300), new Vec2(4870, 4530) })
                    Place(BuildingModel.VnMidriseCondo, p.X, p.Z);

                foreach (var p in new[] { new Vec2(3740, 4090), new Vec2(3780, 4390),
                    new Vec2(3950, 4570), new Vec2(4090, 4350), new Vec2(4220, 4570),
                    new Vec2(4350, 3950), new Vec2(4520, 4590), new Vec2(4640, 4370),
                    new Vec2(4810, 4460), new Vec2(4910, 4270) })
                    Place(BuildingModel.VnSocialHousing, p.X, p.Z);

                foreach (var p in new[] { new Vec2(3400, 4100), new Vec2(3450, 4280),
                    new Vec2(3540, 4430), new Vec2(3650, 4560), new Vec2(3710, 4280),
                    new Vec2(3890, 4510), new Vec2(4750, 4640), new Vec2(4940, 4440) })
                    PlaceGroup(p.X, p.Z, BuildingModel.VnTownhouseRow, BuildingModel.VnMiniApartment);
                foreach (var p in new[] { new Vec2(3560, 4090), new Vec2(3750, 4420),
                    new Vec2(4040, 3980), new Vec2(4880, 4620) })
                    Place(BuildingModel.VnMiniApartment, p.X, p.Z);
            }

            private void BuildPromenades()
            {
                // A market and a shaded square at each end of the bay, by the station and at the airport.
                foreach (var p in new[] { new Vec2(3520, 4090), new Vec2(3640, 4240),
                    new Vec2(3550, 4540), new Vec2(4800, 4390) })
                    PlaceGroup(p.X, p.Z, BuildingModel.NightMarket, BuildingModel.Plaza,
                        BuildingModel.VnShophouseRow, BuildingModel.LargePark);

                foreach (var p in new[] { new Vec2(3880, 3920), new Vec2(4110, 4420),
                    new Vec2(4410, 4540), new Vec2(4710, 4120) })
                    PlaceGroup(p.X, p.Z, BuildingModel.HighStreet, BuildingModel.BotanicalGarden,
                        BuildingModel.Plaza, BuildingModel.LargePark);

            }

            private void BuildStationAndWaterfrontBlocks()
            {
                // Group offices around the tram interchange and the two passenger stations.
                foreach (var p in new[] { new Vec2(3670, 4250), new Vec2(3850, 4240), new Vec2(4030, 4240),
                    new Vec2(4190, 4360), new Vec2(4400, 4260), new Vec2(4510, 4390), new Vec2(4700, 4510) })
                    Infill(p.X, p.Z, BuildingModel.OfficeTower, BuildingModel.Office,
                        BuildingModel.HighStreet, BuildingModel.ParkingLot, BuildingModel.LargePark);

                // Low terraces on the lagoon, with market courtyards behind the shore road.
                foreach (var p in new[] { new Vec2(3380, 4080), new Vec2(3420, 4210),
                    new Vec2(3460, 4350), new Vec2(3500, 4520), new Vec2(3620, 4560) })
                    Infill(p.X, p.Z, BuildingModel.VnTownhouseRow, BuildingModel.VnTownhouseRow,
                        BuildingModel.Market, BuildingModel.BotanicalGarden, BuildingModel.HighStreet);

                // Small villas and gardens frame the southern approach.
                foreach (var p in new[] { new Vec2(3810, 3890), new Vec2(4030, 3900),
                    new Vec2(4270, 3900), new Vec2(4470, 3930), new Vec2(4660, 3930) })
                    Infill(p.X, p.Z, BuildingModel.VnVillaCompound, BuildingModel.RowHouse,
                        BuildingModel.RowHouse, BuildingModel.LargePark, BuildingModel.HighStreet);

                // Second frontages along the beach and beside the eastern gate.
                foreach (var p in new[] { new Vec2(3670, 3240), new Vec2(3870, 3380), new Vec2(4020, 3470),
                    new Vec2(4220, 3550), new Vec2(4400, 3675), new Vec2(4580, 3785),
                    new Vec2(4900, 4090), new Vec2(5020, 4270), new Vec2(4910, 4440) })
                    Infill(p.X, p.Z, BuildingModel.VnShophouseRow, BuildingModel.HighStreet,
                        BuildingModel.NightMarket, BuildingModel.BotanicalGarden, BuildingModel.ParkingLot);

                foreach (var p in new[] { new Vec2(3540, 4140), new Vec2(3550, 4410), new Vec2(3800, 4530),
                    new Vec2(3930, 4080), new Vec2(4280, 4080), new Vec2(4310, 4520), new Vec2(4610, 4200),
                    new Vec2(4410, 4410), new Vec2(4820, 4440), new Vec2(4630, 4520) })
                    Infill(p.X, p.Z, BuildingModel.Apartment, BuildingModel.OfficeTower, BuildingModel.Villa,
                        BuildingModel.RowHouse, BuildingModel.Office, BuildingModel.HighStreet);

                Infill(3670, 4680, BuildingModel.FarmWarehouse, BuildingModel.Market, BuildingModel.ParkingLot);
                Infill(3600, 4250, BuildingModel.VnShoppingPlaza, BuildingModel.VnSupermarket, BuildingModel.ParkingLot);
                Infill(2830, 3260, BuildingModel.VnLogisticsCenter, BuildingModel.Warehouse, BuildingModel.Factory);
                Infill(3220, 3630, BuildingModel.VnMechanicalPlant, BuildingModel.Warehouse, BuildingModel.Factory);

                // Keep freight depots on the factory side of the tracks.
                foreach (var p in new[] { new Vec2(2760, 3230), new Vec2(2900, 3330),
                    new Vec2(3110, 3500), new Vec2(3230, 3630), new Vec2(3350, 3690) })
                    Infill(p.X, p.Z, BuildingModel.Warehouse, BuildingModel.Workshop,
                        BuildingModel.Factory, BuildingModel.ParkingLot);
            }

            private void Infill(float x, float z, params BuildingModel[] models)
            {
                // Leave a gap when the adjacent block is full instead of spilling into another district.
                foreach (var model in models)
                    PlaceByFrontage(model, new Vec2(x, z), false, false, maximumDistance: 155, optional: true);
            }

            private void BuildSideStreets()
            {
                // Keep the six-lane spine and avenues clear. Step down to garden plots beyond the stations.
                var shops = new[] { BuildingModel.HighStreet, BuildingModel.RowHouse, BuildingModel.TubeHouse,
                    BuildingModel.Office, BuildingModel.RowHouse, BuildingModel.Market, BuildingModel.Villa,
                    BuildingModel.VnShophouseRow, BuildingModel.TubeHouse, BuildingModel.RowHouse };
                var homes = new[] { BuildingModel.Villa, BuildingModel.RowHouse, BuildingModel.TubeHouse,
                    BuildingModel.VnTownhouseRow, BuildingModel.RowHouse, BuildingModel.Villa,
                    BuildingModel.HighStreet, BuildingModel.TubeHouse, BuildingModel.RowHouse };
                var gardens = new[] { BuildingModel.VnVillaCompound, BuildingModel.Villa,
                    BuildingModel.VnRuralHome, BuildingModel.RowHouse, BuildingModel.SmallPark };

                foreach (var id in _edges)
                {
                    if (!_roads.TryGetEdge(id, out var street) || street.Kind is not (RoadKind.Boulevard or RoadKind.Street) ||
                        RoadProfile.LaneCountOf(street.Kind, street.LaneFlags) > 4 || street.Elevation != RoadElevationMode.Ground) continue;
                    street.Curve.SampleAtDistance(street.Length / 2, out var mid, out _);
                    if (mid.X < 3420 || mid.X > 4920 || mid.Z < 3970 || mid.Z > 4565) continue;
                    bool outer = mid.X < 3550 || mid.Z > 4550 || mid.X > 4760;
                    for (sbyte side = -1; side <= 1; side += 2)
                    {
                        var row = outer ? gardens : side == 1 ? shops : homes;
                        int next = (id.Index + side) % row.Length;
                        int placed = 0;
                        float curb = RoadProfile.Get(street).HalfWidth + 1;
                        for (float start = 32; start <= street.Length - 36;)
                        {
                            var model = row[next];
                            next = (next + 1) % row.Length;
                            if (!TryLot(model, out float width) &&
                                (outer || model == BuildingModel.TubeHouse || !TryLot(BuildingModel.TubeHouse, out width)))
                            {
                                start += 4;
                                continue;
                            }
                            // A narrow alley separates runs of attached homes.
                            start += width + (outer ? 8 : ++placed % 5 == 0 ? 4 : 0);

                            bool TryLot(BuildingModel kind, out float frontage)
                            {
                                frontage = BuildingManagerV2.ManualDimensions(kind).Width;
                                float distance = start + frontage / 2;
                                if (start + frontage > street.Length - 32 ||
                                    kind == BuildingModel.SmallPark && Math.Min(distance, street.Length - distance) > 95)
                                    return false;
                                street.Curve.SampleAtDistance(distance, out var point, out var tangent);
                                var normal = new Vec2(tangent.X, tangent.Z).Normalized.PerpRight * side;
                                var touch = new Vec2(point.X, point.Z) + normal * curb;
                                for (int setback = 1; setback <= 5; setback += 4)
                                {
                                    if (!_buildings.TryQuoteManualPlacement(kind, touch, 0, setback, out var site) ||
                                        site.Access.EdgeId != id || site.Access.Side != side ||
                                        IntersectsSurfaceRail(site.Footprint)) continue;
                                    return _buildings.TryPlaceManual(kind, touch, 0, setback, out _);
                                }
                                return false;
                            }
                        }
                    }
                }
            }

            private void BuildCentralBlocks(IReadOnlyList<SavedBusStop> stops)
            {
                // Broad courtyards on the university side, shops along the tram and offices by the towers.
                var gardens = new[] { BuildingModel.VnVillaCompound, BuildingModel.BotanicalGarden,
                    BuildingModel.NightMarket, BuildingModel.Apartment, BuildingModel.Plaza,
                    BuildingModel.VnShophouseRow, BuildingModel.ParkingLot, BuildingModel.LargePark };
                var avenue = new[] { BuildingModel.VnShoppingPlaza, BuildingModel.Office, BuildingModel.HighStreet,
                    BuildingModel.VnMiniApartment, BuildingModel.BotanicalGarden, BuildingModel.VnSupermarket,
                    BuildingModel.NightMarket, BuildingModel.ParkingLot, BuildingModel.Apartment };
                var tram = new[] { BuildingModel.Office, BuildingModel.VnShophouseRow, BuildingModel.OfficeTower,
                    BuildingModel.VnSocialHousing, BuildingModel.Plaza, BuildingModel.ShoppingMall,
                    BuildingModel.Office, BuildingModel.Market, BuildingModel.VnMiniApartment };

                foreach (var id in _edges)
                {
                    if (!_roads.TryGetEdge(id, out var street)) continue;
                    street.Curve.SampleAtDistance(street.Length / 2, out var mid, out _);
                    if (mid.X < 3840 || mid.X > 4760 || mid.Z < 3895 || mid.Z > 4401 ||
                        street.Kind is not (RoadKind.Avenue or RoadKind.Boulevard)) continue;
                    for (sbyte side = -1; side <= 1; side += 2)
                    {
                        var tangent = street.Curve.P3 - street.Curve.P0;
                        var normal = new Vec2(tangent.X, tangent.Z).Normalized.PerpRight * side;
                        var block = new Vec2(mid.X, mid.Z) + normal * 50;
                        if (block.X < 3840 || block.X > 4760 || block.Z < 3896 || block.Z > 4400) continue;
                        // The west end of the university road spans a hollow. The east abutment
                        // has room for a deep commercial courtyard facing the campus.
                        if (mid.X < 4100 && mid.Z < 3900)
                        {
                            for (float gate = 166; gate <= 194; gate += 4)
                                if (PlaceLot(street, gate, side, BuildingModel.VnShoppingPlaza, 20)) break;
                        }
                        var row = mid.Z < 4030 ? gardens : mid.Z < 4180 ? avenue : tram;
                        int next = (id.Index + side) % row.Length;
                        for (float start = 22; start < street.Length - 40;)
                        {
                            var model = row[next];
                            next = (next + 1) % row.Length;
                            var shop = next % 2 == 0 ? BuildingModel.HighStreet : BuildingModel.Office;
                            if (TryLot(model, out float end) || TryLot(shop, out end) ||
                                TryLot(BuildingModel.Market, out end) || TryLot(BuildingModel.ParkingLot, out end) ||
                                TryLot(BuildingModel.BotanicalGarden, out end) ||
                                TryLot(BuildingModel.LargePark, out end) || TryLot(BuildingModel.SmallPark, out end))
                                start = end + 2;
                            else start += 6;

                            bool TryLot(BuildingModel kind, out float back)
                            {
                                var size = BuildingManagerV2.ManualDimensions(kind);
                                float distance = Math.Max(41, start + size.Width / 2);
                                back = distance + size.Width / 2;
                                if (back > street.Length - 18 || distance > street.Length - 41) return false;
                                // Set gardens back from the curb to give the inner block a green court.
                                bool park = ParkCatalog.IsPark(kind);
                                for (int gap = park ? 24 : 4; gap <= (park ? 48 : 28); gap += 8)
                                    if (PlaceLot(street, distance, side, kind, gap)) return true;
                                return false;
                            }
                        }
                    }
                }

                // Courtyards use the alleys between the street-facing lots. Coordinates mark the
                // entrance on the street centreline, with the setback measured from the curb.
                Court(4277, 4240, -36, BuildingModel.NightMarket);
                Court(4365, 4240, -44, BuildingModel.Market);
                Court(4395, 4080, 52, BuildingModel.Plaza);
                Court(3941, 4400, -60, BuildingModel.VnShophouseRow);
                Court(4017, 4400, -52, BuildingModel.ParkingLot);
                Court(4241, 4240, 36, BuildingModel.NightMarket);
                Court(4369, 4240, 68, BuildingModel.LargePark);
                Court(4281, 3896, 60, BuildingModel.VnShophouseRow);
                Court(4605, 4080, -52, BuildingModel.Office);
                Court(4541, 4080, -52, BuildingModel.VnShophouseRow);
                Court(4593, 4400, -60, BuildingModel.NightMarket);

                void Court(float x, float z, int offset, BuildingModel model)
                {
                    foreach (var id in _edges)
                    {
                        if (!_roads.TryGetEdge(id, out var street) || street.Curve.P0.Z != z ||
                            street.Curve.P3.Z != z || street.Curve.P0.X > x || street.Curve.P3.X < x) continue;
                        float distance = street.Length * (x - street.Curve.P0.X) / (street.Curve.P3.X - street.Curve.P0.X);
                        PlaceLot(street, distance, (sbyte)-Math.Sign(offset), model, Math.Abs(offset));
                        return;
                    }
                }

                bool PlaceLot(RoadEdge street, float distance, sbyte side, BuildingModel model, int setback)
                {
                    float toNode = Math.Min(distance, street.Length - distance);
                    if (toNode < 40 || model is BuildingModel.Plaza or BuildingModel.SmallPark && toNode > 95)
                        return false;
                    foreach (var stop in stops)
                        if (stop.EdgeId.Value == street.Id && Math.Abs(stop.Distance - distance) < 18) return false;
                    if (!_buildings.TryQuoteCentralLot(street, distance, side, model, setback, out var lot) ||
                        IntersectsSurfaceRail(lot.Footprint)) return false;
                    _buildings.PlaceCentralLot(lot);
                    return true;
                }
            }

            private void BuildWoodWorkshop()
            {
                _zones.SyncWithRoadNetwork();
                var slots = new List<EntityId>();
                _zones.QuerySlots(new Bounds2D(3540, 4460, 3900, 4870), slots);
                slots.Sort();
                foreach (var id in slots)
                {
                    if (!_zones.TryGetSlot(id, out var frontage) || frontage.Row != 0 || frontage.Blocked) continue;
                    // Leave the adjacent two columns for the warehouse instead of one 16 m workshop.
                    for (ushort col = frontage.Col; col < frontage.Col + 4; col++)
                    for (byte row = 0; row < ZoneStripSystem.MinWorkshopCells; row++)
                        if (_zones.TryGetSlot(frontage.EdgeId, frontage.Side, col, row, out var cell))
                            _zones.TryAssignZone(cell.Id, ZoneCategory.Industrial, ZoneDensity.Low);
                    // Variant 6 is the woodworking workshop that buys timber from the depot.
                    if (_buildings.TryDevelopSmallIndustrial(frontage, 6)) return;
                }
                throw new InvalidOperationException("Sample city: no frontage for a woodworking workshop");
            }

            private void CollectFrontages()
            {
                _roads.CopyEdgeIds(_edges);
                foreach (var id in _edges)
                {
                    if (!_roads.TryGetEdge(id, out var edge) || edge.Elevation != RoadElevationMode.Ground ||
                        !RoadProfile.Get(edge).AllowsZoning) continue;
                    float width = RoadProfile.Get(edge).HalfWidth;
                    for (float s = 16; s <= edge.Length - 16; s += 8)
                    {
                        edge.Curve.SampleAtDistance(s, out var point, out var direction);
                        var p = new Vec2(point.X, point.Z);
                        var n = new Vec2(direction.X, direction.Z).Normalized.PerpRight;
                        _frontages.Add(new Frontage(p + n * width, n, id, s, 1));
                        _frontages.Add(new Frontage(p - n * width, n * -1, id, s, -1));
                    }
                }
            }

            private void PlaceGroup(float x, float z, params BuildingModel[] models)
            {
                foreach (var model in models) Place(model, x, z);
            }

            private BuildingEntity Place(BuildingModel model, float x, float z, bool freight = false) =>
                PlaceByFrontage(model, new Vec2(x, z), false, freight);

            private BuildingEntity Shore(BuildingModel model, float x, float z) =>
                PlaceByFrontage(model, new Vec2(x, z), true, false);

            private BuildingEntity PlaceByFrontage(BuildingModel model, Vec2 area, bool shore, bool freight,
                float maximumDistance = 0, bool optional = false)
            {
                var candidates = new List<Frontage>();
                var dimensions = BuildingManagerV2.ManualDimensions(model);
                float searchRadius = maximumDistance > 0 ? maximumDistance + dimensions.Depth : model switch
                {
                    BuildingModel.CargoPort => 180,
                    BuildingModel.VnMegaUrban => 420,
                    _ when shore => 240,
                    _ when dimensions.Width * dimensions.Depth >= 2400 => 570,
                    _ => 360
                };
                foreach (var f in _frontages)
                    if (Vec2.DistanceSq(area, f.Point) <= searchRadius * searchRadius) candidates.Add(f);
                candidates.Sort((a, b) => Vec2.DistanceSq(area, a.Point).CompareTo(Vec2.DistanceSq(area, b.Point)));
                bool freeStanding = !shore && !BuildingManagerV2.NeedsRoad(model);
                bool sampled = !shore && (ParkCatalog.IsPark(model) || BuildingRules.IsFarm(model));
                bool tower = model is BuildingModel.VnMegaUrban or BuildingModel.VnLuxuryCondo or BuildingModel.VnMidriseCondo;
                int accepted = 0;
                foreach (var f in candidates)
                {
                    if (tower && _towerStreets.Contains(f.Edge)) continue;
                    // Keep park entrances and public squares close to sidewalk junctions on long blocks.
                    if ((model is BuildingModel.SmallPark or BuildingModel.Plaza) &&
                        _roads.TryGetEdge(f.Edge, out var frontageRoad) &&
                        Math.Min(f.Distance, frontageRoad.Length - f.Distance) > 95) continue;
                    var touch = f.Point + f.Normal;
                    if (shore)
                    {
                        var water = f.Point + f.Normal * (dimensions.Depth + BuildingCatalog.UtilityPipeReach + 30f);
                        if (_terrain.IsLand(water.X, water.Z)) continue;
                    }
                    for (int setback = 1; setback <= (model == BuildingModel.Harbor ? 3 : shore ? 20 : 1); setback += shore ? 2 : 1)
                    {
                        var point = freeStanding ? f.Point + f.Normal * (dimensions.Depth * .5f + setback) : touch;
                        float yaw = MathF.Atan2(-f.Normal.X, -f.Normal.Z);
                        if (model == BuildingModel.RailStation &&
                            (!_roads.TryGetEdge(f.Edge, out var approach) ||
                             Math.Min(f.Distance, approach.Length - f.Distance) < 80)) continue;
                        bool quoted = _buildings.TryQuoteManualPlacement(model, point, yaw, setback,
                            out var site, out _, freight);
                        if (!quoted ||
                            !freeStanding && site.Access.EdgeId != f.Edge ||
                            maximumDistance > 0 && Vec2.DistanceSq(area, site.Footprint.Center) > maximumDistance * maximumDistance ||
                            IntersectsSurfaceRail(site.Footprint)) continue;
                        BuildingPlacementUndo command;
                        bool placed = sampled
                            ? _buildings.TryPlaceSampledFrontage(model, f.Edge, f.Distance, f.Side, out command)
                            : _buildings.TryPlaceManual(model, point, yaw, setback, out command, freight);
                        if (!placed) continue;
                        _buildings.TryGet(command.BuildingId, out var building);
                        accepted++;
                        bool operationalBerth = !shore || (!BuildingRules.IsMarinePort(model) && model != BuildingModel.Harbor) ||
                            HarborDockV2.FromTerminal(_buildings, building.Id) != null;
                        bool operationalYard = !freight ||
                            AttachFreightYard(building.Id);
                        if (operationalBerth && operationalYard)
                        {
                            if (freeStanding)
                            {
                                // The turbine is free-standing. Give it the actual adjacent curb in this layout.
                                var access = _buildings.FindNearbyRoadAccess(touch, 8);
                                Require(access.IsValid, "frontage connection for " + model);
                                _buildings.GetSimulationRef(building.Id).Access = building.Access = access;
                            }
                            if (tower) _towerStreets.Add(f.Edge);
                            _placed.Add(model);
                            return building;
                        }
                        Require(command.Undo(), "incomplete site cleanup");
                    }
                }
                if (optional) return default;
                throw new InvalidOperationException($"Sample city: no site for {model} near ({area.X}, {area.Z}); {accepted} valid footprints without the required berth or yard");
            }

            private bool AttachFreightYard(EntityId station)
            {
                if (!_buildings.TryAttachExtension(station, "P", BuildingExtensionKind.FreightPlatformWing,
                        out var shed)) return false;
                if (_buildings.TryAttachExtension(station, "T", BuildingExtensionKind.ContainerYard, out _))
                    return true;
                Require(shed.Undo(), "freight shed cleanup");
                return false;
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
                    _economy.SetFunding(funding, 150, night: false);
                    _economy.SetFunding(funding, 150, night: true);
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
                            site.Access.EdgeId != street.Id || IntersectsSurfaceRail(site.Footprint) ||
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
                var box = farm.Footprint;
                var rear = box.Center + box.Axis.PerpRight * (box.HalfDepth + 2);
                foreach (int depth in new[] { 32, 24, 16 })
                {
                    var side = box.Axis * Math.Min(box.HalfWidth, 16);
                    var away = box.Axis.PerpRight * depth;
                    var field = new[] { rear - side, rear + side, rear + side + away, rear - side + away };
                    if (_buildings.TryAttachFarmField(farm.Id, field, out _)) return;
                }
                throw new InvalidOperationException("Sample city: farm field " + farm.Model);
            }

            private EntityId Road(float x, float z, float endX, float endZ, RoadKind kind = RoadKind.Street, int lanes = 0)
            {
                var start = Surface(x, z);
                var end = Surface(endX, endZ);
                var startNode = FindNode(start);
                var endNode = FindNode(end);
                if (_roads.TryGetNode(startNode, out var existingStart)) start = existingStart.Position;
                if (_roads.TryGetNode(endNode, out var existingEnd)) end = existingEnd.Position;
                var request = new RoadBuildRequest
                {
                    Curve = CubicBezier3D.Line(start, end), Kind = kind, Budget = _economy.Money,
                    StartNode = startNode, EndNode = endNode,
                    LaneFlags = lanes == 0 ? (byte)0 : RoadProfile.EncodeLaneFlags(0, lanes, false)
                };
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

            private Vec3 Surface(float x, float z) => new Vec3(x, _terrain.SampleHeight(x, z), z);

            private EntityId FindNode(Vec3 position)
            {
                _roads.QueryNodesInRadius(new Vec2(position.X, position.Z), .2f, _nodes);
                return _nodes.Count == 0 ? default : _nodes[0];
            }

            private void Edit(EntityId edge, RoadKind kind, RoadEditFlags flags) =>
                Require(_economy.TryEditRoad(edge, kind, flags, out _, out var issue), $"road edit {flags}: {issue}");

            private bool IntersectsSurfaceRail(in Obb2D footprint)
            {
                const float clearance = 3;
                _rail.QueryRails(footprint.GetBounds().Expand(clearance), _nearRails);
                if (_nearRails.Count == 0) return false;
                var envelope = new Obb2D(footprint.Center, footprint.HalfWidth + clearance,
                    footprint.HalfDepth + clearance, footprint.Cos, footprint.Sin);
                foreach (var id in _nearRails)
                    if (_rail.TryGetEdge(id, out var edge) && !edge.IsUnderground &&
                        Geometry2D.OverlapsSegment(envelope, new Vec2(edge.Curve.P0.X, edge.Curve.P0.Z),
                            new Vec2(edge.Curve.P3.X, edge.Curve.P3.Z)))
                        return true;
                return false;
            }

            private void Track(BuildingEntity a, BuildingEntity b, bool underground = false, bool doubleTrack = false,
                Vec2[] bends = null)
            {
                float depth = underground ? RailNetworkV2.UndergroundDepthMeters : .08f;
                var start = a.Position + new Vec3(0, depth, 0);
                var end = b.Position + new Vec3(0, depth, 0);
                var startNode = TrackNode(start, underground);
                var endNode = TrackNode(end, underground);
                var path = new List<Vec2>();
                if (CampusCatalog.RoadsideStation(a)) path.Add(PlatformEnd(a, true));
                if (bends != null) path.AddRange(bends);
                if (CampusCatalog.RoadsideStation(b)) path.Add(PlatformEnd(b, false));
                LayTrack(startNode, start, endNode, end, doubleTrack, underground, path.ToArray());
            }

            // Both services run north-east. Enter and leave each small station on opposite ends
            // of its straight boarding strip before turning towards the next district.
            private static Vec2 PlatformEnd(BuildingEntity station, bool departing)
            {
                var axis = station.Footprint.Axis;
                if (axis.X + axis.Z < 0) axis = axis * -1;
                float reach = BuildingRules.RailPlatformLength(station.Model) * .5f + 12;
                return station.Footprint.Center + axis * (departing ? reach : -reach);
            }

            private void ConnectOutsideRail(BuildingEntity station, float x, float z, params Vec2[] bends)
            {
                Require(_terrain.Resources.TrySnapRailApproach(new Vec2(x, z), out var gate), "outside rail approach");
                var start = station.Position + new Vec3(0, .08f, 0);
                var end = Surface(gate.X, gate.Z) + new Vec3(0, .08f, 0);
                LayTrack(TrackNode(start, false), start, _rail.AddNode(end, isMapGate: true), end,
                    doubleTrack: true, underground: false, bends);
            }

            private EntityId TrackNode(Vec3 position, bool underground)
            {
                _rail.CopyNodeIds(_nodes);
                foreach (var id in _nodes)
                    if (_rail.TryGetNode(id, out var node) && node.IsUnderground == underground &&
                        Vec3.DistanceSq(node.Position, position) < .01f) return id;
                return _rail.AddNode(position, isUnderground: underground);
            }

            private void LayTrack(EntityId startNode, Vec3 start, EntityId endNode, Vec3 end,
                bool doubleTrack, bool underground, Vec2[] bends)
            {
                var points = new List<Vec3> { start };
                for (int section = 0; section <= bends.Length; section++)
                {
                    var origin = points[points.Count - 1];
                    var target = section == bends.Length ? end : RailSurface(bends[section]);
                    int pieces = underground ? 1 : Math.Max(1, (int)Math.Ceiling((target - origin).Length / 60));
                    for (int i = 1; i < pieces; i++)
                    {
                        var position = Vec3.Lerp(origin, target, i / (float)pieces);
                        points.Add(RailSurface(new Vec2(position.X, position.Z)));
                    }
                    points.Add(target);
                }

                if (!underground) GradeRailProfile(points);
                var node = startNode;
                for (int i = 1; i < points.Count; i++)
                {
                    var previous = points[i - 1];
                    var position = points[i];
                    var next = i == points.Count - 1 ? endNode : _rail.AddNode(position, isUnderground: underground);
                    Require(_economy.TrySpend(RailNetworkV2.TrackCost((position - previous).Length, doubleTrack)), "track budget");
                    Require(_rail.AddEdge(node, next, CubicBezier3D.Line(previous, position), doubleTrack, underground).IsValid,
                        "sample track");
                    node = next;
                }
            }

            private void GradeRailProfile(List<Vec3> points)
            {
                const float maxGrade = .05f;
                const float trackBedOffset = .08f;
                var remaining = new float[points.Count];
                for (int i = points.Count - 2; i >= 0; i--)
                    remaining[i] = remaining[i + 1] + HorizontalDistance(points[i], points[i + 1]);
                var end = points[points.Count - 1];
                for (int i = 1; i < points.Count - 1; i++)
                {
                    var point = points[i];
                    var previous = points[i - 1];
                    float localRise = maxGrade * HorizontalDistance(previous, point);
                    float endRise = maxGrade * remaining[i];
                    float min = Math.Max(previous.Y - localRise, end.Y - endRise);
                    float max = Math.Min(previous.Y + localRise, end.Y + endRise);
                    Require(min <= max + .001f, "rail grade between stations");
                    points[i] = new Vec3(point.X, Math.Clamp(point.Y, min, Math.Max(min, max)), point.Z);
                }

                // Cut or fill the short stretches that cannot follow the natural slope. Existing road
                // surfaces and platforms keep their established levels at crossings and endpoints.
                var edits = new List<HeightEdit>();
                Span<Vec3> bed = stackalloc Vec3[2];
                for (int i = 1; i < points.Count; i++)
                {
                    var a = points[i - 1];
                    var b = points[i];
                    var mid = (a + b) * .5f;
                    float y = mid.Y - trackBedOffset;
                    if (Math.Abs(y - _terrain.SampleHeight(mid.X, mid.Z)) < .65f) continue;
                    var axis = new Vec2(b.X - a.X, b.Z - a.Z).Normalized;
                    var corridor = new Obb2D(new Vec2(mid.X, mid.Z), HorizontalDistance(a, b) * .5f + 8,
                        8, axis.X, axis.Z);
                    if (_zones.IntersectsRoad(corridor, null)) continue;
                    bed[0] = a - new Vec3(0, trackBedOffset, 0);
                    bed[1] = b - new Vec3(0, trackBedOffset, 0);
                    TerrainCutAndFill.ApplyRoadGrading(_terrain, bed, 4, 4, edits);
                }
            }

            private static float HorizontalDistance(Vec3 a, Vec3 b) =>
                Vec2.Distance(new Vec2(a.X, a.Z), new Vec2(b.X, b.Z));

            private Vec3 RailSurface(Vec2 point)
            {
                Require(_terrain.IsLand(point.X, point.Z), $"surface rail at ({point.X}, {point.Z})");
                return Surface(point.X, point.Z) + new Vec3(0, .08f, 0);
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

            private void AddBusLoop(RestoredCityV2 city, string name, params (int x, int z)[] corners)
            {
                // Each stop serves the right curb in the direction of travel, away from both junctions.
                var stops = new SavedId[corners.Length];
                for (int i = 0; i < corners.Length; i++)
                {
                    var a = corners[i];
                    var b = corners[(i + 1) % corners.Length];
                    var from = FindNode(Surface(a.x, a.z));
                    var to = FindNode(Surface(b.x, b.z));
                    foreach (var id in _roads.ConnectedEdges(from))
                    {
                        if (!_roads.TryGetEdge(id, out var edge)) continue;
                        if (edge.StartNode != to && edge.EndNode != to) continue;
                        sbyte side = edge.StartNode == from ? (sbyte)1 : (sbyte)-1;
                        stops[i] = city.Transit.FindOrAddStop(id, edge.Length * .5f, side, out _);
                        break;
                    }
                    Require(stops[i].Value.IsValid, $"{name} stop at {a}");
                }
                Require(city.Transit.TryCreateRoute(TransitModeV2.Bus, stops, name, out var route), name);
                Require(city.Transit.TrySetRouteLoop(route.Value, true), name + " loop");
            }

            private void AddTramLoop(RestoredCityV2 city, EntityId south, EntityId west, EntityId north, EntityId east)
            {
                var stops = new SavedId[4];
                AddStop(0, south, -1);
                AddStop(1, west, 1);
                AddStop(2, north, 1);
                AddStop(3, east, -1);
                Require(city.Transit.TryCreateRoute(TransitModeV2.Tram, stops, "Xe Điện Ven Vịnh", out var route),
                    "waterfront tram route");
                Require(city.Transit.TrySetRouteLoop(route.Value, true), "waterfront tram loop");

                void AddStop(int index, EntityId id, sbyte side)
                {
                    Require(_roads.TryGetEdge(id, out var edge), "tram street");
                    stops[index] = city.Transit.FindOrAddStop(id, edge.Length * .5f, side, out _);
                }
            }

            private static void Require(bool ok, string action)
            {
                if (!ok) throw new InvalidOperationException("Sample city: " + action);
            }
        }
    }

    public sealed partial class BuildingManagerV2
    {
        // Some long demo streets are classified as elevated for their entire length, even at grade.
        // Use the actual curb and the standard site, entrance and pollution checks for these lots only.
        internal bool TryQuoteCentralLot(RoadEdge street, float distance, sbyte side,
            BuildingModel model, int setback, out BuildingEntity lot)
        {
            lot = Create(model);
            if (street.Elevation is not (RoadElevationMode.Ground or RoadElevationMode.Elevated) ||
                !RoadProfile.Get(street).AllowsZoning || BuildingCatalog.IsUnique(model)) return false;
            var curb = Access(street, distance, side);
            if (street.Elevation == RoadElevationMode.Elevated &&
                Math.Abs(Terrain.SampleHeight(curb.RoadPoint.X, curb.RoadPoint.Z) - curb.RoadPoint.Y) > 1.5f)
                return false;
            if (!QuoteAtRoad(ref lot, curb, setback, out _) || lot.Access.EdgeId != street.Id ||
                Math.Abs(lot.Access.Distance - distance) > .1f || PollutionViolation(lot, out _, out _, out _))
                return false;
            return Math.Abs(lot.Position.Y - curb.RoadPoint.Y) <= .5f + .15f * setback;
        }

        internal void PlaceCentralLot(BuildingEntity lot) => CommitManual(lot);
    }
}
